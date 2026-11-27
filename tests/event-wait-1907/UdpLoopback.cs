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
    internal static partial class EventWait1907
    {
        // One non-timing control: physically withhold the sole shot until the echo comes back.
        internal static void CheckEarlyEvent(ITransport a, PeerHandle tx, ITransport b, PeerHandle rx)
        {
            Guid run = Guid.NewGuid(); long stop = Now() + Ticks(2000);
            TransportSendPolicy policy = Policy(Event); Action pump = delegate {};
            Task receiver = Task.Factory.StartNew(delegate { ReceiveRound(b, rx, pump, stop, run, 1, 1, policy); }, TaskCreationOptions.LongRunning);
            Send(a, tx, policy, Frame(run, Event, 1, 0));
            long echoAt, completeAt;
            ReceivedPacket echo = Read(a, tx, pump, stop, out echoAt);
            RoundReplies r = new RoundReplies(); r.Observe(echo, echoAt, run, 1, 1);
            if (r.EchoAt != echoAt || r.ShotsBefore != 0 || r.Finished || receiver.IsCompleted)
                throw new InvalidDataException("Missing shot was not outstanding at Event echo.");
            long release = Now();
            Send(a, tx, Policy(Shot), Frame(run, Shot, 1, 1));
            ReceivedPacket done = Read(a, tx, pump, stop, out completeAt);
            r.Observe(done, completeAt, run, 1, 1); receiver.GetAwaiter().GetResult();
            if (!r.Finished || r.EchoAt != echoAt || r.CompleteAt != completeAt || r.ReceiverEvent > echoAt || completeAt < release)
                throw new InvalidDataException("Tail marker overwrote Event time or failed to complete the round.");
            // Replay just the two observed replies in reverse delivery order: a tail marker cannot replace an echo.
            RoundReplies reversed = new RoundReplies(); reversed.Observe(done, echoAt, run, 1, 1);
            if (reversed.Finished) throw new InvalidDataException("Tail marker alone completed round.");
            reversed.Observe(echo, completeAt, run, 1, 1);
            if (!reversed.Finished || reversed.EchoAt != completeAt) throw new InvalidDataException("Reordered echo was not timed at its own return.");
            Console.Error.WriteLine("UDP control: Event echo received with tail withheld; shot released, separate completion received. Not a timing sample.");
        }
    }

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
                    EventWait1907.CheckEarlyEvent(a, tx, b, rx);
                    long sentBefore = a.SendsSent, receivedBefore = b.PhysicalReceives;
                    long repliesBefore = b.SendsSent, returnedBefore = a.PhysicalReceives;
                    Guid run = Guid.NewGuid();
                    Action pump = delegate {};
                    Task receiver = Task.Factory.StartNew(delegate { EventWait1907.Run(false, b, rx, run, false, pump, TextWriter.Null, true); },
                        TaskCreationOptions.LongRunning);
                    // Surface a receiver-side failure rather than only reporting the sender's missing receipt.
                    Action checkReceiver = delegate { if (receiver.IsFaulted) receiver.GetAwaiter().GetResult(); };
                    EventWait1907.Run(true, a, tx, run, false, checkReceiver, Console.Out, true);
                    receiver.Wait();
                    Console.Error.WriteLine("UDP loopback complete: forward={0}/{1} receipt={2}/{3} (submitted/physically received).",
                        a.SendsSent - sentBefore, b.PhysicalReceives - receivedBefore, b.SendsSent - repliesBefore, a.PhysicalReceives - returnedBefore);
                }
                return 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex.Message); return 1; }
        }
    }
}
