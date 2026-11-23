using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using HarmonyLib;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private readonly List<AIActor> companionTargets = new List<AIActor>();

        public static IEnumerable<CodeInstruction> CompanionTargetsTranspiler(IEnumerable<CodeInstruction> instructions)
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
                    AccessTools.Method(typeof(EtgMultiplayerPlugin), "CompanionRoomTargets"));
            }
        }

        private static List<AIActor> CompanionRoomTargets(RoomHandler room, RoomHandler.ActiveEnemyType type, AIActor companion)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.IsClient || companion == null
                || companion.CompanionOwner == null || companion.CompanionOwner != GameManager.Instance.PrimaryPlayer)
                return room.GetActiveEnemies(type);
            return plugin.PlayerReplicaRoomTargets(room, plugin.companionTargets);
        }
    }
}
