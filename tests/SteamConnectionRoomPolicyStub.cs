namespace EtgMultiplayer
{
    // These connection fixtures have no friend/ICE input. Only routing configuration is stubbed;
    // BeginConnect, the expected-peer checks and business admission still belong to each suite.
    internal sealed class SteamSocketsRoomPolicy
    {
        internal static bool AllowFriendIce(Steamworks.CSteamID lobby, Steamworks.CSteamID remote, bool outbound)
        { return false; }

        internal bool Configure(ITransport transport, bool allowIce, out string error)
        {
            error = allowIce ? "This fixture does not permit ICE." : "";
            return !allowIce;
        }
    }

    public partial class EtgMultiplayerPlugin
    {
        private readonly SteamSocketsRoomPolicy steamSocketsRoomPolicy = new SteamSocketsRoomPolicy();
    }
}
