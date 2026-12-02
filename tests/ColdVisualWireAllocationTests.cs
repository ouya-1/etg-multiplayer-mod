using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
    }
}

namespace EtgMultiplayer
{
    internal static class ColdVisualWireAllocationTests
    {
        private const byte Revision = WireProtocol.Revision;
        private const int Iterations = 20000;
        private static int checks, failures;

        private sealed class Trial
        {
            internal readonly string Name;
            internal readonly Func<byte[], byte, bool> Validate;
            internal byte[] Packet;
            internal readonly bool LegacyAllocates;

            internal Trial(string name, Func<byte[], byte, bool> validate, byte[] packet, bool legacyAllocates = true)
            { Name = name; Validate = validate; Packet = packet; LegacyAllocates = legacyAllocates; }
        }

        private static byte[] Dagger(int count)
        {
            var lines = new DaggerReticleWire.Line[count];
            for (int index = 0; index < count; index++)
                lines[index] = new DaggerReticleWire.Line { Id = 0x80000000u + (uint)index,
                    Collection = 0xFEDCBA98u, Kind = (byte)(index % 2 + 1), Sprite = (ushort)(64000 + index), Flags = 7,
                    X = -10000f, Y = 10000f, Z = 0.25f, Angle = -360f, ScaleX = -16f, ScaleY = 16f,
                    Height = 128f, Length = index == 0 ? 0f : 2048f, Width = 16f, A = 77 };
            return DaggerReticleWire.Encode(new DaggerReticleWire.Frame { Enemy = 0, Sequence = uint.MaxValue, Lines = lines }, Revision);
        }

        private static byte[] Charge(int count)
        {
            var sprites = new BeholsterChargeWire.Sprite[count];
            for (int index = 0; index < count; index++)
                sprites[index] = new BeholsterChargeWire.Sprite { Id = uint.MaxValue - (uint)index, Collection = 0x10203040u,
                    Frame = ushort.MaxValue, Kind = (byte)(index % 6 + 1), Flags = 7, X = 10000f, Y = -10000f, Z = -0.5f,
                    Angle = 360f, ScaleX = 16f, ScaleY = -16f, Height = -128f, B = 16 };
            return BeholsterChargeWire.Encode(new BeholsterChargeWire.Frame { Enemy = 0, Sequence = 0x80000000u, Sprites = sprites }, Revision);
        }

        private static byte[][] Death(bool materials, int count, bool ended = false)
        {
            var parts = new BashelliskDeathWire.Part[count];
            for (int index = 0; index < count; index++)
                parts[index] = new BashelliskDeathWire.Part { Id = (ushort)(index == 0 ? 0 : 0xF000 + index),
                    Collection = 0xC001C0DEu, Kind = BashelliskDeathWire.KindSprite, Sprite = 44, ScaleX = -4, SpriteScaleX = 1 };
            if (count >= 2)
            {
                parts[0].Kind = BashelliskDeathWire.KindParticle;
                parts[0].Sprite = 0; parts[0].Age = 1.25f; parts[0].Seed = 0xFFC00000u;
                parts[1].Kind = BashelliskDeathWire.KindClippedSprite;
                parts[1].HasPresentation = true; parts[1].Flags = BashelliskDeathWire.FlagRuntimePresentation;
                parts[1].SortingLayer = -1981987969; parts[1].SortingOrder = -119; parts[1].IgnoreTilt = true;
                parts[1].Layer = 31; parts[1].ClipTop = 0.875f;
                if (materials)
                {
                    parts[1].Material = new BashelliskDeathWire.MaterialState { Kind = 4, MaterialId = 9, Layer = 31,
                        SortingOrder = -119, Queue = 5000, Keywords = 2 | 4, IgnoreTilt = true };
                    parts[1].Material.Values[12] = -0.125f;
                }
            }
            return BashelliskDeathWire.Encode(new BashelliskDeathWire.Frame { Enemy = 33, Sequence = 17, Parts = parts, Ended = ended }, Revision);
        }

