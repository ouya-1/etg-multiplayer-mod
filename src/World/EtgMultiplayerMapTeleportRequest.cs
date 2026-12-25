namespace EtgMultiplayer
{
    internal sealed class MapTeleportRequest
    {
        internal enum Step { Wait, Retry, Timeout, Cancel }
        internal enum Verdict { Stale, Reject, Grant }

        private const float RetryInterval = 0.5f;
        private const int MaxAttempts = 6;
        private uint sequence;
        private int floor;
        private float nextSendAt;

        internal uint Id { get; private set; }
        internal int Attempts { get; private set; }

        internal bool IsPendingOn(int currentFloor)
        {
            return Id != 0u && floor == currentFloor;
        }

        internal void Begin(int currentFloor)
        {
            Id = ++sequence;
            if (Id == 0u) Id = ++sequence;
            floor = currentFloor;
            Attempts = 0;
            nextSendAt = 0f;
        }

        internal void RecordSend(float now)
        {
            Attempts++;
            nextSendAt = now + RetryInterval;
        }

        internal Step Evaluate(int currentFloor, float now, bool awaitingArrival)
        {
            if (Id == 0u) return Step.Wait;
            if (floor != currentFloor) return Step.Cancel;
            if (awaitingArrival || now < nextSendAt) return Step.Wait;
            return Attempts >= MaxAttempts ? Step.Timeout : Step.Retry;
        }

        internal Verdict ClassifyVerdict(uint txn, bool hasTarget, bool awaitingArrival, bool granted)
        {
            if (txn != Id || !hasTarget || awaitingArrival) return Verdict.Stale;
            return granted ? Verdict.Grant : Verdict.Reject;
        }

        internal void Clear()
        {
            Id = 0u;
            Attempts = 0;
        }
    }
}
