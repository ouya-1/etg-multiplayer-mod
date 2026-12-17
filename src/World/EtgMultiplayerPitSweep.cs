using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using BepInEx.Configuration;
using Dungeonator;
using HutongGames.PlayMaker;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // #7: Pitfall floor-transition guard + authoritative floor loot sweep + cross-floor carryover.
        private const int PitSweepImmediateQuota = 24;
        private const int PitSweepDeferredPerFrame = 2;
        private const float PitSweepBounceCooldown = 0.35f;
        private const float PitSweepConfirmWindow = 3.5f;
        private const float PitSweepReportDelay = 0.6f;
        private const float PitSweepReportDuration = 4.5f;
        private const int PitSweepCarryoverMaxFloors = 2;

        private sealed class PitSweepState
        {
            public ConfigEntry<string> cfgPitGuardMode;
            public int sweepRoundRobinCursor;

            public bool floorLootSummaryDirty = true;
            public bool cachedHasHighValueLoot;
            public int cachedHighValueLootCount;
            public PitGuardState hostPitGuard;
            public readonly float[] remotePitfallConfirmUntil = new float[MaxPeers + 1];
            public readonly string[] remotePitfallConfirmScene = new string[MaxPeers + 1];

            // Hover-reset tracking for SecretFloorInteractableController / SellCellController (fixes vanilla m_timeHovering leak).
            public readonly Dictionary<int, float> pitFlightLastHoverAt = new Dictionary<int, float>();
            public readonly HashSet<int> localClaimedPickupNetIds = new HashSet<int>();
            public readonly StringBuilder sweepTextBuilder = new StringBuilder(160);
            public readonly List<IntVector2> pitBfsQueue = new List<IntVector2>(64);
            public readonly HashSet<int> pitBfsVisited = new HashSet<int>();
            public bool clientPitSweepWindowActive;
            public float clientPitSweepWindowUntil;
        }

        private readonly PitSweepState pitSweep = new PitSweepState();

        private sealed class PitSweepTransactionState
        {
            public uint lastPitSweepEpoch;
            public int lastPitSweepFloor = -1;
            public bool pitSweepInProgress;
            // Reusable sweep scratch buffers (0-GC hot path).
            public readonly List<NetPickup> scratchSweepPickups = new List<NetPickup>(64);
            public readonly List<WorldCoin> scratchSweepCoins = new List<WorldCoin>(64);
            public readonly DeferredRewardLedger pitSweepCarryoverLedger = new DeferredRewardLedger(64);
            public readonly HashSet<int> ratCollapseRelocatedRooms = new HashSet<int>();
            public readonly PendingFloorSweepReport pendingFloorSweepReport = new PendingFloorSweepReport();
            public int pitSweepCarryoverDeliveredThisFrame;
            public GameManager pitSweepCarryoverGm;
            public Func<DeferredRewardEntry, bool> cachedPitSweepCarryoverCallback;
            public Action<string> cachedPitSweepLogBoth;
        }

        private readonly PitSweepTransactionState pitSweepTransaction = new PitSweepTransactionState();

        private struct PitGuardState
        {
            public string confirmTargetKey;
            public float confirmUntil;
            public float bounceCooldownUntil;
            public float noticeUntil;
            public string cachedNoticeText;
        }

        private sealed class PitSweepCarryoverPayload
        {
            public PickupState state;
            public int pickupId;
            public string displayName;
        }

        private sealed class PendingFloorSweepReport
        {
            public bool active;
            public bool armedForFloor;
            public float readyAt;
            public float expiresAt;
            public int totalItems;
            public int keys;
            public int ratKeys;
            public int blanks;
            public int armor;
            public int ammo;
            public int coins;
            public int equipment;
            public string highlight1;
            public string highlight2;
            public string cachedTitle;
            public string cachedDetail;

            public void Clear()
            {
                active = false;
                armedForFloor = false;
                readyAt = 0f;
                expiresAt = 0f;
                totalItems = keys = ratKeys = blanks = armor = ammo = coins = equipment = 0;
                highlight1 = highlight2 = cachedTitle = cachedDetail = null;
            }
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

        private void BindPitSweepConfig()
        {
            pitSweep.cfgPitGuardMode = Config.Bind("Gameplay", "PitGuardMode", "Smart",
                new ConfigDescription(
                    "Pitfall floor-transition guard mode: Smart (bounce once when valuable loot remains), AlwaysConfirm (always bounce once), AutoCollectOnly (no bounce, sweep only).",
                    new AcceptableValueList<string>("Smart", "AlwaysConfirm", "AutoCollectOnly")));
        }

        private string GetPitGuardMode()
        {
            return pitSweep.cfgPitGuardMode != null && !string.IsNullOrEmpty(pitSweep.cfgPitGuardMode.Value)
                ? pitSweep.cfgPitGuardMode.Value : "Smart";
        }

        internal void MarkFloorLootSummaryDirty()
        {
            pitSweep.floorLootSummaryDirty = true;
        }

        private bool IsPitSweepCommitted(uint epoch, int floorGen)
        {
            return pitSweepTransaction.lastPitSweepEpoch == epoch && pitSweepTransaction.lastPitSweepFloor == floorGen;
        }

        private void ResetPitSweepFloorState(bool activateReport)
        {
            pitSweep.hostPitGuard.confirmTargetKey = null;
            pitSweep.hostPitGuard.confirmUntil = 0f;
            pitSweep.hostPitGuard.bounceCooldownUntil = 0f;
            pitSweep.hostPitGuard.noticeUntil = 0f;
            for (int i = 0; i < pitSweep.remotePitfallConfirmUntil.Length; i++)
            {
                pitSweep.remotePitfallConfirmUntil[i] = 0f;
                pitSweep.remotePitfallConfirmScene[i] = null;
            }
            pitSweep.pitFlightLastHoverAt.Clear();
            pitSweep.localClaimedPickupNetIds.Clear();
            pitSweepTransaction.ratCollapseRelocatedRooms.Clear();
            pitSweep.floorLootSummaryDirty = true;
            if (activateReport && pitSweepTransaction.pendingFloorSweepReport.totalItems > 0)
            {
                pitSweepTransaction.pendingFloorSweepReport.armedForFloor = true;
                pitSweepTransaction.pendingFloorSweepReport.readyAt = 0f;
                pitSweepTransaction.pendingFloorSweepReport.expiresAt = 0f;
                BuildSweepReportStrings();
            }
            if (IsClient)
            {
                pitSweep.clientPitSweepWindowActive = true;
                pitSweep.clientPitSweepWindowUntil = Time.unscaledTime + 8.0f;
            }
        }

        private void ClearPitSweepSessionState()
        {
            pitSweepTransaction.lastPitSweepEpoch = 0u;
            pitSweepTransaction.lastPitSweepFloor = -1;
            pitSweepTransaction.pitSweepInProgress = false;
            pitSweep.sweepRoundRobinCursor = 0;
            pitSweepTransaction.pitSweepCarryoverLedger.ClearAll("session-reset", null);
            pitSweepTransaction.pendingFloorSweepReport.Clear();
            pitSweep.clientPitSweepWindowActive = false;
            pitSweep.clientPitSweepWindowUntil = 0f;
            ResetPitSweepFloorState(false);
        }

        private bool IsPitSweepExcludedFloor(FloorDescriptor floor, string targetScene)
        {
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.IsFoyer) return true;
            if (clonePreparationPending) return true;
            if (gm.CurrentGameMode == GameManager.GameMode.BOSSRUSH
                || gm.CurrentGameMode == GameManager.GameMode.SUPERBOSSRUSH) return true;
            if (floor != null)
            {
                if (floor.restart) return true;
                if (IsPastScene(floor.scene)) return true;
                if (floor.scene == "tt_foyer" || floor.scene == "tt_tutorial") return true;
            }
            if (!string.IsNullOrEmpty(targetScene))
            {
                if (targetScene == "midgamesave" || targetScene == "tt_foyer" || targetScene == "tt_tutorial")
                    return true;
                if (IsPastScene(targetScene)) return true;
            }
            if (gm.Dungeon != null && gm.Dungeon.gameObject != null)
            {
                string curScene = gm.Dungeon.gameObject.scene.name;
                if (curScene == "tt_foyer" || curScene == "tt_tutorial" || IsPastScene(curScene)) return true;
            }
            return false;
        }

        private bool IsFloorTransitionApplicableForPitSweep(FloorDescriptor floor, string custom)
        {
            if (floor == null || string.IsNullOrEmpty(custom)) return false;
            return !IsPitSweepExcludedFloor(floor, custom);
        }

        private string ResolvePitfallFloorDestination(PlayerController player)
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
            if (IsPitSweepExcludedFloor(null, dest)) return null;
            return dest;
        }

        private bool HasUncollectedHighValueFloorLoot()
        {
            if (!pitSweep.floorLootSummaryDirty) return pitSweep.cachedHasHighValueLoot;
            pitSweep.floorLootSummaryDirty = false;
            int count = 0;
            if (parallelPunchoutRewardLedger != null && parallelPunchoutRewardLedger.PendingCount > 0)
                count += parallelPunchoutRewardLedger.PendingCount;
            foreach (KeyValuePair<int, NetPickup> pair in netPickupsById)
            {
                NetPickup entry = pair.Value;
                if (entry == null || entry.claimed || entry.pickup == null) continue;
                if (IsPickupExcludedFromSweep(entry)) continue;
                if (IsHighValueLootForPitGuard(entry.pickup)) count++;
            }
            pitSweep.cachedHighValueLootCount = count;
            pitSweep.cachedHasHighValueLoot = count > 0;
            return pitSweep.cachedHasHighValueLoot;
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

        private bool TryGuardHostPitfallEntry(PlayerController player, string targetScene, Vector2 pitCenter, bool isFlying)
        {
            if (player == null || string.IsNullOrEmpty(targetScene)) return false;
            string mode = GetPitGuardMode();
            if (mode == "AutoCollectOnly") return false;
            float now = Time.unscaledTime;
            if (now < pitSweep.hostPitGuard.bounceCooldownUntil)
            {
                ApplyAtomicPitReset(player, pitCenter, isFlying);
                return true;
            }
            if (pitSweep.hostPitGuard.confirmTargetKey == targetScene && now < pitSweep.hostPitGuard.confirmUntil)
            {
                // Confirmed within 3.5s window: allow native transition.
                pitSweep.hostPitGuard.confirmTargetKey = null;
                pitSweep.hostPitGuard.confirmUntil = 0f;
                pitSweep.hostPitGuard.noticeUntil = 0f;
                return false;
            }
            if (mode == "Smart" && !HasUncollectedHighValueFloorLoot()) return false;

            pitSweep.hostPitGuard.confirmTargetKey = targetScene;
            pitSweep.hostPitGuard.confirmUntil = now + PitSweepConfirmWindow;
            pitSweep.hostPitGuard.bounceCooldownUntil = now + PitSweepBounceCooldown;
            pitSweep.hostPitGuard.noticeUntil = pitSweep.hostPitGuard.confirmUntil;
            int lootCount = pitSweep.cachedHighValueLootCount;
            pitSweep.hostPitGuard.cachedNoticeText = MenuText(
                "Floor still has uncollected loot (" + lootCount + "). Jump in again within 3.5s to auto-collect & descend.",
                "本层仍有未拾取战利品（" + lootCount + " 件），3.5 秒内再次跳入将自动回收并进入下一层");
            ApplyAtomicPitReset(player, pitCenter, isFlying);
            LogBoth("PIT-GUARD-DEFER target=" + targetScene + " loot=" + lootCount
                + " flying=" + isFlying + " pos=" + player.CenterPosition);
            return true;
        }

        private void ApplyAtomicPitReset(PlayerController player, Vector2 pitCenter, bool isFlying)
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
                if (TryFindNearestSafeFloorCell(data, start, out safe))
                {
                    Vector3 target = new Vector3(safe.x + 0.5f, safe.y + 0.5f, player.transform.position.z);
                    player.transform.position = target;
                    if (player.specRigidbody != null) player.specRigidbody.Reinitialize();
                }
            }
        }

        private bool TryFindNearestSafeFloorCell(DungeonData data, IntVector2 start, out IntVector2 safe)
        {
            safe = start;
            pitSweep.pitBfsQueue.Clear();
            pitSweep.pitBfsVisited.Clear();
            pitSweep.pitBfsQueue.Add(start);
            pitSweep.pitBfsVisited.Add((start.x & 0xFFFF) | (start.y << 16));
            int head = 0;
            int maxVisited = 64;
            while (head < pitSweep.pitBfsQueue.Count && head < maxVisited)
            {
                IntVector2 cur = pitSweep.pitBfsQueue[head++];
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
                    if (pitSweep.pitBfsVisited.Add(key) && pitSweep.pitBfsQueue.Count < maxVisited)
                        pitSweep.pitBfsQueue.Add(next);
                }
            }
            return false;
        }

        private bool ShouldDeferRemotePitfallForUnclaimedLoot(int slot, string targetScene)
        {
            if (slot <= 0 || slot > MaxPeers || string.IsNullOrEmpty(targetScene)) return false;
            if (IsPitSweepExcludedFloor(null, targetScene)) return false;
            string mode = GetPitGuardMode();
            if (mode == "AutoCollectOnly") return false;
            float now = Time.unscaledTime;
            if (pitSweep.remotePitfallConfirmScene[slot] == targetScene && now < pitSweep.remotePitfallConfirmUntil[slot])
            {
                pitSweep.remotePitfallConfirmScene[slot] = null;
                pitSweep.remotePitfallConfirmUntil[slot] = 0f;
                return false;
            }
            if (mode == "Smart" && !HasUncollectedHighValueFloorLoot()) return false;
            pitSweep.remotePitfallConfirmScene[slot] = targetScene;
            pitSweep.remotePitfallConfirmUntil[slot] = now + PitSweepConfirmWindow;
            LogBoth("PIT-GUARD-DEFER remote slot=" + slot + " target=" + targetScene + " loot=" + pitSweep.cachedHighValueLootCount);
            return true;
        }

        internal bool ResetHoverIfStale(Component controller, FieldInfo hoverField)
        {
            if (controller == null || hoverField == null) return false;
            int id = controller.GetInstanceID();
            float now = Time.unscaledTime;
            float last;
            if (pitSweep.pitFlightLastHoverAt.TryGetValue(id, out last) && now - last > 0.1f)
            {
                try { hoverField.SetValue(controller, 0f); } catch (Exception) { }
            }
            pitSweep.pitFlightLastHoverAt[id] = now;
            return true;
        }

        // ---- Phase 2: Single authoritative pit-sweep transaction on host ----
        private void TryCommitPitSweepOnce(uint epoch, int floorGen, FloorDescriptor floor, string targetScene)
        {
            if (IsClient || !hosting || !sessionStarted) return;
            if (pitSweepTransaction.pitSweepInProgress) return;
            if (IsPitSweepCommitted(epoch, floorGen)) return;
            if (!IsFloorTransitionApplicableForPitSweep(floor, targetScene)) return;

            pitSweepTransaction.lastPitSweepEpoch = epoch;
            pitSweepTransaction.lastPitSweepFloor = floorGen;
            pitSweepTransaction.pitSweepInProgress = true;
            pitSweepTransaction.pendingFloorSweepReport.Clear();
            int sweptHost = 0, sweptRemote = 0, carryover = 0, coinsSwept = 0, punchoutFlushed = 0, skipped = 0;
            floorSweepSilentDepth++;
            try
            {
                // 1) A floor change acquires or carries rewards, never redrops them in the old room.
                GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
                PlayerController hostPlayer = gm != null ? gm.PrimaryPlayer : null;
                FlushPendingParallelPunchoutLedgerForPitSweep(floorGen, delegate(int slot, int pickupId)
                {
                    PickupObject prefab = null;
                    PickupState state = null;
                    bool acquired = false;
                    try
                    {
                        prefab = PickupObjectDatabase.GetById(pickupId);
                        string failReason;
                        bool key = slot < MinigameAuthorityWire.MaxParallelKeys;
                        acquired = IsOrdinarySharedKey(prefab)
                            ? CreditSharedKeyPickup(pickupGrantAndIdentity.TakePickupNetId(), (KeyBulletPickup)prefab)
                            : TryCapturePickupStateForSweep(prefab, out state, out failReason)
                            && hostPlayer != null && (key || (sweptHost + sweptRemote < PitSweepImmediateQuota
                            && CanHostAcceptSweptPickup(hostPlayer, prefab, state)))
                            && TryAcquireSharedPickup(state, null, hostPlayer);
                        if (acquired) RecordHostSweepReportItem(prefab);
                    }
                    catch (Exception ex)
                    {
                        LogBoth("PIT-SWEEP-PUNCHOUT item=" + pickupId + " error=" + ex.Message);
                    }
                    // This sweep runs once. Transfer even uncaptured slots by ID before floor cleanup.
                    if (acquired) sweptHost++;
                    else if (EnqueuePitSweepCarryover(floorGen, state, prefab, participantId, pickupId)) carryover++;
                    else { skipped++; return false; }
                    punchoutFlushed++;
                    return true;
                });

                // 2) Route grounded floor coins through authoritative currency ledgers.
                pitSweepTransaction.scratchSweepCoins.Clear();
                foreach (KeyValuePair<uint, WorldCoin> pair in currencyState.worldCoins)
                {
                    WorldCoin coin = pair.Value;
                    if (coin == null || coin.phase != CoinPhaseGrounded || coin.floor != floorGen) continue;
                    if (currencyState.coinTerminals.IsTerminal(coin.coinId)) continue;
                    if (coin.isMeta) { skipped++; continue; }
                    pitSweepTransaction.scratchSweepCoins.Add(coin);
                }
                for (int i = 0; i < pitSweepTransaction.scratchSweepCoins.Count; i++)
                {
                    WorldCoin coin = pitSweepTransaction.scratchSweepCoins[i];
                    try
                    {
                        if (coin.phase != CoinPhaseGrounded || currencyState.coinTerminals.IsTerminal(coin.coinId)) continue;
                        if (coin.personalOwnerSlot >= 0)
                            GrantPersonalCoinReturn(coin, (byte)coin.personalOwnerSlot, 0u, default(PeerHandle));
                        else
                            GrantTeamIncome(coin, 0, 0u, default(PeerHandle));
                        coinsSwept += coin.amount > 0 ? coin.amount : 1;
                    }
                    catch (Exception) { skipped++; }
                }
                if (coinsSwept > 0)
                {
                    pitSweepTransaction.pendingFloorSweepReport.coins += coinsSwept;
                    pitSweepTransaction.pendingFloorSweepReport.totalItems++;
                }

                // 3) Authoritatively sweep tracked ground pickups.
                pitSweepTransaction.scratchSweepPickups.Clear();
                foreach (KeyValuePair<int, NetPickup> pair in netPickupsById)
                {
                    NetPickup entry = pair.Value;
                    if (entry != null && !entry.claimed && entry.pickup != null)
                        pitSweepTransaction.scratchSweepPickups.Add(entry);
                }
                for (int i = 0; i < pitSweepTransaction.scratchSweepPickups.Count; i++)
                {
                    NetPickup entry = pitSweepTransaction.scratchSweepPickups[i];
                    if (entry == null || entry.claimed || entry.pickup == null) continue;
                    try
                    {
                        if (IsPickupExcludedFromSweep(entry)) { skipped++; continue; }
                        PickupObject pickup = entry.pickup;
                        // Cancel in-progress rat theft if pickup is still alive.
                        if (activeHostRatThefts.ContainsKey(entry.netId) || pickup.IsBeingEyedByRat)
                            NotifyHostPickupClaimedForRatTheft(entry, 0);

                        // No recipient, quota, or personal carryover for a shared key. The
                        // normal winner path retires the object and credits its netId once.
                        if (IsOrdinarySharedKey(pickup))
                        {
                            CommitHostPickup(entry, 0);
                            if (entry.claimed) { sweptHost++; RecordHostSweepReportItem(pickup); }
                            else skipped++;
                            continue;
                        }
                        byte targetSlot;
                        Guid targetGuid;
                        bool immediateOk = SelectPitSweepRecipient(entry, hostPlayer,
                            sweptHost + sweptRemote < PitSweepImmediateQuota && HasHostPickupCapacity(1),
                            out targetSlot, out targetGuid);

                        if (immediateOk)
                        {
                            if (targetSlot == 0)
                            {
                                if (hostPlayer != null && MarkKeyBulletNotDuplicate(pickup)
                                    && TryAcquireSharedPickup(entry.state, pickup, hostPlayer))
                                {
                                    CommitHostPickup(entry, 0);
                                    sweptHost++;
                                    RecordHostSweepReportItem(pickup);
                                    continue;
                                }
                            }
                            else if (targetSlot <= MaxPeers)
                            {
                                if (MarkKeyBulletNotDuplicate(pickup))
                                {
                                    CommitHostPickup(entry, targetSlot);
                                    sweptRemote++;
                                    continue;
                                }
                            }
                        }
                        if (targetGuid != Guid.Empty)
                        {
                            PickupState safeState;
                            string failReason;
                            if (TryCapturePickupStateForSweep(pickup, out safeState, out failReason))
                            {
                                CommitHostPickup(entry, 255);
                                EnqueuePitSweepCarryover(floorGen, safeState, pickup, targetGuid);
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
                if (floorSweepSilentDepth > 0) floorSweepSilentDepth--;
                pitSweepTransaction.pitSweepInProgress = false;
                pitSweepTransaction.scratchSweepPickups.Clear();
                pitSweepTransaction.scratchSweepCoins.Clear();
            }
            LogBoth("FLOOR-PIT-SWEEP floor=" + floorGen + " target=" + targetScene
                + " sweptHost=" + sweptHost + " sweptRemote=" + sweptRemote
                + " carryover=" + carryover + " coins=" + coinsSwept
                + " punchoutFlushed=" + punchoutFlushed + " skipped=" + skipped);
        }

        // Keep the destination for ledger retries: the original mech room is no longer reachable.
        private sealed class RatCollapseDrops
        {
            public Vector2 center;
            public int flushed;
            public int skipped;
        }

        private static Vector2 RatCollapseDropPosition(Vector2 center, int index)
        {
            float angle = index * 0.85f;
            float radius = index == 0 ? 0f : 0.75f + 0.18f * (index % 4);
            return center + new Vector2(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius);
        }

        private bool TryRedropRatPunchoutEntry(DeferredRewardEntry entry, RatCollapseDrops drops)
        {
            floorSweepSilentDepth++;
            try
            {
                return TryDeliverParallelPunchoutSlots(entry, delegate(int slot, int pickupId)
                {
                    Vector2 targetPos = RatCollapseDropPosition(drops.center, drops.flushed);
                    if (!TryRedropRatPunchoutPickup(pickupId, targetPos)) { drops.skipped++; return false; }
                    drops.flushed++;
                    return true;
                });
            }
            finally { floorSweepSilentDepth--; }
        }

        private bool TryRedropRatPunchoutPickup(int pickupId, Vector2 targetPos)
        {
            NetPickup spawned = null;
            try
            {
                PickupObject prefab = PickupObjectDatabase.GetById(pickupId);
                if (prefab == null) return false;
                PickupState state = CapturePickupState(prefab);
                if (state != null)
                    spawned = CreateOwnedSharedPickup(pickupGrantAndIdentity.TakePickupNetId(), state.CopyForAcquisition(), targetPos, Guid.Empty);
                if (spawned == null)
                    return prefab.gameObject != null
                        && LootEngine.SpawnItem(prefab.gameObject, targetPos, Vector2.zero, 0f, false, true, false) != null;
                PublishPickupDefinition(spawned);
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
        private void RelocateRatPhaseCollapseLoot(RoomHandler srcRoom, RoomHandler dstRoom, string phaseTag)
        {
            if (IsClient || !hosting || !sessionStarted || srcRoom == null || dstRoom == null) return;
            if (srcRoom.area == null || dstRoom.area == null) return;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return;

            int srcRoomKey = NetworkRoomKey(srcRoom.area.basePosition);
            if (!pitSweepTransaction.ratCollapseRelocatedRooms.Add(srcRoomKey)) return;

            IntVector2 bestCell = dstRoom.GetBestRewardLocation(IntVector2.One);
            Vector2 dropPos = bestCell != IntVector2.Zero ? bestCell.ToCenterVector2() : dstRoom.area.UnitCenter;

            int relocated = 0;
            int punchoutFlushed = 0;
            int skipped = 0;

            pitSweepTransaction.scratchSweepPickups.Clear();
            floorSweepSilentDepth++;
            try
            {
                if (phaseTag == "rat-phase2-to-3" && parallelPunchoutRewardLedger.PendingCount > 0)
                {
                    RatCollapseDrops drops = new RatCollapseDrops { center = dropPos };
                    parallelPunchoutRewardLedger.ForEachPending(hostFloorCounter, delegate(DeferredRewardEntry entry)
                    {
                        if (TryRedropRatPunchoutEntry(entry, drops)) parallelPunchoutRewardLedger.MarkSpawned(entry);
                        else entry.context = drops;
                    });
                    punchoutFlushed = drops.flushed;
                    skipped += drops.skipped;
                }

                foreach (KeyValuePair<int, NetPickup> kv in netPickupsById)
                {
                    NetPickup entry = kv.Value;
                    if (IsPickupExcludedFromSweep(entry)) continue;
                    if (entry.pickup == null || entry.pickup.transform == null) continue;
                    Vector2 pos = entry.pickup.transform.position;
                    RoomHandler pickupRoom = gm.Dungeon.data.GetAbsoluteRoomFromPosition(
                        pos.ToIntVector2(VectorConversions.Floor));
                    if (!ReferenceEquals(pickupRoom, srcRoom)) continue;
                    pitSweepTransaction.scratchSweepPickups.Add(entry);
                }

                for (int i = 0; i < pitSweepTransaction.scratchSweepPickups.Count; i++)
                {
                    NetPickup entry = pitSweepTransaction.scratchSweepPickups[i];
                    if (entry == null || entry.claimed || entry.pickup == null || entry.state == null) continue;
                    PickupState redropState = entry.state.CopyForAcquisition();
                    Guid redropOwner = entry.owner;
                    Vector2 targetPos = RatCollapseDropPosition(dropPos, relocated + punchoutFlushed);
                    try
                    {
                        CommitHostPickup(entry, 255);
                        NetPickup spawned = CreateOwnedSharedPickup(pickupGrantAndIdentity.TakePickupNetId(), redropState, targetPos, redropOwner);
                        if (spawned != null)
                        {
                            PublishPickupDefinition(spawned);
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
                if (floorSweepSilentDepth > 0) floorSweepSilentDepth--;
                pitSweepTransaction.scratchSweepPickups.Clear();
            }

            if (relocated > 0 || punchoutFlushed > 0 || skipped > 0)
            {
                LogBoth("RAT-COLLAPSE-REDROP phase=" + phaseTag + " floor=" + hostFloorCounter
                    + " relocated=" + relocated + " punchout=" + punchoutFlushed + " skipped=" + skipped);
            }
        }

        private bool IsPickupExcludedFromSweep(NetPickup entry)
        {
            if (entry == null || entry.claimed || entry.pickup == null || entry.state == null) return true;
            PickupObject pickup = entry.pickup;
            // Exclude rainbow-chest mutually exclusive remaining items.
            if (entry.rainbowGroup != null) return true;
            // Exclude unpicked or mimic pedestals.
            if (entry.pedestal != null && (entry.pedestal.pickedUp || entry.pedestal.IsMimic)) return true;
            // Exclude active gun-soul piles, jail keys, quest/puzzle/note items.
            if (droppingGunSoulIntoPile || pickup is PileOfDarkSoulsPickup || pickup is NPCCellKeyItem
                || pickup is RobotArmItem || pickup is RobotArmBalloonsItem || pickup is SimplePuzzleItem
                || pickup is FragileGunItemPiece || pickup is NotePassiveItem) return true;
            // Exclude falling debris.
            if (entry.debris != null)
            {
                if (DebrisIsFallingField != null)
                {
                    try { if ((bool)DebrisIsFallingField.GetValue(entry.debris)) return true; }
                    catch (Exception) { }
                }
                if (DebrisIsPitFallingField != null)
                {
                    try { if ((bool)DebrisIsPitFallingField.GetValue(entry.debris)) return true; }
                    catch (Exception) { }
                }
            }
            // Exclude player-dropped guns/items (flags & 1 = HasBeenPickedUp/m_pickedUpThisRun; Gun flags & 8 = HasEverBeenAcquired).
            if (entry.state.kind >= 1 && entry.state.kind <= 3)
            {
                if ((entry.state.flags & 1) != 0) return true;
                if (entry.state.kind == 1 && (entry.state.flags & 8) != 0) return true;
            }
            // Exclude unpaid shop items (vanilla + generic third-party shop controllers).
            if (IsUnpaidShopPickup(pickup)) return true;
            // Exclude non-equipment / unregistered external wire items.
            if (EquipmentKind(pickup) == 0 && !(pickup is HealthPickup) && !(pickup is AmmoPickup)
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

        private bool CanHostAcceptSweptPickup(PlayerController hostPlayer, PickupObject pickup, PickupState state)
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

        private static bool TryCapturePickupStateForSweep(PickupObject pickup, out PickupState state, out string failReason)
        {
            state = null;
            failReason = null;
            if (pickup == null)
            {
                failReason = "null-pickup";
                return false;
            }
            state = CapturePickupState(pickup);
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

        private bool IsRemoteSlotHealthyForImmediateSweep(int slot)
        {
            if (slot <= 0 || slot > MaxPeers) return false;
            Peer peer;
            if (!TryGetConnectedPeerBySlot(slot, out peer)) return false;
            PlayerVitals v;
            if (playerVitals.TryGetValue(slot, out v) && v != null)
            {
                if ((v.flags & 1) != 0) return false; // downed/ghost
            }
            return true;
        }

        private bool TryGetConnectedPeerBySlot(int slot, out Peer found)
        {
            found = null;
            foreach (Peer peer in peers.Values)
            {
                if (peer != null && peer.assignedSlot == slot && peer.lastRx < PeerTimeout && peer.participantId != Guid.Empty)
                {
                    found = peer;
                    return true;
                }
            }
            return false;
        }

        private bool SelectPitSweepRecipient(NetPickup entry, PlayerController hostPlayer, bool allowImmediate,
            out byte slot, out Guid targetGuid)
        {
            slot = 255;
            targetGuid = Guid.Empty;
            PickupObject pickup = entry.pickup;
            // Private ownership strictly honored: never transfer to another player.
            if (entry.owner != Guid.Empty)
            {
                targetGuid = entry.owner;
                if (entry.owner == participantId)
                {
                    if (allowImmediate && CanHostAcceptSweptPickup(hostPlayer, pickup, entry.state))
                    {
                        slot = 0;
                        return true;
                    }
                    return false;
                }
                foreach (Peer peer in peers.Values)
                {
                    if (peer != null && peer.participantId == entry.owner && peer.assignedSlot > 0 && peer.assignedSlot <= MaxPeers)
                    {
                        if (allowImmediate && IsRemoteSlotHealthyForImmediateSweep(peer.assignedSlot)
                            && (pickupWireMap == null || pickupWireMap.ToWirePickupId(entry.state.pickupId) >= 0))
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
                if (CanHostAcceptSweptPickup(hostPlayer, pickup, entry.state))
                {
                    targetGuid = participantId;
                    if (allowImmediate) { slot = 0; return true; }
                    return false;
                }
                return false;
            }

            // Round-robin public equipment across healthy online slots.
            int totalSlots = MaxPeers + 1;
            for (int step = 0; step < totalSlots; step++)
            {
                int candidate = (pitSweep.sweepRoundRobinCursor + step) % totalSlots;
                if (candidate == 0)
                {
                    if (CanHostAcceptSweptPickup(hostPlayer, pickup, entry.state))
                    {
                        pitSweep.sweepRoundRobinCursor = (candidate + 1) % totalSlots;
                        targetGuid = participantId;
                        if (allowImmediate) { slot = 0; return true; }
                        return false;
                    }
                }
                else
                {
                    Peer remote;
                    if (TryGetConnectedPeerBySlot(candidate, out remote)
                        && (pickupWireMap == null || pickupWireMap.ToWirePickupId(entry.state.pickupId) >= 0))
                    {
                        pitSweep.sweepRoundRobinCursor = (candidate + 1) % totalSlots;
                        targetGuid = remote.participantId;
                        if (allowImmediate && IsRemoteSlotHealthyForImmediateSweep(candidate))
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

        private bool EnqueuePitSweepCarryover(int sourceFloor, PickupState state, PickupObject pickup, Guid targetGuid, int pickupId = -1)
        {
            if (pickupId < 0 && state != null) pickupId = state.pickupId;
            if (pickupId < 0 || targetGuid == Guid.Empty) return false;
            PitSweepCarryoverPayload payload = new PitSweepCarryoverPayload
            {
                state = state != null ? state.CopyForAcquisition() : null,
                pickupId = pickupId,
                displayName = pickup != null && state != null ? pickup.EncounterNameOrDisplayName : ("#" + pickupId)
            };
            DeferredRewardEntry entry = pitSweepTransaction.pitSweepCarryoverLedger.Enqueue(
                sourceFloor, DeferredRewardSourceKind.PitSweepCarryover,
                pickupId, (uint)pickupGrantAndIdentity.TakePickupNetId(), 0, null, Time.unscaledTime, payload, null);
            if (entry != null)
            {
                entry.allowCrossFloorCarryover = true;
                entry.targetParticipantId = targetGuid;
                entry.maxCarryoverFloor = sourceFloor + PitSweepCarryoverMaxFloors;
            }
            return entry != null;
        }

        private void TickPitGuard()
        {
            float now = Time.unscaledTime;
            if (pitSweep.hostPitGuard.confirmUntil > 0f && now >= pitSweep.hostPitGuard.confirmUntil)
            {
                pitSweep.hostPitGuard.confirmTargetKey = null;
                pitSweep.hostPitGuard.confirmUntil = 0f;
            }
            if (pitSweep.clientPitSweepWindowActive && now >= pitSweep.clientPitSweepWindowUntil)
            {
                pitSweep.clientPitSweepWindowActive = false;
                if (pitSweepTransaction.pendingFloorSweepReport.totalItems > 0 && !pitSweepTransaction.pendingFloorSweepReport.armedForFloor)
                {
                    pitSweepTransaction.pendingFloorSweepReport.armedForFloor = true;
                    BuildSweepReportStrings();
                }
            }
        }

        private bool TryDeliverPitSweepCarryoverEntry(DeferredRewardEntry entry)
        {
            if (pitSweepTransaction.pitSweepCarryoverDeliveredThisFrame >= PitSweepDeferredPerFrame) return false;
            PitSweepCarryoverPayload payload = entry.context as PitSweepCarryoverPayload;
            if (payload == null) return false;
            PickupObject prefab = PickupObjectDatabase.GetById(payload.pickupId);
            if (prefab == null) return false;
            if (payload.state == null)
            {
                string failReason;
                if (!TryCapturePickupStateForSweep(prefab, out payload.state, out failReason)) return false;
            }
            if (IsOrdinarySharedKey(prefab))
            {
                if (!CreditSharedKeyPickup(pickupGrantAndIdentity.TakePickupNetId(), (KeyBulletPickup)prefab)) return false;
                pitSweepTransaction.pitSweepCarryoverDeliveredThisFrame++;
                RecordHostSweepReportItem(prefab);
                return true;
            }
            GameManager gm = pitSweepTransaction.pitSweepCarryoverGm;
            if (entry.targetParticipantId == participantId)
            {
                PlayerController hostPlayer = gm != null ? gm.PrimaryPlayer : null;
                if (hostPlayer == null || hostPlayer.healthHaver == null || hostPlayer.healthHaver.IsDead || hostPlayer.IsGhost)
                    return false;
                if (TryAcquireSharedPickup(payload.state, null, hostPlayer))
                {
                    pitSweepTransaction.pitSweepCarryoverDeliveredThisFrame++;
                    RecordHostSweepReportItem(prefab);
                    LogBoth("PIT-SWEEP-CARRYOVER-DELIVER slot=0 item=" + payload.pickupId + " floor=" + hostFloorCounter);
                    return true;
                }
                return false;
            }
            foreach (Peer peer in peers.Values)
            {
                if (peer != null && peer.participantId == entry.targetParticipantId
                    && peer.assignedSlot > 0 && peer.assignedSlot <= MaxPeers
                    && IsRemoteSlotHealthyForImmediateSweep(peer.assignedSlot))
                {
                    Vector2 pos = gm != null && gm.PrimaryPlayer != null ? (Vector2)gm.PrimaryPlayer.CenterPosition : Vector2.zero;
                    if (CommitDirectHostPickup(prefab, (byte)peer.assignedSlot, pos))
                    {
                        pitSweepTransaction.pitSweepCarryoverDeliveredThisFrame++;
                        LogBoth("PIT-SWEEP-CARRYOVER-DELIVER slot=" + peer.assignedSlot + " item=" + payload.pickupId + " floor=" + hostFloorCounter);
                        return true;
                    }
                    return false;
                }
            }
            return false;
        }

        private void TickPitSweepCarryover()
        {
            if (IsClient || !hosting || !sessionStarted) return;
            if (pitSweepTransaction.pitSweepCarryoverLedger.PendingCount == 0) return;
            if (IsHostOrClientLoading() || !LocalVitalsReady()) return;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.IsPaused || gm.IsFoyer) return;
            if (pitSweepTransaction.cachedPitSweepCarryoverCallback == null) pitSweepTransaction.cachedPitSweepCarryoverCallback = TryDeliverPitSweepCarryoverEntry;
            if (pitSweepTransaction.cachedPitSweepLogBoth == null) pitSweepTransaction.cachedPitSweepLogBoth = LogBoth;
            pitSweepTransaction.pitSweepCarryoverDeliveredThisFrame = 0;
            pitSweepTransaction.pitSweepCarryoverGm = gm;
            floorSweepSilentDepth++;
            try
            {
                pitSweepTransaction.pitSweepCarryoverLedger.Tick(hostFloorCounter, Time.unscaledTime,
                    pitSweepTransaction.cachedPitSweepCarryoverCallback, pitSweepTransaction.cachedPitSweepLogBoth);
            }
            finally
            {
                pitSweepTransaction.pitSweepCarryoverGm = null;
                if (floorSweepSilentDepth > 0) floorSweepSilentDepth--;
            }
        }

        private void RecordHostSweepReportItem(PickupObject pickup)
        {
            if (pickup == null) return;
            pitSweepTransaction.pendingFloorSweepReport.totalItems++;
            KeyBulletPickup key = pickup as KeyBulletPickup;
            if (key != null)
            {
                if (key.IsRatKey) pitSweepTransaction.pendingFloorSweepReport.ratKeys++;
                else pitSweepTransaction.pendingFloorSweepReport.keys++;
                return;
            }
            if (pickup is SilencerItem) { pitSweepTransaction.pendingFloorSweepReport.blanks++; return; }
            HealthPickup hp = pickup as HealthPickup;
            if (hp != null && hp.armorAmount > 0) { pitSweepTransaction.pendingFloorSweepReport.armor += hp.armorAmount; return; }
            if (pickup is AmmoPickup) { pitSweepTransaction.pendingFloorSweepReport.ammo++; return; }
            pitSweepTransaction.pendingFloorSweepReport.equipment++;
            string name = pickup.EncounterNameOrDisplayName;
            if (!string.IsNullOrEmpty(name))
            {
                if (pitSweepTransaction.pendingFloorSweepReport.highlight1 == null) pitSweepTransaction.pendingFloorSweepReport.highlight1 = name;
                else if (pitSweepTransaction.pendingFloorSweepReport.highlight2 == null) pitSweepTransaction.pendingFloorSweepReport.highlight2 = name;
            }
        }

        internal void RecordClientAutoSweptPickup(int pickupId)
        {
            if (!IsClient) return;
            if (!pitSweep.clientPitSweepWindowActive && !IsHostOrClientLoading()) return;
            PickupObject prefab = PickupObjectDatabase.GetById(pickupId);
            if (prefab != null) RecordHostSweepReportItem(prefab);
            else pitSweepTransaction.pendingFloorSweepReport.totalItems++;
            pitSweepTransaction.pendingFloorSweepReport.armedForFloor = true;
            BuildSweepReportStrings();
        }

        private void BuildSweepReportStrings()
        {
            pitSweep.sweepTextBuilder.Length = 0;
            pitSweepTransaction.pendingFloorSweepReport.cachedTitle = MenuText(
                "Auto-collected items from previous floor",
                "已自动回收上一层遗留战利品");
            if (pitSweepTransaction.pendingFloorSweepReport.equipment > 0)
            {
                pitSweep.sweepTextBuilder.Append(MenuText("Gear x", "装备 x")).Append(pitSweepTransaction.pendingFloorSweepReport.equipment);
                if (!string.IsNullOrEmpty(pitSweepTransaction.pendingFloorSweepReport.highlight1))
                {
                    pitSweep.sweepTextBuilder.Append(" (").Append(pitSweepTransaction.pendingFloorSweepReport.highlight1);
                    if (!string.IsNullOrEmpty(pitSweepTransaction.pendingFloorSweepReport.highlight2))
                        pitSweep.sweepTextBuilder.Append(", ").Append(pitSweepTransaction.pendingFloorSweepReport.highlight2);
                    pitSweep.sweepTextBuilder.Append(')');
                }
            }
            AppendSweepCount(pitSweepTransaction.pendingFloorSweepReport.ratKeys, "Rat Key x", "老鼠钥匙 x");
            AppendSweepCount(pitSweepTransaction.pendingFloorSweepReport.keys, "Key x", "钥匙 x");
            AppendSweepCount(pitSweepTransaction.pendingFloorSweepReport.blanks, "Blank x", "空响弹 x");
            AppendSweepCount(pitSweepTransaction.pendingFloorSweepReport.armor, "Armor x", "护甲 x");
            AppendSweepCount(pitSweepTransaction.pendingFloorSweepReport.ammo, "Ammo x", "弹药 x");
            AppendSweepCount(pitSweepTransaction.pendingFloorSweepReport.coins, "Shells x", "弹壳 x");
            pitSweepTransaction.pendingFloorSweepReport.cachedDetail = pitSweep.sweepTextBuilder.ToString();
        }

        private void AppendSweepCount(int count, string en, string zh)
        {
            if (count <= 0) return;
            if (pitSweep.sweepTextBuilder.Length > 0) pitSweep.sweepTextBuilder.Append("  ");
            pitSweep.sweepTextBuilder.Append(MenuText(en, zh)).Append(count);
        }

        private void DrawPitGuardAndSweepHud()
        {
            if (!sessionStarted) return;
            if (Event.current == null || Event.current.type != EventType.Repaint) return;
            float now = Time.unscaledTime;
            if (now < pitSweep.hostPitGuard.noticeUntil && !string.IsNullOrEmpty(pitSweep.hostPitGuard.cachedNoticeText))
            {
                float w = Mathf.Min(Screen.width * 0.65f, 640f);
                float h = 38f;
                Rect box = new Rect((Screen.width - w) * 0.5f, Screen.height * 0.14f, w, h);
                Color prev = GUI.color;
                GUI.color = new Color(0.08f, 0.08f, 0.12f, 0.88f);
                GUI.Box(box, GUIContent.none);
                GUI.color = new Color(1f, 0.86f, 0.35f, 1f);
                GUI.Label(new Rect(box.x + 12f, box.y + 8f, box.width - 24f, box.height - 16f), pitSweep.hostPitGuard.cachedNoticeText);
                GUI.color = prev;
            }
            if (pitSweepTransaction.pendingFloorSweepReport.armedForFloor && pitSweepTransaction.pendingFloorSweepReport.totalItems > 0)
            {
                if (IsHostOrClientLoading()) return;
                GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
                PlayerController player = gm != null ? gm.PrimaryPlayer : null;
                if (player == null || player.CurrentInputState != PlayerInputState.AllInput) return;
                if (pitSweepTransaction.pendingFloorSweepReport.readyAt <= 0f)
                {
                    pitSweepTransaction.pendingFloorSweepReport.readyAt = now + PitSweepReportDelay;
                    pitSweepTransaction.pendingFloorSweepReport.expiresAt = pitSweepTransaction.pendingFloorSweepReport.readyAt + PitSweepReportDuration;
                    return;
                }
                if (now < pitSweepTransaction.pendingFloorSweepReport.readyAt) return;
                if (now >= pitSweepTransaction.pendingFloorSweepReport.expiresAt)
                {
                    pitSweepTransaction.pendingFloorSweepReport.Clear();
                    return;
                }
                float alpha = Mathf.Clamp01((pitSweepTransaction.pendingFloorSweepReport.expiresAt - now) / 0.6f);
                float w = Mathf.Min(Screen.width * 0.62f, 600f);
                float h = 54f;
                Rect box = new Rect((Screen.width - w) * 0.5f, Screen.height * 0.21f, w, h);
                Color prev = GUI.color;
                GUI.color = new Color(0.07f, 0.11f, 0.16f, 0.88f * alpha);
                GUI.Box(box, GUIContent.none);
                GUI.color = new Color(0.55f, 0.95f, 0.65f, alpha);
                GUI.Label(new Rect(box.x + 12f, box.y + 6f, box.width - 24f, 20f), pitSweepTransaction.pendingFloorSweepReport.cachedTitle ?? "");
                GUI.color = new Color(0.95f, 0.95f, 0.95f, alpha);
                GUI.Label(new Rect(box.x + 12f, box.y + 26f, box.width - 24f, 22f), pitSweepTransaction.pendingFloorSweepReport.cachedDetail ?? "");
                GUI.color = prev;
            }
        }
    }
}
