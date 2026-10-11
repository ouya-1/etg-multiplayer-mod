using System;
using System.Collections.Generic;
using EtgMultiplayer;

public static partial class CannonbalrogSmokeTests
{
    static CannonbalrogSmokeSender SmokeSender(params int[] ids)
    {
        var sender = new CannonbalrogSmokeSender();
        var peers = new List<PeerHandle>();
        foreach (int id in ids) peers.Add(new PeerHandle { id = id });
        sender.SetPeers(peers);
        return sender;
    }
    static uint SmokeSequence(byte[] bytes) { return BitConverter.ToUInt32(bytes, 8); }
    static int SmokeChunk(byte[] bytes) { return bytes[14] | bytes[15] << 8; }
    static int SendSmoke(CannonbalrogSmokeSender sender, float now, int limit,
        Func<PeerHandle, byte[], SendResult> send)
    { return sender.Pump(now, SmokeRevision, limit, 1024 * 1024, send); }
    static void SmokeSenderCases()
    {
        var sender = SmokeSender(1);
        int baseBytes = sender.RetainedBytes;
        var source = SmokeFrame(7, 1, 5000);
        var expected = SmokePrepare(source);
        Check(expected.Chunks > 2 && sender.Queue(source, 1), "sender prepares multipart");
        Check(!sender.Queue(source, 1) && sender.Count == 1, "sender duplicate sequence");
        Check(sender.QueuedFrames == 1 && sender.QueuedEncodedBytes == expected.EncodedBytes
            && sender.PeakEncodedBytes == expected.EncodedBytes && sender.PeakChunks == expected.Chunks,
            "sender queue metrics count only owned encodings");
        source.Sequence = uint.MaxValue;
        Check(!sender.Queue(source, 1), "sender old sequence");
        source.Sequence = 0x80000001;
        Check(!sender.Queue(source, 1), "sender half range");
        source.Sequence = 0;
        Check(!sender.Queue(source, 1), "sender zero sequence");
        byte[] first = null;
        int calls = SendSmoke(sender, 1, 32, delegate(PeerHandle p, byte[] b)
        { first = b; return SendResult.WouldBlock; });
        Check(calls == 1 && sender.AcceptedDatagrams == 0, "sender backpressure no spin or advance");
        Check(sender.AcceptedBytes == 0 && sender.AdapterCompletedFlights == 0,
            "sender blocked not completed metrics");
        byte[] retry = null;
        calls = SendSmoke(sender, 1.01f, 32, delegate(PeerHandle p, byte[] b)
        { retry = b; return SendResult.NotConnected; });
        Check(calls == 1 && first != null && object.ReferenceEquals(first, retry) && SmokeChunk(retry) == 0,
            "sender retry owns same datagram");
        byte[] stillPending = null;
        SendSmoke(sender, 1.015f, 1, delegate(PeerHandle p, byte[] b) {
            stillPending = b; return SendResult.WouldBlock;
        });
        Check(first != null && object.ReferenceEquals(first, stillPending),
            "sender notconnected preserves retry");
        var replay = new CannonbalrogSmokeReplay();
        CannonbalrogSmokeCodec.Frame decoded = null;
        Func<PeerHandle, byte[], SendResult> deliver = delegate(PeerHandle p, byte[] b) {
            CannonbalrogSmokeCodec.Frame complete;
            if (replay.Receive(b, SmokeRevision, 1.02f, out complete)) decoded = complete;
            return SendResult.Sent;
        };
        source.Sequence = 2;
        source.Systems[0].Particles[0].Size = 7;
        Check(sender.Queue(source, 1.02f), "sender queue replaces only latest");
        var sequences = new List<uint>();
        bool canonicalOrder = true;
        int priorChunk = -1;
        uint priorSequence = 1;
        int totalChunks = expected.Chunks + SmokePrepare(source).Chunks;
        bool oldFrameExact = false;
        for (int i = 0; i < totalChunks + 1; i++)
            SendSmoke(sender, 1.02f, 1, delegate(PeerHandle p, byte[] b) {
                uint sequence = SmokeSequence(b);
                if (sequence != priorSequence) { priorSequence = sequence; priorChunk = -1; }
                canonicalOrder &= SmokeChunk(b) == priorChunk + 1;
                priorChunk = SmokeChunk(b);
                sequences.Add(sequence);
                SendResult result = deliver(p, b);
                if (decoded != null && decoded.Sequence == 1)
                {
                    CannonbalrogSmokeCodec.Frame old;
                    oldFrameExact = new CannonbalrogSmokeCodec().TryDecode(expected.Bytes, out old)
                        && Same(old, decoded);
                }
                return result;
            });
        bool contiguous = canonicalOrder && sequences.Count > expected.Chunks;
        for (int i = 0; i < Math.Min(expected.Chunks, sequences.Count); i++) contiguous &= sequences[i] == 1;
        Check(contiguous && decoded != null && decoded.Sequence == 2 && Same(source, decoded),
            "sender finishes pinned frame before latest");
        Check(oldFrameExact, "sender prepared frame owns sampler data");
        Check(sender.AdapterCompletedFlights == 2 && sender.AcceptedBytes > sender.QueuedEncodedBytes
            && sender.QueuedFrames == 2
            && sender.QueuedEncodedBytes == expected.EncodedBytes + SmokePrepare(source).EncodedBytes,
            "sender adapter completion counts whole flights");
        Check(SendSmoke(sender, 1.03f, 32, deliver) == 0, "sender completed frame not resent");
        sender.Expire(1.3f);
        Check(sender.RetainedBytes == baseBytes && sender.ExpiredBlobs == 1, "sender expiry releases all blobs");

        foreach (SendResult failure in new[] { SendResult.Dropped, SendResult.Failed,
            SendResult.InvalidPacket, SendResult.BufferConsumed, (SendResult)99 })
        {
            var failed = SmokeSender(1);
            failed.Queue(SmokeFrame(8, 1, 100), 1);
            SendSmoke(failed, 1, 1, delegate { return failure; });
            Check(SendSmoke(failed, 1.01f, 1, delegate { return SendResult.Sent; }) == 0
                && failed.AbortedFlights == 1 && failed.AcceptedDatagrams == 0,
                "sender nonreceipt abort " + failure);
        }
        var fair = SmokeSender(1, 2, 3);
        fair.Queue(SmokeFrame(8, 1, 1000), 1);
        var sentPeers = new List<int>();
        SendSmoke(fair, 1, 32, delegate(PeerHandle p, byte[] b) {
            sentPeers.Add(p.id);
            return p.id == 1 ? SendResult.WouldBlock : SendResult.Sent;
        });
        Check(sentPeers.Count > 2 && sentPeers.FindAll(delegate(int p) { return p == 1; }).Count == 1
            && sentPeers.Contains(2) && sentPeers.Contains(3), "sender peer fairness");
        Check(fair.SetPeers(new[] { new PeerHandle { id = 3 }, new PeerHandle { id = 1 }, new PeerHandle { id = 2 } }),
            "sender peer reorder accepted");
        byte[] reordered = null;
        SendSmoke(fair, 1.01f, 32, delegate(PeerHandle p, byte[] b) {
            if (p.id == 1) reordered = b;
            return SendResult.WouldBlock;
        });
        Check(reordered != null && SmokeChunk(reordered) == 0, "sender reorder preserves blocked cursor");
        Check(!fair.SetPeers(new[] { new PeerHandle { id = 1 }, new PeerHandle { id = 1 } })
            && !fair.SetPeers(new[] { new PeerHandle() })
            && !fair.SetPeers(new PeerHandle[4]) && !fair.SetPeers(null), "sender invalid peers atomic");
        bool oldPeerAdvanced = false;
        SendSmoke(fair, 1.015f, 1, delegate(PeerHandle p, byte[] b) {
            oldPeerAdvanced = p.id == 1 && SmokeChunk(b) == 0;
            return SendResult.Sent;
        });
        Check(oldPeerAdvanced, "sender old incarnation advances before replacement");
        Check(fair.SetPeers(new[] { new PeerHandle { id = 4 } }), "sender replace peer incarnation");
        int newPeerChunk = -1, newPeer = 0;
        SendSmoke(fair, 1.02f, 1, delegate(PeerHandle p, byte[] b) {
            newPeer = p.id; newPeerChunk = SmokeChunk(b); return SendResult.Sent;
        });
        Check(newPeer == 4 && newPeerChunk == 0, "sender new incarnation restarts whole frame");
        fair.SetPeers(new PeerHandle[0]);
        fair.Expire(1.3f);
        Check(fair.RetainedBytes == baseBytes, "sender peer removal releases flights");
        Check(!fair.Queue(SmokeFrame(9, 1, 0), 1.3f), "sender no peers no encode");
        var cached = SmokeSender(1);
        cached.Queue(SmokeFrame(1, 1, 1000), 1);
        SendSmoke(cached, 1, 1, delegate { return SendResult.WouldBlock; });
        cached.SetPeers(new PeerHandle[0]);
        cached.Expire(1.3f);
        Check(cached.RetainedBytes == baseBytes, "sender removed peer cached packet released");

        var expiry = SmokeSender(1);
        expiry.Queue(SmokeFrame(1, 1, 1000), 1);
        SendSmoke(expiry, 1.15f, 1, delegate { return SendResult.WouldBlock; });
        expiry.Queue(SmokeFrame(1, 2, 0), 1.16f);
        uint afterExpiry = 0;
        SendSmoke(expiry, 1.21f, 1, delegate(PeerHandle p, byte[] b) {
            afterExpiry = SmokeSequence(b); return SendResult.Sent;
        });
        Check(afterExpiry == 2 && expiry.AbortedFlights == 1, "sender fixed enqueue deadline");
        var terminal = SmokeSender(1);
        terminal.Queue(SmokeFrame(9, 1, 1000), 1);
        SendSmoke(terminal, 1, 1, delegate { return SendResult.WouldBlock; });
        Check(terminal.Queue(new CannonbalrogSmokeCodec.Frame { EnemyId = 9, Sequence = 2, Ended = true }, 1.01f),
            "sender terminal queued");
        bool ended = false;
        SendSmoke(terminal, 1.02f, 1, delegate(PeerHandle p, byte[] b) {
            ended = b[6] == 1 && SmokeSequence(b) == 2 && SmokeChunk(b) == 0;
            return SendResult.Sent;
        });
        Check(ended && !terminal.Queue(SmokeFrame(9, 3, 0), 1.03f), "sender terminal preempts and closes");
        terminal.Expire(1.3f);
        Check(!terminal.Queue(SmokeFrame(9, 4, 0), 1.3f), "sender closed survives expiry");
        terminal.Clear();
        terminal.SetPeers(new[] { new PeerHandle { id = 1 } });
        Check(terminal.Queue(SmokeFrame(9, uint.MaxValue, 0), 0)
            && terminal.Queue(SmokeFrame(9, 1, 0), 0), "sender clear and wrap");
        var cap = SmokeSender(1, 2, 3);
        bool ownersAccepted = true;
        for (ushort i = 0; i < CannonbalrogSmokeSender.MaxOwners; i++)
            ownersAccepted &= cap.Queue(SmokeFrame(i, 1, 0), 1);
        Check(ownersAccepted && !cap.Queue(SmokeFrame(99, 1, 0), 1), "sender owner bound");
        Check(SendSmoke(cap, 1, int.MaxValue, delegate { return SendResult.Sent; })
            == CannonbalrogSmokeSender.MaxDatagramsPerPump, "sender datagram pump bound");
        int sized = cap.Pump(1, SmokeRevision, 32, WireProtocol.MaxInnerPayload,
            delegate { return SendResult.Sent; });
        Check(sized == 1, "sender inner byte pump bound");
        Check(cap.Pump(1, SmokeRevision, 32, WireProtocol.MaxInnerPayload - 1, delegate { return SendResult.Sent; }) == 0
            && SendSmoke(cap, 1, 0, delegate { return SendResult.Sent; }) == 0
            && SendSmoke(cap, 1, 10, null) == 0, "sender empty budgets");
        int clockCase = 0;
        foreach (float invalid in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, -1, .9f })
            Check(!cap.Queue(SmokeFrame(1, 2, 0), invalid)
                && SendSmoke(cap, invalid, 1, delegate { return SendResult.Sent; }) == 0,
                "sender invalid clock " + clockCase++);
        cap.Clear();
        Check(cap.Count == 0 && cap.RetainedBytes == baseBytes && cap.AcceptedDatagrams == 0
            && cap.AbortedFlights == 0 && cap.ExpiredBlobs == 0 && cap.BudgetRejects == 0,
            "sender clear releases counters buffers peers");
        Check(cap.QueuedFrames == 0 && cap.QueuedEncodedBytes == 0 && cap.PeakEncodedBytes == 0
            && cap.PeakChunks == 0 && cap.AcceptedBytes == 0 && cap.AdapterCompletedFlights == 0,
            "sender diagnostic counters cleared");

