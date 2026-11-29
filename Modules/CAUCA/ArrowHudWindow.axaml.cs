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

    public void UpdateOcrDetections(ScreenRegion region, IReadOnlyList<OcrTextDetectionResult> results)
    {
        if (!Dispatcher.UIThread.CheckAccess())
        {
            Dispatcher.UIThread.Post(() => UpdateOcrDetections(region, results));
            return;
        }

        OverlayWindowHelper.ApplyFiveMClientBounds(this);
        PixelRect overlayArea = OverlayWindowHelper.GetFiveMClientAreaOrPrimary();
        ScreenRegion resolved = ScreenCaptureService.ResolveRegion(region);
        HudCanvas.Children.Clear();

        foreach (OcrTextDetectionResult result in results)
        {
            bool isShark = string.Equals(result.Text, "Cá Mập", StringComparison.Ordinal);
            IBrush color = new SolidColorBrush(Color.Parse(isShark ? "#FF5C5C" : "#55D8FF"));
            double left = resolved.X - overlayArea.X + result.X - 4;
            double top = resolved.Y - overlayArea.Y + result.Y - 4;
            double width = Math.Max(20, result.Width + 8);
            double height = Math.Max(16, result.Height + 8);

            var box = new Rectangle
            {
                Width = width,
                Height = height,
                Stroke = color,
                StrokeThickness = isShark ? 3 : 2,
                Fill = new SolidColorBrush(Color.Parse(isShark ? "#22FF5C5C" : "#1655D8FF")),
                RadiusX = 3,
                RadiusY = 3
            };
            Canvas.SetLeft(box, left);
            Canvas.SetTop(box, top);
            HudCanvas.Children.Add(box);

            var label = new TextBlock
            {
                Text = $"{result.Text}  {(isShark ? "TRUE" : "FALSE")}",
                Foreground = color,
                Background = new SolidColorBrush(Color.Parse("#E6101312")),
                FontSize = 11,
                FontWeight = FontWeight.SemiBold,
                Padding = new Thickness(4, 2)
            };
            Canvas.SetLeft(label, left);
            Canvas.SetTop(label, Math.Max(0, top - 22));
            HudCanvas.Children.Add(label);
        }
    }

    public void UpdateCastPromptDetection(ScreenRegion region, StopDetectionResult result)
    {
        if (!Dispatcher.UIThread.CheckAccess())
        {
            Dispatcher.UIThread.Post(() => UpdateCastPromptDetection(region, result));
            return;
        }

        OverlayWindowHelper.ApplyFiveMClientBounds(this);
        PixelRect overlayArea = OverlayWindowHelper.GetFiveMClientAreaOrPrimary();
        ScreenRegion resolved = ScreenCaptureService.ResolveRegion(region);
        HudCanvas.Children.Clear();

        IBrush color = new SolidColorBrush(Color.Parse("#65FF8A"));
        double left = resolved.X - overlayArea.X + result.X - 4;
        double top = resolved.Y - overlayArea.Y + result.Y - 4;
        double width = Math.Max(20, result.Width + 8);
        double height = Math.Max(16, result.Height + 8);

        var box = new Rectangle
        {
            Width = width,
            Height = height,
            Stroke = color,
            StrokeThickness = 3,
            Fill = new SolidColorBrush(Color.Parse("#2065FF8A")),
            RadiusX = 3,
            RadiusY = 3
        };
        Canvas.SetLeft(box, left);
        Canvas.SetTop(box, top);
        HudCanvas.Children.Add(box);

        var label = new TextBlock
        {
            Text = "DETECT",
            Foreground = color,
            Background = new SolidColorBrush(Color.Parse("#E6101312")),
            FontSize = 11,
            FontWeight = FontWeight.SemiBold,
            Padding = new Thickness(4, 2)
        };
        Canvas.SetLeft(label, left);
        Canvas.SetTop(label, Math.Max(0, top - 22));
        HudCanvas.Children.Add(label);
    }
}
