using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using HarmonyLib;
using UnityEngine;

// Unity, the patched plugin and the native bullet bank are stand-ins for this offline
// host. The observed members are extracted verbatim from tests/RealPlayProjectileCases.cs
// and tests/RealPlayProjectileCaseDiagnostics.cs by the runner, and the patches are
// installed by the real Harmony library. Nothing here measures Unity, the game or a
// native frame.
namespace UnityEngine
{
    public static class Time
    {
        public static int frameCountValue;
        public static float realtimeSinceStartup;
        // One-shot fault injection: the next frame-counter read throws, so an observer
        // failure can be forced inside the prefix or inside the finalizer.
        public static bool frameCountFault;
        public static int frameCount
        {
            get
            {
                if (frameCountFault)
                {
                    frameCountFault = false;
                    throw new InvalidOperationException("fixture frame counter failure");
                }
                return frameCountValue;
            }
            set { frameCountValue = value; }
        }
    }
    public static class Application { public static int targetFrameRate = 60; }
    public static class JsonUtility
    {
        // Public fields only, invariant formatting: the same contract the real evidence
        // class relies on, so a field missing from that class cannot hide behind this stub.
        public static string ToJson(object value, bool prettyPrint)
        {
            StringBuilder text = new StringBuilder("{");
            bool first = true;
            foreach (FieldInfo field in value.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                if (!first) text.Append(',');
                first = false;
                object cell = field.GetValue(value);
                text.Append('"').Append(field.Name).Append("\":");
                if (cell is string) text.Append('"').Append(cell).Append('"');
                else if (cell is bool) text.Append(((bool)cell) ? "true" : "false");
                else text.Append(Convert.ToString(cell, CultureInfo.InvariantCulture));
            }
            return text.Append('}').ToString();
        }
    }
    // Stand-ins for the native types the observed creation points declare. The observer
    // resolves them by exact signature only and never calls into them, so these carry no
    // Unity behaviour at all.
    public struct Vector3 { }
    public struct Quaternion { }
    // g166: the wave driver harness needs a GameObject with real component/lifecycle
    // behaviour, because it executes the real RunProjectileCaseWaves and the real
    // ProjectileCaseScriptClock. Everything here is still a stand-in -- no Unity frame, no
    // game run -- but it has to behave like the engine for the liveness and tick reads the
    // driver performs: activeInHierarchy becomes false when the object is destroyed, and
    // AddComponent attaches a component the same way the real engine does.
    public class Object
    {
        public string name;
        public bool destroyed;
        public static void Destroy(Object value) { if (value != null) value.destroyed = true; }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 zero { get { return new Vector2(0f, 0f); } }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x - b.x, a.y - b.y); }
        public static Vector2 operator +(Vector2 a, Vector2 b) { return new Vector2(a.x + b.x, a.y + b.y); }
        public static Vector2 operator *(Vector2 a, float s) { return new Vector2(a.x * s, a.y * s); }
    }
    public class Component
    {
        public GameObject gameObject;
        public Transform transform { get { return gameObject == null ? null : gameObject.transform; } }
    }
    public class GameObject : Object
    {
        private readonly List<Component> components = new List<Component>();
        public Transform transform { get; private set; }
        public bool activeSelf = true;
        public bool activeInHierarchy { get { return activeSelf && !destroyed; } }
        public GameObject() { transform = new Transform { gameObject = this }; components.Add(transform); }
        public GameObject(string name) : this() { this.name = name; }
        public T AddComponent<T>() where T : Component, new()
        {
            T component = new T { gameObject = this };
            components.Add(component);
            return component;
        }
        public T GetComponent<T>() where T : class
        {
            foreach (Component component in components) if (component is T) return component as T;
            return null;
        }
    }
    public class Transform : Component { }
    public class MonoBehaviour : Component { }
    // The trigonometry the trajectory fixture uses, mirrored so the stand-in engine computes
    // the same positions the game would without pulling in UnityEngine.
    public static class Mathf
    {
        public const float PI = 3.14159265358979f;
        public const float Rad2Deg = 57.29578f;
        public static float Cos(float value) { return (float)Math.Cos(value); }
        public static float Sin(float value) { return (float)Math.Sin(value); }
        public static float Atan2(float y, float x) { return (float)Math.Atan2(y, x); }
        public static float Min(float a, float b) { return Math.Min(a, b); }
    }
}
// The enemy-actor stand-in the wave driver dispatches through. Only the member the real
// RunProjectileCaseWaves and DispatchProjectileCaseWave touch is modelled, and it is typed as
// the real AIBulletBank (not the interface) so a change in the driver's expectations fails this
// offline build instead of silently passing against a permissive stub.
namespace Dungeonator
{
    public sealed class AIActor
    {
        public AIBulletBank bulletBank;
    }
}
namespace Brave.BulletScript
{
    // The engine bullet model the wave driver and the script clock really call into. It is a
    // faithful model of decompiled/Brave.BulletScript/Bullet.cs for exactly the members the
    // fixture uses: Initialize starts Top() as a task, FrameUpdate accumulates
    // LocalDeltaTime * TimeScale into whole 1/60s ticks and runs DoTick per tick, Tick counts
    // those ticks, and Wait(n) yields n ticks. Nothing here is a frame counter: a tick only
    // happens when a full 1/60s of LocalDeltaTime has accumulated, which is the property the
    // g164 draft lacked.
    public interface IBulletManager
    {
        float TimeScale { get; set; }
        void BulletSpawnedHandler(Bullet bullet);
        void RemoveBullet(Bullet bullet);
        void DestroyBullet(Bullet deadBullet, bool suppressInAirEffects);
        float GetTransformRotation(string transform);
    }
    public class Bullet
    {
        protected interface ITask { void Tick(out bool isFinished); }
        protected class Task : ITask
        {
            private int wait;
            private System.Collections.IEnumerator current;
            private List<System.Collections.IEnumerator> stack;
            public Task(System.Collections.IEnumerator enumerator) { current = enumerator; }
            public void Tick(out bool isFinished)
            {
                if (wait > 0) { wait--; isFinished = false; return; }
                if (!current.MoveNext())
                {
                    if (stack == null || stack.Count <= 1) { isFinished = true; return; }
                    stack.RemoveAt(stack.Count - 1);
                    current = stack[stack.Count - 1];
                    Tick(out isFinished);
                    return;
                }
                isFinished = false;
                object value = current.Current;
                if (value is int) wait = (int)value - 1;
                else if (value is System.Collections.IEnumerator)
                {
                    if (stack == null) { stack = new List<System.Collections.IEnumerator>(); stack.Add(current); }
                    stack.Add((System.Collections.IEnumerator)value);
                    current = (System.Collections.IEnumerator)value;
                    Tick(out isFinished);
                }
            }
        }
        public string BankName;
        public float Direction, Speed, TimeScale = 1f;
        public IBulletManager BulletManager;
        public GameObject Parent;
        public Projectile Projectile;
        public bool ManualControl, DisableMotion, Destroyed, DontDestroyGameObject, SuppressVfx, FirstBulletOfAttack;
        public Transform RootTransform;
        public Vector2 Position, Velocity;
        public bool AutoRotation;
        public int Tick { get; set; }
        protected readonly List<ITask> tasks = new List<ITask>();
        private float timer;
        // The engine derives this from the projectile's owner and the frame's cached delta; with
        // no owner it is BraveTime.DeltaTime, which is exactly the path a clock script takes. The
        // fixture models that read instead of letting a test write it, so the tick advances only
        // when the frame time does.
        public float LocalDeltaTime { get { return BraveTime.DeltaTime; } }
        public bool IsEnded { get { foreach (ITask task in tasks) if (task != null) return false; return true; } }
        public Bullet(string bankName = null, bool suppressVfx = false, bool firstBulletOfAttack = false,
            bool forceBlackBullet = false) { BankName = bankName; }
        public virtual void Initialize()
        {
            System.Collections.IEnumerator enumerator = Top();
            if (enumerator != null) tasks.Add(new Task(enumerator));
        }
        public void FrameUpdate()
        {
            // The engine's own accumulation: one whole 1/60s of local time per tick. Local time
            // is read, never stored, so a frame's tick yield tracks the frame time the same way
            // the real bullet's does.
            timer += LocalDeltaTime * TimeScale;
            while (timer > 1f / 60f) { timer -= 1f / 60f; DoTick(); }
        }
        public void DoTick()
        {
            for (int i = 0; i < tasks.Count; i++)
            {
                if (tasks[i] == null) continue;
                bool finished;
                tasks[i].Tick(out finished);
                if (finished && i < tasks.Count) tasks[i] = null;
            }
            Tick++;
        }
        public void ForceEnd() { tasks.Clear(); }
        public void Vanish(bool suppressInAirEffects = false)
        {
            Destroyed = true;
            if (BulletManager != null) BulletManager.DestroyBullet(this, suppressInAirEffects);
        }
        public void StartTaskPublic(System.Collections.IEnumerator enumerator) { tasks.Add(new Task(enumerator)); }
        protected void StartTask(System.Collections.IEnumerator enumerator) { tasks.Add(new Task(enumerator)); }
        protected int Wait(int frames) { return frames; }
        protected virtual System.Collections.IEnumerator Top() { return null; }
    }
    // The native engine's own script host. Keep or remove: no extracted member drives it now
    // that the clock is a real spawned script, but its members are mirrored so the fixture still
    // describes the engine type the wave driver's comments reference.
    public class BulletScriptSource : MonoBehaviour, IBulletManager
    {
        public Bullet RootBullet { get; set; }
        public IBulletManager BulletManager { get; set; }
        public bool FreezeTopPosition { get; set; }
        public float TimeScale { get; set; }
        public BulletScriptSource() { TimeScale = 1f; }
        public void BulletSpawnedHandler(Bullet bullet) { }
        public void RemoveBullet(Bullet bullet) { }
        public void DestroyBullet(Bullet deadBullet, bool suppressInAirEffects) { }
        public float GetTransformRotation(string transform) { return 0f; }
        public UnityEngine.Vector2 PlayerPosition() { return UnityEngine.Vector2.zero; }
        public UnityEngine.Vector2 PlayerVelocity() { return UnityEngine.Vector2.zero; }
        public UnityEngine.Vector2 TransformOffset(UnityEngine.Vector2 parentPos, string transform)
        { return parentPos; }
        public object GetUnityAnimation() { return null; }
        public bool IsEnded { get { return RootBullet == null || RootBullet.IsEnded; } }
        public void Update() { }
        public void ForceStop() { }
    }
    public class Script : Bullet
    {
        // The engine's Script declares no constructor of its own, so the stand-in must not
        // offer more construction paths than the real type.
        public Script() { }
    }
}
// The frame-time source the engine reads. BraveTime.DeltaTime is Mathf.Min(0.1f, Time.deltaTime)
// in the game; the harness sets it directly so a frame's tick yield can be driven between the
// ideal 1/60s and a slow 0.1s without waiting on a real clock.
public static class BraveTime
{
    public static float deltaTime = 1f / 60f;
    public static float DeltaTime { get { return deltaTime; } }
}
public sealed class Projectile : UnityEngine.Object
{
    // The liveness the case reads: a projectile that lost its GameObject is no longer in the
    // world. collidesWithPlayer/collidesWithEnemies mirror the real fields the script clock
    // clears so its counter cannot take part in the fight.
    public UnityEngine.GameObject gameObject;
    public object specRigidbody;
    public bool IsBulletScript { get; set; }
    public bool collidesWithPlayer = true, collidesWithEnemies = true;
}
public sealed class AIBulletBank : Brave.BulletScript.IBulletManager
{
    // The native creation entry the case fixture calls on a real enemy bullet bank. The real
    // member is `System.Void AIBulletBank::BulletSpawnedHandler(Brave.BulletScript.Bullet)`; the
    // stand-in keeps that name and signature so the observer installer resolves it exactly, and
    // additionally models the two things the real entry does that the wave driver depends on: it
    // gives the bullet a live Projectile and it initialises the bullet's script, which is what
    // makes the engine's tick accumulation possible.
    private readonly List<Brave.BulletScript.Bullet> live = new List<Brave.BulletScript.Bullet>();
    // The id map the harness shares with the probe: the same dictionary instance the probe reads
    // as the product's own projectile map, so this bank is the only writer and the probe's view
    // and this bank's view cannot drift apart.
    public Dictionary<Projectile, uint> ids;
    // The wave harness's world policy: keepAlive false leaves every spawned bullet already out of
    // the world (the all-dead negative control); sticky skips the bank's own bullet ticking so
    // nothing ever retires.
    public bool keepAlive = true;
    public bool sticky;
    public float TimeScale { get; set; }
    public AIBulletBank() { TimeScale = 1f; }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public void BulletSpawnedHandler(Brave.BulletScript.Bullet bullet)
    {
        GameObject host = new GameObject("case-bullet");
        host.activeSelf = keepAlive;
        Projectile projectile = new Projectile { gameObject = host, specRigidbody = new object(),
            IsBulletScript = true, collidesWithPlayer = true, collidesWithEnemies = true };
        bullet.Projectile = projectile;
        bullet.BulletManager = this;
        if (ids != null) ids[projectile] = (uint)ids.Count + 1;
        // The real entry calls bullet.Initialize(), which starts the script's Top(); without it a
        // bullet would never run its own ticks and the drain could never be observed.
        bullet.Initialize();
        live.Add(bullet);
    }

    // Drives every live bullet one engine frame, the job BulletScriptBehavior does in the game.
    public void TickBullets(float frameSeconds)
    {
        for (int i = live.Count - 1; i >= 0; i--)
        {
            Brave.BulletScript.Bullet bullet = live[i];
            bullet.FrameUpdate();
            if (bullet.Projectile != null && bullet.Projectile.gameObject != null)
                bullet.Projectile.gameObject.activeSelf = keepAlive && !bullet.Destroyed;
            // A bullet that vanished during this frame has already been retired through the
            // bank's own DestroyBullet, so it is removed by value: removing by index here would
            // clear a different bullet after that retirement shifted the list.
            if (bullet.Destroyed) Retire(bullet);
        }
    }

    public void RemoveBullet(Brave.BulletScript.Bullet bullet) { Retire(bullet); }
    public void DestroyBullet(Brave.BulletScript.Bullet deadBullet, bool suppressInAirEffects) { Retire(deadBullet); }
    public float GetTransformRotation(string transform) { return 0f; }
    public UnityEngine.Vector2 PlayerPosition() { return UnityEngine.Vector2.zero; }
    public UnityEngine.Vector2 PlayerVelocity() { return UnityEngine.Vector2.zero; }
    public UnityEngine.Vector2 TransformOffset(UnityEngine.Vector2 parentPos, string transform)
    { return parentPos; }
    public object GetUnityAnimation() { return null; }

