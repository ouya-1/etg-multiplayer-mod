using System;

namespace EtgMultiplayer
{
    public enum MinigameKind : byte
    {
        None = 0,
        Punchout = 1,
        CoopPast = 2,
    }

    public enum MinigameFrame : byte
    {
        State = 1,
        Action = 2,
        Terminal = 3,
    }

    public enum MinigameOutcome : byte
    {
        None = 0,
        PunchoutWin = 1,
        PunchoutLose = 2,
        PunchoutEscape = 3,
        Aborted = 5,
    }

    public struct MinigamePunchoutPart
    {
        public uint Collection;
        public ushort Sprite;
        public byte Flags;
        public float X, Y, Z, Angle, ScaleX, ScaleY, Height, ClipTime;
    }

    public struct MinigamePunchoutSnapshot
    {
        public MinigamePunchoutPart Player;
        public MinigamePunchoutPart Opponent;
        public byte PlayerId;
        public byte PlayerStars;
        public byte PlayerVisible;
        public byte OpponentPhase;
        public byte OpponentVisible;
        public byte HudVisible;
        public float PlayerHealth;
        public float OpponentHealth;
        public float Timer;
        public byte TimerMinuteTens;
        public byte TimerMinuteOnes;
        public byte TimerSecondTens;
        public byte TimerSecondOnes;
        public float HideUi;
        public float HideControls;
    }

    public static class MinigameAuthorityWire
    {
        public const byte Message = 0xF9;
        public const int HeaderSize = 16;
        public const int MaxSlots = 4;
        public const int MaxSpectatorMask = 15;
        public const byte Reliable = 1;
        public const byte ActionCount = 7;
        public const int PartSize = 40;
        public const int SnapshotSize = 112;
        public const int StateSize = 32;

        public static bool Valid(byte[] data, byte revision)
        {
            if (data == null || data.Length < HeaderSize || data.Length > WireProtocol.MaxInnerPayload
                || BitConverter.ToUInt32(data, 0) != WireProtocol.Magic
                || data[4] != Message || data[5] != 0
                || data[7] != revision || BitConverter.ToUInt32(data, 8) == 0
                || data[6] == 0
                || data[12] > (byte)MinigameKind.CoopPast
                || data[13] < (byte)MinigameFrame.State || data[13] > (byte)MinigameFrame.Terminal
                || data[14] != 0 || data[15] != Reliable)
                return false;
            byte frame = data[13];
            int payload = PayloadSize(frame);
            if (payload < 0 || data.Length != HeaderSize + payload) return false;
            if (frame == (byte)MinigameFrame.State)
            {
                if (!Finite(data, 28) || !Finite(data, 32) || !Finite(data, 36)) return false;
                if ((data[18] & ~MaxSpectatorMask) != 0 || data[17] >= MaxSlots) return false;
                if ((data[6] & (1 << data[17])) == 0
                    || (data[6] & ~MaxSpectatorMask) != 0) return false;
                int snapshot = HeaderSize + StateSize;
                for (int part = 0; part < 2; part++)
                {
                    int at = snapshot + part * PartSize;
                    if (BitConverter.ToUInt32(data, at) == 0
                        || BitConverter.ToUInt16(data, at + 4) == ushort.MaxValue)
                        return false;
                    if ((data[at + 6] & ~31) != 0) return false;
                    for (int partOffset = 8; partOffset <= PartSize - 4; partOffset += 4)
                        if (!Finite(data, at + partOffset)) return false;
                }
                if (!Finite(data, snapshot + 2 * PartSize + 8)
                    || !Finite(data, snapshot + 2 * PartSize + 12)
                    || !Finite(data, snapshot + 2 * PartSize + 16)
                    || !Finite(data, snapshot + 2 * PartSize + 24)
                    || !Finite(data, snapshot + 2 * PartSize + 28)) return false;
            }
            if (frame == (byte)MinigameFrame.Action
                && (data[18] == 0 || data[16] >= MaxSlots || data[17] == 0
                    || data[17] >= (1 << ActionCount))) return false;
            if (frame == (byte)MinigameFrame.Terminal && data[21] > 4) return false;
            return true;
        }

