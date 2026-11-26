using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace UnityEngine
{
    public class FakeComponent
    {
        public GameObject gameObject;
    }

    public class GameObject
    {
        private readonly Dictionary<Type, object> components = new Dictionary<Type, object>();
        public string name;

        public GameObject()
        {
            name = "object";
        }

        public GameObject(string objectName)
        {
            name = objectName;
        }

        public T AddComponent<T>() where T : class, new()
        {
            T value = new T();
            AddComponent(value);
            return value;
        }

        public T AddComponent<T>(T value) where T : class
        {
            components[typeof(T)] = value;
            FakeComponent component = value as FakeComponent;
            if (component != null) component.gameObject = this;
            return value;
        }

        public T GetComponent<T>() where T : class
        {
            foreach (object value in components.Values)
            {
                T found = value as T;
                if (found != null) return found;
            }
            return null;
        }
    }

    public static class Object
    {
        public static int DestroyCalls;

        public static GameObject Instantiate(GameObject prefab)
        {
            GameObject copy = new GameObject(prefab.name);
            ChallengeModifier source = prefab.GetComponent<ChallengeModifier>();
            if (source != null)
            {
                ChallengeModifier clone = (ChallengeModifier)Activator.CreateInstance(source.GetType());
                copy.AddComponent(clone);
            }
            return copy;
        }

        public static void Destroy(GameObject value)
        {
            DestroyCalls++;
        }
    }

    public static class Time
    {
        public static float realtimeSinceStartup;
    }

    public class Coroutine
    {
    }
}

namespace Dungeonator
{
    public class RoomArea
    {
        public IntVector2 basePosition;
    }

    public class RoomHandler
    {
        public RoomArea area = new RoomArea();
    }

    public class DungeonData
    {
        public readonly List<RoomHandler> rooms = new List<RoomHandler>();
    }

    public class Dungeon
    {
        public readonly DungeonData data = new DungeonData();

        public Coroutine StartCoroutine(IEnumerator routine)
        {
            return new Coroutine();
        }
    }
}

public struct IntVector2
{
    public int x, y;

    public IntVector2(int horizontal, int vertical)
    {
        x = horizontal;
        y = vertical;
    }

    public static IntVector2 operator -(IntVector2 left, IntVector2 right)
    {
        return new IntVector2(left.x - right.x, left.y - right.y);
    }
}

public struct Vector2
{
    public float x, y;

    public Vector2(float horizontal, float vertical)
    {
        x = horizontal;
        y = vertical;
    }

    public IntVector2 ToIntVector2(VectorConversions conversion)
    {
        return new IntVector2((int)Math.Floor(x), (int)Math.Floor(y));
    }
}

public enum VectorConversions { Floor }

public struct Vector3
{
    public float x, y, z;

    public Vector3(float horizontal, float vertical, float depth)
    {
        x = horizontal;
        y = vertical;
        z = depth;
    }
}

public static class Mathf
{
    public static float Lerp(float from, float to, float value)
    {
        return from + (to - from) * value;
    }
}

public class PlayerController
{
    public RoomHandler CurrentRoom;
    public bool Living = true;
}

public class GameManager
{
    public static GameManager Instance;
    public Dungeon Dungeon = new Dungeon();
    public PlayerController PrimaryPlayer;
    public PlayerController[] AllPlayers = new PlayerController[0];
}

public enum ChallengeModeType
{
    None,
    ChallengeMode,
    ChallengeMegaMode,
    GunslingKingTemporary
}

public class ChallengeFloorData
{
}

public class ChallengeDataEntry
{
    public ChallengeModifier challenge;
}

public class BossChallengeData
{
    public readonly List<ChallengeModifier> Modifiers = new List<ChallengeModifier>();
}

public class ChallengeModifier : UnityEngine.FakeComponent
{
    public bool enabled;
    public object IconLabel;
    public object IconSprite;
    public bool IconShattered;

    public void ShatterIcon(GameObject clip)
    {
    }
}

public class FriendlyFireChallengeModifier : ChallengeModifier
{
}

