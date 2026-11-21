using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using LQAUTO.Core;
using Vortice.Mathematics;

namespace LQAUTO.Modules.TamAo;

public sealed class NativeDirectXCrosshairOverlayWindow : IDisposable
{
    private const string WindowClassName = "LQAUTO.NativeDirectXCrosshairOverlay";
    private const int WsPopup = unchecked((int)0x80000000);
    private const int WsExTransparent = 0x00000020;
    private const int WsExLayered = 0x00080000;
    private const int WsExToolWindow = 0x00000080;
    private const int WsExNoActivate = 0x08000000;
    private const int WsExTopmost = 0x00000008;
    private const int WsExNoRedirectionBitmap = 0x00200000;
    private const int SwShownoactivate = 4;
    private const int SwHide = 0;
    private const int SwpNoActivate = 0x0010;
    private const int SwpShowWindow = 0x0040;
    private const int LwaColorKey = 0x00000001;
    private const uint TransparentColorKey = 0x00010101;
    private static readonly nint HwndTopmost = new(-1);
    private static readonly WndProc SharedWndProc = StaticWindowProcedure;
    private static readonly Dictionary<nint, NativeDirectXCrosshairOverlayWindow> Windows = new();
    private static bool _classRegistered;

    private nint _hwnd;
    private DirectCompositionPrimitiveOverlayRenderer? _compositionRenderer;
    private DirectXHwndPrimitiveRenderer? _renderer;
    private LayeredBitmapPrimitiveOverlayRenderer? _layeredRenderer;
    private bool _usingColorKeyFallback;
    private TamAoSettings _settings = new();
    private int _width = 1;
    private int _height = 1;

    public bool IsVisible { get; private set; }

    public void Show()
    {
        EnsureWindow();
        ApplyBounds();

        ShowWindow(_hwnd, SwShownoactivate);
        IsVisible = true;
        Render();
    }

    public void UpdateSettings(TamAoSettings settings)
    {
        _settings = settings;
        if (_hwnd != 0)
        {
            ApplyBounds();
            ApplyDisplayAffinity();
            Render();
        }
    }

    public void Close()
    {
        IsVisible = false;

        if (_hwnd != 0)
        {
            Windows.Remove(_hwnd);
            ShowWindow(_hwnd, SwHide);
            DestroyWindow(_hwnd);
            _hwnd = 0;
        }

        _renderer?.Dispose();
        _renderer = null;
        _compositionRenderer?.Dispose();
        _compositionRenderer = null;
        _layeredRenderer?.Dispose();
        _layeredRenderer = null;
    }

    private void EnsureWindow()
    {
        if (_hwnd != 0)
        {
            return;
        }

        RegisterWindowClass();

        int exStyle = WsExLayered | WsExTransparent | WsExToolWindow | WsExNoActivate | WsExTopmost;
        _hwnd = CreateWindowEx(
            exStyle,
            WindowClassName,
            "LQAUTO Native DirectX Crosshair",
            WsPopup,
            0,
            0,
            1,
            1,
            0,
            0,
            GetModuleHandle(null),
            0);

        if (_hwnd == 0)
        {
            throw new InvalidOperationException("Cannot create native DirectX crosshair overlay window.");
        }

        Windows[_hwnd] = this;
        ApplyDisplayAffinity();
        LayeredBitmapPrimitiveOverlayRenderer.TryCreate(_hwnd, out _layeredRenderer);
    }

    private void ApplyBounds()
    {
        Avalonia.PixelRect area = OverlayWindowHelper.GetFiveMClientAreaOrPrimary();
        _width = Math.Max(1, area.Width);
        _height = Math.Max(1, area.Height);

        SetWindowPos(_hwnd, HwndTopmost, area.X, area.Y, _width, _height, SwpNoActivate | SwpShowWindow);
    }

    private void Render()
    {
        if (_layeredRenderer == null)
        {
            LayeredBitmapPrimitiveOverlayRenderer.TryCreate(_hwnd, out _layeredRenderer);
        }

        if (_layeredRenderer != null)
        {
            if (!_layeredRenderer.Begin(new Color4(0f, 0f, 0f, 0f)))
            {
                _layeredRenderer.Dispose();
                _layeredRenderer = null;
            }
            else
            {
                DirectXCrosshairRenderer.Draw(_layeredRenderer, _settings, _width, _height);
                _layeredRenderer.End();
                return;
            }
        }

        if (_compositionRenderer == null)
        {
            DirectCompositionPrimitiveOverlayRenderer.TryCreate(_hwnd, out _compositionRenderer);
        }

        if (_compositionRenderer != null)
        {
            bool compositionBegan = _compositionRenderer.Begin(new Color4(0f, 0f, 0f, 0f));
            if (compositionBegan)
            {
                DirectXCrosshairRenderer.Draw(_compositionRenderer, _settings, _width, _height);
                _compositionRenderer.End();
                return;
            }

            _compositionRenderer.Dispose();
            _compositionRenderer = null;
        }

        if (_renderer == null)
        {
            EnableColorKeyFallback();
            if (!DirectXHwndPrimitiveRenderer.TryCreate(_hwnd, out _renderer))
            {
                return;
            }
        }

        Color4 clearColor = new(1f / 255f, 1f / 255f, 1f / 255f, 1f);
        if (!_renderer.Begin(clearColor))
        {
            return;
        }

        DirectXCrosshairRenderer.Draw(_renderer, _settings, _width, _height);
        _renderer.End();
    }

