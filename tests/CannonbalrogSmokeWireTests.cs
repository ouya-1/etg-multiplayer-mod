using System;
using System.Collections;
using System.Reflection;
using System.Security.Cryptography;
using EtgMultiplayer;
using UnityEngine;

public static partial class CannonbalrogSmokeTests
{
    const byte SmokeRevision = WireProtocol.Revision;
    static CannonbalrogSmokeWire.Prepared SmokePrepare(CannonbalrogSmokeCodec.Frame frame)
    {
        CannonbalrogSmokeWire.Prepared value;
        CannonbalrogSmokeWire.TryPrepare(new CannonbalrogSmokeCodec(), frame, out value);
        return value;
    }
    static CannonbalrogSmokeCodec.Frame SmokeFrame(ushort id, uint sequence, int count)
    {
        var frame = CodecFrame(count, Math.Min(count, 1000), count);
        frame.EnemyId = id; frame.Sequence = sequence;
        return frame;
    }
    static bool SmokeReceive(CannonbalrogSmokeReplay replay, byte[] data, float now,
        out CannonbalrogSmokeCodec.Frame frame)
    {
        frame = null;
        try { return replay.Receive(data, SmokeRevision, now, out frame); }
        catch { return false; }
    }
    static bool SmokeReject(CannonbalrogSmokeReplay replay, byte[] data, float now)
    {
        try
        {
            CannonbalrogSmokeCodec.Frame frame;
            return !replay.Receive(data, SmokeRevision, now, out frame) && frame == null;
        }
        catch { return false; }
    }
    static bool SmokeValid(byte[] bytes)
    {
        try { return CannonbalrogSmokeWire.Validate(bytes, SmokeRevision); }
        catch { return false; }
    }
    static bool SmokeDeliver(CannonbalrogSmokeReplay replay, CannonbalrogSmokeWire.Prepared value, float now,
        bool reverse, out CannonbalrogSmokeCodec.Frame frame)
    {
        frame = null;
        if (value == null) return false;
        bool complete = false;
        for (int n = 0; n < value.Chunks; n++)
        {
            CannonbalrogSmokeCodec.Frame decoded;
            int chunk = reverse ? value.Chunks - n - 1 : n;
            bool accepted = SmokeReceive(replay, value.Packet(chunk, SmokeRevision), now, out decoded);
            if (accepted) { complete = true; frame = decoded; }
        }
        return complete;
    }
    static bool SmokeHas(CannonbalrogSmokeReplay replay, ushort id, uint sequence)
    {
        CannonbalrogSmokeCodec.Frame frame; float received;
        return replay.TryGet(id, out frame, out received) && frame.Sequence == sequence;
    }
    static int SmokePendingReceived(CannonbalrogSmokeReplay replay, ushort id)
    {
        var entries = (IDictionary)typeof(CannonbalrogSmokeReplay).GetField("entries",
            BindingFlags.NonPublic | BindingFlags.Instance).GetValue(replay);
        object entry = entries[id];
        if (entry == null) return -1;
        object pending = entry.GetType().GetField("Pending").GetValue(entry);
        return pending == null ? -1 : (int)pending.GetType().GetField("Received").GetValue(pending);
    }
    static void SmokeHalf(byte[] data, int at, int value)
    { data[at] = (byte)value; data[at + 1] = (byte)(value >> 8); }
    static void SmokeDigest(byte[] packet)
    {
        using (SHA256 sha = SHA256.Create())
        {
            byte[] digest = sha.ComputeHash(packet, CannonbalrogSmokeWire.HeaderSize,
                packet.Length - CannonbalrogSmokeWire.HeaderSize);
            Array.Copy(digest, 0, packet, 24, 32);
        }
    }
    static void SmokeWireCases()
    {
        var input = SmokeFrame(65535, uint.MaxValue, 5000);
        var prepared = SmokePrepare(input);
        Check(prepared != null && prepared.Chunks > 1, "smoke wire prepared full frame");
        Check(CannonbalrogSmokeWire.HeaderSize == 56 && CannonbalrogSmokeWire.ChunkBytes == 1108
            && CannonbalrogSmokeWire.MaxChunks == 358, "smoke wire datagram bounds");
        bool canonical = prepared != null;
        var joined = new byte[prepared == null ? 0 : prepared.EncodedBytes];
        if (prepared != null)
            for (int i = 0; i < prepared.Chunks; i++)
            {
                byte[] p = prepared.Packet(i, SmokeRevision);
                canonical &= SmokeValid(p) && p.Length <= WireProtocol.MaxInnerPayload;
                Array.Copy(p, 56, joined, i * CannonbalrogSmokeWire.ChunkBytes, p.Length - 56);
            }
        Check(canonical, "smoke wire canonical every chunk");
        CannonbalrogSmokeCodec.Frame decoded;
        Check(new CannonbalrogSmokeCodec().TryDecode(joined, out decoded) && Same(input, decoded),
            "smoke wire lossless full body");
        var uncompressed = SmokePrepare(input);
        uncompressed.Bytes = Raw(uncompressed.Bytes);
        uncompressed.Header.Length = uncompressed.Bytes.Length;
        uncompressed.Header.Chunks = (uncompressed.Bytes.Length + CannonbalrogSmokeWire.ChunkBytes - 1)
            / CannonbalrogSmokeWire.ChunkBytes;
        using (SHA256 sha = SHA256.Create()) uncompressed.Digest = sha.ComputeHash(uncompressed.Bytes);
        var rawReplay = new CannonbalrogSmokeReplay();
        Check(uncompressed.EncodedBytes == CannonbalrogSmokeCodec.MaxEncodedSize && uncompressed.Chunks == 358
            && SmokeValid(uncompressed.Packet(357, SmokeRevision))
            && SmokeDeliver(rawReplay, uncompressed, 1, true, out decoded) && Same(input, decoded),
            "smoke wire maximum raw body all fragments");
        Check(prepared != null && prepared.Packet(-1, SmokeRevision) == null
            && prepared.Packet(prepared.Chunks, SmokeRevision) == null, "smoke wire packet index bounds");
        CannonbalrogSmokeWire.Prepared rejected;
        Check(!CannonbalrogSmokeWire.TryPrepare(null, input, out rejected) && rejected == null,
            "smoke wire missing codec");
        Check(!CannonbalrogSmokeWire.TryPrepare(new CannonbalrogSmokeCodec(), null, out rejected) && rejected == null,
            "smoke wire missing frame");
        var tiny = SmokePrepare(SmokeFrame(3, 1, 0));
        byte[] valid = tiny.Packet(0, SmokeRevision);
        var previousRevision = tiny.Packet(0, (byte)(SmokeRevision - 1));
        var previousReplay = new CannonbalrogSmokeReplay();
        Check(!SmokeValid(previousRevision) && SmokeReject(previousReplay, previousRevision, 1)
            && previousReplay.Count == 0, "smoke wire previous revision rejected before allocation");
        Action<byte[]>[] changes = {
            x => x[0] ^= 1, x => x[4] ^= 1, x => x[5] ^= 1, x => x[6] = 2,
            x => x[7] = 1, x => x[18] = 1, x => x[19] = 1, x => Word(x, 8, 0),
            x => Word(x, 20, 16), x => Word(x, 20, uint.MaxValue),
            x => Word(x, 20, CannonbalrogSmokeCodec.MaxEncodedSize + 1),
            x => SmokeHalf(x, 14, 1), x => SmokeHalf(x, 16, 0), x => SmokeHalf(x, 16, 2),
            x => x[6] = 1
        };
        for (int i = 0; i < changes.Length; i++)
        {
            byte[] bad = (byte[])valid.Clone(); changes[i](bad);
            Check(!SmokeValid(bad), "smoke wire malformed header " + i);
            var replay = new CannonbalrogSmokeReplay();
            Check(SmokeReject(replay, bad, 1) && replay.Count == 0
                && replay.RetainedBytes == CannonbalrogSmokeReplay.DecoderBytes,
                "smoke wire malformed before allocation " + i);
        }
        bool truncated = true;
        for (int i = 0; i < valid.Length; i++)
        {
            var bad = new byte[i]; Array.Copy(valid, bad, i);
            truncated &= !SmokeValid(bad);
        }
        Check(truncated && !SmokeValid(null), "smoke wire every truncation");
        var appended = new byte[valid.Length + 1]; Array.Copy(valid, appended, valid.Length);
        Check(!SmokeValid(appended) && !SmokeValid(new byte[WireProtocol.MaxInnerPayload + 1]),
            "smoke wire excess datagram bytes");

        // Prepared state cannot follow later sampler-buffer mutations.
        input.Systems[0].Particles[0].Position.x = -9999;
        var replayFull = new CannonbalrogSmokeReplay();
        Check(SmokeDeliver(replayFull, prepared, 1, true, out decoded)
            && Same(SmokeFrame(65535, uint.MaxValue, 5000), decoded), "smoke replay reverse full exact");
        Check(replayFull.PendingCount == 0 && replayFull.RetainedBytes
            == CannonbalrogSmokeReplay.DecoderBytes + CannonbalrogSmokeReplay.MaxFrameBytes,
            "smoke replay full publication charged");
        var held = decoded;
        var next = SmokePrepare(SmokeFrame(4, 3, 1));
        SmokeDeliver(replayFull, next, 1.01f, false, out decoded);
        next = SmokePrepare(SmokeFrame(5, 4, 2));
        SmokeDeliver(replayFull, next, 1.02f, false, out decoded);
        Check(Same(SmokeFrame(65535, uint.MaxValue, 5000), held),
            "smoke replay published arrays independent of decoder");

        var fixture = new Fixture();
        for (int kind = 0; kind < 3; kind++) fixture.systems[kind].live = new[] { Native(12 + kind) };
        var resources = new CannonbalrogSmokeResources(fixture.actor);
        var sampler = new CannonbalrogSmokeSampler(resources);
        sampler.Sample();
        var captured = new CannonbalrogSmokeCodec.Frame { EnemyId = 17, Sequence = 1,
            Systems = new[] { sampler.GetSnapshot(0), sampler.GetSnapshot(1), sampler.GetSnapshot(2) } };
        var liveReplay = new CannonbalrogSmokeReplay();
        bool got = SmokeDeliver(liveReplay, SmokePrepare(captured), 1, false, out decoded);
        using (var view = new CannonbalrogSmokeVisual(17, fixture.actor))
        {
            Check(got && Same(captured, decoded) && view.Apply(decoded), "smoke native sampler wire replay view");
        }
        Check(fixture.systems[0].sets == 0 && fixture.systems[0].simulations == 0
            && fixture.systems[0].live[0].position.x == 12, "smoke transport never mutates native source");
        SmokeReplayCases();
    }

