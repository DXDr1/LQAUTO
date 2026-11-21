using System;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Media;
using LQAUTO.Core;
using LQAUTO.Modules.CauCa;

namespace LQAUTO.Modules.CanhBao;

public partial class CanhBaoOverlayWindow : Window
{
    private readonly Rectangle _healthScreenOuterGlow;
    private readonly Rectangle _healthScreenMidGlow;
    private readonly Rectangle _healthScreenBorder;
    private readonly Rectangle _armorScreenOuterGlow;
    private readonly Rectangle _armorScreenMidGlow;
    private readonly Rectangle _armorScreenBorder;
    private readonly Rectangle[] _healthScreenCircuitSegments;
    private readonly Rectangle[] _armorScreenCircuitSegments;
    private readonly AlertScreenFrame _healthScreenFrame;
    private readonly AlertScreenFrame _armorScreenFrame;

    private readonly OverlayHudItem _healthItem;
    private readonly OverlayHudItem _armorItem;
    private readonly OverlayHudItem _foodItem;
    private readonly OverlayHudItem _waterItem;
    private readonly OverlayHudItem _oxygenItem;
    private readonly OverlayHudItem _stressItem;
    private readonly OverlayHudItem _bodyHealthItem;

    private bool _hideFromCapture;

    public CanhBaoOverlayWindow()
    {
        InitializeComponent();
        ShowActivated = false;

        _healthScreenOuterGlow = CreateScreenBorder(Color.FromArgb(85, 255, 20, 32), 28);
        _healthScreenMidGlow = CreateScreenBorder(Color.FromArgb(140, 255, 35, 45), 14);
        _healthScreenBorder = CreateScreenBorder(Color.FromArgb(245, 255, 45, 55), 4);

        _armorScreenOuterGlow = CreateScreenBorder(Color.FromArgb(85, 20, 135, 255), 28);
        _armorScreenMidGlow = CreateScreenBorder(Color.FromArgb(140, 45, 155, 255), 14);
        _armorScreenBorder = CreateScreenBorder(Color.FromArgb(245, 55, 170, 255), 4);
        _healthScreenCircuitSegments = CreateScreenCircuitSegments();
        _armorScreenCircuitSegments = CreateScreenCircuitSegments();
        _healthScreenFrame = new AlertScreenFrame { AlertColor = Color.FromRgb(255, 45, 55), IsHitTestVisible = false, IsVisible = false };
        _armorScreenFrame = new AlertScreenFrame { AlertColor = Color.FromRgb(55, 170, 255), IsHitTestVisible = false, IsVisible = false };

        AddScreenBorder(_healthScreenFrame);
        AddScreenBorder(_armorScreenFrame);

        AddScreenBorder(_healthScreenOuterGlow);
        AddScreenBorder(_healthScreenMidGlow);
        AddScreenBorder(_healthScreenBorder);
        AddScreenBorder(_armorScreenOuterGlow);
        AddScreenBorder(_armorScreenMidGlow);
        AddScreenBorder(_armorScreenBorder);
        AddScreenCircuitSegments(_healthScreenCircuitSegments);
        AddScreenCircuitSegments(_armorScreenCircuitSegments);

        _healthItem = CreateOverlayItem();
        _armorItem = CreateOverlayItem();
        _foodItem = CreateOverlayItem();
        _waterItem = CreateOverlayItem();
        _oxygenItem = CreateOverlayItem();
        _stressItem = CreateOverlayItem();
        _bodyHealthItem = CreateOverlayItem();

        AddOverlayItem(_healthItem);
        AddOverlayItem(_armorItem);
        AddOverlayItem(_foodItem);
        AddOverlayItem(_waterItem);
        AddOverlayItem(_oxygenItem);
        AddOverlayItem(_stressItem);
        AddOverlayItem(_bodyHealthItem);

        Opened += (_, _) =>
        {
            OverlayWindowHelper.ApplyFiveMClientBounds(this);
            EnableClickThrough();
            ApplyDisplayAffinity();
            UpdateScreenBorderSizes();
        };

        SizeChanged += (_, _) => UpdateScreenBorderSizes();

        Closed += (_, _) =>
        {
            _hideFromCapture = false;
            ApplyDisplayAffinity();
        };
    }

    public void SetHideFromCapture(bool hideFromCapture)
    {
        _hideFromCapture = hideFromCapture;
        ApplyDisplayAffinity();
    }

    public void UpdateOverlay(
        ScreenRegion? healthRegion,
        int healthPercent,
        bool healthAlert,
        ScreenRegion? armorRegion,
        int armorPercent,
        bool armorAlert,
        ScreenRegion? foodRegion,
        int foodPercent,
        bool foodAlert,
        ScreenRegion? waterRegion,
        int waterPercent,
        bool waterAlert,
        ScreenRegion? oxygenRegion,
        int oxygenPercent,
        ScreenRegion? stressRegion,
        int stressPercent,
        ScreenRegion? bodyHealthRegion,
        int bodyHealthPercent,
        string textColor,
        string fontSize,
        string pulsePreset,
        bool hideFromCapture)
    {
        OverlayWindowHelper.ApplyFiveMClientBounds(this);
        SetHideFromCapture(hideFromCapture);

        IBrush normalBrush = ParseBrush(textColor);
        double parsedFontSize = ParseFontSize(fontSize);
        bool blinkOn = DateTime.Now.Millisecond < 500;

        UpdateScreenAlertBorders(healthAlert, armorAlert, blinkOn, pulsePreset);

        UpdateOverlayItem(_healthItem, healthRegion, healthPercent, healthAlert, true, normalBrush, parsedFontSize, blinkOn, pulsePreset, new SolidColorBrush(Color.FromRgb(255, 65, 78)));
        UpdateOverlayItem(_armorItem, armorRegion, armorPercent, armorAlert, true, normalBrush, parsedFontSize, blinkOn, pulsePreset, new SolidColorBrush(Color.FromRgb(65, 155, 255)));
        UpdateOverlayItem(_foodItem, foodRegion, foodPercent, foodAlert, false, normalBrush, parsedFontSize, blinkOn, pulsePreset, new SolidColorBrush(Color.FromRgb(255, 190, 50)));
        UpdateOverlayItem(_waterItem, waterRegion, waterPercent, waterAlert, false, normalBrush, parsedFontSize, blinkOn, pulsePreset, new SolidColorBrush(Color.FromRgb(35, 210, 238)));
        UpdateOverlayItem(_oxygenItem, oxygenRegion, oxygenPercent, false, false, normalBrush, parsedFontSize, blinkOn, pulsePreset, new SolidColorBrush(Color.FromRgb(125, 220, 255)));
        UpdateOverlayItem(_stressItem, stressRegion, stressPercent, false, false, normalBrush, parsedFontSize, blinkOn, pulsePreset, new SolidColorBrush(Color.FromRgb(190, 95, 255)));
        UpdateOverlayItem(_bodyHealthItem, bodyHealthRegion, bodyHealthPercent, false, false, normalBrush, parsedFontSize, blinkOn, pulsePreset, new SolidColorBrush(Color.FromRgb(75, 255, 150)));
    }


    public void UpdateTestScreenAlerts(bool healthAlert, bool armorAlert, bool blinkOn, bool hideFromCapture)
    {
        OverlayWindowHelper.ApplyFiveMClientBounds(this);
        SetHideFromCapture(hideFromCapture);
        UpdateScreenAlertBorders(healthAlert, armorAlert, blinkOn);
    }

    public void ClearScreenAlertBorders()
    {
        HideScreenAlertBorders();
        AlertVisualState.Clear();
    }

    public void ClearOverlay()
    {
        HideScreenAlertBorders();
        AlertVisualState.Clear();
        HideOverlayItem(_healthItem);
        HideOverlayItem(_armorItem);
        HideOverlayItem(_foodItem);
        HideOverlayItem(_waterItem);
        HideOverlayItem(_oxygenItem);
        HideOverlayItem(_stressItem);
        HideOverlayItem(_bodyHealthItem);
    }

    private void AddScreenBorder(Control border)
    {
        OverlayCanvas.Children.Add(border);
    }

    private static Rectangle CreateScreenBorder(Color strokeColor, double strokeThickness)
    {
        return new Rectangle
        {
            Stroke = new SolidColorBrush(strokeColor),
            StrokeThickness = strokeThickness,
            RadiusX = 0,
            RadiusY = 0,
            Fill = Brushes.Transparent,
            IsHitTestVisible = false,
            IsVisible = false
        };
    }

    private void UpdateScreenAlertBorders(bool healthAlert, bool armorAlert, bool blinkOn, string pulsePreset = "TACTICAL")
    {
        UpdateScreenBorderSizes();

        // Máu là ưu tiên cao nhất: nếu máu thấp thì không hiện cảnh báo giáp nữa.
        bool showHealth = healthAlert;
        bool showArmor = !showHealth && armorAlert;

        double pulse = CalculatePulse(pulsePreset);

        // Full-screen alert frame is now merged into the clock overlay.
        // Keep publishing AlertVisualState so the clock draws one unified frame,
        // but never show the old separate full-screen frame controls.
        ApplyAlertScreenFrameState(_healthScreenFrame, false, pulse, 0.0);
        ApplyAlertScreenFrameState(_armorScreenFrame, false, pulse, 0.0);

        // Tắt 3 rectangle cũ để tránh chồng lên vùng đồng hồ. Giữ object lại để không phá flow cũ.
        ApplyScreenBorderState(_healthScreenOuterGlow, false, 0);
        ApplyScreenBorderState(_healthScreenMidGlow, false, 0);
        ApplyScreenBorderState(_healthScreenBorder, false, 0);
        ApplyScreenBorderState(_armorScreenOuterGlow, false, 0);
        ApplyScreenBorderState(_armorScreenMidGlow, false, 0);
        ApplyScreenBorderState(_armorScreenBorder, false, 0);

        // Full-screen alert frame is intentionally simple now; no floating circuit bars that can fight the clock frame.
        UpdateScreenCircuitSegments(_healthScreenCircuitSegments, false, new SolidColorBrush(Color.FromRgb(255, 45, 55)), 0);
        UpdateScreenCircuitSegments(_armorScreenCircuitSegments, false, new SolidColorBrush(Color.FromRgb(55, 170, 255)), 0);

        if (showHealth)
        {
            AlertVisualState.Update(true, Color.FromRgb(255, 45, 55), pulse);
        }
        else if (showArmor)
        {
            AlertVisualState.Update(true, Color.FromRgb(55, 170, 255), pulse);
        }
        else
        {
            AlertVisualState.Clear();
        }
    }

