using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using BepInEx.Configuration;
using Dungeonator;
using HutongGames.PlayMaker;
using UnityEngine;
using Port = EtgMultiplayer.EtgMultiplayerPlugin.PitSweepPort;
using FloorDescriptor = EtgMultiplayer.EtgMultiplayerPlugin.FloorDescriptor;
using WorldCoin = EtgMultiplayer.EtgMultiplayerPlugin.WorldCoin;
using Peer = EtgMultiplayer.EtgMultiplayerPlugin.Peer;
using RatCollapseDrops = EtgMultiplayer.EtgMultiplayerPlugin.RatCollapseDrops;

namespace EtgMultiplayer
{
    internal sealed class PitSweepFlow
    {
        // #7: Pitfall floor-transition guard + authoritative floor loot sweep + cross-floor carryover.
        private const int PitSweepImmediateQuota = 24;
        private const int PitSweepDeferredPerFrame = 2;
        private const float PitSweepBounceCooldown = 0.35f;
        private const float PitSweepConfirmWindow = 3.5f;
        private const float PitSweepReportDelay = 0.6f;
        private const float PitSweepReportDuration = 4.5f;
        private const int PitSweepCarryoverMaxFloors = 2;

        private sealed class PitSweepCarryoverPayload
        {
            public object state;
            public int pickupId;
            public string displayName;
        }

        private static readonly FieldInfo KeyBulletPickedField =
            HarmonyLib.AccessTools.Field(typeof(KeyBulletPickup), "m_hasBeenPickedUp");
        private static readonly FieldInfo DebrisIsFallingField =
            HarmonyLib.AccessTools.Field(typeof(DebrisObject), "isFalling");
        private static readonly FieldInfo DebrisIsPitFallingField =
            HarmonyLib.AccessTools.Field(typeof(DebrisObject), "isPitFalling");
        private static readonly FieldInfo SecretFloorHoverField =
            HarmonyLib.AccessTools.Field(typeof(SecretFloorInteractableController), "m_timeHovering");
        private static readonly FieldInfo SellCellHoverField =
            HarmonyLib.AccessTools.Field(typeof(SellCellController), "m_timeHovering");
        private static readonly FieldInfo SellCellExplodedField =
            HarmonyLib.AccessTools.Field(typeof(SellCellController), "m_isExploded");

        private sealed class ShopPriceAccessor
        {
            public PropertyInfo priceProp;
            public FieldInfo priceField;
            public PropertyInfo purchasedProp;
            public FieldInfo purchasedField;
        }
        private static readonly Dictionary<Type, ShopPriceAccessor> ShopInteractablePriceCache =
            new Dictionary<Type, ShopPriceAccessor>();

        internal void BindPitSweepConfig(Port port)
        {
            port.Sweep.cfgPitGuardMode = port.Config.Bind("Gameplay", "PitGuardMode", "Smart",
                new ConfigDescription(
                    "Pitfall floor-transition guard mode: Smart (bounce once when valuable loot remains), AlwaysConfirm (always bounce once), AutoCollectOnly (no bounce, sweep only).",
                    new AcceptableValueList<string>("Smart", "AlwaysConfirm", "AutoCollectOnly")));
        }

        private string GetPitGuardMode(Port port)
        {
            return port.Sweep.cfgPitGuardMode != null && !string.IsNullOrEmpty(port.Sweep.cfgPitGuardMode.Value)
                ? port.Sweep.cfgPitGuardMode.Value : "Smart";
        }

        internal void MarkFloorLootSummaryDirty(Port port)
        {
            port.Sweep.floorLootSummaryDirty = true;
        }

        private bool IsPitSweepCommitted(Port port, uint epoch, int floorGen)
        {
            return port.lastPitSweepEpoch == epoch && port.lastPitSweepFloor == floorGen;
        }

        internal void ResetPitSweepFloorState(Port port, bool activateReport)
        {
            port.Sweep.hostPitGuard.confirmTargetKey = null;
            port.Sweep.hostPitGuard.confirmUntil = 0f;
            port.Sweep.hostPitGuard.bounceCooldownUntil = 0f;
            port.Sweep.hostPitGuard.noticeUntil = 0f;
            for (int i = 0; i < port.Sweep.remotePitfallConfirmUntil.Length; i++)
            {
                port.Sweep.remotePitfallConfirmUntil[i] = 0f;
                port.Sweep.remotePitfallConfirmScene[i] = null;
            }
            port.Sweep.pitFlightLastHoverAt.Clear();
            port.Sweep.localClaimedPickupNetIds.Clear();
            port.ratCollapseRelocatedRooms.Clear();
            port.Sweep.floorLootSummaryDirty = true;
            if (activateReport && port.pendingFloorSweepReport.totalItems > 0)
            {
                port.pendingFloorSweepReport.armedForFloor = true;
                port.pendingFloorSweepReport.readyAt = 0f;
                port.pendingFloorSweepReport.expiresAt = 0f;
                BuildSweepReportStrings(port);
            }
            if (port.IsClient)
            {
                port.Sweep.clientPitSweepWindowActive = true;
                port.Sweep.clientPitSweepWindowUntil = Time.unscaledTime + 8.0f;
            }
        }

        internal void ClearPitSweepSessionState(Port port)
        {
            port.lastPitSweepEpoch = 0u;
            port.lastPitSweepFloor = -1;
            port.pitSweepInProgress = false;
            port.Sweep.sweepRoundRobinCursor = 0;
            port.pitSweepCarryoverLedger.ClearAll("session-reset", null);
            port.pendingFloorSweepReport.Clear();
            port.Sweep.clientPitSweepWindowActive = false;
            port.Sweep.clientPitSweepWindowUntil = 0f;
            ResetPitSweepFloorState(port, false);
        }

        private bool IsPitSweepExcludedFloor(Port port, FloorDescriptor floor, string targetScene)
        {
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.IsFoyer) return true;
            if (port.clonePreparationPending) return true;
            if (gm.CurrentGameMode == GameManager.GameMode.BOSSRUSH
                || gm.CurrentGameMode == GameManager.GameMode.SUPERBOSSRUSH) return true;
            if (floor != null)
            {
                if (floor.restart) return true;
                if (Port.IsPastScene(floor.scene)) return true;
                if (floor.scene == "tt_foyer" || floor.scene == "tt_tutorial") return true;
            }
            if (!string.IsNullOrEmpty(targetScene))
            {
                if (targetScene == "midgamesave" || targetScene == "tt_foyer" || targetScene == "tt_tutorial")
                    return true;
                if (Port.IsPastScene(targetScene)) return true;
            }
            if (gm.Dungeon != null && gm.Dungeon.gameObject != null)
            {
                string curScene = gm.Dungeon.gameObject.scene.name;
                if (curScene == "tt_foyer" || curScene == "tt_tutorial" || Port.IsPastScene(curScene)) return true;
            }
            return false;
        }