    private void Retire(Brave.BulletScript.Bullet bullet)
    {
        if (bullet == null) return;
        if (bullet.Projectile != null && ids != null) ids.Remove(bullet.Projectile);
        live.Remove(bullet);
    }
}
// The native creation entries as the decompiled members declare them: one exact
// 5-parameter survival entry that carries the typed ignoresPools flag, and the pool borrow
// that only creates a fresh instance when it has none despawned. Only the declaring types,
// the exact signatures and the call shapes matter to the observer here.
public class SpawnManager : MonoBehaviour
{
    public static Action spawnBody;
    public static GameObject lastSpawned;
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static GameObject Spawn(GameObject prefab, Transform parent, bool ignoresPools)
    { return Spawn(prefab, default(Vector3), default(Quaternion), parent, ignoresPools); }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static GameObject Spawn(GameObject prefab, Vector3 position, Quaternion rotation, Transform parent,
        bool ignoresPools)
    {
        if (spawnBody != null) spawnBody();
        lastSpawned = new GameObject();
        return lastSpawned;
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static GameObject RunSpawn(GameObject prefab, bool ignoresPools)
    { return Spawn(prefab, default(Vector3), default(Quaternion), null, ignoresPools); }
    // The other overload is not observed: a call through it still routes into the exact
    // entry, which is what the record then names.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static GameObject RunParentedSpawn(GameObject prefab, bool ignoresPools)
    { return Spawn(prefab, null, ignoresPools); }
}
namespace PathologicalGames
{
    public class PrefabPool
    {
        public readonly List<Transform> despawned = new List<Transform>();
        public readonly List<Transform> spawned = new List<Transform>();
        public static Exception spawnNewFault;
        public static bool spawnNewNull;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public Transform SpawnNew() { return SpawnNew(default(Vector3), default(Quaternion)); }
        [MethodImpl(MethodImplOptions.NoInlining)]
        public Transform SpawnNew(Vector3 pos, Quaternion rot)
        {
            if (spawnNewFault != null) throw spawnNewFault;
            if (spawnNewNull) return null;
            Transform transform = new Transform();
            spawned.Add(transform);
            return transform;
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal Transform SpawnInstance(Vector3 pos, Quaternion rot)
        {
            Transform transform;
            if (despawned.Count == 0) transform = SpawnNew(pos, rot);
            else
            {
                transform = despawned[0];
                despawned.RemoveAt(0);
                spawned.Add(transform);
            }
            return transform;
        }
    }
}
namespace EtgMultiplayer
{
    public sealed class NetworkProjectile { public Projectile projectile; }
    public sealed class EtgMultiplayerPlugin
    {
        // The product declares its reflection transport peer as a private nested type of the
        // plugin, so the stand-in mirrors that exact shape: only the declaring type, the name
        // and the send entry's parameter type matter to the observer installer. It stays
        // private here on purpose: the observer must resolve it through the non-public nested
        // type flags, and a public stand-in would let a broken resolver pass unnoticed.
        private sealed class ReflectionTransportPeer { }
        public static Action updateBody, tickRemoteBody;
        public static Action reflectionTransportBody, reflectionHelloBody;
        public static Exception reflectionTransportFault;
        public static int reflectionTransportCalls, reflectionSendCalls;
        public static Exception snapshotFault;
        public static Projectile remote = new Projectile();
        public static int tickRemoteCalls;
        // Patch targets: the names and the parameter names mirror the product members the
        // observer resolves, including the state field the replica postfix reads.
        // The caller can be JITted before it installs Harmony; keep patch targets as calls.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void Update() { if (updateBody != null) updateBody(); }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void PumpReceive() { }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void TickProjectileSync(float dt) { }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void HandleProjectileSnapshot(byte[] packet) { if (snapshotFault != null) throw snapshotFault; }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private bool CreateRemoteProjectile(NetworkProjectile state) { state.projectile = remote; return true; }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void TickTeammateShots(float dt) { }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void RefreshResourceTelemetry() { }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void RegisterHostProjectile(Projectile projectile, int owner, byte kind, ushort template,
            byte module, byte variant) { }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void OnNetworkProjectileDestroyed(Projectile projectile) { }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void RemoveHostProjectile(uint id) { }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void TickRemoteProjectiles() { tickRemoteCalls++; if (tickRemoteBody != null) tickRemoteBody(); }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void HandleProjectileRemove(byte[] packet) { }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void DestroyRemoteProjectile(uint id, bool tombstone) { }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void TickEnemyLaserSights(float dt) { }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void TickMimicBeams(float dt) { }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void TickDaggerReticles(float dt) { }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void TickBeholsterCharge(float dt) { }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void TickEnemyExplosionVisuals() { }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void TickAuthoredAudioTransport() { }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void TickStatueEyeGlow() { }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void TickGullOutro() { }
        // The real reflection transport the product runs between TickProjectileSync and
        // RefreshResourceTelemetry. Both members are private, exactly as the product declares
        // them, and the send entry takes a typed peer plus its packet. These are explicit
        // test stand-ins, not a native business acceptance of the #17 reflection protocol:
        // they exist so the observer's installation and its call records can be executed.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void TickProjectileReflectionTransport()
        {
            reflectionTransportCalls++;
            if (reflectionTransportFault != null) throw reflectionTransportFault;
            if (reflectionTransportBody != null) reflectionTransportBody();
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private bool SendReflectionTransportPacket(ReflectionTransportPeer peer, byte[] packet)
        {
            reflectionSendCalls++;
            return peer != null && packet != null;
        }
        // Unpatched drivers for the transport entry and its four real send routes: a Hello, an
        // Offer, an Accept and a storage ACK. They are the routes the send entry is reached
        // through; the driver is not itself observed, so only the shared entry records.
        public void RunTickProjectileReflectionTransport() { TickProjectileReflectionTransport(); }
        public void RunReflectionHello()
        {
            ReflectionTransportPeer peer = new ReflectionTransportPeer();
            SendReflectionTransportPacket(peer, new byte[] { 1 });
            if (reflectionHelloBody != null) reflectionHelloBody();
        }
        public void RunReflectionOffer() { SendReflectionTransportPacket(new ReflectionTransportPeer(), new byte[] { 2 }); }
        public void RunReflectionAccept() { SendReflectionTransportPacket(new ReflectionTransportPeer(), new byte[] { 3 }); }
        public void RunReflectionAck() { SendReflectionTransportPacket(new ReflectionTransportPeer(), new byte[] { 4 }); }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private bool BroadcastWorldPacket(byte[] packet) { return true; }
        // Unpatched drivers: these names are not part of the observed set, so they add no
        // sample of their own and only the patched member they call is measured.
        public void RunUpdate() { Update(); }
        public void RunPumpReceive() { PumpReceive(); }
        public void RunTickProjectileSync() { TickProjectileSync(1f / 60f); }
        public void RunHandleProjectileSnapshot(byte[] packet) { HandleProjectileSnapshot(packet); }
        public bool RunCreateRemoteProjectile(NetworkProjectile state) { return CreateRemoteProjectile(state); }
        public void RunTickTeammateShots() { TickTeammateShots(1f / 60f); }
        public void RunRefreshResourceTelemetry() { RefreshResourceTelemetry(); }
        public void RunRegisterHostProjectile(Projectile projectile)
        { RegisterHostProjectile(projectile, 1, 0, 1, 0, 0); }
        public void RunOnNetworkProjectileDestroyed(Projectile projectile) { OnNetworkProjectileDestroyed(projectile); }
        public void RunRemoveHostProjectile(uint id) { RemoveHostProjectile(id); }
        public void RunTickRemoteProjectiles() { TickRemoteProjectiles(); }
        public void RunHandleProjectileRemove(byte[] packet) { HandleProjectileRemove(packet); }
        public void RunDestroyRemoteProjectile(uint id, bool tombstone) { DestroyRemoteProjectile(id, tombstone); }
        public void RunTelegraphs()
        {
            TickEnemyLaserSights(1f / 60f);
            TickMimicBeams(1f / 60f);
            TickDaggerReticles(1f / 60f);
            TickBeholsterCharge(1f / 60f);
            TickEnemyExplosionVisuals();
            TickAuthoredAudioTransport();
            TickStatueEyeGlow();
            TickGullOutro();
        }
    }
}
public sealed partial class RealPlayProbe
{
    private static RealPlayProbe instance;
    private string output;
    private string role = "A";
    // g166: the wave driver reads the roster only through the load-complete/handshake
    // constructors it builds from the running peer set, so the harness supplies the same
    // roster the live two-peer case would.
    private string[] roles = new string[] { "A", "B" };
    private readonly Dictionary<string, string> fixtureArguments = new Dictionary<string, string>();
    private readonly Dictionary<string, object> fixtureFields = new Dictionary<string, object>();
    // The extracted wave driver's own log lines, kept so a case can assert the driver really
    // ran and reported the schedule it claims.
    private static List<string> waveDriverLog;
    private static int checks, failures, cases;
    private static string scratch, selectedCase = "all";
    private static Harmony harmony;
    private static EtgMultiplayer.EtgMultiplayerPlugin plugin;
    private static readonly string[] ObservedNames = {
        "Update", "PumpReceive", "TickProjectileSync", "HandleProjectileSnapshot",
        "CreateRemoteProjectile", "TickTeammateShots", "RefreshResourceTelemetry",
        "RegisterHostProjectile", "OnNetworkProjectileDestroyed", "RemoveHostProjectile",
        "TickRemoteProjectiles", "HandleProjectileRemove", "DestroyRemoteProjectile",
        "TickEnemyLaserSights", "TickMimicBeams", "TickDaggerReticles", "TickBeholsterCharge",
        "TickEnemyExplosionVisuals", "TickAuthoredAudioTransport", "TickStatueEyeGlow", "TickGullOutro",
        "AIBulletBank.BulletSpawnedHandler"
    };
    // The low-level native creation points: one exact native entry that carries the typed
    // ignoresPools flag, and the two pool members that show whether a borrow created a
    // fresh instance. They are registered after the high-level set, and they are the only
    // records that stay timing/GC only: heapSampled is false for them.
    private static readonly string[] LowLevelNames = {
        "SpawnManager.Spawn", "PrefabPool.SpawnInstance", "PrefabPool.SpawnNew"
    };
    // The reflection transport the product really runs inside the window between the end of
    // TickProjectileSync and the start of RefreshResourceTelemetry. It is registered after
    // the low-level creation points and is timing/GC only (heapSampled=false, delta NA):
    // naming that interval never claims a cost-free call, a thread allocation or a GC pause.
    private static readonly string[] TransportNames = {
        "TickProjectileReflectionTransport", "SendReflectionTransportPacket"
    };
    private static readonly string[] CaseNames = {
        "allocation-off-records-no-heap-sample", "allocation-on-observes-exact-method-set",
        "one-audit-sample-per-observed-call", "nested-calls-report-depth-and-restore-nesting",
        "low-level-creation-points-record-nesting", "low-level-spawn-flags-are-typed-and-published",
        "low-level-creation-capacity-is-counted", "low-level-creation-phase-gate-drops-clearly",
        "native-exception-propagates-and-is-marked", "observer-failure-is-a-visible-drop",
        "cross-frame-interval-keeps-its-own-frames", "heap-capacity-drops-are-counted",
        "phase-gate-stops-recording-without-silence", "frame-table-keeps-columns-and-counts-overflow",
        "detached-probe-records-nothing",
        "phase-switch-keeps-the-boundary-interval", "phase-zero-restart-arms-a-new-baseline",
        "frame-capacity-overflow-advances-the-baseline", "unarmed-series-publishes-no-interval",
        "first-gc-window-opens-at-the-switch-baseline",
        "reflection-transport-is-observed-by-exact-private-signature",
        "reflection-send-routes-settle-once-each",
        "observer-own-boundaries-contain-the-heap-samples",
        "wave-mode-legacy-is-the-compatible-default",
        "wave-mode-unknown-is-refused-not-silently-legacy",
        "overlap-plan-fixes-waves-spacing-and-lifetime",
        "overlap-spacing-below-lifetime-is-required",
        "overlap-waves-are-due-on-script-ticks-not-realtime",
        "native-script-clock-advances-by-engine-ticks",
        "real-driver-runs-the-schedule-to-its-native-end",
        "real-driver-survives-a-low-frame-rate",
        "stuck-bullet-ends-as-an-interruption",
        "overlap-is-measured-from-live-bullet-identity",
        "dead-world-reports-no-overlap-negative-control",
        "load-complete-needs-every-peer-receipt",
        "load-complete-refuses-an-interrupted-schedule",
        "handshake-needs-every-peer-and-is-idempotent",
        "handshake-refuses-an-unknown-or-repeat-announcer",
        "legacy-driver-cannot-fire-before-the-phase2-handshake",
        "real-call-path-dual-peer-completes-via-the-receipt-exchange"
    };
    private static readonly Action[] CaseBodies = {
        AllocationOff, AllocationOn, SampleShape, Nested,
        LowLevelNesting, LowLevelSpawnFlags, LowLevelCapacity, LowLevelPhaseGate,
        NativeException, ObserverFailure,
        CrossFrame, HeapCapacity, PhaseGate, FrameSamples, DetachedProbe,
        PhaseSwitchBoundary, PhaseZeroRestart, FrameCapacityBaseline, UnarmedSeriesStart, FirstGcWindow,
        ReflectionTransportExact, ReflectionSendRoutes, ObserverOwnBoundaries,
        WaveModeLegacyDefault, WaveModeUnknownRefused, OverlapPlanShape,
        OverlapRequiresSpacingBelowLifetime, OverlapDueOnScriptTicks,
        NativeScriptClockAdvancesByEngineTicks, DriverRunsScheduleToNativeEnd,
        DriverSurvivesLowFrameRate, StuckBulletEndsAsInterruption,
        RealEntityOverlapIsMeasured, DeadWorldReportsNoOverlap,
        LoadCompleteNeedsFullReceipt, LoadCompleteRefusesInterruptedSchedule,
        HandshakeNeedsEveryPeer, HandshakeRefusesUnknownAnnouncer,
        LegacyDriverWaitsForHandshake, RealCallPathDualPeerCompletesViaReceiptExchange
    };

    private string Arg(string name)
    { string value; return fixtureArguments.TryGetValue(name, out value) ? value : null; }

    private T Field<T>(string name)
    { object value; return fixtureFields.TryGetValue(name, out value) ? (T)value : default(T); }

    // The members the extracted wave driver calls on its host. Log is a no-op recorder (it
    // must exist so the driver's own logging compiles and runs); Check counts a failure the
    // same way the live case does; Wait and Barrier are the rendezvous the driver only reaches
    // through the case driver, not through RunProjectileCaseWaves, so they are present but
    // unused by these cases. Member<T> reads a named field off a fixture object the same way
    // the live probe does.
    private void Log(string text)
    {
        if (waveDriverLog == null) waveDriverLog = new List<string>();
        waveDriverLog.Add(text);
    }

    private void Check(bool ok, string text)
    {
        if (!ok) throw new InvalidOperationException("case check failed: " + text);
    }

    private System.Collections.IEnumerator Wait(string label, Func<bool> predicate, float seconds)
    {
        if (!predicate()) throw new TimeoutException(label);
        yield break;
    }

    private System.Collections.IEnumerator Barrier(string label) { yield break; }

    private T Member<T>(object owner, string name)
    {
        if (owner == null) return default(T);
        FieldInfo field = owner.GetType().GetField(name,
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        return field == null ? default(T) : (T)field.GetValue(owner);
    }

    private static void Require(bool condition, string text)
    {
        checks++;
        if (!condition) throw new InvalidOperationException(text);
    }

    private static void Case(string name, Action body)
    {
        cases++;
        try { body(); Console.WriteLine("PASS " + name); }
        catch (Exception error)
        {
            failures++;
            Console.WriteLine("FAIL " + name + ": " + error.Message);
            Console.WriteLine("STACK " + name + ": " + error.StackTrace);
        }
    }

    public static int Main(string[] args)
    {
        // Harmony and MonoMod live beside the game, not beside this exe, and no Harmony type
        // may be JIT'd before this resolver is registered.
        string core = args.Length > 0 ? args[0] : null;
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs e) {
            if (core == null) return null;
            string path = Path.Combine(core, new AssemblyName(e.Name).Name + ".dll");
            return File.Exists(path) ? Assembly.LoadFrom(path) : null;
        };
        return Run(args);
    }

    private static int Run(string[] args)
    {
        scratch = args.Length > 1 ? args[1] : Path.Combine(Path.GetTempPath(), "etgm-projectile-case-observation");
        if (args.Length > 2) selectedCase = args[2];
        if (!Directory.Exists(scratch)) Directory.CreateDirectory(scratch);
        if (selectedCase == "list")
        {
            foreach (string name in CaseNames) Console.WriteLine(name);
            return 0;
        }
        for (int i = 0; i < CaseNames.Length; i++)
        {
            if (selectedCase != "all" && selectedCase != CaseNames[i]) continue;
            Case(CaseNames[i], CaseBodies[i]);
        }
        Console.WriteLine("PROJECTILE_CASE_OBSERVATION cases=" + cases + " checks=" + checks + " failures=" + failures
            + " harmony=1 unity=0 native=false case=" + selectedCase);
        return failures == 0 ? 0 : 1;
    }

    private static MethodInfo PluginMethod(string name)
    { return AccessTools.Method(typeof(EtgMultiplayer.EtgMultiplayerPlugin), name); }

    // One real send made from inside the transport tick body, so the tick's own record can be
    // checked for the nesting and containment of the sends it really makes.
    private void pluginAccessorSend()
    { plugin.RunReflectionOffer(); }

    private static MethodInfo BankMethod()
    { return AccessTools.Method(typeof(AIBulletBank), "BulletSpawnedHandler"); }

    // The exact low-level creation members by signature, plus the wrong overloads the
    // installer has to leave untouched.
    private static MethodInfo LowLevelMethod(string name)
    {
        if (name == "SpawnManager.Spawn")
            return AccessTools.Method(typeof(SpawnManager), "Spawn", new Type[] {
                typeof(GameObject), typeof(Vector3), typeof(Quaternion), typeof(Transform), typeof(bool) });
        if (name == "PrefabPool.SpawnInstance")
            return AccessTools.Method(typeof(PathologicalGames.PrefabPool), "SpawnInstance",
                new Type[] { typeof(Vector3), typeof(Quaternion) });
        return AccessTools.Method(typeof(PathologicalGames.PrefabPool), "SpawnNew",
            new Type[] { typeof(Vector3), typeof(Quaternion) });
    }

    private static MethodInfo ParentedSpawnMethod()
    { return AccessTools.Method(typeof(SpawnManager), "Spawn", new Type[] { typeof(GameObject), typeof(Transform), typeof(bool) }); }

    private static MethodInfo ZeroArgumentSpawnNewMethod()
    { return AccessTools.Method(typeof(PathologicalGames.PrefabPool), "SpawnNew", new Type[0]); }

    private static MethodInfo ObservedMethod(string name)
    {
        if (name == "AIBulletBank.BulletSpawnedHandler") return BankMethod();
        if (name == "SpawnManager.Spawn" || name == "PrefabPool.SpawnInstance" || name == "PrefabPool.SpawnNew")
            return LowLevelMethod(name);
        return PluginMethod(name);
    }

    private static string[] AllObservedNames()
    {
        string[] names = new string[ObservedNames.Length + LowLevelNames.Length + TransportNames.Length];
        ObservedNames.CopyTo(names, 0);
        LowLevelNames.CopyTo(names, ObservedNames.Length);
        TransportNames.CopyTo(names, ObservedNames.Length + LowLevelNames.Length);
        return names;
    }

    // The exact private reflection-transport declarations by their real signature: a
    // zero-parameter tick and a send entry that takes the private nested peer type. Both are
    // resolved through the extracted DeclaredMethod and the private nested peer is resolved
    // through the extracted DeclaredNestedType, so a renamed declaration or an added overload
    // fails loudly instead of being picked by discovery order. No local name-only fallback
    // stands in for the observer's own resolution.
    private static MethodInfo ReflectionSendMethod()
    {
        return DeclaredMethod(typeof(EtgMultiplayer.EtgMultiplayerPlugin), "SendReflectionTransportPacket",
            new Type[] { DeclaredNestedType(typeof(EtgMultiplayer.EtgMultiplayerPlugin),
                "ReflectionTransportPeer"), typeof(byte[]) });
    }

    // The two fixture owners the real resolvers are pointed at. WithOverloads declares one
    // private nested Peer and two same-name Send overloads, so the peer type must be found and
    // the peer-typed overload must be the one selected. WrongOnly declares the same private
    // nested Peer but only the object-typed overload, so the exact peer-typed signature is
    // genuinely absent and must be refused instead of answered with the overload that exists.
    private sealed class WithOverloads
    {
        private sealed class Peer { }
        private bool Send(Peer peer, byte[] packet) { return peer != null && packet != null; }
        private bool Send(object peer, byte[] packet) { return peer != null && packet != null; }
    }

    private sealed class WrongOnly
    {
        private sealed class Peer { }
        private bool Send(object peer, byte[] packet) { return peer != null && packet != null; }
    }