public class BooRoomChallengeModifier : ChallengeModifier
{
}

public class FloorShockwaveChallengeModifier : ChallengeModifier
{
}

public class GunQueueChallengeModifier : ChallengeModifier
{
}

public class HighStressChallengeModifier : ChallengeModifier
{
}

public class DodgeRollGameSpeedChallengeModifier : ChallengeModifier
{
}

public class DarknessChallengeModifier : ChallengeModifier
{
}

public class GunOverheatChallengeModifier : ChallengeModifier
{
}

public class BlobulinAmmoChallengeModifier : ChallengeModifier
{
}

public class ZoneControlChallengeModifier : ChallengeModifier
{
    public DungeonPlaceable BoxPlaceable;
    public float WinTimer = 1f;
    private float m_timeElapsed;
}

namespace UnityEngine.SceneManagement
{
    public struct Scene { }
    public enum LoadSceneMode { Single, Additive }
}

public class ChallengeManager : UnityEngine.FakeComponent
{
    private static ChallengeManager instance;
    private static ChallengeModeType mode;
    public static int SceneSearches;
    public static ChallengeManager Instance
    {
        get { if (instance == null) SceneSearches++; return instance; }
        set { instance = value; EtgMultiplayer.EtgMultiplayerPlugin.NativeChallengeBoundary(); }
    }
    public static ChallengeModeType ChallengeModeType
    {
        get { ChallengeManager current = Instance; return current == null ? ChallengeModeType.None : mode; }
        set
        {
            EtgMultiplayer.EtgMultiplayerPlugin.NativeChallengeChangeBegin();
            mode = value;
            if (value == ChallengeModeType.None) instance = null;
            EtgMultiplayer.EtgMultiplayerPlugin.NativeChallengeChangeFinished();
        }
    }
    public ChallengeModeType ChallengeMode;
    public RoomHandler GunslingTargetRoom;
    public object FloorData = new List<ChallengeFloorData>();
    public List<ChallengeDataEntry> PossibleChallenges = new List<ChallengeDataEntry>();
    public List<BossChallengeData> BossChallenges = new List<BossChallengeData>();
    public GameObject ChallengeBurstClip = new GameObject("burst");
    public object ChallengeInSFX;
    public readonly List<ChallengeModifier> ActiveChallenges = new List<ChallengeModifier>();

    public Coroutine StartCoroutine(IEnumerator routine)
    {
        return new Coroutine();
    }

    public void StopAllCoroutines()
    {
    }

    public void StopCoroutine(Coroutine routine)
    {
    }

    public IEnumerator HandleNewChallengeAnnouncements()
    {
        return new object[0].GetEnumerator();
    }
}

public class DungeonPlaceable : UnityEngine.FakeComponent
{
    public GameObject InstantiateObject(RoomHandler room, IntVector2 location, out int variant, int tier)
    {
        variant = 0;
        return new GameObject("placeable");
    }
}

public class FlippableCover : UnityEngine.FakeComponent
{
    public Transform transform = new Transform();
    public tk2dSpriteAnimator spriteAnimator = new tk2dSpriteAnimator();
    public tk2dSprite outlineEast = new tk2dSprite();
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();

    public T GetComponentInChildren<T>() where T : class
    {
        return null;
    }
}

public class Transform
{
    public Vector3 position;
}

public class tk2dSprite : UnityEngine.FakeComponent
{
    public Vector3 scale;

    public T GetComponent<T>() where T : class
    {
        return null;
    }
}

public class tk2dSpriteAnimator : UnityEngine.FakeComponent
{
    public void Play(string name)
    {
    }
}

public class SpeculativeRigidbody
{
    public Vector2 UnitCenter;

    public void Reinitialize()
    {
    }
}

public class PhysicsEngine
{
    public static PhysicsEngine Instance = new PhysicsEngine();

    public void RegisterOverlappingGhostCollisionExceptions(SpeculativeRigidbody body)
    {
    }
}

