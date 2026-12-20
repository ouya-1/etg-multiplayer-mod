using System;
using System.Collections.Generic;
#if !ETGM_DIFFICULTY_OFFLINE_TEST
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using UnityEngine;
using SharedKeyPolicy = EtgMultiplayerMod.SharedKeyPolicy;
#endif

namespace EtgMultiplayer
{
    // Keep these decisions independent of Unity so the offline tests can exercise the same code.
    internal static class SharedKeySettlement
    {
        internal static bool UseAuthority(bool configured, bool shared, bool keyTarget)
        {
            return configured || (shared && keyTarget);
        }

        internal static bool ValidShopAmounts(bool flynt, int cost, int amount)
        {
            return flynt ? cost >= 1 && cost <= 3 && amount == 0 : cost == 0 && amount == 1;
        }

        internal static bool ShopCredit(SharedKeyPacket packet)
        {
            return packet.Reason == SharedKeyReason.ShopPurchase && packet.Category == SharedKeyCategory.Shop
                && packet.Phase == SharedKeyPhase.Credit && packet.Flags == 0 && packet.Token == 0
                && ValidShopAmounts(false, packet.Cost, packet.Amount);
        }

        internal static bool Expired(SharedKeyPacket packet, Guid run, int floor, Guid player,
            bool replay, float now, float deadline)
        {
            if (packet.RunId != run || packet.FloorGeneration != floor) return true;
            if (ShopCredit(packet)) return packet.PlayerId != player;
            return (packet.Phase == SharedKeyPhase.Reserve && now >= deadline)
                || (!replay && now > deadline + 15f);
        }

        internal static bool SettleShop(bool credit, bool granted, bool paid, bool failed)
        {
            return !failed && (credit ? granted : paid);
        }

        internal static bool CurrentFloor(int loadedFloor, int hostFloor, int packetFloor, int ledgerFloor)
        {
            return hostFloor > 0 && loadedFloor == hostFloor && packetFloor == ledgerFloor && ledgerFloor == hostFloor;
        }
    }

    // A remote bottle is backed by one retired host pickup. Keep its original
    // floor in the identity: a player can carry it downstairs before drinking.
    internal sealed class SharedKeyBottleBook
    {
        public const ushort Drink = 1;
        private readonly Dictionary<long, SharedKeyPacket> held = new Dictionary<long, SharedKeyPacket>();

        internal static long Source(int floor, int netId)
        {
            return ((long)floor << 32) | (uint)netId;
        }

        internal void Clear() { held.Clear(); }

        internal bool Apply(SharedKeyPacket p, SharedKeyLedger ledger, Predicate<int> retire, out bool credited)
        {
            credited = false;
            int id = unchecked((int)p.TargetId);
            if (p.MessageCode != SharedKeyWire.Request || p.Phase != SharedKeyPhase.Credit
                || p.Category != SharedKeyCategory.Direct || p.Reason != SharedKeyReason.Direct
                || p.RunId != ledger.RunId || p.FloorGeneration != ledger.FloorGeneration
                || p.PlayerId == Guid.Empty || p.TxId <= 0 || id <= 0 || p.Flags > Drink
                || p.Token != 0 || p.Cost != 0 || p.Amount != 1 || p.Draw != 0 || p.StockGeneration != 0)
                return false;
            SharedKeyPacket receipt;
            if (!held.TryGetValue(p.TargetId, out receipt))
            {
                // Even when requests arrive out of order, require the actual
                // in-range, unclaimed key. Never accept a generic Direct mint.
                if (p.TargetId != Source(p.FloorGeneration, id) || !retire(id)) return false;
                receipt = p;
                receipt.Flags = 0;
                held.Add(p.TargetId, receipt);
            }
            if (receipt.PlayerId != p.PlayerId || receipt.TxId != p.TxId) return false;
            if (p.Flags != Drink || receipt.Flags == Drink) return true;
            if (!ledger.TryCreditDirect(p.PlayerId, p.TxId, 1, SharedKeyReason.Direct)) return false;
            receipt.Flags = Drink;
            held[p.TargetId] = receipt;
            credited = true;
            return true;
        }
    }

#if !ETGM_DIFFICULTY_OFFLINE_TEST
    public partial class EtgMultiplayerPlugin
    {
        // Central wiring: install once; reset at run start, advance on both
        // ends, send a snapshot on join/resume. Route the 104-byte K frame
        // BEFORE the 32-byte door decoder, after envelope/peer validation.
        private readonly SharedKeyLedger sharedKeyLedger = new SharedKeyLedger();
        private Guid sharedKeyRun;
        private int sharedKeyFloor, sharedKeyBalance;
        private long sharedKeyVersion = -1;
        private bool sharedKeyMirrorApplying;
        private readonly SharedKeyTransactionIdCore sharedKeyTransactionIds = new SharedKeyTransactionIdCore();

        private sealed class SharedKeyTransactionIdCore
        {
            private long sharedKeyNextTx = DateTime.UtcNow.Ticks;

            internal long Allocate()
            {
                return ++sharedKeyNextTx;
            }
        }

        private bool SharedKeysActive
        {
            get { return sessionStarted && (hosting || IsClient) && SharedKeyPolicy.IsEnabled(GetActiveFloorDifficultyRules()); }
        }

        private void InstallSharedKeysHooks(Harmony harmony)
        {
            Type hooks = typeof(EtgMultiplayerPlugin);
            Type[] player = { typeof(PlayerController) };
            harmony.Patch(AccessTools.PropertySetter(typeof(PlayerConsumables), "KeyBullets"),
                prefix: new HarmonyMethod(hooks, "SharedKeySetterPrefix"));
            harmony.Patch(AccessTools.PropertyGetter(typeof(ShopItemController), "ModifiedPrice"),
                postfix: new HarmonyMethod(hooks, "SharedKeyPricePostfix"));
            harmony.Patch(AccessTools.Method(typeof(ShopItemController), "Initialize",
                new Type[] { typeof(PickupObject), typeof(BaseShopController) }),
                postfix: new HarmonyMethod(hooks, "SharedKeyStockPostfix"));
            Type shopHooks = typeof(SharedKeyShopHooks);
            foreach (string action in new string[] { "Interact", "ForceSteal" })
                harmony.Patch(AccessTools.Method(typeof(ShopItemController), action, player),
                    prefix: new HarmonyMethod(shopHooks, "SharedKeyShopPrefix"),
                    finalizer: new HarmonyMethod(shopHooks, "SharedKeyShopFinalizer"));
            harmony.Patch(AccessTools.Method(typeof(KeyBulletPickup), "Pickup", player),
                postfix: new HarmonyMethod(shopHooks, "SharedKeyShopGrantPostfix"));
            harmony.Patch(AccessTools.Method(typeof(BaseShopController), "PurchaseItem",
                new Type[] { typeof(ShopItemController), typeof(bool), typeof(bool) }),
                prefix: new HarmonyMethod(shopHooks, "SharedKeyPurchasePrefix"));
            harmony.Patch(AccessTools.Method(typeof(SecretFloorInteractableController), "Start", Type.EmptyTypes),
                postfix: new HarmonyMethod(hooks, "SharedKeyEntrancePostfix"));
            harmony.Patch(AccessTools.Method(typeof(SecretFloorInteractableController), "Interact", player),
                prefix: new HarmonyMethod(hooks, "SharedKeyEntrancePrefix"));
            InstallSharedShrineKeyHooks(harmony);
            harmony.Patch(AccessTools.Method(typeof(EmptyBottleItem), "DoEffect", player),
                prefix: new HarmonyMethod(hooks, "SharedKeyBottleFillPrefix"),
                postfix: new HarmonyMethod(hooks, "SharedKeyBottleFillPostfix"));
            harmony.Patch(AccessTools.Method(typeof(EmptyBottleItem), "UseContainedItem", player),
                prefix: new HarmonyMethod(hooks, "SharedKeyBottleDrinkPrefix"));
        }

