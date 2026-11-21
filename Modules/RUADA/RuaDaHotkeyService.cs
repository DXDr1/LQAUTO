using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Avalonia.Input;
using Avalonia.Threading;

namespace LQAUTO.Modules.RuaDa;

public sealed class RuaDaHotkeyService : IDisposable
{
    public const uint ModAlt = 0x0001;
    public const uint ModControl = 0x0002;
    public const uint ModShift = 0x0004;
    public const uint ModWin = 0x0008;

    private const int WH_KEYBOARD_LL = 13;
    private const int WM_KEYDOWN = 0x0100;
    private const int WM_SYSKEYDOWN = 0x0104;
    private const int WM_KEYUP = 0x0101;
    private const int WM_SYSKEYUP = 0x0105;

    private static readonly object SyncRoot = new();
    private static readonly List<RuaDaHotkeyService> RegisteredServices = new();
    private static readonly LowLevelKeyboardProc SharedKeyboardProc = KeyboardProc;
    private static nint SharedHook;

    private uint _modifiers;
    private int _virtualKey;
    private bool _registered;
    private bool _pressedLatch;
    private bool _disposed;

    public event Action? Pressed;

    public bool Register(uint modifiers, int virtualKey)
    {
        Unregister();

        if (_disposed || virtualKey <= 0)
            return false;

        _modifiers = modifiers;
        _virtualKey = virtualKey;
        _pressedLatch = false;

        lock (SyncRoot)
        {
            if (SharedHook == 0)
            {
                SharedHook = SetWindowsHookEx(WH_KEYBOARD_LL, SharedKeyboardProc, GetModuleHandle(null), 0);
                if (SharedHook == 0)
                    return false;
            }

            if (!RegisteredServices.Contains(this))
                RegisteredServices.Add(this);

            _registered = true;
            return true;
        }
    }

    public void Unregister()
    {
        lock (SyncRoot)
        {
            RegisteredServices.Remove(this);
            _registered = false;
            _pressedLatch = false;

            if (RegisteredServices.Count == 0 && SharedHook != 0)
            {
                UnhookWindowsHookEx(SharedHook);
                SharedHook = 0;
            }
        }
    }

    private static nint KeyboardProc(int nCode, nuint wParam, nint lParam)
    {
        try
        {
            if (nCode >= 0)
            {
                int message = unchecked((int)wParam);
                KBDLLHOOKSTRUCT info = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);

                RuaDaHotkeyService[] services;
                lock (SyncRoot)
                    services = RegisteredServices.ToArray();

                foreach (RuaDaHotkeyService service in services)
                    service.HandleKeyboardMessage(message, info.vkCode);
            }
        }
        catch
        {
            // Keyboard hooks must never crash the app. Ignore bad hook payloads and keep the chain alive.
        }

        return CallNextHookEx(SharedHook, nCode, wParam, lParam);
    }

    private void HandleKeyboardMessage(int message, int vkCode)
    {
        if (!_registered || _virtualKey <= 0)
            return;

        bool isDown = message is WM_KEYDOWN or WM_SYSKEYDOWN;
        bool isUp = message is WM_KEYUP or WM_SYSKEYUP;

        if (vkCode == _virtualKey)
        {
            if (isDown)
            {
                if (!_pressedLatch && ModifiersMatch())
                {
                    _pressedLatch = true;
                    Dispatcher.UIThread.Post(() =>
                    {
                        try { Pressed?.Invoke(); }
                        catch { }
                    });
                }
            }
            else if (isUp)
            {
                _pressedLatch = false;
            }
        }
        else if (isUp)
        {
            _pressedLatch = false;
        }
    }

    private bool ModifiersMatch()
    {
        bool needCtrl = (_modifiers & ModControl) != 0;
        bool needAlt = (_modifiers & ModAlt) != 0;
        bool needShift = (_modifiers & ModShift) != 0;
        bool needWin = (_modifiers & ModWin) != 0;

        bool ctrl = IsDown(0x11) || IsDown(0xA2) || IsDown(0xA3);
        bool alt = IsDown(0x12) || IsDown(0xA4) || IsDown(0xA5);
        bool shift = IsDown(0x10) || IsDown(0xA0) || IsDown(0xA1);
        bool win = IsDown(0x5B) || IsDown(0x5C);

        return ctrl == needCtrl
            && alt == needAlt
            && shift == needShift
            && win == needWin;
    }

    private static bool IsDown(int virtualKey)
    {
        return (GetAsyncKeyState(virtualKey) & 0x8000) != 0;
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        Unregister();
        Pressed = null;
    }

    public static (uint Modifiers, int VirtualKey, string Display) FromAvaloniaKey(Key key, KeyModifiers modifiers)
    {
        uint nativeModifiers = 0;
        if (modifiers.HasFlag(KeyModifiers.Control)) nativeModifiers |= ModControl;
        if (modifiers.HasFlag(KeyModifiers.Alt)) nativeModifiers |= ModAlt;
        if (modifiers.HasFlag(KeyModifiers.Shift)) nativeModifiers |= ModShift;
        if (modifiers.HasFlag(KeyModifiers.Meta)) nativeModifiers |= ModWin;

        int vk = ToVirtualKey(key);
        string display = BuildDisplay(nativeModifiers, key);
        return (nativeModifiers, vk, display);
    }

    private static string BuildDisplay(uint modifiers, Key key)
    {
        string text = string.Empty;
        if ((modifiers & ModControl) != 0) text += "CTRL + ";
        if ((modifiers & ModAlt) != 0) text += "ALT + ";
        if ((modifiers & ModShift) != 0) text += "SHIFT + ";
        if ((modifiers & ModWin) != 0) text += "WIN + ";
        return text + ToDisplayKey(key);
    }

    private static string ToDisplayKey(Key key)
    {
        string raw = key.ToString().ToUpperInvariant();
        if (raw.StartsWith("D") && raw.Length == 2 && char.IsDigit(raw[1])) return raw[1].ToString();
        if (raw.StartsWith("NUMPAD")) return raw;
        return raw;
    }

    private static int ToVirtualKey(Key key)
    {
        if (key >= Key.A && key <= Key.Z) return 0x41 + (key - Key.A);
        if (key >= Key.D0 && key <= Key.D9) return 0x30 + (key - Key.D0);
        if (key >= Key.NumPad0 && key <= Key.NumPad9) return 0x60 + (key - Key.NumPad0);
        if (key >= Key.F1 && key <= Key.F24) return 0x70 + (key - Key.F1);

        return key switch
        {
            Key.Space => 0x20,
            Key.Enter => 0x0D,
            Key.Tab => 0x09,
            Key.Escape => 0x1B,
            Key.Insert => 0x2D,
            Key.Delete => 0x2E,
            Key.Home => 0x24,
            Key.End => 0x23,
            Key.PageUp => 0x21,
            Key.PageDown => 0x22,
            Key.Left => 0x25,
            Key.Up => 0x26,
            Key.Right => 0x27,
            Key.Down => 0x28,
            Key.OemMinus => 0xBD,
            Key.OemPlus => 0xBB,
            _ => 0
        };
    }

    private delegate nint LowLevelKeyboardProc(int nCode, nuint wParam, nint lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct KBDLLHOOKSTRUCT
    {
        public int vkCode;
        public int scanCode;
        public int flags;
        public int time;
        public nint dwExtraInfo;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern nint SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, nint hMod, uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnhookWindowsHookEx(nint hhk);

    [DllImport("user32.dll")]
    private static extern nint CallNextHookEx(nint hhk, int nCode, nuint wParam, nint lParam);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern nint GetModuleHandle(string? lpModuleName);
}
