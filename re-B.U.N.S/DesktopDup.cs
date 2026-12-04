using System.Diagnostics;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Cv = OpenCvSharp;
using Drw = System.Drawing;

namespace ReBuns;

/// <summary>
/// Fast screen-region capture with DXGI Desktop Duplication. Unlike a GDI screen copy (~13 ms, up to 30 ms, on
/// the test PC), the desktop image is already on the GPU: each new frame is copied GPU-side and only the small
/// requested area is read back (~1 ms). <see cref="Grab"/> waits for the NEXT composed frame, so a caller loop
/// runs exactly once per new frame of the stream. One instance per monitor; use from a single thread.
/// Windows marked WDA_EXCLUDEFROMCAPTURE (our overlay) are left out, as with any capture.
/// </summary>
public sealed class DesktopDup : IDisposable
{
    readonly IDXGIOutput1 _output;
    readonly ID3D11Device _device;
    readonly ID3D11DeviceContext _ctx;
    IDXGIOutputDuplication _dup;
    ID3D11Texture2D _last;     // copy of the latest desktop frame (GPU)
    ID3D11Texture2D _staging;  // CPU-readable, sized for the largest area requested so far
    int _stW, _stH;
    bool _haveFrame, _newSinceGrab;
    Drw.Rectangle _lastArea;
    long _lastStamp;
    public Drw.Rectangle Bounds { get; }

    DesktopDup(IDXGIOutput1 output, ID3D11Device device, Drw.Rectangle bounds)
    {
        _output = output; _device = device; _ctx = device.ImmediateContext; Bounds = bounds;
    }

    /// <summary>Duplication of the monitor whose desktop rectangle is <paramref name="monitorBounds"/>; null if unavailable.</summary>
    public static DesktopDup TryCreate(Drw.Rectangle monitorBounds)
    {
        try
        {
            using var factory = DXGI.CreateDXGIFactory1<IDXGIFactory1>();
            for (uint a = 0; factory.EnumAdapters1(a, out IDXGIAdapter1 adapter).Success; a++)
            {
                using (adapter)
                {
                    for (uint o = 0; adapter.EnumOutputs(o, out IDXGIOutput output).Success; o++)
                    {
                        var d = output.Description;
                        var r = Drw.Rectangle.FromLTRB(d.DesktopCoordinates.Left, d.DesktopCoordinates.Top, d.DesktopCoordinates.Right, d.DesktopCoordinates.Bottom);
                        if (r != monitorBounds || !d.AttachedToDesktop || (d.Rotation != ModeRotation.Identity && d.Rotation != ModeRotation.Unspecified))
                        {
                            output.Dispose();
                            continue;
                        }
                        var o1 = output.QueryInterfaceOrNull<IDXGIOutput1>();
                        output.Dispose();
                        if (o1 == null) return null;
                        if (D3D11.D3D11CreateDevice(adapter, DriverType.Unknown, DeviceCreationFlags.BgraSupport,
                                new[] { FeatureLevel.Level_11_0, FeatureLevel.Level_10_1, FeatureLevel.Level_10_0 }, out ID3D11Device dev).Failure || dev == null)
                        {
                            o1.Dispose();
                            return null;
                        }
                        var dd = new DesktopDup(o1, dev, r);
                        if (!dd.Recreate()) { dd.Dispose(); return null; }
                        return dd;
                    }
                }
            }
        }
        catch (Exception ex) { PromptLog.Write("DXGI duplication setup failed", ex); }
        return null;
    }

    bool Recreate()
    {
        _dup?.Dispose(); _dup = null;
        _haveFrame = false;
        try { _dup = _output.DuplicateOutput(_device); return true; }
        catch { return false; } // E_ACCESSDENIED on the secure desktop (UAC / Ctrl+Alt+Del), too many duplications, ...
    }

    /// <summary>
    /// Waits up to <paramref name="waitMs"/> for a new desktop frame, then copies <paramref name="area"/>
    /// (monitor-relative pixels) into <paramref name="grayOut"/> as 8-bit gray. Returns true when new pixels were
    /// produced (a new frame arrived, or a different area was requested); false when nothing changed or the
    /// duplication is temporarily lost (the caller keeps its previous result).
    /// <paramref name="stamp"/>: Stopwatch timestamp of when the frame was presented.
    /// </summary>
    public bool Grab(Drw.Rectangle area, Cv.Mat grayOut, int waitMs, out long stamp, Cv.Mat bgraOut = null)
    {
        stamp = _lastStamp;
        area = Drw.Rectangle.Intersect(area, new Drw.Rectangle(0, 0, Bounds.Width, Bounds.Height));
        if (area.Width <= 0 || area.Height <= 0) return false;
        if (_dup == null && !Recreate()) return false;

        var res = _dup.AcquireNextFrame((uint)Math.Max(0, waitMs), out OutduplFrameInfo info, out IDXGIResource frame);
        if (res.Success)
        {
            try
            {
                // LastPresentTime == 0: only the mouse pointer changed, the desktop image did not
                if (info.LastPresentTime != 0 && frame != null)
                {
                    using var tex = frame.QueryInterface<ID3D11Texture2D>();
                    if (_last == null)
                    {
                        var desc = tex.Description;
                        _last = _device.CreateTexture2D(new Texture2DDescription
                        {
                            Width = desc.Width, Height = desc.Height, MipLevels = 1, ArraySize = 1, Format = desc.Format,
                            SampleDescription = new SampleDescription(1, 0), Usage = ResourceUsage.Default,
                            BindFlags = BindFlags.None, CPUAccessFlags = CpuAccessFlags.None
                        });
                    }
                    _ctx.CopyResource(_last, tex);
                    _haveFrame = true; _newSinceGrab = true;
                    _lastStamp = info.LastPresentTime; // QueryPerformanceCounter units = Stopwatch ticks
                }
            }
            finally
            {
                frame?.Dispose();
                _dup.ReleaseFrame();
            }
        }
        else if (res.Code == Vortice.DXGI.ResultCode.WaitTimeout.Code) { /* no new frame */ }
        else
        {
            // DXGI_ERROR_ACCESS_LOST (mode change, fullscreen switch, secure desktop...): rebuild next call
            _dup?.Dispose(); _dup = null; _last?.Dispose(); _last = null; _haveFrame = false;
            return false;
        }

        if (!_haveFrame) return false;
        if (!_newSinceGrab && area == _lastArea) return false;
        _newSinceGrab = false; _lastArea = area;
        stamp = _lastStamp;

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
        _ctx.CopySubresourceRegion(_staging, 0, 0, 0, 0, _last, 0,
            new Vortice.Mathematics.Box(area.X, area.Y, 0, area.Right, area.Bottom, 1));
        var map = _ctx.Map(_staging, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None);
        try
        {
            using var src = Cv.Mat.FromPixelData(area.Height, area.Width, Cv.MatType.CV_8UC4, map.DataPointer, (long)map.RowPitch);
            Cv.Cv2.CvtColor(src, grayOut, Cv.ColorConversionCodes.BGRA2GRAY);
            if (bgraOut != null) src.CopyTo(bgraOut);
        }
        finally { _ctx.Unmap(_staging, 0); }
        return true;
    }

    public void Dispose()
    {
        try { _dup?.Dispose(); } catch { }
        _dup = null;
        _staging?.Dispose(); _staging = null;
        _last?.Dispose(); _last = null;
        _ctx?.Dispose();
        _device?.Dispose();
        _output?.Dispose();
    }
}
