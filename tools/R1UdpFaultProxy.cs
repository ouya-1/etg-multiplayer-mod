using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

// One real loopback link per client. The coordination channel is run-scoped
// files and never travels over either of these gameplay sockets.
public sealed class R1UdpFaultProxy : IDisposable
{
    private readonly object gate = new object();
    private readonly Socket front;
    private readonly Socket back;
    private readonly IPEndPoint host;
    private IPEndPoint client;
    private readonly string role;
    private readonly R1FaultScheduler scheduler;
    private readonly StreamWriter trace;
    private readonly BinaryWriter packets;
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly Thread worker;
    private volatile bool stopping;
    private bool disposed;
    private string failure = "";
    private long delivered;
    private long traceOrdinal;
    public int ListenPort { get { return ((IPEndPoint)front.LocalEndPoint).Port; } }
    public int HostFacingPort { get { return ((IPEndPoint)back.LocalEndPoint).Port; } }
    public string Failure { get { lock (gate) return failure; } }
    public long Delivered { get { lock (gate) return delivered; } }
    public int Pending { get { lock (gate) return scheduler.PendingCount; } }
    public int Drops { get { lock (gate) return scheduler.Drops; } }
    public int Duplicates { get { lock (gate) return scheduler.Duplicates; } }
    public int Cancelled { get { lock (gate) return scheduler.Cancelled; } }
    public int ReorderWindows { get { lock (gate) return scheduler.ExplicitWindows; } }
    public int IncompleteWindows { get { lock (gate) return scheduler.IncompleteWindows; } }

    public R1UdpFaultProxy(string participant, int frontPort, int backPort, int hostPort,
        int clientPort, R1FaultPlan plan, int seed, string output)
        : this(participant, frontPort, backPort, hostPort, clientPort, plan, seed, output, true)
    {
    }

    public R1UdpFaultProxy(string participant, int frontPort, int backPort, int hostPort,
        int clientPort, R1FaultPlan plan, int seed, string output, bool capturePackets)
    {
        if (participant != "B" && participant != "C" && participant != "D")
            throw new ArgumentException("Proxy belongs to a client role");
        role = participant;
        Directory.CreateDirectory(output);
        Socket f = null, b = null;
        StreamWriter t = null;
        BinaryWriter p = null;
        try
        {
            f = Bind(frontPort); b = Bind(backPort);
            t = new StreamWriter(new FileStream(Path.Combine(output, role + "-delivery.tsv"),
                FileMode.CreateNew, FileAccess.Write, FileShare.Read), new UTF8Encoding(false), 65536);
            if (capturePackets)
                p = new BinaryWriter(new FileStream(Path.Combine(output, role + "-packets.bin"),
                    FileMode.CreateNew, FileAccess.Write, FileShare.Read));
            front = f; back = b; trace = t; packets = p;
            host = new IPEndPoint(IPAddress.Loopback, hostPort);
            if (clientPort > 0) client = new IPEndPoint(IPAddress.Loopback, clientPort);
            scheduler = new R1FaultScheduler(plan, seed);
            trace.WriteLine("traceOrdinal\tmonotonicMs\tsourceTicks\tacceptedMs\tstage\trole\tdirection\taction\tinputOrdinal\tstreamOrdinal\tscheduleOrdinal\tdeliveryOrdinal\tmessage\tepoch\tfloor\tidentity\tbytes\tdueMs\treason\tparsed\tprotocol\tparseError");
            scheduler.Trace = Record;
            worker = new Thread(Loop);
            worker.IsBackground = true;
            worker.Name = "R1-UDP-" + role;
            worker.Start();
        }
        catch
        {
            try { CloseResources(f, b, t, p); } catch { }
            throw;
        }
    }

    private static void CloseResources(params IDisposable[] resources)
    {
        Exception first = null;
        foreach (IDisposable resource in resources)
        {
            if (resource == null) continue;
            try { resource.Dispose(); }
            catch (Exception error) { if (first == null) first = error; }
        }
        if (first != null) throw first;
    }

