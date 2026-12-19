#if ETGM_DIFFICULTY_OFFLINE_TEST
using System;

namespace EtgMultiplayer
{
    // Compile the production BlankBossCap, Blanks and Mod files alongside
    // BlankBossCapCore, DifficultyRules and DifficultyBoss + its catalog.
    // Stand in only for the engine and transport around the real hook pair.
    public partial class EtgMultiplayerPlugin
    {
        public struct Vector2 { }
        internal sealed class ReusableBlankitem
        {
            internal int PickupObjectId;
            internal bool consumable, IsOnCooldown;
        }
        public sealed class PlayerController
        {
            public bool IsGhost { get; set; }
            public bool IsDead { get; set; }
            public PlayerController healthHaver { get { return this; } }
            public Vector2 CenterPosition { get { return new Vector2(); } }
            internal int Blanks;
            internal object CurrentItem;

            private void ForceBlank()
            {
                bool manual;
                BlankExecutedPrefix(this, out manual);
                BlankExecutedPostfix(this, null, true, manual);
            }

            internal void PressBlank(Action beforeForce = null)
            {
                nativeInputBlank = delegate(PlayerController user)
                {
                    if (user.Blanks <= 0) return;
                    user.Blanks--;
                    if (beforeForce != null) beforeForce();
                    user.ForceBlank();
                };
                BlankBossManualInput(this);
            }

            // Model the native UseItem -> PlayerItem.Use -> DoEffect order.
            // The return value is the input prefix's decision, not item destruction.
            internal bool UseItem()
            {
                object previous = null;
                try
                {
                    if (!BlankBossUseItemPrefix(this, out previous)) return false;
                    ReusableBlankitem item = CurrentItem as ReusableBlankitem;
                    if (item != null && !item.IsOnCooldown)
                    {
                        BlankBossItemEffectPrefix(item, this);
                        ForceBlank();
                        if (item.consumable) CurrentItem = null;
                        else item.IsOnCooldown = true;
                    }
                    return true;
                }
                finally { BlankBossUseItemFinalizer(previous); }
            }
        }

        internal static EtgMultiplayerPlugin Instance;
        private bool sessionStarted = true, replayingBlank = false, localDowned = false;
        private readonly bool IsClient;
        private readonly Guid participantId;
        internal int Emits, Notices;
        internal byte[] Last;
        internal BlankBossEncounterState State { get { return blankBossCap ?? pendingBlankBossCap; } }
        internal bool Armed { get { return blankBossUse != null && blankBossUse.Armed; } }

        internal EtgMultiplayerPlugin(BlankBossEncounterState state, Guid player, bool pending)
        {
            Instance = this;
            participantId = player;
            IsClient = pending;
            if (pending) pendingBlankBossCap = state;
            else blankBossCap = state;
        }

        internal bool BeginManual(PlayerController player) { return TryBeginBlankBossUse(player, null); }
        private void UpdateHostBlankBossCapEncounter() { }
        private bool LocalBlankBossCapActive(PlayerController player, out BlankBossEncounterState state)
        {
            state = State;
            return state.ActiveEncounterId != 0;
        }
        private static string MenuText(string english, string chinese) { return english; }
        private void ShowLayoutNotice(string message, float seconds) { Notices++; }

        private static bool IsShadowPlayer(PlayerController player) { return false; }
        private static float ArgFloat(object[] args, int i, float fallback) { return fallback; }
        private static bool ArgBool(object[] args, int i, bool fallback)
        {
            return args != null && i < args.Length && args[i] is bool ? (bool)args[i] : fallback;
        }

        partial void TakeBlankBossUse(PlayerController player, ref bool manual);
        partial void ConsumeBlankBossCapOnSuccess(PlayerController player, ref int? encounterId);

        private void EmitLocalBlank(Vector2 center, float radius, float time, bool silent,
            bool walls, bool objects, string source, int? id)
        {
            Emits++;
            Last = new byte[52];
            WriteBlankBossMarker(Last, silent, id);
        }
    }

    internal static class BlankBossCapTests
    {
        private static readonly Guid Run = new Guid("00112233-4455-6677-8899-aabbccddeeff");
        private static readonly Guid A = new Guid("11223344-5566-7788-9900-aabbccddeeff");
        private static readonly Guid B = new Guid("22334455-6677-8899-0011-aabbccddeeff");
        private static int checks;

        private static void Check(bool condition, string label)
        {
            checks++;
            if (!condition) throw new Exception("Failed: " + label);
        }

