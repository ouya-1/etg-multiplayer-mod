using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using EtgMultiplayer;
using HarmonyLib;

public enum BossBarType { None, MainBar, SubbossBar }

public class FakeJammedBoss
{
    public BossBarType bossHealthBar = BossBarType.MainBar;
    public bool jammed = true, glittered, alreadyRewarded, transformed, otherTwinAlive, playerAlive = true;
    public int rewards, laterCalls;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void PreDeath(PlatformInterface platform)
    {
        if (bossHealthBar != BossBarType.None)
        {
            if (glittered) platform.AchievementUnlock(Achievement.KILL_BOSS_WITH_GLITTER);
            if (jammed) platform.AchievementUnlock(Achievement.BEAT_A_JAMMED_BOSS);
        }
        laterCalls++;
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Rewards(GameStatsManager manager)
    {
        if (alreadyRewarded || transformed) return;
        manager.SetFlag(GungeonFlags.BOSSKILLED_BULLET_KING, true);
        rewards++;
        alreadyRewarded = true;
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Catchup(PlatformInterface platform) { platform.AchievementUnlock(Achievement.BEAT_A_JAMMED_BOSS); }
}

internal static class JammedBossAchievementTests
{
    private static int checks, failures;
    private static readonly List<string> failedNames = new List<string>();
    private static void Check(bool condition, string name)
    {
        checks++;
        if (!condition) { failures++; failedNames.Add(name); }
        Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
    }
    public static int Main(string[] arguments)
    {
        MethodInfo unlock = typeof(PlatformInterface).GetMethod("AchievementUnlock");
        MethodInfo replacement = typeof(EtgMultiplayerPlugin).GetMethod("UnlockSharedJammedBossAchievement");
        CodeInstruction call = new CodeInstruction(OpCodes.Callvirt, unlock);
        Label label = new DynamicMethod("label", typeof(void), Type.EmptyTypes).GetILGenerator().DefineLabel();
        call.labels.Add(label);
        call.blocks.Add(new ExceptionBlock(ExceptionBlockType.BeginExceptionBlock));
        CodeInstruction[] rewritten = EtgMultiplayerPlugin.JammedBossAchievementTranspiler(new[] { call }).ToArray();
        Check(rewritten.Length == 1 && rewritten[0].opcode == OpCodes.Call && rewritten[0].Calls(replacement),
            "predeath-call-replaced-with-static-wrapper");
        Check(replacement.ReturnType == typeof(void) && replacement.GetParameters().Select(parameter => parameter.ParameterType)
            .SequenceEqual(new[] { typeof(PlatformInterface), typeof(Achievement), typeof(int) }),
            "wrapper-preserves-platform-achievement-playerindex-stack");
        Check(rewritten[0].labels.SequenceEqual(call.labels) && rewritten[0].blocks.Count == call.blocks.Count,
            "replacement-keeps-original-labels-and-exception-blocks");
        CodeInstruction unrelated = new CodeInstruction(OpCodes.Ret);
        Check(EtgMultiplayerPlugin.JammedBossAchievementTranspiler(new[] { unrelated }).Single() == unrelated,
            "unrelated-instruction-not-replaced");
        Harmony harmony = new Harmony("etgm.595.clr.standins");
        harmony.Patch(typeof(FakeJammedBoss).GetMethod("PreDeath"),
            transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "JammedBossAchievementTranspiler"));
        harmony.Patch(typeof(FakeJammedBoss).GetMethod("Rewards"),
            transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BossFlagProgressTranspiler"));
        UnityEngine.Time.unscaledTime = 0f;
        EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
        GameStatsManager hostStats = new GameStatsManager();
        host.Activate(hostStats);
        PlatformInterface hostPlatform = GameManager.Instance.platformInterface;
        host.AddPeer(1, 1, 101u, 0f, true);
        host.AddPeer(2, 2, 102u, 0f, true);
        host.AddPeer(3, 0, 103u, 0f, true);
        host.AddPeer(4, 3, 104u, 8f, true);
        host.AddPeer(5, 3, 105u, 0f, false);
        FakeJammedBoss boss = new FakeJammedBoss();
        boss.PreDeath(hostPlatform);
        Check(host.sent.Count == 2 && host.destinations.All(target => target.id == 1 || target.id == 2),
            "only-event-time-connected-audience-receives-jammed-fact");
        Check(hostStats.writes.Count == 1 && hostPlatform.unlocks.SequenceEqual(new[] { Achievement.BEAT_A_JAMMED_BOSS }),
            "host-original-platform-and-flag-write-occur-once");
        Check(host.writesAtSend.All(count => count == 1) && host.unlocksAtSend.All(count => count == 1),
            "event-follows-original-mapping-and-platform-return");
        Check(hostPlatform.order.SequenceEqual(new[] { "mapped", "platform" }) && boss.laterCalls == 1,
            "original-platform-order-and-later-predeath-code-remain");
        byte[] first = host.sent.FirstOrDefault();
        Check(first != null && first.Length == 20 && first[4] == 0xE9 && first[7] == 255
            && BitConverter.ToInt32(first, 16) == 300024 && BitConverter.ToUInt32(first, 8) == 1u,
            "existing-e9-carries-original-300024-fact");
        Check(first != null && EtgMultiplayerPlugin.Valid(first), "boundary-accepts-jammed-achievement-kind");
        host.ClearSent();
        new FakeJammedBoss().PreDeath(hostPlatform);
        Check(host.sent.Count == 2 && hostStats.writes.Count == 2 && hostPlatform.unlocks.Count == 2,
            "old-host-flag-does-not-suppress-distinct-qualified-event");
        byte[] second = host.sent.FirstOrDefault();
        host.ClearSent();
        int beforeUnlocks = hostPlatform.unlocks.Count;
        int beforeWrites = hostStats.writes.Count;
        new FakeJammedBoss { jammed = false }.PreDeath(hostPlatform);
        Check(host.sent.Count == 0 && hostPlatform.unlocks.Count == beforeUnlocks && hostStats.writes.Count == beforeWrites,
            "ordinary-boss-model-does-not-grant-jammed-achievement");
        new FakeJammedBoss { bossHealthBar = BossBarType.None }.PreDeath(hostPlatform);
        Check(host.sent.Count == 0 && hostPlatform.unlocks.Count == beforeUnlocks,
            "jammed-nonboss-model-does-not-grant-achievement");
        new FakeJammedBoss { jammed = false, glittered = true }.PreDeath(hostPlatform);
        Check(host.sent.Count == 2 && host.sent.All(packet => packet[5] == 1) && hostPlatform.unlocks.Last() == Achievement.KILL_BOSS_WITH_GLITTER,
            "glitter-original-api-retained-without-jammed-event");
        host.ClearSent();
        new FakeJammedBoss { glittered = true }.PreDeath(hostPlatform);
        Check(host.sent.Count == 4 && host.sent.Count(packet => packet[5] == 0) == 2 && host.sent.Count(packet => packet[5] == 1) == 2 && hostPlatform.unlocks.Skip(beforeUnlocks + 1)
            .SequenceEqual(new[] { Achievement.KILL_BOSS_WITH_GLITTER, Achievement.BEAT_A_JAMMED_BOSS }),
            "both-native-achievements-keep-original-order-only-jammed-published");
        host.ClearSent();
        new FakeJammedBoss { bossHealthBar = BossBarType.SubbossBar }.PreDeath(hostPlatform);
        Check(host.sent.Count == 2, "native-isboss-model-includes-subboss");
        host.ClearSent();
        new FakeJammedBoss { otherTwinAlive = true }.PreDeath(hostPlatform);
        Check(host.sent.Count == 2, "one-jammed-twin-model-awards-before-other-twin-dies");
        host.ClearSent();
        new FakeJammedBoss { alreadyRewarded = true, transformed = true, playerAlive = false }.PreDeath(hostPlatform);
        Check(host.sent.Count == 2, "predeath-does-not-add-reward-transform-or-player-alive-gates");
        host.ClearSent();
        new FakeJammedBoss().Catchup(hostPlatform);
        Check(host.sent.Count == 0, "unpatched-catchup-does-not-publish-old-platform-state");
        hostPlatform.AchievementUnlock(Achievement.BEAT_A_JAMMED_BOSS);
        Check(host.sent.Count == 0, "platform-api-is-not-globally-hooked");
        EtgMultiplayerPlugin.UnlockSharedJammedBossAchievement(hostPlatform, Achievement.KILL_BOSS_WITH_GLITTER, 7);
        Check(host.sent.Count == 2 && host.sent.All(packet => packet[5] == 1) && hostPlatform.playerIndices.Last() == 7,
            "nonjammed-wrapper-keeps-original-playerindex-no-event");
        EtgMultiplayerPlugin.UnlockSharedJammedBossAchievement(hostPlatform, Achievement.BEAT_A_JAMMED_BOSS, 6);
        Check(host.sent.Count == 4 && host.sent.Count(packet => packet[5] == 0) == 2 && hostPlatform.playerIndices.Last() == 6,
            "jammed-wrapper-keeps-host-original-playerindex");
        host.ClearSent();
        beforeWrites = hostStats.writes.Count;
        boss.Rewards(hostStats);
        Check(host.sent.Count == 2 && BitConverter.ToInt32(host.sent[0], 16) == 10000
            && hostStats.writes.Count == beforeWrites + 1 && boss.rewards == 1,
            "ordinary-boss-reward-remains-separate-original-flag-event");
        host.ClearSent();
        beforeWrites = hostStats.writes.Count;
        hostPlatform.throwUnlock = true;
        bool threw = false;
        try { EtgMultiplayerPlugin.UnlockSharedJammedBossAchievement(hostPlatform, Achievement.BEAT_A_JAMMED_BOSS, 0); }
        catch (InvalidOperationException) { threw = true; }
        hostPlatform.throwUnlock = false;
        Check(threw && host.sent.Count == 0 && hostStats.writes.Count == beforeWrites,
            "original-platform-failure-is-not-swallowed-or-published");
        EtgMultiplayerPlugin.Instance = null;
        EtgMultiplayerPlugin.UnlockSharedJammedBossAchievement(hostPlatform, Achievement.BEAT_A_JAMMED_BOSS, 0);
        Check(host.sent.Count == 0 && hostStats.writes.Count == beforeWrites + 1,
            "no-plugin-keeps-original-platform-api");
        EtgMultiplayerPlugin.Instance = host;
        host.Started(false);
        beforeWrites = hostStats.writes.Count;
        boss.PreDeath(hostPlatform);
        Check(host.sent.Count == 0 && hostStats.writes.Count == beforeWrites + 1,
            "nonnetwork-session-keeps-native-platform-call-only");
        host.Started(true);
        host.ClearSent();
        host.AddPeer(6, 3, 106u, 0f, true);
        UnityEngine.Time.unscaledTime = 0.2f;
        host.Tick();
        Check(host.sent.Count == 0, "jammed-retry-keeps-existing-cadence");
        UnityEngine.Time.unscaledTime = 0.36f;
        host.Tick();
        Check(host.sent.Count > 0 && host.destinations.All(target => target.id == 1 || target.id == 2)
            && first != null && host.sent.Any(packet => object.ReferenceEquals(packet, first)),
            "jammed-retry-keeps-fixed-audience-no-late-join-award");
        EtgMultiplayerPlugin client = new EtgMultiplayerPlugin();
        GameStatsManager clientStats = new GameStatsManager();
        clientStats.flags.Add(GungeonFlags.BOSSKILLED_OLDKING);
        client.Client(101u);
        client.Activate(clientStats);
        PlatformInterface clientPlatform = GameManager.Instance.platformInterface;
        byte[] delivered = first ?? EtgMultiplayerPlugin.Event(1u, 101u, GungeonFlags.ACHIEVEMENT_KILL_JAMMED_BOSS);
        client.Receive(delivered);
        Check(clientPlatform.unlocks.SequenceEqual(new[] { Achievement.BEAT_A_JAMMED_BOSS })
            && clientStats.writes.SequenceEqual(new[] { GungeonFlags.ACHIEVEMENT_KILL_JAMMED_BOSS }),
            "client-consumes-own-original-platform-api-and-mapped-flag");
        Check(clientStats.flags.Contains(GungeonFlags.BOSSKILLED_OLDKING)
            && !clientStats.flags.Contains(GungeonFlags.BOSSKILLED_BULLET_KING),
            "client-own-old-progress-is-not-replaced-by-host-history");
        Check(client.sent.Count == 1 && client.sent[0][4] == 0xEA && client.sent[0].Length == 12,
            "client-original-platform-return-emits-existing-ack");
        client.Receive(delivered);
        Check(clientPlatform.unlocks.Count == 1 && clientStats.writes.Count == 1 && client.sent.Count == 2,
            "repeated-jammed-event-does-not-repeat-platform-side-effects");
        client.Floor(2);
        client.Receive(delivered);
        Check(clientPlatform.unlocks.Count == 1 && client.Applied() == 1,
            "same-run-floor-change-keeps-jammed-dedup");
        client.Receive(second ?? EtgMultiplayerPlugin.Event(2u, 101u, GungeonFlags.ACHIEVEMENT_KILL_JAMMED_BOSS));
        Check(clientPlatform.unlocks.Count == 2 && clientStats.writes.Count == 2 && client.Applied() == 2,
            "distinct-jammed-event-keeps-original-api-despite-old-client-flag");
        client.Client(999u);
        client.ClearSent();
        client.Receive(delivered);
        Check(clientPlatform.unlocks.Count == 2 && client.sent.Count == 0,
            "old-jammed-recipient-does-not-award-rebound-client");
        client.Client(101u);
        client.ClearSent();
        clientPlatform.throwUnlock = true;
        threw = false;
        byte[] third = EtgMultiplayerPlugin.Event(3u, 101u, GungeonFlags.ACHIEVEMENT_KILL_JAMMED_BOSS);
        try { client.Receive(third); }
        catch (InvalidOperationException) { threw = true; }
        clientPlatform.throwUnlock = false;
        Check(threw && client.Applied() == 2 && client.sent.Count == 0,
            "failed-client-original-api-not-marked-applied-or-acked");
        client.Receive(third);
        Check(clientPlatform.unlocks.Count == 3 && client.Applied() == 3 && client.sent.Count == 1,
            "subsequent-delivery-can-consume-after-original-api-failure");
        byte[] ordinary = EtgMultiplayerPlugin.Event(4u, 101u, GungeonFlags.BOSSKILLED_BULLET_KING);
        client.Receive(ordinary);
        Check(clientPlatform.unlocks.Count == 3 && clientStats.writes.Last() == GungeonFlags.BOSSKILLED_BULLET_KING,
            "ordinary-event-still-uses-original-setflag-not-platform-wrapper");
        beforeUnlocks = clientPlatform.unlocks.Count;
        EtgMultiplayerPlugin.UnlockSharedJammedBossAchievement(clientPlatform, Achievement.BEAT_A_JAMMED_BOSS, 0);
        Check(clientPlatform.unlocks.Count == beforeUnlocks + 1 && client.sent.All(packet => packet[4] == 0xEA),
            "client-wrapper-original-api-does-not-loop-source-event");
        client.ClearSent();
        client.Epoch(12u);
        client.Receive(delivered);
        Check(client.Applied() == 1 && clientPlatform.unlocks.Count == beforeUnlocks + 2,
            "new-run-delivery-namespace-reset-keeps-original-jammed-consumer");
        client.Leave();
        Check(client.Applied() == 0, "leave-clears-jammed-delivery-not-own-account-flags");
        int[][] legalKinds = {
            new[] { 0, 300024 }, new[] { 0, 19705 }, new[] { 1, 47 }, new[] { 2, 1100 },
            new[] { 3, 25 }, new[] { 4, 1000 }, new[] { 5, 50 }, new[] { 6, 1000 },
            new[] { 7, 1000 }, new[] { 8, 1000 }, new[] { 9, 1000 }, new[] { 10, 1000 }
        };
        int[][] illegalKinds = {
            new[] { 0, 52002 }, new[] { 0, 1000 }, new[] { 1, 300024 }, new[] { 2, 1000 },
            new[] { 3, 50 }, new[] { 4, 1100 }, new[] { 5, 25 }, new[] { 6, 1100 },
            new[] { 7, 1100 }, new[] { 8, 1100 }, new[] { 9, 1100 }, new[] { 10, 1100 }, new[] { 11, 1000 }
        };
        Check(legalKinds.All(pair => {
                byte[] packet = EtgMultiplayerPlugin.Event(9u, 101u, (GungeonFlags)pair[1]);
                packet[5] = (byte)pair[0];
                return EtgMultiplayerPlugin.Valid(packet);
            }) && illegalKinds.All(pair => {
                byte[] packet = EtgMultiplayerPlugin.Event(9u, 101u, (GungeonFlags)pair[1]);
                packet[5] = (byte)pair[0];
                return !EtgMultiplayerPlugin.Valid(packet);
            }), "finite-boundary-keeps-jammed-and-current-closed-progress-kinds");
        Check(WireProtocol.Revision == 255 && WireProtocol.CompatibilityRevision == 280 && WireProtocol.ScopeOf(0xE9) == WireProtocol.ScopeRun
            && WireProtocol.ScopeOf(0xEA) == WireProtocol.ScopeRun, "candidate-198-retains-run-scope");
        TransportOpcodePolicy policy;
        Check(EtgMultiplayerTransportPolicy.TryGet(0xE9, out policy) && policy.Channel == ChannelId.Event
            && policy.Delivery == DeliveryKind.ReliableNoNagle, "jammed-event-retains-reliable-event-policy");
        Console.WriteLine("JAMMED_BOSS_ACHIEVEMENT checks=" + checks + " failures=" + failures);
        if (arguments.Length == 0) return failures == 0 ? 0 : 1;
        string[] expected = arguments[0] == "source-suppressed"
            ? new[] { "only-event-time-connected-audience-receives-jammed-fact", "existing-e9-carries-original-300024-fact" }
            : arguments[0] == "flag-only-client"
                ? new[] { "client-consumes-own-original-platform-api-and-mapped-flag", "failed-client-original-api-not-marked-applied-or-acked" }
                : new[] { "host-original-platform-and-flag-write-occur-once", "event-follows-original-mapping-and-platform-return" };
        bool detected = failures > 0 && expected.All(failedNames.Contains);
        Console.WriteLine("MUTATION_" + (detected ? "DETECTED " : "MISSED ") + arguments[0]);
        return detected ? 0 : 1;
    }
}
