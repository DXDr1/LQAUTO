using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using LQAUTO.Core;

namespace LQAUTO.Modules.TamAo;

public partial class TamAoView : UserControl
{
    private readonly List<(string Style, Border Border, CrosshairDrawControl Preview)> _stylePreviewItems = new();
    private readonly CrosshairDrawControl _largePreview = new();

    private TamAoSettings _settings;
    private NativeDirectXCrosshairOverlayWindow? _overlayWindow;
    private bool _isModuleOn;
    private bool _isLoadingUi;
    private string _selectedStyle = "TamAoPreset01";

    private static readonly (string Style, string Name)[] AvailableStyles = BuildAvailableStyles();

    public TamAoView()
    {
        InitializeComponent();

        _settings = TamAoSettings.Load();

        BuildStylePreviewGrid();
        BuildLargePreview();
        LoadSettingsToUi();
        BindLiveUpdateEvents();
        UpdateStatus();
    }

    public void SetModuleStatus(bool isOn)
    {
        _isModuleOn = isOn;

        if (_isModuleOn)
        {
            SaveUiToSettings();
            _settings.Save();
            ShowOverlay();
        }
        else
        {
            CloseOverlay();
        }

        UpdateStatus();
    }

    private void BuildStylePreviewGrid()
    {
        StylePreviewPanel.Children.Clear();
        _stylePreviewItems.Clear();

        foreach ((string style, string name) in AvailableStyles)
        {
            CrosshairDrawControl preview = new()
            {
                Width = 74,
                Height = 58,
                IsHitTestVisible = false
            };

            Border innerBorder = new()
            {
                Width = 86,
                Height = 70,
                Margin = new Thickness(0),
                CornerRadius = new CornerRadius(9),
                Background = new SolidColorBrush(Color.FromRgb(18, 18, 18)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(58, 58, 58)),
                BorderThickness = new Thickness(1),
                Child = preview,
                ClipToBounds = true
            };

            Button button = new()
            {
                Tag = style,
                Content = innerBorder,
                Width = 94,
                Height = 78,
                Padding = new Thickness(3),
                Margin = new Thickness(0, 0, 8, 8),
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0)
            };

            ToolTip.SetTip(button, name);
            button.Click += StylePreview_Click;

            StylePreviewPanel.Children.Add(button);
            _stylePreviewItems.Add((style, innerBorder, preview));
        }
    }

    private void BuildLargePreview()
    {
        _largePreview.Width = 220;
        _largePreview.Height = 140;
        LargePreviewCanvas.Children.Add(_largePreview);
        Canvas.SetLeft(_largePreview, 0);
        Canvas.SetTop(_largePreview, 0);
    }

    private void StylePreview_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button button || string.IsNullOrWhiteSpace(button.Tag?.ToString()))
        {
            return;
        }

        _selectedStyle = button.Tag!.ToString()!;
        UpdateSelectedPreviewBorder();
        ApplyUiToOverlayIfRunning();
    }

    private void BindLiveUpdateEvents()
    {
        ColorTextBox.PropertyChanged += (_, e) =>
        {
            if (e.Property.Name == nameof(TextBox.Text))
            {
                UpdateColorPreview();
                UpdatePreviewControls();
                ApplyUiToOverlayIfRunning();
            }
        };

        SizeSlider.PropertyChanged += SliderChanged;
        ThicknessSlider.PropertyChanged += SliderChanged;
        GapSlider.PropertyChanged += SliderChanged;
        DotSizeSlider.PropertyChanged += SliderChanged;
        OpacitySlider.PropertyChanged += SliderChanged;
        OffsetXSlider.PropertyChanged += SliderChanged;
        OffsetYSlider.PropertyChanged += SliderChanged;

        ShowDotCheckBox.PropertyChanged += CheckBoxChanged;
        ShowGlowCheckBox.PropertyChanged += CheckBoxChanged;
        HideFromCaptureCheckBox.PropertyChanged += CheckBoxChanged;
    }

    private void SliderChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property.Name == nameof(Slider.Value))
        {
            UpdateValueTexts();
            UpdatePreviewControls();
            ApplyUiToOverlayIfRunning();
        }
    }

    private void CheckBoxChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property.Name == nameof(CheckBox.IsChecked))
        {
            UpdatePreviewControls();
            ApplyUiToOverlayIfRunning();
        }
    }

    private void LoadSettingsToUi()
    {
        _isLoadingUi = true;

        try
        {
            _selectedStyle = NormalizeStyle(_settings.Style);
            ColorTextBox.Text = _settings.Color;
            SizeSlider.Value = Clamp(_settings.Size, 10, 60);
            ThicknessSlider.Value = Clamp(_settings.Thickness, 1, 5);
            GapSlider.Value = Clamp(_settings.Gap, 0, 36);
            DotSizeSlider.Value = Clamp(_settings.DotSize, 1, 10);
            OpacitySlider.Value = _settings.Opacity;
            OffsetXSlider.Value = _settings.OffsetX;
            OffsetYSlider.Value = _settings.OffsetY;
            ShowDotCheckBox.IsChecked = _settings.ShowDot;
            ShowGlowCheckBox.IsChecked = _settings.ShowGlow;
            HideFromCaptureCheckBox.IsChecked = _settings.HideFromCapture;
        }
        finally
        {
            _isLoadingUi = false;
        }

        UpdateValueTexts();
        UpdateColorPreview();
        UpdateSelectedPreviewBorder();
        UpdatePreviewControls();
    }

    private static string NormalizeStyle(string? style)
    {
        foreach ((string availableStyle, _) in AvailableStyles)
        {
            if (string.Equals(availableStyle, style, StringComparison.OrdinalIgnoreCase))
            {
                return availableStyle;
            }
        }

        return "TamAoPreset01";
    }

    private static (string Style, string Name)[] BuildAvailableStyles()
    {
        return
        [
            ("TamAoPreset01", "Plus"),
            ("TamAoPreset02", "Open Plus"),
            ("TamAoPreset03", "Dot"),
            ("TamAoPreset04", "Quarter Ring"),
            ("TamAoPreset05", "Side Ring"),
            ("TamAoPreset06", "Split Plus"),
            ("TamAoPreset07", "X Mark"),
            ("TamAoPreset08", "Open X"),
            ("TamAoPreset09", "Y Mark"),
            ("TamAoPreset10", "Fork"),
            ("TamAoPreset11", "Circle"),
            ("TamAoPreset12", "Chevron In"),
            ("TamAoPreset13", "Chevron Out"),
            ("TamAoPreset14", "Short Bars"),
            ("TamAoPreset15", "Bottom Chevron"),
            ("TamAoPreset16", "Square Brackets"),
            ("TamAoPreset17", "Tall Stack"),
            ("TamAoPreset18", "Compact Brackets")
        ];
    }

    private string GetSelectedStyle()
    {
        return NormalizeStyle(_selectedStyle);
    }

    private void SaveUiToSettings()
    {
        _settings.Style = GetSelectedStyle();
        _settings.Color = string.IsNullOrWhiteSpace(ColorTextBox.Text) ? "#FFFFFF" : ColorTextBox.Text.Trim();
        _settings.Size = Math.Round(Clamp(SizeSlider.Value, 10, 60));
        _settings.Thickness = Math.Round(Clamp(ThicknessSlider.Value, 1, 5));
        _settings.Gap = Math.Round(Clamp(GapSlider.Value, 0, 36));
        _settings.DotSize = Math.Round(Clamp(DotSizeSlider.Value, 1, 10));
        _settings.Opacity = Math.Round(OpacitySlider.Value);
        _settings.OffsetX = Math.Round(OffsetXSlider.Value);
        _settings.OffsetY = Math.Round(OffsetYSlider.Value);
        _settings.ShowDot = ShowDotCheckBox.IsChecked == true;
        _settings.ShowGlow = ShowGlowCheckBox.IsChecked == true;
        _settings.HideFromCapture = HideFromCaptureCheckBox.IsChecked == true;
    }

    private TamAoSettings CreatePreviewSettings(string style, bool largePreview)
    {
        string color = string.IsNullOrWhiteSpace(ColorTextBox.Text) ? "#FFFFFF" : ColorTextBox.Text.Trim();
        double scale = largePreview ? 1.0 : 0.72;

        return new TamAoSettings
        {
            Style = style,
            Color = color,
            Size = Clamp(Math.Round(SizeSlider.Value * scale), 10, 60),
            Thickness = Clamp(Math.Round(ThicknessSlider.Value * (largePreview ? 1.0 : 0.85)), 1, 5),
            Gap = Clamp(Math.Round(GapSlider.Value * scale), 0, 36),
            DotSize = Clamp(Math.Round(DotSizeSlider.Value * (largePreview ? 1.0 : 0.9)), 1, 10),
            Opacity = Math.Max(35, Math.Round(OpacitySlider.Value)),
            OffsetX = 0,
            OffsetY = 0,
            ShowDot = ShowDotCheckBox.IsChecked == true,
            ShowGlow = ShowGlowCheckBox.IsChecked == true,
            HideFromCapture = false
        };
    }

    private void UpdatePreviewControls()
    {
        if (_isLoadingUi) return;

        foreach ((string style, _, CrosshairDrawControl preview) in _stylePreviewItems)
        {
            preview.UpdateSettings(CreatePreviewSettings(style, false));
        }

        _largePreview.UpdateSettings(CreatePreviewSettings(GetSelectedStyle(), true));
    }

    private void UpdateSelectedPreviewBorder()
    {
        string selected = GetSelectedStyle();

        foreach ((string style, Border border, _) in _stylePreviewItems)
        {
            bool isSelected = string.Equals(style, selected, StringComparison.OrdinalIgnoreCase);
            border.BorderBrush = new SolidColorBrush(isSelected ? Color.FromRgb(255, 255, 255) : Color.FromRgb(58, 58, 58));
            border.BorderThickness = new Thickness(isSelected ? 2 : 1);
            border.Background = new SolidColorBrush(isSelected ? Color.FromRgb(34, 34, 34) : Color.FromRgb(18, 18, 18));
        }

        _largePreview.UpdateSettings(CreatePreviewSettings(selected, true));
    }

    private void ApplyUiToOverlayIfRunning()
    {
        if (_isLoadingUi)
        {
            return;
        }

        UpdateValueTexts();
        UpdateSelectedPreviewBorder();
        UpdatePreviewControls();

        SaveUiToSettings();
        _settings.Save();

        if (!_isModuleOn)
        {
            return;
        }

        _overlayWindow?.UpdateSettings(_settings);
        UpdateStatus();
    }

    private void ShowOverlay()
    {
        if (_overlayWindow == null)
        {
            _overlayWindow = new NativeDirectXCrosshairOverlayWindow();
        }

        _overlayWindow.UpdateSettings(_settings);

        if (!_overlayWindow.IsVisible)
        {
            _overlayWindow.Show();
        }
    }

    public void ShutdownOverlay()
    {
        CloseOverlay();
    }

    private void CloseOverlay()
    {
        try
        {
            _overlayWindow?.Close();
            _overlayWindow?.Dispose();
        }
        catch
        {
        }

        _overlayWindow = null;
    }

    private async void ChooseColor_Click(object? sender, RoutedEventArgs e)
    {
        SaveUiToSettings();

        ColorPickerWindow picker = new(_settings.Color);
        Window? owner = TopLevel.GetTopLevel(this) as Window;

        if (owner == null)
        {
            UpdateStatus("Không tìm thấy cửa sổ chính");
            return;
        }

        string? selectedColor = await picker.ShowDialog<string?>(owner);

        if (string.IsNullOrWhiteSpace(selectedColor))
        {
            return;
        }

        ColorTextBox.Text = selectedColor;
        SaveUiToSettings();
        _settings.Save();
        _overlayWindow?.UpdateSettings(_settings);
        UpdateColorPreview();
        UpdatePreviewControls();
        UpdateStatus("Đã đổi màu tâm ảo");
    }

    private void Save_Click(object? sender, RoutedEventArgs e)
    {
        SaveUiToSettings();
        _settings.Save();
        _overlayWindow?.UpdateSettings(_settings);
        UpdateStatus("Đã lưu cấu hình tâm ảo");
    }

    private void Reset_Click(object? sender, RoutedEventArgs e)
    {
        TamAoSettings.Delete();
        _settings = new TamAoSettings();
        LoadSettingsToUi();

        if (_isModuleOn)
        {
            ShowOverlay();
        }

        UpdateStatus("Đã reset cấu hình tâm ảo");
    }

    private void Apply_Click(object? sender, RoutedEventArgs e)
    {
        SaveUiToSettings();
        _overlayWindow?.UpdateSettings(_settings);
        UpdatePreviewControls();
        UpdateStatus("Đã áp dụng cấu hình hiện tại");
    }

    private void ResetOffset_Click(object? sender, RoutedEventArgs e)
    {
        OffsetXSlider.Value = 0;
        OffsetYSlider.Value = 0;
        SaveUiToSettings();
        _settings.Save();
        _overlayWindow?.UpdateSettings(_settings);
        UpdateValueTexts();
        UpdatePreviewControls();
        UpdateStatus("Đã reset lệch tâm về 0");
    }

    private void UpdateValueTexts()
    {
        SizeValueText.Text = $"{Math.Round(SizeSlider.Value)} px";
        ThicknessValueText.Text = $"{Math.Round(ThicknessSlider.Value)} px";
        GapValueText.Text = $"{Math.Round(GapSlider.Value)} px";
        DotSizeValueText.Text = $"{Math.Round(DotSizeSlider.Value)} px";
        OpacityValueText.Text = $"{Math.Round(OpacitySlider.Value)}%";
        OffsetXValueText.Text = $"{Math.Round(OffsetXSlider.Value)} px";
        OffsetYValueText.Text = $"{Math.Round(OffsetYSlider.Value)} px";
    }

    private void UpdateColorPreview()
    {
        try
        {
            Color color = Color.Parse(string.IsNullOrWhiteSpace(ColorTextBox.Text) ? "#FFFFFF" : ColorTextBox.Text.Trim());
            ColorPreviewBox.Background = new SolidColorBrush(color);
        }
        catch
        {
            ColorPreviewBox.Background = new SolidColorBrush(Colors.Transparent);
        }
    }

    private static double Clamp(double value, double min, double max)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
        {
            return min;
        }

        return Math.Max(min, Math.Min(max, value));
    }

    private void UpdateStatus(string? message = null)
    {
        string state = _isModuleOn ? "BẬT" : "TẮT";
        string detail = message ?? (_isModuleOn ? "Overlay tâm ảo đang chạy" : "Chờ");

        Dispatcher.UIThread.Post(() =>
        {
            StatusText.Text = $"{state} | {detail}";
        });
    }
}
