    void DisposeBuffers()
    {
        _frameBuf = Array.Empty<byte>();
        DisposeTemplates(scaledOnly: true);
        _tplHeight = -1;
    }
