using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte MsgPlayerCosmic = PlayerCosmicWire.Message;

        private sealed class PlayerCosmicView
        {
            internal Peer Owner;
            internal uint Binding;
            internal PlayerCosmicWire.Frame Frame;
            internal readonly PlayerCosmicVisual Visual = new PlayerCosmicVisual();
        }

        private sealed class PlayerCosmicTailState
        {
            public readonly Dictionary<int, PlayerCosmicView> playerCosmicViews = new Dictionary<int, PlayerCosmicView>();
            public PlayerCosmicWire.Frame playerCosmicLast;
            public uint playerCosmicSequence;
            public float playerCosmicNextSend;
        }

        private readonly PlayerCosmicTailState playerCosmicTailState = new PlayerCosmicTailState();
        private Texture2D playerCosmicTexture;

        private Texture2D ResolvePlayerCosmicTexture()
        {
            if (playerCosmicTexture == null)
            {
                GameObject prefab = BraveResources.Load("Global Prefabs/VFX_ParadoxPortal") as GameObject;
                ParadoxPortalController portal = prefab != null ? prefab.GetComponent<ParadoxPortalController>() : null;
                if (portal != null) playerCosmicTexture = portal.CosmicTex;
            }
            return playerCosmicTexture;
        }

        private PlayerCosmicWire.Frame CapturePlayerCosmic(PlayerController player)
        {
            PlayerCosmicWire.Frame frame = new PlayerCosmicWire.Frame();
            if (player == null || !player.IsTemporaryEeveeForUnlock || player.sprite == null
                || player.sprite.renderer == null) return frame;
            Texture2D canonical = ResolvePlayerCosmicTexture();
            if (canonical == null) return frame;
            if (player.portalEeveeTex != null && player.portalEeveeTex != canonical) return frame;
            Material material = player.sprite.renderer.material;
            // The portal prefab may not have been ready during recovery, or a temporary shader
            // override may have cleared before _EeveeTex was bound. Bind idempotently once ready.
            if (player.portalEeveeTex == null)
                player.portalEeveeTex = canonical;
            if (material != null && material.shader != null && material.shader.name == PlayerCosmicWire.EeveeShader
                && material.HasProperty("_EeveeTex") && material.GetTexture("_EeveeTex") == null)
                material.SetTexture("_EeveeTex", canonical);
            frame.Flags = PlayerCosmicWire.CanonicalRoot;
            if (material != null)
            {
                if (material.shader != null) frame.Shader = material.shader.name;
                if (material.HasProperty("_EeveeTex") && material.GetTexture("_EeveeTex") == canonical)
                    frame.Flags |= PlayerCosmicWire.CanonicalBinding;
            }
            return frame;
        }

        private void TickPlayerCosmicSource()
        {
            if (!sessionStarted || !LocalVitalsReady()) return;
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            if (playerCosmicTailState.playerCosmicLast == null && !player.IsTemporaryEeveeForUnlock) return;
            PlayerCosmicWire.Frame frame = CapturePlayerCosmic(player);
            if (playerCosmicTailState.playerCosmicLast != null && frame.Flags == playerCosmicTailState.playerCosmicLast.Flags
                && frame.Shader == playerCosmicTailState.playerCosmicLast.Shader && Time.unscaledTime < playerCosmicTailState.playerCosmicNextSend) return;
            frame.Slot = IsClient ? mySlot : (byte)0;
            frame.Sequence = ++playerCosmicTailState.playerCosmicSequence;
            byte[] packet = PlayerCosmicWire.Encode(frame, ProtocolRevision);
            if (packet == null) return;
            if (IsClient) SendWorldPacket(packet, manualPeer); else BroadcastWorldPacket(packet);
            playerCosmicTailState.playerCosmicLast = frame;
            playerCosmicTailState.playerCosmicNextSend = Time.unscaledTime + GameplayHeartbeatInterval;
        }

        private void HandlePlayerCosmicUplink(byte[] packet, Peer connection)
        {
            if (packet[5] != connection.assignedSlot || currentEnvelopeBinding != connection.originBinding) return;
            ReceivePlayerCosmic(packet);
            RelayWrappedPoseForOrigin(packet, (ushort)hostFloorCounter, connection);
        }

        private void ReceivePlayerCosmic(byte[] packet)
        {
            PlayerCosmicWire.Frame frame = PlayerCosmicWire.ReadValidated(packet);
            Peer owner = PlayerShotPeer(frame.Slot);
            if (frame.Slot == (IsClient ? mySlot : 0) || owner == null || owner.originBinding != currentEnvelopeBinding) return;
            PlayerCosmicView view;
            if (!playerCosmicTailState.playerCosmicViews.TryGetValue(frame.Slot, out view) || view.Owner != owner || view.Binding != currentEnvelopeBinding)
            {
                if (view != null) view.Visual.Clear();
                view = new PlayerCosmicView { Owner = owner, Binding = currentEnvelopeBinding };
                playerCosmicTailState.playerCosmicViews[frame.Slot] = view;
            }
            if (view.Frame != null && unchecked((int)(frame.Sequence - view.Frame.Sequence)) <= 0) return;
            view.Frame = frame;
        }

        private void TickPlayerCosmicBodies()
        {
            foreach (KeyValuePair<int, PlayerCosmicView> pair in playerCosmicTailState.playerCosmicViews)
            {
                GameObject ghost;
                tk2dBaseSprite body = ghosts.TryGetValue(pair.Key, out ghost) && ghost != null
                    ? BodySpriteFor(pair.Key, ghost) : null;
                PlayerCosmicView view = pair.Value;
                Shader cachedShader;
                if (metalSkinOriginalShader.TryGetValue(pair.Key, out cachedShader)
                    && cachedShader == view.Visual.AppliedShader)
                    metalSkinOriginalShader[pair.Key] = view.Visual.OriginalShader;
                view.Visual.Apply(body, view.Frame, ResolvePlayerCosmicTexture(), GameOptions.SupportsStencil,
                    view.Owner.remoteMetalSkin || ghostShips.Contains(pair.Key));
            }
        }

        private void ReleasePlayerCosmicBody(int slot)
        {
            PlayerCosmicView view;
            if (playerCosmicTailState.playerCosmicViews.TryGetValue(slot, out view)) view.Visual.Clear();
        }

        private void ClearPlayerCosmicSlot(int slot)
        {
            PlayerCosmicView view;
            if (!playerCosmicTailState.playerCosmicViews.TryGetValue(slot, out view)) return;
            view.Visual.Clear();
            playerCosmicTailState.playerCosmicViews.Remove(slot);
        }

        private void ClearPlayerCosmic()
        {
            foreach (PlayerCosmicView view in playerCosmicTailState.playerCosmicViews.Values) view.Visual.Clear();
            playerCosmicTailState.playerCosmicViews.Clear();
            playerCosmicTailState.playerCosmicLast = null;
            playerCosmicTailState.playerCosmicNextSend = 0f;
        }
    }
}
