using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.Versioning;
using LQAUTO.FiveMServices;

namespace LQAUTO.Modules.CauCa;

public static class ScreenCaptureService
{
    [SupportedOSPlatform("windows")]
    public static Bitmap CaptureRegion(ScreenRegion region)
    {
        if (!FiveMTargetService.CanScanNow())
            return CreateEmpty(region);

        if (FiveMTargetService.Settings.Mode != FiveMTargetMode.Desktop)
        {
            Bitmap appBitmap = CaptureRegionWithAppCapture(region);
            if (!IsProbablyEmpty(appBitmap))
                return appBitmap;

            appBitmap.Dispose();
            return CaptureRegionFromScreen(region);
        }

        Bitmap desktopBitmap = CaptureRegionFromScreen(region);
        if (!IsProbablyEmpty(desktopBitmap))
            return desktopBitmap;

        desktopBitmap.Dispose();
        return CaptureRegionWithAppCapture(region);
    }

    [SupportedOSPlatform("windows")]
    private static Bitmap CaptureRegionFromScreen(ScreenRegion region)
    {
        ScreenRegion captureRegion = ResolveRegion(region);

        if (captureRegion.Width <= 0 || captureRegion.Height <= 0)
            throw new ArgumentOutOfRangeException(nameof(region), "Vung capture khong hop le.");

        Bitmap bitmap = new(captureRegion.Width, captureRegion.Height, PixelFormat.Format32bppArgb);

        using Graphics graphics = Graphics.FromImage(bitmap);

        graphics.CopyFromScreen(
            captureRegion.X,
            captureRegion.Y,
            0,
            0,
            new Size(captureRegion.Width, captureRegion.Height));

        return bitmap;
    }

    private static Bitmap CaptureRegionWithAppCapture(ScreenRegion region)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 20348))
            return CreateEmpty(region);

        try
        {
            return FiveMAppCaptureService.CaptureRegion(region);
        }
        catch
        {
            return CreateEmpty(region);
        }
    }

    private static Bitmap CreateEmpty(ScreenRegion region)
    {
        ScreenRegion fallbackRegion = ResolveRegion(region);
        int fallbackWidth = Math.Max(1, fallbackRegion.Width);
        int fallbackHeight = Math.Max(1, fallbackRegion.Height);
        return new Bitmap(fallbackWidth, fallbackHeight, PixelFormat.Format32bppArgb);
    }

    private static bool IsProbablyEmpty(Bitmap bitmap)
    {
        if (bitmap.Width <= 0 || bitmap.Height <= 0)
            return true;

        int stepX = Math.Max(1, bitmap.Width / 24);
        int stepY = Math.Max(1, bitmap.Height / 14);
        int checkedPixels = 0;

        for (int y = 0; y < bitmap.Height; y += stepY)
        {
            for (int x = 0; x < bitmap.Width; x += stepX)
            {
                Color pixel = bitmap.GetPixel(x, y);
                checkedPixels++;

                if (pixel.A > 0 && (pixel.R > 3 || pixel.G > 3 || pixel.B > 3))
                    return false;
            }
        }

        return checkedPixels > 0;
    }

    public static ScreenRegion ResolveRegion(ScreenRegion region)
    {
        return FiveMTargetService.ResolveRegion(region);
    }
}
