using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using EtgMultiplayer;
using HarmonyLib;

public sealed class FakeOtherMetaSource
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Pickup(GameStatsManager manager) { manager.RegisterStatChange(TrackedStats.META_CURRENCY, 3f); }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Spend(GameStatsManager manager) { manager.RegisterStatChange(TrackedStats.META_CURRENCY, -2f); }
}

internal static class SuperRushMetaTests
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
        string order = arguments.Length == 0 ? "meta-first" : arguments[0];
        string[] names = order == "meta-first"
            ? new[] { "SuperRushMetaProgressTranspiler", "BossFlagProgressTranspiler", "PersonalCharacterProgressTranspiler" }
            : new[] { "PersonalCharacterProgressTranspiler", "BossFlagProgressTranspiler", "SuperRushMetaProgressTranspiler" };
        MethodInfo originalStat = typeof(GameStatsManager).GetMethod("RegisterStatChange", new[] { typeof(TrackedStats), typeof(float) });
        MethodInfo wrongOverload = typeof(GameStatsManager).GetMethod("RegisterStatChange", new[] { typeof(TrackedStats), typeof(int) });
        MethodInfo world = typeof(GameStatsManager).GetMethod("SetFlag");
        MethodInfo personal = typeof(GameStatsManager).GetMethod("SetCharacterSpecificFlag",
            new[] { typeof(CharacterSpecificGungeonFlags), typeof(bool) });
        IEnumerable<CodeInstruction> mapped = new[] { new CodeInstruction(OpCodes.Callvirt, world),
            new CodeInstruction(OpCodes.Callvirt, personal), new CodeInstruction(OpCodes.Callvirt, originalStat),
            new CodeInstruction(OpCodes.Callvirt, wrongOverload) };
        foreach (string name in names)
            mapped = (IEnumerable<CodeInstruction>)typeof(EtgMultiplayerPlugin).GetMethod(name).Invoke(null, new object[] { mapped });
        CodeInstruction[] rewritten = mapped.ToArray();
        Check(rewritten[0].Calls(typeof(EtgMultiplayerPlugin).GetMethod("SetSharedBossFlag"))
            && rewritten[1].Calls(typeof(EtgMultiplayerPlugin).GetMethod("SetPersonalCharacterProgressFlag"))
            && rewritten[2].Calls(typeof(EtgMultiplayerPlugin).GetMethod("RegisterSuperRushMeta")),
            "three-exact-transpilers-map-distinct-writer-families-" + order);
        Check(rewritten.Take(3).All(instruction => instruction.opcode == OpCodes.Call)
            && rewritten[3].Calls(wrongOverload) && rewritten[3].opcode == OpCodes.Callvirt,
            "same-stack-static-wrappers-leave-int-overload-unchanged");
        MethodInfo moveNext = AccessTools.EnumeratorMoveNext(typeof(FakeSuperRushDirector).GetMethod("OnDeathExplosionsCR"));
        Harmony harmony = new Harmony("etgm.671.clr." + order);
        for (int index = 0; index < names.Length; index++)
            harmony.Patch(moveNext, transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), names[index])
                { priority = Priority.First - index * 100 });
        Check(Harmony.GetPatchInfo(moveNext).Transpilers.Count == 3, "real-harmony-installs-three-on-one-clr-iterator");

        UnityEngine.Time.unscaledTime = 0f;
        EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
        GameStatsManager hostStats = new GameStatsManager { meta = 41f, sessionCharacter = PlayableCharacters.Soldier };
        host.Activate(hostStats);
        host.AddPeer(1, 1, 101u, 0f, true);
        host.AddPeer(2, 2, 102u, 0f, true);
        host.AddPeer(3, 0, 103u, 0f, true);
        host.AddPeer(4, 3, 104u, 8f, true);
        host.AddPeer(5, 3, 105u, 0f, false);
        FakeSuperRushDirector director = new FakeSuperRushDirector();
        IEnumerator flow = director.OnDeathExplosionsCR();
        Check(hostStats.meta == 41f && host.sent.Count == 0, "iterator-construction-is-not-ten-meta-award");
        Check(flow.MoveNext() && (string)flow.Current == "death" && hostStats.metaCalls == 0,
            "original-death-wait-standin-does-not-call-meta-writer");
        director.deathComplete = true;
        Check(flow.MoveNext() && (string)flow.Current == "clockhair" && host.sent.Count == 0,
            "clockhair-wait-does-not-infer-meta-from-boss-death");
        director.clockhairComplete = true;
        Check(flow.MoveNext() && (string)flow.Current == "super-tail" && hostStats.metaCalls == 0
            && host.sent.Count == 2 && host.sent.All(packet => packet[5] == 2),
            "original1100-precedes-super-tail-and-does-not-grant-meta");
        Check(!flow.MoveNext() && hostStats.meta == 51f && hostStats.metaWrites == 1 && hostStats.metaCalls == 1,
            "host-original-source-adds-ten-once-to-own-prior-balance");
        Check(hostStats.writes.SequenceEqual(new[] { GungeonFlags.SHERPA_SUPERBOSSRUSH_COMPLETE,
            GungeonFlags.BOSSKILLED_SUPERBOSSRUSH }) && hostStats.worldWritesAtVictory == 2
            && hostStats.characterWritesAtVictory == 1, "existing-world-and-personal-writers-remain-before-victory");
        Check(hostStats.eventsAtMetaWrite.SequenceEqual(new[] { 6 }) && host.sent.Count == 8,
            "meta-publication-follows-original-increment-and-two-world-events");
        Check(host.destinations.All(target => target.id == 1 || target.id == 2),
            "fixed-audience-excludes-host-unassigned-timeout-and-offline");
        byte[][] firstClient = host.sent.Where(packet => BitConverter.ToUInt32(packet, 12) == 101u).ToArray();
        Check(firstClient.Length == 4 && firstClient.Select(packet => packet[5]).SequenceEqual(new byte[] { 2, 0, 0, 3 })
            && firstClient.Select(packet => BitConverter.ToInt32(packet, 16)).SequenceEqual(new[] { 1100, 30023, 19705, 25 })
            && firstClient.Select(packet => BitConverter.ToUInt32(packet, 8)).SequenceEqual(new uint[] { 1u, 2u, 3u, 4u }),
            "three-kinds-share-existing-event-sequence-without-conflating-ledgers");
        Check(host.sent.All(packet => packet.Length == 20 && packet[4] == 0xE9 && packet[7] == 255
            && EtgMultiplayerPlugin.Valid(packet)), "all-four-events-use-current-twenty-byte-union");
        Check(!flow.MoveNext() && hostStats.meta == 51f && host.sent.Count == 8,
            "completed-iterator-cannot-repeat-direct-reward");

        EtgMultiplayerPlugin client = new EtgMultiplayerPlugin();
        GameStatsManager clientStats = new GameStatsManager { meta = 7f, sessionCharacter = PlayableCharacters.Robot };
        client.Client(101u);
        client.Activate(clientStats);
        foreach (byte[] packet in firstClient) client.Deliver(packet);
        Check(clientStats.meta == 17f && clientStats.metaCalls == 1 && clientStats.metaWrites == 1,
            "client-adds-original-ten-to-own-balance-not-host-total");
        Check(clientStats.writes.Count == 2 && clientStats.characterWrites.Count == 1
            && clientStats.characterWrites[0].character == PlayableCharacters.Robot,
            "client-world-personal-and-meta-keep-separate-original-consumers");
        Check(client.sent.Count == 4 && client.sent.All(packet => packet.Length == 12 && packet[4] == 0xEA
            && EtgMultiplayerPlugin.Valid(packet)) && client.sent.Last()[5] == 3, "meta-consumption-uses-existing-valid-kind-three-ack");
        foreach (byte[] packet in firstClient.Reverse()) client.Deliver(packet);
        Check(clientStats.meta == 17f && clientStats.metaWrites == 1 && client.Applied() == 4 && client.sent.Count == 8,
            "reordered-duplicate-events-ack-without-repeating-ten");
        client.Floor(2);
        client.Deliver(firstClient.Last());
        Check(clientStats.metaWrites == 1 && client.Applied() == 4, "floor-change-within-run-keeps-meta-deduplicated");
        clientStats.sessionActive = false;
        int duplicateAcks = client.sent.Count;
        client.Deliver(firstClient.Last());
        Check(client.sent.Count == duplicateAcks + 1 && clientStats.metaWrites == 1,
            "already-applied-event-still-acks-after-session-ended");
        clientStats.sessionActive = true;
        byte[] newEvent = (byte[])firstClient.Last().Clone();
        Array.Copy(BitConverter.GetBytes(5u), 0, newEvent, 8, 4);
        client.Deliver(newEvent);
        Check(clientStats.meta == 27f && clientStats.metaWrites == 2, "new-qualified-meta-event-is-not-suppressed-by-prior-award");
        client.Client(999u);
        Array.Copy(BitConverter.GetBytes(6u), 0, newEvent, 8, 4);
        int beforeWrongBinding = client.sent.Count;
        client.Deliver(newEvent);
        Check(clientStats.meta == 27f && client.sent.Count == beforeWrongBinding,
            "new-event-to-old-recipient-binding-does-not-credit-or-ack");

        EtgMultiplayerPlugin waitingClient = new EtgMultiplayerPlugin();
        GameStatsManager waitingStats = new GameStatsManager { meta = 3f, sessionActive = false };
        waitingClient.Client(102u);
        waitingClient.Activate(waitingStats);
        byte[] waitingEvent = host.sent.FirstOrDefault(packet => packet[5] == 3 && BitConverter.ToUInt32(packet, 12) == 102u);
        Check(waitingEvent != null, "second-recipient-has-actual-source-meta-packet");
        if (waitingEvent == null) return 1;
        waitingClient.Deliver(waitingEvent);
        Check(waitingStats.metaCalls == 0 && waitingStats.metaWrites == 0 && waitingClient.Applied() == 0
            && waitingClient.sent.Count == 0, "client-without-session-does-not-call-noop-writer-mark-or-ack");
        waitingClient.Deliver(waitingEvent);
        Check(waitingStats.meta == 3f && waitingClient.sent.Count == 0 && waitingClient.Applied() == 0,
            "still-no-session-retry-remains-unconsumed");
        waitingStats.sessionActive = true;
        waitingClient.Deliver(waitingEvent);
        Check(waitingStats.meta == 13f && waitingStats.metaWrites == 1 && waitingClient.Applied() == 1
            && waitingClient.sent.Count == 1, "same-valid-event-retries-into-real-session-once");
        waitingClient.Deliver(waitingEvent);
        Check(waitingStats.meta == 13f && waitingStats.metaWrites == 1 && waitingClient.sent.Count == 2,
            "post-recovery-duplicate-only-acks");

        host.Activate(hostStats);
        host.ClearSent();
        host.AddPeer(6, 3, 106u, 0f, true);
        UnityEngine.Time.unscaledTime = 0.2f;
        host.Tick();
        Check(host.sent.Count == 0, "existing-retry-interval-is-not-accelerated");
        UnityEngine.Time.unscaledTime = 0.36f;
        host.Tick();
        Check(host.sent.Count == 8 && host.sent.Count(packet => packet[5] == 3) == 2
            && host.destinations.All(target => target.id == 1 || target.id == 2),
            "unacked-meta-retries-only-original-audience-not-late-joiner");
        host.Ack(EtgMultiplayerPlugin.AckPacket(4u, 3), 1, 999u);
        host.Ack(EtgMultiplayerPlugin.AckPacket(4u, 3), 1, 101u);
        host.Ack(EtgMultiplayerPlugin.AckPacket(4u, 3), 1, 101u);
        host.ClearSent();
        UnityEngine.Time.unscaledTime = 0.8f;
        host.Tick();
        Check(host.sent.Count(packet => packet[5] == 3) == 1
            && host.sent.Where(packet => packet[5] == 3).All(packet => BitConverter.ToUInt32(packet, 12) == 102u),
            "matching-ack-retires-only-one-meta-recipient");
        host.Ack(EtgMultiplayerPlugin.AckPacket(4u, 3), 2, 102u);
        Check(host.Pending() == 3, "both-meta-acks-do-not-retire-world-or-personal-events");
        host.Rebind(1, 201u);
        host.RemovePeer(2);
        host.ClearSent();
        UnityEngine.Time.unscaledTime = 1.2f;
        host.Tick();
        Check(host.sent.Count == 0 && host.Pending() == 0, "old-recipient-incarnation-does-not-transfer-award-history");
        host.Epoch(12u);
        EtgMultiplayerPlugin.RegisterSuperRushMeta(hostStats, TrackedStats.META_CURRENCY, 10f);
        Check(host.sent.Count == 2 && host.sent.All(packet => BitConverter.ToUInt32(packet, 8) == 1u),
            "new-epoch-starts-fresh-event-counter-with-current-recipients");
        host.Leave();
        Check(host.Pending() == 0, "leave-clears-pending-meta-with-existing-run-reset");

        EtgMultiplayerPlugin noSession = new EtgMultiplayerPlugin();
        GameStatsManager noSessionStats = new GameStatsManager { meta = 5f, sessionActive = false };
        noSession.Activate(noSessionStats);
        noSession.AddPeer(1, 1, 101u, 0f, true);
        IEnumerator noSessionFlow = new FakeSuperRushDirector { deathComplete = true, clockhairComplete = true }.OnDeathExplosionsCR();
        while (noSessionFlow.MoveNext()) { }
        Check(noSessionStats.metaCalls == 1 && noSessionStats.metaWrites == 0 && noSessionStats.meta == 5f,
            "host-no-session-keeps-original-normal-return-without-increment");
        Check(noSession.sent.Count(packet => packet[5] == 3) == 0,
            "host-no-session-normal-return-does-not-publish-ten");
        Check(noSessionStats.writes.Count == 2 && noSessionStats.characterWrites.Count == 1,
            "meta-session-test-does-not-reclassify-existing-flag-writers");
        foreach (FakeRushMode mode in new[] { FakeRushMode.Normal, FakeRushMode.BossRush })
        {
            EtgMultiplayerPlugin ordinary = new EtgMultiplayerPlugin();
            GameStatsManager ordinaryStats = new GameStatsManager { meta = 11f };
            ordinary.Activate(ordinaryStats);
            ordinary.AddPeer(1, 1, 101u, 0f, true);
            IEnumerator ordinaryFlow = new FakeSuperRushDirector { deathComplete = true, clockhairComplete = true,
                mode = mode, temporaryEevee = true }.OnDeathExplosionsCR();
            while (ordinaryFlow.MoveNext()) { }
            Check(ordinaryStats.metaCalls == 0 && ordinaryStats.meta == 11f
                && ordinary.sent.All(packet => packet[5] != 3), "non-super-does-not-award-direct-ten-" + mode);
            Check(ordinaryStats.writes.SequenceEqual(new[] { GungeonFlags.FLAG_EEVEE_UNLOCKED }),
                "non-super-keeps-original-eevee-only-local-write-" + mode);
        }
        EtgMultiplayerPlugin restart = new EtgMultiplayerPlugin();
        GameStatsManager restartStats = new GameStatsManager();
        restart.Activate(restartStats);
        restart.AddPeer(1, 1, 101u, 0f, true);
        IEnumerator restartFlow = new FakeSuperRushDirector { deathComplete = true, clockhairComplete = true,
            eeveeRestart = true }.OnDeathExplosionsCR();
        Check(!restartFlow.MoveNext() && restartStats.metaCalls == 0 && restartStats.writes.Count == 0,
            "eevee-early-restart-does-not-reach-meta-or-world-super-tail");
        EtgMultiplayerPlugin other = new EtgMultiplayerPlugin();
        GameStatsManager otherStats = new GameStatsManager { meta = 4f };
        other.Activate(otherStats);
        other.AddPeer(1, 1, 101u, 0f, true);
        new FakeOtherMetaSource().Pickup(otherStats);
        new FakeOtherMetaSource().Spend(otherStats);
        Check(otherStats.meta == 5f && otherStats.metaWrites == 2 && other.sent.Count == 0,
            "unpatched-pickup-and-spending-remain-personal-not-super-income");
        otherStats.RegisterStatChange(TrackedStats.META_CURRENCY, 10);
        Check(otherStats.metaOverloadWrites == 1 && otherStats.meta == 5f && other.sent.Count == 0,
            "int-overload-is-not-float-super-source");
        otherStats.RegisterStatChange(TrackedStats.ENEMIES_KILLED, 1f);
        Check(otherStats.meta == 5f && other.sent.Count == 0, "other-stat-is-not-a-super-meta-event");
        other.Started(false);
        EtgMultiplayerPlugin.RegisterSuperRushMeta(otherStats, TrackedStats.META_CURRENCY, 10f);
        Check(otherStats.meta == 15f && other.sent.Count == 0, "offline-original-call-keeps-ten-without-publish");
        other.Started(true);
        other.Client(101u);
        EtgMultiplayerPlugin.RegisterSuperRushMeta(otherStats, TrackedStats.META_CURRENCY, 10f);
        Check(otherStats.meta == 25f && other.sent.Count == 0,
            "artificial-client-wrapper-preserves-original-call-but-never-publishes");
        EtgMultiplayerPlugin absent = new EtgMultiplayerPlugin();
        GameStatsManager absentStats = new GameStatsManager();
        absent.Activate(absentStats);
        EtgMultiplayerPlugin.Instance = null;
        EtgMultiplayerPlugin.RegisterSuperRushMeta(absentStats, TrackedStats.META_CURRENCY, 10f);
        Check(absentStats.metaCalls == 1 && absentStats.metaWrites == 1 && absentStats.meta == 10f,
            "absent-plugin-keeps-original-ten-without-network-dereference");

        foreach (bool after in new[] { false, true })
        {
            EtgMultiplayerPlugin throwing = new EtgMultiplayerPlugin();
            GameStatsManager throwingStats = new GameStatsManager { throwBeforeMeta = !after, throwAfterMeta = after };
            throwing.Activate(throwingStats);
            throwing.AddPeer(1, 1, 101u, 0f, true);
            bool escaped = false;
            try { EtgMultiplayerPlugin.RegisterSuperRushMeta(throwingStats, TrackedStats.META_CURRENCY, 10f); }
            catch (InvalidOperationException) { escaped = true; }
            Check(escaped && throwing.sent.Count == 0 && throwingStats.metaWrites == (after ? 1 : 0),
                "original-exception-is-not-swallowed-or-marked-delivered-after=" + after);
        }

        byte[] validMeta = EtgMultiplayerPlugin.Event(9u, 101u, (GungeonFlags)25);
        validMeta[5] = 3;
        Check(EtgMultiplayerPlugin.Valid(validMeta) && EtgMultiplayerPlugin.Valid(EtgMultiplayerPlugin.AckPacket(9u, 3)),
            "new-kind-three-meta-and-ack-are-valid");
        Check(new[] { 0, 22, 1100, 19705, 30023 }.All(value => {
            byte[] packet = (byte[])validMeta.Clone();
            Array.Copy(BitConverter.GetBytes(value), 0, packet, 16, 4);
            return !EtgMultiplayerPlugin.Valid(packet);
        }), "meta-kind-rejects-world-personal-and-other-stat-values");
        Check(new byte[] { 0, 2 }.All(kind => {
            byte[] packet = (byte[])validMeta.Clone(); packet[5] = kind;
            return !EtgMultiplayerPlugin.Valid(packet);
        }), "meta-value-cannot-cross-world-or-personal-kind");
        Check(Enumerable.Range(11, 245).All(kind => {
            byte[] packet = (byte[])validMeta.Clone(); packet[5] = (byte)kind;
            return !EtgMultiplayerPlugin.Valid(packet) && !EtgMultiplayerPlugin.Valid(EtgMultiplayerPlugin.AckPacket(9u, (byte)kind));
        }), "all-unknown-event-and-ack-kinds-rejected");
        Check(Enumerable.Range(0, 20).All(length => !EtgMultiplayerPlugin.Valid(validMeta.Take(length).ToArray())),
            "all-truncated-meta-packets-rejected-before-consumption");
        Check(!EtgMultiplayerPlugin.Valid(validMeta.Concat(new byte[] { 0 }).ToArray()), "meta-trailing-byte-rejected");
        Check(new byte[] { 153, 154, 219, 220, 221, 222 }.All(revision => {
            byte[] packet = (byte[])validMeta.Clone(); packet[7] = revision;
            return !EtgMultiplayerPlugin.Valid(packet);
        }), "old-and-other-candidate-revisions-cannot-mix-with278");
        Check(new[] { 6, 8, 12 }.All(offset => {
            byte[] packet = (byte[])validMeta.Clone();
            if (offset == 6) packet[6] = 1; else Array.Clear(packet, offset, 4);
            return !EtgMultiplayerPlugin.Valid(packet);
        }), "reserved-byte-zero-event-and-zero-binding-invalid");
        Check(WireProtocol.Revision == 255 && WireProtocol.CompatibilityRevision == 278 && WireProtocol.ScopeOf(0xE9) == WireProtocol.ScopeRun
            && WireProtocol.ScopeOf(0xEA) == WireProtocol.ScopeRun, "meta-union-retains-run-scope");
        TransportOpcodePolicy policy;
        Check(EtgMultiplayerTransportPolicy.TryGet(0xE9, out policy) && policy.Channel == ChannelId.Event
            && policy.Delivery == DeliveryKind.ReliableNoNagle, "meta-reuses-existing-reliable-event-policy");
        WireEnvelope envelope;
        string error;
        Guid oldWire = new Guid("01000000000000000000000000000000");
        byte[] datagram = EnvelopeCodec.Write(validMeta, WireProtocol.ScopeRun, 1, 11u, oldWire, 101u);
        Check(EnvelopeCodec.TryRead(datagram, datagram.Length, out envelope, out error)
            && envelope.SessionEpoch == 11u && envelope.WireSessionId == oldWire && envelope.Scope == WireProtocol.ScopeRun,
            "actual-envelope-codec-retains-meta-run-identity-not-a-live-receive-test");
        Console.WriteLine("SUPER_RUSH_META order=" + order + " checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
