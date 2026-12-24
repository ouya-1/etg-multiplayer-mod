using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    // SDK membership is checked by the adapter before this transaction. Neither
    // identity bindings nor lobby seats may survive a failed admission.
    public sealed class SteamParticipantBindings
    {
        private readonly Dictionary<string, Guid> identities = new Dictionary<string, Guid>();
        public int Count { get { return identities.Count; } }
        public bool Contains(string sender) { return sender != null && identities.ContainsKey(sender); }
        internal bool HasAbsentMember(List<string> members)
        {
            foreach (string id in identities.Keys)
                if (!members.Contains(id)) return true;
            return false;
        }

        public string RecoveryMembers
        {
            get
            {
                List<string> members = new List<string>(identities.Keys);
                members.Sort(StringComparer.Ordinal);
                return string.Join(",", members.ToArray());
            }
        }

        public bool TryBind(SteamLobbySession lobby, string sender, Guid identity, int slot)
        {
            if (lobby == null || string.IsNullOrEmpty(sender) || identity == Guid.Empty) return false;
            Guid previous;
            bool bound = identities.TryGetValue(sender, out previous);
            if (bound && previous != identity) return false;
            if (!bound && identities.Count >= SteamLobbySession.MaxClients) return false;
            foreach (KeyValuePair<string, Guid> pair in identities)
                if (pair.Key != sender && pair.Value == identity) return false;
            SteamAdmission result = lobby.AdmitPeer(sender, slot, false);
            if (result != SteamAdmission.Accepted && result != SteamAdmission.RejectedDuplicate) return false;
            identities[sender] = identity;
            return true;
        }

        public string Release(SteamLobbySession lobby, Guid identity)
        {
            if (identity == Guid.Empty) return "";
            string sender = "";
            foreach (KeyValuePair<string, Guid> pair in identities)
                if (pair.Value == identity) { sender = pair.Key; break; }
            if (sender.Length == 0) return "";
            identities.Remove(sender);
            if (lobby != null) lobby.ForgetPeer(sender);
            return sender;
        }

        public void Clear() { identities.Clear(); }
    }
}
