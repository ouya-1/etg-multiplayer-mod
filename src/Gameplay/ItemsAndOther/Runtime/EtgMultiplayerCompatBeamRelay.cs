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
        public const byte ImpactKind = 6;
        internal const int ImpactOffset = HeaderSize + 4 * VertexSize;
        internal const int ImpactSize = ImpactOffset + 10;
        public const byte StraightBeamKind = 4;
        public const int StraightBytes = 80;
        public const ushort NoGunWireId = 0xFFFF;

        public const int HeaderSize = 64;
        public const int VertexSize = 14;
        public const int ChunkVertices = 72;
        public const int MaxVertices = 2048;
        public const int MaxChunks = (MaxVertices + ChunkVertices - 1) / ChunkVertices;
        public const int MaxPacketBytes = HeaderSize + ChunkVertices * VertexSize;
        public const int VertexPendingBytes = 24;

        // Common 0x79 shape; non-beam mesh kinds are valid here too.
        internal static bool IsCompleteShape(PacketSlice packet, byte revision)
        {
            if (packet.Length < HeaderSize || packet[7] != revision || packet[20] == 5) return false;
            if (packet[20] == ImpactKind)
                return packet.Length == ImpactSize && packet[6] == 4 && packet.ReadUInt16(26) == 4
                    && packet.ReadUInt16(28) == 0 && (packet[22] & 16) == 0
                    && packet[ImpactOffset] >= 1 && packet[ImpactOffset] <= GenericBeamKind
                    && packet[ImpactOffset + 1] >= 1 && packet[ImpactOffset + 1] <= 2
                    && packet[ImpactOffset + 2] <= 1 && packet.ReadUInt32(ImpactOffset + 4) != 0
                    && packet.ReadUInt32(ImpactOffset + 4) != packet.ReadUInt32(8)
                    && packet.ReadUInt16(ImpactOffset + 8) != 0 && packet.ReadUInt16(16) != NoGunWireId;
            if (packet[20] == StraightBeamKind)
                return packet.Length == StraightBytes && packet[6] == 1;
            int count = packet[6], total = packet.ReadUInt16(26), start = packet.ReadUInt16(28);
            return count > 0 && count <= ChunkVertices && count % 4 == 0
                && total > 0 && total <= MaxVertices && total % 4 == 0
                && start < total && start % ChunkVertices == 0
                && count == Math.Min(ChunkVertices, total - start)
                && packet.Length == HeaderSize + count * VertexSize;
        }

        internal static bool IsAssociatedShape(byte[] data, int at, int size, byte revision, bool negotiated)
        {
            if (!negotiated || data == null || at < 0 || size < HeaderSize + 24
                || at > data.Length - size || data[at+4] != MsgPlayerMesh || data[at+20] != 5
                || data[at+7] != revision) return false;
            byte[] wire = new byte[size];
            Buffer.BlockCopy(data, at, wire, 0, size);
            byte[] canonical; uint id; ulong lease;
            return CompatBeamMeshCodec.TryNormalizeTrail(true, wire,
                delegate(byte[] p) { return IsCompleteShape(new PacketSlice(p), revision); }, out canonical, out id, out lease);
        }

        public const int MaxLocalMeshes = 128;
        public const int MaxActiveBeams = 3 * MaxLocalMeshes;
        public const int MaxPendingFrames = MaxActiveBeams;
        public const int MaxPendingBytes = 4 * 1024 * 1024;
        public const int MaxRejectedEntries = 256;

        // Keep the original two-sender budget for overlapping IDs when ends are lost.
        // Only a source below its own live limit can use the extra sender's worth of slots.
        // Count on new admissions under pressure only, never on active refreshes.
        internal static bool CanAdmit<T>(Dictionary<ulong, T> active, int slot)
        {
            if (active.Count < 2 * MaxLocalMeshes) return true;
            if (active.Count >= MaxActiveBeams) return false;
            int owned = 0;
            foreach (KeyValuePair<ulong, T> entry in active)
                if ((int)(entry.Key >> 32) == slot && ++owned >= MaxLocalMeshes) return false;
            return true;
        }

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
        // Bit 4 is the explicit Raiden/Reverse body marker, independent of either tint flag.
        public const byte AllowedFlagsMask = 31;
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

    // One authenticated PlayerShotOwnerLease owns one book. Never store or compare a
    // local pool generation here: the opaque production lease belongs to the source.
    internal sealed class RemoteTrailBindingBook
    {
        private const int Limit = 4096;
        private readonly Dictionary<uint, uint> meshShots = new Dictionary<uint, uint>();
        private readonly Dictionary<uint, ulong> shotLeases = new Dictionary<uint, ulong>();
        private readonly Dictionary<ulong, uint> leaseShots = new Dictionary<ulong, uint>();
        private readonly HashSet<uint> retiredArt = new HashSet<uint>();
        private readonly Dictionary<uint, uint> visibleArt = new Dictionary<uint, uint>();
        private readonly Dictionary<uint, ulong> frozenShotArt = new Dictionary<uint, ulong>();
        internal static ulong ArtKey(byte kind, ushort template, byte module, byte variant)
        { return ((ulong)kind << 32) | ((ulong)template << 16) | ((ulong)module << 8) | variant; }
        internal void RememberArt(uint shot, ulong art)
        { if (shot != 0 && !frozenShotArt.ContainsKey(shot) && shotLeases.ContainsKey(shot)) frozenShotArt.Add(shot, art); }
        internal bool MatchesArt(uint shot, ulong art)
        { ulong old; return frozenShotArt.TryGetValue(shot, out old) && old == art; }
        internal bool IsSuppressed(uint shot) { return retiredArt.Contains(shot) || visibleArt.ContainsKey(shot); }

        // A draw decision belongs to the frozen mesh -> shot -> source lease in THIS book.
        // The remote lease is opaque; it is never compared with a receiver-local pool index.
        internal bool SetDrawable(uint mesh, bool drawable, bool terminal, out uint shot)
        {
            if (!meshShots.TryGetValue(mesh, out shot) || shot == 0) return false;
            uint current;
            if (terminal) { retiredArt.Add(shot); visibleArt.Remove(shot); }
            else if (drawable && !retiredArt.Contains(shot)) visibleArt[shot] = mesh;
            else if (visibleArt.TryGetValue(shot, out current) && current == mesh) visibleArt.Remove(shot);
            return true;
        }

        internal bool Allows(uint mesh, uint shot, ulong sourceLease)
        {
            if (mesh == 0 || (shot == 0) != (sourceLease == 0)) return false;
            uint oldShot;
            if (meshShots.TryGetValue(mesh, out oldShot) && oldShot != shot) return false;
            ulong oldLease;
            if (shot != 0 && shotLeases.TryGetValue(shot, out oldLease) && oldLease != sourceLease)
                return false;
            uint leasedShot;
            if (sourceLease != 0 && leaseShots.TryGetValue(sourceLease, out leasedShot) && leasedShot != shot) return false;
            // At capacity retain every old decision. Canonical traffic remains available,
            // but no new mesh can later convert from an unrecorded plain fragment.
            return shot == 0 || meshShots.ContainsKey(mesh) || meshShots.Count < Limit;
        }

        // Called only after semantic validation and admission of a new fragment.
        internal void Remember(uint mesh, uint shot, ulong sourceLease)
        {
            // Validate every key before mutating any index (including direct callers).
            if (!Allows(mesh, shot, sourceLease)) return;
            if (meshShots.Count < Limit && !meshShots.ContainsKey(mesh)) meshShots.Add(mesh, shot);
            if (shot != 0 && !shotLeases.ContainsKey(shot))
            {
                shotLeases.Add(shot, sourceLease);
                leaseShots.Add(sourceLease, shot);
            }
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

        // Validate canonical bytes using the caller's original, context-aware route. Never
        // accept the wrapper's lengths as a substitute for material/asset/fragment checks.
        private const byte AssociatedKind = 5;
        private const int AssociationTail = 24;
        internal enum AssociationRole : byte { SameArtTrail = 1, BeamBody = 2, BeamImpact = 3 }

        private static bool AssociationShape(byte[] frame, byte baseKind, int length)
        {
            if (frame == null || length < CompatBeamMeshWire.HeaderSize || length > frame.Length
                || frame[4] != CompatBeamMeshWire.MsgPlayerMesh || baseKind < 1 || baseKind > 4
                || (frame[22] & ~CompatBeamMeshWire.AllowedFlagsMask) != 0) return false;
            if (baseKind == CompatBeamMeshWire.StraightBeamKind)
                return length == CompatBeamMeshWire.StraightBytes && frame[6] == 1;
            int count = frame[6], total = ReadUInt16(frame,26), start = ReadUInt16(frame,28);
            return count > 0 && count <= CompatBeamMeshWire.ChunkVertices && (count & 3) == 0
                && total > 0 && total <= CompatBeamMeshWire.MaxVertices && (total & 3) == 0
                && start < total && start % CompatBeamMeshWire.ChunkVertices == 0
                && count == Math.Min(CompatBeamMeshWire.ChunkVertices, total - start)
                && frame[55] == 0 && length == PacketLength(count);
        }

        internal static bool TryWrapTrail(bool negotiated, byte[] canonical, uint shotId,
            ulong productionLease, out byte[] wire)
        {
            wire = null;
            if (!negotiated || shotId == 0 || productionLease == 0 || canonical == null
                || canonical.Length < CompatBeamMeshWire.HeaderSize
                || !AssociationShape(canonical, canonical[20], canonical.Length)) return false;
            int n = canonical.Length;
            byte[] b = new byte[n + AssociationTail];
            Buffer.BlockCopy(canonical,0,b,0,n);
            b[n] = b[20]; b[20] = AssociatedKind; b[n+1] = (byte)AssociationRole.SameArtTrail;
            b[n+2] = b[n+3] = 0xff;
            WriteUInt32(b,n+4,shotId);
            WriteUInt32(b,n+8,(uint)productionLease); WriteUInt32(b,n+12,(uint)(productionLease >> 32));
            wire = b;
            return true;
        }

        internal static bool TryNormalizeTrail(bool negotiated, byte[] wire,
            Func<byte[],bool> validateCanonical, out byte[] canonical, out uint shotId, out ulong productionLease)
        {
            canonical = null; shotId = 0; productionLease = 0;
            if (!negotiated || validateCanonical == null || wire == null
                || wire.Length < CompatBeamMeshWire.HeaderSize + AssociationTail || wire[20] != AssociatedKind) return false;
            int n = wire.Length - AssociationTail;
            if (!AssociationShape(wire, wire[n], n)) return false;
            // Roles 2 and 3 are deliberately unimplemented; do not relay or claim visibility.
            if (wire[n+1] != (byte)AssociationRole.SameArtTrail || wire[n+2] != 255 || wire[n+3] != 255
                || ReadUInt32(wire,n+16) != 0 || ReadUInt32(wire,n+20) != 0) return false;
            uint id = ReadUInt32(wire,n+4);
            ulong lease = ReadUInt32(wire,n+8) | ((ulong)ReadUInt32(wire,n+12) << 32);
            if (id == 0 || lease == 0) return false;
            byte[] b = new byte[n]; Buffer.BlockCopy(wire,0,b,0,n); b[20] = wire[n];
            if (!validateCanonical(b)) return false;
            canonical = b; shotId = id; productionLease = lease;
            return true;
        }

        // A relay may preserve source-provided metadata, but never synthesizes identity for
        // an unassociated sender. Both layouts retain the admitted origin slot and binding.
        internal struct TrailPacket
        {
            internal byte[] Canonical, Associated;
            internal uint ShotId;
            internal ulong SourceLease;

            internal byte[] ForRecipient(bool negotiated)
            {
                return negotiated && Associated != null ? Associated : Canonical;
            }
        }

        internal static bool TryReadRoute(bool negotiated, byte[] input, Func<byte[], bool> validShape,
            out TrailPacket route)
        {
            route = default(TrailPacket);
            byte kind;
            if (!TryPeekPacketKind(input, out kind) || validShape == null) return false;
            if (kind != AssociatedKind)
            {
                if (kind < 1 || (kind > 4 && kind != CompatBeamMeshWire.ImpactKind) || !validShape(input)) return false;
                route.Canonical = input;
                return true;
            }
            if (!TryNormalizeTrail(negotiated, input, validShape, out route.Canonical,
                out route.ShotId, out route.SourceLease)) return false;
            route.Associated = input;
            return true;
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

        internal static void DecodeValidatedChunkVertices(byte[] packet, int count,
            CompatBeamVertex[] destination, int destStart)
        {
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

        // UV endpoints are normalized u16s. Tail: layer, sorting order, uniform
        // vertex color and four packed corner indices preserving the original winding.
        internal static bool TryEncodeStraightBeam(uint magic, byte revision, CompatBeamMeshHeader h,
            CompatBeamVertex[] v, int peers, byte[] b)
        {
            if (b == null || b.Length != CompatBeamMeshWire.StraightBytes || v == null || v.Length < 4
                || !ValidateHeaderFields(ref h, 4, peers) || h.BlackBullet != 0 || h.EmissiveColorPower != 0)
                return false;
            CompatBeamVertex a = v[0];
            int end = -1, side = -1;
            for (int i = 0; i < 4; i++)
            {
                CompatBeamVertex p = v[i];
                if (!ValidateVertex(ref p) || p.R != a.R || p.G != a.G || p.B != a.B || p.A != a.A)
                    return false;
                if (p.V == a.V && p.U != a.U) end = i;
                if (p.U == a.U && p.V != a.V) side = i;
            }
            if (end < 0 || side < 0) return false;
            float dx = v[end].X - a.X, dy = v[end].Y - a.Y;
            float len = (float)Math.Sqrt(dx * dx + dy * dy);
            if (len < 0.001f) return false;
            dx /= len; dy /= len;
            float width = dx * (v[side].Y - a.Y) - dy * (v[side].X - a.X);
            bool flip = width < 0;
            width = Math.Abs(width);
            if (width < 0.001f) return false;
            float ox = (a.X + v[side].X) * .5f, oy = (a.Y + v[side].Y) * .5f;
            float bottom = flip ? v[side].V : a.V, top = flip ? a.V : v[side].V;
            int order = 0, seen = 0;
            for (int i = 0; i < 4; i++)
            {
                CompatBeamVertex p = v[i];
                if ((p.U != a.U && p.U != v[end].U) || (p.V != bottom && p.V != top)) return false;
                int corner = (p.U == a.U ? 0 : 1) | (p.V == bottom ? 0 : 2);
                seen |= 1 << corner;
                order |= corner << (2 * i);
                float along = (corner & 1) == 0 ? 0 : len;
                float across = (corner < 2 ? -.5f : .5f) * width;
                float ex = p.X - (ox + dx * along - dy * across);
                float ey = p.Y - (oy + dy * along + dx * across);
                float ez = p.Z - a.Z;
                if (ex * ex + ey * ey + ez * ez > .000001f) return false;
            }
            h.PosX += ox; h.PosY += oy; h.PosZ += a.Z;
            if (seen != 15 || !ValidateHeaderFields(ref h, 4, peers)
                || Math.Abs(dx * len) + Math.Abs(dy * width * .5f) >= 510.99f
                || Math.Abs(dy * len) + Math.Abs(dx * width * .5f) >= 510.99f) return false;
            WriteUInt32(b, 0, magic);
            b[4] = CompatBeamMeshWire.MsgPlayerMesh; b[5] = h.Slot; b[6] = 1; b[7] = revision;
            WriteUInt32(b, 8, h.Id); WriteUInt32(b, 12, h.Sequence);
            WriteUInt16(b, 16, h.WireGunId); b[18] = b[19] = 0;
            b[20] = CompatBeamMeshWire.StraightBeamKind; b[21] = 0; b[22] = h.Flags; b[23] = h.Shader;
            WriteUInt16(b, 24, h.SpriteId); WriteUInt16(b, 26, h.Pattern);
            WriteSingle(b, 28, h.PosX); WriteSingle(b, 32, h.PosY); WriteSingle(b, 36, h.PosZ);
            WriteSingle(b, 40, dx); WriteSingle(b, 44, dy);
            WriteSingle(b, 48, len); WriteSingle(b, 52, width); WriteSingle(b, 56, h.Emission);
            b[60] = h.TintR; b[61] = h.TintG; b[62] = h.TintB; b[63] = h.TintA;
            WriteUInt16(b, 64, QuantizeUv(a.U)); WriteUInt16(b, 66, QuantizeUv(bottom));
            WriteUInt16(b, 68, QuantizeUv(v[end].U)); WriteUInt16(b, 70, QuantizeUv(top));
            b[72] = h.Layer; WriteInt16(b, 73, h.SortingOrder);
            b[75] = a.R; b[76] = a.G; b[77] = a.B; b[78] = a.A; b[79] = (byte)order;
            return true;
        }

        internal static bool TryDecodeStraightBeam(byte[] b, uint magic, byte revision, int peers,
            int localSlot, CompatPickupWireMap map, CompatBeamVertex[] v, out CompatBeamMeshHeader h)
        {
            h = default(CompatBeamMeshHeader);
            if (b == null || b.Length != CompatBeamMeshWire.StraightBytes || v == null || v.Length < 4
                || ReadUInt32(b, 0) != magic || b[4] != CompatBeamMeshWire.MsgPlayerMesh
                || b[5] == localSlot || b[6] != 1 || b[7] != revision || b[18] != 0 || b[19] != 0
                || b[20] != CompatBeamMeshWire.StraightBeamKind || b[21] != 0) return false;
            // Normalize to generic identity for sequence and lifetime checks across fallback transitions.
            h.Kind = CompatBeamMeshWire.GenericBeamKind; h.Count = 4; h.TotalVertices = 4;
            h.Slot = b[5]; h.Revision = revision; h.Id = ReadUInt32(b, 8); h.Sequence = ReadUInt32(b, 12);
            h.WireGunId = ReadUInt16(b, 16); h.Flags = b[22]; h.Shader = b[23];
            h.SpriteId = ReadUInt16(b, 24); h.Pattern = ReadUInt16(b, 26);
            h.PosX = ReadSingle(b, 28); h.PosY = ReadSingle(b, 32); h.PosZ = ReadSingle(b, 36);
            h.Emission = ReadSingle(b, 56);
            h.TintR = b[60]; h.TintG = b[61]; h.TintB = b[62]; h.TintA = b[63];
            h.Layer = b[72]; h.SortingOrder = ReadInt16(b, 73);
            float dx = ReadSingle(b, 40), dy = ReadSingle(b, 44);
            float len = ReadSingle(b, 48), width = ReadSingle(b, 52);
            if (!ValidateHeaderFields(ref h, 4, peers) || !CompatBeamRelayPolicy.IsValidReceivedWireGunId(map, h.WireGunId)
                || !IsFinite(dx) || !IsFinite(dy) || Math.Abs(dx * dx + dy * dy - 1f) > .0001f
                || !IsFinite(len) || !IsFinite(width) || len <= 0 || width <= 0) return false;
            int seen = 0;
            for (int i = 0; i < 4; i++)
            {
                int corner = (b[79] >> (2 * i)) & 3;
                seen |= 1 << corner;
                float along = (corner & 1) == 0 ? 0 : len;
                float across = (corner < 2 ? -.5f : .5f) * width;
                v[i].X = dx * along - dy * across;
                v[i].Y = dy * along + dx * across;
                v[i].Z = 0;
                v[i].U = ReadUInt16(b, (corner & 1) == 0 ? 64 : 68) / 65535f;
                v[i].V = ReadUInt16(b, corner < 2 ? 66 : 70) / 65535f;
                v[i].R = b[75]; v[i].G = b[76]; v[i].B = b[77]; v[i].A = b[78];
                if (!ValidateVertex(ref v[i])) return false;
                v[i].X = QuantizeOffset(v[i].X) / 64f;
                v[i].Y = QuantizeOffset(v[i].Y) / 64f;
            }
            return seen == 15;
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
            bool forwardable;
            return IngestDecodedHeader(packet, ref header, null, now, out ownerSlot, out beamId, out committed, out forwardable);
        }

        internal bool IngestDecodedHeader(byte[] packet, ref CompatBeamMeshHeader header,
            CompatBeamVertex[] straightQuad, float now, out int ownerSlot, out uint beamId, out bool committed,
            out bool forwardable)
        {
            // Valid but ignored packets are consumed, never relayed or counted as commits.
            forwardable = false;
            committed = false;
            if (straightQuad == null && !CompatBeamMeshCodec.ValidateChunkVertices(packet, header.Count))
            {
                ownerSlot = 0;
                beamId = 0;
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

                if (!hasActive && !CompatBeamMeshWire.CanAdmit(active, header.Slot))
                {
                    FramesRejected++;
                    return false;
                }

                // Single-chunk fast path: commit directly without allocating pending arrays.
                int totalChunks = CompatBeamMeshCodec.ChunkCount(total);
                if (totalChunks == 1)
                {
                    if (pSlot != null) ReleasePendingSlot(key, false);
                    if (sSlot != null) ReleasePendingSlot(key, true);
                    CommitDirectSingleChunk(key, existingActive, ref header, packet, straightQuad, count, now);
                    forwardable = committed = true;
                    return true;
                }

                if (pending.Count >= CompatBeamMeshWire.MaxPendingFrames)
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

            CompatBeamMeshCodec.DecodeValidatedChunkVertices(packet, count, stored.Vertices, start);

            stored.LastPacket = now;
            stored.ReceivedMask |= chunkBit;
            stored.ReceivedCount++;
            if (stored.ReceivedCount != stored.TotalChunks)
            {
                forwardable = true;
                return true;
            }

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
                if (!CompatBeamMeshWire.CanAdmit(active, header.Slot))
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
            forwardable = committed = true;
            return true;
        }

        private void CommitDirectSingleChunk(ulong key, ActiveBeam target, ref CompatBeamMeshHeader header,
            byte[] packet, CompatBeamVertex[] straightQuad, int count, float now)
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
            if (straightQuad != null) Array.Copy(straightQuad, target.Frame.Vertices, count);
            else CompatBeamMeshCodec.DecodeValidatedChunkVertices(packet, count, target.Frame.Vertices, 0);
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
