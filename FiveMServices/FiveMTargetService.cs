using System;
using LQAUTO.Modules.CauCa;

namespace LQAUTO.FiveMServices;

public static class FiveMTargetService
{
    private static readonly object Gate = new();
    private static FiveMTargetSettings _settings = FiveMTargetSettings.Load();
    private static FiveMWindowInfo? _currentWindow;

    public static FiveMTargetSettings Settings
    {
        get
        {
            lock (Gate)
                return _settings;
        }
    }

    public static FiveMWindowInfo? CurrentWindow
    {
        get
        {
            lock (Gate)
                return _currentWindow;
        }
    }

    public static void UpdateSettings(FiveMTargetSettings settings)
    {
        lock (Gate)
        {
            _settings = settings;
            _settings.Save();
            _currentWindow = null;
        }
    }

    public static FiveMWindowInfo? ResolveWindow()
    {
        lock (Gate)
        {
            FiveMWindowInfo? manualWindow = _settings.Mode == FiveMTargetMode.ManualWindow
                ? FiveMWindowTracker.FindManualWindow(_settings)
                : null;

            _currentWindow = manualWindow != null &&
                             manualWindow.IsValid &&
                             FiveMWindowTracker.IsFiveM(manualWindow)
                ? manualWindow
                : FiveMWindowTracker.FindFiveMWindow();

            return _currentWindow;
        }
    }

    public static bool IsFiveMAvailable()
    {
        FiveMWindowInfo? window = ResolveWindow();
        return window != null && window.IsValid && FiveMWindowTracker.IsFiveM(window);
    }

    public static bool CanScanNow()
    {
        FiveMWindowInfo? window = ResolveWindow();
        if (window == null || !window.IsValid || !FiveMWindowTracker.IsFiveM(window))
            return false;

        return true;
    }

    public static ScreenRegion MakeRelativeIfTargetActive(ScreenRegion absoluteRegion)
    {
        if (absoluteRegion.IsRelativeToFiveM)
            return NormalizeRelativeRegion(absoluteRegion);

        FiveMWindowInfo? window = ResolveWindow();
        if (window == null || !window.IsValid || !FiveMWindowTracker.IsFiveM(window))
            throw new InvalidOperationException("Không tìm thấy cửa sổ FiveM.");

        int left = Math.Max(absoluteRegion.X, window.ClientX);
        int top = Math.Max(absoluteRegion.Y, window.ClientY);
        int right = Math.Min(absoluteRegion.X + absoluteRegion.Width, window.ClientX + window.ClientWidth);
        int bottom = Math.Min(absoluteRegion.Y + absoluteRegion.Height, window.ClientY + window.ClientHeight);

        if (right <= left || bottom <= top)
            throw new InvalidOperationException("Vùng chọn không nằm trong cửa sổ FiveM.");

        int relativeX = left - window.ClientX;
        int relativeY = top - window.ClientY;
        int width = right - left;
        int height = bottom - top;

        return new ScreenRegion
        {
            X = relativeX,
            Y = relativeY,
            Width = width,
            Height = height,
            IsRelativeToFiveM = true,
            BaseClientWidth = window.ClientWidth,
            BaseClientHeight = window.ClientHeight,
            RelativeX = window.ClientWidth > 0 ? relativeX / (double)window.ClientWidth : 0,
            RelativeY = window.ClientHeight > 0 ? relativeY / (double)window.ClientHeight : 0,
            RelativeWidth = window.ClientWidth > 0 ? width / (double)window.ClientWidth : 0,
            RelativeHeight = window.ClientHeight > 0 ? height / (double)window.ClientHeight : 0,
            IsSlantedHud = absoluteRegion.IsSlantedHud,
            HudSlantRatio = absoluteRegion.HudSlantRatio
        };
    }

    public static ScreenRegion NormalizeRelativeRegion(ScreenRegion region)
    {
        if (!region.IsRelativeToFiveM)
            return MakeRelativeIfTargetActive(region);

        FiveMWindowInfo? window = ResolveWindow();
        int baseWidth = region.BaseClientWidth > 0 ? region.BaseClientWidth : window?.ClientWidth ?? 1;
        int baseHeight = region.BaseClientHeight > 0 ? region.BaseClientHeight : window?.ClientHeight ?? 1;

        double relativeX = Math.Clamp(region.RelativeX, 0.0, 0.999);
        double relativeY = Math.Clamp(region.RelativeY, 0.0, 0.999);
        double relativeWidth = Math.Clamp(region.RelativeWidth, 0.001, Math.Max(0.001, 1.0 - relativeX));
        double relativeHeight = Math.Clamp(region.RelativeHeight, 0.001, Math.Max(0.001, 1.0 - relativeY));

        int x = (int)Math.Round(relativeX * baseWidth);
        int y = (int)Math.Round(relativeY * baseHeight);
        int width = Math.Max(1, (int)Math.Round(relativeWidth * baseWidth));
        int height = Math.Max(1, (int)Math.Round(relativeHeight * baseHeight));

        return new ScreenRegion
        {
            X = x,
            Y = y,
            Width = width,
            Height = height,
            IsRelativeToFiveM = true,
            BaseClientWidth = baseWidth,
            BaseClientHeight = baseHeight,
            RelativeX = relativeX,
            RelativeY = relativeY,
            RelativeWidth = relativeWidth,
            RelativeHeight = relativeHeight,
            IsSlantedHud = region.IsSlantedHud,
            HudSlantRatio = region.HudSlantRatio
        };
    }

    public static ScreenRegion ResolveRegion(ScreenRegion region)
    {
        if (!region.IsRelativeToFiveM)
            return region;

        FiveMWindowInfo? window = ResolveWindow();
        if (window == null || !window.IsValid || !FiveMWindowTracker.IsFiveM(window))
            return region;

        int x = window.ClientX + (int)Math.Round(region.RelativeX * window.ClientWidth);
        int y = window.ClientY + (int)Math.Round(region.RelativeY * window.ClientHeight);
        int width = Math.Max(1, (int)Math.Round(region.RelativeWidth * window.ClientWidth));
        int height = Math.Max(1, (int)Math.Round(region.RelativeHeight * window.ClientHeight));

        return new ScreenRegion
        {
            X = x,
            Y = y,
            Width = width,
            Height = height,
            IsRelativeToFiveM = false,
            IsSlantedHud = region.IsSlantedHud,
            HudSlantRatio = region.HudSlantRatio
        };
    }

    public static string GetStatusText()
    {
        FiveMTargetSettings settings = Settings;
        FiveMWindowInfo? window = ResolveWindow();
        if (window == null)
            return "Đang capture: Chưa thấy FiveM";

        if (!FiveMWindowTracker.IsFiveM(window))
            return "Đang capture: Cửa sổ đã chọn không phải FiveM";

        string foreground = settings.OnlyWhenForeground && !FiveMWindowTracker.IsForeground(window.Handle)
            ? " | Đang Alt+Tab: tạm dừng"
            : string.Empty;

        string pickerNote;
        if (settings.Mode == FiveMTargetMode.ManualWindow)
        {
            string? pickedName = FiveMAppCaptureService.PickedItemName;
            pickerNote = string.IsNullOrWhiteSpace(pickedName)
                ? " | App Capture: chưa chọn"
                : $" | App Capture: {pickedName}";
        }
        else
        {
            pickerNote = " | App Capture: tự động";
        }

        return $"Đang capture: {window.ProcessName} ({window.ClientWidth}x{window.ClientHeight}){pickerNote}{foreground}";
    }
}
