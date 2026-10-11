using System;
using System.Linq;
using EtgMultiplayer;
using UnityEngine;
using U = UnityEngine.Object;

public static partial class DemonWallDeathTests
{
    private const byte WallRevision = WireProtocol.Revision;
    private static DemonWallDeathWire.Frame WallFrame(ushort enemy = 7, uint sequence = 1)
    {
        var parts = new DemonWallDeathWire.Part[7];
        for (int i = 0; i < parts.Length; i++)
            parts[i] = new DemonWallDeathWire.Part {
                Present = true, Visible = i % 2 == 0, FlipX = true, FlipY = true, Perpendicular = true,
                MaterialKey = (uint)(i + 1), SpriteId = 70000 + i, Layer = 31 - i,
                SortingLayer = int.MinValue + i, SortingOrder = int.MaxValue - i,
                Position = new Vector3(i + .25f, -8192.125f, BitConverter.ToSingle(new byte[] { 0, 0, 0, 128 }, 0)),
                Rotation = new Quaternion(.1f, .2f, -.3f, .9f),
                TransformScale = new Vector3(-1.25f, 2.5f, -3.75f),
                SpriteScale = new Vector3(4.5f, -5.25f, 6.125f),
                Color = new Color(4, -2, .25f, .75f), Height = BitConverter.ToSingle(new byte[] { 1, 0, 0, 0 }, 0)
            };
        return new DemonWallDeathWire.Frame { Enemy = enemy, Sequence = sequence, Parts = parts };
    }
    private static bool SameFloat(float a, float b) { return BitConverter.GetBytes(a).SequenceEqual(BitConverter.GetBytes(b)); }
    private static float[] WallFloats(DemonWallDeathWire.Part p)
    {
        return new[] { p.Position.x, p.Position.y, p.Position.z, p.Rotation.x, p.Rotation.y, p.Rotation.z, p.Rotation.w,
            p.TransformScale.x, p.TransformScale.y, p.TransformScale.z, p.SpriteScale.x, p.SpriteScale.y, p.SpriteScale.z,
            p.Color.r, p.Color.g, p.Color.b, p.Color.a, p.Height };
    }
    private static bool InvalidWall(byte[] data)
    {
        try {
            DemonWallDeathWire.Frame frame;
            return !DemonWallDeathWire.Validate(data, WallRevision)
                && !DemonWallDeathWire.TryRead(data, WallRevision, out frame) && frame == null;
        } catch { return false; }
    }
    private static byte[] WallPacket(ushort enemy, uint sequence, bool ended = false)
    {
        var frame = WallFrame(enemy, sequence);
        if (ended) { frame.Ended = true; frame.Parts = null; }
        return DemonWallDeathWire.Encode(frame, WallRevision);
    }
    private static bool WallReceive(DemonWallDeathReplay replay, byte[] data, float time)
    {
        DemonWallDeathWire.Frame frame;
        try { return replay.Receive(data, WallRevision, time, out frame); } catch { return false; }
    }
    private static void WallWireCases()
    {
        var source = WallFrame(ushort.MaxValue, uint.MaxValue);
        byte[] data = DemonWallDeathWire.Encode(source, WallRevision);
        DemonWallDeathWire.Frame decoded;
        bool read = DemonWallDeathWire.TryRead(data, WallRevision, out decoded);
        Check(read && data.Length == 660 && data.Length <= WireProtocol.MaxInnerPayload
            && decoded.Enemy == ushort.MaxValue && decoded.Sequence == uint.MaxValue && !decoded.Ended,
            "wire complete frame");
        byte previousRevision = (byte)(WallRevision - 1);
        byte[] previous = DemonWallDeathWire.Encode(source, previousRevision);
        Check(data[5] == WireProtocol.Revision && InvalidWall(previous), "wire previous revision rejected");
        DemonWallDeathWire.Frame rejected;
        Check(!DemonWallDeathWire.TryRead(data, previousRevision, out rejected) && rejected == null,
            "wire current revision rejected by previous peer");
        var previousReplay = new DemonWallDeathReplay();
        Check(!WallReceive(previousReplay, previous, 1) && previousReplay.Count == 0,
            "wire previous revision allocates no replay owner");
        var previousEnd = new DemonWallDeathWire.Frame { Enemy = 7, Sequence = 1, Ended = true };
        Check(InvalidWall(DemonWallDeathWire.Encode(previousEnd, previousRevision)),
            "wire previous terminal revision rejected");
        for (int i = 0; i < 7; i++) {
            var a = source.Parts[i]; var b = read ? decoded.Parts[i] : new DemonWallDeathWire.Part();
            Check(b.Present && b.Visible == a.Visible && b.FlipX && b.FlipY && b.Perpendicular
                && b.MaterialKey == a.MaterialKey && b.SpriteId == a.SpriteId && b.Layer == a.Layer
                && b.SortingLayer == a.SortingLayer && b.SortingOrder == a.SortingOrder, "wire metadata " + i);
            float[] expected = WallFloats(a), actual = WallFloats(b);
            bool exact = true;
            for (int n = 0; n < expected.Length; n++)
                exact &= SameFloat(expected[n], actual[n])
                    && SameFloat(expected[n], BitConverter.ToSingle(data, 16 + i * 92 + 20 + 4 * n));
            Check(exact, "wire exact floats " + i);
        }
        source.Parts[5] = new DemonWallDeathWire.Part();
        data = DemonWallDeathWire.Encode(source, WallRevision);
        read = DemonWallDeathWire.TryRead(data, WallRevision, out decoded);
        Check(read && !decoded.Parts[5].Present && !decoded.Parts[1].Visible && decoded.Parts[1].Present,
            "wire hidden versus absent");
        byte[] end = WallPacket(0, 1, true);
        Check(DemonWallDeathWire.TryRead(end, WallRevision, out decoded) && end.Length == 16
            && decoded.Ended && decoded.Parts == null && decoded.Enemy == 0, "wire terminal frame");
        Check(InvalidWall(null), "wire null");
        Check(Enumerable.Range(0, data.Length).All(n => InvalidWall(data.Take(n).ToArray())), "wire all truncations");
        Check(InvalidWall(data.Concat(new byte[] { 0 }).ToArray()), "wire trailing bytes");
        Action<byte[]>[] corrupt = {
            d => d[0] ^= 1, d => d[4] ^= 1, d => d[5] ^= 1, d => d[6] = 2,
            d => d[7] = 1, d => d[10] = 5, d => d[11] = 1,
            d => Array.Clear(d, 12, 4), d => d[16] |= 32, d => d[17] = 32,
            d => d[18] = 1, d => d[19] = 1, d => d[23] |= 128,
            d => Array.Clear(d, 24, 4), d => d[16 + 5 * 92] = 2,
            d => d[16 + 5 * 92 + 91] = 1
        };
        for (int i = 0; i < corrupt.Length; i++) {
            byte[] bad = (byte[])data.Clone(); corrupt[i](bad);
            Check(InvalidWall(bad), "wire invalid field " + i);
        }
        bool floatsRejected = true;
        foreach (float value in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
            for (int i = 0; i < 6; i++)
                for (int n = 20; n < 92; n += 4) {
                    byte[] bad = DemonWallDeathWire.Encode(WallFrame(), WallRevision);
                    Array.Copy(BitConverter.GetBytes(value), 0, bad, 16 + i * 92 + n, 4);
                    floatsRejected &= InvalidWall(bad);
                }
        Check(floatsRejected, "wire all nonfinite fields");
        end[10] = 6; Check(InvalidWall(end), "wire terminal count");
        end = WallPacket(0, 1, true).Concat(new byte[92]).ToArray();
        Check(InvalidWall(end), "wire terminal payload");
        Check(DemonWallDeathWire.Encode(null, WallRevision) == null, "wire encode null");
        var invalid = WallFrame(); invalid.Sequence = 0;
        Check(DemonWallDeathWire.Encode(invalid, WallRevision) == null, "wire encode sequence");
        invalid = WallFrame(); invalid.Parts = new DemonWallDeathWire.Part[5];
        Check(DemonWallDeathWire.Encode(invalid, WallRevision) == null, "wire encode count");
        invalid = WallFrame(); invalid.Ended = true;
        Check(DemonWallDeathWire.Encode(invalid, WallRevision) == null, "wire encode terminal shape");
        Action<DemonWallDeathWire.Frame>[] badFrames = {
            f => f.Parts[0].MaterialKey = 0, f => f.Parts[0].SpriteId = -1,
            f => f.Parts[0].Layer = -1, f => f.Parts[0].Layer = 32,
            f => f.Parts[0].Height = float.NaN, f => f.Parts[0].Present = false
        };
        for (int i = 0; i < badFrames.Length; i++) {
            invalid = WallFrame(); badFrames[i](invalid);
            Check(DemonWallDeathWire.Encode(invalid, WallRevision) == null, "wire encode invalid " + i);
        }
        var native = new Fixture();
        native.sprites[0].transform.position = new Vector3(1, 2, 3);
        native.sprites[0].transform.rotation = new Quaternion(.1f, .2f, .3f, .9f);
        native.sprites[0].transform.lossyScale = new Vector3(-2, 3, 4);
        native.sprites[0].scale = new Vector3(5, -6, 7);
        native.sprites[0].color = new Color(2, -1, .5f, .4f);
        native.sprites[0].HeightOffGround = -1.5f;
        native.sprites[0].FlipX = native.sprites[0].FlipY = native.sprites[0].IsPerpendicular = true;
        var sampler = new DemonWallDeathSampler(native.actor); sampler.Sample(1);
        int calls = 0;
        Check(DemonWallDeathWire.Capture(9, 12, sampler.Current, delegate(int i, DemonWallDeathSampler.SpriteState s) {
            calls++; return s.Material == native.sprites[i].renderer.sharedMaterial ? (uint)(100 + i) : 0;
        }, out decoded) && calls == 6 && decoded.Parts[5].MaterialKey == 105, "wire capture material mapping");
        Check(decoded != null && WallFloats(decoded.Parts[0]).SequenceEqual(new[] {
            1f, 2f, 3f, .1f, .2f, .3f, .9f, -2f, 3f, 4f, 5f, -6f, 7f, 2f, -1f, .5f, .4f, -1.5f
        }) && decoded.Parts[0].FlipX && decoded.Parts[0].FlipY && decoded.Parts[0].Perpendicular,
            "wire capture full pose");
        Check(!DemonWallDeathWire.Capture(9, 0, sampler.Current, (i, s) => 1, out decoded), "wire capture zero sequence");
        DemonWallDeathWire.Capture(9, 12, sampler.Current, (i, s) => (uint)(100 + i), out decoded);
        var owned = decoded; native.sprites[0].spriteId = 40; sampler.Sample(2); sampler.Sample(3);
        Check(owned != null && owned.Parts[0].SpriteId == 0, "wire capture owns borrowed sample");
        Check(!DemonWallDeathWire.Capture(9, 13, sampler.Current, (i, s) => 0, out decoded) && decoded == null,
            "wire unmapped material rejected");
        sampler.Current.Parts[0].Collection = new tk2dSpriteCollectionData { name = "other" };
        Check(!DemonWallDeathWire.Capture(9, 13, sampler.Current, (i, s) => 1, out decoded), "wire capture collection");
        sampler.Sample(4); sampler.Current.Parts[0].Material = null;
        Check(!DemonWallDeathWire.Capture(9, 13, sampler.Current, (i, s) => 1, out decoded), "wire capture material");
        sampler.Sample(5); sampler.Current.SampledAt = float.PositiveInfinity;
        Check(!DemonWallDeathWire.Capture(9, 13, sampler.Current, (i, s) => 1, out decoded), "wire capture clock");
        sampler.Sample(6); sampler.Current.Parts[0].Present = false;
        Check(!DemonWallDeathWire.Capture(9, 13, sampler.Current, (i, s) => 1, out decoded), "wire capture absent visible");
        sampler.Sample(7); sampler.Current.Ended = true;
        Check(!DemonWallDeathWire.Capture(9, 13, sampler.Current, (i, s) => 1, out decoded), "wire capture terminal shape");
        U.Destroy(native.root); sampler.Sample(8);
        Check(DemonWallDeathWire.Capture(9, 14, sampler.Current, null, out decoded)
            && decoded.Ended && decoded.Parts == null, "wire capture root end");
    }

    private static void WallReplayCases()
    {
        var replay = new DemonWallDeathReplay(); DemonWallDeathWire.Frame frame; float received;
        Check(WallReceive(replay, WallPacket(7, 5), 1)
            && replay.TryGet(7, out frame, out received) && received == 1, "replay initial publication");
        Check(!WallReceive(replay, WallPacket(7, 5), 1.2f)
            && replay.TryGet(7, out frame, out received) && received == 1, "replay duplicate no renewal");
        Check(!WallReceive(replay, WallPacket(7, 4), 1.21f)
            && !WallReceive(replay, WallPacket(7, 5 + 0x80000000U), 1.22f), "replay older and half range");
        replay.Expire(1.36f);
        Check(!replay.TryGet(7, out frame, out received) && replay.Count == 1
            && !WallReceive(replay, WallPacket(7, 5), 1.37f), "replay expiry preserves sequence");
        Check(WallReceive(replay, WallPacket(7, 6), 1.4f)
            && replay.TryGet(7, out frame, out received) && frame.Sequence == 6, "replay newer resumes");
        Check(WallReceive(replay, WallPacket(7, 7, true), 1.5f)
            && !replay.TryGet(7, out frame, out received)
            && !WallReceive(replay, WallPacket(7, 8), 1.6f), "replay end never resurrects");
        replay.Clear();
        Check(WallReceive(replay, WallPacket(7, uint.MaxValue), 0)
            && WallReceive(replay, WallPacket(7, 1), .01f), "replay wrap and clear");
        replay.Retire(7);
        Check(!WallReceive(replay, WallPacket(7, 2), .02f)
            && !replay.TryGet(7, out frame, out received), "replay retirement releases");
        replay.Clear(); replay.Retire(0);
        Check(!WallReceive(replay, WallPacket(0, 1), 0), "replay early retirement");
        replay.Clear();
        bool capacity = true;
        for (ushort i = 0; i < 32; i++) capacity &= WallReceive(replay, WallPacket(i, 1), 0);
        Check(capacity && replay.Count == 32 && !WallReceive(replay, WallPacket(32, 1), 0)
            && !replay.Retire(32) && WallReceive(replay, WallPacket(0, 2), 0), "replay bounded owners");
        replay.Expire(1);
        Check(replay.Count == 32 && !WallReceive(replay, WallPacket(32, 1), 1), "replay expired slots retained");
        replay.Clear();
        foreach (float bad in new[] { -1f, float.NaN, float.PositiveInfinity, float.NegativeInfinity }) {
            Check(!WallReceive(replay, WallPacket(1, 1), bad) && replay.Count == 0, "replay invalid initial clock");
        }
        WallReceive(replay, WallPacket(1, 1), 2);
        foreach (float bad in new[] { 1f, float.NaN, float.PositiveInfinity, float.NegativeInfinity }) {
            Check(!WallReceive(replay, WallPacket(1, 2), bad)
                && replay.TryGet(1, out frame, out received) && frame.Sequence == 1 && received == 2,
                "replay invalid clock unchanged");
            replay.Expire(bad);
        }
        Check(replay.TryGet(1, out frame, out received)
            && WallReceive(replay, WallPacket(1, 2), 2), "replay invalid expiry unchanged");
        byte[] malformed = WallPacket(2, 1); malformed[7] = 1;
        Check(!WallReceive(replay, malformed, 10) && replay.Count == 1
            && WallReceive(replay, WallPacket(1, 3), 2.1f), "replay malformed no admission or clock");
        replay.Expire(2.4f); Check(replay.TryGet(1, out frame, out received), "replay fresh retained");
        replay.Expire(2.5f); Check(!replay.TryGet(1, out frame, out received), "replay stale released");
        replay.Clear(); WallReceive(replay, WallPacket(1, 1), 0);
        Check(!WallReceive(replay, WallPacket(1, 1), .4f)
            && !replay.TryGet(1, out frame, out received), "replay ingress expires before duplicate");
        replay.Clear(); byte[] packet = WallPacket(1, 1);
        WallReceive(replay, packet, 0); replay.TryGet(1, out frame, out received);
        Array.Clear(packet, 0, packet.Length);
        Check(frame != null && frame.Parts[0].MaterialKey == 1 && frame.Sequence == 1, "replay owns decoded packet");
    }
}
