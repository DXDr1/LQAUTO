using System;

namespace LQAUTO.Modules.Overlays;

public static class OverlayClockDockService
{
    private static OverlaysOverlayWindow? _window;

    public static void EnsureVisible()
    {
        OverlaysSettings settings = OverlaysSettings.Load();
        Normalize(settings);
        Show(settings);
    }

    public static void Show(OverlaysSettings settings)
    {
        Normalize(settings);

        _window ??= new OverlaysOverlayWindow();
        _window.UpdateSettings(settings);

        if (!_window.IsVisible)
            _window.Show();

        _window.Start();
    }

    public static void Shutdown()
    {
        if (_window is null)
            return;

        try
        {
            _window.Stop();
            _window.Close();
        }
        catch
        {
        }

        _window = null;
    }

    private static void Normalize(OverlaysSettings settings)
    {
        settings.PositionPreset = "TopCenter";
        settings.StylePreset = "FixedMissionHud";
        settings.FontPreset = "Machine";
        settings.ColorPreset = "White";
        settings.OpacityPreset = "Solid";
        settings.MarginPreset = "Tight";
        settings.RefreshMs = 250;

        settings.ClockOverlayScale = Math.Clamp(settings.ClockOverlayScale <= 0 ? 1.0 : settings.ClockOverlayScale, 0.6, 1.8);
        settings.ClockTransparency = Math.Clamp(settings.ClockTransparency, 0.0, 1.0);
        if (string.IsNullOrWhiteSpace(settings.ClockFrameTint))
            settings.ClockFrameTint = "#C6CFCA";
        if (string.IsNullOrWhiteSpace(settings.ClockTextTint))
            settings.ClockTextTint = "#C6CFCA";
        settings.ClockPreset = (settings.ClockUse24Hour, settings.ClockShowSeconds) switch
        {
            (true, true) => "HH:mm:ss",
            (true, false) => "HH:mm",
            (false, true) => "hh:mm:ss tt",
            _ => "hh:mm tt"
        };
    }
}
