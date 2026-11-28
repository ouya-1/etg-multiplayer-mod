using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace EtgMultiplayer
{
    public static partial class CompatApi
    {
        internal static readonly CompatCustomGoopRegistry CustomGoops = new CompatCustomGoopRegistry();

        /// <summary>Register an external GoopDefinition under a stable cross-peer key
        /// (namespace:id). Registration order may differ between host and clients.</summary>
        public static bool RegisterGoop(string key, GoopDefinition definition)
        {
            return CustomGoops.Register(key, definition);
        }

        /// <summary>Look up the stable key for a locally registered external GoopDefinition.</summary>
        public static bool TryGetGoopKey(GoopDefinition definition, out string key)
        {
            return CustomGoops.TryGetKey(definition, out key);
        }

        /// <summary>Resolve a locally registered external GoopDefinition by its stable key.
        /// Never guesses by asset name or gameplay properties.</summary>
        public static bool TryResolveGoop(string key, out GoopDefinition definition)
        {
            return CustomGoops.TryResolve(key, out definition);
        }
    }

    internal enum CompatCustomGoopResolveResult : byte
    {
        Resolved = 0,
        Unregistered = 1,
        InvalidKey = 2,
        HashMismatch = 3
    }

    // Maps external GoopDefinitions to deterministic wire identities ("compat:<namespace>:<id>")
    // that fit inside existing MsgGoopDefinitions (0x4C) without changing wire layout or revision.
    internal sealed class CompatCustomGoopRegistry
    {
        internal const string WirePrefix = "compat:";
        internal const int MaxKeyBytes = GoopWire.MaxDefinitionName - 7; // "compat:".Length == 7

        private sealed class Entry
        {
            public readonly string Key;
            public readonly string WireName;
            public readonly ulong ContentHash;
            public readonly GoopDefinition Definition;

            public Entry(string key, string wireName, ulong contentHash, GoopDefinition definition)
            {
                Key = key;
                WireName = wireName;
                ContentHash = contentHash;
                Definition = definition;
            }
        }

        private sealed class ReferenceComparer : IEqualityComparer<GoopDefinition>
        {
            public static readonly ReferenceComparer Instance = new ReferenceComparer();

            public bool Equals(GoopDefinition x, GoopDefinition y)
            {
                return ReferenceEquals(x, y);
            }

            public int GetHashCode(GoopDefinition obj)
            {
                return RuntimeHelpers.GetHashCode(obj);
            }
        }

        private readonly Dictionary<string, Entry> byKey =
            new Dictionary<string, Entry>(StringComparer.Ordinal);
        private readonly Dictionary<GoopDefinition, Entry> byDefinition =
            new Dictionary<GoopDefinition, Entry>(ReferenceComparer.Instance);

        internal int Count { get { return byKey.Count; } }

        internal static bool IsWireKey(string wireName)
        {
            return wireName != null && wireName.StartsWith(WirePrefix, StringComparison.Ordinal);
        }

        internal static bool IsValidKey(string key)
        {
            if (key == null || key.Length < 3 || key.Length > MaxKeyBytes) return false;
            int colon = -1;
            for (int i = 0; i < key.Length; i++)
            {
                char c = key[i];
                if (c == ':')
                {
                    if (colon >= 0) return false;
                    colon = i;
                }
                else if (!((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') ||
                    (c >= '0' && c <= '9') || c == '.' || c == '-' || c == '_'))
                {
                    return false;
                }
            }
            if (colon <= 0 || colon == key.Length - 1) return false;
            // Reject path-traversal segments and leading/trailing dots in either segment.
            if (key[0] == '.' || key[colon - 1] == '.' ||
                key[colon + 1] == '.' || key[key.Length - 1] == '.')
                return false;
            if (key.IndexOf("..", StringComparison.Ordinal) >= 0) return false;
            // Reserve protocol/discovery namespaces.
            if (colon == 6 && key.StartsWith("compat:", StringComparison.Ordinal)) return false;
            if (colon == 7 && key.StartsWith("journal:", StringComparison.Ordinal)) return false;
            return true;
        }

        internal static ulong ComputeWireContentHash(string key)
        {
            // Domain-separated 64-bit FNV-1a over ASCII key; zero heap allocation.
            const ulong offsetBasis = 14695981039346656037UL;
            const ulong prime = 1099511628211UL;
            const string domain = "compat-goop-v1\0";
            ulong hash = offsetBasis;
            for (int i = 0; i < domain.Length; i++)
            {
                hash ^= (byte)domain[i];
                hash *= prime;
            }
            for (int i = 0; i < key.Length; i++)
            {
                hash ^= (byte)key[i];
                hash *= prime;
            }
            return hash == 0UL ? 1UL : hash;
        }

        internal bool Register(string key, GoopDefinition definition)
        {
            if (definition == null || !IsValidKey(key)) return false;
            Entry existing;
            if (byKey.TryGetValue(key, out existing))
                return ReferenceEquals(existing.Definition, definition);
            if (byDefinition.ContainsKey(definition)) return false;
            string wireName = WirePrefix + key;
            ulong contentHash = ComputeWireContentHash(key);
            Entry entry = new Entry(key, wireName, contentHash, definition);
            byKey.Add(key, entry);
            byDefinition.Add(definition, entry);
            return true;
        }

        internal bool TryGetKey(GoopDefinition definition, out string key)
        {
            key = null;
            if (definition == null || byDefinition.Count == 0) return false;
            Entry entry;
            if (!byDefinition.TryGetValue(definition, out entry)) return false;
            key = entry.Key;
            return true;
        }

        internal bool TryResolve(string key, out GoopDefinition definition)
        {
            definition = null;
            if (!IsValidKey(key) || byKey.Count == 0) return false;
            Entry entry;
            if (!byKey.TryGetValue(key, out entry)) return false;
            definition = entry.Definition;
            return true;
        }

        // Hot-path lookup: zero allocation for both vanilla and registered external goops.
        internal bool TryGetWireIdentity(GoopDefinition definition, out string wireName, out ulong contentHash)
        {
            wireName = null;
            contentHash = 0UL;
            if (definition == null || byDefinition.Count == 0) return false;
            Entry entry;
            if (!byDefinition.TryGetValue(definition, out entry)) return false;
            wireName = entry.WireName;
            contentHash = entry.ContentHash;
            return true;
        }

        // Hot-path validation: zero allocation.
        internal bool MatchesWireIdentity(GoopDefinition definition, string wireName, ulong contentHash)
        {
            if (definition == null || byDefinition.Count == 0) return false;
            Entry entry;
            return byDefinition.TryGetValue(definition, out entry)
                && string.Equals(entry.WireName, wireName, StringComparison.Ordinal)
                && entry.ContentHash == contentHash;
        }

        internal CompatCustomGoopResolveResult TryResolveWireEntry(string wireName, ulong contentHash,
            out GoopDefinition definition)
        {
            definition = null;
            if (!IsWireKey(wireName)) return CompatCustomGoopResolveResult.InvalidKey;
            string key = wireName.Substring(WirePrefix.Length);
            if (!IsValidKey(key)) return CompatCustomGoopResolveResult.InvalidKey;
            if (contentHash != ComputeWireContentHash(key))
                return CompatCustomGoopResolveResult.HashMismatch;
            Entry entry;
            if (!byKey.TryGetValue(key, out entry))
                return CompatCustomGoopResolveResult.Unregistered;
            definition = entry.Definition;
            return CompatCustomGoopResolveResult.Resolved;
        }

        internal void Clear()
        {
            byKey.Clear();
            byDefinition.Clear();
        }
    }
}