        private static bool IsOrdinarySharedKey(PickupObject item)
        {
            KeyBulletPickup key = item as KeyBulletPickup;
            return key != null && SharedKeyPolicy.IsOrdinarySharedKeyItemId(key.PickupObjectId, key.IsRatKey);
        }

        private static KeyBulletPickup OrdinarySharedKey(PickupState state, PickupObject item)
        {
            if (state == null || !SharedKeyPolicy.IsOrdinarySharedKeyItemId(state.pickupId, false)) return null;
            if (item == null && PickupObjectDatabase.HasInstance) item = PickupObjectDatabase.GetById(state.pickupId);
            return IsOrdinarySharedKey(item) ? (KeyBulletPickup)item : null;
        }

        private static void NoteSharedKeyCollected()
        {
            PlayerController player = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (player != null) player.HasGottenKeyThisRun = true;
        }

        private static void PlaySharedGroundKeyPickupChime()
        {
            // Ground retirement bypasses native Pickup. Its view may already be destroyed,
            // so use the collecting local player's live object as the emitter.
            PlayerController player = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (player == null || player.gameObject == null) return;
            try { AkSoundEngine.PostEvent("Play_OBJ_key_pickup_01", player.gameObject); }
            catch (Exception) { /* Audio cannot roll back a committed shared key. */ }
        }

        public static bool SharedKeySetterPrefix(PlayerConsumables __instance)
        {
            EtgMultiplayerPlugin p = Instance;
            if (p == null || !p.SharedKeysActive || p.sharedKeyMirrorApplying) return true;
            // Never turn an attempted local write into a mint/debit request.
            // HUD objects are absent during parts of the floor transition.
            if (GameUIRoot.HasInstance && GameUIRoot.Instance != null)
            {
                try { GameUIRoot.Instance.UpdatePlayerConsumables(__instance); }
                catch (Exception e) { p.DoorLog("key-hud", "Shared key HUD deferred: " + e.Message); }
            }
            return false;
        }

        private void ApplySharedKeyMirror(int keyCount, long version)
        {
            if (!SharedKeysActive || keyCount < 0 || version < 0 || version < sharedKeyVersion
                || (version == sharedKeyVersion && keyCount != sharedKeyBalance)) return;
            sharedKeyBalance = keyCount;
            sharedKeyVersion = version;
            PlayerController player = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            PlayerConsumables wallet = player == null ? null : player.carriedConsumables;
            if (wallet == null || sharedKeyMirrorApplying || !GameUIRoot.HasInstance || GameUIRoot.Instance == null) return;
            try
            {
                // The native setter already updates GameUIRoot and the maximum.
                if (wallet.KeyBullets != keyCount)
                {
                    sharedKeyMirrorApplying = true;
                    wallet.KeyBullets = keyCount;
                }
            }
            catch (Exception e) { DoorLog("key-mirror", "Shared key mirror deferred: " + e.Message); }
            finally { sharedKeyMirrorApplying = false; }
        }

        private void ClearSharedKeyFloorState()
        {
            sharedKeyOrders.Clear();
            sharedKeyLeases.Clear();
            sharedKeyShrines.Clear();
            shrineRollContext.Clear();
            sharedKeysLocalState.sharedKeyAvailability.Clear();
            sharedKeysLocalState.sharedKeyProbe = sharedKeysLocalState.sharedKeyProbePending = 0;
            sharedKeyReplaying = null;
            sharedKeysLocalState.sharedKeyNextSnapshot = 0f;
        }

        private void ResetSharedKeysForNewRun()
        {
            ClearSharedKeyFloorState();
            sharedKeysLocalState.sharedKeyBottleBook.Clear();
            sharedKeysLocalState.sharedKeyBottles.Clear();
            sharedKeyRun = Guid.Empty;
            sharedKeyFloor = 1;
            sharedKeyVersion = -1;
            sharedKeyBalance = 0;
            if (IsClient) return; // Client runId is process-local; bind only on a host snapshot.
            sharedKeyRun = runId == Guid.Empty ? Guid.NewGuid() : runId;
            sharedKeyLedger.ResetForNewRun(sharedKeyRun, SharedKeyPolicy.GetInitialKeys(GetActiveFloorDifficultyRules()));
            BroadcastSharedKeySnapshot();
        }

        private void AdvanceSharedKeysFloor(int floorGen)
        {
            if (floorGen <= sharedKeyFloor || floorGen < 1) return;
            if (!IsClient && sharedKeyRun == Guid.Empty) ResetSharedKeysForNewRun();
            ClearSharedKeyFloorState();
            sharedKeyFloor = floorGen;
            if (IsClient) return;
            sharedKeyLedger.AdvanceFloor(floorGen);
            BroadcastSharedKeySnapshot();
        }

        private bool SharedKeyHostReady()
        {
            if (!SharedKeysActive || IsClient || !hosting) return false;
            if (sharedKeyRun == Guid.Empty) ResetSharedKeysForNewRun();
            if (hostFloorCounter > sharedKeyFloor) AdvanceSharedKeysFloor(hostFloorCounter);
            return sharedKeyRun == sharedKeyLedger.RunId && sharedKeyFloor == sharedKeyLedger.FloorGeneration
                && (hostFloorCounter <= 0 || hostFloorCounter == sharedKeyFloor);
        }

        private SharedKeyCheckpoint ExportSharedKeyCheckpoint()
        {
            return !IsClient && sharedKeyLedger.RunId != Guid.Empty ? sharedKeyLedger.ExportCheckpoint() : null;
        }

        private void ImportSharedKeyCheckpoint(SharedKeyCheckpoint checkpoint)
        {
            if (IsClient || checkpoint == null) return;
            sharedKeyLedger.ImportCheckpoint(checkpoint);
            ClearSharedKeyFloorState();
            sharedKeysLocalState.sharedKeyBottleBook.Clear();
            sharedKeysLocalState.sharedKeyBottles.Clear();
            sharedKeyRun = checkpoint.RunId;
            sharedKeyFloor = checkpoint.FloorGeneration;
            sharedKeyVersion = -1;
            BroadcastSharedKeySnapshot();
        }

        private SharedKeyPacket SharedKeySnapshot()
        {
            return new SharedKeyPacket { MessageCode = SharedKeyWire.State, Phase = SharedKeyPhase.Snapshot,
                RunId = sharedKeyRun, FloorGeneration = sharedKeyFloor,
                Version = sharedKeyLedger.Version, Balance = sharedKeyLedger.SharedKeyCount };
        }

