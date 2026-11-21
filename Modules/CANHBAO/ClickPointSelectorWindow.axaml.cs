using System.Threading.Tasks;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using LQAUTO.Core;

namespace LQAUTO.Modules.CanhBao;

public partial class ClickPointSelectorWindow : Window
{
    private const int SM_XVIRTUALSCREEN = 76;
    private const int SM_YVIRTUALSCREEN = 77;
    private const int SM_CXVIRTUALSCREEN = 78;
    private const int SM_CYVIRTUALSCREEN = 79;
    private const uint SWP_NOZORDER = 0x0004;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_SHOWWINDOW = 0x0040;

    private bool _hasResult;
    private TaskCompletionSource<PixelPoint?> _completion = new();

    public ClickPointSelectorWindow(bool dimBackground = true)
    {
        InitializeComponent();
        UiLocalizationService.Apply(this);

        if (!dimBackground)
        {
            Background = Brushes.Transparent;
            RootGrid.Background = Brushes.Transparent;
        }

        Opened += (_, _) =>
        {
            MoveToVirtualDesktop();
            Activate();
            Focus();
        };

        Closed += (_, _) =>
        {
            if (!_hasResult)
            {
                _completion.TrySetResult(null);
            }
        };
    }

    public Task<PixelPoint?> SelectPointAsync()
    {
        Show();
        return _completion.Task;
    }

    private void RootGrid_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        Point localPoint = e.GetPosition(this);
        PixelPoint screenPoint = this.PointToScreen(localPoint);

        _hasResult = true;
        _completion.TrySetResult(screenPoint);

        Close();
    }

    private void Window_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            _hasResult = true;
            _completion.TrySetResult(null);

            Close();
        }
    }

    private void MoveToVirtualDesktop()
    {
        int virtualX = GetSystemMetrics(SM_XVIRTUALSCREEN);
        int virtualY = GetSystemMetrics(SM_YVIRTUALSCREEN);
        int virtualWidth = GetSystemMetrics(SM_CXVIRTUALSCREEN);
        int virtualHeight = GetSystemMetrics(SM_CYVIRTUALSCREEN);

        if (virtualWidth <= 0 || virtualHeight <= 0)
            return;

        Position = new PixelPoint(virtualX, virtualY);
        Width = virtualWidth / RenderScaling;
        Height = virtualHeight / RenderScaling;

        nint handle = TryGetPlatformHandle()?.Handle ?? 0;
        if (handle == 0)
            return;

        SetWindowPos(
            handle,
            0,
            virtualX,
            virtualY,
            virtualWidth,
            virtualHeight,
            SWP_NOZORDER | SWP_NOACTIVATE | SWP_SHOWWINDOW);
    }

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int nIndex);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(
        nint hWnd,
        nint hWndInsertAfter,
        int x,
        int y,
        int cx,
        int cy,
        uint uFlags);
}
