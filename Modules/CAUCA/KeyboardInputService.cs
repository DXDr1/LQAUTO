using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using LQAUTO.Core;

namespace LQAUTO.Modules.CauCa;

public static class KeyboardInputService
{
    private static readonly SemaphoreSlim InputLock = new(1, 1);
    private const byte VK_LEFT = 0x25;
    private const byte VK_UP = 0x26;
    private const byte VK_RIGHT = 0x27;
    private const byte VK_DOWN = 0x28;

    private const byte VK_D0 = 0x30;
    private const byte VK_D1 = 0x31;
    private const byte VK_D2 = 0x32;
    private const byte VK_D3 = 0x33;
    private const byte VK_D4 = 0x34;
    private const byte VK_D5 = 0x35;
    private const byte VK_D6 = 0x36;
    private const byte VK_D7 = 0x37;
    private const byte VK_D8 = 0x38;
    private const byte VK_D9 = 0x39;

    private const byte VK_NUMPAD0 = 0x60;
    private const byte VK_NUMPAD1 = 0x61;
    private const byte VK_NUMPAD2 = 0x62;
    private const byte VK_NUMPAD3 = 0x63;
    private const byte VK_NUMPAD4 = 0x64;
    private const byte VK_NUMPAD5 = 0x65;
    private const byte VK_NUMPAD6 = 0x66;
    private const byte VK_NUMPAD7 = 0x67;
    private const byte VK_NUMPAD8 = 0x68;
    private const byte VK_NUMPAD9 = 0x69;

    private const byte SC_D1 = 0x02;
    private const byte SC_D2 = 0x03;
    private const byte SC_D3 = 0x04;
    private const byte SC_D4 = 0x05;
    private const byte SC_D5 = 0x06;
    private const byte SC_D6 = 0x07;
    private const byte SC_D7 = 0x08;
    private const byte SC_D8 = 0x09;
    private const byte SC_D9 = 0x0A;
    private const byte SC_D0 = 0x0B;

    private const byte SC_NUMPAD7 = 0x47;
    private const byte SC_NUMPAD8 = 0x48;
    private const byte SC_NUMPAD9 = 0x49;
    private const byte SC_NUMPAD4 = 0x4B;
    private const byte SC_NUMPAD5 = 0x4C;
    private const byte SC_NUMPAD6 = 0x4D;
    private const byte SC_NUMPAD1 = 0x4F;
    private const byte SC_NUMPAD2 = 0x50;
    private const byte SC_NUMPAD3 = 0x51;
    private const byte SC_NUMPAD0 = 0x52;

    private const byte VK_ENTER = 0x0D;
    private const byte VK_SPACE = 0x20;
    private const byte VK_ESC = 0x1B;
    private const byte VK_E = 0x45;

    private const byte SC_ENTER = 0x1C;
    private const byte SC_SPACE = 0x39;
    private const byte SC_ESC = 0x01;
    private const byte SC_E = 0x12;

