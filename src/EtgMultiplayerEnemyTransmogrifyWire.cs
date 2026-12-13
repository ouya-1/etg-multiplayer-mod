using System;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Text;

namespace EtgMultiplayer
{
    // #1459: Host-authoritative enemy transmogrify event (AIActor.Transmogrify).
    // Additive opcode 0x1F (Event / ReliableNoNagle, floor-scoped, wire revision stays 255).
    //
    // Exact wire layout (25 + guidLen + vfxLen bytes):
    //   [0..3]   Magic (ETGM LE)
    //   [4]      Message = 0x1F
    //   [5]      Flags: bit0=HasVfx, bit1=Chicken, bit2=HasNewEntityId, bit3=registered VFX token
    //   [6]      guidLen (1..64)
    //   [7]      ProtocolRevision
    //   [8..9]   entityId (u16, old enemy wire id)
    //   [10..11] newEntityId (u16, spawned enemy wire id when FlagHasNewEntityId, else 0xFFFF)
    //   [12..15] posX (f32, finite)
    //   [16..19] posY (f32, finite)
    //   [20..23] sequence (u32, monotonic > 0)
    //   [24]     vfxLen (0 when !FlagHasVfx, else 1..96)
    //   [25 .. 25+guidLen-1]             ASCII newGuid
    //   [25+guidLen .. 25+guidLen+vfxLen-1] ASCII vfxName (absent when vfxLen == 0)
    public static class EnemyTransmogrifyWire
    {
        public const byte Message = WireProtocol.MsgEnemyTransmogrify;
        public const byte FlagHasVfx = 0x01;
        public const byte FlagChicken = 0x02;
        public const byte FlagHasNewEntityId = 0x04;
        public const byte FlagRegisteredVfx = 0x08;
        public const byte DefinedFlags = FlagHasVfx | FlagChicken | FlagHasNewEntityId | FlagRegisteredVfx;
        public const ushort NoEntityId = 0xFFFF;
        public const int HeaderSize = 25;
        public const int MaxGuidLength = 64;
        public const int MaxVfxLength = 96;
        public const int FlagsOffset = 5;
        public const int GuidLengthOffset = 6;
        public const int RevisionOffset = 7;
        public const int EntityIdOffset = 8;
        public const int NewEntityIdOffset = 10;
        public const int PosXOffset = 12;
        public const int PosYOffset = 16;
        public const int SequenceOffset = 20;
        public const int VfxLengthOffset = 24;
        public const string AudioAppearEvent = "Play_ENM_wizardred_appear_01";
        public const string AudioChickenCluckEvent = "Play_PET_chicken_cluck_01";
        public const string ChickenPrefabName = "Chicken";
        public const string StockPoof = "VFX_Item_Spawn_Poof";

        [StructLayout(LayoutKind.Explicit)]
        private struct WireWord
        {
            [FieldOffset(0)] public ushort Short;
            [FieldOffset(0)] public uint UInt;
            [FieldOffset(0)] public float Float;
            [FieldOffset(0)] private byte b0;
            [FieldOffset(1)] private byte b1;
            [FieldOffset(2)] private byte b2;
            [FieldOffset(3)] private byte b3;

            public void Write16(byte[] packet, int offset)
            {
                packet[offset] = b0;
                packet[offset + 1] = b1;
            }

            public void Write(byte[] packet, int offset)
            {
                packet[offset] = b0;
                packet[offset + 1] = b1;
                packet[offset + 2] = b2;
                packet[offset + 3] = b3;
            }
        }

