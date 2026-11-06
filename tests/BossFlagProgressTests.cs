using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using EtgMultiplayer;
using HarmonyLib;

namespace UnityEngine
{
    public static class Time { public static float unscaledTime; }
}

public enum PlayableCharacters { Pilot, Bullet, Robot, Eevee }
public class PlayerController
{
    public PlayableCharacters characterIdentity;
    public bool downed;
    public bool CharacterUsesRandomGuns;
}
public class GameManager
{
    public static GameManager Instance = new GameManager();
    public PlayerController PrimaryPlayer = new PlayerController();
}

public enum GungeonFlags
{
    NONE = 0, TUTORIAL_COMPLETED = 1, TUTORIAL_RECEIVED_META_CURRENCY = 2,
    BOSSKILLED_BULLET_KING = 10000, BOSSKILLED_BULLET_BROS = 10010, BOSSKILLED_GATLING_GULL = 10100,
    BOSSKILLED_MEDUZI = 10110, BOSSKILLED_BASHELLISK = 10120, BOSSKILLED_TANK = 10130,
    BOSSKILLED_POWDERSKULL = 10140, BOSSKILLED_DOORMIMIC = 10150, BOSSKILLED_STATUES = 10160,
    BOSSKILLED_DEMONWALL = 10170, BOSSKILLED_OLDKING = 10180, BOSSKILLED_BLOBULORD = 10190,
    BOSSKILLED_BUNKER_BOSS = 10200, BOSSKILLED_BLOCKNER = 10210, BOSSKILLED_RESOURCEFULRAT = 10220,
    BOSSKILLED_BEHOLSTER = 10300, BOSSKILLED_HIGH_PRIEST = 10400, BOSSKILLED_DRAGUN = 10500,
    BOSSKILLED_DRAGUN_WITH_ROBOT = 10501, BOSSKILLED_DRAGUN_WITH_BULLET = 10502,
    BOSSKILLED_DRAGUN_TURBO_MODE = 10503, BOSSKILLED_DRAGUN_PARADOX = 10504,
    BOSSKILLED_HELICOPTER = 10505, BOSSKILLED_MINEFLAYER = 10600,
    BOSSKILLED_MINI_PHANTOM_BLOCKNER = 10601, BOSSKILLED_MINI_FUSELIER = 10602,
    BOSSKILLED_ROGUE_PAST = 18001, BOSSKILLED_LICH = 19000, BOSSKILLED_HIGHDRAGUN = 19001,
    BOSSKILLED_BOSSRUSH = 19700, SORCERESS_BLESSED_MODE_COMPLETE = 55515
}

public class GameStatsManager
{
    public static GameStatsManager Instance;
    public readonly HashSet<GungeonFlags> flags = new HashSet<GungeonFlags>();
    public readonly List<GungeonFlags> writes = new List<GungeonFlags>();
    public bool beastmode;
    public int achievements, beastAchievements;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void SetFlag(GungeonFlags flag, bool value)
    {
        if (flag == GungeonFlags.NONE) return;
        if (value) flags.Add(flag); else flags.Remove(flag);
        writes.Add(flag);
        if (value) achievements++;
        if (value && flag == GungeonFlags.BOSSKILLED_DRAGUN && beastmode) beastAchievements++;
    }
}

public class FakeActor
{
    public bool alreadyRewarded, transformed, setsFlag = true;
    public GungeonFlags flag = GungeonFlags.BOSSKILLED_BULLET_KING;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Rewards(GameStatsManager manager)
    {
        if (alreadyRewarded || transformed) return;
        if (setsFlag)
        {
            manager.SetFlag(flag, true);
            if ((flag == GungeonFlags.BOSSKILLED_DRAGUN || flag == GungeonFlags.BOSSKILLED_HIGHDRAGUN)
                && GameManager.Instance.PrimaryPlayer.CharacterUsesRandomGuns)
                manager.SetFlag(GungeonFlags.SORCERESS_BLESSED_MODE_COMPLETE, true);
        }
        alreadyRewarded = true;
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Activation(GameStatsManager manager) { manager.SetFlag(flag, true); }
}

public class FakeBro
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Death(GameStatsManager manager, bool otherBro)
    {
        if (!otherBro) manager.SetFlag(GungeonFlags.BOSSKILLED_BULLET_BROS, true);
    }
}

