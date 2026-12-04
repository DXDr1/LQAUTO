using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using LQAUTO.Core;
using LQAUTO.FiveMServices;
using LQAUTO.Modules.CanhBao;
using LQAUTO.Modules.RuaDa;

namespace LQAUTO.Modules.CauCa;

public partial class CauCaView : UserControl
{
    private const int CastPromptScanDelayMinMs = 500;
    private const int CastPromptScanDelayMaxMs = 1000;
    private const int CastPromptScanDurationMs = 1200;
    private static readonly string[] SupportedFishNames =
    [
        "Cá Hồng Vịnh",
        "Cá Hồi Chấm",
        "Cá Nục Heo",
        "Cá Răng Dao",
        "Cá Tuyết",
        "Cá Mập",
        "Cá Cơm",
        "Cá Mú",
        "Cá Hồi",
        "Cá Ngừ"
    ];

    private CauCaSettings _settings;
    private readonly CauCaFoodWaterScanner _foodWaterScanner;
    private CancellationTokenSource? _scanCancellation;
    private ArrowDetector? _arrowDetector;
    private Task<ArrowDetector>? _arrowDetectorLoadTask;
    private RuaDaStopDetector? _sharkTextDetector;
    private Task<RuaDaStopDetector>? _sharkTextDetectorLoadTask;
    private RuaDaStopDetector? _castPromptDetector;
    private Task<RuaDaStopDetector>? _castPromptDetectorLoadTask;
    private bool _isScanning;
    private bool _isPressingKeys;
    private bool _isLoadingUi;
    private bool _isRecordingHotkey;
    private DateTime _nextScanAllowed = DateTime.MinValue;
    private string _lastStatusText = string.Empty;
    private DateTime _lastStatusUpdateUtc = DateTime.MinValue;
    private ArrowHudWindow? _arrowHudWindow;
    private long _scanCycle;
    private long _loopNumber;
    private bool _waitForArrowPromptClear;
    private bool _stopAfterCurrentLoop;
    private bool _stopOcrCheckInProgress;
    private bool _moduleEnabled;
    private int _currentPhase;

    public bool IsScanning => _isScanning;

    public bool IsModuleEnabled => _moduleEnabled;

    public bool LastSharkDetected { get; private set; }

    public CauCaView()
    {
        InitializeComponent();

        _settings = CauCaSettings.Load();
        _foodWaterScanner = new CauCaFoodWaterScanner();
        WarmUpArrowDetector();
        WarmUpSharkTextDetector();
        WarmUpCastPromptDetector();
        LoadSettingsToUi();
        BindAutoSaveEvents();
    }

    private void WarmUpSharkTextDetector()
    {
        _sharkTextDetectorLoadTask ??= Task.Run(() =>
        {
            var detector = new RuaDaStopDetector();
            detector.WarmUp();
            return detector;
        });
        _sharkTextDetectorLoadTask.ContinueWith(task =>
        {
            if (task.Status == TaskStatus.RanToCompletion)
                _sharkTextDetector = task.Result;
        });
    }

    private RuaDaStopDetector? GetReadySharkTextDetector()
    {
        if (_sharkTextDetector != null)
            return _sharkTextDetector;

        if (_sharkTextDetectorLoadTask is { IsCompletedSuccessfully: true })
            _sharkTextDetector = _sharkTextDetectorLoadTask.Result;

        return _sharkTextDetector;
    }

    private void WarmUpArrowDetector()
    {
        _arrowDetectorLoadTask ??= Task.Run(() => new ArrowDetector());
        _arrowDetectorLoadTask.ContinueWith(task =>
        {
            if (task.Status == TaskStatus.RanToCompletion)
                _arrowDetector = task.Result;
        });
    }

    private ArrowDetector? GetReadyArrowDetector()
    {
        if (_arrowDetector != null)
            return _arrowDetector;

        if (_arrowDetectorLoadTask is { IsCompletedSuccessfully: true })
            _arrowDetector = _arrowDetectorLoadTask.Result;

        return _arrowDetector;
    }

    private void WarmUpCastPromptDetector()
    {
        _castPromptDetectorLoadTask ??= Task.Run(() =>
        {
            var detector = new RuaDaStopDetector();
            detector.WarmUp();
            return detector;
        });
        _castPromptDetectorLoadTask.ContinueWith(task =>
        {
            if (task.Status == TaskStatus.RanToCompletion)
                _castPromptDetector = task.Result;
        });
    }

    private RuaDaStopDetector? GetReadyCastPromptDetector()
    {
        if (_castPromptDetector != null)
            return _castPromptDetector;

        if (_castPromptDetectorLoadTask is { IsCompletedSuccessfully: true })
            _castPromptDetector = _castPromptDetectorLoadTask.Result;

        return _castPromptDetector;
    }

    public bool StartScanningFromModuleToggle()
    {
        SaveUiToSettings();

        if (_isScanning)
        {
            _moduleEnabled = true;
            _stopAfterCurrentLoop = false;
            StatusText.Text = "Module đã bật lại • tiếp tục quét";
            SetActivity("P1", "Tiếp tục module", "Đã hủy yêu cầu tắt sau loop");
            return true;
        }

        ArrowDetector? detector = GetReadyArrowDetector();
        if (detector == null)
        {
            StatusText.Text = "Đang tải template mũi tên...";
            return false;
        }

        if (!detector.IsReady())
        {
            StatusText.Text = "Không tìm thấy template mũi tên";
            return false;
        }

        if (_settings.Region == null)
        {
            StatusText.Text = "Vui lòng chọn vùng nhận diện trước";
            return false;
        }

        if (_settings.SharkOcrRegion == null)
        {
            StatusText.Text = "Vui lòng chọn vùng OCR thông tin cá trước";
            return false;
        }

        _scanCancellation = new CancellationTokenSource();
        _isScanning = true;
        _moduleEnabled = true;
        LastSharkDetected = false;
        _waitForArrowPromptClear = false;
        _stopAfterCurrentLoop = false;
        _stopOcrCheckInProgress = false;
        UpdateFishingAlertOverrides();
        StatusText.Text = "Đang quét...";
        SetActivity("P1", "Quét mũi tên", "Đã nạp template • bắt đầu loop mới");
        UpdateArrowHudVisibility();

        _ = ScanLoopAsync(_scanCancellation.Token);
        return true;
    }

