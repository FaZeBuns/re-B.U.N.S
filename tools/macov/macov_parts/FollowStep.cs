    /// <summary>
    /// One follow step: plan the search windows (lock held briefly), grab the area around all labels WITHOUT the lock,
    /// then re-find each label's icon (lock held). Returns false when nothing is shown.
    /// </summary>
    bool FollowStep()
    {
        Drw.Rectangle r, union = Drw.Rectangle.Empty;
        double thrKeep;
        lock (_sync)
        {
            if (State != OverlayState.Scanning || _tracks.Count == 0 || _target.IsEmpty) return false;
            r = _target;
            thrKeep = Math.Max(0.3, Math.Clamp(MacAppSettings.Instance.OverlayMatchScore, 0.3, 0.99) - KeepMargin);
            var bounds = new Drw.Rectangle(0, 0, r.Width, r.Height);
            // Search window per label: its box grown by one icon size on every side.
            _trkRois.Clear();
            foreach (var tr in _tracks)
            {
                if (_trkRois.Count >= MaxTracked) break;
                if (tr.S == null || !tr.S.Alive) continue;
                int pad = Math.Max(tr.Rect.Width, tr.Rect.Height);
                var roi = Drw.Rectangle.Intersect(Drw.Rectangle.Inflate(tr.Rect, pad, pad), bounds);
                if (roi.Width < 8 || roi.Height < 8) continue;
                _trkRois.Add((tr, roi));
                union = union.IsEmpty ? roi : Drw.Rectangle.Union(union, roi);
            }
        }
        if (_trkRois.Count == 0) return true;

        int need = union.Width * union.Height * 4;
        if (_trkBuf.Length != need) _trkBuf = new byte[need];
        if (!MacScreen.CaptureArea(_display, union, _trkBuf)) return true;
        long stamp = Stopwatch.GetTimestamp();
        MacCv.BgraToGray(_trkBuf, union.Width, union.Height, _trkGray);
        lock (_sync) FollowAll(r, union, thrKeep, stamp);
        return true;
    }
