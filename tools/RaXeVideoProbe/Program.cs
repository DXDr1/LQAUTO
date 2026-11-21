using OpenCvSharp;
using OpenCvSharp.Extensions;
using LQAUTO.Modules.CauCa;
using LQAUTO.Modules.RaXe;

string videoPath = args.Length > 0 ? args[0] : "";
string outputDir = args.Length > 1 ? args[1] : Path.Combine(AppContext.BaseDirectory, "frames");

if (string.IsNullOrWhiteSpace(videoPath) || !File.Exists(videoPath))
{
    Console.Error.WriteLine("Missing video path.");
    return 2;
}

Directory.CreateDirectory(outputDir);

using VideoCapture capture = new(videoPath);
if (!capture.IsOpened())
{
    Console.Error.WriteLine("Cannot open video.");
    return 3;
}

double fps = capture.Fps;
int frameCount = (int)capture.Get(VideoCaptureProperties.FrameCount);
int width = (int)capture.Get(VideoCaptureProperties.FrameWidth);
int height = (int)capture.Get(VideoCaptureProperties.FrameHeight);
int maxScanFrames = args.Length > 2 && int.TryParse(args[2], out int parsedMaxFrames) ? parsedMaxFrames : frameCount;
int scanStep = args.Length > 3 && int.TryParse(args[3], out int parsedStep) ? Math.Max(1, parsedStep) : 1;
int scanStartFrame = args.Length > 4 && int.TryParse(args[4], out int parsedStart) ? Math.Clamp(parsedStart, 0, frameCount - 1) : 0;
maxScanFrames = Math.Clamp(maxScanFrames, 1, frameCount);
int scanEndFrame = Math.Clamp(scanStartFrame + maxScanFrames, 1, frameCount);
Console.WriteLine($"fps={fps:0.###} frames={frameCount} size={width}x{height}");

int[] sampleFrames =
[
    0,
    frameCount / 8,
    frameCount / 4,
    frameCount * 3 / 8,
    frameCount / 2,
    frameCount * 5 / 8,
    frameCount * 3 / 4,
    frameCount * 7 / 8,
    Math.Max(0, frameCount - 1)
];

using Mat frame = new();
foreach (int index in sampleFrames.Distinct().Where(i => i >= 0 && i < frameCount))
{
    capture.Set(VideoCaptureProperties.PosFrames, index);
    if (!capture.Read(frame) || frame.Empty())
        continue;

    string path = Path.Combine(outputDir, $"frame-{index:D6}.png");
    Cv2.ImWrite(path, frame);
    Console.WriteLine(path);

    int size = Math.Max(80, (int)Math.Round(Math.Min(frame.Width, frame.Height) * 0.22));
    int x = Math.Max(0, (frame.Width - size) / 2);
    int y = Math.Max(0, (frame.Height - size) / 2);
    Rect cropRect = new(x, y, Math.Min(size, frame.Width - x), Math.Min(size, frame.Height - y));
    using Mat crop = new(frame, cropRect);
    string cropPath = Path.Combine(outputDir, $"frame-{index:D6}-crop.png");
    Cv2.ImWrite(cropPath, crop);

    using var bitmap = BitmapConverter.ToBitmap(crop);
    int softRed = 0;
    int maxR = 0;
    int maxScore = int.MinValue;
    System.Drawing.Color bestColor = System.Drawing.Color.Empty;
    for (int py = 0; py < bitmap.Height; py++)
    {
        for (int px = 0; px < bitmap.Width; px++)
        {
            System.Drawing.Color c = bitmap.GetPixel(px, py);
            int score = c.R * 2 - c.G - c.B;
            if (c.R > maxR)
                maxR = c.R;
            if (score > maxScore)
            {
                maxScore = score;
                bestColor = c;
            }
            if (c.R >= 90 && c.R - c.G >= 35 && c.R - c.B >= 25)
                softRed++;
        }
    }
    ScreenRegion region = new()
    {
        X = x,
        Y = y,
        Width = crop.Width,
        Height = crop.Height
    };
    RaXeDetectionResult result = new RaXeDetector().DetectBitmap(bitmap, region);
    Console.WriteLine($"  crop redProbe={softRed} maxR={maxR} best=({bestColor.R},{bestColor.G},{bestColor.B}) score={maxScore}");
    Console.WriteLine($"  detect should={result.ShouldPress} conf={result.Confidence:0.000} angle={result.IndicatorAngle} target={result.TargetStartAngle}-{result.TargetEndAngle} dist={result.TargetDistanceDegrees} targetBins={result.TargetAngleBins} red={result.RedPixels} reason={result.Reason}");
}

Console.WriteLine("full-scan:");
int hitCount = 0;
using Mat scanFrame = new();
for (int index = scanStartFrame; index < scanEndFrame; index += scanStep)
{
    capture.Set(VideoCaptureProperties.PosFrames, index);
    if (!capture.Read(scanFrame) || scanFrame.Empty())
        continue;

    int size = Math.Max(80, (int)Math.Round(Math.Min(scanFrame.Width, scanFrame.Height) * 0.22));
    int x = Math.Max(0, (scanFrame.Width - size) / 2);
    int y = Math.Max(0, (scanFrame.Height - size) / 2);
    Rect cropRect = new(x, y, Math.Min(size, scanFrame.Width - x), Math.Min(size, scanFrame.Height - y));
    using Mat crop = new(scanFrame, cropRect);
    using var bitmap = BitmapConverter.ToBitmap(crop);
    ScreenRegion region = new() { X = x, Y = y, Width = crop.Width, Height = crop.Height };
    RaXeDetectionResult result = new RaXeDetector().DetectBitmap(bitmap, region);
    if (index >= 100 && index <= 125)
    {
        string cropPath = Path.Combine(outputDir, $"scan-{index:D6}-crop.png");
        Cv2.ImWrite(cropPath, crop);
    }

    if (result.ShouldPress)
    {
        hitCount++;
        string hitCropPath = Path.Combine(outputDir, $"hit-{index:D6}-crop.png");
        Cv2.ImWrite(hitCropPath, crop);
        Console.WriteLine($"  hit frame={index} t={index / fps:0.000}s conf={result.Confidence:0.000} angle={result.IndicatorAngle} target={result.TargetStartAngle}-{result.TargetEndAngle} dist={result.TargetDistanceDegrees} targetBins={result.TargetAngleBins} red={result.RedPixels}");
    }
    else if (index >= 100 && index <= 125)
    {
        Console.WriteLine($"  sample frame={index} t={index / fps:0.000}s should={result.ShouldPress} conf={result.Confidence:0.000} angle={result.IndicatorAngle} target={result.TargetStartAngle}-{result.TargetEndAngle} dist={result.TargetDistanceDegrees} targetBins={result.TargetAngleBins} red={result.RedPixels} reason={result.Reason}");
    }
    else if (((scanStep == 1 && result.TargetAngleBins > 0) || index % 10 == 0) && result.IndicatorAngle >= 0)
    {
        string sampleCropPath = Path.Combine(outputDir, $"sample-{index:D6}-crop.png");
        Cv2.ImWrite(sampleCropPath, crop);
        Console.WriteLine($"  sample frame={index} t={index / fps:0.000}s angle={result.IndicatorAngle} target={result.TargetStartAngle}-{result.TargetEndAngle} dist={result.TargetDistanceDegrees} targetBins={result.TargetAngleBins} red={result.RedPixels}");
    }
}

Console.WriteLine($"hits={hitCount}");

return 0;
