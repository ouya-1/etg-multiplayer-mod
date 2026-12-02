using System;
using UnityEngine;

namespace EtgMultiplayer
{
    internal static class PlayerCigaretteWire
    {
        internal const byte StateMessage = 0x68, EventMessage = 0x69;
        internal const int ItemId = 203, HeaderSize = 28, BodySize = 160, ParticleSize = 36;
        internal const int MaxParticles = 1000, ChunkBytes = WireProtocol.MaxInnerPayload - HeaderSize;
        internal const int MaxBodySize = BodySize + MaxParticles * ParticleSize;
        internal const ushort RootAlive = 1, SmokeAlive = 2, RootVisible = 4, SmokeVisible = 8,
            Emitting = 16, Playing = 32, FlipX = 64, FlipY = 128, Perpendicular = 256, Pitfall = 512;
        internal const ushort Lifecycle = RootAlive | SmokeAlive | Emitting | Playing;
        internal const string PitfallShader = "Brave/DebrisPitfallShader";

        internal struct Pose
        {
            internal Vector3 Position, Euler, Scale;
        }

        internal struct Particle
        {
            internal Vector3 Position;
            internal float Size, Rotation, StartLifetime, RemainingLifetime;
            internal Color32 Color;
            internal uint Seed;
        }

        internal sealed class Frame
        {
            internal byte Slot, RootLayer, SmokeLayer, SimulationSpace;
            internal uint Instance, Sequence, SourceTick;
            internal ushort Flags, Sprite, Clip = ushort.MaxValue, AnimationFrame, Material;
            internal int RootSortingLayer, RootSortingOrder, SmokeSortingLayer, SmokeSortingOrder;
            internal int RenderQueue;
            internal Pose Root, Smoke;
            internal Vector3 SpriteScale;
            internal Vector2 TextureScale, TextureOffset;
            internal float Height;
            internal Color32 Color;
            internal Color OverrideColor;
            internal Particle[] Particles = new Particle[0];
        }

        internal sealed class Assembly
        {
            internal uint Sequence, Applied, SourceTick;
            internal byte[] Body;
            internal bool[] Chunks;
            internal int Received;

            internal Frame Add(byte[] packet)
            {
                uint sequence = BitConverter.ToUInt32(packet, 12);
                if ((Applied != 0 && unchecked((int)(sequence - Applied)) <= 0)
                    || (Sequence != 0 && unchecked((int)(sequence - Sequence)) < 0)) return null;
                if (Body == null || Sequence != sequence)
                {
                    Sequence = sequence;
                    SourceTick = BitConverter.ToUInt32(packet, 16);
                    Body = new byte[BitConverter.ToInt32(packet, 20)];
                    Chunks = new bool[BitConverter.ToUInt16(packet, 26)];
                    Received = 0;
                }
                if (Body.Length != BitConverter.ToInt32(packet, 20)
                    || SourceTick != BitConverter.ToUInt32(packet, 16)) return null;
                int chunk = BitConverter.ToUInt16(packet, 24);
                if (Chunks[chunk]) return null;
                Buffer.BlockCopy(packet, HeaderSize, Body, chunk * ChunkBytes, packet.Length - HeaderSize);
                Chunks[chunk] = true;
                if (++Received != Chunks.Length) return null;
                Frame frame = ReadBody(Body);
                Body = null;
                if (frame == null) return null;
                frame.Slot = packet[5];
                frame.Instance = BitConverter.ToUInt32(packet, 8);
                frame.Sequence = sequence;
                frame.SourceTick = SourceTick;
                Applied = sequence;
                return frame;
            }
        }