namespace HarmonyLib
{
    public static class AccessTools
    {
        private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        public static FieldInfo Field(Type type, string name)
        {
            return type.GetField(name, Flags);
        }

        public static MethodInfo Method(Type type, string name)
        {
            return type.GetMethod(name, Flags);
        }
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
        private sealed class ChallengeRoomGroup
        {
            public RoomHandler Room;
            public ChallengeManager Manager;
            public uint Generation;
            public PlayerController[] Subscribers = new PlayerController[0];
            public bool LocalActive;
            public float StartedAt;
            public readonly List<ChallengeParticipant> Participants = new List<ChallengeParticipant>();
            public readonly List<ChallengeBinding> Bindings = new List<ChallengeBinding>();
            public readonly Dictionary<int, uint> OwnerEvents = new Dictionary<int, uint>();
            public bool ForceStopped;
            public Coroutine Announcement;
            public ZoneControlChallengeModifier ZoneModifier;
            public FlippableCover[] ZoneBoxes = new FlippableCover[0];
            public PlayerController[] ZoneSubscribers = new PlayerController[0];
            public float ZoneProgress;
            public Vector2[] ZonePositions = new Vector2[0];
            public bool[] ZoneOccupied = new bool[0];
        }

        private sealed class ChallengeParticipant
        {
            public int Slot;
            public PlayerController Player;
        }

        private sealed class ChallengeBinding
        {
            public ChallengeRoomGroup Group;
            public ChallengeModifier Modifier;
            public ChallengeModifier Prefab;
            public ushort CatalogId;
            public bool Started;
            public bool InvokingLifecycle;
            public PlayerController[] Subscribers = new PlayerController[0];
            public float BlobCooldown;
            public int StartCalls;
            public int StopCalls;
        }

        private readonly Dictionary<int, ChallengeRoomGroup> challengeRoomGroups =
            new Dictionary<int, ChallengeRoomGroup>();
        private readonly Dictionary<ChallengeModifier, ChallengeBinding> challengeModifierBindings =
            new Dictionary<ChallengeModifier, ChallengeBinding>();
        private readonly Dictionary<ChallengeManager, ChallengeRoomGroup> challengeManagerBindings =
            new Dictionary<ChallengeManager, ChallengeRoomGroup>();
        private readonly List<byte[]> broadcasts = new List<byte[]>();
        private uint challengeSnapshotSequence;
        private uint receivedChallengeSnapshot;
        private bool IsClient;
        private bool sessionStarted = true;
        private int startBoundCalls;
        private int stopBoundCalls;
        private int placeableStopCalls;
        private int circleClearCalls;

        private static readonly FieldInfo RoomChallengeZoneTimeField =
            AccessTools.Field(typeof(ZoneControlChallengeModifier), "m_timeElapsed");
        private static readonly Action<ZoneControlChallengeModifier> RoomChallengePopZoneBoxes = delegate { };
        private static readonly Func<ZoneControlChallengeModifier, FlippableCover, IEnumerator> RoomChallengePopZoneBox =
            delegate { return new object[0].GetEnumerator(); };
        private static readonly Action<ZoneControlChallengeModifier, tk2dSpriteAnimator, bool> RoomChallengeZoneAnimation =
            delegate { };
        private static readonly FieldInfo RoomChallengeZoneBoxField =
            AccessTools.Field(typeof(ZoneControlChallengeModifier), "m_boxField");
        private readonly Dictionary<int, uint> challengeWaveSequences = new Dictionary<int, uint>();
        private float challengeSnapshotTimer;
        private float challengeProfileTimer;
        private uint challengeWorldEventSequence, challengeOwnerSequence;
        private readonly Dictionary<int, object> challengeOwnerProfiles = new Dictionary<int, object>();
        private readonly Dictionary<object, RoomHandler> challengeBossRooms = new Dictionary<object, RoomHandler>();
        public static void NativeChallengeBoundary() { InvalidateRecoveryChallengeMode(); }
        public static void NativeChallengeChangeBegin() { RecoveryChallengeChangeBegin(); }
        public static void NativeChallengeChangeFinished() { RecoveryChallengeChangeFinished(null); }
        // These snapshot cases send zone data but do not instantiate physical zone boxes.
        private static void OnChallengeZoneBoxReinitialized(object obstacle)
        {
            throw new InvalidOperationException("Physical zone box outside snapshot fixture");
        }
        private void ClearNetworkAdrenaline() { }
        private void ClearAllCircleBurstChallenge() { }
        private void ClearChallengeFriendlyFire() { }