        private void BroadcastSharedKeySnapshot()
        {
            if (!SharedKeysActive || IsClient || sharedKeyRun == Guid.Empty) return;
            SharedKeyPacket packet = SharedKeySnapshot();
            // Shop stock and shell balances are personal. On Castle 1 with an
            // empty pool, poll each peer rather than guessing from the host wallet.
            if (sharedKeyFloor == 1 && packet.Balance == 0 && SharedKeyCastle())
            {
                packet.TxId = sharedKeysLocalState.sharedKeyProbe = sharedKeyTransactionIds.Allocate();
                packet.Flags = SharedKeyCheckStock;
            }
            else sharedKeysLocalState.sharedKeyProbe = 0;
            ApplySharedKeyMirror(packet.Balance, packet.Version);
            sharedKeysLocalState.sharedKeyNextSnapshot = Time.unscaledTime + 3f;
            BroadcastWorldPacket(SharedKeyWire.Encode(packet));
        }

        private void SendSharedKeySnapshotToPeer(PeerHandle target)
        {
            if (SharedKeyHostReady()) SendWorldPacket(SharedKeyWire.Encode(SharedKeySnapshot()), target);
        }

        private bool CreditSharedKeyPickup(int netId, KeyBulletPickup key)
        {
            if (netId <= 0 || !IsOrdinarySharedKey(key) || !SharedKeyHostReady()
                || !sharedKeyLedger.TryCreditPickup(netId, key.numberKeyBullets)) return false;
            BroadcastSharedKeySnapshot();
            return true;
        }

        private sealed class SharedKeysLocalState
        {
            public float sharedKeyNextSnapshot;
            public readonly SharedKeyBottleBook sharedKeyBottleBook = new SharedKeyBottleBook();
            public readonly Dictionary<EmptyBottleItem, SharedKeyOrder> sharedKeyBottles =
                new Dictionary<EmptyBottleItem, SharedKeyOrder>();
            public readonly Dictionary<Transform, SharedKeyStock> sharedKeyStocks =
                new Dictionary<Transform, SharedKeyStock>();
            public Dungeon sharedKeyStockDungeon;
            public SharedKeyOrder sharedKeyBuying;
            public SecretFloorInteractableController sharedKeyEntrance;
            public long sharedKeyProbe, sharedKeyProbePending;
            public readonly Dictionary<Guid, SharedKeyAvailability> sharedKeyAvailability =
                new Dictionary<Guid, SharedKeyAvailability>();
        }
        private readonly SharedKeysLocalState sharedKeysLocalState = new SharedKeysLocalState();

        // DoEffect destroys the selected debris. Capture its identity first, but
        // do nothing unless the native effect actually changes NONE to KEY.
        public static void SharedKeyBottleFillPrefix(EmptyBottleItem __instance, PlayerController __0, out object __state)
        {
            __state = null;
            EtgMultiplayerPlugin p = Instance;
            if (p == null || !p.SharedKeysActive || __instance.Contents != EmptyBottleItem.EmptyBottleContents.NONE
                || __0 == null || !GameManager.HasInstance || __0 != GameManager.Instance.PrimaryPlayer
                || StaticReferenceManager.AllDebris == null) return;
            float best = 25f;
            foreach (DebrisObject debris in StaticReferenceManager.AllDebris)
            {
                if (debris == null || !debris.IsPickupObject) continue;
                float distance = (__0.CenterPosition - (Vector2)debris.transform.position).sqrMagnitude;
                if (distance >= best) continue;
                KeyBulletPickup key = debris.GetComponent<KeyBulletPickup>();
                if (key == null) continue;
                best = distance;
                NetPickup entry;
                __state = IsOrdinarySharedKey(key) && p.netPickupsByObject.TryGetValue(key.GetInstanceID(), out entry)
                    ? entry : null;
            }
        }

        public static void SharedKeyBottleFillPostfix(EmptyBottleItem __instance, object __state, bool __runOriginal)
        {
            EtgMultiplayerPlugin p = Instance;
            NetPickup entry = __state as NetPickup;
            if (!__runOriginal || p == null || !p.SharedKeysActive || entry == null || entry.claimed
                || __instance.Contents != EmptyBottleItem.EmptyBottleContents.KEY) return;
            if (!p.IsClient)
            {
                p.CommitHostPickup(entry, byte.MaxValue); // retire only, not a pickup credit
                return;
            }
            if (p.sharedKeyRun == Guid.Empty || p.participantId == Guid.Empty || p.myFloor < 1) return;
            SharedKeyOrder order = new SharedKeyOrder { bottle = __instance, deadline = Time.unscaledTime + 5f,
                packet = new SharedKeyPacket {
                    MessageCode = SharedKeyWire.Request, Phase = SharedKeyPhase.Credit, Category = SharedKeyCategory.Direct,
                    Reason = SharedKeyReason.Direct, Amount = 1, RunId = p.sharedKeyRun, FloorGeneration = p.myFloor,
                    PlayerId = p.participantId, TxId = p.sharedKeyTransactionIds.Allocate(),
                    TargetId = SharedKeyBottleBook.Source(p.myFloor, entry.netId) } };
            p.sharedKeysLocalState.sharedKeyBottles[__instance] = order;
            p.QueueSharedKeyOrder(order);
        }

        public static bool SharedKeyBottleDrinkPrefix(EmptyBottleItem __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin p = Instance;
            if (p == null || !p.SharedKeysActive || __instance.Contents != EmptyBottleItem.EmptyBottleContents.KEY)
                return true;
            if (__0 == null || !GameManager.HasInstance || __0 != GameManager.Instance.PrimaryPlayer
                || __0.activeItems == null || !__0.activeItems.Contains(__instance)
                || p.ClientRecoveryBlocked || p.CheckpointLocalBlocked) return false;
            if (!p.IsClient)
            {
                if (!p.SharedKeyHostReady() || !p.sharedKeyLedger.TryCreditDirect(p.ParticipantForSlot(0),
                    p.sharedKeyTransactionIds.Allocate(), 1, SharedKeyReason.Direct)) return false;
                __instance.Contents = EmptyBottleItem.EmptyBottleContents.NONE;
                NoteSharedKeyCollected();
                p.BroadcastSharedKeySnapshot();
            }
            else
            {
                SharedKeyOrder order;
                if (!p.sharedKeysLocalState.sharedKeyBottles.TryGetValue(__instance, out order) || order.packet.RunId != p.sharedKeyRun
                    || p.myFloor != p.sharedKeyFloor || !p.HasManualPeer) return false;
                order.packet.FloorGeneration = p.myFloor;
                order.packet.Flags = SharedKeyBottleBook.Drink;
                order.deadline = Time.unscaledTime + 5f;
                p.QueueSharedKeyOrder(order);
            }
            return false; // Never clear a client bottle without a matching host receipt.
        }

        // InfiniteKeys also consults OTHER local controllers. Inspect only
        // this holder's passive inventory and currently equipped item.
        private static bool IsLocalPlayerHoldingInfiniteKey(PlayerController player)
        {
            if (player == null) return false;
            if (player.CurrentGun != null && player.CurrentGun.gunName == "AKey-47") return true;
            if (player.passiveItems != null)
                foreach (PassiveItem item in player.passiveItems)
                    if (item != null && item is SkeletonKeyItem) return true;
            return false;
        }

