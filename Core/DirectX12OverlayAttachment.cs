using System;
using Avalonia.Controls;
using Vortice.DirectComposition;

namespace LQAUTO.Core;

public sealed class DirectX12OverlayAttachment : IDisposable
{
    private readonly IDCompositionTarget _target;
    private readonly IDCompositionVisual _rootVisual;

    private DirectX12OverlayAttachment(IDCompositionTarget target, IDCompositionVisual rootVisual)
    {
        _target = target;
        _rootVisual = rootVisual;
    }

    public static bool TryAttach(Window window, out DirectX12OverlayAttachment attachment)
    {
        attachment = null!;

        try
        {
            nint hwnd = window.TryGetPlatformHandle()?.Handle ?? 0;
            if (hwnd == 0 || !DirectX12OverlayBackend.TryGetShared(out DirectX12OverlayBackend backend))
            {
                return false;
            }

            backend.CompositionDevice.CreateTargetForHwnd(hwnd, true, out IDCompositionTarget target);
            backend.CompositionDevice.CreateVisual(out IDCompositionVisual rootVisual);
            target.SetRoot(rootVisual);
            backend.CompositionDevice.Commit();

            attachment = new DirectX12OverlayAttachment(target, rootVisual);
            return true;
        }
        catch
        {
            attachment = null!;
            return false;
        }
    }

    public void Dispose()
    {
        _rootVisual.Dispose();
        _target.Dispose();
    }
}
