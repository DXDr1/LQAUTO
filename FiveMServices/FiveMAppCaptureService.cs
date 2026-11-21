using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Threading.Tasks;
using WinRT;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
using LQAUTO.Modules.CauCa;

namespace LQAUTO.FiveMServices;

/// <summary>
/// FiveM app/window capture backend using Windows Graphics Capture.
///
/// Auto FiveM tự tạo GraphicsCaptureItem từ HWND FiveM.
/// Chế độ thủ công mới dùng GraphicsCapturePicker.
/// Service giữ session sống và module đọc lại cached frame mới nhất.
/// </summary>
public static class FiveMAppCaptureService
{
    private static readonly object Gate = new();
    private static FiveMWindowInfo? _activeWindow;
    private static WindowsGraphicsCaptureSession? _session;
    private static GraphicsCaptureItem? _pickedItem;
    private static string? _pickedItemName;
    private static nint _autoCaptureHwnd;
    private static string? _lastStartError;
    private static bool _borderlessAccessRequested;
    private static string _borderStatus = "Borderless: Not requested";

    [SupportedOSPlatform("windows10.0.20348")]
    public static async Task<bool> PickCaptureItemAsync(nint ownerHwnd)
    {
        try
        {
            await RequestBorderlessAccessIfNeededAsync();

            var picker = new GraphicsCapturePicker();

            if (ownerHwnd != 0)
                WinRT.Interop.InitializeWithWindow.Initialize(picker, ownerHwnd);

            GraphicsCaptureItem? item = await picker.PickSingleItemAsync().AsTask();
            if (item == null)
            {
                lock (Gate)
                {
                    _lastStartError = "Người dùng đã hủy chọn cửa sổ capture.";
                }
                return false;
            }

            string pickedName = (string.IsNullOrWhiteSpace(item.DisplayName) ? "GraphicsCapturePicker item" : item.DisplayName) + $" {item.Size.Width}x{item.Size.Height}";

            if (FiveMTargetService.Settings.Mode == FiveMTargetMode.AutoFiveM && !LooksLikeFiveM(pickedName))
            {
                lock (Gate)
                {
                    _session?.Dispose();
                    _session = null;
                    _activeWindow = null;
                    _pickedItem = null;
                    _pickedItemName = null;
                    _lastStartError = $"Auto Detect FiveM chỉ nhận cửa sổ FiveM. Bạn vừa chọn: {pickedName}";
                }

                return false;
            }

            lock (Gate)
            {
                _session?.Dispose();
                _session = null;
                _activeWindow = null;
                _pickedItem = item;
                _pickedItemName = pickedName;
                _autoCaptureHwnd = 0;
                _lastStartError = null;
            }

            return true;
        }
        catch (Exception ex)
        {
            lock (Gate)
            {
                _lastStartError = ex.Message;
            }
            return false;
        }
    }

    public static void ClearPickedItem()
    {
        lock (Gate)
        {
            _session?.Dispose();
            _session = null;
            _activeWindow = null;
            _pickedItem = null;
            _pickedItemName = null;
            _autoCaptureHwnd = 0;
            _lastStartError = null;
        }
    }

    [SupportedOSPlatform("windows10.0.20348")]
    public static Bitmap CaptureRegion(ScreenRegion region)
    {
        FiveMWindowInfo? window = FiveMTargetService.ResolveWindow();
        if (window == null || !window.IsValid)
            return CreateEmpty(region);

        EnsureSession(window);

        using Bitmap? frame = _session?.GetLatestBitmap();
        if (frame == null || frame.Width <= 1 || frame.Height <= 1)
            return CreateEmpty(region);

        ScreenRegion clientRegion = ToClientRegion(region, window, frame.Width, frame.Height);
        Rectangle crop = ClampCrop(clientRegion, frame.Width, frame.Height);
        if (crop.Width <= 0 || crop.Height <= 0)
            return CreateEmpty(region);

        return frame.Clone(crop, PixelFormat.Format32bppArgb);
    }

