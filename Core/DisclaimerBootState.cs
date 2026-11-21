using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace LQAUTO.Core;

public static class DisclaimerBootState
{
    private sealed class State
    {
        public long LastShownBootUnixSeconds { get; set; }
    }

    private static string FolderPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LQAUTO");
    private static string FilePath => Path.Combine(FolderPath, "disclaimer-boot-state.json");

    public static bool ShouldShowForCurrentBoot()
    {
        long currentBoot = GetCurrentBootUnixSeconds();

        try
        {
            if (!File.Exists(FilePath))
                return true;

            string json = File.ReadAllText(FilePath);
            State? state = JsonSerializer.Deserialize<State>(json);
            if (state is null || state.LastShownBootUnixSeconds <= 0)
                return true;

            return Math.Abs(state.LastShownBootUnixSeconds - currentBoot) > 120;
        }
        catch
        {
            return true;
        }
    }

    public static void MarkShownForCurrentBoot()
    {
        try
        {
            Directory.CreateDirectory(FolderPath);
            State state = new()
            {
                LastShownBootUnixSeconds = GetCurrentBootUnixSeconds()
            };
            File.WriteAllText(FilePath, JsonSerializer.Serialize(state, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch
        {
        }
    }

    private static long GetCurrentBootUnixSeconds()
    {
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        ulong uptimeSeconds = GetTickCount64() / 1000UL;
        return now - (long)Math.Min(uptimeSeconds, (ulong)long.MaxValue);
    }

    [DllImport("kernel32.dll")]
    private static extern ulong GetTickCount64();
}
