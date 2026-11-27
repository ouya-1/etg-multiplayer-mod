namespace EtgMultiplayer
{
    // The Sockets game backend requires the bridge shipped with this plugin. Diagnostic tools
    // and Legacy's optional relay warm-up keep using the ABI-compatible loader without this pin.
    internal static class SteamGameBridge
    {
        internal const uint RequiredBuild = 2026112704u;
        internal const string InstallFailure = "sockets-bridge-installation";

        internal static string RepairText(bool english)
        {
            return english
                ? "Sockets bridge missing or incompatible. Reinstall the plugin and this folder from the same package:\n"
                    + "BepInEx/plugins/etgm_native/\netgm_steamnet_bridge.dll + etgm_steamnet_bridge.dll.build.txt\n"
                    + "Or have everyone restart with -etgm-steam-backend p2p (friends-only rooms)."
                : "Sockets 桥缺失或不匹配。请从同一安装包一起更新插件和以下目录：\n"
                    + "BepInEx/plugins/etgm_native/\netgm_steamnet_bridge.dll 和 etgm_steamnet_bridge.dll.build.txt\n"
                    + "或全队用 -etgm-steam-backend p2p 重启（仅好友房）。";
        }
    }
}
