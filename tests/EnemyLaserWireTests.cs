using System;
using EtgMultiplayer;

public static class EnemyLaserWireTests
{
    private static int checks, failures;
    private static void Check(bool ok, string name)
    {
        checks++;
        if (!ok) { failures++; Console.WriteLine("FAIL " + name); }
    }
    private static EnemyLaserWire.Frame Frame(ushort id, uint sequence, bool visible)
    {
        return new EnemyLaserWire.Frame { EnemyId = id, Sequence = sequence,
            Flags = visible ? (byte)31 : (byte)0, Collection = visible ? 1234u : 0u,
            SpriteId = 3, X = -1.25f, Y = 0.75f, Z = -0.25f, Angle = 271.25f,
            Length = 480f, Width = 1f, Height = 0.25f, ScaleX = 1.5f, ScaleY = -1f,
            R = 1, G = 128, B = 254, A = 200 };
    }
    private static void FloatAt(byte[] packet, int offset, float value)
    {
        Array.Copy(BitConverter.GetBytes(value), 0, packet, offset, 4);
    }
    private static bool Draw(EnemyLaserWire.Frame frame, float received, float now)
    {
        return EnemyLaserWire.CanDraw(frame, received, now, true, false, true);
    }
    public static int Main()
    {
        byte revision = WireProtocol.Revision;
        EnemyLaserWire.Frame input = Frame(0, 1, true), read;
        byte[] packet = EnemyLaserWire.Encode(input, revision);
        Check(packet != null && EnemyLaserWire.TryRead(packet, revision, out read), "enemy zero is a valid sight owner");
        if (packet == null) return 1;
        EnemyLaserWire.TryRead(packet, revision, out read);
        Check(packet.Length == EnemyLaserWire.PacketSize && packet.Length <= WireProtocol.MaxInnerPayload, "bounded packet budget");
        Check(read.EnemyId == 0 && read.Sequence == 1 && read.Flags == 31, "roundtrip identity and flags");
        Check(read.SpriteId == 3 && read.Collection == 1234, "roundtrip frame identity");
        Check(read.X == -1.25f && read.Y == 0.75f && read.Z == -0.25f && read.Angle == 271.25f, "host muzzle and unquantized angle");
        Check(read.Length == 480f && read.Width == 1f && read.Height == 0.25f, "host clipped length and height");
        Check(read.ScaleX == 1.5f && read.ScaleY == -1f, "world scale roundtrip");
        Check(read.R == 1 && read.G == 128 && read.B == 254 && read.A == 200, "native tint roundtrip");
        Check(WireProtocol.ScopeOf(EnemyLaserWire.MsgEnemyLaser) == WireProtocol.ScopeFloor, "sights are floor scoped");
        Guid session = Guid.NewGuid();
        byte[] wrapped = EnvelopeCodec.Write(packet, WireProtocol.ScopeFloor, 7, 13, session, 42);
        WireEnvelope envelope; string error;
        Check(EnvelopeCodec.TryRead(wrapped, wrapped.Length, out envelope, out error)
            && envelope.Floor == 7 && envelope.SessionEpoch == 13 && envelope.WireSessionId == session
            && envelope.OriginBindingId == 42, "world envelope retains floor session and sender binding");
        Check(EnemyLaserWire.Valid(EnemyLaserWire.Encode(Frame(ushort.MaxValue, 2, true), revision), revision), "full enemy id range");
        Check(!EnemyLaserWire.Valid(null, revision), "null packet rejected");
        for (int n = 0; n < packet.Length; n++)
        {
            byte[] shortPacket = new byte[n]; Array.Copy(packet, shortPacket, n);
            Check(!EnemyLaserWire.Valid(shortPacket, revision), "truncated packet " + n);
        }
        byte[] longPacket = new byte[packet.Length + 1]; Array.Copy(packet, longPacket, packet.Length);
        Check(!EnemyLaserWire.Valid(longPacket, revision), "trailing byte rejected");
        for (int i = 0; i < 4; i++)
        {
            byte[] bad = (byte[])packet.Clone(); bad[i] ^= 1;
            Check(!EnemyLaserWire.Valid(bad, revision), "bad magic " + i);
        }
        byte[] changed = (byte[])packet.Clone(); changed[4] ^= 1;
        Check(!EnemyLaserWire.Valid(changed, revision), "wrong message type rejected");
        changed = (byte[])packet.Clone(); changed[6] = 1;
        Check(!EnemyLaserWire.Valid(changed, revision), "reserved byte rejected");
        changed = (byte[])packet.Clone(); changed[7]--;
        Check(!EnemyLaserWire.Valid(changed, revision), "wrong revision rejected");
        changed = (byte[])packet.Clone(); changed[5] |= 32;
        Check(!EnemyLaserWire.Valid(changed, revision), "unknown flags rejected");
        changed = (byte[])packet.Clone(); Array.Clear(changed, 8, 4);
        Check(!EnemyLaserWire.Valid(changed, revision), "zero sequence rejected");
        changed = (byte[])packet.Clone(); Array.Clear(changed, 16, 4);
        Check(!EnemyLaserWire.Valid(changed, revision), "visible frame needs a collection");
        changed[5] = 0;
        Check(EnemyLaserWire.Valid(changed, revision), "stop frame needs no live resource");
        for (int at = 20; at <= 52; at += 4)
            foreach (float badValue in new float[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, 1e10f, -1e10f })
            {
                changed = (byte[])packet.Clone(); FloatAt(changed, at, badValue);
                Check(!EnemyLaserWire.Valid(changed, revision), "unsafe float " + at + " " + badValue);
            }
        changed = (byte[])packet.Clone(); FloatAt(changed, 36, -1f);
        Check(!EnemyLaserWire.Valid(changed, revision), "negative length rejected");
        FloatAt(changed, 36, 0f);
        Check(EnemyLaserWire.Valid(changed, revision), "zero length is valid at an immediate wall");
        FloatAt(changed, 36, 2049f);
        Check(!EnemyLaserWire.Valid(changed, revision), "excessive length rejected");
        changed = (byte[])packet.Clone(); FloatAt(changed, 40, 0f);
        Check(!EnemyLaserWire.Valid(changed, revision), "zero width rejected");
        FloatAt(changed, 40, 4.1f);
        Check(!EnemyLaserWire.Valid(changed, revision), "excessive width rejected");
        FloatAt(changed, 40, 4f); FloatAt(changed, 36, 2048f);
        Check(!EnemyLaserWire.Valid(changed, revision), "tiled geometry area bounded");
        FloatAt(changed, 36, 1024f);
        Check(EnemyLaserWire.Valid(changed, revision), "bounded wide geometry accepted");
        changed = (byte[])packet.Clone(); FloatAt(changed, 20, 128.1f);
        Check(!EnemyLaserWire.Valid(changed, revision), "excessive relative offset rejected");
        for (int flags = 0; flags < 32; flags++)
        {
            changed = (byte[])packet.Clone(); changed[5] = (byte)flags;
            Check(EnemyLaserWire.Valid(changed, revision), "supported flags " + flags);
        }

        EnemyLaserWire.Replay replay = new EnemyLaserWire.Replay();
        Check(replay.Accept(input, 0f, false), "first sample admitted");
        Check(!replay.Accept(input, 0.3f, false), "duplicate sample rejected");
        Check(replay.Count == 1, "duplicate does not allocate");
        Check(Draw(input, 0f, 0f) && Draw(input, 0f, EnemyLaserWire.StaleAfter), "visible lease including boundary");
        Check(!Draw(input, 0f, EnemyLaserWire.StaleAfter + 0.001f), "lost stop expires sight");
        Check(!Draw(Frame(0, 2, false), 0f, 0f), "stop frame never draws");
        Check(!EnemyLaserWire.CanDraw(input, 0f, 0f, false, false, true), "missing actor never draws");
        Check(!EnemyLaserWire.CanDraw(input, 0f, 0f, true, true, true), "tombstoned actor never draws");
        Check(!EnemyLaserWire.CanDraw(input, 0f, 0f, true, false, false), "hidden actor never draws");
        Check(!Draw(input, 1f, 0f) && !Draw(input, 0f, float.NaN) && !Draw(input, 0f, float.PositiveInfinity), "invalid render clock rejected");
        Check(!replay.Accept(Frame(1, 1, true), 0f, true) && replay.Count == 1, "tombstone packet not stored");
        Check(!replay.Accept(Frame(1, 1, true), float.NaN, false), "invalid receive clock rejected");
        Check(replay.Accept(Frame(0, 2, false), 0.1f, false), "end admitted immediately");
        Check(!replay.Accept(Frame(0, 1, true), 0.11f, false), "late begin cannot revive ended sight");
        Check(!replay.Accept(Frame(0, 2, true), 5f, false), "duplicate cannot refresh an ended lease");
        foreach (var pair in replay.Entries)
            Check(pair.Value.ReceivedAt == 0.1f && !Draw(pair.Value.Frame, pair.Value.ReceivedAt, 0.2f), "duplicate does not extend lease");
        Check(replay.Accept(Frame(0, 3, true), 5f, false), "new attack admitted after end");
        Check(replay.Accept(Frame(1, uint.MaxValue, true), 5f, false), "independent entity watermark");
        Check(replay.Accept(Frame(1, 1, false), 5.1f, false), "sequence wrap advances");
        Check(!replay.Accept(Frame(1, uint.MaxValue, true), 5.2f, false), "prewrap packet rejected after wrap");
        replay.Clear();
        Check(replay.Count == 0 && replay.Accept(Frame(0, 1, true), 6f, false), "floor reset clears watermarks");
        replay.Clear();
        bool bounded = true;
        for (ushort id = 0; id < EnemyLaserWire.MaxTracked; id++)
            bounded &= replay.Accept(Frame(id, 1, true), 0f, false);
        Check(bounded && replay.Count == EnemyLaserWire.MaxTracked, "bounded ledger fills");
        Check(!replay.Accept(Frame(EnemyLaserWire.MaxTracked, 1, true), 0f, false), "ledger overflow rejected");
        Check(replay.Accept(Frame(0, 2, false), 0.1f, false), "existing end accepted at capacity");
        replay.Remove(0);
        Check(replay.Count == EnemyLaserWire.MaxTracked - 1
            && replay.Accept(Frame(EnemyLaserWire.MaxTracked, 1, true), 0.2f, false), "terminal releases ledger slot");
        Console.WriteLine("Enemy laser wire: " + checks + " checks, " + failures + " failures.");
        return failures == 0 ? 0 : 1;
    }
}
