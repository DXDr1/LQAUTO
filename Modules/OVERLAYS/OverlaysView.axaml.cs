using System;
using System.IO;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using LQAUTO.Core;

namespace LQAUTO.Modules.Overlays;

public partial class OverlaysView : UserControl
{
    private OverlaysSettings _settings;
    private bool _isOn;
    private bool _loadingUi;
    private FileSystemWatcher? _fontWatcher;

    public OverlaysView()
    {
        InitializeComponent();

        _settings = OverlaysSettings.Load();
        NormalizeClockSettings();
        BuildClockFormatCombo();
        LoadClockSettingsToUi();
        LoadClockFontsToUi();
        SetupFontWatcher();
        BindClockSettingsEvents();
        ApplyOptionsToHub();

        OverlayHubService.OverlaysEnabledChanged += OnOverlayHubChanged;
        AttachedToVisualTree += (_, _) => SyncVisualStateFromHub();

        UpdateCardStates();
        UpdateStatus();
    }

    private void SyncVisualStateFromHub()
    {
        _isOn = OverlayHubService.OverlaysEnabled;
        NormalizeClockSettings();
        LoadClockSettingsToUi();
        LoadClockFontsToUi();
        ApplyOptionsToHub();
        UpdateCardStates();
        UpdateStatus();
    }

    private void OnOverlayHubChanged(bool enabled)
    {
        if (!enabled || !HasMergedOverlayLayerEnabled())
            CloseOverlay();
        else if (_isOn)
            ShowOverlay();

        UpdateCardStates();
        UpdateStatus();
    }

    public void SetModuleStatus(bool isOn)
    {
        _isOn = isOn;
        OverlayHubService.SetOverlaysEnabled(isOn);

        NormalizeClockSettings();
        _settings.Save();
        ApplyOptionsToHub();

        if (_isOn)
            ShowOverlay();
        else
            CloseOverlay();

        UpdateCardStates();
        UpdateStatus();
    }

    private void NormalizeClockSettings()
    {
        // Clock, alert frame and HUD were removed from the OVERLAY module.
        // Force old persisted configurations off as well.
        _settings.ClockOverlayEnabled = false;
        _settings.CanhBaoAlertOverlayEnabled = false;
        _settings.CanhBaoHudOverlayEnabled = false;
        _settings.RuaDaCountdownOverlayEnabled = false;

        _settings.PositionPreset = "TopCenter";
        _settings.StylePreset = "FixedMissionHud";
        _settings.FontPreset = "Machine";
        _settings.ColorPreset = "White";
        _settings.OpacityPreset = "Solid";
        _settings.MarginPreset = "Tight";
        _settings.RefreshMs = 250;

        _settings.ClockOverlayScale = Math.Clamp(_settings.ClockOverlayScale <= 0 ? 1.0 : _settings.ClockOverlayScale, 0.6, 1.8);
        _settings.ClockTransparency = Math.Clamp(_settings.ClockTransparency, 0.0, 1.0);
        if (!Color.TryParse(_settings.ClockFrameTint, out _))
            _settings.ClockFrameTint = "#C6CFCA";
        if (!Color.TryParse(_settings.ClockTextTint, out _))
            _settings.ClockTextTint = "#C6CFCA";

        _settings.ClockPreset = (_settings.ClockUse24Hour, _settings.ClockShowSeconds) switch
        {
            (true, true) => "HH:mm:ss",
            (true, false) => "HH:mm",
            (false, true) => "hh:mm:ss tt",
            _ => "hh:mm tt"
        };
    }

    private void BuildClockFormatCombo()
    {
        // Items are declared in XAML. Keep this method for compatibility with the old startup flow.
        if (ClockFormatCombo.ItemCount == 0)
        {
            ClockFormatCombo.Items.Add(new ComboBoxItem { Content = "HH:MM", Tag = "NoSeconds" });
            ClockFormatCombo.Items.Add(new ComboBoxItem { Content = "HH:MM:SS", Tag = "Seconds" });
        }

        if (ClockHourModeCombo.ItemCount == 0)
        {
            ClockHourModeCombo.Items.Add(new ComboBoxItem { Content = "24H", Tag = "24" });
            ClockHourModeCombo.Items.Add(new ComboBoxItem { Content = "12H AM/PM", Tag = "12" });
        }
    }

