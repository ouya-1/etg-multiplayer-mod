using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public static partial class CompatApi
    {
        /// <summary>
        /// Notifies the multiplayer runtime that the local player attached or updated a
        /// persistent visual (e.g., aura). Pure visual only; blocked during remote replay.
        /// </summary>
        public static bool PublishLocalPersistentVisualAttach(
            uint instanceId, string assetKey,
            Vector3 localOffset, Vector3 localScale, Color32 tint,
            bool visible, bool flipX, bool flipY, bool attachToBody, short sortingOrder)
        {
            EtgMultiplayerPlugin plugin = EtgMultiplayerPlugin.Instance;
            if (plugin == null) return false;
            return plugin.PublishCompatPersistentVisualAttach(
                instanceId, assetKey, localOffset, localScale, tint,
                visible, flipX, flipY, attachToBody, sortingOrder);
        }

        /// <summary>
        /// Notifies the multiplayer runtime that the local player detached a persistent visual.
        /// </summary>
        public static bool PublishLocalPersistentVisualDetach(uint instanceId)
        {
            EtgMultiplayerPlugin plugin = EtgMultiplayerPlugin.Instance;
            if (plugin == null) return false;
            return plugin.PublishCompatPersistentVisualDetach(instanceId);
        }
    }

    internal interface ICompatUnityVisualContext : ICompatPersistentVisualOrigins
    {
        Transform ResolveAttachParent(byte slot, bool attachToBody);
    }

    internal sealed class CompatPersistentVisualUnity
    {
        // 对接 PR12（EtgMultiplayerCompatVisualAssets.cs）的统一本地表现资源表，
        // 未命中时回退到 PR16 内部轻量默认表（DefaultVisualAssets）。
        private sealed class Pr12VisualAssetResolverAdapter : ICompatVisualAssetResolver
        {
            internal static readonly Pr12VisualAssetResolverAdapter Instance = new Pr12VisualAssetResolverAdapter();

            public bool TryResolve(string key, out object asset)
            {
                UnityEngine.Object unityAsset;
                if (CompatApi.TryResolveVisualAsset(key, out unityAsset) && unityAsset != null)
                {
                    asset = unityAsset;
                    return true;
                }
                return CompatApi.DefaultVisualAssets.TryResolve(key, out asset);
            }

            public bool TryGetKey(object asset, out string key)
            {
                UnityEngine.Object unityAsset = asset as UnityEngine.Object;
                if (unityAsset != null && CompatApi.TryGetVisualAssetKey(unityAsset, out key))
                    return true;
                return CompatApi.DefaultVisualAssets.TryGetKey(asset, out key);
            }
        }

        private sealed class UnityCompatPersistentVisualHost : ICompatPersistentVisualHost, ICompatPersistentVisualOrigins
        {
            private readonly ICompatUnityVisualContext context;
            private readonly Dictionary<ulong, GameObject> spawned = new Dictionary<ulong, GameObject>();
            private readonly Dictionary<ulong, string> spawnedKey = new Dictionary<ulong, string>();
            private readonly List<ulong> removeScratch = new List<ulong>();

            internal UnityCompatPersistentVisualHost(ICompatUnityVisualContext context) { this.context = context; }

            public uint[] Bindings { get { return context.Bindings; } }
            public bool Current(int slot, uint binding) { return context.Current(slot, binding); }
            public uint LegacyBinding(int slot) { return context.LegacyBinding(slot); }
            public void Adopt(int slot, uint binding) { context.Adopt(slot, binding); }

            public bool AttachOrUpdateVisual(byte slot, uint instanceId, object localAsset, ref CompatPersistentVisualRecord record)
            {
                GameObject prefab = localAsset as GameObject;
                if (prefab == null) return false;

                Transform parent = context.ResolveAttachParent(slot, (record.Flags & CompatPersistentVisualWire.FlagAttachToBody) != 0);
                ulong key = ((ulong)slot << 32) | instanceId;

                GameObject instance;
                string existingKey;
                bool hasInstance = spawned.TryGetValue(key, out instance) && instance != null;
                if (hasInstance && (!spawnedKey.TryGetValue(key, out existingKey) || existingKey != record.AssetKey))
                {
                    Object.Destroy(instance);
                    spawned.Remove(key);
                    spawnedKey.Remove(key);
                    hasInstance = false;
                }

                if (parent == null)
                {
                    if (hasInstance) instance.SetActive(false);
                    return true;
                }

                if (!hasInstance)
                {
                    instance = Object.Instantiate(prefab);
                    instance.name = "EtgmCompatAura_" + slot + "_" + instanceId;
                    NeutralizeGameplayComponents(instance);
                    spawned[key] = instance;
                    spawnedKey[key] = record.AssetKey;
                }

                if (instance.transform.parent != parent)
                    instance.transform.SetParent(parent, false);
                instance.transform.localPosition = new Vector3(record.OffsetX, record.OffsetY, record.OffsetZ);
                instance.transform.localScale = new Vector3(
                    (record.Flags & CompatPersistentVisualWire.FlagFlipX) != 0 ? -record.ScaleX : record.ScaleX,
                    (record.Flags & CompatPersistentVisualWire.FlagFlipY) != 0 ? -record.ScaleY : record.ScaleY,
                    record.ScaleZ);

                bool visible = (record.Flags & CompatPersistentVisualWire.FlagVisible) != 0;
                if (instance.activeSelf != visible) instance.SetActive(visible);

                tk2dBaseSprite sprite = instance.GetComponent<tk2dBaseSprite>();
                if (sprite != null)
                {
                    sprite.color = new Color32(record.ColorR, record.ColorG, record.ColorB, record.ColorA);
                    if (sprite.renderer != null) sprite.renderer.sortingOrder = record.SortingOrder;
                }
                return true;
            }

            public void DetachVisual(byte slot, uint instanceId)
            {
                ulong key = ((ulong)slot << 32) | instanceId;
                GameObject instance;
                if (spawned.TryGetValue(key, out instance))
                {
                    if (instance != null) Object.Destroy(instance);
                    spawned.Remove(key);
                }
                spawnedKey.Remove(key);
            }

            public void ClearSlotVisuals(byte slot)
            {
                removeScratch.Clear();
                foreach (KeyValuePair<ulong, GameObject> pair in spawned)
                {
                    if ((byte)(pair.Key >> 32) == slot)
                    {
                        if (pair.Value != null) Object.Destroy(pair.Value);
                        removeScratch.Add(pair.Key);
                    }
                }
                for (int i = 0; i < removeScratch.Count; ++i)
                {
                    spawned.Remove(removeScratch[i]);
                    spawnedKey.Remove(removeScratch[i]);
                }
                removeScratch.Clear();
            }

            public void ClearAllVisuals()
            {
                foreach (GameObject instance in spawned.Values)
                    if (instance != null) Object.Destroy(instance);
                spawned.Clear();
                spawnedKey.Clear();
                removeScratch.Clear();
            }

            // Receiver-side safety: strip/disable any gameplay components so a remote persistent
            // visual can never apply buffs, stat modifiers, collision, or item callbacks.
            private static void NeutralizeGameplayComponents(GameObject root)
            {
                MonoBehaviour[] behaviours = root.GetComponentsInChildren<MonoBehaviour>(true);
                for (int i = 0; i < behaviours.Length; ++i)
                {
                    MonoBehaviour b = behaviours[i];
                    if (b == null) continue;
                    if (b is PickupObject || b is Projectile || b is SpeculativeRigidbody)
                        b.enabled = false;
                }
            }
        }

        private readonly UnityCompatPersistentVisualHost host;
        private readonly CompatPersistentVisualController controller;
        private readonly List<CompatPersistentVisualRecord> tickScratch = new List<CompatPersistentVisualRecord>();

        internal CompatPersistentVisualUnity(ICompatUnityVisualContext context)
        {
            host = new UnityCompatPersistentVisualHost(context);
            controller = new CompatPersistentVisualController(null, host);
        }

        internal static void EnsureResolver()
        {
            if (object.ReferenceEquals(CompatApi.ActiveVisualAssetResolver, CompatApi.DefaultVisualAssets))
                CompatApi.SetVisualAssetResolver(Pr12VisualAssetResolverAdapter.Instance);
        }

        internal CompatPersistentVisualController Controller { get { return controller; } }

        internal bool TryLocalAttach(byte slot, byte revision, uint instanceId, string assetKey,
            Vector3 localOffset, Vector3 localScale, Color32 tint,
            bool visible, bool flipX, bool flipY, bool attachToBody, short sortingOrder, out byte[] packet)
        {
            CompatPersistentVisualRecord rec = new CompatPersistentVisualRecord();
            rec.Slot = slot;
            rec.Flags = (byte)((visible ? CompatPersistentVisualWire.FlagVisible : 0)
                | (flipX ? CompatPersistentVisualWire.FlagFlipX : 0)
                | (flipY ? CompatPersistentVisualWire.FlagFlipY : 0)
                | (attachToBody ? CompatPersistentVisualWire.FlagAttachToBody : 0));
            rec.InstanceId = instanceId;
            rec.OffsetX = localOffset.x;
            rec.OffsetY = localOffset.y;
            rec.OffsetZ = localOffset.z;
            rec.ScaleX = localScale.x;
            rec.ScaleY = localScale.y;
            rec.ScaleZ = localScale.z;
            rec.ColorR = tint.r;
            rec.ColorG = tint.g;
            rec.ColorB = tint.b;
            rec.ColorA = tint.a;
            rec.SortingOrder = sortingOrder;
            rec.AssetKey = assetKey;

            return controller.TryLocalAttach(ref rec, revision, out packet);
        }

        internal void Tick(byte localSlot)
        {
            controller.CopyActiveRecords(tickScratch);
            for (int i = 0; i < tickScratch.Count; ++i)
            {
                CompatPersistentVisualRecord rec = tickScratch[i];
                if (rec.Slot == localSlot) continue;
                object asset;
                if (CompatApi.TryResolvePersistentVisualAsset(rec.AssetKey, out asset) && asset != null)
                    host.AttachOrUpdateVisual(rec.Slot, rec.InstanceId, asset, ref rec);
            }
            tickScratch.Clear();
        }

        internal void Clear()
        {
            controller.ClearAll();
            tickScratch.Clear();
        }
    }
}
