using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Dungeonator;
using EtgMultiplayer;
using UnityEngine;
using NetworkProjectile = EtgMultiplayer.EtgMultiplayerPlugin.NetworkProjectile;

namespace HarmonyLib
{
    public static class AccessTools
    {
        public static FieldInfo Field(Type type, string name) => type.GetField(name);
        public static MethodInfo Method(Type type, string name) => type.GetMethod(name);
    }
}
namespace UnityEngine
{
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float left, float bottom, float depth) { x = left; y = bottom; z = depth; }
        public static Vector3 zero;
        public static implicit operator Vector3(Vector2 value) => new Vector3(value.x, value.y, 0);
        public static implicit operator Vector2(Vector3 value) => new Vector2(value.x, value.y);
    }
    public struct Quaternion
    {
        public float angle;
        public static Quaternion Euler(float pitch, float yaw, float roll) => new Quaternion { angle = roll };
    }
    public static class Object { public static void Destroy(GameObject target) { target.destroyed = true; } }
    public static partial class Debug { public static int warnings; public static void LogWarning(string message) { warnings++; } }
}
public partial class PhysicsEngine
{
    public static PhysicsEngine Instance = new PhysicsEngine();
    public int PixelsPerUnit = 16;
}
public partial class StaticReferenceManager { public static List<ProjectileTrapController> AllProjectileTraps = new List<ProjectileTrapController>(); }
public class AkSoundEngine { public static readonly List<string> events = new List<string>(); public static void PostEvent(string name, object owner) => events.Add(name); }
public class VFXPool : Component
{
    public bool onlyDisable, disabled;
    public int flashes;
    public void Disable() { disabled = true; }
    public void SpawnAtLocalPosition(Vector3 pos, float angle, Transform owner) { flashes++; }
}
public partial class BasicTrapController
{
    public enum DamageMethod { SpecRigidbody, PlaceableFootprint, OnTrigger }
    public DamageMethod damageMethod;
    public int left, right, top, bottom, placeableWidth = 1, placeableHeight = 1;
    public BasicTrapController footprintBuffer => this;
    public IntVector2 m_cachedPosition, m_cachedPixelMin, m_cachedPixelMax;
    public RoomHandler m_parentRoom;
    public string triggerAnimName = "trigger", activeAnimName = "active", resetAnimName = "reset";
    public List<VFXPool> activeVfx = new List<VFXPool>();
    public List<float> m_triggerTimerDelayArray;
    public int m_triggerTimerDelayIndex;
    public float m_triggerTimer, m_stateTimer, triggerTimerOffset = 1, triggerTimerDelay = 1, triggerTimerDelay1;
    public float activeTime = 0.15f, resetDelay = 0.1f, triggerDelay = 0.05f, LocalTimeScale = 1;
    public bool IgnitesGoop, damagesFlyingPlayers;
    public int triggers, baseCalls, animations, damageCalls;
    public SpeculativeRigidbody footprint;
    public SpeculativeRigidbody GetPlayerRigidbodyInFootprint() => footprint;
    public void PlayAnimation(string clip) { animations++; if (clip == triggerAnimName) triggers++; }
    public void SpawnVfx(List<VFXPool> list) { foreach (var item in list) item.flashes++; }
    public void Damage(SpeculativeRigidbody target)
    {
        if (target != null && EtgMultiplayerPlugin.BasicTrapDamageRescueGuardPrefix(this, target)) damageCalls++;
    }
    public void Update()
    {
        if (EtgMultiplayerPlugin.RoomChallengeTrapUpdatePrefix(this)) NativeUpdate();
    }
    public void Collide(SpeculativeRigidbody body) => OnTriggerCollision(body, specRigidbody, new CollisionData());
    protected virtual void TriggerTrap(SpeculativeRigidbody target)
    {
        baseCalls++;
        bool ready = false;
        if (EtgMultiplayerPlugin.RoomChallengeTrapTriggerPrefix(this) && EtgMultiplayerPlugin.BasicTrapTriggerTrapPrefix(this, target, out ready))
            NativeTriggerTrap(target);
        EtgMultiplayerPlugin.BasicTrapTriggerTrapPostfix(this, ready);
    }
}
public partial class ProjectileTrapController
{
    public ProjectileModule projectileModule = new ProjectileModule();
    public ProjectileData overrideProjectileData = new ProjectileData { damage = 2 };
    public VFXPool shootVfx = new VFXPool();
    public int originalCalls;
    protected override void TriggerTrap(SpeculativeRigidbody target)
    {
        bool run = EtgMultiplayerPlugin.ProjectileTrapRescueGuardPrefix(this, target);
        bool capture = false;
        if (run)
        {
            EtgMultiplayerPlugin.ProjectileTrapFirePrefix(out capture);
            originalCalls++;
            NativeTriggerTrap(target);
        }
        EtgMultiplayerPlugin.ProjectileTrapFirePostfix(this, capture, run);
        EtgMultiplayerPlugin.ProjectileTrapFireFinalizer(capture, null);
    }
}
public class ProjectileModule
{
    public enum ShootStyle { SemiAutomatic, Beam }
    public ShootStyle shootStyle;
    public readonly GameObject prefab = new GameObject { name = "timer-shot" };
    public Projectile GetCurrentProjectile() => prefab.projectile;
}
public partial class GameObject
{
    public string name;
    public bool destroyed;
    public Projectile projectile;
    public GameObject() { projectile = new Projectile { gameObject = this }; }
    public T GetComponent<T>() where T : class => projectile as T;
}
public class ProjectileData
{
    public float damage = 1;
    public void SetAll(ProjectileData source) { damage = source.damage; }
}
public class tk2dSpriteCollectionData { public string name; public object[] spriteDefinitions = new object[32]; }
public class Projectile
{
    public GameObject gameObject;
    public ProjectileData baseData = new ProjectileData();
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody(), Shooter;
    public ProjectileTrapController TrapOwner;
    public Vector3 position;
    public float angle;
    public Projectile sprite;
    public tk2dSpriteCollectionData Collection;
    public int spriteId;
    public bool IsReflectedBySword;
}
public class AIBulletBank { public T GetComponent<T>() where T : class => throw new NotSupportedException(); }
public class BossStatuesController { public AIBulletBank bulletBank; }
public static class SpawnManager
{
    public static List<GameObject> shots = new List<GameObject>();
    public static GameObject SpawnProjectile(GameObject prefab, Vector3 position, Quaternion rotation)
    {
        var spawned = new GameObject { name = prefab.name + "(Clone)" };
        spawned.projectile.position = position;
        spawned.projectile.angle = rotation.angle;
        shots.Add(spawned);
        EtgMultiplayerPlugin.SpawnProjectileCapturePostfix(prefab, spawned);
        return spawned;
    }
}
namespace EtgMultiplayer
{
    internal class EtgMultiplayerProjectilesState
    {
        internal readonly ProjectileCaptureLedgerCore captureLedger = new ProjectileCaptureLedgerCore();
        internal readonly List<Projectile> trapModuleShotSpawns = new List<Projectile>();
        internal readonly List<GameObject> trapModuleShotPrefabs = new List<GameObject>();
        internal readonly List<uint> trapModuleShotHashes = new List<uint>();
        internal readonly Dictionary<uint, Projectile> trapBulletTemplates = new Dictionary<uint, Projectile>();
        internal readonly Dictionary<Projectile, uint> hostProjectileIds = new Dictionary<Projectile, uint>();
        internal readonly Dictionary<uint, NetworkProjectile> hostProjectiles = new(), remoteProjectiles = new(), pendingProjectiles = new(), preparedProjectiles = new();
        internal readonly List<NetworkProjectile> scratchSingleHostProjectile = new();
        internal readonly HashSet<uint> removedProjectileIds = new();
        internal readonly Dictionary<uint, float> lateCreateProjectileIds = new();
        internal readonly byte[][] projectileChunks = new byte[2][], packedProjectileChunks = new byte[64][];
        internal BirthGroupLedger birthGroupLedger = new BirthGroupLedger();
        internal SourceOffsetEstimator projectileSourceOffset;
        internal float replicaPresentationTime;
        internal uint nextProjectileId;
        internal int hostTrapShots, hostTrapModuleShots, clientTrapSuppressed, clientTrapSuppressSkipped, clientTrapReplicas, projectileSnapshotsReceived;
    }
    public partial class EtgMultiplayerPlugin : ProjectileSnapshotRouter.IRuntime
    {
        internal class NetworkProjectile
        {
            public uint id, sourceMillis, sequence, birthGroupKey;
            public int owner, clockCalibration;
            public byte kind, flags, module, variant;
            public ushort template, spriteId;
            public Vector3 position;
            public Vector2 velocity, scale;
            public float angle, damage, stoppingTrailLifetime, receivedAt, lastPacket, silence, clientPendingSampleTime, sentAt;
            public CoreDamageTypes damageTypes;
            public Projectile projectile;
            public object loopBlocked;
            public bool isTier0Reflectable, relocateFrame, clientSnapped, clientHasPendingSample;
            public SourceSampleClock clock;
            public ProjectileMotionHistory motion;
        }
        class ChallengePlaceable
        {
            public bool NativeStarted;
            public int Phase;
            public ChallengePlaceable Record => this;
            public float PublishAt;
        }
        int roomProbeNoPosition, roomProbeStale, roomProbeFloorMismatch, roomProbeCellInvalid;
        EtgMultiplayerPlugin roomsState => this;
        RoomHandler ResolveFootprintRoom(Vector2 footprint, RoomHandler previous) => footprint.GetAbsoluteRoom();
        bool replayingTrap, birthGroupOff = true;
        readonly List<BasicTrapController> published = new();
        void PublishTrapTriggered(BasicTrapController trap, uint hash = 0) => published.Add(trap);
        void SendEnvironmentTrapRequest(BasicTrapController trap) => throw new NotSupportedException();
        readonly EtgMultiplayerProjectilesState projectilesState = new();
        readonly List<string> events = new();
        void TrapAuthorityLog(string kind, string message) => events.Add(kind);
        bool EnsureTrapBulletIndex() => projectilesState.trapBulletTemplates.Count > 0;
        readonly HashSet<Projectile> watched = new();
        void WatchProjectile(Projectile shot) => watched.Add(shot);
        static bool NativeReflectionQuarantined(Projectile shot) => shot.gameObject.destroyed;
        static class ProjectileReflectionAgunimNative { public static bool IsReflectable(Projectile shot) => shot.IsReflectedBySword; }
        void EnsureHostProjectileReflection(Projectile shot) => throw new NotSupportedException();
        NetworkProjectile RentHostNetworkProjectile() => new NetworkProjectile();
        void ReadHostProjectile(NetworkProjectile state)
        {
            state.damage = state.projectile.baseData.damage;
            state.position = state.projectile.position;
            state.angle = state.projectile.angle;
            state.scale = new Vector2(1, 1);
        }
        static uint SourceMillisNow() => (uint)Math.Round(Time.unscaledTime * 1000);
        static void MarkHostProjectileSent(NetworkProjectile state, float now) { state.sentAt = now; }
        void CaptureBirthGroupMember(NetworkProjectile state, uint millis) => throw new NotSupportedException();
        readonly Queue<byte[]> outgoing = new();
        bool BroadcastWorldPacket(byte[] packet)
        {
            if (!hosting || !sessionStarted || packet.Length == 0) return false;
            outgoing.Enqueue((byte[])packet.Clone());
            return true;
        }
        int received;
        void ProjectileSnapshotRouter.IRuntime.Seal(byte[] packet) => throw new NotSupportedException();
        void ProjectileSnapshotRouter.IRuntime.ProfileRecords(int count) { received += count; }
        float ProjectileSnapshotRouter.IRuntime.ArrivalTime() => Time.unscaledTime;
        void ProjectileSnapshotRouter.IRuntime.RecordAnomaly() => throw new Exception("source clock anomaly");
        void ProjectileSnapshotRouter.IRuntime.RecordGap(byte kind) => events.Add("gap:" + kind);
        void ProjectileSnapshotRouter.IRuntime.RecordRelocation() => throw new NotSupportedException();
        void ProjectileSnapshotRouter.IRuntime.PruneLateCreates() => projectilesState.lateCreateProjectileIds.Clear();
        bool ProjectileSnapshotRouter.IRuntime.IsChallengeTrap(ushort owner, byte kind) => throw new NotSupportedException();
        NetworkProjectile ProjectileSnapshotRouter.IRuntime.NewRecord() => new NetworkProjectile();
        void ProjectileSnapshotRouter.IRuntime.AcceptSprite(NetworkProjectile state, ushort spriteId) { state.spriteId = spriteId; }
        void ProjectileSnapshotRouter.IRuntime.TraceBirth(uint id, uint key) => throw new NotSupportedException();

