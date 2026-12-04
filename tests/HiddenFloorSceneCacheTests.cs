// CLR proxy only: discoveries take a snapshot of a synthetic loaded object set, including
// inactive components and prefab assets. Discovery counts are not Unity CPU or GC measurements.
namespace UnityEngine
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    public struct Vector2 { }
    internal static class Time { public static float unscaledTime; }
    internal static class Resources
    {
        public static readonly List<EtgMultiplayer.Component> Loaded = new List<EtgMultiplayer.Component>();
        public static readonly List<Type> Calls = new List<Type>();
        public static T[] FindObjectsOfTypeAll<T>()
        {
            Calls.Add(typeof(T));
            return Loaded.OfType<T>().ToArray();
        }
    }
}
#if SCENE_REQUEST_CACHE
namespace Dungeonator { }
namespace UnityEngine.SceneManagement
{
    using System.Collections.Generic;
    using EtgMultiplayer;
    internal class Scene
    {
        public bool valid;
        public static int Walks;
        public bool IsValid() { return valid; }
        public void GetRootGameObjects(List<GameObject> roots)
        {
            Walks++;
            roots.Clear();
            roots.Add(new GameObject { scene = this });
        }
    }
}
#endif
namespace EtgMultiplayer
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using UnityEngine;
#if SCENE_REQUEST_CACHE
    using UnityEngine.SceneManagement;
#else
    internal class Scene { public bool valid; public bool IsValid() { return valid; } }
#endif
    internal class GameObject
    {
        public Scene scene = new Scene();
        public bool active;
        public T GetComponent<T>() where T : class { return null; }
#if SCENE_REQUEST_CACHE
        public static GameObject Rooms, Doors;
        public static GameObject Find(string name) { return name == "_Rooms" ? Rooms : Doors; }
        public void GetComponentsInChildren(bool includeInactive, List<MonoBehaviour> components)
        {
            components.Clear();
            foreach (var item in Resources.Loaded)
                if (item.gameObject.scene == scene && (includeInactive || item.gameObject.active)) components.Add(item);
        }
#endif
    }
    internal class Transform { public Component owner; }
#if SCENE_REQUEST_CACHE
    internal class Component : MonoBehaviour { }
    internal class MonoBehaviour
#else
    internal class Component
#endif
    {
        public GameObject gameObject = new GameObject();
        public Transform transform = new Transform();
        public RoomHandler room;
#if SCENE_REQUEST_CACHE
        public MonoBehaviour() { transform.owner = (Component)this; }
#else
        public Component() { transform.owner = this; }
#endif
        public RoomHandler GetAbsoluteParentRoom() { return room; }
    }
    internal class CrestDoorController : Component { }
    internal class SecretFloorInteractableController : Component { }
    internal class FireplaceController : Component { }
    internal class SellCellController : Component { }
    internal class HellDragZoneController : Component { }
    internal class ResourcefulRatMinesHiddenTrapdoor : Component { }
    internal class SimpleSecretRoomTrigger : Component { }
    internal class BabyDragunJailController : Component { }
    internal class DemonFaceController : Component { }
    internal class AppliesGoopDoerModifier : Component { }
    internal class PrototypeDungeonRoom { public enum RoomCategory { SPECIAL } }
    internal class Area { public PrototypeDungeonRoom.RoomCategory PrototypeRoomCategory { get; set; } public string PrototypeRoomName { get; set; } }
    internal class RoomHandler
    {
        public Area area = new Area();
        public Transform hierarchyParent { get; set; }
#if HOT_PATHS
        public enum ActiveEnemyType { RoomClear }
        public bool IsSealed, PlayerHasTakenDamageInThisRoom;
        public readonly List<AIActor> Enemies = new List<AIActor>();
        public List<AIActor> LastScratch;
        public int AllocatingQueries, ReusedQueries;
        public int GetActiveEnemiesCount(ActiveEnemyType type)
        {
            int count = 0;
            foreach (var actor in Enemies) if (!actor.IgnoreForRoomClear) count++;
            return count;
        }
        public bool HasActiveEnemies(ActiveEnemyType type) { return GetActiveEnemiesCount(type) != 0; }
        public List<AIActor> GetActiveEnemies(ActiveEnemyType type)
        {
            AllocatingQueries++;
            return new List<AIActor>(Enemies.Where(actor => !actor.IgnoreForRoomClear));
        }
        public void GetActiveEnemies(ActiveEnemyType type, ref List<AIActor> buffer)
        {
            ReusedQueries++;
            LastScratch = buffer;
            buffer.Clear();
            foreach (var actor in Enemies) if (!actor.IgnoreForRoomClear) buffer.Add(actor);
        }
#endif
    }
