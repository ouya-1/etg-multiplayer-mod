using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using EtgMultiplayer;
using HarmonyLib;

public sealed class GameManager
{
    public enum LevelOverrideState { NONE, CHARACTER_PAST }
    public static GameManager Instance = new GameManager();
    public static bool IsCoopPast = true;
    public bool IsFoyer, IsLoadingLevel;
    public object PrimaryPlayer = new object();
    public object SecondaryPlayer;
    public LevelOverrideState CurrentLevelOverrideState = LevelOverrideState.CHARACTER_PAST;
}

public sealed class CoopPastController
{
    public readonly List<IEnumerator> routines = new List<IEnumerator>();
    public int originalStarts, originalUpdates, narrativeSteps, coroutineStarts;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Start()
    {
        originalStarts++;
        StartCoroutine(HandleIntro());
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Update() { originalUpdates++; }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public IEnumerator HandleIntro()
    {
        yield return null;
        GameStatsManager.Instance.SetFlag(GungeonFlags.COOP_PAST_REACHED, true);
        GameStatsManager.Instance.SetFlag(GungeonFlags.ITEMSPECIFIC_SUNLIGHT_SPEAR_UNLOCK, true);
        yield return null;
        narrativeSteps++;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public IEnumerator HandleOutro() { yield return null; }

    public void StartCoroutine(IEnumerator routine)
    {
        coroutineStarts++;
        if (routine.MoveNext()) routines.Add(routine);
    }

    public void NextFrame()
    {
        foreach (IEnumerator routine in routines.ToArray())
            if (!routine.MoveNext()) routines.Remove(routine);
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class ArrivalFloorDescriptor { public string scene = "fs_coop"; }
        private ArrivalFloorDescriptor currentFloorDescriptor = new ArrivalFloorDescriptor();
        private bool hosting = true;
        private static void LogBoth(string message) { }
        public void InstallArrivalLifecycle(Harmony harmony) { InstallCoopPastDuelHooks(harmony); }
        public void ArrivalClient(uint binding) { Client(binding); hosting = false; }
    }
}

internal static class CultistArrivalProgressTests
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
        string order = arguments[0];
        Harmony harmony = new Harmony("etgm-cultist-arrival-" + order);
        EtgMultiplayerPlugin installer = new EtgMultiplayerPlugin();
        if (order == "duel-first") installer.InstallArrivalLifecycle(harmony);
        harmony.Patch(AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(CoopPastController), "HandleIntro")),
            transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BossFlagProgressTranspiler"));
        if (order == "world-first") installer.InstallArrivalLifecycle(harmony);

        GungeonFlags[] arrivalFlags = { GungeonFlags.COOP_PAST_REACHED, GungeonFlags.ITEMSPECIFIC_SUNLIGHT_SPEAR_UNLOCK };
        EtgMultiplayerPlugin alone = new EtgMultiplayerPlugin();
        GameStatsManager aloneStats = new GameStatsManager();
        alone.Activate(aloneStats);
        CoopPastController aloneDirector = new CoopPastController();
        aloneDirector.Start();
        Check(aloneDirector.originalStarts == 0 && aloneDirector.coroutineStarts == 1
            && aloneDirector.routines.Count == 1 && aloneStats.writes.Count == 0 && alone.sent.Count == 0,
            "suppressed-host-start-keeps-one-yield-before-either-arrival-flag");
        aloneDirector.NextFrame();
        Check(aloneStats.writes.SequenceEqual(arrivalFlags) && aloneDirector.routines.Count == 0
            && GameManager.Instance.SecondaryPlayer == null && alone.sent.Count == 0,
            "arrival-does-not-require-another-connected-player-or-native-secondary");
        Check(aloneStats.characterWrites.Count == 0 && aloneStats.metaCalls == 0
            && aloneDirector.narrativeSteps == 0, "arrival-does-not-award-cultist-completion-or-past-count");
        for (int step = 0; step < 3; step++)
        {
            aloneDirector.Update();
            aloneDirector.HandleIntro();
            aloneDirector.NextFrame();
        }
        Check(aloneStats.writes.Count == 2 && aloneDirector.coroutineStarts == 1
            && aloneDirector.originalUpdates == 0, "existing-update-and-intro-prefixes-do-not-restart-arrival");

        EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
        GameStatsManager hostStats = new GameStatsManager { sessionCharacter = PlayableCharacters.Pilot, pasts = 6f, meta = 9f };
        hostStats.flags.Add(GungeonFlags.COOP_PAST_REACHED);
        host.Activate(hostStats);
        host.AddPeer(1, 1, 101u, 0f, true);
        host.AddPeer(2, 2, 102u, 0f, true);
        host.AddPeer(3, 3, 103u, 0f, true);
        host.AddPeer(4, 0, 104u, 0f, true);
        host.AddPeer(5, 2, 105u, 8f, true);
        host.AddPeer(6, 3, 106u, 0f, false);
        CoopPastController director = new CoopPastController();
        director.Start();
        Check(hostStats.writes.Count == 0 && host.sent.Count == 0, "host-does-not-publish-during-first-yield");
        director.NextFrame();
        Check(hostStats.writes.SequenceEqual(arrivalFlags) && host.sent.Count == 6 && host.Pending() == 2,
            "already-unlocked-host-still-publishes-two-facts-to-three-present-peers");
        if (host.sent.Count != 6) return 1;
        Check(host.writesAtSend.SequenceEqual(new[] { 1, 1, 1, 2, 2, 2 })
            && host.sent.Take(3).All(packet => BitConverter.ToInt32(packet, 16) == 100000)
            && host.sent.Skip(3).All(packet => BitConverter.ToInt32(packet, 16) == 177000),
            "original-world-writer-precedes-each-publication-in-original-order");
        Check(host.sent.All(packet => packet.Length == 20 && packet[4] == 0xE9 && packet[5] == 0
            && packet[6] == 0 && packet[7] == 233 && EtgMultiplayerPlugin.Valid(packet))
            && host.destinations.All(target => target.id >= 1 && target.id <= 3),
            "arrival-uses-existing-world-event-and-ready-recipient-contract");
        Check(hostStats.characterWrites.Count == 0 && hostStats.metaCalls == 0
            && hostStats.pasts == 6f && hostStats.meta == 9f, "host-keeps-other-ledgers-untouched");
        byte[][] packets = host.sent.Where(packet => BitConverter.ToUInt32(packet, 12) == 101u).ToArray();

        EtgMultiplayerPlugin client = new EtgMultiplayerPlugin();
        GameStatsManager clientStats = new GameStatsManager { sessionCharacter = PlayableCharacters.Robot, sessionActive = false };
        clientStats.flags.Add(GungeonFlags.TUTORIAL_COMPLETED);
        client.ArrivalClient(101u);
        client.Activate(clientStats);
        CoopPastController clientDirector = new CoopPastController();
        clientDirector.Start();
        clientDirector.NextFrame();
        Check(clientDirector.originalStarts == 0 && clientDirector.coroutineStarts == 0
            && clientStats.writes.Count == 0 && client.sent.Count == 0, "client-start-never-produces-local-arrival-writes");
        Check(clientDirector.HandleIntro() == null && clientStats.writes.Count == 0,
            "existing-client-intro-factory-stays-suppressed");
        client.Deliver(packets[1]);
        Check(clientStats.writes.SequenceEqual(new[] { GungeonFlags.ITEMSPECIFIC_SUNLIGHT_SPEAR_UNLOCK })
            && !clientStats.flags.Contains(GungeonFlags.COOP_PAST_REACHED), "sunlight-fact-does-not-infer-reach-fact");
        client.Deliver(packets[0]);
        Check(clientStats.writes.SequenceEqual(arrivalFlags.Reverse()) && clientStats.flags.Contains(GungeonFlags.TUTORIAL_COMPLETED)
            && clientStats.achievements == 2 && client.Applied() == 2 && client.sent.Count == 2,
            "client-consumes-own-two-original-world-writes-and-keeps-unrelated-history");
        Check(clientStats.characterWrites.Count == 0 && clientStats.metaCalls == 0,
            "client-arrival-needs-no-stat-session-and-never-infers-completion");
        foreach (byte[] packet in packets) client.Deliver(packet);
        Check(clientStats.writes.Count == 2 && clientStats.achievements == 2 && client.sent.Count == 4
            && client.sent.All(packet => packet.Length == 12 && packet[4] == 0xEA && packet[5] == 0),
            "duplicate-world-facts-only-repeat-existing-acks");
        byte[] wrongBinding = EtgMultiplayerPlugin.Event(70u, 102u, GungeonFlags.COOP_PAST_REACHED);
        client.Deliver(wrongBinding);
        Check(clientStats.writes.Count == 2 && client.sent.Count == 4, "wrong-binding-does-not-inherit-another-account-fact");

