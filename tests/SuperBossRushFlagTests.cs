using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using EtgMultiplayer;
using HarmonyLib;

public enum TrackedStats { META_CURRENCY = 25 }
public enum FakeRushMode { Normal = 0, BossRush = 2, SuperBossRush = 3 }

public partial class GameStatsManager
{
    public float meta;
    public int metaWrites, worldWritesAtVictory, characterWritesAtVictory;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public void RegisterStatChange(TrackedStats stat, float value)
    {
        if (stat == TrackedStats.META_CURRENCY) meta += value;
        metaWrites++;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Victory()
    {
        worldWritesAtVictory = writes.Count;
        characterWritesAtVictory = characterWrites.Count;
    }
}

public sealed class FakeSuperRushDirector
{
    public bool deathComplete, clockhairComplete, primaryPresent = true, eeveeRestart, temporaryEevee;
    public FakeRushMode mode = FakeRushMode.SuperBossRush;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public IEnumerator OnDeathExplosionsCR()
    {
        while (!deathComplete) yield return "death";
        while (!clockhairComplete) yield return "clockhair";
        if (primaryPresent)
        {
            GameStatsManager.Instance.SetCharacterSpecificFlag(CharacterSpecificGungeonFlags.CLEARED_BULLET_HELL, true);
            if (eeveeRestart) yield break;
        }
        if (mode == FakeRushMode.SuperBossRush)
        {
            yield return "super-tail";
            GameStatsManager.Instance.SetFlag(GungeonFlags.SHERPA_SUPERBOSSRUSH_COMPLETE, true);
            GameStatsManager.Instance.SetFlag(GungeonFlags.BOSSKILLED_SUPERBOSSRUSH, true);
            GameStatsManager.Instance.RegisterStatChange(TrackedStats.META_CURRENCY, 10f);
            GameStatsManager.Instance.Victory();
            yield break;
        }
        if (temporaryEevee) GameStatsManager.Instance.SetFlag(GungeonFlags.FLAG_EEVEE_UNLOCKED, true);
        GameStatsManager.Instance.Victory();
    }
}

internal static class SuperBossRushFlagTests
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
        bool worldFirst = arguments.Length == 0 || arguments[0] == "world-first";
        string order = worldFirst ? "world-first" : "personal-first";
        MethodInfo world = typeof(GameStatsManager).GetMethod("SetFlag");
        MethodInfo personal = typeof(GameStatsManager).GetMethod("SetCharacterSpecificFlag",
            new[] { typeof(CharacterSpecificGungeonFlags), typeof(bool) });
        MethodInfo explicitPersonal = typeof(GameStatsManager).GetMethod("SetCharacterSpecificFlag",
            new[] { typeof(PlayableCharacters), typeof(CharacterSpecificGungeonFlags), typeof(bool) });
        MethodInfo stat = typeof(GameStatsManager).GetMethod("RegisterStatChange");
        MethodInfo worldWrapper = typeof(EtgMultiplayerPlugin).GetMethod("SetSharedBossFlag");
        MethodInfo personalWrapper = typeof(EtgMultiplayerPlugin).GetMethod("SetPersonalHellClearFlag");
        CodeInstruction[] calls = { new CodeInstruction(OpCodes.Callvirt, personal),
            new CodeInstruction(OpCodes.Callvirt, world), new CodeInstruction(OpCodes.Callvirt, world),
            new CodeInstruction(OpCodes.Callvirt, stat), new CodeInstruction(OpCodes.Callvirt, world),
            new CodeInstruction(OpCodes.Callvirt, explicitPersonal) };
        IEnumerable<CodeInstruction> mapped = worldFirst
            ? EtgMultiplayerPlugin.HellClearProgressTranspiler(EtgMultiplayerPlugin.BossFlagProgressTranspiler(calls))
            : EtgMultiplayerPlugin.BossFlagProgressTranspiler(EtgMultiplayerPlugin.HellClearProgressTranspiler(calls));
        CodeInstruction[] result = mapped.ToArray();
        Check(result.Length == 6 && result[0].Calls(personalWrapper) && result[1].Calls(worldWrapper)
            && result[2].Calls(worldWrapper) && result[3].Calls(stat) && result[4].Calls(worldWrapper)
            && result[5].Calls(explicitPersonal), "two-transpilers-map-distinct-exact-callees-" + order);
        Check(result.Take(3).All(instruction => instruction.opcode == OpCodes.Call)
            && result[3].opcode == OpCodes.Callvirt && result[5].opcode == OpCodes.Callvirt,
            "same-stack-static-wrappers-do-not-rewrite-stat-or-explicit-role-overload-" + order);
        MethodInfo moveNext = AccessTools.EnumeratorMoveNext(typeof(FakeSuperRushDirector).GetMethod("OnDeathExplosionsCR"));
        Harmony harmony = new Harmony("etgm.665.clr." + order);
        string first = worldFirst ? "BossFlagProgressTranspiler" : "HellClearProgressTranspiler";
        string second = worldFirst ? "HellClearProgressTranspiler" : "BossFlagProgressTranspiler";
        harmony.Patch(moveNext, transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), first) { priority = Priority.First });
        harmony.Patch(moveNext, transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), second) { priority = Priority.Last });
        Check(Harmony.GetPatchInfo(moveNext).Transpilers.Count == 2, "real-harmony-installs-both-on-one-clr-movenext-" + order);

        UnityEngine.Time.unscaledTime = 0f;
        EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
        GameStatsManager hostStats = new GameStatsManager { sessionCharacter = PlayableCharacters.Soldier };
        hostStats.flags.Add(GungeonFlags.SHERPA_SUPERBOSSRUSH_COMPLETE);
        host.Activate(hostStats);
        host.AddPeer(1, 1, 101u, 0f, true);
        host.AddPeer(2, 2, 102u, 0f, true);
        host.AddPeer(3, 0, 103u, 0f, true);
        host.AddPeer(4, 3, 104u, 8f, true);
        host.AddPeer(5, 3, 105u, 0f, false);
        FakeSuperRushDirector director = new FakeSuperRushDirector();
        IEnumerator death = director.OnDeathExplosionsCR();
        Check(host.sent.Count == 0 && hostStats.writes.Count == 0, "iterator-construction-is-not-super-completion");
        Check(death.MoveNext() && (string)death.Current == "death" && host.sent.Count == 0,
            "original-death-wait-model-does-not-publish-super-flags");
        director.deathComplete = true;
        Check(death.MoveNext() && (string)death.Current == "clockhair" && hostStats.writes.Count == 0
            && hostStats.characterWrites.Count == 0, "unfinished-clockhair-model-keeps-all-original-writers-unreached");
        director.clockhairComplete = true;
        Check(death.MoveNext() && (string)death.Current == "super-tail" && hostStats.writes.Count == 0
            && hostStats.characterWrites.Count == 1 && host.sent.Count == 2,
            "personal-1100-precedes-separate-super-tail-with-no-premature-world-flags");
        Check(!death.MoveNext(), "super-tail-model-completes-normally");
        Check(hostStats.writes.SequenceEqual(new[] { GungeonFlags.SHERPA_SUPERBOSSRUSH_COMPLETE,
            GungeonFlags.BOSSKILLED_SUPERBOSSRUSH }), "host-original-two-world-writers-run-once-in-native-order");
        Check(hostStats.meta == 10f && hostStats.metaWrites == 1 && hostStats.worldWritesAtVictory == 2
            && hostStats.characterWritesAtVictory == 1, "original-direct-ten-meta-and-victory-order-are-preserved-not-shared");
        Check(host.sent.Count == 6 && host.destinations.All(target => target.id == 1 || target.id == 2),
            "three-qualified-events-use-fixed-live-audience-not-unassigned-timeout-or-offline");
        byte[][] firstClient = host.sent.Where(packet => BitConverter.ToUInt32(packet, 12) == 101u).ToArray();
        Check(firstClient.Length == 3 && firstClient.Select(packet => packet[5]).SequenceEqual(new byte[] { 1, 0, 0 })
            && firstClient.Select(packet => BitConverter.ToInt32(packet, 16)).SequenceEqual(new[] { 1100, 30023, 19705 })
            && firstClient.Select(packet => BitConverter.ToUInt32(packet, 8)).SequenceEqual(new uint[] { 1u, 2u, 3u }),
            "same-e9-producer-counter-preserves-personal-and-two-world-event-identities");
        Check(host.sent.All(packet => packet.Length == 20 && packet[4] == 0xE9 && packet[7] == 221
            && EtgMultiplayerPlugin.Valid(packet)), "twenty-byte-union-packets-are-valid-for-candidate221");
        Check(host.writesAtSend.SequenceEqual(new[] { 0, 0, 1, 1, 2, 2 }),
            "each-super-world-event-is-sent-after-that-original-flag-writer");
        Check(!death.MoveNext() && hostStats.writes.Count == 2 && host.sent.Count == 6,
            "completed-iterator-does-not-repeat-any-award");

        EtgMultiplayerPlugin client = new EtgMultiplayerPlugin();
        GameStatsManager clientStats = new GameStatsManager { sessionCharacter = PlayableCharacters.Robot, meta = 7f };
        clientStats.flags.Add(GungeonFlags.BOSSKILLED_OLDKING);
        client.Client(101u);
        client.Activate(clientStats);
        foreach (byte[] packet in firstClient) client.Deliver(packet);
        Check(clientStats.writes.SequenceEqual(new[] { GungeonFlags.SHERPA_SUPERBOSSRUSH_COMPLETE,
            GungeonFlags.BOSSKILLED_SUPERBOSSRUSH }), "client-consumes-both-new-world-flags-in-own-account");
        Check(clientStats.flags.Contains(GungeonFlags.BOSSKILLED_OLDKING) && clientStats.flags.Contains(GungeonFlags.SHERPA_SUPERBOSSRUSH_COMPLETE)
            && clientStats.flags.Contains(GungeonFlags.BOSSKILLED_SUPERBOSSRUSH), "client-keeps-old-personal-history-and-adds-only-qualified-super-flags");
        Check(clientStats.characterWrites.Count == 1 && clientStats.characterWrites[0].character == PlayableCharacters.Robot,
            "composed-world-transpiler-does-not-steal-existing-personal1100-kind");
        Check(clientStats.meta == 7f && clientStats.metaWrites == 0, "two-world-flags-do-not-mint-client-ten-meta");
        Check(client.sent.Count == 3 && client.sent.All(packet => packet.Length == 12 && packet[4] == 0xEA
            && EtgMultiplayerPlugin.Valid(packet)), "all-three-events-use-existing-valid-ack");
        foreach (byte[] packet in firstClient.Reverse()) client.Deliver(packet);
        Check(clientStats.writes.Count == 2 && clientStats.achievements == 2 && clientStats.characterWrites.Count == 1
            && client.Applied() == 3 && client.sent.Count == 6, "reordered-retries-ack-without-repeating-world-or-personal-side-effects");
        client.Floor(2);
        foreach (byte[] packet in firstClient) client.Deliver(packet);
        Check(clientStats.writes.Count == 2 && client.Applied() == 3, "same-run-floor-change-keeps-both-super-events-deduplicated");
        client.Deliver(EtgMultiplayerPlugin.Event(4u, 101u, GungeonFlags.SHERPA_SUPERBOSSRUSH_COMPLETE));
        Check(clientStats.writes.Count == 3 && client.Applied() == 4,
            "new-qualified-world-event-is-not-suppressed-by-old-true-flag");
        client.Client(999u);
        int acknowledgments = client.sent.Count;
        client.Deliver(EtgMultiplayerPlugin.Event(5u, 101u, GungeonFlags.BOSSKILLED_SUPERBOSSRUSH));
        Check(clientStats.writes.Count == 3 && client.sent.Count == acknowledgments,
            "rebound-client-does-not-consume-old-binding-super-event");

        EtgMultiplayerPlugin secondClient = new EtgMultiplayerPlugin();
        GameStatsManager secondStats = new GameStatsManager { sessionCharacter = PlayableCharacters.Guide, meta = 2f };
        secondClient.Client(102u);
        secondClient.Activate(secondStats);
        foreach (byte[] packet in host.sent.Where(packet => BitConverter.ToUInt32(packet, 12) == 102u)) secondClient.Deliver(packet);
        Check(secondStats.writes.Count == 2 && secondStats.characterWrites.Count == 1
            && secondStats.characterWrites[0].character == PlayableCharacters.Guide && secondStats.meta == 2f,
            "second-account-gets-own-two-world-flags-and-own-role-without-meta-copy");

        host.Activate(hostStats);
        host.AddPeer(6, 3, 106u, 0f, true);
        host.ClearSent();
        UnityEngine.Time.unscaledTime = 0.2f;
        host.Tick();
        Check(host.sent.Count == 0, "existing-retry-cadence-not-accelerated-by-two-world-flags");
        UnityEngine.Time.unscaledTime = 0.36f;
        host.Tick();
        Check(host.sent.Count == 6 && host.destinations.All(target => target.id == 1 || target.id == 2),
            "retry-of-three-events-does-not-add-late-joiner");
        host.Ack(EtgMultiplayerPlugin.AckPacket(2u, 0), 1, 999u);
        Check(host.Pending() == 3, "wrong-envelope-binding-cannot-retire-super-flag-recipient");
        host.Ack(EtgMultiplayerPlugin.AckPacket(2u, 0), 1, 101u);
        host.Ack(EtgMultiplayerPlugin.AckPacket(2u, 0), 1, 101u);
        host.ClearSent();
        UnityEngine.Time.unscaledTime = 0.8f;
        host.Tick();
        Check(host.sent.Count == 5 && host.Pending() == 3, "duplicate-ack-retires-one-world-recipient-not-the-other-flag");
        host.Ack(EtgMultiplayerPlugin.AckPacket(2u, 0), 2, 102u);
        Check(host.Pending() == 2, "both-acks-retire-only-the-matching-world-event");
        host.Rebind(1, 201u);
        host.RemovePeer(2);
        host.ClearSent();
        UnityEngine.Time.unscaledTime = 1.2f;
        host.Tick();
        Check(host.sent.Count == 0 && host.Pending() == 0, "rebound-and-departed-peers-drop-old-awards-not-transfer-history");

        foreach (FakeRushMode mode in new[] { FakeRushMode.Normal, FakeRushMode.BossRush })
        {
            EtgMultiplayerPlugin ordinary = new EtgMultiplayerPlugin();
            GameStatsManager ordinaryStats = new GameStatsManager();
            ordinary.Activate(ordinaryStats);
            ordinary.AddPeer(1, 1, 101u, 0f, true);
            IEnumerator flow = new FakeSuperRushDirector { deathComplete = true, clockhairComplete = true,
                mode = mode, temporaryEevee = true }.OnDeathExplosionsCR();
            while (flow.MoveNext()) { }
            Check(ordinaryStats.writes.SequenceEqual(new[] { GungeonFlags.FLAG_EEVEE_UNLOCKED })
                && ordinary.sent.Count == 1 && ordinary.sent[0][5] == 1,
                "non-super-original-eevee-write-kept-once-without-world-publish-" + mode);
            Check(ordinaryStats.meta == 0f && ordinaryStats.metaWrites == 0,
                "non-super-does-not-run-original-ten-meta-tail-" + mode);
        }
        EtgMultiplayerPlugin restart = new EtgMultiplayerPlugin();
        GameStatsManager restartStats = new GameStatsManager { sessionCharacter = PlayableCharacters.Eevee };
        restart.Activate(restartStats);
        restart.AddPeer(1, 1, 101u, 0f, true);
        IEnumerator restartFlow = new FakeSuperRushDirector { deathComplete = true, clockhairComplete = true,
            eeveeRestart = true }.OnDeathExplosionsCR();
        Check(!restartFlow.MoveNext() && restartStats.characterWrites.Count == 1 && restartStats.writes.Count == 0
            && restartStats.metaWrites == 0 && restart.sent.Count == 1, "eevee-early-restart-keeps1100-but-does-not-award-super-tail");
        EtgMultiplayerPlugin offline = new EtgMultiplayerPlugin();
        GameStatsManager offlineStats = new GameStatsManager();
        offline.Started(false);
        offline.Activate(offlineStats);
        IEnumerator offlineFlow = new FakeSuperRushDirector { deathComplete = true, clockhairComplete = true }.OnDeathExplosionsCR();
        while (offlineFlow.MoveNext()) { }
        Check(offlineStats.writes.Count == 2 && offlineStats.characterWrites.Count == 1 && offlineStats.meta == 10f
            && offline.sent.Count == 0, "offline-vanilla-standin-keeps-original-awards-without-network-publish");

        int[] worldFlags = { 10000, 10010, 10100, 10110, 10120, 10130, 10140, 10150, 10160, 10170, 10180,
            10190, 10200, 10220, 10300, 10400, 10500, 10505, 10600, 10601, 10602, 19001, 30023, 19705 };
        Check(worldFlags.All(flag => EtgMultiplayerPlugin.Valid(EtgMultiplayerPlugin.Event(9u, 101u, (GungeonFlags)flag))),
            "same-world-set-validates-all24-values-including-both-super-flags");
        Check(new[] { 19705, 30023 }.All(flag => {
            byte[] packet = EtgMultiplayerPlugin.Event(9u, 101u, (GungeonFlags)flag);
            packet[5] = 1;
            return !EtgMultiplayerPlugin.Valid(packet);
        }), "super-world-flags-cannot-use-personal-kind-one");
        Check(new[] { 19700, 30022, 130001, 25, 1100 }.All(flag =>
            !EtgMultiplayerPlugin.Valid(EtgMultiplayerPlugin.Event(9u, 101u, (GungeonFlags)flag))),
            "normal-rush-eevee-meta-and-personal-values-remain-outside-world24");
        byte[] invalid = EtgMultiplayerPlugin.Event(9u, 101u, GungeonFlags.BOSSKILLED_SUPERBOSSRUSH);
        invalid[7] = 219;
        Check(!EtgMultiplayerPlugin.Valid(invalid), "parent219-cannot-mix-with-new221-world-set");
        Check(WireProtocol.Revision == 221 && WireProtocol.ScopeOf(0xE9) == WireProtocol.ScopeRun
            && WireProtocol.ScopeOf(0xEA) == WireProtocol.ScopeRun, "new221-keeps-e9-and-ea-run-scope");
        TransportOpcodePolicy policy;
        Check(EtgMultiplayerTransportPolicy.TryGet(0xE9, out policy) && policy.Channel == ChannelId.Event
            && policy.Delivery == DeliveryKind.ReliableNoNagle, "two-super-flags-keep-existing-reliable-event-policy");
        Console.WriteLine("SUPER_BOSS_RUSH_FLAGS order=" + order + " checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