        private static IEnumerable<Trial> Trials()
        {
            yield return new Trial("dagger-empty", DaggerReticleWire.Valid, Dagger(0));
            yield return new Trial("dagger-max", DaggerReticleWire.Valid, Dagger(DaggerReticleWire.MaxLines));
            yield return new Trial("charge-empty", BeholsterChargeWire.Valid, Charge(0));
            yield return new Trial("charge-max", BeholsterChargeWire.Valid, Charge(BeholsterChargeWire.MaxSprites));
            yield return new Trial("death-empty", BashelliskDeathWire.Valid, Death(false, 0)[0]);
            yield return new Trial("death-end", BashelliskDeathWire.Valid, Death(false, 0, true)[0]);
            byte[][] legacy = Death(false, BashelliskDeathWire.PerPacket + 1);
            yield return new Trial("death-legacy-full", BashelliskDeathWire.Valid, legacy[0]);
            yield return new Trial("death-legacy-tail", BashelliskDeathWire.Valid, legacy[1]);
            byte[][] materials = Death(true, BashelliskDeathWire.MaterialPerPacket + 1);
            yield return new Trial("death-material-full", BashelliskDeathWire.Valid, materials[0]);
            yield return new Trial("death-material-tail", BashelliskDeathWire.Valid, materials[1]);
            yield return new Trial("blackhole-state", BlackHolePresentationWire.Valid,
                BlackHolePresentationWire.Encode(new BlackHolePresentationWire.Frame { Instance = 7, Sequence = 8, Slot = 2,
                    CoreActive = true, DestroysBullets = true, Center = new Vector2(-5, 2), Radius = 9, RadiusSquared = 81 }, Revision), false);
            yield return new Trial("blackhole-end", BlackHolePresentationWire.Valid,
                BlackHolePresentationWire.Encode(new BlackHolePresentationWire.Frame { Instance = 7, Sequence = 9, Ended = true }, Revision), false);
            yield return new Trial("blackhole-planets", BlackHolePresentationWire.Valid,
                BlackHolePresentationWire.Encode(new BlackHolePresentationWire.Frame { Instance = 7, Sequence = 10, PlanetReport = true,
                    OwnerBinding = 0xF1234567u, OwnerSlot = 3, Planets = int.MaxValue }, Revision), false);
            yield return new Trial("boss-actor-active", BossActorVisualWire.Valid, BossActorVisualWire.Build(
                BossActorVisualWire.BroEnrage, true, 0, 42, Revision, BossActorVisualWire.FaceOut, 1.5f, 2.25f), false);
            yield return new Trial("boss-actor-off", BossActorVisualWire.Valid,
                BossActorVisualWire.Build(BossActorVisualWire.BroEnrage, false, 0, 43, Revision), false);
        }

        private static void Check(bool condition, string name)
        {
            checks++;
            if (condition) return;
            failures++;
            Console.WriteLine("FAIL " + name);
        }

        private static bool Same(byte[] first, byte[] second)
        {
            if (first.Length != second.Length) return false;
            for (int offset = 0; offset < first.Length; offset++) if (first[offset] != second[offset]) return false;
            return true;
        }

        private static void CheckCorpus(List<Trial> trials, string path, bool legacy)
        {
            if (legacy)
            {
                using (var writer = new BinaryWriter(File.Open(path, FileMode.CreateNew)))
                    foreach (Trial trial in trials) { writer.Write(trial.Name); writer.Write(trial.Packet.Length); writer.Write(trial.Packet); }
                return;
            }
            using (var reader = new BinaryReader(File.OpenRead(path)))
            {
                foreach (Trial trial in trials)
                {
                    string name = reader.ReadString();
                    byte[] packet = reader.ReadBytes(reader.ReadInt32());
                    Check(name == trial.Name && Same(packet, trial.Packet), "baseline wire bytes: " + trial.Name);
                    trial.Packet = packet;
                }
                Check(reader.BaseStream.Position == reader.BaseStream.Length, "baseline corpus count");
            }
        }