        host.Activate(hostStats);
        host.AddPeer(7, 4, 107u, 0f, true);
        host.ClearSent();
        UnityEngine.Time.unscaledTime = 0.36f;
        host.Tick();
        Check(host.sent.Count == 6 && host.destinations.All(target => target.id >= 1 && target.id <= 3),
            "arrival-retry-keeps-fixed-audience-not-late-joiners");
        host.Ack(EtgMultiplayerPlugin.AckPacket(1u), 1, 101u);
        host.Ack(EtgMultiplayerPlugin.AckPacket(1u), 1, 101u);
        host.ClearSent();
        UnityEngine.Time.unscaledTime = 0.8f;
        host.Tick();
        Check(host.sent.Count == 5 && host.sent.Count(packet => BitConverter.ToUInt32(packet, 8) == 1u) == 2
            && host.Pending() == 2, "duplicate-ack-retires-only-its-recipient-and-event");
        host.Ack(EtgMultiplayerPlugin.AckPacket(1u), 2, 102u);
        host.Ack(EtgMultiplayerPlugin.AckPacket(1u), 3, 103u);
        Check(host.Pending() == 1, "reach-acks-do-not-retire-sunlight");
        host.Rebind(1, 201u);
        host.RemovePeer(2);
        host.RemovePeer(3);
        host.ClearSent();
        UnityEngine.Time.unscaledTime = 1.2f;
        host.Tick();
        Check(host.Pending() == 0 && host.sent.Count == 0, "departed-and-rebound-recipients-do-not-inherit-old-arrival");

        EtgMultiplayerPlugin nativeAllowed = new EtgMultiplayerPlugin();
        GameStatsManager nativeStats = new GameStatsManager();
        nativeAllowed.Activate(nativeStats);
        nativeAllowed.AddPeer(1, 1, 101u, 0f, true);
        GameManager.Instance.IsLoadingLevel = true;
        CoopPastController nativeDirector = new CoopPastController();
        nativeDirector.Start();
        Check(nativeDirector.originalStarts == 1 && nativeDirector.coroutineStarts == 1
            && nativeStats.writes.Count == 0, "existing-nonsuppressed-start-retains-original-first-yield");
        nativeDirector.NextFrame();
        Check(nativeStats.writes.SequenceEqual(arrivalFlags) && nativeAllowed.sent.Count == 2
            && nativeDirector.routines.Count == 1 && nativeDirector.narrativeSteps == 0,
            "allowed-native-movenext-is-a-live-alternative-world-source-not-a-second-start-source");
        nativeDirector.NextFrame();
        Check(nativeStats.writes.Count == 2 && nativeAllowed.sent.Count == 2 && nativeDirector.narrativeSteps == 1,
            "original-second-yield-and-narrative-do-not-reemit-arrival");
        GameManager.Instance.IsLoadingLevel = false;

