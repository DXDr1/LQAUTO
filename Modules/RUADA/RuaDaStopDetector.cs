using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.Linq;
using System.Text;
using LQAUTO.FiveMServices;
using LQAUTO.Modules.CauCa;
using OpenCvSharp;
using OpenCvSharp.Extensions;
using LQAUTO.Core;
using LQAUTO.Services;

namespace LQAUTO.Modules.RuaDa;

public sealed class RuaDaStopDetector : IDisposable
{
    private DateTime _lastFullOcrUtc = DateTime.MinValue;

    public StopDetectionResult DetectStopInTopRightQuadrant(double threshold = 0.99)
    {
        return DetectStop(threshold, scanRegion: null);
    }

    public void WarmUp()
    {
        SharedPaddleOcrService.EnsureReady();
    }

    public StopDetectionResult DetectStop(double threshold = 0.99, ScreenRegion? scanRegion = null)
    {
        return DetectText("LOI", scanRegion);
    }

    public StopDetectionResult DetectText(string expectedText, ScreenRegion? scanRegion, double minConfidence = 0)
    {
        try
        {
            ScreenRegion? region = scanRegion ?? CreateTopRightSixteenthScanRegion();
            if (region == null)
                return StopDetectionResult.NotFound(0);

            using Bitmap bitmap = ScreenCaptureService.CaptureRegion(region);
            if (bitmap.Width < 20 || bitmap.Height < 20)
                return StopDetectionResult.NotFound(0).WithScanRegion(region);

            string normalizedExpected = NormalizeOcrText(expectedText);
            if (string.IsNullOrEmpty(normalizedExpected))
                return StopDetectionResult.NotFound(0).WithScanRegion(region);

            // Use PaddleOCR for every expected text, including fishing's single
            // [E] prompt. Keeping [E] on the OCR path avoids false positives from
            // unrelated bright HUD shapes that merely resemble the letter.
            EnsurePaddleEngine();

            double threshold = Math.Clamp(minConfidence, 0, 1);
            (string text, Rectangle? textBox, double score) = ReadFastText(bitmap, normalizedExpected, threshold);
            if ((!ContainsExpectedText(text, normalizedExpected) || score < threshold) && (DateTime.UtcNow - _lastFullOcrUtc).TotalMilliseconds >= 650)
            {
                _lastFullOcrUtc = DateTime.UtcNow;
                (text, textBox, score) = ReadFullText(bitmap, normalizedExpected);
            }

            string normalized = NormalizeOcrText(text);
            bool found = normalized.Contains(normalizedExpected, StringComparison.Ordinal) && score >= threshold;

            return (found
                    ? StopDetectionResult.Found(score, textBox?.X ?? 0, textBox?.Y ?? 0, textBox?.Width ?? 0, textBox?.Height ?? 0)
                    : StopDetectionResult.NotFound(score))
                .WithScanRegion(region);
        }
        catch
        {
            return StopDetectionResult.NotFound(0);
        }
    }

    public List<OcrTextDetectionResult> DetectTextRegions(ScreenRegion scanRegion)
    {
        try
        {
            using Bitmap bitmap = ScreenCaptureService.CaptureRegion(scanRegion);
            if (bitmap.Width < 20 || bitmap.Height < 20)
                return [];

            EnsurePaddleEngine();
            using Mat mat = BitmapToBgrMat(bitmap);
            return SharedPaddleOcrService.RunFullRegions(mat)
                .Select(region =>
                {
                    Rect box = region.Rect.BoundingRect();
                    Rectangle clamped = ClampRectangle(
                        new Rectangle(box.X, box.Y, box.Width, box.Height),
                        bitmap.Width,
                        bitmap.Height);
                    return new OcrTextDetectionResult(
                        region.Text,
                        region.Score,
                        clamped.X,
                        clamped.Y,
                        clamped.Width,
                        clamped.Height,
                        scanRegion);
                })
                .OrderBy(result => result.Y)
                .ThenBy(result => result.X)
                .ToList();
        }
        catch
        {
            return [];
        }
    }

    public static bool MatchesExpectedText(string? text, string expectedText)
    {
        string expected = NormalizeOcrText(expectedText);
        return !string.IsNullOrEmpty(expected) && NormalizeOcrText(text).Contains(expected, StringComparison.Ordinal);
    }

    public static double GetTextMatchSimilarity(string? text, string expectedText)
    {
        string actual = NormalizeOcrText(text);
        string expected = NormalizeOcrText(expectedText);
        if (string.IsNullOrEmpty(actual) || string.IsNullOrEmpty(expected))
            return 0;

        if (actual.Contains(expected, StringComparison.Ordinal))
            return 1;

        int distance = CalculateEditDistance(actual, expected);
        return 1.0 - distance / (double)Math.Max(actual.Length, expected.Length);
    }

