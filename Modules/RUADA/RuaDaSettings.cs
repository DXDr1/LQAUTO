using System;
using System.IO;
using System.Text.Json;
using LQAUTO.Modules.CauCa;

namespace LQAUTO.Modules.RuaDa;

public sealed class RuaDaSettings
{
    public const string DefaultHotkeyDisplay = "SHIFT + E";
    public const int DefaultHotkeyVirtualKey = 0x45;
    public const uint DefaultHotkeyModifiers = RuaDaHotkeyService.ModShift;
    public const double DefaultMinDelaySeconds = 17.0;
    public const double DefaultMaxDelaySeconds = 23.0;

    public string HotkeyDisplay { get; set; } = DefaultHotkeyDisplay;
    public int HotkeyVirtualKey { get; set; } = DefaultHotkeyVirtualKey;
    public uint HotkeyModifiers { get; set; } = DefaultHotkeyModifiers;

    public double MinDelaySeconds { get; set; } = DefaultMinDelaySeconds;
    public double MaxDelaySeconds { get; set; } = DefaultMaxDelaySeconds;

    public bool ShowGameOverlay { get; set; } = true;
    public bool HideGameOverlayFromCapture { get; set; } = true;

    public string StopSoundEffect { get; set; } = RuaDaSoundEffectPlayer.NoneItem;

    public double StopDetectThreshold { get; set; } = 0.99;

    public ScreenRegion? StopOcrRegion { get; set; }

    // Giữ lại để đọc setting cũ nếu bản trước đang lưu IntervalSeconds.
    public double IntervalSeconds { get; set; } = 20.0;

    private static string FolderPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LQAUTO");
    private static string FilePath => Path.Combine(FolderPath, "ruada.settings.json");

    public static RuaDaSettings Load()
    {
        try
        {
            if (!File.Exists(FilePath))
                return new RuaDaSettings();

            RuaDaSettings settings = JsonSerializer.Deserialize<RuaDaSettings>(File.ReadAllText(FilePath)) ?? new RuaDaSettings();
            settings.NormalizeAndMigrate();
            return settings;
        }
        catch
        {
            return new RuaDaSettings();
        }
    }

    public void Save()
    {
        NormalizeAndMigrate();
        Directory.CreateDirectory(FolderPath);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }

    public void NormalizeAndMigrate()
    {
        bool looksLikeOldDefault =
            string.Equals(HotkeyDisplay, "F8", StringComparison.OrdinalIgnoreCase)
            && HotkeyVirtualKey == 0x77
            && HotkeyModifiers == 0
            && Math.Abs(IntervalSeconds - 2.0) < 0.001
            && Math.Abs(MinDelaySeconds - DefaultMinDelaySeconds) < 0.001
            && Math.Abs(MaxDelaySeconds - DefaultMaxDelaySeconds) < 0.001;

        if (looksLikeOldDefault)
        {
            HotkeyDisplay = DefaultHotkeyDisplay;
            HotkeyVirtualKey = DefaultHotkeyVirtualKey;
            HotkeyModifiers = DefaultHotkeyModifiers;
            MinDelaySeconds = DefaultMinDelaySeconds;
            MaxDelaySeconds = DefaultMaxDelaySeconds;
            IntervalSeconds = 20.0;
        }

        if (string.IsNullOrWhiteSpace(HotkeyDisplay))
            HotkeyDisplay = DefaultHotkeyDisplay;

        if (HotkeyVirtualKey <= 0)
            HotkeyVirtualKey = DefaultHotkeyVirtualKey;

        MinDelaySeconds = Math.Clamp(MinDelaySeconds, 0.05, 3600.0);
        MaxDelaySeconds = Math.Clamp(MaxDelaySeconds, 0.05, 3600.0);

        if (MaxDelaySeconds < MinDelaySeconds)
            (MinDelaySeconds, MaxDelaySeconds) = (MaxDelaySeconds, MinDelaySeconds);

        IntervalSeconds = Math.Clamp((MinDelaySeconds + MaxDelaySeconds) / 2.0, 0.05, 3600.0);

        if (string.IsNullOrWhiteSpace(StopSoundEffect))
            StopSoundEffect = RuaDaSoundEffectPlayer.NoneItem;

        StopDetectThreshold = Math.Clamp(StopDetectThreshold, 0.50, 0.999);
    }
}
