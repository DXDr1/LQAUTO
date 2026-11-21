using System;
using System.IO;
using System.Text.Json;
using LQAUTO.Modules.CauCa;

namespace LQAUTO.Modules.MayTinh;

public class MayTinhSettings
{
    public ScreenRegion? Region { get; set; }

    public ScreenRegion? UiRegion { get; set; }

    public ScreenRegion? WordRegion { get; set; }

    public ScreenRegion? InputRegion { get; set; }

    public string ScanInterval { get; set; } = "50";

    public string OcrScale { get; set; } = "1";

    public string MinConfidence { get; set; } = "80";

    public string ClickDelayMin { get; set; } = "40";

    public string ClickDelayMax { get; set; } = "90";

    public string TypeDelayMin { get; set; } = "50";

    public string TypeDelayMax { get; set; } = "100";

    public bool ShowHighlightOverlay { get; set; } = true;

    public bool HideOverlayFromCapture { get; set; } = true;

    private static string FolderPath
    {
        get
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            return Path.Combine(appData, "LQAUTO");
        }
    }

    private static string FilePath => Path.Combine(FolderPath, "maytinh.settings.json");


    public static MayTinhSettings Load()
    {
        try
        {
            if (!File.Exists(FilePath))
            {
                return new MayTinhSettings();
            }

            string json = File.ReadAllText(FilePath);
            MayTinhSettings? settings = JsonSerializer.Deserialize<MayTinhSettings>(json);

            settings ??= new MayTinhSettings();

            if (settings.Region != null)
            {
                settings.UiRegion ??= settings.Region;
            }


            return settings;
        }
        catch
        {
            Delete();

            return new MayTinhSettings();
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