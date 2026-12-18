using System;

namespace EtgMultiplayer
{
    // #2383 / #2367 M5: exercise the production elite policy without Unity.
    internal static class DifficultyEliteTests
    {
        private static int checks, failures;

        private static void Check(bool ok, string name)
        {
            checks++;
            if (ok) return;
            failures++;
            Console.Error.WriteLine("FAIL " + name);
        }

        private static void Chances(string name, RunDifficultyRules rules, float early, float middle, float late)
        {
            float[] expected = { early, early, middle, late, late };
            for (int tier = 0; tier < expected.Length; tier++)
            {
                float actual = DifficultyElitePolicy.GetRoomEliteChance(tier, rules);
                Check(actual == expected[tier], name + " tier=" + tier + " expected=" + expected[tier] + " actual=" + actual);
            }
        }

        private static void RoomChances()
        {
            Chances("normal", RunDifficultyRules.CreateNormal(), 0f, 0f, 0f);
            Chances("hard", RunDifficultyRules.CreateHard(), 0.10f, 0.15f, 0.20f);
            Chances("hell", RunDifficultyRules.CreateHell(), 0.15f, 0.25f, 0.30f);

            RunDifficultyRules custom = RunDifficultyRules.CreateNormal();
            custom.SetFlag(RunDifficultyRules.FlagElites, true);
            Chances("elites only", custom.NormalizedForLobby(), 0.10f, 0.15f, 0.20f);

            // A custom preset can still meet the Hell reward thresholds.
            custom = RunDifficultyRules.CreateHell();
            custom.MobHpBps += 500;
            Chances("custom hell", custom.NormalizedForLobby(), 0.15f, 0.25f, 0.30f);
            custom.MobJamPp--;
            Chances("below hell cutoff", custom.NormalizedForLobby(), 0.10f, 0.15f, 0.20f);
            custom.SetFlag(RunDifficultyRules.FlagElites, false);
            Chances("custom disabled", custom.NormalizedForLobby(), 0f, 0f, 0f);
        }

        private static void Tilesets()
        {
            // Castle / Sewer; Gungeon / Cathedral / Mines / Ratgeon; Catacombs / Office / Forge / Hell.
            int[][] groups = { new[] { 2, 1 }, new[] { 4, 8, 16, 64 }, new[] { 32, 128, 256, 512, 1024 } };
            for (int i = 0; i < groups.Length; i++)
                foreach (int id in groups[i])
                    Check(DifficultyElitePolicy.GetFloorTierForTileset(id) == i + 1, "tileset " + id);
        }

        private static void Multipliers(DifficultyEliteKind kind, int wireValue, float move, float health)
        {
            Check((int)kind == wireValue, kind + " wire value");
            Check(DifficultyElitePolicy.GetEliteMoveSpeedMultiplier(kind) == move, kind + " movement");
            Check(DifficultyElitePolicy.GetEliteHealthMultiplier(kind) == health, kind + " health");
        }

        private static void Kinds()
        {
            Check(DifficultyElitePolicy.RollEliteKind(0f) == DifficultyEliteKind.Swift, "roll 0");
            Check(DifficultyElitePolicy.RollEliteKind(0.49999997f) == DifficultyEliteKind.Swift, "roll just below half");
            Check(DifficultyElitePolicy.RollEliteKind(0.5f) == DifficultyEliteKind.Tough, "roll exactly half");
            Check(DifficultyElitePolicy.RollEliteKind(1f) == DifficultyEliteKind.Tough, "roll 1");
            Check(Enum.GetUnderlyingType(typeof(DifficultyEliteKind)) == typeof(byte), "kind is a byte");
            Multipliers(DifficultyEliteKind.None, 0, 1f, 1f);
            Multipliers(DifficultyEliteKind.Swift, 1, 1.15f, 1f);
            Multipliers(DifficultyEliteKind.Tough, 2, 1f, 1.20f);
        }

        private static void Eligibility()
        {
            // Each bit blocks assignment on its own and in every combination with other blockers.
            for (int blockers = 0; blockers < 256; blockers++)
            {
                bool allowed = DifficultyElitePolicy.CanAssignEliteInRoom(
                    elitesEnabled:       (blockers & 1) == 0,
                    isRegularCombatRoom: (blockers & 2) == 0,
                    roomAlreadyRolled:   (blockers & 4) != 0,
                    isJammed:            (blockers & 8) != 0,
                    isBoss:              (blockers & 16) != 0,
                    isSubBoss:           (blockers & 32) != 0,
                    isSummonOrClone:     (blockers & 64) != 0,
                    isSimpleHealth:      (blockers & 128) != 0);
                Check(allowed == (blockers == 0), "eligibility blockers=0x" + blockers.ToString("X2"));
            }
        }

        public static int Main()
        {
            RoomChances();
            Tilesets();
            Kinds();
            Eligibility();
            Console.WriteLine("DIFFICULTY_ELITE checks={0} passed={1} failed={2}", checks, checks - failures, failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
