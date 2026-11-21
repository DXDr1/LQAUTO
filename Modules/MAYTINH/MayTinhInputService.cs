using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using LQAUTO.Core;

namespace LQAUTO.Modules.MayTinh;

public static class MayTinhInputService
{
    private const byte VK_BACK = 0x08;
    private const byte VK_CONTROL = 0x11;
    private const byte VK_A = 0x41;
    private const byte VK_B = 0x42;
    private const byte VK_C = 0x43;
    private const byte VK_D = 0x44;
    private const byte VK_E = 0x45;
    private const byte VK_F = 0x46;
    private const byte VK_G = 0x47;
    private const byte VK_H = 0x48;
    private const byte VK_I = 0x49;
    private const byte VK_J = 0x4A;
    private const byte VK_K = 0x4B;
    private const byte VK_L = 0x4C;
    private const byte VK_M = 0x4D;
    private const byte VK_N = 0x4E;
    private const byte VK_O = 0x4F;
    private const byte VK_P = 0x50;
    private const byte VK_Q = 0x51;
    private const byte VK_R = 0x52;
    private const byte VK_S = 0x53;
    private const byte VK_T = 0x54;
    private const byte VK_U = 0x55;
    private const byte VK_V = 0x56;
    private const byte VK_W = 0x57;
    private const byte VK_X = 0x58;
    private const byte VK_Y = 0x59;
    private const byte VK_Z = 0x5A;

    private const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
    private const uint MOUSEEVENTF_LEFTUP = 0x0004;
    private const uint KEYEVENTF_KEYUP = 0x0002;

    private static readonly Dictionary<char, byte> LetterKeys = new()
    {
        ['A'] = VK_A,
        ['B'] = VK_B,
        ['C'] = VK_C,
        ['D'] = VK_D,
        ['E'] = VK_E,
        ['F'] = VK_F,
        ['G'] = VK_G,
        ['H'] = VK_H,
        ['I'] = VK_I,
        ['J'] = VK_J,
        ['K'] = VK_K,
        ['L'] = VK_L,
        ['M'] = VK_M,
        ['N'] = VK_N,
        ['O'] = VK_O,
        ['P'] = VK_P,
        ['Q'] = VK_Q,
        ['R'] = VK_R,
        ['S'] = VK_S,
        ['T'] = VK_T,
        ['U'] = VK_U,
        ['V'] = VK_V,
        ['W'] = VK_W,
        ['X'] = VK_X,
        ['Y'] = VK_Y,
        ['Z'] = VK_Z
    };

    public static async Task ClickAsync(int x, int y, CancellationToken token)
    {
        FocusFiveMBeforeInput();
        SetCursorPos(x, y);
        await Task.Delay(Random.Shared.Next(5, 16), token);

        SendMouseFlags(MOUSEEVENTF_LEFTDOWN);
        await Task.Delay(Random.Shared.Next(15, 31), token);
        SendMouseFlags(MOUSEEVENTF_LEFTUP);
    }

    public static async Task DoubleClickAsync(int x, int y, CancellationToken token)
    {
        await ClickAsync(x, y, token);
        await Task.Delay(Random.Shared.Next(35, 71), token);
        await ClickAsync(x, y, token);
    }

    public static Task ClearSelectedTextAsync(CancellationToken token)
    {
        return PressKeyAsync(VK_BACK, token);
    }

    public static async Task SelectAllAndClearTextAsync(CancellationToken token)
    {
        FocusFiveMBeforeInput();

        try
        {
            keybd_event(VK_CONTROL, 0, 0, 0);
            await Task.Delay(Random.Shared.Next(10, 21), token);
            await PressKeyAsync(VK_A, token, ignoreGlobalCooldown: true);
            await Task.Delay(Random.Shared.Next(10, 21), token);
        }
        finally
        {
            keybd_event(VK_CONTROL, 0, KEYEVENTF_KEYUP, 0);
        }

        await Task.Delay(Random.Shared.Next(10, 26), token);
        await PressKeyAsync(VK_BACK, token);
    }

    public static async Task TypeTextAsync(string text, int minDelayMs, int maxDelayMs, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        if (minDelayMs < 0)
        {
            minDelayMs = 0;
        }

        if (maxDelayMs < minDelayMs)
        {
            maxDelayMs = minDelayMs;
        }

        foreach (char character in text.Trim().ToUpperInvariant())
        {
            token.ThrowIfCancellationRequested();

            if (!LetterKeys.TryGetValue(character, out byte virtualKey))
            {
                continue;
            }

            await PressKeyAsync(virtualKey, token);

            int delay = minDelayMs == maxDelayMs
                ? minDelayMs
                : Random.Shared.Next(minDelayMs, maxDelayMs + 1);

            if (delay > 0)
            {
                await Task.Delay(delay, token);
            }
        }
    }

    private static async Task PressKeyAsync(byte virtualKey, CancellationToken token, bool ignoreGlobalCooldown = false)
    {
        FocusFiveMBeforeInput();
        keybd_event(virtualKey, 0, 0, 0);
        await Task.Delay(Random.Shared.Next(10, 31), token);
        keybd_event(virtualKey, 0, KEYEVENTF_KEYUP, 0);
    }

    private static void FocusFiveMBeforeInput()
    {
        OverlayWindowHelper.EnsureFiveMFocusedForInput();
    }

    private static void SendMouseFlags(uint flags)
    {
        mouse_event(flags, 0, 0, 0, 0);
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, nuint dwExtraInfo);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetCursorPos(int x, int y);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern void mouse_event(uint dwFlags, uint dx, uint dy, uint dwData, nuint dwExtraInfo);
}
