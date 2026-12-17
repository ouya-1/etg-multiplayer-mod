using System;
using System.Collections.Generic;
using System.Text;

namespace EtgMultiplayer
{
    internal static class CompatPickupDiscovery
    {
        // Input is the native Objects list: GetById(i) returns Objects[i]. Build a fresh
        // snapshot so a duplicate GUID never picks whichever mod happened to load first.
        internal static CompatPickupCatalog Build(List<PickupObject> items, CompatPickupCatalog registrations)
        {
            var catalog = new CompatPickupCatalog();
            var candidates = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < items.Count; i++)
            {
                PickupObject item = items[i];
                if (item == null || item.PickupObjectId != i) continue;
                string key;
                if (registrations.TryGetKey(i, out key)) catalog.Register(key, i);
                // Explicitly named items still participate in GUID uniqueness. Otherwise
                // different adapters on the peers can give the same automatic key two meanings.
                EncounterTrackable trackable = item.encounterTrackable;
                if (trackable == null) trackable = item.GetComponent<EncounterTrackable>();
                if (trackable == null || string.IsNullOrEmpty(trackable.EncounterGuid)) continue;
                string guid = trackable.EncounterGuid;
                // Base64url is reversible and ordinal, including spaces, ':' and non-ASCII.
                // 90 UTF-8 bytes occupy at most 120 characters after the 8-byte prefix.
                if (guid.Length > 90 || Encoding.UTF8.GetByteCount(guid) > 90) continue;
                byte[] bytes = Encoding.UTF8.GetBytes(guid);
                // Do not let malformed UTF-16 alias a real replacement-character GUID.
                if (Encoding.UTF8.GetString(bytes, 0, bytes.Length) != guid) continue;
                key = "journal:" + Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
                int previous;
                candidates[key] = candidates.TryGetValue(key, out previous) ? -1 : i;
            }
            foreach (KeyValuePair<string, int> pair in candidates)
                if (pair.Value >= 0) catalog.Register(pair.Key, pair.Value);
            return catalog;
        }
    }
}
