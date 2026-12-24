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
        private enum NetworkTargetSelectionKind
        {
            None = 0,
            LocalHost = 1,
            RemoteProxy = 2
        }

        private struct TargetCandidate
        {
            public bool IsLocal;
            public int Slot;
            public SpeculativeRigidbody Body;
            public Vector2 Position;
            public RoomHandler Room;
        }

        private struct EnemyTargetTrack
        {
            public SpeculativeRigidbody Target;
            public NetworkTargetSelectionKind Kind;
            public float LockedUntil;
            public float LastViewportUpdateAt;
        }

        private const float TargetStickySeconds = 0.85f;
        private const float TargetHysteresisRatioSq = 0.5625f; // 0.75^2
        private const float TargetHysteresisMinDeltaSq = 2.25f; // 1.5u^2
        private const float TargetViewportThrottleSeconds = 0.15f;

        private readonly Dictionary<int, SpeculativeRigidbody> remoteTargetBodies =
            new Dictionary<int, SpeculativeRigidbody>();

        private sealed class TargetsState
        {
            internal readonly HashSet<int> remoteTargetScratchLive = new HashSet<int>();
            internal readonly List<int> remoteTargetScratchRetired = new List<int>();
            internal readonly List<AIActor> remoteTargetScratchRelease = new List<AIActor>(16);
            internal readonly HashSet<RoomHandler> targetSelectionRooms = new HashSet<RoomHandler>();
            internal readonly Dictionary<AIActor, EnemyTargetTrack> enemyTargetTracks =
                new Dictionary<AIActor, EnemyTargetTrack>();
            internal readonly TargetCandidate[] targetCandidateScratch = new TargetCandidate[8];
            internal readonly SpeculativeRigidbody[] targetLosIgnoreScratch = new SpeculativeRigidbody[16];
            internal int targetLosIgnoreCount;
            internal int targetLocalFootprintFrame = -1;
            internal RoomHandler targetLocalFootprintRoom;
            internal Func<SpeculativeRigidbody, bool> targetLosInnerExcluder;
            internal Func<SpeculativeRigidbody, bool> targetLosExcluderDelegate;
            internal float targetSelectionTimer;
            internal readonly List<SpeculativeRigidbody> ratBeamCandidateScratch = new List<SpeculativeRigidbody>();
        }

        private readonly TargetsState targetsState = new TargetsState();
        private readonly Dictionary<AIActor, SpeculativeRigidbody> networkEnemyTargets =
            new Dictionary<AIActor, SpeculativeRigidbody>();
        private readonly HashSet<AIActor> targetDropLogged = new HashSet<AIActor>();
        private static readonly FieldInfo CubeChargePrimeTime = AccessTools.Field(typeof(ZeldaChargeBehavior), "m_primeAnimTime");
        private static readonly FieldInfo CubeChargeDirection = AccessTools.Field(typeof(ZeldaChargeBehavior), "m_chargeDir");
        private static readonly FieldInfo CubeChargeEveryFrame = AccessTools.Field(typeof(BehaviorBase), "m_updateEveryFrame");
        private static readonly MethodInfo CubeChargeState = AccessTools.PropertySetter(typeof(ZeldaChargeBehavior), "State");
        private static readonly FieldInfo RatBeamsTargetDataField = AccessTools.Field(typeof(MetalGearRatBeamsBehavior), "m_targetData");
        private static readonly Type RatBeamTargetDataType = typeof(MetalGearRatBeamsBehavior).GetNestedType("TargetData", BindingFlags.NonPublic);
        private static readonly FieldInfo RatBeamHasFixedTargetField = RatBeamTargetDataType != null ? RatBeamTargetDataType.GetField("hasFixedTarget") : null;
        private static readonly FieldInfo RatBeamTargetRigidbodyField = RatBeamTargetDataType != null ? RatBeamTargetDataType.GetField("targetRigidbody") : null;

        private void InstallTargetHooks(Harmony harmony)
        {
            harmony.Patch(typeof(AIBulletBank).GetMethod("PlayerPosition"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("RemoteBulletBankPlayerPosition")));
            harmony.Patch(typeof(AIActor).GetMethod("HasLineOfSightToRigidbody"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("RemoteTargetSightPostfix")));
            MethodInfo losFromPos = AccessTools.Method(typeof(AIActor), "HasLineOfSightToTargetFromPosition",
                new Type[] { typeof(Vector2) });
            if (losFromPos != null)
                harmony.Patch(losFromPos,
                    postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("RemoteTargetSightFromPosPostfix")));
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
            List<SpeculativeRigidbody> candidates = plugin.targetsState.ratBeamCandidateScratch;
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
            if (candidates.Count == 0) return;
            Array targetData = RatBeamsTargetDataField.GetValue(__instance) as Array;
            if (targetData == null) return;
            for (int i = 0; i < targetData.Length; i++)
            {
                object entry = targetData.GetValue(i);
                if (entry == null) continue;
                if ((bool)RatBeamHasFixedTargetField.GetValue(entry)) continue;
                SpeculativeRigidbody chosen = candidates.Count == 1 ? candidates[0]
                    : candidates[UnityEngine.Random.Range(0, candidates.Count)];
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
            if (__result) return;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.hosting || !plugin.LocalVitalsReady()) return;
            if (__instance == null || !__instance.CanTargetPlayers || __instance.CanTargetEnemies
                || __instance.specRigidbody == null || targetRigidbody == null) return;
            Vector2 origin = __instance.LosPoint != null ? __instance.LosPoint.transform.position.XY()
                : __instance.specRigidbody.UnitCenter;
            if (plugin.HasTeammatePenetratingLineOfSight(__instance, origin, targetRigidbody))
                __result = true;
        }

        public static void RemoteTargetSightFromPosPostfix(AIActor __instance, Vector2 hypotheticalPosition,
            ref bool __result)
        {
            if (__result) return;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.hosting || !plugin.LocalVitalsReady()) return;
            if (__instance == null || !__instance.CanTargetPlayers || __instance.CanTargetEnemies
                || __instance.specRigidbody == null) return;
            SpeculativeRigidbody targetRigidbody = __instance.TargetRigidbody;
            if (targetRigidbody == null) return;
            if (plugin.HasTeammatePenetratingLineOfSight(__instance, hypotheticalPosition, targetRigidbody))
                __result = true;
        }

        private bool HasTeammatePenetratingLineOfSight(AIActor actor, Vector2 origin, SpeculativeRigidbody targetRigidbody)
        {
            if (actor == null || targetRigidbody == null || !targetRigidbody.enabled
                || !targetRigidbody.gameObject.activeInHierarchy || !targetRigidbody.CollideWithOthers)
                return false;
            bool isRemote = IsRemoteTargetBody(targetRigidbody);
            bool isLocal = false;
            PlayerController local = GameManager.HasInstance && GameManager.Instance != null
                ? GameManager.Instance.PrimaryPlayer : null;
            if (!isRemote && local != null && local.specRigidbody == targetRigidbody)
                isLocal = true;
            if (!isRemote && !isLocal) return false;

            PixelCollider hitbox = targetRigidbody.HitboxPixelCollider;
            if (hitbox == null || !hitbox.Enabled) return false;
            Vector2 min = hitbox.UnitBottomLeft, max = hitbox.UnitTopRight;
            if (origin.x >= min.x && origin.x <= max.x && origin.y >= min.y && origin.y <= max.y)
                return true;

            int ignoreCount = 0;
            targetsState.targetLosIgnoreScratch[ignoreCount++] = actor.specRigidbody;
            if (local != null && local.specRigidbody != null && local.specRigidbody != targetRigidbody
                && ignoreCount < targetsState.targetLosIgnoreScratch.Length)
            {
                targetsState.targetLosIgnoreScratch[ignoreCount++] = local.specRigidbody;
            }
            foreach (SpeculativeRigidbody proxy in remoteTargetBodies.Values)
            {
                if (proxy != null && proxy != targetRigidbody && ignoreCount < targetsState.targetLosIgnoreScratch.Length)
                    targetsState.targetLosIgnoreScratch[ignoreCount++] = proxy;
            }
            // Only re-cast when there is at least one other player/proxy that could have occluded the ray.
            if (ignoreCount <= 1) return false;
            targetsState.targetLosIgnoreCount = ignoreCount;
            targetsState.targetLosInnerExcluder = actor.m_rigidbodyExcluder;
            if (targetsState.targetLosExcluderDelegate == null)
                targetsState.targetLosExcluderDelegate = TargetLosExcluderCallback;

            Vector2 targetCenter = targetRigidbody.GetUnitCenter(ColliderType.HitBox);
            Vector2 delta = targetCenter - origin;
            float dist = delta.magnitude;
            if (dist <= 0.001f)
            {
                targetsState.targetLosIgnoreCount = 0;
                targetsState.targetLosInnerExcluder = null;
                return true;
            }
            int mask = CollisionMask.GetComplexEnemyVisibilityMask(actor.CanTargetPlayers, actor.CanTargetEnemies);
            RaycastResult result = null;
            bool ok = false;
            try
            {
                bool hit = PhysicsEngine.Instance.Raycast(origin, delta, dist, out result,
                    true, true, mask, null, false, targetsState.targetLosExcluderDelegate, actor.specRigidbody);
                ok = hit && result != null && result.SpeculativeRigidbody == targetRigidbody;
            }
            finally
            {
                if (result != null) RaycastResult.Pool.Free(ref result);
                for (int i = 0; i < ignoreCount; i++) targetsState.targetLosIgnoreScratch[i] = null;
                targetsState.targetLosIgnoreCount = 0;
                targetsState.targetLosInnerExcluder = null;
            }
            return ok;
        }

        private bool TargetLosExcluderCallback(SpeculativeRigidbody body)
        {
            if (body != null)
            {
                for (int i = 0; i < targetsState.targetLosIgnoreCount; i++)
                {
                    if (ReferenceEquals(targetsState.targetLosIgnoreScratch[i], body)) return true;
                }
            }
            return targetsState.targetLosInnerExcluder != null && targetsState.targetLosInnerExcluder(body);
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
            targetsState.remoteTargetScratchLive.Clear();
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
                targetsState.remoteTargetScratchLive.Add(entry.Key);
            }
            targetsState.remoteTargetScratchRetired.Clear();
            foreach (int slot in remoteTargetBodies.Keys)
                if (!targetsState.remoteTargetScratchLive.Contains(slot)) targetsState.remoteTargetScratchRetired.Add(slot);
            foreach (int slot in targetsState.remoteTargetScratchRetired) RemoveRemoteTarget(slot);

            targetsState.targetSelectionTimer -= dt;
            if (targetsState.targetSelectionTimer > 0f) return;
            targetsState.targetSelectionTimer = 0.2f;
            targetsState.targetSelectionRooms.Clear();
            PlayerController local = GameManager.Instance.PrimaryPlayer;
            if (IsLivingLocalRoomOccupant(local)) AddTargetSelectionRoom(local.CurrentRoom);
            foreach (int slot in remoteTargetBodies.Keys) AddTargetSelectionRoom(ResolveRemoteRoom(remotePlayers[slot]));
            foreach (EnemyState state in enemyStates.Values)
            {
                AIActor actor = state.actor;
                if (actor == null || state.floor != hostFloorCounter) continue;
                if (targetsState.targetSelectionRooms.Contains(actor.GetAbsoluteParentRoom())
                    || (actor.IsMimicEnemy && networkEnemyTargets.ContainsKey(actor))) UpdateNetworkEnemyTarget(actor);
                else
                {
                    SpeculativeRigidbody previous;
                    if (networkEnemyTargets.TryGetValue(actor, out previous))
                    {
                        if (actor.OverrideTarget == previous) actor.OverrideTarget = null;
                        networkEnemyTargets.Remove(actor);
                    }
                    targetsState.enemyTargetTracks.Remove(actor);
                }
            }
        }

        private void AddTargetSelectionRoom(RoomHandler room)
        {
            if (room == null) return;
            targetsState.targetSelectionRooms.Add(room);
            foreach (RoomHandler adjacent in room.connectedRooms) targetsState.targetSelectionRooms.Add(adjacent);
        }

        private RoomHandler ResolveRemoteTargetRoomReadOnly(Peer peer)
        {
            if (peer == null || !peer.hasPos) return null;
            if (peer.remoteOccupiedRoom != null) return peer.remoteOccupiedRoom;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return null;
            IntVector2 cell = peer.netPos.IntXY(VectorConversions.Floor);
            if (!gm.Dungeon.data.CheckInBoundsAndValid(cell)) return null;
            return gm.Dungeon.data.GetAbsoluteRoomFromPosition(cell);
        }

        private int GatherRoomTargetCandidates(RoomHandler room, SpeculativeRigidbody chaseTarget)
        {
            int count = 0;
            PlayerController local = GameManager.HasInstance && GameManager.Instance != null
                ? GameManager.Instance.PrimaryPlayer : null;
            if (IsLivingLocalRoomOccupant(local) && !local.IsStealthed && local.specRigidbody != null)
            {
                RoomHandler localRoom = local.CurrentRoom;
                if (localRoom == null)
                {
                    int curFrame = Time.frameCount;
                    if (targetsState.targetLocalFootprintFrame != curFrame)
                    {
                        targetsState.targetLocalFootprintFrame = curFrame;
                        targetsState.targetLocalFootprintRoom = ResolveFootprintRoom(SampleRoomFootprint(local), null);
                    }
                    localRoom = targetsState.targetLocalFootprintRoom;
                }
                if (localRoom == room && count < targetsState.targetCandidateScratch.Length)
                {
                    targetsState.targetCandidateScratch[count].IsLocal = true;
                    targetsState.targetCandidateScratch[count].Slot = 0;
                    targetsState.targetCandidateScratch[count].Body = local.specRigidbody;
                    targetsState.targetCandidateScratch[count].Position = local.specRigidbody.GetUnitCenter(ColliderType.HitBox);
                    targetsState.targetCandidateScratch[count].Room = room;
                    count++;
                }
            }
            foreach (KeyValuePair<int, SpeculativeRigidbody> pair in remoteTargetBodies)
            {
                if (count >= targetsState.targetCandidateScratch.Length) break;
                SpeculativeRigidbody body = pair.Value;
                Peer peer;
                if (body == null || !body.enabled || !body.gameObject.activeInHierarchy || !body.m_initialized) continue;
                if (!remotePlayers.TryGetValue(pair.Key, out peer) || peer == null || peer.remoteStealthed) continue;
                if (!IsRemoteTargetEligible(pair.Key, peer)) continue;
                if (body != chaseTarget && ResolveRemoteTargetRoomReadOnly(peer) != room) continue;
                targetsState.targetCandidateScratch[count].IsLocal = false;
                targetsState.targetCandidateScratch[count].Slot = pair.Key;
                targetsState.targetCandidateScratch[count].Body = body;
                targetsState.targetCandidateScratch[count].Position = body.GetUnitCenter(ColliderType.HitBox);
                targetsState.targetCandidateScratch[count].Room = room;
                count++;
            }
            return count;
        }

        private void UpdateNetworkEnemyTarget(AIActor actor, bool fromViewportHook = false)
        {
            if (actor == null) return;
            float now = Time.unscaledTime;
            EnemyTargetTrack track;
            bool hasTrack = targetsState.enemyTargetTracks.TryGetValue(actor, out track);
            if (fromViewportHook && hasTrack && now - track.LastViewportUpdateAt < TargetViewportThrottleSeconds
                && track.Target != null && track.Target.enabled && track.Target.gameObject.activeInHierarchy)
                return;

            SpeculativeRigidbody previous;
            networkEnemyTargets.TryGetValue(actor, out previous);
            if (!actor.enabled || !actor.gameObject.activeInHierarchy
                || (actor.behaviorSpeculator != null && !actor.behaviorSpeculator.enabled)
                || actor.specRigidbody == null || !actor.specRigidbody.enabled || !actor.specRigidbody.m_initialized)
            {
                if (previous != null && actor.OverrideTarget == previous) actor.OverrideTarget = null;
                networkEnemyTargets.Remove(actor);
                targetsState.enemyTargetTracks.Remove(actor);
                return;
            }
            if (!actor.CanTargetPlayers || actor.CanTargetEnemies || actor.CompanionOwner != null
                || actor.healthHaver == null || actor.healthHaver.IsDead)
            {
                if (previous != null && actor.OverrideTarget == previous) actor.OverrideTarget = null;
                networkEnemyTargets.Remove(actor);
                targetsState.enemyTargetTracks.Remove(actor);
                if (previous != null && CanLogTargetDrop(actor))
                    LogTargetDropDiagnostic(actor, "ineligible canPlayers=" + actor.CanTargetPlayers
                        + " canEnemies=" + actor.CanTargetEnemies + " companion=" + (actor.CompanionOwner != null)
                        + " health=" + (actor.healthHaver != null ? actor.healthHaver.GetCurrentHealth().ToString("0.0") : "null")
                        + " dead=" + (actor.healthHaver != null && actor.healthHaver.IsDead));
                return;
            }
            if (actor.OverrideTarget != null && actor.OverrideTarget != previous) return;
            RoomHandler room = actor.GetAbsoluteParentRoom();
            if (!actor.healthHaver.IsBoss && !(actor.IsMimicEnemy && previous != null) && !CanEngageNetworkRoom(room))
            {
                if (previous != null && actor.OverrideTarget == previous) actor.OverrideTarget = null;
                networkEnemyTargets.Remove(actor);
                targetsState.enemyTargetTracks.Remove(actor);
                return;
            }
            if (actor.IsGone)
            {
                if (previous != null && IsRemoteEnemyTargetInRoom(previous, room))
                    actor.OverrideTarget = previous;
                else
                {
                    if (previous != null && actor.OverrideTarget == previous) actor.OverrideTarget = null;
                    networkEnemyTargets.Remove(actor);
                    targetsState.enemyTargetTracks.Remove(actor);
                }
                return;
            }

            SpeculativeRigidbody nextBody;
            NetworkTargetSelectionKind kind = SelectNetworkEnemyTarget(actor, room, hasTrack ? track : default(EnemyTargetTrack), now, out nextBody);
            if (fromViewportHook) track.LastViewportUpdateAt = now;

            if (kind == NetworkTargetSelectionKind.None)
            {
                if (previous != null && actor.OverrideTarget == previous) actor.OverrideTarget = null;
                networkEnemyTargets.Remove(actor);
                targetsState.enemyTargetTracks.Remove(actor);
                if (previous != null && CanLogTargetDrop(actor))
                {
                    LogTargetDropDiagnostic(actor, "no candidate room=" + (room != null ? room.GetRoomName() : "null")
                        + " proxies=" + remoteTargetBodies.Count);
                }
                return;
            }

            bool switched = !hasTrack || track.Kind != kind || track.Target != nextBody;
            if (switched)
            {
                // Stagger sticky duration slightly by actor instance id to avoid synchronized herd-switching.
                float jitter = ((actor.GetInstanceID() & 0x7) * 0.025f);
                track.LockedUntil = now + TargetStickySeconds + jitter;
            }
            track.Kind = kind;
            track.Target = nextBody;
            targetsState.enemyTargetTracks[actor] = track;

            if (kind == NetworkTargetSelectionKind.LocalHost)
            {
                // Local host won: clear OverrideTarget so native AI targets host naturally (never log as a drop).
                if (previous != null && actor.OverrideTarget == previous) actor.OverrideTarget = null;
                networkEnemyTargets.Remove(actor);
            }
            else
            {
                actor.OverrideTarget = nextBody;
                networkEnemyTargets[actor] = nextBody;
                actor.HasBeenEngaged = true;
            }
        }

        private bool CanLogTargetDrop(AIActor actor)
        {
            if (actor == null) return false;
            if (targetDropLogged.Count >= 64 && !targetDropLogged.Contains(actor)) return false;
            return targetDropLogged.Add(actor);
        }

        private void LogTargetDropDiagnostic(AIActor actor, string reason)
        {
            LogBoth("enemy target dropped: " + actor.name + " guid=" + actor.EnemyGuid + " " + reason);
        }

        private static bool NativeTargetHasObjectPermanence(AIActor actor)
        {
            if (actor == null || actor.behaviorSpeculator == null || actor.behaviorSpeculator.TargetBehaviors == null)
                return false;
            List<TargetBehaviorBase> behaviors = actor.behaviorSpeculator.TargetBehaviors;
            for (int i = 0; i < behaviors.Count; i++)
            {
                TargetPlayerBehavior target = behaviors[i] as TargetPlayerBehavior;
                if (target != null && target.ObjectPermanence) return true;
            }
            return false;
        }

        private NetworkTargetSelectionKind SelectNetworkEnemyTarget(AIActor actor, RoomHandler room,
            EnemyTargetTrack track, float now, out SpeculativeRigidbody selectedBody)
        {
            selectedBody = null;
            if (room == null || actor.specRigidbody == null) return NetworkTargetSelectionKind.None;
            int candidateCount = GatherRoomTargetCandidates(room, actor.IsMimicEnemy ? track.Target : null);
            if (candidateCount == 0) return NetworkTargetSelectionKind.None;

            Vector2 origin = actor.specRigidbody.GetUnitCenter(ColliderType.HitBox);
            bool hasPermanence = NativeTargetHasObjectPermanence(actor);

            // Check if the previously tracked target is still a valid candidate in this room.
            int prevIdx = -1;
            float prevDistSq = float.MaxValue;
            if (track.Kind != NetworkTargetSelectionKind.None && track.Target != null)
            {
                for (int i = 0; i < candidateCount; i++)
                {
                    if (targetsState.targetCandidateScratch[i].Body == track.Target)
                    {
                        prevIdx = i;
                        prevDistSq = (targetsState.targetCandidateScratch[i].Position - origin).sqrMagnitude;
                        break;
                    }
                }
            }

            if (prevIdx >= 0 && actor.SuppressTargetSwitch)
            {
                selectedBody = targetsState.targetCandidateScratch[prevIdx].Body;
                return targetsState.targetCandidateScratch[prevIdx].IsLocal
                    ? NetworkTargetSelectionKind.LocalHost
                    : NetworkTargetSelectionKind.RemoteProxy;
            }

            // Tier 1: candidates with LOS (or retained object permanence); Tier 2: nearest same-room fallback.
            int bestLosIdx = -1;
            float bestLosDistSq = float.MaxValue;
            int bestFallbackIdx = -1;
            float bestFallbackDistSq = float.MaxValue;
            bool prevHasLos = false;

            for (int i = 0; i < candidateCount; i++)
            {
                float dSq = (targetsState.targetCandidateScratch[i].Position - origin).sqrMagnitude;
                if (dSq < bestFallbackDistSq)
                {
                    bestFallbackDistSq = dSq;
                    bestFallbackIdx = i;
                }
                bool hasLos = (i == prevIdx && hasPermanence)
                    || actor.HasLineOfSightToRigidbody(targetsState.targetCandidateScratch[i].Body);
                if (i == prevIdx) prevHasLos = hasLos;
                if (hasLos && dSq < bestLosDistSq)
                {
                    bestLosDistSq = dSq;
                    bestLosIdx = i;
                }
            }

            int chosenIdx = bestLosIdx >= 0 ? bestLosIdx : bestFallbackIdx;
            float chosenDistSq = bestLosIdx >= 0 ? bestLosDistSq : bestFallbackDistSq;

            // Sticky lock & hysteresis: keep previous candidate unless challenger is decisively closer
            // or previous lost LOS while challenger has LOS.
            if (prevIdx >= 0 && chosenIdx != prevIdx)
            {
                bool chosenHasLos = bestLosIdx >= 0;
                bool upgradedToLos = chosenHasLos && !prevHasLos;
                if (!upgradedToLos)
                {
                    bool stickyActive = now < track.LockedUntil;
                    bool decisivelyCloser = chosenDistSq < prevDistSq * TargetHysteresisRatioSq
                        && (prevDistSq - chosenDistSq) > TargetHysteresisMinDeltaSq;
                    if (stickyActive || !decisivelyCloser)
                        chosenIdx = prevIdx;
                }
            }

            if (chosenIdx < 0) return NetworkTargetSelectionKind.None;
            selectedBody = targetsState.targetCandidateScratch[chosenIdx].Body;
            return targetsState.targetCandidateScratch[chosenIdx].IsLocal
                ? NetworkTargetSelectionKind.LocalHost
                : NetworkTargetSelectionKind.RemoteProxy;
        }

        private void RemoveRemoteTarget(int slot)
        {
            SpeculativeRigidbody body;
            if (!remoteTargetBodies.TryGetValue(slot, out body)) return;
            targetsState.remoteTargetScratchRelease.Clear();
            foreach (KeyValuePair<AIActor, SpeculativeRigidbody> entry in networkEnemyTargets)
                if (entry.Value == body) targetsState.remoteTargetScratchRelease.Add(entry.Key);
            for (int i = 0; i < targetsState.remoteTargetScratchRelease.Count; i++)
            {
                AIActor actor = targetsState.remoteTargetScratchRelease[i];
                if (actor != null && actor.OverrideTarget == body) actor.OverrideTarget = null;
                networkEnemyTargets.Remove(actor);
                targetsState.enemyTargetTracks.Remove(actor);
            }
            targetsState.remoteTargetScratchRelease.Clear();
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
            targetsState.enemyTargetTracks.Clear();
            targetsState.targetLocalFootprintFrame = -1;
            targetsState.targetLocalFootprintRoom = null;
            targetDropLogged.Clear();
            foreach (SpeculativeRigidbody body in remoteTargetBodies.Values)
                if (body != null)
                {
                    body.enabled = false;
                    body.CollideWithOthers = false;
                    UnityEngine.Object.Destroy(body.gameObject);
                }
            remoteTargetBodies.Clear();
            targetsState.targetSelectionRooms.Clear();
            targetsState.targetSelectionTimer = 0f;
        }
    }
}