        public static int Main()
        {
            try
            {
                PresetsAndTeamTotals();
                Exemptions();
                EncounterGroups();
                ManualAndPassiveUses();
                Reconnect();
                WireContract();
                EarlyManualUse();
                HostManualGate();
                ForceBlankScope();
                ElderBlankScope();
                EpochOrder();
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("BlankBossCapTests failed at check {0}: {1}: {2}",
                    checks, ex.GetType().Name, ex.Message);
                if (ex.InnerException != null) Console.Error.WriteLine(ex.InnerException.Message);
                return 1;
            }
            Console.WriteLine("BlankBossCapTests: PASS ({0} checks, 11 suites)", checks);
            return 0;
        }

        private static void PresetsAndTeamTotals()
        {
            RunDifficultyRules hard = RunDifficultyRules.CreateHard();
            RunDifficultyRules hell = RunDifficultyRules.CreateHell();
            RunDifficultyRules custom = hell;
            custom.BossHpBps += 500; // Still earns Hell rewards and has the stale Hell preset id.
            Check(custom.ClassifyPreset() == DifficultyPresetId.Custom && custom.EvaluateRewardTier() == 2,
                "custom fixture");
            Guid[] players = { A, B, new Guid("cccccccc-cccc-cccc-cccc-cccccccccccc"),
                new Guid("dddddddd-dddd-dddd-dddd-dddddddddddd") };
            RunDifficultyRules[] presets = { RunDifficultyRules.CreateNormal(), hard, hell, custom };
            for (int n = 2; n <= 4; n++)
            {
                for (int i = 0; i < presets.Length; i++)
                {
                    int cap = BlankBossCapPolicy.GetPerPlayerBossBlankCap(presets[i], n);
                    int expected = i == 0 || i == 3 ? 0 : (n == 2 ? 2 : 1);
                    Check(cap == expected, "preset " + i + " players " + n);
                    BlankBossEncounterState state = new BlankBossEncounterState(Run, 1);
                    int id = state.BeginOrContinueEncounter("twins", cap);
                    if (expected == 0)
                    {
                        int remaining;
                        Check(id == 0 && state.CanLocalPlayerUseManualBlank(A, false, out remaining), "no cap");
                        continue;
                    }
                    int total = 0;
                    for (int j = 0; j < n; j++)
                    {
                        for (int k = 0; k < 3; k++)
                            if (state.RecordPlayerUse(players[j], id)) total++;
                        Check(state.GetPlayerUsedCount(players[j]) == expected, "per-player ceiling");
                    }
                    Check(total == (n == 3 ? 3 : 4), "team total");
                }
            }
            Check(BlankBossCapPolicy.GetPerPlayerBossBlankCap(hell, -1) == 0, "negative count");
            Check(BlankBossCapPolicy.GetPerPlayerBossBlankCap(hard, 0) == 0, "empty lobby");
            Check(BlankBossCapPolicy.GetPerPlayerBossBlankCap(hard, 1) == 0
                && BlankBossCapPolicy.GetPerPlayerBossBlankCap(hell, 1) == 0, "solo");
            Check(BlankBossCapPolicy.GetPerPlayerBossBlankCap(hell, 5) == 1, "3+");
            const int frozen = 4;
            hard.ActiveFloorPlayerCount = 2;
            int frozenCap = BlankBossCapPolicy.GetPerPlayerBossBlankCap(hard, frozen);
            Check(frozenCap == 1, "disconnect must not use live count");
            BlankBossEncounterState fight = new BlankBossEncounterState(Run, 1);
            int active = fight.BeginOrContinueEncounter("twins", frozenCap);
            fight.RecordPlayerUse(A, active);
            Check(active == fight.BeginOrContinueEncounter("twins", 2)
                && fight.PerPlayerCap == 1 && fight.GetRemainingForPlayer(A) == 0,
                "continuation cannot raise frozen cap");
            Check(fight.BeginOrContinueEncounter("twins", 0) == active && fight.GetPlayerUsedCount(A) == 1,
                "solo after disconnect is still the same encounter");
            int left;
            Check(fight.BeginOrContinueEncounter("different", 0) == 0 && fight.ActiveEncounterId == 0
                && fight.CanLocalPlayerUseManualBlank(A, false, out left), "new uncapped fight");
        }

