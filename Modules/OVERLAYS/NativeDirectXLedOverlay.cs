using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using LQAUTO.Core;
using Vortice.Mathematics;

namespace LQAUTO.Modules.Overlays;

public sealed class NativeDirectXLedOverlay : IDisposable
{
    private const string WindowClassName = "LQAUTO.NativeDirectXLedOverlay";
    private const int WsPopup = unchecked((int)0x80000000);
    private const int WsExTransparent = 0x00000020;
    private const int WsExToolWindow = 0x00000080;
    private const int WsExNoActivate = 0x08000000;
    private const int WsExTopmost = 0x00000008;
    private const int SwShownoactivate = 4;
    private const int SwHide = 0;
    private const int SwpNoActivate = 0x0010;
    private const int SwpShowWindow = 0x0040;
    private static readonly nint HwndTopmost = new(-1);
    private static readonly WndProc SharedWndProc = StaticWindowProcedure;
    private static readonly Dictionary<nint, NativeDirectXLedOverlay> Windows = new();
    private static bool _classRegistered;

    private nint _hwnd;
    private DirectCompositionPrimitiveOverlayRenderer? _renderer;
    private bool[] _states = new bool[7];
    private int _width = 1;
    private int _height = 1;
    private bool _disposed;

    public bool Update(int x, int y, int width, int height, bool[] states, bool hideFromCapture)
    {
        if (_disposed)
            return false;

        try
        {
            EnsureWindow();
            if (_renderer == null &&
                !DirectCompositionPrimitiveOverlayRenderer.TryCreate(_hwnd, out _renderer))
            {
                return false;
            }

            _width = Math.Max(1, width);
            _height = Math.Max(1, height);
            Array.Copy(states, _states, Math.Min(states.Length, _states.Length));
            SetWindowPos(_hwnd, HwndTopmost, x, y, _width, _height, SwpNoActivate | SwpShowWindow);
            SetWindowDisplayAffinity(_hwnd, hideFromCapture ? OverlayWindowHelper.WdaExcludeFromCapture : OverlayWindowHelper.WdaNone);
            ShowWindow(_hwnd, SwShownoactivate);
            if (Render())
                return true;

            // A lost/reset graphics device must not leave a stale COM renderer
            // active. Fall back to Avalonia LEDs and retry on the next update.
            DisposeRenderer();
            return false;
        }
        catch
        {
            DisposeRenderer();
            return false;
        }
    }

    public void Hide()
    {
        if (_hwnd != 0)
            ShowWindow(_hwnd, SwHide);
    }

    private bool Render()
    {
        if (_renderer == null || !_renderer.Begin(new Color4(0, 0, 0, 0)))
            return false;

        try
        {
            ReadOnlySpan<Color4> colors =
            [
                new(0.839f, 0.773f, 0.184f, 1),
                new(0.220f, 0.741f, 0.973f, 1),
                new(0.659f, 0.333f, 0.969f, 1),
                new(1.000f, 0.200f, 0.298f, 1),
                new(0.133f, 0.773f, 0.369f, 1),
                new(0.976f, 0.451f, 0.086f, 1),
                new(1.000f, 0.180f, 0.533f, 1)
            ];
            const int indicatorCount = 7;
            const float center = 0.5f;
            const float slotSpacing = 145.0f / 2172.0f;

            float radius = Math.Max(3.0f, _width * 0.01496f);
            // Center equals radius: the LED body touches the top screen edge.
            float cy = radius;

            for (int i = 0; i < indicatorCount; i++)
            {
                // Seven slots are laid out symmetrically around the exact center
                // of the HUD frame: -3, -2, -1, 0, +1, +2, +3.
                float cx = _width * (center + (i - (indicatorCount - 1) * 0.5f) * slotSpacing);
                Color4 color = colors[i];
                if (!_states[i])
                {
                    Fill(cx, cy, radius, Scale(color, 0.30f, 0.62f));
                    Fill(cx - radius * 0.20f, cy - radius * 0.22f, radius * 0.20f, new Color4(0.7f, 0.7f, 0.7f, 0.12f));
                    continue;
                }

                // Concentric additive-looking bloom on the transparent composition surface.
                Fill(cx, cy, radius * 2.55f, WithAlpha(color, 0.035f));
                Fill(cx, cy, radius * 2.05f, WithAlpha(color, 0.060f));
                Fill(cx, cy, radius * 1.65f, WithAlpha(color, 0.105f));
                Fill(cx, cy, radius * 1.32f, WithAlpha(color, 0.190f));
                Fill(cx, cy, radius, WithAlpha(color, 1.0f));
                Fill(cx, cy, radius * 0.72f, Mix(color, new Color4(1, 1, 1, 1), 0.48f));
                Fill(cx - radius * 0.16f, cy - radius * 0.18f, radius * 0.34f, new Color4(1, 1, 1, 0.96f));
                Fill(cx - radius * 0.22f, cy - radius * 0.25f, radius * 0.13f, new Color4(1, 1, 1, 1));
            }

            _renderer.End();
            return true;
        }
        catch
        {
            return false;
        }
    }

