using System;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using LQAUTO.FiveMServices;
using LQAUTO.Core;
using LQAUTO.Modules.CanhBao;
using LQAUTO.Modules.CauCa;
using DrawingBitmap = System.Drawing.Bitmap;
using DrawingColor = System.Drawing.Color;
using DrawingGraphics = System.Drawing.Graphics;
using DrawingSize = System.Drawing.Size;

namespace LQAUTO.Modules.RaXe;

public partial class RaXeView : UserControl
{
    private readonly RaXeDetector _detector = new();
    private RaXeSettings _settings;
    private CancellationTokenSource? _scanCts;
    private bool _isRunning;
    private bool _isLoadingUi;
    private bool _wasAligned;
    private DateTime _lastPressUtc = DateTime.MinValue;
    private ScreenRegion? _cachedRegion;

    public bool IsRunning => _isRunning;

    public RaXeView()
    {
        InitializeComponent();
        _settings = RaXeSettings.Load();
        LoadSettingsToUi();
        BindAutoSaveEvents();
        UpdateStatus();
    }

    public bool StartFromModuleToggle()
    {
        SaveUiToSettings();
        _settings.Save();
        StartScanning();
        return true;
    }

    public void StopFromModuleToggle()
    {
        StopScanning();
    }

    private void StartScanning()
    {
        StopScanning(updateUi: false);
        _cachedRegion = _settings.Region;
        _wasAligned = false;
        _lastPressUtc = DateTime.MinValue;
        _isRunning = true;
        _scanCts = new CancellationTokenSource();
        _ = RunScanLoopAsync(_scanCts.Token);
        UpdateStatus();
    }

    private void StopScanning(bool updateUi = true)
    {
        try
        {
            _scanCts?.Cancel();
            _scanCts?.Dispose();
        }
        catch
        {
        }

        _scanCts = null;
        _isRunning = false;
        _wasAligned = false;
        MinigameActivityState.SetActive("RAXE", false);

        if (updateUi)
            UpdateStatus();
    }

    private async Task RunScanLoopAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                if (HasFiveMClientSizeChanged(_cachedRegion))
                    _cachedRegion = null;

                RaXeDetectionResult result = await Task.Run(
                    () => _detector.Detect(_cachedRegion, _settings.RedColor, _settings.RedColorMatchThreshold),
                    token);
                if (_cachedRegion == null && result.ScanRegion != null)
                    _cachedRegion = result.ScanRegion;

                bool confident = result.ShouldPress && result.Confidence >= _settings.ConfidenceThreshold;
                MinigameActivityState.SetActive("RAXE", result.RedPixels > 0, 500);
                bool cooldownReady = (DateTime.UtcNow - _lastPressUtc).TotalMilliseconds >= _settings.PressCooldownMs;

                if (confident && !_wasAligned && cooldownReady)
                {
                    _lastPressUtc = DateTime.UtcNow;
                    await RaXeInputService.PressEAsync(token);
                }

                _wasAligned = confident;
                UpdateDetectionUi(result, confident);