    private static int CalculateEditDistance(string left, string right)
    {
        int[] previous = Enumerable.Range(0, right.Length + 1).ToArray();
        int[] current = new int[right.Length + 1];

        for (int i = 1; i <= left.Length; i++)
        {
            current[0] = i;
            for (int j = 1; j <= right.Length; j++)
            {
                int substitutionCost = left[i - 1] == right[j - 1] ? 0 : 1;
                current[j] = Math.Min(
                    Math.Min(current[j - 1] + 1, previous[j] + 1),
                    previous[j - 1] + substitutionCost);
            }

            (previous, current) = (current, previous);
        }

        return previous[right.Length];
    }

    private static ScreenRegion? CreateTopRightSixteenthScanRegion()
    {
        FiveMWindowInfo? window = FiveMTargetService.ResolveWindow();
        if (window == null || !window.IsValid || window.ClientWidth < 40 || window.ClientHeight < 40)
            return null;

        return new ScreenRegion
        {
            IsRelativeToFiveM = true,
            BaseClientWidth = window.ClientWidth,
            BaseClientHeight = window.ClientHeight,
            RelativeX = 0.75,
            RelativeY = 0.0,
            RelativeWidth = 0.25,
            RelativeHeight = 0.25,
            Width = Math.Max(1, window.ClientWidth / 4),
            Height = Math.Max(1, window.ClientHeight / 4)
        };
    }

    private (string Text, Rectangle? TextBox, double Score) ReadFastText(Bitmap bitmap, string normalizedExpected, double minConfidence)
    {
        foreach (Rectangle box in FindCandidateTextBoxes(bitmap).Take(5))
        {
            Rectangle expanded = ExpandRectangle(box, 8, 6, bitmap.Width, bitmap.Height);
            if (expanded.Width < 10 || expanded.Height < 8)
                continue;

            using Bitmap cropped = bitmap.Clone(expanded, PixelFormat.Format24bppRgb);
            using Mat source = BitmapToBgrMat(cropped);
            using Mat prepared = PrepareRecognitionMat(source);

            (string text, float score) = SharedPaddleOcrService.RunRecognitionWithScore(prepared);

            if (ContainsExpectedText(text, normalizedExpected) && score >= minConfidence)
                return (text, expanded, score);
        }

        return (string.Empty, null, 0);
    }

    private (string Text, Rectangle? TextBox, double Score) ReadFullText(Bitmap bitmap, string normalizedExpected)
    {
        using Mat mat = BitmapToBgrMat(bitmap);
        SharedOcrRegion[] regions = SharedPaddleOcrService.RunFullRegions(mat);
        SharedOcrRegion? matched = regions
            .Where(region => ContainsExpectedText(region.Text, normalizedExpected))
            .OrderByDescending(region => region.Score)
            .Cast<SharedOcrRegion?>()
            .FirstOrDefault();

        if (matched.HasValue)
        {
            Rect box = matched.Value.Rect.BoundingRect();
            return (
                matched.Value.Text,
                ClampRectangle(new Rectangle(box.X, box.Y, box.Width, box.Height), bitmap.Width, bitmap.Height),
                matched.Value.Score);
        }

        string combined = string.Join(" ", regions.Select(region => region.Text));
        double bestScore = regions.Length == 0 ? 0 : regions.Max(region => region.Score);
        return (combined, null, bestScore);
    }

    private static bool ContainsExpectedText(string? text, string normalizedExpected)
    {
        return NormalizeOcrText(text).Contains(normalizedExpected, StringComparison.Ordinal);
    }

    private static Mat PrepareRecognitionMat(Mat source)
    {
        if (source.Empty())
            return source.Clone();

        Mat prepared = source.Clone();

        int targetHeight = 48;
        if (prepared.Height > 0 && prepared.Height < targetHeight)
        {
            double ratio = targetHeight / (double)prepared.Height;
            int targetWidth = Math.Clamp((int)Math.Round(prepared.Width * ratio), 32, 420);
            Mat resized = new();
            Cv2.Resize(prepared, resized, new OpenCvSharp.Size(targetWidth, targetHeight), 0, 0, InterpolationFlags.Cubic);
            prepared.Dispose();
            prepared = resized;
        }

        return prepared;
    }

