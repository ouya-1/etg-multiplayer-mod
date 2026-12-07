using System;
using System.Collections.Generic;
using UnityEngine;

public sealed class ArcProjectile : Projectile
{
    public GameObject LandingMarker;
    public int markerRetirements, vfxAtRetirement;
    public bool bodyEnabledAtRetirement;

    public override void Start()
    {
        base.Start();
        LandingMarker = new GameObject();
    }

    public override void OnDespawned()
    {
        markerRetirements++;
        vfxAtRetirement = SpawnManager.vfx.Count;
        bodyEnabledAtRetirement = specRigidbody.enabled;
        if (LandingMarker != null) UnityEngine.Object.Destroy(LandingMarker);
        LandingMarker = null;
        base.OnDespawned();
    }
}

namespace EtgMultiplayer
{
    public struct ProjectileMotionHistory { }
    public struct SourceSampleClock { }
    public sealed class ProjectileReflectionReplicaState { }
    public sealed class ProjectileReflectionLeaseLookup { }
    public sealed class ProjectileReflectionMessageDelivery { }

    public partial class EtgMultiplayerPlugin
    {
        private static EtgMultiplayerPlugin Instance;
        private bool IsClient = true, sessionStarted = true;
        private static bool visualOnlyReplicas;
        private long projectileUnknownRemovals;
        private readonly List<Rigidbody2D> scratchProjectileRigidbodies = new List<Rigidbody2D>();
        private readonly Dictionary<uint, NetworkProjectile> remoteProjectiles = new Dictionary<uint, NetworkProjectile>();
        private readonly Dictionary<Projectile, uint> remoteProjectileIds = new Dictionary<Projectile, uint>();
        private readonly Dictionary<uint, NetworkProjectile> pendingProjectiles = new Dictionary<uint, NetworkProjectile>();
        private readonly Dictionary<uint, NetworkProjectile> preparedProjectiles = new Dictionary<uint, NetworkProjectile>();
        private readonly Dictionary<Projectile, uint> preparedProjectileIds = new Dictionary<Projectile, uint>();
        private readonly HashSet<uint> removedProjectileIds = new HashSet<uint>();
        private readonly Dictionary<uint, PreparedHideState> preparedHideStates = new Dictionary<uint, PreparedHideState>();
        private readonly HashSet<Projectile> watchedProjectiles = new HashSet<Projectile>();
        private void OnNetworkProjectileDestroyed(Projectile projectile) { }
        private static readonly Dictionary<Type, bool> customStartTypes = new Dictionary<Type, bool>();
        internal static long customStartTypeReflections;
        private readonly LedgerBoundary birthGroupLedger = new LedgerBoundary();
        private static int checks, failures;

        private sealed class LedgerBoundary
        {
            internal int releases, tombstones;
            internal void NoteReleased(uint key, uint id, float now) { releases++; }
            internal void NoteCommitTombstoned(uint key, uint id, float now) { tombstones++; }
        }

        private void RetireMineFlayerTrail(uint id) { }
        private void ForgetMeduziProjectileVisual(uint id) { }
        private void RememberClientReflectionProjection(Projectile projectile, uint id) { }
        private void RememberLateCreateProjectile(uint id) { }
        private void RetireMeduziArc(uint id, Projectile projectile) { }
        private void PerfDangerTerminal(double seconds) { }
        private bool HostReflectionAllowsUpdate(Projectile projectile) { return true; }
        public static void FixtureNativeDeath(Projectile projectile, bool suppress) { }

        private static EtgMultiplayerPlugin Setup()
        {
            SpawnManager.vfx.Clear();
            SpawnManager.freshCreated.Clear();
            SpawnManager.despawned.Clear();
            SpawnManager.pooledObjects.Clear();
            SpawnManager.mode = 0;
            SpawnManager.descriptorBroadcast = delegate(GameObject instance) { instance.projectile.OnDespawned(); };
            Projectile.retireOrder.Clear();
            Exploder.calls = 0;
            Time.unscaledTime = 10f;
            Instance = new EtgMultiplayerPlugin();
            return Instance;
        }

