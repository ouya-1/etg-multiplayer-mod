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
            if (packet != null && packet.Length == AcknowledgementSize)
                return BitConverter.ToUInt32(packet, 0) == WireProtocol.Magic
                    && packet[4] == Message && packet[5] == (byte)DrillRoomOperation.Acknowledgement
                    && packet[6] == 0 && packet[7] == revision;
            if (packet == null || packet.Length != Size || packet[4] != Message
                || (packet[6] & 3) == 3 || packet[7] != revision
                || (packet[53] & ~15) != 0 || packet[54] != 0 || packet[55] != 0
                || BitConverter.ToUInt32(packet, 0) != WireProtocol.Magic) return false;
            DrillRoomEvent value = Read(packet);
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
            byte[] participant = new byte[16];
            Array.Copy(packet, 56, participant, 0, 16);
            return new DrillRoomEvent {
                Operation = (DrillRoomOperation)packet[5], Sequence = BitConverter.ToUInt32(packet, 8),
                SourceX = BitConverter.ToInt32(packet, 12), SourceY = BitConverter.ToInt32(packet, 16),
                TargetX = BitConverter.ToInt32(packet, 20), TargetY = BitConverter.ToInt32(packet, 24),
                Width = BitConverter.ToInt32(packet, 28), Height = BitConverter.ToInt32(packet, 32),
                ChestId = BitConverter.ToInt32(packet, 36), ChestFlags = (DrillChestFlags)packet[6],
                ChestX = BitConverter.ToSingle(packet, 40), ChestY = BitConverter.ToSingle(packet, 44),
                ChestZ = BitConverter.ToSingle(packet, 48), Slot = packet[52],
                ParticipantState = (DrillParticipantState)packet[53], Participant = new Guid(participant),
                PlayerX = BitConverter.ToSingle(packet, 72), PlayerY = BitConverter.ToSingle(packet, 76)
            };
        }
    }
}
