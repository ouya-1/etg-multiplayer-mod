using System;

namespace EtgMultiplayer
{
    // #2384 / #2367 M6a: run the production registry and catalog without Unity.
    internal static class DifficultyBossF1To3Tests
    {
        private static int checks, failures;

        private static void Check(bool ok, string name)
        {
            checks++;
            if (ok) return;
            failures++;
            Console.Error.WriteLine("FAIL " + name);
        }

        // GlobalDungeonData.ValidTilesets, not floor numbers or elite tier IDs.
        private const int Gungeon = 1, Castle = 2, Sewer = 4, Cathedral = 8, Mines = 16,
            Catacombs = 32, Forge = 64, Hell = 128, Office = 2048, Rat = 32768;
        private static readonly int[] CombatFloors = {
            Castle, Gungeon, Mines, Catacombs, Forge, Hell, Sewer, Cathedral, Rat, Office
        };

        private static bool Eligible(int floor, int state, int blockers)
        {
            return DifficultyBossRegistry.IsCombatContextEligible(floor, state,
                isGlitchDungeon: (blockers & 1) != 0,
                isEndTimes: (blockers & 2) != 0,
                isTutorial: (blockers & 4) != 0,
                isGunslingerPast: (blockers & 8) != 0,
                isCoopPast: (blockers & 16) != 0,
                coopPastDuelActive: (blockers & 32) != 0,
                isBossRush: (blockers & 64) != 0,
                isPunchoutActive: (blockers & 128) != 0);
        }

        private static void Contexts()
        {
            // GameManager.LevelOverrideState
            const int none = 0, foyer = 1, tutorial = 2, resourcefulRat = 3,
                endTimes = 4, characterPast = 5, debugTest = 6;
            foreach (int floor in CombatFloors)
            {
                Check(DifficultyBossRegistry.IsAllowedCombatTileset(floor), "combat floor " + floor);
                Check(Eligible(floor, none, 0), "no override " + floor);
                Check(Eligible(floor, resourcefulRat, 0) == (floor == Rat), "rat override " + floor);
                foreach (int state in new[] { foyer, tutorial, endTimes, characterPast, debugTest, 7 })
                    Check(!Eligible(floor, state, 0), "floor=" + floor + " override=" + state);
            }
            foreach (int id in new[] { 0, Castle | Gungeon, Rat | Cathedral, 256, 512, 1024, 4096, 8192, 16384, 65536 })
            {
                Check(!DifficultyBossRegistry.IsAllowedCombatTileset(id), "invalid floor " + id);
                Check(!Eligible(id, none, 0), "invalid context " + id);
            }
            for (int flag = 1; flag <= 128; flag <<= 1)
            {
                Check(!Eligible(Castle, none, flag), "normal context blocker=" + flag);
                Check(!Eligible(Rat, resourcefulRat, flag), "rat context blocker=" + flag);
            }
        }

        private static void Boss(string name, string guid, int floor, bool jam, ushort hellHp,
            string script, float safeMin, bool excludeDouble = false)
        {
            BossEnhancementEntry entry, found;
            bool registered = DifficultyBossRegistry.TryGetEntry(guid, out entry);
            Check(registered && entry != null && entry.EnemyGuid == guid, name + " GUID");
            if (entry == null) return;
            Check(entry.AllowPatternEnhancement, name + " patterns");
            Check(entry.AllowForceJam == jam && DifficultyBossRegistry.IsBossExtraJamAllowed(entry) == jam,
                name + " extra jam");
            Check(entry.AllowedTilesetIds.Length == 1 && entry.AllowedTilesetIds[0] == floor, name + " floor");
            foreach (int id in CombatFloors)
            {
                Check(entry.IsAllowedTileset(id) == (id == floor), name + " allowed " + id);
                bool match = DifficultyBossRegistry.TryGetEntryForEncounter(guid, id, "BossRoom", false, out found);
                Check(match == (id == floor) && (!match || found == entry), name + " encounter " + id);
            }
            Check(!DifficultyBossRegistry.TryGetEntryForEncounter(guid, floor | Sewer, "BossRoom", false, out found),
                name + " combined floor");
            Check(entry.ExcludeDoubleBeholsterRoom == excludeDouble, name + " double-room flag");
            if (excludeDouble)
                Check(!DifficultyBossRegistry.TryGetEntryForEncounter(guid, floor, "DoubleBeholsterRoom01", false, out found),
                    name + " glitch room");

            if (!jam) Check(entry.HellUnjammedHpBps == hellHp, name + " replacement HP");
            Check(DifficultyBossRegistry.GetEffectiveBossHpBps(RunDifficultyRules.CreateNormal(), entry) == 10000,
                name + " normal HP");
            Check(DifficultyBossRegistry.GetEffectiveBossHpBps(RunDifficultyRules.CreateHard(), entry) == 12000,
                name + " hard HP");
            Check(DifficultyBossRegistry.GetEffectiveBossHpBps(RunDifficultyRules.CreateHell(), entry) == hellHp,
                name + " hell HP");
            RunDifficultyRules custom = RunDifficultyRules.CreateHell();
            custom.BossHpBps = 16000; // PresetId still says Hell; the actual fields classify as Custom.
            Check(DifficultyBossRegistry.GetEffectiveBossHpBps(custom, entry) == 16000, name + " custom HP");

            BossLeafCooldownRule leaf;
            Check(entry.LeafRules.Length == 1 && entry.LeafRules[0].ScriptTypeName == script
                && entry.LeafRules[0].SafeMinCooldown == safeMin, name + " " + script + " minimum");
            Check(entry.TryGetLeafRule(script, out leaf) && leaf.ScriptTypeName == script
                && leaf.SafeMinCooldown == safeMin, name + " lookup " + script);
            Check(!entry.TryGetLeafRule(script + "Other", out leaf), name + " unknown leaf");
        }