        private bool IsFloorTransitionApplicableForPitSweep(Port port, FloorDescriptor floor, string custom)
        {
            if (floor == null || string.IsNullOrEmpty(custom)) return false;
            return !IsPitSweepExcludedFloor(port, floor, custom);
        }

        internal string ResolvePitfallFloorDestination(Port port, PlayerController player)
        {
            if (player == null) return null;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.IsFoyer) return null;
            // Exclude same-floor room-to-room pitfalls and elevator maintenance shafts.
            RoomHandler room = player.CurrentRoom;
            if (room != null)
            {
                if (room.TargetPitfallRoom != null) return null;
                if (room.RoomFallValidForMaintenance()) return null;
                if (gm.Dungeon.data != null)
                {
                    IntVector2 cell = player.CenterPosition.ToIntVector2(VectorConversions.Floor);
                    if (gm.Dungeon.data.CheckInBoundsAndValid(cell))
                    {
                        CellData cd = gm.Dungeon.data[cell];
                        if (cd != null && cd.targetPitfallRoom != null) return null;
                    }
                }
            }
            string dest = player.LevelToLoadOnPitfall;
            if (string.IsNullOrEmpty(dest)
                && gm.Dungeon.tileIndices != null
                && gm.Dungeon.tileIndices.tilesetId == GlobalDungeonData.ValidTilesets.CATACOMBGEON
                && room != null && room.area != null
                && room.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.SPECIAL
                && (room.area.PrototypeRoomSpecialSubcategory == PrototypeDungeonRoom.RoomSpecialSubCategory.STANDARD_SHOP
                    || room.area.PrototypeRoomSpecialSubcategory == PrototypeDungeonRoom.RoomSpecialSubCategory.WEIRD_SHOP))
            {
                dest = "tt_nakatomi";
            }
            if (string.IsNullOrEmpty(dest) || dest == "midgamesave") return null;
            if (IsPitSweepExcludedFloor(port, null, dest)) return null;
            return dest;
        }

        private bool HasUncollectedHighValueFloorLoot(Port port)
        {
            if (!port.Sweep.floorLootSummaryDirty) return port.Sweep.cachedHasHighValueLoot;
            port.Sweep.floorLootSummaryDirty = false;
            int count = 0;
            if (port.parallelPunchoutRewardLedger != null && port.parallelPunchoutRewardLedger.PendingCount > 0)
                count += port.parallelPunchoutRewardLedger.PendingCount;
            foreach (object entry in port.Pickups)
            {
                if (entry == null || port.EntryClaimed(entry) || port.EntryPickup(entry) == null) continue;
                if (IsPickupExcludedFromSweep(port, entry)) continue;
                if (IsHighValueLootForPitGuard(port.EntryPickup(entry))) count++;
            }
            port.Sweep.cachedHighValueLootCount = count;
            port.Sweep.cachedHasHighValueLoot = count > 0;
            return port.Sweep.cachedHasHighValueLoot;
        }

        private static bool IsHighValueLootForPitGuard(PickupObject pickup)
        {
            if (pickup == null) return false;
            if (pickup is Gun || pickup is PassiveItem || pickup is KeyBulletPickup) return true;
            if (pickup is SilencerItem) return true;
            if (pickup is PlayerItem) return true;
            HealthPickup hp = pickup as HealthPickup;
            if (hp != null && hp.armorAmount > 0) return true;
            if (pickup is AmmoPickup) return true;
            return false;
        }

        internal bool TryGuardHostPitfallEntry(Port port, PlayerController player, string targetScene, Vector2 pitCenter, bool isFlying)
        {
            if (player == null || string.IsNullOrEmpty(targetScene)) return false;
            string mode = GetPitGuardMode(port);
            if (mode == "AutoCollectOnly") return false;
            float now = Time.unscaledTime;
            if (now < port.Sweep.hostPitGuard.bounceCooldownUntil)
            {
                ApplyAtomicPitReset(port, player, pitCenter, isFlying);
                return true;
            }
            if (port.Sweep.hostPitGuard.confirmTargetKey == targetScene && now < port.Sweep.hostPitGuard.confirmUntil)
            {
                // Confirmed within 3.5s window: allow native transition.
                port.Sweep.hostPitGuard.confirmTargetKey = null;
                port.Sweep.hostPitGuard.confirmUntil = 0f;
                port.Sweep.hostPitGuard.noticeUntil = 0f;
                return false;
            }
            if (mode == "Smart" && !HasUncollectedHighValueFloorLoot(port)) return false;

            port.Sweep.hostPitGuard.confirmTargetKey = targetScene;
            port.Sweep.hostPitGuard.confirmUntil = now + PitSweepConfirmWindow;
            port.Sweep.hostPitGuard.bounceCooldownUntil = now + PitSweepBounceCooldown;
            port.Sweep.hostPitGuard.noticeUntil = port.Sweep.hostPitGuard.confirmUntil;
            int lootCount = port.Sweep.cachedHighValueLootCount;
            port.Sweep.hostPitGuard.cachedNoticeText = Port.MenuText(
                "Floor still has uncollected loot (" + lootCount + "). Jump in again within 3.5s to auto-collect & descend.",
                "本层仍有未拾取战利品（" + lootCount + " 件），3.5 秒内再次跳入将自动回收并进入下一层");
            ApplyAtomicPitReset(port, player, pitCenter, isFlying);
            port.LogBoth("PIT-GUARD-DEFER target=" + targetScene + " loot=" + lootCount
                + " flying=" + isFlying + " pos=" + player.CenterPosition);
            return true;
        }

        private void ApplyAtomicPitReset(Port port, PlayerController player, Vector2 pitCenter, bool isFlying)
        {
            try { player.ClearDodgeRollState(); } catch (Exception) { }
            if (player.specRigidbody != null) player.specRigidbody.Velocity = Vector2.zero;
            player.previousMineCart = null;
            player.LevelToLoadOnPitfall = string.Empty;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            DungeonData data = gm != null && gm.Dungeon != null ? gm.Dungeon.data : null;
            if (isFlying)
            {
                Vector2 dir = (Vector2)player.CenterPosition - pitCenter;
                if (dir.sqrMagnitude < 0.001f) dir = Vector2.down;
                dir.Normalize();
                Vector2 pushed = pitCenter + dir * 1.6f;
                player.transform.position = new Vector3(pushed.x, pushed.y, player.transform.position.z);
                if (player.specRigidbody != null) player.specRigidbody.Reinitialize();
                return;
            }
            if (data != null)
            {
                IntVector2 start = player.CenterPosition.ToIntVector2(VectorConversions.Floor);
                IntVector2 safe;
                if (TryFindNearestSafeFloorCell(port, data, start, out safe))
                {
                    Vector3 target = new Vector3(safe.x + 0.5f, safe.y + 0.5f, player.transform.position.z);
                    player.transform.position = target;
                    if (player.specRigidbody != null) player.specRigidbody.Reinitialize();
                }
            }
        }

        private bool TryFindNearestSafeFloorCell(Port port, DungeonData data, IntVector2 start, out IntVector2 safe)
        {
            safe = start;
            port.Sweep.pitBfsQueue.Clear();
            port.Sweep.pitBfsVisited.Clear();
            port.Sweep.pitBfsQueue.Add(start);
            port.Sweep.pitBfsVisited.Add((start.x & 0xFFFF) | (start.y << 16));
            int head = 0;
            int maxVisited = 64;
            while (head < port.Sweep.pitBfsQueue.Count && head < maxVisited)
            {
                IntVector2 cur = port.Sweep.pitBfsQueue[head++];
                if (data.CheckInBoundsAndValid(cur))
                {
                    CellData cd = data[cur];
                    if (cd != null && cd.type == CellType.FLOOR && !cd.isOccupied)
                    {
                        safe = cur;
                        return true;
                    }
                }
                for (int d = 0; d < 4; d++)
                {
                    IntVector2 next = cur + IntVector2.Cardinals[d];
                    int key = (next.x & 0xFFFF) | (next.y << 16);
                    if (port.Sweep.pitBfsVisited.Add(key) && port.Sweep.pitBfsQueue.Count < maxVisited)
                        port.Sweep.pitBfsQueue.Add(next);
                }
            }
            return false;
        }

        internal bool ShouldDeferRemotePitfallForUnclaimedLoot(Port port, int slot, string targetScene)
        {
            if (slot <= 0 || slot > Port.MaxPeers || string.IsNullOrEmpty(targetScene)) return false;
            if (IsPitSweepExcludedFloor(port, null, targetScene)) return false;
            string mode = GetPitGuardMode(port);
            if (mode == "AutoCollectOnly") return false;
            float now = Time.unscaledTime;
            if (port.Sweep.remotePitfallConfirmScene[slot] == targetScene && now < port.Sweep.remotePitfallConfirmUntil[slot])
            {
                port.Sweep.remotePitfallConfirmScene[slot] = null;
                port.Sweep.remotePitfallConfirmUntil[slot] = 0f;
                return false;
            }
            if (mode == "Smart" && !HasUncollectedHighValueFloorLoot(port)) return false;
            port.Sweep.remotePitfallConfirmScene[slot] = targetScene;
            port.Sweep.remotePitfallConfirmUntil[slot] = now + PitSweepConfirmWindow;
            port.LogBoth("PIT-GUARD-DEFER remote slot=" + slot + " target=" + targetScene + " loot=" + port.Sweep.cachedHighValueLootCount);
            return true;
        }

        internal bool ResetHoverIfStale(Port port, Component controller, FieldInfo hoverField)
        {
            if (controller == null || hoverField == null) return false;
            int id = controller.GetInstanceID();
            float now = Time.unscaledTime;
            float last;
            if (port.Sweep.pitFlightLastHoverAt.TryGetValue(id, out last) && now - last > 0.1f)
            {
                try { hoverField.SetValue(controller, 0f); } catch (Exception) { }
            }
            port.Sweep.pitFlightLastHoverAt[id] = now;
            return true;
        }

        // ---- Phase 2: Single authoritative pit-sweep transaction on host ----
        internal void TryCommitPitSweepOnce(Port port, uint epoch, int floorGen, FloorDescriptor floor, string targetScene)
        {
            if (port.IsClient || !port.hosting || !port.sessionStarted) return;
            if (port.pitSweepInProgress) return;
            if (IsPitSweepCommitted(port, epoch, floorGen)) return;
            if (!IsFloorTransitionApplicableForPitSweep(port, floor, targetScene)) return;

            port.lastPitSweepEpoch = epoch;
            port.lastPitSweepFloor = floorGen;
            port.pitSweepInProgress = true;
            port.pendingFloorSweepReport.Clear();
            int sweptHost = 0, sweptRemote = 0, carryover = 0, coinsSwept = 0, punchoutFlushed = 0, skipped = 0;
            port.floorSweepSilentDepth++;
            try
            {
                // 1) A floor change acquires or carries rewards, never redrops them in the old room.
                GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
                PlayerController hostPlayer = gm != null ? gm.PrimaryPlayer : null;
                port.FlushPendingParallelPunchoutLedgerForPitSweep(floorGen, delegate(int slot, int pickupId)
                {
                    PickupObject prefab = null;
                    object state = null;
                    bool acquired = false;
                    try
                    {
                        prefab = PickupObjectDatabase.GetById(pickupId);
                        string failReason;
                        bool key = slot < MinigameAuthorityWire.MaxParallelKeys;
                        acquired = Port.IsOrdinarySharedKey(prefab)
                            ? port.CreditSharedKeyPickup(port.TakePickupNetId(), (KeyBulletPickup)prefab)
                            : TryCapturePickupStateForSweep(prefab, out state, out failReason)
                            && hostPlayer != null && (key || (sweptHost + sweptRemote < PitSweepImmediateQuota
                            && CanHostAcceptSweptPickup(hostPlayer, prefab, state)))
                            && port.TryAcquireSharedPickup(state, null, hostPlayer);
                        if (acquired) RecordHostSweepReportItem(port, prefab);
                    }
                    catch (Exception ex)
                    {
                        port.LogBoth("PIT-SWEEP-PUNCHOUT item=" + pickupId + " error=" + ex.Message);
                    }
                    // This sweep runs once. Transfer even uncaptured slots by ID before floor cleanup.
                    if (acquired) sweptHost++;
                    else if (EnqueuePitSweepCarryover(port, floorGen, state, prefab, port.participantId, pickupId)) carryover++;
                    else { skipped++; return false; }
                    punchoutFlushed++;
                    return true;
                });

                // 2) Route grounded floor coins through authoritative currency ledgers.
                port.scratchSweepCoins.Clear();
                foreach (KeyValuePair<uint, WorldCoin> pair in port.currencyState.worldCoins)
                {
                    WorldCoin coin = pair.Value;
                    if (coin == null || coin.phase != Port.CoinPhaseGrounded || coin.floor != floorGen) continue;
                    if (port.currencyState.coinTerminals.IsTerminal(coin.coinId)) continue;
                    if (coin.isMeta) { skipped++; continue; }
                    port.scratchSweepCoins.Add(coin);
                }
                for (int i = 0; i < port.scratchSweepCoins.Count; i++)
                {
                    WorldCoin coin = port.scratchSweepCoins[i];
                    try
                    {
                        if (coin.phase != Port.CoinPhaseGrounded || port.currencyState.coinTerminals.IsTerminal(coin.coinId)) continue;
                        if (coin.personalOwnerSlot >= 0)
                            port.GrantPersonalCoinReturn(coin, (byte)coin.personalOwnerSlot, 0u, default(PeerHandle));
                        else
                            port.GrantTeamIncome(coin, 0, 0u, default(PeerHandle));
                        coinsSwept += coin.amount > 0 ? coin.amount : 1;
                    }
                    catch (Exception) { skipped++; }
                }
                if (coinsSwept > 0)
                {
                    port.pendingFloorSweepReport.coins += coinsSwept;
                    port.pendingFloorSweepReport.totalItems++;
                }

                // 3) Authoritatively sweep tracked ground pickups.
                port.ClearScratchPickups();
                foreach (object entry in port.Pickups)
                {
                    if (entry != null && !port.EntryClaimed(entry) && port.EntryPickup(entry) != null)
                        port.AddScratchPickup(entry);
                }
                for (int i = 0; i < port.ScratchPickupCount; i++)
                {
                    object entry = port.ScratchPickupAt(i);
                    if (entry == null || port.EntryClaimed(entry) || port.EntryPickup(entry) == null) continue;
                    try
                    {
                        if (IsPickupExcludedFromSweep(port, entry)) { skipped++; continue; }
                        PickupObject pickup = port.EntryPickup(entry);
                        // Cancel in-progress rat theft if pickup is still alive.
                        if (port.HasActiveRatTheft(port.EntryNetId(entry)) || pickup.IsBeingEyedByRat)
                            port.NotifyHostPickupClaimedForRatTheft(entry, 0);

                        // No recipient, quota, or personal carryover for a shared key. The
                        // normal winner path retires the object and credits its netId once.
                        if (Port.IsOrdinarySharedKey(pickup))
                        {
                            port.CommitHostPickup(entry, 0);
                            if (port.EntryClaimed(entry)) { sweptHost++; RecordHostSweepReportItem(port, pickup); }
                            else skipped++;
                            continue;
                        }
                        byte targetSlot;
                        Guid targetGuid;
                        bool immediateOk = SelectPitSweepRecipient(port, entry, hostPlayer,
                            sweptHost + sweptRemote < PitSweepImmediateQuota && port.HasHostPickupCapacity(1),
                            out targetSlot, out targetGuid);

                        if (immediateOk)
                        {
                            if (targetSlot == 0)
                            {
                                if (hostPlayer != null && MarkKeyBulletNotDuplicate(pickup)
                                    && port.TryAcquireSharedPickup(port.EntryState(entry), pickup, hostPlayer))
                                {
                                    port.CommitHostPickup(entry, 0);
                                    sweptHost++;
                                    RecordHostSweepReportItem(port, pickup);
                                    continue;
                                }
                            }
                            else if (targetSlot <= Port.MaxPeers)
                            {
                                if (MarkKeyBulletNotDuplicate(pickup))
                                {
                                    port.CommitHostPickup(entry, targetSlot);
                                    sweptRemote++;
                                    continue;
                                }
                            }
                        }
                        if (targetGuid != Guid.Empty)
                        {
                            object safeState;
                            string failReason;
                            if (TryCapturePickupStateForSweep(pickup, out safeState, out failReason))
                            {
                                port.CommitHostPickup(entry, 255);
                                EnqueuePitSweepCarryover(port, floorGen, safeState, pickup, targetGuid);
                                carryover++;
                                continue;
                            }
                        }
                        skipped++;
                    }
                    catch (Exception) { skipped++; }
                }
            }
            finally
            {
                if (port.floorSweepSilentDepth > 0) port.floorSweepSilentDepth--;
                port.pitSweepInProgress = false;
                port.ClearScratchPickups();
                port.scratchSweepCoins.Clear();
            }
            port.LogBoth("FLOOR-PIT-SWEEP floor=" + floorGen + " target=" + targetScene
                + " sweptHost=" + sweptHost + " sweptRemote=" + sweptRemote
                + " carryover=" + carryover + " coins=" + coinsSwept
                + " punchoutFlushed=" + punchoutFlushed + " skipped=" + skipped);
        }

        // Keep the destination for ledger retries: the original mech room is no longer reachable.
        private static Vector2 RatCollapseDropPosition(Vector2 center, int index)
        {
            float angle = index * 0.85f;
            float radius = index == 0 ? 0f : 0.75f + 0.18f * (index % 4);
            return center + new Vector2(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius);
        }

        internal bool TryRedropRatPunchoutEntry(Port port, DeferredRewardEntry entry, RatCollapseDrops drops)
        {
            port.floorSweepSilentDepth++;
            try
            {
                return Port.TryDeliverParallelPunchoutSlots(entry, delegate(int slot, int pickupId)
                {
                    Vector2 targetPos = RatCollapseDropPosition(drops.center, drops.flushed);
                    if (!TryRedropRatPunchoutPickup(port, pickupId, targetPos)) { drops.skipped++; return false; }
                    drops.flushed++;
                    return true;
                });
            }
            finally { port.floorSweepSilentDepth--; }
        }

        private bool TryRedropRatPunchoutPickup(Port port, int pickupId, Vector2 targetPos)
        {
            object spawned = null;
            try
            {
                PickupObject prefab = PickupObjectDatabase.GetById(pickupId);
                if (prefab == null) return false;
                object state = Port.CapturePickupState(prefab);
                if (state != null)
                    spawned = port.CreateOwnedSharedPickup(port.TakePickupNetId(), port.CopyState(state), targetPos, Guid.Empty);
                if (spawned == null)
                    return prefab.gameObject != null
                        && LootEngine.SpawnItem(prefab.gameObject, targetPos, Vector2.zero, 0f, false, true, false) != null;
                port.PublishPickupDefinition(spawned);
                return true;
            }
            catch (Exception)
            {
                // CreateOwnedSharedPickup already tracked the pickup if only publication threw.
                return spawned != null;
            }
        }

        // 老鼠 Boss 房同层地面塌陷（1→2 阶段、2→3 阶段）未捡掉落重投到下层房间地面。
        // 不跨楼层清扫，只在地面突然塌陷的非加载跳转时触发。
        internal void RelocateRatPhaseCollapseLoot(Port port, RoomHandler srcRoom, RoomHandler dstRoom, string phaseTag)
        {
            if (port.IsClient || !port.hosting || !port.sessionStarted || srcRoom == null || dstRoom == null) return;
            if (srcRoom.area == null || dstRoom.area == null) return;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return;

            int srcRoomKey = Port.NetworkRoomKey(srcRoom.area.basePosition);
            if (!port.ratCollapseRelocatedRooms.Add(srcRoomKey)) return;

            IntVector2 bestCell = dstRoom.GetBestRewardLocation(IntVector2.One);
            Vector2 dropPos = bestCell != IntVector2.Zero ? bestCell.ToCenterVector2() : dstRoom.area.UnitCenter;

            int relocated = 0;
            int punchoutFlushed = 0;
            int skipped = 0;

            port.ClearScratchPickups();
            port.floorSweepSilentDepth++;
            try
            {
                if (phaseTag == "rat-phase2-to-3" && port.parallelPunchoutRewardLedger.PendingCount > 0)
                {
                    RatCollapseDrops drops = new RatCollapseDrops { center = dropPos };
                    port.parallelPunchoutRewardLedger.ForEachPending(port.hostFloorCounter, delegate(DeferredRewardEntry entry)
                    {
                        if (TryRedropRatPunchoutEntry(port, entry, drops)) port.parallelPunchoutRewardLedger.MarkSpawned(entry);
                        else entry.context = drops;
                    });
                    punchoutFlushed = drops.flushed;
                    skipped += drops.skipped;
                }

                foreach (object entry in port.Pickups)
                {
                    if (IsPickupExcludedFromSweep(port, entry)) continue;
                    if (port.EntryPickup(entry) == null || port.EntryPickup(entry).transform == null) continue;
                    Vector2 pos = port.EntryPickup(entry).transform.position;
                    RoomHandler pickupRoom = gm.Dungeon.data.GetAbsoluteRoomFromPosition(
                        pos.ToIntVector2(VectorConversions.Floor));
                    if (!ReferenceEquals(pickupRoom, srcRoom)) continue;
                    port.AddScratchPickup(entry);
                }

                for (int i = 0; i < port.ScratchPickupCount; i++)
                {
                    object entry = port.ScratchPickupAt(i);
                    if (entry == null || port.EntryClaimed(entry) || port.EntryPickup(entry) == null || port.EntryState(entry) == null) continue;
                    object redropState = port.CopyState(port.EntryState(entry));
                    Guid redropOwner = port.EntryOwner(entry);
                    Vector2 targetPos = RatCollapseDropPosition(dropPos, relocated + punchoutFlushed);
                    try
                    {
                        port.CommitHostPickup(entry, 255);
                        object spawned = port.CreateOwnedSharedPickup(port.TakePickupNetId(), redropState, targetPos, redropOwner);
                        if (spawned != null)
                        {
                            port.PublishPickupDefinition(spawned);
                            relocated++;
                        }
                        else
                        {
                            skipped++;
                        }
                    }
                    catch (Exception) { skipped++; }
                }
            }
            finally
            {
                if (port.floorSweepSilentDepth > 0) port.floorSweepSilentDepth--;
                port.ClearScratchPickups();
            }

            if (relocated > 0 || punchoutFlushed > 0 || skipped > 0)
            {
                port.LogBoth("RAT-COLLAPSE-REDROP phase=" + phaseTag + " floor=" + port.hostFloorCounter
                    + " relocated=" + relocated + " punchout=" + punchoutFlushed + " skipped=" + skipped);
            }
        }

        private bool IsPickupExcludedFromSweep(Port port, object entry)
        {
            if (entry == null || port.EntryClaimed(entry) || port.EntryPickup(entry) == null || port.EntryState(entry) == null) return true;
            PickupObject pickup = port.EntryPickup(entry);
            // Exclude rainbow-chest mutually exclusive remaining items.
            if (port.EntryHasRainbowGroup(entry)) return true;
            // Exclude unpicked or mimic pedestals.
            if (port.EntryPedestal(entry) != null && (port.EntryPedestal(entry).pickedUp || port.EntryPedestal(entry).IsMimic)) return true;
            // Exclude active gun-soul piles, jail keys, quest/puzzle/note items.
            if (port.droppingGunSoulIntoPile || pickup is PileOfDarkSoulsPickup || pickup is NPCCellKeyItem
                || pickup is RobotArmItem || pickup is RobotArmBalloonsItem || pickup is SimplePuzzleItem
                || pickup is FragileGunItemPiece || pickup is NotePassiveItem) return true;
            // Exclude falling debris.
            if (port.EntryDebris(entry) != null)
            {
                if (DebrisIsFallingField != null)
                {
                    try { if ((bool)DebrisIsFallingField.GetValue(port.EntryDebris(entry))) return true; }
                    catch (Exception) { }
                }
                if (DebrisIsPitFallingField != null)
                {
                    try { if ((bool)DebrisIsPitFallingField.GetValue(port.EntryDebris(entry))) return true; }
                    catch (Exception) { }
                }
            }
            // Exclude player-dropped guns/items (flags & 1 = HasBeenPickedUp/m_pickedUpThisRun; Gun flags & 8 = HasEverBeenAcquired).
            if (port.StateKind(port.EntryState(entry)) >= 1 && port.StateKind(port.EntryState(entry)) <= 3)
            {
                if ((port.StateFlags(port.EntryState(entry)) & 1) != 0) return true;
                if (port.StateKind(port.EntryState(entry)) == 1 && (port.StateFlags(port.EntryState(entry)) & 8) != 0) return true;
            }
            // Exclude unpaid shop items (vanilla + generic third-party shop controllers).
            if (IsUnpaidShopPickup(pickup)) return true;
            // Exclude non-equipment / unregistered external wire items.
            if (Port.EquipmentKind(pickup) == 0 && !(pickup is HealthPickup) && !(pickup is AmmoPickup)
                && !(pickup is KeyBulletPickup) && !(pickup is SilencerItem)) return true;
            return false;
        }

        private static bool IsUnpaidShopPickup(PickupObject pickup)
        {
            if (pickup == null) return true;
            if (pickup.IsBeingSold) return true;
            Transform t = pickup.transform;
            if (t != null)
            {
                if (t.GetComponentInParent<ShopItemController>() != null) return true;
                if (t.GetComponentInParent<BaseShopController>() != null) return true;
                if (t.GetComponentInParent<ShopSubsidiaryZone>() != null) return true;
            }
            // Generic shop-room fallback for third-party shop interactables (never inspect PickupObject/RewardPedestal itself).
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            RoomHandler room = gm != null && gm.Dungeon != null && gm.Dungeon.data != null
                ? gm.Dungeon.data.GetAbsoluteRoomFromPosition(pickup.transform.position.IntXY(VectorConversions.Floor))
                : null;
            if (room != null && room.area != null
                && (room.area.PrototypeRoomSpecialSubcategory == PrototypeDungeonRoom.RoomSpecialSubCategory.STANDARD_SHOP
                    || room.area.PrototypeRoomSpecialSubcategory == PrototypeDungeonRoom.RoomSpecialSubCategory.WEIRD_SHOP))
            {
                MonoBehaviour[] comps = pickup.GetComponents<MonoBehaviour>();
                for (int i = 0; i < comps.Length; i++)
                {
                    MonoBehaviour mb = comps[i];
                    if (mb == null || mb is PickupObject || mb is RewardPedestal || !(mb is IPlayerInteractable)) continue;
                    if (HasUnpaidPriceOnInteractable(mb)) return true;
                }
            }
            return false;
        }

        private static bool HasUnpaidPriceOnInteractable(MonoBehaviour interactable)
        {
            Type type = interactable.GetType();
            ShopPriceAccessor acc;
            if (!ShopInteractablePriceCache.TryGetValue(type, out acc))
            {
                acc = new ShopPriceAccessor();
                string[] priceNames = new string[] { "CurrentPrice", "ModifiedPrice", "PurchasePrice", "price", "cost" };
                for (int i = 0; i < priceNames.Length; i++)
                {
                    acc.priceProp = type.GetProperty(priceNames[i], BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    if (acc.priceProp != null) break;
                    acc.priceField = type.GetField(priceNames[i], BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    if (acc.priceField != null) break;
                }
                acc.purchasedProp = type.GetProperty("Purchased", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                acc.purchasedField = type.GetField("m_purchased", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                ShopInteractablePriceCache[type] = acc;
            }
            try
            {
                if (acc.purchasedProp != null && acc.purchasedProp.PropertyType == typeof(bool) && (bool)acc.purchasedProp.GetValue(interactable, null))
                    return false;
                if (acc.purchasedField != null && acc.purchasedField.FieldType == typeof(bool) && (bool)acc.purchasedField.GetValue(interactable))
                    return false;
                object val = acc.priceProp != null ? acc.priceProp.GetValue(interactable, null)
                    : (acc.priceField != null ? acc.priceField.GetValue(interactable) : null);
                if (val is int && (int)val > 0) return true;
                if (val is float && (float)val > 0f) return true;
            }
            catch (Exception) { }
            return false;
        }

        private static bool MarkKeyBulletNotDuplicate(PickupObject pickup)
        {
            KeyBulletPickup key = pickup as KeyBulletPickup;
            if (key == null || KeyBulletPickedField == null) return true;
            try
            {
                if ((bool)KeyBulletPickedField.GetValue(key)) return false;
            }
            catch (Exception) { }
            return true;
        }

        private bool CanHostAcceptSweptPickup(PlayerController hostPlayer, PickupObject pickup, object state)
        {
            if (hostPlayer == null || hostPlayer.healthHaver == null || hostPlayer.healthHaver.IsDead || hostPlayer.IsGhost)
                return false;
            if (pickup is SilencerItem) return true;
            if (pickup is KeyBulletPickup) return true;
            HealthPickup hp = pickup as HealthPickup;
            if (hp != null)
            {
                if (hp.armorAmount > 0) return true;
                if (hp.healAmount > 0f)
                {
                    float maxHp = hostPlayer.healthHaver.GetMaxHealth();
                    return maxHp > 0f && hostPlayer.healthHaver.GetCurrentHealth() < maxHp;
                }
                return false;
            }
            AmmoPickup ammo = pickup as AmmoPickup;
            if (ammo != null)
            {
                if (hostPlayer.inventory == null || hostPlayer.inventory.AllGuns == null) return false;
                List<Gun> guns = hostPlayer.inventory.AllGuns;
                for (int i = 0; i < guns.Count; i++)
                {
                    Gun g = guns[i];
                    if (g != null && !g.InfiniteAmmo && g.CanGainAmmo && g.ammo < g.AdjustedMaxAmmo)
                        return true;
                }
                return false;
            }
            // Curse safety (< 10 to prevent spawning Lord of the Jammed).
            float itemCurse = EstimatePickupCurse(pickup);
            if (itemCurse > 0f && hostPlayer.stats != null
                && hostPlayer.stats.GetStatValue(PlayerStats.StatType.Curse) + itemCurse >= 10f)
                return false;
            // Active item capacity check (do not overwrite existing active item).
            PlayerItem active = pickup as PlayerItem;
            if (active != null && !(pickup is SilencerItem))
            {
                int held = hostPlayer.activeItems != null ? hostPlayer.activeItems.Count : 0;
                int cap = hostPlayer.maxActiveItemsHeld;
                if (cap < 1) cap = 1;
                if (held >= cap) return false;
            }
            return true;
        }

        private static bool TryCapturePickupStateForSweep(PickupObject pickup, out object state, out string failReason)
        {
            state = null;
            failReason = null;
            if (pickup == null)
            {
                failReason = "null-pickup";
                return false;
            }
            state = Port.CapturePickupState(pickup);
            if (state == null)
            {
                failReason = "capture-failed";
                return false;
            }
            return true;
        }

        private static float EstimatePickupCurse(PickupObject pickup)
        {
            float curse = 0f;
            PassiveItem passive = pickup as PassiveItem;
            if (passive != null && passive.passiveStatModifiers != null)
            {
                for (int i = 0; i < passive.passiveStatModifiers.Length; i++)
                    if (passive.passiveStatModifiers[i].statToBoost == PlayerStats.StatType.Curse)
                        curse += passive.passiveStatModifiers[i].amount;
            }
            Gun gun = pickup as Gun;
            if (gun != null && gun.passiveStatModifiers != null)
            {
                for (int i = 0; i < gun.passiveStatModifiers.Length; i++)
                    if (gun.passiveStatModifiers[i].statToBoost == PlayerStats.StatType.Curse)
                        curse += gun.passiveStatModifiers[i].amount;
            }
            return curse;
        }

        private bool IsRemoteSlotHealthyForImmediateSweep(Port port, int slot)
        {
            if (slot <= 0 || slot > Port.MaxPeers) return false;
            Peer peer;
            if (!TryGetConnectedPeerBySlot(port, slot, out peer)) return false;
            if (port.IsDownedOrGhost(slot)) return false;
            return true;
        }

        private bool TryGetConnectedPeerBySlot(Port port, int slot, out Peer found)
        {
            found = null;
            foreach (Peer peer in port.peers.Values)
            {
                if (peer != null && peer.assignedSlot == slot && peer.lastRx < Port.PeerTimeout && peer.participantId != Guid.Empty)
                {
                    found = peer;
                    return true;
                }
            }
            return false;
        }

        private bool SelectPitSweepRecipient(Port port, object entry, PlayerController hostPlayer, bool allowImmediate,
            out byte slot, out Guid targetGuid)
        {
            slot = 255;
            targetGuid = Guid.Empty;
            PickupObject pickup = port.EntryPickup(entry);
            // Private ownership strictly honored: never transfer to another player.
            if (port.EntryOwner(entry) != Guid.Empty)
            {
                targetGuid = port.EntryOwner(entry);
                if (port.EntryOwner(entry) == port.participantId)
                {
                    if (allowImmediate && CanHostAcceptSweptPickup(hostPlayer, pickup, port.EntryState(entry)))
                    {
                        slot = 0;
                        return true;
                    }
                    return false;
                }
                foreach (Peer peer in port.peers.Values)
                {
                    if (peer != null && peer.participantId == port.EntryOwner(entry) && peer.assignedSlot > 0 && peer.assignedSlot <= Port.MaxPeers)
                    {
                        if (allowImmediate && IsRemoteSlotHealthyForImmediateSweep(port, peer.assignedSlot)
                            && (port.pickupWireMap == null || port.pickupWireMap.ToWirePickupId(port.StatePickupId(port.EntryState(entry))) >= 0))
                        {
                            slot = (byte)peer.assignedSlot;
                            return true;
                        }
                        return false;
                    }
                }
                return false;
            }

            // Public drops: conservative rules for cursed items & active items (host only; never force onto remote).
            bool hostOnly = (pickup is PlayerItem && !(pickup is SilencerItem)) || EstimatePickupCurse(pickup) > 0f;
            if (hostOnly || pickup is HealthPickup || pickup is AmmoPickup || pickup is KeyBulletPickup || pickup is SilencerItem)
            {
                if (CanHostAcceptSweptPickup(hostPlayer, pickup, port.EntryState(entry)))
                {
                    targetGuid = port.participantId;
                    if (allowImmediate) { slot = 0; return true; }
                    return false;
                }
                return false;
            }

            // Round-robin public equipment across healthy online slots.
            int totalSlots = Port.MaxPeers + 1;
            for (int step = 0; step < totalSlots; step++)
            {
                int candidate = (port.Sweep.sweepRoundRobinCursor + step) % totalSlots;
                if (candidate == 0)
                {
                    if (CanHostAcceptSweptPickup(hostPlayer, pickup, port.EntryState(entry)))
                    {
                        port.Sweep.sweepRoundRobinCursor = (candidate + 1) % totalSlots;
                        targetGuid = port.participantId;
                        if (allowImmediate) { slot = 0; return true; }
                        return false;
                    }
                }
                else
                {
                    Peer remote;
                    if (TryGetConnectedPeerBySlot(port, candidate, out remote)
                        && (port.pickupWireMap == null || port.pickupWireMap.ToWirePickupId(port.StatePickupId(port.EntryState(entry))) >= 0))
                    {
                        port.Sweep.sweepRoundRobinCursor = (candidate + 1) % totalSlots;
                        targetGuid = remote.participantId;
                        if (allowImmediate && IsRemoteSlotHealthyForImmediateSweep(port, candidate))
                        {
                            slot = (byte)candidate;
                            return true;
                        }
                        return false;
                    }
                }
            }
            return false;
        }

        private bool EnqueuePitSweepCarryover(Port port, int sourceFloor, object state, PickupObject pickup, Guid targetGuid, int pickupId = -1)
        {
            if (pickupId < 0 && state != null) pickupId = port.StatePickupId(state);
            if (pickupId < 0 || targetGuid == Guid.Empty) return false;
            PitSweepCarryoverPayload payload = new PitSweepCarryoverPayload
            {
                state = state != null ? port.CopyState(state) : null,
                pickupId = pickupId,
                displayName = pickup != null && state != null ? pickup.EncounterNameOrDisplayName : ("#" + pickupId)
            };
            DeferredRewardEntry entry = port.pitSweepCarryoverLedger.Enqueue(
                sourceFloor, DeferredRewardSourceKind.PitSweepCarryover,
                pickupId, (uint)port.TakePickupNetId(), 0, null, Time.unscaledTime, payload, null);
            if (entry != null)
            {
                entry.allowCrossFloorCarryover = true;
                entry.targetParticipantId = targetGuid;
                entry.maxCarryoverFloor = sourceFloor + PitSweepCarryoverMaxFloors;
            }
            return entry != null;
        }

        internal void TickPitGuard(Port port)
        {
            float now = Time.unscaledTime;
            if (port.Sweep.hostPitGuard.confirmUntil > 0f && now >= port.Sweep.hostPitGuard.confirmUntil)
            {
                port.Sweep.hostPitGuard.confirmTargetKey = null;
                port.Sweep.hostPitGuard.confirmUntil = 0f;
            }
            if (port.Sweep.clientPitSweepWindowActive && now >= port.Sweep.clientPitSweepWindowUntil)
            {
                port.Sweep.clientPitSweepWindowActive = false;
                if (port.pendingFloorSweepReport.totalItems > 0 && !port.pendingFloorSweepReport.armedForFloor)
                {
                    port.pendingFloorSweepReport.armedForFloor = true;
                    BuildSweepReportStrings(port);
                }
            }
        }

        internal bool TryDeliverPitSweepCarryoverEntry(Port port, DeferredRewardEntry entry)
        {
            if (port.pitSweepCarryoverDeliveredThisFrame >= PitSweepDeferredPerFrame) return false;
            PitSweepCarryoverPayload payload = entry.context as PitSweepCarryoverPayload;
            if (payload == null) return false;
            PickupObject prefab = PickupObjectDatabase.GetById(payload.pickupId);
            if (prefab == null) return false;
            if (payload.state == null)
            {
                string failReason;
                if (!TryCapturePickupStateForSweep(prefab, out payload.state, out failReason)) return false;
            }
            if (Port.IsOrdinarySharedKey(prefab))
            {
                if (!port.CreditSharedKeyPickup(port.TakePickupNetId(), (KeyBulletPickup)prefab)) return false;
                port.pitSweepCarryoverDeliveredThisFrame++;
                RecordHostSweepReportItem(port, prefab);
                return true;
            }
            GameManager gm = port.pitSweepCarryoverGm;
            if (entry.targetParticipantId == port.participantId)
            {
                PlayerController hostPlayer = gm != null ? gm.PrimaryPlayer : null;
                if (hostPlayer == null || hostPlayer.healthHaver == null || hostPlayer.healthHaver.IsDead || hostPlayer.IsGhost)
                    return false;
                if (port.TryAcquireSharedPickup(payload.state, null, hostPlayer))
                {
                    port.pitSweepCarryoverDeliveredThisFrame++;
                    RecordHostSweepReportItem(port, prefab);
                    port.LogBoth("PIT-SWEEP-CARRYOVER-DELIVER slot=0 item=" + payload.pickupId + " floor=" + port.hostFloorCounter);
                    return true;
                }
                return false;
            }
            foreach (Peer peer in port.peers.Values)
            {
                if (peer != null && peer.participantId == entry.targetParticipantId
                    && peer.assignedSlot > 0 && peer.assignedSlot <= Port.MaxPeers
                    && IsRemoteSlotHealthyForImmediateSweep(port, peer.assignedSlot))
                {
                    Vector2 pos = gm != null && gm.PrimaryPlayer != null ? (Vector2)gm.PrimaryPlayer.CenterPosition : Vector2.zero;
                    if (port.CommitDirectHostPickup(prefab, (byte)peer.assignedSlot, pos))
                    {
                        port.pitSweepCarryoverDeliveredThisFrame++;
                        port.LogBoth("PIT-SWEEP-CARRYOVER-DELIVER slot=" + peer.assignedSlot + " item=" + payload.pickupId + " floor=" + port.hostFloorCounter);
                        return true;
                    }
                    return false;
                }
            }
            return false;
        }

        internal void TickPitSweepCarryover(Port port)
        {
            if (port.IsClient || !port.hosting || !port.sessionStarted) return;
            if (port.pitSweepCarryoverLedger.PendingCount == 0) return;
            if (port.IsHostOrClientLoading() || !port.LocalVitalsReady()) return;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.IsPaused || gm.IsFoyer) return;
            port.EnsureCarryoverCallbacks();
            port.pitSweepCarryoverDeliveredThisFrame = 0;
            port.pitSweepCarryoverGm = gm;
            port.floorSweepSilentDepth++;
            try
            {
                port.pitSweepCarryoverLedger.Tick(port.hostFloorCounter, Time.unscaledTime,
                    port.cachedPitSweepCarryoverCallback, port.cachedPitSweepLogBoth);
            }
            finally
            {
                port.pitSweepCarryoverGm = null;
                if (port.floorSweepSilentDepth > 0) port.floorSweepSilentDepth--;
            }
        }

        private void RecordHostSweepReportItem(Port port, PickupObject pickup)
        {
            if (pickup == null) return;
            port.pendingFloorSweepReport.totalItems++;
            KeyBulletPickup key = pickup as KeyBulletPickup;
            if (key != null)
            {
                if (key.IsRatKey) port.pendingFloorSweepReport.ratKeys++;
                else port.pendingFloorSweepReport.keys++;
                return;
            }
            if (pickup is SilencerItem) { port.pendingFloorSweepReport.blanks++; return; }
            HealthPickup hp = pickup as HealthPickup;
            if (hp != null && hp.armorAmount > 0) { port.pendingFloorSweepReport.armor += hp.armorAmount; return; }
            if (pickup is AmmoPickup) { port.pendingFloorSweepReport.ammo++; return; }
            port.pendingFloorSweepReport.equipment++;
            string name = pickup.EncounterNameOrDisplayName;
            if (!string.IsNullOrEmpty(name))
            {
                if (port.pendingFloorSweepReport.highlight1 == null) port.pendingFloorSweepReport.highlight1 = name;
                else if (port.pendingFloorSweepReport.highlight2 == null) port.pendingFloorSweepReport.highlight2 = name;
            }
        }

        internal void RecordClientAutoSweptPickup(Port port, int pickupId)
        {
            if (!port.IsClient) return;
            if (!port.Sweep.clientPitSweepWindowActive && !port.IsHostOrClientLoading()) return;
            PickupObject prefab = PickupObjectDatabase.GetById(pickupId);
            if (prefab != null) RecordHostSweepReportItem(port, prefab);
            else port.pendingFloorSweepReport.totalItems++;
            port.pendingFloorSweepReport.armedForFloor = true;
            BuildSweepReportStrings(port);
        }

        private void BuildSweepReportStrings(Port port)
        {
            port.Sweep.sweepTextBuilder.Length = 0;
            port.pendingFloorSweepReport.cachedTitle = Port.MenuText(
                "Auto-collected items from previous floor",
                "已自动回收上一层遗留战利品");
            if (port.pendingFloorSweepReport.equipment > 0)
            {
                port.Sweep.sweepTextBuilder.Append(Port.MenuText("Gear x", "装备 x")).Append(port.pendingFloorSweepReport.equipment);
                if (!string.IsNullOrEmpty(port.pendingFloorSweepReport.highlight1))
                {
                    port.Sweep.sweepTextBuilder.Append(" (").Append(port.pendingFloorSweepReport.highlight1);
                    if (!string.IsNullOrEmpty(port.pendingFloorSweepReport.highlight2))
                        port.Sweep.sweepTextBuilder.Append(", ").Append(port.pendingFloorSweepReport.highlight2);
                    port.Sweep.sweepTextBuilder.Append(')');
                }
            }
            AppendSweepCount(port, port.pendingFloorSweepReport.ratKeys, "Rat Key x", "老鼠钥匙 x");
            AppendSweepCount(port, port.pendingFloorSweepReport.keys, "Key x", "钥匙 x");
            AppendSweepCount(port, port.pendingFloorSweepReport.blanks, "Blank x", "空响弹 x");
            AppendSweepCount(port, port.pendingFloorSweepReport.armor, "Armor x", "护甲 x");
            AppendSweepCount(port, port.pendingFloorSweepReport.ammo, "Ammo x", "弹药 x");
            AppendSweepCount(port, port.pendingFloorSweepReport.coins, "Shells x", "弹壳 x");
            port.pendingFloorSweepReport.cachedDetail = port.Sweep.sweepTextBuilder.ToString();
        }

        private void AppendSweepCount(Port port, int count, string en, string zh)
        {
            if (count <= 0) return;
            if (port.Sweep.sweepTextBuilder.Length > 0) port.Sweep.sweepTextBuilder.Append("  ");
            port.Sweep.sweepTextBuilder.Append(Port.MenuText(en, zh)).Append(count);
        }

        internal void DrawPitGuardAndSweepHud(Port port)
        {
            if (!port.sessionStarted) return;
            if (Event.current == null || Event.current.type != EventType.Repaint) return;
            float now = Time.unscaledTime;
            if (now < port.Sweep.hostPitGuard.noticeUntil && !string.IsNullOrEmpty(port.Sweep.hostPitGuard.cachedNoticeText))
            {
                float w = Mathf.Min(Screen.width * 0.65f, 640f);
                float h = 38f;
                Rect box = new Rect((Screen.width - w) * 0.5f, Screen.height * 0.14f, w, h);
                Color prev = GUI.color;
                GUI.color = new Color(0.08f, 0.08f, 0.12f, 0.88f);
                GUI.Box(box, GUIContent.none);
                GUI.color = new Color(1f, 0.86f, 0.35f, 1f);
                GUI.Label(new Rect(box.x + 12f, box.y + 8f, box.width - 24f, box.height - 16f), port.Sweep.hostPitGuard.cachedNoticeText);
                GUI.color = prev;
            }
            if (port.pendingFloorSweepReport.armedForFloor && port.pendingFloorSweepReport.totalItems > 0)
            {
                if (port.IsHostOrClientLoading()) return;
                GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
                PlayerController player = gm != null ? gm.PrimaryPlayer : null;
                if (player == null || player.CurrentInputState != PlayerInputState.AllInput) return;
                if (port.pendingFloorSweepReport.readyAt <= 0f)
                {
                    port.pendingFloorSweepReport.readyAt = now + PitSweepReportDelay;
                    port.pendingFloorSweepReport.expiresAt = port.pendingFloorSweepReport.readyAt + PitSweepReportDuration;
                    return;
                }
                if (now < port.pendingFloorSweepReport.readyAt) return;
                if (now >= port.pendingFloorSweepReport.expiresAt)
                {
                    port.pendingFloorSweepReport.Clear();
                    return;
                }
                float alpha = Mathf.Clamp01((port.pendingFloorSweepReport.expiresAt - now) / 0.6f);
                float w = Mathf.Min(Screen.width * 0.62f, 600f);
                float h = 54f;
                Rect box = new Rect((Screen.width - w) * 0.5f, Screen.height * 0.21f, w, h);
                Color prev = GUI.color;
                GUI.color = new Color(0.07f, 0.11f, 0.16f, 0.88f * alpha);
                GUI.Box(box, GUIContent.none);
                GUI.color = new Color(0.55f, 0.95f, 0.65f, alpha);
                GUI.Label(new Rect(box.x + 12f, box.y + 6f, box.width - 24f, 20f), port.pendingFloorSweepReport.cachedTitle ?? "");
                GUI.color = new Color(0.95f, 0.95f, 0.95f, alpha);
                GUI.Label(new Rect(box.x + 12f, box.y + 26f, box.width - 24f, 22f), port.pendingFloorSweepReport.cachedDetail ?? "");
                GUI.color = prev;
            }
        }
    }
}
