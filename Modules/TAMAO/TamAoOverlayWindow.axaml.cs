using System;
using System.Collections.Generic;
using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using LQAUTO.Core;

namespace LQAUTO.Modules.TamAo;

public partial class TamAoOverlayWindow : Window
{
    private readonly CrosshairDrawControl _drawControl = new();
    private DirectXPrimitiveOverlayRenderer? _directXRenderer;
    private TamAoSettings _settings = new();

    public TamAoOverlayWindow()
    {
        InitializeComponent();
        ShowActivated = false;
        OverlayCanvas.Children.Add(_drawControl);

        Opened += (_, _) =>
        {
            OverlayWindowHelper.ApplyFiveMClientBounds(this);
            EnableClickThrough();
            ApplyDisplayAffinity();
            DirectXPrimitiveOverlayRenderer.TryCreate(this, out _directXRenderer);
            RenderCrosshair();
        };

        SizeChanged += (_, _) => RenderCrosshair();
        Closed += (_, _) =>
        {
            _directXRenderer?.Dispose();
            _directXRenderer = null;
        };
    }

    public void UpdateSettings(TamAoSettings settings)
    {
        _settings = settings;
        OverlayWindowHelper.ApplyFiveMClientBounds(this);
        ApplyDisplayAffinity();
        RenderCrosshair();
    }

    private void RenderCrosshair()
    {
        double width = Bounds.Width;
        double height = Bounds.Height;
        if (width <= 1 || height <= 1) return;

        _drawControl.IsVisible = true;
        _drawControl.Width = width;
        _drawControl.Height = height;
        Canvas.SetLeft(_drawControl, 0);
        Canvas.SetTop(_drawControl, 0);
        _drawControl.UpdateSettings(_settings);

        if (_directXRenderer != null && _directXRenderer.Begin())
        {
            DirectXCrosshairRenderer.Draw(_directXRenderer, _settings, (float)width, (float)height);
            _directXRenderer.End();
            _drawControl.InvalidateVisual();
        }
    }

    private void EnableClickThrough()
    {
        OverlayWindowHelper.MakeNonActivatingOverlay(this, clickThrough: true);
    }

    private void ApplyDisplayAffinity()
    {
        OverlayWindowHelper.SetDisplayAffinity(this, _settings.HideFromCapture);
    }

}

internal static class DirectXCrosshairRenderer
{
    public static void Draw(IPrimitiveOverlayRenderer renderer, TamAoSettings settings, float width, float height)
    {
        if (width <= 1 || height <= 1)
        {
            return;
        }

        float x = width / 2.0f + (float)Clamp(settings.OffsetX, -500, 500);
        float y = height / 2.0f + (float)Clamp(settings.OffsetY, -500, 500);
        float size = (float)Clamp(settings.Size, 10, 60);
        float thick = (float)Clamp(settings.Thickness, 1, 5);
        float gap = (float)Clamp(settings.Gap, 0, 36);
        float dot = (float)Clamp(settings.DotSize, 1, 10);
        float opacity = (float)(Clamp(settings.Opacity, 0, 100) / 100.0);

        Vortice.Mathematics.Color4 source = ParseColor(settings.Color, opacity);
        Vortice.Mathematics.Color4 main = source;
        Vortice.Mathematics.Color4 glow = BoostIntensity(source, 1.34f, opacity);
        Vortice.Mathematics.Color4 hotCore = BoostIntensity(source, 1.18f, opacity);
        if (renderer is DirectXHwndPrimitiveRenderer)
        {
            Vortice.Mathematics.Color4 fullColor = ParseColor(settings.Color, 1);
            main = settings.ShowGlow
                ? ScaleOpaqueColor(BoostIntensity(fullColor, 1.08f, 1f), Math.Clamp(opacity, 0.08f, 1f))
                : ScaleOpaqueColor(fullColor, Math.Clamp(opacity, 0.08f, 1f));
            glow = ScaleOpaqueColor(BoostIntensity(fullColor, 1.34f, 1f), Math.Clamp(opacity * 0.58f, 0.12f, 0.72f));
            hotCore = ScaleOpaqueColor(BoostIntensity(fullColor, 1.18f, 1f), Math.Clamp(opacity * 0.92f, 0.18f, 1f));
        }

        if (settings.ShowGlow && opacity > 0)
        {
            DrawByStyle(renderer, settings, x, y, size, gap, dot + 9f, thick + 10f, WithAlpha(glow, opacity * 0.07f), settings.ShowDot);
            DrawByStyle(renderer, settings, x, y, size, gap, dot + 6f, thick + 6.5f, WithAlpha(glow, opacity * 0.12f), settings.ShowDot);
            DrawByStyle(renderer, settings, x, y, size, gap, dot + 4.5f, thick + 4.2f, WithAlpha(glow, opacity * 0.22f), settings.ShowDot);
            DrawByStyle(renderer, settings, x, y, size, gap, dot + 2f, thick + 1.8f, WithAlpha(hotCore, opacity * 0.42f), settings.ShowDot);
        }

        DrawByStyle(renderer, settings, x, y, size, gap, dot, thick, main, settings.ShowDot);
    }