    public void StopScanningFromModuleToggle()
    {
        SaveUiToSettings();
        _moduleEnabled = false;

        if (!_isScanning)
        {
            StopScanning();
            StatusText.Text = "Đã dừng";
            SetActivity("00", "Đã dừng", "HUD đã ẩn • không còn quét màn hình");
            return;
        }

        if (_isScanning && _isPressingKeys && _currentPhase <= 5)
        {
            _stopAfterCurrentLoop = true;
            StatusText.Text = $"MODULE ĐÃ TẮT • đang hoàn tất bấm phím loop #{_loopNumber}";
            SetActivity("STOP", "Module đã chuyển sang OFF", $"Loop #{_loopNumber} chỉ tiếp tục đến hết P5 • bỏ qua P6–P10");
            return;
        }

        if (_isScanning && _isPressingKeys)
        {
            StopScanning();
            StatusText.Text = "MODULE ĐÃ TẮT • đã qua P5 nên dừng ngay";
            SetActivity("00", "Đã dừng", "Không thực hiện thêm phase nào sau P5 • HUD đã ẩn");
            return;
        }

        if (_stopOcrCheckInProgress)
            return;

        _stopOcrCheckInProgress = true;
        StatusText.Text = "MODULE ĐÃ TẮT • đang kiểm tra OCR [E]";
        SetActivity("STOP", "Module đã chuyển sang OFF", "Ngoài loop P4–P10 • tiến trình nền đang OCR [E]");
        _ = CheckCastPromptBeforeStoppingAsync();
    }

    private async Task CheckCastPromptBeforeStoppingAsync()
    {
        try
        {
            StopDetectionResult result = StopDetectionResult.NotFound(0);
            ScreenRegion? region = _settings.CastPromptOcrRegion;
            RuaDaStopDetector? detector = GetReadyCastPromptDetector();

            if (region != null && detector == null && _castPromptDetectorLoadTask != null)
            {
                try
                {
                    detector = await _castPromptDetectorLoadTask.WaitAsync(TimeSpan.FromSeconds(12));
                    _castPromptDetector = detector;
                }
                catch
                {
                    detector = null;
                }
            }

            if (region != null && detector != null)
            {
                double threshold = Math.Clamp(ParseDoubleOrDefault(_settings.OcrMatchThreshold, 80), 1, 100) / 100.0;
                result = await Task.Run(() => detector.DetectText("E", region, threshold));
                if (result.IsFound)
                    await UpdateCastPromptHudAsync(region, result);
            }

            if (!_isScanning || _moduleEnabled)
                return;

            if (_isPressingKeys && _currentPhase > 5)
            {
                StopScanning();
                await SetStatusAsync("MODULE ĐÃ TẮT • loop đã qua P5 nên dừng ngay", force: true);
                await SetActivityAsync("00", "Đã dừng", "Không thực hiện thêm phase nào sau P5 • HUD đã ẩn");
                return;
            }

            // A loop can begin while this one-shot OCR is running. In that race,
            // finish only its arrow-key phase, then stop before P6.
            if (_isPressingKeys || result.IsFound)
            {
                _stopAfterCurrentLoop = true;
                string reason = result.IsFound ? "OCR [E] = DETECT" : "loop vừa bắt đầu";
                await SetStatusAsync("MODULE ĐÃ TẮT • chờ hoàn tất bước bấm phím", force: true);
                await SetActivityAsync("STOP", "Module đang OFF", $"{reason} • tiến trình nền chỉ tiếp tục đến hết P5");
                return;
            }

            StopScanning();
            await SetStatusAsync("OCR [E] không phát hiện • đã tắt module", force: true);
            await SetActivityAsync("00", "Đã dừng ngay", "Không ở trong loop • OCR [E] = NOT DETECT • HUD đã ẩn");
        }
        finally
        {
            _stopOcrCheckInProgress = false;
        }
    }

    private async Task ScanLoopAsync(CancellationToken token)
    {
        int scanInterval = Math.Max(1, ParseIntOrDefault(_settings.ScanInterval, 200));

        while (!token.IsCancellationRequested)
        {
            try
            {
                if (_isPressingKeys)
                {
                    await Task.Delay(50, token);
                    continue;
                }

                if (DateTime.UtcNow < _nextScanAllowed)
                {
                    await Task.Delay(50, token);
                    continue;
                }

                double matchThreshold = Math.Clamp(ParseDoubleOrDefault(_settings.MatchThreshold, 80), 1, 100) / 100.0;

                if (_settings.Region == null)
                {
                    await SetStatusAsync("Vui lòng chọn vùng nhận diện trước", force: true);
                    StopScanning();
                    return;
                }

                ScreenRegion scanRegion = _settings.Region;
                long cycle = ++_scanCycle;
                await SetActivityAsync("P1", "Quét mũi tên", $"Frame #{cycle} • chu kỳ {scanInterval}ms");
                using Bitmap capture = ScreenCaptureService.CaptureRegion(scanRegion);

                ArrowDetector? detector = GetReadyArrowDetector();
                if (detector == null)
                {
                    await Task.Delay(100, token);
                    continue;
                }

                await SetActivityAsync("P2", "Detect mũi tên", $"Frame #{cycle} • ngưỡng {matchThreshold:P0}");
                List<ArrowDetectionResult> arrows = detector.DetectArrows(capture, matchThreshold);
                string scaleText = GetBestArrowScaleText(arrows);
                await UpdateArrowHudAsync(scanRegion, arrows);

                if (arrows.Count > 0)
                {
                    await Dispatcher.UIThread.InvokeAsync(() =>
                    {
                        RegionText.Text = $"Vùng: {scanRegion} | Scale: {scaleText}";
                    });
                }

                string arrowText = FormatArrows(arrows);
                int bestScorePercent = GetBestArrowScorePercent(arrows);

                if (arrows.Count != 5)
                    _waitForArrowPromptClear = false;

                if (arrows.Count == 5 && !_isPressingKeys && !_waitForArrowPromptClear)
                {
                    _waitForArrowPromptClear = true;
                    long loop = ++_loopNumber;
                    await SetStatusAsync($"Mũi tên xuất hiện | Score: {bestScorePercent}% | Scale: {scaleText} | Arrows: {arrowText}");
                    await SetActivityAsync("P3", "Ghi thứ tự mũi tên", $"Loop #{loop} • {arrowText} • score {bestScorePercent}%");
                    bool continueToNextLoop = await RunFishingLoopAsync(loop, arrows.ToList(), token);
                    if (_stopAfterCurrentLoop)
                    {
                        StopScanning();
                        await SetStatusAsync($"Đã bấm xong phím của loop #{loop} và dừng hẳn", force: true);
                        await SetActivityAsync("00", "Đã dừng sau P5", $"Loop #{loop} đã bấm xong chuỗi mũi tên • P6–P10 đã bỏ qua • HUD đã ẩn");
                        return;
                    }

                    if (!continueToNextLoop)
                        return;
                }
                else
                {
                    await SetStatusAsync($"Đang quét mũi tên | thấy {arrows.Count}/5 | Score: {bestScorePercent}%");
                    await SetActivityAsync("P2", "Detect mũi tên", $"Frame #{cycle} • thấy {arrows.Count}/5 • {arrowText} • score {bestScorePercent}%");
                }

                await Task.Delay(scanInterval, token);
            }
            catch (TaskCanceledException)
            {
                return;
            }
            catch (Exception ex)
            {
                await SetStatusAsync($"Lỗi quét: {ex.Message}", force: true);
                StopScanning();
                return;
            }
        }
    }

