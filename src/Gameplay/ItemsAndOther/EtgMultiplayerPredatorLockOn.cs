using System;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    // #232: client-owner Predator lock-on target resolution.
    //
    // Native PredatorGunController.Update asks the room for its nearest enemy and hands that actor
    // to ProcessNearestEnemy, which despawns/spawns the lock marker and feeds m_lastLockOnEnemy
    // into PostProcessProjectile.  On a client the room's activeEnemies contains no product
    // replicas (and may contain exiled native enemies parked off-screen at +500), so the native
    // lookup always resolves null or a wrong off-screen actor and the owner never gets a marker on
    // the enemy actually being aimed at.
    //
    // This prefix takes over that control flow only for a started session on a client.  It picks
    // the target from the product replica table and still drives the native ProcessNearestEnemy,
    // so marker spawning and the projectile hand-off keep running through native code.  Hosts,
    // menus and sessions without a manual peer stay on the untouched native path.
    public partial class EtgMultiplayerPlugin
    {
        private static MethodInfo predatorProcessNearestEnemy;
        private sealed class PredatorLockOnTailState
        {
            public long predatorLockOnFrames, predatorLockOnTargets, predatorLockOnFailures;
            public float predatorLockOnLastFailureLog = -99f;
        }

        private readonly PredatorLockOnTailState predatorLockOnTailState = new PredatorLockOnTailState();

        private void InstallPredatorLockOnHooks(Harmony harmony)
        {
            if (predatorProcessNearestEnemy != null) return;
            MethodInfo update = AccessTools.Method(typeof(PredatorGunController), "Update", Type.EmptyTypes);
            MethodInfo process = AccessTools.Method(typeof(PredatorGunController), "ProcessNearestEnemy",
                new Type[] { typeof(AIActor) });
            if (update == null || process == null)
            {
                // Fail-closed: leave the native update unpatched (today's behaviour) and report.
                LogBoth("Predator lock-on hooks failed: PredatorGunController.Update or ProcessNearestEnemy "
                    + "is missing; native control flow kept.");
                return;
            }
            predatorProcessNearestEnemy = process;
            harmony.Patch(update, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PredatorLockOnUpdatePrefix"));
            LogBoth("Predator lock-on client takeover installed (client owner only; host path unchanged).");
        }

        // Harmony prefix for PredatorGunController.Update.  Returning true keeps the native update;
        // returning false skips it because the native ProcessNearestEnemy was already invoked below.
        private static bool PredatorLockOnUpdatePrefix(PredatorGunController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__instance == null || plugin == null || !plugin.sessionStarted || !plugin.IsClient) return true;
            Gun gun = __instance.GetComponent<Gun>();
            if (gun == null) return true;
            PlayerController player = gun.CurrentOwner as PlayerController;
            if (player == null) return false; // native returns here without side effects
            RoomHandler room = player.CurrentRoom;
            if (room == null) return false;   // native returns here without side effects
            AIActor target = null;
            try
            {
                target = plugin.NearestReplicaInRoom(room, player.unadjustedAimPoint.XY());
            }
            catch (Exception e)
            {
                plugin.PredatorLockOnFailed(e);
            }
            try
            {
                // null is passed on purpose: native ProcessNearestEnemy(null) only despawns the
                // marker, which is the same "no lock" state the host reaches without a target.
                predatorProcessNearestEnemy.Invoke(__instance, new object[] { target });
                plugin.PredatorLockOnTicked(target);
            }
            catch (Exception e)
            {
                plugin.PredatorLockOnFailed(e);
            }
            return false;
        }

        // Mirrors the native selector: nearest live enemy to the unadjusted aim point (the same
        // field native Update reads), includeBosses, excludeDying.  Candidates are restricted to
        // product replicas whose position resolves to the owner's current room; quarantined exiled
        // natives are never valid targets.  Ties keep the first replica in dictionary order.
        private AIActor NearestReplicaInRoom(RoomHandler room, Vector2 aimPoint)
        {
            if (room == null || enemyStates.Count == 0) return null;
            GameManager manager = GameManager.Instance;
            if (manager == null || manager.Dungeon == null || manager.Dungeon.data == null) return null;
            AIActor best = null;
            float bestDistance = float.MaxValue;
            foreach (KeyValuePair<int, EnemyState> pair in enemyStates)
            {
                EnemyState state = pair.Value;
                if (state == null || state.gone || state.actor == null) continue;
                // Floor is only a cheap first filter; room membership below is positional (N2).
                if (state.floor != myFloor) continue;
                AIActor actor = state.actor;
                if (!IsNetworkEnemyReplica(actor)) continue;
                if (actor.GetComponentInChildren<NativeEnemyQuarantine>() != null) continue;
                if (actor.healthHaver == null || actor.healthHaver.IsDead) continue;
                Vector2 position = actor.CenterPosition;
                IntVector2 cell = new IntVector2(Mathf.FloorToInt(position.x), Mathf.FloorToInt(position.y));
                if (!manager.Dungeon.data.CheckInBoundsAndValid(cell)) continue;
                if (manager.Dungeon.data.GetAbsoluteRoomFromPosition(cell) != room) continue;
                float distance = Vector2.Distance(aimPoint, position);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = actor;
                }
            }
            return best;
        }

        private void PredatorLockOnTicked(AIActor target)
        {
            predatorLockOnTailState.predatorLockOnFrames++;
            if (predatorLockOnTailState.predatorLockOnFrames == 1)
                LogBoth("Predator lock-on client takeover active: replica target resolution on, native "
                    + "ProcessNearestEnemy reused.");
            if (target == null) return;
            predatorLockOnTailState.predatorLockOnTargets++;
            if (predatorLockOnTailState.predatorLockOnTargets == 1)
                LogBoth("Predator lock-on client takeover first target instance=" + target.GetInstanceID()
                    + " guid=" + target.EnemyGuid);
        }

        private void PredatorLockOnFailed(Exception e)
        {
            predatorLockOnTailState.predatorLockOnFailures++;
            float now = Time.realtimeSinceStartup;
            // Bounded: always log the first three failures, then at most one line per 10 seconds.
            if (predatorLockOnTailState.predatorLockOnFailures > 3 && now - predatorLockOnTailState.predatorLockOnLastFailureLog < 10f) return;
            predatorLockOnTailState.predatorLockOnLastFailureLog = now;
            LogBoth("Predator lock-on client takeover failed (" + predatorLockOnTailState.predatorLockOnFailures + "): " + e);
        }
    }
}
