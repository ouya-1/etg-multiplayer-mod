using System;
using EtgMultiplayer;

public static class NpcBeetleProgressTests
{
    private static int checks, failures;

    private static void Check(bool value, string name)
    {
        checks++;
        if (!value) failures++;
        Console.WriteLine((value ? "PASS " : "FAIL ") + name);
    }

    public static int Main()
    {
        TrackedStats[] floors = { TrackedStats.TIMES_CLEARED_CASTLE, TrackedStats.TIMES_CLEARED_GUNGEON,
            TrackedStats.TIMES_CLEARED_MINES, TrackedStats.TIMES_CLEARED_CATACOMBS, TrackedStats.TIMES_CLEARED_FORGE };
        float[] chances = { 0.2f, 0.4f, 0.6f, 0.8f, 1f };
        foreach (bool met in new[] { false, true })
            for (int index = 0; index < floors.Length; index++)
            {
                EtgMultiplayerPlugin client = new EtgMultiplayerPlugin();
                GameStatsManager stats = new GameStatsManager();
                stats.AccumulatedBeetleMerchantChance = 0.73f;
                stats.AccumulatedUsedBeetleMerchantChance = 0.19f;
                if (met) stats.flags.Add(GungeonFlags.SHOP_HAS_MET_BEETLE);
                client.Client(55u); client.Activate(stats);
                byte[] packet = EtgMultiplayerPlugin.Event(1u, 55u, floors[index]);
                client.Receive(packet);
                string context = floors[index] + "-met=" + met;
                Check(stats.AccumulatedBeetleMerchantChance == (met ? chances[index] : 0.73f),
                    "own qualification and native floor chance " + context);
                Check(stats.AccumulatedUsedBeetleMerchantChance == 0.19f
                    && stats.flags.Contains(GungeonFlags.SHOP_HAS_MET_BEETLE) == met,
                    "used chance and unlock flags unchanged " + context);
                Check(stats.session.GetStatValue(floors[index]) == 1f && client.sent.Count == 1
                    && client.sent[0][4] == 0xE8 && client.Applied() == 1,
                    "ordinary clear count and acknowledgment retained " + context);
                stats.AccumulatedBeetleMerchantChance = 0.07f;
                client.Receive(packet);
                Check(stats.AccumulatedBeetleMerchantChance == 0.07f && client.sent.Count == 2
                    && stats.session.GetStatValue(floors[index]) == 1f,
                    "duplicate does not overwrite later personal chance " + context);
            }
        foreach (TrackedStats stat in new[] { TrackedStats.ENEMIES_KILLED, TrackedStats.KEYBULLETMEN_KILLED,
            TrackedStats.MASTERY_TOKENS_RECEIVED, TrackedStats.TIMES_CLEARED_SEWERS,
            TrackedStats.TIMES_CLEARED_CATHEDRAL, TrackedStats.TIMES_CLEARED_BULLET_HELL,
            TrackedStats.TIMES_CLEARED_WEST, TrackedStats.TIMES_CLEARED_FUTURE,
            TrackedStats.TIMES_CLEARED_NAKATOMI, TrackedStats.TIMES_CLEARED_JUNGLE,
            TrackedStats.TIMES_CLEARED_BELLY, TrackedStats.TIMES_CLEARED_PHOBOS })
        {
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin();
            GameStatsManager stats = new GameStatsManager();
            stats.flags.Add(GungeonFlags.SHOP_HAS_MET_BEETLE);
            stats.AccumulatedBeetleMerchantChance = 0.73f;
            client.Client(55u); client.Activate(stats);
            client.Receive(EtgMultiplayerPlugin.Event(1u, 55u, stat));
            Check(stats.AccumulatedBeetleMerchantChance == 0.73f && client.sent.Count == 1
                && stats.session.GetStatValue(stat) == 1f, "unrelated stat has no beetle side effect " + stat);
        }
        EtgMultiplayerPlugin rebound = new EtgMultiplayerPlugin();
        GameStatsManager reboundStats = new GameStatsManager();
        reboundStats.flags.Add(GungeonFlags.SHOP_HAS_MET_BEETLE);
        reboundStats.AccumulatedBeetleMerchantChance = 0.11f;
        rebound.Client(77u); rebound.Activate(reboundStats);
        rebound.Receive(EtgMultiplayerPlugin.Event(1u, 55u, TrackedStats.TIMES_CLEARED_FORGE));
        Check(reboundStats.AccumulatedBeetleMerchantChance == 0.11f && rebound.Applied() == 0
            && rebound.sent.Count == 0, "old origin binding does not change personal progress");
        Console.WriteLine("NPC-BEETLE checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
