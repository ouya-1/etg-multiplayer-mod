using System;
using System.Collections.Generic;
using EtgMultiplayer;

public static partial class MineFlayerTrailTests
{
    private static MineFlayerTrailSender TrailSender(params int[] ids)
    {
        var sender = new MineFlayerTrailSender();
        var peers = new List<PeerHandle>();
        foreach (int id in ids) peers.Add(new PeerHandle { id = id });
        if (!sender.SetPeers(peers)) throw new Exception("Invalid sender fixture");
        return sender;
    }
    private static int PumpTrail(MineFlayerTrailSender sender, float now, int budget,
        Func<PeerHandle, byte[], SendResult> send)
    { return sender.Pump(now, WireProtocol.Revision, budget, budget * WireProtocol.MaxInnerPayload, send); }
    private static SendResult TrailSent(PeerHandle peer, byte[] packet) { return SendResult.Sent; }

    private static void SenderTests()
    {
        var sender = TrailSender(1);
        var frame = TrailFrame(64);
        Check(sender.Queue(frame, WireProtocol.Revision, 1, 1), "sender queue owns geometry");
        frame.Mesh.Positions[0].x = 199;
        byte[] first = null, retried = null;
        int calls = PumpTrail(sender, 1, 32, delegate(PeerHandle p, byte[] b) {
            first = b; return SendResult.WouldBlock;
        });
        Check(calls == 1 && sender.AcceptedDatagrams == 0, "sender wouldblock no progress");
        calls = PumpTrail(sender, 1.01f, 32, delegate(PeerHandle p, byte[] b) {
            retried = b; return SendResult.NotConnected;
        });
        Check(calls == 1 && object.ReferenceEquals(first, retried), "sender retains blocked fragment");
        var replay = new MineFlayerTrailReplay();
        MineFlayerTrailWire.Frame complete = null;
        calls = PumpTrail(sender, 1.02f, 32, delegate(PeerHandle p, byte[] b) {
            MineFlayerTrailWire.Frame value;
            if (replay.Receive(b, WireProtocol.Revision, 1.02f, out value)) complete = value;
            return SendResult.Sent;
        });
        Check(calls == 3 && sender.AcceptedDatagrams == 3 && complete != null
            && ExactMesh(complete.Mesh, TrailFrame(64).Mesh), "sender exact owned roundtrip");
        Check(PumpTrail(sender, 1.03f, 32, TrailSent) == 0, "sender completed not repeated");
        Check(!sender.Queue(TrailFrame(64), WireProtocol.Revision, 1.03f, 1.03f),
            "sender rejects duplicate sequence");
        var conflict = TrailFrame(64, 70000, 2); conflict.Owner++;
        Check(!sender.Queue(conflict, WireProtocol.Revision, 1.03f, 1.03f), "sender owner immutable");
        conflict.Owner--; conflict.Template--;
        Check(!sender.Queue(conflict, WireProtocol.Revision, 1.03f, 1.03f), "sender template immutable");

        sender = TrailSender(1, 2, 3);
        sender.Queue(TrailFrame(2048), WireProtocol.Revision, 1, 1);
        var seen = new int[4];
        calls = PumpTrail(sender, 1, 1000, delegate(PeerHandle p, byte[] b) { seen[p.id]++; return SendResult.Sent; });
        Check(calls == 32 && seen[1] >= 10 && seen[2] >= 10 && seen[3] >= 10, "sender bounded fair pump");
        Check(sender.Pump(1, WireProtocol.Revision, 32, WireProtocol.MaxInnerPayload,
            TrailSent) == 1, "sender byte budget");
        Check(sender.SetPeers(new[] { new PeerHandle { id=3 }, new PeerHandle { id=2 }, new PeerHandle { id=1 } }),
            "sender peer reorder accepted");
        int minChunk = 99;
        PumpTrail(sender, 1.01f, 3, delegate(PeerHandle p, byte[] b) { minChunk = Math.Min(minChunk, b[7]); return SendResult.Sent; });
        Check(minChunk > 0, "sender peer reorder keeps progress");
        Check(!sender.SetPeers(new[] { new PeerHandle { id=1 }, new PeerHandle { id=1 } })
            && !sender.SetPeers(new PeerHandle[4]) && !sender.SetPeers(new[] { new PeerHandle() })
            && !sender.SetPeers(null), "sender rejects invalid peers");
        sender.SetPeers(new[] { new PeerHandle { id=4 } });
        int startChunk = -1;
        PumpTrail(sender, 1.02f, 1, delegate(PeerHandle p, byte[] b) { startChunk=b[7]; return SendResult.Sent; });
        Check(startChunk == 0, "sender replaced peer starts complete frame");

        sender = TrailSender(1);
        sender.Queue(TrailFrame(64), WireProtocol.Revision, 1, 1);
        PumpTrail(sender, 1, 1, TrailSent);
        sender.Queue(TrailFrame(4, 70000, 2), WireProtocol.Revision, 1.01f, 1.01f);
        var sequences = new List<uint>();
        PumpTrail(sender, 1.02f, 32, delegate(PeerHandle p, byte[] b) { sequences.Add(BitConverter.ToUInt32(b, 8)); return SendResult.Sent; });
        Check(sequences.Count == 3 && sequences[0] == 1 && sequences[1] == 1 && sequences[2] == 2,
            "sender newer frame preserves in-flight completion");
        sender.Expire(1.23f);
        Check(sender.ActiveCount == 0 && sender.Count == 1 && sender.RetainedBytes == 384,
            "sender expiry releases blobs keeps ordering");
        Check(!sender.Queue(TrailFrame(4), WireProtocol.Revision, 1.24f, 1.24f),
            "sender expiry no old resurrection");

        sender = TrailSender(1);
        sender.Queue(TrailFrame(64), WireProtocol.Revision, 1, 1);
        PumpTrail(sender, 1, 1, TrailSent);
        var end = new MineFlayerTrailWire.Frame { ProjectileId=70000, Sequence=2, Owner=0, Template=65535, Ended=true };
        sender.Queue(end, WireProtocol.Revision, 1.01f, 1.01f);
        bool onlyEnd = true;
        calls = PumpTrail(sender, 1.02f, 32, delegate(PeerHandle p, byte[] b) { onlyEnd &= b[6] == 2; return SendResult.Sent; });
        Check(calls == 1 && onlyEnd, "sender end cancels unfinished geometry");
        Check(!sender.Queue(TrailFrame(4,70000,3), WireProtocol.Revision, 1.03f, 1.03f), "sender end closes owner");
        sender.Clear();
        Check(sender.Count == 0 && sender.ActiveCount == 0 && sender.RetainedBytes == 0
            && sender.AcceptedDatagrams == 0 && !sender.Queue(TrailFrame(4), WireProtocol.Revision, 0, 0),
            "sender clear releases all state and peers");
        sender.SetPeers(new[] { new PeerHandle { id=1 } });
        Check(sender.Queue(TrailFrame(4), WireProtocol.Revision, 0, 0), "sender clear resets clock");

        foreach (float invalid in new[] { -1f, float.NaN, float.PositiveInfinity, float.NegativeInfinity })
        {
            sender = TrailSender(1);
            Check(!sender.Queue(TrailFrame(4), WireProtocol.Revision, invalid, invalid)
                && PumpTrail(sender, invalid, 32, TrailSent) == 0 && sender.Count == 0,
                "sender invalid clock " + invalid);
        }
        sender = TrailSender(1);
        Check(!sender.Queue(TrailFrame(4), WireProtocol.Revision, 1, 1.01f)
            && !sender.Queue(TrailFrame(4), WireProtocol.Revision, 1, .79f)
            && !sender.Queue(TrailFrame(4), WireProtocol.Revision, 1, float.NaN),
            "sender capture deadline validates original time");
        Check(sender.Queue(TrailFrame(64), WireProtocol.Revision, 1, .85f), "sender delayed sample within deadline");
        sender.Expire(1.06f);
        Check(PumpTrail(sender, 1.06f, 32, TrailSent) == 0 && sender.ActiveCount == 0,
            "sender delayed encoding cannot extend deadline");
        Check(!sender.Queue(TrailFrame(4,70000,2), WireProtocol.Revision, 1, 1), "sender clock never rolls back");

        sender = TrailSender(1);
        sender.Queue(TrailFrame(64), WireProtocol.Revision, 1, 1);
        PumpTrail(sender, 1, 1, TrailSent);
        Check(sender.Pump(1.01f, (byte)(WireProtocol.Revision-1), 32, 32*WireProtocol.MaxInnerPayload, TrailSent) == 0,
            "sender revision change aborts old flight");
        sender = TrailSender(1);
        sender.Queue(TrailFrame(64), WireProtocol.Revision, 1, 1);
        Check(sender.Pump(1, (byte)(WireProtocol.Revision-1), 32, 32*WireProtocol.MaxInnerPayload, TrailSent) == 0,
            "sender revision change rejects unstarted encoding");
        replay = new MineFlayerTrailReplay();
        complete = null;
        calls = PumpTrail(sender, 1.01f, 32, delegate(PeerHandle p, byte[] b) {
            MineFlayerTrailWire.Frame value;
            if (replay.Receive(b, WireProtocol.Revision, 1.01f, out value)) complete = value;
            return SendResult.Sent;
        });
        Check(calls == 3 && sender.AbortedFlights == 0 && complete != null
            && ExactMesh(complete.Mesh, TrailFrame(64).Mesh),
            "sender wrong revision preserves unstarted frame for recovery");
        Check(PumpTrail(sender, 1.02f, 32, TrailSent) == 0,
            "sender recovered frame not repeated");

        sender = TrailSender(1, 2, 3);
        sender.Queue(TrailFrame(4), WireProtocol.Revision, 1, 1);
        sender.Pump(1, (byte)(WireProtocol.Revision ^ 1), 32, 32*WireProtocol.MaxInnerPayload, TrailSent);
        seen = new int[4];
        calls = PumpTrail(sender, 1.01f, 32, delegate(PeerHandle p, byte[] b) {
            seen[p.id]++; return SendResult.Sent;
        });
        Check(calls == 3 && seen[1] == 1 && seen[2] == 1 && seen[3] == 1,
            "sender wrong revision preserves every peer cursor");

        sender = TrailSender(1);
        sender.Queue(TrailFrame(64), WireProtocol.Revision, 1, 1);
        bool guarded = false, threw = false;
        try { PumpTrail(sender, 1, 32, delegate(PeerHandle p, byte[] b) {
            bool clearThrew = false;
            try { sender.Clear(); } catch (InvalidOperationException) { clearThrew = true; }
            guarded = clearThrew && !sender.SetPeers(new PeerHandle[0])
                && !sender.Queue(TrailFrame(4,70000,2), WireProtocol.Revision, 1, 1)
                && PumpTrail(sender, 1, 32, TrailSent) == 0;
            throw new Exception("adapter failure");
        }); } catch (Exception) { threw = true; }
        Check(guarded && threw && sender.AbortedFlights == 1 && PumpTrail(sender, 1.01f, 32, TrailSent) == 0,
            "sender callback failure and reentrancy guarded");
        sender.Clear();
        Check(sender.RetainedBytes == 0, "sender clear after callback failure");

        sender = TrailSender(1);
        int accepted = 0;
        for (uint id=1; id<=MineFlayerTrailSender.MaxActive+1; id++)
            if (sender.Queue(TrailFrame(4,id), WireProtocol.Revision, 1, 1)) accepted++;
        Check(accepted == MineFlayerTrailSender.MaxActive && sender.ActiveCount == 256, "sender active capacity");
        sender.Expire(1.21f);
        Check(sender.Queue(TrailFrame(4,1000), WireProtocol.Revision, 1.21f, 1.21f), "sender expired active capacity reusable");
        sender = TrailSender(1);
        bool all = true;
        for (uint id=1; id<=MineFlayerTrailSender.MaxOwners; id++)
        {
            float now = id;
            all &= sender.Queue(TrailFrame(0,id), WireProtocol.Revision, now, now);
        }
        Check(all && sender.Count == 4096
            && !sender.Queue(TrailFrame(0,4097), WireProtocol.Revision, 4097, 4097), "sender bounded ordering identities");

        sender = TrailSender(1);
        accepted = 0;
        for (uint id=1; id<=256; id++)
            if (sender.Queue(TrailFrame(2048,id), WireProtocol.Revision, 1, 1)) accepted++;
        Check(accepted > 0 && accepted < 256 && sender.BudgetRejects > 0
            && sender.RetainedBytes <= MineFlayerTrailSender.MaxBytes, "sender bounded encoded memory");
        sender.Expire(1.21f);
        Check(sender.RetainedBytes == sender.Count * 384, "sender expiry no retained frame leak");
        sender = TrailSender(1);
        Check(sender.Queue(TrailFrame(4,70000,uint.MaxValue), WireProtocol.Revision, 1, 1)
            && sender.Queue(TrailFrame(4,70000,1), WireProtocol.Revision, 1.01f, 1.01f)
            && !sender.Queue(TrailFrame(4,70000,0x80000001), WireProtocol.Revision, 1.02f, 1.02f),
            "sender sequence wrap and half range");
        sender = TrailSender(1);
        var bad = TrailFrame(4); bad.Mesh.Visible = false;
        Check(!sender.Queue(bad, WireProtocol.Revision, 1, 1) && sender.Count == 0 && sender.RetainedBytes == 0
            && sender.Queue(TrailFrame(4), WireProtocol.Revision, 1, 1), "sender invalid encode atomic");

        sender = TrailSender(1);
        sender.Queue(TrailFrame(64), WireProtocol.Revision, 1, 1);
        int oneBlob = sender.RetainedBytes;
        PumpTrail(sender, 1, 1, TrailSent);
        sender.Queue(TrailFrame(64,70000,2), WireProtocol.Revision, 1.01f, 1.01f);
        Check(sender.RetainedBytes == oneBlob * 2 - 384, "sender charges latest and in-flight once");
        PumpTrail(sender, 1.02f, 32, TrailSent);
        Check(sender.RetainedBytes == oneBlob, "sender completed old flight releases own blob");
        sender = TrailSender(1,2);
        sender.Queue(TrailFrame(64), WireProtocol.Revision, 1, 1);
        replay = new MineFlayerTrailReplay();
        int remoteCompleted = 0;
        calls = PumpTrail(sender, 1, 32, delegate(PeerHandle p, byte[] b) {
            if (p.id == 1) return SendResult.Failed;
            MineFlayerTrailWire.Frame value;
            if (b[7] != 1 && replay.Receive(b, WireProtocol.Revision, 1, out value)) remoteCompleted++;
            return SendResult.Sent;
        });
        Check(calls == 4 && sender.AbortedFlights == 1 && sender.AcceptedDatagrams == 3
            && remoteCompleted == 0, "sender sent receipts do not prove lossless delivery");
        sender.Queue(TrailFrame(64,70000,2), WireProtocol.Revision, 1.05f, 1.05f);
        PumpTrail(sender, 1.06f, 32, delegate(PeerHandle p, byte[] b) {
            MineFlayerTrailWire.Frame value;
            if (p.id == 2 && replay.Receive(b, WireProtocol.Revision, 1.06f, out value)) remoteCompleted++;
            return SendResult.Sent;
        });
        Check(remoteCompleted == 1, "sender newer independent frame recovers loss");
        sender = TrailSender(1);
        sender.Queue(TrailFrame(64), WireProtocol.Revision, 1, 1);
        PumpTrail(sender, 1, 1, TrailSent);
        sender.Expire(1.21f);
        Check(sender.AbortedFlights == 1 && sender.ActiveCount == 0 && sender.RetainedBytes == 384
            && PumpTrail(sender, 1.21f, 32, TrailSent) == 0, "sender incomplete flight deadline");
    }
}
