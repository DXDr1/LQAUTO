using System;

namespace LQAUTO.Core;

public static class ModuleStatusVisualState
{
    private static readonly object Sync = new();
    private static bool[] States = new bool[8];

    public static void Update(ReadOnlySpan<bool> states)
    {
        lock (Sync)
        {
            if (States.Length != states.Length)
                States = new bool[states.Length];

            int count = Math.Min(States.Length, states.Length);
            for (int i = 0; i < count; i++)
                States[i] = states[i];

            for (int i = count; i < States.Length; i++)
                States[i] = false;
        }
    }

    public static bool[] Snapshot()
    {
        lock (Sync)
        {
            bool[] copy = new bool[States.Length];
            Array.Copy(States, copy, States.Length);
            return copy;
        }
    }

    public static bool IsRunning(int index)
    {
        lock (Sync)
        {
            return index >= 0 && index < States.Length && States[index];
        }
    }
}
