using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Threading;

// Desktop GDI capture never calls into the game's render thread or PrintWindow.
internal static class ProbeDesktopCapture
{
    // Thirty minutes at the bounded 4 Hz boss rate, plus the existing ordinary request budget.
    internal const int MaxRequests = 1800 * 4 + 1000;
    [DataContract] internal sealed class Launch
    {
        [DataMember(Name = "pid")] public int Pid;
        [DataMember(Name = "start")] public string Start;
        [DataMember(Name = "executable")] public string Executable;
        [DataMember(Name = "arguments")] public string[] Arguments;
    }
    [DataContract] internal sealed class Request
    {
        [DataMember(Name = "schema")] public int Schema;
        [DataMember(Name = "sequence")] public int Sequence;
        [DataMember(Name = "frame")] public int Frame;
        [DataMember(Name = "name")] public string Name;
        [DataMember(Name = "requestedUtc")] public string RequestedUtc;
    }
    [DataContract] internal sealed class Receipt
    {
        [DataMember] public string method = "desktop-gdi-client", image, capturedUtc;
        [DataMember] public int schema = 1, sequence, pid, width, height, left, top;
        [DataMember] public double requestAgeMs, durationMs;
        [DataMember] public bool unobscured = true;
    }
    [StructLayout(LayoutKind.Sequential)] internal struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct MonitorInfo
    {
        public int Size;
        public Rect Monitor, Work;
        public uint Flags;
    }
    [StructLayout(LayoutKind.Sequential)] private struct Point { public int X, Y; }
    [DllImport("user32.dll")] private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr value);
    [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr window, out Rect rect);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out Rect rect);
    [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr window, ref Point point);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint pid);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr window, uint command);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr window, uint attribute, out int value, int size);
    [DllImport("ProbeWindowCapture.dll", CharSet = CharSet.Unicode)]
    private static extern int CaptureClient(IntPtr window, string path, ref int phase);
    internal enum NativeCapturePhase
    {
        NotEntered = 0, ApartmentInit = 1, WindowValidation = 2, CaptureItem = 3,
        DeviceCreate = 4, FramePool = 5, SessionStart = 6, FrameWait = 7,
        SourceTexture = 8, StagingTexture = 9, Copy = 10, Map = 11, Encode = 12,
        FrameClose = 13, SessionClose = 14, PoolClose = 15, NativeRelease = 16,
        ApartmentUninit = 17, Complete = 18, Unmap = 19, ActivationFactory = 20
    }
    private static int nativePhase, captureSequence;
    private static volatile string managedPhase = "idle";

    internal static string CaptureDiagnostic()
    {
        return "sequence=" + Interlocked.CompareExchange(ref captureSequence, 0, 0)
            + " managedPhase=" + managedPhase + " nativeLastEntered="
            + (NativeCapturePhase)Interlocked.CompareExchange(ref nativePhase, 0, 0);
    }

    internal static int CaptureWindow(IntPtr window, string path)
    {
        Interlocked.Exchange(ref nativePhase, 0);
        managedPhase = "window-native";
        return CaptureClient(window, path, ref nativePhase);
    }

    private static T Read<T>(string path)
    {
        using (FileStream file = File.OpenRead(path))
            return (T)new DataContractJsonSerializer(typeof(T)).ReadObject(file);
    }
    internal static void ValidateRequest(Request request, string requestPath)
    {
        if (request.Schema != 1 || request.Sequence < 1 || request.Sequence > MaxRequests || request.Frame < 0
            || Path.GetFileName(requestPath) != request.Sequence.ToString("D6") + ".json"
            || String.IsNullOrEmpty(request.Name) || request.Name.Length > 100
            || !System.Text.RegularExpressions.Regex.IsMatch(request.Name, @"\A[a-zA-Z0-9_-]+\.png\z"))
            throw new InvalidOperationException("Invalid desktop capture request");
        DateTime stamp = DateTime.Parse(request.RequestedUtc, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
        if (stamp.Kind != DateTimeKind.Utc) throw new InvalidOperationException("Capture request requires UTC");
    }
    internal static void Watch(Func<bool> alive, Action batch, bool continuous, Func<string> diagnostic = null)
    {
        while (alive())
        {
            // A blocked native capture must terminate this owned helper even if the runner is busy.
            using (Timer deadline = new Timer(delegate {
                Console.Error.WriteLine("Desktop capture batch exceeded time bound");
                try
                {
                    if (diagnostic != null) Console.Error.WriteLine("CAPTURE_DIAGNOSTIC " + diagnostic());
                }
                catch (Exception error) { Console.Error.WriteLine("CAPTURE_DIAGNOSTIC_FAILED " + error.GetType().Name); }
                finally { Environment.Exit(1); }
            }, null, 2000, Timeout.Infinite))
                batch();
            if (!continuous) return;
            Thread.Sleep(50);
        }
    }
    internal static bool ClientFitsMonitor(Rect client, Rect monitor)
    {
        return client.Right > client.Left && client.Bottom > client.Top
            && monitor.Right > monitor.Left && monitor.Bottom > monitor.Top
            && client.Left >= monitor.Left && client.Top >= monitor.Top
            && client.Right <= monitor.Right && client.Bottom <= monitor.Bottom;
    }

    private static Rect VisibleClient(Process process, IntPtr window, bool checkOcclusion)
    {
        uint pid;
        GetWindowThreadProcessId(window, out pid);
        Rect client;
        Point point = new Point();
        if (process.HasExited || pid != process.Id || !IsWindowVisible(window) || IsIconic(window)
            || !GetClientRect(window, out client) || !ClientToScreen(window, ref point)
            || !((client.Right == 960 && client.Bottom == 540) || (client.Right == 800 && client.Bottom == 450
                && Environment.GetEnvironmentVariable("ETGM_PROBE_COMPACT_WINDOW") == "1")))
            throw new InvalidOperationException("Owned capture window unavailable");
        Rect screen = new Rect { Left = point.X, Top = point.Y, Right = point.X + client.Right, Bottom = point.Y + client.Bottom };
        // Require one real monitor to contain the whole client, not the primary's
        // origin nor the bounding rectangle of a virtual desktop with gaps.
        IntPtr monitor = MonitorFromWindow(window, 0);
        MonitorInfo info = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
        if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info)
            || !ClientFitsMonitor(screen, info.Monitor))
            throw new InvalidOperationException("Capture client outside active monitor");
        if (!checkOcclusion) return screen;
        // Conservatively reject every visible intersecting window above the client, even overlays.
        for (IntPtr above = GetWindow(window, 3); above != IntPtr.Zero; above = GetWindow(above, 3))
        {
            if (!IsWindowVisible(above) || IsIconic(above)) continue;
            int cloaked;
            if (DwmGetWindowAttribute(above, 14, out cloaked, sizeof(int)) != 0)
                throw new InvalidOperationException("Cannot verify capture occlusion");
            if (cloaked != 0) continue;
            Rect bounds;
            if (!GetWindowRect(above, out bounds)) throw new InvalidOperationException("Cannot read occluding window");
            if (bounds.Left < screen.Right && bounds.Right > screen.Left && bounds.Top < screen.Bottom && bounds.Bottom > screen.Top)
            {
                uint abovePid;
                GetWindowThreadProcessId(above, out abovePid);
                throw new InvalidOperationException("Owned capture window obscured aboveHwnd=" + above.ToInt64()
                    + " abovePid=" + abovePid + " aboveBounds=" + bounds.Left + "," + bounds.Top + "," + bounds.Right + "," + bounds.Bottom
                    + " clientBounds=" + screen.Left + "," + screen.Top + "," + screen.Right + "," + screen.Bottom);
            }
        }
        return screen;
    }
    public static int Main(string[] args)
    {
        try
        {
            if (args.Length < 1 || args.Length > 2 || (args.Length == 2 && args[1] != "--watch"))
                throw new ArgumentException("Expected owned runtime directory and optional --watch");
            bool continuous = args.Length == 2;
            string runtime = Path.GetFullPath(args[0]);
            if (!String.Equals(Path.GetFullPath(File.ReadAllText(Path.Combine(runtime, "generation-probe-owned.txt")).Trim()),
                Directory.GetParent(runtime).FullName, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Runtime ownership mismatch");
            Launch launch = Read<Launch>(Path.Combine(runtime, "launch.json"));
            int marker = Array.IndexOf(launch.Arguments, "-etgm-screenshot-capture");
            if (marker < 0 || marker + 1 >= launch.Arguments.Length
                || Array.LastIndexOf(launch.Arguments, "-etgm-screenshot-capture") != marker)
                throw new InvalidOperationException("Missing unique capture mode");
            string mode = launch.Arguments[marker + 1];
            if (mode != "desktop" && mode != "window") throw new InvalidOperationException("Unknown external capture mode");
            using (Process process = Process.GetProcessById(launch.Pid))
            {
                DateTime start = DateTime.Parse(launch.Start, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
                if (process.HasExited || process.StartTime.ToUniversalTime() != start.ToUniversalTime()
                    || !String.Equals(Path.GetFullPath(process.MainModule.FileName), Path.GetFullPath(launch.Executable),
                        StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Process ownership mismatch");
                IntPtr previous = SetThreadDpiAwarenessContext(new IntPtr(-4));
                if (previous == IntPtr.Zero) throw new InvalidOperationException("Cannot set physical pixel capture");
                try
                {
                    string captures = Path.Combine(runtime, "captures");
                    Directory.CreateDirectory(captures);
                    Watch(delegate { return !process.HasExited; }, delegate {
                        managedPhase = "scan-requests";
                        Interlocked.Exchange(ref captureSequence, 0);
                        Interlocked.Exchange(ref nativePhase, 0);
                        string requestDirectory = Path.Combine(runtime, "capture-requests");
                        if (!Directory.Exists(requestDirectory)) return;
                        string[] requests = Directory.GetFiles(requestDirectory, "*.json");
                        Array.Sort(requests, StringComparer.Ordinal);
                        foreach (string path in requests)
                        {
                            string receiptPath = Path.Combine(captures, Path.GetFileName(path));
                            if (File.Exists(receiptPath)) continue;
                            Request request = Read<Request>(path);
                            ValidateRequest(request, path);
                            Interlocked.Exchange(ref captureSequence, request.Sequence);
                            Interlocked.Exchange(ref nativePhase, 0);
                            managedPhase = "validate-before";
                            double age = (DateTime.UtcNow - DateTime.Parse(request.RequestedUtc, CultureInfo.InvariantCulture,
                                DateTimeStyles.RoundtripKind)).TotalMilliseconds;
                            if (age < 0 || age > 2000) throw new InvalidOperationException("Desktop capture request expired");
                            process.Refresh();
                            IntPtr window = process.MainWindowHandle;
                            Rect bounds = VisibleClient(process, window, mode == "desktop");
                            Stopwatch timer = Stopwatch.StartNew();
                            string image = request.Sequence.ToString("D6") + "-" + request.Name;
                            string imagePath = Path.Combine(captures, image);
                            if (File.Exists(imagePath)) throw new InvalidOperationException("Capture image already exists");
                            if (mode == "window")
                            {
                                Marshal.ThrowExceptionForHR(CaptureWindow(window, imagePath));
                            }
                            else using (Bitmap bitmap = new Bitmap(bounds.Right - bounds.Left, bounds.Bottom - bounds.Top, PixelFormat.Format24bppRgb))
                            {
                                managedPhase = "desktop-copy";
                                using (Graphics graphics = Graphics.FromImage(bitmap))
                                    graphics.CopyFromScreen(bounds.Left, bounds.Top, 0, 0, bitmap.Size, CopyPixelOperation.SourceCopy);
                                managedPhase = "desktop-encode";
                                using (FileStream file = new FileStream(imagePath, FileMode.CreateNew, FileAccess.Write))
                                    bitmap.Save(file, ImageFormat.Png);
                            }
                            managedPhase = "validate-after";
                            Rect after = VisibleClient(process, window, mode == "desktop");
                            if (after.Left != bounds.Left || after.Top != bounds.Top)
                                throw new InvalidOperationException("Capture window moved");
                            timer.Stop();
                            if (timer.ElapsedMilliseconds > 1000) throw new InvalidOperationException("Desktop capture exceeded time bound");
                            managedPhase = "capture-receipt";
                            Receipt receipt = new Receipt { sequence = request.Sequence, pid = launch.Pid,
                                method = mode == "window" ? "window-wgc-client" : "desktop-gdi-client", unobscured = mode == "desktop",
                                image = image,
                                capturedUtc = DateTime.UtcNow.ToString("o"), requestAgeMs = age,
                                durationMs = timer.Elapsed.TotalMilliseconds, width = bounds.Right - bounds.Left, height = bounds.Bottom - bounds.Top,
                                left = bounds.Left, top = bounds.Top };
                            // Retain the old diagnostic filename as well as every immutable numbered capture.
                            managedPhase = "publish-receipt";
                            File.Copy(imagePath, Path.Combine(runtime, request.Name), true);
                            using (FileStream file = new FileStream(receiptPath + ".tmp", FileMode.CreateNew, FileAccess.Write))
                                new DataContractJsonSerializer(typeof(Receipt)).WriteObject(file, receipt);
                            File.Move(receiptPath + ".tmp", receiptPath);
                            managedPhase = "request-complete";
                        }
                    }, continuous, CaptureDiagnostic);
                }
                finally { SetThreadDpiAwarenessContext(previous); }
            }
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.GetType().Name + ": " + ex.Message);
            Console.Error.WriteLine("CAPTURE_DIAGNOSTIC " + CaptureDiagnostic());
            return 1;
        }
    }
}