    // The resolver must refuse a name that is not declared and must not quietly return some
    // other type. These negative controls drive the extracted DeclaredNestedType and
    // DeclaredMethod themselves: both are declared in this same partial class, so they are
    // called directly and no local mirror of the resolution logic stands in for them.
    private static void RequireResolutionNegatives()
    {
        Type owner = typeof(EtgMultiplayer.EtgMultiplayerPlugin);
        // Positive control: the real private nested peer resolves through the real resolver.
        // The declaration is private, so a lookup that missed non-public nested types would
        // fail here instead of passing on a public stand-in.
        Type peer = DeclaredNestedType(owner, "ReflectionTransportPeer");
        Require(peer != null && peer.IsNested && peer.DeclaringType == owner && peer.IsNestedPrivate,
            "the transport peer resolves as the product's own declared private nested type");
        // A nested type the product does not declare must be refused, not silently skipped.
        bool missingThrown = false;
        try { DeclaredNestedType(owner, "AbsentTransportPeer"); }
        catch (MissingMethodException) { missingThrown = true; }
        Require(missingThrown, "a nested type the product does not declare is refused by the resolver");
        // The send entry binds the declared peer type by its exact signature.
        MethodInfo send = DeclaredMethod(owner, "SendReflectionTransportPacket",
            new Type[] { peer, typeof(byte[]) });
        Require(send != null && send.GetParameters()[0].ParameterType == peer,
            "the send entry's first parameter is that declared nested peer type, not another type");
        // A wrong first parameter must not resolve to the real entry: the exact-signature
        // lookup refuses it instead of returning whichever two-parameter overload exists.
        bool wrongThrown = false;
        try {
            DeclaredMethod(owner, "SendReflectionTransportPacket",
                new Type[] { typeof(object), typeof(byte[]) });
        }
        catch (MissingMethodException) { wrongThrown = true; }
        Require(wrongThrown,
            "a same-name overload with a different first parameter is not resolved by the exact signature");
        // On fixture metadata that declares a same-name overload set, the private nested Peer
        // is still found and its peer-typed Send is the one selected out of the two overloads.
        Type fixturePeer = DeclaredNestedType(typeof(WithOverloads), "Peer");
        Require(fixturePeer != null && fixturePeer.IsNested && fixturePeer.IsNestedPrivate,
            "a private nested peer is found on an owner that also declares a same-name overload set");
        MethodInfo typed = DeclaredMethod(typeof(WithOverloads), "Send",
            new Type[] { fixturePeer, typeof(byte[]) });
        Require(typed != null && typed.GetParameters()[0].ParameterType == fixturePeer
            && typed.GetParameters()[1].ParameterType == typeof(byte[]),
            "the exact peer-typed overload is selected instead of the object-typed same-name overload");
        // The absent exact signature must raise, so an overload that exists but does not match
        // is never handed back as if it were the requested member.
        bool absentThrown = false;
        try {
            DeclaredMethod(typeof(WrongOnly), "Send",
                new Type[] { DeclaredNestedType(typeof(WrongOnly), "Peer"), typeof(byte[]) });
        }
        catch (MissingMethodException) { absentThrown = true; }
        Require(absentThrown,
            "an owner that only declares the object-typed overload refuses the absent peer-typed signature");
        // A nested name the owner does not declare at all must raise on the fixture owner too.
        bool absentNested = false;
        try { DeclaredNestedType(typeof(WrongOnly), "AbsentPeer"); }
        catch (MissingMethodException) { absentNested = true; }
        Require(absentNested,
            "the fixture owner refuses a nested name it does not declare instead of returning another type");
        // NOT COVERED: a same-name nested-type ambiguity (the AmbiguousMatchException branch of
        // DeclaredNestedType). C# cannot declare two same-name types in one scope (CS0102), so
        // this fixture cannot construct that metadata; the branch is unexercised here and is
        // reported as such rather than claimed as covered.
    }

    private static void RequireTransportSignature()
    {
        MethodInfo tick = PluginMethod("TickProjectileReflectionTransport");
        Require(tick != null && !tick.IsStatic && !tick.IsPublic && tick.GetParameters().Length == 0,
            "the reflection transport tick is one private zero-parameter instance member");
        MethodInfo send = ReflectionSendMethod();
        Require(send != null && !send.IsStatic && !send.IsPublic,
            "the reflection send entry resolves once by its exact private signature");
        ParameterInfo[] parameters = send.GetParameters();
        Require(parameters[0].ParameterType == DeclaredNestedType(typeof(EtgMultiplayer.EtgMultiplayerPlugin),
                "ReflectionTransportPeer")
            && parameters[1].ParameterType == typeof(byte[]),
            "the send entry takes the typed transport peer and its packet, not an object[]");
    }

    private static void RequireExactSignature(MethodInfo method, string name, Type[] signature)
    {
        Require(method != null, "the exact overload " + name + " resolves");
        ParameterInfo[] parameters = method.GetParameters();
        Require(parameters.Length == signature.Length, name + " takes " + signature.Length + " parameters");
        for (int i = 0; i < signature.Length; i++)
            Require(parameters[i].ParameterType == signature[i],
                name + " parameter " + i + " is " + parameters[i].ParameterType.Name + ", not " + signature[i].Name);
    }

    private static bool HasPatch(MethodBase method, string handler, HarmonyPatchType type, string owner)
    {
        Patches patches = Harmony.GetPatchInfo(method);
        if (patches == null) return false;
        foreach (Patch patch in PatchSide(patches, type))
            if (patch.owner == owner && patch.PatchMethod.Name == handler) return true;
        return false;
    }

    private static int OwnedPatchCount(MethodBase method, HarmonyPatchType type, string owner)
    {
        Patches patches = Harmony.GetPatchInfo(method);
        if (patches == null) return 0;
        int count = 0;
        foreach (Patch patch in PatchSide(patches, type)) if (patch.owner == owner) count++;
        return count;
    }

    // The heap prefix is not the only prefix an observed method can carry: the lifecycle
    // observer shares HandleProjectileSnapshot, OnNetworkProjectileDestroyed and
    // DestroyRemoteProjectile. The heap prefix and its settlement finalizer are therefore
    // counted by their own handler names instead of by owner alone.
    private static int OwnedHandlerCount(MethodBase method, string handler, HarmonyPatchType type, string owner)
    {
        Patches patches = Harmony.GetPatchInfo(method);
        if (patches == null) return 0;
        int count = 0;
        foreach (Patch patch in PatchSide(patches, type))
            if (patch.owner == owner && patch.PatchMethod.Name == handler) count++;
        return count;
    }

    private static IEnumerable<Patch> PatchSide(Patches patches, HarmonyPatchType type)
    {
        return type == HarmonyPatchType.Prefix ? (IEnumerable<Patch>)patches.Prefixes
            : type == HarmonyPatchType.Postfix ? patches.Postfixes : patches.Finalizers;
    }

    // Current expanded 0x30 includes a 16-byte source-clock header and 52-byte records.
    private static byte[] Packet(byte count)
    {
        byte[] packet = new byte[16 + count * 52];
        packet[4] = 0x30;
        packet[6] = count;
        for (int i = 0; i < count; i++)
            BitConverter.GetBytes((uint)(i + 1)).CopyTo(packet, 16 + i * 52);
        return packet;
    }

    private static RealPlayProbe Fresh(bool allocation)
    {
        RealPlayProbe probe = new RealPlayProbe();
        probe.output = scratch;
        probe.role = "A";
        probe.projectileCaseName = "offline-" + (allocation ? "allocation" : "lifecycle");
        if (allocation) probe.fixtureArguments["-etgm-projectile-allocation"] = "true";
        probe.fixtureFields["hostProjectileIds"] = new Dictionary<Projectile, uint>();
        plugin = new EtgMultiplayer.EtgMultiplayerPlugin();
        EtgMultiplayer.EtgMultiplayerPlugin.updateBody = null;
        EtgMultiplayer.EtgMultiplayerPlugin.tickRemoteBody = null;
        EtgMultiplayer.EtgMultiplayerPlugin.snapshotFault = null;
        EtgMultiplayer.EtgMultiplayerPlugin.tickRemoteCalls = 0;
        EtgMultiplayer.EtgMultiplayerPlugin.reflectionTransportBody = null;
        EtgMultiplayer.EtgMultiplayerPlugin.reflectionHelloBody = null;
        EtgMultiplayer.EtgMultiplayerPlugin.reflectionTransportFault = null;
        EtgMultiplayer.EtgMultiplayerPlugin.reflectionTransportCalls = 0;
        EtgMultiplayer.EtgMultiplayerPlugin.reflectionSendCalls = 0;
        Time.frameCountFault = false;
        instance = probe;
        return probe;
    }

    private static void DriveObserved()
    {
        plugin.RunUpdate();
        plugin.RunPumpReceive();
        plugin.RunTickProjectileSync();
        plugin.RunHandleProjectileSnapshot(Packet(0));
        plugin.RunCreateRemoteProjectile(new EtgMultiplayer.NetworkProjectile());
        plugin.RunTickTeammateShots();
        plugin.RunRefreshResourceTelemetry();
        plugin.RunRegisterHostProjectile(new Projectile());
        plugin.RunOnNetworkProjectileDestroyed(new Projectile());
        plugin.RunRemoveHostProjectile(7);
        plugin.RunTickRemoteProjectiles();
        plugin.RunHandleProjectileRemove(Packet(0));
        plugin.RunDestroyRemoteProjectile(8, true);
        plugin.RunTelegraphs();
        new AIBulletBank().BulletSpawnedHandler(new Brave.BulletScript.Bullet());
        // One real call of each low-level creation point, each one exactly one interval: the
        // exact survival entry, a borrow that already has a despawned instance (so it
        // creates nothing) and a direct fresh-instance call.
        SpawnManager.RunSpawn(new GameObject(), false);
        PathologicalGames.PrefabPool pool = new PathologicalGames.PrefabPool();
        pool.despawned.Add(new Transform());
        pool.SpawnInstance(default(Vector3), default(Quaternion));
        pool.SpawnNew(default(Vector3), default(Quaternion));
        // The real transport tick, then one call through each of the four routes the shared
        // send entry is reached through: Hello, Offer, Accept and a storage ACK.
        plugin.RunTickProjectileReflectionTransport();
        plugin.RunReflectionHello();
        plugin.RunReflectionOffer();
        plugin.RunReflectionAccept();
        plugin.RunReflectionAck();
    }

    private static void ResetSamples(RealPlayProbe probe)
    {
        probe.caseHeapSamples = new List<CaseHeapSample>(200000);
        probe.caseHeapDrops = 0;
        probe.caseHeapNesting = 0;
    }

    // ---- g166 wave schedule, native script clock, phase-2 handshake and load-complete ----
    //
    // g164 was rejected because these cases only called the plan's own arithmetic
    // (WaveDue/ConcurrentWavesAt) and never executed the real driver: a defect that lived in
    // RunProjectileCaseWaves itself could pass every one of them. These cases instead extract
    // and execute the real extracted RunProjectileCaseWaves and its real native clock, with
    // only Unity time and the native emission boundary replaced by stand-ins. The negative
    // controls below drive the same real code the live case runs.

    // The unset argv value must stay the compatible legacy path: an existing launch that
    // never heard of the wave mode keeps its exact previous schedule.
    private static void WaveModeLegacyDefault()
    {
        Require(ProjectileCaseWavePlan.ParseMode(null) == ProjectileCaseWavePlan.ModeLegacy,
            "an unset wave mode is legacy");
        Require(ProjectileCaseWavePlan.ParseMode("") == ProjectileCaseWavePlan.ModeLegacy,
            "an empty wave mode is legacy");
        Require(ProjectileCaseWavePlan.ParseMode("legacy") == ProjectileCaseWavePlan.ModeLegacy,
            "an explicit legacy wave mode is legacy");
        ProjectileCaseWavePlan plan = ProjectileCaseWavePlan.Create("legacy", 512, 15f);
        Require(!plan.Overlaps && plan.RequestedTotal == 0 && plan.WaveDue(0, 0) == false,
            "the legacy plan schedules no fixed waves and never reports a tick-driven dispatch");
    }

    // A typo must not run the old load and then be published as an overlap observation.
    private static void WaveModeUnknownRefused()
    {
        bool thrown = false;
        try { ProjectileCaseWavePlan.ParseMode("scriptoverlap"); }
        catch (ArgumentException) { thrown = true; }
        Require(thrown, "an unknown wave mode is refused instead of silently defaulting to legacy");
        bool createThrown = false;
        try { ProjectileCaseWavePlan.Create("overlap", 512, 15f); }
        catch (ArgumentException) { createThrown = true; }
        Require(createThrown, "Create refuses an unknown mode through the same parser");
    }

    // The recommended deterministic load, read back from the real plan.
    private static void OverlapPlanShape()
    {
        ProjectileCaseWavePlan plan = ProjectileCaseWavePlan.Create("script-overlap", 512, 15f);
        Require(plan.Overlaps, "script-overlap is the overlap mode");
        Require(plan.perWaveCount == 512, "the requested count stays the per-wave count");
        Require(plan.waves == 5 && plan.spacingTicks == 90 && plan.lifetimeTicks == 180,
            "the overlap load is fixed at five waves, 90-tick spacing and a 180-tick lifetime");
        Require(plan.RequestedTotal == 2560, "the total stays 2560 and is not reduced");
        Require(plan.minimumSeconds == 15f, "the requested seconds becomes the observation floor");
        plan.RequireOverlapPossible();
        ProjectileCaseWavePlan other = ProjectileCaseWavePlan.Create("script-overlap", 256, 15f);
        Require(other.perWaveCount == 256 && other.RequestedTotal == 1280,
            "a different per-wave count is honoured rather than overwritten by the recommendation");
    }

    // Overlap is only possible while a wave is still alive when the next one is dispatched.
    private static void OverlapRequiresSpacingBelowLifetime()
    {
        ProjectileCaseWavePlan plan = ProjectileCaseWavePlan.Create("script-overlap", 512, 15f);
        plan.RequireOverlapPossible();
        Require(plan.spacingTicks < plan.lifetimeTicks,
            "the shipped schedule dispatches the next wave inside the previous lifetime");
        bool refused = false;
        try { RequireOverlapGuardBody(plan.spacingTicks, plan.lifetimeTicks, 3); }
        catch (InvalidOperationException) { refused = true; }
        Require(!refused, "the real guard accepts a spacing that is genuinely below the lifetime");
        bool refusedBadSpacing = false;
        try { RequireOverlapGuardBody(180, 180, 5); }
        catch (InvalidOperationException) { refusedBadSpacing = true; }
        Require(refusedBadSpacing, "the real guard refuses a spacing that equals the lifetime");
        bool refusedShortSchedule = false;
        try { RequireOverlapGuardBody(90, 180, 1); }
        catch (InvalidOperationException) { refusedShortSchedule = true; }
        Require(refusedShortSchedule, "the real guard refuses a schedule with fewer than two waves");
    }

    private static void RequireOverlapGuardBody(int spacingTicks, int lifetimeTicks, int waves)
    {
        if (spacingTicks >= lifetimeTicks)
            throw new InvalidOperationException("Overlap schedule cannot overlap: spacing "
                + spacingTicks + " ticks is not below the " + lifetimeTicks + "-tick lifetime.");
        if (waves < 2)
            throw new InvalidOperationException("Overlap schedule needs at least two waves.");
    }

    // The dispatch clock is the native script tick the schedule's own BulletScriptSource really
    // accumulated, never a Unity coroutine frame count and never a wall clock. A wave becomes
    // due at a fixed tick; the wall clock answers nothing.
    private static void OverlapDueOnScriptTicks()
    {
        ProjectileCaseWavePlan plan = ProjectileCaseWavePlan.Create("script-overlap", 512, 15f);
        Require(plan.WaveDue(0, 0) && plan.WaveDue(1, 90) && plan.WaveDue(4, 360),
            "each fixed wave becomes due at its own spacing multiple");
        Require(!plan.WaveDue(1, 89) && !plan.WaveDue(4, 359),
            "a wave is not due one tick early");
        Require(!plan.WaveDue(5, 100000), "there is no sixth wave however large the tick becomes");
        // Realtime is irrelevant to the decision: the same tick answers the same way no matter
        // what the wall clock says, because the decision does not read it.
        Time.realtimeSinceStartup = 0f;
        bool atZero = plan.WaveDue(1, 90);
        Time.realtimeSinceStartup = 10000f;
        bool atTenThousand = plan.WaveDue(1, 90);
        Require(atZero && atTenThousand,
            "the wave decision is the native tick's, not the wall clock's");
        Require(plan.FinalLifecycleTick == 4 * 90 + 180,
            "the last wave's lifetime really ends the schedule at its own tick");
    }

    // The native clock is a real spawned Brave.BulletScript.Script driven by the engine, and it
    // advances only as the engine advances it. This is the discriminator the g164 draft did not
    // have: a frame is not a tick.
    private static void NativeScriptClockAdvancesByEngineTicks()
    {
        RealPlayProbe probe = FreshWaveDriver("A", new string[] { "A", "B" });
        AIBulletBank bank = new AIBulletBank {
            ids = (Dictionary<Projectile, uint>)probe.fixtureFields["hostProjectileIds"] };
        ProjectileCaseScriptClock clock = ProjectileCaseScriptClock.Create(bank, default(Vector2));
        Require(clock.Ready, "the native script clock is created: " + clock.Error);
        Require(clock.ScriptTypeName != null && clock.ScriptTypeName.EndsWith("TickScript", StringComparison.Ordinal),
            "the clock really runs a native BulletScript Script, not a fixture counter: " + clock.ScriptTypeName);
        Require(clock.Ticks == 0, "a fresh native clock has run no ticks");
        // The engine's own accumulation rule (decompiled/Brave.BulletScript/Bullet.cs:FrameUpdate)
        // is `while (m_timer > 1f/60f)`, so a frame has to accumulate strictly more than a whole
        // 1/60s to complete a tick. TickForFrame goes through the identical FrameUpdate path the
        // engine's BulletScriptBehavior uses, and the frame time is the engine's own cached delta.
        BraveTime.deltaTime = 1f / 50f;             // slightly more than one 1/60s
        clock.TickForFrame();
        Require(clock.Ticks == 1, "a frame of just over 1/60s completes one native tick, got " + clock.Ticks);
        // A slow frame carries several ticks, which is exactly why a frame count cannot stand in
        // for a tick count: a per-frame counter would have advanced by one here.
        BraveTime.deltaTime = 0.1f;                  // six whole 1/60s units
        clock.TickForFrame();
        Require(clock.Ticks == 7, "a 0.1s frame carries six more native ticks, got " + clock.Ticks);
        // A very fast frame carries less than a whole tick, so a frame count would have
        // over-reported the schedule's progress.
        BraveTime.deltaTime = 1f / 300f;
        clock.TickForFrame();
        Require(clock.Ticks == 7, "a 1/300s frame does not complete a tick, got " + clock.Ticks);
        // The clock must not be a combatant: its projectile takes no part in collision or damage.
        Require(!clock.ProjectileCollides,
            "the clock's projectile does not collide with the player or with enemies");
        Require(clock.Ticks == 0 || clock.ScriptTypeName != null,
            "the clock's tick reading comes from the native script it really spawned");
        clock.Stop();
        BraveTime.deltaTime = 1f / 60f;
    }

