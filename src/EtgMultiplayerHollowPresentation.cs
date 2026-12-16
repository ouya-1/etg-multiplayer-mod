using System;
using UnityEngine;
using System.Runtime.InteropServices;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        [StructLayout(LayoutKind.Explicit)]
        private struct HollowPresentationBits
        {
            [FieldOffset(0)] public int Deaths;
            [FieldOffset(0)] private byte b0;
            [FieldOffset(1)] private byte b1;
            [FieldOffset(2)] private byte b2;
            [FieldOffset(3)] private byte b3;

            public void Write(byte[] packet, int offset)
            {
                if (offset > packet.Length - 4) throw new System.ArgumentException();
                packet[offset] = b0;
                packet[offset + 1] = b1;
                packet[offset + 2] = b2;
                packet[offset + 3] = b3;
            }
        }

        private const int DeathPresentationOffset = RoomFootprintWire.Offset + RoomFootprintWire.Size;
        private const int DeathPresentationSize = 5;
        private const byte DeathPresentationHollow = 1;
        private const byte DeathPresentationArmorless = 2;
        private const byte DeathPresentationShip = 4;
        private const byte DeathPresentationDowned = 8;
        private const byte DeathPresentationAltCostume = 16;
        private const byte DeathPresentationOverrideMask = 0x60;
        private const int DeathPresentationOverrideShift = 5;
        private const byte OverrideAnimNone = 0;
        private const byte OverrideAnimRat = 1;
        private const byte OverrideAnimCormorant = 2;
        private const byte OverrideAnimPaydayMask = 3;

        private const float OverrideAnimRetrySeconds = 1f;
        private static float ratRetryAt, cormorantRetryAt, paydayMaskRetryAt;
        private static tk2dSpriteAnimation lastSourceAnimLibrary;
        private static byte lastSourceAnimKind;
        private static bool lastSourceRequested;
        private static tk2dSpriteAnimation cachedRatAnimLibrary;
        private static tk2dSpriteAnimation cachedCormorantAnimLibrary;
        private static tk2dSpriteAnimation cachedPaydayMaskAnimLibrary;

        // A new sender library can probe all due kinds in one pass. A receiver needs only one.
        private static void ResolveMissingAnimLibraries(byte kind)
        {
            float now = Time.unscaledTime;
            bool ratDue = (kind == OverrideAnimNone || kind == OverrideAnimRat)
                && cachedRatAnimLibrary == null && now >= ratRetryAt;
            bool knightDue = (kind == OverrideAnimNone || kind == OverrideAnimCormorant)
                && cachedCormorantAnimLibrary == null && now >= cormorantRetryAt;
            bool maskDue = (kind == OverrideAnimNone || kind == OverrideAnimPaydayMask)
                && cachedPaydayMaskAnimLibrary == null && now >= paydayMaskRetryAt;
            if (!ratDue && !knightDue && !maskDue) return;
            if (ratDue) ratRetryAt = now + OverrideAnimRetrySeconds;
            if (knightDue) cormorantRetryAt = now + OverrideAnimRetrySeconds;
            if (maskDue) paydayMaskRetryAt = now + OverrideAnimRetrySeconds;
            PickupObjectDatabase db = PickupObjectDatabase.Instance;
            if (db == null || db.Objects == null) return;
            for (int i = 0; i < db.Objects.Count; i++)
            {
                PickupObject item = db.Objects[i];
                if (item == null) continue;
                if (ratDue && item is RatBootsItem)
                {
                    cachedRatAnimLibrary = ((RatBootsItem)item).RatAnimationLibrary;
                    ratDue = cachedRatAnimLibrary == null;
                }
                if (knightDue && item is BulletArmorItem)
                {
                    cachedCormorantAnimLibrary = ((BulletArmorItem)item).knightLibrary;
                    knightDue = cachedCormorantAnimLibrary == null;
                }
                if (maskDue && item is BankMaskItem)
                {
                    cachedPaydayMaskAnimLibrary = ((BankMaskItem)item).OverrideAnimLib;
                    maskDue = cachedPaydayMaskAnimLibrary == null;
                }
                if (!ratDue && !knightDue && !maskDue) break;
            }
        }

        private static tk2dSpriteAnimation ResolveOverrideAnimationLibrary(byte kind)
        {
            if (kind == OverrideAnimRat)
            {
                if (cachedRatAnimLibrary == null) ResolveMissingAnimLibraries(kind);
                return cachedRatAnimLibrary;
            }
            if (kind == OverrideAnimCormorant)
            {
                if (cachedCormorantAnimLibrary == null) ResolveMissingAnimLibraries(kind);
                return cachedCormorantAnimLibrary;
            }
            if (kind == OverrideAnimPaydayMask)
            {
                if (cachedPaydayMaskAnimLibrary == null) ResolveMissingAnimLibraries(kind);
                return cachedPaydayMaskAnimLibrary;
            }
            return null;
        }

        private static bool PlayablePoseClip(tk2dSpriteAnimationClip clip)
        {
            return clip != null && clip.frames != null && clip.frames.Length > 0
                && (clip.wrapMode != tk2dSpriteAnimationClip.WrapMode.LoopSection
                    || (uint)clip.loopStart < (uint)clip.frames.Length);
        }

        private static int PoseClipIndexByName(tk2dSpriteAnimationClip[] clips, string name)
        {
            if (string.IsNullOrEmpty(name)) return -1;
            for (int i = 0; i < clips.Length; i++)
                if (clips[i] != null && clips[i].name == name && PlayablePoseClip(clips[i])) return i;
            return -1;
        }

        // BankMaskItem changes the requested library before PlayerController.LateUpdate
        // swaps the animator. Classify the library that supplied the index, even on drop.
        private static byte ClassifyOverrideAnimationLibrary(PlayerController player, tk2dSpriteAnimation lib)
        {
            if (lib == null) return OverrideAnimNone;
            bool requested = lib == player.OverrideAnimationLibrary;
            bool sameSource = lib == lastSourceAnimLibrary;
            if (lib != cachedRatAnimLibrary && lib != cachedCormorantAnimLibrary
                && lib != cachedPaydayMaskAnimLibrary && (requested || !sameSource))
                ResolveMissingAnimLibraries(OverrideAnimNone);
            if (lib == cachedRatAnimLibrary) return OverrideAnimRat;
            if (lib == cachedCormorantAnimLibrary) return OverrideAnimCormorant;
            if (lib == cachedPaydayMaskAnimLibrary) return OverrideAnimPaydayMask;
            // Cache the fallback by the actual source, including the drop-before-LateUpdate
            // sample. Unity's Object.name getter need not run on every send during a miss.
            if (sameSource && (!requested || lastSourceRequested)) return lastSourceAnimKind;
            lastSourceAnimLibrary = lib;
            lastSourceRequested = requested;
            lastSourceAnimKind = OverrideAnimNone;
            if (!requested) return OverrideAnimNone;
            string libName = lib.name ?? "";
            if (player.PlayerIsRatTransformed || libName.IndexOf("rat", StringComparison.OrdinalIgnoreCase) >= 0)
                lastSourceAnimKind = OverrideAnimRat;
            else if (libName.IndexOf("knight", StringComparison.OrdinalIgnoreCase) >= 0
                || libName.IndexOf("cormorant", StringComparison.OrdinalIgnoreCase) >= 0)
                lastSourceAnimKind = OverrideAnimCormorant;
            else if (libName.IndexOf("payday", StringComparison.OrdinalIgnoreCase) >= 0
                || libName.IndexOf("bank", StringComparison.OrdinalIgnoreCase) >= 0
                || libName.IndexOf("mask", StringComparison.OrdinalIgnoreCase) >= 0)
                lastSourceAnimKind = OverrideAnimPaydayMask;
            return lastSourceAnimKind;
        }

        private void WriteDeathPresentation(byte[] packet, PlayerController player)
        {
            byte flags = 0;
            if (player != null)
            {
                if (player.IsDarkSoulsHollow) flags |= DeathPresentationHollow;
                if (player.UseArmorlessAnim) flags |= DeathPresentationArmorless;
                if (player is PlayerSpaceshipController) flags |= DeathPresentationShip;
                if (player.IsUsingAlternateCostume) flags |= DeathPresentationAltCostume;
                if (localDowned) flags |= DeathPresentationDowned;
                flags |= (byte)((localPoseOverrideKind << DeathPresentationOverrideShift) & DeathPresentationOverrideMask);
            }
            packet[DeathPresentationOffset] = flags;
            new HollowPresentationBits { Deaths = localVitals.deaths }.Write(packet, DeathPresentationOffset + 1);
        }

        private static void IngestDeathPresentation(Peer peer, byte[] packet)
        {
            if (packet == null || packet.Length != DeathPresentationOffset + DeathPresentationSize)
            {
                peer.remoteOverrideAnimKind = PlayoutFrame.UnknownOverrideAnimKind;
                return;
            }
            peer.remoteCorpseFlags = packet[DeathPresentationOffset];
            peer.remoteHollow = (peer.remoteCorpseFlags & DeathPresentationHollow) != 0;
            peer.remoteOverrideAnimKind = (byte)((peer.remoteCorpseFlags & DeathPresentationOverrideMask) >> DeathPresentationOverrideShift);
            peer.remoteCorpseDeaths = BitConverter.ToInt32(packet, DeathPresentationOffset + 1);
            peer.remoteCorpseFloor = BitConverter.ToUInt16(packet, 22);
        }

        private static void ApplyRemoteHollowPresentation(RemotePresentation state, tk2dBaseSprite body,
            bool hollow, bool visible)
        {
            Material material = body.renderer != null ? body.renderer.material : null;
            if (state.hollowMaterial != null && (!hollow || state.hollowMaterial != material))
            {
                Vector4 previous = state.hollowMaterial.GetVector("_SpecialFlags");
                previous.z = state.hollowShaderFlag;
                state.hollowMaterial.SetVector("_SpecialFlags", previous);
                state.hollowMaterial = null;
            }
            if (hollow && material != null && material.HasProperty("_SpecialFlags"))
            {
                body.usesOverrideMaterial = true;
                Vector4 flags = material.GetVector("_SpecialFlags");
                if (state.hollowMaterial == null)
                {
                    state.hollowMaterial = material;
                    state.hollowShaderFlag = flags.z;
                }
                flags.z = 1f;
                material.SetVector("_SpecialFlags", flags);
            }
            if (state.hollowTrail != null && state.hollowTrail.source != body)
            {
                UnityEngine.Object.Destroy(state.hollowTrail.gameObject);
                state.hollowTrail = null;
            }
            if (hollow && visible && state.hollowTrail == null)
            {
                state.hollowTrail = PlayerShotAfterImage.CreateHollow(body);
            }
            if (state.hollowTrail != null) state.hollowTrail.emitting = hollow && visible;
        }

        private static void ReleaseRemoteHollowPresentation(RemotePresentation state)
        {
            if (state.hollowMaterial != null)
            {
                Vector4 flags = state.hollowMaterial.GetVector("_SpecialFlags");
                flags.z = state.hollowShaderFlag;
                state.hollowMaterial.SetVector("_SpecialFlags", flags);
                state.hollowMaterial = null;
            }
            if (state.hollowTrail != null) UnityEngine.Object.Destroy(state.hollowTrail.gameObject);
            state.hollowTrail = null;
        }
    }
}
