using System;
using System.IO;
using System.Text.Json;
using LQAUTO.Modules.CauCa;

namespace LQAUTO.Modules.RaXe;

public sealed class RaXeSettings
{
    public ScreenRegion? Region { get; set; }

    public int ScanIntervalMs { get; set; } = 8;

    public int PressCooldownMs { get; set; } = 450;

    public double ConfidenceThreshold { get; set; } = 0.86;

    public string RedColor { get; set; } = "#E5262D";

    public double RedColorMatchThreshold { get; set; } = 0.96;

    private static string FolderPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "LQAUTO");

    private static string FilePath => Path.Combine(FolderPath, "raxe.settings.json");

    public static RaXeSettings Load()
    {
        try
        {
            if (!File.Exists(FilePath))
                return new RaXeSettings();

            string json = File.ReadAllText(FilePath);
            return JsonSerializer.Deserialize<RaXeSettings>(json) ?? new RaXeSettings();
        }
        catch
        {
            Delete();
            return new RaXeSettings();
        }
    }

    public void Save()
    {
        ConfidenceThreshold = Math.Clamp(ConfidenceThreshold, 0.60, 0.99);
        RedColorMatchThreshold = Math.Clamp(RedColorMatchThreshold, 0.80, 1.00);
        if (string.IsNullOrWhiteSpace(RedColor))
            RedColor = "#E5262D";

        Directory.CreateDirectory(FolderPath);
        JsonSerializerOptions options = new() { WriteIndented = true };
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, options));
    }

    public static void Delete()
    {
        try
        {
            if (File.Exists(FilePath))
                File.Delete(FilePath);
        }
        catch
        {
        }
    }
}
