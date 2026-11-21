using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using OpenCvSharp;
using OpenCvSharp.Extensions;
using LQAUTO.Services;

namespace LQAUTO.Modules.MayTinh;

public sealed class MayTinhOcrService : IDisposable
{
    public bool IsReady => true;

    public string MissingDataMessage => "PaddleOCR không khởi tạo được. Kiểm tra NuGet PaddleOCR/runtime khi build.";

    public void WarmUp()
    {
        SharedPaddleOcrService.EnsureReady();
    }

    public Rectangle? FindBottomTextBox(Bitmap source)
    {
        List<Rectangle> boxes = FindBrightTextBoxesFast(source)
            .OrderByDescending(box => box.Bottom)
            .ThenBy(box => box.Left)
            .ToList();

        return boxes.Count == 0 ? null : boxes[0];
    }

    public MayTinhWordDetection? DetectBottomWord(Bitmap source, int scale, float minConfidence)
    {
        return DetectBottomWord(source, scale, minConfidence, null);
    }

    public MayTinhWordDetection? DetectBottomWord(Bitmap source, int scale, float minConfidence, Rectangle? preferredBox)
    {
        _ = Math.Clamp(scale, 1, 5);
        minConfidence = Math.Clamp(minConfidence, 0, 100);

        try
        {
            EnsurePaddleEngine();

            // Runtime path: CPU saver. Do NOT run full-frame PaddleOCR here.
            // OpenCV finds text blobs cheaply; PaddleOCR only reads the lowest useful crop.
            List<Rectangle> boxes = new();

            if (preferredBox.HasValue && preferredBox.Value.Width > 0 && preferredBox.Value.Height > 0)
            {
                boxes.Add(preferredBox.Value);
            }
            else
            {
                boxes.AddRange(FindBrightTextBoxesFast(source)
                    .OrderByDescending(box => box.Bottom)
                    .ThenBy(box => box.Left)
                    .Take(1));
            }

            foreach (Rectangle box in boxes)
            {
                Rectangle expandedBox = ExpandRectangle(box, 7, 5, source.Width, source.Height);

                if (expandedBox.Width < 12 || expandedBox.Height < 8)
                {
                    continue;
                }

                using Bitmap cropped = source.Clone(expandedBox, PixelFormat.Format24bppRgb);
                MayTinhWordDetection? detectedWord = ReadSinglePaddleWord(cropped, expandedBox, minConfidence);

                if (detectedWord != null && detectedWord.Text.Length >= 2)
                {
                    return detectedWord;
                }
            }

            return null;
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"PaddleOCR lỗi: {ex.Message}", ex);
        }
    }

    public List<MayTinhWordDetection> DetectWords(Bitmap source, int scale, float minConfidence)
    {
        _ = Math.Clamp(scale, 1, 5);
        minConfidence = Math.Clamp(minConfidence, 0, 100);

        try
        {
            EnsurePaddleEngine();

            return DetectWordsByPaddleCandidateBoxes(source, minConfidence)
                .Where(word => word.Text.Length >= 2)
                .OrderByDescending(word => word.Bottom)
                .ThenBy(word => word.X)
                .ToList();
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"PaddleOCR lỗi: {ex.Message}", ex);
        }
    }

    public string ReadScreenText(Bitmap source, int scale)
    {
        _ = Math.Clamp(scale, 1, 5);

        try
        {
            EnsurePaddleEngine();

            using Mat mat = BitmapToMat(source);

            return SharedPaddleOcrService.RunFull(mat);
        }
        catch
        {
            return string.Empty;
        }
    }

    private static Mat BitmapToMat(Bitmap bitmap)
    {
        Mat mat = BitmapConverter.ToMat(bitmap);

        if (mat.Empty())
        {
            return mat;
        }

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

    private List<MayTinhWordDetection> DetectWordsByPaddleCandidateBoxes(Bitmap source, float minConfidence)
    {
        List<Rectangle> boxes = FindBrightTextBoxesFast(source);
        List<MayTinhWordDetection> words = new();

        foreach (Rectangle box in boxes)
        {
            Rectangle textBox = FindInnerTextRectangle(source, box);
            Rectangle expandedBox = ExpandRectangle(textBox, 8, 6, source.Width, source.Height);

            using Bitmap cropped = source.Clone(expandedBox, PixelFormat.Format24bppRgb);
            MayTinhWordDetection? detectedWord = ReadSinglePaddleWord(cropped, expandedBox, minConfidence);

            if (detectedWord != null)
            {
                words.Add(detectedWord);
            }
        }

        return words;
    }

    private MayTinhWordDetection? ReadSinglePaddleWord(Bitmap cropped, Rectangle sourceBox, float minConfidence)
    {
        using Mat sourceMat = BitmapToMat(cropped);
        using Mat mat = PrepareRecognitionMat(sourceMat);

        string rawText;

        // Recognition-only path: OpenCV has already found/cropped the text box.
        // This avoids PaddleOcrAll.Run(), which would run the full OCR pipeline again.
        rawText = SharedPaddleOcrService.RunRecognition(mat);

        string text = NormalizeWord(rawText);
        float confidence = 100f;

        if (text.Length < 2 || confidence < minConfidence)
        {
            return null;
        }

        return new MayTinhWordDetection
        {
            Text = text,
            X = sourceBox.X,
            Y = sourceBox.Y,
            Width = sourceBox.Width,
            Height = sourceBox.Height,
            Confidence = confidence
        };
    }

    private static Mat PrepareRecognitionMat(Mat source)
    {
        if (source.Empty())
        {
            return source.Clone();
        }

        Mat prepared = source.Clone();

        if (prepared.Channels() == 4)
        {
            Mat converted = new();
            Cv2.CvtColor(prepared, converted, ColorConversionCodes.BGRA2BGR);
            prepared.Dispose();
            prepared = converted;
        }
        else if (prepared.Channels() == 1)
        {
            Mat converted = new();
            Cv2.CvtColor(prepared, converted, ColorConversionCodes.GRAY2BGR);
            prepared.Dispose();
            prepared = converted;
        }

        int targetHeight = 48;
        if (prepared.Height > 0 && prepared.Height < targetHeight)
        {
            double ratio = targetHeight / (double)prepared.Height;
            int targetWidth = Math.Clamp((int)Math.Round(prepared.Width * ratio), 32, 480);
            Mat resized = new();
            Cv2.Resize(prepared, resized, new OpenCvSharp.Size(targetWidth, targetHeight), 0, 0, InterpolationFlags.Cubic);
            prepared.Dispose();
            prepared = resized;
        }

        return prepared;
    }

    private static Rectangle ClampRectangle(Rectangle rect, int width, int height)
    {
        int left = Math.Clamp(rect.Left, 0, Math.Max(0, width - 1));
        int top = Math.Clamp(rect.Top, 0, Math.Max(0, height - 1));
        int right = Math.Clamp(rect.Right, left + 1, width);
        int bottom = Math.Clamp(rect.Bottom, top + 1, height);

        return Rectangle.FromLTRB(left, top, right, bottom);
    }

    private static List<Rectangle> FindBrightTextBoxesFast(Bitmap source)
    {
        using Mat mat = BitmapToMat(source);

        if (mat.Empty())
        {
            return new List<Rectangle>();
        }

        using Mat gray = new();
        Cv2.CvtColor(mat, gray, ColorConversionCodes.BGR2GRAY);

        using Mat mask = new();
        Cv2.Threshold(gray, mask, 130, 255, ThresholdTypes.Binary);

        // Join letters in the same word, but keep different falling words separated.
        using Mat closeKernel = Cv2.GetStructuringElement(MorphShapes.Rect, new OpenCvSharp.Size(9, 3));
        using Mat dilateKernel = Cv2.GetStructuringElement(MorphShapes.Rect, new OpenCvSharp.Size(7, 3));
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

            if (width < 14 || height < 8 || area < 20)
            {
                continue;
            }

            if (width > Math.Max(260, source.Width * 0.75) || height > Math.Max(80, source.Height * 0.28))
            {
                continue;
            }

            Rectangle box = ClampRectangle(new Rectangle(x, y, width, height), source.Width, source.Height);
            boxes.Add(box);
        }

        return MergeNearbyBoxes(boxes, 10, 6)
            .OrderByDescending(box => box.Bottom)
            .ThenBy(box => box.Left)
            .ToList();
    }

    private static List<Rectangle> MergeNearbyBoxes(List<Rectangle> boxes, int inflateX, int inflateY)
    {
        if (boxes.Count <= 1)
        {
            return boxes;
        }

        List<Rectangle> merged = new();

        foreach (Rectangle box in boxes.OrderBy(box => box.Top).ThenBy(box => box.Left))
        {
            bool wasMerged = false;

            for (int i = 0; i < merged.Count; i++)
            {
                Rectangle existing = merged[i];
                Rectangle expanded = Rectangle.Inflate(existing, inflateX, inflateY);

                if (!expanded.IntersectsWith(box) && !expanded.Contains(box) && !box.Contains(existing))
                {
                    continue;
                }

                merged[i] = Rectangle.Union(existing, box);
                wasMerged = true;
                break;
            }

            if (!wasMerged)
            {
                merged.Add(box);
            }
        }

        return merged.Count == boxes.Count ? merged : MergeNearbyBoxes(merged, inflateX, inflateY);
    }

    private static Rectangle ExpandRectangle(Rectangle rectangle, int padX, int padY, int maxWidth, int maxHeight)
    {
        int left = Math.Max(0, rectangle.Left - padX);
        int top = Math.Max(0, rectangle.Top - padY);
        int right = Math.Min(maxWidth, rectangle.Right + padX);
        int bottom = Math.Min(maxHeight, rectangle.Bottom + padY);

        return Rectangle.FromLTRB(left, top, right, bottom);
    }

    private static Rectangle FindInnerTextRectangle(Bitmap source, Rectangle labelBox)
    {
        int safeLeft = Math.Min(labelBox.Right - 1, labelBox.Left + Math.Max(4, labelBox.Width / 12));
        int safeTop = Math.Min(labelBox.Bottom - 1, labelBox.Top + Math.Max(3, labelBox.Height / 7));
        int safeRight = Math.Max(safeLeft + 1, labelBox.Right - Math.Max(4, labelBox.Width / 12));
        int safeBottom = Math.Max(safeTop + 1, labelBox.Bottom - Math.Max(3, labelBox.Height / 7));

        int left = source.Width;
        int top = source.Height;
        int right = -1;
        int bottom = -1;
        int brightPixels = 0;

        for (int y = safeTop; y < safeBottom; y++)
        {
            for (int x = safeLeft; x < safeRight; x++)
            {
                if (!IsBrightTextPixel(source.GetPixel(x, y)))
                {
                    continue;
                }

                left = Math.Min(left, x);
                top = Math.Min(top, y);
                right = Math.Max(right, x);
                bottom = Math.Max(bottom, y);
                brightPixels++;
            }
        }

        if (right <= left || bottom <= top || brightPixels < 8)
        {
            return ExpandRectangle(
                Rectangle.FromLTRB(safeLeft, safeTop, safeRight, safeBottom),
                2,
                2,
                source.Width,
                source.Height);
        }

        return ExpandRectangle(
            Rectangle.FromLTRB(left, top, right + 1, bottom + 1),
            8,
            5,
            source.Width,
            source.Height);
    }