    static void SmokeReplayCases()
    {
        var replay = new CannonbalrogSmokeReplay();
        CannonbalrogSmokeCodec.Frame frame;
        var first = SmokePrepare(SmokeFrame(0, 1, 1));
        Check(SmokeDeliver(replay, first, 1, false, out frame), "smoke replay zero owner");
        Check(SmokeReject(replay, first.Packet(0, SmokeRevision), 1.1f), "smoke replay duplicate completed");
        var large = SmokePrepare(SmokeFrame(0, 2, 5000));
        Check(SmokeReject(replay, large.Packet(large.Chunks - 1, SmokeRevision), 1.11f)
            && replay.PendingCount == 1 && SmokeHas(replay, 0, 1), "smoke replay incomplete preserves visible");
        int retained = replay.RetainedBytes;
        Check(retained > CannonbalrogSmokeReplay.DecoderBytes + large.EncodedBytes,
            "smoke replay pending and published charged");
        Check(SmokeReject(replay, large.Packet(large.Chunks - 1, SmokeRevision), 1.2f)
            && replay.RetainedBytes == retained && SmokePendingReceived(replay, 0) == 1,
            "smoke replay duplicate pending no allocation");
        var conflict = large.Packet(0, SmokeRevision); conflict[24] ^= 1;
        Check(SmokeReject(replay, conflict, 1.21f) && replay.PendingCount == 1
            && SmokePendingReceived(replay, 0) == 1,
            "smoke replay conflicting digest");
        conflict = large.Packet(0, SmokeRevision); Word(conflict, 20, (uint)(large.EncodedBytes + 1));
        Check(SmokeValid(conflict) && SmokeReject(replay, conflict, 1.22f)
            && SmokePendingReceived(replay, 0) == 1, "smoke replay conflicting length");
        replay.Expire(1.37f);
        Check(replay.PendingCount == 0 && !SmokeHas(replay, 0, 1)
            && replay.RetainedBytes == CannonbalrogSmokeReplay.DecoderBytes && replay.Count == 1,
            "smoke replay fixed expiry releases keeps ordering");
        Check(!SmokeDeliver(replay, large, 1.38f, false, out frame), "smoke replay expired sequence cannot restart");
        Check(!SmokeDeliver(replay, first, 1.38f, false, out frame), "smoke replay old sequence cannot restart");
        Check(SmokeDeliver(replay, SmokePrepare(SmokeFrame(0, 3, 1)), 1.4f, false, out frame),
            "smoke replay newer after stale");
        foreach (float now in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, -1f, 1.3f })
        {
            var clockReplay = new CannonbalrogSmokeReplay();
            SmokeDeliver(clockReplay, SmokePrepare(SmokeFrame(0, 3, 1)), 1.4f, false, out frame);
            Check(SmokeReject(clockReplay, SmokePrepare(SmokeFrame(0, 4, 1)).Packet(0, SmokeRevision), now),
                "smoke replay rejects invalid clock " + now);
        }
        replay.Expire(float.NaN);
        Check(SmokeHas(replay, 0, 3), "smoke replay invalid expiry clock unchanged");
        replay.Expire(1.74f);
        Check(SmokeHas(replay, 0, 3), "smoke replay retains until deadline");
        replay.Expire(1.76f);
        Check(!SmokeHas(replay, 0, 3), "smoke replay schedules newer deadline");

