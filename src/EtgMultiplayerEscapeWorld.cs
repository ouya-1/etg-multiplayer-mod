using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static IEnumerable<CodeInstruction> EscapeWorldTranspiler(
            IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
        {
            bool delayed = __originalMethod.DeclaringType.Name.StartsWith("<DelayedRoomReset>");
            FieldInfo room = AccessTools.Field(__originalMethod.DeclaringType, delayed ? "targetRoom" : "roomToReset");
            FieldInfo style = delayed ? null : AccessTools.Field(__originalMethod.DeclaringType, "escapeStyle");
            MethodInfo reset = AccessTools.Method(typeof(RoomHandler), "ResetPredefinedRoomLikeDarkSouls");
            MethodInfo projectiles = AccessTools.PropertyGetter(typeof(StaticReferenceManager), "AllProjectiles");
            List<CodeInstruction> body = new List<CodeInstruction>();
            foreach (CodeInstruction original in instructions)
            {
                CodeInstruction instruction = new CodeInstruction(original);
                bool isReset = instruction.Calls(reset);
                bool isProjectiles = instruction.Calls(projectiles);
                if (!isReset && !isProjectiles) { body.Add(instruction); continue; }
                List<CodeInstruction> replacement = new List<CodeInstruction>();
                if (isProjectiles)
                {
                    replacement.Add(new CodeInstruction(OpCodes.Ldarg_0));
                    replacement.Add(new CodeInstruction(OpCodes.Ldfld, room));
                }
                if (delayed)
                    replacement.Add(new CodeInstruction(OpCodes.Ldc_I4,
                        (int)PlayerController.EscapeSealedRoomStyle.TELEPORTER));
                else
                {
                    replacement.Add(new CodeInstruction(OpCodes.Ldarg_0));
                    replacement.Add(new CodeInstruction(OpCodes.Ldfld, style));
                }
                replacement[0].labels.AddRange(instruction.labels);
                replacement[0].blocks.AddRange(instruction.blocks);
                instruction.labels.Clear();
                instruction.blocks.Clear();
                instruction.opcode = OpCodes.Call;
                instruction.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin),
                    isReset ? "EscapeWorldReset" : "EscapeWorldProjectiles");
                replacement.Add(instruction);
                body.AddRange(replacement);
            }
            return body;
        }

        private bool EscapeRoomOccupied(RoomHandler room, bool includeDependencies)
        {
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                Vector2 position;
                if (!IsCoopDown(slot) && TryCoopPosition(slot, out position)
                    && position.GetAbsoluteRoom() == room) return true;
            }
            if (includeDependencies && room.DarkSoulsRoomResetDependencies != null)
                foreach (RoomHandler dependency in room.DarkSoulsRoomResetDependencies)
                    if (EscapeRoomOccupied(dependency, true)) return true;
            return false;
        }

        public static void EscapeWorldReset(RoomHandler room, PlayerController.EscapeSealedRoomStyle style)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted
                || (style != PlayerController.EscapeSealedRoomStyle.TELEPORTER
                    && style != PlayerController.EscapeSealedRoomStyle.ESCAPE_SPIN
                    && style != PlayerController.EscapeSealedRoomStyle.GRIP_MASTER))
            {
                room.ResetPredefinedRoomLikeDarkSouls();
                return;
            }
            if (plugin.IsClient) return;
            if (!plugin.IsRoomOccupiedForReset(room, true))
                room.ResetPredefinedRoomLikeDarkSouls();
            else if (style == PlayerController.EscapeSealedRoomStyle.GRIP_MASTER)
                plugin.DeferGripMasterRoomReset(room, false);
        }

        public static ReadOnlyCollection<Projectile> EscapeWorldProjectiles(
            RoomHandler room, PlayerController.EscapeSealedRoomStyle style)
        {
            ReadOnlyCollection<Projectile> live = StaticReferenceManager.AllProjectiles;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted
                || (style != PlayerController.EscapeSealedRoomStyle.TELEPORTER
                    && style != PlayerController.EscapeSealedRoomStyle.ESCAPE_SPIN
                    && style != PlayerController.EscapeSealedRoomStyle.GRIP_MASTER)) return live;
            List<Projectile> clear = new List<Projectile>();
            if (!plugin.IsClient && !plugin.IsRoomOccupiedForReset(room, false))
                foreach (Projectile projectile in live)
                    if (projectile != null && projectile.transform.position.GetAbsoluteRoom() == room)
                        clear.Add(projectile);
            return clear.AsReadOnly();
        }
    }
}
