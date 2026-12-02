using System;
using System.Collections.Generic;
using Old = LegacyBRange.EtgMultiplayer;
using New = CandidateBRange.EtgMultiplayer;
using RangeFixture;
using UnityEngine;

namespace CandidateBRange.EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte ProtocolRevision = WireProtocol.Revision;

        internal static bool Probe(byte[] data, int offset, int length, byte opcode, out bool valid)
        { return TryValidateBWorldRange(data, offset, length, opcode, out valid); }
    }
}

public static class BWorldRange2096Tests
{
    private const byte Revision = New.WireProtocol.Revision;
    private const int Offset = 37, Iterations = 20000;
    private static int comparisons, samples;
    private static readonly HashSet<byte> opcodes = new HashSet<byte>();

    public static void Run()
    {
        var dagger = new New.DaggerReticleWire.Frame { Sequence = 1, Lines = new[] {
            new New.DaggerReticleWire.Line { Id = 1, Collection = 3, Kind = New.DaggerReticleWire.Rat },
            new New.DaggerReticleWire.Line { Id = 2, Collection = 3, Kind = New.DaggerReticleWire.Knife } } };
        var charge = new New.BeholsterChargeWire.Frame { Sequence = 1, Sprites = new[] {
            new New.BeholsterChargeWire.Sprite { Id = 1, Collection = 3, Kind = New.BeholsterChargeWire.Up } } };
        Probe(New.EnemyLaserWire.Encode(new New.EnemyLaserWire.Frame { Sequence = 1, Flags = New.EnemyLaserWire.Visible,
            Collection = 5, Length = 1024, Width = 4 }, Revision), 40);
        Probe(New.DaggerReticleWire.Encode(dagger, Revision), 14);
        Probe(New.BeholsterChargeWire.Encode(charge, Revision), 15);
        Probe(New.EnemyExplosionWire.Encode(new New.EnemyExplosionWire.Frame { Kind = New.EnemyExplosionWire.Blast,
            Enemy = new Guid("98ff0922-8a02-4cb9-8b5f-6e99ef55f7e7"), Sequence = 1, CreatedMs = uint.MaxValue, SentMs = 5 }, Revision), 35, 2);
        Probe(New.EnemyExplosionWire.Encode(new New.EnemyExplosionWire.Frame { Kind = New.EnemyExplosionWire.Pulse }, Revision), 8, 1);
        Probe(New.StatueEyeWire.Encode(charge, Revision), 26, New.BeholsterChargeWire.Down);
        var nodes = new New.StatueTrailWire.TrailNode[4];
        for (int index = 0; index < nodes.Length; index++) nodes[index] = new New.StatueTrailWire.TrailNode {
            Id = (uint)index + 1, StartWidth = 1, WidthMultiplier = 1, MaterialIndex = 1, WorldPoints = new float[45 * 3] };
        byte[][] trail = New.StatueTrailWire.Encode(new New.StatueTrailWire.Frame { Sequence = 1, Trails = nodes,
            Materials = new[] { "trail-材質" } }, Revision);
        Require(trail != null && trail.Length > 1, "trail must use multipart packets");
        foreach (byte[] packet in trail) Probe(packet, 19);
        byte[] replacement = Changed(trail[0], trail[0].Length - 2, 0xff);
        SweepExtra(replacement, true, "legacy UTF-8 replacement in trail table");
        Old.StatueTrailWire.Frame oldTrail; New.StatueTrailWire.Frame newTrail;
        byte oldIndex, oldCount, newIndex, newCount; string[] oldMaterials, newMaterials;
        Require(Old.StatueTrailWire.TryReadChunk(replacement, Revision, out oldTrail, out oldIndex, out oldCount, out oldMaterials), "legacy trail decode");
        Require(New.StatueTrailWire.TryReadChunk(replacement, Revision, out newTrail, out newIndex, out newCount, out newMaterials)
            && oldIndex == newIndex && oldCount == newCount && oldMaterials[0] == newMaterials[0]
            && oldTrail.Trails[0].PointCount == newTrail.Trails[0].PointCount, "materializing trail decoder keeps its values");
        var gull = new New.GullOutroWire.Part[24];
        for (int index = 0; index < gull.Length; index++) gull[index] = new New.GullOutroWire.Part { Id = (byte)index, Collection = 1 };
        foreach (byte[] packet in New.GullOutroWire.Encode(new New.GullOutroWire.Frame { Sequence = 1, Parts = gull }, Revision))
            Probe(packet, 17, 32);
        Probe(New.RoomLightingWire.Encode(Revision, 1, 0, 10, New.RoomLightingWire.Active,
            new[] { 1f, 8f, 4f, 1f, 1f, 0f, 0.5f, 1f }), 5, New.RoomLightingWire.Dark);
        Bashellisk();
        Mimic();
        Dragun();
        MineFlayer();
        Smoke();
        var demonParts = new New.DemonWallDeathWire.Part[New.DemonWallDeathWire.PartCount];
        demonParts[0] = new New.DemonWallDeathWire.Part { Present = true, MaterialKey = 1, Visible = true, SpriteId = 2 };
        Probe(New.DemonWallDeathWire.Encode(new New.DemonWallDeathWire.Frame { Sequence = 1, Parts = demonParts }, Revision), 17, 32);
        Probe(New.DemonWallDeathWire.Encode(new New.DemonWallDeathWire.Frame { Sequence = 1, Ended = true }, Revision), 10);
        foreach (byte opcode in new byte[] { 0xAF, 0xB3, 0xB4, 0xBF, 0xC0 })
        {
            bool valid;
            Require(!New.EtgMultiplayerPlugin.Probe(null, 0, 0, opcode, out valid) && !valid,
                "dispatch must not claim opcodes already owned elsewhere: " + opcode);
        }
        Require(opcodes.Count == 13, "all fallback opcodes must be exercised");
        Console.WriteLine("B_WORLD_RANGE_PASS opcode_count={0} samples={1} comparisons={2} calls_per_measurement={3}",
            opcodes.Count, samples, comparisons, Iterations);
    }

