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

        public static bool MaskGhostFlightAnimation(bool flying, PlayerController player)
        {
            return flying && !IsNetworkGhost(player);
        }

        public static IEnumerable<CodeInstruction> GhostAnimationTranspiler(IEnumerable<CodeInstruction> original,
            MethodBase __originalMethod)
        {
            List<CodeInstruction> code = new List<CodeInstruction>(original);
            int flightBranch = -1;
            if (__originalMethod.DeclaringType == typeof(PlayerController) && __originalMethod.Name == "GetBaseAnimationName")
            {
                MethodInfo flying = AccessTools.PropertyGetter(typeof(GameActor), "IsFlying");
                for (int i = 0; i < code.Count; i++)
                {
                    if (code[i].opcode != OpCodes.Callvirt || !Equals(code[i].operand, flying)) continue;
                    if (flightBranch >= 0 || i == 0 || i + 1 >= code.Count || code[i - 1].opcode != OpCodes.Ldarg_0
                        || code[i].labels.Count != 0 || code[i].blocks.Count != 0
                        || !IsGhostFlightAnimationBranch(code, i + 1))
                        throw new InvalidOperationException("Ambiguous flying animation branch");
                    flightBranch = i + 1;
                }
                if (flightBranch < 0) throw new InvalidOperationException("Flying animation branch not found");
            }

            FieldInfo ghost = AccessTools.Field(typeof(PlayerController), "IsGhost");
            for (int i = 0; i < code.Count; i++)
            {
                if (i == flightBranch)
                {
                    yield return new CodeInstruction(OpCodes.Ldarg_0);
                    yield return new CodeInstruction(OpCodes.Call,
                        AccessTools.Method(typeof(EtgMultiplayerPlugin), "MaskGhostFlightAnimation"));
                }
                CodeInstruction copy = new CodeInstruction(code[i]);
                if (copy.opcode == OpCodes.Ldfld && Equals(copy.operand, ghost))
                {
                    copy.opcode = OpCodes.Call;
                    copy.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "GhostAnimationIsGhost");
                }
                yield return copy;
            }
        }

        private static bool IsGhostFlightAnimationBranch(List<CodeInstruction> code, int index)
        {
            CodeInstruction branch = code[index];
            if ((branch.opcode != OpCodes.Brfalse && branch.opcode != OpCodes.Brfalse_S)
                || branch.labels.Count != 0 || branch.blocks.Count != 0) return false;

            // ETG's flying arm stores its jetpack animation and skips the entire
            // ground arm, which starts by testing movement against Vector2.zero.
            int ground = FindGhostAnimationBranchTarget(code, branch);
            if (ground < index + 4 || ground + 3 >= code.Count
                || code[ground - 3].opcode != OpCodes.Ldstr || !Equals(code[ground - 3].operand, "jetpack_right")
                || code[ground - 2].opcode != OpCodes.Stloc_0
                || code[ground].opcode != OpCodes.Ldarg_1
                || !code[ground + 1].Calls(AccessTools.PropertyGetter(typeof(Vector2), "zero"))
                || !code[ground + 2].Calls(AccessTools.Method(typeof(Vector2), "op_Equality",
                    new Type[] { typeof(Vector2), typeof(Vector2) }))) return false;

            CodeInstruction skipGround = code[ground - 1];
            if (skipGround.opcode != OpCodes.Br && skipGround.opcode != OpCodes.Br_S) return false;
            int join = FindGhostAnimationBranchTarget(code, skipGround);
            CodeInstruction testMovement = code[ground + 3];
            if (testMovement.opcode != OpCodes.Brtrue && testMovement.opcode != OpCodes.Brtrue_S
                && testMovement.opcode != OpCodes.Brfalse && testMovement.opcode != OpCodes.Brfalse_S) return false;
            int moving = FindGhostAnimationBranchTarget(code, testMovement);
            return testMovement.labels.Count == 0 && testMovement.blocks.Count == 0
                && moving > ground + 4 && moving < join
                && join + 1 < code.Count && code[join - 1].opcode == OpCodes.Stloc_0
                && code[join].opcode == OpCodes.Ldarg_0
                && code[join + 1].Calls(AccessTools.PropertyGetter(typeof(PlayerController), "UseArmorlessAnim"))
                && GhostFlightArmSelectsAnimation(code, index + 1, ground - 1, join);
        }

        private static bool GhostFlightArmSelectsAnimation(List<CodeInstruction> code, int start, int exit, int join)
        {
            // Stock direction branches are forward-only. Track just the jetpack literal
            // (possibly carried to a shared store) and definite assignment of the animation local.
            const byte Pending = 1, Literal = 2, Assigned = 4;
            byte[] incoming = new byte[exit - start + 1];
            incoming[0] = Pending;
            MethodInfo renderHand = AccessTools.PropertyGetter(typeof(PlayerController), "RenderBodyHand");
            for (int i = start; i < exit; ++i)
            {
                byte state = incoming[i - start];
                if (state == 0) continue;
                CodeInstruction instruction = code[i];
                OpCode op = instruction.opcode;
                if (instruction.blocks.Count != 0) return false;
                bool jump = op == OpCodes.Br || op == OpCodes.Br_S;
                if (jump || op.FlowControl == FlowControl.Cond_Branch)
                {
                    if (!jump && (state & Literal) != 0) return false;
                    int target = FindGhostAnimationBranchTarget(code, instruction);
                    if (target <= i) return false;
                    if (target > exit)
                    {
                        if (!jump || target != join || state != Assigned) return false;
                    }
                    else incoming[target - start] |= state;
                    if (jump) continue;
                }
                else if (op == OpCodes.Ldstr)
                {
                    string name = instruction.operand as string;
                    if (name == null || !name.StartsWith("jetpack_", StringComparison.Ordinal)) return false;
                    state = Literal;
                }
                else if (op == OpCodes.Stloc_0)
                {
                    if (state != Literal) return false;
                    state = Assigned;
                }
                else if ((state & Literal) != 0 || (op != OpCodes.Nop && !instruction.IsLdarg(null)
                    && !instruction.IsLdloc(null) && !instruction.Calls(renderHand))) return false;
                incoming[i + 1 - start] |= state;
            }
            return incoming[exit - start] == Assigned;
        }

        private static int FindGhostAnimationBranchTarget(List<CodeInstruction> code, CodeInstruction branch)
        {
            if (!(branch.operand is Label)) return -1;
            Label target = (Label)branch.operand;
            int found = -1;
            for (int i = 0; i < code.Count; ++i)
            {
                if (!code[i].labels.Contains(target)) continue;
                if (found >= 0) return -1;
                found = i;
            }
            return found;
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