    private static Socket Bind(int port)
    {
        Socket socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        try
        {
            socket.ExclusiveAddressUse = true;
            socket.Bind(new IPEndPoint(IPAddress.Loopback, port));
            // Windows reports a closed peer's UDP port as a connection reset
            // on the next ReceiveFrom. It is not a broken proxy connection.
            if (Environment.OSVersion.Platform == PlatformID.Win32NT)
                socket.IOControl(unchecked((int)0x9800000C), new byte[] { 0, 0, 0, 0 }, null);
            socket.Blocking = false;
            return socket;
        }
        catch { socket.Close(); throw; }
    }
    public void Arm(string stage, bool enabled)
    {
        lock (gate)
        {
            ThrowIfFailed();
            scheduler.Arm(stage, enabled, clock.Elapsed.TotalMilliseconds);
        }
    }
    public void Quiesce()
    {
        lock (gate) { ThrowIfFailed(); scheduler.Quiesce(); }
    }
    public void Outage(int milliseconds)
    {
        lock (gate) { ThrowIfFailed(); scheduler.Outage(milliseconds, clock.Elapsed.TotalMilliseconds); }
    }
    public void Cancel()
    {
        lock (gate) { scheduler.Cancel(); trace.Flush(); if (packets != null) packets.Flush(); }
    }
    private void ThrowIfFailed()
    {
        if (failure.Length != 0) throw new InvalidOperationException("UDP proxy " + role + ": " + failure);
    }
    private void Loop()
    {
        byte[] buffer = new byte[65535];
        double nextFlush = 0;
        try
        {
            while (!stopping)
            {
                lock (gate)
                {
                    Receive(front, "c2h", buffer);
                    Receive(back, "h2c", buffer);
                    double now = clock.Elapsed.TotalMilliseconds;
                    foreach (R1FaultScheduler.Delivery item in scheduler.Drain(now))
                    {
                        Socket socket = item.direction == "c2h" ? back : front;
                        IPEndPoint destination = item.direction == "c2h" ? host : client;
                        if (destination == null) throw new InvalidOperationException("No client endpoint");
                        int sent = socket.SendTo(item.packet, destination);
                        if (sent != item.packet.Length) throw new IOException("Partial UDP send");
                        delivered++;
                        Record(item, "delivered");
                    }
                    if (now >= nextFlush) { trace.Flush(); if (packets != null) packets.Flush(); nextFlush = now + 500; }
                }
                Thread.Sleep(1);
            }
        }
        catch (Exception error)
        {
            lock (gate) failure = error.ToString();
        }
    }
    private void Receive(Socket socket, string direction, byte[] buffer)
    {
        // Bound work on each side so one noisy client cannot starve its ACKs.
        for (int i = 0; i < 128 && socket.Poll(0, SelectMode.SelectRead); i++)
        {
            EndPoint source = new IPEndPoint(IPAddress.Any, 0);
            int length = socket.ReceiveFrom(buffer, ref source);
            IPEndPoint endpoint = (IPEndPoint)source;
            if (!IPAddress.IsLoopback(endpoint.Address)) throw new IOException("Unexpected non-loopback sender");
            if (direction == "h2c" && !endpoint.Equals(host)) throw new IOException("Unexpected host endpoint");
            if (direction == "c2h")
            {
                if (client != null && !endpoint.Equals(client)) throw new IOException("Unexpected client endpoint");
                client = endpoint;
            }
            byte[] packet = new byte[length];
            Array.Copy(buffer, packet, length);
            scheduler.Accept(packet, role, direction, clock.Elapsed.TotalMilliseconds);
        }
    }
    private void Record(R1FaultScheduler.Delivery item, string action)
    {
        long sourceTicks = Stopwatch.GetTimestamp();
        double monotonicMs = clock.Elapsed.TotalMilliseconds;
        if (action == "received" && packets != null)
        {
            packets.Write(item.input);
            packets.Write(item.direction == "c2h" ? (byte)0 : (byte)1);
            packets.Write(item.packet.Length);
            packets.Write(item.packet);
        }
        R1PacketFacts facts = item.facts;
        trace.WriteLine(string.Join("\t", new string[] {
            (++traceOrdinal).ToString(), monotonicMs.ToString("F3", CultureInfo.InvariantCulture),
            sourceTicks.ToString(), item.acceptedMs.ToString("F3", CultureInfo.InvariantCulture),
            item.stage, role, item.direction, action, item.input.ToString(), item.streamOrdinal.ToString(),
            item.scheduleOrdinal.ToString(), action == "delivered" ? delivered.ToString() : "",
            facts.message.ToString("X2"), facts.epoch.ToString(), facts.floor.ToString(), facts.Identity,
            item.packet.Length.ToString(),
            item.due.ToString("F3", CultureInfo.InvariantCulture), item.reason,
            facts.parsed.ToString(), facts.protocol.ToString(), facts.error }));
    }
    public void Dispose()
    {
        if (disposed) return;
        stopping = true;
        if (!worker.Join(5000)) throw new InvalidOperationException("Proxy thread did not stop");
        lock (gate)
        {
            try { scheduler.Cancel(); }
            finally
            {
                try { CloseResources(trace, packets, front, back); }
                finally { disposed = true; }
            }
        }
    }
}
