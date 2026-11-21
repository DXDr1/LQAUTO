using System;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace LQAUTO.Core;

public partial class ColorPickerWindow : Window
{
    private double _hue;
    private double _saturation;
    private double _brightness = 1;
    private bool _isUpdatingUi;
    private bool _isPickingColor;
    private bool _isPickingBrightness;

    public string SelectedColor { get; private set; } = "#FFFFFF";

    public ColorPickerWindow()
    {
        InitializeComponent();
        UiLocalizationService.Apply(this);
        SetFromHex("#FFFFFF");
    }

    public ColorPickerWindow(string initialColor)
    {
        InitializeComponent();
        UiLocalizationService.Apply(this);
        SetFromHex(initialColor);
    }

    private void ColorField_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        _isPickingColor = true;
        PickColorField(e);
    }

    private void ColorField_PointerMoved(object? sender, PointerEventArgs e)
    {
        if (_isPickingColor && e.GetCurrentPoint(ColorField).Properties.IsLeftButtonPressed)
        {
            PickColorField(e);
        }
        else if (_isPickingColor)
        {
            _isPickingColor = false;
        }
    }

    private void BrightnessBar_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        _isPickingBrightness = true;
        PickBrightness(e);
    }

    private void BrightnessBar_PointerMoved(object? sender, PointerEventArgs e)
    {
        if (_isPickingBrightness && e.GetCurrentPoint(BrightnessBar).Properties.IsLeftButtonPressed)
        {
            PickBrightness(e);
        }
        else if (_isPickingBrightness)
        {
            _isPickingBrightness = false;
        }
    }

    private void PickColorField(PointerEventArgs e)
    {
        Avalonia.Point point = e.GetPosition(ColorField);

        double width = Math.Max(1, ColorField.Bounds.Width);
        double height = Math.Max(1, ColorField.Bounds.Height);

        double x = Clamp(point.X, 0, width);
        double y = Clamp(point.Y, 0, height);

        _hue = x / width * 360.0;
        _saturation = 1.0 - (y / height);

        UpdateSelectedColorFromHsv();
    }

    private void PickBrightness(PointerEventArgs e)
    {
        Avalonia.Point point = e.GetPosition(BrightnessBar);

        double height = Math.Max(1, BrightnessBar.Bounds.Height);
        double y = Clamp(point.Y, 0, height);

        _brightness = 1.0 - (y / height);

        UpdateSelectedColorFromHsv();
    }

    private void RgbBox_TextChanged(object? sender, TextChangedEventArgs e)
    {
        if (_isUpdatingUi)
        {
            return;
        }

        if (!TryReadByte(RedBox.Text, out byte r) ||
            !TryReadByte(GreenBox.Text, out byte g) ||
            !TryReadByte(BlueBox.Text, out byte b))
        {
            return;
        }

        SetFromRgb(r, g, b);
    }

    private void HexBox_TextChanged(object? sender, TextChangedEventArgs e)
    {
        if (_isUpdatingUi)
        {
            return;
        }

        string text = HexBox.Text?.Trim() ?? string.Empty;

        if (TryParseHex(text, out byte r, out byte g, out byte b))
        {
            SetFromRgb(r, g, b);
        }
    }

    private void Preset_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button button && button.Tag is string hex)
        {
            SetFromHex(hex);
        }
    }

    private void Ok_Click(object? sender, RoutedEventArgs e)
    {
        Close(SelectedColor);
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e)
    {
        Close(null);
    }

    private void SetFromHex(string? hex)
    {
        if (!TryParseHex(hex ?? string.Empty, out byte r, out byte g, out byte b))
        {
            r = 255;
            g = 255;
            b = 255;
        }

        SetFromRgb(r, g, b);
    }

    private void SetFromRgb(byte r, byte g, byte b)
    {
        RgbToHsv(r, g, b, out _hue, out _saturation, out _brightness);

        SelectedColor = $"#{r:X2}{g:X2}{b:X2}";

        UpdateUi(r, g, b);
    }

    private void UpdateSelectedColorFromHsv()
    {
        HsvToRgb(_hue, _saturation, _brightness, out byte r, out byte g, out byte b);

        SelectedColor = $"#{r:X2}{g:X2}{b:X2}";

        UpdateUi(r, g, b);
    }

    private void UpdateUi(byte r, byte g, byte b)
    {
        _isUpdatingUi = true;

        try
        {
            RedBox.Text = r.ToString();
            GreenBox.Text = g.ToString();
            BlueBox.Text = b.ToString();
            HexBox.Text = SelectedColor;
            PreviewBox.Background = new SolidColorBrush(Color.FromRgb(r, g, b));

            double colorWidth = Math.Max(1, ColorField.Bounds.Width);
            double colorHeight = Math.Max(1, ColorField.Bounds.Height);
            double brightnessHeight = Math.Max(1, BrightnessBar.Bounds.Height);

            double markerX = (_hue / 360.0 * colorWidth) - 7;
            double markerY = ((1.0 - _saturation) * colorHeight) - 7;

            Canvas.SetLeft(ColorMarker, markerX);
            Canvas.SetTop(ColorMarker, markerY);
            Canvas.SetLeft(ColorMarkerInner, markerX + 2);
            Canvas.SetTop(ColorMarkerInner, markerY + 2);

            Canvas.SetLeft(BrightnessMarker, -3);
            Canvas.SetTop(BrightnessMarker, ((1.0 - _brightness) * brightnessHeight) - 2);
        }
        finally
        {
            _isUpdatingUi = false;
        }
    }

    private static bool TryReadByte(string? text, out byte value)
    {
        value = 0;

        if (!int.TryParse(text, out int number))
        {
            return false;
        }

        number = (int)Clamp(number, 0, 255);
        value = (byte)number;

        return true;
    }

    private static bool TryParseHex(string text, out byte r, out byte g, out byte b)
    {
        r = 255;
        g = 255;
        b = 255;

        text = text.Trim();

        if (text.StartsWith("#", StringComparison.Ordinal))
        {
            text = text[1..];
        }

        if (text.Length != 6)
        {
            return false;
        }

        try
        {
            r = Convert.ToByte(text[..2], 16);
            g = Convert.ToByte(text.Substring(2, 2), 16);
            b = Convert.ToByte(text.Substring(4, 2), 16);

            return true;
        }
        catch
        {
            return false;
        }
    }

    private static void RgbToHsv(byte rByte, byte gByte, byte bByte, out double h, out double s, out double v)
    {
        double r = rByte / 255.0;
        double g = gByte / 255.0;
        double b = bByte / 255.0;

        double max = Math.Max(r, Math.Max(g, b));
        double min = Math.Min(r, Math.Min(g, b));
        double delta = max - min;

        v = max;
        s = max <= 0 ? 0 : delta / max;

        if (delta <= 0)
        {
            h = 0;
        }
        else if (Math.Abs(max - r) < 0.0001)
        {
            h = 60 * (((g - b) / delta) % 6);
        }
        else if (Math.Abs(max - g) < 0.0001)
        {
            h = 60 * (((b - r) / delta) + 2);
        }
        else
        {
            h = 60 * (((r - g) / delta) + 4);
        }

        if (h < 0)
        {
            h += 360;
        }
    }

    private static void HsvToRgb(double h, double s, double v, out byte rByte, out byte gByte, out byte bByte)
    {
        h = ((h % 360) + 360) % 360;
        s = Clamp(s, 0, 1);
        v = Clamp(v, 0, 1);

        double c = v * s;
        double x = c * (1 - Math.Abs((h / 60.0 % 2) - 1));
        double m = v - c;

        double r;
        double g;
        double b;

        if (h < 60)
        {
            r = c;
            g = x;
            b = 0;
        }
        else if (h < 120)
        {
            r = x;
            g = c;
            b = 0;
        }
        else if (h < 180)
        {
            r = 0;
            g = c;
            b = x;
        }
        else if (h < 240)
        {
            r = 0;
            g = x;
            b = c;
        }
        else if (h < 300)
        {
            r = x;
            g = 0;
            b = c;
        }
        else
        {
            r = c;
            g = 0;
            b = x;
        }

        rByte = (byte)Math.Round((r + m) * 255);
        gByte = (byte)Math.Round((g + m) * 255);
        bByte = (byte)Math.Round((b + m) * 255);
    }

    private static double Clamp(double value, double min, double max)
    {
        if (value < min)
        {
            return min;
        }

        if (value > max)
        {
            return max;
        }

        return value;
    }
}
