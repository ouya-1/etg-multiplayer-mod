using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class LocalBigShotgunVisual
        {
            internal PlayerShotOwnerLease Owner;
            internal tk2dSprite Sprite;
            internal Material Palette;
            internal BigShotgunFrame Frame;
            internal float SampleAt;
            internal bool Started;
        }

        private sealed class RemoteBigShotgunVisual
        {
            internal PlayerShotOwnerLease Owner;
            internal PlayerShotProductionTarget Origin;
            internal uint Sequence;
            internal int Floor;
            internal bool End;
            internal GameObject Root;
            internal tk2dSprite Sprite;
            internal Material Palette;
            internal string Enemy;
        }

        private sealed class BigShotgunVisualSend
        {
            internal PlayerShotOwnerLease Owner;
            internal Peer Origin;
            internal bool Local, End;
            internal uint Sequence;
            internal int Floor;
            internal byte[] Packet;
            internal readonly List<PlayerShotProductionTarget> Targets = new List<PlayerShotProductionTarget>();
        }

        private readonly Dictionary<Transform, LocalBigShotgunVisual> localBigShotgunVisuals =
            new Dictionary<Transform, LocalBigShotgunVisual>();
        private readonly Dictionary<ulong, RemoteBigShotgunVisual> remoteBigShotgunCopies =
            new Dictionary<ulong, RemoteBigShotgunVisual>();
        private readonly Dictionary<ulong, BigShotgunVisualSend> bigShotgunVisualSends =
            new Dictionary<ulong, BigShotgunVisualSend>();
        private readonly List<Transform> retiredLocalBigShotgunVisuals = new List<Transform>();
        private readonly List<ulong> retiredRemoteBigShotgunVisuals = new List<ulong>();
        private readonly List<ulong> retiredBigShotgunVisualSends = new List<ulong>();
        private uint nextBigShotgunVisualId;
        private long bigShotgunInvalidSpriteId;

        private void InstallBigShotgunPresentationHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(BigShotgunController), "CreateEmptySprite"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BigShotgunCreateSpritePostfix"));
        }

        public static void BigShotgunCreateSpritePostfix(Transform __result, AIActor target, Gun ___m_gun)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __result == null || plugin.localBigShotgunVisuals.ContainsKey(__result)) return;
            if (!plugin.sessionStarted || ___m_gun.CurrentOwner != GameManager.Instance.PrimaryPlayer
                || !plugin.PrepareLocalPlayerShotOwner()) return;
            tk2dSprite sprite = __result.GetComponentInChildren<tk2dSprite>(true);
            if (++plugin.nextBigShotgunVisualId == 0) ++plugin.nextBigShotgunVisualId;
            plugin.localBigShotgunVisuals.Add(__result, new LocalBigShotgunVisual {
                Owner = plugin.localPlayerShotOwner, Sprite = sprite,
                Palette = target.optionalPalette != null ? sprite.renderer.sharedMaterial : null,
                Frame = new BigShotgunFrame {
                    Slot = (byte)plugin.localPlayerShotOwner.slot, Id = plugin.nextBigShotgunVisualId,
                    Floor = plugin.localPlayerShotOwner.floor, Enemy = new Guid(target.EnemyGuid)
                }
            });
        }

        private void TickBigShotgunPresentation()
        {
            bool localOwnerReady = (localBigShotgunVisuals.Count != 0 || bigShotgunVisualSends.Count != 0)
                && PrepareLocalPlayerShotOwner();
            retiredLocalBigShotgunVisuals.Clear();
            foreach (KeyValuePair<Transform, LocalBigShotgunVisual> pair in localBigShotgunVisuals)
            {
                Transform copy = pair.Key;
                LocalBigShotgunVisual local = pair.Value;
                bool ownerCurrent = localOwnerReady && ReferenceEquals(local.Owner, localPlayerShotOwner);
                if (copy == null || !ownerCurrent)
                {
                    if (ownerCurrent && local.Started)
                    {
                        local.Frame.End = true;
                        local.Frame.Sequence++;
                        QueueBigShotgunVisual(local.Frame, local.Owner, true, null);
                    }
                    if (copy != null) UnityEngine.Object.Destroy(copy.gameObject);
                    if (local.Palette != null) UnityEngine.Object.Destroy(local.Palette);
                    retiredLocalBigShotgunVisuals.Add(pair.Key);
                    continue;
                }
                if (!copy.gameObject.activeInHierarchy || Time.unscaledTime < local.SampleAt) continue;
                if (local.Sprite == null || local.Sprite.transform == null) continue;
                Vector3 position = copy.position, scale = copy.lossyScale, offset = local.Sprite.transform.localPosition;
                local.Frame.X = position.x; local.Frame.Y = position.y; local.Frame.Z = position.z;
                local.Frame.Rotation = copy.eulerAngles.z;
                local.Frame.ScaleX = scale.x; local.Frame.ScaleY = scale.y; local.Frame.ScaleZ = scale.z;
                local.Frame.OffsetX = offset.x; local.Frame.OffsetY = offset.y; local.Frame.OffsetZ = offset.z;
                local.Frame.SpriteId = local.Sprite.spriteId;
                local.Frame.Height = local.Sprite.HeightOffGround;
                local.Frame.Layer = local.Sprite.gameObject.layer;
                local.Frame.Sequence++;
                QueueBigShotgunVisual(local.Frame, local.Owner, true, null);
                local.Started = true;
                local.SampleAt = Time.unscaledTime + 0.05f;
            }
            foreach (Transform copy in retiredLocalBigShotgunVisuals) localBigShotgunVisuals.Remove(copy);
            retiredLocalBigShotgunVisuals.Clear();
            retiredRemoteBigShotgunVisuals.Clear();
            foreach (KeyValuePair<ulong, RemoteBigShotgunVisual> pair in remoteBigShotgunCopies)
                if (!PlayerShotOwnerCurrent(pair.Value.Owner))
                {
                    DestroyBigShotgunVisual(pair.Value);
                    retiredRemoteBigShotgunVisuals.Add(pair.Key);
                }
            foreach (ulong key in retiredRemoteBigShotgunVisuals) remoteBigShotgunCopies.Remove(key);
            retiredRemoteBigShotgunVisuals.Clear();
            retiredBigShotgunVisualSends.Clear();
            foreach (KeyValuePair<ulong, BigShotgunVisualSend> pair in bigShotgunVisualSends)
            {
                BigShotgunVisualSend pending = pair.Value;
                if (pending.Local ? !localOwnerReady || !ReferenceEquals(pending.Owner, localPlayerShotOwner)
                    : !PlayerShotOwnerCurrent(pending.Owner))
                {
                    retiredBigShotgunVisualSends.Add(pair.Key);
                    continue;
                }
                bool complete = true;
                pending.Targets.RemoveAll(target => !PlayerShotTargetIdentityCurrent(target));
                if (!pending.End && pending.Floor != (IsClient ? myFloor : hostFloorCounter))
                {
                    retiredBigShotgunVisualSends.Add(pair.Key);
                    continue;
                }
                if (pending.Local)
                {
                    foreach (Peer peer in peers.Values)
                    {
                        if (IsClient ? !peer.handle.Equals(manualPeer) : peer.assignedSlot <= 0) continue;
                        if (pending.Targets.Exists(target => ReferenceEquals(target.peer, peer))) continue;
                        PlayerShotProductionTarget recipient = CapturePlayerShotTarget(peer);
                        if (PlayerShotTargetIdentityCurrent(recipient)) pending.Targets.Add(recipient);
                    }
                }
                else if (pending.Origin != null)
                {
                    foreach (Peer peer in peers.Values)
                    {
                        if (ReferenceEquals(peer, pending.Origin) || peer.assignedSlot <= 0) continue;
                        if (pending.Targets.Exists(target => ReferenceEquals(target.peer, peer))) continue;
                        PlayerShotProductionTarget recipient = CapturePlayerShotTarget(peer);
                        if (PlayerShotTargetIdentityCurrent(recipient)) pending.Targets.Add(recipient);
                    }
                }
                foreach (PlayerShotProductionTarget target in pending.Targets)
                {
                    if (!PlayerShotTargetIdentityCurrent(target) || target.sentVersion == pending.Sequence) continue;
                    SendResult result = TrySendTo(pending.Packet, target.handle);
                    if (result == SendResult.Sent || result == SendResult.BufferConsumed) target.sentVersion = pending.Sequence;
                    else complete = false;
                }
                if ((pending.End || pending.Targets.Count == 0) && complete) retiredBigShotgunVisualSends.Add(pair.Key);
            }
            foreach (ulong key in retiredBigShotgunVisualSends) bigShotgunVisualSends.Remove(key);
            retiredBigShotgunVisualSends.Clear();
        }

        private void QueueBigShotgunVisual(BigShotgunFrame frame, PlayerShotOwnerLease owner,
            bool local, Peer origin)
        {
            ulong key = PlayerShotKey(frame.Slot, frame.Id);
            BigShotgunVisualSend pending;
            if (!bigShotgunVisualSends.TryGetValue(key, out pending) || !ReferenceEquals(pending.Owner, owner))
            {
                pending = new BigShotgunVisualSend { Owner = owner, Local = local, Origin = origin };
                bigShotgunVisualSends[key] = pending;
            }
            pending.End = frame.End;
            pending.Sequence = frame.Sequence;
            pending.Floor = frame.Floor;
            pending.Targets.RemoveAll(target => !PlayerShotTargetIdentityCurrent(target));
            pending.Packet = EnvelopeCodec.Write(BigShotgunWire.Build(frame, ProtocolRevision), WireProtocol.ScopeFloor,
                (ushort)owner.floor, owner.epoch, owner.session, owner.binding);
        }

        private void HandleBigShotgunVisual(byte[] packet)
        {
            BigShotgunFrame frame = BigShotgunWire.ReadValidated(packet);
            if (frame == null) return;
            PlayerShotOwnerLease lease;
            Peer originPeer;
            if (!peers.TryGetValue(manualPeer, out originPeer)) return;
            PlayerShotProductionTarget origin = CapturePlayerShotTarget(originPeer);
            if (TryPlayerShotOwner(frame.Slot, frame.Floor, currentEnvelopeBinding, out lease)
                && PlayerShotTargetIdentityCurrent(origin))
                ApplyBigShotgunVisual(frame, lease, origin);
        }

        private void RelayBigShotgunVisual(byte[] packet, PeerHandle source)
        {
            BigShotgunFrame frame = BigShotgunWire.ReadValidated(packet);
            if (frame == null) return;
            Peer origin;
            if (!peers.TryGetValue(source, out origin) || frame.Slot != origin.assignedSlot) return;
            PlayerShotOwnerLease lease;
            PlayerShotProductionTarget originTarget = CapturePlayerShotTarget(origin);
            if (!TryPlayerShotOwner(frame.Slot, frame.Floor, currentEnvelopeBinding, out lease)
                || !PlayerShotTargetIdentityCurrent(originTarget)
                || !ApplyBigShotgunVisual(frame, lease, originTarget)) return;
            QueueBigShotgunVisual(frame, lease, false, origin);
        }

        private bool ApplyBigShotgunVisual(BigShotgunFrame frame, PlayerShotOwnerLease lease,
            PlayerShotProductionTarget origin)
        {
            ulong key = PlayerShotKey(frame.Slot, frame.Id);
            RemoteBigShotgunVisual remote;
            if (remoteBigShotgunCopies.TryGetValue(key, out remote)
                && (!ReferenceEquals(remote.Owner, lease) || !ReferenceEquals(remote.Origin.peer, origin.peer)
                    || remote.Floor != frame.Floor))
            {
                DestroyBigShotgunVisual(remote);
                remoteBigShotgunCopies.Remove(key);
                remote = null;
                BigShotgunVisualSend pending;
                if (bigShotgunVisualSends.TryGetValue(key, out pending) && ReferenceEquals(pending.Owner, lease))
                    bigShotgunVisualSends.Remove(key);
            }
            if (remote != null && (remote.End || unchecked((int)(frame.Sequence - remote.Sequence)) <= 0)) return false;
            if (remote == null)
            {
                remote = new RemoteBigShotgunVisual { Owner = lease, Origin = origin, Enemy = frame.Enemy.ToString("N") };
                remoteBigShotgunCopies.Add(key, remote);
            }
            if (frame.End)
            {
                remote.Sequence = frame.Sequence;
                remote.Floor = frame.Floor;
                remote.End = true;
                DestroyBigShotgunVisual(remote);
                return true;
            }
            if (remote.Root == null)
            {
                AIActor template = EnemyDatabase.GetOrLoadByGuid(remote.Enemy);
                tk2dSpriteCollectionData collection = template == null || template.sprite == null ? null : template.sprite.Collection;
                if (collection == null)
                {
                    remoteBigShotgunCopies.Remove(key);
                    return false;
                }
                if (collection.spriteDefinitions == null || frame.SpriteId < 0
                    || frame.SpriteId >= collection.spriteDefinitions.Length)
                {
                    ++bigShotgunInvalidSpriteId;
                    remoteBigShotgunCopies.Remove(key);
                    return false;
                }
                remote.Root = new GameObject("EtgmBigShotgun_" + frame.Slot + "_" + frame.Id);
                GameObject image = new GameObject("suck image");
                image.transform.parent = remote.Root.transform;
                remote.Sprite = image.AddComponent<tk2dSprite>();
                remote.Sprite.automaticallyManagesDepth = false;
                remote.Sprite.SetSprite(collection, frame.SpriteId);
                if (template.optionalPalette != null)
                {
                    remote.Palette = remote.Sprite.renderer.material;
                    remote.Palette.SetTexture("_PaletteTex", template.optionalPalette);
                }
            }
            else
            {
                tk2dSpriteCollectionData collection = remote.Sprite == null ? null : remote.Sprite.Collection;
                if (collection == null || collection.spriteDefinitions == null
                    || frame.SpriteId < 0 || frame.SpriteId >= collection.spriteDefinitions.Length)
                {
                    ++bigShotgunInvalidSpriteId;
                    return false;
                }
            }
            remote.Sequence = frame.Sequence;
            remote.Floor = frame.Floor;
            if (remote.Sprite.spriteId != frame.SpriteId)
            {
                remote.Sprite.SetSprite(frame.SpriteId);
                if (remote.Palette != null) remote.Sprite.renderer.sharedMaterial = remote.Palette;
            }
            remote.Root.transform.position = new Vector3(frame.X, frame.Y, frame.Z);
            remote.Root.transform.rotation = Quaternion.Euler(0f, 0f, frame.Rotation);
            remote.Root.transform.localScale = new Vector3(frame.ScaleX, frame.ScaleY, frame.ScaleZ);
            remote.Sprite.transform.localPosition = new Vector3(frame.OffsetX, frame.OffsetY, frame.OffsetZ);
            remote.Sprite.HeightOffGround = frame.Height;
            remote.Sprite.gameObject.layer = frame.Layer;
            return true;
        }

        private static void DestroyBigShotgunVisual(RemoteBigShotgunVisual remote)
        {
            if (remote.Root != null) UnityEngine.Object.Destroy(remote.Root);
            if (remote.Palette != null) UnityEngine.Object.Destroy(remote.Palette);
            remote.Root = null;
            remote.Sprite = null;
            remote.Palette = null;
        }

        private void ClearBigShotgunPresentation()
        {
            foreach (KeyValuePair<Transform, LocalBigShotgunVisual> pair in localBigShotgunVisuals)
            {
                if (pair.Key != null) UnityEngine.Object.Destroy(pair.Key.gameObject);
                if (pair.Value.Palette != null) UnityEngine.Object.Destroy(pair.Value.Palette);
            }
            localBigShotgunVisuals.Clear();
            foreach (RemoteBigShotgunVisual remote in remoteBigShotgunCopies.Values) DestroyBigShotgunVisual(remote);
            remoteBigShotgunCopies.Clear();
            bigShotgunVisualSends.Clear();
            retiredLocalBigShotgunVisuals.Clear();
            retiredRemoteBigShotgunVisuals.Clear();
            retiredBigShotgunVisualSends.Clear();
        }
    }
}
