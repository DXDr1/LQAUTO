using System;

namespace LQAUTO.Core;

public static class RuaDaCountdownVisualState
{
    private static readonly object Sync = new();

    public static bool IsActive { get; private set; }
    public static double RemainingSeconds { get; private set; }
    public static double TotalSeconds { get; private set; }
    public static DateTime LastUpdateUtc { get; private set; } = DateTime.MinValue;
    public static DateTime EndAtUtc { get; private set; } = DateTime.MinValue;

    public static void Update(double remainingSeconds, double totalSeconds, bool active)
    {
        lock (Sync)
        {
            IsActive = active && totalSeconds > 0;
            RemainingSeconds = Math.Max(0.0, remainingSeconds);
            TotalSeconds = Math.Max(0.0, totalSeconds);
            LastUpdateUtc = DateTime.UtcNow;
            EndAtUtc = LastUpdateUtc.AddSeconds(RemainingSeconds);
        }
    }

    public static void Clear()
    {
        lock (Sync)
        {
            IsActive = false;
            RemainingSeconds = 0.0;
            TotalSeconds = 0.0;
            LastUpdateUtc = DateTime.UtcNow;
            EndAtUtc = DateTime.MinValue;
        }
    }

    public static bool TryGetFresh(out double progress, out double remainingSeconds, out double totalSeconds)
    {
        lock (Sync)
        {
            DateTime nowUtc = DateTime.UtcNow;
            double computedRemaining = Math.Max(0.0, (EndAtUtc - nowUtc).TotalSeconds);
            bool fresh = IsActive && TotalSeconds > 0.0 && EndAtUtc > nowUtc;
            remainingSeconds = fresh ? computedRemaining : 0.0;
            totalSeconds = fresh ? TotalSeconds : 0.0;
            progress = fresh ? Math.Clamp(remainingSeconds / Math.Max(0.001, TotalSeconds), 0.0, 1.0) : 0.0;
            return fresh;
        }
    }
}