        private bool HostVerifiedInfiniteKey(int slot)
        {
            if (slot == 0)
                return IsLocalPlayerHoldingInfiniteKey(GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null);
            Peer remote;
            PlayerVitals vitals;
            if (!remotePlayers.TryGetValue(slot, out remote) || remote.floor != hostFloorCounter
                || Time.unscaledTime - remote.lastPacketTime > 1.5f || !PickupObjectDatabase.HasInstance
                || !playerVitals.TryGetValue(slot, out vitals) || (vitals.flags & 1) != 0
                || Time.unscaledTime - vitals.lastPacket > 3f || string.IsNullOrEmpty(vitals.equipText)) return false;
            foreach (string part in vitals.equipText.Split(','))
            {
                int id;
                if (!int.TryParse(part, out id) || id < 0) continue;
                PickupObject item = PickupObjectDatabase.GetById(id);
                if (item is SkeletonKeyItem) return true;
                Gun gun = item as Gun;
                if (gun != null && remote.remoteGunId == id && gun.gunName == "AKey-47") return true;
            }
            return false;
        }

        private static long SharedKeyTarget(SharedKeyCategory kind, int id)
        {
            return ((long)kind << 32) | (uint)id;
        }

        private bool ReserveSharedKeys(int slot, long target, int cost, SharedKeyCategory kind,
            bool allowInfinite, out SharedKeyTxOutcome reservation)
        {
            reservation = new SharedKeyTxOutcome();
            if (!SharedKeyHostReady()) return false;
            return sharedKeyLedger.TryReserveSpend(ParticipantForSlot(slot), sharedKeyTransactionIds.Allocate(), target,
                cost, allowInfinite && HostVerifiedInfiniteKey(slot), kind, out reservation);
        }

        private void SettleSharedKeys(SharedKeyTxOutcome reservation, bool success)
        {
            if (reservation.Phase != SharedKeyPhase.Reserved) return;
            SharedKeyTxOutcome result = sharedKeyLedger.CommitReservation(reservation.PlayerId,
                reservation.TxId, reservation.Token, success);
            if (result.Phase == SharedKeyPhase.Committed) BroadcastSharedKeySnapshot();
        }

        private static readonly FieldInfo SharedKeyShopParent =
            AccessTools.Field(typeof(ShopItemController), "m_baseParentShop");

        private static bool SharedKeyCastle()
        {
            Dungeon dungeon = GameManager.HasInstance ? GameManager.Instance.Dungeon : null;
            return dungeon != null && dungeon.tileIndices != null
                && dungeon.tileIndices.tilesetId == GlobalDungeonData.ValidTilesets.CASTLEGEON;
        }

        private static bool SharedKeyStealing(BaseShopController shop, PlayerController player)
        {
            return player != null && (player.IsCapableOfStealing || shop.IsCapableOfBeingStolenFrom);
        }

        public static void SharedKeyPricePostfix(ShopItemController __instance, ref int __result)
        {
            EtgMultiplayerPlugin p = Instance;
            if (p == null || !p.SharedKeysActive || __instance == null || __result <= 0
                || __instance.OverridePrice.HasValue || __instance.IsResourcefulRatKey
                || __instance.CurrencyType != ShopItemController.ShopCurrencyType.COINS
                || !IsOrdinarySharedKey(__instance.item) || SharedKeyShopParent == null) return;
            BaseShopController shop = SharedKeyShopParent.GetValue(__instance) as BaseShopController;
            if (shop == null || shop.baseShopType != BaseShopController.AdditionalShopType.NONE
                || !GameManager.HasInstance || SharedKeyStealing(shop, GameManager.Instance.PrimaryPlayer)) return;
            __result = SharedKeyPolicy.ComputeShopKeyPrice(__result, p.GetActiveFloorPlayerCount(),
                p.GetActiveFloorDifficultyRules(), SharedKeyCastle());
        }

        // Stock generation belongs to the shelf, NOT to each interaction.
        // Keep the item description after native purchase destroys the view:
        // each participant has an independent shop in this mod.
        private sealed class SharedKeyStock
        {
            public ShopItemController view;
            public int generation;
        }

        public static void SharedKeyStockPostfix(ShopItemController __instance, BaseShopController __1)
        {
            EtgMultiplayerPlugin p = Instance;
            if (p == null || !p.SharedKeysActive || p.npcShopRebuilding || __instance == null || __1 == null
                || !GameManager.HasInstance) return;
            if (p.sharedKeysLocalState.sharedKeyStockDungeon != GameManager.Instance.Dungeon)
            {
                p.sharedKeysLocalState.sharedKeyStocks.Clear();
                p.sharedKeysLocalState.sharedKeyStockDungeon = GameManager.Instance.Dungeon;
            }
            Transform anchor = __instance.transform.parent;
            if (anchor == null) return;
            SharedKeyStock stock;
            if (!p.sharedKeysLocalState.sharedKeyStocks.TryGetValue(anchor, out stock))
                p.sharedKeysLocalState.sharedKeyStocks[anchor] = stock = new SharedKeyStock();
            else if (!ReferenceEquals(stock.view, __instance)) stock.generation++;
            stock.view = __instance;
        }

        private int SharedKeyStockGen(NpcShopSlotRuntime slot)
        {
            SharedKeyStock stock;
            return slot.anchor != null && sharedKeysLocalState.sharedKeyStocks.TryGetValue(slot.anchor, out stock) ? stock.generation : 0;
        }

        // Shop packet fields: TargetId = shop, Draw = stable shelf index,
        // StockGeneration = replacement epoch. Spend uses Lock on the wire
        // because the core permits only Door..Oubliette as debit categories.
        private sealed class SharedKeyOrder
        {
            public SharedKeyPacket packet;
            public ShopItemController view;
            public PlayerController buyer;
            public bool granted, paid, replay, reminded;
            public EmptyBottleItem bottle;
            public bool drinkConfirmed;
            public float retry, deadline;
            public SharedKeyTxOutcome hold;
        }
        private sealed class SharedKeyLease
        {
            public SharedKeyTxOutcome hold;
            public SharedKeyPacket request;
            public float until;
        }
        private readonly Dictionary<long, SharedKeyOrder> sharedKeyOrders = new Dictionary<long, SharedKeyOrder>();
        private readonly Dictionary<long, SharedKeyLease> sharedKeyLeases = new Dictionary<long, SharedKeyLease>();
        private SharedKeyOrder sharedKeyReplaying;
        private const ushort SharedKeyPaid = 1;

        private bool ClientShopCreditReady()
        {
            return TransportReady && link == LinkState.Connected && mySlot > 0 && myFloor == sharedKeyFloor
                && !ClientRecoveryBlocked && !CheckpointLocalBlocked && IsWorldSessionEnvelopeReady();
        }