        internal static byte[][] Encode(Frame frame, byte revision, bool lifecycle)
        {
            byte[] body = new byte[BodySize + frame.Particles.Length * ParticleSize];
            ProjectileWire.WriteUInt16(body, 0, frame.Flags);
            body[2] = frame.RootLayer; body[3] = frame.SmokeLayer;
            ProjectileWire.WriteUInt16(body, 4, frame.Sprite);
            ProjectileWire.WriteUInt16(body, 6, frame.Clip);
            ProjectileWire.WriteUInt16(body, 8, frame.AnimationFrame);
            ProjectileWire.WriteUInt16(body, 10, frame.Material);
            ProjectileWire.WriteUInt32(body, 12, unchecked((uint)frame.RootSortingLayer));
            ProjectileWire.WriteUInt32(body, 16, unchecked((uint)frame.RootSortingOrder));
            PutPose(body, 20, frame.Root);
            PutVector(body, 56, frame.SpriteScale);
            ProjectileWire.WriteSingle(body, 68, frame.Height);
            PutColor(body, 72, frame.Color);
            PutPose(body, 76, frame.Smoke);
            ProjectileWire.WriteUInt32(body, 112, unchecked((uint)frame.SmokeSortingLayer));
            ProjectileWire.WriteUInt32(body, 116, unchecked((uint)frame.SmokeSortingOrder));
            ProjectileWire.WriteUInt16(body, 120, (ushort)frame.Particles.Length);
            body[122] = frame.SimulationSpace;
            ProjectileWire.WriteUInt32(body, 124, unchecked((uint)frame.RenderQueue));
            ProjectileWire.WriteSingle(body, 128, frame.OverrideColor.r);
            ProjectileWire.WriteSingle(body, 132, frame.OverrideColor.g);
            ProjectileWire.WriteSingle(body, 136, frame.OverrideColor.b);
            ProjectileWire.WriteSingle(body, 140, frame.OverrideColor.a);
            ProjectileWire.WriteSingle(body, 144, frame.TextureScale.x);
            ProjectileWire.WriteSingle(body, 148, frame.TextureScale.y);
            ProjectileWire.WriteSingle(body, 152, frame.TextureOffset.x);
            ProjectileWire.WriteSingle(body, 156, frame.TextureOffset.y);
            for (int index = 0; index < frame.Particles.Length; index++)
            {
                Particle particle = frame.Particles[index];
                int offset = BodySize + index * ParticleSize;
                PutVector(body, offset, particle.Position);
                ProjectileWire.WriteSingle(body, offset + 12, particle.Size);
                ProjectileWire.WriteSingle(body, offset + 16, particle.Rotation);
                ProjectileWire.WriteSingle(body, offset + 20, particle.StartLifetime);
                ProjectileWire.WriteSingle(body, offset + 24, particle.RemainingLifetime);
                PutColor(body, offset + 28, particle.Color);
                ProjectileWire.WriteUInt32(body, offset + 32, particle.Seed);
            }
            int chunks = (body.Length + ChunkBytes - 1) / ChunkBytes;
            byte[][] packets = new byte[chunks][];
            for (int chunk = 0; chunk < chunks; chunk++)
            {
                int count = Math.Min(ChunkBytes, body.Length - chunk * ChunkBytes);
                byte[] packet = packets[chunk] = new byte[HeaderSize + count];
                ProjectileWire.WriteUInt32(packet, 0, WireProtocol.Magic);
                packet[4] = lifecycle ? EventMessage : StateMessage;
                packet[5] = frame.Slot; packet[6] = revision;
                ProjectileWire.WriteUInt32(packet, 8, frame.Instance);
                ProjectileWire.WriteUInt32(packet, 12, frame.Sequence);
                ProjectileWire.WriteUInt32(packet, 16, frame.SourceTick);
                ProjectileWire.WriteUInt32(packet, 20, (uint)body.Length);
                ProjectileWire.WriteUInt16(packet, 24, (ushort)chunk);
                ProjectileWire.WriteUInt16(packet, 26, (ushort)chunks);
                Buffer.BlockCopy(body, chunk * ChunkBytes, packet, HeaderSize, count);
            }
            return packets;
        }

        internal static bool Valid(byte[] packet, byte revision)
        {
            return ValidRange(packet, 0, packet == null ? 0 : packet.Length, revision);
        }

        internal static bool ValidRange(byte[] packet, int start, int packetLength, byte revision)
        {
            if (packet == null || packetLength <= HeaderSize || packetLength > WireProtocol.MaxInnerPayload
                || BitConverter.ToUInt32(packet, start) != WireProtocol.Magic
                || (packet[start + 4] != StateMessage && packet[start + 4] != EventMessage)
                || packet[start + 5] > 3 || packet[start + 6] != revision || packet[start + 7] != 0
                || BitConverter.ToUInt32(packet, start + 8) == 0 || BitConverter.ToUInt32(packet, start + 12) == 0) return false;
            int length = BitConverter.ToInt32(packet, start + 20), chunk = BitConverter.ToUInt16(packet, start + 24);
            int chunks = BitConverter.ToUInt16(packet, start + 26);
            return length >= BodySize && length <= MaxBodySize
                && (length - BodySize) % ParticleSize == 0
                && chunks == (length + ChunkBytes - 1) / ChunkBytes && chunk < chunks
                && packetLength == HeaderSize + Math.Min(ChunkBytes, length - chunk * ChunkBytes);
        }

