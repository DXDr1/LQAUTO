using System;
using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using LQAUTO.Core;

namespace LQAUTO.Modules.Overlays;

public partial class OverlaysOverlayWindow : Window
{
    private readonly DispatcherTimer _timer = new();
    private OverlaysSettings _settings = new();
    private double _clockBodyLeft;
    private double _clockBodyWidth = 500;
    private double _clockBodyHeight = 106;
    private DateTime _lastFullRenderUtc = DateTime.MinValue;
    private bool _forceFullRender = true;
    private bool _isClosed;
    private string? _lastClockText;
    private string? _cachedClockFontFile;
    private FontFamily? _cachedClockFontFamily;
    private PixelPoint? _lastPosition;
    private readonly NativeDirectXLedOverlay _directXLeds = new();

    public OverlaysOverlayWindow()
    {
        InitializeComponent();
        ShowActivated = false;

        Opened += (_, _) =>
        {
            EnableClickThrough();
            ApplyDisplayAffinity();
            RenderClock();
        };

        _timer.Tick += (_, _) => RenderClock();

        Closed += (_, _) =>
        {
            _isClosed = true;
            _timer.Stop();
            _directXLeds.Dispose();
            OverlayClockLayoutState.Clear();
        };
    }

    public void UpdateSettings(OverlaysSettings settings)
    {
        if (_isClosed)
            return;

        _settings = settings;
        _forceFullRender = true;
        _timer.Interval = GetRenderInterval();
        ApplyDisplayAffinity();
        RenderClock();
    }

    public void Start()
    {
        if (_isClosed)
            return;

        _timer.Interval = GetRenderInterval();
        _timer.Start();
        RenderClock();
    }

    public void Stop()
    {
        _timer.Stop();
        OverlayClockLayoutState.Clear();
    }

    private void RenderClock()
    {
        if (_isClosed)
            return;

        try
        {
            _timer.Interval = GetRenderInterval();

            DateTime now = DateTime.Now;
            DateTime nowUtc = DateTime.UtcNow;
            bool overlaysOn = OverlayHubService.OverlaysEnabled;
            bool alertActive = overlaysOn
                && OverlayHubService.CanhBaoAlertOverlayEnabled
                && AlertVisualState.TryGetFresh(out _, out _);
            double fullRenderEveryMs = alertActive
                ? 33.0
                : _settings.ClockShowSeconds
                    ? 1000.0
                    : 60000.0;
            bool fullRender = _forceFullRender || (nowUtc - _lastFullRenderUtc).TotalMilliseconds >= fullRenderEveryMs;

            if (fullRender)
            {
                ApplyClockText(now);
                ApplyHudStyle();
                ApplyPresetGeometry();
                _lastFullRenderUtc = nowUtc;
                _forceFullRender = false;
            }
            else
            {
                FrameVisual.InvalidateVisual();
            }

            ApplyCooldownState();
            UpdateDirectXLeds();
        }
        catch
        {
            try
            {
                ClockText.FontFamily = SafeFallbackFontFamily;
                DateText.IsVisible = false;
                ApplyPresetGeometry();
            }
            catch { }
        }
    }

    private TimeSpan GetRenderInterval()
    {
        bool ruaDaTimingVisible = (OverlayHubService.RuaDaCountdownOverlayEnabled
                && (OverlayHubService.ClockOverlayEnabled || ModuleStatusVisualState.IsRunning(5)))
            || (OverlayHubService.OverlaysEnabled
                && OverlayHubService.CanhBaoAlertOverlayEnabled
                && OverlayHubService.ClockOverlayEnabled);
        double refreshMs = ruaDaTimingVisible
            ? 16.0
            : Math.Clamp(_settings.RefreshMs, 33, 2000);

        return TimeSpan.FromMilliseconds(refreshMs);
    }

    private void ApplyClockText(DateTime now)
    {
        string format = (_settings.ClockUse24Hour, _settings.ClockShowSeconds) switch
        {
            (true, true) => "HH:mm:ss",
            (true, false) => "HH:mm",
            (false, true) => "hh:mm:ss tt",
            _ => "hh:mm tt"
        };

        string clockText = now.ToString(format);
        if (!string.Equals(_lastClockText, clockText, StringComparison.Ordinal))
        {
            ClockText.Text = clockText;
            _lastClockText = clockText;
        }

        DateText.Text = "";
        DateText.IsVisible = false;
    }

    private void ApplyHudStyle()
    {
        double overlayScale = Math.Clamp(_settings.ClockOverlayScale <= 0 ? 1.0 : _settings.ClockOverlayScale, 0.6, 1.8);
        double backgroundOpacity = Math.Clamp(_settings.ClockTransparency, 0.0, 1.0);

        double clockWidth = 500 * overlayScale;
        // All supplied HUD layers use the same 2172x579 canvas.
        double clockHeight = clockWidth * 579.0 / 2172.0;

        bool overlaysOn = OverlayHubService.OverlaysEnabled;
        bool clockVisible = overlaysOn && OverlayHubService.ClockOverlayEnabled;
        bool clockFrameVisible = clockVisible;
        bool ruaDaModuleRunning = ModuleStatusVisualState.IsRunning(5);
        bool ruaDaTimingVisible = (OverlayHubService.RuaDaCountdownOverlayEnabled
                && (clockFrameVisible || ruaDaModuleRunning))
            || (overlaysOn && OverlayHubService.CanhBaoAlertOverlayEnabled && clockFrameVisible);
        bool alertActiveForLayout = overlaysOn && OverlayHubService.CanhBaoAlertOverlayEnabled && AlertVisualState.TryGetFresh(out _, out _);
        PixelRect workingArea = GetWorkingArea();

        // Alert mode is now owned by the clock overlay itself.
        // Instead of running a second full-screen alert overlay under/over the clock,
        // this window expands to the full screen and draws the alert frame from the
        // clock geometry, using the exact same alert color/pulse and top rail.
        double width = alertActiveForLayout ? workingArea.Width : clockWidth;
        double height = alertActiveForLayout ? workingArea.Height : clockHeight;
        double clockLeft = alertActiveForLayout ? Math.Max(0.0, (width - clockWidth) * 0.5) : 0.0;

        _clockBodyLeft = clockLeft;
        _clockBodyWidth = clockWidth;
        _clockBodyHeight = clockHeight;

        Width = width;
        Height = height;
        Opacity = 1.0;

        RootCanvas.Width = width;
        RootCanvas.Height = height;

        AlertWingsVisual.Width = width;
        AlertWingsVisual.Height = height;
        AlertWingsVisual.ClockLeft = clockLeft;
        AlertWingsVisual.ClockWidth = clockWidth;
        AlertWingsVisual.ClockHeight = clockHeight;
        AlertWingsVisual.ClockSleevesEnabled = false;
        AlertWingsVisual.IsVisible = alertActiveForLayout;
        AlertWingsVisual.InvalidateVisual();

        FrameVisual.ClockShellEnabled = clockFrameVisible;
        FrameVisual.RuaDaTimingEnabled = ruaDaTimingVisible;
        FrameVisual.AlertFrameEnabled = clockFrameVisible && OverlayHubService.CanhBaoAlertOverlayEnabled;
        FrameVisual.ModuleIndicatorEnabled = _settings.ModuleIndicatorEnabled;
        FrameVisual.Width = clockWidth;
        FrameVisual.Height = clockHeight;
        ClockLayer.Width = clockWidth;
        ClockLayer.Height = clockHeight;
        ImageHudLayer.Width = clockWidth;
        ImageHudLayer.Height = clockHeight;
        AlwaysVisibleIdLayer.Width = clockWidth;
        AlwaysVisibleIdLayer.Height = clockHeight;

        Canvas.SetLeft(AlertWingsVisual, 0);
        Canvas.SetTop(AlertWingsVisual, 0);
        Canvas.SetLeft(FrameVisual, clockLeft);
        Canvas.SetTop(FrameVisual, 0);
        Canvas.SetLeft(ClockLayer, clockLeft);
        Canvas.SetTop(ClockLayer, 0);
        Canvas.SetLeft(ImageHudLayer, clockLeft);
        Canvas.SetTop(ImageHudLayer, 0);
        Canvas.SetLeft(AlwaysVisibleIdLayer, clockLeft);
        Canvas.SetTop(AlwaysVisibleIdLayer, 0);

        ImageHudLayer.IsVisible = clockVisible;
        AlwaysVisibleIdLayer.IsVisible = true;
        ClockLayer.IsVisible = clockVisible;
        ClockText.IsVisible = clockVisible;
        CooldownLayer.IsVisible = ruaDaTimingVisible;
        Rect clockTextBounds = GetClockTextBayBounds(clockWidth, clockHeight);

        ClockText.FontFamily = ResolveClockFontFamily();
        ClockText.FontWeight = FontWeight.Light;
        ClockText.LetterSpacing = 1.5 * overlayScale;

        // Fixed clock type size: 42px base increased by 25%. It follows only the
        // overall HUD scale and never shrinks for seconds or the 12-hour suffix.
        double clockTextSize = 52.5 * overlayScale;
        ClockText.FontSize = clockTextSize;
        ClockText.Opacity = 0.88;
        ClockText.Width = clockTextBounds.Width;
        ClockText.Height = clockTextBounds.Height;
        ClockText.LineHeight = clockTextBounds.Height;
        ClockText.ClipToBounds = false;
        ClockText.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left;
        ClockText.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top;
        ClockText.TextAlignment = TextAlignment.Center;
        ClockText.Margin = new Thickness(clockTextBounds.Left, clockTextBounds.Top, 0, 0);
        Color alertColor = Colors.Cyan;
        double alertPulse = 0.0;
        bool alertActive = clockFrameVisible && OverlayHubService.CanhBaoAlertOverlayEnabled && AlertVisualState.TryGetFresh(out alertColor, out alertPulse);
        Color textColor = alertActive
            ? BoostColor(alertColor, 1.0 + alertPulse * 0.32)
            : Color.FromRgb(198, 207, 202);
        ClockText.Foreground = new SolidColorBrush(textColor);
        ClockText.Opacity = alertActive ? 0.82 + alertPulse * 0.18 : 0.88;

        Color frameTint = Color.TryParse(_settings.ClockFrameTint, out Color configuredFrameTint)
            ? configuredFrameTint
            : Color.FromRgb(198, 207, 202);
        Color clockTextTint = Color.TryParse(_settings.ClockTextTint, out Color configuredTextTint)
            ? configuredTextTint
            : Color.FromRgb(198, 207, 202);
        Color synchronizedAlertTint = alertActive
            ? BoostColor(alertColor, 1.0 + alertPulse * 0.34)
            : frameTint;
        if (alertActive)
        {
            ClockText.Foreground = new SolidColorBrush(synchronizedAlertTint);
            // Use the exact same pulse sample as the full-screen edge light.
            ClockText.Opacity = 0.62 + alertPulse * 0.38;
            FrameTint.Opacity = 0.56 + alertPulse * 0.44;
        }
        else
        {
            ClockText.Foreground = new SolidColorBrush(clockTextTint);
            ClockText.Opacity = 0.88;
            FrameTint.Opacity = 1.0;
        }
        // Keep the image tint independent from alert/text state so a user-selected color
        // is immediately and consistently visible on the PNG layer.
        FrameTint.Background = new SolidColorBrush(synchronizedAlertTint);
        ClockDisplayBackgroundImage.Opacity = 0.25 + backgroundOpacity * 0.50;
        CooldownBackgroundImage.Opacity = 0.25 + backgroundOpacity * 0.50;
        MainBackgroundImage.Opacity = backgroundOpacity * 0.50;
        // OUTER BG and ID BG are fixed and no longer follow the transparency slider.
        OuterBackgroundImage.Opacity = 0.80;
        IdBackgroundImage.Opacity = 0.80;
        // The source ID background has a small transparent top inset. Lift only
        // this background so its upper edge sits flush with the HUD/window edge.
        IdBackgroundImage.RenderTransform = new TranslateTransform(0, -_clockBodyHeight * 0.043);

        DateText.IsVisible = false;

        FrameVisual.OpacityLevel = "Solid";
        FrameVisual.BackgroundOpacity = backgroundOpacity;
        FrameVisual.InvalidateVisual();
    }