        private static int NetworkRoomKey(IntVector2 origin)
        {
            return origin.x;
        }

        private bool IsLivingLocalRoomOccupant(PlayerController player)
        {
            return player != null && player.Living;
        }

        private bool CanCreateEnemyDummies()
        {
            return true;
        }

        private void BroadcastWorldPacket(byte[] packet)
        {
            broadcasts.Add(packet);
        }

        private static class ChallengePlaceableWire
        {
            internal const byte Kind = 5;
        }

        private void HandleRoomChallengePlaceables(byte[] packet)
        {
        }

        private void StopRoomChallengePlaceables(ChallengeRoomGroup group)
        {
            placeableStopCalls++;
        }

        private void ClearCircleBurstChallenge(ChallengeRoomGroup group)
        {
            circleClearCalls++;
        }

        private void ReleaseRoomChallengeConsumerLocalState(ChallengeRoomGroup group)
        {
        }

        private void StartBoundRoomChallenge(ChallengeBinding binding)
        {
            binding.StartCalls++;
            startBoundCalls++;
        }

        private void StopBoundRoomChallenge(ChallengeBinding binding)
        {
            binding.StopCalls++;
            stopBoundCalls++;
        }

        private static void Check(bool condition, string message)
        {
            checks++;
            if (!condition)
            {
                Console.Error.WriteLine("FAIL " + message);
                throw new Exception(message);
            }
        }

        private static int checks;

        private static RoomHandler Room(int key)
        {
            RoomHandler room = new RoomHandler();
            room.area.basePosition = new IntVector2(key, 0);
            return room;
        }

        private static ChallengeManager Root(ChallengeModeType mode, params ChallengeModifier[] modifiers)
        {
            ChallengeManager root = new ChallengeManager { ChallengeMode = mode };
            foreach (ChallengeModifier modifier in modifiers)
            {
                GameObject prefab = new GameObject(modifier.GetType().Name);
                prefab.AddComponent(modifier);
                root.PossibleChallenges.Add(new ChallengeDataEntry { challenge = modifier });
            }
            return root;
        }

        private static EtgMultiplayerPlugin Client(ChallengeManager root, ChallengeModeType mode,
            params RoomHandler[] rooms)
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin { IsClient = true, sessionStarted = true };
            PlayerController player = new PlayerController { CurrentRoom = rooms[0], Living = true };
            GameManager.Instance = new GameManager
            {
                PrimaryPlayer = player,
                AllPlayers = new[] { player }
            };
            foreach (RoomHandler room in rooms) GameManager.Instance.Dungeon.data.rooms.Add(room);
            ChallengeManager.Instance = root;
            ChallengeManager.ChallengeModeType = mode;
            return plugin;
        }

        private static ChallengeRoomGroup Group(EtgMultiplayerPlugin plugin, RoomHandler room,
            ChallengeManager manager, uint generation, params ChallengeModifier[] modifiers)
        {
            ChallengeRoomGroup group = new ChallengeRoomGroup
            {
                Room = room,
                Manager = manager,
                Generation = generation
            };
            plugin.challengeRoomGroups.Add(NetworkRoomKey(room.area.basePosition), group);
            for (int index = 0; index < modifiers.Length; index++)
            {
                ChallengeModifier modifier = modifiers[index];
                ChallengeBinding binding = new ChallengeBinding
                {
                    Group = group,
                    Modifier = modifier,
                    Prefab = modifier,
                    CatalogId = (ushort)index
                };
                group.Bindings.Add(binding);
            }
            return group;
        }

