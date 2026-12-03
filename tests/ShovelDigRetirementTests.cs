using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        private bool destroyed;
        public static bool operator ==(Object left, Object right)
        {
            bool leftNull = ReferenceEquals(left, null) || left.destroyed;
            bool rightNull = ReferenceEquals(right, null) || right.destroyed;
            return leftNull || rightNull ? leftNull == rightNull : ReferenceEquals(left, right);
        }
        public static bool operator !=(Object left, Object right) { return !(left == right); }
        public override bool Equals(object other) { return ReferenceEquals(this, other); }
        public override int GetHashCode() { return base.GetHashCode(); }
        public static void Destroy(GameObject instance)
        {
            instance.destroyed = true;
            instance.activeInHierarchy = false;
        }
    }
    public struct Vector2 { }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth)
        { x = horizontal; y = vertical; z = depth; }
        public static Vector3 operator +(Vector3 left, Vector3 right)
        { return new Vector3(left.x + right.x, left.y + right.y, left.z + right.z); }
    }
    public struct Quaternion { public static Quaternion identity { get { return new Quaternion(); } } }
    public class Transform { public Transform parent; }
    public class GameObject : Object
    {
        public readonly Transform transform = new Transform();
        public bool activeInHierarchy = true;
        public int poolReturns;
    }
    public class Renderer { public bool enabled = true; }
}

