using System;
using System.Globalization;

namespace EtgMultiplayer
{
    public static class SettlementViewKeyTests
    {
        public static int Main() { return EtgMultiplayerPlugin.CheckViewKey(); }
    }

    // Compiled with the boss-count fixture's real EnsureView, BuildView and DisplayName.
    public partial class EtgMultiplayerPlugin
    {
        private void ExpectViewChange(string input, bool changed)
        {
            var old = settlementView;
            long builds = settlementViewModelBuilds;
            SettlementEnsureView();
            Check((old != settlementView) == changed && settlementViewModelBuilds == builds + (changed ? 1 : 0), input);
            SettlementEnsureView();
            Check(settlementViewModelBuilds == builds + (changed ? 1 : 0), input + " then stable");
        }

        private long MeasureViewReuse(string names)
        {
            for (int i = 0; i < 128; i++) SettlementEnsureView();
            long builds = settlementViewModelBuilds;
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1024; i++) SettlementEnsureView();
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Console.WriteLine("SETTLEMENT_VIEW_KEY names={0} calls=1024 rebuilds={1} bytes={2}",
                names, settlementViewModelBuilds - builds, bytes);
            Check(builds == settlementViewModelBuilds, names + " stable view");
            return bytes;
        }

        internal static int CheckViewKey()
        {
            Screen.width = 1280;
            var p = Fixture(0, false);
            p.SettlementEnsureView();
            for (int i = 0; i < 4; i++)
                Check(p.settlementView.rows.Find(r => r.slot == i).tooltip == "P" + (i + 1), "empty slot " + i);
#if !LEGACY_VIEW_KEY_CONTROL && CACHED_SLOT_LABELS
            Check(p.MeasureViewReuse("placeholder") == 0, "cached placeholders allocate nothing");
#else
            p.MeasureViewReuse("placeholder");
#endif
            p.localPlayerName = "本地主机甲乙丙丁";
            p.playerNames[1] = "A|B"; p.playerNames[2] = "C"; p.playerNames[3] = "四号";
            p.ExpectViewChange("four named seats", true);
            Check(p.settlementView.rows[0].tooltip == p.localPlayerName && p.settlementView.rows[0].label == "本地主机甲乙…", "full local name and clipped label");
#if !LEGACY_VIEW_KEY_CONTROL
            Check(p.MeasureViewReuse("named") == 0, "stable named key allocates nothing");
            p.localPlayerName = "本地主机甲乙新";
            p.ExpectViewChange("local rename alone (same clipped label)", true);
            Check(p.settlementView.rows[0].tooltip == p.localPlayerName, "local tooltip refreshed");
            p.playerNames[0] = "hidden host table value";
            p.ExpectViewChange("local display still takes precedence", false);
            p.playerNames[1] = "A"; p.playerNames[2] = "B|C";
            p.ExpectViewChange("separator moved across seat boundary", true);
            p.playerNames[1] = new string(new char[] { 'A' });
            p.ExpectViewChange("same text, distinct name object", false);
            for (int i = 1; i < 4; i++)
            {
                p.playerNames[i] += "新";
                p.ExpectViewChange("rename remote seat " + i, true);
                Check(p.settlementView.rows[i].tooltip == p.playerNames[i], "renamed tooltip " + i);
            }
            p.IsClient = true; p.mySlot = 2;
            p.ExpectViewChange("client takes local seat two", true);
            Check(p.settlementView.rows[2].tooltip == p.localPlayerName && p.settlementView.rows[0].tooltip == p.playerNames[0], "client display name precedence");
            p.localPlayerName = "";
            p.ExpectViewChange("empty local name falls through to table", true);
            p.playerNames.Remove(2);
            p.ExpectViewChange("empty local seat falls through to placeholder", true);
            Check(p.settlementView.rows[2].tooltip == "P3", "client placeholder");
            p.playerNames[2] = "P3";
            p.ExpectViewChange("literal and placeholder display the same text", false);
#else
            Check(p.MeasureViewReuse("named") > 0, "legacy string key allocates");
#endif
            p.settlementRevision++; p.ExpectViewChange("settlement revision", true);
            p.settlementChecksum++; p.ExpectViewChange("settlement checksum", true);
            p.settlementTab++; p.ExpectViewChange("tab", true);
            p.settlementSort++; p.ExpectViewChange("sort", true);
            p.settlementSortDescending = true; p.ExpectViewChange("direction", true);
            p.settlementSelectedSlot = 2; p.ExpectViewChange("selected slot", true);
            Screen.width = 900; p.ExpectViewChange("wide bucket", false);
            Screen.width--; p.ExpectViewChange("cross 900", true);
            Screen.width = 600; p.ExpectViewChange("narrow bucket", false);
            p.settlementIntegrity++; p.ExpectViewChange("integrity", true);
            p.settlementIncompleteBacklog++; p.ExpectViewChange("backlog", true);
            p.participantHistory[Guid.NewGuid()] = null; p.ExpectViewChange("history count", true);
            p.roomLedgerEvents++; p.ExpectViewChange("room revision", true);
            p.statsCardRefreshUpdates++; p.ExpectViewChange("equipment refresh", true);
            p.settlementBossesKilled++; p.ExpectViewChange("pending ignores frozen count", false);
            p.bossesKilled++; p.ExpectViewChange("pending boss count", true);
            p.settlementFinalized = true; p.ExpectViewChange("freeze even when both counts match", true);
            p.bossesKilled++; p.ExpectViewChange("frozen ignores live count", false);
            p.settlementBossesKilled++; p.ExpectViewChange("frozen boss count", true);

            foreach (double next in new double[] { 2.21, 2.24, 2.25, 2.26, 2.29, 2.25, 2.24, 100000000000000.25 })
            {
                bool changed = next.ToString("F1", CultureInfo.InvariantCulture) != p.worldUnknownDamage.ToString("F1", CultureInfo.InvariantCulture);
                p.worldUnknownDamage = next;
                p.ExpectViewChange("F1 " + next, changed);
            }
            Console.WriteLine("SETTLEMENT_VIEW_KEY_STATIC_CLR checks=" + checks + " failures=" + failures + " native=false");
            return failures == 0 ? 0 : 1;
        }
    }
}
