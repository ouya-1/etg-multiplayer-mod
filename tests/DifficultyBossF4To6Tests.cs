using System;

namespace EtgMultiplayer
{
    // #2390 / #2367 M6b: production encounter registry and cooldown policies without Unity.
    internal static class DifficultyBossF4To6Tests
    {
        private static int checks, failures;

        // GlobalDungeonData.ValidTilesets, not floor numbers.
        private const int Catacombs = 32, Forge = 64, Hell = 128;
        private static readonly int[] CombatFloors = {
            2, 1, 16, Catacombs, Forge, Hell, 4, 8, 32768, 2048
        };

        private static void Check(bool ok, string name)
        {
            checks++;
            if (ok) return;
            failures++;
            Console.Error.WriteLine("FAIL " + name);
        }

        private static void Leaf(BossEnhancementEntry entry, string script, float minimum)
        {
            BossLeafCooldownRule leaf;
            Check(entry.TryGetLeafRule(script, out leaf) && leaf.ScriptTypeName == script
                && leaf.SafeMinCooldown == minimum, entry.DisplayName + " " + script + " minimum");
            Check(!entry.TryGetLeafRule(script + "Other", out leaf), entry.DisplayName + " unknown leaf");
        }

        private static void Boss(string name, string guid, int floor,
            string script, float minimum, string secondScript = null)
        {
            bool pillars = guid == "";
            BossEnhancementEntry entry, found;
            bool matched = DifficultyBossRegistry.TryGetEntryForEncounter(guid, floor, "BossRoom", pillars, out entry);
            Check(matched && entry != null && entry.EnemyGuid == guid, name + " encounter");
            if (entry == null) return;
            if (pillars)
            {
                Check(!DifficultyBossRegistry.TryGetEntry("", out found), "no empty GUID key");
                Check(!DifficultyBossRegistry.TryGetEntryForEncounter("", Catacombs, "BossRoom", false, out found),
                    "empty GUID without BossStatuesController");
                Check(DifficultyBossRegistry.TryGetEntryForEncounter(null, Catacombs, "BossRoom", true, out found)
                    && found == entry, "null GUID pillar");
                Check(!DifficultyBossRegistry.TryGetEntryForEncounter("unknown", Catacombs, "BossRoom", true, out found),
                    "unrelated actor cannot use pillar match");
            }
            else
                Check(DifficultyBossRegistry.TryGetEntry(guid, out found) && found == entry, name + " GUID");

            Check(entry.AllowedTilesetIds.Length == 1 && entry.AllowedTilesetIds[0] == floor, name + " tileset");
            foreach (int id in CombatFloors)
            {
                if (id == floor) continue;
                Check(!DifficultyBossRegistry.TryGetEntryForEncounter(guid, id, "BossRoom", pillars, out found),
                    name + " wrong floor " + id);
            }
            Check(entry.AllowPatternEnhancement, name + " patterns");
            Check(entry.AllowForceJam && DifficultyBossRegistry.IsBossExtraJamAllowed(entry), name + " extra jam");
            Check(entry.HellUnjammedHpBps == 0, name + " no replacement HP");
            Check(DifficultyBossRegistry.GetEffectiveBossHpBps(RunDifficultyRules.CreateHard(), entry) == 12000,
                name + " hard HP");
            Check(DifficultyBossRegistry.GetEffectiveBossHpBps(RunDifficultyRules.CreateHell(), entry) == 14000,
                name + " hell HP");

            Check(entry.LeafRules.Length == (secondScript == null ? 1 : 2), name + " leaf count");
            Leaf(entry, script, minimum);
            if (secondScript != null) Leaf(entry, secondScript, minimum);
        }

