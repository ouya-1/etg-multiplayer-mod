namespace EtgMultiplayer
{
    internal static class ClientItemAuthority
    {
        // Null means there is no live client. Only a started client's native effect is suppressed.
        internal static bool AllowNativeEffect(bool? clientSessionStarted)
        {
            return clientSessionStarted != true;
        }
    }

    public partial class EtgMultiplayerPlugin
    {
        private static bool ClientItemAuthorityPrefix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            return ClientItemAuthority.AllowNativeEffect(
                plugin == null || !plugin.IsClient ? (bool?)null : plugin.sessionStarted);
        }
    }
}
