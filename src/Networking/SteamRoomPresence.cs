using System;
using System.Collections.Generic;
using System.Globalization;
using Steamworks;

namespace EtgMultiplayer
{
    internal sealed class SteamRoomPresence
    {
        private Callback<GameRichPresenceJoinRequested_t> joinRequested;
        private string group, size, connect;
        private const string JoinPrefix = SteamCommandLine.ConnectLobbySwitch + " ";

        internal void Install(Action<string> receiveLobby)
        {
            joinRequested = Callback<GameRichPresenceJoinRequested_t>.Create(delegate(GameRichPresenceJoinRequested_t request)
            {
                string command = request.m_rgchConnect;
                if (command == null || !command.StartsWith(JoinPrefix, StringComparison.Ordinal)) return;
                string id = command.Substring(JoinPrefix.Length);
                ulong value;
                // Unlike process argv, this string is a single untrusted invitation, not a list of switches.
                if (SteamJoinTargets.Classify(id) == SteamJoinTarget.SteamLobbyId
                    && ulong.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out value)
                    && id == value.ToString(CultureInfo.InvariantCulture)) receiveLobby(id);
            });
        }

        internal void Refresh(CSteamID lobby, List<string> members, int count, string own, string host,
            string owner, bool roomOpen)
        {
            if (joinRequested == null) return;
            if (string.IsNullOrEmpty(own) || own == "0" || !members.Contains(own)) { Clear(); return; }

            string id = lobby.m_SteamID.ToString(CultureInfo.InvariantCulture);
            string number = count.ToString(CultureInfo.InvariantCulture);
            bool open = roomOpen && count < SteamLobbySession.Capacity && owner == host && members.Contains(host)
                && SteamMatchmaking.GetLobbyMemberLimit(lobby) == SteamLobbySession.Capacity
                && SteamMatchmaking.GetLobbyData(lobby, "etgm_phase") == "lobby";
            if (open)
            {
                SteamLobbyMetadata meta;
                string error;
                open = SteamLobbyMetadata.TryParse(SteamMatchmaking.GetLobbyData(lobby, SteamLobbyMetadata.Key),
                    out meta, out error) && meta.Joinable && meta.HostSteamId == host;
                // A bound participant still owns their gameplay seat while absent from the SDK roster.
                // Do not count a reconnecting member twice, or advertise the last reserved seat to strangers.
                int seats = count;
                int advertisedMembers;
                if (int.TryParse(SteamMatchmaking.GetLobbyData(lobby, "etgm_members"), NumberStyles.None,
                    CultureInfo.InvariantCulture, out advertisedMembers) && advertisedMembers > seats
                    && advertisedMembers <= SteamLobbySession.Capacity)
                    seats = advertisedMembers;
                string reserved = SteamMatchmaking.GetLobbyData(lobby, SteamRejoinRules.MetadataKey);
                if (open && !string.IsNullOrEmpty(reserved))
                {
                    foreach (string retained in reserved.Split(',')) if (!members.Contains(retained)) seats++;
                }
                if (open) open = seats < SteamLobbySession.Capacity;
            }
            if (group != id && SteamFriends.SetRichPresence("steam_player_group", id)) group = id;
            if (size != number && SteamFriends.SetRichPresence("steam_player_group_size", number)) size = number;
            string target = open ? JoinPrefix + id : null;
            if (connect != target && SteamFriends.SetRichPresence("connect", target)) connect = target;
        }

        internal bool Published { get { return group != null || size != null || connect != null; } }

        internal void Clear()
        {
            if (!Published) return;
            SteamFriends.ClearRichPresence();
            group = size = connect = null;
        }

        internal void Uninstall()
        {
            try { if (joinRequested != null) joinRequested.Unregister(); }
            finally { joinRequested = null; Clear(); }
        }
    }
}
