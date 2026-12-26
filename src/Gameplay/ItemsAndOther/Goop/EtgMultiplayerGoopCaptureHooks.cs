using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // ---- host-side capture (G1) ----

        private void InstallGoopHooks(Harmony harmony)
        {
            MethodInfo circle = AccessTools.Method(typeof(DeadlyDeadlyGoopManager), "AddGoopCircle");
            MethodInfo ring = AccessTools.Method(typeof(DeadlyDeadlyGoopManager), "AddGoopRing");
            MethodInfo line = AccessTools.Method(typeof(DeadlyDeadlyGoopManager), "AddGoopLine");
            MethodInfo rect = AccessTools.Method(typeof(DeadlyDeadlyGoopManager), "AddGoopRect");
            MethodInfo remove = AccessTools.Method(typeof(DeadlyDeadlyGoopManager), "RemoveGoopCircle");
            MethodInfo timedRect = AccessTools.Method(typeof(DeadlyDeadlyGoopManager), "TimedAddGoopRect_CR",
                new Type[] { typeof(Vector2), typeof(Vector2), typeof(float) });
            int installed = 0;
            if (circle != null) { harmony.Patch(circle, postfix: new HarmonyMethod(GetType().GetMethod("GoopCirclePostfix"))); installed++; }
            if (ring != null) { harmony.Patch(ring, postfix: new HarmonyMethod(GetType().GetMethod("GoopRingPostfix"))); installed++; }
            if (line != null) { harmony.Patch(line, postfix: new HarmonyMethod(GetType().GetMethod("GoopLinePostfix"))); installed++; }
            if (rect != null) { harmony.Patch(rect, postfix: new HarmonyMethod(GetType().GetMethod("GoopRectPostfix"))); installed++; }
            if (remove != null) { harmony.Patch(remove, postfix: new HarmonyMethod(GetType().GetMethod("GoopRemoveCirclePostfix"))); installed++; }
            if (timedRect != null)
                harmony.Patch(timedRect, postfix: new HarmonyMethod(GetType().GetMethod("GoopTimedRectIteratorPostfix")));
            // Transformations are separate native entries: a real run showed
            // creation replicating while every client's cells stayed un-ignited,
            // because ignite/freeze/electrify never entered the five primitives.
            // Only the *singular* entries are patched; the plural helpers they may
            // call are not, so one native change is recorded exactly once.
            string[] transformCircles = new string[] { "IgniteGoopCircle", "FreezeGoopCircle", "ElectrifyGoopCircle" };
            string[] transformLines = new string[] { "IgniteGoopLine", "FreezeGoopLine", "ElectrifyGoopLine" };
            int transforms = 0;
            foreach (string name in transformCircles)
            {
                MethodInfo method = AccessTools.Method(typeof(DeadlyDeadlyGoopManager), name,
                    new Type[] { typeof(Vector2), typeof(float) });
                if (method == null) continue;
                harmony.Patch(method, postfix: new HarmonyMethod(GetType().GetMethod("GoopTransformPostfix")));
                transforms++;
            }
            foreach (string name in transformLines)
            {
                MethodInfo method = AccessTools.Method(typeof(DeadlyDeadlyGoopManager), name,
                    new Type[] { typeof(Vector2), typeof(Vector2), typeof(float) });
                if (method == null) continue;
                harmony.Patch(method, postfix: new HarmonyMethod(GetType().GetMethod("GoopTransformLinePostfix")));
                transforms++;
            }
            LogBoth("Goop sync hooks applied: " + installed + "/5 primitives, " + transforms
                + "/6 transformations.");
            goopNativeAdapterReady = true;
            MethodInfo effect = AccessTools.Method(typeof(DeadlyDeadlyGoopManager), "DoGoopEffect");
            if (effect != null)
            {
                harmony.Patch(effect, prefix: new HarmonyMethod(GetType().GetMethod("GoopEffectPrefix")),
                    postfix: new HarmonyMethod(GetType().GetMethod("GoopEffectPostfix")));
            }
            MethodInfo timelessEffect = AccessTools.Method(typeof(DeadlyDeadlyGoopManager), "DoTimelessGoopEffect");
            if (timelessEffect != null)
            {
                harmony.Patch(timelessEffect, prefix: new HarmonyMethod(GetType().GetMethod("GoopTimelessEffectPrefix")),
                    postfix: new HarmonyMethod(GetType().GetMethod("GoopEffectPostfix")));
            }
            MethodInfo processActor = AccessTools.Method(typeof(DeadlyDeadlyGoopManager), "ProcessGameActor",
                new Type[] { typeof(GameActor) });
            if (processActor != null)
                harmony.Patch(processActor, prefix: new HarmonyMethod(GetType().GetMethod("GoopProcessActorPrefix")),
                    transpiler: new HarmonyMethod(GetType().GetMethod("GoopPlayerStepTranspiler")));
            harmony.Patch(AccessTools.Method(typeof(PlayerController), "LateUpdate", Type.EmptyTypes),
                transpiler: new HarmonyMethod(GetType(), "GoopPoisonMeterTranspiler"));
            // The per-cell ignite entry is counted so a rebuilt cell that starts burning
            // again can be attributed to the native rule instead of to the rebuild.
            MethodInfo igniteCell = AccessTools.Method(typeof(DeadlyDeadlyGoopManager), "IgniteCell",
                new Type[] { typeof(IntVector2) });
            if (igniteCell != null)
            {
                harmony.Patch(igniteCell, postfix: new HarmonyMethod(GetType().GetMethod("GoopIgniteCellPostfix")));
            }
            MethodInfo recursiveElectrify = AccessTools.Method(typeof(DeadlyDeadlyGoopManager), "HandleRecursiveElectrification",
                new Type[] { typeof(IntVector2) });
            if (recursiveElectrify != null)
            {
                harmony.Patch(recursiveElectrify, postfix: new HarmonyMethod(GetType().GetMethod("GoopRecursiveElectrifyPostfix")));
            }
            MethodInfo freezeCell = AccessTools.Method(typeof(DeadlyDeadlyGoopManager), "FreezeCell",
                new Type[] { typeof(IntVector2) });
            if (freezeCell != null)
            {
                harmony.Patch(freezeCell,
                    prefix: new HarmonyMethod(GetType().GetMethod("GoopFreezeCellPrefix")),
                    postfix: new HarmonyMethod(GetType().GetMethod("GoopFreezeCellPostfix")));
            }
            // #255: keep __state separate from host capture (notably FreezeCell's bool).
            MethodInfo electrifyCell = AccessTools.Method(typeof(DeadlyDeadlyGoopManager), "ElectrifyCell",
                new Type[] { typeof(IntVector2) });
            bool freezeTiming = PatchGoopCellHook(harmony, freezeCell, "FreezePrefix", "Postfix", typeof(GoopTransformWrite));
            bool igniteTiming = PatchGoopCellHook(harmony, igniteCell, "IgnitePrefix", "Postfix", typeof(GoopTransformWrite));
            bool electricTiming = PatchGoopCellHook(harmony, electrifyCell, "ElectrifyPrefix", "Postfix", typeof(GoopTransformWrite));
            goopState.goopTransformTimerHooksReady = freezeTiming && igniteTiming && electricTiming && recursiveElectrify != null;
            // #254: the four per-cell native entries and the nesting depths that keep them from being
            // stamped twice.  Installed as prefix/postfix pairs; a missing target is counted
            // (`:cellHooks`) and reported as UNCOVERED by the run table instead of half-installed.
            InstallGoopCellHooks(harmony, igniteCell);
            InstallGoopFriendlyAuthorHooks(harmony);
        }

        private void InstallGoopCellHooks(Harmony harmony, MethodInfo igniteCell)
        {
            InstallGoopAuthorityHooks(harmony);
            Type manager = typeof(DeadlyDeadlyGoopManager);
            int expected = 0, installed = 0;
            // The five primitives and the six transformations already publish an area op; their
            // prefixes only mark the depth so the per-cell hooks below exclude what they cause.
            string[] primitives = new string[] { "AddGoopCircle", "AddGoopRing", "AddGoopLine",
                "AddGoopRect", "RemoveGoopCircle" };
            foreach (string name in primitives)
            {
                expected++;
                if (PatchGoopCellHook(harmony, AccessTools.Method(manager, name), "Prefix", null,
                    typeof(GoopPrimitiveScope), "Finalizer"))
                    installed++;
            }
            Type[] circleArgs = new Type[] { typeof(Vector2), typeof(float) };
            foreach (string name in new string[] { "IgniteGoopCircle", "FreezeGoopCircle", "ElectrifyGoopCircle" })
            {
                expected++;
                if (PatchGoopCellHook(harmony, AccessTools.Method(manager, name, circleArgs), "CirclePrefix", null,
                    typeof(GoopTransformScope), "Finalizer"))
                    installed++;
            }
            Type[] lineArgs = new Type[] { typeof(Vector2), typeof(Vector2), typeof(float) };
            foreach (string name in new string[] { "IgniteGoopLine", "FreezeGoopLine", "ElectrifyGoopLine" })
            {
                expected++;
                if (PatchGoopCellHook(harmony, AccessTools.Method(manager, name, lineArgs), "LinePrefix", null,
                    typeof(GoopTransformScope), "Finalizer"))
                    installed++;
            }
            MethodInfo addPoints = AccessTools.Method(manager, "AddGoopPoints",
                new Type[] { typeof(List<Vector2>), typeof(float), typeof(Vector2), typeof(float) });
            expected++;
            if (PatchGoopCellHook(harmony, addPoints, "GoopAddPointsPrefix", null,
                finalizerName: "GoopAddPointsFinalizer")) installed++;
            MethodInfo addPosition = AccessTools.Method(manager, "AddGoopedPosition",
                new Type[] { typeof(IntVector2), typeof(float), typeof(bool), typeof(int), typeof(int) });
            expected++;
            bool addCapture = PatchGoopCellHook(harmony, addPosition, "Prefix", "Postfix",
                typeof(GoopAddPositionScope), "Finalizer");
            bool addCausality = PatchGoopCellHook(harmony, addPosition, null, null,
                transpilerName: "GoopCausalAddTranspiler");
            bool addObservation = PatchGoopCellHook(harmony, addPosition, null, null,
                transpilerName: "GoopObserveAddTranspiler");
            if (addCapture && addCausality && addObservation) installed++;
            MethodInfo removePosition = AccessTools.Method(manager, "RemoveGoopedPosition",
                new Type[] { typeof(IntVector2) });
            expected++;
            bool removeCapture = PatchGoopCellHook(harmony, removePosition, "GoopRemovePositionPrefix", "GoopRemovePositionPostfix");
            bool removeCausality = PatchGoopCellHook(harmony, removePosition, "GoopCausalRemovePrefix", "GoopCausalRemovePostfix");
            bool clearCausality = PatchGoopCellHook(harmony, AccessTools.Method(manager, "ClearPerLevelData"),
                "GoopClearBurnsPrefix", "GoopCausalClearPostfix");
            if (removeCapture && removeCausality && clearCausality) installed++;
            MethodInfo forceClear = AccessTools.Method(manager, "ForceClearGoopsInCell",
                new Type[] { typeof(IntVector2) });
            expected++;
            if (PatchGoopCellHook(harmony, forceClear, "Prefix", "Postfix",
                typeof(GoopForceClearScope), "Finalizer")) installed++;
            // The IgniteCell *postfix* is the one the original surface already installed; only the
            // prefix (transition pre-state) is added here.
            expected++;
            if (PatchGoopCellHook(harmony, igniteCell, "GoopIgniteCellPrefix", null)) installed++;
            goopState.goopCellCaptureUnsupported = installed != expected;
            LogBoth("Goop cell capture hooks: " + installed + "/" + expected + " group(s) installed, failures="
                + goopState.goopCellHookFailures + (goopState.goopCellCaptureUnsupported ? " (UNCOVERED)" : ""));
        }

        public static void GoopClearBurnsPrefix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            plugin.goopState.goopCellBurns.Clear();
            plugin.goopState.goopRestoredBurns.Clear();
        }

        private void InstallGoopAuthorityHooks(Harmony harmony)
        {
            GunGoopScope.Install(harmony);
            Type manager = typeof(DeadlyDeadlyGoopManager);
            foreach (string name in new string[] { "AddGoopCircle", "AddGoopRing", "AddGoopLine",
                "AddGoopRect", "RemoveGoopCircle", "IgniteGoopCircle", "FreezeGoopCircle",
                "ElectrifyGoopCircle", "IgniteGoopLine", "FreezeGoopLine", "ElectrifyGoopLine",
                "AddGoopPoints", "DelayedClearGoopsInRadius", "ForceClearGoopsInCell", "IgniteCell",
                "FreezeCell", "ProcessProjectile" })
                PatchGoopCellHook(harmony, AccessTools.Method(manager, name), "GoopClientWritePrefix", null);
            PatchGoopCellHook(harmony, AccessTools.Method(manager, "AddGoopedPosition",
                new Type[] { typeof(IntVector2), typeof(float), typeof(bool), typeof(int), typeof(int) }),
                "GoopClientWritePrefix", "GoopAddPositionFireVisualPostfix");
            PatchGoopCellHook(harmony, AccessTools.Method(manager, "RemoveGoopedPosition",
                new Type[] { typeof(IntVector2) }), "GoopClientRemoveCellWritePrefix", null);
            PatchGoopCellHook(harmony, AccessTools.Method(manager, "RemoveGoopedPosition",
                new Type[] { typeof(List<IntVector2>) }), "GoopClientRemoveListPrefix", null,
                finalizerName: "GoopClientRemoveListFinalizer");
        }

        internal static float SanitizeGoopFadePeriod(GoopDefinition def)
        {
            if (def == null) return 0f;
            float fade = def.fadePeriod;
            if (float.IsNaN(fade) || float.IsInfinity(fade) || fade < 0f) return 0f;
            return fade;
        }

        internal static bool IsFiniteGoopCell(DeadlyDeadlyGoopManager.GoopPositionData data)
        {
            // IgniteCell may give originally eternal oil a finite, overridden life.
            if (data == null || (data.eternal && !data.lifespanOverridden)) return false;
            float life = data.remainingLifespan;
            return !float.IsNaN(life) && !float.IsInfinity(life) && life < float.MaxValue * 0.5f;
        }

        // Unified baseline-install check (Batch 3 #4 + Batch 4 #E4 inbound chunk drain queue).
        internal static bool IsClientGoopBaselineInstalling(EtgMultiplayerPlugin plugin)
        {
            if (plugin == null) return false;
            return plugin.goopNativeInstalling
                || plugin.goopBaselineInstallStage != GoopBaselineStageIdle
                || plugin.GoopInstallQueued > 0
                || plugin.goopChunkInboundQueue.Count > 0
                || plugin.pendingGoopBaselineEndPacket != null;
        }

        [HarmonyPriority(Priority.First)]
        public static bool GoopClientWritePrefix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin == null || !plugin.IsClient || !plugin.sessionStarted
                || plugin.goopState.applyingNetworkGoop || plugin.goopNativeInstalling;
        }

        [HarmonyPriority(Priority.First)]
        public static bool GoopClientRemoveCellWritePrefix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin == null || !plugin.IsClient || !plugin.sessionStarted
                || plugin.goopState.applyingNetworkGoop || plugin.goopNativeInstalling
                || plugin.goopState.Capture.ClientNativeDecayRemoving;
        }

        [HarmonyPriority(Priority.First)]
        public static bool GoopClientRemoveListPrefix(DeadlyDeadlyGoopManager __instance, List<IntVector2> __0, out bool __state)
        {
            __state = false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted
                || plugin.goopState.applyingNetworkGoop || plugin.goopNativeInstalling)
                return true;
            if (__instance == null || __0 == null) return false;
            if (!IsClientGoopBaselineInstalling(plugin) && ReferenceEquals(__0, __instance.m_removalPositions))
            {
                plugin.goopState.Capture.BeginDecayRemoval();
                __state = true;
                return true;
            }
            return false;
        }

        public static Exception GoopClientRemoveListFinalizer(Exception __exception, bool __state)
        {
            if (__state)
            {
                EtgMultiplayerPlugin plugin = Instance;
                if (plugin != null) plugin.goopState.Capture.EndDecayRemoval();
            }
            return __exception;
        }

        [HarmonyPriority(Priority.Low)]
        public static void GoopAddPositionFireVisualPostfix(DeadlyDeadlyGoopManager __instance, IntVector2 __0)
        {
            if (__instance == null || __instance.goopDefinition == null || __instance.m_goopedCells == null) return;
            DeadlyDeadlyGoopManager.GoopPositionData data;
            if (!__instance.m_goopedCells.TryGetValue(__0, out data) || data == null) return;
            if (data.HasPlayedFireOutro && IsFiniteGoopCell(data))
            {
                float fade = SanitizeGoopFadePeriod(__instance.goopDefinition);
                if (data.remainingLifespan > fade + 1f)
                    data.HasPlayedFireOutro = false;
            }
        }

        private bool PatchGoopCellHook(Harmony harmony, MethodBase target, string prefixName,
            string postfixName, Type scope = null, string finalizerName = null, string transpilerName = null)
        {
            if (target == null)
            {
                goopState.goopCellHookFailures++;
                LogBoth("Goop cell hook: native entry missing (" + (scope == null ? "" : scope.Name + ".")
                    + (prefixName ?? postfixName ?? transpilerName) + ")");
                return false;
            }
            try
            {
                BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
                HarmonyMethod prefix = prefixName == null ? null
                    : new HarmonyMethod((scope ?? GetType()).GetMethod(prefixName, flags));
                HarmonyMethod postfix = postfixName == null ? null
                    : new HarmonyMethod((scope ?? GetType()).GetMethod(postfixName, flags));
                HarmonyMethod finalizer = finalizerName == null ? null
                    : new HarmonyMethod((scope ?? GetType()).GetMethod(finalizerName, flags));
                HarmonyMethod transpiler = transpilerName == null ? null
                    : new HarmonyMethod(GetType().GetMethod(transpilerName, flags));
                harmony.Patch(target, prefix: prefix, postfix: postfix, finalizer: finalizer, transpiler: transpiler,
                    ilmanipulator: null);
                return true;
            }
            catch (Exception exception)
            {
                goopState.goopCellHookFailures++;
                LogBoth("Goop cell hook failed: " + target.Name + " " + exception.GetType().Name
                    + ": " + exception.Message);
                return false;
            }
        }

        private static bool GoopEffectAllowed(EtgMultiplayerPlugin plugin, GameActor actor)
        {
            if (plugin == null || !plugin.sessionStarted) return true;
            if (plugin.goopNativeInstalling || plugin.goopState.applyingNetworkGoop) return false;
            if (plugin.hosting) return true;
            // Existing victim-local health handling (BeforePlayerDamage) is not
            // enemy authority. Remote bodies and all client AI effects stay blocked.
            GameManager gm = GameManager.Instance;
            return actor is PlayerController && plugin.mySlot > 0 && plugin.mySlot <= MaxPeers
                && gm != null && !gm.IsFoyer && !gm.IsLoadingLevel && gm.PrimaryPlayer == actor;
        }

        public static bool GoopEffectPrefix(DeadlyDeadlyGoopManager __instance, GameActor actor)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (!GoopEffectAllowed(plugin, actor)) return false;
            if (plugin != null && plugin.ShouldSuppressFriendlyGoopDamage(__instance, actor)) return false;
            return true;
        }

        private static bool EnforceFiniteGoopDecayAtCell(DeadlyDeadlyGoopManager manager, IntVector2 cell)
        {
            if (manager == null || manager.m_goopedCells == null) return false;
            DeadlyDeadlyGoopManager.GoopPositionData data;
            if (!manager.m_goopedCells.TryGetValue(cell, out data) || data == null) return false;
            if (!IsFiniteGoopCell(data)) return false;
            float fade = SanitizeGoopFadePeriod(manager.goopDefinition);
            if (data.IsOnFire && data.remainingLifespan < fade)
            {
                data.IsOnFire = false;
                data.remainingFireTimer = 0f;
            }
            if (data.remainingLifespan <= 0f && !data.IsElectrified)
                return true; // expired non-electrified cell: suppress effect
            return false;
        }

        public static bool GoopTimelessEffectPrefix(DeadlyDeadlyGoopManager __instance, GameActor actor, IntVector2 goopPosition)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (!GoopEffectAllowed(plugin, actor)) return false;
            if (EnforceFiniteGoopDecayAtCell(__instance, goopPosition)) return false;
            if (plugin != null && plugin.ShouldSuppressFriendlyGoopDamage(__instance, actor)) return false;
            return true;
        }

        public static bool GoopProcessActorPrefix(DeadlyDeadlyGoopManager __instance, GameActor actor, ref bool __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (!GoopEffectAllowed(plugin, actor))
            {
                __result = false;
                return false;
            }
            if (__instance != null && actor != null && actor.specRigidbody != null)
            {
                Vector2 actorCenter = actor.specRigidbody.UnitCenter;
                IntVector2 actorCell = (actorCenter / DeadlyDeadlyGoopManager.GOOP_GRID_SIZE).ToIntVector2(VectorConversions.Floor);
                // Native IsPositionInGoop rejects expired cells and runs EndGoopEffect on exit.
                if (EnforceFiniteGoopDecayAtCell(__instance, actorCell)) return true;
            }
            if (plugin == null || !plugin.ShouldSuppressFriendlyGoopDamage(__instance, actor))
                return true;
            if (__instance == null || actor == null || actor.specRigidbody == null)
            {
                __result = false;
                return false;
            }
            Vector2 center = actor.specRigidbody.UnitCenter;
            if (!__instance.IsPositionInGoop(center))
                return true;
            IntVector2 cell = (center / DeadlyDeadlyGoopManager.GOOP_GRID_SIZE).ToIntVector2(VectorConversions.Floor);
            PlayerController pc = actor as PlayerController;
            if (pc != null && GoopPlayerStepAllowed() && __instance.goopDefinition != null
                && __instance.goopDefinition.playerStepsChangeLifetime
                && pc.IsGrounded && !pc.IsSlidingOverSurface && __instance.m_goopedCells != null)
            {
                for (int i = -2; i <= 2; i++)
                {
                    for (int j = -2; j <= 2; j++)
                    {
                        if (Mathf.Abs(i) + Mathf.Abs(j) > 3.5f) continue;
                        DeadlyDeadlyGoopManager.GoopPositionData stepData;
                        if (__instance.m_goopedCells.TryGetValue(new IntVector2(cell.x + i, cell.y + j), out stepData))
                            GoopApplyPlayerStep(stepData, __instance.goopDefinition.playerStepsLifetime, __instance);
                    }
                }
            }
            if (actor.IsFlying)
            {
                DeadlyDeadlyGoopManager.GoopPositionData data;
                if (__instance.m_goopedCells == null
                    || !__instance.m_goopedCells.TryGetValue(cell, out data)
                    || !data.IsOnFire)
                {
                    __result = false;
                    return false;
                }
            }
            if (pc != null && pc.CurrentGun != null && pc.CurrentGun.gunName == "Mermaid Gun")
            {
                __result = false;
                return false;
            }
            if (__instance.m_containedActors != null)
            {
                if (!__instance.m_containedActors.ContainsKey(actor))
                {
                    __instance.m_containedActors.Add(actor, 0f);
                    __instance.InitialGoopEffect(actor);
                }
                else
                {
                    __instance.m_containedActors[actor] += BraveTime.DeltaTime;
                }
            }
            __result = true;
            return false;
        }

        // Friendly contact still sets CurrentGoop for movement and exit effects. Only
        // the poison meter's decay check should treat this cell as harmless.
        public static bool GoopPoisonHoldsMeter(GoopDefinition goop, PlayerController player)
        {
            if (!goop.damagesPlayers) return false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            IntVector2 cell = (player.specRigidbody.UnitCenter / DeadlyDeadlyGoopManager.GOOP_GRID_SIZE)
                .ToIntVector2(VectorConversions.Floor);
            DeadlyDeadlyGoopManager manager;
            if (!DeadlyDeadlyGoopManager.allGoopPositionMap.TryGetValue(cell, out manager)
                || manager.goopDefinition != goop) return true;
            return !plugin.ShouldSuppressFriendlyGoopDamage(manager, player);
        }

        public static IEnumerable<CodeInstruction> GoopPoisonMeterTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            FieldInfo damage = AccessTools.Field(typeof(GoopDefinition), "damagesPlayers");
            foreach (CodeInstruction instruction in instructions)
            {
                if (instruction.opcode == OpCodes.Ldfld && Equals(instruction.operand, damage))
                {
                    instruction.opcode = OpCodes.Ldarg_0;
                    instruction.operand = null;
                    yield return instruction;
                    yield return new CodeInstruction(OpCodes.Call,
                        AccessTools.Method(typeof(EtgMultiplayerPlugin), "GoopPoisonHoldsMeter"));
                }
                else yield return instruction;
            }
        }

        public static bool GoopPlayerStepAllowed()
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin == null || !plugin.sessionStarted
                || (plugin.hosting && !plugin.goopNativeInstalling && !plugin.goopState.applyingNetworkGoop);
        }

        // Both the friendly-damage substitute and the native actor loop use
        // this one store. A player step has no op ID to replay after a cut.
        public static void GoopApplyPlayerStep(DeadlyDeadlyGoopManager.GoopPositionData cell,
            float lifetime, DeadlyDeadlyGoopManager manager)
        {
            if (!GoopPlayerStepAllowed() || !(cell.remainingLifespan > lifetime)) return;
            cell.remainingLifespan = lifetime;
            EtgMultiplayerPlugin plugin = Instance;
            if (GoopCellAuthorityHost(plugin)) plugin.NoteGoopUnjournaledMutation(manager);
        }

        public static IEnumerable<CodeInstruction> GoopPlayerStepTranspiler(
            IEnumerable<CodeInstruction> original, MethodBase __originalMethod, ILGenerator generator)
        {
            MethodInfo process = AccessTools.Method(typeof(DeadlyDeadlyGoopManager), "ProcessGameActor",
                new Type[] { typeof(GameActor) });
            Type cell = typeof(DeadlyDeadlyGoopManager).GetNestedType("GoopPositionData", BindingFlags.NonPublic);
            FieldInfo lifetime = cell == null ? null : AccessTools.Field(cell, "remainingLifespan");
            if (!Equals(__originalMethod, process) || lifetime == null || lifetime.IsStatic
                || lifetime.FieldType != typeof(float))
                throw new InvalidOperationException("Unrecognized goop player-step lifetime contract");
            List<CodeInstruction> body = new List<CodeInstruction>();
            int stores = 0;
            foreach (CodeInstruction instruction in original)
            {
                if (instruction.blocks.Count != 0)
                    throw new InvalidOperationException("Unexpected goop player-step exception region");
                body.Add(new CodeInstruction(instruction));
                if (instruction.opcode == OpCodes.Stfld && Equals(instruction.operand, lifetime)) stores++;
            }
            if (stores != 1)
                throw new InvalidOperationException("Goop player-step requires exactly one lifetime store");
            for (int i = 0; i < body.Count; i++)
            {
                CodeInstruction store = body[i];
                if (store.opcode != OpCodes.Stfld || !Equals(store.operand, lifetime)) continue;
                // The existing stack holds [cell, lifetime]. Keep the original
                // branch labels on ldarg.0 and pass the manager as argument 3.
                store.opcode = OpCodes.Ldarg_0;
                store.operand = null;
                body.Insert(i + 1, new CodeInstruction(OpCodes.Call,
                    AccessTools.Method(typeof(EtgMultiplayerPlugin), "GoopApplyPlayerStep")));
                break;
            }
            return body;
        }

        // A restored cell cannot run actor effects during installation. Afterwards
        // only the host or the existing victim-local player path may run them.
        // Every per-cell ignition is native dynamics (spread, self ignition, an enemy
        // attack), which is why the rebuild's fidelity is measured in-frame instead of
        // across them; the counter makes that attribution checkable in a run.
        public static void GoopIgniteCellPostfix(DeadlyDeadlyGoopManager __instance, IntVector2 __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            plugin.goopNativeIgnitions++;
            if (plugin.goopNativeInstalling) plugin.goopNativeIgnitionsDuringInstall++;
            // #254: the transition itself, published as the native per-cell entry.  The prefix read
            // the pre-state (absent/already burning is not a transition); the rest of the nesting
            // matrix was decided there too.  Arguments are bound by index (__0) because the native
            // parameter names are not part of what this ticket verified.
            if (!plugin.goopState.goopIgniteCellPublishable) return;
            plugin.goopState.goopIgniteCellPublishable = false;
            GoopRecordCell(plugin, __instance, GoopWire.OpIgniteCell, __0.x, __0.y, 0f);
        }

        private IEnumerator GoopObserveHostFlood(DeadlyDeadlyGoopManager manager, IEnumerator native, GoopOp owner)
        {
            return goopState.goopFloodPool.Rent(this, manager, native, owner, default(GoopTransformTiming));
        }

        private void ResetGoopFloods()
        {
            unchecked { goopState.goopTransformGeneration++; }
            goopState.goopSuspendedHostFloods.Clear();
            goopState.Capture.ResetFloods();
            // A reentrant reset must leave a moving lease visible (and invalid)
            // to the cell hook until its MoveNext finally unwinds the scope.
            goopState.goopFloodPool.CancelAll(this);
        }

        public static void GoopRecursiveElectrifyPostfix(DeadlyDeadlyGoopManager __instance, IntVector2 __0,
            ref IEnumerator __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            // The factory returns before the first cell is written. Each circle (including
            // every step of a line) owns its own native iterator and semaphore, but all
            // steps share one admission lag, not one deadline. Never leave scope set at yield.
            bool timed = plugin != null && plugin.goopState.Capture.TransformTiming.kind == GoopWire.OpElectrifyCircle
                && ReferenceEquals(plugin.goopState.Capture.TransformTiming.manager, __instance);
            // Even an eternal wire op can yield and outlive this visit. Timing
            // selects the optional clamp, never whether to lease a client iterator.
            if (__result != null && plugin != null && (timed || plugin.goopState.applyingNetworkGoop
                || (plugin.sessionStarted && !plugin.hosting)))
            {
                __result = plugin.goopState.goopFloodPool.Rent(plugin, __instance, __result, null,
                    timed ? plugin.goopState.Capture.TransformTiming : default(GoopTransformTiming));
            }
            else if (__result != null && GoopCellAuthorityHost(plugin))
            {
                // A direct factory publishes below. Inside a shape, share the
                // pending record until the outermost circle/line postfix stamps it.
                __result = plugin.goopState.Capture.ObserveHostFlood(plugin, __instance, __result);
            }
            if (!GoopPublishAllowed(plugin, __instance)) return;
            if (plugin.goopState.Capture.PrimitiveDepth > 0 || plugin.goopState.Capture.TransformDepth > 0) return;
            if (__instance.goopDefinition == null || !__instance.goopDefinition.CanBeElectrified) return;
            DeadlyDeadlyGoopManager.GoopPositionData data;
            if (__instance.m_goopedCells == null || !__instance.m_goopedCells.TryGetValue(__0, out data)
                || data == null || data.IsFrozen || data.remainingLifespan < __instance.goopDefinition.fadePeriod)
            {
                return;
            }
            // The native circle starts at its first matching cell. Encode only this seed.
            float cx = (__0.x + 0.125f) * DeadlyDeadlyGoopManager.GOOP_GRID_SIZE;
            float cy = (__0.y + 0.125f) * DeadlyDeadlyGoopManager.GOOP_GRID_SIZE;
            GoopRecord(plugin, __instance, GoopWire.OpElectrifyCircle, cx, cy,
                DeadlyDeadlyGoopManager.GOOP_GRID_SIZE * 0.9f, 0f, 0f, -1, false);
        }

        public static void GoopFreezeCellPrefix(DeadlyDeadlyGoopManager __instance, IntVector2 __0, out bool __state)
        {
            __state = false;
            EtgMultiplayerPlugin plugin = Instance;
            if (!GoopPublishAllowed(plugin, __instance)) return;
            if (plugin.goopState.Capture.PrimitiveDepth > 0 || plugin.goopState.Capture.TransformDepth > 0) return;
            if (__instance.goopDefinition == null || !__instance.goopDefinition.CanBeFrozen) return;
            DeadlyDeadlyGoopManager.GoopPositionData data;
            // Native FreezeCell always writes the full timer, even on ice.
            // As for a circle, only an already-full frozen cell is a no-op.
            if (__instance.m_goopedCells != null
                && __instance.m_goopedCells.TryGetValue(__0, out data)
                && data != null && (!data.IsFrozen || data.remainingFreezeTimer != __instance.goopDefinition.freezeLifespan))
            {
                __state = true;
            }
        }

        public static void GoopFreezeCellPostfix(DeadlyDeadlyGoopManager __instance, IntVector2 __0, bool __state)
        {
            if (!__state) return;
            EtgMultiplayerPlugin plugin = Instance;
            if (!GoopPublishAllowed(plugin, __instance)) return;
            if (plugin.goopState.Capture.PrimitiveDepth > 0 || plugin.goopState.Capture.TransformDepth > 0) return;
            if (__instance.goopDefinition == null || !__instance.goopDefinition.CanBeFrozen) return;
            float cx = (__0.x + 0.125f) * DeadlyDeadlyGoopManager.GOOP_GRID_SIZE;
            float cy = (__0.y + 0.125f) * DeadlyDeadlyGoopManager.GOOP_GRID_SIZE;
            GoopRecord(plugin, __instance, GoopWire.OpFreezeCircle, cx, cy,
                DeadlyDeadlyGoopManager.GOOP_GRID_SIZE * 0.9f, 0f, 0f, -1, false);
        }

        public static void GoopEffectPostfix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.goopNativeInstalling) return;
            plugin.goopNativeEffectsDuringInstall++;
        }

        private static bool GoopPublishAllowed(EtgMultiplayerPlugin plugin, DeadlyDeadlyGoopManager manager)
        {
            // Local replays (client applying a network op, or any process
            // replaying world state) must never be re-published.
            if (plugin == null || !plugin.sessionStarted || !plugin.hosting || plugin.goopState.applyingNetworkGoop
                || manager == null || manager.goopDefinition == null)
            {
                // A non-host's *own* game asking to change goop is counted: this postfix only
                // suppresses the publication, so that mutation still happened locally and nothing on
                // this end will ever remove it except the next snapshot's sweep (measured: `ex25452`
                // cells swept as extras on all three clients).  `:glc` is the number that decides
                // whether the clients have to stop mutating goop at all.
                if (plugin != null && plugin.sessionStarted && !plugin.hosting && !plugin.goopState.applyingNetworkGoop)
                    plugin.goopState.goopLocalAuthorRejects++;
                return false;
            }
            return true;
        }

        public static void GoopCirclePostfix(DeadlyDeadlyGoopManager __instance,
            Vector2 center, float radius, int sourceID, bool suppressSplashes)
        {
            GoopPrimitiveExit();
            EtgMultiplayerPlugin plugin = Instance;
            if (!GoopPublishAllowed(plugin, __instance)) return;
            if (plugin.goopState.Capture.PrimitiveDepth > 0 || !plugin.goopState.Capture.PrimitiveChanged) return;
            GoopRecord(plugin, __instance, GoopWire.OpCircle, center.x, center.y, radius, 0f, 0f, sourceID,
                suppressSplashes);
        }

        public static void GoopRingPostfix(DeadlyDeadlyGoopManager __instance,
            Vector2 center, float minRadius, float maxRadius, int sourceID, bool suppressSplashes)
        {
            GoopPrimitiveExit();
            EtgMultiplayerPlugin plugin = Instance;
            if (!GoopPublishAllowed(plugin, __instance)) return;
            if (plugin.goopState.Capture.PrimitiveDepth > 0 || !plugin.goopState.Capture.PrimitiveChanged) return;
            GoopRecord(plugin, __instance, GoopWire.OpRing, center.x, center.y, minRadius, maxRadius, 0f,
                sourceID, suppressSplashes);
        }

        // AddGoopLine/AddGoopRect have no source parameter at all: their bodies call
        // AddGoopedPosition with the -1 literal (AddGoopLine IL_0203-0205, AddGoopRect
        // IL_0070-0072), so "no known cause" is the host's real value and the only one a
        // receiver may replay.  Recording anything else here would invent causality.
        public static void GoopLinePostfix(DeadlyDeadlyGoopManager __instance,
            Vector2 p1, Vector2 p2, float radius)
        {
            GoopPrimitiveExit();
            EtgMultiplayerPlugin plugin = Instance;
            if (!GoopPublishAllowed(plugin, __instance)) return;
            if (plugin.goopState.Capture.PrimitiveDepth > 0 || !plugin.goopState.Capture.PrimitiveChanged) return;
            GoopRecord(plugin, __instance, GoopWire.OpLine, p1.x, p1.y, p2.x, p2.y, radius, GoopWire.SourceCauseNone, false);
        }

        public static void GoopRectPostfix(DeadlyDeadlyGoopManager __instance, Vector2 min, Vector2 max)
        {
            GoopPrimitiveExit();
            EtgMultiplayerPlugin plugin = Instance;
            if (!GoopPublishAllowed(plugin, __instance)) return;
            if (plugin.goopState.Capture.PrimitiveDepth > 0 || !plugin.goopState.Capture.PrimitiveChanged) return;
            GoopRecord(plugin, __instance, GoopWire.OpRect, min.x, min.y, max.x, max.y, 0f, GoopWire.SourceCauseNone, false);
        }

        public static void GoopRemoveCirclePostfix(DeadlyDeadlyGoopManager __instance,
            Vector2 center, float radius)
        {
            GoopPrimitiveExit();
            EtgMultiplayerPlugin plugin = Instance;
            if (!GoopPublishAllowed(plugin, __instance)) return;
            if (plugin.goopState.Capture.PrimitiveDepth > 0 || !plugin.goopState.Capture.PrimitiveChanged) return;
            GoopRecord(plugin, __instance, GoopWire.OpRemoveCircle, center.x, center.y, radius, 0f, 0f, GoopWire.SourceCauseNone, false);
        }

        // One postfix per shape for the six transformation entries: the method
        // name decides the kind, so a rename cannot silently record the wrong
        // family (an unknown name is counted instead).
        public static void GoopTransformPostfix(DeadlyDeadlyGoopManager __instance,
            Vector2 center, float radius, MethodBase __originalMethod)
        {
            GoopTransformExit();
            EtgMultiplayerPlugin plugin = Instance;
            if (!GoopPublishAllowed(plugin, __instance)) return;
            if (plugin.goopState.Capture.TransformDepth > 0 || !plugin.goopState.Capture.TransformChanged) return;
            byte kind;
            if (!GoopTransformKind(__originalMethod.Name, out kind))
            {
                plugin.goopState.goopTransformUnknowns++;
                return;
            }
            // A transformation stamps neither lastSourceID nor frameGooped on the cells it
            // converts (verified against the shipping IL), so it has no cause to carry.
            GoopRecord(plugin, __instance, kind, center.x, center.y, radius, 0f, 0f, GoopWire.SourceCauseNone, false);
        }

        public static void GoopTransformLinePostfix(DeadlyDeadlyGoopManager __instance,
            Vector2 p1, Vector2 p2, float radius, MethodBase __originalMethod)
        {
            GoopTransformExit();
            EtgMultiplayerPlugin plugin = Instance;
            if (!GoopPublishAllowed(plugin, __instance)) return;
            if (plugin.goopState.Capture.TransformDepth > 0 || !plugin.goopState.Capture.TransformChanged) return;
            byte kind;
            if (!GoopTransformKind(__originalMethod.Name, out kind))
            {
                plugin.goopState.goopTransformUnknowns++;
                return;
            }
            GoopRecord(plugin, __instance, kind, p1.x, p1.y, p2.x, p2.y, radius, GoopWire.SourceCauseNone, false);
        }

        private static bool GoopTransformKind(string name, out byte kind)
        {
            kind = 0;
            if (name == "IgniteGoopCircle") kind = GoopWire.OpIgniteCircle;
            else if (name == "IgniteGoopLine") kind = GoopWire.OpIgniteLine;
            else if (name == "FreezeGoopCircle") kind = GoopWire.OpFreezeCircle;
            else if (name == "FreezeGoopLine") kind = GoopWire.OpFreezeLine;
            else if (name == "ElectrifyGoopCircle") kind = GoopWire.OpElectrifyCircle;
            else if (name == "ElectrifyGoopLine") kind = GoopWire.OpElectrifyLine;
            else return false;
            return true;
        }

        // ---- #254: per-cell capture ---------------------------------------------------------------

        // True only on the end that owns world state and is not replaying/installing; the same
        // predicate GoopPublishAllowed encodes, split out because the depth counters need it without
        // a manager identity.
        private static bool GoopCellAuthorityHost(EtgMultiplayerPlugin plugin)
        {
            return plugin != null && plugin.sessionStarted && plugin.hosting
                && !plugin.goopState.applyingNetworkGoop && !plugin.goopNativeInstalling;
        }

        // The capture gate every per-cell hook passes through once per *native call* (not per cell it
        // internally touches).  A client's own game asking to change goop is counted in the existing
        // `:glc` bucket - the number that decides whether clients must stop mutating goop at all -
        // while a replay or an install is expected work, not authorship, and is counted separately.
        private static bool GoopCellCaptureGate(EtgMultiplayerPlugin plugin)
        {
            if (plugin == null || !plugin.sessionStarted) return false;
            if (!plugin.hosting)
            {
                // Only a *top-level* client-authored change is that fact: an inner per-cell call
                // belongs to the area entry whose postfix already counted it in `:glc`, and counting
                // each of its cells would make one transform look like dozens of client mutations.
                if (!plugin.goopState.applyingNetworkGoop && !plugin.goopNativeInstalling
                    && plugin.goopState.goopCellReplayGuard == 0
                    && plugin.goopState.Capture.PrimitiveDepth == 0 && plugin.goopState.Capture.TransformDepth == 0
                    && plugin.goopState.Capture.AddPositionDepth == 0 && plugin.goopState.Capture.AddPointsDepth == 0
                    && plugin.goopState.Capture.ForceClearDepth == 0)
                    plugin.goopState.goopLocalAuthorRejects++;
                return false;
            }
            if (plugin.goopState.applyingNetworkGoop) { plugin.goopState.goopCellApplySuppressed++; return false; }
            if (plugin.goopNativeInstalling) { plugin.goopState.goopCellInstallSuppressed++; return false; }
            return true;
        }

        public static void GoopPrimitivePrefix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null)
            {
                plugin.goopState.Capture.EnterPrimitive(plugin.goopState);
            }
        }

        public static void GoopPrimitiveExit()
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null) plugin.goopState.Capture.ExitPrimitive();
        }

        private static class GoopPrimitiveScope
        {
            public static void Prefix(out int? __state)
            {
                EtgMultiplayerPlugin plugin = Instance;
                __state = plugin == null ? (int?)null : plugin.goopState.Capture.PrimitiveDepth;
                GoopPrimitivePrefix();
            }

            public static Exception Finalizer(int? __state, Exception __exception)
            {
                EtgMultiplayerPlugin plugin = Instance;
                if (plugin != null && __state.HasValue) plugin.goopState.Capture.UnwindPrimitive(__state.Value);
                return __exception;
            }
        }

        public static void GoopTimedRectIteratorPostfix(DeadlyDeadlyGoopManager __instance,
            ref IEnumerator __result)
        {
            if (__instance == null || __result == null) return;
            __result = new ScopedNativeIterator<DeadlyDeadlyGoopManager>(__result, __instance,
                delegate { return goopTimedRectScope; },
                delegate(DeadlyDeadlyGoopManager value) { goopTimedRectScope = value; }, null);
        }

        public static void GoopTransformPrefix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null)
            {
                plugin.goopState.Capture.EnterTransform();
            }
        }

        internal struct GoopPrimitiveBurnOutcome
        {
            public IntVector2 cell;
            public float fraction;
            public bool refreshed;
        }

        public static void GoopTransformCirclePrefix(DeadlyDeadlyGoopManager __instance,
            Vector2 __0, float __1, MethodBase __originalMethod)
        {
            GoopTransformPrefix();
            EtgMultiplayerPlugin plugin = Instance;
            if (!GoopCellAuthorityHost(plugin) || plugin.goopState.Capture.TransformChanged) return;
            byte kind;
            if (!GoopTransformKind(__originalMethod.Name, out kind)) return;
            GoopDefinition definition = __instance == null ? null : __instance.goopDefinition;
            if (definition == null || (kind == GoopWire.OpIgniteCircle && !definition.CanBeIgnited)
                || (kind == GoopWire.OpFreezeCircle && !definition.CanBeFrozen)
                || (kind == GoopWire.OpElectrifyCircle && !definition.CanBeElectrified)) return;
            var cells = GoopNativeCells(__instance);
            if (cells == null) { plugin.goopState.Capture.NoteTransformChange(); return; }
            if (cells.Count == 0) return;
            float grid = DeadlyDeadlyGoopManager.GOOP_GRID_SIZE;
            int minX = Mathf.CeilToInt((__0.x - __1) / grid), maxX = Mathf.FloorToInt((__0.x + __1) / grid);
            int minY = Mathf.CeilToInt((__0.y - __1) / grid), maxY = Mathf.FloorToInt((__0.y + __1) / grid);
            Vector2 center = __0 / grid;
            float radiusSquared = (__1 / grid) * (__1 / grid);
            for (int cellX = minX; cellX < maxX; cellX++)
                for (int cellY = minY; cellY < maxY; cellY++)
                {
                    if (kind != GoopWire.OpIgniteCircle
                        && (new Vector2(cellX, cellY) - center).sqrMagnitude > radiusSquared) continue;
                    GoopNativeLightCell before;
                    if (!plugin.GoopNativeTryReadLight(cells, new IntVector2(cellX, cellY), out before)) continue;
                    bool changes = kind == GoopWire.OpIgniteCircle
                        ? !before.isOnFire || (definition.ignitionChangesLifetime
                            && (!before.lifespanOverridden || before.remainingLifespan > definition.ignitedLifetime))
                        : kind == GoopWire.OpFreezeCircle
                            ? !before.isFrozen || before.remainingFreezeTimer != definition.freezeLifespan
                            : !before.isFrozen && before.remainingLifespan >= definition.fadePeriod;
                    if (kind == GoopWire.OpElectrifyCircle && changes && before.isElectrified
                        && before.remainingElectrifiedTime == definition.electrifiedTime)
                    {
                        changes = false;
                        var neighbors = cells[new IntVector2(cellX, cellY)].neighborGoopData;
                        for (int index = 0; index < neighbors.Length; ++index)
                        {
                            var neighbor = neighbors[index];
                            if (neighbor == null || (neighbor.IsElectrified
                                && neighbor.remainingElectrifiedTime >= definition.electrifiedTime - 0.01f)) continue;
                            changes = true;
                            break;
                        }
                    }
                    if (changes) plugin.goopState.Capture.NoteTransformChange();
                    if (changes || kind == GoopWire.OpElectrifyCircle) return;
                }
        }

        public static void GoopTransformExit()
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null) plugin.goopState.Capture.ExitTransform();
        }

        private static class GoopTransformScope
        {
            public static void CirclePrefix(DeadlyDeadlyGoopManager __instance,
                Vector2 __0, float __1, MethodBase __originalMethod, out int? __state)
            {
                EtgMultiplayerPlugin plugin = Instance;
                __state = plugin == null ? (int?)null : plugin.goopState.Capture.TransformDepth;
                GoopTransformCirclePrefix(__instance, __0, __1, __originalMethod);
            }

            public static void LinePrefix(out int? __state)
            {
                EtgMultiplayerPlugin plugin = Instance;
                __state = plugin == null ? (int?)null : plugin.goopState.Capture.TransformDepth;
                GoopTransformPrefix();
            }

            public static Exception Finalizer(int? __state, Exception __exception)
            {
                EtgMultiplayerPlugin plugin = Instance;
                if (plugin != null && __state.HasValue) plugin.goopState.Capture.UnwindTransform(__state.Value);
                return __exception;
            }
        }

        // ④ AddGoopPoints: the beam floor.  The depth it opens is what lets the AddGoopedPosition
        // postfix publish the per-cell adds the bitmap produced; the gate runs once here, so a client
        // replay of the same call does not count every inner add.
        public static void GoopAddPointsPrefix(DeadlyDeadlyGoopManager __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            plugin.goopState.Capture.EnterAddPoints(plugin);
            if (plugin.goopState.Capture.AddPointsAuthority) plugin.goopNativeCellAddPointsCalls++;
        }

        public static void GoopAddPointsPostfix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            plugin.goopState.Capture.ExitAddPoints();
        }

        public static Exception GoopAddPointsFinalizer(Exception __exception)
        {
            GoopAddPointsPostfix();
            return __exception;
        }

        public struct GoopAddObservation
        {
            internal bool entered, active, created, hasBefore, ownershipChanged;
            internal bool replayHandled, replayBlocked;
            internal float priorBurnRemaining;
            internal DeadlyDeadlyGoopManager.GoopPositionData refreshed;
            internal GoopNativeAddRefresh before;
        }

        private static class GoopAddObservationHook { internal static bool installed; }

        private static IEnumerable<CodeInstruction> AddGoopCausalWriteWitnesses(IEnumerable<CodeInstruction> original)
        {
            MethodInfo dirty = AccessTools.Method(typeof(DeadlyDeadlyGoopManager), "SetDirty",
                new Type[] { typeof(IntVector2) });
            Type data = typeof(DeadlyDeadlyGoopManager).GetNestedType("GoopPositionData",
                BindingFlags.Public | BindingFlags.NonPublic);
            FieldInfo source = AccessTools.Field(data, "lastSourceID");
            MethodInfo written = AccessTools.Method(typeof(EtgMultiplayerPlugin), "GoopCausalAddWritten");
            foreach (CodeInstruction instruction in original)
            {
                yield return instruction;
                if ((instruction.opcode == OpCodes.Stfld && Equals(instruction.operand, source))
                    || instruction.Calls(dirty))
                {
                    yield return new CodeInstruction(OpCodes.Ldarg_0);
                    yield return new CodeInstruction(OpCodes.Ldarg_1);
                    yield return new CodeInstruction(OpCodes.Call, written);
                }
            }
        }

        public static IEnumerable<CodeInstruction> GoopObserveAddTranspiler(IEnumerable<CodeInstruction> original)
        {
            List<CodeInstruction> body = new List<CodeInstruction>(original);
            FieldInfo cells = AccessTools.Field(typeof(DeadlyDeadlyGoopManager), "m_goopedCells");
            MethodInfo add = cells == null ? null : cells.FieldType.GetMethod("Add");
            MethodInfo read = cells == null ? null : cells.FieldType.GetMethod("get_Item");
            int creation = -1, refresh = -1;
            for (int index = 0; add != null && read != null && index < body.Count; index++)
            {
                if (body[index].Calls(add))
                {
                    if (creation >= 0) { creation = -1; break; }
                    creation = index;
                }
                else if (creation >= 0 && refresh < 0 && body[index].Calls(read)) refresh = index;
            }
            GoopAddObservationHook.installed = creation >= 0 && refresh > creation;
            if (!GoopAddObservationHook.installed) return body;
            Type plugin = typeof(EtgMultiplayerPlugin);
            body.Insert(refresh + 1, new CodeInstruction(OpCodes.Dup));
            body.Insert(refresh + 2, new CodeInstruction(OpCodes.Call, AccessTools.Method(plugin, "GoopObserveAddRefresh")));
            body.Insert(creation + 1, new CodeInstruction(OpCodes.Call, AccessTools.Method(plugin, "GoopObserveAddCreation")));
            return body;
        }

        public static void GoopObserveAddCreation()
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.goopState.Capture.AddObservation.active) plugin.goopState.Capture.ObserveCreation();
        }

        public static void GoopObserveAddRefresh(DeadlyDeadlyGoopManager.GoopPositionData cell)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null) plugin.goopState.Capture.ObserveRefresh(cell, plugin.hosting);
        }

        public static bool GoopAddPositionPrefix(DeadlyDeadlyGoopManager __instance, IntVector2 __0,
            out GoopAddObservation __state)
        {
            __state = default(GoopAddObservation);
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return true;
            // Run both ordering gates here: a superseded write is terminal,
            // unlike a native refusal. Independent Harmony prefixes can skip one another.
            if (plugin.goopState.Causality.Creating && (!GoopCausalAddPrefix(__0)
                || GoopTransformTiming.HasBurnAtOrAfter(plugin, __0, plugin.goopState.Causality.OpId)))
            {
                plugin.goopState.Capture.NoteReplayHandled();
                return false;
            }
            __state = plugin.goopState.Capture.EnterPosition(plugin);
            return true;
        }

        internal struct GoopCellRefreshKey : IEquatable<GoopCellRefreshKey>
        {
            public int managerId;
            public int x;
            public int y;

            public bool Equals(GoopCellRefreshKey other)
            {
                return managerId == other.managerId && x == other.x && y == other.y;
            }

            public override int GetHashCode()
            {
                return ((managerId * 397) ^ x) * 397 ^ y;
            }
        }

        private bool ShouldThrottleGoopCellRefresh(DeadlyDeadlyGoopManager manager, IntVector2 cell)
        {
            if (manager == null) return false;
            float now = Time.unscaledTime;
            GoopCellRefreshKey key = new GoopCellRefreshKey
            {
                managerId = manager.GetInstanceID(),
                x = cell.x,
                y = cell.y
            };
            float lastAt;
            if (goopState.goopCellRefreshSentAt.TryGetValue(key, out lastAt)
                && now - lastAt < GoopCellRefreshCooldownSeconds)
            {
                return true;
            }
            while (goopState.goopCellRefreshExpiry.Count > 0 && now - goopState.goopCellRefreshExpiry.Peek().Value >= GoopCellRefreshCooldownSeconds)
            {
                KeyValuePair<GoopCellRefreshKey, float> expired = goopState.goopCellRefreshExpiry.Dequeue();
                float current;
                if (goopState.goopCellRefreshSentAt.TryGetValue(expired.Key, out current) && current == expired.Value)
                    goopState.goopCellRefreshSentAt.Remove(expired.Key);
            }
            goopState.goopCellRefreshSentAt[key] = now;
            goopState.goopCellRefreshExpiry.Enqueue(new KeyValuePair<GoopCellRefreshKey, float>(key, now));
            return false;
        }

        public static void GoopAddPositionPostfix(DeadlyDeadlyGoopManager __instance,
            IntVector2 __0, float __1, bool __2, int __3, int __4, GoopAddObservation __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !__state.entered) return;
            if (plugin.goopState.Capture.AddObservation.created || plugin.goopState.Capture.AddObservation.refreshed != null)
                plugin.TrackFriendlyGoopCellAdd(__instance, __0);
            GoopAddObservation observation = plugin.goopState.Capture.RestoreObservation(__state);
            if (plugin.goopState.Causality.Creating)
            {
                if (observation.created || observation.refreshed != null)
                    plugin.goopState.Capture.NoteReplayHandled();
                else
                {
                    // Shapes can also hit walls or permanent cells. Only a replaceable
                    // foreign owner still occupying the target proves a missed overwrite.
                    DeadlyDeadlyGoopManager owner;
                    DeadlyDeadlyGoopManager.GoopPositionData old;
                    if (DeadlyDeadlyGoopManager.allGoopPositionMap.TryGetValue(__0, out owner)
                        && owner != __instance && owner.m_goopedCells.TryGetValue(__0, out old) && !old.eternal)
                        plugin.goopState.Capture.NoteReplayBlocked();
                }
            }
            bool observedAdd = plugin.goopState.Causality.Creating && plugin.goopState.Capture.TransformTiming.manager != null;
            if (!plugin.hosting && !observedAdd)
            {
                // A plain creation supersedes a locally expired burn, even if the
                // new terrain belongs to another manager at this coordinate.
                if (plugin.goopState.Causality.Creating && plugin.goopState.goopCellBurns.ContainsKey(__0)
                    && plugin.GoopNativeCellExists(__instance, __0))
                    GoopTransformTiming.RetireBurn(plugin, __instance, __0);
                plugin.goopState.Capture.ExitPosition();
                return;
            }
            ulong changedAtId = 0;
            try
            {
                if (observedAdd)
                {
                    plugin.goopState.Capture.TransformTiming.FinishBurnRefresh(plugin, __instance, __0, observation);
                    return;
                }
                bool oil = observation.refreshed != null && !__instance.goopDefinition.usesLifespan
                    && __instance.goopDefinition.ignitionChangesLifetime;
                bool burnRefresh = oil && observation.refreshed.IsOnFire && observation.refreshed.remainingLifespan > 0f;
                if (oil && plugin.goopState.Capture.PrimitiveDepth > 0)
                {
                    if (burnRefresh) plugin.goopState.Capture.NoteBurnRefresh();
                    // Ignition, native cap and add tick round independently. LateUpdate
                    // clears the fire bit below fade, then native add restores eternal
                    // oil, so only the pre-write sample still holds that faded clock.
                    float prior = burnRefresh ? observation.priorBurnRemaining : observation.before.remainingLifespan;
                    float fade = SanitizeGoopFadePeriod(__instance.goopDefinition);
                    const float margin = 2f / GoopWire.TicksPerSecond;
                    bool ambiguous = burnRefresh ? prior > 0f && prior != observation.refreshed.remainingLifespan
                        : observation.hasBefore && !observation.refreshed.IsOnFire && prior >= fade - margin;
                    if (ambiguous && prior <= fade + margin && __1 >= 0f && __1 <= 1f)
                        plugin.goopState.goopPrimitiveBurnEvidence.Add(new GoopPrimitiveBurnOutcome {
                            cell = __0, fraction = __1, refreshed = burnRefresh
                        });
                }
                bool fromAddPoints = plugin.goopState.Capture.AddPointsDepth > 0;
                bool fromTimedRect = !fromAddPoints && ReferenceEquals(goopTimedRectScope, __instance);
                if (observation.active && plugin.goopState.Capture.PrimitiveDepth > 0
                    && !plugin.goopState.Capture.PrimitiveChanged && GoopAddChanged(ref observation))
                    plugin.goopState.Capture.NotePrimitiveChange();
                if (!fromAddPoints && !fromTimedRect)
                {
                    // An add reached from one of the five primitives: the area op that made the call
                    // already carries this cell, so it is excluded.  Counted only for the host's own
                    // authoritative calls, so replaying an area op on a client does not inflate it.
                    if (GoopCellAuthorityHost(plugin)) plugin.goopState.goopCellNestedAddPos++;
                    // Standalone native refreshes have no enclosing area op.
                    if (plugin.goopState.Capture.PrimitiveDepth == 0 && observation.active && GoopAddChanged(ref observation))
                        plugin.NoteGoopUnjournaledMutation(__instance);
                    return;
                }
                if (fromAddPoints)
                {
                    if (!plugin.goopState.Capture.AddPointsAuthority) return;
                }
                else if (!GoopCellCaptureGate(plugin)) return;
                if (!observation.active || !GoopAddChanged(ref observation)) return;
                changedAtId = plugin.goopState.nextGoopOpId;
                plugin.goopNativeCellAdds++;
                // The module's only AddGoopPoints caller (BasicBeamController::HandleGoopFrame) hands
                // the native entry the literal (fraction, false, -1, -1).  Anything else is not the
                // shape this kind was defined for, so it is refused loudly instead of guessed at.
                if (__2 || __3 != -1 || __4 != -1)
                {
                    plugin.goopState.goopCellAddArgs++;
                    if (plugin.goopState.goopCellAddArgs <= 3 || plugin.goopState.goopCellAddArgs % 50 == 0)
                        plugin.LogBoth("Goop AddCell refused: unexpected AddGoopedPosition arguments"
                            + " fraction=" + __1 + " suppress=" + __2
                            + " source=" + __3 + " frame=" + __4
                            + " (n=" + plugin.goopState.goopCellAddArgs + ")");
                    return;
                }
                if (fromAddPoints && !(__1 >= 0f && __1 <= 1f))
                {
                    plugin.goopState.goopCellAddArgs++;
                    return;
                }
                // GoopAddChanged already dropped no-ops. Each real burn reset moves
                // the fade deadline, including the last write inside the cooldown.
                if (!burnRefresh && !observation.ownershipChanged && observation.refreshed != null
                    && plugin.ShouldThrottleGoopCellRefresh(__instance, __0)) return;
                GoopRecordCell(plugin, __instance, GoopWire.OpAddCell, __0.x, __0.y, __1, burnRefresh);
            }
            finally
            {
                plugin.goopState.Capture.ExitPosition();
                // A cooldown or rejected publication must not hide the write.
                // A successful GoopAppend already advanced the revision.
                if (changedAtId != 0 && changedAtId == plugin.goopState.nextGoopOpId)
                    plugin.NoteGoopUnjournaledMutation(__instance);
            }
        }

        private static bool GoopAddChanged(ref GoopAddObservation observation)
        {
            if (observation.created || observation.ownershipChanged || !GoopAddObservationHook.installed) return true;
            if (observation.refreshed == null) return false;
            GoopNativeAddRefresh after;
            return !observation.hasBefore || !GoopReadAddRefresh(observation.refreshed, out after)
                || !observation.before.SameAs(ref after);
        }

        private static class GoopAddPositionScope
        {
            public static bool Prefix(DeadlyDeadlyGoopManager __instance, IntVector2 __0, out GoopAddObservation __state)
            {
                return GoopAddPositionPrefix(__instance, __0, out __state);
            }

            public static void Postfix(DeadlyDeadlyGoopManager __instance, IntVector2 __0, float __1,
                bool __2, int __3, int __4, ref GoopAddObservation __state)
            {
                GoopAddObservation previous = __state;
                __state.entered = false;
                GoopAddPositionPostfix(__instance, __0, __1, __2, __3, __4, previous);
            }

            public static Exception Finalizer(GoopAddObservation __state, Exception __exception)
            {
                EtgMultiplayerPlugin plugin = Instance;
                if (plugin != null && __state.entered && plugin.goopState.Capture.AddPositionDepth > 0)
                {
                    plugin.goopState.Capture.RestoreObservation(__state);
                    plugin.goopState.Capture.ExitPosition();
                }
                return __exception;
            }
        }

        // ② RemoveGoopedPosition: decay/expiry (LateUpdate removes through the List overload, which
        // loops this single-cell one), plus everything else that clears cells.  The pre-state decides
        // between "the host really dropped a cell" and "a parent entry this op family already covers".
        public static void GoopRemovePositionPrefix(DeadlyDeadlyGoopManager __instance, IntVector2 __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            plugin.goopState.Capture.ClearCellRemoval();
            if (!GoopCellCaptureGate(plugin)) return;
            plugin.goopNativeCellRemoves++;
            if (plugin.goopState.Capture.AddPositionDepth > 0)
            {
                // The parent add publishes for the incoming manager, not the
                // displaced owner. Invalidate the latter even if no op follows.
                plugin.NoteGoopCutManagerMutation(__instance);
                plugin.goopState.goopCellRmReadd++;
                return;
            }
            if (plugin.goopState.Capture.PrimitiveDepth > 0)
            {
                plugin.goopState.goopCellRmOp4++;
                bool primitiveExists, primitiveOnFire;
                if (!plugin.goopState.Capture.PrimitiveChanged && (!plugin.GoopNativeCellState(__instance, __0,
                    out primitiveExists, out primitiveOnFire) || primitiveExists)) plugin.goopState.Capture.NotePrimitiveChange();
                return;
            }
            if (plugin.goopState.Capture.ForceClearDepth > 0)
            {
                plugin.goopState.goopCellRmForceClear++;
                if (!plugin.goopState.Capture.ForceClearPublishable)
                {
                    bool fcExists, fcOnFire;
                    if (!plugin.GoopNativeCellState(__instance, __0, out fcExists, out fcOnFire) || fcExists)
                        plugin.goopState.Capture.PublishForceClear();
                }
                return;
            }
            bool exists, onFire;
            if (!plugin.GoopNativeCellState(__instance, __0, out exists, out onFire))
            {
                // The native map could not be read (adapter unsupported), so the removal cannot be
                // attributed; it is still authoritative terrain news, published and counted here.
                plugin.goopState.goopCellRmOther++;
                plugin.goopState.Capture.PublishCellRemoval();
                return;
            }
            if (!exists) { plugin.goopState.goopCellRmAbsent++; return; }
            plugin.goopState.Capture.PublishCellRemoval();
        }

        public static void GoopRemovePositionPostfix(DeadlyDeadlyGoopManager __instance, IntVector2 __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            plugin.TrackFriendlyGoopCellRemove(__instance, __0);
            // LateUpdate can erase the native cell between two drains. Only an
            // authoritative removal retires its pending burn (including force-clear).
            if (plugin.goopState.applyingNetworkGoop && plugin.goopState.goopCellBurns.Count != 0)
                GoopTransformTiming.RetireBurn(plugin, __instance, __0);
            if (plugin.goopState.goopTransformOwners.Count != 0 && !plugin.GoopNativeCellExists(__instance, __0))
                plugin.goopState.goopTransformOwners.Remove(__0);
            if (!plugin.goopState.Capture.RemoveCellPublishable) return;
            plugin.goopState.Capture.ClearCellRemoval();
            // A removal burst the journal cannot carry is the case the proactive snapshot offer exists
            // for (TickGoop); counted here so the run table can name the exclusion instead of it
            // looking like a missing publish.
            if (plugin.goopState.goopJournal.Count >= GoopJournalCapacity + GoopJournalPruneSlack)
                plugin.goopState.goopCellRmBulkSnapshot++;
            GoopRecordCell(plugin, __instance, GoopWire.OpRemoveCell, __0.x, __0.y, 0f);
        }

        // ③ ForceClearGoopsInCell: a static entry that walks every manager and removes the cells its
        // argument maps to (the shipping IL; the old adapter comment said "effect only" and is fixed
        // with this ticket).  One native call is one op: replaying the same call reproduces the set.
        public static void GoopForceClearPrefix(IntVector2 __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            bool allowed = plugin.goopState.Capture.EnterForceClear(plugin);
            if (allowed) plugin.goopNativeCellForceClears++;
        }

        public static void GoopForceClearPostfix(IntVector2 __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            try
            {
                if (!plugin.goopState.Capture.ForceClearPublishable) return;
                plugin.goopState.Capture.ConsumeForceClear();
                GoopRecordCell(plugin, null, GoopWire.OpForceClearCell, __0.x, __0.y, 0f);
            }
            finally
            {
                plugin.goopState.Capture.ExitForceClear();
            }
        }

        private static class GoopForceClearScope
        {
            public static void Prefix(IntVector2 __0, out int? __state)
            {
                EtgMultiplayerPlugin plugin = Instance;
                __state = plugin == null ? (int?)null : plugin.goopState.Capture.ForceClearDepth;
                GoopForceClearPrefix(__0);
            }

            public static void Postfix(IntVector2 __0)
            {
                EtgMultiplayerPlugin.GoopForceClearPostfix(__0);
            }

            public static Exception Finalizer(int? __state, Exception __exception)
            {
                EtgMultiplayerPlugin plugin = Instance;
                if (plugin != null && __state.HasValue)
                {
                    plugin.goopState.Capture.UnwindForceClear(__state.Value);
                }
                return __exception;
            }
        }

        // ① IgniteCell: the per-cell entry (LateUpdate spread/self ignition and the re-add of a
        // burning cell).  Only a real transition is published: a cell that is absent was not lit,
        // and a cell already burning does not change.  The pre-state is read before the body runs;
        // the postfix publishes if this call decided to.
        public static void GoopIgniteCellPrefix(DeadlyDeadlyGoopManager __instance, IntVector2 __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            plugin.goopState.goopIgniteCellPublishable = false;
            if (!GoopCellCaptureGate(plugin)) return;
            plugin.goopNativeCellIgnites++;
            if (plugin.goopState.Capture.PrimitiveDepth > 0) { plugin.goopState.goopCellNestedPrim++; return; }
            if (plugin.goopState.Capture.TransformDepth > 0) { plugin.goopState.goopCellNestedTransform++; return; }
            if (plugin.goopState.Capture.AddPositionDepth > 0) { plugin.goopState.goopCellNestedAddPos++; return; }
            if (plugin.goopState.Capture.AddPointsDepth > 0) { plugin.goopState.goopCellNestedAddPos++; return; }
            GoopDefinition definition = __instance == null ? null : __instance.goopDefinition;
            if (definition != null && !definition.CanBeIgnited) return;
            bool exists, onFire;
            if (plugin.GoopNativeCellState(__instance, __0, out exists, out onFire))
            {
                if (!exists) return;
                if (onFire) { plugin.goopState.goopCellDedupe++; return; }
            }
            plugin.goopState.goopIgniteCellPublishable = true;
        }

        // #254 PREREG §7: the positive control is injected on the host, gated by an env var read once
        // at class load.  Unset means this method is never entered and the run is byte-for-byte the
        // shipped behaviour (the negative control).
        //
        // R1 correction (plan §10.4): a floor's first rooms can have no manager that owns a single goop
        // cell, so an attempt that injected nothing must NOT end the sampling.  Only the successful
        // branch sets `goopCellSelfTestDone`; a failed attempt retries every
        // `GoopCellSelfTestRetryTicks` frames.
        //
        // R2 (PREREG v1.5): that retry is bounded per floor.  The first attempt of each floor logs
        // `:injRetry`, every 100th attempt logs `:injRetry100`, and when the floor's budget is spent
        // the floor stops with one `:injRetryCap` line; the next floor starts a fresh budget.  The
        // log cannot be flooded by a cell-less stretch and the sampling cannot spin for a whole run.
        private void MaybeRunGoopCellCaptureSelfTest()
        {
            if (!GoopCellSelfTestEnabled || goopState.goopCellSelfTestDone) return;
            if (!hosting || !sessionStarted || hostFloorCounter <= 0) return;
            if (GameManager.Instance == null || GameManager.Instance.IsLoadingLevel) return;
            if (goopState.goopCellSelfTestFloor != hostFloorCounter)
            {
                goopState.goopCellSelfTestFloor = hostFloorCounter;
                goopState.goopCellSelfTestFloorAttempts = 0;
                goopState.goopCellSelfTestRetryAt = 0u;
            }
            if (goopState.goopCellSelfTestFloorAttempts >= GoopCellSelfTestAttemptCap) return;
            if (goopState.Capture.SelfTestFrame < goopState.goopCellSelfTestRetryAt) return;
            goopState.goopCellSelfTestFloorAttempts++;
            goopState.goopCellSelfTestAttempts++;
            if (goopState.goopCellSelfTestFloorAttempts == 1)
            {
                LogBoth("Goop capture selftest :injRetry floor=" + hostFloorCounter
                    + " attempt=1 injected nothing (no goop manager with cells yet); retrying every "
                    + GoopCellSelfTestRetryTicks + " ticks, cap " + GoopCellSelfTestAttemptCap
                    + " attempts on this floor");
            }
            else if (goopState.goopCellSelfTestFloorAttempts % 100 == 0)
            {
                LogBoth("Goop capture selftest :injRetry100 floor=" + hostFloorCounter
                    + " attempts=" + goopState.goopCellSelfTestFloorAttempts);
            }
            bool injected = RunGoopCellCaptureSelfTest();
            if (injected)
            {
                goopState.goopCellSelfTestDone = true;
                return;
            }
            goopState.goopCellSelfTestRetryAt = goopState.Capture.SelfTestFrame + GoopCellSelfTestRetryTicks;
            if (goopState.goopCellSelfTestFloorAttempts >= GoopCellSelfTestAttemptCap)
            {
                LogBoth("Goop capture selftest :injRetryCap floor=" + hostFloorCounter
                    + " attempts=" + goopState.goopCellSelfTestFloorAttempts
                    + " injected nothing; stopping on this floor");
            }
        }

        // Per-attempt detail is only worth a line on the same cadence as the retry counters; without
        // this a cell-less stretch produced one "injected=0" line per attempt (462 measured).
        private bool SelfTestAttemptShouldLog()
        {
            return goopState.goopCellSelfTestFloorAttempts == 1 || goopState.goopCellSelfTestFloorAttempts % 100 == 0;
        }
    }
}
