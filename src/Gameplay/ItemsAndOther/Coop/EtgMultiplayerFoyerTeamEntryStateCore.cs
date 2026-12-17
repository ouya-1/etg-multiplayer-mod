namespace EtgMultiplayer
{
    internal sealed class FoyerTeamEntryStateCore
    {
        private bool teamEntryCommitted;
        private float teamLeaveConfirmUntil;
        private bool teamRoomJoined;
        private int teamOwnSlot;

        internal bool Committed { get { return teamEntryCommitted; } }
        internal float LeaveConfirmUntil { get { return teamLeaveConfirmUntil; } }
        internal bool RoomJoined { get { return teamRoomJoined; } }
        internal int OwnSlot { get { return teamOwnSlot; } }

        internal void JoinRoom(int localSlot)
        {
            teamRoomJoined = true;
            teamOwnSlot = localSlot;
        }

        internal void ObserveClientSlot(int assignedSlot)
        {
            if (assignedSlot > 0) teamOwnSlot = assignedSlot;
        }

        internal void CommitEntry() { teamEntryCommitted = true; }

        internal void BeginLeaveConfirmation(float unscaledTime)
        {
            teamLeaveConfirmUntil = unscaledTime + 3f;
        }

        // Editing rules revokes character selection without leaving the room.
        internal void RevokeEntry() { teamEntryCommitted = false; }

        internal void ResetForLobbyReturn()
        {
            RevokeEntry();
            teamLeaveConfirmUntil = 0f;
            teamRoomJoined = false;
            teamOwnSlot = 0;
        }
    }
}
