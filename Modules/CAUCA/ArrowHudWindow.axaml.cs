using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Media;
using Avalonia.Threading;
using LQAUTO.Core;
using LQAUTO.Modules.RuaDa;

namespace LQAUTO.Modules.CauCa;

public partial class ArrowHudWindow : Window
{
    private static readonly IBrush AccentBrush = new SolidColorBrush(Color.Parse("#E8C547"));
    private static readonly IBrush FillBrush = new SolidColorBrush(Color.Parse("#22E8C547"));

    public ArrowHudWindow()
    {
        InitializeComponent();
        ShowActivated = false;
        Opened += (_, _) =>
        {
            OverlayWindowHelper.ApplyFiveMClientBounds(this);
            OverlayWindowHelper.MakeNonActivatingOverlay(this, clickThrough: true);
        };
    }

    public void UpdateDetections(ScreenRegion region, IReadOnlyList<ArrowDetectionResult> arrows)
    {
        if (!Dispatcher.UIThread.CheckAccess())
        {
            Dispatcher.UIThread.Post(() => UpdateDetections(region, arrows));
            return;
        }

        OverlayWindowHelper.ApplyFiveMClientBounds(this);
        PixelRect overlayArea = OverlayWindowHelper.GetFiveMClientAreaOrPrimary();
        ScreenRegion resolved = ScreenCaptureService.ResolveRegion(region);
        HudCanvas.Children.Clear();

        foreach (ArrowDetectionResult arrow in arrows)
        {
            double left = resolved.X - overlayArea.X + arrow.X - 3;
            double top = resolved.Y - overlayArea.Y + arrow.Y - 3;
            double width = Math.Max(12, arrow.Width + 6);
            double height = Math.Max(12, arrow.Height + 6);

            var box = new Rectangle
            {
                Width = width,
                Height = height,
                Stroke = AccentBrush,
                StrokeThickness = 2,
                Fill = FillBrush,
                RadiusX = 2,
                RadiusY = 2
            };
            Canvas.SetLeft(box, left);
            Canvas.SetTop(box, top);
            HudCanvas.Children.Add(box);

            var label = new TextBlock
            {
                Text = arrow.Direction,
                Foreground = AccentBrush,
                Background = new SolidColorBrush(Color.Parse("#CC101312")),
                FontSize = 10,
                FontWeight = FontWeight.SemiBold,
                Padding = new Thickness(3, 1)
            };
            Canvas.SetLeft(label, left);
            Canvas.SetTop(label, Math.Max(0, top - 18));
            HudCanvas.Children.Add(label);
        }
    }

    public void ClearDetections()
    {
        if (Dispatcher.UIThread.CheckAccess())
            HudCanvas.Children.Clear();
        else
            Dispatcher.UIThread.Post(() => HudCanvas.Children.Clear());
    }

    public void UpdateSharkDetection(ScreenRegion region, StopDetectionResult result)
    {
        if (!Dispatcher.UIThread.CheckAccess())
        {
            Dispatcher.UIThread.Post(() => UpdateSharkDetection(region, result));
            return;
        }

        OverlayWindowHelper.ApplyFiveMClientBounds(this);
        PixelRect overlayArea = OverlayWindowHelper.GetFiveMClientAreaOrPrimary();
        ScreenRegion resolved = ScreenCaptureService.ResolveRegion(result.ScanRegion ?? region);
        HudCanvas.Children.Clear();

        bool hasTextBox = result.Width > 0 && result.Height > 0;
        double left = resolved.X - overlayArea.X + (hasTextBox ? result.X - 4 : 0);
        double top = resolved.Y - overlayArea.Y + (hasTextBox ? result.Y - 4 : 0);
        double width = hasTextBox ? Math.Max(24, result.Width + 8) : resolved.Width;
        double height = hasTextBox ? Math.Max(18, result.Height + 8) : resolved.Height;
        IBrush sharkBrush = new SolidColorBrush(Color.Parse("#FF5C5C"));

        var box = new Rectangle
        {
            Width = width,
            Height = height,
            Stroke = sharkBrush,
            StrokeThickness = 3,
            Fill = new SolidColorBrush(Color.Parse("#22FF5C5C")),
            RadiusX = 3,
            RadiusY = 3
        };
        Canvas.SetLeft(box, left);
        Canvas.SetTop(box, top);
        HudCanvas.Children.Add(box);

        var label = new TextBlock
        {
            Text = $"CÁ MẬP  {result.Score:P0}",
            Foreground = sharkBrush,
            Background = new SolidColorBrush(Color.Parse("#E6101312")),
            FontSize = 11,
            FontWeight = FontWeight.Bold,
            Padding = new Thickness(4, 2)
        };
        Canvas.SetLeft(label, left);
        Canvas.SetTop(label, Math.Max(0, top - 22));
        HudCanvas.Children.Add(label);
    }
}
