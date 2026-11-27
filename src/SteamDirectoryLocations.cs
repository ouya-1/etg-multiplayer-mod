using System;
using Steamworks;

namespace EtgMultiplayer
{
    // Optional display data, separate from the etgm admission record. A query samples
    // our location once; each public result supplies only the other SDK location.
    internal sealed class SteamDirectoryLocations
    {
        internal const string Key = "etgm_ping_location";
        private readonly SteamDirectoryPing ping = new SteamDirectoryPing();
        private string queryRoot, localMarker = "";

        internal void BeginQuery(string trustedRoot)
        {
            queryRoot = trustedRoot;
            localMarker = ping.LocalMarker(trustedRoot);
        }

        internal int Estimate(CSteamID lobby, string visibility)
        {
            if (visibility != "public" || localMarker.Length == 0) return -1;
            return ping.Estimate(localMarker, SteamMatchmaking.GetLobbyData(lobby, Key), queryRoot);
        }

        internal void Publish(CSteamID lobby, bool isPublic, string trustedRoot)
        {
            try
            {
                string marker = isPublic ? ping.LocalMarker(trustedRoot) : "";
                if (SteamMatchmaking.GetLobbyData(lobby, Key) == marker) return;
                if (marker.Length == 0) SteamMatchmaking.DeleteLobbyData(lobby, Key);
                else SteamMatchmaking.SetLobbyData(lobby, Key, marker);
            }
            catch (Exception) { } // Optional SDK metadata; retry at the next directory interval.
        }

        internal void Dispose()
        {
            localMarker = "";
            ping.Dispose();
        }
    }
}
