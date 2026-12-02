"""Builds re-B.U.N.S.Mac/MacPromptDetector.cs from the Windows PromptOverlay.cs (icon store + detector),
replacing the Windows-only members with Mac versions (from macov_parts/*.cs)."""
import os, re, sys
ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
HERE = os.path.dirname(os.path.abspath(__file__))
src = open(os.path.join(ROOT, "re-B.U.N.S", "PromptOverlay.cs"), encoding="utf-8").read().replace("\r\n", "\n")

start = src.index("// ------------------------------------------------------------------------------------------\n// Taught icon storage")
end = src.index("// ------------------------------------------------------------------------------------------\n// Click-through overlay window")
body = src[start:end]

def member_span(s, sig):
    """span of a member starting at the line containing `sig` through its matching closing brace (or => ...; line)."""
    i = s.index(sig)
    ls = s.rfind("\n", 0, i) + 1
    # include preceding /// doc comment lines
    while True:
        prev = s.rfind("\n", 0, ls - 1) + 1
        if s[prev:ls].lstrip().startswith("///"): ls = prev
        else: break
    j = s.index("\n", i)
    line = s[i:j]
    if "=>" in line and "{" not in line.split("=>")[0]:
        e = j
        while not s[s.rfind("\n", 0, e) + 1:e].rstrip().endswith(";"):
            e = s.index("\n", e + 1)
        return ls, e + 1
    k = s.index("{", i)
    depth = 0
    for p in range(k, len(s)):
        if s[p] == "{": depth += 1
        elif s[p] == "}":
            depth -= 1
            if depth == 0:
                e = s.index("\n", p) + 1
                return ls, e
    raise ValueError(sig)

def replace_member(s, sig, new):
    a, b = member_span(s, sig)
    return s[:a] + new + s[b:]

def remove_member(s, sig): return replace_member(s, sig, "")

parts = {}
for f in os.listdir(os.path.join(HERE, "macov_parts")):
    parts[f[:-3]] = open(os.path.join(HERE, "macov_parts", f), encoding="utf-8").read().replace("\r\n", "\n")

# members replaced by Mac versions
for sig, part in [
    ("public string StatusText()", "StatusText"),
    ("public bool TryResolveTarget(out Drw.Rectangle rect, out string desc) =>", "TryResolveTarget"),
    ("OverlayState Evaluate()", "Evaluate"),
    ("    void Run()\n", "Run"),
    ("void IdleLocked(bool keepCapture = false)", "IdleLocked"),
    ("void DisposeBuffers()", "DisposeBuffers"),
    ("bool CaptureFrame(Drw.Rectangle r)", "CaptureFrame"),
    ("void ScanOnce(long now)", "ScanOnce"),
    ("void FollowLoop()", "FollowLoop"),
    ("bool FollowStep()", "FollowStep"),
    ("public void Dispose()\n    {\n        _stop = true;", "Dispose"),
    ("public void Add(Drw.Bitmap crop, PadTarget target, int teachTargetHeight)", "AddIcon"),
]:
    body = replace_member(body, sig, parts[part])

# members that have no Mac counterpart
for sig in [
    "bool TryResolveTarget(out Drw.Rectangle rect, out string desc, out IntPtr hwnd)",
    "public bool WindowCaptureHasBorder",
    "public bool WindowCaptureActive",
    "void SyncWindowCapture(IntPtr hwnd)",
    "public Drw.Bitmap CaptureTarget(Drw.Rectangle r)",
    "public static Drw.Bitmap CaptureOnce(Drw.Rectangle r)",
    "void HudOnlyStep()",
    "void CheckHud()",
    "bool ReadColor(Drw.Rectangle area, Cv.Mat bgraOut)",
    "void FreeFollowCapture()",
    "DesktopDup DupFor(Drw.Rectangle target)",
    "long GrabGray(Drw.Rectangle target, Drw.Rectangle area)",
    "bool HudWanted =>",
    "static bool PictureSwitchOn =>",
    "public string HudStatus =>",
]:
    body = remove_member(body, sig)

# fields / single lines
drop_lines = [
    "    WindowCapture _wcap;", "    long _wcapRetryAt, _borderRecheckAt;",
    "    Drw.Bitmap _bmp;", "    Drw.Graphics _gfx;",
    "    Drw.Bitmap _trkBmp;", "    Drw.Graphics _trkGfx;",
    "    DesktopDup _dup;", "    Drw.Rectangle _dupFor;", "    long _dupRetryAt;",
    "    long _wcSeen = -1;", "    volatile bool _wcSeenReset;",
    "    const long SkipAfterEnterExitMs", "    VehicleClassifier _vc;", "    bool _vcFailed;",
    "    readonly Cv.Mat _fullBgra = new();", "    SampleRecorder _rec;",
    "    const int MaxUnionArea", "    const int DupMinPeriodMs",
]
out = []
for ln in body.split("\n"):
    if any(ln.startswith(d) for d in drop_lines): continue
    out.append(ln)
body = "\n".join(out)
body = body.replace('public static string Dir => Path.Combine(', 'public static string DirOverride; // self-test: a temp folder\n    public static string Dir => DirOverride ?? Path.Combine(')
body = body.replace("readonly Engine _engine;", "readonly MacEngine _engine;")
body = body.replace("public PromptDetector(Engine engine,", "public PromptDetector(MacEngine engine,")
body = re.sub(r"(?<!Mac)AppSettings\.Instance", "MacAppSettings.Instance", body)
body = re.sub(r"// ---- HUD-based On Foot / Vehicles switching ----\n(    //.*\n)*", "", body)

header = parts["Header"]
open(os.path.join(ROOT, "re-B.U.N.S.Mac", "MacPromptDetector.cs"), "w", encoding="utf-8", newline="\n").write(header + body)
left = [w for w in ["_wcap", "_dup", "_bmp", "_gfx", "WindowCapture", "DesktopDup", "HiResTimer", "System.Windows", "_vc", "_rec", "CheckHud", "Drw.Bitmap", "Drw.Graphics", "LockedMonitorBounds", "WinInfo"] if w in body]
print("written; leftovers:", left)