        private static void PacketEdits(byte[] packet, int header, int stride, Func<byte[], byte, bool> validate,
            Func<byte[], bool> decode, string name)
        {
            Check(decode(packet), name + " original decoded");
            for (int offset = 0; offset < header + stride; offset++)
            {
                byte[] changed = (byte[])packet.Clone();
                changed[offset] ^= 255;
                Check(validate(changed, Revision) == decode(changed), name + " validate/decode parity at byte " + offset);
            }
            byte[] duplicate = (byte[])packet.Clone();
            Buffer.BlockCopy(packet, header, duplicate, duplicate.Length - stride, 4);
            Check(!validate(duplicate, Revision) && !decode(duplicate), name + " duplicate first-to-last id rejected");
            Check(!validate(packet, unchecked((byte)(Revision - 1))), name + " wrong revision rejected");
            Check(!validate(null, Revision), name + " null rejected");
        }

        private static void PartChecks()
        {
            byte[][] packets = Death(true, BashelliskDeathWire.MaterialPerPacket + 1);
            var assembler = new BashelliskDeathWire.Assembler(33);
            Check(assembler.Accept(packets[1], Revision) == null, "out-of-order material tail not applied alone");
            BashelliskDeathWire.Frame frame = assembler.Accept(packets[0], Revision);
            Check(frame != null && frame.Parts[0].Id == 0 && frame.Parts[0].Seed == 0xFFC00000u
                && frame.Parts[1].HasPresentation && frame.Parts[1].ClipTop == 0.875f
                && frame.Parts[1].Material.Values[12] == -0.125f, "assembler preserves zero id, raw particle seed and clip/material fields");
            foreach (bool materials in new[] { false, true })
            {
                byte[] packet = (byte[])Death(materials, 3)[0].Clone();
                int stride = materials ? BashelliskDeathWire.MaterialRecordSize : BashelliskDeathWire.RecordSize;
                Buffer.BlockCopy(packet, BashelliskDeathWire.HeaderSize, packet, BashelliskDeathWire.HeaderSize + 2 * stride, 2);
                Check(!BashelliskDeathWire.Valid(packet, Revision) && BashelliskDeathWire.LastRejection.StartsWith("part=2 kind=0 identity "),
                    "same-packet duplicate rejection names original part: materials=" + materials);
            }
        }

        private static int Main(string[] args)
        {
            bool legacy = args[0] == "baseline";
            var trials = new List<Trial>(Trials());
            CheckCorpus(trials, args[1], legacy);
            PacketEdits(trials[1].Packet, DaggerReticleWire.HeaderSize, DaggerReticleWire.RecordSize, DaggerReticleWire.Valid,
                packet => { DaggerReticleWire.Frame decoded; return DaggerReticleWire.TryRead(packet, Revision, out decoded); }, "dagger");
            PacketEdits(trials[3].Packet, BeholsterChargeWire.HeaderSize, BeholsterChargeWire.RecordSize, BeholsterChargeWire.Valid,
                packet => { BeholsterChargeWire.Frame decoded; return BeholsterChargeWire.TryRead(packet, Revision, out decoded); }, "charge");
            PartChecks();
            var allocated = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>),
                typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes));
            foreach (Trial trial in trials)
            {
                Check(trial.Validate(trial.Packet, Revision), "positive production packet: " + trial.Name);
                for (int warmup = 0; warmup < 256; warmup++) trial.Validate(trial.Packet, Revision);
                int accepted = 0;
                long start = allocated();
                for (int index = 0; index < Iterations; index++) if (trial.Validate(trial.Packet, Revision)) accepted++;
                long delta = allocated() - start;
                Console.WriteLine(trial.Name + " packetBytes=" + trial.Packet.Length + " accepted=" + accepted + " allocatedBytes=" + delta);
                Check(accepted == Iterations, "all iterations accepted: " + trial.Name);
                Check(legacy && trial.LegacyAllocates ? delta > 0 : delta == 0, "alloc " + trial.Name);
            }
            Console.WriteLine("COLD_VISUAL_WIRE checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