        public static byte[] Build(ushort entityId, ushort newEntityId, bool hasNewEntityId,
            string newGuid, float posX, float posY, string vfxName, bool isChicken,
            uint sequence, byte revision)
        {
            if (sequence == 0u || !IsFinite(posX) || !IsFinite(posY)) return null;
            if (!IsValidAsciiToken(newGuid, 1, MaxGuidLength, false)) return null;
            bool hasVfx = !string.IsNullOrEmpty(vfxName);
            if (hasVfx && !IsValidAsciiToken(vfxName, 1, MaxVfxLength, true)) return null;
            if (!hasNewEntityId) newEntityId = NoEntityId;

            byte[] guidBytes = Encoding.ASCII.GetBytes(newGuid);
            byte[] vfxBytes = hasVfx ? Encoding.ASCII.GetBytes(vfxName) : null;
            int vfxLen = vfxBytes != null ? vfxBytes.Length : 0;
            int total = HeaderSize + guidBytes.Length + vfxLen;
            if (total > WireProtocol.MaxInnerPayload) return null;

            byte flags = 0;
            if (hasVfx)
            {
                flags |= FlagHasVfx;
                if (vfxName != StockPoof) flags |= FlagRegisteredVfx;
            }
            if (isChicken) flags |= FlagChicken;
            if (hasNewEntityId) flags |= FlagHasNewEntityId;

            byte[] packet = new byte[total];
            new WireWord { UInt = unchecked((uint)WireProtocol.Magic) }.Write(packet, 0);
            packet[4] = Message;
            packet[FlagsOffset] = flags;
            packet[GuidLengthOffset] = (byte)guidBytes.Length;
            packet[RevisionOffset] = revision;
            new WireWord { Short = entityId }.Write16(packet, EntityIdOffset);
            new WireWord { Short = newEntityId }.Write16(packet, NewEntityIdOffset);
            new WireWord { Float = posX }.Write(packet, PosXOffset);
            new WireWord { Float = posY }.Write(packet, PosYOffset);
            new WireWord { UInt = sequence }.Write(packet, SequenceOffset);
            packet[VfxLengthOffset] = (byte)vfxLen;
            Array.Copy(guidBytes, 0, packet, HeaderSize, guidBytes.Length);
            if (vfxLen > 0) Array.Copy(vfxBytes, 0, packet, HeaderSize + guidBytes.Length, vfxLen);
            return packet;
        }

        // Input is our own wrapped broadcast. Keep the same event, sequence and floor envelope
        // for a C384 recipient that only understands native prefab names; omit only the optional art.
        internal static byte[] WithoutRegisteredVfx(byte[] wrapped)
        {
            int at = WireProtocol.EnvelopeSize;
            int innerLength = HeaderSize + wrapped[at + GuidLengthOffset];
            byte[] plain = new byte[at + innerLength];
            Buffer.BlockCopy(wrapped, 0, plain, 0, plain.Length);
            plain[WireProtocol.OffsetInnerLength] = (byte)innerLength;
            plain[WireProtocol.OffsetInnerLength + 1] = (byte)(innerLength >> 8);
            plain[at + FlagsOffset] &= unchecked((byte)~(FlagRegisteredVfx | FlagHasVfx));
            plain[at + VfxLengthOffset] = 0;
            return plain;
        }

        public static bool Validate(byte[] data, byte revision)
        {
            return ValidateRange(data, 0, data == null ? 0 : data.Length, revision);
        }

        internal static bool ValidateRange(byte[] data, int start, int packetLength, byte revision)
        {
            if (data == null || packetLength < HeaderSize || packetLength > WireProtocol.MaxInnerPayload)
                return false;
            if (BitConverter.ToUInt32(data, start) != WireProtocol.Magic) return false;
            if (data[start + 4] != Message || data[start + RevisionOffset] != revision) return false;
            byte flags = data[start + FlagsOffset];
            if ((flags & ~DefinedFlags) != 0) return false;
            int guidLen = data[start + GuidLengthOffset];
            if (guidLen < 1 || guidLen > MaxGuidLength) return false;
            int vfxLen = data[start + VfxLengthOffset];
            bool hasVfx = (flags & FlagHasVfx) != 0;
            if (hasVfx)
            {
                if (vfxLen < 1 || vfxLen > MaxVfxLength) return false;
            }
            else if (vfxLen != 0 || (flags & FlagRegisteredVfx) != 0)
            {
                return false;
            }
            if (packetLength != HeaderSize + guidLen + vfxLen) return false;
            if ((flags & FlagHasNewEntityId) == 0 && BitConverter.ToUInt16(data, start + NewEntityIdOffset) != NoEntityId)
                return false;
            if (BitConverter.ToUInt32(data, start + SequenceOffset) == 0u) return false;
            float posX = BitConverter.ToSingle(data, start + PosXOffset);
            float posY = BitConverter.ToSingle(data, start + PosYOffset);
            if (!IsFinite(posX) || !IsFinite(posY)) return false;
            if (!IsAsciiBytes(data, start + HeaderSize, guidLen, false)) return false;
            if (vfxLen > 0 && !IsAsciiBytes(data, start + HeaderSize + guidLen, vfxLen, true)) return false;
            return true;
        }

