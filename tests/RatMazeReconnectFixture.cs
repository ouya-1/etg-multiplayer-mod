using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const int PacketSize = 24;
        private const byte MsgSlotAssign = 0x03;
        private const float PeerTimeout = 8f;
        private bool recoveryRuntimeEnabled = true, gunSoulWorldRecovering;
        private bool hasRosterRevision, clientTeamEntryGranted, fixtureRecoveryProtected;
        private uint sessionEpoch = 7, clientRecoveryCompletedEpoch, clientHostResumeCompletedEpoch;
        private uint localOriginBinding = 1, connectionNonce, clientReadyAdvertisedEpoch;
        private int blankTransactionCounter, clientReadyAdvertisedFloor;
        private byte lastSentIdentity, clientFloorWaitSlot;
        private float sinceLastRx, helloTimer;
        private string linkError;
        private enum LinkState { Connecting, Connected }
        private LinkState link;
        private Guid participantId = new Guid("11111111-2222-3333-4444-555555555555");
        private Guid wireSessionId = new Guid("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");
        private Guid admissionAttemptId, localIncarnationId, clientFloorWaitWire;
        private object gunSoulReset, clientRecoveryHandshake, pendingClientJournal, clientFloorWait;
        private readonly Dictionary<int, Peer> peers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly HashSet<int> coopSignals = new HashSet<int>(); // No HUD signals in this fixture.
        private readonly List<int> pendingDrillRoomEvents = new List<int>();
        private readonly List<int> pendingEnemyHits = new List<int>();
        private void ClearBossAssemblies() { }
        private void ClearPastScene() { }
        private void ClearPingSnapshot() { }
        private void ClearPlayerShotState() { }
        private void ClearCoopPastDuel() { }
        private void ClearSuperhotClock() { }
        private void ClearNetworkChallengeRooms() { }
        private void ClearRoomChallengePlaceables() { }
        private void ClearGhostCorpses() { }
        private bool personalPauseActive;
        private void EndPersonalBook() { }
        private void HandoffPersonalPause() { }
        private void ClearGhosts() { }
        private void ResetMidRunJoinState() { }
        private void ResetMapTeleportPending() { }
        private readonly List<int> originBindings = new List<int>();

        private static Guid ReadParticipantId(byte[] packet, int offset)
        {
            byte[] bytes = new byte[16];
            Array.Copy(packet, offset, bytes, 0, bytes.Length);
            return new Guid(bytes);
        }

        private void BeginGunSoulWorldRecovery() { gunSoulWorldRecovering = true; }
        private void ClearBossRevival() { }
        private void ClearChestRevival() { }
        private void ClearCookieRevival() { }
        private void SetCoopChestMode(bool enabled) { }
        private void ClearHeroSacrifice() { }
        private void RemoveRemotePlayer(int slot) { remotePlayers.Remove(slot); }
        private void ProtectForRecovery() { fixtureRecoveryProtected = true; }
        private void RotateLocalIncarnation(string reason) { connectionNonce++; }
        private void ClearStatusCrystals() { }
        private void ResetRemotePoseState(string reason) { }
        private void BeginRecoveryBarrier(string reason, ushort floor) { }
        private void LogBoth(string message) { }
    }
}
