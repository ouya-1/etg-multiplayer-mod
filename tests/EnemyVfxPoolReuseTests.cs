using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using PathologicalGames;

namespace UnityEngine
{
    public class Object
    {
        public static implicit operator bool(Object value) { return value != null; }
        public static void Destroy(Object value) { }
    }

    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform { get { return gameObject.transform; } }
        public T GetComponent<T>() where T : Component { return gameObject.GetComponent<T>(); }
    }

    public class MonoBehaviour : Component { }

    public sealed class Transform : Component
    {
        public Transform parent;
        public Vector3 position;
        public Quaternion rotation;
        public string name { get { return gameObject.name; } }
    }

    public sealed class GameObject : Object
    {
        private readonly List<Component> components = new List<Component>();
        public readonly Transform transform;
        public readonly string name;
        public bool activeSelf = true;
        public int despawnMessages;
        public GameObject(string objectName)
        {
            name = objectName;
            transform = AddComponent<Transform>();
        }
        public T AddComponent<T>() where T : Component, new()
        {
            T component = new T { gameObject = this };
            components.Add(component);
            return component;
        }
        public T GetComponent<T>() where T : Component
        {
            foreach (Component component in components) if (component is T) return (T)component;
            return null;
        }
        public void BroadcastMessage(string message, object argument, SendMessageOptions options)
        {
            if (message == "OnDespawned") despawnMessages++;
            foreach (Component component in components.ToArray())
            {
                MethodInfo method = component.GetType().GetMethod(message,
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                if (method != null) method.Invoke(component, method.GetParameters().Length == 0 ? null : new[] { argument });
            }
        }
    }

    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
    }
    public struct Vector3 { public float x, y, z; }
    public struct Quaternion { public static Quaternion identity { get { return new Quaternion(); } } }
    public enum SendMessageOptions { DontRequireReceiver }
    public static class Debug { public static void Log(object message) { } }
}

namespace HarmonyLib
{
    public static class AccessTools
    {
        public static FieldInfo Field(Type type, string name)
        { return type.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic); }
    }
}

namespace PathologicalGames
{
    public sealed class SpawnPool
    {
        public string poolName = "offline-boundary";
        public readonly List<Transform> _spawned = new List<Transform>();
        public void StartCoroutine(IEnumerator routine) { throw new Exception("Unexpected culling"); }
    }
    public static class PoolManagerUtils
    {
        public static void SetActive(GameObject instance, bool state) { instance.activeSelf = state; }
    }
    public partial class PrefabPool
    {
        public readonly Transform prefab = new GameObject("VFX_Gunnut_Spectre_Muzzleflash").transform;
        public readonly SpawnPool spawnPool = new SpawnPool();
        public readonly List<Transform> _spawned = new List<Transform>();
        public readonly List<Transform> _despawned = new List<Transform>();
        public bool limitInstances, limitFIFO, logMessages, cullingActive, cullDespawned;
        public int limitAmount = 100, cullAbove = 50, allocations;
        public int totalCount { get { return _spawned.Count + _despawned.Count; } }
        internal bool DespawnInstance(Transform instance) { return DespawnInstance(instance, true); }
        public Transform SpawnNew(Vector3 position, Quaternion rotation)
        {
            GameObject created = new GameObject("VFX_Gunnut_Spectre_Muzzleflash(Clone)" + ++allocations);
            created.transform.position = position;
            created.transform.rotation = rotation;
            _spawned.Add(created.transform);
            return created.transform;
        }
        private IEnumerator CullDespawned() { yield break; }
    }
}

public sealed class SpawnManager : UnityEngine.Object
{
    public static SpawnManager Instance = new SpawnManager();
    public readonly Transform VFX = new GameObject("VFX").transform;
    public static readonly Dictionary<GameObject, PrefabPool> Owners = new Dictionary<GameObject, PrefabPool>();
    public static PrefabPool LastPrefabPool;
    public static bool Despawn(GameObject instance)
    {
        PrefabPool pool = Owners[instance];
        if (pool._spawned.Contains(instance.transform)) pool.DespawnInstance(instance.transform, true);
        return true;
    }
}

public partial class VFXComplex
{
    private readonly List<GameObject> m_spawnedObjects = new List<GameObject>();
    public void Spawn(PrefabPool pool)
    {
        GameObject instance = pool.SpawnInstance(new Vector3(), Quaternion.identity).gameObject;
        SpawnManager.Owners[instance] = pool;
        m_spawnedObjects.Add(instance);
    }
    public GameObject Latest { get { return m_spawnedObjects[m_spawnedObjects.Count - 1]; } }
    public int References { get { return m_spawnedObjects.FindAll(instance => instance != null).Count; } }
}

public sealed class VFXPool
{
    public VFXComplex[] effects = { new VFXComplex() };
    public PrefabPool source;
    public int copiesPerPlay = 1;
    public void Spawn()
    {
        for (int copy = 0; copy < copiesPerPlay; copy++) effects[0].Spawn(source);
    }
    public void DestroyAll() { foreach (VFXComplex effect in effects) effect.DestroyAll(); }
    public void RemoveDespawnedVfx() { foreach (VFXComplex effect in effects) effect.RemoveDespawnedVfx(); }
}

