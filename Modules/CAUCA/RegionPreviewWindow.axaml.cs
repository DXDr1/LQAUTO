using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using LQAUTO.Core;

namespace LQAUTO.Modules.CauCa;

public partial class RegionPreviewWindow : Window
{
    private DirectXPrimitiveOverlayRenderer? _directXRenderer;

    public RegionPreviewWindow(ScreenRegion region, bool followSlantedHud = false)
    {
        InitializeComponent();
        ShowActivated = false;

        Opened += async (_, _) =>
        {
            OverlayWindowHelper.ApplyFiveMClientBounds(this);
            OverlayWindowHelper.MakeNonActivatingOverlay(this, clickThrough: true);
            ScreenRegion resolvedRegion = ScreenCaptureService.ResolveRegion(region);
            Avalonia.PixelRect overlayArea = OverlayWindowHelper.GetFiveMClientAreaOrPrimary();

            float left = Math.Max(0, resolvedRegion.X - overlayArea.X);
            float top = Math.Max(0, resolvedRegion.Y - overlayArea.Y);
            float width = Math.Max(1, resolvedRegion.Width);
            float height = Math.Max(1, resolvedRegion.Height);

            float measuredRatio = resolvedRegion.IsSlantedHud
                ? (float)Math.Clamp(resolvedRegion.HudSlantRatio, 0.12, 0.82)
                : 0.46f;
            float slant = followSlantedHud
                ? Math.Min(height * measuredRatio, width * 0.10f)
                : 0f;
            // HUD thật có hai đầu cắt chéo, không phải một hình chữ nhật bị
            // xoay: góc trên-trái và dưới-phải đều có inset theo độ dày thanh.
            float endCap = followSlantedHud ? Math.Min(height * 0.20f, width * 0.035f) : 0f;
            Point p0 = new(left + endCap, top + slant);
            Point p1 = new(left + width, top);
            Point p2 = new(left + width - endCap, top + height - slant);
            Point p3 = new(left, top + height);

            PreviewPolygon.Points = [p0, p1, p2, p3];
            PreviewPolygon.IsVisible = true;

            if (DirectXPrimitiveOverlayRenderer.TryCreate(this, out _directXRenderer) && _directXRenderer.Begin())
            {
                Vortice.Mathematics.Color4 line = new(1f, 0f, 0f, 0.95f);
                _directXRenderer.DrawLine((float)p0.X, (float)p0.Y, (float)p1.X, (float)p1.Y, line, 3f);
                _directXRenderer.DrawLine((float)p1.X, (float)p1.Y, (float)p2.X, (float)p2.Y, line, 3f);
                _directXRenderer.DrawLine((float)p2.X, (float)p2.Y, (float)p3.X, (float)p3.Y, line, 3f);
                _directXRenderer.DrawLine((float)p3.X, (float)p3.Y, (float)p0.X, (float)p0.Y, line, 3f);
                _directXRenderer.End();
            }

            await Task.Delay(2000);

            if (IsVisible)
            {
                Close();
            }
        };

        Closed += (_, _) =>
        {
            _directXRenderer?.Dispose();
            _directXRenderer = null;
        };
    }

    private void Window_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
        }
    }
}
