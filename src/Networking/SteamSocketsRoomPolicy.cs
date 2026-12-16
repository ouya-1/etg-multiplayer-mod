using System;
using BepInEx.Configuration;
using Steamworks;

namespace EtgMultiplayer
{
    internal sealed class SteamSocketsRoomPolicy
    {
        private readonly ConfigEntry<int> minimum, maximum;

        internal SteamSocketsRoomPolicy(ConfigFile config)
        {
            minimum = config.Bind("SteamSockets", "SendRateMin", 0,
                "Minimum send rate per connection in bytes/second. 0 leaves the SDK option unset.");
            maximum = config.Bind("SteamSockets", "SendRateMax", 0,
                "Maximum send rate per connection in bytes/second. 0 leaves the SDK option unset. Set both to the same positive value for a fixed rate.");
        }

        internal bool Configure(SteamSocketsTransport transport, bool allowIce, out string error)
        {
            int min = minimum.Value, max = maximum.Value;
            if (min < 0 || max < 0 || (max > 0 && min > max))
            {
                error = "Invalid SteamSockets SendRateMin/Max: use non-negative bytes/second and min <= max when both are set.";
                return false;
            }
            transport.SetConnectionPolicy(min, max, allowIce);
            error = "";
            return true;
        }

        // Admission permits a retained member to return without a current friendship. It does not
        // permit disclosing an address. Read the room and the relationship for this connection,
        // not the browser tab, invite sender or a decision cached on the previous connection.
        internal static bool AllowFriendIce(CSteamID lobby, CSteamID remote, bool outbound)
        {
            if (lobby.m_SteamID == 0 || remote.m_SteamID == 0) return false;
            try
            {
                return SteamMatchmaking.GetLobbyData(lobby, "etgm_visibility") == "friends"
                    && (!outbound || SteamMatchmaking.GetLobbyOwner(lobby).m_SteamID == remote.m_SteamID)
                    && SteamFriends.GetFriendRelationship(remote) == EFriendRelationship.k_EFriendRelationshipFriend;
            }
            catch (InvalidOperationException) { return false; } // Steam is no longer available.
        }
    }
}