private static bool IsBrightTextPixel(Color color)
    {
        int max = Math.Max(color.R, Math.Max(color.G, color.B));
        int min = Math.Min(color.R, Math.Min(color.G, color.B));
        int brightness = (color.R + color.G + color.B) / 3;

        return brightness >= 135 && max - min <= 90;
    }

    private static readonly string[] KnownComputerWords =
    [
        "NEWSGROUP",
        "CONCATENATION",
        "SUBDIRECTORY",
        "SNAPSHOT",
        "CYBERCRIME",
        "SUPPORT",
        "RATIO",
        "PRODUCT",
        "LOOPHOLE",
        "VERTICAL",
        "HORIZONTAL",
        "TERMINAL",
        "EXTERNAL",
        "MICROPROCESSOR",
        "THUMBNAIL",
        "SAMPLE"
    ];

    private static string NormalizeWord(string? rawText)
    {
        if (string.IsNullOrWhiteSpace(rawText))
        {
            return string.Empty;
        }

        char[] chars = rawText
            .Trim()
            .Where(char.IsLetter)
            .Select(char.ToUpperInvariant)
            .ToArray();

        string text = new string(chars);

        return CorrectKnownComputerWord(text);
    }

    private static string CorrectKnownComputerWord(string text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length < 3)
        {
            return text;
        }

        string? bestWord = null;
        int bestDistance = int.MaxValue;

        foreach (string knownWord in KnownComputerWords)
        {
            int lengthDifference = Math.Abs(knownWord.Length - text.Length);

            if (lengthDifference > 2)
            {
                continue;
            }

            int distance = GetLevenshteinDistance(text, knownWord);

            if (distance < bestDistance)
            {
                bestDistance = distance;
                bestWord = knownWord;
            }
        }

        if (bestWord == null)
        {
            return text;
        }

        int maxAllowedDistance = text.Length <= 5 ? 1 : 2;

        return bestDistance <= maxAllowedDistance ? bestWord : text;
    }

    private static int GetLevenshteinDistance(string left, string right)
    {
        int[,] distances = new int[left.Length + 1, right.Length + 1];

        for (int i = 0; i <= left.Length; i++)
        {
            distances[i, 0] = i;
        }

        for (int j = 0; j <= right.Length; j++)
        {
            distances[0, j] = j;
        }

        for (int i = 1; i <= left.Length; i++)
        {
            for (int j = 1; j <= right.Length; j++)
            {
                int cost = left[i - 1] == right[j - 1] ? 0 : 1;

                distances[i, j] = Math.Min(
                    Math.Min(distances[i - 1, j] + 1, distances[i, j - 1] + 1),
                    distances[i - 1, j - 1] + cost);
            }
        }

        return distances[left.Length, right.Length];
    }

    public void Dispose()
    {
        // The shared OCR engine lives for the lifetime of the application.
    }
}