        replay.Clear();
        Check(replay.Count == 0 && replay.PendingCount == 0
            && replay.RetainedBytes == CannonbalrogSmokeReplay.DecoderBytes, "smoke replay clear accounting");
        Check(SmokeDeliver(replay, SmokePrepare(SmokeFrame(0, uint.MaxValue, 0)), .1f, false, out frame)
            && SmokeDeliver(replay, first, .11f, false, out frame), "smoke replay sequence wrap and reset clock");
        Check(!SmokeDeliver(replay, SmokePrepare(SmokeFrame(0, 0x80000001U, 0)), .12f, false, out frame),
            "smoke replay half range rejected");
        var end = SmokePrepare(new CannonbalrogSmokeCodec.Frame { EnemyId = 0, Sequence = 2, Ended = true });
        Check(end.Chunks == 1 && end.EncodedBytes <= 24 && end.EncodedBytes >= 17
            && SmokeDeliver(replay, end, .13f, false, out frame) && frame != null && frame.Ended
            && !SmokeHas(replay, 0, 1), "smoke replay end releases immediately");
        Check(!SmokeDeliver(replay, SmokePrepare(SmokeFrame(0, 3, 1)), .14f, false, out frame),
            "smoke replay end cannot resurrect");
        replay.Clear(); replay.Retire(0);
        Check(!SmokeDeliver(replay, first, .1f, false, out frame), "smoke replay retirement before packets");
        replay.Clear();
        SmokeDeliver(replay, first, .1f, false, out frame);
        SmokeReject(replay, large.Packet(0, SmokeRevision), .11f);
        replay.Retire(0);
        Check(replay.PendingCount == 0 && !SmokeHas(replay, 0, 1)
            && replay.RetainedBytes == CannonbalrogSmokeReplay.DecoderBytes, "smoke replay retirement frees both buffers");