    private void Fill(float x, float y, float radius, Color4 color)
        => _renderer!.FillEllipse(x, y, radius, radius, color);

    private static Color4 WithAlpha(Color4 color, float alpha)
        => new(color.R, color.G, color.B, alpha);

    private static Color4 Scale(Color4 color, float brightness, float alpha)
        => new(color.R * brightness, color.G * brightness, color.B * brightness, alpha);

    private static Color4 Mix(Color4 from, Color4 to, float amount)
        => new(
            from.R + (to.R - from.R) * amount,
            from.G + (to.G - from.G) * amount,
            from.B + (to.B - from.B) * amount,
            from.A + (to.A - from.A) * amount);

    private void EnsureWindow()
    {
        if (_hwnd != 0)
            return;

        RegisterWindowClass();
        _hwnd = CreateWindowEx(
            WsExTransparent | WsExToolWindow | WsExNoActivate | WsExTopmost,
            WindowClassName,
            "LQAUTO DirectX LED Overlay",
            WsPopup,
            0, 0, 1, 1, 0, 0, GetModuleHandle(null), 0);

        if (_hwnd == 0)
            throw new InvalidOperationException("Cannot create DirectX LED overlay.");

        Windows[_hwnd] = this;
    }

    private static void RegisterWindowClass()
    {
        if (_classRegistered)
            return;

        WndClass wndClass = new()
        {
            LpfnWndProc = Marshal.GetFunctionPointerForDelegate(SharedWndProc),
            HInstance = GetModuleHandle(null),
            LpszClassName = WindowClassName
        };
        ushort atom = RegisterClass(ref wndClass);
        if (atom == 0 && Marshal.GetLastWin32Error() != 1410)
            throw new InvalidOperationException("Cannot register DirectX LED overlay class.");
        _classRegistered = true;
    }

    private static nint StaticWindowProcedure(nint hwnd, uint message, nint wParam, nint lParam)
    {
        // Keep this HWND as the hit-test target so WM_SETCURSOR reaches us.
        // HTTRANSPARENT forwards WM_SETCURSOR to the clock HWND and Windows
        // restores the arrow cursor over the HUD.
        if (message == 0x0084) return new nint(1);
        if (message == 0x0020)
        {
            SetCursor(0);
            return new nint(1);
        }
        if (message == 0x0021) return new nint(3);
        return DefWindowProc(hwnd, message, wParam, lParam);
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        DisposeRenderer();
        if (_hwnd != 0)
        {
            Windows.Remove(_hwnd);
            DestroyWindow(_hwnd);
            _hwnd = 0;
        }
    }

    private void DisposeRenderer()
    {
        try
        {
            _renderer?.Dispose();
        }
        catch
        {
        }

        _renderer = null;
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
        [MarshalAs(UnmanagedType.LPWStr)] public string? LpszMenuName;
        [MarshalAs(UnmanagedType.LPWStr)] public string LpszClassName;
    }

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern ushort RegisterClass(ref WndClass lpWndClass);
    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern nint CreateWindowEx(int exStyle, string className, string windowName, int style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint param);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyWindow(nint hwnd);
    [DllImport("user32.dll")]
    private static extern bool ShowWindow(nint hwnd, int command);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(nint hwnd, nint insertAfter, int x, int y, int width, int height, int flags);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowDisplayAffinity(nint hwnd, uint affinity);
    [DllImport("user32.dll")]
    private static extern nint SetCursor(nint cursor);
    [DllImport("user32.dll")]
    private static extern nint DefWindowProc(nint hwnd, uint msg, nint wParam, nint lParam);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern nint GetModuleHandle(string? moduleName);
}
