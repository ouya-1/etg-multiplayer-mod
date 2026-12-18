namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private readonly SessionAuthorityCore sessionAuthority = new SessionAuthorityCore();

        // Preserve the original difficulty-test visibility of the Mod/heartbeat aliases.
#if !ETGM_DIFFICULTY_OFFLINE_TEST
        private bool sessionStarted { get { return sessionAuthority.SessionStarted; } }
        private bool hosting { get { return sessionAuthority.Hosting; } }
        private int hostFloorCounter { get { return sessionAuthority.HostFloorCounter; } }
        private byte mySlot { get { return sessionAuthority.MySlot; } }
        private int myFloor { get { return sessionAuthority.MyFloor; } }
#endif
        private uint sessionEpoch { get { return sessionAuthority.SessionEpoch; } }

        private const int IdentityAnnouncementSize = IdentityAnnouncementAdmission.Size;
        private readonly IdentityAnnouncementAdmission.State identityAdmission = new IdentityAnnouncementAdmission.State();

        // Existing packet, roster and visual consumers keep reading this plugin's state.
        private System.Guid identityAnnouncementWire { get { return identityAdmission.Wire; } }
        private IdentityAnnouncementCursor[] identityAnnouncements { get { return identityAdmission.Cursors; } }
        private uint[] retiredIdentityBindings { get { return identityAdmission.Retired; } }
        private IdentityAnnouncementAdmission.IdentityAnnouncementSequenceCore identityAnnouncementSequenceCore { get { return identityAdmission.Sequence; } }
        private IdentityRosterCore identityRosterCore { get { return identityAdmission.Roster; } }

        private void ResetIdentityAnnouncements()
        {
            identityAdmission.Reset(System.Guid.Empty, rosterAnnouncements);
        }

        private bool EnsureIdentityAnnouncementNamespace()
        {
            return IdentityAnnouncementAdmission.EnsureNamespace(identityAdmission, wireSessionId, rosterAnnouncements);
        }

        private static bool IsCompleteIdentityPacket(byte[] packet)
        {
            return IdentityAnnouncementAdmission.IsCompletePacket(packet);
        }

        private bool RemoteIdentityAdmitted(int slot, uint binding, Peer player)
        {
            return IdentityAnnouncementAdmission.Admitted(new IdentityAnnouncementAccess(this), slot, binding, player);
        }

        private void RetireRemoteIdentity(int slot, Peer expected)
        {
            IdentityAnnouncementAdmission.Retire(new IdentityAnnouncementAccess(this), slot, expected);
        }

        private void HandleIdentityAnnouncement(byte[] packet, PeerHandle from)
        {
            IdentityAnnouncementAdmission.Handle(new IdentityAnnouncementAccess(this), packet, from);
        }

        // A value adapter reads the owner again after calls that can replace a connection or roster.
        internal struct IdentityAnnouncementAccess
        {
            private readonly EtgMultiplayerPlugin owner;
            internal IdentityAnnouncementAccess(EtgMultiplayerPlugin owner) { this.owner = owner; }

            internal const uint PacketMagic = Magic;
            internal const byte IdentityMessage = MsgIdentity, MaxCharacter = MaxLobbyCharacterIdentity, Revision = ProtocolRevision;
            internal const float Timeout = PeerTimeout;
            internal static System.Guid ReadId(byte[] packet, int offset) { return ReadParticipantId(packet, offset); }

            internal IdentityAnnouncementAdmission.State State { get { return owner.identityAdmission; } }
            internal System.Guid Wire { get { return owner.wireSessionId; } }
            internal uint Epoch { get { return owner.sessionStarted ? owner.sessionEpoch : 0u; } }
            internal bool Client { get { return owner.IsClient; } }
            internal bool Hosting { get { return owner.hosting; } }
            internal bool Started { get { return owner.sessionStarted; } }
            internal byte LocalSlot { get { return owner.mySlot; } }
            internal uint LocalBinding { get { return owner.localOriginBinding; } }
            internal PeerHandle Host { get { return owner.manualPeer; } }
            internal System.Collections.Generic.Dictionary<PeerHandle, Peer> Peers { get { return owner.peers; } }
            internal System.Collections.Generic.Dictionary<int, Peer> Players { get { return owner.remotePlayers; } }
            internal RosterAnnouncementLedgerCore Announcements { get { return owner.rosterAnnouncements; } }
            internal uint RosterEpoch { get { return owner.lastRosterEpoch; } }
            internal uint RosterRevision { get { return owner.lastRosterRevision; } }

            internal void RemovePlayer(int slot) { owner.RemoveRemotePlayer(slot); }
            internal void ClearReceipts(int slot) { owner.ClearActiveItemSlotReceipts(slot); }
            internal void RetireAnswers(int slot, System.Guid incarnation) { owner.RetireActiveItemAnswersForRebind(slot, incarnation); }
            internal void MarkReceived()
            {
                owner.connectionState.ResetSinceLastRx();
                owner.connectionState.SetLinkWithError(LinkState.Connected, "");
            }
            internal void ResetReadiness() { owner.ResetLobbyReadiness(); }
            internal void Log(string message) { owner.LogBoth(message); }
            internal byte[] Build(int slot, byte character, System.Guid participant) { return owner.BuildIdentityPacket(slot, character, participant); }
            internal void Send(byte[] packet, PeerHandle to) { owner.SendTo(packet, to); }
        }
    }
}
