using System;
using System.IO;
using System.Text.Json;

namespace LQAUTO.Modules.TamAo;

public class TamAoSettings
{
    public string Style { get; set; } = "TamAoPreset01";

    public string Color { get; set; } = "#FFFFFF";

    public double Opacity { get; set; } = 95;

    public double Size { get; set; } = 34;

    public double Thickness { get; set; } = 2;

    public double Gap { get; set; } = 8;

    public double DotSize { get; set; } = 3;

    public double OffsetX { get; set; } = 0;

    public double OffsetY { get; set; } = 0;

    public bool ShowDot { get; set; } = true;

    public bool ShowGlow { get; set; } = true;

    public bool HideFromCapture { get; set; } = true;

    private static string FolderPath
    {
        get
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            return Path.Combine(appData, "LQAUTO");
        }
    }

    private static string FilePath => Path.Combine(FolderPath, "tamao.settings.json");

    public static TamAoSettings Load()
    {
        try
        {
            if (!File.Exists(FilePath))
            {
                return new TamAoSettings();
            }

            string json = File.ReadAllText(FilePath);
            TamAoSettings? settings = JsonSerializer.Deserialize<TamAoSettings>(json);

            return settings ?? new TamAoSettings();
        }
        catch
        {
            Delete();
            return new TamAoSettings();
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
