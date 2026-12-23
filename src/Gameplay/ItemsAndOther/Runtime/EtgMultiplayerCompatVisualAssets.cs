using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text;
using UnityEngine;

namespace EtgMultiplayer
{
    // Local-only visual asset registry for external presentation assets (VFX prefabs, etc.).
    // Remote peers can only reference stable keys (or digests of locally registered keys);
    // paths, resource locations and C# type names from the wire are never loaded or reflected.
    public static partial class CompatApi
    {
        internal static readonly CompatVisualAssetRegistry VisualAssets = new CompatVisualAssetRegistry();

        /// <summary>Register a local visual asset under a stable namespace:name key on the game thread.</summary>
        public static bool RegisterVisualAsset(string key, UnityEngine.Object asset)
        {
            return VisualAssets.Register(key, asset);
        }

        /// <summary>Resolve a locally registered visual asset by stable key. Never loads paths or types.</summary>
        public static bool TryResolveVisualAsset(string key, out UnityEngine.Object asset)
        {
            return VisualAssets.TryResolve(key, out asset);
        }

        /// <summary>Resolve a locally registered visual asset of type T by stable key.</summary>
        public static bool TryResolveVisualAsset<T>(string key, out T asset) where T : UnityEngine.Object
        {
            return VisualAssets.TryResolve<T>(key, out asset);
        }

        /// <summary>Look up the normalized stable key of a locally registered visual asset.</summary>
        public static bool TryGetVisualAssetKey(UnityEngine.Object asset, out string key)
        {
            return VisualAssets.TryGetKey(asset, out key);
        }

        /// <summary>Compute the 64-bit digest for a locally registered, live visual asset key.</summary>
        public static bool TryGetVisualAssetDigest(string key, out ulong digest)
        {
            return VisualAssets.TryGetDigest(key, out digest);
        }

        /// <summary>Resolve a locally registered visual asset by its 64-bit stable-key digest.</summary>
        public static bool TryResolveVisualAssetDigest(ulong digest, out UnityEngine.Object asset)
        {
            return VisualAssets.TryResolveDigest(digest, out asset);
        }

        /// <summary>Resolve a locally registered visual asset of type T by its 64-bit stable-key digest.</summary>
        public static bool TryResolveVisualAssetDigest<T>(ulong digest, out T asset) where T : UnityEngine.Object
        {
            return VisualAssets.TryResolveDigest<T>(digest, out asset);
        }

        /// <summary>Validate and normalize a stable visual asset key (ASCII lowercase namespace:name).</summary>
        public static bool TryNormalizeVisualAssetKey(string key, out string normalized)
        {
            return CompatVisualAssetRegistry.TryNormalizeKey(key, out normalized);
        }
    }

    internal sealed class CompatVisualAssetRegistry
    {
        internal const int MaxKeyBytes = 128;

        private sealed class ReferenceComparer : IEqualityComparer<UnityEngine.Object>
        {
            internal static readonly ReferenceComparer Instance = new ReferenceComparer();

            public bool Equals(UnityEngine.Object x, UnityEngine.Object y)
            {
                return object.ReferenceEquals(x, y);
            }

            public int GetHashCode(UnityEngine.Object obj)
            {
                return RuntimeHelpers.GetHashCode(obj);
            }
        }

        private readonly Dictionary<string, UnityEngine.Object> byKey
            = new Dictionary<string, UnityEngine.Object>(StringComparer.Ordinal);
        private readonly Dictionary<UnityEngine.Object, string> byAsset
            = new Dictionary<UnityEngine.Object, string>(ReferenceComparer.Instance);
        private readonly Dictionary<ulong, string> byDigest = new Dictionary<ulong, string>();

        internal int Count
        {
            get { return byKey.Count; }
        }