public class FakeStatues
{
    public int living = 4;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Death(GameStatsManager manager)
    {
        living--;
        if (living == 0) manager.SetFlag(GungeonFlags.BOSSKILLED_STATUES, true);
    }
}

namespace EtgMultiplayer
{
    public struct PeerHandle : IEquatable<PeerHandle>
    {
        public int id;
        public PeerHandle(int value) { id = value; }
        public bool Equals(PeerHandle other) { return id == other.id; }
        public override bool Equals(object value) { return value is PeerHandle && Equals((PeerHandle)value); }
        public override int GetHashCode() { return id; }
    }
    public enum ChannelId { Control, State, Event, Bulk }
    public enum DeliveryKind { Unreliable, UnreliableNoDelay, Reliable, ReliableNoNagle }
    public partial class EtgMultiplayerPlugin
    {
        private const uint Magic = WireProtocol.Magic;
        private const byte ProtocolRevision = WireProtocol.Revision;
        private const float PeerTimeout = 8f;
        private sealed class Peer
        {
            public PeerHandle handle;
            public int assignedSlot;
            public float lastRx;
            public uint originBinding;
            public bool connected = true;
        }
        public static EtgMultiplayerPlugin Instance;
        private bool sessionStarted = true, IsClient;
        private Guid wireSessionId = new Guid("01000000000000000000000000000000");
        private uint sessionEpoch = 11u, localOriginBinding, currentEnvelopeBinding;
        private int hostFloorCounter = 1;
        private PeerHandle manualPeer = new PeerHandle(0);
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        public readonly List<byte[]> sent = new List<byte[]>();
        public readonly List<PeerHandle> destinations = new List<PeerHandle>();
        public readonly List<int> writesAtSend = new List<int>();
        private bool PeerSendable(PeerHandle target) { return peers[target].connected; }
        private void SendWorldPacket(byte[] packet, PeerHandle target)
        {
            sent.Add(packet); destinations.Add(target); writesAtSend.Add(GameStatsManager.Instance.writes.Count);
        }
        public void Activate(GameStatsManager manager) { Instance = this; GameStatsManager.Instance = manager; }
        public void Client(uint binding) { IsClient = true; localOriginBinding = binding; }
        public void Started(bool started) { sessionStarted = started; }
        public void AddPeer(int handle, int slot, uint binding, float silence, bool connected)
        {
            PeerHandle target = new PeerHandle(handle);
            peers[target] = new Peer { handle = target, assignedSlot = slot, originBinding = binding,
                lastRx = silence, connected = connected };
        }
        public void Rebind(int handle, uint binding) { peers[new PeerHandle(handle)].originBinding = binding; }
        public void RemovePeer(int handle) { peers.Remove(new PeerHandle(handle)); }
        public void Receive(byte[] packet) { HandleBossFlagProgress(packet); }
        public void Ack(byte[] packet, int handle, uint binding)
        {
            currentEnvelopeBinding = binding;
            HandleBossFlagProgressAck(packet, peers[new PeerHandle(handle)]);
        }
        public void Tick() { TickBossFlagProgress(); }
        public void Floor(int floor) { hostFloorCounter = floor; }
        public void Epoch(uint epoch) { sessionEpoch = epoch; }
        public void Wire(Guid wire) { wireSessionId = wire; }
        public void Leave() { sessionEpoch = 0u; RefreshBossFlagProgressRun(); }
        public int Pending() { return pendingBossFlagProgress.Count; }
        public int Applied() { return appliedBossFlagProgress.Count; }
        public void ClearSent() { sent.Clear(); destinations.Clear(); writesAtSend.Clear(); }
        public static bool Valid(byte[] packet)
        {
            return packet != null && packet.Length >= 8 && BitConverter.ToUInt32(packet, 0) == Magic
                && (packet[4] == MsgBossFlagProgress || packet[4] == MsgBossFlagProgressAck)
                && BossFlagProgressPacketValid(packet);
        }
        public static byte[] Event(uint eventId, uint binding, GungeonFlags flag)
        {
            byte[] packet = new byte[20];
            Array.Copy(BitConverter.GetBytes(Magic), packet, 4);
            packet[4] = MsgBossFlagProgress; packet[7] = ProtocolRevision;
            Array.Copy(BitConverter.GetBytes(eventId), 0, packet, 8, 4);
            Array.Copy(BitConverter.GetBytes(binding), 0, packet, 12, 4);
            Array.Copy(BitConverter.GetBytes((int)flag), 0, packet, 16, 4);
            return packet;
        }
        public static byte[] AckPacket(uint eventId)
        {
            byte[] packet = new byte[12];
            Array.Copy(BitConverter.GetBytes(Magic), packet, 4);
            packet[4] = MsgBossFlagProgressAck; packet[7] = ProtocolRevision;
            Array.Copy(BitConverter.GetBytes(eventId), 0, packet, 8, 4);
            return packet;
        }
    }
}

