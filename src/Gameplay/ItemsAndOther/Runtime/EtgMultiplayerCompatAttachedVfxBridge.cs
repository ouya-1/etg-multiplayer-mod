// PR15 thin Unity/Harmony bridge for external item one-shot character-attached VFX.
// Core wire codec, resolver, deduplication, and replay-depth protection live in
// src/EtgMultiplayerCompatAttachedVfx.cs.
using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public static partial class CompatApi
    {
        static CompatApi()
        {
            BindDefaultAttachedVfxVisualAssetFallback();
        }

        internal static void BindDefaultAttachedVfxVisualAssetFallback()
        {
            if (DefaultAttachedVfxResolver.ExternalKeyLookup == null)
                DefaultAttachedVfxResolver.ExternalKeyLookup = LookupPr12VisualAssetKey;
            if (DefaultAttachedVfxResolver.ExternalPrefabLookup == null)
                DefaultAttachedVfxResolver.ExternalPrefabLookup = LookupPr12VisualAssetPrefab;
            if (DefaultAttachedVfxResolver.ExternalKeyBytesLookup == null)
                DefaultAttachedVfxResolver.ExternalKeyBytesLookup = TryLookupPr12VisualAssetByKeyBytes;
        }

        private static string LookupPr12VisualAssetKey(object prefab)
        {
            if (VisualAssets.Count == 0) return null;
            GameObject go = prefab as GameObject;
            if (go == null) return null;
            string key;
            return TryGetVisualAssetKey(go, out key) ? key : null;
        }

        private static object LookupPr12VisualAssetPrefab(string effectKey)
        {
            if (VisualAssets.Count == 0 || string.IsNullOrEmpty(effectKey)) return null;
            GameObject go;
            return TryResolveVisualAsset<GameObject>(effectKey, out go) ? go : null;
        }

        // Zero-allocation hot-path resolution against PR12 CompatApi.VisualAssets using
        // FNV-1a 64-bit digest + exact ASCII verification.
        private static bool TryLookupPr12VisualAssetByKeyBytes(byte[] buffer, int offset, int length,
            out string effectKey, out object prefab)
        {
            effectKey = null;
            prefab = null;
            if (VisualAssets.Count == 0 || buffer == null || offset < 0
                || length < CompatAttachedVfxWire.KeyMin || length > CompatAttachedVfxWire.KeyMax
                || offset > buffer.Length - length)
                return false;

            ulong digest = 14695981039346656037UL;
            for (int i = 0; i < length; ++i)
            {
                byte b = buffer[offset + i];
                if (b >= (byte)'A' && b <= (byte)'Z') b = (byte)(b + 32);
                digest ^= b;
                digest *= 1099511628211UL;
            }

            GameObject go;
            if (!TryResolveVisualAssetDigest<GameObject>(digest, out go) || go == null)
                return false;

            string canonicalKey;
            if (!TryGetVisualAssetKey(go, out canonicalKey) || canonicalKey == null || canonicalKey.Length != length)
                return false;

            for (int i = 0; i < length; ++i)
            {
                byte b = buffer[offset + i];
                if (b >= (byte)'A' && b <= (byte)'Z') b = (byte)(b + 32);
                if ((byte)canonicalKey[i] != b) return false;
            }

            effectKey = canonicalKey;
            prefab = go;
            return true;
        }
    }

    public partial class EtgMultiplayerPlugin
    {
        private static readonly Dictionary<Type, FieldInfo[]> compatAttachedVfxFields
            = new Dictionary<Type, FieldInfo[]>();
        private static bool compatAttachedVfxHooksReady;

        private readonly CompatAttachedVfxRelay compatAttachedVfxRelay = new CompatAttachedVfxRelay();
        private Action<CompatAttachedVfxPlaybackRequest> compatAttachedVfxReplayAction;
        private Action<byte[]> compatAttachedVfxForwardAction;
        private uint compatAttachedVfxForwardBinding;

        private void InstallCompatAttachedVfxHooks(Harmony harmony)
        {
            compatAttachedVfxHooksReady = false;
            compatAttachedVfxFields.Clear();
            CompatApi.BindDefaultAttachedVfxVisualAssetFallback();
            compatAttachedVfxRelay.ResetSession();
            if (compatAttachedVfxReplayAction == null)
                compatAttachedVfxReplayAction = ReplayCompatAttachedVfxVisual;
            if (compatAttachedVfxForwardAction == null)
                compatAttachedVfxForwardAction = ForwardCompatAttachedVfxPacket;

            MethodInfo effect = AccessTools.Method(typeof(GameActor), "PlayEffectOnActor",
                new[] { typeof(GameObject), typeof(Vector3), typeof(bool), typeof(bool), typeof(bool) });
            if (effect == null)
                throw new MissingMemberException("GameActor.PlayEffectOnActor(GameObject,Vector3,bool,bool,bool)");
            // No __state parameter: PlayEffectOnActor is already patched by PastScene and PlayerItemPoof.
            harmony.Patch(effect,
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "CompatAttachedVfxPostfix"));
            compatAttachedVfxHooksReady = true;
        }

        private void ClearCompatAttachedVfx()
        {
            compatAttachedVfxRelay.ResetSession();
        }

        private void ClearCompatAttachedVfxSlot(int slot)
        {
            compatAttachedVfxRelay.ResetSlot(slot);
        }

        public static void CompatAttachedVfxPostfix(GameActor __instance, GameObject effect, Vector3 offset,
            bool attached, bool alreadyMiddleCenter, bool useHitbox, GameObject __result)
        {
            if (!attached || effect == null) return;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !compatAttachedVfxHooksReady || !plugin.sessionStarted) return;
            if (plugin.compatAttachedVfxRelay.IsReplaying) return;
            if (shadowActionDepth > 0 || shadowEffectDepth > 0 || IsShadowPlayer(__instance)) return;
            if (!plugin.hosting && !plugin.IsClient) return;
            if (plugin.IsClient && plugin.mySlot <= 0) return;

            GameManager gm = GameManager.Instance;
            if (gm == null || gm.PrimaryPlayer == null || !ReferenceEquals(gm.PrimaryPlayer, __instance)) return;

            // Fast-path exit: unregistered prefabs (99%+ vanilla effects) do zero allocations.
            string effectKey;
            ICompatAttachedVfxResolver resolver = plugin.compatAttachedVfxRelay.Resolver;
            if (resolver == null || !resolver.TryResolveEffectKey(effect, out effectKey)) return;

            PlayerController player = __instance as PlayerController;
            if (player == null) return;
            int sourceWireItemId = plugin.ResolveExternalAttachedVfxSourceWireId(player, effect);
            if (!CompatAttachedVfxWire.IsValidSourceWireItemId(sourceWireItemId)) return;

            byte flags = 0;
            if (alreadyMiddleCenter) flags |= CompatAttachedVfxWire.FlagAlreadyMiddleCenter;
            if (useHitbox) flags |= CompatAttachedVfxWire.FlagUseHitbox;
            float rotationZ = 0f;
            if (__result != null)
            {
                tk2dBaseSprite sprite = __result.GetComponent<tk2dBaseSprite>();
                if (sprite != null)
                {
                    if (sprite.FlipX) flags |= CompatAttachedVfxWire.FlagFlipX;
                    if (sprite.FlipY) flags |= CompatAttachedVfxWire.FlagFlipY;
                }
                rotationZ = __result.transform.localEulerAngles.z;
                if (rotationZ > 360f || rotationZ < -360f) rotationZ = rotationZ % 360f;
            }

            byte ownerSlot = plugin.IsClient ? (byte)plugin.mySlot : (byte)0;
            plugin.compatAttachedVfxRelay.TryCapture(ownerSlot, sourceWireItemId, effect,
                offset.x, offset.y, offset.z, rotationZ, flags, true);
        }

        private int ResolveExternalAttachedVfxSourceWireId(PlayerController player, GameObject effect)
        {
            CompatPickupWireMap map = pickupWireMap;
            if (map == null || player == null || effect == null) return -1;

            if (player.passiveItems != null)
            {
                for (int i = 0; i < player.passiveItems.Count; i++)
                {
                    PassiveItem item = player.passiveItems[i];
                    int wireId = MatchExternalItemEffect(map, item, effect);
                    if (wireId >= CompatPickupWireMap.FirstExternal) return wireId;
                }
            }
            if (player.activeItems != null)
            {
                for (int i = 0; i < player.activeItems.Count; i++)
                {
                    PlayerItem item = player.activeItems[i];
                    int wireId = MatchExternalItemEffect(map, item, effect);
                    if (wireId >= CompatPickupWireMap.FirstExternal) return wireId;
                }
            }
            return -1;
        }

        private static int MatchExternalItemEffect(CompatPickupWireMap map, PickupObject item, GameObject effect)
        {
            if (item == null || item.PickupObjectId <= 0) return -1;
            int wireId = map.ToWirePickupId(item.PickupObjectId);
            if (!CompatAttachedVfxWire.IsValidSourceWireItemId(wireId)) return -1;

            Type type = item.GetType();
            FieldInfo[] fields;
            if (!compatAttachedVfxFields.TryGetValue(type, out fields))
            {
                FieldInfo[] all = type.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                int count = 0;
                for (int i = 0; i < all.Length; i++)
                    if (all[i].FieldType == typeof(GameObject)) count++;
                fields = new FieldInfo[count];
                int at = 0;
                for (int i = 0; i < all.Length; i++)
                    if (all[i].FieldType == typeof(GameObject)) fields[at++] = all[i];
                compatAttachedVfxFields[type] = fields;
            }

            for (int i = 0; i < fields.Length; i++)
            {
                GameObject value = fields[i].GetValue(item) as GameObject;
                if (value != null && ReferenceEquals(value, effect)) return wireId;
            }
            return -1;
        }

        private void TickCompatAttachedVfx()
        {
            if (compatAttachedVfxRelay.QueuedCount == 0) return;
            if (!sessionStarted || sessionEpoch == 0 || wireSessionId == Guid.Empty
                || (IsClient && (mySlot <= 0 || !HasManualPeer)))
            {
                compatAttachedVfxRelay.ResetSession();
                return;
            }

            byte ownerSlot = IsClient ? (byte)mySlot : (byte)0;
            byte[] packet;
            int recordCount;
            if (!compatAttachedVfxRelay.TryBuildNextPacket(ownerSlot, ProtocolRevision, out packet, out recordCount))
                return;

            if (IsClient) TrySendWorldPacketToPeer(packet, manualPeer);
            else BroadcastWorldPacket(packet);
        }

        private void HandleCompatAttachedVfx(byte[] data)
        {
            if (!IsClient || mySlot > CompatAttachedVfxWire.MaxOwnerSlot
                || !AcceptCompatVisualOrigin(data[6], null)) return;
            compatAttachedVfxRelay.HandleDownlink(data, ProtocolRevision, (byte)mySlot, compatAttachedVfxReplayAction);
        }

        private void HandleCompatAttachedVfxUplink(byte[] data, Peer connection)
        {
            if (IsClient || !AcceptCompatVisualOrigin(data[6], connection)) return;
            uint previous = compatAttachedVfxForwardBinding;
            compatAttachedVfxForwardBinding = currentEnvelopeBinding;
            try
            {
                compatAttachedVfxRelay.HandleUplink(data, ProtocolRevision, (byte)connection.assignedSlot,
                    compatAttachedVfxReplayAction, compatAttachedVfxForwardAction);
            }
            finally { compatAttachedVfxForwardBinding = previous; }
        }

        private void ForwardCompatAttachedVfxPacket(byte[] data)
        {
            Peer sender = FindPeerBySlot(data[6]);
            if (sender != null) RelayCompatVisual(data, sender, compatAttachedVfxForwardBinding);
        }

        // Pure visual replay on the remote peer's ghost sprite. Never executes item callbacks.
        private void ReplayCompatAttachedVfxVisual(CompatAttachedVfxPlaybackRequest request)
        {
            GameObject prefab = request.Prefab as GameObject;
            if (prefab == null) return;

            GameObject ghost = null;
            int key = 0;
            foreach (KeyValuePair<int, Peer> entry in remotePlayers)
            {
                if (entry.Value.assignedSlot != request.OwnerSlot) continue;
                key = entry.Key;
                ghosts.TryGetValue(key, out ghost);
                break;
            }
            if (ghost == null) return;
            tk2dBaseSprite body = BodySpriteFor(key, ghost);
            if (body == null) return;

            GameObject spawned = SpawnManager.SpawnVFX(prefab, ignoresPools: true);
            if (spawned == null) return;

            Vector3 worldPos = body.WorldCenter.ToVector3ZUp()
                + new Vector3(request.OffsetX, request.OffsetY, request.OffsetZ);
            tk2dBaseSprite sprite = spawned.GetComponent<tk2dBaseSprite>();
            if (sprite != null && !request.AlreadyMiddleCenter)
                sprite.PlaceAtPositionByAnchor(worldPos, tk2dBaseSprite.Anchor.MiddleCenter);
            else
                spawned.transform.position = worldPos;

            spawned.transform.parent = ghost.transform;
            if (request.RotationZ != 0f)
                spawned.transform.localEulerAngles = new Vector3(0f, 0f, request.RotationZ);
            if (sprite != null)
            {
                sprite.FlipX = request.FlipX;
                sprite.FlipY = request.FlipY;
                sprite.HeightOffGround = 0.2f;
                body.AttachRenderer(sprite);
            }
            spawned.transform.localPosition = spawned.transform.localPosition.QuantizeFloor(0.0625f);
        }

        // CacheCensus walks the declared fields of this exact per-plugin box.
        internal sealed class ScarfMeshDisplayState
        {
            internal readonly Dictionary<int, ScarfMeshReplication.ScarfMeshView> scarfMeshViews = new Dictionary<int, ScarfMeshReplication.ScarfMeshView>();
            // 每槽位最后接受的 seq：重复/乱序的包不落盘（退会时随视图一起清）。
            internal readonly Dictionary<int, uint> scarfMeshSeen = new Dictionary<int, uint>();
            internal uint scarfMeshNextSeq;
            internal float scarfMeshAt;
            internal IdleBroadcastCadence scarfMeshBroadcast;
            internal readonly List<Vector3> scarfMeshPoints = new List<Vector3>(ScarfMeshWire.VertexCount);
            internal readonly float[] scarfMeshVertices = new float[ScarfMeshWire.VertexCount * 3];
            internal Material scarfMeshMaterial;
            internal long scarfMeshCaptured, scarfMeshAbsent, scarfMeshSent, scarfMeshSendFailed;
            internal long scarfMeshSendNotConnected, scarfMeshReceived, scarfMeshApplied, scarfMeshAbsentApplied;
            internal long scarfMeshRejected, scarfMeshDuplicate, scarfMeshOwnSlot;
            internal long scarfMeshMissingMaterial, scarfMeshLogLines;
        }

        private readonly ScarfMeshDisplayState scarfMeshDisplayState = new ScarfMeshDisplayState();

        internal struct ScarfMeshPort
        {
            private readonly EtgMultiplayerPlugin owner;
            internal ScarfMeshPort(EtgMultiplayerPlugin owner) { this.owner = owner; }
            internal const byte Revision = ProtocolRevision;
            internal const float Interval = ProjectileSnapshotInterval;
            internal ScarfMeshDisplayState State { get { return owner.scarfMeshDisplayState; } }
            internal bool SessionStarted { get { return owner.sessionStarted; } }
            internal bool Hosting { get { return owner.hosting; } }
            internal bool IsClient { get { return owner.IsClient; } }
            internal byte MySlot { get { return owner.mySlot; } }
            internal bool HasWireSession { get { return owner.wireSessionId != Guid.Empty && owner.sessionEpoch != 0; } }

            internal bool PresentationVisible(int slot)
            {
                RemotePresentation presentation;
                return owner.ghosts.ContainsKey(slot)
                    && owner.remotePresentations.TryGetValue(slot, out presentation) && presentation.visible;
            }

            internal SendResult SendToHost(byte[] data) { return owner.TrySendWorldPacketToPeer(data, owner.manualPeer); }
            internal bool Broadcast(byte[] data) { return owner.BroadcastWorldPacket(data); }
            internal void Log(string line) { owner.LogBoth(line); }
        }

        private void TickScarfMesh() { ScarfMeshReplication.TickScarfMesh(new ScarfMeshPort(this)); }
        private void HandleScarfMesh(byte[] data) { ScarfMeshReplication.HandleScarfMesh(new ScarfMeshPort(this), data); }
        private void HandleScarfMeshUplink(byte[] data, Peer connection)
        {
            if (!hosting || IsClient || connection == null) return;
            ScarfMeshReplication.HandleScarfMeshUplink(new ScarfMeshPort(this), data, connection.assignedSlot);
        }
        private void ApplyScarfVisibility(int slot, bool visible)
        {
            ScarfMeshReplication.ApplyScarfVisibility(scarfMeshDisplayState, slot, visible);
        }
        private void ReleaseScarfMesh(int slot) { ScarfMeshReplication.ReleaseScarfMesh(scarfMeshDisplayState, slot); }
        private void ReleaseAllScarfMesh() { ScarfMeshReplication.ReleaseAllScarfMesh(scarfMeshDisplayState); }
    }
}
