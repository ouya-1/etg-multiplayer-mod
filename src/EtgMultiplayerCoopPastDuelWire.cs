using System;
using System.Runtime.InteropServices;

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
        public const byte KindDialogueAdvance = 5;
        public const byte KindAttack = 6;

        public const byte FlagOvertimeReset = 1;
        public const byte FlagFinalDialogueHostDeadExempt = 2;
        public const byte FlagCreditsStarted = 4;
        public const byte KnownFlags = FlagOvertimeReset | FlagFinalDialogueHostDeadExempt | FlagCreditsStarted;

        public const byte AttackProjectile = 0;
        public const byte AttackMelee = 1;
        public const byte AttackBeam = 2;

        public const byte PhaseWaiting = 0;
        public const byte PhaseIntro = 1;
        public const byte PhaseFight = 2;
        public const byte PhaseOutro = 3;
        public const byte PhaseComplete = 4;

        public const byte NoSlot = 255;

        public struct Packet
        {
            public byte Kind;
            public byte Flags;
            public uint Sequence;
            public ushort Round;
            public byte AliveMask;
            public byte ParticipantMask;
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
            public byte DialogueStep;
            public byte DialogueSpeaker;
            public byte OvertimeMask;
            public byte AttackKind;
            public uint HitStep;
        }

        public static byte[] BuildState(uint sequence, ushort round, byte aliveMask, byte participantMask,
            byte connectedMask, byte phase, int winner, byte flags, byte dialogueStep, int dialogueSpeaker,
            byte overtimeMask, byte revision)
        {
            if (!ValidMasks(aliveMask, participantMask, connectedMask) || round == 0
                || phase < PhaseIntro || phase > PhaseComplete
                || (flags & ~KnownFlags) != 0 || (overtimeMask & 0xF0) != 0) return null;
            if ((phase == PhaseOutro || phase == PhaseComplete)
                ? !ValidWinner(winner, participantMask, connectedMask)
                : winner != NoSlot) return null;
            if (dialogueSpeaker != NoSlot && (dialogueSpeaker < 0 || dialogueSpeaker > 3)) return null;
            return Build(KindState, flags, sequence, round, aliveMask, participantMask, connectedMask,
                phase, winner, NoSlot, NoSlot, 0u, 0f, 0, 0f, 0f, 0f, 0f,
                dialogueStep, dialogueSpeaker, overtimeMask, AttackProjectile, 0u, revision);
        }

        public static byte[] BuildHit(uint sequence, ushort round, byte aliveMask, byte participantMask,
            byte connectedMask, int attacker, int target, uint shotId, float damage, int damageTypes,
            float directionX, float directionY, float hitX, float hitY, byte attackKind, uint hitStep,
            byte revision)
        {
            if (!ValidMasks(aliveMask, participantMask, connectedMask) || round == 0
                || !ValidAliveSlot(attacker, aliveMask, connectedMask)
                || !ValidAliveSlot(target, aliveMask, connectedMask)
                || attacker == target || shotId == 0u || attackKind > AttackBeam
                || !Finite(damage) || damage <= 0f || damage > 1000000f
                || !Finite(directionX) || !Finite(directionY)
                || !Finite(hitX) || !Finite(hitY)) return null;
            return Build(KindHit, 0, sequence, round, aliveMask, participantMask, connectedMask,
                PhaseFight, NoSlot, attacker, target, shotId, damage, damageTypes,
                directionX, directionY, hitX, hitY, 0, NoSlot, 0, attackKind, hitStep, revision);
        }

        public static byte[] BuildAttack(uint sequence, ushort round, int attacker, int target,
            uint shotId, float damage, int damageTypes, float directionX, float directionY,
            float hitX, float hitY, byte attackKind, uint hitStep, byte revision)
        {
            if (sequence == 0u || round == 0 || attacker < 0 || attacker > 3
                || target < 0 || target > 3 || attacker == target
                || shotId == 0u || attackKind > AttackBeam
                || !Finite(damage) || damage <= 0f || damage > 1000000f
                || !Finite(directionX) || !Finite(directionY)
                || !Finite(hitX) || !Finite(hitY)) return null;
            byte mask = (byte)((1 << attacker) | (1 << target));
            return Build(KindAttack, 0, sequence, round, mask, mask, mask,
                PhaseFight, NoSlot, attacker, target, shotId, damage, damageTypes,
                directionX, directionY, hitX, hitY, 0, NoSlot, 0, attackKind, hitStep, revision);
        }

        public static byte[] BuildWinner(uint sequence, ushort round, byte aliveMask, byte participantMask,
            byte connectedMask, int winner, byte flags, byte dialogueStep, int dialogueSpeaker, byte revision)
        {
            if (!ValidMasks(aliveMask, participantMask, connectedMask) || round == 0
                || !ValidWinner(winner, participantMask, connectedMask)
                || (flags & ~KnownFlags) != 0) return null;
            if (dialogueSpeaker != NoSlot && (dialogueSpeaker < 0 || dialogueSpeaker > 3)) return null;
            return Build(KindWinner, flags, sequence, round, aliveMask, participantMask, connectedMask,
                PhaseOutro, winner, NoSlot, NoSlot, 0u, 0f, 0, 0f, 0f, 0f, 0f,
                dialogueStep, dialogueSpeaker, 0, AttackProjectile, 0u, revision);
        }

        public static byte[] BuildDialogueAdvance(uint sequence, ushort round, byte phase,
            byte dialogueStep, int senderSlot, byte revision)
        {
            if (sequence == 0u || round == 0 || (phase != PhaseIntro && phase != PhaseOutro)
                || senderSlot < 0 || senderSlot > 3) return null;
            byte senderMask = (byte)(1 << senderSlot);
            return Build(KindDialogueAdvance, 0, sequence, round, senderMask, senderMask, senderMask,
                phase, NoSlot, senderSlot, NoSlot, 0u, 0f, 0, 0f, 0f, 0f, 0f,
                dialogueStep, senderSlot, 0, AttackProjectile, 0u, revision);
        }

        public static byte[] BuildClear(uint sequence, byte revision)
        {
            if (sequence == 0u) return null;
            return Build(KindClear, 0, sequence, 0, 0, 0, 0, PhaseWaiting, NoSlot,
                NoSlot, NoSlot, 0u, 0f, 0, 0f, 0f, 0f, 0f, 0, NoSlot, 0, AttackProjectile, 0u, revision);
        }

        public static bool TryRead(byte[] data, byte revision, out Packet packet)
        {
            return TryReadSlice(new PacketSlice(data), revision, out packet);
        }

        private static bool TryReadSlice(PacketSlice data, byte revision, out Packet packet)
        {
            packet = new Packet();
            if (data.Length != Size || data.ReadUInt32(0) != WireProtocol.Magic
                || data[4] != Message || data[7] != revision) return false;
            byte kind = data[5];
            byte flags = data[6];
            if (kind < KindState || kind > KindAttack || (flags & ~KnownFlags) != 0) return false;
            uint sequence = data.ReadUInt32(8);
            if (sequence == 0u) return false;
            ushort round = data.ReadUInt16(12);
            byte aliveMask = data[14];
            byte participantMask = data[15];
            byte connectedMask = data[16];
            byte spectatorMask = data[17];
            byte phase = data[18];
            byte winner = data[19];
            byte dialogueStep = data[50];
            byte dialogueSpeaker = data[51];
            byte overtimeMask = data[52];
            byte attackKind = data[53];
            uint hitStep = data.ReadUInt32(54);
            if ((overtimeMask & 0xF0) != 0 || attackKind > AttackBeam) return false;
            if (dialogueSpeaker != NoSlot && dialogueSpeaker > 3) return false;

            if (kind == KindClear)
            {
                if (round != 0 || aliveMask != 0 || participantMask != 0 || connectedMask != 0
                    || spectatorMask != 0 || phase != PhaseWaiting || winner != NoSlot || flags != 0) return false;
            }
            else if (kind == KindDialogueAdvance)
            {
                if (round == 0 || (phase != PhaseIntro && phase != PhaseOutro)
                    || data[20] > 3 || winner != NoSlot) return false;
            }
            else if (kind == KindAttack)
            {
                if (round == 0 || phase != PhaseFight || winner != NoSlot) return false;
                byte attacker = data[20];
                byte target = data[21];
                uint shotId = data.ReadUInt32(22);
                float damage = data.ReadSingle(26);
                float directionX = data.ReadSingle(34);
                float directionY = data.ReadSingle(38);
                float hitX = data.ReadSingle(42);
                float hitY = data.ReadSingle(46);
                if (attacker > 3 || target > 3 || attacker == target || shotId == 0u
                    || !Finite(damage) || damage <= 0f || damage > 1000000f
                    || !Finite(directionX) || !Finite(directionY)
                    || !Finite(hitX) || !Finite(hitY)) return false;
            }
            else
            {
                if (round == 0 || !ValidMasks(aliveMask, participantMask, connectedMask)
                    || spectatorMask != ComputeSpectatorMask(aliveMask, connectedMask)) return false;
                if (kind == KindState)
                {
                    if (phase < PhaseIntro || phase > PhaseComplete) return false;
                    if (phase == PhaseOutro || phase == PhaseComplete)
                    {
                        if (!ValidWinner(winner, participantMask, connectedMask)) return false;
                    }
                    else if (winner != NoSlot) return false;
                }
                else if (kind == KindWinner)
                {
                    if (phase != PhaseOutro && phase != PhaseComplete) return false;
                    if (!ValidWinner(winner, participantMask, connectedMask)) return false;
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
                    if (!ValidAliveSlot(attacker, aliveMask, connectedMask)
                        || !ValidAliveSlot(target, aliveMask, connectedMask)
                        || attacker == target || shotId == 0u || !Finite(damage) || damage <= 0f
                        || damage > 1000000f || !Finite(directionX) || !Finite(directionY)
                        || !Finite(hitX) || !Finite(hitY)) return false;
                }
            }
            packet.Kind = kind;
            packet.Flags = flags;
            packet.Sequence = sequence;
            packet.Round = round;
            packet.AliveMask = aliveMask;
            packet.ParticipantMask = participantMask;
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
            packet.DialogueStep = dialogueStep;
            packet.DialogueSpeaker = dialogueSpeaker;
            packet.OvertimeMask = overtimeMask;
            packet.AttackKind = attackKind;
            packet.HitStep = hitStep;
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

        // Overlay numeric fields with their native bytes, matching BitConverter.
        [StructLayout(LayoutKind.Explicit)]
        private struct NativeBytes
        {
            [FieldOffset(0)] public uint UInt32;
            [FieldOffset(0)] public ushort UInt16;
            [FieldOffset(0)] public int Int32;
            [FieldOffset(0)] public float Single;
            [FieldOffset(0)] private byte b0;
            [FieldOffset(1)] private byte b1;
            [FieldOffset(2)] private byte b2;
            [FieldOffset(3)] private byte b3;

            public void Write16(byte[] packet, int offset)
            {
                packet[offset] = b0;
                packet[offset + 1] = b1;
            }

            public void Write32(byte[] packet, int offset)
            {
                Write16(packet, offset);
                packet[offset + 2] = b2;
                packet[offset + 3] = b3;
            }
        }

        private static byte[] Build(byte kind, byte flags, uint sequence, ushort round,
            byte aliveMask, byte participantMask, byte connectedMask, byte phase, int winner,
            int attacker, int target, uint shotId, float damage, int damageTypes,
            float directionX, float directionY, float hitX, float hitY,
            byte dialogueStep, int dialogueSpeaker, byte overtimeMask, byte attackKind,
            uint hitStep, byte revision)
        {
            if (sequence == 0u) return null;
            byte[] packet = new byte[Size];
            new NativeBytes { UInt32 = WireProtocol.Magic }.Write32(packet, 0);
            packet[4] = Message;
            packet[5] = kind;
            packet[6] = flags;
            packet[7] = revision;
            new NativeBytes { UInt32 = sequence }.Write32(packet, 8);
            new NativeBytes { UInt16 = round }.Write16(packet, 12);
            packet[14] = aliveMask;
            packet[15] = participantMask;
            packet[16] = connectedMask;
            packet[17] = ComputeSpectatorMask(aliveMask, connectedMask);
            packet[18] = phase;
            packet[19] = (byte)winner;
            packet[20] = (byte)attacker;
            packet[21] = (byte)target;
            new NativeBytes { UInt32 = shotId }.Write32(packet, 22);
            new NativeBytes { Single = damage }.Write32(packet, 26);
            new NativeBytes { Int32 = damageTypes }.Write32(packet, 30);
            new NativeBytes { Single = directionX }.Write32(packet, 34);
            new NativeBytes { Single = directionY }.Write32(packet, 38);
            new NativeBytes { Single = hitX }.Write32(packet, 42);
            new NativeBytes { Single = hitY }.Write32(packet, 46);
            packet[50] = dialogueStep;
            packet[51] = (byte)dialogueSpeaker;
            packet[52] = overtimeMask;
            packet[53] = attackKind;
            new NativeBytes { UInt32 = hitStep }.Write32(packet, 54);
            return packet;
        }

        private static bool ValidMasks(byte aliveMask, byte participantMask, byte connectedMask)
        {
            if (connectedMask == 0 || (connectedMask & 0xF0) != 0) return false;
            if ((aliveMask & 0xF0) != 0 || (participantMask & 0xF0) != 0) return false;
            if (participantMask == 0 || (aliveMask & ~participantMask) != 0) return false;
            return true;
        }

        private static bool ValidAliveSlot(int slot, byte aliveMask, byte connectedMask)
        {
            return slot >= 0 && slot <= 3
                && (aliveMask & (1 << slot)) != 0
                && (connectedMask & (1 << slot)) != 0;
        }

        private static bool ValidWinner(int winner, byte participantMask, byte connectedMask)
        {
            if (winner == NoSlot) return true;
            return winner >= 0 && winner <= 3 && (participantMask & (1 << winner)) != 0;
        }

        public static byte ComputeSpectatorMask(byte aliveMask, byte connectedMask)
        {
            return (byte)(connectedMask & ~aliveMask & 0x0F);
        }

        private static bool Finite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
