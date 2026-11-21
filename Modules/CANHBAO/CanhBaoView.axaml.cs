using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.Media;
using LQAUTO.Core;
using LQAUTO.Modules.CauCa;

namespace LQAUTO.Modules.CanhBao;

public partial class CanhBaoView : UserControl
{
    private CanhBaoSettings _settings;
    private bool _isModuleOn;
    private CancellationTokenSource? _monitorCancellation;
    private CancellationTokenSource? _testAlertCancellation;
    private CanhBaoOverlayWindow? _overlayWindow;
    private bool _healthAlertActive;
    private bool _armorAlertActive;
    private bool _foodAlertActive;
    private bool _waterAlertActive;
    private DateTime _nextAutoPressAllowedUtc = DateTime.MinValue;
    private DateTime _nextDynamicHudScanUtc = DateTime.MinValue;
    private CanhBaoRedLevelDetector.HudMeasurement? _lastDynamicHud;
    private IReadOnlyList<CanhBaoAudioOutputDevice> _audioDevices = Array.Empty<CanhBaoAudioOutputDevice>();
    private bool _isLoadingUi;

    public CanhBaoView()
    {
        InitializeComponent();

        _settings = CanhBaoSettings.Load();
        OverlayHubService.OverlaysEnabledChanged += OnOverlayHubChanged;

        LoadSettingsToUi();
        BindAutoSaveEvents();
        LoadAudioDeviceListAsync(false);
        RegisterCleanupHandlers();
    }

    public bool SetModuleStatus(bool isOn)
    {
        if (isOn)
        {
            return StartMonitoring();
        }

        StopMonitoring();
        return true;
    }

    private void RegisterCleanupHandlers()
    {
        if (Avalonia.Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.Exit += (_, _) => StopMonitoring();

            if (desktop.MainWindow != null)
            {
                desktop.MainWindow.Closing += (_, _) => StopMonitoring();
                desktop.MainWindow.Closed += (_, _) => StopMonitoring();
            }
        }
    }

    private async void DetectHudColor_Click(object? sender, RoutedEventArgs e)
    {
        SaveSettings();
        Window? mainWindow = GetMainWindow();
        if (mainWindow == null)
        {
            StatusText.Text = BuildStatusText("Không tìm thấy cửa sổ chính");
            return;
        }

        ClickPointSelectorWindow? selectorWindow = null;
        try
        {
            StatusText.Text = BuildStatusText("Đang nhận màu HUD: click vào phần fill còn màu của thanh HUD...");
            selectorWindow = new ClickPointSelectorWindow();
            Task<Avalonia.PixelPoint?> selectTask = selectorWindow.SelectPointAsync();
            mainWindow.Hide();
            Avalonia.PixelPoint? point = await selectTask;
            mainWindow.Show();
            mainWindow.Activate();

            if (point == null)
            {
                StatusText.Text = BuildStatusText("Đã huỷ nhận màu HUD");
                return;
            }

            System.Drawing.Color color = CanhBaoRedLevelDetector.DetectHudFillColorFromClickPoint(point.Value.X, point.Value.Y);
            _settings.HudFillColor = $"#{color.R:X2}{color.G:X2}{color.B:X2}";
            _settings.Save();
            if (HudColorText != null)
                HudColorText.Text = $"Màu HUD đã lưu: {_settings.HudFillColor} • để HUD hiện rõ rồi bấm DETECT HUD.";
            StatusText.Text = BuildStatusText($"Đã lưu màu HUD {_settings.HudFillColor}");
        }
        catch (Exception ex)
        {
            mainWindow.Show();
            mainWindow.Activate();
            StatusText.Text = BuildStatusText($"Nhận màu lỗi: {ex.Message}");
            try { selectorWindow?.Close(); } catch { }
        }
    }

    private async void DetectArmorColor_Click(object? sender, RoutedEventArgs e)
    {
        SaveSettings();
        Window? mainWindow = GetMainWindow();
        if (mainWindow == null)
        {
            StatusText.Text = BuildStatusText("Không tìm thấy cửa sổ chính");
            return;
        }

        ClickPointSelectorWindow? selectorWindow = null;
        try
        {
            StatusText.Text = BuildStatusText("Click vào phần xanh đang fill của thanh giáp...");
            selectorWindow = new ClickPointSelectorWindow();
            Task<Avalonia.PixelPoint?> selectTask = selectorWindow.SelectPointAsync();
            mainWindow.Hide();
            Avalonia.PixelPoint? point = await selectTask;
            mainWindow.Show();
            mainWindow.Activate();
            if (point == null)
                return;

            System.Drawing.Color color = CanhBaoRedLevelDetector.DetectHudFillColorFromClickPoint(point.Value.X, point.Value.Y);
            _settings.ArmorHudFillColor = $"#{color.R:X2}{color.G:X2}{color.B:X2}";
            _settings.Save();
            HudColorText.Text = $"Máu {_settings.HudFillColor} • Giáp {_settings.ArmorHudFillColor}. Bấm DETECT HUD.";
            StatusText.Text = BuildStatusText($"Đã lưu màu giáp {_settings.ArmorHudFillColor}");
        }
        catch (Exception ex)
        {
            mainWindow.Show();
            mainWindow.Activate();
            StatusText.Text = BuildStatusText($"Nhận màu giáp lỗi: {ex.Message}");
            try { selectorWindow?.Close(); } catch { }
        }
    }