        private static void Exemptions()
        {
            foreach (int tile in new int[] { 1, 2, 4, 8, 16, 32, 64, 128, 2048, 32768 })
                Check(!BlankBossCapPolicy.IsExemptContext(tile, false, false, false, false, false),
                    "combat tileset " + tile);
            foreach (int tile in new int[] { -1, 0, 3, 256, 512, 1024, 4096, 8192, 16384, 65536 })
                Check(BlankBossCapPolicy.IsExemptContext(tile, false, false, false, false, false),
                    "excluded tileset " + tile);
            Check(BlankBossCapPolicy.IsExemptContext(2, true, false, false, false, false), "Boss Rush");
            Check(BlankBossCapPolicy.IsExemptContext(128, false, true, false, false, false), "past/duel");
            Check(BlankBossCapPolicy.IsExemptContext(1, false, false, true, false, false), "tutorial");
            Check(BlankBossCapPolicy.IsExemptContext(32768, false, false, false, true, false), "rat P3");
            Check(BlankBossCapPolicy.IsExemptContext(32, false, false, false, false, true), "post-boss wall");
        }

        private static void Group(string expected, bool pillars, params string[] guids)
        {
            BlankBossEncounterState state = new BlankBossEncounterState(Run, 6);
            for (int i = 0; i < guids.Length; i++)
            {
                string key = BlankBossCapPolicy.ResolveEncounterGroupKey(guids[i], pillars, 6, 100 + i);
                Check(key == expected, expected + " key " + i);
                int id = state.BeginOrContinueEncounter(key, 1);
                Check(id == 1, expected + " id");
                if (i == 0) Check(state.RecordPlayerUse(A, id), expected + " first use");
                Check(state.GetRemainingForPlayer(A) == 0, expected + " retained use");
            }
            state.EndEncounter();
            Check(state.BeginOrContinueEncounter(expected, 1) == 2 && state.GetRemainingForPlayer(A) == 1,
                "new fight after end");
        }

        private static void EncounterGroups()
        {
            Group("twins", false, "ea40fcc863d34b0088f490f4e57f8913", "c00390483f394a849c36143eb878998f");
            Group("dragun", false, "465da2bb086a4a88a803f79fe3a27677", "05b8afe0b6cc4fffa9dc6036fa24c8ec");
            Group("lich", false, "cd88c3ce60c442e9aa5b3904d31652bc", "68a238ed6a82467ea85474c595c49c6e",
                "7c5d5f09911e49b78ae644d2b50ff3bf");
            Group("rat", false, "6868795625bd46f3ae3e4377adce288b", "4d164ba3f62648809a4a82c90fc22cae");
            Group("kill_pillars", true, "", null, "statue3", "statue4");
            string key = BlankBossCapPolicy.ResolveEncounterGroupKey("other", false, 1, 23);
            string next = BlankBossCapPolicy.ResolveEncounterGroupKey("other", false, 1, 24);
            Check(key != next && key != BlankBossCapPolicy.ResolveEncounterGroupKey("other", false, 12, 3)
                && key != BlankBossCapPolicy.ResolveEncounterGroupKey("other", false, 2, 23)
                && key != BlankBossCapPolicy.ResolveEncounterGroupKey("different", false, 1, 23), "unique tuple");
            BlankBossEncounterState state = new BlankBossEncounterState(Run, 1);
            int id = state.BeginOrContinueEncounter(key, 1);
            state.RecordPlayerUse(A, id);
            Check(state.BeginOrContinueEncounter(next, 1) == id + 1 && state.GetPlayerUsedCount(A) == 0,
                "independent boss in same floor");
            Check(!state.RecordPlayerUse(A, id) && !state.RecordPlayerUse(Guid.Empty, id + 1), "invalid use");
        }

