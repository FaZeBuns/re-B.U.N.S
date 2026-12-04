    void ScanOnce(long now)
    {
        var r = _target;
        int w = r.Width, h = r.Height;
        long c0 = Stopwatch.GetTimestamp();
        if (_tplHeight != h) lock (_sync) BuildScaledTemplates(h);
        if (!CaptureFrame(r)) return;
        Cv.Cv2.Resize(_gray, _small, new Cv.Size(), ScanScale, ScanScale, Cv.InterpolationFlags.Area);
        long c1 = Stopwatch.GetTimestamp();

        var set = MacAppSettings.Instance;
        double thr = Math.Clamp(set.OverlayMatchScore, 0.3, 0.99);
        // Hysteresis: match at a slightly lower score so a label that's already showing survives stream
        // blur/compression; only hits >= thr may start a NEW label (see the track merge below).
        double thrKeep = Math.Max(0.3, thr - KeepMargin);
        _hits.Clear();
        MatchBright(thrKeep, BrightThreshold);
        Dedupe();
        long c2 = Stopwatch.GetTimestamp();
        double capMs = (c1 - c0) * 1000.0 / Stopwatch.Frequency, matMs = (c2 - c1) * 1000.0 / Stopwatch.Frequency;
        CaptureMs = CaptureMs == 0 ? capMs : CaptureMs * 0.9 + capMs * 0.1;
        MatchMs = MatchMs == 0 ? matMs : MatchMs * 0.9 + matMs * 0.1;

        lock (_sync)
        {
            MergeHits(now, thr, c0);
            PublishIfChanged(r);
        }
    }
