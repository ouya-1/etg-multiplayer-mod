using System;
using System.Collections.Generic;
using System.Net;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
#if !ETGM_DIFFICULTY_OFFLINE_TEST
        // Cold binding only. Keep read access separate from cleanup authority: neither port
        // publishes the plugin, a mutable collection, or a snapshot of a seat/epoch.
        private IEtgSessionRoleView CreateSessionRoleView() { return new SessionRoleView(this); }
        private IEtgCleanupRoute CreateSessionCleanupRoute() { return new SessionCleanupRoute(this); }

        private sealed class SessionRoleView : IEtgSessionRoleView
        {
            private readonly EtgMultiplayerPlugin owner;
            internal SessionRoleView(EtgMultiplayerPlugin owner) { this.owner = owner; }

            public bool Hosting { get { return owner.hosting; } }
            public bool IsClient { get { return owner.IsClient; } }
            public bool IsConnected { get { return owner.link == LinkState.Connected; } }
            public bool SessionStarted { get { return owner.sessionStarted; } }
            public byte LocalSlot { get { return owner.mySlot; } }
            public uint SessionEpoch { get { return owner.sessionEpoch; } }
            public int LocalFloor { get { return owner.myFloor; } }
            public int HostFloorCounter { get { return owner.hostFloorCounter; } }
        }

        // These are replacement slots, never additional cleanup passes. The outer
        // entries keep peer identity, admission, generation and native teardown.
        private sealed class SessionCleanupRoute : IEtgCleanupRoute
        {
            private readonly EtgMultiplayerPlugin owner;
            internal SessionCleanupRoute(EtgMultiplayerPlugin owner) { this.owner = owner; }

            public void OnDisconnect()
            {
                // The client presentation slot inside DropConnection, not ClearPeerState.
                // Peer retirement, ghost-wait retention, timeout and host leave stay outside.
                if (owner.IsClient) owner.ClearClientLinkPresentation("disconnect");
            }

            public void OnRebind()
            {
                // After transport identity validation, bind and old-datagram retirement.
                if (!owner.IsClient) return;
                if (owner.sessionStarted && owner.recoveryRuntimeEnabled) owner.ResetCurrentClientForReconnect();
                else owner.ResetUnstartedClientForRebind();
            }

            public void OnFloorTransition()
            {
                // Contiguous in both accepted floor paths; do not infer a generation or
                // invoke PrepareCoopFloorLoad(null), which means a session reset.
                owner.ClearEnemies();
                owner.ResetMapTeleportPending();
            }

            public void OnDestroy()
            {
                // Contiguous segment of the Unity callback, not the callback itself.
                owner.ClearGhosts();
                owner.ClearEnemies();
                owner.ClearShadowPlayers();
                owner.stateCoalescer.Clear();
            }
        }