        private static void ManualAndPassiveUses()
        {
            BlankBossEncounterState state = new BlankBossEncounterState(Run, 1);
            int remaining;
            Check(state.CanLocalPlayerUseManualBlank(A, false, out remaining)
                && !state.ConsumeLocalManualBlank(A), "ordinary combat unrestricted and untracked");
            int id = state.BeginOrContinueEncounter("dragun", 2);
            Check(state.CanLocalPlayerUseManualBlank(A, false, out remaining) && remaining == 2
                && state.GetPlayerUsedCount(A) == 0, "checking is not consuming");
            Check(state.ConsumeLocalManualBlank(A), "manual blank");
            Check(!state.RecordPlayerUse(A, id, 1) && state.GetPlayerUsedCount(A) == 1, "duplicate report");
            Check(state.CanLocalPlayerUseManualBlank(A, true, out remaining)
                && state.GetPlayerUsedCount(A) == 1, "passive before cap");
            Check(state.CanLocalPlayerUseManualBlank(A, false, out remaining) && remaining == 1
                && state.ConsumeLocalManualBlank(A), "second ordinary manual blank");
            Check(!state.CanLocalPlayerUseManualBlank(A, false, out remaining) && remaining == 0
                && !state.ConsumeLocalManualBlank(A), "local decision without host round-trip");
            Check(state.CanLocalPlayerUseManualBlank(A, true, out remaining)
                && state.GetPlayerUsedCount(A) == 2, "passive even when exhausted");
            Check(state.CanLocalPlayerUseManualBlank(B, false, out remaining) && remaining == 2, "separate player");
            Check(BlankBossEncounterState.FormatHudCapLabel(1, 2, true) == "Boss \u666e\u901a\u7a7a\u54cd 1/2", "Chinese HUD");
            Check(BlankBossEncounterState.FormatHudCapLabel(1, 2, false) == "Boss: Normal Blanks 1/2", "English HUD");
            state.EndEncounter();
            Check(state.ActiveEncounterId == 0 && state.PerPlayerCap == 0 && state.GetPlayerUsedCount(A) == 0
                && state.CanLocalPlayerUseManualBlank(A, false, out remaining), "post-boss wall");
        }

        private static BlankBossCapPacket RoundTrip(BlankBossCapPacket packet)
        {
            BlankBossCapPacket decoded;
            byte[] data = BlankBossCapWire.Encode(packet);
            Check(data.Length == 52, "length");
            Check(BlankBossCapWire.TryDecode(data, out decoded) && decoded.Active == packet.Active
                && decoded.IsSnapshot == packet.IsSnapshot && decoded.PerPlayerCap == packet.PerPlayerCap
                && decoded.RunId == packet.RunId && decoded.FloorGeneration == packet.FloorGeneration
                && decoded.EncounterId == packet.EncounterId && decoded.PlayerId == packet.PlayerId
                && decoded.UsedCount == packet.UsedCount, "packet round-trip");
            return decoded;
        }

        private static void Reconnect()
        {
            BlankBossEncounterState host = new BlankBossEncounterState(Run, 2);
            BlankBossEncounterState client = new BlankBossEncounterState(Run, 2);
            int id = host.BeginOrContinueEncounter("lich", 2);
            BlankBossCapPacket begin = RoundTrip(host.CreatePacket(Guid.Empty));
            Check(begin.Active && !begin.IsSnapshot && begin.PlayerId == Guid.Empty, "broadcast begin");
            host.RecordPlayerUse(A, id);
            BlankBossCapPacket first = RoundTrip(host.CreatePacket(A));
            Check(!client.ApplyHostSnapshot(first, B) && client.ActiveEncounterId == 0, "other recipient");
            Check(!new BlankBossEncounterState(B, 2).ApplyHostSnapshot(first, A), "other run");
            Check(!new BlankBossEncounterState(Run, 3).ApplyHostSnapshot(first, A), "other floor");
            Check(client.ApplyHostSnapshot(first, A) && client.GetPlayerUsedCount(A) == 1,
                "reconnect without begin");
            Check(client.ConsumeLocalManualBlank(A) && client.ApplyHostSnapshot(first, A)
                && client.ApplyHostSnapshot(begin, A) && client.GetPlayerUsedCount(A) == 2, "no rollback");
            BlankBossCapPacket conflict = first;
            conflict.PerPlayerCap = 1;
            Check(!client.ApplyHostSnapshot(conflict, A) && client.PerPlayerCap == 2, "cap locked");
            host.RecordPlayerUse(B, id, 2);
            Check(client.ApplyHostSnapshot(RoundTrip(host.CreatePacket(B)), B)
                && client.GetPlayerUsedCount(B) == 2, "host ahead");
            host.EndEncounter();
            BlankBossCapPacket end = RoundTrip(host.CreatePacket(Guid.Empty));
            Check(!end.Active && !end.IsSnapshot && end.PlayerId == Guid.Empty && end.UsedCount == 0
                && client.ApplyHostSnapshot(end, A) && client.ActiveEncounterId == 0, "end");
            Check(!client.ApplyHostSnapshot(first, A) && !client.ApplyHostSnapshot(begin, A), "late old packets");
            host.BeginOrContinueEncounter("next", 1);
            Check(client.ApplyHostSnapshot(RoundTrip(host.CreatePacket(Guid.Empty)), A)
                && client.GetRemainingForPlayer(A) == 1, "new fight");
            Check(!client.ApplyHostSnapshot(end, A) && client.ActiveEncounterId == id + 1, "late old end");
        }

