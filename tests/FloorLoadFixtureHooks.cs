using System;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private delegate bool FloorFixturePrefix(ref bool state);
#if DEFERRED_FIXTURE_FLOOR_ADMISSION
        private FloorDescriptor pendingRecoveryFloor;
        private Guid pendingRecoveryFloorWire;
        private PeerHandle pendingRecoveryFloorPeer;
#endif

        private static bool SimulateNativeFloorLoad(FloorFixturePrefix prefix, Action<bool> native, out bool state)
        {
            state = false;
            Exception failure = null;
            try
            {
                bool ran = prefix(ref state);
                if (ran) native(state);
                LoadCustomLevelPostfix(state);
                return ran;
            }
            catch (Exception error) { failure = error; throw; }
            finally
            {
#if NATIVE_FLOOR_FINALIZER
                NativeFloorLoadFinalizer(state, failure);
#endif
            }
        }

        private void DispatchFixtureFloorDescriptor(byte[] packet)
        {
            AcceptFloorDescriptor(packet);
#if DEFERRED_FIXTURE_FLOOR_ADMISSION
            TickRecoveryFloor();
#endif
        }
    }
}

#if FLOOR_READINESS_FIXTURE_BOUNDARIES
public partial class GameManager
{
    public static bool IsCoopPast, IsGunslingerPast;
    public int LastShortcutFloorLoaded;
    public bool IsLoadingFirstShortcutFloor;
    public enum LevelOverrideState { NONE, END_TIMES }
    public LevelOverrideState CurrentLevelOverrideState;
}

public sealed class GameStatsManager
{
    public static readonly GameStatsManager Instance = new GameStatsManager();
    public bool rainbowRunToggled;
}

public sealed class GameUIRoot
{
    public static GameUIRoot Instance;
    public bool MetalGearActive;
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const string FoyerLobbyInput = "etgm-foyer-lobby", PastSceneInput = "etgm-host-past-scene",
            PersonalPauseSource = "etgm_personal_pause";
        private bool clonePreparationPending, clientRecoveryApplied, clientRecoveryArkFactoryReset, personalPauseActive;
        private bool clientHotJoinWarpPending;
        private int clientHotJoinWarpFloor;
        private Guid runId, runBranchId;
        private byte teamCloneSlot;
        private PlayerController personalPausePlayer;
        private readonly System.Collections.Generic.List<byte[]> recoveryReceiveQueue = new System.Collections.Generic.List<byte[]>();
        private sealed class FixtureContinueFloor { public FloorDescriptor floor; }
        private FixtureContinueFloor continuingHostCheckpoint;
        private bool RatMazeBaselineReady { get { return true; } }
        private bool FlushRecoveryWrites(bool captureClient = true) { return true; }
        private static void RequireRecovery(bool valid, string message) { if (!valid) throw new InvalidOperationException(message); }
        private void NotifyHostCustomLevelLoadedForSequentialPast(string scene) { }
        private void ResetHeartStorageFloor() { }
        private void ResetHeartStorageSession() { }
        private void CapturePreArkLoadoutSnapshot() { }
        private void ResetArkPlayer(PlayerController player, byte mode) { }
        private void ResetSequentialPastQueue() { }
        private void ResetIncomeState() { }
        private void SendHeartStorageFull() { }
        private void BeginDrillRoomReplay(Peer peer) { }
        private void ReplayMeduziCorpseTerminals(PeerHandle peer) { }
        private void ReplayRatBossRoomStateTo(PeerHandle peer) { }
        private void ReplayDoorLockSnapshotsTo(PeerHandle peer) { }
        private void ReplayParallelPunchoutTo(PeerHandle peer) { }
        private void ReplayCompatPersistentVisualsTo(PeerHandle peer) { }
        private void ReplayCompatChestReconnectSnapshotsTo(PeerHandle peer) { }
        private void ClearBossRevival() { }
        private void ClearChestRevival() { }
        private void ClearCookieRevival() { }
        private void SetCoopChestMode(bool enabled) { }
        private void ClearHeroSacrifice() { }
        private void StartCoroutine(System.Collections.IEnumerator routine) { while (routine.MoveNext()) { } }
        private System.Collections.IEnumerator PrepareLocalClone(int floor, byte slot) { yield break; }
        private void BeginLocalClone(int floor, byte selected) { }
        private void CancelLocalClone() { }
    }
}
#endif