    private static void DrawByStyle(
        IPrimitiveOverlayRenderer renderer,
        TamAoSettings settings,
        float x,
        float y,
        float size,
        float gap,
        float dot,
        float thick,
        Vortice.Mathematics.Color4 color,
        bool showDot)
    {
        int preset = ParsePresetNumber(settings.Style);
        float half = size / 2.0f;
        float inner = Math.Min(half * 0.72f, gap / 2.0f);
        float shortHalf = half * 0.62f;
        float tiny = Math.Max(3, half * 0.18f);
        float corner = Math.Max(5, half * 0.32f);

        switch (preset)
        {
            case 1:
                DrawPlus(renderer, color, thick, x, y, half * 0.62f, Math.Max(inner, half * 0.20f));
                break;
            case 2:
                DrawLineAtAngle(renderer, color, thick, x, y, 0, inner * 1.6f, shortHalf);
                DrawLineAtAngle(renderer, color, thick, x, y, 180, inner * 1.6f, shortHalf);
                DrawLineAtAngle(renderer, color, thick, x, y, 90, inner * 0.7f, shortHalf);
                break;
            case 3:
                DrawDot(renderer, color, x, y, dot, true);
                return;
            case 4:
                DrawSegmentedRing(renderer, color, thick, x, y, half * 0.68f, 4, 38);
                break;
            case 5:
                DrawArc(renderer, color, thick, x, y, half * 0.52f, 205, 335);
                DrawArc(renderer, color, thick, x, y, half * 0.52f, 25, 155);
                break;
            case 6:
                DrawPlus(renderer, color, thick, x, y, half * 0.72f, Math.Max(inner * 1.55f, half * 0.38f));
                break;
            case 7:
                DrawX(renderer, color, thick, x, y, half * 0.62f, Math.Max(inner, half * 0.20f));
                break;
            case 8:
                DrawX(renderer, color, thick, x, y, half * 0.72f, Math.Max(inner * 1.65f, half * 0.34f));
                break;
            case 9:
                DrawY(renderer, color, thick, x, y, half * 0.72f, Math.Max(inner, half * 0.22f));
                break;
            case 10:
                DrawFork(renderer, color, thick, x, y, half * 0.72f, Math.Max(inner, half * 0.22f));
                break;
            case 11:
                renderer.DrawEllipse(x, y, half * 0.74f, half * 0.74f, color, thick);
                break;
            case 12:
                DrawChevrons(renderer, color, thick, x, y, half * 0.54f, half * 0.24f, inward: true);
                break;
            case 13:
                DrawChevrons(renderer, color, thick, x, y, half * 0.50f, half * 0.26f, inward: false);
                break;
            case 14:
                DrawHorizontal(renderer, color, thick, x, y, half * 0.64f, Math.Max(inner * 1.45f, half * 0.34f));
                break;
            case 15:
                DrawHorizontal(renderer, color, thick, x, y, half * 0.72f, Math.Max(inner * 1.6f, half * 0.40f));
                DrawChevronBottom(renderer, color, thick, x, y, half * 0.32f, half * 0.18f);
                break;
            case 16:
                DrawBrackets(renderer, color, thick, x, y, half * 0.66f, half * 0.28f);
                break;
            case 17:
                DrawStackedTriangle(renderer, color, thick, x, y, half * 0.78f, Math.Max(tiny, half * 0.14f));
                break;
            case 18:
                DrawWideBrackets(renderer, color, thick, x, y, half * 0.74f, half * 0.26f);
                break;
            default:
                DrawPlus(renderer, color, thick, x, y, half * 0.62f, Math.Max(inner, half * 0.20f));
                break;
        }

        DrawDot(renderer, color, x, y, dot, showDot);
    }

    private static int ParsePresetNumber(string? style)
    {
        const string prefix = "TamAoPreset";
        if (!string.IsNullOrWhiteSpace(style) &&
            style.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
            int.TryParse(style[prefix.Length..], out int number))
        {
            return Math.Clamp(number, 1, 18);
        }

        return 1;
    }

    private static void DrawOpenCircle(IPrimitiveOverlayRenderer renderer, Vortice.Mathematics.Color4 color, float thick, float x, float y, float radius, float gapDegrees)
    {
        float gap = Math.Clamp(gapDegrees, 12, 120);
        DrawArc(renderer, color, thick, x, y, radius, gap / 2.0f, 180 - gap / 2.0f);
        DrawArc(renderer, color, thick, x, y, radius, 180 + gap / 2.0f, 360 - gap / 2.0f);
    }

    private static void DrawDotHalo(IPrimitiveOverlayRenderer renderer, Vortice.Mathematics.Color4 color, float thick, float x, float y, float dot, float haloRadius)
    {
        renderer.DrawEllipse(x, y, Math.Max(2, haloRadius), Math.Max(2, haloRadius), color, Math.Max(1, thick * 0.72f));
        DrawDot(renderer, color, x, y, Math.Max(2, dot), true);
    }

