using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using LQAUTO.Core;

namespace LQAUTO.Modules.RuaDa;

public partial class RuaDaCountdownOverlayWindow : Window
{
    private bool _hideFromCapture = true;

    public RuaDaCountdownOverlayWindow()
    {
        InitializeComponent();
        ShowActivated = false;
        Opened += (_, _) =>
        {
            EnableClickThrough();
            ApplyDisplayAffinity();
            MoveToScreenCenter();
            KeepTopmostWithoutActivation();
        };
    }

    public void Configure(bool hideFromCapture)
    {
        _hideFromCapture = hideFromCapture;
        ApplyDisplayAffinity();
        MoveToScreenCenter();
        KeepTopmostWithoutActivation();
    }

    public void UpdateCountdown(string hotkey, double remainingSeconds, double totalSeconds, bool running)
    {
        InfoText.Text = running ? $"{hotkey} • TỰ BẤM E" : $"{hotkey} • CHỜ";
        TimeText.Text = running ? $"{Math.Max(0, remainingSeconds):0.00}s" : "--.--s";

        double percent = running && totalSeconds > 0
            ? Math.Clamp(remainingSeconds / totalSeconds, 0, 1)
            : 0;

        if (FillBar.RenderTransform is not ScaleTransform scale)
        {
            scale = new ScaleTransform(0, 1);
            FillBar.RenderTransform = scale;
        }

        scale.ScaleX = percent;
        FillBar.Opacity = percent <= 0 ? 0.25 : 0.95;
    }

    private void MoveToScreenCenter()
    {
        try
        {
            PixelRect area = OverlayWindowHelper.GetFiveMClientAreaOrPrimary();

            int x = area.X + (int)Math.Round((area.Width - Width) / 2.0);
            int y = area.Y + (int)Math.Round((area.Height - Height) / 2.0);
            Position = new PixelPoint(x, y);
        }
        catch { }
    }


    private void KeepTopmostWithoutActivation()
    {
        OverlayWindowHelper.MakeNonActivatingOverlay(this, clickThrough: true);
    }

    private void EnableClickThrough()
    {
        OverlayWindowHelper.MakeNonActivatingOverlay(this, clickThrough: true);
    }

    private void ApplyDisplayAffinity()
    {
        OverlayWindowHelper.SetDisplayAffinity(this, _hideFromCapture);
    }

}
