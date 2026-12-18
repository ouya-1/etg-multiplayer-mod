using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static readonly Color GhostFormColor = new Color(0.65f, 0.65f, 0.65f, 1f);
        private const float GhostMovementMultiplier = 1.5f;
        private static readonly FieldInfo GhostChargedColorField = AccessTools.Field(typeof(PlayerController), "m_ghostChargedColor");
        private static readonly FieldInfo GhostUnchargedColorField = AccessTools.Field(typeof(PlayerController), "m_ghostUnchargedColor");
        private static readonly FieldInfo GhostCommandedDirectionField = AccessTools.Field(typeof(PlayerController), "m_playerCommandedDirection");
        private static readonly FieldInfo GhostMovementModifiersField = AccessTools.Field(typeof(GameActor), "MovementModifiers");
        private static readonly FieldInfo GhostQueuedAnimationField = AccessTools.Field(typeof(PlayerController), "m_handlingQueuedAnimation");
        private PlayerController ghostFormPlayer;
        private Color ghostSavedChargedColor, ghostSavedUnchargedColor, ghostSavedFlatColor;
        private float ghostSavedShaderFlag;
        private float localGhostSpeed { get { return localRecoveryVitals.GhostSpeed; } }

        private static float ComputeLocalGhostSpeed(PlayerController player)
        {
            if (player == null || player.stats == null) return 7f * GhostMovementMultiplier;
            float speed = player.stats.MovementSpeed;
            if (!player.IsInCombat && GameManager.Options.IncreaseSpeedOutOfCombat)
            {
                bool nearMimic = false;
                if (StaticReferenceManager.AllEnemies != null)
                    foreach (AIActor enemy in StaticReferenceManager.AllEnemies)
                        if (enemy != null && enemy.IsMimicEnemy && !enemy.IsGone
                            && (enemy.healthHaver == null || !enemy.healthHaver.IsDead)
                            && Vector2.Distance(enemy.CenterPosition, player.CenterPosition) < 40f)
                        { nearMimic = true; break; }
                if (!nearMimic) speed *= 1.5f;
            }
            Vector2 voluntary = Vector2.right * speed;
            Vector2 involuntary = Vector2.zero;
            GameActor.MovementModifier modifiers = GhostMovementModifiersField != null
                ? (GameActor.MovementModifier)GhostMovementModifiersField.GetValue(player) : null;
            if (modifiers != null) modifiers(ref voluntary, ref involuntary);
            float magnitude = voluntary.magnitude;
            if (magnitude <= 0.01f) magnitude = Mathf.Max(speed, 7f);
            return magnitude * GhostMovementMultiplier;
        }

        private static float ResolveValidGhostSpeed(float candidate, PlayerController player)
        {
            if (IsFinite(candidate) && candidate > 0.01f) return candidate;
            float computed = ComputeLocalGhostSpeed(player);
            return (IsFinite(computed) && computed > 0.01f) ? computed : (7f * GhostMovementMultiplier);
        }

        public static void GhostDownSpeedPrefix(HealthHaver __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            PlayerController player = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (plugin == null || !plugin.OwnsCoopPlayerDeath(player) || plugin.localDowned
                || player.healthHaver != __instance) return;
            plugin.localRecoveryVitals.SampleGhostSpeed(player);
        }

        public static bool GhostMovementPrefix(GameActor __instance, ref Vector2 __result)
        {
            PlayerController player = __instance as PlayerController;
            if (player == null || !IsNetworkGhost(player)) return true;
            float speed = Instance.localRecoveryVitals.MovementSpeed(player);
            __result = (Vector2)GhostCommandedDirectionField.GetValue(player) * speed;
            return false;
        }

        public static void GhostFlatColorPrefix(PlayerController __instance, ref Color targetColor)
        {
            if (!IsNetworkGhost(__instance)) return;
            targetColor = GhostFormColor;
            __instance.ToggleShadowVisiblity(false);
            foreach (tk2dBaseSprite sprite in __instance.healthHaver.bodySprites)
            {
                sprite.usesOverrideMaterial = true;
                Material material = sprite.renderer.material;
                material.SetColor("_OverrideColor", Color.clear);
                sprite.color = Color.white;
            }
        }

        public static void GhostSpecialFlagPrefix(PlayerController __instance, int flagIndex, ref float val)
        {
            if (flagIndex == 0 && IsNetworkGhost(__instance)) val = 1f;
        }

        public static void GhostShadowPrefix(GameActor __instance, ref bool value)
        {
            PlayerController player = __instance as PlayerController;
            if (player != null && IsNetworkGhost(player)) value = false;
        }

        public static bool GhostOverrideColorPrefix(GameActor __instance)
        {
            PlayerController player = __instance as PlayerController;
            return player == null || !IsNetworkGhost(player);
        }

        public static bool GhostShipFirePrefix(PlayerSpaceshipController __instance)
        {
            return !IsNetworkGhost(__instance);
        }

        public static bool GhostAnimationIsGhost(PlayerController player)
        {
            return player.IsGhost && !IsNetworkGhost(player);
        }

        public static bool GhostAnimationIsFlying(GameActor actor)
        {
            PlayerController player = actor as PlayerController;
            return actor.IsFlying && (player == null || !IsNetworkGhost(player));
        }

        public static IEnumerable<CodeInstruction> GhostAnimationTranspiler(IEnumerable<CodeInstruction> original)
        {
            FieldInfo ghost = AccessTools.Field(typeof(PlayerController), "IsGhost");
            MethodInfo flying = AccessTools.PropertyGetter(typeof(GameActor), "IsFlying");
            foreach (CodeInstruction instruction in original)
            {
                CodeInstruction copy = new CodeInstruction(instruction);
                if (copy.opcode == OpCodes.Ldfld && Equals(copy.operand, ghost))
                {
                    copy.opcode = OpCodes.Call;
                    copy.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "GhostAnimationIsGhost");
                }
                else if ((copy.opcode == OpCodes.Call || copy.opcode == OpCodes.Callvirt) && Equals(copy.operand, flying))
                {
                    copy.opcode = OpCodes.Call;
                    copy.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "GhostAnimationIsFlying");
                }
                yield return copy;
            }
        }

        public static bool GhostCameraManualControl(CameraController camera)
        {
            return camera.ManualControl || IsNetworkGhost(GameManager.Instance.PrimaryPlayer);
        }

        public static IEnumerable<CodeInstruction> GhostCameraTranspiler(IEnumerable<CodeInstruction> original)
        {
            MethodInfo manual = AccessTools.PropertyGetter(typeof(CameraController), "ManualControl");
            foreach (CodeInstruction instruction in original)
            {
                CodeInstruction copy = new CodeInstruction(instruction);
                if ((copy.opcode == OpCodes.Call || copy.opcode == OpCodes.Callvirt) && Equals(copy.operand, manual))
                {
                    copy.opcode = OpCodes.Call;
                    copy.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "GhostCameraManualControl");
                }
                yield return copy;
            }
        }

        public static IEnumerable<CodeInstruction> GhostPitRespawnTranspiler(IEnumerable<CodeInstruction> original,
            MethodBase __originalMethod, ILGenerator generator)
        {
            FieldInfo player = AccessTools.Field(__originalMethod.DeclaringType, "$this");
            foreach (CodeInstruction instruction in original)
            {
                yield return new CodeInstruction(instruction);
                MethodInfo called = instruction.operand as MethodInfo;
                if (called == null || called.DeclaringType != typeof(HealthHaver) || called.Name != "ApplyDamage") continue;
                Label continuation = generator.DefineLabel();
                yield return new CodeInstruction(OpCodes.Ldarg_0);
                yield return new CodeInstruction(OpCodes.Ldfld, player);
                yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(EtgMultiplayerPlugin), "IsNetworkGhost"));
                yield return new CodeInstruction(OpCodes.Brfalse, continuation);
                yield return new CodeInstruction(OpCodes.Ldarg_0);
                yield return new CodeInstruction(OpCodes.Ldc_I4_M1);
                yield return new CodeInstruction(OpCodes.Stfld, AccessTools.Field(__originalMethod.DeclaringType, "$PC"));
                yield return new CodeInstruction(OpCodes.Ldc_I4_0);
                yield return new CodeInstruction(OpCodes.Ret);
                CodeInstruction resume = new CodeInstruction(OpCodes.Nop);
                resume.labels.Add(continuation);
                yield return resume;
            }
        }

        private const string GhostCorpseMarkerPrefix = "etgm-minimap-corpse";
        private static readonly Color GhostCorpseMarkerColor = new Color(0.65f, 0.65f, 0.65f, 0.55f);

        internal sealed class GhostCorpseView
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

        internal sealed class GhostCorpseState
        {
            public readonly Dictionary<int, GhostCorpseView> ghostCorpseViews =
                new Dictionary<int, GhostCorpseView>();
            public readonly List<int> scratchGhostCorpseLive = new List<int>();
            public readonly List<int> scratchGhostCorpseStale = new List<int>();
        }

        private readonly GhostCorpseState ghostCorpseState = new GhostCorpseState();
        private void TickGhostCorpses()
        {
            bool ready = sessionStarted && GameManager.HasInstance && !GameManager.Instance.IsLoadingLevel
                && !GameManager.Instance.IsFoyer && !gameOverRequested && !settlementPending && !settlementFinalized;
            GhostCorpsePresentation.Tick(ghostCorpseState, this, ready);
        }

        internal void CollectGhostCorpseInputs()
        {
            GameManager gm = GameManager.Instance;
            Minimap minimap = Minimap.Instance;
            int floor = IsClient ? myFloor : hostFloorCounter;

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
                GhostCorpseView localView = GhostCorpsePresentation.EnsureGhostCorpse(ghostCorpseState, localSlot, participantId,
                    localVitals.deaths, floor, local.sprite, local.transform.position, library,
                    local.UseArmorlessAnim ? "death_coop_armorless" : "death_coop",
                    anchor, localHitboxOffset);
                if (localView != null)
                {
                    DriveGhostCorpse(localView, minimap);
                    GhostCorpsePresentation.MarkLive(ghostCorpseState, localSlot);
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
                GhostCorpseView view = GhostCorpsePresentation.EnsureGhostCorpse(ghostCorpseState, peer.assignedSlot, life.identity,
                    life.deaths, life.anchorFloor, body, ghost.transform.position,
                    library, (peer.remoteCorpseFlags & DeathPresentationArmorless) != 0
                        ? "death_coop_armorless" : "death_coop",
                    life.anchor, vitals.hitboxOffset);
                if (view == null) continue;
                DriveGhostCorpse(view, minimap);
                GhostCorpsePresentation.MarkLive(ghostCorpseState, peer.assignedSlot);
            }
        }

        internal static GhostCorpseView CreateGhostCorpseNative(int slot, Guid identity, int deaths,
            int floor, tk2dBaseSprite body, Vector3 bodyRootPosition, tk2dSpriteAnimationFrame frame,
            Vector2 anchor, Vector2 hitboxOffset)
        {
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

            GhostCorpseView view = new GhostCorpseView();
            view.identity = identity;
            view.deaths = deaths;
            view.floor = floor;
            view.slot = slot;
            view.corpse = corpse;
            view.sprite = sprite;
            view.room = room;
            view.anchor = anchor;
            view.hasDeathFrame = frame != null && frame.spriteCollection != null;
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

        internal static void ReleaseGhostCorpseMarker(GhostCorpseView view)
        {
            GameObject marker = view.marker;
            view.marker = null;
            if (marker == null) return;
            // This is a private minimap child, not a registered room icon.
            marker.transform.parent = null;
            UnityEngine.Object.Destroy(marker);
        }

        internal static void RetireGhostCorpseNative(GhostCorpseView view)
        {
            if (view.corpse != null) UnityEngine.Object.Destroy(view.corpse);
            ReleaseGhostCorpseMarker(view);
        }

        private void ReleaseGhostCorpse(int slot)
        {
            GhostCorpsePresentation.ReleaseGhostCorpse(ghostCorpseState, slot);
        }

        private void ClearGhostCorpses()
        {
            GhostCorpsePresentation.ClearGhostCorpses(ghostCorpseState);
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