        public static bool TryRead(byte[] data, byte revision, out EnemyTransmogrifyFrame frame)
        {
            frame = null;
            if (!Validate(data, revision)) return false;
            byte flags = data[FlagsOffset];
            int guidLen = data[GuidLengthOffset];
            int vfxLen = data[VfxLengthOffset];
            EnemyTransmogrifyFrame parsed = new EnemyTransmogrifyFrame();
            parsed.EntityId = BitConverter.ToUInt16(data, EntityIdOffset);
            parsed.NewEntityId = BitConverter.ToUInt16(data, NewEntityIdOffset);
            parsed.HasNewEntityId = (flags & FlagHasNewEntityId) != 0;
            parsed.PosX = BitConverter.ToSingle(data, PosXOffset);
            parsed.PosY = BitConverter.ToSingle(data, PosYOffset);
            parsed.Sequence = BitConverter.ToUInt32(data, SequenceOffset);
            parsed.HasVfx = (flags & FlagHasVfx) != 0;
            parsed.IsChicken = (flags & FlagChicken) != 0;
            parsed.NewGuid = Encoding.ASCII.GetString(data, HeaderSize, guidLen);
            parsed.VfxName = vfxLen > 0 ? Encoding.ASCII.GetString(data, HeaderSize + guidLen, vfxLen) : null;
            // Older hosts send Unity object names, not registry keys. Only the fixed native name is meaningful.
            if ((flags & FlagRegisteredVfx) == 0 && parsed.VfxName != StockPoof)
            {
                parsed.HasVfx = false;
                parsed.VfxName = null;
            }
            frame = parsed;
            return true;
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private static bool IsValidAsciiToken(string text, int minLen, int maxLen, bool allowSpace)
        {
            if (string.IsNullOrEmpty(text) || text.Length < minLen || text.Length > maxLen) return false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (allowSpace) { if (c < 0x20 || c > 0x7E) return false; }
                else { if (c < 0x21 || c > 0x7E) return false; }
            }
            return true;
        }

        private static bool IsAsciiBytes(byte[] data, int offset, int length, bool allowSpace)
        {
            byte min = allowSpace ? (byte)0x20 : (byte)0x21;
            for (int i = 0; i < length; i++)
            {
                byte b = data[offset + i];
                if (b < min || b > 0x7E) return false;
            }
            return true;
        }
    }

    public sealed class EnemyTransmogrifyFrame
    {
        public ushort EntityId;
        public ushort NewEntityId;
        public bool HasNewEntityId;
        public string NewGuid;
        public float PosX;
        public float PosY;
        public bool HasVfx;
        public string VfxName;
        public bool IsChicken;
        public uint Sequence;
    }

    public enum EnemyTransmogrifyResult
    {
        Applied = 0,
        DuplicateEntity = 1,
        AlreadySameForm = 2,
        UnknownPrefab = 3,
        InvalidFrame = 4,
    }

