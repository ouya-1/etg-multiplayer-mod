using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public static void Destroy(GameObject source) { source.Destroyed = true; }
    }

    public sealed class GameObject : Object
    {
        public readonly string Name;
        public bool Destroyed;
        public GameObject(string name) { Name = name; }
    }

    public static class Mathf
    {
        public static float Clamp(float value, float minimum, float maximum)
        {
            return Math.Max(minimum, Math.Min(maximum, value));
        }
    }
}

namespace Dungeonator
{
    public struct IntVector2
    {
        public int x, y;
        public IntVector2(int first, int second) { x = first; y = second; }
    }

    public sealed class RoomArea
    {
        public IntVector2 basePosition;
        public PrototypeDungeonRoom.RoomCategory PrototypeRoomCategory;
    }

    public sealed class RoomHandler
    {
        public readonly RoomArea area = new RoomArea();
    }
}

public static class PrototypeDungeonRoom
{
    public enum RoomCategory { NORMAL, BOSS }
}

public sealed class PlayerController
{
    public RoomHandler CurrentRoom;
    public bool IsStationary;
    public event Action<PlayerController> OnPreDodgeRoll;

    public bool TryRoll()
    {
        if (OnPreDodgeRoll != null) OnPreDodgeRoll(this);
        return !IsStationary;
    }
}

public class ChallengeModifier
{
    public readonly GameObject gameObject = new GameObject("FixtureModifier");
}

public sealed class ChallengeManager
{
    public readonly List<ChallengeModifier> ActiveChallenges = new List<ChallengeModifier>();
}

