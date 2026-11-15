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
        private const byte EnemyHitNativePlayerLifeOrbBurst = 0x10;

        private void InstallPlayerLifeOrbBurstHooks(Harmony harmony)
        {
            HarmonyMethod transpiler = new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PlayerLifeOrbBurstTranspiler");
            harmony.Patch(AccessTools.Method(typeof(LifeOrbGunModifier), "HandleReloadPressed"), transpiler: transpiler);
            harmony.Patch(AccessTools.Method(typeof(LifeOrbGunModifier), "ProcessEnemy"), transpiler: transpiler);
        }

        public static IEnumerable<CodeInstruction> PlayerLifeOrbBurstTranspiler(
            IEnumerable<CodeInstruction> original, MethodBase __originalMethod)
        {
            bool reload = __originalMethod.Name == "HandleReloadPressed";
            MethodInfo target = reload
                ? AccessTools.Method(typeof(RoomHandler), "ApplyActionToNearbyEnemies",
                    new Type[] { typeof(Vector2), typeof(float), typeof(Action<AIActor, float>) })
                : AccessTools.Method(typeof(HealthHaver), "ApplyDamage", new Type[] {
                    typeof(float), typeof(Vector2), typeof(string), typeof(CoreDamageTypes),
                    typeof(DamageCategory), typeof(bool), typeof(PixelCollider), typeof(bool) });
            MethodInfo replacement = AccessTools.Method(typeof(EtgMultiplayerPlugin),
                reload ? "PlayerLifeOrbBurstEnemyAction" : "ApplyPlayerLifeOrbBurstDamage");
            FieldInfo lastOwner = AccessTools.Field(typeof(LifeOrbGunModifier), "m_lastOwner");
            foreach (CodeInstruction instruction in original)
            {
                if (!instruction.Calls(target))
                {
                    yield return instruction;
                    continue;
                }
                CodeInstruction owner = new CodeInstruction(reload ? OpCodes.Ldarg_1 : OpCodes.Ldarg_0);
                owner.labels.AddRange(instruction.labels);
                owner.blocks.AddRange(instruction.blocks);
                yield return owner;
                if (!reload) yield return new CodeInstruction(OpCodes.Ldfld, lastOwner);
                yield return new CodeInstruction(OpCodes.Call, replacement);
            }
        }

        public static void PlayerLifeOrbBurstEnemyAction(RoomHandler room, Vector2 position, float radius,
            Action<AIActor, float> action, PlayerController owner)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.IsClient || owner == null
                || owner != GameManager.Instance.PrimaryPlayer)
            {
                room.ApplyActionToNearbyEnemies(position, radius, action);
                return;
            }

            DungeonData dungeon = GameManager.Instance.Dungeon.data;
            float squaredRadius = radius * radius;
            foreach (EnemyState state in plugin.enemyStates.Values)
            {
                AIActor actor = state.actor;
                if (state.floor != plugin.myFloor || actor == null || !IsNetworkEnemyReplica(actor)) continue;
                Vector2 center = actor.CenterPosition;
                IntVector2 cell = new IntVector2(Mathf.FloorToInt(center.x), Mathf.FloorToInt(center.y));
                if (!dungeon.CheckInBoundsAndValid(cell) || dungeon.GetAbsoluteRoomFromPosition(cell) != room) continue;
                Vector2 offset = center - position;
                if (radius < 0f || offset.sqrMagnitude < squaredRadius)
                    action(actor, offset.magnitude);
            }
        }

        public static void ApplyPlayerLifeOrbBurstDamage(HealthHaver health, float damage, Vector2 direction,
            string sourceName, CoreDamageTypes damageTypes, DamageCategory damageCategory,
            bool ignoreInvulnerabilityFrames, PixelCollider hitPixelCollider, bool ignoreDamageCaps,
            PlayerController owner)
        {
            EtgMultiplayerPlugin plugin = Instance;
            object observation = null;
            if (plugin != null && plugin.IsClient && plugin.sessionStarted && owner != null
                && owner == GameManager.Instance.PrimaryPlayer
                && !plugin.BeforeEnemyDamage(health, damage, direction, sourceName, damageTypes, damageCategory,
                    ignoreInvulnerabilityFrames, hitPixelCollider, ignoreDamageCaps,
                    EnemyHitNativePlayerLifeOrbBurst, ref observation)) return;
            health.ApplyDamage(damage, direction, sourceName, damageTypes, damageCategory,
                ignoreInvulnerabilityFrames, hitPixelCollider, ignoreDamageCaps);
        }
    }
}
