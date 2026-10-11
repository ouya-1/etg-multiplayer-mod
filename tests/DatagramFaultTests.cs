using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Threading;

public static class DatagramFaultTests
{
    private static int checks;
    private static void Check(bool condition, string label)
    {
        if (!condition) throw new InvalidOperationException("FAIL: " + label);
        checks++;
    }
    private static R1FaultPlan Plan()
    { return new R1FaultPlan { id = "datagram-test", scope = "datagram", protocol = 0 }; }
    private static void Reject(Action action, string label)
    {
        bool refused = false;
        try { action(); } catch (ArgumentException) { refused = true; }
        Check(refused, label);
    }
    private static void Validation()
    {
        Plan().Validate();
        Check(new R1FaultPlan().scope == "gameplay", "legacy default preserved");
        Reject(delegate { R1FaultPlan p = Plan(); p.protocol = 104; p.Validate(); }, "raw protocol must be zero");
        Reject(delegate { R1FaultPlan p = Plan(); p.scope = "typo"; p.Validate(); }, "scope typo rejected");
        Reject(delegate { R1FaultPlan p = Plan(); p.scope = null; p.Validate(); }, "null scope rejected");
        Reject(delegate { R1FaultPlan p = Plan(); p.rules = null; p.Validate(); }, "null rules rejected");
        Reject(delegate { R1FaultPlan p = Plan(); p.rules = new[] {
            new R1FaultRule { message = 1, action = "drop" } }; p.Validate(); }, "raw directed rules rejected");
        Reject(delegate { R1FaultPlan p = Plan(); p.includeControlInOutage = false; p.Validate(); }, "raw control exemption rejected");
        Reject(delegate { R1FaultPlan p = Plan(); p.jitterMs = 1; p.Validate(); }, "negative effective latency rejected");
    }
    private static byte[][] Samples()
    {
        // Payloads are opaque here, including empty/control/future/malformed input.
        // The revision-104-shaped record is not claimed to be a current product builder.
        return new[] { new byte[0], new byte[] { 1 }, new byte[] { 69, 84, 71, 77, 0, 104, 0, 0 },
            R1FixtureContractTests.Packet(0x80, 1, true), new byte[] { 0xff, 0, 0xfe } };
    }
    private static void Scheduling()
    {
        R1FaultPlan p = Plan(); p.latencyMs = 80; p.duplicatePercent = 100;
        R1FaultScheduler s = new R1FaultScheduler(p, 83);
        s.Accept(new byte[] { 3 }, "B", "c2h", 0);
        Check(s.Drain(0).Count == 1, "disabled scope stays clean");
        s.Arm("fullrun", true, 10);
        byte[][] samples = Samples();
        for (int i = 0; i < samples.Length; i++) s.Accept(samples[i], "B", "c2h", 10);
        Check(s.Drain(89).Count == 0, "all datagrams delayed");
        List<R1FaultScheduler.Delivery> first = s.Drain(90);
        Check(first.Count == samples.Length, "all originals delivered");
        bool opaque = true, unchanged = true;
        for (int i = 0; i < first.Count; i++)
        {
            R1PacketFacts f = first[i].facts;
            opaque &= !f.parsed && !f.gameplay && !f.hasIdentity && f.message == -1 && f.protocol == 0
                && f.error == "not-decoded/datagram-scope";
            unchanged &= R1PacketFacts.Hash(first[i].packet) == R1PacketFacts.Hash(samples[i]);
        }
        Check(opaque, "raw metadata makes no decode claim");
        Check(unchanged, "payloads unmodified");
        Check(s.Drain(91).Count == 0 && s.Drain(92).Count == samples.Length
            && s.Duplicates == samples.Length, "all duplicates delayed two ms");
        byte[] original = { 7 };
        s.Accept(original, "B", "h2c", 100); original[0] = 8;
        Check(s.Drain(180)[0].packet[0] == 7, "queued payload owned");
        s.Cancel();
        Check(s.PendingCount == 0 && s.Drain(10000).Count == 0, "cancel discards queued copies");
        s.Arm("reset", true, 200); s.Quiesce();
        s.Accept(new byte[] { 4 }, "B", "h2c", 200);
        Check(s.Drain(200).Count == 1, "quiesce disables impairment");
        p = Plan(); p.lossPercent = 100; s = new R1FaultScheduler(p, 83); s.Arm("loss", true, 0);
        foreach (byte[] sample in samples) s.Accept(sample, "B", "h2c", 1);
        Check(s.Drops == samples.Length && s.PendingCount == 0, "all datagrams dropped");
        p = Plan(); p.outageMs = 50; s = new R1FaultScheduler(p, 83); s.Arm("outage", true, 0);
        s.Accept(new byte[0], "B", "c2h", 49); s.Accept(new byte[0], "B", "h2c", 49);
        s.Accept(new byte[0], "C", "h2c", 49); s.Accept(new byte[0], "B", "c2h", 50);
        Check(s.Drops == 2 && s.Drain(50).Count == 2, "outage role and end boundary");
        s.Outage(20, 60); s.Accept(new byte[0], "B", "h2c", 79); s.Accept(new byte[0], "B", "h2c", 80);
        Check(s.Drops == 3 && s.Drain(80).Count == 1, "manual outage boundary");
        p = Plan(); p.latencyMs = 1000; s = new R1FaultScheduler(p, 83); s.Arm("cap", true, 0);
        for (int i = 0; i < 8192; i++) s.Accept(new byte[0], "B", "c2h", 0);
        bool capped = false;
        try { s.Accept(new byte[0], "B", "c2h", 0); }
        catch (InvalidOperationException e) { capped = e.Message.Contains("8192"); }
        Check(capped && s.PendingCount == 8192, "raw queue bounded");
        s.Cancel();
    }
    private static string Seeded(int seed)
    {
        R1FaultPlan p = Plan(); p.latencyMs = 80; p.jitterMs = 30; p.lossPercent = 20; p.duplicatePercent = 10;
        R1FaultScheduler s = new R1FaultScheduler(p, seed);
        StringBuilder text = new StringBuilder();
        bool bounds = true;
        s.Trace = delegate(R1FaultScheduler.Delivery d, string action) {
            if (action != "scheduled" && action != "dropped") return;
            if (action == "scheduled") bounds &= d.due >= 50 && d.due <= 112;
            text.Append(d.role).Append(d.direction).Append(d.streamOrdinal).Append(action)
                .Append(d.due.ToString(CultureInfo.InvariantCulture)).Append(d.reason).Append('\n');
        };
        s.Arm("seed", true, 0);
        for (int i = 0; i < 256; i++)
            foreach (string role in new[] { "B", "C", "D" })
                foreach (string direction in new[] { "c2h", "h2c" })
                    s.Accept(new byte[] { (byte)i }, role, direction, 0);
        Check(bounds && s.Drops > 0 && s.Duplicates > 0, "seeded profile effective and bounded");
        return text.ToString();
    }
    private static byte[] Receive(UdpClient socket, out IPEndPoint source)
    {
        source = new IPEndPoint(IPAddress.Any, 0);
        return socket.Receive(ref source);
    }
    private static void Loopback(string output)
    {
        string directory = Path.Combine(output, "datagram-loopback");
        int frontPort, backPort;
        using (UdpClient host = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
        using (UdpClient client = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
        {
            host.Client.ReceiveTimeout = client.Client.ReceiveTimeout = 3000;
            R1FaultPlan p = Plan(); p.latencyMs = 80; p.duplicatePercent = 100;
            using (R1UdpFaultProxy proxy = new R1UdpFaultProxy("B", 0, 0,
                ((IPEndPoint)host.Client.LocalEndPoint).Port, ((IPEndPoint)client.Client.LocalEndPoint).Port,
                p, 83, directory))
            {
                frontPort = proxy.ListenPort; backPort = proxy.HostFacingPort;
                proxy.Arm("raw-loopback", true);
                byte[] bytes = { 69, 84, 71, 77, 0, 104, 0, 0 };
                IPEndPoint from;
                Stopwatch time = Stopwatch.StartNew();
                client.Send(bytes, bytes.Length, new IPEndPoint(IPAddress.Loopback, frontPort));
                byte[] got = Receive(host, out from);
                Check(time.Elapsed.TotalMilliseconds >= 70 && from.Port == backPort
                    && R1PacketFacts.Hash(got) == R1PacketFacts.Hash(bytes), "real c2h latency and payload");
                Check(R1PacketFacts.Hash(Receive(host, out from)) == R1PacketFacts.Hash(bytes), "real c2h duplicate");
                time.Restart();
                host.Send(bytes, bytes.Length, from);
                got = Receive(client, out from);
                Check(time.Elapsed.TotalMilliseconds >= 70 && from.Port == frontPort
                    && R1PacketFacts.Hash(got) == R1PacketFacts.Hash(bytes), "real h2c latency and payload");
                Check(R1PacketFacts.Hash(Receive(client, out from)) == R1PacketFacts.Hash(bytes), "real h2c duplicate");
                proxy.Outage(300);
                client.Send(bytes, bytes.Length, new IPEndPoint(IPAddress.Loopback, frontPort));
                Stopwatch wait = Stopwatch.StartNew();
                while (proxy.Drops == 0 && wait.ElapsedMilliseconds < 2000) Thread.Sleep(5);
                Check(proxy.Drops == 1 && !host.Client.Poll(20000, SelectMode.SelectRead), "real outage drop");
                Check(proxy.Failure.Length == 0 && proxy.Delivered == 4 && proxy.Duplicates == 2,
                    "real proxy totals and health");
                proxy.Quiesce();
            }
        }
        using (UdpClient front = new UdpClient(new IPEndPoint(IPAddress.Loopback, frontPort)))
        using (UdpClient back = new UdpClient(new IPEndPoint(IPAddress.Loopback, backPort)))
            Check(true, "both sockets released");
        string trace = File.ReadAllText(Path.Combine(directory, "B-delivery.tsv"));
        Check(trace.Contains("\tparsed\tprotocol\tparseError")
            && trace.Contains("\tFalse\t0\tnot-decoded/datagram-scope"), "trace declares opaque payloads");
        int records = 0;
        using (BinaryReader input = new BinaryReader(File.OpenRead(Path.Combine(directory, "B-packets.bin"))))
            while (input.BaseStream.Position < input.BaseStream.Length)
            {
                input.ReadInt64(); input.ReadByte(); int length = input.ReadInt32();
                Check(input.ReadBytes(length).Length == length, "binary packet complete"); records++;
            }
        Check(records == 3, "raw binary records each ingress once");
    }
    private static void BrokenLogCleanup(string output)
    {
        string directory = Path.Combine(output, "broken-log");
        R1UdpFaultProxy proxy = new R1UdpFaultProxy("B", 0, 0, 18177, 18178, Plan(), 83, directory);
        int front = proxy.ListenPort, back = proxy.HostFacingPort;
        bool failed = false;
        try
        {
            StreamWriter trace = (StreamWriter)typeof(R1UdpFaultProxy).GetField("trace",
                BindingFlags.Instance | BindingFlags.NonPublic).GetValue(proxy);
            trace.BaseStream.Dispose();
            try { proxy.Dispose(); }
            catch (ObjectDisposedException) { failed = true; }
            Check(failed, "broken log disposal reports failure");
            using (UdpClient a = new UdpClient(new IPEndPoint(IPAddress.Loopback, front)))
            using (UdpClient b = new UdpClient(new IPEndPoint(IPAddress.Loopback, back)))
                Check(true, "broken log still releases both sockets");
            using (FileStream file = new FileStream(Path.Combine(directory, "B-packets.bin"),
                FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                Check(true, "broken log still releases binary writer");
        }
        finally { proxy.Dispose(); }
    }
    public static int Main(string[] args)
    {
        try
        {
            Validation(); Scheduling();
            string a = Seeded(83), b = Seeded(83), c = Seeded(84);
            Check(a == b && a != c, "seed replay deterministic");
            if (args.Length > 0)
            {
                Loopback(args[0]);
                BrokenLogCleanup(args[0]);
                Check(R1FixtureContractTests.Run(args[0], args[1]) == 0, "legacy contracts");
            }
            Console.WriteLine("PASS datagram checks=" + checks);
            return 0;
        }
        catch (Exception error) { Console.WriteLine(error.ToString()); return 1; }
    }
}
