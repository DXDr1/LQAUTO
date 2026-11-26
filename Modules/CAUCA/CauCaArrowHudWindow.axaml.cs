using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using LQAUTO.Core;

namespace LQAUTO.Modules.CauCa;

public partial class CauCaArrowHudWindow : Window
{
    public CauCaArrowHudWindow()
    {
        InitializeComponent();
        ShowActivated = false;
        Opened += (_, _) => ApplyOverlayStyle();
    }

    public void ShowDetections(
        ScreenRegion selectedRegion,
        int captureWidth,
        int captureHeight,
        IReadOnlyList<ArrowDetectionResult> detections)
    {
        ScreenRegion resolved = ScreenCaptureService.ResolveRegion(selectedRegion);
        Position = new PixelPoint(resolved.X, resolved.Y);
        Width = resolved.Width;
        Height = resolved.Height;

        if (!IsVisible)
        {
            Show();
            ApplyOverlayStyle();
        }

        RootCanvas.Children.Clear();
        if (captureWidth <= 0 || captureHeight <= 0)
            return;

        double scaleX = resolved.Width / (double)captureWidth;
        double scaleY = resolved.Height / (double)captureHeight;

        foreach (ArrowDetectionResult detection in detections)
        {
            double left = Math.Max(0, detection.X * scaleX - 3);
            double top = Math.Max(0, detection.Y * scaleY - 3);
            double width = Math.Max(8, detection.Width * scaleX + 6);
            double height = Math.Max(8, detection.Height * scaleY + 6);

            Border box = new()
            {
                Width = width,
                Height = height,
                BorderBrush = new SolidColorBrush(Color.FromRgb(53, 255, 149)),
                BorderThickness = new Thickness(2),
                CornerRadius = new CornerRadius(3),
                Background = new SolidColorBrush(Color.FromArgb(34, 53, 255, 149)),
                IsHitTestVisible = false
            };

            TextBlock label = new()
            {
                Text = $"{detection.Direction} {detection.Score:P0}",
                Foreground = new SolidColorBrush(Color.FromRgb(53, 255, 149)),
                Background = new SolidColorBrush(Color.FromArgb(205, 5, 12, 9)),
                FontSize = 12,
                FontWeight = FontWeight.Bold,
                Padding = new Thickness(3, 1),
                IsHitTestVisible = false
            };

            Canvas.SetLeft(box, left);
            Canvas.SetTop(box, top);
            Canvas.SetLeft(label, left);
            Canvas.SetTop(label, Math.Max(0, top - 20));
            RootCanvas.Children.Add(box);
            RootCanvas.Children.Add(label);
        }
    }

    public void ClearHighlights()
    {
        RootCanvas.Children.Clear();
    }

    private void ApplyOverlayStyle()
    {
        OverlayWindowHelper.MakeNonActivatingOverlay(this, clickThrough: true);
        OverlayWindowHelper.SetDisplayAffinity(this, true);
    }
}
