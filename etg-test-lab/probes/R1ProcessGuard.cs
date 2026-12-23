using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

// Loaded by PowerShell, not by the product or the Unity fixture. Closing the
// runner's handle also closes its explicitly assigned child processes.
public sealed class R1ProcessGuard : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    public struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    private struct BasicLimits
    {
        public long PerProcessUserTime, PerJobUserTime;
        public uint Flags;
        public UIntPtr MinimumWorkingSet, MaximumWorkingSet;
        public uint ActiveProcessLimit;
        public UIntPtr Affinity;
        public uint PriorityClass, SchedulingClass;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct IoCounters { public ulong ReadOps, WriteOps, OtherOps, ReadBytes, WriteBytes, OtherBytes; }
    [StructLayout(LayoutKind.Sequential)]
    private struct ExtendedLimits
    {
        public BasicLimits Basic;
        public IoCounters Io;
        public UIntPtr ProcessMemory, JobMemory, PeakProcessMemory, PeakJobMemory;
    }
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
    private static extern IntPtr CreateJobObject(IntPtr attributes, string name);
    [DllImport("kernel32.dll", SetLastError=true)]
    private static extern bool SetInformationJobObject(IntPtr job, int infoClass, ref ExtendedLimits info, uint length);
    [DllImport("kernel32.dll", SetLastError=true)]
    private static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
    [DllImport("user32.dll", SetLastError=true)] public static extern bool GetClipCursor(out Rect rect);
    [DllImport("user32.dll", SetLastError=true)] private static extern bool ClipCursor(ref Rect rect);
    [DllImport("user32.dll", EntryPoint="ClipCursor", SetLastError=true)]
    public static extern bool ReleaseCursor(IntPtr rectangle);
    private IntPtr job;
    private Rect original;
    public R1ProcessGuard()
    {
        if (!GetClipCursor(out original)) throw new Win32Exception(Marshal.GetLastWin32Error());
        job = CreateJobObject(IntPtr.Zero, null);
        if (job == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
        ExtendedLimits limits = new ExtendedLimits();
        limits.Basic.Flags = 0x2000; // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
        if (!SetInformationJobObject(job, 9, ref limits, (uint)Marshal.SizeOf(typeof(ExtendedLimits))))
        {
            int error = Marshal.GetLastWin32Error();
            CloseHandle(job); job = IntPtr.Zero;
            throw new Win32Exception(error);
        }
    }
    public void Own(Process process)
    {
        if (job == IntPtr.Zero) throw new ObjectDisposedException("R1ProcessGuard");
        if (!AssignProcessToJobObject(job, process.Handle)) throw new Win32Exception(Marshal.GetLastWin32Error());
    }
    public bool CursorIsSafe()
    {
        Rect current;
        if (!GetClipCursor(out current)) throw new Win32Exception(Marshal.GetLastWin32Error());
        // A test window must not confine the desktop pointer. Release first,
        // then let the runner stop only its own job and preserve the attempt.
        bool confined = current.Right - current.Left < original.Right - original.Left
            || current.Bottom - current.Top < original.Bottom - original.Top;
        if (confined && !ClipCursor(ref original)) ReleaseCursor(IntPtr.Zero);
        return !confined;
    }
    public void Dispose()
    {
        if (job == IntPtr.Zero) return;
        CloseHandle(job); job = IntPtr.Zero;
        if (!ClipCursor(ref original)) ReleaseCursor(IntPtr.Zero);
    }
}