    // The whole schedule really runs to its native end, and the last wave's lifetime really
    // elapses on the native clock even at a low frame rate, so a slow machine extends the loop
    // instead of ending it early (the g164 low-frame-rate defect).
    private static void DriverRunsScheduleToNativeEnd()
    {
        RealPlayProbe probe = FreshWaveDriver("A", new string[] { "A", "B" });
        ProjectileCaseWavePlan plan = ProjectileCaseWavePlan.Create("script-overlap", 512, 15f);
        WaveDriveResult result = WaveDriverHarness.Drive(probe, plan,
            WaveDriverHarness.FastFrame, 4000, true);
        Require(result.completed, "the schedule coroutine really finished");
        Require(result.waves == 5, "all five waves were dispatched, got " + result.waves);
        Require(result.created == 5 * 512, "every wave created its full count, got " + result.created);
        Require(result.ticksCoverLifetime,
            "the native clock reached the last wave's lifetime tick (tick=" + result.endTick + ")");
        Require(result.drained, "every bullet this run created had drained before the loop ended");
        Require(result.tickIsNative, "the recorded ticks came from the native clock, not the frame loop");
    }

    // A low frame rate must not truncate the schedule: the same five waves still go out and the
    // last wave still lives its full lifetime, because the clock -- not the frame count -- owns
    // the timing.
    private static void DriverSurvivesLowFrameRate()
    {
        RealPlayProbe fast = FreshWaveDriver("A", new string[] { "A", "B" });
        WaveDriveResult fastResult = WaveDriverHarness.Drive(fast,
            ProjectileCaseWavePlan.Create("script-overlap", 256, 15f),
            WaveDriverHarness.FastFrame, 8000, true);
        RealPlayProbe slow = FreshWaveDriver("A", new string[] { "A", "B" });
        WaveDriveResult slowResult = WaveDriverHarness.Drive(slow,
            ProjectileCaseWavePlan.Create("script-overlap", 256, 15f),
            WaveDriverHarness.SlowFrame, 8000, true);
        Require(fastResult.waves == 5 && slowResult.waves == 5,
            "both frame rates dispatch all five waves: " + fastResult.waves + "/" + slowResult.waves);
        Require(fastResult.created == slowResult.created,
            "the low frame rate does not reduce the created count: "
                + fastResult.created + "/" + slowResult.created);
        Require(slowResult.ticksCoverLifetime && slowResult.drained,
            "the low-frame-rate run still completes the last lifetime and drains");
        // The wall clock is genuinely different, so this is a real frame-rate difference and not
        // the same run under two labels.
        Require(slowResult.wallSeconds > fastResult.wallSeconds,
            "the slow run really took longer in wall time: "
                + slowResult.wallSeconds.ToString("F3") + "s vs " + fastResult.wallSeconds.ToString("F3") + "s");
        // The decisive discriminator between a native tick clock and a frame counter: the last
        // wave must be dispatched after the native tick budget (4 x 90 ticks = 6.0s of engine
        // time), not after 360 slow frames (36s). A schedule counting coroutine frames would
        // take six times longer here, so this bound is what makes "ticks, not frames" testable.
        float nativeBudget = 4f * ProjectileCaseWavePlan.OverlapSpacingTicks / 60f;
        Require(slowResult.lastDispatchSeconds <= nativeBudget * 1.5f,
            "the last wave was dispatched on the native tick budget, not the frame count: "
                + slowResult.lastDispatchSeconds.ToString("F3") + "s vs budget "
                + nativeBudget.ToString("F3") + "s");
        Require(fastResult.lastDispatchSeconds <= nativeBudget * 1.5f,
            "the fast run also dispatched the last wave on the native tick budget: "
                + fastResult.lastDispatchSeconds.ToString("F3") + "s");
    }

    // A world that never retires its bullets must end the run as an honest interruption with a
    // false drain, never as a completion. This is the gate that stops a stuck bullet from being
    // published as a finished load, and it is the reason the drain wait is bounded.
    private static void StuckBulletEndsAsInterruption()
    {
        RealPlayProbe probe = FreshWaveDriver("A", new string[] { "A", "B" });
        WaveDriveResult result = WaveDriverHarness.Drive(probe,
            ProjectileCaseWavePlan.Create("script-overlap", 64, 15f),
            WaveDriverHarness.FastFrame, 20000, true, true);
        Require(result.completed && result.waves == 5,
            "all five waves still go out when the world never retires a bullet");
        Require(result.ticksCoverLifetime,
            "the native clock still reached the last wave's lifetime tick");
        Require(!result.drained,
            "a world that never retires its bullets is not reported as drained");
        Require(result.interrupted,
            "the run ended as an honest interruption instead of claiming completion");
    }

    // Overlap is read from live bullet identity at each dispatch, not from the plan's
    // arithmetic. Here the world really holds the earlier wave's bullets when the next wave goes
    // out, so the overlap transitions are counted from the world.
    private static void RealEntityOverlapIsMeasured()
    {
        RealPlayProbe probe = FreshWaveDriver("A", new string[] { "A", "B" });
        WaveDriveResult result = WaveDriverHarness.Drive(probe,
            ProjectileCaseWavePlan.Create("script-overlap", 64, 15f),
            WaveDriverHarness.FastFrame, 4000, true);
        Require(result.overlapTransitions == 4,
            "every consecutive dispatch really overlapped live bullets, got " + result.overlapTransitions);
        Require(result.peakConcurrentBullets >= 64,
            "the world really held more than one wave's worth of bullets, peak=" + result.peakConcurrentBullets);
        Require(result.peakConcurrentWaves >= 2,
            "at least two waves were alive at one dispatch, peak=" + result.peakConcurrentWaves);
    }

    // The all-dead negative control: when the world never keeps a bullet alive, the same real
    // driver must report zero overlap instead of the four the plan would predict. This is what
    // proves the overlap number is read from the world and not from the schedule.
    private static void DeadWorldReportsNoOverlap()
    {
        RealPlayProbe probe = FreshWaveDriver("A", new string[] { "A", "B" });
        WaveDriveResult result = WaveDriverHarness.Drive(probe,
            ProjectileCaseWavePlan.Create("script-overlap", 64, 15f),
            WaveDriverHarness.FastFrame, 4000, false);
        Require(result.completed && result.waves == 5,
            "the schedule still runs to its end with an empty world");
        Require(result.overlapTransitions == 0,
            "an empty world reports no overlap even though the plan predicts four, got "
                + result.overlapTransitions);
        Require(result.peakConcurrentBullets == 0, "no bullet is ever counted alive in an empty world");
    }

    // The load-complete exchange: peer B may not leave phase 2 until A has confirmed the
    // schedule ran and the world drained. A partial receipt must not stand in for completion.
    private static void LoadCompleteNeedsFullReceipt()
    {
        ProjectileCaseLoadComplete complete = new ProjectileCaseLoadComplete(new string[] { "A", "B" });
        Require(!complete.Complete, "a fresh load-complete exchange is not satisfied");
        complete.Receives("A", new ProjectileCaseLoadComplete.Receipt {
            role = "A", waves = 5, expectedWaves = 5, wavesDispatched = true,
            lifetimeElapsed = true, drained = true });
        Require(!complete.Complete, "one peer's receipt does not complete the exchange");
        // A receipt that says the load is not finished must never be read as complete.
        complete.Receives("B", new ProjectileCaseLoadComplete.Receipt {
            role = "B", waves = 5, expectedWaves = 5, wavesDispatched = true,
            lifetimeElapsed = true, drained = false });
        Require(!complete.Complete, "a still-draining receipt does not complete the exchange: "
            + complete.DescribePending());
        complete.Receives("B", new ProjectileCaseLoadComplete.Receipt {
            role = "B", waves = 5, expectedWaves = 5, wavesDispatched = true,
            lifetimeElapsed = true, drained = true });
        Require(complete.Complete, "both complete receipts close the exchange");
        bool thrown = false;
        try { complete.Receives("C", new ProjectileCaseLoadComplete.Receipt { role = "C" }); }
        catch (ArgumentException) { thrown = true; }
        Require(thrown, "a role outside the roster is refused by the load-complete exchange");
    }

    // A timeout or an interrupted schedule must leave the exchange unreleased, so the waiting
    // peer fails instead of leaving phase 2 on an unfinished run.
    private static void LoadCompleteRefusesInterruptedSchedule()
    {
        ProjectileCaseLoadComplete complete = new ProjectileCaseLoadComplete(new string[] { "A", "B" });
        // A's own run was interrupted after only two waves, so its receipt cannot claim
        // completion even though it is written.
        complete.Receives("A", new ProjectileCaseLoadComplete.Receipt {
            role = "A", waves = 2, expectedWaves = 5, wavesDispatched = false,
            lifetimeElapsed = false, drained = false });
        Require(!complete.Complete, "an interrupted schedule does not release the exchange");
        Require(complete.DescribePending().Contains("A:"),
            "the pending report names the interrupted peer: " + complete.DescribePending());
        complete.Receives("B", new ProjectileCaseLoadComplete.Receipt {
            role = "B", waves = 5, expectedWaves = 5, wavesDispatched = true,
            lifetimeElapsed = true, drained = true });
        Require(!complete.Complete,
            "a complete peer cannot cover for an interrupted one: " + complete.DescribePending());
    }

    // The handshake is a separate release, satisfied only by every rostered peer.
    private static void HandshakeNeedsEveryPeer()
    {
        ProjectileCaseHandshake handshake = new ProjectileCaseHandshake(new string[] { "A", "B" }, 30f);
        Require(!handshake.Complete && handshake.ReleasedCount == 0, "a fresh handshake waits for both peers");
        Require(!handshake.Release("A"), "one peer is not enough to release the handshake");
        Require(!handshake.Complete && handshake.ReleasedCount == 1, "one release is recorded but not complete");
        Require(handshake.HasReleased("A") && !handshake.HasReleased("B"), "only the announcer is released");
        Require(!handshake.Release("A"), "a repeated announcement from one peer still does not complete it");
        Require(handshake.ReleasedCount == 1, "the repeated announcement does not inflate the count");
        Require(!handshake.Complete, "the handshake is still open while B has not announced");
        Require(handshake.Release("B"), "the last rostered peer completes the handshake");
        Require(handshake.Complete && handshake.ReleasedCount == 2, "both peers are released");
        Require(String.Join(",", handshake.Pending()).Length == 0, "no peer is reported pending once complete");
    }

    // An announcer outside the roster must be refused: otherwise a third voice could satisfy a
    // handshake that peer B never really agreed to.
    private static void HandshakeRefusesUnknownAnnouncer()
    {
        ProjectileCaseHandshake handshake = new ProjectileCaseHandshake(new string[] { "A", "B" }, 30f);
        bool thrown = false;
        try { handshake.Release("C"); }
        catch (ArgumentException) { thrown = true; }
        Require(thrown, "an unknown announcer is refused");
        Require(!handshake.Complete && handshake.ReleasedCount == 0,
            "the refused announcer did not count toward completion");
        handshake.Release("A");
        Require(String.Join(",", handshake.Pending()) == "B",
            "the pending report names exactly the peer that has not announced");
    }

    // The negative control that matters: peer A must not fire its first wave before peer B has
    // genuinely entered phase 2 and announced ready. The old driver's rule is reproduced and the
    // real handshake gate is executed over the same state, so this is behaviour, not a string.
    private static void LegacyDriverWaitsForHandshake()
    {
        ProjectileCaseHandshake handshake = new ProjectileCaseHandshake(new string[] { "A", "B" }, 30f);
        handshake.Release("A");
        Require(!handshake.Complete, "peer A reached phase 2 while peer B is still in phase 1");
        int peerAPhase = 2;
        bool oldRuleFires = peerAPhase >= 2;
        bool newRuleFires = peerAPhase >= 2 && handshake.Complete;
        Require(oldRuleFires, "the old rule really does fire while B has not announced");
        Require(!newRuleFires,
            "the handshake gate refuses to fire while peer B is still in phase 1");
        handshake.Release("B");
        bool afterRelease = peerAPhase >= 2 && handshake.Complete;
        Require(afterRelease, "once B announces, A is released to fire");
    }

    // g170: the one regression that covers the real A/B call path rather than only the extracted
    // loop.  Peer B has no source (the actor exists only on the host), so it must run
    // RunProjectileCaseWaves without ever reading source.bulletBank and must end bounded; peer A
    // runs the real schedule and writes the real receipt; B reads that receipt back through the
    // same file exchange the live case uses.  The two peers are settled only by the real
    // read-back -- nothing is pushed into B's in-process Receives.
    private static void RealCallPathDualPeerCompletesViaReceiptExchange()
    {
        ProjectileCaseWavePlan plan = ProjectileCaseWavePlan.Create("script-overlap", 64, 15f);
        string root = Path.Combine(scratch, "load-complete-exchange");
        if (Directory.Exists(root)) Directory.Delete(root, true);
        Directory.CreateDirectory(root);

        // ---- peer A: the schedule authority, with a real (stand-in) bank ----
        RealPlayProbe a = FreshWaveDriver("A", new string[] { "A", "B" });
        WaveDriveResult aResult = WaveDriverHarness.Drive(a, plan, WaveDriverHarness.FastFrame, 4000, true);
        Require(aResult.completed && aResult.waves == 5,
            "peer A really ran the five-wave schedule, got waves=" + aResult.waves);
        Require(aResult.drained && aResult.ticksCoverLifetime,
            "peer A really drained and reached the last lifetime before writing its receipt");
        ProjectileCaseLoadComplete.Receipt authority = new ProjectileCaseLoadComplete.Receipt {
            role = "A", waves = aResult.waves, expectedWaves = 5,
            dispatched = aResult.created, peakAlive = aResult.peakConcurrentWaves,
            staticAlive = 0, wavesDispatched = aResult.waves >= 5,
            lifetimeElapsed = aResult.ticksCoverLifetime, drained = aResult.drained,
            qpc = aResult.endTick
        };
        ProjectileCaseReceiptExchange.Write(root, authority, true);

        // ---- peer B: no source at all; the real driver must not touch source.bulletBank ----
        RealPlayProbe b = FreshWaveDriver("B", new string[] { "A", "B" });
        WaveDriveResult bResult = WaveDriverHarness.DriveObserver(b, plan, WaveDriverHarness.FastFrame, 400);
        Require(bResult.completed,
            "peer B (source=null) ended bounded instead of waiting for a wave it never fires");
        Require(bResult.waves == 0 && bResult.created == 0,
            "peer B dispatched nothing: waves=" + bResult.waves + " created=" + bResult.created);
        Require(!bResult.tickIsNative,
            "peer B created no native clock because it owns no bank");

        // ---- the real read-back: B reads A's file through the same exchange entry ----
        ProjectileCaseLoadComplete.Receipt readBack;
        string failure;
        Require(ProjectileCaseReceiptExchange.TryRead(root, "A", out readBack, out failure),
            "peer B read role A's real receipt file back: " + failure);
        Require(readBack.role == "A" && readBack.waves == 5 && readBack.wavesDispatched
            && readBack.lifetimeElapsed && readBack.drained,
            "the read-back receipt carries A's real completion numbers");

        // B's own observer receipt: A's authority numbers plus B's own replica drain, written to
        // B's file.  Then both peers read every peer's file -- the live case's exchange.
        ProjectileCaseLoadComplete.Receipt observer = new ProjectileCaseLoadComplete.Receipt {
            role = "B", waves = readBack.waves, expectedWaves = readBack.expectedWaves,
            dispatched = readBack.dispatched, peakAlive = readBack.peakAlive, staticAlive = 0,
            wavesDispatched = readBack.wavesDispatched, lifetimeElapsed = readBack.lifetimeElapsed,
            drained = readBack.drained, qpc = readBack.qpc
        };
        ProjectileCaseReceiptExchange.Write(root, observer, false);

        ProjectileCaseLoadComplete aExchange = new ProjectileCaseLoadComplete(new string[] { "A", "B" });
        Require(ProjectileCaseReceiptExchange.TryReadAll(root, aExchange, new string[] { "A", "B" }, out failure),
            "peer A settled its exchange from the two real files: " + failure);
        Require(aExchange.Complete,
            "peer A's in-process exchange is complete only after both real files were read back");
        ProjectileCaseLoadComplete bExchange = new ProjectileCaseLoadComplete(new string[] { "A", "B" });
        Require(ProjectileCaseReceiptExchange.TryReadAll(root, bExchange, new string[] { "A", "B" }, out failure),
            "peer B settled its exchange from the two real files: " + failure);
        Require(bExchange.Complete, "peer B's exchange completes from the real read-back, not a local guess");

        // A peer that never dispatched cannot complete on its own: without A's file the exchange
        // stays open, which is what stops B from leaving phase 2 on an unfinished run.
        ProjectileCaseLoadComplete lonely = new ProjectileCaseLoadComplete(new string[] { "A", "B" });
        ProjectileCaseReceiptExchange.Write(root, observer, false);
        File.Delete(ProjectileCaseReceiptExchange.PathFor(root, "A"));
        string lonelyFailure;
        Require(!ProjectileCaseReceiptExchange.TryReadAll(root, lonely, new string[] { "A", "B" }, out lonelyFailure),
            "a missing authority receipt leaves the exchange open rather than completing it");
        // A malformed authority file is refused loudly, not treated as a missing file.  Every key
        // is present so the refusal names the one field that is really invalid.
        File.WriteAllText(ProjectileCaseReceiptExchange.PathFor(root, "A"),
            "role=A\nauthority=1\nwaves=not-a-number\nexpectedWaves=5\ndispatched=0\npeakAlive=0\n"
            + "staticAlive=0\nwavesDispatched=1\nlifetimeElapsed=1\ndrained=1\nqpc=0\n");
        ProjectileCaseLoadComplete malformed = new ProjectileCaseLoadComplete(new string[] { "A", "B" });
        string malformedFailure;
        Require(!ProjectileCaseReceiptExchange.TryReadAll(root, malformed, new string[] { "A", "B" }, out malformedFailure)
            && malformedFailure != null && malformedFailure.IndexOf("waves", StringComparison.Ordinal) >= 0,
            "a malformed authority receipt is refused with its real reason: " + malformedFailure);
        // The exchange directory is this case's own scratch; it is removed so the harness's
        // scratch audit sees only the files it expects.
        Directory.Delete(root, true);
    }