        private static ChallengeRoomWire.GroupRecord Record(int room, uint generation,
            ushort[] modifiers, float progress, Vector2[] positions, bool[] occupied)
        {
            ChallengeRoomWire.Vector2Record[] records =
                new ChallengeRoomWire.Vector2Record[positions == null ? 0 : positions.Length];
            for (int index = 0; index < records.Length; index++)
                records[index] = new ChallengeRoomWire.Vector2Record(positions[index].x, positions[index].y);
            return new ChallengeRoomWire.GroupRecord
            {
                Room = room,
                Generation = generation,
                Mode = (byte)ChallengeManager.ChallengeModeType,
                Modifiers = modifiers,
                ZoneProgress = progress,
                ZonePositions = records,
                ZoneOccupied = occupied == null ? new bool[records.Length] : occupied
            };
        }

        private static void TestRepeatedSnapshotAndZone()
        {
            ChallengeModifier normal = new ChallengeModifier();
            ChallengeModifier owner = new FriendlyFireChallengeModifier();
            ChallengeManager root = Root(ChallengeModeType.ChallengeMode, normal, owner);
            RoomHandler room = Room(10);
            EtgMultiplayerPlugin client = Client(root, ChallengeModeType.ChallengeMode, room);
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
            ChallengeRoomGroup hostGroup = Group(host, room, root, 5, normal, owner);
            hostGroup.ZoneProgress = 3.5f;
            hostGroup.ZonePositions = new[] { new Vector2(1.25f, -2f), new Vector2(4f, 5f) };
            hostGroup.ZoneOccupied = new[] { true, false };
            host.BroadcastRoomChallengeSnapshot();
            client.HandleRoomChallengePacket(host.broadcasts[0]);
            ChallengeRoomGroup first = client.challengeRoomGroups[10];
            Check(first != null && first.Bindings.Count == 2
                && first.ZoneProgress == 3.5f && first.ZonePositions[1].x == 4f
                && first.ZoneOccupied[0] && !first.ZoneOccupied[1],
                "snapshot did not preserve zone state and catalog bindings");
            Check(CountStarts(first) == 0, "client started world challenge production");

            hostGroup.ZoneProgress = 7.5f;
            hostGroup.ZonePositions = new[] { new Vector2(8f, 9f) };
            hostGroup.ZoneOccupied = new[] { false };
            host.BroadcastRoomChallengeSnapshot();
            client.HandleRoomChallengePacket(host.broadcasts[1]);
            Check(ReferenceEquals(first, client.challengeRoomGroups[10])
                && first.ZoneProgress == 7.5f && first.ZonePositions[0].y == 9f
                && !first.ZoneOccupied[0] && CountStarts(first) == 0,
                "same-room snapshot rebuilt the group, lost zone state, or started world production");
        }

        private static int CountStarts(ChallengeRoomGroup group)
        {
            int calls = 0;
            foreach (ChallengeBinding binding in group.Bindings) calls += binding.StartCalls;
            return calls;
        }

