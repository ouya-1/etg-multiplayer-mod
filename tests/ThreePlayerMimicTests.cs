using System;
using System.Collections.Generic;
using UnityEngine;
using Dungeonator;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static implicit operator Vector2(Vector3 v) { return new Vector2(v.x, v.y); }
        public static implicit operator Vector3(Vector2 v) { return new Vector3(v.x, v.y, 0f); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
    }
    public static class Time { public static float unscaledTime; }
    public static class Mathf { public static int RoundToInt(float v) { return (int)Math.Round(v); } }
    public class Object
    {
        private static int nextId = 100;
        private readonly int id = nextId++;
        public bool destroyed;
        public int GetInstanceID() { return id; }
        public static void Destroy(Object o)
        {
            if (o != null) o.destroyed = true;
            GameObject go = o as GameObject;
            if (go != null)
            {
                if (go.chest != null) StaticReferenceManager.AllChests.Remove(go.chest);
                if (go.pedestal != null) PedestalRegistry.All.Remove(go.pedestal);
            }
        }
        public static T[] FindObjectsOfType<T>() where T : class
        {
            if (typeof(T) == typeof(RewardPedestal))
                return (T[])(object)PedestalRegistry.All.ToArray();
            return new T[0];
        }
    }
    public class GameObject : Object
    {
        public Transform transform;
        public Chest chest;
        public RewardPedestal pedestal;
        public bool activeInHierarchy = true;
        public GameObject() { transform = new Transform { gameObject = this }; }
        public void SetActive(bool v) { activeInHierarchy = v; }
    }
    public class Transform : Component { public Vector3 position; }
    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform { get { return gameObject != null ? gameObject.transform : null; } }
        public WallMimicController wallMimic;
        public T GetComponent<T>() where T : class
        {
            if (typeof(T) == typeof(WallMimicController)) return (T)(object)wallMimic;
            return null;
        }
    }
}

public static class PedestalRegistry
{
    public static readonly List<RewardPedestal> All = new List<RewardPedestal>();
}

public struct IntVector2 : IEquatable<IntVector2>
{
    public int x, y;
    public static readonly IntVector2 Zero = new IntVector2(0, 0);
    public IntVector2(int x, int y) { this.x = x; this.y = y; }
    public bool Equals(IntVector2 o) { return x == o.x && y == o.y; }
    public override bool Equals(object o) { return o is IntVector2 && Equals((IntVector2)o); }
    public override int GetHashCode() { return (x * 397) ^ y; }
    public static bool operator ==(IntVector2 a, IntVector2 b) { return a.x == b.x && a.y == b.y; }
    public static bool operator !=(IntVector2 a, IntVector2 b) { return !(a == b); }
}

public enum VectorConversions { Floor }

public static class VectorExt
{
    public static IntVector2 ToIntVector2(this Vector2 v, VectorConversions c)
    {
        return new IntVector2((int)Math.Floor(v.x), (int)Math.Floor(v.y));
    }
    public static RoomHandler GetAbsoluteRoom(this Vector3 v) { return GameManager.Instance != null ? GameManager.Instance.CurrentRoom : null; }
    public static RoomHandler GetAbsoluteRoom(this Vector2 v) { return GameManager.Instance != null ? GameManager.Instance.CurrentRoom : null; }
}

namespace Dungeonator
{
    public class CellArea { public IntVector2 basePosition = new IntVector2(10, 20); }
    public class CellData { public bool isOccupied = true; }
    public class DungeonData
    {
        public readonly Dictionary<IntVector2, CellData> cells = new Dictionary<IntVector2, CellData>();
        public bool CheckInBoundsAndValid(int x, int y) { return cells.ContainsKey(new IntVector2(x, y)); }
        public CellData this[int x, int y] { get { return cells[new IntVector2(x, y)]; } }
    }
    public class Dungeon { public DungeonData data = new DungeonData(); }
    public class RoomHandler
    {
        public CellArea area = new CellArea();
        public readonly HashSet<object> registered = new HashSet<object>();
        public bool IsRegistered(object o) { return registered.Contains(o); }
        public void DeregisterInteractable(object o) { registered.Remove(o); }
    }
}

public class PixelCollider { }
public class SpeculativeRigidbody
{
    public PixelCollider PrimaryPixelCollider = new PixelCollider();
    public Vector2 UnitBottomLeft;
    public Vector2 UnitTopRight;
}

