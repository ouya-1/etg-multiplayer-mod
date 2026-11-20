using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

public sealed class PixelCollider { }
public static class PhysicsEngine { public static bool SkipCollision; }
public sealed partial class PlayerController
{
    public readonly tk2dSpriteAnimator spriteAnimator = new tk2dSpriteAnimator { invulnerable = true };
    public void CustomPostProcessProjectile(Projectile projectile, float scalar)
    { CustomPostProcessCalls++; projectile.baseData.damage += scalar; }
}
public sealed class LifetimePool
{
    public int removals;
    public void Remove(Transform transform) { removals++; }
}
public static class SpawnManager
{
    private static readonly LifetimePool pool = new LifetimePool();
    public static LifetimePool PoolManager { get { return pool; } }
}
public partial class PassiveReflectItem
{
    public enum Condition { WhileDodgeRolling }
    public Condition condition;
    public PlayerController m_owner, m_player;
    public bool retargetReflectedBullet = true;
    public float minReflectedBulletSpeed = 2f;
    public int tails;
    public static readonly List<Projectile> InRange = new List<Projectile>();

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void OnPreCollision(SpeculativeRigidbody ownBody, PixelCollider ownCollider,
        SpeculativeRigidbody otherBody, PixelCollider otherCollider)
    {
        if (condition == Condition.WhileDodgeRolling && !m_player.spriteAnimator.QueryInvulnerabilityFrame()) return;
        ReflectBullet(otherBody.projectile, retargetReflectedBullet, m_owner, minReflectedBulletSpeed);
        tails++;
    }

