using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private int applyingHealthHitSlot = -1;
        private int? healthEffectDamageSlot;
        private readonly Dictionary<RuntimeGameActorEffectData, int> healthEffectOwners =
            new Dictionary<RuntimeGameActorEffectData, int>();

        private void InstallHealthEffectHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(GameActor), "ApplyEffect"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "HealthEffectAppliedTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(GameActor), "RemoveEffect", new[] { typeof(int), typeof(bool) }),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "HealthEffectRemovedTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(GameActorHealthEffect), "EffectTick"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "HealthEffectTickPrefix"),
                finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "HealthEffectTickFinalizer"));
            harmony.Patch(AccessTools.Method(typeof(AIActor), "OnDestroy"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "HealthEffectActorDestroyedPrefix"));
        }

        private static IEnumerable<CodeInstruction> HealthEffectAppliedTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo applied = AccessTools.Method(typeof(GameActorEffect), "OnEffectApplied");
            foreach (CodeInstruction instruction in instructions)
            {
                if (instruction.Calls(applied))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "ApplyOwnedHealthEffect");
                }
                yield return instruction;
            }
        }

        private static void ApplyOwnedHealthEffect(GameActorEffect effect, GameActor actor,
            RuntimeGameActorEffectData effectData, float partialAmount)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.hosting && plugin.sessionStarted && actor is AIActor
                && (effect.GetType() == typeof(GameActorHealthEffect) || effect.GetType() == typeof(GameActorFireEffect)))
            {
                int slot = plugin.applyingHealthHitSlot >= 0 ? plugin.applyingHealthHitSlot
                    : plugin.applyingHitSlot >= 0 ? plugin.applyingHitSlot
                    : plugin.applyingEffectAttributionSlot >= 0 ? plugin.applyingEffectAttributionSlot
                    : plugin.applyingEffectSlot >= 0 ? plugin.applyingEffectSlot
                    : plugin.devolverScope != null ? 0 : -1;
                if (slot >= 0) plugin.healthEffectOwners.Add(effectData, slot);
            }
            effect.OnEffectApplied(actor, effectData, partialAmount);
        }

        private static IEnumerable<CodeInstruction> HealthEffectRemovedTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo removed = AccessTools.Method(typeof(GameActorEffect), "OnEffectRemoved");
            foreach (CodeInstruction instruction in instructions)
            {
                if (instruction.Calls(removed))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "RemoveOwnedHealthEffect");
                }
                yield return instruction;
            }
        }

        private static void RemoveOwnedHealthEffect(GameActorEffect effect, GameActor actor,
            RuntimeGameActorEffectData effectData)
        {
            if (Instance != null) Instance.healthEffectOwners.Remove(effectData);
            effect.OnEffectRemoved(actor, effectData);
        }

        private static void HealthEffectTickPrefix(GameActor actor, RuntimeGameActorEffectData effectData, ref int? __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            __state = plugin.healthEffectDamageSlot;
            if (!plugin.hosting || !plugin.sessionStarted || !(actor is AIActor)) return;
            int slot;
            plugin.healthEffectDamageSlot = plugin.healthEffectOwners.TryGetValue(effectData, out slot) ? slot : -1;
        }

        private static void HealthEffectTickFinalizer(int? __state)
        {
            if (Instance != null) Instance.healthEffectDamageSlot = __state;
        }

        private static void HealthEffectActorDestroyedPrefix(AIActor __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.healthEffectOwners.Count == 0) return;
            List<RuntimeGameActorEffectData> remove = new List<RuntimeGameActorEffectData>();
            foreach (RuntimeGameActorEffectData effect in plugin.healthEffectOwners.Keys)
                if (effect.actor == __instance) remove.Add(effect);
            foreach (RuntimeGameActorEffectData effect in remove) plugin.healthEffectOwners.Remove(effect);
        }
    }
}