        private static void EarlyManualUse()
        {
            foreach (RunDifficultyRules rules in new RunDifficultyRules[] {
                RunDifficultyRules.CreateHard(), RunDifficultyRules.CreateHell() })
            {
                for (int players = 2; players <= 4; players++)
                {
                    int cap = BlankBossCapPolicy.GetPerPlayerBossBlankCap(rules, players);
                    BlankBossEncounterState host = new BlankBossEncounterState(Run, 3);
                    BlankBossEncounterState client = new BlankBossEncounterState(Run, 3);
                    BlankBossEncounterState pending = null;
                    BlankBossCapPacket baseline = host.CreatePacket(A);
                    Check(BlankBossManualPolicy.Pending(ref pending, client, null, cap) == null
                        && BlankBossManualPolicy.Pending(ref pending, client, "twins", 0) == null,
                        "no inferred fight without a formal group and frozen cap");
                    BlankBossEncounterState early = BlankBossManualPolicy.Pending(ref pending, client, "twins", cap);
                    Check(early.PerPlayerCap == (players == 2 ? 2 : 1) && client.ActiveEncounterId == 0,
                        "pending does not guess a host id");
                    Check(BlankBossManualPolicy.Consume(early, A, true) == 0
                        && early.GetRemainingForPlayer(A) == cap - 1, "first success before BBC1");
                    int left;
                    Check(early.CanLocalPlayerUseManualBlank(A, false, out left) == (cap > 1)
                        && left == cap - 1, "early limit is immediate");
                    Check(BlankBossManualPolicy.Apply(client, ref pending, baseline, A) && pending == early,
                        "delayed inactive baseline cannot refund");
                    host.BeginOrContinueEncounter("missed", cap);
                    host.EndEncounter();
                    int active = host.BeginOrContinueEncounter("twins", cap);
                    Check(!BlankBossManualPolicy.Apply(client, ref pending, host.CreatePacket(B), A)
                        && pending == early, "unrelated snapshot cannot consume pending state");
                    Check(BlankBossManualPolicy.Apply(client, ref pending, host.CreatePacket(Guid.Empty), A)
                        && pending == null && client.ActiveEncounterId == active && client.GetPlayerUsedCount(A) == 1,
                        "authoritative id replaces pending without refund");
                    host.RecordPlayerUse(A, active);
                    Check(BlankBossManualPolicy.Apply(client, ref pending, host.CreatePacket(A), A)
                        && client.GetPlayerUsedCount(A) == 1, "matching snapshot never double charges");
                    if (cap == 2) Check(BlankBossManualPolicy.Consume(client, A, false) == active, "known id");
                    Check(!BlankBossManualPolicy.Consume(client, A, false).HasValue, "ceiling after sync");
                    host.EndEncounter();
                    Check(BlankBossManualPolicy.Apply(client, ref pending, host.CreatePacket(Guid.Empty), A)
                        && client.ActiveEncounterId == 0 && client.CanLocalPlayerUseManualBlank(A, false, out left),
                        "ordinary room unrestricted after end");
                }
            }

            BlankBossEncounterState floor = new BlankBossEncounterState(Run, 4);
            BlankBossEncounterState waiting = null;
            BlankBossEncounterState remote = new BlankBossEncounterState(Run, 4);
            BlankBossManualPolicy.Pending(ref waiting, floor, "rat", 2);
            Check(BlankBossManualPolicy.Consume(waiting, A, true) == 0
                && BlankBossManualPolicy.Pending(ref waiting, floor, "rat", 2).GetRemainingForPlayer(A) == 1
                && BlankBossManualPolicy.Consume(waiting, A, true) == 0, "two early successes across phases");
            int current = remote.BeginOrContinueEncounter("rat", 2);
            remote.RecordPlayerUse(A, current);
            Check(BlankBossManualPolicy.Apply(floor, ref waiting, remote.CreatePacket(A), A)
                && floor.GetPlayerUsedCount(A) == 2, "late lower count cannot refund a second early use");
            remote.EndEncounter();
            BlankBossManualPolicy.Apply(floor, ref waiting, remote.CreatePacket(Guid.Empty), A);
            BlankBossManualPolicy.Pending(ref waiting, floor, "next", 2);
            BlankBossManualPolicy.Consume(waiting, A, true);
            current = remote.BeginOrContinueEncounter("next", 2);
            remote.RecordPlayerUse(A, current, 2);
            Check(BlankBossManualPolicy.Apply(floor, ref waiting, remote.CreatePacket(A), A)
                && floor.GetPlayerUsedCount(A) == 2, "higher authoritative count wins");
            remote.EndEncounter();
            BlankBossManualPolicy.Apply(floor, ref waiting, remote.CreatePacket(Guid.Empty), A);
            BlankBossManualPolicy.Pending(ref waiting, floor, "third", 2);
            BlankBossManualPolicy.Consume(waiting, A, true);
            Check(BlankBossManualPolicy.Pending(ref waiting, floor, "fourth", 2).GetPlayerUsedCount(A) == 0,
                "different local group starts fresh");
            BlankBossManualPolicy.Consume(waiting, A, true);
            remote.BeginOrContinueEncounter("fourth", 2);
            remote.EndEncounter();
            Check(BlankBossManualPolicy.Apply(floor, ref waiting, remote.CreatePacket(Guid.Empty), A)
                && waiting == null && floor.ActiveEncounterId == 0, "end without begin clears pending uses");
        }