    private static void Bashellisk()
    {
        var part = new New.BashelliskDeathWire.Part { Id = 3, Collection = 4, Kind = New.BashelliskDeathWire.KindParticle,
            Seed = 0x7FC00000, Age = 1 };
        var frame = new New.BashelliskDeathWire.Frame { Sequence = 1, Parts = new[] { part } };
        Probe(New.BashelliskDeathWire.Encode(frame, Revision)[0], 27);
        part.Kind = New.BashelliskDeathWire.KindClippedSprite;
        part.Flags = New.BashelliskDeathWire.FlagRuntimePresentation;
        part.HasPresentation = true;
        part.ClipTop = 0.875f;
        part.Material = new New.BashelliskDeathWire.MaterialState { Kind = 1, Queue = -1 };
        byte[] material = New.BashelliskDeathWire.Encode(frame, Revision)[0];
        int invalidAt = New.BashelliskDeathWire.HeaderSize + New.BashelliskDeathWire.RecordSize + 18;
        Probe(material, invalidAt, 2);
        byte[] invalid = Changed(material, invalidAt, 2);
        Require(!Old.BashelliskDeathWire.Valid(invalid, Revision) && !New.BashelliskDeathWire.Valid(invalid, Revision)
            && Old.BashelliskDeathWire.LastRejection == New.BashelliskDeathWire.LastRejection, "handler diagnostic retains the original text");
        string rejection = New.BashelliskDeathWire.LastRejection;
        Require(!Evaluate(material[4], Pad(invalid), invalid.Length, false)
            && New.BashelliskDeathWire.LastRejection == rejection, "silent range gate leaves handler diagnostics alone");
        frame.Ended = true;
        frame.Parts = new New.BashelliskDeathWire.Part[0];
        Probe(New.BashelliskDeathWire.Encode(frame, Revision)[0], 19);
    }

