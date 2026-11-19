#if REFLECTION_REPLICA_CACHE
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private bool IsClient = true, hosting, sessionStarted = true;
        private Guid wireSessionId = Guid.NewGuid();
        private byte mySlot = 1;
        private int myFloor = 1;
        private readonly Dictionary<uint, NetworkProjectile> remoteProjectiles = new Dictionary<uint, NetworkProjectile>();
        private readonly Dictionary<uint, NetworkProjectile> pendingProjectiles = new Dictionary<uint, NetworkProjectile>();
        private readonly Dictionary<uint, NetworkProjectile> preparedProjectiles = new Dictionary<uint, NetworkProjectile>();
        private readonly Dictionary<Projectile, uint> remoteProjectileIds = new Dictionary<Projectile, uint>();
        private readonly HashSet<uint> removedProjectileIds = new HashSet<uint>();
        private readonly HashSet<Projectile> quarantined = new HashSet<Projectile>();
        private long reflectionSnapshotsRejected, reflectionSnapshotsApplied, reflectionReplicaAuthorityReasserted;
        private long reflectionReplicaMotionRestored, reflectionReplicaMotionSkipped;
        private long reflectionReplicaComponentsRestored, reflectionReplicaComponentsRejected, projectileUnknownRemovals;
        private static readonly FieldInfo projectileTrailStoppingField = typeof(ProjectileTrailRendererController)
            .GetField("isStopping", BindingFlags.Instance | BindingFlags.NonPublic);
        private int logs, pooled;
        private readonly BirthLedgerFixture birthGroupLedger = new BirthLedgerFixture();
        private sealed class BirthLedgerFixture
        {
            internal void NoteReleased(uint group, uint id, float now) { }
            internal void NoteCommitTombstoned(uint group, uint id, float now) { }
        }
        private uint LocalOriginBinding() { return 19; }
        private bool NativeReflectionQuarantined(Projectile projectile) { return quarantined.Contains(projectile); }
        private void LogBoth(string message) { logs++; }
        private void ApplyMeduziProjectileVisual(uint id, Projectile projectile) { }
        private void CaptureMeduziProjectileVisual(uint id, Projectile projectile) { }
        private void ReplayPreparedRemoteProjectileTerminal(uint id, NetworkProjectile state, byte effects) { }
        private void AbandonPreparedProjectile(NetworkProjectile state, bool value) { }
        private void RetireMineFlayerTrail(uint id) { }
        private void ForgetMeduziProjectileVisual(uint id) { }
        private void PerfDangerTerminal(double elapsed) { }
        private void RememberClientReflectionProjection(Projectile projectile, uint id) { }
        private void StopRemoteProjectilePresentation(Projectile projectile, bool tombstone, byte effects) { }
        private void RestoreReusedComponentState(Projectile projectile) { }
        private bool TryReturnProjectileToPool(Projectile projectile) { pooled++; return true; }

        private sealed class CacheScene
        {
            internal EtgMultiplayerPlugin Plugin;
            internal NetworkProjectile State;
            internal ProjectileReflectionDeliveryRoute Route;
            internal ProjectileReflectionReplicaState Snapshot;
        }

        private static Projectile CacheProjectile(bool agunim)
        {
            Projectile projectile = new Projectile();
            if (agunim) projectile.agunimComponents = new[] { new AgunimReflectProjectile() };
            return projectile;
        }

        private static CacheScene CacheSceneNew(bool agunim, bool pending = false)
        {
            CacheScene scene = new CacheScene { Plugin = new EtgMultiplayerPlugin() };
            Guid authority = Guid.NewGuid();
            scene.Route = new ProjectileReflectionDeliveryRoute(scene.Plugin.wireSessionId, Guid.NewGuid(), authority,
                1, Guid.NewGuid(), new ProjectileReflectionParticipant(1, Guid.NewGuid(), 19),
                new ProjectileReflectionParticipant(0, authority, 7));
            scene.State = new NetworkProjectile { id = 7, sequence = 9, projectile = pending ? null : CacheProjectile(agunim) };
            if (pending) scene.Plugin.pendingProjectiles.Add(scene.State.id, scene.State);
            else
            {
                scene.Plugin.remoteProjectiles.Add(scene.State.id, scene.State);
                scene.Plugin.remoteProjectileIds.Add(scene.State.projectile, scene.State.id);
            }
            scene.Snapshot = CacheSnapshot(scene, 1, 10, 30f, agunim);
            return scene;
        }

        private static ProjectileReflectionReplicaState CacheSnapshot(CacheScene scene, ulong version, uint sequence,
            float speed, bool agunim)
        {
            ProjectileReflectionObservation observation = new ProjectileReflectionObservation {
                X = 7, Y = 8, Z = -1, DirectionX = 0.6f, DirectionY = -0.8f,
                VelocityX = 18, VelocityY = -24, LastVelocityX = 17, LastVelocityY = -23,
                Speed = speed, Damage = speed * 2, Angle = 45, AdditionalScale = 2,
                ScaleX = 2, ScaleY = 3, ScaleZ = 1, SpriteId = 3,
                PlayerCollision = false, EnemyCollision = true, ProjectileCollision = true, Black = true
            };
            ProjectileReflectionAgunimState componentState = null;
            if (agunim)
            {
                Projectile source = CacheProjectile(true);
                source.agunimComponents[0].TestPlayerReflects = 2;
                source.spriteAnimator.OverrideTimeScale = 2.25f;
                CacheRequire(ProjectileReflectionAgunimNative.TryCapture(source, out componentState), "capture Agunim");
            }
            ProjectileReflectionLease lease = new ProjectileReflectionLease(scene.Route.WireSession, scene.Route.Branch,
                scene.Route.AuthorityIncarnation, scene.Route.Floor, scene.State.id, version);
            ProjectileReflectionReplicaState snapshot = ProjectileReflectionReplicaState.Create(lease, scene.Route.Remote,
                sequence, ProjectileReflectionStateCodec.Encode(lease, observation, componentState));
            CacheRequire(snapshot != null, "real codec rejected the input");
            return snapshot;
        }

        private static void CacheRequire(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private static void CacheApply(CacheScene scene)
        {
            CacheRequire(scene.Plugin.ApplyProjectileReflectionSnapshot(scene.Snapshot, scene.Route), "snapshot retained");
        }

        private static bool CacheFlags(Projectile projectile)
        {
            return !projectile.collidesWithPlayer && projectile.collidesWithEnemies
                && projectile.collidesWithProjectiles && projectile.IsBlackBullet;
        }

        private static void ClearCacheFlags(Projectile projectile)
        {
            projectile.collidesWithPlayer = true;
            projectile.collidesWithEnemies = false;
            projectile.collidesWithProjectiles = false;
            projectile.IsBlackBullet = false;
        }

        private static void CacheAllocation(bool agunim, uint worldSequence)
        {
            CacheScene scene = CacheSceneNew(agunim);
            CacheApply(scene);
            scene.State.sequence = worldSequence;
            MethodInfo counter = typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes);
            CacheRequire(counter != null, "allocation counter unavailable");
            Func<long> allocated = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>), counter);
            for (int frame = 0; frame < 30; frame++) scene.Plugin.ApplyProjectileVisual(scene.State);
            long start = allocated();
            for (int frame = 0; frame < 300; frame++) scene.Plugin.ApplyProjectileVisual(scene.State);
            long bytes = allocated() - start;
            Console.WriteLine("ALLOCATION agunim=" + agunim + " world=" + worldSequence + " frames=300 bytes=" + bytes);
            CacheRequire(scene.Plugin.reflectionReplicaComponentsRestored == 1, "components restored more than once");
            CacheRequire(bytes == 0, "repeated presentation allocated " + bytes + " bytes");
        }

        private static void CacheWorldSequence(uint sequence)
        {
            CacheScene scene = CacheSceneNew(true);
            CacheApply(scene);
            scene.State.sequence = sequence;
            Projectile projectile = scene.State.projectile;
            projectile.Speed = 99;
            projectile.agunimComponents[0].TestPlayerReflects = 3;
            projectile.spriteAnimator.OverrideTimeScale = 9;
            long reasserted = scene.Plugin.reflectionReplicaAuthorityReasserted;
            for (int frame = 0; frame < 300; frame++)
            {
                ClearCacheFlags(projectile);
                scene.Plugin.ApplyProjectileReflectionComponents(scene.State);
                CacheRequire(CacheFlags(projectile) == (sequence <= 10), "world sequence reassertion changed");
            }
            CacheRequire(projectile.Speed == 99 && projectile.agunimComponents[0].TestPlayerReflects == 3
                && projectile.spriteAnimator.OverrideTimeScale == 9, "component/motion restored on another frame");
            CacheRequire(scene.Plugin.reflectionReplicaComponentsRestored == 1
                && scene.Plugin.reflectionReplicaAuthorityReasserted - reasserted == (sequence <= 10 ? 300 : 0),
                "restore/reassert counters changed");
        }

        public static int RunReplicaCacheTests()
        {
            List<KeyValuePair<string, Action>> cases = new List<KeyValuePair<string, Action>>();
            foreach (bool agunim in new[] { false, true })
            {
                bool component = agunim;
                foreach (uint sequence in new uint[] { 9, 10, 11 })
                {
                    uint selectedSequence = sequence;
                    cases.Add(new KeyValuePair<string, Action>("allocation-300-" + agunim + "-world" + sequence,
                        delegate { CacheAllocation(component, selectedSequence); }));
                }
            }
            foreach (uint sequence in new uint[] { 9, 10, 11 })
            {
                uint selectedSequence = sequence;
                cases.Add(new KeyValuePair<string, Action>("scalar-reassert-world" + sequence,
                    delegate { CacheWorldSequence(selectedSequence); }));
            }
            cases.Add(new KeyValuePair<string, Action>("decoder-public-independent-and-allocation-control", delegate {
                CacheScene scene = CacheSceneNew(true);
                ProjectileReflectionObservation first, second;
                ProjectileReflectionAgunimState firstAgunim, secondAgunim;
                CacheRequire(scene.Snapshot.TryRead(out first, out firstAgunim), "first decoder read");
                first.Speed = 999; first.Black = false; first.PlayerCollision = true;
                CacheRequire(scene.Snapshot.TryRead(out second, out secondAgunim), "second decoder read");
                CacheRequire(!ReferenceEquals(first, second) && !ReferenceEquals(firstAgunim, secondAgunim)
                    && second.Speed == 30 && second.Black && !second.PlayerCollision, "public reads share mutable state");
                Func<long> allocated = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>),
                    typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes));
                long start = allocated();
                for (int iteration = 0; iteration < 300; iteration++)
                    CacheRequire(scene.Snapshot.TryRead(out second, out secondAgunim), "decoder control");
                long bytes = allocated() - start;
                Console.WriteLine("DECODER_CONTROL reads=300 bytes=" + bytes);
                CacheRequire(bytes > 0, "real decoder allocation control did not allocate");
                CacheApply(scene);
                second.Black = false;
                ClearCacheFlags(scene.State.projectile);
                scene.Plugin.ApplyProjectileReflectionComponents(scene.State);
                CacheRequire(CacheFlags(scene.State.projectile), "public read mutation leaked into presentation");
            }));
            cases.Add(new KeyValuePair<string, Action>("restore-read-only-and-replacement", delegate {
                CacheScene scene = CacheSceneNew(true);
                CacheApply(scene);
                Projectile old = scene.State.projectile;
                old.Speed = 111; old.agunimComponents[0].TestPlayerReflects = 3; old.spriteAnimator.OverrideTimeScale = 9;
                Projectile replacement = CacheProjectile(true);
                replacement.enabled = false; replacement.specRigidbody.enabled = false;
                scene.Plugin.remoteProjectileIds.Remove(old);
                scene.State.projectile = replacement;
                scene.Plugin.remoteProjectileIds.Add(replacement, scene.State.id);
                scene.Plugin.ApplyProjectileVisual(scene.State);
                CacheRequire(replacement.Speed == 30 && replacement.agunimComponents[0].TestPlayerReflects == 2
                    && replacement.spriteAnimator.OverrideTimeScale == 2.25f && CacheFlags(replacement),
                    "native restore or old object mutation contaminated cached observation/Agunim");
                CacheRequire(!replacement.enabled && !replacement.specRigidbody.enabled, "disabled object awakened");
                scene.Plugin.ApplyProjectileVisual(scene.State);
                CacheRequire(scene.Plugin.reflectionReplicaComponentsRestored == 2, "replacement restored more than once");
            }));
            cases.Add(new KeyValuePair<string, Action>("lease-new-duplicate-conflict-stale", delegate {
                CacheScene scene = CacheSceneNew(true);
                CacheApply(scene);
                ProjectileReflectionReplicaState old = scene.Snapshot;
                scene.Snapshot = CacheSnapshot(scene, 2, 12, 45, false);
                scene.State.projectile.agunimComponents = new AgunimReflectProjectile[0];
                CacheApply(scene);
                CacheRequire(scene.State.projectile.Speed == 45 && scene.State.damage == 90 && scene.State.sequence == 12,
                    "new snapshot did not replace cached scalars");
                scene.State.projectile.Speed = 71;
                CacheApply(scene);
                scene.Plugin.ApplyProjectileReflectionSnapshot(CacheSnapshot(scene, 2, 12, 88, false), scene.Route);
                scene.Plugin.ApplyProjectileReflectionSnapshot(old, scene.Route);
                CacheRequire(scene.State.projectile.Speed == 71 && scene.Plugin.reflectionSnapshotsApplied == 2
                    && scene.Plugin.reflectionSnapshotsRejected == 2 && scene.Plugin.reflectionReplicaComponentsRestored == 2,
                    "duplicate/conflict/stale lease changed cached state");
                Projectile replacement = CacheProjectile(false);
                scene.Plugin.remoteProjectileIds.Remove(scene.State.projectile);
                scene.State.projectile = replacement; scene.Plugin.remoteProjectileIds.Add(replacement, scene.State.id);
                scene.Plugin.ApplyProjectileVisual(scene.State);
                CacheRequire(replacement.Speed == 45 && scene.State.reflectionComponentsRestored,
                    "new lease retained old Agunim state");
            }));
            cases.Add(new KeyValuePair<string, Action>("pending-materialization-newer-world-components", delegate {
                CacheScene scene = CacheSceneNew(true, true);
                CacheApply(scene);
                CacheRequire(scene.Plugin.reflectionReplicaComponentsRestored == 0, "pending state restored components");
                scene.State.sequence = 11;
                Projectile projectile = CacheProjectile(true); projectile.Speed = 84;
                scene.State.projectile = projectile;
                scene.Plugin.pendingProjectiles.Remove(scene.State.id);
                scene.Plugin.remoteProjectiles.Add(scene.State.id, scene.State);
                scene.Plugin.remoteProjectileIds.Add(projectile, scene.State.id);
                scene.Plugin.ApplyProjectileVisual(scene.State);
                CacheRequire(projectile.Speed == 84 && !scene.State.reflectionMotionRestored
                    && projectile.agunimComponents[0].TestPlayerReflects == 2, "delayed creation overwrote newer motion");
                CacheRequire(scene.Plugin.reflectionReplicaMotionSkipped == 1, "newer world skip not counted");
            }));
            cases.Add(new KeyValuePair<string, Action>("component-reject-once-replacement-recovers", delegate {
                CacheScene scene = CacheSceneNew(true);
                scene.State.projectile.agunimComponents[0].SpeedIncreases[0]++;
                CacheApply(scene);
                for (int frame = 0; frame < 300; frame++) scene.Plugin.ApplyProjectileVisual(scene.State);
                CacheRequire(scene.Plugin.reflectionReplicaComponentsRejected == 1 && scene.Plugin.logs == 1,
                    "failed restore repeated every frame");
                scene.Plugin.remoteProjectileIds.Remove(scene.State.projectile);
                scene.State.projectile = CacheProjectile(true);
                scene.Plugin.remoteProjectileIds.Add(scene.State.projectile, scene.State.id);
                scene.Plugin.ApplyProjectileVisual(scene.State);
                CacheRequire(scene.State.reflectionComponentsRestored
                    && scene.State.projectile.agunimComponents[0].TestPlayerReflects == 2, "rejected restore polluted cache");
            }));
            cases.Add(new KeyValuePair<string, Action>("retirement-pool-reuse-old-state-gated", delegate {
                CacheScene scene = CacheSceneNew(true);
                CacheApply(scene);
                NetworkProjectile retired = scene.State;
                Projectile projectile = retired.projectile;
                scene.Plugin.DestroyRemoteProjectile(retired.id, true);
                CacheRequire(scene.Plugin.pooled == 1 && scene.Plugin.remoteProjectiles.Count == 0
                    && scene.Plugin.remoteProjectileIds.Count == 0, "actual retirement did not remove mappings");
                ClearCacheFlags(projectile); projectile.Speed = 123;
                scene.Plugin.ApplyProjectileReflectionComponents(retired);
                CacheRequire(projectile.Speed == 123 && !CacheFlags(projectile), "retired cache still writes the pooled object");
                scene.State = new NetworkProjectile { id = 8, projectile = projectile, sequence = 9 };
                scene.Plugin.remoteProjectiles.Add(8, scene.State); scene.Plugin.remoteProjectileIds.Add(projectile, 8);
                scene.Plugin.ApplyProjectileVisual(scene.State);
                CacheRequire(scene.State.reflection == null && projectile.Speed == 123, "pool birth inherited previous cache");
                scene.Snapshot = CacheSnapshot(scene, 1, 10, 52, true); CacheApply(scene);
                scene.Plugin.ApplyProjectileReflectionComponents(retired);
                CacheRequire(projectile.Speed == 52 && ReferenceEquals(scene.State.reflection, scene.Snapshot),
                    "retired identity altered the new lease");
            }));
            cases.Add(new KeyValuePair<string, Action>("retired-pending-and-floor-route", delegate {
                CacheScene scene = CacheSceneNew(true, true); CacheApply(scene);
                scene.Plugin.DestroyRemoteProjectile(scene.State.id, true);
                CacheRequire(scene.Plugin.pendingProjectiles.Count == 0, "pending retirement retained presentation");
                long applied = scene.Plugin.reflectionSnapshotsApplied;
                CacheApply(scene);
                CacheRequire(scene.Plugin.reflectionSnapshotsApplied == applied, "tombstone resurrected snapshot");
                scene.Plugin.myFloor = 2;
                CacheApply(scene);
                CacheRequire(scene.Plugin.reflectionSnapshotsRejected == 1, "old floor route was accepted");
            }));
            cases.Add(new KeyValuePair<string, Action>("quarantine-and-identity-isolation", delegate {
                CacheScene scene = CacheSceneNew(true); CacheApply(scene);
                Projectile projectile = scene.State.projectile;
                ClearCacheFlags(projectile); scene.Plugin.quarantined.Add(projectile);
                scene.Plugin.ApplyProjectileReflectionComponents(scene.State);
                CacheRequire(!CacheFlags(projectile), "quarantined object was rewritten");
                scene.Plugin.quarantined.Clear(); scene.Plugin.remoteProjectileIds[projectile] = 99;
                scene.Plugin.ApplyProjectileReflectionComponents(scene.State);
                CacheRequire(!CacheFlags(projectile), "foreign identity reused cached observation");
            }));
            cases.Add(new KeyValuePair<string, Action>("world-wrap-newer-is-not-rolled-back", delegate {
                CacheScene scene = CacheSceneNew(false);
                scene.State.sequence = uint.MaxValue - 1;
                scene.Snapshot = CacheSnapshot(scene, 1, uint.MaxValue, 30, false); CacheApply(scene);
                scene.State.sequence = 0;
                ClearCacheFlags(scene.State.projectile);
                scene.Plugin.ApplyProjectileReflectionComponents(scene.State);
                CacheRequire(!CacheFlags(scene.State.projectile), "sequence wrap reasserted stale scalar state");
            }));
            int passed = 0, failed = 0;
            foreach (KeyValuePair<string, Action> test in cases)
            {
                try { test.Value(); passed++; Console.WriteLine("PASS " + test.Key); }
                catch (Exception error) { failed++; Console.WriteLine("FAIL " + test.Key + ": " + error.Message); }
            }
            Console.WriteLine("REFLECTION_REPLICA_CACHE_RESULT pass=" + passed + " fail=" + failed);
            return failed == 0 ? 0 : 1;
        }
    }
}

