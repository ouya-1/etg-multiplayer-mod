using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private readonly Dictionary<int, SpeculativeRigidbody> remoteTargetBodies =
            new Dictionary<int, SpeculativeRigidbody>();
        private readonly HashSet<int> remoteTargetScratchLive = new HashSet<int>();
        private readonly List<int> remoteTargetScratchRetired = new List<int>();
        private readonly HashSet<RoomHandler> targetSelectionRooms = new HashSet<RoomHandler>();
        private readonly Dictionary<AIActor, SpeculativeRigidbody> networkEnemyTargets =
            new Dictionary<AIActor, SpeculativeRigidbody>();
        private float targetSelectionTimer;
        private float targetDropLogAt;
        private readonly HashSet<AIActor> targetDropLogged = new HashSet<AIActor>();
        private static readonly FieldInfo CubeChargePrimeTime = AccessTools.Field(typeof(ZeldaChargeBehavior), "m_primeAnimTime");
        private static readonly FieldInfo CubeChargeDirection = AccessTools.Field(typeof(ZeldaChargeBehavior), "m_chargeDir");
        private static readonly FieldInfo CubeChargeEveryFrame = AccessTools.Field(typeof(BehaviorBase), "m_updateEveryFrame");
        private static readonly MethodInfo CubeChargeState = AccessTools.PropertySetter(typeof(ZeldaChargeBehavior), "State");
        private static readonly FieldInfo RatBeamsTargetDataField = AccessTools.Field(typeof(MetalGearRatBeamsBehavior), "m_targetData");
        private static readonly Type RatBeamTargetDataType = typeof(MetalGearRatBeamsBehavior).GetNestedType("TargetData", BindingFlags.NonPublic);
        private static readonly FieldInfo RatBeamHasFixedTargetField = RatBeamTargetDataType != null ? RatBeamTargetDataType.GetField("hasFixedTarget") : null;
        private static readonly FieldInfo RatBeamTargetRigidbodyField = RatBeamTargetDataType != null ? RatBeamTargetDataType.GetField("targetRigidbody") : null;
        private readonly List<SpeculativeRigidbody> ratBeamCandidateScratch = new List<SpeculativeRigidbody>();

        private void InstallTargetHooks(Harmony harmony)
        {
            harmony.Patch(typeof(AIBulletBank).GetMethod("PlayerPosition"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("RemoteBulletBankPlayerPosition")));
            harmony.Patch(typeof(AIActor).GetMethod("HasLineOfSightToRigidbody"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("RemoteTargetSightPostfix")));
            harmony.Patch(AccessTools.Method(typeof(ZeldaChargeBehavior), "Update"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "RemoteCubeChargeTranspiler"));
            MethodInfo ratBeamsFire = AccessTools.Method(typeof(MetalGearRatBeamsBehavior), "Fire");
            if (ratBeamsFire != null)
                harmony.Patch(ratBeamsFire,
                    postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "MetalGearRatBeamsFirePostfix"));
            InstallEnemyViewportHooks(harmony);
            harmony.Patch(AccessTools.Method(typeof(RemoteShootBehavior), "ChooseSpawnLocation"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("EnemyViewportPrefix")),
                finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("EnemyViewportFinalizer")));
        }

        public static void MetalGearRatBeamsFirePostfix(MetalGearRatBeamsBehavior __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.sessionStarted || __instance == null) return;
            if (RatBeamsTargetDataField == null || RatBeamHasFixedTargetField == null || RatBeamTargetRigidbodyField == null) return;
            AIActor actor = NativeBehaviorActor.GetValue(__instance) as AIActor;
            RoomHandler room = actor != null ? actor.GetAbsoluteParentRoom() : null;
            if (room == null) return;
            List<SpeculativeRigidbody> candidates = plugin.ratBeamCandidateScratch;
            candidates.Clear();
            PlayerController local = GameManager.HasInstance && GameManager.Instance != null ? GameManager.Instance.PrimaryPlayer : null;
            if (plugin.IsLivingLocalRoomOccupant(local) && local.CurrentRoom == room && !local.IsStealthed && local.specRigidbody != null)
                candidates.Add(local.specRigidbody);
            foreach (KeyValuePair<int, SpeculativeRigidbody> pair in plugin.remoteTargetBodies)
            {
                Peer peer;
                if (pair.Value == null || !pair.Value.enabled || !pair.Value.gameObject.activeInHierarchy
                    || !pair.Value.m_initialized || !plugin.remotePlayers.TryGetValue(pair.Key, out peer)
                    || peer.remoteStealthed || !plugin.IsRemoteTargetEligible(pair.Key, peer)
                    || plugin.ResolveRemoteRoom(peer) != room) continue;
                candidates.Add(pair.Value);
            }
            if (candidates.Count <= 1) return;
            Array targetData = RatBeamsTargetDataField.GetValue(__instance) as Array;
            if (targetData == null) return;
            for (int i = 0; i < targetData.Length; i++)
            {
                object entry = targetData.GetValue(i);
                if (entry == null) continue;
                if ((bool)RatBeamHasFixedTargetField.GetValue(entry)) continue;
                if (RatBeamTargetRigidbodyField.GetValue(entry) == null) continue;
                SpeculativeRigidbody chosen = candidates[UnityEngine.Random.Range(0, candidates.Count)];
                RatBeamTargetRigidbodyField.SetValue(entry, chosen);
                targetData.SetValue(entry, i);
            }
        }

        public static IEnumerable<CodeInstruction> RemoteCubeChargeTranspiler(IEnumerable<CodeInstruction> original)
        {
            List<CodeInstruction> instructions = new List<CodeInstruction>(original);
            if (instructions.Count < 2 || instructions[instructions.Count - 2].opcode != OpCodes.Ldc_I4_0)
                return instructions;
            instructions[instructions.Count - 2].opcode = OpCodes.Ldarg_0;
            instructions[instructions.Count - 2].operand = null;
            instructions.Insert(instructions.Count - 1, new CodeInstruction(OpCodes.Call,
                typeof(EtgMultiplayerPlugin).GetMethod("TryRemoteCubeCharge")));
            return instructions;
        }

        public static BehaviorResult TryRemoteCubeCharge(ZeldaChargeBehavior behavior)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.LocalVitalsReady()) return BehaviorResult.Continue;
            AIActor actor = (AIActor)NativeBehaviorActor.GetValue(behavior);
            RoomHandler room = actor.GetAbsoluteParentRoom();
            Vector2 lower = actor.specRigidbody.UnitBottomLeft;
            Vector2 upper = actor.specRigidbody.UnitTopRight;
            float primeTime = (float)CubeChargePrimeTime.GetValue(behavior);
            foreach (KeyValuePair<int, SpeculativeRigidbody> pair in plugin.remoteTargetBodies)
            {
                SpeculativeRigidbody body = pair.Value;
                if (!plugin.IsRemoteEnemyTargetInRoom(body, room)
                    || (plugin.playerVitals[pair.Key].flags & 2) != 0) continue;
                Vector2 point = body.GetUnitCenter(ColliderType.HitBox);
                if (behavior.leadAmount > 0f)
                    point = Vector2.Lerp(point, point + body.Velocity * primeTime, behavior.leadAmount);
                Vector2 direction;
                if (BraveMathCollege.AABBContains(new Vector2(lower.x - behavior.chargeRange, lower.y), upper, point))
                    direction = -Vector2.right;
                else if (BraveMathCollege.AABBContains(lower, new Vector2(upper.x + behavior.chargeRange, upper.y), point))
                    direction = Vector2.right;
                else if (BraveMathCollege.AABBContains(new Vector2(lower.x, lower.y - behavior.chargeRange), upper, point))
                    direction = -Vector2.up;
                else if (BraveMathCollege.AABBContains(lower, new Vector2(upper.x, upper.y + behavior.chargeRange), point))
                    direction = Vector2.up;
                else continue;
                CubeChargeDirection.SetValue(behavior, (Vector2?)direction);
                CubeChargeState.Invoke(behavior, new object[] { Enum.ToObject(CubeChargeState.GetParameters()[0].ParameterType, 1) });
                CubeChargeEveryFrame.SetValue(behavior, true);
                return BehaviorResult.RunContinuous;
            }
            return BehaviorResult.Continue;
        }

        public static void RemoteTargetSightPostfix(AIActor __instance, SpeculativeRigidbody targetRigidbody,
            ref bool __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__result || plugin == null || plugin.IsClient || !plugin.hosting || !plugin.LocalVitalsReady()
                || !__instance.CanTargetPlayers || __instance.CanTargetEnemies || __instance.specRigidbody == null
                || !plugin.IsRemoteTargetBody(targetRigidbody) || !targetRigidbody.enabled
                || !targetRigidbody.gameObject.activeInHierarchy || !targetRigidbody.CollideWithOthers) return;
            PixelCollider hitbox = targetRigidbody.HitboxPixelCollider;
            if (hitbox == null || !hitbox.Enabled) return;
            Vector2 origin = __instance.LosPoint != null ? __instance.LosPoint.transform.position.XY()
                : __instance.specRigidbody.UnitCenter;
            Vector2 min = hitbox.UnitBottomLeft, max = hitbox.UnitTopRight;
            // Native zero-length rays miss; an origin already inside the target needs no ray.
            __result = origin.x >= min.x && origin.x <= max.x && origin.y >= min.y && origin.y <= max.y;
        }

        public static bool RemoteBulletBankPlayerPosition(AIBulletBank __instance, ref Vector2 __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || __instance.FixedPlayerPosition.HasValue
                || __instance.FixedPlayerRigidbody == null
                || !plugin.IsRemoteTargetBody(__instance.FixedPlayerRigidbody)) return true;
            // Native PlayerPosition returns Velocity for fixed targets without a
            // HealthHaver. Proxies deliberately have no local damage authority.
            __result = __instance.FixedPlayerRigidbody.GetUnitCenter(ColliderType.HitBox);
            return false;
        }

        private bool IsRemoteTargetBody(SpeculativeRigidbody body)
        {
            if (body == null) return false;
            foreach (SpeculativeRigidbody proxy in remoteTargetBodies.Values) if (proxy == body) return true;
            return false;
        }

        private bool IsRemoteTargetEligible(int slot, Peer peer)
        {
            PlayerVitals vitals;
            return peer.hasPos && peer.floor == hostFloorCounter && Time.unscaledTime - peer.lastPacketTime <= 1.5f
                && playerVitals.TryGetValue(slot, out vitals) && (vitals.flags & 1) == 0
                && (vitals.health > 0f || vitals.armor > 0f);
        }

        private bool IsRemoteEnemyTargetInRoom(SpeculativeRigidbody body, RoomHandler room)
        {
            if (body == null || !body.enabled || !body.gameObject.activeInHierarchy
                || !body.m_initialized || room == null) return false;
            foreach (KeyValuePair<int, SpeculativeRigidbody> pair in remoteTargetBodies)
            {
                if (pair.Value != body) continue;
                Peer peer;
                return remotePlayers.TryGetValue(pair.Key, out peer) && !peer.remoteStealthed
                    && IsRemoteTargetEligible(pair.Key, peer) && ResolveRemoteRoom(peer) == room;
            }
            return false;
        }

        private void TickRemoteTargets(float dt)
        {
            if (IsClient || !hosting || !LocalVitalsReady())
            {
                if (remoteTargetBodies.Count > 0) ClearRemoteTargets();
                return;
            }
            remoteTargetScratchLive.Clear();
            foreach (KeyValuePair<int, Peer> entry in remotePlayers)
            {
                if (!IsRemoteTargetEligible(entry.Key, entry.Value)) continue;
                PlayerVitals vitals = playerVitals[entry.Key];
                SpeculativeRigidbody body;
                bool created = !remoteTargetBodies.TryGetValue(entry.Key, out body) || body == null;
                if (created)
                {
                    GameObject go = new GameObject("EtgmTarget_slot" + entry.Key);
                    go.transform.position = entry.Value.netPos;
                    body = go.AddComponent<SpeculativeRigidbody>();
                    body.CollideWithOthers = true;
                    body.CollideWithTileMap = false;
                    body.PixelColliders = new List<PixelCollider>();
                    PixelCollider hitbox = new PixelCollider();
                    hitbox.CollisionLayer = CollisionLayer.PlayerHitBox;
                    hitbox.ColliderGenerationMode = PixelCollider.PixelColliderGeneration.Manual;
                    hitbox.CollisionLayerIgnoreOverride = int.MaxValue;
                    body.PixelColliders.Add(hitbox);
                    body.PixelColliders.Add(new PixelCollider {
                        CollisionLayer = CollisionLayer.PlayerCollider,
                        ColliderGenerationMode = PixelCollider.PixelColliderGeneration.Manual,
                        CollisionLayerIgnoreOverride = ~CollisionMask.LayerToMask(
                            CollisionLayer.LowObstacle, CollisionLayer.HighObstacle)
                    });
                    body.OnPreRigidbodyCollision += RemoteKickablePreCollision;
                    remoteTargetBodies[entry.Key] = body;
                }
                PixelCollider collider = body.PrimaryPixelCollider;
                int width = Math.Max(1, Mathf.RoundToInt(vitals.hitboxSize.x * 16f));
                int height = Math.Max(1, Mathf.RoundToInt(vitals.hitboxSize.y * 16f));
                int x = Mathf.RoundToInt(vitals.hitboxOffset.x * 16f - width * 0.5f);
                int y = Mathf.RoundToInt(vitals.hitboxOffset.y * 16f - height * 0.5f);
                bool resized = collider.ManualWidth != width || collider.ManualHeight != height
                    || collider.ManualOffsetX != x || collider.ManualOffsetY != y;
                PixelCollider ground = body.PixelColliders[1];
                if (created || resized)
                {
                    collider.ManualOffsetX = ground.ManualOffsetX = x;
                    collider.ManualOffsetY = ground.ManualOffsetY = y;
                    collider.ManualWidth = ground.ManualWidth = width;
                    collider.ManualHeight = ground.ManualHeight = height;
                }
                ground.Enabled = (vitals.flags & 2) == 0;
                if (created) body.Initialize();
                else
                {
                    Vector2 position = entry.Value.netPos;
                    Vector2 physical = body.Position.UnitPosition;
                    Vector2 visual = body.transform.position;
                    if (visual.x != position.x || visual.y != position.y) body.transform.position = position;
                    if (resized) body.ForceRegenerate();
                    if (physical.x != position.x || physical.y != position.y) body.Position = new Position(position);
                }
                body.Velocity = entry.Value.velocity;
                remoteTargetScratchLive.Add(entry.Key);
            }
            remoteTargetScratchRetired.Clear();
            foreach (int slot in remoteTargetBodies.Keys)
                if (!remoteTargetScratchLive.Contains(slot)) remoteTargetScratchRetired.Add(slot);
            foreach (int slot in remoteTargetScratchRetired) RemoveRemoteTarget(slot);

            targetSelectionTimer -= dt;
            if (targetSelectionTimer > 0f) return;
            targetSelectionTimer = 0.2f;
            targetSelectionRooms.Clear();
            PlayerController local = GameManager.Instance.PrimaryPlayer;
            if (IsLivingLocalRoomOccupant(local)) AddTargetSelectionRoom(local.CurrentRoom);
            foreach (int slot in remoteTargetBodies.Keys) AddTargetSelectionRoom(ResolveRemoteRoom(remotePlayers[slot]));
            foreach (EnemyState state in enemyStates.Values)
            {
                AIActor actor = state.actor;
                if (actor == null || state.floor != hostFloorCounter) continue;
                if (targetSelectionRooms.Contains(actor.GetAbsoluteParentRoom())) UpdateNetworkEnemyTarget(actor);
                else
                {
                    SpeculativeRigidbody previous;
                    if (networkEnemyTargets.TryGetValue(actor, out previous))
                    {
                        if (actor.OverrideTarget == previous) actor.OverrideTarget = null;
                        networkEnemyTargets.Remove(actor);
                    }
                }
            }
        }

        private void AddTargetSelectionRoom(RoomHandler room)
        {
            if (room == null) return;
            targetSelectionRooms.Add(room);
            foreach (RoomHandler adjacent in room.connectedRooms) targetSelectionRooms.Add(adjacent);
        }

        private void UpdateNetworkEnemyTarget(AIActor actor)
        {
            SpeculativeRigidbody previous;
            networkEnemyTargets.TryGetValue(actor, out previous);
            if (!actor.enabled || !actor.gameObject.activeInHierarchy
                || (actor.behaviorSpeculator != null && !actor.behaviorSpeculator.enabled)
                || actor.specRigidbody == null || !actor.specRigidbody.enabled || !actor.specRigidbody.m_initialized)
            {
                if (previous != null && actor.OverrideTarget == previous) actor.OverrideTarget = null;
                networkEnemyTargets.Remove(actor);
                return;
            }
            if (!actor.CanTargetPlayers || actor.CanTargetEnemies || actor.CompanionOwner != null
                || actor.healthHaver == null || actor.healthHaver.IsDead)
            {
                if (previous != null && actor.OverrideTarget == previous) actor.OverrideTarget = null;
                networkEnemyTargets.Remove(actor);
                if (previous != null) LogTargetDrop(actor, previous, "ineligible canPlayers=" + actor.CanTargetPlayers
                    + " canEnemies=" + actor.CanTargetEnemies + " companion=" + (actor.CompanionOwner != null)
                    + " health=" + (actor.healthHaver != null ? actor.healthHaver.GetCurrentHealth().ToString("0.0") : "null")
                    + " dead=" + (actor.healthHaver != null && actor.healthHaver.IsDead));
                return;
            }
            if (actor.OverrideTarget != null && actor.OverrideTarget != previous) return;
            if (!actor.healthHaver.IsBoss && !CanEngageNetworkRoom(actor.GetAbsoluteParentRoom()))
            {
                if (previous != null && actor.OverrideTarget == previous) actor.OverrideTarget = null;
                networkEnemyTargets.Remove(actor);
                return;
            }
            if (actor.IsGone)
            {
                if (previous != null && IsRemoteEnemyTargetInRoom(previous, actor.GetAbsoluteParentRoom()))
                    actor.OverrideTarget = previous;
                else
                {
                    if (previous != null && actor.OverrideTarget == previous) actor.OverrideTarget = null;
                    networkEnemyTargets.Remove(actor);
                }
                return;
            }
            SpeculativeRigidbody next = SelectNetworkEnemyTarget(actor, previous);
            if (next == null)
            {
                if (previous != null && actor.OverrideTarget == previous) actor.OverrideTarget = null;
                networkEnemyTargets.Remove(actor);
                if (previous != null)
                {
                    RoomHandler room = actor.GetAbsoluteParentRoom();
                    LogTargetDrop(actor, previous, "no candidate room=" + (room != null ? room.GetRoomName() : "null")
                        + " proxies=" + remoteTargetBodies.Count);
                }
            }
            else
            {
                actor.OverrideTarget = next;
                networkEnemyTargets[actor] = next;
                actor.HasBeenEngaged = true;
            }
        }

        // Once per actor: the selector runs for every foe on the floor, and a
        // global time throttle let one permanently-dead enemy starve everyone
        // else's diagnostics.
        private void LogTargetDrop(AIActor actor, SpeculativeRigidbody previous, string reason)
        {
            if (actor == null || previous == null) return;
            if (targetDropLogged.Count >= 64 && !targetDropLogged.Contains(actor)) return;
            if (!targetDropLogged.Add(actor)) return;
            LogBoth("enemy target dropped: " + actor.name + " guid=" + actor.EnemyGuid + " " + reason);
        }

        private static bool NativeTargetHasObjectPermanence(AIActor actor)
        {
            if (actor.behaviorSpeculator == null || actor.behaviorSpeculator.TargetBehaviors == null
                || actor.behaviorSpeculator.TargetBehaviors.Count != 1) return false;
            TargetPlayerBehavior target = actor.behaviorSpeculator.TargetBehaviors[0] as TargetPlayerBehavior;
            return target != null && target.ObjectPermanence;
        }

        private SpeculativeRigidbody SelectNetworkEnemyTarget(AIActor actor, SpeculativeRigidbody previous)
        {
            RoomHandler room = actor.GetAbsoluteParentRoom();
            if (room == null || actor.specRigidbody == null) return null;
            if (actor.SuppressTargetSwitch && IsRemoteEnemyTargetInRoom(previous, room)) return previous;
            Vector2 origin = actor.specRigidbody.GetUnitCenter(ColliderType.HitBox);
            PlayerController local = GameManager.Instance.PrimaryPlayer;
            float distance = float.MaxValue;
            if (IsLivingLocalRoomOccupant(local) && local.CurrentRoom == room && !local.IsStealthed
                && ((NativeTargetHasObjectPermanence(actor) && actor.TargetRigidbody == local.specRigidbody)
                    || actor.HasLineOfSightToRigidbody(local.specRigidbody)))
                distance = (local.specRigidbody.GetUnitCenter(ColliderType.HitBox) - origin).sqrMagnitude;
            SpeculativeRigidbody selected = null;
            // Native TargetPlayerBehavior keeps an acquired target without rechecking sight.
            // Only retain the known remote target; new candidates still need native sight.
            if (NativeTargetHasObjectPermanence(actor) && IsRemoteEnemyTargetInRoom(previous, room))
            {
                float retainedDistance = (previous.GetUnitCenter(ColliderType.HitBox) - origin).sqrMagnitude;
                if (retainedDistance < distance)
                {
                    selected = previous;
                    distance = retainedDistance;
                }
            }
            foreach (KeyValuePair<int, SpeculativeRigidbody> pair in remoteTargetBodies)
            {
                Peer peer;
                if (pair.Value == null || !pair.Value.enabled || !pair.Value.gameObject.activeInHierarchy
                    || !pair.Value.m_initialized || !remotePlayers.TryGetValue(pair.Key, out peer)
                    || peer.remoteStealthed || !IsRemoteTargetEligible(pair.Key, peer)
                    || ResolveRemoteRoom(peer) != room) continue;
                SpeculativeRigidbody body = pair.Value;
                float candidate = (body.GetUnitCenter(ColliderType.HitBox) - origin).sqrMagnitude;
                if (candidate >= distance || !actor.HasLineOfSightToRigidbody(body)) continue;
                selected = body;
                distance = candidate;
            }
            return selected;
        }

        private void RemoveRemoteTarget(int slot)
        {
            SpeculativeRigidbody body;
            if (!remoteTargetBodies.TryGetValue(slot, out body)) return;
            List<AIActor> release = new List<AIActor>();
            foreach (KeyValuePair<AIActor, SpeculativeRigidbody> entry in networkEnemyTargets)
                if (entry.Value == body) release.Add(entry.Key);
            foreach (AIActor actor in release)
            {
                if (actor != null && actor.OverrideTarget == body) actor.OverrideTarget = null;
                networkEnemyTargets.Remove(actor);
            }
            remoteTargetBodies.Remove(slot);
            if (body != null)
            {
                body.enabled = false;
                body.CollideWithOthers = false;
                UnityEngine.Object.Destroy(body.gameObject);
            }
        }

        private void ClearRemoteTargets()
        {
            foreach (KeyValuePair<AIActor, SpeculativeRigidbody> entry in networkEnemyTargets)
                if (entry.Key != null && entry.Key.OverrideTarget == entry.Value) entry.Key.OverrideTarget = null;
            networkEnemyTargets.Clear();
            targetDropLogged.Clear();
            foreach (SpeculativeRigidbody body in remoteTargetBodies.Values)
                if (body != null)
                {
                    body.enabled = false;
                    body.CollideWithOthers = false;
                    UnityEngine.Object.Destroy(body.gameObject);
                }
            remoteTargetBodies.Clear();
            targetSelectionRooms.Clear();
            targetSelectionTimer = 0f;
        }
    }
}