        private bool DescribeSharedKeyOrder(ShopItemController view, BaseShopController shop,
            PlayerController buyer, bool flynt, out SharedKeyOrder order)
        {
            order = null;
            NpcShopRuntime runtime;
            if (!npcShopRuntimes.TryGetValue(shop, out runtime)) return false;
            int index = runtime.slots.FindIndex(s => ReferenceEquals(s.item, view));
            if (index < 0) return false;
            int shopId = EnvironmentId(0, shop);
            if (shopId <= 0 || sharedKeyRun == Guid.Empty || participantId == Guid.Empty || sharedKeyFloor < 1) return false;
            order = new SharedKeyOrder { view = view, buyer = buyer, deadline = Time.unscaledTime + 5f,
                packet = new SharedKeyPacket {
                    MessageCode = SharedKeyWire.Request, RunId = sharedKeyRun, FloorGeneration = sharedKeyFloor,
                    PlayerId = participantId, TargetId = shopId, Draw = (uint)index, TxId = sharedKeyTransactionIds.Allocate(),
                    StockGeneration = SharedKeyStockGen(runtime.slots[index]), Reason = SharedKeyReason.ShopPurchase,
                    Category = flynt ? SharedKeyCategory.Lock : SharedKeyCategory.Shop,
                    Phase = flynt ? SharedKeyPhase.Reserve : SharedKeyPhase.Credit,
                    Cost = flynt ? view.ModifiedPrice : 0,
                    Amount = flynt ? 0 : 1
                } };
            return SharedKeySettlement.ValidShopAmounts(flynt, order.packet.Cost, order.packet.Amount);
        }

        private static long SharedKeyShelf(SharedKeyPacket packet)
        {
            return unchecked((long)0x4000000000000000 | (packet.TargetId << 24) | packet.Draw);
        }

        private bool VerifySharedKeyStock(SharedKeyPacket packet, int slot, bool flynt)
        {
            Vector2 requester;
            if (!SharedKeySettlement.ValidShopAmounts(flynt, packet.Cost, packet.Amount)
                || packet.TargetId <= 0 || packet.TargetId > int.MaxValue || packet.Draw > 65535
                || !TryCoopPosition(slot, out requester)) return false;
            foreach (NpcShopRuntime runtime in npcShopRuntimes.Values)
            {
                if (runtime.shop == null || EnvironmentId(0, runtime.shop) != packet.TargetId
                    || packet.Draw >= runtime.slots.Count) continue;
                NpcShopSlotRuntime shelf = runtime.slots[(int)packet.Draw];
                if (shelf.saved == null || (requester - shelf.saved.position).sqrMagnitude > 36f) return false;
                if (slot != 0)
                {
                    // Clients roll independent per-player shop stock; verify real shop, shelf proximity,
                    // shop type, and bounded amount/cost without requiring identical Host slot inventory.
                    if (flynt) return runtime.shop.baseShopType == BaseShopController.AdditionalShopType.KEY;
                    return runtime.shop.baseShopType == BaseShopController.AdditionalShopType.NONE;
                }
                if (SharedKeyStockGen(shelf) != packet.StockGeneration) return false;
                ShopItemController view = shelf.item;
                int currency = view == null ? shelf.saved.currency : (int)view.CurrencyType;
                if (flynt)
                    return runtime.shop.baseShopType == BaseShopController.AdditionalShopType.KEY
                        && currency == (int)ShopItemController.ShopCurrencyType.KEYS
                        && packet.Cost > 0 && packet.Cost == (view == null ? shelf.saved.price : view.CurrentPrice);
                if (runtime.shop.baseShopType != BaseShopController.AdditionalShopType.NONE
                    || currency != (int)ShopItemController.ShopCurrencyType.COINS
                    || !SharedKeyPolicy.IsOrdinarySharedKeyItemId(shelf.saved.pickup, false)) return false;
                PickupObject item = view == null ? PickupObjectDatabase.GetById(shelf.saved.pickup) : view.item;
                return IsOrdinarySharedKey(item) && packet.Amount == ((KeyBulletPickup)item).numberKeyBullets;
            }
            return false;
        }

        // Harmony shares __state per declaring type. Do not alias the bool
        // used by NpcShopPurchaseBegin/End on these same two methods.
        private static class SharedKeyShopHooks
        {
            public static bool SharedKeyShopPrefix(ShopItemController __instance, PlayerController __0,
                MethodBase __originalMethod, out object __state)
            {
                __state = null;
                EtgMultiplayerPlugin p = Instance;
                if (p == null || !p.SharedKeysActive || __instance == null || __0 == null || !GameManager.HasInstance
                    || __0 != GameManager.Instance.PrimaryPlayer || __instance.Acquired || __instance.item == null
                    || p.npcShopRebuilding || SharedKeyShopParent == null) return true;
                BaseShopController shop = SharedKeyShopParent.GetValue(__instance) as BaseShopController;
                if (shop == null) return true;
                bool forced = __originalMethod.Name == "ForceSteal";
                // Only a paid Flynt sale may reserve keys. Theft and free grants
                // still need a receipt when the item itself is an ordinary key.
                bool flynt = __instance.CurrencyType == ShopItemController.ShopCurrencyType.KEYS
                    && shop.baseShopType == BaseShopController.AdditionalShopType.KEY
                    && !forced && !SharedKeyStealing(shop, __0) && __instance.ModifiedPrice > 0;
                if (!flynt && !IsOrdinarySharedKey(__instance.item)) return true;
                if (p.sharedKeysLocalState.sharedKeyBuying != null || (!forced && __instance.Locked) || !p.CanUseLocalNpc(__0)) return false;
                SharedKeyOrder order;
                if (flynt && p.sharedKeyReplaying != null)
                {
                    order = p.sharedKeyReplaying;
                    if (order.view != __instance || order.buyer != __0 || order.packet.Cost != __instance.ModifiedPrice
                        || order.packet.Token == 0 || order.packet.Phase != SharedKeyPhase.Reserved) return false;
                }
                else
                {
                    if (!p.IsClient && !p.SharedKeyHostReady()) return false;
                    if (p.IsClient && !forced && __instance.CurrencyType == ShopItemController.ShopCurrencyType.COINS
                        && !SharedKeyStealing(shop, __0) && (!p.ClientShopCreditReady() || !p.IncomeApplicationReady()))
                    {
                        p.ShowLayoutNotice(MenuText("Reconnecting. Try buying the key again in a moment.",
                            "正在同步，请稍后再购买钥匙。"), 2f);
                        return false;
                    }
                    if (!p.DescribeSharedKeyOrder(__instance, shop, __0, flynt, out order)) return false;
                    if (flynt)
                    {
                        if (p.IsClient)
                        {
                            foreach (SharedKeyOrder other in p.sharedKeyOrders.Values)
                                if (ReferenceEquals(other.view, __instance)) return false;
                            p.QueueSharedKeyOrder(order);
                            return false;
                        }
                        if (!p.ReserveSharedKeys(0, SharedKeyShelf(order.packet), order.packet.Cost,
                            SharedKeyCategory.Lock, false, out order.hold)) return false;
                    }
                }
                p.sharedKeysLocalState.sharedKeyBuying = order;
                __state = order;
                return true;
            }

