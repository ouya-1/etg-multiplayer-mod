using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;

namespace EtgMultiplayer
{
    // Controlled adapter workload, not the gameplay producer/dispatcher or message batching.
    internal static partial class EventWait1907
    {
        const int Warmup = 4, Rounds = Warmup + 32, PeriodMs = 600, TimeoutMs = 500;
        const byte Shot = 0x77, Event = 0x21, EventEcho = 1, TailComplete = 2;
        static long Now() { return Stopwatch.GetTimestamp(); }
        static long Ticks(int ms) { return Stopwatch.Frequency * ms / 1000; }
        static string Us(long ticks) { return (ticks * 1e6 / Stopwatch.Frequency).ToString("F1", CultureInfo.InvariantCulture); }

        static TransportSendPolicy Policy(byte op)
        {
            TransportOpcodePolicy row;
            if (!EtgMultiplayerTransportPolicy.TryGet(op, out row) || row.Channel != ChannelId.Event
                || row.Delivery != DeliveryKind.ReliableNoNagle) throw new InvalidDataException("Event policy changed.");
            return new TransportSendPolicy { Channel = row.Channel, Delivery = row.Delivery };
        }

        static byte[] Frame(Guid run, byte op, int seq, int index)
        {
            // Uncompressed transport-shaped records only. No capture, enemy or projectile is replayed.
            byte[] inner = new byte[op == Shot ? 24 + 4 * 52 : 24];
            BitConverter.GetBytes(WireProtocol.Magic).CopyTo(inner, 0);
            inner[4] = op; inner[6] = (byte)(op == Shot ? 4 : 0); inner[7] = WireProtocol.Revision;
            BitConverter.GetBytes(seq * 16 + index).CopyTo(inner, 8); // unique even within the 12-shot burst
            return EnvelopeCodec.Write(inner, WireProtocol.ScopeOf(op), 1, 1, run, 1);
        }

        static void Send(ITransport t, PeerHandle peer, TransportSendPolicy policy, byte[] frame)
        {
            SendResult result = t.TrySend(peer, policy, frame, 0, frame.Length);
            if (result != SendResult.Sent) throw new IOException("TrySend: " + result); // no retry or substitution
        }

        static ReceivedPacket Read(ITransport t, PeerHandle peer, Action pump, long until, out long observed)
        {
            while (Now() < until)
            {
                pump();
                ReceivedPacket packet;
                ReceiveResult result = t.Receive(out packet);
                observed = Now(); // same boundary for all backends, NOT packet.receivedAt (SDK time on Sockets)
                if (observed >= until) break;
                if (result == ReceiveResult.Packet && !packet.synthetic && packet.peer.Equals(peer)) return packet;
                if (result != ReceiveResult.Empty) throw new IOException("Non-peer packet or Receive: " + result);
                Thread.Sleep(1);
            }
            throw new TimeoutException("No matching observation before deadline.");
        }

        // Echo and (only if Event was early) tail-complete can also return out of order on UDP.
        struct RoundReplies
        {
            internal long ReceiverEvent, EchoAt, CompleteAt;
            internal int ShotsBefore;
            internal bool Finished { get { return EchoAt != 0 && CompleteAt != 0; } }

            internal void Observe(ReceivedPacket ack, long atSender, Guid run, int seq, int count)
            {
                int at = ack.offset;
                if (ack.count != 32 || EnvelopeCodec.ReadGuid(ack.buffer, at) != run
                    || BitConverter.ToInt32(ack.buffer, at + 16) != seq) throw new InvalidDataException("Wrong receipt/run/sequence.");
                int shots = ack.buffer[at + 20], kind = ack.buffer[at + 21];
                if (kind == EventEcho && EchoAt == 0 && shots <= count)
                {
                    EchoAt = atSender; ReceiverEvent = BitConverter.ToInt64(ack.buffer, at + 24); ShotsBefore = shots;
                    if (shots == count) CompleteAt = atSender; // combined echo + full round, exactly one message
                }
                else if (kind == TailComplete && CompleteAt == 0 && shots == count) CompleteAt = atSender;
                else throw new InvalidDataException("Unexpected receipt kind, duplicate or shot count.");
            }
        }

