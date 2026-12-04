    byte[] _frameBuf = Array.Empty<byte>();

    /// <summary>Full frame of the target display into _gray (everything below our overlay window). False = no frame.</summary>
    bool CaptureFrame(Drw.Rectangle r)
    {
        int need = r.Width * r.Height * 4;
        if (_frameBuf.Length != need) _frameBuf = new byte[need];
        if (!MacScreen.CaptureArea(_display, r, _frameBuf)) return false;
        MacCv.BgraToGray(_frameBuf, r.Width, r.Height, _gray);
        return true;
    }

    /// <summary>Self-test: run one full scan on a given grayscale frame and return what was found.</summary>
    public PadTarget[] ScanFrameForTest(Cv.Mat gray)
    {
        lock (_sync)
        {
            if (_reload) { _reload = false; LoadTemplates(); }
            gray.CopyTo(_gray);
            BuildScaledTemplates(gray.Height);
            Cv.Cv2.Resize(_gray, _small, new Cv.Size(), ScanScale, ScanScale, Cv.InterpolationFlags.Area);
            _hits.Clear();
            MatchBright(Math.Max(0.3, MacAppSettings.Instance.OverlayMatchScore - KeepMargin), BrightThreshold);
            Dedupe();
            return _kept.Select(k => k.Tpl.Icon.Target).ToArray();
        }
    }
