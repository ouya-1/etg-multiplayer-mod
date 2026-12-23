using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using HarmonyLib;
using HutongGames.PlayMaker;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static readonly FieldInfo BreakableShieldOwnerField =
            AccessTools.Field(typeof(BreakableShieldController), "ownerPlayer");

        [ThreadStatic] private static int clientAuthoritativeBulletClearDepth;

        private const int OwnedClientBlinkIteratorCapacity = 64;

        private static readonly HashSet<object> ownedClientBlinkIterators = new HashSet<object>();

        private sealed class ClientBulletContactState
        {
            public uint id;
            public bool isBlocker;
            public bool isPlayerBullet;
            public int preHitHealth;
        }

        private sealed class ClientExplosionCaptureState
        {
            public bool active;
            public PlayerExplosionSource previous;
        }

        [ThreadStatic] private static int clientProjectileRoomTargetsDepth;

        private readonly List<AIActor> clientProjectileRoomTargetsScratch = new List<AIActor>();

        private static readonly Dictionary<Type, FieldInfo> iteratorProjectileOwnerFields =
            new Dictionary<Type, FieldInfo>();

        private static readonly FieldInfo OrbitalCurrentTargetField =
            AccessTools.Field(typeof(PlayerOrbital), "m_currentTarget");

        private static readonly FieldInfo OrbitalRetargetTimerField =
            AccessTools.Field(typeof(PlayerOrbital), "m_retargetTimer");

        private static readonly FieldInfo OrbitalFollowerCurrentTargetField =
            AccessTools.Field(typeof(PlayerOrbitalFollower), "m_currentTarget");

        private static readonly FieldInfo OrbitalFollowerRetargetTimerField =
            AccessTools.Field(typeof(PlayerOrbitalFollower), "m_retargetTimer");

        private static readonly FieldInfo HoveringGunOwnerField =
            AccessTools.Field(typeof(HoveringGunController), "m_owner");

        private static readonly FieldInfo ShootVolleyObjectPlayerField =
            AccessTools.Field(typeof(ShootVolleyFromObjectSynergyProcessor), "m_player");

        private static readonly FieldInfo AmbientSynergyGunField =
            AccessTools.Field(typeof(AmbientProjectileSynergyProcessor), "m_gun");

        private static readonly FieldInfo CompanionControllerOwnerField =
            AccessTools.Field(typeof(CompanionController), "m_owner");

        private const byte ClientShootableProjectileHitTrapAction = 0xBE;

        private static void ClientScopedBulletDieInAirPrefix(Projectile __instance, ref uint __state)
        {
            __state = 0u;
            EtgMultiplayerPlugin plugin = Instance;
            uint id;
            if (clientAuthoritativeBulletClearDepth > 0
                && plugin != null
                && plugin.IsClient
                && plugin.sessionStarted
                && __instance != null
                && plugin.projectilesState.remoteProjectileIds.TryGetValue(__instance, out id))
            {
                __state = id;
            }
        }

        private static void ClientScopedBulletDieInAirPostfix(Projectile __instance, bool killedEarly, uint __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__state != 0u
                && plugin != null
                && plugin.IsClient
                && !plugin.projectilesState.remoteProjectileIds.ContainsKey(__instance))
            {
                plugin.QueueProjectileContact(__state, killedEarly);
            }
        }

        private static void ClientBulletClearScopeFinalizer(bool __state)
        {
            if (__state && clientAuthoritativeBulletClearDepth > 0)
            {
                clientAuthoritativeBulletClearDepth--;
            }
        }

        private static void ClientReloadBlankUpdatePrefix(Gun __instance, ref bool __state)
        {
            __state = false;
            EtgMultiplayerPlugin plugin = Instance;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (plugin == null || __instance == null) return;
            if (MasteryHiddenFloorRules.ShouldScopeClientReloadBlankUpdate(
                plugin.IsClient,
                plugin.sessionStarted,
                __instance.IsReloading,
                __instance.blankDuringReload,
                __instance.reflectDuringReload,
                primary != null && __instance.CurrentOwner == primary))
            {
                clientAuthoritativeBulletClearDepth++;
                __state = true;
            }
        }

        private static void ClientBlinkBulletClearStartPostfix(PlayerController __instance, System.Collections.IEnumerator __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted || __result == null) return;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (primary == null || __instance != primary) return;
            if (ownedClientBlinkIterators.Count >= OwnedClientBlinkIteratorCapacity)
                ownedClientBlinkIterators.Clear();
            ownedClientBlinkIterators.Add(__result);
        }

        private static void ClientBlinkBulletClearPrefix(object __instance, ref bool __state)
        {
            __state = false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted || __instance == null) return;
            bool owned = ownedClientBlinkIterators.Contains(__instance);
            if (MasteryHiddenFloorRules.ShouldScopeClientBlinkBulletClear(
                plugin.IsClient, plugin.sessionStarted, owned))
            {
                clientAuthoritativeBulletClearDepth++;
                __state = true;
            }
        }

        private static void ClientBlinkBulletClearPostfix(object __instance, bool __result)
        {
            if (!__result && __instance != null)
                ownedClientBlinkIterators.Remove(__instance);
        }

        private static void ClientExplosionBulletDeletionPrefix(ref bool __state)
        {
            __state = false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            if (MasteryHiddenFloorRules.ShouldScopeClientExplosionBulletDeletion(
                plugin.IsClient, plugin.sessionStarted))
            {
                clientAuthoritativeBulletClearDepth++;
                __state = true;
            }
        }

        private static void ClientBeamBulletClearPrefix(Projectile __instance, Projectile __0, ref bool __state)
        {
            __state = false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (MasteryHiddenFloorRules.ShouldScopeClientBeamBulletClear(
                plugin.IsClient,
                plugin.sessionStarted,
                __instance != null && plugin.projectilesState.remoteProjectileIds.ContainsKey(__instance),
                primary != null && __0 != null && __0.Owner == primary))
            {
                clientAuthoritativeBulletClearDepth++;
                __state = true;
            }
        }

        private static void ClientInstantAllBulletClearPrefix(InstantlyDamageAllProjectile __instance, ref bool __state)
        {
            __state = false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (MasteryHiddenFloorRules.ShouldScopeClientInstantAllBulletClear(
                plugin.IsClient, plugin.sessionStarted, primary != null && __instance.Owner == primary))
            {
                clientAuthoritativeBulletClearDepth++;
                __state = true;
            }
        }

        private static int clientActiveShieldClearDepth;

        private static void ClientActiveShieldBulletClearPrefix(ActiveShieldItem __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted || __instance == null) return;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (primary != null && __instance.LastOwner == primary
                && !primary.HasActiveBonusSynergy(CustomSynergyType.MIRROR_SHIELD))
            {
                clientAuthoritativeBulletClearDepth++;
                clientActiveShieldClearDepth++;
            }
        }

        private static void ClientActiveShieldBulletClearFinalizer()
        {
            if (clientActiveShieldClearDepth > 0)
            {
                clientActiveShieldClearDepth--;
                if (clientAuthoritativeBulletClearDepth > 0) clientAuthoritativeBulletClearDepth--;
            }
        }

        private static void ClientCreateRemoteProjectileShootablePostfix(
            EtgMultiplayerPlugin __instance, NetworkProjectile state, bool __result)
        {
            if (!__result || __instance == null || !__instance.IsClient || !__instance.sessionStarted
                || state == null || state.projectile == null)
            {
                return;
            }
            EnemyState owner;
            bool liveOwner = __instance.enemyStates.TryGetValue(state.owner, out owner) && owner.actor != null;
            Projectile prefab = liveOwner ? __instance.ResolveProjectilePrefab(state, owner) : null;
            if (prefab == null) prefab = __instance.ResolveProjectilePrefab(state, null);
            ProjectileResourceKey key;
            if (prefab == null && __instance.ResolveResourceKey(state, out key))
            {
                __instance.projectilesState.enemyBulletTemplates.TryGetValue(key, out prefab);
            }
            if (prefab == null) return;
            if (MasteryHiddenFloorRules.ShouldRestoreClientShootableEnemyProjectileCollision(
                __instance.IsClient,
                __instance.sessionStarted,
                prefab.collidesWithProjectiles,
                prefab.collidesOnlyWithPlayerProjectiles,
                prefab is RobotechProjectile,
                prefab.projectileHitHealth))
            {
                state.projectile.collidesWithProjectiles = true;
                state.projectile.collidesOnlyWithPlayerProjectiles = true;
                state.projectile.projectileHitHealth = prefab.projectileHitHealth;
                state.projectile.UpdateCollisionMask();
            }
        }

        private static class OrbitalCollisionHooks
        {
            private static void ClientOrbitalShieldOrShootableContactPrefix(
                Projectile __instance, CollisionData rigidbodyCollision, ref ClientBulletContactState __state)
            {
                __state = null;
                EtgMultiplayerPlugin plugin = Instance;
                if (plugin == null || !plugin.IsClient || !plugin.sessionStarted
                    || __instance == null || rigidbodyCollision == null || rigidbodyCollision.OtherRigidbody == null)
                {
                    return;
                }
                uint id;
                if (!plugin.projectilesState.remoteProjectileIds.TryGetValue(__instance, out id) || id == 0u) return;
                SpeculativeRigidbody other = rigidbodyCollision.OtherRigidbody;
                PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
                if (primary == null) return;

                PlayerOrbital orbital = other.GetComponent<PlayerOrbital>();
                bool isLocalOrbital = orbital != null && orbital.Owner == primary;
                BreakableShieldController shield = other.GetComponent<BreakableShieldController>();
                PlayerController shieldOwner = shield != null && BreakableShieldOwnerField != null
                    ? BreakableShieldOwnerField.GetValue(shield) as PlayerController : null;
                bool isLocalShield = shieldOwner != null && shieldOwner == primary;

                if (MasteryHiddenFloorRules.ShouldForwardClientBlockerBulletContact(
                    plugin.IsClient, plugin.sessionStarted, true, isLocalOrbital, isLocalShield))
                {
                    ClientBulletContactState blockerState = new ClientBulletContactState();
                    blockerState.id = id;
                    blockerState.isBlocker = true;
                    __state = blockerState;
                    return;
                }

                Projectile otherProj = other.projectile;
                if (MasteryHiddenFloorRules.ShouldForwardClientShootableProjectileHit(
                    plugin.IsClient,
                    plugin.sessionStarted,
                    true,
                    __instance.collidesWithProjectiles,
                    otherProj != null && otherProj.Owner == primary))
                {
                    ClientBulletContactState hitState = new ClientBulletContactState();
                    hitState.id = id;
                    hitState.isPlayerBullet = true;
                    hitState.preHitHealth = __instance.projectileHitHealth;
                    __state = hitState;
                }
        }

        private static void ClientOrbitalShieldOrShootableContactPostfix(
            Projectile __instance, ClientBulletContactState __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || __state == null || __state.id == 0u) return;
            bool destroyed = __instance == null || !plugin.projectilesState.remoteProjectileIds.ContainsKey(__instance);
            if (__state.isBlocker)
            {
                if (destroyed)
                {
                    plugin.QueueProjectileContact(__state.id, false);
                }
                return;
            }
            if (__state.isPlayerBullet)
            {
                if (destroyed)
                {
                    plugin.QueueProjectileContact(__state.id, true);
                    return;
                }
                int delta = __state.preHitHealth - __instance.projectileHitHealth;
                if (delta > 0)
                {
                    if (delta > 4) delta = 4;
                    plugin.SendCustomEnvironmentTrapRequest(
                        unchecked((int)__state.id), new Vector2(delta, 0f), ClientShootableProjectileHitTrapAction);
                }
            }
        }

        }

        private static bool ApplyClientShootableProjectileHitTrapPrefix(
            EtgMultiplayerPlugin __instance, int id, int slot, uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            int damageSteps = Mathf.RoundToInt(position.x);
            if (__instance == null || !MasteryHiddenFloorRules.IsClientShootableProjectileHitTrapRequest(
                !__instance.IsClient && __instance.hosting,
                __instance.sessionStarted,
                direction,
                ClientShootableProjectileHitTrapAction,
                id,
                damageSteps))
            {
                return true;
            }
            Peer remote;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || gm == null || gm.Dungeon == null || gm.Dungeon.data == null)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            uint projId = unchecked((uint)id);
            NetworkProjectile state;
            if (__instance.projectilesState.hostProjectiles.TryGetValue(projId, out state)
                && state != null && state.projectile != null)
            {
                state.projectile.projectileHitHealth -= damageSteps;
                if (state.projectile.projectileHitHealth < 0)
                {
                    __instance.RetireHostProjectileAfterNativeDeath(projId, false, true);
                }
                __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
                return false;
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
            return false;
        }

        private static bool ClientScopedGetActiveEnemiesPrefix(RoomHandler __instance, ref List<AIActor> __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (clientProjectileRoomTargetsDepth > 0
                && plugin != null
                && plugin.IsClient
                && plugin.sessionStarted
                && __instance != null)
            {
                __result = plugin.PlayerReplicaRoomTargets(__instance, plugin.clientProjectileRoomTargetsScratch);
                return false;
            }
            return true;
        }

        private static bool ClientScopedGetActiveEnemiesOutPrefix(RoomHandler __instance, ref List<AIActor> __1)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (clientProjectileRoomTargetsDepth > 0
                && plugin != null
                && plugin.IsClient
                && plugin.sessionStarted
                && __instance != null)
            {
                if (__1 == null) __1 = new List<AIActor>();
                plugin.PlayerReplicaRoomTargets(__instance, __1);
                return false;
            }
            return true;
        }

        private static void ClientProjectileTargetsScopeFinalizer(bool __state)
        {
            if (__state && clientProjectileRoomTargetsDepth > 0)
            {
                clientProjectileRoomTargetsDepth--;
            }
        }

        private static Projectile ResolveIteratorProjectileOwner(object iterator)
        {
            if (iterator == null) return null;
            Type iterType = iterator.GetType();
            FieldInfo cached;
            if (!iteratorProjectileOwnerFields.TryGetValue(iterType, out cached))
            {
                FieldInfo[] fields = iterType.GetFields(
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                for (int i = 0; i < fields.Length; i++)
                {
                    if (typeof(Projectile).IsAssignableFrom(fields[i].FieldType))
                    {
                        cached = fields[i];
                        break;
                    }
                }
                iteratorProjectileOwnerFields[iterType] = cached;
            }
            return cached != null ? cached.GetValue(iterator) as Projectile : null;
        }

        private static void ClientProjectileIteratorTargetsPrefix(object __instance, ref bool __state)
        {
            __state = false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            Projectile proj = ResolveIteratorProjectileOwner(__instance);
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (MasteryHiddenFloorRules.ShouldScopeClientProjectileRoomTargets(
                plugin.IsClient,
                plugin.sessionStarted,
                primary != null && proj != null && proj.Owner == primary))
            {
                clientProjectileRoomTargetsDepth++;
                __state = true;
            }
        }

        private static void ClientProjectileTargetsPrefix(Projectile __instance, ref bool __state)
        {
            __state = false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (MasteryHiddenFloorRules.ShouldScopeClientProjectileRoomTargets(
                plugin.IsClient,
                plugin.sessionStarted,
                primary != null && __instance.Owner == primary))
            {
                clientProjectileRoomTargetsDepth++;
                __state = true;
            }
        }

        private static void ClientBounceTrackTargetsPrefix(Projectile __0, ref bool __state)
        {
            __state = false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __0 == null) return;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (MasteryHiddenFloorRules.ShouldScopeClientProjectileRoomTargets(
                plugin.IsClient,
                plugin.sessionStarted,
                primary != null && __0.Owner == primary))
            {
                clientProjectileRoomTargetsDepth++;
                __state = true;
            }
        }

        private static void ClientBasicBeamHomingTargetsPrefix(BasicBeamController __instance, bool __3, ref bool __state)
        {
            __state = false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (MasteryHiddenFloorRules.ShouldScopeClientBeamRoomTargets(
                plugin.IsClient,
                plugin.sessionStarted,
                primary != null && __instance.Owner == primary,
                __3))
            {
                clientProjectileRoomTargetsDepth++;
                __state = true;
            }
        }

        private static void ClientAutoLockBeamTargetsPrefix(BeamController __instance, ref bool __state)
        {
            __state = false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (MasteryHiddenFloorRules.ShouldScopeClientProjectileRoomTargets(
                plugin.IsClient,
                plugin.sessionStarted,
                primary != null && __instance.Owner == primary))
            {
                clientProjectileRoomTargetsDepth++;
                __state = true;
            }
        }

        private static void ClientSharkExplosiveCapturePrefix(
            SharkProjectile __instance, ref ClientExplosionCaptureState __state)
        {
            __state = null;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (MasteryHiddenFloorRules.ShouldCaptureClientSharkExplosion(
                plugin.IsClient,
                plugin.sessionStarted,
                primary != null && __instance.Owner == primary,
                primary != null && primary.HasActiveBonusSynergy(CustomSynergyType.EXPLOSIVE_SHARKS)))
            {
                ClientExplosionCaptureState state = new ClientExplosionCaptureState();
                state.active = true;
                state.previous = pendingPlayerExplosionSource;
                pendingPlayerExplosionSource = CapturePlayerExplosionSource(__instance);
                __state = state;
            }
        }

        private static void ClientSharkExplosiveCaptureFinalizer(ClientExplosionCaptureState __state)
        {
            if (__state != null && __state.active)
            {
                pendingPlayerExplosionSource = __state.previous;
            }
        }

        private static bool ClientTigerMaybeEatPrefix(TigerProjectile __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.IsClient && plugin.sessionStarted)
            {
                return false;
            }
            return true;
        }

        private static bool ClientAngryBulletsImpactPrefix(
            ModifyProjectileOnEnemyImpact __instance, Projectile __0, SpeculativeRigidbody __1, bool __2)
        {
            EtgMultiplayerPlugin plugin = Instance;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (plugin == null
                || !MasteryHiddenFloorRules.ShouldOverrideClientProjectileImpactSeek(
                    plugin.IsClient,
                    plugin.sessionStarted,
                    __instance != null && __instance.ApplyRandomBounceOffEnemy,
                    primary != null && __0 != null && __0.Owner == primary,
                    __1 != null && __1.aiActor != null && __1.aiActor.ParentRoom == null))
            {
                return true;
            }
            PierceProjModifier pierce = __0.gameObject.GetOrAddComponent<PierceProjModifier>();
            pierce.penetratesBreakables = true;
            pierce.penetration++;
            HomingModifier homing = __0.gameObject.GetComponent<HomingModifier>();
            if (homing != null)
            {
                homing.AngularVelocity *= 0.75f;
            }
            Vector2 dirVec = UnityEngine.Random.insideUnitCircle;
            float chance = __instance.ChanceToSeekEnemyOnBounce;
            Gun possibleSourceGun = __0.PossibleSourceGun;
            if (__instance.NormalizeAcrossFireRate && possibleSourceGun != null && possibleSourceGun.DefaultModule != null)
            {
                float fireRate = 1f / possibleSourceGun.DefaultModule.cooldownTime;
                if (possibleSourceGun.Volley != null && possibleSourceGun.Volley.UsesShotgunStyleVelocityRandomizer)
                {
                    fireRate *= Mathf.Max(1, possibleSourceGun.Volley.projectiles.Count);
                }
                chance = Mathf.Clamp01(__instance.ActivationsPerSecond / fireRate);
                chance = Mathf.Max(__instance.MinActivationChance, chance);
            }
            if (UnityEngine.Random.value < chance)
            {
                RoomHandler room = __1.UnitCenter.GetAbsoluteRoom();
                if (room != null)
                {
                    List<AIActor> candidates = plugin.PlayerReplicaRoomTargets(
                        room, plugin.clientProjectileRoomTargetsScratch);
                    AIActor closest = null;
                    float bestSqr = float.MaxValue;
                    for (int i = 0; i < candidates.Count; i++)
                    {
                        AIActor candidate = candidates[i];
                        if (candidate == null || candidate == __1.aiActor || candidate.IsGone
                            || candidate.healthHaver == null || candidate.healthHaver.IsDead
                            || !candidate.healthHaver.IsVulnerable)
                        {
                            continue;
                        }
                        float sqr = (candidate.CenterPosition - __1.UnitCenter).sqrMagnitude;
                        if (sqr < bestSqr)
                        {
                            bestSqr = sqr;
                            closest = candidate;
                        }
                    }
                    if (closest != null)
                    {
                        dirVec = closest.CenterPosition - __0.transform.position.XY();
                    }
                }
            }
            __0.SendInDirection(dirVec, false);
            return false;
        }

        private static bool ClientScopedGetNearestEnemyPrefix(
            RoomHandler __instance, Vector2 __0, ref float __1, bool __2, bool __3, ref AIActor __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (clientProjectileRoomTargetsDepth > 0
                && plugin != null
                && plugin.IsClient
                && plugin.sessionStarted
                && __instance != null)
            {
                __1 = float.MaxValue;
                __result = null;
                List<AIActor> targets = plugin.PlayerReplicaRoomTargets(
                    __instance, plugin.clientProjectileRoomTargetsScratch);
                for (int i = 0; i < targets.Count; i++)
                {
                    AIActor a = targets[i];
                    if (a == null || a.IsGone || a.healthHaver == null) continue;
                    if ((!__2 && a.healthHaver.IsBoss) || (__3 && a.healthHaver.IsDead)) continue;
                    float dist = Vector2.Distance(__0, a.CenterPosition);
                    if (dist < __1)
                    {
                        __1 = dist;
                        __result = a;
                    }
                }
                return false;
            }
            return true;
        }

        private static bool ClientScopedHasActiveEnemiesPrefix(RoomHandler __instance, ref bool __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (clientReplicaHasActiveEnemiesDepth > 0
                && plugin != null
                && plugin.IsClient
                && plugin.sessionStarted
                && __instance != null)
            {
                List<AIActor> targets = plugin.PlayerReplicaRoomPresence(
                    __instance, plugin.clientProjectileRoomTargetsScratch);
                bool found = false;
                for (int i = 0; i < targets.Count; i++)
                {
                    AIActor a = targets[i];
                    if (a != null && !a.IsGone && a.healthHaver != null && !a.healthHaver.IsDead)
                    {
                        found = true;
                        break;
                    }
                }
                __result = found;
                return false;
            }
            return true;
        }

        private static AIActor FindNearestOrbitalReplicaTarget(
            EtgMultiplayerPlugin plugin, RoomHandler room, Vector2 origin)
        {
            List<AIActor> targets = plugin.PlayerReplicaRoomTargets(
                room, plugin.clientProjectileRoomTargetsScratch);
            AIActor best = null;
            float bestDist = -1f;
            for (int i = 0; i < targets.Count; i++)
            {
                AIActor actor = targets[i];
                if (actor == null || actor.IsGone || !actor.IsWorthShootingAt
                    || actor.specRigidbody == null || actor.healthHaver == null || actor.healthHaver.IsDead)
                {
                    continue;
                }
                float dist = Vector2.Distance(origin, actor.specRigidbody.UnitCenter);
                if (best == null || dist < bestDist)
                {
                    best = actor;
                    bestDist = dist;
                }
            }
            return best;
        }

        private static bool ClientPlayerOrbitalAcquireTargetPrefix(PlayerOrbital __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            RoomHandler room = (__instance != null && __instance.Owner != null) ? __instance.Owner.CurrentRoom : null;
            if (!MasteryHiddenFloorRules.ShouldOverrideClientOrbitalAcquireTarget(
                plugin != null && plugin.IsClient,
                plugin != null && plugin.sessionStarted,
                primary != null && __instance != null && __instance.Owner == primary,
                room != null))
            {
                return true;
            }
            if (OrbitalRetargetTimerField != null) OrbitalRetargetTimerField.SetValue(__instance, 0.25f);
            AIActor target = FindNearestOrbitalReplicaTarget(plugin, room, __instance.transform.position.XY());
            if (OrbitalCurrentTargetField != null) OrbitalCurrentTargetField.SetValue(__instance, target);
            return false;
        }

        private static bool ClientPlayerOrbitalFollowerAcquireTargetPrefix(PlayerOrbitalFollower __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            PlayerController owner = __instance != null && OrbitalFollowerOwnerField != null
                ? OrbitalFollowerOwnerField.GetValue(__instance) as PlayerController : null;
            RoomHandler room = owner != null ? owner.CurrentRoom : null;
            if (!MasteryHiddenFloorRules.ShouldOverrideClientOrbitalAcquireTarget(
                plugin != null && plugin.IsClient,
                plugin != null && plugin.sessionStarted,
                primary != null && owner == primary,
                room != null))
            {
                return true;
            }
            if (OrbitalFollowerRetargetTimerField != null)
            {
                OrbitalFollowerRetargetTimerField.SetValue(__instance, 0.25f);
            }
            AIActor target = FindNearestOrbitalReplicaTarget(plugin, room, __instance.transform.position.XY());
            if (OrbitalFollowerCurrentTargetField != null) OrbitalFollowerCurrentTargetField.SetValue(__instance, target);
            return false;
        }

        private static void ClientHoveringGunTargetsPrefix(HoveringGunController __instance, ref bool __state)
        {
            __state = false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return;
            PlayerController owner = HoveringGunOwnerField != null
                ? HoveringGunOwnerField.GetValue(__instance) as PlayerController : null;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (MasteryHiddenFloorRules.ShouldScopeClientNearestEnemyLookup(
                plugin.IsClient, plugin.sessionStarted, primary != null && owner == primary))
            {
                clientProjectileRoomTargetsDepth++;
                __state = true;
            }
        }

        private static void ClientShootOnGunfireTargetsPrefix(Projectile __0, ref bool __state)
        {
            __state = false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (MasteryHiddenFloorRules.ShouldScopeClientNearestEnemyLookup(
                plugin.IsClient, plugin.sessionStarted, primary != null && __0 != null && __0.Owner == primary))
            {
                clientProjectileRoomTargetsDepth++;
                __state = true;
            }
        }

        private static void ClientShootVolleyFromObjectTargetsPrefix(
            ShootVolleyFromObjectSynergyProcessor __instance, ref bool __state)
        {
            __state = false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return;
            PlayerController owner = ShootVolleyObjectPlayerField != null
                ? ShootVolleyObjectPlayerField.GetValue(__instance) as PlayerController : null;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (MasteryHiddenFloorRules.ShouldScopeClientNearestEnemyLookup(
                plugin.IsClient, plugin.sessionStarted, primary != null && (owner == null || owner == primary)))
            {
                clientProjectileRoomTargetsDepth++;
                __state = true;
            }
        }

        private static void ClientRadialBurstNearestTargetsPrefix(ref bool __state)
        {
            __state = false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            if (MasteryHiddenFloorRules.ShouldScopeClientNearestEnemyLookup(
                plugin.IsClient, plugin.sessionStarted, true))
            {
                clientProjectileRoomTargetsDepth++;
                __state = true;
            }
        }

        private static void ClientAmbientSynergyTargetsPrefix(
            AmbientProjectileSynergyProcessor __instance, ref bool __state)
        {
            __state = false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return;
            Gun gun = AmbientSynergyGunField != null ? AmbientSynergyGunField.GetValue(__instance) as Gun : null;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (MasteryHiddenFloorRules.ShouldScopeClientAmbientSynergyTargets(
                plugin.IsClient,
                plugin.sessionStarted,
                primary != null && gun != null && gun.CurrentOwner == primary))
            {
                clientProjectileRoomTargetsDepth++;
                clientReplicaHasActiveEnemiesDepth++;
                __state = true;
            }
        }

        private static void ClientAmbientSynergyTargetsFinalizer(bool __state)
        {
            if (__state)
            {
                if (clientProjectileRoomTargetsDepth > 0) clientProjectileRoomTargetsDepth--;
                if (clientReplicaHasActiveEnemiesDepth > 0) clientReplicaHasActiveEnemiesDepth--;
            }
        }

        private static void CompanionProjectileOwnerNamePostfix(CompanionController __instance, Projectile __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || __0 == null) return;
            PlayerController owner = CompanionControllerOwnerField != null
                ? CompanionControllerOwnerField.GetValue(__instance) as PlayerController
                : (__instance.aiActor != null ? __instance.aiActor.CompanionOwner : null);
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (MasteryHiddenFloorRules.ShouldAttributeCompanionProjectileToPrimaryPlayer(
                plugin.sessionStarted,
                primary != null && owner == primary,
                __0 != null))
            {
                __0.OwnerName = "primaryplayer";
            }
        }

        private static void CompanionBeamOwnerNamePrefix(BasicBeamController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || __instance.projectile == null) return;
            AIActor ownerActor = __instance.Owner as AIActor;
            if (ownerActor == null) return;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (MasteryHiddenFloorRules.ShouldAttributeCompanionProjectileToPrimaryPlayer(
                plugin.sessionStarted,
                primary != null && ownerActor.CompanionOwner == primary,
                __instance.projectile != null))
            {
                __instance.projectile.OwnerName = "primaryplayer";
            }
        }

        private static void ClientCompanionBehaviorRoomTargetsPrefix(BehaviorBase __instance, ref bool __state)
        {
            __state = false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || BehaviorBaseAiActorField == null) return;
            AIActor actor = BehaviorBaseAiActorField.GetValue(__instance) as AIActor;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (MasteryHiddenFloorRules.ShouldScopeClientCompanionRoomTargets(
                plugin.IsClient,
                plugin.sessionStarted,
                primary != null && actor != null && actor.CompanionOwner == primary))
            {
                clientProjectileRoomTargetsDepth++;
                __state = true;
            }
        }
    }
}