        private static void HostManualGate()
        {
            BlankBossEncounterState host = new BlankBossEncounterState(Run, 2);
            Check(!BlankBossManualPolicy.CanReplay(host, true, 0, A), "pending requires an active encounter");
            int id = host.BeginOrContinueEncounter("lich", 1);
            Check(!BlankBossManualPolicy.CanReplay(host, false, id, A)
                && !BlankBossManualPolicy.CanReplay(host, true, id + 1, A)
                && !BlankBossManualPolicy.CanReplay(host, true, 0, Guid.Empty), "phase gap, stale id, absent identity");
            Check(BlankBossManualPolicy.CanReplay(host, true, 0, A)
                && host.GetPlayerUsedCount(A) == 0, "preflight is not a charge");
            Check(host.RecordPlayerUse(A, id) && !BlankBossManualPolicy.CanReplay(host, true, 0, A)
                && !BlankBossManualPolicy.CanReplay(host, true, id, A)
                && BlankBossManualPolicy.CanReplay(host, true, id, B), "host enforces per-connection quota");
            host.EndEncounter();
            host.BeginOrContinueEncounter("next", 1);
            Check(!host.RecordPlayerUse(A, id) && host.GetRemainingForPlayer(A) == 1, "commit pinned to original fight");
            byte[] data = new byte[52];
            data[6] = 0x26;
            EtgMultiplayerPlugin.WriteBlankBossMarker(data, false, null);
            Check(!EtgMultiplayerPlugin.ReadBlankBossMarker(data).HasValue && data[6] == 0x26, "passive unmarked");
            EtgMultiplayerPlugin.WriteBlankBossMarker(data, false, 0x123456);
            Check(data[6] == 0x36 && data[33] == 0x56 && data[34] == 0x34 && data[35] == 0x12
                && EtgMultiplayerPlugin.ReadBlankBossMarker(data) == 0x123456, "known encounter marker round-trip");
        }

        private static void ForceBlankScope()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin(new BlankBossEncounterState(Run, 1), A, true);
            EtgMultiplayerPlugin.PlayerController player = new EtgMultiplayerPlugin.PlayerController();
            plugin.State.BeginOrContinueEncounter("twins", 1);
            bool outer, inner;
            Check(plugin.BeginManual(player), "arm skipped manual attempt");
            EtgMultiplayerPlugin.BlankExecutedPrefix(player, out outer);
            EtgMultiplayerPlugin.BlankExecutedPostfix(player, null, false, outer);
            Check(outer && !plugin.Armed && plugin.Emits == 0 && plugin.State.GetPlayerUsedCount(A) == 0,
                "skipped original neither emits nor spends");
            Check(plugin.BeginManual(player), "arm next manual attempt");
            EtgMultiplayerPlugin.BlankExecutedPrefix(player, out outer);
            EtgMultiplayerPlugin.BlankExecutedPrefix(player, out inner);
            Check(outer && !inner, "nested MINOR_BLANKABLES cannot steal manual status");
            EtgMultiplayerPlugin.BlankExecutedPostfix(player, null, true, inner);
            Check(plugin.Emits == 1 && !EtgMultiplayerPlugin.ReadBlankBossMarker(plugin.Last).HasValue
                && plugin.State.GetPlayerUsedCount(A) == 0, "nested passive still replicated");
            EtgMultiplayerPlugin.BlankExecutedPostfix(player, null, true, outer);
            Check(plugin.Emits == 2 && EtgMultiplayerPlugin.ReadBlankBossMarker(plugin.Last) == 0
                && plugin.State.GetPlayerUsedCount(A) == 1, "outer first manual replicated and charged once");
            EtgMultiplayerPlugin.BlankExecutedPostfix(player, new object[] { null, null, true }, true, false);
            Check(plugin.Emits == 3 && !EtgMultiplayerPlugin.ReadBlankBossMarker(plugin.Last).HasValue
                && plugin.State.GetPlayerUsedCount(A) == 1, "silent passive remains unrestricted");
            EtgMultiplayerPlugin.BlankExecutedPostfix(player, null, false, false);
            Check(plugin.Emits == 3, "skipped passive never broadcasts");
            EtgMultiplayerPlugin.Instance = null;
        }