    private async Task<bool> RunFishingLoopAsync(long loop, List<ArrowDetectionResult> arrows, CancellationToken token)
    {
        _isPressingKeys = true;
        MinigameActivityState.SetActive("CAUCA", true, 3000);

        try
        {
            int detectDelayMin = Math.Max(0, ParseIntOrDefault(_settings.DetectDelayMin, 1000));
            int detectDelayMax = Math.Max(detectDelayMin, ParseIntOrDefault(_settings.DetectDelayMax, 1500));
            int keyDelayMin = Math.Max(0, ParseIntOrDefault(_settings.KeyDelayMin, 50));
            int keyDelayMax = Math.Max(keyDelayMin, ParseIntOrDefault(_settings.KeyDelayMax, 100));
            int afterDelayMin = Math.Max(0, ParseIntOrDefault(_settings.AfterDelayMin, 2000));
            int afterDelayMax = Math.Max(afterDelayMin, ParseIntOrDefault(_settings.AfterDelayMax, 2500));

            await SetActivityAsync("P4", "Tạm ngưng quét mũi tên", $"Loop #{loop} • đã khóa chuỗi {FormatArrows(arrows)}");
            int detectDelay = RandomRange(detectDelayMin, detectDelayMax);
            await DelayWithActivityAsync("P4", "Tạm ngưng quét mũi tên", detectDelay, $"Loop #{loop} • chuẩn bị bấm {FormatArrows(arrows)}", token);
            for (int index = 0; index < arrows.Count; index++)
            {
                ArrowDetectionResult arrow = arrows[index];
                await SetActivityAsync("P5", "Bấm phím mũi tên", $"Loop #{loop} • phím {index + 1}/{arrows.Count}: {arrow.Direction}");
                await KeyboardInputService.PressArrowSequenceAsync([arrow], 0, 0, token);
                if (index < arrows.Count - 1)
                    await DelayWithActivityAsync("P5", "Chờ phím kế tiếp", RandomRange(keyDelayMin, keyDelayMax), $"Loop #{loop} • đã nhấn {index + 1}/{arrows.Count}", token);
            }
            await ClearArrowHudAsync();

            if (_stopAfterCurrentLoop)
            {
                await SetActivityAsync("P5", "Đã bấm xong chuỗi phím", $"Loop #{loop} • yêu cầu tắt đang chờ • bỏ qua P6–P10");
                return true;
            }

            int finalKeyDelay = RandomRange(afterDelayMin, afterDelayMax);
            bool sharkDetected = await ScanForSharkAsync(loop, finalKeyDelay, token);
            bool stopCastForShark = sharkDetected && _settings.SharkDetectionEnabled;

            await SetActivityAsync(
                "P7",
                "Đánh giá tên cá",
                $"Loop #{loop} • Cá Mập {(sharkDetected ? "TRUE" : "FALSE")} • dừng quăng mồi {(_settings.SharkDetectionEnabled ? "BẬT" : "TẮT")}");

            if (sharkDetected)
                RuaDaSoundEffectPlayer.Play(_settings.CastPromptSoundEffect);

            if (stopCastForShark)
            {
                await SetStatusAsync($"CÁ MẬP TRUE | Đã bỏ phím cuối của loop #{loop}", force: true);
                await SetActivityAsync("P10", "Kết thúc loop do có cá mập", $"Loop #{loop} • không bấm phím cuối • đã cảnh báo 1 lần • module tiếp tục chạy");
                return true;
            }

            if (sharkDetected)
            {
                await SetStatusAsync($"CÁ MẬP TRUE | Đã cảnh báo • vẫn quăng mồi ở loop #{loop}", force: true);
                await SetActivityAsync("P7", "Cá Mập TRUE nhưng vẫn tiếp tục", $"Loop #{loop} • đã cảnh báo 1 lần • chức năng dừng quăng mồi đang TẮT");
            }

            List<string> consumed = await SatisfyFoodAndWaterAsync(loop, token);

            await SetActivityAsync("P9", "Bấm phím cuối", $"Loop #{loop} • gửi phím {_settings.FinalKey}");
            await KeyboardInputService.PressFinalKeyAsync(_settings.FinalKey, token);
            DateTime castPressedUtc = DateTime.UtcNow;

            _nextScanAllowed = DateTime.UtcNow;
            bool? castPromptFound = await VerifyCastPromptAsync(castPressedUtc, token);
            if (castPromptFound == false)
            {
                await SetActivityAsync("P9", "OCR không thấy [E]", $"Loop #{loop} • phát cảnh báo 1 lần • không bấm lại phím cuối");
                RuaDaSoundEffectPlayer.Play(_settings.CastPromptSoundEffect);
            }

            string consumeStatus = consumed.Count == 0
                ? "Không cần ăn/uống"
                : $"Đã {string.Join(" + ", consumed)}";
            string promptStatus = castPromptFound switch
            {
                true => "OCR: thấy [E] - không cảnh báo",
                false => "OCR: không thấy [E] - đã phát cảnh báo 1 lần",
                null => "OCR [E]: chưa cấu hình vùng",
            };
            await SetStatusAsync($"Đã bấm đủ 5 mũi tên: {FormatArrows(arrows)} | {consumeStatus} | Phím quăng mồi: {_settings.FinalKey} | {promptStatus}", force: true);
            await SetActivityAsync("P10", "Kết thúc loop", $"Loop #{loop} hoàn tất • {consumeStatus} • {promptStatus} • bắt đầu loop mới");
            return true;
        }
        finally
        {
            _isPressingKeys = false;
            MinigameActivityState.SetActive("CAUCA", false);
        }
    }