        private static bool Finite(byte[] data, int at)
        {
            float value = ReadFloat(data, at);
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        public static float ReadFloat(byte[] data, int at)
        {
            return BitConverter.ToSingle(data, at);
        }

        public static int ReadInt(byte[] data, int at)
        {
            return BitConverter.ToInt32(data, at);
        }

        public static int PayloadSize(byte frame)
        {
            switch (frame)
            {
                case (byte)MinigameFrame.State: return StateSize + SnapshotSize;
                case (byte)MinigameFrame.Action: return 16;
                case (byte)MinigameFrame.Terminal: return 24;
                default: return -1;
            }
        }

        public static byte[] BuildState(uint sequence, byte revision, MinigameKind kind,
            byte phase, byte controllerSlot, byte spectatorMask, byte round, byte connectedMask,
            byte roomX, byte roomY, ushort roomWidth, ushort roomHeight,
            float playerHealth, float opponentHealth, float timer,
            MinigamePunchoutSnapshot snapshot)
        {
            byte[] data = Header(sequence, revision, kind, MinigameFrame.State,
                (byte)((connectedMask | spectatorMask | (1 << controllerSlot)) & MaxSpectatorMask));
            data[16] = phase;
            data[17] = controllerSlot;
            data[18] = spectatorMask;
            data[19] = 0;
            data[20] = 0;
            data[21] = round;
            data[22] = roomX;
            data[23] = roomY;
            LittleEndian16(data, 24, roomWidth);
            LittleEndian16(data, 26, roomHeight);
            Float(data, 28, playerHealth);
            Float(data, 32, opponentHealth);
            Float(data, 36, timer);
            int at = HeaderSize + StateSize;
            WritePart(data, at, snapshot.Player);
            WritePart(data, at + PartSize, snapshot.Opponent);
            at += 2 * PartSize;
            data[at] = snapshot.PlayerId;
            data[at + 1] = snapshot.PlayerStars;
            data[at + 2] = snapshot.PlayerVisible;
            data[at + 3] = snapshot.OpponentPhase;
            data[at + 4] = snapshot.OpponentVisible;
            data[at + 5] = snapshot.HudVisible;
            Float(data, at + 8, snapshot.PlayerHealth);
            Float(data, at + 12, snapshot.OpponentHealth);
            Float(data, at + 16, snapshot.Timer);
            data[at + 20] = snapshot.TimerMinuteTens;
            data[at + 21] = snapshot.TimerMinuteOnes;
            data[at + 22] = snapshot.TimerSecondTens;
            data[at + 23] = snapshot.TimerSecondOnes;
            Float(data, at + 24, snapshot.HideUi);
            Float(data, at + 28, snapshot.HideControls);
            return data;
        }

        public static MinigamePunchoutSnapshot ReadSnapshot(byte[] data)
        {
            int at = HeaderSize + StateSize;
            MinigamePunchoutSnapshot snapshot = new MinigamePunchoutSnapshot();
            snapshot.Player = ReadPart(data, at);
            snapshot.Opponent = ReadPart(data, at + PartSize);
            at += 2 * PartSize;
            snapshot.PlayerId = data[at];
            snapshot.PlayerStars = data[at + 1];
            snapshot.PlayerVisible = data[at + 2];
            snapshot.OpponentPhase = data[at + 3];
            snapshot.OpponentVisible = data[at + 4];
            snapshot.HudVisible = data[at + 5];
            snapshot.PlayerHealth = ReadFloat(data, at + 8);
            snapshot.OpponentHealth = ReadFloat(data, at + 12);
            snapshot.Timer = ReadFloat(data, at + 16);
            snapshot.TimerMinuteTens = data[at + 20];
            snapshot.TimerMinuteOnes = data[at + 21];
            snapshot.TimerSecondTens = data[at + 22];
            snapshot.TimerSecondOnes = data[at + 23];
            snapshot.HideUi = ReadFloat(data, at + 24);
            snapshot.HideControls = ReadFloat(data, at + 28);
            return snapshot;
        }

        public static byte[] BuildAction(uint sequence, byte revision, MinigameKind kind,
            byte slot, byte actionMask, byte round)
        {
            byte[] data = Header(sequence, revision, kind, MinigameFrame.Action,
                (byte)(1 << slot));
            data[16] = slot;
            data[17] = actionMask;
            data[18] = round;
            return data;
        }

        public static byte[] BuildTerminal(uint sequence, byte revision, MinigameKind kind,
            MinigameOutcome outcome, byte winnerSlot, byte controllerSlot, byte spectatorMask,
            byte keysDropped, int[] rewards)
        {
            byte[] data = Header(sequence, revision, kind, MinigameFrame.Terminal,
                (byte)((spectatorMask | (controllerSlot < MaxSlots ? 1 << controllerSlot : 1)) & MaxSpectatorMask));
            data[16] = (byte)outcome;
            data[17] = winnerSlot;
            data[18] = controllerSlot;
            data[19] = spectatorMask;
            data[20] = keysDropped;
            int count = rewards == null ? 0 : rewards.Length;
            if (count > 4) count = 4;
            data[21] = (byte)count;
            for (int index = 0; index < count; index++)
                BitConverter.GetBytes(rewards[index]).CopyTo(data, 24 + index * 4);
            return data;
        }

        private static byte[] Header(uint sequence, byte revision, MinigameKind kind,
            MinigameFrame frame, byte connectedMask)
        {
            int payload = PayloadSize((byte)frame);
            if (payload < 0) throw new ArgumentOutOfRangeException("frame");
            byte[] data = new byte[HeaderSize + payload];
            BitConverter.GetBytes(WireProtocol.Magic).CopyTo(data, 0);
            data[4] = Message;
            data[6] = connectedMask;
            data[7] = revision;
            BitConverter.GetBytes(sequence).CopyTo(data, 8);
            data[12] = (byte)kind;
            data[13] = (byte)frame;
            data[15] = Reliable;
            return data;
        }

        private static void LittleEndian16(byte[] data, int at, ushort value)
        {
            BitConverter.GetBytes(value).CopyTo(data, at);
        }

        private static void Float(byte[] data, int at, float value)
        {
            BitConverter.GetBytes(value).CopyTo(data, at);
        }

        private static void WritePart(byte[] data, int at, MinigamePunchoutPart part)
        {
            BitConverter.GetBytes(part.Collection).CopyTo(data, at);
            BitConverter.GetBytes(part.Sprite).CopyTo(data, at + 4);
            data[at + 6] = part.Flags;
            Float(data, at + 8, part.X);
            Float(data, at + 12, part.Y);
            Float(data, at + 16, part.Z);
            Float(data, at + 20, part.Angle);
            Float(data, at + 24, part.ScaleX);
            Float(data, at + 28, part.ScaleY);
            Float(data, at + 32, part.Height);
            Float(data, at + 36, part.ClipTime);
        }

        private static MinigamePunchoutPart ReadPart(byte[] data, int at)
        {
            MinigamePunchoutPart part = new MinigamePunchoutPart();
            part.Collection = BitConverter.ToUInt32(data, at);
            part.Sprite = BitConverter.ToUInt16(data, at + 4);
            part.Flags = data[at + 6];
            part.X = ReadFloat(data, at + 8);
            part.Y = ReadFloat(data, at + 12);
            part.Z = ReadFloat(data, at + 16);
            part.Angle = ReadFloat(data, at + 20);
            part.ScaleX = ReadFloat(data, at + 24);
            part.ScaleY = ReadFloat(data, at + 28);
            part.Height = ReadFloat(data, at + 32);
            part.ClipTime = ReadFloat(data, at + 36);
            return part;
        }
    }
}
