    /// <summary>Saves a taught icon: <paramref name="bgra"/> is the w x h full-resolution crop (BGRA), stored as PNG.</summary>
    public unsafe void Add(byte[] bgra, int w, int h, PadTarget target, int teachTargetHeight)
    {
        Directory.CreateDirectory(Dir);
        string file = $"icon_{DateTime.Now:yyyyMMdd_HHmmss_fff}_{target}.png";
        var info = new SkiaSharp.SKImageInfo(w, h, SkiaSharp.SKColorType.Bgra8888, SkiaSharp.SKAlphaType.Premul);
        fixed (byte* p = bgra)
        {
            using var img = SkiaSharp.SKImage.FromPixelCopy(info, (IntPtr)p, w * 4);
            using var data = img.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
            using var fs = System.IO.File.Create(Path.Combine(Dir, file));
            data.SaveTo(fs);
        }
        lock (_lock)
        {
            _icons.Add(new PromptIcon { File = file, Target = target, TeachTargetHeight = teachTargetHeight });
            SaveJson();
        }
        Changed?.Invoke();
    }
