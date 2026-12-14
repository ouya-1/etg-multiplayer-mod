namespace EtgMultiplayer
{
    internal static partial class DifficultyBossCatalog
    {
        private static bool floor4To6BossesRegistered;

        internal static void EnsureFloor4To6BossesRegistered()
        {
            RegisterFloor4To6Bosses();
        }

        static partial void RegisterFloor4To6Bosses()
        {
            if (floor4To6BossesRegistered) return;
            // The first registration can itself trigger the registry's static constructor.
            floor4To6BossesRegistered = true;

            const int catacombs = 32, forge = 64, hell = 128;
            RegisterLateBoss(catacombs, "Kill Pillars", "", 14500,
                new BossLeafCooldownRule("BossStatuesLineBehavior", 1.80f));
            RegisterLateBoss(catacombs, "High Priest", "6c43fddfd401456c916089fdd1c99b1c", 15000,
                new BossLeafCooldownRule("HighPriestCrossSprinkler1", 1.50f));
            RegisterLateBoss(catacombs, "Wallmonger", "f3b04a067a65492f8b279130323b41f0", 14000,
                new BossLeafCooldownRule("DemonWallBasicWaves1", 1.80f));

            RegisterLateBoss(forge, "High Dragun", "465da2bb086a4a88a803f79fe3a27677", 14500,
                new BossLeafCooldownRule("DraGunFlameBreath1", 1.25f));
            RegisterLateBoss(forge, "Advanced Dragun", "05b8afe0b6cc4fffa9dc6036fa24c8ec", 15000,
                new BossLeafCooldownRule("DraGunFlameBreath2", 1.60f));

            RegisterLateBoss(hell, "Lich", "cd88c3ce60c442e9aa5b3904d31652bc", 14500,
                new BossLeafCooldownRule("LichNormalShoot1", 1.10f));
            RegisterLateBoss(hell, "Megalich", "68a238ed6a82467ea85474c595c49c6e", 15000,
                new BossLeafCooldownRule("MegalichSpew1", 1.60f));
            RegisterLateBoss(hell, "Infinilich", "7c5d5f09911e49b78ae644d2b50ff3bf", 14500,
                new BossLeafCooldownRule("InfinilichBasicSwingLeft1", 1.25f),
                new BossLeafCooldownRule("InfinilichBasicSwingRight1", 1.25f));
        }

        private static void RegisterLateBoss(int floor, string name, string guid, ushort hellHp,
            params BossLeafCooldownRule[] rules)
        {
            BossEnhancementEntry entry = new BossEnhancementEntry
            {
                EnemyGuid = guid, DisplayName = name, AllowedTilesetIds = new int[] { floor },
                AllowPatternEnhancement = true, AllowForceJam = false,
                HellUnjammedHpBps = hellHp, LeafRules = rules
            };
            if (guid == "") DifficultyBossRegistry.RegisterKillPillarsEntry(entry);
            else DifficultyBossRegistry.RegisterEntry(entry);
        }
    }

    public static class DifficultyBossF4To6Policy
    {
        public static bool CanShortenKillPillarsCooldown(int aliveStatues, bool allGrounded, bool attackQueueEmpty)
        {
            return aliveStatues == 4 && allGrounded && attackQueueEmpty;
        }

        public static bool CanShortenWallmongerCooldown(float corridorProgress01, bool hasCenterFireOrWallHazard)
        {
            return corridorProgress01 < 0.5f && !hasCenterFireOrWallHazard;
        }

        public static bool CanShortenHighDragunCooldown(bool inHeartNearDeathPhase, bool isHeadShootBehavior)
        {
            return !inHeartNearDeathPhase && !isHeadShootBehavior;
        }

        public static bool IsLichZeroBonusRewardFloor(int tilesetId)
        {
            return tilesetId == 128; // HELLGEON
        }
    }
}