public static class ReflectionReplicaCacheEntry
{
    public static int Main(string[] args)
    {
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs request) {
            string path = System.IO.Path.Combine(args[0], new AssemblyName(request.Name).Name + ".dll");
            return System.IO.File.Exists(path) ? Assembly.LoadFrom(path) : null;
        };
        return EtgMultiplayer.EtgMultiplayerPlugin.RunReplicaCacheTests();
    }
}
#else
using System;
using System.Collections.Generic;
using UnityEngine;

// Resource discovery/materialization and physical transport remain explicit fixtures.
public static class StaticReferenceManager
{
    public static readonly List<Projectile> AllProjectiles = new List<Projectile>();
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private readonly List<byte[]> worldSnapshots = new List<byte[]>();
        private readonly List<uint> scratchRemovedProjectiles = new List<uint>();
        private readonly List<NetworkProjectile> scratchLiveProjectiles = new List<NetworkProjectile>();
        private readonly HashSet<int> missingEnemyIds = new HashSet<int>();
        private long projectileSnapshotsReceived, pendingProjectileTemplateDrops, pendingProjectileOverflowDrops;
        private long pendingProjectileTemplateRetries, trapBulletIndexMisses;
        private bool replicaMaterializationReady = true, replicaTemplateReady = true;
        private Func<Projectile> replicaFactory = Shot;
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private static bool IsTrapOwner(int owner) { return owner >= 60000; }
        private void LogTrapAuthority() { }
        private bool CanCreateEnemyDummies() { return replicaMaterializationReady; }
        private void ProfileEntityRecords(int count) { }
        private float SampleArrivalTime() { return Time.unscaledTime; }
        private void PerfDangerTerminal(double elapsed) { }
        private Projectile ResolveProjectilePrefab(NetworkProjectile state, object owner)
        { return replicaTemplateReady ? new Projectile() : null; }
        private bool CreateRemoteProjectile(NetworkProjectile state)
        {
            if (!replicaTemplateReady || !replicaMaterializationReady) return false;
            Projectile projectile = replicaFactory();
            state.projectile = projectile;
            state.createdAt = Time.unscaledTime;
            projectile.transform.position = state.position;
            projectile.specRigidbody.Velocity = state.velocity;
            remoteProjectiles[state.id] = state;
            remoteProjectileIds[projectile] = state.id;
            ApplyProjectileVisual(state);
            return true;
        }

