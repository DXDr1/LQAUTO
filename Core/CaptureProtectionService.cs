using System;
using Avalonia.Threading;

namespace LQAUTO.Core;

public static class CaptureProtectionService
{
    private static DispatcherTimer? _scanTimer;
    private static bool _enabled;

    public static void Initialize(bool enabled)
    {
        _enabled = enabled;
        OverlayHubService.SetHideFromCapture(enabled);
        OverlayHubService.HideFromCaptureChanged -= OnHideFromCaptureChanged;
        OverlayHubService.HideFromCaptureChanged += OnHideFromCaptureChanged;

        _scanTimer ??= CreateTimer();
        if (!_scanTimer.IsEnabled)
            _scanTimer.Start();

        ApplyToAllWindows();
    }

    private static DispatcherTimer CreateTimer()
    {
        DispatcherTimer timer = new()
        {
            Interval = TimeSpan.FromMilliseconds(100)
        };
        timer.Tick += (_, _) => ApplyToAllWindows();
        return timer;
    }

    private static void OnHideFromCaptureChanged(bool enabled)
    {
        _enabled = enabled;
        if (Dispatcher.UIThread.CheckAccess())
            ApplyToAllWindows();
        else
            Dispatcher.UIThread.Post(ApplyToAllWindows);
    }

    private static void ApplyToAllWindows()
        => OverlayWindowHelper.SetDisplayAffinityForCurrentProcessWindows(_enabled);
}
