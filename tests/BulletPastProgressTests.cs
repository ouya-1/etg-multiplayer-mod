using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using EtgMultiplayer;
using HarmonyLib;

public sealed class BulletPastRoomController
{
    public enum BulletRoomCategory { ROOM_A, ROOM_B, ROOM_C, ROOM_D }
    public BulletRoomCategory RoomIdentifier;
    public bool originalEntry;
    public int visualSteps;
    public IEnumerator running;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public void TriggerBulletmanEnding()
    {
        originalEntry = true;
        if (RoomIdentifier == BulletRoomCategory.ROOM_D)
        {
            GameStatsManager.Instance.SetCharacterSpecificFlag(CharacterSpecificGungeonFlags.KILLED_PAST, true);
            StartCoroutine(TriggerBulletmanEnding_CR());
        }
    }

    public IEnumerator TriggerBulletmanEnding_CR()
    {
        visualSteps++;
        yield return "ending-art";
        visualSteps++;
        yield return "credits";
    }

    public void StartCoroutine(IEnumerator routine)
    {
        running = routine;
        running.MoveNext();
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class GunonReplayLease
        {
            public int Generation, Token;
            public bool EndingHandedOff, EndingFailed;
        }

        private readonly Dictionary<int, GunonReplayLease> gunonReplayLeases = new Dictionary<int, GunonReplayLease>();
        private int gunonReplayMoveNextDepth;
        private long gunonReplayEndingHandoffs, gunonReplayEndingFailures;
        private bool pastSceneApplyingControl;
        private static readonly MethodInfo GunonEndingRoutine = typeof(BulletPastRoomController).GetMethod("TriggerBulletmanEnding_CR");
        private void LogBoth(string message) { }
        private static IEnumerator ResumeGunonEnding(IEnumerator ending)
        {
            yield return ending.Current;
            while (ending.MoveNext()) yield return ending.Current;
        }
        public void BeginGunonStandIn()
        {
            gunonReplayLeases.Add(1, new GunonReplayLease { Generation = 1, Token = 1 });
            gunonReplayMoveNextDepth = 1;
        }
        public void EndGunonStep() { gunonReplayMoveNextDepth = 0; }
        public long GunonHandoffs() { return gunonReplayEndingHandoffs; }
    }
}

