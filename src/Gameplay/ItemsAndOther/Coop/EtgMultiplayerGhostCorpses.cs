using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const string GhostCorpseMarkerPrefix = "etgm-minimap-corpse";
        private static readonly Color GhostCorpseMarkerColor = new Color(0.65f, 0.65f, 0.65f, 0.55f);

        private sealed class GhostCorpseView
        {
            public Guid identity;
            public int deaths;
            public int floor;
            public int slot;
            public GameObject corpse;
            public GameObject marker;
            public tk2dBaseSprite sprite;
            public Dungeonator.RoomHandler room;
            public Vector2 anchor;
            public bool hasDeathFrame;
        }

        private sealed class GhostCorpseState
        {
            public readonly Dictionary<int, GhostCorpseView> ghostCorpseViews =
                new Dictionary<int, GhostCorpseView>();
            public readonly List<int> scratchGhostCorpseLive = new List<int>();
            public readonly List<int> scratchGhostCorpseStale = new List<int>();
        }

        private readonly GhostCorpseState ghostCorpseState = new GhostCorpseState();
        private void TickGhostCorpses()
        {
            if (!sessionStarted || !GameManager.HasInstance || GameManager.Instance.IsLoadingLevel
                || GameManager.Instance.IsFoyer || gameOverRequested || settlementPending || settlementFinalized)
            {
                ClearGhostCorpses();
                return;
            }

            GameManager gm = GameManager.Instance;
            Minimap minimap = Minimap.Instance;
            int floor = IsClient ? myFloor : hostFloorCounter;
            ghostCorpseState.scratchGhostCorpseLive.Clear();

            int localSlot = IsClient ? mySlot : 0;
            if (localDowned && gm.PrimaryPlayer != null && (!IsClient || mySlot > 0))
            {
                PlayerController local = gm.PrimaryPlayer;
                PlayerSpaceshipController spaceship = local as PlayerSpaceshipController;
                tk2dSpriteAnimation library = spaceship != null ? spaceship.TimefallCorpseLibrary
                    : local.spriteAnimator.Library;
                Vector2 localHitboxOffset = local.specRigidbody.GetUnitCenter(ColliderType.HitBox)
                    - (Vector2)local.transform.position;
                CoopLife localLife;
                Vector2 anchor = coopLives.TryGetValue(localSlot, out localLife)
                    && localLife.identity == participantId && localLife.deaths == localVitals.deaths
                    && localLife.anchorFloor == floor ? localLife.anchor : localDownAnchor;
                GhostCorpseView localView = EnsureGhostCorpse(localSlot, participantId,
                    localVitals.deaths, floor, local.sprite, local.transform.position, library,
                    local.UseArmorlessAnim ? "death_coop_armorless" : "death_coop",
                    anchor, localHitboxOffset);
                if (localView != null)
                {
                    DriveGhostCorpse(localView, minimap);
                    ghostCorpseState.scratchGhostCorpseLive.Add(localSlot);
                }
            }

            foreach (KeyValuePair<int, Peer> kv in remotePlayers)
            {
                Peer peer = kv.Value;
                CoopLife life;
                PlayerVitals vitals;
                if (!CoopSlotConnected(peer.assignedSlot) || !peer.hasPos || !peer.hasIdentity
                    || peer.floor != floor || !RemotePoseFresh(peer)
                    || !coopLives.TryGetValue(peer.assignedSlot, out life)
                    || life.identity != peer.participantId || life.anchorFloor != floor
                    || !LifeIsDown(life.phase)
                    || !playerVitals.TryGetValue(peer.assignedSlot, out vitals)) continue;
                GameObject ghost;
                if (!ghosts.TryGetValue(kv.Key, out ghost) || ghost == null) continue;
                tk2dBaseSprite body = BodySpriteFor(kv.Key, ghost);
                if (body == null) continue;
                if (peer.remoteCorpseDeaths != life.deaths || peer.remoteCorpseFloor != life.anchorFloor
                    || (peer.remoteCorpseFlags & DeathPresentationDowned) == 0) continue;
                GhostCostume costume;
                ghostCostumes.TryGetValue(peer.assignedSlot, out costume);
                tk2dSpriteAnimation library = costume == null ? null
                    : (peer.remoteCorpseFlags & DeathPresentationShip) != 0
                    ? costume.shipCorpseLibrary
                    : (peer.remoteCorpseFlags & DeathPresentationAltCostume) != 0
                        ? costume.altLibrary : costume.baseLibrary;
                GhostCorpseView view = EnsureGhostCorpse(peer.assignedSlot, life.identity,
                    life.deaths, life.anchorFloor, body, ghost.transform.position,
                    library, (peer.remoteCorpseFlags & DeathPresentationArmorless) != 0
                        ? "death_coop_armorless" : "death_coop",
                    life.anchor, vitals.hitboxOffset);
                if (view == null) continue;
                DriveGhostCorpse(view, minimap);
                ghostCorpseState.scratchGhostCorpseLive.Add(peer.assignedSlot);
            }

            if (ghostCorpseState.ghostCorpseViews.Count != ghostCorpseState.scratchGhostCorpseLive.Count)
            {
                ghostCorpseState.scratchGhostCorpseStale.Clear();
                foreach (KeyValuePair<int, GhostCorpseView> pair in ghostCorpseState.ghostCorpseViews)
                    if (!ghostCorpseState.scratchGhostCorpseLive.Contains(pair.Key)) ghostCorpseState.scratchGhostCorpseStale.Add(pair.Key);
                for (int index = 0; index < ghostCorpseState.scratchGhostCorpseStale.Count; index++)
                    ReleaseGhostCorpse(ghostCorpseState.scratchGhostCorpseStale[index]);
            }
        }

        private GhostCorpseView EnsureGhostCorpse(int slot, Guid identity, int deaths, int floor,
            tk2dBaseSprite body, Vector3 bodyRootPosition, tk2dSpriteAnimation library,
            string clipName, Vector2 anchor, Vector2 hitboxOffset)
        {
            tk2dSpriteAnimationClip clip = library != null ? library.GetClipByName(clipName) : null;
            tk2dSpriteAnimationFrame frame = clip != null && clip.frames != null && clip.frames.Length > 0
                ? clip.frames[clip.frames.Length - 1] : null;
            GhostCorpseView view;
            if (ghostCorpseState.ghostCorpseViews.TryGetValue(slot, out view) && view.corpse != null
                && view.identity == identity && view.deaths == deaths && view.floor == floor
                && (view.anchor - anchor).sqrMagnitude <= 0.01f)
            {
                if (!view.hasDeathFrame && frame != null && frame.spriteCollection != null)
                {
                    view.sprite.SetSprite(frame.spriteCollection, frame.spriteId);
                    view.hasDeathFrame = true;
                }
                return view;
            }
            ReleaseGhostCorpse(slot);
            if (body == null) return null;

            GameObject prefab = BraveResources.Load("Global Prefabs/PlayerCorpse") as GameObject;
            tk2dBaseSprite prefabSprite = prefab != null ? prefab.GetComponent<tk2dBaseSprite>() : null;
            Dungeonator.RoomHandler room = anchor.GetAbsoluteRoom();
            if (prefabSprite == null || room == null) return null;

            tk2dSpriteCollectionData collection = frame != null && frame.spriteCollection != null
                ? frame.spriteCollection : body.Collection;
            int spriteId = frame != null ? frame.spriteId : body.spriteId;

            Vector3 offset = body.transform.position - bodyRootPosition
                - new Vector3(hitboxOffset.x, hitboxOffset.y, 0f);

            GameObject corpse = new GameObject("etgm-player-corpse" + slot);
            corpse.AddComponent<MeshRenderer>();
            corpse.AddComponent<MeshFilter>();
            tk2dSprite sprite = corpse.AddComponent<tk2dSprite>();
            sprite.Collection = collection;
            sprite.spriteId = spriteId;
            sprite.scale = body.scale;
            sprite.color = prefabSprite.color;
            sprite.Build();
            corpse.layer = LayerMask.NameToLayer("FG_Nonsense");
            DepthLookupManager.AssignRendererToSortingLayer(sprite.renderer,
                DepthLookupManager.GungeonSortingLayer.PLAYFIELD);
            corpse.transform.position = new Vector3(anchor.x + offset.x, anchor.y + offset.y,
                body.transform.position.z);
            sprite.HeightOffGround = -3.5f;
            sprite.UpdateZDepth();

            view = new GhostCorpseView();
            view.identity = identity;
            view.deaths = deaths;
            view.floor = floor;
            view.slot = slot;
            view.corpse = corpse;
            view.sprite = sprite;
            view.room = room;
            view.anchor = anchor;
            view.hasDeathFrame = frame != null && frame.spriteCollection != null;
            ghostCorpseState.ghostCorpseViews[slot] = view;
            return view;
        }

        private void DriveGhostCorpse(GhostCorpseView view, Minimap minimap)
        {
            bool visible = view.room.IsVisible;
            if (view.sprite.renderer.enabled != visible) view.sprite.renderer.enabled = visible;
            if (minimap == null)
            {
                ReleaseGhostCorpseMarker(view);
                return;
            }
            if (view.marker == null)
            {
                GameObject prefab = MinimapIconPrefabFor(view.slot);
                if (prefab == null) return;
                view.marker = UnityEngine.Object.Instantiate(prefab, minimap.transform.position,
                    Quaternion.identity);
                view.marker.name = GhostCorpseMarkerPrefix + view.slot;
                view.marker.transform.parent = minimap.transform;
                tk2dBaseSprite sprite = MarkerSprite(view.marker);
                if (sprite != null && sprite.renderer != null)
                    sprite.renderer.sortingLayerName = "Foreground";
            }
            ApplyMinimapMarker(view.marker, minimap, view.anchor, GhostCorpseMarkerColor,
                visible && !view.room.PreventMinimapUpdates);
        }

        private static void ReleaseGhostCorpseMarker(GhostCorpseView view)
        {
            if (view.marker != null) UnityEngine.Object.Destroy(view.marker);
            view.marker = null;
        }

        private void ReleaseGhostCorpse(int slot)
        {
            GhostCorpseView view;
            if (!ghostCorpseState.ghostCorpseViews.TryGetValue(slot, out view)) return;
            ghostCorpseState.ghostCorpseViews.Remove(slot);
            if (view.corpse != null) UnityEngine.Object.Destroy(view.corpse);
            ReleaseGhostCorpseMarker(view);
        }

        private void ClearGhostCorpses()
        {
            ghostCorpseState.scratchGhostCorpseStale.Clear();
            foreach (KeyValuePair<int, GhostCorpseView> kv in ghostCorpseState.ghostCorpseViews)
                ghostCorpseState.scratchGhostCorpseStale.Add(kv.Key);
            for (int index = 0; index < ghostCorpseState.scratchGhostCorpseStale.Count; index++)
                ReleaseGhostCorpse(ghostCorpseState.scratchGhostCorpseStale[index]);
        }

        static partial void OnTeleportedObstacleReinitialized(SpeculativeRigidbody obstacle)
        {
            TeleportOverlapGhost.RegisterTeleportedObstaclePlayerGhost(obstacle);
        }

        static partial void OnDrillObstacleReinitialized(SpeculativeRigidbody obstacle)
        {
            TeleportOverlapGhost.RegisterTeleportedObstaclePlayerGhost(obstacle);
        }

        static partial void OnChallengeObstacleReinitialized(SpeculativeRigidbody obstacle)
        {
            TeleportOverlapGhost.RegisterTeleportedObstaclePlayerGhost(obstacle);
        }

        static partial void OnNpcBlocknerObstacleReinitialized(object obstacle)
        {
            TeleportOverlapGhost.RegisterTeleportedObstaclePlayerGhost(obstacle as SpeculativeRigidbody);
        }

        static partial void OnForgeHammerObstacleReinitialized(SpeculativeRigidbody obstacle)
        {
            TeleportOverlapGhost.RegisterTeleportedObstaclePlayerGhost(obstacle);
        }

        static partial void OnChallengeZoneBoxReinitialized(object obstacle)
        {
            TeleportOverlapGhost.RegisterTeleportedObstaclePlayerGhost(obstacle as SpeculativeRigidbody);
        }

        static partial void OnGunSoulWorldObstacleReinitialized(object obstacle)
        {
            TeleportOverlapGhost.RegisterTeleportedObstaclePlayerGhost(obstacle as SpeculativeRigidbody);
        }

        static partial void OnPastSceneObstacleReinitialized(object obstacle)
        {
            TeleportOverlapGhost.RegisterTeleportedObstaclePlayerGhost(obstacle as SpeculativeRigidbody);
        }

        static partial void OnNpcShopKeeperReenabled(object obstacle)
        {
            TeleportOverlapGhost.RegisterTeleportedObstaclePlayerGhost(obstacle as SpeculativeRigidbody);
        }

        static partial void OnHeroSacrificePlayerRestored(object playerBody)
        {
            TeleportOverlapGhost.RegisterTeleportedPlayerObstacleGhost(playerBody as SpeculativeRigidbody);
        }

        static partial void OnCoopPastDuelPlayerRestored(object playerBody)
        {
            TeleportOverlapGhost.RegisterTeleportedPlayerObstacleGhost(playerBody as SpeculativeRigidbody);
        }

        static partial void OnTeleportedPlayerReinitialized(SpeculativeRigidbody playerBody)
        {
            TeleportOverlapGhost.RegisterTeleportedPlayerObstacleGhost(playerBody);
        }

        // The existing WarpToPoint and Reinitialize Harmony postfixes call this entry directly.
        internal static void RegisterTeleportedPlayerObstacleGhost(SpeculativeRigidbody playerBody)
        {
            TeleportOverlapGhost.RegisterTeleportedPlayerObstacleGhost(playerBody);
        }
    }
}
