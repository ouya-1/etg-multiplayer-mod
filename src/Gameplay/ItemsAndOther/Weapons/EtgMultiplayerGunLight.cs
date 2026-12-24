using System;
using System.Collections;
using HarmonyLib;
using UnityEngine;
using Peer = EtgMultiplayer.EtgMultiplayerPlugin.Peer;

namespace EtgMultiplayer
{
    internal static class GunLightReplication
    {
        internal interface IPort
        {
            bool Ready { get; }
            PlayerController LocalOwner { get; }
            float Now { get; }
            uint SourceTick { get; }
            byte LocalSlot { get; }
            bool OwnerOnFloor(Peer owner);
            ushort EquipmentRevision { get; }
            uint EnvelopeBinding { get; }
            ushort WireGunId(int localId);
            ushort LocalGunId(ushort wireId);
            Peer Owner(int slot);
            bool TryResolveAnchor(int slot, bool secondary, ushort gunId, ushort equipmentRevision,
                out Transform anchor, out bool visible);
            void Send(byte[] packet);
            void Relay(byte[] packet, Peer connection);
        }

        internal sealed class GunLightSource
        {
            internal bool Sent;
            internal Light Light;
            internal GunLightWire.Frame Frame;
            internal float NextSample;
            internal int AbsentRepeatsRemaining;
        }

        internal sealed class GunLightView
        {
            internal uint Binding;
            internal GunLightWire.Frame Frame;
            internal readonly GunLightVisual Visual = new GunLightVisual();
        }

        internal sealed class GunLightState
        {
            internal readonly GunLightSource[] gunLightSources = { new GunLightSource(), new GunLightSource() };
            internal readonly GunLightView[,] gunLightViews = new GunLightView[EtgMultiplayerPlugin.MaxPeers + 1, 2];
            internal uint gunLightSequence;
        }

        internal static IEnumerator CaptureGunLightFrames(GunLightState state, IPort port,
            float snapshotInterval, float heartbeatInterval)
        {
            WaitForEndOfFrame endOfFrame = new WaitForEndOfFrame();
            while (true)
            {
                yield return endOfFrame;
                if (port.Ready)
                    SampleGunLight(state, port, port.LocalOwner, snapshotInterval, heartbeatInterval);
            }
        }

        private static void SampleGunLight(GunLightState state, IPort port, PlayerController owner,
            float snapshotInterval, float heartbeatInterval)
        {
            float now = port.Now;
            for (int hand = 0; hand < 2; hand++)
            {
                GunLightSource source = state.gunLightSources[hand];
                Gun gun = owner == null ? null : hand == 0 ? owner.CurrentGun : owner.CurrentSecondaryGun;
                Light light = gun != null ? gun.light : null;
                bool hasLight = light != null && gun.transform.IsChildOf(owner.transform);
                if (!hasLight && !source.Sent) continue;
                GunLightWire.Frame frame = CaptureGunLight(port, owner, gun, hand != 0);
                bool present = (frame.Flags & GunLightWire.Present) != 0;
                if (!present && !source.Sent) continue;
                bool wasPresent = (source.Frame.Flags & GunLightWire.Present) != 0;
                Light resolvedLight = present ? light : null;
                bool changed = !source.Sent || source.Light != resolvedLight || source.Frame.Flags != frame.Flags
                    || source.Frame.GunId != frame.GunId || source.Frame.EquipmentRevision != frame.EquipmentRevision;
                if (!changed && now < source.NextSample) continue;
                frame.Slot = port.LocalSlot;
                frame.Sequence = ++state.gunLightSequence;
                frame.SourceTick = port.SourceTick;
                port.Send(GunLightWire.Encode(frame, WireProtocol.Revision));
                source.Light = resolvedLight; source.Frame = frame;
                if (present)
                {
                    source.Sent = true;
                    source.AbsentRepeatsRemaining = 0;
                    source.NextSample = now + snapshotInterval;
                }
                else
                {
                    if (wasPresent || source.AbsentRepeatsRemaining <= 0)
                        source.AbsentRepeatsRemaining = 3;
                    source.AbsentRepeatsRemaining--;
                    source.Sent = source.AbsentRepeatsRemaining > 0;
                    source.NextSample = now + heartbeatInterval;
                }
            }
        }

