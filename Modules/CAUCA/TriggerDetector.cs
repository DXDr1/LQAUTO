using System;
using System.Drawing;
using System.IO;
using OpenCvSharp;
using OpenCvSharp.Extensions;

namespace LQAUTO.Modules.CauCa;

public class TriggerDetector
{
    private const double MinScale = 0.60;
    private const double MaxScale = 1.50;
    private const double ScaleStep = 0.05;
    private readonly Mat? _templateGray;

    public double MatchThreshold { get; set; } = 0.80;

    public double LastScore { get; private set; }

    public double LastScale { get; private set; } = 1.0;

    public TriggerDetector()
    {
        string templatePath = FindTemplatePath();

        if (!File.Exists(templatePath))
        {
            return;
        }

        using Mat template = Cv2.ImRead(templatePath, ImreadModes.Unchanged);

        if (template.Empty())
        {
            return;
        }

        _templateGray = ConvertToGray(template);
    }

    public bool IsReady()
    {
        return _templateGray != null && !_templateGray.Empty();
    }

    public bool DetectCheckingWounds(Bitmap screenshot)
    {
        LastScore = 0;
        LastScale = 1.0;

        if (_templateGray == null || _templateGray.Empty())
        {
            return false;
        }

        using Mat source = BitmapConverter.ToMat(screenshot);
        using Mat sourceGray = ConvertToGray(source);

        if (sourceGray.Empty())
        {
            return false;
        }

        bool detected = false;

        foreach (double scale in BuildScaleList())
        {
            using Mat scaledTemplate = ResizeTemplate(_templateGray, scale);

            if (scaledTemplate.Empty())
            {
                continue;
            }

            if (sourceGray.Width < scaledTemplate.Width || sourceGray.Height < scaledTemplate.Height)
            {
                continue;
            }

            using Mat result = new Mat();

            Cv2.MatchTemplate(
                sourceGray,
                scaledTemplate,
                result,
                TemplateMatchModes.CCoeffNormed);

            Cv2.MinMaxLoc(
                result,
                out _,
                out double maxVal,
                out _,
                out _);

            if (maxVal > LastScore)
            {
                LastScore = maxVal;
                LastScale = scale;
            }

            if (maxVal >= MatchThreshold)
            {
                detected = true;
            }
        }

        return detected;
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

    private static string FindTemplatePath()
    {
        string fileName = "checking_wounds.png";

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
}
