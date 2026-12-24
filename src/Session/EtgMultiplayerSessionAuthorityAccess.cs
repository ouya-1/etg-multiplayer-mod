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
            retiredProjectileOrigins.Clear(); retiredProjectileOrder.Clear();
            retiredProjectileWire=System.Guid.Empty; retiredProjectileEpoch=0;
            identityAdmission.Reset(System.Guid.Empty, rosterAnnouncements);
        }

        private bool EnsureIdentityAnnouncementNamespace()
        {
            return IdentityAnnouncementAdmission.EnsureNamespace(identityAdmission, wireSessionId, rosterAnnouncements);
        }

        private static bool IsCompleteIdentityPacket(byte[] packet)
        {
            return IdentityAnnouncementWire.IsCompletePacket(packet, MsgIdentity, MaxPeers, MaxLobbyCharacterIdentity);
        }

        private bool RemoteIdentityAdmitted(int slot, uint binding, Peer player)
        {
            return IdentityAnnouncementAdmission.Admitted(new IdentityAnnouncementAccess(this), slot, binding, player);
        }

        // Record exact, admitted departures: the roster watermark alone also spans IDs from other slots.
        private readonly System.Collections.Generic.HashSet<ulong> retiredProjectileOrigins=new System.Collections.Generic.HashSet<ulong>();
        private readonly System.Collections.Generic.Queue<ulong> retiredProjectileOrder=new System.Collections.Generic.Queue<ulong>();
        static partial void CheckProjectileRecipient(Peer peer,float timeout,ref bool ready)
        { ready=peer!=null && peer.assignedSlot>0 && peer.contentVerified && !peer.recoveryRequired && !peer.transportRecoveryPending && peer.lastRx<timeout; }
        private System.Guid retiredProjectileWire;
        private uint retiredProjectileEpoch;
        partial void LookupRetiredProjectile(int slot,ulong binding,ref bool retired)
        {
            retired = IsClient && slot>=0 && slot<=MaxPeers && slot!=mySlot && binding!=0 && binding<=uint.MaxValue
                && retiredProjectileWire==wireSessionId && retiredProjectileEpoch==sessionEpoch
                && retiredProjectileOrigins.Contains(((ulong)(uint)slot<<32)|binding);
        }
        private void RetireRemoteIdentity(int slot, Peer expected)
        {
            uint prior = slot>=0 && slot<retiredIdentityBindings.Length ? retiredIdentityBindings[slot] : 0;
            IdentityAnnouncementAdmission.Retire(new IdentityAnnouncementAccess(this), slot, expected);
            if (!IsClient || slot<0 || slot>=retiredIdentityBindings.Length || retiredIdentityBindings[slot]==prior) return;
            var cursor=identityAnnouncements[slot];
            if(cursor==null || cursor.wire!=wireSessionId || cursor.epoch!=sessionEpoch || cursor.binding!=retiredIdentityBindings[slot]) return;
            if(retiredProjectileWire!=wireSessionId || retiredProjectileEpoch!=sessionEpoch)
            { retiredProjectileOrigins.Clear(); retiredProjectileOrder.Clear(); retiredProjectileWire=wireSessionId; retiredProjectileEpoch=sessionEpoch; }
            ulong key=((ulong)(uint)slot<<32)|cursor.binding;
            if (retiredProjectileOrigins.Add(key)) {
                retiredProjectileOrder.Enqueue(key);
                if (retiredProjectileOrder.Count>AuthoredAudioDeliverySender.Capacity)
                    retiredProjectileOrigins.Remove(retiredProjectileOrder.Dequeue());
            }
        }

        private void HandleIdentityAnnouncement(byte[] packet, PeerHandle from)
        {
            IdentityAnnouncementAdmission.Handle(new IdentityAnnouncementAccess(this), packet, from);
        }

        // Keep reflection-facing fields and their initialization order on the original owner.
        private System.Guid participantId;
        private readonly RunIdentityHelloStateCore runIdentityHello = new RunIdentityHelloStateCore();
        private readonly System.Collections.Generic.Dictionary<System.Guid, Peer> participants = new System.Collections.Generic.Dictionary<System.Guid, Peer>();
        private readonly WireSessionAdmissionIdentityCore.State wireAdmission = new WireSessionAdmissionIdentityCore.State();
        private System.Guid wireSessionId { get { return wireAdmission.WireSessionId; } }
        private long wireSessionHolders;
        private readonly OriginBindingTable originBindings = new OriginBindingTable();
        private System.Guid localIncarnationId;
        private uint connectionNonce;
        private uint localOriginBinding;
        private System.Guid runId { get { return runIdentityHello.RunId; } }
        private readonly RecoveryReadiness recoveryReadiness = new RecoveryReadiness();
        private CompatPickupWireMap pickupWireMap;
        private readonly EtgMultiplayer.ParticipantIdentityFlow.IdentityTailState identityTailState = new EtgMultiplayer.ParticipantIdentityFlow.IdentityTailState();
        private uint contentFingerprint;
        private bool contentGateReadyLogged;
        private long contentManifestRejections { get { return wireAdmission.ContentManifestRejections; } }
        private long contentManifestMatches, contentManifestDeferred;
        private long contentManifestHeldBack;
        private long protocolMismatchRejects { get { return wireAdmission.ProtocolMismatchRejects; } }
        private const byte MsgHello = EtgMultiplayer.ParticipantIdentityFlow.MsgHello;
        private const byte HelloRequesterBoundBlankAck = EtgMultiplayer.ParticipantIdentityFlow.HelloRequesterBoundBlankAck;
        private const byte ProtocolRevision = EtgMultiplayer.ParticipantIdentityFlow.ProtocolRevision;
        private const float ContentPrewarmRetrySeconds = EtgMultiplayer.ParticipantIdentityFlow.ContentPrewarmRetrySeconds;
        private static class IdentityWireBits
        {
            public static void Write(byte[] data, int at, uint value) { EtgMultiplayer.ParticipantIdentityFlow.IdentityWireBits.Write(data, at, value); }
            public static void Write(byte[] data, int at, int value) { EtgMultiplayer.ParticipantIdentityFlow.IdentityWireBits.Write(data, at, value); }
        }

        internal static System.Guid DeriveGuid(string material) { return EtgMultiplayer.ParticipantIdentityFlow.DeriveGuid(material); }
        private void BeginWireSession() { EtgMultiplayer.ParticipantIdentityFlow.BeginWireSession(new ParticipantIdentityPort(this)); }
        private void EnsureWireSession() { EtgMultiplayer.ParticipantIdentityFlow.EnsureWireSession(new ParticipantIdentityPort(this)); }
        private bool AcceptWireSession(System.Guid candidate) { return EtgMultiplayer.ParticipantIdentityFlow.AcceptWireSession(new ParticipantIdentityPort(this), candidate); }
        private System.Guid EnsureLocalIncarnation() { return EtgMultiplayer.ParticipantIdentityFlow.EnsureLocalIncarnation(new ParticipantIdentityPort(this)); }
        private void RotateLocalIncarnation(string reason) { EtgMultiplayer.ParticipantIdentityFlow.RotateLocalIncarnation(new ParticipantIdentityPort(this), reason); }
        private uint LocalOriginBinding() { return EtgMultiplayer.ParticipantIdentityFlow.LocalOriginBinding(new ParticipantIdentityPort(this)); }
        private uint BindPeerOrigin(Peer peer) { return EtgMultiplayer.ParticipantIdentityFlow.BindPeerOrigin(new ParticipantIdentityPort(this), peer); }
        private void ReleasePeerOrigin(Peer peer) { EtgMultiplayer.ParticipantIdentityFlow.ReleasePeerOrigin(new ParticipantIdentityPort(this), peer); }
        private void InitializeParticipantIdentity() { EtgMultiplayer.ParticipantIdentityFlow.InitializeParticipantIdentity(new ParticipantIdentityPort(this)); }
        private void ApplyPortScopedIdentity() { EtgMultiplayer.ParticipantIdentityFlow.ApplyPortScopedIdentity(new ParticipantIdentityPort(this)); }
        private static System.Guid ReadParticipantId(byte[] packet, int offset) { return EtgMultiplayer.ParticipantIdentityFlow.ReadParticipantId(packet, offset); }
        private byte[] BuildIdentityPacket(int slot, byte character, System.Guid identity) { return EtgMultiplayer.ParticipantIdentityFlow.BuildIdentityPacket(new ParticipantIdentityPort(this), slot, character, identity); }
        private void TickParticipantHello(float dt) { EtgMultiplayer.ParticipantIdentityFlow.TickParticipantHello(new ParticipantIdentityPort(this), dt); }
        private void NoteContentDeferral(string side) { EtgMultiplayer.ParticipantIdentityFlow.NoteContentDeferral(new ParticipantIdentityPort(this), side); }
        private uint LocalContentFingerprint() { return EtgMultiplayer.ParticipantIdentityFlow.LocalContentFingerprint(new ParticipantIdentityPort(this)); }
        private void TickContentPrewarm() { EtgMultiplayer.ParticipantIdentityFlow.TickContentPrewarm(new ParticipantIdentityPort(this)); }
        private void HandleParticipantHello(byte[] packet, PeerHandle endpoint) { EtgMultiplayer.ParticipantIdentityFlow.HandleParticipantHello(new ParticipantIdentityPort(this), packet, endpoint); }
        private byte[] BuildSlotAssignment(Peer peer) { return EtgMultiplayer.ParticipantIdentityFlow.BuildSlotAssignment(new ParticipantIdentityPort(this), peer); }
        private bool ParticipantSlotReserved(int slot) { return EtgMultiplayer.ParticipantIdentityFlow.ParticipantSlotReserved(new ParticipantIdentityPort(this), slot); }
        private int OccupiedRunSeats() { return EtgMultiplayer.ParticipantIdentityFlow.OccupiedRunSeats(new ParticipantIdentityPort(this)); }
        private bool RecoveryIdentityMatches(bool client, int slot, System.Guid wire, System.Guid run, System.Guid participant, uint epoch, uint binding) { return EtgMultiplayer.ParticipantIdentityFlow.RecoveryIdentityMatches(new ParticipantIdentityPort(this), client, slot, wire, run, participant, epoch, binding); }
        private System.Guid ParticipantForSlot(int slot) { return EtgMultiplayer.ParticipantIdentityFlow.ParticipantForSlot(new ParticipantIdentityPort(this), slot); }
        private string ParticipantSlots() { return EtgMultiplayer.ParticipantIdentityFlow.ParticipantSlots(new ParticipantIdentityPort(this)); }
        private void ResetParticipantRun() { EtgMultiplayer.ParticipantIdentityFlow.ResetParticipantRun(new ParticipantIdentityPort(this)); }

        // A value port retains no snapshots and allocates no per-tick delegates.
        internal struct ParticipantIdentityPort
        {
            private readonly EtgMultiplayerPlugin owner;
            internal ParticipantIdentityPort(EtgMultiplayerPlugin owner) { this.owner = owner; }
            internal System.Guid participantId { get { return owner.participantId; } set { owner.participantId = value; } }
            internal System.Guid localIncarnationId { get { return owner.localIncarnationId; } set { owner.localIncarnationId = value; } }
            internal System.Guid runId { get { return owner.runId; } }
            internal System.Guid wireSessionId { get { return owner.wireSessionId; } }
            internal System.Guid admissionAttemptId { get { return owner.admissionAttemptId; } }
            internal System.Guid connectionProcessId { get { return owner.connectionProcessId; } }
            internal uint connectionNonce { get { return owner.connectionNonce; } set { owner.connectionNonce = value; } }
            internal System.Guid hostMeshLegacyWire { get { return owner.hostMeshLegacyWire; } set { owner.hostMeshLegacyWire = value; } }
            internal uint localOriginBinding { get { return owner.localOriginBinding; } }
            internal uint sessionEpoch { get { return owner.sessionEpoch; } }
            internal uint lastRosterRevision { get { return owner.lastRosterRevision; } }
            internal uint rosterRevision { get { return owner.rosterRevision; } }
            internal uint contentFingerprint { get { return owner.contentFingerprint; } set { owner.contentFingerprint = value; } }
            internal long wireSessionHolders { get { return owner.wireSessionHolders; } set { owner.wireSessionHolders = value; } }
            internal long contentManifestHeldBack { get { return owner.contentManifestHeldBack; } set { owner.contentManifestHeldBack = value; } }
            internal long contentManifestDeferred { get { return owner.contentManifestDeferred; } set { owner.contentManifestDeferred = value; } }
            internal long contentManifestMatches { get { return owner.contentManifestMatches; } set { owner.contentManifestMatches = value; } }
            internal bool IsClient { get { return owner.IsClient; } }
            internal bool hosting { get { return owner.hosting; } }
            internal bool sessionStarted { get { return owner.sessionStarted; } }
            internal bool TransportReady { get { return owner.TransportReady; } }
            internal bool contentGateReadyLogged { get { return owner.contentGateReadyLogged; } set { owner.contentGateReadyLogged = value; } }
            internal bool authoredAudioSackEnabled { get { return owner.authoredAudioSackEnabled; } set { owner.authoredAudioSackEnabled = value; } }
            internal bool lobbyReturning { get { return owner.lobbyReturning; } }
            internal bool lobbyGameplayBegun { get { return owner.lobbyGameplayBegun; } }
            internal bool teamEntryCommitted { get { return owner.teamEntryCommitted; } }
            internal float sinceLastRx { get { return owner.sinceLastRx; } }
            internal float connectionRetryTimer { get { return owner.connectionRetryTimer; } set { owner.connectionRetryTimer = value; } }
            internal float PeerTimeout { get { return EtgMultiplayerPlugin.PeerTimeout; } }
            internal int boundPort { get { return owner.boundPort; } }
            internal int connectionRetryCount { get { return owner.connectionRetryCount; } set { owner.connectionRetryCount = value; } }
            internal string RetryTarget { get { return owner.manualPeer.endpoint != null && owner.udpTransport != null
                ? owner.udpTransport.DescribeLink(owner.manualPeer) : owner.manualPeer.ToString(); } }
            internal int MaxPeers { get { return EtgMultiplayerPlugin.MaxPeers; } }
            internal int IdentityAnnouncementSize { get { return EtgMultiplayerPlugin.IdentityAnnouncementSize; } }
            internal int PacketSize { get { return EtgMultiplayerPlugin.PacketSize; } }
            internal byte mySlot { get { return owner.mySlot; } }
            internal byte MaxLobbyCharacterIdentity { get { return EtgMultiplayerPlugin.MaxLobbyCharacterIdentity; } }
            internal byte MsgIdentity { get { return EtgMultiplayerPlugin.MsgIdentity; } }
            internal byte MsgSlotAssign { get { return EtgMultiplayerPlugin.MsgSlotAssign; } }
            internal byte MsgReject { get { return EtgMultiplayerPlugin.MsgReject; } }
            internal byte RejectReasonProtocol { get { return EtgMultiplayerPlugin.RejectReasonProtocol; } }
            internal byte RejectReasonContentManifest { get { return EtgMultiplayerPlugin.RejectReasonContentManifest; } }
            internal byte lobbyStage { get { return owner.lobbyStage; } }
            internal byte lobbyLoadMembers { get { return owner.lobbyLoadMembers; } }
            internal EtgMultiplayer.PeerHandle manualPeer { get { return owner.manualPeer; } }
            internal EtgMultiplayer.LinkState link { get { return owner.link; } }
            internal EtgMultiplayer.WireSessionAdmissionIdentityCore.State wireAdmission { get { return owner.wireAdmission; } }
            internal EtgMultiplayer.OriginBindingTable originBindings { get { return owner.originBindings; } }
            internal EtgMultiplayer.RunIdentityHelloStateCore runIdentityHello { get { return owner.runIdentityHello; } }
            internal EtgMultiplayer.CompatPickupWireMap pickupWireMap { get { return owner.pickupWireMap; } set { owner.pickupWireMap = value; } }
            internal EtgMultiplayer.ParticipantIdentityFlow.IdentityTailState identityTailState { get { return owner.identityTailState; } }
            internal EtgMultiplayer.IdentityAnnouncementAdmission.IdentityAnnouncementSequenceCore identityAnnouncementSequenceCore { get { return owner.identityAnnouncementSequenceCore; } }
            internal Gun[] stockShadowGuns { get { return EtgMultiplayerPlugin.stockShadowGuns; } }
            internal System.Collections.Generic.HashSet<System.Guid> lobbyRemovedIdentities { get { return owner.lobbyRemovedIdentities; } }
            internal System.Collections.Generic.HashSet<string> lobbyRemovedSteamIds { get { return owner.lobbyRemovedSteamIds; } }
            internal System.Collections.Generic.Dictionary<EtgMultiplayer.PeerHandle, Peer> peers { get { return owner.peers; } }
            internal System.Collections.Generic.Dictionary<System.Guid, Peer> participants { get { return owner.participants; } }
            internal System.Collections.Generic.Dictionary<int, Peer> remotePlayers { get { return owner.remotePlayers; } }
            internal EtgMultiplayer.RosterAnnouncementLedgerCore rosterAnnouncements { get { return owner.rosterAnnouncements; } }
            internal void NoteUnexpectedSteamPeer() { owner.NoteUnexpectedSteamPeer(); }
            internal EtgMultiplayer.CompositeHostTransport hybridHostTransport { get { return owner.hybridHostTransport; } }
            internal EtgMultiplayer.ITransport activeTransport { get { return owner.activeTransport; } }
            internal PlayerShotProductionTarget[] playerShotAcceptedRecipients { get { return owner.playerShotAcceptedRecipients; } }
            internal BepInEx.Configuration.ConfigFile Config { get { return owner.Config; } }
            internal void ResetGoopWireSession() { owner.ResetGoopWireSession(); }
            internal void ClearGoopState() { owner.ClearGoopState(); }
            internal void ClearSlotVitalsEquipment(int slot) { owner.ClearSlotVitalsEquipment(slot); }
            internal void LogBoth(string msg) { owner.LogBoth(msg); }
            internal void RetireCoinAnnounceWindow(System.Guid participant, System.Guid incarnation) { owner.RetireCoinAnnounceWindow(participant, incarnation); }
            internal void RetirePlayerShotPeer(Peer peer) { owner.RetirePlayerShotPeer(peer); }
            internal bool EnsureIdentityAnnouncementNamespace() { return owner.EnsureIdentityAnnouncementNamespace(); }
            internal Peer FindPeerBySlot(int slot) { return owner.FindPeerBySlot(slot); }
            internal byte[] BuildPacket(byte message, byte slot, UnityEngine.Vector3 pos, byte identity) { return EtgMultiplayerPlugin.BuildPacket(message, slot, pos, identity); }
            internal bool PeerSendable(EtgMultiplayer.PeerHandle peer) { return owner.PeerSendable(peer); }
            internal void SendTo(byte[] packet, EtgMultiplayer.PeerHandle destination) { owner.SendTo(packet, destination); }
            internal bool IsSteamPeerHandle(EtgMultiplayer.PeerHandle endpoint) { return owner.IsSteamPeerHandle(endpoint); }
            internal string SteamIdOfPeer(EtgMultiplayer.PeerHandle endpoint) { return owner.SteamIdOfPeer(endpoint); }
            internal void QueueLobbyRemoval(System.Guid identity, System.Guid attempt, EtgMultiplayer.PeerHandle endpoint, int slot, bool rejection) { owner.QueueLobbyRemoval(identity, attempt, endpoint, slot, rejection); }
            internal bool MidRunJoinAllowedInCurrentScene() { return owner.MidRunJoinAllowedInCurrentScene(); }
            internal int NextFreeSlot() { return owner.NextFreeSlot(); }
            internal bool BindSteamParticipant(EtgMultiplayer.PeerHandle endpoint, System.Guid identity, int slot) { return owner.BindSteamParticipant(endpoint, identity, slot); }
            internal void ReleaseSteamParticipant(System.Guid identity) { owner.ReleaseSteamParticipant(identity); }
            internal void NoteMidRunJoinAdmitted(int slot) { owner.NoteMidRunJoinAdmitted(slot); }
            internal void CloseHostPeer(EtgMultiplayer.PeerHandle endpoint, string reason) { owner.CloseHostPeer(endpoint, reason); }
            internal void RemovePeerAndRetire(EtgMultiplayer.PeerHandle endpoint) { owner.RemovePeerAndRetire(endpoint); }
            internal void DiscardConnectionWork(Peer peer) { owner.DiscardConnectionWork(peer); }
            internal void CaptureDrillParticipantPosition(Peer peer) { owner.CaptureDrillParticipantPosition(peer); }
            internal void MarkHostChestCarriesAwaitingRebind(int slot) { owner.MarkHostChestCarriesAwaitingRebind(slot); }
            internal void RetireActiveItemAnswersForRebind(int slot, System.Guid incarnation) { owner.RetireActiveItemAnswersForRebind(slot, incarnation); }
            internal void ForceRetirePlayerShotSlot(int slot) { owner.ForceRetirePlayerShotSlot(slot); }
            internal bool HostAllowsNoJournalFallback(System.Guid identity) { return owner.HostAllowsNoJournalFallback(identity); }
            internal void RemoveRemotePlayer(int slot) { owner.RemoveRemotePlayer(slot); }
            internal void ClearLobbyHoldAndResend(int slot) { owner.ClearLobbyHoldAndResend(slot); }
            internal PlayerShotProductionTarget CapturePlayerShotTarget(Peer peer) { return owner.CapturePlayerShotTarget(peer); }
            internal bool SamePlayerShotTarget(PlayerShotProductionTarget first, PlayerShotProductionTarget second) { return EtgMultiplayerPlugin.SamePlayerShotTarget(first, second); }
            internal void BroadcastRoster() { owner.BroadcastRoster(); }
            internal bool LobbySeatHeld(int slot) { return owner.LobbySeatHeld(slot); }
            internal void ClearLocalAttempts() { owner.localAdrenalineAttempts.Clear(); }
            internal void ReleaseAttempts(uint binding)
            {
                foreach (AdrenalineRoomState state in owner.adrenalineRooms.Values) state.RemoteAttempts.Remove(binding);
            }
            internal void ResetCheckpoint() { owner.checkpointHandoff.ResetParticipantRun(); }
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
