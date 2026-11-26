using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private void InstallStunHitHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(Projectile), "HandleDamage"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "StunHitTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(BasicBeamController), "FrameUpdate"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "StunHitTranspiler"));
        }

        public static IEnumerable<CodeInstruction> StunHitTranspiler(
            IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            MethodInfo stun = AccessTools.Method(typeof(BehaviorSpeculator), "Stun", new[] { typeof(float), typeof(bool) });
            bool beam = original.DeclaringType == typeof(BasicBeamController);
            FieldInfo charm = AccessTools.Field(typeof(Projectile), "charmEffect");
            FieldInfo cheese = AccessTools.Field(typeof(Projectile), "cheeseEffect");
            MethodInfo apply = AccessTools.Method(typeof(GameActor), "ApplyEffect");
            List<CodeInstruction> code = new List<CodeInstruction>(instructions);
            for (int i = 0; i < code.Count; ++i)
            {
                CodeInstruction instruction = code[i];
                // HandleDamage: this.<effect>, partial, null, ApplyEffect. Leave the status list and beam alone.
                bool direct = !beam && i >= 3 && instruction.Calls(apply)
                    && code[i - 3].opcode == OpCodes.Ldfld && (Equals(code[i - 3].operand, charm) || Equals(code[i - 3].operand, cheese))
                    && code[i - 2].opcode == OpCodes.Ldc_R4 && code[i - 1].opcode == OpCodes.Ldnull;
                if (!direct && !instruction.Calls(stun))
                {
                    yield return instruction;
                    continue;
                }
                CodeInstruction source = new CodeInstruction(OpCodes.Ldarg_0);
                source.labels.AddRange(instruction.labels);
                source.blocks.AddRange(instruction.blocks);
                yield return source;
                if (direct)
                {
                    yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(EtgMultiplayerPlugin), "ApplyDirectGunStatus"));
                    continue;
                }
                if (beam)
                    yield return new CodeInstruction(OpCodes.Call,
                        AccessTools.PropertyGetter(typeof(BraveBehaviour), "projectile"));
                yield return new CodeInstruction(beam ? OpCodes.Ldc_I4_1 : OpCodes.Ldc_I4_0);
                yield return new CodeInstruction(OpCodes.Call,
                    AccessTools.Method(typeof(EtgMultiplayerPlugin), "CaptureStunHit"));
            }
        }

        public static void CaptureStunHit(BehaviorSpeculator target, float duration, bool createVFX,
            Projectile source, bool allowAfterLethal)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || plugin.devolverScope == null
                || plugin.devolverScope.projectile != source)
            {
                if (plugin != null && plugin.hosting && plugin.sessionStarted
                    && source.Owner == GameManager.Instance.PrimaryPlayer)
                    plugin.ApplyStunHit(target, duration, createVFX, 0);
                else target.Stun(duration, createVFX);
                return;
            }
            AIActor actor = target.aiActor;
            int id;
            EnemyState enemy;
            if (actor == null || !plugin.TryFindEnemy(actor.healthHaver, out id, out enemy)
                || enemy.floor != plugin.myFloor)
            {
                target.Stun(duration, createVFX);
                return;
            }
            DevolverHit hit = null;
            for (int index = plugin.devolverScope.hits.Count - 1; index >= 0; index--)
                if (plugin.devolverScope.hits[index].id == id)
                {
                    hit = plugin.devolverScope.hits[index];
                    break;
                }
            if (hit == null)
            {
                int before = plugin.devolverScope.hits.Count;
                plugin.QueueEnemyHit(id, enemy, 0f, Vector2.zero, CoreDamageTypes.None,
                    DamageCategory.Normal, false, null, false, EnemyHitFreeze);
                if (plugin.devolverScope.hits.Count == before) return;
                hit = plugin.devolverScope.hits[before];
            }
            if (hit.effects == null)
            {
                hit.effects = new List<FreezeHitAction>();
                if (hit.targets != null)
                {
                    foreach (Guid targetGuid in hit.targets) hit.effects.Add(new FreezeHitAction { target = targetGuid });
                    hit.targets = null;
                }
            }
            hit.effects.Add(new FreezeHitAction { kind = 3, stunDuration = duration,
                stunFlags = (byte)((createVFX ? 1 : 0) | (allowAfterLethal ? 2 : 0)) });
        }

        private void ApplyStunHit(BehaviorSpeculator target, float duration, bool createVFX, int slot)
        {
            int previous = applyingEffectAttributionSlot;
            applyingEffectAttributionSlot = slot;
            try { target.Stun(duration, createVFX); }
            finally { applyingEffectAttributionSlot = previous; }
        }
    }
}
