using System;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using UnityEngine;

namespace UnityEngine
{
    public class GameObject { public ChallengeManager Owner; }
    public static class Object
    {
        public static void Destroy(GameObject instance)
        {
            if (instance.Owner != null) ChallengeManager.Instance = null;
        }
    }
    public static class Time { public static float realtimeSinceStartup; }
    public static class Random { public static int Range(int minimum, int maximum) { return minimum; } }
}
namespace UnityEngine.SceneManagement
{
    public struct Scene { }
    public enum LoadSceneMode { Single, Additive }
}
public static class BraveTime { public static float DeltaTime = 0.02f; }
public struct IntVector2 { public int x, y; public IntVector2(int horizontal, int vertical) { x = horizontal; y = vertical; } }
public class SpeculativeRigidbody { }
public class Inventory { public readonly List<int> AllGuns = new List<int> { 1, 2 }; }
public class PlayerController
{
    public RoomHandler CurrentRoom;
    public bool Living = true;
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public Inventory inventory = new Inventory();
    public float RealtimeEnteredCurrentRoom;
}
public enum ChallengeModeType { None, ChallengeMode, ChallengeMegaMode, GunslingKingTemporary }
public static class GlobalDungeonData
{
    public enum ValidTilesets { CASTLEGEON, GUNGEON, MINEGEON, CATACOMBGEON, FORGEGEON }
}
public class ChallengeFloorData
{
    public GlobalDungeonData.ValidTilesets floorID;
    public int minChallenges, maxChallenges;
}
public class ChallengeModifier { public bool enabled; }
public class BooRoomChallengeModifier : ChallengeModifier { }
public class ChallengeManager
{
    private static ChallengeManager instance;
    public static int SceneSearches;
    public static void SeedSceneRoot(ChallengeManager value) { instance = value; }
    public static ChallengeManager Instance
    {
        get { if (instance == null) SceneSearches++; return instance; }
        set { instance = value; EtgMultiplayer.EtgMultiplayerPlugin.NativeChallengeBoundary(); }
    }
    public static ChallengeModeType ChallengeModeType
    {
        get { ChallengeManager current = Instance; return current == null ? ChallengeModeType.None : current.ChallengeMode; }
        set
        {
            EtgMultiplayer.EtgMultiplayerPlugin.NativeChallengeChangeBegin();
            Instance = value == ChallengeModeType.None ? null : new ChallengeManager { ChallengeMode = value };
            EtgMultiplayer.EtgMultiplayerPlugin.NativeChallengeChangeFinished();
        }
    }
    public readonly GameObject gameObject;
    public ChallengeModeType ChallengeMode = ChallengeModeType.ChallengeMode;
    public RoomHandler GunslingTargetRoom;
    public bool SuppressChallengeStart;
    public List<ChallengeFloorData> FloorData = new List<ChallengeFloorData>();
    public int Draws, LastCount;
    public ChallengeManager() { gameObject = new GameObject { Owner = this }; }
    private void TriggerNewChallenges(int count) { Draws++; LastCount = count; }
}
public class GameManager
{
    public enum LevelOverrideState { NORMAL, CHARACTER_PAST }
    public static GameManager Instance;
    public PlayerController PrimaryPlayer;
    private PlayerController[] allPlayers;
    public static int AllPlayersReads;
    public PlayerController[] AllPlayers
    {
        get { AllPlayersReads++; return allPlayers; }
        set { allPlayers = value; }
    }
    public Dungeon Dungeon = new Dungeon();
    public LevelOverrideState CurrentLevelOverrideState;
    public bool InTutorial;
}
namespace Dungeonator
{
    public class RoomArea { public IntVector2 basePosition; }
    public class RoomHandler
    {
        public enum ActiveEnemyType { RoomClear }
        public RoomArea area = new RoomArea();
        public bool Enemies = true, AssemblyHolding;
        public bool HasActiveEnemies(ActiveEnemyType type) { return Enemies; }
    }
    public class Dungeon { public TileIndices tileIndices = new TileIndices(); }
    public class TileIndices { public GlobalDungeonData.ValidTilesets tilesetId; }
}
namespace HarmonyLib
{
    public static class AccessTools
    {
        public static MethodInfo Method(Type type, string name)
        { return type.GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance); }
    }
}
namespace EtgMultiplayer
{
    internal static class WireProtocol
    {
        internal const uint Magic = 0x4D475445;
        internal const int MaxInnerPayload = 1164;
    }
    public partial class EtgMultiplayerPlugin
    {
        private sealed class Peer { public RoomHandler Room; }
        private sealed class ChallengeParticipant
        {
            public static int Created;
            public ChallengeParticipant() { Created++; }
            public int Slot, ReportedGunCount;
            public PlayerController Player;
            public Peer Peer;
            public SpeculativeRigidbody Body;
            public float ReportedEntryAge, ReportedAt;
        }
        private sealed class ChallengeBinding
        {
            public ChallengeModifier Modifier;
            public float BlobCooldown;
        }
        private sealed class ChallengeRoomGroup
        {
            public RoomHandler Room;
            public ChallengeManager Manager;
            public uint Generation;
            public bool LocalActive, ForceStopped;
            public readonly List<ChallengeParticipant> Participants = new List<ChallengeParticipant>();
            public readonly List<ChallengeBinding> Bindings = new List<ChallengeBinding>();
            public readonly Dictionary<int, uint> OwnerEvents = new Dictionary<int, uint>();
        }
        private readonly Dictionary<int, ChallengeRoomGroup> challengeRoomGroups = new Dictionary<int, ChallengeRoomGroup>();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, uint> playerItemPoofSeen = new Dictionary<int, uint>();
        private readonly Dictionary<int, uint> kickableKickAudioSeen = new Dictionary<int, uint>();
        private readonly Dictionary<int, SpeculativeRigidbody> remoteTargetBodies = new Dictionary<int, SpeculativeRigidbody>();
        private readonly Dictionary<int, ChallengeParticipant> challengeOwnerProfiles = new Dictionary<int, ChallengeParticipant>();
        private readonly Dictionary<int, GameObject> ghosts = new Dictionary<int, GameObject>();
        private readonly Dictionary<int, int> ghostIdentity = new Dictionary<int, int>();
        private bool sessionStarted = true, IsClient;
        private byte mySlot;
        private object manualPeer;
        private float challengeSnapshotTimer, challengeProfileTimer;
        private RoomHandler localNpcGunslingTarget;
        private int snapshotCalls, profileCalls;
        private byte[] lastProfile;
        private uint challengeGeneration, challengeOwnerSequence;
        private readonly List<string> transitions = new List<string>();
        private bool CanCreateEnemyDummies() { return true; }
        private bool IsLivingLocalRoomOccupant(PlayerController player) { return player != null && player.Living; }
        private RoomHandler ResolveRemoteRoom(Peer peer) { return peer.Room; }
        private static int NetworkRoomKey(IntVector2 origin) { return origin.x; }
        private bool BossAssemblyHolding(RoomHandler room) { return room.AssemblyHolding; }
        private bool OwnerRoomChallenge(ChallengeModifier modifier) { return false; }
        private void StartBoundRoomChallenge(ChallengeBinding binding) { }
        private void BroadcastRoomChallengeSnapshot() { snapshotCalls++; }
        private void SendWorldPacket(byte[] packet, object source) { profileCalls++; lastProfile = packet; }
        public static void NativeChallengeBoundary() { InvalidateRecoveryChallengeMode(); }
        public static void NativeChallengeChangeBegin() { RecoveryChallengeChangeBegin(); }
        public static void NativeChallengeChangeFinished() { RecoveryChallengeChangeFinished(null); }
        private sealed class RescueChannel { public int target; }
        private const byte LifeReasonRescuerLost = 5;
        private readonly Dictionary<int, RescueChannel> rescueChannels = new Dictionary<int, RescueChannel>();
        private int localRescueTarget = -1;
        // Current shared removal dependencies are boundary stubs, not native side-effect checks.
        // Graphics, pet and inventory retirement are outside the room-driver assertions.
        private readonly HashSet<int> coopSignals = new HashSet<int>(); // No HUD signals in the challenge fixture.
        private void ClearPlayerCigaretteSlot(int slot) { }
        private void ClearPlayerDownwellAfterImageSlot(int slot) { }
        private void ClearPlayerBurnBurstSlot(int slot) { }
        private void ClearPlayerCosmicSlot(int slot) { }
        private void ClearPlayerBattleStandardSlot(int slot) { }
        private void ClearPlayerRageFaceSlot(int slot) { }
        private void ClearPlayerJetpackSlot(int slot) { }
        private void ClearGunLightSlot(int slot) { }
        private void ClearTalkingGunSlot(int slot) { }
        private void ClearBlackHolePresentationSlot(int slot) { }
        private void ClearInstantSingleVisualSlot(int slot) { }
        private void ClearCompanionPetSlot(int slot) { }
        private void ClearCompatPersistentVisualSlot(int slot) { }
        private void ClearCompatProjectileImpactVfxSlot(int slot) { }
        private readonly Dictionary<int, object> playerVitals = new Dictionary<int, object>();
        private readonly Dictionary<int, object> vitalsEquipment = new Dictionary<int, object>();
        private void RemoveBelloParticipant(int slot) { }
        private void RemoveDoctorParticipant(int slot) { }
        private void ClearGhostShots(int slot) { }
        private void ReleaseGhostCorpse(int slot) { }
        private void ReleaseMinimapMarker(int slot) { }
        private void ReleasePresentation(int slot) { }
        private void CancelRescueChannel(int slot, byte reason) { rescueChannels.Remove(slot); }
        private void RetireRemoteIdentity(int slot, Peer peer) { }
        private void InvalidatePingSlot(int slot) { }
        private void RemoveRemoteTarget(int slot) { remoteTargetBodies.Remove(slot); }
        private void RetirePlayerShotPeer(Peer peer) { }
        private ChallengeRoomGroup CreateRoomChallengeGroup(RoomHandler room, ChallengeManager template, uint generation)
        {
            ChallengeRoomGroup group = new ChallengeRoomGroup
            {
                Room = room, Manager = new ChallengeManager { ChallengeMode = template.ChallengeMode }, Generation = generation
            };
            challengeRoomGroups.Add(NetworkRoomKey(room.area.basePosition), group);
            transitions.Add("start:" + room.area.basePosition.x);
            return group;
        }
        private void StopRoomChallengeGroup(ChallengeRoomGroup group, bool keep)
        {
            challengeRoomGroups.Remove(NetworkRoomKey(group.Room.area.basePosition));
            transitions.Add("stop:" + group.Room.area.basePosition.x);
        }
        private void SetLocalRoomChallenge(ChallengeRoomGroup group, bool active)
        {
            if (active == group.LocalActive) return;
            transitions.Add((active ? "local-on:" : "local-off:") + group.Room.area.basePosition.x);
            group.LocalActive = active;
        }
        private static int checks;
        private static void Check(bool condition, string message)
        {
            checks++;
            if (!condition)
            {
                Console.Error.WriteLine("FAIL " + message);
                throw new Exception(message);
            }
        }
        private static RoomHandler Room(int key) { return new RoomHandler { area = new RoomArea { basePosition = new IntVector2(key, 0) } }; }
        private void PeerIn(int slot, RoomHandler room)
        {
            remotePlayers[slot] = new Peer { Room = room };
            remoteTargetBodies[slot] = new SpeculativeRigidbody();
            challengeOwnerProfiles[slot] = new ChallengeParticipant { ReportedGunCount = 2 };
        }
        private static void TestDriver()
        {
            RoomHandler first = Room(0), second = Room(20), safe = Room(40);
            safe.Enemies = false;
            PlayerController local = new PlayerController { CurrentRoom = first };
            GameManager.Instance = new GameManager { PrimaryPlayer = local, AllPlayers = new[] { local } };
            ChallengeManager.Instance = new ChallengeManager();
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            plugin.PeerIn(1, first);
            plugin.PeerIn(2, second);
            plugin.TickNetworkChallengeRooms(0.02f);
            Check(plugin.challengeRoomGroups.Count == 2, "one host-authored group per occupied combat room");
            uint firstGeneration = plugin.challengeRoomGroups[0].Generation;
            uint secondGeneration = plugin.challengeRoomGroups[20].Generation;
            Check(plugin.challengeRoomGroups[0].Manager.Draws == 1 && plugin.challengeRoomGroups[20].Manager.Draws == 1,
                "each room invokes native selection exactly once");
            local.CurrentRoom = safe;
            plugin.TickNetworkChallengeRooms(0.02f);
            Check(plugin.challengeRoomGroups[0].Generation == firstGeneration && plugin.challengeRoomGroups[20].Generation == secondGeneration,
                "primary departure preserves rooms with remaining participants");
            plugin.remotePlayers[1].Room = safe;
            plugin.TickNetworkChallengeRooms(0.02f);
            Check(!plugin.challengeRoomGroups.ContainsKey(0) && plugin.challengeRoomGroups[20].Generation == secondGeneration,
                "last member departure stops only its own group");
            Check(first.Enemies, "departure must not clear enemies");
            plugin.remotePlayers[1].Room = first;
            plugin.TickNetworkChallengeRooms(0.02f);
            Check(plugin.challengeRoomGroups[0].Generation != firstGeneration && plugin.challengeRoomGroups[0].Manager.Draws == 1,
                "later qualified entry draws a new room generation");
            second.Enemies = false;
            plugin.TickNetworkChallengeRooms(0.02f);
            Check(!plugin.challengeRoomGroups.ContainsKey(20), "native clear terminates the matching group");
            local.CurrentRoom = first;
            plugin.TickNetworkChallengeRooms(0.02f);
            local.Living = false;
            plugin.TickNetworkChallengeRooms(0.02f);
            Check(plugin.challengeRoomGroups.ContainsKey(0) && !plugin.challengeRoomGroups[0].LocalActive,
                "downed primary loses personal rules without ending remote combat");
            plugin.remotePlayers[1].Room = safe;
            plugin.TickNetworkChallengeRooms(0.02f);
            Check(plugin.challengeRoomGroups.Count == 0, "dead local is not a remaining participant");
            local.Living = true;
            ChallengeManager.Instance.SuppressChallengeStart = true;
            plugin.TickNetworkChallengeRooms(0.02f);
            Check(plugin.challengeRoomGroups.Count == 0, "native suppression prevents new selection");
            ChallengeManager.Instance.SuppressChallengeStart = false;
            GameManager.Instance.InTutorial = true;
            plugin.TickNetworkChallengeRooms(0.02f);
            Check(plugin.challengeRoomGroups.Count == 0, "tutorial qualification preserved");
            GameManager.Instance.InTutorial = false;
            GameManager.Instance.CurrentLevelOverrideState = GameManager.LevelOverrideState.CHARACTER_PAST;
            plugin.TickNetworkChallengeRooms(0.02f);
            Check(plugin.challengeRoomGroups.Count == 0, "past qualification preserved");
            GameManager.Instance.CurrentLevelOverrideState = GameManager.LevelOverrideState.NORMAL;
            ChallengeManager.Instance.ChallengeMode = ChallengeModeType.GunslingKingTemporary;
            ChallengeManager.Instance.GunslingTargetRoom = second;
            second.Enemies = true;
            plugin.PeerIn(2, second);
            plugin.TickNetworkChallengeRooms(0.02f);
            Check(plugin.challengeRoomGroups.Count == 1 && plugin.challengeRoomGroups.ContainsKey(20),
                "NPC temporary challenge belongs only to native target room");
            plugin = new EtgMultiplayerPlugin();
            ChallengeManager.Instance = new ChallengeManager { ChallengeMode = ChallengeModeType.ChallengeMegaMode };
            ChallengeManager.Instance.FloorData.Add(new ChallengeFloorData { floorID = GlobalDungeonData.ValidTilesets.CASTLEGEON,
                minChallenges = 7, maxChallenges = 9 });
            first.AssemblyHolding = true;
            plugin.TickNetworkChallengeRooms(0.02f);
            Check(plugin.challengeRoomGroups.Count == 0, "boss assembly is not a qualified entry");
            first.AssemblyHolding = false;
            plugin.TickNetworkChallengeRooms(0.02f);
            Check(plugin.challengeRoomGroups[0].Manager.LastCount == 7, "native floor data controls count, not fixed wiki numbers");
            uint before = plugin.challengeRoomGroups[0].Generation;
            plugin.TickNetworkChallengeRooms(0.02f);
            Check(plugin.challengeRoomGroups[0].Generation == before && plugin.challengeRoomGroups[0].Manager.Draws == 1,
                "continued combat never rerolls");
        }
        private static void TestRoomSuppressionAndPeerReuse()
        {
            RoomHandler first = Room(0), second = Room(20);
            PlayerController local = new PlayerController { CurrentRoom = first };
            GameManager.Instance = new GameManager { PrimaryPlayer = local, AllPlayers = new[] { local } };
            ChallengeManager.Instance = new ChallengeManager();
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            plugin.PeerIn(1, first);
            plugin.TickNetworkChallengeRooms(0.02f);
            ChallengeRoomGroup active = plugin.challengeRoomGroups[0];
            uint generation = active.Generation;
            active.Manager.SuppressChallengeStart = true;
            active.ForceStopped = true;
            plugin.PeerIn(2, second);
            plugin.TickNetworkChallengeRooms(0.02f);
            Check(plugin.challengeRoomGroups.ContainsKey(20), "one boss phase cannot suppress another room's first challenge");
            Check(plugin.challengeRoomGroups[0] == active, "boss phase retains its own manager for native continuation");
            active.Manager.SuppressChallengeStart = false;
            active.ForceStopped = false;
            active.OwnerEvents[1] = 27;
            plugin.RemoveRemotePlayer(1);
            Check(!active.OwnerEvents.ContainsKey(1), "actual disconnect boundary releases the old owner event sequence");
            Check(!plugin.challengeOwnerProfiles.ContainsKey(1), "actual disconnect boundary releases old gun and entry facts");
            plugin.PeerIn(1, first);
            plugin.TickNetworkChallengeRooms(0.02f);
            Check(plugin.challengeRoomGroups[0].Generation == generation, "slot reuse does not restart other members' room group");
            Check(!active.OwnerEvents.ContainsKey(1), "replacement owner starts without the old sequence watermark");
        }

