using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    // 门锁上行 + 广播（用户裁定 2026-09-20：「带钥匙的门**任一人解锁即对全队开启**」）。
    //
    // 挂钩对象（两条原生路径）：
    //   * `DungeonDoorController`（带链条的钥匙门）：`Interact(PlayerController)` `decompiled/DungeonDoorController.cs:1322-1341`、
    //     `Unlock()` `:1290-1309`、`BreakLock()` `:1313-1319`；状态字段 `isLocked` `:114` / `lockIsBusted` `:116`；
    //   * `InteractableLock`（lock-a-doora / 迷你奖励房，NORMAL 模式）：`Interact(PlayerController)` `decompiled/InteractableLock.cs:174-250`、
    //     `ForceUnlock()` `:156-172`、`BreakLock()` `:144-152`；状态字段 `IsLocked` `:20` / `IsBusted` `:46`。
    //
    // 联机普通门锁仅在交互时预留共享池，主机确认解锁后结算。
    // 客机从不预扣或退款；鼠锁仍走原生道具和旧回执。
    //   * `want = WantUnlocked`（本端已用别的途径开过：撬锁工具成功 `LockpicksItem.cs:110`、`Shelleton Key`
    //     等）：无人扣钥匙；主机只把门打开；
    //   * `want = WantBusted`（本端把锁撬坏：`LockpicksItem.cs:115` / `:98`）：无人扣钥匙，主机置"锁已坏"，
    //     四端都播 busted 动画（`DungeonDoorController.cs:490-495` 自己按 `isLocked && lockIsBusted` 播，
    //     `InteractableLock.BreakLock` 自己播 `BustedAnimName`）；
    //   * 主机自己开门也走同一原子预留流程，广播 `unlockedBy = 0`。
    //
    // 反方向（用户裁定："若某端本地已开、而权威认为未开，以权威为准"）：
    //   * 主机在每个换层点做一次**权威快照**（把本层每一把锁的状态广播一遍，含 `LOCKED`）；
    //   * 客户端收到 `LOCKED` 时若本地是开的 ⇒ 本地改回锁着（`isLocked = true` / `IsLocked = true`，
    //     并清掉 busted 位），留一行 `DOOR: relock` 诊断；
    //   * 快照同时解决"迟到加入/重连"的收敛（客户端镜像不是从零开始）。
    public partial class EtgMultiplayerPlugin
    {
        // 请求者与门的距离上限。门是格子物件（`GetDistanceToPoint` 把距离除以 3），交互半径比矿车大，
        // 取 6 个单位（= 环境事务里陷阱那条 64 的平方阈值），足够覆盖"站在门口"的姿态流抖动。
        private const float DoorLockInteractRange = 6f;
        // 与 `ClientEnvironmentRequest` 同一套重发节奏：0.35s 起步、退避到 1.6s、5s 放弃。
        private const float DoorLockRetryInterval = 0.35f;
        private const float DoorLockTotalTimeout = 5f;
        private const float DoorStateLifetime = 15f;
        private const float DoorIndexRefreshSeconds = 5.0f;
        private const float DoorIndexMaxBackoffSeconds = 15.0f;

        // 主机每帧应用的门锁请求数（原生 `Unlock()` 会带动画与 `unregister`，与 `HostEnvironmentRequestsPerFrame`
        // 同一个"不做无界工作"的取舍；门锁的真正并发量远小于环境物件）。
        private const int DoorLockAppliesPerFrame = 2;
        private const int DoorLockQueueLimit = 64;
        private const int RatLairKeyFallbackItemId = 727;
        private const byte DoorLockLedgerRefund = 3;
        private const byte DoorLockLedgerRejected = 4;
        private static readonly FieldInfo PassiveItemPickedUp = typeof(PassiveItem).GetField(
            "m_pickedUp", BindingFlags.Instance | BindingFlags.NonPublic);

        // 客户端：未确认的请求（丢了就重发，直到权威状态或超时）。
        private sealed class PendingDoorLockRequest
        {
            public uint txn;
            public int id;
            public byte doorClass;
            public byte lockMode;
            public byte want;
            public Vector2 position;
            public float firstSentAt;
            public float nextRetryAt;
            public int attempts;
        }

        private sealed class DoorLockState
        {
            public int doorIndexMissStreak;

            public int ratLairSpecialKeyItemId = -1;

            public readonly List<PendingDoorLockRequest> pendingDoorRequests = new List<PendingDoorLockRequest>();
            public readonly Dictionary<uint, PendingDoorLockRequest> pendingDoorRequestsByTxn =
                new Dictionary<uint, PendingDoorLockRequest>();
            public readonly Dictionary<int, byte> doorUnlockerById = new Dictionary<int, byte>();
            public readonly Dictionary<int, byte> doorRevisionById = new Dictionary<int, byte>();

            public readonly List<int> doorStateOrder = new List<int>();
            public readonly HashSet<int> expiredDoorStates = new HashSet<int>();
            public float doorStateDrainAt;
            public bool doorStateDrainReady;
            public readonly HashSet<DungeonDoorController> doorControllers = new HashSet<DungeonDoorController>();
            public readonly List<GameObject> doorIndexRoots = new List<GameObject>();
            public readonly List<DungeonDoorController> doorIndexControllerScratch = new List<DungeonDoorController>();
            public readonly List<InteractableLock> doorIndexLockScratch = new List<InteractableLock>();
            public readonly List<InteractableLock> placedDoorLocks = new List<InteractableLock>();
            public Dungeon doorIndexDungeon;
            public GameObject doorIndexRoomsHost;
            public uint doorIndexEpoch;
            public int doorIndexFloor, doorIndexRoomCount;
            public float doorIndexRefreshAt;

            public readonly List<PendingDoorLockApply> pendingDoorApplies = new List<PendingDoorLockApply>();
            public int doorApplyCursor;
            public float doorSnapshotAt;
            public int doorSnapshotFloor = -1;
            public int doorSnapshotIndex;
            public readonly List<object> doorSnapshotTargets = new List<object>();
            public readonly List<object> doorReplayTargets = new List<object>();
            public long doorLockRequestRetries, doorLockRequestExpired;
            public long doorLockBustedApplied;
            public long doorLockStateDuplicates, doorLockSnapshots;
            public long doorLockDuplicates, doorLockRatRefunds, doorLockQueueDrops;
            public readonly Dictionary<string, float> doorLockLogLast = new Dictionary<string, float>();
            public long doorLockLogSuppressed;
        }

        private readonly DoorLockState doorLockState = new DoorLockState();

        // 已先收到他人 UNLOCKED 广播、但仍可能收到主机针对本机迟到 WantUnlocked 单播退款的鼠锁事务（doorId -> txn）。
        private readonly Dictionary<int, uint> ratRefundPendingById = new Dictionary<int, uint>();
        // 本层每个门 id 的**权威状态**镜像（客户端）/权威账（主机）：state + unlockedBy + revision。
        private readonly Dictionary<int, byte> doorStateById = new Dictionary<int, byte>();

        // Admission advances the mirror revision; native application can wait for this world's objects.
        private sealed class PendingDoorLockState
        {
            public int id, floor;
            public uint txn, epoch;
            public byte doorClass, lockMode, state, unlockedBy, revision;
            public Vector2 position;
            public float nextAttemptAt, expiresAt, backoff;
        }

        private readonly Dictionary<int, PendingDoorLockState> pendingDoorStates =
            new Dictionary<int, PendingDoorLockState>();

        private readonly Dictionary<int, object> doorObjectById = new Dictionary<int, object>();

        // 主机：已应用的请求（事务去重用的 `connection.environmentLedger` 之外，这里只排队）。
        private sealed class PendingDoorLockApply
        {
            public uint txn;
            public int id;
            public byte doorClass;
            public byte lockMode;
            public byte want;
            public int slot;
            public Vector2 position;
            public PeerHandle source;
            public EnvironmentTransactionLedger ledger;
            public uint epoch;
            public int floor;
            public float receivedAt;
        }

        private sealed class DoorStateApplyScopeCore
        {
            private bool applyingDoorState;

            public bool IsApplying { get { return applyingDoorState; } }
            public void BeginApply() { applyingDoorState = true; }
            public void EndApply() { applyingDoorState = false; }
        }

        private readonly DoorStateApplyScopeCore doorStateApplyScope = new DoorStateApplyScopeCore();
        private bool applyingDoorState { get { return doorStateApplyScope.IsApplying; } }

        // 诊断计数 + 节流日志。
        private long doorLockRequests, doorLockRejects;
        private long doorLockUnlocksApplied, doorLockRelocks, doorLockStatesSent;
        private long doorLockStatesReceived, doorLockLookupMisses;
        private long doorLockKeysCharged;

        // 旧开关仍控制鼠锁和撬锁同步；共享池激活时，普通钥匙的扣费和状态回放不可关闭。
        private static bool doorLockSyncEnabled = true;

        private bool SyncDoorMode(byte lockMode)
        {
            return SharedKeySettlement.UseAuthority(doorLockSyncEnabled, SharedKeysActive,
                lockMode == DoorLockWire.LockModeNormal);
        }

        private int LocalDoorSlot { get { return IsClient ? mySlot : 0; } }

        private void InstallDoorLockHooks(Harmony harmony)
        {
            InstallPressureDoorBindingHooks(harmony);
            InstallPressureDoorStateHooks(harmony);
            Type hooks = typeof(EtgMultiplayerPlugin);
            harmony.Patch(AccessTools.Method(typeof(DungeonDoorController), "OnExitRange", new[] { typeof(PlayerController) }),
                prefix: new HarmonyMethod(hooks.GetMethod("DoorLockExitRangePrefix")));
            harmony.Patch(AccessTools.Method(typeof(DungeonDoorController), "BecomeLockedDoor", Type.EmptyTypes),
                transpiler: new HarmonyMethod(hooks.GetMethod("DoorLockBuildTranspiler")));
            harmony.Patch(AccessTools.Method(typeof(DungeonDoorController), "Start"),
                postfix: new HarmonyMethod(hooks.GetMethod("DoorControllerStartPostfix")));
            harmony.Patch(AccessTools.Method(typeof(DungeonDoorController), "OnDestroy"),
                postfix: new HarmonyMethod(hooks.GetMethod("DoorControllerDestroyPostfix")));
            MethodInfo lockAwake = AccessTools.Method(typeof(InteractableLock), "Awake", Type.EmptyTypes);
            if (lockAwake != null)
                harmony.Patch(lockAwake, postfix: new HarmonyMethod(hooks.GetMethod("DoorLockAwakePostfix")));
            int applied = 0;
            MethodInfo doorInteract = AccessTools.Method(typeof(DungeonDoorController), "Interact",
                new Type[] { typeof(PlayerController) });
            if (doorInteract != null)
            {
                harmony.Patch(doorInteract, prefix: new HarmonyMethod(hooks.GetMethod("DoorLockInteractPrefix")));
                applied++;
            }
            MethodInfo doorUnlock = AccessTools.Method(typeof(DungeonDoorController), "Unlock", Type.EmptyTypes);
            if (doorUnlock != null)
            {
                harmony.Patch(doorUnlock,
                    prefix: new HarmonyMethod(hooks.GetMethod("DoorControllerUnlockPrefix")),
                    postfix: new HarmonyMethod(hooks.GetMethod("DoorLockUnlockedHookPostfix")));
                applied++;
            }
            MethodInfo doorBreak = AccessTools.Method(typeof(DungeonDoorController), "BreakLock", Type.EmptyTypes);
            if (doorBreak != null)
            {
                harmony.Patch(doorBreak,
                    prefix: new HarmonyMethod(hooks.GetMethod("DoorControllerBreakLockPrefix")),
                    postfix: new HarmonyMethod(hooks.GetMethod("DoorLockBustedHookPostfix")));
                applied++;
            }
            MethodInfo lockInteract = AccessTools.Method(typeof(InteractableLock), "Interact",
                new Type[] { typeof(PlayerController) });
            if (lockInteract != null)
            {
                harmony.Patch(lockInteract,
                    prefix: new HarmonyMethod(hooks.GetMethod("NativeLockInteractPrefix")),
                    postfix: new HarmonyMethod(hooks.GetMethod("NativeLockInteractPostfix")));
                applied++;
            }
            MethodInfo lockForce = AccessTools.Method(typeof(InteractableLock), "ForceUnlock", Type.EmptyTypes);
            if (lockForce != null)
            {
                harmony.Patch(lockForce,
                    prefix: new HarmonyMethod(hooks.GetMethod("InteractableLockForceUnlockPrefix")),
                    postfix: new HarmonyMethod(hooks.GetMethod("DoorLockUnlockedHookPostfix")));
                applied++;
            }
            MethodInfo lockBreak = AccessTools.Method(typeof(InteractableLock), "BreakLock", Type.EmptyTypes);
            if (lockBreak != null)
            {
                harmony.Patch(lockBreak,
                    prefix: new HarmonyMethod(hooks.GetMethod("InteractableLockBreakLockPrefix")),
                    postfix: new HarmonyMethod(hooks.GetMethod("DoorLockBustedHookPostfix")));
                applied++;
            }
            LogBoth("Door lock hooks applied (" + applied + "/6): one key opens the door for the whole party,"
                + " ordinary locks use the shared pool.");
        }

        public static void DoorControllerStartPostfix(DungeonDoorController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            plugin.doorLockState.doorControllers.Add(__instance);
            if (plugin.doorLockState.doorIndexDungeon != null && plugin.DoorInIndexScene(__instance))
                plugin.doorObjectById[plugin.DoorIdFor(DoorLockWire.ClassDoorController, 0, __instance.transform.position)] = __instance;
        }

        public static void DoorControllerDestroyPostfix(DungeonDoorController __instance)
        {
            if (Instance != null) Instance.doorLockState.doorControllers.Remove(__instance);
        }

        public static void DoorLockAwakePostfix(InteractableLock __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.doorLockState.doorIndexDungeon != null) plugin.IndexDoorLock(__instance);
        }

        // ------------------------------------------------------------------
        // 前置钩子：客户端不本地解锁，改成上行请求
        // ------------------------------------------------------------------
        // 两个类上各有一个 `Interact(PlayerController)`（`DungeonDoorController` 与 `InteractableLock`），
        // 它们共同的基类是 `BraveBehaviour`，两处复用此前缀的客户端分流。
        // 门被封印（`IsSealed`，Boss 门/单向门）与"锁已坏"都不属于本次裁定的范围：
        // 前者由 `EtgMultiplayerBossAssembly` 接管，后者本来就是终态。
        public static bool DoorLockInteractPrefix(BraveBehaviour __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__instance == null || __0 == null) return true;
            Component component = __instance as Component;
            if (component == null) return true;
            byte doorClass;
            byte lockMode;
            DungeonDoorController door = __instance as DungeonDoorController;
            if (door != null)
            {
                if (door.IsSealed || door.lockIsBusted || !door.isLocked) return true;
                doorClass = DoorLockWire.ClassDoorController;
                lockMode = DoorLockWire.LockModeNormal;
            }
            else
            {
                InteractableLock interactableLock = __instance as InteractableLock;
                if (interactableLock == null) return true;
                if (interactableLock.Suppress || interactableLock.IsBusted || !interactableLock.IsLocked) return true;
                // 只有 NORMAL（钥匙门）拦截原生改走 `WantKey`；Rat 锁（RESOURCEFUL_RAT / RAT_REWARD）
                // 若本地已知已开则由 `NativeLockInteractPrefix` 拦截避免二次扣费，其余放行原生完成个人扣费与解锁，
                // 再由 `NativeLockInteractPostfix` 事后上行 `WantUnlocked`；NPC_JAIL 走独立通道。
                if (interactableLock.lockMode != InteractableLock.InteractableLockMode.NORMAL) return true;
                doorClass = DoorLockWire.ClassInteractableLock;
                lockMode = DoorLockWire.LockModeNormal;
            }
            if (!DoorLockInterceptAllowed(plugin, __0)) return true;
            return plugin.TryInterceptDoorInteract(doorClass, lockMode, component.transform.position, __0, __instance);
        }

        public static bool NativeLockInteractPrefix(InteractableLock __instance, PlayerController __0,
            out bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            bool ratLock = __instance != null && DoorLockWire.IsRatLockMode((byte)__instance.lockMode);
            __state = plugin != null && plugin.sessionStarted && (!plugin.IsClient || ratLock)
                && !plugin.applyingDoorState && doorLockSyncEnabled
                && __instance != null && __instance.IsLocked && !__instance.IsBusted && !__instance.Suppress
                && (__instance.lockMode == InteractableLock.InteractableLockMode.NORMAL || ratLock)
                && __0 != null && gm != null && __0 == gm.PrimaryPlayer;
            if (__state && ratLock)
            {
                if (__instance.lockMode == InteractableLock.InteractableLockMode.RESOURCEFUL_RAT
                    && __0.passiveItems != null)
                {
                    for (int i = 0; i < __0.passiveItems.Count; i++)
                    {
                        SpecialKeyItem specialKey = __0.passiveItems[i] as SpecialKeyItem;
                        if (specialKey != null
                            && specialKey.keyType == SpecialKeyItem.SpecialKeyType.RESOURCEFUL_RAT_LAIR)
                        {
                            plugin.doorLockState.ratLairSpecialKeyItemId = specialKey.PickupObjectId;
                            break;
                        }
                    }
                }
                int id = plugin.DoorIdFor(DoorLockWire.ClassInteractableLock, (byte)__instance.lockMode,
                    __instance.transform.position);
                byte known;
                if (id > 0 && plugin.doorStateById.TryGetValue(id, out known) && known != DoorLockWire.StateLocked)
                {
                    plugin.doorLockState.doorLockStateDuplicates++;
                    __state = false;
                    return false;
                }
            }
            bool native = DoorLockInteractPrefix(__instance, __0);
            if (!native) __state = false;
            return native;
        }

        public static void NativeLockInteractPostfix(InteractableLock __instance, bool __state)
        {
            // Native Interact spends the key and clears IsLocked without calling ForceUnlock.
            if (!__state || __instance == null || __instance.IsLocked || __instance.IsBusted) return;
            EtgMultiplayerPlugin plugin = Instance;
            bool ratLock = DoorLockWire.IsRatLockMode((byte)__instance.lockMode);
            if (plugin == null || (plugin.IsClient && !ratLock)) return;
            DoorLockUnlockedPostfix(__instance);
        }

        // 前缀共用的门禁：只有"会话中 + 客户端 + 非回放 + 本端玩家 + 手上有钥匙"才拦。
        private static bool DoorLockInterceptAllowed(EtgMultiplayerPlugin plugin, PlayerController interactor)
        {
            return plugin != null && plugin.SharedKeysActive && !plugin.applyingDoorState
                && GameManager.HasInstance && interactor == GameManager.Instance.PrimaryPlayer
                && interactor.carriedConsumables != null;
        }

        private bool TryInterceptDoorInteract(byte doorClass, byte lockMode, Vector2 position,
            PlayerController interactor, object target)
        {
            if (!IsSharedKeyEntranceLock(target) && interactor.carriedConsumables.KeyBullets <= 0
                && !interactor.carriedConsumables.InfiniteKeys) return true; // Native no-key animation.
            int id = DoorIdFor(doorClass, lockMode, position);
            if (id <= 0) return false;
            byte known;
            if (doorStateById.TryGetValue(id, out known) && known != DoorLockWire.StateLocked)
            {
                doorLockState.doorLockStateDuplicates++;
                return false;
            }
            if (IsClient)
            {
                SendDoorLockRequest(doorClass, lockMode, DoorLockWire.WantKey, id, position);
                return false;
            }
            if (TryOpenSharedKeyLock(target, 0, id))
            {
                doorLockUnlocksApplied++;
                PublishDoorState(doorClass, lockMode, DoorLockWire.StateUnlocked, id, position, 0, 0u, 0);
                return false;
            }
            return true;
        }

        public static bool DoorControllerUnlockPrefix(DungeonDoorController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.IsClient || plugin.applyingDoorState) return true;
            if (!doorLockSyncEnabled || __instance == null || !__instance.isLocked) return true;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.IsLoadingLevel || Dungeon.IsGenerating) return true;
            return !plugin.PublishLocalDoorChange(__instance, DoorLockWire.StateUnlocked);
        }

        public static bool DoorControllerBreakLockPrefix(DungeonDoorController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.IsClient || plugin.applyingDoorState) return true;
            if (!doorLockSyncEnabled || __instance == null || !__instance.isLocked) return true;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.IsLoadingLevel || Dungeon.IsGenerating) return true;
            return !plugin.PublishLocalDoorChange(__instance, DoorLockWire.StateBusted);
        }

        public static bool InteractableLockForceUnlockPrefix(InteractableLock __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.IsClient || plugin.applyingDoorState) return true;
            if (!doorLockSyncEnabled || __instance == null || !__instance.IsLocked || __instance.IsBusted) return true;
            if (!DoorLockWire.IsSyncedLockMode((byte)__instance.lockMode)) return true;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.IsLoadingLevel || Dungeon.IsGenerating) return true;
            return !plugin.PublishLocalDoorChange(__instance, DoorLockWire.StateUnlocked);
        }

        public static bool InteractableLockBreakLockPrefix(InteractableLock __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.IsClient || plugin.applyingDoorState) return true;
            if (!doorLockSyncEnabled || __instance == null || !__instance.IsLocked || __instance.IsBusted) return true;
            if (__instance.lockMode != InteractableLock.InteractableLockMode.NORMAL) return true;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.IsLoadingLevel || Dungeon.IsGenerating) return true;
            return !plugin.PublishLocalDoorChange(__instance, DoorLockWire.StateBusted);
        }

        public static void DoorLockUnlockedHookPostfix(BraveBehaviour __instance, bool __runOriginal)
        {
            if (!__runOriginal) return;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.IsClient) return;
            DoorLockUnlockedPostfix(__instance);
        }

        public static void DoorLockBustedHookPostfix(BraveBehaviour __instance, bool __runOriginal)
        {
            if (!__runOriginal) return;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.IsClient) return;
            DoorLockBustedPostfix(__instance);
        }

        public static void DoorLockUnlockedPostfix(BraveBehaviour __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.applyingDoorState) return;
            if (!doorLockSyncEnabled || __instance == null) return;
            plugin.PublishLocalDoorChange(__instance, DoorLockWire.StateUnlocked);
        }

        public static void DoorLockBustedPostfix(BraveBehaviour __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.applyingDoorState) return;
            if (!doorLockSyncEnabled || __instance == null) return;
            plugin.PublishLocalDoorChange(__instance, DoorLockWire.StateBusted);
        }

        // 本端刚解锁/撬坏一扇门（主机自己开的，或客户端用撬锁工具开的）。
        // 主机：直接广播权威状态；客户端：上行一条"我这边已经是这个状态"的请求。
        private bool PublishLocalDoorChange(object target, byte state)
        {
            byte doorClass;
            byte lockMode;
            Vector2 position;
            if (!DescribeDoor(target, out doorClass, out lockMode, out position)) return false;
            int id = DoorIdFor(doorClass, lockMode, position);
            if (id <= 0) return false;
            if (IsClient)
            {
                SendDoorLockRequest(doorClass, lockMode,
                    state == DoorLockWire.StateBusted ? DoorLockWire.WantBusted : DoorLockWire.WantUnlocked, id, position);
                return true;
            }
            if (state == DoorLockWire.StateBusted) doorLockState.doorLockBustedApplied++;
            else doorLockUnlocksApplied++;
            byte unlockedBy = state == DoorLockWire.StateUnlocked ? (byte)LocalDoorSlot : DoorLockWire.NoUnlocker;
            PublishDoorState(doorClass, lockMode, state, id, position, unlockedBy, 0u, 0);
            return true;
        }

        private bool DescribeDoor(object target, out byte doorClass, out byte lockMode, out Vector2 position)
        {
            doorClass = 0;
            lockMode = 0;
            position = Vector2.zero;
            DungeonDoorController door = target as DungeonDoorController;
            if (door != null)
            {
                doorClass = DoorLockWire.ClassDoorController;
                position = door.transform.position;
                return true;
            }
            InteractableLock interactableLock = target as InteractableLock;
            if (interactableLock != null)
            {
                doorClass = DoorLockWire.ClassInteractableLock;
                lockMode = (byte)interactableLock.lockMode;
                position = interactableLock.transform.position;
                return true;
            }
            return false;
        }

        // 门 id：四端一致（层生成数据相同），用类别 + 锁模式 + 房间基准格 + 位置*2 混入。
        private int DoorIdFor(byte doorClass, byte lockMode, Vector2 position)
        {
            RoomHandler room = position.GetAbsoluteRoom();
            IntVector2 origin = room != null ? room.area.basePosition : IntVector2.Zero;
            return DoorLockWire.ComputeDoorId(doorClass, lockMode, origin.x, origin.y,
                Mathf.RoundToInt(position.x * 2f), Mathf.RoundToInt(position.y * 2f));
        }

        // ------------------------------------------------------------------
        // 客户端：请求 / 重发 / 兜底
        // ------------------------------------------------------------------
        private void SendDoorLockRequest(byte doorClass, byte lockMode, byte want, int id, Vector2 position)
        {
            if (!IsClient || !HasManualPeer || id <= 0) return;
            // 事务号与 0x7D 共用同一命名空间（`environmentRequestCounter`），因此主机的
            // `connection.environmentLedger` 可以原样用来做重包去重，不需要第二本台账。
            uint txn = ResolveEnvironmentTransaction();
            // 同一扇门已经有一条未确认的"按交互键"请求时，不重复取号：重发走同一条。
            for (int i = 0; i < doorLockState.pendingDoorRequests.Count; i++)
            {
                PendingDoorLockRequest existing = doorLockState.pendingDoorRequests[i];
                if (existing.id != id || existing.want != want) continue;
                float now0 = Time.unscaledTime;
                if (want == DoorLockWire.WantKey && now0 - existing.firstSentAt >= DoorLockTotalTimeout) return;
                if (now0 - existing.firstSentAt < DoorLockTotalTimeout)
                {
                    existing.nextRetryAt = now0 + DoorLockRetryInterval;
                    doorLockState.doorLockRequestRetries++;
                    SendWorldPacket(BuildDoorRequest(existing.txn, existing.id, existing.doorClass, existing.lockMode,
                        existing.want, existing.position), manualPeer);
                    return;
                }
            }
            PendingDoorLockRequest pending = new PendingDoorLockRequest();
            pending.txn = txn;
            pending.id = id;
            pending.doorClass = doorClass;
            pending.lockMode = lockMode;
            pending.want = want;
            pending.position = position;
            pending.firstSentAt = Time.unscaledTime;
            pending.nextRetryAt = pending.firstSentAt + DoorLockRetryInterval;
            pending.attempts = 1;
            doorLockState.pendingDoorRequests.Add(pending);
            doorLockState.pendingDoorRequestsByTxn[txn] = pending;
            doorLockRequests++;
            SendWorldPacket(BuildDoorRequest(txn, id, doorClass, lockMode, want, position), manualPeer);
            DoorLog("request", "DOOR: request sent key=" + id + " want=" + want + " class=" + doorClass
                + " txn=" + txn + " at " + position);
        }

        private byte[] BuildDoorRequest(uint txn, int id, byte doorClass, byte lockMode, byte want, Vector2 position)
        {
            byte[] packet = DoorLockWire.BuildRequest(txn, mySlot, doorClass, id, position.x, position.y, lockMode);
            packet[DoorLockWire.WantOffset] = want;
            return packet;
        }

        private void TickDoorLockRequests()
        {
            if (doorLockState.pendingDoorRequests.Count == 0) return;
            float now = Time.unscaledTime;
            for (int i = doorLockState.pendingDoorRequests.Count - 1; i >= 0; i--)
            {
                PendingDoorLockRequest pending = doorLockState.pendingDoorRequests[i];
                if (pending.want != DoorLockWire.WantKey && pendingDoorStates.ContainsKey(pending.id)) continue;
                if (now - pending.firstSentAt >= DoorLockTotalTimeout)
                {
                    doorLockState.pendingDoorRequests.RemoveAt(i);
                    doorLockState.pendingDoorRequestsByTxn.Remove(pending.txn);
                    doorLockState.doorLockRequestExpired++;
                    if (pending.want == DoorLockWire.WantKey)
                    {
                        DoorLog("expired", "DOOR: request expired key=" + pending.id + " txn=" + pending.txn
                            + " -> awaiting authoritative state");
                    }
                    else if (pending.want == DoorLockWire.WantUnlocked
                        && pending.doorClass == DoorLockWire.ClassInteractableLock
                        && DoorLockWire.IsRatLockMode(pending.lockMode))
                    {
                        DoorLog("expired", "DOOR: rat lock request expired key=" + pending.id + " txn=" + pending.txn
                            + " -> relocking locally");
                        TryRelockRatDoor(pending.id, pending.doorClass, pending.lockMode, pending.position,
                            pending.txn, 0);
                    }
                    else
                    {
                        DoorLog("expired", "DOOR: state request expired key=" + pending.id + " want="
                            + pending.want + " txn=" + pending.txn);
                    }
                    continue;
                }
                if (now < pending.nextRetryAt) continue;
                float backoff = Mathf.Min(1.6f, DoorLockRetryInterval * Mathf.Pow(1.6f, pending.attempts - 1));
                pending.nextRetryAt = now + backoff;
                pending.attempts++;
                doorLockState.doorLockRequestRetries++;
                SendWorldPacket(BuildDoorRequest(pending.txn, pending.id, pending.doorClass, pending.lockMode,
                    pending.want, pending.position), manualPeer);
            }
        }

        // ------------------------------------------------------------------
        // 主机：请求入口 + 每帧应用
        // ------------------------------------------------------------------
        private void HandleDoorLockRequest(byte[] packet, Peer connection)
        {
            if (IsClient || !hosting || connection == null) return;
            int slot = connection.assignedSlot;
            if (slot <= 0 || slot > MaxPeers) return;
            uint txn;
            byte slotClaim, doorClass, lockMode;
            int id;
            float x, y;
            if (!DoorLockWire.ReadRequest(packet, out txn, out slotClaim, out doorClass, out id, out x, out y,
                out lockMode)) return;
            byte want = packet[DoorLockWire.WantOffset];
            if (want > DoorLockWire.WantBusted || !SyncDoorMode(lockMode)
                || (!doorLockSyncEnabled && want != DoorLockWire.WantKey)) return;
            doorLockRequests++;
            Vector2 position = new Vector2(x, y);
            // 与 0x7D 共用一本每连接台账：重发的请求只被回答一次，绝不重复解锁。
            // 台账窗口只有 64 条，一条**晚到的重发**可能已经被它忘掉（`IsNew` 为假、`StatusOf` 未知）：
            // 那一支**照常应用**而不是丢包 —— 门的解锁是幂等的（`Unlock()` 自己判 `!isLocked` 就返回，
            // `BreakLock()` 判 `lockIsBusted`），再应用一次只是把权威状态重播一遍，比"静默丢掉、
            // 让请求者超时退回本地语义"安全得多。
            EnvironmentTransactionLedger ledger = connection.environmentLedger;
            if (ledger != null && !ledger.IsNew(txn))
            {
                byte known = ledger.StatusOf(txn);
                if (known != TransactionLedger.Unknown)
                {
                    doorLockState.doorLockDuplicates++;
                    foreach (PendingDoorLockApply queued in doorLockState.pendingDoorApplies)
                        if (queued.ledger == ledger && queued.txn == txn) return;
                    // 重发的请求：把**当前**权威状态再回一条给这个请求者（那正是它的重发在等的东西）。
                    // 仅对先前已判定为鼠锁白付退款（门已开）或鼠锁被拒退款（门仍锁）的事务补带 StateFlagRefund，
                    // 避免首开者或状态已转开后的被拒请求重发误触退款，同时让丢包的退款单播可随重发补发。
                    byte doorState;
                    bool hasDoorState = doorStateById.TryGetValue(id, out doorState);
                    bool ratWantUnlocked = want == DoorLockWire.WantUnlocked
                        && doorClass == DoorLockWire.ClassInteractableLock
                        && DoorLockWire.IsRatLockMode(lockMode);
                    byte flags = ratWantUnlocked
                        && ((known == DoorLockLedgerRefund && hasDoorState && doorState == DoorLockWire.StateUnlocked)
                            || (known == DoorLockLedgerRejected
                                && (!hasDoorState || doorState == DoorLockWire.StateLocked)))
                        ? DoorLockWire.StateFlagRefund : (byte)0;
                    SendDoorStateTo(connection.handle, doorClass, lockMode, id, position, txn, flags);
                    return;
                }
            }
            if (ledger != null) ledger.Admit(txn, TransactionLedger.Accepted);
            if (doorLockState.pendingDoorApplies.Count >= DoorLockQueueLimit)
            {
                doorLockState.doorLockQueueDrops++;
                byte rejectFlags = RatRejectRefundFlags(want, doorClass, lockMode, id, txn, ledger);
                SendDoorStateTo(connection.handle, doorClass, lockMode, id, position, txn, rejectFlags);
                return;
            }
            PendingDoorLockApply pending = new PendingDoorLockApply();
            pending.txn = txn;
            pending.id = id;
            pending.doorClass = doorClass;
            pending.lockMode = lockMode;
            pending.want = want;
            pending.slot = slot;
            pending.position = position;
            pending.source = connection.handle;
            pending.ledger = ledger;
            pending.epoch = sessionEpoch;
            pending.floor = hostFloorCounter;
            pending.receivedAt = Time.unscaledTime;
            doorLockState.pendingDoorApplies.Add(pending);
        }

        private void TickDoorLockApplies()
        {
            for (int budget = 0; budget < DoorLockAppliesPerFrame; budget++)
            {
                if (doorLockState.pendingDoorApplies.Count == 0) return;
                if (doorLockState.doorApplyCursor >= doorLockState.pendingDoorApplies.Count) doorLockState.doorApplyCursor = 0;
                PendingDoorLockApply pending = doorLockState.pendingDoorApplies[doorLockState.doorApplyCursor];
                doorLockState.pendingDoorApplies.RemoveAt(doorLockState.doorApplyCursor);
                if (doorLockState.doorApplyCursor >= doorLockState.pendingDoorApplies.Count) doorLockState.doorApplyCursor = 0;
                ApplyDoorLockRequest(pending);
            }
        }

        private void ApplyDoorLockRequest(PendingDoorLockApply pending)
        {
            // 换层/重连隔离：排队期间换了层或换了会话世代 ⇒ 丢弃（门的实例已经换了一批）。
            if (pending.epoch != sessionEpoch || pending.floor != hostFloorCounter)
            {
                doorLockRejects++;
                return;
            }
            object target;
            if (!TryResolveDoorObject(pending.doorClass, pending.lockMode, pending.id, pending.position, out target))
            {
                doorLockLookupMisses++;
                byte rejectFlags = RatRejectRefundFlags(pending.want, pending.doorClass, pending.lockMode,
                    pending.id, pending.txn, pending.ledger);
                SendDoorStateTo(pending.source, pending.doorClass, pending.lockMode, pending.id, pending.position,
                    pending.txn, rejectFlags);
                return;
            }
            // 请求者必须真的在门旁（与翻桌请求同一口径：主机没有远端玩家的碰撞体，只能查距离）。
            Vector2 requester;
            if (!TryCoopPosition(pending.slot, out requester))
            {
                doorLockRejects++;
                DoorLog("range", "DOOR: request refused, requester slot=" + pending.slot + " has no position key="
                    + pending.id);
                byte rejectFlags = RatRejectRefundFlags(pending.want, pending.doorClass, pending.lockMode,
                    pending.id, pending.txn, pending.ledger);
                SendDoorStateTo(pending.source, pending.doorClass, pending.lockMode, pending.id, pending.position,
                    pending.txn, rejectFlags);
                return;
            }
            Vector2 centre = DoorCentre(target, pending.position);
            if ((requester - centre).sqrMagnitude > DoorLockInteractRange * DoorLockInteractRange)
            {
                doorLockRejects++;
                DoorLog("range", "DOOR: request refused, requester out of range key=" + pending.id + " slot="
                    + pending.slot + " d2=" + (requester - centre).sqrMagnitude);
                byte rejectFlags = RatRejectRefundFlags(pending.want, pending.doorClass, pending.lockMode,
                    pending.id, pending.txn, pending.ledger);
                SendDoorStateTo(pending.source, pending.doorClass, pending.lockMode, pending.id, pending.position,
                    pending.txn, rejectFlags);
                return;
            }
            bool locked = DoorIsLocked(target);
            bool busted = DoorIsBusted(target);
            bool paidRequest = pending.want == DoorLockWire.WantKey;
            if (pending.want == DoorLockWire.WantBusted)
            {
                if (!locked && !busted)
                {
                    doorLockRejects++;
                    byte knownUnlocked;
                    if (!doorStateById.TryGetValue(pending.id, out knownUnlocked) || knownUnlocked == DoorLockWire.StateLocked)
                        doorStateById[pending.id] = DoorLockWire.StateUnlocked;
                    SendDoorStateTo(pending.source, pending.doorClass, pending.lockMode, pending.id, centre, pending.txn, 0);
                    return;
                }
                if (!busted)
                {
                    doorStateApplyScope.BeginApply();
                    try { BreakDoorLock(target); }
                    catch (Exception error) { LogBoth("Door lock bust apply failed: " + error.Message); }
                    finally { doorStateApplyScope.EndApply(); }
                }
            }
            // WantKey / WantUnlocked：都要把门打开。已经开着或锁已撬坏时不再执行 UnlockDoor，只回当前状态。
            // 鼠锁由客机先走原生扣费再上行 WantUnlocked，若门已开或已撬坏则单播带 StateFlagRefund 通知其退款。
            else if (!locked || busted)
            {
                if (busted)
                {
                    doorLockRejects++;
                    doorStateById[pending.id] = DoorLockWire.StateBusted;
                }
                else
                {
                    doorLockState.doorLockStateDuplicates++;
                }
                byte flags = pending.want == DoorLockWire.WantUnlocked
                    && pending.slot != 0
                    && pending.doorClass == DoorLockWire.ClassInteractableLock
                    && DoorLockWire.IsRatLockMode(pending.lockMode)
                    ? DoorLockWire.StateFlagRefund : (byte)0;
                if (flags != 0 && pending.ledger != null)
                    pending.ledger.Update(pending.txn, DoorLockLedgerRefund);
                byte knownState;
                if (!busted && (!doorStateById.TryGetValue(pending.id, out knownState)
                    || knownState == DoorLockWire.StateLocked))
                {
                    doorStateById[pending.id] = DoorLockWire.StateUnlocked;
                }
                SendDoorStateTo(pending.source, pending.doorClass, pending.lockMode, pending.id, centre, pending.txn,
                    flags);
                return;
            }
            else if (!paidRequest)
            {
                // Rat keys and lockpick effects retain their existing native path.
                doorStateApplyScope.BeginApply();
                try { UnlockDoor(target); }
                catch (Exception error) { LogBoth("Door lock apply failed: " + error.Message); }
                finally { doorStateApplyScope.EndApply(); }
            }
            else if (pending.lockMode != DoorLockWire.LockModeNormal
                || !TryOpenSharedKeyLock(target, pending.slot, pending.id))
            {
                doorLockRejects++;
                SendDoorStateTo(pending.source, pending.doorClass, pending.lockMode, pending.id, centre, pending.txn, 0);
                return;
            }
            if (!paidRequest && !busted)
            {
                busted = DoorIsBusted(target);
                if (busted) doorLockState.doorLockBustedApplied++;
                else if (DoorIsLocked(target))
                {
                    doorLockRejects++;
                    doorStateById[pending.id] = DoorLockWire.StateLocked;
                    doorLockState.doorUnlockerById[pending.id] = DoorLockWire.NoUnlocker;
                    if (!doorLockState.doorRevisionById.ContainsKey(pending.id))
                        doorLockState.doorRevisionById[pending.id] = 1;
                    byte flags = RatRejectRefundFlags(pending.want, pending.doorClass, pending.lockMode,
                        pending.id, pending.txn, pending.ledger);
                    SendDoorStateTo(pending.source, pending.doorClass, pending.lockMode, pending.id, centre, pending.txn, flags);
                    return;
                }
            }
            if (!busted) doorLockUnlocksApplied++;
            byte state = busted ? DoorLockWire.StateBusted : DoorLockWire.StateUnlocked;
            byte unlockedBy = paidRequest ? (byte)pending.slot : DoorLockWire.NoUnlocker;
            PublishDoorState(pending.doorClass, pending.lockMode, state, pending.id, centre,
                unlockedBy, pending.txn, pending.slot);
        }

        // ------------------------------------------------------------------
        // 权威状态的落地（主机广播 / 客户端应用）
        // ------------------------------------------------------------------
        private void PublishDoorState(byte doorClass, byte lockMode, byte state, int id, Vector2 position,
            byte unlockedBy, uint txn, int actorSlot)
        {
            byte revision;
            if (doorLockState.doorRevisionById.TryGetValue(id, out revision)) revision = (byte)(revision + 1);
            else revision = 1;
            if (revision == 0) revision = 1;
            doorLockState.doorRevisionById[id] = revision;
            doorStateById[id] = state;
            doorLockState.doorUnlockerById[id] = unlockedBy;
            byte[] packet = DoorLockWire.BuildState(doorClass, state, id, txn, position.x, position.y, unlockedBy,
                lockMode, revision);
            doorLockStatesSent++;
            if (verboseLogs || txn != 0 || state != DoorLockWire.StateLocked)
                LogBoth(DoorLockWire.Describe(id, state, unlockedBy, 1 + (peers != null ? peers.Count : 0), doorClass, lockMode,
                    "txn=" + txn + " by=" + actorSlot + " rev=" + revision + " pos=" + position));
            BroadcastWorldPacket(packet);
        }

        private void SendDoorStateTo(PeerHandle target, byte doorClass, byte lockMode, int id, Vector2 position,
            uint txn, byte flags = 0)
        {
            byte state, unlockedBy, revision;
            if (!doorStateById.TryGetValue(id, out state)) state = DoorLockWire.StateLocked;
            if (!doorLockState.doorUnlockerById.TryGetValue(id, out unlockedBy)) unlockedBy = DoorLockWire.NoUnlocker;
            if (!doorLockState.doorRevisionById.TryGetValue(id, out revision)) revision = 1;
            if (revision == 0) revision = 1;
            byte[] packet = DoorLockWire.BuildState(doorClass, state, id, txn, position.x, position.y, unlockedBy,
                lockMode, revision, flags);
            doorLockStatesSent++;
            if (verboseLogs || txn != 0 || state != DoorLockWire.StateLocked)
                LogBoth(DoorLockWire.Describe(id, state, unlockedBy, 2, doorClass, lockMode,
                    "txn=" + txn + " direct=1 rev=" + revision + (flags != 0 ? " flags=" + flags : "")));
            SendWorldPacket(packet, target);
        }

        private void HandleDoorLockState(byte[] packet)
        {
            if (!IsClient || !sessionStarted) return;
            byte doorClass, state, unlockedBy, lockMode, revision, flags;
            int id;
            uint txn;
            float x, y;
            if (!DoorLockWire.ReadState(packet, out doorClass, out state, out id, out txn, out x, out y,
                out unlockedBy, out lockMode, out revision, out flags) || !SyncDoorMode(lockMode)) return;
            // 鼠锁 LOCKED：txn == 0 为周期性快照，维持 #1495 忽略策略；txn != 0 且匹配本机在途
            // WantUnlocked 请求时为主机明确拒绝，回锁并按退款标记退回钥匙，不污染 revision。
            if (state == DoorLockWire.StateLocked
                && doorClass == DoorLockWire.ClassInteractableLock
                && DoorLockWire.IsRatLockMode(lockMode))
            {
                if (txn == 0u) return;
                PendingDoorLockRequest matchedPending;
                if (doorLockState.pendingDoorRequestsByTxn.TryGetValue(txn, out matchedPending)
                    && matchedPending.id == id && matchedPending.want == DoorLockWire.WantUnlocked)
                {
                    if ((flags & DoorLockWire.StateFlagRefund) != 0)
                        TryRefundRatKey(id, txn, lockMode);
                    else
                    {
                        doorLockState.pendingDoorRequests.Remove(matchedPending);
                        doorLockState.pendingDoorRequestsByTxn.Remove(txn);
                        ratRefundPendingById.Remove(id);
                    }
                    doorLockStatesReceived++;
                    byte currentState;
                    if (!doorStateById.TryGetValue(id, out currentState) || currentState == DoorLockWire.StateLocked)
                        TryRelockRatDoor(id, doorClass, lockMode, new Vector2(x, y), txn, revision);
                    return;
                }
                if ((flags & DoorLockWire.StateFlagRefund) != 0)
                    TryRefundRatKey(id, txn, lockMode);
                return;
            }
            // 白付退款：即使本端已先收到开门广播（revision 已等于或高于此包），针对本机在途 WantUnlocked
            // 的单播退款标记仍须消费一次并退款。
            if (state == DoorLockWire.StateUnlocked
                && (flags & DoorLockWire.StateFlagRefund) != 0
                && unlockedBy != (byte)LocalDoorSlot
                && doorClass == DoorLockWire.ClassInteractableLock
                && DoorLockWire.IsRatLockMode(lockMode))
            {
                TryRefundRatKey(id, txn, lockMode);
            }
            bool matchedRefused = false;
            if (state == DoorLockWire.StateLocked && lockMode == DoorLockWire.LockModeNormal && txn != 0u)
            {
                PendingDoorLockRequest refusedRequest;
                if (doorLockState.pendingDoorRequestsByTxn.TryGetValue(txn, out refusedRequest)
                    && refusedRequest.id == id && refusedRequest.doorClass == doorClass && refusedRequest.lockMode == lockMode)
                {
                    doorLockState.pendingDoorRequests.Remove(refusedRequest);
                    doorLockState.pendingDoorRequestsByTxn.Remove(txn);
                    if (refusedRequest.want != DoorLockWire.WantKey) matchedRefused = true;
                }
            }
            byte known;
            bool seen = doorLockState.doorRevisionById.TryGetValue(id, out known);
            if (seen && DoorLockWire.IsNewerRevision(known, revision)) return;
            if (!(matchedRefused && (!seen || revision == known)) && seen && !DoorLockWire.IsNewerRevision(revision, known)
                && (revision != known || !doorLockState.expiredDoorStates.Contains(id)
                    || doorStateById[id] != state || doorLockState.doorUnlockerById[id] != unlockedBy)) return;
            if (lockMode == DoorLockWire.LockModeNormal && state != DoorLockWire.StateLocked)
            {
                for (int index = doorLockState.pendingDoorRequests.Count - 1; index >= 0; index--)
                {
                    PendingDoorLockRequest request = doorLockState.pendingDoorRequests[index];
                    if (request.id != id || request.doorClass != doorClass || request.lockMode != lockMode
                        || request.want != DoorLockWire.WantKey) continue;
                    doorLockState.pendingDoorRequests.RemoveAt(index);
                    doorLockState.pendingDoorRequestsByTxn.Remove(request.txn);
                }
            }
            bool queued = pendingDoorStates.ContainsKey(id);
            if (!queued && pendingDoorStates.Count >= DoorLockQueueLimit)
            {
                doorLockState.doorLockQueueDrops++;
                return;
            }
            doorLockState.doorRevisionById[id] = revision;
            doorStateById[id] = state;
            doorLockState.doorUnlockerById[id] = unlockedBy;
            doorLockState.expiredDoorStates.Remove(id);
            doorLockStatesReceived++;
            PendingDoorLockState pending = new PendingDoorLockState();
            pending.id = id;
            pending.txn = txn;
            pending.doorClass = doorClass;
            pending.lockMode = lockMode;
            pending.state = state;
            pending.unlockedBy = unlockedBy;
            pending.revision = revision;
            pending.position = new Vector2(x, y);
            pending.epoch = sessionEpoch;
            pending.floor = myFloor;
            pending.expiresAt = Time.unscaledTime + DoorStateLifetime;
            pending.backoff = DoorLockRetryInterval;
            pendingDoorStates[id] = pending;
            if (!queued) doorLockState.doorStateOrder.Add(id);
            if (TryApplyDoorState(pending))
            {
                pendingDoorStates.Remove(id);
                doorLockState.doorStateOrder.Remove(id);
            }
            else doorLockState.doorStateDrainAt = Math.Min(doorLockState.doorStateDrainAt, pending.nextAttemptAt);
        }

        private bool DoorLockSceneReady()
        {
            if (generationAssemblyOpen || currentFloorDescriptor == null || IsHostOrClientLoading()
                || Dungeon.IsGenerating) return false;
            if (currentFloorDescriptor.epoch != sessionEpoch
                || currentFloorDescriptor.generation != (IsClient ? myFloor : hostFloorCounter)) return false;
            if (IsClient && (pendingStartSeen || followLoadTimer >= 0f
                || clientLoadingFloor != null || lastFollowedFloor != myFloor)) return false;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.IsFoyer || gm.Dungeon == null || gm.Dungeon.data == null) return false;
            PlayerController player = gm.PrimaryPlayer;
            GameLevelDefinition definition = gm.GetLastLoadedLevelDefinition();
            // Input locks after loading (downed, dialogue) do not invalidate this world's door objects.
            return definition != null && definition.dungeonSceneName == currentFloorDescriptor.scene
                && player != null && player.specRigidbody != null && player.CurrentRoom != null
                && gm.Dungeon.data.rooms.Contains(player.CurrentRoom);
        }

        private bool TryApplyDoorState(PendingDoorLockState pending)
        {
            if (pending.epoch != sessionEpoch || pending.floor != myFloor) return true;
            if (!DoorLockSceneReady()) return false;
            int id = pending.id;
            uint txn = pending.txn;
            byte doorClass = pending.doorClass, lockMode = pending.lockMode;
            byte state = pending.state, unlockedBy = pending.unlockedBy, revision = pending.revision;
            Vector2 position = pending.position;
            int ends = 1;
            object target;
            pending.nextAttemptAt = Time.unscaledTime + pending.backoff;
            pending.backoff = Math.Min(1.6f, pending.backoff * 2f);
            if (!TryResolveDoorObject(doorClass, lockMode, id, position, out target))
            {
                doorLockLookupMisses++;
                DoorLog("state-unresolved", DoorLockWire.Describe(id, state, unlockedBy, ends, doorClass, lockMode,
                    "txn=" + txn + " unresolved=1 epoch=" + pending.epoch + " floor=" + pending.floor
                    + " rev=" + revision + " pending=" + pendingDoorStates.Count + DoorMissDetails(doorClass, position)));
                return false;
            }
            if (state != DoorLockWire.StateLocked)
            {
                // 权威状态已到 ⇒ 这条门的未确认请求都作废（别人的解锁也是对本次交互的权威回答）。
                // 鼠锁客机先付再发 WantUnlocked：他人广播常先于主机单播退款到达，记住本机事务以便退款包到达时核对。
                PendingDoorLockRequest request = TakePendingDoorRequest(id);
                if (request != null && state == DoorLockWire.StateUnlocked && unlockedBy != (byte)LocalDoorSlot
                    && request.want == DoorLockWire.WantUnlocked
                    && doorClass == DoorLockWire.ClassInteractableLock
                    && DoorLockWire.IsRatLockMode(lockMode))
                {
                    ratRefundPendingById[id] = request.txn;
                }
            }
            doorStateApplyScope.BeginApply();
            try
            {
                if (state == DoorLockWire.StateUnlocked)
                {
                    if (DoorIsBusted(target)) RelockDoor(target, forUnlock: true);
                    if (DoorIsLocked(target)) UnlockDoor(target);
                }
                else
                {
                    // 原生 Update 在坏锁分支会直接使用动画器，先恢复完整锁具。
                    DungeonDoorController door = target as DungeonDoorController;
                    bool busted = state == DoorLockWire.StateBusted;
                    if (!DoorIsLocked(target) || (!busted && DoorIsBusted(target))
                        || (door != null && (door.LockAnimator == null || door.ChainsAnimator == null)))
                    {
                        if (!RelockDoor(target)) return false;
                        if (!busted)
                        {
                            doorLockRelocks++;
                            DoorLog("relock", "DOOR: relock by authority key=" + id + " class=" + doorClass
                                + " rev=" + revision);
                        }
                    }
                    if (busted && !DoorIsBusted(target)) BreakDoorLock(target);
                }
            }
            catch (Exception error)
            {
                DoorLog("state-failed", "Door state apply failed: " + error.Message);
                return false;
            }
            finally { doorStateApplyScope.EndApply(); }
            if (verboseLogs || txn != 0 || state != DoorLockWire.StateLocked)
                LogBoth(DoorLockWire.Describe(id, state, unlockedBy, ends, doorClass, lockMode,
                    "txn=" + txn + " rev=" + revision + " pos=" + position
                    + " epoch=" + pending.epoch + " floor=" + pending.floor));
            return true;
        }

        private void DrainDoorStates(bool sceneReady = true)
        {
            float now = Time.unscaledTime;
            bool becameReady = sceneReady && !doorLockState.doorStateDrainReady;
            doorLockState.doorStateDrainReady = sceneReady;
            if (doorLockState.doorStateOrder.Count == 0 || (!becameReady && now < doorLockState.doorStateDrainAt)) return;
            int budget = Math.Min(DoorLockAppliesPerFrame, doorLockState.doorStateOrder.Count);
            doorLockState.doorStateDrainAt = float.PositiveInfinity;
            int index = 0;
            while (index < doorLockState.doorStateOrder.Count)
            {
                int id = doorLockState.doorStateOrder[index];
                PendingDoorLockState pending;
                if (!pendingDoorStates.TryGetValue(id, out pending))
                {
                    doorLockState.doorStateOrder.RemoveAt(index);
                    continue;
                }
                bool current = pending.epoch == sessionEpoch && pending.floor == myFloor;
                bool remove = !current || now >= pending.expiresAt;
                if (remove && current) doorLockState.expiredDoorStates.Add(id);
                if (!remove && sceneReady && budget > 0 && now >= pending.nextAttemptAt)
                {
                    budget--;
                    remove = TryApplyDoorState(pending);
                }
                if (remove)
                {
                    pendingDoorStates.Remove(id);
                    doorLockState.doorStateOrder.RemoveAt(index);
                    continue;
                }
                float due = sceneReady ? Math.Min(pending.nextAttemptAt, pending.expiresAt) : pending.expiresAt;
                doorLockState.doorStateDrainAt = Math.Min(doorLockState.doorStateDrainAt, due);
                index++;
            }
        }

        private void ClearDoorLockState()
        {
            doorLockState.pendingDoorRequests.Clear();
            doorLockState.pendingDoorRequestsByTxn.Clear();
            ratRefundPendingById.Clear();
            doorLockState.pendingDoorApplies.Clear();
            pendingDoorStates.Clear();
            doorLockState.doorStateOrder.Clear();
            doorLockState.expiredDoorStates.Clear();
            doorLockState.doorStateDrainAt = 0f;
            doorLockState.doorStateDrainReady = false;
            doorStateById.Clear();
            doorLockState.doorUnlockerById.Clear();
            doorLockState.doorRevisionById.Clear();
            doorLockState.doorControllers.Clear();
            doorLockState.placedDoorLocks.Clear();
            doorObjectById.Clear();
            doorLockState.doorIndexDungeon = null;
            doorLockState.doorIndexRoomsHost = null;
            doorLockState.doorIndexRefreshAt = 0f;
            doorLockState.doorSnapshotTargets.Clear();
            doorLockState.doorReplayTargets.Clear();
            doorLockState.doorApplyCursor = doorLockState.doorSnapshotIndex = 0;
            doorLockState.doorSnapshotAt = 0f;
            doorLockState.doorSnapshotFloor = -1;
            doorStateApplyScope.EndApply();
            doorLockState.doorLockLogLast.Clear();
            doorLockState.doorLockLogSuppressed = 0;
        }

        private PendingDoorLockRequest TakePendingDoorRequest(int id)
        {
            for (int i = doorLockState.pendingDoorRequests.Count - 1; i >= 0; i--)
            {
                if (doorLockState.pendingDoorRequests[i].id != id) continue;
                PendingDoorLockRequest pending = doorLockState.pendingDoorRequests[i];
                doorLockState.pendingDoorRequests.RemoveAt(i);
                doorLockState.pendingDoorRequestsByTxn.Remove(pending.txn);
                return pending;
            }
            return null;
        }

        private bool TryRefundRatKey(int id, uint txn, byte lockMode)
        {
            if (txn == 0u) return false;
            PendingDoorLockRequest pending;
            bool matched = false;
            if (doorLockState.pendingDoorRequestsByTxn.TryGetValue(txn, out pending)
                && pending.id == id && pending.want == DoorLockWire.WantUnlocked)
            {
                doorLockState.pendingDoorRequests.Remove(pending);
                doorLockState.pendingDoorRequestsByTxn.Remove(txn);
                ratRefundPendingById.Remove(id);
                matched = true;
            }
            else
            {
                uint awaitedTxn;
                if (ratRefundPendingById.TryGetValue(id, out awaitedTxn) && awaitedTxn == txn)
                {
                    ratRefundPendingById.Remove(id);
                    matched = true;
                }
            }
            if (!matched) return false;
            PlayerController player = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (player == null) return false;
            if (lockMode == DoorLockWire.LockModeRatReward)
            {
                if (player.carriedConsumables == null) return false;
                // 原生 setter（decompiled/PlayerConsumables.cs:72-76）已自动调用 UpdatePlayerConsumables。
                player.carriedConsumables.ResourcefulRatKeys++;
            }
            else if (lockMode == DoorLockWire.LockModeResourcefulRat)
            {
                PickupObject prefab = doorLockState.ratLairSpecialKeyItemId > 0
                    ? PickupObjectDatabase.GetById(doorLockState.ratLairSpecialKeyItemId) : null;
                if (prefab == null || prefab.GetComponent<SpecialKeyItem>() == null)
                {
                    prefab = null;
                    if (PickupObjectDatabase.HasInstance && PickupObjectDatabase.Instance != null
                        && PickupObjectDatabase.Instance.Objects != null)
                    {
                        List<PickupObject> dbObjects = PickupObjectDatabase.Instance.Objects;
                        for (int i = 0; i < dbObjects.Count; i++)
                        {
                            PickupObject candidate = dbObjects[i];
                            if (candidate == null) continue;
                            SpecialKeyItem candidateKey = candidate.GetComponent<SpecialKeyItem>();
                            if (candidateKey != null
                                && candidateKey.keyType == SpecialKeyItem.SpecialKeyType.RESOURCEFUL_RAT_LAIR)
                            {
                                doorLockState.ratLairSpecialKeyItemId = candidate.PickupObjectId;
                                prefab = candidate;
                                break;
                            }
                        }
                    }
                }
                if (prefab == null)
                {
                    PickupObject legacyCandidate = PickupObjectDatabase.GetById(RatLairKeyFallbackItemId);
                    if (legacyCandidate != null && legacyCandidate.GetComponent<SpecialKeyItem>() != null)
                        prefab = legacyCandidate;
                }
                if (prefab == null || prefab.gameObject == null) return false;
                GameObject instance = UnityEngine.Object.Instantiate(prefab.gameObject);
                if (instance == null) return false;
                SpecialKeyItem keyItem = instance.GetComponent<SpecialKeyItem>();
                if (keyItem == null)
                {
                    UnityEngine.Object.Destroy(instance);
                    return false;
                }
                PassiveItemPickedUp.SetValue(keyItem, true);
                player.AcquirePassiveItem(keyItem);
                if (GameUIRoot.Instance != null)
                {
                    try { GameUIRoot.Instance.UpdatePlayerConsumables(player.carriedConsumables); }
                    catch (Exception) { }
                }
            }
            else return false;
            doorLockState.doorLockRatRefunds++;
            DoorLog("refund", "DOOR: rat key refunded key=" + id + " txn=" + txn + " lockMode=" + lockMode
                + " total=" + doorLockState.doorLockRatRefunds);
            return true;
        }

        private byte RatRejectRefundFlags(byte want, byte doorClass, byte lockMode, int id, uint txn,
            EnvironmentTransactionLedger ledger)
        {
            if (want != DoorLockWire.WantUnlocked || doorClass != DoorLockWire.ClassInteractableLock
                || !DoorLockWire.IsRatLockMode(lockMode)) return 0;
            byte knownState;
            if (doorStateById.TryGetValue(id, out knownState) && knownState != DoorLockWire.StateLocked)
                return 0;
            if (ledger != null) ledger.Update(txn, DoorLockLedgerRejected);
            return DoorLockWire.StateFlagRefund;
        }

        private bool TryRelockRatDoor(int id, byte doorClass, byte lockMode, Vector2 position, uint txn,
            byte revision)
        {
            if (!DoorLockSceneReady()) return false;
            object target;
            if (!TryResolveDoorObject(doorClass, lockMode, id, position, out target))
            {
                doorLockLookupMisses++;
                return false;
            }
            doorStateApplyScope.BeginApply();
            try
            {
                if (!DoorIsLocked(target) || DoorIsBusted(target))
                {
                    RelockDoor(target);
                    doorLockRelocks++;
                    DoorLog("relock", "DOOR: relock rat lock by authority key=" + id + " txn=" + txn
                        + " lockMode=" + lockMode + " rev=" + revision);
                }
            }
            catch (Exception error)
            {
                DoorLog("state-failed", "Door rat relock failed: " + error.Message);
                return false;
            }
            finally { doorStateApplyScope.EndApply(); }
            return true;
        }

        // ------------------------------------------------------------------
        // 权威快照（换层 + 迟到加入的收敛）
        // ------------------------------------------------------------------
        private void TickDoorSnapshots(float now)
        {
            if (IsClient) return;
            if (doorLockState.doorSnapshotFloor != hostFloorCounter)
            {
                doorLockState.doorSnapshotFloor = hostFloorCounter;
                doorLockState.doorSnapshotAt = now + 1f;   // 等原生层加载完（与 `LaunchChestSpawns` 的 `yield return null` 同口径）
                doorLockState.doorSnapshotIndex = 0;
                doorLockState.doorSnapshotTargets.Clear();
            }
            if (doorLockState.doorSnapshotAt <= 0f || now < doorLockState.doorSnapshotAt) return;
            if (doorLockState.doorSnapshotTargets.Count == 0 && doorLockState.doorSnapshotIndex == 0)
            {
                if (Dungeon.IsGenerating) { doorLockState.doorSnapshotAt = now + 0.25f; return; }
                CollectDoorSnapshotTargets();
                if (doorLockState.doorSnapshotTargets.Count == 0) { doorLockState.doorSnapshotAt = 0f; return; }
            }
            // 每帧只发 2 条：一层的锁数量是个位数，但这里仍然不做无界工作。
            int sent = 0;
            while (sent < 2 && doorLockState.doorSnapshotIndex < doorLockState.doorSnapshotTargets.Count)
            {
                object target = doorLockState.doorSnapshotTargets[doorLockState.doorSnapshotIndex++];
                if (IsDoorObjectLive(target)) PublishSnapshotFor(target);
                sent++;
            }
            if (doorLockState.doorSnapshotIndex >= doorLockState.doorSnapshotTargets.Count)
            {
                doorLockState.doorSnapshotTargets.Clear();
                doorLockState.doorSnapshotAt = 0f;
                doorLockState.doorSnapshotIndex = 0;
            }
        }

        private void CollectDoorSnapshotTargets()
        {
            CollectDoorSnapshotTargetsInto(doorLockState.doorSnapshotTargets);
        }

        private void CollectDoorSnapshotTargetsInto(List<object> outputTargets)
        {
            Dungeon dungeon = GameManager.HasInstance ? GameManager.Instance.Dungeon : null;
            if (dungeon == null) return;
            if (!DoorIndexIsCurrent(dungeon))
                RebuildDoorIndex(dungeon);
            else
            {
                // #E4: Incrementally fold StaticReferenceManager.AllLocks without triggering a full scene walk.
                List<InteractableLock> locks = StaticReferenceManager.AllLocks;
                if (locks != null)
                    for (int i = 0; i < locks.Count; i++) IndexDoorLock(locks[i]);
            }
            foreach (KeyValuePair<int, object> pair in doorObjectById)
            {
                DungeonDoorController door = pair.Value as DungeonDoorController;
                if (door != null && !door.isLocked && !door.lockIsBusted)
                {
                    byte recordedState;
                    if (!doorStateById.TryGetValue(pair.Key, out recordedState)
                        || recordedState == DoorLockWire.StateLocked) continue;
                }
                outputTargets.Add(pair.Value);
            }
        }

        private void ReplayDoorLockSnapshotsTo(PeerHandle target)
        {
            if (IsClient || !sessionStarted || !SyncDoorMode(DoorLockWire.LockModeNormal)) return;
            if (!DoorLockSceneReady()) return;
            doorLockState.doorReplayTargets.Clear();
            CollectDoorSnapshotTargetsInto(doorLockState.doorReplayTargets);
            for (int i = 0; i < doorLockState.doorReplayTargets.Count; i++)
            {
                object item = doorLockState.doorReplayTargets[i];
                if (!IsDoorObjectLive(item)) continue;
                byte doorClass, lockMode;
                Vector2 position;
                if (!DescribeDoor(item, out doorClass, out lockMode, out position) || !SyncDoorMode(lockMode)) continue;
                int id = DoorIdFor(doorClass, lockMode, position);
                if (id <= 0) continue;
                byte state = DoorIsBusted(item) ? DoorLockWire.StateBusted
                    : (DoorIsLocked(item) ? DoorLockWire.StateLocked : DoorLockWire.StateUnlocked);
                if (doorClass == DoorLockWire.ClassInteractableLock
                    && DoorLockWire.IsRatLockMode(lockMode)
                    && state == DoorLockWire.StateLocked) continue;
                if (!doorStateById.ContainsKey(id))
                {
                    doorStateById[id] = state;
                    doorLockState.doorUnlockerById[id] = DoorLockWire.NoUnlocker;
                }
                if (!doorLockState.doorRevisionById.ContainsKey(id))
                    doorLockState.doorRevisionById[id] = 1;
                SendDoorStateTo(target, doorClass, lockMode, id, position, 0u);
                doorLockState.doorLockSnapshots++;
            }
            doorLockState.doorReplayTargets.Clear();
        }

        private void PublishSnapshotFor(object target)
        {
            byte doorClass, lockMode;
            Vector2 position;
            if (!DescribeDoor(target, out doorClass, out lockMode, out position) || !SyncDoorMode(lockMode)) return;
            int id = DoorIdFor(doorClass, lockMode, position);
            if (id <= 0) return;
            byte state = DoorIsBusted(target) ? DoorLockWire.StateBusted
                : (DoorIsLocked(target) ? DoorLockWire.StateLocked : DoorLockWire.StateUnlocked);
            // 鼠锁原生单向不可回锁：跳过 LOCKED 快照避免与客机付款解锁竞态，保留 UNLOCKED 供迟到客机收敛。
            if (doorClass == DoorLockWire.ClassInteractableLock
                && DoorLockWire.IsRatLockMode(lockMode)
                && state == DoorLockWire.StateLocked) return;
            byte unlockedBy = state == DoorLockWire.StateUnlocked
                ? (doorLockState.doorUnlockerById.ContainsKey(id) ? doorLockState.doorUnlockerById[id] : DoorLockWire.NoUnlocker)
                : DoorLockWire.NoUnlocker;
            // 快照不做"变化才发"的优化：它的用途正是把**未变**的状态也说清（反方向收敛）。
            PublishDoorState(doorClass, lockMode, state, id, position, unlockedBy, 0u, LocalDoorSlot);
            doorLockState.doorLockSnapshots++;
        }

        // ------------------------------------------------------------------
        // 对象解析（两边共用）
        // ------------------------------------------------------------------
        private bool TryResolveDoorObject(byte doorClass, byte lockMode, int id, Vector2 position, out object target)
        {
            target = null;
            if (!DoorLockSceneReady()) return false;
            Dungeon dungeon = GameManager.Instance.Dungeon;
            object cached;
            if (!DoorIndexIsCurrent(dungeon)
                || !doorObjectById.TryGetValue(id, out cached)
                || !IsIndexedDoorMatch(cached, doorClass, lockMode, id, position))
            {
                RebuildDoorIndex(dungeon);
                if (!doorObjectById.TryGetValue(id, out cached)
                    || !IsIndexedDoorMatch(cached, doorClass, lockMode, id, position)) return false;
            }
            target = cached;
            return true;
        }

        private void RebuildDoorIndex(Dungeon dungeon)
        {
            float now = Time.unscaledTime;
            bool sameFloor = DoorIndexIsCurrent(dungeon);
            if (sameFloor && now < doorLockState.doorIndexRefreshAt) return;
            int prevCount = sameFloor ? doorObjectById.Count : -1;
            if (!sameFloor) doorLockState.doorIndexMissStreak = 0;
            doorLockState.doorIndexDungeon = dungeon;
            doorLockState.doorIndexRoomsHost = GameObject.Find("_Rooms");
            if (doorLockState.doorIndexRoomsHost == null || doorLockState.doorIndexRoomsHost.scene == dungeon.gameObject.scene)
                doorLockState.doorIndexRoomsHost = GameObject.Find("_Doors");
            if (doorLockState.doorIndexRoomsHost != null && doorLockState.doorIndexRoomsHost.scene == dungeon.gameObject.scene)
                doorLockState.doorIndexRoomsHost = null;
            doorLockState.doorIndexEpoch = sessionEpoch;
            doorLockState.doorIndexFloor = IsClient ? myFloor : hostFloorCounter;
            doorLockState.doorIndexRoomCount = dungeon.data.rooms.Count;
            doorLockState.doorControllers.Clear();
            doorLockState.placedDoorLocks.Clear();
            for (int pass = 0; pass < 2; pass++)
            {
                if (pass == 0)
                    dungeon.gameObject.scene.GetRootGameObjects(doorLockState.doorIndexRoots);
                else if (doorLockState.doorIndexRoomsHost != null)
                    doorLockState.doorIndexRoomsHost.scene.GetRootGameObjects(doorLockState.doorIndexRoots);
                else
                    break;
                foreach (GameObject root in doorLockState.doorIndexRoots)
                {
                    root.GetComponentsInChildren(true, doorLockState.doorIndexControllerScratch);
                    foreach (DungeonDoorController door in doorLockState.doorIndexControllerScratch) doorLockState.doorControllers.Add(door);
                    root.GetComponentsInChildren(true, doorLockState.doorIndexLockScratch);
                    doorLockState.placedDoorLocks.AddRange(doorLockState.doorIndexLockScratch);
                }
                doorLockState.doorIndexRoots.Clear();
            }
            doorLockState.doorIndexControllerScratch.Clear();
            doorLockState.doorIndexLockScratch.Clear();
            doorObjectById.Clear();
            foreach (DungeonDoorController door in doorLockState.doorControllers)
                if (DoorInIndexScene(door))
                    doorObjectById[DoorIdFor(DoorLockWire.ClassDoorController, 0, door.transform.position)] = door;
            foreach (InteractableLock placed in doorLockState.placedDoorLocks) IndexDoorLock(placed);
            List<InteractableLock> locks = StaticReferenceManager.AllLocks;
            if (locks != null)
                foreach (InteractableLock candidate in locks) IndexDoorLock(candidate);
            if (!sameFloor || doorObjectById.Count != prevCount)
                doorLockState.doorIndexMissStreak = 0;
            else if (doorLockState.doorIndexMissStreak < 3)
                doorLockState.doorIndexMissStreak++;
            float interval = doorLockState.doorIndexMissStreak == 0 ? DoorIndexRefreshSeconds
                : (doorLockState.doorIndexMissStreak == 1 ? 10.0f : DoorIndexMaxBackoffSeconds);
            doorLockState.doorIndexRefreshAt = now + interval;
        }

        private bool DoorIndexIsCurrent(Dungeon dungeon)
        {
            return doorLockState.doorIndexDungeon == dungeon && doorLockState.doorIndexEpoch == sessionEpoch
                && doorLockState.doorIndexFloor == (IsClient ? myFloor : hostFloorCounter)
                && doorLockState.doorIndexRoomCount == dungeon.data.rooms.Count;
        }

        private void IndexDoorLock(InteractableLock target)
        {
            if (DoorInIndexScene(target) && DoorLockWire.IsSyncedLockMode((byte)target.lockMode))
                doorObjectById[DoorIdFor(DoorLockWire.ClassInteractableLock,
                    (byte)target.lockMode, target.transform.position)] = target;
        }

        private bool DoorInIndexScene(BraveBehaviour door)
        {
            return door != null && doorLockState.doorIndexDungeon != null
                && (door.gameObject.scene == doorLockState.doorIndexDungeon.gameObject.scene
                    || (doorLockState.doorIndexRoomsHost != null && door.gameObject.scene == doorLockState.doorIndexRoomsHost.scene));
        }

        private string DoorMissDetails(byte doorClass, Vector2 position)
        {
            string info = " pos=" + position + " indexed=" + doorObjectById.Count;
            if (doorClass != DoorLockWire.ClassInteractableLock) return info;
            List<InteractableLock> locks = StaticReferenceManager.AllLocks;
            int count = locks != null ? locks.Count : -1;
            info += " allLocks=" + count;
            if (locks == null || locks.Count == 0) return info;
            InteractableLock nearest = null;
            float bestDist = float.MaxValue;
            int limit = locks.Count > 64 ? 64 : locks.Count;
            for (int i = 0; i < limit; i++)
            {
                InteractableLock candidate = locks[i];
                if (candidate == null) continue;
                float dist = ((Vector2)candidate.transform.position - position).sqrMagnitude;
                if (dist < bestDist)
                {
                    bestDist = dist;
                    nearest = candidate;
                }
            }
            if (nearest != null)
            {
                Vector2 nPos = nearest.transform.position;
                int nId = DoorIdFor(DoorLockWire.ClassInteractableLock, (byte)nearest.lockMode, nPos);
                info += " nearestId=" + nId + " nearestPos=" + nPos + " nearestMode=" + (byte)nearest.lockMode
                    + " inScene=" + (DoorInIndexScene(nearest) ? 1 : 0);
            }
            return info;
        }

        private bool IsIndexedDoorMatch(object cached, byte doorClass, byte lockMode, int id, Vector2 expected)
        {
            BraveBehaviour door = cached as BraveBehaviour;
            if (!DoorInIndexScene(door)) return false;
            byte cachedClass, cachedMode;
            Vector2 position;
            return DescribeDoor(cached, out cachedClass, out cachedMode, out position)
                && cachedClass == doorClass && cachedMode == lockMode && (position - expected).sqrMagnitude <= 64f
                && DoorIdFor(cachedClass, cachedMode, position) == id;
        }

        private static bool IsDoorObjectLive(object target)
        {
            UnityEngine.Object unityObject = target as UnityEngine.Object;
            return unityObject != null;
        }

        private static Vector2 DoorCentre(object target, Vector2 fallback)
        {
            DungeonDoorController door = target as DungeonDoorController;
            if (door != null) return door.transform.position;
            InteractableLock interactableLock = target as InteractableLock;
            if (interactableLock != null) return interactableLock.transform.position;
            return fallback;
        }

        private static bool DoorIsLocked(object target)
        {
            DungeonDoorController door = target as DungeonDoorController;
            if (door != null) return door.isLocked;
            InteractableLock interactableLock = target as InteractableLock;
            if (interactableLock != null) return interactableLock.IsLocked;
            return false;
        }

        private static bool DoorIsBusted(object target)
        {
            DungeonDoorController door = target as DungeonDoorController;
            if (door != null) return door.lockIsBusted;
            InteractableLock interactableLock = target as InteractableLock;
            if (interactableLock != null) return interactableLock.IsBusted;
            return false;
        }

        private static void UnlockDoor(object target)
        {
            // 走原生解锁（带动画 + `RoomHandler.unassignedInteractableObjects.Remove`），
            // 而不是自己改字段：四端看到的动画/交互表才与原生一致。
            DungeonDoorController door = target as DungeonDoorController;
            if (door != null)
            {
                if (door.LockAnimator != null && door.ChainsAnimator != null) door.Unlock();
                else
                {
                    // 原生只判锁头；清除残件后走原生无动画解锁，不重建。
                    try { DiscardDoorLockAnimators(door); }
                    finally
                    {
                        door.Unlock();
                        RemoveDoorRegistration(door);
                    }
                }
                return;
            }
            InteractableLock interactableLock = target as InteractableLock;
            if (interactableLock != null) interactableLock.ForceUnlock();
        }

        private static void BreakDoorLock(object target)
        {
            DungeonDoorController door = target as DungeonDoorController;
            if (door != null) { door.BreakLock(); return; }
            InteractableLock interactableLock = target as InteractableLock;
            if (interactableLock != null) interactableLock.BreakLock();
        }

        public static bool DoorLockExitRangePrefix(DungeonDoorController __instance)
        {
            return __instance == null || __instance.LockAnimator != null;
        }

        private static void DetachDoorInteractionTargets(DungeonDoorController door)
        {
            if (!GameManager.HasInstance) return;
            // RemoveBrokenInteractable 先调用 OnExitRange；丢弃残件时直接清除原生缓存，
            // 不通过可能还没生成 Sprite 的锁头触发轮廓回调。
            FieldInfo target = typeof(PlayerController).GetField("m_lastInteractionTarget",
                BindingFlags.Instance | BindingFlags.NonPublic);
            foreach (PlayerController player in GameManager.Instance.AllPlayers)
                if (player != null && ReferenceEquals(player.GetLastInteractable(), door))
                    target.SetValue(player, null);
        }

        private sealed class DoorLockBuild
        {
            [ThreadStatic] internal static DoorLockBuild current;
            internal readonly DungeonDoorController door;
            internal GameObject root;

            internal DoorLockBuild(DungeonDoorController door) { this.door = door; }
        }

        public static GameObject InstantiateDoorLockRoot(GameObject prefab, DungeonDoorController door)
        {
            GameObject root = UnityEngine.Object.Instantiate(prefab);
            DoorLockBuild build = DoorLockBuild.current;
            if (build != null && ReferenceEquals(build.door, door)) build.root = root;
            return root;
        }

        public static IEnumerable<CodeInstruction> DoorLockBuildTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            List<CodeInstruction> body = new List<CodeInstruction>();
            MethodInfo instantiate = AccessTools.Method(typeof(EtgMultiplayerPlugin), "InstantiateDoorLockRoot");
            int sites = 0;
            foreach (CodeInstruction instruction in instructions)
            {
                MethodInfo method = instruction.operand as MethodInfo;
                if (instruction.opcode == OpCodes.Call && method != null
                    && method.DeclaringType == typeof(UnityEngine.Object) && method.Name == "Instantiate"
                    && method.ReturnType == typeof(GameObject) && method.GetParameters().Length == 1)
                {
                    // 在原生设置父节点、读取动画器之前认领本次新建的精确实例，不扫描或删除已有子物件。
                    var loadDoor = new CodeInstruction(OpCodes.Ldarg_0);
                    loadDoor.labels.AddRange(instruction.labels);
                    loadDoor.blocks.AddRange(instruction.blocks);
                    body.Add(loadDoor);
                    body.Add(new CodeInstruction(OpCodes.Call, instantiate));
                    sites++;
                }
                else body.Add(instruction);
            }
            if (sites != 2) throw new InvalidOperationException("Unexpected DungeonDoorController lock prefab creation sites.");
            return body;
        }

        private static void ResetDoorLockAnimator(tk2dSpriteAnimator animator, bool replace)
        {
            if (animator == null) return;
            animator.AnimationCompleted = null;
            if (replace) SpawnManager.Despawn(animator.gameObject);
            else animator.StopAndResetFrameToDefault();
        }

        private static void DiscardDoorLockAnimators(DungeonDoorController door)
        {
            DetachDoorInteractionTargets(door);
            tk2dSpriteAnimator chains = door.ChainsAnimator;
            tk2dSpriteAnimator head = door.LockAnimator;
            door.LockAnimator = door.ChainsAnimator = null;
            try { ResetDoorLockAnimator(chains, true); }
            finally { ResetDoorLockAnimator(head, true); }
        }

        private static void RemoveDoorRegistration(DungeonDoorController door)
        {
            RoomHandler.unassignedInteractableObjects.RemoveAll(item => ReferenceEquals(item, door));
        }

        private static bool RelockDoor(object target, bool forUnlock = false)
        {
            DungeonDoorController door = target as DungeonDoorController;
            if (door != null)
            {
                if (forUnlock)
                {
                    // 只是为紧接着的 Unlock 清除坏锁标志，不重建锁具。
                    door.lockIsBusted = false;
                    door.isLocked = true;
                    return true;
                }

                bool complete = false;
                DoorLockBuild build = new DoorLockBuild(door);
                try
                {
                    if (!door.isLocked || door.LockAnimator == null || door.ChainsAnimator == null)
                        DiscardDoorLockAnimators(door);
                    else
                    {
                        ResetDoorLockAnimator(door.ChainsAnimator, false);
                        ResetDoorLockAnimator(door.LockAnimator, false);
                    }
                    door.lockIsBusted = false;
                    door.isLocked = true;
                    // ForceBecomeLockedDoor 无条件 Add，先移除旧登记。
                    RemoveDoorRegistration(door);
                    DoorLockBuild previousBuild = DoorLockBuild.current;
                    DoorLockBuild.current = build;
                    try { door.ForceBecomeLockedDoor(); }
                    finally { DoorLockBuild.current = previousBuild; }
                    complete = door.LockAnimator != null && door.ChainsAnimator != null;
                    return complete;
                }
                finally
                {
                    if (!complete)
                    {
                        // 原生抛异常或只生成半套时都清理，留给权威状态重试。
                        door.isLocked = door.lockIsBusted = false;
                        RemoveDoorRegistration(door);
                        GameObject unboundRoot = build.root;
                        if (door.LockAnimator != null && door.LockAnimator.gameObject == unboundRoot)
                            unboundRoot = null; // 由锁头清理路径释放同一根对象。
                        try { DiscardDoorLockAnimators(door); }
                        finally { if (unboundRoot != null) SpawnManager.Despawn(unboundRoot); }
                    }
                }
            }
            InteractableLock interactableLock = target as InteractableLock;
            if (interactableLock != null)
            {
                interactableLock.IsBusted = false;
                interactableLock.IsLocked = true;
                // 原生 Interact/ForceUnlock 会 PlayAndDisableObject(UnlockAnimName)，动画结束后会失活对象；
                // 恢复激活状态并用原生 StopAndResetFrameToDefault() 回到默认锁帧，避免残余回调再次失活。
                if (interactableLock.gameObject != null && !interactableLock.gameObject.activeSelf)
                    interactableLock.gameObject.SetActive(true);
                if (interactableLock.spriteAnimator != null)
                {
                    interactableLock.spriteAnimator.AnimationCompleted = null;
                    interactableLock.spriteAnimator.StopAndResetFrameToDefault();
                }
            }
            return true;
        }

        // ------------------------------------------------------------------
        // 每帧
        // ------------------------------------------------------------------
        private void TickDoorLock(float dt)
        {
            TickSharedKeys();
            if (!sessionStarted || !SyncDoorMode(DoorLockWire.LockModeNormal)) return;
            bool sceneReady = DoorLockSceneReady();
            if (IsClient)
            {
                DrainDoorStates(sceneReady);
                if (sceneReady) TickDoorLockRequests();
            }
            else if (sceneReady)
            {
                TickDoorLockApplies();
                TickDoorSnapshots(Time.unscaledTime);
            }
        }

        private void DoorLog(string channel, string message)
        {
            float last;
            if (doorLockState.doorLockLogLast.TryGetValue(channel, out last) && Time.unscaledTime - last < 1f)
            {
                doorLockState.doorLockLogSuppressed++;
                return;
            }
            doorLockState.doorLockLogLast[channel] = Time.unscaledTime;
            LogBoth(message + (doorLockState.doorLockLogSuppressed > 0 ? " (+" + doorLockState.doorLockLogSuppressed + " suppressed)" : ""));
            doorLockState.doorLockLogSuppressed = 0;
        }

        // 诊断行（夹具抓 `DOOR:` 前缀）：门锁链路的现场读数。
        private string DoorLockDiagnostics()
        {
            return "doorLock requests=" + doorLockRequests + " retries=" + doorLockState.doorLockRequestRetries
                + " expired=" + doorLockState.doorLockRequestExpired + " rejects=" + doorLockRejects
                + " unlocks=" + doorLockUnlocksApplied + " busted=" + doorLockState.doorLockBustedApplied
                + " relocks=" + doorLockRelocks + " statesSent=" + doorLockStatesSent
                + " statesRecv=" + doorLockStatesReceived + " dup=" + doorLockState.doorLockStateDuplicates
                + " snapshots=" + doorLockState.doorLockSnapshots + " lookupMiss=" + doorLockLookupMisses
                + " keysCharged=" + doorLockKeysCharged + " ratRefunds=" + doorLockState.doorLockRatRefunds
                + " queueDrops=" + doorLockState.doorLockQueueDrops + " pendingStates=" + pendingDoorStates.Count;
        }
    }
}