        var exceptional = SmokeSender(1);
        exceptional.Queue(SmokeFrame(1, 1, 1000), 1);
        bool threw = false;
        try { SendSmoke(exceptional, 1, 1, delegate { throw new InvalidOperationException("adapter"); }); }
        catch (InvalidOperationException) { threw = true; }
        Check(threw && exceptional.AbortedFlights == 1
            && exceptional.Queue(SmokeFrame(1, 2, 0), 1.01f), "sender callback exception restores state");
        bool reentry = false;
        SendSmoke(exceptional, 1.01f, 1, delegate {
            bool clearThrew = false;
            try { exceptional.Clear(); } catch (InvalidOperationException) { clearThrew = true; }
            reentry = clearThrew && !exceptional.Queue(SmokeFrame(1, 3, 0), 1.01f)
                && !exceptional.SetPeers(new PeerHandle[0])
                && SendSmoke(exceptional, 1.01f, 1, delegate { return SendResult.Sent; }) == 0;
            return SendResult.Sent;
        });
        Check(reentry, "sender callback mutation rejected");
        var revision = SmokeSender(1);
        revision.Queue(SmokeFrame(1, 1, 1000), 1);
        SendSmoke(revision, 1, 1, delegate { return SendResult.WouldBlock; });
        Check(revision.Pump(1.01f, (byte)(SmokeRevision ^ 1), 32, 100000, delegate { return SendResult.Sent; }) == 0
            && revision.AbortedFlights == 1, "sender revision change cannot mix frame");
        SmokeSenderCapacityCases(baseBytes);
    }
    static CannonbalrogSmokeCodec.Frame SmokeNoiseFrame()
    {
        var source = SmokeFrame(1, 1, 5000);
        var random = new Random(427);
        foreach (var system in source.Systems)
            for (int i = 0; i < system.Count; i++)
            {
                var p = system.Particles[i];
                p.Position = new UnityEngine.Vector3((float)random.NextDouble() * 100,
                    (float)random.NextDouble() * -100, (float)random.NextDouble() * 10);
                p.Size = (float)random.NextDouble() * 4;
                p.Rotation = (float)random.NextDouble() * 360;
                p.StartLifetime = (float)random.NextDouble() * 10 + 1;
                p.RemainingLifetime = p.StartLifetime * (float)random.NextDouble();
                p.Seed = (uint)random.Next() ^ ((uint)random.Next() << 1);
                p.Color = new UnityEngine.Color32((byte)random.Next(256), (byte)random.Next(256),
                    (byte)random.Next(256), (byte)random.Next(256));
                system.Particles[i] = p;
            }
        return source;
    }
    static void SmokeSenderCapacityCases(int baseBytes)
    {
        var noise = SmokeNoiseFrame();
        var prepared = SmokePrepare(noise);
        Check(prepared.Chunks > 300, "sender high entropy fixture");
        var sender = SmokeSender(1);
        bool bounded = true;
        for (ushort i = 0; i < CannonbalrogSmokeSender.MaxOwners; i++)
        {
            noise.EnemyId = i;
            sender.Queue(noise, 1);
            bounded &= sender.RetainedBytes <= CannonbalrogSmokeSender.MaxBytes;
        }
        Check(bounded && sender.BudgetRejects > 0 && sender.Count < CannonbalrogSmokeSender.MaxOwners,
            "sender shared retained memory bound");
        sender.Clear();
        Check(sender.RetainedBytes == baseBytes, "sender memory saturation clear");

        sender = SmokeSender(1);
        noise.EnemyId = 1;
        sender.Queue(noise, 1);
        SendSmoke(sender, 1, 1, delegate { return SendResult.WouldBlock; });
        int pinnedBytes = sender.RetainedBytes;
        noise.Sequence = 2;
        sender.Queue(noise, 1.01f);
        Check(sender.RetainedBytes > pinnedBytes + prepared.EncodedBytes - 100,
            "sender accounts pinned and latest separately");
        sender.Clear();
        Check(sender.RetainedBytes == baseBytes, "sender pinned latest clear");
        var replay = new CannonbalrogSmokeReplay();
        sender = SmokeSender(1);
        noise.Sequence = 1;
        sender.Queue(noise, 1);
        float now = 1;
        Func<PeerHandle, byte[], SendResult> lossy = delegate(PeerHandle p, byte[] b) {
            CannonbalrogSmokeCodec.Frame frame;
            if (!(SmokeSequence(b) == 1 && SmokeChunk(b) == 1))
                replay.Receive(b, SmokeRevision, now, out frame);
            return SendResult.Sent;
        };
        for (int i = 0; i < 12; i++) SendSmoke(sender, now, 32, lossy);
        Check(sender.AcceptedDatagrams == prepared.Chunks && !SmokeHas(replay, 1, 1),
            "sender adapter acceptance not remote completion");
        Check(sender.AdapterCompletedFlights == 1 && sender.AcceptedBytes ==
            prepared.EncodedBytes + prepared.Chunks * CannonbalrogSmokeWire.HeaderSize,
            "sender byte receipts not remote completion metrics");
        now = 1.4f;
        noise.Sequence = 2;
        sender.Queue(noise, now);
        for (int i = 0; i < 12; i++) SendSmoke(sender, now, 32, lossy);
        Check(SmokeHas(replay, 1, 2), "sender loss recovers next complete frame");

        sender = SmokeSender(1, 2, 3);
        var replicas = new[] { new CannonbalrogSmokeReplay(), new CannonbalrogSmokeReplay(), new CannonbalrogSmokeReplay() };
        noise.Sequence = 1;
        sender.Queue(noise, 2);
        int total = 0;
        for (int tick = 0; tick <= 13; tick++)
        {
            float tickNow = 2 + tick / 60f;
            total += SendSmoke(sender, tickNow, 32, delegate(PeerHandle p, byte[] b) {
                CannonbalrogSmokeCodec.Frame frame;
                replicas[p.id - 1].Receive(b, SmokeRevision, tickNow, out frame);
                return SendResult.Sent;
            });
        }
        Check(total < prepared.Chunks * 3 && sender.AbortedFlights == 3
            && !SmokeHas(replicas[0], 1, 1) && !SmokeHas(replicas[1], 1, 1) && !SmokeHas(replicas[2], 1, 1),
            "sender insufficient aggregate budget expires not false completion");
        Check(sender.AdapterCompletedFlights == 0, "sender expired partial flights never completed metrics");
        Console.WriteLine("SMOKE-SENDER-SYNTHETIC three-peers-60Hz chunks-per-peer=" + prepared.Chunks
            + " accepted=" + total + " completed=0 aborted=" + sender.AbortedFlights);
    }
}
