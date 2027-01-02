using System;
using System.Collections.Generic;
using System.Net;
using System.Reflection;
using System.Text;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte MsgPickupDrop = PickupWire.Drop;
        private const byte MsgPickupSpawn = PickupWire.Spawn;
        private const byte MsgPickupClaim = PickupWire.Claim;
        private const byte MsgPickupRemove = PickupWire.Remove;
        private const byte MsgPickupAck = PickupWire.Ack;
        private const byte MsgPickupDropAck = PickupWire.DropAck;
        private const byte MsgPickupReject = PickupWire.Reject;
        // Protocol 28: the client that announced a drop says the drop is gone again.  A gun whose
        // throw returns to its thrower (or any drop the local game takes back) is that player's own
        // object again, so the shared copy the host already made for it is a phantom - a second gun
        // of the same id lying in a world where the thrower is holding it.  Without this message the
        // only options were destroying the player's own object (the harm this replaced) or leaving
        // the phantom in place, and both were measured.
        private const byte MsgPickupRetract = PickupWire.Retract;
        private const int PickupHeaderSize = PickupWire.HeaderSize;
        private const int PickupSpawnLength = PickupWire.SpawnLength;
        private const int PickupDropLength = PickupSpawnLength;
        private const int PickupRemoveLength = PickupSpawnLength;
        private const int PickupClaimLength = PacketSize;
        private const float PickupRetryInterval = 0.35f;
        private const float PickupWaitTtl = 12f;
        private const float PickupSpawnRetryLimit = 2.8f;
        private const float PickupDropRecoveryInterval = 4f;
        private const float PickupOutcomeRecoveryInterval = 1f;
        private const int PickupSpawnCapacity = 512;
        private const int PickupOutcomeCapacity = 64;
        private const int PickupOutstandingCapacity = 1024;
        private const int PickupGrantJournalCapacity = 100000;
        private const int PickupDropJournalCapacity = 256;
        private const int DropReceiptWindowSize = 512;
        private const int DropReceiptPeerCapacity = 64;
        // V04（0x5A）：撤回（`MsgPickupRetract`）是单发且没有 ACK，丢了主机的幻影拷贝会一直留到会话/
        // 换层清理。改成待发队列 + 有界重发（同一个 operation id，主机侧按回执窗口幂等）。
        // `PickupRetractResendCount` 是**总尝试预算**（收到 Ack 时立刻发的那一份计作第 1 次）；
        // 预算用尽即明确放弃（`pickupRetractTimeouts`），条目摘表。
        private const int PickupRetractResendCount = 3;
        private const float PickupRetractResendInterval = 0.5f;

        private struct SharedKeyChimeClaim
        {
            public PlayerController collector;
            public int scene, floor;
            public uint epoch, binding;
        }

        private void RememberSharedKeyChimeClaim(NetPickup entry, PlayerController player)
        {
            if (!IsOrdinarySharedKey(entry.pickup)) return;
            entry.chimeClaim = new SharedKeyChimeClaim { collector = player, scene = pickupOutcomeScene,
                floor = myFloor, epoch = sessionEpoch, binding = localOriginBinding };
        }

        private bool IsCurrentSharedKeyChimeClaim(SharedKeyChimeClaim claim)
        {
            return claim.collector != null && claim.scene == pickupOutcomeScene && claim.floor == myFloor
                && claim.epoch == sessionEpoch && claim.binding == localOriginBinding
                && !ClientRecoveryBlocked && !CheckpointLocalBlocked && GameManager.HasInstance
                && ReferenceEquals(claim.collector, GameManager.Instance.PrimaryPlayer);
        }

        private sealed class NetPickup
        {
            public int netId;
            public int pickupObjectId;
            public PickupObject pickup;
            public DebrisObject debris;
            public PickupState state;
            public Vector2 position;
            public bool claimed;
            public bool pendingClaim;
            public SharedKeyChimeClaim chimeClaim;
            // A pedestal can win on an already-sent retry after the first reply rejects.
            public SharedKeyChimeClaim pedestalChimeClaim;
            public float claimSentAt;
            public bool claimLogged;
            public bool rejectLogged;
            public Guid owner;
            public bool pendingShare;
            public float shareSentAt;
            // R6-P13 (plan 9.4 step 6 "reverse index replaces the hot-path full-table
            // lookup"): the ground object's instance id lives on the entry, so removal
            // no longer walks the whole object table to find its own key.  It is set
            // once in TrackPickup, before the entry is reachable, and cleared on
            // removal; the entry's pickup object never changes afterwards.
            public int groundObjectId;
            public byte pedestalVariant;
            public RewardPedestal pedestal;
            public RainbowLootGroup rainbowGroup;
            public bool pendingGroundAlignment;
            public List<Renderer> hiddenDropRenderers;
        }

        private sealed class LocalDrop
        {
            public PickupObject pickup;
            public DebrisObject debris;
            public uint epoch;
            public int floor;
            public uint heartStorageTransaction;
            public bool puzzleBoxReward;
        }

        private sealed class PendingDrop
        {
            public byte[] packet;
            public float sentAt;
            public float retryAt, retryUntil, retryDelay;
            public LocalDrop escrow;
            public PickupState state;
            public bool rejected;
            public bool durable;
            // V04（0x5A）：本地游戏把丢弃物收回去之后要撤回主机那份幻影拷贝。撤回本身没有 ACK，所以
            // 条目**留在 `pendingDrops` 里当待发队列**：按有界次数重发，直到主机的移除广播落地或次数用尽。
            public int retractNetId;
            public int retractAttempts;
            public float retractAt;
        }

        private sealed class PickupOutcome
        {
            public byte[] packet;
            public byte[] removalPacket;
            public PickupState state;
            public Guid winner;
            public byte slot;
            public PickupObject localPickup;
            public SharedKeyChimeClaim chimeClaim;
            public float nextSend;
            public float retryAt, retryUntil, retryDelay;
            public readonly HashSet<Guid> beneficiaries = new HashSet<Guid>();
            public readonly HashSet<Guid> acknowledged = new HashSet<Guid>();
        }

        private sealed class DropReceiptWindow
        {
            private readonly int[] operations = new int[DropReceiptWindowSize];
            private readonly int[] results = new int[DropReceiptWindowSize];
            public int highest;
            public readonly Dictionary<int, int> winchesterKeyFloors = new Dictionary<int, int>();

            public bool TryGet(int operation, out int result)
            {
                int index = operation % DropReceiptWindowSize;
                result = results[index];
                return operation > highest - DropReceiptWindowSize && operations[index] == operation;
            }

            public void Record(int operation, int result)
            {
                int index = operation % DropReceiptWindowSize;
                operations[index] = operation;
                results[index] = result;
                highest = Math.Max(highest, operation);
            }
        }

        private struct PickupWait
        {
            public float due, until;
            private float delay;

            public void Retry(float now, float limit)
            {
                delay = Math.Min(limit, Math.Max(PickupRetryInterval, delay * 2f));
                due = now + delay;
            }
        }

        private readonly Dictionary<int, NetPickup> netPickupsById = new Dictionary<int, NetPickup>();
        private readonly Dictionary<int, NetPickup> netPickupsByObject = new Dictionary<int, NetPickup>();
        private readonly Dictionary<int, LocalDrop> pendingLocalDrops = new Dictionary<int, LocalDrop>();
        private readonly Dictionary<int, PendingDrop> pendingDrops = new Dictionary<int, PendingDrop>();
        private readonly Dictionary<Guid, DropReceiptWindow> dropReceiptWindows = new Dictionary<Guid, DropReceiptWindow>();
        private readonly Dictionary<int, byte[]> pendingPickupSpawns = new Dictionary<int, byte[]>();
        private readonly Dictionary<int, PickupWait> pickupSpawnRetryAt = new Dictionary<int, PickupWait>();
        private sealed class PickupsLocalState
        {
            internal readonly SharedPickupSpawnScopeCore spawn = new SharedPickupSpawnScopeCore();
            public readonly List<KeyValuePair<int, byte[]>> scratchPickupSpawns = new List<KeyValuePair<int, byte[]>>();
            public float pickupDiagAt;
            // `TickSharedPickups` retires entries of both drop maps on every frame, so
            // the two snapshots are reused instead of copying the maps each tick.
            public readonly List<KeyValuePair<int, LocalDrop>> scratchLocalDropSnapshot =
                new List<KeyValuePair<int, LocalDrop>>();
            public readonly List<KeyValuePair<int, PendingDrop>> scratchPendingDropSnapshot =
                new List<KeyValuePair<int, PendingDrop>>();
            // 撤回路径（收包 `RemovePendingRetract` 与每帧 `TickPendingDropRetracts`）各自复用这一份，
            // 不与上面 `TickSharedPickups` 迭代中的 `scratchPendingDropSnapshot` 共用，避免互相清空。
            public readonly List<KeyValuePair<int, PendingDrop>> scratchPendingRetracts =
                new List<KeyValuePair<int, PendingDrop>>();
            public long pickupOutcomesDeferred;
            public long pickupOutcomeDeferPeak;
            public long pickupOutcomeWaitPeak;
            // R6-P13: how the pickup object table and the room registries are reached.
            // `...Fallbacks` must stay 0 (it counts the legacy full scans); the `...Scanned`
            // numbers are what those scans would have visited, so the row shows the avoided
            // work instead of asserting it.
            public long pickupUnregisterIndexed, pickupUnregisterFallbacks, pickupUnregisterEntriesScanned;
            public long pickupUnregisterEntriesAvoided;
            public float dropBlockLogAt;
            public long localDropLogCount;
            public long thrownGroundedLogCount, dropRejectedByGateTotal, dropGateLogCount;
            public long throwGunLogCount, ceaseAttackCalls;
            public long dropRetractsSent, pickupRetracted, pickupRetractRejected;
            public long pickupRetractMissing;
            // V04（0x5A）：`retractResends` = 待发队列里的重发次数，`retractConfirmed` = 主机移除广播证明
            // 落地、条目收工的条数，`retractTimeouts` = 次数用尽后明确放弃的条数。
            public long pickupRetractResends, pickupRetractConfirmed, pickupRetractTimeouts;
        }
        private readonly PickupsLocalState pickupsLocalState = new PickupsLocalState();
        private readonly HashSet<int> pickupDefinitionsLogged = new HashSet<int>();
        private readonly HashSet<int> pickupSpawnFailuresLogged = new HashSet<int>();
        private int pickupSpawnCursor;
        private int pendingDropCursor;
        private long masteryTokensCounted;   // V-3b：个人 Master Round 记入 run 记录的次数
        private readonly Dictionary<int, PickupOutcome> pickupOutcomes = new Dictionary<int, PickupOutcome>();
        private readonly PickupOutcomeCapacityGateCore pickupOutcomeCapacityGate = new PickupOutcomeCapacityGateCore();
        // 重发循环原先每帧遍历全表；
        // 深局里拾取数直接变成每帧固定开销。改成游标轮转：每帧只扫一段（上限
        // `PickupOutcomeSweepPerTick`），下一个 `nextSend` 到点的条目最多晚
        // `count/上限` 帧 ≈ 数十毫秒被扫到，远小于 0.35 s 的重发间隔。
        private const int PickupOutcomeSweepPerTick = 64;
        private int pickupOutcomeCursor;
        private readonly List<NetPickup> scratchPickupSnapshot = new List<NetPickup>();
        // P1-2: pickup removals arrive in floods when a room is cleared (measured: 0x53
        // MsgPickupRemove was 537 of the RECV-SLOW samples, with one frame queueing several
        // and spiking 40-50ms).  The expensive part - the winner's native Pickup() and the
        // destroy - is therefore deferred out of the receive pump and replayed under a
        // per-frame budget in the main tick.  The outcome is registered synchronously, so the
        // decision (and the Ack) is unchanged, only when the native call runs.
        private readonly Queue<KeyValuePair<int, PickupOutcome>> deferredPickupOutcomes =
            new Queue<KeyValuePair<int, PickupOutcome>>();
        private readonly Queue<KeyValuePair<int, PickupOutcome>> pickupOutcomeRecovery =
            new Queue<KeyValuePair<int, PickupOutcome>>();
        private int pickupOutcomeScene;
        private bool pickupOutcomeRecoveryTurn = true;
        private const int DeferredPickupOutcomesPerFrame = 2;
        // P2-4 (H3): a won pickup whose settlement precondition is not met yet (not ready,
        // downed, settlement in flight) must be retried, not dropped.  Before this the
        // outcome stayed registered but nothing re-drove it, so the reward vanished.
        private long pickupOutcomeWaits;
        private readonly HashSet<int> completedPickupGrants = new HashSet<int>();
        private readonly HashSet<int> retiredPickupObjects = new HashSet<int>();
        private readonly PickupGrantAndIdentityCore pickupGrantAndIdentity = new PickupGrantAndIdentityCore();
        private int nextPickupNetId { get { return pickupGrantAndIdentity.NextPickupNetId; } }
        private int nextDropId { get { return pickupGrantAndIdentity.NextDropId; } }
        private bool spawningSharedPickup { get { return pickupsLocalState.spawn.Active; } }
        private bool applyingPickupGrant { get { return pickupGrantAndIdentity.IsApplyingGrant; } }
        private int directPrefabGrantDepth;
        private float pickupSnapshotTimer;
        private static long pickupDetachIndexed, pickupDetachFallbacks, pickupDetachRoomsScanned;
        private static long pickupDetachRoomsAvoided, pickupDetachNotRegistered, pickupDetachOutOfBounds;

        private string DescribePickupCounters()
        {
            return "unreg" + pickupsLocalState.pickupUnregisterIndexed + "/" + pickupsLocalState.pickupUnregisterFallbacks
                + ":" + pickupsLocalState.pickupUnregisterEntriesScanned + ":" + pickupsLocalState.pickupUnregisterEntriesAvoided
                + ":detach" + pickupDetachIndexed + "/" + pickupDetachFallbacks
                + ":" + pickupDetachRoomsScanned + ":" + pickupDetachRoomsAvoided
                // Why the indexed detach could not be used: the object's own room does not
                // hold the interactable, or its position is not a valid cell at all.  `idx`
                // is the registration index itself (entries/removals/live: verification
                // rooms/mismatches/budget left), so drift cannot hide.
                + "/nr" + pickupDetachNotRegistered + ":oob" + pickupDetachOutOfBounds
                // P1-2: pickup removals whose native Pickup()/destroy was moved out of the
                // receive pump, and the worst backlog the deferred queue reached.
                + ":pd" + pickupsLocalState.pickupOutcomesDeferred + ":pk" + pickupsLocalState.pickupOutcomeDeferPeak
                + ":pq" + deferredPickupOutcomes.Count + "/" + pickupOutcomeRecovery.Count
                + ":pw" + pickupOutcomeWaits
                // P2-5: personal-copy backfills for late-joining participants, and the
                // templates still tracked / dropped on floor change.
                + ":plb" + personalLootBackfilled + ":plt" + personalLootTemplates.Count
                + ":pld" + personalLootTemplateDrops;
        }

        private void InstallPickupHooks(Harmony harmony)
        {
            InstallSpiceHooks(harmony);
            InstallNpcJailKeyHooks(harmony);
            BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
            Type hooks = typeof(EtgMultiplayerPlugin);
            harmony.Patch(typeof(Gun).GetMethod("DropGun", all),
                postfix: new HarmonyMethod(hooks.GetMethod("GunDroppedPostfix")));
            harmony.Patch(typeof(Gun).GetMethod("HandleThrownGunGrounded", all),
                postfix: new HarmonyMethod(hooks.GetMethod("ThrownGunGroundedPostfix")));
            harmony.Patch(AccessTools.Method(typeof(SellCellController), "AttemptSellItem"),
                prefix: new HarmonyMethod(hooks.GetMethod("SellCellAttemptSellPrefix")));
            // The native throw only happens from ThrowGun (reached through CeaseAttack once the gun
            // has been prepped long enough).  Instrumenting the entry points is what separates
            // "the fixture never threw it" from "the throw was not observed" for the archived
            // thrown-gun failure.
            // Patched on the private ThrowGun itself, so both entries (ForceThrowGun and the
            // game's CeaseAttack branch) are counted once each.
            harmony.Patch(typeof(Gun).GetMethod("PrepGunForThrow", all),
                prefix: new HarmonyMethod(hooks.GetMethod("PrepGunForThrowPrefix")));
            harmony.Patch(typeof(Gun).GetMethod("ForceThrowGun", all),
                prefix: new HarmonyMethod(hooks.GetMethod("ForceThrowGunPrefix")));
            harmony.Patch(typeof(Gun).GetMethod("ThrowGun", all),
                prefix: new HarmonyMethod(hooks.GetMethod("ThrowGunPrefix")),
                postfix: new HarmonyMethod(hooks.GetMethod("ThrowGunPostfix")));
            harmony.Patch(typeof(Gun).GetMethod("CeaseAttack"),
                postfix: new HarmonyMethod(hooks.GetMethod("CeaseAttackPostfix")));
            foreach (string method in new string[] { "ForceDropGun", "DropPassiveItem", "DropActiveItem" })
                harmony.Patch(typeof(PlayerController).GetMethod(method, all),
                    prefix: new HarmonyMethod(hooks.GetMethod("EquipmentDropAllowedPrefix")));
            harmony.Patch(typeof(PlayerController).GetMethod("DropPassiveItem", all),
                postfix: new HarmonyMethod(hooks.GetMethod("EquipmentDroppedPostfix")));
            harmony.Patch(typeof(PlayerController).GetMethod("DropActiveItem", all),
                postfix: new HarmonyMethod(hooks.GetMethod("EquipmentDroppedPostfix")));
            harmony.Patch(AccessTools.Method(typeof(PlayerController), "DropPileOfSouls"),
                transpiler: new HarmonyMethod(hooks.GetMethod("GunSoulPileTranspiler")));
            int count = 0;
            // A base.Pickup prefix alone cannot stop subclass pickup effects.
            foreach (Type type in typeof(PickupObject).Assembly.GetTypes())
            {
                if (!typeof(Gun).IsAssignableFrom(type) && !typeof(PassiveItem).IsAssignableFrom(type)
                    && !typeof(PlayerItem).IsAssignableFrom(type) && !typeof(HealthPickup).IsAssignableFrom(type)
                    && !typeof(AmmoPickup).IsAssignableFrom(type) && !typeof(KeyBulletPickup).IsAssignableFrom(type)
                    && !typeof(CurrencyPickup).IsAssignableFrom(type)
                    && !typeof(NPCCellKeyItem).IsAssignableFrom(type)
                    && !typeof(RobotArmItem).IsAssignableFrom(type)
                    && !typeof(RobotArmBalloonsItem).IsAssignableFrom(type)
                    && !typeof(FragileGunItemPiece).IsAssignableFrom(type)
                    && !typeof(SimplePuzzleItem).IsAssignableFrom(type)) continue;
                MethodInfo pickup = type.GetMethod("Pickup", all | BindingFlags.DeclaredOnly,
                    null, new Type[] { typeof(PlayerController) }, null);
                if (pickup == null || pickup.IsAbstract) continue;
                harmony.Patch(pickup, prefix: new HarmonyMethod(hooks.GetMethod("EquipmentPickupPrefix")));
                count++;
            }
            harmony.Patch(typeof(PassiveItem).GetMethod("MidGameDeserialize", all),
                prefix: new HarmonyMethod(hooks.GetMethod("SharedPassiveDeserializePrefix")));
            MethodInfo givePrefab = AccessTools.Method(typeof(LootEngine), "GivePrefabToPlayer",
                new Type[] { typeof(GameObject), typeof(PlayerController) });
            if (givePrefab != null)
                harmony.Patch(givePrefab,
                    prefix: new HarmonyMethod(hooks.GetMethod("DirectPrefabGrantPrefix")),
                    finalizer: new HarmonyMethod(hooks.GetMethod("DirectPrefabGrantFinalizer")));
            MethodInfo tryGivePrefab = AccessTools.Method(typeof(LootEngine), "TryGivePrefabToPlayer",
                new Type[] { typeof(GameObject), typeof(PlayerController), typeof(bool) });
            if (tryGivePrefab != null)
                harmony.Patch(tryGivePrefab,
                    prefix: new HarmonyMethod(hooks.GetMethod("DirectPrefabGrantPrefix")),
                    finalizer: new HarmonyMethod(hooks.GetMethod("DirectPrefabGrantFinalizer")));
            InstallPickupAcquisitionHooks(harmony);
            InstallWorldLootHooks(harmony);
            // #239 plan v5 §4 A: one hook, owned by the coin attract file; no other pickup logic moves.
            InstallCoinAttractHook(harmony);
            harmony.Patch(AccessTools.DeclaredMethod(typeof(CurrencyPickup), "Update"),
                transpiler: new HarmonyMethod(hooks, "CoinRoomOccupancyTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(PlayerController), "AcquirePassiveItemPrefabDirectly"),
                transpiler: new HarmonyMethod(hooks, "StartingPassiveTranspiler"));
            LogBoth("Reliable shared-equipment hooks applied: " + count + " concrete pickup methods.");
        }

        private bool CanAdmitLocalPickupDrop()
        {
            if (!IsClient) return true;
            int reserved = pendingLocalDrops.Count + pendingHeartStorageDropSpawns.Count;
            if (pendingDrops.Count + reserved >= PickupDropJournalCapacity) return false;
            long operation = (long)nextDropId + reserved;
            foreach (int pending in pendingDrops.Keys)
                if (operation - pending >= DropReceiptWindowSize) return false;
            return operation > 0 && operation < int.MaxValue - 1;
        }


        private bool CanBeginLocalEquipmentDrop(PickupObject item, out string blockReason)
        {
            blockReason = null;
            if (!sessionStarted) return true;
            if (ArkController.IsResettingPlayers || droppingGunSoulIntoPile) return true;
            if (item == null) { blockReason = "null-item"; return false; }
            if (item is EmptyBottleItem && BottleOrderPending((EmptyBottleItem)item)) { blockReason = "bottle-pending"; return false; }
            if (localDowned) { blockReason = "local-downed"; return false; }
            if (settlementPending || settlementFinalized) { blockReason = "settlement"; return false; }
            if (CheckpointLocalBlocked) { blockReason = "checkpoint-blocked"; return false; }
            if (IsClient)
            {
                if (clientGameplayReadiness != ClientGameplayReadiness.Ready)
                {
                    blockReason = "readiness-" + clientGameplayReadiness;
                    return false;
                }
                if (!TransportReady || !HasManualPeer || link != LinkState.Connected || mySlot == 0)
                {
                    blockReason = "conn-not-ready";
                    return false;
                }
                if (ClientRecoveryBlocked)
                {
                    blockReason = "recovery-blocked";
                    return false;
                }
            }
            if (CapturePickupState(item) == null)
            {
                blockReason = "uncapturable-item";
                return false;
            }
            if (!CanAdmitLocalPickupDrop())
            {
                blockReason = "drop-capacity";
                return false;
            }
            return true;
        }

        private void LogDropBlockThrottled(string reason, PickupObject item)
        {
            float now = Time.unscaledTime;
            if (now < pickupsLocalState.dropBlockLogAt) return;
            pickupsLocalState.dropBlockLogAt = now + 1f;
            LogBoth("DROP-BLOCK reason=" + (reason ?? "unknown")
                + " item=" + (item != null ? item.name : "-")
                + " id=" + (item != null ? item.PickupObjectId : -1));
        }

        public static bool PrepGunForThrowPrefix(Gun __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null) return true;
            string blockReason;
            if (!plugin.CanBeginLocalEquipmentDrop(__instance, out blockReason))
            {
                plugin.LogDropBlockThrottled("prep-throw:" + blockReason, __instance);
                return false;
            }
            return true;
        }

        public static bool ForceThrowGunPrefix(Gun __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null) return true;
            string blockReason;
            if (!plugin.CanBeginLocalEquipmentDrop(__instance, out blockReason))
            {
                plugin.LogDropBlockThrottled("force-throw:" + blockReason, __instance);
                return false;
            }
            return true;
        }

        public static bool ThrowGunPrefix(Gun __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null) return true;
            string blockReason;
            if (!plugin.CanBeginLocalEquipmentDrop(__instance, out blockReason))
            {
                PlayerController owner = __instance.CurrentOwner as PlayerController;
                if (owner != null && owner.inventory != null && owner.inventory.AllGuns != null
                    && !owner.inventory.AllGuns.Contains(__instance))
                {
                    // CeaseAttack already removed the gun from inventory before calling ThrowGun();
                    // allow ThrowGun to proceed rather than permanently deleting the gun.
                    return true;
                }
                plugin.LogDropBlockThrottled("throw:" + blockReason, __instance);
                return false;
            }
            return true;
        }

        public static bool EquipmentDropAllowedPrefix(PickupObject __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __0 == null) return true;
            if (ArkController.IsResettingPlayers) return true;
            if (plugin.droppingGunSoulIntoPile) return true;
            if (plugin.recoveryActiveItems != null)
                foreach (PickupObject active in plugin.recoveryActiveItems)
                    if (ReferenceEquals(active, __0))
                        throw new System.IO.InvalidDataException("Restoring inventory would drop a saved active item.");
            if (__0 is Gun && ReadShareKey(false) && (plugin.shareKeyConsumed || plugin.PrivatePickupToShare() != null))
            {
                plugin.pickupShareInputLatch.ConsumePress();
                return false;
            }
            try
            {
                string blockReason;
                if (!plugin.CanBeginLocalEquipmentDrop(__0, out blockReason))
                {
                    plugin.LogDropBlockThrottled(blockReason, __0);
                    return false;
                }
                if (plugin.npcShopPurchasing == 0) plugin.PersistClientRecovery();
                return true;
            }
            catch (Exception e)
            {
                plugin.LogBoth("Equipment remains in inventory: " + e.Message);
                return false;
            }
        }

        public static void GunDroppedPostfix(Gun __instance, DebrisObject __result)
        {
            if (Instance != null) Instance.ObserveLocalDrop(__instance, __result);
        }

        public static void EquipmentDroppedPostfix(DebrisObject __result)
        {
            if (Instance != null && __result != null)
                Instance.ObserveLocalDrop(__result.GetComponentInChildren<PickupObject>(), __result);
        }

        public static bool SellCellAttemptSellPrefix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin == null || !plugin.sessionStarted || !plugin.IsClient;
        }

        public static void ThrowGunPostfix(Gun __instance)
        {
            if (Instance == null) return;
            Instance.throwGunCalls++;
            if (Instance.pickupsLocalState.throwGunLogCount < 4)
            {
                Instance.pickupsLocalState.throwGunLogCount++;
                Instance.LogBoth("native throw gun: " + (__instance != null ? __instance.name : "-")
                    + " id=" + (__instance != null ? __instance.PickupObjectId : -1));
            }
        }

        public static void CeaseAttackPostfix(Gun __instance)
        {
            if (Instance == null || __instance == null) return;
            Instance.pickupsLocalState.ceaseAttackCalls++;
        }

        public static void ThrownGunGroundedPostfix(Gun __instance, DebrisObject obj)
        {
            if (Instance != null)
            {
                Instance.thrownGroundedSeen++;
                if (Instance.pickupsLocalState.thrownGroundedLogCount < 4)
                {
                    Instance.pickupsLocalState.thrownGroundedLogCount++;
                    Instance.LogBoth("thrown gun grounded: " + (__instance != null ? __instance.name : "-")
                        + " debris=" + (obj != null) + " id=" + (__instance != null ? __instance.PickupObjectId : -1));
                }
                Instance.ObserveLocalDrop(__instance, obj);
            }
        }

        private void ObserveLocalDrop(PickupObject pickup, DebrisObject debris)
        {
            if (ArkController.IsResettingPlayers) return;
            if (RegisterNpcPersonalMimicDrop(pickup)) return;
            if (droppingGunSoulIntoPile) return;
            // Every rejection names its gate once: an archived "the thrown gun vanished" failure
            // could not be attributed because this path returned silently.
            string gate = null;
            if (!sessionStarted) gate = "no-session";
            else if (spawningSharedPickup) gate = "spawning";
            else if (pickup == null) gate = "null-pickup";
            else if (debris == null) gate = "null-debris";
            else if (IsOwnedOrNonGroundPickup(pickup)) gate = "owned-or-non-ground";
            if (gate == null)
            {
                GameManager gm = GameManager.Instance;
                if (gm == null) gate = "no-game";
                else if (gm.IsFoyer) gate = "foyer";
                else if (gm.IsLoadingLevel) gate = "loading";
                else if (EquipmentKind(pickup) == 0) gate = "not-equipment";
                else if (IsClient && clientGameplayReadiness != ClientGameplayReadiness.Ready) gate = "client-not-ready";
                else if (IsClient && (!TransportReady || !HasManualPeer || link != LinkState.Connected || mySlot == 0)) gate = "conn-not-ready";
                else if (IsClient && pendingStartSeen) gate = "client-start-pending";
                else if (IsClient && followLoadTimer >= 0f) gate = "client-follow-load";
                else if (IsClient && clientLoadingFloor != null) gate = "client-floor-loading";
            }
            if (gate == null)
            {
                int known = pickup.GetInstanceID();
                if (pendingLocalDrops.ContainsKey(known) || netPickupsByObject.ContainsKey(known))
                    gate = "already-tracked";
                else if (!CanAdmitLocalPickupDrop()) gate = "recovery-capacity";
            }
            if (gate != null)
            {
                pickupsLocalState.dropRejectedByGateTotal++;
                if (pickupsLocalState.dropGateLogCount < 8)
                {
                    pickupsLocalState.dropGateLogCount++;
                    LogBoth("local drop rejected: " + gate + " pickup="
                        + (pickup != null ? pickup.name : "-") + " debris=" + (debris != null));
                }
                return;
            }
            int instanceId = pickup.GetInstanceID();
            LocalDrop drop = new LocalDrop();
            drop.pickup = pickup;
            drop.debris = debris;
            drop.epoch = sessionEpoch;
            drop.floor = IsClient ? myFloor : hostFloorCounter;
            HeartStorageDropOrigin heartOrigin;
            if (heartStorageDropSources.TryGetValue(instanceId, out heartOrigin))
            {
                heartStorageDropSources.Remove(instanceId);
                drop.heartStorageTransaction = heartOrigin.transaction;
                drop.epoch = heartOrigin.epoch;
                drop.floor = heartOrigin.floor;
            }
            pendingLocalDrops[instanceId] = drop;
            if (!IsClient && drop.heartStorageTransaction == 0 && !IsOrdinarySharedKey(pickup) && !WasPlayerEquipment(pickup))
            {
                pickup.IgnoredByRat = true;
                pickup.ClearIgnoredByRatFlagOnPickup = true;
            }
            TraceNpcRewardOrigin(pickup, "drop-observed", debris);
            localDropsObserved++;
            if (pickupsLocalState.localDropLogCount < 6)
            {
                pickupsLocalState.localDropLogCount++;
                LogBoth("local drop observed: " + pickup.name + " id=" + pickup.PickupObjectId
                    + " kind=" + EquipmentKind(pickup) + " static=" + debris.Static
                    + " triggered=" + debris.HasBeenTriggered + " gun=" + (pickup is Gun));
            }
            if (debris.Static && debris.HasBeenTriggered) GroundedLocalDrop(instanceId, drop);
            else debris.OnGrounded += delegate { GroundedLocalDrop(instanceId, drop); };
        }

        // Superseded by ObserveWorldCoin (C batch): every CurrencyPickup now
        // becomes a host-authoritative world coin, and equipment/consumable
        // drops take the GroundedLocalDrop path.  Kept as a guard so an
        // accidental external call can never rebuild the F4 escrow poison: a
        // plain currency pickup must not enter the equipment escrow (kind=4
        // with the owned bit unset) because the recovery journal rejects it
        // and one bad entry blocked every later client save.
        public void ObserveCurrencyNow(PickupObject pickup)
        {
            CurrencyPickup coin = pickup as CurrencyPickup;
            if (coin != null) ObserveWorldCoin(coin);
        }

        private void GroundedLocalDrop(int instanceId, LocalDrop drop)
        {
            if (!pendingLocalDrops.Remove(instanceId) || drop.pickup == null || drop.debris == null
                || !sessionStarted || drop.epoch != sessionEpoch
                || drop.floor != (IsClient ? myFloor : hostFloorCounter)) return;
            // Like the client's passive and active rewards, the original gun belongs to
            // the opener. Removing the pending entry above releases native interaction.
            if (IsClient && drop.puzzleBoxReward)
            {
                LogBoth("PuzzleBox reward grounded instance=" + instanceId + " floor=" + drop.floor);
                return;
            }
            try
            {
                bool npcReward = false;
                HandleNpcRewardGrounded(drop.pickup, drop.debris, ref npcReward);
                if (npcReward) return;
                PickupState state = CapturePickupState(drop.pickup);
                if (state == null) return;
                localDropsGrounded++;
                TraceNpcRewardOrigin(drop.pickup, "grounded", drop.debris);
                FlushNpcRewardReceipt(drop.pickup);
                if (!IsClient)
                {
                    if ((state.flags & 1) == 0 && drop.heartStorageTransaction == 0)
                        RegisterPersonalWorldLoot(drop.pickup, state,
                            !drop.puzzleBoxReward && IsPersonalBossDrop(drop.pickup, state));
                    else RegisterOwnedHostPickup(state.pickupId, drop.pickup,
                        IsOrdinarySharedKey(drop.pickup) ? Guid.Empty : participantId);
                    return;
                }
                if ((state.flags & 1) == 0 && drop.heartStorageTransaction == 0)
                {
                    DestroyGroundPickup(drop.pickup, "drop-escrow");
                    return;
                }
                if (!CanAdmitLocalPickupDrop()) return;
                int id = nextDropId;
                if (id <= 0) throw new InvalidOperationException("Drop sequence exhausted.");
                if (drop.heartStorageTransaction != 0)
                {
                    state.extra.Add(HeartStorageDropSource);
                    state.extra.Add(unchecked((int)drop.heartStorageTransaction));
                }
                PendingDrop pending = new PendingDrop();
                pending.state = state;
                pending.escrow = drop;
                byte[] request = BuildPickupMessage(MsgPickupDrop, id, state,
                    drop.pickup.transform.position, participantId, mySlot);
                if (request == null) return;
                pickupGrantAndIdentity.CommitPreparedDrop();
                PickupWireBytes.Write(request, 5, (ushort)drop.floor);
                pending.packet = WrapRunPacket(request);
                pendingDrops[id] = pending;
                SendPendingDrop(pending);
            }
            catch (Exception e) { LogBoth("Grounded equipment could not be shared: " + e); }
        }

        private void SendPendingDrop(PendingDrop drop)
        {
            drop.sentAt = Time.unscaledTime;
            if (!drop.durable)
            {
                if (!IsHeartStorageDrop(drop.state) && !PersistClientRecovery())
                {
                    if (drop.escrow.pickup != null && !drop.escrow.pickup.IgnoredByRat)
                    {
                        drop.escrow.pickup.IgnoredByRat = true;
                        drop.escrow.pickup.ClearIgnoredByRatFlagOnPickup = true;
                    }
                    return;
                }
                drop.durable = true;
                if (drop.escrow.debris != null)
                {
                    DetachPickupInteraction(drop.escrow.pickup);
                    drop.escrow.debris.gameObject.SetActive(false);
                }
            }
            // 0x56 回显请求 binding；重连后的 escrow 换用新连接，保留原 floor、operation 和 txn。
            if (drop.packet[4] == WireProtocol.MsgWorldEnvelope)
            {
                if (localOriginBinding == 0 || mySlot == 0) return;
                IdentityWireBits.Write(drop.packet, WireProtocol.OffsetOriginBinding, localOriginBinding);
            }
            SendTo(drop.packet, manualPeer);
        }

        private void RegisterOwnedHostPickup(int pickupObjectId, PickupObject pickup, Guid owner,
            RainbowLootGroup rainbowGroup = null)
        {
            if (pickup == null || netPickupsByObject.ContainsKey(pickup.GetInstanceID())
                || !HasHostPickupCapacity()) return;
            PickupState state = CapturePickupState(pickup);
            if (state == null) return;
            NetPickup entry = new NetPickup();
            entry.netId = pickupGrantAndIdentity.TakePickupNetId();
            if (entry.netId <= 0) throw new InvalidOperationException("Pickup identity exhausted.");
            entry.pickupObjectId = pickupObjectId;
            entry.pickup = pickup;
            entry.debris = pickup.GetComponentInParent<DebrisObject>();
            entry.state = state;
            entry.owner = owner;
            entry.rainbowGroup = rainbowGroup;
            entry.position = pickup.transform.position;
            TrackPickup(entry);
            PublishPickupDefinition(entry);
            LogBoth("Ground pickup " + entry.netId + " owner=" + owner + " id=" + pickupObjectId + " ammo=" + state.ammo
                + " at " + entry.position);
        }

        private void TrackPickup(NetPickup entry)
        {
            if (!IsClient && entry.state.bottleSource != 0)
            {
                long next = sharedKeyTransactionIds.Allocate();
                if (next == entry.state.bottleTx) next = sharedKeyTransactionIds.Allocate();
                if (sharedKeysLocalState.sharedKeyBottleBook.Drop(entry.state.bottleSource, entry.state.bottleTx, entry.owner, next))
                    entry.state.bottleTx = next;
                else entry.state.bottleSource = entry.state.bottleTx = 0;
                if (entry.pickup is EmptyBottleItem) sharedKeysLocalState.sharedKeyBottles.Remove((EmptyBottleItem)entry.pickup);
            }
            netPickupsById[entry.netId] = entry;
            MarkFloorLootSummaryDirty();
            // R6-P13: write the reverse direction once, on the entry itself.
            entry.groundObjectId = entry.pickup.GetInstanceID();
            netPickupsByObject[entry.groundObjectId] = entry;
            retiredPickupObjects.Remove(entry.groundObjectId);
            if (!ShouldAllowHostRatTheft(entry))
            {
                entry.pickup.IgnoredByRat = true;
                entry.pickup.ClearIgnoredByRatFlagOnPickup = true;
            }
            if (entry.owner != Guid.Empty && entry.owner != participantId)
            {
                AlignSharedPickup(entry);
                // Remote-owned hidden copies disable DebrisObject below, so OnGrounded will never fire.
                // Clear pendingGroundAlignment now so HostDriveHiddenDropRatTheft does not skip them forever.
                entry.pendingGroundAlignment = false;
                DetachPickupInteraction(entry.pickup);
                if (entry.debris != null)
                {
                    // DebrisObject inherits ClusteredTimeInvariantMonoBehaviour and keeps ticking
                    // via StaticReferenceManager.AllClusteredTimeInvariantBehaviours even when
                    // SetActive(false) prevents Start() from setting m_isPickupObject = true.
                    // Disabling the component and guarding absorption/pits stops water or wall
                    // cells (e.g. Gorgun/Floor 2-3 boss rooms) from destroying hidden client copies.
                    entry.debris.PreventAbsorption = true;
                    entry.debris.PreventFallingInPits = true;
                    entry.debris.ForceUpdateIfDisabled = false;
                    entry.debris.enabled = false;
                }
                (entry.debris != null ? entry.debris.gameObject : entry.pickup.gameObject).SetActive(false);
            }
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]
        private struct PickupWireBytes
        {
            [System.Runtime.InteropServices.FieldOffset(0)] private int number;
            [System.Runtime.InteropServices.FieldOffset(0)] private float coordinate;
            [System.Runtime.InteropServices.FieldOffset(0)] private ushort small;
            [System.Runtime.InteropServices.FieldOffset(0)] private byte b0;
            [System.Runtime.InteropServices.FieldOffset(1)] private byte b1;
            [System.Runtime.InteropServices.FieldOffset(2)] private byte b2;
            [System.Runtime.InteropServices.FieldOffset(3)] private byte b3;

            private void CopyTo(byte[] packet, int offset, int size)
            {
                if (packet == null) throw new ArgumentNullException("packet");
                if (offset < 0) throw new ArgumentOutOfRangeException("offset");
                if (offset > packet.Length - size) throw new ArgumentException("Packet too short");
                packet[offset] = b0;
                packet[offset + 1] = b1;
                if (size == 4)
                {
                    packet[offset + 2] = b2;
                    packet[offset + 3] = b3;
                }
            }

            public static void Write(byte[] packet, int offset, int value)
            {
                PickupWireBytes bytes = new PickupWireBytes();
                bytes.number = value;
                bytes.CopyTo(packet, offset, 4);
            }

            public static void Write(byte[] packet, int offset, float value)
            {
                PickupWireBytes bytes = new PickupWireBytes();
                bytes.coordinate = value;
                bytes.CopyTo(packet, offset, 4);
            }

            public static void Write(byte[] packet, int offset, ushort value)
            {
                PickupWireBytes bytes = new PickupWireBytes();
                bytes.small = value;
                bytes.CopyTo(packet, offset, 2);
            }
        }

        private static byte[] BuildPickupMessage(byte type, int id, PickupState state, Vector2 position,
            Guid winner, byte slot)
        {
            if (Instance == null || Instance.pickupWireMap == null) return null;
            byte[] encoded = EncodePickupStateCore(state, Instance.pickupWireMap);
            if (encoded == null) return null;
            bool external = (encoded[3] & CompatPickupWireMap.GroundExternalIdFlag) != 0;
            int length = encoded.Length + (external ? sizeof(ulong) : 0);
            if (length > MaxPickupStateBytes) return null;
            byte[] packet = new byte[PickupHeaderSize + length];
            PickupWireBytes.Write(packet, 0, unchecked((int)Magic));
            packet[4] = type;
            packet[7] = ProtocolRevision;
            PickupWireBytes.Write(packet, 8, id);
            PickupWireBytes.Write(packet, 12, position.x);
            PickupWireBytes.Write(packet, 16, position.y);
            PickupWireBytes.Write(packet, 20, (ushort)length);
            packet[22] = slot;
            Array.Copy(winner.ToByteArray(), 0, packet, 24, 16);
            Array.Copy(encoded, 0, packet, PickupHeaderSize, encoded.Length);
            if (external)
            {
                // A saved wire datagram outlives the handshake. A different stable
                // key set can assign the same number to a different pickup.
                ulong stamp = Instance.pickupWireMap.CatalogStamp;
                for (int i = 0; i < sizeof(ulong); i++)
                    packet[PickupHeaderSize + encoded.Length + i] = (byte)(stamp >> (8 * i));
            }
            return packet;
        }

        private static bool IsCompletePickupStatePacket(byte[] packet)
        {
            return packet.Length >= PickupSpawnLength && packet[7] == ProtocolRevision
                && (packet[4] == MsgPickupSpawn || packet[23] == 0
                    || (packet[4] == MsgPickupRemove && packet[22] == 255 && packet[23] == 1))
                && BitConverter.ToUInt16(packet, 20) <= MaxPickupStateBytes
                && packet.Length == PickupHeaderSize + BitConverter.ToUInt16(packet, 20);
        }

        private static PickupState ReadPickupMessage(byte[] packet, out int id, out Vector2 position)
        {
            id = BitConverter.ToInt32(packet, 8);
            position = new Vector2(BitConverter.ToSingle(packet, 12), BitConverter.ToSingle(packet, 16));
            if (id <= 0 || !IsFinite(position.x) || !IsFinite(position.y)
                || (packet[4] != MsgPickupSpawn && packet[23] != 0
                    && !(packet[4] == MsgPickupRemove && packet[22] == 255 && packet[23] == 1))) return null;
            if (Instance == null || Instance.pickupWireMap == null) return null;
            int length = BitConverter.ToUInt16(packet, 20);
            if (length < PickupStateMinimum || length > MaxPickupStateBytes || length > packet.Length - PickupHeaderSize) return null;
            if ((packet[PickupHeaderSize + 3] & CompatPickupWireMap.GroundExternalIdFlag) != 0)
            {
                length -= sizeof(ulong);
                if (length < PickupStateMinimum || BitConverter.ToUInt64(packet, PickupHeaderSize + length)
                    != Instance.pickupWireMap.CatalogStamp) return null;
            }
            return DecodePickupStateCore(packet, PickupHeaderSize, length, Instance.pickupWireMap);
        }

        private static byte[] BuildPickupControl(byte type, int id)
        {
            byte[] packet = BuildPacket(type, 0, Vector3.zero);
            PickupWireBytes.Write(packet, 8, id);
            return packet;
        }

        public static void DirectPrefabGrantPrefix(out bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            __state = plugin != null;
            if (__state) plugin.directPrefabGrantDepth++;
        }

        public static Exception DirectPrefabGrantFinalizer(Exception __exception, bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__state && plugin != null && plugin.directPrefabGrantDepth > 0)
                plugin.directPrefabGrantDepth--;
            return __exception;
        }

        private PickupObject paradoxStartingPassive;

        private static IEnumerable<CodeInstruction> StartingPassiveTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            return Transpilers.MethodReplacer(instructions,
                AccessTools.Method(typeof(PickupObject), "Pickup", new Type[] { typeof(PlayerController) }),
                AccessTools.Method(typeof(EtgMultiplayerPlugin), "PickupStartingPassive"));
        }

        // 原版在前厅只抽取被动，首层先标记已发再调用 Pickup。只让这件新副本通过，
        // 避免收包短暂停顿吞掉唯一一次发放。续局和重连仍由保存的库存决定。
        private static void PickupStartingPassive(PickupObject item, PlayerController player)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || player.characterIdentity != PlayableCharacters.Eevee
                || player != GameManager.Instance.PrimaryPlayer || !player.startingPassiveItemIds.Contains(item.PickupObjectId)
                || plugin.clientRecoveryRequired || plugin.gunSoulWorldRecovering || plugin.CheckpointLocalBlocked)
            {
                item.Pickup(player);
                return;
            }
            PickupObject previous = plugin.paradoxStartingPassive;
            plugin.paradoxStartingPassive = item;
            try { item.Pickup(player); }
            finally { plugin.paradoxStartingPassive = previous; }
        }

        public static bool EquipmentPickupPrefix(PickupObject __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            if (ArkController.IsResettingPlayers) return true;
            if (ReferenceEquals(__instance, plugin.paradoxStartingPassive) && __instance != null) return true;
            try
            {
                if (plugin.applyingPickupGrant)
                {
                    bool admitted = true;
                    plugin.AuthorizeNpcNestedPickup(__instance, __0, ref admitted);
                    return admitted;
                }
                return plugin.RecordNpcPickupDecision(__instance, plugin.FilterEquipmentPickup(__instance, __0));
            }
            catch (Exception e)
            {
                plugin.LogBoth("Pickup arbitration failed closed: " + e);
                return plugin.RecordNpcPickupDecision(__instance, false);
            }
        }

        private float pickupStateBlockLogAt;

        private void LogPickupStateBlockThrottled(PickupObject pickup)
        {
            float now = Time.unscaledTime;
            if (now < pickupStateBlockLogAt) return;
            pickupStateBlockLogAt = now + 1f;
            LogBoth("PICKUP-BLOCK reason=unmapped-or-uncapturable id=" + pickup.PickupObjectId);
        }

        private void ReclaimUnsentDrop(int operation, PendingDrop drop, PlayerController player)
        {
            if (drop.durable || player != GameManager.Instance.PrimaryPlayer) return;
            CompleteClientRecoveryWrite(true);
            if (clientRecoveryReloadRequired) return;
            if (availableClientJournal != null && availableClientJournal.epoch == sessionEpoch)
                foreach (RecoveryDrop saved in availableClientJournal.drops)
                    if (saved.operation == operation) return;
            if (!TryAcquireSharedPickup(drop.state, drop.escrow.pickup, player)) return;
            pickupAcquisitions.Remove(drop.state);
            pendingDrops.Remove(operation);
            MarkClientRecoveryDirty();
            if (clientRecoveryPath != null && failedClientRecoveryWrites.ContainsKey(clientRecoveryPath))
            {
                failedClientRecoveryWrites[clientRecoveryPath] = null;
                PersistClientRecovery();
            }
        }

        private bool FilterEquipmentPickup(PickupObject pickup, PlayerController player)
        {
            if (pickup == null || pickup.IsBeingSold || ClientRecoveryBlocked || CheckpointLocalBlocked)
            {
                // Native coin collisions latch before Pickup; this prefix can skip the coin prefix.
                CurrencyPickup coin = pickup as CurrencyPickup;
                if (coin != null) ResetCoinPickupLatch(coin);
                KeyBulletPickup key = pickup as KeyBulletPickup;
                if (key != null && KeyPickedUpField != null && (key.IsRatKey
                    || (IsOrdinarySharedKey(key) && NpcPersonalSource(key) != null))) KeyPickedUpField.SetValue(key, false);
                return false;
            }
            NpcPersonalRewardSource personalSource = NpcPersonalSource(pickup);
            if (personalSource != null && personalSource.owner == Guid.Empty)
            {
                bool allowed = personalSource.player == player && CanUseLocalNpc(player);
                if (!IsOrdinarySharedKey(pickup) || !SharedKeysActive) return allowed;
                // OnPreCollision latched before Pickup. Leave the key available until committed.
                if (retiredPickupObjects.Contains(pickup.GetInstanceID())) return false;
                if (KeyPickedUpField != null) KeyPickedUpField.SetValue(pickup, false);
                if (allowed) ClaimNpcPersonalKey((KeyBulletPickup)pickup, personalSource);
                return false;
            }
            bool npcBlocked = false;
            NpcRewardPickupGate(pickup, ref npcBlocked);
            if (npcBlocked) return false;
            bool npcHandled = false;
            FilterAuthorizedNpcPickup(pickup, player, ref npcHandled);
            if (npcHandled) return false;
            if (pickup is CurrencyPickup) return true;
            NPCCellKeyItem jailKey = pickup as NPCCellKeyItem;
            if (jailKey != null && jailKey.IsBeingDestroyed) return false;
            int instanceId = pickup.GetInstanceID();
            if (pendingLocalDrops.ContainsKey(instanceId) || retiredPickupObjects.Contains(instanceId)) return false;
            foreach (KeyValuePair<int, PendingDrop> pair in pendingDrops)
                if (pair.Value.escrow.pickup == pickup)
                {
                    ReclaimUnsentDrop(pair.Key, pair.Value, player);
                    return false;
                }
            NetPickup entry;
            if (!netPickupsByObject.TryGetValue(instanceId, out entry))
            {
                if (!IsClient && IsPendingPersonalLoot(pickup)) return false;
                if (directPrefabGrantDepth > 0 && !(pickup is NPCCellKeyItem)) return true;
                RoomHandler pickupRoom = GameManager.HasInstance && GameManager.Instance.Dungeon != null
                    && GameManager.Instance.Dungeon.data != null
                    ? pickup.transform.position.GetAbsoluteRoom() : null;
                bool inOpenedSecret = IsOpenedSecretRoom(pickupRoom);
                bool ordinary = IsOrdinarySharedKey(pickup);
                if (!(pickup is NPCCellKeyItem) && !inOpenedSecret && !ordinary) return true;
                if (IsClient) return false;
                // OnPreCollision sets the native picked-up latch BEFORE Pickup.
                // A contact earlier than the ground registrar must still enter
                // arbitration, not be mistaken for an already consumed drop.
                if (ordinary && KeyPickedUpField != null) KeyPickedUpField.SetValue(pickup, false);
                PickupState state = CapturePickupState(pickup);
                if (state == null)
                {
                    LogPickupStateBlockThrottled(pickup);
                    return false;
                }
                RegisterPersonalWorldLoot(pickup, state, false);
                if (!netPickupsByObject.TryGetValue(instanceId, out entry)) return false;
            }
            if (entry.owner != Guid.Empty && entry.owner != participantId) return false;
            if (player == null || player != GameManager.Instance.PrimaryPlayer || player.healthHaver.IsDead
                || localDowned || settlementPending || settlementFinalized
                || player.IsGhost || entry.claimed) return false;
            if (entry.state.kind == 4 && !CanCollectWorldConsumable(pickup, player)) return false;
            if (!IsClient)
            {
                if (IsOrdinarySharedKey(pickup) || TryAcquireSharedPickup(entry.state, pickup, player))
                    CommitHostPickup(entry, 0);
                return false;
            }
            if (!entry.pendingClaim && mySlot > 0)
            {
                entry.pendingClaim = true;
                RememberSharedKeyChimeClaim(entry, player);
                SendPickupClaim(entry);
            }
            return false;
        }

        partial void FilterAuthorizedNpcPickup(PickupObject pickup, PlayerController player, ref bool handled);
        partial void AuthorizeNpcNestedPickup(PickupObject pickup, PlayerController player, ref bool admitted);

        private void ClaimNpcPersonalKey(KeyBulletPickup key, NpcPersonalRewardSource source)
        {
            if (!IsClient)
            {
                if (CreditSharedKeyPickup(pickupGrantAndIdentity.TakePickupNetId(), key))
                    CompleteNpcPersonalKey(key);
                return;
            }
            if (clientGameplayReadiness != ClientGameplayReadiness.Ready || mySlot == 0 || !HasManualPeer) return;
            if (source.keyOperation != 0)
                foreach (OwnerRoomClearDrop pending in pendingRoomClearDrops)
                    if (pending.operation == source.keyOperation)
                    {
                        pending.personalKey = key;
                        return;
                    }
            Vector2 position = key.transform.position;
            RoomHandler room = position.GetAbsoluteRoom();
            PickupState request = CapturePickupState(key);
            if (request == null || room == null) return;
            if (source.keyOperation == 0)
            {
                if (!CanAdmitLocalPickupDrop()) return;
                source.keyOperation = nextDropId;
                pickupGrantAndIdentity.CommitPreparedDrop();
            }
            if (!PersistClientRecovery()) return;
            request.extra.Add(NpcPersonalKeyDrop);
            request.extra.Add(NetworkRoomKey(room.area.basePosition));
            QueueOwnerLootDrop(request, position, personalKey: key, keyOperation: source.keyOperation);
        }

        private void CompleteNpcPersonalKey(PickupObject key)
        {
            if (KeyPickedUpField != null) KeyPickedUpField.SetValue(key, true);
            NoteSharedKeyCollected();
            DestroyGroundPickup(key, "shared-key");
            PlaySharedGroundKeyPickupChime();
            if (IsClient) MarkClientRecoveryDirty();
        }

        private void SendPickupClaim(NetPickup entry)
        {
            if (!entry.claimLogged)
            {
                entry.claimLogged = true;
                LogBoth("PICKUP-CLAIM net=" + entry.netId + " item=" + entry.pickupObjectId + " floor=" + myFloor);
                TracePedestalClaim(IsClient ? mySlot : 0, entry, "request");
            }
            entry.claimSentAt = Time.unscaledTime;
            byte[] packet = BuildPickupControl(MsgPickupClaim, entry.netId);
            if (entry.pickup is NPCCellKeyItem)
            {
                Vector2 position = entry.pickup.transform.position;
                PickupWireBytes.Write(packet, 12, position.x);
                PickupWireBytes.Write(packet, 16, position.y);
            }
            SendWorldPacket(packet, manualPeer);
        }

        private bool RetireBottlePickup(Peer connection, int id, SharedKeyPacket packet)
        {
            int slot = connection.assignedSlot;
            NetPickup entry;
            PlayerVitals vitals;
            Vector2 position;
            if (!netPickupsById.TryGetValue(id, out entry) || entry.claimed || entry.pedestalVariant != 0
                || entry.pickup == null || entry.pickup.IsBeingSold || settlementPending || settlementFinalized
                || (entry.owner != Guid.Empty && entry.owner != connection.participantId)
                || !TryCoopPosition(slot, out position)
                || !((position - (Vector2)entry.pickup.transform.position).sqrMagnitude < 25f)
                || !PickupObjectDatabase.HasInstance || !playerVitals.TryGetValue(slot, out vitals)
                || (vitals.flags & 1) != 0 || Time.unscaledTime - vitals.lastPacket > 3f
                || string.IsNullOrEmpty(vitals.equipText)) return false;
            if (packet.Reason == SharedKeyReason.Pickup)
            {
                EmptyBottleItem.EmptyBottleContents contents = GroundBottleContents(entry.pickup);
                if (contents == EmptyBottleItem.EmptyBottleContents.NONE || contents == EmptyBottleItem.EmptyBottleContents.KEY
                    || packet.Flags != (ushort)contents) return false;
            }
            else if (!IsOrdinarySharedKey(entry.pickup)) return false;
            foreach (string part in vitals.equipText.Split(','))
            {
                int itemId;
                if (!int.TryParse(part, out itemId) || itemId <= 0
                    || !(PickupObjectDatabase.GetById(itemId) is EmptyBottleItem)) continue;
                CommitHostPickup(entry, byte.MaxValue);
                return entry.claimed;
            }
            return false;
        }

        private bool ClaimIsInReach(int slot, NetPickup entry)
        {
            if (entry.pedestalVariant != 0) return PedestalClaimInReach(slot, entry);
            Peer remote;
            PlayerVitals vitals;
            if (entry.pickup == null || entry.pickup.IsBeingSold
                || !remotePlayers.TryGetValue(slot, out remote) || !remote.hasPos
                || remote.floor != hostFloorCounter || Time.unscaledTime - remote.lastPacketTime > 1.5f)
                return false;
            Vector2 offset = Vector2.zero;
            if (playerVitals.TryGetValue(slot, out vitals))
            {
                if ((vitals.flags & 1) != 0) return false;
                offset = vitals.hitboxOffset;
            }
            if (((Vector2)remote.netPos + offset - (Vector2)entry.pickup.transform.position).sqrMagnitude <= 9f)
                return true;
            KeyBulletPickup ratKey = entry.pickup as KeyBulletPickup;
            bool crossRoomRatKey = ratKey != null && ratKey.IsRatKey
                && entry.owner != Guid.Empty && entry.owner == ParticipantForSlot(slot);
            if (!(entry.pickup is NPCCellKeyItem) && !crossRoomRatKey) return false;
            RoomHandler keyRoom = entry.pickup.transform.position.GetAbsoluteRoom();
            RoomHandler remoteRoom = remote.netPos.GetAbsoluteRoom();
            return keyRoom != null && remoteRoom != null && keyRoom != remoteRoom;
        }

        private void HandlePickupClaim(byte[] packet, PeerHandle source)
        {
            Peer connection;
            if (!hosting || IsClient || !peers.TryGetValue(source, out connection) || connection.assignedSlot <= 0)
                return;
            int id = BitConverter.ToInt32(packet, 8);
            PickupOutcome previous;
            if (pickupOutcomes.TryGetValue(id, out previous))
            {
                SendPickupOutcomePacket(previous.packet, connection);
                return;
            }
            NetPickup entry;
            if (!netPickupsById.TryGetValue(id, out entry) || entry.claimed) return;
            if (entry.pickup is NPCCellKeyItem && entry.owner == connection.participantId)
            {
                Vector2 position = new Vector2(BitConverter.ToSingle(packet, 12), BitConverter.ToSingle(packet, 16));
                if (!IsFinite(position.x) || !IsFinite(position.y)) return;
                entry.position = position;
                AlignSharedPickup(entry);
            }
            if ((entry.owner != Guid.Empty && entry.owner != connection.participantId)
                || !ClaimIsInReach(connection.assignedSlot, entry))
            {
                if (!entry.rejectLogged)
                {
                    entry.rejectLogged = true;
                    LogBoth("PICKUP-REJECT net=" + id + " item=" + entry.pickupObjectId
                        + " slot=" + connection.assignedSlot + " reason="
                        + (entry.owner != Guid.Empty && entry.owner != connection.participantId ? "owner" : "reach-or-stale"));
                    TracePedestalClaim(connection.assignedSlot, entry, "reject");
                }
                SendWorldPacket(BuildPickupControl(MsgPickupReject, id), source);
                return;
            }
            if (entry.pedestalVariant != 0 && entry.state.pedestalMimic)
                entry.pedestal.DoMimicTransformation(entry.pedestal.contents);
            else CommitHostPickup(entry, (byte)connection.assignedSlot);
        }

        private void CommitHostPickup(NetPickup entry, byte slot)
        {
            if (entry.claimed || pickupOutcomes.ContainsKey(entry.netId)) return;
            PickupOutcome outcome = new PickupOutcome();
            outcome.state = entry.state;
            outcome.slot = slot;
            outcome.winner = slot <= MaxPeers ? ParticipantForSlot(slot) : Guid.Empty;
            outcome.packet = BuildPickupMessage(MsgPickupRemove, entry.netId, entry.state,
                entry.position, outcome.winner, slot);
            if (outcome.packet == null) return;
            // Slot 255 retires an object (theft, destruction, carryover), not a winning claim.
            KeyBulletPickup shared = slot <= MaxPeers ? OrdinarySharedKey(entry.state, entry.pickup) : null;
            if (shared != null && !CreditSharedKeyPickup(entry.netId, shared)) return;
            entry.claimed = true;
            if (shared != null && slot == 0) NoteSharedKeyCollected();
            NotifyHostPickupClaimedForRatTheft(entry, slot);
            RecordHostPickupOutcome(entry.netId, outcome);
            if (slot == 0) pickupAcquisitions.Remove(entry.state);
            if (slot != 0 && slot <= MaxPeers && entry.state.pickupId == 600) ApplySpreadAmmoTeammateShare();
            CommitNpcRewardPickup(entry.pickup);
            UnregisterPickup(entry, slot == 0 && shared == null);
            if (slot == 0 && shared != null) PlaySharedGroundKeyPickupChime();
            BroadcastPickupOutcome(outcome);
            if (slot <= MaxPeers) CommitRainbowChoice(entry);
            LogBoth("Pickup committed " + entry.netId + " winner=" + slot
                + " item=" + entry.pickupObjectId + " floor=" + hostFloorCounter);
        }

        private void CommitRainbowChoice(NetPickup choice)
        {
            RainbowLootGroup group = choice.rainbowGroup;
            if (group == null) return;
            choice.rainbowGroup = null;
            group.Select(this, choice.owner);
            if (choice.owner == participantId) group.ShowLocalNote();
        }

        internal void RetireRainbowAlternatives(RainbowLootGroup group, Guid owner)
        {
            List<NetPickup> remaining = new List<NetPickup>();
            foreach (NetPickup entry in netPickupsById.Values)
                if (entry.rainbowGroup == group && entry.owner == owner) remaining.Add(entry);
            foreach (NetPickup entry in remaining) CommitHostPickup(entry, 255);
        }

        private bool CommitDirectHostPickup(PickupObject prefab, byte slot, Vector2 position)
        {
            if (IsClient || prefab == null || slot == 0 || slot > MaxPeers) return false;
            Guid winner = ParticipantForSlot(slot);
            if (winner == Guid.Empty || !HasHostPickupCapacity()) return false;
            PickupState captured = CapturePickupState(prefab);
            if (captured == null) return false;
            PickupState state = captured.CopyForAcquisition();
            int netId = pickupGrantAndIdentity.TakePickupNetId();
            byte[] packet = BuildPickupMessage(MsgPickupRemove, netId, state, position, winner, slot);
            if (packet == null) return false;
            if (IsOrdinarySharedKey(prefab) && !CreditSharedKeyPickup(netId, (KeyBulletPickup)prefab)) return false;
            PickupOutcome outcome = new PickupOutcome();
            outcome.state = state;
            outcome.slot = slot;
            outcome.winner = winner;
            outcome.packet = packet;
            outcome.beneficiaries.Add(winner);
            RecordHostPickupOutcome(netId, outcome);
            RecordHostPickupCommittedBossRush(slot, state);
            BroadcastPickupOutcome(outcome);
            LogBoth("Pickup direct-granted " + netId + " winner=" + slot
                + " item=" + state.pickupId + " floor=" + hostFloorCounter);
            return true;
        }

        private void RecordHostPickupOutcome(int netId, PickupOutcome outcome)
        {
            if (participantId != Guid.Empty) outcome.beneficiaries.Add(participantId);
            foreach (Peer participant in participants.Values)
                if (participant.assignedSlot > 0 && participant.participantId != Guid.Empty)
                    outcome.beneficiaries.Add(participant.participantId);
            foreach (Peer peer in peers.Values)
                if (peer.assignedSlot > 0 && peer.lastRx < PeerTimeout && peer.participantId != Guid.Empty)
                    outcome.beneficiaries.Add(peer.participantId);
            pickupOutcomes[netId] = outcome;
            pickupOutcomeCapacityGate.InvalidateFailedReclaim();
        }

        private void BroadcastPickupOutcome(PickupOutcome outcome)
        {
            foreach (Peer peer in peers.Values)
                if (peer.assignedSlot > 0 && peer.lastRx < PeerTimeout) SendPickupOutcomePacket(outcome.packet, peer);
        }

        private bool HasHostPickupCapacity(int needed = 1, bool replacing = false)
        {
            if (IsClient) return true;
            if (needed < 1) needed = 1;
            if (!replacing && netPickupsById.Count >= PickupSpawnCapacity) return false;
            if (netPickupsById.Count + pickupOutcomes.Count + needed <= PickupOutstandingCapacity) return true;
            if (pickupOutcomeCapacityGate.IsBlocked) return false;
            while (netPickupsById.Count + pickupOutcomes.Count + needed > PickupOutstandingCapacity)
            {
                int reclaim = 0;
                foreach (KeyValuePair<int, PickupOutcome> pair in pickupOutcomes)
                {
                    bool settled = true;
                    foreach (Guid identity in pair.Value.beneficiaries)
                        if (identity != participantId && !pair.Value.acknowledged.Contains(identity))
                        {
                            settled = false;
                            break;
                        }
                    if (!settled) continue;
                    reclaim = pair.Key;
                    break;
                }
                if (reclaim == 0 || !pickupOutcomes.Remove(reclaim))
                {
                    pickupOutcomeCapacityGate.RememberFailedReclaim();
                    return false;
                }
            }
            return true;
        }

        private static void DetachPickupInteraction(PickupObject pickup)
        {
            IPlayerInteractable interactable = pickup as IPlayerInteractable;
            if (interactable == null) return;
            RoomHandler.unassignedInteractableObjects.Remove(interactable);
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return;
            // R6-P13: resolve the pickup's own room first (one position lookup) and only
            // walk the room table when that room really does not hold the interactable.
            // The legacy shape asked *every* room whether it had it - O(rooms) per detach,
            // and every one of those queries is itself a registry scan inside the room.
            // R6-P13b (an interactable-registration index) is not available on this build:
            // Harmony refuses both RoomHandler registration entry points with "IL Compile
            // Error" (recorded in build/next-round/r6-p13b-interactable-index-20260914/).
            // The detach therefore keeps the shape measured in P13a - the object's own room
            // first, then the legacy walk - and reports the walk's real cost.
            IntVector2 cell = ((Vector2)pickup.transform.position).ToIntVector2(VectorConversions.Floor);
            if (!gm.Dungeon.data.CheckInBoundsAndValid(cell)) pickupDetachOutOfBounds++;
            else
            {
                RoomHandler owner = gm.Dungeon.data.GetAbsoluteRoomFromPosition(cell);
                if (owner != null && owner.IsRegistered(interactable))
                {
                    owner.DeregisterInteractable(interactable);
                    pickupDetachIndexed++;
                    // Rooms the legacy walk would have asked (each question being a
                    // registry scan inside the room).  Measured, not assumed.
                    pickupDetachRoomsAvoided += gm.Dungeon.data.rooms.Count;
                    return;
                }
                pickupDetachNotRegistered++;
            }
            pickupDetachFallbacks++;
            foreach (RoomHandler room in gm.Dungeon.data.rooms)
            {
                pickupDetachRoomsScanned++;
                if (room.IsRegistered(interactable)) room.DeregisterInteractable(interactable);
            }
        }

        // Every destroy carries the reason it happened: "the thrown gun vanished" was an archived
        // failure that no counter could attribute, and a bare count cannot tell a claim's normal
        // teardown from the world object being destroyed by mistake.
        // Whether the local player's own game holds this object right now, i.e. the sync layer must
        // not destroy it: it is the current gun, it is in that player's inventory, or it sits under
        // that player's transform (the attach point the game parents a held gun to).
        private bool LocalGameReclaimed(PickupObject pickup)
        {
            if (pickup == null) return false;
            try
            {
                GameManager manager = GameManager.Instance;
                PlayerController player = manager != null ? manager.PrimaryPlayer : null;
                if (player == null) return false;
                Gun gun = pickup as Gun;
                if (gun != null)
                {
                    if (player.CurrentGun == gun) return true;
                    if (player.inventory != null && player.inventory.AllGuns != null
                        && player.inventory.AllGuns.Contains(gun)) return true;
                }
                Transform parent = pickup.transform.parent;
                return parent != null && parent.IsChildOf(player.transform);
            }
            catch (Exception) { return false; }
        }

        private void DestroyGroundPickup(PickupObject pickup)
        {
            DestroyGroundPickup(pickup, "unspecified");
        }

        private void DestroyGroundPickup(PickupObject pickup, string reason)
        {
            if (pickup != null)
                DestroyGroundPickup(pickup, reason, pickup.GetComponentInParent<DebrisObject>());
        }

        private void DestroyGroundPickup(PickupObject pickup, string reason, DebrisObject debris)
        {
            if (pickup == null || LocalGameReclaimed(pickup)) return;
            TraceNpcRewardOrigin(pickup, "destroy:" + reason);
            npcRewardOrigins.Remove(pickup);
            groundPickupsDestroyed++;
            int reasonIndex = GroundDestroyReasonIndex(reason);
            groundDestroyByReason[reasonIndex]++;
            if (groundDestroyLogCount < 6)
            {
                groundDestroyLogCount++;
                LogBoth("ground pickup destroyed (" + reason + "): " + pickup.name + " id="
                    + pickup.PickupObjectId + " kind=" + EquipmentKind(pickup));
            }
            retiredPickupObjects.Add(pickup.GetInstanceID());
            DetachPickupInteraction(pickup);
            // Escrow disables the shell. Check its current hierarchy even when inactive.
            GameObject shell = debris != null ? debris.gameObject : null;
            GameObject root = pickup.gameObject;
            if (shell != null && (root == shell || pickup.transform.IsChildOf(shell.transform)))
                root = shell;
            if (reason == "pending-cancel")
                LogBoth("drop ack: pickup=" + pickup.GetInstanceID()
                    + " escrowRoot=" + (shell != null ? shell.GetInstanceID() : 0)
                    + " destroyRoot=" + root.GetInstanceID());
            root.SetActive(false);
            UnityEngine.Object.Destroy(root);
        }

        private long localDropsObserved, localDropsGrounded;
        private long thrownGroundedSeen;
        private long throwGunCalls;
        private long dropAckKeptLocal;
        private const int GroundDestroyReasons = 8;
        private readonly long[] groundDestroyByReason = new long[GroundDestroyReasons];
        private long groundPickupsDestroyed, groundDestroyLogCount;
        private static readonly string[] GroundDestroyReasonNames = new string[GroundDestroyReasons]
        {
            "unspecified", "drop-escrow", "unregister-private", "claim-lost", "pending-cancel",
            "world-superseded", "session-teardown", "outcome-teardown"
        };

        private static int GroundDestroyReasonIndex(string reason)
        {
            for (int i = 0; i < GroundDestroyReasonNames.Length; i++)
                if (GroundDestroyReasonNames[i] == reason) return i;
            return 0;
        }

        private string DescribeGroundDestroys()
        {
            StringBuilder sb = new StringBuilder("destroyed=" + groundPickupsDestroyed + "/");
            for (int i = 0; i < GroundDestroyReasons; i++)
            {
                if (groundDestroyByReason[i] == 0) continue;
                sb.Append(GroundDestroyReasonNames[i]).Append(':').Append(groundDestroyByReason[i]).Append(',');
            }
            return sb.ToString();
        }

        private string DescribeThrowPath()
        {
            return "throw=native" + throwGunCalls + ":cease" + pickupsLocalState.ceaseAttackCalls + ":grounded" + thrownGroundedSeen
                + ":obs" + localDropsObserved + ":rej" + pickupsLocalState.dropRejectedByGateTotal + ":ground" + localDropsGrounded
                + ":kept" + dropAckKeptLocal + ":retract" + pickupsLocalState.dropRetractsSent + "/" + pickupsLocalState.pickupRetracted
                + "/rej" + pickupsLocalState.pickupRetractRejected + "/miss" + pickupsLocalState.pickupRetractMissing
                + "/resend" + pickupsLocalState.pickupRetractResends + ":ok" + pickupsLocalState.pickupRetractConfirmed + ":giveup" + pickupsLocalState.pickupRetractTimeouts
                + " " + DescribeGroundDestroys();
        }

        private void UnregisterPickup(NetPickup entry, bool keepGroundObject)
        {
            if (!IsClient && entry.state.bottleSource != 0)
                sharedKeysLocalState.sharedKeyBottleBook.Award(entry.state.bottleSource, pickupOutcomes[entry.netId].winner);
            if (entry.pedestalVariant != 0)
            {
                RetirePedestalView(entry);
                netPickupsById.Remove(entry.netId);
                return;
            }
            if (entry != null && GameManager.HasInstance && GameManager.Instance.Dungeon != null
                && entry.pickupObjectId == GameManager.Instance.Dungeon.BossMasteryTokenItemId)
                LogBoth("V3B-REMOVED netId=" + entry.netId + " id=" + entry.pickupObjectId
                    + " owner=" + entry.owner + " hosting=" + hosting);
            netPickupsById.Remove(entry.netId);
            MarkFloorLootSummaryDirty();
            // R6-P13: the object key is on the entry (reverse index).  The legacy shape
            // walked every tracked object and compared values - O(table) per removal, on a
            // path that runs once per pickup in a run.  A scan is still possible for an
            // entry that has no key, and that fallback is counted so it cannot hide.
            if (entry.groundObjectId != 0)
            {
                retiredPickupObjects.Add(entry.groundObjectId);
                netPickupsByObject.Remove(entry.groundObjectId);
                entry.groundObjectId = 0;
                pickupsLocalState.pickupUnregisterIndexed++;
                // What the legacy value-scan would have visited for this removal: the whole
                // table as it stands now.  Recorded so the field row carries the avoided
                // work instead of a claim about it.
                pickupsLocalState.pickupUnregisterEntriesAvoided += netPickupsByObject.Count;
            }
            else
            {
                pickupsLocalState.pickupUnregisterFallbacks++;
                List<int> stale = new List<int>();
                foreach (KeyValuePair<int, NetPickup> item in netPickupsByObject)
                {
                    pickupsLocalState.pickupUnregisterEntriesScanned++;
                    if (item.Value == entry) stale.Add(item.Key);
                }
                foreach (int key in stale)
                {
                    retiredPickupObjects.Add(key);
                    netPickupsByObject.Remove(key);
                    pickupsLocalState.pickupUnregisterEntriesScanned++;
                }
            }
            if (!keepGroundObject) DestroyGroundPickup(entry.pickup, "unregister-private");
        }

        private NetPickup CreateOwnedSharedPickup(int id, PickupState state, Vector2 position, Guid owner, NetPickup replacing = null)
        {
            if (!HasHostPickupCapacity(replacing: replacing != null)) return null;
            PickupObject source = PickupObjectDatabase.GetById(state.pickupId);
            // V-3b 诊断：Master Round 的个人复制体在客户端这一层被静默丢弃时，必须留下原因。
            bool masteryShare = GameManager.HasInstance && GameManager.Instance.Dungeon != null
                && state.pickupId == GameManager.Instance.Dungeon.BossMasteryTokenItemId;
            if (source == null || EquipmentKind(source) != state.kind)
            {
                if (masteryShare)
                    LogBoth("V3B-DROP branch=source id=" + state.pickupId + " source=" + (source != null)
                        + " kind=" + state.kind + " actual=" + (source != null ? EquipmentKind(source) : -1)
                        + " hosting=" + hosting);
                return null;
            }
            DebrisObject debris;
            pickupsLocalState.spawn.Enter();
            try
            {
                if (source is Gun)
                {
                    Gun gun = UnityEngine.Object.Instantiate(source.gameObject, position, Quaternion.identity)
                        .GetComponent<Gun>();
                    gun.gameObject.SetActive(true);
                    ApplyPickupState(gun, state, false);
                    debris = gun.DropGun(0f);
                }
                else
                    debris = LootEngine.SpawnItem(source.gameObject, position, Vector2.zero, 0f,
                        invalidUntilGrounded: false, doDefaultItemPoof: false, disableHeightBoost: true);
            }
            finally { pickupsLocalState.spawn.Clear(); }
            PickupObject pickup = debris != null ? debris.GetComponentInChildren<PickupObject>() : null;
            if (pickup == null)
            {
                if (masteryShare)
                    LogBoth("V3B-DROP branch=debris id=" + state.pickupId + " debris=" + (debris != null)
                        + " hosting=" + hosting + " pos=" + position);
                return null;
            }
            if (!(pickup is Gun)) ApplyPickupState(pickup, state, false);
            NetPickup entry = new NetPickup();
            entry.netId = id;
            entry.pickupObjectId = state.pickupId;
            entry.pickup = pickup;
            entry.debris = debris;
            entry.state = state;
            entry.owner = owner;
            entry.position = position;
            entry.pendingGroundAlignment = !debris.Static;
            debris.OnGrounded += delegate
            {
                if (IsClient || entry.pendingGroundAlignment) AlignSharedPickup(entry);
                else if (entry.pickup != null && !entry.pickup.IsBeingSold)
                    entry.position = entry.pickup.transform.position;
                entry.pendingGroundAlignment = false;
                if (entry.hiddenDropRenderers != null) DetachPickupInteraction(entry.pickup);
            };
            if (replacing != null)
            {
                try { CommitHostPickup(replacing, 255); }
                catch (Exception ex) { LogBoth("PICKUP-REPLACE retire=" + replacing.netId + " error=" + ex.Message); }
                if (netPickupsById.ContainsKey(replacing.netId))
                {
                    DestroyGroundPickup(pickup, "world-superseded", debris);
                    return null;
                }
            }
            TrackPickup(entry);
            if (IsClient && GameManager.HasInstance && GameManager.Instance.Dungeon != null
                && GameManager.Instance.Dungeon.data != null)
            {
                RoomHandler spawnRoom = position.GetAbsoluteRoom();
                if (IsSecretRoom(spawnRoom))
                {
                    RecordClientSecretRoomSpawn(position, state.pickupId);
                    CleanupClientSecretRoomPrePlacedDuplicates(position, state.pickupId, pickup);
                }
            }
            if (debris.Static) AlignSharedPickup(entry);
            LogBoth("PICKUP-CREATE net=" + id + " item=" + state.pickupId + " owner=" + owner
                + " client=" + IsClient + " floor=" + (IsClient ? myFloor : hostFloorCounter));
            if (masteryShare)
                LogBoth("V3B-CREATED netId=" + id + " id=" + state.pickupId + " owner=" + owner
                    + " hosting=" + hosting + " tracked=" + netPickupsById.ContainsKey(id));
            return entry;
        }

        private static void AlignSharedPickup(NetPickup entry)
        {
            if (entry.pickup == null || entry.debris == null || entry.pickup.IsBeingSold) return;
            Vector2 delta = entry.position - (Vector2)entry.pickup.transform.position;
            entry.debris.transform.position += (Vector3)delta;
            entry.debris.ClearVelocity();
            entry.debris.ForceReinitializePosition();
            if (entry.debris.specRigidbody != null) entry.debris.specRigidbody.Reinitialize();
            if (entry.pickup.sprite != null) entry.pickup.sprite.UpdateZDepth();
        }

        private void HandlePickupSpawn(byte[] packet)
        {
            int id;
            Vector2 position;
            PickupState state = ReadPickupMessage(packet, out id, out position);
            if (state == null || pickupOutcomes.ContainsKey(id) || completedPickupGrants.Contains(id)
                || sellPickupRemovals.ContainsKey(id)) return;
            Guid owner = ReadParticipantId(packet, 24);
            if (pickupDefinitionsLogged.Count < 512 && pickupDefinitionsLogged.Add(id))
                LogBoth("PICKUP-RX net=" + id + " item=" + state.pickupId + " owner=" + owner
                    + " eligible=" + (owner == Guid.Empty || owner == participantId) + " floor=" + myFloor);
            if (owner != Guid.Empty && owner != participantId) return;
            if (owner != Guid.Empty && publishedPickupIds.Contains(id)) return;
            if (owner == Guid.Empty) publishedPickupIds.Add(id);
            NetPickup entry;
            if (netPickupsById.TryGetValue(id, out entry))
            {
                if (entry.pickupObjectId != state.pickupId || entry.pedestalVariant != packet[23]) return;
                if (owner == Guid.Empty && entry.owner != Guid.Empty) ShowPublishedPickup(entry);
                if (entry.owner != owner) return;
                if (entry.pickup is NPCCellKeyItem) return;
                entry.position = position;
                if (entry.pedestalVariant != 0) return;
                if (entry.debris != null && entry.debris.Static) AlignSharedPickup(entry);
                return;
            }
            if (!pendingPickupSpawns.ContainsKey(id))
            {
                if (pendingPickupSpawns.Count >= PickupSpawnCapacity) return;
                pickupSpawnRetryAt[id] = new PickupWait { until = Time.unscaledTime + PickupWaitTtl };
            }
            pendingPickupSpawns[id] = packet;
        }

        private void HandlePickupRemove(byte[] packet)
        {
            int id;
            Vector2 position;
            PickupState state = ReadPickupMessage(packet, out id, out position);
            if (state == null || (packet[22] > MaxPeers && packet[22] != 255)) return;
            if (completedPickupGrants.Contains(id))
            {
                if (pendingRecoveryPickupAcks.Contains(id)) MarkClientRecoveryDirty();
                else SendRunPacket(BuildPickupControl(MsgPickupAck, id), manualPeer);
                return;
            }
            if (pickupOutcomes.ContainsKey(id)) return;
            int outstanding = pickupOutcomes.Count + sellPickupRemovals.Count;
            if (!sellPickupRemovals.ContainsKey(id) && (outstanding >= PickupOutstandingCapacity
                || completedPickupGrants.Count + outstanding >= PickupGrantJournalCapacity)) return;
            if (DeferSellPickupRemoval(id, packet)) return;
            sellPickupRemovals.Remove(id);
            PickupOutcome outcome = new PickupOutcome();
            outcome.state = state;
            outcome.winner = ReadParticipantId(packet, 24);
            outcome.slot = packet[22];
            outcome.packet = packet;
            pendingPickupSpawns.Remove(id);
            pickupSpawnRetryAt.Remove(id);
            if (outcome.winner == participantId) RecordClientAutoSweptPickup(state.pickupId);
            LogBoth("PICKUP-OUTCOME net=" + id + " item=" + state.pickupId + " winner=" + outcome.slot
                + " mine=" + (outcome.winner == participantId) + " floor=" + myFloor);
            // V04（0x5A）：主机的移除广播证明这条撤回已经落地 ⇒ 待发的撤回条目收工。
            RemovePendingRetract(id);
            NetPickup entry;
            if (netPickupsById.TryGetValue(id, out entry))
            {
                outcome.localPickup = entry.pickup;
                if (entry.state != null && entry.state.pickupId == state.pickupId)
                {
                    // An earlier rejection can clear pendingClaim while a retry is already
                    // in flight. Only a pedestal's local intent may outlive that rejection.
                    if (entry.pedestalVariant != 0 && entry.state.kind == 2 && state.kind == 2
                        && outcome.slot == mySlot && outcome.winner == participantId)
                        outcome.chimeClaim = entry.pedestalChimeClaim;
                    else if (entry.pendingClaim)
                        outcome.chimeClaim = entry.chimeClaim;
                }
                UnregisterPickup(entry, true);
            }
            pickupOutcomes[id] = outcome;
            // P1-2: defer the native Pickup()/destroy out of the receive pump.  The outcome
            // is already registered and the id is now claimed, so re-delivery is still a
            // no-op; only the expensive call moves to the tick's budgeted replay.
            EnqueueDeferredPickupOutcome(id, outcome);
        }

        // V04（0x5A）：主机移除广播落地 ⇒ 对应的待发撤回收工（只清待发条目，不做任何游戏侧动作）。
        private void RemovePendingRetract(int netId)
        {
            if (netId <= 0 || pendingDrops.Count == 0) return;
            int found = 0;
            // 复用快照而不是每次新建整表：0x53 移除广播在清房时会成串到达（见 `:122-126`
            // 的 P1-2 注释），这里原来每条广播都分配一份随 `pendingDrops` 增长的 List。
            pickupsLocalState.scratchPendingRetracts.Clear();
            foreach (KeyValuePair<int, PendingDrop> entry in pendingDrops) pickupsLocalState.scratchPendingRetracts.Add(entry);
            foreach (KeyValuePair<int, PendingDrop> pair in pickupsLocalState.scratchPendingRetracts)
            {
                if (pair.Value.retractNetId != netId) continue;
                pendingDrops.Remove(pair.Key);
                found++;
            }
            if (found > 0) pickupsLocalState.pickupRetractConfirmed += found;
        }

        // V04（0x5A）：待发撤回的有界重发（从 `TickSharedPickups` 拆出，便于离线见证）。**不**重发
        // 0x50：主机已经受理并回了 net id，重发那条只会走判重分支。
        private void TickPendingDropRetracts()
        {
            if (pendingDrops.Count == 0) return;
            pickupsLocalState.scratchPendingRetracts.Clear();
            foreach (KeyValuePair<int, PendingDrop> entry in pendingDrops) pickupsLocalState.scratchPendingRetracts.Add(entry);
            foreach (KeyValuePair<int, PendingDrop> pair in pickupsLocalState.scratchPendingRetracts)
            {
                PendingDrop drop = pair.Value;
                if (drop.retractNetId <= 0) continue;
                if (Time.unscaledTime < drop.retractAt) continue;
                if (drop.retractAttempts >= PickupRetractResendCount)
                {
                    pickupsLocalState.pickupRetractTimeouts++;
                    LogBoth("Pickup retract gave up net=" + drop.retractNetId + " operation=" + pair.Key
                        + " attempts=" + drop.retractAttempts + " (host copy stays until teardown)");
                    pendingDrops.Remove(pair.Key);
                    continue;
                }
                drop.retractAttempts++;
                drop.retractAt = Time.unscaledTime + PickupRetractResendInterval;
                pickupsLocalState.pickupRetractResends++;
                SendPickupRetract(drop.retractNetId, pair.Key);
            }
        }

        private void EnqueueDeferredPickupOutcome(int id, PickupOutcome outcome)
        {
            float now = Time.unscaledTime;
            outcome.retryAt = now + PickupRetryInterval;
            outcome.retryUntil = now + PickupWaitTtl;
            QueuePickupOutcome(new KeyValuePair<int, PickupOutcome>(id, outcome), now, false);
            pickupsLocalState.pickupOutcomesDeferred++;
            if (deferredPickupOutcomes.Count > pickupsLocalState.pickupOutcomeDeferPeak)
                pickupsLocalState.pickupOutcomeDeferPeak = deferredPickupOutcomes.Count;
        }

        private void QueuePickupOutcome(KeyValuePair<int, PickupOutcome> pair, float now, bool recovery)
        {
            if (recovery || deferredPickupOutcomes.Count >= PickupOutcomeCapacity)
            {
                pair.Value.retryAt = now + PickupOutcomeRecoveryInterval;
                pickupOutcomeRecovery.Enqueue(pair);
            }
            else deferredPickupOutcomes.Enqueue(pair);
        }

        // P1-2 / P2-4: replay the deferred pickup outcomes under a per-frame budget.  A room
        // clear can queue several in one pump pass; running them all inside the pump spiked the
        // frame, so they run here instead.
        private void DrainDeferredPickupOutcomes(int budget)
        {
            float now = Time.unscaledTime;
            int remaining = deferredPickupOutcomes.Count;
            int recoveryRemaining = budget;
            while (budget > 0)
            {
                bool hot = remaining > 0 && deferredPickupOutcomes.Count > 0;
                bool recovery = recoveryRemaining > 0 && pickupOutcomeRecovery.Count > 0
                    && pickupOutcomeRecovery.Peek().Value.retryAt <= now;
                if (!hot && !recovery) break;
                recovery &= !hot || pickupOutcomeRecoveryTurn;
                KeyValuePair<int, PickupOutcome> pair;
                if (recovery) { pair = pickupOutcomeRecovery.Dequeue(); recoveryRemaining--; }
                else { pair = deferredPickupOutcomes.Dequeue(); remaining--; }
                if (completedPickupGrants.Contains(pair.Key)) continue;
                if (!recovery && now >= pair.Value.retryUntil)
                {
                    QueuePickupOutcome(pair, now, true);
                    continue;
                }
                if (now < pair.Value.retryAt)
                {
                    deferredPickupOutcomes.Enqueue(pair);
                    continue;
                }
                budget--;
                pickupOutcomeRecoveryTurn = !recovery;
                int scene = pickupOutcomeScene;
                try { FinishClientPickupOutcome(pair.Key, pair.Value); }
                finally
                {
                    PickupOutcome current;
                    if (!completedPickupGrants.Contains(pair.Key) && pickupOutcomes.TryGetValue(pair.Key, out current)
                        && ReferenceEquals(current, pair.Value))
                    {
                        float retryFrom = Time.unscaledTime;
                        current.retryDelay = Math.Min(0.7f, Math.Max(PickupRetryInterval, current.retryDelay * 2f));
                        current.retryAt = retryFrom + current.retryDelay;
                        QueuePickupOutcome(pair, retryFrom, recovery || scene != pickupOutcomeScene);
                        int waiting = deferredPickupOutcomes.Count + pickupOutcomeRecovery.Count;
                        if (waiting > pickupsLocalState.pickupOutcomeWaitPeak) pickupsLocalState.pickupOutcomeWaitPeak = waiting;
                    }
                }
            }
        }

        private void FinishClientPickupOutcome(int id, PickupOutcome outcome)
        {
            if (completedPickupGrants.Contains(id)) return;
            bool mine = outcome.slot <= MaxPeers && outcome.winner == participantId && participantId != Guid.Empty;
            if (outcome.state.pickupId == NpcJailKeyId)
            {
                int sourceFloor = (int)outcome.state.extra[0];
                if (mine && sourceFloor > myFloor) return;
                if (sourceFloor < myFloor) mine = false;
            }
            bool granted = false;
            bool playGroundKeyChime = mine;
            if (mine && OrdinarySharedKey(outcome.state, outcome.localPickup) != null)
            {
                // The removal acknowledges the winner; only the host snapshot changes the balance.
                NoteSharedKeyCollected();
                DestroyGroundPickup(outcome.localPickup, "shared-key");
                granted = true;
            }
            else if (mine)
            {
                playGroundKeyChime = false; // Native acquisitions own their own sound.
                if (!LocalVitalsReady() || mySlot == 0 || localDowned || settlementPending || settlementFinalized)
                {
                    pickupOutcomeWaits++;
                    return;
                }
                granted = TryAcquireSharedPickup(outcome.state, outcome.localPickup, GameManager.Instance.PrimaryPlayer);
                if (!granted)
                {
                    PickupAcquisition attempt;
                    if (outcome.state.kind == 4)
                    {
                        PickupObject probe = outcome.localPickup != null
                            ? outcome.localPickup : PickupObjectDatabase.GetById(outcome.state.pickupId);
                        if (probe == null || !CanCollectWorldConsumable(probe, GameManager.Instance.PrimaryPlayer))
                        {
                            DestroyGroundPickup(outcome.localPickup, "outcome-uncollectible");
                        }
                        else
                        {
                            pickupOutcomeWaits++;
                            return;
                        }
                    }
                    else if (!pickupAcquisitions.TryGetValue(outcome.state, out attempt) || !attempt.rejected)
                    {
                        pickupOutcomeWaits++;
                        return;
                    }
                    else if (attempt.attempted)
                    {
                        DestroyGroundPickup(outcome.localPickup, "outcome-teardown");
                    }
                }
            }
            else
            {
                if (outcome.slot <= MaxPeers && outcome.state.pickupId == 600) ApplySpreadAmmoTeammateShare();
                DestroyGroundPickup(outcome.localPickup, "claim-lost");
            }
            PickupOutcome current;
            if (!pickupOutcomes.TryGetValue(id, out current) || !ReferenceEquals(current, outcome)) return;
            outcome.localPickup = null;
            bool firstCompletion = completedPickupGrants.Add(id);
            pickupAcquisitions.Remove(outcome.state);
            LogBoth("PICKUP-FINISH net=" + id + " item=" + outcome.state.pickupId + " granted=" + granted + " floor=" + myFloor);
            pendingRecoveryPickupAcks.Add(id);
            MarkClientRecoveryDirty();
            SharedKeyChimeClaim chime = outcome.chimeClaim;
            outcome.chimeClaim = default(SharedKeyChimeClaim);
            if (firstCompletion && granted && playGroundKeyChime && IsCurrentSharedKeyChimeClaim(chime))
                PlaySharedGroundKeyPickupChime();
        }

        private void ApplySpreadAmmoTeammateShare()
        {
            if (!LocalVitalsReady() || localDowned || settlementPending || settlementFinalized) return;
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            if (player == null || player.IsGhost || player.inventory == null || player.inventory.AllGuns == null) return;
            const float sharePercent = 0.2f;
            for (int i = 0; i < player.inventory.AllGuns.Count; i++)
            {
                Gun gun = player.inventory.AllGuns[i];
                if (gun != null && !gun.InfiniteAmmo)
                    gun.GainAmmo(Mathf.FloorToInt(gun.AdjustedMaxAmmo * sharePercent));
            }
            if (player.CurrentGun != null) player.CurrentGun.ForceImmediateReload();
        }

        private readonly HashSet<int> pendingRecoveryPickupAcks = new HashSet<int>();

        private void AcknowledgeDurablePickupGrants(ClientRecoveryJournal journal)
        {
            if (pendingRecoveryPickupAcks.Count == 0) return;
            foreach (int id in journal.grants)
                if (pendingRecoveryPickupAcks.Remove(id))
                {
                    pickupOutcomes.Remove(id);
                    SendRunPacket(BuildPickupControl(MsgPickupAck, id), manualPeer);
                }
        }


        private void CountMasteryTokenPickup(PlayerController player, PickupState state)
        {
            if (player == null || state == null || !GameManager.HasInstance || GameManager.Instance.Dungeon == null) return;
            if (state.pickupId != GameManager.Instance.Dungeon.BossMasteryTokenItemId) return;
            masteryTokensCounted++;
            LogBoth("Master Round picked up: generated run record=" + player.MasteryTokensCollectedThisRun);
        }

        private bool TryAcquireSharedPickup(PickupState state, PickupObject pickup, PlayerController player)
        {
            if (player == null || player.inventory == null) return false;
            if (state.kind == 4) return TryAcquireWorldConsumable(state, pickup, player);
            PickupAcquisition receipt;
            if (IsClient && pickupAcquisitions.TryGetValue(state, out receipt) && receipt.consumed && !receipt.busy
                && receipt.epoch == sessionEpoch && !PickupAcquisitionCurrent(receipt) && player != null
                && ReferenceEquals(receipt.player, player) && ReferenceEquals(receipt.inventory, player.inventory)
                && GameManager.HasInstance && GameManager.Instance.Dungeon != null && PickupAcquisitionOwned(receipt))
            {
                receipt.floor = myFloor;
                receipt.dungeon = GameManager.Instance.Dungeon;
                receipt.generation = pickupAcquisitionClock.Capture();
            }
            return TryAcquireSharedEquipment(state, pickup, player);
        }

        private void HandlePickupAck(byte[] packet, PeerHandle source)
        {
            Peer peer;
            PickupOutcome outcome;
            if (peers.TryGetValue(source, out peer) && peer.assignedSlot > 0
                && pickupOutcomes.TryGetValue(BitConverter.ToInt32(packet, 8), out outcome)
                && outcome.acknowledged.Add(peer.participantId)) pickupOutcomeCapacityGate.InvalidateFailedReclaim();
        }

        private void HandlePickupDrop(byte[] packet, PeerHandle source)
        {
            Peer connection;
            if (!hosting || IsClient || !peers.TryGetValue(source, out connection) || connection.assignedSlot <= 0)
                return;
            uint binding = currentEnvelopeBinding;
            // Check the sender before consulting a receipt: a reconnect may reuse the same handle and slot.
            if (binding == 0u || binding != connection.originBinding || packet[22] != connection.assignedSlot
                || ReadParticipantId(packet, 24) != connection.participantId) return;
            int operation;
            Vector2 position;
            PickupState state = ReadPickupMessage(packet, out operation, out position);
            if (state == null || operation == int.MaxValue) return;
            bool heartDrop = IsHeartStorageDrop(state);
            Dictionary<uint, int> ledger = null;
            uint transaction = 0;
            if (heartDrop)
            {
                // 掉落是 run 包，付款是 floor 事务。先验当前进程的付款，不能由历史 operation 代答。
                if (!HeartStorageOn() || BitConverter.ToUInt16(packet, 5) != hostFloorCounter) return;
                ledger = HeartLedger(connection, binding);
                transaction = unchecked((uint)(int)state.extra[1]);
                int result;
                if (ledger == null || !ledger.TryGetValue(transaction, out result) || result < HeartDropPaid) return;
                if (result >= 0)
                {
                    SendPickupDropReceipt(operation, result, source, binding);
                    return;
                }
            }
            DropReceiptWindow window;
            if (!dropReceiptWindows.TryGetValue(connection.participantId, out window))
            {
                if (dropReceiptWindows.Count == DropReceiptPeerCapacity)
                {
                    if (!heartDrop) SendPickupDropReceipt(operation, 0, source, binding);
                    return;
                }
                window = new DropReceiptWindow();
                dropReceiptWindows.Add(connection.participantId, window);
            }
            int sourceTag = state.flags == 0 && state.extra.Count > 0 && state.extra[0] is int ? (int)state.extra[0] : 0;
            if (sourceTag == NpcPersonalKeyDrop && BitConverter.ToUInt16(packet, 5) != hostFloorCounter) return;
            int netId;
            bool old = operation <= window.highest - DropReceiptWindowSize;
            bool recorded = window.TryGet(operation, out netId);
            if (!heartDrop)
            {
                if (old) return;
                if (recorded)
                {
                    connection.lastDropOperation = Math.Max(connection.lastDropOperation, window.highest);
                    SendPickupDropReceipt(operation, netId, source, binding);
                    return;
                }
            }
            if (!CanCreateEnemyDummies() && hostCheckpointBarrier == null) return;
            PickupObject template = PickupObjectDatabase.GetById(state.pickupId);
            bool clearDrop = state.extra.Count == 1 && (sourceTag == CompanionClearDrop || sourceTag == PassiveClearDrop);
            bool generated = sourceTag == ShovelDrop || sourceTag == BottleReturn || sourceTag == DispenserReturn
                || sourceTag == NpcPersonalKeyDrop;
            bool valid = template != null && EquipmentKind(template) == state.kind
                && (heartDrop ? template is HealthPickup : clearDrop || generated
                    || ((state.flags & 1) != 0 && (state.kind != 4 || state.extra.Count == 0)))
                && BitConverter.ToUInt16(packet, 5) == hostFloorCounter;
            DungeonData data = GameManager.Instance.Dungeon.data;
            int cellX = Mathf.FloorToInt(position.x), cellY = Mathf.FloorToInt(position.y);
            valid &= data.CheckInBoundsAndValid(cellX, cellY) && (data[cellX, cellY].type == CellType.FLOOR
                || (data[cellX, cellY].type == CellType.PIT && data[cellX, cellY].fallingPrevented));
            Guid owner = connection.participantId;
            if (valid && clearDrop)
            {
                if (!ResolveOwnerRoomClearDrop(connection, sourceTag, template, position, out state, out owner)) return;
                valid = state != null;
            }
            Action commitGenerated = null;
            if (valid && generated)
            {
                if (!ResolveGeneratedLoot(connection, state, sourceTag, template, position, out state, out owner, out commitGenerated)) return;
                valid = state != null;
            }
            NetPickup created = null;
            if (valid && sourceTag == NpcPersonalKeyDrop)
            {
                // The original is private to the sender. Its drop receipt is the removal ACK.
                netId = pickupGrantAndIdentity.TakePickupNetId();
                if (!CreditSharedKeyPickup(netId, (KeyBulletPickup)template)) return;
                if (commitGenerated != null) commitGenerated();
            }
            else if (valid && HasHostPickupCapacity())
            {
                if (heartDrop)
                {
                    if (ledger[transaction] != HeartDropPaid) return;
                    ledger[transaction] = HeartDropCreating;
                }
                int id = pickupGrantAndIdentity.TakePickupNetId();
                try { created = CreateOwnedSharedPickup(id, state, position, owner); }
                finally
                {
                    // 原生创建可能重入；已经登记的掉落即使后续抛错也不能再兑一次。
                    if (heartDrop) ledger[transaction] = created != null || netPickupsById.ContainsKey(id)
                        ? id : HeartDropPaid;
                }
                netId = created != null ? id : 0;
                if (created != null && commitGenerated != null) commitGenerated();
            }
            else netId = 0;
            if (heartDrop && netId == 0) return; // 尚未建成，保留已付凭据交给原请求重试。
            if (!old && !recorded) window.Record(operation, netId);
            connection.lastDropOperation = Math.Max(connection.lastDropOperation, window.highest);
            if (clearDrop)
                LogBoth("Room-clear drop source=" + (sourceTag == CompanionClearDrop ? "companion" : "passive")
                    + " slot=" + connection.assignedSlot + " item=" + (state != null ? state.pickupId : -1)
                    + " net=" + netId);
            else if (created != null && !generated)
            {
                if (!heartDrop && created.pickup.CanBeSold && state.kind >= 1 && state.kind <= 3)
                {
                    GameObject root = created.debris != null ? created.debris.gameObject : created.pickup.gameObject;
                    created.pickup.enabled = false;
                    Gun droppedGun = created.pickup as Gun;
                    if (droppedGun != null) droppedGun.GetRidOfMinimapIcon();
                    created.hiddenDropRenderers = new List<Renderer>();
                    foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
                    {
                        if (!renderer.enabled) continue;
                        created.hiddenDropRenderers.Add(renderer);
                        renderer.enabled = false;
                    }
                    root.SetActive(true);
                }
                GameObject sellObject = GameObject.FindGameObjectWithTag("SellCellController");
                SellCellController sellCell = sellObject != null ? sellObject.GetComponent<SellCellController>() : null;
                if (sellCell != null) sellCell.AttemptSellItem(created.pickup);
            }
            if (created != null) PublishPickupDefinition(created);
            SendPickupDropReceipt(operation, netId, source, binding);
        }

        // 普通掉落与取心共用 operation，0x56 未带种类，两者都要回显当前接收者 binding。
        private void SendPickupDropReceipt(int operation, int netId, PeerHandle source, uint binding)
        {
            byte[] receipt = BuildPickupControl(MsgPickupDropAck, operation);
            PickupWireBytes.Write(receipt, 12, netId);
            SendTo(EnvelopeCodec.Write(receipt, WireProtocol.ScopeRun, 0, sessionEpoch, wireSessionId, binding), source);
        }

        private void HandlePickupDropAck(byte[] packet)
        {
            if (!CurrentHeartOrDropReceipt()) return;
            int operation = BitConverter.ToInt32(packet, 8);
            for (int index = 0; index < pendingRoomClearDrops.Count; index++)
            {
                if (pendingRoomClearDrops[index].operation != operation) continue;
                PickupObject key = pendingRoomClearDrops[index].personalKey;
                pendingRoomClearDrops.RemoveAt(index);
                if (key != null && BitConverter.ToInt32(packet, 12) > 0) CompleteNpcPersonalKey(key);
                return;
            }
            PendingDrop pending;
            if (!pendingDrops.TryGetValue(operation, out pending) || pending.retractNetId > 0) return;
            if (BitConverter.ToInt32(packet, 12) <= 0)
            {
                if (!IsHeartStorageDrop(pending.state)) pending.rejected = true;
                else
                {
                    // 空槽拒绝取出：不是丢弃已有装备，不能在本地补发一颗未付款的心。
                    pendingDrops.Remove(operation);
                    DestroyGroundPickup(pending.escrow.pickup, "heart-withdraw-denied");
                }
                return;
            }
            // The host now owns a shared copy, so the local object is normally destroyed to leave
            // one authoritative copy.  It must not be destroyed when the local player's own game
            // has (re-)taken it: a thrown gun that comes back to its thrower is that player's live
            // weapon again - measured while this path ran, the object was the current gun, in the
            // inventory and drawn in the hand - and destroying it left the player with no gun at
            // all while the host kept a copy of it.  The shared copy is the residual in that case
            // (retiring it needs a drop-retract message).
            if (LocalGameReclaimed(pending.escrow.pickup))
            {
                dropAckKeptLocal++;
                // The host's copy of this drop is a phantom now: tell it to withdraw the drop, and
                // it retires its copy and broadcasts the removal to the other clients.  The local
                // object stays exactly where the local game put it.
                //
                // V04（0x5A）：这里的撤回是单发、没有 ACK，丢了主机的幻影拷贝就一直留着。所以条目
                // **不再立刻摘表**：留在 `pendingDrops` 里当待发队列，按 `PickupRetractResendCount`
                // 有界重发（同一个 operation id，主机侧按回执窗口幂等），直到主机的移除广播
                // 落地（`RemovePendingRetract`）或次数用尽（`pickupRetractTimeouts`）。
                int retractNetId = BitConverter.ToInt32(packet, 12);
                pending.retractNetId = retractNetId;
                pending.retractAttempts = 1;
                pending.retractAt = Time.unscaledTime + PickupRetractResendInterval;
                SendPickupRetract(retractNetId, operation);
                return;
            }
            DestroyGroundPickup(pending.escrow.pickup, "pending-cancel", pending.escrow.debris);
            pendingDrops.Remove(operation);
            MarkClientRecoveryDirty();
        }

        // Protocol 28, client -> host: withdraw a shared drop.  Only the peer that announced the
        // drop may retract it, and only while that shared copy is still unclaimed: the drop key
        // (that peer's participant id plus its own operation id) has to name exactly this net id.
        private void HandlePickupRetract(byte[] packet, PeerHandle source)
        {
            Peer connection;
            if (!hosting || IsClient || !peers.TryGetValue(source, out connection) || connection.assignedSlot <= 0)
                return;
            int netId = BitConverter.ToInt32(packet, 8);
            int operation = BitConverter.ToInt32(packet, 12);
            if (netId <= 0 || operation <= 0)
                return;
            DropReceiptWindow window;
            int known;
            if (!dropReceiptWindows.TryGetValue(connection.participantId, out window) || !window.TryGet(operation, out known)
                || known != netId)
            {
                pickupsLocalState.pickupRetractRejected++;
                return;
            }
            NetPickup entry;
            if (!netPickupsById.TryGetValue(netId, out entry))
            {
                pickupsLocalState.pickupRetractMissing++;
                return;
            }
            if (entry.claimed) return;
            pickupsLocalState.pickupRetracted++;
            // The same authoritative removal a claim uses: the host destroys its copy and every
            // client retires its replica (including the retracting client, whose own object is not
            // in that registry - it kept it locally).
            CommitHostPickup(entry, 255);
            LogBoth("Pickup retracted " + netId + " by slot " + connection.assignedSlot
                + " operation=" + operation);
        }

        private void SendPickupRetract(int netId, int operation)
        {
            if (netId <= 0 || operation <= 0) return;
            byte[] packet = BuildPickupControl(MsgPickupRetract, netId);
            PickupWireBytes.Write(packet, 12, operation);
            pickupsLocalState.dropRetractsSent++;
            SendRunPacket(packet, manualPeer);
        }

        private void HandlePickupReject(byte[] packet)
        {
            NetPickup entry;
            if (netPickupsById.TryGetValue(BitConverter.ToInt32(packet, 8), out entry))
            {
                entry.pendingClaim = false;
                entry.chimeClaim = default(SharedKeyChimeClaim);
                IPlayerInteractable interactable = entry.pickup as IPlayerInteractable;
                if (interactable != null && !RoomHandler.unassignedInteractableObjects.Contains(interactable))
                    RoomHandler.unassignedInteractableObjects.Add(interactable);
            }
        }

        partial void HandleNpcRewardGrounded(PickupObject pickup, DebrisObject debris, ref bool handled);
        partial void NpcRewardPickupGate(PickupObject pickup, ref bool blocked);
        partial void CommitNpcRewardPickup(PickupObject pickup);
        partial void TickNpcRewardDelivery();

        private void TickSharedPickups(float dt)
        {
            TickNpcRewardDelivery();
            if (!sessionStarted) return;
            TickPedestalViews();
            pickupsLocalState.scratchLocalDropSnapshot.Clear();
            foreach (KeyValuePair<int, LocalDrop> entry in pendingLocalDrops) pickupsLocalState.scratchLocalDropSnapshot.Add(entry);
            foreach (KeyValuePair<int, LocalDrop> pair in pickupsLocalState.scratchLocalDropSnapshot)
            {
                LocalDrop drop = pair.Value;
                if (drop.pickup == null) pendingLocalDrops.Remove(pair.Key);
                else if (drop.debris == null) FinishReplacedDrop(pair.Key, drop);
            }
            if (IsClient)
            {
                // V-3b 诊断：只在这张表非空时、每秒一行，回答"为什么个人定义没被物化"。
                if (verboseLogs && pendingPickupSpawns.Count > 0 && Time.unscaledTime - pickupsLocalState.pickupDiagAt > 1f)
                {
                    pickupsLocalState.pickupDiagAt = Time.unscaledTime;
                    LogBoth("V3B-TICK pending=" + pendingPickupSpawns.Count + " blocked=" + ClientRecoveryBlocked
                        + " canCreate=" + CanCreateEnemyDummies() + " outcomes=" + pickupOutcomes.Count);
                }
                if (ClientRecoveryBlocked) return;
                // P1-2: replay pickup-remove outcomes dequeued from the pump, bounded per frame.
                DrainDeferredPickupOutcomes(DeferredPickupOutcomesPerFrame);
                TickPendingDropRetracts();
                TickPendingDrops();
                RetryOwnerRoomClearDrops();
                if (CanCreateEnemyDummies())
                    DrainPendingPickupSpawns();
                foreach (NetPickup entry in netPickupsById.Values)
                {
                    if (entry.pendingClaim && Time.unscaledTime - entry.claimSentAt >= PickupRetryInterval)
                        SendPickupClaim(entry);
                    if (entry.pendingShare && Time.unscaledTime - entry.shareSentAt >= PickupRetryInterval)
                        SendPickupShare(entry);
                }
                return;
            }
            pickupSnapshotTimer -= dt;
            if (pickupSnapshotTimer <= 0f && CanCreateEnemyDummies())
            {
                pickupSnapshotTimer = 0.75f;
                scratchPickupSnapshot.Clear();
                scratchPickupSnapshot.AddRange(netPickupsById.Values);
                for (int index = 0; index < scratchPickupSnapshot.Count; index++)
                {
                    NetPickup entry = scratchPickupSnapshot[index];
                    if (entry.pedestalVariant == 0)
                    {
                        if (entry.pickup == null)
                        {
                            LogBoth("Pickup retired (host object gone) net=" + entry.netId
                                + " item=" + entry.pickupObjectId + " owner=" + entry.owner
                                + " floor=" + hostFloorCounter);
                            CommitHostPickup(entry, 255);
                            continue;
                        }
                        if (!entry.pendingGroundAlignment) entry.position = entry.pickup.transform.position;
                    }
                    PublishPickupDefinition(entry);
                }
                scratchPickupSnapshot.Clear();
            }
            if (pickupOutcomes.Count > 0)
            {
                // 轮转而不是每次全表：游标每帧前进一段，`nextSend` 到点的条目仍会被扫到。
                int count = pickupOutcomes.Count;
                int start = pickupOutcomeCursor % count;
                int end = Math.Min(count, start + PickupOutcomeSweepPerTick);
                int index = 0;
                foreach (PickupOutcome outcome in pickupOutcomes.Values)
                {
                    if (index >= end) break;
                    if (index++ < start) continue;
                    if (Time.unscaledTime < outcome.nextSend) continue;
                    outcome.nextSend = Time.unscaledTime + PickupRetryInterval;
                    foreach (Peer peer in peers.Values)
                        if (peer.assignedSlot > 0 && peer.lastRx < PeerTimeout
                            && !outcome.acknowledged.Contains(peer.participantId))
                            SendPickupOutcomePacket(outcome.packet, peer);
                }
                pickupOutcomeCursor = end % count;
            }
        }

        private void FinishReplacedDrop(int instanceId, LocalDrop drop)
        {
            RobotUnlockTelevisionItem television = drop.pickup as RobotUnlockTelevisionItem;
            if (television != null && !television.PickedUp)
            {
                if (television.GetComponent<SpeculativeRigidbody>() != null) return;
                if (television.ForceAsExtant && television.GetComponent<DebrisObject>() == null
                    && RoomHandler.unassignedInteractableObjects.Contains(television))
                {
                    drop.debris = television.gameObject.AddComponent<DebrisObject>();
                    drop.debris.Priority = EphemeralObject.EphemeralPriority.Critical;
                    GroundedLocalDrop(instanceId, drop);
                    return;
                }
            }
            pendingLocalDrops.Remove(instanceId);
        }

        private void TickPendingDrops()
        {
            if (pendingDrops.Count == 0) return;
            pickupsLocalState.scratchPendingDropSnapshot.Clear();
            foreach (KeyValuePair<int, PendingDrop> entry in pendingDrops) pickupsLocalState.scratchPendingDropSnapshot.Add(entry);
            float now = Time.unscaledTime;
            int count = pickupsLocalState.scratchPendingDropSnapshot.Count;
            int start = pendingDropCursor % count;
            int budget = 4;
            for (int index = 0; index < count && budget > 0; index++)
            {
                int position = (start + index) % count;
                pendingDropCursor = (position + 1) % count;
                KeyValuePair<int, PendingDrop> pair = pickupsLocalState.scratchPendingDropSnapshot[position];
                PendingDrop drop = pair.Value;
                PendingDrop current;
                if (drop.retractNetId > 0 || !pendingDrops.TryGetValue(pair.Key, out current) || !ReferenceEquals(drop, current)) continue;
                if (drop.retryUntil == 0f)
                {
                    drop.retryUntil = now + PickupWaitTtl;
                    drop.retryAt = drop.sentAt + PickupRetryInterval;
                }
                if (now < drop.retryAt) continue;
                budget--;
                drop.retryDelay = Math.Min(PickupSpawnRetryLimit, Math.Max(PickupRetryInterval, drop.retryDelay * 2f));
                drop.retryAt = now + (now >= drop.retryUntil ? PickupDropRecoveryInterval : drop.retryDelay);
                if (!drop.rejected) SendPendingDrop(drop);
                else if (LocalVitalsReady())
                {
                    drop.sentAt = now;
                    if (!IsHeartStorageDrop(drop.state) && drop.escrow.debris != null)
                        drop.escrow.debris.gameObject.SetActive(true);
                    if (TryAcquireSharedPickup(drop.state, drop.escrow.pickup, GameManager.Instance.PrimaryPlayer)
                        && pendingDrops.Remove(pair.Key))
                    {
                        pickupAcquisitions.Remove(drop.state);
                        MarkClientRecoveryDirty();
                    }
                }
            }
            pickupsLocalState.scratchPendingDropSnapshot.Clear();
        }

        private void DrainPendingPickupSpawns()
        {
            if (pendingPickupSpawns.Count == 0) return;
            int budget = 4;
            List<KeyValuePair<int, byte[]>> queued = pickupsLocalState.scratchPickupSpawns;
            queued.Clear();
            foreach (KeyValuePair<int, byte[]> entry in pendingPickupSpawns) queued.Add(entry);
            float now = Time.unscaledTime;
            int start = pickupSpawnCursor % queued.Count;
            for (int i = 0; i < queued.Count; i++)
            {
                int index = (start + i) % queued.Count;
                KeyValuePair<int, byte[]> pair = queued[index];
                pickupSpawnCursor = (index + 1) % queued.Count;
                byte[] definition;
                if (!pendingPickupSpawns.TryGetValue(pair.Key, out definition) || !ReferenceEquals(definition, pair.Value)) continue;
                PickupWait wait;
                if (!pickupSpawnRetryAt.TryGetValue(pair.Key, out wait)) wait.until = now + PickupWaitTtl;
                if (now < wait.due && now < wait.until) continue;
                if (now >= wait.until || pickupOutcomes.ContainsKey(pair.Key) || completedPickupGrants.Contains(pair.Key)
                    || netPickupsById.ContainsKey(pair.Key))
                {
                    pendingPickupSpawns.Remove(pair.Key);
                    pickupSpawnRetryAt.Remove(pair.Key);
                    continue;
                }
                int id;
                Vector2 position;
                PickupState state = ReadPickupMessage(pair.Value, out id, out position);
                if (state == null)
                {
                    pendingPickupSpawns.Remove(pair.Key);
                    pickupSpawnRetryAt.Remove(pair.Key);
                    continue;
                }
                wait.Retry(now, PickupSpawnRetryLimit);
                pickupSpawnRetryAt[pair.Key] = wait;
                NetPickup created = pair.Value[23] == 0
                    ? CreateOwnedSharedPickup(id, state, position, ReadParticipantId(pair.Value, 24))
                    : CreatePedestalPickup(id, state, position, ReadParticipantId(pair.Value, 24), pair.Value[23], null);
                if (created != null)
                {
                    pendingPickupSpawns.Remove(pair.Key);
                    pickupSpawnRetryAt.Remove(pair.Key);
                }
                else if (verboseLogs && pickupSpawnFailuresLogged.Count < 512 && pickupSpawnFailuresLogged.Add(id))
                    LogBoth("PICKUP-CREATE-WAIT net=" + id + " item=" + state.pickupId + " floor=" + myFloor);
                if (--budget == 0) break;
            }
            queued.Clear();
        }

        private void ClearFloorPickupAcquisitions()
        {
            if (!IsClient) { ClearPickupAcquisitions(); return; }
            pickupAcquisitionClock.InvalidateReceipts();
            List<PickupState> discard = null;
            foreach (KeyValuePair<PickupState, PickupAcquisition> entry in pickupAcquisitions)
            {
                if (entry.Value.attempted && !entry.Value.completed) continue;
                if (discard == null) discard = new List<PickupState>();
                discard.Add(entry.Key);
            }
            if (discard != null)
                foreach (PickupState state in discard) pickupAcquisitions.Remove(state);
        }

        private void ClearDeferredPickupOutcomes()
        {
            pickupOutcomeScene++;
            float now = Time.unscaledTime;
            while (deferredPickupOutcomes.Count > 0) QueuePickupOutcome(deferredPickupOutcomes.Dequeue(), now, true);
            if (!IsClient) return;
            foreach (PickupOutcome outcome in pickupOutcomes.Values)
            {
                PickupObject pickup = outcome.localPickup;
                outcome.localPickup = null;
                outcome.chimeClaim = default(SharedKeyChimeClaim);
                DestroyGroundPickup(pickup, "outcome-teardown");
            }
        }

        private void ClearPickupState()
        {
            ClearPedestalViews();
            ClearFloorPickupAcquisitions();
            ClearDeferredPickupOutcomes();
            if (IsClient)
                foreach (NetPickup entry in new List<NetPickup>(netPickupsById.Values))
                    DestroyGroundPickup(entry.pickup, "session-teardown");
            netPickupsById.Clear();
            MarkFloorLootSummaryDirty();
            netPickupsByObject.Clear();
            scratchPickupSnapshot.Clear();
            pendingLocalDrops.Clear();
            pendingPickupSpawns.Clear();
            pickupSpawnRetryAt.Clear();
            pickupDefinitionsLogged.Clear();
            pickupSpawnFailuresLogged.Clear();
            pickupSpawnCursor = 0;
            pickupOutcomeCursor = 0;
            publishedPickupIds.Clear();
            pickupShareInputLatch.ReleasePress();
            pickupSnapshotTimer = 0f;
            ClearWorldLootState();
            ResetNpcRewardOrigins();
        }

        private void ResetPickupSession()
        {
            ClearPickupState();
            ClearPickupAcquisitions();
            ResetPersonalLootRunHistory();
            foreach (PendingDrop drop in pendingDrops.Values)
                DestroyGroundPickup(drop.escrow.pickup, "session-teardown", drop.escrow.debris);
            pendingDrops.Clear();
            pendingDropCursor = 0;
            foreach (PickupOutcome outcome in pickupOutcomes.Values)
                DestroyGroundPickup(outcome.localPickup, "outcome-teardown");
            pickupOutcomes.Clear();
            pickupOutcomeCapacityGate.InvalidateFailedReclaim();
            pickupOutcomeRecovery.Clear();
            pickupOutcomeRecoveryTurn = true;
            completedPickupGrants.Clear();
            pendingRecoveryPickupAcks.Clear();
            retiredPickupObjects.Clear();
            dropReceiptWindows.Clear();
            pickupGrantAndIdentity.ResetSessionIds();
        }
    }
}