        private static T ReplicaIn<T>(EtgMultiplayerPlugin plugin, Func<T> action)
        {
            EtgMultiplayerPlugin previous = Instance;
            Instance = plugin;
            try { return action(); }
            finally { Instance = previous; }
        }
        private static void ReplicaIn(EtgMultiplayerPlugin plugin, Action action)
        { ReplicaIn(plugin, delegate { action(); return true; }); }

        private static void ReplicaWorldFrame(EtgMultiplayerPlugin plugin, byte[] packet)
        {
            ReplicaIn(plugin, delegate {
                plugin.HandleProjectileSnapshot(packet);
                // Reception only queues births; the product frame drains them.
                plugin.TickRemoteProjectiles();
            });
        }

        private sealed class ReplicaPair
        {
            internal readonly EtgMultiplayerPlugin H, C;
            internal readonly Projectile original;
            internal readonly PlayerController player;
            internal readonly ProjectileReflectionMessageDelivery sender, receiver;
            internal readonly Dictionary<uint, ulong> versions = new Dictionary<uint, ulong>();
            internal readonly ProjectileReflectionDeliveryRoute route;
            internal readonly uint id;
            internal readonly byte[] birth;

            internal ReplicaPair(bool metadata = true, bool agunim = false)
            {
                StaticReferenceManager.AllProjectiles.Clear();
                H = Plugin();
                player = GameManager.Instance.PrimaryPlayer;
                original = agunim ? AgunimShot(0, -1f) : Shot();
                original.transform.position = new Vector3(0, 0, -1);
                H.enemyStates[42] = new EnemyState { actor = (AIActor)original.Owner, floor = H.hostFloorCounter };
                H.RegisterHostProjectile(original, 42, 0, 0, 0, 0);
                id = H.hostProjectileIds[original];
                birth = H.worldSnapshots[0];
                C = new EtgMultiplayerPlugin { hosting = false, IsClient = true, mySlot = 1, binding = 19,
                    wireSessionId = H.wireSessionId, myFloor = H.hostFloorCounter, hostFloorCounter = 0 };
                if (agunim) C.replicaFactory = delegate { return AgunimShot(0, -1f); };
                route = new ProjectileReflectionDeliveryRoute(H.wireSessionId, H.branch, H.incarnation,
                    (ushort)H.hostFloorCounter, Guid.NewGuid(),
                    new ProjectileReflectionParticipant(0, H.incarnation, H.binding),
                    new ProjectileReflectionParticipant(1, Guid.NewGuid(), C.binding));
                sender = new ProjectileReflectionMessageDelivery(route);
                receiver = new ProjectileReflectionMessageDelivery(route.Reverse());
                if (metadata) World(birth);
            }

