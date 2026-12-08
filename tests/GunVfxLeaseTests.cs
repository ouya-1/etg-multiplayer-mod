using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2 { }
    public struct Vector3 { public static Vector3 zero { get { return new Vector3(); } } }
    public struct Quaternion { public static Quaternion identity { get { return new Quaternion(); } } }
    public class Transform
    {
        public GameObject gameObject;
        public Transform parent;
    }
    public class Renderer { public bool enabled = true; }
    public class GameObject
    {
        public readonly string name;
        public readonly Transform transform;
        public bool activeInHierarchy = true;
        public int returns;
        public int despawnMessages;
        public Action<GameObject> onDespawn;
        public GameObject(string name)
        {
            this.name = name;
            transform = new Transform { gameObject = this };
        }
    }
    public static class Object
    {
        public static void Destroy(GameObject value) { value.activeInHierarchy = false; }
    }
}

public class tk2dBaseSprite { public readonly Renderer renderer = new Renderer(); }
public class Gun { }
public class PlayerController { }
public class SpawnObjectOnReloadPressed
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void DoSpawn(PlayerController player, float delay) { }
}
public class ShovelGunModifier
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void HandleDig(Gun gun) { }
}
public class VFXObject { public GameObject effect; }
public class VFXComplex
{
    public delegate GameObject SpawnMethod(GameObject prefab, Vector3 position, Quaternion rotation, bool ignoresPools);
    public VFXObject[] effects;
}
public class VFXPool
{
    public VFXComplex[] effects;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void SpawnAtPosition(Vector3 position, float angle, Transform parent, Vector2? normal,
        Vector2? velocity, float? height, bool keepReferences, VFXComplex.SpawnMethod spawn,
        tk2dBaseSprite spriteParent, bool ignoresPools) { }
}

namespace PathologicalGames
{
    public class PrefabPool
    {
        public readonly List<Transform> spawned = new List<Transform>();
        public readonly List<Transform> despawned = new List<Transform>();
        public readonly GameObject prefab;
        public bool limitFIFO;
        public int limitAmount = 1;
        public int returnCalls;
        private int created;

        public PrefabPool(GameObject prefab) { this.prefab = prefab; }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public Transform SpawnInstance(Vector3 position, Quaternion rotation)
        {
            if (limitFIFO && spawned.Count >= limitAmount) DespawnInstance(spawned[0]);
            Transform instance;
            if (despawned.Count > 0)
            {
                instance = despawned[0];
                despawned.RemoveAt(0);
            }
            else instance = new GameObject(prefab.name + "-" + ++created).transform;
            spawned.Add(instance);
            instance.gameObject.activeInHierarchy = true;
            return instance;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal bool DespawnInstance(Transform xform) { return DespawnInstance(xform, true); }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal bool DespawnInstance(Transform xform, bool sendEventMessage)
        {
            returnCalls++;
            if (!spawned.Remove(xform)) throw new InvalidOperationException("pool returned an inactive object");
            despawned.Add(xform);
            GameObject instance = xform.gameObject;
            if (sendEventMessage)
            {
                instance.despawnMessages++;
                if (instance.onDespawn != null) instance.onDespawn(instance);
            }
            instance.returns++;
            instance.activeInHierarchy = false;
            return true;
        }
    }

    public class SpawnPool
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void Despawn(Transform instance, PrefabPool pool) { pool.DespawnInstance(instance); }
    }
}