    private static void DrawSoftCorners(IPrimitiveOverlayRenderer renderer, Vortice.Mathematics.Color4 color, float thick, float x, float y, float half, float len)
    {
        float radius = Math.Max(4, half);
        float span = Math.Clamp(len / Math.Max(1, radius) * 42.0f, 14, 34);
        DrawArc(renderer, color, thick, x, y, radius, 45 - span, 45 + span);
        DrawArc(renderer, color, thick, x, y, radius, 135 - span, 135 + span);
        DrawArc(renderer, color, thick, x, y, radius, 225 - span, 225 + span);
        DrawArc(renderer, color, thick, x, y, radius, 315 - span, 315 + span);
    }

    private static void DrawDiamond(IPrimitiveOverlayRenderer renderer, Vortice.Mathematics.Color4 color, float thick, float x, float y, float radius, float gap, float notch)
    {
        float top = y - radius;
        float right = x + radius;
        float bottom = y + radius;
        float left = x - radius;
        float inner = Math.Clamp(gap, 0, radius * 0.75f);
        float shoulder = Math.Clamp(notch, 2, radius * 0.6f);

        Span<Vector2> points =
        [
            new(x, top),
            new(x + shoulder, y - inner),
            new(x + inner, y - shoulder),
            new(right, y),
            new(x + inner, y + shoulder),
            new(x + shoulder, y + inner),
            new(x, bottom),
            new(x - shoulder, y + inner),
            new(x - inner, y + shoulder),
            new(left, y),
            new(x - inner, y - shoulder),
            new(x - shoulder, y - inner)
        ];
        renderer.DrawPath(points, color, thick, close: true);
    }

    private static void DrawHorizontal(IPrimitiveOverlayRenderer renderer, Vortice.Mathematics.Color4 color, float thick, float x, float y, float half, float halfGap)
    {
        renderer.DrawLine(x - half, y, x - halfGap, y, color, thick);
        renderer.DrawLine(x + halfGap, y, x + half, y, color, thick);
    }

    private static void DrawPlus(IPrimitiveOverlayRenderer renderer, Vortice.Mathematics.Color4 color, float thick, float x, float y, float half, float halfGap)
    {
        DrawHorizontal(renderer, color, thick, x, y, half, halfGap);
        renderer.DrawLine(x, y - half, x, y - halfGap, color, thick);
        renderer.DrawLine(x, y + halfGap, x, y + half, color, thick);
    }

    private static void DrawX(IPrimitiveOverlayRenderer renderer, Vortice.Mathematics.Color4 color, float thick, float x, float y, float half, float halfGap)
    {
        renderer.DrawPath(stackalloc Vector2[] { new(x - half, y - half), new(x - halfGap, y - halfGap) }, color, thick);
        renderer.DrawPath(stackalloc Vector2[] { new(x + halfGap, y + halfGap), new(x + half, y + half) }, color, thick);
        renderer.DrawPath(stackalloc Vector2[] { new(x + half, y - half), new(x + halfGap, y - halfGap) }, color, thick);
        renderer.DrawPath(stackalloc Vector2[] { new(x - halfGap, y + halfGap), new(x - half, y + half) }, color, thick);
    }

    private static void DrawY(IPrimitiveOverlayRenderer renderer, Vortice.Mathematics.Color4 color, float thick, float x, float y, float half, float halfGap)
    {
        DrawLineAtAngle(renderer, color, thick, x, y, -90, halfGap, half);
        DrawLineAtAngle(renderer, color, thick, x, y, 30, halfGap, half);
        DrawLineAtAngle(renderer, color, thick, x, y, 150, halfGap, half);
    }

    private static void DrawFork(IPrimitiveOverlayRenderer renderer, Vortice.Mathematics.Color4 color, float thick, float x, float y, float half, float halfGap)
    {
        DrawLineAtAngle(renderer, color, thick, x, y, 90, halfGap, half);
        DrawLineAtAngle(renderer, color, thick, x, y, -45, halfGap, half);
        DrawLineAtAngle(renderer, color, thick, x, y, -135, halfGap, half);
    }

    private static void DrawCornerPlus(IPrimitiveOverlayRenderer renderer, Vortice.Mathematics.Color4 color, float thick, float x, float y, float half, float len)
    {
        renderer.DrawPath(stackalloc Vector2[] { new(x - half, y), new(x - half + len, y) }, color, thick);
        renderer.DrawPath(stackalloc Vector2[] { new(x + half - len, y), new(x + half, y) }, color, thick);
        renderer.DrawPath(stackalloc Vector2[] { new(x, y - half), new(x, y - half + len) }, color, thick);
        renderer.DrawPath(stackalloc Vector2[] { new(x, y + half - len), new(x, y + half) }, color, thick);
    }

    private static void DrawChevrons(IPrimitiveOverlayRenderer renderer, Vortice.Mathematics.Color4 color, float thick, float x, float y, float half, float len, bool inward)
    {
        float sign = inward ? 1 : -1;
        DrawChevronPair(renderer, color, thick, x - half, y, sign, len);
        DrawChevronPair(renderer, color, thick, x + half, y, -sign, len);
    }

