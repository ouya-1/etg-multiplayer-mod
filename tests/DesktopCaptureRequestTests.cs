using System;
using System.IO;
using System.Runtime.Serialization.Json;
using System.Threading;

internal static class DesktopCaptureRequestTests
{
    private static int checks;
    private static ProbeDesktopCapture.Request Valid()
    {
        return new ProbeDesktopCapture.Request { Schema = 1, Sequence = 1, Frame = 20,
            Name = "floor1.png", RequestedUtc = "2026-10-01T00:00:00Z" };
    }
    private static void Reject(Action<ProbeDesktopCapture.Request> change)
    {
        ProbeDesktopCapture.Request request = Valid();
        change(request);
        try { ProbeDesktopCapture.ValidateRequest(request, "000001.json"); }
        catch (Exception) { checks++; return; }
        throw new InvalidOperationException("Invalid capture request accepted");
    }
    private static void SequenceCase(int sequence, bool accepted)
    {
        ProbeDesktopCapture.Request request = Valid();
        request.Sequence = sequence;
        bool valid = true;
        try { ProbeDesktopCapture.ValidateRequest(request, sequence.ToString("D6") + ".json"); }
        catch (InvalidOperationException) { valid = false; }
        if (valid != accepted)
            throw new InvalidOperationException("Capture sequence contract: " + sequence);
        checks++;
    }
    private static ProbeDesktopCapture.Rect Rectangle(int x, int y, int width, int height)
    {
        return new ProbeDesktopCapture.Rect { Left = x, Top = y, Right = x + width, Bottom = y + height };
    }
    private static void MonitorCase(string name, ProbeDesktopCapture.Rect client,
        ProbeDesktopCapture.Rect monitor, bool expected)
    {
        if (ProbeDesktopCapture.ClientFitsMonitor(client, monitor) != expected)
            throw new InvalidOperationException("Capture monitor geometry: " + name);
        checks++;
    }
    public static int Main(string[] args)
    {
        try { return Run(args); }
        catch (Exception error) { Console.Error.WriteLine("FAIL " + error); return 1; }
    }
    private static int Run(string[] args)
    {
        if (args.Length == 2 && args[0] == "recorded-request")
        {
            using (FileStream stream = File.OpenRead(args[1]))
            {
                ProbeDesktopCapture.Request request = (ProbeDesktopCapture.Request)
                    new DataContractJsonSerializer(typeof(ProbeDesktopCapture.Request)).ReadObject(stream);
                ProbeDesktopCapture.ValidateRequest(request, args[1]);
                Console.WriteLine("RECORDED_CAPTURE_REQUEST sequence=" + request.Sequence + " PASS");
            }
            return 0;
        }
        if (args.Length == 1)
        {
            if (args[0] == "watch-timeout")
            {
                ProbeDesktopCapture.Watch(() => true, () => Thread.Sleep(6000), false);
                throw new InvalidOperationException("Capture watchdog did not stop the blocked batch");
            }
            if (args[0] == "watch-cancelled")
            {
                ProbeDesktopCapture.Watch(() => true, () => Thread.Sleep(20), false);
                Thread.Sleep(2300);
                return 0;
            }
            if (args[0] == "watch-native-phase")
            {
                ProbeDesktopCapture.Watch(() => true,
                    () => ProbeDesktopCapture.CaptureWindow(IntPtr.Zero, "not-a-file"), false,
                    ProbeDesktopCapture.CaptureDiagnostic);
                throw new InvalidOperationException("Native capture watchdog did not exit");
            }
            if (args[0] == "watch-diagnostic-error")
            {
                ProbeDesktopCapture.Watch(() => true, () => Thread.Sleep(6000), false,
                    () => { throw new ArgumentException("diagnostic failure"); });
                throw new InvalidOperationException("Diagnostic failure disabled watchdog");
            }
            throw new ArgumentException("Unknown test mode");
        }
        ProbeDesktopCapture.ValidateRequest(Valid(), "000001.json"); checks++;
        Reject(r => r.Name = "../private.png");
        Reject(r => r.Name = "C:\\private.png");
        Reject(r => r.Name = "private.png:stream");
        Reject(r => r.Name = "private\n.png");
        Reject(r => r.Name = "");
        Reject(r => r.Schema = 2);
        Reject(r => r.Sequence = 0);
        SequenceCase(1000, true);
        SequenceCase(1001, true);
        SequenceCase(8200, true);
        SequenceCase(8201, false);
        SequenceCase(Int32.MaxValue, false);
        Reject(r => r.Sequence = 2);
        Reject(r => r.Frame = -1);
        Reject(r => r.RequestedUtc = "2026-10-01T00:00:00");
        Reject(r => r.RequestedUtc = "invalid");
        int batches = 0;
        ProbeDesktopCapture.Watch(() => false, () => batches++, true);
        if (batches != 0) throw new InvalidOperationException("Exited owner was captured"); checks++;
        ProbeDesktopCapture.Watch(() => true, () => batches++, false);
        if (batches != 1) throw new InvalidOperationException("One-shot capture repeated"); checks++;
        ProbeDesktopCapture.Watch(() => batches < 4, () => batches++, true);
        if (batches != 4) throw new InvalidOperationException("Watch did not stop with its owner"); checks++;
        try { ProbeDesktopCapture.Watch(() => true, () => { throw new ArgumentException("batch failure"); }, true); }
        catch (ArgumentException error) { if (error.Message != "batch failure") throw; checks++; }
        if (checks != 21) throw new InvalidOperationException("Capture batch failure was suppressed");
        if (ProbeDesktopCapture.CaptureDiagnostic() != "sequence=0 managedPhase=idle nativeLastEntered=NotEntered")
            throw new InvalidOperationException("Unstarted capture diagnostic is not explicit"); checks++;
        ProbeDesktopCapture.Rect primary = Rectangle(0, 0, 2560, 1440);
        ProbeDesktopCapture.Rect secondary = Rectangle(-2160, -672, 2160, 3840);
        MonitorCase("primary", Rectangle(10, 40, 960, 540), primary, true);
        MonitorCase("negative portrait origin", Rectangle(-2150, -632, 960, 540), secondary, true);
        MonitorCase("secondary second row", Rectangle(-2150, -36, 960, 540), secondary, true);
        MonitorCase("bottom right edge", Rectangle(-960, 2628, 960, 540), secondary, true);
        MonitorCase("off left one pixel", Rectangle(-2161, 0, 960, 540), secondary, false);
        MonitorCase("off top one pixel", Rectangle(-2000, -673, 960, 540), secondary, false);
        MonitorCase("off right one pixel", Rectangle(-959, 0, 960, 540), secondary, false);
        MonitorCase("off bottom one pixel", Rectangle(-2000, 2629, 960, 540), secondary, false);
        MonitorCase("wrong monitor", Rectangle(-2000, 0, 960, 540), primary, false);
        MonitorCase("desktop gap", Rectangle(2000, -600, 960, 540), primary, false);
        MonitorCase("zero monitor", Rectangle(0, 0, 960, 540), Rectangle(0, 0, 0, 0), false);
        MonitorCase("empty client", Rectangle(0, 0, 0, 540), primary, false);
        Console.WriteLine("DESKTOP_CAPTURE_REQUEST checks=" + checks + " failures=0");
        return 0;
    }
}
