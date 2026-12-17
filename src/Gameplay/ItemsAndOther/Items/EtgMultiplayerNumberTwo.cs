using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private PlayerController numberTwoPlayer;
        private bool numberTwoActive;

        partial void CheckNumberTwoDuelSuppression(ref bool suppressed);

        public static bool NumberTwoActive(PlayerController owner)
        {
            GameManager manager = GameManager.Instance;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.sessionStarted && manager.PrimaryPlayer == owner
                && (plugin.IsClient ? plugin.mySlot > 0 : plugin.hosting))
            {
                if (owner.HasActiveBonusSynergy(CustomSynergyType.THE_TRUE_HERO)) return true;
                bool suppressed = false;
                plugin.CheckNumberTwoDuelSuppression(ref suppressed);
                if (suppressed) return false;
                return plugin.CoopTeamWiped(plugin.IsClient ? plugin.mySlot : 0);
            }
            return manager.CurrentGameType == GameManager.GameType.SINGLE_PLAYER
                || (manager.PrimaryPlayer.healthHaver != null && manager.PrimaryPlayer.healthHaver.IsDead)
                || owner.HasActiveBonusSynergy(CustomSynergyType.THE_TRUE_HERO);
        }

        public static IEnumerable<CodeInstruction> NumberTwoStatsTranspiler(IEnumerable<CodeInstruction> original)
        {
            List<CodeInstruction> result = new List<CodeInstruction>(original);
            int getter = result.FindIndex(instruction => instruction.Calls(
                AccessTools.PropertyGetter(typeof(GameManager), "CurrentGameType")));
            if (getter < 1) throw new MissingMemberException("GameManager.CurrentGameType");
            int synergy = result.FindIndex(getter, instruction => instruction.Calls(
                AccessTools.Method(typeof(PlayerController), "HasActiveBonusSynergy",
                    new Type[] { typeof(CustomSynergyType), typeof(bool) })));
            if (synergy < getter) throw new MissingMemberException("PlayerController.HasActiveBonusSynergy");
            int start = getter - 1;
            CodeInstruction owner = new CodeInstruction(result[start]) { opcode = OpCodes.Ldarg_1, operand = null };
            result.RemoveRange(start, synergy - start + 1);
            result.InsertRange(start, new CodeInstruction[] { owner,
                new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(EtgMultiplayerPlugin), "NumberTwoActive")) });
            return result;
        }

        private void TickNumberTwo()
        {
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            if (player == null || player.stats == null)
            {
                numberTwoPlayer = null;
                return;
            }
            bool held = false;
            foreach (PassiveItem item in player.passiveItems)
                if (item is CoopPassiveItem) { held = true; break; }
            if (!held)
            {
                numberTwoPlayer = null;
                return;
            }
            bool active = NumberTwoActive(player);
            if (numberTwoPlayer == player && numberTwoActive == active) return;
            numberTwoPlayer = player;
            numberTwoActive = active;
            player.stats.RecalculateStats(player);
        }
    }
}
