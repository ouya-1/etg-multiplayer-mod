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

        private static bool overrideAnimLibrariesResolved;
        private static tk2dSpriteAnimation cachedRatAnimLibrary;
        private static tk2dSpriteAnimation cachedCormorantAnimLibrary;
        private static tk2dSpriteAnimation cachedPaydayMaskAnimLibrary;

        private static void EnsureOverrideAnimLibrariesResolved()
        {
            if (overrideAnimLibrariesResolved) return;
            PickupObjectDatabase db = PickupObjectDatabase.Instance;
            if (db == null || db.Objects == null) return;
            for (int i = 0; i < db.Objects.Count; i++)
            {
                PickupObject item = db.Objects[i];
                if (item == null) continue;
                if (cachedRatAnimLibrary == null)
                {
                    RatBootsItem rat = item as RatBootsItem;
                    if (rat != null && rat.RatAnimationLibrary != null)
                        cachedRatAnimLibrary = rat.RatAnimationLibrary;
                }
                if (cachedCormorantAnimLibrary == null)
                {
                    BulletArmorItem armor = item as BulletArmorItem;
                    if (armor != null && armor.knightLibrary != null)
                        cachedCormorantAnimLibrary = armor.knightLibrary;
                }
                if (cachedPaydayMaskAnimLibrary == null)
                {
                    BankMaskItem mask = item as BankMaskItem;
                    if (mask != null && mask.OverrideAnimLib != null)
                        cachedPaydayMaskAnimLibrary = mask.OverrideAnimLib;
                }
                if (cachedRatAnimLibrary != null && cachedCormorantAnimLibrary != null
                    && cachedPaydayMaskAnimLibrary != null)
                    break;
            }
            overrideAnimLibrariesResolved = cachedRatAnimLibrary != null
                || cachedCormorantAnimLibrary != null || cachedPaydayMaskAnimLibrary != null;
        }

        private static tk2dSpriteAnimation ResolveOverrideAnimationLibrary(byte kind)
        {
            if (kind == OverrideAnimNone) return null;
            EnsureOverrideAnimLibrariesResolved();
            if (kind == OverrideAnimRat) return cachedRatAnimLibrary;
            if (kind == OverrideAnimCormorant) return cachedCormorantAnimLibrary;
            if (kind == OverrideAnimPaydayMask) return cachedPaydayMaskAnimLibrary;
            return null;
        }

        private static byte ClassifyOverrideAnimationLibrary(PlayerController player)
        {
            if (player == null) return OverrideAnimNone;
            tk2dSpriteAnimation lib = player.OverrideAnimationLibrary;
            if (lib == null) return OverrideAnimNone;
            if (player.PlayerIsRatTransformed) return OverrideAnimRat;
            EnsureOverrideAnimLibrariesResolved();
            if (cachedRatAnimLibrary != null && lib == cachedRatAnimLibrary) return OverrideAnimRat;
            if (cachedCormorantAnimLibrary != null && lib == cachedCormorantAnimLibrary) return OverrideAnimCormorant;
            if (cachedPaydayMaskAnimLibrary != null && lib == cachedPaydayMaskAnimLibrary) return OverrideAnimPaydayMask;
            string libName = lib.name ?? "";
            if (libName.IndexOf("rat", StringComparison.OrdinalIgnoreCase) >= 0) return OverrideAnimRat;
            if (libName.IndexOf("knight", StringComparison.OrdinalIgnoreCase) >= 0
                || libName.IndexOf("cormorant", StringComparison.OrdinalIgnoreCase) >= 0) return OverrideAnimCormorant;
            if (libName.IndexOf("payday", StringComparison.OrdinalIgnoreCase) >= 0
                || libName.IndexOf("bank", StringComparison.OrdinalIgnoreCase) >= 0
                || libName.IndexOf("mask", StringComparison.OrdinalIgnoreCase) >= 0) return OverrideAnimPaydayMask;
            return OverrideAnimNone;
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
                byte overrideKind = ClassifyOverrideAnimationLibrary(player);
                if (overrideKind != OverrideAnimNone)
                    flags |= (byte)((overrideKind << DeathPresentationOverrideShift) & DeathPresentationOverrideMask);
            }
            packet[DeathPresentationOffset] = flags;
            new HollowPresentationBits { Deaths = localVitals.deaths }.Write(packet, DeathPresentationOffset + 1);
        }

        private static void IngestDeathPresentation(Peer peer, byte[] packet)
        {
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
