using System;
using System.IO;
using System.Text.Json;
using LQAUTO.Modules.CauCa;

namespace LQAUTO.Modules.CanhBao;

public class CanhBaoSettings
{
    public ScreenRegion? HealthRegion { get; set; }

    public ScreenRegion? ArmorRegion { get; set; }

    public ScreenRegion? FoodRegion { get; set; }

    public ScreenRegion? WaterRegion { get; set; }

    public ScreenRegion? OxygenRegion { get; set; }

    public ScreenRegion? StressRegion { get; set; }

    public ScreenRegion? BodyHealthRegion { get; set; }

    public bool HealthEnabled { get; set; } = true;

    public bool ArmorEnabled { get; set; } = true;

    public bool FoodEnabled { get; set; } = true;

    public bool WaterEnabled { get; set; } = true;

    public string HealthThreshold { get; set; } = "20";

    public string HudFillColor { get; set; } = "#EE1C3E";

    public int HudFillColorTolerance { get; set; } = 46;

    public string ArmorHudFillColor { get; set; } = "#4BA8FF";

    public int ArmorHudFillColorTolerance { get; set; } = 54;

    public string ArmorThreshold { get; set; } = "20";

    public string FoodThreshold { get; set; } = "20";

    public string WaterThreshold { get; set; } = "20";

    public bool HealthAutoPressEnabled { get; set; }
    public string HealthAutoPressKey { get; set; } = "D4";
    public string HealthAutoPressCooldown { get; set; } = "9000";
    public bool ArmorAutoPressEnabled { get; set; }
    public string ArmorAutoPressKey { get; set; } = "D5";
    public string ArmorAutoPressCooldown { get; set; } = "9000";
    public bool FoodAutoPressEnabled { get; set; }
    public string FoodAutoPressKey { get; set; } = "D2";
    public string FoodAutoPressCooldown { get; set; } = "9000";
    public bool WaterAutoPressEnabled { get; set; }
    public string WaterAutoPressKey { get; set; } = "D3";
    public string WaterAutoPressCooldown { get; set; } = "9000";

    public bool ShowOverlay { get; set; } = true;

    public string OverlayTextColor { get; set; } = "#FFFFFF";

    public string OverlayFontSize { get; set; } = "11";

    public int ScanIntervalMs { get; set; } = 120;

    public string AlertPulsePreset { get; set; } = "TACTICAL";

    public bool HideOverlayFromCapture { get; set; } = true;

    public int AlertVolume { get; set; } = 100;

    public int AlertRepeatCount { get; set; } = 3;

    public string AlertAudioDeviceId { get; set; } = string.Empty;

    private static string FolderPath
    {
        get
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            return Path.Combine(appData, "LQAUTO");
        }
    }

    private static string FilePath => Path.Combine(FolderPath, "canhbao.settings.json");

    public static CanhBaoSettings Load()
    {
        try
        {
            if (!File.Exists(FilePath))
            {
                return new CanhBaoSettings();
            }

            string json = File.ReadAllText(FilePath);
            CanhBaoSettings? settings = JsonSerializer.Deserialize<CanhBaoSettings>(json);

            return settings ?? new CanhBaoSettings();
        }
        catch
        {
            Delete();

            return new CanhBaoSettings();
        }
    }

    public void Save()
    {
        Directory.CreateDirectory(FolderPath);

        JsonSerializerOptions options = new JsonSerializerOptions
        {
            WriteIndented = true
        };

        string json = JsonSerializer.Serialize(this, options);

        File.WriteAllText(FilePath, json);
    }

    public static void Delete()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                File.Delete(FilePath);
            }
        }
        catch
        {
        }
    }
}