    private static double CalculateSmoothPulse()
    {
        double t = DateTime.UtcNow.TimeOfDay.TotalMilliseconds / 1000.0;
        return 0.5 + 0.5 * Math.Sin(t * Math.PI * 2.0);
    }



    private static double CalculatePulse(string? preset)
    {
        double t = DateTime.UtcNow.TimeOfDay.TotalMilliseconds / 1000.0;
        string mode = string.IsNullOrWhiteSpace(preset) ? "TACTICAL" : preset.Trim().ToUpperInvariant();

        return mode switch
        {
            "SOFT" => 0.5 + 0.5 * Math.Sin(t * Math.PI * 2.0),
            "STROBE" => (t % 0.42) < 0.18 ? 1.0 : 0.05,
            "BREATHING" => Math.Pow(0.5 + 0.5 * Math.Sin(t * Math.PI * 1.25), 1.7),
            "DOUBLE TAP" => CalculateDoubleTapPulse(t),
            _ => (0.5 + 0.5 * Math.Sin(t * Math.PI * 3.1)) * 0.72 + ((t % 0.9) < 0.12 ? 0.28 : 0.0)
        };
    }

    private static double CalculateDoubleTapPulse(double t)
    {
        double cycle = t % 1.15;

        if (cycle < 0.13 || (cycle > 0.24 && cycle < 0.37))
        {
            return 1.0;
        }

        return 0.18 + 0.22 * Math.Sin(t * Math.PI * 2.0);
    }
    private void HideScreenAlertBorders()
    {
        SetScreenBorderVisible(_healthScreenOuterGlow, false);
        SetScreenBorderVisible(_healthScreenMidGlow, false);
        SetScreenBorderVisible(_healthScreenBorder, false);
        SetScreenBorderVisible(_armorScreenOuterGlow, false);
        SetScreenBorderVisible(_armorScreenMidGlow, false);
        SetScreenBorderVisible(_armorScreenBorder, false);
        _healthScreenFrame.IsVisible = false;
        _healthScreenFrame.Opacity = 0;
        _armorScreenFrame.IsVisible = false;
        _armorScreenFrame.Opacity = 0;
        HideScreenCircuitSegments(_healthScreenCircuitSegments);
        HideScreenCircuitSegments(_armorScreenCircuitSegments);
        AlertVisualState.Clear();
    }

    private static void SetScreenBorderVisible(Rectangle border, bool isVisible)
    {
        border.IsVisible = isVisible;
        if (!isVisible)
        {
            border.Opacity = 0;
        }
    }

    private static void ApplyScreenBorderState(Rectangle border, bool isVisible, double opacity)
    {
        border.IsVisible = isVisible;
        border.Opacity = isVisible ? Math.Clamp(opacity, 0.0, 1.0) : 0.0;
    }

    private static void ApplyAlertScreenFrameState(AlertScreenFrame frame, bool isVisible, double pulse, double opacity)
    {
        frame.IsVisible = isVisible;
        frame.Opacity = isVisible ? Math.Clamp(opacity, 0.0, 1.0) : 0.0;
        frame.Pulse = isVisible ? Math.Clamp(pulse, 0.0, 1.0) : 0.0;
        frame.InvalidateVisual();
    }

    private void UpdateScreenBorderSizes()
    {
        double width = Math.Max(1, Bounds.Width);
        double height = Math.Max(1, Bounds.Height);

        UpdateAlertScreenFrameSize(_healthScreenFrame, width, height);
        UpdateAlertScreenFrameSize(_armorScreenFrame, width, height);

        // Rectangle cũ được giữ ẩn; vẫn layout để tránh null/size edge cases.
        UpdateScreenBorderSize(_healthScreenOuterGlow, width, height, 18);
        UpdateScreenBorderSize(_healthScreenMidGlow, width, height, 10);
        UpdateScreenBorderSize(_healthScreenBorder, width, height, 3);

        // Giáp dùng cùng vị trí/kích thước với máu; chỉ khác màu và không bao giờ hiện cùng lúc.
        UpdateScreenBorderSize(_armorScreenOuterGlow, width, height, 18);
        UpdateScreenBorderSize(_armorScreenMidGlow, width, height, 10);
        UpdateScreenBorderSize(_armorScreenBorder, width, height, 3);

        LayoutScreenCircuitSegments(_healthScreenCircuitSegments, width, height);
        LayoutScreenCircuitSegments(_armorScreenCircuitSegments, width, height);
    }

    private static void UpdateAlertScreenFrameSize(AlertScreenFrame frame, double width, double height)
    {
        frame.Width = Math.Max(1, width);
        frame.Height = Math.Max(1, height);
        Canvas.SetLeft(frame, 0);
        Canvas.SetTop(frame, 0);
    }

    private static void UpdateScreenBorderSize(Rectangle border, double width, double height, double inset)
    {
        double safeInset = Math.Max(0, inset);
        border.Width = Math.Max(1, width - safeInset * 2);
        border.Height = Math.Max(1, height - safeInset * 2);

        Canvas.SetLeft(border, safeInset);
        Canvas.SetTop(border, safeInset);
    }


    private void AddScreenCircuitSegments(Rectangle[] segments)
    {
        foreach (Rectangle segment in segments)
        {
            OverlayCanvas.Children.Add(segment);
        }
    }

    private static Rectangle[] CreateScreenCircuitSegments()
    {
        Rectangle[] segments = new Rectangle[44];
        for (int i = 0; i < segments.Length; i++)
        {
            segments[i] = new Rectangle
            {
                StrokeThickness = 0,
                Fill = Brushes.White,
                RadiusX = 0,
                RadiusY = 0,
                IsHitTestVisible = false,
                IsVisible = false
            };
        }

        return segments;
    }

    private static void HideScreenCircuitSegments(Rectangle[] segments)
    {
        foreach (Rectangle segment in segments)
        {
            segment.IsVisible = false;
            segment.Opacity = 0;
        }
    }

    private void LayoutScreenCircuitSegments(Rectangle[] segments, double width, double height)
    {
        if (segments.Length < 44)
        {
            return;
        }

        double margin = 26;
        double x = margin;
        double y = margin;
        double w = Math.Max(1, width - margin * 2);
        double h = Math.Max(1, height - margin * 2);
        double longCorner = Math.Clamp(Math.Min(width, height) * 0.115, 70, 150);
        double midCorner = Math.Clamp(longCorner * 0.48, 38, 72);
        double shortTrace = Math.Clamp(longCorner * 0.24, 22, 40);
        double thick = 3.0;
        double hair = 1.25;
        double pad = 7.0;

        // Brackets vuông ở 4 góc, không radius.
        SetSegmentGeometry(segments[0], x, y, longCorner, thick);
        SetSegmentGeometry(segments[1], x, y, thick, longCorner);
        SetSegmentGeometry(segments[2], x + w - longCorner, y, longCorner, thick);
        SetSegmentGeometry(segments[3], x + w - thick, y, thick, longCorner);
        SetSegmentGeometry(segments[4], x, y + h - thick, longCorner, thick);
        SetSegmentGeometry(segments[5], x, y + h - longCorner, thick, longCorner);
        SetSegmentGeometry(segments[6], x + w - longCorner, y + h - thick, longCorner, thick);
        SetSegmentGeometry(segments[7], x + w - thick, y + h - longCorner, thick, longCorner);

        // Lớp bracket bên trong tạo cảm giác khung kỹ thuật.
        double inset = 13;
        SetSegmentGeometry(segments[8], x + inset, y + inset, midCorner, hair);
        SetSegmentGeometry(segments[9], x + inset, y + inset, hair, midCorner);
        SetSegmentGeometry(segments[10], x + w - inset - midCorner, y + inset, midCorner, hair);
        SetSegmentGeometry(segments[11], x + w - inset, y + inset, hair, midCorner);
        SetSegmentGeometry(segments[12], x + inset, y + h - inset, midCorner, hair);
        SetSegmentGeometry(segments[13], x + inset, y + h - inset - midCorner, hair, midCorner);
        SetSegmentGeometry(segments[14], x + w - inset - midCorner, y + h - inset, midCorner, hair);
        SetSegmentGeometry(segments[15], x + w - inset, y + h - inset - midCorner, hair, midCorner);

        // Trace bo mạch dọc theo mép trên/dưới.
        double topY = y + 18;
        double bottomY = y + h - 20;
        double leftX = x + longCorner + 26;
        double rightX = x + w - longCorner - 26;
        SetSegmentGeometry(segments[16], leftX, topY, shortTrace, hair);
        SetSegmentGeometry(segments[17], leftX + shortTrace, topY, hair, shortTrace * 0.55);
        SetSegmentGeometry(segments[18], leftX + shortTrace, topY + shortTrace * 0.55, shortTrace * 1.35, hair);
        SetSegmentGeometry(segments[19], rightX - shortTrace, topY, shortTrace, hair);
        SetSegmentGeometry(segments[20], rightX - shortTrace, topY, hair, shortTrace * 0.55);
        SetSegmentGeometry(segments[21], rightX - shortTrace * 2.35, topY + shortTrace * 0.55, shortTrace * 1.35, hair);
        SetSegmentGeometry(segments[22], leftX, bottomY, shortTrace, hair);
        SetSegmentGeometry(segments[23], leftX + shortTrace, bottomY - shortTrace * 0.55, hair, shortTrace * 0.55);
        SetSegmentGeometry(segments[24], leftX + shortTrace, bottomY - shortTrace * 0.55, shortTrace * 1.35, hair);
        SetSegmentGeometry(segments[25], rightX - shortTrace, bottomY, shortTrace, hair);
        SetSegmentGeometry(segments[26], rightX - shortTrace, bottomY - shortTrace * 0.55, hair, shortTrace * 0.55);
        SetSegmentGeometry(segments[27], rightX - shortTrace * 2.35, bottomY - shortTrace * 0.55, shortTrace * 1.35, hair);

        // Trace hai cạnh bên + các chip pad nhỏ.
        double sideLen = Math.Clamp(h * 0.11, 52, 110);
        double sideYTop = y + longCorner + 22;
        double sideYBottom = y + h - longCorner - 22 - sideLen;
        SetSegmentGeometry(segments[28], x + 17, sideYTop, hair, sideLen);
        SetSegmentGeometry(segments[29], x + 17, sideYTop + sideLen, shortTrace, hair);
        SetSegmentGeometry(segments[30], x + w - 18, sideYTop, hair, sideLen);
        SetSegmentGeometry(segments[31], x + w - 18 - shortTrace, sideYTop + sideLen, shortTrace, hair);
        SetSegmentGeometry(segments[32], x + 17, sideYBottom, hair, sideLen);
        SetSegmentGeometry(segments[33], x + 17, sideYBottom, shortTrace, hair);
        SetSegmentGeometry(segments[34], x + w - 18, sideYBottom, hair, sideLen);
        SetSegmentGeometry(segments[35], x + w - 18 - shortTrace, sideYBottom, shortTrace, hair);

        SetSegmentGeometry(segments[36], x + longCorner + pad, y + pad, 5, 5);
        SetSegmentGeometry(segments[37], x + w - longCorner - pad - 5, y + pad, 5, 5);
        SetSegmentGeometry(segments[38], x + longCorner + pad, y + h - pad - 5, 5, 5);
        SetSegmentGeometry(segments[39], x + w - longCorner - pad - 5, y + h - pad - 5, 5, 5);
        if (OverlayClockLayoutState.TryGetFresh(out _, out double clockWidth, out double clockHeight))
        {
            // Không vẽ trace giữa mép trên vào vùng dock của đồng hồ.
            segments[40].IsVisible = false;
            segments[40].Opacity = 0;
        }
        else
        {
            SetSegmentGeometry(segments[40], x + w * 0.5 - 28, y + 9, 56, hair);
        }
        SetSegmentGeometry(segments[41], x + w * 0.5 - 28, y + h - 10, 56, hair);
        SetSegmentGeometry(segments[42], x + 8, y + h * 0.5 - 28, hair, 56);
        SetSegmentGeometry(segments[43], x + w - 9, y + h * 0.5 - 28, hair, 56);
    }