    private const uint KEYEVENTF_KEYUP = 0x0002;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, nuint dwExtraInfo);

    public static async Task TestRealKeyboardInputAsync(CancellationToken token)
    {
        await Task.Delay(2000, token);

        await PressKeyAsync(VK_LEFT, 0, token);
        await Task.Delay(120, token);

        await PressKeyAsync(VK_RIGHT, 0, token);
        await Task.Delay(120, token);

        await PressKeyAsync(VK_UP, 0, token);
        await Task.Delay(120, token);

        await PressKeyAsync(VK_DOWN, 0, token);
        await Task.Delay(120, token);

        await PressFinalKeyAsync("D1", token);
        await Task.Delay(300, token);
        await PressFinalKeyAsync("NUMPAD1", token);
    }

    public static async Task PressArrowSequenceAsync(
        List<ArrowDetectionResult> arrows,
        int delayMs,
        CancellationToken token)
    {
        await PressArrowSequenceAsync(arrows, delayMs, delayMs, token);
    }

    public static async Task PressArrowSequenceAsync(
        List<ArrowDetectionResult> arrows,
        int minDelayMs,
        int maxDelayMs,
        CancellationToken token)
    {
        if (arrows.Count == 0)
            return;

        if (minDelayMs < 0)
            minDelayMs = 0;

        if (maxDelayMs < minDelayMs)
            maxDelayMs = minDelayMs;

        for (int index = 0; index < arrows.Count; index++)
        {
            token.ThrowIfCancellationRequested();

            ArrowDetectionResult arrow = arrows[index];

            byte vk = arrow.Direction.ToUpperInvariant() switch
            {
                "LEFT" => VK_LEFT,
                "RIGHT" => VK_RIGHT,
                "UP" => VK_UP,
                "DOWN" => VK_DOWN,
                _ => 0
            };

            if (vk == 0)
                continue;

            // Arrow prompts are an active minigame and must stay responsive even if
            // an auto-pump cooldown is currently visible.
            await PressKeyAsync(vk, 0, token, ignoreGlobalCooldown: true);

            int delay = minDelayMs == maxDelayMs
                ? minDelayMs
                : Random.Shared.Next(minDelayMs, maxDelayMs + 1);

            bool hasNextArrow = index < arrows.Count - 1;
            if (hasNextArrow && delay > 0)
                await Task.Delay(delay, token);
        }
    }

    public static async Task PressFinalKeyAsync(string key, CancellationToken token)
    {
        await PressFinalKeyCoreAsync(key, token, ignoreGlobalCooldown: false);
    }

    public static async Task PressFinalKeyIgnoringGlobalCooldownAsync(string key, CancellationToken token)
    {
        await PressFinalKeyCoreAsync(key, token, ignoreGlobalCooldown: true);
    }

    private static async Task PressFinalKeyCoreAsync(string key, CancellationToken token, bool ignoreGlobalCooldown)
    {
        if (string.IsNullOrWhiteSpace(key))
            return;

        KeyInputInfo keyInfo = GetFinalKeyInputInfo(key);

        if (keyInfo.VirtualKey == 0)
            return;

        await PressKeyAsync(keyInfo.VirtualKey, keyInfo.ScanCode, token, ignoreGlobalCooldown);
    }

    private static KeyInputInfo GetFinalKeyInputInfo(string key)
    {
        string normalized = key.Trim().ToUpperInvariant();

        return normalized switch
        {
            "1" or "D1" => new KeyInputInfo(VK_D1, SC_D1),
            "2" or "D2" => new KeyInputInfo(VK_D2, SC_D2),
            "3" or "D3" => new KeyInputInfo(VK_D3, SC_D3),
            "4" or "D4" => new KeyInputInfo(VK_D4, SC_D4),
            "5" or "D5" => new KeyInputInfo(VK_D5, SC_D5),
            "6" or "D6" => new KeyInputInfo(VK_D6, SC_D6),
            "7" or "D7" => new KeyInputInfo(VK_D7, SC_D7),
            "8" or "D8" => new KeyInputInfo(VK_D8, SC_D8),
            "9" or "D9" => new KeyInputInfo(VK_D9, SC_D9),
            "0" or "D0" => new KeyInputInfo(VK_D0, SC_D0),

            "NUMPAD1" or "NUM1" => new KeyInputInfo(VK_NUMPAD1, SC_NUMPAD1),
            "NUMPAD2" or "NUM2" => new KeyInputInfo(VK_NUMPAD2, SC_NUMPAD2),
            "NUMPAD3" or "NUM3" => new KeyInputInfo(VK_NUMPAD3, SC_NUMPAD3),
            "NUMPAD4" or "NUM4" => new KeyInputInfo(VK_NUMPAD4, SC_NUMPAD4),
            "NUMPAD5" or "NUM5" => new KeyInputInfo(VK_NUMPAD5, SC_NUMPAD5),
            "NUMPAD6" or "NUM6" => new KeyInputInfo(VK_NUMPAD6, SC_NUMPAD6),
            "NUMPAD7" or "NUM7" => new KeyInputInfo(VK_NUMPAD7, SC_NUMPAD7),
            "NUMPAD8" or "NUM8" => new KeyInputInfo(VK_NUMPAD8, SC_NUMPAD8),
            "NUMPAD9" or "NUM9" => new KeyInputInfo(VK_NUMPAD9, SC_NUMPAD9),
            "NUMPAD0" or "NUM0" => new KeyInputInfo(VK_NUMPAD0, SC_NUMPAD0),

            "E" => new KeyInputInfo(VK_E, SC_E),
            "ENTER" => new KeyInputInfo(VK_ENTER, SC_ENTER),
            "SPACE" => new KeyInputInfo(VK_SPACE, SC_SPACE),
            "ESC" or "ESCAPE" => new KeyInputInfo(VK_ESC, SC_ESC),

            "LEFT" => new KeyInputInfo(VK_LEFT, 0),
            "RIGHT" => new KeyInputInfo(VK_RIGHT, 0),
            "UP" => new KeyInputInfo(VK_UP, 0),
            "DOWN" => new KeyInputInfo(VK_DOWN, 0),

            _ when normalized.Length == 1 && normalized[0] >= 'A' && normalized[0] <= 'Z'
                => new KeyInputInfo((byte)normalized[0], 0),

            _ => new KeyInputInfo(0, 0)
        };
    }

    private static async Task PressKeyAsync(byte vk, byte scanCode, CancellationToken token, bool ignoreGlobalCooldown = false)
    {
        if (!ignoreGlobalCooldown)
            await GlobalInputCooldownGate.WaitAsync(token);

        await InputLock.WaitAsync(token);
        bool keyDown = false;
        try
        {
            FocusFiveMBeforeInput();
            keybd_event(vk, scanCode, 0, 0);
            keyDown = true;
            await Task.Delay(Random.Shared.Next(70, 121), token);
            keybd_event(vk, scanCode, KEYEVENTF_KEYUP, 0);
            keyDown = false;
        }
        finally
        {
            if (keyDown)
                keybd_event(vk, scanCode, KEYEVENTF_KEYUP, 0);
            InputLock.Release();
        }
    }

    private static void FocusFiveMBeforeInput()
    {
        OverlayWindowHelper.EnsureFiveMFocusedForInput();
    }

    private readonly struct KeyInputInfo
    {
        public byte VirtualKey { get; }
        public byte ScanCode { get; }

        public KeyInputInfo(byte virtualKey, byte scanCode)
        {
            VirtualKey = virtualKey;
            ScanCode = scanCode;
        }
    }
}
