using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using EtgMultiplayer;
using HarmonyLib;

public sealed class ConvictPastController
{
    public bool originalEntry;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public void OnBossKilled()
    {
        originalEntry = true;
        HandleBossKilled().MoveNext();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public IEnumerator HandleBossKilled()
    {
        GameStatsManager.Instance.SetCharacterSpecificFlag(PlayableCharacters.Convict, CharacterSpecificGungeonFlags.KILLED_PAST, true);
        GameStatsManager.Instance.SetFlag(GungeonFlags.BOSSKILLED_CONVICT_PAST, true);
        GameStatsManager.Instance.RegisterStatChange(TrackedStats.TIMES_KILLED_PAST, 1f);
        yield return "car";
        yield return "credits";
    }
}

public sealed class PilotStoryStandIn
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    public IEnumerator Ending()
    {
        GameStatsManager.Instance.SetCharacterSpecificFlag(PlayableCharacters.Pilot, CharacterSpecificGungeonFlags.KILLED_PAST, true);
        GameStatsManager.Instance.SetFlag(GungeonFlags.BOSSKILLED_ROGUE_PAST, true);
        GameStatsManager.Instance.RegisterStatChange(TrackedStats.TIMES_KILLED_PAST, 1f);
        yield return "ship";
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private object convictEndingReplay;
        private int convictEndingMoveNextDepth;
        private long convictEndingRefusals, convictEndingAuthorityWritesBlocked;
        private void LogBoth(string message) { }
        public void BeginConvictLease() { convictEndingReplay = new object(); }
        public void ConvictDepth(int depth) { convictEndingMoveNextDepth = depth; }
        public long BlockedConvictWrites() { return convictEndingAuthorityWritesBlocked; }
        public bool AdvanceConvictStandIn(IEnumerator routine)
        {
            convictEndingMoveNextDepth = 1;
            try { return routine.MoveNext(); }
            finally { convictEndingMoveNextDepth = 0; }
        }
    }
}

internal static class ConvictPastProgressTests
{
    private static int checks, failures;

    private static void Check(bool condition, string name)
    {
        checks++;
        if (!condition) failures++;
        Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
    }

