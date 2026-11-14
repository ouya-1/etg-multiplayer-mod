using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using EtgMultiplayer;
using HarmonyLib;

public sealed class PastLabMarineController
{
    public bool inCombat = true;
    public int endingSteps;
    public IEnumerator ending;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public void OnBossKilled()
    {
        inCombat = false;
        GameStatsManager.Instance.SetCharacterSpecificFlag(PlayableCharacters.Soldier, CharacterSpecificGungeonFlags.KILLED_PAST, true);
        GameStatsManager.Instance.RegisterStatChange(TrackedStats.TIMES_KILLED_PAST, 1f);
        GameStatsManager.Instance.SetFlag(GungeonFlags.BOSSKILLED_SOLDIER_PAST, true);
        ending = HandleBossKilled();
    }

    public IEnumerator HandleBossKilled()
    {
        endingSteps++;
        yield return "laboratory";
        endingSteps++;
        yield return "credits";
    }
}

public sealed class PriorStoryStandIn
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
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private bool pastSceneApplyingControl;
    }
}

internal static class MarinePastProgressTests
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
            "marine-role-stat-world-order-keeps-distinct-wrappers");
        Check(rewritten[3].Calls(sessionRole) && rewritten[4].Calls(integerStat),
            "matcher-does-not-steal-session-role-or-integer-stat");
        Harmony harmony = new Harmony("etgm.680.marine." + order);
        string firstTranspiler = order == "story-first" ? "StoryPastProgressTranspiler" : "BossFlagProgressTranspiler";
        string secondTranspiler = order == "story-first" ? "BossFlagProgressTranspiler" : "StoryPastProgressTranspiler";
        MethodInfo entry = typeof(PastLabMarineController).GetMethod("OnBossKilled");
        harmony.Patch(entry, transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), firstTranspiler) { priority = Priority.First });
        harmony.Patch(entry, transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), secondTranspiler) { priority = Priority.Last });
        harmony.Patch(entry, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PastSceneClientDirectorPrefix"));
        harmony.Patch(typeof(FakeActor).GetMethod("Rewards"),
            transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BossFlagProgressTranspiler"));
        foreach (string method in new[] { "CompletePilot", "CompleteConvict" })
        {
            harmony.Patch(typeof(PriorStoryStandIn).GetMethod(method),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), firstTranspiler) { priority = Priority.First });
            harmony.Patch(typeof(PriorStoryStandIn).GetMethod(method),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), secondTranspiler) { priority = Priority.Last });
        }
        Check(entry.ReturnType == typeof(void) && Harmony.GetPatchInfo(entry).Transpilers.Count == 2
            && Harmony.GetPatchInfo(entry).Prefixes.Count == 1
            && Harmony.GetPatchInfo(AccessTools.EnumeratorMoveNext(typeof(PastLabMarineController).GetMethod("HandleBossKilled"))) == null,
            "real-harmony-patches-ordinary-entry-not-ending-iterator");

        EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
        GameStatsManager hostStats = new GameStatsManager { sessionCharacter = PlayableCharacters.Soldier, pasts = 5f, meta = 10f };
        host.Activate(hostStats);
        host.AddPeer(1, 1, 101u, 0f, true);
        host.AddPeer(2, 2, 102u, 0f, true);
        host.AddPeer(3, 3, 103u, 0f, true);
        host.AddPeer(4, 0, 104u, 0f, true);
        host.AddPeer(5, 4, 105u, 8f, true);
        host.AddPeer(6, 4, 106u, 0f, false);
        FakeActor actor = new FakeActor { flag = GungeonFlags.BOSSKILLED_SOLDIER_PAST };
        actor.Rewards(hostStats); actor.Rewards(hostStats);
        Check(hostStats.writes.Count == 1 && hostStats.characterWrites.Count == 0 && hostStats.pastWrites == 0
            && host.sent.Count == 3 && host.sent.All(packet => packet[5] == 0),
            "actor-original-world-source-does-not-invent-story-role-or-past-count");
        PastLabMarineController director = new PastLabMarineController();
        director.OnBossKilled();
        Check(!director.inCombat && director.ending != null && director.endingSteps == 0,
            "ordinary-entry-writes-before-ending-iterator-starts");
        Check(hostStats.characterWrites.Count == 1 && hostStats.characterWrites[0].character == PlayableCharacters.Soldier
            && hostStats.characterWrites[0].flag == CharacterSpecificGungeonFlags.KILLED_PAST,
            "host-original-role-is-fixed-soldier1000");
        Check(hostStats.pasts == 6f && hostStats.pastWrites == 1 && hostStats.meta == 10f
            && hostStats.writes.SequenceEqual(new[] { GungeonFlags.BOSSKILLED_SOLDIER_PAST, GungeonFlags.BOSSKILLED_SOLDIER_PAST }),
            "host-original-two-world-writes-and-one-past-stat-remain-separate");
        Check(hostStats.eventsAtCharacterWrite.SequenceEqual(new[] { 3 })
            && hostStats.eventsAtMetaWrite.SequenceEqual(new[] { 6 })
            && host.writesAtSend.SequenceEqual(new[] { 1, 1, 1, 1, 1, 1, 1, 1, 1, 2, 2, 2 }),
            "ordinary-source-facts-follow-their-own-original-writer-order");
        Check(host.sent.Count == 12 && host.destinations.All(target => target.id >= 1 && target.id <= 3),
            "four-facts-have-three-fixed-live-recipients");
        byte[][] firstPackets = host.sent.Where(packet => BitConverter.ToUInt32(packet, 12) == 101u).ToArray();
        Check(firstPackets.Length == 4 && firstPackets.Select(packet => packet[5]).SequenceEqual(new byte[] { 0, 7, 5, 0 })
            && firstPackets.Select(packet => BitConverter.ToInt32(packet, 16)).SequenceEqual(new[] { 18003, 1000, 50, 18003 })
            && firstPackets.Select(packet => BitConverter.ToUInt32(packet, 8)).SequenceEqual(new uint[] { 1u, 2u, 3u, 4u }),
            "actor-plus-marine-entry-have-original-kind-value-and-event-sequence");
        Check(firstPackets.Length == 4, "four-source-facts-exist-for-client-consumption");
        if (firstPackets.Length != 4) return 1;
        Check(firstPackets.All(packet => packet.Length == 20 && packet[7] == 255 && EtgMultiplayerPlugin.Valid(packet)),
            "marine-facts-use-current-e9-union-without-new-layout");
        Check(director.ending.MoveNext() && director.ending.MoveNext() && !director.ending.MoveNext()
            && director.endingSteps == 2 && hostStats.pastWrites == 1 && host.sent.Count == 12,
            "ending-iterator-does-not-become-another-ledger-producer");

        EtgMultiplayerPlugin client = new EtgMultiplayerPlugin();
        GameStatsManager clientStats = new GameStatsManager { sessionCharacter = PlayableCharacters.Robot,
            pasts = 2f, meta = 8f, alternateCostume = true, temporaryEevee = true };
        client.Client(101u); client.Activate(clientStats);
        clientStats.SetCharacterSpecificFlag(PlayableCharacters.Guide, CharacterSpecificGungeonFlags.KILLED_PAST, true);
        clientStats.characterWrites.Clear(); clientStats.writes.Clear(); clientStats.flags.Clear(); clientStats.achievements = 0;
        PastLabMarineController clientDirector = new PastLabMarineController(); clientDirector.OnBossKilled();
        Check(clientDirector.inCombat && clientDirector.ending == null && clientStats.characterWrites.Count == 0
            && clientStats.pastWrites == 0 && clientStats.writes.Count == 0 && client.sent.Count == 0,
            "exact-existing-client-prefix-blocks-entire-ordinary-director-entry");
        foreach (byte[] packet in firstPackets) client.Deliver(packet);
        Check(clientStats.characterFlags.ContainsKey(PlayableCharacters.Soldier), "network-consumer-produces-soldier-record");
        if (!clientStats.characterFlags.ContainsKey(PlayableCharacters.Soldier)) return 1;
        Check(clientStats.characterWrites.Count == 1 && clientStats.characterWrites[0].character == PlayableCharacters.Soldier
            && !clientStats.characterFlags.ContainsKey(PlayableCharacters.Robot)
            && clientStats.characterFlags[PlayableCharacters.Guide].Contains(CharacterSpecificGungeonFlags.KILLED_PAST),
            "client-fixed-soldier-does-not-overwrite-current-role-or-old-history");
        Check(clientStats.characterFlags[PlayableCharacters.Soldier].Contains(CharacterSpecificGungeonFlags.KILLED_PAST_ALTERNATE_COSTUME)
            && clientStats.flags.Contains(GungeonFlags.FLAG_EEVEE_UNLOCKED)
            && clientStats.flags.Contains(GungeonFlags.ITEMSPECIFIC_ALTERNATE_GUNS_UNLOCKED),
            "client-original-gsm-standin-uses-own-costume-and-eevee");
        Check(clientStats.writes.SequenceEqual(new[] { GungeonFlags.BOSSKILLED_SOLDIER_PAST, GungeonFlags.FLAG_EEVEE_UNLOCKED,
            GungeonFlags.ITEMSPECIFIC_ALTERNATE_GUNS_UNLOCKED, GungeonFlags.BOSSKILLED_SOLDIER_PAST })
            && clientStats.achievements == 4, "both-original-world-events-apply-once-even-when-flag-already-true");
        Check(clientStats.pasts == 3f && clientStats.pastWrites == 1 && clientStats.meta == 8f
            && client.Applied() == 4 && client.sent.Count == 4, "client-four-facts-do-not-double-past-stat");
        foreach (byte[] packet in firstPackets.Reverse()) client.Deliver(packet);
        Check(clientStats.characterWrites.Count == 1 && clientStats.writes.Count == 4 && clientStats.pastWrites == 1
            && client.sent.Count == 8 && client.sent.All(packet => packet.Length == 12 && packet[4] == 0xEA),
            "duplicates-repeat-acks-only-not-personal-side-effects");
        clientDirector.OnBossKilled();
        Check(clientDirector.inCombat && clientStats.characterWrites.Count == 1 && clientStats.pastWrites == 1,
            "later-client-local-director-cannot-add-another-native-writer");

        EtgMultiplayerPlugin second = new EtgMultiplayerPlugin();
        GameStatsManager secondStats = new GameStatsManager { sessionCharacter = PlayableCharacters.Convict, pasts = 11f };
        second.Client(102u); second.Activate(secondStats);
        foreach (byte[] packet in host.sent.Where(packet => BitConverter.ToUInt32(packet, 12) == 102u)) second.Deliver(packet);
        Check(secondStats.characterFlags.ContainsKey(PlayableCharacters.Soldier)
            && !secondStats.characterFlags[PlayableCharacters.Soldier].Contains(CharacterSpecificGungeonFlags.KILLED_PAST_ALTERNATE_COSTUME)
            && !secondStats.flags.Contains(GungeonFlags.FLAG_EEVEE_UNLOCKED) && secondStats.pasts == 12f,
            "second-account-does-not-copy-other-accounts-costume-or-eevee");
        byte[] statPacket = firstPackets.Single(packet => packet[5] == 5);
        EtgMultiplayerPlugin waiting = new EtgMultiplayerPlugin();
        GameStatsManager waitingStats = new GameStatsManager { sessionActive = false, pasts = 4f };
        waiting.Client(101u); waiting.Activate(waitingStats); waiting.Deliver(statPacket);
        Check(waitingStats.metaCalls == 0 && waiting.Applied() == 0 && waiting.sent.Count == 0,
            "no-session-client-does-not-consume-or-ack-unwritten-stat");
        waitingStats.sessionActive = true; waiting.Deliver(statPacket);
        Check(waitingStats.pasts == 5f && waitingStats.pastWrites == 1 && waiting.sent.Count == 1,
            "existing-retry-applies-past-after-session-ready");
        waitingStats.sessionActive = false; waiting.Deliver(statPacket);
        Check(waitingStats.pastWrites == 1 && waiting.sent.Count == 2, "applied-event-acks-after-local-session-ended");
        waiting.Client(999u);
        byte[] stale = (byte[])firstPackets[1].Clone(); Array.Copy(BitConverter.GetBytes(35u), 0, stale, 8, 4);
        waiting.Deliver(stale);
        Check(waitingStats.characterWrites.Count == 0 && waiting.sent.Count == 2, "wrong-binding-does-not-award-marine-role");

        host.Activate(hostStats); host.AddPeer(7, 4, 107u, 0f, true); host.ClearSent();
        UnityEngine.Time.unscaledTime = 0.36f; host.Tick();
        Check(host.sent.Count == 12 && host.destinations.All(target => target.id >= 1 && target.id <= 3),
            "retry-keeps-original-audience-not-late-joiner");
        host.Ack(EtgMultiplayerPlugin.AckPacket(2u, 7), 1, 101u);
        host.Ack(EtgMultiplayerPlugin.AckPacket(2u, 7), 1, 101u); host.ClearSent();
        UnityEngine.Time.unscaledTime = 0.8f; host.Tick();
        Check(host.sent.Count(packet => packet[5] == 7) == 2 && host.Pending() == 4,
            "duplicate-role-ack-retires-only-matching-recipient");
        host.Ack(EtgMultiplayerPlugin.AckPacket(2u, 7), 2, 102u);
        host.Ack(EtgMultiplayerPlugin.AckPacket(2u, 7), 3, 103u);
        Check(host.Pending() == 3, "role-acks-do-not-retire-two-world-events-or-stat");
        host.Rebind(1, 201u); host.RemovePeer(2); host.RemovePeer(3); host.ClearSent();
        UnityEngine.Time.unscaledTime = 1.2f; host.Tick();
        Check(host.Pending() == 0 && host.sent.Count == 0, "departed-and-rebound-peers-do-not-inherit-old-story-facts");

        EtgMultiplayerPlugin noSession = new EtgMultiplayerPlugin();
        GameStatsManager noSessionStats = new GameStatsManager { sessionActive = false, pasts = 9f };
        noSession.Activate(noSessionStats); noSession.AddPeer(1, 1, 101u, 0f, true);
        new PastLabMarineController().OnBossKilled();
        Check(noSessionStats.metaCalls == 1 && noSessionStats.pastWrites == 0 && noSessionStats.pasts == 9f
            && noSession.sent.Count == 2 && noSession.sent.All(packet => packet[5] != 5),
            "host-original-no-session-return-does-not-publish-unwritten-increment");
        EtgMultiplayerPlugin offline = new EtgMultiplayerPlugin();
        GameStatsManager offlineStats = new GameStatsManager(); offline.Started(false); offline.Activate(offlineStats);
        PastLabMarineController offlineDirector = new PastLabMarineController(); offlineDirector.OnBossKilled();
        Check(!offlineDirector.inCombat && offlineStats.characterWrites.Count == 1 && offlineStats.pasts == 1f
            && offline.sent.Count == 0, "offline-original-director-and-ledgers-stay-native");

        EtgMultiplayerPlugin priorHost = new EtgMultiplayerPlugin();
        GameStatsManager priorStats = new GameStatsManager(); priorHost.Activate(priorStats);
        priorHost.AddPeer(1, 1, 101u, 0f, true);
        new PriorStoryStandIn().CompletePilot(); new PriorStoryStandIn().CompleteConvict();
        Check(priorHost.sent.Select(packet => packet[5]).SequenceEqual(new byte[] { 4, 0, 5, 6, 0, 5 }),
            "third-source-does-not-remap-existing-pilot-and-convict-kinds");
        EtgMultiplayerPlugin priorClient = new EtgMultiplayerPlugin();
        GameStatsManager priorClientStats = new GameStatsManager { sessionCharacter = PlayableCharacters.Soldier };
        priorClient.Client(101u); priorClient.Activate(priorClientStats);
        foreach (byte[] packet in priorHost.sent) priorClient.Deliver(packet);
        Check(priorClientStats.characterFlags.ContainsKey(PlayableCharacters.Pilot)
            && priorClientStats.characterFlags.ContainsKey(PlayableCharacters.Convict)
            && !priorClientStats.characterFlags.ContainsKey(PlayableCharacters.Soldier) && priorClientStats.pasts == 2f,
            "prior-story-consumers-retain-fixed-roles-not-new-marine-role");

        byte[] validRole = EtgMultiplayerPlugin.Event(60u, 101u, (GungeonFlags)1000); validRole[5] = 7;
        Check(EtgMultiplayerPlugin.Valid(validRole) && EtgMultiplayerPlugin.Valid(EtgMultiplayerPlugin.AckPacket(60u, 7)),
            "marine-role-kind-and-ack-valid-in-existing-union");
        Check(new[] { 0, 25, 50, 1001, 1100, 18002, 18003 }.All(value => {
            byte[] packet = (byte[])validRole.Clone(); Array.Copy(BitConverter.GetBytes(value), 0, packet, 16, 4);
            return !EtgMultiplayerPlugin.Valid(packet);
        }), "marine-role-kind-only-accepts-original1000");
        Check(Enumerable.Range(11, 245).All(kind => {
            byte[] packet = (byte[])validRole.Clone(); packet[5] = (byte)kind;
            return !EtgMultiplayerPlugin.Valid(packet) && !EtgMultiplayerPlugin.Valid(EtgMultiplayerPlugin.AckPacket(60u, (byte)kind));
        }), "higher-event-and-ack-kinds-rejected");
        Check(new byte[] { 154, 224, 225, 226, 227, 228, 229 }.All(revision => {
            byte[] packet = (byte[])validRole.Clone(); packet[7] = revision; return !EtgMultiplayerPlugin.Valid(packet);
        }), "parent-and-other-candidates-do-not-mix-with278");
        Check(Enumerable.Range(0, 20).All(length => !EtgMultiplayerPlugin.Valid(validRole.Take(length).ToArray()))
            && !EtgMultiplayerPlugin.Valid(validRole.Concat(new byte[] { 0 }).ToArray()), "marine-event-keeps-exact-length");
        Check(WireProtocol.Revision == 255 && WireProtocol.CompatibilityRevision == 280 && WireProtocol.ScopeOf(0xE9) == WireProtocol.ScopeRun
            && WireProtocol.ScopeOf(0xEA) == WireProtocol.ScopeRun, "seven-kinds-keep-run-scope");
        TransportOpcodePolicy policy;
        Check(EtgMultiplayerTransportPolicy.TryGet(0xE9, out policy) && policy.Channel == ChannelId.Event
            && policy.Delivery == DeliveryKind.ReliableNoNagle, "marine-uses-existing-reliable-event-policy");
        Console.WriteLine("MARINE_PAST_PROGRESS order=" + order + " checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
