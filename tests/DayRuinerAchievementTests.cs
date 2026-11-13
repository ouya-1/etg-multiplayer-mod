using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using EtgMultiplayer;
using HarmonyLib;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static byte[] AchievementEvent(uint eventId, uint binding, Achievement achievement)
        {
            byte[] packet = Event(eventId, binding, GungeonFlags.NONE);
            packet[5] = 1;
            Array.Copy(BitConverter.GetBytes((int)achievement), 0, packet, 16, 4);
            return packet;
        }
    }
}

internal static class DayRuinerAchievementTests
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
        Check((int)Achievement.KILL_BOSS_WITH_GLITTER == 47 && (int)Achievement.BEAT_A_JAMMED_BOSS == 53,
            "standin-achievement-values-match-native-glitter47-and-jammed53");
        MethodInfo unlock = typeof(PlatformInterface).GetMethod("AchievementUnlock");
        MethodInfo replacement = typeof(EtgMultiplayerPlugin).GetMethod("UnlockSharedJammedBossAchievement");
        CodeInstruction original = new CodeInstruction(OpCodes.Callvirt, unlock);
        Label label = new DynamicMethod("day-ruiner-label", typeof(void), Type.EmptyTypes).GetILGenerator().DefineLabel();
        original.labels.Add(label);
        original.blocks.Add(new ExceptionBlock(ExceptionBlockType.BeginExceptionBlock));
        CodeInstruction[] rewritten = EtgMultiplayerPlugin.JammedBossAchievementTranspiler(new[] { original }).ToArray();
        Check(rewritten.Length == 1 && rewritten[0].opcode == OpCodes.Call && rewritten[0].Calls(replacement),
            "original-predeath-platform-call-replaced-with-same-stack-wrapper");
        Check(replacement.ReturnType == typeof(void) && replacement.GetParameters().Select(parameter => parameter.ParameterType)
            .SequenceEqual(new[] { typeof(PlatformInterface), typeof(Achievement), typeof(int) }),
            "wrapper-preserves-original-platform-achievement-playerindex-signature");
        Check(rewritten[0].labels.SequenceEqual(original.labels) && rewritten[0].blocks.Count == original.blocks.Count,
            "transpiler-preserves-original-labels-and-exception-blocks");
        CodeInstruction unrelated = new CodeInstruction(OpCodes.Ret);
        Check(EtgMultiplayerPlugin.JammedBossAchievementTranspiler(new[] { unrelated }).Single() == unrelated,
            "unrelated-native-instruction-remains-unchanged");

        Harmony harmony = new Harmony("etgm.599.clr.standins");
        harmony.Patch(typeof(FakeJammedBoss).GetMethod("PreDeath"),
            transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "JammedBossAchievementTranspiler"));
        harmony.Patch(typeof(FakeActor).GetMethod("Rewards"),
            transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BossFlagProgressTranspiler"));
        harmony.Patch(typeof(FakeBro).GetMethod("Death"),
            transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BossFlagProgressTranspiler"));
        harmony.Patch(typeof(FakeStatues).GetMethod("Death"),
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
        FakeJammedBoss glitterBoss = new FakeJammedBoss { jammed = false, glittered = true };
        glitterBoss.PreDeath(hostPlatform);
        byte[] first = host.sent.FirstOrDefault(packet => packet[5] == 1 && BitConverter.ToUInt32(packet, 12) == 101u);
        Check(host.sent.Count == 2 && host.destinations.All(target => target.id == 1 || target.id == 2),
            "qualified-glitter-event-has-only-event-time-connected-audience");
        Check(hostPlatform.unlocks.SequenceEqual(new[] { Achievement.KILL_BOSS_WITH_GLITTER }) && hostStats.writes.Count == 0,
            "host-original-glitter-platform-api-once-without-fabricated-flag");
        Check(host.unlocksAtSend.All(count => count == 1) && host.writesAtSend.All(count => count == 0),
            "glitter-event-follows-original-platform-return");
        Check(first != null && first.Length == 20 && first[4] == 0xE9 && first[5] == 1 && first[6] == 0
            && first[7] == 255 && BitConverter.ToInt32(first, 16) == 47,
            "glitter-wire-carries-typed-achievement-47-not-flag-none-or-300024");
        Check(first != null && EtgMultiplayerPlugin.Valid(first), "new-boundary-accepts-real-typed-glitter-event");
        uint firstId = first == null ? 0u : BitConverter.ToUInt32(first, 8);
        host.ClearSent();
        glitterBoss.PreDeath(hostPlatform);
        Check(host.sent.Count == 2 && host.sent.All(packet => BitConverter.ToUInt32(packet, 8) != firstId)
            && hostPlatform.unlocks.Count == 2 && hostStats.writes.Count == 0,
            "distinct-original-glitter-call-not-suppressed-by-old-platform-progress");
        host.ClearSent();
        new FakeJammedBoss { jammed = false, glittered = false }.PreDeath(hostPlatform);
        Check(host.sent.Count == 0, "boss-without-original-glitter-qualification-emits-no-day-ruiner");
        new FakeJammedBoss { bossHealthBar = BossBarType.None, glittered = true }.PreDeath(hostPlatform);
        Check(host.sent.Count == 0, "nonboss-model-does-not-call-either-boss-achievement");
        new FakeJammedBoss { bossHealthBar = BossBarType.SubbossBar, jammed = false, glittered = true }.PreDeath(hostPlatform);
        Check(host.sent.Count == 2 && host.sent.All(packet => packet[5] == 1), "original-isboss-model-includes-glittered-subboss");
        host.ClearSent();
        new FakeJammedBoss { jammed = false, glittered = true, otherTwinAlive = true,
            alreadyRewarded = true, transformed = true, playerAlive = false }.PreDeath(hostPlatform);
        Check(host.sent.Count == 2, "glitter-source-adds-no-last-twin-reward-transform-or-player-alive-gate");
        host.ClearSent();
        int beforeUnlocks = hostPlatform.unlocks.Count;
        int beforeWrites = hostStats.writes.Count;
        new FakeJammedBoss { glittered = true }.PreDeath(hostPlatform);
        Check(hostPlatform.unlocks.Skip(beforeUnlocks).SequenceEqual(new[] {
            Achievement.KILL_BOSS_WITH_GLITTER, Achievement.BEAT_A_JAMMED_BOSS }),
            "both-native-achievements-preserve-glitter-before-jammed-order");
        Check(host.sent.Count == 4 && host.sent[0][5] == 1 && host.sent[2][5] == 0
            && BitConverter.ToInt32(host.sent[0], 16) == 47 && BitConverter.ToInt32(host.sent[2], 16) == 300024,
            "same-boss-two-original-achievements-publish-two-distinct-typed-facts");
        Check(host.sent.Count == 4 && BitConverter.ToUInt32(host.sent[2], 8) == BitConverter.ToUInt32(host.sent[0], 8) + 1u
            && hostStats.writes.Count == beforeWrites + 1, "same-boss-keeps-distinct-event-ids-and-one-original-jammed-flag-write");
        host.ClearSent();
        new FakeJammedBoss { glittered = false, jammed = false }.PreDeath(hostPlatform);
        Check(host.sent.Count == 0, "modeled-predeath-before-first-glitter-hit-does-not-retroactively-award");
        FakeJammedBoss alreadyGlittered = new FakeJammedBoss { jammed = false };
        alreadyGlittered.glittered = true;
        alreadyGlittered.PreDeath(hostPlatform);
        Check(host.sent.Count == 2, "modeled-earlier-glitter-hit-can-qualify-later-original-predeath");
        host.ClearSent();
        hostPlatform.AchievementUnlock(Achievement.KILL_BOSS_WITH_GLITTER);
        new FakeJammedBoss().Catchup(hostPlatform);
        Check(host.sent.Count == 0, "unpatched-platform-and-old-catchup-do-not-publish-history");
        EtgMultiplayerPlugin.UnlockSharedJammedBossAchievement(hostPlatform, (Achievement)43, 7);
        Check(host.sent.Count == 0 && hostPlatform.playerIndices.Last() == 7,
            "unrelated-original-platform-kind-keeps-playerindex-without-sharing");
        EtgMultiplayerPlugin.UnlockSharedJammedBossAchievement(hostPlatform, Achievement.KILL_BOSS_WITH_GLITTER, 6);
        Check(host.sent.Count == 2 && hostPlatform.playerIndices.Last() == 6,
            "glitter-wrapper-retains-host-original-playerindex");
        host.ClearSent();
        hostPlatform.throwUnlock = true;
        bool threw = false;
        beforeUnlocks = hostPlatform.unlocks.Count;
        try { EtgMultiplayerPlugin.UnlockSharedJammedBossAchievement(hostPlatform, Achievement.KILL_BOSS_WITH_GLITTER, 0); }
        catch (InvalidOperationException) { threw = true; }
        hostPlatform.throwUnlock = false;
        Check(threw && host.sent.Count == 0 && hostPlatform.unlocks.Count == beforeUnlocks,
            "original-glitter-platform-failure-is-not-swallowed-or-published");
        host.Started(false);
        glitterBoss.PreDeath(hostPlatform);
        Check(host.sent.Count == 0 && hostPlatform.unlocks.Count == beforeUnlocks + 1,
            "offline-session-retains-original-glitter-api-without-event");
        host.Started(true);
        EtgMultiplayerPlugin.Instance = null;
        glitterBoss.PreDeath(hostPlatform);
        Check(host.sent.Count == 0 && hostPlatform.unlocks.Count == beforeUnlocks + 2,
            "no-plugin-retains-original-glitter-api-without-event");
        EtgMultiplayerPlugin.Instance = host;

        GungeonFlags[] ordinaryFlags = new[] {
            GungeonFlags.BOSSKILLED_BULLET_KING, GungeonFlags.BOSSKILLED_BULLET_BROS,
            GungeonFlags.BOSSKILLED_GATLING_GULL, GungeonFlags.BOSSKILLED_MEDUZI,
            GungeonFlags.BOSSKILLED_BASHELLISK, GungeonFlags.BOSSKILLED_TANK,
            GungeonFlags.BOSSKILLED_POWDERSKULL, GungeonFlags.BOSSKILLED_DOORMIMIC,
            GungeonFlags.BOSSKILLED_STATUES, GungeonFlags.BOSSKILLED_DEMONWALL,
            GungeonFlags.BOSSKILLED_OLDKING, GungeonFlags.BOSSKILLED_BLOBULORD,
            GungeonFlags.BOSSKILLED_BUNKER_BOSS, GungeonFlags.BOSSKILLED_RESOURCEFULRAT,
            GungeonFlags.BOSSKILLED_BEHOLSTER, GungeonFlags.BOSSKILLED_HIGH_PRIEST,
            GungeonFlags.BOSSKILLED_DRAGUN, GungeonFlags.BOSSKILLED_HELICOPTER,
            GungeonFlags.BOSSKILLED_MINEFLAYER, GungeonFlags.BOSSKILLED_MINI_PHANTOM_BLOCKNER,
            GungeonFlags.BOSSKILLED_MINI_FUSELIER, GungeonFlags.BOSSKILLED_HIGHDRAGUN };
        foreach (GungeonFlags flag in ordinaryFlags)
        {
            host.ClearSent();
            beforeWrites = hostStats.writes.Count;
            beforeUnlocks = hostPlatform.unlocks.Count;
            new FakeActor { flag = flag }.Rewards(hostStats);
            Check(host.sent.Count == 2 && host.sent.All(packet => packet[5] == 0 && BitConverter.ToInt32(packet, 16) == (int)flag
                && EtgMultiplayerPlugin.Valid(packet)) && hostStats.writes.Count == beforeWrites + 1
                && hostPlatform.unlocks.Count == beforeUnlocks, "ordinary-source-kind0-retained-" + flag);
        }
        host.ClearSent();
        FakeBro bro = new FakeBro();
        bro.Death(hostStats, true);
        Check(host.sent.Count == 0, "ordinary-bro-source-retains-other-bro-condition");
        bro.Death(hostStats, false);
        Check(host.sent.Count == 2 && BitConverter.ToInt32(host.sent[0], 16) == 10010,
            "ordinary-final-bro-remains-kind0-original-10010");
        host.ClearSent();
        FakeStatues statues = new FakeStatues();
        statues.Death(hostStats); statues.Death(hostStats); statues.Death(hostStats);
        Check(host.sent.Count == 0, "ordinary-statues-source-retains-final-statue-condition");
        statues.Death(hostStats);
        Check(host.sent.Count == 2 && BitConverter.ToInt32(host.sent[0], 16) == 10160,
            "ordinary-final-statue-remains-kind0-original-10160");

        EtgMultiplayerPlugin deliveryHost = new EtgMultiplayerPlugin();
        GameStatsManager deliveryStats = new GameStatsManager();
        deliveryHost.Activate(deliveryStats);
        deliveryHost.AddPeer(1, 1, 101u, 0f, true);
        deliveryHost.AddPeer(2, 2, 102u, 0f, true);
        glitterBoss.PreDeath(GameManager.Instance.platformInterface);
        byte[] delivered = deliveryHost.sent.FirstOrDefault() ?? EtgMultiplayerPlugin.AchievementEvent(1u, 101u, Achievement.KILL_BOSS_WITH_GLITTER);
        Check(deliveryHost.Pending() == 1, "typed-event-uses-existing-pending-delivery-table");
        deliveryHost.ClearSent();
        deliveryHost.AddPeer(6, 3, 106u, 0f, true);
        UnityEngine.Time.unscaledTime = 0.2f;
        deliveryHost.Tick();
        Check(deliveryHost.sent.Count == 0, "typed-retry-keeps-original-035-second-cadence");
        UnityEngine.Time.unscaledTime = 0.36f;
        deliveryHost.Tick();
        Check(deliveryHost.sent.Count == 2 && deliveryHost.destinations.All(target => target.id == 1 || target.id == 2),
            "typed-retry-keeps-fixed-audience-without-late-join-history");
        Check(deliveryHost.sent.Any(packet => object.ReferenceEquals(packet, delivered)), "typed-retry-reuses-original-event-id-and-packet");
        deliveryHost.ClearSent();

        EtgMultiplayerPlugin client = new EtgMultiplayerPlugin();
        GameStatsManager clientStats = new GameStatsManager();
        clientStats.flags.Add(GungeonFlags.BOSSKILLED_OLDKING);
        client.Client(101u);
        client.Activate(clientStats);
        PlatformInterface clientPlatform = GameManager.Instance.platformInterface;
        client.Receive(delivered);
        Check(clientPlatform.unlocks.SequenceEqual(new[] { Achievement.KILL_BOSS_WITH_GLITTER }) && clientStats.writes.Count == 0,
            "client-consumes-own-original-glitter-platform-api-without-fabricated-flag");
        Check(clientStats.flags.SetEquals(new[] { GungeonFlags.BOSSKILLED_OLDKING }), "typed-consumer-does-not-copy-host-account-history");
        Check(client.sent.Count == 1 && client.sent[0].Length == 12 && client.sent[0][4] == 0xEA
            && client.sent[0][5] == 1 && EtgMultiplayerPlugin.Valid(client.sent[0]), "typed-ack-copies-kind-in-existing-twelve-byte-shape");
        byte[] acknowledgment = client.sent[0];
        deliveryHost.Ack(acknowledgment, 1, 999u);
        Check(deliveryHost.Pending() == 1, "typed-ack-retains-original-recipient-binding-check");
        deliveryHost.Ack(acknowledgment, 1, 101u);
        Check(deliveryHost.Pending() == 1, "typed-first-recipient-ack-keeps-other-recipient-pending");
        deliveryHost.Ack(acknowledgment, 2, 102u);
        Check(deliveryHost.Pending() == 0, "typed-last-recipient-ack-retires-existing-event");
        client.Receive(delivered);
        Check(clientPlatform.unlocks.Count == 1 && client.Applied() == 1 && client.sent.Count == 2,
            "typed-redelivery-does-not-repeat-original-platform-side-effects");
        client.Floor(2);
        client.Receive(delivered);
        Check(clientPlatform.unlocks.Count == 1 && client.Applied() == 1,
            "same-run-floor-change-retains-typed-event-dedup");
        client.Receive(EtgMultiplayerPlugin.AchievementEvent(2u, 101u, Achievement.KILL_BOSS_WITH_GLITTER));
        Check(clientPlatform.unlocks.Count == 2 && client.Applied() == 2,
            "distinct-typed-event-retains-original-api-despite-existing-platform-progress");
        client.Client(999u);
        client.ClearSent();
        client.Receive(delivered);
        Check(clientPlatform.unlocks.Count == 2 && client.sent.Count == 0, "old-typed-recipient-does-not-award-rebound-client");
        client.Client(101u);
        clientPlatform.throwUnlock = true;
        threw = false;
        byte[] third = EtgMultiplayerPlugin.AchievementEvent(3u, 101u, Achievement.KILL_BOSS_WITH_GLITTER);
        try { client.Receive(third); } catch (InvalidOperationException) { threw = true; }
        clientPlatform.throwUnlock = false;
        Check(threw && client.Applied() == 2 && client.sent.Count == 0,
            "failed-client-original-glitter-api-not-marked-applied-or-acked");
        client.Receive(third);
        Check(clientPlatform.unlocks.Count == 3 && client.Applied() == 3 && client.sent.Count == 1,
            "later-delivery-can-consume-after-original-glitter-api-failure");
        client.Receive(EtgMultiplayerPlugin.Event(4u, 101u, GungeonFlags.ACHIEVEMENT_KILL_JAMMED_BOSS));
        Check(clientPlatform.unlocks.Last() == Achievement.BEAT_A_JAMMED_BOSS
            && clientStats.writes.SequenceEqual(new[] { GungeonFlags.ACHIEVEMENT_KILL_JAMMED_BOSS }),
            "kind0-jammed-consumer-retains-own-original-api-and-300024");
        beforeUnlocks = clientPlatform.unlocks.Count;
        client.Receive(EtgMultiplayerPlugin.Event(5u, 101u, GungeonFlags.BOSSKILLED_BULLET_KING));
        Check(clientPlatform.unlocks.Count == beforeUnlocks && clientStats.writes.Last() == GungeonFlags.BOSSKILLED_BULLET_KING,
            "kind0-ordinary-consumer-remains-original-setflag-only");
        client.ClearSent();
        EtgMultiplayerPlugin.UnlockSharedJammedBossAchievement(clientPlatform, Achievement.KILL_BOSS_WITH_GLITTER, 0);
        Check(clientPlatform.unlocks.Count == beforeUnlocks + 1 && client.sent.Count == 0,
            "client-original-glitter-source-does-not-loop-host-event");
        client.Epoch(12u);
        client.Receive(EtgMultiplayerPlugin.AchievementEvent(1u, 101u, Achievement.KILL_BOSS_WITH_GLITTER));
        Check(client.Applied() == 1 && clientPlatform.unlocks.Count == beforeUnlocks + 2,
            "new-run-event-id-reuse-model-outer-envelope-is-not-tested");
        client.Leave();
        Check(client.Applied() == 0 && clientStats.flags.Contains(GungeonFlags.BOSSKILLED_OLDKING),
            "leave-clears-delivery-state-not-own-account-progress");

        byte[] typed = EtgMultiplayerPlugin.AchievementEvent(9u, 101u, Achievement.KILL_BOSS_WITH_GLITTER);
        Check(EtgMultiplayerPlugin.Valid(typed), "boundary-accepts-only-real-glitter-typed-kind");
        Check(!EtgMultiplayerPlugin.Valid(EtgMultiplayerPlugin.AchievementEvent(9u, 101u, Achievement.BEAT_A_JAMMED_BOSS))
            && !EtgMultiplayerPlugin.Valid(EtgMultiplayerPlugin.AchievementEvent(9u, 101u, (Achievement)48))
            && !EtgMultiplayerPlugin.Valid(EtgMultiplayerPlugin.AchievementEvent(9u, 101u, (Achievement)10000))
            && !EtgMultiplayerPlugin.Valid(EtgMultiplayerPlugin.AchievementEvent(9u, 101u, (Achievement)300024)),
            "typed-boundary-rejects-neighbor-enum-jammed-and-flag-values");
        Check(!EtgMultiplayerPlugin.Valid(EtgMultiplayerPlugin.Event(9u, 101u, (GungeonFlags)47))
            && !EtgMultiplayerPlugin.Valid(EtgMultiplayerPlugin.Event(9u, 101u, GungeonFlags.NONE)),
            "flag-boundary-does-not-admit-glitter-enum-or-none");
        typed[5] = 2;
        Check(!EtgMultiplayerPlugin.Valid(typed), "unknown-tag-is-rejected-at-wire-boundary");
        typed[5] = 1; typed[6] = 1;
        Check(!EtgMultiplayerPlugin.Valid(typed), "reserved-header-remains-zero");
        typed[6] = 0;
        Check(!EtgMultiplayerPlugin.Valid(typed.Take(19).ToArray())
            && !EtgMultiplayerPlugin.Valid(typed.Concat(new byte[] { 0 }).ToArray()), "typed-event-keeps-exact-twenty-byte-length");
        Check(!EtgMultiplayerPlugin.Valid(EtgMultiplayerPlugin.AchievementEvent(0u, 101u, Achievement.KILL_BOSS_WITH_GLITTER))
            && !EtgMultiplayerPlugin.Valid(EtgMultiplayerPlugin.AchievementEvent(9u, 0u, Achievement.KILL_BOSS_WITH_GLITTER)),
            "typed-event-retains-original-nonzero-event-and-binding-boundary");
        typed[7] = 198;
        Check(!EtgMultiplayerPlugin.Valid(typed), "old-198-peer-cannot-silently-mix-new-typed-contract");
        Check(WireProtocol.Revision == 255 && WireProtocol.CompatibilityRevision == 280 && WireProtocol.ScopeOf(0xE9) == WireProtocol.ScopeRun
            && WireProtocol.ScopeOf(0xEA) == WireProtocol.ScopeRun, "candidate200-retains-existing-event-and-ack-run-scope");
        TransportOpcodePolicy policy;
        Check(EtgMultiplayerTransportPolicy.TryGet(0xE9, out policy) && policy.Channel == ChannelId.Event
            && policy.Delivery == DeliveryKind.ReliableNoNagle, "typed-event-retains-reliable-event-policy");
        Check(EtgMultiplayerTransportPolicy.TryGet(0xEA, out policy) && policy.Channel == ChannelId.Event
            && policy.Delivery == DeliveryKind.ReliableNoNagle, "typed-ack-retains-reliable-event-policy");
        Console.WriteLine("DAY_RUINER_ACHIEVEMENT checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
