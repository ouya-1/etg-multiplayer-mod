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

    public partial class EtgMultiplayerPlugin
    {
        // 最终消息号别名（指向 CompatPersistentVisualWire.Message = 0x3E）。
        private const byte MsgCompatPersistentVisual = CompatPersistentVisualWire.Message;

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
            private readonly EtgMultiplayerPlugin plugin;
            private readonly Dictionary<ulong, GameObject> spawned = new Dictionary<ulong, GameObject>();
            private readonly Dictionary<ulong, string> spawnedKey = new Dictionary<ulong, string>();
            private readonly List<ulong> removeScratch = new List<ulong>();

            internal UnityCompatPersistentVisualHost(EtgMultiplayerPlugin plugin)
            {
                this.plugin = plugin;
            }

            public uint[] Bindings { get { return plugin.compatVisualBindings; } }

            public bool Current(int slot, uint binding)
            {
                if (!plugin.IsClient)
                {
                    Peer sender = plugin.FindPeerBySlot(slot);
                    return sender != null && sender.originBinding == binding;
                }
                if (slot == plugin.mySlot) return binding == plugin.localOriginBinding;
                Peer player;
                return plugin.remotePlayers.TryGetValue(slot, out player)
                    && plugin.RemoteIdentityAdmitted(slot, binding, player);
            }

            public uint LegacyBinding(int slot)
            {
                Peer player;
                if ((plugin.retiredVisualSlots & (1 << slot)) != 0
                    || !plugin.remotePlayers.TryGetValue(slot, out player)
                    || !plugin.RemoteIdentityAdmitted(slot, player.originBinding, player)) return 0;
                return player.originBinding;
            }

            public void Adopt(int slot, uint binding)
            {
                plugin.SetCompatVisualOrigin(slot, binding, false);
            }

            public bool AttachOrUpdateVisual(byte slot, uint instanceId, object localAsset, ref CompatPersistentVisualRecord record)
            {
                GameObject prefab = localAsset as GameObject;
                if (prefab == null) return false;

                Transform parent = ResolveAttachParent(slot, (record.Flags & CompatPersistentVisualWire.FlagAttachToBody) != 0);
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

            private Transform ResolveAttachParent(byte slot, bool attachToBody)
            {
                GameObject ghost;
                if (!plugin.ghosts.TryGetValue(slot, out ghost) || ghost == null) return null;
                if (attachToBody)
                {
                    tk2dBaseSprite body = plugin.BodySpriteFor(slot, ghost);
                    if (body != null) return body.transform;
                }
                return ghost.transform;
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

        private UnityCompatPersistentVisualHost compatPersistentVisualHost;
        private CompatPersistentVisualController compatPersistentVisualController;
        private readonly List<CompatPersistentVisualRecord> compatPersistentVisualTickScratch = new List<CompatPersistentVisualRecord>();

        private CompatPersistentVisualController EnsureCompatPersistentVisualController()
        {
            if (object.ReferenceEquals(CompatApi.ActiveVisualAssetResolver, CompatApi.DefaultVisualAssets))
                CompatApi.SetVisualAssetResolver(Pr12VisualAssetResolverAdapter.Instance);
            if (compatPersistentVisualController == null)
            {
                compatPersistentVisualHost = new UnityCompatPersistentVisualHost(this);
                compatPersistentVisualController = new CompatPersistentVisualController(null, compatPersistentVisualHost);
            }
            return compatPersistentVisualController;
        }

        internal bool PublishCompatPersistentVisualAttach(
            uint instanceId, string assetKey,
            Vector3 localOffset, Vector3 localScale, Color32 tint,
            bool visible, bool flipX, bool flipY, bool attachToBody, short sortingOrder)
        {
            if (!sessionStarted || !LocalVitalsReady()) return false;
            CompatPersistentVisualController ctrl = EnsureCompatPersistentVisualController();
            CompatPersistentVisualRecord rec = new CompatPersistentVisualRecord();
            rec.Slot = IsClient ? mySlot : (byte)0;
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

            byte[] packet;
            if (!ctrl.TryLocalAttach(ref rec, ProtocolRevision, out packet)) return false;
            if (IsClient) SendWorldPacket(packet, manualPeer);
            else BroadcastWorldPacket(packet);
            return true;
        }

        internal bool PublishCompatPersistentVisualDetach(uint instanceId)
        {
            if (!sessionStarted || !LocalVitalsReady()) return false;
            if (compatPersistentVisualController == null) return false;
            byte slot = IsClient ? mySlot : (byte)0;
            byte[] packet;
            if (!compatPersistentVisualController.TryLocalDetach(slot, instanceId, ProtocolRevision, out packet)) return false;
            if (IsClient) SendWorldPacket(packet, manualPeer);
            else BroadcastWorldPacket(packet);
            return true;
        }

        private void HandleCompatPersistentVisualUplink(byte[] packet, Peer connection)
        {
            if (IsClient || CompatPersistentVisualWire.HostSnapshot(packet[7])
                || !AcceptCompatVisualOrigin(packet[5], connection)) return;
            uint binding = currentEnvelopeBinding;
            CompatPersistentVisualController ctrl = EnsureCompatPersistentVisualController();
            bool shouldRelay;
            if (!ctrl.HandleHostUplink(packet, (byte)connection.assignedSlot, ProtocolRevision, out shouldRelay)) return;
            if (!shouldRelay) return;
            RelayCompatVisual(packet, connection, binding);
        }

        private void ReceiveCompatPersistentVisual(byte[] packet)
        {
            if (!IsClient) return;
            // Only a host snapshot may contain records for multiple slots. Deltas
            // must instead match their own slot, including slot zero for host deltas.
            bool snapshot = CompatPersistentVisualWire.HostSnapshot(packet[7]);
            if ((snapshot && packet[5] != 0) || !AcceptCompatVisualOrigin(snapshot ? 0 : packet[5], null)) return;
            CompatPersistentVisualController ctrl = EnsureCompatPersistentVisualController();
            ctrl.ApplyFromHost(packet, mySlot, ProtocolRevision);
        }

        private void ReplayCompatPersistentVisualsTo(PeerHandle target)
        {
            if (IsClient || !sessionStarted || compatPersistentVisualController == null) return;
            byte[] snapshot = compatPersistentVisualController.BuildSnapshotPacket(ProtocolRevision);
            if (snapshot != null) SendWorldPacket(snapshot, target);
        }

        private void TickCompatPersistentVisuals()
        {
            if (compatPersistentVisualController == null || compatPersistentVisualController.ActiveCount == 0) return;
            if (!sessionStarted || GameManager.Instance.IsLoadingLevel)
            {
                ClearCompatPersistentVisuals();
                return;
            }
            if (ClientRecoveryBlocked) return;
            byte localSlot = IsClient ? mySlot : (byte)0;
            compatPersistentVisualController.CopyActiveRecords(compatPersistentVisualTickScratch);
            for (int i = 0; i < compatPersistentVisualTickScratch.Count; ++i)
            {
                CompatPersistentVisualRecord rec = compatPersistentVisualTickScratch[i];
                if (rec.Slot == localSlot) continue;
                object asset;
                if (CompatApi.TryResolvePersistentVisualAsset(rec.AssetKey, out asset) && asset != null)
                    compatPersistentVisualHost.AttachOrUpdateVisual(rec.Slot, rec.InstanceId, asset, ref rec);
            }
            compatPersistentVisualTickScratch.Clear();
        }

        private void ClearCompatPersistentVisualSlot(int slot, bool retired = true)
        {
            if (slot < 0 || slot > CompatPersistentVisualWire.MaxSlot) return;
            // Record roster removal even if no visual has arrived yet.
            if (retired && IsClient && slot != 0) retiredVisualSlots |= 1 << slot;
            if (compatPersistentVisualController != null) compatPersistentVisualController.ClearSlot((byte)slot);
        }

        private void ClearCompatPersistentVisuals()
        {
            retiredVisualSlots = 0;
            if (compatPersistentVisualController == null) return;
            compatPersistentVisualController.ClearAll();
            compatPersistentVisualTickScratch.Clear();
        }
    }
}
