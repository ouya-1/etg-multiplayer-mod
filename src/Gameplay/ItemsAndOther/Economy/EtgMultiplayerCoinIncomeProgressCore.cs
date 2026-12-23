namespace EtgMultiplayer
{
    internal sealed class CoinIncomeProgressCore
    {
        private uint nextCoinAnnounceToken = 1u;
        private uint minUnadoptedCoinToken;
        private uint coinSpawnResendAfter;
        private float coinBaselineRequestAt;
        private int hostDeferredPersonalCurrency;

        internal uint NextCoinAnnounceToken { get { return nextCoinAnnounceToken; } }
        internal uint MinUnadoptedCoinToken { get { return minUnadoptedCoinToken; } }
        internal uint CoinSpawnResendAfter { get { return coinSpawnResendAfter; } }
        internal float CoinBaselineRequestAt { get { return coinBaselineRequestAt; } }
        internal int HostDeferredPersonalCurrency { get { return hostDeferredPersonalCurrency; } }

        internal uint TakeAnnounceToken()
        {
            uint token = nextCoinAnnounceToken++;
            if (nextCoinAnnounceToken == 0u || nextCoinAnnounceToken >= PersonalCoinRules.SequenceMask)
                nextCoinAnnounceToken = 1u;
            return token;
        }

        internal void TrackUnadopted(uint token)
        {
            if (minUnadoptedCoinToken == 0u || CoinAnnounceRingRules.IsCoinTokenBefore(token, minUnadoptedCoinToken))
                minUnadoptedCoinToken = token;
        }

        internal void FinishUnadoptedScan(uint minimum) { minUnadoptedCoinToken = minimum; }
        internal void ClearUnadopted() { minUnadoptedCoinToken = 0u; }

        internal void ResetFloorAnnounces()
        {
            nextCoinAnnounceToken = 1u;
            ClearUnadopted();
        }

        internal void AdvanceSpawnResend(uint id) { coinSpawnResendAfter = id; }
        internal void ResetSpawnResend() { coinSpawnResendAfter = 0; }

        internal bool TryRequestBaseline(float now, float interval)
        {
            if (now < coinBaselineRequestAt) return false;
            coinBaselineRequestAt = now + interval;
            return true;
        }

        internal void DeferBaselineRequest(float nextRetry)
        {
            if (nextRetry > coinBaselineRequestAt) coinBaselineRequestAt = nextRetry;
        }

        internal void ResetBaselineRequest() { coinBaselineRequestAt = 0f; }
        internal void DeferPersonalCurrency(int amount) { hostDeferredPersonalCurrency += amount; }
        internal void ClearDeferredCurrency() { hostDeferredPersonalCurrency = 0; }

        private bool incomePersistPending;
        private bool incomePersistInFlight;
        private int incomePersistAttempts;
        private ulong persistCommitSeq;
        private long persistCumulative;

        internal bool IncomePersistPending { get { return incomePersistPending; } }
        internal bool IncomePersistInFlight { get { return incomePersistInFlight; } }
        internal int IncomePersistAttempts { get { return incomePersistAttempts; } }
        internal ulong PersistCommitSeq { get { return persistCommitSeq; } }
        internal long PersistCumulative { get { return persistCumulative; } }

        internal void CaptureWatermark(ulong commit, long earned)
        {
            persistCommitSeq = commit;
            persistCumulative = earned;
        }

        internal void QueuePersist() { incomePersistPending = true; }

        internal void BeginPersist()
        {
            incomePersistPending = false;
            incomePersistInFlight = true;
        }

        internal void EndPersist() { incomePersistInFlight = false; }
        internal void RecordPersistFailure() { incomePersistAttempts++; }
        internal void RecordPersistSuccess() { incomePersistAttempts = 0; }

        internal void ReconcilePersist(ulong commit, ulong writtenCommit, long earned, long writtenEarned)
        {
            incomePersistPending = commit != writtenCommit || earned != writtenEarned;
        }

        internal void ResetPersistWork()
        {
            incomePersistPending = false;
            incomePersistInFlight = false;
            incomePersistAttempts = 0;
        }

        // Only checkpoint adoption drops the captured watermark, after the timer reset.
        internal void ClearContinuationWatermark()
        {
            persistCommitSeq = 0;
            persistCumulative = 0;
        }

        private long coinClaimStarved;
        private long coinTerminalCapacityHolds;
        private long incomeAppliedDelta;
        private long incomeDeliveriesRetired;
        private long incomePendingNotReady;
        private long incomeProtocolErrors;
        private long incomeRecoverRequired;
        private long incomeStaleBranchRejects;
        private long metaGhostTouches;

        internal long CoinClaimStarved { get { return coinClaimStarved; } }
        internal long CoinTerminalCapacityHolds { get { return coinTerminalCapacityHolds; } }
        internal long IncomeAppliedDelta { get { return incomeAppliedDelta; } }
        internal long IncomeDeliveriesRetired { get { return incomeDeliveriesRetired; } }
        internal long IncomePendingNotReady { get { return incomePendingNotReady; } }
        internal long IncomeProtocolErrors { get { return incomeProtocolErrors; } }
        internal long IncomeRecoverRequired { get { return incomeRecoverRequired; } }
        internal long IncomeStaleBranchRejects { get { return incomeStaleBranchRejects; } }
        internal long MetaGhostTouches { get { return metaGhostTouches; } }

        internal void RecordClaimStarved() { coinClaimStarved++; }
        internal void RecordCapacityHold() { coinTerminalCapacityHolds++; }
        internal void RecordAppliedDelta(long delta) { incomeAppliedDelta += delta; }
        internal void RecordDeliveryRetired() { incomeDeliveriesRetired++; }
        internal void RecordPendingNotReady() { incomePendingNotReady++; }
        internal void RecordProtocolError() { incomeProtocolErrors++; }
        internal void RecordRecoveryRequired() { incomeRecoverRequired++; }
        internal void RecordStaleBranch() { incomeStaleBranchRejects++; }
        internal void RecordMetaGhostTouch() { metaGhostTouches++; }
    }
}