                await Task.Delay(Math.Clamp(_settings.ScanIntervalMs, 4, 60), token);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                UpdateDetectionUi(RaXeDetectionResult.NotFound(ex.Message), false);
                try
                {
                    await Task.Delay(120, token);
                }
                catch
                {
                    break;
                }
            }
        }
    }

    private void LoadSettingsToUi()
    {
        _isLoadingUi = true;
        try
        {
            ScanIntervalBox.Text = _settings.ScanIntervalMs.ToString();
            CooldownBox.Text = _settings.PressCooldownMs.ToString();
            ThresholdSlider.Value = Math.Clamp(_settings.ConfidenceThreshold * 100.0, 60, 99);
            ThresholdText.Text = $"{ThresholdSlider.Value:0}%";
            RedMatchSlider.Value = Math.Clamp(_settings.RedColorMatchThreshold * 100.0, 80, 100);
            RedMatchText.Text = $"{RedMatchSlider.Value:0}%";
            UpdateRedColorUi();
        }
        finally
        {
            _isLoadingUi = false;
        }

        UpdateRegionText();
    }

    private void BindAutoSaveEvents()
    {
        ScanIntervalBox.PropertyChanged += TextBoxChanged;
        CooldownBox.PropertyChanged += TextBoxChanged;
    }

    private void TextBoxChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (_isLoadingUi || e.Property.Name != nameof(TextBox.Text))
            return;

        SaveUiToSettings();
    }

    private void RedMatchSlider_ValueChanged(object? sender, Avalonia.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        if (_isLoadingUi)
            return;

        RedMatchText.Text = $"{RedMatchSlider.Value:0}%";
        SaveUiToSettings();
    }

    private void ThresholdSlider_ValueChanged(object? sender, Avalonia.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        if (_isLoadingUi)
            return;

        ThresholdText.Text = $"{ThresholdSlider.Value:0}%";
        SaveUiToSettings();
    }

    private void SaveUiToSettings()
    {
        _settings.ScanIntervalMs = ParseIntOrDefault(ScanIntervalBox.Text, 8, 4, 60);
        _settings.PressCooldownMs = ParseIntOrDefault(CooldownBox.Text, 450, 120, 2000);
        _settings.ConfidenceThreshold = Math.Clamp(ThresholdSlider.Value / 100.0, 0.60, 0.99);
        _settings.RedColorMatchThreshold = Math.Clamp(RedMatchSlider.Value / 100.0, 0.80, 1.00);
        if (string.IsNullOrWhiteSpace(_settings.RedColor))
            _settings.RedColor = "#E5262D";

        if (_settings.Region != null && FiveMTargetService.IsFiveMAvailable())
            _settings.Region = FiveMTargetService.NormalizeRelativeRegion(_settings.Region);

        _settings.Save();
        UpdateRedColorUi();
    }

    private async void DetectRedColor_Click(object? sender, RoutedEventArgs e)
    {
        SaveUiToSettings();

        Window? mainWindow = GetMainWindow();
        if (mainWindow == null)
        {
            ReasonText.Text = "Không tìm thấy cửa sổ chính";
            return;
        }

        ClickPointSelectorWindow? selectorWindow = null;

        try
        {
            ReasonText.Text = "Click vào phần đỏ của vòng hoặc kim để lấy màu";
            selectorWindow = new ClickPointSelectorWindow(dimBackground: false);
            Task<PixelPoint?> selectTask = selectorWindow.SelectPointAsync();

            mainWindow.Hide();
            PixelPoint? point = await selectTask;
            mainWindow.Show();
            mainWindow.Activate();

            if (point == null)
            {
                ReasonText.Text = "Đã huỷ detect màu";
                return;
            }

            DrawingColor color = CaptureScreenColor(point.Value);
            _settings.RedColor = $"#{color.R:X2}{color.G:X2}{color.B:X2}";
            _settings.Save();
            UpdateRedColorUi();
            ReasonText.Text = $"Đã lưu màu đỏ {_settings.RedColor}";
        }
        catch (Exception ex)
        {
            mainWindow.Show();
            mainWindow.Activate();
            ReasonText.Text = "Lỗi detect màu: " + ex.Message;
            try { selectorWindow?.Close(); } catch { }
        }
    }

    private static DrawingColor CaptureScreenColor(PixelPoint point)
    {
        using DrawingBitmap bitmap = new(1, 1);
        using DrawingGraphics graphics = DrawingGraphics.FromImage(bitmap);
        graphics.CopyFromScreen(point.X, point.Y, 0, 0, new DrawingSize(1, 1));
        return bitmap.GetPixel(0, 0);
    }

    private void UpdateRedColorUi()
    {
        string color = string.IsNullOrWhiteSpace(_settings.RedColor) ? "#E5262D" : _settings.RedColor.Trim();
        RedColorText.Text = $"Màu đỏ: {color}";

        try
        {
            RedColorSwatch.Background = new SolidColorBrush(Color.Parse(color));
        }
        catch
        {
            RedColorSwatch.Background = new SolidColorBrush(Color.Parse("#E5262D"));
        }
    }

    private async void SelectRegion_Click(object? sender, RoutedEventArgs e)
    {
        RegionSelectorWindow selector = new();
        ScreenRegion? region = await selector.SelectRegionAsync();
        if (region == null)
            return;

        _settings.Region = region;
        _cachedRegion = region;
        _settings.Save();
        UpdateRegionText();
    }

    private void PreviewRegion_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            ScreenRegion region = _settings.Region ?? CreatePreviewDefaultRegion();
            RegionPreviewWindow preview = new(region);
            Window? owner = GetMainWindow();
            if (owner != null)
                preview.Show(owner);
            else
                preview.Show();
        }
        catch (Exception ex)
        {
            ReasonText.Text = "LOI XEM VUNG: " + ex.Message;
        }
    }

    private void ClearRegion_Click(object? sender, RoutedEventArgs e)
    {
        _settings.Region = null;
        _cachedRegion = null;
        _settings.Save();
        UpdateRegionText();
    }

    private static ScreenRegion CreatePreviewDefaultRegion()
    {
        FiveMWindowInfo? window = FiveMTargetService.ResolveWindow();
        if (window == null || !window.IsValid)
            throw new InvalidOperationException("Không tìm thấy cửa sổ FiveM.");

        int size = Math.Max(80, (int)Math.Round(Math.Min(window.ClientWidth, window.ClientHeight) * 0.22));
        int x = Math.Max(0, (window.ClientWidth - size) / 2);
        int y = Math.Max(0, (window.ClientHeight - size) / 2);

        return new ScreenRegion
        {
            X = window.ClientX + x,
            Y = window.ClientY + y,
            Width = Math.Min(size, window.ClientWidth),
            Height = Math.Min(size, window.ClientHeight),
            IsRelativeToFiveM = true,
            BaseClientWidth = window.ClientWidth,
            BaseClientHeight = window.ClientHeight,
            RelativeX = x / (double)window.ClientWidth,
            RelativeY = y / (double)window.ClientHeight,
            RelativeWidth = Math.Min(size, window.ClientWidth) / (double)window.ClientWidth,
            RelativeHeight = Math.Min(size, window.ClientHeight) / (double)window.ClientHeight
        };
    }

    private void UpdateDetectionUi(RaXeDetectionResult result, bool confident)
    {
        Dispatcher.UIThread.Post(() =>
        {
            DecisionText.Text = confident ? "BẤM E" : "CHỜ";
            DecisionText.Foreground = confident
                ? new SolidColorBrush(Color.Parse("#FF3158"))
                : (IBrush)(Application.Current?.FindResource("AppPrimaryBrush") as IBrush ?? Brushes.White);
            ReasonText.Text = result.Reason;
            ConfidenceText.Text = $"{result.Confidence * 100.0:0.0}%";
            StatsText.Text = $"Góc {result.IndicatorAngle} | Đỏ {result.RedPixels} | Vùng {result.TargetAngleBins}";

            if (ConfidenceFill.RenderTransform is ScaleTransform scale)
                scale.ScaleX = Math.Clamp(result.Confidence, 0, 1);
        }, DispatcherPriority.Background);
    }

    private void UpdateRegionText()
    {
        RegionText.Text = _settings.Region == null
            ? "Tự động vùng giữa FiveM 10% x 10%"
            : "Vùng: " + _settings.Region;
    }

    private void UpdateStatus()
    {
        StatusText.Text = _isRunning ? "ĐANG CHẠY" : "TẮT";
        if (!_isRunning)
        {
            DecisionText.Text = "CHƯA CHẠY";
            ReasonText.Text = "Đang chờ bật module";
        }
    }

    private static bool HasFiveMClientSizeChanged(ScreenRegion? region)
    {
        if (region == null || !region.IsRelativeToFiveM)
            return false;

        FiveMWindowInfo? window = FiveMTargetService.ResolveWindow();
        if (window == null || !window.IsValid)
            return false;

        return region.BaseClientWidth != window.ClientWidth ||
               region.BaseClientHeight != window.ClientHeight;
    }

    private static int ParseIntOrDefault(string? value, int defaultValue, int min, int max)
    {
        if (!int.TryParse(value, out int parsed))
            parsed = defaultValue;

        return Math.Clamp(parsed, min, max);
    }

    private static Window? GetMainWindow()
    {
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            return desktop.MainWindow;

        return null;
    }
}
