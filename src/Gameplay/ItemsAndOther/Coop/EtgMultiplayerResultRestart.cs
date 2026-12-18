using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private void InstallResultRestartHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(AmmonomiconDeathPageController), "DoQuickRestart"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ResultQuickRestartPrefix"));
            harmony.Patch(AccessTools.Method(typeof(AmmonomiconDeathPageController), "InitializeLeftPage"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ResultRestartLabelPostfix"));
            harmony.Patch(AccessTools.Method(typeof(PauseMenuController), "OnVisibilityChanged"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PauseRestartLabelPostfix"));
            foreach (Type controller in new[] { typeof(PauseMenuController), typeof(AmmonomiconDeathPageController) })
                harmony.Patch(AccessTools.EnumeratorMoveNext(AccessTools.Method(controller, "HandleQuickRestart")),
                    transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "MenuRestartOptionsTranspiler"));
        }

        private static bool PrepareMenuQuickRestart(dfButton button)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.coordinatedRestart) return true;
            button.Text = SettlementFlowRules.ResultQuickRestartLabel(plugin.IsClient);
            return !plugin.IsClient;
        }

        public static bool ResultQuickRestartPrefix(dfButton ___quickRestartButton)
        {
            return PrepareMenuQuickRestart(___quickRestartButton);
        }

        public static void ResultRestartLabelPostfix(dfButton ___quickRestartButton)
        {
            PrepareMenuQuickRestart(___quickRestartButton);
        }

        public static void PauseRestartLabelPostfix(PauseMenuController __instance, bool value)
        {
            if (value) PrepareMenuQuickRestart(__instance.QuickRestartButton);
        }

        public static QuickRestartOptions MenuQuickRestartOptions()
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.sessionStarted && !plugin.coordinatedRestart)
                return default(QuickRestartOptions);
            return AmmonomiconDeathPageController.GetNumMetasToQuickRestart();
        }

        public static IEnumerable<CodeInstruction> MenuRestartOptionsTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo original = AccessTools.Method(typeof(AmmonomiconDeathPageController), "GetNumMetasToQuickRestart");
            MethodInfo replacement = AccessTools.Method(typeof(EtgMultiplayerPlugin), "MenuQuickRestartOptions");
            foreach (CodeInstruction instruction in instructions)
            {
                CodeInstruction rewritten = new CodeInstruction(instruction);
                if (rewritten.Calls(original)) rewritten.operand = replacement;
                yield return rewritten;
            }
        }

        private readonly TerminalVictoryCoordinator terminalReplaySettlement = new TerminalVictoryCoordinator();
        private bool clientEndingReplayAborted { get { return terminalReplaySettlement.ReplayAborted; } }
        private byte terminalSettlementPhase { get { return terminalReplaySettlement.Phase; } }
        private bool clientVictoryPageOpening { get { return terminalReplaySettlement.PageOpening; } }
        private byte[][] hostVictoryOutcomePackets { get { return terminalReplaySettlement.OutcomePackets; } }

        internal bool TerminalVictoryRequested { get { return victorySettlementRequested; } }
        internal bool HasTerminalEndingReplay { get { return guideEndingReplay != null || convictEndingReplay != null; } }

        internal bool ClientEndingReplayRequired
        {
            get
            {
                if (clientEndingReplayAborted) return false;
                return IsClient && (HasTerminalEndingReplay
                    || currentFloorDescriptor != null && (currentFloorDescriptor.scene == "fs_guide"
                        || currentFloorDescriptor.scene == "fs_convict"));
            }
        }

        internal bool ClientEndingReplayReady
        {
            get
            {
                if (guideEndingReplay != null)
                    return guideEndingReplay.Finished && guideEndingReplay.NativeVictoryReached
                        && guideEndingReplay.Driver.Result == BossNativePresentationDriver.Exit.Completed;
                if (convictEndingReplay != null)
                    return convictEndingReplay.Finished && convictEndingReplay.NativeVictoryReached
                        && convictEndingReplay.Driver.Result == BossNativePresentationDriver.Exit.Completed;
                return false;
            }
        }

        private void PublishHostVictoryOutcome() { terminalReplaySettlement.PublishHostVictoryOutcome(this); }

        internal byte[][] PublishTerminalVictoryFrame(PastSceneWire.Frame frame)
        {
            PublishPastScene(frame, true);
            return pastSceneControls[4];
        }

        private void ReceiveHostVictoryOutcome()
        {
            terminalReplaySettlement.ReceiveHostVictoryOutcome();
            TryCompleteClientVictory();
        }

        private void TryCompleteClientVictory()
        {
            if (IsClient) terminalReplaySettlement.TryCompleteClientVictory(this);
        }

        private void TickTerminalCoordination()
        {
            if (IsClient) TryCompleteClientVictory();
        }

        internal void ClearTimedOutTerminalReplay()
        {
            ClearBossDeathView();
            ClearPastScene();
            GameManager manager = GameManager.Instance;
            PlayerController[] players = manager.AllPlayers;
            if (players != null)
                foreach (PlayerController player in players)
                {
                    if (player == null) continue;
                    player.ClearInputOverride("past");
                    player.ClearInputOverride("time tube");
                }
            CameraController camera = manager.MainCameraController;
            if (camera != null && camera.ManualControl)
            {
                camera.SetManualControl(false, false);
                camera.StartTrackingPlayer();
            }
            LogBoth("Client Past ending did not start within 5s of authority; opening the victory page.");
        }

        internal bool TryOpenTerminalVictoryPage()
        {
            OpenClientPastVictoryPage();
            return victorySettlementRequested;
        }

        internal void ReleaseSettledEndingReplays()
        {
            if (guideEndingReplay != null)
            {
                guideEndingCompleted++;
                guideEndingLease.ReleaseCurrent();
            }
            if (convictEndingReplay != null)
            {
                convictEndingCompleted++;
                convictEndingLease.ReleaseCurrent();
            }
        }

        internal void ApplyPendingTerminalSettlement()
        {
            if (settlementDisplay.HasPacket && !settlementFinalized) ApplyReceivedSettlement();
        }

        private void ResetTerminalCoordination()
        {
            terminalReplaySettlement.Reset();
            if (IsClient) settlementDisplay.ResetClientTerminal();
        }
    }
}