    private static Rect GetClockTextBayBounds(double clockWidth, double clockHeight)
    {
        // CLOCK DISPLAY BG alpha bounds in the 2172x579 source are
        // x=460..1711 and y=146..429. Keep a small inner padding for the frame.
        double left = clockWidth * 0.222;
        double top = clockHeight * 0.265;
        double right = clockWidth * 0.778;
        double bottom = clockHeight * 0.728;
        return new Rect(
            left,
            top,
            Math.Max(1.0, right - left),
            Math.Max(1.0, bottom - top));
    }

    private double GetClockTextFontSize(Rect bounds, double overlayScale)
    {
        string text = string.IsNullOrWhiteSpace(ClockText.Text)
            ? (_settings.ClockShowSeconds ? "00:00:00" : "00:00")
            : ClockText.Text!;

        double minSize = 18.0 * overlayScale;
        double maxSize = Math.Min(72.0 * overlayScale, bounds.Height * 1.34);

        double targetWidth = Math.Max(1.0, bounds.Width * 0.96);
        double targetHeight = Math.Max(1.0, bounds.Height * 1.16);

        double low = minSize;
        double high = maxSize;

        for (int i = 0; i < 18; i++)
        {
            double mid = (low + high) * 0.5;
            Size measured = MeasureClockText(text, mid, overlayScale);

            if (measured.Width <= targetWidth && measured.Height <= targetHeight)
                low = mid;
            else
                high = mid;
        }

        return low;
    }

    private Size MeasureClockText(string text, double fontSize, double overlayScale)
    {
        var probe = new TextBlock
        {
            Text = text,
            FontFamily = ClockText.FontFamily ?? SafeFallbackFontFamily,
            FontWeight = ClockText.FontWeight,
            FontStyle = ClockText.FontStyle,
            FontStretch = ClockText.FontStretch,
            FontSize = fontSize,
            LineHeight = fontSize,
            LetterSpacing = 1.5 * overlayScale,
            TextWrapping = Avalonia.Media.TextWrapping.NoWrap
        };

        probe.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return probe.DesiredSize;
    }

    private static double EdgeInsetAtY(double topInset, double bottomInset, double top, double bottom, double y)
    {
        double t = Math.Clamp((y - top) / Math.Max(1.0, bottom - top), 0.0, 1.0);
        return topInset + (bottomInset - topInset) * t;
    }

    private static Color BoostColor(Color color, double factor)
    {
        static byte Clamp(double value) => (byte)Math.Clamp(Math.Round(value), 0, 255);
        return Color.FromRgb(Clamp(color.R * factor), Clamp(color.G * factor), Clamp(color.B * factor));
    }

    private void ApplyCooldownState()
    {
        bool active = CooldownVisualStateResolver.TryGetFresh(
            out double progress,
            out double remainingSeconds,
            out double totalSeconds);

        CooldownProgressVisual.Progress = active ? progress : 0.0;
        CooldownProgressVisual.IsCountdownActive = active;
        CooldownProgressVisual.RemainingSeconds = remainingSeconds;
        CooldownProgressVisual.TotalSeconds = totalSeconds;
        CooldownProgressVisual.InvalidateVisual();
    }

    private void UpdateDirectXLeds()
    {
        if (!_settings.ModuleIndicatorEnabled)
        {
            _directXLeds.Hide();
            return;
        }

        double scale = Math.Max(0.01, RenderScaling);
        int x = Position.X + (int)Math.Round(_clockBodyLeft * scale);
        int y = Position.Y;
        int width = Math.Max(1, (int)Math.Round(_clockBodyWidth * scale));
        int height = Math.Max(1, (int)Math.Round(_clockBodyHeight * scale));
        _directXLeds.Update(
            x,
            y,
            width,
            height,
            ModuleStatusVisualState.Snapshot(),
            _settings.HideFromCapture);
    }

    private static FontFamily SafeFallbackFontFamily
        => new FontFamily("DSEG7 Classic, DSEG7Classic, DS-Digital, Digital-7, Quartz, OCR A Extended, Eurostile, Microgramma, Bahnschrift SemiCondensed, Cascadia Mono, Consolas");

    private FontFamily ResolveClockFontFamily()
    {
        string? selectedFont = _settings.ClockFontFile;
        if (string.Equals(_cachedClockFontFile, selectedFont, StringComparison.OrdinalIgnoreCase) && _cachedClockFontFamily is not null)
            return _cachedClockFontFamily;

        _cachedClockFontFile = selectedFont;

        if (!string.IsNullOrWhiteSpace(selectedFont) && File.Exists(selectedFont))
        {
            try
            {
                string? familyName = TryReadFontFamilyName(selectedFont);
                if (!string.IsNullOrWhiteSpace(familyName))
                {
                    // Font trong Assets/Fonts/Clock được embed bằng AvaloniaResource.
                    // Đây là cách Avalonia resolve font custom ổn định nhất.
                    _cachedClockFontFamily = new FontFamily($"avares://LQAUTO/Assets/Fonts/Clock#{familyName}");
                    return _cachedClockFontFamily;
                }
            }
            catch
            {
                // fallback below
            }
        }

        _cachedClockFontFamily = SafeFallbackFontFamily;
        return _cachedClockFontFamily;
    }

    private static string? TryReadFontFamilyName(string fontPath)
    {
        try
        {
            byte[] data = File.ReadAllBytes(fontPath);
            if (data.Length < 12)
                return null;

            ushort numTables = ReadUInt16BE(data, 4);
            int tableDir = 12;
            int nameOffset = -1;
            int nameLength = 0;

            for (int i = 0; i < numTables; i++)
            {
                int off = tableDir + i * 16;
                if (off + 16 > data.Length)
                    return null;

                string tag = System.Text.Encoding.ASCII.GetString(data, off, 4);
                if (tag == "name")
                {
                    nameOffset = (int)ReadUInt32BE(data, off + 8);
                    nameLength = (int)ReadUInt32BE(data, off + 12);
                    break;
                }
            }

            if (nameOffset < 0 || nameOffset + nameLength > data.Length || nameOffset + 6 > data.Length)
                return null;

            ushort count = ReadUInt16BE(data, nameOffset + 2);
            ushort stringOffset = ReadUInt16BE(data, nameOffset + 4);

            string? englishFamily = null;
            string? anyFamily = null;
            string? englishFullName = null;
            string? anyFullName = null;

            for (int i = 0; i < count; i++)
            {
                int rec = nameOffset + 6 + i * 12;
                if (rec + 12 > data.Length)
                    break;

                ushort platformId = ReadUInt16BE(data, rec);
                ushort languageId = ReadUInt16BE(data, rec + 4);
                ushort nameId = ReadUInt16BE(data, rec + 6);
                ushort length = ReadUInt16BE(data, rec + 8);
                ushort offset = ReadUInt16BE(data, rec + 10);

                if (nameId != 1 && nameId != 4)
                    continue;

                int strPos = nameOffset + stringOffset + offset;
                if (strPos < 0 || strPos + length > data.Length)
                    continue;

                string value = DecodeNameString(data, strPos, length, platformId)?.Trim() ?? string.Empty;
                if (string.IsNullOrWhiteSpace(value))
                    continue;

                bool english = languageId == 0x0409 || languageId == 0x0000;
                if (nameId == 1)
                {
                    anyFamily ??= value;
                    if (english)
                        englishFamily ??= value;
                }
                else if (nameId == 4)
                {
                    anyFullName ??= value;
                    if (english)
                        englishFullName ??= value;
                }
            }

            return englishFamily ?? anyFamily ?? englishFullName ?? anyFullName;
        }
        catch
        {
            return null;
        }
    }

    private static string? DecodeNameString(byte[] data, int offset, int length, ushort platformId)
    {
        try
        {
            if (platformId == 0 || platformId == 3)
                return System.Text.Encoding.BigEndianUnicode.GetString(data, offset, length);

            return System.Text.Encoding.UTF8.GetString(data, offset, length);
        }
        catch
        {
            return null;
        }
    }

    private static ushort ReadUInt16BE(byte[] data, int offset)
    {
        return (ushort)((data[offset] << 8) | data[offset + 1]);
    }

    private static uint ReadUInt32BE(byte[] data, int offset)
    {
        return ((uint)data[offset] << 24)
             | ((uint)data[offset + 1] << 16)
             | ((uint)data[offset + 2] << 8)
             | data[offset + 3];
    }

    private void ApplyPresetGeometry()
    {
        PixelRect area = GetWorkingArea();
        const int topMargin = 0;

        bool alertActiveForLayout = OverlayHubService.OverlaysEnabled
            && OverlayHubService.CanhBaoAlertOverlayEnabled
            && AlertVisualState.TryGetFresh(out _, out _);
        double x = alertActiveForLayout ? area.X : area.X + (area.Width - Width) / 2;
        double y = area.Y + topMargin;

        PixelPoint nextPosition = new((int)Math.Round(x), (int)Math.Round(y));
        if (_lastPosition != nextPosition)
        {
            Position = nextPosition;
            _lastPosition = nextPosition;
        }

        OverlayClockLayoutState.Update(
            new PixelPoint((int)Math.Round(nextPosition.X + _clockBodyLeft), nextPosition.Y),
            _clockBodyWidth,
            _clockBodyHeight);
    }

