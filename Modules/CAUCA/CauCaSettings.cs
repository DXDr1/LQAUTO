using System;
using System.IO;
using System.Text.Json;
using LQAUTO.Modules.RuaDa;

namespace LQAUTO.Modules.CauCa;

public class ScreenRegion
{
    public int X { get; set; }

    public int Y { get; set; }

    public int Width { get; set; }

    public int Height { get; set; }

    public bool IsRelativeToFiveM { get; set; }

    public int BaseClientWidth { get; set; }

    public int BaseClientHeight { get; set; }

    public double RelativeX { get; set; }

    public double RelativeY { get; set; }

    public double RelativeWidth { get; set; }

    public double RelativeHeight { get; set; }

    public bool IsSlantedHud { get; set; }

    // Vertical offset from the left edge to the right edge, normalized by
    // region height. Positive means the HUD rises toward the right.
    public double HudSlantRatio { get; set; }

    public override string ToString()
    {
        if (IsRelativeToFiveM)
        {
            return $"FiveM X={X}, Y={Y}, W={Width}, H={Height} ({RelativeX:P1}, {RelativeY:P1}, {RelativeWidth:P1}x{RelativeHeight:P1})";
        }

        return $"X={X}, Y={Y}, W={Width}, H={Height}";
    }
}

public class CauCaSettings
{
    public ScreenRegion? Region { get; set; }

    public string HotkeyDisplay { get; set; } = "SHIFT + F";

    public int HotkeyVirtualKey { get; set; } = 0x46;

    public uint HotkeyModifiers { get; set; } = LQAUTO.Modules.RuaDa.RuaDaHotkeyService.ModShift;

    public string ScanInterval { get; set; } = "200";

    public string MatchThreshold { get; set; } = "80";

    public string SharkOcrConfidence { get; set; } = "80";

    public string OcrMatchThreshold { get; set; } = "80";

    public string DetectDelayMin { get; set; } = "1000";

    public string DetectDelayMax { get; set; } = "1500";

    public string KeyDelayMin { get; set; } = "50";

    public string KeyDelayMax { get; set; } = "100";

    public string AfterDelayMin { get; set; } = "2000";

    public string AfterDelayMax { get; set; } = "2500";

    public string FinalKey { get; set; } = "D1";

    public bool AutoEatEnabled { get; set; } = true;

    public string EatKey { get; set; } = "D2";

    public string EatThreshold { get; set; } = "20";

    public bool AutoDrinkEnabled { get; set; } = true;

    public string DrinkKey { get; set; } = "D3";

    public string DrinkThreshold { get; set; } = "20";

    public string ConsumeDelay { get; set; } = "6000";

    public ScreenRegion? CastPromptOcrRegion { get; set; }

    public ScreenRegion? SharkOcrRegion { get; set; }

    public string CastPromptSoundEffect { get; set; } = "1.mp3";

    public bool ArrowHudEnabled { get; set; } = true;

    public bool SharkDetectionEnabled { get; set; } = true;

    private static string FolderPath
    {
        get
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            return Path.Combine(appData, "LQAUTO");
        }
    }

    private static string FilePath => Path.Combine(FolderPath, "cauca.settings.json");

    public static CauCaSettings Load()
    {
        try
        {
            if (!File.Exists(FilePath))
            {
                return new CauCaSettings();
            }

            string json = File.ReadAllText(FilePath);
            CauCaSettings? settings = JsonSerializer.Deserialize<CauCaSettings>(json);

            return settings ?? new CauCaSettings();
        }
        catch
        {
            Delete();

            return new CauCaSettings();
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
