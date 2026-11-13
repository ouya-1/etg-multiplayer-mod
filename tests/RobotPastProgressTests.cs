using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using EtgMultiplayer;
using HarmonyLib;

namespace UnityEngine
{
    public sealed class Transform { }
}

public sealed class RobotPastController
{
    public bool originalEntry, killcamCancelled, robotsOff;
    public IEnumerator ending;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public void OnBossKilled(UnityEngine.Transform bossTransform)
    {
        originalEntry = true;
        ending = OnBossKilled_CR(bossTransform);
        ending.MoveNext();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public IEnumerator OnBossKilled_CR(UnityEngine.Transform bossTransform)
    {
        yield return 2f;
        killcamCancelled = true;
        GameStatsManager.Instance.SetCharacterSpecificFlag(PlayableCharacters.Robot, CharacterSpecificGungeonFlags.KILLED_PAST, true);
        yield return "conversation";
        robotsOff = true;
        yield return "credits";
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private bool pastSceneApplyingControl;
    }
}

internal static class RobotPastProgressTests
{
    private static int checks, failures;

    private static void Check(bool condition, string name)
    {
        checks++;
        if (!condition) failures++;
        Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
    }

    public static int Main()
    {
        MethodInfo role = typeof(GameStatsManager).GetMethod("SetCharacterSpecificFlag",
            new[] { typeof(PlayableCharacters), typeof(CharacterSpecificGungeonFlags), typeof(bool) });
        MethodInfo sessionRole = typeof(GameStatsManager).GetMethod("SetCharacterSpecificFlag",
            new[] { typeof(CharacterSpecificGungeonFlags), typeof(bool) });
        MethodInfo world = typeof(GameStatsManager).GetMethod("SetFlag");
        CodeInstruction[] calls = { new CodeInstruction(OpCodes.Callvirt, role), new CodeInstruction(OpCodes.Callvirt, sessionRole),
            new CodeInstruction(OpCodes.Callvirt, world), new CodeInstruction(OpCodes.Ret) };
        CodeInstruction[] rewritten = EtgMultiplayerPlugin.StoryPastProgressTranspiler(calls).ToArray();
        Check(rewritten.Length == 4 && rewritten[0].Calls(typeof(EtgMultiplayerPlugin).GetMethod("SetStoryPastFlag"))
            && rewritten[1].Calls(sessionRole) && rewritten[2].Calls(world) && rewritten[3].opcode == OpCodes.Ret,
            "robot-matcher-replaces-only-existing-three-parameter-call-not-invented-stat");
        Harmony harmony = new Harmony("etgm.688.robot");
        MethodInfo move = AccessTools.EnumeratorMoveNext(typeof(RobotPastController).GetMethod("OnBossKilled_CR"));
        harmony.Patch(move, transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "StoryPastProgressTranspiler"));
        MethodInfo entry = typeof(RobotPastController).GetMethod("OnBossKilled");
        harmony.Patch(entry, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PastSceneClientDirectorPrefix"));
        harmony.Patch(typeof(FakeActor).GetMethod("Rewards"),
            transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BossFlagProgressTranspiler"));
        Check(Harmony.GetPatchInfo(move).Transpilers.Count == 1 && Harmony.GetPatchInfo(entry).Prefixes.Count == 1,
            "real-harmony-keeps-robot-source-and-client-entry-gate-separate");

        UnityEngine.Time.unscaledTime = 0f;
        EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
        GameStatsManager hostStats = new GameStatsManager { sessionCharacter = PlayableCharacters.Guide, pasts = 5f, meta = 8f };
        host.Activate(hostStats);
        host.AddPeer(1, 1, 101u, 0f, true);
        host.AddPeer(2, 2, 102u, 0f, true);
        host.AddPeer(3, 3, 103u, 0f, true);
        host.AddPeer(4, 0, 104u, 0f, true);
        host.AddPeer(5, 4, 105u, 8f, true);
        host.AddPeer(6, 4, 106u, 0f, false);
        FakeActor actor = new FakeActor { flag = GungeonFlags.BOSSKILLED_ROBOT_PAST };
        actor.Rewards(hostStats); actor.Rewards(hostStats);
        Check(hostStats.writes.SequenceEqual(new[] { GungeonFlags.BOSSKILLED_ROBOT_PAST })
            && hostStats.characterWrites.Count == 0 && hostStats.metaCalls == 0 && host.sent.Count == 3,
            "robot-actor-world-source-does-not-infer-role-or-past-stat");
        RobotPastController director = new RobotPastController(); director.OnBossKilled(new UnityEngine.Transform());
        Check(director.originalEntry && director.ending != null && (float)director.ending.Current == 2f
            && !director.killcamCancelled && hostStats.characterWrites.Count == 0 && host.sent.Count == 3,
            "robot-first-native-wait-is-not-role-completion");
        Check(director.ending.MoveNext() && director.killcamCancelled && (string)director.ending.Current == "conversation",
            "robot-role-occurs-after-original-wait-and-killcam-step");
        Check(hostStats.characterWrites.Count == 1 && hostStats.characterWrites[0].character == PlayableCharacters.Robot
            && hostStats.characterWrites[0].flag == CharacterSpecificGungeonFlags.KILLED_PAST
            && !hostStats.characterFlags.ContainsKey(PlayableCharacters.Guide), "host-original-role-fixed-robot-not-session-guide");
        Check(hostStats.pasts == 5f && hostStats.meta == 8f && hostStats.metaCalls == 0 && hostStats.writes.Count == 1,
            "robot-ending-adds-neither-past-count-nor-second-world");
        Check(hostStats.eventsAtCharacterWrite.SequenceEqual(new[] { 3 })
            && host.writesAtSend.SequenceEqual(new[] { 1, 1, 1, 1, 1, 1 }), "robot-two-facts-follow-own-original-writers");
        Check(host.sent.Count == 6 && host.destinations.All(target => target.id >= 1 && target.id <= 3),
            "robot-two-facts-target-three-original-live-recipients");
        byte[][] firstPackets = host.sent.Where(packet => BitConverter.ToUInt32(packet, 12) == 101u).ToArray();
        Check(firstPackets.Length == 2 && firstPackets.Select(packet => packet[5]).SequenceEqual(new byte[] { 0, 9 })
            && firstPackets.Select(packet => BitConverter.ToInt32(packet, 16)).SequenceEqual(new[] { 18005, 1000 })
            && firstPackets.Select(packet => BitConverter.ToUInt32(packet, 8)).SequenceEqual(new uint[] { 1u, 2u }),
            "robot-packets-contain-world-and-role-only");
        Check(firstPackets.Length == 2, "two-original-robot-facts-exist");
        if (firstPackets.Length != 2) return 1;
        Check(firstPackets.All(packet => packet.Length == 20 && packet[7] == 255 && EtgMultiplayerPlugin.Valid(packet)),
            "robot-facts-use-current-e9-union");
        Check(director.ending.MoveNext() && director.robotsOff && (string)director.ending.Current == "credits"
            && !director.ending.MoveNext() && host.sent.Count == 6 && hostStats.metaCalls == 0,
            "robot-later-show-never-invents-past-count");

        EtgMultiplayerPlugin client = new EtgMultiplayerPlugin();
        GameStatsManager clientStats = new GameStatsManager { sessionCharacter = PlayableCharacters.Soldier,
            pasts = 7f, meta = 12f, alternateCostume = true, temporaryEevee = true };
        client.Client(101u); client.Activate(clientStats);
        clientStats.SetCharacterSpecificFlag(PlayableCharacters.Convict, CharacterSpecificGungeonFlags.KILLED_PAST, true);
        clientStats.characterWrites.Clear(); clientStats.writes.Clear(); clientStats.flags.Clear(); clientStats.achievements = 0;
        RobotPastController clientDirector = new RobotPastController(); clientDirector.OnBossKilled(new UnityEngine.Transform());
        Check(!clientDirector.originalEntry && clientDirector.ending == null && clientStats.characterWrites.Count == 0,
            "exact-existing-prefix-blocks-client-robot-director");
        client.Deliver(firstPackets[0]);
        Check(clientStats.characterWrites.Count == 0 && clientStats.writes.SequenceEqual(new[] { GungeonFlags.BOSSKILLED_ROBOT_PAST })
            && clientStats.metaCalls == 0, "world-arrival-alone-does-not-award-robot-role-or-stat");
        client.Deliver(firstPackets[1]);
        Check(clientStats.characterFlags.ContainsKey(PlayableCharacters.Robot), "network-consumer-produces-robot-record");
        if (!clientStats.characterFlags.ContainsKey(PlayableCharacters.Robot)) return 1;
        Check(clientStats.characterWrites.Count == 1 && clientStats.characterWrites[0].character == PlayableCharacters.Robot
            && !clientStats.characterFlags.ContainsKey(PlayableCharacters.Soldier)
            && clientStats.characterFlags[PlayableCharacters.Convict].Contains(CharacterSpecificGungeonFlags.KILLED_PAST),
            "robot-consumer-keeps-own-old-history-and-current-session-role");
        Check(clientStats.characterFlags[PlayableCharacters.Robot].Contains(CharacterSpecificGungeonFlags.KILLED_PAST_ALTERNATE_COSTUME)
            && clientStats.flags.Contains(GungeonFlags.FLAG_EEVEE_UNLOCKED)
            && clientStats.flags.Contains(GungeonFlags.ITEMSPECIFIC_ALTERNATE_GUNS_UNLOCKED),
            "robot-original-gsm-standin-uses-own-costume-and-eevee");
        Check(clientStats.writes.SequenceEqual(new[] { GungeonFlags.BOSSKILLED_ROBOT_PAST, GungeonFlags.FLAG_EEVEE_UNLOCKED,
            GungeonFlags.ITEMSPECIFIC_ALTERNATE_GUNS_UNLOCKED }) && clientStats.achievements == 3,
            "robot-world-consumed-once-and-local-side-effects-not-host-copied");
        Check(clientStats.pasts == 7f && clientStats.meta == 12f && clientStats.metaCalls == 0
            && client.Applied() == 2 && client.sent.Count == 2, "robot-client-does-not-receive-invented-plus-one");
        foreach (byte[] packet in firstPackets.Reverse()) client.Deliver(packet);
        Check(clientStats.characterWrites.Count == 1 && clientStats.writes.Count == 3 && clientStats.metaCalls == 0
            && client.sent.Count == 4 && client.sent.All(packet => packet.Length == 12 && packet[4] == 0xEA),
            "robot-duplicates-repeat-acks-not-side-effects");
        clientDirector.OnBossKilled(new UnityEngine.Transform());
        Check(clientDirector.ending == null && clientStats.characterWrites.Count == 1,
            "client-later-entry-cannot-add-another-robot-completion");

        EtgMultiplayerPlugin secondClient = new EtgMultiplayerPlugin();
        GameStatsManager secondStats = new GameStatsManager { sessionCharacter = PlayableCharacters.Guide, sessionActive = false, pasts = 4f };
        secondClient.Client(102u); secondClient.Activate(secondStats);
        foreach (byte[] packet in host.sent.Where(packet => BitConverter.ToUInt32(packet, 12) == 102u)) secondClient.Deliver(packet);
        Check(secondStats.characterFlags.ContainsKey(PlayableCharacters.Robot)
            && !secondStats.characterFlags[PlayableCharacters.Robot].Contains(CharacterSpecificGungeonFlags.KILLED_PAST_ALTERNATE_COSTUME)
            && !secondStats.flags.Contains(GungeonFlags.FLAG_EEVEE_UNLOCKED), "robot-other-account-does-not-copy-personal-side-effects");
        Check(secondStats.metaCalls == 0 && secondStats.pasts == 4f && secondClient.Applied() == 2 && secondClient.sent.Count == 2,
            "original-robot-history-writer-does-not-require-active-stat-session");
        byte[] stale = (byte[])firstPackets[1].Clone(); Array.Copy(BitConverter.GetBytes(50u), 0, stale, 8, 4);
        secondClient.Deliver(stale);
        Check(secondStats.characterWrites.Count == 1 && secondClient.sent.Count == 2, "robot-wrong-binding-is-not-consumed");

        host.Activate(hostStats); host.AddPeer(7, 4, 107u, 0f, true); host.ClearSent();
        UnityEngine.Time.unscaledTime = 0.36f; host.Tick();
        Check(host.sent.Count == 6 && host.destinations.All(target => target.id >= 1 && target.id <= 3),
            "robot-retry-keeps-event-time-audience");
        host.Ack(EtgMultiplayerPlugin.AckPacket(2u, 9), 1, 101u);
        host.Ack(EtgMultiplayerPlugin.AckPacket(2u, 9), 1, 101u); host.ClearSent();
        UnityEngine.Time.unscaledTime = 0.8f; host.Tick();
        Check(host.sent.Count(packet => packet[5] == 9) == 2 && host.Pending() == 2, "robot-duplicate-ack-only-retires-one-recipient");
        host.Ack(EtgMultiplayerPlugin.AckPacket(2u, 9), 2, 102u); host.Ack(EtgMultiplayerPlugin.AckPacket(2u, 9), 3, 103u);
        Check(host.Pending() == 1, "robot-role-acks-do-not-retire-world-event");
        host.Rebind(1, 201u); host.RemovePeer(2); host.RemovePeer(3); host.ClearSent();
        UnityEngine.Time.unscaledTime = 1.2f; host.Tick();
        Check(host.Pending() == 0 && host.sent.Count == 0, "robot-rebound-or-left-recipients-do-not-inherit-old-event");

        EtgMultiplayerPlugin noSession = new EtgMultiplayerPlugin();
        GameStatsManager noSessionStats = new GameStatsManager { sessionActive = false, pasts = 9f };
        noSession.Activate(noSessionStats); noSession.AddPeer(1, 1, 101u, 0f, true);
        RobotPastController noSessionDirector = new RobotPastController(); noSessionDirector.OnBossKilled(new UnityEngine.Transform());
        noSessionDirector.ending.MoveNext();
        Check(noSessionStats.characterFlags.ContainsKey(PlayableCharacters.Robot) && noSessionStats.metaCalls == 0
            && noSessionStats.pasts == 9f && noSession.sent.Count == 1 && noSession.sent[0][5] == 9,
            "host-no-session-robot-original-role-still-publishes-without-stat");
        EtgMultiplayerPlugin offline = new EtgMultiplayerPlugin();
        GameStatsManager offlineStats = new GameStatsManager(); offline.Started(false); offline.Activate(offlineStats);
        RobotPastController offlineDirector = new RobotPastController(); offlineDirector.OnBossKilled(new UnityEngine.Transform());
        offlineDirector.ending.MoveNext();
        Check(offlineDirector.originalEntry && offlineStats.characterWrites.Count == 1 && offlineStats.metaCalls == 0
            && offline.sent.Count == 0, "offline-robot-keeps-original-wait-and-role-only");

        EtgMultiplayerPlugin priorHost = new EtgMultiplayerPlugin(); GameStatsManager priorStats = new GameStatsManager();
        priorHost.Activate(priorStats); priorHost.AddPeer(1, 1, 101u, 0f, true);
        foreach (PlayableCharacters character in new[] { PlayableCharacters.Pilot, PlayableCharacters.Convict, PlayableCharacters.Soldier, PlayableCharacters.Guide })
            EtgMultiplayerPlugin.SetStoryPastFlag(priorStats, character, CharacterSpecificGungeonFlags.KILLED_PAST, true);
        Check(priorHost.sent.Select(packet => packet[5]).SequenceEqual(new byte[] { 4, 6, 7, 8 }),
            "robot-extension-keeps-four-prior-role-kind-mappings");
        EtgMultiplayerPlugin priorClient = new EtgMultiplayerPlugin(); GameStatsManager priorClientStats = new GameStatsManager { sessionCharacter = PlayableCharacters.Robot };
        priorClient.Client(101u); priorClient.Activate(priorClientStats);
        foreach (byte[] packet in priorHost.sent) priorClient.Deliver(packet);
        Check(priorClientStats.characterFlags.Count == 4 && !priorClientStats.characterFlags.ContainsKey(PlayableCharacters.Robot)
            && priorClientStats.metaCalls == 0, "prior-story-consumers-do-not-become-robot-or-stat");

        byte[] validRole = EtgMultiplayerPlugin.Event(60u, 101u, (GungeonFlags)1000); validRole[5] = 9;
        Check(EtgMultiplayerPlugin.Valid(validRole) && EtgMultiplayerPlugin.Valid(EtgMultiplayerPlugin.AckPacket(60u, 9)),
            "robot-kind-and-ack-valid-in-current-union");
        Check(new[] { 0, 25, 50, 1001, 1100, 18004, 18005 }.All(value => {
            byte[] packet = (byte[])validRole.Clone(); Array.Copy(BitConverter.GetBytes(value), 0, packet, 16, 4);
            return !EtgMultiplayerPlugin.Valid(packet);
        }), "robot-role-kind-only-accepts-original1000");
        Check(Enumerable.Range(11, 245).All(kind => {
            byte[] packet = (byte[])validRole.Clone(); packet[5] = (byte)kind;
            return !EtgMultiplayerPlugin.Valid(packet) && !EtgMultiplayerPlugin.Valid(EtgMultiplayerPlugin.AckPacket(60u, (byte)kind));
        }), "higher-robot-event-and-ack-kinds-rejected");
        Check(new byte[] { 155, 224, 225, 226, 227, 228, 229, 230, 231 }.All(revision => {
            byte[] packet = (byte[])validRole.Clone(); packet[7] = revision; return !EtgMultiplayerPlugin.Valid(packet);
        }), "robot-candidate-does-not-mix-with-other-revisions");
        Check(Enumerable.Range(0, 20).All(length => !EtgMultiplayerPlugin.Valid(validRole.Take(length).ToArray()))
            && !EtgMultiplayerPlugin.Valid(validRole.Concat(new byte[] { 0 }).ToArray()), "robot-event-keeps-exact-length");
        Check(WireProtocol.Revision == 255 && WireProtocol.CompatibilityRevision == 280 && WireProtocol.ScopeOf(0xE9) == WireProtocol.ScopeRun
            && WireProtocol.ScopeOf(0xEA) == WireProtocol.ScopeRun, "robot-retains-run-scoped-envelope");
        TransportOpcodePolicy policy;
        Check(EtgMultiplayerTransportPolicy.TryGet(0xE9, out policy) && policy.Channel == ChannelId.Event
            && policy.Delivery == DeliveryKind.ReliableNoNagle, "robot-reuses-existing-reliable-event-policy");
        Console.WriteLine("ROBOT_PAST_PROGRESS checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
