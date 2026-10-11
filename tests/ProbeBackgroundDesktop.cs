using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

// Window placement only: this is not a filesystem, token, or Steam sandbox.
public sealed class ProbeBackgroundDesktop : IDisposable
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Startup
    {
        public int cb;
        public string reserved, desktop, title;
        public int x, y, width, height, xChars, yChars, fill, flags;
        public short show, reservedBytes;
        public IntPtr reservedData, input, output, error;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInfo { public IntPtr process, thread; public int pid, tid; }
    [StructLayout(LayoutKind.Sequential)]
    private struct BasicLimits
    {
        public long processTime, jobTime;
        public uint flags;
        public UIntPtr minimum, maximum;
        public uint active;
        public UIntPtr affinity;
        public uint priority, scheduling;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct ExtendedLimits
    {
        public BasicLimits basic;
        public ulong readOps, writeOps, otherOps, readBytes, writeBytes, otherBytes;
        public UIntPtr processMemory, jobMemory, peakProcessMemory, peakJobMemory;
    }
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateDesktop(string name, IntPtr device, IntPtr mode, uint flags, uint access, IntPtr security);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool CloseDesktop(IntPtr desktop);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateProcess(string exe, StringBuilder command, IntPtr processSecurity,
        IntPtr threadSecurity, bool inherit, uint flags, IntPtr environment, string directory,
        ref Startup startup, out ProcessInfo info);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateJobObject(IntPtr security, string name);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetInformationJobObject(IntPtr job, int kind, ref ExtendedLimits limits, uint size);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint ResumeThread(IntPtr thread);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool TerminateProcess(IntPtr process, uint code);
    [DllImport("kernel32.dll")]
    private static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);
    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);

    private IntPtr desktop, job;
    public string DesktopName { get; private set; }
    public Process Process { get; private set; }

    public static ProbeBackgroundDesktop Start(string executable, string arguments, string directory)
    {
        executable = Path.GetFullPath(executable);
        directory = Path.GetFullPath(directory);
        if (!File.Exists(executable) || !Directory.Exists(directory))
            throw new FileNotFoundException("Background launch input missing");
        ProbeBackgroundDesktop owner = new ProbeBackgroundDesktop();
        ProcessInfo child = new ProcessInfo();
        try
        {
            owner.DesktopName = "EtgmProbe_" + Guid.NewGuid().ToString("N");
            owner.desktop = CreateDesktop(owner.DesktopName, IntPtr.Zero, IntPtr.Zero, 0, 0x10000000, IntPtr.Zero);
            if (owner.desktop == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error(), "Create private desktop");
            owner.job = CreateJobObject(IntPtr.Zero, null);
            if (owner.job == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error(), "Create background job");
            ExtendedLimits limits = new ExtendedLimits();
            limits.basic.flags = 0x2000; // Kill owned descendants when the coordinator closes its last job handle.
            if (!SetInformationJobObject(owner.job, 9, ref limits, (uint)Marshal.SizeOf(typeof(ExtendedLimits))))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Set background job limits");
            Startup startup = new Startup();
            startup.cb = Marshal.SizeOf(typeof(Startup));
            startup.desktop = owner.DesktopName;
            startup.flags = 1;
            startup.show = 0;
            if (!CreateProcess(executable, new StringBuilder("\"" + executable + "\" " + arguments),
                IntPtr.Zero, IntPtr.Zero, false, 0x08000004, IntPtr.Zero, directory, ref startup, out child))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Create background process");
            if (!AssignProcessToJobObject(owner.job, child.process))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Assign background process");
            owner.Process = Process.GetProcessById(child.pid);
            // Open and retain the process handle before it can exit or its PID can be reused.
            IntPtr retained = owner.Process.Handle;
            if (ResumeThread(child.thread) == uint.MaxValue)
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Resume background process");
            return owner;
        }
        catch
        {
            if (child.process != IntPtr.Zero)
            {
                TerminateProcess(child.process, 87);
                WaitForSingleObject(child.process, 10000);
            }
            owner.Dispose();
            throw;
        }
        finally
        {
            if (child.thread != IntPtr.Zero) CloseHandle(child.thread);
            if (child.process != IntPtr.Zero) CloseHandle(child.process);
        }
    }

    public void Dispose()
    {
        if (job != IntPtr.Zero) { CloseHandle(job); job = IntPtr.Zero; }
        if (Process != null && !Process.HasExited && !Process.WaitForExit(10000))
            throw new InvalidOperationException("Background process did not exit after job closure");
        if (desktop != IntPtr.Zero)
        {
            if (!CloseDesktop(desktop)) throw new Win32Exception(Marshal.GetLastWin32Error(), "Close private desktop");
            desktop = IntPtr.Zero;
        }
    }
}
