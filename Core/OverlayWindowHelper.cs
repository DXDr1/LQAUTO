using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using LQAUTO.FiveMServices;

namespace LQAUTO.Core;

public static class OverlayWindowHelper
{
    private const int GwlExStyle = -20;
    private const int WsExTransparent = 0x00000020;
    private const int WsExLayered = 0x00080000;
    private const int WsExToolWindow = 0x00000080;
    private const int WsExNoActivate = 0x08000000;

    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoActivate = 0x0010;
    private const uint SwpNoOwnerZOrder = 0x0200;
    private const int SwRestore = 9;
    private static readonly nint HwndTopmost = new(-1);

    public const uint WdaNone = 0x00000000;
    public const uint WdaExcludeFromCapture = 0x00000011;

    public static PixelRect GetFiveMClientAreaOrPrimary()
    {
        try
        {
            FiveMWindowInfo? window = FiveMTargetService.ResolveWindow();
            if (window != null && window.IsValid && FiveMWindowTracker.IsFiveM(window))
            {
                return new PixelRect(
                    window.ClientX,
                    window.ClientY,
                    Math.Max(1, window.ClientWidth),
                    Math.Max(1, window.ClientHeight));
            }
        }
        catch
        {
        }

        try
        {
            if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop &&
                desktop.MainWindow?.Screens.Primary is { } screen)
            {
                return screen.WorkingArea;
            }
        }
        catch
        {
        }

        return new PixelRect(0, 0, 1920, 1080);
    }

    public static void ApplyFiveMClientBounds(Window window)
    {
        try
        {
            PixelRect area = GetFiveMClientAreaOrPrimary();
            double scale = Math.Max(0.01, window.RenderScaling);

            window.WindowState = WindowState.Normal;
            window.Position = new PixelPoint(area.X, area.Y);
            window.Width = Math.Max(1, area.Width / scale);
            window.Height = Math.Max(1, area.Height / scale);
        }
        catch
        {
        }
    }

    public static void MakeNonActivatingOverlay(Window window, bool clickThrough = true, bool forceTopmost = true)
    {
        try
        {
            nint hwnd = window.TryGetPlatformHandle()?.Handle ?? 0;
            if (hwnd == 0) return;

            int style = GetWindowLong(hwnd, GwlExStyle);
            style |= WsExLayered | WsExToolWindow | WsExNoActivate;
            if (clickThrough)
                style |= WsExTransparent;

            SetWindowLong(hwnd, GwlExStyle, style);

            if (forceTopmost)
                SetWindowPos(hwnd, HwndTopmost, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate | SwpNoOwnerZOrder);

        }
        catch { }
    }

    public static void SetDisplayAffinity(Window window, bool hideFromCapture)
    {
        try
        {
            nint hwnd = window.TryGetPlatformHandle()?.Handle ?? 0;
            if (hwnd == 0) return;
            SetWindowDisplayAffinity(hwnd, hideFromCapture ? WdaExcludeFromCapture : WdaNone);
        }
        catch { }
    }

    public static void SetDisplayAffinityForCurrentProcessWindows(bool hideFromCapture)
    {
        try
        {
            uint processId = (uint)Process.GetCurrentProcess().Id;
            uint affinity = hideFromCapture ? WdaExcludeFromCapture : WdaNone;

            EnumWindows((hwnd, lParam) =>
            {
                _ = GetWindowThreadProcessId(hwnd, out uint windowProcessId);
                if (windowProcessId == processId)
                    _ = SetWindowDisplayAffinity(hwnd, affinity);

                return true;
            }, 0);
        }
        catch { }
    }

    public static void FocusFiveMWindow()
    {
        _ = EnsureFiveMFocusedForInput();
    }

    public static bool EnsureFiveMFocusedForInput()
    {
        try
        {
            FiveMWindowInfo? window = FiveMTargetService.ResolveWindow();
            if (window == null || !window.IsValid || !FiveMWindowTracker.IsFiveM(window))
                return false;

            if (FiveMWindowTracker.IsForeground(window.Handle))
                return false;

            ShowWindow(window.Handle, SwRestore);
            return SetForegroundWindow(window.Handle);
        }
        catch
        {
            return false;
        }
    }

    [DllImport("user32.dll", SetLastError = true)] private static extern int GetWindowLong(nint hWnd, int nIndex);
    [DllImport("user32.dll", SetLastError = true)] private static extern int SetWindowLong(nint hWnd, int nIndex, int dwNewLong);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool SetWindowPos(nint hWnd, nint hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool SetWindowDisplayAffinity(nint hWnd, uint dwAffinity);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc callback, nint lParam);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hWnd, out uint processId);
    [DllImport("user32.dll")] private static extern bool ShowWindow(nint hWnd, int nCmdShow);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint hWnd);

    private delegate bool EnumWindowsProc(nint hWnd, nint lParam);
}