    private static void DrawChevronPair(IPrimitiveOverlayRenderer renderer, Vortice.Mathematics.Color4 color, float thick, float x, float y, float direction, float len)
    {
        renderer.DrawPath(
            stackalloc Vector2[]
            {
                new(x + direction * len, y - len * 0.72f),
                new(x, y),
                new(x + direction * len, y + len * 0.72f)
            },
            color,
            thick);
    }

    private static void DrawChevronBottom(IPrimitiveOverlayRenderer renderer, Vortice.Mathematics.Color4 color, float thick, float x, float y, float down, float len)
    {
        float tipY = y + down;
        renderer.DrawPath(
            stackalloc Vector2[]
            {
                new(x - len, tipY + len),
                new(x, tipY),
                new(x + len, tipY + len)
            },
            color,
            thick);
    }

    private static void DrawBrackets(IPrimitiveOverlayRenderer renderer, Vortice.Mathematics.Color4 color, float thick, float x, float y, float half, float len)
    {
        float left = x - half, right = x + half, top = y - half, bottom = y + half;
        renderer.DrawPath(stackalloc Vector2[] { new(left + len, top), new(left, top), new(left, top + len) }, color, thick);
        renderer.DrawPath(stackalloc Vector2[] { new(right - len, top), new(right, top), new(right, top + len) }, color, thick);
        renderer.DrawPath(stackalloc Vector2[] { new(left + len, bottom), new(left, bottom), new(left, bottom - len) }, color, thick);
        renderer.DrawPath(stackalloc Vector2[] { new(right - len, bottom), new(right, bottom), new(right, bottom - len) }, color, thick);
    }

    private static void DrawWideBrackets(IPrimitiveOverlayRenderer renderer, Vortice.Mathematics.Color4 color, float thick, float x, float y, float half, float len)
    {
        renderer.DrawPath(stackalloc Vector2[] { new(x - half + len, y - len), new(x - half, y - len), new(x - half, y + len), new(x - half + len, y + len) }, color, thick);
        renderer.DrawPath(stackalloc Vector2[] { new(x + half - len, y - len), new(x + half, y - len), new(x + half, y + len), new(x + half - len, y + len) }, color, thick);
    }

    private static void DrawMicroCorners(IPrimitiveOverlayRenderer renderer, Vortice.Mathematics.Color4 color, float thick, float x, float y, float half, float len)
    {
        DrawBrackets(renderer, color, thick, x, y, half, len);
    }

    private static void DrawSharpCorners(IPrimitiveOverlayRenderer renderer, Vortice.Mathematics.Color4 color, float thick, float x, float y, float half, float len)
    {
        renderer.DrawLine(x - half, y - half + len, x - half + len, y - half, color, thick);
        renderer.DrawLine(x + half - len, y - half, x + half, y - half + len, color, thick);
        renderer.DrawLine(x - half, y + half - len, x - half + len, y + half, color, thick);
        renderer.DrawLine(x + half - len, y + half, x + half, y + half - len, color, thick);
    }

    private static void DrawStackedTriangle(IPrimitiveOverlayRenderer renderer, Vortice.Mathematics.Color4 color, float thick, float x, float y, float half, float step)
    {
        renderer.DrawLine(x, y - half, x, y - step, color, thick);
        for (int i = 0; i < 5; i++)
        {
            float yy = y + step * (i + 1);
            float span = step * (5 - i);
            renderer.DrawLine(x - span, yy, x + span, yy, color, thick);
        }
    }

    private static void DrawLineAtAngle(IPrimitiveOverlayRenderer renderer, Vortice.Mathematics.Color4 color, float thick, float x, float y, float angleDegrees, float start, float end)
    {
        double angle = angleDegrees * Math.PI / 180.0;
        float x1 = x + (float)Math.Cos(angle) * start;
        float y1 = y + (float)Math.Sin(angle) * start;
        float x2 = x + (float)Math.Cos(angle) * end;
        float y2 = y + (float)Math.Sin(angle) * end;
        renderer.DrawPath(stackalloc Vector2[] { new(x1, y1), new(x2, y2) }, color, thick);
    }

    private static void DrawSegmentedRing(IPrimitiveOverlayRenderer renderer, Vortice.Mathematics.Color4 color, float thick, float x, float y, float radius, int segments, float gapDegrees)
    {
        float step = 360.0f / segments;
        float arc = Math.Max(6, step - gapDegrees);
        for (int i = 0; i < segments; i++)
        {
            DrawArc(renderer, color, thick, x, y, radius, i * step + gapDegrees / 2.0f, i * step + gapDegrees / 2.0f + arc);
        }
    }

    private static void DrawCornerArcs(IPrimitiveOverlayRenderer renderer, Vortice.Mathematics.Color4 color, float thick, float x, float y, float radius, float span)
    {
        DrawArc(renderer, color, thick, x, y, radius, 45 - span, 45 + span);
        DrawArc(renderer, color, thick, x, y, radius, 135 - span, 135 + span);
        DrawArc(renderer, color, thick, x, y, radius, 225 - span, 225 + span);
        DrawArc(renderer, color, thick, x, y, radius, 315 - span, 315 + span);
    }