        private static void TestGenerationReplacementIsolation()
        {
            ChallengeModifier normal = new ChallengeModifier();
            ChallengeManager root = Root(ChallengeModeType.ChallengeMode, normal);
            RoomHandler firstRoom = Room(20);
            RoomHandler secondRoom = Room(30);
            EtgMultiplayerPlugin client = Client(root, ChallengeModeType.ChallengeMode, firstRoom, secondRoom);
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
            ChallengeRoomGroup firstHost = Group(host, firstRoom, root, 11, normal);
            ChallengeRoomGroup secondHost = Group(host, secondRoom, root, 12, normal);
            host.BroadcastRoomChallengeSnapshot();
            client.HandleRoomChallengePacket(host.broadcasts[0]);
            ChallengeRoomGroup firstBefore;
            ChallengeRoomGroup secondBefore;
            Check(client.challengeRoomGroups.TryGetValue(20, out firstBefore)
                && firstBefore.Bindings.Count == 1, "initial first-room group binding missing");
            Check(client.challengeRoomGroups.TryGetValue(30, out secondBefore)
                && secondBefore.Bindings.Count == 1, "initial second-room group binding missing");
            ChallengeBinding firstBeforeBinding = firstBefore.Bindings[0];
            ChallengeBinding secondBeforeBinding = secondBefore.Bindings[0];
            firstHost.Generation = 13;
            host.BroadcastRoomChallengeSnapshot();
            client.HandleRoomChallengePacket(host.broadcasts[1]);
            ChallengeRoomGroup firstAfter;
            ChallengeRoomGroup secondAfter;
            Check(client.challengeRoomGroups.TryGetValue(20, out firstAfter)
                && client.challengeRoomGroups.TryGetValue(30, out secondAfter)
                && !ReferenceEquals(firstBefore, firstAfter)
                && firstBeforeBinding.StopCalls == 1
                && ReferenceEquals(secondBefore, secondAfter)
                && secondBeforeBinding.StopCalls == 0,
                "generation replacement crossed room boundaries");
            Check(host.challengeRoomGroups[30] == secondHost && host.broadcasts.Count == 2,
                "client snapshot cleared or recreated the host other-room group");
        }

        private static void TestEmptyAndModeHandshake()
        {
            ChallengeModifier normal = new ChallengeModifier();
            ChallengeManager root = Root(ChallengeModeType.ChallengeMode, normal);
            RoomHandler room = Room(40);
            EtgMultiplayerPlugin client = Client(root, ChallengeModeType.ChallengeMode, room);
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
            Group(host, room, root, 14, normal);
            host.BroadcastRoomChallengeSnapshot();
            client.HandleRoomChallengePacket(host.broadcasts[0]);
            ChallengeRoomGroup before = client.challengeRoomGroups[40];
            ChallengeBinding beforeBinding = before.Bindings[0];
            host.challengeRoomGroups.Clear();
            host.BroadcastRoomChallengeSnapshot();
            client.HandleRoomChallengePacket(host.broadcasts[1]);
            Check(client.challengeRoomGroups.Count == 0 && beforeBinding.StopCalls == 1,
                "empty snapshot did not stop the group");

            root.ChallengeMode = ChallengeModeType.ChallengeMegaMode;
            ChallengeRoomWire.GroupRecord modeRecord = Record(40, 15, new ushort[] { 0 }, 0f, null, null);
            modeRecord.Mode = (byte)ChallengeModeType.ChallengeMegaMode;
            client.HandleRoomChallengePacket(ChallengeRoomWire.WriteSnapshot(3,
                (byte)ChallengeModeType.ChallengeMegaMode, new[] { modeRecord }));
            Check(client.challengeRoomGroups.Count == 0,
                "mode mismatch created a group before handshake");
            client.HandleRoomChallengePacket(ChallengeRoomWire.WriteSnapshot(4,
                (byte)ChallengeModeType.ChallengeMegaMode, new[] { modeRecord }));
            Check(client.challengeRoomGroups.Count == 1
                && client.challengeRoomGroups[40].Manager.ChallengeMode == ChallengeModeType.ChallengeMegaMode,
                "mode handshake did not rebuild on the next snapshot");
        }