    private static void UpdateScreenCircuitSegments(Rectangle[] segments, bool isVisible, IBrush brush, double opacity)
    {
        for (int i = 0; i < segments.Length; i++)
        {
            Rectangle segment = segments[i];
            segment.Fill = brush;
            bool hideForClockDock = i == 40 && OverlayClockLayoutState.TryGetFresh(out _, out _, out _);
            segment.IsVisible = isVisible && !hideForClockDock;
            segment.Opacity = isVisible && !hideForClockDock ? Math.Clamp(opacity * (i < 16 ? 1.0 : 0.72), 0.0, 1.0) : 0.0;
        }
    }

    private static void SetSegmentGeometry(Rectangle segment, double x, double y, double width, double height)
    {
        segment.Width = Math.Max(1, width);
        segment.Height = Math.Max(1, height);
        Canvas.SetLeft(segment, Math.Max(0, x));
        Canvas.SetTop(segment, Math.Max(0, y));
    }

    private void AddOverlayItem(OverlayHudItem item)
    {
        OverlayCanvas.Children.Add(item.OuterGlow);
        OverlayCanvas.Children.Add(item.SoftFill);
        OverlayCanvas.Children.Add(item.BarFill);
        OverlayCanvas.Children.Add(item.TextPill);
        OverlayCanvas.Children.Add(item.Frame);

        foreach (Rectangle segment in item.CornerSegments)
        {
            OverlayCanvas.Children.Add(segment);
        }

        OverlayCanvas.Children.Add(item.TextAccent);
        OverlayCanvas.Children.Add(item.TextNotch);
        OverlayCanvas.Children.Add(item.Text);
    }

