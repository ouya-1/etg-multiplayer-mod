using System;
using System.Globalization;

namespace EtgMultiplayer
{
    public static class SteamRejoinRules
    {
        public const string MetadataKey = "etgm_rejoin";
        public const string MidRunJoinMetadataKey = "etgm_midjoin";

        public static bool IsRecoveryPhase(string phase)
        {
            return phase == "in_run" || phase == "returning";
        }

        public static bool Contains(string members, string ownId)
        {
            if (string.IsNullOrEmpty(members) || string.IsNullOrEmpty(ownId)
                || members.Length > SteamLobbySession.MaxClients * 21) return false;
            string[] ids = members.Split(',');
            if (ids.Length > SteamLobbySession.MaxClients) return false;
            bool found = false;
            for (int i = 0; i < ids.Length; i++)
            {
                ulong value;
                if (ids[i].Length < 15 || ids[i].Length > 20
                    || !ulong.TryParse(ids[i], NumberStyles.None, CultureInfo.InvariantCulture, out value)
                    || value == 0UL) return false;
                for (int j = 0; j < i; j++) if (ids[j] == ids[i]) return false;
                if (ids[i] == ownId) found = true;
            }
            return found;
        }

        public static bool CanJoin(bool joinable, string phase, string members, string ownId)
        {
            return CanJoin(joinable, phase, members, ownId, false, 0, SteamLobbySession.Capacity);
        }

        public static bool CanJoin(bool joinable, string phase, string members, string ownId,
            bool allowMidRunJoin, int memberCount, int capacity)
        {
            if (joinable && phase == "lobby")
                return capacity <= 0 || memberCount < capacity || Contains(members, ownId);
            if (IsRecoveryPhase(phase) && Contains(members, ownId)) return true;
            if (phase == "in_run" && allowMidRunJoin && capacity > 0 && memberCount < capacity) return true;
            return false;
        }

        public static bool SdkJoinable(bool joinable, string phase, int retainedClients)
        {
            return SdkJoinable(joinable, phase, retainedClients, false, 0, SteamLobbySession.Capacity);
        }

        public static bool SdkJoinable(bool joinable, string phase, int retainedClients,
            bool allowMidRunJoin, int memberCount, int capacity)
        {
            if (joinable && phase == "lobby") return capacity <= 0 || memberCount < capacity;
            if (IsRecoveryPhase(phase) && retainedClients > 0
                && retainedClients <= SteamLobbySession.MaxClients) return true;
            if (phase == "in_run" && allowMidRunJoin && capacity > 0 && memberCount < capacity) return true;
            return false;
        }
    }
}