    private PixelRect GetWorkingArea()
    {
        try
        {
            return OverlayWindowHelper.GetFiveMClientAreaOrPrimary();
        }
        catch { }
        return new PixelRect(0, 0, 1920, 1080);
    }

    private void EnableClickThrough()
    {
        OverlayWindowHelper.MakeNonActivatingOverlay(this, clickThrough: true);
    }

    private void ApplyDisplayAffinity()
    {
        OverlayWindowHelper.SetDisplayAffinity(this, _settings.HideFromCapture);
    }

    private static string ToVietnameseDay(DayOfWeek day)
    {
        return day switch
        {
            DayOfWeek.Monday => "Thứ 2",
            DayOfWeek.Tuesday => "Thứ 3",
            DayOfWeek.Wednesday => "Thứ 4",
            DayOfWeek.Thursday => "Thứ 5",
            DayOfWeek.Friday => "Thứ 6",
            DayOfWeek.Saturday => "Thứ 7",
            DayOfWeek.Sunday => "Chủ nhật",
            _ => ""
        };
    }

}


public sealed class RuaDaCooldownBar : Control
{
    public double Progress { get; set; }
    public bool IsCountdownActive { get; set; }
    public double RemainingSeconds { get; set; }
    public double TotalSeconds { get; set; }

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        if (!IsCountdownActive || Progress <= 0.0 || Bounds.Width <= 1 || Bounds.Height <= 1)
            return;

        double w = Bounds.Width;
        double h = Bounds.Height;
        double progress = Math.Clamp(Progress, 0.0, 1.0);

        // Inner fill derived from COOLDOWN BG's source alpha bounds
        // (x=436..1735, y=501..560 on the 2172x579 canvas).
        double left = w * 0.2115;
        double right = w * 0.7885;
        double top = h * 0.886;
        double bottom = h * 0.946;
        double fullWidth = Math.Max(1.0, right - left);
        double fillRight = left + fullWidth * progress;
        double barHeight = Math.Max(1.0, bottom - top);
        double chamfer = Math.Min(barHeight * 0.42, fullWidth * 0.015);

        Color accent = Color.FromRgb(255, 176, 22);
        Color hot = Color.FromRgb(255, 235, 120);

        using (context.PushClip(new Rect(left - chamfer * 2, top - barHeight, fullWidth + chamfer * 4, barHeight * 3)))
        {
            // Soft bloom is made from concentric alpha layers so it remains aligned
            // with the image HUD at every scale.
            context.DrawGeometry(
                new SolidColorBrush(Color.FromArgb(28, accent.R, accent.G, accent.B)),
                null,
                CreateFillGeometry(left - chamfer, fillRight + chamfer, top - barHeight * 0.55, bottom + barHeight * 0.55, chamfer * 1.5));
            context.DrawGeometry(
                new SolidColorBrush(Color.FromArgb(58, accent.R, accent.G, accent.B)),
                null,
                CreateFillGeometry(left - chamfer * 0.5, fillRight + chamfer * 0.5, top - barHeight * 0.22, bottom + barHeight * 0.22, chamfer));
            context.DrawGeometry(
                new SolidColorBrush(accent),
                null,
                CreateFillGeometry(left, fillRight, top, bottom, chamfer));

            double coreTop = top + barHeight * 0.24;
            double coreBottom = bottom - barHeight * 0.24;
            context.DrawGeometry(
                new SolidColorBrush(Color.FromArgb(205, hot.R, hot.G, hot.B)),
                null,
                CreateFillGeometry(left + chamfer * 0.55, Math.Max(left + chamfer, fillRight - chamfer * 0.35), coreTop, coreBottom, chamfer * 0.45));
        }
    }

    private static StreamGeometry CreateFillGeometry(
        double left,
        double right,
        double top,
        double bottom,
        double chamfer)
    {
        right = Math.Max(left + 0.5, right);
        chamfer = Math.Clamp(chamfer, 0.0, Math.Min((right - left) * 0.45, (bottom - top) * 0.45));

        StreamGeometry geometry = new();
        using StreamGeometryContext path = geometry.Open();
        path.BeginFigure(new Point(left + chamfer, top), true);
        path.LineTo(new Point(right - chamfer, top));
        path.LineTo(new Point(right, top + chamfer));
        path.LineTo(new Point(right, bottom - chamfer));
        path.LineTo(new Point(right - chamfer, bottom));
        path.LineTo(new Point(left + chamfer, bottom));
        path.LineTo(new Point(left, bottom - chamfer));
        path.LineTo(new Point(left, top + chamfer));
        path.EndFigure(true);
        return geometry;
    }
}


public sealed class ClockAlertWingsFrame : Control
{
    public double ClockLeft { get; set; }
    public double ClockWidth { get; set; } = 500;
    public double ClockHeight { get; set; } = 106;
    public bool ClockSleevesEnabled { get; set; } = true;

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        if (!OverlayHubService.CanhBaoAlertOverlayEnabled || !AlertVisualState.TryGetFresh(out Color alertColor, out double alertPulse))
            return;

        double w = Bounds.Width;
        double h = Bounds.Height;
        if (w <= 1 || h <= 1)
            return;

        // Full-screen warning is an edge-light wash only. No geometric screen frame
        // and no four pairs of mechanical wings are drawn anymore.
        Color hot = Boost(alertColor, 1.05 + alertPulse * 0.34);
        byte edgeAlpha = (byte)Math.Clamp(Math.Round(118 + alertPulse * 92), 0, 230);
        byte midAlpha = (byte)Math.Clamp(Math.Round(48 + alertPulse * 58), 0, 128);
        double horizontalDepth = Math.Clamp(w * 0.115, 110.0, 280.0);
        double verticalDepth = Math.Clamp(h * 0.145, 90.0, 220.0);

        LinearGradientBrush topLight = CreateEdgeLight(
            new RelativePoint(0.5, 0.0, RelativeUnit.Relative),
            new RelativePoint(0.5, 1.0, RelativeUnit.Relative),
            hot, edgeAlpha, midAlpha);
        LinearGradientBrush bottomLight = CreateEdgeLight(
            new RelativePoint(0.5, 1.0, RelativeUnit.Relative),
            new RelativePoint(0.5, 0.0, RelativeUnit.Relative),
            hot, edgeAlpha, midAlpha);
        LinearGradientBrush leftLight = CreateEdgeLight(
            new RelativePoint(0.0, 0.5, RelativeUnit.Relative),
            new RelativePoint(1.0, 0.5, RelativeUnit.Relative),
            hot, edgeAlpha, midAlpha);
        LinearGradientBrush rightLight = CreateEdgeLight(
            new RelativePoint(1.0, 0.5, RelativeUnit.Relative),
            new RelativePoint(0.0, 0.5, RelativeUnit.Relative),
            hot, edgeAlpha, midAlpha);

