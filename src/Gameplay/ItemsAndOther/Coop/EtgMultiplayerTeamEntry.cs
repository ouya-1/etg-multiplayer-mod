using System.Collections.Generic;
using UnityEngine;
using Peer = EtgMultiplayer.EtgMultiplayerPlugin.Peer;
using Room = EtgMultiplayer.EtgMultiplayerPlugin.TeamRoomPort;

namespace EtgMultiplayer
{
    internal static class TeamRoomEntryFlow
    {
        internal static bool Open(Room room)
        {
            return room.InMainMenu && !room.Started
                && (room.HasSteamLobby || room.Hosting || (room.IsClient && (room.Slot > 0 || room.Joined)));
        }

        private static LobbyBoardEntry LanSeat(Room room, int slot, bool self)
        {
            string name = room.NameAt(slot);
            if (string.IsNullOrEmpty(name)) name = Room.Text("LAN Player ", "局域网队员 ") + (slot + 1);
            return new LobbyBoardEntry {
                Present = true, LanSlot = slot, Name = name, Self = self, Reconnecting = (room.Holds & (1 << slot)) != 0,
                Origin = PeerTransportOrigin.Lan,
            };
        }

        internal static LobbyBoardEntry[] Entries(Room room)
        {
            if (room.HasSteamLobby)
            {
                LobbyBoardEntry[] entries = room.SteamBoard();
                if (entries == null) return null;
                // Keep Steam's existing rows; fill the tail with LAN seats in the original order.
                int next = 0;
                while (next < entries.Length && entries[next].Present) next++;
                if (room.Hosting && !room.IsClient && room.UsesUdp)
                {
                    int added = 0;
                    foreach (KeyValuePair<PeerHandle, Peer> pair in room)
                    {
                        if (next >= entries.Length) break;
                        Peer peer = pair.Value;
                        if (peer == null || peer.assignedSlot <= 0 || peer.assignedSlot > Room.MaxGuestSlots
                            || room.IsSteamPeer(pair.Key)) continue;
                        added |= 1 << peer.assignedSlot;
                        entries[next++] = LanSeat(room, peer.assignedSlot, false);
                    }
                    byte steam = room.ConnectedSteamMask();
                    for (int slot = 1; slot <= Room.MaxGuestSlots && next < entries.Length; slot++)
                    {
                        int bit = 1 << slot;
                        if ((added & bit) != 0 || (steam & bit) != 0) continue;
                        if ((room.Holds & bit) == 0 && (room.Members & bit) == 0) continue;
                        entries[next++] = LanSeat(room, slot, false);
                    }
                }
                else if (room.IsClient && room.Members != 0)
                {
                    int own = room.Slot > 0 ? room.Slot : room.OwnSlot;
                    for (int slot = 1; slot <= Room.MaxGuestSlots && next < entries.Length; slot++)
                    {
                        int bit = 1 << slot;
                        if ((room.Members & bit) == 0 || (room.SteamMask & bit) != 0) continue;
                        entries[next++] = LanSeat(room, slot, slot == own);
                    }
                }
                return entries;
            }
            LobbyBoardEntry[] lan = new LobbyBoardEntry[4];
            byte members = room.Hosting && !room.IsClient ? room.ConnectedMembers() : room.Members;
            int ownSlot = room.IsClient ? (room.Slot > 0 ? room.Slot : room.OwnSlot) : 0;
            for (int i = 0; i < lan.Length; i++)
            {
                string name = room.NameAt(i);
                if (string.IsNullOrEmpty(name))
                    name = i == ownSlot ? room.LocalName : i == 0 ? Room.Text("Host", "房主") : Room.Text("Player ", "队员 ") + (i + 1);
                lan[i] = new LobbyBoardEntry {
                    LanSlot = i, Present = (members & (1 << i)) != 0 || i == ownSlot, Name = name,
                    Self = i == ownSlot, Host = i == 0, Reconnecting = (room.Holds & (1 << i)) != 0
                        || (i == 0 && HostDisconnected(room)),
                    Origin = (room.SteamMask & (1 << i)) != 0 ? PeerTransportOrigin.Steam : PeerTransportOrigin.Lan,
                };
            }
            return lan;
        }

