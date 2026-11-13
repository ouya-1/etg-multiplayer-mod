using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using EtgMultiplayer;
using HarmonyLib;
using UnityEngine;

namespace UnityEngine
{
    public class Component
    {
        public GameObject gameObject = new GameObject();
        public T GetComponent<T>() where T : class { return null; }
    }
    public sealed class GameObject
    {
        public T GetComponent<T>() where T : class { return null; }
    }
}

public sealed class AIActor : Component { }
public sealed class HellDraggerArbitrary { public GameObject HellDragVFX; }

public sealed class LichDeathController : Component
{
    public bool doubleLich, otherLiveBoss, originalEntry, finalDeath;
    public GameObject HellDragVFX;
    public IEnumerator ending;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public void OnBossDeath()
    {
        originalEntry = true;
        finalDeath = doubleLich && !otherLiveBoss;
        if (finalDeath)
        {
            ending = HandleDoubleLichPostDeathCR();
            ending.MoveNext();
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public IEnumerator HandleDoubleLichPostDeathCR()
    {
        GameStatsManager.Instance.SetFlag(GungeonFlags.GUNSLINGER_PAST_KILLED, true);
        GameStatsManager.Instance.SetFlag(GungeonFlags.GUNSLINGER_UNLOCKED, true);
        yield return "explosions";
        yield return "credits";
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class PastSceneBody { public AIActor Actor; public GameObject Root; }
        private bool pastSceneActive;
        private readonly Dictionary<int, PastSceneBody> pastSceneBodies = new Dictionary<int, PastSceneBody>();
        private readonly HashSet<GameObject> pastSceneVfxPrefabs = new HashSet<GameObject>();
        private bool TryFindEnemyActor(AIActor actor, out int id) { id = 0; return false; }
        private void RegisterPastSceneObject(GameObject root, string name) { }
        private static void LogBoth(string message) { }
    }
}

internal static class GunslingerPastFlagTests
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
        Harmony harmony = new Harmony("etgm-gunslinger-flags-" + order);
        if (order == "prefix-first") harmony.Patch(typeof(LichDeathController).GetMethod("OnBossDeath"),
            prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PastSceneDeathPrefix"));
        harmony.Patch(AccessTools.EnumeratorMoveNext(typeof(LichDeathController).GetMethod("HandleDoubleLichPostDeathCR")),
            transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BossFlagProgressTranspiler"));
        if (order == "world-first") harmony.Patch(typeof(LichDeathController).GetMethod("OnBossDeath"),
            prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PastSceneDeathPrefix"));

        EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
        GameStatsManager hostStats = new GameStatsManager { sessionCharacter = PlayableCharacters.Pilot, meta = 4f, pasts = 3f };
        hostStats.flags.Add(GungeonFlags.GUNSLINGER_UNLOCKED);
        host.Activate(hostStats);
        host.AddPeer(1, 1, 101u, 0f, true);
        host.AddPeer(2, 2, 102u, 0f, true);
        host.AddPeer(3, 3, 103u, 0f, true);
        host.AddPeer(4, 0, 104u, 0f, true);
        host.AddPeer(5, 2, 105u, 8f, true);
        host.AddPeer(6, 3, 106u, 0f, false);
        LichDeathController ordinary = new LichDeathController();
        ordinary.OnBossDeath();
        Check(ordinary.originalEntry && !ordinary.finalDeath && ordinary.ending == null
            && hostStats.writes.Count == 0 && host.sent.Count == 0, "ordinary-lich-does-not-publish-gunslinger-flags");
        LichDeathController first = new LichDeathController { doubleLich = true, otherLiveBoss = true };
        first.OnBossDeath();
        Check(first.originalEntry && !first.finalDeath && first.ending == null && host.sent.Count == 0,
            "first-double-body-with-live-other-boss-does-not-publish");
        LichDeathController factoryOnly = new LichDeathController { doubleLich = true };
        IEnumerator unstarted = factoryOnly.HandleDoubleLichPostDeathCR();
        Check(unstarted != null && hostStats.writes.Count == 0 && host.sent.Count == 0,
            "constructing-final-iterator-is-not-an-award");
        LichDeathController final = new LichDeathController { doubleLich = true };
        final.OnBossDeath();
        GungeonFlags[] flags = { GungeonFlags.GUNSLINGER_PAST_KILLED, GungeonFlags.GUNSLINGER_UNLOCKED };
        Check(final.originalEntry && final.finalDeath && final.ending != null && (string)final.ending.Current == "explosions"
            && hostStats.writes.SequenceEqual(flags), "last-body-writes-both-original-flags-before-first-yield");
        Check(host.sent.Count == 6 && host.Pending() == 2, "already-unlocked-host-publishes-two-facts-to-three-present-peers");
        if (host.sent.Count != 6) return 1;
        Check(host.writesAtSend.SequenceEqual(new[] { 1, 1, 1, 2, 2, 2 })
            && host.sent.Take(3).All(packet => BitConverter.ToInt32(packet, 16) == 52001)
            && host.sent.Skip(3).All(packet => BitConverter.ToInt32(packet, 16) == 52000),
            "each-original-write-precedes-publication-in-native-order");
        Check(host.sent.All(packet => packet.Length == 20 && packet[4] == 0xE9 && packet[5] == 0 && packet[7] == 255
            && EtgMultiplayerPlugin.Valid(packet)) && host.destinations.All(target => target.id >= 1 && target.id <= 3),
            "original-flags-use-existing-world-union-and-recipient-contract");
        Check(hostStats.characterWrites.Count == 0 && hostStats.metaCalls == 0 && hostStats.meta == 4f && hostStats.pasts == 3f,
            "gunslinger-endpoint-does-not-invent-role-hell-or-stat-reward");
        Check(final.ending.MoveNext() && (string)final.ending.Current == "credits" && !final.ending.MoveNext()
            && hostStats.writes.Count == 2 && host.sent.Count == 6, "later-ending-does-not-reaward-original-flags");
        byte[][] packets = host.sent.Where(packet => BitConverter.ToUInt32(packet, 12) == 101u).ToArray();

        EtgMultiplayerPlugin client = new EtgMultiplayerPlugin();
        GameStatsManager clientStats = new GameStatsManager { sessionCharacter = PlayableCharacters.Robot, sessionActive = false };
        clientStats.flags.Add(GungeonFlags.TUTORIAL_COMPLETED);
        client.Client(101u);
        client.Activate(clientStats);
        LichDeathController clientFinal = new LichDeathController { doubleLich = true };
        clientFinal.OnBossDeath();
        Check(!clientFinal.originalEntry && clientFinal.ending == null && clientStats.writes.Count == 0 && client.sent.Count == 0,
            "existing-exact-client-death-prefix-blocks-local-final-director");
        client.Deliver(packets[1]);
        Check(clientStats.writes.SequenceEqual(new[] { GungeonFlags.GUNSLINGER_UNLOCKED })
            && !clientStats.flags.Contains(GungeonFlags.GUNSLINGER_PAST_KILLED), "unlock-fact-does-not-infer-past-fact");
        client.Deliver(packets[0]);
        Check(clientStats.writes.SequenceEqual(flags.Reverse()) && clientStats.flags.Contains(GungeonFlags.TUTORIAL_COMPLETED)
            && clientStats.achievements == 2 && client.Applied() == 2 && client.sent.Count == 2,
            "non-gunslinger-client-consumes-own-world-flags-without-new-role-or-session-gate");
        Check(clientStats.characterWrites.Count == 0 && clientStats.metaCalls == 0,
            "client-does-not-infer-character1000-hell1100-or-stat50");
        foreach (byte[] packet in packets) client.Deliver(packet);
        Check(clientStats.writes.Count == 2 && clientStats.achievements == 2 && client.sent.Count == 4
            && client.sent.All(packet => packet.Length == 12 && packet[4] == 0xEA && packet[5] == 0),
            "duplicate-facts-only-repeat-acks-not-local-side-effects");
        byte[] wrongBinding = EtgMultiplayerPlugin.Event(50u, 102u, GungeonFlags.GUNSLINGER_UNLOCKED);
        client.Deliver(wrongBinding);
        Check(clientStats.writes.Count == 2 && client.sent.Count == 4, "another-binding-does-not-inherit-unlock");

        host.Activate(hostStats);
        host.AddPeer(7, 4, 107u, 0f, true);
        host.ClearSent();
        UnityEngine.Time.unscaledTime = 0.36f;
        host.Tick();
        Check(host.sent.Count == 6 && host.destinations.All(target => target.id >= 1 && target.id <= 3),
            "retry-keeps-original-audience-not-late-joiners");
        host.Ack(EtgMultiplayerPlugin.AckPacket(1u), 1, 101u);
        host.Ack(EtgMultiplayerPlugin.AckPacket(1u), 1, 101u);
        host.ClearSent();
        UnityEngine.Time.unscaledTime = 0.8f;
        host.Tick();
        Check(host.sent.Count == 5 && host.Pending() == 2, "duplicate-ack-only-retires-one-recipient");
        host.Ack(EtgMultiplayerPlugin.AckPacket(1u), 2, 102u);
        host.Ack(EtgMultiplayerPlugin.AckPacket(1u), 3, 103u);
        Check(host.Pending() == 1, "past-acks-do-not-retire-unlock-event");
        host.Rebind(1, 201u);
        host.RemovePeer(2);
        host.RemovePeer(3);
        host.ClearSent();
        UnityEngine.Time.unscaledTime = 1.2f;
        host.Tick();
        Check(host.Pending() == 0 && host.sent.Count == 0, "rebound-and-left-recipients-drop-old-facts");

        EtgMultiplayerPlugin offline = new EtgMultiplayerPlugin();
        GameStatsManager offlineStats = new GameStatsManager();
        offline.Started(false);
        offline.Activate(offlineStats);
        new LichDeathController { doubleLich = true }.OnBossDeath();
        Check(offlineStats.writes.SequenceEqual(flags) && offline.sent.Count == 0, "offline-original-final-flags-remain-local");
        EtgMultiplayerPlugin.Instance = null;
        GameStatsManager noPluginStats = new GameStatsManager();
        GameStatsManager.Instance = noPluginStats;
        new LichDeathController { doubleLich = true }.OnBossDeath();
        Check(noPluginStats.writes.SequenceEqual(flags), "missing-plugin-keeps-original-final-path");

        Check(new[] { 10000, 19705, 30023, 18001, 18002, 18003, 18004, 18005, 18006, 100000, 177000 }
            .All(value => EtgMultiplayerPlugin.Valid(EtgMultiplayerPlugin.Event(60u, 101u, (GungeonFlags)value))),
            "previous-boss-super-six-past-and-cultist-arrival-world-flags-remain-valid");
        Check(!EtgMultiplayerPlugin.Valid(EtgMultiplayerPlugin.Event(60u, 101u, (GungeonFlags)52002))
            && !EtgMultiplayerPlugin.Valid(EtgMultiplayerPlugin.Event(60u, 101u, (GungeonFlags)1000)),
            "world-union-does-not-invent-nearby-or-character-flags");
        Check(new byte[] { 155, 214, 221, 223, 224, 228, 229, 230, 231, 232, 233, 235 }.All(revision => {
            byte[] packet = (byte[])packets[0].Clone(); packet[7] = revision;
            return !EtgMultiplayerPlugin.Valid(packet);
        }), "other-candidate-revisions-do-not-mix");
        Check(WireProtocol.Revision == 255 && WireProtocol.CompatibilityRevision == 280 && WireProtocol.ScopeOf(0xE9) == WireProtocol.ScopeRun
            && WireProtocol.ScopeOf(0xEA) == WireProtocol.ScopeRun, "existing-run-scope-is-unchanged");
        Console.WriteLine("GUNSLINGER_PAST_FLAGS order=" + order + " checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