    private static void DrawArc(IPrimitiveOverlayRenderer renderer, Vortice.Mathematics.Color4 color, float thick, float x, float y, float radius, float startDegrees, float endDegrees)
    {
        int steps = Math.Max(32, (int)Math.Ceiling(Math.Abs(endDegrees - startDegrees) / 1.0));
        Vector2[] points = new Vector2[steps + 1];
        for (int i = 0; i <= steps; i++)
        {
            float t = startDegrees + (endDegrees - startDegrees) * i / steps;
            (float nx, float ny) = PointOnCircle(x, y, radius, t);
            points[i] = new Vector2(nx, ny);
        }

        renderer.DrawPath(points, color, thick);
    }

    private static (float X, float Y) PointOnCircle(float x, float y, float radius, float degrees)
    {
        double angle = degrees * Math.PI / 180.0;
        return (x + (float)Math.Cos(angle) * radius, y + (float)Math.Sin(angle) * radius);
    }

    private static void DrawDot(IPrimitiveOverlayRenderer renderer, Vortice.Mathematics.Color4 color, float x, float y, float size, bool visible)
    {
        if (!visible) return;
        renderer.FillEllipse(x, y, size / 2.0f, size / 2.0f, color);
    }

    private static Vortice.Mathematics.Color4 ParseColor(string value, float opacity)
    {
        try
        {
            if (Color.TryParse(value, out Color color))
            {
                return new Vortice.Mathematics.Color4(color.R / 255.0f, color.G / 255.0f, color.B / 255.0f, Math.Clamp(opacity, 0, 1));
            }
        }
        catch { }

        return new Vortice.Mathematics.Color4(1, 1, 1, Math.Clamp(opacity, 0, 1));
    }

    private static Vortice.Mathematics.Color4 ScaleOpaqueColor(Vortice.Mathematics.Color4 color, float brightness)
    {
        float value = Math.Clamp(brightness, 0, 1);
        return new Vortice.Mathematics.Color4(
            Math.Clamp(color.R * value, 0, 1),
            Math.Clamp(color.G * value, 0, 1),
            Math.Clamp(color.B * value, 0, 1),
            1);
    }

    private static Vortice.Mathematics.Color4 BoostIntensity(Vortice.Mathematics.Color4 color, float factor, float alpha)
    {
        float value = Math.Max(0, factor);
        return new Vortice.Mathematics.Color4(
            Math.Clamp(color.R * value, 0, 1),
            Math.Clamp(color.G * value, 0, 1),
            Math.Clamp(color.B * value, 0, 1),
            Math.Clamp(alpha, 0, 1));
    }

    private static Vortice.Mathematics.Color4 WithAlpha(Vortice.Mathematics.Color4 color, float alpha)
    {
        return new Vortice.Mathematics.Color4(color.R, color.G, color.B, Math.Clamp(alpha, 0, 1));
    }

    private static double Clamp(double value, double min, double max)
    {
        if (double.IsNaN(value) || double.IsInfinity(value)) return min;
        return Math.Max(min, Math.Min(max, value));
    }
}

public sealed class CrosshairDrawControl : Control
{
    private TamAoSettings _settings = new();

    public void UpdateSettings(TamAoSettings settings)
    {
        _settings = settings;
        InvalidateVisual();
    }

    public override void Render(DrawingContext dc)
    {
        base.Render(dc);

        double width = Bounds.Width;
        double height = Bounds.Height;
        if (width <= 1 || height <= 1) return;

        double x = width / 2.0 + Clamp(_settings.OffsetX, -500, 500);
        double y = height / 2.0 + Clamp(_settings.OffsetY, -500, 500);
        double size = Clamp(_settings.Size, 10, 60);
        double thick = Clamp(_settings.Thickness, 1, 5);
        double gap = Clamp(_settings.Gap, 0, 36);
        double dot = Clamp(_settings.DotSize, 1, 10);
        double opacity = Clamp(_settings.Opacity, 0, 100) / 100.0;

        IBrush mainBrush = ParseBrush(_settings.Color, opacity);
        IBrush softBrush = ParseBrush(_settings.Color, opacity * 0.22);
        Pen mainPen = new(mainBrush, thick);
        Pen softPen = new(softBrush, thick + 5);

        if (_settings.ShowGlow && opacity > 0)
        {
            DrawByStyle(dc, softBrush, softPen, x, y, size, gap, dot + 4, false);
        }

        DrawByStyle(dc, mainBrush, mainPen, x, y, size, gap, dot, _settings.ShowDot);
    }

