using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public static implicit operator bool(Object value) { return value != null; }
    }
    public class Texture : Object { public string name; }
    public sealed class Texture2D : Texture { }
    public sealed class Shader : Object { public string name; }
    public sealed class Material : Object
    {
        public Shader shader;
        private readonly Dictionary<string, Texture> textures = new Dictionary<string, Texture>();
        public string OverrideColor = "burn", FlatColor = "poison", SpecialFlags = "ghost+hollow";
        public bool HasProperty(string property)
        {
            return property != "_EeveeTex" || shader.name == "Brave/PlayerShaderEevee";
        }
        public Texture GetTexture(string property)
        {
            Texture result;
            return textures.TryGetValue(property, out result) ? result : null;
        }
        public void SetTexture(string property, Texture value) { textures[property] = value; }
    }
    public sealed class Renderer : Object
    {
        public bool enabled = true;
        public Material material = new Material { shader = ShaderCache.Acquire("Brave/PlayerShader") };
        public Material sharedMaterial { get { return material; } set { material = value; } }
    }
    public sealed class GameObject : Object
    {
        public object Component;
        public tk2dBaseSprite Body;
        public T GetComponent<T>() where T : class { return Component as T; }
    }
    public sealed class Transform { public Position position = new Position(); }
    public sealed class Position { public Room GetAbsoluteRoom() { return new Room(); } }
    public sealed class Room { public void DeregisterInteractable(object portal) { } }
    public static class Time { public static float unscaledTime; }
}

public static class ShaderCache
{
    private static readonly Dictionary<string, Shader> shaders = new Dictionary<string, Shader>();
    public static Shader Acquire(string name)
    {
        Shader shader;
        if (!shaders.TryGetValue(name, out shader)) shaders[name] = shader = new Shader { name = name };
        return shader;
    }
}

public static class GameOptions { public static bool SupportsStencil = true; }
public enum PlayableCharacters { Rogue, Eevee = 9 }
public class tk2dBaseSprite : UnityEngine.Object
{
    public Renderer renderer = new Renderer();
    public bool usesOverrideMaterial = true;
    public string Library = "rogue-alt", Color = "downed", Pose = "roll:3";
}
public class Actor : UnityEngine.Object { public tk2dBaseSprite sprite = new tk2dBaseSprite(); }
public sealed class Hand : Actor { public void ClearOverrideShader() { } }
public partial class PlayerController : Actor
{
    private bool m_isTemporaryEeveeForUnlock;
    public Texture2D portalEeveeTex;
    public PlayableCharacters characterIdentity;
    public bool IsPrimaryPlayer = true;
    public Hand primaryHand, secondaryHand;
}
public class PortalBase { public Transform transform = new Transform(); }
public partial class ParadoxPortalController : PortalBase
{
    public Texture2D CosmicTex;
    private bool m_used;
    private void StartCoroutine(IEnumerator routine) { }
    private IEnumerator HandleDestroy() { yield break; }
}
public static class BraveResources
{
    public static GameObject Portal;
    public static string LastPath;
    public static UnityEngine.Object Load(string path)
    {
        LastPath = path;
        return path == "Global Prefabs/VFX_ParadoxPortal" ? Portal : null;
    }
}
public sealed class GameManager
{
    public static readonly GameManager Instance = new GameManager();
    public PlayerController PrimaryPlayer;
}

