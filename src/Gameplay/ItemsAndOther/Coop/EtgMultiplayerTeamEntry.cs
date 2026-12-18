using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // Signal state is owned by this session, never by the static routing policy.
        private readonly CoopSignalState coopSignals = new CoopSignalState();

        internal struct CoopSignalPort
        {
            private readonly EtgMultiplayerPlugin owner;
            internal CoopSignalPort(EtgMultiplayerPlugin owner) { this.owner = owner; }
            internal CoopSignalState State { get { return owner.coopSignals; } }
            internal bool SessionActive { get { return owner.sessionStarted && !owner.localSessionLeftNatively; } }
            internal bool IsClient { get { return owner.IsClient; } }
            internal bool Connected { get { return owner.link == LinkState.Connected; } }
            internal bool Hosting { get { return owner.hosting; } }
            internal byte Slot { get { return owner.mySlot; } }
            internal int ClientFloor { get { return owner.myFloor; } }
            internal int HostFloor { get { return owner.hostFloorCounter; } }
            internal uint Epoch { get { return owner.sessionEpoch; } }
            internal Guid SessionId { get { return owner.wireSessionId; } }
            internal uint LocalBinding { get { return owner.localOriginBinding; } }
            internal uint Binding { get { return owner.currentEnvelopeBinding; } }
            internal bool ClientReady { get { return !owner.ClientRecoveryBlocked && owner.ClientFloorEstablished(); } }
            internal bool HostReady { get { return !owner.hostFloorLoading && FloorAlreadyStandsHere(owner.currentFloorDescriptor); } }
            internal bool Loading { get { return owner.hostFloorLoading; } }
            internal float Now { get { return Time.unscaledTime; } }
            internal float Timeout { get { return PeerTimeout; } }
            internal Dictionary<PeerHandle, Peer>.ValueCollection Recipients { get { return owner.peers.Values; } }
            internal uint Origin() { return owner.LocalOriginBinding(); }
            internal bool TryAdmit(int slot, uint binding, out Peer player)
            {
                return owner.remotePlayers.TryGetValue(slot, out player) && owner.RemoteIdentityAdmitted(slot, binding, player);
            }
            internal void SendUp(byte[] packet) { owner.SendWorldPacket(packet, owner.manualPeer); }
            internal void Send(byte[] packet, Peer peer) { owner.SendTo(packet, peer.handle); }
        }

        internal void SendCoopPing(float x, float y) { CoopSignalRouting.Ping(new CoopSignalPort(this), x, y); }
        internal void SendCoopPhrase(byte id) { CoopSignalRouting.Phrase(new CoopSignalPort(this), id); }
        private int CoopSignalFloor { get { return CoopSignalRouting.Floor(new CoopSignalPort(this)); } }
        internal bool TryGetCoopPing(int slot, out float x, out float y)
        {
            return coopSignals.TryGetPing(slot, CoopSignalFloor, Time.unscaledTime, out x, out y);
        }
        internal bool TryGetCoopPhrase(int slot, out byte id)
        {
            return coopSignals.TryGetPhrase(slot, CoopSignalFloor, Time.unscaledTime, out id);
        }
        private void HandleCoopSignal(byte[] packet) { CoopSignalRouting.Downlink(new CoopSignalPort(this), packet); }
        private void HandleCoopSignalUplink(byte[] packet, Peer connection)
        {
            CoopSignalRouting.Uplink(new CoopSignalPort(this), packet, connection);
        }

        private readonly FoyerTeamEntryStateCore teamEntry = new FoyerTeamEntryStateCore();
        private bool teamEntryCommitted { get { return teamEntry.Committed; } }
        private float teamLeaveConfirmUntil { get { return teamEntry.LeaveConfirmUntil; } }
        private bool teamRoomJoined { get { return teamEntry.RoomJoined; } }
        private int teamOwnSlot { get { return teamEntry.OwnSlot; } }
        private bool clientTeamEntryGranted { get { return sessionAdmission.ClientTeamEntryGranted; } }

        private bool TeamRoomOpen()
        {
            return Foyer.DoMainMenu && !sessionStarted
                && (SteamHasLobby || hosting || (IsClient && (mySlot > 0 || teamRoomJoined)));
        }

        private LobbyBoardEntry[] TeamRoomEntries()
        {
            if (SteamHasLobby)
            {
                LobbyBoardEntry[] entries = SteamLobbyBoardEntries();
                // Hybrid dual-stack host & Steam clients: append any LAN/UDP teammates from peers/holds/MsgLobbyState.
                if (entries != null)
                {
                    int nextFree = 0;
                    while (nextFree < entries.Length && entries[nextFree].Present) nextFree++;
                    if (hosting && !IsClient && UsesUdpTransport)
                    {
                        int lanAddedMask = 0;
                        foreach (KeyValuePair<PeerHandle, Peer> pair in peers)
                        {
                            if (nextFree >= entries.Length) break;
                            Peer p = pair.Value;
                            if (p == null || p.assignedSlot <= 0 || p.assignedSlot > MaxPeers || IsSteamPeerHandle(pair.Key)) continue;
                            lanAddedMask |= (1 << p.assignedSlot);
                            string peerName;
                            if (!lobbyNames.TryGetValue(p.assignedSlot, out peerName) || string.IsNullOrEmpty(peerName))
                                peerName = MenuText("LAN Player ", "局域网队员 ") + (p.assignedSlot + 1);
                            entries[nextFree++] = new LobbyBoardEntry {
                                Present = true,
                                Name = peerName,
                                Host = false,
                                Self = false,
                                Reconnecting = (lobbyHoldMask & (1 << p.assignedSlot)) != 0,
                                Origin = PeerTransportOrigin.Lan,
                            };
                        }
                        byte steamOrigin = ConnectedLobbySteamOriginMask();
                        for (int slot = 1; slot <= MaxPeers && nextFree < entries.Length; slot++)
                        {
                            int bit = 1 << slot;
                            if ((lanAddedMask & bit) != 0 || (steamOrigin & bit) != 0) continue;
                            if ((lobbyHoldMask & bit) == 0 && (lobbyMembers & bit) == 0) continue;
                            string peerName;
                            if (!lobbyNames.TryGetValue(slot, out peerName) || string.IsNullOrEmpty(peerName))
                                peerName = MenuText("LAN Player ", "局域网队员 ") + (slot + 1);
                            entries[nextFree++] = new LobbyBoardEntry {
                                Present = true,
                                Name = peerName,
                                Host = false,
                                Self = false,
                                Reconnecting = (lobbyHoldMask & bit) != 0,
                                Origin = PeerTransportOrigin.Lan,
                            };
                        }
                    }
                    else if (IsClient && lobbyMembers != 0)
                    {
                        int ownSlot = mySlot > 0 ? mySlot : teamOwnSlot;
                        for (int slot = 1; slot <= MaxPeers && nextFree < entries.Length; slot++)
                        {
                            int bit = 1 << slot;
                            if ((lobbyMembers & bit) == 0 || (lobbySteamOriginMask & bit) != 0) continue;
                            string peerName;
                            if (!lobbyNames.TryGetValue(slot, out peerName) || string.IsNullOrEmpty(peerName))
                                peerName = MenuText("LAN Player ", "局域网队员 ") + (slot + 1);
                            entries[nextFree++] = new LobbyBoardEntry {
                                Present = true,
                                Name = peerName,
                                Host = false,
                                Self = slot == ownSlot,
                                Reconnecting = (lobbyHoldMask & bit) != 0,
                                Origin = PeerTransportOrigin.Lan,
                            };
                        }
                    }
                }
                return entries;
            }
            LobbyBoardEntry[] lanEntries = new LobbyBoardEntry[4];
            byte members = hosting && !IsClient ? ConnectedLobbyMembers() : lobbyMembers;
            int own = IsClient ? (mySlot > 0 ? mySlot : teamOwnSlot) : 0;
            for (int i = 0; i < 4; i++)
            {
                string name;
                if (!lobbyNames.TryGetValue(i, out name) || string.IsNullOrEmpty(name))
                    name = i == own ? localPlayerName : i == 0 ? MenuText("Host", "房主") : MenuText("Player ", "队员 ") + (i + 1);
                lanEntries[i] = new LobbyBoardEntry {
                    Present = (members & (1 << i)) != 0 || i == own, Name = name,
                    Self = i == own, Host = i == 0, Reconnecting = (lobbyHoldMask & (1 << i)) != 0
                        || (i == 0 && TeamHostDisconnected()),
                    Origin = (lobbySteamOriginMask & (1 << i)) != 0 ? PeerTransportOrigin.Steam : PeerTransportOrigin.Lan,
                };
            }
            return lanEntries;
        }

        private void TickTeamRoom()
        {
            if (!TeamRoomOpen()) return;
            if (IsClient)
            {
                teamEntry.ObserveClientSlot(mySlot);
                if (TeamHostDisconnected())
                {
                    if (lobbyHostLostAt < 0f) lobbyMembership.BeginHostLoss(Time.unscaledTime);
                    if (Time.unscaledTime - lobbyHostLostAt >= LobbyReconnectHoldSeconds)
                    {
                        CloseTeamRoom(MenuText("Host connection lost; left the team.",
                            "房主连接中断，重连超时，已离开队伍。"), true);
                        return;
                    }
                }
                else lobbyMembership.ClearHostLoss();
            }
            if (hosting && !IsClient)
            {
                UpdateLobbyHolds();
                if (lobbyEpoch == 0)
                {
                    lobbyMembership.BeginHostEpoch(unchecked((uint)Environment.TickCount), lobbyRetiredEpoch);
                }
                byte members = ConnectedLobbyMembers();
                bool holdChanged = lastPublishedLobbyHoldMask != lobbyHoldMask;
                if (lobbyMembers != members || holdChanged)
                {
                    if (lobbyMembers != members)
                    {
                        lobbyMembership.ReconcileMembers(members);
                        ResetLobbyReadiness();
                    }
                    lobbyMembership.PublishHeldSeats(lobbyHoldMask);
                    if (SteamHasLobby && SteamIsHostSide()) SetSteamRoomJoinable(true, "lobby");
                }
                if (Time.unscaledTime >= lobbyBroadcastAt) SendLobbyState();
            }
            else if (Time.unscaledTime >= lobbyNameAt)
            {
                SendOwnLobbyName();
                lobbyMembership.TeamNameSent(Time.unscaledTime);
            }
        }

        private void ShowTeamRoom()
        {
            if (networkMainMenu == null)
                networkMenuJoinView.BindMainMenu(UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>());
            if (networkMainMenu == null) return;
            teamEntry.JoinRoom(IsClient ? mySlot : 0);
            if (networkMenu == null) CreateNativeNetworkMenu(networkMainMenu);
            SetNativeMenuButtonsVisible(false);
            networkMenu.IsVisible = true;
            if (!dfGUIManager.ModalStackContainsControl(networkMenu)) dfGUIManager.PushModal(networkMenu);
            SetNetworkMenuView(NetworkMenuView.Steam);
        }

        private bool TeamHostDisconnected()
        {
            return IsClient && (mySlot == 0 || link != LinkState.Connected
                || (activeTransportKind == TransportKind.Steam && (steamLobby == null
                    || !SteamHasLobby || steamLobby.Phase == SteamLobbyPhase.Suspended
                    || steamLobby.Phase == SteamLobbyPhase.Reconnecting)));
        }

        private string TeamRoomNoticeText()
        {
            if (TeamHostDisconnected())
            {
                int remaining = Mathf.CeilToInt(Mathf.Max(0, LobbyReconnectHoldSeconds
                    - (lobbyHostLostAt < 0 ? 0 : Time.unscaledTime - lobbyHostLostAt)));
                return MenuText("Host connection lost. Reconnecting: ", "房主连接中断，正在重连：")
                    + remaining + "s";
            }
            if (SteamHasLobby && !string.IsNullOrEmpty(steamError)) return steamError;
            return Time.unscaledTime < steamNoticeCore.Until ? steamNoticeCore.Text : "";
        }

        private bool StartTeamCharacterSelection()
        {
            if (!hosting || IsClient || !TeamRoomOpen() || teamEntryCommitted
                || !GameManager.HasInstance || GameManager.Instance.IsLoadingLevel
                || !LobbyAdmissionsClear()) return false;
            if (networkMainMenu == null)
                networkMenuJoinView.BindMainMenu(UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>());
            if (networkMainMenu == null) return false;
            // The menu-to-character-select permission is independent of the later
            // dungeon StartCommit. Repeated slot assignments repair a lost grant.
            teamEntry.CommitEntry();
            foyerLobbySelection.Collapse();
            foreach (KeyValuePair<PeerHandle, Peer> pair in peers)
                if (pair.Value.assignedSlot > 0 && pair.Value.contentVerified)
                    SendTo(BuildSlotAssignment(pair.Value), pair.Key);
            rosterAnnouncements.AnnounceOnNextTick();
            EnterFoyerFromNetworkMenu();
            return true;
        }

        private void LeaveTeamRoom()
        {
            if (!TeamRoomOpen()) return;
            if (Time.unscaledTime > teamLeaveConfirmUntil)
            {
                teamEntry.BeginLeaveConfirmation(Time.unscaledTime);
                return;
            }
            CloseTeamRoom("", true);
        }

        private void ClearPendingSteamJoin()
        {
            networkMenuJoinView.ClearSteamJoin();
        }

        // Room leave, panel stop and replacement are immediate. Notify the old
        // binding before reset; Steam teardown must see the cleared local session.
        private void LeaveNetworkSession(string reason, bool notifyPeers)
        {
            byte[] leave = BuildPacket(MsgLeaveSession, 0, Vector3.zero);
            if (notifyPeers && hosting && !IsClient)
            {
                foreach (KeyValuePair<PeerHandle, Peer> peer in peers)
                    if (peer.Value.assignedSlot > 0)
                        for (int i = 0; i < NativeLeaveSendCount; i++) SendTo(leave, peer.Key);
            }
            else if (notifyPeers && HasManualPeer)
                NotifyManualPeerOfLeave(leave);
            ResetLocalSessionState();
            SteamSessionTeardown(reason);
            ClearPendingSteamJoin();
            steamNoticeCore.Clear();
        }

        private void CloseTeamRoom(string message, bool notifyPeers)
        {
            LeaveNetworkSession("team-leave", notifyPeers);
            connectionState.SetLinkError(message);
            SetNetworkMenuView(NetworkMenuView.Choose);
            networkMenuStatus.Text = message;
        }
    }
}
