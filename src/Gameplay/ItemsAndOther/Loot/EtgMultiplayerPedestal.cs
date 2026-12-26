using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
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
        private List<NetPickup> pedestalViewScratch;
        // #319：场景销毁阶段 parent-room 读失效的次数（见 PedestalViewParentRoom）。
        // 每次 ClearPedestalViews 入口归零，只统计「自最近一次 pedestal 清扫以来」。
        private int pedestalRetireRoomMissing;

        private void InstallPedestalHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(RewardPedestal), "Interact"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NetworkPedestalInteract"));
            harmony.Patch(AccessTools.Method(typeof(RewardPedestal), "DoPickup"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NetworkPedestalPickup"));
            try
            {
                harmony.Patch(AccessTools.Method(typeof(EtgMultiplayerPlugin), "FinishClientPickupOutcome"),
                    transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PedestalPickupOutcomeTranspiler"));
            }
            catch (Exception error)
            {
                LogBoth("Pedestal pickup audio hook unavailable: " + error.Message);
            }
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

        // The reward room already owns these shells on both peers. The spawn identifies
        // a native pedestal by position, not an index in ChestsForBosses.
        private const byte RatKeyPedestal = byte.MaxValue;
        private RewardPedestal[] ratRewardPedestals;

        private void RegisterRatKeyPedestals(RewardPedestal[] views)
        {
            ratRewardPedestals = views;
            foreach (RewardPedestal view in views)
            {
                if (view == null || view.pickedUp || !IsOrdinarySharedKey(view.contents)
                    || view.contents.PickupObjectId != 67) continue;
                if (IsClient)
                {
                    // A late join receives definitions only for keys still available.
                    view.pickedUp = true;
                    view.m_itemDisplaySprite.gameObject.SetActive(false);
                }
                else
                {
                    CreatePedestalPickup(pickupGrantAndIdentity.TakePickupNetId(), CapturePickupState(view.contents),
                        view.transform.position, Guid.Empty, RatKeyPedestal, view);
                }
            }
        }

        private NetPickup CreatePedestalPickup(int id, PickupState state, Vector2 position, Guid owner,
            byte variant, RewardPedestal native)
        {
            if (id <= 0 || variant == 0 || state == null || !IsFinite(position.x) || !IsFinite(position.y)) return null;
            if (variant == RatKeyPedestal && native == null)
            {
                if (ratRewardPedestals == null || state.pickupId != 67) return null;
                foreach (RewardPedestal view in ratRewardPedestals)
                {
                    if (view == null || view.contents == null || view.contents.PickupObjectId != state.pickupId
                        || (Vector2)view.transform.position != position) continue;
                    native = view;
                    native.pickedUp = false;
                    native.m_itemDisplaySprite.gameObject.SetActive(true);
                    break;
                }
                if (native == null) return null;
            }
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
                if (entry.state.pedestalMimic)
                {
                    view.m_isMimic = true;
                    view.StartCoroutine(view.MimicIdleAnimCR());
                }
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
                if (!entry.pendingClaim)
                {
                    entry.pendingClaim = true;
                    if (IsPedestalPickupChimeCandidate(entry.state))
                    {
                        // One live local intent can cover an already-sent retry, even if
                        // an earlier attempt's rejection clears the separate ground-key claim.
                        entry.pedestalChimeClaim = new SharedKeyChimeClaim { collector = player, scene = plugin.pickupOutcomeScene,
                            floor = plugin.myFloor, epoch = plugin.sessionEpoch, binding = plugin.localOriginBinding };
                    }
                    plugin.SendPickupClaim(entry);
                }
            }
            else if (entry.state.pedestalMimic)
                __instance.DoMimicTransformation(__instance.contents);
            else if (entry.pedestalVariant == RatKeyPedestal || plugin.TryAcquireSharedPickup(entry.state, null, player))
            {
                plugin.CommitHostPickup(entry, 0);
                PickupOutcome committed;
                if (IsPedestalPickupChimeCandidate(entry.state) && entry.claimed
                    && plugin.pickupOutcomes.TryGetValue(entry.netId, out committed)
                    && ReferenceEquals(committed.state, entry.state) && committed.slot == 0)
                    PlayPedestalPickupChime(player);
            }
            return false;
        }

        private static bool IsPedestalPickupChimeCandidate(PickupState state)
        {
            // Guns/actives own their own weapon/item feedback. A passive (including a
            // Master Round) has a separate passive-get sound, not the pedestal's item cue.
            return state != null && state.kind == 2;
        }

        private static void PlayPedestalPickupChime(PlayerController player)
        {
            if (player == null || player.gameObject == null) return;
            try { AkSoundEngine.PostEvent("Play_OBJ_item_pickup_01", player.gameObject); }
            catch (Exception) { /* Presentation cannot change an awarded pickup. */ }
        }

        private static bool AcquireClientPedestalPickup(EtgMultiplayerPlugin plugin, PickupState state,
            PickupObject pickup, PlayerController player, int id, PickupOutcome outcome)
        {
            bool granted = plugin.TryAcquireSharedPickup(state, pickup, player);
            PickupOutcome current;
            if (granted && IsPedestalPickupChimeCandidate(state)
                && ReferenceEquals(outcome.state, state) && outcome.slot == plugin.mySlot
                && outcome.winner == plugin.participantId && plugin.participantId != Guid.Empty
                && !plugin.completedPickupGrants.Contains(id)
                && plugin.pickupOutcomes.TryGetValue(id, out current) && ReferenceEquals(current, outcome)
                && ReferenceEquals(outcome.chimeClaim.collector, player)
                && plugin.IsCurrentSharedKeyChimeClaim(outcome.chimeClaim))
            {
                // Consume before calling external audio even on re-entry or a failed PostEvent.
                outcome.chimeClaim = default(SharedKeyChimeClaim);
                PlayPedestalPickupChime(player);
            }
            return granted;
        }

        public static IEnumerable<CodeInstruction> PedestalPickupOutcomeTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo acquire = AccessTools.Method(typeof(EtgMultiplayerPlugin), "TryAcquireSharedPickup");
            MethodInfo replace = AccessTools.Method(typeof(EtgMultiplayerPlugin), "AcquireClientPedestalPickup");
            List<CodeInstruction> body = new List<CodeInstruction>();
            int changed = 0;
            foreach (CodeInstruction instruction in instructions)
            {
                if (!instruction.Calls(acquire)) { body.Add(instruction); continue; }
                CodeInstruction loadId = new CodeInstruction(OpCodes.Ldarg_1);
                loadId.labels.AddRange(instruction.labels);
                instruction.labels.Clear();
                for (int i = instruction.blocks.Count - 1; i >= 0; i--)
                    if (instruction.blocks[i].blockType != ExceptionBlockType.EndExceptionBlock)
                    {
                        loadId.blocks.Insert(0, instruction.blocks[i]);
                        instruction.blocks.RemoveAt(i);
                    }
                body.Add(loadId);
                body.Add(new CodeInstruction(OpCodes.Ldarg_2));
                instruction.opcode = OpCodes.Call;
                instruction.operand = replace;
                body.Add(instruction);
                changed++;
            }
            if (changed != 1) throw new InvalidOperationException("Client pickup acquisition call shape changed.");
            return body;
        }

        private bool IsNetworkBossPedestal(RewardPedestal pedestal)
        {
            if (pedestal == null) return false;
            // #319：与 RetirePedestalView 共用 checked 读法。旧的原生 parent-room 读法在
            // 全局链已拆时会抛；这里只需要一个 null 安全的 room 比较。
            int stage;
            RoomHandler parentRoom = PedestalViewParentRoom(pedestal, out stage);
            return pedestal.IsBossRewardPedestal
                || bossRewardRooms.Contains(parentRoom)
                || (pedestal.contents != null && GameManager.HasInstance && GameManager.Instance.Dungeon != null
                    && pedestal.contents.PickupObjectId == GameManager.Instance.Dungeon.BossMasteryTokenItemId);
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
            // #319：旧的原生 parent-room 读法在场景销毁阶段会解引用已拆的全局链
            // （decompiled/DungeonPlaceableBehaviour.cs:69-72；B 侧 player.log:21771-21777）。
            // 改用同数学、逐段判空的替代读法；room 读不到时只跳过房间注销这一个动作，
            // 其余清理照常执行，并显式记 [diag] 计数（禁止静默 return）。
            int stage;
            RoomHandler room = PedestalViewParentRoom(view, out stage);
            if (room != null) room.DeregisterInteractable(view);
            else
            {
                pedestalRetireRoomMissing++;
                LogBoth("[diag] pedestal-retire room=missing stage=" + stage
                    + " count=" + pedestalRetireRoomMissing + " net=" + entry.netId);
            }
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
            if (IsClient && entry.state != null && entry.state.pedestalMimic)
                UnityEngine.Object.Destroy(view.gameObject);
            entry.pedestal = null;
        }

        // #319：checked 替代读法，数学上等价于 DungeonPlaceableBehaviour 的原生 parent-room
        // 读法（decompiled/DungeonPlaceableBehaviour.cs:69-72），但把那一行里的四处无判空
        // 解引用全部显式判空：GameManager.Instance -> Dungeon -> Dungeon.data -> transform。
        // 每次调用重走与旧实现相同的 Dungeon.data.GetAbsoluteRoomFromPosition(transform.position.IntXY())，
        // 因此链存活时拿到的是同一个 RoomHandler 实例。stage 用于 [diag] 取证：
        // 0=解析成功, 1=view 为空, 2=无 GameManager, 3=无 Dungeon, 4=无 Dungeon.data,
        // 5=transform 链已断, 6=该位置解析不到房间。
        private static RoomHandler PedestalViewParentRoom(RewardPedestal view, out int stage)
        {
            stage = 1;
            if (view == null) return null;
            // HasInstance（而非 Instance）是仓库既有存活判据；Instance 在找不到实例时会
            // 现场 new 一个临时 GameManager（decompiled/GameManager.cs:351-371），销毁阶段不可用。
            stage = 2;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null) return null;
            stage = 3;
            Dungeon dungeon = gm.Dungeon;
            if (dungeon == null) return null;
            stage = 4;
            if (dungeon.data == null) return null;
            stage = 5;
            Transform transform = view.transform;
            if (transform == null) return null;
            stage = 6;
            RoomHandler room = dungeon.data.GetAbsoluteRoomFromPosition(transform.position.IntXY());
            if (room == null) return null;
            stage = 0;
            return room;
        }

        private void TickPedestalViews()
        {
            if (Time.unscaledTime < pedestalViewAt || !CanCreateEnemyDummies() || ClientRecoveryBlocked) return;
            pedestalViewAt = Time.unscaledTime + 0.35f;
            if (netPickupsById.Count == 0) return;
            // EnsurePedestalView 可能改变集合；保留本轮快照，重入时另取列表。
            List<NetPickup> entries = pedestalViewScratch ?? new List<NetPickup>(netPickupsById.Count);
            pedestalViewScratch = null;
            try
            {
                entries.AddRange(netPickupsById.Values);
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
            finally
            {
                entries.Clear();
                pedestalViewScratch = entries;
            }
        }

        private void ClearPedestalViews()
        {
            // #319：每个清扫周期从 0 起算；[diag] pdRet= 不会被上一局/上一层累计误导。
            ratRewardPedestals = null;
            pedestalRetireRoomMissing = 0;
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
