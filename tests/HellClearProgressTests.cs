using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using EtgMultiplayer;
using HarmonyLib;

public enum CharacterSpecificGungeonFlags
{
    NONE = 0, KILLED_PAST = 1000, KILLED_PAST_ALTERNATE_COSTUME = 1001, CLEARED_BULLET_HELL = 1100
}

public enum PlayableCharacters
{
    Pilot, Convict, Robot, Ninja, Cosmonaut, Soldier, Guide, CoopCultist, Bullet, Eevee, Gunslinger
}

public partial class GameStatsManager
{
    public sealed class CharacterWrite
    {
        public PlayableCharacters character;
        public CharacterSpecificGungeonFlags flag;
        public bool value;
    }

    public PlayableCharacters sessionCharacter;
    public bool alternateCostume, temporaryEevee, secondaryAlternateCostume;
    public readonly Dictionary<PlayableCharacters, HashSet<CharacterSpecificGungeonFlags>> characterFlags =
        new Dictionary<PlayableCharacters, HashSet<CharacterSpecificGungeonFlags>>();
    public readonly List<CharacterWrite> characterWrites = new List<CharacterWrite>();
    public readonly List<int> eventsAtCharacterWrite = new List<int>();

    [MethodImpl(MethodImplOptions.NoInlining)]
    public void SetCharacterSpecificFlag(CharacterSpecificGungeonFlags flag, bool value)
    {
        SetCharacterSpecificFlag(sessionCharacter, flag, value);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public void SetCharacterSpecificFlag(PlayableCharacters character, CharacterSpecificGungeonFlags flag, bool value)
    {
        HashSet<CharacterSpecificGungeonFlags> saved;
        if (!characterFlags.TryGetValue(character, out saved))
        {
            saved = new HashSet<CharacterSpecificGungeonFlags>();
            characterFlags.Add(character, saved);
        }
        if (value) saved.Add(flag); else saved.Remove(flag);
        characterWrites.Add(new CharacterWrite { character = character, flag = flag, value = value });
        eventsAtCharacterWrite.Add(EtgMultiplayerPlugin.Instance == null ? -1 : EtgMultiplayerPlugin.Instance.sent.Count);
        if (flag == CharacterSpecificGungeonFlags.KILLED_PAST)
        {
            if (character != PlayableCharacters.CoopCultist && temporaryEevee) SetFlag(GungeonFlags.FLAG_EEVEE_UNLOCKED, true);
            if (character == PlayableCharacters.CoopCultist ? secondaryAlternateCostume : alternateCostume)
            {
                if (value) saved.Add(CharacterSpecificGungeonFlags.KILLED_PAST_ALTERNATE_COSTUME);
                else saved.Remove(CharacterSpecificGungeonFlags.KILLED_PAST_ALTERNATE_COSTUME);
                if (value) SetFlag(GungeonFlags.ITEMSPECIFIC_ALTERNATE_GUNS_UNLOCKED, true);
            }
        }
    }
}

public sealed class FakeHellDirector
{
    public bool deathComplete, clockhairComplete, primaryPresent = true, completed;
    public PlayableCharacters primaryCharacter = PlayableCharacters.Robot;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public IEnumerator OnDeathExplosionsCR()
    {
        while (!deathComplete) yield return "death";
        while (!clockhairComplete) yield return "clockhair";
        if (primaryPresent)
            GameStatsManager.Instance.SetCharacterSpecificFlag(CharacterSpecificGungeonFlags.CLEARED_BULLET_HELL, true);
        completed = true;
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public bool Deliver(byte[] packet)
        {
            if (!Valid(packet)) return false;
            if (packet[4] == MsgBossFlagProgress && IsClient) HandleBossFlagProgress(packet);
            return true;
        }

        public static byte[] HellEvent(uint eventId, uint binding)
        {
            byte[] packet = Event(eventId, binding, (GungeonFlags)1100);
            packet[5] = 1;
            return packet;
        }

        public static byte[] AckPacket(uint eventId, byte kind)
        {
            byte[] packet = AckPacket(eventId);
            packet[5] = kind;
            return packet;
        }
    }
}

internal static class HellClearProgressTests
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
        MethodInfo sessionWriter = typeof(GameStatsManager).GetMethod("SetCharacterSpecificFlag",
            new[] { typeof(CharacterSpecificGungeonFlags), typeof(bool) });
        MethodInfo explicitWriter = typeof(GameStatsManager).GetMethod("SetCharacterSpecificFlag",
            new[] { typeof(PlayableCharacters), typeof(CharacterSpecificGungeonFlags), typeof(bool) });
        MethodInfo wrapper = typeof(EtgMultiplayerPlugin).GetMethod("SetPersonalCharacterProgressFlag");
        CodeInstruction original = new CodeInstruction(OpCodes.Callvirt, sessionWriter);
        CodeInstruction[] rewritten = EtgMultiplayerPlugin.PersonalCharacterProgressTranspiler(new[] { original }).ToArray();
        Check(rewritten.Length == 1 && rewritten[0].opcode == OpCodes.Call && rewritten[0].Calls(wrapper),
            "hell-transpiler-replaces-only-two-argument-session-writer");
        CodeInstruction explicitCall = new CodeInstruction(OpCodes.Callvirt, explicitWriter);
        Check(EtgMultiplayerPlugin.PersonalCharacterProgressTranspiler(new[] { explicitCall }).Single() == explicitCall,
            "explicit-character-overload-is-not-intercepted");
        CodeInstruction worldCall = new CodeInstruction(OpCodes.Callvirt, typeof(GameStatsManager).GetMethod("SetFlag"));
        Check(EtgMultiplayerPlugin.PersonalCharacterProgressTranspiler(new[] { worldCall }).Single() == worldCall,
            "world-and-super-flags-are-not-intercepted-by-hell-transpiler");
        CodeInstruction unrelated = new CodeInstruction(OpCodes.Ret);
        Check(EtgMultiplayerPlugin.PersonalCharacterProgressTranspiler(new[] { unrelated }).Single() == unrelated,
            "hell-transpiler-keeps-unrelated-instructions");
        MethodInfo iterator = AccessTools.EnumeratorMoveNext(typeof(FakeHellDirector).GetMethod("OnDeathExplosionsCR"));
        Check(iterator.Name == "MoveNext" && typeof(IEnumerator).IsAssignableFrom(iterator.DeclaringType),
            "real-harmony-resolves-clr-generated-iterator-movenext");
        Harmony harmony = new Harmony("etgm.661.clr.standins");
        harmony.Patch(iterator, transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PersonalCharacterProgressTranspiler"));
        harmony.Patch(typeof(FakeActor).GetMethod("Rewards"),
            transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BossFlagProgressTranspiler"));

        UnityEngine.Time.unscaledTime = 0f;
        EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
        GameStatsManager hostStats = new GameStatsManager { sessionCharacter = PlayableCharacters.Soldier };
        host.Activate(hostStats);
        host.AddPeer(1, 1, 101u, 0f, true);
        host.AddPeer(2, 2, 102u, 0f, true);
        host.AddPeer(3, 0, 103u, 0f, true);
        host.AddPeer(4, 3, 104u, 8f, true);
        host.AddPeer(5, 3, 105u, 0f, false);
        FakeHellDirector director = new FakeHellDirector();
        IEnumerator death = director.OnDeathExplosionsCR();
        Check(hostStats.characterWrites.Count == 0 && host.sent.Count == 0,
            "constructing-iterator-does-not-award-progress");
        Check(death.MoveNext() && (string)death.Current == "death" && hostStats.characterWrites.Count == 0
            && host.sent.Count == 0, "death-wait-model-does-not-award-progress");
        director.deathComplete = true;
        Check(death.MoveNext() && (string)death.Current == "clockhair" && hostStats.characterWrites.Count == 0
            && host.sent.Count == 0, "clockhair-wait-model-does-not-award-progress");
        Check(death.MoveNext() && hostStats.characterWrites.Count == 0 && host.sent.Count == 0,
            "unfinished-clockhair-model-remains-without-writer-or-event");
        director.clockhairComplete = true;
        Check(!death.MoveNext() && director.completed, "qualified-clr-iterator-completes-normally");
        Check(hostStats.characterWrites.Count == 1 && hostStats.characterWrites[0].character == PlayableCharacters.Soldier
            && hostStats.characterWrites[0].flag == CharacterSpecificGungeonFlags.CLEARED_BULLET_HELL
            && hostStats.characterWrites[0].value, "host-original-writer-is-once-for-own-session-character");
        Check(!hostStats.characterFlags.ContainsKey(director.primaryCharacter) && hostStats.writes.Count == 0,
            "host-primary-identity-and-world-flags-do-not-replace-session-character");
        Check(hostStats.eventsAtCharacterWrite.SequenceEqual(new[] { 0 }) && host.sent.Count == 2,
            "hell-event-is-published-after-original-standin-writer");
        Check(host.destinations.Select(target => target.id).SequenceEqual(new[] { 1, 2 }),
            "hell-event-freezes-only-assigned-live-sendable-audience");
        byte[] first = host.sent.FirstOrDefault();
        byte[] second = host.sent.Skip(1).FirstOrDefault();
        Check(first != null && EtgMultiplayerPlugin.Valid(first) && first.Length == 20 && first[4] == 0xE9
            && first[5] == 1 && first[6] == 0 && first[7] == 232 && BitConverter.ToInt32(first, 16) == 1100,
            "hell-event-is-existing-e9-twenty-bytes-kind-one-original-1100");
        Check(first != null && second != null && BitConverter.ToUInt32(first, 8) == 1u
            && BitConverter.ToUInt32(second, 8) == 1u && BitConverter.ToUInt32(first, 12) == 101u
            && BitConverter.ToUInt32(second, 12) == 102u, "hell-event-shares-event-id-not-recipient-binding");
        Check(!death.MoveNext() && hostStats.characterWrites.Count == 1,
            "completed-iterator-does-not-invoke-writer-again");
        byte[] delivered = first ?? EtgMultiplayerPlugin.HellEvent(1u, 101u);

        EtgMultiplayerPlugin client = new EtgMultiplayerPlugin();
        GameStatsManager clientStats = new GameStatsManager { sessionCharacter = PlayableCharacters.Robot };
        clientStats.characterFlags.Add(PlayableCharacters.Robot,
            new HashSet<CharacterSpecificGungeonFlags> { CharacterSpecificGungeonFlags.KILLED_PAST });
        clientStats.characterFlags.Add(PlayableCharacters.Soldier,
            new HashSet<CharacterSpecificGungeonFlags> { CharacterSpecificGungeonFlags.KILLED_PAST_ALTERNATE_COSTUME });
        client.Client(101u);
        client.Activate(clientStats);
        Check(client.Deliver(delivered), "client-receive-boundary-accepts-qualified-hell-event");
        Check(clientStats.characterWrites.Count == 1 && clientStats.characterWrites[0].character == PlayableCharacters.Robot,
            "client-writes-own-session-character-not-host-soldier");
        Check(clientStats.characterFlags[PlayableCharacters.Robot].Contains(CharacterSpecificGungeonFlags.CLEARED_BULLET_HELL)
            && clientStats.characterFlags[PlayableCharacters.Robot].Contains(CharacterSpecificGungeonFlags.KILLED_PAST),
            "client-keeps-own-old-past-flag-and-adds-only-hell-clear");
        Check(!clientStats.characterFlags[PlayableCharacters.Soldier].Contains(CharacterSpecificGungeonFlags.CLEARED_BULLET_HELL)
            && clientStats.characterFlags[PlayableCharacters.Soldier].Contains(CharacterSpecificGungeonFlags.KILLED_PAST_ALTERNATE_COSTUME),
            "client-does-not-copy-host-role-or-overwrite-other-character-history");
        Check(clientStats.writes.Count == 0 && client.sent.Count == 1 && EtgMultiplayerPlugin.Valid(client.sent[0])
            && client.sent[0].Length == 12 && client.sent[0][4] == 0xEA && client.sent[0][5] == 1,
            "personal-consumer-emits-existing-kind-one-ack-not-world-writer-or-source-loop");
        client.Deliver(delivered);
        Check(clientStats.characterWrites.Count == 1 && client.Applied() == 1 && client.sent.Count == 2,
            "duplicate-hell-event-does-not-repeat-character-writer-but-acks-again");
        client.Floor(2);
        client.Deliver(delivered);
        Check(clientStats.characterWrites.Count == 1 && client.Applied() == 1,
            "same-run-floor-change-keeps-hell-dedup");
        client.Deliver(EtgMultiplayerPlugin.HellEvent(2u, 101u));
        Check(clientStats.characterWrites.Count == 2 && client.Applied() == 2,
            "distinct-qualified-hell-event-retains-original-writer-semantics");
        client.Deliver(EtgMultiplayerPlugin.Event(3u, 101u, GungeonFlags.BOSSKILLED_BULLET_KING));
        Check(clientStats.writes.Count == 1 && clientStats.characterWrites.Count == 2 && client.Applied() == 3
            && client.sent.Last()[5] == 0, "world-kind-zero-and-personal-kind-one-share-dedup-not-writers");
        int priorAcknowledgments = client.sent.Count;
        client.Client(999u);
        client.Deliver(EtgMultiplayerPlugin.HellEvent(4u, 101u));
        Check(clientStats.characterWrites.Count == 2 && client.sent.Count == priorAcknowledgments && client.Applied() == 3,
            "rebound-client-does-not-consume-old-recipient-hell-event");
        client.Client(101u);
        client.Epoch(12u);
        client.Deliver(EtgMultiplayerPlugin.HellEvent(1u, 101u));
        Check(clientStats.characterWrites.Count == 3 && client.Applied() == 1,
            "new-epoch-resets-hell-event-namespace-not-personal-history");
        client.Wire(new Guid("02000000000000000000000000000000"));
        client.Deliver(EtgMultiplayerPlugin.HellEvent(1u, 101u));
        Check(clientStats.characterWrites.Count == 4 && client.Applied() == 1,
            "new-wire-session-resets-hell-event-namespace");
        client.Leave();
        Check(client.Applied() == 0 && clientStats.characterFlags[PlayableCharacters.Robot]
            .Contains(CharacterSpecificGungeonFlags.CLEARED_BULLET_HELL), "leave-clears-delivery-cache-not-own-progress");

        EtgMultiplayerPlugin guide = new EtgMultiplayerPlugin();
        GameStatsManager guideStats = new GameStatsManager { sessionCharacter = PlayableCharacters.Guide };
        guide.Client(102u);
        guide.Activate(guideStats);
        guide.Deliver(second ?? EtgMultiplayerPlugin.HellEvent(1u, 102u));
        Check(guideStats.characterWrites.Count == 1 && guideStats.characterWrites[0].character == PlayableCharacters.Guide
            && !guideStats.characterFlags.ContainsKey(PlayableCharacters.Soldier), "second-client-uses-independent-session-role");
        EtgMultiplayerPlugin late = new EtgMultiplayerPlugin();
        GameStatsManager lateStats = new GameStatsManager { sessionCharacter = PlayableCharacters.Bullet };
        late.Client(106u);
        late.Activate(lateStats);
        late.Deliver(EtgMultiplayerPlugin.HellEvent(1u, 101u));
        Check(lateStats.characterWrites.Count == 0 && late.sent.Count == 0 && late.Applied() == 0,
            "late-joiner-cannot-consume-another-recipient-history");

        host.Activate(hostStats);
        host.AddPeer(6, 3, 106u, 0f, true);
        host.ClearSent();
        UnityEngine.Time.unscaledTime = 0.2f;
        host.Tick();
        Check(host.sent.Count == 0, "hell-retry-keeps-existing-cadence");
        UnityEngine.Time.unscaledTime = 0.36f;
        host.Tick();
        Check(host.sent.Count == 2 && host.destinations.All(target => target.id == 1 || target.id == 2)
            && object.ReferenceEquals(host.sent.FirstOrDefault(), first), "hell-retry-keeps-original-packet-and-audience-not-late-joiner");
        host.Ack(EtgMultiplayerPlugin.AckPacket(1u, 1), 1, 999u);
        host.ClearSent();
        UnityEngine.Time.unscaledTime = 0.8f;
        host.Tick();
        Check(host.sent.Count == 2 && host.Pending() == 1, "wrong-envelope-binding-does-not-retire-hell-recipient");
        host.Ack(EtgMultiplayerPlugin.AckPacket(1u, 1), 1, 101u);
        host.Ack(EtgMultiplayerPlugin.AckPacket(1u, 1), 1, 101u);
        host.ClearSent();
        UnityEngine.Time.unscaledTime = 1.2f;
        host.Tick();
        Check(host.sent.Count == 1 && host.destinations[0].id == 2 && host.Pending() == 1,
            "kind-one-ack-retires-only-own-recipient-and-duplicate-is-idempotent");
        host.Rebind(2, 202u);
        host.ClearSent();
        UnityEngine.Time.unscaledTime = 1.6f;
        host.Tick();
        Check(host.sent.Count == 0 && host.Pending() == 0, "rebound-peer-drops-old-hell-delivery-without-history-transfer");

        EtgMultiplayerPlugin unionHost = new EtgMultiplayerPlugin();
        GameStatsManager unionStats = new GameStatsManager { sessionCharacter = PlayableCharacters.CoopCultist };
        unionHost.AddPeer(1, 1, 201u, 0f, true);
        unionHost.Activate(unionStats);
        new FakeActor().Rewards(unionStats);
        FakeHellDirector unionDirector = new FakeHellDirector { deathComplete = true, clockhairComplete = true };
        unionDirector.OnDeathExplosionsCR().MoveNext();
        Check(unionHost.sent.Count == 2 && unionHost.sent[0][5] == 0 && unionHost.sent[1][5] == 1
            && BitConverter.ToUInt32(unionHost.sent[0], 8) == 1u && BitConverter.ToUInt32(unionHost.sent[1], 8) == 2u,
            "both-real-producers-use-one-event-counter-and-distinct-kind");
        Check(unionStats.writes.Count == 1 && unionStats.characterWrites.Count == 1
            && unionStats.characterWrites[0].character == PlayableCharacters.CoopCultist,
            "world-award-and-cultist-session-hell-award-remain-separate");
        unionHost.AddPeer(2, 2, 202u, 0f, true);
        unionHost.ClearSent();
        new FakeHellDirector { deathComplete = true, clockhairComplete = true }.OnDeathExplosionsCR().MoveNext();
        Check(unionHost.sent.Count == 2 && unionHost.destinations.Any(target => target.id == 2)
            && unionHost.sent.All(packet => BitConverter.ToUInt32(packet, 8) == 3u),
            "late-joiner-receives-only-new-qualified-event");
        unionHost.RemovePeer(1);
        unionHost.RemovePeer(2);
        unionHost.ClearSent();
        UnityEngine.Time.unscaledTime = 2f;
        unionHost.Tick();
        Check(unionHost.Pending() == 0 && unionHost.sent.Count == 0, "departed-peers-do-not-retain-hell-history-consumers");
        unionHost.Epoch(12u);
        unionHost.AddPeer(3, 1, 301u, 0f, true);
        new FakeHellDirector { deathComplete = true, clockhairComplete = true }.OnDeathExplosionsCR().MoveNext();
        Check(unionHost.sent.Count == 1 && BitConverter.ToUInt32(unionHost.sent[0], 8) == 1u,
            "new-run-resets-shared-producer-event-counter");
        unionHost.Leave();
        Check(unionHost.Pending() == 0, "leave-clears-pending-personal-awards");

        EtgMultiplayerPlugin offline = new EtgMultiplayerPlugin();
        GameStatsManager offlineStats = new GameStatsManager { sessionCharacter = PlayableCharacters.Eevee };
        offline.Started(false);
        offline.Activate(offlineStats);
        new FakeHellDirector { deathComplete = true, clockhairComplete = true }.OnDeathExplosionsCR().MoveNext();
        Check(offlineStats.characterWrites.Count == 1 && offlineStats.characterWrites[0].character == PlayableCharacters.Eevee
            && offline.sent.Count == 0, "non-network-run-keeps-only-original-session-writer");
        EtgMultiplayerPlugin noPrimary = new EtgMultiplayerPlugin();
        GameStatsManager noPrimaryStats = new GameStatsManager();
        noPrimary.AddPeer(1, 1, 101u, 0f, true);
        noPrimary.Activate(noPrimaryStats);
        new FakeHellDirector { deathComplete = true, clockhairComplete = true, primaryPresent = false }
            .OnDeathExplosionsCR().MoveNext();
        Check(noPrimaryStats.characterWrites.Count == 0 && noPrimary.sent.Count == 0,
            "original-primary-absent-model-does-not-create-hell-award");
        EtgMultiplayerPlugin clientProducer = new EtgMultiplayerPlugin();
        GameStatsManager clientProducerStats = new GameStatsManager { sessionCharacter = PlayableCharacters.Gunslinger };
        clientProducer.Client(101u);
        clientProducer.AddPeer(1, 1, 102u, 0f, true);
        clientProducer.Activate(clientProducerStats);
        EtgMultiplayerPlugin.SetPersonalCharacterProgressFlag(clientProducerStats, CharacterSpecificGungeonFlags.CLEARED_BULLET_HELL, true);
        Check(clientProducerStats.characterWrites.Count == 1 && clientProducer.sent.Count == 0,
            "artificial-client-wrapper-invocation-does-not-publish-host-facts");

        int[] worldFlags = { 10000, 10010, 10100, 10110, 10120, 10130, 10140, 10150, 10160, 10170, 10180,
            10190, 10200, 10220, 10300, 10400, 10500, 10505, 10600, 10601, 10602, 19001 };
        Check(worldFlags.All(flag => EtgMultiplayerPlugin.Valid(EtgMultiplayerPlugin.Event(20u, 101u, (GungeonFlags)flag))),
            "all-original-twenty-two-world-kind-zero-values-remain-valid");
        Check(worldFlags.All(flag => {
            byte[] packet = EtgMultiplayerPlugin.Event(20u, 101u, (GungeonFlags)flag);
            packet[5] = 1;
            return !EtgMultiplayerPlugin.Valid(packet);
        }), "kind-one-rejects-every-world-flag");
        Check(!EtgMultiplayerPlugin.Valid(EtgMultiplayerPlugin.Event(20u, 101u, (GungeonFlags)1100)),
            "kind-zero-rejects-character-1100");
        Check(new[] { 0, 1000, 1001, 1099, 1101 }.All(flag => {
            byte[] packet = EtgMultiplayerPlugin.HellEvent(20u, 101u);
            Array.Copy(BitConverter.GetBytes(flag), 0, packet, 16, 4);
            return !EtgMultiplayerPlugin.Valid(packet);
        }), "kind-one-is-closed-to-only-1100-not-none-or-past");
        Check(Enumerable.Range(10, 246).All(kind => {
            byte[] packet = EtgMultiplayerPlugin.HellEvent(20u, 101u);
            packet[5] = (byte)kind;
            return !EtgMultiplayerPlugin.Valid(packet) && !EtgMultiplayerPlugin.Valid(EtgMultiplayerPlugin.AckPacket(20u, (byte)kind));
        }), "event-and-ack-reject-all-unknown-kinds");
        byte[] valid = EtgMultiplayerPlugin.HellEvent(20u, 101u);
        Check(Enumerable.Range(0, 20).All(length => {
            byte[] packet = new byte[length];
            Array.Copy(valid, packet, length);
            return !EtgMultiplayerPlugin.Valid(packet);
        }), "every-truncated-hell-event-length-is-rejected-at-boundary");
        byte[] validAck = EtgMultiplayerPlugin.AckPacket(20u, 1);
        Check(Enumerable.Range(0, 12).All(length => {
            byte[] packet = new byte[length];
            Array.Copy(validAck, packet, length);
            return !EtgMultiplayerPlugin.Valid(packet);
        }), "every-truncated-kind-one-ack-length-is-rejected-at-boundary");
        byte[] bad = new byte[21];
        Array.Copy(valid, bad, valid.Length);
        Check(!EtgMultiplayerPlugin.Valid(bad), "hell-event-trailing-byte-is-rejected");
        bad = new byte[13];
        Array.Copy(validAck, bad, validAck.Length);
        Check(!EtgMultiplayerPlugin.Valid(bad), "kind-one-ack-trailing-byte-is-rejected");
        Check(new[] { 180, 214, 217, 218 }.All(revision => {
            byte[] packet = (byte[])valid.Clone();
            packet[7] = (byte)revision;
            return !EtgMultiplayerPlugin.Valid(packet);
        }), "prior-parent-and-occupied-218-revisions-cannot-consume-new-union");
        bad = (byte[])valid.Clone();
        bad[6] = 1;
        Check(!EtgMultiplayerPlugin.Valid(bad), "remaining-reserved-header-byte-is-zero-only");
        Check(!EtgMultiplayerPlugin.Valid(EtgMultiplayerPlugin.HellEvent(0u, 101u))
            && !EtgMultiplayerPlugin.Valid(EtgMultiplayerPlugin.AckPacket(0u, 1)), "zero-event-id-is-rejected-for-both-directions");
        Check(!EtgMultiplayerPlugin.Valid(EtgMultiplayerPlugin.HellEvent(20u, 0u)), "zero-recipient-binding-is-rejected");
        bad = (byte[])valid.Clone();
        bad[4] = 0xE7;
        Check(!EtgMultiplayerPlugin.Valid(bad), "stat-message-cannot-be-a-personal-hell-flag-event");
        Check(EtgMultiplayerPlugin.Valid(valid) && EtgMultiplayerPlugin.Valid(validAck)
            && EtgMultiplayerPlugin.Valid(EtgMultiplayerPlugin.AckPacket(20u, 0)), "existing-event-and-both-union-ack-kinds-are-valid");
        Check(WireProtocol.Revision == 232 && WireProtocol.ScopeOf(0xE9) == WireProtocol.ScopeRun
            && WireProtocol.ScopeOf(0xEA) == WireProtocol.ScopeRun, "candidate-232-keeps-both-existing-messages-run-scoped");
        TransportOpcodePolicy policy;
        Check(EtgMultiplayerTransportPolicy.TryGet(0xE9, out policy) && policy.Channel == ChannelId.Event
            && policy.Delivery == DeliveryKind.ReliableNoNagle, "e9-union-keeps-existing-event-reliable-policy");
        Check(EtgMultiplayerTransportPolicy.TryGet(0xEA, out policy) && policy.Channel == ChannelId.Event
            && policy.Delivery == DeliveryKind.ReliableNoNagle, "ea-union-keeps-existing-event-reliable-policy");
        Console.WriteLine("HELL_CLEAR_PROGRESS checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
