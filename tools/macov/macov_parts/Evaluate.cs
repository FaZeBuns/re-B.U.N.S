    OverlayState Evaluate()
    {
        if (!MacAppSettings.Instance.OverlayEnabled) return OverlayState.Off;
        if (!_engine.Running || !_engine.Locked) return OverlayState.NotLocked;
        if (_store.Count == 0) return OverlayState.NoIcons;
        return OverlayState.Scanning;
    }
