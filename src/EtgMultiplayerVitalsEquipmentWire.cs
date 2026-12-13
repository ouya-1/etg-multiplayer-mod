using System;
using System.Text;

namespace EtgMultiplayer
{
    internal static class VitalsEquipmentWire
    {
        internal const int Size = 48;
        internal const int HeaderSize = 12;
        internal const int TextBytes = Size - HeaderSize;
        internal const int MaxTextBytes = 1024 * 1024;

        // The same local list is paged repeatedly, including after checkpoint restore.
        internal struct EncodedText
        {
            private string local;
            internal string wire;
            private CompatPickupWireMap catalog;

            internal bool Matches(CompatPickupWireMap map, string text)
            {
                return catalog == map && local == text;
            }

            internal string Get(CompatPickupWireMap map, string text)
            {
                if (!Matches(map, text))
                {
                    catalog = map;
                    local = text;
                    wire = CompatEquipmentRefs.MapText(map, text, true);
                }
                return wire;
            }
        }

        internal sealed class Page
        {
            internal uint revision;
            internal int length;
            internal int index;
            internal string text;
            internal int width;
        }

        internal static int PageCount(string text, int capacity = Size)
        {
            int width = capacity - HeaderSize;
            return Math.Max(1, ((text == null ? 0 : text.Length) + width - 1) / width);
        }

        internal static void Write(byte[] packet, int offset, string text, uint revision, int page, int capacity = Size)
        {
            text = text ?? "";
            int width = capacity - HeaderSize;
            int start = page * width;
            Array.Clear(packet, offset, capacity);
            VitalsEquipmentWireWrite(packet, offset, revision);
            VitalsEquipmentWireWrite(packet, offset + 4, unchecked((uint)text.Length));
            VitalsEquipmentWireWrite(packet, offset + 8, unchecked((uint)page));
            Encoding.ASCII.GetBytes(text, start, Math.Min(width, text.Length - start), packet, offset + HeaderSize);
        }

        internal static Page Read(byte[] packet, int offset, int capacity = Size, Assembly cache = null)
        {
            int width = capacity - HeaderSize;
            uint revision = BitConverter.ToUInt32(packet, offset);
            int length = BitConverter.ToInt32(packet, offset + 4);
            int index = BitConverter.ToInt32(packet, offset + 8);
            if (length < 0 || length > MaxTextBytes || index < 0
                || index >= Math.Max(1, (length + width - 1) / width)) return null;
            int count = Math.Min(width, length - index * width);
            Page cached = cache == null ? null : cache.Find(revision, length, width, index);
            for (int at = 0; at < count; at++)
            {
                byte value = packet[offset + HeaderSize + at];
                if (value != ',' && (value < '0' || value > '9')) return null;
                if (cached != null && cached.text[at] != value) cached = null;
            }
            // A later invalid slot must not advance assembly.
            if (cached != null) return cached;
            return new Page {
                revision = revision, length = length, index = index,
                text = Encoding.ASCII.GetString(packet, offset + HeaderSize, count), width = width
            };
        }

        internal sealed class Assembly
        {
            private uint revision;
            private int length;
            private int width;
            private Page[] pages;

            internal Page Find(uint rev, int size, int span, int index)
            {
                return pages != null && revision == rev && length == size && width == span
                    && index >= 0 && index < pages.Length ? pages[index] : null;
            }
            private int received;
            private string complete;

            internal string Add(Page page, CompatPickupWireMap map)
            {
                if (pages == null || page.revision != revision)
                {
                    if (pages != null && unchecked((int)(page.revision - revision)) <= 0) return null;
                    revision = page.revision;
                    length = page.length;
                    width = page.width;
                    pages = new Page[Math.Max(1, (length + width - 1) / width)];
                    received = 0;
                    complete = null;
                }
                if (page.length != length || page.width != width) return null;
                if (pages[page.index] == null)
                {
                    pages[page.index] = page;
                    received++;
                    if (received == pages.Length)
                    {
                        string text = page.text;
                        if (pages.Length > 1)
                        {
                            string[] parts = new string[pages.Length];
                            for (int i = 0; i < pages.Length; i++) parts[i] = pages[i].text;
                            text = string.Concat(parts);
                        }
                        complete = CompatEquipmentRefs.MapText(map, text, false);
                    }
                }
                return complete;
            }
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]
        private struct VitalsEquipmentWireBytes
        {
            [System.Runtime.InteropServices.FieldOffset(0)] internal uint Value;
            [System.Runtime.InteropServices.FieldOffset(0)] internal byte B0;
            [System.Runtime.InteropServices.FieldOffset(1)] internal byte B1;
            [System.Runtime.InteropServices.FieldOffset(2)] internal byte B2;
            [System.Runtime.InteropServices.FieldOffset(3)] internal byte B3;
        }

        private static void VitalsEquipmentWireWrite(byte[] packet, int offset, uint value)
        {
            if (packet == null) throw new ArgumentNullException("destinationArray");
            if (offset < 0) throw new ArgumentOutOfRangeException("destinationIndex");
            if (offset > packet.Length - 4) throw new ArgumentException("Destination array is too short.", "destinationArray");
            VitalsEquipmentWireBytes bytes = new VitalsEquipmentWireBytes();
            bytes.Value = value;
            packet[offset] = bytes.B0;
            packet[offset + 1] = bytes.B1;
            packet[offset + 2] = bytes.B2;
            packet[offset + 3] = bytes.B3;
        }
    }
}