    public void Contact(Projectile projectile)
    { OnPreCollision(null, null, projectile.specRigidbody, null); }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static int ReflectBulletsInRange(Vector2 center, float radius, bool retarget,
        GameActor owner, float minimumSpeed, float scale = 1f, float damage = 1f, bool postprocess = false)
    {
        int count = 0;
        for (int index = 0; index < InRange.Count; index++)
        {
            Projectile projectile = InRange[index];
            ReflectBullet(projectile, retarget, owner, minimumSpeed, scale, damage);
            count++;
            if (postprocess && owner is PlayerController)
            {
                SpawnManager.PoolManager.Remove(projectile.transform);
                ((PlayerController)owner).CustomPostProcessProjectile(projectile, 1f);
            }
        }
        return count;
    }
}
public sealed class ActiveShieldItem
{
    private void PreventBulletCollisions(SpeculativeRigidbody ownBody, PixelCollider ownCollider,
        SpeculativeRigidbody otherBody, PixelCollider otherCollider) { }
}
public sealed class ReflectShieldPlayerItem
{
    private void OnPreCollision(SpeculativeRigidbody ownBody, PixelCollider ownCollider,
        SpeculativeRigidbody otherBody, PixelCollider otherCollider) { }
}
public sealed class KnifeShieldEffect
{
    private void OnPreCollision(SpeculativeRigidbody ownBody, PixelCollider ownCollider,
        SpeculativeRigidbody otherBody, PixelCollider otherCollider) { }
}
public partial class AgunimReflectProjectile
{
    public GameActor reflector;
    public int contactBodies;
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void OnPreRigidbodyCollision(SpeculativeRigidbody ownBody, PixelCollider ownCollider,
        SpeculativeRigidbody otherBody, PixelCollider otherCollider)
    {
        contactBodies++;
        PassiveReflectItem.ReflectBullet(ownBody.projectile, true, reflector, 2f, 1f, 1f, 4f);
    }
    public void Contact(Projectile projectile)
    { OnPreRigidbodyCollision(projectile.specRigidbody, null, null, null); }
}
public sealed class Gun
{
    public GameActor m_owner;
    public int sharedWork;
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void HandleHeroSwordSlash(List<SpeculativeRigidbody> bodies, Vector2 origin, int slashId)
    {
        foreach (SpeculativeRigidbody body in bodies)
        {
            PassiveReflectItem.ReflectBullet(body.projectile, true, m_owner, 2f);
            body.projectile.LastReflectedSlashId = slashId;
        }
        sharedWork++;
    }
    public void Slash(int slashId, params Projectile[] projectiles)
    { HandleHeroSwordSlash(projectiles.Select(projectile => projectile.specRigidbody).ToList(), Vector2.zero, slashId); }
}
public static class SilencerInstance
{
    public static void DestroyBulletsInRange(Vector2 center, float radius, bool enemies, bool players,
        PlayerController user, bool reflect, float? previousRadius, bool useCallback, Action<Projectile> callback) { }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static EtgMultiplayerPlugin Instance;
        private bool IsClient = true, hosting, sessionStarted = true;
        private uint sessionEpoch = 1, binding = 7, projectileSequence;
        private int myFloor = 1, hostFloorCounter = 1;
        private byte mySlot = 1;
        private Guid wireSessionId = Guid.NewGuid(), branch = Guid.NewGuid(), incarnation = Guid.NewGuid();
        private sealed class EnemyState { public AIActor actor; public int floor; }
        private sealed class NetworkProjectile
        {
            public Projectile projectile, reflectionLeaseProjectile;
            public uint id;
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
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly Dictionary<uint, NetworkProjectile> hostProjectiles = new Dictionary<uint, NetworkProjectile>();
        private readonly Dictionary<Projectile, uint> hostProjectileIds = new Dictionary<Projectile, uint>();
        private readonly Dictionary<uint, NetworkProjectile> remoteProjectiles = new Dictionary<uint, NetworkProjectile>();
        private readonly Dictionary<Projectile, uint> remoteProjectileIds = new Dictionary<Projectile, uint>();
        private readonly HashSet<uint> removedProjectileIds = new HashSet<uint>();
        private readonly Dictionary<PeerHandle, ReflectionTransportPeer> reflectionTransportPeers =
            new Dictionary<PeerHandle, ReflectionTransportPeer>();
        private readonly Dictionary<uint, ProjectileReflectionHandoff> authorities =
            new Dictionary<uint, ProjectileReflectionHandoff>();
        private readonly List<string> messages = new List<string>();
        private ReflectionTransportPeer peer;
        private uint LocalOriginBinding() { return binding; }
        private Guid EnsureLocalIncarnation() { return incarnation; }
        private Guid CurrentBranchId() { return branch; }
        private bool ReflectionTransportPeerCurrent(ReflectionTransportPeer candidate)
        { return ReferenceEquals(candidate, peer); }
        private bool NativeReflectionQuarantined(Projectile projectile) { return false; }
        private void LogBoth(string message) { messages.Add(message); }
        private bool TryFindEnemyActor(AIActor actor, out int id)
        {
            foreach (KeyValuePair<int, EnemyState> entry in enemyStates)
                if (ReferenceEquals(entry.Value.actor, actor)) { id = entry.Key; return true; }
            id = 0;
            return false;
        }
        private void CaptureEnemyProjectile(Projectile projectile) { throw new InvalidOperationException("Host boundary."); }
        private HostProjectileReflection EnsureHostProjectileReflection(Projectile projectile)
        { throw new InvalidOperationException("Host boundary."); }
        private bool HostReflectionCurrent(HostProjectileReflection entry)
        { throw new InvalidOperationException("Host boundary."); }
        private void SuspendNativeReflection(HostProjectileReflection entry) { throw new InvalidOperationException("Host boundary."); }
        private void ResumeNativeReflection(HostProjectileReflection entry) { throw new InvalidOperationException("Host boundary."); }
        private NativeReflectionSnapshot CaptureNativeReflection(HostProjectileReflection entry)
        { throw new InvalidOperationException("Host boundary."); }
        private void QuarantineNativeReflection(HostProjectileReflection entry) { throw new InvalidOperationException("Host boundary."); }
        private void ReadHostProjectile(NetworkProjectile state) { throw new InvalidOperationException("Host boundary."); }