    public interface IEnemyTransmogrifyClientView
    {
        bool TryResolvePrefab(string guid, out string prefabName, out string actorName);
        bool TryGetReplicaForm(int entityId, out bool isTransmogrified, out string actorName);
        void SpawnPoofVfx(string vfxName, float posX, float posY);
        void PlayAudio(int entityId, string eventName);
        void SwapReplicaResource(int oldEntityId, int newEntityId, string newGuid, float posX, float posY);
        void RetireOldReplica(int oldEntityId);
    }

    public sealed class EnemyTransmogrifyTracker
    {
        private readonly HashSet<ushort> appliedEntities = new HashSet<ushort>();
        private uint nextSequence;

        public void Reset()
        {
            appliedEntities.Clear();
        }

        public bool HasApplied(ushort entityId)
        {
            return appliedEntities.Contains(entityId);
        }

        public static bool CanTransmogrifyForm(bool isTransmogrified, string currentActorName, string targetActorName)
        {
            return !isTransmogrified || !string.Equals(currentActorName, targetActorName, StringComparison.Ordinal);
        }

        public bool TryBuildHostPacket(int oldWireId, int spawnedNewWireId, string newGuid,
            string prefabName, float posX, float posY, string vfxName, byte revision, out byte[] packet)
        {
            packet = null;
            if (oldWireId < 0 || oldWireId > ushort.MaxValue || string.IsNullOrEmpty(newGuid))
                return false;
            bool hasNewId = spawnedNewWireId >= 0 && spawnedNewWireId <= ushort.MaxValue && spawnedNewWireId != oldWireId;
            ushort newId = hasNewId ? (ushort)spawnedNewWireId : EnemyTransmogrifyWire.NoEntityId;
            bool isChicken = string.Equals(prefabName, EnemyTransmogrifyWire.ChickenPrefabName, StringComparison.Ordinal);
            uint seq = ++nextSequence;
            if (seq == 0u) seq = ++nextSequence;
            packet = EnemyTransmogrifyWire.Build((ushort)oldWireId, newId, hasNewId, newGuid,
                posX, posY, vfxName, isChicken, seq, revision);
            return packet != null;
        }

        public EnemyTransmogrifyResult ApplyClientFrame(EnemyTransmogrifyFrame frame, IEnemyTransmogrifyClientView view)
        {
            if (frame == null || view == null || string.IsNullOrEmpty(frame.NewGuid))
                return EnemyTransmogrifyResult.InvalidFrame;
            if (appliedEntities.Contains(frame.EntityId))
                return EnemyTransmogrifyResult.DuplicateEntity;

            string prefabName, targetActorName;
            if (!view.TryResolvePrefab(frame.NewGuid, out prefabName, out targetActorName))
                return EnemyTransmogrifyResult.UnknownPrefab;

            bool oldIsTransmogrified;
            string oldActorName;
            if (view.TryGetReplicaForm(frame.EntityId, out oldIsTransmogrified, out oldActorName)
                && !string.IsNullOrEmpty(targetActorName)
                && !CanTransmogrifyForm(oldIsTransmogrified, oldActorName, targetActorName))
            {
                return EnemyTransmogrifyResult.AlreadySameForm;
            }

            appliedEntities.Add(frame.EntityId);
            if (frame.HasVfx && !string.IsNullOrEmpty(frame.VfxName))
                view.SpawnPoofVfx(frame.VfxName, frame.PosX, frame.PosY);

            view.PlayAudio(frame.EntityId, EnemyTransmogrifyWire.AudioAppearEvent);
            if (frame.IsChicken || string.Equals(prefabName, EnemyTransmogrifyWire.ChickenPrefabName, StringComparison.Ordinal))
                view.PlayAudio(frame.EntityId, EnemyTransmogrifyWire.AudioChickenCluckEvent);

            int newEntityId = frame.HasNewEntityId ? (int)frame.NewEntityId : -1;
            view.SwapReplicaResource(frame.EntityId, newEntityId, frame.NewGuid, frame.PosX, frame.PosY);
            view.RetireOldReplica(frame.EntityId);
            return EnemyTransmogrifyResult.Applied;
        }
    }
}
