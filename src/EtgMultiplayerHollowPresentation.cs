using System;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const int DeathPresentationOffset = RoomFootprintWire.Offset + RoomFootprintWire.Size;
        private const int DeathPresentationSize = 5;
        private const byte DeathPresentationHollow = 1;
        private const byte DeathPresentationArmorless = 2;
        private const byte DeathPresentationShip = 4;
        private const byte DeathPresentationDowned = 8;
        private const byte DeathPresentationAltCostume = 16;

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
            }
            packet[DeathPresentationOffset] = flags;
            Array.Copy(BitConverter.GetBytes(localVitals.deaths), 0, packet, DeathPresentationOffset + 1, 4);
        }

        private static void IngestDeathPresentation(Peer peer, byte[] packet)
        {
            peer.remoteCorpseFlags = packet[DeathPresentationOffset];
            peer.remoteHollow = (peer.remoteCorpseFlags & DeathPresentationHollow) != 0;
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
