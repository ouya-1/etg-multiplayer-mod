namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private bool hostVictoryReceived;
        private bool clientVictoryPageOpening;
        private bool clientEndingReplayAborted;
        private byte[][] hostVictoryOutcomePackets;
        private byte terminalSettlementPhase;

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
            hostVictoryReceived = true;
            TryCompleteClientVictory();
        }

        private void TryCompleteClientVictory()
        {
            if (!IsClient || !hostVictoryReceived) return;
            if (!victorySettlementRequested)
            {
                if (ClientEndingReplayRequired && !ClientEndingReplayReady) return;
                OpenClientPastVictoryPage();
                if (!victorySettlementRequested) return;
                if (guideEndingReplay != null)
                {
                    guideEndingCompleted++;
                    guideEndingReplay = null;
                }
                if (convictEndingReplay != null)
                {
                    convictEndingCompleted++;
                    convictEndingReplay = null;
                }
            }
            if (finalSettlementPacket != null && !settlementFinalized) ApplyReceivedSettlement();
        }

        private void TickTerminalCoordination()
        {
            if (IsClient) TryCompleteClientVictory();
        }

        private void ResetTerminalCoordination()
        {
            hostVictoryReceived = false;
            clientVictoryPageOpening = false;
            clientEndingReplayAborted = false;
            hostVictoryOutcomePackets = null;
            terminalSettlementPhase = 0;
            if (IsClient)
            {
                finalSettlementPacket = null;
                settlementPending = false;
                settlementFinalized = false;
            }
        }
    }
}
