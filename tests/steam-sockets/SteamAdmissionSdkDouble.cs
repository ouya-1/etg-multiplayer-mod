using System.Collections.Generic;

namespace Steamworks
{
    internal struct CSteamID
    {
        internal readonly ulong m_SteamID;
        internal CSteamID(ulong value) { m_SteamID = value; }
    }
}

namespace EtgMultiplayer
{
    internal enum SteamRoomVisibility { Unselected, Public, Friends }

    public partial class EtgMultiplayerPlugin
    {
        private readonly Steamworks.CSteamID steamLobbyId = new Steamworks.CSteamID(109775240000000001UL);
        private readonly SteamRoomVisibility steamRoomVisibility = SteamRoomVisibility.Public;
        private readonly HashSet<string> lobbyRemovedSteamIds = new HashSet<string>();
    }
}
