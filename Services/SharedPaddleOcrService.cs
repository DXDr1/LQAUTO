using System;
using System.Linq;
using System.Threading.Tasks;
using OpenCvSharp;
using Sdcb.PaddleInference;
using Sdcb.PaddleOCR;
using Sdcb.PaddleOCR.Models.Local;

namespace LQAUTO.Services;

/// <summary>
/// Owns the single PaddleOCR engine shared by MAYTINH, CAUCA and RUADA.
/// Paddle inference is serialized because the native engine is not safe to run
/// concurrently from multiple modules.
/// </summary>
public static class SharedPaddleOcrService
{
    private static readonly object SyncRoot = new();
    private static readonly Lazy<Task> WarmUpTask = new(
        () => Task.Run(WarmUpCore),
        System.Threading.LazyThreadSafetyMode.ExecutionAndPublication);

    private static PaddleOcrAll? _paddle;
    private static PaddleOcrRecognizer? _recognizer;

    public static Task WarmUpAsync() => WarmUpTask.Value;

    public static void EnsureReady()
    {
        WarmUpAsync().GetAwaiter().GetResult();
    }

    public static string RunFull(Mat image)
    {
        EnsureReady();
        lock (SyncRoot)
        {
            return _paddle!.Run(image).Text ?? string.Empty;
        }
    }

    public static string RunRecognition(Mat image)
    {
        EnsureReady();
        lock (SyncRoot)
        {
            return _recognizer!.Run(image).Text ?? string.Empty;
        }
    }

    public static (string Text, float Score) RunRecognitionWithScore(Mat image)
    {
        EnsureReady();
        lock (SyncRoot)
        {
            PaddleOcrRecognizerResult result = _recognizer!.Run(image);
            return (result.Text ?? string.Empty, result.Score);
        }
    }

    public static (string Text, float Score) RunFullWithScore(Mat image)
    {
        EnsureReady();
        lock (SyncRoot)
        {
            PaddleOcrResult result = _paddle!.Run(image);
            float score = result.Regions.Length == 0 ? 0 : result.Regions.Max(region => region.Score);
            return (result.Text ?? string.Empty, score);
        }
    }

    public static SharedOcrRegion[] RunFullRegions(Mat image)
    {
        EnsureReady();
        lock (SyncRoot)
        {
            return _paddle!.Run(image).Regions
                .Select(region => new SharedOcrRegion(region.Text ?? string.Empty, region.Score, region.Rect))
                .ToArray();
        }
    }

    private static void WarmUpCore()
    {
        lock (SyncRoot)
        {
            if (_paddle != null)
                return;

            Environment.SetEnvironmentVariable("OMP_NUM_THREADS", "2");
            Environment.SetEnvironmentVariable("MKL_NUM_THREADS", "2");
            Environment.SetEnvironmentVariable("OPENBLAS_NUM_THREADS", "2");
            Environment.SetEnvironmentVariable("NUMEXPR_NUM_THREADS", "2");
            Cv2.SetNumThreads(1);

            // Sdcb.PaddleOCR.Models.LocalV5 3.3.1 only embeds the mobile_zh_rec
            // V5 resource. LatinV5 points at a non-existent embedded model and
            // faults the shared warm-up task, causing every OCR caller to return
            // NotFound. ChineseV5 includes Latin letters/digits and is the actual
            // V5 model shipped by this package.
            var model = LocalFullModels.ChineseV5;
            _paddle = new PaddleOcrAll(model, PaddleDevice.Mkldnn())
            {
                AllowRotateDetection = false,
                Enable180Classification = false
            };
            _recognizer = new PaddleOcrRecognizer(model.RecognizationModel, PaddleDevice.Mkldnn());

            // Force native runtime and recognition kernels to initialize while the
            // app is idle instead of delaying the first module action.
            using Mat probe = new(48, 128, MatType.CV_8UC3, Scalar.All(255));
            _ = _recognizer.Run(probe);
        }
    }
}

public readonly record struct SharedOcrRegion(string Text, float Score, RotatedRect Rect);
