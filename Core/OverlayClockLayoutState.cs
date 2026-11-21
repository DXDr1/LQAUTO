using System;
using Avalonia;

namespace LQAUTO.Core;

public static class OverlayClockLayoutState
{
    private static readonly object Sync = new();

    public static bool IsVisible { get; private set; }
    public static PixelPoint Position { get; private set; }
    public static double Width { get; private set; }
    public static double Height { get; private set; }
    public static DateTime LastUpdateUtc { get; private set; } = DateTime.MinValue;

    public static void Update(PixelPoint position, double width, double height)
    {
        lock (Sync)
        {
            IsVisible = width > 1 && height > 1;
            Position = position;
            Width = Math.Max(0, width);
            Height = Math.Max(0, height);
            LastUpdateUtc = DateTime.UtcNow;
        }
    }

    public static void Clear()
    {
        lock (Sync)
        {
            IsVisible = false;
            Width = 0;
            Height = 0;
            LastUpdateUtc = DateTime.UtcNow;
        }
    }

    public static bool TryGetFresh(out PixelPoint position, out double width, out double height)
    {
        lock (Sync)
        {
            bool fresh = IsVisible
                && Width > 1
                && Height > 1
                && (DateTime.UtcNow - LastUpdateUtc).TotalSeconds < 3.0;

            position = Position;
            width = Width;
            height = Height;
            return fresh;
        }
    }
}
