using System;

namespace EtgMultiplayer
{
    public static class CoopPastDuelWire
    {
        public const byte Message = 0xFB;
        public const int Size = 64;

        public const byte KindState = 1;
        public const byte KindHit = 2;
        public const byte KindWinner = 3;
        public const byte KindClear = 4;

        public const byte PhaseWaiting = 0;
        public const byte PhaseIntro = 1;
        public const byte PhaseFight = 2;
        public const byte PhaseOutro = 3;
        public const byte PhaseComplete = 4;

        public const byte NoSlot = 255;

        public struct Packet
        {
            public byte Kind;
            public uint Sequence;
            public ushort Round;
            public byte SlotA;
            public byte SlotB;
            public byte ConnectedMask;
            public byte SpectatorMask;
            public byte Phase;
            public byte Winner;
            public byte Attacker;
            public byte Target;
            public uint ShotId;
            public float Damage;
            public int DamageTypes;
            public float DirectionX;
            public float DirectionY;
            public float HitX;
            public float HitY;
        }

        public static byte[] BuildState(uint sequence, ushort round, int slotA, int slotB,
            byte connectedMask, byte phase, int winner, byte revision)
        {
            if (!ValidPair(slotA, slotB, connectedMask) || round == 0
                || phase < PhaseIntro || phase > PhaseComplete) return null;
            if ((phase == PhaseOutro || phase == PhaseComplete)
                ? !ValidWinner(winner, slotA, slotB, connectedMask)
                : winner != NoSlot) return null;
            return Build(KindState, sequence, round, slotA, slotB, connectedMask, phase, winner,
                NoSlot, NoSlot, 0u, 0f, 0, 0f, 0f, 0f, 0f, revision);
        }

        public static byte[] BuildHit(uint sequence, ushort round, int slotA, int slotB,
            byte connectedMask, int attacker, int target, uint shotId, float damage, int damageTypes,
            float directionX, float directionY, float hitX, float hitY, byte revision)
        {
            if (!ValidConnectedPair(slotA, slotB, connectedMask) || round == 0
                || !ValidDuelSlot(attacker, slotA, slotB, connectedMask)
                || !ValidDuelSlot(target, slotA, slotB, connectedMask)
                || attacker == target || shotId == 0u || !Finite(damage) || damage <= 0f
                || damage > 1000000f || !Finite(directionX) || !Finite(directionY)
                || !Finite(hitX) || !Finite(hitY)) return null;
            return Build(KindHit, sequence, round, slotA, slotB, connectedMask, PhaseFight, NoSlot,
                attacker, target, shotId, damage, damageTypes, directionX, directionY, hitX, hitY, revision);
        }

        public static byte[] BuildWinner(uint sequence, ushort round, int slotA, int slotB,
            byte connectedMask, int winner, byte revision)
        {
            if (!ValidPair(slotA, slotB, connectedMask) || round == 0
                || !ValidWinner(winner, slotA, slotB, connectedMask)) return null;
            return Build(KindWinner, sequence, round, slotA, slotB, connectedMask, PhaseOutro, winner,
                NoSlot, NoSlot, 0u, 0f, 0, 0f, 0f, 0f, 0f, revision);
        }

        public static byte[] BuildClear(uint sequence, byte revision)
        {
            if (sequence == 0u) return null;
            return Build(KindClear, sequence, 0, NoSlot, NoSlot, 0, PhaseWaiting, NoSlot,
                NoSlot, NoSlot, 0u, 0f, 0, 0f, 0f, 0f, 0f, revision);
        }

        public static bool TryRead(byte[] data, byte revision, out Packet packet)
        {
            return TryReadSlice(new PacketSlice(data), revision, out packet);
        }

