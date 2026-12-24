using System;
using System.Collections.Generic;
using System.Text;

namespace EtgMultiplayer
{
    // Registration happens on the game thread after the pickup database assigns an id.
    // The catalog belongs to this installation, not to a peer, floor or run.
    public static partial class CompatApi
    {
        internal static readonly CompatPickupCatalog Pickups = new CompatPickupCatalog();

        internal static CompatPickupCatalog InstalledPickups { get; set; }

        /// <summary>Register on the game thread during content loading, before the first
        /// content manifest. The journal: namespace belongs to native encounter discovery.</summary>
        public static bool RegisterPickup(string key, int localId)
        {
            if (InstalledPickups != null)
            {
                string previous;
                return Pickups.TryGetKey(localId, out previous) && previous == key;
            }
            return key != null && !key.StartsWith("journal:", StringComparison.Ordinal) && Pickups.Register(key, localId);
        }

        internal static readonly HashSet<int> ShadowSafeGunIds = new HashSet<int>();

        /// <summary>Opt an explicitly named gun into native shadow playback during content
        /// loading. The adapter is responsible for its gun, projectiles and beam callbacks.</summary>
        public static bool RegisterShadowSafeGun(string key, int localId)
        {
            if (!RegisterPickup(key, localId)) return false;
            if (InstalledPickups != null) return ShadowSafeGunIds.Contains(localId);
            ShadowSafeGunIds.Add(localId);
            return true;
        }

        /// <summary>Look up an installed pickup after the content database is ready.</summary>
        public static bool TryGetPickupKey(int localId, out string key)
        {
            key = null;
            return InstalledPickups != null && InstalledPickups.TryGetKey(localId, out key);
        }
    }

    internal sealed class CompatPickupCatalog
    {
        internal const int MaxKeyBytes = 128;
        private readonly Dictionary<string, int> byKey = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly Dictionary<int, string> byId = new Dictionary<int, string>();

        internal bool Register(string key, int localId)
        {
            if (localId < 0 || key == null || (key.Length > MaxKeyBytes
                && !key.StartsWith("journal:", StringComparison.Ordinal))) return false;
            int colon = -1;
            for (int i = 0; i < key.Length; ++i)
            {
                char c = key[i];
                if (c == ':' && colon < 0) colon = i;
                else if (!((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') ||
                    (c >= '0' && c <= '9') || c == '.' || c == '-' || c == '_')) return false;
            }
            if (colon <= 0 || colon == key.Length - 1) return false;
            int prior;
            if (byKey.TryGetValue(key, out prior)) return prior == localId;
            if (byId.ContainsKey(localId)) return false;
            byKey.Add(key, localId);
            byId.Add(localId, key);
            return true;
        }

        internal bool TryGetKey(int localId, out string key)
        {
            return byId.TryGetValue(localId, out key);
        }

        // A single counted ASCII field, used at content exchange, never per shot/frame.
        // Only a key already registered locally resolves; the sender cannot register one.
        internal bool TryResolveField(byte[] data, int offset, int length, out int localId)
        {
            localId = -1;
            if (data == null || length < 3 || length > MaxKeyBytes || offset < 0 ||
                offset > data.Length - length) return false;
            // Non-ASCII bytes decode to '?' which cannot occur in a registered key.
            int found;
            if (!byKey.TryGetValue(Encoding.ASCII.GetString(data, offset, length), out found)) return false;
            localId = found;
            return true;
        }
    }
}
