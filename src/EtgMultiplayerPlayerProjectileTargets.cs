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
        private readonly List<AIActor> playerProjectileTargets = new List<AIActor>();

        private void InstallPlayerProjectileTargetHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(HomingModifier), "ModifyVelocity"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PlayerProjectileTargetsTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(CerebralBoreProjectile), "AcquireTarget"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PlayerProjectileTargetsTranspiler"));
        }

        public static IEnumerable<CodeInstruction> PlayerProjectileTargetsTranspiler(IEnumerable<CodeInstruction> original,
            MethodBase __originalMethod)
        {
            MethodInfo query = AccessTools.Method(typeof(RoomHandler), "GetActiveEnemies",
                new Type[] { typeof(RoomHandler.ActiveEnemyType) });
            FieldInfo projectile = AccessTools.Field(typeof(HomingModifier), "m_projectile");
            MethodInfo replacement = AccessTools.Method(typeof(EtgMultiplayerPlugin), "PlayerProjectileRoomTargets");
            foreach (CodeInstruction instruction in original)
            {
                if (!instruction.Calls(query))
                {
                    yield return instruction;
                    continue;
                }
                CodeInstruction owner = new CodeInstruction(OpCodes.Ldarg_0);
                owner.labels.AddRange(instruction.labels);
                owner.blocks.AddRange(instruction.blocks);
                yield return owner;
                if (__originalMethod.DeclaringType == typeof(HomingModifier))
                    yield return new CodeInstruction(OpCodes.Ldfld, projectile);
                yield return new CodeInstruction(OpCodes.Call, replacement);
            }
        }

        public static List<AIActor> PlayerProjectileRoomTargets(RoomHandler room,
            RoomHandler.ActiveEnemyType type, Projectile projectile)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.IsClient
                || !(projectile.Owner is PlayerController)
                || projectile.Owner != GameManager.Instance.PrimaryPlayer)
                return room.GetActiveEnemies(type);

            List<AIActor> targets = plugin.playerProjectileTargets;
            targets.Clear();
            DungeonData dungeon = GameManager.Instance.Dungeon.data;
            foreach (EnemyState state in plugin.enemyStates.Values)
            {
                AIActor actor = state.actor;
                if (state.floor != plugin.myFloor || actor == null || !IsNetworkEnemyReplica(actor)) continue;
                Vector2 position = actor.CenterPosition;
                IntVector2 cell = new IntVector2(Mathf.FloorToInt(position.x), Mathf.FloorToInt(position.y));
                if (dungeon.CheckInBoundsAndValid(cell) && dungeon.GetAbsoluteRoomFromPosition(cell) == room)
                    targets.Add(actor);
            }
            return targets;
        }
    }
}
