using System;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using LQAUTO.Core;
using LQAUTO.Modules.RuaDa;

namespace LQAUTO;

public partial class AppControlSettingsWindow : Window
{
    private readonly AppControlSettings _settings;
    private bool _recordingHotkey;

    public bool SettingsChanged { get; private set; }

    public AppControlSettingsWindow(AppControlSettings settings)
    {
        InitializeComponent();
        _settings = settings;

        AutoHideCheckBox.IsChecked = _settings.AutoHideWhenFiveMOpens;
        HotkeyText.Text = _settings.OverlayHotkeyDisplay;
        OpacitySlider.Value = Math.Round(_settings.OverlayBackgroundOpacity * 100.0);
        OpacityValueText.Text = $"{OpacitySlider.Value:0}%";
        AppVolumeSlider.Value = Math.Round(_settings.AppVolume * 100.0);
        AppVolumeValueText.Text = $"{AppVolumeSlider.Value:0}%";
        OpacitySlider.PropertyChanged += (_, e) =>
        {
            if (e.Property.Name == nameof(Slider.Value))
                OpacityValueText.Text = $"{OpacitySlider.Value:0}%";
        };
        AppVolumeSlider.PropertyChanged += (_, e) =>
        {
            if (e.Property.Name == nameof(Slider.Value))
                AppVolumeValueText.Text = $"{AppVolumeSlider.Value:0}%";
        };
    }

    private void TitleBar_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            BeginMoveDrag(e);
    }

    private void RecordHotkeyButton_Click(object? sender, RoutedEventArgs e)
    {
        _recordingHotkey = true;
        HotkeyText.Text = "NHẤN PHÍM...";
        RecordHotkeyButton.Content = "ĐANG GHI";
        Focus();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        if (!_recordingHotkey)
            return;

        Key key = e.Key;
        if (key is Key.LeftShift or Key.RightShift or Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin)
            return;

        var parsed = RuaDaHotkeyService.FromAvaloniaKey(key, e.KeyModifiers);
        if (parsed.VirtualKey <= 0)
        {
            HotkeyText.Text = "PHÍM KHÔNG HỖ TRỢ";
            HotkeyText.Foreground = GetBrush("AppDangerBrush");
            RecordHotkeyButton.Content = "RECORD";
            _recordingHotkey = false;
            e.Handled = true;
            return;
        }

        _settings.OverlayHotkeyDisplay = parsed.Display;
        _settings.OverlayHotkeyVirtualKey = parsed.VirtualKey;
        _settings.OverlayHotkeyModifiers = parsed.Modifiers;

        HotkeyText.Foreground = GetBrush("AppTextBrush");
        HotkeyText.Text = parsed.Display;
        RecordHotkeyButton.Content = "RECORD";
        _recordingHotkey = false;
        e.Handled = true;
    }

    private void SaveButton_Click(object? sender, RoutedEventArgs e)
    {
        _settings.AutoHideWhenFiveMOpens = AutoHideCheckBox.IsChecked == true;
        _settings.OverlayBackgroundOpacity = OpacitySlider.Value / 100.0;
        _settings.AppVolume = AppVolumeSlider.Value / 100.0;
        _settings.Save();
        SettingsChanged = true;
        Close();
    }

    private void CancelButton_Click(object? sender, RoutedEventArgs e)
    {
        Close();
    }

    private void CloseButton_Click(object? sender, RoutedEventArgs e)
    {
        Close();
    }

    private static IBrush GetBrush(string key)
    {
        if (Avalonia.Application.Current?.Resources.TryGetResource(key, null, out object? value) == true && value is IBrush brush)
            return brush;

        return Brushes.White;
    }
}