    private async void FixHud_Click(object? sender, RoutedEventArgs e)
    {
        SaveSettings();
        Window? mainWindow = GetMainWindow();

        try
        {
            StatusText.Text = BuildStatusText("Đang calibration: yêu cầu máu 100%, giáp 100% và oxy hiện rõ...");
            mainWindow?.Hide();
            await Task.Delay(250);

            CanhBaoRedLevelDetector.HudMeasurement? hud = await Task.Run(() =>
                CanhBaoRedLevelDetector.TryMeasureSlantedHud(
                    _settings.HudFillColor,
                    _settings.HudFillColorTolerance,
                    _settings.ArmorHudFillColor,
                    _settings.ArmorHudFillColorTolerance,
                    calibrateFullBars: true));

            mainWindow?.Show();
            mainWindow?.Activate();

            if (hud == null)
            {
                StatusText.Text = BuildStatusText("Không tìm thấy HUD nghiêng mới. Hãy để HUD hiện rõ ở góc trái dưới rồi bấm DETECT HUD lại.");
                return;
            }

            _settings.HealthRegion = SaveDynamicHudRegion(hud.HealthRegion);
            _settings.ArmorRegion = SaveDynamicHudRegion(hud.ArmorRegion);
            _settings.FoodRegion = SaveDynamicHudRegion(hud.FoodRegion);
            _settings.WaterRegion = SaveDynamicHudRegion(hud.WaterRegion);
            _settings.OxygenRegion = SaveDynamicHudRegion(hud.OxygenRegion);
            _settings.StressRegion = SaveDynamicHudRegion(hud.StressRegion);
            _settings.BodyHealthRegion = SaveDynamicHudRegion(hud.BodyHealthRegion);

            _settings.Save();
            LoadRegionTexts();
            _lastDynamicHud = hud;
            _nextDynamicHudScanUtc = DateTime.UtcNow.AddMilliseconds(500);

            HealthPercentText.Text = FormatPercentStatus(hud.HealthPercent, _settings.HealthEnabled, _settings.HealthThreshold);
            ArmorPercentText.Text = FormatPercentStatus(hud.ArmorPercent, _settings.ArmorEnabled, _settings.ArmorThreshold);
            FoodPercentText.Text = FormatPercentStatus(hud.FoodPercent, _settings.FoodEnabled, _settings.FoodThreshold);
            WaterPercentText.Text = FormatPercentStatus(hud.WaterPercent, _settings.WaterEnabled, _settings.WaterThreshold);
            OxygenPercentText.Text = FormatPassivePercentStatus(hud.OxygenPercent);
            StressPercentText.Text = FormatPassivePercentStatus(hud.StressPercent);
            BodyHealthPercentText.Text = FormatPassivePercentStatus(hud.BodyHealthPercent);

            string armorStatus = hud.ArmorRegion == null ? "giáp đang ẩn" : "đã thấy giáp";
            StatusText.Text = BuildStatusText($"Đã detect 5 thanh nhỏ + máu ({armorStatus}). Khi lên/xuống xe, vị trí sẽ tự bám lại theo minimap.");
        }
        catch (Exception ex)
        {
            mainWindow?.Show();
            mainWindow?.Activate();
            StatusText.Text = BuildStatusText($"Detect HUD lỗi: {ex.Message}");
        }
    }

    private static ScreenRegion? SaveDynamicHudRegion(ScreenRegion? region)
        => region == null
            ? null
            : LQAUTO.FiveMServices.FiveMTargetService.MakeRelativeIfTargetActive(region);

    private static int ResolveSavedWidth(ScreenRegion? region)
    {
        if (region == null)
            return 0;
        return ScreenCaptureService.ResolveRegion(region).Width;
    }

    private void PreviewRegion_Click(object? sender, RoutedEventArgs e)
    {
        SaveSettings();

        string regionType = GetRegionType(sender);
        ScreenRegion? region = GetRegion(regionType);

        if (region == null)
        {
            StatusText.Text = BuildStatusText($"Vui lòng chọn điểm {GetDisplayName(regionType)} trước");
            return;
        }

        RegionPreviewWindow preview = new RegionPreviewWindow(region, followSlantedHud: true);

        preview.Show();

        StatusText.Text = BuildStatusText($"Đang hiển thị vùng tự tính {GetDisplayName(regionType)}");
    }

    private void Save_Click(object? sender, RoutedEventArgs e)
    {
        SaveSettings();

        StatusText.Text = BuildStatusText("Đã lưu cấu hình");
    }

private void DeleteData_Click(object? sender, RoutedEventArgs e)
{
    StopMonitoring();

    CanhBaoSettings.Delete();
    _settings = new CanhBaoSettings();

    LoadSettingsToUi();

    StatusText.Text = BuildStatusText("Đã xoá data CẢNH BÁO");
}

