using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;

// UdpTransport's time source is replaceable; no engine or Mono runtime is needed.
namespace UnityEngine { public static class Time { public static float realtimeSinceStartup { get { throw new NotSupportedException(); } } } }

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        static IPEndPoint Bind(UdpTransport t)
        {
            int port; SocketError error; string log;
            if (!t.TryBind(0, 1, out port, out error, out log)) throw new IOException(log);
            t.Clock = delegate { return (double)Stopwatch.GetTimestamp() / Stopwatch.Frequency; };
            return new IPEndPoint(IPAddress.Loopback, ((IPEndPoint)t.Client.Client.LocalEndPoint).Port);
        }

        public static int Main(string[] args)
        {
            if (args.Length != 0) { Console.Error.WriteLine("Loopback only; no arguments."); return 2; }
            try
            {
                foreach (string key in new[] { "ETGM_NET_LATENCY_MS", "ETGM_NET_JITTER_MS", "ETGM_NET_LOSS_PCT", "ETGM_NET_SEED" })
                    if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable(key))) throw new ArgumentException("Unset " + key + " for a no-impairment run.");
                using (UdpTransport a = new UdpTransport())
                using (UdpTransport b = new UdpTransport())
                {
                    IPEndPoint source = Bind(a), sink = Bind(b);
                    PeerHandle tx = a.HandleFor(sink), rx = b.HandleFor(source);
                    Guid run = Guid.NewGuid();
                    Action pump = delegate {};
                    Task receiver = Task.Factory.StartNew(delegate { EventWait1907.Run(false, b, rx, run, false, pump, TextWriter.Null, true); },
                        TaskCreationOptions.LongRunning);
                    // Surface a receiver-side failure rather than only reporting the sender's missing receipt.
                    Action checkReceiver = delegate { if (receiver.IsFaulted) receiver.GetAwaiter().GetResult(); };
                    EventWait1907.Run(true, a, tx, run, false, checkReceiver, Console.Out, true);
                    receiver.Wait();
                    Console.Error.WriteLine("UDP loopback complete: forward={0}/{1} receipt={2}/{3} (submitted/physically received).",
                        a.SendsSent, b.PhysicalReceives, b.SendsSent, a.PhysicalReceives);
                }
                return 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex.Message); return 1; }
        }
    }
}
