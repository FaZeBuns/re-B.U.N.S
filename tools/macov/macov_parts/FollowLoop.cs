    byte[] _trkBuf = Array.Empty<byte>();

    /// <summary>Follow thread: re-finds shown labels in small areas around them ~60x a second between full scans.</summary>
    void FollowLoop()
    {
        var sw = Stopwatch.StartNew();
        while (!_stop)
        {
            long t0 = sw.ElapsedTicks;
            bool active = false;
            try { active = FollowStep(); }
            catch (Exception ex) { PromptLog.Write("Follow step failed", ex); }
            double spent = (sw.ElapsedTicks - t0) * 1000.0 / Stopwatch.Frequency;
            int ms = (int)Math.Ceiling((active ? TrackIntervalMs : 30) - spent);
            if (ms > 0) _stopEvt.Wait(ms);
        }
    }
