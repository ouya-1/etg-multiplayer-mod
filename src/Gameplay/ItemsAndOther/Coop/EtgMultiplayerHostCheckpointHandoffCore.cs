using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private readonly HostCheckpointHandoffCore checkpointHandoff = new HostCheckpointHandoffCore();

        private CheckpointNativeRestore activeCheckpointNativeRestore { get { return checkpointHandoff.ActiveCheckpointNativeRestore; } }
        private HostCheckpoint availableHostCheckpoint { get { return checkpointHandoff.AvailableHostCheckpoint; } }
        private CheckpointNativeRestore clientCheckpointNativeRestore { get { return checkpointHandoff.ClientCheckpointNativeRestore; } }
        private HostCheckpoint clientHostCheckpoint { get { return checkpointHandoff.ClientHostCheckpoint; } }
        private uint clientHostResumeCompletedEpoch { get { return checkpointHandoff.ClientHostResumeCompletedEpoch; } }
        private HostCheckpoint continuingHostCheckpoint { get { return checkpointHandoff.ContinuingHostCheckpoint; } }
        private string hostCheckpointError { get { return checkpointHandoff.HostCheckpointError; } }
        private CheckpointNativeRestore hostCheckpointNativeRestore { get { return checkpointHandoff.HostCheckpointNativeRestore; } }
        private float hostCheckpointNoticeUntil { get { return checkpointHandoff.HostCheckpointNoticeUntil; } }
        private float hostCheckpointRetry { get { return checkpointHandoff.HostCheckpointRetry; } }
        private bool hostContinuationPending { get { return checkpointHandoff.HostContinuationPending; } }
        private bool hostContinuationPrepared { get { return checkpointHandoff.HostContinuationPrepared; } }
        private bool hostSelectingCharacter { get { return checkpointHandoff.HostSelectingCharacter; } }
        private HostCheckpoint pendingHostCheckpoint { get { return checkpointHandoff.PendingHostCheckpoint; } }

        private sealed class HostCheckpointHandoffCore
        {
            private HostCheckpoint availableHostCheckpoint, pendingHostCheckpoint, continuingHostCheckpoint, clientHostCheckpoint;
            private CheckpointNativeRestore activeCheckpointNativeRestore, hostCheckpointNativeRestore, clientCheckpointNativeRestore;
            private bool hostContinuationPending, hostContinuationPrepared, hostSelectingCharacter;
            private uint clientHostResumeCompletedEpoch;
            private string hostCheckpointError = "";
            private float hostCheckpointRetry, hostCheckpointNoticeUntil;

            public CheckpointNativeRestore ActiveCheckpointNativeRestore { get { return activeCheckpointNativeRestore; } }
            public HostCheckpoint AvailableHostCheckpoint { get { return availableHostCheckpoint; } }
            public CheckpointNativeRestore ClientCheckpointNativeRestore { get { return clientCheckpointNativeRestore; } }
            public HostCheckpoint ClientHostCheckpoint { get { return clientHostCheckpoint; } }
            public uint ClientHostResumeCompletedEpoch { get { return clientHostResumeCompletedEpoch; } }
            public HostCheckpoint ContinuingHostCheckpoint { get { return continuingHostCheckpoint; } }
            public string HostCheckpointError { get { return hostCheckpointError; } }
            public CheckpointNativeRestore HostCheckpointNativeRestore { get { return hostCheckpointNativeRestore; } }
            public float HostCheckpointNoticeUntil { get { return hostCheckpointNoticeUntil; } }
            public float HostCheckpointRetry { get { return hostCheckpointRetry; } }
            public bool HostContinuationPending { get { return hostContinuationPending; } }
            public bool HostContinuationPrepared { get { return hostContinuationPrepared; } }
            public bool HostSelectingCharacter { get { return hostSelectingCharacter; } }
            public HostCheckpoint PendingHostCheckpoint { get { return pendingHostCheckpoint; } }

            public void OfferCheckpoint(HostCheckpoint checkpoint) { availableHostCheckpoint = checkpoint; }
            public void StageCheckpoint(HostCheckpoint checkpoint) { pendingHostCheckpoint = checkpoint; }
            public void DiscardPending() { pendingHostCheckpoint = null; }
            public void FinishCapture() { pendingHostCheckpoint.floor.cloneSlot = 0; }
            public void CaptureLayout() { pendingHostCheckpoint.layout = CheckpointLayoutHash(); }

            public void PublishPending()
            {
                availableHostCheckpoint = pendingHostCheckpoint;
                pendingHostCheckpoint = null;
            }

            public void EndCheckpoint()
            {
                availableHostCheckpoint = null;
                pendingHostCheckpoint = null;
            }

            public void BeginContinuation(HostCheckpoint checkpoint)
            {
                availableHostCheckpoint = continuingHostCheckpoint = checkpoint;
                pendingHostCheckpoint = null;
                hostContinuationPending = true;
                hostContinuationPrepared = hostSelectingCharacter = false;
            }

            public void RecordCharacterSelection(bool started) { hostSelectingCharacter = started; }
            public void MarkHostPrepared() { hostContinuationPrepared = true; }
            public void CompleteContinuation() { hostContinuationPending = false; }

            public void EnterRestore(CheckpointNativeRestore restore) { activeCheckpointNativeRestore = restore; }
            public void LeaveRestore() { activeCheckpointNativeRestore = null; }
            public void HoldHostRestore(CheckpointNativeRestore restore) { hostCheckpointNativeRestore = restore; }
            public void HoldClientRestore(CheckpointNativeRestore restore) { clientCheckpointNativeRestore = restore; }

            public void FinishHostRestore()
            {
                hostCheckpointNativeRestore = null;
                hostCheckpointNoticeUntil = Time.unscaledTime + 5f;
            }

            public void AcceptClientCheckpoint(HostCheckpoint checkpoint) { clientHostCheckpoint = checkpoint; }
            public void DiscardClientCheckpoint() { clientHostCheckpoint = null; }
            public void ForgetClientCompletion() { clientHostResumeCompletedEpoch = 0; }

            public void CompleteClientResume(uint epoch)
            {
                clientHostResumeCompletedEpoch = epoch;
                clientHostCheckpoint = null;
            }

            public void ResetParticipantRun()
            {
                continuingHostCheckpoint = null;
                hostContinuationPending = hostContinuationPrepared = false;
            }

            public void RetireSession()
            {
                continuingHostCheckpoint = null;
                hostContinuationPending = hostContinuationPrepared = hostSelectingCharacter = false;
                RetireNativeRestores();
            }

            // Save-slot changes also discard publication state; the caller retires the barrier before native receipts.
            public void ResetSlotCheckpoints()
            {
                availableHostCheckpoint = pendingHostCheckpoint = continuingHostCheckpoint = null;
                hostContinuationPending = hostContinuationPrepared = hostSelectingCharacter = false;
            }

            public void RetireNativeRestores()
            {
                activeCheckpointNativeRestore = hostCheckpointNativeRestore = clientCheckpointNativeRestore = null;
            }

            public void ReportError(string message)
            {
                hostCheckpointError = message;
                hostCheckpointNoticeUntil = Time.unscaledTime + 8f;
            }

            public void ClearError() { hostCheckpointError = ""; }
            public void ResetTimers() { hostCheckpointRetry = hostCheckpointNoticeUntil = 0f; }
            public void SchedulePublishRetry() { hostCheckpointRetry = Time.unscaledTime + 5f; }

            public void ReportPublication()
            {
                hostCheckpointError = "";
                hostCheckpointNoticeUntil = Time.unscaledTime + 4f;
            }
        }
    }
}
