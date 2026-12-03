using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace ReBuns;

/// <summary>
/// Keeps the app responsive while a full-screen window (the play.xbox window, a streamed game) sits on top of it.
/// Windows 11 can otherwise throttle a process whose windows are covered (efficiency mode) and ignore its 1 ms timer
/// request, which shows up as occasional stutter in the output loop, the prompt overlay and the sample recorder.
/// </summary>
static class Perf
{
    [StructLayout(LayoutKind.Sequential)]
    struct PowerThrottlingState { public uint Version, ControlMask, StateMask; }

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool SetProcessInformation(IntPtr process, int infoClass, ref PowerThrottlingState info, int size);

    const int ProcessPowerThrottling = 4;
    const uint CurrentVersion = 1, ExecutionSpeed = 0x1, IgnoreTimerResolution = 0x4;

    /// <summary>High priority (not Realtime: that can starve the mouse, keyboard and audio drivers and freeze the PC) and no power throttling.</summary>
    public static void Apply()
    {
        try { Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.High; }
        catch (Exception ex) { PromptLog.Write("Could not raise the process priority", ex); }
        try { ExemptFromThrottling(Process.GetCurrentProcess().Handle); }
        catch (Exception ex) { PromptLog.Write("Could not turn off power throttling", ex); }
    }

    /// <summary>Another process (the PS Remote Play window) gets the same treatment so its video doesn't hitch.</summary>
    public static void Boost(Process p)
    {
        try
        {
            if (p == null || p.HasExited) return;
            p.PriorityClass = ProcessPriorityClass.High;
            ExemptFromThrottling(p.Handle);
        }
        catch { }
    }

    /// <summary>The built-in browser's own processes (browser, GPU, renderer, video decoder) are children of the host process: boost them all.</summary>
    public static void BoostChildren(int rootPid)
    {
        try
        {
            var kids = new List<(int Pid, int Parent)>();
            IntPtr snap = CreateToolhelp32Snapshot(0x2, 0);
            if (snap == IntPtr.Zero || snap == new IntPtr(-1)) return;
            try
            {
                var e = new PROCESSENTRY32 { dwSize = (uint)Marshal.SizeOf<PROCESSENTRY32>() };
                for (bool ok = Process32First(snap, ref e); ok; ok = Process32Next(snap, ref e))
                    kids.Add(((int)e.th32ProcessID, (int)e.th32ParentProcessID));
            }
            finally { CloseHandle(snap); }
            var tree = new HashSet<int> { rootPid };
            for (bool grew = true; grew;)
            {
                grew = false;
                foreach (var (pid, parent) in kids)
                    if (!tree.Contains(pid) && tree.Contains(parent)) { tree.Add(pid); grew = true; }
            }
            tree.Remove(rootPid);
            foreach (int pid in tree)
                try { using var p = Process.GetProcessById(pid); Boost(p); } catch { }
        }
        catch (Exception ex) { PromptLog.Write("Could not boost the browser processes", ex); }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct PROCESSENTRY32
    {
        public uint dwSize, cntUsage, th32ProcessID;
        public UIntPtr th32DefaultHeapID;
        public uint th32ModuleID, cntThreads, th32ParentProcessID;
        public int pcPriClassBase;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szExeFile;
    }

    [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint pid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool Process32First(IntPtr snap, ref PROCESSENTRY32 e);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool Process32Next(IntPtr snap, ref PROCESSENTRY32 e);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

    static void ExemptFromThrottling(IntPtr handle)
    {
        // ControlMask says which of the two settings we control, StateMask = 0 turns them off (no throttling, timer honored)
        var s = new PowerThrottlingState { Version = CurrentVersion, ControlMask = ExecutionSpeed | IgnoreTimerResolution, StateMask = 0 };
        SetProcessInformation(handle, ProcessPowerThrottling, ref s, Marshal.SizeOf<PowerThrottlingState>());
    }
}
