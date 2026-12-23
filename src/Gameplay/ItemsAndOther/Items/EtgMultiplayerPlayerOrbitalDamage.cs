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
        private const int BlueGuonStonePickupId = 270;
        private const byte EnemyHitNativeBlueGuon = 0x34;

        private void InstallBlueGuonOrbitalHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(PlayerOrbital), "HandleRigidbodyCollision"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BlueGuonOrbitalTranspiler"));
        }

        public static IEnumerable<CodeInstruction> BlueGuonOrbitalTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo query = AccessTools.Method(typeof(RoomHandler), "ApplyActionToNearbyEnemies",
                new[] { typeof(Vector2), typeof(float), typeof(Action<AIActor, float>) });
            MethodInfo replacement = AccessTools.Method(typeof(EtgMultiplayerPlugin), "BlueGuonOrbitalRoomAction");
            foreach (CodeInstruction instruction in instructions)
            {
                if (!instruction.Calls(query))
                {
                    yield return instruction;
                    continue;
                }
                CodeInstruction orbital = new CodeInstruction(OpCodes.Ldarg_0);
                orbital.labels.AddRange(instruction.labels);
                orbital.blocks.AddRange(instruction.blocks);
                yield return orbital;
                yield return new CodeInstruction(OpCodes.Call, replacement);
            }
        }

        private readonly List<AIActor> scratchBlueGuonTargets = new List<AIActor>();

        private static void BlueGuonOrbitalRoomAction(RoomHandler room, Vector2 position, float radius,
            Action<AIActor, float> action, PlayerOrbital orbital)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || (!plugin.hosting && !plugin.IsClient)
                || orbital.SourceItem == null || orbital.SourceItem.PickupObjectId != BlueGuonStonePickupId
                || orbital.Owner != GameManager.Instance.PrimaryPlayer)
            {
                room.ApplyActionToNearbyEnemies(position, radius, action);
                return;
            }

            if (plugin.IsClient)
            {
                plugin.scratchBlueGuonTargets.Clear();
                List<AIActor> targets = plugin.PlayerReplicaRoomTargets(room, plugin.scratchBlueGuonTargets);
                float squaredRadius = radius * radius;
                foreach (AIActor actor in targets)
                {
                    if (!actor || !actor.healthHaver) continue;
                    Vector2 offset = actor.CenterPosition - position;
                    if (offset.sqrMagnitude >= squaredRadius) continue;
                    int id;
                    EnemyState enemy;
                    if (plugin.TryFindEnemy(actor.healthHaver, out id, out enemy))
                    {
                        int before = plugin.pendingEnemyHits.Count;
                        plugin.QueueEnemyHit(id, enemy, orbital.DamageToEnemiesOnShot, Vector2.zero, CoreDamageTypes.None,
                            DamageCategory.Normal, false, null, false, EnemyHitNativeBlueGuon);
                        if (plugin.pendingEnemyHits.Count == before) continue;
                    }
                }
                return;
            }
            int previous = plugin.applyingHitSlot;
            plugin.combatHitScope.BeginHit(0);
            try { room.ApplyActionToNearbyEnemies(position, radius, action); }
            finally { plugin.combatHitScope.RestoreHit(previous); }
        }
    }
}
