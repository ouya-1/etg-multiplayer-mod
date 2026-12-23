using System;
using System.Collections.Generic;
using System.Text;

namespace EtgMultiplayer
{
    // R5 (plan 8.2.4): the *resource* identity of a projectile template, separate
    // from the ephemeral owner reference.
    //
    // The pre-R5 cache key was (owner, template, kind, module, variant): the owner
    // entity id is a short-lived, reused-by-design reference, so the same resource
    // got one cache entry per owner, an eviction could drop a template another
    // owner's live bullet still needs, and the identity of the cached prefab was
    // tied to an id the host is free to hand out again.  The resource key below
    // names the content itself: the enemy guid for bullet-bank templates (kind 0)
    // or the gun id for gun/charge templates (kind 1/2), plus the tuple. Beholster
    // override templates (kind 3) use the owner guid again: GunId alone cannot name
    // an OverrideProjectile owned by a particular prefab.
    public struct ProjectileResourceKey : IEquatable<ProjectileResourceKey>
    {
        public readonly string Source;   // enemy guid for kind 0/3; "" for stock gun resources
        public readonly ushort Template;
        public readonly byte Kind;
        public readonly byte Module;
        public readonly byte Variant;

        public ProjectileResourceKey(string source, ushort template, byte kind, byte module, byte variant)
        {
            Source = kind == 0 || kind == 3 ? (source ?? string.Empty) : string.Empty;
            Template = template;
            Kind = kind;
            Module = module;
            Variant = variant;
        }

        public bool Equals(ProjectileResourceKey other)
        {
            return Template == other.Template && Kind == other.Kind && Module == other.Module
                && Variant == other.Variant && string.Equals(Source, other.Source, StringComparison.Ordinal);
        }

        public override bool Equals(object obj)
        {
            return obj is ProjectileResourceKey && Equals((ProjectileResourceKey)obj);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = 17;
                string source = Source ?? string.Empty;
                for (int i = 0; i < source.Length; i++) hash = hash * 31 + source[i];
                hash = hash * 397 + Template;
                hash = hash * 397 + Kind;
                hash = hash * 397 + Module;
                hash = hash * 397 + Variant;
                return hash;
            }
        }

