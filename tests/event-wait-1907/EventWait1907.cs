using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;

namespace EtgMultiplayer
{
    // Controlled adapter workload, not the gameplay producer/dispatcher or message batching.
    internal static class EventWait1907
    {
        const int Warmup = 4, Rounds = Warmup + 32, PeriodMs = 600, TimeoutMs = 500;
        const byte Shot = 0x77, Event = 0x21;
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

        internal static void Run(bool sender, ITransport t, PeerHandle peer, Guid run, bool bufferShot,
            Action pump, TextWriter log, bool commonClock)
        {
            TransportSendPolicy eventPolicy = Policy(Event), shotPolicy = Policy(Shot);
            if (bufferShot) shotPolicy.Delivery = DeliveryKind.Reliable; // only the test shots, never Event or receipt
            // Test-only receipt: run ID / seq / number of distinct shots observed before Event / receiver-local tick.
            byte[] receipt = new byte[32]; run.ToByteArray().CopyTo(receipt, 0);
            string backend = commonClock ? "udp" : (t.GetType().Name == "SteamP2PTransport" ? "legacy" : "sockets");
            if (sender) log.WriteLine("backend,shot_delivery,burst,phase,pair,seq,arm,frequency_hz,due_tick,ready_tick,dispatch_tick,accepted_tick,receiver_tick,receipt_tick,lateness_us,ready_dispatch_us,ready_accepted_us,ready_observed_us,ready_receipt_us,shots_before_event");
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
                        long accepted = Now(), returned;
                        ReceivedPacket ack = Read(t, peer, pump, Math.Min(stop, ready + Ticks(TimeoutMs)), out returned);
                        int at = ack.offset;
                        if (ack.count != receipt.Length || EnvelopeCodec.ReadGuid(ack.buffer, at) != run
                            || BitConverter.ToInt32(ack.buffer, at + 16) != seq || ack.buffer[at + 20] > count)
                            throw new InvalidDataException("Wrong receipt/run/sequence.");
                        long rx = BitConverter.ToInt64(ack.buffer, at + 24);
                        log.WriteLine(string.Join(",", new object[] { backend, shotPolicy.Delivery, burst, round <= Warmup ? "warmup" : "sample", (round - 1) / 2 + 1,
                            seq, count != 0 ? "load" : "baseline", Stopwatch.Frequency, due, ready, dispatch, accepted, rx, returned,
                            Us(ready-due), Us(dispatch-ready), Us(accepted-ready), commonClock ? Us(rx-ready) : "",
                            Us(returned-ready), ack.buffer[at+20] }));
                        due = ready + Ticks(PeriodMs); // no catch-up bursts or overlap; record actual wakeup jitter
                    }
                    else
                    {
                        long eventSeen = 0; int mask = 0, beforeEvent = 0;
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
                                mask |= 1 << index;
                                if (eventSeen == 0) beforeEvent++;
                            }
                            else if (op == Event && env.InnerLength == 24 && index == 0 && eventSeen == 0) eventSeen = seen;
                            else throw new InvalidDataException("Unexpected/duplicate opcode, length or sequence.");
                        }
                        BitConverter.GetBytes(seq).CopyTo(receipt, 16); receipt[20] = (byte)beforeEvent;
                        BitConverter.GetBytes(eventSeen).CopyTo(receipt, 24);
                        Send(t, peer, eventPolicy, receipt); // after entire arm; never ACK missing load, even if UDP reordered
                    }
                }
                catch (Exception ex) { throw new IOException("Round " + seq + " " + (count != 0 ? "load" : "baseline")
                    + (sender ? " sender: " : " receiver: ") + ex.Message, ex); }
            }
        }
    }
}
