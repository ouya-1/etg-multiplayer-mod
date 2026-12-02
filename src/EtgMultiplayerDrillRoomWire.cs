using System;

namespace EtgMultiplayer
{
    public enum DrillRoomOperation : byte
    {
        Duplicate = 1,
        Fallback = 2,
        Expand = 3,
        Shrink = 4,
        ChestState = 5,
        ParticipantEnter = 6,
        ParticipantReturn = 7,
        ParticipantFollowers = 8,
        ParticipantShrink = 9,
        ParticipantRelease = 10,
        ParticipantCameraRelease = 11,
        ParticipantCameraHold = 12,
        ParticipantFade = 13,
        ParticipantRestore = 14,
        Acknowledgement = 15,
        CreepyEye = 16
    }

    [Flags]
    public enum DrillParticipantState : byte
    {
        None = 0,
        InTarget = 1,
        Shrink = 2,
        CameraHeld = 4,
        Entered = 8
    }

    [Flags]
    public enum DrillChestFlags : byte
    {
        SourceParent = 1,
        TargetParent = 2,
        SourceRegistered = 4,
        TargetRegistered = 8,
        Locked = 16,
        PreventFuse = 32,
        Invulnerable = 64,
        InTarget = 128
    }

    public struct DrillRoomEvent
    {
        public DrillRoomOperation Operation;
        public uint Sequence;
        public int SourceX, SourceY, TargetX, TargetY, Width, Height;
        public int ChestId;
        public float ChestX, ChestY, ChestZ;
        public DrillChestFlags ChestFlags;
        public byte Slot;
        public DrillParticipantState ParticipantState;
        public Guid Participant;
        public float PlayerX, PlayerY;
    }

    public static class DrillRoomWire
    {
        public const byte Message = 0xF8;
        public const int Size = 80;
        public const int AcknowledgementSize = 12;

        public static byte[] BuildAcknowledgement(uint sequence, byte revision)
        {
            byte[] packet = new byte[AcknowledgementSize];
            Array.Copy(BitConverter.GetBytes(WireProtocol.Magic), packet, 4);
            packet[4] = Message;
            packet[5] = (byte)DrillRoomOperation.Acknowledgement;
            packet[7] = revision;
            Array.Copy(BitConverter.GetBytes(sequence), 0, packet, 8, 4);
            return packet;
        }

        public static byte[] Build(DrillRoomEvent value, byte revision)
        {
            byte[] packet = new byte[Size];
            Array.Copy(BitConverter.GetBytes(WireProtocol.Magic), packet, 4);
            packet[4] = Message;
            packet[5] = (byte)value.Operation;
            packet[6] = (byte)value.ChestFlags;
            packet[7] = revision;
            Array.Copy(BitConverter.GetBytes(value.Sequence), 0, packet, 8, 4);
            Array.Copy(BitConverter.GetBytes(value.SourceX), 0, packet, 12, 4);
            Array.Copy(BitConverter.GetBytes(value.SourceY), 0, packet, 16, 4);
            Array.Copy(BitConverter.GetBytes(value.TargetX), 0, packet, 20, 4);
            Array.Copy(BitConverter.GetBytes(value.TargetY), 0, packet, 24, 4);
            Array.Copy(BitConverter.GetBytes(value.Width), 0, packet, 28, 4);
            Array.Copy(BitConverter.GetBytes(value.Height), 0, packet, 32, 4);
            Array.Copy(BitConverter.GetBytes(value.ChestId), 0, packet, 36, 4);
            Array.Copy(BitConverter.GetBytes(value.ChestX), 0, packet, 40, 4);
            Array.Copy(BitConverter.GetBytes(value.ChestY), 0, packet, 44, 4);
            Array.Copy(BitConverter.GetBytes(value.ChestZ), 0, packet, 48, 4);
            packet[52] = value.Slot;
            packet[53] = (byte)value.ParticipantState;
            Array.Copy(value.Participant.ToByteArray(), 0, packet, 56, 16);
            Array.Copy(BitConverter.GetBytes(value.PlayerX), 0, packet, 72, 4);
            Array.Copy(BitConverter.GetBytes(value.PlayerY), 0, packet, 76, 4);
            return packet;
        }

        public static bool Valid(byte[] packet, byte revision)
        {
            return Valid(packet, 0, packet == null ? 0 : packet.Length, revision);
        }