        // Valid framing is not enough: altered body bytes and spoofed duplicated
        // identities must fail before publication, even with a recomputed digest.
        var sample = SmokePrepare(SmokeFrame(2, 8, 1));
        Action<byte[]>[] corruptions = {
            x => x[24] ^= 1,
            x => x[x.Length - 1] ^= 1,
            x => { x[56] ^= 1; SmokeDigest(x); },
            x => SmokeHalf(x, 12, 3),
            x => Word(x, 8, 9)
        };
        for (int i = 0; i < corruptions.Length; i++)
        {
            byte[] bad = sample.Packet(0, SmokeRevision); corruptions[i](bad);
            var r = new CannonbalrogSmokeReplay();
            Check(SmokeValid(bad) && SmokeReject(r, bad, 1) && r.PendingCount == 0
                && r.RetainedBytes == CannonbalrogSmokeReplay.DecoderBytes,
                "smoke replay corrupt body or identity " + i);
        }
        byte[] wrongEnd = end.Packet(0, SmokeRevision); wrongEnd[6] = 0;
        Check(SmokeReject(new CannonbalrogSmokeReplay(), wrongEnd, 1), "smoke replay body end binding");
        wrongEnd = end.Packet(0, SmokeRevision); wrongEnd[24] ^= 1;
        Check(SmokeReject(new CannonbalrogSmokeReplay(), wrongEnd, 1), "smoke replay invalid end digest");

