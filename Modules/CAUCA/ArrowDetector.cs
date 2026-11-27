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

    public int Width { get; set; }

    public int Height { get; set; }

    public double Score { get; set; }

    public double Scale { get; set; } = 1.0;
}


public class ArrowDetector
{
    private const double MinScale = 0.60;
    private const double MaxScale = 1.50;
    private const double ScaleStep = 0.05;
    private readonly List<ArrowTemplate> _templates = new();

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

    public List<ArrowDetectionResult> DetectArrows(Bitmap screenshot, double matchThreshold)
    {
        List<ArrowDetectionResult> results = new List<ArrowDetectionResult>();

        if (_templates.Count == 0)
        {
            return results;
        }

        using Mat source = BitmapConverter.ToMat(screenshot);
        using Mat sourceGray = ConvertToGray(source);

        if (sourceGray.Empty())
        {
            return results;
        }

        foreach (ArrowTemplate arrowTemplate in _templates)
        {
            foreach (double scale in BuildScaleList())
            {
                using Mat scaledTemplate = ResizeTemplate(arrowTemplate.Image, scale);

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
                    TemplateMatchModes.CCoeffNormed);

                int maxMatchesPerTemplateScale = 10;
                int foundCount = 0;

                while (foundCount < maxMatchesPerTemplateScale)
                {
                    Cv2.MinMaxLoc(
                        matchResult,
                        out _,
                        out double maxVal,
                        out _,
                        out OpenCvSharp.Point maxLoc);

                    if (maxVal < matchThreshold)
                    {
                        break;
                    }

                    results.Add(new ArrowDetectionResult
                    {
                        Direction = arrowTemplate.Direction,
                        X = maxLoc.X,
                        Y = maxLoc.Y,
                        Width = scaledTemplate.Width,
                        Height = scaledTemplate.Height,
                        Score = maxVal,
                        Scale = scale
                    });

                    foundCount++;

                    int clearLeft = Math.Max(0, maxLoc.X - scaledTemplate.Width / 2);
                    int clearTop = Math.Max(0, maxLoc.Y - scaledTemplate.Height / 2);
                    int clearWidth = Math.Min(scaledTemplate.Width * 2, matchResult.Width - clearLeft);
                    int clearHeight = Math.Min(scaledTemplate.Height * 2, matchResult.Height - clearTop);

                    if (clearWidth <= 0 || clearHeight <= 0)
                    {
                        break;
                    }

                    Rect clearRect = new Rect(clearLeft, clearTop, clearWidth, clearHeight);
                    Cv2.Rectangle(matchResult, clearRect, new Scalar(0), -1);
                }
            }
        }

        return MergeAndSortResults(results);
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

        _templates.Add(new ArrowTemplate
        {
            Direction = direction,
            Image = gray
        });
    }

    private static Mat ResizeTemplate(Mat template, double scale)
    {
        int width = Math.Max(1, (int)Math.Round(template.Width * scale));
        int height = Math.Max(1, (int)Math.Round(template.Height * scale));

        if (width < 4 || height < 4)
        {
            return new Mat();
        }

        Mat resized = new Mat();
        Cv2.Resize(template, resized, new OpenCvSharp.Size(width, height), 0, 0, InterpolationFlags.Area);

        return resized;
    }

    private static double[] BuildScaleList()
    {
        int count = (int)Math.Round((MaxScale - MinScale) / ScaleStep) + 1;
        double[] scales = new double[count];

        for (int index = 0; index < count; index++)
        {
            scales[index] = Math.Round(MinScale + ScaleStep * index, 2);
        }

        return scales;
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
    }
}