internal static class BulletPastProgressTests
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
        string order = arguments.Length == 0 ? "gunon-first" : arguments[0];
        MethodInfo sessionRole = typeof(GameStatsManager).GetMethod("SetCharacterSpecificFlag",
            new[] { typeof(CharacterSpecificGungeonFlags), typeof(bool) });
        MethodInfo explicitRole = typeof(GameStatsManager).GetMethod("SetCharacterSpecificFlag",
            new[] { typeof(PlayableCharacters), typeof(CharacterSpecificGungeonFlags), typeof(bool) });
        MethodInfo world = typeof(GameStatsManager).GetMethod("SetFlag");
        CodeInstruction[] calls = { new CodeInstruction(OpCodes.Callvirt, sessionRole), new CodeInstruction(OpCodes.Callvirt, explicitRole),
            new CodeInstruction(OpCodes.Callvirt, world), new CodeInstruction(OpCodes.Ret) };
        CodeInstruction[] rewritten = EtgMultiplayerPlugin.PersonalCharacterProgressTranspiler(calls).ToArray();
        Check(rewritten[0].Calls(typeof(EtgMultiplayerPlugin).GetMethod("SetPersonalCharacterProgressFlag"))
            && rewritten[1].Calls(explicitRole) && rewritten[2].Calls(world) && rewritten[3].opcode == OpCodes.Ret,
            "bullet-personal-matcher-keeps-native-two-parameter-contract");
        Harmony harmony = new Harmony("etgm.690.bullet." + order);
        MethodInfo entry = typeof(BulletPastRoomController).GetMethod("TriggerBulletmanEnding");
        harmony.Patch(entry, transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PersonalCharacterProgressTranspiler"));
        string first = order == "gunon-first" ? "GunonClientEndingPrefix" : "PastSceneClientDirectorPrefix";
        string second = order == "gunon-first" ? "PastSceneClientDirectorPrefix" : "GunonClientEndingPrefix";
        harmony.Patch(entry, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), first) { priority = Priority.First });
        harmony.Patch(entry, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), second) { priority = Priority.Last });
        harmony.Patch(typeof(FakeActor).GetMethod("Rewards"),
            transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BossFlagProgressTranspiler"));
        harmony.Patch(AccessTools.EnumeratorMoveNext(typeof(FakeHellDirector).GetMethod("OnDeathExplosionsCR")),
            transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PersonalCharacterProgressTranspiler"));
        Check(Harmony.GetPatchInfo(entry).Prefixes.Count == 2 && Harmony.GetPatchInfo(entry).Transpilers.Count == 1
            && Harmony.GetPatchInfo(AccessTools.EnumeratorMoveNext(typeof(BulletPastRoomController).GetMethod("TriggerBulletmanEnding_CR"))) == null,
            "bullet-real-harmony-patches-ordinary-entry-not-visual-coroutine");

        UnityEngine.Time.unscaledTime = 0f;
        EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
        GameStatsManager hostStats = new GameStatsManager { sessionCharacter = PlayableCharacters.Bullet, pasts = 6f, meta = 8f };
        host.Activate(hostStats);
        host.AddPeer(1, 1, 101u, 0f, true);
        host.AddPeer(2, 2, 102u, 0f, true);
        host.AddPeer(3, 3, 103u, 0f, true);
        host.AddPeer(4, 0, 104u, 0f, true);
        host.AddPeer(5, 4, 105u, 8f, true);
        host.AddPeer(6, 4, 106u, 0f, false);
        foreach (BulletPastRoomController.BulletRoomCategory category in new[] {
            BulletPastRoomController.BulletRoomCategory.ROOM_A, BulletPastRoomController.BulletRoomCategory.ROOM_B,
            BulletPastRoomController.BulletRoomCategory.ROOM_C })
            new BulletPastRoomController { RoomIdentifier = category }.TriggerBulletmanEnding();
        Check(hostStats.characterWrites.Count == 0 && hostStats.writes.Count == 0 && host.sent.Count == 0,
            "native-room-a-b-c-gates-do-not-award-bullet-ledger");
        FakeActor actor = new FakeActor { flag = GungeonFlags.BOSSKILLED_BULLET_PAST };
        actor.Rewards(hostStats); actor.Rewards(hostStats);
        Check(hostStats.writes.Count == 1 && hostStats.characterWrites.Count == 0 && hostStats.metaCalls == 0 && host.sent.Count == 3,
            "bullet-actor-world-is-not-role-or-past-stat");
        BulletPastRoomController director = new BulletPastRoomController { RoomIdentifier = BulletPastRoomController.BulletRoomCategory.ROOM_D };
        director.TriggerBulletmanEnding();
        Check(director.originalEntry && director.visualSteps == 1 && director.running != null,
            "native-room-d-writes-before-starting-visual-coroutine");
        Check(hostStats.characterWrites.Count == 1 && hostStats.characterWrites[0].character == PlayableCharacters.Bullet
            && hostStats.characterWrites[0].flag == CharacterSpecificGungeonFlags.KILLED_PAST,
            "host-original-two-parameter-call-uses-own-session-bullet");
        Check(hostStats.pasts == 6f && hostStats.meta == 8f && hostStats.metaCalls == 0 && hostStats.writes.Count == 1,
            "bullet-ending-does-not-invent-stat-or-second-world");
        Check(hostStats.eventsAtCharacterWrite.SequenceEqual(new[] { 3 })
            && host.writesAtSend.SequenceEqual(new[] { 1, 1, 1, 1, 1, 1 }), "bullet-facts-follow-their-own-original-writer");
        byte[][] firstPackets = host.sent.Where(packet => BitConverter.ToUInt32(packet, 12) == 101u).ToArray();
        Check(host.sent.Count == 6 && host.destinations.All(target => target.id >= 1 && target.id <= 3),
            "bullet-two-facts-target-fixed-live-audience");
        Check(firstPackets.Length == 2 && firstPackets.Select(packet => packet[5]).SequenceEqual(new byte[] { 0, 10 })
            && firstPackets.Select(packet => BitConverter.ToInt32(packet, 16)).SequenceEqual(new[] { 18006, 1000 }),
            "bullet-world-and-personal-role-have-distinct-values-and-kinds");
        Check(firstPackets.Length == 2, "bullet-two-original-facts-exist");
        if (firstPackets.Length != 2) return 1;
        Check(firstPackets.All(packet => packet.Length == 20 && packet[7] == 255 && EtgMultiplayerPlugin.Valid(packet)),
            "bullet-facts-keep-current-e9-layout");
        Check(director.running.MoveNext() && !director.running.MoveNext() && director.visualSteps == 2
            && host.sent.Count == 6 && hostStats.metaCalls == 0, "bullet-visual-tail-does-not-add-ledger-writers");

        EtgMultiplayerPlugin client = new EtgMultiplayerPlugin();
        GameStatsManager clientStats = new GameStatsManager { sessionCharacter = PlayableCharacters.Soldier,
            pasts = 9f, meta = 12f, alternateCostume = true, temporaryEevee = true };
        client.Client(101u); client.Activate(clientStats);
        clientStats.SetCharacterSpecificFlag(PlayableCharacters.Guide, CharacterSpecificGungeonFlags.KILLED_PAST, true);
        clientStats.characterWrites.Clear(); clientStats.writes.Clear(); clientStats.flags.Clear(); clientStats.achievements = 0;
        BulletPastRoomController localDirector = new BulletPastRoomController { RoomIdentifier = BulletPastRoomController.BulletRoomCategory.ROOM_D };
        localDirector.TriggerBulletmanEnding();
        Check(!localDirector.originalEntry && localDirector.visualSteps == 0 && clientStats.characterWrites.Count == 0,
            "existing-pastscene-prefix-rejects-normal-client-bullet-entry");
        client.BeginGunonStandIn();
        BulletPastRoomController replay = new BulletPastRoomController { RoomIdentifier = BulletPastRoomController.BulletRoomCategory.ROOM_D };
        replay.TriggerBulletmanEnding();
        Check(!replay.originalEntry && clientStats.characterWrites.Count == 0 && clientStats.writes.Count == 0
            && client.sent.Count == 0, "both-prefix-orders-keep-gunon-replay-away-from-native-role-writer");
        Console.WriteLine("BULLET_PREFIX_OBSERVED order=" + order + " visualSteps=" + replay.visualSteps + " handoffs=" + client.GunonHandoffs());
        Check(replay.visualSteps == 1 && client.GunonHandoffs() == 1,
            "installed-harmonyx-runs-both-prefixes-before-skipping-original-writer");
        client.EndGunonStep();
        client.Deliver(firstPackets[0]);
        Check(clientStats.writes.SequenceEqual(new[] { GungeonFlags.BOSSKILLED_BULLET_PAST })
            && clientStats.characterWrites.Count == 0 && clientStats.metaCalls == 0, "bullet-world-alone-never-infers-personal-role");
        client.Deliver(firstPackets[1]);
        Check(clientStats.characterFlags.ContainsKey(PlayableCharacters.Soldier), "bullet-consumer-writes-client-own-session-role");
        if (!clientStats.characterFlags.ContainsKey(PlayableCharacters.Soldier)) return 1;
        Check(clientStats.characterWrites.Count == 1 && clientStats.characterWrites[0].character == PlayableCharacters.Soldier
            && !clientStats.characterFlags.ContainsKey(PlayableCharacters.Bullet)
            && clientStats.characterFlags[PlayableCharacters.Guide].Contains(CharacterSpecificGungeonFlags.KILLED_PAST),
            "bullet-consumer-does-not-force-host-bullet-or-overwrite-old-history");
        Check(clientStats.characterFlags[PlayableCharacters.Soldier].Contains(CharacterSpecificGungeonFlags.KILLED_PAST_ALTERNATE_COSTUME)
            && clientStats.flags.Contains(GungeonFlags.FLAG_EEVEE_UNLOCKED)
            && clientStats.flags.Contains(GungeonFlags.ITEMSPECIFIC_ALTERNATE_GUNS_UNLOCKED),
            "personal-bullet-writer-evaluates-client-own-side-effects");
        Check(clientStats.writes.Count == 3 && clientStats.achievements == 3 && clientStats.metaCalls == 0
            && clientStats.pasts == 9f && clientStats.meta == 12f && client.Applied() == 2 && client.sent.Count == 2,
            "bullet-two-ledgers-do-not-invent-past-increment");
        foreach (byte[] packet in firstPackets.Reverse()) client.Deliver(packet);
        Check(clientStats.characterWrites.Count == 1 && clientStats.writes.Count == 3 && clientStats.metaCalls == 0
            && client.sent.Count == 4 && client.sent.All(packet => packet.Length == 12 && packet[4] == 0xEA),
            "bullet-duplicates-only-repeat-acks");

        EtgMultiplayerPlugin secondClient = new EtgMultiplayerPlugin();
        GameStatsManager secondStats = new GameStatsManager { sessionCharacter = PlayableCharacters.CoopCultist,
            sessionActive = false, pasts = 3f, alternateCostume = true, temporaryEevee = true, secondaryAlternateCostume = false };
        secondClient.Client(102u); secondClient.Activate(secondStats);
        foreach (byte[] packet in host.sent.Where(packet => BitConverter.ToUInt32(packet, 12) == 102u)) secondClient.Deliver(packet);
        Check(secondStats.characterFlags.ContainsKey(PlayableCharacters.CoopCultist)
            && !secondStats.characterFlags.ContainsKey(PlayableCharacters.Bullet)
            && !secondStats.flags.Contains(GungeonFlags.FLAG_EEVEE_UNLOCKED), "cultist-own-session-keeps-original-no-eevee-branch");
        Check(!secondStats.characterFlags[PlayableCharacters.CoopCultist].Contains(CharacterSpecificGungeonFlags.KILLED_PAST_ALTERNATE_COSTUME)
            && !secondStats.flags.Contains(GungeonFlags.ITEMSPECIFIC_ALTERNATE_GUNS_UNLOCKED),
            "cultist-costume-uses-own-secondary-not-primary-or-host");
        Check(secondStats.metaCalls == 0 && secondStats.pasts == 3f && secondClient.Applied() == 2 && secondClient.sent.Count == 2,
            "no-stat-session-does-not-block-native-personal-history-writer");
        byte[] wrongBinding = (byte[])firstPackets[1].Clone(); Array.Copy(BitConverter.GetBytes(40u), 0, wrongBinding, 8, 4);
        secondClient.Deliver(wrongBinding);
        Check(secondStats.characterWrites.Count == 1 && secondClient.sent.Count == 2, "wrong-binding-does-not-apply-bullet-fact");

        host.Activate(hostStats); host.AddPeer(7, 4, 107u, 0f, true); host.ClearSent();
        UnityEngine.Time.unscaledTime = 0.36f; host.Tick();
        Check(host.sent.Count == 6 && host.destinations.All(target => target.id >= 1 && target.id <= 3),
            "bullet-retry-does-not-replay-to-late-joiner");
        host.Ack(EtgMultiplayerPlugin.AckPacket(2u, 10), 1, 101u);
        host.Ack(EtgMultiplayerPlugin.AckPacket(2u, 10), 1, 101u); host.ClearSent();
        UnityEngine.Time.unscaledTime = 0.8f; host.Tick();
        Check(host.sent.Count(packet => packet[5] == 10) == 2 && host.Pending() == 2, "bullet-duplicate-ack-retires-only-one-recipient");
        host.Ack(EtgMultiplayerPlugin.AckPacket(2u, 10), 2, 102u); host.Ack(EtgMultiplayerPlugin.AckPacket(2u, 10), 3, 103u);
        Check(host.Pending() == 1, "bullet-personal-acks-do-not-retire-world-fact");
        host.Rebind(1, 201u); host.RemovePeer(2); host.RemovePeer(3); host.ClearSent();
        UnityEngine.Time.unscaledTime = 1.2f; host.Tick();
        Check(host.Pending() == 0 && host.sent.Count == 0, "bullet-rebound-or-left-recipients-do-not-inherit-old-facts");

        EtgMultiplayerPlugin hellHost = new EtgMultiplayerPlugin(); GameStatsManager hellStats = new GameStatsManager { sessionCharacter = PlayableCharacters.Robot };
        hellHost.Activate(hellStats); hellHost.AddPeer(1, 1, 101u, 0f, true);
        FakeHellDirector hell = new FakeHellDirector { deathComplete = true, clockhairComplete = true };
        hell.OnDeathExplosionsCR().MoveNext();
        Check(hellHost.sent.Count == 1 && hellHost.sent[0][5] == 2 && BitConverter.ToInt32(hellHost.sent[0], 16) == 1100,
            "renamed-personal-matcher-keeps-real-hell-source-kind2");
        EtgMultiplayerPlugin hellClient = new EtgMultiplayerPlugin(); GameStatsManager hellClientStats = new GameStatsManager { sessionCharacter = PlayableCharacters.Guide };
        hellClient.Client(101u); hellClient.Activate(hellClientStats); hellClient.Deliver(hellHost.sent[0]);
        Check(hellClientStats.characterFlags[PlayableCharacters.Guide].Contains(CharacterSpecificGungeonFlags.CLEARED_BULLET_HELL)
            && !hellClientStats.characterFlags[PlayableCharacters.Guide].Contains(CharacterSpecificGungeonFlags.KILLED_PAST),
            "hell1100-remains-own-session-not-bullet1000");
        EtgMultiplayerPlugin offline = new EtgMultiplayerPlugin(); GameStatsManager offlineStats = new GameStatsManager { sessionCharacter = PlayableCharacters.Robot };
        offline.Started(false); offline.Activate(offlineStats);
        new BulletPastRoomController { RoomIdentifier = BulletPastRoomController.BulletRoomCategory.ROOM_D }.TriggerBulletmanEnding();
        Check(offlineStats.characterFlags.ContainsKey(PlayableCharacters.Robot) && offlineStats.metaCalls == 0 && offline.sent.Count == 0,
            "offline-bullet-retains-original-two-parameter-role-not-fixed-bullet");

        byte[] validRole = EtgMultiplayerPlugin.Event(60u, 101u, (GungeonFlags)1000); validRole[5] = 10;
        Check(EtgMultiplayerPlugin.Valid(validRole) && EtgMultiplayerPlugin.Valid(EtgMultiplayerPlugin.AckPacket(60u, 10)),
            "bullet-kind-and-ack-valid-in-current-union");
        Check(new[] { 0, 25, 50, 1001, 1100, 18005, 18006 }.All(value => {
            byte[] packet = (byte[])validRole.Clone(); Array.Copy(BitConverter.GetBytes(value), 0, packet, 16, 4);
            return !EtgMultiplayerPlugin.Valid(packet);
        }), "bullet-kind-only-accepts-original1000");
        Check(Enumerable.Range(11, 245).All(kind => {
            byte[] packet = (byte[])validRole.Clone(); packet[5] = (byte)kind;
            return !EtgMultiplayerPlugin.Valid(packet) && !EtgMultiplayerPlugin.Valid(EtgMultiplayerPlugin.AckPacket(60u, (byte)kind));
        }), "higher-event-and-ack-kinds-rejected");
        Check(new byte[] { 155, 224, 225, 226, 227, 228, 229, 230, 231, 233 }.All(revision => {
            byte[] packet = (byte[])validRole.Clone(); packet[7] = revision; return !EtgMultiplayerPlugin.Valid(packet);
        }), "bullet-does-not-mix-with-other-candidate-revisions");
        Check(WireProtocol.Revision == 255 && WireProtocol.CompatibilityRevision == 280 && WireProtocol.ScopeOf(0xE9) == WireProtocol.ScopeRun
            && WireProtocol.ScopeOf(0xEA) == WireProtocol.ScopeRun, "bullet-keeps-existing-run-scope");
        Console.WriteLine("BULLET_PAST_PROGRESS order=" + order + " checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