            // Only the matching native prefab grant can prove delivery. PurchaseItem(false)
            // is ambiguous: both ForceOutOfStock (no grant) and successful theft call it.
            public static void SharedKeyShopGrantPostfix(KeyBulletPickup __instance, PlayerController __0, bool __runOriginal)
            {
                EtgMultiplayerPlugin p = Instance;
                if (!__runOriginal || p == null || p.directPrefabGrantDepth <= 0 || !IsOrdinarySharedKey(__instance)) return;
                SharedKeyOrder order = p.sharedKeysLocalState.sharedKeyBuying;
                if (order != null && order.packet.Phase == SharedKeyPhase.Credit && order.buyer == __0)
                    order.granted = true;
            }

            public static void SharedKeyPurchasePrefix(ShopItemController __0, bool __1)
            {
                EtgMultiplayerPlugin p = Instance;
                if (p != null && __1 && p.sharedKeysLocalState.sharedKeyBuying != null && ReferenceEquals(p.sharedKeysLocalState.sharedKeyBuying.view, __0))
                    p.sharedKeysLocalState.sharedKeyBuying.paid = true;
            }

            public static Exception SharedKeyShopFinalizer(Exception __exception, object __state)
            {
                EtgMultiplayerPlugin p = Instance;
                SharedKeyOrder order = __state as SharedKeyOrder;
                if (p == null || order == null || !ReferenceEquals(p.sharedKeysLocalState.sharedKeyBuying, order)) return __exception;
                p.sharedKeysLocalState.sharedKeyBuying = null;
                bool credit = order.packet.Phase == SharedKeyPhase.Credit;
                bool success = SharedKeySettlement.SettleShop(credit, order.granted, order.paid, __exception != null);
                if (credit)
                {
                    if (!success) return __exception;
                    if (p.IsClient)
                    {
                        p.LogBoth("Shared key shop credit queued: tx=" + order.packet.TxId
                            + " floor=" + order.packet.FloorGeneration + " paid=" + order.paid);
                        p.QueueSharedKeyOrder(order);
                    }
                    else p.CreditSharedKeyShop(order.packet);
                }
                else
                {
                    order.paid = success; // Client replay also reports native failure, never a debit.
                    if (!p.IsClient) p.SettleSharedKeys(order.hold, success);
                }
                return __exception;
            }
        }

        private bool CreditSharedKeyShop(SharedKeyPacket packet)
        {
            if (!SharedKeyHostReady() || !sharedKeyLedger.TryCreditShopPurchase(packet.PlayerId, (int)packet.TargetId,
                (int)packet.Draw, packet.StockGeneration, packet.Amount)) return false;
            BroadcastSharedKeySnapshot();
            return true;
        }

        private void QueueSharedKeyOrder(SharedKeyOrder order)
        {
            sharedKeyOrders[order.packet.TxId] = order;
            order.retry = Time.unscaledTime + 0.4f;
            if (HasManualPeer) SendWorldPacket(SharedKeyWire.Encode(order.packet), manualPeer);
        }

        // Both return true for a recognized frame even if admission fails:
        // a malformed shared-key request must never fall through to DoorLock.
        private bool TryHandleSharedKeyPacketFromClient(byte[] data, int offset, int length, Peer connection)
        {
            if (!SharedKeyWire.IsSharedKeyPacket(data, offset, length)) return false;
            SharedKeyPacket packet;
            if (!SharedKeyWire.TryDecode(data, offset, length, out packet) || packet.MessageCode != SharedKeyWire.Request
                || connection == null || !connection.contentVerified || connection.assignedSlot <= 0
                || connection.assignedSlot > MaxPeers || connection.recoveryRequired
                || connection.participantId != packet.PlayerId
                || ParticipantForSlot(connection.assignedSlot) != packet.PlayerId || !SharedKeyHostReady()
                || packet.RunId != sharedKeyRun
                || !SharedKeySettlement.CurrentFloor(connection.loadedFloor, hostFloorCounter,
                    packet.FloorGeneration, sharedKeyFloor)) return true;
            if (packet.Reason == SharedKeyReason.OublietteWaiver)
            {
                if (packet.Phase == SharedKeyPhase.Reserve && packet.Category == SharedKeyCategory.Oubliette
                    && sharedKeysLocalState.sharedKeyProbe > 0 && packet.TxId == sharedKeysLocalState.sharedKeyProbe && packet.TargetId == sharedKeysLocalState.sharedKeyProbe
                    && packet.Cost == 0 && packet.Amount == 0 && packet.Token == 0 && packet.Flags <= 1)
                    sharedKeysLocalState.sharedKeyAvailability[packet.PlayerId] = new SharedKeyAvailability {
                        canObtain = packet.Flags != 0, at = Time.unscaledTime };
                return true; // An availability report can never authorize a debit or a waiver.
            }
            if (packet.Reason == SharedKeyReason.Shrine)
            {
                ReceiveSharedKeyShrineReceipt(packet, connection);
                return true;
            }
            SharedKeyPacket reply = packet;
            reply.MessageCode = SharedKeyWire.State;
            reply.Phase = SharedKeyPhase.Rejected;
            if (packet.Reason == SharedKeyReason.Direct)
            {
                bool credited;
                if (!sharedKeysLocalState.sharedKeyBottleBook.Apply(packet, sharedKeyLedger,
                    id => RetireSharedBottleKey(connection, id), out credited)) return true;
                if (credited) BroadcastSharedKeySnapshot();
                reply.Phase = SharedKeyPhase.Committed;
            }
            else if (packet.Reason != SharedKeyReason.ShopPurchase) return true;
            else if (SharedKeySettlement.ShopCredit(packet))
            {
                if (sharedKeyLedger.HasShopPurchase(packet)) reply.Phase = SharedKeyPhase.Committed;
                else
                {
                    if (!VerifySharedKeyStock(packet, connection.assignedSlot, false)) return true;
                    if (CreditSharedKeyShop(packet)) reply.Phase = SharedKeyPhase.Committed;
                }
            }
            else if (packet.Phase == SharedKeyPhase.Reserve && packet.Category == SharedKeyCategory.Lock
                && packet.Flags == 0 && packet.Token == 0 && packet.Amount == 0)
            {
                if (!VerifySharedKeyStock(packet, connection.assignedSlot, true)) return true;
                SharedKeyTxOutcome hold;
                long target = SharedKeyShelf(packet);
                bool first = sharedKeyLedger.TryReserveSpend(packet.PlayerId, packet.TxId, target, packet.Cost,
                    false, SharedKeyCategory.Lock, out hold);
                if (first) sharedKeyLeases[hold.Token] = new SharedKeyLease {
                    hold = hold, request = packet, until = Time.unscaledTime + 15f };
                if (hold.TargetId == target && hold.ReservedCost == packet.Cost && hold.Phase == SharedKeyPhase.Reserved)
                {
                    reply.Phase = SharedKeyPhase.Reserved;
                    reply.Token = hold.Token;
                }
            }
            else if (packet.Phase == SharedKeyPhase.Commit && packet.Category == SharedKeyCategory.Lock
                && packet.Flags <= SharedKeyPaid && packet.Amount == 0)
            {
                SharedKeyLease lease;
                if (sharedKeyLeases.TryGetValue(packet.Token, out lease))
                {
                    SharedKeyPacket original = lease.request;
                    if (original.PlayerId != packet.PlayerId || original.TxId != packet.TxId
                        || original.TargetId != packet.TargetId || original.Draw != packet.Draw
                        || original.StockGeneration != packet.StockGeneration || original.Cost != packet.Cost) return true;
                    sharedKeyLeases.Remove(packet.Token);
                    bool paid = packet.Flags == SharedKeyPaid;
                    SettleSharedKeys(lease.hold, paid);
                    reply.Phase = paid ? SharedKeyPhase.Committed : SharedKeyPhase.Failed;
                }
            }
            else return true;
            reply.Version = sharedKeyLedger.Version;
            reply.Balance = sharedKeyLedger.SharedKeyCount;
            SendWorldPacket(SharedKeyWire.Encode(reply), connection.handle);
            return true;
        }

