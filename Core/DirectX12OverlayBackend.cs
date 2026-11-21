using System;
using Vortice.Direct3D;
using Vortice.Direct3D12;
using Vortice.DirectComposition;
using Vortice.DXGI;

namespace LQAUTO.Core;

public sealed class DirectX12OverlayBackend : IDisposable
{
    private static readonly object SyncRoot = new();
    private static DirectX12OverlayBackend? _shared;
    private static bool _initAttempted;
    private static string? _lastError;

    private readonly ID3D12Device _device;
    private readonly ID3D12CommandQueue _commandQueue;
    private readonly IDXGIFactory2 _dxgiFactory;
    private readonly IDCompositionDevice _compositionDevice;

    private DirectX12OverlayBackend(
        ID3D12Device device,
        ID3D12CommandQueue commandQueue,
        IDXGIFactory2 dxgiFactory,
        IDCompositionDevice compositionDevice)
    {
        _device = device;
        _commandQueue = commandQueue;
        _dxgiFactory = dxgiFactory;
        _compositionDevice = compositionDevice;
    }

    public ID3D12Device Device => _device;

    public ID3D12CommandQueue CommandQueue => _commandQueue;

    public IDXGIFactory2 DxgiFactory => _dxgiFactory;

    public IDCompositionDevice CompositionDevice => _compositionDevice;

    public static bool IsAvailable => TryGetShared(out _);

    public static string LastError => _lastError ?? string.Empty;

    public static bool TryGetShared(out DirectX12OverlayBackend backend)
    {
        lock (SyncRoot)
        {
            if (_shared != null)
            {
                backend = _shared;
                return true;
            }

            if (_initAttempted)
            {
                backend = null!;
                return false;
            }

            _initAttempted = true;

            try
            {
                ID3D12Device device = D3D12.D3D12CreateDevice<ID3D12Device>(null, FeatureLevel.Level_11_0);
                ID3D12CommandQueue commandQueue = device.CreateCommandQueue(new CommandQueueDescription(CommandListType.Direct));
                IDXGIFactory2 dxgiFactory = DXGI.CreateDXGIFactory2<IDXGIFactory2>(false);

                IDCompositionDevice compositionDevice =
                    DComp.DCompositionCreateDevice3<IDCompositionDevice>(null!);

                _shared = new DirectX12OverlayBackend(device, commandQueue, dxgiFactory, compositionDevice);
                _lastError = null;
                backend = _shared;
                return true;
            }
            catch (Exception ex)
            {
                _lastError = ex.Message;
                backend = null!;
                return false;
            }
        }
    }

    public void Dispose()
    {
        _compositionDevice.Dispose();
        _dxgiFactory.Dispose();
        _commandQueue.Dispose();
        _device.Dispose();
    }
}