    private async Task<bool> ScanForSharkAsync(long loop, int durationMs, CancellationToken token)
    {
        LastSharkDetected = false;

        RuaDaStopDetector? detector = GetReadySharkTextDetector();
        if (detector == null && _sharkTextDetectorLoadTask != null)
        {
            detector = await _sharkTextDetectorLoadTask.WaitAsync(TimeSpan.FromSeconds(12), token);
            _sharkTextDetector = detector;
        }

        if (detector == null)
            throw new InvalidOperationException("Không khởi tạo được OCR chữ Cá Mập.");

        if (_settings.SharkOcrRegion == null)
            throw new InvalidOperationException("Vùng OCR thông tin cá chưa được cấu hình.");

        DateTime deadline = DateTime.UtcNow.AddMilliseconds(Math.Max(0, durationMs));
        do
        {
            token.ThrowIfCancellationRequested();
            int remainingMs = Math.Max(0, (int)Math.Ceiling((deadline - DateTime.UtcNow).TotalMilliseconds));
            await SetActivityAsync("P6", "Đang kiểm tra tên cá", $"Loop #{loop} • còn {remainingMs}ms • luôn quét tên cá");

            List<OcrTextDetectionResult> rawTexts = await Task.Run(
                () => detector.DetectTextRegions(_settings.SharkOcrRegion),
                token);
            List<OcrTextDetectionResult> fishTexts = rawTexts
                .Select(item => TryMatchFishName(item.Text, out string canonicalName)
                    ? item with { Text = canonicalName }
                    : (OcrTextDetectionResult?)null)
                .Where(item => item.HasValue)
                .Select(item => item!.Value)
                .ToList();
            await UpdateOcrHudAsync(_settings.SharkOcrRegion, fishTexts);
            if (fishTexts.Count > 0)
            {
                await SetActivityAsync(
                    "P6",
                    "Đã đọc tên cá",
                    $"Loop #{loop} • {string.Join(", ", fishTexts.Select(item => $"{item.Text}: {(string.Equals(item.Text, "Cá Mập", StringComparison.Ordinal) ? "TRUE" : "FALSE")}"))}");
            }

            OcrTextDetectionResult? sharkText = fishTexts
                .Where(item => string.Equals(item.Text, "Cá Mập", StringComparison.Ordinal))
                .OrderByDescending(item => item.Score)
                .Cast<OcrTextDetectionResult?>()
                .FirstOrDefault();
            if (sharkText.HasValue)
            {
                LastSharkDetected = true;
                return true;
            }

            remainingMs = (int)(deadline - DateTime.UtcNow).TotalMilliseconds;
            if (remainingMs <= 0)
                break;

            await Task.Delay(Math.Min(100, remainingMs), token);
        }
        while (DateTime.UtcNow < deadline);

        return false;
    }

    private static bool TryMatchFishName(string? ocrText, out string canonicalName)
    {
        string? exactMatch = SupportedFishNames.FirstOrDefault(
            fishName => RuaDaStopDetector.MatchesExpectedText(ocrText, fishName));
        if (exactMatch != null)
        {
            canonicalName = exactMatch;
            return true;
        }

        (string Name, double Similarity) bestMatch = SupportedFishNames
            .Select(fishName => (fishName, RuaDaStopDetector.GetTextMatchSimilarity(ocrText, fishName)))
            .OrderByDescending(match => match.Item2)
            .First();

        // Tolerate one common OCR character error in short labels and up to two
        // in longer labels, while still rejecting unrelated HUD text.
        if (bestMatch.Similarity >= 0.78)
        {
            canonicalName = bestMatch.Name;
            return true;
        }

        canonicalName = string.Empty;
        return false;
    }

    private async Task<List<string>> SatisfyFoodAndWaterAsync(long loop, CancellationToken token)
    {
        int consumeDelay = Math.Max(0, ParseIntOrDefault(_settings.ConsumeDelay, 6000));
        List<string> consumed = [];
        int checkNumber = 0;

        while (true)
        {
            token.ThrowIfCancellationRequested();
            checkNumber++;
            // Scan independently here. Previously this read CanhBaoAlertState,
            // which stayed empty unless the CẢNH BÁO module was also open.
            (int? foodPercent, int? waterPercent) = await Task.Run(
                _foodWaterScanner.Measure,
                token);
            bool foodLow = _settings.AutoEatEnabled && IsAtOrBelowThreshold(foodPercent, _settings.EatThreshold);
            bool waterLow = _settings.AutoDrinkEnabled && IsAtOrBelowThreshold(waterPercent, _settings.DrinkThreshold);

            await SetActivityAsync(
                "P8",
                "Check thức ăn / nước uống",
                $"Loop #{loop} • lần #{checkNumber} • thức ăn {FormatPercent(foodPercent)} ({(foodLow ? "THẤP" : "OK")}) • nước {FormatPercent(waterPercent)} ({(waterLow ? "THẤP" : "OK")})");

            if (!foodLow && !waterLow)
                return consumed;

            if (foodLow)
            {
                await SetActivityAsync("P8", "Đang ăn", $"Loop #{loop} • thức ăn {FormatPercent(foodPercent)} ≤ {_settings.EatThreshold}% • phím {_settings.EatKey}");
                await KeyboardInputService.PressFinalKeyAsync(_settings.EatKey, token);
                consumed.Add($"ăn ({_settings.EatKey})");
                if (consumeDelay > 0)
                {
                    CanhBaoCooldownVisualState.Start(consumeDelay / 1000.0);
                    await DelayWithActivityAsync("P8", "Chờ sau khi ăn", consumeDelay, $"Loop #{loop} • sẽ check lại", token);
                }

                continue;
            }

            if (waterLow)
            {
                await SetActivityAsync("P8", "Đang uống", $"Loop #{loop} • nước {FormatPercent(waterPercent)} ≤ {_settings.DrinkThreshold}% • phím {_settings.DrinkKey}");
                await KeyboardInputService.PressFinalKeyAsync(_settings.DrinkKey, token);
                consumed.Add($"uống ({_settings.DrinkKey})");
                if (consumeDelay > 0)
                {
                    CanhBaoCooldownVisualState.Start(consumeDelay / 1000.0);
                    await DelayWithActivityAsync("P8", "Chờ sau khi uống", consumeDelay, $"Loop #{loop} • sẽ check lại", token);
                }
            }
        }
    }

