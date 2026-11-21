using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Interactivity;
using Avalonia.Media;
using LQAUTO.Core.Licensing;

namespace LQAUTO;

public partial class LicenseWindow : Window
{
    private readonly AccountAuthService _auth = new();

    public LicenseWindow()
    {
        InitializeComponent();
        MachineIdText.Text = _auth.MachineHash;
        StatusText.Text = "Nhập tài khoản hoặc đăng ký tài khoản mới.";
    }

    private async void Register_Click(object? sender, RoutedEventArgs e)
    {
        await RunActionAsync(() => _auth.RegisterAsync(UsernameBox.Text ?? ""));
    }

    private async void Login_Click(object? sender, RoutedEventArgs e)
    {
        AuthResult result = await RunActionAsync(() => _auth.LoginAsync(UsernameBox.Text ?? ""));
        if (!result.Success) return;

        MainWindow mainWindow = new();
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = mainWindow;
        }

        mainWindow.Show();
        Close();
    }

    private async System.Threading.Tasks.Task<AuthResult> RunActionAsync(Func<System.Threading.Tasks.Task<AuthResult>> action)
    {
        RegisterButton.IsEnabled = false;
        LoginButton.IsEnabled = false;
        StatusText.Foreground = new SolidColorBrush(Color.Parse("#C9912E"));
        StatusText.Text = "Đang kết nối máy chủ...";
        try
        {
            AuthResult result = await action();
            StatusText.Foreground = result.Success ? Brushes.LightGreen : new SolidColorBrush(Color.Parse("#FF7770"));
            StatusText.Text = result.Message;
            return result;
        }
        catch (Exception ex)
        {
            StatusText.Foreground = new SolidColorBrush(Color.Parse("#FF7770"));
            StatusText.Text = $"Không kết nối được máy chủ: {ex.Message}";
            return AuthResult.Fail(StatusText.Text);
        }
        finally
        {
            RegisterButton.IsEnabled = true;
            LoginButton.IsEnabled = true;
        }
    }

    private void Exit_Click(object? sender, RoutedEventArgs e) => Close();
}
