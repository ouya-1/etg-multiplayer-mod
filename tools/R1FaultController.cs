using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

// File coordination is deliberately outside the impaired UDP path.
public sealed class R1FaultController : IDisposable
{
    private readonly string control;
    private readonly List<R1UdpFaultProxy> links;
    private readonly StreamWriter log;
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly HashSet<string> handled = new HashSet<string>(StringComparer.Ordinal);
    private string stage;
    private string draining;
    private double drainDeadline;
    private int incompleteAtArm;
    private bool disposed;

    public R1FaultController(string runDirectory, R1UdpFaultProxy[] proxies)
    {
        control = Path.Combine(Path.GetFullPath(runDirectory), "control");
        Directory.CreateDirectory(control);
        links = new List<R1UdpFaultProxy>(proxies);
        log = new StreamWriter(new FileStream(Path.Combine(control, "commands.tsv"),
            FileMode.CreateNew, FileAccess.Write, FileShare.Read), new UTF8Encoding(false));
        log.WriteLine("utc\tmonotonicMs\trequest\tstage\tresult");
        log.Flush();
    }

    public void Service()
    {
        if (disposed) throw new ObjectDisposedException("R1FaultController");
        foreach (R1UdpFaultProxy proxy in links)
            if (proxy.Failure.Length != 0) throw new IOException(proxy.Failure);
        if (draining != null)
        {
            bool empty = true;
            foreach (R1UdpFaultProxy proxy in links) empty &= proxy.Pending == 0;
            if (!empty && clock.Elapsed.TotalMilliseconds < drainDeadline) return;
            int incomplete = 0;
            foreach (R1UdpFaultProxy proxy in links) incomplete += proxy.IncompleteWindows;
            bool valid = empty && incomplete == incompleteAtArm;
            Complete(draining, valid ? "OK" : "INVALID pending packets or incomplete explicit reorder at quiesce");
            draining = null;
            if (!valid) throw new InvalidOperationException("Fault quiescence incomplete");
        }
        string[] requests = Directory.GetFiles(control, "*.request", SearchOption.TopDirectoryOnly);
        Array.Sort(requests, StringComparer.Ordinal);
        foreach (string path in requests)
        {
            if (handled.Contains(path)) continue;
            string[] parts = File.ReadAllText(path).TrimEnd('\r', '\n').Replace("\r\n", "\n").Split('\n');
            try
            {
                if (parts.Length != 3 || !Regex.IsMatch(parts[1], @"^[A-Za-z0-9._/-]+$")
                    || parts[1].Contains("..") || parts[1].StartsWith("/", StringComparison.Ordinal))
                    throw new InvalidDataException("Invalid control request body");
                string expected = parts[1].Replace('/', '_') + "-" + parts[0] + ".request";
                if (Path.GetFileName(path) != expected)
                    throw new InvalidDataException("Request filename does not match its case key");
                bool enabled;
                if (!bool.TryParse(parts[2], out enabled)) throw new InvalidDataException("Invalid enabled flag");
                if (parts[0] == "arm")
                {
                    if (stage != null) throw new InvalidOperationException("Previous case was not cancelled");
                    incompleteAtArm = 0;
                    foreach (R1UdpFaultProxy proxy in links) incompleteAtArm += proxy.IncompleteWindows;
                    foreach (R1UdpFaultProxy proxy in links) proxy.Arm(parts[1], enabled);
                    stage = parts[1];
                }
                else
                {
                    // A failed Prepare may still send cancel before the first arm.
                    if (stage != parts[1] && !(stage == null && (parts[0] == "cancel" || parts[0] == "quiesce")))
                        throw new InvalidOperationException("Command is for a different active case");
                    if (parts[0] == "quiesce")
                    {
                        foreach (R1UdpFaultProxy proxy in links) proxy.Quiesce();
                        draining = path;
                        drainDeadline = clock.Elapsed.TotalMilliseconds + 5000;
                        handled.Add(path);
                        return;
                    }
                    if (parts[0] == "cancel")
                    {
                        foreach (R1UdpFaultProxy proxy in links) proxy.Cancel();
                        stage = null;
                    }
                    else if (parts[0].StartsWith("outage-", StringComparison.Ordinal))
                    {
                        int duration;
                        if (!int.TryParse(parts[0].Substring(7), NumberStyles.None,
                            CultureInfo.InvariantCulture, out duration) || duration < 1 || duration > 12000)
                            throw new InvalidDataException("Outage must be 1..12000 milliseconds");
                        foreach (R1UdpFaultProxy proxy in links) proxy.Outage(duration);
                    }
                    else throw new InvalidDataException("Unknown fault command " + parts[0]);
                }
                Complete(path, "OK");
            }
            catch (Exception error)
            {
                Complete(path, "INVALID " + error.Message.Replace('\n', ' ').Replace('\r', ' '));
                throw;
            }
        }
    }

    private void Complete(string request, string result)
    {
        handled.Add(request);
        string response = Path.ChangeExtension(request, ".response");
        R1Evidence.WriteOnce(response, result + "\n" + (stage ?? "") + "\n");
        log.WriteLine(DateTime.UtcNow.ToString("O") + "\t"
            + clock.Elapsed.TotalMilliseconds.ToString("F3", CultureInfo.InvariantCulture) + "\t"
            + Path.GetFileName(request) + "\t" + (stage ?? "") + "\t" + result);
        log.Flush();
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        foreach (R1UdpFaultProxy proxy in links) proxy.Cancel();
        log.Dispose();
    }
}