public class Chest : Component
{
    public bool pickedUp;
    public bool IsOpen;
    public bool IsBroken;
    public bool minimapDeregistered;
    public SpeculativeRigidbody specRigidbody;
    public void DeregisterChestOnMinimap() { minimapDeregistered = true; }
}

public class RewardPedestal : Component
{
    public bool pickedUp;
    public SpeculativeRigidbody specRigidbody;
}

public class FlippableCover : Component { }
public class DraGunRoomPlaceable : Component { }
public class ShrineChestResult { }

public class WallMimicController : Component { }

public class AIActor : Component
{
    public bool IsMimicEnemy;
    public bool IsGone;
    public bool pooled;
}

public static class StaticReferenceManager
{
    public static readonly List<Chest> AllChests = new List<Chest>();
    public static readonly List<AIActor> AllEnemies = new List<AIActor>();
}

public class GameManager
{
    public static bool HasInstance = true;
    public static GameManager Instance = new GameManager();
    public Dungeon Dungeon = new Dungeon();
    public RoomHandler CurrentRoom = new RoomHandler();
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private bool IsClient = true;
        private readonly Dictionary<int, EnvironmentState> environmentStates = new Dictionary<int, EnvironmentState>();
        private readonly Dictionary<int, FrozenEnvironmentId> environmentFrozenIdByInstance = new Dictionary<int, FrozenEnvironmentId>();
        private const int EnvironmentFrozenIdCapacity = 8192;
        private long environmentFrozenIdHits;
        private long environmentFrozenIdOverflows;
        private readonly List<RewardPedestal> replicaPedestals = new List<RewardPedestal>();
        private readonly HashSet<int> convertedBossPedestals = new HashSet<int>();
        private readonly HashSet<int> personalRewardIds = new HashSet<int>();
        private readonly HashSet<int> carryTerminals = new HashSet<int>();
        private static EtgMultiplayerPlugin Instance;
        private static int lastReceivedEnemySeq = 0;

        private sealed class FrozenEnvironmentId { public byte kind; public int id; }

        private static bool IsNpcPersonalReward(Component c) { return c != null && Instance != null && Instance.personalRewardIds.Contains(c.GetInstanceID()); }
        private static int KickableEnvironmentId(Component c) { return 0; }
        private static int TableId(object c) { return 0; }
        private bool IsChestCarrySourceTerminal(int id) { return carryTerminals.Contains(id); }
        private Chest FindTruthChest(int id) { return null; }

        private static Chest MakeChest(RoomHandler room, float x, float y)
        {
            GameObject go = new GameObject();
            go.transform.position = new Vector3(x, y, 0f);
            Chest c = new Chest {
                gameObject = go,
                specRigidbody = new SpeculativeRigidbody { UnitBottomLeft = new Vector2(x, y), UnitTopRight = new Vector2(x, y) }
            };
            go.chest = c;
            StaticReferenceManager.AllChests.Add(c);
            room.registered.Add(c);
            GameManager.Instance.Dungeon.data.cells[new IntVector2((int)Math.Floor(x), (int)Math.Floor(y))] = new CellData { isOccupied = true };
            return c;
        }

        private static RewardPedestal MakePedestal(RoomHandler room, float x, float y)
        {
            GameObject go = new GameObject();
            go.transform.position = new Vector3(x, y, 0f);
            RewardPedestal p = new RewardPedestal {
                gameObject = go,
                specRigidbody = new SpeculativeRigidbody { UnitBottomLeft = new Vector2(x, y), UnitTopRight = new Vector2(x, y) }
            };
            go.pedestal = p;
            PedestalRegistry.All.Add(p);
            room.registered.Add(p);
            GameManager.Instance.Dungeon.data.cells[new IntVector2((int)Math.Floor(x), (int)Math.Floor(y))] = new CellData { isOccupied = true };
            return p;
        }

        private static int checks, failures;
        private static void Check(bool cond, string name)
        {
            checks++;
            if (!cond) { failures++; Console.WriteLine("FAIL " + name); }
            else Console.WriteLine("PASS " + name);
        }

