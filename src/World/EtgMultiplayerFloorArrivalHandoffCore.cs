namespace EtgMultiplayer
{
    internal sealed class FloorArrivalHandoffCore
    {
        private int cachedParadoxInfiniteStarterGunId = -1;
        private bool hasPendingRoomSeal, lobbyGameplayBeginSeen;
        private byte lobbyLoadMembers, pendingArkReset;
        private float lobbyLoadDeadline, lobbyLoadStartedAt;
        private int nativeFloorLoadDepth;

        internal int StarterGunId { get { return cachedParadoxInfiniteStarterGunId; } }
        internal byte LobbyMembers { get { return lobbyLoadMembers; } }
        internal bool GameplayBeginSeen { get { return lobbyGameplayBeginSeen; } }
        internal float LobbyDeadline { get { return lobbyLoadDeadline; } }
        internal float LobbyStartedAt { get { return lobbyLoadStartedAt; } }
        internal int NativeLoadDepth { get { return nativeFloorLoadDepth; } }
        internal byte ArkReset { get { return pendingArkReset; } }

        internal void OpenHostLobby(byte members, float now)
        {
            lobbyLoadMembers = FoyerLobbyRules.Count(members) < 2 ? (byte)0 : members;
            OpenLobbyWindow(now);
        }

        internal void RestoreLobby(byte admittedMembers, int localSlot, float now)
        {
            // The descriptor admission gate already validated the frozen membership.
            lobbyLoadMembers = admittedMembers;
            lobbyGameplayBeginSeen = localSlot > 0 && (admittedMembers & (1 << localSlot)) == 0;
            OpenLobbyWindow(now);
        }

        private void OpenLobbyWindow(float now)
        {
            lobbyLoadDeadline = now + 120f;
            lobbyLoadStartedAt = now;
        }

        internal void RetainReservedSeats(byte reserved) { lobbyLoadMembers &= reserved; }
        internal void ReleaseLobbySeats() { lobbyLoadMembers = 0; }
        internal void ObserveGameplayBegin() { lobbyGameplayBeginSeen = true; }
        internal void ForgetGameplayBegin() { lobbyGameplayBeginSeen = false; }
        // A descriptor reset retires the deadline, not the historical start time.
        internal void CloseLobbyWindow() { lobbyLoadDeadline = 0f; }

        internal void EnterNativeLoad() { nativeFloorLoadDepth++; }
        internal void FinishNativeLoad() { if (nativeFloorLoadDepth > 0) nativeFloorLoadDepth--; }
        internal void QueueArkReset(bool gunslinger) { pendingArkReset = gunslinger ? (byte)2 : (byte)1; }
        internal void ClearArkReset() { pendingArkReset = 0; }
        internal void ResetNativeHandoff() { nativeFloorLoadDepth = 0; ClearArkReset(); }

        internal void QueueRoomSeal() { hasPendingRoomSeal = true; }
        internal void DiscardRoomSeal() { hasPendingRoomSeal = false; }
        internal bool TakeRoomSeal()
        {
            if (!hasPendingRoomSeal) return false;
            DiscardRoomSeal();
            return true;
        }

        internal void RememberStarterGun(int id) { cachedParadoxInfiniteStarterGunId = id; }
        internal void ForgetPastStarterGun() { cachedParadoxInfiniteStarterGunId = -1; }
    }
}