        private static void TestWire()
        {
            ChallengeRoomWire.GroupRecord first = new ChallengeRoomWire.GroupRecord
            {
                Room = 0, Generation = 1, Mode = 2, Modifiers = new ushort[] { 1, 4, 9 }, ZoneProgress = 4.5f,
                ZonePositions = new[] { new ChallengeRoomWire.Vector2Record(2.5f, 9f), new ChallengeRoomWire.Vector2Record(6f, 8f) },
                ZoneOccupied = new[] { true, false }
            };
            ChallengeRoomWire.GroupRecord second = new ChallengeRoomWire.GroupRecord
            {
                Room = 22, Generation = 6, Mode = 2, Modifiers = new ushort[] { 3 }, ZoneProgress = 0f,
                ZonePositions = new ChallengeRoomWire.Vector2Record[0], ZoneOccupied = new bool[0]
            };
            byte[] packet = ChallengeRoomWire.WriteSnapshot(7, 2, new[] { first, second });
            Check(packet[4] == 0xEC && ChallengeRoomWire.IsValid(packet), "actual snapshot writer and boundary agree");
            List<ChallengeRoomWire.GroupRecord> groups = ChallengeRoomWire.ReadSnapshot(packet);
            Check(groups.Count == 2 && groups[0].Room == 0 && groups[1].Generation == 6
                && groups[0].Modifiers[2] == 9, "distinct room identities and prefab selections roundtrip");
            Check(groups[0].ZoneProgress == 4.5f && groups[0].ZonePositions[1].X == 6f
                && groups[0].ZoneOccupied[0] && !groups[0].ZoneOccupied[1], "host box geometry occupancy progress roundtrip");
            byte[] malformed = (byte[])packet.Clone();
            malformed[7] = 1;
            Check(!ChallengeRoomWire.IsValid(malformed), "group mode cannot disagree with root mode");
            for (int length = 0; length < packet.Length; length++)
            {
                byte[] shortPacket = new byte[length];
                Array.Copy(packet, shortPacket, length);
                Check(!ChallengeRoomWire.IsValid(shortPacket), "truncated snapshot rejected");
            }
            malformed = (byte[])packet.Clone();
            Array.Copy(BitConverter.GetBytes(float.NaN), 0, malformed, 24, 4);
            Check(!ChallengeRoomWire.IsValid(malformed), "nonfinite external box progress rejected");
            Check(ChallengeRoomWire.IsValid(ChallengeRoomWire.WriteSnapshot(8, 0,
                new ChallengeRoomWire.GroupRecord[0])), "empty mode and group termination are representable");
            foreach (byte kind in new[] { ChallengeRoomWire.OwnerProfile, ChallengeRoomWire.Overheat,
                ChallengeRoomWire.BlobImpact, ChallengeRoomWire.StoneWave })
            {
                byte[] eventPacket = ChallengeRoomWire.WriteEvent(kind, 22, 6, 8, 3, 4.5f, -2f);
                Check(ChallengeRoomWire.IsValid(eventPacket) && BitConverter.ToUInt32(eventPacket, 12) == 6
                    && BitConverter.ToSingle(eventPacket, 20) == 4.5f, "typed event roundtrip " + kind);
            }
        }
        private static int idleFailures;
        private static void IdleCheck(bool condition, string name)
        {
            checks++;
            if (!condition) { idleFailures++; Console.WriteLine("FAIL idle " + name); }
        }