        private bool TryHandleSharedKeyPacketFromHost(byte[] data, int offset, int length)
        {
            if (!SharedKeyWire.IsSharedKeyPacket(data, offset, length)) return false;
            SharedKeyPacket packet;
            if (!SharedKeysActive || !IsClient || !SharedKeyWire.TryDecode(data, offset, length, out packet)
                || packet.MessageCode != SharedKeyWire.State || packet.FloorGeneration != myFloor
                || myFloor < 1 || packet.FloorGeneration < sharedKeyFloor) return true;
            if (sharedKeyRun == Guid.Empty)
            {
                if (packet.Phase != SharedKeyPhase.Snapshot) return true;
                sharedKeyRun = packet.RunId;
            }
            if (packet.RunId != sharedKeyRun) return true;
            if (packet.FloorGeneration > sharedKeyFloor) AdvanceSharedKeysFloor(packet.FloorGeneration);
            if (packet.Phase == SharedKeyPhase.Snapshot)
            {
                if (packet.Flags == SharedKeyCheckStock && packet.TxId > 0 && packet.Version >= sharedKeyVersion
                    && packet.Balance == 0 && myFloor == 1) sharedKeysLocalState.sharedKeyProbePending = packet.TxId;
                ApplySharedKeyMirror(packet.Balance, packet.Version);
                return true;
            }
            SharedKeyOrder order;
            if (packet.PlayerId != participantId || !sharedKeyOrders.TryGetValue(packet.TxId, out order)
                || packet.TargetId != order.packet.TargetId || packet.Category != order.packet.Category
                || packet.StockGeneration != order.packet.StockGeneration || packet.Draw != order.packet.Draw
                || packet.Cost != order.packet.Cost || packet.Reason != order.packet.Reason
                || packet.Amount != order.packet.Amount) return true;
            if (packet.Reason == SharedKeyReason.Direct)
            {
                if (packet.Flags != order.packet.Flags || packet.Phase != SharedKeyPhase.Committed) return true;
                ApplySharedKeyMirror(packet.Balance, packet.Version);
                if (packet.Flags == SharedKeyBottleBook.Drink) order.drinkConfirmed = true;
                else sharedKeyOrders.Remove(packet.TxId);
                return true;
            }
            if (SharedKeySettlement.ShopCredit(order.packet))
            {
                if (packet.Phase != SharedKeyPhase.Committed && packet.Phase != SharedKeyPhase.Rejected) return true;
                LogBoth("Shared key shop credit " + packet.Phase + ": tx=" + packet.TxId
                    + " balance=" + packet.Balance + " version=" + packet.Version);
            }
            ApplySharedKeyMirror(packet.Balance, packet.Version);
            if (packet.Phase == SharedKeyPhase.Reserved)
            {
                if (order.packet.Phase == SharedKeyPhase.Reserve && Time.unscaledTime < order.deadline)
                {
                    order.packet.Phase = SharedKeyPhase.Reserved;
                    order.packet.Token = packet.Token;
                    order.replay = true;
                }
            }
            else sharedKeyOrders.Remove(packet.TxId);
            return true;
        }

        // Called by TickDoorLock on the Unity thread. Never run a native
        // interaction directly from the receive pump, nor twice on retransmit.
        private void TickSharedKeys()
        {
            if (!SharedKeysActive) return;
            float now = Time.unscaledTime;
            if (!IsClient)
            {
                if (!SharedKeyHostReady()) return;
                if (sharedKeyLeases.Count > 0)
                    foreach (SharedKeyLease lease in new List<SharedKeyLease>(sharedKeyLeases.Values))
                        if (now >= lease.until)
                        {
                            sharedKeyLeases.Remove(lease.hold.Token);
                            SettleSharedKeys(lease.hold, false);
                        }
                if (now >= sharedKeysLocalState.sharedKeyNextSnapshot) BroadcastSharedKeySnapshot();
                return;
            }
            if (sharedKeyVersion >= 0) ApplySharedKeyMirror(sharedKeyBalance, sharedKeyVersion);
            if (sharedKeysLocalState.sharedKeyProbePending > 0 && HasManualPeer && participantId != Guid.Empty && sharedKeyBalance == 0
                && GameManager.HasInstance && GameManager.Instance.PrimaryPlayer != null && SharedKeyCastle())
            {
                SharedKeyPacket report = new SharedKeyPacket {
                    MessageCode = SharedKeyWire.Request, Phase = SharedKeyPhase.Reserve,
                    Category = SharedKeyCategory.Oubliette, Reason = SharedKeyReason.OublietteWaiver,
                    RunId = sharedKeyRun, FloorGeneration = sharedKeyFloor, PlayerId = participantId,
                    TargetId = sharedKeysLocalState.sharedKeyProbePending, TxId = sharedKeysLocalState.sharedKeyProbePending,
                    Flags = LocalShopHasAffordableKey() ? (ushort)1 : (ushort)0 };
                sharedKeysLocalState.sharedKeyProbePending = 0;
                SendWorldPacket(SharedKeyWire.Encode(report), manualPeer);
            }
            if (sharedKeyOrders.Count == 0 || !HasManualPeer) return;
            foreach (SharedKeyOrder order in new List<SharedKeyOrder>(sharedKeyOrders.Values))
            {
                if (order.drinkConfirmed)
                {
                    sharedKeyOrders.Remove(order.packet.TxId);
                    SharedKeyOrder current;
                    if (order.bottle != null && sharedKeysLocalState.sharedKeyBottles.TryGetValue(order.bottle, out current)
                        && ReferenceEquals(current, order))
                    {
                        sharedKeysLocalState.sharedKeyBottles.Remove(order.bottle);
                        if (order.bottle.Contents == EmptyBottleItem.EmptyBottleContents.KEY)
                            order.bottle.Contents = EmptyBottleItem.EmptyBottleContents.NONE;
                        NoteSharedKeyCollected();
                    }
                    continue;
                }
                if (SharedKeySettlement.Expired(order.packet, sharedKeyRun, myFloor, participantId,
                    order.replay, now, order.deadline))
                {
                    sharedKeyOrders.Remove(order.packet.TxId);
                    continue;
                }
                if (order.replay)
                {
                    order.replay = false;
                    sharedKeyReplaying = order;
                    try
                    {
                        if (now < order.deadline && order.view != null && order.buyer != null
                            && !order.view.Locked && !order.view.Acquired && CanUseLocalNpc(order.buyer)
                            && ((Vector2)order.view.transform.position - order.buyer.CenterPosition).sqrMagnitude <= 36f)
                            order.view.Interact(order.buyer);
                    }
                    catch (Exception e) { DoorLog("key-shop", "Shared key purchase failed: " + e.Message); }
                    finally { sharedKeyReplaying = null; }
                    order.packet.Phase = SharedKeyPhase.Commit;
                    order.packet.Flags = order.paid ? SharedKeyPaid : (ushort)0;
                    order.retry = now;
                }
                if (now < order.retry) continue;
                bool credit = SharedKeySettlement.ShopCredit(order.packet);
                if (credit && !ClientShopCreditReady()) continue;
                if (credit && !order.reminded && now >= order.deadline)
                {
                    order.reminded = true;
                    ShowLayoutNotice(MenuText("Key purchase pending. Return to the shop shelf.",
                        "钥匙购买待确认，请回到货架附近。"), 4f);
                }
                order.retry = now + (credit && now >= order.deadline ? 2f : .5f);
                SendWorldPacket(SharedKeyWire.Encode(order.packet), manualPeer);
            }
        }