        private static GunLightWire.Frame CaptureGunLight(IPort port, PlayerController owner, Gun gun, bool secondary)
        {
            GunLightWire.Frame frame = new GunLightWire.Frame { Flags = secondary ? GunLightWire.Secondary : (byte)0,
                GunId = ushort.MaxValue, EquipmentRevision = port.EquipmentRevision };
            if (gun == null || gun.light == null || !gun.transform.IsChildOf(owner.transform)) return frame;
            frame.GunId = port.WireGunId(gun.PickupObjectId);
            if (frame.GunId == EtgMultiplayerPlugin.NoRemoteGun) return frame;
            Light light = gun.light;
            Transform transform = light.transform;
            Vector3 scale = transform.lossyScale, gunScale = gun.transform.lossyScale;
            frame.Flags |= GunLightWire.Present;
            if (light.enabled && light.gameObject.activeInHierarchy) frame.Flags |= GunLightWire.Visible;
            frame.Position = gun.transform.InverseTransformPoint(transform.position);
            frame.Rotation = Quaternion.Inverse(gun.transform.rotation) * transform.rotation;
            frame.Scale = new Vector3(scale.x / gunScale.x, scale.y / gunScale.y, scale.z / gunScale.z);
            frame.Depth = transform.position.z - transform.position.y;
            frame.Layer = (byte)light.gameObject.layer; frame.Type = light.type;
            frame.Shadows = light.shadows; frame.RenderMode = light.renderMode;
            frame.CullingMask = light.cullingMask; frame.Color = light.color;
            frame.Intensity = light.intensity; frame.Range = light.range;
            frame.SpotAngle = light.spotAngle; frame.BounceIntensity = light.bounceIntensity;
            return frame;
        }

        internal static void HandleUplink(GunLightState state, IPort port, byte[] packet, Peer connection)
        {
            if (packet[5] != connection.assignedSlot || port.EnvelopeBinding != connection.originBinding
                || !Receive(state, port, packet)) return;
            port.Relay(packet, connection);
        }

        internal static bool Receive(GunLightState state, IPort port, byte[] packet)
        {
            GunLightWire.Frame frame = GunLightWire.ReadValidated(packet);
            Peer owner = port.Owner(frame.Slot);
            if (frame.Slot == port.LocalSlot || owner == null || owner.originBinding != port.EnvelopeBinding) return false;
            if ((frame.Flags & GunLightWire.Present) != 0)
            {
                frame.GunId = port.LocalGunId(frame.GunId);
                if (frame.GunId == EtgMultiplayerPlugin.NoRemoteGun) return false;
            }
            int hand = (frame.Flags & GunLightWire.Secondary) != 0 ? 1 : 0;
            GunLightView view = state.gunLightViews[frame.Slot, hand];
            if (view == null || view.Binding != port.EnvelopeBinding)
            {
                if (view != null) view.Visual.Clear();
                view = state.gunLightViews[frame.Slot, hand] = new GunLightView { Binding = port.EnvelopeBinding };
            }
            else if (unchecked((int)(frame.Sequence - view.Frame.Sequence)) <= 0) return false;
            view.Frame = frame;
            if ((frame.Flags & GunLightWire.Present) == 0) view.Visual.Clear();
            return true;
        }

        internal static void Tick(GunLightState state, IPort port)
        {
            if (!port.Ready)
            {
                Clear(state);
                return;
            }
            for (int slot = 0; slot <= EtgMultiplayerPlugin.MaxPeers; slot++)
            {
                Peer owner = port.Owner(slot);
                for (int hand = 0; hand < 2; hand++)
                {
                    GunLightView view = state.gunLightViews[slot, hand];
                    if (view == null) continue;
                    if (owner == null || owner.originBinding != view.Binding || !port.OwnerOnFloor(owner))
                    {
                        ClearSlot(state, slot);
                        break;
                    }
                    if ((view.Frame.Flags & GunLightWire.Present) == 0) continue;
                    Transform anchor;
                    bool visible;
                    if (!port.TryResolveAnchor(slot, hand != 0, view.Frame.GunId, view.Frame.EquipmentRevision, out anchor, out visible))
                    {
                        view.Visual.Clear();
                        continue;
                    }
                    view.Visual.Apply(view.Frame, anchor, visible);
                }
            }
        }

        internal static void ClearSlot(GunLightState state, int slot)
        {
            for (int hand = 0; hand < 2; hand++)
            {
                GunLightView view = state.gunLightViews[slot, hand];
                if (view != null) view.Visual.Clear();
                state.gunLightViews[slot, hand] = null;
            }
        }

        internal static void Clear(GunLightState state)
        {
            for (int slot = 0; slot <= EtgMultiplayerPlugin.MaxPeers; slot++) ClearSlot(state, slot);
            foreach (GunLightSource source in state.gunLightSources)
            {
                source.Sent = false; source.Light = null; source.Frame = new GunLightWire.Frame();
                source.NextSample = 0f; source.AbsentRepeatsRemaining = 0;
            }
        }
    }
}
