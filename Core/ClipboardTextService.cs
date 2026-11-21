using System;
using System.Runtime.InteropServices;

namespace LQAUTO.Core;

public static class ClipboardTextService
{
    private const uint CfUnicodeText = 13;
    private const uint GmemMoveable = 0x0002;

    public static bool TrySetText(string text)
    {
        if (!OperatingSystem.IsWindows())
            return false;

        IntPtr hGlobal = IntPtr.Zero;

        try
        {
            if (!OpenClipboard(IntPtr.Zero))
                return false;

            if (!EmptyClipboard())
                return false;

            byte[] bytes = System.Text.Encoding.Unicode.GetBytes((text ?? string.Empty) + "\0");

            hGlobal = GlobalAlloc(GmemMoveable, (UIntPtr)bytes.Length);
            if (hGlobal == IntPtr.Zero)
                return false;

            IntPtr target = GlobalLock(hGlobal);
            if (target == IntPtr.Zero)
                return false;

            Marshal.Copy(bytes, 0, target, bytes.Length);
            GlobalUnlock(hGlobal);

            if (SetClipboardData(CfUnicodeText, hGlobal) == IntPtr.Zero)
                return false;

            hGlobal = IntPtr.Zero;
            return true;
        }
        catch
        {
            return false;
        }
        finally
        {
            CloseClipboard();

            if (hGlobal != IntPtr.Zero)
                GlobalFree(hGlobal);
        }
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool OpenClipboard(IntPtr hWndNewOwner);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool EmptyClipboard();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetClipboardData(uint uFormat, IntPtr hMem);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool CloseClipboard();

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GlobalAlloc(uint uFlags, UIntPtr dwBytes);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GlobalLock(IntPtr hMem);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GlobalUnlock(IntPtr hMem);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GlobalFree(IntPtr hMem);
}