        EtgMultiplayerPlugin offline = new EtgMultiplayerPlugin();
        GameStatsManager offlineStats = new GameStatsManager();
        offline.Started(false);
        offline.Activate(offlineStats);
        CoopPastController offlineDirector = new CoopPastController();
        offlineDirector.Start();
        offlineDirector.NextFrame();
        Check(offlineDirector.originalStarts == 1 && offlineStats.writes.SequenceEqual(arrivalFlags)
            && offline.sent.Count == 0, "offline-keeps-original-local-writes-without-broadcast");
        EtgMultiplayerPlugin.Instance = null;
        GameStatsManager missingPluginStats = new GameStatsManager();
        GameStatsManager.Instance = missingPluginStats;
        CoopPastController missingPluginDirector = new CoopPastController();
        missingPluginDirector.Start();
        missingPluginDirector.NextFrame();
        Check(missingPluginDirector.originalStarts == 1 && missingPluginStats.writes.SequenceEqual(arrivalFlags),
            "no-plugin-preserves-original-start-and-world-writer");

        client.Activate(clientStats);
        client.Epoch(12u);
        client.Deliver(packets[0]);
        Check(clientStats.writes.Count == 3 && client.Applied() == 1,
            "existing-new-run-resets-local-dedup-not-account-history");
        Check(arrivalFlags.All(flag => EtgMultiplayerPlugin.Valid(EtgMultiplayerPlugin.Event(90u, 101u, flag)))
            && !EtgMultiplayerPlugin.Valid(EtgMultiplayerPlugin.Event(90u, 101u, (GungeonFlags)1000)),
            "arrival-world-values-do-not-admit-cultist-role1000");
        Check(new[] { 19705, 30023, 18001, 18002, 18003, 18004, 18005, 18006 }.All(value =>
            EtgMultiplayerPlugin.Valid(EtgMultiplayerPlugin.Event(91u, 101u, (GungeonFlags)value))),
            "existing-super-and-six-past-world-values-remain-valid");
        Check(Enumerable.Range(1, 9).All(kind => {
            byte[] packet = EtgMultiplayerPlugin.Event(92u, 101u, (GungeonFlags)(kind == 1 ? 1100 : kind == 2 ? 25 : kind == 4 ? 50 : 1000));
            packet[5] = (byte)kind;
            return EtgMultiplayerPlugin.Valid(packet) && EtgMultiplayerPlugin.Valid(EtgMultiplayerPlugin.AckPacket(92u, (byte)kind));
        }), "existing-personal-fixed-role-and-stat-kinds-remain-valid");
        Check(Enumerable.Range(10, 246).All(kind => {
            byte[] packet = EtgMultiplayerPlugin.Event(93u, 101u, GungeonFlags.COOP_PAST_REACHED);
            packet[5] = (byte)kind;
            return !EtgMultiplayerPlugin.Valid(packet) && !EtgMultiplayerPlugin.Valid(EtgMultiplayerPlugin.AckPacket(93u, (byte)kind));
        }), "arrival-adds-no-kind-or-ack-variant");
        Check(new byte[] { 155, 215, 221, 223, 224, 228, 229, 230, 231, 232, 234 }.All(revision => {
            byte[] packet = (byte[])packets[0].Clone(); packet[7] = revision;
            return !EtgMultiplayerPlugin.Valid(packet);
        }), "arrival-does-not-mix-candidate-revisions");
        Check(WireProtocol.Revision == 233 && WireProtocol.ScopeOf(0xE9) == WireProtocol.ScopeRun
            && WireProtocol.ScopeOf(0xEA) == WireProtocol.ScopeRun, "arrival-preserves-existing-run-scope");
        Console.WriteLine("CULTIST_ARRIVAL_PROGRESS order=" + order + " checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