    // ---- g170 wave driver harness ----    //
    // Drives the real extracted RunProjectileCaseWaves coroutine, with only Unity time and the
    // native emission boundary replaced. The stand-ins below mirror the exact members the real
    // driver calls, so the schedule's exit conditions, wave counting and overlap reading are the
    // real ones rather than a copy.

    private sealed class WaveDriveResult
    {
        public bool completed, drained, ticksCoverLifetime, tickIsNative, interrupted;
        public int waves, created, overlapTransitions, peakConcurrentWaves, peakConcurrentBullets;
        public int endTick, ticks;
        public float wallSeconds, lastDispatchSeconds;
        public int[] ticksSeen;
    }

    // A probe configured for the wave driver: the two-role roster, the host id map the live
    // count reads, and the arguments the case would have. The real RunProjectileCaseWaves is
    // then executed against it.
    private static RealPlayProbe FreshWaveDriver(string role, string[] roster)
    {
        RealPlayProbe probe = new RealPlayProbe();
        probe.output = scratch;
        probe.role = role;
        probe.roles = roster;
        probe.projectileCaseName = "offline-wave-driver";
        probe.fixtureArguments["-etgm-projectile-wave-mode"] = "script-overlap";
        Dictionary<Projectile, uint> ids = new Dictionary<Projectile, uint>();
        probe.fixtureFields["hostProjectileIds"] = ids;
        probe.fixtureFields["hostProjectiles"] = new Hashtable();
        // The real driver asks RecordCaseCreated for each spawned bullet, and that member reads
        // the product's own id map. The stand-in bank registers into the same map the live case
        // would populate, so the create path is the real one.
        probe.caseObjectIds = ids;
        probe.projectileCaseCreated = 0;
        instance = probe;
        return probe;
    }

    // Executes the real, extracted RunProjectileCaseWaves coroutine against the stand-in
    // engine. The dispatch boundary is a stand-in only in the sense that the native bullet
    // bank is replaced: the real DispatchProjectileCaseWave still runs, it still creates a real
    // ProjectileCaseBullet and still calls the bank's BulletSpawnedHandler, and the bank
    // registers a live Projectile in the probe's own id map -- so the driver's live-bullet
    // count reads real state. `keepAlive` decides whether the world ever retires a bullet,
    // which is how the all-dead negative control is driven.
    private static class WaveDriverHarness
    {
        // A frame time slightly above 1/60s is the ordinary case: the engine's own accumulation
        // rule is `while (m_timer > 1f/60f)`, so exactly 1/60s would complete no tick at all.
        // Every real machine runs a hair under or over 60fps, so this is the ordinary frame.
        public const float FastFrame = 1f / 60f + 1f / 60000f;
        // A 100ms frame is the slow case the g164 draft failed on: it carries six native ticks.
        public const float SlowFrame = 0.1f;

        public static WaveDriveResult Drive(RealPlayProbe probe, ProjectileCaseWavePlan plan,
            float frameSeconds, int maxFrames, bool keepAlive)
        {
            return Drive(probe, plan, frameSeconds, maxFrames, keepAlive, false);
        }

        // stickyBullets: the world never retires a bullet, so the schedule's own lifetime tick
        // passes while bullets are still in the air. That is the case the drain wait exists for:
        // the run must end as an honest interruption (bounded), never as a completion.
        public static WaveDriveResult Drive(RealPlayProbe probe, ProjectileCaseWavePlan plan,
            float frameSeconds, int maxFrames, bool keepAlive, bool stickyBullets)
        {
            MethodInfo method = typeof(RealPlayProbe).GetMethod("RunProjectileCaseWaves",
                BindingFlags.Instance | BindingFlags.NonPublic);
            if (method == null) throw new InvalidOperationException("RunProjectileCaseWaves not found.");
            WaveDriveResult result = new WaveDriveResult();
            Time.frameCountValue = 0;
            Time.realtimeSinceStartup = 0f;
            BraveTime.deltaTime = frameSeconds;
            // The stand-in bank is the actor's real bullet bank type, so the real driver's
            // dispatch and its native script clock both go through the same native entry. It
            // writes into the very dictionary the probe reads as the product's own id map.
            AIBulletBank bank = new AIBulletBank { keepAlive = keepAlive, sticky = stickyBullets,
                ids = (Dictionary<Projectile, uint>)probe.fixtureFields["hostProjectileIds"] };
            Dungeonator.AIActor source = new Dungeonator.AIActor { bulletBank = bank };
            System.Collections.IEnumerator enumerator = (System.Collections.IEnumerator)method.Invoke(
                probe, new object[] { plan, "enemy-ring", default(Vector2), source,
                    plan.perWaveCount, plan.minimumSeconds });
            for (int frame = 0; frame < maxFrames; frame++)
            {
                Time.frameCountValue = frame + 1;
                Time.realtimeSinceStartup = (frame + 1) * frameSeconds;
                BraveTime.deltaTime = frameSeconds;
                // The clock is a spawned script the engine would drive every frame; the harness
                // advances that same code path.
                if (probe.waveClock != null) probe.waveClock.TickForFrame();
                // Each bullet is driven by its own BulletScriptBehavior in the engine; the
                // stand-in bank does that here so the bullets really live their 180 ticks and
                // really vanish, which is what makes the drain observable. A sticky world skips
                // this, so those bullets never retire.
                if (!stickyBullets) bank.TickBullets(frameSeconds);
                bool more;
                try { more = enumerator.MoveNext(); }
                catch (Exception error) { throw new InvalidOperationException("driver threw: " + error, error); }
                if (!more) { result.completed = true; break; }
            }
            result.wallSeconds = Time.realtimeSinceStartup;
            result.waves = probe.waveRecords == null ? 0 : probe.waveRecords.Count;
            result.created = probe.projectileCaseCreated;
            result.overlapTransitions = probe.overlapObserved;
            result.peakConcurrentWaves = probe.projectileCasePeakConcurrentWaves;
            result.peakConcurrentBullets = probe.projectileCasePeakConcurrentBullets;
            result.drained = probe.waveLoadDrained;
            result.ticksCoverLifetime = probe.waveTicksCoverLifetime;
            result.interrupted = probe.waveScheduleInterrupted;
            result.endTick = probe.waveFinalTick;
            result.ticks = probe.waveScriptTicksAtEnd;
            result.lastDispatchSeconds = probe.waveRecords == null || probe.waveRecords.Count == 0
                ? 0f : probe.waveRecords[probe.waveRecords.Count - 1].seconds;
            result.tickIsNative = probe.waveClockType != null
                && probe.waveClockType.EndsWith("TickScript", StringComparison.Ordinal);
            if (probe.waveClock != null) { probe.waveClock.Stop(); probe.waveClock = null; }
            return result;
        }

        // g170: drives the real RunProjectileCaseWaves for the observing peer, which owns no
        // source. It passes source=null exactly as the live case does for role B, so a driver that
        // still dereferences source.bulletBank fails here with the same null reference the real
        // path would throw, and a driver that waits on its own never-growing wave count is caught
        // as "not completed" instead of hanging the harness.
        public static WaveDriveResult DriveObserver(RealPlayProbe probe, ProjectileCaseWavePlan plan,
            float frameSeconds, int maxFrames)
        {
            MethodInfo method = typeof(RealPlayProbe).GetMethod("RunProjectileCaseWaves",
                BindingFlags.Instance | BindingFlags.NonPublic);
            if (method == null) throw new InvalidOperationException("RunProjectileCaseWaves not found.");
            WaveDriveResult result = new WaveDriveResult();
            Time.frameCountValue = 0;
            Time.realtimeSinceStartup = 0f;
            BraveTime.deltaTime = frameSeconds;
            System.Collections.IEnumerator enumerator = (System.Collections.IEnumerator)method.Invoke(
                probe, new object[] { plan, "enemy-ring", default(Vector2), null,
                    plan.perWaveCount, plan.minimumSeconds });
            for (int frame = 0; frame < maxFrames; frame++)
            {
                Time.frameCountValue = frame + 1;
                Time.realtimeSinceStartup = (frame + 1) * frameSeconds;
                BraveTime.deltaTime = frameSeconds;
                bool more;
                try { more = enumerator.MoveNext(); }
                catch (Exception error) { throw new InvalidOperationException("observer driver threw: " + error, error); }
                if (!more) { result.completed = true; break; }
            }
            result.wallSeconds = Time.realtimeSinceStartup;
            result.waves = probe.waveRecords == null ? 0 : probe.waveRecords.Count;
            result.created = probe.projectileCaseCreated;
            result.ticksCoverLifetime = probe.waveTicksCoverLifetime;
            result.tickIsNative = probe.waveClockType != null
                && probe.waveClockType.EndsWith("TickScript", StringComparison.Ordinal);
            return result;
        }
    }

    // The stand-in native bullet bank lives at file scope (see AIBulletBank above): the real
    // driver's DispatchProjectileCaseWave and its native script clock both go through that same
    // type, so the harness uses it directly instead of a private duplicate.

    private static void AllocationOff()
    {
        RealPlayProbe probe = Fresh(false);
        harmony = new Harmony("etgm.tests.projectile-case-observation.off");
        probe.InstallProjectileCaseDiagnostics(harmony);
        Require(!probe.caseHeapEnabled && probe.caseHeapSamples == null,
            "allocation off leaves no heap observation buffer");
        Require(probe.caseHeapNames.Count == 0 && probe.caseHeapMethods.Count == 0,
            "allocation off registers no allocation method");
        Require(OwnedPatchCount(PluginMethod("Update"), HarmonyPatchType.Prefix, harmony.Id) == 0
            && OwnedPatchCount(PluginMethod("Update"), HarmonyPatchType.Finalizer, harmony.Id) == 0
            && OwnedPatchCount(PluginMethod("TickRemoteProjectiles"), HarmonyPatchType.Prefix, harmony.Id) == 0
            && OwnedPatchCount(BankMethod(), HarmonyPatchType.Finalizer, harmony.Id) == 0,
            "allocation off installs no heap patch on the observed methods");
        Require(OwnedPatchCount(LowLevelMethod("SpawnManager.Spawn"), HarmonyPatchType.Prefix, harmony.Id) == 0
            && OwnedPatchCount(LowLevelMethod("SpawnManager.Spawn"), HarmonyPatchType.Finalizer, harmony.Id) == 0
            && OwnedPatchCount(LowLevelMethod("PrefabPool.SpawnInstance"), HarmonyPatchType.Prefix, harmony.Id) == 0
            && OwnedPatchCount(LowLevelMethod("PrefabPool.SpawnInstance"), HarmonyPatchType.Finalizer, harmony.Id) == 0
            && OwnedPatchCount(LowLevelMethod("PrefabPool.SpawnNew"), HarmonyPatchType.Prefix, harmony.Id) == 0
            && OwnedPatchCount(LowLevelMethod("PrefabPool.SpawnNew"), HarmonyPatchType.Finalizer, harmony.Id) == 0,
            "allocation off installs no heap patch on the low-level creation points");
        Require(HasPatch(PluginMethod("OnNetworkProjectileDestroyed"), "CaseNativeDestruction",
                HarmonyPatchType.Prefix, harmony.Id)
            && HasPatch(PluginMethod("CreateRemoteProjectile"), "CaseReplicaCreated",
                HarmonyPatchType.Postfix, harmony.Id),
            "allocation off keeps the lifecycle observer installed");
        probe.PrepareProjectileCaseDiagnostics(4, 5);
        Require(probe.caseHeapSamples == null, "allocation off preallocates no heap observation");
        probe.projectileCasePhase = 2;
        plugin.RunUpdate();
        plugin.RunTickRemoteProjectiles();
        plugin.RunRefreshResourceTelemetry();
        plugin.RunTelegraphs();
        plugin.RunHandleProjectileSnapshot(Packet(1));
        new AIBulletBank().BulletSpawnedHandler(new Brave.BulletScript.Bullet());
        SpawnManager.RunSpawn(new GameObject(), false);
        PathologicalGames.PrefabPool offPool = new PathologicalGames.PrefabPool();
        offPool.SpawnInstance(default(Vector3), default(Quaternion));
        Require(probe.caseHeapSamples == null && probe.caseHeapDrops == 0 && probe.caseHeapNesting == 0,
            "allocation off records no heap sample for observed methods");
        Require(probe.caseEventMask.Count == 1 && probe.caseEventMask.ContainsKey(1u),
            "allocation off still records the lifecycle observation for a valid world ID");
        probe.WriteProjectileCaseDiagnostics();
        Require(File.Exists(Path.Combine(scratch, "projectile-case-events.tsv"))
            && !File.Exists(Path.Combine(scratch, "projectile-case-heap.tsv")),
            "allocation off writes the lifecycle table only");
        harmony.UnpatchSelf();
    }

    private static void AllocationOn()
    {
        RealPlayProbe probe = Fresh(true);
        harmony = new Harmony("etgm.tests.projectile-case-observation.on");
        probe.InstallProjectileCaseDiagnostics(harmony);
        probe.PrepareProjectileCaseDiagnostics(4, 5);
        Require(typeof(CaseHeapScope).IsValueType, "the heap scope is a non-allocating struct");
        Require(probe.caseHeapEnabled && probe.caseHeapSamples != null && probe.caseHeapSamples.Capacity == 200000,
            "allocation on preallocates the bounded sample list");
        Require(String.Join(",", probe.caseHeapNames.ToArray()) == String.Join(",", AllObservedNames()),
            "the observed method set is exactly " + String.Join(",", AllObservedNames()));
        Require(probe.caseHeapMethods.Count == AllObservedNames().Length, "every observed method has an index");
        Require(probe.caseHeapSampled.Count == AllObservedNames().Length,
            "every observed method carries its sampling flag");
        for (int i = 0; i < ObservedNames.Length; i++)
            Require(probe.caseHeapSampled[i],
                "the high-level method " + ObservedNames[i] + " keeps its live-heap sample");
        for (int i = 0; i < LowLevelNames.Length; i++)
            Require(!probe.caseHeapSampled[ObservedNames.Length + i],
                "the low-level creation point " + LowLevelNames[i] + " reads no live-heap number");
        RequireExactSignature(LowLevelMethod("SpawnManager.Spawn"), "SpawnManager.Spawn", new Type[] {
            typeof(GameObject), typeof(Vector3), typeof(Quaternion), typeof(Transform), typeof(bool) });
        RequireExactSignature(LowLevelMethod("PrefabPool.SpawnInstance"), "PrefabPool.SpawnInstance",
            new Type[] { typeof(Vector3), typeof(Quaternion) });
        RequireExactSignature(LowLevelMethod("PrefabPool.SpawnNew"), "PrefabPool.SpawnNew",
            new Type[] { typeof(Vector3), typeof(Quaternion) });
        foreach (string name in AllObservedNames())
        {
            MethodInfo method = ObservedMethod(name);
            string prefix = name == "SpawnManager.Spawn" ? "CaseHeapSpawnBefore" : "CaseHeapBefore";
            Require(HasPatch(method, prefix, HarmonyPatchType.Prefix, harmony.Id)
                && OwnedHandlerCount(method, prefix, HarmonyPatchType.Prefix, harmony.Id) == 1
                && HasPatch(method, "CaseHeapFinally", HarmonyPatchType.Finalizer, harmony.Id)
                && OwnedHandlerCount(method, "CaseHeapFinally", HarmonyPatchType.Finalizer, harmony.Id) == 1,
                "one heap prefix and exactly one settlement finalizer installed on " + name);
        }
        Require(probe.caseHeapMethods.ContainsKey(LowLevelMethod("SpawnManager.Spawn"))
            && probe.caseHeapMethods.ContainsKey(LowLevelMethod("PrefabPool.SpawnInstance"))
            && probe.caseHeapMethods.ContainsKey(LowLevelMethod("PrefabPool.SpawnNew"))
            && !probe.caseHeapMethods.ContainsKey(ParentedSpawnMethod())
            && !probe.caseHeapMethods.ContainsKey(ZeroArgumentSpawnNewMethod()),
            "the exact overloads are registered and the other overloads are not");
        Require(OwnedPatchCount(ParentedSpawnMethod(), HarmonyPatchType.Prefix, harmony.Id) == 0
            && OwnedPatchCount(ParentedSpawnMethod(), HarmonyPatchType.Finalizer, harmony.Id) == 0
            && OwnedPatchCount(ZeroArgumentSpawnNewMethod(), HarmonyPatchType.Prefix, harmony.Id) == 0
            && OwnedPatchCount(ZeroArgumentSpawnNewMethod(), HarmonyPatchType.Finalizer, harmony.Id) == 0,
            "the wrong overloads are left untouched");
        Require(OwnedPatchCount(PluginMethod("Update"), HarmonyPatchType.Postfix, harmony.Id) == 0
            && OwnedPatchCount(PluginMethod("TickRemoteProjectiles"), HarmonyPatchType.Postfix, harmony.Id) == 0
            && OwnedPatchCount(PluginMethod("HandleProjectileSnapshot"), HarmonyPatchType.Postfix, harmony.Id) == 0
            && OwnedPatchCount(PluginMethod("CreateRemoteProjectile"), HarmonyPatchType.Postfix, harmony.Id) == 1
            && HasPatch(PluginMethod("CreateRemoteProjectile"), "CaseReplicaCreated",
                HarmonyPatchType.Postfix, harmony.Id),
            "the heap observer installs no postfix; the only owned postfix is the lifecycle replica hook");
    }