#if HOT_PATHS
    internal class HealthHaver { public bool IsBoss, IsAlive = true; }
    internal class BehaviorSpeculator { public float StunnedFor; public void Stun(float time) { StunnedFor = time; } }
    internal class KnockbackDoer { public bool Immobile; public void SetImmobile(bool value, string reason) { Immobile = value; } }
    internal struct Vector3 { public Vector3(float x, float y, float z) { } }
    internal class tk2dSpriteAnimator { }
    internal class YellowChamberItem { public GameObject EraseVFX { get; set; } }
    internal class AIActor
    {
        public HealthHaver healthHaver = new HealthHaver();
        public RoomHandler ParentRoom;
        public bool IgnoreForRoomClear, Erased;
        public BehaviorSpeculator behaviorSpeculator = new BehaviorSpeculator();
        public KnockbackDoer knockbackDoer = new KnockbackDoer();
        public GameObject PlayEffectOnActor(GameObject vfx, Vector3 offset, bool attached) { return vfx; }
        public void StartCoroutine(System.Collections.IEnumerator routine) { throw new NotSupportedException(); }
        public void EraseFromExistence() { Erased = true; }
    }
#endif
    internal class Data { public List<RoomHandler> rooms = new List<RoomHandler>(); }
    internal class Dungeon
    {
        public Data data = new Data();
        public GameObject gameObject = new GameObject { scene = new Scene { valid = true } };
    }
    internal class GameManager
    {
        public static bool HasInstance = true;
        public static GameManager Instance = new GameManager();
        public Dungeon Dungeon = new Dungeon(); public bool IsFoyer, IsLoadingLevel;
    }
    internal struct PeerHandle { }
    public partial class EtgMultiplayerPlugin
    {
        private static readonly Type[] Kinds = { typeof(CrestDoorController), typeof(SecretFloorInteractableController),
            typeof(FireplaceController), typeof(SellCellController), typeof(HellDragZoneController),
            typeof(ResourcefulRatMinesHiddenTrapdoor), typeof(SimpleSecretRoomTrigger), typeof(BabyDragunJailController), typeof(DemonFaceController) };
        private const int MaxPeers = 3;
        private class Peer
        {
            public bool hasPos, down;
            public int floor, assignedSlot;
            public RoomHandler room;
#if HOT_PATHS
            public double damage, armor;
            public int deaths;
#endif
        }
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private int hostFloorCounter = 1;
#if SCENE_REQUEST_CACHE
        private static EtgMultiplayerPlugin Instance;
        private int myFloor = 1;
#endif
        private bool hosting = true, sessionStarted = true, IsClient;
        private readonly float[] abbeyRemoteDwell = new float[MaxPeers + 1], secretStairsRemoteDwell = new float[MaxPeers + 1];
        private int entryTicks, passiveTicks;
#if !HOT_PATHS
        private int bossTicks, yellowTicks;
#endif
        private readonly List<int> localMasteryCreditedFloors = new List<int>(), localForgeClearCreditedFloors = new List<int>(), fireplaceExtinguishRequestAt = new List<int>(), clientChestFuseTimedOut = new List<int>(), gungeonEggRequestAt = new List<int>();
        private void ClearMasteryTemplates() { }
#if BASELINE || FIRST_STAGGERED
        private HellDragZoneController[] HellInputs { get { return cachedHellDragZones; } }
        private SecretFloorInteractableController[] SecretInputs { get { return cachedSecretInteractables; } }
        private void ForceScan() { RefreshHiddenFloorCacheIfNeeded(true); }
#else
        private HellDragZoneController[] HellInputs { get { return hiddenFloorCache.HellDragZones; } }
        private SecretFloorInteractableController[] SecretInputs { get { return hiddenFloorCache.SecretInteractables; } }
#if !FLOOR_SNAPSHOT
        private void ForceScan() { hiddenFloorCache.RefreshIfNeeded(hostFloorCounter, true); }
#endif
#endif
        private bool IsSlotDownOrDeadForMastery(int slot)
        {
            Peer peer;
            return !remotePlayers.TryGetValue(slot, out peer) || peer.down;
        }
        private static RoomHandler RemoteRoomAt(Peer peer, Dungeon dungeon) { return peer.hasPos ? peer.room : null; }
        private static RoomHandler ResolveHiddenFloorRoom(Component obj, Dungeon dungeon) { return obj.room; }
#if HOT_PATHS
        private readonly Dictionary<RoomHandler, byte> remoteEntryDoorRevisions = new Dictionary<RoomHandler, byte>();
        private bool IsSlotConnectedInRoom(int slot, RoomHandler room, Dungeon dungeon)
        {
            Peer peer;
            return remotePlayers.TryGetValue(slot, out peer) && peer.hasPos && peer.room == room;
        }
        private bool TryReadSlotCumulativeVitals(int slot, out double damage, out double armor, out int deaths)
        {
            Peer peer;
            bool found = remotePlayers.TryGetValue(slot, out peer);
            damage = found ? peer.damage : 0;
            armor = found ? peer.armor : 0;
            deaths = found ? peer.deaths : 0;
            return found;
        }
        private static System.Reflection.MethodInfo YellowChamberDelayedDestroyMethod { get { return null; } }
        private static YellowChamberItem ResolveYellowChamberPrefab() { return null; }
#else
        private void TickBossFlawlessTracking(Dungeon d) { bossTicks++; }
        private void TickRemoteYellowChamberCharmed() { yellowTicks++; }
#endif
        private void TickRemoteHiddenFloorEntries(GameManager gm, Dungeon d) { entryTicks++; }
        private void ReconcileRemoteGlobalStatPassivesOnHost() { passiveTicks++; }
        private void WakeHiddenFloorRoom(RoomHandler room, Transform target) { target.owner.gameObject.active = true; }
        private void RegisterCrestDoor(CrestDoorController door, Dungeon d) { }
        private void RegisterFireplaceBinding(FireplaceController fp, Dungeon d) { }
        private void BindRatTrapdoor(ResourcefulRatMinesHiddenTrapdoor door) { }
        private void EnsureDemonFaceWaterBinding(DemonFaceController face, Dungeon d) { }

        private static void Check(bool ok, string name) { if (!ok) throw new Exception(name); }
        private static void ClearDiscovery()
        {
            Resources.Calls.Clear();
#if SCENE_REQUEST_CACHE
            Scene.Walks = 0;
#endif
        }
        private static int DiscoveryCount()
        {
#if SCENE_REQUEST_CACHE
            Check(Resources.Calls.Count == 0, "scene cache cannot query globally");
            return Scene.Walks;
#else
            return Resources.Calls.Count;
#endif
        }
        private int TickAt(float t)
        {
            Time.unscaledTime = t; ClearDiscovery(); TickMasteryAndHiddenFloor();
            return DiscoveryCount();
        }
        private static List<Component> Place(RoomHandler room, bool valid)
        {
            var objects = Kinds.Select(t => (Component)Activator.CreateInstance(t)).ToList();
            foreach (var obj in objects) { obj.room = room; obj.gameObject.scene.valid = valid; }
#if SCENE_REQUEST_CACHE
            if (valid) foreach (var obj in objects) obj.gameObject.scene = GameManager.Instance.Dungeon.gameObject.scene;
#endif
            Resources.Loaded.AddRange(objects);
            return objects;
        }
        private int Drop(PeerHandle handle)
        {
            ClearDiscovery(); WakeSellCellBeforePickupDropPrefix(this, handle);
            Check(Resources.Calls.All(t => t == typeof(SellCellController)), "drop searched unrelated kinds");
            return DiscoveryCount();
        }
        public static void RunCacheFixture(bool baseline, bool firstStaggered)
        {
            var p = new EtgMultiplayerPlugin(); var gm = GameManager.Instance; var room = new RoomHandler();
#if SCENE_REQUEST_CACHE
            Instance = p;
#endif
            gm.Dungeon.data.rooms.Add(room);
#if FLOOR_SNAPSHOT
            var otherRoom = new RoomHandler();
            gm.Dungeon.data.rooms.Add(otherRoom);
#endif
            var peer = new Peer { assignedSlot = 2, hasPos = true, room = room, floor = 1 };
            var handle = new PeerHandle(); p.remotePlayers.Add(2, peer); p.peers.Add(handle, peer);
            p.IsClient = true; Check(p.TickAt(0) == 0 && p.Drop(handle) == 0, "client"); p.IsClient = false;
            gm.IsLoadingLevel = true; Check(p.TickAt(0) == 0, "load"); gm.IsLoadingLevel = false;
            gm.IsFoyer = true; Check(p.TickAt(0) == 0, "foyer"); gm.IsFoyer = false;
            p.sessionStarted = false; Check(p.TickAt(0) == 0, "not started"); p.sessionStarted = true;
            p.hosting = false; Check(p.TickAt(0) == 0, "not hosting"); p.hosting = true;
            peer.floor = 2; int idle = p.TickAt(0); peer.floor = 1; peer.down = true; idle += p.TickAt(.5f);
            peer.down = false; peer.hasPos = false; idle += p.TickAt(1f);
            p.remotePlayers.Remove(2); idle += p.TickAt(1.5f); p.remotePlayers.Add(2, peer);
            Check(idle == (baseline ? 36 : 0) && p.entryTicks == (baseline ? 4 : 0) && p.passiveTicks == 4, "idle");
#if !HOT_PATHS
            Check(p.bossTicks == 4 && p.yellowTicks == 4, "boss and yellow ticks run without a living remote");
#endif
            var real = Place(room, true); var prefabs = Place(room, false);
            peer.hasPos = true;
            int coldDrop = p.Drop(handle); Check(coldDrop == 1 && real[3].gameObject.active && !prefabs[3].gameObject.active, "cold sell request");
            real[3].gameObject.active = false;
            float start = 2f;
#if SCENE_REQUEST_CACHE
            Check(p.TickAt(start) == 0, "first peer reuses the snapshot built by the cold drop");
#else
            Check(p.TickAt(start) == 9 && Kinds.All(t => Resources.Calls.Contains(t)), "first peer snapshot");
#endif
            Check(real.All(o => o.gameObject.active == !(o is HellDragZoneController)) && !prefabs.Any(o => o.gameObject.active), "eight asleep wake targets, not prefab or hell zone");
            Check(p.HellInputs.Contains((HellDragZoneController)real[4]), "hell entry input");
            int warmDrop = p.Drop(handle); Check(warmDrop == 0, "warm sell request");

#if FLOOR_SNAPSHOT
            int steadyCalls = 0;
            for (int frame = 1; frame <= 300; frame++) steadyCalls += p.TickAt(start + frame / 60f);
            Check(steadyCalls == 0 && p.TickAt(100f) == 0 && p.entryTicks == 302, "no periodic scan or catch-up; entries still tick");

            var lateSell = new SellCellController { room = otherRoom };
            lateSell.gameObject.scene.valid = true;
#if SCENE_REQUEST_CACHE
            lateSell.gameObject.scene = gm.Dungeon.gameObject.scene;
#endif
            Resources.Loaded.Add(lateSell);
            peer.room = otherRoom;
            Check(p.TickAt(101f) == 0 && !lateSell.gameObject.active, "existing room change only uses cached inputs");
            Check(p.Drop(handle) == 1 && lateSell.gameObject.active && p.Drop(handle) == 0, "same-floor sell miss refreshes only SellCell synchronously");

            p.abbeyRemoteDwell[2] = p.secretStairsRemoteDwell[2] = .4f;
            peer.down = true;
            Check(p.TickAt(102f) == 0 && p.abbeyRemoteDwell[2] == 0 && p.secretStairsRemoteDwell[2] == 0, "idle clears dwell without invalidating discovery");
            peer.down = false;
            Check(p.TickAt(103f) == 0, "rejoin on unchanged floor reuses snapshot");

            var cluster = new RoomHandler();
            gm.Dungeon.data.rooms.Add(cluster);
            var late = Place(cluster, true);
            Resources.Loaded.RemoveRange(0, real.Count);
            peer.room = cluster;
            peer.down = true;
            Check(p.TickAt(104f) == 0, "runtime room change waits for a consumer");
            peer.down = false;
#if SCENE_REQUEST_CACHE
            Check(p.TickAt(105f) == 1
#else
            Check(p.TickAt(105f) == 9 && Resources.Calls.Distinct().Count() == 9
#endif
                && late.All(obj => obj.gameObject.active == !(obj is HellDragZoneController)), "runtime room change refreshes once and wakes late objects");
            Check(p.HellInputs.Contains((HellDragZoneController)late[4]) && !p.HellInputs.Contains((HellDragZoneController)real[4])
                && p.SecretInputs.Contains((SecretFloorInteractableController)late[1]) && p.TickAt(106f) == 0, "new room snapshot replaces prior objects");

            p.hostFloorCounter++; peer.floor++;
#if SCENE_REQUEST_CACHE
            Check(p.TickAt(107f) == 1 && p.TickAt(108f) == 0, "floor change refreshes once even with unchanged room count");
            p.ClearMasteryAndHiddenFloorState();
            Check(p.HellInputs.Length == 0 && p.SecretInputs.Length == 0 && p.Drop(handle) == 1, "clear releases snapshots, cold drop rebuilds floor");
            Check(p.TickAt(109f) == 0 && p.TickAt(110f) == 0, "explicit reset has already been rebuilt by the drop");
            Console.WriteLine("PASS scene discovery: 1 cold, 0 steady/long gap/rejoin, 1 per room-count/floor/reset change; sell cold/hit/miss = 1/0/1");
            var extraScene = new Scene { valid = true };
            GameObject.Rooms = new GameObject { scene = extraScene };
            var extraSell = new SellCellController();
            extraSell.gameObject.scene = extraScene;
            var foreignSell = new SellCellController();
            Resources.Loaded.Add(extraSell);
            Resources.Loaded.Add(foreignSell);
            var cache = new HiddenFloorSceneCache();
            cache.RefreshIfNeeded(gm.Dungeon, 1, 200f, true);
            Check(cache.SellCells.Contains(extraSell) && !cache.SellCells.Contains(foreignSell), "include sleeping additive object but not unrelated scene");
            GameObject.Doors = GameObject.Rooms;
            GameObject.Rooms = gm.Dungeon.gameObject;
            cache.RefreshIfNeeded(gm.Dungeon, 1, 203f, true);
            Check(cache.SellCells.Contains(extraSell), "doors scene fallback");
            int walks = Scene.Walks;
            GameObject.Doors = GameObject.Rooms;
            cache.RefreshIfNeeded(gm.Dungeon, 1, 206f, true);
            Check(Scene.Walks == walks + 1 && !cache.SellCells.Contains(extraSell), "same scene once, retired additive scene gone");
            GameObject.Rooms = GameObject.Doors = null;
#else
            Check(p.TickAt(107f) == 9 && p.TickAt(108f) == 0, "floor change refreshes once even with unchanged room count");
            p.ClearMasteryAndHiddenFloorState();
            Check(p.HellInputs.Length == 0 && p.SecretInputs.Length == 0 && p.Drop(handle) == 1, "clear releases snapshots; cold sell queries only its kind");
            Check(p.TickAt(109f) == 9 && p.TickAt(110f) == 0, "explicit reset refreshes once even on same floor");
            Console.WriteLine("PASS floor discovery: 9 cold, 0 steady/long gap/rejoin, 9 per room-count/floor/reset change; sell cold/hit/miss = 1/0/1");
#endif
#else
            // Steady window from t=start for 5s (300 frames at 60 Hz), full snapshot at start excluded.
#if BASELINE || FIRST_STAGGERED
            double cycle = 0.5;
#else
            double cycle = HiddenFloorSceneCache.CycleSeconds;
#endif
            var prev = Kinds.ToDictionary(t => t, t => start); var maxGap = Kinds.ToDictionary(t => t, t => 0f);
            int total = 0, peak = 0;
            for (int f = 1; f <= 300; f++)
            {
                float t = start + f / 60f; int n = p.TickAt(t); peak = Math.Max(peak, n); total += n;
                foreach (var kind in Resources.Calls) { maxGap[kind] = Math.Max(maxGap[kind], t - prev[kind]); prev[kind] = t; }
            }
            int expectedTotal = (baseline || firstStaggered) ? 90 : 18;
            Check(total == expectedTotal && peak == (baseline ? 9 : 1) && maxGap.Values.All(g => g <= (float)cycle + 1f/60), "60 Hz budget and per-kind coverage");
            Console.WriteLine("idle (4 eligible host ticks)= {0}, first peer=9; steady 5s total={1} peak/tick={2}", idle, total, peak);
            Console.WriteLine("sampled max revisit intervals (s): " + String.Join(", ", Kinds.Select(t => t.Name + "=" + maxGap[t].ToString("F4"))));

            // Add all nine to the SAME sleeping room, then add a native-style runtime room to the floor.
            var late = Place(room, true); var cluster = new RoomHandler(); gm.Dungeon.data.rooms.Add(cluster);
            var clusterSecret = new SecretFloorInteractableController { room = cluster }; clusterSecret.gameObject.scene.valid = true;
            Resources.Loaded.Add(clusterSecret);
            Resources.Loaded.RemoveRange(0, real.Count); // removed instances must disappear from snapshots
            int lateFrames = (baseline || firstStaggered) ? 30 : 150;
            int lateCalls = 0; for (int f = 1; f <= lateFrames; f++) lateCalls += p.TickAt(7f + f/60f);
            float lateEnd = 7f + lateFrames / 60f;
            Check(lateCalls == 9 && late.All(o => o.gameObject.active == !(o is HellDragZoneController)) && !clusterSecret.gameObject.active, "same room late objects");
            Check(p.HellInputs.Contains((HellDragZoneController)late[4]) && !p.HellInputs.Contains((HellDragZoneController)real[4]) && p.SecretInputs.Contains(clusterSecret), "late, removed and cluster entries");
            peer.room = cluster; int onMove = p.TickAt(lateEnd + 0.01f); Check(onMove == 0 && clusterSecret.gameObject.active, "moving peer uses cache each tick");
            int missed = p.TickAt(lateEnd + (float)(cycle * 2.5 / 9.0)); Check(missed == (baseline ? 0 : 2), "two due slots caught up");
            float longGapAt = lateEnd + (float)(cycle * 1.5);
            int longGap = p.TickAt(longGapAt); Check(longGap == 9 && Resources.Calls.Distinct().Count() == 9, "long gap scans once per kind");
            p.abbeyRemoteDwell[2] = p.secretStairsRemoteDwell[2] = .4f; peer.down = true; p.TickAt(longGapAt + 0.01f);
            var sleepingSell = new SellCellController { room = cluster }; sleepingSell.gameObject.scene.valid = true;
            Resources.Loaded.Add(sleepingSell);
            int idleDrop = p.Drop(handle);
            Check(idleDrop == (baseline ? 0 : 1) && sleepingSell.gameObject.active == !baseline, "drop while polling suspended must not use stale cells");
            if (!baseline) Check(p.abbeyRemoteDwell[2] == 0 && p.secretStairsRemoteDwell[2] == 0, "don't carry stopped dwell");
            peer.down = false; int rejoin = p.TickAt(longGapAt + 0.02f); Check(rejoin == (baseline ? 0 : 9), "rejoin before TTL");
            p.hostFloorCounter++; peer.floor++; Check(p.TickAt(longGapAt + 0.03f) == 9, "new floor even before prior TTL");
            Resources.Calls.Clear(); p.ForceScan();
            Check(Resources.Calls.Count == 9 && Resources.Calls.Distinct().Count() == 9, "explicit force");
            p.ClearMasteryAndHiddenFloorState();
            Check(p.HellInputs.Length == 0 && p.SecretInputs.Length == 0 && p.Drop(handle) == 1, "reset releases snapshots, sell falls back");
            Check(p.TickAt(longGapAt + 0.04f) == 9, "reset forces complete rediscovery before TTL");
            Console.WriteLine("late same-room/cluster cycle={0}, move={1}, missed slots={2}, long gap={3}, rejoin={4}, floor/force=9/9; sell cold/warm/idle={5}/{6}/{7}", lateCalls, onMove, missed, longGap, rejoin, coldDrop, warmDrop, idleDrop);
            // B exists but has no scene sell cell when the staggered Sell slot first runs (~cycle/3).
            // Load its sleeping cell shortly after, then move peer into B before Sell is revisited. Drop is synchronous.
            Resources.Loaded.Clear(); gm.Dungeon.data.rooms.Clear();
            var q = new EtgMultiplayerPlugin(); var a = new RoomHandler(); var b = new RoomHandler();
            gm.Dungeon.data.rooms.Add(a); gm.Dungeon.data.rooms.Add(b);
            var buyer = new Peer { assignedSlot = 1, hasPos = true, room = a, floor = 1 };
            q.remotePlayers.Add(1, buyer); q.peers.Add(handle, buyer);
            var other = new SellCellController { room = a }; other.gameObject.scene.valid = true;
            var prefab = new SellCellController { room = b };
            Resources.Loaded.Add(other); Resources.Loaded.Add(prefab);
            int beforeTargetFrames = (baseline || firstStaggered) ? 18 : 90;
            int afterTargetEndFrame = (baseline || firstStaggered) ? 33 : 165;
            for (int f = 0; f < beforeTargetFrames; f++) q.TickAt(f / 60f);
            var target = new SellCellController { room = b }; target.gameObject.scene.valid = true;
            Resources.Loaded.Add(target);
            for (int f = beforeTargetFrames; f <= afterTargetEndFrame; f++) q.TickAt(f / 60f);
            Check(!target.gameObject.active, "late room B is still asleep before the request");
            buyer.room = b;
            int missQueries = q.Drop(handle);
            Check(missQueries == (baseline || firstStaggered ? 0 : 1) && target.gameObject.active == !firstStaggered && !prefab.gameObject.active, "warm cache (room A + invalid B), first drop in late B");
            Console.WriteLine("first drop before cycle revisit: synchronous Sell queries={0}, late B awake={1}", missQueries, target.gameObject.active);
            Check(q.Drop(handle) == 0 && target.gameObject.active == !firstStaggered, "next drop uses the refreshed snapshot");
            Console.WriteLine("PASS " + (baseline ? "baseline" : firstStaggered ? "first staggered (known B miss)" : "previous snapshot") + " CLR discovery proxy");
#endif
        }

#if HOT_PATHS
        public static void RunHotPathsFixture(bool previous, bool remoteSeals)
        {
            var plugin = new EtgMultiplayerPlugin();
            var dungeon = new Dungeon();
            var bossRoom = new RoomHandler { IsSealed = true };
            var otherRoom = new RoomHandler { IsSealed = true };
            var unsealedRoom = new RoomHandler();
            var boss = new AIActor { healthHaver = new HealthHaver { IsBoss = true } };
            var ignoredBoss = new AIActor { healthHaver = new HealthHaver { IsBoss = true }, IgnoreForRoomClear = true };
            bossRoom.Enemies.Add(boss);
            otherRoom.Enemies.Add(new AIActor());
            otherRoom.Enemies.Add(ignoredBoss);
            otherRoom.Enemies.Add(new AIActor { healthHaver = new HealthHaver { IsBoss = true, IsAlive = false } });
            unsealedRoom.Enemies.Add(boss);
            dungeon.data.rooms.AddRange(new[] { bossRoom, otherRoom, unsealedRoom });
            var host = new Peer { hasPos = true, room = bossRoom, damage = 3 };
            var remote = new Peer { hasPos = true, room = otherRoom, armor = 2, deaths = 1 };
            var down = new Peer { hasPos = true, room = bossRoom, down = true };
            plugin.remotePlayers.Add(0, host);
            plugin.remotePlayers.Add(1, remote);
            plugin.remotePlayers.Add(2, down);
            plugin.TickBossFlawlessTracking(dungeon);
            Check(plugin.bossFlawlessRooms.Count == 1 && plugin.bossFlawlessRooms.ContainsKey(bossRoom), "only sealed living RoomClear boss tracks");
            var state = plugin.bossFlawlessRooms[bossRoom];
            Check(state.participated[0] && state.baseDamage[0] == 3 && !state.damaged[0]
                && !state.participated[1] && !state.participated[2], "first tick records only living participants");
            remote.room = bossRoom;
            plugin.TickBossFlawlessTracking(dungeon);
            Check(state.participated[1] && state.baseArmor[1] == 2 && state.baseDeaths[1] == 1 && !state.damaged[1], "later entry records its own baseline");
            host.room = remote.room = otherRoom;
            remote.armor++;
            bossRoom.PlayerHasTakenDamageInThisRoom = true;
            plugin.TickBossFlawlessTracking(dungeon);
            Check(state.damaged[0] && state.damaged[1] && !state.participated[2], "host native damage and remote armor loss after participation persist outside boss room");
            Check(previous ? bossRoom.AllocatingQueries == 3 && otherRoom.AllocatingQueries == 3
                : bossRoom.AllocatingQueries == 0 && bossRoom.ReusedQueries == 3 && otherRoom.ReusedQueries == 3
                && bossRoom.LastScratch == otherRoom.LastScratch && otherRoom.LastScratch.Count == 0,
                "sealed rooms share one two-argument query buffer, released after inspection");
            state.cleared = true;
            down.down = false;
            plugin.TickBossFlawlessTracking(dungeon);
            Check(!state.participated[2], "cleared boss tracking no longer enrolls participants");
            state.cleared = false;

            var yellow = new AIActor { ParentRoom = bossRoom };
            var ready = new AIActor();
            var dead = new AIActor { healthHaver = new HealthHaver { IsAlive = false } };
            plugin.remoteYellowChamberFloor = plugin.hostFloorCounter;
            plugin.remoteYellowChamberCharmed.Add(1, dead);
            plugin.remoteYellowChamberCharmed.Add(2, yellow);
            plugin.remoteYellowChamberCharmed.Add(3, ready);
            plugin.TickRemoteYellowChamberCharmed();
            Check(plugin.remoteYellowChamberCharmed.Count == 1 && plugin.remoteYellowChamberCharmed[2] == yellow
                && !dead.Erased && !yellow.Erased && ready.Erased && ready.behaviorSpeculator.StunnedFor == 1f && ready.knockbackDoer.Immobile,
                "yellow tick removes dead and consumes ready slots without skipping the waiting slot");
            bossRoom.Enemies.Clear();
            plugin.TickRemoteYellowChamberCharmed();
            Check(plugin.remoteYellowChamberCharmed.Count == 0 && yellow.Erased, "yellow waits until ordinary enemies clear");
            var oldFloor = new AIActor();
            plugin.remoteYellowChamberCharmed.Add(2, oldFloor);
            plugin.hostFloorCounter++;
            plugin.TickRemoteYellowChamberCharmed();
            Check(plugin.remoteYellowChamberCharmed.Count == 0 && !oldFloor.Erased, "floor change drops yellow tracking without consume");

            bossRoom.Enemies.Add(boss);
            if (remoteSeals)
            {
                remote.room = unsealedRoom;
                plugin.remoteEntryDoorRevisions[unsealedRoom] = 2;
                plugin.TickBossFlawlessTracking(dungeon);
                Check(!plugin.bossFlawlessRooms.ContainsKey(unsealedRoom), "even remote revision does not start boss tracking");
                plugin.remoteEntryDoorRevisions[unsealedRoom] = 3;
                plugin.TickBossFlawlessTracking(dungeon);
                BossFlawlessRoomState remoteState;
                Check(plugin.bossFlawlessRooms.TryGetValue(unsealedRoom, out remoteState)
                    && remoteState.participated[1] && remoteState.baseArmor[1] == remote.armor && !remoteState.damaged[1],
                    "odd remote seal tracks client-only boss participation");
                remote.armor++;
                plugin.TickBossFlawlessTracking(dungeon);
                Check(remoteState.damaged[1], "damage in client-only boss fight loses mastery eligibility");
                int queries = unsealedRoom.ReusedQueries;
                plugin.remoteEntryDoorRevisions[unsealedRoom] = 4;
                plugin.TickBossFlawlessTracking(dungeon);
                Check(unsealedRoom.ReusedQueries == queries, "even release stops remote-only boss scanning");
                plugin.remoteEntryDoorRevisions[unsealedRoom] = 5;
                Console.WriteLine("PASS odd remote seal tracks mastery damage and even revision releases it");
            }
            plugin.remoteYellowChamberCharmed.Add(1, new AIActor { ParentRoom = bossRoom });
            const int ticks = 4096;
            for (int tick = 0; tick < ticks; tick++)
            {
                plugin.TickBossFlawlessTracking(dungeon);
                plugin.TickRemoteYellowChamberCharmed();
            }
            long start = GC.GetAllocatedBytesForCurrentThread();
            for (int tick = 0; tick < ticks; tick++) plugin.TickBossFlawlessTracking(dungeon);
            long bossBytes = GC.GetAllocatedBytesForCurrentThread() - start;
            start = GC.GetAllocatedBytesForCurrentThread();
            for (int tick = 0; tick < ticks; tick++) plugin.TickRemoteYellowChamberCharmed();
            long yellowBytes = GC.GetAllocatedBytesForCurrentThread() - start;
            Check(previous ? bossBytes > 0 && yellowBytes > 0 : bossBytes == 0 && yellowBytes == 0, "steady Boss and Yellow Chamber allocations match reference or reuse expectations");
            Console.WriteLine("PASS {0} warmed CLR proxy ({1} ticks each): Boss={2} B; Yellow Chamber={3} B", previous ? "previous" : "candidate", ticks, bossBytes, yellowBytes);
        }
#endif
    }
}
