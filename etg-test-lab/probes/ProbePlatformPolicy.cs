using System;

internal static class ProbePlatformPolicy
{
    internal const string Counter = "EtgmProbeBlockedWrites";
    internal static readonly string[] Types = { "Steamworks.SteamUserStats", "Steamworks.SteamRemoteStorage" };

    internal static bool Blocks(string type, string method)
    {
        if (type == Types[0])
        {
            return !(method.StartsWith("Get", StringComparison.Ordinal)
                || method.StartsWith("Request", StringComparison.Ordinal)
                || method == "FindLeaderboard" || method == "DownloadLeaderboardEntries"
                || method == "DownloadLeaderboardEntriesForUsers");
        }
        if (type == Types[1])
            return !(method.StartsWith("Get", StringComparison.Ordinal)
                || method.StartsWith("Is", StringComparison.Ordinal)
                || method == "FileRead" || method == "FileExists" || method == "FilePersisted"
                || method == "UGCRead" || method.StartsWith("Enumerate", StringComparison.Ordinal));
        return false;
    }
}
