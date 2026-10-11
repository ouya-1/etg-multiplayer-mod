using System;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using Pathfinding;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private readonly Dictionary<RewardPedestal, NetPickup> pedestalPickups = new Dictionary<RewardPedestal, NetPickup>();
        private readonly List<RewardPedestal> replicaPedestals = new List<RewardPedestal>();
        private bool configuringPedestalView;
        private float pedestalViewAt;
        private int pedestalViewCursor;

        private void InstallPedestalHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(RewardPedestal), "Interact"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NetworkPedestalInteract"));
            harmony.Patch(AccessTools.Method(typeof(RewardPedestal), "DoPickup"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NetworkPedestalPickup"));
        }

        private RewardPedestal PedestalPrefab(byte variant)
        {
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (variant == 0 || gm == null || gm.Dungeon == null || gm.Dungeon.sharedSettingsPrefab == null) return null;
            WeightedGameObjectCollection table = gm.Dungeon.sharedSettingsPrefab.ChestsForBosses;
            if (table == null || table.elements == null || variant > table.elements.Count) return null;
            WeightedGameObject item = table.elements[variant - 1];
            GameObject prefab = item == null ? null : item.gameObject;
            return prefab == null ? null : prefab.GetComponent<RewardPedestal>();
        }

        private byte PedestalVariant(RewardPedestal pedestal)
        {
            byte found = 0;
            for (int i = 1; i <= byte.MaxValue; i++)
            {
                RewardPedestal prefab = PedestalPrefab((byte)i);
                if (prefab == null || (pedestal.name != prefab.name && pedestal.name != prefab.name + "(Clone)")) continue;
                if (found != 0 && PedestalPrefab(found) != prefab) return 0;
                found = (byte)i;
            }
            return found;
        }

        private NetPickup CreatePedestalPickup(int id, PickupState state, Vector2 position, Guid owner,
            byte variant, RewardPedestal native)
        {
            if (id <= 0 || variant == 0 || state == null || !IsFinite(position.x) || !IsFinite(position.y)) return null;
            NetPickup entry = new NetPickup { netId = id, pickupObjectId = state.pickupId, state = state,
                position = position, owner = owner, pedestalVariant = variant, pedestal = native };
            netPickupsById[id] = entry;
            if (native != null) pedestalPickups[native] = entry;
            return entry;
        }

        private static bool PickupPresentationActive(NetPickup entry)
        {
            return entry.pedestalVariant == 0
                ? entry.pickup != null && entry.pickup.gameObject.activeInHierarchy
                : entry.pedestal != null && !entry.pedestal.pickedUp && entry.pedestal.gameObject.activeInHierarchy;
        }

        private static bool PedestalPlacementBounds(RewardPedestal shape, Vector2 position, out Bounds bounds)
        {
            bounds = new Bounds();
            if (shape == null || shape.sprite == null || !IsFinite(position.x) || !IsFinite(position.y)) return false;
            bounds = shape.sprite.GetBounds();
            if (!IsFinite(bounds.min.x) || !IsFinite(bounds.min.y) || !IsFinite(bounds.max.x) || !IsFinite(bounds.max.y)
                || bounds.max.x <= bounds.min.x || bounds.max.y <= bounds.min.y
                || bounds.min.x < -8f || bounds.min.y < -8f || bounds.max.x > 8f || bounds.max.y > 8f
                || bounds.max.x - bounds.min.x > 8f || bounds.max.y - bounds.min.y > 8f) return false;
            bounds.SetMinMax(new Vector3(Mathf.Min(0f, bounds.min.x), Mathf.Min(0f, bounds.min.y), 0f) + (Vector3)position,
                new Vector3(Mathf.Max(0f, bounds.max.x), Mathf.Max(0f, bounds.max.y), 0f) + (Vector3)position);
            return true;
        }

        private bool TryPersonalPedestalPosition(PersonalLootTemplate template, out Vector2 position)
        {
            position = template.position;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (IsClient || gm == null || gm.IsLoadingLevel || gm.Dungeon == null || gm.Dungeon.data == null) return false;
            RoomHandler room = template.position.GetAbsoluteRoom();
            RewardPedestal shape = template.pedestal != null ? template.pedestal : PedestalPrefab(template.pedestalVariant);
            Bounds source;
            if (room == null || !PedestalPlacementBounds(shape, template.position, out source)) return false;
            List<Bounds> reserved = new List<Bounds> { source };
            foreach (NetPickup other in netPickupsById.Values)
            {
                if (other.pedestalVariant == 0 || other.claimed || other.position.GetAbsoluteRoom() != room) continue;
                Bounds occupied;
                if (!PedestalPlacementBounds(other.pedestal != null ? other.pedestal : PedestalPrefab(other.pedestalVariant),
                    other.position, out occupied)) return false;
                reserved.Add(occupied);
            }
            Bounds local = shape.sprite.GetBounds();
            float minX = Mathf.Min(0f, local.min.x), minY = Mathf.Min(0f, local.min.y);
            IntVector2 footprint = new IntVector2(Mathf.CeilToInt(Mathf.Max(0f, local.max.x) - minX + 1.5f),
                Mathf.CeilToInt(Mathf.Max(0f, local.max.y) - minY + 1.5f));
            DungeonData data = gm.Dungeon.data;
            // Reserve every player's logical reward, including currently invisible private copies.
            CellValidator available = delegate(IntVector2 cell)
            {
                if (!data.CheckInBoundsAndValid(cell) || data.GetAbsoluteRoomFromPosition(cell) != room
                    || (new Vector2(cell.x + .5f, cell.y + .5f) - template.position).sqrMagnitude > 100f) return false;
                foreach (Bounds occupied in reserved)
                    if (cell.x + 1f > occupied.min.x - .75f && cell.x < occupied.max.x + .75f
                        && cell.y + 1f > occupied.min.y - .75f && cell.y < occupied.max.y + .75f) return false;
                return true;
            };
            IntVector2? found = room.GetNearestAvailableCell(template.position, footprint, CellTypes.FLOOR,
                canPassOccupied: false, cellValidator: available);
            if (!found.HasValue) return false;
            Vector2 candidate = new Vector2(found.Value.x + .75f - minX, found.Value.y + .75f - minY);
            if ((candidate - template.position).sqrMagnitude > 64f) return false;
            position = candidate;
            return true;
        }

        private bool EnsurePedestalView(NetPickup entry)
        {
            if (entry.claimed || (entry.owner != Guid.Empty && entry.owner != participantId)) return false;
            if (entry.pedestal != null) return true;
            if (!CanCreateEnemyDummies() || ClientRecoveryBlocked || replicaPedestals.Count >= 512) return false;
            RewardPedestal prefab = PedestalPrefab(entry.pedestalVariant);
            PickupObject contents = PickupObjectDatabase.GetById(entry.pickupObjectId);
            RoomHandler room = entry.position.GetAbsoluteRoom();
            if (prefab == null || contents == null || EquipmentKind(contents) != entry.state.kind || room == null) return false;
            bool previous = configuringPedestalView;
            RewardPedestal view = null;
            configuringPedestalView = true;
            try
            {
                // Instantiate the authored shell, not SpawnBehavior_CR (which creates gameplay rewards).
                GameObject instance = UnityEngine.Object.Instantiate(prefab.gameObject, entry.position, Quaternion.identity);
                view = instance.GetComponent<RewardPedestal>();
                view.UsesSpecificItem = false;
                view.UsesDelayedConfiguration = true;
                view.SpawnsTertiarySet = false;
                view.ReturnCoopPlayerOnLand = false;
                view.MimicGuid = null;
                view.contents = contents;
                view.pickedUp = false;
                if (view.spriteAnimator != null)
                {
                    tk2dSpriteAnimationClip clip = view.spriteAnimator.GetClipByName(view.spawnAnimName);
                    view.spriteAnimator.Stop();
                    if (clip != null && clip.frames != null && clip.frames.Length > 0)
                    {
                        tk2dSpriteAnimationFrame frame = clip.frames[clip.frames.Length - 1];
                        view.sprite.SetSprite(frame.spriteCollection, frame.spriteId);
                    }
                }
                if (view.VFX_PreSpawn != null) view.VFX_PreSpawn.SetActive(false);
                view.renderer.enabled = true;
                view.ConfigureOnPlacement(room);
                view.ForceConfiguration();
                view.sprite.UpdateZDepth();
                if (view.specRigidbody != null)
                {
                    view.specRigidbody.enabled = true;
                    view.specRigidbody.Reinitialize();
                    PhysicsEngine.Instance.RegisterOverlappingGhostCollisionExceptions(view.specRigidbody);
                }
                room.RegisterInteractable(view);
                entry.pedestal = view;
                pedestalPickups[view] = entry;
                replicaPedestals.Add(view);
                LogBoth("PEDESTAL-VIEW net=" + entry.netId + " item=" + entry.pickupObjectId);
                return true;
            }
            catch (Exception e)
            {
                if (view != null)
                {
                    RetirePedestalView(new NetPickup { pedestal = view });
                    UnityEngine.Object.Destroy(view.gameObject);
                }
                LogBoth("PEDESTAL-VIEW-WAIT net=" + entry.netId + " " + e.GetType().Name);
                return false;
            }
            finally { configuringPedestalView = previous; }
        }

        private bool PedestalClaimInReach(int slot, NetPickup entry)
        {
            Vector2 position;
            if (entry.claimed || settlementPending || settlementFinalized || CheckpointLocalBlocked
                || IsCoopDown(slot) || !TryCoopPosition(slot, out position)
                || !IsFinite(position.x) || !IsFinite(position.y) || !GameManager.HasInstance) return false;
            GameManager gm = GameManager.Instance;
            if (gm.IsLoadingLevel || gm.Dungeon == null || gm.Dungeon.data == null) return false;
            DungeonData data = gm.Dungeon.data;
            IntVector2 cell = position.ToIntVector2(VectorConversions.Floor);
            IntVector2 target = entry.position.ToIntVector2(VectorConversions.Floor);
            if (!data.CheckInBoundsAndValid(cell) || !data.CheckInBoundsAndValid(target)
                || data.GetAbsoluteRoomFromPosition(cell) == null
                || data.GetAbsoluteRoomFromPosition(cell) != data.GetAbsoluteRoomFromPosition(target)) return false;
            RewardPedestal shape = entry.pedestal != null ? entry.pedestal : PedestalPrefab(entry.pedestalVariant);
            if (shape == null || shape.sprite == null) return false;
            Bounds bounds = shape.sprite.GetBounds();
            bounds.SetMinMax(bounds.min + (Vector3)entry.position, bounds.max + (Vector3)entry.position);
            float x = Mathf.Clamp(position.x, bounds.min.x, bounds.max.x);
            float y = Mathf.Clamp(position.y, bounds.min.y, bounds.max.y);
            return (position - new Vector2(x, y)).sqrMagnitude < 1f;
        }

        private void TracePedestalClaim(int slot, NetPickup entry, string phase)
        {
            if (entry.pedestalVariant == 0) return;
            // Observe the existing predicate; diagnostics must not change a claim outcome.
            try
            {
                Vector2 position;
                bool positioned = TryCoopPosition(slot, out position);
                GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
                DungeonData data = gm == null || gm.Dungeon == null ? null : gm.Dungeon.data;
                bool finite = positioned && IsFinite(position.x) && IsFinite(position.y);
                IntVector2 cell = finite ? position.ToIntVector2(VectorConversions.Floor) : new IntVector2(-1, -1);
                IntVector2 target = entry.position.ToIntVector2(VectorConversions.Floor);
                bool cellValid = finite && data != null && data.CheckInBoundsAndValid(cell);
                bool targetValid = data != null && data.CheckInBoundsAndValid(target);
                bool sameRoom = cellValid && targetValid && data.GetAbsoluteRoomFromPosition(cell) != null
                    && data.GetAbsoluteRoomFromPosition(cell) == data.GetAbsoluteRoomFromPosition(target);
                RewardPedestal shape = entry.pedestal != null ? entry.pedestal : PedestalPrefab(entry.pedestalVariant);
                bool bounded = shape != null && shape.sprite != null;
                Bounds bounds = bounded ? shape.sprite.GetBounds() : new Bounds();
                if (bounded) bounds.SetMinMax(bounds.min + (Vector3)entry.position, bounds.max + (Vector3)entry.position);
                float distanceSquared = finite && bounded ? (position - new Vector2(
                    Mathf.Clamp(position.x, bounds.min.x, bounds.max.x),
                    Mathf.Clamp(position.y, bounds.min.y, bounds.max.y))).sqrMagnitude : float.NaN;
                Peer remote;
                bool hasRemote = remotePlayers.TryGetValue(slot, out remote);
                PlayerVitals vitals;
                bool hasVitals = playerVitals.TryGetValue(slot, out vitals);
                var culture = System.Globalization.CultureInfo.InvariantCulture;
                LogBoth("PEDESTAL-CLAIM-STATE phase=" + phase + " net=" + entry.netId
                    + " item=" + entry.pickupObjectId + " slot=" + slot + " floor=" + myFloor
                    + " acceptedRecheck=" + PedestalClaimInReach(slot, entry)
                    + " claimed=" + entry.claimed + " settlementPending=" + settlementPending
                    + " settlementFinalized=" + settlementFinalized + " checkpoint=" + CheckpointLocalBlocked
                    + " down=" + IsCoopDown(slot) + " positionAvailable=" + positioned
                    + " x=" + (positioned ? position.x.ToString("R", culture) : "unknown")
                    + " y=" + (positioned ? position.y.ToString("R", culture) : "unknown")
                    + " game=" + (gm != null) + " loading=" + (gm != null && gm.IsLoadingLevel)
                    + " data=" + (data != null) + " cellValid=" + cellValid + " targetValid=" + targetValid
                    + " sameRoom=" + sameRoom + " shape=" + (!bounded ? "missing" : entry.pedestal != null ? "view" : "prefab")
                    + " minX=" + (bounded ? bounds.min.x.ToString("R", culture) : "unknown")
                    + " minY=" + (bounded ? bounds.min.y.ToString("R", culture) : "unknown")
                    + " maxX=" + (bounded ? bounds.max.x.ToString("R", culture) : "unknown")
                    + " maxY=" + (bounded ? bounds.max.y.ToString("R", culture) : "unknown")
                    + " distanceSq=" + (finite && bounded ? distanceSquared.ToString("R", culture) : "unknown")
                    + " remoteHasPos=" + (hasRemote && remote.hasPos)
                    + " remoteFloor=" + (hasRemote ? remote.floor.ToString(culture) : "unknown")
                    + " remoteAge=" + (hasRemote ? (Time.unscaledTime - remote.lastPacketTime).ToString("R", culture) : "unknown")
                    + " offsetX=" + (hasVitals ? vitals.hitboxOffset.x.ToString("R", culture) : "unknown")
                    + " offsetY=" + (hasVitals ? vitals.hitboxOffset.y.ToString("R", culture) : "unknown"));
            }
            catch (Exception e)
            {
                LogBoth("PEDESTAL-CLAIM-STATE unavailable phase=" + phase + " net=" + entry.netId
                    + " error=" + e.GetType().Name);
            }
        }

        public static bool NetworkPedestalInteract(RewardPedestal __instance, PlayerController player)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            NetPickup entry;
            if (!plugin.pedestalPickups.TryGetValue(__instance, out entry))
                return !plugin.IsNetworkBossPedestal(__instance);
            if (entry.claimed || __instance.pickedUp || player == null || !GameManager.HasInstance
                || player != GameManager.Instance.PrimaryPlayer || player.healthHaver == null || player.healthHaver.IsDead
                || player.IsGhost || player.IsInputOverridden || plugin.localDowned || plugin.settlementPending
                || plugin.settlementFinalized || plugin.ClientRecoveryBlocked || plugin.CheckpointLocalBlocked
                || (entry.owner != Guid.Empty && entry.owner != plugin.participantId)
                || !plugin.PedestalClaimInReach(plugin.IsClient ? plugin.mySlot : 0, entry)) return false;
            if (plugin.IsClient)
            {
                if (!entry.pendingClaim) { entry.pendingClaim = true; plugin.SendPickupClaim(entry); }
            }
            else if (plugin.TryAcquireSharedPickup(entry.state, null, player)) plugin.CommitHostPickup(entry, 0);
            return false;
        }

        private bool IsNetworkBossPedestal(RewardPedestal pedestal)
        {
            return pedestal != null && (pedestal.IsBossRewardPedestal
                || bossRewardRooms.Contains(pedestal.GetAbsoluteParentRoom())
                || (pedestal.contents != null && GameManager.HasInstance && GameManager.Instance.Dungeon != null
                    && pedestal.contents.PickupObjectId == GameManager.Instance.Dungeon.BossMasteryTokenItemId));
        }

        public static bool NetworkPedestalPickup(RewardPedestal __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin == null || !plugin.sessionStarted
                || (!plugin.pedestalPickups.ContainsKey(__instance) && !plugin.IsNetworkBossPedestal(__instance));
        }

        private void RetirePedestalView(NetPickup entry)
        {
            RewardPedestal view = entry.pedestal;
            if (view == null) return;
            view.pickedUp = true;
            pedestalPickups.Remove(view);
            RoomHandler room = view.GetAbsoluteParentRoom();
            if (room != null) room.DeregisterInteractable(view);
            RoomHandler.unassignedInteractableObjects.Remove(view);
            FieldInfo displayField = AccessTools.Field(typeof(RewardPedestal), "m_itemDisplaySprite");
            tk2dBaseSprite display = displayField.GetValue(view) as tk2dBaseSprite;
            if (display != null) UnityEngine.Object.Destroy(display.gameObject);
            displayField.SetValue(view, null);
            FieldInfo iconRoomField = AccessTools.Field(typeof(RewardPedestal), "m_registeredIconRoom");
            RoomHandler iconRoom = iconRoomField.GetValue(view) as RoomHandler;
            if (iconRoom != null && Minimap.HasInstance)
            {
                GameObject icon = AccessTools.Field(typeof(RewardPedestal), "minimapIconInstance").GetValue(view) as GameObject;
                Minimap.Instance.DeregisterRoomIcon(iconRoom, icon);
                iconRoomField.SetValue(view, null);
            }
            entry.pedestal = null;
        }

        private void TickPedestalViews()
        {
            if (Time.unscaledTime < pedestalViewAt || !CanCreateEnemyDummies() || ClientRecoveryBlocked) return;
            pedestalViewAt = Time.unscaledTime + 0.35f;
            List<NetPickup> entries = new List<NetPickup>(netPickupsById.Values);
            if (entries.Count == 0) return;
            int budget = 2, start = pedestalViewCursor % entries.Count;
            for (int i = 0; i < entries.Count; i++)
            {
                int index = (start + i) % entries.Count;
                NetPickup entry = entries[index];
                pedestalViewCursor = (index + 1) % entries.Count;
                if (entry.pedestalVariant == 0 || entry.pedestal != null || entry.claimed
                    || (entry.owner != Guid.Empty && entry.owner != participantId)) continue;
                EnsurePedestalView(entry);
                if (--budget == 0) break;
            }
        }

        private void ClearPedestalViews()
        {
            foreach (NetPickup entry in new List<NetPickup>(pedestalPickups.Values)) RetirePedestalView(entry);
            foreach (RewardPedestal view in replicaPedestals)
                if (view != null) UnityEngine.Object.Destroy(view.gameObject);
            replicaPedestals.Clear();
            pedestalPickups.Clear();
            pedestalViewAt = 0;
            pedestalViewCursor = 0;
        }
    }
}
