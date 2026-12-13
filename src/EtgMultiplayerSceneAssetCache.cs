using System.Collections.Generic;

namespace EtgMultiplayer
{
    internal sealed class SceneAssetCache<TKey, TAsset> where TAsset : UnityEngine.Object
    {
        private struct Entry
        {
            public TAsset Asset;
            public float RetryAt;
        }

        private readonly Dictionary<TKey, Entry> entries = new Dictionary<TKey, Entry>();

        public bool TryGet(TKey key, float now, out TAsset asset)
        {
            Entry entry;
            if (entries.TryGetValue(key, out entry))
            {
                if (entry.Asset != null) { asset = entry.Asset; return true; }
                if (now < entry.RetryAt) { asset = null; return true; }
            }
            asset = null;
            return false;
        }

        public void Record(TKey key, TAsset asset, float now)
        {
            entries[key] = new Entry { Asset = asset, RetryAt = asset == null ? now + 2f : 0f };
        }

        // A caller with a finite presentation deadline can skip impossible retries.
        public float RetryAt(TKey key)
        {
            Entry entry;
            return entries.TryGetValue(key, out entry) ? entry.RetryAt : 0f;
        }

        public void Clear()
        {
            entries.Clear();
        }
    }
}