        private static void TestLateCatalogRebuild()
        {
            ChallengeModifier normal = new ChallengeModifier();
            ChallengeModifier owner = new FriendlyFireChallengeModifier();
            ChallengeModifier boo = new BooRoomChallengeModifier();
            ChallengeManager root = Root(ChallengeModeType.ChallengeMode, normal, owner, boo);
            RoomHandler room = Room(50);
            EtgMultiplayerPlugin client = Client(root, ChallengeModeType.ChallengeMode, room);
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
            ChallengeRoomGroup group = host.CreateRoomChallengeGroup(room, root, 16);
            ChallengeModifier booInstance = (ChallengeModifier)UnityEngine.Object.Instantiate(boo.gameObject)
                .GetComponent<ChallengeModifier>();
            host.BindRoomChallenge(group, booInstance, boo);
            ChallengeModifier normalInstance = (ChallengeModifier)UnityEngine.Object.Instantiate(normal.gameObject)
                .GetComponent<ChallengeModifier>();
            host.BindRoomChallenge(group, normalInstance, normal);
            ChallengeModifier ownerInstance = (ChallengeModifier)UnityEngine.Object.Instantiate(owner.gameObject)
                .GetComponent<ChallengeModifier>();
            host.BindRoomChallenge(group, ownerInstance, owner);
            host.BroadcastRoomChallengeSnapshot();
            client.HandleRoomChallengePacket(host.broadcasts[0]);
            ChallengeRoomGroup rebuilt = client.challengeRoomGroups[50];
            Check(rebuilt.Bindings.Count == 3
                && rebuilt.Bindings[0].Modifier is BooRoomChallengeModifier
                && rebuilt.Bindings[0].CatalogId == 2
                && rebuilt.Bindings[1].Modifier.GetType() == typeof(ChallengeModifier)
                && rebuilt.Bindings[1].CatalogId == 0
                && rebuilt.Bindings[2].Modifier is FriendlyFireChallengeModifier
                && rebuilt.Bindings[2].CatalogId == 1,
                "late catalog rebuild selected modifiers by snapshot order");
            EtgMultiplayerPlugin reconnect = Client(root, ChallengeModeType.ChallengeMode, room);
            reconnect.HandleRoomChallengePacket(host.broadcasts[0]);
            ChallengeRoomGroup reconnected = reconnect.challengeRoomGroups[50];
            Check(reconnected.Bindings.Count == 3
                && reconnected.Bindings[0].Modifier is BooRoomChallengeModifier
                && reconnected.Bindings[0].CatalogId == 2
                && reconnected.Bindings[1].Modifier.GetType() == typeof(ChallengeModifier)
                && reconnected.Bindings[1].CatalogId == 0
                && reconnected.Bindings[2].Modifier is FriendlyFireChallengeModifier
                && reconnected.Bindings[2].CatalogId == 1,
                "reconnect catalog rebuild lost modifier identity");
        }

        private static void TestLocalRulesOnly()
        {
            ChallengeModifier normal = new ChallengeModifier();
            ChallengeModifier owner = new FriendlyFireChallengeModifier();
            ChallengeManager root = Root(ChallengeModeType.ChallengeMode, normal, owner);
            RoomHandler room = Room(60);
            EtgMultiplayerPlugin client = Client(root, ChallengeModeType.ChallengeMode, room);
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
            Group(host, room, root, 17, normal, owner);
            host.BroadcastRoomChallengeSnapshot();
            client.HandleRoomChallengePacket(host.broadcasts[0]);
            ChallengeRoomGroup group = client.challengeRoomGroups[60];
            client.SetLocalRoomChallenge(group, true);
            Check(group.LocalActive && group.Bindings[0].StartCalls == 0
                && group.Bindings[1].StartCalls == 1,
                "local activation started non-personal challenge rules");
            client.SetLocalRoomChallenge(group, false);
            Check(!group.LocalActive && group.Bindings[0].StopCalls == 0
                && group.Bindings[1].StopCalls == 1,
                "local exit stopped non-personal challenge rules");
        }

