using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DirectComposition;
using Vortice.DXGI;
using Drw = System.Drawing;

namespace ReBuns;

/// <summary>
/// Low-latency label drawing: a click-through window with no redirection bitmap, whose content is DirectComposition
/// visuals (one per badge). Moving a badge is a single offset change on the GPU compositor; nothing is re-rendered or
/// copied through the CPU like a WPF layered window. Badge pictures come from the normal WPF badge builder.
/// </summary>
sealed class DCompOverlay : IDisposable
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr CreateWindowExW(uint exStyle, string cls, string name, uint style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param);
    [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte alpha, uint flags);
    const uint WS_POPUP = 0x80000000, WS_EX_NOREDIRECTIONBITMAP = 0x00200000;
    const uint WS_EX_TRANSPARENT = 0x20, WS_EX_TOPMOST = 0x8, WS_EX_TOOLWINDOW = 0x80, WS_EX_LAYERED = 0x80000, WS_EX_NOACTIVATE = 0x08000000;

    sealed class Sprite
    {
        public IDCompositionVisual Visual;
        public IDCompositionSurface Surface;
        public double W, H; // DIP
    }

    readonly List<Sprite> _sprites = new();
    ID3D11Device _d3d;
    ID3D11DeviceContext _ctx;
    IDXGIDevice _dxgi;
    IDCompositionDevice _dc;
    IDCompositionTarget _target;
    IDCompositionVisual _root;
    Drw.Rectangle _rect;
    public IntPtr Hwnd { get; private set; }
    public double Ppd { get; set; } = 1;
    public int OriginX, OriginY;

    /// <summary>Creates the window and the GPU objects. Returns null (and logs why) when this machine can't do it.</summary>
    public static DCompOverlay TryCreate(Drw.Rectangle rect)
    {
        var o = new DCompOverlay();
        try { o.Init(rect); return o; }
        catch (Exception ex) { PromptLog.Write("Low-latency overlay unavailable; using the normal one", ex); o.Dispose(); return null; }
    }

    void Init(Drw.Rectangle rect)
    {
        _rect = rect;
        Hwnd = CreateWindowExW(WS_EX_NOREDIRECTIONBITMAP | WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE,
            "Static", "rBUNS-dcomp", WS_POPUP, rect.X, rect.Y, Math.Max(1, rect.Width), Math.Max(1, rect.Height), IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        if (Hwnd == IntPtr.Zero) throw new InvalidOperationException("CreateWindowEx failed " + Marshal.GetLastWin32Error());
        SetLayeredWindowAttributes(Hwnd, 0, 255, 2);
        OvNative.SetWindowDisplayAffinity(Hwnd, OvNative.WDA_EXCLUDEFROMCAPTURE);

        var r = D3D11.D3D11CreateDevice(null, DriverType.Hardware, DeviceCreationFlags.BgraSupport, null, out _d3d, out _ctx);
        if (r.Failure) throw new InvalidOperationException("D3D11CreateDevice " + r);
        _dxgi = _d3d.QueryInterface<IDXGIDevice>();
        _dc = DComp.DCompositionCreateDevice2<IDCompositionDevice>(_dxgi);
        _dc.CreateTargetForHwnd(Hwnd, true, out _target);
        _dc.CreateVisual(out _root);
        _target.SetRoot(_root);
        _dc.Commit();
        OvNative.SetTopmostPx(Hwnd, rect);
    }

    /// <summary>Window box on screen; (ox, oy) = where its corner is, in target-relative physical px.</summary>
    public void SetRect(Drw.Rectangle rect, int ox, int oy)
    {
        OriginX = ox; OriginY = oy;
        if (rect == _rect || Hwnd == IntPtr.Zero) return;
        _rect = rect;
        OvNative.SetTopmostPx(Hwnd, rect);
    }

    public void SetCaptureVisible(bool v) { if (Hwnd != IntPtr.Zero) OvNative.SetWindowDisplayAffinity(Hwnd, v ? OvNative.WDA_NONE : OvNative.WDA_EXCLUDEFROMCAPTURE); }

    /// <summary>Replaces all sprites with pictures of the given badge elements (rendered at the display's pixel density).</summary>
    public void SetBadges(IReadOnlyList<FrameworkElement> badges)
    {
        ClearSprites();
        foreach (var b in badges)
        {
            double w = Math.Max(1, b.Width), h = Math.Max(1, b.Height);
            b.Measure(new Size(w, h)); b.Arrange(new Rect(0, 0, w, h)); b.UpdateLayout();
            int pw = Math.Max(1, (int)Math.Ceiling(w * Ppd)), ph = Math.Max(1, (int)Math.Ceiling(h * Ppd));
            var rtb = new RenderTargetBitmap(pw, ph, 96 * Ppd, 96 * Ppd, PixelFormats.Pbgra32);
            rtb.Render(b);
            var px = new byte[pw * ph * 4];
            rtb.CopyPixels(px, pw * 4, 0);

            var sp = new Sprite { W = w, H = h };
            _dc.CreateSurface((uint)pw, (uint)ph, Format.B8G8R8A8_UNorm, Vortice.DXGI.AlphaMode.Premultiplied, out sp.Surface);
            using (var tex = sp.Surface.BeginDraw<ID3D11Texture2D>(null, out var off))
            {
                var gh = GCHandle.Alloc(px, GCHandleType.Pinned);
                try { _ctx.UpdateSubresource(tex, 0, (Vortice.Mathematics.Box?)new Vortice.Mathematics.Box(off.X, off.Y, 0, off.X + pw, off.Y + ph, 1), gh.AddrOfPinnedObject(), (uint)(pw * 4), 0u); }
                finally { gh.Free(); }
            }
            sp.Surface.EndDraw();
            _dc.CreateVisual(out sp.Visual);
            sp.Visual.SetContent(sp.Surface);
            _root.AddVisual(sp.Visual, true, null);
            _sprites.Add(sp);
        }
        _dc.Commit();
    }

    /// <summary>Moves sprite i so its centre sits at (cx, cy) DIP, relative to the target window's corner.</summary>
    public void Place(int i, double cx, double cy)
    {
        if (i >= _sprites.Count) return;
        var s = _sprites[i];
        s.Visual.SetOffsetX((float)((cx - s.W / 2) * Ppd - OriginX));
        s.Visual.SetOffsetY((float)((cy - s.H / 2) * Ppd - OriginY));
    }

    bool _commitLogged;
    public void Commit()
    {
        try { _dc?.Commit(); }
        catch (Exception ex) { if (!_commitLogged) { _commitLogged = true; PromptLog.Write("Low-latency overlay: commit failed", ex); } Broken = true; }
    }

    /// <summary>Set when a commit failed or the GPU device was lost; the owner should rebuild the overlay.</summary>
    public bool Broken;

    /// <summary>Periodic upkeep: re-asserts topmost (the game window may have been raised above us) and checks the GPU device.</summary>
    public void Upkeep()
    {
        if (Hwnd == IntPtr.Zero) return;
        OvNative.SetWindowPos(Hwnd, OvNative.HWND_TOPMOST, 0, 0, 0, 0, 0x1 | 0x2 | OvNative.SWP_NOACTIVATE); // NOSIZE | NOMOVE
        try { _dc.CheckDeviceState(out var ok); if (!ok) { Broken = true; PromptLog.Write("Low-latency overlay: GPU device lost; rebuilding"); } }
        catch (Exception ex) { Broken = true; PromptLog.Write("Low-latency overlay: device check failed", ex); }
    }

    void ClearSprites()
    {
        foreach (var s in _sprites) { try { _root?.RemoveVisual(s.Visual); } catch { } s.Visual?.Dispose(); s.Surface?.Dispose(); }
        _sprites.Clear();
    }

    public void Dispose()
    {
        ClearSprites();
        try { _root?.Dispose(); _target?.Dispose(); _dc?.Dispose(); _dxgi?.Dispose(); _ctx?.Dispose(); _d3d?.Dispose(); } catch { }
        if (Hwnd != IntPtr.Zero) { DestroyWindow(Hwnd); Hwnd = IntPtr.Zero; }
    }

    /// <summary>--overlay-selftest: shows three moving sample badges (visible to screenshots) for 15 s, then exits.</summary>
    public static void SelfTest(Application app)
    {
        app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        var o = TryCreate(new Drw.Rectangle(100, 100, 900, 500));
        if (o == null) { PromptLog.Write("selftest: overlay failed"); app.Shutdown(1); return; }
        o.SetCaptureVisible(Environment.GetCommandLineArgs().Length > 2);
        var badges = new List<FrameworkElement>();
        foreach (var k in new[] { "E", "Space", "F" }) badges.Add(KeyIcons.Build(new[] { k }, 44, false, 1.0, false));
        o.SetBadges(badges);
        var t0 = DateTime.UtcNow;
        var timer = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(4) };
        timer.Tick += (_, _) =>
        {
            double s = (DateTime.UtcNow - t0).TotalSeconds;
            for (int i = 0; i < 3; i++) o.Place(i, 150 + 100 * i + 200 * (1 + Math.Sin(s * 1.5 + i)), 100 + 120 * i + 40 * Math.Cos(s * 2 + i));
            o.Commit();
            if (s > 15) { timer.Stop(); o.Dispose(); app.Shutdown(0); }
        };
        timer.Start();
        PromptLog.Write("selftest: running");
    }
}