    private static string FormatPercent(int? value) => value.HasValue ? $"{value.Value}%" : "N/A";

    private async Task<bool?> VerifyCastPromptAsync(DateTime castPressedUtc, CancellationToken token)
    {
        if (_settings.CastPromptOcrRegion == null)
        {
            await SetActivityAsync("P9", "Bỏ qua OCR [E]", "Chưa cấu hình vùng OCR");
            return null;
        }

        RuaDaStopDetector? detector = GetReadyCastPromptDetector();
        if (detector == null && _castPromptDetectorLoadTask != null)
        {
            try
            {
                detector = await _castPromptDetectorLoadTask.WaitAsync(TimeSpan.FromSeconds(12), token);
                _castPromptDetector = detector;
            }
            catch
            {
                // A configured check must never silently become "not configured".
                // Treat an unavailable OCR engine as a failed verification so the
                // retry and warning sound still execute.
                return false;
            }
        }

        if (detector == null)
            return false;

        // The [E] prompt is not rendered immediately after pressing the cast key.
        // Wait 0.5-1 second before starting OCR, then keep the original 1.2-second
        // observation window so PaddleOCR has enough time for multiple samples.
        int scanDelayMs = RandomRange(CastPromptScanDelayMinMs, CastPromptScanDelayMaxMs);
        DateTime scanStart = castPressedUtc.AddMilliseconds(scanDelayMs);
        int waitForScanMs = (int)Math.Ceiling((scanStart - DateTime.UtcNow).TotalMilliseconds);
        if (waitForScanMs > 0)
            await DelayWithActivityAsync("P9", "Chờ prompt [E] xuất hiện", waitForScanMs, "OCR chỉ hoạt động trong P9", token);

        DateTime deadline = DateTime.UtcNow.AddMilliseconds(CastPromptScanDurationMs);
        do
        {
            token.ThrowIfCancellationRequested();
            await SetActivityAsync("P9", "Đang OCR ký tự [E]", $"Còn {Math.Max(0, (int)(deadline - DateTime.UtcNow).TotalMilliseconds)}ms");
            StopDetectionResult result = await Task.Run(
                () => detector.DetectText(
                    "E",
                    _settings.CastPromptOcrRegion,
                    Math.Clamp(ParseDoubleOrDefault(_settings.OcrMatchThreshold, 80), 1, 100) / 100.0),
                token);
            if (result.IsFound)
            {
                await UpdateCastPromptHudAsync(_settings.CastPromptOcrRegion, result);
                return true;
            }

            int remainingMs = (int)(deadline - DateTime.UtcNow).TotalMilliseconds;
            if (remainingMs <= 0)
                break;

            await Task.Delay(Math.Min(100, remainingMs), token);
        }
        while (DateTime.UtcNow < deadline);

        return false;
    }

    private async void SelectRegion_Click(object? sender, RoutedEventArgs e)
    {
        SaveUiToSettings();

        Window? mainWindow = GetMainWindow();
        if (mainWindow == null)
        {
            StatusText.Text = "Không tìm thấy cửa sổ chính";
            return;
        }

        RegionSelectorWindow? selectorWindow = null;

        try
        {
            StatusText.Text = "Đang chọn vùng...";
            selectorWindow = new RegionSelectorWindow();
            Task<ScreenRegion?> selectTask = selectorWindow.SelectRegionAsync();

            mainWindow.Hide();
            ScreenRegion? selectedRegion = await selectTask;
            mainWindow.Show();
            mainWindow.Activate();

            if (selectedRegion == null)
            {
                StatusText.Text = "Đã hủy chọn vùng";
                return;
            }

            _settings.Region = selectedRegion;
            SaveUiToSettings();

            RegionText.Text = $"Vùng: {_settings.Region}";
            StatusText.Text = "Đã chọn và lưu vùng";
        }
        catch (Exception ex)
        {
            mainWindow.Show();
            mainWindow.Activate();
            StatusText.Text = $"Lỗi chọn vùng: {ex.Message}";

            try { selectorWindow?.Close(); }
            catch { }
        }
    }

    private void ClearRegion_Click(object? sender, RoutedEventArgs e)
    {
        SaveUiToSettings();
        _settings.Region = null;
        _settings.Save();
        RegionText.Text = "Chưa chọn vùng";
        StatusText.Text = "Đã xóa vùng, vui lòng chọn vùng trước khi bật module";
    }

    private void TestCapture_Click(object? sender, RoutedEventArgs e)
    {
        SaveUiToSettings();

        if (_settings.Region == null)
        {
            StatusText.Text = "Vui lòng chọn vùng trước";
            return;
        }

        RegionPreviewWindow preview = new(_settings.Region);
        preview.Show();
        StatusText.Text = "Đang hiển thị vùng nhận diện";
    }

    private void Save_Click(object? sender, RoutedEventArgs e)
    {
        SaveUiToSettings();
        StatusText.Text = "Đã lưu cấu hình";
    }