        public static int RunCadenceChecks(string trace)
        {
            failures = 0;
            using var log = new StreamWriter(trace);
            log.WriteLine("case,frame,protected,timer,state,derived,base,spawn,host,clientPending");
            foreach (string scenario in new[] { "normal", "ray", "point", "short", "empty", "basic", "challenge", "beam", "collision", "alternating" })
                RunTimer(scenario, log);
            CheckClientTimer();
            Console.WriteLine("timer failures=" + failures + " trace=" + trace);
            return failures;
        }
        static void RunTimer(string scenario, TextWriter log)
        {
            var host = Instance = new EtgMultiplayerPlugin();
            var client = new EtgMultiplayerPlugin { hosting = false, IsClient = true, mySlot = 2 };
            var game = GameManager.Instance = new GameManager();
            game.PrimaryPlayer.specRigidbody.UnitCenter = corpse;
            var victim = host.AddPeer(3, ghost);
            host.playerVitals[3].flags = 1;
            var down = host.coopLives[3] = new CoopLife { identity = victim.participantId, deaths = 1, anchorFloor = 3, anchor = ghost };
            var alive = host.AddPeer(2, ghost + new Vector2(3, 0));
            if (scenario == "empty") host.playerVitals[2].flags = 1;
            bool basic = scenario == "basic" || scenario == "challenge";
            var cannon = basic ? null : new ProjectileTrapController();
            BasicTrapController trap = cannon ?? new BasicTrapController();
            trap.transform.position = scenario == "ray" || scenario == "alternating" ? ghost - new Vector2(8, 0) : ghost;
            trap.triggerMethod = scenario == "collision" ? BasicTrapController.TriggerMethod.SpecRigidbody : BasicTrapController.TriggerMethod.Timer;
            if (scenario == "alternating") trap.triggerTimerDelay1 = 0.5f;
            if (scenario == "challenge") host.challengeFlameTraps.Add(trap, new ChallengePlaceable { NativeStarted = true, PublishAt = 5 });
            if (!basic)
            {
                cannon.shootPoint.position = trap.transform.position;
                if (scenario == "point") cannon.shootPoint.position += new Vector2(4, 0);
                if (scenario == "beam") cannon.projectileModule.shootStyle = ProjectileModule.ShootStyle.Beam;
            }
            SpawnManager.shots.Clear();
            Debug.warnings = 0;
            BraveTime.DeltaTime = 0.05f;
            trap.Start();
            int protectFrames = scenario == "normal" ? 0 : scenario == "short" ? 6 : 64;
            var fired = new List<int>();
            var collision = new PlayerController();
            collision.specRigidbody.UnitCenter = ghost;
            for (int frame = 1; frame <= 136; frame++)
            {
                Time.frameCount = frame;
                Time.unscaledTime = frame * BraveTime.DeltaTime;
                victim.lastPacketTime = alive.lastPacketTime = Time.unscaledTime;
                down.downed = frame <= protectFrames;
                int before = SpawnManager.shots.Count;
                trap.Update();
                if (scenario == "collision" && (frame == 20 || frame == 70 || frame == 71)) trap.Collide(collision.specRigidbody);
                if (SpawnManager.shots.Count != before) fired.Add(frame);
                while (host.outgoing.Count > 0) client.HandleProjectileSnapshot(host.outgoing.Dequeue());
                int pending = client.projectilesState.pendingProjectiles.Count;
                log.WriteLine(FormattableString.Invariant($"{scenario},{frame},{down.downed},{trap.m_triggerTimer:F3},{trap.m_state},{cannon?.originalCalls ?? 0},{trap.baseCalls},{SpawnManager.shots.Count},{host.projectilesState.hostProjectiles.Count},{pending}"));
                Check(host.projectilesState.hostProjectiles.Count == SpawnManager.shots.Count && pending == fired.Count, scenario + " registration " + frame);
                if (frame == protectFrames)
                {
                    Check(trap.triggers == 0 && fired.Count == 0 && trap.m_state == BasicTrapController.State.Ready, scenario + " suppressed");
                    if (scenario != "collision") Check(trap.m_triggerTimer >= 0, scenario + " timer debt " + trap.m_triggerTimer);
                }
            }
            foreach (var record in client.projectilesState.pendingProjectiles.Values)
                Check(record.owner == TrapOwnerFamily && record.damage == 2 && TrapBulletHash(record) == TrapBulletResourceHash(cannon.projectileModule.prefab), scenario + " client record");
            Console.WriteLine(scenario + " triggers=" + trap.triggers + " host=" + string.Join(",", fired) + " pending=" + client.projectilesState.pendingProjectiles.Count);
            if (scenario == "empty") Check(trap.m_triggerTimer == 1 && trap.baseCalls == 0 && fired.Count == 0, "no live remote");
            else if (basic)
            {
                Check(trap.triggers >= 2 && fired.Count == 0, scenario + " base resumed");
                Check(host.published.Count == (scenario == "challenge" ? 0 : trap.triggers), scenario + " publish ownership");
                if (scenario == "challenge") Check(host.challengeFlameTraps[trap].PublishAt == 0, "challenge state publish");
            }
            else if (scenario == "collision") Check(fired.Count == 1 && fired[0] == 70 && host.published.Count == 1, "non-timer collision, busy");
            else if (scenario == "beam") Check(fired.Count == 0 && Debug.warnings == trap.triggers && trap.triggers >= 3, "beam state only");
            else
            {
                Check(fired.Count == trap.triggers && host.watched.Count == fired.Count && host.published.Count == 0, scenario + " real trigger only");
                Check(fired.Count >= 3 && fired[0] > protectFrames && fired[0] <= protectFrames + 21, scenario + " resumed");
                if (scenario == "normal" || scenario == "short") Check(fired.Count == 6 && fired[0] >= 20 && fired[0] <= 21, scenario + " untouched cadence");
                else Check(fired.Count <= (scenario == "alternating" ? 5 : 4), scenario + " no overdue shots");
                for (int index = 1; index < fired.Count; index++)
                {
                    int gap = fired[index] - fired[index - 1];
                    Check(Math.Abs(gap - 20) <= 1 || scenario == "alternating" && Math.Abs(gap - 10) <= 1, scenario + " gap " + gap);
                }
                if (scenario == "alternating" && fired.Count >= 3) Check(Math.Abs(fired[2] - fired[0] - 30) <= 1, "native delay array");
            }
        }
        static void CheckClientTimer()
        {
            var client = Instance = new EtgMultiplayerPlugin { hosting = false, IsClient = true, mySlot = 2 };
            GameManager.Instance.PrimaryPlayer.specRigidbody.UnitCenter = ghost;
            var cannon = new ProjectileTrapController { triggerMethod = BasicTrapController.TriggerMethod.Timer };
            cannon.shootPoint.position = cannon.transform.position = ghost;
            cannon.Start();
            var flame = new BasicTrapController { triggerMethod = BasicTrapController.TriggerMethod.Timer };
            flame.transform.position = ghost;
            client.challengeFlameTraps[flame] = new ChallengePlaceable { NativeStarted = true };
            flame.Start();
            SpawnManager.shots.Clear();
            var prefab = cannon.projectileModule.prefab;
            for (int frame = 1; frame <= 40; frame++)
            {
                Time.frameCount = frame;
                Time.unscaledTime = frame * BraveTime.DeltaTime;
                if (frame == 21) client.projectilesState.trapBulletTemplates.Add(TrapBulletResourceHash(prefab), prefab.projectile);
                cannon.Update();
                flame.Update();
            }
            Check(flame.m_triggerTimer == 1 && flame.triggers == 0, "client challenge driven by host");
            Check(SpawnManager.shots.Count == 2 && !SpawnManager.shots[0].destroyed && SpawnManager.shots[1].destroyed
                && !SpawnManager.shots[1].projectile.specRigidbody.enabled && client.projectilesState.clientTrapSuppressed == 1
                && client.projectilesState.clientTrapSuppressSkipped == 1 && client.outgoing.Count == 0, "client unresolved/resolved shot");
        }
    }
}