#endif

        private readonly PendingRemoteLeave pendingRemoteLeave = new PendingRemoteLeave();

        // The host waits for the same reward receipts before either a disconnect or a
        // connected return. The coroutine resumes the original path with the wait skipped.
        private bool DeferExitForRewardAcks(bool toFoyer)
        {
            return coopPastRewardExitWait.DeferIfPending(this, toFoyer);
        }

        private void NotifyManualPeerOfLeave(byte[] leave)
        {
            for (int attempt = 0; attempt < NativeLeaveSendCount; attempt++)
                SendTo(leave, manualPeer);
        }

        // Snapshot before resetting the run (and before any deferred Steam flush).
        private bool ShouldClearRunMidGameSave()
        {
            return PendingRemoteLeave.ShouldClearRunMidGameSave(sessionStarted, settlementPending,
                settlementFinalized, myFloor, hostFloorCounter);
        }

        // Only the two in-game exits to the main menu own the native save. Room
        // replacement, menu cancellation and a connected restart never come here.
        private void RetireSessionForMainMenu(bool clearRunMidGameSave, bool hostInitiated)
        {
            ReleaseRecoveryProtection();
            if (!hostInitiated) ResetSequentialPastQueue();
            ResetLocalSessionState();
            if (clearRunMidGameSave)
            {
                try
                {
                    SaveManager.DeleteCurrentSlotMidGameSave();
                    LogBoth(hostInitiated ? "Deleted multiplayer mid-game save on host-initiated exit."
                        : "Deleted multiplayer mid-game save on session exit.");
                }
                catch (Exception saveError)
                {
                    LogBoth("Failed to delete multiplayer mid-game save: " + saveError.Message);
                }
            }
            SteamSessionTeardown(hostInitiated ? "host-left" : "leave-multiplayer");
            connectionState.SetLinkError(hostInitiated ? "Host left the multiplayer session." : "");
        }

        private void HandleRemoteLeave()
        {
            if (!IsClient || leavingSession) return;
            pendingRemoteLeave.Capture(wireSessionId, sessionEpoch, manualPeer, peers);
        }

        // A failed write keeps the request bound to this exact session and peer.
        private bool TryConsumeRemoteLeave()
        {
            if (!pendingRemoteLeave.Pending || leavingSession) return false;
            if (!pendingRemoteLeave.IsCurrent(IsClient, wireSessionId, sessionEpoch, manualPeer, peers)) return false;
            if (pendingRemoteLeave.RemovalMessage != null && GameManager.HasInstance && GameManager.Instance.IsLoadingLevel) return false;
            if (Time.unscaledTime < pendingRemoteLeave.RetryAt) return false;
            if (!FlushRecoveryWrites(true, true))
            {
                pendingRemoteLeave.DeferUntil(Time.unscaledTime + RecoveryPersistSeconds);
                LogBoth("Host leave awaits recovery writes; session retained.");
                return false;
            }
            pendingRemoteLeave.Clear();
            return true;
        }

        private bool TickRemoteLeave()
        {
            string removal = pendingRemoteLeave.RemovalMessage;
            // 已确认移出后等待恢复日志落盘，期间不能走超时重连。
            if (!TryConsumeRemoteLeave()) return pendingRemoteLeave.RemovalMessage != null;
            LogBoth("Host requested cooperative leave.");
            if (Foyer.DoMainMenu && networkMenu != null)
            {
                CloseTeamRoom(removal ?? MenuText("The host disbanded the team.", "房主已解散队伍。"), false);
                return true;
            }
            bool clearRunMidGameSave = removal == null && ShouldClearRunMidGameSave();
            DumpFrameSeries();
            RetireSessionForMainMenu(clearRunMidGameSave, hostInitiated: true);
            if (removal != null) connectionState.SetLinkError(removal);
            if (GameManager.HasInstance && GameManager.Instance.IsPaused) GameManager.Instance.ForceUnpause();
            // Land on the multiplayer choose view like a self-initiated leave.
            if (GameManager.HasInstance)
            {
                GameManager.Instance.LoadMainMenu();
                sessionAdmission.RequestMenuReopenAfterLeave();
            }
            return true;
        }

        private const byte MsgRoster = 0x07;
        private const byte MsgReject = 0x08;
        // Reason byte [6]: 1 = session full, 2 = content manifest mismatch
        // (R5 plan 8.2.6, checked before any slot assignment).
        private const byte RejectReasonContentManifest = 2;
        // 4：协议版本不符。设计 §8 要求"版本/必要内容不符 → 分配席位前拒绝"，
        // 拒绝必须是明确回执，不能让对端只看到连接超时。
        private const byte RejectReasonProtocol = 4;
        // 0..10 are stock; 11..254 select local presentation only. 255 means unknown.
        private const byte MaxLobbyCharacterIdentity = 254;
        public long characterIdentityRejects;
        private long contentManifestRejectsReceived;
        private readonly RosterAnnouncementLedgerCore rosterAnnouncements = new RosterAnnouncementLedgerCore();
        private uint rosterRevision { get { return rosterAnnouncements.Revision; } }
        private const float PeerTimeout = 8f;
        private const float FloorLoadPeerTimeout = 30f;

        private float EffectivePeerTimeout(Peer peer)
        {
            if (!sessionStarted) return PeerTimeout;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            bool localLoading = (gm != null && gm.IsLoadingLevel)
                || Dungeonator.Dungeon.IsGenerating
                || (IsClient
                    ? (clientLoadingFloor != null || pendingStartSeen || followLoadTimer >= 0f)
                    : hostFloorLoading);
            if (localLoading) return FloorLoadPeerTimeout;
            if (!IsClient && hosting && peer != null && peer.loadedFloor != hostFloorCounter)
                return FloorLoadPeerTimeout;
            return PeerTimeout;
        }
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private int requestedListenPort;
        private uint lastRosterRevision;
        private uint lastRosterEpoch;
        private readonly SessionAdmissionTransitionsCore sessionAdmission = new SessionAdmissionTransitionsCore();
        private bool followingHostLoad { get { return sessionAdmission.FollowingHostLoad; } }

        private static bool IsPlayerPacket(byte type)
        {
            return type == MsgPlayerState || type == MsgHeartbeat || type == MsgIdentity;
        }

        // Older hosts ignore unknown Hello bits but check the exact online layout
        // on both Hello and SlotAssign. Include the required layout in both offers.
        private void StampSessionOffer(byte[] packet)
        {
            if (packet[4] == MsgHello)
            {
                packet[7] |= HelloBoundVisualPages;
                if (TeamEntryWire.AssociationTransportReady && admissionAttemptId != Guid.Empty)
                {
                    packet[7] |= TeamEntryWire.AssociationBit;
                    associatedMeshOfferAttempt = admissionAttemptId;
                }
            }
            else if (packet[4] == MsgSlotAssign && TeamEntryWire.CatalogOffset(packet) == TeamEntryWire.AssignmentSize + 1)
                playerMeshIdCursor.NonWrapping = true;
            CompatCatalogHello.Write(packet, packet.Length - CompatCatalogHello.TrailerBytes,
                pickupWireMap.CatalogStamp, pickupWireMap.LayoutStamp ^ BoundSessionLayoutMask);
        }

        private void HandleSessionHello(byte[] packet, PeerHandle from)
        {
            if (!hosting || IsClient) return;
            if (packet.Length != ContentManifest.HelloSize + CompatCatalogHello.TrailerBytes
                || (packet[7] & HelloBoundVisualPages) == 0)
            {
                wireAdmission.RejectProtocolMismatch();
                SendTo(BuildPacket(MsgReject, 0, Vector3.zero, RejectReasonProtocol), from);
                return;
            }
            // Decode the online stamp for the existing manifest/identity gate.
            packet[ContentManifest.HelloSize + 8] ^= BoundSessionLayoutMask;
            try { HandleParticipantHello(packet, from); }
            finally { packet[ContentManifest.HelloSize + 8] ^= BoundSessionLayoutMask; }
        }

        private Guid assignedAdmissionAttempt, associatedMeshOfferAttempt;
        // Bound visual pages (0x3E/6) and run-qualified character retries (0xE9)
        // require a distinct C402 layout. Leave the saved catalog and blank ACK bit intact.
        private const byte HelloBoundVisualPages = 1 << 4;
        private const byte BoundSessionLayoutMask = 1 << 1;
        private readonly HashSet<Guid> retiredAssignmentWires = new HashSet<Guid>();

        // C402 SlotAssign has no attempt echo. Pin the wire once per local Hello
        // attempt. Within it OriginBindingTable only advances; it never wraps.
        private bool TryAdmitSlotAssignment(byte[] data)
        {
            if (admissionAttemptId == Guid.Empty || ReadParticipantId(data, 8) != participantId) return false;
            int catalogOffset = TeamEntryWire.CatalogOffset(data);
            if (catalogOffset < 0 || (catalogOffset != TeamEntryWire.AssignmentSize
                && associatedMeshOfferAttempt != admissionAttemptId)) return false;
            Guid session = ReadParticipantId(data, 24);
            uint binding = BitConverter.ToUInt32(data, 40);
            bool sameAttempt = assignedAdmissionAttempt == admissionAttemptId;
            if (session == wireSessionId)
            {
                if (binding < localOriginBinding || (binding == localOriginBinding
                    && (!sameAttempt || (mySlot != 0 && mySlot != data[5])))) return false;
            }
            else if (sameAttempt || retiredAssignmentWires.Contains(session)) return false;
            if (LocalContentFingerprint() == 0u || !CompatCatalogHello.Matches(data,
                catalogOffset, pickupWireMap.CatalogStamp,
                pickupWireMap.LayoutStamp ^ BoundSessionLayoutMask)) return false;

            // A second reconnect must not reopen an already superseded host wire
            // just because its assignment gets here before the new response.
            if (session != wireSessionId && wireSessionId != Guid.Empty) retiredAssignmentWires.Add(wireSessionId);
            assignedAdmissionAttempt = admissionAttemptId;
            if (session != wireSessionId || binding != localOriginBinding)
            {
                RetireBigShotgunRequests();
                ClearPendingGoopBaselineRefusal();
            }
            return true;
        }

        private void HandlePacket(byte[] data, PeerHandle from)
        {
            HandlePacketRange(data, 0, data == null ? 0 : data.Length, from, true);
        }

        private void HandlePacket(byte[] data, int offset, int count, PeerHandle from)
        {
            HandlePacketRange(data, offset, count, from, false);
        }

        private void HandlePacketRange(byte[] wireData, int offset, int count, PeerHandle from, bool owned)
        {
            // Plan 6.3: a datagram that sat in our own backlog must not be
            // mistaken for a fresh network sample.  The pump records the wait
            // for the datagram it is about to hand over; handlers read it via
            // SampleArrivalTime().  Anything handled outside the pump (tests,
            // direct calls) sees zero.
            pendingDatagramDelay.BeginPacket(out currentDatagramQueueDelay);
            Peer recoveryPeer;
            if (peers.TryGetValue(from, out recoveryPeer) && recoveryPeer != null
                && recoveryPeer.transportRecoveryPending) return;
            if (wireData == null || offset < 0 || count < 8 || offset > wireData.Length - count)
            {
                ProfileInvalidPacket(0);
                return;
            }
            byte type = wireData[offset + 4];
            byte innerType = type == MsgWorldEnvelope && count >= WorldEnvelopeSize + 8
                ? wireData[offset + WorldEnvelopeSize + 4] : type;
            WireEnvelope envelope = default(WireEnvelope);
            byte[] data = null, ownedInner = null;
            int batchCount = 0;
            bool complete;
            if (type == MsgWorldEnvelope)
                complete = TryPrepareWorldEnvelope(wireData, offset, count, coalescedUnpackScratch,
                    out envelope, out ownedInner, out batchCount)
                    || (innerType == MsgPlayerMesh && TryPrepareAssociatedTrail(wireData, offset, count, from, out envelope));
            else if (type == StateFrameCoalesceWire.Message)
                complete = false;
            else
            {
                data = owned ? wireData : PacketInput.CopyOwned(wireData, offset, count);
                complete = IsCompletePacket(data);
            }
            if (!complete || !from.IsValid)
            {
                ProfileInvalidPacket(innerType);
                return;
            }
            // V-1②：通过完整性闸门的每一条数据报都算"本端为这条连接解出的"——这正是对端心跳
            // 自报的累计发送数的对照物。只更新**已存在**的连接记录（未握手的端点在会话意义上还不是
            // 一条连接，也不给它建记录：裸扫描不该在名册里留下垃圾）。
            {
                Peer datagramPeer;
                if (peers.TryGetValue(from, out datagramPeer) && datagramPeer != null)
                {
                    // 第 16 轮：同一步记下类型/通道/时刻（"最后一条来自对端的是什么"）。
                    TransportOpcodePolicy policy;
                    ChannelId channel = EtgMultiplayerTransportPolicy.TryGet(innerType, out policy)
                        ? policy.Channel : EtgMultiplayerTransportPolicy.LiveChannelFor(innerType);
                    NotePeerDatagramDecoded(datagramPeer, type, (byte)channel);
                }
            }
            // 规格 B②（第 24 轮）：本端已按原生"保存并退出"离开本局 ⇒ 在延迟清理完成之前**不再处理
            // 任何会话内消息**。不清脆的后果是：主机此刻若正在换层，`MsgFloorDescriptor` 会让已经
            // 离开的一端走 `PrepareCoopFloorLoad`/`followLoadTimer`，把正在原生回 Breach 的一端
            // **拉回**一局它已经离开的会话（Floors.cs 的 `newSession` 分支不会挡，因为它的
            // `sessionStarted` 到清理时才复位）。收包在这里收口，计数只为可观测。
            if (localSessionLeftNatively)
            {
                nativeLeaveIgnoredPackets++;
                return;
            }
            // Envelopes use the prepared view of wireData; data is only set for bare packets.
            if (IsClient)
            {
                RouteClientSession(type, innerType, data, from, wireData, envelope, ownedInner, batchCount);
                return;
            }
            RouteHostSession(type, innerType, data, from, wireData, offset, envelope, ownedInner, batchCount);
        }

        private void RouteClientSession(byte type, byte innerType, byte[] data, PeerHandle from,
            byte[] wireData, WireEnvelope envelope, byte[] ownedInner, int batchCount)
        {
            if (!manualPeer.Equals(from))
            {
                // R6-P12: uncounted until now, and the baseline traffic is exactly
                // where it bites - a datagram that arrives from an endpoint other
                // than the configured peer (a direct host path next to the proxy
                // path, say) vanishes here with no trace.
                srcMismatch++;
                if (innerType == MsgGoopChunk) srcMismatchChunk++;
                if (type == WireProtocol.MsgPlayerPoseBatch) { poseDropClientNotHost++; envelopeOriginRejects++; }
                return;
            }
            if (type == MsgSlotAssign && !TryAdmitSlotAssignment(data)) return;
            if (type == MsgIdentity)
            {
                HandleIdentityAnnouncement(data, from);
                return;
            }
            if (type == MsgRoster && BitConverter.ToUInt32(data, 12) != (sessionStarted ? sessionEpoch : 0u))
                return;
            if (type == MsgReject)
            {
                HandleClientReject(data);
                return;
            }
            Peer connection;
            if (!peers.TryGetValue(from, out connection))
            {
                connection = new Peer();
                connection.handle = from;
                peers[from] = connection;
            }
            connection.lastRx = 0f;
            connectionState.ResetSinceLastRx();
            if (type == MsgLeaveSession)
            {
                HandleRemoteLeave();
                return;
            }
            if (type == MsgRestartFoyer)
            {
                HandleRestartFoyerPacket(data, from);
                return;
            }
            if (type == MsgWorldEnvelope)
            {
                DispatchWorldEnvelope(wireData, from, envelope, ownedInner, batchCount);
                return;
            }
            if (IsWorldPayload(type) && sessionStarted && sessionEpoch != 0)
            {
                // R6-P12: this drop is silent and IsWorldPayload includes every
                // goop type, so an *unwrapped* baseline datagram that arrives
                // after the session started vanishes here with no counter.  It is
                // counted now, per family, because the baseline transfer was
                // measured losing ~3/4 of its delivered datagrams somewhere
                // before the dispatcher.
                unwrappedWorldDrops++;
                if (type == MsgGoopChunk) goopIngressCounters.NoteUnwrappedChunkDrop();
                else if (type == MsgGoopBaselineBegin) goopIngressCounters.NoteUnwrappedBeginDrop();
                else if (type == MsgGoopBaselineEnd) goopIngressCounters.NoteUnwrappedEndDrop();
                return;
            }
            if (mySlot != 0)
                connectionState.SetLinkWithError(LinkState.Connected, "");
            if (type == MsgCheckpoint)
            {
                HandleCheckpointPacket(data, from);
                return;
            }
            if (type == MsgRecoveryHandshake)
            {
                HandleRecoveryHandshake(data, from);
                return;
            }
            if (type == MsgSlotAssign)
            {
                ApplyAdmittedSlot(data, connection);
                return;
            }
            if (type == MsgRoster)
            {
                ApplyRoster(data);
                return;
            }
            if (type == MsgLobbyState)
            {
                AcceptLobbyState(data);
                return;
            }
            if (type == MsgLobbyGameplayBegin)
            {
                AcceptLobbyGameplayBegin(data);
                return;
            }
            if (type == MsgLobbyKick)
            {
                AcceptLobbyKick(data);
                return;
            }
            if (type == MsgFoyerShortcutSync)
            {
                HandleFoyerShortcutSyncClient(data);
                return;
            }
            if (type == CoopSignalWire.Message && !sessionStarted)
            {
                HandleLobbyCoopChatDownlink(data);
                return;
            }
            if (IsPlayerPacket(type))
            {
                ApplyRemotePlayerPacket(data, data[5], from);
                return;
            }
            DispatchClientWorldPacket(data, from);
        }

        private void HandleClientReject(byte[] data)
        {
            byte reason = data[6];
            if (reason == RejectReasonRemoved) { AcceptLobbyRemoval(data); return; }
            if (mySlot != 0)
            {
                if (verboseLogs)
                    LogBoth("Ignoring stale MsgReject reason=" + reason + " while admitted (slot=" + mySlot + ")");
                return;
            }
            string rejectError;
            if (reason == RejectReasonContentManifest)
            {
                contentManifestRejectsReceived++;
                rejectError = "Content manifest mismatch (0x"
                    + LocalContentFingerprint().ToString("X8") + ").";
            }
            else if (reason == RejectReasonProtocol)
            {
                rejectError = "Host protocol version differs; update every end.";
            }
            else if (reason == 3)
            {
                rejectError = "The party is busy; try again after the return.";
            }
            else
            {
                rejectError = "Session full (4/4).";
            }
            bool clearRunMidGameSave = sessionStarted || settlementPending || settlementFinalized
                || myFloor > 0 || hostFloorCounter > 0;
            bool hasDungeonScene = GameManager.HasInstance && GameManager.Instance != null
                && !GameManager.Instance.IsFoyer;
            bool loadingLevel = hasDungeonScene && GameManager.Instance.IsLoadingLevel;
            bool inDungeon = hasDungeonScene && !loadingLevel;
            ResetLocalSessionState();
            if (clearRunMidGameSave)
            {
                try { SaveManager.DeleteCurrentSlotMidGameSave(); }
                catch (Exception saveError) { LogBoth("Failed to delete multiplayer mid-game save: " + saveError.Message); }
            }
            SteamSessionTeardown("rejected");
            connectionState.SetLinkError(rejectError);
            if (loadingLevel)
            {
                steamRoomDisposition.DeferMenuReturn();
            }
            else if (inDungeon)
            {
                if (GameManager.Instance.IsPaused) GameManager.Instance.ForceUnpause();
                GameManager.Instance.LoadMainMenu();
                sessionAdmission.RequestMenuReopenAfterLeave();
            }
        }

        private Guid disabledMeshAssignmentWire, hostMeshLegacyWire;
        private uint disabledMeshAssignmentBinding;

        // SlotAssign carries no epoch or roster revision. Keep a base assignment
        // sticky for the whole wire/binding, even across an epoch transition.
        private bool AdmittedMeshAssignment(byte[] data)
        {
            Guid wire = ReadParticipantId(data, 24);
            uint binding = BitConverter.ToUInt32(data, 40);
            if (TeamEntryWire.CatalogOffset(data) != TeamEntryWire.AssignmentSize + 1)
            {
                disabledMeshAssignmentWire = wire;
                disabledMeshAssignmentBinding = binding;
                return false;
            }
            return wire != disabledMeshAssignmentWire || binding != disabledMeshAssignmentBinding;
        }

        private void ApplyAdmittedSlot(byte[] data, Peer connection)
        {
            connection.associatedMeshes = AdmittedMeshAssignment(data);
            if (connection.associatedMeshes) playerMeshIdCursor.NonWrapping = true;
            if (connection.associatedMeshes)
            {
                connection.marker77Wire = ReadParticipantId(data, 24); connection.marker77Binding = BitConverter.ToUInt32(data, 40);
                connection.marker77Generation = connection.connectionGeneration; connection.marker77Handle = connection.handle;
            }
            connection.checkpointDeflate = data[45] != 0;
            connection.playerShotShell = data[46] != 0;
            connection.stablePoof = data[47] != 0;
            bool firstSlotAssignment = mySlot == 0;
            bool sessionChanged = false, bindingChanged = false;
            if (data.Length >= PacketSize + 20)
            {
                // protocol 18: the host names the wire session and the
                // origin binding this client owns.  Either changing is a
                // real incarnation change, not a cosmetic refresh.
                Guid announcedSession = ReadParticipantId(data, 24);
                uint announcedBinding = BitConverter.ToUInt32(data, 40);
                sessionChanged = AcceptWireSession(announcedSession);
                if (sessionChanged) sessionAdmission.RevokeTeamEntry();
                bindingChanged = announcedBinding != 0u && announcedBinding != localOriginBinding;
                if (firstSlotAssignment || sessionChanged || bindingChanged)
                    ResetRatMazeRecoveryBaseline();
                if (bindingChanged) localOriginBinding = announcedBinding;
                if (sessionChanged || bindingChanged)
                {
                    // Retire the old outbox before any recovery callback can send or retry.
                    EnsureBlankRequestNamespace();
                    if (bindingChanged) RotateLocalIncarnation("host-binding");
                    ClearStatusCrystals();
                    ResetRemotePoseState(sessionChanged ? "wire-session" : "slot-assignment");
                    BeginRecoveryBarrier(sessionChanged ? "wire-session" : "slot-assignment", 1);
                }
            }
            if (data[6] == 2 && (!sessionStarted || clientHostResumeCompletedEpoch != sessionEpoch))
            {
                coopRecoveryInteraction.RequireHostResume();
                clientRecoveryGate.YieldToHostResume();
            }
            if (data[6] == 1 && !clientHostResumeRequired
                && (!sessionStarted || clientRecoveryCompletedEpoch != sessionEpoch))
                clientRecoveryGate.RequireJournalRecovery();
            if (firstSlotAssignment || sessionChanged || bindingChanged || mySlot != data[5])
                ClearLocalActiveItemBinding(mySlot, data[5], sessionChanged, false);
            if (mySlot != data[5])
            {
                sessionAuthority.AssignSlot(data[5]);
                heartbeatIdentity.ResetForSlotChange();
                RemoveRemotePlayer(mySlot);
                LogBoth("Host assigned us slot " + mySlot);
            }
            connectionState.SetLinkWithError(LinkState.Connected, "");
            if (steamLobby != null)
            {
                steamLobby.NoteSessionEstablished();
                if (!clientRecoveryRequired && !clientHostResumeRequired)
                    steamLobby.NoteBaselineInstalled();
            }
            if (clientRecoveryRequired) TryMatchCrossTransportClientJournal();
            if (lobbyLoadMembers != 0 && !lobbyGameplayBegun
                && mySlot > 0 && (lobbyLoadMembers & (1 << mySlot)) == 0)
            {
                floorArrival.ObserveGameplayBegin();
            }
            if (midRunJoinWarpIntent.Pending && currentFloorDescriptor != null
                && currentFloorDescriptor.generation == 1 && mySlot > 0
                && (currentFloorDescriptor.lobbyMembers & (1 << mySlot)) != 0)
            {
                midRunJoinWarpIntent.Reset();
            }
            if (!pendingRuleEditMenu) sessionAdmission.ObserveTeamEntryGrant(data[44]);
            if (firstSlotAssignment) floorReadyCore.ForgetAdvertisement();
            // UDP can deliver the first descriptor before our seat, and reconnect can
            // rebind manualPeer while clientFloorWait is active. Keep waiter host/wire/slot aligned.
            floorReadyCore.RebindWait(clientFloorWait, sessionEpoch, myFloor, manualPeer, wireSessionId, mySlot);
        }

        private void RouteHostSession(byte type, byte innerType, byte[] data, PeerHandle from,
            byte[] wireData, int offset, WireEnvelope envelope, byte[] ownedInner, int batchCount)
        {
            if (HandleRemovedPeerPacket(wireData, from, offset)) return;
            if (type == MsgIdentity)
            {
                HandleIdentityAnnouncement(data, from);
                return;
            }
            if (type == MsgHello)
            {
                HandleSessionHello(data, from);
                // A newly admitted UDP participant can own a retired endpoint before its old ACK arrives.
                if (pendingLobbyRemovals.Count != 0 && peers.ContainsKey(from))
                {
                    foreach (KeyValuePair<Guid, PendingLobbyRemoval> pending in pendingLobbyRemovals)
                    {
                        if (!pending.Value.handle.Equals(from)) continue;
                        pendingLobbyRemovals.Remove(pending.Key);
                        break;
                    }
                }
                if (pendingInboundHandshakeAt.Count != 0
                    && (peers.ContainsKey(from) || HasPendingLobbyRemovalForHandle(from)))
                {
                    pendingInboundHandshakeAt.Remove(from);
                }
                return;
            }
            if (type == MsgLobbyReady) { AcceptLobbyReady(data, from); return; }
            if (type == MsgLobbyAck) { AcceptLobbyAck(data, from); return; }
            if (type == MsgLobbyName) { AcceptLobbyName(data, from); return; }
            if (type == MsgLobbyFoyerReady) { AcceptFoyerReady(data, from); return; }
            if (type == MsgFoyerShortcutSync) { HandleFoyerShortcutSyncHost(data, from); return; }
            if (type == CoopSignalWire.Message && !sessionStarted)
            {
                HandleLobbyCoopChatUplink(data, from);
                return;
            }
            if (type == MsgRecoveryHandshake)
            {
                HandleRecoveryHandshake(data, from);
                return;
            }
            if (type == MsgCheckpoint)
            {
                HandleCheckpointPacket(data, from);
                return;
            }
            if (type == MsgWorldEnvelope)
            {
                // Reject late client audio (including Open and ACK) before dispatch refreshes liveness.
                if (innerType == AuthoredAudioDeliveryWire.Message || innerType == AuthoredAudioDeliveryWire.AckMessage)
                {
                    Peer audioPeer;
                    if (envelope.OriginBindingId == 0u || !peers.TryGetValue(from, out audioPeer)
                        || envelope.OriginBindingId != audioPeer.originBinding) return;
                }
                DispatchWorldEnvelope(wireData, from, envelope, ownedInner, batchCount);
                return;
            }
            if (type == MsgFloorReady)
            {
                HandleFloorReady(data, from);
                return;
            }
            if (type == MsgEnemyRequest && (!sessionStarted || sessionEpoch == 0))
            {
                HandleClientWorldPacket(data, from);
                return;
            }
            // 规格 B：客户端显式离开（暂停菜单 LEAVE、或原生"保存并退出"）。必须排在玩家包分支之前，
            // 因为离开的客户端接下来**不再发心跳**，主机不能等它超时才认。
            if (type == MsgLeaveSession)
            {
                HandlePeerLeaveRequest(from);
                return;
            }
            HandleHostPlayerPacket(type, data, from);
        }

        private void HandleHostPlayerPacket(byte type, byte[] data, PeerHandle from)
        {
            if (!IsPlayerPacket(type)) return;
            Peer peer;
            bool created = false;
            if (!peers.TryGetValue(from, out peer))
            {
                if (!hosting || sessionStarted) return;
                // Unhandshaked player packets arriving before MsgHello (or out-of-order UDP)
                // must be dropped silently instead of creating unverified peers or sending
                // fatal MsgReject(RejectReasonContentManifest) packets.
                return;
            }
            peer.lastRx = 0f;
            connectionState.ResetSinceLastRx();
            if (peer.recoveryRequired) return;
            if (!hosting) return;
            if (peer.assignedSlot == 0)
            {
                if (!peer.contentVerified)
                {
                    // R5 (plan 8.2.6): the join-time content gate cannot be
                    // bypassed by pinging before the handshake completes.
                    wireAdmission.RejectContentManifest();
                    RemovePeerAndRetire(from);
                    SendTo(BuildPacket(MsgReject, 0, Vector3.zero, RejectReasonContentManifest), from);
                    return;
                }
                peer.assignedSlot = NextFreeSlot();
                if (peer.assignedSlot == 0)
                {
                    RemovePeerAndRetire(from);
                    rosterAnnouncements.RecordFullRejection();
                    SendTo(BuildPacket(MsgReject, 0, Vector3.zero, 1), from);
                    return;
                }
                rosterAnnouncements.AdvanceMembershipRevision();
                created = true;
                LogBoth("Session OPEN - assigned slot " + peer.assignedSlot + " to " + from);
            }
            if (created || data[5] != peer.assignedSlot)
                SendTo(BuildSlotAssignment(peer), from);
            ApplyRemotePlayerPacket(data, peer.assignedSlot, from);
            RelayPlayerPacket(data, peer.assignedSlot, from);
            if (created) BroadcastRoster();
            connectionState.SetLinkWithError(LinkState.Connected, "");
        }

        // Spatial state belongs to one floor; the source sequence/clock belongs
        // to the session and origin binding and must survive a floor transition.
        private void ResetRemotePoseSpatialState(Peer player)
        {
            bool hadPos = player.hasPos;
            player.history.Clear();
            player.hasPos = false;
            ResetRemoteRoomState(player);
            player.velocity = Vector2.zero;
            player.prevNetPos = player.netPos = player.lastPos = Vector3.zero;
            player.preTeleportPos = Vector3.zero;
            player.preTeleportAt = -99f;
            player.preTeleportFloor = 0;
            player.lastPacketTime = player.lastPoseRenderTime = player.poseUpdatedAt = -99f;
            player.hasPoseSourceTick = false;
            if (hadPos)
                LogPoseAvailability(player, false, "reset",
                    player.poseGate.Watermark.HasPoseSeq ? player.poseGate.Watermark.PoseSeq : 0u);
        }

        // R21 (#325): every availability transition is logged with its reason so
        // "hasPos=false" can no longer hide whether the peer never sent, was dropped
        // before the gate, or was accepted as a same-source-sample revision.
        private void LogPoseAvailability(Peer player, bool available, string reason, uint seq)
        {
            LogBoth("pose availability slot=" + player.assignedSlot
                + " hasPos " + (available ? "false->true" : "true->false")
                + " reason=" + reason + " seq=" + seq + " floor=" + player.floor);
        }

        // F3/R2: a new session epoch can come from a NEW host process (host
        // resume, coordinated restart into a fresh session).  That process's
        // pose sequence restarted from zero, so the whole per-slot pose state
        // must reset with it - the sequence AND the render history, the velocity
        // and the position validity.  Clearing only the sequence (the frozen
        // behaviour) left the old namespace's spatial state behind, which is
        // exactly the P1-05 double-watermark defect.
        // Floor changes within one session do NOT reset it: the sender's counter
        // is monotonic across floors by design.
        private void ResetRemotePoseState(string reason)
        {
            ClearRelayPoses();
            coopSignals.Clear();
            ClearSuperhotClock();
            ClearCompanionPetting();
            ClearPlayerBurnBurst();
            ClearPlayerCosmic();
            ClearCompatPersistentVisuals();
            ClearPlayerBattleStandard();
            ClearPlayerRageFace();
            ClearPlayerJetpack();
            ClearGunLight();
            ClearTalkingGun();
            ClearBlackHolePresentation();
            ClearInstantSingleVisual();
            ClearCompatProjectileImpactVfx();
            if (reason != "slot-assignment")
            {
                playerItemPoofSeen.Clear();
                kickableKickAudioSeen.Clear();
            }
            DiscardDisconnectedPlayerItemPoofs();
            ResetCompatWorldPointVfxState(reason != "slot-assignment");
            WireSessionKey session = new WireSessionKey(wireSessionId, sessionEpoch);
            foreach (KeyValuePair<int, Peer> kv in remotePlayers)
            {
                Peer player = kv.Value;
                player.poseGate.Watermark.Reset(reason, WireProtocol.OriginKey(player.originBinding), session);
                player.hasLifeOrbReleasePose = false;
                ResetRemotePoseSpatialState(player);
            }
            poseNamespaceResets++;
        }

        // A released namespace accepts nothing: the watermark is unbound, so a
        // late pose from the replaced connection is refused at the gate.
        private void ReleasePeerPoseNamespace(Peer peer)
        {
            if (peer == null) return;
            peer.poseGate.Watermark.Reset("connection-released", Guid.Empty,
                new WireSessionKey(wireSessionId, sessionEpoch));
            peer.hasLifeOrbReleasePose = false;
            ResetRemotePoseSpatialState(peer);
        }

        // The namespace is (wire session, origin binding).  A peer whose binding
        // is (re)assigned starts a clean pose namespace: sequence, source clock,
        // render history and position validity move together.
        private void EnsurePoseNamespace(Peer player, uint binding)
        {
            Guid originKey = WireProtocol.OriginKey(binding);
            WireSessionKey session = new WireSessionKey(wireSessionId, sessionEpoch);
            if (player.poseGate.Watermark.Resets > 0UL
                && player.poseGate.Watermark.Incarnation.Equals(originKey)
                && player.poseGate.Watermark.Session.Equals(session)) return;
            player.poseGate.Watermark.Reset(player.poseGate.Watermark.Resets > 0UL ? "rebind" : "bind",
                originKey, session);
            player.hasLifeOrbReleasePose = false;
            ResetRemotePoseSpatialState(player);
            poseNamespaceResets++;
        }

        // Stable hash of the pose-relevant payload fields, used to tell a real
        // same-sequence revision from an exact duplicate.
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]
        private struct SessionWireBits
        {
            [System.Runtime.InteropServices.FieldOffset(0)] public uint U;
            [System.Runtime.InteropServices.FieldOffset(0)] public float F;
            [System.Runtime.InteropServices.FieldOffset(0)] private byte b0;
            [System.Runtime.InteropServices.FieldOffset(1)] private byte b1;
            [System.Runtime.InteropServices.FieldOffset(2)] private byte b2;
            [System.Runtime.InteropServices.FieldOffset(3)] private byte b3;

            public void Write4(byte[] data, int at)
            {
                data[at] = b0;
                data[at + 1] = b1;
                data[at + 2] = b2;
                data[at + 3] = b3;
            }
        }

        private static uint PayloadHash(float x, float y, float z, byte flags, byte clip, byte frame, byte sprX)
        {
            uint hash = 2166136261u;
            hash = (hash ^ new SessionWireBits { F = x }.U) * 16777619u;
            hash = (hash ^ new SessionWireBits { F = y }.U) * 16777619u;
            hash = (hash ^ new SessionWireBits { F = z }.U) * 16777619u;
            hash = (hash ^ flags) * 16777619u;
            hash = (hash ^ clip) * 16777619u;
            hash = (hash ^ frame) * 16777619u;
            hash = (hash ^ sprX) * 16777619u;
            return hash == 0u ? 1u : hash;
        }

        private static uint PosePayloadHash(byte[] data)
        {
            uint hash = PayloadHash(BitConverter.ToSingle(data, 8), BitConverter.ToSingle(data, 12),
                BitConverter.ToSingle(data, 16), data[6], data[7], data[20], data[21]);
            for (int i = RoomFootprintWire.Offset; i < data.Length; i++)
                hash = unchecked((hash ^ data[i]) * 16777619u);
            return hash == 0u ? 1u : hash;
        }

        // R2 entry point for a pose that arrived inside the 36-byte identity
        // envelope.  A bare pose is not accepted any more: without the envelope
        // there is no wire session and no origin binding to attribute it to.
        private void ApplyEnvelopedRemotePose(byte[] packet, PeerHandle source, WireEnvelope envelope)
        {
            byte[] inner = poseReceiveBuffer.Rent(envelope.InnerLength);
            try
            {
                Array.Copy(packet, envelope.InnerOffset, inner, 0, inner.Length);
                if (inner[4] != MsgPlayerState)
                {
                    poseDropEnvelope++;
                    sessionAdmission.RecordEnvelopeReject();
                    return;
                }
                envelopedPosePacketsIn++;
                int slot = inner[5];
                if (slot < 0 || slot > MaxPeers) { poseDropSlot++; return; }
                poseRxBySlot[slot]++;
                if (IsClient)
                {
                    // On a client every pose - direct from the host or relayed on
                    // behalf of another slot - must arrive from the host endpoint.
                    if (!source.Equals(manualPeer)) { poseDropClientNotHost++; envelopeOriginRejects++; return; }
                    if (mySlot > 0 && slot == mySlot) { poseDropClientOwnSlot++; return; }
                    Peer player;
                    if (!remotePlayers.TryGetValue(slot, out player)
                        || !RemoteIdentityAdmitted(slot, envelope.OriginBindingId, player))
                    {
                        poseDropClientIdentity++;
                        envelopeOriginRejects++;
                        return;
                    }
                    ApplyRemotePose(inner, player, source, envelope.OriginBindingId);
                    return;
                }
                Peer connection;
                if (!hosting || !peers.TryGetValue(source, out connection) || connection.assignedSlot <= 0
                    || !connection.contentVerified || connection.recoveryRequired || connection.transportRecoveryPending)
                {
                    poseDropHostLink++;
                    envelopeOriginRejects++;
                    return;
                }
                // The binding must be the one this connection was granted.  A late
                // datagram from a replaced connection carries a binding that was
                // released with it, so it cannot be applied to the new peer.
                if (connection.originBinding == 0u || envelope.OriginBindingId != connection.originBinding)
                {
                    poseDropHostBinding++;
                    envelopeOriginRejects++;
                    return;
                }
                Peer remote;
                if (!remotePlayers.TryGetValue(connection.assignedSlot, out remote)
                    || !RemoteIdentityAdmitted(connection.assignedSlot, connection.originBinding, remote))
                {
                    poseDropHostIdentity++;
                    envelopeOriginRejects++;
                    return;
                }
                remote.handle = source;
                remote.originBinding = connection.originBinding;
                if (ApplyRemotePose(inner, remote, source, connection.originBinding))
                    RelayRemotePose(inner, connection.assignedSlot, source, connection.originBinding);
            }
            finally { poseReceiveBuffer.Return(inner); }
        }

        private bool ApplyRemotePose(byte[] data, Peer player, PeerHandle origin, uint binding)
        {
            RoomFootprint footprint;
            if (!RoomFootprintWire.TryRead(data, out footprint)) { poseDropFootprint++; return false; }
            for (int offset = 8; offset <= 16; offset += 4)
            {
                float value = BitConverter.ToSingle(data, offset);
                if (float.IsNaN(value) || float.IsInfinity(value)) { poseDropNonFinite++; return false; }
            }
            EnsurePoseNamespace(player, binding);
            Vector3 position = new Vector3(BitConverter.ToSingle(data, 8),
                BitConverter.ToSingle(data, 12), BitConverter.ToSingle(data, 16));
            uint poseSeq = BitConverter.ToUInt32(data, 24);
            bool hasSourceTick = data.Length >= PacketSize + 8;
            uint sourceTick = hasSourceTick ? BitConverter.ToUInt32(data, 28) : 0u;
            uint payloadHash = PosePayloadHash(data);
            float arrivalTime = SampleArrivalTime();
            float renderTime;
            PoseAcceptResult accepted = player.poseGate.Ingest(
                new WireSessionKey(wireSessionId, sessionEpoch),
                WireProtocol.OriginKey(binding), binding, binding,
                poseSeq, sourceTick, hasSourceTick, payloadHash,
                BitConverter.ToUInt16(data, 22), arrivalTime, out renderTime);
            if (!accepted.Accepted)
            {
                if (accepted.Reject == PoseReject.StaleSequence) stalePlayerStateRejects++;
                else if (accepted.Reject == PoseReject.DuplicateSample) duplicatePlayerSamples++;
                else if (accepted.Reject == PoseReject.SessionMismatch) poseSessionRejects++;
                else poseOriginRejects++;
                return false;
            }
            if (accepted.Discontinuity) ResetRemotePoseSpatialState(player);
            // R8.2: the weapon footer rides this sample; it is ingested here so the ghost drive
            // sees the gun state that belongs to the pose it just accepted.
            IngestWeaponFooter(player, data);
            player.roomFootprint = footprint;
            player.handle = origin;
            player.lastRx = 0f;
            player.hasPoseSourceTick = hasSourceTick;
            player.poseSourceTick = sourceTick;
            player.clipFlags = data[6]; // latest pose; buffered samples keep their own flags in FeedPlayout
            if (accepted.SameSampleRevision)
            {
                // Same source sample, changed content: keep the original render
                // time so the real segment spacing survives.
                player.history.Add(position.x, position.y, renderTime, poseSeq);
                if (hasSourceTick && player.playoutHistory.Count > 0)
                    FeedPlayout(player, data, position, poseSeq, sourceTick, arrivalTime, true);
                int revFloor = BitConverter.ToUInt16(data, 22);
                if (player.hasPos && player.floor == revFloor
                    && ((Vector2)(position - player.netPos)).sqrMagnitude >= 64f)
                {
                    player.preTeleportPos = player.netPos;
                    player.preTeleportAt = Time.unscaledTime;
                    player.preTeleportFloor = player.floor;
                }
                player.prevNetPos = player.hasPos ? player.netPos : position;
                player.netPos = player.lastPos = position;
                player.flipX = (data[6] & FlagFlipX) != 0;
                // R8.4: body/stealth flags belong to this revised source sample.
                player.remoteBodyHidden = (data[6] & FlagBodyHidden) != 0;
                player.remoteStealthed = (data[6] & FlagStealthed) != 0;
                player.remoteAltCostume = (data[6] & FlagAltCostume) != 0;
                player.remoteMetalSkin = (data[6] & FlagMetalSkin) != 0;
                player.remotePetting = (data[6] & FlagPetting) != 0;
                player.clipIndex = data[7];
                player.clipFrame = data[20];
                player.sprLocalX = (data[21] - 128) / 8f;
                player.floor = BitConverter.ToUInt16(data, 22);
                // #325 C2: a same-source-sample revision still proves the peer's position
                // is known on this floor and that the link is alive, so availability follows;
                // the sample's own clocks stay untouched so the real segment spacing survives.
                bool revisionHadPos = player.hasPos;
                player.hasPos = true;
                player.lastPacketTime = arrivalTime;
                if (!revisionHadPos) LogPoseAvailability(player, true, "same-rev", poseSeq);
                sameRevAccepted++;
                return true;
            }
            float interval = renderTime - player.lastPoseRenderTime;
            Vector2 delta = (Vector2)(position - player.netPos);
            int incomingFloor = BitConverter.ToUInt16(data, 22);
            if (player.hasPos && player.floor == incomingFloor && delta.sqrMagnitude >= 64f)
            {
                player.preTeleportPos = player.netPos;
                player.preTeleportAt = Time.unscaledTime;
                player.preTeleportFloor = player.floor;
            }
            player.velocity = player.hasPos && interval > 0.005f && interval < 0.5f && delta.sqrMagnitude < 16f
                ? Vector2.ClampMagnitude(delta / interval, 25f) : Vector2.zero;
            player.prevNetPos = player.hasPos ? player.netPos : position;
            player.netPos = player.lastPos = position;
            // F2: the sample enters the history under its source sequence and its
            // source-derived render time, so several source samples applied in
            // one local frame keep their real cadence.
            player.history.Add(position.x, position.y, renderTime, poseSeq);
            if (hasSourceTick) FeedPlayout(player, data, position, poseSeq, sourceTick, arrivalTime, false);
            bool hadPos = player.hasPos;
            player.lastPacketTime = arrivalTime;
            player.lastPoseRenderTime = renderTime;
            player.hasPos = true;
            if (!hadPos) LogPoseAvailability(player, true, "new-sample", poseSeq);
            player.poseUpdatedAt = arrivalTime;
            player.flipX = (data[6] & FlagFlipX) != 0;
            // R8.4: the shooter's own body/stealth state, carried on the pose it belongs to.
            player.remoteBodyHidden = (data[6] & FlagBodyHidden) != 0;
            player.remoteStealthed = (data[6] & FlagStealthed) != 0;
            player.remoteAltCostume = (data[6] & FlagAltCostume) != 0;
            player.remoteMetalSkin = (data[6] & FlagMetalSkin) != 0;
            player.remotePetting = (data[6] & FlagPetting) != 0;
            player.clipIndex = data[7];
            player.clipFrame = data[20];
            player.sprLocalX = (data[21] - 128) / 8f;
            player.floor = BitConverter.ToUInt16(data, 22);
            positionPacketsIn++;
            return true;
        }

        // 2026-10-27 播放缓冲：只有带发送端时钟的封装姿态进入时间轴（旧端/裸路径照旧外推）。
        // 修订（同源同序号、内容变化）只换内容、不推进时钟。
        // 断代与旧历史同步：旧历史（容量 3）只有在新 Peer 或刚被 ResetRemotePoseSpatialState 清空后
        // 才会只剩刚加进去的这一条 —— 那正是姿态断代（换命名空间/重连），播放时间轴随之从头开始。
        private static void FeedPlayout(Peer player, byte[] data, Vector3 position, uint poseSeq,
            uint sourceTick, float arrivalTime, bool revision)
        {
            if (!revision && player.history.Count == 1)
            {
                player.playoutHistory.Clear();
                player.playoutClock.Reset();
            }
            PlayoutFrame frame = new PlayoutFrame();
            frame.x = position.x;
            frame.y = position.y;
            frame.flags = data[6];
            frame.overrideAnimKind = player.remoteOverrideAnimKind;
            if (frame.overrideAnimKind != PlayoutFrame.UnknownOverrideAnimKind)
            {
                frame.clip = data[7];
                frame.frame = data[20];
            }
            frame.sprX = (data[21] - 128) / 8f;
            frame.gunId = player.remoteGunId;
            frame.gunAngle = player.remoteGunAngle;
            frame.gunOffsetX = player.remoteGunOffset.x;
            frame.gunOffsetY = player.remoteGunOffset.y;
            float stamp = revision ? 0f : player.playoutClock.Observe(sourceTick, arrivalTime);
            player.playoutHistory.Add(stamp, poseSeq, frame);
        }

        // The relay preserves the ORIGINAL origin binding (the receiver needs it
        // to attribute the pose) while the transport sender is the current host -
        // both facts are checked by the receiving client.
        private readonly byte[] poseBatchScratch = new byte[PlayerStatePacketSize];

        private static bool ValidatePlayerPoseBatchPacket(byte[] data)
        {
            return PlayerPoseBatchWire.Valid(data, PlayerStatePacketSize);
        }

        private void HandlePlayerPoseBatch(byte[] data, PeerHandle source)
        {
            if (!IsClient || !source.Equals(manualPeer))
            {
                poseDropClientNotHost++;
                envelopeOriginRejects++;
                return;
            }
            if (!ValidatePlayerPoseBatchPacket(data)) return;
            byte[] scratch = poseBatchScratch;
            for (int p = PlayerPoseBatchWire.Header; p < data.Length;
                p += PlayerPoseBatchWire.Prefix + PlayerStatePacketSize)
            {
                uint entryOriginBinding = PlayerPoseBatchWire.Origin(data, p);
                Array.Copy(data, p + PlayerPoseBatchWire.Prefix, scratch, 0, scratch.Length);
                if (!IsCompletePacket(scratch)) { poseDropEnvelope++; continue; }
                int slot = scratch[5];
                if (slot > MaxPeers) { poseDropSlot++; continue; }
                poseRxBySlot[slot]++;
                if (slot == mySlot) { poseDropClientOwnSlot++; continue; }
                Peer player;
                if (!remotePlayers.TryGetValue(slot, out player)
                    || !RemoteIdentityAdmitted(slot, entryOriginBinding, player))
                {
                    poseDropClientIdentity++;
                    envelopeOriginRejects++;
                    continue;
                }
                ApplyRemotePose(scratch, player, source, entryOriginBinding);
            }
        }

        // A slot owns its bytes until maintenance fans out this tick's latest samples.
        private sealed class PendingRelayPose
        {
            internal readonly byte[] Bytes = new byte[PlayerStatePacketSize];
            internal PeerHandle Source;
            internal uint Binding;
        }

        private sealed class SessionTailState
        {
            internal readonly PendingRelayPose[] relaySlots = new PendingRelayPose[MaxPeers + 1];
            internal readonly byte[][] relayPackets = new byte[PlayerPoseBatchWire.Limit + 1][];
            internal readonly byte[][] relaySamples = new byte[PlayerPoseBatchWire.Limit][];
            internal readonly uint[] relayOrigins = new uint[PlayerPoseBatchWire.Limit];
        }
        private readonly SessionTailState sessionTailState = new SessionTailState();
        private bool relayPending;

        private void RelayRemotePose(byte[] inner, int assignedSlot, PeerHandle origin, uint binding)
        {
            if (wireSessionId == Guid.Empty || assignedSlot <= 0 || assignedSlot > MaxPeers
                || inner.Length != PlayerStatePacketSize || binding == 0) return;
            PendingRelayPose sample = sessionTailState.relaySlots[assignedSlot];
            if (sample == null) sessionTailState.relaySlots[assignedSlot] = sample = new PendingRelayPose();
            Array.Copy(inner, sample.Bytes, inner.Length);
            sample.Bytes[5] = (byte)assignedSlot;
            sample.Source = origin;
            sample.Binding = binding;
            relayPending = true;
        }

        private void ClearRelayPoses()
        {
            relayPending = false;
            for (int i = 1; i < sessionTailState.relaySlots.Length; i++)
                if (sessionTailState.relaySlots[i] != null) sessionTailState.relaySlots[i].Binding = 0;
        }

        private void FlushRelayedPlayerPoseBatches()
        {
            if (!relayPending) return;
            try
            {
                if (!hosting || IsClient || wireSessionId == Guid.Empty || localSessionLeftNatively) return;
                foreach (KeyValuePair<PeerHandle, Peer> target in peers)
                {
                    if (target.Value.assignedSlot <= 0 || target.Value.lastRx >= PeerTimeout) continue;
                    int count = 0;
                    for (int slot = 1; slot < sessionTailState.relaySlots.Length; slot++)
                    {
                        PendingRelayPose sample = sessionTailState.relaySlots[slot];
                        Peer sender;
                        if (sample == null || sample.Binding == 0 || sample.Source.Equals(target.Key)
                            || slot == target.Value.assignedSlot || !peers.TryGetValue(sample.Source, out sender)
                            || sender.assignedSlot != slot || sender.originBinding != sample.Binding
                            || (sessionStarted && BitConverter.ToUInt16(sample.Bytes, 22) != hostFloorCounter)
                            || sender.transportRecoveryPending || sender.recoveryRequired || !sender.contentVerified) continue;
                        sessionTailState.relaySamples[count] = sample.Bytes;
                        sessionTailState.relayOrigins[count++] = sample.Binding;
                    }
                    if (count == 0) continue;
                    if (count == 1)
                    {
                        byte[] packet = poseSendBuffer.Rent(WorldEnvelopeSize + PlayerStatePacketSize);
                        try
                        {
                            EnvelopeCodec.WriteInto(packet, sessionTailState.relaySamples[0], WireProtocol.ScopeFloor,
                                BitConverter.ToUInt16(sessionTailState.relaySamples[0], 22), sessionEpoch, wireSessionId, sessionTailState.relayOrigins[0]);
                            SendTo(packet, target.Key);
                        }
                        finally { poseSendBuffer.Return(packet); }
                        continue;
                    }
                    // SendTo consumes synchronously. Cache exact-length datagrams by fan-in.
                    byte[] batch = sessionTailState.relayPackets[count];
                    if (batch == null) sessionTailState.relayPackets[count] = batch = new byte[PlayerPoseBatchWire.Header
                        + count * (PlayerPoseBatchWire.Prefix + PlayerStatePacketSize)];
                    if (!PlayerPoseBatchWire.TryEncodeBatch(batch, sessionTailState.relaySamples, sessionTailState.relayOrigins, count, PlayerStatePacketSize))
                        continue;
                    // In a run the host owns the envelope; each entry keeps its source binding.
                    if (sessionStarted) TrySendWorldPacketToPeer(batch, target.Key);
                    else SendTo(batch, target.Key);
                }
            }
            finally { ClearRelayPoses(); }
        }

        private void ApplyRemotePlayerPacket(byte[] data, int slot, PeerHandle origin)
        {
            if (data[4] == MsgIdentity) { HandleIdentityAnnouncement(data, origin); return; }
            if (slot < 0 || slot > MaxPeers || (IsClient ? mySlot > 0 && slot == mySlot : slot == 0)) return;            if (data[4] == MsgPlayerState)
            {
                for (int offset = 8; offset <= 16; offset += 4)
                {
                    float value = BitConverter.ToSingle(data, offset);
                    if (float.IsNaN(value) || float.IsInfinity(value)) return;
                }
            }
            Peer player;
            if (!remotePlayers.TryGetValue(slot, out player))
            {
                player = new Peer();
                player.assignedSlot = slot;
                player.claimedSlot = (byte)slot;
                remotePlayers[slot] = player;
            }
            player.handle = origin;
            player.lastRx = 0f;
            if (data[4] == MsgHeartbeat)
            {
                // Ping replies also arrive while poses are streaming. A heartbeat
                // neither invalidates the last pose nor refreshes its sample time;
                // assembly and presentation use their existing pose-age limits.
                // V-1②：尾部（若在）是对端自报的累计发送数。**旧格式的 24 字节心跳照收**——尾部不在
                // 就读不到新数字，已记录的值保持不变（绝不被读成 0 覆盖掉），这正是 N1 的静默容忍。
                // 中继仍保活对应 slot；连接计数与 Ping 尾只认直接 peer。
                if ((!IsClient || slot == 0) && HasHeartbeatDatagramCount(data))
                {
                    Peer connection;
                    // 计数器挂在**连接记录**上（"这一条连接解出了多少"是连接的事实），找不到记录时
                    // 退回该槽位自己的记录，绝不新建。
                    if (!peers.TryGetValue(origin, out connection) || connection == null) connection = player;
                    NotePeerDatagramsSent(connection, BitConverter.ToUInt32(data, PacketSize), sessionEpoch);
                    // 用户需求（2026-09-21）：ping 尾（若在）——本端发送时刻 + 对端时刻回显。
                    if (HasHeartbeatPing(data))
                    {
                        NoteHeartbeatPing(connection,
                            BitConverter.ToUInt32(data, PacketSize + HeartbeatDatagramCountSize),
                            BitConverter.ToUInt32(data, PacketSize + HeartbeatDatagramCountSize + 4),
                            NowStampMs());
                        PromptHeartbeatReply(origin, connection);
                        // 用户需求（2026-09-22）：Host 权威 Ping 表（低频，每 5s 一次）—— 读进来后
                        // 四端显示同一份数据（客户端不自己算别人的延迟）。
                        if (data.Length >= PacketSize + HeartbeatDatagramCountSize + HeartbeatPingSize
                            + HeartbeatPingTableSize)
                            NotePingReport(data,
                                PacketSize + HeartbeatDatagramCountSize + HeartbeatPingSize);
                        // 诊断用：把这条连接的 RTT 镜像到该槽位自己的记录上。#361 起队伍列表的延迟列
                        // 只读主机发布的快照（DisplayedPingMs），不读这里。
                        player.rttMs = connection.rttMs;
                    }
                }
                return;
            }
            if (data[4] == MsgPlayerState)
            {
                // R2: a pose must arrive inside the identity envelope.  A bare
                // pose carries no wire session and no origin, so accepting it
                // would reopen the namespace bypass this batch closes.
                barePoseRejects++;
                return;
            }
            Vector3 position = new Vector3(BitConverter.ToSingle(data, 8),
                BitConverter.ToSingle(data, 12), BitConverter.ToSingle(data, 16));
            // F3: a player state packet carries a monotonic per-connection
            // sequence in [24..27].  Reject an older or equal one before any
            // state changes: receiving later does not mean sampling later, and
            // a delayed or duplicated datagram must not roll the pose, the
            // animation frame or the render history back.  The watermark is
            // per slot (fresh Peer = fresh baseline), so a slot reused by a
            // new connection starts clean, and heartbeats never touch it.
            uint poseSeq = data.Length >= PacketSize + 4 ? BitConverter.ToUInt32(data, 24) : 0u;
            if (player.hasPoseSeq
                && !PositionSampleHistory.IsSeqNewer(poseSeq, player.poseSeq))
            {
                stalePlayerStateRejects++;
                return;
            }
            float interval = Time.unscaledTime - player.lastPacketTime;
            Vector2 delta = (Vector2)(position - player.netPos);
            player.velocity = player.hasPos && interval > 0.005f && interval < 0.5f && delta.sqrMagnitude < 16f
                ? Vector2.ClampMagnitude(delta / interval, 25f) : Vector2.zero;
            player.prevNetPos = player.hasPos ? player.netPos : position;
            player.netPos = player.lastPos = position;
            // F2: the sample enters the history under its source sequence, so
            // several source samples applied in the same local frame keep
            // their source cadence instead of collapsing onto one timestamp.
            player.history.Add(position.x, position.y, Time.unscaledTime, poseSeq);
            player.poseSeq = poseSeq;
            player.hasPoseSeq = true;
            player.lastPacketTime = SampleArrivalTime();
            bool hadPos = player.hasPos;
            player.hasPos = true;
            player.poseUpdatedAt = Time.unscaledTime;
            if (!hadPos) LogPoseAvailability(player, true, "new-sample", poseSeq);
            player.flipX = (data[6] & FlagFlipX) != 0;
            // R8.4: the shooter's own body/stealth state, carried on the pose it belongs to.
            player.remoteBodyHidden = (data[6] & FlagBodyHidden) != 0;
            player.remoteStealthed = (data[6] & FlagStealthed) != 0;
            player.remoteAltCostume = (data[6] & FlagAltCostume) != 0;
            player.remoteMetalSkin = (data[6] & FlagMetalSkin) != 0;
            player.remotePetting = (data[6] & FlagPetting) != 0;
            player.clipIndex = data[7];
            player.clipFrame = data[20];
            player.sprLocalX = (data[21] - 128) / 8f;
            player.floor = BitConverter.ToUInt16(data, 22);
            positionPacketsIn++;
        }

        private void RelayPlayerPacket(byte[] packet, int assignedSlot, PeerHandle origin)
        {
            byte[] forwarded = (byte[])packet.Clone();
            forwarded[5] = (byte)assignedSlot;
            foreach (KeyValuePair<PeerHandle, Peer> connection in peers)
                if (connection.Value.assignedSlot > 0 && connection.Value.lastRx < PeerTimeout
                    && !connection.Key.Equals(origin))
                    SendTo(forwarded, connection.Key);
        }

        private void BroadcastRoster()
        {
            if (!hosting || IsClient) return;
            byte mask = 1;
            foreach (Peer peer in peers.Values)
                if (peer.assignedSlot > 0 && peer.lastRx < EffectivePeerTimeout(peer))
                    mask |= (byte)(1 << peer.assignedSlot);
            if (!EnsureIdentityAnnouncementNamespace()) return;
            byte[] packet = new byte[PacketSize + 16];
            Array.Copy(BuildPacket(MsgRoster, 0, Vector3.zero, mask), packet, PacketSize);
            packet[7] = ProtocolRevision;
            // 0x07/compat383: [16] is the host's selected missing seat (0 = continue), [22..23] its floor.
            packet[16] = reconnectWait.Slot;
            ProjectileWire.WriteUInt16(packet, 22, (ushort)(sessionStarted ? hostFloorCounter : 0));
            new SessionWireBits { U = rosterRevision }.Write4(packet, 8);
            new SessionWireBits { U = sessionStarted ? sessionEpoch : 0u }.Write4(packet, 12);
            Array.Copy(wireSessionId.ToByteArray(), 0, packet, 24, 16);
            BroadcastPacket(packet);
        }

        private void ApplyRoster(byte[] packet)
        {
            if (!IsClient || !IsCompletePacket(packet) || packet[4] != MsgRoster
                || ReadParticipantId(packet, 24) != wireSessionId
                || BitConverter.ToUInt32(packet, 12) != (sessionStarted ? sessionEpoch : 0u)
                || !EnsureIdentityAnnouncementNamespace()) return;
            uint epoch = BitConverter.ToUInt32(packet, 12);
            uint revision = BitConverter.ToUInt32(packet, 8);
            if (rosterAnnouncements.HasReceivedRoster && lastRosterEpoch == epoch
                && (unchecked((int)(revision - lastRosterRevision)) < 0
                    || (revision == lastRosterRevision && !identityRosterCore.MatchesMask(packet[6])))) return;
            Peer rosterSource;
            if (!peers.TryGetValue(manualPeer, out rosterSource) || rosterSource == null) return;
            Guid wire = wireSessionId;
            PeerHandle host = manualPeer;
            byte localSlot = mySlot;
            uint localBinding = localOriginBinding;
            object lease = identityRosterCore.BeginLease();
            rosterAnnouncements.AcceptRoster();
            lastRosterEpoch = epoch;
            lastRosterRevision = revision;
            int mask = packet[6];
            identityRosterCore.SetMask(packet[6]);
            reconnectWait.Accept(this, packet);
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                Peer currentSource;
                if (!IsClient || wireSessionId != wire || !manualPeer.Equals(host)
                    || mySlot != localSlot || localOriginBinding != localBinding
                    || (sessionStarted ? sessionEpoch : 0u) != epoch
                    || !identityRosterCore.IsCurrent(lease)
                    || !peers.TryGetValue(host, out currentSource)
                    || !object.ReferenceEquals(currentSource, rosterSource)) return;
                if (slot == mySlot && mySlot > 0) continue;
                if ((mask & (1 << slot)) == 0) RemoveRemotePlayer(slot);
                else if (!remotePlayers.ContainsKey(slot))
                {
                    Peer player = new Peer();
                    player.handle = manualPeer;
                    player.assignedSlot = slot;
                    player.claimedSlot = (byte)slot;
                    remotePlayers[slot] = player;
                }
            }
        }

        // 只退连接代次，不退座。换绑和大厅保座也走这里，身份、按座位的回执与战绩不在此清除。
        private void DiscardConnectionWork(Peer connection)
        {
            if (connection == null) return;
            const string phase = "connection-retire";
            try
            {
                if (connection.handle.IsValid) stateCoalescer.RemovePeer(connection.handle);
                DropDeferredPacketsFrom(connection.handle);
                if (IsClient) coopSignals.Clear(); // Losing the host route also retires signals relayed from other seats.
                connection.lastSentStamp = 0u;
                connection.lastPeerStamp = 0u;
                connection.rttMs = -1f;
                connection.lastRttSampleAt = 0f;
                connection.nextPingAt = 0f;
                connection.rttEchoMisses = 0;
                // A retained participant is not a receipt from its next connection.
                connection.loadedFloor = 0;
                connection.floorReplayedFloor = 0;
                connection.drillRoomReplayCursor = 0;
                connection.drillRoomAcknowledgedCursor = 0;
                connection.drillRoomRetryAt = 0f;
                connection.drillRoomReplayCut = 0;
                connection.drillRoomReplayStarted = false;
                if (!IsClient) RunCleanupStepIsolated(phase, "CaptureDrillParticipantPosition", delegate { CaptureDrillParticipantPosition(connection); });
                connection.layoutFloor = 0;
                connection.layoutHash = 0;
                connection.layoutJudgedFloor = 0;
                connection.genAuthoritySend = null;
                connection.transportRecoveryPending = false;
                pendingTransportRecovery.Remove(connection.handle);
                if (baselineTransfers != null) baselineTransfers.AbandonPeer(connection.handle);
                if (IsClient || hosting) DiscardHostHitQueue(connection);
                DiscardHostEnvironmentQueue(connection);
                DiscardHostBlankQueue(connection);
                connection.blankLedger.Clear();
                connection.environmentLedger.Clear();
                connection.environmentInFlight = 0;
                // R2: the connection's transaction namespaces die with it, so a late
                // datagram from the replaced connection cannot resolve its origin
                // binding and is refused instead of being applied to the new peer.
                if (connection.originBinding != 0u)
                {
                    blankStreams.DropWhere(wireSessionId, WireProtocol.OriginKey(connection.originBinding),
                        0, TransactionDomains.Blank);
                }
                // W-1：该槽位的死亡流水位与补发节流随连接一起作废 —— 重连后从 0 重新报，
                // 主机因此会把环内缺口重新推给它（Death 域是广播域，不按连接 DropWhere）。
                ForgetDeathAckForSlot(connection.assignedSlot);
                RunCleanupStepIsolated(phase, "ClearCompanionPetSlot", delegate { ClearCompanionPetSlot(connection.assignedSlot); });
                ClearRetiredSlotVisuals(phase, connection.assignedSlot);
                coinAttractSnapshot.Invalidate();
                if (!IsClient && connection.assignedSlot > 0)
                {
                    RetireCatalogTransfer(connection.handle, connection.assignedSlot);
                    RunCleanupStepIsolated(phase, "CleanupSlotFromAllMineCarts", delegate { CleanupSlotFromAllMineCarts(connection.assignedSlot); });
                    goopPeerSentDefFingerprints.Remove(connection.assignedSlot);
                }
                else if (IsClient)
                {
                    RunCleanupStepIsolated(phase, "ReleaseLocalCartRole", delegate
                    {
                        GameManager gmCart = GameManager.HasInstance ? GameManager.Instance : null;
                        ReleaseLocalCartRole(gmCart != null ? gmCart.PrimaryPlayer : null);
                    });
                    cartRiders.Clear();
                    cartDrivers.Clear();
                }
            }
            finally
            {
                // 队列、账本和绑定的错误必须上抛，但两个命名空间都必须尝试释放。
                try { ReleasePeerOrigin(connection); }
                finally { ReleasePeerPoseNamespace(connection); }
            }
        }

        private void RunSlotCleanupIsolated(string phase, string domain, int slot, Action<EtgMultiplayerPlugin, int> action)
        {
            try { action(this, slot); }
            catch (Exception error)
            {
                try { LogBoth("Cleanup failed phase=" + phase + " domain=" + domain + ": " + error); }
                catch (Exception) { }
            }
        }

        // 主机断线还会经 RemoveRemotePlayer 再清同一槽位，不能让同一表现故障再次截断退役。
        private void ClearRetiredSlotVisuals(string phase, int slot)
        {
            RunSlotCleanupIsolated(phase, "ClearPlayerBurnBurstSlot", slot, (owner, seat) => owner.ClearPlayerBurnBurstSlot(seat));
            RunSlotCleanupIsolated(phase, "ClearPlayerCosmicSlot", slot, (owner, seat) => owner.ClearPlayerCosmicSlot(seat));
            RunSlotCleanupIsolated(phase, "ClearCompatPersistentVisualSlot", slot, (owner, seat) => owner.ClearCompatPersistentVisualSlot(seat));
            RunSlotCleanupIsolated(phase, "ClearPlayerBattleStandardSlot", slot, (owner, seat) => owner.ClearPlayerBattleStandardSlot(seat));
            RunSlotCleanupIsolated(phase, "ClearPlayerRageFaceSlot", slot, (owner, seat) => owner.ClearPlayerRageFaceSlot(seat));
            RunSlotCleanupIsolated(phase, "ClearPlayerJetpackSlot", slot, (owner, seat) => owner.ClearPlayerJetpackSlot(seat));
            RunSlotCleanupIsolated(phase, "ClearGunLightSlot", slot, (owner, seat) => owner.ClearGunLightSlot(seat));
            RunSlotCleanupIsolated(phase, "ClearTalkingGunSlot", slot, (owner, seat) => owner.ClearTalkingGunSlot(seat));
            RunSlotCleanupIsolated(phase, "ClearBlackHolePresentationSlot", slot, (owner, seat) => owner.ClearBlackHolePresentationSlot(seat));
            RunSlotCleanupIsolated(phase, "ClearInstantSingleVisualSlot", slot, (owner, seat) => owner.ClearInstantSingleVisualSlot(seat));
            RunSlotCleanupIsolated(phase, "ClearCompatProjectileImpactVfxSlot", slot, (owner, seat) => owner.ClearCompatProjectileImpactVfxSlot(seat));
            RunSlotCleanupIsolated(phase, "ClearCompatAttachedVfxSlot", slot, (owner, seat) => owner.ClearCompatAttachedVfxSlot(seat));
            RunSlotCleanupIsolated(phase, "ClearCompatWorldPointVfxSlot", slot, (owner, seat) => owner.ClearCompatWorldPointVfxSlot(seat));
        }

        private bool RemovePeerAndRetire(PeerHandle handle)
        {
            Peer removed;
            if (!peers.TryGetValue(handle, out removed)) return false;
            peers.Remove(handle);
            if (removed != null && removed.participantId != Guid.Empty)
                RetireCoinAnnounceWindow(removed.participantId, removed.incarnationId);
            return true;
        }

        private void RemoveRemotePlayer(int slot)
        {
            if (slot >= 0 && slot <= MaxPeers) primaryInbox[slot] = null;
            coopSignals.Remove(slot);
            const string phase = "remote-player";
            RunSlotCleanupIsolated(phase, "ClearPlayerCigaretteSlot", slot, (owner, seat) => owner.ClearPlayerCigaretteSlot(seat));
            RunSlotCleanupIsolated(phase, "ClearPlayerDownwellAfterImageSlot", slot, (owner, seat) => owner.ClearPlayerDownwellAfterImageSlot(seat));
            ClearRetiredSlotVisuals(phase, slot);
            coinAttractSnapshot.Invalidate();
            if (!IsClient && slot > 0)
            {
                // 超时保座和重新挂接都会清理远端槽位。诅咒值保留，但在场成员已变。
                if (curseBySlot.ContainsKey(slot)) curseRevision++;
                RunSlotCleanupIsolated(phase, "CleanupSlotFromAllMineCarts", slot, (owner, seat) => owner.CleanupSlotFromAllMineCarts(seat));
                goopPeerSentDefFingerprints.Remove(slot);
            }
            RunSlotCleanupIsolated(phase, "ClearCompanionPetSlot", slot, (owner, seat) => owner.ClearCompanionPetSlot(seat));
            if (IsClient)
            {
                playerVitals.Remove(slot);
                ClearSlotVitalsEquipment(slot);
            }
            Peer removed;
            remotePlayers.TryGetValue(slot, out removed);
            remotePlayers.Remove(slot);
            playerItemPoofSeen.Remove(slot);
            kickableKickAudioSeen.Remove(slot);
            RemoveBelloParticipant(slot);
            RemoveDoctorParticipant(slot);
            challengeOwnerProfiles.Remove(slot);
            foreach (ChallengeRoomGroup group in challengeRoomGroups.Values) group.OwnerEvents.Remove(slot);
            RetireRemoteIdentity(slot, removed);
            ClearGhostShots(slot);
            ReleaseGhostCorpse(slot);
            ReleaseMinimapMarker(slot);
            // AcceptRescuePulse 只接受 0..MaxPeers；按槽取消，不在每次名册刷新时复制整张表。
            for (int rescuer = 0; rescuer <= MaxPeers && rescueChannels.Count != 0; rescuer++)
            {
                RescueChannel channel;
                if (rescueChannels.TryGetValue(rescuer, out channel) && (rescuer == slot || channel.target == slot))
                    CancelRescueChannel(rescuer, LifeReasonRescuerLost);
            }
            coopRecoveryInteraction.ForgetRescueTargetForSlot(slot);
            // #361：名单上消失的槽位，延迟列立即回到 `--`；不等下一份表（那一包丢了就要再等一个窗口）。
            InvalidatePingSlot(slot);
            GameObject ghost;
            ghosts.TryGetValue(slot, out ghost);
            ghosts.Remove(slot);
            ghostIdentity.Remove(slot);
            RemoveRemoteTarget(slot);
            if (!IsClient && removed != null && removed.handle.IsValid) stateCoalescer.RemovePeer(removed.handle);
            RetirePlayerShotPeer(removed);
            ReleasePresentation(slot);
            DestroyShadowPeer(slot);
            RetirePlayerCheeseGhost(slot);
            RetirePlayerCardboardGhost(slot);
            ghostBodies.Remove(slot);
            ghostCostumes.Remove(slot);
            ghostShips.Remove(slot);
            if (ghost != null) UnityEngine.Object.Destroy(ghost);
        }

        private void ClearSessionFromMenu()
        {
            ClearPeerState();
            ClearEnemies();
            sessionAuthority.ReleaseSlot();
        }

        private void ClearPeerState()
        {
            retiredAssignmentWires.Clear();
            stateCoalescer.Clear();
            ClearDeferredDatagrams();
            ClearSuperhotClock();
            ClearGoopBaselineSender();
            pendingTransportRecovery.Clear();
            ClearLobbyRemovals();
            ResetFoyerRestartSession();
            ResetFoyerLobby();
            ResetMidRunJoinState();
            ResetMapTeleportPending();
            lobbyRemovedIdentities.Clear();
            lobbyRemovedSteamIds.Clear();
            ClearRemoteTargets();
            peers.Clear();
            participants.Clear();
            ClearPendingEnemyHits();
            hitHistories.Clear();
            ClearGhosts();
            ClearRemotePlayers();
            sessionAuthority.ReleaseSlot();
            heartbeatIdentity.ResetForSlotChange();
            rosterAnnouncements.InvalidateReceivedRoster();
            rosterAnnouncements.AdvanceMembershipRevision();
            ClearPingSnapshot();
            rosterAnnouncements.AnnounceOnNextTick();
        }

        partial void ReleaseDrillRoomsOnDisconnect();

        private void ClearRemotePlayers()
        {
            stateCoalescer.Clear();
            coopSignals.Clear();
            foreach (int slot in remotePlayers.Keys) ClearPlayerCigaretteSlot(slot);
            foreach (int slot in remotePlayers.Keys) ClearPlayerDownwellAfterImageSlot(slot);
            ClearCompanionPetting();
            ClearPlayerBurnBurst();
            ClearPlayerCosmic();
            ClearCompatPersistentVisuals();
            ClearPlayerBattleStandard();
            ClearPlayerRageFace();
            ClearPlayerJetpack();
            ClearGunLight();
            ClearTalkingGun();
            ClearBlackHolePresentation();
            ClearInstantSingleVisual();
            ClearCompatProjectileImpactVfx();
            ClearCompatAttachedVfx();
            remotePlayers.Clear();
            playerItemPoofSeen.Clear();
            kickableKickAudioSeen.Clear();
            DiscardDisconnectedPlayerItemPoofs();
            ResetCompatWorldPointVfxState(true);
            kickableAudioDelivery.RetireUndelivered();
        }

        // 调用方已摘除连接。先退队列、账本与绑定，再清表现；不能在退命中队列前移走其历史。
        // 超时和传输中断保留局内身份。主动离开和移除由调用方在本方法返回后统一 ReleaseDepartedSeat。
        private void DropConnection(PeerHandle handle, Peer old, string reason)
        {
            DiscardConnectionWork(old);
            bool releaseByCaller = reason == "left" || reason == "removed";
            bool unheldLobbyDisconnect = !sessionStarted && !releaseByCaller;
            if (unheldLobbyDisconnect || old.participantId == Guid.Empty) hitHistories.Remove(old);
            if (IsClient)
            {
                const string cleanupPhase = "disconnect";
                RunCleanupStepIsolated(cleanupPhase, "ResetRatMazeRecoveryBaseline", ResetRatMazeRecoveryBaseline);
                if (gunSoulReset != null) RunCleanupStepIsolated(cleanupPhase, "BeginGunSoulWorldRecovery", BeginGunSoulWorldRecovery);
                ClearTransientRevivals(cleanupPhase);
                sessionAdmission.BeginAdmissionAttempt();
                pendingDrillRoomEvents.Clear();
                RunCleanupStepIsolated(cleanupPhase, "ReleaseDrillRoomsOnDisconnect", delegate { ReleaseDrillRoomsOnDisconnect(); });
                RunCleanupStepIsolated(cleanupPhase, "ClearBossAssemblies", delegate { ClearBossAssemblies(); });
                RunCleanupStepIsolated(cleanupPhase, "ClearHeroSacrifice", delegate { ClearHeroSacrifice(); });
                RunCleanupStepIsolated(cleanupPhase, "ClearPastScene", delegate { ClearPastScene(); });
                RunCleanupStepIsolated(cleanupPhase, "CancelLocalClone", delegate { CancelLocalClone(); });
                RunCleanupStepIsolated(cleanupPhase, "ClearPingSnapshot", delegate { ClearPingSnapshot(); });
                ClearClientLinkEffects(cleanupPhase);
                if (personalPauseActive)
                {
                    RunCleanupStepIsolated(cleanupPhase, "EndPersonalBook", delegate { EndPersonalBook(); });
                    RunCleanupStepIsolated(cleanupPhase, "HandoffPersonalPause", delegate { HandoffPersonalPause(); });
                }
                foreach (int slot in remotePlayers.Keys)
                    RunCleanupStepIsolated(cleanupPhase, "RemoveDoctorParticipant", delegate { RemoveDoctorParticipant(slot); });
                RunCleanupStepIsolated(cleanupPhase, "ClearGhosts", delegate { ClearGhosts(); });
                RunCleanupStepIsolated(cleanupPhase, "ClearRemotePlayers", delegate { ClearRemotePlayers(); });
                // A link drop retains the local ghost waiter and the journal for authenticated rebind.
                RunCleanupStepIsolated(cleanupPhase, "ResetMidRunJoinState", delegate { ResetMidRunJoinState(preserveLocalGhostWait: true); });
                domainRoutes.Cleanup(EtgCleanupReason.Disconnect);
                sessionAuthority.ReleaseSlot();
                RunCleanupStepIsolated(cleanupPhase, "ClearPendingEnemyHits", ClearPendingEnemyHits);
                rosterAnnouncements.InvalidateReceivedRoster();
                connectionState.SetLinkWithError(LinkState.Connecting, "Host timed out; reconnecting.");
                if (reason == "expired") HandleSteamClientPeerTimeout();
            }
            else
            {
                int slot = old.assignedSlot;
                if (hosting && !sessionStarted)
                {
                    ResetLobbyReadiness();
                    if (slot > 0) lobbyReadiness.LeaveFoyer(slot);
                }
                // 大厅移除还要经原路收确认，其余路径现在关连接。
                if (reason != "removed") CloseHostPeer(handle, reason);
                if (hosting)
                {
                    try
                    {
                        if (slot > 0)
                        {
                            if (slot == heroSacrificeSlot)
                                RunCleanupStepIsolated("disconnect", "ClearHeroSacrifice", ClearHeroSacrifice);
                            shrineLedger.ReleaseReservationsForSlot(slot, old.originBinding);
                        }
                    }
                    finally
                    {
                        if (slot > 0)
                            RunCleanupStepIsolated("disconnect", "RemoveRemotePlayer", delegate { RemoveRemotePlayer(slot); });
                        lobbyNames.Remove(slot);
                        // 仅兜底清掉未进入大厅保座窗口的临时身份。明确离队/移除不能在这里提前释放一次。
                        if (unheldLobbyDisconnect && old.participantId != Guid.Empty)
                        {
                            participants.Remove(old.participantId);
                            ReleaseSteamParticipant(old.participantId);
                        }
                        rosterAnnouncements.AdvanceMembershipRevision();
                    }
                }
            }
            // 超时保留该连接的最后一份收发诊断。
            if (reason == "expired")
                RunCleanupStepIsolated("disconnect", "DumpLinkLedger", delegate { DumpLinkLedger(old, reason); });
            RunCleanupStepIsolated("disconnect", "ConnectionLog", delegate
            {
                LogBoth("Connection " + reason + ": " + handle + " slot=" + old.assignedSlot);
            });
        }

        // The transport owns these leases, not the saved participant or recovery journal.
        private void ClearClientDisconnectExtras(string phase)
        {
            clientRecoveryGate.InvalidateHandshake();
            RunCleanupStepIsolated(phase, "DisconnectInventory", delegate { RetireClientInventoryPreparation(clientInventoryPreparation); });
            RunCleanupStepIsolated(phase, "DisconnectCheeseWheel", delegate { ForceCleanupCheeseWheel(null, null); });
            RunCleanupStepIsolated(phase, "DisconnectMinigame", delegate { ClearMinigameAuthority(true); });
            RunCleanupStepIsolated(phase, "DisconnectPunchout", delegate
            {
                if (GameManager.HasInstance && GameManager.Instance != null && GameManager.Instance.PrimaryPlayer != null)
                    GameManager.Instance.PrimaryPlayer.ClearInputOverride("punchout");
            });
            RunCleanupStepIsolated(phase, "DisconnectCamera", ClearBossCameraLeaseOnDisconnect);
            RunCleanupStepIsolated(phase, "DisconnectMechCamera", ReleaseClientMechCamera);
        }

        private void CloseHostPeer(PeerHandle handle, string reason)
        {
            if (activeTransport == null) return;
            DisconnectReason close = reason == "left" ? DisconnectReason.LocalClose
                : reason == "reliable-overflow" ? DisconnectReason.ProtocolError : DisconnectReason.Timeout;
            activeTransport.Close(handle, close);
        }

        // 主机收到显式离开：摘连接 → 退连接工作 → 释放座位。名册仍由维护节拍广播。
        private void HandlePeerLeaveRequest(PeerHandle from)
        {
            Peer connection;
            if (!peers.TryGetValue(from, out connection) || connection == null)
            {
                peerLeaveRequests++;
                return;
            }
            RemovePeerAndRetire(from);
            DropConnection(from, connection, "left");
            ReleaseDepartedSeat(connection, "explicit-leave");
            LogBoth("Peer left the session explicitly: " + from);
        }

        private void TickPeerMaintenance(float dt)
        {
            if (leavingSession) return;
            if (TickRemoteLeave()) return;
            TickLobbyRemovals();
            FlushRelayedPlayerPoseBatches();
            // A long main-thread stall (level streaming, shader compile)
            // shows up as one huge unscaledDeltaTime frame. Blaming the
            // peers for time we spent frozen kills healthy sessions: their
            // packets were queued and were just pumped this very frame, so
            // only count time during which we were actually able to receive.
            if (dt > 1f) dt = 1f;
            List<PeerHandle> expired = null;
            foreach (KeyValuePair<PeerHandle, Peer> connection in peers)
            {
                connection.Value.lastRx += dt;
                if (connection.Value.lastRx >= EffectivePeerTimeout(connection.Value))
                {
                    if (expired == null) expired = new List<PeerHandle>();
                    expired.Add(connection.Key);
                }
            }
            foreach (KeyValuePair<int, Peer> player in remotePlayers) player.Value.lastRx += dt;
            for (int i = 0; expired != null && i < expired.Count; i++)
            {
                Peer old = peers[expired[i]];
                RemovePeerAndRetire(expired[i]);
                // 大厅保座自行退连接工作并开启 30 秒窗口；局内超时只断连接，不释放座位。
                if (TryHoldLobbySeat(expired[i], old)) continue;
                DropConnection(expired[i], old, "expired");
            }
            if (!rosterAnnouncements.TryBeginAnnouncement(dt, hosting && !IsClient)) return;
            foreach (KeyValuePair<PeerHandle, Peer> connection in peers)
            {
                // Admission owns seat allocation. Maintenance only repeats its result.
                if (connection.Value.contentVerified && connection.Value.assignedSlot > 0)
                    SendTo(BuildSlotAssignment(connection.Value), connection.Key);
            }
            BroadcastRoster();
            byte announcedIdentity;
            if (heartbeatIdentity.TryGetForReplay(out announcedIdentity))
                BroadcastPacket(BuildIdentityPacket(0, announcedIdentity, participantId));
            foreach (KeyValuePair<int, Peer> player in remotePlayers)
                if (player.Value.hasIdentity)
                    BroadcastPacket(BuildIdentityPacket(player.Key, player.Value.charIdentity, player.Value.participantId));
            BroadcastSessionState();
        }

        private void BroadcastSessionState()
        {
            if (!hosting || IsClient || !sessionStarted || sessionEpoch == 0) return;
            // Always resend that descriptor's frozen rules, even if the next generation was announced early.
            FloorDescriptor floor = currentFloorDescriptor;
            if (floor == null) return;
            byte[] template;
            if (!TryBuildFloorDescriptor(floor, "BroadcastSessionState", out template)) return;
            foreach (Peer peer in peers.Values)
            {
                if (peer.assignedSlot <= 0 || peer.lastRx >= EffectivePeerTimeout(peer)) continue;
                byte[] packet = new byte[template.Length];
                Array.Copy(template, packet, template.Length);
                packet[25] = peer.hostResumeRequired ? (byte)1 : (byte)0;
                SendTo(packet, peer.handle);
            }
        }

        private void AcceptSessionControl(byte[] packet)
        {
            int seed = BitConverter.ToInt32(packet, 8);
            int floor = packet[4] == MsgSessionStart ? 1 : BitConverter.ToInt32(packet, 12);
            uint epoch = BitConverter.ToUInt32(packet, 16);
            if (floor < 1 || floor > ushort.MaxValue) return;
            if (epoch == 0) epoch = (uint)((seed - floor * SeedFloorStride) & int.MaxValue);
            bool newSession = !sessionStarted || epoch != sessionEpoch;
            if (sessionStarted && newSession && unchecked((int)(epoch - sessionEpoch)) < 0) return;
            if (newSession)
            {
                ResetClientRecoveryForEpoch(epoch);
                ResetRemotePoseState("session-epoch");
                ResetCombatSession();
                sessionAuthority.AcceptClientEpoch(epoch);
                lobbyReadiness.EnterSession();
                sessionAuthority.ResetLocalFloor();
                ResetHeartStorageSession();
                sessionFloorFollow.BeginClientEpoch();
                ClearEnemies();
                // R3: a client never invents its own income branch.  It drops any
                // local income state and asks the host for the baseline, which
                // carries the branch, the commit and the live coins together.
                ResetIncomeState();
                RequestIncomeBaseline("session-start");
            }
            if (floor < myFloor || (!newSession && floor == myFloor && floor <= lastFollowedFloor)) return;
            if (!newSession && floor > myFloor)
            {
                ClearEnemies();
                BeginBlankFloorNamespace(myFloor, floor);
                ResetHeartStorageFloor();
            }
            sessionFloorFollow.AcceptFloorSeed(seed);
            sessionAuthority.PublishClientFloor(floor);
            InvalidateRemoteFloorPosition();
            GameManager gm = GameManager.Instance;
            if (gm != null && gm.PrimaryPlayer != null && !gm.IsLoadingLevel)
            {
                sessionFloorFollow.RecordFollowedFloor(floor);
                InitializeSeed(seed);
                sessionFloorFollow.ScheduleFollowRetry();
                sessionFloorFollow.ConsumeStart();
                LogBoth("Session " + epoch + " following floor " + floor + " (seed " + seed + ")");
            }
            else
            {
                sessionFloorFollow.WaitForStart();
                LogBoth("Session " + epoch + " waiting for player before floor " + floor);
            }
        }

        // ---------- 规格 B②（Q1/Q2 裁定，第 24 轮）：主机侧的「显式离开」= 离开会话 ----------
        // 第 24 轮新增的三个有界读数（R2：能数就不靠日志行）：
        //   `peerSeatsReleased`  主机侧已释放的座位数（每次显式离开 +1；超时不算）；
        //   `nativeLeaveSendsBlocked`  本端离开后 `SendTo` 挡下的发送次数（证明"一切上行静默"）；
        //   `nativeLeaveIgnoredPackets`  本端离开后丢掉的入站包数（证明不再被会话内消息驱动）。
        private long peerSeatsReleased;
        private long nativeLeaveSendsBlocked;
        private long nativeLeaveIgnoredPackets;

        // 只有主动离队、大厅移除或房主释放缺席席位才结束所有权；调用时已无活连接。
        // 删除名单与槽位回执，避免阻塞检查点或使新主人继承旧序号；保留按身份归档的 runStats。
        private void ReleaseDepartedSeat(Peer seat, string reason)
        {
            if (seat == null) return;
            int slot = seat.assignedSlot;
            Guid identity = seat.participantId;
            ReleaseSteamParticipant(identity);
            if (identity != Guid.Empty)
            {
                participants.Remove(identity);
                // Unlike a timeout, a released seat can start again at drop operation 1.
                dropReceiptWindows.Remove(identity);
                seat.lastDropOperation = 0;
            }
            if (slot > 0)
            {
                ReleaseGhostMinimapForSlot(slot);
                RetireActiveItemAnswersForRebind(slot, Guid.Empty);
                ResetHeartStorageSlot((byte)slot);
                InvalidatePingSlot(slot);
                statsSlotOwners.Remove(slot);
                statsLastSentRevision.Remove(identity);
                playerVitals.Remove(slot);
                ClearSlotVitalsEquipment(slot);
                ReleasePersonalLootSlot(slot);
                statsTable.Remove(slot);
                if (curseBySlot.Remove(slot)) curseRevision++;
                coopLives[slot] = new CoopLife { lifeRevision = GetCoopLife(slot).lifeRevision + 1u };
                rescueSequences.Remove(slot);
                finalReadyVitals.Remove(slot);
            }
            hitHistories.Remove(seat);
            if (identity != Guid.Empty)
            {
                pickupOutcomeCapacityGate.InvalidateFailedReclaim();
                foreach (PickupOutcome outcome in pickupOutcomes.Values)
                {
                    outcome.beneficiaries.Remove(identity);
                    outcome.acknowledged.Remove(identity);
                }
            }
            peerSeatsReleased++;
            LogBoth("Departed seat released (" + reason + "): identity=" + identity.ToString("N")
                + " slot=" + slot + " participants=" + participants.Count
                + " peers=" + peers.Count);
        }
    }
}
