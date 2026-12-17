namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class ChestCarryFloorPlanCore
        {
            private int chestCarryFloor = -1;
            private float chestCarryPlanAt;
            private long chestCarryLogSuppressed;

            public bool IsHostFloor(int floor) { return chestCarryFloor == floor; }
            public bool IsIdle { get { return chestCarryPlanAt <= 0f; } }
            public bool IsWaiting(float now) { return now < chestCarryPlanAt; }
            public void RecordHostFloor(int floor) { chestCarryFloor = floor; }
            public void ScheduleFloorPlan(float now) { chestCarryPlanAt = now + ChestCarryFloorPlanDelay; }
            public void DeferForGeneration(float now) { chestCarryPlanAt = now + 0.25f; }
            public void CompleteTraversal() { chestCarryPlanAt = 0f; }

            public void ClearHostRecords()
            {
                chestCarryFloor = -1;
                chestCarryPlanAt = 0f;
            }

            public void CountSuppressedLog() { chestCarryLogSuppressed++; }
            public string SuppressionSuffix
            {
                get { return chestCarryLogSuppressed > 0 ? " (+" + chestCarryLogSuppressed + " suppressed)" : ""; }
            }
            public long ClearSuppressedLogs() { return chestCarryLogSuppressed = 0; }
        }
    }
}
