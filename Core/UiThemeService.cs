using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;

namespace LQAUTO.Core;

public static class UiThemeService
{
    public static void LoadAndApply()
    {
        CultureInfo culture = new("vi-VN");
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;

        Application? app = Application.Current;
        if (app is null)
            return;

        app.RequestedThemeVariant = ThemeVariant.Dark;
        SetPalette(app);
    }

    private static void SetPalette(Application app)
    {
        Set(app, "AppBackgroundBrush", "#030403");
        Set(app, "AppShellBrush", "#050604");
        Set(app, "AppSidebarBrush", "#070805");
        Set(app, "AppContentBrush", "#050706");
        Set(app, "AppPanelBrush", "#080B09");
        Set(app, "AppSurfaceBrush", "#0B0F0E");
        Set(app, "AppCardBrush", "#0D120F");
        Set(app, "AppCardAltBrush", "#090D0A");
        Set(app, "AppControlBrush", "#0A0E0C");
        Set(app, "AppControlHoverBrush", "#12180F");
        Set(app, "AppControlPressedBrush", "#020302");
        Set(app, "AppTextBrush", "#E7E7CE");
        Set(app, "AppMutedTextBrush", "#8C8A58");
        Set(app, "AppBorderBrush", "#393614");
        Set(app, "AppDividerBrush", "#24220D");
        Set(app, "AppSelectedBrush", "#D6C52F");
        Set(app, "AppSelectedTextBrush", "#030403");
        Set(app, "AppPrimaryBrush", "#D6C52F");
        Set(app, "AppPrimarySoftBrush", "#22D6C52F");
        Set(app, "AppOnPrimaryBrush", "#030403");
        Set(app, "AppAccentCyanBrush", "#49D6D6");
        Set(app, "AppAccentAmberBrush", "#C9912E");
        Set(app, "AppDangerBrush", "#FF5448");
        Set(app, "AppGlowLineBrush", "#55D6C52F");
    }

    private static void Set(Application app, string key, string color)
    {
        app.Resources[key] = new SolidColorBrush(Color.Parse(color));
    }
}
