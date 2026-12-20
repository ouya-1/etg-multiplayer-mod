using System.Globalization;

namespace EtgMultiplayer
{
    public enum DifficultyPresetId : byte
    {
        Normal = 0,
        Hard = 1,
        Hell = 2,
        Custom = 3
    }

    public struct RunDifficultyRules
    {
        public const byte CurrentSchemaVersion = 1;
        public const byte WireByteLength = 32;
        public const byte BossReviveVanillaSentinel = 255;

        public const byte FlagScaleByPlayers = 1 << 0;
        public const byte FlagEnhancedBoss = 1 << 1;
        public const byte FlagElites = 1 << 2;
        public const byte FlagForceJamEligibleBoss = 1 << 3;
        public const byte FlagRainbow = 1 << 4;
        public const byte FlagTurbo = 1 << 5;
        public const byte FlagBlessedHint = 1 << 6;
        private const byte CoreFlags = FlagScaleByPlayers | FlagEnhancedBoss | FlagElites | FlagForceJamEligibleBoss;

        public byte SchemaVersion;
        public byte PayloadLength;
        public byte PresetId;
        public byte Flags;
        public byte ChallengeMode;
        public byte ActiveFloorPlayerCount;
        public ushort MobHpBps;
        public ushort BossHpBps;
        public ushort MobMoveBps;
        public ushort MobAttackRateBps;
        public ushort MobShotSpeedBps;
        public ushort BossIntervalBps;
        public ushort BossShotSpeedBps;
        public ushort DuoRescueMs;
        public ushort TeamRescueMs;
        public ushort ShellBudgetBps;
        public byte MobJamPp;
        public byte BossJamPp;
        public byte RescueHalfHearts;
        public byte RescueArmor;
        public byte BossReviveHalfHearts;
        public byte BossReviveArmor;

        public static RunDifficultyRules CreateNormal()
        {
            return new RunDifficultyRules
            {
                SchemaVersion = CurrentSchemaVersion,
                PayloadLength = WireByteLength,
                PresetId = (byte)DifficultyPresetId.Normal,
                Flags = FlagScaleByPlayers,
                MobHpBps = 10000, BossHpBps = 10000,
                MobMoveBps = 10000, MobAttackRateBps = 10000, MobShotSpeedBps = 10000,
                BossIntervalBps = 10000, BossShotSpeedBps = 10000,
                DuoRescueMs = 3000, TeamRescueMs = 3000, ShellBudgetBps = 10000,
                RescueHalfHearts = 2, RescueArmor = 2,
                BossReviveHalfHearts = BossReviveVanillaSentinel,
                BossReviveArmor = BossReviveVanillaSentinel
            };
        }

        public static RunDifficultyRules CreateHard()
        {
            RunDifficultyRules r = CreateNormal();
            r.PresetId = (byte)DifficultyPresetId.Hard;
            r.Flags |= FlagEnhancedBoss | FlagElites;
            r.MobHpBps = 11500;
            r.BossHpBps = 12000;
            r.MobMoveBps = 10500;
            r.MobAttackRateBps = 11000;
            r.BossIntervalBps = 9500;
            r.MobJamPp = 5;
            r.BossJamPp = 25;
            r.TeamRescueMs = 3500;
            r.RescueHalfHearts = r.RescueArmor = 1;
            r.BossReviveHalfHearts = r.BossReviveArmor = 2;
            r.ShellBudgetBps = 11000;
            return r;
        }

        public static RunDifficultyRules CreateHell()
        {
            RunDifficultyRules r = CreateHard();
            r.PresetId = (byte)DifficultyPresetId.Hell;
            r.Flags |= FlagForceJamEligibleBoss;
            r.MobHpBps = 13000;
            r.BossHpBps = 14000;
            r.MobMoveBps = 11000;
            r.MobAttackRateBps = 12000;
            r.BossIntervalBps = 9000;
            r.MobJamPp = 12;
            r.BossJamPp = 100;
            r.DuoRescueMs = 3500;
            r.TeamRescueMs = 4000;
            r.BossReviveHalfHearts = r.BossReviveArmor = 1;
            r.ShellBudgetBps = 12000;
            return r;
        }

        public static RunDifficultyRules CreatePreset(DifficultyPresetId preset)
        {
            if (preset == DifficultyPresetId.Hard) return CreateHard();
            if (preset == DifficultyPresetId.Hell) return CreateHell();
            return CreateNormal();
        }

        internal RunDifficultyRules WithLobbyPreset(DifficultyPresetId preset)
        {
            RunDifficultyRules result = CreatePreset(preset);
            result.ChallengeMode = ChallengeMode;
            result.Flags |= (byte)(Flags & (FlagRainbow | FlagTurbo | FlagBlessedHint));
            return result;
        }

        public bool HasFlag(byte bit)
        {
            return (Flags & bit) != 0;
        }

        public void SetFlag(byte bit, bool enabled)
        {
            Flags = (byte)(enabled ? Flags | bit : Flags & ~bit);
        }