    private static void Mimic()
    {
        var frame = new New.MimicBeamWire.Frame { Sequence = 1, Flags = New.MimicBeamWire.Visible, Collection = 5,
            SortingLayerName = "Foreground", Vertices = new New.MimicBeamVertex[48], Indices = new ushort[6] };
        frame.Vertices[47].X = -512f;
        for (int index = 0; index < New.MimicBeamWire.FragmentCount(frame); index++)
        {
            byte[] packet = New.MimicBeamWire.Encode(frame, Revision, index);
            Probe(packet, 50, 255);
            if (index == 0)
                SweepExtra(Changed(Changed(packet, New.MimicBeamWire.HeaderSize + 14, 0), New.MimicBeamWire.HeaderSize + 15, 128),
                    false, "quantized normal -32768 rejected");
        }
        frame.Flags = 0;
        Probe(New.MimicBeamWire.Encode(frame, Revision, 0), 80);
    }

    private static void Dragun()
    {
        var parts = new New.DragunIntroWire.Part[18];
        for (int index = 0; index < parts.Length; index++) parts[index] = new New.DragunIntroWire.Part {
            Kind = New.DragunIntroWire.KindParticle, Id = (ushort)(index + 1), Collection = 1, Age = 3, Seed = uint.MaxValue, Layer = 22 };
        foreach (byte[] packet in New.DragunIntroWire.Encode(new New.DragunIntroWire.Frame { Sequence = 1, Parts = parts }, Revision))
            Probe(packet, 26, 32);
    }

    private static void MineFlayer()
    {
        var frame = new New.MineFlayerTrailWire.Frame { Sequence = 1, ProjectileId = 9, Mesh = new MineFlayerTrailSampler.Snapshot {
            Visible = true, Count = 34, Positions = new Vector3[34], UV = new Vector2[34], Colors = new Color[34] } };
        byte[][] packets;
        Require(New.MineFlayerTrailWire.TryEncode(frame, Revision, out packets), "encode Mine Flayer");
        foreach (byte[] packet in packets) Probe(packet, 30, 32);
        frame.Mesh = null;
        frame.Ended = true;
        Require(New.MineFlayerTrailWire.TryEncode(frame, Revision, out packets), "encode Mine Flayer end");
        Probe(packets[0], 24);
    }

    private static void Smoke()
    {
        var codec = new New.CannonbalrogSmokeCodec();
        New.CannonbalrogSmokeWire.Prepared prepared;
        Require(New.CannonbalrogSmokeWire.TryPrepare(codec, new New.CannonbalrogSmokeCodec.Frame { Sequence = 1, Ended = true }, out prepared), "encode smoke end");
        Probe(prepared.Packet(0, Revision), 19);
        var systems = new[] { new CannonbalrogSmokeSampler.SystemSnapshot(300), new CannonbalrogSmokeSampler.SystemSnapshot(0),
            new CannonbalrogSmokeSampler.SystemSnapshot(0) };
        systems[0].Visible = true;
        systems[0].Count = systems[0].Particles.Length;
        var random = new Random(27);
        for (int index = 0; index < systems[0].Count; index++) systems[0].Particles[index] = new CannonbalrogSmokeSampler.Particle {
            Seed = (uint)random.Next(), StartLifetime = 1f, Position = new Vector3(random.Next(), random.Next(), random.Next()) };
        Require(New.CannonbalrogSmokeWire.TryPrepare(codec, new New.CannonbalrogSmokeCodec.Frame { Sequence = 1, Systems = systems }, out prepared)
            && prepared.Chunks > 1, "encode multipart smoke");
        Probe(prepared.Packet(0, Revision), 19);
        Probe(prepared.Packet(prepared.Chunks - 1, Revision), 19);
    }

