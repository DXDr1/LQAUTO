using Avalonia.Controls;
using LQAUTO.Core;

namespace LQAUTO;

public partial class UpdateWindow : Window
{
    public UpdateWindow()
    {
        InitializeComponent();
        UiLocalizationService.Apply(this);
    }

    public void SetProgress(UpdateProgressInfo progress)
    {
        VersionText.Text = UiLocalizationService.Translate(progress.VersionText);
        StatusText.Text = UiLocalizationService.Translate(progress.Status);
        DetailText.Text = UiLocalizationService.Translate(progress.Detail);

        if (progress.IsIndeterminate)
        {
            ProgressBar.IsIndeterminate = true;
            PercentText.Text = "";
        }
        else
        {
            ProgressBar.IsIndeterminate = false;
            ProgressBar.Value = progress.Percent;
            PercentText.Text = $"{progress.Percent:0}%";
        }
    }
}

public sealed class UpdateProgressInfo
{
    public string VersionText { get; init; } = "";
    public string Status { get; init; } = "";
    public string Detail { get; init; } = "";
    public double Percent { get; init; }
    public bool IsIndeterminate { get; init; }
}
