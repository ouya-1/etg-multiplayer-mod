using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // Keep the per-replica fields and the cache census's gunChildTail type identity.
        private readonly Dictionary<int, RemoteGunChildFlow.RemoteGunChildPresentation> remoteGunChildPresentations =
            new Dictionary<int, RemoteGunChildFlow.RemoteGunChildPresentation>();

        private sealed class GunChildPresentationTailState
        {
            internal readonly List<int> scratchGunChildSlots = new List<int>();
            internal long remoteGunChildFires;
            internal long remoteGunChildReloads;
            internal long remoteGunChildEmits;
        }
        private readonly GunChildPresentationTailState gunChildTail = new GunChildPresentationTailState();

        private long remoteGunChildAttached;
        private long remoteGunChildRetired;
        private long remoteGunChildIneligible;
        private long remoteGunChildFailures;
        private long remoteGunChildTicks;

        internal struct GunChildPort
        {
            private readonly EtgMultiplayerPlugin owner;
            internal GunChildPort(EtgMultiplayerPlugin owner) { this.owner = owner; }

            internal const byte PhaseThrownOut = EtgMultiplayerPlugin.PhaseThrownOut;
            internal const byte PhaseReload = EtgMultiplayerPlugin.PhaseReload;
            internal const byte FlagFireCaptured = EtgMultiplayerPlugin.FlagFireCaptured;
            internal const byte FlagFinalPool = EtgMultiplayerPlugin.FlagFinalPool;
            internal const byte FlagCriticalPool = EtgMultiplayerPlugin.FlagCriticalPool;
            internal const byte FlagShotCountMask = EtgMultiplayerPlugin.FlagShotCountMask;
            internal const int GunVfxEventsPerSample = EtgMultiplayerPlugin.GunVfxEventsPerSample;

            internal bool SessionStarted { get { return owner.sessionStarted; } }
            internal bool Verbose { get { return owner.verboseLogs; } }
            internal Dictionary<int, RemoteGunVisual> Visuals { get { return owner.weaponsState.remoteGunVisuals; } }
            internal Dictionary<int, RemoteGunChildFlow.RemoteGunChildPresentation> Records
            { get { return owner.remoteGunChildPresentations; } }
            internal List<int> ScratchSlots { get { return owner.gunChildTail.scratchGunChildSlots; } }
            internal Peer Owner(int slot) { return owner.WeaponOwnerForSlot(slot); }
            internal Gun Template(Peer peer) { return owner.GunTemplateFor(peer); }
            internal void Log(string line) { owner.LogBoth(line); }
            internal void LogFailure(string where, Exception error) { owner.LogGunVfxFailure(where, error); }
            internal void Attached() { owner.remoteGunChildAttached++; }
            internal void Retired() { owner.remoteGunChildRetired++; }
            internal void Ineligible() { owner.remoteGunChildIneligible++; }
            internal void Failed() { owner.remoteGunChildFailures++; }
            internal void Ticked() { owner.remoteGunChildTicks++; }
            internal void Fired() { owner.gunChildTail.remoteGunChildFires++; }
            internal void Reloaded() { owner.gunChildTail.remoteGunChildReloads++; }
            internal void Emitted(int count) { owner.gunChildTail.remoteGunChildEmits += count; }
        }

        private void TickRemoteGunChildPresentation(int slot)
        { RemoteGunChildFlow.TickRemoteGunChildPresentation(new GunChildPort(this), slot); }

        private void RetireRemoteGunChildPresentation(int slot)
        { RemoteGunChildFlow.RetireRemoteGunChildPresentation(new GunChildPort(this), slot); }

        private void RetireAllRemoteGunChildPresentations(string reason)
        { RemoteGunChildFlow.RetireAllRemoteGunChildPresentations(new GunChildPort(this), reason); }

        private string DescribeRemoteGunChild(int slot)
        { return RemoteGunChildFlow.DescribeRemoteGunChild(new GunChildPort(this), slot); }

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
            internal float LastReceivedAt;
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
            // Routes can be shared, but each visual owns its own delivery receipts.
            internal readonly List<PlayerShotProductionEntry.Delivery> Targets = new List<PlayerShotProductionEntry.Delivery>();

            internal void AddTarget(PlayerShotProductionTarget recipient)
            {
                Targets.Add(new PlayerShotProductionEntry.Delivery { destination = recipient, slot = recipient.slot });
            }
        }

        private readonly Dictionary<Transform, LocalBigShotgunVisual> localBigShotgunVisuals =
            new Dictionary<Transform, LocalBigShotgunVisual>();
        private readonly Dictionary<ulong, RemoteBigShotgunVisual> remoteBigShotgunCopies =
            new Dictionary<ulong, RemoteBigShotgunVisual>();
        private const float BigShotgunSilenceSeconds = 0.75f;
        private const int BigShotgunTombstoneLimit = 512;
        private readonly Dictionary<ulong, PlayerShotOwnerLease> bigShotgunTombstones =
            new Dictionary<ulong, PlayerShotOwnerLease>();
        private readonly Queue<KeyValuePair<ulong, PlayerShotOwnerLease>> bigShotgunTombstoneOrder =
            new Queue<KeyValuePair<ulong, PlayerShotOwnerLease>>();
        private readonly Dictionary<ulong, BigShotgunVisualSend> bigShotgunVisualSends =
            new Dictionary<ulong, BigShotgunVisualSend>();
        private readonly List<ulong> bigShotgunSendKeys = new List<ulong>();
        private bool bigShotgunSending;
        private readonly List<Transform> retiredLocalBigShotgunVisuals = new List<Transform>();
        private readonly List<ulong> retiredRemoteBigShotgunVisuals = new List<ulong>();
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
            if (bigShotgunSending) return;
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
            ExpireRemoteBigShotgunCopies(Time.unscaledTime);
            FlushBigShotgunVisualSends(localOwnerReady);
        }

        private void ExpireRemoteBigShotgunCopies(float now)
        {
            foreach (KeyValuePair<ulong, RemoteBigShotgunVisual> pair in remoteBigShotgunCopies)
                if (!PlayerShotOwnerCurrent(pair.Value.Owner)
                    || now - pair.Value.LastReceivedAt > BigShotgunSilenceSeconds)
                    retiredRemoteBigShotgunVisuals.Add(pair.Key);
            foreach (ulong key in retiredRemoteBigShotgunVisuals)
            {
                RemoteBigShotgunVisual remote = remoteBigShotgunCopies[key];
                RetireBigShotgunCopy(key, remote, remote.Owner);
            }
            retiredRemoteBigShotgunVisuals.Clear();
        }

        private void RetireBigShotgunCopy(ulong key, RemoteBigShotgunVisual remote, PlayerShotOwnerLease owner,
            bool rememberEnd = true)
        {
            if (remote != null)
            {
                DestroyBigShotgunVisual(remote);
                remoteBigShotgunCopies.Remove(key);
            }
            // A relay must not keep retrying the last live pose after its copy expired.
            BigShotgunVisualSend pending;
            if (bigShotgunVisualSends.TryGetValue(key, out pending) && !pending.Local
                && ReferenceEquals(pending.Owner, owner)) bigShotgunVisualSends.Remove(key);
            if (!rememberEnd) return;

            // End-before-birth and silence both retire the id for this owner lease only.
            if (bigShotgunTombstoneOrder.Count == BigShotgunTombstoneLimit)
            {
                var oldest = bigShotgunTombstoneOrder.Dequeue();
                PlayerShotOwnerLease current;
                if (bigShotgunTombstones.TryGetValue(oldest.Key, out current) && ReferenceEquals(current, oldest.Value))
                    bigShotgunTombstones.Remove(oldest.Key);
            }
            bigShotgunTombstones[key] = owner;
            bigShotgunTombstoneOrder.Enqueue(new KeyValuePair<ulong, PlayerShotOwnerLease>(key, owner));
        }

        private void FlushBigShotgunVisualSends(bool localOwnerReady)
        {
            if (bigShotgunSending || bigShotgunVisualSends.Count == 0) return;
            bigShotgunSending = true;
            try
            {
                // Transport may queue another key, replace a send, or clear the entire session.
                foreach (ulong key in bigShotgunVisualSends.Keys) bigShotgunSendKeys.Add(key);
                foreach (ulong key in bigShotgunSendKeys)
                {
                    BigShotgunVisualSend pending;
                    if (!bigShotgunVisualSends.TryGetValue(key, out pending)) continue;
                    if ((pending.Local ? !localOwnerReady || !ReferenceEquals(pending.Owner, localPlayerShotOwner)
                        : !PlayerShotOwnerCurrent(pending.Owner))
                        || (!pending.End && pending.Floor != (IsClient ? myFloor : hostFloorCounter)))
                    {
                        bigShotgunVisualSends.Remove(key);
                        continue;
                    }
                    DispatchBigShotgunVisual(key, pending);
                }
            }
            finally
            {
                bigShotgunSendKeys.Clear();
                bigShotgunSending = false;
            }
        }

        private bool BigShotgunSendCurrent(ulong key, BigShotgunVisualSend pending, byte[] packet, uint sequence)
        {
            BigShotgunVisualSend current;
            return bigShotgunVisualSends.TryGetValue(key, out current) && ReferenceEquals(current, pending)
                && ReferenceEquals(current.Packet, packet) && current.Sequence == sequence
                && (current.Local ? ReferenceEquals(current.Owner, localPlayerShotOwner) : PlayerShotOwnerCurrent(current.Owner));
        }

        private void DispatchBigShotgunVisual(ulong key, BigShotgunVisualSend pending)
        {
            // Only this pre-dispatch phase changes target membership. Reentrant queueing
            // replaces the payload, not the list beneath an outstanding send.
            pending.Targets.RemoveAll(target => !PlayerShotTargetIdentityCurrent(target.destination));
            if (pending.Local || pending.Origin != null)
            {
                foreach (Peer peer in peers.Values)
                {
                    if (pending.Local && IsClient)
                    {
                        if (!peer.handle.Equals(manualPeer)) continue;
                    }
                    else if (peer.assignedSlot <= 0 || ReferenceEquals(peer, pending.Origin)) continue;
                    if (pending.Targets.Exists(target => ReferenceEquals(target.peer, peer))) continue;
                    PlayerShotProductionTarget recipient = CapturePlayerShotTarget(peer);
                    if (PlayerShotTargetIdentityCurrent(recipient)) pending.AddTarget(recipient);
                }
            }

            byte[] packet = pending.Packet;
            uint sequence = pending.Sequence;
            bool ending = pending.End;
            for (int i = 0; i < pending.Targets.Count; i++)
            {
                var delivery = pending.Targets[i];
                var destination = delivery.destination;
                if (delivery.sentVersion == sequence || !PlayerShotTargetIdentityCurrent(destination)) continue;
                SendResult result = TrySendTo(packet, destination.handle);
                if (!BigShotgunSendCurrent(key, pending, packet, sequence)) return;
                if (i >= pending.Targets.Count || !ReferenceEquals(pending.Targets[i].destination, destination)) return;
                if ((result == SendResult.Sent || result == SendResult.BufferConsumed)
                    && PlayerShotTargetIdentityCurrent(destination))
                {
                    delivery.sentVersion = sequence;
                    pending.Targets[i] = delivery;
                }
            }
            if (!ending && pending.Targets.Count != 0) return;
            // A later callback may also have invalidated an earlier destination.
            foreach (var delivery in pending.Targets)
                if (delivery.sentVersion != sequence || !PlayerShotTargetIdentityCurrent(delivery.destination)) return;
            if (BigShotgunSendCurrent(key, pending, packet, sequence)) bigShotgunVisualSends.Remove(key);
        }

        private void QueueBigShotgunVisual(BigShotgunFrame frame, PlayerShotOwnerLease owner,
            bool local, Peer origin)
        {
            byte[] packet = EnvelopeCodec.Write(BigShotgunWire.Build(frame, ProtocolRevision), WireProtocol.ScopeFloor,
                (ushort)owner.floor, owner.epoch, owner.session, owner.binding);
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
            pending.Packet = packet;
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
            PlayerShotOwnerLease ended;
            if (bigShotgunTombstones.TryGetValue(key, out ended) && ReferenceEquals(ended, lease)) return false;
            float now = Time.unscaledTime;
            RemoteBigShotgunVisual remote;
            if (remoteBigShotgunCopies.TryGetValue(key, out remote))
            {
                if (!ReferenceEquals(remote.Owner, lease) || !ReferenceEquals(remote.Origin.peer, origin.peer)
                    || remote.Floor != frame.Floor)
                {
                    // A replacement route is not a terminal packet for the incoming lease.
                    RetireBigShotgunCopy(key, remote, remote.Owner, false);
                    remote = null;
                }
                else if (now - remote.LastReceivedAt > BigShotgunSilenceSeconds)
                {
                    // Receive can run before the expiry tick. Do not refresh a silent copy.
                    RetireBigShotgunCopy(key, remote, lease);
                    return false;
                }
                else if (unchecked((int)(frame.Sequence - remote.Sequence)) <= 0) return false;
            }
            if (frame.End)
            {
                RetireBigShotgunCopy(key, remote, lease);
                return true;
            }
            if (remote == null)
            {
                remote = new RemoteBigShotgunVisual { Owner = lease, Origin = origin, Enemy = frame.Enemy.ToString("N") };
                remoteBigShotgunCopies.Add(key, remote);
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
            remote.LastReceivedAt = now;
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
            bigShotgunTombstones.Clear();
            bigShotgunTombstoneOrder.Clear();
            bigShotgunVisualSends.Clear();
            retiredLocalBigShotgunVisuals.Clear();
            retiredRemoteBigShotgunVisuals.Clear();
        }
    }
}
