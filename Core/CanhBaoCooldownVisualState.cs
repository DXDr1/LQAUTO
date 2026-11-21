using System;

namespace LQAUTO.Core;

public static class CanhBaoCooldownVisualState
{
    private static readonly object Sync = new();
    private static DateTime _endAtUtc = DateTime.MinValue;
    private static double _totalSeconds;

    public static void Start(double totalSeconds)
    {
        lock (Sync)
        {
            _totalSeconds = Math.Max(0.0, totalSeconds);
            _endAtUtc = _totalSeconds > 0
                ? DateTime.UtcNow.AddSeconds(_totalSeconds)
                : DateTime.MinValue;
        }
    }

    public static void Clear()
    {
        lock (Sync)
        {
            _totalSeconds = 0;
            _endAtUtc = DateTime.MinValue;
        }
    }

    public static bool TryGetFresh(out double progress, out double remainingSeconds, out double totalSeconds)
    {
        lock (Sync)
        {
            remainingSeconds = Math.Max(0.0, (_endAtUtc - DateTime.UtcNow).TotalSeconds);
            bool active = _totalSeconds > 0.0 && remainingSeconds > 0.0;
            totalSeconds = active ? _totalSeconds : 0.0;
            progress = active ? Math.Clamp(remainingSeconds / _totalSeconds, 0.0, 1.0) : 0.0;
            return active;
        }
    }
}

public static class CooldownVisualStateResolver
{
    public static bool TryGetFresh(out double progress, out double remainingSeconds, out double totalSeconds)
    {
        if (CanhBaoCooldownVisualState.TryGetFresh(out progress, out remainingSeconds, out totalSeconds))
            return true;

        return RuaDaCountdownVisualState.TryGetFresh(out progress, out remainingSeconds, out totalSeconds);
    }
}
