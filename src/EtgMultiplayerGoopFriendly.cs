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
        private readonly HashSet<GoopDoer> friendlyGoopDoers = new HashSet<GoopDoer>();

        private sealed class FriendlyGoopCoroutineWrapper : IEnumerator, IDisposable
        {
            private readonly EtgMultiplayerPlugin plugin;
            private readonly IEnumerator inner;

            public FriendlyGoopCoroutineWrapper(EtgMultiplayerPlugin plugin, IEnumerator inner)
            {
                this.plugin = plugin;
                this.inner = inner;
            }

            public object Current { get { return inner.Current; } }

            public bool MoveNext()
            {
                bool active = plugin != null && plugin.hosting && plugin.sessionStarted;
                if (active) plugin.goopFriendlyAuthorDepth++;
                try
                {
                    return inner.MoveNext();
                }
                finally
                {
                    if (active && plugin.goopFriendlyAuthorDepth > 0) plugin.goopFriendlyAuthorDepth--;
                }
            }

            public void Reset()
            {
                inner.Reset();
            }

            public void Dispose()
            {
                IDisposable disposable = inner as IDisposable;
                if (disposable != null) disposable.Dispose();
            }
        }

        private bool goopPostSettleBaselineNeeded;
        private bool goopHostHadActiveCells;
        private float goopZeroCheckAt;
        private long goopLastZeroCheckSettleMarkers;
        private long goopLastZeroCheckProactiveOffers;

        internal void RunWithFriendlyGoopAuthor(Action action)
        {
            if (action == null) return;
            bool active = hosting && sessionStarted;
            if (active) goopFriendlyAuthorDepth++;
            try
            {
                action();
            }
            finally
            {
                if (active && goopFriendlyAuthorDepth > 0) goopFriendlyAuthorDepth--;
            }
        }

        internal void RegisterFriendlyGoopDoer(GoopDoer doer)
        {
            if (doer != null && hosting && sessionStarted) friendlyGoopDoers.Add(doer);
        }

        private void ClearFriendlyGoopFloorState()
        {
            goopFriendlyAuthorDepth = 0;
            goopApplyingFriendly = false;
            friendlyGoopCells.Clear();
            friendlyGoopDoers.Clear();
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

        private bool SetFriendlyGoopCell(DeadlyDeadlyGoopManager manager, IntVector2 cell, bool friendly)
        {
            if (manager == null) return false;
            HashSet<IntVector2> set;
            if (!friendlyGoopCells.TryGetValue(manager, out set))
            {
                if (!friendly) return false;
                set = new HashSet<IntVector2>(GoopCellComparer);
                friendlyGoopCells[manager] = set;
            }
            return friendly ? set.Add(cell) : set.Remove(cell);
        }

        private void TrackFriendlyGoopCellAdd(DeadlyDeadlyGoopManager manager, IntVector2 cell)
        {
            if (!sessionStarted || goopNativeInstalling) return;
            var map = GoopNativeCells(manager);
            DeadlyDeadlyGoopManager.GoopPositionData resident;
            if (map == null || !map.TryGetValue(cell, out resident) || resident == null
                || (goopAddObservation.refreshed != null && !ReferenceEquals(resident, goopAddObservation.refreshed))) return;
            bool friendly = hosting ? goopFriendlyAuthorDepth > 0 : goopApplyingFriendly;
            goopAddObservation.ownershipChanged = SetFriendlyGoopCell(manager, cell, friendly);
        }

        private void TrackFriendlyGoopCellRemove(DeadlyDeadlyGoopManager manager, IntVector2 cell)
        {
            HashSet<IntVector2> set;
            if (manager != null && friendlyGoopCells.TryGetValue(manager, out set)
                && !GoopNativeCellExists(manager, cell)) set.Remove(cell);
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
            PatchFriendlyAlways(harmony, typeof(DirectionalAttackActiveItem), "HandleEngoopening", alwaysPrefix, alwaysFinalizer);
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
            PatchFriendlyCond(harmony, AccessTools.Method(typeof(SharkProjectile), "Move"),
                new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("GoopFriendlySharkPrefix")), condFinalizer);
            PatchFriendlyCond(harmony, AccessTools.Method(typeof(AppliesGoopDoerModifier), "HandleHitEnemy"),
                new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("GoopFriendlyAppliesPrefix")),
                new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("GoopFriendlyAppliesFinalizer")));

            HarmonyMethod timedPostfix = new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("GoopFriendlyTimedPostfix"));
            MethodInfo[] timedMethods = new MethodInfo[]
            {
                AccessTools.Method(typeof(DeadlyDeadlyGoopManager), "TimedAddGoopCircle_CR",
                    new Type[] { typeof(Vector2), typeof(float), typeof(float), typeof(bool) }),
                AccessTools.Method(typeof(DeadlyDeadlyGoopManager), "TimedAddGoopLine_CR",
                    new Type[] { typeof(Vector2), typeof(Vector2), typeof(float), typeof(float) }),
                AccessTools.Method(typeof(DeadlyDeadlyGoopManager), "TimedAddGoopArc_CR",
                    new Type[] { typeof(Vector2), typeof(float), typeof(float), typeof(Vector2), typeof(float), typeof(AnimationCurve) }),
                AccessTools.Method(typeof(DeadlyDeadlyGoopManager), "TimedAddGoopRect_CR",
                    new Type[] { typeof(Vector2), typeof(Vector2), typeof(float) })
            };
            for (int i = 0; i < timedMethods.Length; i++)
            {
                if (timedMethods[i] != null) harmony.Patch(timedMethods[i], postfix: timedPostfix);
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
                    || (__instance.projectile != null && __instance.projectile.Owner is PlayerController)
                    || plugin.friendlyGoopDoers.Contains(__instance)))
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

        public static void GoopFriendlySharkPrefix(SharkProjectile __instance, out bool __state)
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

        public static void GoopFriendlyAppliesPrefix(Projectile p1, SpeculativeRigidbody srb1, out int __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.hosting && plugin.sessionStarted
                && p1 != null && p1.Owner is PlayerController)
            {
                plugin.goopFriendlyAuthorDepth++;
                int beforeCount = srb1 != null ? srb1.GetComponents<GoopDoer>().Length : 0;
                __state = beforeCount + 1;
                return;
            }
            __state = 0;
        }

        public static Exception GoopFriendlyAppliesFinalizer(SpeculativeRigidbody srb1, int __state, Exception __exception)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__state > 0 && plugin != null)
            {
                if (plugin.goopFriendlyAuthorDepth > 0) plugin.goopFriendlyAuthorDepth--;
                if (__exception == null && srb1 != null)
                {
                    GoopDoer[] after = srb1.GetComponents<GoopDoer>();
                    for (int i = __state - 1; i < after.Length; i++)
                    {
                        if (after[i] != null) plugin.friendlyGoopDoers.Add(after[i]);
                    }
                }
            }
            return __exception;
        }

        public static Exception GoopFriendlyCondFinalizer(bool __state, Exception __exception)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__state && plugin != null && plugin.goopFriendlyAuthorDepth > 0)
                plugin.goopFriendlyAuthorDepth--;
            return __exception;
        }

        public static void GoopFriendlyTimedPostfix(ref IEnumerator __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.hosting && plugin.sessionStarted
                && plugin.goopFriendlyAuthorDepth > 0 && __result != null)
            {
                __result = new FriendlyGoopCoroutineWrapper(plugin, __result);
            }
        }
    }
}