        public bool EqualsCoreDifficulty(RunDifficultyRules other)
        {
            return (Flags & CoreFlags) == (other.Flags & CoreFlags)
                && MobHpBps == other.MobHpBps
                && BossHpBps == other.BossHpBps
                && MobMoveBps == other.MobMoveBps
                && MobAttackRateBps == other.MobAttackRateBps
                && MobShotSpeedBps == other.MobShotSpeedBps
                && BossIntervalBps == other.BossIntervalBps
                && DuoRescueMs == other.DuoRescueMs
                && TeamRescueMs == other.TeamRescueMs
                && MobJamPp == other.MobJamPp
                && BossJamPp == other.BossJamPp
                && RescueHalfHearts == other.RescueHalfHearts
                && RescueArmor == other.RescueArmor
                && BossReviveHalfHearts == other.BossReviveHalfHearts
                && BossReviveArmor == other.BossReviveArmor;
        }

        public DifficultyPresetId ClassifyPreset()
        {
            if (EqualsCoreDifficulty(CreateNormal())) return DifficultyPresetId.Normal;
            if (EqualsCoreDifficulty(CreateHard())) return DifficultyPresetId.Hard;
            if (EqualsCoreDifficulty(CreateHell())) return DifficultyPresetId.Hell;
            return DifficultyPresetId.Custom;
        }

        // Section 4.4 excludes shot speed and special modes from reward eligibility.
        private bool MeetsRewardThreshold(RunDifficultyRules tier)
        {
            return (Flags & tier.Flags) == tier.Flags
                && MobHpBps >= tier.MobHpBps && BossHpBps >= tier.BossHpBps
                && MobMoveBps >= tier.MobMoveBps && MobAttackRateBps >= tier.MobAttackRateBps
                && BossIntervalBps <= tier.BossIntervalBps
                && MobJamPp >= tier.MobJamPp && BossJamPp >= tier.BossJamPp
                && DuoRescueMs >= tier.DuoRescueMs && TeamRescueMs >= tier.TeamRescueMs
                && RescueHalfHearts <= tier.RescueHalfHearts && RescueArmor <= tier.RescueArmor
                && BossReviveHalfHearts <= tier.BossReviveHalfHearts && BossReviveArmor <= tier.BossReviveArmor;
        }

        public byte EvaluateRewardTier()
        {
            if (MeetsRewardThreshold(CreateHell())) return 2;
            if (MeetsRewardThreshold(CreateHard())) return 1;
            return 0;
        }

        public RunDifficultyRules NormalizedForLobby()
        {
            RunDifficultyRules r = this;
            if (InSteps(r.MobShotSpeedBps, 8000, 12000)) r.MobShotSpeedBps = 10000;
            if (InSteps(r.BossIntervalBps, 10500, 12000)) r.BossIntervalBps = 10000;
            r.BossShotSpeedBps = 10000;
            r.PresetId = (byte)r.ClassifyPreset();
            r.ShellBudgetBps = (ushort)(10000 + 1000 * r.EvaluateRewardTier());
            r.ActiveFloorPlayerCount = 0;
            return r;
        }

        private static bool InSteps(int value, int min, int max)
        {
            return value >= min && value <= max && value % 500 == 0;
        }

        private static bool ValidReviveAmount(byte amount)
        {
            return amount >= 1 && amount <= 4;
        }

        public bool TryValidate(bool requireActiveFloorPlayers, out string reason)
        {
            if (SchemaVersion != CurrentSchemaVersion) reason = "SchemaVersion";
            else if (PayloadLength != WireByteLength) reason = "PayloadLength";
            else if (PresetId > (byte)DifficultyPresetId.Custom || PresetId != (byte)ClassifyPreset()) reason = "PresetId";
            else if ((Flags & 0x80) != 0) reason = "Flags";
            else if (ChallengeMode > 2) reason = "ChallengeMode";
            else if (requireActiveFloorPlayers ? ActiveFloorPlayerCount < 1 || ActiveFloorPlayerCount > 4
                : ActiveFloorPlayerCount != 0) reason = "ActiveFloorPlayerCount";
            else if (!InSteps(MobHpBps, 5000, 30000)) reason = "MobHpBps";
            else if (!InSteps(BossHpBps, 5000, 30000)) reason = "BossHpBps";
            else if (!InSteps(MobMoveBps, 7500, 15000)) reason = "MobMoveBps";
            else if (!InSteps(MobAttackRateBps, 7500, 15000)) reason = "MobAttackRateBps";
            else if (!InSteps(MobShotSpeedBps, 8000, 12000)) reason = "MobShotSpeedBps";
            else if (!InSteps(BossIntervalBps, 8000, 12000)) reason = "BossIntervalBps";
            else if (BossShotSpeedBps != 10000) reason = "BossShotSpeedBps";
            else if (!InSteps(DuoRescueMs, 2000, 6000)) reason = "DuoRescueMs";
            else if (!InSteps(TeamRescueMs, 2000, 6000)) reason = "TeamRescueMs";
            else if (MobJamPp > 100 || BossJamPp > 100) reason = "JamPp";
            else if (!ValidReviveAmount(RescueHalfHearts) || !ValidReviveAmount(RescueArmor)) reason = "Rescue";
            else if (!(BossReviveHalfHearts == BossReviveVanillaSentinel && BossReviveArmor == BossReviveVanillaSentinel)
                && !(ValidReviveAmount(BossReviveHalfHearts) && ValidReviveAmount(BossReviveArmor))) reason = "BossRevive";
            else if (ShellBudgetBps != 10000 + 1000 * EvaluateRewardTier()) reason = "ShellBudgetBps";
            else reason = null;
            return reason == null;
        }

