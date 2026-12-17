namespace EtgMultiplayer
{
    internal sealed partial class EtgMultiplayerCurrencyState
    {
        private sealed class IncomeBaselineGateCore
        {
            private bool installed;
            private bool live = true;
            private bool restored;

            internal bool Installed { get { return installed; } }
            internal bool Live { get { return live; } }
            internal bool Restored { get { return restored; } }

            internal void InvalidatePair()
            {
                installed = false;
                live = false;
            }

            internal void InstallIncome() { installed = true; }

            internal void PublishPair()
            {
                live = true;
                installed = true;
            }

            internal void InstallLocal()
            {
                restored = false;
                installed = true;
                // The empty live set is already complete at a fresh start.
                live = true;
            }

            internal void ClearIncome() { installed = false; }
            internal void SetWalletRestored(bool value) { restored = value; }
        }

        private readonly IncomeBaselineGateCore gate = new IncomeBaselineGateCore();

        internal bool incomeBaselineInstalled { get { return gate.Installed; } }
        internal bool liveCoinsInstalled { get { return gate.Live; } }
        // A restored wallet already contains the snapshot's income.
        internal bool incomeWalletRestored { get { return gate.Restored; } }

        internal void InvalidatePair() { gate.InvalidatePair(); }
        internal void InstallIncome() { gate.InstallIncome(); }
        internal void PublishPair() { gate.PublishPair(); }
        internal void InstallLocal() { gate.InstallLocal(); }
        internal void ClearIncome() { gate.ClearIncome(); }
        internal void SetWalletRestored(bool value) { gate.SetWalletRestored(value); }
    }
}