        private static bool IsSharedKeyEntrance(SecretFloorInteractableController entry)
        {
            if (entry == null || entry.IsResourcefulRatPit || entry.GoesToRatFloor
                || entry.TargetTileset != GlobalDungeonData.ValidTilesets.SEWERGEON
                || entry.WorldLocks == null || entry.WorldLocks.Count != 2 || !SharedKeyCastle()) return false;
            foreach (InteractableLock latch in entry.WorldLocks)
                if (latch == null || latch.IsBusted || latch.Suppress
                    || latch.lockMode != InteractableLock.InteractableLockMode.NORMAL) return false;
            return true;
        }

        public static void SharedKeyEntrancePostfix(SecretFloorInteractableController __instance)
        {
            EtgMultiplayerPlugin p = Instance;
            if (p != null && p.SharedKeysActive && IsSharedKeyEntrance(__instance)) p.sharedKeysLocalState.sharedKeyEntrance = __instance;
        }

        public static bool SharedKeyEntrancePrefix(SecretFloorInteractableController __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin p = Instance;
            if (p == null || !p.SharedKeysActive || !IsSharedKeyEntrance(__instance)) return true;
            p.sharedKeysLocalState.sharedKeyEntrance = __instance;
            foreach (InteractableLock latch in __instance.WorldLocks)
                if (latch.IsLocked)
                {
                    if (p.CanUseLocalNpc(__0)) DoorLockInteractPrefix(latch, __0);
                    return false; // Wait for lock animation before the native level transition.
                }
            return true;
        }

        private bool IsSharedKeyEntranceLock(object target)
        {
            InteractableLock latch = target as InteractableLock;
            return latch != null && IsSharedKeyEntrance(sharedKeysLocalState.sharedKeyEntrance) && sharedKeysLocalState.sharedKeyEntrance.WorldLocks.Contains(latch);
        }

        private const ushort SharedKeyCheckStock = 2;
        private struct SharedKeyAvailability
        {
            public bool canObtain;
            public float at;
        }

        private bool TeamCanAcquireOrdinaryKey()
        {
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                if (HostVerifiedInfiniteKey(slot)) return true;
                Peer remote;
                if (slot == 0 || !remotePlayers.TryGetValue(slot, out remote) || remote.floor != hostFloorCounter
                    || Time.unscaledTime - remote.lastPacketTime > 3f || !remote.hasPos) continue;
                SharedKeyAvailability availability;
                if (!sharedKeysLocalState.sharedKeyAvailability.TryGetValue(remote.participantId, out availability)
                    || Time.unscaledTime - availability.at > 6f || availability.canObtain) return true;
            }
            foreach (NetPickup entry in netPickupsById.Values)
                if (entry != null && !entry.claimed && IsOrdinarySharedKey(entry.pickup)) return true;
            return LocalShopHasAffordableKey();
        }

        private bool LocalShopHasAffordableKey()
        {
            PlayerController player = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (player != null && player.carriedConsumables != null)
                foreach (NpcShopRuntime runtime in npcShopRuntimes.Values)
                {
                    if (runtime.shop == null || runtime.shop.baseShopType != BaseShopController.AdditionalShopType.NONE) continue;
                    foreach (NpcShopSlotRuntime slot in runtime.slots)
                    {
                        ShopItemController view = slot.item;
                        if (view != null && !view.Acquired && !view.Locked && IsOrdinarySharedKey(view.item)
                            && view.CurrencyType == ShopItemController.ShopCurrencyType.COINS
                            && player.carriedConsumables.Currency >= view.ModifiedPrice) return true;
                    }
                }
            return false;
        }

        // Interact() on the entrance is normally unreachable while locked
        // (GetDistanceToPoint returns 1000). The explicit WorldLocks.Interact
        // path therefore confirms entry too. Never spend in Start/Update.
        private bool TryOpenSharedKeyLock(object target, int slot, int id)
        {
            if (!SharedKeyHostReady() || !DoorIsLocked(target) || DoorIsBusted(target)) return false;
            DungeonDoorController door = target as DungeonDoorController;
            InteractableLock latch = target as InteractableLock;
            if (door != null && door.IsSealed) return false;
            if (latch != null && (latch.Suppress || latch.lockMode != InteractableLock.InteractableLockMode.NORMAL))
                return false;
            bool sewer = sharedKeyFloor == 1 && IsSharedKeyEntranceLock(target);
            SharedKeyCategory kind = sewer ? SharedKeyCategory.Oubliette :
                door != null ? SharedKeyCategory.Door : SharedKeyCategory.Lock;
            SharedKeyTxOutcome hold;
            bool held = ReserveSharedKeys(slot, SharedKeyTarget(kind, id), 1, kind, true, out hold);
            if (!held)
            {
                if (!sewer || hold.Reason != SharedKeyReason.InsufficientKeys
                    || sharedKeyLedger.SharedKeyCount != 0 || sharedKeyLedger.TotalReserved != 0) return false;
                int left = 0, paid, waived;
                foreach (InteractableLock other in sharedKeysLocalState.sharedKeyEntrance.WorldLocks) if (other.IsLocked) left++;
                if (!sharedKeyLedger.TryApplyOublietteDeficitWaiver(left, TeamCanAcquireOrdinaryKey(),
                    out paid, out waived)) return false;
                BroadcastSharedKeySnapshot();
            }
            doorStateApplyScope.BeginApply();
            try
            {
                UnlockDoor(target);
                if (!held)
                    foreach (InteractableLock other in sharedKeysLocalState.sharedKeyEntrance.WorldLocks)
                    {
                        if (!other.IsLocked || other == latch) continue;
                        UnlockDoor(other);
                        if (!other.IsLocked) PublishLocalDoorChange(other, DoorLockWire.StateUnlocked);
                    }
            }
            catch (Exception e) { DoorLog("shared-key", "Shared key unlock failed: " + e.Message); }
            finally
            {
                doorStateApplyScope.EndApply();
                if (held) SettleSharedKeys(hold, !DoorIsLocked(target));
            }
            if (DoorIsLocked(target)) return false;
            if (held && hold.ReservedCost != 0) doorLockKeysCharged++;
            return true;
        }
    }
#endif
}
