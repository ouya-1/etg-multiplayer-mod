namespace EtgMultiplayer
{
    internal sealed class SessionFloorFollowStateCore
    {
        private bool localSessionLeftNatively, pendingStartSeen;
        private int hostSeed, sessionSeedCache, lastFollowedFloor;
        private float startLoadTimer = -1f, followLoadTimer = -1f;

        internal bool LeftNatively { get { return localSessionLeftNatively; } }
        internal bool StartPending { get { return pendingStartSeen; } }
        internal int HostSeed { get { return hostSeed; } }
        internal int ReceivedSeed { get { return sessionSeedCache; } }
        internal int FollowedFloor { get { return lastFollowedFloor; } }
        internal float StartDelay { get { return startLoadTimer; } }
        internal float FollowDelay { get { return followLoadTimer; } }

        internal void SilenceNativeLeave() { localSessionLeftNatively = true; }
        internal void ReleaseNativeLeave() { localSessionLeftNatively = false; }
        internal void AdoptHostSeed(int seed) { hostSeed = seed; }
        internal void AcceptFloorSeed(int seed) { sessionSeedCache = seed; }
        internal void ForgetFollowedFloor() { lastFollowedFloor = 0; }
        internal void RecordFollowedFloor(int floor) { lastFollowedFloor = floor; }
        internal void WaitForStart() { pendingStartSeen = true; }
        internal void ConsumeStart() { pendingStartSeen = false; }

        internal void ClaimPendingFloor(int floor)
        {
            ConsumeStart();
            RecordFollowedFloor(floor);
        }

        internal void BeginClientEpoch()
        {
            ForgetFollowedFloor();
            CloseFollowWindow();
            ConsumeStart();
        }

        internal void CancelPendingLoads()
        {
            pendingStartSeen = false;
            followLoadTimer = startLoadTimer = -1f;
        }

        internal void RestoreCheckpointClocks()
        {
            startLoadTimer = followLoadTimer = -1f;
            pendingStartSeen = false;
        }

        internal void ScheduleHostStart(bool nativeOrFrozen) { startLoadTimer = nativeOrFrozen ? -1f : 2f; }
        internal void FinishStartLoad() { startLoadTimer = -1f; }
        internal void ScheduleFollowRetry() { followLoadTimer = 1.5f; }
        internal void OpenDescriptorWindow() { followLoadTimer = 0f; }
        internal void CloseFollowWindow() { followLoadTimer = -1f; }

        internal void TickStartDelay(float dt)
        {
            startLoadTimer = UnityEngine.Mathf.Max(0f, startLoadTimer - dt);
        }

        internal void TickLegacyFollowDelay(float dt)
        {
            followLoadTimer = UnityEngine.Mathf.Max(0f, followLoadTimer - dt);
        }

        internal void TickDescriptorDelay(float dt)
        {
            followLoadTimer = EtgMultiplayerPlugin.FloorWindowState.Decay(followLoadTimer, dt);
        }

        internal void CompleteNativeFollow(bool descriptorMatches)
        {
            followLoadTimer = EtgMultiplayerPlugin.FloorWindowState.Complete(followLoadTimer, descriptorMatches);
        }
    }
}
