using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;

// One-way UDP fault injector for the four-player soak (plan 11.3.2/11.3.3):
// independent one-way latency, jitter, loss and duplicate injection.  The
// adversarial review (2026-09-11) found the old proxy could not produce
// duplicate datagrams at all, so the weak-network tiers never exercised the
// protocol's de-duplication paths.
//
// Arguments: hostPort basePort latencyMs jitterMs lossPercent duplicatePercent outputDir
// The duplicate copy is scheduled as an independent pending datagram with its
// own jitter draw, so it can legitimately arrive before or after the original.
internal static class UdpFaultProxy
{
    private sealed class Pending
    {
        public int lane;
        public byte[] packet;
        public IPEndPoint target;
        public long due;
    }

    private static int Main(string[] args)
    {
        if (args.Length != 7) return 2;
        int hostPort = int.Parse(args[0], CultureInfo.InvariantCulture);
        int basePort = int.Parse(args[1], CultureInfo.InvariantCulture);
        // 每条 lane（= 每个客户端）可以有自己的延迟/抖动：`0,50,120,250` 这样的逗号列表；
        // 给单值就是三条 lane 同值（旧行为）。用户 2026-09-23 的要求：**一局内测不同延迟**
        // （A=主机不受代理影响，B/C/D 各一条 lane）。
        int[] latencies = ParseLaneValues(args[2], 3);
        int[] jitters = ParseLaneValues(args[3], 3);
        int loss = int.Parse(args[4], CultureInfo.InvariantCulture);
        int duplicate = int.Parse(args[5], CultureInfo.InvariantCulture);
        string output = Path.GetFullPath(args[6]);
        UdpClient[] sockets = new UdpClient[3];
        IPEndPoint[] clients = new IPEndPoint[3];
        IPEndPoint host = new IPEndPoint(IPAddress.Loopback, hostPort);
        List<Pending> pending = new List<Pending>();
        long[] forwarded = new long[3];
        long[] dropped = new long[3];
        long[] duplicated = new long[3];
        long[] reordered = new long[3];
        long[] unreachableNotices = new long[3];
        Random random = new Random(438270);
        try
        {
            for (int lane = 0; lane < sockets.Length; lane++)
                sockets[lane] = new UdpClient(new IPEndPoint(IPAddress.Loopback, basePort + lane));
            File.WriteAllText(Path.Combine(output, "proxy-ready.ok"), "UDP proxy ready");
            while (!File.Exists(Path.Combine(output, "proxy-stop.ok")))
            {
                for (int lane = 0; lane < sockets.Length; lane++)
                    while (sockets[lane].Available > 0)
                    {
                        IPEndPoint origin = new IPEndPoint(IPAddress.Any, 0);
                        byte[] packet;
                        try { packet = sockets[lane].Receive(ref origin); }
                        catch (SocketException error)
                        {
                            // Windows reports ICMP port-unreachable when a test client is deliberately terminated.
                            if (error.SocketErrorCode != SocketError.ConnectionReset
                                && error.SocketErrorCode != SocketError.ConnectionRefused) throw;
                            unreachableNotices[lane]++;
                            continue;
                        }
                        IPEndPoint target;
                        if (origin.Equals(host)) target = clients[lane];
                        else
                        {
                            if (!IPAddress.IsLoopback(origin.Address)) continue;
                            clients[lane] = origin;
                            target = host;
                        }
                        if (target == null) continue;
                        if (loss > 0 && random.Next(100) < loss) { dropped[lane]++; continue; }
                        long firstDue = DateTime.UtcNow.AddMilliseconds(Delay(random, latencies[lane], jitters[lane])).Ticks;
                        pending.Add(new Pending { lane = lane, packet = packet, target = target, due = firstDue });
                        forwarded[lane]++;
                        if (duplicate > 0 && random.Next(100) < duplicate)
                        {
                            // Independent draw: the copy may overtake the original,
                            // which is exactly the reordering the protocol has to
                            // survive.
                            long secondDue = DateTime.UtcNow.AddMilliseconds(Delay(random, latencies[lane], jitters[lane])).Ticks;
                            if (secondDue < firstDue) reordered[lane]++;
                            pending.Add(new Pending { lane = lane, packet = packet, target = target, due = secondDue });
                            duplicated[lane]++;
                        }
                    }
                long now = DateTime.UtcNow.Ticks;
                for (int i = 0; i < pending.Count;)
                {
                    Pending item = pending[i];
                    if (item.due > now) { i++; continue; }
                    sockets[item.lane].Send(item.packet, item.packet.Length, item.target);
                    pending.RemoveAt(i);
                }
                Thread.Sleep(2);
            }
            return 0;
        }
        catch (Exception error)
        {
            File.WriteAllText(Path.Combine(output, "proxy-error.log"), error.ToString());
            return 1;
        }
        finally
        {
            using (StreamWriter report = new StreamWriter(Path.Combine(output, "proxy-statistics.tsv")))
            {
                report.WriteLine("lane\toneWayLatencyMs\tjitterMs\tlossPercent\tduplicatePercent\tforwarded\tdropped\tduplicated\treordered\tunreachableNotices");
                for (int lane = 0; lane < sockets.Length; lane++)
                {
                    report.WriteLine((char)('B' + lane) + "\t" + latencies[lane] + "\t" + jitters[lane]
                        + "\t" + loss + "\t" + duplicate + "\t" + forwarded[lane] + "\t" + dropped[lane]
                        + "\t" + duplicated[lane] + "\t" + reordered[lane] + "\t" + unreachableNotices[lane]);
                    if (sockets[lane] != null) sockets[lane].Close();
                }
            }
        }
    }

    private static int[] ParseLaneValues(string text, int lanes)
    {
        string[] parts = text.Split(',');
        int[] values = new int[lanes];
        for (int i = 0; i < lanes; i++)
        {
            // 单值 ⇒ 三条 lane 同值；列表短于 lane 数 ⇒ 末值补齐（`0,50` 等价于 `0,50,50`）。
            string part = parts.Length == 1 ? parts[0] : (i < parts.Length ? parts[i] : parts[parts.Length - 1]);
            values[i] = int.Parse(part.Trim(), CultureInfo.InvariantCulture);
        }
        return values;
    }

    private static int Delay(Random random, int latency, int jitter)
    {
        if (latency <= 0 && jitter <= 0) return 0;
        int spread = jitter > 0 ? jitter : 0;
        if (spread <= 0) return latency;
        return latency + random.Next(-spread, spread + 1);
    }
}
