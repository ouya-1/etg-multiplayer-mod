using System;
using System.Collections.Generic;
using System.Net;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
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
        // R12（计划 14.3.2）：会话满而拒掉一个**新**参与者的次数。座位是留给原来那个人的
        // （离局保留），所以"另一个人想坐这张椅子"得到的答案是拒绝，而不是接手他的统计；
        // 这条计数就是这个答案的可读证据。
        private long sessionFullRejections;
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
        private float peerAnnounceTimer;
        private float identityAnnounceTimer;
        private uint rosterRevision = 1;
        private uint lastRosterRevision;
        private uint lastRosterEpoch;
        private bool hasRosterRevision;
        private uint sessionEpoch;
        private bool followingHostLoad;

        private static bool IsPlayerPacket(byte type)
        {
            return type == MsgPlayerState || type == MsgHeartbeat || type == MsgIdentity;
        }

        // Older hosts ignore unknown Hello bits but check the exact online layout
        // on both Hello and SlotAssign. Include the required layout in both offers.
        private void StampSessionOffer(byte[] packet)
        {
            if (packet[4] == MsgHello) packet[7] |= HelloBoundVisualPages;
            CompatCatalogHello.Write(packet, packet.Length - CompatCatalogHello.TrailerBytes,
                pickupWireMap.CatalogStamp, pickupWireMap.LayoutStamp ^ BoundSessionLayoutMask);
        }

        private void HandleSessionHello(byte[] packet, PeerHandle from)
        {
            if (!hosting || IsClient) return;
            if (packet.Length != ContentManifest.HelloSize + CompatCatalogHello.TrailerBytes
                || (packet[7] & HelloBoundVisualPages) == 0)
            {
                protocolMismatchRejects++;
                SendTo(BuildPacket(MsgReject, 0, Vector3.zero, RejectReasonProtocol), from);
                return;
            }
            // Decode the online stamp for the existing manifest/identity gate.
            packet[ContentManifest.HelloSize + 8] ^= BoundSessionLayoutMask;
            try { HandleParticipantHello(packet, from); }
            finally { packet[ContentManifest.HelloSize + 8] ^= BoundSessionLayoutMask; }
        }

        private Guid assignedAdmissionAttempt;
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
                TeamEntryWire.AssignmentSize, pickupWireMap.CatalogStamp,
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
            currentDatagramQueueDelay = pendingDatagramQueueDelay;
            pendingDatagramQueueDelay = 0.0;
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
                    out envelope, out ownedInner, out batchCount);
            else if (type == StateFrameCoalesceWire.Message)
                complete = false;
            else
            {
                data = owned ? wireData : CopyPacket(wireData, offset, count);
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
            if (IsClient)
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
                    linkError = rejectError;
                    if (loadingLevel)
                    {
                        pendingSteamRemovedReturnToMenu = true;
                    }
                    else if (inDungeon)
                    {
                        if (GameManager.Instance.IsPaused) GameManager.Instance.ForceUnpause();
                        GameManager.Instance.LoadMainMenu();
                        reopenNetworkMenuAfterLeave = true;
                    }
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
                sinceLastRx = 0f;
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
                    if (type == MsgGoopChunk) unwrappedGoopChunkDrops++;
                    else if (type == MsgGoopBaselineBegin) unwrappedGoopBeginDrops++;
                    else if (type == MsgGoopBaselineEnd) unwrappedGoopEndDrops++;
                    return;
                }
                if (mySlot != 0)
                {
                    link = LinkState.Connected;
                    linkError = "";
                }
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
                        if (sessionChanged) clientTeamEntryGranted = false;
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
                        clientHostResumeRequired = true;
                        clientRecoveryRequired = false;
                        pendingClientJournal = null;
                    }
                    if (data[6] == 1 && !clientHostResumeRequired
                        && (!sessionStarted || clientRecoveryCompletedEpoch != sessionEpoch))
                        clientRecoveryRequired = true;
                    if (firstSlotAssignment || sessionChanged || bindingChanged || mySlot != data[5])
                        ClearLocalActiveItemBinding(mySlot, data[5], sessionChanged, false);
                    if (mySlot != data[5])
                    {
                        mySlot = data[5];
                        lastSentIdentity = 255;
                        RemoveRemotePlayer(mySlot);
                        LogBoth("Host assigned us slot " + mySlot);
                    }
                    link = LinkState.Connected;
                    linkError = "";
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
                        lobbyGameplayBeginSeen = true;
                    }
                    if (clientHotJoinWarpPending && currentFloorDescriptor != null
                        && currentFloorDescriptor.generation == 1 && mySlot > 0
                        && (currentFloorDescriptor.lobbyMembers & (1 << mySlot)) != 0)
                    {
                        clientHotJoinWarpPending = false;
                        clientHotJoinWarpFloor = 0;
                    }
                    if (!pendingRuleEditMenu) clientTeamEntryGranted |= data[44] == 1;
                    if (firstSlotAssignment)
                    {
                        clientReadyAdvertisedEpoch = 0u;
                        clientReadyAdvertisedFloor = -1;
                    }
                    // UDP can deliver the first descriptor before our seat, and reconnect can
                    // rebind manualPeer while clientFloorWait is active. Keep waiter host/wire/slot aligned.
                    if (clientFloorWait != null && clientFloorWait.epoch == sessionEpoch
                        && clientFloorWait.generation == myFloor)
                    {
                        clientFloorWaitHost = manualPeer;
                        clientFloorWaitWire = wireSessionId;
                        clientFloorWaitSlot = mySlot;
                    }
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
                if (IsPlayerPacket(type))
                {
                    ApplyRemotePlayerPacket(data, data[5], from);
                    return;
                }
                DispatchClientWorldPacket(data, from);
                return;
            }

            if (HandleRemovedPeerPacket(wireData, from, offset)) return;
            if (type == MsgIdentity)
            {
                HandleIdentityAnnouncement(data, from);
                return;
            }
            if (type == MsgHello)
            {
                HandleSessionHello(data, from);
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
            sinceLastRx = 0f;
            if (peer.recoveryRequired) return;
            if (!hosting) return;
            if (peer.assignedSlot == 0)
            {
                if (!peer.contentVerified)
                {
                    // R5 (plan 8.2.6): the join-time content gate cannot be
                    // bypassed by pinging before the handshake completes.
                    contentManifestRejections++;
                    RemovePeerAndRetire(from);
                    SendTo(BuildPacket(MsgReject, 0, Vector3.zero, RejectReasonContentManifest), from);
                    return;
                }
                peer.assignedSlot = NextFreeSlot();
                if (peer.assignedSlot == 0)
                {
                    RemovePeerAndRetire(from);
                    sessionFullRejections++;
                    SendTo(BuildPacket(MsgReject, 0, Vector3.zero, 1), from);
                    return;
                }
                rosterRevision++;
                created = true;
                LogBoth("Session OPEN - assigned slot " + peer.assignedSlot + " to " + from);
            }
            if (created || data[5] != peer.assignedSlot)
                SendTo(BuildSlotAssignment(peer), from);
            ApplyRemotePlayerPacket(data, peer.assignedSlot, from);
            RelayPlayerPacket(data, peer.assignedSlot, from);
            if (created) BroadcastRoster();
            link = LinkState.Connected;
            linkError = "";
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
            playerItemPoofSendNotConnected += playerItemPoofQueue.Count;
            playerItemPoofQueue.Clear();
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
                    envelopeRejects++;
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
            frame.clip = data[7];
            frame.frame = data[20];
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

        private readonly PendingRelayPose[] relaySlots = new PendingRelayPose[MaxPeers + 1];
        private readonly byte[][] relayPackets = new byte[PlayerPoseBatchWire.Limit + 1][];
        private readonly byte[][] relaySamples = new byte[PlayerPoseBatchWire.Limit][];
        private readonly uint[] relayOrigins = new uint[PlayerPoseBatchWire.Limit];
        private bool relayPending;

        private void RelayRemotePose(byte[] inner, int assignedSlot, PeerHandle origin, uint binding)
        {
            if (wireSessionId == Guid.Empty || assignedSlot <= 0 || assignedSlot > MaxPeers
                || inner.Length != PlayerStatePacketSize || binding == 0) return;
            PendingRelayPose sample = relaySlots[assignedSlot];
            if (sample == null) relaySlots[assignedSlot] = sample = new PendingRelayPose();
            Array.Copy(inner, sample.Bytes, inner.Length);
            sample.Bytes[5] = (byte)assignedSlot;
            sample.Source = origin;
            sample.Binding = binding;
            relayPending = true;
        }

        private void ClearRelayPoses()
        {
            relayPending = false;
            for (int i = 1; i < relaySlots.Length; i++)
                if (relaySlots[i] != null) relaySlots[i].Binding = 0;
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
                    for (int slot = 1; slot < relaySlots.Length; slot++)
                    {
                        PendingRelayPose sample = relaySlots[slot];
                        Peer sender;
                        if (sample == null || sample.Binding == 0 || sample.Source.Equals(target.Key)
                            || slot == target.Value.assignedSlot || !peers.TryGetValue(sample.Source, out sender)
                            || sender.assignedSlot != slot || sender.originBinding != sample.Binding
                            || (sessionStarted && BitConverter.ToUInt16(sample.Bytes, 22) != hostFloorCounter)
                            || sender.transportRecoveryPending || sender.recoveryRequired || !sender.contentVerified) continue;
                        relaySamples[count] = sample.Bytes;
                        relayOrigins[count++] = sample.Binding;
                    }
                    if (count == 0) continue;
                    if (count == 1)
                    {
                        byte[] packet = poseSendBuffer.Rent(WorldEnvelopeSize + PlayerStatePacketSize);
                        try
                        {
                            EnvelopeCodec.WriteInto(packet, relaySamples[0], WireProtocol.ScopeFloor,
                                BitConverter.ToUInt16(relaySamples[0], 22), sessionEpoch, wireSessionId, relayOrigins[0]);
                            SendTo(packet, target.Key);
                        }
                        finally { poseSendBuffer.Return(packet); }
                        continue;
                    }
                    // SendTo consumes synchronously. Cache exact-length datagrams by fan-in.
                    byte[] batch = relayPackets[count];
                    if (batch == null) relayPackets[count] = batch = new byte[PlayerPoseBatchWire.Header
                        + count * (PlayerPoseBatchWire.Prefix + PlayerStatePacketSize)];
                    if (!PlayerPoseBatchWire.TryEncodeBatch(batch, relaySamples, relayOrigins, count, PlayerStatePacketSize))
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
            foreach (KeyValuePair<PeerHandle, Peer> connection in peers)
                if (connection.Value.assignedSlot > 0 && connection.Value.lastRx < PeerTimeout)
                    mask |= (byte)(1 << connection.Value.assignedSlot);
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
            if (hasRosterRevision && lastRosterEpoch == epoch
                && (unchecked((int)(revision - lastRosterRevision)) < 0
                    || (revision == lastRosterRevision && packet[6] != identityRosterMask))) return;
            Peer rosterSource;
            if (!peers.TryGetValue(manualPeer, out rosterSource) || rosterSource == null) return;
            Guid wire = wireSessionId;
            PeerHandle host = manualPeer;
            byte localSlot = mySlot;
            uint localBinding = localOriginBinding;
            object lease = new object();
            identityRosterLease = lease;
            hasRosterRevision = true;
            lastRosterEpoch = epoch;
            lastRosterRevision = revision;
            int mask = packet[6];
            identityRosterMask = packet[6];
            reconnectWait.Accept(this, packet);
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                Peer currentSource;
                if (!IsClient || wireSessionId != wire || !manualPeer.Equals(host)
                    || mySlot != localSlot || localOriginBinding != localBinding
                    || (sessionStarted ? sessionEpoch : 0u) != epoch
                    || !object.ReferenceEquals(identityRosterLease, lease)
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

        // Every per-connection structure is dropped together.  Hit queues are
        // drained for this peer, deferred host environment requests, blank
        // transactions and queued blank replays owned by it are discarded,
        // and its ledgers are cleared so a reconnect starts a fresh
        // generation.
        private void DiscardConnectionWork(Peer connection)
        {
            if (connection == null) return;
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
            if (!IsClient) CaptureDrillParticipantPosition(connection);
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
            ClearCompanionPetSlot(connection.assignedSlot);
            ClearPlayerBurnBurstSlot(connection.assignedSlot);
            ClearPlayerCosmicSlot(connection.assignedSlot);
            ClearCompatPersistentVisualSlot(connection.assignedSlot);
            ClearPlayerBattleStandardSlot(connection.assignedSlot);
            ClearPlayerRageFaceSlot(connection.assignedSlot);
            ClearPlayerJetpackSlot(connection.assignedSlot);
            ClearGunLightSlot(connection.assignedSlot);
            ClearTalkingGunSlot(connection.assignedSlot);
            ClearBlackHolePresentationSlot(connection.assignedSlot);
            ClearInstantSingleVisualSlot(connection.assignedSlot);
            ClearCompatProjectileImpactVfxSlot(connection.assignedSlot);
            ClearCompatAttachedVfxSlot(connection.assignedSlot);
            ClearCompatWorldPointVfxSlot(connection.assignedSlot);
            coinAttractSnapshotFrame = -1;
            if (!IsClient && connection.assignedSlot > 0)
            {
                CleanupSlotFromAllMineCarts(connection.assignedSlot);
                goopPeerSentDefFingerprints.Remove(connection.assignedSlot);
            }
            else if (IsClient)
            {
                GameManager gmCart = GameManager.HasInstance ? GameManager.Instance : null;
                ReleaseLocalCartRole(gmCart != null ? gmCart.PrimaryPlayer : null);
                cartRiders.Clear();
                cartDrivers.Clear();
            }
            ReleasePeerOrigin(connection);
            ReleasePeerPoseNamespace(connection);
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
            ClearPlayerCigaretteSlot(slot);
            ClearPlayerDownwellAfterImageSlot(slot);
            ClearPlayerBurnBurstSlot(slot);
            ClearPlayerCosmicSlot(slot);
            ClearCompatPersistentVisualSlot(slot);
            ClearPlayerBattleStandardSlot(slot);
            ClearPlayerRageFaceSlot(slot);
            ClearPlayerJetpackSlot(slot);
            ClearGunLightSlot(slot);
            ClearTalkingGunSlot(slot);
            ClearBlackHolePresentationSlot(slot);
            ClearInstantSingleVisualSlot(slot);
            ClearCompatProjectileImpactVfxSlot(slot);
            ClearCompatAttachedVfxSlot(slot);
            ClearCompatWorldPointVfxSlot(slot);
            coinAttractSnapshotFrame = -1;
            if (!IsClient && slot > 0)
            {
                CleanupSlotFromAllMineCarts(slot);
                goopPeerSentDefFingerprints.Remove(slot);
            }
            ClearCompanionPetSlot(slot);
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
            foreach (KeyValuePair<int, RescueChannel> channel in new List<KeyValuePair<int, RescueChannel>>(rescueChannels))
                if (channel.Key == slot || channel.Value.target == slot)
                    CancelRescueChannel(channel.Key, LifeReasonRescuerLost);
            if (localRescueTarget == slot) localRescueTarget = -1;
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
            mySlot = 0;
            lastSentIdentity = 255;
            hasRosterRevision = false;
            rosterRevision++;
            ClearPingSnapshot();
            peerAnnounceTimer = 0f;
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
            playerItemPoofSendNotConnected += playerItemPoofQueue.Count;
            playerItemPoofQueue.Clear();
            ResetCompatWorldPointVfxState(true);
            kickableKickAudioSendNotConnected += kickableKickAudioQueue.Count
                + (kickableKickAudioPending == null ? 0 : kickableKickAudioPending.count);
            kickableKickAudioQueue.Clear();
            kickableKickAudioPending = null;
        }

        // 一条连接的死亡清理（超时、显式离开共用这一份）：每连接的队列/账本必须随连接一起消失，
        // 旧事务号绝不能压住新请求，排队的工作也绝不能在对端走后被应用（Review P1-02/P1-03）。
        // 这是四端实跑验证过的那条路径——主机侧收 `MsgLeaveSession` 复用它，不新造第二套。
        private void DropConnection(PeerHandle handle, Peer old, string reason)
        {
            if (!sessionStarted && hosting && !IsClient) ResetLobbyReadiness();
            if (!sessionStarted && hosting && !IsClient && old.assignedSlot > 0)
                lobbyFoyerMask &= (byte)~(1 << old.assignedSlot);
            if (!sessionStarted || old.participantId == Guid.Empty) hitHistories.Remove(old);
            DiscardConnectionWork(old);
            if (IsClient)
            {
                ResetRatMazeRecoveryBaseline();
                if (gunSoulReset != null) BeginGunSoulWorldRecovery();
                ClearBossRevival();
                ClearChestRevival();
                ClearCookieRevival();
                SetCoopChestMode(false);
                admissionAttemptId = Guid.NewGuid();
                pendingDrillRoomEvents.Clear();
                ReleaseDrillRoomsOnDisconnect();
                ClearBossAssemblies();
                ClearHeroSacrifice();
                ClearPastScene();
                CancelLocalClone();
                ClearPingSnapshot();
                ClearPlayerShotState();
                ClearCoopPastDuel();
                ClearSuperhotClock();
                ClearNetworkChallengeRooms();
                ClearRoomChallengePlaceables();
                ClearGhostCorpses();
                ClearAuthoredAudioPlayback();
                if (personalPauseActive)
                {
                    EndPersonalBook();
                    HandoffPersonalPause();
                }
                foreach (int slot in new List<int>(remotePlayers.Keys)) RemoveDoctorParticipant(slot);
                ClearGhosts();
                ClearRemotePlayers();
                ResetMidRunJoinState(preserveLocalGhostWait: true);
                ResetMapTeleportPending();
                EndClientBossIntro();
                ClearClientDisconnectExtras();
                ClearBossDeathView();
                ResetCameraZoomLeases();
                ClearBossMusicState();
                ClearTreadnaughtPresentation();
                mySlot = 0;
                ClearPendingEnemyHits();
                hasRosterRevision = false;
                link = LinkState.Connecting;
                linkError = "Host timed out; reconnecting.";
                if (reason == "expired") HandleSteamClientPeerTimeout();
            }
            else
            {
                if (reason != "removed") CloseHostPeer(handle, reason);
                if (hosting)
                {
                    if (old.assignedSlot > 0)
                    {
                        if (old.assignedSlot == heroSacrificeSlot) ClearHeroSacrifice();
                        shrineLedger.ReleaseReservationsForSlot(old.assignedSlot, old.originBinding);
                        RemoveRemotePlayer(old.assignedSlot);
                    }
                    lobbyNames.Remove(old.assignedSlot);
                    if (!sessionStarted && old.participantId != Guid.Empty)
                    {
                        participants.Remove(old.participantId);
                        ReleaseSteamParticipant(old.participantId);
                    }
                    rosterRevision++;
                }
            }
            // 第 16 轮（会话丢失定性，纯读数）：超时这条路径必须先把现场固定下来再清理——
            // 清理会把 `peers` 里的记录摘掉，之后任何"它最后发来的是什么/我们还在不在发"都无从查起。
            if (reason == "expired") DumpLinkLedger(old, reason);
            LogBoth("Connection " + reason + ": " + handle + " slot=" + old.assignedSlot);
        }

        private void CloseHostPeer(PeerHandle handle, string reason)
        {
            if (activeTransport == null) return;
            DisconnectReason close = reason == "left" ? DisconnectReason.LocalClose
                : reason == "reliable-overflow" ? DisconnectReason.ProtocolError : DisconnectReason.Timeout;
            activeTransport.Close(handle, close);
        }

        // 主机侧：客户端**显式**离开（暂停菜单的 LEAVE MULTIPLAYER，或规格 B 的原生"保存并退出"）。
        // 走的就是 8s 超时那条清理路径；名册的下一次广播由 `TickPeerMaintenance` 的 0.5s 拍子负责，
        // 所以其余客户端看到"少了一个人"的时刻与超时那条路完全一致。
        private void HandlePeerLeaveRequest(PeerHandle from)
        {
            Peer connection;
            if (!peers.TryGetValue(from, out connection) || connection == null)
            {
                peerLeaveRequests++;
                return;
            }
            RemovePeerAndRetire(from);
            LogBoth("Peer left the session explicitly: " + from);
            DropConnection(from, connection, "left");
            // Q1 裁定（第 24 轮）：显式离开 = 离开会话 ⇒ 名单/座位与按槽位的权威读数一并释放。
            // 超时（"expired"）那条路**不**走这里：断线仍按 P5-29 保留座位与原身份坐等重连。
            ReleaseDepartedSeat(connection, "explicit-leave");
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
                // 设计 §8：大厅阶段掉线保留席位 30 秒（原身份可重连回原席位）；开局后走原清理。
                if (TryHoldLobbySeat(expired[i], old)) continue;
                DropConnection(expired[i], old, "expired");
            }
            peerAnnounceTimer -= dt;
            if (!hosting || IsClient || peerAnnounceTimer > 0f) return;
            peerAnnounceTimer = 0.5f;
            foreach (KeyValuePair<PeerHandle, Peer> connection in peers)
            {
                // Admission owns seat allocation. Maintenance only repeats its result.
                if (connection.Value.contentVerified && connection.Value.assignedSlot > 0)
                    SendTo(BuildSlotAssignment(connection.Value), connection.Key);
            }
            BroadcastRoster();
            if (lastSentIdentity != 255)
                BroadcastPacket(BuildIdentityPacket(0, lastSentIdentity, participantId));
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
                sessionEpoch = epoch;
                sessionStarted = true;
                lobbyStage = 0;
                lobbyAcks = 0;
                lobbyReady = 0;
                lobbySeconds = 0;
                lobbyReadyPending = false;
                myFloor = 0;
                ResetHeartStorageSession();
                lastFollowedFloor = 0;
                followLoadTimer = -1f;
                pendingStartSeen = false;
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
            sessionSeedCache = seed;
            myFloor = floor;
            InvalidateRemoteFloorPosition();
            GameManager gm = GameManager.Instance;
            if (gm != null && gm.PrimaryPlayer != null && !gm.IsLoadingLevel)
            {
                lastFollowedFloor = floor;
                InitializeSeed(seed);
                followLoadTimer = 1.5f;
                pendingStartSeen = false;
                LogBoth("Session " + epoch + " following floor " + floor + " (seed " + seed + ")");
            }
            else
            {
                pendingStartSeen = true;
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

        // 离开者从 `peers` 被摘掉还不够：`participants` 是**名单/座位**，而 `DropConnection` 只在
        // 会话尚未开始时才删它（会话已开始就"离局保留"，那是 P5-29 断线重连的语义）。于是三件事一起坏：
        //   ① `TryBeginHostCheckpoint` 遍历**全部** participants，任一条目不在 `peers` 里就直接失败
        //      （"Checkpoint skipped: a previous participant is offline or recovering."）⇒ 一人主动
        //      离局后，本局此后**每一次换层都不再产生主机检查点**，P5-29 的主机续局/幸存端恢复失去依据；
        //   ② `ParticipantSlotReserved` 让座位永远留给一个不会再回来的人 ⇒ 新身份永远坐不上这张椅子
        //      （`Hello refused: every seat is held for its participant`）；
        //   ③ 同一玩家的下一次加入会因 `restarted` 判定被当成**断线恢复**（拉回离局前的装备/血量日志），
        //      而同一进程回来又走"新加入"——同一个动作两套语义。
        // 释放的边界：
        //   · 身份级的战绩**不丢**：`runStats[slot]` 保留（`departed` 由 `Combat.GetRunStats` 自动置位），
        //     座位被新主人接手时由既有逻辑按身份归档进 `participantHistory`（Combat.cs 的槽位易主分支）；
        //   · 只清**按槽位**存的权威侧读数——不清的话，同一座位新主人的上行会被旧主人的序号吃掉
        //     （`AcceptPlayerVitals` 拒 `sequence <= previous`），结算的"最终状态回执"也会张冠李戴；
        //   · 结算完整性随之不再把该座位算作"缺端"（`SettlementIntegrityNow` 的判据是"有主人却连不上"，
        //     名单里已经没有人 ⇒ 自然不标），该参与者的行仍以 `departed` 留在结果表里（Q2）。
        // 为什么清这些表是安全的（逐个核过默认读行为，Main 要求的"先给证据再删"）：
        //   `playerVitals` 缺失 ⇒ `AcceptPlayerVitals` 的 `previous == null` 分支直接接受新记录；
        //   `rescueSequences` 缺失 ⇒ `TryGetValue` 失败用默认 0，恢复回执里的救援序号取 0；
        //   `finalReadyVitals` 只在结算里对 `peers` 里的**活连接**读，缺条目不影响别人；
        //   `curseBySlot` 缺失 ⇒ 下一次上报必然算"变了"（`NotePlayerCurse` 的幂等判据），更保守；
        //   `statsSlotOwners` 缺失 ⇒ 只用于"座位易主"识别，缺失等于首次登记；
        //   `hitHistories` 按 `Peer` 对象存：条目摘掉后 `SettlementPendingBacklog` 不再把
        //                一个已经走掉的人"未落地的事务"算进结算积压。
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
                statsTable.Remove(slot);
                curseBySlot.Remove(slot);
                coopLives[slot] = new CoopLife { lifeRevision = GetCoopLife(slot).lifeRevision + 1u };
                rescueSequences.Remove(slot);
                finalReadyVitals.Remove(slot);
            }
            hitHistories.Remove(seat);
            if (identity != Guid.Empty)
            {
                pickupOutcomeCapacityBlocked = false;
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
