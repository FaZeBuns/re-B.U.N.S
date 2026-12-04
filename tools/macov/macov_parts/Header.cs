using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;
using Cv = OpenCvSharp;
using Drw = System.Drawing;

namespace ReBuns;

// ============================================================================================
// Button Prompt Overlay (macOS port, experimental). The icon matching below is the Windows detector unchanged
// (generated from re-B.U.N.S/PromptOverlay.cs); capture uses CoreGraphics and never sees our own overlay window.
// ============================================================================================

static class PromptLog
{
    static readonly string LogPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "re-B.U.N.S", "crash.log");

    public static void Write(string what, Exception ex = null)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
            File.AppendAllText(LogPath, $"{DateTime.Now}: [PromptOverlay] {what}{(ex != null ? "\n" + ex : "")}\n");
        }
        catch { }
    }
}

static class MacCv
{
    /// <summary>BGRA bytes (w x h) -> 8-bit grayscale Mat.</summary>
    public static unsafe void BgraToGray(byte[] bgra, int w, int h, Cv.Mat grayOut)
    {
        fixed (byte* p = bgra)
        {
            using var src = Cv.Mat.FromPixelData(h, w, Cv.MatType.CV_8UC4, (IntPtr)p);
            Cv.Cv2.CvtColor(src, grayOut, Cv.ColorConversionCodes.BGRA2GRAY);
        }
    }
}