            internal NetworkProjectile State { get { return C.remoteProjectiles[id]; } }
            internal Projectile Replica { get { return State.projectile; } }
            internal void World(byte[] packet) { ReplicaWorldFrame(C, packet); }
            internal void Reflect()
            { ReplicaIn(H, delegate { EtgMultiplayerPlugin.Reflect(original, player); }); }
            internal void Publish()
            { ReplicaIn(H, delegate { H.PublishProjectileReflectionSnapshots(sender, versions); }); }
            internal void Deliver()
            {
                sender.Flush(Time.unscaledTime, delegate(byte[] packet) {
                    byte[] ack, unused;
                    Require(receiver.Receive(packet, route.Local, out ack) && ack != null,
                        "Completed snapshot was not stored.");
                    Require(sender.Receive(ack, route.Remote, out unused), "Storage ACK was not accepted.");
                    return true;
                }, 16);
            }
            internal ProjectileReflectionReplicaState Peek()
            {
                ulong sequence; ProjectileReflectionMessage message;
                Require(receiver.TryPeek(out sequence, out message)
                    && message.Kind == ProjectileReflectionMessageKind.Snapshot
                    && message.Request == null && message.Grant() == null, "No non-executable snapshot.");
                return message.Snapshot;
            }
            internal bool Apply()
            {
                ulong sequence; ProjectileReflectionMessage message;
                Require(receiver.TryPeek(out sequence, out message), "No inbox snapshot.");
                bool applied = ReplicaIn(C, delegate {
                    return C.ApplyProjectileReflectionSnapshot(message.Snapshot, receiver.Route);
                });
                if (applied) Require(receiver.Consume(sequence), "Snapshot was not consumed.");
                return applied;
            }
            internal void Complete() { Reflect(); Publish(); Deliver(); Require(Apply(), "Snapshot was retained."); }
            internal void Tick(float elapsed)
            {
                Time.unscaledTime += elapsed;
                BraveTime.DeltaTime = elapsed;
                ReplicaIn(C, delegate { C.TickProjectileSync(elapsed); });
            }
        }