public class SpawnManager
{
    public static readonly SpawnManager Instance = new SpawnManager();
    public readonly Transform VFX = new GameObject("native-vfx-root").transform;
    public static readonly Dictionary<GameObject, PathologicalGames.PrefabPool> pools =
        new Dictionary<GameObject, PathologicalGames.PrefabPool>();
    public static readonly Dictionary<GameObject, PathologicalGames.PrefabPool> origins =
        new Dictionary<GameObject, PathologicalGames.PrefabPool>();
    public static readonly PathologicalGames.SpawnPool manager = new PathologicalGames.SpawnPool();
    public static int wrapperReturns;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static GameObject SpawnVFX(GameObject prefab, Vector3 position, Quaternion rotation, bool ignoresPools)
    {
        GameObject instance;
        if (ignoresPools) instance = new GameObject(prefab.name + "-unpooled");
        else
        {
            PathologicalGames.PrefabPool pool;
            if (!pools.TryGetValue(prefab, out pool))
            {
                pool = new PathologicalGames.PrefabPool(prefab);
                pools.Add(prefab, pool);
            }
            instance = pool.SpawnInstance(position, rotation).gameObject;
            origins[instance] = pool;
        }
        instance.transform.parent = Instance.VFX;
        return instance;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool Despawn(GameObject instance)
    {
        wrapperReturns++;
        PathologicalGames.PrefabPool pool;
        if (origins.TryGetValue(instance, out pool))
        {
            if (pool.despawned.Contains(instance.transform)) return true;
            if (pool.spawned.Contains(instance.transform))
            {
                manager.Despawn(instance.transform, pool);
                return true;
            }
        }
        UnityEngine.Object.Destroy(instance);
        return false;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool Despawn(GameObject instance, PathologicalGames.PrefabPool pool)
    {
        wrapperReturns++;
        if (pool == null) origins.TryGetValue(instance, out pool);
        if (pool != null)
        {
            if (pool.despawned.Contains(instance.transform)) return true;
            if (pool.spawned.Contains(instance.transform))
            {
                manager.Despawn(instance.transform, pool);
                return true;
            }
        }
        UnityEngine.Object.Destroy(instance);
        return false;
    }
}

public class SpriteAnimatorKiller
{
    public GameObject gameObject;
    public void FinishDeath() { SpawnManager.Despawn(gameObject); }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static EtgMultiplayerPlugin Instance;
        private readonly List<string> fixtureErrors = new List<string>();
        private readonly Dictionary<int, RemoteGunVisual> remoteGunVisuals = new Dictionary<int, RemoteGunVisual>();
        private readonly Dictionary<int, RemoteGunVisual> remoteSecondaryGunVisuals = new Dictionary<int, RemoteGunVisual>();
        private readonly Dictionary<int, object> remoteSecondarySamples = new Dictionary<int, object>();
        private readonly Dictionary<int, object> remoteGunOperations = new Dictionary<int, object>();
        private readonly Dictionary<int, object> remoteGunDescriptors = new Dictionary<int, object>();
        private readonly Dictionary<int, object> remoteWeaponDescriptorHeads = new Dictionary<int, object>();
        private readonly Dictionary<int, float> remoteGunLogAt = new Dictionary<int, float>();
        private long remoteGunOperationResets, remoteGunVisualsDisposed, gunVfxOverCap, gunVfxRetired;
        private Action<int> remoteGunVfxReplay, remoteGunVfxRetire;
        private bool sessionStarted;
        private sealed class RemoteWeaponDescriptor { }
        private static int cases, failures, errors;

        private void LogBoth(string text) { fixtureErrors.Add(text); }
        private void RetireRemoteCharge(int slot, string reason) { }
        private void RetireRemoteGunPresentation(int slot, string reason) { }
        private void RetireAllRemoteGunPresentations(string reason) { }
        private void RetireAllRemoteCharges(string reason) { }
        private void InvalidateGunVisualResources() { }
        private void ClearLocalGunVfxQueues() { }
        private void DisposeRemoteSecondaryGunVisual(int slot, string reason) { remoteSecondaryGunVisuals.Remove(slot); }
        private void RetireRemoteGunChildPresentation(int slot) { }
        private void RetireRemoteReloadSceneTransient(int slot) { }
        private void RetireRemoteLifeOrb(int slot) { }
        private void ReplayRemoteGunVfx(int slot) { }
        private static void CaptureGunPoolCall(VFXPool __instance) { }
        private static void CaptureReloadSceneDoSpawn() { }
        private static void CaptureReloadSceneDig() { }

        private sealed class LeaseAssertion : Exception
        {
            internal LeaseAssertion(string message) : base(message) { }
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new LeaseAssertion(message);
        }

        private static EtgMultiplayerPlugin Fresh()
        {
            SpawnManager.pools.Clear();
            SpawnManager.origins.Clear();
            SpawnManager.wrapperReturns = 0;
            Instance = new EtgMultiplayerPlugin { sessionStarted = true };
            Instance.remoteGunVfxRetire = Instance.RetireRemoteGunVfx;
            return Instance;
        }

        private RemoteGunVfxLease Lease(int slot)
        {
            RemoteGunVisual visual;
            if (!remoteGunVisuals.TryGetValue(slot, out visual))
            {
                visual = new RemoteGunVisual {
                    go = new GameObject("remote-gun-" + slot), body = new GameObject("ghost-" + slot),
                    sprite = new tk2dBaseSprite()
                };
                remoteGunVisuals.Add(slot, visual);
            }
            return RemoteGunVfxLeaseFor(slot, visual.go);
        }

        private GameObject Spawn(int slot, GameObject prefab, bool unpooled = false)
        {
            Lease(slot);
            gunVfxSpawnScope = new GunVfxSpawnScope {
                slot = slot, pool = new VFXPool { effects = new[] {
                    new VFXComplex { effects = new[] { new VFXObject { effect = prefab } } } } }
            };
            try { return SpawnManager.SpawnVFX(prefab, Vector3.zero, Quaternion.identity, unpooled); }
            finally { gunVfxSpawnScope = null; }
        }

        private static GameObject NativeSpawn(GameObject prefab)
        {
            return SpawnManager.SpawnVFX(prefab, Vector3.zero, Quaternion.identity, false);
        }

        private static void Check(string name, Action action)
        {
            cases++;
            Exception failure = null;
            try { action(); }
            catch (Exception exception) { failure = exception; }
            if (Instance != null && Instance.fixtureErrors.Count > 0)
            {
                errors++;
                Console.WriteLine("ERROR " + name + " product-log | " + string.Join(" | ", Instance.fixtureErrors.ToArray()));
            }
            else if (failure is LeaseAssertion)
            {
                failures++;
                Console.WriteLine("FAIL " + name + " | " + failure.Message);
            }
            else if (failure != null)
            {
                errors++;
                Console.WriteLine("ERROR " + name + " exception | " + failure);
            }
            else Console.WriteLine("PASS " + name);
        }

        public static int Run()
        {
            try
            {
                EtgMultiplayerPlugin installed = Fresh();
                installed.InstallGunPresentationHooks(new Harmony("etgm.gun-vfx-lease.offline"));
                if (installed.fixtureErrors.Count != 0)
                    throw new InvalidOperationException(string.Join(" | ", installed.fixtureErrors.ToArray()));
            }
            catch (Exception exception)
            {
                Console.WriteLine("ERROR hook-install | " + exception);
                return 2;
            }

            Check("manager-return-ends-membership", delegate {
                EtgMultiplayerPlugin plugin = Fresh();
                GameObject effect = plugin.Spawn(1, new GameObject("muzzle"));
                RemoteGunVfxLease lease = plugin.Lease(1);
                Require(lease.spawned.Count == 1, "real spawn postfix did not capture the effect");
                bool releasedBeforeBroadcast = false;
                effect.onDespawn = delegate(GameObject instance) {
                    releasedBeforeBroadcast = !lease.spawned.Contains(instance) && instance.activeInHierarchy;
                };
                new SpriteAnimatorKiller { gameObject = effect }.FinishDeath();
                Require(effect.returns == 1 && effect.despawnMessages == 1 && !effect.activeInHierarchy,
                    "modeled native return did not finish");
                Require(releasedBeforeBroadcast && lease.spawned.Count == 0,
                    "return broadcast still saw the old lease");
            });
            Check("manager-reborrow-other-slot", delegate {
                EtgMultiplayerPlugin plugin = Fresh();
                GameObject prefab = new GameObject("muzzle");
                GameObject first = plugin.Spawn(1, prefab);
                GameObject stillOwned = plugin.Spawn(1, prefab);
                new SpriteAnimatorKiller { gameObject = first }.FinishDeath();
                GameObject second = plugin.Spawn(2, prefab);
                Require(ReferenceEquals(first, second), "second slot did not borrow the same instance");
                plugin.DisposeRemoteGunVisual(1, "switch");
                Require(second.activeInHierarchy && second.returns == 1, "old slot retired the new slot effect");
                Require(!stillOwned.activeInHierarchy && stillOwned.returns == 1,
                    "old slot left its own live effect behind");
                plugin.DisposeRemoteGunVisual(2, "switch");
                Require(second.returns == 2, "new slot lost its retirement ownership");
            });
            Check("explicit-pool-reborrow", delegate {
                EtgMultiplayerPlugin plugin = Fresh();
                GameObject prefab = new GameObject("muzzle");
                GameObject first = plugin.Spawn(1, prefab);
                SpawnManager.Despawn(first, SpawnManager.pools[prefab]);
                GameObject second = plugin.Spawn(2, prefab);
                Require(ReferenceEquals(first, second), "explicit pool did not reuse the instance");
                plugin.DisposeRemoteGunVisual(1, "switch");
                Require(second.activeInHierarchy && second.returns == 1, "explicit-pool return kept old ownership");
            });
            Check("direct-pool-reborrow", delegate {
                EtgMultiplayerPlugin plugin = Fresh();
                GameObject prefab = new GameObject("muzzle");
                GameObject first = plugin.Spawn(1, prefab);
                SpawnManager.manager.Despawn(first.transform, SpawnManager.pools[prefab]);
                Require(SpawnManager.wrapperReturns == 0, "direct pool went through the wrapper");
                GameObject second = plugin.Spawn(2, prefab);
                Require(ReferenceEquals(first, second), "direct pool did not reuse the instance");
                plugin.DisposeRemoteGunVisual(1, "switch");
                Require(second.activeInHierarchy && second.returns == 1, "direct-pool return kept old ownership");
            });
            Check("fifo-reborrow", delegate {
                EtgMultiplayerPlugin plugin = Fresh();
                GameObject prefab = new GameObject("muzzle");
                GameObject first = plugin.Spawn(1, prefab);
                SpawnManager.pools[prefab].limitFIFO = true;
                GameObject second = plugin.Spawn(2, prefab);
                Require(ReferenceEquals(first, second) && first.returns == 1 && SpawnManager.wrapperReturns == 0,
                    "FIFO did not retire and reborrow through the internal pool");
                plugin.DisposeRemoteGunVisual(1, "switch");
                Require(second.activeInHierarchy && second.returns == 1, "FIFO reuse kept old ownership");
            });
            Check("native-unowned-reborrow", delegate {
                EtgMultiplayerPlugin plugin = Fresh();
                GameObject prefab = new GameObject("muzzle");
                GameObject first = plugin.Spawn(1, prefab);
                SpawnManager.Despawn(first);
                GameObject native = NativeSpawn(prefab);
                Require(ReferenceEquals(first, native), "native consumer did not borrow the same instance");
                plugin.sessionStarted = false;
                plugin.DisposeAllRemoteGunVisuals("session-clear");
                Require(native.activeInHierarchy && native.returns == 1, "session clear retired the native consumer effect");
            });
            Check("same-slot-reborrow", delegate {
                EtgMultiplayerPlugin plugin = Fresh();
                GameObject prefab = new GameObject("muzzle");
                GameObject first = plugin.Spawn(1, prefab);
                SpawnManager.Despawn(first);
                GameObject second = plugin.Spawn(1, prefab);
                Require(ReferenceEquals(first, second), "same slot did not reuse the instance");
                Require(plugin.Lease(1).spawned.Count == 1, "same-slot reborrow duplicated membership");
                plugin.DisposeRemoteGunVisual(1, "switch");
                Require(second.returns == 2 && !second.activeInHierarchy, "same-slot retirement did not finish");
            });
            Check("unpooled-return-ends-membership", delegate {
                EtgMultiplayerPlugin plugin = Fresh();
                GameObject effect = plugin.Spawn(1, new GameObject("unpooled"), true);
                RemoteGunVfxLease lease = plugin.Lease(1);
                Require(lease.spawned.Count == 1 && !SpawnManager.origins.ContainsKey(effect), "unpooled setup failed");
                Require(!SpawnManager.Despawn(effect) && !effect.activeInHierarchy, "unpooled destruction changed");
                Require(lease.spawned.Count == 0, "unpooled return kept old membership");
            });
            Check("live-retirement-control", delegate {
                EtgMultiplayerPlugin plugin = Fresh();
                GameObject prefab = new GameObject("muzzle");
                GameObject[] effects = { plugin.Spawn(1, prefab), plugin.Spawn(1, prefab), plugin.Spawn(1, prefab) };
                plugin.DisposeRemoteGunVisual(1, "switch");
                foreach (GameObject effect in effects)
                    Require(!effect.activeInHierarchy && effect.returns == 1, "live retirement skipped or repeated an effect");
                Require(plugin.remoteGunVfxLeases.Count == 0 && plugin.gunVfxRetired == 3, "live lease did not retire");
            });
            Check("capacity-eviction-control", delegate {
                EtgMultiplayerPlugin plugin = Fresh();
                GameObject prefab = new GameObject("muzzle");
                List<GameObject> effects = new List<GameObject>();
                for (int index = 0; index <= GunVfxLeaseCapacity; index++) effects.Add(plugin.Spawn(1, prefab));
                Require(!effects[0].activeInHierarchy && effects[0].returns == 1, "capacity did not retire the oldest effect");
                Require(plugin.Lease(1).spawned.Count == GunVfxLeaseCapacity && plugin.gunVfxOverCap == 1,
                    "capacity removed an extra membership during callback");
                for (int index = 1; index < effects.Count; index++)
                    Require(effects[index].activeInHierarchy, "capacity retired a retained effect");
                plugin.DisposeRemoteGunVisual(1, "switch");
                foreach (GameObject effect in effects)
                    Require(effect.returns == 1 && !effect.activeInHierarchy, "capacity teardown skipped or repeated an effect");
            });
            Check("session-clear-control", delegate {
                EtgMultiplayerPlugin plugin = Fresh();
                GameObject prefab = new GameObject("muzzle");
                GameObject first = plugin.Spawn(1, prefab);
                GameObject second = plugin.Spawn(2, prefab);
                GameObject native = NativeSpawn(prefab);
                plugin.sessionStarted = false;
                plugin.DisposeAllRemoteGunVisuals("session-clear");
                Require(!first.activeInHierarchy && !second.activeInHierarchy && first.returns == 1 && second.returns == 1,
                    "session clear did not retire both owned effects");
                Require(native.activeInHierarchy && native.returns == 0 && plugin.remoteGunVfxLeases.Count == 0,
                    "session clear changed an unowned effect or retained a lease");
            });
            Check("unowned-return-control", delegate {
                EtgMultiplayerPlugin plugin = Fresh();
                GameObject prefab = new GameObject("muzzle");
                GameObject owned = plugin.Spawn(1, prefab);
                GameObject native = NativeSpawn(prefab);
                SpawnManager.Despawn(native);
                native = NativeSpawn(prefab);
                SpawnManager.Despawn(native, SpawnManager.pools[prefab]);
                native = NativeSpawn(prefab);
                SpawnManager.manager.Despawn(native.transform, SpawnManager.pools[prefab]);
                Require(native.returns == 3 && !native.activeInHierarchy, "unowned pool return was blocked");
                Require(owned.activeInHierarchy && owned.returns == 0 && plugin.Lease(1).spawned.Count == 1,
                    "unowned return changed another lease");
            });
            Console.WriteLine("GUN_VFX_LEASE cases=" + cases + " failures=" + failures + " errors=" + errors + " native=false harmony=true");
            return errors != 0 ? 2 : failures != 0 ? 1 : 0;
        }
    }
}

public static class GunVfxLeaseTests
{
    public static int Main() { return EtgMultiplayer.EtgMultiplayerPlugin.Run(); }
}
