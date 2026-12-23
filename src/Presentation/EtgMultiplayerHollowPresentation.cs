using System;
using UnityEngine;
using System.Runtime.InteropServices;
using Plugin = EtgMultiplayer.EtgMultiplayerPlugin;

namespace EtgMultiplayer
{
    internal static class HollowPosePresentation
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
            bool ratDue = (kind == Plugin.OverrideAnimNone || kind == Plugin.OverrideAnimRat)
                && cachedRatAnimLibrary == null && now >= ratRetryAt;
            bool knightDue = (kind == Plugin.OverrideAnimNone || kind == Plugin.OverrideAnimCormorant)
                && cachedCormorantAnimLibrary == null && now >= cormorantRetryAt;
            bool maskDue = (kind == Plugin.OverrideAnimNone || kind == Plugin.OverrideAnimPaydayMask)
                && cachedPaydayMaskAnimLibrary == null && now >= paydayMaskRetryAt;
            if (!ratDue && !knightDue && !maskDue) return;
            if (ratDue) ratRetryAt = now + Plugin.OverrideAnimRetrySeconds;
            if (knightDue) cormorantRetryAt = now + Plugin.OverrideAnimRetrySeconds;
            if (maskDue) paydayMaskRetryAt = now + Plugin.OverrideAnimRetrySeconds;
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

        internal static tk2dSpriteAnimation ResolveOverrideAnimationLibrary(byte kind)
        {
            if (kind == Plugin.OverrideAnimRat)
            {
                if (cachedRatAnimLibrary == null) ResolveMissingAnimLibraries(kind);
                return cachedRatAnimLibrary;
            }
            if (kind == Plugin.OverrideAnimCormorant)
            {
                if (cachedCormorantAnimLibrary == null) ResolveMissingAnimLibraries(kind);
                return cachedCormorantAnimLibrary;
            }
            if (kind == Plugin.OverrideAnimPaydayMask)
            {
                if (cachedPaydayMaskAnimLibrary == null) ResolveMissingAnimLibraries(kind);
                return cachedPaydayMaskAnimLibrary;
            }
            return null;
        }

        internal static bool PlayablePoseClip(tk2dSpriteAnimationClip clip)
        {
            return clip != null && clip.frames != null && clip.frames.Length > 0
                && (clip.wrapMode != tk2dSpriteAnimationClip.WrapMode.LoopSection
                    || (uint)clip.loopStart < (uint)clip.frames.Length);
        }

        internal static int PoseClipIndexByName(tk2dSpriteAnimationClip[] clips, string name)
        {
            if (string.IsNullOrEmpty(name)) return -1;
            for (int i = 0; i < clips.Length; i++)
                if (clips[i] != null && clips[i].name == name && PlayablePoseClip(clips[i])) return i;
            return -1;
        }

        // BankMaskItem changes the requested library before PlayerController.LateUpdate
        // swaps the animator. Classify the library that supplied the index, even on drop.
        internal static byte ClassifyOverrideAnimationLibrary(PlayerController player, tk2dSpriteAnimation lib)
        {
            if (lib == null) return Plugin.OverrideAnimNone;
            bool requested = lib == player.OverrideAnimationLibrary;
            bool sameSource = lib == lastSourceAnimLibrary;
            if (lib != cachedRatAnimLibrary && lib != cachedCormorantAnimLibrary
                && lib != cachedPaydayMaskAnimLibrary && (requested || !sameSource))
                ResolveMissingAnimLibraries(Plugin.OverrideAnimNone);
            if (lib == cachedRatAnimLibrary) return Plugin.OverrideAnimRat;
            if (lib == cachedCormorantAnimLibrary) return Plugin.OverrideAnimCormorant;
            if (lib == cachedPaydayMaskAnimLibrary) return Plugin.OverrideAnimPaydayMask;
            // Cache the fallback by the actual source, including the drop-before-LateUpdate
            // sample. Unity's Object.name getter need not run on every send during a miss.
            if (sameSource && (!requested || lastSourceRequested)) return lastSourceAnimKind;
            lastSourceAnimLibrary = lib;
            lastSourceRequested = requested;
            lastSourceAnimKind = Plugin.OverrideAnimNone;
            if (!requested) return Plugin.OverrideAnimNone;
            string libName = lib.name ?? "";
            if (player.PlayerIsRatTransformed || libName.IndexOf("rat", StringComparison.OrdinalIgnoreCase) >= 0)
                lastSourceAnimKind = Plugin.OverrideAnimRat;
            else if (libName.IndexOf("knight", StringComparison.OrdinalIgnoreCase) >= 0
                || libName.IndexOf("cormorant", StringComparison.OrdinalIgnoreCase) >= 0)
                lastSourceAnimKind = Plugin.OverrideAnimCormorant;
            else if (libName.IndexOf("payday", StringComparison.OrdinalIgnoreCase) >= 0
                || libName.IndexOf("bank", StringComparison.OrdinalIgnoreCase) >= 0
                || libName.IndexOf("mask", StringComparison.OrdinalIgnoreCase) >= 0)
                lastSourceAnimKind = Plugin.OverrideAnimPaydayMask;
            return lastSourceAnimKind;
        }

