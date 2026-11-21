using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Vortice.DCommon;
using Vortice.Direct2D1;
using Vortice.DXGI;
using Vortice.Mathematics;

namespace LQAUTO.Core;

public sealed class DirectXHwndPrimitiveRenderer : IPrimitiveOverlayRenderer, IDisposable
{
    private readonly nint _hwnd;
    private readonly ID2D1Factory _factory;
    private ID2D1HwndRenderTarget? _target;
    private ID2D1StrokeStyle? _roundStrokeStyle;
    private int _pixelWidth;
    private int _pixelHeight;

    private DirectXHwndPrimitiveRenderer(nint hwnd, ID2D1Factory factory)
    {
        _hwnd = hwnd;
        _factory = factory;
    }

    public static bool TryCreate(nint hwnd, out DirectXHwndPrimitiveRenderer renderer)
    {
        renderer = null!;

        try
        {
            if (hwnd == 0 || !DirectX12OverlayBackend.IsAvailable)
            {
                return false;
            }

            ID2D1Factory factory = D2D1.D2D1CreateFactory<ID2D1Factory>(FactoryType.SingleThreaded);
            renderer = new DirectXHwndPrimitiveRenderer(hwnd, factory);
            return true;
        }
        catch
        {
            renderer = null!;
            return false;
        }
    }

    public bool Begin(Color4 clearColor)
    {
        try
        {
            EnsureTarget();
            if (_target == null)
            {
                return false;
            }

            _target.BeginDraw();
            _target.AntialiasMode = AntialiasMode.Aliased;
            _target.Clear(clearColor);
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
        GetClientRect(_hwnd, out Rect rect);
        int width = Math.Max(1, rect.Right - rect.Left);
        int height = Math.Max(1, rect.Bottom - rect.Top);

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
            new PixelFormat(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Ignore),
            96,
            96,
            RenderTargetUsage.None,
            FeatureLevel.Default);

        HwndRenderTargetProperties hwndProperties = new()
        {
            Hwnd = _hwnd,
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

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetClientRect(nint hWnd, out Rect lpRect);

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }
}