        private static void ElderBlankScope()
        {
            foreach (bool pending in new bool[] { false, true })
            {
                BlankBossEncounterState fight = new BlankBossEncounterState(Run, 1);
                int id = fight.BeginOrContinueEncounter("twins", 1);
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin(fight, A, pending);
                var elder = new EtgMultiplayerPlugin.ReusableBlankitem { PickupObjectId = 499 };
                var player = new EtgMultiplayerPlugin.PlayerController { Blanks = 4, CurrentItem = elder };
                Check(player.UseItem() && elder.IsOnCooldown && plugin.Emits == 1
                    && !EtgMultiplayerPlugin.ReadBlankBossMarker(plugin.Last).HasValue
                    && player.Blanks == 4 && fight.GetPlayerUsedCount(A) == 0, "Elder Blank free before cap");
                Check(player.UseItem() && plugin.Emits == 1 && plugin.Notices == 0,
                    "native cooldown still controls Elder Blank");

                player.PressBlank();
                Check(player.Blanks == 3 && plugin.Emits == 2 && fight.GetPlayerUsedCount(A) == 1
                    && EtgMultiplayerPlugin.ReadBlankBossMarker(plugin.Last) == (pending ? 0 : id),
                    "carrying Elder Blank does not exempt the ordinary blank key");
                player.PressBlank();
                Check(player.Blanks == 3 && plugin.Emits == 2 && plugin.Notices == 1,
                    "exhausted key press blocked before native consumption");

                player.Blanks = 0;
                elder.IsOnCooldown = false;
                Check(player.UseItem() && elder.IsOnCooldown && plugin.Emits == 3 && plugin.Notices == 1
                    && !EtgMultiplayerPlugin.ReadBlankBossMarker(plugin.Last).HasValue
                    && player.Blanks == 0 && fight.GetPlayerUsedCount(A) == 1,
                    "Elder Blank still emits at zero inventory and zero quota");
                var consumable = new EtgMultiplayerPlugin.ReusableBlankitem { PickupObjectId = 9001, consumable = true };
                player.CurrentItem = consumable;
                Check(!player.UseItem() && player.CurrentItem == consumable && plugin.Emits == 3,
                    "same-type consumable is not Elder Blank");
                player.CurrentItem = new EtgMultiplayerPlugin.ReusableBlankitem { PickupObjectId = 9002 };
                Check(!player.UseItem() && plugin.Emits == 3, "same type but different ID is not Elder Blank");

                id = fight.BeginOrContinueEncounter("lich", 1);
                player.Blanks = 2;
                player.CurrentItem = elder;
                elder.IsOnCooldown = false;
                player.PressBlank(delegate
                {
                    Check(player.UseItem() && plugin.Emits == 4 && fight.GetPlayerUsedCount(A) == 0
                        && !EtgMultiplayerPlugin.ReadBlankBossMarker(plugin.Last).HasValue,
                        "nested Elder Blank cannot steal the armed ordinary token");
                });
                Check(player.Blanks == 1 && plugin.Emits == 5 && fight.GetPlayerUsedCount(A) == 1
                    && EtgMultiplayerPlugin.ReadBlankBossMarker(plugin.Last) == (pending ? 0 : id),
                    "ordinary input regains its token after nested item");

                id = fight.BeginOrContinueEncounter("dragun", 1);
                player.CurrentItem = consumable;
                Check(player.UseItem() && player.CurrentItem == null && plugin.Emits == 6 && fight.GetPlayerUsedCount(A) == 1
                    && EtgMultiplayerPlugin.ReadBlankBossMarker(plugin.Last) == (pending ? 0 : id),
                    "other consumable still marked and counted");
            }
            EtgMultiplayerPlugin.Instance = null;
        }