    private void DrawByStyle(DrawingContext dc, IBrush brush, Pen pen, double x, double y, double size, double gap, double dot, bool showDot)
    {
        int preset = ParsePresetNumber(_settings.Style);
        double half = size / 2.0;
        double inner = Math.Min(half * 0.72, gap / 2.0);
        double shortHalf = half * 0.62;
        double tiny = Math.Max(3, half * 0.18);
        double corner = Math.Max(5, half * 0.32);

        switch (preset)
        {
            case 1:
                DrawPlus(dc, pen, x, y, half * 0.62, Math.Max(inner, half * 0.20));
                break;
            case 2:
                DrawLineAtAngle(dc, pen, x, y, 0, inner * 1.6, shortHalf);
                DrawLineAtAngle(dc, pen, x, y, 180, inner * 1.6, shortHalf);
                DrawLineAtAngle(dc, pen, x, y, 90, inner * 0.7, shortHalf);
                break;
            case 3:
                DrawDot(dc, brush, x, y, dot, true);
                return;
            case 4:
                DrawSegmentedRing(dc, pen, x, y, half * 0.68, 4, 38);
                break;
            case 5:
                DrawArc(dc, pen, x, y, half * 0.52, 205, 335);
                DrawArc(dc, pen, x, y, half * 0.52, 25, 155);
                break;
            case 6:
                DrawPlus(dc, pen, x, y, half * 0.72, Math.Max(inner * 1.55, half * 0.38));
                break;
            case 7:
                DrawX(dc, pen, x, y, half * 0.62, Math.Max(inner, half * 0.20));
                break;
            case 8:
                DrawX(dc, pen, x, y, half * 0.72, Math.Max(inner * 1.65, half * 0.34));
                break;
            case 9:
                DrawY(dc, pen, x, y, half * 0.72, Math.Max(inner, half * 0.22));
                break;
            case 10:
                DrawFork(dc, pen, x, y, half * 0.72, Math.Max(inner, half * 0.22));
                break;
            case 11:
                dc.DrawEllipse(null, pen, new Point(x, y), half * 0.74, half * 0.74);
                break;
            case 12:
                DrawChevrons(dc, pen, x, y, half * 0.54, half * 0.24, inward: true);
                break;
            case 13:
                DrawChevrons(dc, pen, x, y, half * 0.50, half * 0.26, inward: false);
                break;
            case 14:
                DrawHorizontal(dc, pen, x, y, half * 0.64, Math.Max(inner * 1.45, half * 0.34));
                break;
            case 15:
                DrawHorizontal(dc, pen, x, y, half * 0.72, Math.Max(inner * 1.6, half * 0.40));
                DrawChevronBottom(dc, pen, x, y, half * 0.32, half * 0.18);
                break;
            case 16:
                DrawBrackets(dc, pen, x, y, half * 0.66, half * 0.28);
                break;
            case 17:
                DrawStackedTriangle(dc, pen, x, y, half * 0.78, Math.Max(tiny, half * 0.14));
                break;
            case 18:
                DrawWideBrackets(dc, pen, x, y, half * 0.74, half * 0.26);
                break;
            default:
                DrawPlus(dc, pen, x, y, half * 0.62, Math.Max(inner, half * 0.20));
                break;
        }

        DrawDot(dc, brush, x, y, dot, showDot);
    }

    private static int ParsePresetNumber(string? style)
    {
        const string prefix = "TamAoPreset";
        if (!string.IsNullOrWhiteSpace(style) &&
            style.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
            int.TryParse(style[prefix.Length..], out int number))
        {
            return Math.Clamp(number, 1, 18);
        }

        return 1;
    }

    private static void DrawOpenCircle(DrawingContext dc, Pen pen, double x, double y, double radius, double gapDegrees)
    {
        double gap = Math.Clamp(gapDegrees, 12, 120);
        DrawArc(dc, pen, x, y, radius, gap / 2.0, 180 - gap / 2.0);
        DrawArc(dc, pen, x, y, radius, 180 + gap / 2.0, 360 - gap / 2.0);
    }

    private static void DrawDotHalo(DrawingContext dc, IBrush brush, Pen pen, double x, double y, double dot, double haloRadius)
    {
        dc.DrawEllipse(null, pen, new Point(x, y), Math.Max(2, haloRadius), Math.Max(2, haloRadius));
        DrawDot(dc, brush, x, y, Math.Max(2, dot), true);
    }

    private static void DrawSoftCorners(DrawingContext dc, Pen pen, double x, double y, double half, double len)
    {
        double radius = Math.Max(4, half);
        double span = Math.Clamp(len / Math.Max(1, radius) * 42.0, 14, 34);
        DrawArc(dc, pen, x, y, radius, 45 - span, 45 + span);
        DrawArc(dc, pen, x, y, radius, 135 - span, 135 + span);
        DrawArc(dc, pen, x, y, radius, 225 - span, 225 + span);
        DrawArc(dc, pen, x, y, radius, 315 - span, 315 + span);
    }