    private static OverlayHudItem CreateOverlayItem()
    {
        return new OverlayHudItem(
            new TextBlock
            {
                Text = "--%",
                FontSize = 11,
                FontFamily = new FontFamily("Oxanium, Rajdhani, Bahnschrift, Cascadia Mono, Consolas, Segoe UI"),
                FontWeight = FontWeight.Black,
                Foreground = Brushes.White,
                IsHitTestVisible = false,
                IsVisible = false
            },
            new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(218, 2, 7, 10)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(160, 214, 197, 47)),
                BorderThickness = new Thickness(1.2),
                CornerRadius = new CornerRadius(0),
                Padding = new Thickness(8, 2),
                RenderTransform = new SkewTransform(0, -5.0),
                RenderTransformOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative),
                IsHitTestVisible = false,
                IsVisible = false
            },
            new Polygon
            {
                Stroke = new SolidColorBrush(Color.FromArgb(235, 255, 80, 80)),
                StrokeThickness = 1.4,
                Fill = Brushes.Transparent,
                IsHitTestVisible = false,
                IsVisible = false
            },
            new Polygon
            {
                Stroke = new SolidColorBrush(Color.FromArgb(115, 255, 80, 80)),
                StrokeThickness = 7,
                Fill = Brushes.Transparent,
                IsHitTestVisible = false,
                IsVisible = false
            },
            new Rectangle
            {
                StrokeThickness = 0,
                RadiusX = 0,
                RadiusY = 0,
                Fill = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)),
                IsHitTestVisible = false,
                IsVisible = false
            },
            new Rectangle
            {
                StrokeThickness = 0,
                RadiusX = 0,
                RadiusY = 0,
                Fill = Brushes.White,
                IsHitTestVisible = false,
                IsVisible = false
            },
            CreateCornerSegments(),
            new Rectangle
            {
                StrokeThickness = 0,
                Fill = new SolidColorBrush(Color.FromArgb(220, 214, 197, 47)),
                RenderTransform = new SkewTransform(0, -5.0),
                RenderTransformOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative),
                RadiusX = 0,
                RadiusY = 0,
                IsHitTestVisible = false,
                IsVisible = false
            },
            new Rectangle
            {
                StrokeThickness = 0,
                Fill = new SolidColorBrush(Color.FromArgb(210, 214, 197, 47)),
                RadiusX = 0,
                RadiusY = 0,
                IsHitTestVisible = false,
                IsVisible = false
            });
    }

    private static Rectangle[] CreateCornerSegments()
    {
        Rectangle[] segments = new Rectangle[20];
        for (int i = 0; i < segments.Length; i++)
        {
            segments[i] = new Rectangle
            {
                StrokeThickness = 0,
                Fill = Brushes.White,
                RadiusX = 0,
                RadiusY = 0,
                IsHitTestVisible = false,
                IsVisible = false
            };
        }

        return segments;
    }

    private static void UpdateOverlayItem(
        OverlayHudItem item,
        ScreenRegion? region,
        int percent,
        bool isAlert,
        bool tagOnRight,
        IBrush normalBrush,
        double fontSize,
        bool blinkOn,
        string pulsePreset,
        IBrush alertBrush)
    {
        if (region == null)
        {
            HideOverlayItem(item);
            return;
        }

        ScreenRegion resolvedRegion = ScreenCaptureService.ResolveRegion(region);
        PixelRect overlayArea = OverlayWindowHelper.GetFiveMClientAreaOrPrimary();
        int safePercent = Math.Clamp(percent, 0, 100);
        double pulse = CalculateSmoothPulse();

        // HUD style mới: không vẽ fill bên trong nữa.
        // Chỉ vẽ khung tactical bao quanh vùng HUD detect + tag % dính liền phía dưới.
        // Frame chính dùng màu xám xanh chung để tránh cảm giác debug/rainbow.
        // Chỉ chữ %, separator và cảnh báo mới dùng màu chỉ số.
        double pad = Math.Clamp(Math.Min(resolvedRegion.Width, resolvedRegion.Height) * 0.045, 2.0, 3.0);
        double x = Math.Max(0, resolvedRegion.X - overlayArea.X - pad);
        double y = Math.Max(0, resolvedRegion.Y - overlayArea.Y - pad);
        // Dùng đúng kích thước thật của vùng HUD. Giá trị tối thiểu 28px trước đây
        // làm số của các thanh nhỏ bị đẩy xuống xa dù polygon đã ôm đúng thanh.
        double boxW = Math.Max(1, resolvedRegion.Width + pad * 2);
        double boxH = Math.Max(1, resolvedRegion.Height + pad * 2);
        double tagH = tagOnRight ? boxH : Math.Clamp(boxH * 0.25, 13, 17);
        double tagW = tagOnRight ? Math.Clamp(boxW * 0.18, 34, 52) : boxW;
        double totalH = tagOnRight ? boxH : boxH + tagH;

        double alertWave = isAlert ? pulse : 0.0;
        Color baseAlertColor = GetBrushColor(alertBrush, Color.FromRgb(255, 65, 78), 1.0);
        Color metricColor = isAlert
            ? Brighten(baseAlertColor, blinkOn ? 0.22 : 0.10 + alertWave * 0.08)
            : baseAlertColor;
        Color frameColor = isAlert
            ? metricColor
            : Color.FromRgb(54, 69, 82);
        Color frameSoftColor = isAlert
            ? Brighten(baseAlertColor, blinkOn ? 0.10 : 0.04 + alertWave * 0.05)
            : Color.FromRgb(25, 33, 40);

        // Không che/fill vùng icon HUD nữa.
        item.SoftFill.IsVisible = false;
        item.SoftFill.Opacity = 0;
        item.BarFill.IsVisible = false;
        item.BarFill.Opacity = 0;
        item.OuterGlow.Points = CreateHudPolygonPoints(resolvedRegion, overlayArea, pad * 2.4);
        item.OuterGlow.Stroke = new SolidColorBrush(WithAlpha(Brighten(baseAlertColor, 0.14), (byte)(blinkOn ? 58 : 30 + alertWave * 22)));
        item.OuterGlow.StrokeThickness = isAlert ? Math.Clamp(Math.Min(boxW, totalH) * 0.075, 2.0, 4.6) : 0;
        item.OuterGlow.Fill = Brushes.Transparent;
        item.OuterGlow.IsVisible = isAlert;
        item.OuterGlow.Opacity = isAlert ? 1.0 : 0.0;

        // Percent is text-only: no pill/background behind the number.
        item.TextPill.IsVisible = false;
        item.TextPill.Opacity = 0;

        // Một frame duy nhất bao quanh cả vùng HUD + tag. Mỏng và cùng màu để sạch hơn.
        item.Frame.Points = CreateHudPolygonPoints(resolvedRegion, overlayArea, pad);
        item.Frame.Stroke = new SolidColorBrush(frameColor);
        item.Frame.StrokeThickness = isAlert ? (blinkOn ? 1.75 : 1.30) : 1.15;
        item.Frame.Fill = Brushes.Transparent;
        item.Frame.Opacity = isAlert ? (blinkOn ? 1.0 : 0.36) : 0.92;
        item.Frame.IsVisible = true;

        item.Text.Text = $"{safePercent}%";
        // Máu/giáp là hai thanh chính: số lớn hơn và nằm giữa theo chiều dọc
        // của cạnh phải tứ giác. Năm thanh nhỏ vẫn dùng cỡ chữ gọn bên dưới.
        item.Text.FontSize = tagOnRight
            ? Math.Clamp(Math.Max(fontSize, boxH * 0.72), 12, 20)
            : Math.Clamp(Math.Min(fontSize, tagH - 2), 8, 12);
        item.Text.FontWeight = FontWeight.Black;
        item.Text.Foreground = new SolidColorBrush(metricColor);
        item.Text.Opacity = 1.0;
        item.Text.IsVisible = true;
        double estimatedTextW = Math.Clamp(item.Text.Text.Length * item.Text.FontSize * 0.62, 18, tagW - 4);
        double tagX = tagOnRight ? x + boxW : x;
        // Năm chỉ số nhỏ nằm sát ngay dưới mép thanh, không chừa khoảng nền/tag.
        double tagY = tagOnRight ? y : y + boxH - 1;
        Canvas.SetLeft(item.Text, tagX + Math.Max(2, (tagW - estimatedTextW) / 2.0));
        // Cạnh phải của HUD không cao hết bounding-box: điểm dưới bên phải
        // được nâng lên theo độ xiên. Vì vậy phải lấy trung điểm của chính
        // cạnh phải tứ giác, không lấy tâm hình chữ nhật bao ngoài.
        double hudRatio = resolvedRegion.IsSlantedHud
            ? Math.Clamp(resolvedRegion.HudSlantRatio, 0.12, 0.82)
            : 0.46;
        double rightEdgeSlant = Math.Min(boxH * hudRatio, boxW * 0.10);
        double rightEdgeMiddleY = y + (boxH - rightEdgeSlant) / 2.0;
        double textTop = tagOnRight
            ? rightEdgeMiddleY - item.Text.FontSize * 0.62
            : tagY + Math.Max(0, (tagH - item.Text.FontSize - 2) / 2.0);
        Canvas.SetTop(item.Text, textTop);

        // Separator dính liền, không tách tag thành khối riêng.
        item.TextAccent.IsVisible = false;
        item.TextAccent.Opacity = 0;

        item.TextNotch.IsVisible = false;
        item.TextNotch.Opacity = 0;

        var frameRegion = new ScreenRegion
        {
            X = (int)Math.Round(x),
            Y = (int)Math.Round(y),
            Width = (int)Math.Round(boxW),
            Height = (int)Math.Round(boxH)
        };

        // Khung chính đã nghiêng cùng HUD. Các bracket vuông cũ sẽ phá hình
        // bình hành nên ẩn chúng; text % vẫn để thẳng để dễ đọc.
        UpdateCircuitSegments(
            item.CornerSegments,
            frameRegion,
            false,
            new SolidColorBrush(isAlert ? metricColor : frameSoftColor),
            isAlert ? (blinkOn ? 1.0 : 0.66 + alertWave * 0.24) : 0.62);
    }

    private static Points CreateHudPolygonPoints(ScreenRegion region, PixelRect overlayArea, double padding)
    {
        double left = region.X - overlayArea.X - padding;
        double top = region.Y - overlayArea.Y - padding;
        double width = Math.Max(1, region.Width + padding * 2);
        double height = Math.Max(1, region.Height + padding * 2);
        double ratio = region.IsSlantedHud
            ? Math.Clamp(region.HudSlantRatio, 0.12, 0.82)
            : 0.46;
        double slant = Math.Min(height * ratio, width * 0.10);
        double endCap = Math.Min(height * 0.20, width * 0.035);

        return
        [
            new Point(left + endCap, top + slant),
            new Point(left + width, top),
            new Point(left + width - endCap, top + height - slant),
            new Point(left, top + height)
        ];
    }

    private static Color GetBrushColor(IBrush brush, Color fallback, double brightness)
    {
        Color color = fallback;
        if (brush is SolidColorBrush solid)
        {
            color = solid.Color;
        }

        byte r = (byte)Math.Clamp((int)Math.Round(color.R * brightness), 0, 255);
        byte g = (byte)Math.Clamp((int)Math.Round(color.G * brightness), 0, 255);
        byte b = (byte)Math.Clamp((int)Math.Round(color.B * brightness), 0, 255);
        return Color.FromArgb(color.A, r, g, b);
    }

    private static Color Brighten(Color color, double amount)
    {
        static byte Mix(byte value, double amount) => (byte)Math.Clamp(Math.Round(value + (255 - value) * Math.Clamp(amount, 0.0, 1.0)), 0, 255);
        return Color.FromArgb(color.A, Mix(color.R, amount), Mix(color.G, amount), Mix(color.B, amount));
    }

    private static Color WithAlpha(Color color, byte alpha) => Color.FromArgb(alpha, color.R, color.G, color.B);

    public void UpdateTestAlerts(
        ScreenRegion? healthRegion,
        bool healthAlert,
        ScreenRegion? armorRegion,
        bool armorAlert,
        ScreenRegion? foodRegion,
        bool foodAlert,
        ScreenRegion? waterRegion,
        bool waterAlert,
        ScreenRegion? oxygenRegion,
        ScreenRegion? stressRegion,
        ScreenRegion? bodyHealthRegion,
        string textColor,
        string fontSize,
        string pulsePreset,
        bool blinkOn,
        bool hideFromCapture)
    {
        OverlayWindowHelper.ApplyFiveMClientBounds(this);
        SetHideFromCapture(hideFromCapture);

        IBrush normalBrush = ParseBrush(textColor);
        double parsedFontSize = ParseFontSize(fontSize);

        UpdateScreenAlertBorders(healthAlert, armorAlert, blinkOn, pulsePreset);

        UpdateOverlayItem(_healthItem, ResolveTestRegion(healthRegion, 0), healthAlert ? 9 : 87, healthAlert, true, normalBrush, parsedFontSize, blinkOn, pulsePreset, new SolidColorBrush(Color.FromRgb(255, 65, 78)));
        UpdateOverlayItem(_armorItem, ResolveTestRegion(armorRegion, 1), armorAlert ? 12 : 92, armorAlert, true, normalBrush, parsedFontSize, blinkOn, pulsePreset, new SolidColorBrush(Color.FromRgb(65, 155, 255)));
        UpdateOverlayItem(_foodItem, ResolveTestRegion(foodRegion, 2), foodAlert ? 14 : 78, foodAlert, false, normalBrush, parsedFontSize, blinkOn, pulsePreset, new SolidColorBrush(Color.FromRgb(255, 190, 50)));
        UpdateOverlayItem(_waterItem, ResolveTestRegion(waterRegion, 3), waterAlert ? 11 : 81, waterAlert, false, normalBrush, parsedFontSize, blinkOn, pulsePreset, new SolidColorBrush(Color.FromRgb(35, 210, 238)));
        UpdateOverlayItem(_oxygenItem, ResolveTestRegion(oxygenRegion, 4), 76, false, false, normalBrush, parsedFontSize, blinkOn, pulsePreset, new SolidColorBrush(Color.FromRgb(125, 220, 255)));
        UpdateOverlayItem(_stressItem, ResolveTestRegion(stressRegion, 5), 64, false, false, normalBrush, parsedFontSize, blinkOn, pulsePreset, new SolidColorBrush(Color.FromRgb(190, 95, 255)));
        UpdateOverlayItem(_bodyHealthItem, ResolveTestRegion(bodyHealthRegion, 6), 83, false, false, normalBrush, parsedFontSize, blinkOn, pulsePreset, new SolidColorBrush(Color.FromRgb(75, 255, 150)));
    }

    public void ClearTestAlerts()
    {
        HideScreenAlertBorders();
        HideOverlayItem(_healthItem);
        HideOverlayItem(_armorItem);
        HideOverlayItem(_foodItem);
        HideOverlayItem(_waterItem);
        HideOverlayItem(_oxygenItem);
        HideOverlayItem(_stressItem);
        HideOverlayItem(_bodyHealthItem);
    }

    private ScreenRegion ResolveTestRegion(ScreenRegion? region, int index)
    {
        if (region != null)
        {
            return region;
        }

        int size = 42;
        int gap = 12;
        PixelRect overlayArea = OverlayWindowHelper.GetFiveMClientAreaOrPrimary();
        int totalWidth = size * 7 + gap * 6;
        int startX = overlayArea.X + (int)Math.Max(20, overlayArea.Width / 2.0 - totalWidth / 2.0);
        int y = overlayArea.Y + (int)Math.Max(20, overlayArea.Height - 150);

        return new ScreenRegion
        {
            X = startX + index * (size + gap),
            Y = y,
            Width = size,
            Height = size
        };
    }

    private static void UpdateCircuitSegments(Rectangle[] segments, ScreenRegion region, bool isVisible, IBrush accentBrush, double opacity)
    {
        if (segments.Length < 20)
        {
            return;
        }

        // Trang trí cực gọn: 4 góc + vài tick kỹ thuật nhỏ.
        // Không dùng rail dọc/fill để tránh giống debug overlay.
        double x = region.X;
        double y = region.Y;
        double width = Math.Max(1, region.Width);
        double boxH = Math.Max(1, region.Height);
        double tagH = Math.Clamp(boxH * 0.25, 13, 17);
        double totalH = boxH + tagH;
        double tagY = y + boxH;
        double len = Math.Clamp(Math.Min(width, boxH) * 0.18, 6, 9);
        double shortLen = Math.Clamp(len * 0.55, 3.5, 5.5);
        double thick = 1.0;
        double pad = 2.0;

        // 4 bracket góc của toàn khối.
        SetSegment(segments[0], x + pad, y + pad, len, thick, isVisible, accentBrush, opacity);
        SetSegment(segments[1], x + pad, y + pad, thick, len, isVisible, accentBrush, opacity);
        SetSegment(segments[2], x + width - pad - len, y + pad, len, thick, isVisible, accentBrush, opacity);
        SetSegment(segments[3], x + width - pad - thick, y + pad, thick, len, isVisible, accentBrush, opacity);
        SetSegment(segments[4], x + pad, y + totalH - pad - thick, len, thick, isVisible, accentBrush, opacity);
        SetSegment(segments[5], x + pad, y + totalH - pad - len, thick, len, isVisible, accentBrush, opacity);
        SetSegment(segments[6], x + width - pad - len, y + totalH - pad - thick, len, thick, isVisible, accentBrush, opacity);
        SetSegment(segments[7], x + width - pad - thick, y + totalH - pad - len, thick, len, isVisible, accentBrush, opacity);

        // Đường chia giữa HUD và tag.
        SetSegment(segments[8], x, tagY, width, thick, isVisible, accentBrush, opacity * 0.78);

        // Các tick nhỏ tạo cảm giác tactical nhưng không rối.
        SetSegment(segments[9], x + 4, tagY + tagH * 0.5, shortLen, thick, isVisible, accentBrush, opacity * 0.46);
        SetSegment(segments[10], x + width - 4 - shortLen, tagY + tagH * 0.5, shortLen, thick, isVisible, accentBrush, opacity * 0.46);
        SetSegment(segments[11], x + width * 0.5 - 5, y + totalH - 2, 10, thick, isVisible, accentBrush, opacity * 0.36);

        for (int i = 12; i < segments.Length; i++)
        {
            SetSegment(segments[i], 0, 0, 1, 1, false, accentBrush, 0);
        }
    }

    private static void SetSegment(Rectangle segment, double x, double y, double width, double height, bool isVisible, IBrush brush, double opacity)
    {
        segment.Width = Math.Max(1, width);
        segment.Height = Math.Max(1, height);
        segment.Fill = brush;
        segment.Opacity = isVisible ? Math.Clamp(opacity, 0.0, 1.0) : 0.0;
        segment.IsVisible = isVisible;
        Canvas.SetLeft(segment, Math.Max(0, x));
        Canvas.SetTop(segment, Math.Max(0, y));
    }

    private static void HideOverlayItem(OverlayHudItem item)
    {
        item.Text.IsVisible = false;
        item.TextPill.IsVisible = false;
        item.TextAccent.IsVisible = false;
        item.TextNotch.IsVisible = false;
        item.Frame.IsVisible = false;
        item.OuterGlow.IsVisible = false;
        item.SoftFill.IsVisible = false;
        item.BarFill.IsVisible = false;
        foreach (Rectangle segment in item.CornerSegments)
        {
            segment.IsVisible = false;
            segment.Opacity = 0;
        }
    }

    private static IBrush ParseBrush(string value)
    {
        try
        {
            if (Color.TryParse(value, out Color color))
            {
                return new SolidColorBrush(color);
            }
        }
        catch
        {
        }

        return Brushes.White;
    }

    private static double ParseFontSize(string value)
    {
        if (double.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out double result) &&
            result >= 8 &&
            result <= 32)
        {
            return result;
        }

        return 11;
    }

    private void EnableClickThrough()
    {
        OverlayWindowHelper.MakeNonActivatingOverlay(this, clickThrough: true);
    }

    private void ApplyDisplayAffinity()
    {
        OverlayWindowHelper.SetDisplayAffinity(this, _hideFromCapture);
    }

    private sealed record OverlayHudItem(
        TextBlock Text,
        Border TextPill,
        Polygon Frame,
        Polygon OuterGlow,
        Rectangle SoftFill,
        Rectangle BarFill,
        Rectangle[] CornerSegments,
        Rectangle TextAccent,
        Rectangle TextNotch);
}


