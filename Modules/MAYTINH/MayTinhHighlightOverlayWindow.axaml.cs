using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using LQAUTO.Core;
using LQAUTO.Modules.CauCa;

namespace LQAUTO.Modules.MayTinh;

public partial class MayTinhHighlightOverlayWindow : Window
{
    private bool _hideFromCapture = true;
    private readonly List<Control> _multiHighlightControls = new();
    private readonly List<HighlightRect> _directXHighlights = new();
    private DirectXPrimitiveOverlayRenderer? _directXRenderer;

    public MayTinhHighlightOverlayWindow()
    {
        InitializeComponent();
        ShowActivated = false;

        Opened += (_, _) =>
        {
            EnableClickThrough();
            ApplyDisplayAffinity();
            EnsureDirectXRenderer();
        };

        Closed += (_, _) =>
        {
            _directXRenderer?.Dispose();
            _directXRenderer = null;
        };
    }

    public void UpdateSettings(bool hideFromCapture)
    {
        _hideFromCapture = hideFromCapture;
        ApplyDisplayAffinity();
    }

    public void ShowEmpty(ScreenRegion selectedRegion)
    {
        ShowOverlayIfNeeded();

        ScreenRegion resolvedRegion = ScreenCaptureService.ResolveRegion(selectedRegion);

        Position = new PixelPoint(resolvedRegion.X, resolvedRegion.Y);
        Width = resolvedRegion.Width;
        Height = resolvedRegion.Height;

        ClearHighlight();
    }

    public void ShowWord(ScreenRegion selectedRegion, MayTinhWordDetection word)
    {
        ShowWords(selectedRegion, new[] { word });
    }

    public void ShowWords(ScreenRegion selectedRegion, IEnumerable<MayTinhWordDetection> words)
    {
        ShowOverlayIfNeeded();

        ScreenRegion resolvedRegion = ScreenCaptureService.ResolveRegion(selectedRegion);

        Position = new PixelPoint(resolvedRegion.X, resolvedRegion.Y);
        Width = resolvedRegion.Width;
        Height = resolvedRegion.Height;

        ClearHighlight();

        List<MayTinhWordDetection> orderedWords = words
            .Where(word => !string.IsNullOrWhiteSpace(word.Text))
            .OrderByDescending(word => word.Bottom)
            .ThenBy(word => word.X)
            .ToList();

        for (int index = 0; index < orderedWords.Count; index++)
        {
            MayTinhWordDetection word = orderedWords[index];
            if (EnsureDirectXRenderer())
            {
                AddDirectXWordHighlight(selectedRegion, word);
                AddWordLabel(selectedRegion, word, index + 1);
            }
            else
            {
                AddWordHighlight(selectedRegion, word, index + 1);
            }
        }

        if (_directXHighlights.Count > 0)
        {
            RenderDirectXHighlights();
        }
    }

    public void ClearHighlight()
    {
        HighlightBorder.IsVisible = false;
        HighlightText.IsVisible = false;

        foreach (Control control in _multiHighlightControls)
        {
            RootCanvas.Children.Remove(control);
        }

        _multiHighlightControls.Clear();
        _directXHighlights.Clear();
        ClearDirectXSurface();
    }

    private void AddWordHighlight(ScreenRegion selectedRegion, MayTinhWordDetection word, int orderNumber)
    {
        double pad = 5;
        double left = Math.Max(0, word.X - pad);
        double top = Math.Max(0, word.Y - pad);
        double width = Math.Min(selectedRegion.Width - left, word.Width + pad * 2);
        double height = Math.Min(selectedRegion.Height - top, word.Height + pad * 2);

        Border border = new Border
        {
            Width = width,
            Height = height,
            BorderBrush = Brushes.Yellow,
            BorderThickness = new Thickness(2),
            CornerRadius = new CornerRadius(4),
            Background = new SolidColorBrush(Color.FromArgb(34, 255, 255, 77))
        };

        TextBlock label = new TextBlock
        {
            Text = $"{orderNumber}. {word.Text}",
            Foreground = Brushes.Yellow,
            FontSize = 14,
            FontWeight = FontWeight.Bold,
            Background = new SolidColorBrush(Color.FromArgb(180, 0, 0, 0))
        };

        Canvas.SetLeft(border, left);
        Canvas.SetTop(border, top);

        Canvas.SetLeft(label, left);
        Canvas.SetTop(label, Math.Max(0, top - 22));

        RootCanvas.Children.Add(border);
        RootCanvas.Children.Add(label);
        _multiHighlightControls.Add(border);
        _multiHighlightControls.Add(label);
    }

    private void AddDirectXWordHighlight(ScreenRegion selectedRegion, MayTinhWordDetection word)
    {
        HighlightRect rect = CreateHighlightRect(selectedRegion, word);
        _directXHighlights.Add(rect);
    }

    private void AddWordLabel(ScreenRegion selectedRegion, MayTinhWordDetection word, int orderNumber)
    {
        HighlightRect rect = CreateHighlightRect(selectedRegion, word);

        TextBlock label = new TextBlock
        {
            Text = $"{orderNumber}. {word.Text}",
            Foreground = Brushes.Yellow,
            FontSize = 14,
            FontWeight = FontWeight.Bold,
            Background = new SolidColorBrush(Color.FromArgb(180, 0, 0, 0))
        };

        Canvas.SetLeft(label, rect.Left);
        Canvas.SetTop(label, Math.Max(0, rect.Top - 22));

        RootCanvas.Children.Add(label);
        _multiHighlightControls.Add(label);
    }

    private static HighlightRect CreateHighlightRect(ScreenRegion selectedRegion, MayTinhWordDetection word)
    {
        double pad = 5;
        double left = Math.Max(0, word.X - pad);
        double top = Math.Max(0, word.Y - pad);
        double width = Math.Min(selectedRegion.Width - left, word.Width + pad * 2);
        double height = Math.Min(selectedRegion.Height - top, word.Height + pad * 2);

        return new HighlightRect((float)left, (float)top, (float)width, (float)height);
    }

    private bool EnsureDirectXRenderer()
    {
        if (_directXRenderer != null)
        {
            return true;
        }

        return DirectXPrimitiveOverlayRenderer.TryCreate(this, out _directXRenderer);
    }

    private void RenderDirectXHighlights()
    {
        if (_directXRenderer == null || !_directXRenderer.Begin())
        {
            return;
        }

        foreach (HighlightRect rect in _directXHighlights)
        {
            _directXRenderer.FillRectangle(rect.Left, rect.Top, rect.Width, rect.Height, new Vortice.Mathematics.Color4(1f, 1f, 0.3f, 0.13f));
            _directXRenderer.DrawRectangle(rect.Left, rect.Top, rect.Width, rect.Height, new Vortice.Mathematics.Color4(1f, 1f, 0f, 0.95f), 2f);
        }

        _directXRenderer.End();
    }

    private void ClearDirectXSurface()
    {
        if (_directXRenderer == null || !_directXRenderer.Begin())
        {
            return;
        }

        _directXRenderer.End();
    }

    private void ShowOverlayIfNeeded()
    {
        if (IsVisible)
        {
            return;
        }

        Show();
        EnableClickThrough();
        ApplyDisplayAffinity();
        EnsureDirectXRenderer();
    }

    private void EnableClickThrough()
    {
        OverlayWindowHelper.MakeNonActivatingOverlay(this, clickThrough: true);
    }

    private void ApplyDisplayAffinity()
    {
        OverlayWindowHelper.SetDisplayAffinity(this, _hideFromCapture);
    }

    private readonly record struct HighlightRect(float Left, float Top, float Width, float Height);
}