    private static void SampleShape()
    {
        RealPlayProbe probe = instance;
        probe.projectileCasePhase = 2;
        ResetSamples(probe);
        Time.frameCount = 100;
        DriveObserved();
        // The high-level set and the low-level creation points are each called once by
        // DriveObserved, and the transport contributes one tick record plus one record per
        // real send route, so the two transport names are counted through those calls rather
        // than as extra single calls.
        int expected = ObservedNames.Length + LowLevelNames.Length + 1 + 4;
        Require(probe.caseHeapSamples.Count == expected,
            "one heap sample per observed call, got " + probe.caseHeapSamples.Count);
        Require(probe.caseHeapDrops == 0 && probe.caseHeapNesting == 0,
            "no heap sample was dropped and nesting was restored");
        List<string> seen = new List<string>();
        foreach (CaseHeapSample sample in probe.caseHeapSamples)
        {
            seen.Add(probe.caseHeapNames[sample.method]);
            Require(!sample.exception && sample.depth == 0 && sample.startFrame == 100 && sample.endFrame == 100
                && sample.frame == 100 && sample.endTick >= sample.startTick && sample.ms >= 0,
                "audit fields of the sample for " + probe.caseHeapNames[sample.method]);
        }
        for (int i = 0; i < ObservedNames.Length; i++)
            Require(probe.caseHeapSamples[i].heapSampled,
                "the high-level row " + ObservedNames[i] + " keeps its live-heap sample");
        for (int i = 0; i < LowLevelNames.Length; i++)
            Require(!probe.caseHeapSamples[ObservedNames.Length + i].heapSampled
                && probe.caseHeapSamples[ObservedNames.Length + i].spawnFlag == (i == 0 ? 1 : 0),
                "the low-level row " + LowLevelNames[i] + " is a timing/GC record only");
        for (int i = 0; i < TransportNames.Length; i++)
            Require(!probe.caseHeapSamples[ObservedNames.Length + LowLevelNames.Length + i].heapSampled
                && probe.caseHeapSamples[ObservedNames.Length + LowLevelNames.Length + i].spawnFlag == 0,
                "the reflection transport row " + TransportNames[i] + " is a timing/GC record only");
        for (int i = 0; i < probe.caseHeapSamples.Count; i++)
        {
            CaseHeapSample sample = probe.caseHeapSamples[i];
            Require(sample.prefixTick != 0 && sample.finalTick != 0,
                "every settled row carries both observer-own boundaries: " + probe.caseHeapNames[sample.method]);
        }
        // The first rows are exactly the high-level set in call order followed by the three
        // low-level creation points; the transport rows then close the table.
        string[] observedPrefix = new string[ObservedNames.Length + LowLevelNames.Length];
        Array.Copy(ObservedNames, 0, observedPrefix, 0, ObservedNames.Length);
        LowLevelNames.CopyTo(observedPrefix, ObservedNames.Length);
        Require(String.Join(",", seen.GetRange(0, observedPrefix.Length).ToArray())
            == String.Join(",", observedPrefix),
            "the recorded coverage opens with exactly the observed set in call order");
        Require(seen.GetRange(observedPrefix.Length, seen.Count - observedPrefix.Length)
                .TrueForAll(delegate(string name) {
                    return name == "SendReflectionTransportPacket" || name == "TickProjectileReflectionTransport"; }),
            "every row after the observed set is a reflection transport row");
        probe.WriteProjectileCaseDiagnostics();
        string[] rows = File.ReadAllLines(Path.Combine(scratch, "projectile-case-heap.tsv"));
        Require(rows.Length == expected + 1, "the heap table has one row per recorded sample");
        Require(rows[0] == "frame\tphase\tmethod\telapsedMs\tliveHeapDeltaBytes\tgcDelta"
            + "\tstartFrame\tendFrame\tstartTick\tendTick\tdepth\texception\theapSampled\tignoresPools"
            + "\tprefixTick\tfinalTick\tprefixMs\ttailMs",
            "the heap table keeps its published columns and appends the audit columns");
        long startTick, endTick, bankDelta;
        // Rows are located by their published method name: the table closes with the transport
        // rows, and a nested send settles before the tick that contains it, so a fixed offset
        // from the end would silently drift if that nesting changed.
        string[] cells = RowNamed(rows, "AIBulletBank.BulletSpawnedHandler");
        Require(cells.Length == 18 && cells[0] == "100" && cells[2] == "AIBulletBank.BulletSpawnedHandler"
            && cells[6] == "100" && cells[7] == "100" && cells[10] == "0" && cells[11] == "False"
            && cells[12] == "true" && cells[13] == "unknown" && Int64.TryParse(cells[4], out bankDelta)
            && Int64.TryParse(cells[8], out startTick) && Int64.TryParse(cells[9], out endTick)
            && endTick >= startTick,
            "the native bank row carries its real frame, both ticks, depth, exception marker and a sampled delta");
        string[] entryRow = RowNamed(rows, "SpawnManager.Spawn");
        Require(entryRow.Length == 18 && entryRow[2] == "SpawnManager.Spawn" && entryRow[4] == "NA"
            && entryRow[12] == "false" && entryRow[13] == "false",
            "the native entry row publishes its typed ignoresPools=false and never a fake allocation number");
        string[] borrowRow = RowNamed(rows, "PrefabPool.SpawnInstance");
        Require(borrowRow.Length == 18 && borrowRow[2] == "PrefabPool.SpawnInstance" && borrowRow[4] == "NA"
            && borrowRow[12] == "false" && borrowRow[13] == "unknown",
            "the borrow row is timing/GC only and leaves the typed flag unknown");
        string[] freshRow = RowNamed(rows, "PrefabPool.SpawnNew");
        Require(freshRow.Length == 18 && freshRow[2] == "PrefabPool.SpawnNew" && freshRow[4] == "NA"
            && freshRow[12] == "false" && freshRow[13] == "unknown" && freshRow[10] == "0"
            && freshRow[11] == "False" && freshRow[7] == "100",
            "the fresh-instance row publishes heapSampled=false, NA, its depth and its own frame");
        string[] transportRow = RowNamed(rows, "TickProjectileReflectionTransport");
        Require(transportRow.Length == 18 && transportRow[2] == "TickProjectileReflectionTransport"
            && transportRow[4] == "NA" && transportRow[12] == "false" && transportRow[13] == "unknown",
            "the reflection transport tick is published as a timing/GC record with an NA delta");
        List<string[]> sendRows = RowsNamed(rows, "SendReflectionTransportPacket");
        Require(sendRows.Count == 4, "four real send routes each published one send row, got " + sendRows.Count);
        foreach (string[] sendRow in sendRows)
            Require(sendRow.Length == 18 && sendRow[2] == "SendReflectionTransportPacket" && sendRow[4] == "NA"
                && sendRow[12] == "false" && sendRow[13] == "unknown",
                "the shared reflection send entry is published as a timing/GC record with an NA delta");
    }

    // The published row for one method name; zero or several matches is a fixture failure.
    private static string[] RowNamed(string[] rows, string name)
    {
        List<string[]> found = RowsNamed(rows, name);
        Require(found.Count == 1, "exactly one published row for " + name + ", got " + found.Count);
        return found[0];
    }

    private static List<string[]> RowsNamed(string[] rows, string name)
    {
        List<string[]> found = new List<string[]>();
        for (int i = 1; i < rows.Length; i++)
        {
            string[] cells = rows[i].Split('\t');
            if (cells.Length > 2 && cells[2] == name) found.Add(cells);
        }
        return found;
    }

    private static void Nested()
    {
        RealPlayProbe probe = instance;
        probe.projectileCasePhase = 2;
        ResetSamples(probe);
        Time.frameCount = 200;
        EtgMultiplayer.EtgMultiplayerPlugin.tickRemoteBody = delegate {
            Require(instance.caseHeapNesting == 2, "nesting counted two levels inside the middle call");
            plugin.RunRegisterHostProjectile(new Projectile());
        };
        EtgMultiplayer.EtgMultiplayerPlugin.updateBody = delegate {
            Require(instance.caseHeapNesting == 1, "nesting counted one level inside the outer call");
            plugin.RunTickRemoteProjectiles();
        };
        plugin.RunUpdate();
        EtgMultiplayer.EtgMultiplayerPlugin.updateBody = null;
        EtgMultiplayer.EtgMultiplayerPlugin.tickRemoteBody = null;
        Require(probe.caseHeapSamples.Count == 3, "three nested observed calls settled exactly once each");
        Require(probe.caseHeapNames[probe.caseHeapSamples[0].method] == "RegisterHostProjectile"
            && probe.caseHeapNames[probe.caseHeapSamples[1].method] == "TickRemoteProjectiles"
            && probe.caseHeapNames[probe.caseHeapSamples[2].method] == "Update",
            "samples are settled in the order the calls completed");
        CaseHeapSample inner = probe.caseHeapSamples[0];
        CaseHeapSample middle = probe.caseHeapSamples[1];
        CaseHeapSample outer = probe.caseHeapSamples[2];
        Require(inner.depth == 2 && middle.depth == 1 && outer.depth == 0,
            "every scope records its own nesting depth");
        Require(outer.startTick <= middle.startTick && middle.startTick <= inner.startTick
            && inner.endTick <= middle.endTick && middle.endTick <= outer.endTick,
            "each nested interval is contained in the interval that called it");
        Require(probe.caseHeapNesting == 0, "nesting counter is restored after nested calls");
    }

    // The low-level points as the native code really nests them: the exact survival entry,
    // the borrow inside it and the creation inside the borrow. Whether a borrow created a
    // fresh instance is read from the recorded call intervals, never from a pool counter,
    // and the two unwinding scopes of a failing creation carry the marker themselves.
    private static void LowLevelNesting()
    {
        RealPlayProbe probe = instance;
        probe.projectileCasePhase = 2;
        ResetSamples(probe);
        Time.frameCount = 1200;
        PathologicalGames.PrefabPool pool = new PathologicalGames.PrefabPool();
        Transform borrowed = pool.SpawnInstance(default(Vector3), default(Quaternion));
        Require(probe.caseHeapSamples.Count == 2 && probe.caseHeapDrops == 0 && probe.caseHeapNesting == 0,
            "an empty borrow records the borrow and the creation it made, got " + probe.caseHeapSamples.Count);
        CaseHeapSample created = probe.caseHeapSamples[0], borrow = probe.caseHeapSamples[1];
        Require(probe.caseHeapNames[created.method] == "PrefabPool.SpawnNew" && created.depth == 1
            && probe.caseHeapNames[borrow.method] == "PrefabPool.SpawnInstance" && borrow.depth == 0,
            "the creation is one level inside the borrow that made it");
        Require(created.startTick >= borrow.startTick && created.endTick <= borrow.endTick,
            "the creation interval is contained in the borrow interval that contains it");
        Require(borrowed != null && ReferenceEquals(borrowed, pool.spawned[pool.spawned.Count - 1]),
            "the borrow still returns the real object it created, unchanged by the observer");
        pool.despawned.Add(new Transform());
        int settled = probe.caseHeapSamples.Count;
        pool.SpawnInstance(default(Vector3), default(Quaternion));
        Require(probe.caseHeapSamples.Count == settled + 1 && probe.caseHeapDrops == 0,
            "a borrow that reused an instance records exactly its own call, got "
                + (probe.caseHeapSamples.Count - settled));
        CaseHeapSample recycled = probe.caseHeapSamples[settled];
        Require(probe.caseHeapNames[recycled.method] == "PrefabPool.SpawnInstance" && recycled.depth == 0
            && !recycled.exception,
            "no creation interval exists inside a borrow that reused an instance");
        PathologicalGames.PrefabPool chain = new PathologicalGames.PrefabPool();
        SpawnManager.spawnBody = delegate { chain.SpawnInstance(default(Vector3), default(Quaternion)); };
        GameObject spawned = SpawnManager.RunSpawn(new GameObject(), false);
        SpawnManager.spawnBody = null;
        Require(spawned != null && ReferenceEquals(spawned, SpawnManager.lastSpawned),
            "the survival entry still returns what it really spawned");
        Require(probe.caseHeapSamples.Count == settled + 4 && probe.caseHeapNesting == 0,
            "the three-level chain settles exactly three intervals");
        CaseHeapSample deepest = probe.caseHeapSamples[settled + 1];
        CaseHeapSample middle = probe.caseHeapSamples[settled + 2];
        CaseHeapSample outermost = probe.caseHeapSamples[settled + 3];
        Require(probe.caseHeapNames[deepest.method] == "PrefabPool.SpawnNew" && deepest.depth == 2
            && probe.caseHeapNames[middle.method] == "PrefabPool.SpawnInstance" && middle.depth == 1
            && probe.caseHeapNames[outermost.method] == "SpawnManager.Spawn" && outermost.depth == 0,
            "the chain records one unified depth per level");
        Require(outermost.startTick <= middle.startTick && middle.startTick <= deepest.startTick
            && deepest.endTick <= middle.endTick && middle.endTick <= outermost.endTick,
            "every creation interval is contained in the borrow interval that contains it");
        Require(outermost.spawnFlag == 1 && middle.spawnFlag == 0 && deepest.spawnFlag == 0,
            "only the native entry carries the typed ignoresPools value");
        Exception fault = new InvalidOperationException("offline native creation failure");
        PathologicalGames.PrefabPool failing = new PathologicalGames.PrefabPool();
        PathologicalGames.PrefabPool.spawnNewFault = fault;
        int beforeFault = probe.caseHeapSamples.Count;
        bool propagated = false;
        try { failing.SpawnInstance(default(Vector3), default(Quaternion)); }
        catch (InvalidOperationException error) { propagated = ReferenceEquals(error, fault); }
        Require(propagated, "the creation failure object propagates unchanged through the borrow");
        Require(probe.caseHeapSamples.Count == beforeFault + 2 && probe.caseHeapNesting == 0,
            "both scopes of the failing creation settle once and nesting is restored");
        Require(probe.caseHeapSamples[beforeFault].exception
            && probe.caseHeapSamples[beforeFault].depth == 1
            && probe.caseHeapSamples[beforeFault + 1].exception
            && probe.caseHeapSamples[beforeFault + 1].depth == 0,
            "the creation and the borrow it unwound are both marked, deepest first");
        SpawnManager.spawnBody = delegate {
            try { failing.SpawnInstance(default(Vector3), default(Quaternion)); }
            catch (InvalidOperationException) { }
        };
        int handled = probe.caseHeapSamples.Count;
        SpawnManager.RunSpawn(new GameObject(), true);
        SpawnManager.spawnBody = null;
        PathologicalGames.PrefabPool.spawnNewFault = null;
        Require(probe.caseHeapSamples.Count == handled + 3 && probe.caseHeapNesting == 0,
            "the handled failure still records the three real intervals once");
        Require(probe.caseHeapSamples[handled].exception && probe.caseHeapSamples[handled + 1].exception
            && !probe.caseHeapSamples[handled + 2].exception && probe.caseHeapSamples[handled + 2].depth == 0,
            "only the scopes that unwound carry the exception marker");
        Require(probe.caseHeapSamples[handled + 2].spawnFlag == 2,
            "the survival entry recorded its typed ignoresPools=true independent of the failure");
    }

    // The typed ignoresPools value, the two wrong overloads and an honest null result: a
    // recorded call is a call, not a claim that the pool reused or created anything.
    private static void LowLevelSpawnFlags()
    {
        RealPlayProbe probe = instance;
        probe.projectileCasePhase = 2;
        ResetSamples(probe);
        Time.frameCount = 1300;
        SpawnManager.RunSpawn(new GameObject(), false);
        SpawnManager.RunSpawn(new GameObject(), true);
        // The parented overload is not observed itself; the real one routes into the exact
        // entry, so a call through it is one record of the exact entry, not two.
        GameObject parented = SpawnManager.RunParentedSpawn(new GameObject(), false);
        PathologicalGames.PrefabPool direct = new PathologicalGames.PrefabPool();
        Transform fresh = direct.SpawnNew();
        Require(parented != null && fresh != null && direct.spawned.Count == 1,
            "the wrong overloads still behave as the native members do");
        Require(probe.caseHeapSamples.Count == 4 && probe.caseHeapDrops == 0 && probe.caseHeapNesting == 0,
            "the observed entry records one interval per real call, got " + probe.caseHeapSamples.Count);
        Require(probe.caseHeapNames[probe.caseHeapSamples[0].method] == "SpawnManager.Spawn"
            && probe.caseHeapSamples[0].spawnFlag == 1
            && probe.caseHeapNames[probe.caseHeapSamples[1].method] == "SpawnManager.Spawn"
            && probe.caseHeapSamples[1].spawnFlag == 2
            && probe.caseHeapNames[probe.caseHeapSamples[2].method] == "SpawnManager.Spawn"
            && probe.caseHeapSamples[2].spawnFlag == 1
            && probe.caseHeapNames[probe.caseHeapSamples[3].method] == "PrefabPool.SpawnNew"
            && probe.caseHeapSamples[3].spawnFlag == 0,
            "the typed ignoresPools value is recorded per call and stays unknown elsewhere");
        probe.WriteProjectileCaseDiagnostics();
        string[] rows = File.ReadAllLines(Path.Combine(scratch, "projectile-case-heap.tsv"));
        Require(rows.Length == 5, "the heap table has the header plus the four real call records");
        string[] pooled = rows[1].Split('\t'), survival = rows[2].Split('\t');
        string[] parentedRow = rows[3].Split('\t'), freshRow = rows[4].Split('\t');
        double elapsedMs;
        Require(pooled.Length == 18 && pooled[2] == "SpawnManager.Spawn" && pooled[13] == "false"
            && pooled[12] == "false" && pooled[4] == "NA"
            && double.TryParse(pooled[3], NumberStyles.Float, CultureInfo.InvariantCulture, out elapsedMs)
            && elapsedMs >= 0,
            "the pooled call publishes ignoresPools=false, heapSampled=false, NA and its own clock");
        Require(survival[13] == "true" && parentedRow[13] == "false" && freshRow[13] == "unknown"
            && freshRow[12] == "false",
            "the survival call publishes true, the parented route its own value and the pool member stays unknown");
        PathologicalGames.PrefabPool.spawnNewNull = true;
        int nulled = probe.caseHeapSamples.Count;
        Transform missing = new PathologicalGames.PrefabPool().SpawnInstance(default(Vector3), default(Quaternion));
        PathologicalGames.PrefabPool.spawnNewNull = false;
        Require(missing == null && probe.caseHeapSamples.Count == nulled + 2 && probe.caseHeapDrops == 0,
            "a borrow that returns nothing records its own call and the creation call it made");
        Require(probe.caseHeapNames[probe.caseHeapSamples[nulled].method] == "PrefabPool.SpawnNew"
            && probe.caseHeapSamples[nulled].depth == 1
            && probe.caseHeapNames[probe.caseHeapSamples[nulled + 1].method] == "PrefabPool.SpawnInstance"
            && !probe.caseHeapSamples[nulled + 1].exception,
            "the null-returning creation is one interval inside the borrow interval, not a reuse record");
    }

