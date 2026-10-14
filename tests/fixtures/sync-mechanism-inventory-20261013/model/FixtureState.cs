// 合成模型 FixtureState：纯状态机/时钟/租约形态的入口表面。
// [control:state-surface] 这些方法必须落进 state 族并标 SURFACE_ONLY：
// 本目录不建模它们的语义，既不算实现，也不算缺失。
namespace EtgMultiplayer
{
    public sealed class FixtureClockBudget
    {
        public void BeginBudgetWindow(int floor) { }

        public void AdvanceClockTick(float dt) { }

        public void ExpireBudgetWindow() { }

        public void ReconcileClockDrift(int remoteTick) { }
    }

    public sealed class FixtureLeaseState
    {
        public void AcquireLease(int owner) { }

        public void RenewLease(int owner) { }

        public void ReleaseLease(int owner) { }

        public void CancelLease(int owner) { }
    }

    public sealed class FixtureRecoveryStateSurface
    {
        public void BeginStaging(int floor) { }

        public void PublishReceipt(int floor) { }

        public void SuspendRecovery(string reason) { }

        public void ResumeRecovery() { }
    }
}