        private static void Floor4()
        {
            Boss("Kill Pillars", "", Catacombs, "BossStatuesLineBehavior", 1.80f);
            Check(DifficultyBossF4To6Policy.CanShortenKillPillarsCooldown(4, true, true), "four grounded pillars");
            for (int alive = 3; alive >= 1; alive--)
                Check(!DifficultyBossF4To6Policy.CanShortenKillPillarsCooldown(alive, true, true), "pillars alive=" + alive);
            Check(!DifficultyBossF4To6Policy.CanShortenKillPillarsCooldown(0, true, true), "no surviving pillars");
            Check(!DifficultyBossF4To6Policy.CanShortenKillPillarsCooldown(5, true, true), "not exactly four pillars");
            Check(!DifficultyBossF4To6Policy.CanShortenKillPillarsCooldown(4, false, true), "pillar airborne");
            Check(!DifficultyBossF4To6Policy.CanShortenKillPillarsCooldown(4, true, false), "pillar attack queued");

            Boss("High Priest", "6c43fddfd401456c916089fdd1c99b1c", Catacombs, "HighPriestCrossSprinkler1", 1.50f);
            Boss("Wallmonger", "f3b04a067a65492f8b279130323b41f0", Catacombs, "DemonWallBasicWaves1", 1.80f);
            Check(DifficultyBossF4To6Policy.CanShortenWallmongerCooldown(0f, false), "wall start");
            Check(DifficultyBossF4To6Policy.CanShortenWallmongerCooldown(0.49f, false), "wall first half");
            Check(DifficultyBossF4To6Policy.CanShortenWallmongerCooldown(0.49999f, false), "wall just before midpoint");
            Check(!DifficultyBossF4To6Policy.CanShortenWallmongerCooldown(0.50f, false), "wall midpoint");
            Check(!DifficultyBossF4To6Policy.CanShortenWallmongerCooldown(0.75f, false), "wall second half");
            Check(!DifficultyBossF4To6Policy.CanShortenWallmongerCooldown(1f, false), "wall end");
            Check(!DifficultyBossF4To6Policy.CanShortenWallmongerCooldown(float.NaN, false), "wall unknown progress");
            Check(!DifficultyBossF4To6Policy.CanShortenWallmongerCooldown(0.25f, true), "wall lingering hazard");
            Check(!DifficultyBossF4To6Policy.CanShortenWallmongerCooldown(0.50f, true), "wall midpoint with hazard");
        }

        private static void Floor5()
        {
            Boss("High Dragun", "465da2bb086a4a88a803f79fe3a27677", Forge, "DraGunFlameBreath1", 1.25f);
            Check(DifficultyBossF4To6Policy.CanShortenHighDragunCooldown(false, false), "ordinary Dragun attack");
            Check(!DifficultyBossF4To6Policy.CanShortenHighDragunCooldown(true, false), "Dragun heart phase");
            Check(!DifficultyBossF4To6Policy.CanShortenHighDragunCooldown(false, true), "DraGunHeadShootBehavior");
            Check(!DifficultyBossF4To6Policy.CanShortenHighDragunCooldown(true, true), "Dragun head in heart phase");
            Boss("Advanced Dragun", "05b8afe0b6cc4fffa9dc6036fa24c8ec", Forge, "DraGunFlameBreath2", 1.60f);
        }

        private static void Floor6()
        {
            Boss("Lich I", "cd88c3ce60c442e9aa5b3904d31652bc", Hell, "LichNormalShoot1", 1.10f);
            Boss("Megalich II", "68a238ed6a82467ea85474c595c49c6e", Hell, "MegalichSpew1", 1.60f);
            Boss("Infinilich III", "7c5d5f09911e49b78ae644d2b50ff3bf", Hell,
                "InfinilichBasicSwingLeft1", 1.25f, "InfinilichBasicSwingRight1");

            Check(DifficultyBossF4To6Policy.IsLichZeroBonusRewardFloor(Hell), "Lich no bonus");
            Check(!DifficultyBossF4To6Policy.IsLichZeroBonusRewardFloor(Forge), "Forge not Lich");
            Check(!DifficultyBossF4To6Policy.IsLichZeroBonusRewardFloor(0), "unknown floor not Lich");
            Check(!DifficultyBossF4To6Policy.IsLichZeroBonusRewardFloor(Hell | Forge), "mixed tilesets not Lich");
            // GameManager.IsGunslingerPast excludes the whole branch even without a level override.
            Check(DifficultyBossRegistry.IsCombatContextEligible(Hell, 0, false, false, false,
                false, false, false, false, false), "ordinary Lich combat eligible");
            Check(!DifficultyBossRegistry.IsCombatContextEligible(Hell, 0, false, false, false,
                isGunslingerPast: true, isCoopPast: false, coopPastDuelActive: false,
                isBossRush: false, isPunchoutActive: false), "Gunslinger past excluded");
        }

        public static int Main()
        {
            DifficultyBossCatalog.EnsureFloor4To6BossesRegistered();
            Floor4();
            Floor5();
            Floor6();
            Console.WriteLine("DIFFICULTY_BOSS_F4_F6 checks={0} passed={1} failed={2}", checks, checks - failures, failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
