using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private int goopFriendlyAuthorDepth;
        private bool goopApplyingFriendly;
        private readonly Dictionary<DeadlyDeadlyGoopManager, HashSet<IntVector2>> friendlyGoopCells =
            new Dictionary<DeadlyDeadlyGoopManager, HashSet<IntVector2>>();
        private readonly HashSet<object> friendlyGoopCoroutines = new HashSet<object>();

        private bool goopPostSettleBaselineNeeded;
        private bool goopHostHadActiveCells;
        private float goopZeroCheckAt;
        private long goopLastZeroCheckSettleMarkers;
        private long goopLastZeroCheckProactiveOffers;

        private void ClearFriendlyGoopFloorState()
        {
            goopFriendlyAuthorDepth = 0;
            goopApplyingFriendly = false;
            friendlyGoopCells.Clear();
            friendlyGoopCoroutines.Clear();
            goopPostSettleBaselineNeeded = false;
            goopHostHadActiveCells = false;
            goopZeroCheckAt = 0f;
            goopLastZeroCheckSettleMarkers = goopSettleMarkersSent;
            goopLastZeroCheckProactiveOffers = goopBaselineProactiveOffers;
        }

        private void TickGoopPostBurstConvergence()
        {
            if (!hosting || !sessionStarted || peers.Count == 0) return;
            float now = Time.unscaledTime;
            if (goopPostSettleBaselineNeeded
                && goopCutStage == GoopCutStageIdle
                && !goopProactiveCutPending
                && now - goopBaselineProactiveAt >= GoopBaselineProactiveSeconds)
            {
                goopPostSettleBaselineNeeded = false;
                goopBaselineProactiveAt = now;
                goopBaselineProactiveOffers++;
                LogBoth("Goop post-settle convergence: offering real cells to every peer");
                QueueGoopProactiveCutOffer();
                return;
            }
            if (now < goopZeroCheckAt) return;
            goopZeroCheckAt = now + 1f;
            int activeCells = DeadlyDeadlyGoopManager.allGoopPositionMap == null
                ? 0 : DeadlyDeadlyGoopManager.allGoopPositionMap.Count;
            if (activeCells > 0)
            {
                goopHostHadActiveCells = true;
                return;
            }
            if (!goopHostHadActiveCells) return;
            goopHostHadActiveCells = false;
            if ((goopSettleMarkersSent != goopLastZeroCheckSettleMarkers
                || goopBaselineProactiveOffers != goopLastZeroCheckProactiveOffers)
                && goopCutStage == GoopCutStageIdle
                && !goopProactiveCutPending
                && goopBatch.Count == 0
                && now - goopBaselineProactiveAt >= GoopBaselineProactiveSeconds)
            {
                goopLastZeroCheckSettleMarkers = goopSettleMarkersSent;
                goopLastZeroCheckProactiveOffers = goopBaselineProactiveOffers;
                goopBaselineProactiveAt = now;
                goopBaselineProactiveOffers++;
                LogBoth("Goop drained to zero after burst: offering 0-cell convergence baseline");
                QueueGoopProactiveCutOffer();
            }
        }

        private void TrackFriendlyGoopCellAdd(DeadlyDeadlyGoopManager manager, IntVector2 cell)
        {
            if (!sessionStarted || manager == null) return;
            bool friendly = hosting ? goopFriendlyAuthorDepth > 0 : goopApplyingFriendly;
            if (friendly)
            {
                HashSet<IntVector2> set;
                if (!friendlyGoopCells.TryGetValue(manager, out set))
                {
                    set = new HashSet<IntVector2>(GoopCellComparer);
                    friendlyGoopCells[manager] = set;
                }
                set.Add(cell);
            }
            else
            {
                HashSet<IntVector2> set;
                if (friendlyGoopCells.TryGetValue(manager, out set))
                    set.Remove(cell);
            }
        }

        private void TrackFriendlyGoopCellRemove(DeadlyDeadlyGoopManager manager, IntVector2 cell)
        {
            if (manager == null) return;
            HashSet<IntVector2> set;
            if (friendlyGoopCells.TryGetValue(manager, out set))
                set.Remove(cell);
        }

        private bool ShouldSuppressFriendlyGoopDamage(DeadlyDeadlyGoopManager manager, GameActor actor)
        {
            if (!sessionStarted || manager == null || !(actor is PlayerController)) return false;
            if (FoyerLobbyRules.FriendlyGoopDamageAllowed(lobbyRules)) return false;
            HashSet<IntVector2> set;
            if (!friendlyGoopCells.TryGetValue(manager, out set) || set.Count == 0) return false;
            if (actor.specRigidbody == null) return false;
            IntVector2 cell = (actor.specRigidbody.UnitCenter / DeadlyDeadlyGoopManager.GOOP_GRID_SIZE)
                .ToIntVector2(VectorConversions.Floor);
            return set.Contains(cell);
        }

        private void InstallGoopFriendlyAuthorHooks(Harmony harmony)
        {
            HarmonyMethod alwaysPrefix = new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("GoopFriendlyAlwaysPrefix"));
            HarmonyMethod alwaysFinalizer = new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("GoopFriendlyAlwaysFinalizer"));
            HarmonyMethod condFinalizer = new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("GoopFriendlyCondFinalizer"));

            PatchFriendlyAlways(harmony, typeof(PassiveGooperItem), "DoGoop", alwaysPrefix, alwaysFinalizer);
            PatchFriendlyAlways(harmony, typeof(ThrownGoopItem), "OnBounced", alwaysPrefix, alwaysFinalizer);
            PatchFriendlyAlways(harmony, typeof(ThrownGoopItem), "OnHitGround", alwaysPrefix, alwaysFinalizer);
            PatchFriendlyAlways(harmony, typeof(DodgeRollSynergyProcessor), "HandleRollFrame", alwaysPrefix, alwaysFinalizer);
            PatchFriendlyAlways(harmony, typeof(GooperSynergyProcessor), "HandleRollFrame", alwaysPrefix, alwaysFinalizer);
            PatchFriendlyAlways(harmony, typeof(WingsItem), "DoGoop", alwaysPrefix, alwaysFinalizer);
            PatchFriendlyAlways(harmony, typeof(TargetedAttackPlayerItem), "HandleEngoopening", alwaysPrefix, alwaysFinalizer);
            PatchFriendlyAlways(harmony, typeof(HammerOfDawnController), "Update", alwaysPrefix, alwaysFinalizer);
            PatchFriendlyAlways(harmony, typeof(Decoy), "OnBreak", alwaysPrefix, alwaysFinalizer);

            HarmonyMethod modPrefix = new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("GoopFriendlyModifierPrefix"));
            PatchFriendlyCond(harmony, AccessTools.Method(typeof(GoopModifier), "Update"), modPrefix, condFinalizer);
            PatchFriendlyCond(harmony, AccessTools.Method(typeof(GoopModifier), "SpawnCollisionGoop", new Type[] { typeof(Vector2) }), modPrefix, condFinalizer);
            PatchFriendlyCond(harmony, AccessTools.Method(typeof(GoopModifier), "SpawnCollisionGoop", new Type[] { typeof(CollisionData) }), modPrefix, condFinalizer);

            PatchFriendlyCond(harmony, AccessTools.Method(typeof(GoopDoer), "GoopItUp"),
                new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("GoopFriendlyDoerPrefix")), condFinalizer);
            PatchFriendlyCond(harmony, AccessTools.Method(typeof(BasicBeamController), "HandleGoopFrame"),
                new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("GoopFriendlyBeamPrefix")), condFinalizer);
            PatchFriendlyCond(harmony, AccessTools.Method(typeof(AppliesGoopDoerModifier), "HandleHitEnemy"),
                new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("GoopFriendlyAppliesPrefix")), condFinalizer);

            MethodInfo timedCircle = AccessTools.Method(typeof(DeadlyDeadlyGoopManager), "TimedAddGoopCircle_CR",
                new Type[] { typeof(Vector2), typeof(float), typeof(float), typeof(bool) });
            if (timedCircle != null)
            {
                harmony.Patch(timedCircle,
                    postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("GoopFriendlyTimedCirclePostfix")));
                Type iterType = null;
                Type[] nested = typeof(DeadlyDeadlyGoopManager).GetNestedTypes(BindingFlags.NonPublic | BindingFlags.Public);
                for (int i = 0; i < nested.Length; i++)
                {
                    if (nested[i].Name.IndexOf("TimedAddGoopCircle_CR", StringComparison.Ordinal) >= 0)
                    {
                        iterType = nested[i];
                        break;
                    }
                }
                if (iterType != null)
                {
                    MethodInfo moveNext = AccessTools.Method(iterType, "MoveNext");
                    if (moveNext != null)
                    {
                        harmony.Patch(moveNext,
                            prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("GoopFriendlyTimedCircleMoveNextPrefix")),
                            finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("GoopFriendlyTimedCircleMoveNextFinalizer")));
                    }
                }
            }
        }

        private static void PatchFriendlyAlways(Harmony harmony, Type type, string methodName,
            HarmonyMethod prefix, HarmonyMethod finalizer)
        {
            MethodInfo method = AccessTools.Method(type, methodName);
            if (method != null) harmony.Patch(method, prefix: prefix, finalizer: finalizer);
        }

        private static void PatchFriendlyCond(Harmony harmony, MethodInfo method,
            HarmonyMethod prefix, HarmonyMethod finalizer)
        {
            if (method != null) harmony.Patch(method, prefix: prefix, finalizer: finalizer);
        }

        public static void GoopFriendlyAlwaysPrefix(out bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.hosting && plugin.sessionStarted)
            {
                plugin.goopFriendlyAuthorDepth++;
                __state = true;
                return;
            }
            __state = false;
        }

        public static Exception GoopFriendlyAlwaysFinalizer(bool __state, Exception __exception)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__state && plugin != null && plugin.goopFriendlyAuthorDepth > 0)
                plugin.goopFriendlyAuthorDepth--;
            return __exception;
        }

        public static void GoopFriendlyModifierPrefix(GoopModifier __instance, out bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.hosting && plugin.sessionStarted
                && __instance != null && __instance.projectile != null
                && __instance.projectile.Owner is PlayerController)
            {
                plugin.goopFriendlyAuthorDepth++;
                __state = true;
                return;
            }
            __state = false;
        }

        public static void GoopFriendlyDoerPrefix(GoopDoer __instance, out bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.hosting && plugin.sessionStarted && __instance != null
                && (__instance.GetComponent<PlayerController>() != null
                    || (__instance.projectile != null && __instance.projectile.Owner is PlayerController)))
            {
                plugin.goopFriendlyAuthorDepth++;
                __state = true;
                return;
            }
            __state = false;
        }

        public static void GoopFriendlyBeamPrefix(BasicBeamController __instance, out bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.hosting && plugin.sessionStarted
                && __instance != null && __instance.Owner is PlayerController)
            {
                plugin.goopFriendlyAuthorDepth++;
                __state = true;
                return;
            }
            __state = false;
        }

        public static void GoopFriendlyAppliesPrefix(Projectile p1, out bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.hosting && plugin.sessionStarted
                && p1 != null && p1.Owner is PlayerController)
            {
                plugin.goopFriendlyAuthorDepth++;
                __state = true;
                return;
            }
            __state = false;
        }

        public static Exception GoopFriendlyCondFinalizer(bool __state, Exception __exception)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__state && plugin != null && plugin.goopFriendlyAuthorDepth > 0)
                plugin.goopFriendlyAuthorDepth--;
            return __exception;
        }

        public static void GoopFriendlyTimedCirclePostfix(IEnumerator __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.hosting && plugin.sessionStarted
                && plugin.goopFriendlyAuthorDepth > 0 && __result != null)
            {
                plugin.friendlyGoopCoroutines.Add(__result);
            }
        }

        public static void GoopFriendlyTimedCircleMoveNextPrefix(object __instance, out bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.hosting && plugin.sessionStarted
                && __instance != null && plugin.friendlyGoopCoroutines.Contains(__instance))
            {
                plugin.goopFriendlyAuthorDepth++;
                __state = true;
                return;
            }
            __state = false;
        }

        public static Exception GoopFriendlyTimedCircleMoveNextFinalizer(object __instance, bool __result,
            bool __state, Exception __exception)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__state && plugin != null)
            {
                if (plugin.goopFriendlyAuthorDepth > 0) plugin.goopFriendlyAuthorDepth--;
                if (!__result || __exception != null) plugin.friendlyGoopCoroutines.Remove(__instance);
            }
            return __exception;
        }
    }
}
