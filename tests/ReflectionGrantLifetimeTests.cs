using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static EtgMultiplayerPlugin Instance;
        private bool IsClient = true, hosting, sessionStarted = true, visualOnlyReplicas;
        private uint sessionEpoch = 1, binding = 7, projectileSequence;
        private int myFloor = 1, hostFloorCounter = 1;
        private byte mySlot = 1;
        private Guid wireSessionId = Guid.NewGuid(), branch = Guid.NewGuid(), incarnation = Guid.NewGuid();
        private sealed class EnemyState { public AIActor actor; public int floor; }
        private sealed class NetworkProjectile
        {
            public Projectile projectile, reflectionLeaseProjectile;
            public uint id;
            public uint birthGroupKey;
            public float createdAt;
            public bool reflectionLeaseRetired;
            public ProjectileReflectionLeaseLookup reflectionLease;
            public ProjectileReflectionMessageDelivery reflectionLeaseChannel;
        }
        private sealed class ReflectionTransportPeer
        {
            public PeerHandle handle;
            public bool ready = true;
            public ProjectileReflectionMessageDelivery delivery;
        }
        private sealed class ShadowPeerRig { public PlayerController pc; }
        private sealed class Peer { public Guid incarnationId; public uint originBinding; public int loadedFloor; public bool hasPos; public Vector2 netPos; }
        private readonly Dictionary<int, ShadowPeerRig> shadowPeers = new Dictionary<int, ShadowPeerRig>();
        private Peer FindPeerBySlot(int slot) { return null; }
        private static void SyncShadowBodyPosition(PlayerController pc, Vector3 pos) { }
        internal static void ShadowProjectileOwnerSet(Projectile projectile, GameActor owner) { }
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly Dictionary<uint, NetworkProjectile> hostProjectiles = new Dictionary<uint, NetworkProjectile>();
        private readonly Dictionary<Projectile, uint> hostProjectileIds = new Dictionary<Projectile, uint>();
        private readonly Dictionary<uint, NetworkProjectile> remoteProjectiles = new Dictionary<uint, NetworkProjectile>();
        private readonly Dictionary<uint, NetworkProjectile> pendingProjectiles = new Dictionary<uint, NetworkProjectile>();
        private readonly Dictionary<uint, NetworkProjectile> preparedProjectiles = new Dictionary<uint, NetworkProjectile>();
        private readonly Dictionary<Projectile, uint> preparedProjectileIds = new Dictionary<Projectile, uint>();
        private readonly Dictionary<Projectile, uint> remoteProjectileIds = new Dictionary<Projectile, uint>();
        private readonly HashSet<uint> removedProjectileIds = new HashSet<uint>();
        private readonly Dictionary<PeerHandle, ReflectionTransportPeer> reflectionTransportPeers = new Dictionary<PeerHandle, ReflectionTransportPeer>();
        private readonly Dictionary<uint, ProjectileReflectionHandoff> authorities = new Dictionary<uint, ProjectileReflectionHandoff>();
        private readonly List<string> messages = new List<string>();
        private struct PooledCollisionIgnoreEntry
        {
            public PixelCollider singleCollider;
            public int singleDelta;
            public List<KeyValuePair<PixelCollider, int>> extraDeltas;
        }
        private readonly Dictionary<Projectile, List<MonoBehaviour>> pooledDisabledComponents = new Dictionary<Projectile, List<MonoBehaviour>>();
        private readonly Dictionary<Projectile, PooledCollisionIgnoreEntry> pooledCollisionIgnoreDeltas = new Dictionary<Projectile, PooledCollisionIgnoreEntry>();
        private readonly List<Rigidbody2D> scratchProjectileRigidbodies = new List<Rigidbody2D>();
        private ReflectionTransportPeer peer;
        private int projectileUnknownRemovals;
        private readonly BirthLedger birthGroupLedger = new BirthLedger();
        private sealed class BirthLedger
        {
            public void NoteReleased(uint group, uint id, float now) { throw new InvalidOperationException("Unrelated birth branch."); }
            public void NoteCommitTombstoned(uint group, uint id, float now) { throw new InvalidOperationException("Unrelated prepared branch."); }
        }
        private void ReplayPreparedRemoteProjectileTerminal(uint id, NetworkProjectile state, byte effects) { throw new InvalidOperationException("Unrelated terminal branch."); }
        private void AbandonPreparedProjectile(NetworkProjectile state, bool terminal) { throw new InvalidOperationException("Unrelated prepared branch."); }
        private void PerfDangerTerminal(double milliseconds) { }
        private uint LocalOriginBinding() { return binding; }
        private Guid EnsureLocalIncarnation() { return incarnation; }
        private Guid CurrentBranchId() { return branch; }
        private bool ReflectionTransportPeerCurrent(ReflectionTransportPeer candidate) { return ReferenceEquals(candidate, peer); }
        private bool NativeReflectionQuarantined(Projectile projectile) { return false; }
        private void LogBoth(string message) { messages.Add(message); }
        private bool TryFindEnemyActor(AIActor actor, out int id)
        {
            foreach (KeyValuePair<int, EnemyState> entry in enemyStates)
                if (ReferenceEquals(entry.Value.actor, actor)) { id = entry.Key; return true; }
            id = 0; return false;
        }
        private void CaptureEnemyProjectile(Projectile projectile) { throw new InvalidOperationException("Host boundary."); }
        private HostProjectileReflection EnsureHostProjectileReflection(Projectile projectile) { throw new InvalidOperationException("Host boundary."); }
        private bool HostReflectionCurrent(HostProjectileReflection entry) { throw new InvalidOperationException("Host boundary."); }
        private void SuspendNativeReflection(HostProjectileReflection entry) { throw new InvalidOperationException("Host boundary."); }
        private void ResumeNativeReflection(HostProjectileReflection entry) { throw new InvalidOperationException("Host boundary."); }
        private NativeReflectionSnapshot CaptureNativeReflection(HostProjectileReflection entry) { throw new InvalidOperationException("Host boundary."); }
        private void QuarantineNativeReflection(HostProjectileReflection entry) { throw new InvalidOperationException("Host boundary."); }
        private void ReadHostProjectile(NetworkProjectile state) { throw new InvalidOperationException("Host boundary."); }
        private void StopRemoteProjectilePresentation(Projectile projectile, bool terminal, byte effects) { }
        private void ReturnClientNetworkProjectile(NetworkProjectile state) { }
        private void NoteProjectileReflectionLeaseDemand(uint id, Projectile projectile) { throw new InvalidOperationException("Unexpected lease discovery boundary."); }
        private void RetireMineFlayerTrail(uint id) { }
        private void ForgetMeduziProjectileVisual(uint id) { }
        private sealed class Assertion : Exception { public Assertion(string message) : base(message) { } }
        private static int checks, failures, errors;
        private static void Require(bool condition, string message) { if (!condition) throw new Assertion(message); }
        private static void Case(string name, Action body)
        {
            checks++;
            try { body(); Console.WriteLine("PASS " + name); }
            catch (Assertion error) { failures++; Console.WriteLine("FAIL " + name + " | " + error.Message); }
            catch (Exception error) { errors++; Console.WriteLine("ERROR " + name + " | " + error); }
        }
        private static EtgMultiplayerPlugin Client()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin(); Instance = plugin;
            GameManager.Instance = new GameManager { PrimaryPlayer = new PlayerController() };
            ProjectileReflectionParticipant local = new ProjectileReflectionParticipant(1, plugin.incarnation, plugin.binding);
            ProjectileReflectionParticipant host = new ProjectileReflectionParticipant(0, Guid.NewGuid(), 9);
            ProjectileReflectionDeliveryRoute route = new ProjectileReflectionDeliveryRoute(plugin.wireSessionId,
                plugin.branch, host.Incarnation, 1, Guid.NewGuid(), local, host);
            plugin.peer = new ReflectionTransportPeer { handle = new PeerHandle { id = 1 }, delivery = new ProjectileReflectionMessageDelivery(route) };
            plugin.reflectionTransportPeers.Add(plugin.peer.handle, plugin.peer); return plugin;
        }
        private Projectile Bind(uint id, Projectile projectile = null)
        {
            AIActor enemy = new AIActor(); enemyStates.Add((int)id, new EnemyState { actor = enemy, floor = 1 });
            if (projectile == null) projectile = new Projectile();
            projectile.gameObject.activeInHierarchy = true;
            projectile.Owner = enemy; projectile.Shooter = enemy.specRigidbody; projectile.baseData.damage = id * 10;
            projectile.LastReflectedSlashId = 0; projectile.specRigidbody.projectile = projectile;
            ProjectileReflectionLease lease = new ProjectileReflectionLease(wireSessionId, branch, peer.delivery.Route.AuthorityIncarnation, 1, id, 1);
            remoteProjectiles.Add(id, new NetworkProjectile { id = id, projectile = projectile,
                reflectionLeaseProjectile = projectile, reflectionLeaseChannel = peer.delivery,
                reflectionLease = new ProjectileReflectionLeaseLookup(id, 1, ProjectileReflectionLeaseStatus.Available, lease, peer.delivery.Route.Remote) });
            remoteProjectileIds[projectile] = id; authorities.Add(id, new ProjectileReflectionHandoff(lease, peer.delivery.Route.Remote));
            return projectile;
        }
        private ClientReflectionPending Pending(uint id) { return clientReflectionPending.First(pending => pending.id == id); }
        private ProjectileReflectionMessage Grant(ClientReflectionPending pending)
        {
            NativeReflectionSnapshot stopped = CaptureNativeReflectionFrame(pending.projectile, true, pending.request.ExpectedLease);
            ProjectileReflectionHandoff authority = authorities[pending.id];
            if (stopped == null || authority.Receive(pending.request, peer.delivery.Route.Local, Time.unscaledTime, true).Outcome != ReceiveOutcome.AcceptedInOrder)
                throw new InvalidOperationException("Authority request setup failed.");
            ProjectileReflectionGrant grant;
            if (!authority.ConfirmReleased(pending.request, peer.delivery.Route.Remote, stopped.hash, out grant)) throw new InvalidOperationException("Authority release failed.");
            return ProjectileReflectionMessageCodec.Create(ProjectileReflectionMessageKind.Grant, pending.request, grant.PreviousHolder,
                grant.ReleasedStateHash, 0u, TxnState.Unknown, pending.invocation, stopped.encoded);
        }
        private void RetireWorld(uint id)
        {
            DestroyRemoteProjectile(id, true);
        }
        private static Gun Sword() { return new Gun { m_owner = GameManager.Instance.PrimaryPlayer }; }
        private static void Unchanged(Projectile projectile, GameActor owner, int calls, string message)
        { Require(ReferenceEquals(projectile.Owner, owner) && projectile.baseData.damage == 20 && projectile.calls == calls && projectile.LastReflectedSlashId == 0, message); }
        public static int Run()
        {
            Harmony harmony = new Harmony("etgm.reflection-grant-lifetime.1335");
            MethodInfo reflect = AccessTools.DeclaredMethod(typeof(PassiveReflectItem), "ReflectBullet");
            harmony.Patch(reflect, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ProjectileReflectionPrefix") { priority = Priority.Last },
                finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ProjectileReflectionFinalizer") { priority = Priority.First });
            harmony.Patch(reflect, finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ProjectileReflectionTailFinalizer") { priority = Priority.Last });
            Client().InstallProjectileReflectionCallerHooks(harmony);
            try
            {
                Case("normal-grant", delegate {
                    EtgMultiplayerPlugin plugin = Client(); Projectile projectile = plugin.Bind(1);
                    Sword().Slash(51, projectile); ProjectileReflectionMessage grant = plugin.Grant(plugin.Pending(1));
                    Require(plugin.HandleProjectileReflectionGrant(plugin.peer, grant) && projectile.calls == 1
                        && projectile.LastReflectedSlashId == 51 && plugin.Pending(1).applied.State == TxnState.Executed, "Current grant failed.");
                    plugin.HandleProjectileReflectionGrant(plugin.peer, grant); Require(projectile.calls == 1, "Duplicate grant executed.");
                });
                Case("same-id-keeps-pending-request", delegate {
                    EtgMultiplayerPlugin plugin = Client(); Projectile projectile = plugin.Bind(1); Sword().Slash(51, projectile);
                    ClientReflectionPending pending = plugin.Pending(1); ProjectileReflectionRequest request = pending.request;
                    plugin.ForgetReusedProjectileIdentity(projectile, 1);
                    Require(ReferenceEquals(plugin.Pending(1).request, request) && pending.nextRequest == 1,
                        "Same id rebind reset request numbering.");
                    plugin.HandleProjectileReflectionGrant(plugin.peer, plugin.Grant(pending));
                    Require(projectile.calls == 1, "Same id rebind lost normal grant.");
                });
                Case("same-id-next-request-keeps-sequence", delegate {
                    EtgMultiplayerPlugin plugin = Client(); Projectile projectile = plugin.Bind(1); Sword().Slash(51, projectile);
                    plugin.HandleProjectileReflectionGrant(plugin.peer, plugin.Grant(plugin.Pending(1)));
                    ClientReflectionPending tracker = plugin.Pending(1); ProjectileReflectionMessage report = tracker.applied;
                    ProjectileReflectionHandoff authority = plugin.authorities[1];
                    Require(authority.ReportApplied(tracker.grant, plugin.peer.delivery.Route.Local, report.ResultHash)
                        && authority.ResumeAuthority(tracker.grant, plugin.peer.delivery.Route.Local), "Normal report setup failed.");
                    ProjectileReflectionMessage result = ProjectileReflectionMessageCodec.Create(ProjectileReflectionMessageKind.Result,
                        report.Request, report.PreviousHolder, report.ReleasedStateHash, report.ResultHash, report.State, report.Invocation, report.StateBytes);
                    Require(plugin.HandleProjectileReflectionResult(plugin.peer, result), "Normal confirmation rejected.");
                    plugin.remoteProjectiles[1].reflectionLease = new ProjectileReflectionLeaseLookup(1, 2,
                        ProjectileReflectionLeaseStatus.Available, authority.CurrentLease, authority.Holder);
                    plugin.ForgetReusedProjectileIdentity(projectile, 1); Sword().Slash(52, projectile);
                    Require(plugin.Pending(1).request.DeliverySequence == 2 && plugin.Pending(1).nextRequest == 2,
                        "Same id next reflection reset delivery sequence.");
                    plugin.HandleProjectileReflectionGrant(plugin.peer, plugin.Grant(plugin.Pending(1)));
                    Require(projectile.calls == 2 && projectile.LastReflectedSlashId == 52, "Same id second grant failed.");
                });
                Case("restore-rebound-without-retirement", delegate {
                    EtgMultiplayerPlugin plugin = Client(); Projectile projectile = plugin.Bind(1); Sword().Slash(51, projectile);
                    ClientReflectionPending pending = plugin.Pending(1); ProjectileReflectionMessage grant = plugin.Grant(pending);
                    plugin.remoteProjectileIds.Remove(projectile); plugin.remoteProjectiles.Remove(1); plugin.Bind(2, projectile);
                    GameActor owner = projectile.Owner;
                    Require(!plugin.RestoreGrantedClientReflection(pending, grant.Grant(), grant.StateBytes), "Rebound projection restored stale pre-state.");
                    Unchanged(projectile, owner, 0, "Rebound projection was mutated.");
                });
                Case("remove-pool-reuse-old-grant", delegate {
                    EtgMultiplayerPlugin plugin = Client(); Projectile projectile = plugin.Bind(1); Sword().Slash(51, projectile);
                    ClientReflectionPending pending = plugin.Pending(1); ProjectileReflectionMessage grant = plugin.Grant(pending);
                    plugin.RetireWorld(1); plugin.ForgetReusedProjectileIdentity(projectile, 2); plugin.Bind(2, projectile);
                    GameActor owner = projectile.Owner; plugin.HandleProjectileReflectionGrant(plugin.peer, grant);
                    Unchanged(projectile, owner, 0, "Old grant mutated reused projectile.");
                    Require(pending.projectile == null && pending.deferred == null && !pending.endpoint.CanSimulate, "Retirement retained execution references.");
                });
                Case("reuse-with-live-old-mapping", delegate {
                    EtgMultiplayerPlugin plugin = Client(); Projectile projectile = plugin.Bind(1); Sword().Slash(51, projectile);
                    ProjectileReflectionMessage grant = plugin.Grant(plugin.Pending(1)); plugin.ForgetReusedProjectileIdentity(projectile, 2);
                    plugin.Bind(2, projectile); GameActor owner = projectile.Owner; plugin.HandleProjectileReflectionGrant(plugin.peer, grant);
                    Unchanged(projectile, owner, 0, "Reborrow did not retire stale grant.");
                });
                Case("new-id-request-and-duplicate", delegate {
                    EtgMultiplayerPlugin plugin = Client(); Projectile projectile = plugin.Bind(1); Sword().Slash(51, projectile);
                    ProjectileReflectionMessage oldGrant = plugin.Grant(plugin.Pending(1)); plugin.RetireWorld(1); plugin.Bind(2, projectile);
                    Gun sword = Sword(); sword.Slash(52, projectile); sword.Slash(53, projectile);
                    Require(plugin.clientReflectionForwarded == 2 && plugin.Pending(2).request.DeliverySequence == 1, "New id request remained blocked.");
                    ProjectileReflectionMessage newGrant = plugin.Grant(plugin.Pending(2));
                    plugin.HandleProjectileReflectionGrant(plugin.peer, oldGrant); plugin.HandleProjectileReflectionGrant(plugin.peer, newGrant);
                    Require(projectile.calls == 1 && projectile.LastReflectedSlashId == 52, "New id grant did not execute once.");
                    plugin.HandleProjectileReflectionGrant(plugin.peer, newGrant); Require(projectile.calls == 1, "New id duplicate grant executed.");
                });
                Case("report-survives-retirement", delegate {
                    EtgMultiplayerPlugin plugin = Client(); Projectile projectile = plugin.Bind(1); Sword().Slash(51, projectile);
                    plugin.HandleProjectileReflectionGrant(plugin.peer, plugin.Grant(plugin.Pending(1)));
                    ClientReflectionPending tracker = plugin.Pending(1); ProjectileReflectionMessage report = tracker.applied;
                    plugin.RetireWorld(1); plugin.Bind(2, projectile); long sent = plugin.clientReflectionReported;
                    plugin.RetryClientReflectionReports(plugin.peer, tracker.reportAt + ProjectileReflectionDeliveryChannel.RetrySeconds);
                    Require(ReferenceEquals(plugin.Pending(1).applied, report) && plugin.clientReflectionReported == sent + 1, "Retirement lost reliable report.");
                    Require(tracker.projectile == null && tracker.deferred == null && tracker.ownerActor == null, "Report tracker retains execution object.");
                    ProjectileReflectionMessage result = ProjectileReflectionMessageCodec.Create(ProjectileReflectionMessageKind.Result,
                        report.Request, report.PreviousHolder, report.ReleasedStateHash, report.ResultHash, report.State, report.Invocation, report.StateBytes);
                    Require(plugin.HandleProjectileReflectionResult(plugin.peer, result), "Retired report confirmation rejected.");
                });
                Case("executing-token-retired", delegate {
                    EtgMultiplayerPlugin plugin = Client(); Projectile projectile = plugin.Bind(1); Sword().Slash(51, projectile);
                    ClientReflectionPending pending = plugin.Pending(1); ProjectileReflectionMessage message = plugin.Grant(pending);
                    pending.grant = message.Grant(); pending.granted = pending.endpoint.TryBeginExecution(pending.grant);
                    plugin.clientReflectionReplaying = pending.deferred; plugin.RetireWorld(1); plugin.Bind(2, projectile);
                    ClientReflectionPending granted;
                    Require(!plugin.ClientReflectionGrantedExecution(projectile, out granted), "Retired endpoint granted new incarnation.");
                });
                Case("execution-retirement-keeps-final-report", delegate {
                    EtgMultiplayerPlugin plugin = Client(); Projectile projectile = plugin.Bind(1); Sword().Slash(51, projectile);
                    ClientReflectionPending pending = plugin.Pending(1); ProjectileReflectionMessage grant = plugin.Grant(pending);
                    projectile.reflected = delegate { plugin.RetireWorld(1); };
                    plugin.HandleProjectileReflectionGrant(plugin.peer, grant);
                    ClientReflectionPending report = plugin.Pending(1);
                    Require(report.applied != null && report.applied.State == TxnState.Indeterminate,
                        "Execution retirement lost final report.");
                    Require(report.projectile == null && report.deferred == null && report.ownerActor == null,
                        "Execution report retains retired object.");
                    long sent = plugin.clientReflectionReported;
                    plugin.RetryClientReflectionReports(plugin.peer, report.reportAt + ProjectileReflectionDeliveryChannel.RetrySeconds);
                    Require(plugin.clientReflectionReported == sent + 1, "Indeterminate report was not retried.");
                });
                Case("scope-clear-releases-pending", delegate {
                    EtgMultiplayerPlugin plugin = Client(); Projectile projectile = plugin.Bind(1); Sword().Slash(51, projectile);
                    ClientReflectionPending pending = plugin.Pending(1); plugin.ClearPooledProjectileState();
                    Require(plugin.clientReflectionPending.Count == 0 && !pending.endpoint.CanSimulate, "Scope clear retained pending execution.");
                });
                Case("failed-materialization-releases-pending", delegate {
                    EtgMultiplayerPlugin plugin = Client(); Projectile projectile = plugin.Bind(1); Sword().Slash(51, projectile);
                    ClientReflectionPending pending = plugin.Pending(1); plugin.ForgetPooledProjectileState(projectile);
                    Require(plugin.clientReflectionPending.Count == 0 && pending.projectile == null && pending.deferred == null,
                        "Failed materialization retained execution references.");
                });
            }
            finally
            {
                foreach (Type type in new[] { typeof(PassiveReflectItem), typeof(Gun), typeof(ActiveShieldItem),
                    typeof(ReflectShieldPlayerItem), typeof(KnifeShieldEffect), typeof(AgunimReflectProjectile), typeof(SilencerInstance) })
                    foreach (MethodInfo method in type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly))
                        harmony.Unpatch(method, HarmonyPatchType.Finalizer, harmony.Id);
                harmony.UnpatchSelf(); Instance = null;
            }
            Console.WriteLine("REFLECTION_GRANT_LIFETIME cases=" + checks + " failures=" + failures + " errors=" + errors);
            return errors > 0 ? 2 : failures > 0 ? 1 : 0;
        }
    }

    internal static class DrawSmoothing { internal static void Clear(Projectile projectile) { } }
}

public class MonoBehaviour { public bool enabled; }
public class Rigidbody2D { public bool simulated; }
public static class ReflectionGrantPoolBoundary
{
    public static bool Returned(GameObject gameObject) { gameObject.activeInHierarchy = false; return true; }
}
public static class ReflectionGrantLifetimeEntry { public static int Main() { return EtgMultiplayer.EtgMultiplayerPlugin.Run(); } }