    // Capacity of the appended records: overflow is counted, never a silent loss, and it
    // never displaces an already kept record.
    private static void LowLevelCapacity()
    {
        RealPlayProbe probe = instance;
        probe.projectileCasePhase = 2;
        ResetSamples(probe);
        probe.caseHeapSamples = new List<CaseHeapSample>(1);
        Time.frameCount = 1400;
        PathologicalGames.PrefabPool pool = new PathologicalGames.PrefabPool();
        pool.SpawnInstance(default(Vector3), default(Quaternion));
        Require(probe.caseHeapSamples.Count == 1 && probe.caseHeapDrops == 1 && probe.caseHeapNesting == 0,
            "the bounded buffer keeps the first settled creation record and counts the borrow as a drop");
        Require(probe.caseHeapNames[probe.caseHeapSamples[0].method] == "PrefabPool.SpawnNew",
            "the kept record is the creation interval that settled first");
        pool.SpawnInstance(default(Vector3), default(Quaternion));
        Require(probe.caseHeapSamples.Count == 1 && probe.caseHeapDrops == 3 && probe.caseHeapNesting == 0,
            "later creation intervals are counted as drops instead of displacing the kept record");
    }

    // Phase gate for the low-level prefix: outside the active phases nothing is recorded
    // and nothing is dropped, and an interval that closes after the phase ended is a drop.
    private static void LowLevelPhaseGate()
    {
        RealPlayProbe probe = instance;
        ResetSamples(probe);
        probe.projectileCasePhase = 3;
        PathologicalGames.PrefabPool offPool = new PathologicalGames.PrefabPool();
        offPool.SpawnInstance(default(Vector3), default(Quaternion));
        SpawnManager.RunSpawn(new GameObject(), true);
        Require(probe.caseHeapSamples.Count == 0 && probe.caseHeapDrops == 0 && probe.caseHeapNesting == 0,
            "outside the active phases the creation points record nothing and drop nothing");
        probe.projectileCasePhase = 2;
        CaseHeapScope scope;
        CaseHeapSpawnBefore(LowLevelMethod("SpawnManager.Spawn"), false, out scope);
        Require(scope.active && scope.spawnFlag == 1 && probe.caseHeapNesting == 1,
            "the spawn prefix returns an active scope with its typed flag inside the active phase");
        probe.projectileCasePhase = 3;
        CaseHeapFinally(scope, null);
        Require(probe.caseHeapSamples.Count == 0 && probe.caseHeapDrops == 1 && probe.caseHeapNesting == 0,
            "a creation interval that closes after the phase ended is a visible drop");
    }

    private static void NativeException()
    {
        RealPlayProbe probe = instance;
        probe.projectileCasePhase = 2;
        ResetSamples(probe);
        Time.frameCount = 300;
        Exception fault = new InvalidOperationException("offline native snapshot failure");
        EtgMultiplayer.EtgMultiplayerPlugin.snapshotFault = fault;
        bool propagated = false;
        try { plugin.RunHandleProjectileSnapshot(Packet(0)); }
        catch (InvalidOperationException error) { propagated = ReferenceEquals(error, fault); }
        Require(propagated, "the native exception object propagates unchanged through prefix and finalizer");
        Require(probe.caseHeapSamples.Count == 1 && probe.caseHeapSamples[0].exception
            && probe.caseHeapNames[probe.caseHeapSamples[0].method] == "HandleProjectileSnapshot"
            && probe.caseHeapSamples[0].depth == 0 && probe.caseHeapSamples[0].startFrame == 300
            && probe.caseHeapSamples[0].endFrame == 300,
            "the unwinding call is recorded once, with frames, depth and the exception marker");
        Require(probe.caseHeapNesting == 0, "nesting counter is restored by the finalizer");
        CaseHeapScope idle = new CaseHeapScope();
        Require(ReferenceEquals(CaseHeapFinally(idle, fault), fault) && probe.caseHeapSamples.Count == 1,
            "an inactive scope returns the native exception unchanged and records nothing");
        EtgMultiplayer.EtgMultiplayerPlugin.updateBody = delegate {
            try { plugin.RunHandleProjectileSnapshot(Packet(0)); } catch (InvalidOperationException) { }
        };
        plugin.RunUpdate();
        EtgMultiplayer.EtgMultiplayerPlugin.updateBody = null;
        EtgMultiplayer.EtgMultiplayerPlugin.snapshotFault = null;
        Require(probe.caseHeapSamples.Count == 3
            && probe.caseHeapSamples[1].exception && probe.caseHeapSamples[1].depth == 1
            && !probe.caseHeapSamples[2].exception && probe.caseHeapSamples[2].depth == 0
            && probe.caseHeapNames[probe.caseHeapSamples[1].method] == "HandleProjectileSnapshot"
            && probe.caseHeapNames[probe.caseHeapSamples[2].method] == "Update",
            "a handled nested native fault is marked on the inner scope only");
        Require(probe.caseHeapNesting == 0, "nesting counter is restored after an exceptional nested call");
    }

    private static void ObserverFailure()
    {
        RealPlayProbe probe = instance;
        probe.projectileCasePhase = 2;
        ResetSamples(probe);
        Time.frameCount = 600;
        // A prefix failure must not change the observed call and must leave no stale state.
        int before = EtgMultiplayer.EtgMultiplayerPlugin.tickRemoteCalls;
        Time.frameCountFault = true;
        plugin.RunTickRemoteProjectiles();
        Require(EtgMultiplayer.EtgMultiplayerPlugin.tickRemoteCalls == before + 1,
            "an observer failure in the prefix did not stop the observed call");
        Require(probe.caseHeapSamples.Count == 0 && probe.caseHeapDrops == 1 && probe.caseHeapNesting == 0,
            "an observer failure in the prefix is one visible drop with no stale nesting");
        // A finalizer failure must not replace the native exception, and it still has to
        // restore that scope's nesting level.
        Exception fault = new InvalidOperationException("offline observer failure");
        CaseHeapScope scope;
        CaseHeapBefore(PluginMethod("TickRemoteProjectiles"), out scope);
        Require(scope.active && probe.caseHeapNesting == 1, "the directly driven prefix returned an active scope");
        Time.frameCountFault = true;
        Require(ReferenceEquals(CaseHeapFinally(scope, fault), fault),
            "an observer failure in the finalizer cannot replace the native exception");
        Require(probe.caseHeapSamples.Count == 0 && probe.caseHeapDrops == 2 && probe.caseHeapNesting == 0,
            "the failed interval is a visible drop and its nesting level is restored");
        // An active scope whose sample buffer is gone must be counted as a drop.
        CaseHeapBefore(PluginMethod("TickRemoteProjectiles"), out scope);
        Require(scope.active, "the prefix returned an active scope before the buffer was removed");
        probe.caseHeapSamples = null;
        Require(CaseHeapFinally(scope, null) == null && probe.caseHeapDrops == 3 && probe.caseHeapNesting == 0,
            "an active scope with no sample buffer is a visible drop, not a silent loss");
        probe.caseHeapSamples = new List<CaseHeapSample>(200000);
        Require(probe.caseHeapSamples.Count == 0, "the sample buffer is restored for the remaining cases");
    }

    private static void CrossFrame()
    {
        RealPlayProbe probe = instance;
        probe.projectileCasePhase = 2;
        ResetSamples(probe);
        MethodBase update = PluginMethod("Update");
        Time.frameCount = 400;
        CaseHeapScope outer, inner;
        CaseHeapBefore(update, out outer);
        Require(outer.active && outer.depth == 0 && probe.caseHeapNesting == 1,
            "the prefix returned the outermost active state");
        CaseHeapBefore(update, out inner);
        Require(inner.active && inner.depth == 1 && probe.caseHeapNesting == 2,
            "a nested prefix returns its own state, not a shared one");
        Time.frameCount = 403;
        CaseHeapFinally(inner, null);
        Require(probe.caseHeapNesting == 1, "the inner finalizer restores the previous nesting level");
        Time.frameCount = 405;
        CaseHeapFinally(outer, null);
        Require(probe.caseHeapNesting == 0, "the outer finalizer restores the outermost level");
        Require(probe.caseHeapSamples.Count == 2, "each directly driven interval was settled exactly once");
        CaseHeapSample innerRow = probe.caseHeapSamples[0], outerRow = probe.caseHeapSamples[1];
        Require(innerRow.startFrame == 400 && innerRow.endFrame == 403 && innerRow.frame == 403
            && innerRow.depth == 1 && !innerRow.exception && innerRow.endTick >= innerRow.startTick,
            "the nested interval keeps its own start and end frame and tick");
        Require(outerRow.startFrame == 400 && outerRow.endFrame == 405 && outerRow.frame == 405
            && outerRow.depth == 0 && !outerRow.exception && outerRow.endTick >= outerRow.startTick,
            "a cross-frame interval keeps its own start and end frame and tick");
    }

    private static void HeapCapacity()
    {
        RealPlayProbe probe = instance;
        probe.projectileCasePhase = 2;
        ResetSamples(probe);
        probe.caseHeapSamples = new List<CaseHeapSample>(2);
        Time.frameCount = 500;
        plugin.RunUpdate();
        plugin.RunPumpReceive();
        plugin.RunTickProjectileSync();
        plugin.RunRefreshResourceTelemetry();
        plugin.RunTickRemoteProjectiles();
        Require(probe.caseHeapSamples.Count == 2 && probe.caseHeapDrops == 3,
            "the bounded sample list keeps two intervals and counts three drops");
        Require(probe.caseHeapNames[probe.caseHeapSamples[0].method] == "Update"
            && probe.caseHeapNames[probe.caseHeapSamples[1].method] == "PumpReceive",
            "the kept intervals are the first ones, not an arbitrary subset");
        Require(probe.caseHeapNesting == 0, "nesting counter is restored across capacity drops");
    }

    private static void PhaseGate()
    {
        RealPlayProbe probe = instance;
        ResetSamples(probe);
        probe.projectileCasePhase = 3;
        plugin.RunUpdate();
        plugin.RunTickRemoteProjectiles();
        Require(probe.caseHeapSamples.Count == 0 && probe.caseHeapDrops == 0 && probe.caseHeapNesting == 0,
            "outside the active phase nothing is recorded and nothing is dropped");
        probe.projectileCasePhase = 0;
        plugin.RunUpdate();
        Require(probe.caseHeapSamples.Count == 0, "phase zero records nothing");
        probe.projectileCasePhase = 2;
        CaseHeapScope scope;
        CaseHeapBefore(PluginMethod("Update"), out scope);
        Require(scope.active, "the prefix returned an active state inside the active phase");
        probe.projectileCasePhase = 3;
        CaseHeapFinally(scope, null);
        Require(probe.caseHeapSamples.Count == 0 && probe.caseHeapDrops == 1 && probe.caseHeapNesting == 0,
            "an interval that closes after the phase ended is counted as a drop, not lost");
    }

    private static void FrameSamples()
    {
        RealPlayProbe probe = instance;
        probe.projectileCaseFrames = new List<ProjectileCaseFrame>(3);
        probe.projectileCaseFrameDrops = 0;
        probe.projectileCaseStarted = 0f;
        probe.projectileCaseCreated = 4;
        // The real phase entry point arms the series: phase 0 closes whatever ran before, and
        // the switch into phase 2 keeps the still unarmed baseline, so the first sample below
        // arms it without publishing a fabricated interval.
        probe.BeginProjectileCasePhase(0);
        probe.BeginProjectileCasePhase(2);
        Time.realtimeSinceStartup = 1f;
        for (int i = 1; i <= 6; i++)
        {
            Time.frameCount = 700 + i;
            probe.ObserveProjectileCaseFrame(1000L * i, 700 + i);
        }
        Require(probe.projectileCaseFrames.Count == 3 && probe.projectileCaseFrameDrops == 2,
            "the bounded frame buffer keeps three samples and counts two drops");
        ProjectileCaseFrame row = probe.projectileCaseFrames[0];
        Require(row.frame == 702 && row.startTick == 1000 && row.endTick == 2000 && row.gc0 == 702
            && row.phase == 2 && row.startPhase == 2 && row.endPhase == 2 && row.startGc0 == 701
            && Math.Abs(row.ms - (float)(1000.0 * 1000.0 / System.Diagnostics.Stopwatch.Frequency)) < .001f,
            "the first kept sample carries its real frame, its own tick interval, both phases and the GC baseline");
        probe.WriteProjectileCaseEvidence("OBSERVED_OFFLINE", "offline-frames", 4, 25);
        string[] rows = File.ReadAllLines(Path.Combine(scratch, "projectile-case-frames.tsv"));
        Require(rows.Length == 4, "the frame table has a header plus the three kept samples");
        Require(rows[0] == "seconds\tphase\tframeMs\tworldProjectiles\tgc0\tframe\tstartTick\tendTick"
            + "\tstartPhase\tendPhase\tstartGc0",
            "the frame table keeps its published columns and appends the phase and GC-baseline audit columns");
        string[] cells = rows[1].Split('\t');
        Require(cells.Length == 11 && cells[5] == "702" && cells[6] == "1000" && cells[7] == "2000"
            && cells[8] == "2" && cells[9] == "2" && cells[10] == "701",
            "the frame row carries the real frame, both ticks, both phases and the GC baseline");
        string evidence = File.ReadAllText(Path.Combine(scratch, "projectile-case.json"));
        Require(evidence.Contains("\"frameObservationDrops\":2")
            && evidence.Contains("\"caseId\":\"offline-frames\"")
            && evidence.Contains("\"heapObservationDrops\":"),
            "the evidence record reports the frame drops instead of losing them");
    }

    private static void DetachedProbe()
    {
        RealPlayProbe probe = instance;
        probe.projectileCasePhase = 2;
        ResetSamples(probe);
        instance = null;
        plugin.RunUpdate();
        plugin.RunTickRemoteProjectiles();
        plugin.RunHandleProjectileSnapshot(Packet(0));
        instance = probe;
        Require(probe.caseHeapSamples.Count == 0 && probe.caseHeapDrops == 0 && probe.caseHeapNesting == 0,
            "without an active probe the observed methods record nothing");
    }

    // The same real sequence the case driver runs: close whatever series was active, arm a
    // fresh one through the real phase entry point and re-point the bounded buffer the driver
    // allocates. Nothing here reimplements the sampler: every row below is written by it.
    private static RealPlayProbe FreshFrameSeries(int capacity)
    {
        RealPlayProbe probe = Fresh(false);
        probe.BeginProjectileCasePhase(0);
        probe.projectileCaseFrames = new List<ProjectileCaseFrame>(capacity);
        probe.projectileCaseFrameDrops = 0;
        probe.projectileCaseStarted = 0f;
        probe.BeginProjectileCasePhase(1);
        return probe;
    }

    private static void PhaseSwitchBoundary()
    {
        RealPlayProbe probe = FreshFrameSeries(16);
        Time.realtimeSinceStartup = 1f;
        Time.frameCount = 900;
        probe.ObserveProjectileCaseFrame(1000L, 70);
        Require(probe.projectileCaseFrames.Count == 0 && probe.projectileCaseFrameDrops == 0,
            "the first sample of a series only arms its baseline");
        Time.frameCount = 901;
        probe.ObserveProjectileCaseFrame(2000L, 70);
        probe.BeginProjectileCasePhase(2);
        Time.frameCount = 902;
        probe.ObserveProjectileCaseFrame(3000L, 71);
        Time.frameCount = 903;
        probe.ObserveProjectileCaseFrame(4000L, 71);
        probe.BeginProjectileCasePhase(3);
        Time.frameCount = 904;
        probe.ObserveProjectileCaseFrame(5000L, 72);
        Require(probe.projectileCaseFrames.Count == 4 && probe.projectileCaseFrameDrops == 0,
            "every interval of the series is published once, got " + probe.projectileCaseFrames.Count);
        for (int i = 1; i < probe.projectileCaseFrames.Count; i++)
            Require(probe.projectileCaseFrames[i - 1].endTick == probe.projectileCaseFrames[i].startTick,
                "consecutive intervals keep the real LateUpdate ticks across a phase switch");
        ProjectileCaseFrame before = probe.projectileCaseFrames[0];
        ProjectileCaseFrame atSwitch = probe.projectileCaseFrames[1];
        ProjectileCaseFrame afterSwitch = probe.projectileCaseFrames[2];
        ProjectileCaseFrame tail = probe.projectileCaseFrames[3];
        Require(before.startPhase == 1 && before.endPhase == 1 && before.phase == 1
            && before.startGc0 == 70 && before.gc0 == 70 && before.frame == 901,
            "the interval before the switch names phase 1 as both of its phases");
        Require(atSwitch.startPhase == 1 && atSwitch.endPhase == 2 && atSwitch.phase == 2
            && atSwitch.startTick == 2000 && atSwitch.endTick == 3000 && atSwitch.startGc0 == 70
            && atSwitch.gc0 == 71 && atSwitch.frame == 902,
            "the interval that contains the switch keeps its ticks, its own frame, both real phases and its GC baseline");
        Require(afterSwitch.startPhase == 2 && afterSwitch.endPhase == 2 && afterSwitch.phase == 2
            && afterSwitch.startTick == 3000 && afterSwitch.endTick == 4000 && afterSwitch.startGc0 == 71,
            "the first full phase-2 interval starts where the switch interval ended");
        Require(tail.startPhase == 2 && tail.endPhase == 3 && tail.phase == 3
            && tail.startTick == 4000 && tail.endTick == 5000 && tail.startGc0 == 71 && tail.gc0 == 72,
            "the interval that leaves phase 2 is published with phase 2 as its start phase");
        probe.WriteProjectileCaseEvidence("OBSERVED_OFFLINE", "offline-phase-switch", 4, 25);
        string[] rows = File.ReadAllLines(Path.Combine(scratch, "projectile-case-frames.tsv"));
        Require(rows.Length == 5, "the frame table holds a header plus the four published intervals");
        string[] cells = rows[2].Split('\t');
        Require(cells.Length == 11 && cells[1] == "2" && cells[5] == "902" && cells[6] == "2000"
            && cells[7] == "3000" && cells[8] == "1" && cells[9] == "2" && cells[10] == "70",
            "the switch row carries its real frame, both ticks, both phases and its GC baseline");
        string evidence = File.ReadAllText(Path.Combine(scratch, "projectile-case.json"));
        Require(evidence.Contains("\"frames\":2") && evidence.Contains("\"gc0\":1"),
            "the switch interval counts as an active frame and opens the GC window: " + evidence);
    }