    private static List<Rectangle> FindCandidateTextBoxes(Bitmap bitmap)
    {
        using Mat source = BitmapToBgrMat(bitmap);
        if (source.Empty())
            return new List<Rectangle>();

        Mat[] channels = Cv2.Split(source);
        try
        {
            using Mat maxRg = new();
            using Mat maxRgb = new();
            Cv2.Max(channels[0], channels[1], maxRg);
            Cv2.Max(maxRg, channels[2], maxRgb);

            using Mat mask = new();
            Cv2.Threshold(maxRgb, mask, 130, 255, ThresholdTypes.Binary);

            using Mat closeKernel = Cv2.GetStructuringElement(MorphShapes.Rect, new OpenCvSharp.Size(7, 3));
            using Mat dilateKernel = Cv2.GetStructuringElement(MorphShapes.Rect, new OpenCvSharp.Size(5, 3));
            Cv2.MorphologyEx(mask, mask, MorphTypes.Close, closeKernel);
            Cv2.Dilate(mask, mask, dilateKernel);

            using Mat labels = new();
            using Mat stats = new();
            using Mat centroids = new();

            int count = Cv2.ConnectedComponentsWithStats(mask, labels, stats, centroids);
            List<Rectangle> boxes = new();

            for (int i = 1; i < count; i++)
            {
                int x = stats.Get<int>(i, 0);
                int y = stats.Get<int>(i, 1);
                int width = stats.Get<int>(i, 2);
                int height = stats.Get<int>(i, 3);
                int area = stats.Get<int>(i, 4);

                if (width < 8 || height < 7 || area < 18)
                    continue;

                if (width > bitmap.Width * 0.85 || height > bitmap.Height * 0.45)
                    continue;

                boxes.Add(ClampRectangle(new Rectangle(x, y, width, height), bitmap.Width, bitmap.Height));
            }

            return boxes
                .OrderByDescending(box => box.Width * box.Height)
                .ToList();
        }
        finally
        {
            foreach (Mat channel in channels)
                channel.Dispose();
        }
    }

    private static Rectangle ExpandRectangle(Rectangle rectangle, int padX, int padY, int maxWidth, int maxHeight)
    {
        int left = Math.Max(0, rectangle.Left - padX);
        int top = Math.Max(0, rectangle.Top - padY);
        int right = Math.Min(maxWidth, rectangle.Right + padX);
        int bottom = Math.Min(maxHeight, rectangle.Bottom + padY);

        return Rectangle.FromLTRB(left, top, right, bottom);
    }

    private static Rectangle ClampRectangle(Rectangle rect, int width, int height)
    {
        int left = Math.Clamp(rect.Left, 0, Math.Max(0, width - 1));
        int top = Math.Clamp(rect.Top, 0, Math.Max(0, height - 1));
        int right = Math.Clamp(rect.Right, left + 1, width);
        int bottom = Math.Clamp(rect.Bottom, top + 1, height);

        return Rectangle.FromLTRB(left, top, right, bottom);
    }

    private static Mat BitmapToBgrMat(Bitmap bitmap)
    {
        Mat mat = BitmapConverter.ToMat(bitmap);

        if (mat.Empty())
            return mat;

        if (mat.Channels() == 4)
        {
            Mat converted = new();
            Cv2.CvtColor(mat, converted, ColorConversionCodes.BGRA2BGR);
            mat.Dispose();
            return converted;
        }

        if (mat.Channels() == 1)
        {
            Mat converted = new();
            Cv2.CvtColor(mat, converted, ColorConversionCodes.GRAY2BGR);
            mat.Dispose();
            return converted;
        }

        return mat;
    }

    private void EnsurePaddleEngine()
    {
        SharedPaddleOcrService.EnsureReady();
    }

    private static string NormalizeOcrText(string? rawText)
    {
        if (string.IsNullOrWhiteSpace(rawText))
            return string.Empty;

        string prepared = rawText
            .Replace('0', 'O')
            .Replace('1', 'I')
            .Replace('|', 'I')
            .Replace('!', 'I')
            .Replace('Đ', 'D')
            .Replace('đ', 'D')
            .ToUpperInvariant()
            .Normalize(NormalizationForm.FormD);

        StringBuilder builder = new(prepared.Length);
        foreach (char ch in prepared)
        {
            UnicodeCategory category = CharUnicodeInfo.GetUnicodeCategory(ch);
            if (category == UnicodeCategory.NonSpacingMark)
                continue;

            if (char.IsLetter(ch))
                builder.Append(ch);
        }

        return builder.ToString().Normalize(NormalizationForm.FormC);
    }

    public void Dispose()
    {
        // The shared OCR engine lives for the lifetime of the application.
    }
}

public readonly record struct StopDetectionResult(
    bool IsFound,
    double Score,
    int X,
    int Y,
    int Width,
    int Height,
    ScreenRegion? ScanRegion)
{
    public static StopDetectionResult Found(double score, int x, int y, int width, int height)
    {
        return new(true, Math.Clamp(score, 0, 1), x, y, width, height, null);
    }

    public static StopDetectionResult NotFound(double score)
    {
        return new(false, Math.Clamp(score, 0, 1), 0, 0, 0, 0, null);
    }

    public StopDetectionResult WithScanRegion(ScreenRegion scanRegion)
    {
        return this with { ScanRegion = scanRegion };
    }
}

public readonly record struct OcrTextDetectionResult(
    string Text,
    double Score,
    int X,
    int Y,
    int Width,
    int Height,
    ScreenRegion ScanRegion);
