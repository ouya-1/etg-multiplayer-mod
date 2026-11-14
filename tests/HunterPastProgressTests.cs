using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using EtgMultiplayer;
using HarmonyLib;

public sealed class GuidePastController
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
        GameStatsManager.Instance.SetCharacterSpecificFlag(PlayableCharacters.Guide, CharacterSpecificGungeonFlags.KILLED_PAST, true);
        GameStatsManager.Instance.RegisterStatChange(TrackedStats.TIMES_KILLED_PAST, 1f);
        GameStatsManager.Instance.SetFlag(GungeonFlags.BOSSKILLED_GUIDE_PAST, true);
        yield return "conversation";
        yield return "credits";
    }
}

public sealed class HunterPriorStoryStandIn
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void CompletePilot()
    {
        GameStatsManager.Instance.SetCharacterSpecificFlag(PlayableCharacters.Pilot, CharacterSpecificGungeonFlags.KILLED_PAST, true);
        GameStatsManager.Instance.SetFlag(GungeonFlags.BOSSKILLED_ROGUE_PAST, true);
        GameStatsManager.Instance.RegisterStatChange(TrackedStats.TIMES_KILLED_PAST, 1f);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public void CompleteConvict()
    {
        GameStatsManager.Instance.SetCharacterSpecificFlag(PlayableCharacters.Convict, CharacterSpecificGungeonFlags.KILLED_PAST, true);
        GameStatsManager.Instance.SetFlag(GungeonFlags.BOSSKILLED_CONVICT_PAST, true);
        GameStatsManager.Instance.RegisterStatChange(TrackedStats.TIMES_KILLED_PAST, 1f);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public void CompleteMarine()
    {
        GameStatsManager.Instance.SetCharacterSpecificFlag(PlayableCharacters.Soldier, CharacterSpecificGungeonFlags.KILLED_PAST, true);
        GameStatsManager.Instance.RegisterStatChange(TrackedStats.TIMES_KILLED_PAST, 1f);
        GameStatsManager.Instance.SetFlag(GungeonFlags.BOSSKILLED_SOLDIER_PAST, true);
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private object guideEndingReplay;
        private int guideEndingMoveNextDepth;
        private long guideEndingRefusals, guideEndingAuthorityWritesBlocked;
        private void LogBoth(string message) { }
        public void BeginGuideLease() { guideEndingReplay = new object(); }
        public long BlockedGuideWrites() { return guideEndingAuthorityWritesBlocked; }
        public bool AdvanceGuideStandIn(IEnumerator routine)
        {
            guideEndingMoveNextDepth = 1;
            try { return routine.MoveNext(); }
            finally { guideEndingMoveNextDepth = 0; }
        }
    }
}

internal static class HunterPastProgressTests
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
        MethodInfo role = typeof(GameStatsManager).GetMethod("SetCharacterSpecificFlag",
            new[] { typeof(PlayableCharacters), typeof(CharacterSpecificGungeonFlags), typeof(bool) });
        MethodInfo stat = typeof(GameStatsManager).GetMethod("RegisterStatChange", new[] { typeof(TrackedStats), typeof(float) });
        MethodInfo sessionRole = typeof(GameStatsManager).GetMethod("SetCharacterSpecificFlag",
            new[] { typeof(CharacterSpecificGungeonFlags), typeof(bool) });
        MethodInfo integerStat = typeof(GameStatsManager).GetMethod("RegisterStatChange", new[] { typeof(TrackedStats), typeof(int) });
        CodeInstruction[] calls = { new CodeInstruction(OpCodes.Callvirt, role), new CodeInstruction(OpCodes.Callvirt, stat),
            new CodeInstruction(OpCodes.Callvirt, world), new CodeInstruction(OpCodes.Callvirt, sessionRole),
            new CodeInstruction(OpCodes.Callvirt, integerStat) };
        CodeInstruction[] rewritten = (order == "story-first"
            ? EtgMultiplayerPlugin.BossFlagProgressTranspiler(EtgMultiplayerPlugin.StoryPastProgressTranspiler(calls))
            : EtgMultiplayerPlugin.StoryPastProgressTranspiler(EtgMultiplayerPlugin.BossFlagProgressTranspiler(calls))).ToArray();
        Check(rewritten[0].Calls(typeof(EtgMultiplayerPlugin).GetMethod("SetStoryPastFlag"))
            && rewritten[1].Calls(typeof(EtgMultiplayerPlugin).GetMethod("RegisterStoryPastStat"))
            && rewritten[2].Calls(typeof(EtgMultiplayerPlugin).GetMethod("SetSharedBossFlag")),
            "guide-role-stat-world-retain-distinct-same-stack-wrappers");
        Check(rewritten[3].Calls(sessionRole) && rewritten[4].Calls(integerStat),
            "guide-matcher-does-not-steal-two-parameter-role-or-integer-stat");
        Harmony harmony = new Harmony("etgm.681.hunter." + order);
        string firstTranspiler = order == "story-first" ? "StoryPastProgressTranspiler" : "BossFlagProgressTranspiler";
        string secondTranspiler = order == "story-first" ? "BossFlagProgressTranspiler" : "StoryPastProgressTranspiler";
        MethodInfo move = AccessTools.EnumeratorMoveNext(typeof(GuidePastController).GetMethod("HandleBossKilled"));
        harmony.Patch(move, transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), firstTranspiler) { priority = Priority.First });
        harmony.Patch(move, transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), secondTranspiler) { priority = Priority.Last });
        harmony.Patch(typeof(GuidePastController).GetMethod("OnBossKilled"),
            prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "GuideClientEndingPrefix"));
        harmony.Patch(world, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "GuideClientFlagWritePrefix"));
        harmony.Patch(role, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "GuideClientCharacterFlagWritePrefix"));
        harmony.Patch(stat, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "GuideClientStatWritePrefix"));
        harmony.Patch(typeof(FakeActor).GetMethod("Rewards"),
            transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BossFlagProgressTranspiler"));
        foreach (string method in new[] { "CompletePilot", "CompleteConvict", "CompleteMarine" })
        {
            harmony.Patch(typeof(HunterPriorStoryStandIn).GetMethod(method),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), firstTranspiler) { priority = Priority.First });
            harmony.Patch(typeof(HunterPriorStoryStandIn).GetMethod(method),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), secondTranspiler) { priority = Priority.Last });
        }
        Check(Harmony.GetPatchInfo(move).Transpilers.Count == 2
            && Harmony.GetPatchInfo(role).Prefixes.Count == 1 && Harmony.GetPatchInfo(stat).Prefixes.Count == 1,
            "real-harmony-composes-guide-source-and-existing-three-writer-prefixes");

        UnityEngine.Time.unscaledTime = 0f;
        EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
        GameStatsManager hostStats = new GameStatsManager { sessionCharacter = PlayableCharacters.Guide, pasts = 5f, meta = 10f };
        host.Activate(hostStats);
        host.AddPeer(1, 1, 101u, 0f, true);
        host.AddPeer(2, 2, 102u, 0f, true);
        host.AddPeer(3, 3, 103u, 0f, true);
        host.AddPeer(4, 0, 104u, 0f, true);
        host.AddPeer(5, 4, 105u, 8f, true);
        host.AddPeer(6, 4, 106u, 0f, false);
        FakeActor actor = new FakeActor { flag = GungeonFlags.BOSSKILLED_GUIDE_PAST };
        actor.Rewards(hostStats); actor.Rewards(hostStats);
        Check(hostStats.writes.Count == 1 && hostStats.characterWrites.Count == 0 && hostStats.pastWrites == 0
            && host.sent.Count == 3 && host.sent.All(packet => packet[5] == 0),
            "actor-original-world-does-not-invent-guide-role-or-past-stat");
        IEnumerator flow = new GuidePastController().HandleBossKilled();
        Check(host.sent.Count == 3 && hostStats.characterWrites.Count == 0, "guide-factory-is-not-ledger-completion");
        Check(flow.MoveNext() && (string)flow.Current == "conversation", "guide-writers-precede-first-native-yield");
        Check(hostStats.characterWrites.Count == 1 && hostStats.characterWrites[0].character == PlayableCharacters.Guide
            && hostStats.characterWrites[0].flag == CharacterSpecificGungeonFlags.KILLED_PAST,
            "host-original-role-is-fixed-guide1000");
        Check(hostStats.pasts == 6f && hostStats.pastWrites == 1 && hostStats.meta == 10f
            && hostStats.writes.SequenceEqual(new[] { GungeonFlags.BOSSKILLED_GUIDE_PAST, GungeonFlags.BOSSKILLED_GUIDE_PAST }),
            "host-two-original-world-writes-and-one-past-increment-remain-separate");
        Check(hostStats.eventsAtCharacterWrite.SequenceEqual(new[] { 3 })
            && hostStats.eventsAtMetaWrite.SequenceEqual(new[] { 6 })
            && host.writesAtSend.SequenceEqual(new[] { 1, 1, 1, 1, 1, 1, 1, 1, 1, 2, 2, 2 }),
            "each-guide-fact-follows-its-own-original-writer");
        Check(host.sent.Count == 12 && host.destinations.All(target => target.id >= 1 && target.id <= 3),
            "four-facts-have-three-event-time-live-recipients");
        byte[][] firstPackets = host.sent.Where(packet => BitConverter.ToUInt32(packet, 12) == 101u).ToArray();
        Check(firstPackets.Length == 4 && firstPackets.Select(packet => packet[5]).SequenceEqual(new byte[] { 0, 8, 5, 0 })
            && firstPackets.Select(packet => BitConverter.ToInt32(packet, 16)).SequenceEqual(new[] { 18004, 1000, 50, 18004 })
            && firstPackets.Select(packet => BitConverter.ToUInt32(packet, 8)).SequenceEqual(new uint[] { 1u, 2u, 3u, 4u }),
            "actor-and-guide-facts-keep-original-kind-value-and-event-order");
        Check(firstPackets.Length == 4, "four-facts-exist-for-client-consumption");
        if (firstPackets.Length != 4) return 1;
        Check(firstPackets.All(packet => packet.Length == 20 && packet[7] == 255 && EtgMultiplayerPlugin.Valid(packet)),
            "guide-facts-use-current-e9-layout");
        Check(flow.MoveNext() && (string)flow.Current == "credits" && !flow.MoveNext()
            && hostStats.pastWrites == 1 && host.sent.Count == 12, "later-guide-show-does-not-add-ledger-facts");

        EtgMultiplayerPlugin client = new EtgMultiplayerPlugin();
        GameStatsManager clientStats = new GameStatsManager { sessionCharacter = PlayableCharacters.Robot,
            pasts = 2f, meta = 8f, alternateCostume = true, temporaryEevee = true };
        client.Client(101u); client.Activate(clientStats);
        clientStats.SetCharacterSpecificFlag(PlayableCharacters.Convict, CharacterSpecificGungeonFlags.KILLED_PAST, true);
        clientStats.characterWrites.Clear(); clientStats.writes.Clear(); clientStats.flags.Clear(); clientStats.achievements = 0;
        client.BeginGuideLease();
        GuidePastController clientController = new GuidePastController(); clientController.OnBossKilled();
        Check(!clientController.originalEntry && clientStats.characterWrites.Count == 0,
            "existing-guide-entry-prefix-rejects-local-client-director");
        IEnumerator replay = clientController.HandleBossKilled();
        Check(client.AdvanceGuideStandIn(replay) && (string)replay.Current == "conversation", "guide-replay-still-reaches-authored-first-yield");
        Check(client.BlockedGuideWrites() == 3 && clientStats.characterWrites.Count == 0 && clientStats.writes.Count == 0
            && clientStats.pastWrites == 0 && client.sent.Count == 0, "exact-guide-prefixes-still-block-three-local-writers-and-no-publish");
        foreach (byte[] packet in firstPackets) client.Deliver(packet);
        Check(clientStats.characterFlags.ContainsKey(PlayableCharacters.Guide), "network-consumer-produces-guide-record");
        if (!clientStats.characterFlags.ContainsKey(PlayableCharacters.Guide)) return 1;
        Check(clientStats.characterWrites.Count == 1 && clientStats.characterWrites[0].character == PlayableCharacters.Guide
            && !clientStats.characterFlags.ContainsKey(PlayableCharacters.Robot)
            && clientStats.characterFlags[PlayableCharacters.Convict].Contains(CharacterSpecificGungeonFlags.KILLED_PAST),
            "lease-alive-consumer-keeps-fixed-guide-and-personal-old-history");
        Check(clientStats.characterFlags[PlayableCharacters.Guide].Contains(CharacterSpecificGungeonFlags.KILLED_PAST_ALTERNATE_COSTUME)
            && clientStats.flags.Contains(GungeonFlags.FLAG_EEVEE_UNLOCKED)
            && clientStats.flags.Contains(GungeonFlags.ITEMSPECIFIC_ALTERNATE_GUNS_UNLOCKED),
            "guide-writer-uses-own-costume-and-temporary-eevee");
        Check(clientStats.writes.SequenceEqual(new[] { GungeonFlags.BOSSKILLED_GUIDE_PAST, GungeonFlags.FLAG_EEVEE_UNLOCKED,
            GungeonFlags.ITEMSPECIFIC_ALTERNATE_GUNS_UNLOCKED, GungeonFlags.BOSSKILLED_GUIDE_PAST }) && clientStats.achievements == 4,
            "each-original-world-event-applies-once-without-old-true-suppression");
        Check(clientStats.pasts == 3f && clientStats.pastWrites == 1 && clientStats.meta == 8f
            && client.Applied() == 4 && client.sent.Count == 4, "guide-four-facts-do-not-double-past-stat");
        foreach (byte[] packet in firstPackets.Reverse()) client.Deliver(packet);
        Check(clientStats.characterWrites.Count == 1 && clientStats.writes.Count == 4 && clientStats.pastWrites == 1
            && client.sent.Count == 8 && client.sent.All(packet => packet.Length == 12 && packet[4] == 0xEA),
            "duplicates-repeat-acks-only-not-local-side-effects");
        Check(client.AdvanceGuideStandIn(replay) && (string)replay.Current == "credits"
            && !client.AdvanceGuideStandIn(replay) && client.BlockedGuideWrites() == 3,
            "guide-replay-finishes-with-three-original-blocks-preserved");

        EtgMultiplayerPlugin secondClient = new EtgMultiplayerPlugin();
        GameStatsManager secondStats = new GameStatsManager { sessionCharacter = PlayableCharacters.Pilot, pasts = 11f };
        secondClient.Client(102u); secondClient.Activate(secondStats);
        foreach (byte[] packet in host.sent.Where(packet => BitConverter.ToUInt32(packet, 12) == 102u)) secondClient.Deliver(packet);
        Check(secondStats.characterFlags.ContainsKey(PlayableCharacters.Guide)
            && !secondStats.characterFlags[PlayableCharacters.Guide].Contains(CharacterSpecificGungeonFlags.KILLED_PAST_ALTERNATE_COSTUME)
            && !secondStats.flags.Contains(GungeonFlags.FLAG_EEVEE_UNLOCKED) && secondStats.pasts == 12f,
            "other-account-does-not-copy-first-account-costume-or-eevee");
        byte[] statPacket = firstPackets.Single(packet => packet[5] == 5);
        EtgMultiplayerPlugin waiting = new EtgMultiplayerPlugin();
        GameStatsManager waitingStats = new GameStatsManager { sessionActive = false, pasts = 4f };
        waiting.Client(101u); waiting.Activate(waitingStats); waiting.Deliver(statPacket);
        Check(waitingStats.metaCalls == 0 && waiting.Applied() == 0 && waiting.sent.Count == 0,
            "no-session-client-does-not-consume-or-ack-unwritten-stat");
        waitingStats.sessionActive = true; waiting.Deliver(statPacket);
        Check(waitingStats.pasts == 5f && waitingStats.pastWrites == 1 && waiting.sent.Count == 1,
            "existing-retry-applies-past-after-local-session-ready");
        waitingStats.sessionActive = false; waiting.Deliver(statPacket);
        Check(waitingStats.pastWrites == 1 && waiting.sent.Count == 2, "applied-stat-acks-after-session-ended");
        waiting.Client(999u);
        byte[] stale = (byte[])firstPackets[1].Clone(); Array.Copy(BitConverter.GetBytes(35u), 0, stale, 8, 4);
        waiting.Deliver(stale);
        Check(waitingStats.characterWrites.Count == 0 && waiting.sent.Count == 2, "wrong-binding-does-not-award-guide-role");

        host.Activate(hostStats); host.AddPeer(7, 4, 107u, 0f, true); host.ClearSent();
        UnityEngine.Time.unscaledTime = 0.36f; host.Tick();
        Check(host.sent.Count == 12 && host.destinations.All(target => target.id >= 1 && target.id <= 3),
            "retry-keeps-original-audience-not-late-joiner");
        host.Ack(EtgMultiplayerPlugin.AckPacket(2u, 8), 1, 101u);
        host.Ack(EtgMultiplayerPlugin.AckPacket(2u, 8), 1, 101u); host.ClearSent();
        UnityEngine.Time.unscaledTime = 0.8f; host.Tick();
        Check(host.sent.Count(packet => packet[5] == 8) == 2 && host.Pending() == 4,
            "duplicate-guide-ack-retires-only-matching-recipient");
        host.Ack(EtgMultiplayerPlugin.AckPacket(2u, 8), 2, 102u);
        host.Ack(EtgMultiplayerPlugin.AckPacket(2u, 8), 3, 103u);
        Check(host.Pending() == 3, "guide-acks-do-not-retire-two-world-events-or-stat");
        host.Rebind(1, 201u); host.RemovePeer(2); host.RemovePeer(3); host.ClearSent();
        UnityEngine.Time.unscaledTime = 1.2f; host.Tick();
        Check(host.Pending() == 0 && host.sent.Count == 0, "departed-and-rebound-peers-do-not-inherit-old-guide-facts");

        EtgMultiplayerPlugin noSession = new EtgMultiplayerPlugin();
        GameStatsManager noSessionStats = new GameStatsManager { sessionActive = false, pasts = 9f };
        noSession.Activate(noSessionStats); noSession.AddPeer(1, 1, 101u, 0f, true);
        new GuidePastController().HandleBossKilled().MoveNext();
        Check(noSessionStats.metaCalls == 1 && noSessionStats.pastWrites == 0 && noSessionStats.pasts == 9f
            && noSession.sent.Count == 2 && noSession.sent.All(packet => packet[5] != 5),
            "host-original-no-session-return-does-not-publish-invented-increment");
        EtgMultiplayerPlugin offline = new EtgMultiplayerPlugin();
        GameStatsManager offlineStats = new GameStatsManager(); offline.Started(false); offline.Activate(offlineStats);
        GuidePastController offlineController = new GuidePastController(); offlineController.OnBossKilled();
        Check(offlineController.originalEntry && offlineStats.characterWrites.Count == 1 && offlineStats.pasts == 1f
            && offline.sent.Count == 0, "offline-original-guide-entry-and-ledgers-stay-native");

        EtgMultiplayerPlugin priorHost = new EtgMultiplayerPlugin();
        GameStatsManager priorStats = new GameStatsManager(); priorHost.Activate(priorStats);
        priorHost.AddPeer(1, 1, 101u, 0f, true);
        HunterPriorStoryStandIn prior = new HunterPriorStoryStandIn();
        prior.CompletePilot(); prior.CompleteConvict(); prior.CompleteMarine();
        Check(priorHost.sent.Select(packet => packet[5]).SequenceEqual(new byte[] { 4, 0, 5, 6, 0, 5, 7, 5, 0 }),
            "guide-source-does-not-remap-three-prior-story-kinds");
        EtgMultiplayerPlugin priorClient = new EtgMultiplayerPlugin();
        GameStatsManager priorClientStats = new GameStatsManager { sessionCharacter = PlayableCharacters.Guide };
        priorClient.Client(101u); priorClient.Activate(priorClientStats);
        foreach (byte[] packet in priorHost.sent) priorClient.Deliver(packet);
        Check(priorClientStats.characterFlags.ContainsKey(PlayableCharacters.Pilot)
            && priorClientStats.characterFlags.ContainsKey(PlayableCharacters.Convict)
            && priorClientStats.characterFlags.ContainsKey(PlayableCharacters.Soldier)
            && !priorClientStats.characterFlags.ContainsKey(PlayableCharacters.Guide) && priorClientStats.pasts == 3f,
            "prior-story-consumers-keep-their-fixed-roles-not-guide");

        byte[] validRole = EtgMultiplayerPlugin.Event(60u, 101u, (GungeonFlags)1000); validRole[5] = 8;
        Check(EtgMultiplayerPlugin.Valid(validRole) && EtgMultiplayerPlugin.Valid(EtgMultiplayerPlugin.AckPacket(60u, 8)),
            "guide-role-kind-and-ack-valid-in-existing-union");
        Check(new[] { 0, 25, 50, 1001, 1100, 18003, 18004 }.All(value => {
            byte[] packet = (byte[])validRole.Clone(); Array.Copy(BitConverter.GetBytes(value), 0, packet, 16, 4);
            return !EtgMultiplayerPlugin.Valid(packet);
        }), "guide-role-kind-only-accepts-original1000");
        Check(Enumerable.Range(11, 245).All(kind => {
            byte[] packet = (byte[])validRole.Clone(); packet[5] = (byte)kind;
            return !EtgMultiplayerPlugin.Valid(packet) && !EtgMultiplayerPlugin.Valid(EtgMultiplayerPlugin.AckPacket(60u, (byte)kind));
        }), "higher-event-and-ack-kinds-rejected");
        Check(new byte[] { 155, 221, 222, 223, 224, 225, 226, 227, 228, 229, 230 }.All(revision => {
            byte[] packet = (byte[])validRole.Clone(); packet[7] = revision; return !EtgMultiplayerPlugin.Valid(packet);
        }), "parent-and-other-candidates-do-not-mix-with278");
        Check(Enumerable.Range(0, 20).All(length => !EtgMultiplayerPlugin.Valid(validRole.Take(length).ToArray()))
            && !EtgMultiplayerPlugin.Valid(validRole.Concat(new byte[] { 0 }).ToArray()), "guide-event-keeps-exact-length");
        Check(WireProtocol.Revision == 255 && WireProtocol.CompatibilityRevision == 281 && WireProtocol.ScopeOf(0xE9) == WireProtocol.ScopeRun
            && WireProtocol.ScopeOf(0xEA) == WireProtocol.ScopeRun, "eight-kinds-keep-run-scope");
        TransportOpcodePolicy policy;
        Check(EtgMultiplayerTransportPolicy.TryGet(0xE9, out policy) && policy.Channel == ChannelId.Event
            && policy.Delivery == DeliveryKind.ReliableNoNagle, "guide-uses-existing-reliable-event-policy");
        Console.WriteLine("HUNTER_PAST_PROGRESS order=" + order + " checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