    private static void DrawDiamond(DrawingContext dc, Pen pen, double x, double y, double radius, double gap, double notch)
    {
        double top = y - radius;
        double right = x + radius;
        double bottom = y + radius;
        double left = x - radius;
        double inner = Math.Clamp(gap, 0, radius * 0.75);
        double shoulder = Math.Clamp(notch, 2, radius * 0.6);

        dc.DrawLine(pen, new Point(x, top), new Point(x + shoulder, y - inner));
        dc.DrawLine(pen, new Point(x + inner, y - shoulder), new Point(right, y));
        dc.DrawLine(pen, new Point(right, y), new Point(x + inner, y + shoulder));
        dc.DrawLine(pen, new Point(x + shoulder, y + inner), new Point(x, bottom));
        dc.DrawLine(pen, new Point(x, bottom), new Point(x - shoulder, y + inner));
        dc.DrawLine(pen, new Point(x - inner, y + shoulder), new Point(left, y));
        dc.DrawLine(pen, new Point(left, y), new Point(x - inner, y - shoulder));
        dc.DrawLine(pen, new Point(x - shoulder, y - inner), new Point(x, top));
    }

    private static void DrawHorizontal(DrawingContext dc, Pen pen, double x, double y, double half, double halfGap)
    {
        dc.DrawLine(pen, new Point(x - half, y), new Point(x - halfGap, y));
        dc.DrawLine(pen, new Point(x + halfGap, y), new Point(x + half, y));
    }

    private static void DrawPlus(DrawingContext dc, Pen pen, double x, double y, double half, double halfGap)
    {
        DrawHorizontal(dc, pen, x, y, half, halfGap);
        dc.DrawLine(pen, new Point(x, y - half), new Point(x, y - halfGap));
        dc.DrawLine(pen, new Point(x, y + halfGap), new Point(x, y + half));
    }

    private static void DrawX(DrawingContext dc, Pen pen, double x, double y, double half, double halfGap)
    {
        dc.DrawLine(pen, new Point(x - half, y - half), new Point(x - halfGap, y - halfGap));
        dc.DrawLine(pen, new Point(x + halfGap, y + halfGap), new Point(x + half, y + half));
        dc.DrawLine(pen, new Point(x + half, y - half), new Point(x + halfGap, y - halfGap));
        dc.DrawLine(pen, new Point(x - halfGap, y + halfGap), new Point(x - half, y + half));
    }

    private static void DrawY(DrawingContext dc, Pen pen, double x, double y, double half, double halfGap)
    {
        DrawLineAtAngle(dc, pen, x, y, -90, halfGap, half);
        DrawLineAtAngle(dc, pen, x, y, 30, halfGap, half);
        DrawLineAtAngle(dc, pen, x, y, 150, halfGap, half);
    }

    private static void DrawFork(DrawingContext dc, Pen pen, double x, double y, double half, double halfGap)
    {
        DrawLineAtAngle(dc, pen, x, y, 90, halfGap, half);
        DrawLineAtAngle(dc, pen, x, y, -45, halfGap, half);
        DrawLineAtAngle(dc, pen, x, y, -135, halfGap, half);
    }

    private static void DrawCornerPlus(DrawingContext dc, Pen pen, double x, double y, double half, double len)
    {
        dc.DrawLine(pen, new Point(x - half, y), new Point(x - half + len, y));
        dc.DrawLine(pen, new Point(x + half - len, y), new Point(x + half, y));
        dc.DrawLine(pen, new Point(x, y - half), new Point(x, y - half + len));
        dc.DrawLine(pen, new Point(x, y + half - len), new Point(x, y + half));
    }

    private static void DrawChevrons(DrawingContext dc, Pen pen, double x, double y, double half, double len, bool inward)
    {
        double sign = inward ? 1 : -1;
        DrawChevronPair(dc, pen, x - half, y, sign, len);
        DrawChevronPair(dc, pen, x + half, y, -sign, len);
    }

    private static void DrawChevronPair(DrawingContext dc, Pen pen, double x, double y, double direction, double len)
    {
        dc.DrawLine(pen, new Point(x, y), new Point(x + direction * len, y - len * 0.72));
        dc.DrawLine(pen, new Point(x, y), new Point(x + direction * len, y + len * 0.72));
    }

    private static void DrawChevronBottom(DrawingContext dc, Pen pen, double x, double y, double down, double len)
    {
        Point tip = new(x, y + down);
        dc.DrawLine(pen, tip, new Point(x - len, y + down + len));
        dc.DrawLine(pen, tip, new Point(x + len, y + down + len));
    }

    private static void DrawBrackets(DrawingContext dc, Pen pen, double x, double y, double half, double len)
    {
        double left = x - half, right = x + half, top = y - half, bottom = y + half;
        dc.DrawLine(pen, new Point(left, top), new Point(left + len, top));
        dc.DrawLine(pen, new Point(left, top), new Point(left, top + len));
        dc.DrawLine(pen, new Point(right, top), new Point(right - len, top));
        dc.DrawLine(pen, new Point(right, top), new Point(right, top + len));
        dc.DrawLine(pen, new Point(left, bottom), new Point(left + len, bottom));
        dc.DrawLine(pen, new Point(left, bottom), new Point(left, bottom - len));
        dc.DrawLine(pen, new Point(right, bottom), new Point(right - len, bottom));
        dc.DrawLine(pen, new Point(right, bottom), new Point(right, bottom - len));
    }

