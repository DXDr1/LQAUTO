using System;
using System.Drawing;
using System.IO;
using OpenCvSharp;
using OpenCvSharp.Extensions;

namespace LQAUTO.Modules.CauCa;

public sealed class SharkDetector : IDisposable
{
    private const double MatchThreshold = 0.90;
    private static readonly double[] Scales = [0.60, 0.70, 0.80, 0.90, 1.00, 1.10, 1.20, 1.35, 1.50];
    private readonly Mat _template = new();
    private readonly Mat _mask = new();

    public SharkDetector()
    {
        string path = FindTemplatePath();
        if (!File.Exists(path))
            return;

        using Mat original = Cv2.ImRead(path, ImreadModes.Unchanged);
        if (original.Empty())
            return;

        if (original.Channels() == 4)
        {
            Cv2.CvtColor(original, _template, ColorConversionCodes.BGRA2BGR);
            Cv2.ExtractChannel(original, _mask, 3);
            // Ignore translucent anti-aliased fringe pixels: their RGB values
            // are unstable after composition and create misleading matches.
            Cv2.Threshold(_mask, _mask, 96, 255, ThresholdTypes.Binary);
        }
        else
        {
            original.CopyTo(_template);
            _mask = new Mat(original.Size(), MatType.CV_8UC1, Scalar.All(255));
        }
    }

    public bool IsReady => !_template.Empty() && !_mask.Empty();

    public bool IsSharkPresent(Bitmap screenshot, out double bestScore)
    {
        bestScore = 0;
        if (!IsReady)
            return false;

        using Mat sourceRaw = BitmapConverter.ToMat(screenshot);
        using Mat source = new();
        if (sourceRaw.Channels() == 4)
            Cv2.CvtColor(sourceRaw, source, ColorConversionCodes.BGRA2BGR);
        else if (sourceRaw.Channels() == 1)
            Cv2.CvtColor(sourceRaw, source, ColorConversionCodes.GRAY2BGR);
        else
            sourceRaw.CopyTo(source);

        foreach (double scale in Scales)
        {
            int width = Math.Max(4, (int)Math.Round(_template.Width * scale));
            int height = Math.Max(4, (int)Math.Round(_template.Height * scale));
            if (source.Width < width || source.Height < height)
                continue;

            using Mat scaledTemplate = new();
            using Mat scaledMask = new();
            Cv2.Resize(_template, scaledTemplate, new OpenCvSharp.Size(width, height), 0, 0, InterpolationFlags.Area);
            Cv2.Resize(_mask, scaledMask, new OpenCvSharp.Size(width, height), 0, 0, InterpolationFlags.Nearest);

            using Mat result = new();
            Cv2.MatchTemplate(source, scaledTemplate, result, TemplateMatchModes.SqDiffNormed, scaledMask);
            Cv2.MinMaxLoc(result, out double difference, out _, out OpenCvSharp.Point matchLocation, out _);

            // SQDIFF measures actual masked pixel difference instead of merely
            // correlating shapes. Convert it to an intuitive similarity score.
            if (!double.IsFinite(difference) || difference < 0)
                continue;

            double score = 1.0 - Math.Min(1.0, difference);

            using Mat candidate = new(source, new Rect(matchLocation.X, matchLocation.Y, width, height));
            Cv2.MeanStdDev(candidate, out _, out Scalar candidateStdDev, scaledMask);
            double contrast = (candidateStdDev.Val0 + candidateStdDev.Val1 + candidateStdDev.Val2) / 3.0;
            if (contrast < 8.0)
                continue;

            bestScore = Math.Max(bestScore, score);

            if (bestScore >= MatchThreshold)
                return true;
        }

        return false;
    }

    public void Dispose()
    {
        _template.Dispose();
        _mask.Dispose();
    }

    private static string FindTemplatePath()
    {
        string relative = Path.Combine("Modules", "CAUCA", "Templates", "shark.png");
        string current = Path.Combine(Directory.GetCurrentDirectory(), relative);
        return File.Exists(current) ? current : Path.Combine(AppContext.BaseDirectory, relative);
    }
}
