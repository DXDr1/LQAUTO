using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using OpenCvSharp;
using OpenCvSharp.Extensions;

namespace LQAUTO.Modules.CauCa;

public class ArrowDetectionResult
{
    public string Direction { get; set; } = string.Empty;

    public int X { get; set; }

    public int Y { get; set; }

    public double Score { get; set; }

    public double Scale { get; set; } = 1.0;

    public int Width { get; set; }

    public int Height { get; set; }
}


public class ArrowDetector
{
    private readonly List<ArrowTemplate> _templates = new();

    public double LastBestScore { get; private set; }

    public ArrowDetector()
    {
        LoadTemplate("LEFT", "left.png");
        LoadTemplate("RIGHT", "right.png");
        LoadTemplate("UP", "up.png");
        LoadTemplate("DOWN", "down.png");
    }

    public bool IsReady()
    {
        return _templates.Count > 0;
    }

    public List<ArrowDetectionResult> DetectArrows(Bitmap screenshot, double matchThreshold, double resolutionScale)
    {
        LastBestScore = 0;
        if (_templates.Count == 0)
        {
            return new List<ArrowDetectionResult>();
        }

        using Mat source = BitmapConverter.ToMat(screenshot);
        using Mat sourceGray = ConvertToGray(source);

        if (sourceGray.Empty())
        {
            return new List<ArrowDetectionResult>();
        }

        List<ArrowDetectionResult> bestPartial = new();
        foreach (double scale in BuildResolutionScaleList(resolutionScale))
        {
            List<ArrowDetectionResult> scaleResults = new();
            foreach (ArrowTemplate arrowTemplate in _templates)
            {
                Mat scaledTemplate = GetScaledTemplate(arrowTemplate, scale);
                Mat scaledMask = GetScaledMask(arrowTemplate, scale);

                if (scaledTemplate.Empty())
                {
                    continue;
                }

                if (sourceGray.Width < scaledTemplate.Width || sourceGray.Height < scaledTemplate.Height)
                {
                    continue;
                }

                using Mat matchResult = new Mat();

                Cv2.MatchTemplate(
                    sourceGray,
                    scaledTemplate,
                    matchResult,
                    TemplateMatchModes.SqDiffNormed,
                    scaledMask);

                int maxMatchesPerTemplateScale = 5;
                int foundCount = 0;

                while (foundCount < maxMatchesPerTemplateScale)
                {
                    Cv2.MinMaxLoc(
                        matchResult,
                        out double minVal,
                        out _,
                        out OpenCvSharp.Point minLoc,
                        out _);

                    if (!double.IsFinite(minVal) || minVal < 0)
                        break;

                    double score = 1.0 - Math.Min(1.0, minVal);
                    LastBestScore = Math.Max(LastBestScore, score);

                    if (score < matchThreshold)
                    {
                        break;
                    }

                    scaleResults.Add(new ArrowDetectionResult
                    {
                        Direction = arrowTemplate.Direction,
                        X = minLoc.X,
                        Y = minLoc.Y,
                        Score = score,
                        Scale = scale,
                        Width = scaledTemplate.Width,
                        Height = scaledTemplate.Height
                    });

                    foundCount++;

                    int clearLeft = Math.Max(0, minLoc.X - scaledTemplate.Width / 2);
                    int clearTop = Math.Max(0, minLoc.Y - scaledTemplate.Height / 2);
                    int clearWidth = Math.Min(scaledTemplate.Width * 2, matchResult.Width - clearLeft);
                    int clearHeight = Math.Min(scaledTemplate.Height * 2, matchResult.Height - clearTop);

                    if (clearWidth <= 0 || clearHeight <= 0)
                    {
                        break;
                    }

                    Rect clearRect = new Rect(clearLeft, clearTop, clearWidth, clearHeight);
                    Cv2.Rectangle(matchResult, clearRect, new Scalar(1), -1);
                }
            }

            List<ArrowDetectionResult> merged = MergeAndSortResults(scaleResults);
            if (merged.Count == 5)
                return merged;

            if (IsBetterPartial(merged, bestPartial))
                bestPartial = merged;
        }

        return bestPartial;
    }

    private static IEnumerable<double> BuildResolutionScaleList(double resolutionScale)
    {
        double exact = Math.Round(Math.Clamp(resolutionScale, 0.40, 2.00), 3);
        yield return exact;
        yield return Math.Round(Math.Clamp(exact - 0.02, 0.40, 2.00), 3);
        yield return Math.Round(Math.Clamp(exact + 0.02, 0.40, 2.00), 3);
    }

    private static Mat GetScaledTemplate(ArrowTemplate template, double scale)
    {
        if (!template.ScaledImages.TryGetValue(scale, out Mat? scaled))
        {
            scaled = ResizeTemplate(template.Image, scale);
            template.ScaledImages[scale] = scaled;
        }

        return scaled;
    }

