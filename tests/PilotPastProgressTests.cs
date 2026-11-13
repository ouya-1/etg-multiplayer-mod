using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using EtgMultiplayer;
using HarmonyLib;

namespace UnityEngine
{
    public class Component { }
}

public sealed class FakePilotDirector : UnityEngine.Component
{
    public bool originalEndStarted;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public IEnumerator HandleBossKilled()
    {
        GameStatsManager.Instance.SetCharacterSpecificFlag(PlayableCharacters.Pilot, CharacterSpecificGungeonFlags.KILLED_PAST, true);
        GameStatsManager.Instance.SetFlag(GungeonFlags.BOSSKILLED_ROGUE_PAST, true);
        GameStatsManager.Instance.RegisterStatChange(TrackedStats.TIMES_KILLED_PAST, 1f);
        yield return "native-ending";
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public IEnumerator EndPastSuccess()
    {
        originalEndStarted = true;
        GameStatsManager.Instance.SetCharacterSpecificFlag(PlayableCharacters.Pilot, CharacterSpecificGungeonFlags.KILLED_PAST, true);
        yield return "native-credits";
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public int registeredPastControllers;
        private void RegisterPastSceneController(UnityEngine.Component controller) { registeredPastControllers++; }
        private static IEnumerator PastSceneNoLocalDirector() { yield break; }
    }
}

internal static class PilotPastProgressTests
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
        string order = arguments.Length == 0 ? "pilot-first" : arguments[0];
        MethodInfo world = typeof(GameStatsManager).GetMethod("SetFlag");
        MethodInfo character = typeof(GameStatsManager).GetMethod("SetCharacterSpecificFlag",
            new[] { typeof(PlayableCharacters), typeof(CharacterSpecificGungeonFlags), typeof(bool) });
        MethodInfo sessionCharacter = typeof(GameStatsManager).GetMethod("SetCharacterSpecificFlag",
            new[] { typeof(CharacterSpecificGungeonFlags), typeof(bool) });
        MethodInfo stat = typeof(GameStatsManager).GetMethod("RegisterStatChange", new[] { typeof(TrackedStats), typeof(float) });
        MethodInfo wrongStat = typeof(GameStatsManager).GetMethod("RegisterStatChange", new[] { typeof(TrackedStats), typeof(int) });
        CodeInstruction[] calls = { new CodeInstruction(OpCodes.Callvirt, character), new CodeInstruction(OpCodes.Callvirt, world),
            new CodeInstruction(OpCodes.Callvirt, stat), new CodeInstruction(OpCodes.Callvirt, sessionCharacter),
            new CodeInstruction(OpCodes.Callvirt, wrongStat) };
        IEnumerable<CodeInstruction> mapped = order == "pilot-first"
            ? EtgMultiplayerPlugin.BossFlagProgressTranspiler(EtgMultiplayerPlugin.StoryPastProgressTranspiler(calls))
            : EtgMultiplayerPlugin.StoryPastProgressTranspiler(EtgMultiplayerPlugin.BossFlagProgressTranspiler(calls));
        CodeInstruction[] rewritten = mapped.ToArray();
        Check(rewritten[0].Calls(typeof(EtgMultiplayerPlugin).GetMethod("SetStoryPastFlag"))
            && rewritten[1].Calls(typeof(EtgMultiplayerPlugin).GetMethod("SetSharedBossFlag"))
            && rewritten[2].Calls(typeof(EtgMultiplayerPlugin).GetMethod("RegisterStoryPastStat")),
            "pilot-world-and-stat-calls-map-to-distinct-same-stack-wrappers-" + order);
        Check(rewritten[3].Calls(sessionCharacter) && rewritten[4].Calls(wrongStat)
            && rewritten.Take(3).All(instruction => instruction.opcode == OpCodes.Call),
            "pilot-matcher-does-not-steal-hell-session-overload-or-int-stat");
        Harmony harmony = new Harmony("etgm.676.pilot." + order);
        MethodInfo bossMove = AccessTools.EnumeratorMoveNext(typeof(FakePilotDirector).GetMethod("HandleBossKilled"));
        MethodInfo endFactory = typeof(FakePilotDirector).GetMethod("EndPastSuccess");
        MethodInfo endMove = AccessTools.EnumeratorMoveNext(endFactory);
        string firstTranspiler = order == "pilot-first" ? "StoryPastProgressTranspiler" : "BossFlagProgressTranspiler";
        string secondTranspiler = order == "pilot-first" ? "BossFlagProgressTranspiler" : "StoryPastProgressTranspiler";
        harmony.Patch(bossMove, transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), firstTranspiler) { priority = Priority.First });
        harmony.Patch(bossMove, transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), secondTranspiler) { priority = Priority.Last });
        harmony.Patch(endMove, transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "StoryPastProgressTranspiler"));
        harmony.Patch(endFactory, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PastSceneStartPrefix"));
        Check(Harmony.GetPatchInfo(bossMove).Transpilers.Count == 2 && Harmony.GetPatchInfo(endMove).Transpilers.Count == 1
            && Harmony.GetPatchInfo(endFactory).Prefixes.Count == 1, "real-harmony-installs-two-source-iterators-and-existing-end-prefix");
        harmony.Patch(typeof(FakeActor).GetMethod("Rewards"),
            transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BossFlagProgressTranspiler"));

        EtgMultiplayerPlugin early = new EtgMultiplayerPlugin();
        GameStatsManager earlyStats = new GameStatsManager();
        early.Activate(earlyStats);
        early.AddPeer(1, 1, 101u, 0f, true);
        new FakeActor { flag = GungeonFlags.BOSSKILLED_ROGUE_PAST }.Rewards(earlyStats);
        Check(earlyStats.writes.Count == 1 && earlyStats.characterWrites.Count == 0 && earlyStats.pastWrites == 0
            && early.sent.Count == 1 && early.sent[0][5] == 0, "original-rogue-actor-reward-is-world-flag-only-not-past-completion");
        new FakePilotDirector().HandleBossKilled().MoveNext();
        Check(earlyStats.writes.Count == 2 && earlyStats.characterWrites.Count == 1 && earlyStats.pastWrites == 1
            && early.sent.Count == 4, "later-pilot-ending-keeps-both-native-world-writes-with-one-past-stat");

        UnityEngine.Time.unscaledTime = 0f;
        EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
        GameStatsManager hostStats = new GameStatsManager { sessionCharacter = PlayableCharacters.Pilot, pasts = 8f };
        host.Activate(hostStats);
        host.AddPeer(1, 1, 101u, 0f, true);
        host.AddPeer(2, 2, 102u, 0f, true);
        host.AddPeer(3, 0, 103u, 0f, true);
        host.AddPeer(4, 3, 104u, 8f, true);
        host.AddPeer(5, 3, 105u, 0f, false);
        IEnumerator bossFlow = new FakePilotDirector().HandleBossKilled();
        Check(host.sent.Count == 0 && hostStats.pastWrites == 0, "iterator-factory-is-not-pilot-completion");
        Check(bossFlow.MoveNext() && (string)bossFlow.Current == "native-ending", "original-three-writers-reach-first-yield");
        Check(hostStats.characterWrites.Count == 1 && hostStats.characterWrites[0].character == PlayableCharacters.Pilot
            && hostStats.characterWrites[0].flag == CharacterSpecificGungeonFlags.KILLED_PAST,
            "host-original-character-writer-keeps-fixed-pilot1000");
        Check(hostStats.writes.SequenceEqual(new[] { GungeonFlags.BOSSKILLED_ROGUE_PAST })
            && hostStats.pasts == 9f && hostStats.pastWrites == 1 && hostStats.meta == 0f,
            "host-original-world-and-stat50-one-remain-separate-from-meta");
        Check(hostStats.eventsAtCharacterWrite.SequenceEqual(new[] { 0 }) && hostStats.eventsAtMetaWrite.SequenceEqual(new[] { 4 })
            && host.writesAtSend.SequenceEqual(new[] { 0, 0, 1, 1, 1, 1 }),
            "each-fact-follows-its-own-original-writer-in-native-order");
        Check(host.sent.Count == 6 && host.destinations.All(target => target.id == 1 || target.id == 2),
            "pilot-audience-is-fixed-live-peers-not-host-timeout-or-offline");
        byte[][] firstClient = host.sent.Where(packet => BitConverter.ToUInt32(packet, 12) == 101u).ToArray();
        Check(firstClient.Length == 3 && firstClient.Select(packet => packet[5]).SequenceEqual(new byte[] { 4, 0, 5 })
            && firstClient.Select(packet => BitConverter.ToInt32(packet, 16)).SequenceEqual(new[] { 1000, 18001, 50 })
            && firstClient.Select(packet => BitConverter.ToUInt32(packet, 8)).SequenceEqual(new uint[] { 1u, 2u, 3u }),
            "pilot-three-ledgers-share-sequence-with-correct-kind-and-payload");
        Check(host.sent.All(packet => packet.Length == 20 && packet[7] == 255 && EtgMultiplayerPlugin.Valid(packet)),
            "all-pilot-facts-use-valid-current-e9-union");
        Check(!bossFlow.MoveNext() && hostStats.pasts == 9f && host.sent.Count == 6,
            "finished-boss-iterator-does-not-repeat-awards");

        EtgMultiplayerPlugin client = new EtgMultiplayerPlugin();
        GameStatsManager clientStats = new GameStatsManager { sessionCharacter = PlayableCharacters.Robot,
            pasts = 2f, alternateCostume = true, temporaryEevee = true, meta = 7f };
        client.Client(101u);
        client.Activate(clientStats);
        clientStats.SetCharacterSpecificFlag(PlayableCharacters.Guide, CharacterSpecificGungeonFlags.KILLED_PAST, true);
        clientStats.characterWrites.Clear();
        clientStats.writes.Clear();
        clientStats.flags.Clear();
        clientStats.achievements = 0;
        foreach (byte[] packet in firstClient) client.Deliver(packet);
        Check(clientStats.characterWrites.Count == 1 && clientStats.characterWrites[0].character == PlayableCharacters.Pilot
            && !clientStats.characterFlags.ContainsKey(PlayableCharacters.Robot),
            "client-story-flag-is-pilot-not-current-session-robot");
        Check(clientStats.characterFlags.ContainsKey(PlayableCharacters.Pilot), "actual-pilot-consumer-produces-story-character-record");
        if (!clientStats.characterFlags.ContainsKey(PlayableCharacters.Pilot)) return 1;
        Check(clientStats.characterFlags[PlayableCharacters.Pilot].Contains(CharacterSpecificGungeonFlags.KILLED_PAST)
            && clientStats.characterFlags[PlayableCharacters.Guide].Contains(CharacterSpecificGungeonFlags.KILLED_PAST),
            "client-adds-story-flag-without-overwriting-personal-history");
        Check(clientStats.characterFlags[PlayableCharacters.Pilot].Contains(CharacterSpecificGungeonFlags.KILLED_PAST_ALTERNATE_COSTUME)
            && clientStats.flags.Contains(GungeonFlags.ITEMSPECIFIC_ALTERNATE_GUNS_UNLOCKED)
            && clientStats.flags.Contains(GungeonFlags.FLAG_EEVEE_UNLOCKED),
            "original-gsm-standin-evaluates-client-own-costume-and-temporary-eevee");
        Check(clientStats.writes.SequenceEqual(new[] { GungeonFlags.FLAG_EEVEE_UNLOCKED,
            GungeonFlags.ITEMSPECIFIC_ALTERNATE_GUNS_UNLOCKED, GungeonFlags.BOSSKILLED_ROGUE_PAST }),
            "client-local-side-effects-and-story-world-flag-have-original-order");
        Check(clientStats.pasts == 3f && clientStats.pastWrites == 1 && clientStats.meta == 7f,
            "client-adds-one-past-to-own-history-without-changing-meta");
        Check(client.sent.Count == 3 && client.sent.All(packet => packet.Length == 12 && packet[4] == 0xEA
            && EtgMultiplayerPlugin.Valid(packet)), "pilot-all-three-kinds-ack-without-producing-new-events");
        foreach (byte[] packet in firstClient.Reverse()) client.Deliver(packet);
        Check(clientStats.characterWrites.Count == 1 && clientStats.pastWrites == 1 && clientStats.writes.Count == 3
            && client.sent.Count == 6 && client.Applied() == 3, "duplicate-pilot-events-do-not-repeat-any-personal-side-effect");
        client.Floor(2);
        client.Deliver(firstClient.Last());
        Check(clientStats.pastWrites == 1 && client.Applied() == 3, "same-run-floor-change-keeps-past-stat-deduplicated");

        EtgMultiplayerPlugin second = new EtgMultiplayerPlugin();
        GameStatsManager secondStats = new GameStatsManager { sessionCharacter = PlayableCharacters.Pilot, pasts = 12f };
        second.Client(102u);
        second.Activate(secondStats);
        foreach (byte[] packet in host.sent.Where(packet => BitConverter.ToUInt32(packet, 12) == 102u)) second.Deliver(packet);
        Check(secondStats.pasts == 13f && secondStats.characterFlags.ContainsKey(PlayableCharacters.Pilot)
            && !secondStats.characterFlags[PlayableCharacters.Pilot].Contains(CharacterSpecificGungeonFlags.KILLED_PAST_ALTERNATE_COSTUME)
            && !secondStats.flags.Contains(GungeonFlags.FLAG_EEVEE_UNLOCKED),
            "another-account-does-not-copy-other-accounts-costume-or-eevee-state");
        host.Activate(hostStats);
        host.ClearSent();
        FakePilotDirector endDirector = new FakePilotDirector();
        IEnumerator endFlow = endDirector.EndPastSuccess();
        Check(!endDirector.originalEndStarted && host.registeredPastControllers == 1,
            "existing-end-prefix-registers-controller-without-running-factory-body");
        Check(endFlow.MoveNext() && endDirector.originalEndStarted && hostStats.characterWrites.Count == 2,
            "host-original-end-success-keeps-its-own-character-call");
        Check(hostStats.pastWrites == 1 && hostStats.pasts == 9f && hostStats.writes.Count == 1
            && host.sent.Count == 2 && host.sent.All(packet => packet[5] == 4),
            "end-success-does-not-invent-second-world-or-past-stat-award");
        byte[] endEvent = host.sent.FirstOrDefault(packet => BitConverter.ToUInt32(packet, 12) == 101u);
        Check(endEvent != null, "end-success-produces-original-character-fact");
        if (endEvent == null) return 1;
        client.Activate(clientStats);
        client.Deliver(endEvent);
        Check(clientStats.characterWrites.Count == 2 && clientStats.pastWrites == 1 && clientStats.pasts == 3f,
            "new-end-event-preserves-original-repeat-flag-without-repeat-stat");
        int endAcks = client.sent.Count;
        client.Deliver(endEvent);
        Check(clientStats.characterWrites.Count == 2 && client.sent.Count == endAcks + 1,
            "duplicate-end-event-does-not-repeat-costume-side-effects");
        FakePilotDirector clientDirector = new FakePilotDirector();
        IEnumerator clientEnd = clientDirector.EndPastSuccess();
        Check(!clientEnd.MoveNext() && !clientDirector.originalEndStarted && client.registeredPastControllers == 1,
            "actual-existing-prefix-blocks-client-end-original-iterator");
        Check(clientStats.characterWrites.Count == 2 && clientStats.pastWrites == 1,
            "blocked-client-end-cannot-add-second-native-writer");

        byte[] statEvent = firstClient.FirstOrDefault(packet => packet[5] == 5);
        Check(statEvent != null, "original-boss-source-produces-past-stat-event");
        if (statEvent == null) return 1;
        EtgMultiplayerPlugin waiting = new EtgMultiplayerPlugin();
        GameStatsManager waitingStats = new GameStatsManager { sessionActive = false, pasts = 6f };
        waiting.Client(101u);
        waiting.Activate(waitingStats);
        waiting.Deliver(statEvent);
        Check(waitingStats.metaCalls == 0 && waitingStats.pasts == 6f && waiting.Applied() == 0 && waiting.sent.Count == 0,
            "client-without-session-does-not-swallow-original-past-increment");
        waitingStats.sessionActive = true;
        waiting.Deliver(statEvent);
        Check(waitingStats.pasts == 7f && waitingStats.pastWrites == 1 && waiting.Applied() == 1 && waiting.sent.Count == 1,
            "same-run-retry-writes-past-after-session-becomes-available");
        waitingStats.sessionActive = false;
        waiting.Deliver(statEvent);
        Check(waitingStats.pastWrites == 1 && waiting.sent.Count == 2,
            "already-applied-past-event-acks-even-after-session-ended");
        waiting.Client(999u);
        byte[] rebound = (byte[])statEvent.Clone();
        Array.Copy(BitConverter.GetBytes(9u), 0, rebound, 8, 4);
        waiting.Deliver(rebound);
        Check(waitingStats.pastWrites == 1 && waiting.sent.Count == 2, "stale-binding-does-not-consume-or-ack-pilot-stat");

        host.Activate(hostStats);
        host.AddPeer(6, 3, 106u, 0f, true);
        host.ClearSent();
        UnityEngine.Time.unscaledTime = 0.36f;
        host.Tick();
        Check(host.sent.Count == 8 && host.destinations.All(target => target.id == 1 || target.id == 2),
            "retry-keeps-four-original-facts-and-excludes-late-joiner");
        host.Ack(EtgMultiplayerPlugin.AckPacket(3u, 5), 1, 101u);
        host.Ack(EtgMultiplayerPlugin.AckPacket(3u, 5), 1, 101u);
        host.ClearSent();
        UnityEngine.Time.unscaledTime = 0.8f;
        host.Tick();
        Check(host.sent.Count(packet => packet[5] == 5) == 1, "matching-duplicate-ack-retires-only-one-past-stat-recipient");
        host.Ack(EtgMultiplayerPlugin.AckPacket(3u, 5), 2, 102u);
        Check(host.Pending() == 3, "past-stat-acks-do-not-retire-character-or-world-facts");
        host.Rebind(1, 201u);
        host.RemovePeer(2);
        host.ClearSent();
        UnityEngine.Time.unscaledTime = 1.2f;
        host.Tick();
        Check(host.Pending() == 0 && host.sent.Count == 0, "departed-or-rebound-peers-do-not-inherit-old-pilot-awards");

        EtgMultiplayerPlugin noSession = new EtgMultiplayerPlugin();
        GameStatsManager noSessionStats = new GameStatsManager { sessionActive = false, pasts = 4f };
        noSession.Activate(noSessionStats);
        noSession.AddPeer(1, 1, 101u, 0f, true);
        IEnumerator noSessionFlow = new FakePilotDirector().HandleBossKilled();
        noSessionFlow.MoveNext();
        Check(noSessionStats.metaCalls == 1 && noSessionStats.pastWrites == 0 && noSessionStats.pasts == 4f,
            "host-original-no-session-call-keeps-zero-past-increment");
        Check(noSession.sent.Count == 2 && noSession.sent.All(packet => packet[5] != 5),
            "host-no-session-does-not-publish-unwritten-past-stat");
        EtgMultiplayerPlugin offline = new EtgMultiplayerPlugin();
        GameStatsManager offlineStats = new GameStatsManager();
        offline.Started(false);
        offline.Activate(offlineStats);
        FakePilotDirector offlineDirector = new FakePilotDirector();
        offlineDirector.HandleBossKilled().MoveNext();
        offlineDirector.EndPastSuccess().MoveNext();
        Check(offlineStats.characterWrites.Count == 2 && offlineStats.writes.Count == 1 && offlineStats.pasts == 1f
            && offline.sent.Count == 0 && offline.registeredPastControllers == 0, "offline-keeps-both-original-routines-without-network");

        byte[] characterEvent = EtgMultiplayerPlugin.Event(8u, 101u, (GungeonFlags)1000);
        characterEvent[5] = 4;
        byte[] pastEvent = EtgMultiplayerPlugin.Event(9u, 101u, (GungeonFlags)50);
        pastEvent[5] = 5;
        Check(EtgMultiplayerPlugin.Valid(characterEvent) && EtgMultiplayerPlugin.Valid(pastEvent)
            && EtgMultiplayerPlugin.Valid(EtgMultiplayerPlugin.AckPacket(8u, 4))
            && EtgMultiplayerPlugin.Valid(EtgMultiplayerPlugin.AckPacket(9u, 5)), "two-new-kinds-and-their-acks-are-valid");
        Check(new[] { 0, 25, 50, 1001, 1100, 18001 }.All(value => {
            byte[] packet = (byte[])characterEvent.Clone(); Array.Copy(BitConverter.GetBytes(value), 0, packet, 16, 4);
            return !EtgMultiplayerPlugin.Valid(packet);
        }), "pilot-character-kind-is-closed-to-only1000");
        Check(new[] { 0, 22, 25, 1000, 1100, 18001 }.All(value => {
            byte[] packet = (byte[])pastEvent.Clone(); Array.Copy(BitConverter.GetBytes(value), 0, packet, 16, 4);
            return !EtgMultiplayerPlugin.Valid(packet);
        }), "past-stat-kind-is-closed-to-only50");
        Check(Enumerable.Range(11, 245).All(kind => {
            byte[] packet = (byte[])pastEvent.Clone(); packet[5] = (byte)kind;
            return !EtgMultiplayerPlugin.Valid(packet) && !EtgMultiplayerPlugin.Valid(EtgMultiplayerPlugin.AckPacket(9u, (byte)kind));
        }), "all-higher-event-and-ack-kinds-rejected");
        Check(Enumerable.Range(0, 20).All(length => !EtgMultiplayerPlugin.Valid(pastEvent.Take(length).ToArray()))
            && !EtgMultiplayerPlugin.Valid(pastEvent.Concat(new byte[] { 0 }).ToArray()), "past-event-truncated-and-extra-lengths-rejected");
        Check(new byte[] { 154, 219, 220, 221, 222, 223, 224, 225, 226, 227 }.All(revision => {
            byte[] packet = (byte[])pastEvent.Clone(); packet[7] = revision; return !EtgMultiplayerPlugin.Valid(packet);
        }), "other-candidate-revisions-do-not-mix-with278");
        Check(EtgMultiplayerPlugin.Valid(EtgMultiplayerPlugin.Event(10u, 101u, GungeonFlags.BOSSKILLED_ROGUE_PAST))
            && EtgMultiplayerPlugin.Valid(EtgMultiplayerPlugin.HellEvent(11u, 101u)),
            "world-pilot-flag-and-existing-personal-hell-kind-remain-distinct");
        EtgMultiplayerPlugin compatibility = new EtgMultiplayerPlugin();
        GameStatsManager compatibilityStats = new GameStatsManager { meta = 3f, pasts = 5f, sessionCharacter = PlayableCharacters.Guide };
        compatibility.Client(101u);
        compatibility.Activate(compatibilityStats);
        byte[] metaEvent = EtgMultiplayerPlugin.Event(12u, 101u, (GungeonFlags)25); metaEvent[5] = 3;
        compatibility.Deliver(metaEvent);
        compatibility.Deliver(EtgMultiplayerPlugin.HellEvent(13u, 101u));
        compatibility.Deliver(EtgMultiplayerPlugin.Event(14u, 101u, GungeonFlags.SHERPA_SUPERBOSSRUSH_COMPLETE));
        Check(compatibilityStats.meta == 13f && compatibilityStats.pasts == 5f
            && compatibilityStats.characterWrites[0].character == PlayableCharacters.Guide
            && compatibilityStats.characterWrites[0].flag == CharacterSpecificGungeonFlags.CLEARED_BULLET_HELL,
            "old-meta-hell-and-world-consumers-do-not-become-pilot-awards");
        Check(WireProtocol.Revision == 255 && WireProtocol.CompatibilityRevision == 278 && WireProtocol.ScopeOf(0xE9) == WireProtocol.ScopeRun
            && WireProtocol.ScopeOf(0xEA) == WireProtocol.ScopeRun, "five-kinds-keep-existing-run-envelope-scope");
        TransportOpcodePolicy policy;
        Check(EtgMultiplayerTransportPolicy.TryGet(0xE9, out policy) && policy.Channel == ChannelId.Event
            && policy.Delivery == DeliveryKind.ReliableNoNagle, "pilot-awards-reuse-existing-reliable-event-policy");
        Console.WriteLine("PILOT_PAST_PROGRESS order=" + order + " checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
