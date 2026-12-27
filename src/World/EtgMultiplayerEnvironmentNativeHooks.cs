using System;
using System.Collections.Generic;
using System.Net;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {

        public static void TablePlayerFlipPrefix(FlippableCover __instance, SpeculativeRigidbody flipperRigidbody, out FlippableCover __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            __state = plugin != null ? plugin.environmentState.playerTableFlipSource : null;
            if (plugin == null || !plugin.sessionStarted) return;
            plugin.environmentState.replayQueue.BeginTableFlip(__instance, flipperRigidbody.gameActor is PlayerController);
        }

        public static void TablePlayerFlipFinalizer(FlippableCover __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null) plugin.environmentState.replayQueue.RestoreTableFlipSource(__state);
        }

        // R9.9b: a client still never decides the table's state in its own world, but the flip its own
        // trigger resolved is submitted as a transaction instead of being dropped.  Silently returning
        // false (the old behaviour) meant a client's roll, Table Tech chain or native call left the
        // table upright in *every* world - measured on the previous candidates as the dedicated
        // room-object case reporting `flipped=False potBroken=True` on all four ends, i.e. the break
        // half of the same contract worked and the flip half never happened at all.
        public static bool TableFlipPrefix(FlippableCover __instance, DungeonData.Direction flipDirection)
        {
            // Freeze the network identity before native flip/push changes the pose.
            TableId(__instance);
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.environmentState.replayingTableFlip) return true;
            if (!plugin.IsClient)
            {
                plugin.CaptureTableFlipOrigin(__instance);
                return true;
            }
            if (__instance == null || __instance.IsFlipped) return true;
            plugin.SendEnvironmentFlipRequest(__instance, (byte)flipDirection, plugin.environmentState.playerTableFlipSource == __instance);
            return false;
        }

        // P5-23：陷阱触发的**铰链**。设计取舍与桌子翻转不同，必须写清原因：
        //  * 本端**保留**原生触发（返回 true）—— 陷阱对本端玩家的伤害是**本地结算**的
        //    （玩家受伤走 `MsgVitalsReport` 那条链），若像翻桌那样 `return false`，
        //    踩到尖刺的玩家将**永远不会受伤**；
        //  * 客户端**同时**发一条上行，让主机把"这台陷阱已触发"广播出去，其它端据此回放；
        //  * 回放侧自带幂等：原生 `Trigger()` 只在 `m_state == State.Ready` 时生效
        //    （`decompiled/BasicTrapController.cs:243`），所以"本端已触发 + 收到广播"不会二次触发。
        private bool IsRegularBasicTrap(BasicTrapController trap)
        {
            return trap != null && !(trap is ProjectileTrapController) && !challengeFlameTraps.ContainsKey(trap);
        }

        private bool IsPointNearDownedTeammate(Vector2 pos)
        {
            return IsSegmentNearDownedTeammate(pos, pos);
        }

        private bool IsTrapNearDownedTeammate(Vector2 trapPos)
        {
            return IsPointNearDownedTeammate(trapPos);
        }

        private bool IsSegmentNearDownedTeammate(Vector2 start, Vector2 end)
        {
            if (!sessionStarted) return false;
            const float SuppressRadiusSq = 2.6f * 2.6f;
            Vector2 seg = end - start;
            float segLenSq = seg.sqrMagnitude;
            foreach (KeyValuePair<int, CoopLife> pair in coopLives)
            {
                CoopLife life = pair.Value;
                Vector2 downPos;
                if (life.reason == LifeReasonMidRunWait || life.identity == Guid.Empty
                    || !TryCoopAnchor(pair.Key, out downPos) || life.identity != ParticipantForSlot(pair.Key)) continue;
                float t = segLenSq > 0.0001f ? Mathf.Clamp01(Vector2.Dot(downPos - start, seg) / segLenSq) : 0f;
                Vector2 closest = start + seg * t;
                if ((downPos - closest).sqrMagnitude <= SuppressRadiusSq)
                    return true;
            }
            return false;
        }

        private bool ShouldSuppressTrapDamageForRescue(HealthHaver health, string sourceName, DamageCategory category)
        {
            if (!sessionStarted || health == null) return false;
            PlayerController player = health.GetComponent<PlayerController>();
            if (player == null) return false;
            if (!string.IsNullOrEmpty(sourceName) && (
                string.Equals(sourceName, StringTableManager.GetEnemiesString("#SHRINE"), StringComparison.Ordinal)
                || string.Equals(sourceName, StringTableManager.GetEnemiesString("#DEMONFACE"), StringComparison.Ordinal)))
                return false;
            // Native forge impacts use Normal damage even when the target entered rescue range mid-swing.
            bool isTrapDamage = category == DamageCategory.Environment
                || (!string.IsNullOrEmpty(sourceName)
                    && (string.Equals(sourceName, StringTableManager.GetEnemiesString("#TRAP"), StringComparison.Ordinal)
                        || (category == DamageCategory.Normal && string.Equals(sourceName,
                            StringTableManager.GetEnemiesString("#FORGE_HAMMER", 0), StringComparison.Ordinal))));
            return isTrapDamage && IsPointNearDownedTeammate(player.CenterPosition);
        }

        public static bool BasicTrapDamageRescueGuardPrefix(BasicTrapController __instance, SpeculativeRigidbody __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null || __0 == null) return true;
            if (__0.GetComponent<PlayerController>() != null
                && (plugin.IsPointNearDownedTeammate(__0.UnitCenter)
                    || plugin.IsTrapNearDownedTeammate((Vector2)__instance.transform.position)))
                return false;
            return true;
        }

        public static bool ProjectileTrapRescueGuardPrefix(ProjectileTrapController __instance, SpeculativeRigidbody __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null) return true;
            Vector2 origin = __instance.shootPoint != null
                ? (Vector2)__instance.shootPoint.position
                : (Vector2)__instance.transform.position;
            Vector2 dir = DungeonData.GetIntVector2FromDirection(__instance.shootDirection).ToVector2();
            if (plugin.IsTrapNearDownedTeammate((Vector2)__instance.transform.position)
                || plugin.IsSegmentNearDownedTeammate(origin, origin + dir * 24f))
            {
                if (__instance.triggerMethod == BasicTrapController.TriggerMethod.Timer && __instance.m_triggerTimer < 0f)
                    __instance.m_triggerTimer = Mathf.Max(0f, __instance.m_triggerTimer + __instance.GetNextTriggerTimerDelay());
                return false;
            }
            if (__instance.triggerMethod == BasicTrapController.TriggerMethod.Timer
                || plugin.challengeFlameTraps.ContainsKey(__instance)) return true;
            // The derived implementation shoots even if its base rejects a busy trigger.
            if (__instance.m_state != BasicTrapController.State.Ready || __instance.m_disabledTimer > 0f)
                return false;
            PlayerController actor = __0 != null ? __0.gameActor as PlayerController : null;
            if (actor != null && (IsNetworkGhost(actor) || plugin.IsPointNearDownedTeammate(__0.UnitCenter)))
                return false;
            if (plugin.IsClient && plugin.replayingModuleTrap != __instance)
                return !plugin.RequestModuleTrap(__instance, __0);
            EnvironmentState last;
            return !plugin.hosting || !plugin.environmentState.environmentStates.TryGetValue(
                EnvironmentId(EnvironmentTrap, __instance), out last) || last.moduleTriggerFrame != Time.frameCount;
        }

        public static bool PitTrapBeginStateRescuePrefix(PitTrapController __instance, object __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null || __0 == null) return true;
            Vector2 center = __instance.specRigidbody != null
                ? __instance.specRigidbody.UnitCenter
                : (Vector2)__instance.transform.position + new Vector2(__instance.placeableWidth * 0.5f, __instance.placeableHeight * 0.5f);
            if (Convert.ToInt32(__0) == 2 && plugin.IsTrapNearDownedTeammate(center))
                return false;
            return true;
        }

        public static bool PathingTrapDamageRescueGuardPrefix(PathingTrapController __instance, SpeculativeRigidbody __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null || __0 == null) return true;
            if (__0.gameActor is PlayerController
                && (plugin.IsPointNearDownedTeammate(__0.UnitCenter)
                    || plugin.IsTrapNearDownedTeammate((Vector2)__instance.transform.position)))
                return false;
            return true;
        }

        public static bool SimpleTurretUpdatePrefix(SimpleTurretController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null) return true;
            // Sibling of #16: SimpleTurretController is host-authoritative; never run local
            // unsynced firing on clients, and gate host firing on a living player in m_parentRoom.
            if (plugin.IsClient) return false;
            RoomHandler parentRoom = __instance.m_parentRoom;
            if (parentRoom == null) return true;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            PlayerController host = gm != null ? gm.PrimaryPlayer : null;
            if (host != null && !host.healthHaver.IsDead && !host.IsGhost && host.CurrentRoom == parentRoom)
                return true;
            bool anyRemoteInRoom = false;
            if (gm != null && gm.Dungeon != null && gm.Dungeon.data != null)
            {
                foreach (KeyValuePair<int, Peer> kv in plugin.remotePlayers)
                {
                    Peer peer = kv.Value;
                    if (peer == null || !peer.hasPos || peer.floor != plugin.hostFloorCounter
                        || plugin.IsCoopDown(kv.Key)) continue;
                    RoomHandler peerRoom = gm.Dungeon.data.GetAbsoluteRoomFromPosition(
                        ((Vector2)peer.netPos).ToIntVector2(VectorConversions.Floor));
                    if (peerRoom == parentRoom) { anyRemoteInRoom = true; break; }
                }
            }
            if (!anyRemoteInRoom) return false;
            if (!__instance.m_active) return false;
            float awake = __instance.m_awakeTimer - BraveTime.DeltaTime;
            __instance.m_awakeTimer = awake;
            if (awake > 0f) return false;
            float fireTimer = __instance.m_fireTimer - BraveTime.DeltaTime;
            if (fireTimer <= 0f && __instance.BarrelTransform != null)
            {
                __instance.FireBullet(__instance.BarrelTransform, __instance.ShootDirection, "default");
                fireTimer = __instance.TimeBetweenShots;
            }
            __instance.m_fireTimer = fireTimer;
            return false;
        }

        public static bool CartTurretUpdatePrefix(CartTurretController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null) return true;
            // Cart turrets are host-authoritative; never run local turret AI / unsynced firing on clients.
            if (plugin.IsClient) return false;
            RoomHandler parentRoom = __instance.m_parentRoom;
            if (parentRoom == null) return true;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return false;
            PlayerController host = gm.PrimaryPlayer;
            if (host != null && !host.healthHaver.IsDead && !host.IsGhost && host.CurrentRoom == parentRoom)
                return true;

            Vector2 turretPos = __instance.transform.position;
            bool hasRemoteTarget = false;
            Vector2 bestTargetPos = Vector2.zero;
            float bestDistSq = float.MaxValue;
            foreach (KeyValuePair<int, Peer> kv in plugin.remotePlayers)
            {
                Peer peer = kv.Value;
                if (peer == null || !peer.hasPos || peer.floor != plugin.hostFloorCounter
                    || plugin.IsCoopDown(kv.Key)) continue;
                RoomHandler peerRoom = gm.Dungeon.data.GetAbsoluteRoomFromPosition(
                    ((Vector2)peer.netPos).ToIntVector2(VectorConversions.Floor));
                if (peerRoom != parentRoom) continue;
                Vector2 aimPos = peer.netPos;
                PlayerVitals vitals;
                if (plugin.playerVitals.TryGetValue(kv.Key, out vitals)) aimPos += vitals.hitboxOffset;
                float distSq = (aimPos - turretPos).sqrMagnitude;
                if (distSq < bestDistSq)
                {
                    bestDistSq = distSq;
                    bestTargetPos = aimPos;
                    hasRemoteTarget = true;
                }
            }

            if (!hasRemoteTarget)
            {
                __instance.m_targetPlayer = null;
                return false;
            }

            if (!__instance.m_active)
                return false;

            float awake = __instance.m_awakeTimer - BraveTime.DeltaTime;
            __instance.m_awakeTimer = awake;
            if (awake > 0f) return false;

            float angle = BraveMathCollege.Atan2Degrees(bestTargetPos - turretPos);
            if (!float.IsNaN(angle) && !float.IsInfinity(angle))
            {
                __instance.transform.rotation = Quaternion.Euler(0f, 0f, angle);
                float fireTimer = __instance.m_fireTimer - BraveTime.DeltaTime;
                if (fireTimer <= 0f && __instance.BarrelTransform != null)
                {
                    __instance.FireBullet(__instance.BarrelTransform, angle, "default");
                    fireTimer = __instance.TimeBetweenShots;
                }
                __instance.m_fireTimer = fireTimer;
            }
            return false;
        }

        public static bool BasicTrapTriggerTrapPrefix(BasicTrapController __instance, SpeculativeRigidbody __0, out bool __state)
        {
            int state = (__instance != null && ChallengeTrapPhase != null)
                ? Convert.ToInt32(ChallengeTrapPhase.GetValue(__instance)) : -1;
            float disabled = (__instance != null && ChallengeTrapDisabledTimer != null)
                ? (float)ChallengeTrapDisabledTimer.GetValue(__instance) : 0f;
            __state = state == 0 && disabled <= 0f;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            if (__instance != null && (plugin.IsTrapNearDownedTeammate((Vector2)__instance.transform.position)
                || (__0 != null && __0.gameActor is PlayerController && plugin.IsPointNearDownedTeammate(__0.UnitCenter))))
            {
                if (__instance.triggerMethod == BasicTrapController.TriggerMethod.Timer && ChallengeTrapTriggerTimer != null)
                {
                    object curObj = ChallengeTrapTriggerTimer.GetValue(__instance);
                    float cur = curObj is float ? (float)curObj : 0f;
                    ChallengeTrapTriggerTimer.SetValue(__instance, Mathf.Max(cur, 1.5f));
                }
                __state = false;
                return false;
            }
            if (!plugin.IsRegularBasicTrap(__instance)) return true;
            if (plugin.environmentState.replayingTrap) return true;
            if (__0 != null)
            {
                PlayerController actor = __0.gameActor as PlayerController;
                if (actor != null && IsNetworkGhost(actor)) return false;
            }
            if (plugin.IsClient)
            {
                if (__instance.triggerMethod == BasicTrapController.TriggerMethod.Timer) return false;
                if (__state) plugin.SendEnvironmentTrapRequest(__instance);
                return true;
            }
            return true;
        }

        public static void BasicTrapTriggerTrapPostfix(BasicTrapController __instance, bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.sessionStarted || plugin.environmentState.replayingTrap
                || !__state || !plugin.IsRegularBasicTrap(__instance)) return;
            if (ChallengeTrapPhase != null && Convert.ToInt32(ChallengeTrapPhase.GetValue(__instance)) != 0)
            {
                if (__instance.triggerMethod == BasicTrapController.TriggerMethod.Timer)
                {
                    Dungeonator.RoomHandler trapRoom = __instance.transform != null
                        ? __instance.transform.position.GetAbsoluteRoom() : null;
                    if (trapRoom != null && !plugin.IsAnyPlayerInRoomOrAdjacent(trapRoom)) return;
                }
                plugin.PublishTrapTriggered(__instance);
            }
        }

        private static bool IsRoomOrAdjacent(Dungeonator.RoomHandler playerRoom, Dungeonator.RoomHandler targetRoom)
        {
            if (playerRoom == null || targetRoom == null) return false;
            if (playerRoom == targetRoom) return true;
            if (playerRoom.connectedRooms != null)
            {
                for (int i = 0; i < playerRoom.connectedRooms.Count; i++)
                    if (playerRoom.connectedRooms[i] == targetRoom) return true;
            }
            if (targetRoom.connectedRooms != null)
            {
                for (int i = 0; i < targetRoom.connectedRooms.Count; i++)
                    if (targetRoom.connectedRooms[i] == playerRoom) return true;
            }
            return false;
        }

        private bool IsAnyPlayerInRoomOrAdjacent(Dungeonator.RoomHandler room)
        {
            if (room == null) return true;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm != null && gm.PrimaryPlayer != null && IsRoomOrAdjacent(gm.PrimaryPlayer.CurrentRoom, room))
                return true;
            if (gm != null && gm.Dungeon != null && gm.Dungeon.data != null)
            {
                foreach (Peer peer in remotePlayers.Values)
                {
                    if (peer == null || !peer.hasPos) continue;
                    Dungeonator.RoomHandler pr = gm.Dungeon.data.GetAbsoluteRoomFromPosition(
                        new IntVector2(Mathf.FloorToInt(peer.netPos.x), Mathf.FloorToInt(peer.netPos.y)));
                    if (IsRoomOrAdjacent(pr, room)) return true;
                }
            }
            return false;
        }

        public static bool MineCartSwitchCollisionPrefix(MineCartSwitch __instance, CollisionData __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null || __0 == null
                || __0.OtherRigidbody == null || __0.OtherRigidbody.projectile == null) return true;
            Projectile proj = __0.OtherRigidbody.projectile;
            if (plugin.projectilesState.remoteProjectileIds.ContainsKey(proj)) return false;
            if (plugin.IsClient)
            {
                PlayerController owner = proj.Owner as PlayerController;
                if (owner != null && !IsNetworkGhost(owner)) plugin.SendEnvironmentTrapRequest(__instance);
                return false;
            }
            return true;
        }

        public static void MineCartSwitchCollisionPostfix(MineCartSwitch __instance, CollisionData __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.sessionStarted || __instance == null || __0 == null
                || __0.OtherRigidbody == null || __0.OtherRigidbody.projectile == null) return;
            if (plugin.projectilesState.remoteProjectileIds.ContainsKey(__0.OtherRigidbody.projectile)) return;
            RoomHandler room = __instance.GetAbsoluteParentRoom();
            if (room == null) return;
            List<PathMover> movers = room.GetComponentsInRoom<PathMover>();
            if (movers == null || movers.Count == 0 || movers[0] == null) return;
            plugin.PublishMineCartSwitchState(__instance, movers[0].IsUsingAlternateTargets);
        }

        public static void ChestRoomEnteredPrefix(Chest __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.IsClient || __instance == null
                || IsNpcPersonalReward(__instance)) return;
            __instance.m_hasBeenCheckedForFuses = true;
        }

        public static void ChestTriggerCountdownPostfix(Chest __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.sessionStarted || __instance == null
                || IsNpcPersonalReward(__instance)) return;
            if (__instance.extantFuse != null)
                plugin.PublishChestFuseState(__instance, EnvironmentChestFuseLit);
        }

        public static void ChestFuseCountdownPostfix(Chest __instance, ref System.Collections.IEnumerator __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null || __result == null) return;
            if (plugin.IsClient)
            {
                // Keep the native prefab, but never advance its gameplay countdown on a network replay.
                EnvironmentState state = plugin.environmentState.lightingClientChest;
                if (state != null && state.fuseChest == __instance)
                    __result = plugin.PlayClientChestFuse(state, __instance.extantFuse);
            }
            else if (!IsNpcPersonalReward(__instance))
                __result = plugin.ObserveHostChestFuse(__instance, __result);
        }

        private System.Collections.IEnumerator PlayClientChestFuse(EnvironmentState state, ChestFuseController fuse)
        {
            Chest chest = state.fuseChest;
            bool extinguishRequested = false;
            // Cache the full prefab length before a late first frame hides spent segments.
            fuse.CalcLength();
            while (state.ledger != null && chest != null && !chest.IsBroken && !chest.IsOpen
                && !chest.PreventFuse && fuse != null && chest.extantFuse == fuse)
            {
                float remaining = state.fuseEndsAt - BraveTime.ScaledTimeSinceStartup;
                float progress = Mathf.Clamp01(1f - remaining / ChestFuseDuration);
                // Native playback returns the last segment it resizes, so clear the tail first.
                float left = (1f - progress) * fuse.totalLength;
                foreach (tk2dTiledSprite segment in fuse.fuseSegmentsInOrderOfAppearance)
                {
                    float width = segment.dimensions.x;
                    if (left <= 0f && width > 0f) segment.dimensions = segment.dimensions.WithX(0f);
                    left -= width;
                }
                Vector2? spark = fuse.SetFuseCompletion(progress);
                if (remaining <= 0f) yield break;
                if (!extinguishRequested && spark.HasValue)
                {
                    IntVector2 cell = (spark.Value / DeadlyDeadlyGoopManager.GOOP_GRID_SIZE).ToIntVector2(VectorConversions.Floor);
                    DeadlyDeadlyGoopManager goop;
                    if (DeadlyDeadlyGoopManager.allGoopPositionMap.TryGetValue(cell, out goop) && !goop.goopDefinition.CanBeIgnited)
                    {
                        // A local replica can sit across a half-cell boundary from the host's ignition.
                        int trapId = ComputeEnvironmentId(EnvironmentTrap, state.position);
                        extinguishRequested = SendCustomEnvironmentTrapRequest(trapId, state.position, ChestFuseExtinguishTrapAction);
                    }
                }
                yield return null;
            }
        }

        private System.Collections.IEnumerator ObserveHostChestFuse(Chest chest, System.Collections.IEnumerator inner)
        {
            while (inner != null && inner.MoveNext())
                yield return inner.Current;
            if (chest == null || !sessionStarted || IsClient) yield break;
            if (!chest.IsBroken && !chest.IsOpen)
                PublishChestFuseState(chest, EnvironmentChestFuseKilled);
            else
            {
                int id = EnvironmentId(EnvironmentChest, chest);
                EnvironmentState state;
                if (id > 0 && environmentState.environmentStates.TryGetValue(id, out state)
                    && state.lastStatus == EnvironmentChestFuseLit)
                    FinishHostChestFuse(state, chest.IsBroken);
            }
        }

        private static void FinishHostChestFuse(EnvironmentState state, bool broken)
        {
            // The next snapshot must supersede the ignition already held by clients.
            state.revision++;
            if (state.revision == 0) state.revision = 1;
            if (broken) state.destroyed = true;
            state.lastStatus = broken ? EnvironmentBroken : EnvironmentOpened;
        }

        public static void ChestForceKillFusePrefix(Chest __instance, out bool __state)
        {
            __state = __instance != null && __instance.extantFuse != null;
        }

        public static void ChestForceKillFusePostfix(Chest __instance, bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (!__state || plugin == null || plugin.IsClient || !plugin.sessionStarted || __instance == null
                || __instance.IsBroken || __instance.IsOpen || IsNpcPersonalReward(__instance)) return;
            plugin.PublishChestFuseState(__instance, EnvironmentChestFuseKilled);
        }

        public static bool ChestExplodeInSadnessPrefix(Chest __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.IsClient || plugin.environmentState.replayingChestFuse
                || __instance == null || IsNpcPersonalReward(__instance)) return true;
            return false;
        }

        public static void ChestExplodeInSadnessPostfix(Chest __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.sessionStarted || __instance == null
                || !__instance.IsBroken || IsNpcPersonalReward(__instance)) return;
            plugin.PublishChestFuseState(__instance, EnvironmentChestFuseExploded);
        }

        public static bool FlamePipeCollisionPrefix(ForgeFlamePipeController __instance, CollisionData __0, out bool __state)
        {
            __state = __instance != null && __instance.m_hasBurst;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null || __0 == null
                || __0.OtherRigidbody == null || __0.OtherRigidbody.projectile == null) return true;
            Projectile proj = __0.OtherRigidbody.projectile;
            if (plugin.projectilesState.remoteProjectileIds.ContainsKey(proj)) return false;
            if (plugin.IsClient)
            {
                if (!__state)
                {
                    PlayerController owner = proj.Owner as PlayerController;
                    if (owner != null && !IsNetworkGhost(owner))
                    {
                        int key = __instance.GetInstanceID();
                        float lastAt;
                        float now = Time.unscaledTime;
                        if (!plugin.environmentState.flamePipeRequestAt.TryGetValue(key, out lastAt) || now - lastAt >= 0.25f)
                        {
                            plugin.environmentState.flamePipeRequestAt[key] = now;
                            plugin.SendEnvironmentTrapRequest(__instance);
                        }
                    }
                }
                return false;
            }
            return true;
        }

        public static void FlamePipeCollisionPostfix(ForgeFlamePipeController __instance, bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.sessionStarted || __state || __instance == null) return;
            if (__instance.m_hasBurst)
                plugin.PublishFlamePipeBurst(__instance);
        }

        public static bool FlamePipeBeamPrefix(ForgeFlamePipeController __instance, BeamController __0, out bool __state)
        {
            __state = __instance != null && __instance.m_hasBurst;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null) return true;
            PlayerController owner = __0 != null ? __0.Owner as PlayerController : null;
            if (owner != null && IsNetworkGhost(owner)) return false;
            if (plugin.IsClient)
            {
                if (!__state && owner != null)
                {
                    int key = __instance.GetInstanceID();
                    float lastAt;
                    float now = Time.unscaledTime;
                    if (!plugin.environmentState.flamePipeRequestAt.TryGetValue(key, out lastAt) || now - lastAt >= 0.25f)
                    {
                        plugin.environmentState.flamePipeRequestAt[key] = now;
                        plugin.SendEnvironmentTrapRequest(__instance);
                    }
                }
                return false;
            }
            return true;
        }

        public static void FlamePipeBeamPostfix(ForgeFlamePipeController __instance, bool __state)
        {
            FlamePipeCollisionPostfix(__instance, __state);
        }

        public static bool BrazierInteractPrefix(BrazierController __instance, PlayerController __0, out bool __state)
        {
            __state = __instance != null && __instance.m_flipped;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.environmentState.replayingTrap || __instance == null) return true;
            if (__0 == null || IsNetworkGhost(__0)) return false;
            if (plugin.IsClient)
            {
                if (!__state && __instance.specRigidbody != null && __0.specRigidbody != null)
                {
                    Vector2 d = __instance.specRigidbody.UnitCenter - __0.specRigidbody.UnitCenter;
                    plugin.SendEnvironmentTrapRequest(__instance, EncodeBrazierFlipVector(d.x, d.y));
                }
                return false;
            }
            return true;
        }

        public static void BrazierInteractPostfix(BrazierController __instance, bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.sessionStarted || plugin.environmentState.replayingTrap
                || __state || __instance == null) return;
            if (__instance.m_flipped)
            {
                Vector2 v = __instance.m_cachedFlipVector;
                plugin.PublishBrazierState(__instance, EncodeBrazierFlipVector(v.x, v.y), false);
            }
        }

        public static bool BrazierCollisionPrefix(BrazierController __instance, PlayerController __0, out bool __state)
        {
            __state = __instance != null && __instance.specRigidbody != null && __instance.specRigidbody.enabled;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.environmentState.replayingTrap || __instance == null) return true;
            if (__0 == null || IsNetworkGhost(__0)) return false;
            if (plugin.IsClient && __state)
            {
                bool flipped = __instance.m_flipped;
                float flipTime = __instance.m_flipTime;
                if ((__0.IsDodgeRolling || flipped) && (__0.IsDodgeRolling || !(Time.realtimeSinceStartup - flipTime < 0.25f)))
                    plugin.SendEnvironmentTrapRequest(__instance, BrazierActionBreak);
                return true;
            }
            return true;
        }

        public static void BrazierCollisionPostfix(BrazierController __instance, bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.sessionStarted || plugin.environmentState.replayingTrap
                || !__state || __instance == null) return;
            if (__instance.specRigidbody == null || !__instance.specRigidbody.enabled)
                plugin.PublishBrazierState(__instance, BrazierActionBreak, true);
        }

        public static bool WarpWingTriggerPrefix(SpeculativeRigidbody __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __0 == null) return true;
            PlayerController p = __0.GetComponent<PlayerController>();
            return p == null || !IsNetworkGhost(p);
        }

        public static bool WarpWingTeleportPrefix(PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __0 == null) return true;
            return !IsNetworkGhost(__0);
        }

        public static bool MarineLavaTriggerPrefix(SpeculativeRigidbody __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            PlayerController p = __0 != null ? __0.GetComponent<PlayerController>() : null;
            return p != null && !IsNetworkGhost(p);
        }

        public static bool AlarmMushroomCollisionPrefix(AlarmMushroom __instance, SpeculativeRigidbody __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null || __0 == null) return true;
            PlayerController p = __0.GetComponent<PlayerController>();
            if (p == null || IsNetworkGhost(p)) return false;
            if (plugin.IsClient)
            {
                if (!__instance.m_triggered)
                {
                    int key = __instance.GetInstanceID();
                    float lastAt;
                    float now = Time.unscaledTime;
                    if (!plugin.environmentState.alarmMushroomRequestAt.TryGetValue(key, out lastAt) || now - lastAt >= 0.5f)
                    {
                        plugin.environmentState.alarmMushroomRequestAt[key] = now;
                        plugin.SendEnvironmentTrapRequest(__instance);
                    }
                }
                return false;
            }
            return true;
        }

        public static bool AlarmMushroomTriggerPrefix(AlarmMushroom __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null) return true;
            if (plugin.IsClient) return false;
            if (!__instance.m_triggered) plugin.PublishAlarmMushroomTriggered(__instance);
            return true;
        }

        public static bool WarpPointTriggerPrefix(SpeculativeRigidbody __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __0 == null) return true;
            PlayerController p = __0.GetComponent<PlayerController>();
            return p == null || !IsNetworkGhost(p);
        }

        public static bool BabyDragunJailUpdatePrefix(BabyDragunJailController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null) return true;
            if (plugin.IsClient) return false;
            if (Dungeon.IsGenerating) return true;
            RoomHandler room = __instance.m_room;
            int eaten = __instance.m_itemsEaten;
            if (room == null || eaten >= __instance.RequiredItems) return true;
            if (GameManager.HasInstance && GameManager.Instance.AllPlayers != null)
            {
                for (int i = 0; i < GameManager.Instance.AllPlayers.Length; i++)
                {
                    PlayerController p = GameManager.Instance.AllPlayers[i];
                    if (p != null && !IsNetworkGhost(p) && p.CurrentRoom == room) return true;
                }
            }
            bool remoteInRoom = false;
            foreach (Peer peer in plugin.remotePlayers.Values)
            {
                if (plugin.ResolveRemoteRoom(peer) == room) { remoteInRoom = true; break; }
            }
            if (!remoteInRoom) return true;

            for (int j = 0; j < StaticReferenceManager.AllDebris.Count; j++)
            {
                DebrisObject debris = StaticReferenceManager.AllDebris[j];
                if ((bool)debris && debris.IsPickupObject && debris.Static)
                {
                    PickupObject pickup = debris.GetComponentInChildren<PickupObject>();
                    if ((bool)pickup && !(pickup is GungeonEggItem))
                        __instance.AttemptSellItem(pickup);
                }
            }
            if (!__instance.m_currentlySellingAnItem && __instance.CagedBabyDragun != null)
            {
                for (int k = 0; k < StaticReferenceManager.AllNpcs.Count; k++)
                {
                    TalkDoerLite npc = StaticReferenceManager.AllNpcs[k];
                    if ((bool)npc && npc.name.Contains("ResourcefulRat_Beaten") && npc.specRigidbody != null)
                    {
                        float dist = (npc.specRigidbody.UnitCenter - __instance.CagedBabyDragun.WorldCenter).magnitude;
                        if (dist < 3f)
                        {
                            RoomHandler.unassignedInteractableObjects.Remove(npc);
                            __instance.StartCoroutine(__instance.EatCorpse(npc));
                        }
                    }
                }
            }
            return false;
        }

        // Capture the accepted feed, not every debris object scanned by Update. The grant
        // runs after the native animation; players may have changed rooms in the meantime.
        public static void BabyDragunFeedPrefix(BabyDragunJailController __instance, Component __0)
        {
            EtgMultiplayerPlugin p = Instance;
            if (p == null || !p.sessionStarted || p.IsClient) return;
            int id = __instance.GetInstanceID();
            Guid? previous;
            if (p.environmentState.hostBabyDragunFeeder.TryGetValue(id, out previous) && !previous.HasValue) return;
            PickupObject item = __0 as PickupObject;
            NetPickup entry;
            p.environmentState.hostBabyDragunFeeder[id] = item != null && p.netPickupsByObject.TryGetValue(item.GetInstanceID(), out entry)
                && (entry.state.flags & 1) != 0 ? entry.owner : Guid.Empty;
        }

        public static IEnumerable<CodeInstruction> BabyDragunRewardTranspiler(IEnumerable<CodeInstruction> instructions,
            MethodBase __originalMethod)
        {
            FieldInfo jail = Array.Find(__originalMethod.DeclaringType.GetFields(BindingFlags.Instance
                | BindingFlags.Public | BindingFlags.NonPublic), f => f.FieldType == typeof(BabyDragunJailController));
            MethodInfo grant = AccessTools.Method(typeof(LootEngine), "GivePrefabToPlayer",
                new[] { typeof(GameObject), typeof(PlayerController) });
            MethodInfo route = AccessTools.Method(typeof(EtgMultiplayerPlugin), "GiveBabyDragunReward");
            foreach (CodeInstruction instruction in instructions)
            {
                if (!instruction.Calls(grant)) { yield return instruction; continue; }
                CodeInstruction load = new CodeInstruction(OpCodes.Ldarg_0);
                load.labels.AddRange(instruction.labels);
                instruction.labels.Clear();
                yield return load;
                yield return new CodeInstruction(OpCodes.Ldfld, jail);
                instruction.operand = route;
                yield return instruction;
            }
        }

        private static void GiveBabyDragunReward(GameObject prefab, PlayerController native, BabyDragunJailController jail)
        {
            EtgMultiplayerPlugin p = Instance;
            if (p == null || !p.sessionStarted) { LootEngine.GivePrefabToPlayer(prefab, native); return; }
            if (p.IsClient || jail.m_itemsEaten < jail.RequiredItems) return;
            int id = jail.GetInstanceID();
            Guid? feeder;
            if (p.environmentState.hostBabyDragunFeeder.TryGetValue(id, out feeder) && !feeder.HasValue) return;
            p.environmentState.hostBabyDragunFeeder[id] = null;
            p.StartCoroutine(p.SpawnBabyDragunReward(prefab, jail.CagedBabyDragun.WorldCenter, jail.m_room,
                feeder.GetValueOrDefault(), p.sessionEpoch, p.hostFloorCounter));
        }

        private System.Collections.IEnumerator SpawnBabyDragunReward(GameObject prefab, Vector2 position, RoomHandler room,
            Guid feeder, uint epoch, int floor)
        {
            while (sessionStarted && !IsClient && sessionEpoch == epoch && hostFloorCounter == floor)
            {
                PlayerController host = GameManager.Instance.PrimaryPlayer;
                bool hostPresent = room != null && IsLivingLocalRoomOccupant(host) && host.CurrentRoom == room;
                int recipient = 0;
                foreach (KeyValuePair<int, Peer> pair in remotePlayers)
                {
                    if (room == null || pair.Value.participantId == Guid.Empty || ResolveRemoteRoom(pair.Value) != room) continue;
                    if (pair.Value.participantId == feeder) { recipient = pair.Key; break; }
                    if (!hostPresent && feeder == Guid.Empty) recipient = recipient == 0 ? pair.Key : -1;
                }
                if (recipient == 0 && hostPresent)
                {
                    LootEngine.GivePrefabToPlayer(prefab, host);
                    yield break;
                }
                if (!HasHostPickupCapacity()) { yield return null; continue; }
                PickupObject reward = prefab.GetComponent<PickupObject>();
                if (recipient > 0 && CommitDirectHostPickup(reward, (byte)recipient, position)) yield break;
                PickupState state = CapturePickupState(reward);
                NetPickup created = state == null ? null : CreateOwnedSharedPickup(
                    pickupGrantAndIdentity.TakePickupNetId(), state, position, Guid.Empty);
                if (created != null) PublishPickupDefinition(created);
                else LogBoth("Baby Dragun reward: unable to register the public pickup in its jail room.");
                yield break;
            }
        }

        public static void BabyDragunJailUpdatePostfix(BabyDragunJailController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.sessionStarted || __instance == null) return;
            int key = __instance.GetInstanceID();
            int eaten = __instance.m_itemsEaten;
            int prev = 0;
            plugin.environmentState.hostBabyDragunEatenPublished.TryGetValue(key, out prev);
            if (eaten > prev)
            {
                plugin.environmentState.hostBabyDragunEatenPublished[key] = eaten;
                plugin.PublishBabyDragunJailState(__instance, eaten, false);
            }
        }

        public static void BabyDragunJailDestroyPrefix(BabyDragunJailController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.sessionStarted || __instance == null) return;
            int eaten = __instance.m_itemsEaten;
            if (eaten >= __instance.RequiredItems)
                plugin.PublishBabyDragunJailState(__instance, eaten, true);
            int key = __instance.GetInstanceID();
            plugin.environmentState.hostBabyDragunFeeder.Remove(key);
            plugin.environmentState.hostBabyDragunEatenPublished.Remove(key);
        }

        public static bool SimpleSecretSwitchInteractPrefix(SimpleSecretRoomTrigger __instance, PlayerController __0, out bool __state)
        {
            __state = __instance != null && __instance.referencedSecretRoom != null && __instance.referencedSecretRoom.IsOpen;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.environmentState.replayingTrap || __instance == null) return true;
            if (__0 == null || IsNetworkGhost(__0)) return false;
            if (plugin.IsClient)
            {
                if (!__state) plugin.SendEnvironmentTrapRequest(__instance);
                return false;
            }
            return true;
        }

        public static void SimpleSecretSwitchInteractPostfix(SimpleSecretRoomTrigger __instance, bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.sessionStarted || plugin.environmentState.replayingTrap
                || __state || __instance == null) return;
            if (__instance.referencedSecretRoom != null && __instance.referencedSecretRoom.IsOpen)
                plugin.PublishSimpleSecretSwitch(__instance);
        }

        public static bool SimpleSecretSwitchTriggerPrefix(SimpleSecretRoomTrigger __instance, SpeculativeRigidbody __0, out bool __state)
        {
            __state = __instance != null && __instance.referencedSecretRoom != null && __instance.referencedSecretRoom.IsOpen;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.environmentState.replayingTrap || __instance == null) return true;
            if (__0 == null || __0.projectile == null) return true;
            if (plugin.projectilesState.remoteProjectileIds.ContainsKey(__0.projectile)) return false;
            if (plugin.IsClient)
            {
                if (!__state) plugin.SendEnvironmentTrapRequest(__instance);
                return false;
            }
            return true;
        }

        public static void SimpleSecretSwitchTriggerPostfix(SimpleSecretRoomTrigger __instance, bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.sessionStarted || plugin.environmentState.replayingTrap
                || __state || __instance == null) return;
            if (__instance.referencedSecretRoom != null && __instance.referencedSecretRoom.IsOpen)
                plugin.PublishSimpleSecretSwitch(__instance);
        }

        private static bool InteractableDoorIsOpen(InteractableDoorController door)
        {
            return door != null && door.m_hasOpened;
        }

        private static bool InteractableDoorCanOpen(InteractableDoorController door)
        {
            if (door == null || door.m_hasOpened) return false;
            try { return door.IsValidForUse(); }
            catch (Exception) { }
            return true;
        }

        public static bool InteractableDoorInteractPrefix(InteractableDoorController __instance, PlayerController __0, out bool __state)
        {
            __state = InteractableDoorIsOpen(__instance);
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.environmentState.replayingTrap || __instance == null) return true;
            if (__0 == null || IsNetworkGhost(__0)) return false;
            if (plugin.IsClient)
            {
                if (!__state && InteractableDoorCanOpen(__instance)) plugin.SendEnvironmentTrapRequest(__instance);
                return false;
            }
            return true;
        }

        public static void InteractableDoorInteractPostfix(InteractableDoorController __instance, bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.sessionStarted || plugin.environmentState.replayingTrap
                || __state || __instance == null) return;
            if (InteractableDoorIsOpen(__instance)) plugin.PublishInteractableDoor(__instance);
        }

        public static void InteractableDoorOpenPostfix(InteractableDoorController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.sessionStarted || plugin.environmentState.replayingTrap
                || __instance == null) return;
            if (InteractableDoorIsOpen(__instance)) plugin.PublishInteractableDoor(__instance);
        }

        public static void ComplexSecretDoorOpenPostfix(SecretRoomManager __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.sessionStarted || plugin.environmentState.replayingTrap
                || __instance == null || !__instance.IsOpen
                || __instance.revealStyle != SecretRoomManager.SecretRoomRevealStyle.ComplexPuzzle) return;
            ComplexSecretRoomTrigger trigger = FindComplexSecretTriggerForRoom(__instance);
            if (trigger != null) plugin.PublishComplexSecretTrigger(trigger);
        }

        public static bool PortalGunTriggerPrefix(SpeculativeRigidbody __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __0 == null) return true;
            if (__0.projectile != null && plugin.projectilesState.remoteProjectileIds.ContainsKey(__0.projectile)) return false;
            PlayerController p = __0.gameActor as PlayerController;
            if (p != null && IsNetworkGhost(p)) return false;
            if (plugin.IsClient && __0.gameActor is AIActor) return false;
            return true;
        }

        public static bool SlideSurfaceCollisionPrefix(SpeculativeRigidbody __2)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __2 == null) return true;
            PlayerController p = __2.GetComponent<PlayerController>();
            return p == null || !IsNetworkGhost(p);
        }

        public static void InvisibleBridgeRegeneratePrefix(InvisibleBridgeMaker __instance, out UnityEngine.Random.State __state)
        {
            __state = UnityEngine.Random.state;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null) return;
            int id = EnvironmentId(EnvironmentTrap, __instance);
            int gen = 0;
            if (id > 0) plugin.environmentState.invisibleBridgeGeneration.TryGetValue(id, out gen);
            int floorSeed = (plugin.currentFloorDescriptor != null && plugin.currentFloorDescriptor.seed != 0)
                ? plugin.currentFloorDescriptor.seed
                : (plugin.sessionSeedCache != 0 ? plugin.sessionSeedCache : unchecked((int)plugin.sessionEpoch));
            IntVector2 basePos = __instance.transform.position.IntXY(VectorConversions.Floor);
            UnityEngine.Random.InitState(ComputeInvisibleBridgeSeed(floorSeed, basePos.x, basePos.y, gen));
        }

        public static void InvisibleBridgeRegeneratePostfix(UnityEngine.Random.State __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.sessionStarted) UnityEngine.Random.state = __state;
        }

        public static bool InvisibleBridgeDamagedPrefix(InvisibleBridgeMaker __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null || __0 == null) return true;
            if (IsNetworkGhost(__0)) return false;
            if (__0.CurrentRoom != __instance.GetAbsoluteParentRoom()) return false;
            if (plugin.IsClient)
            {
                int key = __instance.GetInstanceID();
                float lastAt;
                float now = Time.unscaledTime;
                if (!plugin.environmentState.invisibleBridgeRequestAt.TryGetValue(key, out lastAt) || now - lastAt >= 0.5f)
                {
                    plugin.environmentState.invisibleBridgeRequestAt[key] = now;
                    plugin.SendEnvironmentTrapRequest(__instance);
                }
                return false;
            }
            plugin.AdvanceHostInvisibleBridge(__instance);
            return false;
        }

        public static bool TrapEnemyActivatePrefix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin == null || !plugin.sessionStarted || !plugin.IsClient;
        }

        public static bool TrapEnemyUpdatePrefix(TrapEnemyConfigurator __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null) return true;
            if (plugin.IsClient) return false;
            if (__instance.m_isActive)
            {
                RoomHandler room = __instance.m_parentRoom;
                if (room != null)
                {
                    foreach (Peer peer in plugin.remotePlayers.Values)
                        if (plugin.ResolveRemoteRoom(peer) == room) return false;
                }
            }
            return true;
        }

        public static bool GungeonEggTriggerPrefix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin == null || !plugin.sessionStarted || !plugin.IsClient;
        }

        public static bool GungeonEggHatchPrefix(GungeonEggItem __instance, out bool __state)
        {
            __state = __instance != null && __instance.m_isBroken;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.environmentState.replayingTrap || __instance == null) return true;
            return !plugin.IsClient;
        }

        public static void GungeonEggHatchPostfix(GungeonEggItem __instance, bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.sessionStarted || plugin.environmentState.replayingTrap
                || __state || __instance == null) return;
            if (__instance.m_isBroken)
                plugin.PublishGungeonEggHatched(__instance);
        }

        public static bool CrushDoorTriggerPrefix(ForgeCrushDoorController __instance, SpeculativeRigidbody __0, out bool __state)
        {
            __state = __instance != null && !__instance.m_isCrushing;
            EtgMultiplayerPlugin plugin = Instance;
            if (__instance == null || plugin == null || !plugin.sessionStarted || plugin.environmentState.replayingTrap)
                return true;
            if (plugin.IsClient)
            {
                PlayerController player = __0 != null ? __0.gameActor as PlayerController : null;
                if (player == null || IsNetworkGhost(player) || !__state) return false;
                plugin.SendEnvironmentTrapRequest(__instance);
                return true;
            }
            return true;
        }

        public static void CrushDoorTriggerPostfix(ForgeCrushDoorController __instance, bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.sessionStarted || plugin.environmentState.replayingTrap) return;
            if (__instance == null || !__state) return;
            if (__instance.m_isCrushing) plugin.PublishTrapTriggered(__instance);
        }

        public static bool CrushDoorImpactPrefix(ForgeCrushDoorController __instance,
            tk2dSpriteAnimationClip __1, int __2)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.IsClient) return true;
            if (__instance == null || __1 == null || __2 < 0 || __2 >= __1.frames.Length
                || __1.frames[__2].eventInfo != "impact")
                return false;

            // Sibling of #20261129-9: Only shake the local client's camera for Forge crush doors in the
            // player's current room, not doors triggered by teammates elsewhere on the floor.
            PlayerController localPlayer = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (__instance.DoScreenShake && localPlayer != null
                && localPlayer.CurrentRoom == __instance.GetAbsoluteParentRoom()
                && GameManager.Instance.MainCameraController != null && __instance.specRigidbody != null)
            {
                GameManager.Instance.MainCameraController.DoScreenShake(
                    __instance.ScreenShake, __instance.specRigidbody.UnitCenter);
            }
            if (__instance.specRigidbody != null)
            {
                if (__instance.specRigidbody.PixelColliders != null && __instance.specRigidbody.PixelColliders.Count > 1)
                    __instance.specRigidbody.PixelColliders[1].Enabled = true;
                __instance.specRigidbody.Reinitialize();
                if (PhysicsEngine.HasInstance)
                {
                    List<SpeculativeRigidbody> overlapping = PhysicsEngine.Instance.GetOverlappingRigidbodies(__instance.specRigidbody);
                    for (int i = 0; i < overlapping.Count; i++)
                    {
                        SpeculativeRigidbody other = overlapping[i];
                        if (other == null) continue;
                        PlayerController player = other.gameActor as PlayerController;
                        if (player == null || IsNetworkGhost(player)) continue;
                        Vector2 direction = other.UnitCenter - __instance.specRigidbody.UnitCenter;
                        if (other.healthHaver != null)
                            other.healthHaver.ApplyDamage(0.5f, direction, StringTableManager.GetEnemiesString("#TRAP"));
                        if (other.knockbackDoer != null)
                            other.knockbackDoer.ApplyKnockback(direction, __instance.KnockbackForcePlayers);
                    }
                    PhysicsEngine.Instance.RegisterOverlappingGhostCollisionExceptions(__instance.specRigidbody);
                }
            }
            return false;
        }
    }
}
