using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Numerics;
using System.Runtime.InteropServices;
using Vortice.Mathematics;

namespace LQAUTO.Core;

public sealed class LayeredBitmapPrimitiveOverlayRenderer : IPrimitiveOverlayRenderer, IDisposable
{
    private readonly nint _hwnd;
    private Bitmap? _bitmap;
    private Graphics? _graphics;
    private int _width;
    private int _height;

    private LayeredBitmapPrimitiveOverlayRenderer(nint hwnd)
    {
        _hwnd = hwnd;
    }

    public static bool TryCreate(nint hwnd, out LayeredBitmapPrimitiveOverlayRenderer renderer)
    {
        renderer = null!;
        if (hwnd == 0)
        {
            return false;
        }

        renderer = new LayeredBitmapPrimitiveOverlayRenderer(hwnd);
        return true;
    }

    public bool Begin(Color4 clearColor)
    {
        try
        {
            GetClientRect(_hwnd, out Rect rect);
            int width = Math.Max(1, rect.Right - rect.Left);
            int height = Math.Max(1, rect.Bottom - rect.Top);

            if (_bitmap == null || width != _width || height != _height)
            {
                _graphics?.Dispose();
                _bitmap?.Dispose();
                _width = width;
                _height = height;
                _bitmap = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
                _graphics = Graphics.FromImage(_bitmap);
                _graphics.SmoothingMode = SmoothingMode.AntiAlias;
                _graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
                _graphics.CompositingQuality = CompositingQuality.HighQuality;
            }

            _graphics!.CompositingMode = CompositingMode.SourceCopy;
            _graphics.Clear(ToDrawingColor(clearColor));
            _graphics.CompositingMode = CompositingMode.SourceOver;
            return true;
        }
        catch
        {
            return false;
        }
    }

    public void End()
    {
        if (_bitmap == null)
        {
            return;
        }

        nint screenDc = GetDC(0);
        nint memoryDc = CreateCompatibleDC(screenDc);
        nint bitmapHandle = _bitmap.GetHbitmap(System.Drawing.Color.FromArgb(0));
        nint oldBitmap = SelectObject(memoryDc, bitmapHandle);

        try
        {
            GetWindowRect(_hwnd, out Rect windowRect);
            PointStruct destination = new(windowRect.Left, windowRect.Top);
            SizeStruct size = new(_width, _height);
            PointStruct source = new(0, 0);
            BlendFunction blend = new()
            {
                BlendOp = 0,
                BlendFlags = 0,
                SourceConstantAlpha = 255,
                AlphaFormat = 1
            };

            UpdateLayeredWindow(_hwnd, screenDc, ref destination, ref size, memoryDc, ref source, 0, ref blend, 2);
        }
        finally
        {
            SelectObject(memoryDc, oldBitmap);
            DeleteObject(bitmapHandle);
            DeleteDC(memoryDc);
            ReleaseDC(0, screenDc);
        }
    }

    public void DrawLine(float x1, float y1, float x2, float y2, Color4 color, float thickness)
    {
        DrawPath(stackalloc Vector2[] { new(x1, y1), new(x2, y2) }, color, thickness);
    }

    public void DrawEllipse(float x, float y, float radiusX, float radiusY, Color4 color, float thickness)
    {
        if (_graphics == null)
        {
            return;
        }

        using Pen pen = CreatePen(color, thickness);
        _graphics.DrawEllipse(pen, x - radiusX, y - radiusY, radiusX * 2, radiusY * 2);
    }

    public void FillEllipse(float x, float y, float radiusX, float radiusY, Color4 color)
    {
        if (_graphics == null)
        {
            return;
        }

        using SolidBrush brush = new(ToDrawingColor(color));
        _graphics.FillEllipse(brush, x - radiusX, y - radiusY, radiusX * 2, radiusY * 2);
    }

    public void DrawPath(ReadOnlySpan<Vector2> points, Color4 color, float thickness, bool close = false)
    {
        if (_graphics == null || points.Length < 2)
        {
            return;
        }

        using GraphicsPath path = new();
        path.StartFigure();
        for (int i = 1; i < points.Length; i++)
        {
            path.AddLine(points[i - 1].X, points[i - 1].Y, points[i].X, points[i].Y);
        }

        if (close)
        {
            path.CloseFigure();
        }

        using Pen pen = CreatePen(color, thickness);
        _graphics.DrawPath(pen, path);
    }

    public void FillPath(ReadOnlySpan<Vector2> points, Color4 color)
    {
        if (_graphics == null || points.Length < 3)
        {
            return;
        }

        using GraphicsPath path = new();
        path.StartFigure();
        for (int i = 1; i < points.Length; i++)
        {
            path.AddLine(points[i - 1].X, points[i - 1].Y, points[i].X, points[i].Y);
        }

        path.CloseFigure();

        using SolidBrush brush = new(ToDrawingColor(color));
        _graphics.FillPath(brush, path);
    }

    private static Pen CreatePen(Color4 color, float thickness)
    {
        Pen pen = new(ToDrawingColor(color), Math.Max(1, thickness))
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round
        };
        return pen;
    }

    private static System.Drawing.Color ToDrawingColor(Color4 color)
    {
        return System.Drawing.Color.FromArgb(
            (int)Math.Round(Math.Clamp(color.A, 0, 1) * 255),
            (int)Math.Round(Math.Clamp(color.R, 0, 1) * 255),
            (int)Math.Round(Math.Clamp(color.G, 0, 1) * 255),
            (int)Math.Round(Math.Clamp(color.B, 0, 1) * 255));
    }

    public void Dispose()
    {
        _graphics?.Dispose();
        _bitmap?.Dispose();
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetClientRect(nint hWnd, out Rect lpRect);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetWindowRect(nint hWnd, out Rect lpRect);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern nint GetDC(nint hWnd);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int ReleaseDC(nint hWnd, nint hDC);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern nint CreateCompatibleDC(nint hdc);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern bool DeleteDC(nint hdc);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern nint SelectObject(nint hdc, nint hgdiobj);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern bool DeleteObject(nint hObject);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UpdateLayeredWindow(nint hwnd, nint hdcDst, ref PointStruct pptDst, ref SizeStruct psize, nint hdcSrc, ref PointStruct pptSrc, int crKey, ref BlendFunction pblend, int dwFlags);

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PointStruct
    {
        public int X;
        public int Y;

        public PointStruct(int x, int y)
        {
            X = x;
            Y = y;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SizeStruct
    {
        public int Cx;
        public int Cy;

        public SizeStruct(int cx, int cy)
        {
            Cx = cx;
            Cy = cy;
        }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct BlendFunction
    {
        public byte BlendOp;
        public byte BlendFlags;
        public byte SourceConstantAlpha;
        public byte AlphaFormat;
    }
}