        internal static bool TryNormalizeKey(string key, out string normalized)
        {
            normalized = null;
            if (key == null || key.Length < 3 || key.Length > MaxKeyBytes) return false;
            int colon = -1;
            bool hasUpper = false;
            bool prevDot = false;
            for (int i = 0; i < key.Length; ++i)
            {
                char c = key[i];
                if (c == ':')
                {
                    if (colon >= 0) return false;
                    colon = i;
                    prevDot = false;
                }
                else if (c >= 'a' && c <= 'z')
                {
                    prevDot = false;
                }
                else if (c >= 'A' && c <= 'Z')
                {
                    hasUpper = true;
                    prevDot = false;
                }
                else if ((c >= '0' && c <= '9') || c == '-' || c == '_')
                {
                    prevDot = false;
                }
                else if (c == '.')
                {
                    if (prevDot) return false;
                    prevDot = true;
                }
                else
                {
                    return false;
                }
            }
            if (colon <= 0 || colon == key.Length - 1) return false;
            if (key[0] == '.' || key[colon - 1] == '.' || key[colon + 1] == '.' || key[key.Length - 1] == '.')
                return false;
            if (!hasUpper)
            {
                normalized = key;
                return true;
            }
            char[] chars = new char[key.Length];
            for (int i = 0; i < key.Length; ++i)
            {
                char c = key[i];
                chars[i] = (c >= 'A' && c <= 'Z') ? (char)(c + 32) : c;
            }
            normalized = new string(chars);
            return true;
        }

        internal static ulong ComputeDigest(string canonicalKey)
        {
            ulong hash = 14695981039346656037UL;
            for (int i = 0; i < canonicalKey.Length; ++i)
            {
                hash ^= (byte)canonicalKey[i];
                hash *= 1099511628211UL;
            }
            return hash;
        }

        internal bool Register(string key, UnityEngine.Object asset)
        {
            if (asset == null) return false;
            string normalized;
            if (!TryNormalizeKey(key, out normalized)) return false;
            UnityEngine.Object prior;
            if (byKey.TryGetValue(normalized, out prior))
                return object.ReferenceEquals(prior, asset);
            if (byAsset.ContainsKey(asset)) return false;
            byKey.Add(normalized, asset);
            byAsset.Add(asset, normalized);
            ulong digest = ComputeDigest(normalized);
            if (byDigest.ContainsKey(digest)) byDigest[digest] = null;
            else byDigest.Add(digest, normalized);
            return true;
        }

        internal bool TryResolve(string key, out UnityEngine.Object asset)
        {
            asset = null;
            if (string.IsNullOrEmpty(key)) return false;
            UnityEngine.Object found;
            if (!byKey.TryGetValue(key, out found))
            {
                string normalized;
                if (!TryNormalizeKey(key, out normalized) || object.ReferenceEquals(normalized, key)
                    || !byKey.TryGetValue(normalized, out found))
                    return false;
            }
            if (found == null) return false;
            asset = found;
            return true;
        }

        internal bool TryResolve<T>(string key, out T asset) where T : UnityEngine.Object
        {
            asset = null;
            UnityEngine.Object found;
            if (!TryResolve(key, out found)) return false;
            T typed = found as T;
            if (typed == null) return false;
            asset = typed;
            return true;
        }

        internal bool TryGetKey(UnityEngine.Object asset, out string key)
        {
            key = null;
            if (asset == null) return false;
            return byAsset.TryGetValue(asset, out key);
        }

        internal bool TryGetDigest(string key, out ulong digest)
        {
            digest = 0UL;
            UnityEngine.Object found;
            string normalized;
            if (!TryNormalizeKey(key, out normalized)) return false;
            if (!byKey.TryGetValue(normalized, out found) || found == null) return false;
            digest = ComputeDigest(normalized);
            return true;
        }

        internal bool TryResolveDigest(ulong digest, out UnityEngine.Object asset)
        {
            asset = null;
            string key;
            if (!byDigest.TryGetValue(digest, out key) || key == null) return false;
            UnityEngine.Object found;
            if (!byKey.TryGetValue(key, out found) || found == null) return false;
            asset = found;
            return true;
        }

        internal bool TryResolveDigest<T>(ulong digest, out T asset) where T : UnityEngine.Object
        {
            asset = null;
            UnityEngine.Object found;
            if (!TryResolveDigest(digest, out found)) return false;
            T typed = found as T;
            if (typed == null) return false;
            asset = typed;
            return true;
        }

        internal bool TryResolveField(byte[] data, int offset, int length, out UnityEngine.Object asset)
        {
            asset = null;
            if (data == null || length < 3 || length > MaxKeyBytes || offset < 0
                || offset > data.Length - length)
                return false;
            for (int i = 0; i < length; ++i)
            {
                byte b = data[offset + i];
                if (b < 0x21 || b > 0x7E) return false;
            }
            return TryResolve(Encoding.ASCII.GetString(data, offset, length), out asset);
        }
    }
}
