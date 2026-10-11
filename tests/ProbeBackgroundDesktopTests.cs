using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

internal static class ProbeBackgroundDesktopTests
{
    [DllImport("user32.dll")] private static extern IntPtr GetThreadDesktop(uint thread);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr OpenInputDesktop(uint flags, bool inherit, uint access);
    [DllImport("user32.dll")] private static extern bool CloseDesktop(IntPtr desktop);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool GetUserObjectInformation(IntPtr handle, int index, StringBuilder value, uint size, out uint needed);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    private static string Name(IntPtr desktop)
    {
        StringBuilder value = new StringBuilder(512);
        uint needed;
        if (desktop == IntPtr.Zero || !GetUserObjectInformation(desktop, 2, value, 1024, out needed))
            throw new InvalidOperationException("Cannot inspect desktop");
        return value.ToString();
    }
    private static string InputName()
    {
        IntPtr desktop = OpenInputDesktop(0, false, 1);
        try { return Name(desktop); } finally { if (desktop != IntPtr.Zero) CloseDesktop(desktop); }
    }
    private static void Require(bool value, string message) { if (!value) throw new Exception(message); }
    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            if (args[0] == "child")
            {
                string desktop = Name(GetThreadDesktop(GetCurrentThreadId()));
                Require(desktop.StartsWith("EtgmProbe_", StringComparison.Ordinal) && desktop != InputName(),
                    "Refuse fixture window on input desktop");
                using (Form form = new Form())
                using (System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer())
                {
                    form.Text = "Private desktop fixture";
                    int frames = 0;
                    timer.Interval = 100;
                    timer.Tick += delegate {
                        frames++;
                        File.WriteAllText(args[1], desktop + "\n" + frames + "\n" + form.Handle);
                        if (frames == 5 && args[2] == "exit") form.Close();
                    };
                    form.Shown += delegate { timer.Start(); };
                    Application.Run(form);
                }
                return 0;
            }
            string directory = Path.GetFullPath(args[0]);
            string executable = Process.GetCurrentProcess().MainModule.FileName;
            string input = InputName();
            int foregroundChanges = 0;
            foreach (string mode in new[] { "exit", "hold" })
            {
                string receipt = Path.Combine(directory, mode + ".txt");
                IntPtr foreground = GetForegroundWindow();
                ProbeBackgroundDesktop owner = ProbeBackgroundDesktop.Start(executable,
                    "child \"" + receipt + "\" " + mode, directory);
                Process child = owner.Process;
                try
                {
                    DateTime deadline = DateTime.UtcNow.AddSeconds(10);
                    while (!File.Exists(receipt) && !child.HasExited && DateTime.UtcNow < deadline) Thread.Sleep(50);
                    Require(File.Exists(receipt), "Private desktop child did not produce a frame");
                    string[] evidence = File.ReadAllLines(receipt);
                    Require(evidence[0] == owner.DesktopName && input == InputName(), "Desktop identity changed");
                    Require(int.Parse(evidence[1]) > 0 && long.Parse(evidence[2]) != 0, "Fixture window missing");
                    if (foreground != GetForegroundWindow()) foregroundChanges++;
                    if (mode == "exit") Require(child.WaitForExit(10000) && child.ExitCode == 0, "Normal exit failed");
                    else Require(!child.HasExited, "Held child exited before cleanup");
                }
                finally { owner.Dispose(); }
                Require(child.WaitForExit(10000), "Job did not terminate held child");
                owner.Dispose();
                child.Dispose();
            }
            Console.WriteLine("PASS private-desktop window/frames/normal-exit/job-cleanup/idempotent-dispose");
            Console.WriteLine("foregroundChangesObserved=" + foregroundChanges + " (user activity is not attributed to the fixture)");
            Console.WriteLine("nativeUnityExecution=false; inputDesktopUnchanged=true");
            return 0;
        }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }
}
