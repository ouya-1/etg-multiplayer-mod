using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte MsgPlayerRageFaceState = PlayerRageFaceWire.StateMessage;
        private const byte MsgPlayerRageFaceEvent = PlayerRageFaceWire.EventMessage;
        private static readonly FieldInfo rageFaceRootField = AccessTools.Field(typeof(RagePassiveItem), "instanceVFX");
        private static readonly FieldInfo rageFaceOwnerField = AccessTools.Field(typeof(RagePassiveItem), "m_player");

        internal sealed class RageFaceSource
        {
            internal EtgMultiplayerPlugin Plugin;
            internal PlayerController Owner;
            internal tk2dSpriteAnimator Animator;
            internal PlayerRageFacePoolReference Reference;
            internal uint Instance;
            internal bool Ended, Sent;
            internal byte Flags;
            internal ushort Clip;
            internal float NextSample;
        }

        private const float PlayerRageFaceLeaseSeconds = 0.75f;
        private const int RageFaceHistoryLimit = 64;

        private struct RageFaceWatermark
        {
            internal uint Sequence, EventSequence;
            internal bool HasEvent;
        }

        private sealed class RageFaceCursor
        {
            internal uint Binding, Retired;
            internal bool HasRetired;
            internal readonly Dictionary<uint, RageFaceWatermark> Latest = new Dictionary<uint, RageFaceWatermark>();
        }

        private sealed class RageFaceView
        {
            internal uint Binding;
            internal float At;
            internal PlayerRageFaceWire.Frame Frame;
            internal readonly PlayerRageFaceVisual Visual = new PlayerRageFaceVisual();
        }

        private sealed class RageFaceSendTarget
        {
            internal Peer Peer;
            internal int Slot;
            internal uint Binding;
            internal PeerHandle Handle;
            internal bool Accepted;
        }

        private sealed class RageFacePendingSend
        {
            internal byte[] Packet;
            internal byte SourceSlot;
            internal bool Wrapped;
            internal float NextAttempt;
            internal readonly List<RageFaceSendTarget> Targets = new List<RageFaceSendTarget>();
        }

        private readonly Dictionary<tk2dSpriteAnimator, RageFaceSource> rageFaceSources = new Dictionary<tk2dSpriteAnimator, RageFaceSource>();
        private readonly Dictionary<ulong, RageFaceView> rageFaceViews = new Dictionary<ulong, RageFaceView>();
        private sealed class PlayerRageFaceDisplayState
        {
            internal readonly List<RageFaceSource> rageFaceSourcesScratch = new List<RageFaceSource>();
            internal readonly List<ulong> rageFaceViewsScratch = new List<ulong>();
            internal uint rageFaceInstance, rageFaceSequence;
        }

        private readonly PlayerRageFaceDisplayState playerRageFaceDisplayState = new PlayerRageFaceDisplayState();
        private readonly List<RageFacePendingSend> rageFaceSends = new List<RageFacePendingSend>();
        private readonly List<PeerHandle> rageFaceBlockedPeers = new List<PeerHandle>();
        private readonly RageFaceCursor[] rageFaceCursors = new RageFaceCursor[MaxPeers + 1];
        private tk2dSprite rageFaceTemplate;

        private void InstallPlayerRageFaceHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(RagePassiveItem), "HandleRage"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PlayerRageFaceCoroutinePostfix"));
            harmony.Patch(AccessTools.Method(typeof(RagePassiveItem), "HandleReceivedDamage"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PlayerRageFaceDamagePostfix"));
            harmony.Patch(AccessTools.Method(typeof(tk2dSpriteAnimator), "LateUpdate"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PlayerRageFaceAnimatorPostfix"));
        }

        public static void PlayerRageFaceCoroutinePostfix(RagePassiveItem __instance, ref IEnumerator __result)
        { __result = ObservePlayerRageFace(__instance, __result); }

        private static IEnumerator ObservePlayerRageFace(RagePassiveItem item, IEnumerator native)
        {
            while (native.MoveNext())
            {
                PlayerRageFaceDamagePostfix(item);
                yield return native.Current;
            }
        }

        public static void PlayerRageFaceDamagePostfix(RagePassiveItem __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || GameManager.Instance.IsLoadingLevel
                || __instance.PickupObjectId != PlayerRageFaceWire.ItemId) return;
            PlayerController owner = (PlayerController)rageFaceOwnerField.GetValue(__instance);
            GameObject root = (GameObject)rageFaceRootField.GetValue(__instance);
            if (owner != GameManager.Instance.PrimaryPlayer || root == null) return;
            tk2dSpriteAnimator animator = root.GetComponent<tk2dSpriteAnimator>();
            if (plugin.rageFaceSources.ContainsKey(animator)) return;
            PlayerRageFacePoolReference reference = root.GetComponent<PlayerRageFacePoolReference>();
            if (reference == null) reference = root.AddComponent<PlayerRageFacePoolReference>();
            var source = new RageFaceSource { Plugin = plugin, Owner = owner, Animator = animator,
                Reference = reference, Instance = ++plugin.playerRageFaceDisplayState.rageFaceInstance };
            reference.Source = source;
            plugin.rageFaceSources.Add(animator, source);
        }

        public static void PlayerRageFaceAnimatorPostfix(tk2dSpriteAnimator __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            RageFaceSource source;
            if (plugin != null && plugin.rageFaceSources.TryGetValue(__instance, out source)) plugin.SamplePlayerRageFace(source);
        }

        internal void SamplePlayerRageFace(RageFaceSource source)
        {
            if (!sessionStarted || !LocalVitalsReady()) return;
            PlayerRageFaceWire.Frame frame = CapturePlayerRageFace(source);
            bool lifecycle = !source.Sent || frame.Flags != source.Flags || frame.Clip != source.Clip;
            if (!lifecycle && Time.unscaledTime < source.NextSample) return;
            frame.Slot = IsClient ? mySlot : (byte)0;
            frame.Sequence = ++playerRageFaceDisplayState.rageFaceSequence; frame.SourceTick = unchecked((uint)Environment.TickCount);
            byte[] packet = PlayerRageFaceWire.Encode(frame, ProtocolRevision, lifecycle);
            if (lifecycle) QueuePlayerRageFaceEvent(packet, null);
            else if (IsClient) SendWorldPacket(packet, manualPeer); else BroadcastWorldPacket(packet);
            source.Sent = true; source.Flags = frame.Flags; source.Clip = frame.Clip;
            source.NextSample = Time.unscaledTime + ProjectileSnapshotInterval;
            if ((frame.Flags & PlayerRageFaceWire.Alive) == 0) rageFaceSources.Remove(source.Animator);
        }

        private void QueuePlayerRageFaceEvent(byte[] packet, Peer origin)
        {
            var pending = new RageFacePendingSend { Packet = packet, SourceSlot = packet[5] };
            if (origin != null)
            {
                pending.Packet = WrapPoseForOrigin(packet, (ushort)hostFloorCounter, origin.originBinding);
                pending.Wrapped = true;
                foreach (Peer peer in peers.Values)
                    if (peer != origin && peer.assignedSlot > 0)
                        pending.Targets.Add(new RageFaceSendTarget { Peer = peer, Slot = peer.assignedSlot,
                            Binding = peer.originBinding, Handle = peer.handle });
            }
            else if (IsClient)
                pending.Targets.Add(new RageFaceSendTarget { Handle = manualPeer });
            else
                foreach (Peer peer in peers.Values)
                    if (peer.assignedSlot > 0)
                        pending.Targets.Add(new RageFaceSendTarget { Peer = peer, Slot = peer.assignedSlot,
                            Binding = peer.originBinding, Handle = peer.handle });
            if (pending.Targets.Count != 0) rageFaceSends.Add(pending);
        }

        private void TickPlayerRageFaceSends()
        {
            rageFaceBlockedPeers.Clear();
            for (int index = 0; index < rageFaceSends.Count;)
            {
                RageFacePendingSend pending = rageFaceSends[index];
                if (Time.unscaledTime < pending.NextAttempt)
                {
                    foreach (RageFaceSendTarget target in pending.Targets)
                        if (!target.Accepted && !rageFaceBlockedPeers.Contains(target.Handle)) rageFaceBlockedPeers.Add(target.Handle);
                    index++;
                    continue;
                }
                bool complete = true;
                foreach (RageFaceSendTarget target in pending.Targets)
                {
                    if (target.Accepted) continue;
                    if (rageFaceBlockedPeers.Contains(target.Handle)) { complete = false; continue; }
                    if (target.Peer != null)
                    {
                        Peer current;
                        if (!peers.TryGetValue(target.Handle, out current) || current != target.Peer
                            || current.assignedSlot != target.Slot || current.originBinding != target.Binding)
                        { target.Accepted = true; continue; }
                    }
                    SendResult result = pending.Wrapped ? TrySendTo(pending.Packet, target.Handle)
                        : TrySendWorldPacketToPeer(pending.Packet, target.Handle);
                    if (result == SendResult.Sent || result == SendResult.BufferConsumed) target.Accepted = true;
                    else
                    {
                        rageFaceBlockedPeers.Add(target.Handle);
                        pending.NextAttempt = Time.unscaledTime + 0.15f;
                        complete = false;
                    }
                }
                if (complete || pending.Targets.TrueForAll(target => target.Accepted)) rageFaceSends.RemoveAt(index);
                else index++;
            }
            rageFaceBlockedPeers.Clear();
        }

        private static PlayerRageFaceWire.Frame CapturePlayerRageFace(RageFaceSource source)
        {
            var frame = new PlayerRageFaceWire.Frame { Instance = source.Instance };
            if (source.Ended || source.Animator == null || source.Owner == null) return frame;
            tk2dBaseSprite sprite = source.Animator.GetComponent<tk2dBaseSprite>();
            Transform transform = sprite.transform, parent = source.Owner.transform;
            bool attached = transform.parent == parent;
            Vector3 scale = transform.lossyScale, parentScale = attached ? parent.lossyScale : Vector3.one;
            Vector3 delta = transform.position - source.Owner.sprite.transform.position;
            tk2dSpriteAnimationClip clip = source.Animator.CurrentClip;
            frame.Flags = (byte)(PlayerRageFaceWire.Alive
                | (sprite.gameObject.activeInHierarchy && sprite.renderer.enabled ? PlayerRageFaceWire.Visible : 0)
                | (sprite.FlipX ? PlayerRageFaceWire.FlipX : 0) | (sprite.FlipY ? PlayerRageFaceWire.FlipY : 0)
                | (sprite.IsPerpendicular ? PlayerRageFaceWire.Perpendicular : 0) | (attached ? PlayerRageFaceWire.Attached : 0)
                | (source.Animator.Playing ? PlayerRageFaceWire.Playing : 0));
            frame.Sprite = (ushort)sprite.spriteId;
            frame.Clip = clip == null ? ushort.MaxValue : (ushort)source.Animator.GetClipIdByName(clip.name);
            frame.AnimationFrame = clip == null ? (ushort)0 : (ushort)source.Animator.CurrentFrame;
            frame.Position = attached ? parent.InverseTransformPoint(transform.position) : transform.position;
            frame.Euler = (attached ? Quaternion.Inverse(parent.rotation) * transform.rotation : transform.rotation).eulerAngles;
            frame.Scale = new Vector3(scale.x / parentScale.x, scale.y / parentScale.y, scale.z / parentScale.z);
            frame.SpriteScale = sprite.scale; frame.Height = sprite.HeightOffGround; frame.Color = sprite.color;
            frame.Depth = delta.z + (source.Owner.sprite.IsPerpendicular ? delta.y : -delta.y);
            frame.Layer = (byte)sprite.gameObject.layer;
            frame.SortingLayer = sprite.renderer.sortingLayerID; frame.SortingOrder = sprite.renderer.sortingOrder;
            return frame;
        }

        private void HandlePlayerRageFaceUplink(byte[] packet, Peer connection)
        {
            if (packet[5] != connection.assignedSlot || currentEnvelopeBinding != connection.originBinding) return;
            bool relayEvent;
            bool applied = ReceivePlayerRageFace(packet, out relayEvent);
            if (packet[4] == MsgPlayerRageFaceEvent)
            {
                if (relayEvent) QueuePlayerRageFaceEvent(packet, connection);
                return;
            }
            if (!applied) return;
            RelayWrappedPoseForOrigin(packet, (ushort)hostFloorCounter, connection);
        }

        private bool ReceivePlayerRageFace(byte[] packet)
        {
            bool relayEvent;
            return ReceivePlayerRageFace(packet, out relayEvent);
        }

        private bool ReceivePlayerRageFace(byte[] packet, out bool relayEvent)
        {
            relayEvent = false;
            PlayerRageFaceWire.Frame frame = PlayerRageFaceWire.ReadValidated(packet);
            Peer owner = PlayerShotPeer(frame.Slot);
            if (frame.Slot == (IsClient ? mySlot : 0) || owner == null || owner.originBinding != currentEnvelopeBinding) return false;
            RageFaceCursor cursor = rageFaceCursors[frame.Slot];
            if (cursor == null || cursor.Binding != currentEnvelopeBinding)
            {
                if (cursor != null) ClearPlayerRageFaceSlot(frame.Slot);
                cursor = rageFaceCursors[frame.Slot] = new RageFaceCursor { Binding = currentEnvelopeBinding };
            }
            ulong prefix = (ulong)frame.Slot << 32;
            ulong key = prefix | frame.Instance;
            RageFaceWatermark mark;
            bool known = cursor.Latest.TryGetValue(frame.Instance, out mark);
            if (!known)
            {
                // Compact only inactive instances. A delayed end for a live face must still pass.
                if (cursor.HasRetired && unchecked((int)(frame.Sequence - cursor.Retired)) <= 0) return false;
                if (cursor.Latest.Count == RageFaceHistoryLimit)
                {
                    uint oldest = 0, cutoff = frame.Sequence;
                    foreach (var pair in cursor.Latest)
                        if (unchecked((int)(pair.Value.Sequence - cutoff)) < 0 && !rageFaceViews.ContainsKey(prefix | pair.Key))
                        { oldest = pair.Key; cutoff = pair.Value.Sequence; }
                    if (oldest == 0) return false;
                    cursor.Latest.Remove(oldest);
                    if (!cursor.HasRetired || unchecked((int)(cutoff - cursor.Retired)) > 0) cursor.Retired = cutoff;
                    cursor.HasRetired = true;
                }
            }
            RageFaceView view;
            rageFaceViews.TryGetValue(key, out view);
            bool alive = (frame.Flags & PlayerRageFaceWire.Alive) != 0;
            bool apply = !known || unchecked((int)(frame.Sequence - mark.Sequence)) > 0;
            // A newer pose can overtake a reliable birth. Forward that event once, without
            // rolling back presentation or renewing the lease of a closed/expired instance.
            relayEvent = packet[4] == MsgPlayerRageFaceEvent && (apply || (alive && view != null
                && (!mark.HasEvent || unchecked((int)(frame.Sequence - mark.EventSequence)) > 0)));
            if (!apply && !relayEvent) return false;
            if (relayEvent) { mark.EventSequence = frame.Sequence; mark.HasEvent = true; }
            if (apply) mark.Sequence = frame.Sequence;
            cursor.Latest[frame.Instance] = mark;
            if (!apply) return false;
            if (!alive)
            {
                if (view != null) { view.Visual.Clear(); rageFaceViews.Remove(key); }
                return true;
            }
            if (view == null)
                view = rageFaceViews[key] = new RageFaceView { Binding = currentEnvelopeBinding };
            view.Frame = frame;
            view.At = Time.unscaledTime;
            return true;
        }

        private void TickPlayerRageFace()
        {
            if (!sessionStarted || ClientRecoveryBlocked || GameManager.Instance.IsLoadingLevel)
            { ClearPlayerRageFace(); return; }
            if (rageFaceSources.Count == 0 && rageFaceViews.Count == 0 && rageFaceSends.Count == 0) return;
            TickPlayerRageFaceSends();
            playerRageFaceDisplayState.rageFaceSourcesScratch.Clear();
            playerRageFaceDisplayState.rageFaceSourcesScratch.AddRange(rageFaceSources.Values);
            foreach (RageFaceSource source in playerRageFaceDisplayState.rageFaceSourcesScratch)
            {
                if (source.Ended || source.Animator == null || source.Owner == null) SamplePlayerRageFace(source);
            }
            playerRageFaceDisplayState.rageFaceViewsScratch.Clear();
            foreach (var pair in rageFaceViews)
            {
                RageFaceView view = pair.Value;
                Peer owner = PlayerShotPeer(view.Frame.Slot);
                if (Time.unscaledTime - view.At >= PlayerRageFaceLeaseSeconds
                    || owner == null || owner.originBinding != view.Binding || owner.floor != (IsClient ? myFloor : hostFloorCounter))
                { view.Visual.Clear(); playerRageFaceDisplayState.rageFaceViewsScratch.Add(pair.Key); continue; }
                GameObject ghost;
                PlayerVitals vitals;
                if (!ghosts.TryGetValue(view.Frame.Slot, out ghost) || ghost == null
                    || !playerVitals.TryGetValue(view.Frame.Slot, out vitals) || vitals == null)
                { view.Visual.Clear(); continue; }
                tk2dBaseSprite body = BodySpriteFor(view.Frame.Slot, ghost);
                if (body == null) { view.Visual.Clear(); continue; }
                if (rageFaceTemplate == null)
                    rageFaceTemplate = ((RagePassiveItem)PickupObjectDatabase.GetById(PlayerRageFaceWire.ItemId)).OverheadVFX.GetComponent<tk2dSprite>();
                view.Visual.Apply(view.Frame, ghost.transform, body, rageFaceTemplate);
            }
            foreach (ulong key in playerRageFaceDisplayState.rageFaceViewsScratch) rageFaceViews.Remove(key);
        }

        private void ClearPlayerRageFaceSlot(int slot)
        {
            playerRageFaceDisplayState.rageFaceViewsScratch.Clear();
            foreach (var pair in rageFaceViews)
                if ((int)(pair.Key >> 32) == slot) { pair.Value.Visual.Clear(); playerRageFaceDisplayState.rageFaceViewsScratch.Add(pair.Key); }
            foreach (ulong key in playerRageFaceDisplayState.rageFaceViewsScratch) rageFaceViews.Remove(key);
            if (slot >= 0 && slot < rageFaceCursors.Length)
                rageFaceCursors[slot] = null;
            for (int index = rageFaceSends.Count - 1; index >= 0; index--)
            {
                RageFacePendingSend pending = rageFaceSends[index];
                if (pending.SourceSlot == slot) { rageFaceSends.RemoveAt(index); continue; }
                pending.Targets.RemoveAll(target => target.Slot == slot);
                if (pending.Targets.Count == 0) rageFaceSends.RemoveAt(index);
            }
            playerRageFaceDisplayState.rageFaceSourcesScratch.Clear();
            if ((IsClient ? mySlot : (byte)0) == slot)
                foreach (RageFaceSource source in rageFaceSources.Values)
                    { if (source.Reference != null) source.Reference.Source = null; playerRageFaceDisplayState.rageFaceSourcesScratch.Add(source); }
            foreach (RageFaceSource source in playerRageFaceDisplayState.rageFaceSourcesScratch) rageFaceSources.Remove(source.Animator);
        }

        private void ClearPlayerRageFace()
        {
            foreach (RageFaceSource source in rageFaceSources.Values)
                if (source.Reference != null) source.Reference.Source = null;
            rageFaceSources.Clear();
            playerRageFaceDisplayState.rageFaceSourcesScratch.Clear(); rageFaceSends.Clear(); rageFaceBlockedPeers.Clear();
            foreach (RageFaceView view in rageFaceViews.Values) view.Visual.Clear();
            rageFaceViews.Clear();
            Array.Clear(rageFaceCursors, 0, rageFaceCursors.Length);
        }
    }
}