        context.DrawRectangle(topLight, null, new Rect(0, 0, w, verticalDepth));
        context.DrawRectangle(bottomLight, null, new Rect(0, h - verticalDepth, w, verticalDepth));
        context.DrawRectangle(leftLight, null, new Rect(0, 0, horizontalDepth, h));
        context.DrawRectangle(rightLight, null, new Rect(w - horizontalDepth, 0, horizontalDepth, h));
    }

    private static LinearGradientBrush CreateEdgeLight(
        RelativePoint start,
        RelativePoint end,
        Color color,
        byte edgeAlpha,
        byte midAlpha)
    {
        return new LinearGradientBrush
        {
            StartPoint = start,
            EndPoint = end,
            GradientStops =
            {
                new GradientStop(Color.FromArgb(edgeAlpha, color.R, color.G, color.B), 0.0),
                new GradientStop(Color.FromArgb(midAlpha, color.R, color.G, color.B), 0.28),
                new GradientStop(Color.FromArgb((byte)(midAlpha * 0.32), color.R, color.G, color.B), 0.62),
                new GradientStop(Color.FromArgb(0, color.R, color.G, color.B), 1.0)
            }
        };
    }

    private static void DrawClockOwnedScreenFrame(DrawingContext context, double w, double h, LocalClockDock dock, Pen glowPen, Pen outerPen, Pen innerPen)
    {
        if (w < 300 || h < 220)
            return;

        double clockHeight = Math.Max(1.0, dock.Bottom - dock.Top);
        double margin = Math.Clamp(clockHeight * 0.028, 2.0, 5.0);
        double top = dock.Top;
        double bottom = h - margin;
        double left = margin;
        double right = w - margin;
        double chamfer = Math.Clamp(Math.Min(w, h) * 0.040, 34.0, 82.0);
        double innerInset = Math.Clamp(clockHeight * 0.115, 10.0, 17.0);

        // This is the only full-screen alert frame now. It is drawn by the clock overlay
        // and shares the clock top rail, so there is no separate overlay fighting the
        // trapezoid edge or leaving a seam above the clock.
        var outer = CreateScreenFrame(left, right, top, bottom, chamfer);
        var inner = CreateScreenFrame(left + innerInset, right - innerInset, top + innerInset * 0.20, bottom - innerInset, Math.Max(14.0, chamfer - innerInset * 0.65));
        context.DrawGeometry(null, glowPen, outer);
        context.DrawGeometry(null, outerPen, outer);
        context.DrawGeometry(null, innerPen, inner);

        DrawScreenCornerTriCaps(context, left, right, top, bottom, chamfer, outerPen.Brush ?? Brushes.Transparent, glowPen, outerPen, innerPen);
    }

    private static void DrawScreenCornerTriCaps(DrawingContext context, double left, double right, double top, double bottom, double chamfer, IBrush fillBrush, Pen glowPen, Pen outerPen, Pen hairPen)
    {
        double cap = Math.Clamp(chamfer * 0.92, 30.0, 78.0);
        double l = Math.Max(0.0, left - 1.0);
        double t = Math.Max(0.0, top - 1.0);
        double r = right + 1.0;
        double b = bottom + 1.0;

        IBrush softFill = fillBrush;
        if (outerPen.Brush is ISolidColorBrush solid)
            softFill = new SolidColorBrush(WithAlpha(solid.Color, 54));

        DrawScreenCornerTriCap(context, new Point(l, t), new Point(l + cap, t), new Point(l, t + cap), softFill, glowPen, outerPen, hairPen, flipX: false, flipY: false);
        DrawScreenCornerTriCap(context, new Point(r, t), new Point(r - cap, t), new Point(r, t + cap), softFill, glowPen, outerPen, hairPen, flipX: true, flipY: false);
        DrawScreenCornerTriCap(context, new Point(l, b), new Point(l + cap, b), new Point(l, b - cap), softFill, glowPen, outerPen, hairPen, flipX: false, flipY: true);
        DrawScreenCornerTriCap(context, new Point(r, b), new Point(r - cap, b), new Point(r, b - cap), softFill, glowPen, outerPen, hairPen, flipX: true, flipY: true);
    }

    private static void DrawScreenCornerTriCap(DrawingContext context, Point corner, Point xLeg, Point yLeg, IBrush fillBrush, Pen glowPen, Pen outerPen, Pen hairPen, bool flipX, bool flipY)
    {
        var capGeometry = CreatePolygon(corner, xLeg, yLeg);
        context.DrawGeometry(null, glowPen, capGeometry);
        context.DrawGeometry(fillBrush, outerPen, capGeometry);

        double sx = flipX ? -1.0 : 1.0;
        double sy = flipY ? -1.0 : 1.0;
        double cap = Math.Abs(xLeg.X - corner.X);
        double inset = Math.Clamp(cap * 0.16, 6.0, 12.0);
        double shortRun = Math.Clamp(cap * 0.32, 13.0, 25.0);
        double longRun = Math.Clamp(cap * 0.58, 23.0, 44.0);

        var notch = CreatePolygon(
            new Point(corner.X + sx * inset, corner.Y + sy * (inset * 0.34)),
            new Point(corner.X + sx * (inset + shortRun), corner.Y + sy * (inset * 0.34)),
            new Point(corner.X + sx * (inset * 0.34), corner.Y + sy * (inset + shortRun))
        );
        context.DrawGeometry(null, hairPen, notch);

        context.DrawLine(hairPen, new Point(corner.X + sx * (inset * 1.15), corner.Y + sy * (inset + longRun)), new Point(corner.X + sx * (inset + longRun), corner.Y + sy * (inset * 1.15)));
        context.DrawLine(hairPen, new Point(corner.X + sx * (cap * 0.58), corner.Y + sy * (inset * 0.72)), new Point(corner.X + sx * (cap * 0.78), corner.Y + sy * (inset * 0.72)));
        context.DrawLine(hairPen, new Point(corner.X + sx * (inset * 0.72), corner.Y + sy * (cap * 0.58)), new Point(corner.X + sx * (inset * 0.72), corner.Y + sy * (cap * 0.78)));
    }

    private static StreamGeometry CreateScreenFrame(double left, double right, double top, double bottom, double chamfer)
    {
        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            ctx.BeginFigure(new Point(left + chamfer, top), isFilled: false);
            ctx.LineTo(new Point(right - chamfer, top));
            ctx.LineTo(new Point(right, top + chamfer));
            ctx.LineTo(new Point(right, bottom - chamfer));
            ctx.LineTo(new Point(right - chamfer, bottom));
            ctx.LineTo(new Point(left + chamfer, bottom));
            ctx.LineTo(new Point(left, bottom - chamfer));
            ctx.LineTo(new Point(left, top + chamfer));
            ctx.EndFigure(isClosed: true);
        }
        return geometry;
    }

    private static void DrawClockRailSleeves(DrawingContext context, LocalClockDock dock, IBrush fillBrush, Pen borderPen, Pen seamPen, double totalWidth)
    {
        double clockWidth = Math.Max(1.0, dock.Right - dock.Left);
        double clockHeight = Math.Max(1.0, dock.Bottom - dock.Top);

        double barHeight = Math.Clamp(clockHeight * 0.058, 5.4, 8.2);
        double barGapY = Math.Clamp(clockHeight * 0.040, 3.6, 5.8);
        double edgeGap = Math.Clamp(clockWidth * 0.012, 4.0, 8.0);

        // 4 tầng cánh mỗi bên: giữ hình thoi/parallelogram gốc, chỉ nhân thêm tầng ngoài.
        // Tầng sau ngắn hơn và nằm thấp hơn một chút để ra đúng cảm giác tactical/mecha,
        // nhưng vẫn nằm trong overlay đồng hồ và chỉ hiện khi cảnh báo active.
        double leftRoom = Math.Max(0.0, dock.Left - 4.0);
        double rightRoom = Math.Max(0.0, totalWidth - dock.Right - 4.0);
        double maxLen = Math.Clamp(clockWidth * 0.235, 88.0, 148.0);
        maxLen = Math.Min(maxLen, Math.Max(22.0, Math.Min(leftRoom, rightRoom) - edgeGap));

        double firstY = dock.Top + Math.Clamp(clockHeight * 0.205, 16.0, 25.0);
        double[] lengthMul = { 1.00, 0.78, 0.58, 0.40 };
        double[] heightMul = { 1.00, 0.96, 0.90, 0.84 };
        double[] gapMul = { 1.00, 1.10, 1.20, 1.30 };

        for (int i = 0; i < lengthMul.Length; i++)
        {
            double y = firstY + i * (barHeight + barGapY);
            double h = barHeight * heightMul[i];
            double len = Math.Max(18.0, maxLen * lengthMul[i]);
            double gap = edgeGap * gapMul[i];

            DrawClockSideDiamondSlat(context, dock, y, h, len, gap, left: true, fillBrush, borderPen, seamPen);
            DrawClockSideDiamondSlat(context, dock, y, h, len, gap, left: false, fillBrush, borderPen, seamPen);
        }
    }

    private static void DrawClockSideDiamondSlat(DrawingContext context, LocalClockDock dock, double y, double height, double length, double edgeGap, bool left, IBrush fillBrush, Pen borderPen, Pen seamPen)
    {
        double y0 = y;
        double y1 = y + height;
        double x0 = ClockSideXAtY(dock, y0, left);
        double x1 = ClockSideXAtY(dock, y1, left);

        Point[] pts;
        if (left)
        {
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

        context.DrawGeometry(fillBrush, borderPen, CreatePolygon(pts));

        double seamInset = Math.Clamp(height * 0.34, 2.0, 4.0);
        double seamY0 = y0 + height * 0.38;
        double seamY1 = y0 + height * 0.62;
        if (left)
        {
            double seamRight0 = ClockSideXAtY(dock, seamY0, true) - edgeGap - seamInset;
            double seamRight1 = ClockSideXAtY(dock, seamY1, true) - edgeGap - seamInset;
            DrawLine(context, seamPen, seamRight0 - length + seamInset * 1.8, seamY0, seamRight1 - seamInset, seamY1);
        }
        else
        {
            double seamLeft0 = ClockSideXAtY(dock, seamY0, false) + edgeGap + seamInset;
            double seamLeft1 = ClockSideXAtY(dock, seamY1, false) + edgeGap + seamInset;
            DrawLine(context, seamPen, seamLeft0 + seamInset, seamY0, seamLeft1 + length - seamInset * 1.8, seamY1);
        }
    }

    private static double ClockSideXAtY(LocalClockDock dock, double y, bool left)
    {
        double clockWidth = Math.Max(1.0, dock.Right - dock.Left);
        double clockHeight = Math.Max(1.0, dock.Bottom - dock.Top);
        double frameTop = dock.Top + Math.Clamp(clockHeight * 0.022, 1.2, 4.0);
        double frameBottom = dock.Bottom - Math.Clamp(clockHeight * 0.028, 1.5, 4.5);
        double topInset = Math.Clamp(clockWidth * 0.018, 4.0, 16.0);
        double bottomInset = Math.Clamp(clockWidth * 0.205, 42.0, 154.0);
        double t = Math.Clamp((y - frameTop) / Math.Max(1.0, frameBottom - frameTop), 0.0, 1.0);
        double inset = Lerp(topInset, bottomInset, t);
        return left ? dock.Left + inset : dock.Right - inset;
    }

    private static StreamGeometry CreatePolygon(params Point[] points)
    {
        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            ctx.BeginFigure(points[0], isFilled: true);
            for (int i = 1; i < points.Length; i++)
                ctx.LineTo(points[i]);
            ctx.EndFigure(isClosed: true);
        }
        return geometry;
    }

    private static void DrawLine(DrawingContext context, Pen pen, double x1, double y1, double x2, double y2)
        => context.DrawLine(pen, new Point(x1, y1), new Point(x2, y2));

    private static double Lerp(double a, double b, double t) => a + (b - a) * Math.Clamp(t, 0.0, 1.0);

    private static Color Boost(Color color, double factor)
    {
        static byte Clamp(double value) => (byte)Math.Clamp(Math.Round(value), 0, 255);
        return Color.FromRgb(Clamp(color.R * factor), Clamp(color.G * factor), Clamp(color.B * factor));
    }

    private static Color WithAlpha(Color color, byte alpha) => Color.FromArgb(alpha, color.R, color.G, color.B);

    private readonly record struct LocalClockDock(double Left, double Right, double Top, double Bottom);
}

public sealed class MilitaryClockFrame : Control
{
    // Same neutral blue-gray tactical HUD palette as CẢNH BÁO overlay.
    private static readonly Color Primary = Color.FromRgb(54, 69, 82);
    private static readonly Color Secondary = Color.FromRgb(25, 33, 40);
    private static readonly Color Dim = Color.FromRgb(14, 20, 24);

    public string OpacityLevel { get; set; } = "Solid";
    public double BackgroundOpacity { get; set; } = 1.0;
    public bool ClockShellEnabled { get; set; } = true;
    public bool RuaDaTimingEnabled { get; set; } = true;
    public bool AlertFrameEnabled { get; set; } = true;
    public bool ModuleIndicatorEnabled { get; set; } = true;

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        double w = Bounds.Width;
        double h = Bounds.Height;
        if (w < 160 || h < 52) return;

        double u = Math.Min(w / 500.0, h / 106.0);
        double bgOpacity = Math.Clamp(BackgroundOpacity, 0.0, 1.0);

        byte fillAlpha = (byte)Math.Round(242 * bgOpacity);
        byte innerFillAlpha = (byte)Math.Round(164 * bgOpacity);

        Color alertColor = Colors.Cyan;
        double alertPulse = 0.0;
        bool alertActive = AlertFrameEnabled && AlertVisualState.TryGetFresh(out alertColor, out alertPulse);
        Color activePrimary = alertActive ? Boost(alertColor, 1.0 + alertPulse * 0.42) : Primary;
        Color activeSecondary = alertActive ? Boost(alertColor, 0.62 + alertPulse * 0.18) : Secondary;
        Color activeDim = alertActive ? Boost(alertColor, 0.36 + alertPulse * 0.12) : Dim;

