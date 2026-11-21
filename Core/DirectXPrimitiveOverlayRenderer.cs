using System;
using System.Numerics;
using Avalonia.Controls;
using Vortice.DCommon;
using Vortice.Direct2D1;
using Vortice.DXGI;
using Vortice.Mathematics;

namespace LQAUTO.Core;

public sealed class DirectXPrimitiveOverlayRenderer : IPrimitiveOverlayRenderer, IDisposable
{
    private readonly Window _window;
    private readonly ID2D1Factory _factory;
    private ID2D1HwndRenderTarget? _target;
    private ID2D1StrokeStyle? _roundStrokeStyle;
    private int _pixelWidth;
    private int _pixelHeight;

    private DirectXPrimitiveOverlayRenderer(Window window, ID2D1Factory factory)
    {
        _window = window;
        _factory = factory;
    }

    public static bool TryCreate(Window window, out DirectXPrimitiveOverlayRenderer renderer)
    {
        renderer = null!;

        try
        {
            if (!DirectX12OverlayBackend.IsAvailable)
            {
                return false;
            }

            ID2D1Factory factory = D2D1.D2D1CreateFactory<ID2D1Factory>(FactoryType.SingleThreaded);
            renderer = new DirectXPrimitiveOverlayRenderer(window, factory);
            return true;
        }
        catch
        {
            renderer = null!;
            return false;
        }
    }

    public bool Begin()
    {
        try
        {
            EnsureTarget();
            if (_target == null)
            {
                return false;
            }

            _target.BeginDraw();
            _target.AntialiasMode = AntialiasMode.PerPrimitive;
            _target.Clear(new Color4(0, 0, 0, 0));
            return true;
        }
        catch
        {
            return false;
        }
    }

    public void End()
    {
        try
        {
            if (_target != null)
            {
                ulong tag1 = 0;
                ulong tag2 = 0;
                _target.EndDraw(out tag1, out tag2);
            }
        }
        catch
        {
            RecreateTarget();
        }
    }

    public void DrawLine(float x1, float y1, float x2, float y2, Color4 color, float thickness)
    {
        DrawPath(stackalloc Vector2[] { new(x1, y1), new(x2, y2) }, color, thickness);
    }

    public void DrawRectangle(float x, float y, float width, float height, Color4 color, float thickness)
    {
        if (_target == null)
        {
            return;
        }

        using ID2D1SolidColorBrush brush = _target.CreateSolidColorBrush(color);
        _target.DrawRectangle(new Vortice.RawRectF(x, y, x + width, y + height), brush, Math.Max(1, thickness));
    }

    public void FillRectangle(float x, float y, float width, float height, Color4 color)
    {
        if (_target == null)
        {
            return;
        }

        using ID2D1SolidColorBrush brush = _target.CreateSolidColorBrush(color);
        _target.FillRectangle(new Vortice.RawRectF(x, y, x + width, y + height), brush);
    }

    public void DrawEllipse(float x, float y, float radiusX, float radiusY, Color4 color, float thickness)
    {
        if (_target == null)
        {
            return;
        }

        using ID2D1SolidColorBrush brush = _target.CreateSolidColorBrush(color);
        _target.DrawEllipse(new Ellipse(new Vector2(x, y), radiusX, radiusY), brush, Math.Max(1, thickness));
    }

    public void FillEllipse(float x, float y, float radiusX, float radiusY, Color4 color)
    {
        if (_target == null)
        {
            return;
        }

        using ID2D1SolidColorBrush brush = _target.CreateSolidColorBrush(color);
        _target.FillEllipse(new Ellipse(new Vector2(x, y), radiusX, radiusY), brush);
    }

    public void DrawPath(ReadOnlySpan<Vector2> points, Color4 color, float thickness, bool close = false)
    {
        if (_target == null || points.Length < 2)
        {
            return;
        }

        using ID2D1PathGeometry geometry = _factory.CreatePathGeometry();
        using ID2D1GeometrySink sink = geometry.Open();
        sink.BeginFigure(points[0], FigureBegin.Hollow);

        for (int i = 1; i < points.Length; i++)
        {
            sink.AddLine(points[i]);
        }

        sink.EndFigure(close ? FigureEnd.Closed : FigureEnd.Open);
        sink.Close();

        using ID2D1SolidColorBrush brush = _target.CreateSolidColorBrush(color);
        _target.DrawGeometry(geometry, brush, Math.Max(1, thickness), GetRoundStrokeStyle());
    }

    public void FillPath(ReadOnlySpan<Vector2> points, Color4 color)
    {
        if (_target == null || points.Length < 3)
        {
            return;
        }

        using ID2D1PathGeometry geometry = _factory.CreatePathGeometry();
        using ID2D1GeometrySink sink = geometry.Open();
        sink.BeginFigure(points[0], FigureBegin.Filled);

        for (int i = 1; i < points.Length; i++)
        {
            sink.AddLine(points[i]);
        }

        sink.EndFigure(FigureEnd.Closed);
        sink.Close();

        using ID2D1SolidColorBrush brush = _target.CreateSolidColorBrush(color);
        _target.FillGeometry(geometry, brush);
    }

    private ID2D1StrokeStyle GetRoundStrokeStyle()
    {
        if (_roundStrokeStyle != null)
        {
            return _roundStrokeStyle;
        }

        StrokeStyleProperties properties = new()
        {
            StartCap = CapStyle.Round,
            EndCap = CapStyle.Round,
            DashCap = CapStyle.Round,
            LineJoin = LineJoin.Round,
            MiterLimit = 1.0f,
            DashStyle = DashStyle.Solid,
            DashOffset = 0
        };

        _roundStrokeStyle = _factory.CreateStrokeStyle(properties);
        return _roundStrokeStyle;
    }

    private void EnsureTarget()
    {
        nint hwnd = _window.TryGetPlatformHandle()?.Handle ?? 0;
        if (hwnd == 0)
        {
            return;
        }

        double scale = Math.Max(0.01, _window.RenderScaling);
        int width = Math.Max(1, (int)Math.Round(_window.Bounds.Width * scale));
        int height = Math.Max(1, (int)Math.Round(_window.Bounds.Height * scale));

        if (_target != null && width == _pixelWidth && height == _pixelHeight)
        {
            return;
        }

        _target?.Dispose();
        _target = null;
        _pixelWidth = width;
        _pixelHeight = height;

        RenderTargetProperties renderTargetProperties = new(
            RenderTargetType.Hardware,
            new PixelFormat(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied),
            96,
            96,
            RenderTargetUsage.None,
            FeatureLevel.Default);

        HwndRenderTargetProperties hwndProperties = new()
        {
            Hwnd = hwnd,
            PixelSize = new SizeI(width, height),
            PresentOptions = PresentOptions.Immediately
        };

        _target = _factory.CreateHwndRenderTarget(renderTargetProperties, hwndProperties);
    }

    private void RecreateTarget()
    {
        _target?.Dispose();
        _target = null;
        _pixelWidth = 0;
        _pixelHeight = 0;
    }

    public void Dispose()
    {
        _target?.Dispose();
        _roundStrokeStyle?.Dispose();
        _factory.Dispose();
    }
}
