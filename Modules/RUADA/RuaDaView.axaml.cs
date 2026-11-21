using System;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using LQAUTO.Core;
using LQAUTO.Modules.CauCa;

namespace LQAUTO.Modules.RuaDa;

public partial class RuaDaView : UserControl, IDisposable
{
    private RuaDaSettings _settings;
    private readonly RuaDaHotkeyService _hotkeyService = new();
    private readonly RuaDaStopDetector _stopDetector = new();
    private CancellationTokenSource? _loopCts;
    private bool _isRecording;
    private bool _isRunning;
    private bool _disposed;
    private volatile bool _stopDetected;
    private int _isStopScanRunning;
    private int _countdownUiUpdatePending;
    private ScreenRegion? _cachedStopScanRegion;
    private bool _isLoadingUi;
    private const double StopScanDelaySeconds = 15.0;
    private const int StopScanIntervalMs = 20;

    public bool IsRunning => _isRunning;

    public RuaDaView()
    {
        InitializeComponent();
        RuaDaAssetPaths.EnsureFolders();
        _settings = RuaDaSettings.Load();
        OverlayHubService.OverlaysEnabledChanged += OnOverlayHubChanged;
        LoadSettingsToUi();
        BindAutoSaveEvents();
        // Hotkey được quản lý tập trung bởi MainWindow để tránh xung đột hook giữa các module.
        DetachedFromVisualTree += (_, _) => StopRecording();
        UpdateStatus();
    }

    public bool StartFromModuleToggle()
    {
        SaveUiToSettings();
        _settings.Save();
        StartLoop();
        return true;
    }

    public void StopFromModuleToggle()
    {
        StopLoop(playSound: true);
    }

    private void ToggleByHotkey()
    {
        if (_isRecording)
            return;

        if (_isRunning)
            StopLoop(playSound: true);
        else
            StartFromModuleToggle();
    }

    private void StartLoop()
    {
        StopLoop(updateUi: false);
        _isRunning = true;
        _loopCts = new CancellationTokenSource();
        _stopDetected = false;
        _cachedStopScanRegion = _settings.StopOcrRegion;
        _ = Task.Run(() => _stopDetector.WarmUp());
        _ = RunLoopAsync(_loopCts.Token);
        UpdateStatus();
    }

    private void StopLoop(bool updateUi = true, bool playSound = false)
    {
        bool wasRunning = _isRunning;
        try
        {
            _loopCts?.Cancel();
            _loopCts?.Dispose();
        }
        catch { }

        _loopCts = null;
        _isRunning = false;
        _stopDetected = false;
        Interlocked.Exchange(ref _isStopScanRunning, 0);
        Interlocked.Exchange(ref _countdownUiUpdatePending, 0);

        Dispatcher.UIThread.Post(() =>
        {
            CountdownText.Text = "--.--s";
            ScanMatchText.Text = "KHỚP --%";
            SetCountdownProgress(0);
            if (wasRunning)
                LoopInfoText.Text = "Đã tắt module • Countdown reset";
        }, DispatcherPriority.Render);

        if (playSound && wasRunning)
            RuaDaSoundEffectPlayer.Play(_settings.StopSoundEffect);

        if (updateUi)
            UpdateStatus();

        ClearClockTimingState();
    }

    private async Task RunLoopAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                if (_stopDetected)
                    break;

                await RuaDaInputService.PressEAsync(token);

