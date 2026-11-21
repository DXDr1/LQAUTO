using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using LQAUTO.Core;
using LQAUTO.FiveMServices;

namespace LQAUTO.Modules.CauCa;

public partial class RegionSelectorWindow : Window
{
    private const int SM_XVIRTUALSCREEN = 76;
    private const int SM_YVIRTUALSCREEN = 77;
    private const int SM_CXVIRTUALSCREEN = 78;
    private const int SM_CYVIRTUALSCREEN = 79;
    private const uint SWP_NOZORDER = 0x0004;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_SHOWWINDOW = 0x0040;

    private bool _isSelecting;
    private bool _hasResult;
    private Point _startPoint;
    private Point _currentPoint;
    private TaskCompletionSource<ScreenRegion?> _completion = new();

    public RegionSelectorWindow()
    {
        InitializeComponent();
        UiLocalizationService.Apply(this);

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

    public Task<ScreenRegion?> SelectRegionAsync()
    {
        Show();
        return _completion.Task;
    }

    private void RootCanvas_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        _isSelecting = true;

        _startPoint = e.GetPosition(RootCanvas);
        _currentPoint = _startPoint;

        SelectionBorder.IsVisible = true;

        UpdateSelectionBox();

        e.Pointer.Capture(RootCanvas);
    }

    private void RootCanvas_PointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_isSelecting)
        {
            return;
        }

        _currentPoint = e.GetPosition(RootCanvas);

        UpdateSelectionBox();
    }

    private void RootCanvas_PointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!_isSelecting)
        {
            return;
        }

        _isSelecting = false;

        e.Pointer.Capture(null);

        _currentPoint = e.GetPosition(RootCanvas);

        ScreenRegion? region = BuildRegion();

        _hasResult = true;
        _completion.TrySetResult(region);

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

    private void UpdateSelectionBox()
    {
        double left = Math.Min(_startPoint.X, _currentPoint.X);
        double top = Math.Min(_startPoint.Y, _currentPoint.Y);
        double width = Math.Abs(_currentPoint.X - _startPoint.X);
        double height = Math.Abs(_currentPoint.Y - _startPoint.Y);

        Canvas.SetLeft(SelectionBorder, left);
        Canvas.SetTop(SelectionBorder, top);

        SelectionBorder.Width = width;
        SelectionBorder.Height = height;
    }

    private ScreenRegion? BuildRegion()
    {
        double left = Math.Min(_startPoint.X, _currentPoint.X);
        double top = Math.Min(_startPoint.Y, _currentPoint.Y);
        double width = Math.Abs(_currentPoint.X - _startPoint.X);
        double height = Math.Abs(_currentPoint.Y - _startPoint.Y);

        if (width < 10 || height < 10)
        {
            return null;
        }

        PixelPoint screenPoint = this.PointToScreen(new Point(left, top));
        PixelPoint screenEndPoint = this.PointToScreen(new Point(left + width, top + height));

        ScreenRegion absoluteRegion = new ScreenRegion
        {
            X = Math.Min(screenPoint.X, screenEndPoint.X),
            Y = Math.Min(screenPoint.Y, screenEndPoint.Y),
            Width = Math.Abs(screenEndPoint.X - screenPoint.X),
            Height = Math.Abs(screenEndPoint.Y - screenPoint.Y)
        };

        return FiveMTargetService.MakeRelativeIfTargetActive(absoluteRegion);
    }

    private void MoveToVirtualDesktop()
    {
        int virtualX = GetSystemMetrics(SM_XVIRTUALSCREEN);
        int virtualY = GetSystemMetrics(SM_YVIRTUALSCREEN);
        int virtualWidth = GetSystemMetrics(SM_CXVIRTUALSCREEN);
        int virtualHeight = GetSystemMetrics(SM_CYVIRTUALSCREEN);

        if (virtualWidth <= 0 || virtualHeight <= 0)
        {
            return;
        }

        Position = new PixelPoint(virtualX, virtualY);
        Width = virtualWidth / RenderScaling;
        Height = virtualHeight / RenderScaling;

        IntPtr? handle = TryGetPlatformHandle()?.Handle;

        if (handle == null || handle.Value == IntPtr.Zero)
        {
            return;
        }

        SetWindowPos(
            handle.Value,
            IntPtr.Zero,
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
        IntPtr hWnd,
        IntPtr hWndInsertAfter,
        int x,
        int y,
        int cx,
        int cy,
        uint uFlags);
}
