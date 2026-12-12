using System;
using System.Runtime.InteropServices;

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
        ParallelStart = 4,
        ParallelReport = 5,
        ParallelStatus = 6,
        ParallelTerminal = 7,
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

    public struct ParallelPunchoutReport
    {
        public byte SessionId;
        public byte Slot;
        public byte Flags;
        public MinigameOutcome Outcome;
        public byte Phase;
        public byte HealthPct;
        public byte KeysDropped;
        public int[] Rewards;
    }

    public struct ParallelPunchoutSlotStatus
    {
        public byte State;
        public byte Phase;
        public byte HealthPct;
        public byte Keys;
    }

    public struct ParallelPunchoutStatus
    {
        public byte SessionId;
        public byte ParticipantsMask;
        public byte DoneMask;
        public byte BestKeys;
        public byte BestSlot;
        public ParallelPunchoutSlotStatus[] Slots;
    }

    public struct ParallelPunchoutTerminal
    {
        public byte SessionId;
        public byte ParticipantsMask;
        public MinigameOutcome TeamOutcome;
        public byte WinnerSlot;
        public byte TeamKeys;
        public byte DoneMask;
        public byte WinMask;
        public byte Flags;
        public int[] Rewards;
    }

    public static class MinigameAuthorityWire
    {
        [StructLayout(LayoutKind.Explicit)]
        private struct MinigameAuthorityBits
        {
            [FieldOffset(0)] public uint Word;
            [FieldOffset(0)] private byte B0;
            [FieldOffset(1)] private byte B1;
            [FieldOffset(2)] private byte B2;
            [FieldOffset(3)] private byte B3;
            [FieldOffset(0)] public float Single;
            [FieldOffset(0)] public ushort Short;

            public static void Write(byte[] data, int at, ushort value)
            {
                Check(data, at, 2);
                MinigameAuthorityBits bits = new MinigameAuthorityBits { Short = value };
                data[at] = bits.B0;
                data[at + 1] = bits.B1;
            }

            public static void Write(byte[] data, int at, float value)
            {
                Write(data, at, new MinigameAuthorityBits { Single = value }.Word);
            }

            public static void Write(byte[] data, int at, int value)
            {
                Write(data, at, unchecked((uint)value));
            }

            public static void Write(byte[] data, int at, uint value)
            {
                Check(data, at, 4);
                MinigameAuthorityBits bits = new MinigameAuthorityBits { Word = value };
                data[at] = bits.B0;
                data[at + 1] = bits.B1;
                data[at + 2] = bits.B2;
                data[at + 3] = bits.B3;
            }

            private static void Check(byte[] data, int at, int size)
            {
                if (data == null) throw new ArgumentNullException("data");
                if (at < 0) throw new ArgumentOutOfRangeException("at");
                if (at > data.Length - size) throw new ArgumentException("Destination too short.");
            }
        }

        public const byte Message = 0xF9;
        public const int HeaderSize = 16;
        public const int MaxSlots = 4;
        public const int MaxSpectatorMask = 15;
        public const byte Reliable = 1;
        public const byte ActionCount = 7;
        public const int PartSize = 40;
        public const int SnapshotSize = 112;
        public const int StateSize = 32;
        public const byte MaxParallelKeys = 6;
        public const int MaxParallelRewards = 8;
        public const int ParallelGlassGuonCap = 3;
        public const int GlassGuonStoneId = 565;
        public const byte StartFlagCoopCultist = 1;
        public const byte ReportFlagFinished = 1;
        public const byte ReportFlagSkipped = 2;
        public const byte ParallelSlotAbsent = 0;
        public const byte ParallelSlotFighting = 1;
        public const byte ParallelSlotWin = 2;
        public const byte ParallelSlotLose = 3;
        public const byte ParallelSlotEscape = 4;
        public const byte ParallelSlotAborted = 5;
        public const byte TerminalFlagPlaceWonNpc = 1;
        public const byte TerminalFlagPlaceLostNote = 2;

        public static bool Valid(byte[] data, byte revision)
        {
            return ValidSlice(new PacketSlice(data), revision);
        }

        internal static bool ValidSlice(PacketSlice data, byte revision)
        {
            if (data.Length < HeaderSize || data.Length > WireProtocol.MaxInnerPayload
                || data.ReadUInt32(0) != WireProtocol.Magic
                || data[4] != Message || data[5] != 0
                || data[7] != revision || data.ReadUInt32(8) == 0
                || data[6] == 0 || (data[6] & ~MaxSpectatorMask) != 0
                || data[12] > (byte)MinigameKind.CoopPast
                || data[13] < (byte)MinigameFrame.State || data[13] > (byte)MinigameFrame.ParallelTerminal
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
                    if (data.ReadUInt32(at) == 0 || data.ReadUInt16(at + 4) == ushort.MaxValue)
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
            if (frame >= (byte)MinigameFrame.ParallelStart)
            {
                if (data[12] != (byte)MinigameKind.Punchout || data[16] == 0) return false;
                if (frame == (byte)MinigameFrame.ParallelStart && (data[17] & ~StartFlagCoopCultist) != 0)
                    return false;
                if (frame == (byte)MinigameFrame.ParallelReport)
                {
                    if (data[17] >= MaxSlots || (data[6] & (1 << data[17])) == 0
                        || (data[18] & ~(ReportFlagFinished | ReportFlagSkipped)) != 0
                        || !ValidOutcome(data[19], (data[18] & ReportFlagFinished) == 0)
                        || data[20] > 2 || data[21] > 100
                        || data[22] > MaxParallelKeys || data[23] > MaxParallelRewards)
                        return false;
                }
                if (frame == (byte)MinigameFrame.ParallelStatus)
                {
                    if ((data[17] & ~MaxSpectatorMask) != 0 || data[18] > MaxParallelKeys
                        || (data[19] >= MaxSlots && data[19] != 255))
                        return false;
                    for (int slot = 0; slot < MaxSlots; slot++)
                    {
                        int at = 20 + slot * 5;
                        if (data[at] > ParallelSlotAborted || data[at + 1] > 2
                            || data[at + 2] > 100 || data[at + 3] > MaxParallelKeys)
                            return false;
                    }
                }
                if (frame == (byte)MinigameFrame.ParallelTerminal)
                {
                    if (!ValidOutcome(data[17], false)
                        || (data[18] >= MaxSlots && data[18] != 255)
                        || data[19] > MaxParallelKeys
                        || (data[20] & ~MaxSpectatorMask) != 0
                        || (data[21] & ~MaxSpectatorMask) != 0
                        || data[22] > MaxParallelRewards
                        || (data[23] & ~(TerminalFlagPlaceWonNpc | TerminalFlagPlaceLostNote)) != 0)
                        return false;
                }
            }
            return true;
        }

        private static bool ValidOutcome(byte value, bool allowNone)
        {
            if (value == (byte)MinigameOutcome.None) return allowNone;
            return value == (byte)MinigameOutcome.PunchoutWin
                || value == (byte)MinigameOutcome.PunchoutLose
                || value == (byte)MinigameOutcome.PunchoutEscape
                || value == (byte)MinigameOutcome.Aborted;
        }

        private static bool Finite(PacketSlice data, int at)
        {
            float value = data.ReadSingle(at);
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
                case (byte)MinigameFrame.ParallelStart: return 8;
                case (byte)MinigameFrame.ParallelReport: return 40;
                case (byte)MinigameFrame.ParallelStatus: return 24;
                case (byte)MinigameFrame.ParallelTerminal: return 40;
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
                MinigameAuthorityBits.Write(data, 24 + index * 4, rewards[index]);
            return data;
        }

        public static byte[] BuildParallelStart(uint sequence, byte revision, byte sessionId,
            byte participantsMask, byte flags)
        {
            byte mask = (byte)(participantsMask & MaxSpectatorMask);
            byte[] data = Header(sequence, revision, MinigameKind.Punchout,
                MinigameFrame.ParallelStart, mask == 0 ? (byte)1 : mask);
            data[16] = sessionId == 0 ? (byte)1 : sessionId;
            data[17] = (byte)(flags & StartFlagCoopCultist);
            return data;
        }

        public static void ReadParallelStart(byte[] data, out byte sessionId,
            out byte participantsMask, out byte flags)
        {
            participantsMask = (byte)(data[6] & MaxSpectatorMask);
            sessionId = data[16];
            flags = (byte)(data[17] & StartFlagCoopCultist);
        }

        public static byte[] BuildParallelReport(uint sequence, byte revision,
            ParallelPunchoutReport report)
        {
            byte slot = report.Slot < MaxSlots ? report.Slot : (byte)0;
            byte[] data = Header(sequence, revision, MinigameKind.Punchout,
                MinigameFrame.ParallelReport, (byte)(1 << slot));
            data[16] = report.SessionId == 0 ? (byte)1 : report.SessionId;
            data[17] = slot;
            data[18] = (byte)(report.Flags & (ReportFlagFinished | ReportFlagSkipped));
            data[19] = (byte)report.Outcome;
            data[20] = report.Phase > 2 ? (byte)2 : report.Phase;
            data[21] = report.HealthPct > 100 ? (byte)100 : report.HealthPct;
            data[22] = report.KeysDropped > MaxParallelKeys ? MaxParallelKeys : report.KeysDropped;
            int count = report.Rewards == null ? 0 : Math.Min(MaxParallelRewards, report.Rewards.Length);
            data[23] = (byte)count;
            for (int index = 0; index < count; index++)
                MinigameAuthorityBits.Write(data, 24 + index * 4, report.Rewards[index]);
            return data;
        }

        public static ParallelPunchoutReport ReadParallelReport(byte[] data)
        {
            ParallelPunchoutReport report = new ParallelPunchoutReport();
            report.SessionId = data[16];
            report.Slot = data[17];
            report.Flags = (byte)(data[18] & (ReportFlagFinished | ReportFlagSkipped));
            report.Outcome = (MinigameOutcome)data[19];
            report.Phase = data[20];
            report.HealthPct = data[21];
            report.KeysDropped = data[22];
            report.Rewards = ReadRewards(data, Math.Min(MaxParallelRewards, (int)data[23]));
            return report;
        }

        internal static int[] ReadRewards(byte[] data, int count)
        {
            if (count == 0) return null;
            int[] rewards = new int[count];
            for (int index = 0; index < count; index++)
                rewards[index] = BitConverter.ToInt32(data, 24 + index * 4);
            return rewards;
        }

        public static byte[] BuildParallelStatus(uint sequence, byte revision,
            ParallelPunchoutStatus status)
        {
            byte mask = (byte)(status.ParticipantsMask & MaxSpectatorMask);
            byte[] data = Header(sequence, revision, MinigameKind.Punchout,
                MinigameFrame.ParallelStatus, mask == 0 ? (byte)1 : mask);
            data[16] = status.SessionId == 0 ? (byte)1 : status.SessionId;
            data[17] = (byte)(status.DoneMask & MaxSpectatorMask);
            data[18] = status.BestKeys > MaxParallelKeys ? MaxParallelKeys : status.BestKeys;
            data[19] = status.BestSlot < MaxSlots ? status.BestSlot : (byte)255;
            for (int slot = 0; slot < MaxSlots; slot++)
            {
                ParallelPunchoutSlotStatus slotStatus = status.Slots != null && slot < status.Slots.Length
                    ? status.Slots[slot] : new ParallelPunchoutSlotStatus();
                int at = 20 + slot * 5;
                data[at] = slotStatus.State;
                data[at + 1] = slotStatus.Phase > 2 ? (byte)2 : slotStatus.Phase;
                data[at + 2] = slotStatus.HealthPct > 100 ? (byte)100 : slotStatus.HealthPct;
                data[at + 3] = slotStatus.Keys > MaxParallelKeys ? MaxParallelKeys : slotStatus.Keys;
            }
            return data;
        }

        public static ParallelPunchoutStatus ReadParallelStatus(byte[] data)
        {
            ParallelPunchoutStatus status = new ParallelPunchoutStatus();
            status.ParticipantsMask = (byte)(data[6] & MaxSpectatorMask);
            status.SessionId = data[16];
            status.DoneMask = (byte)(data[17] & MaxSpectatorMask);
            status.BestKeys = data[18];
            status.BestSlot = data[19];
            status.Slots = new ParallelPunchoutSlotStatus[MaxSlots];
            for (int slot = 0; slot < MaxSlots; slot++)
            {
                int at = 20 + slot * 5;
                status.Slots[slot] = new ParallelPunchoutSlotStatus
                {
                    State = data[at],
                    Phase = data[at + 1],
                    HealthPct = data[at + 2],
                    Keys = data[at + 3],
                };
            }
            return status;
        }

        public static byte[] BuildParallelTerminal(uint sequence, byte revision,
            ParallelPunchoutTerminal terminal)
        {
            byte mask = (byte)(terminal.ParticipantsMask & MaxSpectatorMask);
            byte[] data = Header(sequence, revision, MinigameKind.Punchout,
                MinigameFrame.ParallelTerminal, mask == 0 ? (byte)1 : mask);
            data[16] = terminal.SessionId == 0 ? (byte)1 : terminal.SessionId;
            data[17] = (byte)terminal.TeamOutcome;
            data[18] = terminal.WinnerSlot < MaxSlots ? terminal.WinnerSlot : (byte)255;
            data[19] = terminal.TeamKeys > MaxParallelKeys ? MaxParallelKeys : terminal.TeamKeys;
            data[20] = (byte)(terminal.DoneMask & MaxSpectatorMask);
            data[21] = (byte)(terminal.WinMask & MaxSpectatorMask);
            int count = terminal.Rewards == null ? 0 : Math.Min(MaxParallelRewards, terminal.Rewards.Length);
            data[22] = (byte)count;
            data[23] = (byte)(terminal.Flags & (TerminalFlagPlaceWonNpc | TerminalFlagPlaceLostNote));
            for (int index = 0; index < count; index++)
                MinigameAuthorityBits.Write(data, 24 + index * 4, terminal.Rewards[index]);
            return data;
        }

        public static ParallelPunchoutTerminal ReadParallelTerminal(byte[] data)
        {
            ParallelPunchoutTerminal terminal = new ParallelPunchoutTerminal();
            terminal.ParticipantsMask = (byte)(data[6] & MaxSpectatorMask);
            terminal.SessionId = data[16];
            terminal.TeamOutcome = (MinigameOutcome)data[17];
            terminal.WinnerSlot = data[18];
            terminal.TeamKeys = data[19];
            terminal.DoneMask = (byte)(data[20] & MaxSpectatorMask);
            terminal.WinMask = (byte)(data[21] & MaxSpectatorMask);
            terminal.Rewards = ReadRewards(data, Math.Min(MaxParallelRewards, (int)data[22]));
            terminal.Flags = (byte)(data[23] & (TerminalFlagPlaceWonNpc | TerminalFlagPlaceLostNote));
            return terminal;
        }

        private static byte[] Header(uint sequence, byte revision, MinigameKind kind,
            MinigameFrame frame, byte connectedMask)
        {
            int payload = PayloadSize((byte)frame);
            if (payload < 0) throw new ArgumentOutOfRangeException("frame");
            byte[] data = new byte[HeaderSize + payload];
            MinigameAuthorityBits.Write(data, 0, WireProtocol.Magic);
            data[4] = Message;
            data[6] = connectedMask;
            data[7] = revision;
            MinigameAuthorityBits.Write(data, 8, sequence);
            data[12] = (byte)kind;
            data[13] = (byte)frame;
            data[15] = Reliable;
            return data;
        }

        private static void LittleEndian16(byte[] data, int at, ushort value)
        {
            MinigameAuthorityBits.Write(data, at, value);
        }

        private static void Float(byte[] data, int at, float value)
        {
            MinigameAuthorityBits.Write(data, at, value);
        }

        private static void WritePart(byte[] data, int at, MinigamePunchoutPart part)
        {
            MinigameAuthorityBits.Write(data, at, part.Collection);
            MinigameAuthorityBits.Write(data, at + 4, part.Sprite);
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
