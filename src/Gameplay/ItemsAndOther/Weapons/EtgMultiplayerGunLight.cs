using System;
using System.Collections;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte MsgGunLightState = GunLightWire.Message;

        private sealed class GunLightSource
        {
            internal bool Sent;
            internal Light Light;
            internal GunLightWire.Frame Frame;
            internal float NextSample;
            internal int AbsentRepeatsRemaining;
        }

        private sealed class GunLightView
        {
            internal uint Binding;
            internal GunLightWire.Frame Frame;
            internal readonly GunLightVisual Visual = new GunLightVisual();
        }

        private sealed class GunLightState
        {
            internal readonly GunLightSource[] gunLightSources = { new GunLightSource(), new GunLightSource() };
            internal readonly GunLightView[,] gunLightViews = new GunLightView[MaxPeers + 1, 2];
            internal uint gunLightSequence;
        }

        private readonly GunLightState gunLightState = new GunLightState();

        private void InstallGunLightHooks(Harmony harmony)
        {
            StartCoroutine(CaptureGunLightFrames());
        }

        private IEnumerator CaptureGunLightFrames()
        {
            WaitForEndOfFrame endOfFrame = new WaitForEndOfFrame();
            while (true)
            {
                yield return endOfFrame;
                if (sessionStarted && !ClientRecoveryBlocked && !GameManager.Instance.IsLoadingLevel)
                    SampleGunLight(LocalVitalsReady() ? GameManager.Instance.PrimaryPlayer : null);
            }
        }

        private void SampleGunLight(PlayerController owner)
        {
            float now = Time.unscaledTime;
            for (int hand = 0; hand < 2; hand++)
            {
                GunLightSource source = gunLightState.gunLightSources[hand];
                Gun gun = owner == null ? null : hand == 0 ? owner.CurrentGun : owner.CurrentSecondaryGun;
                Light light = gun != null ? gun.light : null;
                bool hasLight = light != null && gun.transform.IsChildOf(owner.transform);
                if (!hasLight && !source.Sent) continue;
                GunLightWire.Frame frame = CaptureGunLight(owner, gun, hand != 0);
                bool present = (frame.Flags & GunLightWire.Present) != 0;
                if (!present && !source.Sent) continue;
                bool wasPresent = (source.Frame.Flags & GunLightWire.Present) != 0;
                Light resolvedLight = present ? light : null;
                bool changed = !source.Sent || source.Light != resolvedLight || source.Frame.Flags != frame.Flags
                    || source.Frame.GunId != frame.GunId || source.Frame.EquipmentRevision != frame.EquipmentRevision;
                if (!changed && now < source.NextSample) continue;
                frame.Slot = IsClient ? mySlot : (byte)0;
                frame.Sequence = ++gunLightState.gunLightSequence;
                frame.SourceTick = unchecked((uint)Environment.TickCount);
                byte[] packet = GunLightWire.Encode(frame, ProtocolRevision);
                if (IsClient) SendWorldPacket(packet, manualPeer); else BroadcastWorldPacket(packet);
                source.Light = resolvedLight; source.Frame = frame;
                if (present)
                {
                    source.Sent = true;
                    source.AbsentRepeatsRemaining = 0;
                    source.NextSample = now + ProjectileSnapshotInterval;
                }
                else
                {
                    if (wasPresent || source.AbsentRepeatsRemaining <= 0)
                        source.AbsentRepeatsRemaining = 3;
                    source.AbsentRepeatsRemaining--;
                    source.Sent = source.AbsentRepeatsRemaining > 0;
                    source.NextSample = now + GameplayHeartbeatInterval;
                }
            }
        }

        private GunLightWire.Frame CaptureGunLight(PlayerController owner, Gun gun, bool secondary)
        {
            GunLightWire.Frame frame = new GunLightWire.Frame { Flags = secondary ? GunLightWire.Secondary : (byte)0,
                GunId = ushort.MaxValue, EquipmentRevision = weaponsState.localEquipmentRevision };
            if (gun == null || gun.light == null || !gun.transform.IsChildOf(owner.transform)) return frame;
            frame.GunId = ToWireGunId(gun.PickupObjectId);
            if (frame.GunId == NoRemoteGun) return frame;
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

        private void HandleGunLightUplink(byte[] packet, Peer connection)
        {
            if (packet[5] != connection.assignedSlot || currentEnvelopeBinding != connection.originBinding
                || !ReceiveGunLight(packet)) return;
            RelayWrappedPoseForOrigin(packet, (ushort)hostFloorCounter, connection);
        }

        private bool ReceiveGunLight(byte[] packet)
        {
            GunLightWire.Frame frame = GunLightWire.ReadValidated(packet);
            Peer owner = PlayerShotPeer(frame.Slot);
            if (frame.Slot == (IsClient ? mySlot : 0) || owner == null || owner.originBinding != currentEnvelopeBinding) return false;
            if ((frame.Flags & GunLightWire.Present) != 0)
            {
                frame.GunId = FromWireGunId(frame.GunId);
                if (frame.GunId == NoRemoteGun) return false;
            }
            int hand = (frame.Flags & GunLightWire.Secondary) != 0 ? 1 : 0;
            GunLightView view = gunLightState.gunLightViews[frame.Slot, hand];
            if (view == null || view.Binding != currentEnvelopeBinding)
            {
                if (view != null) view.Visual.Clear();
                view = gunLightState.gunLightViews[frame.Slot, hand] = new GunLightView { Binding = currentEnvelopeBinding };
            }
            else if (unchecked((int)(frame.Sequence - view.Frame.Sequence)) <= 0) return false;
            view.Frame = frame;
            if ((frame.Flags & GunLightWire.Present) == 0) view.Visual.Clear();
            return true;
        }

        private bool TryResolveRemoteGunEffectAnchor(int slot, bool secondary, ushort gunId,
            ushort equipmentRevision, out Transform anchor, out bool visible)
        {
            anchor = null;
            visible = false;
            RemoteGunVisual visual;
            var visuals = secondary ? weaponsState.remoteSecondaryGunVisuals : weaponsState.remoteGunVisuals;
            if (!visuals.TryGetValue(slot, out visual)
                || !GunEffectAnchor.TrySelectVisual(visual.go, visual.sprite, visual.drawReady,
                    visual.gunId, gunId, out anchor)) return false;
            // TalkingGun can keep an existing box at this anchor even when the descriptor is stale.
            RemoteWeaponDescriptor descriptor = DescriptorFor(slot);
            return descriptor != null && GunEffectAnchor.TryResolveVisibility(secondary, gunId, equipmentRevision,
                descriptor.equipmentRevision, descriptor.gunId, descriptor.secondaryFlags, descriptor.secondaryGunId,
                visual.go, visual.sprite, out visible);
        }

        private void TickGunLight()
        {
            if (!sessionStarted || ClientRecoveryBlocked || GameManager.Instance.IsLoadingLevel)
            {
                ClearGunLight();
                return;
            }
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                Peer owner = PlayerShotPeer(slot);
                for (int hand = 0; hand < 2; hand++)
                {
                    GunLightView view = gunLightState.gunLightViews[slot, hand];
                    if (view == null) continue;
                    if (owner == null || owner.originBinding != view.Binding || owner.floor != (IsClient ? myFloor : hostFloorCounter))
                    {
                        ClearGunLightSlot(slot);
                        break;
                    }
                    if ((view.Frame.Flags & GunLightWire.Present) == 0) continue;
                    Transform anchor;
                    bool visible;
                    if (!TryResolveRemoteGunEffectAnchor(slot, hand != 0, view.Frame.GunId, view.Frame.EquipmentRevision, out anchor, out visible))
                    {
                        view.Visual.Clear();
                        continue;
                    }
                    view.Visual.Apply(view.Frame, anchor, visible);
                }
            }
        }

        private void ClearGunLightSlot(int slot)
        {
            for (int hand = 0; hand < 2; hand++)
            {
                GunLightView view = gunLightState.gunLightViews[slot, hand];
                if (view != null) view.Visual.Clear();
                gunLightState.gunLightViews[slot, hand] = null;
            }
        }

        private void ClearGunLight()
        {
            for (int slot = 0; slot <= MaxPeers; slot++) ClearGunLightSlot(slot);
            foreach (GunLightSource source in gunLightState.gunLightSources)
            {
                source.Sent = false; source.Light = null; source.Frame = new GunLightWire.Frame();
                source.NextSample = 0f; source.AbsentRepeatsRemaining = 0;
            }
        }
    }
}
