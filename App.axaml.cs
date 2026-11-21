using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using LQAUTO.Core;
using LQAUTO.Core.Licensing;
using LQAUTO.Modules.Overlays;
using LQAUTO.Services;

namespace LQAUTO;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        UiThemeService.LoadAndApply();

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            CaptureProtectionService.Initialize(OverlaysSettings.Load().HideFromCapture);
            _ = StartWithUpdateCheckAsync(desktop);
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static async Task StartWithUpdateCheckAsync(IClassicDesktopStyleApplicationLifetime desktop)
    {
        desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        UpdateWindow? updateWindow = null;

        IProgress<UpdateProgressInfo> progress = new Progress<UpdateProgressInfo>(info =>
        {
            if (updateWindow is null)
            {
                updateWindow = new UpdateWindow();
                desktop.MainWindow = updateWindow;
                updateWindow.Show();
            }

            updateWindow.SetProgress(info);
        });

        bool updateStarted = false;
#if !DEBUG
        updateStarted = await AutoUpdateService.CheckBeforeStartAsync(progress);
#endif
        if (updateStarted)
        {
            desktop.Shutdown();
            return;
        }

        if (updateWindow is not null)
        {
            updateWindow.Close();
        }

        AccountSessionStore.DeleteLegacyAuthenticationData();
        AccountAuthService accountAuth = new();
        bool authenticated = await accountAuth.ValidateStoredSessionAsync();
        Window nextWindow = authenticated ? new MainWindow() : new LicenseWindow();
        if (DisclaimerBootState.ShouldShowForCurrentBoot())
        {
            DisclaimerBootState.MarkShownForCurrentBoot();
            desktop.MainWindow = new DisclaimerWindow(nextWindow);
        }
        else
        {
            desktop.MainWindow = nextWindow;
        }

        desktop.MainWindow.Show();
        _ = SharedPaddleOcrService.WarmUpAsync();
        desktop.ShutdownMode = ShutdownMode.OnMainWindowClose;
    }
}
