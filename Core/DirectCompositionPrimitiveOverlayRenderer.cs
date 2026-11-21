using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Vortice.DCommon;
using Vortice.Direct2D1;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DirectComposition;
using Vortice.DXGI;
using Vortice.Mathematics;

namespace LQAUTO.Core;

public sealed class DirectCompositionPrimitiveOverlayRenderer : IPrimitiveOverlayRenderer, IDisposable
{
    private readonly nint _hwnd;
    private readonly IDCompositionTarget _compositionTarget;
    private readonly IDCompositionVisual _visual;
    private readonly IDXGIFactory2 _dxgiFactory;
    private readonly ID3D11Device _d3dDevice;
    private readonly ID3D11DeviceContext _d3dContext;
    private readonly ID2D1Factory _d2dFactory;
    private readonly ID2D1DeviceContext _d2dContext;
    private IDXGISwapChain1? _swapChain;
    private ID2D1Bitmap1? _targetBitmap;
    private ID2D1StrokeStyle? _roundStrokeStyle;
    private int _pixelWidth;
    private int _pixelHeight;

    private DirectCompositionPrimitiveOverlayRenderer(
        nint hwnd,
        IDCompositionTarget compositionTarget,
        IDCompositionVisual visual,
        IDXGIFactory2 dxgiFactory,
        ID3D11Device d3dDevice,
        ID3D11DeviceContext d3dContext,
        ID2D1Factory d2dFactory,
        ID2D1DeviceContext d2dContext)
    {
        _hwnd = hwnd;
        _compositionTarget = compositionTarget;
        _visual = visual;
        _dxgiFactory = dxgiFactory;
        _d3dDevice = d3dDevice;
        _d3dContext = d3dContext;
        _d2dFactory = d2dFactory;
        _d2dContext = d2dContext;
    }

    public static bool TryCreate(nint hwnd, out DirectCompositionPrimitiveOverlayRenderer renderer)
    {
        renderer = null!;

        try
        {
            if (hwnd == 0 || !DirectX12OverlayBackend.TryGetShared(out DirectX12OverlayBackend backend))
            {
                return false;
            }

            ID3D11Device d3dDevice = D3D11.D3D11CreateDevice(
                DriverType.Hardware,
                DeviceCreationFlags.BgraSupport,
                Vortice.Direct3D.FeatureLevel.Level_11_1,
                Vortice.Direct3D.FeatureLevel.Level_11_0,
                Vortice.Direct3D.FeatureLevel.Level_10_1);
            ID3D11DeviceContext d3dContext = d3dDevice.ImmediateContext;

            ID2D1Factory d2dFactory = D2D1.D2D1CreateFactory<ID2D1Factory>(FactoryType.SingleThreaded);

            backend.CompositionDevice.CreateTargetForHwnd(hwnd, true, out IDCompositionTarget target);
            backend.CompositionDevice.CreateVisual(out IDCompositionVisual visual);
            target.SetRoot(visual);
            backend.CompositionDevice.Commit();

            IDXGISurface seedSurface = CreateSeedSurface(backend.DxgiFactory, d3dDevice);
            ID2D1DeviceContext d2dContext = D2D1.D2D1CreateDeviceContext(seedSurface, null);
            seedSurface.Dispose();

            renderer = new DirectCompositionPrimitiveOverlayRenderer(
                hwnd,
                target,
                visual,
                backend.DxgiFactory,
                d3dDevice,
                d3dContext,
                d2dFactory,
                d2dContext);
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
            if (_swapChain == null || _targetBitmap == null)
            {
                return false;
            }

            _d2dContext.Target = _targetBitmap;
            _d2dContext.BeginDraw();
            _d2dContext.AntialiasMode = AntialiasMode.PerPrimitive;
            _d2dContext.Clear(clearColor);
            return true;
        }
        catch
        {
            RecreateTarget();
            return false;
        }
    }