        var fill = new SolidColorBrush(Color.FromArgb(fillAlpha, 2, 7, 5));
        var innerFill = new SolidColorBrush(Color.FromArgb(innerFillAlpha, 7, 15, 11));
        var primary = new SolidColorBrush(Color.FromArgb(252, activePrimary.R, activePrimary.G, activePrimary.B));
        var primarySoft = new SolidColorBrush(Color.FromArgb((byte)(alertActive ? 220 : 186), activePrimary.R, activePrimary.G, activePrimary.B));
        var secondary = new SolidColorBrush(Color.FromArgb((byte)(alertActive ? 196 : 172), activeSecondary.R, activeSecondary.G, activeSecondary.B));
        var secondarySoft = new SolidColorBrush(Color.FromArgb((byte)(alertActive ? 142 : 116), activeSecondary.R, activeSecondary.G, activeSecondary.B));
        var dim = new SolidColorBrush(Color.FromArgb((byte)(alertActive ? 116 : 94), activeDim.R, activeDim.G, activeDim.B));
        var hair = new SolidColorBrush(Color.FromArgb((byte)(alertActive ? 178 : 136), activePrimary.R, activePrimary.G, activePrimary.B));
        var shadow = new SolidColorBrush(Color.FromArgb((byte)Math.Round(88 * bgOpacity), 0, 0, 0));

        // When an alert is active, thicken the clock outer shell to the same visual
        // weight as the full-screen alert rail so the top edge merges cleanly into it.
        double strokeOuter = alertActive
            ? Math.Clamp(h * 0.056, 4.8, 7.2) + alertPulse * 1.4
            : Math.Clamp(h * 0.040, 2.4, 5.4);
        double strokeMid = Math.Clamp(h * 0.018, 1.05, 2.35) + (alertActive ? alertPulse * 0.45 : 0.0);
        double strokeThin = Math.Clamp(h * 0.010, 0.65, 1.35);
        double strokeHair = Math.Clamp(h * 0.008, 0.55, 1.05);

        var outerPen = new Pen(primary, strokeOuter);
        var midPen = new Pen(primarySoft, strokeMid);
        var innerPen = new Pen(secondary, strokeThin);
        var dimPen = new Pen(dim, strokeHair);
        var hairPen = new Pen(hair, strokeHair);
        var shadowPen = new Pen(shadow, Math.Clamp(h * 0.050, 2.2, 6.0));
        var alertGlowPen = alertActive
            ? new Pen(new SolidColorBrush(Color.FromArgb((byte)Math.Clamp(22 + alertPulse * 68, 0, 115), activePrimary.R, activePrimary.G, activePrimary.B)), Math.Clamp(h * 0.090, 6.0, 20.0) + alertPulse * 4.5)
            : null;

        double top = 0.0;
        double bottom = h - Math.Clamp(h * 0.028, 1.5, 4.5);
        double center = w * 0.5;
        double topInset = Math.Clamp(w * 0.018, 4 * u, 16 * u);
        double bottomInset = Math.Clamp(w * 0.205, 42 * u, 154 * u);

        // Lower service bay: wider but flatter.  The old edit only stretched the notch,
        // leaving the shoulder plates/inner rails/timer at the old positions, so the
        // bottom edge looked patched-on.  These three values are now the shared source
        // for the outer shell, inner shell, decor rails, and Rửa Đá timing bar.
        double bayDepth = Math.Clamp(h * 0.170, 12 * u, 23 * u);
        double bayHalf = Math.Clamp(w * 0.265, 96 * u, 214 * u);
        double sideSlope = (bottomInset - topInset) / Math.Max(1.0, bottom - top);
        double bayMouth = Math.Clamp(
            bayHalf - bayDepth * sideSlope,
            bayHalf * 0.62,
            bayHalf * 0.94);
        double notchHalf = bayHalf;
        double notchMouth = bayMouth;
        double notchDepth = bayDepth;

        bool bodyEnabled = ClockShellEnabled || alertActive;
        if (!bodyEnabled)
        {
            if (ModuleIndicatorEnabled)
                DrawModuleStatusTopBay(context, w, h, top, bottom, topInset, bottomInset, center, primary, secondarySoft, dimPen, u);
            if (RuaDaTimingEnabled)
                DrawRuaDaTimingBar(context, w, h, center, bottom, notchHalf, notchMouth, notchDepth, primary, secondary, hairPen, dimPen, u);

            return;
        }

        double topBayDepth = Math.Clamp(h * 0.118, 8.0 * u, 15.5 * u);
        double topBayHalf = Math.Clamp(w * 0.155, 58.0 * u, 120.0 * u);
        double topBayMouth = Math.Clamp(
            topBayHalf - topBayDepth * sideSlope,
            topBayHalf * 0.70,
            topBayHalf * 0.92);

        var outerBody = CreateDoubleNotchedTrapezoid(
            w,
            topInset,
            bottomInset,
            top,
            bottom,
            notchHalf,
            notchMouth,
            notchDepth,
            topBayHalf,
            topBayMouth,
            topBayDepth);
        if (alertGlowPen is not null)
        {
            context.DrawGeometry(null, alertGlowPen, outerBody);
        }
        context.DrawGeometry(fill, outerPen, outerBody);

        double innerTop = top + Math.Clamp(h * 0.205, 12 * u, 24 * u);
        double innerBottom = bottom - Math.Clamp(h * 0.245, 14 * u, 29 * u);
        double innerPad = Math.Clamp(w * 0.050, 14 * u, 34 * u);
        double innerTopInset = EdgeInsetAtY(topInset, bottomInset, top, bottom, innerTop) + innerPad;
        double innerBottomInset = EdgeInsetAtY(topInset, bottomInset, top, bottom, innerBottom) + innerPad;
        double innerNotchHalf = Math.Clamp(notchHalf * 0.58, 36 * u, 118 * u);
        DrawInnerMechaCore(context, w, h, innerTop, innerBottom, innerTopInset, innerBottomInset, center, innerNotchHalf, innerFill, innerPen, primarySoft, secondarySoft, hairPen, dimPen, u);
        if (ModuleIndicatorEnabled)
            DrawModuleStatusTopBay(context, w, h, top, bottom, topInset, bottomInset, center, primary, secondarySoft, dimPen, u);

