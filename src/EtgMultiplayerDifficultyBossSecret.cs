namespace EtgMultiplayer
{
    internal static partial class DifficultyBossCatalog
    {
        private static bool secretBossesRegistered;

        internal static void EnsureSecretBossesRegistered()
        {
            RegisterSecretBosses();
        }

        static partial void RegisterSecretBosses()
        {
            if (secretBossesRegistered) return;
            // RegisterEntry can trigger the registry's static constructor on first use.
            secretBossesRegistered = true;

            const int gungeon = 1, sewer = 4, cathedral = 8, mine = 16, catacombs = 32, office = 2048;
            RegisterSecretBoss("Blobulord", "1b5810fafbec445d89921a4efb4e42b7",
                "BlobulordFirehose1", 1.25f, 15000, sewer);
            RegisterSecretBoss("Old King", "5729c8b5ffa7415bb3d01205663a33ef",
                "BulletKingQuadShotHard1", 2.20f, 14500, cathedral);
            RegisterSecretBoss("Resourceful Rat P1", "6868795625bd46f3ae3e4377adce288b",
                "ResourcefulRatQuickDaggers1", 1.30f, 14500, DifficultyBossSecretPolicy.Ratgeon);
            RegisterSecretBoss("Metal Gear Rat P2", "4d164ba3f62648809a4a82c90fc22cae",
                "MetalGearRatIconStomp1", 1.60f, 14500, DifficultyBossSecretPolicy.Ratgeon);
            RegisterSecretBoss("Door Lord", "9189f46c47564ed588b9108965f975c9",
                "BossDoorMimicWaves1", 1.10f, 15000, gungeon, mine, catacombs);
            RegisterSecretBoss("R&G Agunim (Helicopter)", "41ee1c8538e8474a82a74c4aff99c712",
                "HelicopterRandomSimple1", 1.35f, 15000, office);
        }

        private static void RegisterSecretBoss(string name, string guid, string script, float minimum,
            ushort hellHp, params int[] floors)
        {
            DifficultyBossRegistry.RegisterEntry(new BossEnhancementEntry
            {
                EnemyGuid = guid, DisplayName = name, AllowedTilesetIds = floors,
                AllowPatternEnhancement = true, AllowForceJam = false,
                HellUnjammedHpBps = hellHp,
                LeafRules = new BossLeafCooldownRule[] { new BossLeafCooldownRule(script, minimum) }
            });
        }
    }

    public static class DifficultyBossSecretPolicy
    {
        internal const int Ratgeon = 32768;

        public static bool IsExplicitlyExcludedNonBossOrPastGuid(string enemyGuid)
        {
            return enemyGuid == "d1c9781fdac54d9e8498ed89210a0238" // Blobulord crawler
                || enemyGuid == "02a14dec58ab45fb8aacde7aacd25b01" // Old King's attendant
                || enemyGuid == "2ccaa1b7ae10457396a1796decda9cf6" // Past Agunim
                || enemyGuid == "39dca963ae2b4688b016089d926308ab"; // Cannon
        }

        public static bool IsRatPunchoutHardExempt(bool punchoutControllerActive, bool parallelPunchoutActive,
            bool minigameAuthorityPunchout)
        {
            return punchoutControllerActive || parallelPunchoutActive || minigameAuthorityPunchout;
        }

        public static bool IsRatZeroBaseMetaCurrencyFloor(int tilesetId)
        {
            return tilesetId == Ratgeon;
        }
    }
}