    private static bool Legacy(byte opcode, byte[] packet)
    {
        switch (opcode)
        {
            case 0xB0: return Old.EnemyLaserWire.Valid(packet, Revision);
            case 0xB1: return Old.DaggerReticleWire.Valid(packet, Revision);
            case 0xB2: return Old.BeholsterChargeWire.Valid(packet, Revision);
            case 0xB5: return Old.EnemyExplosionWire.Valid(packet, Revision);
            case 0xB6: return Old.StatueEyeWire.Valid(packet, Revision);
            case 0xB7: return Old.GullOutroWire.Valid(packet, Revision);
            case 0xB8: return Old.RoomLightingWire.Valid(packet, Revision);
            case 0xB9: return Old.BashelliskDeathWire.Valid(packet, Revision);
            case 0xBA: return Old.MimicBeamWire.Valid(packet, Revision);
            case 0xBB: return Old.DragunIntroWire.Valid(packet, Revision);
            case 0xBC: return Old.MineFlayerTrailWire.Validate(packet, Revision);
            case 0xBD: return Old.CannonbalrogSmokeWire.Validate(packet, Revision);
            case 0xBE: return Old.DemonWallDeathWire.Validate(packet, Revision);
            default: throw new ArgumentOutOfRangeException("opcode");
        }
    }

    private static void Probe(byte[] packet, int invalidAt, byte invalidByte = 1)
    {
        Require(packet != null, "real encoder must produce a packet");
        byte opcode = packet[4];
        opcodes.Add(opcode);
        byte[] invalid = Changed(packet, invalidAt, invalidByte);
        SweepExtra(packet, true, "encoder packet");
        SweepExtra(invalid, false, "explicit invalid field");
        for (int length = 0; length < packet.Length; length++)
        {
            byte[] prefix = new byte[length];
            Buffer.BlockCopy(packet, 0, prefix, 0, length);
            Compare(opcode, prefix);
        }
        for (int index = 0; index < packet.Length; index++)
        {
            Compare(opcode, Changed(packet, index, (byte)(packet[index] ^ 0x80)));
            Compare(opcode, Changed(packet, index, (byte)(packet[index] ^ 0x01)));
        }
        byte[] extended = new byte[packet.Length + 1];
        Buffer.BlockCopy(packet, 0, extended, 0, packet.Length);
        Compare(opcode, extended);
        long oldAccepted = Measure(opcode, Pad(packet), packet.Length, true, true);
        long newAccepted = Measure(opcode, Pad(packet), packet.Length, true, false);
        long oldRejected = Measure(opcode, Pad(invalid), invalid.Length, false, true);
        long newRejected = Measure(opcode, Pad(invalid), invalid.Length, false, false);
        Require(newAccepted == 0 && newRejected == 0, "zero-byte budget for " + opcode.ToString("X2"));
        Console.WriteLine("0x{0:X2} len={1} accept={2}->{3} B reject={4}->{5} B", opcode, packet.Length,
            oldAccepted, newAccepted, oldRejected, newRejected);
        samples++;
    }

