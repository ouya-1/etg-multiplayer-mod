namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static bool ClientItemAuthorityPrefix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin == null || !plugin.IsClient || !plugin.sessionStarted;
        }
    }
}
