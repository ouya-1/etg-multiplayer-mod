using System;
using System.Collections.Generic;
using System.Globalization;

namespace EtgMultiplayer
{
    public sealed class SteamRoomListing
    {
        public string Id, Name, Host, Phase, Visibility, Mode;
        public string DifficultyCode = "";
        public int Members, Capacity, Proto;
        public bool Compatible, Joinable;
        public bool HasModList;
        public List<ModEntry> HostMods;
        internal int PredictedMs = -1, Recovery;
        internal string Backend;

        internal static int Compare(SteamRoomListing a, SteamRoomListing b)
        {
            int n = (a.PredictedMs < 0).CompareTo(b.PredictedMs < 0);
            if (n == 0 && a.PredictedMs >= 0) n = a.PredictedMs.CompareTo(b.PredictedMs);
            // Equal estimates (including unknowns) keep the old deterministic room order.
            if (n == 0) n = b.Joinable.CompareTo(a.Joinable);
            if (n == 0) n = b.Compatible.CompareTo(a.Compatible);
            if (n == 0) n = b.Members.CompareTo(a.Members);
            return n != 0 ? n : string.CompareOrdinal(a.Id, b.Id);
        }

        internal string PingText(bool english)
        {
            return PredictedMs < 0 ? (english ? "Unknown" : "未知")
                : PredictedMs.ToString(CultureInfo.InvariantCulture) + " ms";
        }

        internal string VersionText(bool english, string localBackend, int localRecovery)
        {
            if (Proto != WireProtocol.CompatibilityRevision)
                return (english ? "Mod revision: " : "联机版本：") + Proto + (english ? " (local " : "（本机 ")
                    + WireProtocol.CompatibilityRevision + (english ? ")" : "）");
            if (Compatible) return (english ? "Mod revision: " : "联机版本：") + Proto;
            if (string.IsNullOrEmpty(Backend)) return english ? "Older lobby format" : "房间格式过旧";
            if (Backend != localBackend)
                return (english ? "Different backend: " : "后端不符：") + (Backend == SteamTransportCapabilities.LegacyP2P
                    ? "Legacy P2P" : Backend == SteamTransportCapabilities.Sockets ? "Sockets" : Backend);
            if (Recovery != localRecovery) return english ? "Different recovery format" : "恢复格式不兼容";
            return english ? "Game content mismatch or not ready" : "游戏内容不符或未就绪";
        }
    }
}
