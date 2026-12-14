using HarmonyLib;
using HutongGames.PlayMaker.Actions;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        partial void InstallNpcModeServiceHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.DeclaredMethod(typeof(TakeConsumable), "OnEnter"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcDaisukePaymentPrefix"));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(CheckGunslingChallengeComplete), "OnEnter"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcGunslingChallengeEntered"));
        }

        public static bool NpcDaisukePaymentPrefix(TakeConsumable __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !GameManager.Instance.IsFoyer) return true;
            if (!plugin.IsClient && !(plugin.hosting && plugin.lobbyDifficulty.ChallengeMode != 0)) return true;
            string ownerName = __instance.Owner.name;
            if ((ownerName != "NPC_Daisuke" && ownerName != "NPC_Daisuke(Clone)")
                || __instance.Fsm.Name != "Foyer FSM"
                || (__instance.State.Name != "Take Metas" && __instance.State.Name != "Take Metas 2")) return true;

            __instance.Fsm.Event("RESTART");
            GameUIRoot.Instance.notificationController.DoCustomNotification(
                plugin.IsClient ? MenuText("Ask the host to start Challenge Mode", "请由房主发起挑战模式")
                    : MenuText("Challenge selected in lobby", "大厅已选挑战模式"),
                plugin.IsClient ? MenuText("Clients do not need to pay Hegemony Credits.", "客机无需支付霸权币。")
                    : MenuText("Credits are charged at departure.", "出发时自动扣除霸权币。"), null, -1);
            return false;
        }
    }
}