    public static int Main(string[] arguments)
    {
        string order = arguments.Length == 0 ? "story-first" : arguments[0];
        MethodInfo world = typeof(GameStatsManager).GetMethod("SetFlag");
        MethodInfo character = typeof(GameStatsManager).GetMethod("SetCharacterSpecificFlag",
            new[] { typeof(PlayableCharacters), typeof(CharacterSpecificGungeonFlags), typeof(bool) });
        MethodInfo stat = typeof(GameStatsManager).GetMethod("RegisterStatChange", new[] { typeof(TrackedStats), typeof(float) });
        MethodInfo sessionCharacter = typeof(GameStatsManager).GetMethod("SetCharacterSpecificFlag",
            new[] { typeof(CharacterSpecificGungeonFlags), typeof(bool) });
        MethodInfo integerStat = typeof(GameStatsManager).GetMethod("RegisterStatChange", new[] { typeof(TrackedStats), typeof(int) });
        CodeInstruction[] calls = { new CodeInstruction(OpCodes.Callvirt, character), new CodeInstruction(OpCodes.Callvirt, world),
            new CodeInstruction(OpCodes.Callvirt, stat), new CodeInstruction(OpCodes.Callvirt, sessionCharacter),
            new CodeInstruction(OpCodes.Callvirt, integerStat) };
        IEnumerable<CodeInstruction> mapped = order == "story-first"
            ? EtgMultiplayerPlugin.BossFlagProgressTranspiler(EtgMultiplayerPlugin.StoryPastProgressTranspiler(calls))
            : EtgMultiplayerPlugin.StoryPastProgressTranspiler(EtgMultiplayerPlugin.BossFlagProgressTranspiler(calls));
        CodeInstruction[] rewritten = mapped.ToArray();
        Check(rewritten[0].Calls(typeof(EtgMultiplayerPlugin).GetMethod("SetStoryPastFlag"))
            && rewritten[1].Calls(typeof(EtgMultiplayerPlugin).GetMethod("SetSharedBossFlag"))
            && rewritten[2].Calls(typeof(EtgMultiplayerPlugin).GetMethod("RegisterStoryPastStat")),
            "three-original-families-retain-distinct-same-stack-wrappers");
        Check(rewritten[3].Calls(sessionCharacter) && rewritten[4].Calls(integerStat),
            "story-matcher-does-not-steal-hell-overload-or-integer-stat");
        Harmony harmony = new Harmony("etgm.679.convict." + order);
        string firstTranspiler = order == "story-first" ? "StoryPastProgressTranspiler" : "BossFlagProgressTranspiler";
        string secondTranspiler = order == "story-first" ? "BossFlagProgressTranspiler" : "StoryPastProgressTranspiler";
        MethodInfo convictMove = AccessTools.EnumeratorMoveNext(typeof(ConvictPastController).GetMethod("HandleBossKilled"));
        harmony.Patch(convictMove, transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), firstTranspiler) { priority = Priority.First });
        harmony.Patch(convictMove, transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), secondTranspiler) { priority = Priority.Last });
        harmony.Patch(typeof(ConvictPastController).GetMethod("OnBossKilled"),
            prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ConvictClientEndingPrefix"));
        harmony.Patch(world, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ConvictClientFlagWritePrefix"));
        harmony.Patch(character, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ConvictClientCharacterFlagWritePrefix"));
        harmony.Patch(stat, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ConvictClientStatWritePrefix"));
        harmony.Patch(typeof(FakeActor).GetMethod("Rewards"),
            transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BossFlagProgressTranspiler"));
        MethodInfo pilotMove = AccessTools.EnumeratorMoveNext(typeof(PilotStoryStandIn).GetMethod("Ending"));
        harmony.Patch(pilotMove, transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), firstTranspiler) { priority = Priority.First });
        harmony.Patch(pilotMove, transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), secondTranspiler) { priority = Priority.Last });
        Check(Harmony.GetPatchInfo(convictMove).Transpilers.Count == 2
            && Harmony.GetPatchInfo(character).Prefixes.Count == 1 && Harmony.GetPatchInfo(stat).Prefixes.Count == 1,
            "real-harmony-composes-original-replay-prefixes-with-source-transpilers");

        EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
        GameStatsManager hostStats = new GameStatsManager { sessionCharacter = PlayableCharacters.Convict, pasts = 6f };
        host.Activate(hostStats);
        host.AddPeer(1, 1, 101u, 0f, true);
        host.AddPeer(2, 2, 102u, 0f, true);
        host.AddPeer(3, 3, 103u, 0f, true);
        host.AddPeer(4, 0, 104u, 0f, true);
        host.AddPeer(5, 4, 105u, 8f, true);
        host.AddPeer(6, 4, 106u, 0f, false);
        IEnumerator flow = new ConvictPastController().HandleBossKilled();
        Check(host.sent.Count == 0 && hostStats.characterWrites.Count == 0, "factory-is-not-original-convict-completion");
        Check(flow.MoveNext() && (string)flow.Current == "car", "original-three-writers-precede-car-yield");
        Check(hostStats.characterWrites.Count == 1 && hostStats.characterWrites[0].character == PlayableCharacters.Convict
            && hostStats.characterWrites[0].flag == CharacterSpecificGungeonFlags.KILLED_PAST,
            "host-original-writer-uses-fixed-convict1000");
        Check(hostStats.writes.SequenceEqual(new[] { GungeonFlags.BOSSKILLED_CONVICT_PAST })
            && hostStats.pasts == 7f && hostStats.pastWrites == 1 && hostStats.meta == 0f,
            "host-original-world-and-one-past-stat-not-meta");
        Check(hostStats.eventsAtCharacterWrite.SequenceEqual(new[] { 0 })
            && hostStats.eventsAtMetaWrite.SequenceEqual(new[] { 6 })
            && host.writesAtSend.SequenceEqual(new[] { 0, 0, 0, 1, 1, 1, 1, 1, 1 }),
            "each-fact-is-published-after-its-own-original-writer");
        Check(host.sent.Count == 9 && host.destinations.All(target => target.id >= 1 && target.id <= 3),
            "three-recipients-fixed-at-source-exclude-host-timeout-disconnected");
        byte[][] firstPackets = host.sent.Where(packet => BitConverter.ToUInt32(packet, 12) == 101u).ToArray();
        Check(firstPackets.Length == 3 && firstPackets.Select(packet => packet[5]).SequenceEqual(new byte[] { 6, 0, 5 })
            && firstPackets.Select(packet => BitConverter.ToInt32(packet, 16)).SequenceEqual(new[] { 1000, 18002, 50 })
            && firstPackets.Select(packet => BitConverter.ToUInt32(packet, 8)).SequenceEqual(new uint[] { 1u, 2u, 3u }),
            "convict-three-kinds-use-correct-original-sequence-and-values");
        Check(host.sent.All(packet => packet.Length == 20 && packet[7] == 255 && EtgMultiplayerPlugin.Valid(packet)),
            "all-three-families-use-current-e9-union");
        FakeActor actor = new FakeActor { flag = GungeonFlags.BOSSKILLED_CONVICT_PAST };
        actor.Rewards(hostStats);
        actor.Rewards(hostStats);
        Check(hostStats.writes.Count == 2 && hostStats.characterWrites.Count == 1 && hostStats.pastWrites == 1
            && host.sent.Count == 12 && host.sent.Skip(9).All(packet => packet[5] == 0),
            "actor-original-additional-world-is-not-another-character-stat-or-repeat-reward");
        byte[][] allFirstPackets = host.sent.Where(packet => BitConverter.ToUInt32(packet, 12) == 101u).ToArray();
        Check(allFirstPackets.Length == 4, "four-original-facts-exist-for-client-application");
        if (allFirstPackets.Length != 4) return 1;
        Check(flow.MoveNext() && (string)flow.Current == "credits" && !flow.MoveNext()
            && hostStats.pastWrites == 1 && host.sent.Count == 12, "later-car-and-credits-do-not-invent-more-ledger-writes");

        EtgMultiplayerPlugin client = new EtgMultiplayerPlugin();
        GameStatsManager clientStats = new GameStatsManager { sessionCharacter = PlayableCharacters.Robot,
            pasts = 2f, meta = 9f, alternateCostume = true, temporaryEevee = true };
        client.Client(101u);
        client.Activate(clientStats);
        clientStats.SetCharacterSpecificFlag(PlayableCharacters.Guide, CharacterSpecificGungeonFlags.KILLED_PAST, true);
        clientStats.characterWrites.Clear(); clientStats.writes.Clear(); clientStats.flags.Clear(); clientStats.achievements = 0;
        client.BeginConvictLease();
        ConvictPastController clientController = new ConvictPastController();
        clientController.OnBossKilled();
        Check(!clientController.originalEntry && clientStats.characterWrites.Count == 0,
            "existing-entry-prefix-rejects-client-native-ending");
        IEnumerator replay = clientController.HandleBossKilled();
        Check(client.AdvanceConvictStandIn(replay) && (string)replay.Current == "car", "client-replay-still-reaches-car");
        Check(client.BlockedConvictWrites() == 3 && clientStats.characterWrites.Count == 0
            && clientStats.writes.Count == 0 && clientStats.pastWrites == 0 && client.sent.Count == 0,
            "exact-three-original-replay-prefixes-block-local-writers-and-produce-no-facts");
        foreach (byte[] packet in allFirstPackets) client.Deliver(packet);
        Check(clientStats.characterFlags.ContainsKey(PlayableCharacters.Convict), "network-consumer-produces-convict-record");
        if (!clientStats.characterFlags.ContainsKey(PlayableCharacters.Convict)) return 1;
        Check(clientStats.characterWrites.Count == 1 && clientStats.characterWrites[0].character == PlayableCharacters.Convict
            && !clientStats.characterFlags.ContainsKey(PlayableCharacters.Robot)
            && clientStats.characterFlags[PlayableCharacters.Guide].Contains(CharacterSpecificGungeonFlags.KILLED_PAST),
            "lease-alive-network-consumer-keeps-fixed-convict-and-personal-history");
        Check(clientStats.characterFlags[PlayableCharacters.Convict].Contains(CharacterSpecificGungeonFlags.KILLED_PAST_ALTERNATE_COSTUME)
            && clientStats.flags.Contains(GungeonFlags.FLAG_EEVEE_UNLOCKED)
            && clientStats.flags.Contains(GungeonFlags.ITEMSPECIFIC_ALTERNATE_GUNS_UNLOCKED),
            "local-gsm-standin-evaluates-own-costume-and-temporary-eevee");
        Check(clientStats.writes.SequenceEqual(new[] { GungeonFlags.FLAG_EEVEE_UNLOCKED,
            GungeonFlags.ITEMSPECIFIC_ALTERNATE_GUNS_UNLOCKED, GungeonFlags.BOSSKILLED_CONVICT_PAST,
            GungeonFlags.BOSSKILLED_CONVICT_PAST }) && clientStats.achievements == 4,
            "client-applies-both-original-world-events-without-collapsing-same-true");
        Check(clientStats.pasts == 3f && clientStats.pastWrites == 1 && clientStats.meta == 9f
            && client.Applied() == 4 && client.sent.Count == 4,
            "one-past-increment-and-four-acks-not-two-completions");
        foreach (byte[] packet in allFirstPackets.Reverse()) client.Deliver(packet);
        Check(clientStats.characterWrites.Count == 1 && clientStats.writes.Count == 4 && clientStats.pastWrites == 1
            && client.sent.Count == 8 && client.sent.All(packet => packet.Length == 12 && packet[4] == 0xEA),
            "duplicates-only-repeat-acks-not-local-achievement-or-stat-side-effects");
        Check(client.AdvanceConvictStandIn(replay) && (string)replay.Current == "credits"
            && !client.AdvanceConvictStandIn(replay) && client.BlockedConvictWrites() == 3,
            "original-replay-finishes-with-its-three-blocks-preserved");

        EtgMultiplayerPlugin secondClient = new EtgMultiplayerPlugin();
        GameStatsManager secondStats = new GameStatsManager { sessionCharacter = PlayableCharacters.Pilot, pasts = 15f };
        secondClient.Client(102u); secondClient.Activate(secondStats);
        foreach (byte[] packet in host.sent.Where(packet => BitConverter.ToUInt32(packet, 12) == 102u)) secondClient.Deliver(packet);
        Check(secondStats.characterFlags.ContainsKey(PlayableCharacters.Convict)
            && !secondStats.characterFlags[PlayableCharacters.Convict].Contains(CharacterSpecificGungeonFlags.KILLED_PAST_ALTERNATE_COSTUME)
            && !secondStats.flags.Contains(GungeonFlags.FLAG_EEVEE_UNLOCKED) && secondStats.pasts == 16f,
            "second-account-does-not-copy-first-accounts-personal-side-effects");

        byte[] statPacket = allFirstPackets.Single(packet => packet[5] == 5);
        EtgMultiplayerPlugin waiting = new EtgMultiplayerPlugin();
        GameStatsManager waitingStats = new GameStatsManager { sessionActive = false, pasts = 4f };
        waiting.Client(101u); waiting.Activate(waitingStats);
        waiting.Deliver(statPacket);
        Check(waitingStats.metaCalls == 0 && waiting.Applied() == 0 && waiting.sent.Count == 0,
            "no-session-client-does-not-swallow-past-stat-or-ack");
        waitingStats.sessionActive = true; waiting.Deliver(statPacket);
        Check(waitingStats.pasts == 5f && waitingStats.pastWrites == 1 && waiting.Applied() == 1 && waiting.sent.Count == 1,
            "original-retry-consumes-once-after-local-session-ready");
        waitingStats.sessionActive = false; waiting.Deliver(statPacket);
        Check(waitingStats.pastWrites == 1 && waiting.sent.Count == 2, "already-applied-stat-still-acks-after-session-end");
        waiting.Client(999u);
        byte[] stale = (byte[])allFirstPackets[0].Clone(); Array.Copy(BitConverter.GetBytes(44u), 0, stale, 8, 4);
        waiting.Deliver(stale);
        Check(waitingStats.characterWrites.Count == 0 && waiting.sent.Count == 2, "wrong-binding-never-consumes-convict-character");

        host.Activate(hostStats); host.AddPeer(7, 4, 107u, 0f, true); host.ClearSent();
        UnityEngine.Time.unscaledTime = 0.36f; host.Tick();
        Check(host.sent.Count == 12 && host.destinations.All(target => target.id >= 1 && target.id <= 3),
            "four-facts-retry-to-original-audience-not-late-joiner");
        host.Ack(EtgMultiplayerPlugin.AckPacket(1u, 6), 1, 101u);
        host.Ack(EtgMultiplayerPlugin.AckPacket(1u, 6), 1, 101u); host.ClearSent();
        UnityEngine.Time.unscaledTime = 0.8f; host.Tick();
        Check(host.sent.Count(packet => packet[5] == 6) == 2 && host.Pending() == 4,
            "duplicate-ack-retires-only-its-character-recipient");
        host.Ack(EtgMultiplayerPlugin.AckPacket(1u, 6), 2, 102u);
        host.Ack(EtgMultiplayerPlugin.AckPacket(1u, 6), 3, 103u);
        Check(host.Pending() == 3, "character-acks-do-not-retire-stat-or-two-world-events");
        host.Rebind(1, 201u); host.RemovePeer(2); host.RemovePeer(3); host.ClearSent();
        UnityEngine.Time.unscaledTime = 1.2f; host.Tick();
        Check(host.Pending() == 0 && host.sent.Count == 0, "rebound-or-left-audience-does-not-inherit-old-story");

        EtgMultiplayerPlugin noSession = new EtgMultiplayerPlugin();
        GameStatsManager noSessionStats = new GameStatsManager { sessionActive = false, pasts = 8f };
        noSession.Activate(noSessionStats); noSession.AddPeer(1, 1, 101u, 0f, true);
        new ConvictPastController().HandleBossKilled().MoveNext();
        Check(noSessionStats.metaCalls == 1 && noSessionStats.pastWrites == 0 && noSessionStats.pasts == 8f
            && noSession.sent.Count == 2 && noSession.sent.All(packet => packet[5] != 5),
            "host-no-session-original-return-does-not-publish-invented-stat");
        EtgMultiplayerPlugin offline = new EtgMultiplayerPlugin();
        GameStatsManager offlineStats = new GameStatsManager();
        offline.Started(false); offline.Activate(offlineStats);
        ConvictPastController offlineController = new ConvictPastController(); offlineController.OnBossKilled();
        Check(offlineController.originalEntry && offlineStats.characterWrites.Count == 1 && offlineStats.pasts == 1f
            && offline.sent.Count == 0, "offline-original-entry-and-ledgers-unchanged");

        EtgMultiplayerPlugin pilotHost = new EtgMultiplayerPlugin();
        GameStatsManager pilotStats = new GameStatsManager(); pilotHost.Activate(pilotStats);
        pilotHost.AddPeer(1, 1, 101u, 0f, true); new PilotStoryStandIn().Ending().MoveNext();
        Check(pilotHost.sent.Count == 3 && pilotHost.sent.Select(packet => packet[5]).SequenceEqual(new byte[] { 4, 0, 5 }),
            "shared-source-still-keeps-pilot-kind-four-not-convict-six");
        EtgMultiplayerPlugin pilotClient = new EtgMultiplayerPlugin();
        GameStatsManager pilotClientStats = new GameStatsManager { sessionCharacter = PlayableCharacters.Convict };
        pilotClient.Client(101u); pilotClient.Activate(pilotClientStats);
        foreach (byte[] packet in pilotHost.sent) pilotClient.Deliver(packet);
        Check(pilotClientStats.characterFlags.ContainsKey(PlayableCharacters.Pilot)
            && !pilotClientStats.characterFlags.ContainsKey(PlayableCharacters.Convict) && pilotClientStats.pasts == 1f,
            "shared-consumer-preserves-pilot-fixed-role-after-new-convict-kind");

        byte[] validRole = EtgMultiplayerPlugin.Event(55u, 101u, (GungeonFlags)1000); validRole[5] = 6;
        Check(EtgMultiplayerPlugin.Valid(validRole) && EtgMultiplayerPlugin.Valid(EtgMultiplayerPlugin.AckPacket(55u, 6)),
            "new-convict-kind-and-ack-use-current-union");
        Check(new[] { 0, 25, 50, 1001, 1100, 18001, 18002 }.All(value => {
            byte[] packet = (byte[])validRole.Clone(); Array.Copy(BitConverter.GetBytes(value), 0, packet, 16, 4);
            return !EtgMultiplayerPlugin.Valid(packet);
        }), "convict-role-kind-only-accepts-original1000");
        Check(Enumerable.Range(11, 245).All(kind => {
            byte[] packet = (byte[])validRole.Clone(); packet[5] = (byte)kind;
            return !EtgMultiplayerPlugin.Valid(packet) && !EtgMultiplayerPlugin.Valid(EtgMultiplayerPlugin.AckPacket(55u, (byte)kind));
        }), "all-higher-event-and-ack-kinds-rejected");
        Check(new byte[] { 154, 219, 221, 223, 224, 225, 226, 227, 228 }.All(revision => {
            byte[] packet = (byte[])validRole.Clone(); packet[7] = revision; return !EtgMultiplayerPlugin.Valid(packet);
        }), "parent-and-other-candidates-cannot-mix-with278");
        Check(Enumerable.Range(0, 20).All(length => !EtgMultiplayerPlugin.Valid(validRole.Take(length).ToArray()))
            && !EtgMultiplayerPlugin.Valid(validRole.Concat(new byte[] { 0 }).ToArray()), "role-packet-retains-exact-original-length");
        Check(WireProtocol.Revision == 255 && WireProtocol.CompatibilityRevision == 281 && WireProtocol.ScopeOf(0xE9) == WireProtocol.ScopeRun
            && WireProtocol.ScopeOf(0xEA) == WireProtocol.ScopeRun, "six-kinds-keep-run-envelope-scope");
        TransportOpcodePolicy policy;
        Check(EtgMultiplayerTransportPolicy.TryGet(0xE9, out policy) && policy.Channel == ChannelId.Event
            && policy.Delivery == DeliveryKind.ReliableNoNagle, "convict-reuses-original-reliable-event-policy");
        Console.WriteLine("CONVICT_PAST_PROGRESS order=" + order + " checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
