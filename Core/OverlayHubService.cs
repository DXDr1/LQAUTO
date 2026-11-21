using System;

namespace LQAUTO.Core;

public static class OverlayHubService
{
    private static readonly object SyncRoot = new();
    private static bool _overlaysEnabled;
    private static bool _clockOverlayEnabled;
    private static bool _canhBaoAlertOverlayEnabled;
    private static bool _canhBaoHudOverlayEnabled;
    private static bool _mayTinhHighlightOverlayEnabled = true;
    private static bool _ruaDaCountdownOverlayEnabled;
    private static bool _hideFromCapture = true;

    public static bool OverlaysEnabled { get { lock (SyncRoot) return _overlaysEnabled; } }
    public static bool ClockOverlayEnabled { get { lock (SyncRoot) return _clockOverlayEnabled; } }
    public static bool CanhBaoAlertOverlayEnabled { get { lock (SyncRoot) return _canhBaoAlertOverlayEnabled; } }
    public static bool CanhBaoHudOverlayEnabled { get { lock (SyncRoot) return _canhBaoHudOverlayEnabled; } }
    public static bool MayTinhHighlightOverlayEnabled { get { lock (SyncRoot) return _mayTinhHighlightOverlayEnabled; } }
    public static bool RuaDaCountdownOverlayEnabled { get { lock (SyncRoot) return _ruaDaCountdownOverlayEnabled; } }
    public static bool HideFromCapture { get { lock (SyncRoot) return _hideFromCapture; } }

    public static event Action<bool>? OverlaysEnabledChanged;
    public static event Action<bool>? HideFromCaptureChanged;

    public static void SetOverlaysEnabled(bool enabled)
    {
        lock (SyncRoot)
            _overlaysEnabled = enabled;

        OverlaysEnabledChanged?.Invoke(enabled);
    }

    public static void SetOverlayOptions(bool clock, bool canhBaoAlert, bool canhBaoHud, bool mayTinhHighlight, bool ruaDaCountdown, bool hideFromCapture)
    {
        bool enabled;
        bool captureSettingChanged;
        lock (SyncRoot)
        {
            _clockOverlayEnabled = clock;
            _canhBaoAlertOverlayEnabled = canhBaoAlert;
            _canhBaoHudOverlayEnabled = canhBaoHud;
            _mayTinhHighlightOverlayEnabled = mayTinhHighlight;
            _ruaDaCountdownOverlayEnabled = ruaDaCountdown;
            captureSettingChanged = _hideFromCapture != hideFromCapture;
            _hideFromCapture = hideFromCapture;
            enabled = _overlaysEnabled;
        }

        if (captureSettingChanged)
            HideFromCaptureChanged?.Invoke(hideFromCapture);

        OverlaysEnabledChanged?.Invoke(enabled);
    }

    public static void SetHideFromCapture(bool hideFromCapture)
    {
        bool changed;
        lock (SyncRoot)
        {
            changed = _hideFromCapture != hideFromCapture;
            _hideFromCapture = hideFromCapture;
        }

        if (changed)
            HideFromCaptureChanged?.Invoke(hideFromCapture);
    }
}
