using System;
using System.Collections.Generic;
using UnityEngine;

public partial class Projectile
{
    public Action<Projectile> OnDestruction;
    public readonly tk2dSpriteAnimator retirementAnimator = new tk2dSpriteAnimator();
    public int nativeDeaths;
    public int nativeSpawnMessages;
    public int nativeDespawnMessages;
    public bool animatorEnabledAtSpawn;
    public bool animatorEnabledAtDespawn;
    public bool activeAtDespawn;

    protected virtual void HandleDestruction()
    {
        if (hitEffects != null)
            hitEffects.HandleProjectileDeathVFX(Vector3.zero, 0f, null, Vector2.zero, Vector2.zero);
        Projectile.retireOrder.Add("destruction");
        if (OnDestruction != null) OnDestruction(this);
        if (!SpawnManager.Despawn(gameObject)) gameObject.activeInHierarchy = false;
    }

    public virtual void NativeDeath()
    {
        nativeDeaths++;
        HandleDestruction();
    }

    public void RetirementSpawnPrefix()
    {
        nativeSpawnMessages++;
        animatorEnabledAtSpawn = retirementAnimator.enabled;
        EtgMultiplayer.EtgMultiplayerPlugin.NetworkProjectileReused(this);
    }

    public void RetirementDespawnPrefix()
    {
        Projectile.retireOrder.Add("ondespawned");
        nativeDespawnMessages++;
        animatorEnabledAtDespawn = retirementAnimator.enabled;
        activeAtDespawn = gameObject.activeInHierarchy;
        EtgMultiplayer.EtgMultiplayerPlugin.NetworkProjectileReused(this);
    }
}

public sealed class ArcProjectile : Projectile
{
    public GameObject marker;
    public int markerRetirements;

    public override void Start()
    {
        base.Start();
        if (marker == null) marker = new GameObject();
    }

    protected override void HandleDestruction()
    {
        if (marker != null)
        {
            UnityEngine.Object.Destroy(marker);
            marker = null;
            markerRetirements++;
            Projectile.retireOrder.Add("marker");
        }
        base.HandleDestruction();
    }

    public override void OnDespawned()
    {
        if (marker != null)
        {
            UnityEngine.Object.Destroy(marker);
            marker = null;
            markerRetirements++;
        }
        base.OnDespawned();
    }
}

public static partial class SpawnManager
{
    public static int retirementDespawnCalls;
    public static int retirementPoolReturns;
    public static Action<Projectile> retirementBeforeDespawn;
    public static Action<Projectile> retirementBeforeSpawn;
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private readonly HashSet<uint> localProjectileContacts = new HashSet<uint>();
        private readonly List<uint> queuedContacts = new List<uint>();
        private readonly HashSet<Projectile> localShotBoundary = new HashSet<Projectile>();
        private int localShotRetirements;
        private int reflectionLeaseRetirements;
        private int reusedMeshCalls;
        private readonly List<string> fixtureErrors = new List<string>();
        private Projectile retirementPrefab;
        private static int errors;

        private sealed class RetirementAssertion : Exception
        {
            public RetirementAssertion(string message) : base(message) { }
        }

        private static void Require(bool ok, string detail)
        {
            if (!ok) throw new RetirementAssertion(detail);
        }

        private static void Check(string name, Action body)
        {
            checks++;
            Exception failure = null;
            try { body(); }
            catch (Exception error) { failure = error; }
            if (SpawnManager.broadcastExceptions != 0 ||
                (Instance != null && Instance.fixtureErrors.Count != 0))
            {
                errors++;
                Console.WriteLine("ERROR " + name + " boundary-exception");
                Console.WriteLine("broadcastExceptions=" + SpawnManager.broadcastExceptions);
                if (Instance != null) Console.WriteLine(string.Join(" | ", Instance.fixtureErrors.ToArray()));
                if (failure != null) Console.WriteLine(failure);
            }
            else if (failure is RetirementAssertion)
            {
                failures++;
                Console.WriteLine("FAIL " + name + " | " + failure.Message);
            }
            else if (failure != null)
            {
                errors++;
                Console.WriteLine("ERROR " + name + " unexpected-exception");
                Console.WriteLine(failure);
            }
            else Console.WriteLine("PASS " + name);
        }