        private static ProjectileReflectionReplicaState ChangeReplicaState(ProjectileReflectionReplicaState source,
            ulong version, uint sequence, float damage)
        {
            ProjectileReflectionObservation observation;
            ProjectileReflectionAgunimState agunim;
            Require(source.TryRead(out observation, out agunim), "Missing replica observation.");
            observation.Damage = damage;
            ProjectileReflectionLease lease = source.Lease;
            lease = new ProjectileReflectionLease(lease.WireSession, lease.Branch, lease.AuthorityIncarnation,
                lease.Floor, lease.ProjectileId, version);
            return ProjectileReflectionReplicaState.Create(lease, source.Holder, sequence,
                ProjectileReflectionStateCodec.Encode(lease, observation, agunim));
        }

        private static void SetReplicaMotion(Projectile projectile, float speed)
        {
            projectile.Direction = new Vector2(0.6f, -0.8f);
            projectile.Speed = speed;
            projectile.LastVelocity = new Vector2(-speed, 3f);
            projectile.AdditionalScaleMultiplier = 2.5f;
            projectile.specRigidbody.Velocity = new Vector2(speed * 0.6f, -speed * 0.8f);
        }

        private static bool HasReplicaMotion(Projectile projectile, float speed)
        {
            return projectile.Direction.x == 0.6f && projectile.Direction.y == -0.8f
                && projectile.Speed == speed && projectile.LastVelocity.x == -speed
                && projectile.LastVelocity.y == 3f && projectile.AdditionalScaleMultiplier == 2.5f;
        }

        private static void RunReflectionReplicaMotionTests()
        {
            Case("replica-motion-restores-stopped-completed-values", delegate {
                ReplicaPair pair = new ReplicaPair();
                GameActor owner = pair.Replica.Owner;
                SpeculativeRigidbody shooter = pair.Replica.Shooter;
                int writes = 0, callbacks = 0;
                pair.Replica.onMotionWrite = delegate {
                    Require(!pair.Replica.enabled && !pair.Replica.specRigidbody.enabled,
                        "Native motion was written while the replica could run.");
                    writes++;
                };
                pair.Replica.reflected = delegate { callbacks++; };
                pair.original.reflected = delegate { SetReplicaMotion(pair.original, 31f); };
                pair.Complete();
                Require(HasReplicaMotion(pair.Replica, 31f)
                    && pair.Replica.specRigidbody.Velocity.x == 31f * 0.6f
                    && pair.Replica.specRigidbody.Velocity.y == -31f * 0.8f && writes == 3
                    && pair.State.reflectionMotionRestored && pair.C.reflectionReplicaMotionRestored == 1,
                    "Completed reflection left native motion at the prefab's values.");
                ReplicaIn(pair.C, delegate { pair.Replica.Update(); });
                Require(callbacks == 0 && pair.Replica.calls == 0 && pair.Replica.updates == 0
                    && pair.Replica.spawned == 0 && ReferenceEquals(owner, pair.Replica.Owner)
                    && ReferenceEquals(shooter, pair.Replica.Shooter)
                    && pair.Replica.enabled && pair.Replica.specRigidbody.enabled,
                    "Motion restoration executed lifecycle, reassigned actors or granted simulation.");
            });
            Case("replica-motion-includes-parent-postprocessing", delegate {
                ReplicaPair pair = new ReplicaPair();
                ReplicaIn(pair.H, delegate {
                    CallWith(1, delegate {
                        Reflect(pair.original, pair.player);
                        SetReplicaMotion(pair.original, 37f);
                    });
                });
                pair.Publish(); pair.Deliver(); Require(pair.Apply(), "Parent result was retained.");
                Require(HasReplicaMotion(pair.Replica, 37f) && pair.original.calls == 1 && pair.Replica.calls == 0,
                    "Motion came from the inner reflection instead of the completed parent.");
            });
            Case("replica-motion-pending-materialization-keeps-result", delegate {
                ReplicaPair pair = new ReplicaPair(false);
                pair.C.replicaMaterializationReady = false; pair.World(pair.birth);
                pair.original.reflected = delegate { SetReplicaMotion(pair.original, 33f); };
                pair.Reflect(); pair.Publish(); pair.Deliver(); Require(pair.Apply(), "Pending result was retained.");
                pair.C.replicaMaterializationReady = true; pair.Tick(0);
                Require(HasReplicaMotion(pair.Replica, 33f), "Materialization discarded completed native motion.");
            });
            Case("replica-motion-newer-world-does-not-regress", delegate {
                ReplicaPair pair = new ReplicaPair();
                pair.original.reflected = delegate { SetReplicaMotion(pair.original, 31f); };
                pair.Reflect(); pair.Publish(); pair.Deliver();
                SetReplicaMotion(pair.original, 43f);
                ReplicaIn(pair.H, delegate { pair.H.TickProjectileSync(0.05f); });
                pair.World(pair.H.worldSnapshots[pair.H.worldSnapshots.Count - 1]);
                SetReplicaMotion(pair.Replica, 43f);
                Require(pair.Apply() && HasReplicaMotion(pair.Replica, 43f)
                    && pair.Replica.specRigidbody.Velocity.x == 43f * 0.6f && pair.State.sequence == 2,
                    "A delayed completed result rolled back newer native motion.");
            });
            Case("replica-motion-newer-world-before-materialization", delegate {
                ReplicaPair pair = new ReplicaPair(false);
                pair.C.replicaMaterializationReady = false; pair.World(pair.birth);
                pair.original.reflected = delegate { SetReplicaMotion(pair.original, 31f); };
                pair.Reflect(); pair.Publish(); pair.Deliver(); Require(pair.Apply(), "Pending result was retained.");
                SetReplicaMotion(pair.original, 47f);
                ReplicaIn(pair.H, delegate { pair.H.TickProjectileSync(0.05f); });
                pair.World(pair.H.worldSnapshots[pair.H.worldSnapshots.Count - 1]);
                pair.C.replicaFactory = delegate { Projectile p = Shot(); SetReplicaMotion(p, 47f); return p; };
                pair.C.replicaMaterializationReady = true; pair.Tick(0);
                Require(HasReplicaMotion(pair.Replica, 47f) && pair.State.sequence == 2,
                    "Delayed materialization applied motion behind its current world sample.");
            });
            Case("replica-motion-restores-each-lease-once", delegate {
                ReplicaPair pair = new ReplicaPair();
                pair.original.reflected = delegate { SetReplicaMotion(pair.original, 31f); };
                pair.Complete();
                SetReplicaMotion(pair.Replica, 53f);
                ReplicaIn(pair.C, delegate {
                    pair.C.ApplyProjectileVisual(pair.State);
                    pair.C.ApplyProjectileReflectionSnapshot(pair.State.reflection, pair.receiver.Route);
                });
                Require(HasReplicaMotion(pair.Replica, 53f), "A duplicate repeated the motion write.");
                pair.original.reflected = delegate { SetReplicaMotion(pair.original, 41f); };
                pair.Complete();
                Require(HasReplicaMotion(pair.Replica, 41f) && pair.State.reflection.Lease.Version == 3,
                    "The next completed lease did not update native motion.");
                Require(pair.C.reflectionReplicaMotionRestored == 2,
                    "Duplicate or visual updates repeated the motion restore.");
            });
            Case("replica-motion-restores-disabled-and-rebound-objects", delegate {
                ReplicaPair pair = new ReplicaPair();
                pair.Replica.enabled = false; pair.Replica.specRigidbody.enabled = false;
                pair.original.reflected = delegate { SetReplicaMotion(pair.original, 31f); };
                pair.Complete();
                Require(HasReplicaMotion(pair.Replica, 31f) && !pair.Replica.enabled
                    && !pair.Replica.specRigidbody.enabled, "Restore awakened or skipped a disabled replica.");
                Projectile old = pair.Replica, replacement = Shot();
                pair.C.remoteProjectileIds.Remove(old);
                pair.State.projectile = replacement; pair.C.remoteProjectileIds[replacement] = pair.id;
                ReplicaIn(pair.C, delegate { pair.C.ApplyProjectileVisual(pair.State); });
                Require(HasReplicaMotion(replacement, 31f), "Replacement object lost the completed motion.");
                SetReplicaMotion(replacement, 59f);
                ReplicaIn(pair.C, delegate { pair.C.ApplyProjectileVisual(pair.State); });
                Require(HasReplicaMotion(replacement, 59f), "Replacement motion was restored every frame.");
            });
            Case("replica-motion-waterline-survives-wrap", delegate {
                ReplicaPair pair = new ReplicaPair();
                pair.H.projectileSequence = uint.MaxValue; pair.State.sequence = uint.MaxValue - 1;
                pair.original.reflected = delegate { SetReplicaMotion(pair.original, 31f); };
                pair.Reflect(); pair.Publish(); pair.Deliver();
                SetReplicaMotion(pair.original, 61f);
                ReplicaIn(pair.H, delegate { pair.H.TickProjectileSync(0.05f); });
                pair.World(pair.H.worldSnapshots[pair.H.worldSnapshots.Count - 1]);
                SetReplicaMotion(pair.Replica, 61f);
                Require(pair.Apply() && pair.State.sequence == 0 && HasReplicaMotion(pair.Replica, 61f),
                    "A uint wrap made an older reflection overwrite newer motion.");
            });
            Case("replica-motion-newer-world-still-restores-component-state", delegate {
                ReplicaPair pair = new ReplicaPair(true, true);
                pair.original.reflected = delegate {
                    SetReplicaMotion(pair.original, 31f);
                    pair.original.agunimComponents[0].TestPlayerReflects = 2;
                    pair.original.spriteAnimator.OverrideTimeScale = 2.25f;
                };
                pair.Reflect(); pair.Publish(); pair.Deliver();
                SetReplicaMotion(pair.original, 43f);
                ReplicaIn(pair.H, delegate { pair.H.TickProjectileSync(0.05f); });
                pair.World(pair.H.worldSnapshots[pair.H.worldSnapshots.Count - 1]);
                SetReplicaMotion(pair.Replica, 43f);
                Require(pair.Apply() && HasReplicaMotion(pair.Replica, 43f)
                    && !pair.State.reflectionMotionRestored && pair.C.reflectionReplicaMotionSkipped == 1
                    && pair.State.reflectionComponentsRestored
                    && pair.Replica.agunimComponents[0].TestPlayerReflects == 2
                    && pair.Replica.spriteAnimator.OverrideTimeScale == 2.25f,
                    "A newer world sample either rolled back motion or discarded independent component state.");
            });
            Case("replica-motion-does-not-hide-component-rejection", delegate {
                ReplicaPair pair = new ReplicaPair(true, true);
                pair.Replica.agunimComponents[0].SpeedIncreases[0]++;
                pair.original.reflected = delegate { SetReplicaMotion(pair.original, 31f); };
                pair.Complete(); pair.Tick(0); pair.Tick(0);
                Require(HasReplicaMotion(pair.Replica, 31f) && pair.State.reflectionMotionRestored
                    && pair.C.reflectionReplicaMotionRestored == 1 && !pair.State.reflectionComponentsRestored
                    && pair.C.reflectionReplicaComponentsRejected == 1 && pair.C.log.Count == 1
                    && pair.Replica.agunimComponents[0].TestPlayerReflects == 0,
                    "Motion restore hid or repeatedly applied a rejected component configuration.");
            });
        }