public class tk2dBaseSprite { public readonly Renderer renderer = new Renderer(); }
public static class BraveTime { public static float DeltaTime = 0.25f; }
public class SpawnManager
{
    public static readonly SpawnManager Instance = new SpawnManager();
    public readonly Transform VFX = new Transform();
    public static readonly List<GameObject> spawned = new List<GameObject>();
    public static int returns;
    public static GameObject SpawnVFX(GameObject prefab, Vector3 position, Quaternion rotation)
    {
        GameObject instance = new GameObject();
        spawned.Add(instance);
        return instance;
    }
    public static bool Despawn(GameObject instance)
    {
        if (!instance.activeInHierarchy) throw new InvalidOperationException("effect returned twice");
        instance.activeInHierarchy = false;
        instance.poolReturns++;
        returns++;
        return true;
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const int MaxPeers = 3;
        private bool sessionStarted = true;
        private uint sessionEpoch = 2;
        private Guid wireSessionId = new Guid("00000000-0000-0000-0000-000000000001");
        private int hostFloorCounter = 4;
        private bool IsClient;
        private int myFloor = 4;
        private sealed class Peer { public int assignedSlot; public uint originBinding; }
        private sealed class RemoteWeaponDescriptor { }
        private sealed class RemoteGunVfxLease { }
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, RemoteGunVisual> remoteGunVisuals = new Dictionary<int, RemoteGunVisual>();
        private readonly Dictionary<int, object> remoteGunOperations = new Dictionary<int, object>();
        private readonly Dictionary<int, RemoteGunVfxLease> remoteGunVfxLeases = new Dictionary<int, RemoteGunVfxLease>();
        private Action<int> remoteGunVfxRetire;
        private long remoteGunOperationResets, remoteGunVisualsDisposed, gunVfxRetired;
        private long reloadSceneDropped, reloadSceneLogs, reloadSceneSpawned, reloadSceneRetired;
        private readonly List<string> fixtureErrors = new List<string>();
        private static int cases, failures, errors;
        private static EtgMultiplayerPlugin current;

        private void RetireRemoteCharge(int slot, string reason) { }
        private void RetireRemoteGunPresentation(int slot, string reason) { }
        private void RetireRemoteGunChildPresentation(int slot) { }
        private void RetireRemoteLifeOrb(int slot) { }
        private void RetireGunVfxLease(RemoteGunVfxLease lease)
        { throw new InvalidOperationException("fixture has no muzzle leases"); }
        private void LogBoth(string message) { fixtureErrors.Add(message); }
        private void LogReloadScene(string side, int slot, int gunId, string kind, string anchor, GameObject prefab) { }
        private bool ResolveReloadSceneAnchor(int slot, ushort gunId, ReloadSceneSnapshot snapshot,
            GameObject ghost, out Vector3 position, out Quaternion rotation, out Vector3 scale, out string kind)
        {
            position = snapshot.position;
            rotation = snapshot.rotation;
            scale = snapshot.scale;
            kind = "fixture-snapshot";
            return snapshot.valid && ghost != null;
        }

        private sealed class AssertionFailure : Exception
        {
            public AssertionFailure(string message) : base(message) { }
        }
        private static void Require(bool condition, string message)
        { if (!condition) throw new AssertionFailure(message); }
        private static void Check(string name, Action action)
        {
            cases++;
            Exception failure = null;
            try { action(); }
            catch (Exception exception) { failure = exception; }
            if (current != null && current.fixtureErrors.Count != 0)
            {
                errors++;
                Console.WriteLine("ERROR " + name + " | " + string.Join(" | ", current.fixtureErrors.ToArray()));
            }
            else if (failure is AssertionFailure)
            {
                failures++;
                Console.WriteLine("FAIL " + name + " | " + failure.Message);
            }
            else if (failure != null)
            {
                errors++;
                Console.WriteLine("ERROR " + name + " | " + failure);
            }
            else Console.WriteLine("PASS " + name);
        }
        private static EtgMultiplayerPlugin Fresh()
        {
            SpawnManager.spawned.Clear();
            SpawnManager.returns = 0;
            BraveTime.DeltaTime = 0.25f;
            current = new EtgMultiplayerPlugin();
            current.remotePlayers.Add(1, new Peer { assignedSlot = 1, originBinding = 9 });
            current.remoteGunVisuals.Add(1, new RemoteGunVisual {
                go = new GameObject(), body = new GameObject(), sprite = new tk2dBaseSprite(), gunId = 550 });
            current.remoteGunVfxRetire = current.RetireRemoteGunVfx;
            return current;
        }
        private IEnumerator NewDig()
        {
            return ReplayRemoteReloadSceneDigRoutine(1, 550, new GameObject(),
                new ReloadSceneSnapshot { valid = true, position = new Vector3(2f, 3f, 0f) },
                remoteGunVisuals[1].body);
        }
        private IEnumerator SpawnDig(out RemoteReloadSceneEntry entry)
        {
            int before = SpawnManager.spawned.Count;
            IEnumerator routine = NewDig();
            for (int frame = 0; frame < 3; frame++)
                Require(routine.MoveNext() && SpawnManager.spawned.Count == before, "dig skipped the native delay");
            Require(routine.MoveNext() && SpawnManager.spawned.Count == before + 1, "dig did not reach its persistent wait");
            List<RemoteReloadSceneEntry> entries = remoteReloadScenes[1];
            entry = entries[entries.Count - 1];
            Require(entry.holder == SpawnManager.spawned[before] && entry.pooled && !entry.placed,
                "dig did not register its actual spawned holder");
            return routine;
        }

        public static int Run()
        {
            Check("switch-retirement-ends-iterator", delegate {
                EtgMultiplayerPlugin plugin = Fresh();
                RemoteReloadSceneEntry entry;
                IEnumerator routine = plugin.SpawnDig(out entry);
                GameObject instance = entry.holder;
                plugin.DisposeRemoteGunVisual(1, "switch");
                Require(entry.holder == null && instance != null && !instance.activeInHierarchy
                    && instance.poolReturns == 1 && plugin.remoteReloadScenes[1].Count == 0,
                    "switch did not retire the tracked entry while preserving the pooled instance");
                Require(!routine.MoveNext(), "retired switch iterator still yielded");
                Require(!routine.MoveNext() && instance.poolReturns == 1 && plugin.reloadSceneRetired == 1,
                    "switch iterator tail repeated retirement");
            });
            Check("capacity-retirement-ends-iterator", delegate {
                EtgMultiplayerPlugin plugin = Fresh();
                RemoteReloadSceneEntry first;
                IEnumerator oldest = plugin.SpawnDig(out first);
                GameObject instance = first.holder;
                List<IEnumerator> retained = new List<IEnumerator>();
                for (int index = 0; index < RemoteReloadSceneCapacity; index++)
                {
                    RemoteReloadSceneEntry entry;
                    retained.Add(plugin.SpawnDig(out entry));
                }
                Require(first.holder == null && instance != null && instance.poolReturns == 1
                    && plugin.remoteReloadScenes[1].Count == RemoteReloadSceneCapacity,
                    "capacity did not retire only the oldest tracked entry");
                Require(!oldest.MoveNext(), "capacity-retired iterator still yielded");
                foreach (IEnumerator routine in retained)
                    Require(routine.MoveNext(), "capacity stopped a retained iterator");
                plugin.DisposeRemoteGunVisual(1, "switch");
                foreach (IEnumerator routine in retained)
                    Require(!routine.MoveNext(), "switch left a retained iterator running");
                Require(SpawnManager.returns == RemoteReloadSceneCapacity + 1
                    && plugin.reloadSceneRetired == RemoteReloadSceneCapacity + 1,
                    "capacity or tail repeated a pool return");
            });
            Check("live-holder-keeps-waiting", delegate {
                EtgMultiplayerPlugin plugin = Fresh();
                RemoteReloadSceneEntry entry;
                IEnumerator routine = plugin.SpawnDig(out entry);
                for (int frame = 0; frame < 8; frame++) Require(routine.MoveNext(), "live dig ended early");
                Require(entry.holder != null && entry.holder.activeInHierarchy && SpawnManager.returns == 0
                    && plugin.remoteReloadScenes[1].Count == 1, "live wait changed the tracked effect");
                plugin.sessionStarted = false;
                Require(!routine.MoveNext() && SpawnManager.returns == 1, "session end failed to clean a live wait");
            });
            Check("destroyed-instance-removes-entry", delegate {
                EtgMultiplayerPlugin plugin = Fresh();
                RemoteReloadSceneEntry entry;
                IEnumerator routine = plugin.SpawnDig(out entry);
                GameObject instance = entry.holder;
                UnityEngine.Object.Destroy(instance);
                Require(!ReferenceEquals(instance, null) && instance == null && entry.holder == null,
                    "fixture did not model Unity destroyed-object equality");
                Require(!routine.MoveNext() && plugin.remoteReloadScenes[1].Count == 0,
                    "destroyed holder left its iterator or entry alive");
                Require(SpawnManager.returns == 0 && plugin.reloadSceneRetired == 0,
                    "destroyed holder was returned to the pool");
            });
            Check("identity-invalidation-retires-live-holder", delegate {
                for (int mode = 0; mode < 6; mode++)
                {
                    EtgMultiplayerPlugin plugin = Fresh();
                    RemoteReloadSceneEntry entry;
                    IEnumerator routine = plugin.SpawnDig(out entry);
                    GameObject instance = entry.holder;
                    if (mode == 0) plugin.sessionStarted = false;
                    if (mode == 1) plugin.sessionEpoch++;
                    if (mode == 2) plugin.wireSessionId = new Guid("00000000-0000-0000-0000-000000000002");
                    if (mode == 3) plugin.hostFloorCounter++;
                    if (mode == 4) plugin.remotePlayers[1].originBinding++;
                    if (mode == 5) plugin.remotePlayers.Remove(1);
                    Require(!routine.MoveNext() && entry.holder == null && instance.poolReturns == 1
                        && plugin.remoteReloadScenes[1].Count == 0, "identity invalidation failed to retire once");
                    Require(!routine.MoveNext() && plugin.reloadSceneRetired == 1, "completed invalidation repeated cleanup");
                }
            });
            Check("invalidated-delay-never-spawns", delegate {
                EtgMultiplayerPlugin plugin = Fresh();
                IEnumerator routine = plugin.NewDig();
                Require(routine.MoveNext(), "delay did not begin");
                plugin.sessionEpoch++;
                Require(!routine.MoveNext() && SpawnManager.spawned.Count == 0
                    && plugin.remoteReloadScenes.Count == 0 && plugin.reloadSceneDropped == 1,
                    "invalidated delay created a hole");
            });
            Check("switch-during-delay-preserves-scheduled-spawn", delegate {
                EtgMultiplayerPlugin plugin = Fresh();
                IEnumerator routine = plugin.NewDig();
                Require(routine.MoveNext(), "delay did not begin");
                plugin.DisposeRemoteGunVisual(1, "switch");
                Require(routine.MoveNext() && routine.MoveNext() && SpawnManager.spawned.Count == 0,
                    "switch changed the remaining native delay");
                Require(routine.MoveNext() && SpawnManager.spawned.Count == 1
                    && plugin.remoteReloadScenes[1].Count == 1, "switch cancelled an already scheduled dig");
                plugin.hostFloorCounter++;
                Require(!routine.MoveNext() && SpawnManager.returns == 1,
                    "scheduled dig failed normal floor cleanup");
            });
            Console.WriteLine("SHOVEL_DIG_RETIREMENT cases=" + cases + " failures=" + failures
                + " errors=" + errors + " native=false");
            return errors != 0 ? 2 : failures != 0 ? 1 : 0;
        }
    }
}

public static class ShovelDigRetirementTests
{
    public static int Main() { return EtgMultiplayer.EtgMultiplayerPlugin.Run(); }
}