        public override string ToString()
        {
            return "source=" + (string.IsNullOrEmpty(Source) ? "-" : Source) + " template=" + Template
                + " kind=" + Kind + " module=" + Module + " variant=" + Variant;
        }
    }

    // The wire-level descriptor: what the negotiated catalog maps an id to.
    public struct ProjectileDescriptorWire2
    {
        public byte kind;
        public ushort template;
        public byte module;
        public byte variant;
        public string guid;
    }

    // R5 (plan 8.2.1): the negotiated descriptor catalog.  The host authors it as
    // it learns resources (enemy definitions, gun templates); both sides derive the
    // same id for the same resource from the same canonical order, so the network
    // only has to agree on the *fingerprint* of the table plus the entry list when
    // it changes.  Descriptors - never asset paths or type names - are what travels.
    public static class ProjectileDescriptorCatalog
    {
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]
        private struct NativeBytes
        {
            [System.Runtime.InteropServices.FieldOffset(0)] public ushort UshortValue;
            [System.Runtime.InteropServices.FieldOffset(0)] public uint UintValue;
            [System.Runtime.InteropServices.FieldOffset(0)] public byte B0;
            [System.Runtime.InteropServices.FieldOffset(1)] public byte B1;
            [System.Runtime.InteropServices.FieldOffset(2)] public byte B2;
            [System.Runtime.InteropServices.FieldOffset(3)] public byte B3;
        }

        private static void WriteNative(byte[] data, int offset, ushort value)
        {
            NativeBytes bits = new NativeBytes { UshortValue = value };
            data[offset] = bits.B0;
            data[offset + 1] = bits.B1;
        }

        private static void WriteNative(byte[] data, int offset, uint value)
        {
            NativeBytes bits = new NativeBytes { UintValue = value };
            data[offset] = bits.B0;
            data[offset + 1] = bits.B1;
            data[offset + 2] = bits.B2;
            data[offset + 3] = bits.B3;
        }

        public const byte MsgTemplateCatalogRequest = 0x16; // client -> host
        public const byte MsgTemplateCatalog = 0x17;        // host -> clients
        public const byte RequestSize = 14;
        public const int ChunkHeaderSize = 16;
        public const int EntryFixedSize = 6;
        public const int MaxEntriesPerChunk = 16;
        public const int MaxGuidLength = 64;
        public const int MaxCatalogEntries = 4096;

        public enum CatalogError
        {
            None = 0,
            NullOrShort,
            WrongType,
            WrongRevision,
            PartRange,
            CountRange,
            EntryRange,
            GuidLength
        }

        public static byte[] BuildCatalogRequest(uint magic, byte revision, ushort floor, uint fingerprint)
        {
            byte[] packet = new byte[RequestSize];
            WriteNative(packet, 0, magic);
            packet[4] = MsgTemplateCatalogRequest;
            packet[5] = revision;
            WriteNative(packet, 6, floor);
            WriteNative(packet, 8, fingerprint);
            return packet;
        }

        public static bool ValidateCatalogRequest(byte[] data, byte revision, out ushort floor, out uint fingerprint,
            out CatalogError error)
        {
            floor = 0; fingerprint = 0;
            if (data == null || data.Length != RequestSize) { error = CatalogError.NullOrShort; return false; }
            if (data[4] != MsgTemplateCatalogRequest) { error = CatalogError.WrongType; return false; }
            if (data[5] != revision) { error = CatalogError.WrongRevision; return false; }
            floor = BitConverter.ToUInt16(data, 6);
            fingerprint = BitConverter.ToUInt32(data, 8);
            error = CatalogError.None;
            return true;
        }

        public static byte[] BuildCatalogChunk(uint magic, byte revision, ushort floor, int part, int parts,
            int totalEntries, uint fingerprint, IList<ProjectileDescriptorWire2> entries, int start, int count)
        {
            if (entries == null || start < 0 || count < 0 || start + count > entries.Count) return null;
            if (count > MaxEntriesPerChunk) return null;
            int size = ChunkHeaderSize;
            for (int i = 0; i < count; i++)
            {
                string guid = entries[start + i].guid;
                int length = string.IsNullOrEmpty(guid) ? 0 : guid.Length;
                if (length > MaxGuidLength) return null;
                size += EntryFixedSize + length;
            }
            byte[] packet = new byte[size];
            WriteNative(packet, 0, magic);
            packet[4] = MsgTemplateCatalog;
            packet[5] = revision;
            WriteNative(packet, 6, floor);
            packet[8] = (byte)part;
            packet[9] = (byte)parts;
            WriteNative(packet, 10, (ushort)totalEntries);
            WriteNative(packet, 12, fingerprint);
            int offset = ChunkHeaderSize;
            for (int i = 0; i < count; i++)
            {
                ProjectileDescriptorWire2 entry = entries[start + i];
                string guid = entry.guid ?? string.Empty;
                packet[offset] = entry.kind;
                WriteNative(packet, offset + 1, entry.template);
                packet[offset + 3] = entry.module;
                packet[offset + 4] = entry.variant;
                packet[offset + 5] = (byte)guid.Length;
                if (guid.Length > 0)
                {
                    byte[] raw = Encoding.ASCII.GetBytes(guid);
                    Array.Copy(raw, 0, packet, offset + EntryFixedSize, raw.Length);
                }
                offset += EntryFixedSize + guid.Length;
            }
            return packet;
        }

        public static bool ValidateCatalogChunk(byte[] data, byte revision, out ushort floor, out int part,
            out int parts, out int totalEntries, out uint fingerprint, out List<ProjectileDescriptorWire2> entries,
            out CatalogError error)
        {
            return ReadCatalogChunk(data, 0, data == null ? 0 : data.Length, revision, true,
                out floor, out part, out parts, out totalEntries, out fingerprint, out entries, out error);
        }

        internal static bool ValidateCatalogShape(byte[] data, int offset, int length, byte revision)
        {
            ushort floor;
            int part, parts, totalEntries;
            uint fingerprint;
            List<ProjectileDescriptorWire2> entries;
            CatalogError error;
            return ReadCatalogChunk(data, offset, length, revision, false,
                out floor, out part, out parts, out totalEntries, out fingerprint, out entries, out error);
        }

        private static bool ReadCatalogChunk(byte[] data, int start, int length, byte revision, bool decode,
            out ushort floor, out int part, out int parts, out int totalEntries, out uint fingerprint,
            out List<ProjectileDescriptorWire2> entries, out CatalogError error)
        {
            floor = 0; part = 0; parts = 0; totalEntries = 0; fingerprint = 0; entries = null;
            if (length < ChunkHeaderSize) { error = CatalogError.NullOrShort; return false; }
            if (data[start + 4] != MsgTemplateCatalog) { error = CatalogError.WrongType; return false; }
            if (data[start + 5] != revision) { error = CatalogError.WrongRevision; return false; }
            floor = BitConverter.ToUInt16(data, start + 6);
            part = data[start + 8];
            parts = data[start + 9];
            totalEntries = BitConverter.ToUInt16(data, start + 10);
            fingerprint = BitConverter.ToUInt32(data, start + 12);
            if (parts < 1 || part >= parts) { error = CatalogError.PartRange; return false; }
            if (totalEntries < 0 || totalEntries > MaxCatalogEntries) { error = CatalogError.CountRange; return false; }
            if (decode) entries = new List<ProjectileDescriptorWire2>();
            int offset = start + ChunkHeaderSize, end = start + length, count = 0;
            while (offset < end)
            {
                if (offset > end - EntryFixedSize) { error = CatalogError.EntryRange; return false; }
                int guidLength = data[offset + 5];
                if (guidLength > MaxGuidLength) { error = CatalogError.GuidLength; return false; }
                if (offset > end - EntryFixedSize - guidLength || data[offset] > 3)
                { error = CatalogError.EntryRange; return false; }
                if (decode)
                    entries.Add(new ProjectileDescriptorWire2 {
                        kind = data[offset], template = BitConverter.ToUInt16(data, offset + 1),
                        module = data[offset + 3], variant = data[offset + 4],
                        guid = guidLength == 0 ? string.Empty : Encoding.ASCII.GetString(data, offset + EntryFixedSize, guidLength)
                    });
                count++;
                offset += EntryFixedSize + guidLength;
            }
            if (count > MaxEntriesPerChunk) { error = CatalogError.EntryRange; return false; }
            error = CatalogError.None;
            return true;
        }

        // Canonical ordering: the id of a resource is its 1-based position in this
        // order, so both sides agree on ids without transmitting them.
        public static int Compare(ProjectileDescriptorWire2 a, ProjectileDescriptorWire2 b)
        {
            if (a.kind != b.kind) return a.kind < b.kind ? -1 : 1;
            if (a.template != b.template) return a.template < b.template ? -1 : 1;
            if (a.module != b.module) return a.module < b.module ? -1 : 1;
            if (a.variant != b.variant) return a.variant < b.variant ? -1 : 1;
            return string.CompareOrdinal(a.guid ?? string.Empty, b.guid ?? string.Empty);
        }

        public static void Sort(IList<ProjectileDescriptorWire2> entries)
        {
            List<ProjectileDescriptorWire2> copy = new List<ProjectileDescriptorWire2>(entries);
            copy.Sort(Compare);
            entries.Clear();
            foreach (ProjectileDescriptorWire2 entry in copy) entries.Add(entry);
        }

        public static uint Fingerprint(IList<ProjectileDescriptorWire2> entries)
        {
            // FNV-1a over the canonical byte form: kind, template, module, variant,
            // length-prefixed guid.  Order independent by construction.
            List<ProjectileDescriptorWire2> sorted = new List<ProjectileDescriptorWire2>(entries);
            sorted.Sort(Compare);
            uint hash = 2166136261u;
            foreach (ProjectileDescriptorWire2 entry in sorted)
            {
                hash = MixByte(hash, entry.kind);
                hash = MixByte(hash, (byte)entry.template);
                hash = MixByte(hash, (byte)(entry.template >> 8));
                hash = MixByte(hash, entry.module);
                hash = MixByte(hash, entry.variant);
                string guid = entry.guid ?? string.Empty;
                hash = MixByte(hash, (byte)guid.Length);
                for (int i = 0; i < guid.Length; i++) hash = MixByte(hash, (byte)guid[i]);
            }
            return hash;
        }

        public static uint MixByte(uint hash, byte value)
        {
            unchecked { return (hash ^ value) * 16777619u; }
        }

        // 1-based id for a resource inside a canonical list, or 0 when absent.
        public static uint IdOf(IList<ProjectileDescriptorWire2> canonical, ProjectileDescriptorWire2 entry)
        {
            for (int i = 0; i < canonical.Count; i++)
                if (Compare(canonical[i], entry) == 0) return (uint)(i + 1);
            return 0u;
        }

        public static bool TryResolve(IList<ProjectileDescriptorWire2> canonical, uint id,
            out ProjectileDescriptorWire2 entry)
        {
            entry = new ProjectileDescriptorWire2();
            if (canonical == null || id == 0u || id > (uint)canonical.Count) return false;
            entry = canonical[(int)id - 1];
            return true;
        }

        public static ProjectileDescriptorWire2 DescriptorFor(ProjectileResourceKey key, ProjectileDescriptorWire2 template)
        {
            ProjectileDescriptorWire2 entry = new ProjectileDescriptorWire2();
            entry.kind = key.Kind;
            entry.template = key.Template;
            entry.module = key.Module;
            entry.variant = key.Variant;
            entry.guid = key.Source;
            return entry;
        }

        public static ProjectileResourceKey KeyFor(ProjectileDescriptorWire2 entry)
        {
            return new ProjectileResourceKey(entry.guid, entry.template, entry.kind, entry.module, entry.variant);
        }
    }

    // R5 (plan 8.2.6 first half): the join-time content manifest.  Both sides
    // fingerprint the content they can serve/resolve - the enemy guids and gun ids
    // they know - and a peer whose fingerprint differs is refused at the handshake
    // with an explicit reason instead of silently dropping unknown entities later.
    public static class ContentManifest
    {
        public const int HelloFingerprintOffset = 40;
        public const int HelloAttemptOffset = 44;
        public const int HelloCompatibilityOffset = 60;
        public const int HelloSize = 64;
        // The pre-R5 hello ended at the identity envelope.  It stays
        // *well-formed* on purpose: a peer that cannot report a manifest is
        // refused with an explicit reason at the gate instead of being dropped
        // by the shape check, which is indistinguishable from a lost datagram.
        // A real four-player run failed exactly that way before this shape was
        // accepted: every hello dropped, no refusal, no roster.
        public const int LegacyHelloSize = 40;

        // Current hello shape; older layouts are routed separately to the
        // explicit version rejection. The full compatibility value is checked
        // once at the host admission boundary.
        public static bool IsHelloShape(byte[] data, byte revision)
        {
            if (data == null) return false;
            if (data.Length != HelloSize && data.Length != HelloSize + 16) return false;
            return data[6] == revision;
        }

        public static uint Fingerprint(IList<string> enemyGuids, IList<int> gunIds)
        {
            List<string> guids = new List<string>();
            if (enemyGuids != null)
                foreach (string guid in enemyGuids) if (!string.IsNullOrEmpty(guid)) guids.Add(guid);
            guids.Sort(StringComparer.Ordinal);
            List<int> guns = new List<int>();
            if (gunIds != null) guns.AddRange(gunIds);
            guns.Sort();

            uint hash = 2166136261u;
            hash = Mix(hash, (byte)guids.Count);
            hash = Mix(hash, (byte)(guids.Count >> 8));
            foreach (string guid in guids)
            {
                hash = Mix(hash, (byte)guid.Length);
                for (int i = 0; i < guid.Length; i++) hash = Mix(hash, (byte)guid[i]);
            }
            hash = Mix(hash, (byte)guns.Count);
            hash = Mix(hash, (byte)(guns.Count >> 8));
            foreach (int id in guns)
            {
                hash = Mix(hash, (byte)id);
                hash = Mix(hash, (byte)(id >> 8));
                hash = Mix(hash, (byte)(id >> 16));
                hash = Mix(hash, (byte)(id >> 24));
            }
            return hash;
        }

        public static uint Mix(uint hash, byte value)
        {
            unchecked { return (hash ^ value) * 16777619u; }
        }

        // What the peer cannot resolve from its own content: the guids it does not
        // know, sorted.  Used for the diagnostic list, never to admit the peer.
        public static List<string> Missing(IList<string> required, IList<string> local)
        {
            HashSet<string> known = new HashSet<string>(StringComparer.Ordinal);
            if (local != null) foreach (string guid in local) if (!string.IsNullOrEmpty(guid)) known.Add(guid);
            List<string> missing = new List<string>();
            if (required != null)
                foreach (string guid in required)
                    if (!string.IsNullOrEmpty(guid) && !known.Contains(guid) && !missing.Contains(guid)) missing.Add(guid);
            missing.Sort(StringComparer.Ordinal);
            return missing;
        }
    }
}
