using LQAUTO.Modules.CanhBao;

namespace LQAUTO.Modules.CauCa;

/// <summary>
/// Owns the food/water HUD scan used by fishing. This scanner runs directly
/// from the fishing loop and does not depend on the alert module monitor or
/// its published state being active.
/// </summary>
internal sealed class CauCaFoodWaterScanner
{
    private readonly CanhBaoSettings _scannerSettings;

    public CauCaFoodWaterScanner()
    {
        // Reuse the scanner calibration already selected by the user, while
        // keeping the scan lifecycle completely inside the fishing module.
        _scannerSettings = CanhBaoSettings.Load();
    }

    public (int? FoodPercent, int? WaterPercent) Measure()
    {
        CanhBaoRedLevelDetector.HudMeasurement? hud =
            CanhBaoRedLevelDetector.TryMeasureSlantedHud(
                _scannerSettings.HudFillColor,
                _scannerSettings.HudFillColorTolerance,
                _scannerSettings.ArmorHudFillColor,
                _scannerSettings.ArmorHudFillColorTolerance,
                ResolveSavedWidth(_scannerSettings.HealthRegion),
                ResolveSavedWidth(_scannerSettings.ArmorRegion));

        return (hud?.FoodPercent, hud?.WaterPercent);
    }

    private static int ResolveSavedWidth(ScreenRegion? region)
    {
        return region is { Width: > 0 } ? region.Width : 0;
    }
}
