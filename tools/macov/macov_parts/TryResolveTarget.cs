    volatile int _display;

    /// <summary>The chosen display, in its own pixels (0,0,w,h). False without Screen Recording permission.</summary>
    public bool TryResolveTarget(out Drw.Rectangle rect, out string desc)
    {
        _display = MacAppSettings.Instance.DetectorDisplay;
        desc = $"display {_display + 1}";
        rect = Drw.Rectangle.Empty;
        if (!MacScreen.HasPermission() || !MacScreen.DisplayPixels(_display, out var px, out _)) return false;
        rect = px;
        return rect.Width >= 64 && rect.Height >= 64;
    }
