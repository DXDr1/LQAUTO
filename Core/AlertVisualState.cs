using System;
using Avalonia.Media;

namespace LQAUTO.Core;

public static class AlertVisualState
{
    private static readonly object Sync = new();

    public static bool IsActive { get; private set; }
    public static Color Color { get; private set; } = Color.FromRgb(54, 69, 82);
    public static double Pulse { get; private set; }
    public static DateTime LastUpdateUtc { get; private set; } = DateTime.MinValue;

    public static void Update(bool isActive, Color color, double pulse)
    {
        lock (Sync)
        {
            IsActive = isActive;
            Color = color;
            Pulse = Math.Clamp(pulse, 0.0, 1.0);
            LastUpdateUtc = DateTime.UtcNow;
        }
    }

    public static void Clear()
    {
        lock (Sync)
        {
            IsActive = false;
            Pulse = 0.0;
            LastUpdateUtc = DateTime.UtcNow;
        }
    }

    public static bool TryGetFresh(out Color color, out double pulse)
    {
        lock (Sync)
        {
            bool fresh = IsActive && (DateTime.UtcNow - LastUpdateUtc).TotalSeconds < 1.5;
            color = Color;
            pulse = fresh ? Pulse : 0.0;
            return fresh;
        }
    }
}