    private static Mat GetScaledMask(ArrowTemplate template, double scale)
    {
        if (!template.ScaledMasks.TryGetValue(scale, out Mat? scaled))
        {
            scaled = ResizeTemplate(template.Mask, scale, InterpolationFlags.Nearest);
            template.ScaledMasks[scale] = scaled;
        }

        return scaled;
    }

    private static bool IsBetterPartial(List<ArrowDetectionResult> candidate, List<ArrowDetectionResult> current)
    {
        if (candidate.Count != current.Count)
            return candidate.Count > current.Count;

        return candidate.Sum(item => item.Score) > current.Sum(item => item.Score);
    }

    private static List<ArrowDetectionResult> MergeAndSortResults(List<ArrowDetectionResult> results)
    {
        List<ArrowDetectionResult> sorted = results
            .OrderByDescending(item => item.Score)
            .ToList();

        List<ArrowDetectionResult> merged = new List<ArrowDetectionResult>();

        foreach (ArrowDetectionResult result in sorted)
        {
            bool isDuplicate = merged.Any(existing =>
                Math.Abs(existing.X - result.X) <= 18 &&
                Math.Abs(existing.Y - result.Y) <= 18);

            if (!isDuplicate)
            {
                merged.Add(result);
            }
        }

        return merged
            .OrderBy(item => item.X)
            .ThenByDescending(item => item.Score)
            .ToList();
    }

    private void LoadTemplate(string direction, string fileName)
    {
        string templatePath = FindTemplatePath(fileName);

        if (!File.Exists(templatePath))
        {
            return;
        }

        using Mat template = Cv2.ImRead(templatePath, ImreadModes.Unchanged);

        if (template.Empty())
        {
            return;
        }

        Mat gray = ConvertToGray(template);
        Mat mask;
        if (template.Channels() == 4)
        {
            mask = new Mat();
            Cv2.ExtractChannel(template, mask, 3);
            // At lower resolutions, translucent edge pixels are composited with
            // the game background and no longer retain the template RGB value.
            // Match only the solid arrow body; transparent/soft fringe pixels
            // are treated as absent.
            Cv2.Threshold(mask, mask, 160, 255, ThresholdTypes.Binary);
        }
        else
        {
            mask = new Mat(template.Size(), MatType.CV_8UC1, Scalar.All(255));
        }

        _templates.Add(new ArrowTemplate
        {
            Direction = direction,
            Image = gray,
            Mask = mask
        });
    }

    private static Mat ResizeTemplate(Mat template, double scale, InterpolationFlags interpolation = InterpolationFlags.Area)
    {
        int width = Math.Max(1, (int)Math.Round(template.Width * scale));
        int height = Math.Max(1, (int)Math.Round(template.Height * scale));

        if (width < 4 || height < 4)
        {
            return new Mat();
        }

        Mat resized = new Mat();
        Cv2.Resize(template, resized, new OpenCvSharp.Size(width, height), 0, 0, interpolation);

        return resized;
    }

    private static Mat ConvertToGray(Mat source)
    {
        Mat gray = new Mat();

        if (source.Channels() == 4)
        {
            Cv2.CvtColor(source, gray, ColorConversionCodes.BGRA2GRAY);
        }
        else if (source.Channels() == 3)
        {
            Cv2.CvtColor(source, gray, ColorConversionCodes.BGR2GRAY);
        }
        else
        {
            gray = source.Clone();
        }

        return gray;
    }

    private static string FindTemplatePath(string fileName)
    {
        string path1 = Path.Combine(
            Directory.GetCurrentDirectory(),
            "Modules",
            "CauCa",
            "Templates",
            fileName);

        if (File.Exists(path1))
        {
            return path1;
        }

        string path2 = Path.Combine(
            Directory.GetCurrentDirectory(),
            "Modules",
            "CAUCA",
            "Templates",
            fileName);

        if (File.Exists(path2))
        {
            return path2;
        }

        string path3 = Path.Combine(
            AppContext.BaseDirectory,
            "Modules",
            "CauCa",
            "Templates",
            fileName);

        if (File.Exists(path3))
        {
            return path3;
        }

        string path4 = Path.Combine(
            AppContext.BaseDirectory,
            "Modules",
            "CAUCA",
            "Templates",
            fileName);

        return path4;
    }

    private class ArrowTemplate
    {
        public string Direction { get; set; } = string.Empty;

        public Mat Image { get; set; } = new Mat();

        public Mat Mask { get; set; } = new Mat();

        public Dictionary<double, Mat> ScaledImages { get; } = new();

        public Dictionary<double, Mat> ScaledMasks { get; } = new();
    }
}
