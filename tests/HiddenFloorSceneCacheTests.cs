// CLR proxy only: discoveries take a snapshot of a synthetic loaded object set, including
// inactive components and prefab assets. The adapter records calls, not CPU time or allocations.
namespace UnityEngine
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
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
namespace EtgMultiplayer
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using UnityEngine;
    internal class Scene { public bool valid; public bool IsValid() { return valid; } }
    internal class GameObject { public Scene scene = new Scene(); public bool active; }
    internal class Transform { public Component owner; }
    internal class Component
    {
        public GameObject gameObject = new GameObject();
        public Transform transform = new Transform();
        public RoomHandler room;
        public Component() { transform.owner = this; }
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
    internal class PrototypeDungeonRoom { public enum RoomCategory { SPECIAL } }
    internal class Area { public PrototypeDungeonRoom.RoomCategory PrototypeRoomCategory { get; set; } public string PrototypeRoomName { get; set; } }
    internal class RoomHandler { public Area area = new Area(); public Transform hierarchyParent { get; set; } }
    internal class Data { public List<RoomHandler> rooms = new List<RoomHandler>(); }
    internal class Dungeon { public Data data = new Data(); }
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
        private class Peer { public bool hasPos, down; public int floor, assignedSlot; public RoomHandler room; }
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private int hostFloorCounter = 1;
        private bool hosting = true, sessionStarted = true, IsClient;
        private readonly float[] abbeyRemoteDwell = new float[MaxPeers + 1], secretStairsRemoteDwell = new float[MaxPeers + 1];
        private int bossTicks, entryTicks, yellowTicks, passiveTicks;
        private readonly List<int> localMasteryCreditedFloors = new List<int>(), localForgeClearCreditedFloors = new List<int>(), fireplaceExtinguishRequestAt = new List<int>(), clientChestFuseTimedOut = new List<int>(), gungeonEggRequestAt = new List<int>();
        private void ClearMasteryTemplates() { }
#if BASELINE || FIRST_STAGGERED
        private HellDragZoneController[] HellInputs { get { return cachedHellDragZones; } }
        private SecretFloorInteractableController[] SecretInputs { get { return cachedSecretInteractables; } }
        private void ForceScan() { RefreshHiddenFloorCacheIfNeeded(true); }
#else
        private HellDragZoneController[] HellInputs { get { return hiddenFloorCache.HellDragZones; } }
        private SecretFloorInteractableController[] SecretInputs { get { return hiddenFloorCache.SecretInteractables; } }
        private void ForceScan() { hiddenFloorCache.RefreshIfNeeded(hostFloorCounter, true); }
#endif
        private bool IsSlotDownOrDeadForMastery(int slot) { return remotePlayers[slot].down; }
        private static RoomHandler RemoteRoomAt(Peer peer, Dungeon dungeon) { return peer.hasPos ? peer.room : null; }
        private static RoomHandler ResolveHiddenFloorRoom(Component obj, Dungeon dungeon) { return obj.room; }
        private void TickBossFlawlessTracking(Dungeon d) { bossTicks++; }
        private void TickRemoteHiddenFloorEntries(GameManager gm, Dungeon d) { entryTicks++; }
        private void TickRemoteYellowChamberCharmed() { yellowTicks++; }
        private void ReconcileRemoteGlobalStatPassivesOnHost() { passiveTicks++; }
        private void WakeHiddenFloorRoom(RoomHandler room, Transform target) { target.owner.gameObject.active = true; }
        private void RegisterCrestDoor(CrestDoorController door, Dungeon d) { }
        private void RegisterFireplaceBinding(FireplaceController fp, Dungeon d) { }
        private void BindRatTrapdoor(ResourcefulRatMinesHiddenTrapdoor door) { }
        private void EnsureDemonFaceWaterBinding(DemonFaceController face, Dungeon d) { }

        private static void Check(bool ok, string name) { if (!ok) throw new Exception(name); }
        private int TickAt(float t)
        {
            Time.unscaledTime = t; Resources.Calls.Clear(); TickMasteryAndHiddenFloor();
            return Resources.Calls.Count;
        }
        private static List<Component> Place(RoomHandler room, bool valid)
        {
            var objects = Kinds.Select(t => (Component)Activator.CreateInstance(t)).ToList();
            foreach (var obj in objects) { obj.room = room; obj.gameObject.scene.valid = valid; }
            Resources.Loaded.AddRange(objects);
            return objects;
        }
        private int Drop(PeerHandle handle)
        {
            Resources.Calls.Clear(); WakeSellCellBeforePickupDropPrefix(this, handle);
            Check(Resources.Calls.All(t => t == typeof(SellCellController)), "drop searched unrelated kinds");
            return Resources.Calls.Count;
        }
        public static void RunCacheFixture(bool baseline, bool firstStaggered)
        {
            var p = new EtgMultiplayerPlugin(); var gm = GameManager.Instance; var room = new RoomHandler();
            gm.Dungeon.data.rooms.Add(room);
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
            Check(idle == (baseline ? 36 : 0) && p.bossTicks == 4 && p.yellowTicks == 4 && p.passiveTicks == 4, "idle");
            var real = Place(room, true); var prefabs = Place(room, false);
            peer.hasPos = true;
            int coldDrop = p.Drop(handle); Check(coldDrop == 1 && real[3].gameObject.active && !prefabs[3].gameObject.active, "cold sell request");
            real[3].gameObject.active = false;
            float start = 2f;
            Check(p.TickAt(start) == 9 && Kinds.All(t => Resources.Calls.Contains(t)), "first peer snapshot");
            Check(real.All(o => o.gameObject.active == !(o is HellDragZoneController)) && !prefabs.Any(o => o.gameObject.active), "eight asleep wake targets, not prefab or hell zone");
            Check(p.HellInputs.Contains((HellDragZoneController)real[4]), "hell entry input");
            int warmDrop = p.Drop(handle); Check(warmDrop == 0, "warm sell request");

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
            Console.WriteLine("PASS " + (baseline ? "baseline" : firstStaggered ? "first staggered (known B miss)" : "candidate") + " CLR proxy: no Unity CPU, GC or frame-time measurement");
        }
    }
}