        private sealed class AssertionFailure : Exception
        { internal AssertionFailure(string message) : base(message) { } }
        private static int checks, failures, errors, encodes;
        private static void Require(bool condition, string message)
        { if (!condition) throw new AssertionFailure(message); }
        private static void Setup(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
        private static void Case(string name, Action body)
        {
            checks++;
            try { body(); Console.WriteLine("PASS " + name); }
            catch (AssertionFailure error) { failures++; Console.WriteLine("FAIL " + name + " | " + error.Message); }
            catch (Exception error) { errors++; Console.WriteLine("ERROR " + name + " | " + error); }
        }
        public static void ObserveEncode() { encodes++; }

        private static EtgMultiplayerPlugin Client()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            Instance = plugin;
            GameManager.Instance = new GameManager { PrimaryPlayer = new PlayerController() };
            ProjectileReflectionParticipant local = new ProjectileReflectionParticipant(1, plugin.incarnation, plugin.binding);
            ProjectileReflectionParticipant host = new ProjectileReflectionParticipant(0, Guid.NewGuid(), 9);
            ProjectileReflectionDeliveryRoute route = new ProjectileReflectionDeliveryRoute(plugin.wireSessionId,
                plugin.branch, host.Incarnation, 1, Guid.NewGuid(), local, host);
            plugin.peer = new ReflectionTransportPeer { handle = new PeerHandle { id = 1 },
                delivery = new ProjectileReflectionMessageDelivery(route) };
            plugin.reflectionTransportPeers.Add(plugin.peer.handle, plugin.peer);
            return plugin;
        }

        private Projectile AddProjectile(bool agunim = false)
        {
            uint id = (uint)remoteProjectiles.Count + 1;
            AIActor enemy = new AIActor();
            enemyStates.Add((int)id, new EnemyState { actor = enemy, floor = 1 });
            Projectile projectile = new Projectile { Owner = enemy, Shooter = enemy.specRigidbody };
            projectile.specRigidbody.projectile = projectile;
            if (agunim) projectile.agunimComponents = new[] { new AgunimReflectProjectile() };
            ProjectileReflectionDeliveryRoute route = peer.delivery.Route;
            ProjectileReflectionLease lease = new ProjectileReflectionLease(wireSessionId, branch,
                route.AuthorityIncarnation, 1, id, 1);
            NetworkProjectile state = new NetworkProjectile { id = id, projectile = projectile,
                reflectionLeaseProjectile = projectile, reflectionLeaseChannel = peer.delivery,
                reflectionLease = new ProjectileReflectionLeaseLookup(id, 1,
                    ProjectileReflectionLeaseStatus.Available, lease, route.Remote) };
            remoteProjectiles.Add(id, state);
            remoteProjectileIds.Add(projectile, id);
            authorities.Add(id, new ProjectileReflectionHandoff(lease, route.Remote));
            return projectile;
        }

        private ClientReflectionPending Pending(Projectile projectile)
        { return clientReflectionPending.First(pending => ReferenceEquals(pending.projectile, projectile)); }

        private ClientReflectionPending Grant(Projectile projectile)
        {
            ClientReflectionPending pending = Pending(projectile);
            ProjectileReflectionHandoff authority = authorities[pending.id];
            NativeReflectionSnapshot stopped = CaptureNativeReflectionFrame(projectile, true, pending.request.ExpectedLease);
            Setup(stopped != null && stopped.encoded != null, "Stopped state was not captured.");
            Setup(authority.Receive(pending.request, peer.delivery.Route.Local, Time.unscaledTime, true).Outcome
                == ReceiveOutcome.AcceptedInOrder, "Authority did not accept request.");
            ProjectileReflectionGrant grant;
            Setup(authority.ConfirmReleased(pending.request, peer.delivery.Route.Remote, stopped.hash, out grant),
                "Authority did not release.");
            ProjectileReflectionMessage message = ProjectileReflectionMessageCodec.Create(
                ProjectileReflectionMessageKind.Grant, pending.request, grant.PreviousHolder,
                grant.ReleasedStateHash, 0u, TxnState.Unknown, pending.invocation, stopped.encoded);
            Setup(message != null && HandleProjectileReflectionGrant(peer, message), "Grant was not handled.");
            return Pending(projectile);
        }