        internal static void WriteDeathPresentation(byte[] packet, PlayerController player, bool localDowned,
            byte localPoseOverrideKind, int deaths)
        {
            byte flags = 0;
            if (player != null)
            {
                if (player.IsDarkSoulsHollow) flags |= Plugin.DeathPresentationHollow;
                if (player.UseArmorlessAnim) flags |= Plugin.DeathPresentationArmorless;
                if (player is PlayerSpaceshipController) flags |= Plugin.DeathPresentationShip;
                if (player.IsUsingAlternateCostume) flags |= Plugin.DeathPresentationAltCostume;
                if (localDowned) flags |= Plugin.DeathPresentationDowned;
                flags |= (byte)((localPoseOverrideKind << Plugin.DeathPresentationOverrideShift)
                    & Plugin.DeathPresentationOverrideMask);
            }
            packet[Plugin.DeathPresentationOffset] = flags;
            new HollowPresentationBits { Deaths = deaths }.Write(packet, Plugin.DeathPresentationOffset + 1);
        }

        internal static void IngestDeathPresentation(Plugin.Peer peer, byte[] packet)
        {
            if (packet == null || packet.Length != Plugin.DeathPresentationOffset + Plugin.DeathPresentationSize)
            {
                peer.remoteOverrideAnimKind = PlayoutFrame.UnknownOverrideAnimKind;
                return;
            }
            peer.remoteCorpseFlags = packet[Plugin.DeathPresentationOffset];
            peer.remoteHollow = (peer.remoteCorpseFlags & Plugin.DeathPresentationHollow) != 0;
            peer.remoteOverrideAnimKind = (byte)((peer.remoteCorpseFlags & Plugin.DeathPresentationOverrideMask)
                >> Plugin.DeathPresentationOverrideShift);
            peer.remoteCorpseDeaths = BitConverter.ToInt32(packet, Plugin.DeathPresentationOffset + 1);
            peer.remoteCorpseFloor = BitConverter.ToUInt16(packet, 22);
        }

        internal static void ApplyRemoteHollowPresentation(ref Material hollowMaterial, ref float hollowShaderFlag,
            ref PlayerShotAfterImage hollowTrail, tk2dBaseSprite body, bool hollow, bool visible)
        {
            Material material = body.renderer != null ? body.renderer.material : null;
            if (hollowMaterial != null && (!hollow || hollowMaterial != material))
            {
                Vector4 previous = hollowMaterial.GetVector("_SpecialFlags");
                previous.z = hollowShaderFlag;
                hollowMaterial.SetVector("_SpecialFlags", previous);
                hollowMaterial = null;
            }
            if (hollow && material != null && material.HasProperty("_SpecialFlags"))
            {
                body.usesOverrideMaterial = true;
                Vector4 flags = material.GetVector("_SpecialFlags");
                if (hollowMaterial == null)
                {
                    hollowMaterial = material;
                    hollowShaderFlag = flags.z;
                }
                flags.z = 1f;
                material.SetVector("_SpecialFlags", flags);
            }
            if (hollowTrail != null && hollowTrail.source != body)
            {
                UnityEngine.Object.Destroy(hollowTrail.gameObject);
                hollowTrail = null;
            }
            if (hollow && visible && hollowTrail == null)
            {
                hollowTrail = PlayerShotAfterImage.CreateHollow(body);
            }
            if (hollowTrail != null) hollowTrail.emitting = hollow && visible;
        }

        internal static void ReleaseRemoteHollowPresentation(ref Material hollowMaterial, float hollowShaderFlag,
            ref PlayerShotAfterImage hollowTrail)
        {
            if (hollowMaterial != null)
            {
                Vector4 flags = hollowMaterial.GetVector("_SpecialFlags");
                flags.z = hollowShaderFlag;
                hollowMaterial.SetVector("_SpecialFlags", flags);
                hollowMaterial = null;
            }
            if (hollowTrail != null) UnityEngine.Object.Destroy(hollowTrail.gameObject);
            hollowTrail = null;
        }
    }
}
