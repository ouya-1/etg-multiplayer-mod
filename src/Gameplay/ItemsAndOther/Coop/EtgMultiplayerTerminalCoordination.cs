namespace EtgMultiplayer
{
    using UnityEngine;

    public partial class EtgMultiplayerPlugin
    {
        private bool hostVictoryReceived;
        private float clientEndingStartDeadline;
        private bool clientVictoryPageOpening;
        private readonly TerminalReplaySettlementCore terminalReplaySettlement = new TerminalReplaySettlementCore();
        private byte[][] hostVictoryOutcomePackets;
        private bool clientEndingReplayAborted { get { return terminalReplaySettlement.ReplayAborted; } }
        private byte terminalSettlementPhase { get { return terminalReplaySettlement.Phase; } }

        private sealed class TerminalReplaySettlementCore
        {
            private bool clientEndingReplayAborted;
            private byte terminalSettlementPhase;

            internal bool ReplayAborted { get { return clientEndingReplayAborted; } }
            internal byte Phase { get { return terminalSettlementPhase; } }

            internal void AbortReplay() { clientEndingReplayAborted = true; }
            internal void ClearReplayAbort() { clientEndingReplayAborted = false; }
            internal void AcceptLifecyclePhase(byte phase) { terminalSettlementPhase = phase; }
            internal void ResetSettlementPhase() { terminalSettlementPhase = 0; }
        }

        private bool ClientEndingReplayRequired
        {
            get
            {
                if (clientEndingReplayAborted) return false;
                return IsClient && (guideEndingReplay != null || convictEndingReplay != null
                    || currentFloorDescriptor != null && (currentFloorDescriptor.scene == "fs_guide"
                        || currentFloorDescriptor.scene == "fs_convict"));
            }
        }

        private bool ClientEndingReplayReady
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

        private void PublishHostVictoryOutcome()
        {
            if (hostVictoryOutcomePackets != null) return;
            PublishPastScene(new PastSceneWire.Frame { Kind = PastSceneWire.Outcome, Id = 4,
                Values = new[] { 0f, 1f, 1f, 0f, 0f, 0f } }, true);
            hostVictoryOutcomePackets = pastSceneControls[4];
        }

        private void ReceiveHostVictoryOutcome()
        {
            if (!hostVictoryReceived) clientEndingStartDeadline = Time.unscaledTime + 5f;
            hostVictoryReceived = true;
            TryCompleteClientVictory();
        }

        private void TryCompleteClientVictory()
        {
            if (!IsClient || !hostVictoryReceived) return;
            if (!victorySettlementRequested)
            {
                if (ClientEndingReplayRequired && !ClientEndingReplayReady)
                {
                    if (guideEndingReplay != null || convictEndingReplay != null
                        || Time.unscaledTime < clientEndingStartDeadline || !GameManager.HasInstance) return;
                    terminalReplaySettlement.AbortReplay();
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
                OpenClientPastVictoryPage();
                if (!victorySettlementRequested) return;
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
            if (settlementDisplay.HasPacket && !settlementFinalized) ApplyReceivedSettlement();
        }

        private void TickTerminalCoordination()
        {
            if (IsClient) TryCompleteClientVictory();
        }

        private void ResetTerminalCoordination()
        {
            hostVictoryReceived = false;
            clientEndingStartDeadline = 0f;
            clientVictoryPageOpening = false;
            terminalReplaySettlement.ClearReplayAbort();
            hostVictoryOutcomePackets = null;
            terminalReplaySettlement.ResetSettlementPhase();
            if (IsClient)
            {
                settlementDisplay.ResetClientTerminal();
            }
        }
    }
}