    private void RecordHotkey_Click(object? sender, RoutedEventArgs e)
    {
        _isRecordingHotkey = true;
        RecordHotkeyButton.Content = "ĐANG GHI...";
        HotkeyText.Text = "NHẤN PHÍM...";
        Focus();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        if (!_isRecordingHotkey)
            return;

        Key key = e.Key;
        if (key is Key.LeftShift or Key.RightShift or Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin)
            return;

        var parsed = RuaDaHotkeyService.FromAvaloniaKey(key, e.KeyModifiers);
        if (parsed.VirtualKey > 0)
        {
            _settings.HotkeyDisplay = parsed.Display;
            _settings.HotkeyModifiers = parsed.Modifiers;
            _settings.HotkeyVirtualKey = parsed.VirtualKey;
            _settings.Save();
            HotkeyText.Text = _settings.HotkeyDisplay;
            StatusText.Text = "Đã lưu hotkey câu cá";
        }

        _isRecordingHotkey = false;
        RecordHotkeyButton.Content = "GHI PHÍM";
        e.Handled = true;
    }

    private void StopScanning()
    {
        _scanCancellation?.Cancel();
        _scanCancellation?.Dispose();
        _scanCancellation = null;
        _isScanning = false;
        _moduleEnabled = false;
        _currentPhase = 0;
        _waitForArrowPromptClear = false;
        _stopAfterCurrentLoop = false;
        _stopOcrCheckInProgress = false;
        LastSharkDetected = false;
        CloseArrowHud();
        UpdateFishingAlertOverrides();
    }

    private async Task SetStatusAsync(string text, bool force = false)
    {
        DateTime now = DateTime.UtcNow;
        if (!force && text == _lastStatusText && (now - _lastStatusUpdateUtc).TotalMilliseconds < 500)
            return;

        _lastStatusText = text;
        _lastStatusUpdateUtc = now;

        await Dispatcher.UIThread.InvokeAsync(() => StatusText.Text = text);
    }

    private void SetActivity(string step, string title, string detail)
    {
        if (step.Length >= 2 && step[0] == 'P' && int.TryParse(step.AsSpan(1), out int phase))
            _currentPhase = phase;

        ActivityText.Text = $"[{step}] {title}\n{DateTime.Now:HH:mm:ss.fff}  {detail}";
    }

    private async Task SetActivityAsync(string step, string title, string detail)
    {
        await Dispatcher.UIThread.InvokeAsync(() => SetActivity(step, title, detail));
    }

    private async Task DelayWithActivityAsync(
        string step,
        string title,
        int durationMs,
        string detail,
        CancellationToken token)
    {
        if (durationMs <= 0)
            return;

        DateTime deadline = DateTime.UtcNow.AddMilliseconds(durationMs);
        while (true)
        {
            token.ThrowIfCancellationRequested();
            int remaining = Math.Max(0, (int)Math.Ceiling((deadline - DateTime.UtcNow).TotalMilliseconds));
            await SetActivityAsync(step, title, $"{detail} • còn {remaining}ms");
            if (remaining <= 0)
                return;

            await Task.Delay(Math.Min(100, remaining), token);
        }
    }

