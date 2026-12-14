using System;
using EtgMultiplayer;
#if !ETGM_DIFFICULTY_OFFLINE_TEST
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
#endif

namespace EtgMultiplayerMod
{
    public static class DifficultyScalingPolicy
    {
        public static float ComputeScaledHealthMaximum(float baseMaxHealth, float levelHealthMultiplier,
            float playerScale, bool isBoss, bool isJammed, bool isSimpleHealth, RunDifficultyRules rules)
        {
            if (isSimpleHealth || baseMaxHealth <= 0f) return baseMaxHealth;
            float scaled = baseMaxHealth * levelHealthMultiplier * playerScale;
            if (!isJammed) scaled *= (isBoss ? rules.BossHpBps : rules.MobHpBps) / 10000f;
            return scaled;
        }

        public static float ComputeScaledBossDpsCap(float levelBossDpsCap, float existingBossDpsCap,
            int playerCount, RunDifficultyRules rules)
        {
            if (existingBossDpsCap <= 0f || levelBossDpsCap <= 0f) return existingBossDpsCap;
            return levelBossDpsCap * RunDifficultyRules.GetBossDpsCapScale(playerCount,
                rules.HasFlag(RunDifficultyRules.FlagScaleByPlayers));
        }

        public static float ComputeMobMoveSpeedScale(bool isBoss, bool isJammed, RunDifficultyRules rules)
        {
            return isBoss || isJammed ? 1f : rules.MobMoveBps / 10000f;
        }

        public static float ComputeMobAttackRateScale(bool isBoss, bool isJammed, RunDifficultyRules rules)
        {
            return isBoss || isJammed ? 1f : rules.MobAttackRateBps / 10000f;
        }

        public static float ComputeEffectiveJamChance(float baseChance, bool isBoss, bool eligibleForBossJam,
            RunDifficultyRules rules)
        {
            float chance = Math.Min(1f, Math.Max(0f, baseChance));
            if (!isBoss) chance += rules.MobJamPp / 100f;
            else if (eligibleForBossJam && AllowsBossJamExtras(rules))
            {
                if (ShouldForceJamBoss(eligibleForBossJam, rules)) return 1f;
                chance += rules.BossJamPp / 100f;
            }
            return Math.Min(1f, Math.Max(0f, chance));
        }

        public static bool AllowsBossJamExtras(RunDifficultyRules rules)
        {
            return !rules.HasFlag(RunDifficultyRules.FlagTurbo) && rules.ChallengeMode == 0;
        }

        public static bool ShouldForceJamBoss(bool eligibleForBossJam, RunDifficultyRules rules)
        {
            return eligibleForBossJam && AllowsBossJamExtras(rules)
                && (rules.HasFlag(RunDifficultyRules.FlagForceJamEligibleBoss)
                || rules.BossJamPp >= 100);
        }
    }
}

#if !ETGM_DIFFICULTY_OFFLINE_TEST
namespace EtgMultiplayer
{
    using EtgMultiplayerMod;

