    public void Dispose()
    {
        _stop = true;
        _stopEvt.Set();
        try { _thread.Join(1500); } catch { }
        try { _followThread?.Join(1000); } catch { }
        DisposeBuffers();
        DisposeTemplates(scaledOnly: false);
        _gray.Dispose(); _small.Dispose(); _bin.Dispose(); _res.Dispose(); _kernel.Dispose(); _kernel3.Dispose(); _binOpen.Dispose();
    }
