using System;

namespace EtgMultiplayer
{
    internal sealed class IncomeBaselinePersistenceCore
    {
        private Guid incomeBaselineId = Guid.Empty;
        private Guid incomeBranchAuthority = Guid.Empty;
        private float incomePersistAt;

        internal Guid BaselineId { get { return incomeBaselineId; } }
        internal Guid BranchAuthority { get { return incomeBranchAuthority; } }
        internal float PersistAt { get { return incomePersistAt; } }

        internal void AdoptAuthoritativeBranch(Guid branch) { incomeBranchAuthority = branch; }

        internal void InstallPublishedWatermark(WalletApplication wallet, ulong commit, long cumulative, Guid baselineId)
        {
            incomeBaselineId = baselineId;
            wallet.AdoptPendingBaseline(commit, cumulative, incomeBaselineId);
        }

        internal void AdoptWalletBaseline(WalletApplication wallet) { incomeBaselineId = wallet.PendingBaselineId; }

        internal void AdoptLocalIdentity(WalletApplication wallet)
        {
            AdoptWalletBaseline(wallet);
            AdoptAuthoritativeBranch(wallet.BranchId);
        }

        internal void ClearIncomeIdentity()
        {
            incomeBaselineId = Guid.Empty;
            incomeBranchAuthority = Guid.Empty;
        }

        internal void DeferFirstPersist(float unscaledNow, float interval)
        {
            incomePersistAt = Math.Max(incomePersistAt, unscaledNow + interval);
        }

        internal void ScheduleAfterStart(float unscaledNow, float interval)
        {
            incomePersistAt = unscaledNow + interval;
        }

        internal void ScheduleAfterFailure(float unscaledNow, float retryInterval, int attempts, int maxAttempts)
        {
            incomePersistAt = unscaledNow + retryInterval * (attempts > maxAttempts ? 4f : 1f);
        }

        internal void MakePersistDue() { incomePersistAt = 0f; }
    }
}
