using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using LQAUTO.Core;
using Vortice.Mathematics;

namespace LQAUTO.Modules.TamAo;

public sealed class DirectXCrosshairPreviewHost : NativeControlHost
{
    private const string WindowClassName = "LQAUTO.DirectXCrosshairPreview";
    private const int WsChild = 0x40000000;
    private const int WsVisible = 0x10000000;
    private const int SwpNoActivate = 0x0010;
    private const int SwpNoZOrder = 0x0004;
    private static readonly WndProc SharedWndProc = StaticWindowProcedure;
    private static readonly Dictionary<nint, DirectXCrosshairPreviewHost> Hosts = new();
    private static bool _classRegistered;

    private DirectXHwndPrimitiveRenderer? _renderer;
    private nint _hwnd;
    private TamAoSettings _settings = new();

    public void UpdateSettings(TamAoSettings settings)
    {
        _settings = settings;
        RenderPreview();
    }

    protected override IPlatformHandle CreateNativeControlCore(IPlatformHandle parent)
    {
        RegisterWindowClass();

        _hwnd = CreateWindowEx(
            0,
            WindowClassName,
            string.Empty,
            WsChild | WsVisible,
            0,
            0,
            Math.Max(1, (int)Math.Round(Bounds.Width)),
            Math.Max(1, (int)Math.Round(Bounds.Height)),
            parent.Handle,
            0,
            GetModuleHandle(null),
            0);

        if (_hwnd == 0)
        {
            throw new InvalidOperationException("Cannot create DirectX crosshair preview host.");
        }

        Hosts[_hwnd] = this;
        DirectXHwndPrimitiveRenderer.TryCreate(_hwnd, out _renderer);
        RenderPreview();

        return new PlatformHandle(_hwnd, "HWND");
    }

    protected override void DestroyNativeControlCore(IPlatformHandle control)
    {
        nint hwnd = control.Handle;
        if (hwnd != 0)
        {
            Hosts.Remove(hwnd);
            DestroyWindow(hwnd);
        }

        _renderer?.Dispose();
        _renderer = null;
        _hwnd = 0;

        base.DestroyNativeControlCore(control);
    }

    protected override Avalonia.Size ArrangeOverride(Avalonia.Size finalSize)
    {
        Avalonia.Size arranged = base.ArrangeOverride(finalSize);
        if (_hwnd != 0)
        {
            int width = Math.Max(1, (int)Math.Round(finalSize.Width));
            int height = Math.Max(1, (int)Math.Round(finalSize.Height));
            SetWindowPos(_hwnd, 0, 0, 0, width, height, SwpNoActivate | SwpNoZOrder);
            RenderPreview();
        }

        return arranged;
    }

    private void RenderPreview()
    {
        if (_hwnd == 0)
        {
            return;
        }

        if (_renderer == null && !DirectXHwndPrimitiveRenderer.TryCreate(_hwnd, out _renderer))
        {
            return;
        }

        GetClientRect(_hwnd, out Rect rect);
        int width = Math.Max(1, rect.Right - rect.Left);
        int height = Math.Max(1, rect.Bottom - rect.Top);
        Color4 background = new(18f / 255f, 18f / 255f, 18f / 255f, 1f);

        if (_renderer!.Begin(background))
        {
            DirectXCrosshairRenderer.Draw(_renderer, _settings, width, height);
            _renderer.End();
        }
    }

    private static nint StaticWindowProcedure(nint hwnd, uint message, nint wParam, nint lParam)
    {
        const uint wmPaint = 0x000F;
        const uint wmSize = 0x0005;
        const uint wmEraseBackground = 0x0014;
        const uint wmDestroy = 0x0002;

        if (Hosts.TryGetValue(hwnd, out DirectXCrosshairPreviewHost? host))
        {
            if (message == wmEraseBackground)
            {
                return 1;
            }

            if (message == wmPaint || message == wmSize)
            {
                host.RenderPreview();
                ValidateRect(hwnd, 0);
                return 0;
            }

            if (message == wmDestroy)
            {
                Hosts.Remove(hwnd);
            }
        }

        return DefWindowProc(hwnd, message, wParam, lParam);
    }

    private static void RegisterWindowClass()
    {
        if (_classRegistered)
        {
            return;
        }

        WndClass wndClass = new()
        {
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
                throw new InvalidOperationException($"Cannot register DirectX preview class. Win32={error}");
            }
        }

        _classRegistered = true;
    }

    private delegate nint WndProc(nint hwnd, uint msg, nint wParam, nint lParam);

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
        public string? LpszMenuName;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string LpszClassName;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern ushort RegisterClass(ref WndClass lpWndClass);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern nint CreateWindowEx(int dwExStyle, string lpClassName, string lpWindowName, int dwStyle, int x, int y, int nWidth, int nHeight, nint hWndParent, nint hMenu, nint hInstance, nint lpParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyWindow(nint hWnd);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(nint hWnd, nint hWndInsertAfter, int x, int y, int cx, int cy, int uFlags);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetClientRect(nint hWnd, out Rect lpRect);

    [DllImport("user32.dll")]
    private static extern nint DefWindowProc(nint hWnd, uint msg, nint wParam, nint lParam);

    [DllImport("user32.dll")]
    private static extern bool ValidateRect(nint hWnd, nint lpRect);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern nint GetModuleHandle(string? lpModuleName);
}