        internal static bool Valid(byte[] packet, int offset, int length, byte revision)
        {
            if (packet == null || offset < 0 || (length != Size && length != AcknowledgementSize)
                || offset > packet.Length - length || packet[offset + 4] != Message
                || packet[offset + 7] != revision || BitConverter.ToUInt32(packet, offset) != WireProtocol.Magic) return false;
            if (length == AcknowledgementSize)
                return packet[offset + 5] == (byte)DrillRoomOperation.Acknowledgement && packet[offset + 6] == 0;
            if ((packet[offset + 6] & 3) == 3 || (packet[offset + 53] & ~15) != 0
                || packet[offset + 54] != 0 || packet[offset + 55] != 0) return false;
            DrillRoomEvent value = Read(packet, offset);
            if (value.Operation == DrillRoomOperation.CreepyEye)
                return value.Sequence != 0 && value.TargetX >= 0 && value.TargetY >= 0
                    && value.TargetX <= short.MaxValue && value.TargetY <= short.MaxValue
                    && value.Width == 24 && value.Height == 24
                    && value.SourceX == 0 && value.SourceY == 0 && value.ChestId == 0
                    && value.ChestX == 0f && value.ChestY == 0f && value.ChestZ == 0f
                    && value.ChestFlags == 0 && value.Slot == 0
                    && value.ParticipantState == DrillParticipantState.None && value.Participant == Guid.Empty
                    && value.PlayerX == 0f && value.PlayerY == 0f;
            return value.Operation >= DrillRoomOperation.Duplicate && value.Operation <= DrillRoomOperation.ParticipantRestore
                && (value.Operation == DrillRoomOperation.ParticipantRestore
                    ? (value.ParticipantState & DrillParticipantState.Entered) != 0
                    : value.ParticipantState == DrillParticipantState.None)
                && value.Sequence != 0 && value.SourceX >= 0 && value.SourceY >= 0
                && value.TargetX >= 0 && value.TargetY >= 0
                && value.SourceX <= short.MaxValue && value.SourceY <= short.MaxValue
                && value.TargetX <= short.MaxValue && value.TargetY <= short.MaxValue
                && value.Width > 0 && value.Width <= 1024 && value.Height > 0 && value.Height <= 1024
                && value.ChestId > 0
                && !float.IsNaN(value.ChestX) && !float.IsInfinity(value.ChestX)
                && !float.IsNaN(value.ChestY) && !float.IsInfinity(value.ChestY)
                && !float.IsNaN(value.ChestZ) && !float.IsInfinity(value.ChestZ)
                && value.Slot <= 3 && (value.Operation < DrillRoomOperation.ParticipantEnter || value.Participant != Guid.Empty)
                && !float.IsNaN(value.PlayerX) && !float.IsInfinity(value.PlayerX)
                && !float.IsNaN(value.PlayerY) && !float.IsInfinity(value.PlayerY);
        }

        public static DrillRoomEvent Read(byte[] packet)
        {
            return Read(packet, 0);
        }

        private static DrillRoomEvent Read(byte[] packet, int offset)
        {
            int guid = offset + 56;
            return new DrillRoomEvent {
                Operation = (DrillRoomOperation)packet[offset + 5], Sequence = BitConverter.ToUInt32(packet, offset + 8),
                SourceX = BitConverter.ToInt32(packet, offset + 12), SourceY = BitConverter.ToInt32(packet, offset + 16),
                TargetX = BitConverter.ToInt32(packet, offset + 20), TargetY = BitConverter.ToInt32(packet, offset + 24),
                Width = BitConverter.ToInt32(packet, offset + 28), Height = BitConverter.ToInt32(packet, offset + 32),
                ChestId = BitConverter.ToInt32(packet, offset + 36), ChestFlags = (DrillChestFlags)packet[offset + 6],
                ChestX = BitConverter.ToSingle(packet, offset + 40), ChestY = BitConverter.ToSingle(packet, offset + 44),
                ChestZ = BitConverter.ToSingle(packet, offset + 48), Slot = packet[offset + 52],
                ParticipantState = (DrillParticipantState)packet[offset + 53],
                Participant = new Guid(BitConverter.ToInt32(packet, guid), BitConverter.ToInt16(packet, guid + 4),
                    BitConverter.ToInt16(packet, guid + 6), packet[guid + 8], packet[guid + 9], packet[guid + 10],
                    packet[guid + 11], packet[guid + 12], packet[guid + 13], packet[guid + 14], packet[guid + 15]),
                PlayerX = BitConverter.ToSingle(packet, offset + 72), PlayerY = BitConverter.ToSingle(packet, offset + 76)
            };
        }
    }
}