    [SupportedOSPlatform("windows10.0.20348")]
    public static Bitmap CaptureWindowClient(FiveMWindowInfo window)
    {
        EnsureSession(window);
        Bitmap? frame = _session?.GetLatestBitmap();
        return frame ?? CreateEmpty(new ScreenRegion { Width = window.ClientWidth, Height = window.ClientHeight });
    }

    public static string GetDebugStatus()
    {
        lock (Gate)
        {
            string source = string.IsNullOrWhiteSpace(_pickedItemName) ? "Picker: NO" : $"Picker: YES ({_pickedItemName})";
            string border = _borderStatus;

            if (_session == null)
            {
                return string.IsNullOrWhiteSpace(_lastStartError)
                    ? $"{source} | {border} | Session: NO | Frame Count: 0 | FPS: 0 | Last Error: None"
                    : $"{source} | {border} | Session: NO | Frame Count: 0 | FPS: 0 | Last Error: {_lastStartError}";
            }

            return source + " | " + border + " | " + _session.GetDebugStatus();
        }
    }


    public static string? PickedItemName
    {
        get
        {
            lock (Gate)
                return _pickedItemName;
        }
    }

    public static bool HasPickedItem
    {
        get
        {
            lock (Gate)
                return _pickedItem != null;
        }
    }

    public static bool PickedItemLooksLikeFiveM
    {
        get
        {
            lock (Gate)
                return LooksLikeFiveM(_pickedItemName);
        }
    }

    [SupportedOSPlatform("windows10.0.20348")]
    public static double GetCaptureFpsBestEffort()
    {
        try
        {
            FiveMWindowInfo? window = FiveMTargetService.ResolveWindow();
            if (window != null && window.IsValid)
                EnsureSession(window);

            lock (Gate)
            {
                return _session?.GetInstantFps() ?? double.NaN;
            }
        }
        catch
        {
            return double.NaN;
        }
    }