internal static class BossFlagProgressTests
{
    private static int checks, failures;
    private static void Check(bool condition, string name)
    {
        checks++; if (!condition) failures++;
        Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
    }
    public static int Main()
    {
        MethodInfo setFlag = typeof(GameStatsManager).GetMethod("SetFlag");
        MethodInfo replacement = typeof(EtgMultiplayerPlugin).GetMethod("SetSharedBossFlag");
        CodeInstruction call = new CodeInstruction(OpCodes.Callvirt, setFlag);
        CodeInstruction[] rewritten = EtgMultiplayerPlugin.BossFlagProgressTranspiler(new[] { call }).ToArray();
        Check(rewritten.Length == 1 && rewritten[0].opcode == OpCodes.Call && rewritten[0].Calls(replacement),
            "transpiler-replaces-only-setflag-with-same-stack-wrapper");
        CodeInstruction untouched = new CodeInstruction(OpCodes.Ret);
        Check(EtgMultiplayerPlugin.BossFlagProgressTranspiler(new[] { untouched }).Single() == untouched,
            "unrelated-instructions-remain-unchanged");
        Harmony harmony = new Harmony("etgm.634.clr.standins");
        foreach (MethodInfo method in new[] { typeof(FakeActor).GetMethod("Rewards"), typeof(FakeBro).GetMethod("Death"),
            typeof(FakeStatues).GetMethod("Death") })
            harmony.Patch(method, transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BossFlagProgressTranspiler"));
        UnityEngine.Time.unscaledTime = 0f;
        EtgMultiplayerPlugin host = new EtgMultiplayerPlugin(); GameStatsManager hostStats = new GameStatsManager();
        host.Activate(hostStats); host.AddPeer(1, 1, 101u, 0f, true); host.AddPeer(2, 2, 102u, 0f, true);
        host.AddPeer(3, 0, 103u, 0f, true); host.AddPeer(4, 3, 104u, 8f, true); host.AddPeer(5, 3, 105u, 0f, false);
        FakeActor ordinary = new FakeActor(); ordinary.Rewards(hostStats);
        Check(hostStats.writes.Count == 1 && hostStats.flags.Contains(GungeonFlags.BOSSKILLED_BULLET_KING),
            "host-native-flag-write-is-not-repeated");
        Check(host.sent.Count == 2 && host.destinations.All(target => target.id == 1 || target.id == 2),
            "event-time-audience-excludes-unassigned-timeout-disconnected");
        Check(host.writesAtSend.All(count => count == 1), "publishing-occurs-after-original-native-flag-write");
        byte[] first = host.sent[0];
        Check(EtgMultiplayerPlugin.Valid(first) && first.Length == 20 && first[4] == 0xE9
            && BitConverter.ToUInt32(first, 8) == 1u && BitConverter.ToUInt32(first, 12) == 101u
            && BitConverter.ToInt32(first, 16) == 10000, "dedicated-event-carries-original-flag-and-recipient");
        host.ClearSent(); ordinary.Rewards(hostStats);
        Check(host.sent.Count == 0 && hostStats.writes.Count == 1, "already-rewarded-actor-model-does-not-publish");
        new FakeActor { transformed = true }.Rewards(hostStats);
        Check(host.sent.Count == 0 && hostStats.writes.Count == 1, "new-transformed-actor-model-does-not-publish");
        new FakeActor { setsFlag = false }.Rewards(hostStats);
        Check(host.sent.Count == 0 && hostStats.writes.Count == 1, "actor-without-bound-flag-does-not-publish");
        new FakeActor().Activation(hostStats);
        Check(host.sent.Count == 0 && hostStats.writes.Count == 2, "activation-is-not-a-patched-reward-source");
        new FakeActor().Rewards(hostStats);
        Check(host.sent.Count == 2 && BitConverter.ToUInt32(host.sent[0], 8) == 2u,
            "host-already-has-flag-still-publishes-new-qualified-event");

        GungeonFlags[] excluded = { GungeonFlags.NONE, GungeonFlags.TUTORIAL_COMPLETED,
            GungeonFlags.BOSSKILLED_ROGUE_PAST, GungeonFlags.BOSSKILLED_LICH, GungeonFlags.BOSSKILLED_BOSSRUSH,
            GungeonFlags.BOSSKILLED_BLOCKNER, GungeonFlags.BOSSKILLED_DRAGUN_WITH_ROBOT,
            GungeonFlags.BOSSKILLED_DRAGUN_WITH_BULLET, GungeonFlags.BOSSKILLED_DRAGUN_PARADOX,
            GungeonFlags.BOSSKILLED_DRAGUN_TURBO_MODE, GungeonFlags.SORCERESS_BLESSED_MODE_COMPLETE };
        host.ClearSent(); foreach (GungeonFlags flag in excluded) new FakeActor { flag = flag }.Rewards(hostStats);
        Check(host.sent.Count == 0 && excluded.Where(flag => flag != GungeonFlags.NONE).All(flag => hostStats.flags.Contains(flag)),
            "excluded-tutorial-past-mode-character-and-unbound-flags-keep-native-write-only");
        EtgMultiplayerPlugin.SetSharedBossFlag(hostStats, GungeonFlags.BOSSKILLED_BULLET_KING, false);
        Check(host.sent.Count == 0 && !hostStats.flags.Contains(GungeonFlags.BOSSKILLED_BULLET_KING),
            "false-flag-write-keeps-native-removal-without-award-event");
        FakeBro bro = new FakeBro(); bro.Death(hostStats, true);
        Check(host.sent.Count == 0 && !hostStats.flags.Contains(GungeonFlags.BOSSKILLED_BULLET_BROS),
            "first-bro-death-model-does-not-grant-group-flag");
        bro.Death(hostStats, false);
        Check(host.sent.Count == 2 && BitConverter.ToInt32(host.sent[0], 16) == 10010,
            "last-bro-death-model-publishes-original-direct-writer");
        FakeStatues statues = new FakeStatues(); host.ClearSent();
        for (int index = 0; index < 3; index++) statues.Death(hostStats);
        Check(host.sent.Count == 0 && !hostStats.flags.Contains(GungeonFlags.BOSSKILLED_STATUES),
            "first-three-statue-deaths-model-do-not-grant-group-flag");
        statues.Death(hostStats);
        Check(host.sent.Count == 2 && BitConverter.ToInt32(host.sent[0], 16) == 10160,
            "fourth-statue-death-model-publishes-original-direct-writer");

        EtgMultiplayerPlugin client = new EtgMultiplayerPlugin(); GameStatsManager clientStats = new GameStatsManager();
        clientStats.flags.Add(GungeonFlags.BOSSKILLED_OLDKING); client.Client(101u); client.Activate(clientStats); client.Receive(first);
        Check(clientStats.writes.Count == 1 && clientStats.flags.Contains(GungeonFlags.BOSSKILLED_BULLET_KING)
            && clientStats.flags.Contains(GungeonFlags.BOSSKILLED_OLDKING), "client-keeps-own-old-flags-and-applies-only-event-flag");
        Check(client.sent.Count == 1 && EtgMultiplayerPlugin.Valid(client.sent[0]) && client.sent[0][4] == 0xEA
            && client.sent[0].Length == 12, "client-emits-valid-dedicated-ack-without-source-loop");
        client.Receive(first);
        Check(clientStats.writes.Count == 1 && clientStats.achievements == 1 && client.sent.Count == 2,
            "same-event-retransmission-does-not-repeat-native-side-effects");
        client.Floor(2); client.Receive(first);
        Check(client.Applied() == 1 && clientStats.writes.Count == 1, "same-run-floor-change-keeps-dedup");
        client.Receive(EtgMultiplayerPlugin.Event(2u, 101u, GungeonFlags.BOSSKILLED_BULLET_KING));
        Check(clientStats.writes.Count == 2 && client.Applied() == 2,
            "distinct-qualified-event-keeps-original-idempotent-flag-side-effects");
        client.Client(999u); client.ClearSent(); client.Receive(first);
        Check(client.sent.Count == 0 && clientStats.writes.Count == 2, "old-recipient-event-does-not-award-rebound-client");
        client.Client(101u); client.Epoch(12u); client.Receive(first);
        Check(client.Applied() == 1 && clientStats.writes.Count == 3, "new-epoch-resets-delivery-not-own-flags");
        client.Wire(new Guid("02000000000000000000000000000000")); client.Receive(first);
        Check(client.Applied() == 1 && clientStats.writes.Count == 4, "new-wire-resets-delivery-namespace");
        client.Leave(); Check(client.Applied() == 0, "explicit-leave-clears-applied-events");
        clientStats.beastmode = true; client.Receive(EtgMultiplayerPlugin.Event(3u, 101u, GungeonFlags.BOSSKILLED_DRAGUN));
        Check(clientStats.beastAchievements == 1, "client-original-setflag-keeps-own-beastmode-consumer");

        host.Activate(hostStats); host.ClearSent(); host.AddPeer(6, 3, 106u, 0f, true);
        UnityEngine.Time.unscaledTime = 0.2f; host.Tick();
        Check(host.sent.Count == 0, "retry-respects-original-cadence");
        UnityEngine.Time.unscaledTime = 0.36f; host.Tick();
        Check(host.sent.Count == 8 && host.destinations.All(target => target.id == 1 || target.id == 2)
            && object.ReferenceEquals(first, host.sent[0]), "retry-keeps-original-four-event-audiences-not-late-joiner");
        host.Ack(EtgMultiplayerPlugin.AckPacket(1u), 1, 999u); host.ClearSent();
        UnityEngine.Time.unscaledTime = 0.8f; host.Tick();
        Check(host.sent.Count == 8, "wrong-envelope-binding-does-not-retire-recipient");
        host.Ack(EtgMultiplayerPlugin.AckPacket(1u), 1, 101u); host.Ack(EtgMultiplayerPlugin.AckPacket(1u), 1, 101u);
        host.ClearSent(); UnityEngine.Time.unscaledTime = 1.2f; host.Tick();
        Check(host.sent.Count == 7 && host.Pending() == 4, "ack-retires-own-recipient-and-duplicate-is-idempotent");
        host.Ack(EtgMultiplayerPlugin.AckPacket(1u), 2, 102u);
        Check(host.Pending() == 3, "both-recipient-acks-retire-only-matching-event");
        host.Rebind(1, 201u); host.RemovePeer(2); host.ClearSent(); UnityEngine.Time.unscaledTime = 1.6f; host.Tick();
        Check(host.sent.Count == 0 && host.Pending() == 0, "rebound-and-departed-connections-drop-old-pending-events");
        host.Epoch(12u); host.Tick(); host.ClearSent(); new FakeActor().Rewards(hostStats);
        Check(host.sent.Count == 2 && BitConverter.ToUInt32(host.sent[0], 8) == 1u, "new-run-starts-source-event-counter-fresh");
        host.Leave(); Check(host.Pending() == 0, "explicit-leave-clears-pending-events");
        host.ClearSent(); host.Started(false); new FakeActor().Rewards(hostStats);
        Check(host.sent.Count == 0 && hostStats.flags.Contains(GungeonFlags.BOSSKILLED_BULLET_KING),
            "non-network-run-preserves-original-flag-writer");

        EtgMultiplayerPlugin catalogue = new EtgMultiplayerPlugin(); GameStatsManager catalogueStats = new GameStatsManager();
        catalogue.AddPeer(1, 1, 301u, 0f, true); catalogue.Activate(catalogueStats);
        int[] shared = { 10000, 10010, 10100, 10110, 10120, 10130, 10140, 10150, 10160, 10170, 10180,
            10190, 10200, 10220, 10300, 10400, 10500, 10505, 10600, 10601, 10602, 19001 };
        foreach (int flag in shared) new FakeActor { flag = (GungeonFlags)flag }.Rewards(catalogueStats);
        Check(catalogue.sent.Count == 22 && catalogue.sent.All(EtgMultiplayerPlugin.Valid)
            && catalogue.sent.Select(packet => BitConverter.ToInt32(packet, 16)).SequenceEqual(shared),
            "all-twenty-two-actual-bound-flags-share-without-guessing-other-enums");
        Check(catalogue.sent.Any(packet => BitConverter.ToInt32(packet, 16) == 10220),
            "rat-mech-dynamic-flag-binding-is-not-dropped-for-missing-controller-hardcode");
        bool excludedRejected = excluded.All(flag => !EtgMultiplayerPlugin.Valid(EtgMultiplayerPlugin.Event(9u, 301u, flag)));
        Check(excludedRejected, "receive-boundary-rejects-all-excluded-flag-kinds");
        byte[] valid = EtgMultiplayerPlugin.Event(9u, 301u, GungeonFlags.BOSSKILLED_BULLET_KING);
        bool truncatedRejected = true;
        for (int length = 0; length < valid.Length; length++)
        {
            byte[] truncated = new byte[length]; Array.Copy(valid, truncated, length);
            truncatedRejected &= !EtgMultiplayerPlugin.Valid(truncated);
        }
        Check(truncatedRejected, "all-truncated-event-lengths-rejected-at-boundary");
        byte[] extra = new byte[21]; Array.Copy(valid, extra, valid.Length);
        Check(!EtgMultiplayerPlugin.Valid(extra), "trailing-event-bytes-rejected");
        byte[] bad = (byte[])valid.Clone(); bad[7] = 179;
        Check(!EtgMultiplayerPlugin.Valid(bad), "prior-revision-event-rejected");
        bad = (byte[])valid.Clone(); bad[5] = 1;
        Check(!EtgMultiplayerPlugin.Valid(bad), "nonzero-header-slot-rejected");
        bad = (byte[])valid.Clone(); bad[6] = 1;
        Check(!EtgMultiplayerPlugin.Valid(bad), "nonzero-header-kind-rejected");
        bad = (byte[])valid.Clone(); Array.Clear(bad, 8, 4);
        Check(!EtgMultiplayerPlugin.Valid(bad), "zero-event-id-rejected");
        bad = (byte[])valid.Clone(); Array.Clear(bad, 12, 4);
        Check(!EtgMultiplayerPlugin.Valid(bad), "zero-recipient-binding-rejected");
        bad = (byte[])valid.Clone(); bad[4] = 0xE7;
        Check(!EtgMultiplayerPlugin.Valid(bad), "stat-opcode-is-not-a-boss-flag-event");
        Check(EtgMultiplayerPlugin.Valid(valid) && EtgMultiplayerPlugin.Valid(EtgMultiplayerPlugin.AckPacket(9u)),
            "valid-event-and-ack-accepted");
        Check(WireProtocol.ScopeOf(0xE9) == WireProtocol.ScopeRun && WireProtocol.ScopeOf(0xEA) == WireProtocol.ScopeRun,
            "event-and-ack-are-run-scoped");
        Check(WireProtocol.Revision == 217, "candidate-protocol-is-217");
        TransportOpcodePolicy policy;
        Check(EtgMultiplayerTransportPolicy.TryGet(0xE9, out policy) && policy.Channel == ChannelId.Event
            && policy.Delivery == DeliveryKind.ReliableNoNagle, "event-policy-is-reliable-no-nagle");
        Check(EtgMultiplayerTransportPolicy.TryGet(0xEA, out policy) && policy.Channel == ChannelId.Event
            && policy.Delivery == DeliveryKind.ReliableNoNagle, "ack-policy-is-reliable-no-nagle");

        PlayableCharacters[] characters = { PlayableCharacters.Robot, PlayableCharacters.Bullet, PlayableCharacters.Eevee };
        GungeonFlags[] ownFlags = { GungeonFlags.BOSSKILLED_DRAGUN_WITH_ROBOT, GungeonFlags.BOSSKILLED_DRAGUN_WITH_BULLET,
            GungeonFlags.BOSSKILLED_DRAGUN_PARADOX };
        foreach (GungeonFlags dragun in new[] { GungeonFlags.BOSSKILLED_DRAGUN, GungeonFlags.BOSSKILLED_HIGHDRAGUN })
        {
            for (int index = 0; index < characters.Length; index++)
            {
                EtgMultiplayerPlugin personal = new EtgMultiplayerPlugin();
                GameStatsManager personalStats = new GameStatsManager();
                personal.Client(501u); personal.Activate(personalStats);
                GameManager.Instance.PrimaryPlayer.characterIdentity = characters[index];
                GameManager.Instance.PrimaryPlayer.downed = true;
                byte[] dragunEvent = EtgMultiplayerPlugin.Event(1u, 501u, dragun);
                personal.Receive(dragunEvent);
                Check(personalStats.flags.Contains(dragun) && personalStats.flags.Contains(ownFlags[index])
                    && ownFlags.Where(flag => flag != ownFlags[index]).All(flag => !personalStats.flags.Contains(flag))
                    && personalStats.writes.Count == 2, "own-character-only-" + characters[index] + "-" + dragun);
                personal.Receive(dragunEvent);
                Check(personalStats.writes.Count == 2 && personalStats.achievements == 2,
                    "duplicate-does-not-repeat-own-character-flag-" + characters[index] + "-" + dragun);
                GameManager.Instance.PrimaryPlayer.characterIdentity = PlayableCharacters.Pilot;
                personal.Receive(dragunEvent);
                Check(personalStats.writes.Count == 2, "changing-character-does-not-reconsume-old-event-" + characters[index] + "-" + dragun);
            }
        }
        EtgMultiplayerPlugin ordinaryCharacter = new EtgMultiplayerPlugin();
        GameStatsManager ordinaryCharacterStats = new GameStatsManager();
        ordinaryCharacter.Client(601u); ordinaryCharacter.Activate(ordinaryCharacterStats);
        GameManager.Instance.PrimaryPlayer.characterIdentity = PlayableCharacters.Pilot;
        ordinaryCharacter.Receive(EtgMultiplayerPlugin.Event(1u, 601u, GungeonFlags.BOSSKILLED_DRAGUN));
        Check(ordinaryCharacterStats.writes.Count == 1 && ownFlags.All(flag => !ordinaryCharacterStats.flags.Contains(flag)),
            "ordinary-character-only-gets-original-world-dragun-flag");
        GameManager.Instance.PrimaryPlayer.characterIdentity = PlayableCharacters.Robot;
        ordinaryCharacter.Receive(EtgMultiplayerPlugin.Event(2u, 601u, GungeonFlags.BOSSKILLED_BULLET_KING));
        Check(ordinaryCharacterStats.writes.Count == 2 && ownFlags.All(flag => !ordinaryCharacterStats.flags.Contains(flag)),
            "robot-non-dragun-world-event-does-not-grant-character-flag");
        ordinaryCharacter.Client(999u);
        ordinaryCharacter.Receive(EtgMultiplayerPlugin.Event(3u, 601u, GungeonFlags.BOSSKILLED_DRAGUN));
        Check(ordinaryCharacterStats.writes.Count == 2 && ownFlags.All(flag => !ordinaryCharacterStats.flags.Contains(flag)),
            "rebound-character-does-not-earn-old-recipient-dragun-event");
        foreach (GungeonFlags dragun in new[] { GungeonFlags.BOSSKILLED_DRAGUN, GungeonFlags.BOSSKILLED_HIGHDRAGUN })
        {
            foreach (bool hostBlessed in new[] { false, true })
            {
                foreach (bool clientBlessed in new[] { false, true })
                {
                    EtgMultiplayerPlugin blessingHost = new EtgMultiplayerPlugin();
                    GameStatsManager blessingHostStats = new GameStatsManager();
                    blessingHost.AddPeer(1, 1, 701u, 0f, true); blessingHost.Activate(blessingHostStats);
                    GameManager.Instance.PrimaryPlayer = new PlayerController { characterIdentity = PlayableCharacters.Pilot,
                        CharacterUsesRandomGuns = hostBlessed };
                    new FakeActor { flag = dragun }.Rewards(blessingHostStats);
                    string scenario = dragun + "-host-" + hostBlessed + "-client-" + clientBlessed;
                    Check(blessingHostStats.flags.Contains(dragun)
                        && blessingHostStats.flags.Contains(GungeonFlags.SORCERESS_BLESSED_MODE_COMPLETE) == hostBlessed
                        && blessingHostStats.writes.Count == (hostBlessed ? 2 : 1), "host-own-native-blessing-write-" + scenario);
                    Check(blessingHost.sent.Count == 1 && EtgMultiplayerPlugin.Valid(blessingHost.sent[0])
                        && BitConverter.ToInt32(blessingHost.sent[0], 16) == (int)dragun
                        && blessingHost.writesAtSend.Single() == 1, "only-world-qualification-published-before-personal-write-" + scenario);
                    EtgMultiplayerPlugin blessingClient = new EtgMultiplayerPlugin();
                    GameStatsManager blessingClientStats = new GameStatsManager();
                    blessingClient.Client(701u); blessingClient.Activate(blessingClientStats);
                    GameManager.Instance.PrimaryPlayer = new PlayerController { characterIdentity = PlayableCharacters.Pilot,
                        CharacterUsesRandomGuns = clientBlessed, downed = true };
                    byte[] blessingEvent = blessingHost.sent[0];
                    blessingClient.Receive(blessingEvent);
                    Check(blessingClientStats.flags.Contains(dragun)
                        && blessingClientStats.flags.Contains(GungeonFlags.SORCERESS_BLESSED_MODE_COMPLETE) == clientBlessed
                        && blessingClientStats.writes.Count == (clientBlessed ? 2 : 1), "client-own-blessing-not-host-condition-" + scenario);
                    GameManager.Instance.PrimaryPlayer.CharacterUsesRandomGuns = !clientBlessed;
                    blessingClient.Receive(blessingEvent);
                    Check(blessingClientStats.writes.Count == (clientBlessed ? 2 : 1)
                        && blessingClientStats.achievements == (clientBlessed ? 2 : 1)
                        && blessingClient.sent.Count == 2 && blessingClient.Applied() == 1,
                        "duplicate-does-not-recheck-new-blessing-or-repeat-writer-" + scenario);
                }
            }
        }
        EtgMultiplayerPlugin retainedBlessing = new EtgMultiplayerPlugin();
        GameStatsManager retainedBlessingStats = new GameStatsManager();
        retainedBlessingStats.flags.Add(GungeonFlags.SORCERESS_BLESSED_MODE_COMPLETE);
        retainedBlessing.Client(801u); retainedBlessing.Activate(retainedBlessingStats);
        GameManager.Instance.PrimaryPlayer = new PlayerController { characterIdentity = PlayableCharacters.Pilot };
        retainedBlessing.Receive(EtgMultiplayerPlugin.Event(1u, 801u, GungeonFlags.BOSSKILLED_DRAGUN));
        Check(retainedBlessingStats.flags.Contains(GungeonFlags.SORCERESS_BLESSED_MODE_COMPLETE)
            && retainedBlessingStats.writes.Count == 1, "unblessed-client-keeps-old-personal-flag-without-regrant");
        EtgMultiplayerPlugin otherBossBlessing = new EtgMultiplayerPlugin();
        GameStatsManager otherBossBlessingStats = new GameStatsManager();
        otherBossBlessing.Client(802u); otherBossBlessing.Activate(otherBossBlessingStats);
        GameManager.Instance.PrimaryPlayer = new PlayerController { characterIdentity = PlayableCharacters.Pilot,
            CharacterUsesRandomGuns = true };
        otherBossBlessing.Receive(EtgMultiplayerPlugin.Event(1u, 802u, GungeonFlags.BOSSKILLED_BULLET_KING));
        Check(otherBossBlessingStats.writes.Count == 1
            && !otherBossBlessingStats.flags.Contains(GungeonFlags.SORCERESS_BLESSED_MODE_COMPLETE),
            "blessed-client-other-boss-does-not-grant-completion");
        EtgMultiplayerPlugin unqualifiedBlessing = new EtgMultiplayerPlugin();
        GameStatsManager unqualifiedBlessingStats = new GameStatsManager();
        unqualifiedBlessing.AddPeer(1, 1, 803u, 0f, true); unqualifiedBlessing.Activate(unqualifiedBlessingStats);
        new FakeActor { flag = GungeonFlags.BOSSKILLED_DRAGUN, setsFlag = false }.Rewards(unqualifiedBlessingStats);
        Check(unqualifiedBlessingStats.writes.Count == 0 && unqualifiedBlessing.sent.Count == 0,
            "blessing-does-not-bypass-original-bound-world-qualification");
        EtgMultiplayerPlugin offlineBlessing = new EtgMultiplayerPlugin();
        GameStatsManager offlineBlessingStats = new GameStatsManager();
        offlineBlessing.Started(false); offlineBlessing.Activate(offlineBlessingStats);
        new FakeActor { flag = GungeonFlags.BOSSKILLED_DRAGUN }.Rewards(offlineBlessingStats);
        Check(offlineBlessingStats.writes.Count == 2 && offlineBlessing.sent.Count == 0
            && offlineBlessingStats.flags.Contains(GungeonFlags.SORCERESS_BLESSED_MODE_COMPLETE),
            "offline-original-personal-blessing-writer-remains-local");
        Console.WriteLine("BOSS_FLAG_PROGRESS checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
