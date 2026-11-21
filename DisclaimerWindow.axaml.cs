using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using LQAUTO.Core;

namespace LQAUTO;

public partial class DisclaimerWindow : Window
{
    private readonly Window _nextWindow;

    public DisclaimerWindow(Window nextWindow)
    {
        InitializeComponent();
        UiLocalizationService.Apply(this);
        _nextWindow = nextWindow;
    }

    private void TitleDragArea_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            BeginMoveDrag(e);
        }
    }

    private void MinimizeButton_Click(object? sender, RoutedEventArgs e)
    {
        WindowState = WindowState.Minimized;
    }

    private void MaximizeButton_Click(object? sender, RoutedEventArgs e)
    {
        WindowState = WindowState == WindowState.Maximized
            ? WindowState.Normal
            : WindowState.Maximized;
    }

    private void CloseButton_Click(object? sender, RoutedEventArgs e)
    {
        Close();
    }

    private void AgreeCheckBox_Click(object? sender, RoutedEventArgs e)
    {
        ContinueButton.IsEnabled = AgreeCheckBox.IsChecked == true;
    }

    private void ExitButton_Click(object? sender, RoutedEventArgs e)
    {
        Close();
    }

    private void ContinueButton_Click(object? sender, RoutedEventArgs e)
    {
        if (AgreeCheckBox.IsChecked != true)
        {
            return;
        }

        if (Application.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = _nextWindow;
        }

        _nextWindow.Show();
        Close();
    }
}
