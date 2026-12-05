using System;
using System.IO;
using System.Text.Json;

namespace LQAUTO.Modules.Overlays;

public sealed class OverlaysSettings
{
    public string PositionPreset { get; set; } = "TopCenter";
    public string ClockPreset { get; set; } = "DigitalNoSeconds";
    public bool ClockShowSeconds { get; set; } = false;
    public bool ClockUse24Hour { get; set; } = true;
    public double ClockOverlayScale { get; set; } = 1.0;
    public double ClockTransparency { get; set; } = 1.0;
    public string ClockFrameTint { get; set; } = "#C6CFCA";
    public string ClockTextTint { get; set; } = "#C6CFCA";
    public string ClockId1Tint { get; set; } = "#D6C52F";
    public string ClockId2Tint { get; set; } = "#22D3EE";
    public string ClockId3Tint { get; set; } = "#3B82F6";
    public string ClockId4Tint { get; set; } = "#A855F7";
    public string ClockId5Tint { get; set; } = "#EF4444";
    public string ClockId6Tint { get; set; } = "#22C55E";
    public string ClockId7Tint { get; set; } = "#F97316";
    public string ClockId8Tint { get; set; } = "#FF2E88";
    public string StylePreset { get; set; } = "FixedMissionHud";
    public string ScalePreset { get; set; } = "FixedSmall";
    public string FontPreset { get; set; } = "Machine";
    public string ClockFontFile { get; set; } = "";
    public string ColorPreset { get; set; } = "White";
    public string OpacityPreset { get; set; } = "Solid";
    public string MarginPreset { get; set; } = "Tight";
    public bool HideFromCapture { get; set; } = true;
    public bool ClockOverlayEnabled { get; set; } = false;
    public bool CanhBaoAlertOverlayEnabled { get; set; } = false;
    public bool CanhBaoHudOverlayEnabled { get; set; } = false;
    public bool MayTinhHighlightOverlayEnabled { get; set; } = true;
    public bool RuaDaCountdownOverlayEnabled { get; set; } = false;
    public bool ModuleIndicatorEnabled { get; set; } = true;
    public int RefreshMs { get; set; } = 250;

    private static string FolderPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LQAUTO");
    private static string FilePath => Path.Combine(FolderPath, "overlay.settings.json");

    public static OverlaysSettings Load()
    {
        try
        {
            if (!File.Exists(FilePath))
            {
                string oldPath = Path.Combine(FolderPath, "overlays.settings.json");
                if (File.Exists(oldPath))
                    return JsonSerializer.Deserialize<OverlaysSettings>(File.ReadAllText(oldPath)) ?? new OverlaysSettings();

                return new OverlaysSettings();
            }

            return JsonSerializer.Deserialize<OverlaysSettings>(File.ReadAllText(FilePath)) ?? new OverlaysSettings();
        }
        catch
        {
            return new OverlaysSettings();
        }
    }

    public void Save()
    {
        Directory.CreateDirectory(FolderPath);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }
}