public sealed class AlertScreenFrame : Control
{
    public Color AlertColor { get; set; } = Color.FromRgb(255, 45, 55);
    public double Pulse { get; set; }

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        double w = Bounds.Width;
        double h = Bounds.Height;
        if (w < 300 || h < 220)
        {
            return;
        }

        double min = Math.Min(w, h);
        double pulse = Math.Clamp(Pulse, 0.0, 1.0);
        double margin = Math.Clamp(min * 0.010, 8.0, 18.0);
        double chamfer = Math.Clamp(min * 0.040, 34.0, 82.0);
        double armor = Math.Clamp(min * 0.018, 12.0, 32.0);
        double strokeOuter = Math.Clamp(min * 0.0045, 3.0, 7.0) + pulse * 1.4;
        double strokeMid = Math.Clamp(min * 0.0023, 1.6, 3.6) + pulse * 0.8;
        double strokeHair = Math.Clamp(min * 0.0012, 0.9, 2.0);

        Color strong = Boost(AlertColor, 1.0 + pulse * 0.55);
        Color soft = WithAlpha(Boost(AlertColor, 0.85 + pulse * 0.35), 170);
        Color dim = WithAlpha(Boost(AlertColor, 0.58 + pulse * 0.18), 100);
        Color glow = WithAlpha(strong, (byte)Math.Clamp(24 + pulse * 48, 0, 110));

        var outerPen = new Pen(new SolidColorBrush(strong), strokeOuter);
        var midPen = new Pen(new SolidColorBrush(soft), strokeMid);
        var hairPen = new Pen(new SolidColorBrush(dim), strokeHair);
        var glowPen = new Pen(new SolidColorBrush(glow), Math.Clamp(min * 0.014, 9.0, 24.0) + pulse * 5.0);

        ClockDock dock = BuildClockDock(w, h, margin);

