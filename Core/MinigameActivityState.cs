using System;
using System.Collections.Generic;

namespace LQAUTO.Core;

public static class MinigameActivityState
{
    private static readonly object Sync = new();
    private static readonly Dictionary<string, DateTime> ActiveUntilUtc = new(StringComparer.OrdinalIgnoreCase);

    public static void Pulse(string source, int ttlMs = 750)
    {
        lock (Sync)
            ActiveUntilUtc[source] = DateTime.UtcNow.AddMilliseconds(Math.Max(100, ttlMs));
    }

    public static void SetActive(string source, bool active, int ttlMs = 750)
    {
        lock (Sync)
        {
            if (active)
                ActiveUntilUtc[source] = DateTime.UtcNow.AddMilliseconds(Math.Max(100, ttlMs));
            else
                ActiveUntilUtc.Remove(source);
        }
    }

    public static bool IsAnyActive()
    {
        lock (Sync)
        {
            DateTime now = DateTime.UtcNow;
            List<string> expired = [];
            foreach ((string source, DateTime until) in ActiveUntilUtc)
            {
                if (until <= now)
                    expired.Add(source);
            }

            foreach (string source in expired)
                ActiveUntilUtc.Remove(source);

            return ActiveUntilUtc.Count > 0;
        }
    }
}