        private static void Catalog()
        {
            Boss("Gatling Gull", "ec6b674e0acd4553b47ee94493d66422", Castle, true, 14000, "GatlingGullFanSpray", 0.95f);
            Boss("Bullet King", "ffca09398635467da3b1f4a54bcfda80", Castle, false, 15000, "BulletKingHomingRing1", 1.25f);
            Boss("Smiley", "ea40fcc863d34b0088f490f4e57f8913", Castle, false, 14500, "BulletBrosTridentAttack1", 1.15f);
            Boss("Shades", "c00390483f394a849c36143eb878998f", Castle, false, 14500, "BulletBrosSweepAttack1", 1.20f);
            Boss("Beholster", "4b992de5b4274168a8878ef9bf7ea36b", Gungeon, false, 15500, "BeholsterWave1", 1.25f, true);
            Boss("Gorgun", "c367f00240a64d5d9f3c26484dc35833", Gungeon, false, 15000, "MeduziSpinFire1", 1.10f);
            Boss("Ammoconda", "da797878d215453abba824ff902e21b4", Gungeon, false, 14500, "BashelliskCircleBursts1", 1.30f);
            Boss("Treadnaught", "fa76c8cfdf1c4a88b55173666b4bc7fb", Mines, false, 15000, "TankTreaderGuySpray1", 1.50f);
            Boss("Cannonbalrog", "5e0af7f7d9de4755a68d2fd3bbc15df4", Mines, false, 15000, "GiantPowderSkullEyesSprinkler1", 1.35f);
            Boss("Mine Flayer", "8b0dd96e2fe74ec7bebc1bc689c0008a", Mines, false, 15000, "MineFlayerShoot1", 1.75f);

            BossEnhancementEntry unknown;
            Check(!DifficultyBossRegistry.TryGetEntry("00000000000000000000000000000000", out unknown), "unknown GUID");
            Check(!DifficultyBossRegistry.IsBossExtraJamAllowed(null), "unlisted bosses cannot get extra jam");
            Check(DifficultyBossRegistry.GetEffectiveBossHpBps(RunDifficultyRules.CreateHell(), null) == 14000,
                "unlisted hell HP");
        }

        // Exercise the shared no-GUID branch without loading a later-floor catalog.
        private static void KillPillars()
        {
            BossEnhancementEntry pillars = new BossEnhancementEntry {
                EnemyGuid = "", AllowedTilesetIds = new[] { Catacombs }
            };
            DifficultyBossRegistry.RegisterKillPillarsEntry(pillars);
            BossEnhancementEntry entry;
            Check(!DifficultyBossRegistry.TryGetEntry("", out entry), "no empty GUID registration");
            Check(DifficultyBossRegistry.TryGetEntryForEncounter("", Catacombs, "", true, out entry)
                && entry == pillars, "pillars by controller");
            Check(!DifficultyBossRegistry.TryGetEntryForEncounter("", Catacombs, "", false, out entry),
                "empty GUID without controller");
            Check(!DifficultyBossRegistry.TryGetEntryForEncounter("", Mines, "", true, out entry),
                "pillars on wrong floor");
            Check(DifficultyBossRegistry.GetEffectiveBossHpBps(RunDifficultyRules.CreateHell(), pillars) == 14000,
                "zero replacement uses preset HP");
        }

        private static void Cooldown(float original, float min, float roll, ushort bps, float expected)
        {
            float actual = DifficultyBossRegistry.ComputeSafeAttackCooldown(original, min, roll, bps);
            Check(Math.Abs(actual - expected) < 0.00001f, "cooldown " + original + " min=" + min
                + " roll=" + roll + " bps=" + bps + " expected=" + expected + " actual=" + actual);
        }

        private static void Cooldowns()
        {
            ushort hard = RunDifficultyRules.CreateHard().BossIntervalBps;
            ushort hell = RunDifficultyRules.CreateHell().BossIntervalBps;
            Cooldown(2f, 1f, 0.5f, hard, 1.90f);
            Cooldown(2f, 1f, 0.5f, hell, 1.80f);
            Cooldown(2f, 1f, 0.5f, 10000, 2f);
            Cooldown(2f, 1f, 0.5f, 10500, 2f);
            Cooldown(0f, 1f, 0.5f, hell, 0f);
            Cooldown(-1f, 1f, 0.5f, hell, -1f);
            Cooldown(0.9f, 1f, 0.5f, hell, 0.9f);
            Cooldown(1f, 1f, 0.5f, hell, 1f);
            Cooldown(1.05f, 1f, 0.5f, hell, 1f);
            Cooldown(1.05f, 0.95f, 1f, hell, 1.05f);
            Cooldown(1.10f, 0.95f, 1f, hell, 1.10f);
            Cooldown(1.20f, 0.95f, 1f, hell, 1.10f);
        }

        public static int Main()
        {
            Contexts();
            Catalog();
            KillPillars();
            Cooldowns();
            Console.WriteLine("DIFFICULTY_BOSS_F1_F3 checks={0} passed={1} failed={2}", checks, checks - failures, failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