public sealed class AIAnimator : Component
{
    public sealed class NamedVFXPool
    {
        public string name;
        public Transform anchorTransform;
        public VFXPool vfxPool;
    }
    public sealed class NamedScreenShake { public string name; }
    public AIAnimator ChildAnimator;
    public readonly List<NamedVFXPool> OtherVFX = new List<NamedVFXPool>();
    public readonly List<NamedScreenShake> OtherScreenShake = new List<NamedScreenShake>();
    public void PlayVfx(string name, Vector2? normal = null, Vector2? velocity = null, Vector2? position = null)
    {
        if (ChildAnimator != null) ChildAnimator.PlayVfx(name);
        foreach (NamedVFXPool entry in OtherVFX) if (entry.name == name) entry.vfxPool.Spawn();
    }
    public void StopVfx(string name)
    {
        if (ChildAnimator != null) ChildAnimator.StopVfx(name);
        foreach (NamedVFXPool entry in OtherVFX) if (entry.name == name) entry.vfxPool.DestroyAll();
    }
}

public sealed class AIActor
{
    public string EnemyGuid = "383175a55879441d90933b5c4e60cf6f";
    public AIAnimator aiAnimator;
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class EnemyState { public AIActor actor; }
        private const int EnemyVfxDone = 0, EnemyVfxWait = 1, EnemyVfxDrop = 2, EnemyVfxChainMax = 8;
        private const int EnemyVfxTraceBudget = 0;
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private int enemyVfxReplayDepth, enemyVfxTraceLines;
        private long enemyVfxGone, enemyVfxUnresolved, enemyVfxKilled, enemyVfxDyingReplays;
        private long enemyVfxFailed, enemyVfxReplayed;
        public void Add(ushort id, AIActor actor) { enemyStates.Add(id, new EnemyState { actor = actor }); }
        public int Replay(ushort id, byte kind, byte flags = 0, string name = "slam_south")
        {
            return ReplayEnemyVfx(new EnemyVfxWire.Record { id = id, kind = kind, flags = flags,
                nameHash = kind == EnemyVfxWire.KillAll ? 0 : EnemyVfxWire.HashName(name) }, false);
        }
        public void Prune(AIActor actor) { PruneVfxPools(actor); }
        private AIActor EnemyVfxDyingBodyFor(ushort id) { return null; }
        private bool IsEnemyTombstoned(ushort id) { return false; }
        private static bool EnemyVfxTraceAll() { return false; }
        private static uint EnemyVfxClock() { return 1; }
        private static string EnemyVfxKindName(byte kind) { return kind.ToString(); }
        private static string EnemyVfxToken(string name) { return name; }
        private static string EnemyVfxVectorTrace(EnemyVfxWire.Record record) { return ""; }
        private static string EnemyVfxPoolTrace(AIAnimator animator, string name) { return ""; }
        private void EnemyVfxTrace(string message) { }
    }
}

public static class EnemyVfxPoolReuseTests
{
    private static int checks, failures;
    private static void Check(bool condition, string name)
    {
        checks++;
        if (!condition) { failures++; Console.WriteLine("FAIL " + name); }
    }
    private static AIActor Actor(PrefabPool source, out VFXComplex references, bool child)
    {
        GameObject root = new GameObject("GunNut_Spectre");
        AIAnimator animator = root.AddComponent<AIAnimator>();
        AIActor actor = new AIActor { aiAnimator = animator };
        if (child) animator = actor.aiAnimator.ChildAnimator = new GameObject("ChildAnimator").AddComponent<AIAnimator>();
        VFXPool pool = new VFXPool { source = source };
        animator.OtherVFX.Add(new AIAnimator.NamedVFXPool { name = "slam_south", vfxPool = pool });
        references = pool.effects[0];
        return actor;
    }
    private static void Reuse(byte terminal, bool child, bool directChild)
    {
        PrefabPool source = new PrefabPool();
        VFXComplex oldReferences, nextReferences;
        AIActor first = Actor(source, out oldReferences, child);
        AIActor next = Actor(source, out nextReferences, false);
        var plugin = new EtgMultiplayer.EtgMultiplayerPlugin();
        plugin.Add(0, first);
        plugin.Add(1, next);
        byte flags = directChild ? EnemyVfxWire.WithChainDepth(0, 1) : (byte)0;
        Check(plugin.Replay(0, EnemyVfxWire.Play, flags) == 0, "first Play accepted");
        GameObject borrowed = oldReferences.Latest;
        SpawnManager.Despawn(borrowed);
        Check(!borrowed.activeSelf && source._despawned.Count == 1, "native pool parks original instance");
        Check(plugin.Replay(1, EnemyVfxWire.Play) == 0, "next Play accepted");
        Check(ReferenceEquals(borrowed, nextReferences.Latest) && source.allocations == 1,
            "actual SpawnInstance reuses identical GameObject");
        plugin.Prune(first);
        Check(oldReferences.References == 0, "returned effect no longer belongs to old animator");
        Check(nextReferences.References == 1, "new borrower owns effect");
        Check(plugin.Replay(0, terminal, flags) == 0, "old terminal accepted");
        Check(borrowed.activeSelf, "old Stop or KillAll preserves new borrow");
        Check(borrowed.despawnMessages == 1, "old terminal sends no second OnDespawned");
        Check(plugin.Replay(1, EnemyVfxWire.Stop) == 0, "current borrower Stop accepted");
        Check(!borrowed.activeSelf && borrowed.despawnMessages == 2, "current borrower retires exactly once");
    }
    private static void ClearMultiple()
    {
        PrefabPool source = new PrefabPool();
        VFXComplex references;
        AIActor actor = Actor(source, out references, false);
        actor.aiAnimator.OtherVFX[0].vfxPool.copiesPerPlay = 3;
        var plugin = new EtgMultiplayer.EtgMultiplayerPlugin();
        plugin.Add(0, actor);
        plugin.Replay(0, EnemyVfxWire.Play);
        Check(source._spawned.Count == 3, "three live effects before Stop");
        plugin.Replay(0, EnemyVfxWire.Stop);
        Check(source._spawned.Count == 0 && source._despawned.Count == 3,
            "OnDespawned does not skip entries during native DestroyAll iteration");
        Check(references.References == 0, "normal Stop clears references");
    }