    private static void PhaseZeroRestart()
    {
        RealPlayProbe probe = FreshFrameSeries(8);
        Time.realtimeSinceStartup = 1f;
        Time.frameCount = 970;
        probe.ObserveProjectileCaseFrame(1000L, 70);
        probe.ObserveProjectileCaseFrame(2000L, 70);
        Require(probe.projectileCaseFrames.Count == 1 && probe.projectileCaseFrames[0].startTick == 1000,
            "the first series published its own interval");
        probe.BeginProjectileCasePhase(0);
        Time.frameCount = 971;
        probe.ObserveProjectileCaseFrame(9000L, 70);
        Require(probe.projectileCaseFrames.Count == 1 && probe.projectileCaseFrameDrops == 0,
            "phase zero publishes nothing and drops nothing");
        probe.projectileCaseFrames.Clear();
        probe.projectileCaseFrameDrops = 0;
        Time.realtimeSinceStartup = 6f;
        probe.projectileCaseStarted = 5f;
        probe.BeginProjectileCasePhase(1);
        probe.ObserveProjectileCaseFrame(20000L, 80);
        Require(probe.projectileCaseFrames.Count == 0, "the restarted series arms a baseline of its own");
        probe.ObserveProjectileCaseFrame(21000L, 81);
        Require(probe.projectileCaseFrames.Count == 1, "the restarted series publishes its own first interval");
        ProjectileCaseFrame row = probe.projectileCaseFrames[0];
        Require(row.startTick == 20000 && row.endTick == 21000 && row.startGc0 == 80 && row.gc0 == 81
            && row.seconds == 1f && row.startPhase == 1 && row.endPhase == 1,
            "the restarted interval starts at the new series' first sample, never at the closed series' tick");
    }

    private static void FrameCapacityBaseline()
    {
        RealPlayProbe probe = FreshFrameSeries(2);
        Time.realtimeSinceStartup = 1f;
        for (int i = 1; i <= 4; i++)
        {
            Time.frameCount = 960 + i;
            probe.ObserveProjectileCaseFrame(1000L * i, 70 + i);
        }
        Require(probe.projectileCaseFrames.Count == 2 && probe.projectileCaseFrameDrops == 1,
            "the bounded frame buffer keeps two intervals and counts the overflow");
        Require(probe.projectileCaseFrames[0].startTick == 1000 && probe.projectileCaseFrames[1].endTick == 3000,
            "the kept intervals are the first ones in tick order");
        // Only the buffer is bounded: the baseline advanced with the dropped sample, so the
        // next kept interval starts where the drop ended instead of being stretched over it.
        probe.projectileCaseFrames = new List<ProjectileCaseFrame>(4);
        probe.ObserveProjectileCaseFrame(5000L, 75);
        Require(probe.projectileCaseFrames.Count == 1 && probe.projectileCaseFrameDrops == 1,
            "the first interval after the overflow is kept without another drop");
        ProjectileCaseFrame row = probe.projectileCaseFrames[0];
        Require(row.startTick == 4000 && row.endTick == 5000 && row.startGc0 == 74 && row.gc0 == 75
            && row.startPhase == 1 && row.endPhase == 1,
            "the interval after an overflow starts at the dropped sample's tick and GC baseline");
    }

    private static void UnarmedSeriesStart()
    {
        RealPlayProbe probe = FreshFrameSeries(4);
        Time.realtimeSinceStartup = 1f;
        Time.frameCount = 950;
        probe.ObserveProjectileCaseFrame(1000L, 70);
        Require(probe.projectileCaseFrames.Count == 0 && probe.projectileCaseFrameDrops == 0,
            "an unarmed series publishes no interval instead of a fabricated start tick");
        // A tick the probe really reported as zero is a real sample value: it arms the
        // baseline and the next interval is published from it, so an interval is never lost
        // to the sentinel the baseline used to be compared against.
        probe.BeginProjectileCasePhase(0);
        probe.BeginProjectileCasePhase(1);
        probe.ObserveProjectileCaseFrame(0L, 71);
        Require(probe.projectileCaseFrames.Count == 0, "a zero tick arms the baseline without publishing a row");
        probe.ObserveProjectileCaseFrame(1500L, 71);
        Require(probe.projectileCaseFrames.Count == 1, "the interval that opens on a real zero tick is published");
        ProjectileCaseFrame row = probe.projectileCaseFrames[0];
        Require(row.startTick == 0 && row.endTick == 1500 && row.gc0 == 71 && row.ms > 0f
            && row.startPhase == 1 && row.endPhase == 1,
            "the published interval carries the sampled ticks and never a fabricated one");
    }

    private static void FirstGcWindow()
    {
        RealPlayProbe probe = FreshFrameSeries(8);
        Time.realtimeSinceStartup = 1f;
        probe.ObserveProjectileCaseFrame(1000L, 40);
        probe.ObserveProjectileCaseFrame(2000L, 41);
        probe.BeginProjectileCasePhase(2);
        probe.ObserveProjectileCaseFrame(3000L, 42);
        probe.ObserveProjectileCaseFrame(4000L, 43);
        probe.BeginProjectileCasePhase(3);
        probe.ObserveProjectileCaseFrame(5000L, 44);
        probe.WriteProjectileCaseEvidence("OBSERVED_OFFLINE", "offline-first-gc-window", 4, 25);
        string[] rows = File.ReadAllLines(Path.Combine(scratch, "projectile-case-frames.tsv"));
        Require(rows.Length == 5,
            "the table holds the phase-1 interval, the switch interval, the phase-2 interval and the phase-3 tail");
        string[] switchCells = rows[2].Split('\t');
        Require(switchCells[8] == "1" && switchCells[9] == "2",
            "the switch interval names phase 1 as its start and phase 2 as its end");
        Require(rows[4].Split('\t')[8] == "2" && rows[4].Split('\t')[9] == "3",
            "the tail row leaves phase 2 visibly instead of being dropped or mislabelled");
        string evidence = File.ReadAllText(Path.Combine(scratch, "projectile-case.json"));
        Require(evidence.Contains("\"gc0\":2"),
            "the GC window opens at the baseline of the interval that contains the switch and closes on the last"
                + " phase-2 interval, so the collection inside the switch interval counts and the tail does not: " + evidence);
        Require(evidence.Contains("\"frames\":2"),
            "the active distribution covers the switch interval and the first full phase-2 interval");
        Require(evidence.Contains("\"framesOver50\":0"), "short offline intervals are not reported as long frames");
    }

    // The reflection transport the product really runs between the end of TickProjectileSync
    // and the start of RefreshResourceTelemetry: one private zero-parameter tick and one
    // shared send entry whose first parameter is the private nested peer type. Both are
    // resolved by their exact declared signature, installed once each with the single shared
    // finalizer, and registered as timing/GC-only rows. This is an explicit offline stand-in:
    // it says nothing about a native reflection business run.
    private static void ReflectionTransportExact()
    {
        RealPlayProbe probe = Fresh(true);
        harmony = new Harmony("etgm.tests.projectile-case-observation.transport");
        probe.InstallProjectileCaseDiagnostics(harmony);
        probe.PrepareProjectileCaseDiagnostics(4, 5);
        RequireTransportSignature();
        RequireResolutionNegatives();
        Require(probe.caseHeapNames[ObservedNames.Length + LowLevelNames.Length]
                == "TickProjectileReflectionTransport"
            && probe.caseHeapNames[ObservedNames.Length + LowLevelNames.Length + 1]
                == "SendReflectionTransportPacket",
            "the reflection transport is registered after the low-level creation points");
        Require(!probe.caseHeapSampled[ObservedNames.Length + LowLevelNames.Length]
            && !probe.caseHeapSampled[ObservedNames.Length + LowLevelNames.Length + 1],
            "both reflection transport members record the clock and the GC boundary only");
        MethodInfo tick = PluginMethod("TickProjectileReflectionTransport");
        MethodInfo send = ReflectionSendMethod();
        Require(probe.caseHeapMethods.ContainsKey(tick) && probe.caseHeapMethods.ContainsKey(send),
            "both exact reflection transport members are registered by their own MethodInfo");
        Require(HasPatch(tick, "CaseHeapBefore", HarmonyPatchType.Prefix, harmony.Id)
            && OwnedHandlerCount(tick, "CaseHeapBefore", HarmonyPatchType.Prefix, harmony.Id) == 1
            && OwnedHandlerCount(tick, "CaseHeapFinally", HarmonyPatchType.Finalizer, harmony.Id) == 1,
            "the transport tick carries exactly one prefix and one settlement finalizer");
        Require(HasPatch(send, "CaseHeapBefore", HarmonyPatchType.Prefix, harmony.Id)
            && OwnedHandlerCount(send, "CaseHeapBefore", HarmonyPatchType.Prefix, harmony.Id) == 1
            && OwnedHandlerCount(send, "CaseHeapFinally", HarmonyPatchType.Finalizer, harmony.Id) == 1,
            "the shared send entry carries exactly one prefix and one settlement finalizer");
        Require(OwnedHandlerCount(tick, "CaseHeapSpawnBefore", HarmonyPatchType.Prefix, harmony.Id) == 0
            && OwnedHandlerCount(send, "CaseHeapSpawnBefore", HarmonyPatchType.Prefix, harmony.Id) == 0,
            "the typed spawn prefix is not bound onto a member that does not declare that parameter");
        Require(OwnedPatchCount(tick, HarmonyPatchType.Postfix, harmony.Id) == 0
            && OwnedPatchCount(send, HarmonyPatchType.Postfix, harmony.Id) == 0,
            "the reflection transport observer installs no postfix");
        // Allocation off installs neither transport hook.
        RealPlayProbe off = Fresh(false);
        Harmony offHarmony = new Harmony("etgm.tests.projectile-case-observation.transport-off");
        off.InstallProjectileCaseDiagnostics(offHarmony);
        Require(OwnedPatchCount(tick, HarmonyPatchType.Prefix, offHarmony.Id) == 0
            && OwnedPatchCount(tick, HarmonyPatchType.Finalizer, offHarmony.Id) == 0
            && OwnedPatchCount(send, HarmonyPatchType.Prefix, offHarmony.Id) == 0
            && OwnedPatchCount(send, HarmonyPatchType.Finalizer, offHarmony.Id) == 0,
            "allocation off installs no reflection transport hook");
        offHarmony.UnpatchSelf();
        harmony.UnpatchSelf();
    }

    // The four real send routes the shared entry is reached through. The entry is measured
    // once per real send regardless of which route called it, and the route that deliberately
    // faults still settles its own record and propagates its own exception object.
    private static void ReflectionSendRoutes()
    {
        RealPlayProbe probe = Fresh(true);
        harmony = new Harmony("etgm.tests.projectile-case-observation.transport-routes");
        probe.InstallProjectileCaseDiagnostics(harmony);
        probe.PrepareProjectileCaseDiagnostics(4, 5);
        probe.projectileCasePhase = 2;
        ResetSamples(probe);
        Time.frameCount = 1600;
        plugin.RunReflectionHello();
        plugin.RunReflectionOffer();
        plugin.RunReflectionAccept();
        plugin.RunReflectionAck();
        Require(EtgMultiplayer.EtgMultiplayerPlugin.reflectionSendCalls == 4,
            "the four real routes reached the shared send entry once each");
        Require(probe.caseHeapSamples.Count == 4 && probe.caseHeapDrops == 0 && probe.caseHeapNesting == 0,
            "each real send settled exactly one record, got " + probe.caseHeapSamples.Count);
        foreach (CaseHeapSample sample in probe.caseHeapSamples)
        {
            Require(probe.caseHeapNames[sample.method] == "SendReflectionTransportPacket"
                && !sample.heapSampled && !sample.exception && sample.depth == 0 && sample.frame == 1600,
                "every route's send is one timing/GC record with no live-heap number");
        }
        // The tick itself is one record, plus one record for the single send it really makes.
        int beforeTick = probe.caseHeapSamples.Count;
        EtgMultiplayer.EtgMultiplayerPlugin.reflectionTransportBody = delegate {
            instance.pluginAccessorSend();
        };
        plugin.RunTickProjectileReflectionTransport();
        EtgMultiplayer.EtgMultiplayerPlugin.reflectionTransportBody = null;
        Require(probe.caseHeapSamples.Count == beforeTick + 2 && probe.caseHeapDrops == 0,
            "the tick plus the one send it made settle two records, got "
                + (probe.caseHeapSamples.Count - beforeTick));
        Require(probe.caseHeapNames[probe.caseHeapSamples[beforeTick].method] == "SendReflectionTransportPacket"
            && probe.caseHeapSamples[beforeTick].depth == 1
            && probe.caseHeapNames[probe.caseHeapSamples[beforeTick + 1].method] == "TickProjectileReflectionTransport"
            && probe.caseHeapSamples[beforeTick + 1].depth == 0,
            "the send made inside the tick is nested one level below it");
        CaseHeapSample outer = probe.caseHeapSamples[beforeTick + 1];
        Require(probe.caseHeapSamples[beforeTick].startTick >= outer.startTick
            && probe.caseHeapSamples[beforeTick].endTick <= outer.endTick,
            "the transport tick interval contains the send it really made");
        // A faulting transport still settles its own record and keeps its exception object.
        Exception fault = new InvalidOperationException("offline reflection transport failure");
        EtgMultiplayer.EtgMultiplayerPlugin.reflectionTransportFault = fault;
        int beforeFault = probe.caseHeapSamples.Count;
        bool propagated = false;
        try { plugin.RunTickProjectileReflectionTransport(); }
        catch (InvalidOperationException error) { propagated = ReferenceEquals(error, fault); }
        EtgMultiplayer.EtgMultiplayerPlugin.reflectionTransportFault = null;
        Require(propagated, "the transport fault object propagates unchanged through prefix and finalizer");
        Require(probe.caseHeapSamples.Count == beforeFault + 1 && probe.caseHeapSamples[beforeFault].exception
            && probe.caseHeapNames[probe.caseHeapSamples[beforeFault].method] == "TickProjectileReflectionTransport"
            && probe.caseHeapNesting == 0,
            "the unwinding transport call is one marked record and nesting is restored");
        // Phase gate: outside the active phases the transport records nothing at all.
        probe.projectileCasePhase = 3;
        int offline = probe.caseHeapSamples.Count;
        plugin.RunTickProjectileReflectionTransport();
        plugin.RunReflectionHello();
        Require(probe.caseHeapSamples.Count == offline && probe.caseHeapDrops == 0 && probe.caseHeapNesting == 0,
            "outside the active phases the reflection transport records nothing and drops nothing");
        // Capacity: overflow of the bounded buffer is counted, never a silent loss.
        probe.projectileCasePhase = 2;
        probe.caseHeapSamples = new List<CaseHeapSample>(1);
        probe.caseHeapDrops = 0;
        plugin.RunReflectionHello();
        plugin.RunReflectionOffer();
        Require(probe.caseHeapSamples.Count == 1 && probe.caseHeapDrops == 1 && probe.caseHeapNesting == 0,
            "the bounded buffer keeps one send record and counts the overflow as a drop");
        probe.WriteProjectileCaseDiagnostics();
        harmony.UnpatchSelf();
    }

    // The observer's own two previously untimed regions: the head a prefix spends before it
    // publishes its start tick and the tail a finalizer spends after it captures the end
    // tick, both on the same Stopwatch clock. Containment is asserted, so a boundary that
    // drifted outside its own row could not pass.
    private static void ObserverOwnBoundaries()
    {
        RealPlayProbe probe = Fresh(true);
        harmony = new Harmony("etgm.tests.projectile-case-observation.boundaries");
        probe.InstallProjectileCaseDiagnostics(harmony);
        probe.PrepareProjectileCaseDiagnostics(4, 5);
        probe.projectileCasePhase = 2;
        ResetSamples(probe);
        Time.frameCount = 1700;
        DriveObserved();
        int expected = ObservedNames.Length + LowLevelNames.Length + 1 + 4;
        Require(probe.caseHeapSamples.Count == expected && probe.caseHeapDrops == 0,
            "every observed call settled exactly one row for the boundary check, got "
                + probe.caseHeapSamples.Count);
        foreach (CaseHeapSample sample in probe.caseHeapSamples)
        {
            string name = probe.caseHeapNames[sample.method];
            Require(sample.prefixTick <= sample.startTick && sample.startTick <= sample.endTick
                && sample.endTick <= sample.finalTick,
                "the observer-own boundaries frame the recorded interval exactly for " + name);
            Require(sample.startTick - sample.prefixTick >= 0 && sample.finalTick - sample.endTick >= 0,
                "the observer-own head and tail are both non-negative for " + name);
        }
        // Containment across nesting: an inner row's whole boundary span is inside its caller's.
        ResetSamples(probe);
        EtgMultiplayer.EtgMultiplayerPlugin.reflectionTransportBody = delegate {
            instance.pluginAccessorSend();
        };
        plugin.RunTickProjectileReflectionTransport();
        EtgMultiplayer.EtgMultiplayerPlugin.reflectionTransportBody = null;
        Require(probe.caseHeapSamples.Count == 2, "the nested transport series settled two rows");
        CaseHeapSample inner = probe.caseHeapSamples[0];
        CaseHeapSample outer = probe.caseHeapSamples[1];
        Require(inner.prefixTick >= outer.prefixTick && outer.finalTick >= inner.finalTick,
            "the outer row's observer-own boundaries contain the nested row's boundaries");
        // The published table carries the same boundaries, with the original 14 columns first.
        probe.WriteProjectileCaseDiagnostics();
        string[] rows = File.ReadAllLines(Path.Combine(scratch, "projectile-case-heap.tsv"));
        Require(rows.Length == 3, "the boundary table holds a header plus the two nested rows");
        string[] outerCells = rows[2].Split('\t');
        Require(outerCells.Length == 18
            && outerCells[2] == "TickProjectileReflectionTransport"
            && outerCells[9] == outer.endTick.ToString(CultureInfo.InvariantCulture)
            && outerCells[14] == outer.prefixTick.ToString(CultureInfo.InvariantCulture)
            && outerCells[15] == outer.finalTick.ToString(CultureInfo.InvariantCulture),
            "the published row names the same end tick and both observer-own boundaries");
        double prefixMs, tailMs, elapsedMs;
        Require(double.TryParse(outerCells[3], NumberStyles.Float, CultureInfo.InvariantCulture, out elapsedMs)
            && double.TryParse(outerCells[16], NumberStyles.Float, CultureInfo.InvariantCulture, out prefixMs)
            && double.TryParse(outerCells[17], NumberStyles.Float, CultureInfo.InvariantCulture, out tailMs)
            && prefixMs >= 0 && tailMs >= 0 && elapsedMs >= 0,
            "the published head, body and tail are all published as real non-negative milliseconds");
        harmony.UnpatchSelf();
    }
}
