using Port = EtgMultiplayer.EtgMultiplayerPlugin.PlayerCosmicPort;
using Peer = EtgMultiplayer.EtgMultiplayerPlugin.Peer;
using PlayerCosmicView = EtgMultiplayer.EtgMultiplayerPlugin.PlayerCosmicView;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    internal static class PlayerCosmicReplication
    {
        internal static Texture2D ResolvePlayerCosmicTexture(Port port)
        {
            if (port.Texture == null)
            {
                GameObject prefab = BraveResources.Load("Global Prefabs/VFX_ParadoxPortal") as GameObject;
                ParadoxPortalController portal = prefab != null ? prefab.GetComponent<ParadoxPortalController>() : null;
                if (portal != null) port.Texture = portal.CosmicTex;
            }
            return port.Texture;
        }

        internal static PlayerCosmicWire.Frame CapturePlayerCosmic(Port port, PlayerController player)
        {
            PlayerCosmicWire.Frame frame = new PlayerCosmicWire.Frame();
            if (player == null || !player.IsTemporaryEeveeForUnlock || player.sprite == null
                || player.sprite.renderer == null) return frame;
            Texture2D canonical = ResolvePlayerCosmicTexture(port);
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

        internal static void BindEeveeBody(tk2dBaseSprite body, PlayerController player,
            CharacterAnimationRandomizer randomizer, bool replica)
        {
            if (body == null || body.renderer == null || randomizer == null || randomizer.CosmicTex == null) return;
            Material material = body.renderer.material;
            Shader shader = ShaderCache.Acquire(player.LocalShaderName);
            // The live player can temporarily own another shader (e.g. Metal Skin).
            if (!replica && material.shader != shader && material.shader != ShaderCache.Acquire("Brave/PlayerShader")) return;
            body.usesOverrideMaterial = true;
            if (material.shader != shader) material.shader = shader;
            if (material.HasProperty("_EeveeTex") && material.GetTexture("_EeveeTex") != randomizer.CosmicTex)
                material.SetTexture("_EeveeTex", randomizer.CosmicTex);
        }

        private static void UpdateEevee(Port port, PlayerController player)
        {
            var state = port.State;
            if (state.eevee != player)
            {
                state.eevee = player;
                state.randomizer = player.GetComponent<CharacterAnimationRandomizer>();
                state.beforeRat = null;
            }
            BindEeveeBody(player.sprite, player, state.randomizer, false);
            tk2dSpriteAnimator anim = player.spriteAnimator;
            if (anim == null || state.randomizer == null) return;
            tk2dSpriteAnimation target;
            if (player.PlayerIsRatTransformed && player.OverrideAnimationLibrary != null)
            {
                target = player.OverrideAnimationLibrary;
                if (state.beforeRat != null && anim.Library == target) return;
                if (state.beforeRat == null)
                    state.beforeRat = anim.Library == target ? state.randomizer.AnimationLibraries[0] : anim.Library;
            }
            else
            {
                target = state.beforeRat;
                state.beforeRat = null;
            }
            if (target == null) return;
            anim.Library = target;
            // Randomizer can change Library alone. Remap the current pose without
            // restarting a dodge, replaying frame events or resetting its clock.
            if (anim.CurrentClip == null) return;
            tk2dSpriteAnimationClip clip = target.GetClipByName(anim.CurrentClip.name);
            if (clip == null || clip == anim.CurrentClip || clip.frames == null || clip.frames.Length == 0) return;
            int frame = System.Math.Min(anim.CurrentFrame, clip.frames.Length - 1);
            anim.currentClip = clip;
            anim.previousFrame = -1;
            anim.SetFrame(frame, false);
        }

        internal static void TickPlayerCosmicSource(Port port)
        {
            if (!port.Ready) return;
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            if (player.characterIdentity == PlayableCharacters.Eevee) UpdateEevee(port, player);
            if (port.State.playerCosmicLast == null && !player.IsTemporaryEeveeForUnlock) return;
            PlayerCosmicWire.Frame frame = CapturePlayerCosmic(port, player);
            if (port.State.playerCosmicLast != null && frame.Flags == port.State.playerCosmicLast.Flags
                && frame.Shader == port.State.playerCosmicLast.Shader && Time.unscaledTime < port.State.playerCosmicNextSend) return;
            frame.Slot = port.LocalSlot;
            frame.Sequence = ++port.State.playerCosmicSequence;
            byte[] packet = PlayerCosmicWire.Encode(frame, port.Revision);
            if (packet == null) return;
            port.Send(packet);
            port.State.playerCosmicLast = frame;
            port.State.playerCosmicNextSend = Time.unscaledTime + port.Heartbeat;
        }

        internal static void HandlePlayerCosmicUplink(Port port, byte[] packet, Peer connection)
        {
            if (packet[5] != connection.assignedSlot || port.Binding != connection.originBinding) return;
            ReceivePlayerCosmic(port, packet);
            port.Relay(packet, connection);
        }

        internal static void ReceivePlayerCosmic(Port port, byte[] packet)
        {
            PlayerCosmicWire.Frame frame = PlayerCosmicWire.ReadValidated(packet);
            Peer owner = port.FindPeer(frame.Slot);
            if (frame.Slot == port.LocalSlot || owner == null || owner.originBinding != port.Binding) return;
            PlayerCosmicView view;
            if (!port.State.playerCosmicViews.TryGetValue(frame.Slot, out view) || view.Owner != owner || view.Binding != port.Binding)
            {
                if (view != null) view.Visual.Clear();
                view = new PlayerCosmicView { Owner = owner, Binding = port.Binding };
                port.State.playerCosmicViews[frame.Slot] = view;
            }
            if (view.Frame != null && unchecked((int)(frame.Sequence - view.Frame.Sequence)) <= 0) return;
            view.Frame = frame;
        }

        internal static void TickPlayerCosmicBodies(Port port)
        {
            foreach (KeyValuePair<int, PlayerCosmicView> pair in port.State.playerCosmicViews)
            {
                tk2dBaseSprite body = port.Body(pair.Key);
                PlayerCosmicView view = pair.Value;
                port.RestoreShader(pair.Key, view.Visual);
                view.Visual.Apply(body, view.Frame, ResolvePlayerCosmicTexture(port), GameOptions.SupportsStencil,
                    view.Owner.remoteMetalSkin || port.GhostShip(pair.Key));
            }
        }

        internal static void ReleasePlayerCosmicBody(Port port, int slot)
        {
            PlayerCosmicView view;
            if (port.State.playerCosmicViews.TryGetValue(slot, out view)) view.Visual.Clear();
        }

        internal static void ClearPlayerCosmicSlot(Port port, int slot)
        {
            PlayerCosmicView view;
            if (!port.State.playerCosmicViews.TryGetValue(slot, out view)) return;
            view.Visual.Clear();
            port.State.playerCosmicViews.Remove(slot);
        }

        internal static void ClearPlayerCosmic(Port port)
        {
            foreach (PlayerCosmicView view in port.State.playerCosmicViews.Values) view.Visual.Clear();
            port.State.playerCosmicViews.Clear();
            port.State.playerCosmicLast = null;
            port.State.playerCosmicNextSend = 0f;
            port.State.eevee = null;
            port.State.randomizer = null;
            port.State.beforeRat = null;
        }
    }
}