        internal static void Tick(Room room)
        {
            if (!Open(room)) return;
            if (room.IsClient)
            {
                room.ObserveSlot(room.Slot);
                if (HostDisconnected(room))
                {
                    if (room.HostLostAt < 0f) room.BeginHostLoss(room.Now);
                    if (room.Now - room.HostLostAt >= Room.ReconnectHold)
                    {
                        Close(room, Room.Text("Host connection lost; left the team.",
                            "房主连接中断，重连超时，已离开队伍。"), true);
                        return;
                    }
                }
                else room.ClearHostLoss();
            }
            if (room.Hosting && !room.IsClient)
            {
                room.UpdateHolds();
                if (room.Epoch == 0) room.BeginHostEpoch();
                byte members = room.ConnectedMembers();
                bool holdChanged = room.PublishedHolds != room.Holds;
                if (room.Members != members || holdChanged)
                {
                    if (room.Members != members)
                    {
                        room.ReconcileMembers(members);
                        room.ResetReadiness();
                    }
                    room.PublishHolds(room.Holds);
                    if (room.HasSteamLobby && room.SteamHostSide()) room.OpenSteamSeats();
                }
                if (room.Now >= room.NextBroadcast) room.SendState();
            }
            else if (room.Now >= room.NextName)
            {
                room.SendName();
                room.MarkNameSent(room.Now);
            }
        }

        internal static void Show(Room room)
        {
            if (!room.EnsureMainMenu()) return;
            room.Join(room.IsClient ? room.Slot : 0);
            room.ShowPanel();
        }

        internal static bool HostDisconnected(Room room)
        {
            return room.IsClient && (room.Slot == 0 || !room.Connected || room.SteamConnectionLost);
        }

        internal static string NoticeText(Room room)
        {
            if (HostDisconnected(room))
            {
                int remaining = Mathf.CeilToInt(Mathf.Max(0, Room.ReconnectHold
                    - (room.HostLostAt < 0 ? 0 : room.Now - room.HostLostAt)));
                return Room.Text("Host connection lost. Reconnecting: ", "房主连接中断，正在重连：") + remaining + "s";
            }
            if (room.HasSteamLobby && !string.IsNullOrEmpty(room.SteamError)) return room.SteamError;
            return room.Now < room.NoticeUntil ? room.NoticeText : "";
        }

        internal static bool Start(Room room)
        {
            if (!room.Hosting || room.IsClient || !Open(room) || room.Committed
                || !room.CanSelect || !room.AdmissionsClear() || !room.EnsureMainMenu()) return false;
            // Commit before grants. Slot assignment carries this separate menu-to-selection permission.
            room.Commit();
            room.CollapseSelection();
            foreach (KeyValuePair<PeerHandle, Peer> pair in room)
                if (pair.Value.assignedSlot > 0 && pair.Value.contentVerified)
                    room.SendGrant(pair.Key, pair.Value);
            room.AnnounceRoster();
            room.EnterFoyer();
            return true;
        }

        internal static void Leave(Room room)
        {
            if (!Open(room)) return;
            if (room.Now > room.LeaveConfirmUntil)
            {
                room.BeginLeave(room.Now);
                return;
            }
            Close(room, "", true);
        }

        // Notify the old binding before reset; Steam teardown must see the cleared local session.
        internal static void LeaveSession(Room room, string reason, bool notifyPeers)
        {
            byte[] leave = room.LeavePacket();
            if (notifyPeers && room.Hosting && !room.IsClient)
            {
                foreach (KeyValuePair<PeerHandle, Peer> peer in room)
                    if (peer.Value.assignedSlot > 0)
                        for (int i = 0; i < Room.LeaveCopies; i++) room.SendLeave(leave, peer.Key);
            }
            else if (notifyPeers && room.HasManualPeer) room.NotifyManual(leave);
            room.ResetSession();
            room.TeardownSteam(reason);
            room.ClearSteamJoin();
            room.ClearNotice();
        }

        internal static void Close(Room room, string message, bool notifyPeers)
        {
            LeaveSession(room, "team-leave", notifyPeers);
            room.ShowClosed(message);
        }
    }
}
