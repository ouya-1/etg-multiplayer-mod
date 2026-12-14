namespace EtgMultiplayer
{
    public static class DifficultyRulesWire
    {
        public const int ByteLength = RunDifficultyRules.WireByteLength;

        private static void Write16(byte[] buffer, int offset, ushort value)
        {
            buffer[offset] = (byte)(value & 255);
            buffer[offset + 1] = (byte)(value >> 8);
        }

        private static ushort Read16(byte[] buffer, int offset)
        {
            return (ushort)(buffer[offset] | (buffer[offset + 1] << 8));
        }

        public static void Write(byte[] buffer, int offset, RunDifficultyRules rules)
        {
            buffer[offset] = rules.SchemaVersion;
            buffer[offset + 1] = rules.PayloadLength;
            buffer[offset + 2] = rules.PresetId;
            buffer[offset + 3] = rules.Flags;
            buffer[offset + 4] = rules.ChallengeMode;
            buffer[offset + 5] = rules.ActiveFloorPlayerCount;
            Write16(buffer, offset + 6, rules.MobHpBps);
            Write16(buffer, offset + 8, rules.BossHpBps);
            Write16(buffer, offset + 10, rules.MobMoveBps);
            Write16(buffer, offset + 12, rules.MobAttackRateBps);
            Write16(buffer, offset + 14, rules.MobShotSpeedBps);
            Write16(buffer, offset + 16, rules.BossIntervalBps);
            Write16(buffer, offset + 18, rules.BossShotSpeedBps);
            Write16(buffer, offset + 20, rules.DuoRescueMs);
            Write16(buffer, offset + 22, rules.TeamRescueMs);
            Write16(buffer, offset + 24, rules.ShellBudgetBps);
            buffer[offset + 26] = rules.MobJamPp;
            buffer[offset + 27] = rules.BossJamPp;
            buffer[offset + 28] = rules.RescueHalfHearts;
            buffer[offset + 29] = rules.RescueArmor;
            buffer[offset + 30] = rules.BossReviveHalfHearts;
            buffer[offset + 31] = rules.BossReviveArmor;
        }

        public static bool TryRead(byte[] buffer, int offset, int length, bool requireActiveFloorPlayers,
            out RunDifficultyRules rules, out string reason)
        {
            rules = default(RunDifficultyRules);
            if (buffer == null || offset < 0 || length != ByteLength || offset > buffer.Length - ByteLength)
            {
                reason = "length";
                return false;
            }
            RunDifficultyRules decoded = new RunDifficultyRules();
            decoded.SchemaVersion = buffer[offset];
            decoded.PayloadLength = buffer[offset + 1];
            decoded.PresetId = buffer[offset + 2];
            decoded.Flags = buffer[offset + 3];
            decoded.ChallengeMode = buffer[offset + 4];
            decoded.ActiveFloorPlayerCount = buffer[offset + 5];
            decoded.MobHpBps = Read16(buffer, offset + 6);
            decoded.BossHpBps = Read16(buffer, offset + 8);
            decoded.MobMoveBps = Read16(buffer, offset + 10);
            decoded.MobAttackRateBps = Read16(buffer, offset + 12);
            decoded.MobShotSpeedBps = Read16(buffer, offset + 14);
            decoded.BossIntervalBps = Read16(buffer, offset + 16);
            decoded.BossShotSpeedBps = Read16(buffer, offset + 18);
            decoded.DuoRescueMs = Read16(buffer, offset + 20);
            decoded.TeamRescueMs = Read16(buffer, offset + 22);
            decoded.ShellBudgetBps = Read16(buffer, offset + 24);
            decoded.MobJamPp = buffer[offset + 26];
            decoded.BossJamPp = buffer[offset + 27];
            decoded.RescueHalfHearts = buffer[offset + 28];
            decoded.RescueArmor = buffer[offset + 29];
            decoded.BossReviveHalfHearts = buffer[offset + 30];
            decoded.BossReviveArmor = buffer[offset + 31];
            if (!decoded.TryValidate(requireActiveFloorPlayers, out reason)) return false;
            rules = decoded;
            return true;
        }
    }
}
