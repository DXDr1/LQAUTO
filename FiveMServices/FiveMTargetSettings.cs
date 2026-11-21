using System;
using System.IO;
using System.Text.Json;

namespace LQAUTO.FiveMServices;

public sealed class FiveMTargetSettings
{
    public FiveMTargetMode Mode { get; set; } = FiveMTargetMode.AutoFiveM;
    public int ManualProcessId { get; set; }
    public string ManualProcessName { get; set; } = string.Empty;
    public string ManualWindowTitle { get; set; } = string.Empty;
    public bool OnlyWhenForeground { get; set; } = true;

    private static string FolderPath
    {
        get
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            return Path.Combine(appData, "LQAUTO");
        }
    }

    private static string FilePath => Path.Combine(FolderPath, "fivem.target.settings.json");

    public static FiveMTargetSettings Load()
    {
        try
        {
            if (!File.Exists(FilePath))
                return new FiveMTargetSettings();

            string json = File.ReadAllText(FilePath);
            return JsonSerializer.Deserialize<FiveMTargetSettings>(json) ?? new FiveMTargetSettings();
        }
        catch
        {
            return new FiveMTargetSettings();
        }
    }

    public void Save()
    {
        Directory.CreateDirectory(FolderPath);
        string json = JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(FilePath, json);
    }
}