        public static float GetPlayerHealthScale(int playerCount, bool scaleByPlayers)
        {
            if (!scaleByPlayers) return 1f;
            return playerCount == 2 ? 1.15f : playerCount == 3 ? 1.35f : playerCount == 4 ? 1.50f : 1f;
        }

        public static float GetBossDpsCapScale(int playerCount, bool scaleByPlayers)
        {
            if (!scaleByPlayers) return 1f;
            return playerCount == 2 ? 1.35f : playerCount == 3 ? 1.70f : playerCount == 4 ? 2f : 1f;
        }

        public float ComputeEffectiveMobHpMultiplier(int playerCount)
        {
            return GetPlayerHealthScale(playerCount, HasFlag(FlagScaleByPlayers)) * MobHpBps / 10000f;
        }

        public float ComputeEffectiveBossHpMultiplier(int playerCount)
        {
            return GetPlayerHealthScale(playerCount, HasFlag(FlagScaleByPlayers)) * BossHpBps / 10000f;
        }

        public string ToConfigString()
        {
            return string.Format(CultureInfo.InvariantCulture,
                "v1|{0}|{1}|{2}|{3}|{4}|{5}|{6}|{7}|{8}|{9}|{10}|{11}|{12}|{13}|{14}|{15}|{16}|{17}|{18}|{19}",
                PresetId, Flags, ChallengeMode, ActiveFloorPlayerCount, MobHpBps, BossHpBps,
                MobMoveBps, MobAttackRateBps, MobShotSpeedBps, BossIntervalBps, BossShotSpeedBps,
                DuoRescueMs, TeamRescueMs, ShellBudgetBps, MobJamPp, BossJamPp,
                RescueHalfHearts, RescueArmor, BossReviveHalfHearts, BossReviveArmor);
        }

        public static bool TryParseConfigString(string raw, out RunDifficultyRules rules)
        {
            rules = CreateNormal();
            if (string.IsNullOrEmpty(raw)) return false;
            string[] parts = raw.Split('|');
            if (parts.Length != 21 || parts[0] != "v1") return false;
            RunDifficultyRules parsed = CreateNormal();
            CultureInfo culture = CultureInfo.InvariantCulture;
            string reason;
            if (!byte.TryParse(parts[1], NumberStyles.None, culture, out parsed.PresetId)
                || !byte.TryParse(parts[2], NumberStyles.None, culture, out parsed.Flags)
                || !byte.TryParse(parts[3], NumberStyles.None, culture, out parsed.ChallengeMode)
                || !byte.TryParse(parts[4], NumberStyles.None, culture, out parsed.ActiveFloorPlayerCount)
                || !ushort.TryParse(parts[5], NumberStyles.None, culture, out parsed.MobHpBps)
                || !ushort.TryParse(parts[6], NumberStyles.None, culture, out parsed.BossHpBps)
                || !ushort.TryParse(parts[7], NumberStyles.None, culture, out parsed.MobMoveBps)
                || !ushort.TryParse(parts[8], NumberStyles.None, culture, out parsed.MobAttackRateBps)
                || !ushort.TryParse(parts[9], NumberStyles.None, culture, out parsed.MobShotSpeedBps)
                || !ushort.TryParse(parts[10], NumberStyles.None, culture, out parsed.BossIntervalBps)
                || !ushort.TryParse(parts[11], NumberStyles.None, culture, out parsed.BossShotSpeedBps)
                || !ushort.TryParse(parts[12], NumberStyles.None, culture, out parsed.DuoRescueMs)
                || !ushort.TryParse(parts[13], NumberStyles.None, culture, out parsed.TeamRescueMs)
                || !ushort.TryParse(parts[14], NumberStyles.None, culture, out parsed.ShellBudgetBps)
                || !byte.TryParse(parts[15], NumberStyles.None, culture, out parsed.MobJamPp)
                || !byte.TryParse(parts[16], NumberStyles.None, culture, out parsed.BossJamPp)
                || !byte.TryParse(parts[17], NumberStyles.None, culture, out parsed.RescueHalfHearts)
                || !byte.TryParse(parts[18], NumberStyles.None, culture, out parsed.RescueArmor)
                || !byte.TryParse(parts[19], NumberStyles.None, culture, out parsed.BossReviveHalfHearts)
                || !byte.TryParse(parts[20], NumberStyles.None, culture, out parsed.BossReviveArmor)
                || !parsed.TryValidate(false, out reason)) return false;
            rules = parsed;
            return true;
        }
    }
}