        private static void TestIdleAndTransitions(bool periodicIdle)
        {
            RoomHandler room = Room(90), target = Room(100);
            PlayerController player = new PlayerController { CurrentRoom = room, RealtimeEnteredCurrentRoom = 2f };
            GameManager.Instance = new GameManager { PrimaryPlayer = player, AllPlayers = new[] { player } };
            ChallengeManager.ChallengeModeType = ChallengeModeType.None;
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
            host.PeerIn(1, room);
            CaptureRecoveryChallengeMode();
            host.challengeSnapshotTimer = 1f;
            for (int warmup = 0; warmup < 100; warmup++) host.TickNetworkChallengeRooms(0f);
            int scans = ChallengeManager.SceneSearches;
            int players = GameManager.AllPlayersReads;
            int participants = ChallengeParticipant.Created;
            Func<long> allocated = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>),
                typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes));
            long before = allocated();
            for (int iteration = 0; iteration < 10000; iteration++) host.TickNetworkChallengeRooms(0f);
            long allocation = allocated() - before;
            scans = ChallengeManager.SceneSearches - scans;
            players = GameManager.AllPlayersReads - players;
            participants = ChallengeParticipant.Created - participants;
            IdleCheck(scans == 0, "host-scene-searches");
            IdleCheck(players == 0 && participants == 0, "host-occupancy-builds");
            Console.WriteLine("CHALLENGE_IDLE ticks=10000 scans={0} playerReads={1} participants={2} allocated={3}",
                scans, players, participants, allocation);
            host.challengeSnapshotTimer = 0f;
            for (int tick = 0; tick < 100; tick++) host.TickNetworkChallengeRooms(0.01f);
            Check(host.snapshotCalls == (periodicIdle ? 4 : 0), periodicIdle
                ? "historical None host retained four snapshot sends in one second" : "never-active None host sends no idle snapshot");
            ChallengeManager.ChallengeModeType = ChallengeModeType.ChallengeMode;
            host.TickNetworkChallengeRooms(0.01f);
            Check(host.challengeRoomGroups.Count == 1, "setter invalidation starts challenge after idle");
            if (!periodicIdle) Check(host.snapshotCalls == 1, "active host sends first snapshot after idle");
            ChallengeManager.ChallengeModeType = ChallengeModeType.None;
            host.TickNetworkChallengeRooms(0.01f);
            Check(host.challengeRoomGroups.Count == 0, "None mode ends existing groups");
            CaptureRecoveryChallengeMode();
            ChallengeManager.SeedSceneRoot(new ChallengeManager { ChallengeMode = ChallengeModeType.ChallengeMegaMode });
            RecoveryChallengeSceneLoaded(new UnityEngine.SceneManagement.Scene(), UnityEngine.SceneManagement.LoadSceneMode.Additive);
            host.TickNetworkChallengeRooms(0.01f);
            Check(host.challengeRoomGroups.Count == 1 && host.challengeRoomGroups[90].Manager.ChallengeMode == ChallengeModeType.ChallengeMegaMode,
                "same-floor scene invalidation discovers replacement manager");
            ChallengeManager.ChallengeModeType = ChallengeModeType.GunslingKingTemporary;
            ChallengeManager.Instance.GunslingTargetRoom = target;
            host.PeerIn(1, target);
            host.TickNetworkChallengeRooms(0.01f);
            Check(host.challengeRoomGroups.Count == 1 && host.challengeRoomGroups.ContainsKey(100), "temporary challenge selects target");
            target.Enemies = false;
            host.TickNetworkChallengeRooms(0.01f);
            Check(host.challengeRoomGroups.Count == 0 && CaptureRecoveryChallengeMode() == 0, "temporary challenge clear removes root and groups");

            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin { IsClient = true, localNpcGunslingTarget = target };
            target.Enemies = true;
            Time.realtimeSinceStartup = 5f;
            CaptureRecoveryChallengeMode();
            scans = ChallengeManager.SceneSearches;
            for (int tick = 0; tick < 100; tick++) client.TickNetworkChallengeRooms(0.01f);
            IdleCheck(ChallengeManager.SceneSearches == scans, "client-scene-searches");
            Check(client.profileCalls == 10 && client.lastProfile[5] == ChallengeRoomWire.OwnerProfile,
                "None client retains ten owner profiles in one second");
            Check(BitConverter.ToUInt16(client.lastProfile, 6) == 2 && BitConverter.ToSingle(client.lastProfile, 20) == 3f
                && BitConverter.ToInt32(client.lastProfile, 28) == 100, "idle owner profile keeps gun age and temporary target");
            target.Enemies = false;
            client.TickNetworkChallengeRooms(0.1f);
            Check(client.localNpcGunslingTarget == null && BitConverter.ToInt32(client.lastProfile, 28) == 0,
                "cleared temporary target retires from owner profile");
            if (!periodicIdle)
            {
                for (int tick = 0; tick < 10; tick++) client.TickNetworkChallengeRooms(0.1f);
                Check(client.profileCalls == 11, "client with no pending target or active group stops owner sends");
            }
        }

        private static void TestActiveAllocation()
        {
            RoomHandler first = Room(201), second = Room(202);
            PlayerController local = new PlayerController { CurrentRoom = first };
            GameManager.Instance = new GameManager { PrimaryPlayer = local, AllPlayers = new[] { local } };
            ChallengeManager.ChallengeModeType = ChallengeModeType.ChallengeMode;
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
            host.PeerIn(1, second);
            for (int tick = 0; tick < 200; tick++) host.TickNetworkChallengeRooms(0f);
            Func<long> allocated = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>),
                typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes));
            var sample = new ChallengeParticipant[20000];
            long before = allocated();
            for (int index = 0; index < sample.Length; index++) sample[index] = new ChallengeParticipant();
            long participantsOnly = allocated() - before;
            int participants = ChallengeParticipant.Created;
            before = allocated();
            for (int tick = 0; tick < 10000; tick++) host.TickNetworkChallengeRooms(0f);
            long bytes = allocated() - before;
            Console.WriteLine("CHALLENGE_ACTIVE ticks=10000 bytes={0} participants_only={1}", bytes, participantsOnly);
            Check(bytes == participantsOnly && ChallengeParticipant.Created - participants == sample.Length,
                "active rooms allocate only their existing participant snapshots");
            Check(host.challengeRoomGroups[201].Participants[0].Player == local
                && host.challengeRoomGroups[202].Participants[0].Peer == host.remotePlayers[1],
                "scratch reuse preserves both live room participant snapshots");
            host.remotePlayers[1].Room = first;
            host.TickNetworkChallengeRooms(0f);
            Check(!host.challengeRoomGroups.ContainsKey(202) && host.challengeRoomGroups[201].Participants.Count == 2,
                "moving the remote player retires the old group and joins the new group");
            GC.KeepAlive(sample);
        }

        public static int Main(string[] args)
        {
            TestDriver();
            TestRoomSuppressionAndPeerReuse();
            TestWire();
            TestIdleAndTransitions(Array.IndexOf(args, "--periodic-idle") >= 0);
            if (Array.IndexOf(args, "--allocation") >= 0) TestActiveAllocation();
            Console.WriteLine("CHALLENGE_ROOM_DRIVER_WIRE checks=" + checks + " failures=" + idleFailures + " native=false");
            return idleFailures == 0 ? 0 : 1;
        }
    }
}