                double delaySeconds = NextDelaySeconds();
                DateTime endAt = DateTime.UtcNow.AddSeconds(delaySeconds);

                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    LoopInfoText.Text = $"Đã bấm E • Delay lần này: {delaySeconds:0.00}s";
                    CountdownText.Text = $"{delaySeconds:0.00}s";
                    ScanMatchText.Text = "KHỚP --%";
                    SetCountdownProgress(100);
                });
                UpdateGameOverlay(delaySeconds, delaySeconds);

                bool stoppedByImage = await RunSmoothCountdownAsync(endAt, delaySeconds, token);
                if (stoppedByImage)
                    break;
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch
            {
                await Task.Delay(300, token);
            }
        }
    }


    private async Task<bool> RunSmoothCountdownAsync(DateTime endAtUtc, double totalSeconds, CancellationToken token)
    {
        const int frameMs = 33;
        DateTime nextStopScanAtUtc = DateTime.UtcNow.AddSeconds(StopScanDelaySeconds);
        DateTime nextTextUpdateAtUtc = DateTime.MinValue;

        while (!token.IsCancellationRequested)
        {
            if (_stopDetected)
                return true;

            double remaining = Math.Max(0, (endAtUtc - DateTime.UtcNow).TotalSeconds);
            double progress = totalSeconds <= 0 ? 0 : Math.Clamp((remaining / totalSeconds) * 100.0, 0, 100);
            DateTime nowUtc = DateTime.UtcNow;
            bool updateText = nowUtc >= nextTextUpdateAtUtc || remaining <= 0;
            if (updateText)
                nextTextUpdateAtUtc = nowUtc.AddMilliseconds(100);

            if (Interlocked.CompareExchange(ref _countdownUiUpdatePending, 1, 0) == 0)
            {
                Dispatcher.UIThread.Post(() =>
                {
                    try
                    {
                        if (!_isRunning)
                            return;

                        if (updateText)
                            CountdownText.Text = $"{remaining:0.00}s";

                        SetCountdownProgress(progress);
                    }
                    finally
                    {
                        Interlocked.Exchange(ref _countdownUiUpdatePending, 0);
                    }
                }, DispatcherPriority.Render);
            }

            if (remaining <= 0)
                return false;

            if (DateTime.UtcNow >= nextStopScanAtUtc)
            {
                _ = RunStopScanOnceAsync(token);
                nextStopScanAtUtc = DateTime.UtcNow.AddMilliseconds(StopScanIntervalMs);
            }

            int sleepMs = remaining < 0.15 ? 8 : frameMs;
            await Task.Delay(sleepMs, token);
        }

        return true;
    }

    private async Task RunStopScanOnceAsync(CancellationToken token)
    {
        if (Interlocked.CompareExchange(ref _isStopScanRunning, 1, 0) != 0)
            return;

        try
        {
            StopDetectionResult result;
            try
            {
                ScreenRegion? scanRegion = _cachedStopScanRegion;
                if (HasFiveMClientSizeChanged(scanRegion))
                {
                    scanRegion = null;
                    _cachedStopScanRegion = null;
                }

                result = await Task.Run(() => _stopDetector.DetectStop(_settings.StopDetectThreshold, scanRegion), token);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch
            {
                result = StopDetectionResult.NotFound(0);
            }

            if (token.IsCancellationRequested)
                return;

            double matchPercent = Math.Clamp(result.Score * 100.0, 0, 100);
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (!_isRunning)
                    return;

                ScanMatchText.Text = $"KHỚP {matchPercent:0.0}%";
            }, DispatcherPriority.Background);

            if (!result.IsFound)
                return;

            ScreenRegion? cachedRegion = BuildCachedStopRegion(result);
            if (cachedRegion != null)
            {
                _cachedStopScanRegion = cachedRegion;
                if (_settings.StopOcrRegion == null)
                {
                    _settings.StopOcrRegion = cachedRegion;
                    _settings.Save();
                    Dispatcher.UIThread.Post(UpdateStopOcrRegionText, DispatcherPriority.Background);
                }
            }

            _stopDetected = true;
            try
            {
                _loopCts?.Cancel();
            }
            catch
            {
            }

            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (!_isRunning)
                    return;

                LoopInfoText.Text = $"STOP match {matchPercent:0.0}% - stopped";
                StopLoop(playSound: true);
            }, DispatcherPriority.Send);
        }
        finally
        {
            Interlocked.Exchange(ref _isStopScanRunning, 0);
        }
    }


    private async Task RunStopDetectorLoopAsync(CancellationToken token)
    {
        // STOP scan chạy riêng khỏi countdown render.
        // Nhờ vậy capture + OpenCV template matching không còn block nhịp UI 60fps.
        while (!token.IsCancellationRequested)
        {
            bool found = false;
            try
            {
                found = (await Task.Run(() => _stopDetector.DetectStopInTopRightQuadrant(_settings.StopDetectThreshold), token)).IsFound;
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch
            {
                found = false;
            }

            if (found && !token.IsCancellationRequested)
            {
                _stopDetected = true;
                Dispatcher.UIThread.Post(() =>
                {
                    if (!_isRunning)
                        return;

                    LoopInfoText.Text = "Đã nhận trạng thái STOP trong 1/4 góc phải trên FiveM • Đã tắt RỬA ĐÁ";
                    StopLoop(playSound: true);
                }, DispatcherPriority.Send);
                break;
            }

            try
            {
                await Task.Delay(80, token);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private double NextDelaySeconds()
    {
        _settings.NormalizeAndMigrate();

        double min = _settings.MinDelaySeconds;
        double max = _settings.MaxDelaySeconds;

        if (max <= min)
            return min;

        return min + (Random.Shared.NextDouble() * (max - min));
    }

    private static bool HasFiveMClientSizeChanged(ScreenRegion? region)
    {
        if (region == null || !region.IsRelativeToFiveM)
            return false;

        FiveMServices.FiveMWindowInfo? window = FiveMServices.FiveMTargetService.ResolveWindow();
        if (window == null || !window.IsValid)
            return false;

        return region.BaseClientWidth != window.ClientWidth ||
               region.BaseClientHeight != window.ClientHeight;
    }

    private static ScreenRegion? BuildCachedStopRegion(StopDetectionResult result)
    {
        ScreenRegion? baseRegion = result.ScanRegion;
        if (baseRegion == null || result.Width <= 0 || result.Height <= 0)
            return null;

        const int paddingX = 4;
        const int paddingY = 4;

        int minX = Math.Max(0, result.X - paddingX);
        int minY = Math.Max(0, result.Y - paddingY);
        int maxX = Math.Min(baseRegion.Width, result.X + result.Width + paddingX);
        int maxY = Math.Min(baseRegion.Height, result.Y + result.Height + paddingY);
        int width = Math.Max(20, maxX - minX);
        int height = Math.Max(12, maxY - minY);

        var region = new ScreenRegion
        {
            X = baseRegion.X + minX,
            Y = baseRegion.Y + minY,
            Width = width,
            Height = height
        };

        if (baseRegion.IsRelativeToFiveM && baseRegion.BaseClientWidth > 0 && baseRegion.BaseClientHeight > 0)
        {
            double baseX = baseRegion.RelativeX * baseRegion.BaseClientWidth;
            double baseY = baseRegion.RelativeY * baseRegion.BaseClientHeight;

            region.IsRelativeToFiveM = true;
            region.BaseClientWidth = baseRegion.BaseClientWidth;
            region.BaseClientHeight = baseRegion.BaseClientHeight;
            region.RelativeX = Math.Clamp((baseX + minX) / baseRegion.BaseClientWidth, 0, 1);
            region.RelativeY = Math.Clamp((baseY + minY) / baseRegion.BaseClientHeight, 0, 1);
            region.RelativeWidth = Math.Clamp(width / (double)baseRegion.BaseClientWidth, 0.01, 1);
            region.RelativeHeight = Math.Clamp(height / (double)baseRegion.BaseClientHeight, 0.01, 1);
        }

        return region;
    }


    private void SetCountdownProgress(double percent)
    {
        percent = Math.Clamp(percent, 0, 100);

        if (CountdownFill.RenderTransform is not ScaleTransform scale)
        {
            scale = new ScaleTransform(0, 1);
            CountdownFill.RenderTransform = scale;
        }

        scale.ScaleX = percent / 100.0;
        CountdownFill.Opacity = percent <= 0 ? 0.25 : 0.95;
    }

    private void LoadSettingsToUi()
    {
        _isLoadingUi = true;

        try
        {
        _settings.NormalizeAndMigrate();
        HotkeyText.Text = string.IsNullOrWhiteSpace(_settings.HotkeyDisplay) ? RuaDaSettings.DefaultHotkeyDisplay : _settings.HotkeyDisplay;
        MinDelayTextBox.Text = _settings.MinDelaySeconds.ToString("0.##", CultureInfo.InvariantCulture);
        MaxDelayTextBox.Text = _settings.MaxDelaySeconds.ToString("0.##", CultureInfo.InvariantCulture);
        StopThresholdSlider.Value = _settings.StopDetectThreshold * 100.0;
        StopThresholdText.Text = $"{StopThresholdSlider.Value:0}%";
        UpdateStopOcrRegionText();
        LoadSoundEffectsToUi();
        }
        finally
        {
            _isLoadingUi = false;
        }
    }

    private void LoadSoundEffectsToUi()
    {
        try
        {
            string current = _settings.StopSoundEffect;
            var items = RuaDaSoundEffectPlayer.LoadSoundNames().ToList();

            if (string.IsNullOrWhiteSpace(current))
                current = RuaDaSoundEffectPlayer.NoneItem;

            if (!items.Any(x => string.Equals(x, current, StringComparison.OrdinalIgnoreCase)))
                current = RuaDaSoundEffectPlayer.NoneItem;

            StopSoundComboBox.ItemsSource = items;
            StopSoundComboBox.SelectedItem = items.FirstOrDefault(x => string.Equals(x, current, StringComparison.OrdinalIgnoreCase))
                                             ?? RuaDaSoundEffectPlayer.NoneItem;
        }
        catch
        {
            StopSoundComboBox.ItemsSource = new[] { RuaDaSoundEffectPlayer.NoneItem };
            StopSoundComboBox.SelectedItem = RuaDaSoundEffectPlayer.NoneItem;
        }
    }

    private void BindAutoSaveEvents()
    {
        MinDelayTextBox.PropertyChanged += AutoSaveTextBoxChanged;
        MaxDelayTextBox.PropertyChanged += AutoSaveTextBoxChanged;
        StopSoundComboBox.SelectionChanged += (_, _) => AutoSaveSettings(restartIfRunning: false);
    }

    private void AutoSaveTextBoxChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property.Name == nameof(TextBox.Text))
        {
            AutoSaveSettings(restartIfRunning: true);
        }
    }

    private void AutoSaveSettings(bool restartIfRunning)
    {
        if (_isLoadingUi)
        {
            return;
        }

        double minSeconds = ParseDelay(MinDelayTextBox.Text, RuaDaSettings.DefaultMinDelaySeconds);
        double maxSeconds = ParseDelay(MaxDelayTextBox.Text, RuaDaSettings.DefaultMaxDelaySeconds);

        minSeconds = Math.Clamp(minSeconds, 0.05, 3600.0);
        maxSeconds = Math.Clamp(maxSeconds, 0.05, 3600.0);

        if (maxSeconds < minSeconds)
            (minSeconds, maxSeconds) = (maxSeconds, minSeconds);

        _settings.MinDelaySeconds = minSeconds;
        _settings.MaxDelaySeconds = maxSeconds;
        _settings.IntervalSeconds = Math.Clamp((minSeconds + maxSeconds) / 2.0, 0.05, 3600.0);
        _settings.StopSoundEffect = StopSoundComboBox.SelectedItem?.ToString() ?? RuaDaSoundEffectPlayer.NoneItem;
        _settings.StopDetectThreshold = Math.Clamp(StopThresholdSlider.Value / 100.0, 0.50, 0.999);
        _settings.Save();

        if (restartIfRunning && _isRunning)
        {
            StartLoop();
        }
    }

    private void SaveUiToSettings()
    {
        double minSeconds = ParseDelay(MinDelayTextBox.Text, RuaDaSettings.DefaultMinDelaySeconds);
        double maxSeconds = ParseDelay(MaxDelayTextBox.Text, RuaDaSettings.DefaultMaxDelaySeconds);

        minSeconds = Math.Clamp(minSeconds, 0.05, 3600.0);
        maxSeconds = Math.Clamp(maxSeconds, 0.05, 3600.0);

        if (maxSeconds < minSeconds)
            (minSeconds, maxSeconds) = (maxSeconds, minSeconds);

        _settings.MinDelaySeconds = minSeconds;
        _settings.MaxDelaySeconds = maxSeconds;
        _settings.IntervalSeconds = Math.Clamp((minSeconds + maxSeconds) / 2.0, 0.05, 3600.0);
        _settings.StopSoundEffect = StopSoundComboBox.SelectedItem?.ToString() ?? RuaDaSoundEffectPlayer.NoneItem;
        _settings.StopDetectThreshold = Math.Clamp(StopThresholdSlider.Value / 100.0, 0.50, 0.999);
        if (_settings.StopOcrRegion != null && FiveMServices.FiveMTargetService.IsFiveMAvailable())
        {
            _settings.StopOcrRegion = FiveMServices.FiveMTargetService.NormalizeRelativeRegion(_settings.StopOcrRegion);
            _cachedStopScanRegion = _settings.StopOcrRegion;
        }

        MinDelayTextBox.Text = _settings.MinDelaySeconds.ToString("0.##", CultureInfo.InvariantCulture);
        MaxDelayTextBox.Text = _settings.MaxDelaySeconds.ToString("0.##", CultureInfo.InvariantCulture);
        StopThresholdSlider.Value = _settings.StopDetectThreshold * 100.0;
        StopThresholdText.Text = $"{StopThresholdSlider.Value:0}%";
        UpdateStopOcrRegionText();
        LoadSoundEffectsToUi();
    }

    private async void SelectStopOcrRegion_Click(object? sender, RoutedEventArgs e)
    {
        SaveUiToSettings();

        Window? mainWindow = GetMainWindow();
        if (mainWindow == null)
        {
            LoopInfoText.Text = "Không tìm thấy cửa sổ chính";
            return;
        }

        RegionSelectorWindow? selectorWindow = null;

        try
        {
            LoopInfoText.Text = "Đang chọn vùng OCR LỖI...";
            selectorWindow = new RegionSelectorWindow();
            Task<ScreenRegion?> selectTask = selectorWindow.SelectRegionAsync();

            mainWindow.Hide();
            ScreenRegion? selectedRegion = await selectTask;
            mainWindow.Show();
            mainWindow.Activate();

            if (selectedRegion == null)
            {
                LoopInfoText.Text = "Đã huỷ chọn vùng OCR LỖI";
                return;
            }

            _settings.StopOcrRegion = selectedRegion;
            _cachedStopScanRegion = selectedRegion;
            _settings.Save();
            UpdateStopOcrRegionText();
            LoopInfoText.Text = $"Đã lưu vùng OCR LỖI: {selectedRegion}";
        }
        catch (Exception ex)
        {
            mainWindow.Show();
            mainWindow.Activate();
            LoopInfoText.Text = $"Lỗi chọn vùng OCR LỖI: {ex.Message}";

            try
            {
                selectorWindow?.Close();
            }
            catch
            {
            }
        }
    }

    private void PreviewStopOcrRegion_Click(object? sender, RoutedEventArgs e)
    {
        SaveUiToSettings();

        if (_settings.StopOcrRegion == null)
        {
            LoopInfoText.Text = "Chưa có vùng OCR LỖI để xem";
            return;
        }

        RegionPreviewWindow preview = new(_settings.StopOcrRegion);
        preview.Show();
        LoopInfoText.Text = "Đang hiển thị vùng OCR LỖI";
    }

    private void ClearStopOcrRegion_Click(object? sender, RoutedEventArgs e)
    {
        SaveUiToSettings();
        _settings.StopOcrRegion = null;
        _cachedStopScanRegion = null;
        _settings.Save();
        UpdateStopOcrRegionText();
        LoopInfoText.Text = "Đã xoá vùng OCR LỖI, lần tới sẽ tự scan 1/16 góc trên phải";
    }

    private void UpdateStopOcrRegionText()
    {
        if (StopOcrRegionText == null)
            return;

        StopOcrRegionText.Text = _settings.StopOcrRegion == null
            ? "Vùng OCR LỖI: tự scan 1/16 góc trên phải"
            : $"Vùng OCR LỖI: {_settings.StopOcrRegion}";
    }

    private static double ParseDelay(string? text, double fallback)
    {
        if (!double.TryParse((text ?? string.Empty).Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double value))
            return fallback;

        return value;
    }

    private void RegisterSavedHotkey()
    {
        _settings.NormalizeAndMigrate();
        bool ok = _hotkeyService.Register(_settings.HotkeyModifiers, _settings.HotkeyVirtualKey);
        if (!ok)
            LoopInfoText.Text = "Không register được hotkey hiện tại. Hãy record phím khác.";
    }

    private void Record_Click(object? sender, RoutedEventArgs e)
    {
        _isRecording = true;
        RecordButton.Content = "ĐANG GHI...";
        HotkeyText.Text = "NHẤN PHÍM...";
        Focus();
    }

    private void RuaDaView_KeyDown(object? sender, KeyEventArgs e)
    {
        if (!_isRecording)
            return;

        Key key = e.Key == Key.System ? e.Key : e.Key;
        if (key is Key.LeftAlt or Key.RightAlt or Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
            return;

        var parsed = RuaDaHotkeyService.FromAvaloniaKey(key, e.KeyModifiers);
        if (parsed.VirtualKey <= 0)
        {
            HotkeyText.Text = "PHÍM KHÔNG HỖ TRỢ";
            StopRecording(resetText: false);
            e.Handled = true;
            return;
        }

        _settings.HotkeyDisplay = parsed.Display;
        _settings.HotkeyModifiers = parsed.Modifiers;
        _settings.HotkeyVirtualKey = parsed.VirtualKey;
        _settings.Save();

        bool ok = _hotkeyService.Register(_settings.HotkeyModifiers, _settings.HotkeyVirtualKey);
        HotkeyText.Text = _settings.HotkeyDisplay;
        StopRecording(resetText: false);
        LoopInfoText.Text = ok ? "Đã lưu và register hotkey." : "Không register được hotkey này. Có thể đang bị app khác dùng.";
        e.Handled = true;
    }

    private void StopRecording(bool resetText = true)
    {
        if (!_isRecording)
            return;

        _isRecording = false;
        RecordButton.Content = "GHI PHÍM";
        if (resetText)
            HotkeyText.Text = _settings.HotkeyDisplay;
    }

    private void ReloadSounds_Click(object? sender, RoutedEventArgs e)
    {
        LoadSoundEffectsToUi();
        LoopInfoText.Text = "Đã reload danh sách sound effect.";
    }


    private void StopThresholdSlider_ValueChanged(object? sender, Avalonia.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        if (StopThresholdText != null)
            StopThresholdText.Text = $"{e.NewValue:0}%";

        AutoSaveSettings(restartIfRunning: false);
    }

    private void Save_Click(object? sender, RoutedEventArgs e)
    {
        SaveUiToSettings();
        _settings.Save();
        UpdateStatus();
    }

    private void Apply_Click(object? sender, RoutedEventArgs e)
    {
        SaveUiToSettings();
        _settings.Save();
        if (_isRunning)
            StartLoop();
        UpdateStatus();
    }

    private void UpdateStatus()
    {
        StatusText.Text = _isRunning ? "BẬT - AUTO BẤM E" : "TẮT";
        StatusText.Foreground = _isRunning ? new SolidColorBrush(Color.Parse("#A7FF2E")) : Brushes.Gray;

        if (!_isRunning)
        {
            LoopInfoText.Text = string.Empty;
            CountdownText.Text = "--.--s";
            ScanMatchText.Text = "KHỚP --%";
            SetCountdownProgress(0);
            ClearClockTimingState();
        }
        else
        {
            ShowOrUpdateGameOverlay();
        }
    }

    public void ShutdownOverlay()
    {
        ClearClockTimingState();
    }


    private void OnOverlayHubChanged(bool enabled)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (enabled && _isRunning)
                ShowOrUpdateGameOverlay();
            else
                ClearClockTimingState();
        });
    }

    private void ShowOrUpdateGameOverlay()
    {
        if (!_isRunning || !OverlayHubService.OverlaysEnabled || !OverlayHubService.RuaDaCountdownOverlayEnabled)
        {
            ClearClockTimingState();
            return;
        }

        // Countdown RỬA ĐÁ giờ được vẽ trực tiếp trong hõm dưới của đồng hồ.
        // Không mở cửa sổ overlay riêng nữa để tránh trùng HUD trên màn hình.
        RuaDaCountdownVisualState.Update(0, 0, false);
    }

    private void UpdateGameOverlay(double remainingSeconds, double totalSeconds)
    {
        if (!_isRunning || !OverlayHubService.OverlaysEnabled || !OverlayHubService.RuaDaCountdownOverlayEnabled)
        {
            ClearClockTimingState();
            return;
        }

        RuaDaCountdownVisualState.Update(remainingSeconds, totalSeconds, true);
    }

    private static void ClearClockTimingState()
    {
        RuaDaCountdownVisualState.Clear();
    }

    private static Window? GetMainWindow()
    {
        if (Avalonia.Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            return desktop.MainWindow;

        return null;
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        OverlayHubService.OverlaysEnabledChanged -= OnOverlayHubChanged;
        StopRecording();
        StopLoop();
        ClearClockTimingState();
        _hotkeyService.Dispose();
        _stopDetector.Dispose();
    }
}