    private static long Measure(byte opcode, byte[] padded, int length, bool expected, bool baseline)
    {
        for (int index = 0; index < 5000; index++) Evaluate(opcode, padded, length, baseline);
        int accepted = 0;
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int index = 0; index < Iterations; index++) if (Evaluate(opcode, padded, length, baseline)) accepted++;
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        Require(accepted == (expected ? Iterations : 0), "allocation sample must exercise requested result");
        return bytes;
    }

    private static bool Evaluate(byte opcode, byte[] padded, int length, bool baseline)
    {
        if (baseline)
        {
            var copy = new byte[length];
            Buffer.BlockCopy(padded, Offset, copy, 0, length);
            return Legacy(opcode, copy);
        }
        bool valid;
        if (!New.EtgMultiplayerPlugin.Probe(padded, Offset, length, opcode, out valid)) throw new InvalidOperationException("opcode not handled");
        return valid;
    }

    private static void SweepExtra(byte[] packet, bool expected, string label)
    {
        Require(Legacy(packet[4], packet) == expected, label);
        Compare(packet[4], packet);
    }

    private static void Compare(byte opcode, byte[] packet)
    {
        bool expected = Legacy(opcode, packet), valid;
        Require(New.EtgMultiplayerPlugin.Probe(packet, 0, packet.Length, opcode, out valid) && valid == expected, "offset 0 parity " + opcode.ToString("X2"));
        Require(Evaluate(opcode, Pad(packet), packet.Length, false) == expected, "nonzero offset parity " + opcode.ToString("X2"));
    }

    private static byte[] Pad(byte[] packet)
    {
        var padded = new byte[Offset + packet.Length + 5];
        for (int index = 0; index < Offset; index++) padded[index] = 0xff;
        Buffer.BlockCopy(packet, 0, padded, Offset, packet.Length);
        padded[padded.Length - 1] = 1;
        return padded;
    }

    private static byte[] Changed(byte[] packet, int index, byte value)
    {
        var copy = (byte[])packet.Clone();
        copy[index] = value;
        return copy;
    }

    private static void Require(bool condition, string message)
    {
        comparisons++;
        if (!condition) throw new InvalidOperationException(message);
    }
}

namespace UnityEngine
{
    public struct Vector2 { public float x, y; public Vector2(float x, float y) { this.x = x; this.y = y; } }
    public struct Vector3 { public float x, y, z; public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; } }
    public struct Quaternion
    {
        public float x, y, z, w;
        public Quaternion(float x, float y, float z, float w) { this.x = x; this.y = y; this.z = z; this.w = w; }
    }
    public struct Color { public float r, g, b, a; public Color(float r, float g, float b, float a) { this.r = r; this.g = g; this.b = b; this.a = a; } }
    public struct Color32 { public byte r, g, b, a; public Color32(byte r, byte g, byte b, byte a) { this.r = r; this.g = g; this.b = b; this.a = a; } }
}

namespace RangeFixture
{
    public sealed partial class MineFlayerTrailSampler
    {
        public const int MaxVertices = 2048;
        public sealed class Snapshot
        {
            public bool Visible;
            public int Count, Layer, SortingLayer, SortingOrder;
            public Vector3[] Positions;
            public Vector2[] UV;
            public Color[] Colors;
        }
    }

    public sealed class DemonWallDeathSampler
    {
        public const string CollectionName = "Boss_Demonwall_Collection", ShadowCollectionName = "Shadow_Collection";
        public enum Part { Body, DeathEyes, DeathOil, Eyes, Mouth, Spew, Shadow }
        public sealed class CollectionIdentity { public string name; }
        public struct SpriteState
        {
            public bool Present, Visible, FlipX, FlipY, Perpendicular;
            public int SpriteId, Layer, SortingLayer, SortingOrder;
            public CollectionIdentity Collection;
            public object Material;
            public Vector3 Position, TransformScale, SpriteScale;
            public Quaternion Rotation;
            public Color Color;
            public float Height;
        }
        public sealed class Frame { public float SampledAt; public bool Ended; public SpriteState[] Parts; }
    }

    public static class CannonbalrogSmokeResources
    {
        internal static int Capacity(int kind) { return kind == 1 ? 1000 : 5000; }
    }

    public sealed class CannonbalrogSmokeSampler
    {
        public struct Particle
        {
            public Vector3 Position;
            public float Size, Rotation, StartLifetime, RemainingLifetime;
            public Color32 Color;
            public uint Seed;
        }
        public sealed class SystemSnapshot
        {
            public bool Visible;
            public Vector3 Position, Euler, Scale;
            public int Count;
            public readonly Particle[] Particles;
            public SystemSnapshot(int capacity) { Particles = new Particle[capacity]; }
        }
    }
}
