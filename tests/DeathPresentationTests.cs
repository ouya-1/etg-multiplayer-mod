using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class Peer
        {
            public int assignedSlot = 1, floor = 4;
            public bool hasPos = true, hasIdentity = true, remoteMetalSkin, remoteHollow;
            public Guid participantId = Guid.NewGuid();
            public byte charIdentity, remoteCorpseFlags;
            public int remoteCorpseDeaths = -1, remoteCorpseFloor = -1;
        }
        private sealed class CoopLife
        {
            public Guid identity;
            public int deaths = 1, anchorFloor = 4, phase = 1;
            public Vector2 anchor = new Vector2(10, 20);
        }
        private sealed class PlayerVitals { public int deaths = 1; public Vector2 hitboxOffset; }
        private bool sessionStarted = true, gameOverRequested, settlementPending, settlementFinalized, localDowned, IsClient;
        private int myFloor = 4, hostFloorCounter = 4, mySlot;
        private Guid participantId = Guid.NewGuid();
        private readonly PlayerVitals localVitals = new PlayerVitals();
        private Vector2 localDownAnchor = new Vector2(10, 20);
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, CoopLife> coopLives = new Dictionary<int, CoopLife>();
        private readonly Dictionary<int, PlayerVitals> playerVitals = new Dictionary<int, PlayerVitals>();
        private readonly Dictionary<int, GameObject> ghosts = new Dictionary<int, GameObject>();
        private readonly Dictionary<int, GhostCostume> ghostCostumes = new Dictionary<int, GhostCostume>();
        private readonly Dictionary<int, RemotePresentation> remotePresentations = new Dictionary<int, RemotePresentation>();
        private readonly Dictionary<int, double> lastFlashDamage = new Dictionary<int, double>();
        private readonly Dictionary<int, Shader> metalSkinOriginalShader = new Dictionary<int, Shader>();
        private readonly Dictionary<int, bool> metalSkinLast = new Dictionary<int, bool>();
        private readonly Dictionary<int, float> hideSince = new Dictionary<int, float>();
        private const int PresReasonCount = 6;
        private const byte ProtocolRevision = WireProtocol.Revision;
        private long presentationDownedGreyFrames, presentationDownedGunHidden;
        private static bool CoopSlotConnected(int slot) { return true; }
        private static bool RemotePoseFresh(Peer peer) { return true; }
        private static bool LifeIsDown(int phase) { return phase == 1; }
        private static tk2dBaseSprite BodySpriteFor(int key, GameObject ghost) { return ghost.GetComponent<tk2dBaseSprite>(); }
        private static tk2dSpriteAnimator FindBodyAnimator(GameObject ghost) { return ghost.GetComponent<tk2dSpriteAnimator>(); }
        private static GameObject MinimapIconPrefabFor(int slot) { return null; }
        private static tk2dBaseSprite MarkerSprite(GameObject marker) { return marker.GetComponent<tk2dBaseSprite>(); }
        private static void ApplyMinimapMarker(GameObject marker, Minimap minimap, Vector2 anchor, Color color, bool visible) { }
        private static void ApplyRemoteMetalSkin(int slot, tk2dBaseSprite body, bool active) { }
        private static void SetRemoteOutlineVisible(int slot, bool visible) { }
        private static void ApplyScarfVisibility(int slot, bool visible) { }
        private static bool SetRemoteGunVisible(Peer peer, GameObject ghost, bool visible) { return false; }
        private void ReleasePlayerCosmicBody(int slot) { }
        private static void ReleaseScarfMesh(int slot) { }
        private static void ReleaseRemoteOutline(int slot, string reason, bool destroy) { }

        private static int checks, failures, errors;
        private static void Check(bool value, string name)
        {
            checks++;
            if (!value) failures++;
            Console.WriteLine((value ? "PASS " : "FAIL ") + name);
        }
        private static void Case(string name, Action action)
        {
            try { action(); }
            catch (Exception exception) { errors++; Console.WriteLine("ERROR " + name + " " + exception); }
            UnityEngine.Object.Flush();
        }
        private static tk2dSprite Body(string name)
        {
            GameObject root = new GameObject(name);
            tk2dSprite body = root.AddComponent<tk2dSprite>();
            body.spriteId = 999;
            body.renderer.material.SetVector("_SpecialFlags", new Vector4(1, 2, 0, 4));
            root.AddComponent<tk2dSpriteAnimator>().Library = Library(77, 78);
            return body;
        }
        private static tk2dSpriteAnimation Library(int normal, int armorless)
        {
            tk2dSpriteAnimation library = new tk2dSpriteAnimation();
            foreach (string clipName in new[] { "death_coop", "death_coop_armorless" })
                library.clips[clipName] = new tk2dSpriteAnimationClip { frames = new[] {
                    new tk2dSpriteAnimationFrame { spriteCollection = new tk2dSpriteCollectionData(), spriteId = 1 },
                    new tk2dSpriteAnimationFrame { spriteCollection = new tk2dSpriteCollectionData(), spriteId = clipName == "death_coop" ? normal : armorless }
                } };
            return library;
        }
        private static PlayerController Player(tk2dSprite body, bool ship, bool armorless)
        {
            PlayerController player = ship ? (PlayerController)body.gameObject.AddComponent<PlayerSpaceshipController>()
                : body.gameObject.AddComponent<PlayerController>();
            player.sprite = body;
            player.spriteAnimator = body.GetComponent<tk2dSpriteAnimator>();
            player.UseArmorlessAnim = armorless;
            if (ship) ((PlayerSpaceshipController)player).TimefallCorpseLibrary = Library(40, 41);
            return player;
        }
        private byte[] Sample(PlayerController player, int floor)
        {
            GameManager.Instance.PrimaryPlayer = player;
            byte[] packet = BuildPlayerStatePacket(1, new Vector3(), 0, 0, 0, 128, (ushort)floor, 2, 3);
            packet[WeaponFooterOffset] = ProtocolRevision;
            SendPresentationSlice(packet);
            RoomFootprintWire.Write(packet, new RoomFootprint());
            return packet;
        }
        private static List<tk2dSprite> Images(PlayerShotAfterImage trail)
        {
            List<tk2dSprite> images = new List<tk2dSprite>();
            if (trail == null) return images;
            foreach (GameObject root in GameObject.all)
                if (root != null && root.transform.parent == trail.transform && root.GetComponent<tk2dSprite>() != null)
                    images.Add(root.GetComponent<tk2dSprite>());
            return images;
        }
        private static PlayerShotAfterImage Trail(RemotePresentation state)
        {
            FieldInfo field = state.GetType().GetField("hollowTrail");
            return field == null ? null : (PlayerShotAfterImage)field.GetValue(state);
        }
        private static void Step(PlayerShotAfterImage trail, float delta)
        {
            if (trail == null) return;
            BraveTime.DeltaTime = delta;
            typeof(PlayerShotAfterImage).GetMethod("LateUpdate", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(trail, null);
        }
        private static void Wire()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            PlayerController player = Player(Body("sender"), true, true);
            player.IsDarkSoulsHollow = true;
            player.IsUsingAlternateCostume = true;
            plugin.localDowned = true;
            plugin.localVitals.deaths = 7;
            byte[] packet = plugin.Sample(player, 4);
            Peer peer = new Peer();
            plugin.ReceivePresentationSlice(peer, packet);
            Check(peer.remoteHollow && peer.remoteCorpseFlags == 31 && peer.remoteCorpseDeaths == 7 && peer.remoteCorpseFloor == 4,
                "wire-hollow-corpse-facts-same-sample");
            Check(ValidPoseSlice(packet), "wire-valid-absent-footprint-with-tail");
            RoomFootprintWire.Write(packet, new RoomFootprint { Present = true, MinX = 1, MinY = 2, MaxX = 3, MaxY = 4 });
            Check(ValidPoseSlice(packet), "wire-valid-present-footprint-with-tail");
            byte[] shortPacket = new byte[packet.Length - 1];
            Array.Copy(packet, shortPacket, shortPacket.Length);
            byte[] longPacket = new byte[packet.Length + 1];
            Array.Copy(packet, longPacket, packet.Length);
            Check(!ValidPoseSlice(shortPacket) && !ValidPoseSlice(longPacket), "wire-exact-outer-length");
            Check(WireProtocol.Revision == 255, "wire-byte-remains-255");
            player.IsDarkSoulsHollow = false;
            plugin.localDowned = false;
            plugin.ReceivePresentationSlice(peer, plugin.Sample(player, 5));
            Check(!peer.remoteHollow && (peer.remoteCorpseFlags & 8) == 0 && peer.remoteCorpseFloor == 5,
                "wire-retrieval-and-floor-update");
        }
        private static void Hollow()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            Peer peer = new Peer { remoteHollow = true };
            tk2dSprite body = Body("hollow");
            RemotePresentation state = plugin.PresentationFor(1);
            plugin.ApplyPresentation(1, body.gameObject, peer, state, true, false, true, true);
            Vector4 flags = body.renderer.material.GetVector("_SpecialFlags");
            Check(flags.x == 1 && flags.y == 2 && flags.z == 1 && flags.w == 4, "hollow-preserves-other-shader-flags");
            PlayerShotAfterImage trail = Trail(state);
            Check(trail != null, "hollow-creates-shared-trail");
            if (trail == null) return;
            body.transform.position = new Vector3(.06f, 0, 0);
            Step(trail, .025f);
            Check(Images(trail).Count == 0, "hollow-waits-50ms");
            Step(trail, .025f);
            List<tk2dSprite> images = Images(trail);
            Check(images.Count == 1, "hollow-motion-threshold");
            if (images.Count == 0) return;
            tk2dSprite image = images[0];
            Material material = image.renderer.material;
            Color color = material.colors["_DashColor"];
            Check(material.shader.name == "Brave/Internal/DownwellAfterImage" && color == new Color(0, .44140625f, .55859375f)
                && material.floats["_EmissivePower"] == 0 && image.Collection == body.Collection && image.spriteId == body.spriteId
                && image.HeightOffGround == -2 && material != body.renderer.material, "hollow-shader-color-sprite-height");
            Step(trail, .15f);
            Check(Math.Abs(material.floats["_Opacity"] - .5f) < .001f, "hollow-300ms-fade");
            Step(trail, 0);
            Check(Math.Abs(material.floats["_Opacity"] - .5f) < .001f, "hollow-pause-keeps-opacity");
            peer.remoteHollow = false;
            plugin.ApplyPresentation(1, body.gameObject, peer, state, true, false, false, true);
            body.transform.position = new Vector3(10, 0, 0);
            Step(trail, .05f);
            Check(body.renderer.material.GetVector("_SpecialFlags").z == 0 && Images(trail).Count == 1,
                "hollow-retrieval-stops-emission-restores-z");
            Step(trail, .11f);
            UnityEngine.Object.Flush();
            Check(trail == null && image == null && material == null, "hollow-retrieval-releases-pool");
        }
        private static void ReplacementAndLeave()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            Peer peer = new Peer { remoteHollow = true };
            tk2dSprite first = Body("first");
            RemotePresentation state = plugin.PresentationFor(1);
            plugin.ApplyPresentation(1, first.gameObject, peer, state, true, false, false, true);
            PlayerShotAfterImage oldTrail = Trail(state);
            first.transform.position = new Vector3(1, 0, 0);
            Step(oldTrail, .05f);
            tk2dSprite second = Body("second");
            plugin.ApplyPresentation(1, second.gameObject, peer, state, true, false, false, true);
            UnityEngine.Object.Flush();
            PlayerShotAfterImage current = Trail(state);
            Check(oldTrail == null && current != null && first.renderer.material.GetVector("_SpecialFlags").z == 0
                && second.renderer.material.GetVector("_SpecialFlags").z == 1, "hollow-body-replacement");
            if (current == null) return;
            second.transform.position = new Vector3(1, 0, 0);
            Step(current, .05f);
            List<tk2dSprite> images = Images(current);
            Material oldMaterial = second.renderer.material;
            second.renderer.sharedMaterial = new Material();
            plugin.ApplyPresentation(1, second.gameObject, peer, state, true, false, false, true);
            Check(oldMaterial.GetVector("_SpecialFlags").z == 0 && second.renderer.material.GetVector("_SpecialFlags").z == 1,
                "hollow-material-replacement");
            plugin.ReleasePresentation(1);
            UnityEngine.Object.Flush();
            Check(current == null && images.TrueForAll(delegate(tk2dSprite sprite) { return sprite == null; })
                && !plugin.remotePresentations.ContainsKey(1) && second.renderer.material.GetVector("_SpecialFlags").z == 0,
                "hollow-leave-releases-pool-and-material");
            Check(Material.owned.TrueForAll(delegate(Material material) { return material == null; }), "hollow-no-owned-shadow-materials-left");
        }
        private static void HiddenAndMissingShader()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            Peer peer = new Peer { remoteHollow = true };
            tk2dSprite body = Body("hidden");
            body.renderer.material.specialFlags = false;
            RemotePresentation state = plugin.PresentationFor(1);
            plugin.ApplyPresentation(1, body.gameObject, peer, state, false, false, false, true);
            Check(Trail(state) == null, "hollow-hidden-no-new-pool");
            plugin.ApplyPresentation(1, body.gameObject, peer, state, true, false, false, true);
            PlayerShotAfterImage trail = Trail(state);
            Check(trail != null && body.renderer.material.GetVector("_SpecialFlags").z == 0, "hollow-missing-shader-still-trails");
            plugin.ApplyPresentation(1, body.gameObject, peer, state, false, false, false, true);
            Step(trail, .31f);
            UnityEngine.Object.Flush();
            Check(trail == null, "hollow-hidden-drains-pool");
            plugin.ReleasePresentation(1);
        }
        private static void Corpse(bool ship, bool armorless, bool alternate)
        {
            EtgMultiplayerPlugin local = new EtgMultiplayerPlugin();
            EtgMultiplayerPlugin remote = new EtgMultiplayerPlugin();
            tk2dSprite body = Body("local-corpse");
            PlayerController player = Player(body, ship, armorless);
            player.IsUsingAlternateCostume = alternate;
            player.spriteAnimator.Library = alternate ? Library(30, 31) : Library(20, 21);
            GameManager.Instance.PrimaryPlayer = player;
            local.localDowned = true;
            local.TickGhostCorpses();
            Peer peer = new Peer();
            remote.remotePlayers[1] = peer;
            remote.playerVitals[1] = new PlayerVitals();
            remote.coopLives[1] = new CoopLife { identity = peer.participantId };
            remote.ghosts[1] = Body("remote-corpse").gameObject;
            remote.ghostCostumes[1] = new GhostCostume {
                baseLibrary = Library(20, 21), altLibrary = Library(30, 31)
            };
            SetShipLibrary(remote.ghostCostumes[1], Library(40, 41));
            remote.TickGhostCorpses();
            string kind = ship ? "ship" : alternate ? "alternate" : armorless ? "armorless" : "normal";
            Check(remote.ghostCorpseViews.Count == 0, "corpse-life-before-pose-" + kind);
            remote.ReceivePresentationSlice(peer, local.Sample(player, 4));
            remote.TickGhostCorpses();
            int expected = ship ? 40 : alternate ? 30 : 20;
            if (armorless) expected++;
            Check(local.ghostCorpseViews.ContainsKey(0) && remote.ghostCorpseViews.ContainsKey(1)
                && local.ghostCorpseViews[0].sprite.spriteId == expected && remote.ghostCorpseViews[1].sprite.spriteId == expected,
                "corpse-matching-final-frame-" + kind);
            if (remote.ghostCorpseViews.ContainsKey(1))
            {
                GhostCorpseView frozen = remote.ghostCorpseViews[1];
                remote.ghosts[1].transform.position = new Vector3(500, 500, 0);
                remote.TickGhostCorpses();
                Check(ReferenceEquals(frozen, remote.ghostCorpseViews[1]) && frozen.anchor.x == 10,
                    "corpse-episode-frozen-" + kind);
            }
            local.ClearGhostCorpses(); remote.ClearGhostCorpses();
        }
        private static void SetShipLibrary(GhostCostume costume, tk2dSpriteAnimation library)
        {
            FieldInfo field = costume.GetType().GetField("shipCorpseLibrary");
            if (field != null) field.SetValue(costume, library);
        }
        private static void MissingAndReordered()
        {
            EtgMultiplayerPlugin sender = new EtgMultiplayerPlugin { localDowned = true };
            PlayerController player = Player(Body("sender-missing"), false, true);
            EtgMultiplayerPlugin remote = new EtgMultiplayerPlugin();
            Peer peer = new Peer();
            remote.remotePlayers[1] = peer;
            remote.playerVitals[1] = new PlayerVitals();
            remote.ghosts[1] = Body("missing").gameObject;
            remote.ReceivePresentationSlice(peer, sender.Sample(player, 4));
            remote.TickGhostCorpses();
            Check(remote.ghostCorpseViews.Count == 0, "corpse-pose-before-life-waits");
            remote.coopLives[1] = new CoopLife { identity = peer.participantId };
            remote.TickGhostCorpses();
            Check(remote.ghostCorpseViews.ContainsKey(1) && remote.ghostCorpseViews[1].sprite.spriteId == 999,
                "corpse-missing-library-preserves-body-fallback");
            GhostCorpseView provisional;
            remote.ghostCorpseViews.TryGetValue(1, out provisional);
            remote.ghostCostumes[1] = new GhostCostume { baseLibrary = Library(50, 51) };
            remote.TickGhostCorpses();
            Check(remote.ghostCorpseViews.ContainsKey(1) && remote.ghostCorpseViews[1].sprite.spriteId == 51,
                "corpse-resource-retry");
            Check(ReferenceEquals(provisional, remote.ghostCorpseViews[1]), "corpse-resource-retry-keeps-anchor-object");
            remote.coopLives[1].deaths = 2;
            remote.TickGhostCorpses();
            Check(remote.ghostCorpseViews.Count == 0, "corpse-new-death-rejects-previous-pose");
            sender.localVitals.deaths = 2;
            remote.ReceivePresentationSlice(peer, sender.Sample(player, 4));
            remote.TickGhostCorpses();
            Check(remote.ghostCorpseViews.ContainsKey(1) && remote.ghostCorpseViews[1].deaths == 2,
                "corpse-new-death-accepts-current-pose");
            remote.coopLives[1].phase = 0;
            remote.TickGhostCorpses();
            Check(remote.ghostCorpseViews.Count == 0, "corpse-revival-removes-view");
            tk2dSprite body = Body("missing-frame");
            tk2dSpriteAnimation empty = new tk2dSpriteAnimation();
            GhostCorpseView missing = remote.EnsureGhostCorpse(2, Guid.NewGuid(), 3, 4, body, body.transform.position, empty,
                "death_coop", new Vector2(), new Vector2());
            Check(missing != null && missing.sprite.spriteId == body.spriteId, "corpse-missing-clip-fallback");
            empty.clips["death_coop"] = new tk2dSpriteAnimationClip { frames = new tk2dSpriteAnimationFrame[0] };
            GhostCorpseView emptyView = remote.EnsureGhostCorpse(2, Guid.NewGuid(), 3, 4, body, body.transform.position, empty,
                "death_coop", new Vector2(), new Vector2());
            Check(emptyView != null && emptyView.sprite.spriteId == body.spriteId, "corpse-empty-clip-fallback");
            remote.ClearGhostCorpses();
        }
        public static int Main()
        {
            BraveResources.CorpsePrefab = Body("corpse-prefab").gameObject;
            Case("wire", Wire);
            Case("hollow", Hollow);
            Case("replacement", ReplacementAndLeave);
            Case("hidden", HiddenAndMissingShader);
            Case("normal", delegate { Corpse(false, false, false); });
            Case("armorless", delegate { Corpse(false, true, false); });
            Case("alternate", delegate { Corpse(false, true, true); });
            Case("ship", delegate { Corpse(true, false, false); });
            Case("missing-reordered", MissingAndReordered);
            Console.WriteLine("DEATH_PRESENTATION checks=" + checks + " failures=" + failures + " errors=" + errors);
            return errors > 0 ? 2 : failures > 0 ? 1 : 0;
        }
    }
}
