using System;
using UnityEngine;

namespace EtgMultiplayer
{
    internal sealed class HostCheckpointHandoffCore<TCheckpoint, TRestore>
        where TCheckpoint : class
        where TRestore : class
    {
        private readonly Action<TCheckpoint> finishCapture, captureLayout;
        private TCheckpoint availableHostCheckpoint, pendingHostCheckpoint, continuingHostCheckpoint, clientHostCheckpoint;
        private TRestore activeCheckpointNativeRestore, hostCheckpointNativeRestore, clientCheckpointNativeRestore;
        private bool hostContinuationPending, hostContinuationPrepared, hostSelectingCharacter;
        private uint clientHostResumeCompletedEpoch;
        private string hostCheckpointError = "";
        private float hostCheckpointRetry, hostCheckpointNoticeUntil;

        public HostCheckpointHandoffCore(Action<TCheckpoint> finishCapture, Action<TCheckpoint> captureLayout)
        {
            this.finishCapture = finishCapture;
            this.captureLayout = captureLayout;
        }

        public TRestore ActiveCheckpointNativeRestore { get { return activeCheckpointNativeRestore; } }
        public TCheckpoint AvailableHostCheckpoint { get { return availableHostCheckpoint; } }
        public TRestore ClientCheckpointNativeRestore { get { return clientCheckpointNativeRestore; } }
        public TCheckpoint ClientHostCheckpoint { get { return clientHostCheckpoint; } }
        public uint ClientHostResumeCompletedEpoch { get { return clientHostResumeCompletedEpoch; } }
        public TCheckpoint ContinuingHostCheckpoint { get { return continuingHostCheckpoint; } }
        public string HostCheckpointError { get { return hostCheckpointError; } }
        public TRestore HostCheckpointNativeRestore { get { return hostCheckpointNativeRestore; } }
        public float HostCheckpointNoticeUntil { get { return hostCheckpointNoticeUntil; } }
        public float HostCheckpointRetry { get { return hostCheckpointRetry; } }
        public bool HostContinuationPending { get { return hostContinuationPending; } }
        public bool HostContinuationPrepared { get { return hostContinuationPrepared; } }
        public bool HostSelectingCharacter { get { return hostSelectingCharacter; } }
        public TCheckpoint PendingHostCheckpoint { get { return pendingHostCheckpoint; } }

        public void OfferCheckpoint(TCheckpoint checkpoint) { availableHostCheckpoint = checkpoint; }
        public void StageCheckpoint(TCheckpoint checkpoint) { pendingHostCheckpoint = checkpoint; }
        public void DiscardPending() { pendingHostCheckpoint = null; }
        public void FinishCapture() { finishCapture(pendingHostCheckpoint); }
        public void CaptureLayout() { captureLayout(pendingHostCheckpoint); }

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

        public void BeginContinuation(TCheckpoint checkpoint)
        {
            availableHostCheckpoint = continuingHostCheckpoint = checkpoint;
            pendingHostCheckpoint = null;
            hostContinuationPending = true;
            hostContinuationPrepared = hostSelectingCharacter = false;
        }

        public void RecordCharacterSelection(bool started) { hostSelectingCharacter = started; }
        public void MarkHostPrepared() { hostContinuationPrepared = true; }
        public void CompleteContinuation() { hostContinuationPending = false; }

        public void EnterRestore(TRestore restore) { activeCheckpointNativeRestore = restore; }
        public void LeaveRestore() { activeCheckpointNativeRestore = null; }
        public void HoldHostRestore(TRestore restore) { hostCheckpointNativeRestore = restore; }
        public void HoldClientRestore(TRestore restore) { clientCheckpointNativeRestore = restore; }

        public void FinishHostRestore()
        {
            hostCheckpointNativeRestore = null;
            hostCheckpointNoticeUntil = Time.unscaledTime + 5f;
        }

        public void AcceptClientCheckpoint(TCheckpoint checkpoint) { clientHostCheckpoint = checkpoint; }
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