        private NetworkProjectile AddArc(uint id, bool prepared)
        {
            ArcProjectile arc = new ArcProjectile();
            arc.OnSpawned();
            NetworkProjectile frame = new NetworkProjectile {
                id = id, projectile = arc, birthGroupKey = prepared ? 50u : 0u,
                createdAt = 9f, damage = 3f,
                terminalExplosion = new RemoteProjectileExplosion { position = arc.transform.position }
            };
            if (prepared)
            {
                preparedProjectiles[id] = frame;
                preparedProjectileIds[arc] = id;
                arc.specRigidbody.enabled = false;
                preparedHideStates[id] = new PreparedHideState {
                    projectile = arc,
                    projectileEnabled = true, rigidbodyEnabled = true
                };
            }
            else
            {
                remoteProjectiles[id] = frame;
                remoteProjectileIds[arc] = id;
                StartRemoteProjectilePresentation(arc);
            }
            return frame;
        }

        private static void Check(string name, Action action)
        {
            checks++;
            try { action(); Console.WriteLine("PASS " + name); }
            catch (Exception error) { failures++; Console.WriteLine("FAIL " + name + " " + error.Message); }
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        public static int RunArcMarkerRetirementTests()
        {
            Check("fresh-arc-is-unpooled-without-premature-cleanup", delegate {
                EtgMultiplayerPlugin plugin = Setup();
                ArcProjectile arc = new ArcProjectile();
                Require(PrefabNeedsDeferredReplicaInit(arc), "Arc subclass no longer uses deferred unpooled initialization");
                plugin.ForgetReusedProjectileIdentity(arc, 1);
                Require(arc.markerRetirements == 0 && arc.starts == 0, "fresh Arc ran a retirement before Start");
                arc.OnSpawned();
                Require(arc.LandingMarker != null && arc.LandingMarker.activeInHierarchy, "modeled native Start did not create its independent marker");
            });
            Check("live-remove-releases-marker-after-terminal-vfx", delegate {
                EtgMultiplayerPlugin plugin = Setup();
                NetworkProjectile frame = plugin.AddArc(1, false);
                ArcProjectile arc = (ArcProjectile)frame.projectile;
                GameObject marker = arc.LandingMarker;
                GameObject effect = new GameObject();
                arc.explosive = new ExplosiveModifier { explosionData = new ExplosionData { effect = effect } };
                Require(!NetworkProjectileUpdate(arc), "replica native Update was enabled");
                plugin.DestroyRemoteProjectile(1, true, 1);
                Require(!marker.activeInHierarchy && arc.LandingMarker == null, "independent RocketCrosshair survived live retirement");
                Require(arc.markerRetirements == 1 && arc.vfxAtRetirement == 1 && SpawnManager.vfx[0] == effect,
                    "native marker cleanup did not follow the single existing terminal VFX");
                Require(!arc.gameObject.activeInHierarchy && plugin.remoteProjectiles.Count == 0 && plugin.remoteProjectileIds.Count == 0,
                    "unpooled root or live mappings survived removal");
                plugin.DestroyRemoteProjectile(1, true, 1);
                Require(arc.markerRetirements == 1 && SpawnManager.vfx.Count == 1, "repeated remove repeated marker or terminal effects");
                Require(Exploder.calls == 0 && Projectile.retireOrder.Count == 0, "cleanup ran combat death or explosion");
            });
            Check("clear-presentation-releases-each-independent-marker", delegate {
                EtgMultiplayerPlugin plugin = Setup();
                ArcProjectile first = (ArcProjectile)plugin.AddArc(2, false).projectile;
                ArcProjectile second = (ArcProjectile)plugin.AddArc(3, false).projectile;
                GameObject firstMarker = first.LandingMarker, secondMarker = second.LandingMarker;
                plugin.ClearRemoteProjectilePresentation();
                Require(!firstMarker.activeInHierarchy && !secondMarker.activeInHierarchy, "clear left independent markers active");
                Require(first.markerRetirements == 1 && second.markerRetirements == 1 && plugin.remoteProjectilePresentation.Count == 0,
                    "clear did not retire each visual entry");
                Require(SpawnManager.vfx.Count == 0 && Exploder.calls == 0, "clear manufactured terminal effects");
            });
            foreach (bool destroy in new[] { false, true })
            {
                bool destroyRoot = destroy;
                Check("prepared-abandon-" + (destroyRoot ? "destroy" : "return"), delegate {
                    EtgMultiplayerPlugin plugin = Setup();
                    NetworkProjectile frame = plugin.AddArc(4, true);
                    ArcProjectile arc = (ArcProjectile)frame.projectile;
                    GameObject marker = arc.LandingMarker;
                    plugin.AbandonPreparedProjectile(frame, destroyRoot);
                    Require(!marker.activeInHierarchy && arc.LandingMarker == null, "prepared marker survived abandonment");
                    Require(arc.markerRetirements == 1 && arc.bodyEnabledAtRetirement, "prepared hide was not restored before native cleanup");
                    Require(frame.projectile == null && !arc.gameObject.activeInHierarchy && plugin.preparedProjectiles.Count == 0
                        && plugin.preparedProjectileIds.Count == 0 && plugin.preparedHideStates.Count == 0, "prepared ownership survived abandonment");
                    Require(SpawnManager.vfx.Count == 0 && Exploder.calls == 0 && Projectile.retireOrder.Count == 0,
                        "abandonment ran terminal combat or effects");
                });
            }
            Check("prepared-remove-keeps-terminal-before-marker-release", delegate {
                EtgMultiplayerPlugin plugin = Setup();
                NetworkProjectile frame = plugin.AddArc(5, true);
                ArcProjectile arc = (ArcProjectile)frame.projectile;
                GameObject marker = arc.LandingMarker;
                arc.explosive = new ExplosiveModifier { explosionData = new ExplosionData { effect = new GameObject() } };
                plugin.DestroyRemoteProjectile(5, true, 1);
                Require(!marker.activeInHierarchy && arc.markerRetirements == 1 && arc.vfxAtRetirement == 1,
                    "prepared terminal did not release its marker after VFX");
                Require(plugin.birthGroupLedger.tombstones == 1 && plugin.preparedProjectiles.Count == 0
                    && SpawnManager.vfx.Count == 1 && Exploder.calls == 0, "prepared ledger or terminal behavior changed");
            });
            Check("ordinary-pooled-projectile-and-trails-keep-existing-retirement", delegate {
                EtgMultiplayerPlugin plugin = Setup();
                Projectile projectile = new Projectile { TrailRenderer = new TrailRenderer(), ParticleTrail = new ParticleSystem() };
                NetworkProjectile frame = new NetworkProjectile { id = 6, projectile = projectile };
                plugin.remoteProjectiles[6] = frame;
                plugin.remoteProjectileIds[projectile] = 6;
                SpawnManager.freshCreated.Add(projectile);
                SpawnManager.pooledObjects.Add(projectile.gameObject);
                plugin.StartRemoteProjectilePresentation(projectile);
                plugin.DestroyRemoteProjectile(6, true);
                Require(projectile.despawns == 1 && SpawnManager.despawned.Contains(projectile), "ordinary pooled retirement changed");
                Require(projectile.TrailRenderer.clears == 1 && !projectile.ParticleTrail.emitting,
                    "ordinary trail stop changed");
                Require(Exploder.calls == 0 && Projectile.retireOrder.Count == 0, "ordinary removal ran combat entry points");
            });
            Console.WriteLine("ARC_MARKER_RETIREMENT_STATIC_CLR checks=" + checks + " failures=" + failures + " native=false");
            return failures == 0 ? 0 : 1;
        }

    }
}

public static class ArcMarkerRetirementTests
{
    public static int Main() { return EtgMultiplayer.EtgMultiplayerPlugin.RunArcMarkerRetirementTests(); }
}
