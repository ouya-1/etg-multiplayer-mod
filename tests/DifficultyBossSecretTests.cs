using System;

namespace EtgMultiplayer
{
    // #2391 / #2367 M6c: test the production registry and secret catalog without Unity.
    internal static class DifficultyBossSecretTests
    {
        private static int checks, failures;

        private static void Check(bool ok, string name)
        {
            checks++;
            if (ok) return;
            failures++;
            Console.Error.WriteLine("FAIL " + name);
        }

        // GlobalDungeonData.ValidTilesets, not floor numbers.
        private const int Gungeon = 1, Castle = 2, Sewer = 4, Cathedral = 8, Mines = 16,
            Catacombs = 32, Forge = 64, Hell = 128, Office = 2048, Rat = 32768;
        private static readonly int[] CombatFloors = {
            Castle, Gungeon, Mines, Catacombs, Forge, Hell, Sewer, Cathedral, Rat, Office
        };

        private static void Boss(string name, string guid, ushort hellHp, string script, float safeMin,
            params int[] floors)
        {
            BossEnhancementEntry entry, found;
            Check(DifficultyBossRegistry.TryGetEntry(guid, out entry) && entry != null && entry.EnemyGuid == guid,
                name + " GUID");
            Check(!DifficultyBossSecretPolicy.IsExplicitlyExcludedNonBossOrPastGuid(guid), name + " not excluded");
            if (entry == null) return;
            Check(entry.AllowPatternEnhancement, name + " patterns");
            Check(!entry.AllowForceJam && !DifficultyBossRegistry.IsBossExtraJamAllowed(entry), name + " no extra jam");
            Check(entry.AllowedTilesetIds.Length == floors.Length, name + " exact floor count");
            foreach (int floor in CombatFloors)
            {
                bool allowed = Array.IndexOf(floors, floor) >= 0;
                Check(entry.IsAllowedTileset(floor) == allowed, name + " allowed " + floor);
                bool match = DifficultyBossRegistry.TryGetEntryForEncounter(guid, floor, "BossRoom", false, out found);
                Check(match == allowed && (!match || found == entry), name + " encounter " + floor);
            }
            Check(!DifficultyBossRegistry.TryGetEntryForEncounter(guid, floors[0] | Castle, "BossRoom", false, out found),
                name + " combined tileset");
            Check(entry.HellUnjammedHpBps == hellHp &&
                DifficultyBossRegistry.GetEffectiveBossHpBps(RunDifficultyRules.CreateHell(), entry) == hellHp,
                name + " hell replacement HP");
            Check(DifficultyBossRegistry.GetEffectiveBossHpBps(RunDifficultyRules.CreateHard(), entry) == 12000,
                name + " hard HP");
            BossLeafCooldownRule leaf;
            Check(entry.LeafRules.Length == 1 && entry.TryGetLeafRule(script, out leaf)
                && leaf.ScriptTypeName == script && leaf.SafeMinCooldown == safeMin, name + " " + script + " minimum");
        }

        private static void Excluded(string name, string guid)
        {
            BossEnhancementEntry entry;
            Check(!DifficultyBossRegistry.TryGetEntry(guid, out entry), name + " not registered");
            Check(DifficultyBossSecretPolicy.IsExplicitlyExcludedNonBossOrPastGuid(guid), name + " excluded");
        }

        private static void Catalog()
        {
            Boss("Blobulord", "1b5810fafbec445d89921a4efb4e42b7", 15000, "BlobulordFirehose1", 1.25f, Sewer);
            Boss("Old King", "5729c8b5ffa7415bb3d01205663a33ef", 14500, "BulletKingQuadShotHard1", 2.20f, Cathedral);
            Boss("Rat P1", "6868795625bd46f3ae3e4377adce288b", 14500, "ResourcefulRatQuickDaggers1", 1.30f, Rat);
            Boss("Rat P2", "4d164ba3f62648809a4a82c90fc22cae", 14500, "MetalGearRatIconStomp1", 1.60f, Rat);
            Boss("Door Lord", "9189f46c47564ed588b9108965f975c9", 15000, "BossDoorMimicWaves1", 1.10f,
                Gungeon, Mines, Catacombs);
            Boss("R&G Helicopter", "41ee1c8538e8474a82a74c4aff99c712", 15000, "HelicopterRandomSimple1", 1.35f, Office);

            Excluded("Past Agunim", "2ccaa1b7ae10457396a1796decda9cf6");
            Excluded("Cannon", "39dca963ae2b4688b016089d926308ab");
            Excluded("Blobulord crawler", "d1c9781fdac54d9e8498ed89210a0238");
            Excluded("Old King attendant", "02a14dec58ab45fb8aacde7aacd25b01");

            BossEnhancementEntry entry;
            Check(!DifficultyBossRegistry.TryGetEntryForEncounter("4b992de5b4274168a8878ef9bf7ea36b", Gungeon,
                "DoubleBeholsterRoom01", false, out entry), "glitch double Beholster");
        }

        private static void Contexts()
        {
            const int none = 0, resourcefulRat = 3, characterPast = 5;
            Check(DifficultyBossRegistry.IsCombatContextEligible(Office, none, false, false, false,
                false, false, false, false, false), "R&G office");
            Check(!DifficultyBossRegistry.IsCombatContextEligible(Office, characterPast, false, false, false,
                false, false, false, false, false), "no helicopter in character past");

            // Native, parallel and minigame-authority Punch-Out independently exempt P3.
            for (int flags = 0; flags < 8; flags++)
            {
                bool exempt = DifficultyBossSecretPolicy.IsRatPunchoutHardExempt(
                    (flags & 1) != 0, (flags & 2) != 0, (flags & 4) != 0);
                Check(exempt == (flags != 0), "rat Punch-Out flags=" + flags);
            }
            Check(DifficultyBossRegistry.IsCombatContextEligible(Rat, resourcefulRat, false, false, false,
                false, false, false, false, isPunchoutActive: false), "rat P1/P2");
            Check(!DifficultyBossRegistry.IsCombatContextEligible(Rat, resourcefulRat, false, false, false,
                false, false, false, false, isPunchoutActive: true), "rat P3");
            foreach (int floor in CombatFloors)
                Check(!DifficultyBossRegistry.IsCombatContextEligible(floor, none, false, false, false,
                    false, false, false, false, isPunchoutActive: true), "Punch-Out floor " + floor);
            Check(DifficultyBossSecretPolicy.IsRatZeroBaseMetaCurrencyFloor(Rat), "rat zero base currency");
            Check(!DifficultyBossSecretPolicy.IsRatZeroBaseMetaCurrencyFloor(Office), "office not rat currency");
        }

        public static int Main()
        {
            DifficultyBossCatalog.EnsureSecretBossesRegistered();
            Catalog();
            Contexts();
            Console.WriteLine("DIFFICULTY_BOSS_SECRET checks={0} passed={1} failed={2}", checks, checks - failures, failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