        static void ReceiveRound(ITransport t, PeerHandle peer, Action pump, long stop, Guid run,
            int seq, int count, TransportSendPolicy eventPolicy)
        {
            byte[] reply = new byte[32]; run.ToByteArray().CopyTo(reply, 0); BitConverter.GetBytes(seq).CopyTo(reply, 16);
            int mask = 0, shots = 0; bool eventSeen = false;
            for (int n = 0; n <= count; n++)
            {
                long seen;
                ReceivedPacket p = Read(t, peer, pump, stop, out seen);
                WireEnvelope env; string error;
                if (p.offset != 0 || !EnvelopeCodec.TryRead(p.buffer, p.count, out env, out error)
                    || env.WireSessionId != run || env.InnerLength < 12) throw new InvalidDataException("Wrong frame/run.");
                int index = BitConverter.ToInt32(p.buffer, env.InnerOffset + 8) - seq * 16;
                byte op = p.buffer[env.InnerOffset + 4];
                if (op == Shot && env.InnerLength == 232 && index > 0 && index <= count && (mask & (1 << index)) == 0)
                {
                    mask |= 1 << index; shots++;
                    if (!eventSeen || shots != count) continue;
                    reply[21] = TailComplete;
                }
                else if (op == Event && env.InnerLength == 24 && index == 0 && !eventSeen)
                {
                    eventSeen = true; reply[21] = EventEcho;
                    BitConverter.GetBytes(seen).CopyTo(reply, 24); // only from the Event's own Receive
                }
                else throw new InvalidDataException("Unexpected/duplicate opcode, length or sequence.");
                reply[20] = (byte)shots;
                Send(t, peer, eventPolicy, reply); // echo now, BEFORE polling for any remaining shot
            }
        }

        internal static void Run(bool sender, ITransport t, PeerHandle peer, Guid run, bool bufferShot,
            Action pump, TextWriter log, bool commonClock)
        {
            TransportSendPolicy eventPolicy = Policy(Event), shotPolicy = Policy(Shot);
            if (bufferShot) shotPolicy.Delivery = DeliveryKind.Reliable; // only the test shots, never Event or receipts
            string backend = commonClock ? "udp" : (t.GetType().Name == "SteamP2PTransport" ? "legacy" : "sockets");
            if (sender) log.WriteLine("backend,shot_delivery,burst,phase,pair,seq,arm,frequency_hz,due_tick,ready_tick,dispatch_tick,accepted_tick,receiver_event_tick,event_echo_tick,complete_receipt_tick,lateness_us,ready_dispatch_us,ready_accepted_us,ready_observed_us,ready_event_echo_us,ready_complete_receipt_us,shots_before_event");
            long stop = Now() + Ticks(60000), due = Now();
            for (int seq = 1; seq <= 2 * Rounds; seq++)
            {
                int round = (seq - 1) % Rounds + 1, burst = seq <= Rounds ? 1 : 12; // product's per-flush send budget
                int count = round % 4 == 2 || round % 4 == 3 ? burst : 0; // adjacent AB, BA in EACH campaign
                try
                {
                    if (sender)
                    {
                        byte[] ev = Frame(run, Event, seq, 0);
                        byte[][] shots = new byte[burst][]; // same preparations in both arms, before ready
                        for (int i = 0; i < burst; i++) shots[i] = Frame(run, Shot, seq, i + 1);
                        while (Now() < due) { pump(); Thread.Sleep(1); }
                        long ready = Now(); // all buffers ready, no serialization or scheduled sleep in either arm
                        if (ready >= stop) throw new TimeoutException("Sender campaign deadline.");
                        for (int i = 0; i < count; i++) Send(t, peer, shotPolicy, shots[i]);
                        long dispatch = Now();
                        Send(t, peer, eventPolicy, ev);
                        long accepted = Now(), deadline = Math.Min(stop, ready + Ticks(TimeoutMs));
                        RoundReplies replies = new RoundReplies();
                        while (!replies.Finished)
                        {
                            long observed; ReceivedPacket ack = Read(t, peer, pump, deadline, out observed);
                            replies.Observe(ack, observed, run, seq, count);
                        }
                        log.WriteLine(string.Join(",", new object[] { backend, shotPolicy.Delivery, burst, round <= Warmup ? "warmup" : "sample", (round - 1) / 2 + 1,
                            seq, count != 0 ? "load" : "baseline", Stopwatch.Frequency, due, ready, dispatch, accepted, replies.ReceiverEvent, replies.EchoAt, replies.CompleteAt,
                            Us(ready-due), Us(dispatch-ready), Us(accepted-ready), commonClock ? Us(replies.ReceiverEvent-ready) : "",
                            Us(replies.EchoAt-ready), Us(replies.CompleteAt-ready), replies.ShotsBefore }));
                        due = ready + Ticks(PeriodMs); // no catch-up bursts or overlap; record actual wakeup jitter
                    }
                    else ReceiveRound(t, peer, pump, stop, run, seq, count, eventPolicy);
                }
                catch (Exception ex) { throw new IOException("Round " + seq + " " + (count != 0 ? "load" : "baseline")
                    + (sender ? " sender: " : " receiver: ") + ex.Message, ex); }
            }
        }
    }
}