    private void TestAudio_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button button || button.Tag is not string fileName)
        {
            StatusText.Text = BuildStatusText("Không xác định được file audio test");
            return;
        }

        SaveSettings();

        string status = CanhBaoAlertAudioPlayer.TestPlay(fileName, GetAlertVolume(), GetSelectedAudioOutputDeviceId(), GetSelectedAlertRepeatCount());
        StatusText.Text = BuildStatusText(status);
    }

    private async void TestAlert_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button button || button.Tag is not string alertType)
        {
            StatusText.Text = BuildStatusText("Không xác định được loại cảnh báo test");
            return;
        }

        bool testHealth = string.Equals(alertType, "Health", StringComparison.OrdinalIgnoreCase);
        bool testArmor = string.Equals(alertType, "Armor", StringComparison.OrdinalIgnoreCase);
        bool testFood = string.Equals(alertType, "Food", StringComparison.OrdinalIgnoreCase);
        bool testWater = string.Equals(alertType, "Water", StringComparison.OrdinalIgnoreCase);

        if (!testHealth && !testArmor && !testFood && !testWater)
        {
            StatusText.Text = BuildStatusText("Không hỗ trợ loại cảnh báo test này");
            return;
        }

        await RunScreenAlertTestAsync(testHealth, testArmor, testFood, testWater);
    }

    private async Task RunScreenAlertTestAsync(bool testHealth, bool testArmor, bool testFood, bool testWater)
    {
        _testAlertCancellation?.Cancel();
        _testAlertCancellation?.Dispose();
        _testAlertCancellation = new CancellationTokenSource();
        CancellationToken token = _testAlertCancellation.Token;

        SaveSettings();

        bool wasModuleOn = _isModuleOn;
        string label = testHealth ? "Máu" : testArmor ? "Giáp" : testFood ? "Đồ ăn" : "Nước";

        ShowOverlayWindow(forceForTest: true);
        StatusText.Text = BuildStatusText($"Đang test cảnh báo {label} trong 3 giây");

        DateTime endAt = DateTime.UtcNow.AddSeconds(3);

        try
        {
            while (DateTime.UtcNow < endAt && !token.IsCancellationRequested)
            {
                bool blinkOn = DateTime.Now.Millisecond < 500;

                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    ShowOverlayWindow(forceForTest: true);
                    _overlayWindow?.UpdateTestAlerts(
                        _settings.HealthRegion, testHealth,
                        _settings.ArmorRegion, testArmor,
                        _settings.FoodRegion, testFood,
                        _settings.WaterRegion, testWater,
                        _settings.OxygenRegion,
                        _settings.StressRegion,
                        _settings.BodyHealthRegion,
                        _settings.OverlayTextColor,
                        _settings.OverlayFontSize,
                        _settings.AlertPulsePreset,
                        blinkOn,
                        OverlayHubService.HideFromCapture);
                });

                await Task.Delay(80, token);
            }
        }
        catch (TaskCanceledException)
        {
        }
        finally
        {
            if (!token.IsCancellationRequested)
            {
                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    _overlayWindow?.ClearTestAlerts();

                    if (!wasModuleOn)
                    {
                        CloseOverlayWindow();
                    }

                    StatusText.Text = BuildStatusText($"Đã test xong cảnh báo {label}");
                });
            }
        }
    }

    private string GetSelectedPulsePreset()
    {
        if (AlertPulsePresetComboBox?.SelectedItem is ComboBoxItem item)
        {
            if (item.Tag is string tag && !string.IsNullOrWhiteSpace(tag))
                return tag.Trim();

            if (item.Content is string text && !string.IsNullOrWhiteSpace(text))
                return text.Trim();
        }

        return "TACTICAL";
    }

    private void SelectPulsePreset(string? preset)
    {
        string normalized = string.IsNullOrWhiteSpace(preset) ? "TACTICAL" : preset.Trim();

        int index = 0;

        foreach (object? entry in AlertPulsePresetComboBox.Items)
        {
            if (entry is ComboBoxItem item &&
                ((item.Tag is string tag && string.Equals(tag, normalized, StringComparison.OrdinalIgnoreCase)) ||
                 (item.Content is string text && string.Equals(text, normalized, StringComparison.OrdinalIgnoreCase))))
            {
                AlertPulsePresetComboBox.SelectedIndex = index;
                return;
            }

            index++;
        }

        AlertPulsePresetComboBox.SelectedIndex = 1;
    }

    private int GetSelectedAlertRepeatCount()
    {
        if (AlertRepeatCountComboBox?.SelectedItem is ComboBoxItem item)
        {
            if (item.Tag is string tagText && int.TryParse(tagText, out int tagValue))
                return Math.Clamp(tagValue, 1, 5);

            if (item.Content is string contentText)
            {
                string digits = new(contentText.Where(char.IsDigit).ToArray());
                if (int.TryParse(digits, out int contentValue))
                    return Math.Clamp(contentValue, 1, 5);
            }
        }

        return 3;
    }

    private void SelectAlertRepeatCount(int repeatCount)
    {
        int normalized = Math.Clamp(repeatCount, 1, 5);
        int index = 0;

        foreach (object? entry in AlertRepeatCountComboBox.Items)
        {
            if (entry is ComboBoxItem item &&
                item.Tag is string tagText &&
                int.TryParse(tagText, out int value) &&
                value == normalized)
            {
                AlertRepeatCountComboBox.SelectedIndex = index;
                return;
            }

            index++;
        }

        AlertRepeatCountComboBox.SelectedIndex = normalized - 1;
    }

    private void AlertAudioDeviceComboBox_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_settings == null || AlertAudioDeviceComboBox.SelectedItem is not CanhBaoAudioOutputDevice device)
        {
            return;
        }

        _settings.AlertAudioDeviceId = device.Id;
        AutoSaveSettings();
        StatusText.Text = BuildStatusText($"Đã chọn audio session: {device}");
    }

    private void RefreshAudioDevices_Click(object? sender, RoutedEventArgs e)
    {
        LoadAudioDeviceListAsync(true);
        StatusText.Text = BuildStatusText("Đã làm mới danh sách thiết bị âm thanh");
    }

    private void RefreshAudioDeviceList(bool keepCurrentSelection)
    {
        string selectedId = keepCurrentSelection
            ? GetSelectedAudioOutputDeviceId()
            : _settings?.AlertAudioDeviceId ?? string.Empty;

        _audioDevices = CanhBaoAlertAudioPlayer.GetOutputDevices();
        AlertAudioDeviceComboBox.ItemsSource = _audioDevices;

        int selectedIndex = 0;

        for (int i = 0; i < _audioDevices.Count; i++)
        {
            if (string.Equals(_audioDevices[i].Id, selectedId, StringComparison.OrdinalIgnoreCase))
            {
                selectedIndex = i;
                break;
            }
        }

        AlertAudioDeviceComboBox.SelectedIndex = selectedIndex;
    }

    private string GetSelectedAudioOutputDeviceId()
    {
        return AlertAudioDeviceComboBox.SelectedItem is CanhBaoAudioOutputDevice device
            ? device.Id
            : string.Empty;
    }

    private void LoadAudioDeviceListAsync(bool keepCurrentSelection)
    {
        string selectedId = keepCurrentSelection
            ? GetSelectedAudioOutputDeviceId()
            : _settings?.AlertAudioDeviceId ?? string.Empty;

        _audioDevices = new[] { new CanhBaoAudioOutputDevice(string.Empty, "Default Windows Output", true) };
        AlertAudioDeviceComboBox.ItemsSource = _audioDevices;
        AlertAudioDeviceComboBox.SelectedIndex = 0;

        _ = Task.Run(CanhBaoAlertAudioPlayer.GetOutputDevices).ContinueWith(task =>
        {
            IReadOnlyList<CanhBaoAudioOutputDevice> devices = task.Status == TaskStatus.RanToCompletion
                ? task.Result
                : new[] { new CanhBaoAudioOutputDevice(string.Empty, "Default Windows Output", true) };

            Dispatcher.UIThread.Post(() =>
            {
                _audioDevices = devices;
                AlertAudioDeviceComboBox.ItemsSource = _audioDevices;

                int selectedIndex = 0;
                for (int i = 0; i < _audioDevices.Count; i++)
                {
                    if (string.Equals(_audioDevices[i].Id, selectedId, StringComparison.OrdinalIgnoreCase))
                    {
                        selectedIndex = i;
                        break;
                    }
                }

                AlertAudioDeviceComboBox.SelectedIndex = selectedIndex;

                if (keepCurrentSelection)
                    StatusText.Text = BuildStatusText("Da lam moi danh sach thiet bi am thanh");
            });
        });
    }

    private void SelectAudioDeviceById(string? deviceId)
    {
        if (_audioDevices.Count == 0)
        {
            _audioDevices = new[] { new CanhBaoAudioOutputDevice(string.Empty, "Default Windows Output", true) };
            AlertAudioDeviceComboBox.ItemsSource = _audioDevices;
        }

        int selectedIndex = 0;

        for (int i = 0; i < _audioDevices.Count; i++)
        {
            if (string.Equals(_audioDevices[i].Id, deviceId ?? string.Empty, StringComparison.OrdinalIgnoreCase))
            {
                selectedIndex = i;
                break;
            }
        }

        AlertAudioDeviceComboBox.SelectedIndex = selectedIndex;
    }

    private void AlertVolumeSlider_ValueChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        int volume = GetAlertVolume();

        if (AlertVolumeText != null)
        {
            AlertVolumeText.Text = $"{volume}%";
        }

        if (_settings != null)
        {
            _settings.AlertVolume = volume;
            AutoSaveSettings();
        }
    }

    private int GetAlertVolume()
    {
        return Math.Clamp((int)Math.Round(AlertVolumeSlider.Value), 0, 100);
    }

    private void BindAutoSaveEvents()
    {
        TextBox[] textBoxes =
        [
            HealthThresholdBox,
            ArmorThresholdBox,
            FoodThresholdBox,
            WaterThresholdBox,
            HealthAutoPressKeyBox,
            HealthAutoPressCooldownBox,
            ArmorAutoPressKeyBox,
            ArmorAutoPressCooldownBox,
            FoodAutoPressKeyBox,
            FoodAutoPressCooldownBox,
            WaterAutoPressKeyBox,
            WaterAutoPressCooldownBox,
            OverlayFontSizeBox,
            ScanIntervalBox
        ];

        foreach (TextBox textBox in textBoxes)
        {
            textBox.PropertyChanged += AutoSaveTextBoxChanged;
        }

        CheckBox[] checkBoxes =
        [
            HealthEnabledCheckBox,
            ArmorEnabledCheckBox,
            FoodEnabledCheckBox,
            WaterEnabledCheckBox,
            HealthAutoPressCheckBox,
            ArmorAutoPressCheckBox,
            FoodAutoPressCheckBox,
            WaterAutoPressCheckBox,
            ShowHudOverlayCheckBox
        ];

        foreach (CheckBox checkBox in checkBoxes)
        {
            checkBox.PropertyChanged += AutoSaveCheckBoxChanged;
        }

        AlertPulsePresetComboBox.SelectionChanged += (_, _) => AutoSaveSettings();
        AlertRepeatCountComboBox.SelectionChanged += (_, _) => AutoSaveSettings();
    }

    private void AutoSaveTextBoxChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property.Name == nameof(TextBox.Text))
        {
            AutoSaveSettings();
        }
    }

    private void AutoSaveCheckBoxChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property.Name == nameof(CheckBox.IsChecked))
        {
            AutoSaveSettings();
        }
    }

    private void AutoSaveSettings()
    {
        if (_isLoadingUi)
        {
            return;
        }

        SaveSettings();
    }

    private void LoadSettingsToUi()
    {
        _isLoadingUi = true;

        try
        {
        HealthEnabledCheckBox.IsChecked = _settings.HealthEnabled;
        ArmorEnabledCheckBox.IsChecked = _settings.ArmorEnabled;
        FoodEnabledCheckBox.IsChecked = _settings.FoodEnabled;
        WaterEnabledCheckBox.IsChecked = _settings.WaterEnabled;
        HealthThresholdBox.Text = _settings.HealthThreshold;
        ArmorThresholdBox.Text = _settings.ArmorThreshold;
        FoodThresholdBox.Text = _settings.FoodThreshold;
        WaterThresholdBox.Text = _settings.WaterThreshold;
        HealthAutoPressCheckBox.IsChecked = _settings.HealthAutoPressEnabled;
        HealthAutoPressKeyBox.Text = _settings.HealthAutoPressKey;
        HealthAutoPressCooldownBox.Text = _settings.HealthAutoPressCooldown;
        ArmorAutoPressCheckBox.IsChecked = _settings.ArmorAutoPressEnabled;
        ArmorAutoPressKeyBox.Text = _settings.ArmorAutoPressKey;
        ArmorAutoPressCooldownBox.Text = _settings.ArmorAutoPressCooldown;
        FoodAutoPressCheckBox.IsChecked = _settings.FoodAutoPressEnabled;
        FoodAutoPressKeyBox.Text = _settings.FoodAutoPressKey;
        FoodAutoPressCooldownBox.Text = _settings.FoodAutoPressCooldown;
        WaterAutoPressCheckBox.IsChecked = _settings.WaterAutoPressEnabled;
        WaterAutoPressKeyBox.Text = _settings.WaterAutoPressKey;
        WaterAutoPressCooldownBox.Text = _settings.WaterAutoPressCooldown;
        ShowHudOverlayCheckBox.IsChecked = _settings.ShowOverlay;
        OverlayFontSizeBox.Text = _settings.OverlayFontSize;
        ScanIntervalBox.Text = Math.Clamp(_settings.ScanIntervalMs, 50, 2000).ToString();
        SelectPulsePreset(_settings.AlertPulsePreset);
        SelectAlertRepeatCount(_settings.AlertRepeatCount);
        AlertVolumeSlider.Value = Math.Clamp(_settings.AlertVolume, 0, 100);
        AlertVolumeText.Text = $"{Math.Clamp(_settings.AlertVolume, 0, 100)}%";
        SelectAudioDeviceById(_settings.AlertAudioDeviceId);
        }
        finally
        {
            _isLoadingUi = false;
        }
        if (HudColorText != null)
            HudColorText.Text = $"Màu máu: {_settings.HudFillColor} • Màu giáp: {_settings.ArmorHudFillColor}. DETECT HUD sẽ fit hình tứ giác theo pixel thật.";

        LoadRegionTexts();
        ResetPercentTexts();

        StatusText.Text = "TẮT | Chờ";
    }

    private void LoadRegionTexts()
    {
        HealthRegionText.Text = FormatRegion(_settings.HealthRegion);
        ArmorRegionText.Text = FormatRegion(_settings.ArmorRegion);
        FoodRegionText.Text = FormatRegion(_settings.FoodRegion);
        WaterRegionText.Text = FormatRegion(_settings.WaterRegion);
        OxygenRegionText.Text = FormatRegion(_settings.OxygenRegion);
        StressRegionText.Text = FormatRegion(_settings.StressRegion);
        BodyHealthRegionText.Text = FormatRegion(_settings.BodyHealthRegion);
    }

    private void SaveSettings()
    {
        _settings.HealthEnabled = HealthEnabledCheckBox.IsChecked == true;
        _settings.ArmorEnabled = ArmorEnabledCheckBox.IsChecked == true;
        _settings.FoodEnabled = FoodEnabledCheckBox.IsChecked == true;
        _settings.WaterEnabled = WaterEnabledCheckBox.IsChecked == true;
        _settings.HealthThreshold = HealthThresholdBox.Text ?? "20";
        _settings.ArmorThreshold = ArmorThresholdBox.Text ?? "20";
        _settings.FoodThreshold = FoodThresholdBox.Text ?? "20";
        _settings.WaterThreshold = WaterThresholdBox.Text ?? "20";
        _settings.HealthAutoPressEnabled = HealthAutoPressCheckBox.IsChecked == true;
        _settings.HealthAutoPressKey = HealthAutoPressKeyBox.Text ?? "D4";
        _settings.HealthAutoPressCooldown = HealthAutoPressCooldownBox.Text ?? "9000";
        _settings.ArmorAutoPressEnabled = ArmorAutoPressCheckBox.IsChecked == true;
        _settings.ArmorAutoPressKey = ArmorAutoPressKeyBox.Text ?? "D5";
        _settings.ArmorAutoPressCooldown = ArmorAutoPressCooldownBox.Text ?? "9000";
        _settings.FoodAutoPressEnabled = FoodAutoPressCheckBox.IsChecked == true;
        _settings.FoodAutoPressKey = FoodAutoPressKeyBox.Text ?? "D2";
        _settings.FoodAutoPressCooldown = FoodAutoPressCooldownBox.Text ?? "9000";
        _settings.WaterAutoPressEnabled = WaterAutoPressCheckBox.IsChecked == true;
        _settings.WaterAutoPressKey = WaterAutoPressKeyBox.Text ?? "D3";
        _settings.WaterAutoPressCooldown = WaterAutoPressCooldownBox.Text ?? "9000";
        _settings.ShowOverlay = ShowHudOverlayCheckBox.IsChecked == true;
        _settings.OverlayFontSize = string.IsNullOrWhiteSpace(OverlayFontSizeBox.Text) ? "11" : OverlayFontSizeBox.Text.Trim();
        _settings.ScanIntervalMs = ParseScanInterval(ScanIntervalBox.Text);
        _settings.AlertPulsePreset = GetSelectedPulsePreset();
        _settings.AlertVolume = GetAlertVolume();
        _settings.AlertRepeatCount = GetSelectedAlertRepeatCount();
        _settings.AlertAudioDeviceId = GetSelectedAudioOutputDeviceId();

        if (LQAUTO.FiveMServices.FiveMTargetService.IsFiveMAvailable())
            NormalizeRegionsToFiveM();

        _settings.Save();
    }

    private void NormalizeRegionsToFiveM()
    {
        _settings.HealthRegion = NormalizeRegion(_settings.HealthRegion);
        _settings.ArmorRegion = NormalizeRegion(_settings.ArmorRegion);
        _settings.FoodRegion = NormalizeRegion(_settings.FoodRegion);
        _settings.WaterRegion = NormalizeRegion(_settings.WaterRegion);
        _settings.OxygenRegion = NormalizeRegion(_settings.OxygenRegion);
        _settings.StressRegion = NormalizeRegion(_settings.StressRegion);
        _settings.BodyHealthRegion = NormalizeRegion(_settings.BodyHealthRegion);
    }

    private static ScreenRegion? NormalizeRegion(ScreenRegion? region)
    {
        return region == null
            ? null
            : LQAUTO.FiveMServices.FiveMTargetService.NormalizeRelativeRegion(region);
    }

    private bool StartMonitoring()
    {
        SaveSettings();

        _monitorCancellation?.Cancel();
        _monitorCancellation?.Dispose();
        _testAlertCancellation?.Cancel();
        _testAlertCancellation?.Dispose();
        _testAlertCancellation = null;
        _monitorCancellation = new CancellationTokenSource();
        _nextDynamicHudScanUtc = DateTime.MinValue;
        _lastDynamicHud = null;

        _isModuleOn = true;
        StatusText.Text = "BẬT | Đang đo % đỏ | Overlay chờ HUD";

        // Không mở overlay ngay lúc bật module. Nếu game chưa mở hoặc HUD chưa xuất hiện,
        // overlay sẽ đè lên màn hình trống. Monitor loop sẽ mở overlay sau khi xác nhận
        // có ít nhất một strip đỏ của HUD.
        CloseOverlayWindow();

        _ = Task.Run(() => MonitorLoopAsync(_monitorCancellation.Token));

        return true;
    }

    public void ShutdownOverlay()
    {
        _testAlertCancellation?.Cancel();
        CloseOverlayWindow();
    }

    private void StopMonitoring()
    {
        _monitorCancellation?.Cancel();
        _monitorCancellation?.Dispose();
        _testAlertCancellation?.Cancel();
        _testAlertCancellation?.Dispose();
        _testAlertCancellation = null;
        _monitorCancellation = null;

        _isModuleOn = false;
        CanhBaoAlertState.Reset();
        CanhBaoAlertAudioPlayer.StopAll();
        ResetAlertStates();
        StatusText.Text = "TẮT | Chờ";
        ResetPercentTexts();
        CloseOverlayWindow();
    }

    private async Task MonitorLoopAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                if (DateTime.UtcNow >= _nextDynamicHudScanUtc)
                {
                    _lastDynamicHud = CanhBaoRedLevelDetector.TryMeasureSlantedHud(
                        _settings.HudFillColor,
                        _settings.HudFillColorTolerance,
                        _settings.ArmorHudFillColor,
                        _settings.ArmorHudFillColorTolerance,
                        ResolveSavedWidth(_settings.HealthRegion),
                        ResolveSavedWidth(_settings.ArmorRegion));
                    // Re-anchor the polygon frequently so minimap/vehicle HUD
                    // movement is followed instead of leaving a stale frame.
                    _nextDynamicHudScanUtc = DateTime.UtcNow.AddMilliseconds(GetScanIntervalMs());
                }

                CanhBaoRedLevelDetector.HudMeasurement? dynamicHud = _lastDynamicHud;
                int? healthPercent = dynamicHud?.HealthPercent;
                int? armorPercent = dynamicHud?.ArmorPercent;
                int? foodPercent = dynamicHud?.FoodPercent;
                int? waterPercent = dynamicHud?.WaterPercent;
                int? oxygenPercent = dynamicHud?.OxygenPercent;
                int? stressPercent = dynamicHud?.StressPercent;
                int? bodyHealthPercent = dynamicHud?.BodyHealthPercent;

                ScreenRegion? healthRegion = dynamicHud?.HealthRegion;
                ScreenRegion? armorRegion = dynamicHud?.ArmorRegion;
                ScreenRegion? foodRegion = dynamicHud?.FoodRegion;
                ScreenRegion? waterRegion = dynamicHud?.WaterRegion;
                ScreenRegion? oxygenRegion = dynamicHud?.OxygenRegion;
                ScreenRegion? stressRegion = dynamicHud?.StressRegion;
                ScreenRegion? bodyHealthRegion = dynamicHud?.BodyHealthRegion;

                bool hudVisible = HasVisibleHud(healthPercent, armorPercent, foodPercent, waterPercent, oxygenPercent, stressPercent, bodyHealthPercent);

                bool healthAlert = hudVisible && IsInAlert(healthPercent, _settings.HealthEnabled, _settings.HealthThreshold);
                bool armorAlert = hudVisible && IsInAlert(armorPercent, _settings.ArmorEnabled, _settings.ArmorThreshold);

                // Máu thấp là ưu tiên cao nhất. Khi máu đang cảnh báo thì giáp coi như đã hết,
                // nên chỉ giữ một cảnh báo toàn màn hình/âm thanh tại cùng một thời điểm.
                if (healthAlert)
                {
                    armorAlert = false;
                }

                bool foodAlert = hudVisible && IsInAlert(foodPercent, _settings.FoodEnabled, _settings.FoodThreshold);
                bool waterAlert = hudVisible && IsInAlert(waterPercent, _settings.WaterEnabled, _settings.WaterThreshold);
                CanhBaoAlertState.Update(foodAlert, waterAlert, foodPercent, waterPercent);

                HandleAlertTransition(ref _healthAlertActive, healthAlert, "HP.wav", _settings.AlertVolume, _settings.AlertAudioDeviceId, _settings.AlertRepeatCount);
                HandleAlertTransition(ref _armorAlertActive, armorAlert, "ARMOR.wav", _settings.AlertVolume, _settings.AlertAudioDeviceId, _settings.AlertRepeatCount);
                HandleAlertTransition(ref _foodAlertActive, foodAlert, "FOOD.wav", _settings.AlertVolume, _settings.AlertAudioDeviceId, _settings.AlertRepeatCount);
                HandleAlertTransition(ref _waterAlertActive, waterAlert, "WATER.wav", _settings.AlertVolume, _settings.AlertAudioDeviceId, _settings.AlertRepeatCount);

                (bool fishingOwnsFood, bool fishingOwnsWater) = CanhBaoAlertState.GetFishingOverrides();
                TryRunPriorityAutoPress(
                    hudVisible,
                    healthPercent,
                    armorPercent,
                    foodPercent,
                    waterPercent,
                    fishingOwnsFood,
                    fishingOwnsWater);

                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    HealthPercentText.Text = FormatPercentStatus(healthPercent, _settings.HealthEnabled, _settings.HealthThreshold);
                    ArmorPercentText.Text = FormatPercentStatus(armorPercent, _settings.ArmorEnabled, _settings.ArmorThreshold);
                    FoodPercentText.Text = FormatPercentStatus(foodPercent, _settings.FoodEnabled, _settings.FoodThreshold);
                    WaterPercentText.Text = FormatPercentStatus(waterPercent, _settings.WaterEnabled, _settings.WaterThreshold);
                    OxygenPercentText.Text = FormatPassivePercentStatus(oxygenPercent);
                    StressPercentText.Text = FormatPassivePercentStatus(stressPercent);
                    BodyHealthPercentText.Text = FormatPassivePercentStatus(bodyHealthPercent);
                    StatusText.Text = hudVisible
                        ? BuildStatusText(BuildMonitorStatus(healthPercent, armorPercent, foodPercent, waterPercent))
                        : BuildStatusText("Không thấy HUD | Overlay ẩn");

                    // HUD cảnh báo được điều khiển độc lập ngay trong module CẢNH BÁO.
                    // Công tắc của module OVERLAY không được phép bật/tắt HUD này.
                    if (_settings.ShowOverlay && hudVisible)
                    {
                        ShowOverlayWindow();
                        _overlayWindow?.UpdateOverlay(
                            healthRegion,
                            healthPercent ?? 0,
                            healthAlert,
                            armorRegion,
                            armorPercent ?? 0,
                            armorAlert,
                            foodRegion,
                            foodPercent ?? 0,
                            foodAlert,
                            waterRegion,
                            waterPercent ?? 0,
                            waterAlert,
                            oxygenRegion,
                            oxygenPercent ?? 0,
                            stressRegion,
                            stressPercent ?? 0,
                            bodyHealthRegion,
                            bodyHealthPercent ?? 0,
                            _settings.OverlayTextColor,
                            _settings.OverlayFontSize,
                            _settings.AlertPulsePreset,
                            OverlayHubService.HideFromCapture);
                    }
                    else
                    {
                        CloseOverlayWindow();
                    }
                });
            }
            catch (Exception ex)
            {
                CanhBaoAlertState.Reset();
                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    StatusText.Text = BuildStatusText($"Lỗi đo vùng: {ex.Message}");
                });
            }

            try
            {
                // Thức dậy đủ nhanh để tôn trọng chu kỳ quét người dùng chọn,
                // nhưng không chạy vòng UI liên tục gây tốn CPU.
                int loopDelayMs = Math.Clamp(GetScanIntervalMs() / 2, 25, 100);
                await Task.Delay(loopDelayMs, cancellationToken);
            }
            catch (TaskCanceledException)
            {
                break;
            }
        }
    }

    private int GetScanIntervalMs() => Math.Clamp(_settings.ScanIntervalMs, 50, 2000);

    private static int ParseScanInterval(string? value)
    {
        return int.TryParse(value, out int milliseconds)
            ? Math.Clamp(milliseconds, 50, 2000)
            : 120;
    }


    private void OnOverlayHubChanged(bool enabled)
    {
        Dispatcher.UIThread.Post(() =>
        {
            // Chỉ đồng bộ thuộc tính ẩn khỏi phần mềm ghi hình. Trạng thái hiển thị
            // của HUD cảnh báo chỉ lấy từ checkbox bên trong module CẢNH BÁO.
            _overlayWindow?.SetHideFromCapture(OverlayHubService.HideFromCapture);
        });
    }

    private void ShowOverlayWindow(bool forceForTest = false)
    {
        if (!forceForTest && !_settings.ShowOverlay)
        {
            CloseOverlayWindow();
            return;
        }

        if (_overlayWindow != null)
        {
            _overlayWindow.SetHideFromCapture(OverlayHubService.HideFromCapture);
            return;
        }

        _overlayWindow = new CanhBaoOverlayWindow();
        _overlayWindow.Closed += (_, _) => _overlayWindow = null;
        _overlayWindow.SetHideFromCapture(OverlayHubService.HideFromCapture);

        try
        {
            _overlayWindow.Show();
        }
        catch
        {
            _overlayWindow = null;
        }
    }

    private void CloseOverlayWindow()
    {
        if (_overlayWindow == null)
        {
            return;
        }

        try
        {
            _overlayWindow.ClearOverlay();
            _overlayWindow.Close();
        }
        catch
        {
        }

        _overlayWindow = null;
    }

    private static bool HasVisibleHud(params int?[] percents)
    {
        // HUD Luquy RP luôn có ít nhất một thanh đỏ khi HUD đang hiện.
        // Nếu tất cả vùng đo đều 0/null thì coi như game/HUD chưa xuất hiện hoặc đã bị che.
        return percents.Any(percent => percent.HasValue && percent.Value > 0);
    }

    private static bool IsInAlert(int? percent, bool enabled, string thresholdText)
    {
        if (!enabled || percent == null)
        {
            return false;
        }

        // Còn màu đỏ mới cảnh báo. Khi thanh đã hết màu / đo ra 0%
        // thì coi như đã chết hoặc không còn trạng thái cần cảnh báo.
        if (percent.Value <= 0)
        {
            return false;
        }

        int threshold = ParseIntOrDefault(thresholdText, 20);

        return percent.Value <= threshold;
    }

    private static void HandleAlertTransition(ref bool activeFlag, bool isAlertNow, string audioFileName, int volume, string outputDeviceId, int repeatCount)
    {
        if (isAlertNow && !activeFlag)
        {
            activeFlag = true;
            CanhBaoAlertAudioPlayer.Play(audioFileName, volume, outputDeviceId, repeatCount);
            return;
        }

        if (!isAlertNow && activeFlag)
        {
            activeFlag = false;
            CanhBaoAlertAudioPlayer.Stop(audioFileName);
        }
    }

    private void TryRunPriorityAutoPress(
        bool hudVisible,
        int? healthPercent,
        int? armorPercent,
        int? foodPercent,
        int? waterPercent,
        bool fishingOwnsFood,
        bool fishingOwnsWater)
    {
        if (!hudVisible || MinigameActivityState.IsAnyActive() || DateTime.UtcNow < _nextAutoPressAllowedUtc)
            return;

        string? key = null;
        string cooldownText = "9000";

        // Thứ tự ưu tiên bắt buộc: giáp -> máu -> thức ăn -> nước.
        if (IsInAlert(armorPercent, _settings.ArmorAutoPressEnabled, _settings.ArmorThreshold))
        {
            key = _settings.ArmorAutoPressKey;
            cooldownText = _settings.ArmorAutoPressCooldown;
        }
        else if (IsInAlert(healthPercent, _settings.HealthAutoPressEnabled, _settings.HealthThreshold))
        {
            key = _settings.HealthAutoPressKey;
            cooldownText = _settings.HealthAutoPressCooldown;
        }
        else if (!fishingOwnsFood && IsInAlert(foodPercent, _settings.FoodAutoPressEnabled, _settings.FoodThreshold))
        {
            key = _settings.FoodAutoPressKey;
            cooldownText = _settings.FoodAutoPressCooldown;
        }
        else if (!fishingOwnsWater && IsInAlert(waterPercent, _settings.WaterAutoPressEnabled, _settings.WaterThreshold))
        {
            key = _settings.WaterAutoPressKey;
            cooldownText = _settings.WaterAutoPressCooldown;
        }

        if (string.IsNullOrWhiteSpace(key))
            return;

        int cooldownMs = Math.Max(0, ParseRawIntOrDefault(cooldownText, 9000));
        _nextAutoPressAllowedUtc = DateTime.UtcNow.AddMilliseconds(cooldownMs);
        CanhBaoCooldownVisualState.Start(cooldownMs / 1000.0);
        _ = PressAutoKeySafeAsync(key);
    }

    private static async Task PressAutoKeySafeAsync(string key)
    {
        try
        {
            await KeyboardInputService.PressFinalKeyIgnoringGlobalCooldownAsync(key, CancellationToken.None);
        }
        catch
        {
        }
    }

    private void ResetAlertStates()
    {
        _healthAlertActive = false;
        _armorAlertActive = false;
        _foodAlertActive = false;
        _waterAlertActive = false;
        _nextAutoPressAllowedUtc = DateTime.MinValue;
        CanhBaoCooldownVisualState.Clear();
    }

    private string BuildMonitorStatus(int? healthPercent, int? armorPercent, int? foodPercent, int? waterPercent)
    {
        string warningText = string.Empty;

        bool healthWarning = IsInAlert(healthPercent, _settings.HealthEnabled, _settings.HealthThreshold);
        bool armorWarning = !healthWarning && IsInAlert(armorPercent, _settings.ArmorEnabled, _settings.ArmorThreshold);

        warningText = AppendWarning(warningText, "Máu", healthPercent, healthWarning, "100");
        warningText = AppendWarning(warningText, "Giáp", armorPercent, armorWarning, "100");
        warningText = AppendWarning(warningText, "Đồ ăn", foodPercent, _settings.FoodEnabled, _settings.FoodThreshold);
        warningText = AppendWarning(warningText, "Nước", waterPercent, _settings.WaterEnabled, _settings.WaterThreshold);

        return string.IsNullOrWhiteSpace(warningText)
            ? "Đang đo % đỏ"
            : $"Cảnh báo thấp: {warningText}";
    }

    private static string AppendWarning(string current, string displayName, int? percent, bool enabled, string thresholdText)
    {
        if (!enabled || percent == null)
        {
            return current;
        }

        int threshold = ParseIntOrDefault(thresholdText, 20);

        if (percent.Value <= 0 || percent.Value > threshold)
        {
            return current;
        }

        return string.IsNullOrWhiteSpace(current)
            ? displayName
            : $"{current}, {displayName}";
    }

    private static string FormatPercentStatus(int? percent, bool enabled, string thresholdText)
    {
        if (percent == null)
        {
            return "N/A | Chưa chọn";
        }

        if (!enabled)
        {
            return $"{percent.Value}% | Tắt cảnh báo";
        }

        int threshold = ParseIntOrDefault(thresholdText, 20);

        if (percent.Value <= 0)
        {
            return "0% | Hết màu";
        }

        return percent.Value <= threshold
            ? $"{percent.Value}% | ⚠ thấp"
            : $"{percent.Value}%";
    }

    private static string FormatPassivePercentStatus(int? percent)
    {
        return percent == null ? "N/A | Chưa chọn" : $"{percent.Value}%";
    }

    private static int ParseIntOrDefault(string? text, int defaultValue)
    {
        return int.TryParse(text, out int value)
            ? Math.Clamp(value, 0, 100)
            : defaultValue;
    }

    private static int ParseRawIntOrDefault(string? text, int defaultValue)
    {
        return int.TryParse(text, out int value) ? value : defaultValue;
    }

    private bool HasAnyRegion()
    {
        return _settings.HealthRegion != null ||
               _settings.ArmorRegion != null ||
               _settings.FoodRegion != null ||
               _settings.WaterRegion != null ||
               _settings.OxygenRegion != null ||
               _settings.StressRegion != null ||
               _settings.BodyHealthRegion != null;
    }

    private void ResetPercentTexts()
    {
        HealthPercentText.Text = "--%";
        ArmorPercentText.Text = "--%";
        FoodPercentText.Text = "--%";
        WaterPercentText.Text = "--%";
        OxygenPercentText.Text = "--%";
        StressPercentText.Text = "--%";
        BodyHealthPercentText.Text = "--%";
    }

    private void SetRegion(string regionType, ScreenRegion region)
    {
        region = LQAUTO.FiveMServices.FiveMTargetService.NormalizeRelativeRegion(region);

        switch (regionType)
        {
            case "Health":
                _settings.HealthRegion = region;
                break;
            case "Armor":
                _settings.ArmorRegion = region;
                break;
            case "Food":
                _settings.FoodRegion = region;
                break;
            case "Water":
                _settings.WaterRegion = region;
                break;
            case "Oxygen":
                _settings.OxygenRegion = region;
                break;
            case "Stress":
                _settings.StressRegion = region;
                break;
            case "BodyHealth":
                _settings.BodyHealthRegion = region;
                break;
        }
    }

    private ScreenRegion? GetRegion(string regionType)
    {
        return regionType switch
        {
            "Health" => _settings.HealthRegion,
            "Armor" => _settings.ArmorRegion,
            "Food" => _settings.FoodRegion,
            "Water" => _settings.WaterRegion,
            "Oxygen" => _settings.OxygenRegion,
            "Stress" => _settings.StressRegion,
            "BodyHealth" => _settings.BodyHealthRegion,
            _ => null
        };
    }

    private static string GetRegionType(object? sender)
    {
        if (sender is Button button && button.Tag is string tag)
        {
            return tag;
        }

        return string.Empty;
    }

    private static string GetDisplayName(string regionType)
    {
        return regionType switch
        {
            "Health" => "Máu",
            "Armor" => "Giáp",
            "Food" => "Đồ ăn",
            "Water" => "Nước",
            "Oxygen" => "Oxy",
            "Stress" => "Stress",
            "BodyHealth" => "Sức khoẻ",
            _ => "không xác định"
        };
    }

    private string BuildStatusText(string text)
    {
        return _isModuleOn
            ? $"BẬT | {text}"
            : $"TẮT | {text}";
    }

    private static string FormatRegion(ScreenRegion? region)
    {
        return region == null
            ? "Chưa chọn"
            : $"Vùng: {region}";
    }

    private static Window? GetMainWindow()
    {
        if (Avalonia.Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            return desktop.MainWindow;
        }

        return null;
    }
}

