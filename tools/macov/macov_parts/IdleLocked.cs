    void IdleLocked(bool keepCapture = false)
    {
        _tracks.Clear();
        _winScans = 0; _winStart = Environment.TickCount64; ScansPerSec = 0; AvgScanMs = 0; CaptureMs = 0; MatchMs = 0;
        if (_published)
        {
            _published = false; _lastSig = 0;
            _publish(new PromptSnapshot(Drw.Rectangle.Empty, Array.Empty<PromptHit>(), ""));
        }
        if (!keepCapture) _frameBuf = Array.Empty<byte>(); // free capture memory while idle
    }