    private static void UntrackedBorrower(bool pruneBeforeBorrow)
    {
        PrefabPool source = new PrefabPool();
        VFXComplex references;
        AIActor actor = Actor(source, out references, false);
        var plugin = new EtgMultiplayer.EtgMultiplayerPlugin();
        plugin.Add(0, actor);
        plugin.Replay(0, EnemyVfxWire.Play);
        GameObject borrowed = references.Latest;
        SpawnManager.Despawn(borrowed);
        if (pruneBeforeBorrow) plugin.Prune(actor);
        GameObject next = source.SpawnInstance(new Vector3(), Quaternion.identity).gameObject;
        Check(ReferenceEquals(borrowed, next), "non-enemy borrower uses same pooled object");
        plugin.Replay(0, EnemyVfxWire.Stop);
        Check(next.activeSelf, "old enemy Stop preserves non-enemy borrower");
        SpawnManager.Despawn(next);
        Check(!next.activeSelf && next.despawnMessages == 2, "non-enemy borrower retains normal return");
    }

    private static void DifferentNames()
    {
        PrefabPool source = new PrefabPool();
        VFXComplex firstReferences;
        AIActor actor = Actor(source, out firstReferences, false);
        VFXPool next = new VFXPool { source = source };
        actor.aiAnimator.OtherVFX.Add(new AIAnimator.NamedVFXPool { name = "slam_east", vfxPool = next });
        var plugin = new EtgMultiplayer.EtgMultiplayerPlugin();
        plugin.Add(0, actor);
        plugin.Replay(0, EnemyVfxWire.Play);
        GameObject borrowed = firstReferences.Latest;
        SpawnManager.Despawn(borrowed);
        plugin.Replay(0, EnemyVfxWire.Play, 0, "slam_east");
        Check(ReferenceEquals(borrowed, next.effects[0].Latest), "different named pool reuses same object");
        plugin.Replay(0, EnemyVfxWire.Stop);
        Check(borrowed.activeSelf, "old name Stop preserves new name");
        plugin.Replay(0, EnemyVfxWire.Stop, 0, "slam_east");
        Check(!borrowed.activeSelf && next.effects[0].References == 0, "new name Stop releases normally");
    }

    private static void RepeatedReuse()
    {
        PrefabPool source = new PrefabPool();
        VFXComplex firstReferences, nextReferences;
        AIActor first = Actor(source, out firstReferences, false);
        AIActor next = Actor(source, out nextReferences, false);
        var plugin = new EtgMultiplayer.EtgMultiplayerPlugin();
        plugin.Add(0, first);
        plugin.Add(1, next);
        GameObject instance = null;
        for (int cycle = 0; cycle < 8; cycle++)
        {
            ushort current = (ushort)(cycle % 2);
            VFXComplex currentReferences = current == 0 ? firstReferences : nextReferences;
            plugin.Replay(current, EnemyVfxWire.Play);
            GameObject borrowed = currentReferences.Latest;
            if (instance == null) instance = borrowed;
            Check(ReferenceEquals(instance, borrowed) && source.allocations == 1, "repeated borrow keeps native pool reuse");
            plugin.Replay(current, EnemyVfxWire.Stop);
            Check(!borrowed.activeSelf && currentReferences.References == 0, "repeated Stop clears current references");
        }
    }

    public static int Run()
    {
        Reuse(EnemyVfxWire.Stop, false, false);
        Reuse(EnemyVfxWire.KillAll, false, false);
        Reuse(EnemyVfxWire.Stop, true, false);
        Reuse(EnemyVfxWire.KillAll, true, true);
        ClearMultiple();
        UntrackedBorrower(true);
        UntrackedBorrower(false);
        DifferentNames();
        RepeatedReuse();
        Console.WriteLine("ENEMY_VFX_POOL_REUSE checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