    private static bool LooksLikeFiveM(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return false;

        return name.Contains("FiveM", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("GTAProcess", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("Cfx.re", StringComparison.OrdinalIgnoreCase);
    }

    [SupportedOSPlatform("windows10.0.20348")]
    private static async Task RequestBorderlessAccessIfNeededAsync()
    {
        lock (Gate)
        {
            if (_borderlessAccessRequested)
                return;

            _borderlessAccessRequested = true;
            _borderStatus = "Borderless: Requesting permission";
        }

        try
        {
            var status = await GraphicsCaptureAccess
                .RequestAccessAsync(GraphicsCaptureAccessKind.Borderless)
                .AsTask();

            lock (Gate)
            {
                _borderStatus = $"Borderless: {status}";
            }
        }
        catch (Exception ex)
        {
            lock (Gate)
            {
                _borderStatus = $"Borderless: Request failed ({ex.GetType().Name}: {ex.Message})";
            }
        }
    }

    public static void Stop()
    {
        lock (Gate)
        {
            _session?.Dispose();
            _session = null;
            _activeWindow = null;
            _lastStartError = null;
        }
    }

    [SupportedOSPlatform("windows10.0.20348")]
    private static void EnsureSession(FiveMWindowInfo window)
    {
        lock (Gate)
        {
            if (_session != null)
            {
                bool sameWindow = _activeWindow != null &&
                                  _activeWindow.Handle == window.Handle &&
                                  _activeWindow.ProcessId == window.ProcessId;

                bool activeWindowStillAlive = _activeWindow != null &&
                                             FiveMWindowTracker.Refresh(_activeWindow.Handle) != null;

                if (sameWindow && activeWindowStillAlive && !_session.IsClosed)
                    return;

                // FiveM đã tắt/mở lại sẽ tạo HWND/process capture mới.
                // Bản cũ giữ session WGC cũ nên frame vẫn trỏ vào cửa sổ đã chết, làm module không nhận diện lại.
                _session.Dispose();
                _session = null;
                _activeWindow = null;

                if (FiveMTargetService.Settings.Mode == FiveMTargetMode.AutoFiveM)
                {
                    _pickedItem = null;
                    _pickedItemName = null;
                    _autoCaptureHwnd = 0;
                }
            }

            _activeWindow = window;
            _lastStartError = null;

            try
            {
                GraphicsCaptureItem? itemToStart = ResolveCaptureItemForMode(window);
                if (itemToStart == null)
                    return;

                _session = WindowsGraphicsCaptureSession.Start(itemToStart);
            }
            catch (Exception ex)
            {
                _session?.Dispose();
                _session = null;
                _activeWindow = null;
                _lastStartError = ex.Message;
            }
        }
    }

    [SupportedOSPlatform("windows10.0.20348")]
    private static GraphicsCaptureItem? ResolveCaptureItemForMode(FiveMWindowInfo window)
    {
        if (FiveMTargetService.Settings.Mode == FiveMTargetMode.AutoFiveM)
        {
            if (!LooksLikeFiveM(window.ProcessName))
            {
                _lastStartError = $"Auto Detect FiveM chỉ nhận process FiveM. Đang thấy: {window.ProcessName}";
                return null;
            }

            // Auto Detect FiveM tự tạo GraphicsCaptureItem từ HWND FiveM.
            // Không dùng picker, không dùng active window, không reuse Chrome/Discord cũ.
            if (_pickedItem != null && _autoCaptureHwnd == window.Handle)
                return _pickedItem;

            _session?.Dispose();
            _session = null;
            _pickedItem = null;
            _pickedItemName = null;
            _autoCaptureHwnd = 0;

            try
            {
                _pickedItem = CreateCaptureItemForWindow(window.Handle);
                _pickedItemName = $"Auto FiveM: {window.ProcessName} {window.ClientWidth}x{window.ClientHeight}";
                _autoCaptureHwnd = window.Handle;
                _lastStartError = null;
                return _pickedItem;
            }
            catch (Exception ex)
            {
                _pickedItem = null;
                _pickedItemName = null;
                _autoCaptureHwnd = 0;
                _lastStartError = "Auto FiveM CreateForWindow lỗi: " + ex.Message;
                return null;
            }
        }

        if (_pickedItem == null)
        {
            _lastStartError = "Chưa chọn cửa sổ bằng Picker.";
            return null;
        }

        _autoCaptureHwnd = 0;
        return _pickedItem;
    }

    [SupportedOSPlatform("windows10.0.20348")]
    private static GraphicsCaptureItem CreateCaptureItemForWindow(nint hwnd)
    {
        if (hwnd == 0)
            throw new InvalidOperationException("HWND FiveM không hợp lệ.");

        string stage = "Get GraphicsCaptureItem activation factory";
        nint itemPtr = 0;

        try
        {
            IGraphicsCaptureItemInterop factory = GetGraphicsCaptureItemInteropFactory();

            stage = "IGraphicsCaptureItemInterop.CreateForWindow";
            Guid iid = new("79C3F95B-31F7-4EC2-A464-632EF5D30760");
            itemPtr = factory.CreateForWindow(hwnd, ref iid);
            if (itemPtr == 0)
                throw new InvalidOperationException("CreateForWindow trả về NULL.");

            stage = "MarshalInterface<GraphicsCaptureItem>.FromAbi";
            try
            {
                return MarshalInterface<GraphicsCaptureItem>.FromAbi(itemPtr);
            }
            catch
            {
                stage = "MarshalInspectable<GraphicsCaptureItem>.FromAbi fallback";
                return MarshalInspectable<GraphicsCaptureItem>.FromAbi(itemPtr);
            }
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"{stage}: {ex.GetType().Name}: {ex.Message}", ex);
        }
        finally
        {
            if (itemPtr != 0)
                Marshal.Release(itemPtr);
        }
    }

    private static IGraphicsCaptureItemInterop GetGraphicsCaptureItemInteropFactory()
    {
        nint className = 0;
        nint factoryPtr = 0;

        try
        {
            int hr = WindowsCreateString("Windows.Graphics.Capture.GraphicsCaptureItem", 44, out className);
            if (hr < 0 || className == 0)
                Marshal.ThrowExceptionForHR(hr);

            Guid iid = new("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356");
            hr = RoGetActivationFactory(className, ref iid, out factoryPtr);
            if (hr < 0 || factoryPtr == 0)
                Marshal.ThrowExceptionForHR(hr);

            object factoryObject = Marshal.GetObjectForIUnknown(factoryPtr);
            if (factoryObject is not IGraphicsCaptureItemInterop factory)
                throw new InvalidCastException($"Activation factory type is {factoryObject.GetType().FullName}");

            return factory;
        }
        finally
        {
            if (factoryPtr != 0)
                Marshal.Release(factoryPtr);

            if (className != 0)
                _ = WindowsDeleteString(className);
        }
    }

    [DllImport("combase.dll", ExactSpelling = true)]
    private static extern int RoGetActivationFactory(nint activatableClassId, ref Guid iid, out nint factory);

    [DllImport("combase.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern int WindowsCreateString(string sourceString, int length, out nint hstring);

    [DllImport("combase.dll", ExactSpelling = true)]
    private static extern int WindowsDeleteString(nint hstring);

    private static ScreenRegion ToClientRegion(ScreenRegion region, FiveMWindowInfo window, int frameWidth, int frameHeight)
    {
        if (region.IsRelativeToFiveM)
        {
            return new ScreenRegion
            {
                X = (int)Math.Round(region.RelativeX * frameWidth),
                Y = (int)Math.Round(region.RelativeY * frameHeight),
                Width = Math.Max(1, (int)Math.Round(region.RelativeWidth * frameWidth)),
                Height = Math.Max(1, (int)Math.Round(region.RelativeHeight * frameHeight))
            };
        }

        double scaleX = window.ClientWidth > 0 ? frameWidth / (double)window.ClientWidth : 1.0;
        double scaleY = window.ClientHeight > 0 ? frameHeight / (double)window.ClientHeight : 1.0;

        return new ScreenRegion
        {
            X = (int)Math.Round((region.X - window.ClientX) * scaleX),
            Y = (int)Math.Round((region.Y - window.ClientY) * scaleY),
            Width = Math.Max(1, (int)Math.Round(region.Width * scaleX)),
            Height = Math.Max(1, (int)Math.Round(region.Height * scaleY))
        };
    }

    private static Rectangle ClampCrop(ScreenRegion region, int width, int height)
    {
        int x = Math.Clamp(region.X, 0, Math.Max(0, width - 1));
        int y = Math.Clamp(region.Y, 0, Math.Max(0, height - 1));
        int w = Math.Min(region.Width, Math.Max(1, width - x));
        int h = Math.Min(region.Height, Math.Max(1, height - y));
        return new Rectangle(x, y, w, h);
    }

    private static Bitmap CreateEmpty(ScreenRegion region)
    {
        return new Bitmap(Math.Max(1, region.Width), Math.Max(1, region.Height), PixelFormat.Format32bppArgb);
    }
}

[ComImport]
[Guid("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IGraphicsCaptureItemInterop
{
    nint CreateForWindow(nint window, ref Guid iid);
}

[SupportedOSPlatform("windows10.0.20348")]
internal sealed class WindowsGraphicsCaptureSession : IDisposable
{
    private readonly GraphicsCaptureItem _item;
    private readonly Direct3D11CaptureFramePool _framePool;
    private readonly GraphicsCaptureSession _session;
    private readonly IDirect3DDevice _device;
    private readonly object _frameGate = new();
    private readonly DateTime _startedAt = DateTime.Now;
    private Bitmap? _latestBitmap;
    private bool _disposed;
    private bool _isClosed;
    private long _frameCount;
    private DateTime? _lastFrameTime;
    private DateTime _lastBitmapUpdateTime = DateTime.MinValue;
    private readonly Queue<DateTime> _frameTimes = new();
    private string? _lastError;
    private int _lastWidth;
    private int _lastHeight;
    private double _lastAverageBrightness;

    private WindowsGraphicsCaptureSession(GraphicsCaptureItem item)
    {
        string stage = "Stage 1/6: Create IDirect3DDevice";

        try
        {
            _device = Direct3D11Helper.CreateDevice();

            stage = "Stage 2/6: Store GraphicsCaptureItem";
            _item = item;

            stage = $"Stage 3/6: Create FramePool itemSize={_item.Size.Width}x{_item.Size.Height}";
            _framePool = Direct3D11CaptureFramePool.CreateFreeThreaded(
                _device,
                DirectXPixelFormat.B8G8R8A8UIntNormalized,
                2,
                _item.Size);

            stage = "Stage 4/6: Create CaptureSession";
            _session = _framePool.CreateCaptureSession(_item);

            stage = "Stage 4.1/6: Disable yellow capture border";
            try
            {
                _session.IsBorderRequired = false;
            }
            catch
            {
                // Nếu Windows build hoặc quyền Borderless không hỗ trợ, Windows vẫn sẽ hiện viền vàng.
            }

            stage = "Stage 5/6: Subscribe FrameArrived";
            _framePool.FrameArrived += OnFrameArrived;

            try
            {
                _session.IsCursorCaptureEnabled = false;
            }
            catch
            {
                // Older Windows builds may not support this property. Capture still works.
            }

            _item.Closed += OnItemClosed;

            stage = "Stage 6/6: StartCapture";
            _session.StartCapture();
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"WGC Start failed at {stage}: {ex.GetType().Name}: {ex.Message}", ex);
        }
    }

    public static WindowsGraphicsCaptureSession Start(GraphicsCaptureItem item) => new(item);

    public Bitmap? GetLatestBitmap()
    {
        lock (_frameGate)
        {
            return _latestBitmap == null ? null : (Bitmap)_latestBitmap.Clone();
        }
    }

    public bool IsClosed
    {
        get
        {
            lock (_frameGate)
                return _isClosed;
        }
    }

    public double GetInstantFps()
    {
        lock (_frameGate)
        {
            PruneFrameTimes(DateTime.Now);
            if (_frameTimes.Count < 2)
                return double.NaN;

            DateTime first = _frameTimes.Peek();
            DateTime last = _lastFrameTime ?? DateTime.Now;
            double seconds = Math.Max(0.001, (last - first).TotalSeconds);
            return Math.Max(0, (_frameTimes.Count - 1) / seconds);
        }
    }

    public string GetDebugStatus()
    {
        lock (_frameGate)
        {
            double fps = GetInstantFps();
            string lastFrame = _lastFrameTime.HasValue ? _lastFrameTime.Value.ToString("HH:mm:ss.fff") : "None";
            string error = string.IsNullOrWhiteSpace(_lastError) ? "None" : _lastError!;

            return $"Session: YES | Frame Count: {_frameCount} | FPS: {fps:0.0} | Last Frame: {lastFrame} | Size: {_lastWidth}x{_lastHeight} | Brightness: {_lastAverageBrightness:0.0} | Last Error: {error}";
        }
    }

    private void PruneFrameTimes(DateTime now)
    {
        while (_frameTimes.Count > 0 && (now - _frameTimes.Peek()).TotalSeconds > 1.0)
            _frameTimes.Dequeue();
    }

    private void OnItemClosed(GraphicsCaptureItem sender, object args)
    {
        lock (_frameGate)
        {
            _isClosed = true;
            _lastError = "Capture item closed.";
        }
    }

    private void OnFrameArrived(Direct3D11CaptureFramePool sender, object args)
    {
        if (_disposed)
            return;

        Direct3D11CaptureFrame? frame;

        // Quan trọng: FPS phải đếm frame WGC nhận được, không đếm số lần convert bitmap.
        // Convert SurfaceToBitmap rất nặng, trước đó nó kéo FPS overlay xuống 40-50 hoặc 1 FPS
        // dù FiveM đang render cao hơn. Vì vậy ta drain frame thật nhanh, ghi timestamp trước,
        // rồi chỉ update bitmap tối đa ~30 lần/giây cho các module cần ảnh.
        while (!_disposed && (frame = sender.TryGetNextFrame()) != null)
        {
            using (frame)
            {
                DateTime frameTime = DateTime.Now;
                bool shouldUpdateBitmap;

                lock (_frameGate)
                {
                    _frameCount++;
                    _lastFrameTime = frameTime;
                    _frameTimes.Enqueue(frameTime);
                    PruneFrameTimes(frameTime);

                    shouldUpdateBitmap = (frameTime - _lastBitmapUpdateTime).TotalMilliseconds >= 33 || _latestBitmap == null;
                    if (shouldUpdateBitmap)
                        _lastBitmapUpdateTime = frameTime;
                }

                if (!shouldUpdateBitmap)
                    continue;

                Bitmap? bitmap = null;
                try
                {
                    bitmap = Direct3D11Helper.SurfaceToBitmap(frame.Surface);
                    double brightness = Direct3D11Helper.EstimateAverageBrightness(bitmap);

                    lock (_frameGate)
                    {
                        _latestBitmap?.Dispose();
                        _latestBitmap = bitmap;
                        bitmap = null;
                        _lastWidth = _latestBitmap.Width;
                        _lastHeight = _latestBitmap.Height;
                        _lastAverageBrightness = brightness;
                        _lastError = null;
                    }
                }
                catch (Exception ex)
                {
                    lock (_frameGate)
                    {
                        _lastError = ex.Message;
                    }
                }
                finally
                {
                    bitmap?.Dispose();
                }
            }
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _framePool.FrameArrived -= OnFrameArrived;
        _item.Closed -= OnItemClosed;
        _session.Dispose();
        _framePool.Dispose();
        _device.Dispose();

        lock (_frameGate)
        {
            _latestBitmap?.Dispose();
            _latestBitmap = null;
        }
    }
}

internal static class Direct3D11Helper
{
    public static IDirect3DDevice CreateDevice()
    {
        string stage = "D3D11CreateDevice";
        nint d3dDevice = 0;

        try
        {
            int hr = D3D11CreateDevice(
                0,
                1, // D3D_DRIVER_TYPE_HARDWARE
                0,
                0x20, // D3D11_CREATE_DEVICE_BGRA_SUPPORT
                0,
                0,
                7,
                out d3dDevice,
                out _,
                out _);

            if (hr < 0 || d3dDevice == 0)
                Marshal.ThrowExceptionForHR(hr);

            stage = "QueryInterface IDXGIDevice";
            nint dxgiDevice = 0;
            Guid dxgiDeviceGuid = new("54ec77fa-1377-44e6-8c32-88fd5f44c84c");
            hr = Marshal.QueryInterface(d3dDevice, dxgiDeviceGuid, out dxgiDevice);
            if (hr < 0 || dxgiDevice == 0)
                Marshal.ThrowExceptionForHR(hr);

            try
            {
                stage = "CreateDirect3D11DeviceFromDXGIDevice";
                hr = CreateDirect3D11DeviceFromDXGIDevice(dxgiDevice, out nint inspectable);
                if (hr < 0 || inspectable == 0)
                    Marshal.ThrowExceptionForHR(hr);

                try
                {
                    stage = "MarshalInspectable<IDirect3DDevice>.FromAbi";
                    return MarshalInspectable<IDirect3DDevice>.FromAbi(inspectable);
                }
                catch (Exception first)
                {
                    // Một số máy/.NET projection bị lỗi marshal ABI. Thử đường COM object cũ để lấy thêm cơ hội tương thích.
                    try
                    {
                        stage = "Marshal.GetObjectForIUnknown as IDirect3DDevice fallback";
                        object obj = Marshal.GetObjectForIUnknown(inspectable);
                        if (obj is IDirect3DDevice device)
                            return device;

                        throw new InvalidCastException($"Fallback object type: {obj.GetType().FullName}");
                    }
                    catch (Exception second)
                    {
                        throw new InvalidOperationException($"CreateDevice failed at {stage}. First: {first.GetType().Name}: {first.Message}. Second: {second.GetType().Name}: {second.Message}", second);
                    }
                }
                finally
                {
                    Marshal.Release(inspectable);
                }
            }
            finally
            {
                Marshal.Release(dxgiDevice);
            }
        }
        catch (Exception ex) when (ex is not InvalidOperationException)
        {
            throw new InvalidOperationException($"CreateDevice failed at {stage}: {ex.GetType().Name}: {ex.Message}", ex);
        }
        finally
        {
            if (d3dDevice != 0)
                Marshal.Release(d3dDevice);
        }
    }

    public static Bitmap SurfaceToBitmap(IDirect3DSurface surface)
    {
        using SoftwareBitmap source = SoftwareBitmap.CreateCopyFromSurfaceAsync(surface).AsTask().GetAwaiter().GetResult();
        using SoftwareBitmap bitmap = SoftwareBitmap.Convert(source, BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);
        return SoftwareBitmapToBitmap(bitmap);
    }

    public static double EstimateAverageBrightness(Bitmap bitmap)
    {
        if (bitmap.Width <= 0 || bitmap.Height <= 0)
            return 0;

        int stepX = Math.Max(1, bitmap.Width / 32);
        int stepY = Math.Max(1, bitmap.Height / 18);
        long total = 0;
        int count = 0;

        for (int y = 0; y < bitmap.Height; y += stepY)
        {
            for (int x = 0; x < bitmap.Width; x += stepX)
            {
                Color c = bitmap.GetPixel(x, y);
                total += c.R + c.G + c.B;
                count += 3;
            }
        }

        return count == 0 ? 0 : total / (double)count;
    }

    private static Bitmap SoftwareBitmapToBitmap(SoftwareBitmap source)
    {
        int width = source.PixelWidth;
        int height = source.PixelHeight;

        if (width <= 0 || height <= 0)
            throw new InvalidOperationException($"SoftwareBitmap size is invalid: {width}x{height}");

        if (source.BitmapPixelFormat != BitmapPixelFormat.Bgra8)
            throw new InvalidOperationException($"SoftwareBitmap format must be Bgra8, actual={source.BitmapPixelFormat}");

        const int bytesPerPixel = 4;
        int rowBytes = checked(width * bytesPerPixel);
        int totalBytes = checked(rowBytes * height);

        byte[] pixels = new byte[totalBytes];

        // Không dùng IMemoryBufferByteAccess nữa vì trên .NET 10/CsWinRT nó dễ nổ
        // InvalidCastException với System.__ComObject. CopyToBuffer là WinRT API chuẩn,
        // chậm hơn lock pointer một chút nhưng ổn định để xác nhận WGC frame + preview.
        var winrtBuffer = new Windows.Storage.Streams.Buffer((uint)totalBytes);
        source.CopyToBuffer(winrtBuffer);
        DataReader.FromBuffer(winrtBuffer).ReadBytes(pixels);

        Bitmap result = new(width, height, PixelFormat.Format32bppArgb);
        BitmapData data = result.LockBits(
            new Rectangle(0, 0, width, height),
            ImageLockMode.WriteOnly,
            PixelFormat.Format32bppArgb);

        try
        {
            if (data.Stride == rowBytes)
            {
                Marshal.Copy(pixels, 0, data.Scan0, totalBytes);
            }
            else
            {
                for (int y = 0; y < height; y++)
                {
                    Marshal.Copy(pixels, y * rowBytes, data.Scan0 + (y * data.Stride), rowBytes);
                }
            }
        }
        finally
        {
            result.UnlockBits(data);
        }

        return result;
    }

    [DllImport("d3d11.dll", ExactSpelling = true)]
    private static extern int D3D11CreateDevice(
        nint pAdapter,
        int driverType,
        nint software,
        uint flags,
        nint pFeatureLevels,
        uint featureLevels,
        uint sdkVersion,
        out nint ppDevice,
        out int pFeatureLevel,
        out nint ppImmediateContext);

    [DllImport("d3d11.dll", ExactSpelling = true)]
    private static extern int CreateDirect3D11DeviceFromDXGIDevice(nint dxgiDevice, out nint graphicsDevice);
}
