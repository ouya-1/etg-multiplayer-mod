namespace EtgMultiplayer
{
    internal static partial class DifficultyBossCatalog
    {
        static partial void RegisterFloor4To6Bosses();
        static partial void RegisterSecretBosses();

        internal static void RegisterExtraBosses()
        {
            RegisterFloor4To6Bosses();
            RegisterSecretBosses();
        }

        internal static void RegisterFloor1To3Bosses()
        {
            const int castle = 2, gungeon = 1, mine = 16;
            RegisterEarlyBoss(castle, "Gatling Gull", "ec6b674e0acd4553b47ee94493d66422",
                "GatlingGullFanSpray", 0.95f, 0, true, false);
            RegisterEarlyBoss(castle, "Bullet King", "ffca09398635467da3b1f4a54bcfda80",
                "BulletKingHomingRing1", 1.25f, 15000, false, false);
            RegisterEarlyBoss(castle, "Smiley", "ea40fcc863d34b0088f490f4e57f8913",
                "BulletBrosTridentAttack1", 1.15f, 14500, false, false);
            RegisterEarlyBoss(castle, "Shades", "c00390483f394a849c36143eb878998f",
                "BulletBrosSweepAttack1", 1.20f, 14500, false, false);

            RegisterEarlyBoss(gungeon, "Beholster", "4b992de5b4274168a8878ef9bf7ea36b",
                "BeholsterWave1", 1.25f, 15500, false, true);
            RegisterEarlyBoss(gungeon, "Gorgun", "c367f00240a64d5d9f3c26484dc35833",
                "MeduziSpinFire1", 1.10f, 15000, false, false);
            RegisterEarlyBoss(gungeon, "Ammoconda", "da797878d215453abba824ff902e21b4",
                "BashelliskCircleBursts1", 1.30f, 14500, false, false);

            RegisterEarlyBoss(mine, "Treadnaught", "fa76c8cfdf1c4a88b55173666b4bc7fb",
                "TankTreaderGuySpray1", 1.50f, 15000, false, false);
            RegisterEarlyBoss(mine, "Cannonbalrog", "5e0af7f7d9de4755a68d2fd3bbc15df4",
                "GiantPowderSkullEyesSprinkler1", 1.35f, 15000, false, false);
            RegisterEarlyBoss(mine, "Mine Flayer", "8b0dd96e2fe74ec7bebc1bc689c0008a",
                "MineFlayerShoot1", 1.75f, 15000, false, false);
        }

        private static void RegisterEarlyBoss(int floor, string name, string guid, string script, float minimum,
            ushort hellHp, bool allowJam, bool excludeDouble)
        {
            DifficultyBossRegistry.RegisterEntry(new BossEnhancementEntry
            {
                EnemyGuid = guid, DisplayName = name, AllowedTilesetIds = new int[] { floor },
                AllowPatternEnhancement = true, AllowForceJam = allowJam,
                HellUnjammedHpBps = hellHp, ExcludeDoubleBeholsterRoom = excludeDouble,
                LeafRules = new BossLeafCooldownRule[] { new BossLeafCooldownRule(script, minimum) }
            });
        }
    }
}
