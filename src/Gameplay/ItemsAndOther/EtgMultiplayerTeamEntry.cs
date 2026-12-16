using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private bool teamEntryCommitted;
        private bool clientTeamEntryGranted;
        private float teamLeaveConfirmUntil;
        private bool teamRoomJoined;
        private int teamOwnSlot;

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
                if (mySlot > 0) teamOwnSlot = mySlot;
                if (TeamHostDisconnected())
                {
                    if (lobbyHostLostAt < 0f) lobbyHostLostAt = Time.unscaledTime;
                    if (Time.unscaledTime - lobbyHostLostAt >= LobbyReconnectHoldSeconds)
                    {
                        CloseTeamRoom(MenuText("Host connection lost; left the team.",
                            "房主连接中断，重连超时，已离开队伍。"), true);
                        return;
                    }
                }
                else lobbyHostLostAt = -1f;
            }
            if (hosting && !IsClient)
            {
                UpdateLobbyHolds();
                if (lobbyEpoch == 0)
                {
                    lobbyEpoch = unchecked((uint)Environment.TickCount);
                    if (lobbyEpoch == 0 || lobbyEpoch == lobbyRetiredEpoch) lobbyEpoch++;
                    if (lobbyEpoch == 0) lobbyEpoch = 1;
                    lobbyRevision = 1;
                }
                byte members = ConnectedLobbyMembers();
                bool holdChanged = lastPublishedLobbyHoldMask != lobbyHoldMask;
                if (lobbyMembers != members || holdChanged)
                {
                    if (lobbyMembers != members)
                    {
                        lobbyMembers = members;
                        ResetLobbyReadiness();
                    }
                    lastPublishedLobbyHoldMask = lobbyHoldMask;
                    if (SteamHasLobby && SteamIsHostSide()) SetSteamRoomJoinable(true, "lobby");
                }
                if (Time.unscaledTime >= lobbyBroadcastAt) SendLobbyState();
            }
            else if (Time.unscaledTime >= lobbyNameAt)
            {
                SendOwnLobbyName();
                lobbyNameAt = Time.unscaledTime + 1f;
            }
        }

        private void ShowTeamRoom()
        {
            if (networkMainMenu == null)
                networkMainMenu = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
            if (networkMainMenu == null) return;
            teamRoomJoined = true;
            teamOwnSlot = IsClient ? mySlot : 0;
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
            return Time.unscaledTime < steamNoticeUntil ? steamNotice : "";
        }

        private bool StartTeamCharacterSelection()
        {
            if (!hosting || IsClient || !TeamRoomOpen() || teamEntryCommitted
                || !GameManager.HasInstance || GameManager.Instance.IsLoadingLevel
                || !LobbyAdmissionsClear()) return false;
            if (networkMainMenu == null)
                networkMainMenu = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
            if (networkMainMenu == null) return false;
            // The menu-to-character-select permission is independent of the later
            // dungeon StartCommit. Repeated slot assignments repair a lost grant.
            teamEntryCommitted = true;
            foyerLobbyCollapsed = true;
            foreach (KeyValuePair<PeerHandle, Peer> pair in peers)
                if (pair.Value.assignedSlot > 0 && pair.Value.contentVerified)
                    SendTo(BuildSlotAssignment(pair.Value), pair.Key);
            peerAnnounceTimer = 0;
            EnterFoyerFromNetworkMenu();
            return true;
        }

        private void LeaveTeamRoom()
        {
            if (!TeamRoomOpen()) return;
            if (Time.unscaledTime > teamLeaveConfirmUntil)
            {
                teamLeaveConfirmUntil = Time.unscaledTime + 3;
                return;
            }
            CloseTeamRoom("", true);
        }

        private void ClearPendingSteamJoin()
        {
            steamJoining = false;
            steamJoinLobbyTarget = "";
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
            steamNotice = "";
            steamNoticeUntil = 0f;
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
