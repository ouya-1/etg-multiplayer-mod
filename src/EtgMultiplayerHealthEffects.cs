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
        // null = no status scope. Empty = observed status with no known owner:
        // do not fall through to a current slot, nested hit or environment cause.
        private Guid? statusDamageParticipant;
        private readonly Dictionary<RuntimeGameActorEffectData, Guid> healthEffectOwners =
            new Dictionary<RuntimeGameActorEffectData, Guid>();

        private Guid CaptureStatusParticipant(int slot)
        {
            if (slot < 0)
            {
                if (statusDamageParticipant.HasValue) return statusDamageParticipant.Value;
                slot = applyingHitSlot >= 0 ? applyingHitSlot
                    : applyingEffectAttributionSlot >= 0 ? applyingEffectAttributionSlot
                    : applyingEffectSlot >= 0 ? applyingEffectSlot
                    : devolverScope != null ? 0 : -1;
            }
            if (slot < 0 || ParticipantForSlot(slot) == Guid.Empty) return Guid.Empty;
            // Ensure even a status-only hit has a ledger before the seat can turn over.
            return GetRunStats(slot).participantId;
        }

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
                Guid owner = plugin.CaptureStatusParticipant(plugin.applyingHealthHitSlot);
                if (owner != Guid.Empty) plugin.healthEffectOwners.Add(effectData, owner);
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

        private static void HealthEffectTickPrefix(GameActor actor, RuntimeGameActorEffectData effectData, ref Guid? __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            __state = plugin.statusDamageParticipant;
            if (!plugin.hosting || !plugin.sessionStarted || !(actor is AIActor)) return;
            Guid owner;
            plugin.healthEffectOwners.TryGetValue(effectData, out owner);
            plugin.statusDamageParticipant = owner;
        }

        private static void HealthEffectTickFinalizer(Guid? __state)
        {
            if (Instance != null) Instance.statusDamageParticipant = __state;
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
