using System.Diagnostics;
using System.Runtime.InteropServices;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;
using WinRT;
using Cv = OpenCvSharp;
using Drw = System.Drawing;

namespace ReBuns;

/// <summary>
/// Captures ONE window's own content with Windows.Graphics.Capture (Windows 10 1903+), e.g. the browser running
/// play.xbox.com. Unlike a screen grab it never contains other windows drawn on top, so our overlay can stay visible
/// to Discord / OBS without the detector seeing its own labels. Works while the window is covered; not while
/// minimized. Thread-safe: frames arrive on a worker thread; scan and follow threads read areas of the latest frame.
/// Frame pixel (0,0) is the window's visible top-left (DWM extended frame bounds).
/// </summary>
public sealed class WindowCapture : IDisposable
{
    [ComImport, Guid("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IGraphicsCaptureItemInterop
    {
        IntPtr CreateForWindow([In] IntPtr window, [In] ref Guid iid);
        IntPtr CreateForMonitor([In] IntPtr monitor, [In] ref Guid iid);
    }

    [ComImport, Guid("A9B3D012-3DF2-4EE3-B8D1-8695F457D3C1"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDirect3DDxgiInterfaceAccess
    {
        IntPtr GetInterface([In] ref Guid iid);
    }

    [DllImport("d3d11.dll", ExactSpelling = true)]
    static extern int CreateDirect3D11DeviceFromDXGIDevice(IntPtr dxgiDevice, out IntPtr graphicsDevice);

    static readonly Guid GraphicsCaptureItemIid = new("79C3F95B-31F7-4EC2-A464-632EF5D30760");
    static readonly Guid Texture2DIid = typeof(ID3D11Texture2D).GUID;

    readonly object _lock = new();          // guards the device context, _last and frame bookkeeping
    readonly ID3D11Device _device;
    readonly ID3D11DeviceContext _ctx;
    readonly IDirect3DDevice _winrtDevice;
    readonly GraphicsCaptureItem _item;
    Direct3D11CaptureFramePool _pool;
    GraphicsCaptureSession _session;
    Windows.Graphics.SizeInt32 _poolSize;
    ID3D11Texture2D _last, _staging;
    int _stW, _stH;
    long _frameId, _stamp;
    bool _closed;

    public IntPtr Hwnd { get; }
    /// <summary>Size of the latest frame (the window's visible size), 0 before the first frame.</summary>
    public int Width { get; private set; }
    public int Height { get; private set; }
    /// <summary>Increments with every new frame.</summary>
    public long FrameId { get { lock (_lock) return _frameId; } }
    public bool Closed => _closed;

    public static bool IsSupported
    {
        get
        {
            try { return OperatingSystem.IsWindowsVersionAtLeast(10, 0, 18362) && GraphicsCaptureSession.IsSupported(); }
            catch { return false; }
        }
    }

    WindowCapture(IntPtr hwnd, ID3D11Device device, IDirect3DDevice winrtDevice, GraphicsCaptureItem item)
    {
        Hwnd = hwnd; _device = device; _ctx = device.ImmediateContext; _winrtDevice = winrtDevice; _item = item;
        _item.Closed += (_, _) => _closed = true;
    }

    /// <summary>Starts capturing <paramref name="hwnd"/>; null if unsupported or the window can't be captured.</summary>
    public static WindowCapture TryCreate(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || !IsSupported) return null;
        ID3D11Device dev = null;
        try
        {
            if (D3D11.D3D11CreateDevice(null, DriverType.Hardware, DeviceCreationFlags.BgraSupport,
                    new[] { FeatureLevel.Level_11_0, FeatureLevel.Level_10_1, FeatureLevel.Level_10_0 }, out dev).Failure || dev == null)
                return null;
            using var dxgi = dev.QueryInterface<IDXGIDevice>();
            if (CreateDirect3D11DeviceFromDXGIDevice(dxgi.NativePointer, out IntPtr pDev) < 0) { dev.Dispose(); return null; }
            var winrtDevice = MarshalInterface<IDirect3DDevice>.FromAbi(pDev);
            Marshal.Release(pDev);

            var factory = ActivationFactory.Get("Windows.Graphics.Capture.GraphicsCaptureItem");
            var interop = factory.AsInterface<IGraphicsCaptureItemInterop>();
            var iid = GraphicsCaptureItemIid;
            IntPtr pItem = interop.CreateForWindow(hwnd, ref iid);
            var item = GraphicsCaptureItem.FromAbi(pItem);
            Marshal.Release(pItem);

            var wc = new WindowCapture(hwnd, dev, winrtDevice, item);
            wc.Start();
            return wc;
        }
        catch (Exception ex)
        {
            PromptLog.Write("Window capture setup failed", ex);
            dev?.Dispose();
            return null;
        }
    }

    /// <summary>True when this capture runs without Windows' yellow border.</summary>
    public bool Borderless { get; private set; }
    static bool _loggedDenied;

    /// <summary>
    /// Windows 11 draws a yellow border around a captured window unless the app is granted borderless capture.
    /// Desktop apps get it only when the user allows it in Settings → Privacy &amp; security → Screenshot borders
    /// (otherwise: DeniedByUser, and IsBorderRequired = false is silently ignored). Cheap; asked on every start.
    /// </summary>
    public static bool BorderlessAllowed()
    {
        try
        {
            if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 20348)) return false;
            var st = GraphicsCaptureAccess.RequestAccessAsync(GraphicsCaptureAccessKind.Borderless).AsTask().GetAwaiter().GetResult();
            if (st == Windows.Security.Authorization.AppCapabilityAccess.AppCapabilityAccessStatus.Allowed) { _loggedDenied = false; return true; }
            if (!_loggedDenied) { _loggedDenied = true; PromptLog.Write($"Borderless capture: {st} (Settings > Privacy & security > Screenshot borders)"); }
        }
        catch (Exception ex) { PromptLog.Write("Borderless capture request failed", ex); }
        return false;
    }

    /// <summary>Opens the Windows Settings page that lets desktop apps turn off the capture border.</summary>
    public static void OpenBorderSettings()
    {
        try { Process.Start(new ProcessStartInfo("ms-settings:privacy-graphicsCaptureWithoutBorder") { UseShellExecute = true }); }
        catch { try { Process.Start(new ProcessStartInfo("ms-settings:privacy") { UseShellExecute = true }); } catch { } }
    }

    void Start()
    {
        Borderless = BorderlessAllowed();
        _poolSize = _item.Size;
        _pool = Direct3D11CaptureFramePool.CreateFreeThreaded(_winrtDevice, DirectXPixelFormat.B8G8R8A8UIntNormalized, 2, _poolSize);
        _pool.FrameArrived += OnFrameArrived;
        _session = _pool.CreateCaptureSession(_item);
        try { _session.IsCursorCaptureEnabled = false; } catch { }   // Windows 10 2004+
        // Windows 11 24H2+: default throttles window capture to ~47 frames/s; 1 ms = every frame the window presents (60/s stream)
        try { if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 26100)) _session.MinUpdateInterval = TimeSpan.FromMilliseconds(1); } catch (Exception ex) { PromptLog.Write("MinUpdateInterval failed", ex); }
        if (Borderless)
        {
            try { _session.IsBorderRequired = false; }                // Windows 11: no yellow border around the window
            catch (Exception ex) { Borderless = false; PromptLog.Write("Turning off the capture border failed", ex); }
        }
        _session.StartCapture();
    }

    /// <summary>Label-motion trace: every frame's arrival time (Stopwatch ticks) while on.</summary>
    public static volatile bool TraceArrivals;
    public static readonly System.Collections.Concurrent.ConcurrentQueue<long> Arrivals = new();

    void OnFrameArrived(Direct3D11CaptureFramePool pool, object _)
    {
        try
        {
            using var frame = pool.TryGetNextFrame();
            if (frame == null) return;
            var size = frame.ContentSize;
            // Arrival time. (SystemRelativeTime reads ~11 ms in the FUTURE on Chrome windows, which disabled the label
            // motion's prediction and made labels trail the icon.)
            long stamp = Stopwatch.GetTimestamp();
            if (TraceArrivals) Arrivals.Enqueue(stamp);
            lock (_lock)
            {
                if (_closed || _pool == null) return;
                var access = frame.Surface.As<IDirect3DDxgiInterfaceAccess>();
                var iid = Texture2DIid;
                IntPtr pTex = access.GetInterface(ref iid);
                using (var tex = new ID3D11Texture2D(pTex))
                {
                    var d = tex.Description;
                    int w = Math.Min(size.Width, (int)d.Width), h = Math.Min(size.Height, (int)d.Height);
                    if (w > 0 && h > 0)
                    {
                        if (_last == null || _last.Description.Width != (uint)w || _last.Description.Height != (uint)h)
                        {
                            _last?.Dispose();
                            _last = _device.CreateTexture2D(new Texture2DDescription
                            {
                                Width = (uint)w, Height = (uint)h, MipLevels = 1, ArraySize = 1, Format = d.Format,
                                SampleDescription = new SampleDescription(1, 0), Usage = ResourceUsage.Default,
                                BindFlags = BindFlags.None, CPUAccessFlags = CpuAccessFlags.None
                            });
                        }
                        _ctx.CopySubresourceRegion(_last, 0, 0, 0, 0, tex, 0, new Vortice.Mathematics.Box(0, 0, 0, w, h, 1));
                        Width = w; Height = h;
                        _stamp = stamp;
                        _frameId++;
                        Monitor.PulseAll(_lock);
                    }
                }
            }
            // window resized: the pool must match, or frames get cropped / padded
            if (size.Width != _poolSize.Width || size.Height != _poolSize.Height)
            {
                _poolSize = size;
                pool.Recreate(_winrtDevice, DirectXPixelFormat.B8G8R8A8UIntNormalized, 2, size);
            }
        }
        catch (Exception ex) { PromptLog.Write("Window capture frame failed", ex); }
    }

    /// <summary>
    /// Copies <paramref name="area"/> (window-relative pixels) of the latest frame into <paramref name="grayOut"/>.
    /// newerThan &gt;= 0: first waits up to <paramref name="waitMs"/> for a frame newer than that FrameId and returns false
    /// if none arrives. The area is clipped to the frame. <paramref name="frameId"/>/<paramref name="stamp"/>: the frame used.
    /// </summary>
    public bool Grab(Drw.Rectangle area, Cv.Mat grayOut, long newerThan, int waitMs, out long frameId, out long stamp)
        => GrabCore(area, grayOut, newerThan, waitMs, out frameId, out stamp, color: false);

    /// <summary>Like Grab, but copies <paramref name="area"/> of the latest frame as BGRA (small HUD reads).</summary>
    public bool GrabBgra(Drw.Rectangle area, Cv.Mat bgraOut) => GrabCore(area, bgraOut, -1, 0, out _, out _, color: true);

    bool GrabCore(Drw.Rectangle area, Cv.Mat grayOut, long newerThan, int waitMs, out long frameId, out long stamp, bool color)
    {
        lock (_lock)
        {
            frameId = _frameId; stamp = _stamp;
            if (newerThan >= 0 && _frameId <= newerThan)
            {
                Monitor.Wait(_lock, Math.Max(0, waitMs));
                if (_frameId <= newerThan) return false;
                frameId = _frameId; stamp = _stamp;
            }
            if (_last == null || _closed) return false;
            area = Drw.Rectangle.Intersect(area, new Drw.Rectangle(0, 0, Width, Height));
            if (area.Width <= 0 || area.Height <= 0) return false;
            if (_staging == null || _stW < area.Width || _stH < area.Height)
            {
                _staging?.Dispose();
                _stW = Math.Max(area.Width, _stW); _stH = Math.Max(area.Height, _stH);
                _staging = _device.CreateTexture2D(new Texture2DDescription
                {
                    Width = (uint)_stW, Height = (uint)_stH, MipLevels = 1, ArraySize = 1, Format = _last.Description.Format,
                    SampleDescription = new SampleDescription(1, 0), Usage = ResourceUsage.Staging,
                    BindFlags = BindFlags.None, CPUAccessFlags = CpuAccessFlags.Read
                });
            }
            _ctx.CopySubresourceRegion(_staging, 0, 0, 0, 0, _last, 0, new Vortice.Mathematics.Box(area.X, area.Y, 0, area.Right, area.Bottom, 1));
            var map = _ctx.Map(_staging, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None);
            try
            {
                using var src = Cv.Mat.FromPixelData(area.Height, area.Width, Cv.MatType.CV_8UC4, map.DataPointer, (long)map.RowPitch);
                if (color) src.CopyTo(grayOut);
                else Cv.Cv2.CvtColor(src, grayOut, Cv.ColorConversionCodes.BGRA2GRAY);
            }
            finally { _ctx.Unmap(_staging, 0); }
            return true;
        }
    }

    /// <summary>The latest frame as a BGRA bitmap (teach flow). Null before the first frame. Caller disposes.</summary>
    public Drw.Bitmap SnapshotBitmap()
    {
        using var gray = new Cv.Mat();
        lock (_lock)
        {
            if (_last == null) return null;
            int w = Width, h = Height;
            using var st = _device.CreateTexture2D(new Texture2DDescription
            {
                Width = (uint)w, Height = (uint)h, MipLevels = 1, ArraySize = 1, Format = _last.Description.Format,
                SampleDescription = new SampleDescription(1, 0), Usage = ResourceUsage.Staging,
                BindFlags = BindFlags.None, CPUAccessFlags = CpuAccessFlags.Read
            });
            _ctx.CopyResource(st, _last);
            var map = _ctx.Map(st, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None);
            try
            {
                var bmp = new Drw.Bitmap(w, h, Drw.Imaging.PixelFormat.Format32bppRgb);
                var bd = bmp.LockBits(new Drw.Rectangle(0, 0, w, h), Drw.Imaging.ImageLockMode.WriteOnly, Drw.Imaging.PixelFormat.Format32bppRgb);
                try
                {
                    for (int y = 0; y < h; y++)
                        unsafe { Buffer.MemoryCopy((byte*)map.DataPointer + (long)y * map.RowPitch, (byte*)bd.Scan0 + (long)y * bd.Stride, bd.Stride, w * 4); }
                }
                finally { bmp.UnlockBits(bd); }
                return bmp;
            }
            finally { _ctx.Unmap(st, 0); }
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            _closed = true;
            Monitor.PulseAll(_lock);
        }
        try { _session?.Dispose(); } catch { }
        try { if (_pool != null) { _pool.FrameArrived -= OnFrameArrived; _pool.Dispose(); } } catch { }
        lock (_lock)
        {
            _pool = null; _session = null;
            _staging?.Dispose(); _staging = null;
            _last?.Dispose(); _last = null;
        }
        try { (_winrtDevice as IDisposable)?.Dispose(); } catch { }
        _ctx?.Dispose();
        _device?.Dispose();
    }
}