    private void LoadClockSettingsToUi()
    {
        _loadingUi = true;
        try
        {
            SelectComboByTag(ClockFormatCombo, _settings.ClockShowSeconds ? "Seconds" : "NoSeconds");
            SelectComboByTag(ClockHourModeCombo, _settings.ClockUse24Hour ? "24" : "12");

            ClockScaleSlider.Value = _settings.ClockOverlayScale;
            ClockTransparencySlider.Value = _settings.ClockTransparency;
            ClockFrameTintText.Text = _settings.ClockFrameTint;
            ClockTextTintText.Text = _settings.ClockTextTint;
            UpdateClockFrameTintPreview();
            UpdateClockTextTintPreview();

            UpdateClockSliderLabels();
        }
        finally
        {
            _loadingUi = false;
        }
    }

    private void BindClockSettingsEvents()
    {
        // XAML already wires SelectionChanged/ValueChanged handlers.
        // Keeping this method avoids double-binding the same controls.
    }

    private void ApplyClockSettingsFromUi()
    {
        if (_loadingUi) return;

        if (ClockFormatCombo.SelectedItem is ComboBoxItem formatItem)
            _settings.ClockShowSeconds = string.Equals(formatItem.Tag?.ToString(), "Seconds", StringComparison.OrdinalIgnoreCase);

        if (ClockHourModeCombo.SelectedItem is ComboBoxItem hourItem)
            _settings.ClockUse24Hour = !string.Equals(hourItem.Tag?.ToString(), "12", StringComparison.OrdinalIgnoreCase);

        _settings.ClockOverlayScale = Math.Round(ClockScaleSlider.Value / 0.05) * 0.05;
        _settings.ClockTransparency = Math.Round(ClockTransparencySlider.Value / 0.05) * 0.05;

        NormalizeClockSettings();
        UpdateClockSliderLabels();
        _settings.Save();

        if (_isOn && HasMergedOverlayLayerEnabled())
            ShowOverlay();
    }

    private void UpdateClockSliderLabels()
    {
        ClockScaleLabel.Text = $"{Math.Round(_settings.ClockOverlayScale * 100)}%";
        ClockTransparencyLabel.Text = $"{Math.Round(_settings.ClockTransparency * 100)}%";
        ClockPreviewText.Text = DateTime.Now.ToString(_settings.ClockPreset);
        ClockPreviewText.Foreground = Color.TryParse(_settings.ClockTextTint, out Color color)
            ? new SolidColorBrush(color)
            : new SolidColorBrush(Color.FromRgb(198, 207, 202));
    }

    private static string ProjectFontFolder
        => System.IO.Path.Combine(AppContext.BaseDirectory, "Assets", "Fonts", "Clock");

    private void SetupFontWatcher()
    {
        try
        {
            Directory.CreateDirectory(ProjectFontFolder);
            _fontWatcher?.Dispose();

            _fontWatcher = new FileSystemWatcher(ProjectFontFolder)
            {
                IncludeSubdirectories = false,
                EnableRaisingEvents = true,
                Filter = "*.*",
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.CreationTime
            };

            FileSystemEventHandler changed = (_, _) => Dispatcher.UIThread.Post(() =>
            {
                LoadClockFontsToUi();
                if (_isOn && HasMergedOverlayLayerEnabled())
                    ShowOverlay();
            });

            RenamedEventHandler renamed = (_, _) => Dispatcher.UIThread.Post(() =>
            {
                LoadClockFontsToUi();
                if (_isOn && HasMergedOverlayLayerEnabled())
                    ShowOverlay();
            });

            _fontWatcher.Created += changed;
            _fontWatcher.Deleted += changed;
            _fontWatcher.Renamed += renamed;
        }
        catch
        {
            // Manual REFRESH still works.
        }
    }

    private void LoadClockFontsToUi()
    {
        string selected = _settings.ClockFontFile ?? string.Empty;

        ClockFontCombo.SelectionChanged -= ClockFontCombo_SelectionChanged;
        ClockFontCombo.Items.Clear();

        ClockFontCombo.Items.Add(new ComboBoxItem
        {
            Content = "FONT HỆ THỐNG DỰ PHÒNG",
            Tag = string.Empty
        });

        try
        {
            Directory.CreateDirectory(ProjectFontFolder);

            foreach (string file in Directory.EnumerateFiles(ProjectFontFolder)
                         .Where(path => path.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase)
                                     || path.EndsWith(".otf", StringComparison.OrdinalIgnoreCase))
                         .OrderBy(System.IO.Path.GetFileName))
            {
                string name = System.IO.Path.GetFileName(file);
                string family = TryReadFontFamilyNameForUi(file) ?? System.IO.Path.GetFileNameWithoutExtension(file);
                ClockFontCombo.Items.Add(new ComboBoxItem
                {
                    Content = $"{family}  —  {name}",
                    Tag = file
                });
            }
        }
        catch { }