        if (RuaDaTimingEnabled)
            DrawRuaDaTimingBar(context, w, h, center, bottom, notchHalf, notchMouth, notchDepth, primary, secondary, hairPen, dimPen, u);
    }

    private static void DrawModuleStatusTopBay(
        DrawingContext context,
        double w,
        double h,
        double top,
        double bottom,
        double topInset,
        double bottomInset,
        double center,
        IBrush activeFrameBrush,
        IBrush softFrameBrush,
        Pen dimPen,
        double u)
    {
        double sideSlope = (bottomInset - topInset) / Math.Max(1.0, bottom - top);
        double bayEdgeTop = top;
        double bayDepth = Math.Clamp(h * 0.118, 8.0 * u, 15.5 * u);
        double bayEdgeBottom = bayEdgeTop + bayDepth;
        double bayEdgeTopHalf = Math.Clamp(w * 0.155, 58.0 * u, 120.0 * u);
        double bayEdgeBottomHalf = Math.Clamp(
            bayEdgeTopHalf - bayDepth * sideSlope,
            bayEdgeTopHalf * 0.70,
            bayEdgeTopHalf * 0.92);
        double bayInset = Math.Clamp(1.2 * u, 0.8, 2.1);
        double bayTop = bayEdgeTop;
        double bayBottom = bayEdgeBottom - Math.Clamp(1.2 * u, 0.8, 2.2);
        double bayTopHalf = Math.Max(1.0, HalfAtY(bayEdgeTopHalf, bayEdgeBottomHalf, bayEdgeTop, bayEdgeBottom, bayTop));
        double bayBottomHalf = Math.Max(1.0, HalfAtY(bayEdgeTopHalf, bayEdgeBottomHalf, bayEdgeTop, bayEdgeBottom, bayBottom) - bayInset);

        var shade = new SolidColorBrush(Color.FromArgb(154, 0, 0, 0));
        var fill = new SolidColorBrush(Color.FromArgb(178, 0, 8, 10));
        var lipPen = new Pen(activeFrameBrush, Math.Clamp(0.62 * u, 0.50, 1.05));
        var innerPen = new Pen(softFrameBrush, Math.Clamp(0.48 * u, 0.38, 0.86));
        double shadowOffset = Math.Clamp(1.0 * u, 0.7, 1.7);

        context.DrawGeometry(shade, null, CreateTrapezoid(center, bayTop + shadowOffset, bayBottom + shadowOffset, bayTopHalf, bayBottomHalf));
        var bay = CreateTrapezoid(center, bayTop, bayBottom, bayTopHalf, bayBottomHalf);
        context.DrawGeometry(fill, null, bay);
        DrawLine(context, lipPen, center - bayTopHalf + 7.0 * u, bayTop + 0.5 * u, center + bayTopHalf - 7.0 * u, bayTop + 0.5 * u);
        DrawLine(context, innerPen, center - bayBottomHalf + 8.5 * u, bayBottom - 1.3 * u, center + bayBottomHalf - 8.5 * u, bayBottom - 1.3 * u);

        bool[] states = ModuleStatusVisualState.Snapshot();
        Color[] colors =
        [
            Color.FromRgb(214, 197, 47),
            Color.FromRgb(56, 189, 248),
            Color.FromRgb(168, 85, 247),
            Color.FromRgb(255, 51, 76),
            Color.FromRgb(34, 197, 94),
            Color.FromRgb(249, 115, 22),
            Color.FromRgb(255, 46, 136)
        ];

        const int indicatorCount = 7;
        double dotY = Lerp(bayTop, bayBottom, 0.56);
        double dotRadius = Math.Clamp(h * 0.020, 1.7, 3.15);
        double dotHalf = Math.Max(dotRadius * (indicatorCount - 1) * 1.45, HalfAtY(bayTopHalf, bayBottomHalf, bayTop, bayBottom, dotY) - dotRadius * 3.3);
        double spacing = dotHalf * 2.0 / (indicatorCount - 1);
        var offRingPen = new Pen(new SolidColorBrush(Color.FromArgb(86, 158, 185, 190)), Math.Clamp(0.45 * u, 0.35, 0.7));

        for (int i = 0; i < indicatorCount; i++)
        {
            bool on = i < states.Length && states[i];
            Color color = colors[i];
            double x = center - dotHalf + spacing * i;

            if (on)
            {
                var outerGlow = new SolidColorBrush(Color.FromArgb(48, color.R, color.G, color.B));
                double outerGlowRadius = dotRadius * 3.15;
                context.DrawEllipse(outerGlow, null, new Rect(x - outerGlowRadius, dotY - outerGlowRadius, outerGlowRadius * 2.0, outerGlowRadius * 2.0));

                var innerGlow = new SolidColorBrush(Color.FromArgb(112, color.R, color.G, color.B));
                double innerGlowRadius = dotRadius * 1.85;
                context.DrawEllipse(innerGlow, null, new Rect(x - innerGlowRadius, dotY - innerGlowRadius, innerGlowRadius * 2.0, innerGlowRadius * 2.0));
            }

            byte fillAlpha = on ? (byte)244 : (byte)72;
            byte ringAlpha = on ? (byte)210 : (byte)92;
            var dotBrush = new SolidColorBrush(Color.FromArgb(fillAlpha, color.R, color.G, color.B));
            var ringPen = on
                ? new Pen(new SolidColorBrush(Color.FromArgb(ringAlpha, 232, 252, 255)), Math.Clamp(0.55 * u, 0.42, 0.86))
                : offRingPen;

            context.DrawEllipse(dotBrush, ringPen, new Rect(x - dotRadius, dotY - dotRadius, dotRadius * 2.0, dotRadius * 2.0));
            if (on)
            {
                var core = new SolidColorBrush(Color.FromArgb(168, 255, 255, 255));
                double coreRadius = dotRadius * 0.34;
                context.DrawEllipse(core, null, new Rect(x - coreRadius, dotY - coreRadius, coreRadius * 2.0, coreRadius * 2.0));
            }
        }
    }

    private static void DrawRuaDaTimingBar(
        DrawingContext context,
        double w,
        double h,
        double center,
        double bottom,
        double notchHalf,
        double notchMouth,
        double notchDepth,
        IBrush activeBrush,
        IBrush baseBrush,
        Pen hairPen,
        Pen dimPen,
        double u)
    {
        double safeDepth = Math.Max(6.0 * u, notchDepth);
        double bayTop = bottom - safeDepth;

        bool fresh = CooldownVisualStateResolver.TryGetFresh(out double progress, out _, out _);
        progress = fresh ? Math.Clamp(progress, 0.0, 1.0) : 0.0;

        // Timing bar uses a separate amber HUD color so it does not disappear into the
        // cyan clock frame or red alert frame. Keep the shell cyan, but make cooldown
        // readable at a glance.
        var timingTrackBrush = new SolidColorBrush(Color.FromArgb(118, 2, 13, 12));
        var timingTrackEdgeBrush = activeBrush;
        var timingEmptyBrush = new SolidColorBrush(Color.FromArgb(fresh ? (byte)72 : (byte)42, 0, 255, 255));
        var timingFillBrush = new SolidColorBrush(Color.FromRgb(255, 190, 18));
        var timingFillCoreBrush = new SolidColorBrush(Color.FromRgb(255, 224, 74));
        var timingGlowBrush = new SolidColorBrush(Color.FromArgb(210, 255, 200, 56));
        var timingSoftGlowBrush = new SolidColorBrush(Color.FromArgb(92, 255, 200, 56));

        var trackEdgePen = new Pen(timingTrackEdgeBrush, Math.Clamp(0.82 * u, 0.65, 1.25));
        var trackGlowPen = new Pen(timingSoftGlowBrush, Math.Clamp(0.75 * u, 0.55, 1.15));

        double recessTop = bayTop + Math.Clamp(2.0 * u, 1.4, 3.2);
        double recessBottom = bottom - Math.Clamp(2.4 * u, 1.8, 3.6);
        double recessHeight = Math.Max(1.0, recessBottom - recessTop);
        double notchSlope = Math.Max(0.0, (notchHalf - notchMouth) / Math.Max(1.0, notchDepth));
        double recessTopHalf = Math.Max(28.0 * u, notchMouth - Math.Clamp(5.0 * u, 3.5, 8.0));
        double recessBottomHalf = Math.Min(
            notchHalf - Math.Clamp(8.0 * u, 5.5, 12.0),
            recessTopHalf + recessHeight * notchSlope);
        var recess = CreateTrapezoid(center, recessTop, recessBottom, recessTopHalf, Math.Max(1.0, recessBottomHalf));

        var recessFill = new SolidColorBrush(Color.FromArgb(78, 0, 8, 8));
        var recessLipPen = new Pen(new SolidColorBrush(Color.FromArgb(126, 255, 190, 18)), Math.Clamp(0.65 * u, 0.50, 1.0));
        context.DrawGeometry(recessFill, null, recess);
        context.DrawGeometry(null, dimPen, recess);
        DrawLine(context, recessLipPen, center - recessTopHalf + Math.Clamp(9 * u, 6, 15), recessTop + Math.Clamp(1.4 * u, 0.9, 2.4), center + recessTopHalf - Math.Clamp(9 * u, 6, 15), recessTop + Math.Clamp(1.4 * u, 0.9, 2.4));

        double trackHeight = recessHeight * 0.50;
        double trackTop = recessTop + (recessHeight - trackHeight) * 0.50;
        double trackBottom = trackTop + trackHeight;
        double trackInset = Math.Clamp(2.2 * u, 1.6, 3.2);
        double trackTopHalf = Math.Max(1.0, HalfAtY(recessTopHalf, recessBottomHalf, recessTop, recessBottom, trackTop) - trackInset);
        double trackBottomHalf = Math.Max(1.0, HalfAtY(recessTopHalf, recessBottomHalf, recessTop, recessBottom, trackBottom) - trackInset);
        var track = CreateTrapezoid(center, trackTop, trackBottom, trackTopHalf, trackBottomHalf);
        context.DrawGeometry(timingTrackBrush, trackEdgePen, track);

        double borderInset = Math.Clamp(1.1 * u, 0.85, 1.7);
        double innerTop = trackTop + borderInset;
        double innerBottom = trackBottom - borderInset;
        double innerTopHalf = Math.Max(1.0, HalfAtY(trackTopHalf, trackBottomHalf, trackTop, trackBottom, innerTop) - borderInset);
        double innerBottomHalf = Math.Max(1.0, HalfAtY(trackTopHalf, trackBottomHalf, trackTop, trackBottom, innerBottom) - borderInset);
        var emptyRail = CreateTrapezoid(center, innerTop, innerBottom, innerTopHalf, innerBottomHalf);
        context.DrawGeometry(timingEmptyBrush, null, emptyRail);

        if (progress > 0.003 && innerBottom > innerTop)
        {
            var fillGlowPen = new Pen(timingGlowBrush, Math.Clamp(1.25 * u, 1.0, 1.95));
            var fill = CreateTrapezoidFill(center, innerTop, innerBottom, innerTopHalf, innerBottomHalf, progress);
            context.DrawGeometry(timingFillBrush, null, fill);

            double coreTop = innerTop + (innerBottom - innerTop) * 0.26;
            double coreBottom = coreTop + Math.Max(1.0, (innerBottom - innerTop) * 0.30);
            double coreTopHalf = HalfAtY(innerTopHalf, innerBottomHalf, innerTop, innerBottom, coreTop);
            double coreBottomHalf = HalfAtY(innerTopHalf, innerBottomHalf, innerTop, innerBottom, coreBottom);
            context.DrawGeometry(timingFillCoreBrush, null, CreateTrapezoidFill(center, coreTop, coreBottom, coreTopHalf, coreBottomHalf, progress));
            context.DrawGeometry(null, fillGlowPen, fill);
        }

        // Small vertical timing marks make the bar readable at a glance without adding
        // another text layer under the clock.
        int marks = 5;
        var markPen = new Pen(new SolidColorBrush(Color.FromArgb(fresh ? (byte)145 : (byte)96, 0, 0, 0)), Math.Clamp(0.9 * u, 0.7, 1.2));
        for (int i = 1; i < marks; i++)
        {
            double topHalf = innerTopHalf;
            double bottomHalf = innerBottomHalf;
            double xTop = center - topHalf + topHalf * 2.0 * i / marks;
            double xBottom = center - bottomHalf + bottomHalf * 2.0 * i / marks;
            DrawLine(context, markPen, xTop, innerTop + (innerBottom - innerTop) * 0.18, xBottom, innerTop + (innerBottom - innerTop) * 0.82);
        }

        context.DrawGeometry(null, trackGlowPen, track);
        context.DrawGeometry(null, hairPen, track);
    }


    private static void DrawAlertClockSideWings(
        DrawingContext context,
        double w,
        double h,
        double topInset,
        double bottomInset,
        double top,
        double bottom,
        IBrush fillBrush,
        IBrush seamBrush,
        Pen outerPen,
        Pen midPen,
        Pen hairPen)
    {
        double wingH = Math.Clamp(h * 0.070, 6.0, 10.0);
        double gapY = Math.Clamp(h * 0.078, 7.0, 12.0);
        double edgeGap = Math.Clamp(w * 0.012, 4.0, 8.0);
        double longLen = Math.Clamp(w * 0.210, 78.0, 128.0);

        double firstY = top + Math.Clamp(h * 0.230, 18.0, 30.0);
        double secondY = firstY + wingH + gapY;

        var borderPen = new Pen(outerPen.Brush, Math.Clamp(h * 0.014, 1.15, 2.25));
        var seamPen = new Pen(seamBrush, Math.Clamp(h * 0.008, 0.75, 1.25));

        DrawAlertClockSideDiamondSlat(context, w, topInset, bottomInset, top, bottom, firstY, wingH, longLen, edgeGap, true, fillBrush, borderPen, seamPen);
        DrawAlertClockSideDiamondSlat(context, w, topInset, bottomInset, top, bottom, firstY, wingH, longLen, edgeGap, false, fillBrush, borderPen, seamPen);
        DrawAlertClockSideDiamondSlat(context, w, topInset, bottomInset, top, bottom, secondY, wingH * 0.92, longLen * 0.64, edgeGap, true, fillBrush, borderPen, seamPen);
        DrawAlertClockSideDiamondSlat(context, w, topInset, bottomInset, top, bottom, secondY, wingH * 0.92, longLen * 0.64, edgeGap, false, fillBrush, borderPen, seamPen);
    }

    private static void DrawAlertClockSideDiamondSlat(
        DrawingContext context,
        double w,
        double topInset,
        double bottomInset,
        double top,
        double bottom,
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
        double x0 = ClockSideXAtY(w, topInset, bottomInset, top, bottom, y0, left);
        double x1 = ClockSideXAtY(w, topInset, bottomInset, top, bottom, y1, left);

        Point[] pts;
        if (left)
        {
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

        context.DrawGeometry(fillBrush, borderPen, CreatePolygon(pts));

        double seamInset = Math.Clamp(height * 0.34, 2.0, 4.0);
        double seamY = y0 + height * 0.52;
        if (left)
        {
            double seamRight = ClockSideXAtY(w, topInset, bottomInset, top, bottom, seamY, true) - edgeGap - seamInset;
            DrawLine(context, seamPen, seamRight - length + seamInset * 1.8, seamY, seamRight - seamInset, seamY);
        }
        else
        {
            double seamLeft = ClockSideXAtY(w, topInset, bottomInset, top, bottom, seamY, false) + edgeGap + seamInset;
            DrawLine(context, seamPen, seamLeft + seamInset, seamY, seamLeft + length - seamInset * 1.8, seamY);
        }
    }

    private static double ClockSideXAtY(double w, double topInset, double bottomInset, double top, double bottom, double y, bool left)
    {
        double inset = EdgeInsetAtY(topInset, bottomInset, top, bottom, y);
        return left ? inset : w - inset;
    }

    private static void DrawOuterArmorShell(
        DrawingContext context,
        double w,
        double h,
        double top,
        double bottom,
        double topInset,
        double bottomInset,
        double center,
        double notchHalf,
        double notchMouth,
        double notchDepth,
        IBrush primary,
        IBrush secondary,
        Pen dimPen,
        Pen midPen,
        Pen shadowPen)
    {
        double u = Math.Min(w / 500.0, h / 106.0);
        double capY = top + h * 0.050;
        double capH = Math.Clamp(h * 0.058, 3.2 * u, 8.5 * u);
        double leftOuter = topInset + w * 0.035;
        double rightOuter = w - leftOuter;
        double centerGap = Math.Clamp(w * 0.165, 62 * u, 118 * u);

        // Segmented armored top rail.
        DrawChamferPlate(context, primary, leftOuter, capY, w * 0.155, capH, w * 0.020, w * 0.026);
        DrawChamferPlate(context, primary, rightOuter - w * 0.155, capY, w * 0.155, capH, w * 0.026, w * 0.020);
        DrawLine(context, midPen, leftOuter + w * 0.185, capY + capH * 0.50, center - centerGap * 0.50, capY + capH * 0.50);
        DrawLine(context, midPen, center + centerGap * 0.50, capY + capH * 0.50, rightOuter - w * 0.185, capY + capH * 0.50);

        int ticks = (int)Math.Clamp(w / 78.0, 4, 11);
        double tickY = capY + capH + h * 0.030;
        double tickLen = Math.Clamp(w * 0.020, 6 * u, 14 * u);
        for (int i = 0; i < ticks; i++)
        {
            double t = i / Math.Max(1.0, ticks - 1.0);
            double lx = Lerp(leftOuter + w * 0.210, center - centerGap * 0.62, t);
            double rx = w - lx;
            DrawLine(context, dimPen, lx, tickY, lx + tickLen, tickY);
            DrawLine(context, dimPen, rx - tickLen, tickY, rx, tickY);
        }

        // Outer side armor follows the trapezoid edges instead of using fixed pixels.
        double y1 = top + h * 0.205;
        double y2 = top + h * 0.485;
        double y3 = bottom - h * 0.205;
        DrawSideArmor(context, w, topInset, bottomInset, top, bottom, y1, y2, y3, primary, secondary, dimPen, left: true);
        DrawSideArmor(context, w, topInset, bottomInset, top, bottom, y1, y2, y3, primary, secondary, dimPen, left: false);

        // Bottom edge redone as one clean recessed service bay.  No floating plates here:
        // every rail follows the same notch points so the lower clock shape reads as one piece.
        double notchY = bottom - notchDepth;
        double lowerRailY = bottom - h * 0.055;
        double upperRailY = notchY + notchDepth * 0.34;
        double railEndGap = Math.Clamp(w * 0.032, 10 * u, 22 * u);
        double railStart = bottomInset + Math.Clamp(w * 0.045, 12 * u, 28 * u);
        double railEnd = w - railStart;

        DrawLine(context, shadowPen, railStart, bottom - h * 0.012, center - notchHalf - railEndGap, bottom - h * 0.012);
        DrawLine(context, shadowPen, center + notchHalf + railEndGap, bottom - h * 0.012, railEnd, bottom - h * 0.012);

        DrawLine(context, midPen, railStart + w * 0.040, lowerRailY, center - notchHalf - railEndGap * 0.62, lowerRailY);
        DrawLine(context, midPen, center + notchHalf + railEndGap * 0.62, lowerRailY, railEnd - w * 0.040, lowerRailY);

        DrawLine(context, dimPen, center - notchHalf + w * 0.018, bottom - h * 0.045, center - notchMouth - w * 0.014, upperRailY);
        DrawLine(context, dimPen, center + notchHalf - w * 0.018, bottom - h * 0.045, center + notchMouth + w * 0.014, upperRailY);
        DrawLine(context, midPen, center - notchMouth + w * 0.022, upperRailY, center + notchMouth - w * 0.022, upperRailY);

        double toothW = Math.Clamp(w * 0.030, 9 * u, 18 * u);
        double toothH = Math.Clamp(h * 0.032, 2.0 * u, 4.5 * u);
        DrawChamferPlate(context, secondary, center - notchHalf - toothW * 1.25, lowerRailY - toothH * 0.5, toothW, toothH, toothW * 0.30, toothW * 0.45);
        DrawChamferPlate(context, secondary, center + notchHalf + toothW * 0.25, lowerRailY - toothH * 0.5, toothW, toothH, toothW * 0.45, toothW * 0.30);

        DrawBoltSet(context, primary, w, h, topInset, bottomInset, top, bottom);
    }

    private static void DrawSideArmor(DrawingContext context, double w, double topInset, double bottomInset, double top, double bottom, double y1, double y2, double y3, IBrush primary, IBrush secondary, Pen dimPen, bool left)
    {
        double s = left ? 1.0 : -1.0;
        double u = Math.Min(w / 500.0, (bottom - top) / 106.0);
        double x1 = left ? EdgeInsetAtY(topInset, bottomInset, top, bottom, y1) + w * 0.018 : w - EdgeInsetAtY(topInset, bottomInset, top, bottom, y1) - w * 0.018;
        double x2 = left ? EdgeInsetAtY(topInset, bottomInset, top, bottom, y2) + w * 0.022 : w - EdgeInsetAtY(topInset, bottomInset, top, bottom, y2) - w * 0.022;
        double x3 = left ? EdgeInsetAtY(topInset, bottomInset, top, bottom, y3) + w * 0.018 : w - EdgeInsetAtY(topInset, bottomInset, top, bottom, y3) - w * 0.018;

        var railPen = new Pen(primary, Math.Clamp((bottom - top) * 0.014, 0.9, 2.0));
        var softPen = new Pen(secondary, Math.Clamp((bottom - top) * 0.010, 0.65, 1.35));
        DrawLine(context, railPen, x1, y1, x2, y2 - (bottom - top) * 0.050);
        DrawLine(context, railPen, x2, y2 + (bottom - top) * 0.050, x3, y3);
        DrawLine(context, softPen, x1 + s * w * 0.025, y1 + (bottom - top) * 0.035, x2 + s * w * 0.023, y2 - (bottom - top) * 0.080);
        DrawLine(context, softPen, x2 + s * w * 0.023, y2 + (bottom - top) * 0.080, x3 + s * w * 0.025, y3 - (bottom - top) * 0.035);

        double latchW1 = Math.Clamp(w * 0.052, 14 * u, 35 * u);
        double latchW2 = Math.Clamp(w * 0.066, 18 * u, 45 * u);
        double latchH = Math.Clamp((bottom - top) * 0.044, 2.8 * u, 6.0 * u);
        DrawSolidPlate(context, primary, x2 + s * w * 0.012, y2 - (bottom - top) * 0.155, latchW1 * s, latchH);
        DrawSolidPlate(context, primary, x2 + s * w * 0.018, y2 - (bottom - top) * 0.060, latchW2 * s, latchH);
        DrawSolidPlate(context, secondary, x2 + s * w * 0.026, y2 + (bottom - top) * 0.035, latchW1 * 0.82 * s, latchH * 0.86);
        DrawLine(context, dimPen, x2 + s * w * 0.026, y2 + (bottom - top) * 0.135, x2 + s * w * 0.086, y2 + (bottom - top) * 0.135);
    }

    private static void DrawInnerMechaCore(
        DrawingContext context,
        double w,
        double h,
        double innerTop,
        double innerBottom,
        double innerTopInset,
        double innerBottomInset,
        double center,
        double innerNotchHalf,
        IBrush coreFill,
        Pen corePen,
        IBrush primary,
        IBrush secondary,
        Pen hairPen,
        Pen dimPen,
        double u)
    {
        double span = Math.Max(1.0, innerBottom - innerTop);
        double bevel = Math.Clamp(span * 0.220, 8 * u, 15 * u);
        double midY = innerTop + span * 0.500;
        double centerHalf = Math.Clamp(w * 0.165, 62 * u, 104 * u);
        double sideInset = Math.Clamp(w * 0.034, 11 * u, 23 * u);

        double innerTopNotchHalf = Math.Clamp(innerNotchHalf * 0.54, 30 * u, 78 * u);
        double innerTopNotchMouth = Math.Clamp(innerTopNotchHalf * 0.72, 22 * u, 58 * u);
        double innerTopNotchDepth = Math.Clamp(span * 0.105, 5 * u, 9 * u);
        double innerBottomNotchHalf = Math.Clamp(innerNotchHalf * 0.62, 36 * u, 92 * u);
        double innerBottomNotchMouth = Math.Clamp(innerBottomNotchHalf * 0.70, 26 * u, 68 * u);
        double innerBottomNotchDepth = Math.Clamp(span * 0.105, 5 * u, 9 * u);

        var baseCore = CreateDoubleNotchedTrapezoid(
            w,
            innerTopInset,
            innerBottomInset,
            innerTop,
            innerBottom,
            innerBottomNotchHalf,
            innerBottomNotchMouth,
            innerBottomNotchDepth,
            innerTopNotchHalf,
            innerTopNotchMouth,
            innerTopNotchDepth);
        context.DrawGeometry(coreFill, corePen, baseCore);

        var machinePanelSoft = new SolidColorBrush(Color.FromArgb(14, 88, 111, 118));
        var glowNode = new SolidColorBrush(Color.FromArgb(90, 166, 214, 214));
        var edgePen = new Pen(primary, Math.Clamp(h * 0.008, 0.55, 0.95));
        var quietPen = new Pen(secondary, Math.Clamp(h * 0.007, 0.45, 0.75));
        var darkPen = new Pen(new SolidColorBrush(Color.FromArgb(90, 0, 0, 0)), Math.Clamp(h * 0.009, 0.55, 1.1));
        // Central HUD bay: a clean machine display pocket, kept behind the clock text.
        double bayTop = innerTop + span * 0.185;
        double bayBottom = innerBottom - span * 0.205;
        double bayCut = Math.Clamp(span * 0.135, 5 * u, 9 * u);
        var centerBay = CreatePolygon(
            new Point(center - centerHalf + bayCut, bayTop),
            new Point(center + centerHalf - bayCut, bayTop),
            new Point(center + centerHalf, bayTop + bayCut),
            new Point(center + centerHalf * 0.82, bayBottom),
            new Point(center - centerHalf * 0.82, bayBottom),
            new Point(center - centerHalf, bayTop + bayCut));
        context.DrawGeometry(machinePanelSoft, quietPen, centerBay);

        double leftStart = innerTopInset + sideInset;
        double rightEnd = w - innerTopInset - sideInset;

        // Minimal HUD rails: ordered, quiet, and aligned with the outer trapezoid.
        double railY1 = bayTop + (bayBottom - bayTop) * 0.18;
        double railY2 = bayBottom - (bayBottom - bayTop) * 0.18;
        double railGap = Math.Clamp(w * 0.018, 6 * u, 13 * u);
        DrawSegmentedRail(context, quietPen, leftStart + Math.Clamp(w * 0.075, 28 * u, 50 * u), center - centerHalf - railGap, railY1, 3, u);
        DrawSegmentedRail(context, quietPen, center + centerHalf + railGap, rightEnd - Math.Clamp(w * 0.075, 28 * u, 50 * u), railY1, 3, u);
        DrawSegmentedRail(context, edgePen, leftStart + Math.Clamp(w * 0.055, 20 * u, 38 * u), center - innerNotchHalf - railGap, railY2, 2, u);
        DrawSegmentedRail(context, edgePen, center + innerNotchHalf + railGap, rightEnd - Math.Clamp(w * 0.055, 20 * u, 38 * u), railY2, 2, u);

        double tickW = Math.Clamp(w * 0.030, 11 * u, 20 * u);
        double tickGapY = Math.Clamp(span * 0.090, 4 * u, 7 * u);
        for (int side = -1; side <= 1; side += 2)
        {
            double x = center + side * (centerHalf + railGap + tickW * 0.65);
            DrawLine(context, quietPen, x, midY - tickGapY, x + side * tickW, midY - tickGapY);
            DrawLine(context, quietPen, x, midY + tickGapY, x + side * tickW, midY + tickGapY);
        }

        double nodeR = Math.Clamp(h * 0.010, 0.65, 1.15);
        context.DrawEllipse(glowNode, null, new Rect(center - centerHalf - railGap - nodeR, railY1 - nodeR, nodeR * 2, nodeR * 2));
        context.DrawEllipse(glowNode, null, new Rect(center + centerHalf + railGap - nodeR, railY1 - nodeR, nodeR * 2, nodeR * 2));

        double shelfY = innerBottom - span * 0.055;
        DrawLine(context, darkPen, innerBottomInset + bevel, shelfY, center - innerNotchHalf * 0.66, shelfY);
        DrawLine(context, darkPen, center + innerNotchHalf * 0.66, shelfY, w - innerBottomInset - bevel, shelfY);
    }

    private static void DrawSegmentedRail(DrawingContext context, Pen pen, double x1, double x2, double y, int segments, double u)
    {
        if (x2 < x1)
            (x1, x2) = (x2, x1);

        double length = Math.Max(1.0, x2 - x1);
        double gap = Math.Clamp(length * 0.055, 3.0 * u, 7.0 * u);
        double segment = (length - gap * (segments - 1)) / Math.Max(1, segments);

        for (int i = 0; i < segments; i++)
        {
            double sx = x1 + i * (segment + gap);
            DrawLine(context, pen, sx, y, sx + segment, y);
        }
    }

    private static void DrawBoltSet(DrawingContext context, IBrush brush, double w, double h, double topInset, double bottomInset, double top, double bottom)
    {
        double r = Math.Clamp(h * 0.018, 1.1, 2.6);
        DrawDiamond(context, brush, topInset + w * 0.038, top + h * 0.088, r);
        DrawDiamond(context, brush, w - topInset - w * 0.038, top + h * 0.088, r);
        DrawDiamond(context, brush, bottomInset + w * 0.038, bottom - h * 0.090, r);
        DrawDiamond(context, brush, w - bottomInset - w * 0.038, bottom - h * 0.090, r);
    }

    private static StreamGeometry CreateDoubleNotchedTrapezoid(
        double w,
        double topInset,
        double bottomInset,
        double top,
        double bottom,
        double bottomNotchHalf,
        double bottomNotchMouth,
        double bottomNotchDepth,
        double topNotchHalf,
        double topNotchMouth,
        double topNotchDepth)
    {
        double center = w * 0.5;
        return CreatePolygon(
            new Point(topInset, top),
            new Point(center - topNotchHalf, top),
            new Point(center - topNotchMouth, top + topNotchDepth),
            new Point(center + topNotchMouth, top + topNotchDepth),
            new Point(center + topNotchHalf, top),
            new Point(w - topInset, top),
            new Point(w - bottomInset, bottom),
            new Point(center + bottomNotchHalf, bottom),
            new Point(center + bottomNotchMouth, bottom - bottomNotchDepth),
            new Point(center - bottomNotchMouth, bottom - bottomNotchDepth),
            new Point(center - bottomNotchHalf, bottom),
            new Point(bottomInset, bottom));
    }

    private static double EdgeInsetAtY(double topInset, double bottomInset, double top, double bottom, double y)
    {
        double t = Math.Clamp((y - top) / Math.Max(1.0, bottom - top), 0.0, 1.0);
        return Lerp(topInset, bottomInset, t);
    }

    private static double Lerp(double a, double b, double t) => a + (b - a) * t;

    private static double HalfAtY(double topHalf, double bottomHalf, double top, double bottom, double y)
    {
        double t = Math.Clamp((y - top) / Math.Max(1.0, bottom - top), 0.0, 1.0);
        return Lerp(topHalf, bottomHalf, t);
    }

    private static StreamGeometry CreateTrapezoid(double center, double top, double bottom, double topHalf, double bottomHalf)
    {
        return CreatePolygon(
            new Point(center - topHalf, top),
            new Point(center + topHalf, top),
            new Point(center + bottomHalf, bottom),
            new Point(center - bottomHalf, bottom));
    }

    private static StreamGeometry CreateTrapezoidFill(double center, double top, double bottom, double topHalf, double bottomHalf, double progress)
    {
        progress = Math.Clamp(progress, 0.0, 1.0);
        double topLeft = center - topHalf;
        double bottomLeft = center - bottomHalf;
        double topRight = topLeft + topHalf * 2.0 * progress;
        double bottomRight = bottomLeft + bottomHalf * 2.0 * progress;

        return CreatePolygon(
            new Point(topLeft, top),
            new Point(topRight, top),
            new Point(bottomRight, bottom),
            new Point(bottomLeft, bottom));
    }

    private static void DrawTopTabs(DrawingContext context, IBrush brush, double x, double y, bool flip, double w, double h)
    {
        double s = flip ? -1 : 1;
        double tabW = Math.Clamp(w * 0.030, 7, 17) * s;
        double tabH = Math.Clamp(h * 0.055, 3, 7);
        double gap = Math.Abs(tabW) * 1.35;
        var pen = new Pen(brush, Math.Clamp(h * 0.010, 0.65, 1.15));
        for (int i = 0; i < 3; i++)
            DrawSlantedTab(context, pen, x + i * gap * s, y, tabW, tabH);
    }

    private static void DrawSidePlates(DrawingContext context, IBrush mainBrush, IBrush dimBrush, double x, double y, bool leftSide, double w, double h)
    {
        double s = leftSide ? 1 : -1;
        DrawSolidPlate(context, mainBrush, x, y - h * 0.140, w * 0.112 * s, h * 0.065);
        DrawSolidPlate(context, mainBrush, x + w * 0.015 * s, y - h * 0.030, w * 0.092 * s, h * 0.056);
        DrawSolidPlate(context, dimBrush, x + w * 0.030 * s, y + h * 0.075, w * 0.068 * s, h * 0.050);
        DrawSolidPlate(context, dimBrush, x + w * 0.044 * s, y + h * 0.168, w * 0.045 * s, h * 0.042);
    }

    private static void DrawMiniSight(DrawingContext context, Pen pen, double x, double y, double r)
    {
        DrawLine(context, pen, x - r, y, x - r * 0.35, y);
        DrawLine(context, pen, x + r * 0.35, y, x + r, y);
        DrawLine(context, pen, x, y - r, x, y - r * 0.35);
        DrawLine(context, pen, x, y + r * 0.35, x, y + r);
    }

    private static void DrawChamferPlate(DrawingContext context, IBrush brush, double x, double y, double width, double height, double leftCut, double rightCut)
    {
        leftCut = Math.Clamp(leftCut, 1, Math.Abs(width) * 0.40);
        rightCut = Math.Clamp(rightCut, 1, Math.Abs(width) * 0.40);
        var geometry = CreatePolygon(
            new Point(x + leftCut, y),
            new Point(x + width - rightCut, y),
            new Point(x + width, y + height * 0.5),
            new Point(x + width - rightCut, y + height),
            new Point(x + leftCut, y + height),
            new Point(x, y + height * 0.5));
        context.DrawGeometry(brush, null, geometry);
    }

    private static void DrawSolidPlate(DrawingContext context, IBrush brush, double x, double y, double width, double height)
    {
        double s = Math.Sign(width);
        if (s == 0) s = 1;
        double absW = Math.Abs(width);
        double bevel = Math.Min(absW * 0.24, Math.Abs(height) * 1.4) * s;
        double end = x + width;
        var geometry = CreatePolygon(
            new Point(x, y),
            new Point(end - bevel, y),
            new Point(end, y + height * 0.5),
            new Point(end - bevel, y + height),
            new Point(x, y + height));
        context.DrawGeometry(brush, null, geometry);
    }

    private static void DrawSlantedTab(DrawingContext context, Pen pen, double x, double y, double width, double height)
    {
        double s = Math.Sign(width);
        if (s == 0) s = 1;
        double end = x + width;
        double cut = Math.Abs(width) * 0.28 * s;
        DrawLine(context, pen, x, y, end - cut, y);
        DrawLine(context, pen, end - cut, y, end, y + height);
        DrawLine(context, pen, end, y + height, x + cut, y + height);
        DrawLine(context, pen, x + cut, y + height, x, y);
    }

    private static void DrawDiamond(DrawingContext context, IBrush brush, double x, double y, double r)
    {
        var geometry = CreatePolygon(
            new Point(x, y - r),
            new Point(x + r, y),
            new Point(x, y + r),
            new Point(x - r, y));
        context.DrawGeometry(brush, null, geometry);
    }

    private static StreamGeometry CreatePolygon(params Point[] points)
    {
        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            ctx.BeginFigure(points[0], true);
            for (int i = 1; i < points.Length; i++)
                ctx.LineTo(points[i]);
            ctx.EndFigure(true);
        }
        return geometry;
    }

    private static void DrawLine(DrawingContext context, Pen pen, double x1, double y1, double x2, double y2)
    {
        context.DrawLine(pen, new Point(x1, y1), new Point(x2, y2));
    }

    private static Color Boost(Color color, double factor)
    {
        static byte Clamp(double value) => (byte)Math.Clamp(Math.Round(value), 0, 255);
        return Color.FromRgb(Clamp(color.R * factor), Clamp(color.G * factor), Clamp(color.B * factor));
    }

}