        private void Confirm(ClientReflectionPending pending)
        {
            ProjectileReflectionMessage applied = pending.applied;
            Setup(applied != null && applied.State == TxnState.Executed, "No completed report: " + string.Join(";", messages.ToArray()));
            ProjectileReflectionHandoff authority = authorities[pending.id];
            Setup(authority.ReportApplied(pending.grant, peer.delivery.Route.Local, applied.ResultHash), "Applied rejected.");
            Setup(authority.ResumeAuthority(pending.grant, peer.delivery.Route.Local), "Resume rejected.");
            ProjectileReflectionMessage result = ProjectileReflectionMessageCodec.Create(
                ProjectileReflectionMessageKind.Result, applied.Request, applied.PreviousHolder,
                applied.ReleasedStateHash, applied.ResultHash, applied.State, applied.Invocation, applied.StateBytes);
            Setup(result != null && HandleProjectileReflectionResult(peer, result), "Result rejected.");
            NetworkProjectile world = remoteProjectiles[pending.id];
            world.reflectionLease = new ProjectileReflectionLeaseLookup(pending.id, 2,
                ProjectileReflectionLeaseStatus.Available, authority.CurrentLease, authority.Holder);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static WeakReference CompletedSword(EtgMultiplayerPlugin plugin)
        {
            Gun gun = new Gun { m_owner = GameManager.Instance.PrimaryPlayer };
            Projectile projectile = plugin.AddProjectile();
            gun.Slash(51, projectile);
            plugin.Confirm(plugin.Grant(projectile));
            return new WeakReference(gun);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static WeakReference RefusedSword(EtgMultiplayerPlugin plugin)
        {
            Gun gun = new Gun { m_owner = GameManager.Instance.PrimaryPlayer };
            gun.Slash(52, plugin.AddProjectile());
            return new WeakReference(gun);
        }

        private static void Collect()
        { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); }

        public static int RunLifetimeTests(bool installOnly = false)
        {
            Harmony harmony = new Harmony("etgm.tests.reflection-lifetime-1325");
            try
            {
                Client();
                MethodInfo reflect = AccessTools.DeclaredMethod(typeof(PassiveReflectItem), "ReflectBullet");
                harmony.Patch(reflect,
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ProjectileReflectionPrefix") { priority = Priority.Last },
                    finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ProjectileReflectionFinalizer") { priority = Priority.First });
                harmony.Patch(reflect, finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ProjectileReflectionTailFinalizer") { priority = Priority.Last });
                Instance.InstallProjectileReflectionCallerHooks(harmony);
                harmony.Patch(AccessTools.DeclaredMethod(typeof(ProjectileReflectionObservationCodec), "EncodeInvocation"),
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ObserveEncode"));
                if (installOnly)
                {
                    Console.WriteLine("REFLECTION_LIFETIME_INSTALL=PASS");
                    return 0;
                }

                Case("completed-sword-releases-parent", delegate {
                    EtgMultiplayerPlugin plugin = Client();
                    WeakReference parent = CompletedSword(plugin);
                    Collect();
                    Require(!parent.IsAlive, "Completed sword parent remains rooted.");
                    GC.KeepAlive(plugin);
                });
                Case("report-tracker-releases-invocation-context", delegate {
                    EtgMultiplayerPlugin plugin = Client();
                    Projectile projectile = plugin.AddProjectile();
                    new Gun { m_owner = GameManager.Instance.PrimaryPlayer }.Slash(53, projectile);
                    ClientReflectionPending original = plugin.Pending(projectile);
                    NativeReflectionDeferredCall parent = original.deferred;
                    ClientReflectionPending report = plugin.Grant(projectile);
                    Setup(!ReferenceEquals(report, original) && original.bodyCompleted, "Original execution did not finish.");
                    Require(report.deferred == null && report.ownerActor == null,
                        "Report tracker retains invocation context.");
                    Require(ReferenceEquals(original.deferred, parent) && original.ownerActor != null,
                        "Report retirement erased the executing invocation.");
                    plugin.Confirm(report);
                });
                Case("duplicate-request-skips-encoding", delegate {
                    EtgMultiplayerPlugin plugin = Client();
                    Projectile projectile = plugin.AddProjectile();
                    Gun gun = new Gun { m_owner = GameManager.Instance.PrimaryPlayer };
                    encodes = 0;
                    gun.Slash(54, projectile);
                    for (int attempt = 0; attempt < 12; attempt++) gun.Slash(54, projectile);
                    Setup(plugin.clientReflectionForwarded == 1 && plugin.clientReflectionPending.Count == 1,
                        "Duplicate request was enqueued.");
                    Require(encodes == 1, "In-flight request was encoded again.");
                    plugin.Confirm(plugin.Grant(projectile));
                });
                Case("failed-enqueue-releases-parent", delegate {
                    EtgMultiplayerPlugin plugin = Client();
                    plugin.peer.delivery.Close();
                    WeakReference parent = RefusedSword(plugin);
                    Setup(plugin.clientReflectionForwarded == 0 && plugin.clientReflectionPending.Count == 0,
                        "Closed channel admitted a request.");
                    Collect();
                    Require(!parent.IsAlive, "Failed enqueue retains a sword parent.");
                    GC.KeepAlive(plugin);
                });
                Case("sword-siblings-finish-in-reverse-order", delegate {
                    EtgMultiplayerPlugin plugin = Client();
                    Projectile first = plugin.AddProjectile(), second = plugin.AddProjectile();
                    Gun gun = new Gun { m_owner = GameManager.Instance.PrimaryPlayer };
                    gun.Slash(55, first, second);
                    NativeReflectionDeferredCall parent = plugin.Pending(first).deferred;
                    Setup(ReferenceEquals(parent, plugin.Pending(second).deferred), "Not a shared parent.");
                    plugin.Confirm(plugin.Grant(second));
                    Require(plugin.NativeReflectionCallerCurrent(parent.scope) && first.calls == 0,
                        "First completed sibling closed the shared scope.");
                    plugin.Confirm(plugin.Grant(first));
                    Require(first.calls == 1 && second.calls == 1 && first.LastReflectedSlashId == 55
                        && second.LastReflectedSlashId == 55 && gun.sharedWork == 1,
                        "Sibling tails or shared sword work changed.");
                });
                Case("whole-passive-replays-once-with-recorded-guard", delegate {
                    EtgMultiplayerPlugin plugin = Client();
                    Projectile projectile = plugin.AddProjectile();
                    PlayerController player = GameManager.Instance.PrimaryPlayer;
                    PassiveReflectItem item = new PassiveReflectItem { m_owner = player, m_player = player };
                    item.Contact(projectile);
                    ClientReflectionPending original = plugin.Pending(projectile);
                    Setup(original.deferred.wholeEntry && item.tails == 0 && projectile.calls == 0, "Whole entry was not deferred.");
                    player.spriteAnimator.invulnerable = false;
                    plugin.Confirm(plugin.Grant(projectile));
                    Require(projectile.calls == 1 && item.tails == 1 && original.deferred.scope.completed,
                        "Whole entry did not execute once.");
                    Require(!player.spriteAnimator.QueryInvulnerabilityFrame(), "Guard override escaped replay.");
                });
                Case("agunim-parent-and-scalars-survive-retirement", delegate {
                    EtgMultiplayerPlugin plugin = Client();
                    Projectile projectile = plugin.AddProjectile(true);
                    AgunimReflectProjectile component = projectile.agunimComponents[0];
                    component.reflector = GameManager.Instance.PrimaryPlayer;
                    projectile.reflected = delegate { component.TestPlayerReflects++; projectile.spriteAnimator.OverrideTimeScale = 1.5f; };
                    component.Contact(projectile);
                    plugin.Confirm(plugin.Grant(projectile));
                    Require(component.contactBodies == 1 && projectile.calls == 1 && projectile.receivedSpread == 4f
                        && component.TestPlayerReflects == 1 && projectile.spriteAnimator.OverrideTimeScale == 1.5f,
                        "Agunim parent or scalar result changed.");
                });
                Case("range-siblings-preserve-postprocess", delegate {
                    EtgMultiplayerPlugin plugin = Client();
                    Projectile first = plugin.AddProjectile(), second = plugin.AddProjectile();
                    PassiveReflectItem.InRange.Clear();
                    PassiveReflectItem.InRange.Add(first); PassiveReflectItem.InRange.Add(second);
                    int before = SpawnManager.PoolManager.removals;
                    int count = PassiveReflectItem.ReflectBulletsInRange(Vector2.zero, 3f, true,
                        GameManager.Instance.PrimaryPlayer, 2f, 1f, 1f, true);
                    plugin.Confirm(plugin.Grant(first)); plugin.Confirm(plugin.Grant(second));
                    Require(count == 2 && SpawnManager.PoolManager.removals == before + 2
                        && first.baseData.damage == 91f && second.baseData.damage == 91f,
                        "Range count or postprocess changed.");
                    PassiveReflectItem.InRange.Clear();
                });
                Case("report-retry-and-next-request-keep-sequence", delegate {
                    EtgMultiplayerPlugin plugin = Client();
                    Projectile projectile = plugin.AddProjectile();
                    Gun gun = new Gun { m_owner = GameManager.Instance.PrimaryPlayer };
                    gun.Slash(56, projectile);
                    ClientReflectionPending first = plugin.Grant(projectile);
                    ProjectileReflectionMessage report = first.applied;
                    Time.unscaledTime += 1f;
                    plugin.RetryClientReflectionReports(plugin.peer, Time.unscaledTime);
                    Require(ReferenceEquals(first.applied, report) && projectile.calls == 1,
                        "Report retry replayed the invocation.");
                    plugin.Confirm(first);
                    gun.Slash(57, projectile);
                    ClientReflectionPending next = plugin.Pending(projectile);
                    Require(next.request.DeliverySequence == 2 && next.nextRequest == 2,
                        "Report retirement reset the projectile sequence.");
                    plugin.Confirm(plugin.Grant(projectile));
                    Require(projectile.calls == 2 && projectile.LastReflectedSlashId == 57,
                        "The next legitimate reflection did not finish.");
                });
                Case("failed-body-reports-without-retaining-parent", delegate {
                    EtgMultiplayerPlugin plugin = Client();
                    Projectile projectile = plugin.AddProjectile();
                    projectile.reflected = delegate { throw new InvalidOperationException("Modeled reflection failure."); };
                    new Gun { m_owner = GameManager.Instance.PrimaryPlayer }.Slash(58, projectile);
                    ClientReflectionPending report = plugin.Grant(projectile);
                    Require(report.applied != null && report.applied.State == TxnState.Indeterminate
                        && projectile.calls == 1 && projectile.LastReflectedSlashId == 0,
                        "Failed body gained a successful tail or report.");
                    Require(report.deferred == null, "Failed report retains invocation context.");
                });
            }
            finally
            {
                harmony.Unpatch(AccessTools.DeclaredMethod(typeof(PassiveReflectItem), "ReflectBullet"), HarmonyPatchType.Finalizer, harmony.Id);
                foreach (Type type in new[] { typeof(PassiveReflectItem), typeof(Gun), typeof(ActiveShieldItem),
                    typeof(ReflectShieldPlayerItem), typeof(KnifeShieldEffect), typeof(AgunimReflectProjectile), typeof(SilencerInstance) })
                    foreach (MethodInfo method in type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly))
                        harmony.Unpatch(method, HarmonyPatchType.Finalizer, harmony.Id);
                harmony.UnpatchSelf();
                if (installOnly) Console.WriteLine("REFLECTION_LIFETIME_UNPATCH=PASS");
            }
            Console.WriteLine("REFLECTION_LIFETIME cases=" + checks + " failures=" + failures + " errors=" + errors + " native=false");
            return errors != 0 ? 2 : failures != 0 ? 1 : 0;
        }
    }
}

public static class ProjectileReflectionLifetimeTests
{
    public static int Main(string[] arguments)
    { return EtgMultiplayer.EtgMultiplayerPlugin.RunLifetimeTests(arguments.Length == 1 && arguments[0] == "install-only"); }
}