    private void EnableColorKeyFallback()
    {
        if (_usingColorKeyFallback || _hwnd == 0)
        {
            return;
        }

        int style = GetWindowLong(_hwnd, GwlExStyle);
        style &= ~WsExNoRedirectionBitmap;
        style |= WsExLayered | WsExTransparent | WsExNoActivate | WsExToolWindow;
        SetWindowLong(_hwnd, GwlExStyle, style);
        SetLayeredWindowAttributes(_hwnd, TransparentColorKey, 255, LwaColorKey);
        _usingColorKeyFallback = true;
    }

    private void ApplyDisplayAffinity()
    {
        if (_hwnd != 0)
        {
            SetWindowDisplayAffinity(_hwnd, _settings.HideFromCapture ? OverlayWindowHelper.WdaExcludeFromCapture : OverlayWindowHelper.WdaNone);
        }
    }

    private static nint StaticWindowProcedure(nint hwnd, uint message, nint wParam, nint lParam)
    {
        if (Windows.TryGetValue(hwnd, out NativeDirectXCrosshairOverlayWindow? window))
        {
            return window.WindowProcedure(hwnd, message, wParam, lParam);
        }

        return DefWindowProc(hwnd, message, wParam, lParam);
    }

    private nint WindowProcedure(nint hwnd, uint message, nint wParam, nint lParam)
    {
        const uint wmDestroy = 0x0002;
        const uint wmPaint = 0x000F;
        const uint wmMouseActivate = 0x0021;
        const uint wmNcHitTest = 0x0084;
        const int htTransparent = -1;
        const int maNoActivate = 3;

        if (message == wmNcHitTest)
        {
            return htTransparent;
        }

        if (message == wmMouseActivate)
        {
            return maNoActivate;
        }

        if (message == wmPaint)
        {
            Render();
            ValidateRect(hwnd, 0);
            return 0;
        }

        if (message == wmDestroy && hwnd == _hwnd)
        {
            IsVisible = false;
            Windows.Remove(hwnd);
        }

        return DefWindowProc(hwnd, message, wParam, lParam);
    }

    private void RegisterWindowClass()
    {
        if (_classRegistered)
        {
            return;
        }

        WndClass wndClass = new()
        {
            Style = 0,
            LpfnWndProc = Marshal.GetFunctionPointerForDelegate(SharedWndProc),
            HInstance = GetModuleHandle(null),
            LpszClassName = WindowClassName
        };

        ushort atom = RegisterClass(ref wndClass);
        if (atom == 0)
        {
            int error = Marshal.GetLastWin32Error();
            const int errorClassAlreadyExists = 1410;
            if (error != errorClassAlreadyExists)
            {
                throw new InvalidOperationException($"Cannot register native DirectX overlay class. Win32={error}");
            }
        }

        _classRegistered = true;
    }

    public void Dispose()
    {
        Close();
    }

    private delegate nint WndProc(nint hwnd, uint msg, nint wParam, nint lParam);

    private const int GwlExStyle = -20;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WndClass
    {
        public uint Style;
        public nint LpfnWndProc;
        public int ClsExtra;
        public int WndExtra;
        public nint HInstance;
        public nint HIcon;
        public nint HCursor;
        public nint HbrBackground;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string LpszMenuName;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string LpszClassName;
    }

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern ushort RegisterClass(ref WndClass lpWndClass);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern nint CreateWindowEx(int dwExStyle, string lpClassName, string lpWindowName, int dwStyle, int x, int y, int nWidth, int nHeight, nint hWndParent, nint hMenu, nint hInstance, nint lpParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyWindow(nint hWnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(nint hWnd, int nCmdShow);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(nint hWnd, nint hWndInsertAfter, int x, int y, int cx, int cy, int uFlags);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetLayeredWindowAttributes(nint hwnd, uint crKey, byte bAlpha, int dwFlags);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int GetWindowLong(nint hWnd, int nIndex);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int SetWindowLong(nint hWnd, int nIndex, int dwNewLong);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowDisplayAffinity(nint hWnd, uint dwAffinity);

    [DllImport("user32.dll")]
    private static extern nint DefWindowProc(nint hWnd, uint msg, nint wParam, nint lParam);

    [DllImport("user32.dll")]
    private static extern bool ValidateRect(nint hWnd, nint lpRect);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern nint GetModuleHandle(string? lpModuleName);
}