        private static Frame ReadBody(byte[] body)
        {
            int count = BitConverter.ToUInt16(body, 120);
            ushort flags = BitConverter.ToUInt16(body, 0);
            if (body.Length != BodySize + count * ParticleSize || (flags & ~1023) != 0
                || body[2] > 31 || body[3] > 31 || body[122] > 1 || body[123] != 0
                || ((flags & SmokeAlive) == 0 && (count != 0 || (flags & (SmokeVisible | Emitting)) != 0))
                || ((flags & RootAlive) == 0 && (flags & (RootVisible | Playing)) != 0)) return null;
            for (int offset = 20; offset < 72; offset += 4)
                if (!Finite(BitConverter.ToSingle(body, offset))) return null;
            for (int offset = 76; offset < 112; offset += 4)
                if (!Finite(BitConverter.ToSingle(body, offset))) return null;
            for (int offset = 128; offset < BodySize; offset += 4)
                if (!Finite(BitConverter.ToSingle(body, offset))) return null;
            Frame frame = new Frame { Flags = flags, RootLayer = body[2], SmokeLayer = body[3],
                Sprite = BitConverter.ToUInt16(body, 4), Clip = BitConverter.ToUInt16(body, 6),
                AnimationFrame = BitConverter.ToUInt16(body, 8), Material = BitConverter.ToUInt16(body, 10),
                RootSortingLayer = BitConverter.ToInt32(body, 12), RootSortingOrder = BitConverter.ToInt32(body, 16),
                Root = ReadPose(body, 20), SpriteScale = ReadVector(body, 56), Height = BitConverter.ToSingle(body, 68),
                Color = ReadColor(body, 72), Smoke = ReadPose(body, 76),
                SmokeSortingLayer = BitConverter.ToInt32(body, 112), SmokeSortingOrder = BitConverter.ToInt32(body, 116),
                SimulationSpace = body[122], Particles = new Particle[count], RenderQueue = BitConverter.ToInt32(body, 124),
                OverrideColor = new Color(BitConverter.ToSingle(body, 128), BitConverter.ToSingle(body, 132),
                    BitConverter.ToSingle(body, 136), BitConverter.ToSingle(body, 140)),
                TextureScale = new Vector2(BitConverter.ToSingle(body, 144), BitConverter.ToSingle(body, 148)),
                TextureOffset = new Vector2(BitConverter.ToSingle(body, 152), BitConverter.ToSingle(body, 156)) };
            for (int index = 0; index < count; index++)
            {
                int offset = BodySize + index * ParticleSize;
                for (int field = 0; field < 28; field += 4)
                    if (!Finite(BitConverter.ToSingle(body, offset + field))) return null;
                Particle particle = new Particle { Position = ReadVector(body, offset), Size = BitConverter.ToSingle(body, offset + 12),
                    Rotation = BitConverter.ToSingle(body, offset + 16), StartLifetime = BitConverter.ToSingle(body, offset + 20),
                    RemainingLifetime = BitConverter.ToSingle(body, offset + 24), Color = ReadColor(body, offset + 28),
                    Seed = BitConverter.ToUInt32(body, offset + 32) };
                if (particle.Size < 0f || particle.StartLifetime <= 0f || particle.RemainingLifetime < 0f
                    || particle.RemainingLifetime > particle.StartLifetime) return null;
                frame.Particles[index] = particle;
            }
            return frame;
        }

        private static bool Finite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private static void PutVector(byte[] body, int offset, Vector3 value)
        {
            ProjectileWire.WriteSingle(body, offset, value.x);
            ProjectileWire.WriteSingle(body, offset + 4, value.y);
            ProjectileWire.WriteSingle(body, offset + 8, value.z);
        }
        private static Vector3 ReadVector(byte[] body, int offset)
        { return new Vector3(BitConverter.ToSingle(body, offset), BitConverter.ToSingle(body, offset + 4), BitConverter.ToSingle(body, offset + 8)); }
        private static void PutPose(byte[] body, int offset, Pose pose)
        { PutVector(body, offset, pose.Position); PutVector(body, offset + 12, pose.Euler); PutVector(body, offset + 24, pose.Scale); }
        private static Pose ReadPose(byte[] body, int offset)
        { return new Pose { Position = ReadVector(body, offset), Euler = ReadVector(body, offset + 12), Scale = ReadVector(body, offset + 24) }; }
        private static void PutColor(byte[] body, int offset, Color32 color)
        { body[offset] = color.r; body[offset + 1] = color.g; body[offset + 2] = color.b; body[offset + 3] = color.a; }
        private static Color32 ReadColor(byte[] body, int offset)
        { return new Color32(body[offset], body[offset + 1], body[offset + 2], body[offset + 3]); }
    }
}