        private static void RunReflectionReplicaTests()
        {
            Case("replica-completed-host-result-before-stale-world", delegate {
                ReplicaPair pair = new ReplicaPair();
                pair.Reflect(); pair.Publish(); pair.Deliver();
                Require(pair.C.reflectionSnapshotsApplied == 0 && pair.sender.OutboxCount == 0
                    && pair.receiver.InboxCount == 1, "Storage ACK executed gameplay.");
                ProjectileReflectionReplicaState snapshot = pair.Peek();
                Require(snapshot.Lease.Version == 2 && snapshot.WorldSequence == 1, "Wrong completed lease or waterline.");
                Require(pair.Apply(), "Known replica was retained.");
                Vector3 committedPosition = pair.State.position;
                pair.World(pair.birth); pair.Tick(0.1f);
                Require(pair.Replica.baseData.damage == 90 && pair.Replica.damageTypes == CoreDamageTypes.Poison
                    && !pair.Replica.collidesWithPlayer && pair.Replica.sprite.spriteId == 3
                    && pair.Replica.sprite.scale.x == 2 && pair.State.velocity.x == -25
                    && pair.State.sequence == 1 && pair.C.reflectionSnapshotsApplied == 1,
                    "A stale world sample overwrote the committed reflection.");
                float x, y, z;
                Require(pair.State.motion.Count == 1
                    && pair.State.motion.TrySample(Time.unscaledTime + 0.5f, out x, out y, out z)
                    && x == committedPosition.x && y == committedPosition.y && z == committedPosition.z,
                    "A stale world sample changed the committed position history.");
                Require(pair.Replica.specRigidbody.Velocity.sqrMagnitude == 0
                    && pair.Replica.transform.position.x == committedPosition.x
                    && pair.Replica.transform.position.y == committedPosition.y,
                    "A replica without a newer position sample kept free-flying.");
            });
            Case("replica-newer-world-sample-is-not-rolled-back", delegate {
                ReplicaPair pair = new ReplicaPair(); pair.Reflect(); pair.Publish(); pair.Deliver();
                pair.original.baseData.damage = 120; pair.original.specRigidbody.Velocity = new Vector2(-40, 0);
                pair.original.transform.position = new Vector3(7, 3, -1);
                ReplicaIn(pair.H, delegate { pair.H.TickProjectileSync(0.05f); });
                pair.World(pair.H.worldSnapshots[pair.H.worldSnapshots.Count - 1]);
                Require(pair.Apply(), "Known newer replica was retained."); pair.Tick(0);
                Require(pair.State.sequence == 2 && pair.State.damage == 120 && pair.State.velocity.x == -40
                    && pair.State.position.x == 7 && pair.Replica.baseData.damage == 120
                    && pair.State.reflection.Lease.Version == 2, "Older result rolled back a newer world sample.");
            });
            Case("replica-host-cache-is-refreshed-before-next-broadcast", delegate {
                ReplicaPair pair = new ReplicaPair(); pair.Reflect();
                ReplicaIn(pair.H, delegate {
                    // #248 F13 (a2)：产品 #246 把源采样时刻作为第 4 参传入分包。
                    pair.H.BroadcastProjectileChunk(
                        new List<NetworkProjectile> { pair.H.hostProjectiles[pair.id] }, 0, 1, 0u);
                });
                pair.World(pair.H.worldSnapshots[1]);
                Require(pair.State.sequence == 2 && pair.State.damage == 90 && pair.State.velocity.x == -25
                    && (pair.State.flags & 2) == 0, "A new packet sequence carried cached pre-reflection state.");
            });
            Case("replica-publication-waits-for-parent-postprocessing", delegate {
                ReplicaPair pair = new ReplicaPair();
                ReplicaIn(pair.H, delegate {
                    CallWith(1, delegate {
                        Reflect(pair.original, pair.player);
                        pair.Publish();
                        Require(pair.sender.OutboxCount == 0, "Published before the parent caller returned.");
                        pair.original.baseData.damage += 11;
                    });
                });
                pair.Publish(); pair.Deliver(); Require(pair.Apply(), "Finished parent result was retained.");
                Require(pair.Replica.baseData.damage == 101 && pair.original.calls == 1,
                    "Parent postprocessing was absent or replayed.");
            });
            Case("replica-parent-failure-does-not-publish", delegate {
                ReplicaPair pair = new ReplicaPair();
                try {
                    ReplicaIn(pair.H, delegate { CallWith(0, delegate {
                        Reflect(pair.original, pair.player); throw new InvalidOperationException("replica-parent-failure");
                    }); });
                } catch (InvalidOperationException) { }
                pair.Publish();
                Require(pair.sender.OutboxCount == 0 && pair.H.NativeReflectionQuarantined(pair.original),
                    "An indeterminate caller emitted an executable-looking result.");
            });
            Case("replica-publication-retries-after-full-window", delegate {
                ReplicaPair pair = new ReplicaPair(); pair.Reflect(); pair.Publish(); pair.Deliver();
                ProjectileReflectionMessage old = ProjectileReflectionMessageCodec.CreateSnapshot(pair.Peek());
                Require(pair.Apply(), "Initial snapshot was retained.");
                ulong sequence;
                for (int i = 0; i < 16; i++) Require(pair.sender.TryEnqueue(old, out sequence), "Could not fill window.");
                pair.Reflect(); pair.Publish();
                Require(pair.versions[pair.id] == 2 && pair.sender.OutboxCount == 16, "Full window marked unsent version.");
                pair.Deliver();
                Require(pair.sender.OutboxCount == 0 && pair.receiver.InboxCount == 16, "Storage ACK did not release the window.");
                pair.Publish();
                Require(pair.versions[pair.id] == 3 && pair.sender.OutboxCount == 1, "Pending version was dropped.");
                for (int i = 0; i < 16; i++) Require(pair.Apply(), "Old snapshot could not leave the inbox.");
                pair.Deliver(); Require(pair.Apply(), "Retried snapshot did not arrive.");
                Require(pair.State.reflection.Lease.Version == 3 && pair.original.calls == 2 && pair.Replica.calls == 0,
                    "Retry changed execution count or lost the latest lease.");
            });
            Case("replica-late-peer-gets-current-result-only", delegate {
                ReplicaPair pair = new ReplicaPair(); pair.Reflect(); pair.Reflect();
                pair.Publish(); pair.Publish(); pair.Deliver();
                Require(pair.Peek().Lease.Version == 3 && pair.receiver.InboxCount == 1
                    && pair.H.reflectionSnapshotsPublished == 1, "Peer publication repeated or exported an old lease.");
            });
            Case("replica-publication-is-per-peer-and-cleans-retired-id", delegate {
                ReplicaPair pair = new ReplicaPair(); pair.Reflect(); pair.Publish();
                Dictionary<uint, ulong> other = new Dictionary<uint, ulong>();
                ProjectileReflectionDeliveryRoute route = new ProjectileReflectionDeliveryRoute(pair.route.WireSession,
                    pair.route.Branch, pair.route.AuthorityIncarnation, pair.route.Floor, Guid.NewGuid(),
                    pair.route.Local, new ProjectileReflectionParticipant(2, Guid.NewGuid(), 29));
                ProjectileReflectionMessageDelivery peer = new ProjectileReflectionMessageDelivery(route);
                ReplicaIn(pair.H, delegate { pair.H.PublishProjectileReflectionSnapshots(peer, other); });
                Require(peer.OutboxCount == 1 && other[pair.id] == 2, "Another replica missed the completed result.");
                ReplicaIn(pair.H, delegate { pair.H.RemoveHostProjectile(pair.id); }); pair.Publish();
                Require(!pair.versions.ContainsKey(pair.id), "Retired ids accumulated in the peer publication table.");
            });
            Case("replica-metadata-arrival-retains-bounded-inbox", delegate {
                ReplicaPair pair = new ReplicaPair(false); pair.Reflect(); pair.Publish(); pair.Deliver();
                Require(!pair.Apply() && pair.receiver.InboxCount == 1 && pair.C.pendingProjectiles.Count == 0,
                    "Unknown resource metadata was consumed or separately cached.");
                pair.World(pair.birth);
                Require(pair.Apply() && pair.receiver.InboxCount == 0 && pair.Replica.baseData.damage == 90,
                    "Metadata arrival did not release the retained result.");
            });
            Case("replica-pending-materialization-retains-result", delegate {
                ReplicaPair pair = new ReplicaPair(false, true);
                pair.C.replicaMaterializationReady = false; pair.World(pair.birth);
                pair.original.reflected = delegate { pair.original.agunimComponents[0].TestPlayerReflects = 2;
                    pair.original.spriteAnimator.OverrideTimeScale = 2.25f; };
                pair.Reflect(); pair.Publish(); pair.Deliver(); Require(pair.Apply(), "Pending metadata was not accepted.");
                Require(pair.C.pendingProjectiles[pair.id].reflection != null
                    && pair.C.reflectionReplicaComponentsRestored == 0, "Pending state used a missing native object.");
                pair.C.replicaMaterializationReady = true; pair.Tick(0);
                Require(pair.Replica.agunimComponents[0].TestPlayerReflects == 2
                    && pair.Replica.spriteAnimator.OverrideTimeScale == 2.25f
                    && pair.C.reflectionReplicaComponentsRestored == 1, "Materialization lost pending component state.");
            });
            Case("replica-removal-before-result-does-not-resurrect", delegate {
                ReplicaPair pair = new ReplicaPair(); pair.Reflect(); pair.Publish(); pair.Deliver();
                ReplicaIn(pair.H, delegate { pair.H.RemoveHostProjectile(pair.id); });
                ReplicaIn(pair.C, delegate { pair.C.HandleProjectileRemove(pair.H.removedPackets[0]); });
                Require(pair.Apply(), "Tombstoned result held the inbox.");
                pair.World(pair.birth);
                Require(pair.C.remoteProjectiles.Count == 0 && pair.C.pendingProjectiles.Count == 0
                    && pair.C.reflectionSnapshotsApplied == 0, "Late state resurrected a removed projectile.");
            });
            Case("replica-duplicate-conflict-and-stale-lease", delegate {
                ReplicaPair pair = new ReplicaPair(); pair.Complete();
                ProjectileReflectionReplicaState current = pair.State.reflection;
                ReplicaIn(pair.C, delegate {
                    pair.C.ApplyProjectileReflectionSnapshot(current, pair.receiver.Route);
                    pair.C.ApplyProjectileReflectionSnapshot(ChangeReplicaState(current, 2, 1, 1), pair.receiver.Route);
                    pair.C.ApplyProjectileReflectionSnapshot(ChangeReplicaState(current, 1, 1, 1), pair.receiver.Route);
                });
                Require(pair.C.reflectionSnapshotsApplied == 1 && pair.C.reflectionSnapshotsRejected == 2
                    && pair.C.reflectionReplicaComponentsRestored == 1 && pair.Replica.baseData.damage == 90,
                    "Duplicate, conflict or old lease changed the accepted result.");
            });
            Case("replica-wrong-route-binding-and-authority", delegate {
                ReplicaPair pair = new ReplicaPair(); pair.Reflect(); pair.Publish(); pair.Deliver();
                ProjectileReflectionReplicaState snapshot = pair.Peek();
                ProjectileReflectionDeliveryRoute right = pair.receiver.Route;
                ProjectileReflectionDeliveryRoute wrong = new ProjectileReflectionDeliveryRoute(right.WireSession,
                    right.Branch, right.AuthorityIncarnation, right.Floor, right.Stream, right.Local,
                    new ProjectileReflectionParticipant(2, Guid.NewGuid(), 29));
                ReplicaIn(pair.C, delegate {
                    pair.C.ApplyProjectileReflectionSnapshot(snapshot, wrong);
                    pair.C.binding++;
                    pair.C.ApplyProjectileReflectionSnapshot(snapshot, right);
                    pair.C.binding--; pair.C.myFloor++;
                    pair.C.ApplyProjectileReflectionSnapshot(snapshot, right);
                });
                Require(pair.C.reflectionSnapshotsRejected == 3 && pair.State.reflection == null,
                    "A mismatched authenticated scope modified a replica.");
            });
            Case("replica-sequence-waterline-survives-wrap", delegate {
                ReplicaPair pair = new ReplicaPair(); pair.H.projectileSequence = uint.MaxValue - 1;
                pair.State.sequence = uint.MaxValue - 2;
                pair.Reflect(); pair.Publish(); pair.Deliver(); Require(pair.Apply(), "Wrapped result rejected.");
                Require(pair.State.sequence == uint.MaxValue - 1, "Waterline was not retained.");
                pair.H.projectileSequence = uint.MaxValue;
                pair.original.baseData.damage = 125;
                ReplicaIn(pair.H, delegate { pair.H.TickProjectileSync(0.05f); });
                pair.World(pair.H.worldSnapshots[pair.H.worldSnapshots.Count - 1]);
                Require(pair.State.sequence == 0 && pair.State.damage == 125, "Valid wrapped world sample was rejected.");
            });
            Case("replica-flip-bits-are-not-invented-by-observation", delegate {
                ReplicaPair pair = new ReplicaPair(); pair.State.flags |= 12; pair.Complete();
                Require(pair.Replica.sprite.FlipX && pair.Replica.sprite.FlipY && (pair.State.flags & 12) == 12,
                    "An observation without flip state erased world flip bits.");
            });
            Case("replica-agunim-scalars-do-not-grant-simulation", delegate {
                ReplicaPair pair = new ReplicaPair(true, true);
                GameActor oldOwner = pair.Replica.Owner; SpeculativeRigidbody oldShooter = pair.Replica.Shooter;
                pair.original.reflected = delegate { pair.original.agunimComponents[0].TestPlayerReflects = 2;
                    pair.original.spriteAnimator.OverrideTimeScale = 2.25f; };
                pair.Complete();
                ReplicaIn(pair.C, delegate { pair.Replica.Update(); pair.C.ApplyProjectileVisual(pair.State); });
                Require(pair.Replica.agunimComponents[0].TestPlayerReflects == 2
                    && pair.Replica.spriteAnimator.OverrideTimeScale == 2.25f
                    && pair.Replica.enabled && pair.Replica.specRigidbody.enabled && pair.Replica.updates == 0
                    && pair.Replica.calls == 0 && pair.Replica.agunimComponents[0].lifecycleCalls == 0
                    && ReferenceEquals(pair.Replica.Owner, oldOwner) && ReferenceEquals(pair.Replica.Shooter, oldShooter)
                    && pair.C.remoteProjectileIds.ContainsKey(pair.Replica)
                    && pair.C.reflectionReplicaComponentsRestored == 1, "Scalar restore executed or authorized native gameplay.");
            });
            Case("replica-component-mismatch-is-visible-and-not-retried-per-frame", delegate {
                ReplicaPair pair = new ReplicaPair(true, true);
                pair.Replica.agunimComponents[0].SpeedIncreases[0]++;
                pair.Complete(); pair.Tick(0); pair.Tick(0);
                Require(!pair.State.reflectionComponentsRestored && pair.C.reflectionReplicaComponentsRejected == 1
                    && pair.C.log.Count == 1 && pair.Replica.agunimComponents[0].TestPlayerReflects == 0
                    && pair.Replica.enabled && pair.Replica.specRigidbody.enabled,
                    "Rejected configuration was hidden, retried every frame or left the replica stopped.");
            });
            Case("replica-already-disabled-object-is-not-awakened", delegate {
                ReplicaPair pair = new ReplicaPair(true, true);
                pair.Replica.enabled = false; pair.Replica.specRigidbody.enabled = false; pair.Complete();
                Require(!pair.Replica.enabled && !pair.Replica.specRigidbody.enabled
                    && pair.State.reflectionComponentsRestored, "Scalar restore awakened a disabled replica.");
            });
            Case("replica-rebound-object-gets-component-state-once", delegate {
                ReplicaPair pair = new ReplicaPair(true, true); pair.Complete();
                Projectile old = pair.Replica, replacement = AgunimShot(0, -1f);
                pair.C.remoteProjectileIds.Remove(old);
                pair.State.projectile = replacement; pair.C.remoteProjectileIds[replacement] = pair.id;
                ReplicaIn(pair.C, delegate { pair.C.ApplyProjectileVisual(pair.State); pair.C.ApplyProjectileVisual(pair.State); });
                Require(ReferenceEquals(pair.State.reflectionAppliedTo, replacement)
                    && pair.C.reflectionReplicaComponentsRestored == 2, "Replacement object lost or repeatedly restored state.");
            });
            RunReflectionReplicaMotionTests();
        }
    }
}
#endif
