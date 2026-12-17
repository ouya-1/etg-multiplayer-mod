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
        private static readonly FieldInfo BoomerangThrowerField =
            AccessTools.Field(typeof(BoomerangProjectile), "throwerPlayer");

        private static readonly FieldInfo SpawnOnReloadGunField =
            AccessTools.Field(typeof(SpawnObjectOnReloadPressed), "m_gun");

        private static readonly FieldInfo BasicBeamBonesField =
            AccessTools.Field(typeof(BasicBeamController), "m_bones");

        private static readonly FieldInfo BasicBeamDistanceField =
            AccessTools.Field(typeof(BasicBeamController), "m_currentBeamDistance");

        private static readonly MethodInfo BasicBeamGetBonePosMethod =
            AccessTools.Method(typeof(BasicBeamController), "GetBonePosition");

        private static readonly FieldInfo KthuliberSoulEnemyField =
            AccessTools.Field(typeof(KthuliberProjectileController), "m_soulEnemy");

        private static readonly FieldInfo MicroCuccoOwnerField =
            AccessTools.Field(typeof(MicroCuccoController), "m_owner");

        private static readonly FieldInfo MicroCuccoTargetField =
            AccessTools.Field(typeof(MicroCuccoController), "m_target");

        private static readonly Func<KiPulseItem, int> KiPulseActivated = BuildKiPulseActivatedGetter();

        private static readonly MethodInfo KiPulseActivateMethod =
            AccessTools.Method(typeof(KiPulseItem), "Activate", Type.EmptyTypes);

        private const byte TrailZoneFireTrapAction = 0xCB;

        private const byte BoomerangStunTrapAction = 0xCA;

        private const byte HeatRingIgniteTrapAction = 0xC9;

        private const byte GoopLineInteractTrapAction = 0xC8;

        private const byte ClearGoopCircleTrapAction = 0xC7;

        private const byte CheeseWheelEatEnemyTrapAction = 0xC6;

        private const byte AppliesGoopDoerTrapAction = 0xC5;

        private const byte BlackRevolverRedirectTrapAction = 0xC4;

        private sealed class TrailsGoopCollisionFxTailState
        {
            public int clientBeamGoopFloor = int.MinValue;
            public readonly Dictionary<int, float> clientBeamGoopLastSentAt = new Dictionary<int, float>();
            public readonly List<Vector2> clientBeamGoopScratchBones = new List<Vector2>();
            public int clientGoopDoerFloor = int.MinValue;
            public readonly HashSet<int> clientGoopDoerSentEnemies = new HashSet<int>();
        }

        private readonly TrailsGoopCollisionFxTailState trailsGoopCollisionFxTailState = new TrailsGoopCollisionFxTailState();

        private int clientBlackRevolverFloor = int.MinValue;

        private readonly HashSet<uint> clientBlackRevolverRedirectedIds = new HashSet<uint>();

        private static void ClientComplexTrailedSpawnsPrefix(ref Vector2 __1, out Vector2 __state)
        {
            __state = __1;
        }

        private static void ClientComplexTrailedSpawnsPostfix(
            ComplexProjectileModifier __instance,
            Projectile __0,
            ref Vector2 __1,
            Vector2 __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || __0 == null) return;
            PlayerController owner = ComplexProjPlayerField != null
                ? ComplexProjPlayerField.GetValue(__instance) as PlayerController : null;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool isLocal = owner != null && owner == primary && __0.Owner == primary;
            float moved = Vector2.Distance(__state, __1);
            if (!MasteryHiddenFloorRules.ShouldForwardClientComplexTrailDamage(
                plugin.IsClient,
                plugin.sessionStarted,
                isLocal,
                __instance.TrailedObjectSpawnDistance,
                moved))
            {
                return;
            }
            RoomHandler room = owner.CurrentRoom ?? __1.GetAbsoluteRoom();
            if (room == null) return;
            Vector2 delta = __1 - __state;
            float step = __instance.TrailedObjectSpawnDistance;
            int count = Mathf.Min(16, Mathf.Max(1, Mathf.RoundToInt(moved / step)));
            Vector2 dir = delta.sqrMagnitude > 0.0001f ? delta.normalized : Vector2.right;
            for (int i = 1; i <= count; i++)
            {
                Vector2 pt = __state + dir * (step * (float)i);
                plugin.QueueClientRoomReplicaDamage(
                    room, pt + new Vector2(-0.5f, -1f), 0.75f, 5f, CoreDamageTypes.None, false, null);
            }
        }

        private static void ClientBloodthirstPostMovementPostfix(Bloodthirst __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || !GameManager.HasInstance) return;
            PlayerController owner = BloodthirstPlayerField != null
                ? BloodthirstPlayerField.GetValue(__instance) as PlayerController : null;
            PlayerController primary = GameManager.Instance.PrimaryPlayer;
            BloodthirstSettings opts = GameManager.Instance.BloodthirstOptions;
            float radius = opts != null ? opts.Radius : 0f;
            float dps = opts != null ? opts.DamagePerSecond : 0f;
            if (!MasteryHiddenFloorRules.ShouldForwardClientBloodthirstAura(
                plugin.IsClient,
                plugin.sessionStarted,
                owner != null && owner == primary && owner.CurrentRoom != null,
                owner != null && owner.IsGhost,
                owner != null && owner.IsStealthed,
                Dungeon.IsGenerating,
                BraveTime.DeltaTime,
                radius,
                dps))
            {
                return;
            }
            if (plugin.clientBloodthirstFloor != plugin.myFloor)
            {
                plugin.clientBloodthirstFloor = plugin.myFloor;
                plugin.clientBloodthirstPendingDamage.Clear();
                plugin.clientBloodthirstLastFlushAt.Clear();
                plugin.clientBloodthirstHitAt.Clear();
            }
            List<AIActor> targets = plugin.PlayerReplicaRoomTargets(owner.CurrentRoom, plugin.clientItemReplicaTargets);
            float sqrRadius = radius * radius;
            float frameDamage = dps * BraveTime.DeltaTime;
            float now = Time.unscaledTime;
            for (int i = 0; i < targets.Count; i++)
            {
                AIActor actor = targets[i];
                if (actor == null || !actor.CanBeBloodthirsted || actor.IsGone
                    || actor.healthHaver == null || actor.healthHaver.IsDead)
                {
                    continue;
                }
                if ((actor.CenterPosition - owner.CenterPosition).sqrMagnitude >= sqrRadius) continue;
                int id;
                EnemyState enemy;
                if (!plugin.TryFindEnemy(actor.healthHaver, out id, out enemy) || enemy.floor != plugin.myFloor) continue;
                float acc;
                if (!plugin.clientBloodthirstPendingDamage.TryGetValue(id, out acc)) acc = 0f;
                acc += frameDamage;
                float lastFlush;
                if (!plugin.clientBloodthirstLastFlushAt.TryGetValue(id, out lastFlush)) lastFlush = -999f;
                if (MasteryHiddenFloorRules.ShouldFlushAuraAccumulatedDamage(acc, now - lastFlush, 1.0f, 0.2f, 0.05f))
                {
                    plugin.clientBloodthirstPendingDamage[id] = 0f;
                    plugin.clientBloodthirstLastFlushAt[id] = now;
                    plugin.clientBloodthirstHitAt[id] = now;
                    plugin.QueueEnemyHit(id, enemy, acc, Vector2.zero, CoreDamageTypes.None,
                        DamageCategory.Normal, false, null, false, EnemyHitNativePlayerInstantEffect);
                }
                else
                {
                    plugin.clientBloodthirstPendingDamage[id] = acc;
                }
            }
        }

        private static void ApplyHostFireEffectToActor(
            EtgMultiplayerPlugin plugin,
            AIActor actor,
            int slot,
            GameActorFireEffect fire)
        {
            if (plugin == null || actor == null || fire == null || !actor.IsNormalEnemy || actor.IsHarmlessEnemy) return;
            int prevSlot = plugin.BeginEffectAttributionScope(slot);
            try
            {
                actor.ApplyEffect(fire);
            }
            finally
            {
                plugin.EndEffectAttributionScope(prevSlot);
            }
        }

        private static GameActorFireEffect ResolveStandardFireEffect()
        {
            if (cachedCompanionIgniteFireEffect != null) return cachedCompanionIgniteFireEffect;
            return ResolveCompanionIgniteFireEffect();
        }

        private static void ClientTrailZoneOnSpawnedPostfix(ProjectileTrailDamageZone __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return;
            if (__instance.FireEffect != null && cachedCompanionIgniteFireEffect == null)
            {
                cachedCompanionIgniteFireEffect = __instance.FireEffect;
            }
            if (!MasteryHiddenFloorRules.ShouldSyncClientTrailZone(
                plugin.IsClient, plugin.sessionStarted, __instance.damageToDeal, __instance.AppliesFire))
            {
                return;
            }
            plugin.StartCoroutine(plugin.ClientTrailZoneSyncRoutine(__instance, plugin.myFloor));
        }

        private System.Collections.IEnumerator ClientTrailZoneSyncRoutine(ProjectileTrailDamageZone zone, int startFloor)
        {
            if (zone == null) yield break;
            float elapsed = 0f;
            while (elapsed < zone.delayTime)
            {
                if (!IsClient || !sessionStarted || myFloor != startFloor || zone == null) yield break;
                elapsed += BraveTime.DeltaTime;
                yield return null;
            }
            if (!IsClient || !sessionStarted || myFloor != startFloor || zone == null) yield break;
            if (!MasteryHiddenFloorRules.ShouldSyncClientTrailZone(
                IsClient, sessionStarted, zone.damageToDeal, zone.AppliesFire))
            {
                yield break;
            }
            SpeculativeRigidbody srb = zone.GetComponent<SpeculativeRigidbody>();
            if (srb == null || !PhysicsEngine.HasInstance) yield break;
            List<SpeculativeRigidbody> overlaps = PhysicsEngine.Instance.GetOverlappingRigidbodies(srb);
            if (overlaps == null) yield break;
            for (int i = 0; i < overlaps.Count; i++)
            {
                SpeculativeRigidbody other = overlaps[i];
                if (other == null) continue;
                AIActor actor = other.aiActor ?? other.GetComponent<AIActor>();
                if (actor == null || actor.healthHaver == null || actor.healthHaver.IsDead) continue;
                int id;
                EnemyState enemy;
                if (!TryFindEnemy(actor.healthHaver, out id, out enemy) || enemy.floor != myFloor) continue;
                if (zone.damageToDeal > 0f)
                {
                    QueueEnemyHit(id, enemy, zone.damageToDeal, Vector2.zero, CoreDamageTypes.Fire,
                        DamageCategory.Normal, false, null, false, EnemyHitNativePlayerInstantEffect);
                }
                if (zone.AppliesFire && zone.FireEffect != null && id > 0)
                {
                    SendCustomEnvironmentTrapRequest(id, actor.CenterPosition, TrailZoneFireTrapAction);
                }
            }
        }

        private static bool ApplyTrailZoneFireTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsTrailZoneFireTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, TrailZoneFireTrapAction, id))
            {
                return true;
            }
            Peer remote;
            EnemyState state;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || !__instance.enemyStates.TryGetValue(id, out state) || state == null
                || state.floor != __instance.hostFloorCounter || state.actor == null
                || state.actor.healthHaver == null || state.actor.healthHaver.IsDead
                || ((Vector2)remote.netPos - (Vector2)state.actor.CenterPosition).sqrMagnitude > 4096f)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            ApplyHostFireEffectToActor(__instance, state.actor, slot, ResolveStandardFireEffect());
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static void ClientBoomerangStunPostfix(BoomerangProjectile __instance, CollisionData __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || __0 == null || __0.OtherRigidbody == null) return;
            AIActor actor = __0.OtherRigidbody.aiActor;
            if (actor == null || actor.healthHaver == null || actor.behaviorSpeculator == null) return;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            PlayerController thrower = BoomerangThrowerField != null
                ? BoomerangThrowerField.GetValue(__instance) as PlayerController : null;
            bool isLocal = primary != null && (__instance.Owner == primary || thrower == primary);
            int enemyId = 0;
            EnemyState enemy;
            if (plugin.TryFindEnemy(actor.healthHaver, out enemyId, out enemy) && enemy.floor != plugin.myFloor)
            {
                enemyId = 0;
            }
            if (!MasteryHiddenFloorRules.ShouldSendClientBoomerangStunRequest(
                plugin.IsClient, plugin.sessionStarted, isLocal, enemyId, __instance.StunDuration))
            {
                return;
            }
            int packed = MasteryHiddenFloorRules.PackEnemyIdAndDurationTenths(enemyId, __instance.StunDuration);
            if (packed > 0)
            {
                plugin.SendCustomEnvironmentTrapRequest(packed, actor.CenterPosition, BoomerangStunTrapAction);
            }
        }

        private static bool ApplyBoomerangStunTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsBoomerangStunTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, BoomerangStunTrapAction, id))
            {
                return true;
            }
            int enemyId;
            float duration;
            Peer remote;
            EnemyState state;
            if (!MasteryHiddenFloorRules.TryUnpackEnemyIdAndDurationTenths(id, out enemyId, out duration)
                || __instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || !__instance.enemyStates.TryGetValue(enemyId, out state) || state == null
                || state.floor != __instance.hostFloorCounter || state.actor == null
                || state.actor.healthHaver == null || state.actor.healthHaver.IsDead
                || state.actor.behaviorSpeculator == null
                || ((Vector2)remote.netPos - (Vector2)state.actor.CenterPosition).sqrMagnitude > 4096f)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            if (state.actor.behaviorSpeculator.IsStunned)
            {
                state.actor.behaviorSpeculator.UpdateStun(duration);
            }
            else
            {
                state.actor.behaviorSpeculator.Stun(duration);
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static void ClientHeatRingTriggerPostfix(
            float __0,
            float __1,
            GameActorFireEffect __2,
            tk2dBaseSprite __3)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            if (__2 != null && cachedCompanionIgniteFireEffect == null) cachedCompanionIgniteFireEffect = __2;
            if (!MasteryHiddenFloorRules.ShouldSendClientHeatRingRequest(
                plugin.IsClient, plugin.sessionStarted, __2 != null && __3 != null, __0, __1))
            {
                return;
            }
            int packed = MasteryHiddenFloorRules.PackRadiusAndDurationTenths(__0, __1);
            if (packed > 0)
            {
                plugin.SendCustomEnvironmentTrapRequest(packed, __3.WorldCenter, HeatRingIgniteTrapAction);
            }
        }

        private static void ClientTempRadialIgniterStartPostfix(TemporaryRadialIgniter __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return;
            if (__instance.igniteEffect != null && cachedCompanionIgniteFireEffect == null)
            {
                cachedCompanionIgniteFireEffect = __instance.igniteEffect;
            }
            if (!MasteryHiddenFloorRules.ShouldSendClientHeatRingRequest(
                plugin.IsClient,
                plugin.sessionStarted,
                __instance.igniteEffect != null,
                __instance.Radius,
                __instance.Lifespan))
            {
                return;
            }
            int packed = MasteryHiddenFloorRules.PackRadiusAndDurationTenths(__instance.Radius, __instance.Lifespan);
            if (packed > 0)
            {
                plugin.SendCustomEnvironmentTrapRequest(
                    packed, __instance.transform.position.XY(), HeatRingIgniteTrapAction);
            }
        }

        private static bool ApplyHeatRingIgniteTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsHeatRingIgniteTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, HeatRingIgniteTrapAction, id))
            {
                return true;
            }
            float radius;
            float duration;
            Peer remote;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (!MasteryHiddenFloorRules.TryUnpackRadiusAndDurationTenths(id, out radius, out duration)
                || __instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || ((Vector2)remote.netPos - position).sqrMagnitude > 4096f
                || gm == null || gm.Dungeon == null)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            GameActorFireEffect fire = ResolveStandardFireEffect();
            if (fire != null)
            {
                __instance.StartCoroutine(
                    __instance.HostHeatRingIgniteRoutine(__instance.hostFloorCounter, slot, position, radius, duration, fire));
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private System.Collections.IEnumerator HostHeatRingIgniteRoutine(
            int startFloor,
            int slot,
            Vector2 center,
            float radius,
            float duration,
            GameActorFireEffect fire)
        {
            float elapsed = 0f;
            while (elapsed < duration && !IsClient && hosting && sessionStarted
                && hostFloorCounter == startFloor && fire != null)
            {
                elapsed += BraveTime.DeltaTime;
                RoomHandler room = GameManager.HasInstance && GameManager.Instance.Dungeon != null
                    && GameManager.Instance.Dungeon.data != null
                    ? GameManager.Instance.Dungeon.data.GetAbsoluteRoomFromPosition(
                        center.ToIntVector2(VectorConversions.Floor))
                    : null;
                if (room != null)
                {
                    room.ApplyActionToNearbyEnemies(center, radius, delegate(AIActor actor, float dist)
                    {
                        if (actor != null && actor.healthHaver != null && !actor.healthHaver.IsDead && !actor.IsGone)
                        {
                            ApplyHostFireEffectToActor(this, actor, slot, fire);
                        }
                    });
                }
                yield return null;
            }
        }

        [HarmonyPriority(Priority.Last)]
        private static bool ClientSpawnOnReloadPrefix(
            SpawnObjectOnReloadPressed __instance,
            ref System.Collections.IEnumerator __result)
        {
            if (ClientItemAuthorityPrefix() || __instance == null) return true;
            Gun gun = __instance.GetComponent<Gun>();
            // #196 OnReloadPressed (even full clip): keep the native delayed animation.
            // Client terrain writes remain blocked; the delayed postfix sends the intent.
            if (gun != null && (gun.PickupObjectId == 550 || gun.PickupObjectId == 196)) return true;
            GameObject spawnObject = __instance.SpawnObject;
            if (spawnObject == null || spawnObject.GetComponent<Projectile>() != null) return true;
            bool isGoopOrManaged = (gun != null && gun.PickupObjectId == 196)
                || spawnObject.GetComponent<GoopDoer>() != null
                || spawnObject.GetComponent<DeadlyDeadlyGoopManager>() != null
                || spawnObject.GetComponent<GoopPlaceable>() != null
                || spawnObject.GetComponent<TemporaryRadialIgniter>() != null;
            if (!isGoopOrManaged) return true;
            __result = EmptyItemRoutine();
            return false;
        }

        private static void ClientSpawnOnReloadDoSpawnPostfix(
            SpawnObjectOnReloadPressed __instance,
            PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted || __instance == null || __0 == null)
            {
                return;
            }
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (__0 != primary) return;
            plugin.StartCoroutine(plugin.ClientSpawnOnReloadIgniteRoutine(__instance, primary, plugin.myFloor));
        }

        private System.Collections.IEnumerator ClientSpawnOnReloadIgniteRoutine(
            SpawnObjectOnReloadPressed trigger,
            PlayerController owner,
            int startFloor)
        {
            if (trigger == null) yield break;
            float wait = trigger.DelayTime;
            if (wait > 0f)
            {
                float ela = 0f;
                while (ela < wait)
                {
                    if (!IsClient || !sessionStarted || myFloor != startFloor || trigger == null) yield break;
                    ela += BraveTime.DeltaTime;
                    yield return null;
                }
            }
            if (!IsClient || !sessionStarted || myFloor != startFloor || trigger == null || owner == null) yield break;
            Gun gun = SpawnOnReloadGunField != null ? SpawnOnReloadGunField.GetValue(trigger) as Gun : null;
            if (gun == null || gun.barrelOffset == null) yield break;
            Vector2 p1 = gun.barrelOffset.position.XY();
            Vector2 delta = (gun.barrelOffset.rotation * Vector3.right * 2.5f).XY();
            if (gun.PickupObjectId == 196)
            {
                SendGunGoop(gun, null, GoopWire.GunIgnite, p1, p1 + delta, null);
                yield break;
            }
            float deg = BraveMathCollege.Atan2Degrees(delta);
            int packed = MasteryHiddenFloorRules.PackGoopLineParams(
                MasteryHiddenFloorRules.GoopLineModeIgnite, deg, 2.5f, 2f);
            if (packed > 0)
            {
                SendCustomEnvironmentTrapRequest(packed, p1, GoopLineInteractTrapAction);
            }
        }

        private void SendClientBeamGoopLine(int mode, Vector2 p1, Vector2 p2, float radius)
        {
            Vector2 delta = p2 - p1;
            float len = delta.magnitude;
            if (len <= 0.05f || radius <= 0f) return;
            float deg = BraveMathCollege.Atan2Degrees(delta);
            int packed = MasteryHiddenFloorRules.PackGoopLineParams(mode, deg, len, radius);
            if (packed > 0) SendCustomEnvironmentTrapRequest(packed, p1, GoopLineInteractTrapAction);
        }

        private static void ClientBasicBeamGoopPostfix(BasicBeamController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || __instance.projectile == null) return;
            PlayerController owner = __instance.Owner as PlayerController;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool isLocal = owner != null && owner == primary;
            CoreDamageTypes dt = __instance.projectile.damageTypes;
            bool isIce = (dt & CoreDamageTypes.Ice) != 0;
            bool isFire = (dt & CoreDamageTypes.Fire) != 0;
            bool isElec = (dt & CoreDamageTypes.Electric) != 0;
            if (!isIce && !isFire && !isElec) return;
            if (plugin.trailsGoopCollisionFxTailState.clientBeamGoopFloor != plugin.myFloor)
            {
                plugin.trailsGoopCollisionFxTailState.clientBeamGoopFloor = plugin.myFloor;
                plugin.trailsGoopCollisionFxTailState.clientBeamGoopLastSentAt.Clear();
            }
            int beamKey = __instance.GetInstanceID();
            float now = Time.unscaledTime;
            float lastSent;
            if (!plugin.trailsGoopCollisionFxTailState.clientBeamGoopLastSentAt.TryGetValue(beamKey, out lastSent)) lastSent = -999f;
            if (!MasteryHiddenFloorRules.ShouldSendClientGoopLineRequest(
                plugin.IsClient, plugin.sessionStarted, isLocal, 1f, 1f, now - lastSent, 0.15f))
            {
                return;
            }
            LinkedList<BasicBeamController.BeamBone> rawBones = __instance.m_bones;
            if (rawBones == null || rawBones.Count == 0) return;
            List<Vector2> pts = plugin.trailsGoopCollisionFxTailState.clientBeamGoopScratchBones;
            pts.Clear();
            for (LinkedListNode<BasicBeamController.BeamBone> node = rawBones.First; node != null; node = node.Next)
            {
                BasicBeamController.BeamBone bone = node.Value;
                if (bone == null) continue;
                pts.Add(__instance.GetBonePosition(bone));
            }
            if (pts.Count == 0) return;
            plugin.trailsGoopCollisionFxTailState.clientBeamGoopLastSentAt[beamKey] = now;
            if (pts.Count <= 2)
            {
                if (isIce && __instance.boneType == BasicBeamController.BeamBoneType.Straight)
                {
                    float dist = __instance.ApproximateDistance;
                    if (dist > 0.05f)
                    {
                        Vector2 p2 = pts[0] + BraveMathCollege.DegreesToVector(__instance.transform.eulerAngles.z).normalized * dist;
                        plugin.SendClientBeamGoopLine(MasteryHiddenFloorRules.GoopLineModeFreeze, pts[0], p2, 1f);
                    }
                }
                return;
            }
            int maxSegments = 4;
            int step = Mathf.Max(1, (pts.Count - 1 + maxSegments - 1) / maxSegments);
            for (int i = 0; i < pts.Count - 1; i += step)
            {
                int nextIdx = Mathf.Min(pts.Count - 1, i + step);
                Vector2 a = pts[i];
                Vector2 b = pts[nextIdx];
                if (isIce) plugin.SendClientBeamGoopLine(MasteryHiddenFloorRules.GoopLineModeFreeze, a, b, 1f);
                if (isFire) plugin.SendClientBeamGoopLine(MasteryHiddenFloorRules.GoopLineModeIgnite, a, b, 1f);
                if (isElec) plugin.SendClientBeamGoopLine(MasteryHiddenFloorRules.GoopLineModeElectrify, a, b, 1f);
            }
        }

        private static bool ApplyGoopLineInteractTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsGoopLineInteractTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, GoopLineInteractTrapAction, id))
            {
                return true;
            }
            int mode;
            float deg;
            float length;
            float radius;
            Peer remote;
            if (!MasteryHiddenFloorRules.TryUnpackGoopLineParams(id, out mode, out deg, out length, out radius)
                || __instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || ((Vector2)remote.netPos - position).sqrMagnitude > 4096f)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            Vector2 p2 = position + BraveMathCollege.DegreesToVector(deg) * length;
            if (mode == MasteryHiddenFloorRules.GoopLineModeIgnite)
            {
                DeadlyDeadlyGoopManager.IgniteGoopsLine(position, p2, radius);
            }
            else if (mode == MasteryHiddenFloorRules.GoopLineModeFreeze)
            {
                DeadlyDeadlyGoopManager.FreezeGoopsLine(position, p2, radius);
            }
            else
            {
                DeadlyDeadlyGoopManager.ElectrifyGoopsLine(position, p2, radius);
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static void ClientGunGoopReloadClearPrefix(Gun __instance, out bool __state)
        {
            __state = false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return;
            PlayerController owner = __instance.CurrentOwner as PlayerController;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            __state = MasteryHiddenFloorRules.ShouldSendClientGoopReloadClearRequest(
                plugin.IsClient,
                plugin.sessionStarted,
                owner != null && owner == primary,
                __instance.GoopReloadsFree,
                owner != null && owner.CurrentGoop != null,
                __instance.IsReloading,
                __instance.reloadTime,
                __instance.IsHeroSword && !__instance.HeroSwordDoesntBlank);
        }

        private static void ClientGunGoopReloadClearPostfix(Gun __instance, bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (!__state || plugin == null || __instance == null) return;
            GameActor owner = __instance.CurrentOwner;
            if (owner != null)
            {
                plugin.SendCustomEnvironmentTrapRequest(20, owner.CenterPosition, ClearGoopCircleTrapAction);
            }
        }

        private static bool ApplyClearGoopCircleTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsClearGoopCircleTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, ClearGoopCircleTrapAction, id))
            {
                return true;
            }
            Peer remote;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || ((Vector2)remote.netPos - position).sqrMagnitude > 4096f)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            float radius = Mathf.Clamp(id / 10f, 0.5f, 8.0f);
            DeadlyDeadlyGoopManager.DelayedClearGoopsInRadius(position, radius);
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static readonly MethodInfo CheeseWheelPreCollisionMethod = AccessTools.Method(
            typeof(CheeseWheelItem), "HandlePrerigidbodyCollision",
            new Type[] { typeof(SpeculativeRigidbody), typeof(PixelCollider), typeof(SpeculativeRigidbody), typeof(PixelCollider) });

        private static readonly MethodInfo CheeseWheelCollisionMethod = AccessTools.Method(
            typeof(CheeseWheelItem), "HandleRigidbodyCollision",
            new Type[] { typeof(CollisionData) });

        private readonly List<CheeseWheelItem> cheeseCleanupScratch = new List<CheeseWheelItem>();

        private static bool IsActorEligibleForCheeseEat(AIActor actor, bool isPredictedEaten)
        {
            if (actor == null) return false;
            HealthHaver hh = actor.healthHaver;
            return MasteryHiddenFloorRules.CanCheeseWheelEatEnemy(
                actor.IsNormalEnemy,
                hh != null,
                hh != null && hh.IsDead,
                actor.IsGone,
                hh != null && hh.IsVulnerable,
                actor.IsHarmlessEnemy,
                hh != null && hh.IsBoss,
                hh != null && hh.IsSubboss,
                actor.FlagToSetOnDeath == GungeonFlags.BOSSKILLED_DEMONWALL,
                actor.CompanionOwner != null,
                actor.GetComponent<CompanionController>() != null,
                actor.CanTargetPlayers,
                isPredictedEaten);
        }

        private void ForceCleanupSingleCheeseWheel(PlayerController user, CheeseWheelItem item)
        {
            if (item != null)
            {
                bool wasTracked = activeEffectsState.activeItemLocalCheeses.ContainsKey(item);
                if (!item.IsCurrentlyActive && !wasTracked) return;
                SendCheeseWheelLeaseEnd(item);
                item.IsCurrentlyActive = false;
                if (user != null && user.specRigidbody != null)
                {
                    if (CheeseWheelPreCollisionMethod != null)
                    {
                        SpeculativeRigidbody.OnPreRigidbodyCollisionDelegate preDel =
                            (SpeculativeRigidbody.OnPreRigidbodyCollisionDelegate)Delegate.CreateDelegate(
                                typeof(SpeculativeRigidbody.OnPreRigidbodyCollisionDelegate),
                                item, CheeseWheelPreCollisionMethod, false);
                        if (preDel != null)
                        {
                            user.specRigidbody.OnPreRigidbodyCollision = (SpeculativeRigidbody.OnPreRigidbodyCollisionDelegate)
                                Delegate.Remove(user.specRigidbody.OnPreRigidbodyCollision, preDel);
                        }
                    }
                    if (CheeseWheelCollisionMethod != null)
                    {
                        SpeculativeRigidbody.OnRigidbodyCollisionDelegate colDel =
                            (SpeculativeRigidbody.OnRigidbodyCollisionDelegate)Delegate.CreateDelegate(
                                typeof(SpeculativeRigidbody.OnRigidbodyCollisionDelegate),
                                item, CheeseWheelCollisionMethod, false);
                        if (colDel != null)
                        {
                            user.specRigidbody.OnRigidbodyCollision = (SpeculativeRigidbody.OnRigidbodyCollisionDelegate)
                                Delegate.Remove(user.specRigidbody.OnRigidbodyCollision, colDel);
                        }
                    }
                }
            }
            if (user != null)
            {
                user.SetIsFlying(false, "pacman", false);
                if (user.healthHaver != null) user.healthHaver.IsVulnerable = true;
                user.IsVisible = true;
            }
            if (cheeseSource != null && (user == null || cheeseOwner == null || ReferenceEquals(cheeseOwner, user)))
            {
                GameObject src = cheeseSource;
                if (SpawnManager.HasInstance && SpawnManager.Instance != null) SpawnManager.Despawn(src);
                else UnityEngine.Object.Destroy(src);
                EndPlayerCheeseSource();
            }
        }

        private void ForceCleanupCheeseWheel(PlayerController user, CheeseWheelItem item)
        {
            if (user == null && GameManager.HasInstance && GameManager.Instance != null)
            {
                user = GameManager.Instance.PrimaryPlayer;
            }
            if (item != null)
            {
                ForceCleanupSingleCheeseWheel(user, item);
            }
            else
            {
                cheeseCleanupScratch.Clear();
                foreach (CheeseWheelItem tracked in activeEffectsState.activeItemLocalCheeses.Keys)
                {
                    if (tracked != null) cheeseCleanupScratch.Add(tracked);
                }
                if (user != null && user.activeItems != null)
                {
                    for (int i = 0; i < user.activeItems.Count; i++)
                    {
                        CheeseWheelItem cw = user.activeItems[i] as CheeseWheelItem;
                        if (cw != null && cw.IsCurrentlyActive && !cheeseCleanupScratch.Contains(cw))
                        {
                            cheeseCleanupScratch.Add(cw);
                        }
                    }
                }
                for (int i = 0; i < cheeseCleanupScratch.Count; i++)
                {
                    ForceCleanupSingleCheeseWheel(user, cheeseCleanupScratch[i]);
                }
                if (cheeseCleanupScratch.Count == 0 && cheeseSource != null)
                {
                    ForceCleanupSingleCheeseWheel(user, null);
                }
                cheeseCleanupScratch.Clear();
            }
            RefreshReplicaContactGateNow(true);
        }

        private static bool ClientCheeseWheelDoEffectPrefix(CheeseWheelItem __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted || __instance == null || __0 == null)
            {
                return true;
            }
            PlayerController owner = plugin.LocalOwnerForActiveItem(__instance);
            if (owner == null || owner != __0 || !plugin.IsManagedActiveProfile(__instance, ActiveProfileCheeseWheel))
            {
                return true;
            }
            if (!__instance.IsCurrentlyActive)
            {
                if (plugin.activeEffectsState.activeItemLocalCheeses.ContainsKey(__instance))
                {
                    plugin.SendCheeseWheelLeaseEnd(__instance);
                }
                uint ordinal = plugin.SubmitActiveProfile(__instance, ActiveProfileCheeseWheel, __0.CenterPosition, false);
                if (ordinal != 0) plugin.activeEffectsState.activeItemLocalCheeses[__instance] = ordinal;
            }
            return true;
        }

        private static void ClientCheeseWheelDoEffectPostfix(CheeseWheelItem __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted || __instance == null || __0 == null)
            {
                return;
            }
            PlayerController primary = GameManager.HasInstance && GameManager.Instance != null
                ? GameManager.Instance.PrimaryPlayer : null;
            if (__0 == primary)
            {
                plugin.RefreshReplicaContactGateNow(true);
            }
        }

        private static bool ClientCheeseWheelOnPreDropPrefix(CheeseWheelItem __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.IsClient && __instance != null)
            {
                plugin.ForceCleanupCheeseWheel(__0, __instance);
            }
            return true;
        }

        private static bool ClientCheeseWheelOnDestroyPrefix(PlayerItem __instance)
        {
            CheeseWheelItem cw = __instance as CheeseWheelItem;
            if (cw == null) return true;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.IsClient)
            {
                plugin.ForceCleanupCheeseWheel(null, cw);
            }
            return true;
        }

        private static bool ClientCheeseWheelPreCollisionPrefix(CheeseWheelItem __instance, SpeculativeRigidbody __0,
            SpeculativeRigidbody __2)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted || __instance == null
                || __0 == null || __2 == null)
            {
                return true;
            }
            PlayerController primary = GameManager.HasInstance && GameManager.Instance != null
                ? GameManager.Instance.PrimaryPlayer : null;
            if (primary == null || __0.gameActor != primary) return true;

            AIActor actor = __2.aiActor;
            if (actor != null)
            {
                HealthHaver hh = actor.healthHaver;
                EnemyState enemy = null;
                int enemyId = 0;
                if (hh != null) plugin.TryFindEnemy(hh, out enemyId, out enemy);
                if (actor.IsGone || (hh != null && hh.IsDead) || (enemy != null && enemy.predictedEaten))
                {
                    PhysicsEngine.SkipCollision = true;
                    return false;
                }
                bool isBossOrWall = actor.FlagToSetOnDeath == GungeonFlags.BOSSKILLED_DEMONWALL
                    || (hh != null && hh.IsBoss);
                if (!isBossOrWall
                    && (actor.CompanionOwner != null || !actor.CanTargetPlayers || actor.IsHarmlessEnemy
                        || actor.GetComponent<CompanionController>() != null))
                {
                    PhysicsEngine.SkipCollision = true;
                    return false;
                }
                return true;
            }

            if (__2.healthHaver != null && __2.healthHaver.IsDead)
            {
                PhysicsEngine.SkipCollision = true;
                return false;
            }
            return true;
        }

        private static bool ClientCheeseWheelCollisionPrefix(CheeseWheelItem __instance, CollisionData __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted || __instance == null
                || __0 == null || __0.MyRigidbody == null || __0.OtherRigidbody == null)
            {
                return true;
            }
            PlayerController primary = GameManager.HasInstance && GameManager.Instance != null
                ? GameManager.Instance.PrimaryPlayer : null;
            if (primary == null || __0.MyRigidbody.gameActor != primary) return true;

            AIActor actor = __0.OtherRigidbody.aiActor != null
                ? __0.OtherRigidbody.aiActor
                : __0.OtherRigidbody.GetComponent<AIActor>();
            if (actor != null)
            {
                HealthHaver hh = actor.healthHaver;
                if (hh == null || !actor.IsNormalEnemy || hh.IsDead || actor.IsGone || !hh.IsVulnerable)
                {
                    return false;
                }
                int enemyId;
                EnemyState enemy;
                if (!plugin.TryFindEnemy(hh, out enemyId, out enemy) || enemy.floor != plugin.myFloor
                    || !MasteryHiddenFloorRules.ShouldForwardClientCheeseWheelCollision(
                        plugin.IsClient, plugin.sessionStarted, true, enemyId))
                {
                    return false;
                }
                if (actor.FlagToSetOnDeath == GungeonFlags.BOSSKILLED_DEMONWALL || hh.IsBoss)
                {
                    plugin.QueueEnemyHit(
                        enemyId,
                        enemy,
                        __instance.BossContactDamage,
                        __0.Normal * -1f,
                        CoreDamageTypes.None,
                        DamageCategory.Normal,
                        false,
                        null,
                        false,
                        EnemyHitNativePlayerInstantEffect);
                    if (__0.MyRigidbody.knockbackDoer != null)
                    {
                        if (actor.FlagToSetOnDeath == GungeonFlags.BOSSKILLED_DEMONWALL)
                            __0.MyRigidbody.knockbackDoer.ApplyKnockback(Vector2.down, 80f);
                        else
                            __0.MyRigidbody.knockbackDoer.ApplyKnockback(__0.Normal, 40f);
                    }
                    __0.MyRigidbody.RegisterTemporaryCollisionException(__0.OtherRigidbody, 0.5f);
                    return false;
                }
                // The pre-collision predicate already skips predictedEaten. Never install
                // a second native exception that would survive a rejection during overlap.
                if (!IsActorEligibleForCheeseEat(actor, enemy.predictedEaten)) return false;
                if (plugin.SendCustomEnvironmentTrapRequest(enemyId, actor.CenterPosition, CheeseWheelEatEnemyTrapAction))
                {
                    enemy.predictedEaten = true;
                    plugin.TrySpawnCheeseSuckVisual(actor, __0.MyRigidbody);
                }
                return false;
            }

            MajorBreakable mb = __0.OtherRigidbody.majorBreakable != null
                ? __0.OtherRigidbody.majorBreakable
                : __0.OtherRigidbody.GetComponent<MajorBreakable>();
            BodyPartController bp = __0.OtherRigidbody.GetComponent<BodyPartController>();
            if (mb != null && bp != null)
            {
                Vector2 normalized = (__0.MyRigidbody.UnitCenter - __0.OtherRigidbody.UnitCenter).normalized;
                if (mb.healthHaver != null)
                {
                    int partEnemyId;
                    EnemyState partEnemy;
                    if (plugin.TryFindEnemy(mb.healthHaver, out partEnemyId, out partEnemy)
                        && partEnemy.floor == plugin.myFloor
                        && MasteryHiddenFloorRules.ShouldForwardClientCheeseWheelCollision(
                            plugin.IsClient, plugin.sessionStarted, true, partEnemyId))
                    {
                        plugin.QueueEnemyHit(
                            partEnemyId,
                            partEnemy,
                            __instance.BossContactDamage / 2f,
                            normalized * -1f,
                            CoreDamageTypes.None,
                            DamageCategory.Normal,
                            false,
                            null,
                            false,
                            EnemyHitNativePlayerInstantEffect);
                    }
                    plugin.SendEnvironmentRequest(mb, EnvironmentMajor,
                        __instance.BossContactDamage / 2f, normalized * -1f, false, false, false);
                    if (__0.MyRigidbody.knockbackDoer != null)
                    {
                        __0.MyRigidbody.knockbackDoer.ApplyKnockback(normalized, 40f);
                    }
                    __0.MyRigidbody.RegisterTemporaryCollisionException(__0.OtherRigidbody, 0.5f);
                    return false;
                }
                return true;
            }
            return true;
        }

        private void TryExecuteHostCheeseEat(int id, int slot, uint txn, PeerHandle source, bool allowPendingGrace)
        {
            Peer remote;
            EnemyState state;
            if (IsCoopDown(slot) || !remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != hostFloorCounter
                || !enemyStates.TryGetValue(id, out state) || state == null
                || state.floor != hostFloorCounter || state.actor == null
                || activeEffectsState.cheeseConsumedEnemies.Contains(id)
                || ((Vector2)remote.netPos - (Vector2)state.actor.CenterPosition).sqrMagnitude > 4096f)
            {
                SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                if (!allowPendingGrace) UpdateHostEnvironmentLedger(slot, txn, EnvironmentAckUnknown);
                return;
            }
            if (!IsActorEligibleForCheeseEat(state.actor, false))
            {
                SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                if (!allowPendingGrace) UpdateHostEnvironmentLedger(slot, txn, EnvironmentAckUnknown);
                return;
            }
            if (!HasActiveHostCheeseLease(slot))
            {
                if (allowPendingGrace && TryEnqueuePendingCheeseEat(slot, id, txn, source))
                {
                    return;
                }
                SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                if (!allowPendingGrace) UpdateHostEnvironmentLedger(slot, txn, EnvironmentAckUnknown);
                return;
            }
            activeEffectsState.cheeseConsumedEnemies.Add(id);
            int prevSlot = BeginEffectAttributionScope(slot);
            try
            {
                KeyBulletManController keyMan = state.actor.GetComponent<KeyBulletManController>();
                if (keyMan != null) keyMan.ForceHandleRewards();
                bool playAudio = (Time.unscaledTime - activeEffectsState.hostCheeseLastEatAudioAt) >= CheeseEatAudioMinInterval;
                if (playAudio) activeEffectsState.hostCheeseLastEatAudioAt = Time.unscaledTime;
                state.actor.EraseFromExistenceWithRewards(!playAudio);
            }
            finally
            {
                EndEffectAttributionScope(prevSlot);
            }
            SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            if (!allowPendingGrace) UpdateHostEnvironmentLedger(slot, txn, EnvironmentAckApplied);
        }

        private static bool ApplyCheeseWheelEatEnemyTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsCheeseWheelEatEnemyTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, CheeseWheelEatEnemyTrapAction, id))
            {
                return true;
            }
            __instance.TryExecuteHostCheeseEat(id, slot, txn, source, true);
            return false;
        }

        private static bool ClientKthuliberSoulCollisionPrefix(
            KthuliberProjectileController __instance,
            SpeculativeRigidbody __2)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || __2 == null) return true;
            PlayerController collector = __2.GetComponent<PlayerController>();
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            SpeculativeRigidbody soulSrb = KthuliberSoulEnemyField != null
                ? KthuliberSoulEnemyField.GetValue(__instance) as SpeculativeRigidbody : null;
            if (!MasteryHiddenFloorRules.ShouldForwardClientKthuliberSoulDamage(
                plugin.IsClient, plugin.sessionStarted, primary != null && collector == primary, soulSrb != null))
            {
                return true;
            }
            HealthHaver hh = soulSrb.GetComponent<HealthHaver>();
            if (hh != null)
            {
                int soulEnemyId;
                EnemyState soulEnemy;
                if (plugin.TryFindEnemy(hh, out soulEnemyId, out soulEnemy) && soulEnemy.floor == plugin.myFloor)
                {
                    if (!hh.IsBoss)
                    {
                        plugin.QueueEnemyHit(
                            soulEnemyId, soulEnemy, hh.GetMaxHealth(), Vector2.zero,
                            CoreDamageTypes.Void, DamageCategory.Unstoppable, true, null, false,
                            EnemyHitNativePlayerInstantEffect);
                    }
                    else
                    {
                        plugin.QueueEnemyHit(
                            soulEnemyId, soulEnemy, __instance.BossDamage, Vector2.zero,
                            CoreDamageTypes.Void, DamageCategory.Unstoppable, false, null, true,
                            EnemyHitNativePlayerInstantEffect);
                    }
                }
            }
            if (collector.CurrentRoom != null && __instance.DamageToRoom > 0f)
            {
                List<AIActor> targets = plugin.PlayerReplicaRoomTargets(collector.CurrentRoom, plugin.clientItemReplicaTargets);
                for (int i = 0; i < targets.Count; i++)
                {
                    AIActor actor = targets[i];
                    if (actor == null || actor.healthHaver == null || actor.healthHaver.IsDead) continue;
                    int roomEnemyId;
                    EnemyState roomEnemy;
                    if (!plugin.TryFindEnemy(actor.healthHaver, out roomEnemyId, out roomEnemy)
                        || roomEnemy.floor != plugin.myFloor)
                    {
                        continue;
                    }
                    plugin.QueueEnemyHit(
                        roomEnemyId, roomEnemy, __instance.DamageToRoom, Vector2.zero,
                        CoreDamageTypes.Void, DamageCategory.Unstoppable, false, null, false,
                        EnemyHitNativePlayerInstantEffect);
                }
            }
            return true;
        }

        private static bool ClientMicroCuccoUpdatePrefix(MicroCuccoController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || !plugin.IsClient || !plugin.sessionStarted) return true;
            PlayerController owner = MicroCuccoOwnerField != null
                ? MicroCuccoOwnerField.GetValue(__instance) as PlayerController : null;
            AIActor target = MicroCuccoTargetField != null
                ? MicroCuccoTargetField.GetValue(__instance) as AIActor : null;
            if (target == null || target.healthHaver == null || target.healthHaver.IsDead || __instance.sprite == null)
            {
                return true;
            }
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            float dist = (target.CenterPosition - __instance.sprite.WorldCenter).magnitude;
            float mult = (PassiveItem.IsFlagSetAtAll(typeof(BattleStandardItem))
                && owner != null && owner.CurrentGun != null && owner.CurrentGun.IsLuteCompanionBuff)
                ? BattleStandardItem.BattleStandardCompanionDamageMultiplier : 1f;
            float dmg = mult * __instance.Damage;
            int enemyId = 0;
            EnemyState enemy;
            if (plugin.TryFindEnemy(target.healthHaver, out enemyId, out enemy) && enemy.floor != plugin.myFloor)
            {
                enemyId = 0;
            }
            if (MasteryHiddenFloorRules.ShouldForwardClientMicroCuccoDamage(
                plugin.IsClient, plugin.sessionStarted, owner != null && owner == primary, enemyId, dist, dmg))
            {
                plugin.QueueEnemyHit(
                    enemyId, enemy, dmg, Vector2.zero, CoreDamageTypes.None, DamageCategory.Normal,
                    false, null, false, EnemyHitNativePlayerInstantEffect);
            }
            return true;
        }

        private static void ClientBonusSpecificDamagePostfix(
            BonusDamageToSpecificEnemies __instance,
            Projectile __0,
            SpeculativeRigidbody __1,
            bool __2)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || __0 == null || __1 == null || __1.aiActor == null
                || __1.aiActor.healthHaver == null)
            {
                return;
            }
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool isLocal = primary != null && __0.Owner == primary;
            bool guidMatched = __instance.enemyGuids != null
                && Array.IndexOf(__instance.enemyGuids, __1.aiActor.EnemyGuid) != -1;
            float bonus = __0.ModifiedDamage * __instance.damageFraction;
            int enemyId = 0;
            EnemyState enemy;
            if (plugin.TryFindEnemy(__1.aiActor.healthHaver, out enemyId, out enemy) && enemy.floor != plugin.myFloor)
            {
                enemyId = 0;
            }
            if (MasteryHiddenFloorRules.ShouldForwardClientBonusSpecificDamage(
                plugin.IsClient, plugin.sessionStarted, isLocal, __2, guidMatched, enemyId, bonus))
            {
                plugin.QueueEnemyHit(
                    enemyId, enemy, bonus, Vector2.zero, CoreDamageTypes.None, DamageCategory.Normal,
                    false, null, false, EnemyHitNativePlayerInstantEffect);
            }
        }

        private static void ClientAppliesGoopDoerPostfix(
            AppliesGoopDoerModifier __instance,
            Projectile __0,
            SpeculativeRigidbody __1)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || __0 == null || __1 == null) return;
            AIActor actor = __1.aiActor ?? __1.GetComponent<AIActor>();
            if (actor == null || actor.healthHaver == null) return;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool isLocal = primary != null && __0.Owner == primary;
            bool synergyOk = !__instance.IsSynergyContingent
                || (__0.PossibleSourceGun != null && __0.PossibleSourceGun.CurrentOwner == primary
                    && primary != null && primary.HasActiveBonusSynergy(__instance.SynergyToCheck));
            int enemyId = 0;
            EnemyState enemy;
            if (plugin.TryFindEnemy(actor.healthHaver, out enemyId, out enemy) && enemy.floor != plugin.myFloor)
            {
                enemyId = 0;
            }
            if (!MasteryHiddenFloorRules.ShouldSendClientAppliesGoopDoerRequest(
                plugin.IsClient,
                plugin.sessionStarted,
                isLocal,
                __instance.goopDefinitionToUse != null,
                synergyOk,
                enemyId))
            {
                return;
            }
            if (plugin.trailsGoopCollisionFxTailState.clientGoopDoerFloor != plugin.myFloor)
            {
                plugin.trailsGoopCollisionFxTailState.clientGoopDoerFloor = plugin.myFloor;
                plugin.trailsGoopCollisionFxTailState.clientGoopDoerSentEnemies.Clear();
            }
            Gun gun = __0.PossibleSourceGun;
            int wire = gun != null ? plugin.EnvironmentWirePickupId(gun.PickupObjectId) : -1;
            if ((gun != null && wire < 0) || !plugin.trailsGoopCollisionFxTailState.clientGoopDoerSentEnemies.Add(enemyId)) return;
            plugin.SendCustomEnvironmentTrapRequest(enemyId, actor.CenterPosition, AppliesGoopDoerTrapAction, wire);
        }

        private static AppliesGoopDoerModifier FindGoopDoerInModule(ProjectileModule mod)
        {
            if (mod == null || mod.projectiles == null) return null;
            for (int i = 0; i < mod.projectiles.Count; i++)
            {
                Projectile proj = mod.projectiles[i];
                if (proj == null) continue;
                AppliesGoopDoerModifier m = proj.GetComponent<AppliesGoopDoerModifier>();
                if (m != null && m.goopDefinitionToUse != null) return m;
            }
            return null;
        }

        private AppliesGoopDoerModifier ResolveAppliesGoopDoerModifier(int sourceWire)
        {
            if (sourceWire != -1)
            {
                Gun gun = EnvironmentPickupPrefab(sourceWire) as Gun;
                if (gun == null) return null;
                AppliesGoopDoerModifier fromDefault = FindGoopDoerInModule(gun.DefaultModule);
                if (fromDefault != null) return fromDefault;
                if (gun.Volley != null && gun.Volley.projectiles != null)
                {
                    for (int i = 0; i < gun.Volley.projectiles.Count; i++)
                    {
                        AppliesGoopDoerModifier fromVolley = FindGoopDoerInModule(gun.Volley.projectiles[i]);
                        if (fromVolley != null) return fromVolley;
                    }
                }
                return null;
            }
            // With no source gun the native synergy gate cannot pass.
            // Its legacy fallback is meaningful only if every usable effect is the same.
            AppliesGoopDoerModifier unique = null;
            Dungeon dungeon = GameManager.HasInstance ? GameManager.Instance.Dungeon : null;
            foreach (AppliesGoopDoerModifier m in HiddenFloorSceneCache.Shared.LoadedGoopCatalog(dungeon, hostFloorCounter, Time.unscaledTime))
            {
                if (m == null || m.IsSynergyContingent || m.goopDefinitionToUse == null) continue;
                if (unique != null && (m.goopDefinitionToUse != unique.goopDefinitionToUse || m.goopRadius != unique.goopRadius)) return null;
                unique = m;
            }
            return unique;
        }

        private static bool ApplyAppliesGoopDoerTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction, byte[] packet)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsAppliesGoopDoerTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, AppliesGoopDoerTrapAction, id))
            {
                return true;
            }
            Peer remote;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || ((Vector2)remote.netPos - position).sqrMagnitude > 4096f)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            AppliesGoopDoerModifier mod = __instance.ResolveAppliesGoopDoerModifier(BitConverter.ToInt32(packet, 32));
            if (mod == null)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            EnemyState state;
            if (__instance.enemyStates.TryGetValue(id, out state) && state != null
                && state.floor == __instance.hostFloorCounter && state.actor != null
                && state.actor.healthHaver != null && !state.actor.healthHaver.IsDead)
            {
                GoopDoer[] existing = state.actor.gameObject.GetComponents<GoopDoer>();
                bool alreadyHas = false;
                for (int i = 0; i < existing.Length; i++)
                {
                    if (existing[i] != null && existing[i].updateOnPreDeath
                        && existing[i].goopDefinition == mod.goopDefinitionToUse)
                    {
                        alreadyHas = true;
                        break;
                    }
                }
                if (!alreadyHas)
                {
                    GoopDoer gd = state.actor.gameObject.AddComponent<GoopDoer>();
                    gd.updateTiming = GoopDoer.UpdateTiming.TriggerOnly;
                    gd.updateOnPreDeath = true;
                    gd.goopDefinition = mod.goopDefinitionToUse;
                    gd.defaultGoopRadius = mod.goopRadius;
                    gd.isTimed = true;
                    __instance.RegisterFriendlyGoopDoer(gd);
                }
            }
            else
            {
                __instance.RunWithFriendlyGoopAuthor(() =>
                    DeadlyDeadlyGoopManager.GetGoopManagerForGoopType(mod.goopDefinitionToUse)
                        .TimedAddGoopCircle(position, mod.goopRadius, 1f));
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static void ClientBlackRevolverRedirectPrefix(
            Projectile __0,
            GameActor __1,
            Vector2 __2)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __0 == null) return;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            uint projId = 0U;
            plugin.projectilesState.remoteProjectileIds.TryGetValue(__0, out projId);
            if (!MasteryHiddenFloorRules.ShouldSendClientBlackRevolverRedirectRequest(
                plugin.IsClient,
                plugin.sessionStarted,
                primary != null && __1 == primary,
                !(__0.Owner is PlayerController),
                projId,
                __2.sqrMagnitude))
            {
                return;
            }
            if (plugin.clientBlackRevolverFloor != plugin.myFloor)
            {
                plugin.clientBlackRevolverFloor = plugin.myFloor;
                plugin.clientBlackRevolverRedirectedIds.Clear();
            }
            if (!plugin.clientBlackRevolverRedirectedIds.Add(projId)) return;
            plugin.SendCustomEnvironmentTrapRequest((int)projId, __2.normalized, BlackRevolverRedirectTrapAction);
        }

        private static bool ApplyBlackRevolverRedirectTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsBlackRevolverRedirectTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, BlackRevolverRedirectTrapAction, id, position.sqrMagnitude))
            {
                return true;
            }
            Peer remote;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            NetworkProjectile state;
            if (__instance.projectilesState.hostProjectiles.TryGetValue((uint)id, out state)
                && state != null
                && state.projectile != null
                && !(state.projectile.Owner is PlayerController)
                && ((Vector2)remote.netPos - (Vector2)state.projectile.transform.position.XY()).sqrMagnitude <= 4096f)
            {
                Projectile p = state.projectile;
                p.RemoveBulletScriptControl();
                p.Direction = position.normalized;
                if (p.Owner != null && p.Owner.specRigidbody != null)
                {
                    p.specRigidbody.DeregisterSpecificCollisionException(p.Owner.specRigidbody);
                }
                p.allowSelfShooting = false;
                p.collidesWithPlayer = false;
                p.collidesWithEnemies = true;
                if (p.Speed < 10f) p.Speed = 10f;
                if (p.baseData.damage < ProjectileData.FixedFallbackDamageToEnemies)
                {
                    p.baseData.damage = ProjectileData.FixedFallbackDamageToEnemies;
                }
                p.UpdateCollisionMask();
                p.ResetDistance();
                p.Reflected();
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static Func<KiPulseItem, int> BuildKiPulseActivatedGetter()
        {
            try
            {
                FieldInfo field = AccessTools.Field(typeof(KiPulseItem), "m_activated");
                if (field == null || field.IsStatic || field.FieldType != typeof(int)) return null;
                DynamicMethod getter = new DynamicMethod("EtgmKiPulseActivated", typeof(int),
                    new Type[] { typeof(KiPulseItem) }, typeof(KiPulseItem), true);
                ILGenerator il = getter.GetILGenerator();
                il.Emit(OpCodes.Ldarg_0);
                il.Emit(OpCodes.Ldfld, field);
                il.Emit(OpCodes.Ret);
                return (Func<KiPulseItem, int>)getter.CreateDelegate(typeof(Func<KiPulseItem, int>));
            }
            catch (Exception) { return null; }
        }

        private static void ClientKiPulseRollFramePostfix(KiPulseItem __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted || __instance == null || __0 == null
                || KiPulseActivateMethod == null || KiPulseActivated == null
                || __0.CurrentRollState != PlayerController.DodgeRollState.InAir) return;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (primary == null || __0 != primary || __instance.IsOnCooldown) return;
            float radius = __instance.DetectionRadius;
            if (!(radius > 0f)) return;
            if (!MasteryHiddenFloorRules.ShouldCheckClientOwnerlessKiPulse(
                plugin.IsClient, plugin.sessionStarted, __0 == primary, __instance.IsOnCooldown,
                KiPulseActivated(__instance), __0.CurrentRollState == PlayerController.DodgeRollState.InAir, radius)) return;
            Vector2 center = __0.CenterPosition;
            for (int i = 0; i < StaticReferenceManager.AllProjectiles.Count; i++)
            {
                Projectile proj = StaticReferenceManager.AllProjectiles[i];
                if (proj == null || proj.Owner != null || !proj.collidesWithPlayer) continue;
                if (!plugin.projectilesState.remoteProjectileIds.ContainsKey(proj)) continue;
                float sqrDist = (proj.transform.position.XY() - center).sqrMagnitude;
                if (sqrDist < radius)
                {
                    System.Collections.IEnumerator routine =
                        KiPulseActivateMethod.Invoke(__instance, null) as System.Collections.IEnumerator;
                    if (routine != null) __instance.StartCoroutine(routine);
                    break;
                }
            }
        }

        private void ClearMasteryTrailGoopState()
        {
            trailsGoopCollisionFxTailState.clientBeamGoopFloor = int.MinValue;
            trailsGoopCollisionFxTailState.clientBeamGoopLastSentAt.Clear();
            trailsGoopCollisionFxTailState.clientBeamGoopScratchBones.Clear();
            trailsGoopCollisionFxTailState.clientGoopDoerFloor = int.MinValue;
            trailsGoopCollisionFxTailState.clientGoopDoerSentEnemies.Clear();
            clientBlackRevolverFloor = int.MinValue;
            clientBlackRevolverRedirectedIds.Clear();
        }
    }
}