    private async Task UpdateArrowHudAsync(ScreenRegion region, IReadOnlyList<ArrowDetectionResult> arrows)
    {
        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            if (!_isScanning || !_settings.ArrowHudEnabled)
            {
                CloseArrowHud();
                return;
            }

            _arrowHudWindow ??= new ArrowHudWindow();
            if (!_arrowHudWindow.IsVisible)
                _arrowHudWindow.Show();
            _arrowHudWindow.UpdateDetections(region, arrows);
        });
    }

    private async Task ClearArrowHudAsync()
    {
        await Dispatcher.UIThread.InvokeAsync(() => _arrowHudWindow?.ClearDetections());
    }

    private async Task UpdateOcrHudAsync(ScreenRegion region, IReadOnlyList<OcrTextDetectionResult> results)
    {
        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            if (!_isScanning || !_settings.ArrowHudEnabled)
                return;

            _arrowHudWindow ??= new ArrowHudWindow();
            if (!_arrowHudWindow.IsVisible)
                _arrowHudWindow.Show();
            _arrowHudWindow.UpdateOcrDetections(region, results);
        });
    }

    private async Task UpdateCastPromptHudAsync(ScreenRegion region, StopDetectionResult result)
    {
        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            if (!_isScanning || !_settings.ArrowHudEnabled)
                return;

            _arrowHudWindow ??= new ArrowHudWindow();
            if (!_arrowHudWindow.IsVisible)
                _arrowHudWindow.Show();
            _arrowHudWindow.UpdateCastPromptDetection(region, result);
        });
    }

    private void UpdateArrowHudVisibility()
    {
        if (!_isScanning || !_settings.ArrowHudEnabled)
            CloseArrowHud();
    }

    private void CloseArrowHud()
    {
        if (!Dispatcher.UIThread.CheckAccess())
        {
            Dispatcher.UIThread.Post(CloseArrowHud);
            return;
        }

        if (_arrowHudWindow == null)
            return;

        _arrowHudWindow.Close();
        _arrowHudWindow = null;
    }

    private void LoadSettingsToUi()
    {
        _isLoadingUi = true;

        try
        {
            ScanIntervalBox.Text = _settings.ScanInterval;
            MatchThresholdBox.Text = _settings.MatchThreshold;
            OcrMatchThresholdBox.Text = _settings.OcrMatchThreshold;
            DetectDelayMinBox.Text = _settings.DetectDelayMin;
            DetectDelayMaxBox.Text = _settings.DetectDelayMax;
            KeyDelayMinBox.Text = _settings.KeyDelayMin;
            KeyDelayMaxBox.Text = _settings.KeyDelayMax;
            AfterDelayMinBox.Text = _settings.AfterDelayMin;
            AfterDelayMaxBox.Text = _settings.AfterDelayMax;
            FinalKeyBox.Text = _settings.FinalKey;
            AutoEatCheckBox.IsChecked = _settings.AutoEatEnabled;
            EatKeyBox.Text = _settings.EatKey;
            EatThresholdBox.Text = _settings.EatThreshold;
            AutoDrinkCheckBox.IsChecked = _settings.AutoDrinkEnabled;
            ArrowHudCheckBox.IsChecked = _settings.ArrowHudEnabled;
            SharkDetectionCheckBox.IsChecked = _settings.SharkDetectionEnabled;
            DrinkKeyBox.Text = _settings.DrinkKey;
            DrinkThresholdBox.Text = _settings.DrinkThreshold;
            ConsumeDelayBox.Text = _settings.ConsumeDelay;
            HotkeyText.Text = _settings.HotkeyDisplay;
            LoadCastPromptSoundsToUi();
        }
        finally
        {
            _isLoadingUi = false;
        }

        RegionText.Text = _settings.Region == null
            ? "Chưa chọn vùng"
            : $"Vùng: {_settings.Region}";
        UpdateSharkOcrRegionText();
        UpdateCastPromptRegionText();
        StatusText.Text = "Sẵn sàng";
    }

    private void BindAutoSaveEvents()
    {
        TextBox[] boxes =
        [
            ScanIntervalBox,
            MatchThresholdBox,
            OcrMatchThresholdBox,
            DetectDelayMinBox,
            DetectDelayMaxBox,
            KeyDelayMinBox,
            KeyDelayMaxBox,
            AfterDelayMinBox,
            AfterDelayMaxBox,
            FinalKeyBox,
            EatKeyBox,
            EatThresholdBox,
            DrinkKeyBox,
            DrinkThresholdBox,
            ConsumeDelayBox
        ];

        foreach (TextBox box in boxes)
            box.PropertyChanged += AutoSaveTextBoxChanged;

        AutoEatCheckBox.PropertyChanged += AutoSaveCheckBoxChanged;
        AutoDrinkCheckBox.PropertyChanged += AutoSaveCheckBoxChanged;
        ArrowHudCheckBox.PropertyChanged += AutoSaveCheckBoxChanged;
        SharkDetectionCheckBox.PropertyChanged += AutoSaveCheckBoxChanged;
        CastPromptSoundComboBox.SelectionChanged += (_, _) =>
        {
            if (!_isLoadingUi)
                SaveUiToSettings();
        };
    }

    private void AutoSaveTextBoxChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (_isLoadingUi || e.Property.Name != nameof(TextBox.Text))
            return;

        SaveUiToSettings();
    }

    private void AutoSaveCheckBoxChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (_isLoadingUi || e.Property.Name != nameof(CheckBox.IsChecked))
            return;

        SaveUiToSettings();
    }

    private void SaveUiToSettings()
    {
        _settings.ScanInterval = ScanIntervalBox.Text ?? "200";
        _settings.MatchThreshold = MatchThresholdBox.Text ?? "80";
        _settings.OcrMatchThreshold = OcrMatchThresholdBox.Text ?? "80";
        _settings.DetectDelayMin = DetectDelayMinBox.Text ?? "1000";
        _settings.DetectDelayMax = DetectDelayMaxBox.Text ?? "1500";
        _settings.KeyDelayMin = KeyDelayMinBox.Text ?? "50";
        _settings.KeyDelayMax = KeyDelayMaxBox.Text ?? "100";
        _settings.AfterDelayMin = AfterDelayMinBox.Text ?? "2000";
        _settings.AfterDelayMax = AfterDelayMaxBox.Text ?? "2500";
        _settings.FinalKey = FinalKeyBox.Text ?? "D1";
        _settings.AutoEatEnabled = AutoEatCheckBox.IsChecked == true;
        _settings.EatKey = EatKeyBox.Text ?? "D2";
        _settings.EatThreshold = EatThresholdBox.Text ?? "20";
        _settings.AutoDrinkEnabled = AutoDrinkCheckBox.IsChecked == true;
        _settings.ArrowHudEnabled = ArrowHudCheckBox.IsChecked == true;
        _settings.SharkDetectionEnabled = SharkDetectionCheckBox.IsChecked == true;
        _settings.DrinkKey = DrinkKeyBox.Text ?? "D3";
        _settings.DrinkThreshold = DrinkThresholdBox.Text ?? "20";
        _settings.ConsumeDelay = ConsumeDelayBox.Text ?? "6000";
        _settings.CastPromptSoundEffect = CastPromptSoundComboBox.SelectedItem?.ToString() ?? "1.mp3";

        if (_settings.Region != null && FiveMTargetService.IsFiveMAvailable())
            _settings.Region = FiveMTargetService.NormalizeRelativeRegion(_settings.Region);

        if (_settings.CastPromptOcrRegion != null && FiveMTargetService.IsFiveMAvailable())
            _settings.CastPromptOcrRegion = FiveMTargetService.NormalizeRelativeRegion(_settings.CastPromptOcrRegion);

        if (_settings.SharkOcrRegion != null && FiveMTargetService.IsFiveMAvailable())
            _settings.SharkOcrRegion = FiveMTargetService.NormalizeRelativeRegion(_settings.SharkOcrRegion);

        _settings.Save();
        UpdateArrowHudVisibility();
        UpdateFishingAlertOverrides();
    }

    private void UpdateFishingAlertOverrides()
    {
        CanhBaoAlertState.SetFishingOverrides(
            _isScanning && _settings.AutoEatEnabled,
            _isScanning && _settings.AutoDrinkEnabled);
    }

    private static bool IsAtOrBelowThreshold(int? percent, string? thresholdText)
    {
        if (percent == null || percent.Value <= 0)
            return false;

        int threshold = Math.Clamp(ParseIntOrDefault(thresholdText, 20), 0, 100);
        return percent.Value <= threshold;
    }

    private void LoadCastPromptSoundsToUi()
    {
        string current = _settings.CastPromptSoundEffect;
        var items = RuaDaSoundEffectPlayer.LoadSoundNames().ToList();
        if (!items.Any(item => string.Equals(item, current, StringComparison.OrdinalIgnoreCase)))
            current = items.FirstOrDefault(item => !string.Equals(item, RuaDaSoundEffectPlayer.NoneItem, StringComparison.OrdinalIgnoreCase))
                ?? RuaDaSoundEffectPlayer.NoneItem;

        CastPromptSoundComboBox.ItemsSource = items;
        CastPromptSoundComboBox.SelectedItem = items.FirstOrDefault(item => string.Equals(item, current, StringComparison.OrdinalIgnoreCase))
            ?? RuaDaSoundEffectPlayer.NoneItem;
    }

    private async void SelectSharkOcrRegion_Click(object? sender, RoutedEventArgs e)
    {
        SaveUiToSettings();
        Window? mainWindow = GetMainWindow();
        if (mainWindow == null)
        {
            StatusText.Text = "Không tìm thấy cửa sổ chính";
            return;
        }

        RegionSelectorWindow? selectorWindow = null;
        try
        {
            StatusText.Text = "Đang chọn vùng OCR thông tin cá...";
            selectorWindow = new RegionSelectorWindow();
            Task<ScreenRegion?> selectTask = selectorWindow.SelectRegionAsync();
            mainWindow.Hide();
            ScreenRegion? selectedRegion = await selectTask;
            mainWindow.Show();
            mainWindow.Activate();

            if (selectedRegion == null)
            {
                StatusText.Text = "Đã hủy chọn vùng OCR thông tin cá";
                return;
            }

            _settings.SharkOcrRegion = selectedRegion;
            SaveUiToSettings();
            UpdateSharkOcrRegionText();
            StatusText.Text = "Đã lưu vùng OCR thông tin cá";
        }
        catch (Exception ex)
        {
            mainWindow.Show();
            mainWindow.Activate();
            StatusText.Text = $"Lỗi chọn vùng OCR thông tin cá: {ex.Message}";
            try { selectorWindow?.Close(); }
            catch { }
        }
    }

    private void PreviewSharkOcrRegion_Click(object? sender, RoutedEventArgs e)
    {
        SaveUiToSettings();
        if (_settings.SharkOcrRegion == null)
        {
            StatusText.Text = "Chưa chọn vùng OCR thông tin cá";
            return;
        }

        new RegionPreviewWindow(_settings.SharkOcrRegion).Show();
        StatusText.Text = "Đang hiển thị vùng OCR thông tin cá";
    }

    private void ClearSharkOcrRegion_Click(object? sender, RoutedEventArgs e)
    {
        _settings.SharkOcrRegion = null;
        _settings.Save();
        UpdateSharkOcrRegionText();
        StatusText.Text = "Đã xóa vùng OCR thông tin cá";
    }

    private void UpdateSharkOcrRegionText()
    {
        SharkOcrRegionText.Text = _settings.SharkOcrRegion == null
            ? "Chưa chọn vùng OCR thông tin cá"
            : $"Vùng OCR tên cá: {_settings.SharkOcrRegion}";
    }

    private async void SelectCastPromptRegion_Click(object? sender, RoutedEventArgs e)
    {
        SaveUiToSettings();
        Window? mainWindow = GetMainWindow();
        if (mainWindow == null)
        {
            StatusText.Text = "Không tìm thấy cửa sổ chính";
            return;
        }

        RegionSelectorWindow? selectorWindow = null;
        try
        {
            StatusText.Text = "Đang chọn vùng OCR [E]...";
            selectorWindow = new RegionSelectorWindow();
            Task<ScreenRegion?> selectTask = selectorWindow.SelectRegionAsync();
            mainWindow.Hide();
            ScreenRegion? selectedRegion = await selectTask;
            mainWindow.Show();
            mainWindow.Activate();

            if (selectedRegion == null)
            {
                StatusText.Text = "Đã hủy chọn vùng OCR [E]";
                return;
            }

            _settings.CastPromptOcrRegion = selectedRegion;
            _settings.Save();
            UpdateCastPromptRegionText();
            StatusText.Text = "Đã lưu vùng OCR [E]";
        }
        catch (Exception ex)
        {
            mainWindow.Show();
            mainWindow.Activate();
            StatusText.Text = $"Lỗi chọn vùng OCR [E]: {ex.Message}";
            try { selectorWindow?.Close(); }
            catch { }
        }
    }

    private void PreviewCastPromptRegion_Click(object? sender, RoutedEventArgs e)
    {
        SaveUiToSettings();
        if (_settings.CastPromptOcrRegion == null)
        {
            StatusText.Text = "Chưa chọn vùng OCR [E]";
            return;
        }

        new RegionPreviewWindow(_settings.CastPromptOcrRegion).Show();
        StatusText.Text = "Đang hiển thị vùng OCR [E]";
    }

    private void ClearCastPromptRegion_Click(object? sender, RoutedEventArgs e)
    {
        _settings.CastPromptOcrRegion = null;
        _settings.Save();
        UpdateCastPromptRegionText();
        StatusText.Text = "Đã xóa vùng OCR [E]";
    }

    private void ReloadCastPromptSounds_Click(object? sender, RoutedEventArgs e)
    {
        LoadCastPromptSoundsToUi();
        SaveUiToSettings();
        StatusText.Text = "Đã tải lại danh sách âm báo";
    }

    private void TestCastPromptSound_Click(object? sender, RoutedEventArgs e)
    {
        SaveUiToSettings();
        RuaDaSoundEffectPlayer.Play(_settings.CastPromptSoundEffect);
        StatusText.Text = $"Nghe thử: {RuaDaSoundEffectPlayer.LastStatus}";
    }

    private void UpdateCastPromptRegionText()
    {
        CastPromptRegionText.Text = _settings.CastPromptOcrRegion == null
            ? "Chưa chọn vùng OCR [E]"
            : $"Vùng OCR [E]: {_settings.CastPromptOcrRegion}";
    }

    private static string FormatArrows(List<ArrowDetectionResult> arrows)
    {
        if (arrows.Count == 0)
            return "-";

        return string.Join(" ", arrows.Select(item => item.Direction));
    }

    private static int GetBestArrowScorePercent(List<ArrowDetectionResult> arrows)
    {
        if (arrows.Count == 0)
            return 0;

        return (int)Math.Round(arrows.Max(item => item.Score) * 100.0);
    }

    private static string GetBestArrowScaleText(List<ArrowDetectionResult> arrows)
    {
        if (arrows.Count == 0)
            return "-";

        ArrowDetectionResult best = arrows.OrderByDescending(item => item.Score).First();
        return best.Scale.ToString("0.00");
    }

    private static int RandomRange(int min, int max)
    {
        if (max <= min)
            return min;

        return Random.Shared.Next(min, max + 1);
    }

    private static int ParseIntOrDefault(string? value, int defaultValue)
    {
        return int.TryParse(value, out int result) ? result : defaultValue;
    }

    private static double ParseDoubleOrDefault(string? value, double defaultValue)
    {
        return double.TryParse(value, out double result) ? result : defaultValue;
    }

    private static Window? GetMainWindow()
    {
        return Avalonia.Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop
            ? desktop.MainWindow
            : null;
    }
}
