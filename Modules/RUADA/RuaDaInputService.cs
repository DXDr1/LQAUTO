using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using LQAUTO.Core;

namespace LQAUTO.Modules.RuaDa;

public static class RuaDaInputService
{
    private const byte VK_E = 0x45;
    private const byte SC_E = 0x12;
    private const uint KEYEVENTF_KEYUP = 0x0002;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, nuint dwExtraInfo);

    public static async Task PressEAsync(CancellationToken token)
    {
        await GlobalInputCooldownGate.WaitAsync(token);
        FocusFiveMBeforeInput();
        keybd_event(VK_E, SC_E, 0, 0);
        await Task.Delay(Random.Shared.Next(35, 66), token);
        keybd_event(VK_E, SC_E, KEYEVENTF_KEYUP, 0);
    }

    private static void FocusFiveMBeforeInput()
    {
        OverlayWindowHelper.EnsureFiveMFocusedForInput();
    }
}
