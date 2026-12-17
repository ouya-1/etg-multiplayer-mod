namespace EtgMultiplayer
{
    internal sealed partial class EtgMultiplayerGoopState
    {
        private sealed class GoopBaselineRequestCore
        {
            private bool requested;
            private float requestedAt = -1000f;

            internal bool Requested { get { return requested; } }
            internal float RequestedAt { get { return requestedAt; } }

            internal void ResetForFloor()
            {
                requested = false;
                requestedAt = -1000f;
            }

            internal void AcceptBegin() { requested = false; }
            internal void PublishCut() { requested = false; }
            internal void SettleGap(bool snapshotRequired) { requested = snapshotRequired; }
            internal void ArmKeepingThrottle() { requested = true; }

            internal void RequestPromptly()
            {
                if (!requested) requestedAt = -1000f;
                requested = true;
            }

            internal bool TryTakeWant(float now, float repeatSeconds)
            {
                if (now - requestedAt < repeatSeconds) return false;
                requestedAt = now;
                return true;
            }
        }

        private readonly GoopBaselineRequestCore baselineRequest = new GoopBaselineRequestCore();

        internal bool goopBaselineRequested { get { return baselineRequest.Requested; } }
        internal float goopBaselineRequestedAt { get { return baselineRequest.RequestedAt; } }

        internal void ResetForFloor() { baselineRequest.ResetForFloor(); }
        internal void AcceptBegin() { baselineRequest.AcceptBegin(); }
        internal void PublishCut() { baselineRequest.PublishCut(); }
        internal void SettleGap(bool snapshotRequired) { baselineRequest.SettleGap(snapshotRequired); }
        internal void ArmKeepingThrottle() { baselineRequest.ArmKeepingThrottle(); }
        internal void RequestPromptly() { baselineRequest.RequestPromptly(); }
        internal bool TryTakeWant(float now, float repeatSeconds)
        {
            return baselineRequest.TryTakeWant(now, repeatSeconds);
        }
    }
}
