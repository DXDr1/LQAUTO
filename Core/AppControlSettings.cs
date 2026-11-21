using System;
using System.IO;
using System.Text.Json;
using LQAUTO.Modules.RuaDa;

namespace LQAUTO.Core;

public sealed class AppControlSettings
{
    public bool AutoHideWhenFiveMOpens { get; set; }
    public string OverlayHotkeyDisplay { get; set; } = "CTRL + F12";
    public int OverlayHotkeyVirtualKey { get; set; } = 0x7B;
    public uint OverlayHotkeyModifiers { get; set; } = RuaDaHotkeyService.ModControl;
    public double OverlayBackgroundOpacity { get; set; } = 0.78;
    public double AppVolume { get; set; } = 0.34;

    private static string FolderPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LQAUTO");
    private static string FilePath => Path.Combine(FolderPath, "app-control.settings.json");

    public static AppControlSettings Load()
    {
        try
        {
            if (!File.Exists(FilePath))
                return new AppControlSettings();

            string json = File.ReadAllText(FilePath);
            AppControlSettings? settings = JsonSerializer.Deserialize<AppControlSettings>(json);
            settings ??= new AppControlSettings();
            settings.Normalize();
            return settings;
        }
        catch
        {
            return new AppControlSettings();
        }
    }

    public void Save()
    {
        try
        {
            Normalize();
            Directory.CreateDirectory(FolderPath);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch
        {
        }
    }

    public void Normalize()
    {
        OverlayBackgroundOpacity = Math.Clamp(OverlayBackgroundOpacity, 0.25, 0.95);
        AppVolume = Math.Clamp(AppVolume, 0.0, 1.0);

        if (OverlayHotkeyVirtualKey <= 0)
        {
            OverlayHotkeyDisplay = "CTRL + F12";
            OverlayHotkeyVirtualKey = 0x7B;
            OverlayHotkeyModifiers = RuaDaHotkeyService.ModControl;
        }
    }
}