        private static void EpochOrder()
        {
            Check(EtgMultiplayerPlugin.NextSessionEpoch(0u, 0u) == 1u
                && EtgMultiplayerPlugin.NextSessionEpoch(0u, uint.MaxValue) == uint.MaxValue, "fresh epoch");
            Check(EtgMultiplayerPlugin.NextSessionEpoch(500u, 100u) == 501u
                && EtgMultiplayerPlugin.NextSessionEpoch(500u, 500u) == 501u, "restored epoch cannot regress or repeat");
            Check(EtgMultiplayerPlugin.NextSessionEpoch(500u, 900u) == 900u
                && EtgMultiplayerPlugin.NextSessionEpoch(0xfffffff0u, 7u) == 7u, "forward including wrap");
            Check(EtgMultiplayerPlugin.NextSessionEpoch(uint.MaxValue, uint.MaxValue) == 1u
                && EtgMultiplayerPlugin.NextSessionEpoch(uint.MaxValue, 0u) == 1u, "skip zero on wrap");
            Check(EtgMultiplayerPlugin.NextSessionEpoch(1u, 0x80000001u) == 2u, "half-range is not forward");
        }

        private static void Reject(byte[] data, int offset, byte value)
        {
            byte[] bad = (byte[])data.Clone();
            bad[offset] = value;
            BlankBossCapPacket decoded;
            Check(!BlankBossCapWire.TryDecode(bad, out decoded) && decoded.RunId == Guid.Empty,
                "invalid byte " + offset + " value " + value);
        }

        private static void WireContract()
        {
            BlankBossCapPacket packet = new BlankBossCapPacket
            {
                Active = true, IsSnapshot = true, PerPlayerCap = 2, RunId = Run, FloorGeneration = 0x12345678,
                EncounterId = 0x01020304, PlayerId = A, UsedCount = 1
            };
            RoundTrip(packet);
            byte[] data = BlankBossCapWire.Encode(packet);
            Check(BitConverter.ToString(data) == "42-42-43-31-01-03-02-00-33-22-11-00-55-44-77-66-88-99-AA-BB-CC-DD-EE-FF"
                + "-78-56-34-12-04-03-02-01-44-33-22-11-66-55-88-77-99-00-AA-BB-CC-DD-EE-FF-01-00-00-00",
                "BBC1 independent little-endian vector");
            BlankBossCapPacket decoded;
            Check(!BlankBossCapWire.TryDecode(null, out decoded), "null");
            byte[] resized = (byte[])data.Clone();
            Array.Resize(ref resized, 53);
            Check(!BlankBossCapWire.TryDecode(resized, out decoded), "long");
            Array.Resize(ref resized, 51);
            Check(!BlankBossCapWire.TryDecode(resized, out decoded), "short");
            for (int i = 0; i < 5; i++) Reject(data, i, 0);
            Reject(data, 5, 7);
            Reject(data, 5, 1);
            Reject(data, 5, 2);
            Reject(data, 6, 0);
            Reject(data, 6, 3);
            Reject(data, 7, 1);
            Reject(data, 27, 128);
            Reject(data, 31, 128);
            Reject(data, 48, 3);
            Reject(data, 51, 255);
            foreach (int offset in new int[] { 8, 28, 32 })
            {
                byte[] zero = (byte[])data.Clone();
                Array.Clear(zero, offset, offset == 28 ? 4 : 16);
                Check(!BlankBossCapWire.TryDecode(zero, out decoded), "missing identity " + offset);
            }
            packet.PlayerId = Guid.Empty;
            packet.IsSnapshot = false;
            packet.UsedCount = 0;
            byte[] broadcast = BlankBossCapWire.Encode(packet);
            Reject(broadcast, 48, 1);
            Reject(broadcast, 32, 1);
            Reject(broadcast, 5, 3);
            packet.UsedCount = 1;
            bool threw = false;
            try { BlankBossCapWire.Encode(packet); }
            catch (ArgumentException) { threw = true; }
            Check(threw, "reject invalid encoding");
        }
    }
}
#endif