public sealed class DodgeRollGameSpeedChallengeModifier : ChallengeModifier
{
    public float SpeedGain = 2.5f, SpeedMax = 1.5f, BossSpeedGain = 1f, BossSpeedMax = 1.3f;
    public PlayerController[] Subscribers;
    public int OriginalRollCalls;
    public int Starts;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Start()
    {
        Starts++;
        foreach (PlayerController player in Subscribers) player.OnPreDodgeRoll += OnDodgeRoll;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void OnDodgeRoll(PlayerController player)
    {
        OriginalRollCalls++;
        BraveTime.ClearMultiplier(gameObject);
        BraveTime.RegisterTimeScaleMultiplier(1.025f, gameObject);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public void OnDestroy()
    {
        foreach (PlayerController player in Subscribers) player.OnPreDodgeRoll -= OnDodgeRoll;
        BraveTime.ClearMultiplier(gameObject);
    }
}

public static class BraveTime
{
    public static readonly Dictionary<GameObject, float> Sources = new Dictionary<GameObject, float>();
    public static readonly List<GameObject> Clears = new List<GameObject>();
    public static int Registers;
    public static bool ChallengeMode = true;

    public static float TimeScale
    {
        get
        {
            float multiplier = 1f;
            foreach (float source in Sources.Values) multiplier *= source;
            return Mathf.Clamp(multiplier, 0f, ChallengeMode ? 1.5f : 1f);
        }
    }

    public static void RegisterTimeScaleMultiplier(float multiplier, GameObject source)
    {
        Registers++;
        float previous;
        if (!Sources.TryGetValue(source, out previous)) previous = 1f;
        Sources[source] = previous * multiplier;
    }

    public static void SetTimeScaleMultiplier(float multiplier, GameObject source)
    {
        Sources[source] = multiplier;
    }

    public static void ClearMultiplier(GameObject source)
    {
        Clears.Add(source);
        Sources.Remove(source);
    }
}

namespace EtgMultiplayer
{
    public static class WireProtocol
    {
        public const uint Magic = 0x4D475445;
    }

    public struct PeerHandle : IEquatable<PeerHandle>
    {
        public int id;
        public bool Equals(PeerHandle other) { return id == other.id; }
        public override bool Equals(object other) { return other is PeerHandle && Equals((PeerHandle)other); }
        public override int GetHashCode() { return id; }
    }

    internal static class WireSessionKey
    {
        public static string ShortId(Guid value) { return value.ToString(); }
    }

    public partial class EtgMultiplayerPlugin
    {
        private sealed class ChallengeRoomGroup
        {
            public RoomHandler Room;
            public ChallengeManager Manager;
            public uint Generation;
            public PlayerController[] Subscribers;
            public bool LocalActive;
        }

        private sealed class Peer
        {
            private static uint nextOriginBinding;
            public int assignedSlot;
            public RoomHandler Room;
            public uint originBinding = ++nextOriginBinding;
            public Guid incarnationId;
            public int spiceStage;
            public bool hasClover, hasChestFriendship, hasBankBag;
            public uint spiceSequence, cloverSequence, superhotSequence;
            public int superhotFloor;
            public SuperhotSample superhot;
        }

        // Shared clock/Spice release dependencies are stubs; only Adrenaline identity effects are tested.
        private struct SuperhotSample { }

        private sealed class OriginBindingTable
        {
            public void Release(uint binding) { }
        }

        private static EtgMultiplayerPlugin Instance;
        private const byte ProtocolRevision = 255;
        private bool sessionStarted, IsClient;
        private int mySlot;
        private PeerHandle manualPeer;
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, ChallengeRoomGroup> challengeRoomGroups =
            new Dictionary<int, ChallengeRoomGroup>();
        private readonly Dictionary<ChallengeModifier, ChallengeRoomGroup> bindings =
            new Dictionary<ChallengeModifier, ChallengeRoomGroup>();
        private readonly List<byte[]> packets = new List<byte[]>();
        private static int checks, failures;
        private uint connectionNonce;
        private Guid localIncarnationId;
        private readonly OriginBindingTable originBindings = new OriginBindingTable();
        private void EnsureLocalIncarnation() { localIncarnationId = Guid.NewGuid(); }
        private void LogBoth(string message) { }
        private void RetirePlayerShotPeer(Peer peer) { }

        private static int NetworkRoomKey(IntVector2 position) { return (position.x << 16) | (position.y & 65535); }
        private static ChallengeRoomGroup ChallengeGroupFor(ChallengeModifier modifier)
        {
            ChallengeRoomGroup group;
            return Instance.bindings.TryGetValue(modifier, out group) ? group : null;
        }
        private RoomHandler ResolveRemoteRoom(Peer peer) { return peer.Room; }
        private void SendWorldPacket(byte[] packet, PeerHandle target) { packets.Add(packet); }
        private bool BroadcastWorldPacket(byte[] packet) { packets.Add(packet); return true; }

        private static void Check(bool success, string name)
        {
            checks++;
            if (!success) failures++;
            Console.WriteLine((success ? "PASS " : "FAIL ") + name);
        }

        private static bool Near(float actual, float expected) { return Math.Abs(actual - expected) < 0.00001f; }

        private ChallengeRoomGroup AddGroup(int first, int second, uint generation, bool boss,
            params PlayerController[] subscribers)
        {
            RoomHandler room = new RoomHandler();
            room.area.basePosition = new IntVector2(first, second);
            room.area.PrototypeRoomCategory = boss ? PrototypeDungeonRoom.RoomCategory.BOSS
                : PrototypeDungeonRoom.RoomCategory.NORMAL;
            ChallengeRoomGroup group = new ChallengeRoomGroup {
                Room = room, Manager = new ChallengeManager(), Generation = generation,
                Subscribers = subscribers, LocalActive = subscribers.Length != 0
            };
            DodgeRollGameSpeedChallengeModifier modifier = new DodgeRollGameSpeedChallengeModifier {
                Subscribers = subscribers
            };
            group.Manager.ActiveChallenges.Add(modifier);
            challengeRoomGroups[NetworkRoomKey(room.area.basePosition)] = group;
            bindings[modifier] = group;
            foreach (PlayerController player in subscribers) player.CurrentRoom = room;
            if (subscribers.Length != 0) modifier.Start();
            return group;
        }

        private static DodgeRollGameSpeedChallengeModifier Modifier(ChallengeRoomGroup group)
        {
            return (DodgeRollGameSpeedChallengeModifier)group.Manager.ActiveChallenges[0];
        }

        private void ReceiveAttempt(byte[] packet, PeerHandle source)
        {
            Check(AdrenalineWire.Valid(packet, ProtocolRevision), "attempt enters through wire boundary");
            HandleClientAdrenalinePacket(packet, source);
        }

        private void ReceiveSnapshot(byte[] packet)
        {
            Check(AdrenalineWire.Valid(packet, ProtocolRevision), "snapshot enters through wire boundary");
            HandleAdrenalinePacket(packet);
        }

        private static byte[] Attempt(ChallengeRoomGroup group, uint sequence, byte slot)
        {
            return AdrenalineWire.BuildAttempt(ProtocolRevision, slot, new AdrenalineAttempt {
                RoomKey = NetworkRoomKey(group.Room.area.basePosition), Generation = group.Generation,
                Sequence = sequence
            });
        }

        private void ResetFixture()
        {
            ClearNetworkAdrenaline();
            challengeRoomGroups.Clear();
            bindings.Clear();
            peers.Clear();
            remotePlayers.Clear();
            packets.Clear();
            BraveTime.Sources.Clear();
            BraveTime.Clears.Clear();
            BraveTime.Registers = 0;
        }

        public static int RunAdrenalineOfflineTests()
        {
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
            Instance = host;
            Harmony harmony = new Harmony("etgm-adrenaline-offline");
            host.InstallNetworkAdrenalineHooks(harmony);
            Patches rollPatches = Harmony.GetPatchInfo(AccessTools.Method(
                typeof(DodgeRollGameSpeedChallengeModifier), "OnDodgeRoll"));
            Patches destroyPatches = Harmony.GetPatchInfo(AccessTools.Method(
                typeof(DodgeRollGameSpeedChallengeModifier), "OnDestroy"));
            Check(rollPatches.Prefixes.Count == 1 && destroyPatches.Transpilers.Count == 1
                && destroyPatches.Postfixes.Count == 0, "real Harmony installs event and destroy hooks");

            PlayerController local = new PlayerController();
            ChallengeRoomGroup ordinary = host.AddGroup(0, 0, 1, false, local);
            DodgeRollGameSpeedChallengeModifier ordinaryModifier = Modifier(ordinary);
            local.TryRoll();
            Check(ordinaryModifier.OriginalRollCalls == 1 && BraveTime.Registers == 1
                && Near(BraveTime.Sources[ordinaryModifier.gameObject], 1.025f), "offline original body remains active");
            ordinaryModifier.OnDestroy();
            Check(!BraveTime.Sources.ContainsKey(ordinaryModifier.gameObject), "offline destroy clears original source");
            int calls = ordinaryModifier.OriginalRollCalls;
            local.TryRoll();
            Check(ordinaryModifier.OriginalRollCalls == calls, "original destroy unsubscribes exact owner event");
            host.ResetFixture();

            host.sessionStarted = true;
            PlayerController secondLocal = new PlayerController();
            ordinary = host.AddGroup(0, 0, 2, false, local, secondLocal);
            ordinaryModifier = Modifier(ordinary);
            local.IsStationary = true;
            Check(!local.TryRoll(), "stationary fixture rejects roll after original pre-roll event");
            secondLocal.TryRoll();
            Check(Near(host.adrenalineRooms[0].Multiplier, 1.05f)
                && host.localAdrenalineAttempts[0].Sequence == 2, "each subscribed pre-roll attempt contributes once");
            Check(ordinaryModifier.OriginalRollCalls == 0 && BraveTime.Registers == 0
                && !BraveTime.Sources.ContainsKey(ordinaryModifier.gameObject), "network original body never registers second factor");
            RoomHandler outside = new RoomHandler();
            local.CurrentRoom = outside;
            local.TryRoll();
            Check(host.localAdrenalineAttempts[0].Sequence == 2, "owner callback outside bound room contributes nothing");
            local.CurrentRoom = ordinary.Room;
            ordinary.LocalActive = false;
            secondLocal.TryRoll();
            Check(host.localAdrenalineAttempts[0].Sequence == 2, "inactive personal group contributes nothing");
            ordinary.LocalActive = true;
            host.ResetFixture();

            ordinary = host.AddGroup(8, 9, 3, false, local);
            int ordinaryKey = NetworkRoomKey(ordinary.Room.area.basePosition);
            PeerHandle firstPeer = new PeerHandle { id = 101 };
            PeerHandle secondPeer = new PeerHandle { id = 102 };
            host.peers[firstPeer] = new Peer { assignedSlot = 1 };
            host.peers[secondPeer] = new Peer { assignedSlot = 2 };
            host.remotePlayers[1] = new Peer { assignedSlot = 1, Room = ordinary.Room };
            host.remotePlayers[2] = new Peer { assignedSlot = 2, Room = ordinary.Room };
            Check(host.peers[firstPeer].Room == null
                && !object.ReferenceEquals(host.peers[firstPeer], host.remotePlayers[1]),
                "connection has no room and uses a separate assigned-slot pose");
            host.TickNetworkAdrenaline(0f);
            host.ReceiveAttempt(Attempt(ordinary, 3, 1), firstPeer);
            Check(Near(host.adrenalineRooms[ordinaryKey].Multiplier, 1.075f), "cumulative ordinal recovers two lost attempt packets");
            if (failures != 0)
            {
                Console.WriteLine("ADRENALINE_OFFLINE checks=" + checks + " failures=" + failures
                    + " nativeUnityExecution=false realTransportExecution=false");
                return 1;
            }
            Check(host.adrenalineRooms[ordinaryKey].RemoteAttempts.ContainsKey(host.peers[firstPeer].originBinding)
                && !host.adrenalineRooms[ordinaryKey].RemoteAttempts.ContainsKey(host.remotePlayers[1].originBinding),
                "pose resolves room while connection binding owns the attempt watermark");
            host.ReceiveAttempt(Attempt(ordinary, 2, 1), firstPeer);
            host.ReceiveAttempt(Attempt(ordinary, 3, 1), firstPeer);
            Check(Near(host.adrenalineRooms[ordinaryKey].Multiplier, 1.075f), "duplicate and reordered attempts do not add again");
            host.ReceiveAttempt(Attempt(ordinary, 1, 2), secondPeer);
            Check(Near(host.adrenalineRooms[ordinaryKey].Multiplier, 1.1f), "authenticated connections own independent ordinals");
            host.remotePlayers[1].Room = outside;
            host.ReceiveAttempt(Attempt(ordinary, 4, 1), firstPeer);
            Check(host.adrenalineRooms[ordinaryKey].RemoteAttempts[host.peers[firstPeer].originBinding] == 3,
                "host current-room mismatch does not advance attempt watermark");
            host.remotePlayers[1].Room = ordinary.Room;
            AdrenalineAttempt stale = AdrenalineWire.ReadAttempt(Attempt(ordinary, 4, 1));
            stale.Generation = 2;
            host.ReceiveAttempt(AdrenalineWire.BuildAttempt(ProtocolRevision, 1, stale), firstPeer);
            Check(host.adrenalineRooms[ordinaryKey].RemoteAttempts[host.peers[firstPeer].originBinding] == 3, "wrong room generation is not accepted");
            byte[] claimedOtherSlot = Attempt(ordinary, 4, 3);
            host.ReceiveAttempt(claimedOtherSlot, firstPeer);
            Check(host.adrenalineRooms[ordinaryKey].RemoteAttempts[host.peers[firstPeer].originBinding] == 4
                && host.adrenalineRooms[ordinaryKey].RemoteAttempts[host.peers[secondPeer].originBinding] == 1,
                "payload slot cannot select another connection's counter");
            host.ResetFixture();

            ordinary = host.AddGroup(1, 1, 4, false, local);
            ordinaryKey = NetworkRoomKey(ordinary.Room.area.basePosition);
            ChallengeRoomGroup boss = host.AddGroup(2, 2, 5, true);
            int bossKey = NetworkRoomKey(boss.Room.area.basePosition);
            host.peers[firstPeer] = new Peer { assignedSlot = 1 };
            host.peers[secondPeer] = new Peer { assignedSlot = 2 };
            host.remotePlayers[1] = new Peer { assignedSlot = 1, Room = ordinary.Room };
            host.remotePlayers[2] = new Peer { assignedSlot = 2, Room = boss.Room };
            host.TickNetworkAdrenaline(0f);
            Check(Modifier(boss).Starts == 0 && host.adrenalineRooms.Count == 2
                && host.adrenalineRooms[bossKey].Multiplier == 1f,
                "remote-only room factor is initialized from active prefab without original Start");
            host.ReceiveAttempt(Attempt(ordinary, 40, 1), firstPeer);
            host.ReceiveAttempt(Attempt(boss, 1, 2), secondPeer);
            Check(Near(host.adrenalineRooms[ordinaryKey].Multiplier, 1.5f)
                && Near(host.adrenalineRooms[bossKey].Multiplier, 1.01f), "ordinary cap and remote boss gain use their own prefabs");
            host.ReceiveAttempt(Attempt(boss, 40, 2), secondPeer);
            Check(Near(host.adrenalineRooms[bossKey].Multiplier, 1.3f), "boss cap remains 1.3 per room");
            GameObject slowSource = new GameObject("OtherSlowSource");
            BraveTime.SetTimeScaleMultiplier(0.5f, slowSource);
            host.TickNetworkAdrenaline(0.35f);
            AdrenalineSnapshot bothRooms = AdrenalineWire.ReadSnapshot(host.packets[host.packets.Count - 1]);
            Check(bothRooms.RoomCount == 2 && Near(bothRooms.Multiplier, 1.95f)
                && Near(BraveTime.TimeScale, 0.975f), "unclamped product preserves other slow source before final engine clamp");
            Check(BraveTime.Sources.Count == 2 && Near(BraveTime.Sources[slowSource], 0.5f),
                "only one dedicated adrenaline source is registered");
            BraveTime.ChallengeMode = false;
            BraveTime.SetTimeScaleMultiplier(1f, slowSource);
            Check(Near(BraveTime.TimeScale, 1f), "non-challenge final engine cap remains one");
            BraveTime.ChallengeMode = true;
            BraveTime.SetTimeScaleMultiplier(0.5f, slowSource);

            DodgeRollGameSpeedChallengeModifier oldModifier = Modifier(ordinary);
            oldModifier.OnDestroy();
            ordinary.LocalActive = false;
            host.TickNetworkAdrenaline(0f);
            Check(host.adrenalineRooms.Count == 2 && Near(host.adrenalineRooms[ordinaryKey].Multiplier, 1.5f),
                "personal synchronous destroy does not reset still-active shared room factor");
            int beforeUnsubscribedRoll = host.packets.Count;
            local.TryRoll();
            Check(host.packets.Count == beforeUnsubscribedRoll, "personal exit unsubscribes before next event");
            ordinary.LocalActive = true;
            oldModifier.Start();
            local.IsStationary = false;
            local.TryRoll();
            Check(host.localAdrenalineAttempts[ordinaryKey].Sequence == 1
                && host.adrenalineRooms[ordinaryKey].RemoteAttempts[host.peers[firstPeer].originBinding] == 40,
                "local rejoin continues room factor without recounting remote attempts");
            PeerHandle replacementPeer = new PeerHandle { id = 103 };
            host.peers[replacementPeer] = new Peer { assignedSlot = 1 };
            host.ReceiveAttempt(Attempt(ordinary, 1, 1), replacementPeer);
            Check(host.adrenalineRooms[ordinaryKey].RemoteAttempts[host.peers[firstPeer].originBinding] == 40
                && host.adrenalineRooms[ordinaryKey].RemoteAttempts[host.peers[replacementPeer].originBinding] == 1,
                "new origin binding does not inherit old connection ordinal");
            oldModifier.OnDestroy();
            ordinary.Manager.ActiveChallenges.Clear();
            host.TickNetworkAdrenaline(0f);
            AdrenalineSnapshot remaining = AdrenalineWire.ReadSnapshot(host.packets[host.packets.Count - 1]);
            Check(remaining.RoomCount == 1 && Near(remaining.Multiplier, 1.3f), "core list removal ends only the owning room factor");
            Check(!BraveTime.Clears.Contains(oldModifier.gameObject) && BraveTime.Sources.ContainsKey(slowSource),
                "network destroy never clears original or unrelated source");
            host.challengeRoomGroups.Remove(ordinaryKey);
            ChallengeRoomGroup replacement = host.AddGroup(1, 1, 6, false, local);
            Modifier(replacement).SpeedGain = 4f;
            Modifier(replacement).SpeedMax = 1.8f;
            host.TickNetworkAdrenaline(0f);
            oldModifier.OnDestroy();
            Check(host.adrenalineRooms[ordinaryKey].Generation == 6,
                "late old destroy does not remove replacement at the same room key");
            host.remotePlayers[1].Room = replacement.Room;
            host.ReceiveAttempt(Attempt(replacement, 2, 1), firstPeer);
            Check(Near(host.adrenalineRooms[ordinaryKey].Multiplier, 1.08f), "configured prefab gain is not replaced with a hardcoded default");
            host.ReceiveAttempt(Attempt(replacement, 100, 1), firstPeer);
            Check(Near(host.adrenalineRooms[ordinaryKey].Multiplier, 1.8f), "configured prefab cap is preserved");
            Check(host.adrenalineRooms[ordinaryKey].RemoteAttempts[host.peers[firstPeer].originBinding] == 100,
                "room generation replacement resets only its own connection watermark");
            host.challengeRoomGroups.Clear();
            host.TickNetworkAdrenaline(0f);
            byte[] endedPacket = host.packets[host.packets.Count - 1];
            AdrenalineSnapshot ended = AdrenalineWire.ReadSnapshot(endedPacket);
            Check(ended.RoomCount == 0 && ended.Multiplier == 1f
                && !BraveTime.Sources.ContainsKey(host.adrenalineMirrorSource)
                && BraveTime.Sources.ContainsKey(slowSource), "all rooms ending clears only dedicated mirror");

            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin { sessionStarted = true,
                IsClient = true, mySlot = 1, manualPeer = new PeerHandle { id = 200 } };
            Instance = client;
            PlayerController clientOwner = new PlayerController();
            ChallengeRoomGroup clientGroup = client.AddGroup(1, 1, 6, false, clientOwner);
            clientOwner.TryRoll();
            AdrenalineAttempt emitted = AdrenalineWire.ReadAttempt(client.packets[0]);
            Check(emitted.RoomKey == ordinaryKey && emitted.Generation == 6 && emitted.Sequence == 1
                && AdrenalineWire.Valid(client.packets[0], ProtocolRevision), "client event emits room generation and cumulative ordinal");
            Check(client.adrenalineRooms.Count == 0 && client.adrenalineMirrorSource == null
                && Modifier(clientGroup).OriginalRollCalls == 0, "client roll does not adjudicate or write any multiplier");
            client.TickNetworkAdrenaline(0.35f);
            Check(client.packets.Count == 2 && AdrenalineWire.ReadAttempt(client.packets[1]).Sequence == 1,
                "periodic client retry reuses cumulative attempt rather than counting again");
            clientGroup.LocalActive = false;
            client.TickNetworkAdrenaline(0.35f);
            Check(client.packets.Count == 2, "inactive owner group does not resend attempts");
            client.ReceiveSnapshot(AdrenalineWire.BuildSnapshot(ProtocolRevision, bothRooms));
            Check(Near(BraveTime.Sources[client.adrenalineMirrorSource], 1.95f)
                && Near(BraveTime.TimeScale, 0.975f), "client mirrors full host product even outside its own challenge");
            client.ReceiveSnapshot(endedPacket);
            Check(!BraveTime.Sources.ContainsKey(client.adrenalineMirrorSource), "authoritative zero-room snapshot clears client mirror");
            client.ReceiveSnapshot(AdrenalineWire.BuildSnapshot(ProtocolRevision, bothRooms));
            Check(!BraveTime.Sources.ContainsKey(client.adrenalineMirrorSource), "late old snapshot cannot restore ended multiplier");
            client.ClearNetworkAdrenaline();
            Check(client.adrenalineMirrorSource == null && client.localAdrenalineAttempts.Count == 0
                && client.adrenalineReceivedSequence == 0 && BraveTime.Sources.ContainsKey(slowSource),
                "session clear resets counters and source without touching other factors");
            Instance = host;
            host.ClearNetworkAdrenaline();
            Check(host.adrenalineRooms.Count == 0 && host.adrenalineSnapshotSequence == 0,
                "host session clear removes all room bookkeeping");

            EtgMultiplayerPlugin reconnectHost = new EtgMultiplayerPlugin { sessionStarted = true };
            Instance = reconnectHost;
            ChallengeRoomGroup hostRoom = reconnectHost.AddGroup(4, 4, 12, false);
            int reconnectKey = NetworkRoomKey(hostRoom.Room.area.basePosition);
            PeerHandle reconnectHandle = new PeerHandle { id = 701 };
            Peer reconnectPeer = new Peer { assignedSlot = 1, originBinding = 81 };
            reconnectHost.peers[reconnectHandle] = reconnectPeer;
            reconnectHost.remotePlayers[1] = new Peer { assignedSlot = 1, Room = hostRoom.Room };
            EtgMultiplayerPlugin reconnectClient = new EtgMultiplayerPlugin {
                sessionStarted = true, IsClient = true, mySlot = 1, manualPeer = new PeerHandle { id = 702 } };
            Instance = reconnectClient;
            PlayerController reconnectOwner = new PlayerController();
            reconnectClient.AddGroup(4, 4, 12, false, reconnectOwner);
            reconnectOwner.TryRoll();
            reconnectOwner.TryRoll();
            reconnectOwner.TryRoll();
            reconnectHost.ReceiveAttempt(reconnectClient.packets[reconnectClient.packets.Count - 1], reconnectHandle);
            Check(Near(reconnectHost.adrenalineRooms[reconnectKey].Multiplier, 1.075f), "three owner attempts precede reconnection");
            reconnectHost.ReleasePeerOrigin(reconnectPeer);
            Check(reconnectHost.adrenalineRooms[reconnectKey].RemoteAttempts.Count == 0
                && Near(reconnectHost.adrenalineRooms[reconnectKey].Multiplier, 1.075f),
                "actual origin release drops the old ordinal but preserves shared room gain");
            reconnectPeer.originBinding = 82;
            reconnectClient.RotateLocalIncarnation("host-binding");
            Check(reconnectClient.localAdrenalineAttempts.Count == 0, "actual accepted-binding boundary restarts owner ordinals");
            reconnectOwner.TryRoll();
            byte[] firstReconnected = reconnectClient.packets[reconnectClient.packets.Count - 1];
            Check(AdrenalineWire.ReadAttempt(firstReconnected).Sequence == 1, "first roll in renewed binding is not a replay of old attempts");
            reconnectHost.ReceiveAttempt(firstReconnected, reconnectHandle);
            Check(Near(reconnectHost.adrenalineRooms[reconnectKey].Multiplier, 1.1f),
                "same transport handle with a renewed origin counts exactly one new attempt");
            reconnectHost.ReleasePeerOrigin(reconnectPeer);
            reconnectPeer.originBinding = 83;
            reconnectHost.peers.Remove(reconnectHandle);
            reconnectHandle = new PeerHandle { id = 703 };
            reconnectHost.peers[reconnectHandle] = reconnectPeer;
            reconnectClient.RotateLocalIncarnation("host-binding");
            reconnectOwner.TryRoll();
            reconnectHost.ReceiveAttempt(reconnectClient.packets[reconnectClient.packets.Count - 1], reconnectHandle);
            Check(Near(reconnectHost.adrenalineRooms[reconnectKey].Multiplier, 1.125f),
                "changed transport handle cannot recount attempts from the previous binding");
            reconnectHost.ClearNetworkAdrenaline();
            reconnectClient.ClearNetworkAdrenaline();

            AdrenalineWireChecks();
            Console.WriteLine("ADRENALINE_OFFLINE checks=" + checks + " failures=" + failures
                + " nativeUnityExecution=false realTransportExecution=false");
            return failures == 0 ? 0 : 1;
        }

        private static void AdrenalineWireChecks()
        {
            byte[] attempt = AdrenalineWire.BuildAttempt(ProtocolRevision, 1,
                new AdrenalineAttempt { RoomKey = 0, Generation = 1, Sequence = 3 });
            byte[] snapshot = AdrenalineWire.BuildSnapshot(ProtocolRevision,
                new AdrenalineSnapshot { Sequence = 7, RoomCount = 2, Multiplier = 1.95f });
            Check(attempt[4] == 0xED && attempt[7] == ProtocolRevision
                && AdrenalineWire.Valid(attempt, ProtocolRevision)
                && AdrenalineWire.ReadAttempt(attempt).RoomKey == 0,
                "zero base-position room key is a valid real room identity");
            Check(AdrenalineWire.Valid(snapshot, ProtocolRevision)
                && Near(AdrenalineWire.ReadSnapshot(snapshot).Multiplier, 1.95f),
                "wire preserves an aggregate above the final clock cap");
            foreach (byte[] packet in new[] { attempt, snapshot })
            {
                Check(!AdrenalineWire.Valid(null, ProtocolRevision), "null packet rejected at boundary");
                Check(!AdrenalineWire.Valid(new byte[19], ProtocolRevision)
                    && !AdrenalineWire.Valid(new byte[21], ProtocolRevision), "wrong packet lengths rejected");
                foreach (int offset in new[] { 0, 4, 7 })
                {
                    byte[] invalid = (byte[])packet.Clone();
                    invalid[offset] ^= 1;
                    Check(!AdrenalineWire.Valid(invalid, ProtocolRevision), "wrong header at " + offset);
                }
                byte[] invalidKind = (byte[])packet.Clone();
                invalidKind[6] = 2;
                Check(!AdrenalineWire.Valid(invalidKind, ProtocolRevision), "unknown direction kind rejected");
            }
            byte[] hostAttempt = (byte[])attempt.Clone();
            hostAttempt[5] = 0;
            Check(!AdrenalineWire.Valid(hostAttempt, ProtocolRevision), "uplink cannot impersonate host direction");
            byte[] clientSnapshot = (byte[])snapshot.Clone();
            clientSnapshot[5] = 1;
            Check(!AdrenalineWire.Valid(clientSnapshot, ProtocolRevision), "downlink belongs to host only");
            byte[] noSnapshotSequence = (byte[])snapshot.Clone();
            Array.Clear(noSnapshotSequence, 8, 4);
            Check(!AdrenalineWire.Valid(noSnapshotSequence, ProtocolRevision), "snapshot needs an ordered sequence");
            byte[] negativeRoomCount = (byte[])snapshot.Clone();
            Array.Copy(BitConverter.GetBytes(-1), 0, negativeRoomCount, 12, 4);
            Check(!AdrenalineWire.Valid(negativeRoomCount, ProtocolRevision), "external room count cannot be negative");
            byte[] zeroGeneration = (byte[])attempt.Clone();
            Array.Clear(zeroGeneration, 12, 4);
            Check(!AdrenalineWire.Valid(zeroGeneration, ProtocolRevision), "attempt needs active generation");
            byte[] zeroAttempts = (byte[])attempt.Clone();
            Array.Clear(zeroAttempts, 16, 4);
            Check(!AdrenalineWire.Valid(zeroAttempts, ProtocolRevision), "attempt needs nonzero cumulative ordinal");
            foreach (float invalid in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, 0.5f })
            {
                byte[] invalidMultiplier = (byte[])snapshot.Clone();
                Array.Copy(BitConverter.GetBytes(invalid), 0, invalidMultiplier, 16, 4);
                Check(!AdrenalineWire.Valid(invalidMultiplier, ProtocolRevision), "invalid external multiplier rejected");
            }
            byte[] zeroRooms = AdrenalineWire.BuildSnapshot(ProtocolRevision,
                new AdrenalineSnapshot { Sequence = 8, RoomCount = 0, Multiplier = 1f });
            Check(AdrenalineWire.Valid(zeroRooms, ProtocolRevision), "zero-room termination roundtrips");
            byte[] invalidZeroRooms = AdrenalineWire.BuildSnapshot(ProtocolRevision,
                new AdrenalineSnapshot { Sequence = 8, RoomCount = 0, Multiplier = 1.5f });
            Check(!AdrenalineWire.Valid(invalidZeroRooms, ProtocolRevision), "zero-room termination cannot carry a residual factor");
        }
    }

    internal static class AdrenalineOfflineEntry
    {
        public static int Main(string[] arguments)
        {
            string core = arguments[0];
            AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs request) {
                string dependency = Path.Combine(core, new AssemblyName(request.Name).Name + ".dll");
                return File.Exists(dependency) ? Assembly.LoadFrom(dependency) : null;
            };
            return EtgMultiplayerPlugin.RunAdrenalineOfflineTests();
        }
    }
}
