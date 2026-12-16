using System.Globalization;
using System.Text;

namespace EtgMultiplayer
{
    // Vitals and score cards share a comma-separated list of guns, actives and passives.
    // Only a complete list crosses this boundary; a page can end in the middle of an ID.
    internal static class CompatEquipmentRefs
    {
        internal static int MapId(CompatPickupWireMap map, int id, bool toWire)
        {
            if (map == null) return -1;
            int mapped = toWire ? map.ToWirePickupId(id) : map.FromWirePickupId(id);
            if (mapped < 0) return -1;
            PickupObject item = PickupObjectDatabase.GetById(toWire ? id : mapped);
            return item is Gun || item is PlayerItem || item is PassiveItem ? mapped : -1;
        }

        internal static string MapText(CompatPickupWireMap map, string text, bool toWire, bool stockOnly = false)
        {
            if (string.IsNullOrEmpty(text)) return text;
            StringBuilder changed = null;
            int copied = 0, at = 0;
            while (at < text.Length)
            {
                int start = at, id = 0;
                while (at < text.Length && text[at] != ',')
                {
                    int digit = text[at++] - '0';
                    if ((uint)digit > 9) return null;
                    id = 10 * id + digit;
                    if (id > ushort.MaxValue) return null;
                }
                if (at == start) return null;
                int mapped = MapId(map, id, toWire);
                if (mapped < 0 || (stockOnly && (id >= CompatPickupWireMap.FirstExternal || id != mapped))) return null;
                if (mapped != id)
                {
                    if (changed == null) changed = new StringBuilder(text.Length);
                    changed.Append(text, copied, start - copied);
                    changed.Append(mapped.ToString(CultureInfo.InvariantCulture));
                    copied = at;
                }
                if (at < text.Length && ++at == text.Length) return null;
            }
            return changed == null ? text : changed.Append(text, copied, text.Length - copied).ToString();
        }
    }
}