        bool found = false;
        foreach (object? item in ClockFontCombo.Items)
        {
            if (item is ComboBoxItem comboItem && string.Equals(comboItem.Tag?.ToString() ?? string.Empty, selected, StringComparison.OrdinalIgnoreCase))
            {
                ClockFontCombo.SelectedItem = comboItem;
                found = true;
                break;
            }
        }

        if (!found)
        {
            ClockFontCombo.SelectedIndex = 0;
            _settings.ClockFontFile = string.Empty;
        }

        ClockFontCombo.SelectionChanged += ClockFontCombo_SelectionChanged;
    }

    private void ClockFontCombo_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (ClockFontCombo.SelectedItem is ComboBoxItem item)
            _settings.ClockFontFile = item.Tag?.ToString() ?? string.Empty;
        else
            _settings.ClockFontFile = string.Empty;

        NormalizeClockSettings();
        _settings.Save();
        ApplyOptionsToHub();
        OverlayClockDockService.Show(_settings);

        if (_isOn && HasMergedOverlayLayerEnabled())
            ShowOverlay();
    }

    private void RefreshFonts_Click(object? sender, RoutedEventArgs e)
    {
        string current = _settings.ClockFontFile;
        LoadClockFontsToUi();

        if (!string.Equals(current, _settings.ClockFontFile, StringComparison.OrdinalIgnoreCase))
            _settings.Save();

        if (_isOn && HasMergedOverlayLayerEnabled())
            ShowOverlay();
    }

    private static string? TryReadFontFamilyNameForUi(string fontPath)
    {
        try
        {
            byte[] data = File.ReadAllBytes(fontPath);
            if (data.Length < 12)
                return null;

            ushort ReadUInt16BE(int offset) => (ushort)((data[offset] << 8) | data[offset + 1]);
            uint ReadUInt32BE(int offset) => ((uint)data[offset] << 24) | ((uint)data[offset + 1] << 16) | ((uint)data[offset + 2] << 8) | data[offset + 3];

            ushort numTables = ReadUInt16BE(4);
            int nameOffset = -1;
            int nameLength = 0;

            for (int i = 0; i < numTables; i++)
            {
                int off = 12 + i * 16;
                if (off + 16 > data.Length)
                    return null;

                string tag = System.Text.Encoding.ASCII.GetString(data, off, 4);
                if (tag == "name")
                {
                    nameOffset = (int)ReadUInt32BE(off + 8);
                    nameLength = (int)ReadUInt32BE(off + 12);
                    break;
                }
            }

            if (nameOffset < 0 || nameOffset + nameLength > data.Length || nameOffset + 6 > data.Length)
                return null;

            ushort count = ReadUInt16BE(nameOffset + 2);
            ushort stringOffset = ReadUInt16BE(nameOffset + 4);
            string? anyFamily = null;

            for (int i = 0; i < count; i++)
            {
                int rec = nameOffset + 6 + i * 12;
                if (rec + 12 > data.Length)
                    break;

                ushort platformId = ReadUInt16BE(rec);
                ushort languageId = ReadUInt16BE(rec + 4);
                ushort nameId = ReadUInt16BE(rec + 6);
                ushort length = ReadUInt16BE(rec + 8);
                ushort offset = ReadUInt16BE(rec + 10);

                if (nameId != 1)
                    continue;

                int strPos = nameOffset + stringOffset + offset;
                if (strPos < 0 || strPos + length > data.Length)
                    continue;

                string value = (platformId == 0 || platformId == 3
                    ? System.Text.Encoding.BigEndianUnicode.GetString(data, strPos, length)
                    : System.Text.Encoding.UTF8.GetString(data, strPos, length)).Trim();

                if (string.IsNullOrWhiteSpace(value))
                    continue;

                anyFamily ??= value;
                if (languageId == 0x0409 || languageId == 0x0000)
                    return value;
            }

            return anyFamily;
        }
        catch
        {
            return null;
        }
    }

    private void ShowOverlay()
    {
        if (!OverlayHubService.OverlaysEnabled || !HasMergedOverlayLayerEnabled())
        {
            CloseOverlay();
            return;
        }

        NormalizeClockSettings();

        OverlayClockDockService.Show(_settings);
    }

    public void ShutdownOverlay()
    {
        OverlayHubService.SetOverlaysEnabled(false);
        OverlayClockDockService.EnsureVisible();
    }

    private void CloseOverlay()
    {
        OverlayClockDockService.EnsureVisible();
    }

    private static bool HasMergedOverlayLayerEnabled()
        => false;

    private void ApplyOptionsToHub()
    {
        OverlayHubService.SetOverlayOptions(
            false,
            false,
            false,
            _settings.MayTinhHighlightOverlayEnabled,
            false,
            _settings.HideFromCapture);
    }

    private void ToggleAndApply(Action toggle)
    {
        toggle();

        NormalizeClockSettings();
        _settings.Save();
        ApplyOptionsToHub();

        if (_isOn)
        {
            if (HasMergedOverlayLayerEnabled())
                ShowOverlay();
            else
                CloseOverlay();
        }

        UpdateCardStates();
        UpdateStatus();
    }

    private void PowerButton_Click(object? sender, RoutedEventArgs e)
        => SetModuleStatus(!_isOn);

    private void ClockCard_Click(object? sender, RoutedEventArgs e)
    {
        bool next = !_settings.ClockOverlayEnabled;
        UiButtonClickSoundPlayer.PlayButtonToggle(next);
        e.Handled = true;
        ToggleAndApply(() => _settings.ClockOverlayEnabled = next);
    }

    private void CanhBaoCard_Click(object? sender, RoutedEventArgs e)
    {
        bool next = !_settings.CanhBaoAlertOverlayEnabled;
        UiButtonClickSoundPlayer.PlayButtonToggle(next);
        e.Handled = true;
        ToggleAndApply(() => _settings.CanhBaoAlertOverlayEnabled = next);
    }

    private void HudCard_Click(object? sender, RoutedEventArgs e)
    {
        bool next = !_settings.CanhBaoHudOverlayEnabled;
        UiButtonClickSoundPlayer.PlayButtonToggle(next);
        e.Handled = true;
        ToggleAndApply(() => _settings.CanhBaoHudOverlayEnabled = next);
    }

    private void MayTinhCard_Click(object? sender, RoutedEventArgs e)
    {
        bool next = !_settings.MayTinhHighlightOverlayEnabled;
        UiButtonClickSoundPlayer.PlayButtonToggle(next);
        e.Handled = true;
        ToggleAndApply(() => _settings.MayTinhHighlightOverlayEnabled = next);
    }

    private void RuaDaCard_Click(object? sender, RoutedEventArgs e)
    {
        bool next = !_settings.RuaDaCountdownOverlayEnabled;
        UiButtonClickSoundPlayer.PlayButtonToggle(next);
        e.Handled = true;
        ToggleAndApply(() => _settings.RuaDaCountdownOverlayEnabled = next);
    }

    private void HideCaptureCard_Click(object? sender, RoutedEventArgs e)
    {
        bool next = !_settings.HideFromCapture;
        UiButtonClickSoundPlayer.PlayButtonToggle(next);
        e.Handled = true;
        ToggleAndApply(() => _settings.HideFromCapture = next);
    }

    private void ModuleIndicatorCard_Click(object? sender, RoutedEventArgs e)
    {
        bool next = !_settings.ModuleIndicatorEnabled;
        UiButtonClickSoundPlayer.PlayButtonToggle(next);
        e.Handled = true;
        ToggleAndApply(() => _settings.ModuleIndicatorEnabled = next);
        OverlayClockDockService.Show(_settings);
    }

    private void UpdateCardStates()
    {
        SetCaptureBarState(HideCaptureCard, HideCaptureTag, HideCaptureLamp, HideCaptureStateText, _settings.HideFromCapture, _settings.HideFromCapture);
        SetPowerButtonState(ClockCard, ClockTag, ClockLamp, ClockStateText, _settings.ClockOverlayEnabled, _isOn && _settings.ClockOverlayEnabled);
        SetPowerButtonState(CanhBaoCard, CanhBaoTag, CanhBaoLamp, CanhBaoStateText, _settings.CanhBaoAlertOverlayEnabled, _isOn && _settings.CanhBaoAlertOverlayEnabled);
        SetPowerButtonState(HudCard, HudTag, HudLamp, HudStateText, _settings.CanhBaoHudOverlayEnabled, _isOn && _settings.CanhBaoHudOverlayEnabled);
        SetPowerButtonState(MayTinhCard, MayTinhTag, MayTinhLamp, MayTinhStateText, _settings.MayTinhHighlightOverlayEnabled, _isOn && _settings.MayTinhHighlightOverlayEnabled);
        SetPowerButtonState(ModuleIndicatorCard, ModuleIndicatorTag, ModuleIndicatorLamp, ModuleIndicatorStateText, _settings.ModuleIndicatorEnabled, _settings.ModuleIndicatorEnabled);
        SetPowerButtonState(RuaDaCard, RuaDaTag, RuaDaLamp, RuaDaStateText, _settings.RuaDaCountdownOverlayEnabled, _isOn && _settings.RuaDaCountdownOverlayEnabled);
        PowerButton.Content = _isOn ? "TẮT" : "BẬT";
    }

    private static void SetPowerButtonState(Border card, Border tag, Rectangle lamp, TextBlock stateText, bool isEnabled, bool isLive)
    {
        var liveColor = Color.FromRgb(184, 206, 96);
        var liveBrush = new SolidColorBrush(liveColor);
        var readyBrush = new SolidColorBrush(Color.FromRgb(152, 164, 134));
        var offBrush = new SolidColorBrush(Color.FromRgb(78, 86, 72));
        var liveFill = new SolidColorBrush(Color.FromArgb(34, 22, 26, 7));
        var readyFill = new SolidColorBrush(Color.FromRgb(9, 13, 9));
        var offFill = new SolidColorBrush(Color.FromRgb(3, 5, 4));
        var borderBrush = isLive ? liveBrush : isEnabled ? readyBrush : offBrush;

        stateText.Text = isLive ? "ĐANG HIỆN" : isEnabled ? "SẴN SÀNG" : "TẮT";
        stateText.Foreground = borderBrush;
        card.Background = isLive ? liveFill : isEnabled ? readyFill : offFill;
        card.BorderBrush = borderBrush;
        card.BorderThickness = new Avalonia.Thickness(1);
        card.Opacity = 1.0;
        tag.BorderBrush = borderBrush;
        tag.Background = isLive
            ? new SolidColorBrush(Color.FromArgb(28, liveColor.R, liveColor.G, liveColor.B))
            : new SolidColorBrush(Color.FromArgb(8, 0, 0, 0));
        lamp.Fill = borderBrush;
        lamp.Opacity = isLive ? 1.0 : isEnabled ? 0.58 : 0.18;
    }

    private static void SetCaptureBarState(Border card, Border tag, Rectangle lamp, TextBlock stateText, bool isEnabled, bool isLive)
    {
        var liveColor = Color.FromRgb(62, 224, 230);
        var liveBrush = new SolidColorBrush(liveColor);
        var readyBrush = new SolidColorBrush(Color.FromRgb(118, 176, 179));
        var offBrush = new SolidColorBrush(Color.FromRgb(60, 80, 82));
        var borderBrush = isLive ? liveBrush : isEnabled ? readyBrush : offBrush;

        stateText.Text = isLive ? "ĐANG BẬT" : isEnabled ? "SẴN SÀNG" : "TẮT";
        stateText.Foreground = borderBrush;
        card.Background = isLive
            ? new SolidColorBrush(Color.FromArgb(34, 4, 20, 23))
            : new SolidColorBrush(Color.FromRgb(3, 9, 10));
        card.BorderBrush = borderBrush;
        card.BorderThickness = new Avalonia.Thickness(1);
        card.Opacity = 1.0;
        tag.BorderBrush = borderBrush;
        tag.Background = isLive
            ? new SolidColorBrush(Color.FromArgb(28, liveColor.R, liveColor.G, liveColor.B))
            : new SolidColorBrush(Color.FromArgb(8, 0, 0, 0));
        lamp.Fill = borderBrush;
        lamp.Opacity = isLive ? 1.0 : isEnabled ? 0.72 : 0.22;
    }

    private void UpdateStatus()
    {
        int activeLayers = 0;
        if (_settings.MayTinhHighlightOverlayEnabled) activeLayers++;
        if (_settings.ModuleIndicatorEnabled) activeLayers++;

        StatusText.Text = _isOn && OverlayHubService.OverlaysEnabled
            ? $"BẬT - {activeLayers}/2 LỚP OVERLAY ĐANG SẴN SÀNG"
            : "TẮT - TOÀN BỘ OVERLAY ĐÃ ẨN";
    }

    private void ClockFormatCombo_SelectionChanged(object? sender, SelectionChangedEventArgs e)
        => ApplyClockSettingsFromUi();

    private void ClockHourModeCombo_SelectionChanged(object? sender, SelectionChangedEventArgs e)
        => ApplyClockSettingsFromUi();

    private void ClockScaleSlider_ValueChanged(object? sender, Avalonia.Controls.Primitives.RangeBaseValueChangedEventArgs e)
        => ApplyClockSettingsFromUi();

    private void ClockTransparencySlider_ValueChanged(object? sender, Avalonia.Controls.Primitives.RangeBaseValueChangedEventArgs e)
        => ApplyClockSettingsFromUi();

    private void ClockFrameTintText_LostFocus(object? sender, RoutedEventArgs e)
    {
        if (_loadingUi || !Color.TryParse(ClockFrameTintText.Text, out _))
        {
            ClockFrameTintText.Text = _settings.ClockFrameTint;
            return;
        }

        _settings.ClockFrameTint = ClockFrameTintText.Text!.Trim();
        ApplyClockSettingsFromUi();
        UpdateClockFrameTintPreview();
    }

    private async void ChooseClockFrameTint_Click(object? sender, RoutedEventArgs e)
    {
        ColorPickerWindow picker = new(_settings.ClockFrameTint);
        Window? owner = TopLevel.GetTopLevel(this) as Window;
        if (owner is null)
            return;

        string? selectedColor = await picker.ShowDialog<string?>(owner);
        if (string.IsNullOrWhiteSpace(selectedColor))
            return;

        ClockFrameTintText.Text = selectedColor;
        _settings.ClockFrameTint = selectedColor;
        ApplyClockSettingsFromUi();
        UpdateClockFrameTintPreview();
    }

    private void UpdateClockFrameTintPreview()
    {
        ClockFrameTintPreviewBox.Background = Color.TryParse(_settings.ClockFrameTint, out Color color)
            ? new SolidColorBrush(color)
            : new SolidColorBrush(Colors.Transparent);
    }

    private void ClockTextTintText_LostFocus(object? sender, RoutedEventArgs e)
    {
        if (_loadingUi || !Color.TryParse(ClockTextTintText.Text, out _))
        {
            ClockTextTintText.Text = _settings.ClockTextTint;
            return;
        }

        _settings.ClockTextTint = ClockTextTintText.Text!.Trim();
        ApplyClockSettingsFromUi();
        UpdateClockTextTintPreview();
    }

    private async void ChooseClockTextTint_Click(object? sender, RoutedEventArgs e)
    {
        ColorPickerWindow picker = new(_settings.ClockTextTint);
        Window? owner = TopLevel.GetTopLevel(this) as Window;
        if (owner is null)
            return;

        string? selectedColor = await picker.ShowDialog<string?>(owner);
        if (string.IsNullOrWhiteSpace(selectedColor))
            return;

        ClockTextTintText.Text = selectedColor;
        _settings.ClockTextTint = selectedColor;
        ApplyClockSettingsFromUi();
        UpdateClockTextTintPreview();
    }

    private void UpdateClockTextTintPreview()
    {
        ClockTextTintPreviewBox.Background = Color.TryParse(_settings.ClockTextTint, out Color color)
            ? new SolidColorBrush(color)
            : new SolidColorBrush(Colors.Transparent);
    }

    private void Save_Click(object? sender, RoutedEventArgs e)
    {
        ApplyClockSettingsFromUi();
        NormalizeClockSettings();
        _settings.Save();
        ApplyOptionsToHub();
        UpdateCardStates();
        UpdateStatus();
    }

    private void Apply_Click(object? sender, RoutedEventArgs e)
    {
        ApplyClockSettingsFromUi();
        NormalizeClockSettings();
        _settings.Save();
        ApplyOptionsToHub();
        if (_isOn)
            ShowOverlay();

        UpdateCardStates();
        UpdateStatus();
    }

    private static void SelectComboByTag(ComboBox comboBox, string tag)
    {
        foreach (object? item in comboBox.Items)
        {
            if (item is ComboBoxItem comboItem && string.Equals(comboItem.Tag?.ToString(), tag, StringComparison.OrdinalIgnoreCase))
            {
                comboBox.SelectedItem = comboItem;
                return;
            }
        }

        if (comboBox.ItemCount > 0)
            comboBox.SelectedIndex = 0;
    }
}
