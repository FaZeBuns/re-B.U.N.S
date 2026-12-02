    public string StatusText()
    {
        switch (State)
        {
            case OverlayState.Off: return "Off";
            case OverlayState.NotLocked: return "Waiting — pad not locked";
            case OverlayState.NoIcons: return "No prompt icons";
            case OverlayState.NoTarget: return MacScreen.HasPermission() ? "Waiting — display not found" : "Waiting — needs Screen Recording permission";
            case OverlayState.Error: return $"Error: {_error} (see crash.log)";
            default:
                return string.Create(CultureInfo.InvariantCulture,
                    $"Scanning {_targetDesc}: {ScansPerSec:0.#} scans/s, {AvgScanMs:0.#} ms per scan (capture {CaptureMs:0.#} ms · match {MatchMs:0.#} ms), {IconCount} icons");
        }
    }
