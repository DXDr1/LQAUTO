using System;
using System.Collections.Generic;
using System.Diagnostics;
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
    private const int SharkScanIntervalMs = 100;

    private CauCaSettings _settings;
    private CancellationTokenSource? _scanCancellation;
    private ArrowDetector? _arrowDetector;
    private Task<ArrowDetector>? _arrowDetectorLoadTask;
    private SharkDetector? _sharkDetector;
    private Task<SharkDetector>? _sharkDetectorLoadTask;
    private RuaDaStopDetector? _castPromptDetector;
    private Task<RuaDaStopDetector>? _castPromptDetectorLoadTask;
    private bool _isScanning;
    private bool _isPressingKeys;
    private bool _isLoadingUi;
    private bool _isRecordingHotkey;
    private DateTime _nextScanAllowed = DateTime.MinValue;
    private string _lastStatusText = string.Empty;
    private DateTime _lastStatusUpdateUtc = DateTime.MinValue;
    private int _sharkAlertRaised;
    private bool _waitForArrowPromptClear;
    private CauCaArrowHudWindow? _arrowHud;

    public bool IsScanning => _isScanning;

    public CauCaView()
    {
        InitializeComponent();

        _settings = CauCaSettings.Load();
        WarmUpArrowDetector();
        WarmUpSharkDetector();
        WarmUpCastPromptDetector();
        LoadSettingsToUi();
        BindAutoSaveEvents();
    }

    private void WarmUpSharkDetector()
    {
        _sharkDetectorLoadTask ??= Task.Run(() => new SharkDetector());
        _sharkDetectorLoadTask.ContinueWith(task =>
        {
            if (task.Status == TaskStatus.RanToCompletion)
                _sharkDetector = task.Result;
        });
    }

    private SharkDetector? GetReadySharkDetector()
    {
        if (_sharkDetector != null)
            return _sharkDetector;

        if (_sharkDetectorLoadTask is { IsCompletedSuccessfully: true })
            _sharkDetector = _sharkDetectorLoadTask.Result;

        return _sharkDetector;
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

        if (_isScanning)
        {
            StatusText.Text = "Đang quét rồi";
            return true;
        }

        _scanCancellation = new CancellationTokenSource();
        _isScanning = true;
        Interlocked.Exchange(ref _sharkAlertRaised, 0);
        UpdateFishingAlertOverrides();
        StatusText.Text = "Đang quét...";
        UpdateArrowHudState();

        _ = ScanLoopAsync(_scanCancellation.Token);
        return true;
    }

    public void StopScanningFromModuleToggle()
    {
        StopScanning();
        SaveUiToSettings();
        StatusText.Text = "Đã dừng";
    }

    private async Task ScanLoopAsync(CancellationToken token)
    {
        int scanInterval = Math.Max(1, ParseIntOrDefault(_settings.ScanInterval, 200));

        while (!token.IsCancellationRequested)
        {
            try
            {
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
                long frameStartedAt = Stopwatch.GetTimestamp();
                using Bitmap capture = ScreenCaptureService.CaptureRegion(scanRegion);

                ArrowDetector? detector = GetReadyArrowDetector();
                if (detector == null)
                {
                    await Task.Delay(100, token);
                    continue;
                }

                double resolutionScale = GetArrowResolutionScale(capture, scanRegion);
                List<ArrowDetectionResult> arrows = detector.DetectArrows(capture, matchThreshold, resolutionScale);
                int liveArrowScorePercent = (int)Math.Round(detector.LastBestScore * 100.0);
                double frameAgeMs = Stopwatch.GetElapsedTime(frameStartedAt).TotalMilliseconds;
                if (frameAgeMs > 700)
                {
                    await SetStatusAsync($"Bỏ frame mũi tên cũ ({frameAgeMs:0}ms), đang quét frame mới", force: true);
                    continue;
                }

                UpdateArrowHud(scanRegion, capture.Width, capture.Height, arrows);

                string scaleText = GetBestArrowScaleText(arrows);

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

                if (arrows.Count == 5 && !_waitForArrowPromptClear)
                {
                    _waitForArrowPromptClear = true;
                    await SetStatusAsync($"Mũi tên xuất hiện | Score: {bestScorePercent}% | Scale: {scaleText} | Arrows: {arrowText}");
                    await PressDetectedArrowsAsync(arrows, token);
                }
                else if (!_isPressingKeys)
                {
                    await SetStatusAsync($"Đang quét mũi tên | Score: {liveArrowScorePercent}% | Khớp {arrows.Count}/5 | Scale chuẩn: {resolutionScale:0.000}");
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

    private async Task PressDetectedArrowsAsync(List<ArrowDetectionResult> arrows, CancellationToken token)
    {
        _isPressingKeys = true;
        Interlocked.Exchange(ref _sharkAlertRaised, 0);
        MinigameActivityState.SetActive("CAUCA", true, 3000);

        try
        {
            int detectDelayMin = Math.Max(0, ParseIntOrDefault(_settings.DetectDelayMin, 1000));
            int detectDelayMax = Math.Max(detectDelayMin, ParseIntOrDefault(_settings.DetectDelayMax, 1500));
            int keyDelayMin = Math.Max(0, ParseIntOrDefault(_settings.KeyDelayMin, 50));
            int keyDelayMax = Math.Max(keyDelayMin, ParseIntOrDefault(_settings.KeyDelayMax, 100));
            int afterDelayMin = Math.Max(0, ParseIntOrDefault(_settings.AfterDelayMin, 2000));
            int afterDelayMax = Math.Max(afterDelayMin, ParseIntOrDefault(_settings.AfterDelayMax, 2500));

            int detectDelay = RandomRange(detectDelayMin, detectDelayMax);
            await DelayWithStatusAsync(detectDelay, "Đã thấy mũi tên - chuẩn bị bấm", token);
            await SetStatusAsync($"Đang bấm {arrows.Count} mũi tên: {FormatArrows(arrows)}", force: true);
            await KeyboardInputService.PressArrowSequenceAsync(arrows, keyDelayMin, keyDelayMax, token);
            ClearArrowHud();

            int finalKeyDelay = RandomRange(afterDelayMin, afterDelayMax);
            await SetStatusAsync($"Đã bấm xong mũi tên - quét cá mập trong {finalKeyDelay}ms", force: true);
            double? sharkScore = await ScanForSharkAsync(finalKeyDelay, token);
            if (sharkScore.HasValue)
            {
                await BlockCastForSharkAsync(sharkScore.Value);
                return;
            }

            (int? foodPercent, int? waterPercent) = CanhBaoAlertState.GetPercentSnapshot();
            bool foodAlert = IsAtOrBelowThreshold(foodPercent, _settings.EatThreshold);
            bool waterAlert = IsAtOrBelowThreshold(waterPercent, _settings.DrinkThreshold);
            int consumeDelay = Math.Max(0, ParseIntOrDefault(_settings.ConsumeDelay, 6000));
            List<string> consumed = [];

            if (_settings.AutoEatEnabled && foodAlert)
            {
                await SetStatusAsync($"Đang tự động ăn bằng phím {_settings.EatKey}", force: true);
                await KeyboardInputService.PressFinalKeyAsync(_settings.EatKey, token);
                consumed.Add($"ăn ({_settings.EatKey})");
                if (consumeDelay > 0)
                {
                    CanhBaoCooldownVisualState.Start(consumeDelay / 1000.0);
                    await Task.Delay(consumeDelay, token);
                }
            }

            if (_settings.AutoDrinkEnabled && waterAlert)
            {
                await SetStatusAsync($"Đang tự động uống bằng phím {_settings.DrinkKey}", force: true);
                await KeyboardInputService.PressFinalKeyAsync(_settings.DrinkKey, token);
                consumed.Add($"uống ({_settings.DrinkKey})");
                if (consumeDelay > 0)
                {
                    CanhBaoCooldownVisualState.Start(consumeDelay / 1000.0);
                    await Task.Delay(consumeDelay, token);
                }
            }

            await SetStatusAsync($"Không thấy cá mập - đang bấm phím quăng mồi {_settings.FinalKey}", force: true);
            await KeyboardInputService.PressFinalKeyAsync(_settings.FinalKey, token);
            DateTime castPressedUtc = DateTime.UtcNow;

            _nextScanAllowed = DateTime.UtcNow;
            bool? castPromptFound = await VerifyCastPromptAsync(castPressedUtc, token);
            bool retriedCast = false;
            if (castPromptFound == false)
            {
                retriedCast = true;
                await SetStatusAsync($"OCR chưa thấy [E] - đang quăng lại bằng {_settings.FinalKey}", force: true);
                await KeyboardInputService.PressFinalKeyAsync(_settings.FinalKey, token);
                castPressedUtc = DateTime.UtcNow;
                castPromptFound = await VerifyCastPromptAsync(castPressedUtc, token);
                if (castPromptFound == false)
                    RuaDaSoundEffectPlayer.Play(_settings.CastPromptSoundEffect);
            }

            string consumeStatus = consumed.Count == 0
                ? "Không cần ăn/uống"
                : $"Đã {string.Join(" + ", consumed)} | Chờ: {consumeDelay}ms/lần";
            string promptStatus = castPromptFound switch
            {
                true when retriedCast => "OCR: thấy [E] sau khi quăng lại",
                true => "OCR: thấy [E]",
                false => "OCR: quăng lại vẫn không thấy [E] - đã phát cảnh báo",
                null => "OCR [E]: chưa cấu hình vùng",
            };
            await SetStatusAsync($"Đã bấm đủ 5 mũi tên: {FormatArrows(arrows)} | {consumeStatus} | Phím quăng mồi: {_settings.FinalKey} | {promptStatus}", force: true);
        }
        finally
        {
            _isPressingKeys = false;
            MinigameActivityState.SetActive("CAUCA", false);
        }
    }

    private bool TryDetectShark(Bitmap capture, out double score)
    {
        score = 0;
        if (!_settings.StopOnSharkEnabled)
            return false;

        SharkDetector? detector = GetReadySharkDetector();
        double threshold = Math.Clamp(ParseDoubleOrDefault(_settings.SharkMatchThreshold, 90), 1, 100) / 100.0;
        return detector != null && detector.IsReady && detector.IsSharkPresent(capture, threshold, out score);
    }

    private async Task<double?> ScanForSharkAsync(int durationMs, CancellationToken token)
    {
        if (durationMs <= 0)
            return null;

        if (!_settings.StopOnSharkEnabled)
        {
            await DelayWithStatusAsync(durationMs, "Đang chờ trước phím cuối", token);
            return null;
        }

        if (_settings.Region == null)
        {
            await Task.Delay(durationMs, token);
            return null;
        }

        DateTime deadline = DateTime.UtcNow.AddMilliseconds(Math.Max(0, durationMs));
        double bestScore = 0;
        do
        {
            token.ThrowIfCancellationRequested();
            using Bitmap capture = ScreenCaptureService.CaptureRegion(_settings.Region);
            if (TryDetectShark(capture, out double score))
                return score;

            bestScore = Math.Max(bestScore, score);

            int remainingMs = (int)(deadline - DateTime.UtcNow).TotalMilliseconds;
            if (remainingMs <= 0)
                break;

            await SetStatusAsync($"Đang quét cá mập | Còn {remainingMs}ms | Khớp cao nhất {bestScore:P0}", force: true);

            await Task.Delay(Math.Min(SharkScanIntervalMs, remainingMs), token);
        }
        while (DateTime.UtcNow < deadline);

        return null;
    }

    private async Task BlockCastForSharkAsync(double score)
    {
        bool shouldAlert = Interlocked.Exchange(ref _sharkAlertRaised, 1) == 0;
        string message = $"Đã phát hiện cá mập ({score:P0}) - đang chặn phím {_settings.FinalKey}, module vẫn chạy";
        await SetStatusAsync(message, force: true);
        if (shouldAlert)
            RuaDaSoundEffectPlayer.Play(_settings.CastPromptSoundEffect);
    }

    private async Task<bool?> VerifyCastPromptAsync(DateTime castPressedUtc, CancellationToken token)
    {
        if (_settings.CastPromptOcrRegion == null)
            return null;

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
            await DelayWithStatusAsync(waitForScanMs, "Đã quăng mồi - chờ OCR [E]", token);

        DateTime deadline = DateTime.UtcNow.AddMilliseconds(CastPromptScanDurationMs);
        do
        {
            token.ThrowIfCancellationRequested();
            int remainingBeforeScanMs = Math.Max(0, (int)(deadline - DateTime.UtcNow).TotalMilliseconds);
            await SetStatusAsync($"Đang OCR ký tự [E] | Còn {remainingBeforeScanMs}ms", force: true);
            StopDetectionResult result = await Task.Run(
                () => detector.DetectText("E", _settings.CastPromptOcrRegion),
                token);
            if (result.IsFound)
                return true;

            int remainingMs = (int)(deadline - DateTime.UtcNow).TotalMilliseconds;
            if (remainingMs <= 0)
                break;

            await Task.Delay(Math.Min(100, remainingMs), token);
        }
        while (DateTime.UtcNow < deadline);

        return false;
    }

    private async Task DelayWithStatusAsync(int durationMs, string stage, CancellationToken token)
    {
        if (durationMs <= 0)
            return;

        DateTime deadline = DateTime.UtcNow.AddMilliseconds(durationMs);
        while (true)
        {
            token.ThrowIfCancellationRequested();
            int remainingMs = (int)Math.Ceiling((deadline - DateTime.UtcNow).TotalMilliseconds);
            if (remainingMs <= 0)
                return;

            await SetStatusAsync($"{stage} | Còn {remainingMs}ms", force: true);
            await Task.Delay(Math.Min(100, remainingMs), token);
        }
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
        _waitForArrowPromptClear = false;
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

    private void LoadSettingsToUi()
    {
        _isLoadingUi = true;

        try
        {
            ScanIntervalBox.Text = _settings.ScanInterval;
            MatchThresholdBox.Text = _settings.MatchThreshold;
            SharkMatchThresholdBox.Text = _settings.SharkMatchThreshold;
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
            StopOnSharkCheckBox.IsChecked = _settings.StopOnSharkEnabled;
            ArrowHudCheckBox.IsChecked = _settings.ArrowHudEnabled;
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
        UpdateCastPromptRegionText();
        StatusText.Text = "Sẵn sàng";
    }

    private void BindAutoSaveEvents()
    {
        TextBox[] boxes =
        [
            ScanIntervalBox,
            MatchThresholdBox,
            SharkMatchThresholdBox,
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
        StopOnSharkCheckBox.PropertyChanged += AutoSaveCheckBoxChanged;
        ArrowHudCheckBox.PropertyChanged += AutoSaveCheckBoxChanged;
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
        _settings.SharkMatchThreshold = SharkMatchThresholdBox.Text ?? "90";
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
        _settings.StopOnSharkEnabled = StopOnSharkCheckBox.IsChecked == true;
        _settings.ArrowHudEnabled = ArrowHudCheckBox.IsChecked == true;
        _settings.DrinkKey = DrinkKeyBox.Text ?? "D3";
        _settings.DrinkThreshold = DrinkThresholdBox.Text ?? "20";
        _settings.ConsumeDelay = ConsumeDelayBox.Text ?? "6000";
        _settings.CastPromptSoundEffect = CastPromptSoundComboBox.SelectedItem?.ToString() ?? "1.mp3";

        if (_settings.Region != null && FiveMTargetService.IsFiveMAvailable())
            _settings.Region = FiveMTargetService.NormalizeRelativeRegion(_settings.Region);

        if (_settings.CastPromptOcrRegion != null && FiveMTargetService.IsFiveMAvailable())
            _settings.CastPromptOcrRegion = FiveMTargetService.NormalizeRelativeRegion(_settings.CastPromptOcrRegion);

        _settings.Save();
        UpdateFishingAlertOverrides();
        UpdateArrowHudState();
    }

    private void UpdateArrowHud(ScreenRegion region, int captureWidth, int captureHeight, List<ArrowDetectionResult> arrows)
    {
        if (!_isScanning || !_settings.ArrowHudEnabled)
        {
            CloseArrowHud();
            return;
        }

        EnsureArrowHud();
        _arrowHud?.ShowDetections(region, captureWidth, captureHeight, arrows);
    }

    private void UpdateArrowHudState()
    {
        if (!_isScanning || !_settings.ArrowHudEnabled)
            CloseArrowHud();
        else
            EnsureArrowHud();
    }

    private void EnsureArrowHud()
    {
        if (_arrowHud != null)
            return;

        _arrowHud = new CauCaArrowHudWindow();
        _arrowHud.Closed += (_, _) => _arrowHud = null;
    }

    private void ClearArrowHud()
    {
        _arrowHud?.ClearHighlights();
    }

    private void CloseArrowHud()
    {
        CauCaArrowHudWindow? window = _arrowHud;
        _arrowHud = null;
        if (window?.IsVisible == true)
            window.Close();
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

    private static double GetArrowResolutionScale(Bitmap capture, ScreenRegion region)
    {
        if (region.IsRelativeToFiveM && region.RelativeWidth > 0 && region.RelativeHeight > 0)
        {
            const double templateWidth = 2560.0;
            const double templateHeight = 1440.0;
            double referenceRegionWidth = region.RelativeWidth * templateWidth;
            double referenceRegionHeight = region.RelativeHeight * templateHeight;
            if (referenceRegionWidth > 0 && referenceRegionHeight > 0)
            {
                // This also accounts for App Capture frame size, DPI and window
                // borders because it uses the bitmap that is actually matched.
                return Math.Min(
                    capture.Width / referenceRegionWidth,
                    capture.Height / referenceRegionHeight);
            }
        }

        FiveMWindowInfo? window = FiveMTargetService.CurrentWindow ?? FiveMTargetService.ResolveWindow();
        if (window == null || window.ClientWidth <= 0 || window.ClientHeight <= 0)
            return 1.0;

        return Math.Min(window.ClientWidth / 2560.0, window.ClientHeight / 1440.0);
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
