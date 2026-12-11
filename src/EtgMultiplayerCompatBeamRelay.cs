using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace EtgMultiplayer
{
    // PR14 (0x79 generic beam mesh relay):
    // Pure-visual 0x79 kind=3 codec, strict dual-end boundary validation, chunked
    // reassembly receiver, and Red Light #3 shadow-beam guard / deduplication policy.
    // Deliberately free of UnityEngine / BasicBeamController / Projectile references
    // so it cannot instantiate native beam controllers or invoke FrameUpdate, and can
    // be exercised directly in offline C# 5 CLR fixtures.
    internal struct CompatBeamVertex
    {
        public float X;
        public float Y;
        public float Z;
        public float U;
        public float V;
        public byte R;
        public byte G;
        public byte B;
        public byte A;
    }

    internal struct CompatBeamMeshHeader
    {
        public byte Slot;
        public byte Count;
        public byte Revision;
        public uint Id;
        public uint Sequence;
        public ushort WireGunId;
        public byte Module;
        public byte Variant;
        public byte Kind;
        public byte Part;
        public byte Flags;
        public byte Shader;
        public ushort SpriteId;
        public ushort TotalVertices;
        public ushort StartVertex;
        public ushort Pattern;
        public float PosX;
        public float PosY;
        public float PosZ;
        public float Emission;
        public byte TintR;
        public byte TintG;
        public byte TintB;
        public byte TintA;
        public short SortingOrder;
        public byte Layer;
        public float BlackBullet;
        public float EmissiveColorPower;
    }

    internal sealed class CompatBeamMeshFrame
    {
        public CompatBeamMeshHeader Header;
        public CompatBeamVertex[] Vertices;
        public int VertexCount;
    }

    internal interface ICompatBeamRenderSink
    {
        object Apply(object existingHandle, CompatBeamMeshFrame frame);
        void Destroy(object handle);
    }

    internal static class CompatBeamMeshWire
    {
        public const byte MsgPlayerMesh = 0x79;
        public const byte MsgPlayerMeshEnds = 0x7A;
        public const byte GenericBeamKind = 3;
        public const ushort NoGunWireId = 0xFFFF;

        public const int HeaderSize = 64;
        public const int VertexSize = 14;
        public const int ChunkVertices = 72;
        public const int MaxVertices = 2048;
        public const int MaxChunks = (MaxVertices + ChunkVertices - 1) / ChunkVertices;
        public const int MaxPacketBytes = HeaderSize + ChunkVertices * VertexSize;
        public const int VertexPendingBytes = 24;

        public const int MaxPendingFrames = 384;
        public const int MaxActiveBeams = 256;
        public const int MaxPendingBytes = 4 * 1024 * 1024;
        public const int MaxRejectedEntries = 256;

        public const float PendingReassemblySeconds = 0.25f;
        public const float ActiveStaleSeconds = 1.25f;

        public const float MaxPositionSqrMagnitude = 1e10f;
        public const float MaxFloatPropertyAbs = 50000f;
        public const float MaxVertexOffsetAbs = 511f;
        public const short MaxQuantizedVertexAbs = 32703; // 511 * 64 - 1

        public const byte FlagVisible = 1;
        public const byte FlagPlayerSortingLayer = 2;
        public const byte FlagOverrideColor = 4;
        public const byte FlagTintColor = 8;
        public const byte AllowedFlagsMask = 15;
        public const byte MaxShader = 2;
        public const byte MaxLayer = 31;
    }

    internal static class CompatBeamRelayPolicy
    {
        // Vanilla or CompatApi.RegisterShadowSafeGun-declared guns stay on ShadowPlayerGuns
        // (0 Hz on 0x79). Undeclared external mod guns, non-gun beams, duct-tape/external-added
        // modules, spaceship beams, or disabled shadow guns fall back to 0x79 pure-visual relay.
        internal static bool ShouldRelayLocalBeamVia0x79(bool shadowPlayerGunsEnabled, bool isSpaceship,
            bool isPrimaryOwner, bool isShadowSafeGun, bool isDuctTapeOrExternalModule)
        {
            if (!isPrimaryOwner) return false;
            if (shadowPlayerGunsEnabled && !isSpaceship && isShadowSafeGun && !isDuctTapeOrExternalModule)
                return false;
            return true;
        }

        // Share PR06's stable gun wire ID when available; unmapped/non-gun beams use NoGunWireId.
        internal static ushort ResolveStableWireGunId(CompatPickupWireMap map, int localGunId)
        {
            if (map == null || localGunId < 0) return CompatBeamMeshWire.NoGunWireId;
            int wire = map.ToWirePickupId(localGunId, true);
            return wire >= 0 && wire < CompatBeamMeshWire.NoGunWireId
                ? (ushort)wire : CompatBeamMeshWire.NoGunWireId;
        }

        // On receive, NoGunWireId is valid for non-gun/unnamed beams; any other wire ID must
        // resolve through PR06's CompatPickupWireMap as a known gun.
        internal static bool IsValidReceivedWireGunId(CompatPickupWireMap map, int wireGunId)
        {
            if (wireGunId == CompatBeamMeshWire.NoGunWireId) return true;
            if (map == null || wireGunId < 0 || wireGunId > CompatBeamMeshWire.NoGunWireId) return false;
            return map.FromWirePickupId(wireGunId, true) >= 0;
        }

        // Red Light #3: never drive ShadowPlayer OnPostRigidbodyMovement (which triggers
        // BasicBeamController.FrameUpdate) unless at least one equipped shadow gun is approved.
        internal static bool CanDriveShadowPostMovement(CompatPickupWireMap map,
            bool hasActiveGun, int activeGunId, bool hasSecondaryGun, int secondaryGunId)
        {
            if (map == null) return false;
            if (hasActiveGun && activeGunId >= 0 && map.ShadowGun(activeGunId) != null) return true;
            if (hasSecondaryGun && secondaryGunId >= 0 && map.ShadowGun(secondaryGunId) != null) return true;
            return false;
        }

        // Red Light #3: block BasicBeamController.FrameUpdate/Update/HandleBeamFrame for any
        // shadow-owned beam whose source gun is not explicitly approved as shadow-safe.
        internal static bool AllowShadowBeamFrameUpdate(CompatPickupWireMap map,
            bool isShadowBeamOrOwner, int beamGunLocalId)
        {
            if (!isShadowBeamOrOwner) return true;
            return map != null && beamGunLocalId >= 0 && map.ShadowGun(beamGunLocalId) != null;
        }
    }

    internal static class CompatBeamMeshCodec
    {
        [StructLayout(LayoutKind.Explicit)]
        private struct FloatInt32
        {
            [FieldOffset(0)] public float F;
            [FieldOffset(0)] public int I;
        }

        internal static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        internal static bool ValidQuadPattern(int pattern)
        {
            if (pattern < 0 || pattern >= 4096) return false;
            int mask = 0;
            for (int i = 0; i < 2; i++)
            {
                int a = (pattern >> (i * 6)) & 3;
                int b = (pattern >> (i * 6 + 2)) & 3;
                int c = (pattern >> (i * 6 + 4)) & 3;
                if (a == b || b == c || a == c) return false;
                mask |= (1 << a) | (1 << b) | (1 << c);
            }
            return mask == 15;
        }

        internal static int ChunkCount(int totalVertices)
        {
            if (totalVertices <= 0) return 0;
            return (totalVertices + CompatBeamMeshWire.ChunkVertices - 1) / CompatBeamMeshWire.ChunkVertices;
        }

        internal static int PacketLength(int chunkVertexCount)
        {
            return CompatBeamMeshWire.HeaderSize + chunkVertexCount * CompatBeamMeshWire.VertexSize;
        }

        internal static bool TryPeekPacketKind(byte[] packet, out byte kind)
        {
            kind = 0;
            if (packet == null || packet.Length < CompatBeamMeshWire.HeaderSize
                || packet[4] != CompatBeamMeshWire.MsgPlayerMesh)
                return false;
            kind = packet[20];
            return true;
        }

        private static bool ValidateHeaderFields(ref CompatBeamMeshHeader header, int totalVertices, int maxPeers)
        {
            if (header.Slot > maxPeers || header.Id == 0 || header.Sequence == 0) return false;
            if (header.Kind != CompatBeamMeshWire.GenericBeamKind
                || header.Part != 0 || header.Module != 0 || header.Variant != 0)
                return false;
            if ((header.Flags & ~CompatBeamMeshWire.AllowedFlagsMask) != 0
                || header.Shader > CompatBeamMeshWire.MaxShader
                || header.Layer > CompatBeamMeshWire.MaxLayer)
                return false;
            if (totalVertices <= 0 || totalVertices > CompatBeamMeshWire.MaxVertices || (totalVertices & 3) != 0)
                return false;
            if (!ValidQuadPattern(header.Pattern)) return false;
            if (!IsFinite(header.PosX) || !IsFinite(header.PosY) || !IsFinite(header.PosZ)) return false;
            double sqrMag = (double)header.PosX * header.PosX
                + (double)header.PosY * header.PosY
                + (double)header.PosZ * header.PosZ;
            if (sqrMag > CompatBeamMeshWire.MaxPositionSqrMagnitude) return false;
            if (!IsFinite(header.Emission) || Math.Abs(header.Emission) > CompatBeamMeshWire.MaxFloatPropertyAbs)
                return false;
            if (!IsFinite(header.BlackBullet) || Math.Abs(header.BlackBullet) > CompatBeamMeshWire.MaxFloatPropertyAbs)
                return false;
            if (!IsFinite(header.EmissiveColorPower) || Math.Abs(header.EmissiveColorPower) > CompatBeamMeshWire.MaxFloatPropertyAbs)
                return false;
            return true;
        }

        private static bool ValidateVertex(ref CompatBeamVertex v)
        {
            if (!IsFinite(v.X) || !IsFinite(v.Y) || !IsFinite(v.Z)) return false;
            if (Math.Abs(v.X) >= CompatBeamMeshWire.MaxVertexOffsetAbs
                || Math.Abs(v.Y) >= CompatBeamMeshWire.MaxVertexOffsetAbs
                || Math.Abs(v.Z) >= CompatBeamMeshWire.MaxVertexOffsetAbs)
                return false;
            if (!IsFinite(v.U) || !IsFinite(v.V) || v.U < 0f || v.U > 1f || v.V < 0f || v.V > 1f)
                return false;
            return true;
        }

        internal static bool ValidateForEncode(CompatBeamMeshHeader header, CompatBeamVertex[] vertices,
            int vertexCount, int maxPeers)
        {
            if (vertices == null || vertexCount <= 0 || vertexCount > vertices.Length) return false;
            if (!ValidateHeaderFields(ref header, vertexCount, maxPeers)) return false;
            for (int i = 0; i < vertexCount; i++)
            {
                if (!ValidateVertex(ref vertices[i])) return false;
            }
            return true;
        }

        internal static bool TryEncodeChunk(uint magic, byte protocolRevision, CompatBeamMeshHeader header,
            CompatBeamVertex[] vertices, int totalVertices, int startVertex, int chunkVertexCount,
            int maxPeers, byte[] buffer, out int writtenBytes)
        {
            writtenBytes = 0;
            if (vertices == null || totalVertices <= 0 || totalVertices > vertices.Length) return false;
            if (startVertex < 0 || startVertex >= totalVertices) return false;
            return TryEncodeChunkSlice(magic, protocolRevision, header, vertices, startVertex,
                totalVertices, startVertex, chunkVertexCount, maxPeers, buffer, out writtenBytes);
        }

        internal static bool TryEncodeChunkSlice(uint magic, byte protocolRevision, CompatBeamMeshHeader header,
            CompatBeamVertex[] slice, int sliceOffset, int totalVertices, int startVertex,
            int chunkVertexCount, int maxPeers, byte[] buffer, out int writtenBytes)
        {
            writtenBytes = 0;
            if (slice == null || buffer == null) return false;
            if (!ValidateHeaderFields(ref header, totalVertices, maxPeers)) return false;
            if (startVertex < 0 || startVertex >= totalVertices
                || (startVertex % CompatBeamMeshWire.ChunkVertices) != 0)
                return false;
            int expectedCount = Math.Min(CompatBeamMeshWire.ChunkVertices, totalVertices - startVertex);
            if (chunkVertexCount <= 0 || chunkVertexCount != expectedCount || (chunkVertexCount & 3) != 0)
                return false;
            if (sliceOffset < 0 || sliceOffset > slice.Length - chunkVertexCount) return false;
            int chunkIndex = startVertex / CompatBeamMeshWire.ChunkVertices;
            if (chunkIndex < 0 || chunkIndex >= CompatBeamMeshWire.MaxChunks) return false;

            int packetLen = PacketLength(chunkVertexCount);
            if (buffer.Length < packetLen) return false;

            for (int i = 0; i < chunkVertexCount; i++)
            {
                if (!ValidateVertex(ref slice[sliceOffset + i])) return false;
            }

            WriteUInt32(buffer, 0, magic);
            buffer[4] = CompatBeamMeshWire.MsgPlayerMesh;
            buffer[5] = header.Slot;
            buffer[6] = (byte)chunkVertexCount;
            buffer[7] = protocolRevision;
            WriteUInt32(buffer, 8, header.Id);
            WriteUInt32(buffer, 12, header.Sequence);
            WriteUInt16(buffer, 16, header.WireGunId);
            buffer[18] = 0;
            buffer[19] = 0;
            buffer[20] = CompatBeamMeshWire.GenericBeamKind;
            buffer[21] = 0;
            buffer[22] = header.Flags;
            buffer[23] = header.Shader;
            WriteUInt16(buffer, 24, header.SpriteId);
            WriteUInt16(buffer, 26, (ushort)totalVertices);
            WriteUInt16(buffer, 28, (ushort)startVertex);
            WriteUInt16(buffer, 30, header.Pattern);
            WriteSingle(buffer, 32, header.PosX);
            WriteSingle(buffer, 36, header.PosY);
            WriteSingle(buffer, 40, header.PosZ);
            WriteSingle(buffer, 44, header.Emission);
            buffer[48] = header.TintR;
            buffer[49] = header.TintG;
            buffer[50] = header.TintB;
            buffer[51] = header.TintA;
            WriteInt16(buffer, 52, header.SortingOrder);
            buffer[54] = header.Layer;
            buffer[55] = 0;
            WriteSingle(buffer, 56, header.BlackBullet);
            WriteSingle(buffer, 60, header.EmissiveColorPower);

            for (int i = 0; i < chunkVertexCount; i++)
            {
                int offset = CompatBeamMeshWire.HeaderSize + i * CompatBeamMeshWire.VertexSize;
                CompatBeamVertex v = slice[sliceOffset + i];
                WriteInt16(buffer, offset, QuantizeOffset(v.X));
                WriteInt16(buffer, offset + 2, QuantizeOffset(v.Y));
                WriteInt16(buffer, offset + 4, QuantizeOffset(v.Z));
                WriteUInt16(buffer, offset + 6, QuantizeUv(v.U));
                WriteUInt16(buffer, offset + 8, QuantizeUv(v.V));
                buffer[offset + 10] = v.R;
                buffer[offset + 11] = v.G;
                buffer[offset + 12] = v.B;
                buffer[offset + 13] = v.A;
            }

            writtenBytes = packetLen;
            return true;
        }

        internal static bool TryDecodeHeader(byte[] packet, int length, uint expectedMagic,
            byte expectedRevision, int maxPeers, int localSlot,
            CompatPickupWireMap wireMap, out CompatBeamMeshHeader header)
        {
            header = default(CompatBeamMeshHeader);
            if (packet == null || length < CompatBeamMeshWire.HeaderSize || length > packet.Length)
                return false;
            if (ReadUInt32(packet, 0) != expectedMagic
                || packet[4] != CompatBeamMeshWire.MsgPlayerMesh
                || packet[7] != expectedRevision)
                return false;

            int count = packet[6];
            int total = ReadUInt16(packet, 26);
            int start = ReadUInt16(packet, 28);
            if (count <= 0 || count > CompatBeamMeshWire.ChunkVertices || (count & 3) != 0) return false;
            if (total <= 0 || total > CompatBeamMeshWire.MaxVertices || (total & 3) != 0) return false;
            if (start >= total || (start % CompatBeamMeshWire.ChunkVertices) != 0) return false;
            if (count != Math.Min(CompatBeamMeshWire.ChunkVertices, total - start)) return false;
            if (start / CompatBeamMeshWire.ChunkVertices >= CompatBeamMeshWire.MaxChunks) return false;
            if (length != PacketLength(count)) return false;
            if (packet[55] != 0) return false;

            byte slot = packet[5];
            if (slot > maxPeers || slot == localSlot) return false;

            header.Slot = slot;
            header.Count = (byte)count;
            header.Revision = packet[7];
            header.Id = ReadUInt32(packet, 8);
            header.Sequence = ReadUInt32(packet, 12);
            header.WireGunId = ReadUInt16(packet, 16);
            header.Module = packet[18];
            header.Variant = packet[19];
            header.Kind = packet[20];
            header.Part = packet[21];
            header.Flags = packet[22];
            header.Shader = packet[23];
            header.SpriteId = ReadUInt16(packet, 24);
            header.TotalVertices = (ushort)total;
            header.StartVertex = (ushort)start;
            header.Pattern = ReadUInt16(packet, 30);
            header.PosX = ReadSingle(packet, 32);
            header.PosY = ReadSingle(packet, 36);
            header.PosZ = ReadSingle(packet, 40);
            header.Emission = ReadSingle(packet, 44);
            header.TintR = packet[48];
            header.TintG = packet[49];
            header.TintB = packet[50];
            header.TintA = packet[51];
            header.SortingOrder = ReadInt16(packet, 52);
            header.Layer = packet[54];
            header.BlackBullet = ReadSingle(packet, 56);
            header.EmissiveColorPower = ReadSingle(packet, 60);

            if (!ValidateHeaderFields(ref header, total, maxPeers)) return false;
            if (!CompatBeamRelayPolicy.IsValidReceivedWireGunId(wireMap, header.WireGunId)) return false;
            return true;
        }

        internal static bool ValidateChunkVertices(byte[] packet, int count)
        {
            if (packet == null || count <= 0 || packet.Length < PacketLength(count)) return false;
            for (int i = 0; i < count; i++)
            {
                int offset = CompatBeamMeshWire.HeaderSize + i * CompatBeamMeshWire.VertexSize;
                short qx = ReadInt16(packet, offset);
                short qy = ReadInt16(packet, offset + 2);
                short qz = ReadInt16(packet, offset + 4);
                if (!IsValidQuantizedOffset(qx) || !IsValidQuantizedOffset(qy) || !IsValidQuantizedOffset(qz))
                    return false;
            }
            return true;
        }

        internal static bool TryDecodeChunkVertices(byte[] packet, int count,
            CompatBeamVertex[] destination, int destStart)
        {
            if (destination == null || destStart < 0 || count <= 0
                || destStart > destination.Length - count)
                return false;
            if (!ValidateChunkVertices(packet, count)) return false;
            for (int i = 0; i < count; i++)
            {
                int offset = CompatBeamMeshWire.HeaderSize + i * CompatBeamMeshWire.VertexSize;
                int index = destStart + i;
                destination[index].X = ReadInt16(packet, offset) / 64f;
                destination[index].Y = ReadInt16(packet, offset + 2) / 64f;
                destination[index].Z = ReadInt16(packet, offset + 4) / 64f;
                destination[index].U = ReadUInt16(packet, offset + 6) / 65535f;
                destination[index].V = ReadUInt16(packet, offset + 8) / 65535f;
                destination[index].R = packet[offset + 10];
                destination[index].G = packet[offset + 11];
                destination[index].B = packet[offset + 12];
                destination[index].A = packet[offset + 13];
            }
            return true;
        }

        internal static bool SameChunkPayload(CompatBeamVertex[] stored, int start, byte[] packet, int count)
        {
            if (stored == null || start < 0 || start > stored.Length - count) return false;
            for (int i = 0; i < count; i++)
            {
                int offset = CompatBeamMeshWire.HeaderSize + i * CompatBeamMeshWire.VertexSize;
                CompatBeamVertex v = stored[start + i];
                if (ReadInt16(packet, offset) != QuantizeOffset(v.X)
                    || ReadInt16(packet, offset + 2) != QuantizeOffset(v.Y)
                    || ReadInt16(packet, offset + 4) != QuantizeOffset(v.Z)
                    || ReadUInt16(packet, offset + 6) != QuantizeUv(v.U)
                    || ReadUInt16(packet, offset + 8) != QuantizeUv(v.V)
                    || v.R != packet[offset + 10]
                    || v.G != packet[offset + 11]
                    || v.B != packet[offset + 12]
                    || v.A != packet[offset + 13])
                    return false;
            }
            return true;
        }

        internal static bool SameFrameHeader(ref CompatBeamMeshHeader a, ref CompatBeamMeshHeader b)
        {
            return a.WireGunId == b.WireGunId
                && a.Kind == b.Kind
                && a.Part == b.Part
                && a.Module == b.Module
                && a.Variant == b.Variant
                && a.TotalVertices == b.TotalVertices
                && a.Pattern == b.Pattern
                && a.SpriteId == b.SpriteId
                && a.Flags == b.Flags
                && a.Shader == b.Shader
                && a.PosX == b.PosX && a.PosY == b.PosY && a.PosZ == b.PosZ
                && a.SortingOrder == b.SortingOrder
                && a.Layer == b.Layer
                && a.Emission == b.Emission
                && a.BlackBullet == b.BlackBullet
                && a.EmissiveColorPower == b.EmissiveColorPower
                && a.TintR == b.TintR && a.TintG == b.TintG && a.TintB == b.TintB && a.TintA == b.TintA;
        }

        internal static bool SameBeamIdentity(ref CompatBeamMeshHeader a, ref CompatBeamMeshHeader b)
        {
            return a.WireGunId == b.WireGunId && a.Kind == b.Kind && a.Part == b.Part;
        }

        private static bool IsValidQuantizedOffset(short raw)
        {
            return raw != short.MinValue && Math.Abs((int)raw) <= CompatBeamMeshWire.MaxQuantizedVertexAbs;
        }

        private static short QuantizeOffset(float value)
        {
            int q = (int)Math.Round(value * 64.0, MidpointRounding.AwayFromZero);
            if (q > CompatBeamMeshWire.MaxQuantizedVertexAbs) q = CompatBeamMeshWire.MaxQuantizedVertexAbs;
            else if (q < -CompatBeamMeshWire.MaxQuantizedVertexAbs) q = -CompatBeamMeshWire.MaxQuantizedVertexAbs;
            return (short)q;
        }

        private static ushort QuantizeUv(float value)
        {
            int q = (int)Math.Round(value * 65535.0, MidpointRounding.AwayFromZero);
            if (q < 0) q = 0;
            else if (q > 65535) q = 65535;
            return (ushort)q;
        }

        private static void WriteUInt16(byte[] b, int o, ushort v)
        {
            b[o] = (byte)v;
            b[o + 1] = (byte)(v >> 8);
        }

        private static void WriteInt16(byte[] b, int o, short v)
        {
            b[o] = (byte)v;
            b[o + 1] = (byte)(v >> 8);
        }

        private static void WriteUInt32(byte[] b, int o, uint v)
        {
            b[o] = (byte)v;
            b[o + 1] = (byte)(v >> 8);
            b[o + 2] = (byte)(v >> 16);
            b[o + 3] = (byte)(v >> 24);
        }

        private static void WriteSingle(byte[] b, int o, float v)
        {
            FloatInt32 u = default(FloatInt32);
            u.F = v;
            WriteUInt32(b, o, unchecked((uint)u.I));
        }

        private static ushort ReadUInt16(byte[] b, int o)
        {
            return (ushort)(b[o] | (b[o + 1] << 8));
        }

        private static short ReadInt16(byte[] b, int o)
        {
            return (short)(b[o] | (b[o + 1] << 8));
        }

        private static uint ReadUInt32(byte[] b, int o)
        {
            return (uint)(b[o] | (b[o + 1] << 8) | (b[o + 2] << 16) | (b[o + 3] << 24));
        }

        private static float ReadSingle(byte[] b, int o)
        {
            FloatInt32 u = default(FloatInt32);
            u.I = unchecked((int)ReadUInt32(b, o));
            return u.F;
        }
    }

    internal sealed class CompatBeamMeshReceiver
    {
        private sealed class PendingSlot
        {
            public CompatBeamMeshHeader Header;
            public CompatBeamVertex[] Vertices;
            public ulong ReceivedMask;
            public int TotalChunks;
            public int ReceivedCount;
            public int PendingBytes;
            public float PendingSince;
            public float LastPacket;
        }

        private sealed class ActiveBeam
        {
            public CompatBeamMeshFrame Frame = new CompatBeamMeshFrame();
            public object RenderHandle;
            public float LastPacket;
            public uint Generation;
            public bool Dirty;
        }

        private const int MaxPooledPendingSlots = 64;
        private const int MaxPooledVertexArraysPerBucket = 32;
        private const int SmallVertexBucketSize = CompatBeamMeshWire.ChunkVertices;
        private const int MediumVertexBucketSize = 512;
        private const int LargeVertexBucketSize = CompatBeamMeshWire.MaxVertices;

        private readonly ICompatBeamRenderSink sink;
        private readonly Action<ulong, uint> onDirty;
        private readonly Dictionary<ulong, PendingSlot> pending = new Dictionary<ulong, PendingSlot>();
        private readonly Dictionary<ulong, PendingSlot> superseded = new Dictionary<ulong, PendingSlot>();
        private readonly Dictionary<ulong, ActiveBeam> active = new Dictionary<ulong, ActiveBeam>();
        private readonly HashSet<ulong> ended = new HashSet<ulong>();
        private readonly Dictionary<ulong, uint> rejectedSequences = new Dictionary<ulong, uint>();
        private readonly List<ulong> scratchKeys = new List<ulong>(32);
        private readonly Stack<PendingSlot> pendingSlotPool = new Stack<PendingSlot>(16);
        private readonly Stack<CompatBeamVertex[]> smallVertexPool = new Stack<CompatBeamVertex[]>(16);
        private readonly Stack<CompatBeamVertex[]> mediumVertexPool = new Stack<CompatBeamVertex[]>(8);
        private readonly Stack<CompatBeamVertex[]> largeVertexPool = new Stack<CompatBeamVertex[]>(4);

        private long pendingBytes;
        private long supersededBytes;

        internal long FramesCommitted { get; private set; }
        internal long FramesRejected { get; private set; }
        internal long ConflictRejects { get; private set; }
        internal long StaleDrops { get; private set; }
        internal int ActiveCount { get { return active.Count; } }
        internal int PendingCount { get { return pending.Count; } }
        internal int SupersededCount { get { return superseded.Count; } }
        internal long PendingBytesTotal { get { return pendingBytes + supersededBytes; } }

        internal CompatBeamMeshReceiver(ICompatBeamRenderSink renderSink)
            : this(renderSink, null)
        {
        }

        internal CompatBeamMeshReceiver(ICompatBeamRenderSink renderSink, Action<ulong, uint> onDirtyCallback)
        {
            sink = renderSink;
            onDirty = onDirtyCallback;
        }

        private CompatBeamVertex[] RentVertices(int minCount)
        {
            if (minCount <= SmallVertexBucketSize)
                return smallVertexPool.Count > 0 ? smallVertexPool.Pop() : new CompatBeamVertex[SmallVertexBucketSize];
            if (minCount <= MediumVertexBucketSize)
                return mediumVertexPool.Count > 0 ? mediumVertexPool.Pop() : new CompatBeamVertex[MediumVertexBucketSize];
            return largeVertexPool.Count > 0 ? largeVertexPool.Pop() : new CompatBeamVertex[LargeVertexBucketSize];
        }

        private void ReturnVertices(CompatBeamVertex[] arr)
        {
            if (arr == null) return;
            if (arr.Length == SmallVertexBucketSize)
            {
                if (smallVertexPool.Count < MaxPooledVertexArraysPerBucket) smallVertexPool.Push(arr);
            }
            else if (arr.Length == MediumVertexBucketSize)
            {
                if (mediumVertexPool.Count < MaxPooledVertexArraysPerBucket) mediumVertexPool.Push(arr);
            }
            else if (arr.Length == LargeVertexBucketSize)
            {
                if (largeVertexPool.Count < MaxPooledVertexArraysPerBucket) largeVertexPool.Push(arr);
            }
        }

        private PendingSlot RentPendingSlot()
        {
            return pendingSlotPool.Count > 0 ? pendingSlotPool.Pop() : new PendingSlot();
        }

        private void ReturnPendingSlot(PendingSlot slot, bool returnVertices)
        {
            if (slot == null) return;
            if (returnVertices && slot.Vertices != null) ReturnVertices(slot.Vertices);
            slot.Vertices = null;
            slot.ReceivedMask = 0UL;
            slot.TotalChunks = 0;
            slot.ReceivedCount = 0;
            slot.PendingBytes = 0;
            slot.PendingSince = 0f;
            slot.LastPacket = 0f;
            if (pendingSlotPool.Count < MaxPooledPendingSlots) pendingSlotPool.Push(slot);
        }

        internal static ulong MakeKey(int slot, uint id)
        {
            return ((ulong)(uint)slot << 32) | id;
        }

        internal bool IngestPacket(byte[] packet, int length, uint expectedMagic, byte expectedRevision,
            int maxPeers, int localSlot, CompatPickupWireMap wireMap, float now,
            out int ownerSlot, out uint beamId, out bool committed)
        {
            ownerSlot = 0;
            beamId = 0;
            committed = false;

            CompatBeamMeshHeader header;
            if (!CompatBeamMeshCodec.TryDecodeHeader(packet, length, expectedMagic, expectedRevision,
                maxPeers, localSlot, wireMap, out header))
            {
                FramesRejected++;
                return false;
            }
            if (!CompatBeamMeshCodec.ValidateChunkVertices(packet, header.Count))
            {
                FramesRejected++;
                return false;
            }

            ownerSlot = header.Slot;
            beamId = header.Id;
            ulong key = MakeKey(header.Slot, header.Id);
            if (ended.Contains(key)) return true;

            int total = header.TotalVertices;
            int start = header.StartVertex;
            int count = header.Count;
            int chunkIndex = start / CompatBeamMeshWire.ChunkVertices;

            PendingSlot pSlot, sSlot, stored = null;
            pending.TryGetValue(key, out pSlot);
            superseded.TryGetValue(key, out sSlot);
            bool inSuperseded = false;

            if (pSlot != null && pSlot.Header.Sequence == header.Sequence) stored = pSlot;
            else if (sSlot != null && sSlot.Header.Sequence == header.Sequence)
            {
                stored = sSlot;
                inSuperseded = true;
            }

            if (stored != null)
            {
                if (!CompatBeamMeshCodec.SameFrameHeader(ref stored.Header, ref header))
                {
                    ReleasePendingSlot(key, inSuperseded);
                    RecordRejectedSequence(key, header.Sequence);
                    ConflictRejects++;
                    FramesRejected++;
                    return false;
                }
            }
            else
            {
                ActiveBeam existingActive;
                bool hasActive = active.TryGetValue(key, out existingActive);
                if (hasActive && !CompatBeamMeshCodec.SameBeamIdentity(ref existingActive.Frame.Header, ref header))
                {
                    StaleDrops++;
                    return true;
                }

                uint rejected;
                if (rejectedSequences.TryGetValue(key, out rejected)
                    && unchecked((int)(header.Sequence - rejected)) <= 0)
                {
                    StaleDrops++;
                    return true;
                }

                uint newest = pSlot != null ? pSlot.Header.Sequence
                    : sSlot != null ? sSlot.Header.Sequence : 0u;
                if (newest != 0u && unchecked((int)(header.Sequence - newest)) < 0)
                {
                    StaleDrops++;
                    return true;
                }
                if (pSlot == null && sSlot == null && hasActive
                    && unchecked((int)(header.Sequence - existingActive.Frame.Header.Sequence)) <= 0)
                {
                    StaleDrops++;
                    return true;
                }

                // Single-chunk fast path: commit directly without allocating pending arrays.
                int totalChunks = CompatBeamMeshCodec.ChunkCount(total);
                if (totalChunks == 1)
                {
                    if (!hasActive && active.Count >= CompatBeamMeshWire.MaxActiveBeams)
                    {
                        FramesRejected++;
                        return false;
                    }
                    if (pSlot != null) ReleasePendingSlot(key, false);
                    if (sSlot != null) ReleasePendingSlot(key, true);
                    CommitDirectSingleChunk(key, existingActive, ref header, packet, count, now);
                    committed = true;
                    return true;
                }

                if (pending.Count >= CompatBeamMeshWire.MaxPendingFrames
                    || (!hasActive && active.Count >= CompatBeamMeshWire.MaxActiveBeams))
                {
                    FramesRejected++;
                    return false;
                }
                int frameBytes = total * CompatBeamMeshWire.VertexPendingBytes;
                if (pendingBytes + supersededBytes + frameBytes > CompatBeamMeshWire.MaxPendingBytes)
                {
                    FramesRejected++;
                    return false;
                }

                if (totalChunks > 64)
                {
                    FramesRejected++;
                    return false;
                }

                if (pSlot == null)
                {
                    if (sSlot != null)
                    {
                        superseded.Remove(key);
                        supersededBytes -= sSlot.PendingBytes;
                        pending[key] = sSlot;
                        pendingBytes += sSlot.PendingBytes;
                        pSlot = sSlot;
                        sSlot = null;
                    }
                }
                else if (sSlot != null)
                {
                    superseded.Remove(key);
                    supersededBytes -= sSlot.PendingBytes;
                    ReturnPendingSlot(sSlot, true);
                }

                if (pSlot != null)
                {
                    pending.Remove(key);
                    pendingBytes -= pSlot.PendingBytes;
                    superseded[key] = pSlot;
                    supersededBytes += pSlot.PendingBytes;
                }

                stored = RentPendingSlot();
                stored.Header = header;
                stored.Vertices = RentVertices(total);
                stored.ReceivedMask = 0UL;
                stored.TotalChunks = totalChunks;
                stored.ReceivedCount = 0;
                stored.PendingBytes = frameBytes;
                stored.PendingSince = now;
                pending[key] = stored;
                pendingBytes += frameBytes;
            }

            if (chunkIndex < 0 || chunkIndex >= 64 || chunkIndex >= stored.TotalChunks)
            {
                ReleasePendingSlot(key, inSuperseded);
                FramesRejected++;
                return false;
            }

            stored.LastPacket = now;
            ulong chunkBit = 1UL << chunkIndex;
            if ((stored.ReceivedMask & chunkBit) != 0UL)
            {
                if (CompatBeamMeshCodec.SameChunkPayload(stored.Vertices, start, packet, count))
                    return true;
                ReleasePendingSlot(key, inSuperseded);
                RecordRejectedSequence(key, header.Sequence);
                ConflictRejects++;
                FramesRejected++;
                return false;
            }

            if (!CompatBeamMeshCodec.TryDecodeChunkVertices(packet, count, stored.Vertices, start))
            {
                ReleasePendingSlot(key, inSuperseded);
                FramesRejected++;
                return false;
            }

            stored.ReceivedMask |= chunkBit;
            stored.ReceivedCount++;
            if (stored.ReceivedCount != stored.TotalChunks) return true;

            if (inSuperseded)
            {
                superseded.Remove(key);
                supersededBytes -= stored.PendingBytes;
            }
            else
            {
                pending.Remove(key);
                pendingBytes -= stored.PendingBytes;
                if (sSlot != null && sSlot != stored)
                {
                    superseded.Remove(key);
                    supersededBytes -= sSlot.PendingBytes;
                    ReturnPendingSlot(sSlot, true);
                }
            }

            ActiveBeam target;
            if (active.TryGetValue(key, out target)
                && unchecked((int)(stored.Header.Sequence - target.Frame.Header.Sequence)) <= 0)
            {
                ReturnPendingSlot(stored, true);
                StaleDrops++;
                return true;
            }

            if (target == null)
            {
                if (active.Count >= CompatBeamMeshWire.MaxActiveBeams)
                {
                    ReturnPendingSlot(stored, true);
                    FramesRejected++;
                    return false;
                }
                target = new ActiveBeam();
                active[key] = target;
            }

            if (target.Frame.Vertices != null) ReturnVertices(target.Frame.Vertices);
            target.Frame.Header = stored.Header;
            target.Frame.Vertices = stored.Vertices;
            target.Frame.VertexCount = stored.Header.TotalVertices;
            target.LastPacket = now;
            target.Generation++;
            ReturnPendingSlot(stored, false);
            if (onDirty != null)
            {
                target.Dirty = true;
                onDirty(key, target.Generation);
            }
            else if (sink != null)
            {
                target.RenderHandle = sink.Apply(target.RenderHandle, target.Frame);
            }
            FramesCommitted++;
            committed = true;
            return true;
        }

        private void CommitDirectSingleChunk(ulong key, ActiveBeam target, ref CompatBeamMeshHeader header,
            byte[] packet, int count, float now)
        {
            if (target == null)
            {
                target = new ActiveBeam();
                active[key] = target;
            }
            if (target.Frame.Vertices == null || target.Frame.Vertices.Length < count)
            {
                if (target.Frame.Vertices != null) ReturnVertices(target.Frame.Vertices);
                target.Frame.Vertices = RentVertices(count);
            }
            CompatBeamMeshCodec.TryDecodeChunkVertices(packet, count, target.Frame.Vertices, 0);
            target.Frame.Header = header;
            target.Frame.VertexCount = count;
            target.LastPacket = now;
            target.Generation++;
            if (onDirty != null)
            {
                target.Dirty = true;
                onDirty(key, target.Generation);
            }
            else if (sink != null)
            {
                target.RenderHandle = sink.Apply(target.RenderHandle, target.Frame);
            }
            FramesCommitted++;
        }

        internal bool ApplyDirty(ulong key, uint generation)
        {
            ActiveBeam beam;
            if (!active.TryGetValue(key, out beam)) return false;
            if (!beam.Dirty) return false;
            beam.Dirty = false;
            if (sink != null) beam.RenderHandle = sink.Apply(beam.RenderHandle, beam.Frame);
            return true;
        }

        internal bool TryGetActiveFrameWithLastPacket(ulong key, out CompatBeamMeshFrame frame, out float lastPacket)
        {
            ActiveBeam beam;
            if (active.TryGetValue(key, out beam))
            {
                frame = beam.Frame;
                lastPacket = beam.LastPacket;
                return true;
            }
            frame = null;
            lastPacket = 0f;
            return false;
        }

        internal void CollectActiveFrames(List<CompatBeamMeshFrame> target)
        {
            if (target == null || active.Count == 0) return;
            foreach (ActiveBeam beam in active.Values)
            {
                if (beam != null && beam.Frame != null && beam.Frame.VertexCount > 0)
                    target.Add(beam.Frame);
            }
        }

        internal bool TryGetActiveFrame(int slot, uint id, out CompatBeamMeshFrame frame)
        {
            ActiveBeam beam;
            if (active.TryGetValue(MakeKey(slot, id), out beam))
            {
                frame = beam.Frame;
                return true;
            }
            frame = null;
            return false;
        }

        internal void EndBeam(int slot, uint id)
        {
            if (id == 0) return;
            ulong key = MakeKey(slot, id);
            ended.Add(key);
            ReleasePendingSlot(key, false);
            ReleasePendingSlot(key, true);
            DestroyActive(key);
        }

        internal void Tick(float now)
        {
            if (pending.Count > 0)
            {
                scratchKeys.Clear();
                foreach (KeyValuePair<ulong, PendingSlot> pair in pending)
                {
                    if (now - pair.Value.PendingSince > CompatBeamMeshWire.PendingReassemblySeconds)
                        scratchKeys.Add(pair.Key);
                }
                for (int i = 0; i < scratchKeys.Count; i++) ReleasePendingSlot(scratchKeys[i], false);
            }

            if (superseded.Count > 0)
            {
                scratchKeys.Clear();
                foreach (KeyValuePair<ulong, PendingSlot> pair in superseded)
                {
                    if (now - pair.Value.PendingSince > CompatBeamMeshWire.PendingReassemblySeconds)
                        scratchKeys.Add(pair.Key);
                }
                for (int i = 0; i < scratchKeys.Count; i++) ReleasePendingSlot(scratchKeys[i], true);
            }

            if (active.Count > 0)
            {
                scratchKeys.Clear();
                foreach (KeyValuePair<ulong, ActiveBeam> pair in active)
                {
                    if (now - pair.Value.LastPacket > CompatBeamMeshWire.ActiveStaleSeconds)
                        scratchKeys.Add(pair.Key);
                }
                for (int i = 0; i < scratchKeys.Count; i++) DestroyActive(scratchKeys[i]);
            }
        }

        internal void RetireSlot(int slot)
        {
            if (pending.Count > 0)
            {
                scratchKeys.Clear();
                foreach (ulong key in pending.Keys)
                    if ((int)(key >> 32) == slot) scratchKeys.Add(key);
                for (int i = 0; i < scratchKeys.Count; i++) ReleasePendingSlot(scratchKeys[i], false);
            }

            if (superseded.Count > 0)
            {
                scratchKeys.Clear();
                foreach (ulong key in superseded.Keys)
                    if ((int)(key >> 32) == slot) scratchKeys.Add(key);
                for (int i = 0; i < scratchKeys.Count; i++) ReleasePendingSlot(scratchKeys[i], true);
            }

            if (rejectedSequences.Count > 0)
            {
                scratchKeys.Clear();
                foreach (ulong key in rejectedSequences.Keys)
                    if ((int)(key >> 32) == slot) scratchKeys.Add(key);
                for (int i = 0; i < scratchKeys.Count; i++) rejectedSequences.Remove(scratchKeys[i]);
            }

            if (ended.Count > 0)
            {
                scratchKeys.Clear();
                foreach (ulong key in ended)
                    if ((int)(key >> 32) == slot) scratchKeys.Add(key);
                for (int i = 0; i < scratchKeys.Count; i++) ended.Remove(scratchKeys[i]);
            }

            if (active.Count > 0)
            {
                scratchKeys.Clear();
                foreach (ulong key in active.Keys)
                    if ((int)(key >> 32) == slot) scratchKeys.Add(key);
                for (int i = 0; i < scratchKeys.Count; i++) DestroyActive(scratchKeys[i]);
            }
        }

        internal void Clear()
        {
            if (active.Count > 0)
            {
                scratchKeys.Clear();
                foreach (ulong key in active.Keys) scratchKeys.Add(key);
                for (int i = 0; i < scratchKeys.Count; i++) DestroyActive(scratchKeys[i]);
            }
            if (pending.Count > 0)
            {
                foreach (PendingSlot slot in pending.Values) ReturnPendingSlot(slot, true);
                pending.Clear();
            }
            if (superseded.Count > 0)
            {
                foreach (PendingSlot slot in superseded.Values) ReturnPendingSlot(slot, true);
                superseded.Clear();
            }
            ended.Clear();
            rejectedSequences.Clear();
            pendingBytes = 0;
            supersededBytes = 0;
        }

        private void ReleasePendingSlot(ulong key, bool isSuperseded)
        {
            if (isSuperseded)
            {
                PendingSlot stale;
                if (!superseded.TryGetValue(key, out stale)) return;
                supersededBytes -= stale.PendingBytes;
                superseded.Remove(key);
                ReturnPendingSlot(stale, true);
                return;
            }
            PendingSlot current;
            if (!pending.TryGetValue(key, out current)) return;
            pendingBytes -= current.PendingBytes;
            pending.Remove(key);
            ReturnPendingSlot(current, true);
        }

        private void DestroyActive(ulong key)
        {
            ActiveBeam beam;
            if (!active.TryGetValue(key, out beam)) return;
            beam.Generation++;
            beam.Dirty = false;
            active.Remove(key);
            if (sink != null && beam.RenderHandle != null) sink.Destroy(beam.RenderHandle);
            beam.RenderHandle = null;
            if (beam.Frame != null && beam.Frame.Vertices != null)
            {
                ReturnVertices(beam.Frame.Vertices);
                beam.Frame.Vertices = null;
            }
        }

        private void RecordRejectedSequence(ulong key, uint sequence)
        {
            if (rejectedSequences.Count < CompatBeamMeshWire.MaxRejectedEntries
                || rejectedSequences.ContainsKey(key))
                rejectedSequences[key] = sequence;
        }
    }
}