        private static bool TryReadSlice(PacketSlice data, byte revision, out Packet packet)
        {
            packet = new Packet();
            if (data.Length != Size || data.ReadUInt32(0) != WireProtocol.Magic
                || data[4] != Message || data[6] != 0 || data[7] != revision) return false;
            byte kind = data[5];
            if (kind < KindState || kind > KindClear) return false;
            uint sequence = data.ReadUInt32(8);
            if (sequence == 0u) return false;
            ushort round = data.ReadUInt16(12);
            byte slotA = data[14];
            byte slotB = data[15];
            byte connectedMask = data[16];
            byte spectatorMask = data[17];
            byte phase = data[18];
            byte winner = data[19];
            if (kind == KindClear)
            {
                if (round != 0 || slotA != NoSlot || slotB != NoSlot || connectedMask != 0
                    || spectatorMask != 0 || phase != PhaseWaiting || winner != NoSlot) return false;
            }
            else
            {
                if (!ValidPair(slotA, slotB, connectedMask)
                    || spectatorMask != SpectatorMask(slotA, slotB, connectedMask)) return false;
                if (kind == KindState)
                {
                    if (phase < PhaseIntro || phase > PhaseComplete) return false;
                    if (phase == PhaseOutro || phase == PhaseComplete)
                    {
                        if (!ValidWinner(winner, slotA, slotB, connectedMask)) return false;
                    }
                    else if (winner != NoSlot) return false;
                }
                else if (kind == KindWinner)
                {
                    if (phase != PhaseOutro && phase != PhaseComplete) return false;
                    if (!ValidWinner(winner, slotA, slotB, connectedMask)) return false;
                }
                else
                {
                    if (phase != PhaseFight || winner != NoSlot) return false;
                    byte attacker = data[20];
                    byte target = data[21];
                    uint shotId = data.ReadUInt32(22);
                    float damage = data.ReadSingle(26);
                    float directionX = data.ReadSingle(34);
                    float directionY = data.ReadSingle(38);
                    float hitX = data.ReadSingle(42);
                    float hitY = data.ReadSingle(46);
                    if (!ValidDuelSlot(attacker, slotA, slotB, connectedMask)
                        || !ValidDuelSlot(target, slotA, slotB, connectedMask)
                        || attacker == target || shotId == 0u || !Finite(damage) || damage <= 0f
                        || damage > 1000000f || !Finite(directionX) || !Finite(directionY)
                        || !Finite(hitX) || !Finite(hitY)) return false;
                }
            }
            packet.Kind = kind;
            packet.Sequence = sequence;
            packet.Round = round;
            packet.SlotA = slotA;
            packet.SlotB = slotB;
            packet.ConnectedMask = connectedMask;
            packet.SpectatorMask = spectatorMask;
            packet.Phase = phase;
            packet.Winner = winner;
            packet.Attacker = data[20];
            packet.Target = data[21];
            packet.ShotId = data.ReadUInt32(22);
            packet.Damage = data.ReadSingle(26);
            packet.DamageTypes = data.ReadInt32(30);
            packet.DirectionX = data.ReadSingle(34);
            packet.DirectionY = data.ReadSingle(38);
            packet.HitX = data.ReadSingle(42);
            packet.HitY = data.ReadSingle(46);
            return true;
        }

        public static bool IsComplete(byte[] data, byte revision)
        {
            return IsCompleteSlice(new PacketSlice(data), revision);
        }

        internal static bool IsCompleteSlice(PacketSlice data, byte revision)
        {
            Packet packet;
            return TryReadSlice(data, revision, out packet);
        }

        private static byte[] Build(byte kind, uint sequence, ushort round, int slotA, int slotB,
            byte connectedMask, byte phase, int winner, int attacker, int target, uint shotId,
            float damage, int damageTypes, float directionX, float directionY, float hitX, float hitY,
            byte revision)
        {
            if (sequence == 0u) return null;
            byte[] packet = new byte[Size];
            Array.Copy(BitConverter.GetBytes(WireProtocol.Magic), 0, packet, 0, 4);
            packet[4] = Message;
            packet[5] = kind;
            packet[6] = 0;
            packet[7] = revision;
            Array.Copy(BitConverter.GetBytes(sequence), 0, packet, 8, 4);
            Array.Copy(BitConverter.GetBytes(round), 0, packet, 12, 2);
            packet[14] = (byte)slotA;
            packet[15] = (byte)slotB;
            packet[16] = connectedMask;
            packet[17] = SpectatorMask(slotA, slotB, connectedMask);
            packet[18] = phase;
            packet[19] = (byte)winner;
            packet[20] = (byte)attacker;
            packet[21] = (byte)target;
            Array.Copy(BitConverter.GetBytes(shotId), 0, packet, 22, 4);
            Array.Copy(BitConverter.GetBytes(damage), 0, packet, 26, 4);
            Array.Copy(BitConverter.GetBytes(damageTypes), 0, packet, 30, 4);
            Array.Copy(BitConverter.GetBytes(directionX), 0, packet, 34, 4);
            Array.Copy(BitConverter.GetBytes(directionY), 0, packet, 38, 4);
            Array.Copy(BitConverter.GetBytes(hitX), 0, packet, 42, 4);
            Array.Copy(BitConverter.GetBytes(hitY), 0, packet, 46, 4);
            return packet;
        }

        private static bool ValidPair(int slotA, int slotB, byte connectedMask)
        {
            if (connectedMask == 0 || (connectedMask & 0xF0) != 0) return false;
            if (slotA < 0 || slotA > 3 || slotB < 0 || slotB > 3 || slotA == slotB) return false;
            return true;
        }

        private static bool ValidConnectedPair(int slotA, int slotB, byte connectedMask)
        {
            return ValidPair(slotA, slotB, connectedMask)
                && (connectedMask & (1 << slotA)) != 0 && (connectedMask & (1 << slotB)) != 0;
        }

        private static bool ValidDuelSlot(int slot, int slotA, int slotB, byte connectedMask)
        {
            return (slot == slotA || slot == slotB) && slot >= 0 && slot <= 3
                && (connectedMask & (1 << slot)) != 0;
        }

        private static bool ValidWinner(int winner, int slotA, int slotB, byte connectedMask)
        {
            if (winner == NoSlot) return true;
            return winner >= 0 && winner <= 3 && (connectedMask & (1 << winner)) != 0;
        }

        private static byte SpectatorMask(int slotA, int slotB, byte connectedMask)
        {
            if (slotA < 0 || slotA > 3 || slotB < 0 || slotB > 3) return 0;
            return (byte)(connectedMask & ~(1 << slotA) & ~(1 << slotB) & 0x0F);
        }

        private static bool Finite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
