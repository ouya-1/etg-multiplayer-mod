using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using HarmonyLib;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static IEnumerable<CodeInstruction> CompanionTargetsTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            return CompanionTargetQuery.Rewrite(instructions);
        }
    }

    internal static class CompanionTargetQuery
    {
        internal static IEnumerable<CodeInstruction> Rewrite(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo query = AccessTools.Method(typeof(RoomHandler), "GetActiveEnemies", new[] { typeof(RoomHandler.ActiveEnemyType) });
            foreach (CodeInstruction instruction in instructions)
            {
                if (!instruction.Calls(query))
                {
                    yield return instruction;
                    continue;
                }
                CodeInstruction source = new CodeInstruction(OpCodes.Ldarg_0);
                source.labels.AddRange(instruction.labels);
                source.blocks.AddRange(instruction.blocks);
                yield return source;
                yield return new CodeInstruction(OpCodes.Ldfld, AccessTools.Field(typeof(BehaviorBase), "m_aiActor"));
                yield return new CodeInstruction(OpCodes.Call,
                    AccessTools.Method(typeof(CompanionTargetQuery), "CompanionRoomTargets"));
            }
        }

        private static List<AIActor> CompanionRoomTargets(RoomHandler room, RoomHandler.ActiveEnemyType type, AIActor companion)
        {
            EtgMultiplayerPlugin plugin = EtgMultiplayerPlugin.Instance;
            if (plugin == null || !plugin.CanQueryCompanionReplicas || companion == null
                || companion.CompanionOwner == null || companion.CompanionOwner != GameManager.Instance.PrimaryPlayer)
                return room.GetActiveEnemies(type);
            return plugin.GetCompanionReplicaTargets(room);
        }
    }
}