    private static void DrawWideBrackets(DrawingContext dc, Pen pen, double x, double y, double half, double len)
    {
        dc.DrawLine(pen, new Point(x - half, y - len), new Point(x - half, y + len));
        dc.DrawLine(pen, new Point(x + half, y - len), new Point(x + half, y + len));
        dc.DrawLine(pen, new Point(x - half, y - len), new Point(x - half + len, y - len));
        dc.DrawLine(pen, new Point(x - half, y + len), new Point(x - half + len, y + len));
        dc.DrawLine(pen, new Point(x + half, y - len), new Point(x + half - len, y - len));
        dc.DrawLine(pen, new Point(x + half, y + len), new Point(x + half - len, y + len));
    }

    private static void DrawMicroCorners(DrawingContext dc, Pen pen, double x, double y, double half, double len)
    {
        DrawBrackets(dc, pen, x, y, half, len);
    }

    private static void DrawSharpCorners(DrawingContext dc, Pen pen, double x, double y, double half, double len)
    {
        dc.DrawLine(pen, new Point(x - half, y - half + len), new Point(x - half + len, y - half));
        dc.DrawLine(pen, new Point(x + half - len, y - half), new Point(x + half, y - half + len));
        dc.DrawLine(pen, new Point(x - half, y + half - len), new Point(x - half + len, y + half));
        dc.DrawLine(pen, new Point(x + half - len, y + half), new Point(x + half, y + half - len));
    }

    private static void DrawStackedTriangle(DrawingContext dc, Pen pen, double x, double y, double half, double step)
    {
        dc.DrawLine(pen, new Point(x, y - half), new Point(x, y - step));
        for (int i = 0; i < 5; i++)
        {
            double yy = y + step * (i + 1);
            double span = step * (5 - i);
            dc.DrawLine(pen, new Point(x - span, yy), new Point(x + span, yy));
        }
    }

    private static void DrawLineAtAngle(DrawingContext dc, Pen pen, double x, double y, double angleDegrees, double start, double end)
    {
        double angle = angleDegrees * Math.PI / 180.0;
        Point p1 = new(x + Math.Cos(angle) * start, y + Math.Sin(angle) * start);
        Point p2 = new(x + Math.Cos(angle) * end, y + Math.Sin(angle) * end);
        dc.DrawLine(pen, p1, p2);
    }

    private static void DrawSegmentedRing(DrawingContext dc, Pen pen, double x, double y, double radius, int segments, double gapDegrees)
    {
        double step = 360.0 / segments;
        double arc = Math.Max(6, step - gapDegrees);
        for (int i = 0; i < segments; i++)
        {
            DrawArc(dc, pen, x, y, radius, i * step + gapDegrees / 2.0, i * step + gapDegrees / 2.0 + arc);
        }
    }

    private static void DrawCornerArcs(DrawingContext dc, Pen pen, double x, double y, double radius, double span)
    {
        DrawArc(dc, pen, x, y, radius, 45 - span, 45 + span);
        DrawArc(dc, pen, x, y, radius, 135 - span, 135 + span);
        DrawArc(dc, pen, x, y, radius, 225 - span, 225 + span);
        DrawArc(dc, pen, x, y, radius, 315 - span, 315 + span);
    }

    private static void DrawArc(DrawingContext dc, Pen pen, double x, double y, double radius, double startDegrees, double endDegrees)
    {
        int steps = Math.Max(32, (int)Math.Ceiling(Math.Abs(endDegrees - startDegrees) / 1.0));
        Point previous = PointOnCircle(x, y, radius, startDegrees);
        for (int i = 1; i <= steps; i++)
        {
            double t = startDegrees + (endDegrees - startDegrees) * i / steps;
            Point next = PointOnCircle(x, y, radius, t);
            dc.DrawLine(pen, previous, next);
            previous = next;
        }
    }

    private static Point PointOnCircle(double x, double y, double radius, double degrees)
    {
        double angle = degrees * Math.PI / 180.0;
        return new Point(x + Math.Cos(angle) * radius, y + Math.Sin(angle) * radius);
    }

    private static void DrawDot(DrawingContext dc, IBrush brush, double x, double y, double size, bool visible)
    {
        if (!visible) return;
        dc.DrawEllipse(brush, null, new Point(x, y), size / 2.0, size / 2.0);
    }

    private static IBrush ParseBrush(string value, double opacity)
    {
        try
        {
            if (Color.TryParse(value, out Color color))
            {
                byte alpha = (byte)Math.Clamp((int)Math.Round(255 * opacity), 0, 255);
                return new SolidColorBrush(Color.FromArgb(alpha, color.R, color.G, color.B));
            }
        }
        catch { }
        return new SolidColorBrush(Color.FromArgb((byte)Math.Clamp((int)Math.Round(255 * opacity), 0, 255), 255, 255, 255));
    }

    private static double Clamp(double value, double min, double max)
    {
        if (double.IsNaN(value) || double.IsInfinity(value)) return min;
        return Math.Max(min, Math.Min(max, value));
    }
}