        var failed = new CannonbalrogSmokeReplay();
        SmokeDeliver(failed, first, 1, false, out frame);
        byte[] corruptNew = SmokePrepare(SmokeFrame(0, 2, 1)).Packet(0, SmokeRevision);
        corruptNew[corruptNew.Length - 1] ^= 1;
        Check(SmokeReject(failed, corruptNew, 1.1f) && SmokeHas(failed, 0, 1),
            "smoke replay invalid newer keeps publication");
        var replace = new CannonbalrogSmokeReplay();
        SmokeDeliver(replace, first, 1, false, out frame);
        SmokeReject(replace, large.Packet(0, SmokeRevision), 1.05f);
        var third = SmokePrepare(SmokeFrame(0, 3, 0));
        Check(SmokeDeliver(replace, third, 1.1f, false, out frame) && SmokeHas(replace, 0, 3)
            && replace.PendingCount == 0
            && replace.RetainedBytes == CannonbalrogSmokeReplay.DecoderBytes + 512,
            "smoke replay newer supersedes pending and visible");
        Check(!SmokeDeliver(replace, large, 1.11f, true, out frame) && SmokeHas(replace, 0, 3),
            "smoke replay superseded incomplete cannot replace newer");
        SmokeCapacityCases();
    }

    static void SmokeCapacityCases()
    {
        CannonbalrogSmokeCodec.Frame frame;
        var replay = new CannonbalrogSmokeReplay();
        for (ushort i = 0; i < CannonbalrogSmokeReplay.MaxTracked; i++) replay.Retire(i);
        Check(replay.Count == 32 && !replay.Retire(32)
            && !SmokeDeliver(replay, SmokePrepare(SmokeFrame(32, 1, 0)), 1, false, out frame),
            "smoke replay tracked capacity includes closed");
        replay.Clear();
        var full = SmokePrepare(SmokeFrame(0, 1, 5000));
        for (ushort i = 0; i < 8; i++)
        {
            byte[] packet = full.Packet(0, SmokeRevision); SmokeHalf(packet, 12, i);
            SmokeReject(replay, packet, 1);
        }
        byte[] ninth = full.Packet(0, SmokeRevision); SmokeHalf(ninth, 12, 8);
        Check(SmokeReject(replay, ninth, 1) && replay.PendingCount == 8,
            "smoke replay pending capacity");
        var end = SmokePrepare(new CannonbalrogSmokeCodec.Frame { EnemyId = 9, Sequence = 1, Ended = true });
        Check(SmokeDeliver(replay, end, 1.01f, false, out frame) && frame != null && frame.Ended
            && replay.PendingCount == 8, "smoke replay end bypasses full pending slots");
        replay.Expire(1.26f);
        Check(replay.PendingCount == 0 && replay.RetainedBytes == CannonbalrogSmokeReplay.DecoderBytes,
            "smoke replay all pending capacity released");

        // Retain complete maximum-sized frames at one timestamp so only the
        // byte budget, not the clock or owner count, limits admission.
        replay.Clear();
        int accepted = 0;
        bool bounded = true;
        for (ushort id = 0; id < 32; id++)
        {
            if (SmokeDeliver(replay, SmokePrepare(SmokeFrame(id, 1, 5000)), 1, false, out frame)) accepted++;
            bounded &= replay.RetainedBytes <= CannonbalrogSmokeReplay.MaxBytes;
        }
        Check(bounded && accepted > 1 && accepted < 32 && replay.PendingCount == 0,
            "smoke replay memory includes decoded publications");
        Console.WriteLine("SMOKE-REPLAY-CAPACITY complete=" + accepted + " bytes=" + replay.RetainedBytes);
        byte[] oversizedPending = full.Packet(0, SmokeRevision);
        Word(oversizedPending, 8, 2); SmokeHalf(oversizedPending, 12, 31);
        Word(oversizedPending, 20, CannonbalrogSmokeCodec.MaxEncodedSize);
        SmokeHalf(oversizedPending, 16, CannonbalrogSmokeWire.MaxChunks);
        int before = replay.RetainedBytes;
        Check(SmokeValid(oversizedPending) && SmokeReject(replay, oversizedPending, 1)
            && replay.PendingCount == 0 && replay.RetainedBytes == before,
            "smoke replay pending budget before allocation");
        replay.Clear();
        Check(replay.RetainedBytes == CannonbalrogSmokeReplay.DecoderBytes,
            "smoke replay clear accounting after full capacity");
        Check(SmokeDeliver(replay, SmokePrepare(SmokeFrame(0, 1, 0)), .1f, false, out frame),
            "smoke replay clear restores admission");
    }
}