        private void QueueProjectileContact(uint id, bool killedEarly = false) { queuedContacts.Add(id); }
        private void LogBoth(string text) { fixtureErrors.Add(text); }
        private void RetireProjectileReflectionLease(Projectile projectile) { reflectionLeaseRetirements++; }
        private void ForgetReusedPlayerMeshes(Projectile projectile) { reusedMeshCalls++; }
        private void ForgetLocalPlayerShot(Projectile projectile, bool captureFinalPosition = true)
        {
            if (localShotBoundary.Remove(projectile)) localShotRetirements++;
        }

        public static void FixtureNativeDeath(Projectile projectile, bool suppressInAirEffects)
        {
            projectile.NativeDeath();
        }

        private static EtgMultiplayerPlugin SetupRetirement(bool arc = false)
        {
            EtgMultiplayerPlugin plugin = Fresh();
            Instance = plugin;
            SpawnManager.pooledObjects.Clear();
            SpawnManager.broadcastOnPoolBorrow = true;
            SpawnManager.retirementDespawnCalls = 0;
            SpawnManager.retirementPoolReturns = 0;
            SpawnManager.retirementBeforeDespawn = null;
            SpawnManager.retirementBeforeSpawn = null;
            SpawnManager.descriptorBroadcast = delegate(GameObject instance) {
                instance.projectile.OnDespawned();
                instance.projectile.retirementAnimator.OnDespawned();
            };
            Projectile.retireOrder.Clear();
            plugin.retirementPrefab = arc ? (Projectile)new ArcProjectile() : plugin.prefab;
            plugin.retirementPrefab.gameObject.preDisabled.enabled = false;
            plugin.retirementPrefab.spawnedTrail = new ProjectileSpawnedTrailModifier {
                TrailPrefab = new GameObject("retirement-trail")
            };
            plugin.retirementPrefab.trailController = new ProjectileTrailRendererController();
            plugin.retirementPrefab.ParticleTrail = new ParticleSystem();
            plugin.retirementPrefab.TrailRenderer = new TrailRenderer();
            plugin.retirementPrefab.CustomTrailRenderer = new CustomTrailRenderer();
            plugin.retirementPrefab.hitEffects = new ProjectileImpactVFXPool { HasProjectileDeathVFX = true };
            plugin.retirementPrefab.explosive = new ExplosiveModifier {
                explosionData = new ExplosionData { effect = new GameObject("retirement-terminal") }
            };
            plugin.Begin();
            return plugin;
        }

        private NetworkProjectile CreateRetirementReplica(uint id)
        {
            Require(ReferenceEquals(Instance, this), "fixture registered a different plugin instance");
            Require(!remoteProjectiles.ContainsKey(id), "fixture id was already registered");
            NetworkProjectile state = State(id);
            Require(CreateRemoteProjectile(state) && state.projectile != null,
                "product create failed: " + string.Join(" | ", fixtureErrors.ToArray()));
            Require(watchedProjectiles.Contains(state.projectile)
                && state.projectile.OnDestruction != null, "product WatchProjectile did not subscribe");
            Require(ReferenceEquals(remoteProjectiles[id], state) && remoteProjectileIds[state.projectile] == id
                && ReferenceEquals(state.projectile.OnDestruction.Target, this),
                "creation identity and destruction subscriber disagree");
            Require(!state.projectile.retirementAnimator.enabled && !state.projectile.gameObject.other.enabled
                && !state.projectile.gameObject.preDisabled.enabled, "creation suppression was not exercised");
            Require(Array.IndexOf(state.projectile.gameObject.GetComponentsInChildren<MonoBehaviour>(true),
                state.projectile.gameObject.preDisabled) >= 0
                && !pooledDisabledComponents[state.projectile].Contains(state.projectile.gameObject.preDisabled),
                "prefab-disabled component was not enumerated or was tracked for restoration");
            Require(pooledDisabledComponents[state.projectile].Contains(state.projectile.retirementAnimator),
                "product creation did not track the animator");
            Require(remoteProjectilePresentation.ContainsKey(state.projectile), "presentation was not started");
            return state;
        }

