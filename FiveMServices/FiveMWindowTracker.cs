using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace LQAUTO.FiveMServices;

public static class FiveMWindowTracker
{
    public static List<FiveMWindowInfo> GetVisibleWindows()
    {
        List<FiveMWindowInfo> windows = new();

        EnumWindows((hWnd, _) =>
        {
            FiveMWindowInfo? info = TryBuildWindowInfo(hWnd);
            if (info != null)
                windows.Add(info);

            return true;
        }, 0);

        windows.Sort((a, b) => string.Compare(a.ToString(), b.ToString(), StringComparison.OrdinalIgnoreCase));
        return windows;
    }

    public static FiveMWindowInfo? FindFiveMWindow()
    {
        foreach (FiveMWindowInfo window in GetVisibleWindows())
        {
            if (IsFiveM(window))
                return window;
        }

        return null;
    }

    public static FiveMWindowInfo? FindManualWindow(FiveMTargetSettings settings)
    {
        foreach (FiveMWindowInfo window in GetVisibleWindows())
        {
            if (settings.ManualProcessId > 0 && window.ProcessId == settings.ManualProcessId)
                return window;

            if (!string.IsNullOrWhiteSpace(settings.ManualProcessName) &&
                string.Equals(window.ProcessName, settings.ManualProcessName, StringComparison.OrdinalIgnoreCase))
                return window;

            if (!string.IsNullOrWhiteSpace(settings.ManualWindowTitle) &&
                string.Equals(window.Title, settings.ManualWindowTitle, StringComparison.OrdinalIgnoreCase))
                return window;
        }

        return null;
    }

    public static FiveMWindowInfo? Refresh(nint hWnd)
    {
        if (hWnd == 0)
            return null;

        return TryBuildWindowInfo(hWnd);
    }

    public static bool IsForeground(nint hWnd)
    {
        if (hWnd == 0)
            return false;

        nint foreground = GetForegroundWindow();
        return foreground == hWnd;
    }

    public static bool IsFiveM(FiveMWindowInfo window)
    {
        // Auto Detect FiveM chỉ được dựa trên process thật của game.
        // Không dùng window title vì Chrome/Discord/VS Code có thể chứa chữ "FiveM"
        // trong tiêu đề tab và bị nhận nhầm.
        string process = window.ProcessName ?? string.Empty;

        return string.Equals(process, "FiveM", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(process, "FiveM_GTAProcess", StringComparison.OrdinalIgnoreCase) ||
               process.StartsWith("FiveM", StringComparison.OrdinalIgnoreCase) ||
               process.Contains("GTAProcess", StringComparison.OrdinalIgnoreCase);
    }

    private static FiveMWindowInfo? TryBuildWindowInfo(nint hWnd)
    {
        if (hWnd == 0 || !IsWindowVisible(hWnd))
            return null;

        int titleLength = GetWindowTextLength(hWnd);
        StringBuilder titleBuilder = new(Math.Max(titleLength + 1, 256));
        _ = GetWindowText(hWnd, titleBuilder, titleBuilder.Capacity);
        string title = titleBuilder.ToString();

        _ = GetWindowThreadProcessId(hWnd, out int processId);
        string processName = string.Empty;

        try
        {
            using Process process = Process.GetProcessById(processId);
            processName = process.ProcessName;
        }
        catch
        {
        }

        if (!GetClientRect(hWnd, out RECT clientRect))
            return null;

        POINT origin = new() { X = 0, Y = 0 };
        if (!ClientToScreen(hWnd, ref origin))
            return null;

        int width = clientRect.Right - clientRect.Left;
        int height = clientRect.Bottom - clientRect.Top;

        if (width < 100 || height < 100)
            return null;

        return new FiveMWindowInfo
        {
            Handle = hWnd,
            ProcessId = processId,
            ProcessName = processName,
            Title = title,
            ClientX = origin.X,
            ClientY = origin.Y,
            ClientWidth = width,
            ClientHeight = height
        };
    }

    private delegate bool EnumWindowsProc(nint hWnd, nint lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, nint lParam);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(nint hWnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(nint hWnd, StringBuilder lpString, int nMaxCount);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextLength(nint hWnd);

    [DllImport("user32.dll")]
    private static extern int GetWindowThreadProcessId(nint hWnd, out int lpdwProcessId);

    [DllImport("user32.dll")]
    private static extern bool GetClientRect(nint hWnd, out RECT lpRect);

    [DllImport("user32.dll")]
    private static extern bool ClientToScreen(nint hWnd, ref POINT lpPoint);

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }
}