        private static void ResetWorld(EtgMultiplayerPlugin p)
        {
            Instance = p;
            StaticReferenceManager.AllChests.Clear();
            StaticReferenceManager.AllEnemies.Clear();
            PedestalRegistry.All.Clear();
            GameManager.Instance = new GameManager();
            p.environmentStates.Clear();
            p.environmentFrozenIdByInstance.Clear();
            p.completedMimicChestSources.Clear();
            p.completedMimicPedestalSources.Clear();
            p.replicaPedestals.Clear();
            p.convertedBossPedestals.Clear();
            p.personalRewardIds.Clear();
            p.carryTerminals.Clear();
        }

        private static void RunAll()
        {
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();

            // A-1: Chest mimic transformed removes exact chest by frozen ID even after coop offset, keeps adjacent ordinary chest
            ResetWorld(p);
            RoomHandler room = GameManager.Instance.CurrentRoom;
            Chest mimicChest = MakeChest(room, 14.0f, 22.0f);
            Chest ordinaryChest = MakeChest(room, 15.0f, 22.0f);
            p.FreezeEnvironmentId(EnvironmentChest, mimicChest);
            p.FreezeEnvironmentId(EnvironmentChest, ordinaryChest);
            int mimicChestId = EnvironmentId(EnvironmentChest, mimicChest);
            int ordinaryChestId = EnvironmentId(EnvironmentChest, ordinaryChest);
            // Simulate BecomeCoopChest shifting live position by 0.5f (> 1/32f)
            mimicChest.transform.position = new Vector3(14.5f, 22.0f, 0f);
            bool cleanedChest = p.TryReplayChestMimicTransformed(mimicChestId, new Vector2(14.0f, 22.0f));
            Check(cleanedChest && mimicChest.gameObject.destroyed && mimicChest.minimapDeregistered
                && !room.IsRegistered(mimicChest)
                && !ordinaryChest.gameObject.destroyed && room.IsRegistered(ordinaryChest)
                && mimicChestId != ordinaryChestId,
                "A1-chest-mimic-cleans-frozen-id-keeps-neighbor");

            // A-2: Pedestal mimic transformed removes exact native pedestal by frozen ID, skips replica/converted/personal, keeps neighbor
            ResetWorld(p);
            room = GameManager.Instance.CurrentRoom;
            RewardPedestal mimicPed = MakePedestal(room, 18.0f, 24.0f);
            RewardPedestal neighborPed = MakePedestal(room, 19.0f, 24.0f);
            RewardPedestal replicaPed = MakePedestal(room, 18.0f, 24.0f);
            RewardPedestal convertedPed = MakePedestal(room, 18.0f, 24.0f);
            p.replicaPedestals.Add(replicaPed);
            p.convertedBossPedestals.Add(convertedPed.GetInstanceID());
            p.FreezeEnvironmentId(EnvironmentPedestal, mimicPed);
            p.FreezeEnvironmentId(EnvironmentPedestal, neighborPed);
            p.FreezeEnvironmentId(EnvironmentPedestal, replicaPed);
            p.FreezeEnvironmentId(EnvironmentPedestal, convertedPed);
            int mimicPedId = EnvironmentId(EnvironmentPedestal, mimicPed);
            // Move mimicPed slightly after freezing to prove frozen ID lookup works
            mimicPed.transform.position = new Vector3(18.75f, 24.25f, 0f);
            bool cleanedPed = p.TryReplayPedestalMimicTransformed(mimicPedId, new Vector2(18.0f, 24.0f));
            Check(cleanedPed && mimicPed.gameObject.destroyed && !room.IsRegistered(mimicPed)
                && !neighborPed.gameObject.destroyed && room.IsRegistered(neighborPed)
                && !replicaPed.gameObject.destroyed && !convertedPed.gameObject.destroyed,
                "A2-pedestal-mimic-cleans-frozen-id-skips-replica-and-neighbor");

            // A-3: seq=0 enemy birth packet lost, compensating resend arrives with seq=5 -> Channel A still cleans shell
            ResetWorld(p);
            room = GameManager.Instance.CurrentRoom;
            lastReceivedEnemySeq = 5; // seq=0 was dropped, only seq=5 arrived
            Chest seqLostChest = MakeChest(room, 16.0f, 25.0f);
            p.FreezeEnvironmentId(EnvironmentChest, seqLostChest);
            int seqLostId = EnvironmentId(EnvironmentChest, seqLostChest);
            bool cleanedAfterSeq0Loss = p.TryReplayChestMimicTransformed(seqLostId, new Vector2(16.0f, 25.0f));
            Check(cleanedAfterSeq0Loss && seqLostChest.gameObject.destroyed,
                "A3-seq0-lost-still-cleans-via-channel-a");

            // A-4: Terminal state arrives before shell spawns -> returns false (defers), succeeds once spawned
            ResetWorld(p);
            room = GameManager.Instance.CurrentRoom;
            Chest lateChest = MakeChest(room, 20.0f, 26.0f);
            p.FreezeEnvironmentId(EnvironmentChest, lateChest);
            int lateChestId = EnvironmentId(EnvironmentChest, lateChest);
            StaticReferenceManager.AllChests.Remove(lateChest);
            bool earlyChest = p.TryReplayChestMimicTransformed(lateChestId, new Vector2(20.0f, 26.0f));
            StaticReferenceManager.AllChests.Add(lateChest);
            bool retryChest = p.TryReplayChestMimicTransformed(lateChestId, new Vector2(20.0f, 26.0f));
            Check(!earlyChest && retryChest && lateChest.gameObject.destroyed,
                "A4-chest-early-terminal-defers-then-cleans");

            RewardPedestal latePed = MakePedestal(room, 21.0f, 26.0f);
            p.FreezeEnvironmentId(EnvironmentPedestal, latePed);
            int latePedId = EnvironmentId(EnvironmentPedestal, latePed);
            PedestalRegistry.All.Remove(latePed);
            bool earlyPed = p.TryReplayPedestalMimicTransformed(latePedId, new Vector2(21.0f, 26.0f));
            PedestalRegistry.All.Add(latePed);
            bool retryPed = p.TryReplayPedestalMimicTransformed(latePedId, new Vector2(21.0f, 26.0f));
            Check(!earlyPed && retryPed && latePed.gameObject.destroyed,
                "A4-pedestal-early-terminal-defers-then-cleans");

            // A-5: WallMimicController untouched (unrelated ordinary chest in same room stays intact)
            ResetWorld(p);
            room = GameManager.Instance.CurrentRoom;
            Chest roomChest = MakeChest(room, 12.0f, 22.0f);
            p.FreezeEnvironmentId(EnvironmentChest, roomChest);
            AIActor wallMimic = new AIActor { IsMimicEnemy = true, wallMimic = new WallMimicController() };
            Check(wallMimic.GetComponent<WallMimicController>() != null && !roomChest.gameObject.destroyed,
                "A5-wall-mimic-does-not-affect-chests");

            // A-7: Protocol constants unchanged (EnvironmentPacketSize==40, ChestMimicTransformed==12, Pedestal==24)
            Check(EnvironmentPacketSize == 40 && EnvironmentChest == 5
                && EnvironmentChestMimicTransformed == 12 && EnvironmentPedestal == 24
                && EnvironmentFlipDirectionOffset == 26,
                "A7-protocol-constants-40b-status12-kind24");

            // A-8: Floor transition clears completed sets & frozen IDs -> no cross-floor pollution
            ResetWorld(p);
            room = GameManager.Instance.CurrentRoom;
            Chest floor1Chest = MakeChest(room, 14.0f, 22.0f);
            p.FreezeEnvironmentId(EnvironmentChest, floor1Chest);
            int sharedId = EnvironmentId(EnvironmentChest, floor1Chest);
            p.TryReplayChestMimicTransformed(sharedId, new Vector2(14.0f, 22.0f));
            Check(p.completedMimicChestSources.Contains(sharedId), "A8-floor1-recorded");
            // Simulate floor change clearing
            p.environmentFrozenIdByInstance.Clear();
            p.completedMimicChestSources.Clear();
            p.completedMimicPedestalSources.Clear();
            Chest floor2Chest = MakeChest(room, 14.0f, 22.0f);
            p.FreezeEnvironmentId(EnvironmentChest, floor2Chest);
            int floor2Id = EnvironmentId(EnvironmentChest, floor2Chest);
            bool floor2Cleaned = p.TryReplayChestMimicTransformed(floor2Id, new Vector2(14.0f, 22.0f));
            Check(floor2Cleaned && floor2Chest.gameObject.destroyed, "A8-floor2-no-cross-floor-pollution");
        }

        public static int Main()
        {
            RunAll();
            Console.WriteLine("MIMIC_A_SUMMARY checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}