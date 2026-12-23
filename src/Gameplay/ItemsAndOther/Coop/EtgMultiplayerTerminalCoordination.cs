namespace EtgMultiplayer
{
    using UnityEngine;

    internal sealed class TerminalVictoryCoordinator
    {
        private bool hostVictoryReceived;
        private float clientEndingStartDeadline;

        internal bool PageOpening { get; private set; }
        internal byte[][] OutcomePackets { get; private set; }
        internal bool ReplayAborted { get; private set; }
        internal byte Phase { get; private set; }

        internal void AbortReplay() { ReplayAborted = true; }
        internal void ClearReplayAbort() { ReplayAborted = false; }
        internal void AcceptLifecyclePhase(byte phase) { Phase = phase; }
        internal void ResetSettlementPhase() { Phase = 0; }

        internal void PublishHostVictoryOutcome(EtgMultiplayerPlugin host)
        {
            if (OutcomePackets != null) return;
            OutcomePackets = host.PublishTerminalVictoryFrame(new PastSceneWire.Frame {
                Kind = PastSceneWire.Outcome, Id = 4, Values = new[] { 0f, 1f, 1f, 0f, 0f, 0f }
            });
        }

        internal void ReceiveHostVictoryOutcome()
        {
            if (!hostVictoryReceived) clientEndingStartDeadline = Time.unscaledTime + 5f;
            hostVictoryReceived = true;
        }

        internal void TryCompleteClientVictory(EtgMultiplayerPlugin host)
        {
            if (!hostVictoryReceived) return;
            if (!host.TerminalVictoryRequested)
            {
                if (host.ClientEndingReplayRequired && !host.ClientEndingReplayReady)
                {
                    // The deadline is for starting the replay, not finishing it.
                    if (host.HasTerminalEndingReplay || Time.unscaledTime < clientEndingStartDeadline
                        || !GameManager.HasInstance) return;
                    AbortReplay();
                    host.ClearTimedOutTerminalReplay();
                }
                if (!host.TryOpenTerminalVictoryPage()) return;
                host.ReleaseSettledEndingReplays();
            }
            host.ApplyPendingTerminalSettlement();
        }

        internal void Reset()
        {
            hostVictoryReceived = false;
            clientEndingStartDeadline = 0f;
            PageOpening = false;
            ClearReplayAbort();
            OutcomePackets = null;
            ResetSettlementPhase();
        }
    }
}