        private void RequireRetired(Projectile projectile, uint id)
        {
            Require(projectile.retirementAnimator.enabled && projectile.gameObject.other.enabled,
                "mod-disabled components were not restored");
            Require(!projectile.gameObject.preDisabled.enabled, "prefab-disabled component was enabled");
            Require(!pooledDisabledComponents.ContainsKey(projectile), "tracked components survived retirement");
            Require(!remoteProjectilePresentation.ContainsKey(projectile)
                && !remoteProjectilePresentationIds.ContainsKey(projectile), "presentation registration survived retirement");
            Require(!remoteProjectileIds.ContainsKey(projectile) && !remoteProjectiles.ContainsKey(id),
                "live remote identity survived retirement");
            Require(!projectile.ParticleTrail.emitting, "particle emission survived retirement");
        }

        private void RemovePacket(uint id, byte effects)
        {
            byte[] packet = new byte[12];
            packet[6] = 1;
            packet[7] = effects;
            Array.Copy(BitConverter.GetBytes(id), 0, packet, 8, 4);
            HandleProjectileRemove(packet);
        }

        public static int RunNativeRetirement()
        {
            checks = 0;
            failures = 0;
            errors = 0;
            Check("native-first-restores-before-pool-broadcast", delegate {
                EtgMultiplayerPlugin plugin = SetupRetirement();
                Projectile projectile = plugin.CreateRetirementReplica(1).projectile;
                plugin.localProjectileContacts.Add(1);
                bool observed = false;
                bool restoredBeforeBroadcast = false;
                bool presentationClearedBeforeBroadcast = false;
                bool identityRetiredBeforeBroadcast = false;
                bool activeBeforeBroadcast = false;
                int earlyDespawnMessages = -1;
                SpawnManager.retirementBeforeDespawn = delegate(Projectile value) {
                    observed = ReferenceEquals(value, projectile);
                    restoredBeforeBroadcast = value.retirementAnimator.enabled && value.gameObject.other.enabled
                        && !value.gameObject.preDisabled.enabled && !plugin.pooledDisabledComponents.ContainsKey(value);
                    presentationClearedBeforeBroadcast = !plugin.remoteProjectilePresentation.ContainsKey(value)
                        && !plugin.remoteProjectilePresentationIds.ContainsKey(value) && !value.ParticleTrail.emitting;
                    identityRetiredBeforeBroadcast = !plugin.remoteProjectileIds.ContainsKey(value)
                        && !plugin.remoteProjectiles.ContainsKey(1);
                    activeBeforeBroadcast = value.gameObject.activeInHierarchy;
                    earlyDespawnMessages = value.nativeDespawnMessages;
                };
                projectile.NativeDeath();
                Require(observed && SpawnManager.retirementDespawnCalls == 1
                    && SpawnManager.retirementPoolReturns == 1, "native death did not return exactly once");
                Require(restoredBeforeBroadcast, "mod-disabled components were not restored before pool broadcast");
                Require(presentationClearedBeforeBroadcast, "presentation survived before pool broadcast");
                Require(identityRetiredBeforeBroadcast, "remote identity survived before pool broadcast");
                Require(activeBeforeBroadcast && earlyDespawnMessages == 0,
                    "pool deactivated or broadcast OnDespawned too early");
                plugin.RequireRetired(projectile, 1);
                Require(projectile.activeAtDespawn && projectile.animatorEnabledAtDespawn
                    && projectile.despawns == 1 && !projectile.gameObject.activeInHierarchy,
                    "native broadcast/park order changed");
                Require(plugin.queuedContacts.Count == 1 && plugin.queuedContacts[0] == 1
                    && plugin.removedProjectileIds.Contains(1), "contact or tombstone was lost");
            });
            Check("native-first-clears-presentation-without-replay", delegate {
                EtgMultiplayerPlugin plugin = SetupRetirement();
                Projectile projectile = plugin.CreateRetirementReplica(2).projectile;
                projectile.NativeDeath();
                Require(!plugin.remoteProjectilePresentation.ContainsKey(projectile)
                    && !plugin.remoteProjectilePresentationIds.ContainsKey(projectile), "presentation tables leaked");
                Require(projectile.TrailRenderer.clears == 1 && projectile.CustomTrailRenderer.clears == 1,
                    "presentation stop was missing or duplicated");
                Require(SpawnManager.vfx.Count == 0 && Exploder.calls == 0 && AkSoundEngine.calls == 0
                    && projectile.hitEffects.deathCalls == 1, "native death replayed terminal effects");
                plugin.RemovePacket(2, 7);
                Require(SpawnManager.retirementDespawnCalls == 1 && SpawnManager.vfx.Count == 0,
                    "late remove replayed effects or returned twice");
            });
            Check("native-first-reborrow-retracks-same-components", delegate {
                EtgMultiplayerPlugin plugin = SetupRetirement();
                Projectile projectile = plugin.CreateRetirementReplica(3).projectile;
                plugin.WatchProjectile(projectile);
                Require(projectile.OnDestruction.GetInvocationList().Length == 1, "duplicate destruction subscription");
                projectile.NativeDeath();
                bool observed = false;
                bool restoredBeforeSpawn = false;
                SpawnManager.retirementBeforeSpawn = delegate(Projectile value) {
                    observed = ReferenceEquals(value, projectile);
                    restoredBeforeSpawn = value.retirementAnimator.enabled && value.gameObject.other.enabled;
                };
                plugin.Begin(1);
                NetworkProjectile replacement = plugin.CreateRetirementReplica(4);
                Projectile borrowed = replacement.projectile;
                Require(observed && ReferenceEquals(projectile, borrowed) && SpawnManager.freshCreated.Count == 1,
                    "second remote did not borrow the same native object");
                Require(restoredBeforeSpawn, "native next borrow received disabled components");
                Require(projectile.retirementAnimator.starts == 2 && projectile.animatorEnabledAtSpawn,
                    "native animator did not restart on second borrow");
                Require(plugin.pooledDisabledComponents[borrowed].Contains(borrowed.retirementAnimator),
                    "second creation lost the animator restore record");
                Require(ReferenceEquals(plugin.remoteProjectiles[4], replacement)
                    && plugin.remoteProjectileIds[borrowed] == 4 && plugin.remoteProjectilePresentationIds[borrowed] == 4,
                    "new id was not registered before the late old-id remove");
                int visualsBeforeLateRemove = SpawnManager.vfx.Count;
                int deathEffectsBeforeLateRemove = borrowed.hitEffects.deathCalls;
                int trailClearsBeforeLateRemove = borrowed.TrailRenderer.clears;
                plugin.RemovePacket(3, 7);
                Require(plugin.remoteProjectileIds[borrowed] == 4 && borrowed.gameObject.activeInHierarchy
                    && ReferenceEquals(plugin.remoteProjectiles[4], replacement)
                    && plugin.remoteProjectilePresentationIds[borrowed] == 4
                    && SpawnManager.retirementDespawnCalls == 1 && SpawnManager.vfx.Count == visualsBeforeLateRemove
                    && borrowed.hitEffects.deathCalls == deathEffectsBeforeLateRemove
                    && borrowed.TrailRenderer.clears == trailClearsBeforeLateRemove,
                    "late old-id remove affected the new replica");
                plugin.RemovePacket(4, 0);
                plugin.RequireRetired(borrowed, 4);
                Require(SpawnManager.retirementDespawnCalls == 2 && borrowed.despawns == 2,
                    "second normal retirement did not return once");
            });
            Check("native-first-next-native-consumer-can-run-animator", delegate {
                EtgMultiplayerPlugin plugin = SetupRetirement();
                Projectile projectile = plugin.CreateRetirementReplica(5).projectile;
                projectile.NativeDeath();
                GameObject borrowed = SpawnManager.SpawnProjectile(plugin.retirementPrefab.gameObject,
                    Vector3.zero, Quaternion.identity, false);
                Require(ReferenceEquals(borrowed, projectile.gameObject), "native consumer did not reuse object");
                Require(projectile.retirementAnimator.enabled && projectile.retirementAnimator.starts == 2,
                    "native consumer inherited a disabled animator");
                Require(!projectile.gameObject.preDisabled.enabled, "native borrow enabled prefab-disabled component");
                Require(!plugin.remoteProjectilePresentation.ContainsKey(projectile)
                    && !plugin.pooledDisabledComponents.ContainsKey(projectile), "native consumer inherited replica bookkeeping");
            });
            Check("normal-remove-first-control", delegate {
                EtgMultiplayerPlugin plugin = SetupRetirement();
                Projectile projectile = plugin.CreateRetirementReplica(6).projectile;
                plugin.RemovePacket(6, 0);
                plugin.RequireRetired(projectile, 6);
                Require(projectile.nativeDeaths == 0 && projectile.despawns == 1
                    && projectile.activeAtDespawn && SpawnManager.retirementPoolReturns == 1,
                    "normal retirement changed native lifecycle");
                plugin.Begin(1);
                Require(ReferenceEquals(plugin.CreateRetirementReplica(7).projectile, projectile),
                    "normal retirement no longer reuses the object");
                plugin.RemovePacket(7, 0);
                plugin.RequireRetired(projectile, 7);
                Require(SpawnManager.retirementPoolReturns == 2, "normal second return changed");
            });
            Check("host-native-death-control", delegate {
                EtgMultiplayerPlugin plugin = SetupRetirement();
                plugin.IsClient = false;
                plugin.hosting = true;
                Projectile projectile = SpawnManager.SpawnProjectile(plugin.retirementPrefab.gameObject,
                    Vector3.zero, Quaternion.identity, false).GetComponent<Projectile>();
                NetworkProjectile state = plugin.State(8);
                state.projectile = projectile;
                plugin.hostProjectiles[8] = state;
                plugin.hostProjectileIds[projectile] = 8;
                plugin.WatchProjectile(projectile);
                projectile.NativeDeath();
                Require(plugin.hostProjectiles.Count == 0 && plugin.hostProjectileIds.Count == 0
                    && plugin.sent.Count == 1, "host native death no longer sends one remove");
                Require(plugin.sent[0][4] == MsgProjectileRemove && BitConverter.ToUInt32(plugin.sent[0], 8) == 8,
                    "host native death sent the wrong removal identity");
                Require(!plugin.removedProjectileIds.Contains(8) && plugin.queuedContacts.Count == 0
                    && projectile.TrailRenderer.clears == 0, "host was processed as a remote replica");
                Require(SpawnManager.retirementPoolReturns == 1 && projectile.retirementAnimator.enabled,
                    "host native pooling changed");
            });
            Check("local-native-death-control", delegate {
                EtgMultiplayerPlugin plugin = SetupRetirement();
                Projectile projectile = SpawnManager.SpawnProjectile(plugin.retirementPrefab.gameObject,
                    Vector3.zero, Quaternion.identity, false).GetComponent<Projectile>();
                plugin.localShotBoundary.Add(projectile);
                plugin.WatchProjectile(projectile);
                projectile.NativeDeath();
                Require(plugin.localShotRetirements == 1 && plugin.localShotBoundary.Count == 0,
                    "local shot boundary was not retired once");
                Require(plugin.remoteProjectiles.Count == 0 && plugin.removedProjectileIds.Count == 0
                    && plugin.sent.Count == 0 && projectile.TrailRenderer.clears == 0,
                    "local shot entered remote retirement");
                Require(SpawnManager.retirementPoolReturns == 1, "local native pool return changed");
            });
            Check("unwatched-pool-prefix-control", delegate {
                EtgMultiplayerPlugin plugin = SetupRetirement();
                Projectile projectile = SpawnManager.SpawnProjectile(plugin.retirementPrefab.gameObject,
                    Vector3.zero, Quaternion.identity, false).GetComponent<Projectile>();
                Require(projectile.OnDestruction == null, "control unexpectedly subscribed");
                projectile.NativeDeath();
                Require(plugin.reflectionLeaseRetirements == 2 && plugin.reusedMeshCalls == 2,
                    "existing spawn/despawn prefixes were not exercised");
                Require(plugin.remoteProjectilePresentation.Count == 0 && plugin.pooledDisabledComponents.Count == 0,
                    "unwatched object acquired replica bookkeeping");
            });
            Check("arc-native-first-no-extra-ondespawned", delegate {
                EtgMultiplayerPlugin plugin = SetupRetirement(true);
                ArcProjectile projectile = (ArcProjectile)plugin.CreateRetirementReplica(9).projectile;
                GameObject marker = projectile.marker;
                Require(SpawnManager.lastIgnoresPools && marker != null, "Arc was not deferred/unpooled");
                projectile.NativeDeath();
                Require(projectile.despawns == 0 && projectile.nativeDespawnMessages == 0,
                    "native Arc death ran extra OnDespawned cleanup");
                Require(string.Join(",", Projectile.retireOrder.ToArray()) == "marker,destruction,despawn",
                    "Arc native HandleDestruction order was not marker, destruction, Despawn");
                plugin.RequireRetired(projectile, 9);
                Require(!marker.activeInHierarchy && projectile.markerRetirements == 1,
                    "native Arc death did not retire its marker once");
                Require(SpawnManager.retirementDespawnCalls == 1 && SpawnManager.retirementPoolReturns == 0
                    && !projectile.gameObject.activeInHierarchy, "Arc root lifecycle changed");
                Require(SpawnManager.vfx.Count == 0 && projectile.hitEffects.deathCalls == 1,
                    "native Arc death replayed terminal visuals");
                plugin.RemovePacket(9, 7);
                Require(projectile.despawns == 0 && projectile.markerRetirements == 1
                    && SpawnManager.retirementDespawnCalls == 1 && SpawnManager.vfx.Count == 0
                    && projectile.hitEffects.deathCalls == 1,
                    "late Arc remove repeated cleanup");
            });
            Check("arc-network-retirement-keeps-marker-cleanup", delegate {
                EtgMultiplayerPlugin plugin = SetupRetirement(true);
                ArcProjectile projectile = (ArcProjectile)plugin.CreateRetirementReplica(10).projectile;
                GameObject marker = projectile.marker;
                plugin.RemovePacket(10, 0);
                plugin.RequireRetired(projectile, 10);
                Require(projectile.nativeDeaths == 0 && projectile.despawns == 1
                    && projectile.markerRetirements == 1 && !marker.activeInHierarchy,
                    "network Arc retirement lost its marker cleanup");
                Require(SpawnManager.retirementDespawnCalls == 1 && SpawnManager.retirementPoolReturns == 0,
                    "network Arc retirement entered the pool");
            });
            Console.WriteLine("NATIVE_PROJECTILE_RETIREMENT checks=" + checks + " failures=" + failures
                + " errors=" + errors + " native=false");
            return checks == 0 || errors != 0 ? 2 : failures != 0 ? 1 : 0;
        }
    }
}

public static class NativeProjectileRetirementTests
{
    public static int Main() { return EtgMultiplayer.EtgMultiplayerPlugin.RunNativeRetirement(); }
}