namespace EtgMultiplayer
{
    internal static class WireProtocol { internal const uint Magic = 0x4D475445; }
    public partial class EtgMultiplayerPlugin
    {
        private sealed class Peer
        {
            internal int assignedSlot, handle;
            internal uint originBinding;
            internal bool remoteMetalSkin;
        }
        private bool IsClient, sessionStarted = true;
        private byte mySlot;
        private int manualPeer, hostFloorCounter = 1;
        private uint currentEnvelopeBinding = 11;
        private const byte ProtocolRevision = 255;
        private const float GameplayHeartbeatInterval = 1f;
        private const string MetalSkinShaderName = "Brave/ItemSpecific/MetalSkinShader";
        private readonly Dictionary<int, Peer> peers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, GameObject> ghosts = new Dictionary<int, GameObject>();
        private readonly HashSet<int> ghostShips = new HashSet<int>();
        private readonly List<byte[]> sent = new List<byte[]>();
        private readonly Dictionary<int, Shader> metalSkinOriginalShader = new Dictionary<int, Shader>();
        private readonly Dictionary<int, bool> metalSkinLast = new Dictionary<int, bool>();
        private long metalSkinMissing, metalSkinApplied, metalSkinRestored;
        private bool LocalVitalsReady() { return GameManager.Instance.PrimaryPlayer != null; }
        private tk2dBaseSprite BodySpriteFor(int key, GameObject ghost) { return ghost.Body; }
        private Peer PlayerShotPeer(int slot)
        {
            Peer peer;
            return remotePlayers.TryGetValue(slot, out peer) ? peer : null;
        }
        private void SendWorldPacket(byte[] packet, int peer) { sent.Add(packet); }
        private bool BroadcastWorldPacket(byte[] packet) { sent.Add(packet); return true; }
        private byte[] WrapPoseForOrigin(byte[] packet, ushort floor, uint binding) { return packet; }
        private void SendTo(byte[] packet, int peer) { sent.Add(packet); }

        private static int checks;
        private static void Check(bool value, string name)
        {
            checks++;
            if (!value) throw new Exception("FAIL " + name);
        }
        private static Texture2D Texture(string name) { return new Texture2D { name = name }; }
        private static void Canonical(Texture2D texture)
        {
            BraveResources.Portal = new GameObject { Component = new ParadoxPortalController { CosmicTex = texture } };
        }
        private static EtgMultiplayerPlugin Observer(int localSlot, int sourceSlot)
        {
            var plugin = new EtgMultiplayerPlugin { IsClient = localSlot != 0, mySlot = (byte)localSlot };
            var peer = new Peer { assignedSlot = sourceSlot, originBinding = 11, handle = sourceSlot };
            plugin.remotePlayers[sourceSlot] = peer;
            plugin.peers[sourceSlot] = peer;
            plugin.ghosts[sourceSlot] = new GameObject { Body = new tk2dBaseSprite() };
            return plugin;
        }
        private static byte[] Sample(EtgMultiplayerPlugin sender, PlayerController source, Texture2D canonical)
        {
            Canonical(canonical);
            GameManager.Instance.PrimaryPlayer = source;
            Time.unscaledTime += 2f;
            int count = sender.sent.Count;
            sender.TickPlayerCosmicSource();
            Check(sender.sent.Count == count + 1, "source sent actual captured state");
            byte[] packet = sender.sent[sender.sent.Count - 1];
            Check(PlayerCosmicWire.Valid(packet, ProtocolRevision), "wire boundary valid");
            return packet;
        }
        private static void Deliver(EtgMultiplayerPlugin receiver, byte[] packet, Texture2D canonical, bool uplink)
        {
            Canonical(canonical);
            Check(PlayerCosmicWire.Valid(packet, ProtocolRevision), "transport validates before dispatch");
            if (uplink) receiver.HandlePlayerCosmicUplink(packet, receiver.remotePlayers[packet[5]]);
            else receiver.ReceivePlayerCosmic(packet);
            receiver.TickPlayerCosmicBodies();
        }
        private static Material Body(EtgMultiplayerPlugin receiver, int slot)
        { return receiver.ghosts[slot].Body.renderer.material; }

