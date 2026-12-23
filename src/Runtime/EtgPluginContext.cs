namespace EtgMultiplayer
{
    internal interface IEtgSessionRoleView
    {
        bool Hosting { get; }
        // A client has a manual peer; an idle non-host is not a client.
        bool IsClient { get; }
        bool IsConnected { get; } // link == LinkState.Connected
        bool SessionStarted { get; }
        byte LocalSlot { get; }
        uint SessionEpoch { get; }
        int LocalFloor { get; }
        int HostFloorCounter { get; }
    }

    // Read the effective option / bound entry at access time, not at context creation.
    internal interface IEtgConfigView
    {
        bool DebugModeEnabled { get; }
        float SendRateHz { get; }
        float LogInterval { get; }
    }

    internal interface IEtgDiagnosticsSink
    {
        void LogBoth(string message);
    }

    // Bound once per plugin. Pass only the capability a domain actually needs.
    internal sealed class EtgPluginContext
    {
        internal readonly IEtgSessionRoleView Session;
        internal readonly IEtgConfigView Config;
        internal readonly IEtgDiagnosticsSink Diagnostics;

        internal EtgPluginContext(IEtgSessionRoleView session, IEtgConfigView config,
            IEtgDiagnosticsSink diagnostics)
        {
            Session = session;
            Config = config;
            Diagnostics = diagnostics;
        }
    }
}