        private static void TestGunslingTargetLateSnapshot()
        {
            ChallengeModifier normal = new ChallengeModifier();
            ChallengeModifier owner = new FriendlyFireChallengeModifier();
            ChallengeManager hostRoot = Root(ChallengeModeType.GunslingKingTemporary, normal, owner);
            ChallengeManager clientRoot = Root(ChallengeModeType.GunslingKingTemporary, normal, owner);
            RoomHandler target = Room(70);
            RoomHandler other = Room(80);
            hostRoot.GunslingTargetRoom = target;
            clientRoot.GunslingTargetRoom = null;
            EtgMultiplayerPlugin client = Client(clientRoot, ChallengeModeType.GunslingKingTemporary, target, other);
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
            Group(host, target, hostRoot, 18, normal, owner);
            host.BroadcastRoomChallengeSnapshot();
            client.HandleRoomChallengePacket(host.broadcasts[0]);
            ChallengeRoomGroup rebuilt = client.challengeRoomGroups[70];
            Check(client.challengeRoomGroups.Count == 1 && rebuilt != null
                && rebuilt.Manager.ChallengeMode == ChallengeModeType.GunslingKingTemporary
                && rebuilt.Manager.GunslingTargetRoom == null,
                "late Gunsling snapshot did not rebuild the target room without a target field");
            client.SetLocalRoomChallenge(rebuilt, true);
            Check(rebuilt.LocalActive && rebuilt.Bindings[0].StartCalls == 0
                && rebuilt.Bindings[1].StartCalls == 1,
                "late Gunsling target group did not activate only personal rules");
            Check(!client.challengeRoomGroups.ContainsKey(80)
                && rebuilt.Bindings[0].StartCalls == 0 && rebuilt.Bindings[1].StartCalls == 1,
                "late Gunsling target snapshot started another room");
        }

        private static int idleFailures;
        private static void TestNoneSnapshotSearches()
        {
            ChallengeManager root = Root(ChallengeModeType.ChallengeMode, new ChallengeModifier());
            RoomHandler room = Room(110);
            EtgMultiplayerPlugin client = Client(root, ChallengeModeType.ChallengeMode, room);
            ChallengeRoomGroup group = Group(client, room, root, 1, new ChallengeModifier());
            byte[] end = ChallengeRoomWire.WriteSnapshot(1, 0, new ChallengeRoomWire.GroupRecord[0]);
            client.HandleRoomChallengePacket(end);
            client.HandleRoomChallengePacket(ChallengeRoomWire.WriteSnapshot(2, 0, new ChallengeRoomWire.GroupRecord[0]));
            Check(client.challengeRoomGroups.Count == 0 && group.Bindings.Count == 0 && client.stopBoundCalls == 1,
                "None transition runs actual group cleanup");
            Check(client.receivedChallengeSnapshot == 2, "None snapshot advances receive watermark");
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
            CaptureRecoveryChallengeMode();
            int beforeSend = ChallengeManager.SceneSearches;
            for (int iteration = 0; iteration < 100; iteration++) host.BroadcastRoomChallengeSnapshot();
            int sendSearches = ChallengeManager.SceneSearches - beforeSend;
            int beforeReceive = ChallengeManager.SceneSearches;
            for (uint sequence = 3; sequence < 103; sequence++)
                client.HandleRoomChallengePacket(ChallengeRoomWire.WriteSnapshot(sequence, 0, new ChallengeRoomWire.GroupRecord[0]));
            int receiveSearches = ChallengeManager.SceneSearches - beforeReceive;
            checks += 2;
            if (sendSearches != 0) { idleFailures++; Console.WriteLine("FAIL idle None-snapshot-send-searches"); }
            if (receiveSearches != 0) { idleFailures++; Console.WriteLine("FAIL idle None-snapshot-receive-searches"); }
            Check(host.broadcasts.Count == 100 && host.broadcasts[99][7] == 0 && host.broadcasts[99][6] == 0,
                "None end snapshots retain empty payload");
            Check(client.receivedChallengeSnapshot == 102, "repeated None snapshots retain ordering");
            Console.WriteLine("CHALLENGE_SNAPSHOT_IDLE sends=100 sendSearches={0} receives=100 receiveSearches={1}", sendSearches, receiveSearches);
        }

        public static int Main()
        {
            TestRepeatedSnapshotAndZone();
            TestGenerationReplacementIsolation();
            TestEmptyAndModeHandshake();
            TestLateCatalogRebuild();
            TestLocalRulesOnly();
            TestGunslingTargetLateSnapshot();
            TestNoneSnapshotSearches();
            Console.WriteLine("CHALLENGE_ROOM_SNAPSHOT checks=" + checks
                + " scenarios=7 failures=" + idleFailures + " native=false");
            return idleFailures == 0 ? 0 : 1;
        }
    }
}