        private static void Cases()
        {
            var sourceTexture = Texture("nebula_reducednoise");
            var hostTexture = Texture("nebula_reducednoise");
            var thirdTexture = Texture("nebula_reducednoise");
            var player = new PlayerController { characterIdentity = PlayableCharacters.Rogue };
            var local = new PlayerController();
            var sender = new EtgMultiplayerPlugin { IsClient = true, mySlot = 1 };
            var host = Observer(0, 1);
            host.peers[2] = new Peer { assignedSlot = 2, handle = 2 };
            var third = Observer(2, 1);
            var fourth = Observer(3, 1);
            GameManager.Instance.PrimaryPlayer = player;
            BraveResources.LastPath = null;
            for (int tick = 0; tick < 5; tick++)
            {
                Time.unscaledTime += 2f;
                sender.TickPlayerCosmicSource();
            }
            Check(sender.sent.Count == 0 && sender.playerCosmicLast == null && BraveResources.LastPath == null,
                "never-active ordinary player neither samples resources nor publishes empty state");
            Check(Body(host, 1).shader.name == "Brave/PlayerShader", "ordinary source stays ordinary");
            new ParadoxPortalController { CosmicTex = sourceTexture }.Interact(player);
            Check(player.IsTemporaryEeveeForUnlock && player.characterIdentity == PlayableCharacters.Rogue,
                "native interaction keeps original character and sets existing root");
            Check(player.sprite.renderer.material.shader.name == PlayerCosmicWire.EeveeShader,
                "native setter selects Eevee shader");
            byte[] active = Sample(sender, player, sourceTexture);
            Deliver(host, active, hostTexture, true);
            Check(host.sent.Count == 1, "host relays active to another peer");
            Deliver(third, host.sent[0], thirdTexture, false);
            Deliver(fourth, host.sent[0], Texture("fourth canonical"), false);
            Check(Body(host, 1).shader.name == PlayerCosmicWire.EeveeShader, "final host body cosmic");
            Check(Body(host, 1).GetTexture("_EeveeTex") == hostTexture, "host canonical prefab reference");
            Check(Body(third, 1).GetTexture("_EeveeTex") == thirdTexture, "relay uses recipient local texture");
            Check(Body(fourth, 1).shader.name == PlayerCosmicWire.EeveeShader, "fourth observer final body");
            Check(BraveResources.LastPath == "Global Prefabs/VFX_ParadoxPortal", "canonical prefab path");
            Check(!local.IsTemporaryEeveeForUnlock && local.portalEeveeTex == null, "observer local player unchanged");
            Material final = Body(host, 1);
            tk2dBaseSprite sprite = host.ghosts[1].Body;
            sprite.renderer.enabled = false;
            host.TickPlayerCosmicBodies();
            Check(!sprite.renderer.enabled && sprite.Library == "rogue-alt" && sprite.Pose == "roll:3",
                "hidden body retains original alt library and pose");
            Check(final.OverrideColor == "burn" && final.FlatColor == "poison"
                && final.SpecialFlags == "ghost+hollow" && sprite.Color == "downed",
                "both colors death hollow and tint survive final shader application");
            player.sprite.renderer.material.shader = ShaderCache.Acquire(MetalSkinShaderName);
            host.remotePlayers[1].remoteMetalSkin = true;
            host.ApplyRemoteMetalSkin(1, sprite, true);
            Deliver(host, Sample(sender, player, sourceTexture), hostTexture, true);
            Check(final.shader.name == MetalSkinShaderName, "native metal consumer wins while cosmic root remains");
            Check(host.metalSkinOriginalShader[1].name == "Brave/PlayerShader",
                "metal restore cache no longer owns temporary cosmic shader");
            Deliver(host, active, hostTexture, true);
            Check(final.shader.name == MetalSkinShaderName, "stale active packet cannot override metal");
            player.ClearOverrideShader();
            player.sprite.renderer.material.SetTexture("_EeveeTex", sourceTexture);
            host.remotePlayers[1].remoteMetalSkin = false;
            host.ApplyRemoteMetalSkin(1, sprite, false);
            Deliver(host, Sample(sender, player, sourceTexture), hostTexture, true);
            Check(final.shader.name == PlayerCosmicWire.EeveeShader && final.GetTexture("_EeveeTex") == hostTexture,
                "native metal restore followed by final cosmic restores texture");
            player.IsTemporaryEeveeForUnlock = false;
            Deliver(host, Sample(sender, player, sourceTexture), hostTexture, true);
            Check(final.shader.name == "Brave/PlayerShader", "temporary off restores original body");
            Check(final.GetTexture("_EeveeTex") == null, "temporary off removes owned texture");
            int terminalCount = sender.sent.Count;
            Time.unscaledTime += 0.1f;
            sender.TickPlayerCosmicSource();
            Check(sender.sent.Count == terminalCount, "unchanged terminal waits for heartbeat");
            byte[] restatedTerminal = Sample(sender, player, sourceTexture);
            Check(PlayerCosmicWire.ReadValidated(restatedTerminal).Flags == 0,
                "previously active source restates real terminal state");
            Deliver(host, restatedTerminal, hostTexture, true);
            host.ApplyRemoteMetalSkin(1, sprite, true);
            Check(final.shader.name == MetalSkinShaderName, "inactive normal metal consumer applies");
            host.ApplyRemoteMetalSkin(1, sprite, false);
            Check(final.shader.name == "Brave/PlayerShader", "inactive normal metal consumer restores");
            GameOptions.SupportsStencil = false;
            new PlayerController { sprite = sprite }.ClearOverrideShader();
            GameOptions.SupportsStencil = true;
            host.TickPlayerCosmicBodies();
            Check(final.shader.name == PlayerCosmicWire.NoStencilShader, "inactive standard body change is preserved");
            new ParadoxPortalController { CosmicTex = sourceTexture }.Interact(player);
            Deliver(host, Sample(sender, player, sourceTexture), hostTexture, true);
            Check(final.shader.name == PlayerCosmicWire.EeveeShader, "reactivation after standard body shader change");
            player.IsTemporaryEeveeForUnlock = false;
            Deliver(host, Sample(sender, player, sourceTexture), hostTexture, true);
            Check(final.shader.name == PlayerCosmicWire.NoStencilShader,
                "second activation restores latest standard body shader");
            new ParadoxPortalController { CosmicTex = sourceTexture }.Interact(player);
            Deliver(host, Sample(sender, player, sourceTexture), hostTexture, true);
            host.remotePlayers[1].remoteMetalSkin = true;
            host.ApplyRemoteMetalSkin(1, sprite, true);
            player.IsTemporaryEeveeForUnlock = false;
            Deliver(host, Sample(sender, player, sourceTexture), hostTexture, true);
            Check(final.shader.name == MetalSkinShaderName, "temporary exit during metal preserves native metal");
            host.remotePlayers[1].remoteMetalSkin = false;
            host.ApplyRemoteMetalSkin(1, sprite, false);
            host.TickPlayerCosmicBodies();
            Check(final.shader.name == PlayerCosmicWire.NoStencilShader,
                "metal ends after temporary exit without resurrecting cosmic");
            final.shader = ShaderCache.Acquire("Brave/PlayerShader");

            GameOptions.SupportsStencil = false;
            new ParadoxPortalController { CosmicTex = sourceTexture }.Interact(player);
            Check(player.sprite.renderer.material.shader.name == PlayerCosmicWire.NoStencilShader,
                "native SupportsStencil false branch");
            Deliver(host, Sample(sender, player, sourceTexture), hostTexture, true);
            Check(final.shader.name == PlayerCosmicWire.NoStencilShader, "NoStencil source reaches final body");
            GameOptions.SupportsStencil = true;
            player.ClearOverrideShader();
            player.sprite.renderer.material.SetTexture("_EeveeTex", sourceTexture);
            byte[] stencil = Sample(sender, player, sourceTexture);
            GameOptions.SupportsStencil = false;
            Deliver(host, stencil, hostTexture, true);
            Check(final.shader.name == PlayerCosmicWire.NoStencilShader, "recipient lacks stencil");
            GameOptions.SupportsStencil = true;
            host.TickPlayerCosmicBodies();
            Check(final.shader.name == PlayerCosmicWire.EeveeShader, "recipient stencil enabled preserves actual source");

            player.sprite.renderer.material.SetTexture("_EeveeTex", Texture("wrong same-name texture"));
            Deliver(host, Sample(sender, player, sourceTexture), hostTexture, true);
            Check(final.shader.name == "Brave/PlayerShader", "wrong actual Eevee binding is not canonical");
            player.portalEeveeTex = Texture("nebula_reducednoise");
            player.sprite.renderer.material.SetTexture("_EeveeTex", player.portalEeveeTex);
            Deliver(host, Sample(sender, player, sourceTexture), hostTexture, true);
            Check(final.shader.name == "Brave/PlayerShader", "same texture name does not establish canonical root");
            player.characterIdentity = PlayableCharacters.Eevee;
            player.IsTemporaryEeveeForUnlock = false;
            Deliver(host, Sample(sender, player, sourceTexture), hostTexture, true);
            Check(final.shader.name == "Brave/PlayerShader", "character nine alone is not temporary cosmic");
            player.characterIdentity = PlayableCharacters.Rogue;
            new ParadoxPortalController { CosmicTex = sourceTexture }.Interact(player);
            Deliver(host, Sample(sender, player, sourceTexture), hostTexture, true);
            host.ghostShips.Add(1);
            final.shader = ShaderCache.Acquire("Brave/PlayerPalettized");
            host.TickPlayerCosmicBodies();
            Check(final.shader.name == "Brave/PlayerPalettized", "ship shader priority");
            host.ghostShips.Remove(1);
            final.shader = ShaderCache.Acquire("Brave/PlayerShader");
            host.TickPlayerCosmicBodies();
            host.ghosts[1].Body = new tk2dBaseSprite { Library = "rat-transform" };
            host.TickPlayerCosmicBodies();
            Check(final.shader.name == "Brave/PlayerShader", "replaced body restored");
            Check(Body(host, 1).shader.name == PlayerCosmicWire.EeveeShader
                && host.ghosts[1].Body.Library == "rat-transform", "replacement keeps transformation and applies cosmic");
            Material replacement = Body(host, 1);
            host.ReleasePlayerCosmicBody(1);
            Check(replacement.shader.name == "Brave/PlayerShader", "body retirement restores material");
            host.TickPlayerCosmicBodies();
            Check(replacement.shader.name == PlayerCosmicWire.EeveeShader, "new body can reuse received root");
            host.ghosts[1].Body.renderer.material = new Material { shader = ShaderCache.Acquire("Brave/PlayerShader") };
            host.TickPlayerCosmicBodies();
            Check(replacement.shader.name == "Brave/PlayerShader" && replacement.GetTexture("_EeveeTex") == null,
                "replaced material restores original shader and texture");
            replacement = Body(host, 1);
            Check(replacement.shader.name == PlayerCosmicWire.EeveeShader
                && replacement.GetTexture("_EeveeTex") == hostTexture,
                "same body replacement material receives canonical cosmic");
            host.ClearPlayerCosmicSlot(1);
            Check(replacement.shader.name == "Brave/PlayerShader" && host.playerCosmicViews.Count == 0,
                "slot leave releases view and texture");
            Deliver(host, Sample(sender, player, sourceTexture), hostTexture, true);
            host.ClearPlayerCosmic();
            Check(Body(host, 1).shader.name == "Brave/PlayerShader" && host.playerCosmicLast == null,
                "floor/session cleanup releases view and resets restatement");

            var metalExitSender = new EtgMultiplayerPlugin { IsClient = true, mySlot = 1 };
            var metalExitHost = Observer(0, 1);
            var metalExitSource = new PlayerController { characterIdentity = PlayableCharacters.Rogue };
            Texture2D metalExitTexture = Texture("nebula_reducednoise");
            new ParadoxPortalController { CosmicTex = metalExitTexture }.Interact(metalExitSource);
            Deliver(metalExitHost, Sample(metalExitSender, metalExitSource, metalExitTexture),
                Texture("host metal-exit canonical"), true);
            tk2dBaseSprite metalExitBody = metalExitHost.ghosts[1].Body;
            Material metalExitMaterial = Body(metalExitHost, 1);
            Check(metalExitMaterial.shader.name == PlayerCosmicWire.EeveeShader, "metal-exit starts Cosmic active");
            metalExitHost.remotePlayers[1].remoteMetalSkin = true;
            metalExitHost.ApplyRemoteMetalSkin(1, metalExitBody, true);
            Check(metalExitMaterial.shader.name == MetalSkinShaderName
                && metalExitHost.metalSkinOriginalShader[1].name == PlayerCosmicWire.EeveeShader,
                "real metal writer captures Cosmic as temporary restore value");
            metalExitSource.IsTemporaryEeveeForUnlock = false;
            Deliver(metalExitHost, Sample(metalExitSender, metalExitSource, metalExitTexture),
                Texture("host metal-exit canonical"), true);
            Check(metalExitMaterial.shader.name == MetalSkinShaderName
                && metalExitHost.metalSkinOriginalShader[1].name == "Brave/PlayerShader",
                "Cosmic exit during metal rewrites native restore value to original base");
            metalExitHost.remotePlayers[1].remoteMetalSkin = false;
            metalExitHost.ApplyRemoteMetalSkin(1, metalExitBody, false);
            metalExitHost.TickPlayerCosmicBodies();
            Check(metalExitMaterial.shader.name == "Brave/PlayerShader"
                && !metalExitMaterial.HasProperty("_EeveeTex"),
                "metal off after Cosmic exit restores base without stale Cosmic");

            var changedBaseSender = new EtgMultiplayerPlugin { IsClient = true, mySlot = 1 };
            var changedBaseHost = Observer(0, 1);
            var changedBaseSource = new PlayerController { characterIdentity = PlayableCharacters.Rogue };
            Texture2D changedBaseTexture = Texture("nebula_reducednoise");
            new ParadoxPortalController { CosmicTex = changedBaseTexture }.Interact(changedBaseSource);
            Deliver(changedBaseHost, Sample(changedBaseSender, changedBaseSource, changedBaseTexture),
                Texture("host changed-base canonical"), true);
            tk2dBaseSprite changedBaseBody = changedBaseHost.ghosts[1].Body;
            Material changedBaseMaterial = Body(changedBaseHost, 1);
            Check(changedBaseMaterial.shader.name == PlayerCosmicWire.EeveeShader,
                "base-change sequence starts Cosmic active");
            changedBaseSource.IsTemporaryEeveeForUnlock = false;
            Deliver(changedBaseHost, Sample(changedBaseSender, changedBaseSource, changedBaseTexture),
                Texture("host changed-base canonical"), true);
            Check(changedBaseMaterial.shader.name == "Brave/PlayerShader",
                "first Cosmic off restores original base");
            GameOptions.SupportsStencil = false;
            new PlayerController { sprite = changedBaseBody }.ClearOverrideShader();
            GameOptions.SupportsStencil = true;
            new ParadoxPortalController { CosmicTex = changedBaseTexture }.Interact(changedBaseSource);
            Deliver(changedBaseHost, Sample(changedBaseSender, changedBaseSource, changedBaseTexture),
                Texture("host changed-base canonical"), true);
            Check(changedBaseMaterial.shader.name == PlayerCosmicWire.EeveeShader,
                "Cosmic reactivation uses standard path's current shader");
            changedBaseSource.IsTemporaryEeveeForUnlock = false;
            Deliver(changedBaseHost, Sample(changedBaseSender, changedBaseSource, changedBaseTexture),
                Texture("host changed-base canonical"), true);
            Check(changedBaseMaterial.shader.name == PlayerCosmicWire.NoStencilShader,
                "second Cosmic off restores latest native base shader");

            var hostSender = new EtgMultiplayerPlugin();
            var client = Observer(1, 0);
            Deliver(client, Sample(hostSender, player, sourceTexture), thirdTexture, false);
            Check(Body(client, 0).shader.name == PlayerCosmicWire.EeveeShader, "host operator to client observer");
            byte[] malformed = (byte[])active.Clone(); malformed[5] = 4;
            Check(!PlayerCosmicWire.Valid(malformed, ProtocolRevision), "invalid slot rejected at boundary");
            malformed = (byte[])active.Clone(); malformed[6] = 254;
            Check(!PlayerCosmicWire.Valid(malformed, ProtocolRevision), "wrong wire revision rejected");
            Check(!PlayerCosmicWire.Valid(new byte[3], ProtocolRevision), "truncated packet rejected");
            host.currentEnvelopeBinding = 12;
            host.HandlePlayerCosmicUplink(active, host.remotePlayers[1]);
            Check(host.playerCosmicViews.Count == 0, "mismatched authenticated binding not ingested");
        }

        public static int Main()
        {
            try { Cases(); Console.WriteLine("PASS PlayerCosmic source-to-wire-to-final-body checks=" + checks); return 0; }
            catch (Exception error) { Console.WriteLine(error.Message); return 1; }
        }
    }
}