        // Simple alert frame: the top rail runs straight into the clock instead of sloping down.
        // Pulse/glow uses the same Pulse value that is published to AlertVisualState for the clock.
        DrawStraightClockContactFrame(context, w, h, margin, chamfer, armor, dock, pulse, glowPen, outerPen, midPen, hairPen);
    }

    private static void DrawStraightClockContactFrame(
        DrawingContext context,
        double w,
        double h,
        double margin,
        double chamfer,
        double armor,
        ClockDock dock,
        double pulse,
        Pen glowPen,
        Pen outerPen,
        Pen midPen,
        Pen hairPen)
    {
        double left = margin;
        double right = w - margin;
        double bottom = h - margin;

        double clockHeight = Math.Max(1.0, dock.Bottom - dock.Top);

        // Full-screen alert overlay: one continuous, unbroken rail.
        // No cut-out, no clock gap, no separate taper pieces. The clock sits on top and
        // uses the same alert color/thickness while alert is active, so both overlays read
        // as one single frame instead of two frames fighting each other.
        double clockTop = dock.Top + Math.Clamp(clockHeight * 0.022, 1.2, 4.0);
        double top = Math.Clamp(clockTop, margin * 0.35, margin + 18.0);
        double c = chamfer;
        double l = left;
        double r = right;
        double b = bottom;

        void DrawLayer(Pen pen, double inset)
        {
            double li = l + inset;
            double ri = r - inset;
            double bi = b - inset;
            double ti = top + inset * 0.18;
            double ci = Math.Max(12.0, c - inset * 0.62);
            context.DrawGeometry(null, pen, CreateContinuousScreenFrame(li, ri, ti, bi, ci));
        }

        // Fill the four chamfer gaps so the alert frame no longer looks like it is
        // missing the physical screen corners. These caps are owned by the same
        // clock-driven alert frame, so there is no separate full-screen overlay fighting it.
        DrawScreenChamferCornerCaps(context, l, top, r, b, c, outerPen.Brush, glowPen, outerPen, hairPen);

        DrawLayer(glowPen, 0.0);
        DrawLayer(outerPen, 0.0);
        DrawLayer(midPen, armor);

        // Small inner triangular decor plates inside each corner; keeps the cyber/mecha
        // corner from feeling empty while the outer cap fills the actual missing chamfer.
        DrawScreenCornerFillPlates(context, l, top, r, b, c, midPen.Brush, outerPen, hairPen);
    }

    private static void DrawClockContactTopSpan(
        DrawingContext context,
        Pen pen,
        double clockLeft,
        double clockRight,
        double y)
    {
        StreamGeometry geometry = new();
        using (StreamGeometryContext g = geometry.Open())
        {
            g.BeginFigure(new Point(clockLeft, y), isFilled: false);
            g.LineTo(new Point(clockRight, y));
            g.EndFigure(false);
        }

        context.DrawGeometry(null, pen, geometry);
    }

    private static void DrawClockTopRailTapers(
        DrawingContext context,
        IBrush? brush,
        double topCenterY,
        double thickStroke,
        double thinStroke,
        double clockLeft,
        double clockRight,
        double taperRun)
    {
        if (brush is null)
        {
            return;
        }

        double heavyHalf = Math.Max(0.5, thickStroke * 0.5);
        double thinHalf = Math.Max(0.5, thinStroke * 0.5);
        double topEdge = topCenterY - heavyHalf;
        double heavyBottom = topCenterY + heavyHalf;
        double thinBottom = topEdge + thinStroke;

        // Keep the top boundary perfectly horizontal. The diagonal lower boundary creates
        // the bevel, so the transition follows the trapezoid/clock feel instead of a hard
        // vertical cut. The two short diagonal sides are mirrored left/right.
        DrawFilledQuad(context, brush,
            new Point(clockLeft - taperRun, topEdge),
            new Point(clockLeft, topEdge),
            new Point(clockLeft, thinBottom),
            new Point(clockLeft - taperRun, heavyBottom));

        DrawFilledQuad(context, brush,
            new Point(clockRight, topEdge),
            new Point(clockRight + taperRun, topEdge),
            new Point(clockRight + taperRun, heavyBottom),
            new Point(clockRight, thinBottom));
    }

    private static void DrawFilledQuad(DrawingContext context, IBrush brush, Point a, Point b, Point c, Point d)
    {
        var geometry = CreateFilledPolygon(new[] { a, b, c, d });
        context.DrawGeometry(brush, null, geometry);
    }

    private static StreamGeometry CreateContinuousScreenFrame(double left, double right, double top, double bottom, double chamfer)
    {
        return CreatePolyline(new[]
        {
            new Point(left + chamfer, top),
            new Point(right - chamfer, top),
            new Point(right, top + chamfer),
            new Point(right, bottom - chamfer),
            new Point(right - chamfer, bottom),
            new Point(left + chamfer, bottom),
            new Point(left, bottom - chamfer),
            new Point(left, top + chamfer)
        }, close: true);
    }

    private static StreamGeometry CreateContinuousScreenFrameWithoutClockTop(
        double left,
        double right,
        double top,
        double bottom,
        double chamfer,
        double clockLeft,
        double clockRight)
    {
        // One open polyline that travels from the right side of the clock-contact area,
        // around the full screen frame, and stops at the left side of that same contact area.
        // The missing center-top span is already present underneath as the thin continuous rail.
        double safeClockLeft = Math.Clamp(clockLeft, left + chamfer, right - chamfer);
        double safeClockRight = Math.Clamp(clockRight, safeClockLeft + 1.0, right - chamfer);

        return CreatePolyline(new[]
        {
            new Point(safeClockRight, top),
            new Point(right - chamfer, top),
            new Point(right, top + chamfer),
            new Point(right, bottom - chamfer),
            new Point(right - chamfer, bottom),
            new Point(left + chamfer, bottom),
            new Point(left, bottom - chamfer),
            new Point(left, top + chamfer),
            new Point(left + chamfer, top),
            new Point(safeClockLeft, top)
        }, close: false);
    }



    private static void DrawScreenChamferCornerCaps(
        DrawingContext context,
        double left,
        double top,
        double right,
        double bottom,
        double chamfer,
        IBrush? fillBrush,
        Pen glowPen,
        Pen outerPen,
        Pen hairPen)
    {
        fillBrush ??= outerPen.Brush ?? Brushes.Transparent;

        // Fill the actual screen corners, not only the inset chamfer line.
        double cap = Math.Max(10.0, chamfer + Math.Max(left, top));
        double cornerLeft = 0.0;
        double cornerTop = 0.0;
        double cornerRight = right + Math.Max(left, top);
        double cornerBottom = bottom + Math.Max(left, top);
        double seamInset = Math.Clamp(chamfer * 0.22, 8.0, 18.0);
        var borderPen = new Pen(outerPen.Brush, Math.Clamp(chamfer * 0.038, 1.4, 3.0));
        var seamPen = new Pen(hairPen.Brush, Math.Clamp(chamfer * 0.020, 0.75, 1.5));

        // Glow first, then solid caps. These triangles exactly occupy the chamfered
        // cut-outs of the screen frame: top-left, top-right, bottom-right, bottom-left.
        DrawFilledTriangle(context, fillBrush, glowPen,
            new Point(cornerLeft, cornerTop),
            new Point(cornerLeft + cap, cornerTop),
            new Point(cornerLeft, cornerTop + cap));

        DrawFilledTriangle(context, fillBrush, glowPen,
            new Point(cornerRight, cornerTop),
            new Point(cornerRight - cap, cornerTop),
            new Point(cornerRight, cornerTop + cap));

        DrawFilledTriangle(context, fillBrush, glowPen,
            new Point(cornerRight, cornerBottom),
            new Point(cornerRight - cap, cornerBottom),
            new Point(cornerRight, cornerBottom - cap));

        DrawFilledTriangle(context, fillBrush, glowPen,
            new Point(cornerLeft, cornerBottom),
            new Point(cornerLeft + cap, cornerBottom),
            new Point(cornerLeft, cornerBottom - cap));

        DrawFilledTriangle(context, fillBrush, borderPen,
            new Point(cornerLeft, cornerTop),
            new Point(cornerLeft + cap, cornerTop),
            new Point(cornerLeft, cornerTop + cap));

        DrawFilledTriangle(context, fillBrush, borderPen,
            new Point(cornerRight, cornerTop),
            new Point(cornerRight - cap, cornerTop),
            new Point(cornerRight, cornerTop + cap));

        DrawFilledTriangle(context, fillBrush, borderPen,
            new Point(cornerRight, cornerBottom),
            new Point(cornerRight - cap, cornerBottom),
            new Point(cornerRight, cornerBottom - cap));

        DrawFilledTriangle(context, fillBrush, borderPen,
            new Point(cornerLeft, cornerBottom),
            new Point(cornerLeft + cap, cornerBottom),
            new Point(cornerLeft, cornerBottom - cap));

        DrawLine(context, seamPen, cornerLeft + seamInset, cornerTop + cap - seamInset, cornerLeft + cap - seamInset, cornerTop + seamInset);
        DrawLine(context, seamPen, cornerRight - seamInset, cornerTop + cap - seamInset, cornerRight - cap + seamInset, cornerTop + seamInset);
        DrawLine(context, seamPen, cornerRight - seamInset, cornerBottom - cap + seamInset, cornerRight - cap + seamInset, cornerBottom - seamInset);
        DrawLine(context, seamPen, cornerLeft + seamInset, cornerBottom - cap + seamInset, cornerLeft + cap - seamInset, cornerBottom - seamInset);
    }

    private static void DrawScreenCornerFillPlates(
        DrawingContext context,
        double left,
        double top,
        double right,
        double bottom,
        double chamfer,
        IBrush? fillBrush,
        Pen outerPen,
        Pen hairPen)
    {
        fillBrush ??= outerPen.Brush ?? Brushes.Transparent;

        double pad = Math.Clamp(chamfer * 0.12, 4.0, 10.0);
        double inner = Math.Clamp(chamfer * 0.82, 26.0, 68.0);
        double knee = Math.Clamp(chamfer * 0.56, 18.0, 48.0);

        var borderPen = new Pen(outerPen.Brush, Math.Clamp(chamfer * 0.030, 1.2, 2.4));
        var seamPen = new Pen(hairPen.Brush, Math.Clamp(chamfer * 0.018, 0.7, 1.3));

        // Top-left, top-right, bottom-left, bottom-right.
        // Each plate is a filled triangle sitting inside the real screen-corner chamfer.
        DrawFilledTriangle(context, fillBrush, borderPen,
            new Point(left + pad, top + inner),
            new Point(left + inner, top + pad),
            new Point(left + knee, top + knee));

        DrawFilledTriangle(context, fillBrush, borderPen,
            new Point(right - pad, top + inner),
            new Point(right - inner, top + pad),
            new Point(right - knee, top + knee));

        DrawFilledTriangle(context, fillBrush, borderPen,
            new Point(left + pad, bottom - inner),
            new Point(left + inner, bottom - pad),
            new Point(left + knee, bottom - knee));

        DrawFilledTriangle(context, fillBrush, borderPen,
            new Point(right - pad, bottom - inner),
            new Point(right - inner, bottom - pad),
            new Point(right - knee, bottom - knee));

        double seamA = Math.Clamp(chamfer * 0.24, 8.0, 20.0);
        double seamB = Math.Clamp(chamfer * 0.64, 20.0, 52.0);
        DrawLine(context, seamPen, left + seamA, top + seamB, left + seamB, top + seamA);
        DrawLine(context, seamPen, right - seamA, top + seamB, right - seamB, top + seamA);
        DrawLine(context, seamPen, left + seamA, bottom - seamB, left + seamB, bottom - seamA);
        DrawLine(context, seamPen, right - seamA, bottom - seamB, right - seamB, bottom - seamA);
    }

    private static void DrawFilledTriangle(DrawingContext context, IBrush fillBrush, Pen borderPen, Point a, Point b, Point c)
    {
        var geometry = CreateFilledPolygon(new[] { a, b, c });
        context.DrawGeometry(fillBrush, borderPen, geometry);
    }

    private static void DrawClockRailSleeves(
        DrawingContext context,
        ClockDock dock,
        double top,
        double armor,
        Pen outerPen,
        Pen midPen,
        Pen hairPen,
        double w,
        double margin)
    {
        double clockWidth = Math.Max(1.0, dock.Right - dock.Left);
        double clockHeight = Math.Max(1.0, dock.Bottom - dock.Top);

        double barHeight = Math.Clamp(clockHeight * 0.070, 6.0, 10.0);
        double barGapY = Math.Clamp(clockHeight * 0.078, 7.0, 12.0);
        double edgeGap = Math.Clamp(clockWidth * 0.012, 4.0, 8.0);
        double maxLen = Math.Clamp(clockWidth * 0.210, 78.0, 128.0);

        // Put the slats inside the triangular connector zone beside the clock side frame,
        // not under the clock and not stretched across the whole top rail.
        double firstY = dock.Top + Math.Clamp(clockHeight * 0.230, 18.0, 30.0);
        double secondY = firstY + barHeight + barGapY;

        // Fill must be visible. Use the alert color from the current pen, with a slightly
        // dimmer interior and a crisp bright outline.
        IBrush fillBrush = midPen.Brush ?? Brushes.Transparent;
        var borderPen = new Pen(outerPen.Brush, Math.Clamp(clockHeight * 0.014, 1.15, 2.25));
        var seamPen = new Pen(hairPen.Brush, Math.Clamp(clockHeight * 0.008, 0.75, 1.25));

        DrawClockSideDiamondSlat(context, dock, firstY, barHeight, maxLen, edgeGap, left: true, fillBrush, borderPen, seamPen);
        DrawClockSideDiamondSlat(context, dock, firstY, barHeight, maxLen, edgeGap, left: false, fillBrush, borderPen, seamPen);

        DrawClockSideDiamondSlat(context, dock, secondY, barHeight * 0.92, maxLen * 0.64, edgeGap, left: true, fillBrush, borderPen, seamPen);
        DrawClockSideDiamondSlat(context, dock, secondY, barHeight * 0.92, maxLen * 0.64, edgeGap, left: false, fillBrush, borderPen, seamPen);
    }

    private static void DrawClockSideDiamondSlat(
        DrawingContext context,
        ClockDock dock,
        double y,
        double height,
        double length,
        double edgeGap,
        bool left,
        IBrush fillBrush,
        Pen borderPen,
        Pen seamPen)
    {
        double y0 = y;
        double y1 = y + height;
        double x0 = ClockSideXAtY(dock, y0, left);
        double x1 = ClockSideXAtY(dock, y1, left);

        Point[] pts;
        if (left)
        {
            // Inner right edge follows the left clock slope. Outer left edge is offset by
            // the same vector, making a true parallelogram/diamond bar, not a trapezoid.
            double innerTop = x0 - edgeGap;
            double innerBottom = x1 - edgeGap;
            pts = new[]
            {
                new Point(innerTop - length, y0),
                new Point(innerTop, y0),
                new Point(innerBottom, y1),
                new Point(innerBottom - length, y1)
            };
        }
        else
        {
            // Mirrored version: inner left edge follows the right clock slope and the
            // outside edge stays parallel, so the far end is not reversed.
            double innerTop = x0 + edgeGap;
            double innerBottom = x1 + edgeGap;
            pts = new[]
            {
                new Point(innerTop, y0),
                new Point(innerTop + length, y0),
                new Point(innerBottom + length, y1),
                new Point(innerBottom, y1)
            };
        }

        var g = CreateFilledPolygon(pts);
        context.DrawGeometry(fillBrush, borderPen, g);

        // Thin inner seam, also parallel to the slat body. It gives the filled plate depth
        // without creating extra unfilled/ghost wings.
        double seamInset = Math.Clamp(height * 0.34, 2.0, 4.0);
        double seamY = y0 + height * 0.52;
        if (left)
        {
            double seamRight = ClockSideXAtY(dock, seamY, left) - edgeGap - seamInset;
            DrawLine(context, seamPen, seamRight - length + seamInset * 1.8, seamY, seamRight - seamInset, seamY);
        }
        else
        {
            double seamLeft = ClockSideXAtY(dock, seamY, left) + edgeGap + seamInset;
            DrawLine(context, seamPen, seamLeft + seamInset, seamY, seamLeft + length - seamInset * 1.8, seamY);
        }
    }

    private static double ClockSideXAtY(ClockDock dock, double y, bool left)
    {
        double clockWidth = Math.Max(1.0, dock.Right - dock.Left);
        double clockHeight = Math.Max(1.0, dock.Bottom - dock.Top);

        // Same proportional trapezoid side used by MilitaryClockFrame.
        double frameTop = dock.Top + Math.Clamp(clockHeight * 0.022, 1.2, 4.0);
        double frameBottom = dock.Bottom - Math.Clamp(clockHeight * 0.028, 1.5, 4.5);
        double topInset = Math.Clamp(clockWidth * 0.018, 4.0, 16.0);
        double bottomInset = Math.Clamp(clockWidth * 0.185, 34.0, 142.0);

        double t = Math.Clamp((y - frameTop) / Math.Max(1.0, frameBottom - frameTop), 0.0, 1.0);
        double inset = Lerp(topInset, bottomInset, t);
        return left ? dock.Left + inset : dock.Right - inset;
    }

    private static void DrawRailFeathers(
        DrawingContext context,
        ClockDock dock,
        double top,
        double armor,
        Pen hairPen,
        double w,
        double margin)
    {
        double clockWidth = Math.Max(1.0, dock.Right - dock.Left);
        double tickLen = Math.Clamp(clockWidth * 0.018, 7.0, 13.0);
        double tickGap = Math.Clamp(clockWidth * 0.020, 8.0, 15.0);
        double tickDrop = Math.Clamp(clockWidth * 0.006, 3.0, 6.0);
        double y = top + Math.Clamp(armor * 0.42, 5.0, 12.0);
        double leftBase = Math.Max(margin + 90.0, dock.Left - clockWidth * 0.30);
        double rightBase = Math.Min(w - margin - 90.0, dock.Right + clockWidth * 0.30);

        for (int i = 0; i < 4; i++)
        {
            double lx = leftBase + i * tickGap;
            double rx = rightBase - i * tickGap;
            DrawLine(context, hairPen, lx, y, lx + tickLen, y + tickDrop);
            DrawLine(context, hairPen, rx, y, rx - tickLen, y + tickDrop);
        }
    }

    private static void DrawCleanClockWingConnectors(
        DrawingContext context,
        ClockDock dock,
        double connectorLength,
        double connectorDrop,
        double top,
        Pen glowPen,
        Pen outerPen,
        Pen midPen,
        Pen hairPen)
    {
        double clockWidth = Math.Max(1.0, dock.Right - dock.Left);
        double clockHeight = Math.Max(1.0, dock.Bottom - dock.Top);
        double yMain = Math.Max(top, dock.Top + clockHeight * 0.095);
        double yUpper = yMain + connectorDrop * 0.44;
        double yLower = yMain + connectorDrop;

        // Match the clock trapezoid side instead of the window rectangle so the rail actually touches the frame.
        double topInset = Math.Clamp(clockWidth * 0.018, 4.0, 18.0);
        double bottomInset = Math.Clamp(clockWidth * 0.185, 34.0, 142.0);
        double contactT = Math.Clamp((yMain - dock.Top) / clockHeight, 0.0, 1.0);
        double contactInset = Lerp(topInset, bottomInset, contactT);
        double leftContact = dock.Left + contactInset;
        double rightContact = dock.Right - contactInset;

        double leftStart = leftContact - connectorLength;
        double rightStart = rightContact + connectorLength;
        double smallGap = Math.Clamp(clockWidth * 0.010, 3.0, 8.0);

        // Soft glow only during alert because glowPen opacity is driven by the same pulse.
        DrawLine(context, glowPen, leftStart, yMain, leftContact + smallGap, yMain);
        DrawLine(context, glowPen, rightStart, yMain, rightContact - smallGap, yMain);

        // Main straight rail touches the outer clock frame.
        DrawLine(context, outerPen, leftStart, yMain, leftContact + smallGap, yMain);
        DrawLine(context, outerPen, rightStart, yMain, rightContact - smallGap, yMain);

        // Two short secondary rails make a subtle bird-wing shape without the ugly zig-zag plates.
        DrawLine(context, midPen, leftStart + connectorLength * 0.18, yUpper, leftContact - connectorLength * 0.08, yUpper);
        DrawLine(context, midPen, rightStart - connectorLength * 0.18, yUpper, rightContact + connectorLength * 0.08, yUpper);
        DrawLine(context, hairPen, leftStart + connectorLength * 0.34, yLower, leftContact - connectorLength * 0.24, yLower);
        DrawLine(context, hairPen, rightStart - connectorLength * 0.34, yLower, rightContact + connectorLength * 0.24, yLower);

        // Minimal feather ticks, tucked away from the clock so they don't cover the clock frame.
        int ticks = 3;
        double tickLen = Math.Clamp(connectorLength * 0.16, 5.0, 10.0);
        double tickGap = Math.Clamp(connectorLength * 0.145, 5.0, 9.0);
        double tickY = yMain + connectorDrop * 0.22;
        for (int i = 0; i < ticks; i++)
        {
            double lx = leftStart + connectorLength * 0.18 + tickGap * i;
            double rx = rightStart - connectorLength * 0.18 - tickGap * i;
            DrawLine(context, hairPen, lx, tickY, lx + tickLen, tickY + connectorDrop * 0.18);
            DrawLine(context, hairPen, rx, tickY, rx - tickLen, tickY + connectorDrop * 0.18);
        }
    }

    private static ClockDock BuildClockDock(double w, double h, double margin)
    {
        double clockWidth = Math.Clamp(w * 0.260, 420.0, 620.0);
        double clockHeight = Math.Clamp(h * 0.098, 94.0, 128.0);
        double centerX = w * 0.5;
        double topY = 0.0;

        if (OverlayClockLayoutState.TryGetFresh(out PixelPoint clockPosition, out double liveWidth, out double liveHeight))
        {
            clockWidth = Math.Clamp(liveWidth, 280.0, w * 0.78);
            clockHeight = Math.Clamp(liveHeight, 58.0, h * 0.22);
            centerX = Math.Clamp(clockPosition.X + liveWidth * 0.5, w * 0.18, w * 0.82);
            topY = Math.Clamp(clockPosition.Y, 0.0, Math.Max(0.0, h * 0.16));
        }

        // No artificial side padding here. The alert border needs to touch the real clock frame,
        // not an inflated imaginary dock.
        double width = Math.Clamp(clockWidth, 280.0, w - margin * 8.0);
        double left = Math.Clamp(centerX - width * 0.5, margin + 70.0, w - margin - 70.0 - width);
        double right = left + width;
        double bottomY = Math.Clamp(topY + clockHeight, topY + 52.0, h * 0.24);

        double shoulder = Math.Clamp(width * 0.105, 34.0, 72.0);
        double lowerInset = Math.Clamp(width * 0.175, 52.0, 126.0);
        double notchHalf = Math.Clamp(width * 0.070, 24.0, 58.0);
        double notchMouth = notchHalf * 0.52;
        double notchDepth = Math.Clamp(clockHeight * 0.130, 7.0, 18.0);

        return new ClockDock(left, right, topY, bottomY, shoulder, lowerInset, notchHalf, notchMouth, notchDepth);
    }

    private static StreamGeometry CreateDockedScreenOutline(double w, double h, double margin, double chamfer, ClockDock dock, double dockGrow)
    {
        double left = margin;
        double top = margin;
        double right = w - margin;
        double bottom = h - margin;
        double center = (dock.Left + dock.Right) * 0.5;
        double dockLeft = Math.Max(left + chamfer * 1.65, dock.Left - dockGrow);
        double dockRight = Math.Min(right - chamfer * 1.65, dock.Right + dockGrow);
        double dockBottom = dock.Bottom + dockGrow;
        double shoulder = dock.Shoulder + dockGrow * 0.5;
        double lowerInset = dock.LowerInset;
        double notchHalf = dock.NotchHalf + dockGrow * 0.35;
        double notchMouth = dock.NotchMouth;
        double notchDepth = dock.NotchDepth + dockGrow * 0.4;

        Point[] points =
        {
            new(left + chamfer, top),
            new(dockLeft - shoulder, top),
            new(dockLeft, top + Math.Max(3, dockBottom * 0.16)),
            new(dockLeft + lowerInset, dockBottom),
            new(center - notchHalf, dockBottom),
            new(center - notchMouth, dockBottom + notchDepth),
            new(center + notchMouth, dockBottom + notchDepth),
            new(center + notchHalf, dockBottom),
            new(dockRight - lowerInset, dockBottom),
            new(dockRight, top + Math.Max(3, dockBottom * 0.16)),
            new(dockRight + shoulder, top),
            new(right - chamfer, top),
            new(right, top + chamfer),
            new(right, bottom - chamfer),
            new(right - chamfer, bottom),
            new(left + chamfer, bottom),
            new(left, bottom - chamfer),
            new(left, top + chamfer)
        };

        return CreatePolyline(points, close: true);
    }

    private static void DrawClockFitConnectors(DrawingContext context, ClockDock dock, Pen outerPen, Pen midPen, Pen hairPen, double w, double h, double margin)
    {
        double center = (dock.Left + dock.Right) * 0.5;
        double span = dock.Right - dock.Left;
        double y = dock.Bottom;
        double tab = Math.Clamp(span * 0.060, 18.0, 44.0);
        double lip = Math.Clamp(span * 0.018, 7.0, 16.0);

        // Small contact lips: the full-screen frame visually locks onto the clock outer frame.
        DrawLine(context, outerPen, dock.Left + dock.LowerInset * 0.94, y + lip, center - dock.NotchHalf - tab, y + lip);
        DrawLine(context, outerPen, center + dock.NotchHalf + tab, y + lip, dock.Right - dock.LowerInset * 0.94, y + lip);
        DrawLine(context, midPen, dock.Left + dock.LowerInset * 0.56, y - lip * 1.2, center - dock.NotchHalf - tab * 1.35, y - lip * 1.2);
        DrawLine(context, midPen, center + dock.NotchHalf + tab * 1.35, y - lip * 1.2, dock.Right - dock.LowerInset * 0.56, y - lip * 1.2);
        DrawLine(context, hairPen, center - dock.NotchMouth * 0.90, y + dock.NotchDepth * 0.58, center + dock.NotchMouth * 0.90, y + dock.NotchDepth * 0.58);
    }

    private static void DrawDockArmor(DrawingContext context, ClockDock dock, Pen outerPen, Pen midPen, Pen hairPen, double w, double h, double margin)
    {
        double center = (dock.Left + dock.Right) * 0.5;
        double yTop = dock.Top + Math.Max(6, dock.Bottom * 0.08);
        double yBottom = dock.Bottom;
        double plateH = Math.Clamp((dock.Bottom - dock.Top) * 0.13, 9.0, 18.0);
        double plateW = Math.Clamp((dock.Right - dock.Left) * 0.135, 44.0, 92.0);
        double gap = Math.Clamp((dock.Right - dock.Left) * 0.030, 12.0, 28.0);

        DrawLine(context, midPen, dock.Left - dock.Shoulder * 0.65, dock.Top + plateH, dock.Left + dock.LowerInset * 0.55, yBottom - plateH * 0.65);
        DrawLine(context, midPen, dock.Right + dock.Shoulder * 0.65, dock.Top + plateH, dock.Right - dock.LowerInset * 0.55, yBottom - plateH * 0.65);

        DrawLine(context, hairPen, dock.Left + dock.LowerInset + gap, yBottom - plateH * 1.7, center - dock.NotchHalf - gap, yBottom - plateH * 1.7);
        DrawLine(context, hairPen, center + dock.NotchHalf + gap, yBottom - plateH * 1.7, dock.Right - dock.LowerInset - gap, yBottom - plateH * 1.7);
        DrawLine(context, outerPen, center - dock.NotchMouth * 0.78, yBottom + dock.NotchDepth * 0.48, center + dock.NotchMouth * 0.78, yBottom + dock.NotchDepth * 0.48);

        DrawChamferBar(context, outerPen, dock.Left + dock.LowerInset * 0.55, yBottom + plateH * 0.45, plateW, plateH, false);
        DrawChamferBar(context, outerPen, dock.Right - dock.LowerInset * 0.55 - plateW, yBottom + plateH * 0.45, plateW, plateH, true);
        DrawChamferBar(context, hairPen, dock.Left + dock.LowerInset * 0.55 + plateW + gap, yBottom + plateH * 0.70, plateW * 0.55, plateH * 0.55, false);
        DrawChamferBar(context, hairPen, dock.Right - dock.LowerInset * 0.55 - plateW - gap - plateW * 0.55, yBottom + plateH * 0.70, plateW * 0.55, plateH * 0.55, true);
    }

    private static void DrawCornerArmor(DrawingContext context, double w, double h, double margin, double chamfer, Pen outerPen, Pen midPen, Pen hairPen)
    {
        double right = w - margin;
        double bottom = h - margin;
        double longLen = chamfer * 1.25;
        double shortLen = chamfer * 0.48;

        DrawLine(context, outerPen, margin + chamfer * 0.35, margin + chamfer * 0.35, margin + longLen, margin + chamfer * 0.35);
        DrawLine(context, outerPen, margin + chamfer * 0.35, margin + chamfer * 0.35, margin + chamfer * 0.35, margin + longLen);
        DrawLine(context, outerPen, right - chamfer * 0.35, margin + chamfer * 0.35, right - longLen, margin + chamfer * 0.35);
        DrawLine(context, outerPen, right - chamfer * 0.35, margin + chamfer * 0.35, right - chamfer * 0.35, margin + longLen);
        DrawLine(context, outerPen, margin + chamfer * 0.35, bottom - chamfer * 0.35, margin + longLen, bottom - chamfer * 0.35);
        DrawLine(context, outerPen, margin + chamfer * 0.35, bottom - chamfer * 0.35, margin + chamfer * 0.35, bottom - longLen);
        DrawLine(context, outerPen, right - chamfer * 0.35, bottom - chamfer * 0.35, right - longLen, bottom - chamfer * 0.35);
        DrawLine(context, outerPen, right - chamfer * 0.35, bottom - chamfer * 0.35, right - chamfer * 0.35, bottom - longLen);

        DrawLine(context, midPen, margin + chamfer * 0.85, margin + chamfer * 0.78, margin + chamfer * 0.85 + shortLen, margin + chamfer * 0.78);
        DrawLine(context, midPen, right - chamfer * 0.85, margin + chamfer * 0.78, right - chamfer * 0.85 - shortLen, margin + chamfer * 0.78);
        DrawLine(context, midPen, margin + chamfer * 0.85, bottom - chamfer * 0.78, margin + chamfer * 0.85 + shortLen, bottom - chamfer * 0.78);
        DrawLine(context, midPen, right - chamfer * 0.85, bottom - chamfer * 0.78, right - chamfer * 0.85 - shortLen, bottom - chamfer * 0.78);
    }

    private static void DrawSideMechDetails(DrawingContext context, double w, double h, double margin, double chamfer, Pen hairPen)
    {
        int count = (int)Math.Clamp(h / 155.0, 4, 8);
        double right = w - margin;
        double usableTop = margin + chamfer * 1.35;
        double usableBottom = h - margin - chamfer * 1.35;
        double step = (usableBottom - usableTop) / Math.Max(1, count + 1);
        double len = Math.Clamp(w * 0.022, 28.0, 56.0);

        for (int i = 1; i <= count; i++)
        {
            double y = usableTop + step * i;
            DrawLine(context, hairPen, margin + 4, y, margin + 4 + len, y);
            DrawLine(context, hairPen, right - 4, y, right - 4 - len, y);
            if (i % 2 == 0)
            {
                DrawLine(context, hairPen, margin + 4 + len, y, margin + 4 + len, y + step * 0.18);
                DrawLine(context, hairPen, right - 4 - len, y, right - 4 - len, y + step * 0.18);
            }
        }
    }

    private static void DrawChamferBar(DrawingContext context, Pen pen, double x, double y, double width, double height, bool flip)
    {
        double cut = Math.Min(width * 0.22, height * 0.75);
        Point[] pts = flip
            ? new[] { new Point(x + cut, y), new Point(x + width, y), new Point(x + width - cut, y + height), new Point(x, y + height) }
            : new[] { new Point(x, y), new Point(x + width - cut, y), new Point(x + width, y + height), new Point(x + cut, y + height) };
        var g = CreatePolyline(pts, close: true);
        context.DrawGeometry(null, pen, g);
    }

    private static StreamGeometry CreateFilledPolygon(Point[] points)
    {
        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            ctx.BeginFigure(points[0], true);
            for (int i = 1; i < points.Length; i++)
            {
                ctx.LineTo(points[i]);
            }
            ctx.EndFigure(true);
        }
        return geometry;
    }

    private static StreamGeometry CreatePolyline(Point[] points, bool close)
    {
        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            ctx.BeginFigure(points[0], false);
            for (int i = 1; i < points.Length; i++)
            {
                ctx.LineTo(points[i]);
            }
            ctx.EndFigure(close);
        }
        return geometry;
    }

    private static void DrawLine(DrawingContext context, Pen pen, double x1, double y1, double x2, double y2)
    {
        context.DrawLine(pen, new Point(x1, y1), new Point(x2, y2));
    }

    private static double Lerp(double a, double b, double t) => a + (b - a) * t;

    private static Color Boost(Color color, double factor)
    {
        static byte Clamp(double v) => (byte)Math.Clamp(Math.Round(v), 0, 255);
        return Color.FromRgb(Clamp(color.R * factor), Clamp(color.G * factor), Clamp(color.B * factor));
    }

    private static Color WithAlpha(Color color, byte alpha) => Color.FromArgb(alpha, color.R, color.G, color.B);

    private readonly record struct ClockDock(double Left, double Right, double Top, double Bottom, double Shoulder, double LowerInset, double NotchHalf, double NotchMouth, double NotchDepth)
    {
        public ClockDock Inset(double value)
        {
            double newLeft = Left + value;
            double newRight = Right - value;
            return this with
            {
                Left = newLeft,
                Right = Math.Max(newLeft + 80, newRight),
                Bottom = Bottom + value * 0.45,
                Shoulder = Math.Max(18, Shoulder - value * 0.45),
                LowerInset = Math.Max(28, LowerInset - value * 0.35),
                NotchHalf = Math.Max(18, NotchHalf - value * 0.18),
                NotchMouth = Math.Max(8, NotchMouth - value * 0.08),
                NotchDepth = Math.Max(6, NotchDepth - value * 0.10)
            };
        }
    }
}