    public partial class EtgMultiplayerPlugin
    {
        internal void RegisterDifficultyScalingPatches(Harmony h)
        {
            h.Patch(AccessTools.Method(typeof(AIActor), "Awake", Type.EmptyTypes),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "DifficultyLevelTranspiler"));
            h.Patch(AccessTools.Method(typeof(AIActor), "BecomeBlackPhantom", Type.EmptyTypes),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "DifficultyBeforeJam"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "DifficultyLevelTranspiler"));
            // JammedUnbecomePostfix restores the normal modifiers before publishing the new max.
            h.Patch(AccessTools.Method(typeof(AIActor), "Start", Type.EmptyTypes),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "DifficultyActorStarted"));
            h.Patch(AccessTools.Method(typeof(AIActor), "OnDestroy", Type.EmptyTypes),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "DifficultyActorDestroyed"));
            h.Patch(AccessTools.Method(typeof(HealthHaver), "Start", Type.EmptyTypes),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "DifficultyBossCapPostfix"));
            h.Patch(AccessTools.Method(typeof(BasicAttackBehavior), "Upkeep", Type.EmptyTypes),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "DifficultyLeafCooldownPrefix"));
            h.Patch(AccessTools.Method(typeof(ModifySpeedBehavior), "Update", Type.EmptyTypes),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "DifficultyDynamicSpeedPostfix"));
        }

        // Replace just the two reads, not the getter also used by breakables and mirror images.
        private static IEnumerable<CodeInstruction> DifficultyLevelTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo getter = AccessTools.PropertyGetter(typeof(AIActor), "BaseLevelHealthModifier");
            MethodInfo replacement = AccessTools.Method(typeof(EtgMultiplayerPlugin), "DifficultyLevelHealthModifier");
            foreach (CodeInstruction instruction in instructions)
            {
                if (instruction.opcode == OpCodes.Call && getter.Equals(instruction.operand))
                {
                    instruction.opcode = OpCodes.Ldarg_0;
                    instruction.operand = null;
                    yield return instruction;
                    yield return new CodeInstruction(OpCodes.Call, replacement);
                }
                else yield return instruction;
            }
        }

        private static float DifficultyLevelHealthModifier(AIActor actor)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || actor.CompanionOwner != null || !actor.IsNormalEnemy)
                return AIActor.BaseLevelHealthModifier;
            GameLevelDefinition level = GameManager.Instance.GetLastLoadedLevelDefinition();
            RunDifficultyRules rules = plugin.GetActiveFloorDifficultyRules();
            float players = RunDifficultyRules.GetPlayerHealthScale(plugin.GetActiveFloorPlayerCount(),
                rules.HasFlag(RunDifficultyRules.FlagScaleByPlayers));
            return (level == null ? 1f : level.enemyHealthMultiplier) * players;
        }

        private static void DifficultyBossCapPostfix(HealthHaver __instance, ref float ___m_bossDpsCap)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !__instance.IsBoss || __instance.IsSubboss
                || ___m_bossDpsCap <= 0f) return;
            GameLevelDefinition level = GameManager.Instance.GetLastLoadedLevelDefinition();
            if (level != null)
                ___m_bossDpsCap = DifficultyScalingPolicy.ComputeScaledBossDpsCap(level.bossDpsCap,
                    ___m_bossDpsCap, plugin.GetActiveFloorPlayerCount(), plugin.GetActiveFloorDifficultyRules());
        }

        // Native jam caps lose information. Keep the pre-jam maximum even for a spawn-time roll
        // (Become runs inside Start), not just the factor to divide out on a later conversion.
        private sealed class DifficultyActorState
        {
            internal bool started, jammed;
            internal float beforeJam, baseMove;
            internal float cooldownBeforeJam = 1f;
            internal float hp = 1f, move = 1f, rate = 1f;
        }

        private readonly Dictionary<AIActor, DifficultyActorState> difficultyActors =
            new Dictionary<AIActor, DifficultyActorState>();

        private static DifficultyActorState DifficultyStateFor(AIActor actor)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.hosting || actor.CompanionOwner != null
                || !actor.IsNormalEnemy || actor.healthHaver == null || actor.healthHaver.IsSubboss) return null;
            DifficultyActorState state;
            if (!plugin.difficultyActors.TryGetValue(actor, out state))
            {
                state = new DifficultyActorState();
                plugin.difficultyActors.Add(actor, state);
            }
            return state;
        }

        private static void DifficultyActorStarted(AIActor __instance)
        {
            DifficultyActorState state = DifficultyStateFor(__instance);
            if (state == null || state.started) return;
            state.started = true;
            state.jammed = __instance.IsBlackPhantom;
            if (!state.jammed) Instance.ApplyNormalDifficulty(__instance, state);
        }

        private void ApplyNormalDifficulty(AIActor actor, DifficultyActorState state)
        {
            HealthHaver health = actor.healthHaver;
            RunDifficultyRules rules = GetActiveFloorDifficultyRules();
            // Awake has already applied the floor and player coefficients. In this build the
            // UsesSimpleHealth exception is named healthIsNumberOfHits.
            bool boss = IsDifficultyBossActor(actor);
            float maximum = health.GetMaxHealth();
            // DisplaceBehavior.SpawnImage copies the already scaled host maximum.
            float target = actor.GetComponent<DisplacedImageController>() != null ? maximum
                : DifficultyScalingPolicy.ComputeScaledHealthMaximum(maximum, 1f, 1f,
                    boss, false, health.healthIsNumberOfHits, rules);
            state.hp = maximum > 0f ? target / maximum : 1f;
            if (target != maximum) health.SetHealthMaximum(target, null, true);
            state.move = DifficultyScalingPolicy.ComputeMobMoveSpeedScale(boss, false, rules);
            state.rate = DifficultyScalingPolicy.ComputeMobAttackRateScale(boss, false, rules);
            state.baseMove = actor.MovementSpeed;
            actor.MovementSpeed = state.baseMove * state.move;
        }

        private static void DifficultyDynamicSpeedPostfix(AIActor ___m_aiActor, bool __runOriginal)
        {
            EtgMultiplayerPlugin plugin = Instance;
            AIActor actor = ___m_aiActor;
            // Update only writes speed with a target; native code handles jammed speed itself.
            if (!__runOriginal || plugin == null || !plugin.sessionStarted || !plugin.hosting
                || actor == null || actor.IsBlackPhantom || !actor.TargetRigidbody) return;
            DifficultyActorState state;
            if (!plugin.difficultyActors.TryGetValue(actor, out state) || !state.started || state.jammed) return;
            state.baseMove = actor.MovementSpeed;
            actor.MovementSpeed = state.baseMove * state.move * plugin.GetActiveEliteMoveSpeedMultiplier(actor);
        }

        private static void DifficultyBeforeJam(AIActor __instance)
        {
            if (__instance.IsBlackPhantom) return;
            DifficultyActorState state = DifficultyStateFor(__instance);
            if (state == null || state.jammed) return;
            state.jammed = true;
            Instance.ReleaseDifficultyBoss(__instance);
            HealthHaver health = __instance.healthHaver;
            state.beforeJam = health.GetMaxHealth() / state.hp;
            if (state.hp != 1f) health.SetHealthMaximum(state.beforeJam, null, true);
            // The Swift factor was removed first. Preserve unrelated native speed changes.
            __instance.MovementSpeed = Mathf.Approximately(__instance.MovementSpeed, state.baseMove * state.move)
                ? state.baseMove : __instance.MovementSpeed / state.move;
            if (__instance.behaviorSpeculator != null)
                state.cooldownBeforeJam = __instance.behaviorSpeculator.CooldownScale;
            state.hp = state.move = state.rate = 1f;
            Instance.ApplyJammedRulesToActor(__instance);
        }

        private void RestoreDifficultyAfterJam(AIActor actor)
        {
            DifficultyActorState state;
            if (actor.IsBlackPhantom || !difficultyActors.TryGetValue(actor, out state) || !state.jammed) return;
            state.jammed = false;
            RestoreOverwrittenJamCooldown(actor, state.cooldownBeforeJam);
            if (state.beforeJam > 0f) actor.healthHaver.SetHealthMaximum(state.beforeJam, null, true);
            if (state.started) ApplyNormalDifficulty(actor, state);
        }

        // DecrementTimer subtracts delta * CooldownScale next. Add only the rate difference
        // to the leaf, never touching freeze/turbo, damage-reset timers or shared cooldowns.
        private static void DifficultyLeafCooldownPrefix(BasicAttackBehavior __instance, AIActor ___m_aiActor,
            float ___m_deltaTime, ref float ___m_cooldownTimer)
        {
            // TimedAttackBehavior calls both base.Upkeep() and its child's Upkeep().
            if (__instance is TimedAttackBehavior || ___m_cooldownTimer <= 0f || ___m_aiActor == null
                || ___m_aiActor.IsBlackPhantom || Instance == null) return;
            DifficultyActorState state;
            if (Instance.difficultyActors.TryGetValue(___m_aiActor, out state) && state.rate != 1f)
                ___m_cooldownTimer -= ___m_deltaTime * ___m_aiActor.behaviorSpeculator.CooldownScale * (state.rate - 1f);
        }

        private static void DifficultyActorDestroyed(AIActor __instance)
        {
            if (Instance == null) return;
            Instance.ReleaseDifficultyBoss(__instance);
            Instance.difficultyActors.Remove(__instance);
        }

        private bool EligibleForDifficultyBossJam(AIActor actor, RunDifficultyRules rules)
        {
            // Spawned copies can retain a host GUID. Keep their native Prevent/host rules intact.
            return DifficultyScalingPolicy.AllowsBossJamExtras(rules)
                && actor.GetComponent<MirrorImageController>() == null
                && actor.GetComponent<DisplacedImageController>() == null
                && actor.GetComponent<BashelliskBodyPickupController>() == null
                && DifficultyBossRegistry.IsBossExtraJamAllowed(DifficultyBossEncounter(actor));
        }
    }
}
#endif