    public void End()
    {
        try
        {
            _d2dContext.EndDraw();
            _swapChain?.Present(0, PresentFlags.None);

            if (DirectX12OverlayBackend.TryGetShared(out DirectX12OverlayBackend backend))
            {
                backend.CompositionDevice.Commit();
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
        using ID2D1SolidColorBrush brush = _d2dContext.CreateSolidColorBrush(color);
        _d2dContext.DrawEllipse(new Ellipse(new Vector2(x, y), radiusX, radiusY), brush, Math.Max(1, thickness));
    }

    public void FillEllipse(float x, float y, float radiusX, float radiusY, Color4 color)
    {
        using ID2D1SolidColorBrush brush = _d2dContext.CreateSolidColorBrush(color);
        _d2dContext.FillEllipse(new Ellipse(new Vector2(x, y), radiusX, radiusY), brush);
    }

    public void DrawPath(ReadOnlySpan<Vector2> points, Color4 color, float thickness, bool close = false)
    {
        if (points.Length < 2)
        {
            return;
        }

        using ID2D1PathGeometry geometry = _d2dFactory.CreatePathGeometry();
        using ID2D1GeometrySink sink = geometry.Open();
        sink.BeginFigure(points[0], FigureBegin.Hollow);

        for (int i = 1; i < points.Length; i++)
        {
            sink.AddLine(points[i]);
        }

        sink.EndFigure(close ? FigureEnd.Closed : FigureEnd.Open);
        sink.Close();

        using ID2D1SolidColorBrush brush = _d2dContext.CreateSolidColorBrush(color);
        _d2dContext.DrawGeometry(geometry, brush, Math.Max(1, thickness), GetRoundStrokeStyle());
    }

    public void FillPath(ReadOnlySpan<Vector2> points, Color4 color)
    {
        if (points.Length < 3)
        {
            return;
        }

        using ID2D1PathGeometry geometry = _d2dFactory.CreatePathGeometry();
        using ID2D1GeometrySink sink = geometry.Open();
        sink.BeginFigure(points[0], FigureBegin.Filled);

        for (int i = 1; i < points.Length; i++)
        {
            sink.AddLine(points[i]);
        }

        sink.EndFigure(FigureEnd.Closed);
        sink.Close();

        using ID2D1SolidColorBrush brush = _d2dContext.CreateSolidColorBrush(color);
        _d2dContext.FillGeometry(geometry, brush);
    }

    private void EnsureTarget()
    {
        GetClientRect(_hwnd, out Rect rect);
        int width = Math.Max(1, rect.Right - rect.Left);
        int height = Math.Max(1, rect.Bottom - rect.Top);

        if (_swapChain != null && _targetBitmap != null && width == _pixelWidth && height == _pixelHeight)
        {
            return;
        }

        RecreateTarget();
        _pixelWidth = width;
        _pixelHeight = height;

        SwapChainDescription1 description = new()
        {
            Width = (uint)width,
            Height = (uint)height,
            Format = Format.B8G8R8A8_UNorm,
            Stereo = false,
            SampleDescription = new SampleDescription(1, 0),
            BufferUsage = Usage.RenderTargetOutput,
            BufferCount = 2,
            Scaling = Scaling.Stretch,
            SwapEffect = SwapEffect.FlipSequential,
            AlphaMode = Vortice.DXGI.AlphaMode.Premultiplied
        };

        _swapChain = _dxgiFactory.CreateSwapChainForComposition(_d3dDevice, description, null);
        _visual.SetContent(_swapChain);

        using IDXGISurface surface = _swapChain.GetBuffer<IDXGISurface>(0);
        BitmapProperties1 bitmapProperties = new(
            new Vortice.DCommon.PixelFormat(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied),
            96,
            96,
            BitmapOptions.Target | BitmapOptions.CannotDraw);

        _targetBitmap = _d2dContext.CreateBitmapFromDxgiSurface(surface, bitmapProperties);
    }

    private static IDXGISurface CreateSeedSurface(IDXGIFactory2 factory, ID3D11Device device)
    {
        SwapChainDescription1 description = new()
        {
            Width = 1,
            Height = 1,
            Format = Format.B8G8R8A8_UNorm,
            Stereo = false,
            SampleDescription = new SampleDescription(1, 0),
            BufferUsage = Usage.RenderTargetOutput,
            BufferCount = 2,
            Scaling = Scaling.Stretch,
            SwapEffect = SwapEffect.FlipSequential,
            AlphaMode = Vortice.DXGI.AlphaMode.Premultiplied
        };

        using IDXGISwapChain1 swapChain = factory.CreateSwapChainForComposition(device, description, null);
        return swapChain.GetBuffer<IDXGISurface>(0);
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

        _roundStrokeStyle = _d2dFactory.CreateStrokeStyle(properties);
        return _roundStrokeStyle;
    }

    private void RecreateTarget()
    {
        _targetBitmap?.Dispose();
        _targetBitmap = null;
        _swapChain?.Dispose();
        _swapChain = null;
        _pixelWidth = 0;
        _pixelHeight = 0;
    }

    public void Dispose()
    {
        RecreateTarget();
        _roundStrokeStyle?.Dispose();
        _d2dContext.Dispose();
        _d2dFactory.Dispose();
        _compositionTarget.Dispose();
        _visual.Dispose();
        _d3dContext.Dispose();
        _d3dDevice.Dispose();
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
