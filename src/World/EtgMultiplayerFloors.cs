using System;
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
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]
        private struct FloorsWireBits
        {
            [System.Runtime.InteropServices.FieldOffset(0)] public uint Word;
            [System.Runtime.InteropServices.FieldOffset(0)] public byte B0;
            [System.Runtime.InteropServices.FieldOffset(1)] public byte B1;
            [System.Runtime.InteropServices.FieldOffset(2)] public byte B2;
            [System.Runtime.InteropServices.FieldOffset(3)] public byte B3;
        }

        private static void WriteFloorsWire(byte[] target, int offset, int value)
        {
            WriteFloorsWire(target, offset, unchecked((uint)value));
        }

        private static void WriteFloorsWire(byte[] target, int offset, uint value)
        {
            CopyFloorsWire(target, offset, new FloorsWireBits { Word = value });
        }

        private static void CopyFloorsWire(byte[] target, int offset, FloorsWireBits bits)
        {
            if (target == null) throw new ArgumentNullException("destinationArray");
            if (offset < 0) throw new ArgumentOutOfRangeException("destinationIndex");
            if (offset > target.Length - 4) throw new ArgumentException();
            target[offset] = bits.B0;
            target[offset + 1] = bits.B1;
            target[offset + 2] = bits.B2;
            target[offset + 3] = bits.B3;
        }

        partial void CheckClientPlayerReadyForFloorLoad(PlayerController player, ref bool ready);
        partial void OnClientFloorNativeReady(GameManager gm);

        // <FLOOR-WINDOW-STATE-BEGIN>
        // #327：把换层窗口的 D1/D2 两段状态推进抽成无 Unity 依赖的纯函数，供离线门直接抽取编译。
        internal static class FloorWindowState
        {
            // D1：只在 >0f 时递减；空闲 -1 或已到 0 不得被复活。
            public static float Decay(float timer, float dt)
            {
                if (timer > 0f) return timer > dt ? timer - dt : 0f;
                return timer;
            }

            // D2：原生装载完成即无条件结束窗口。
            // timer/descriptorMatches：仅为离线 A/B 对照保留，按设计不参与计算；
            // 返回值不得依赖 descriptorMatches（否则描述符前进一代会把窗口闩在 0）。
            public static float Complete(float timer, bool descriptorMatches)
            {
                return -1f;
            }

            // 客机姿态门（`TryGetLocalPlayerPosition`）。换层窗口一律停发；「开局未完成」只在本层尚未确立时停发。
            // 本层已向主机报过就绪、原生楼层仍在原地时，Boss 开场 / 对话 / 死亡镜头的输入锁会让
            // `TickExplicitFloor` 重新武装 pendingStartSeen —— 那不是开局，姿态照发，否则主机端整段过场
            // 看不到这名客机（2026-10-29 原生四层：每次 Boss 开场 10–20 s，主机 ghosts=0）。null = 放行；
            // 停发时的标签与旧门一致（pendingStart 优先）。
            public static string PoseGate(bool pendingStart, bool followWindow, bool floorEstablished)
            {
                if (followWindow) return pendingStart ? "pending-start" : "follow-window";
                if (pendingStart && !floorEstablished) return "pending-start";
                return null;
            }
        }
        // <FLOOR-WINDOW-STATE-END>

        private const byte MsgFloorDescriptor = 0x0B;
        private const string ResourcefulRatScene = "ss_resourcefulrat";
        private const int RatSolutionBytes = 6;
        // 我们自己加的那把 `etgm-network-restart` 输入锁是否还挂着（见 `TickExplicitFloor`）。
        private bool networkRestartInputHeld;
        private PlayerController networkRestartLockedPlayer;
        private const byte MsgFloorReady = 0x0C;
        private const string LobbyLoadInput = "etgm-lobby-load";
        private byte lobbyLoadMembers, lobbyLoadAcks;
        // #12-D3：席位绑定 —— 一份就绪回执只对产出它的「参与者身份 + 连接句柄」这一对有效。
        // 同槽位换了身份、或同一身份换了连接（端点迁移/重连），旧回执与旧 ACK 一律不继承。
        private readonly Guid[] lobbyLoadReadyOwner = new Guid[MaxPeers + 1];
        private readonly PeerHandle[] lobbyLoadReadyHandle = new PeerHandle[MaxPeers + 1];
        private readonly uint[] lobbyLoadReadyOrigin = new uint[MaxPeers + 1];
        private bool lobbyGameplayBeginSeen, lobbyGameplayBegun;
        private float lobbyLoadDeadline, lobbyLoadStartedAt;
        private PlayerController lobbyLoadLockedPlayer;
        private static readonly FieldInfo NativeNextFloor = typeof(GameManager).GetField("nextLevelIndex",
            BindingFlags.Instance | BindingFlags.NonPublic);
        private FloorDescriptor currentFloorDescriptor;
        private FloorDescriptor clientLoadingFloor;
        // #327：客机最近一次向主机报就绪（MsgFloorReady）时的会话与楼层世代，供姿态门判断「本层已确立」。
        private uint clientReadyAdvertisedEpoch;
        private int clientReadyAdvertisedFloor = -1;
        private const float ClientFloorWaitSeconds = 180f;
        private FloorDescriptor clientFloorWait;
        private Guid clientFloorWaitWire;
        private PeerHandle clientFloorWaitHost;
        private byte clientFloorWaitSlot;
        private bool hostFloorLoading;
        private byte pendingArkReset;
        private byte clientArkReset;
        private int nativeFloorLoadDepth;
        private float floorReadySendTimer;
        private bool hasPendingRoomSeal;
        private bool pendingRoomSealed;
        private long nativeDescriptorLoads;
        private int floorTimingHostFloor = -1;

        private sealed class FloorsState
        {
            internal float lobbyBeginBroadcastAt;
            internal float clientFloorWaitStartedAt;
            internal bool clientFloorNativeWaitStarted, clientFloorWaitFailed;
            internal float clientNativeLoadStartedAt, clientNativeLoadLogAt;
            internal int clientNativeLoadErrors;
            internal int clientNativeLoadExceptions;
            internal int clientNativeLoadNoiseSuppressed;

            // ================= #237 换层并行：描述符前移 + FLOOR-TIMING =================
            // 前移用的幂等键：同一 epoch+generation 只前移广播一次（客机侧另有
            // `generation <= currentFloorDescriptor.generation` 兜底，见 :686-687）。
            internal int earlyDescriptorFloor = -1;
            internal uint earlyDescriptorEpoch;
            internal float earlyDescriptorAt = -1f;
            internal int earlyDescriptorSkipFloor = -1;
            internal long earlyDescriptorSends, earlyDescriptorSkips;
            // 主机：一次换层的计时锚点（本端单调时钟 + 当日墙钟毫秒）。
            internal uint floorTimingHostEpoch;
            internal float floorTimingHostBroadcastAt = -1f;
            internal float floorTimingHostEarlyAt = -1f;
            internal long floorTimingHostBroadcastWall;
            internal bool floorTimingHostLogged;
            internal float floorTimingHostPeerReadyAt = -1f;
            // 客机：同一次换层在接收端的计时锚点。
            internal int floorTimingClientFloor = -1;
            internal uint floorTimingClientEpoch;
            internal float floorTimingClientDescriptorAt = -1f;
            internal long floorTimingClientDescriptorWall;
            internal float floorTimingClientTimerAt = -1f;
            internal float floorTimingClientSnapshotAt = -1f;
            internal float floorTimingClientLoadStartAt = -1f;
            internal float floorTimingClientLoadEndAt = -1f;
            internal float floorTimingClientReadyAt = -1f;
            internal bool floorTimingClientLogged;

            internal long pastDestinations;       // 主机：作为团队目的地广播出去的 Past 层数
            internal long pastEnterLogged;        // 本端：PAST-ENTER 打印次数（每层一次，有界）
            internal long pastDoorRefusals;       // 客户端：被拒的 Ark 交互次数（P5-18 防软锁）

            internal readonly DeferredFloorRequest[] deferredFloorRequest = new DeferredFloorRequest[DeferredFloorSlots];
            internal long deferredFloorSuperseded;
            internal long deferredFloorRearm, deferredFloorCleared, deferredFloorLogs;

            internal float floorDescriptorInvalidLogAt;
            internal TimedOutFloorGate timedOutFloorGate;
            internal int timedOutFloorSuppressLogged;
            internal FloorDescriptor pendingRecoveryFloor;
            internal Guid pendingRecoveryFloorWire;
            internal PeerHandle pendingRecoveryFloorPeer;

            internal bool floorWaitNoticeShown;
            internal int floorWaitNoticeFloor = -1;
            internal uint floorWaitNoticeEpoch;
            internal float floorWaitNoticeStartedAt = -1f;
            internal int floorWaitNoticeSeconds = -1;
            internal bool floorWaitNoticeTimedOut, floorWaitNoticeTimeoutLogged;
            internal string floorWaitNoticeText;
        }

        private readonly FloorsState floorsState = new FloorsState();

        // P5-18：六个角色 Past 的场景名，取自原生目的地分派表
        // （`decompiled/ArkController.cs:436-472` 的 switch；`fs_coop` 是邪教徒 Past，:427）。
        // 刻意**不含** `tt_bullethell`：它同时是"全 Past 通杀后的地狱触发器/Gunslinger Past"目的地
        // （`decompiled/ArkController.cs:421,434`），但它在 `dungeonFloors` 里有正常的 nextIndex
        // （与 `tt_forge` 同类），因此不需要下面那两处绕行。
        private static readonly string[] PastSceneNames = {
            "fs_convict", "fs_pilot", "fs_guide", "fs_soldier", "fs_robot", "fs_bullet", "fs_coop" };

        private const int PastDoorRefusalLogLimit = 3;

        // #237：客机在**非 follow 窗口**收到的原生换层请求不能"吞掉就忘"。
        // 旧语义：`ClientDelayedFloorGuard` / `LoadCustomLevelHook` 直接 `return false`，
        // 而原生入口的调用者**已经把这次换层做了一半**：
        //   `ExitController.cs:44-45`                    Pixelator.FadeToBlack(0.5f) 之后才调用
        //   `FoyerGungeonDoor.cs:80-123`                 HideCoreUI + CurrentInputState=NoInput + FadeToBlack
        //   `ElevatorDepartureController.cs:294-335`     PrepareForSceneTransition + FadeToBlack + Stop_MUS_All
        // 调用被挡掉之后没有任何人记账，客机就停在"黑屏 + 无输入"里，日志上也读不出"它其实想换层"。
        // 现在把请求记进下面的**有界**待办槽：按入口固定 3 个槽（同一种只留最新一条，覆盖时计
        // superseded），由本端真正执行**宿主授权的 follow 装载**那一处消费（见
        // `ConsumeDeferredFloorRequests`）。槽位数量是常量、每个入口最多 1 条 ⇒ 不可能堆积。
        private const int DeferredFloorSlots = 3;
        private const int DeferredFloorLogLimit = 8;
        private const byte DeferredFloorDelayedNext = 0;
        private const byte DeferredFloorDelayedCustom = 1;
        private const byte DeferredFloorCustomLevel = 2;

        private sealed class DeferredFloorRequest
        {
            public byte kind;
            public uint epoch;
            public int floor;
        }

        private long deferredFloorEnqueued;
        private long deferredFloorConsumed;

        private string DeferredFloorKindName(byte kind)
        {
            if (kind == DeferredFloorDelayedNext) return "DelayedLoadNextLevel";
            if (kind == DeferredFloorDelayedCustom) return "DelayedLoadCustomLevel";
            return "LoadCustomLevel";
        }

        private int DeferredFloorPending()
        {
            int pending = 0;
            for (int i = 0; i < floorsState.deferredFloorRequest.Length; i++)
                if (floorsState.deferredFloorRequest[i] != null) pending++;
            return pending;
        }

        // 记录一条被挡下的原生换层请求。同一入口只留最新一条（新请求覆盖旧请求并计 superseded），
        // 不同入口互不覆盖；日志另有 DeferredFloorLogLimit 行上限 ⇒ 这条链在本端有界。
        private void DeferNativeFloorRequest(byte kind, float delay, string custom)
        {
            DeferredFloorRequest slot = floorsState.deferredFloorRequest[kind];
            if (slot == null)
            {
                slot = new DeferredFloorRequest();
                floorsState.deferredFloorRequest[kind] = slot;
            }
            else floorsState.deferredFloorSuperseded++;
            slot.kind = kind;
            slot.epoch = sessionEpoch;
            slot.floor = myFloor;
            deferredFloorEnqueued++;
            if (floorsState.deferredFloorLogs >= DeferredFloorLogLimit) return;
            floorsState.deferredFloorLogs++;
            LogBoth("FLOOR-DEFERRED pending=" + DeferredFloorPending() + " kind=" + DeferredFloorKindName(kind)
                + " reason=no-follow-window epoch=" + slot.epoch + " floor=" + slot.floor
                + " delay=" + delay.ToString("0.00")
                + (string.IsNullOrEmpty(custom) ? "" : " scene=" + custom)
                + " superseded=" + floorsState.deferredFloorSuperseded + " consumed=" + deferredFloorConsumed
                + " enqueued=" + deferredFloorEnqueued);
        }

        // 客机执行换层只有**一个**合法入口：宿主描述符驱动的那次 follow 装载。所以待办请求的消费点
        // 就是那次装载（调用处见 `TickExplicitFloor` 的 follow-invoke / follow-complete 两处）：
        //   · 记录时所在楼层 <= 本次装载世代 ⇒ 这次装载已经把它要的那次换层执行掉了，消费并记账；
        //   · 记录时楼层**更晚**（在本端决定这次目的地之后才来）⇒ 这里不能假装完成，请求留在槽里，
        //     并立刻重新武装本端下一次 follow（`followLoadTimer=0`、`pendingStartSeen=true`），
        //     由宿主的下一个描述符执行。客机自行调用原生 `LoadNextLevel` 会产生一次**没有宿主
        //     描述符**的原生装载，那正是既有判据（本文件 `LoadCustomLevelHook` 的客户端分支）
        //     禁止的事，所以"再执行一次"落在 follow 装载上而不是原生入口上。
        private void ConsumeDeferredFloorRequests(int loadedGeneration, string where)
        {
            if (floorsState.deferredFloorRequest == null) return;
            for (int i = 0; i < floorsState.deferredFloorRequest.Length; i++)
            {
                DeferredFloorRequest slot = floorsState.deferredFloorRequest[i];
                if (slot == null) continue;
                // 上一个会话世代留下的请求不可能再由本会话执行（`AcceptSessionControl` 换 epoch 时
                // 不经过 `ResetFloorDescriptors`），显式丢弃并记账，不能让它一直重新武装。
                if (slot.epoch != sessionEpoch)
                {
                    floorsState.deferredFloorRequest[i] = null;
                    floorsState.deferredFloorCleared++;
                    LogBoth("FLOOR-DEFERRED-CLEARED pending=" + DeferredFloorPending() + " kind="
                        + DeferredFloorKindName(slot.kind) + " reason=cross-epoch epoch=" + slot.epoch
                        + " session=" + sessionEpoch + " at=" + where + " cleared=" + floorsState.deferredFloorCleared);
                    continue;
                }
                if (slot.floor <= loadedGeneration)
                {
                    floorsState.deferredFloorRequest[i] = null;
                    deferredFloorConsumed++;
                    LogBoth("FLOOR-DEFERRED-CONSUMED pending=" + DeferredFloorPending() + " kind="
                        + DeferredFloorKindName(slot.kind) + " floor=" + slot.floor
                        + " generation=" + loadedGeneration + " epoch=" + slot.epoch + " at=" + where);
                    continue;
                }
                floorsState.deferredFloorRearm++;
                followLoadTimer = 0f;
                pendingStartSeen = true;
                if (floorsState.deferredFloorLogs >= DeferredFloorLogLimit) continue;
                floorsState.deferredFloorLogs++;
                LogBoth("FLOOR-DEFERRED-REPLAY-ARMED pending=" + DeferredFloorPending() + " kind="
                    + DeferredFloorKindName(slot.kind) + " floor=" + slot.floor
                    + " generation=" + loadedGeneration + " epoch=" + slot.epoch + " at=" + where
                    + " rearm=" + floorsState.deferredFloorRearm + " (kept for the next host-authorized follow load)");
            }
        }

        private void ClearDeferredFloorRequests(string reason)
        {
            int pending = DeferredFloorPending();
            for (int i = 0; i < floorsState.deferredFloorRequest.Length; i++) floorsState.deferredFloorRequest[i] = null;
            if (pending == 0) return;
            floorsState.deferredFloorCleared += pending;
            LogBoth("FLOOR-DEFERRED-CLEARED pending=" + pending + " reason=" + reason
                + " cleared=" + floorsState.deferredFloorCleared);
        }

        internal static bool IsPastScene(string scene)
        {
            if (string.IsNullOrEmpty(scene)) return false;
            for (int i = 0; i < PastSceneNames.Length; i++)
                if (string.Equals(PastSceneNames[i], scene, StringComparison.Ordinal)) return true;
            return false;
        }

        private sealed class FloorDescriptor
        {
            public uint epoch;
            public int generation;
            public int seed;
            public int nextIndex;
            public string scene;
            public bool restart;
            public bool resume;
            public bool rainbow;
            public RunDifficultyRules difficultyRules;
            public byte[] pendingDifficultyPacket;
            public bool noFriendlyGoopDamage;
            public byte lobbyMembers;
            public byte bossRushMode;
            public byte cloneSlot;
            public byte pastMode;
            public byte arkReset;
            public byte shortcutFloor;
            public bool firstShortcutFloor;
            public byte[] ratSolution;
            public string customFloorKey;
        }

        private static bool ValidPastRoute(FloorDescriptor floor)
        {
            return floor.pastMode <= 3 && (floor.arkReset == 0
                || (BossRushRoutes.UsesOrdinaryLoader(floor.bossRushMode) && (floor.arkReset == 1 && IsPastScene(floor.scene)
                    || floor.arkReset == 2 && floor.scene == "tt_bullethell" && (floor.pastMode & 2) != 0)));
        }

        private static bool ValidShortcutRoute(FloorDescriptor floor)
        {
            return floor.shortcutFloor <= 4 && (!floor.firstShortcutFloor || floor.shortcutFloor != 0)
                && (floor.bossRushMode == 0 || floor.shortcutFloor == 0);
        }

        private static bool RatSolutionMatches(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != RatSolutionBytes || b.Length != RatSolutionBytes) return false;
            for (int i = 0; i < RatSolutionBytes; i++)
                if (a[i] != b[i]) return false;
            return true;
        }

        private static void RequireRatSolution(FloorDescriptor floor)
        {
            if (floor != null && floor.scene == ResourcefulRatScene && !ValidRatSolution(floor.ratSolution))
                throw new InvalidOperationException("Resourceful Rat floor is missing its shared maze solution.");
        }

        private static bool ValidRatSolution(byte[] solution)
        {
            if (solution == null || solution.Length != RatSolutionBytes) return false;
            // DungeonData.Direction: NORTH=0, EAST=2, SOUTH=4, WEST=6; the first room never uses WEST.
            for (int i = 0; i < solution.Length; i++)
                if (solution[i] != 0 && solution[i] != 2 && solution[i] != 4 && solution[i] != 6) return false;
            return solution[0] != 6;
        }

        private static byte[] CaptureRatSolution()
        {
            DungeonData.Direction[] native = GameManager.GetResourcefulRatSolution();
            if (native == null || native.Length != RatSolutionBytes) return null;
            byte[] solution = new byte[RatSolutionBytes];
            for (int i = 0; i < solution.Length; i++)
            {
                int direction = (int)native[i];
                if (direction != 0 && direction != 2 && direction != 4 && direction != 6) return null;
                solution[i] = (byte)direction;
            }
            return ValidRatSolution(solution) ? solution : null;
        }

        public static bool ResourcefulRatSolutionPrefix(ref DungeonData.Direction[] __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.currentFloorDescriptor == null
                || plugin.currentFloorDescriptor.scene != ResourcefulRatScene
                || plugin.currentFloorDescriptor.generation != (plugin.IsClient ? plugin.myFloor : plugin.hostFloorCounter)
                || plugin.currentFloorDescriptor.ratSolution == null) return true;
            DungeonData.Direction[] solution = new DungeonData.Direction[RatSolutionBytes];
            for (int i = 0; i < solution.Length; i++) solution[i] = (DungeonData.Direction)
                plugin.currentFloorDescriptor.ratSolution[i];
            __result = solution;
            return false;
        }

        private void InstallFloorHooks(Harmony harmony)
        {
            InstallRatMazeHooks(harmony);
            InstallBossRushFloorHooks(harmony);
            InstallHiddenFloorEntryHooks(harmony);
            InstallGunslingerRelayHooks(harmony);
            harmony.Patch(AccessTools.PropertyGetter(typeof(GameStatsManager), "IsRainbowRun"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcRainbowModeTranspiler"));
            harmony.Patch(typeof(GameManager).GetMethod("LoadCustomLevel"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("LoadCustomLevelHook")),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("LoadCustomLevelPostfix")),
                finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NativeFloorLoadFinalizer"));
            harmony.Patch(typeof(GameManager).GetMethod("GetResourcefulRatSolution"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("ResourcefulRatSolutionPrefix")));
            // #237：这两条入口改挂**记账版**前缀 —— 客机在非 follow 窗口仍然不许执行它们
            // （判据与 `ClientDelayedFloorGuard` 逐项相同，没有放宽），但这一次会把引擎的请求
            // 记进待办槽，而不是"挡掉就忘"。
            harmony.Patch(typeof(GameManager).GetMethod("DelayedLoadNextLevel"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("ClientDelayedFloorNextGuard")));
            harmony.Patch(typeof(GameManager).GetMethod("DelayedLoadCustomLevel"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("ClientDelayedFloorCustomGuard")));
            // P5-18（E1d）：Ark 是"决定全队去哪一层"的交互物，与本 mod 里电梯同性质
            // （`EtgMultiplayerExits.cs:64-70` 对客户端的 `DoDeparture` 也是直接拒绝）。
            // 客户端必须**在入口处**被拦住：原生在 `LoadCustomLevel` 之前已经跑完时空隧道 credits 与
            // `Pixelator.FadeToBlack(1f)`（`decompiled/ArkController.cs:410-426`），而客户端的
            // `LoadCustomLevelHook` 一律 `return false`（本文件 `:109`）⇒ 今天客户端碰 Ark 会永久黑屏软锁。
            MethodInfo arkInteract = typeof(ArkController).GetMethod("Interact",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (arkInteract != null)
                harmony.Patch(arkInteract, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin)
                    .GetMethod("ArkInteractPrefix", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)));
            else
                LogBoth("P5-18 Ark interact hook missing: ArkController.Interact not found");
            harmony.Patch(typeof(ArkController).GetMethod("OnEnteredRange"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("ArkEnteredRangePostfix")));
            MethodInfo platformDestroy = typeof(MovingPlatform).GetMethod("OnDestroy",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (platformDestroy != null)
                harmony.Patch(platformDestroy, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin)
                    .GetMethod("MovingPlatformOnDestroyPrefix", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)));
            else
                LogBoth("MovingPlatform.OnDestroy hook missing");
            harmony.Patch(AccessTools.Method(typeof(ArkController), "ResetPlayers"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ArkResetPlayersPrefix"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ArkResetPlayersPostfix"));
            MethodInfo foyerDoorTrigger = AccessTools.Method(typeof(FoyerGungeonDoor), "OnTriggered");
            if (foyerDoorTrigger != null)
                harmony.Patch(foyerDoorTrigger,
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "FoyerGungeonDoorTriggeredPrefix"));
            MethodInfo guideDogMethod = AccessTools.Method(typeof(GuidePastController), "HandleDogGoingNuts", Type.EmptyTypes);
            if (guideDogMethod != null)
                harmony.Patch(guideDogMethod,
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "GuidePastDogGoingNutsPrefix"));
            InstallHostCheckpointHooks(harmony);
            InstallRecoveryChallengeHooks(harmony);
            LogBoth("Explicit native floor destination hooks applied.");
        }

        private static void PruneActorSupportingPlatforms(GameActor actor, MovingPlatform removed, bool clearAll)
        {
            if (!actor) return;
            System.Collections.Generic.List<MovingPlatform> platforms = actor.SupportingPlatforms;
            if (platforms == null || platforms.Count == 0) return;
            SpeculativeRigidbody actorBody = actor.specRigidbody;
            for (int i = platforms.Count - 1; i >= 0; i--)
            {
                MovingPlatform plat = platforms[i];
                bool isDestroyed = !plat;
                if (!clearAll && !isDestroyed && !ReferenceEquals(plat, removed)) continue;
                if (!isDestroyed && actorBody != null)
                {
                    SpeculativeRigidbody platBody = plat.specRigidbody;
                    if (platBody != null) platBody.DeregisterCarriedRigidbody(actorBody);
                }
                platforms.RemoveAt(i);
            }
        }

        private static void PrunePlayerAndCompanions(PlayerController player, MovingPlatform removed, bool clearAll)
        {
            if (!player) return;
            PruneActorSupportingPlatforms(player, removed, clearAll);
            System.Collections.Generic.List<AIActor> comps = player.companions;
            if (comps == null) return;
            for (int c = 0; c < comps.Count; c++)
                PruneActorSupportingPlatforms(comps[c], removed, clearAll);
        }

        internal static void ClearStalePlayerSupportingPlatforms(GameManager gm, MovingPlatform removed, bool clearAll)
        {
            if (gm == null) return;
            PlayerController primary = gm.PrimaryPlayer;
            PlayerController[] players = gm.AllPlayers;
            bool sawPrimary = false;
            if (players != null)
            {
                for (int i = 0; i < players.Length; i++)
                {
                    PlayerController p = players[i];
                    if (!p) continue;
                    if (ReferenceEquals(p, primary)) sawPrimary = true;
                    PrunePlayerAndCompanions(p, removed, clearAll);
                }
            }
            if (!sawPrimary)
                PrunePlayerAndCompanions(primary, removed, clearAll);
        }

        public static void MovingPlatformOnDestroyPrefix(MovingPlatform __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return;
            GameManager gm = GameManager.Instance;
            if (gm == null) return;
            ClearStalePlayerSupportingPlatforms(gm, __instance, false);
        }

        // 客户端点 Ark：不执行原生流程（那会让它自己黑屏），只记数并说明原因。
        // 反例说明为什么不是"让原生跑完再纠偏"：`LoadCustomLevel` 被拦在黑洞之后，没有回程。
        public static bool ArkInteractPrefix(ArkController __instance, PlayerController interactor)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            GameManager gm = GameManager.Instance;
            if (gm != null && gm.CurrentLevelOverrideState == GameManager.LevelOverrideState.END_TIMES)
            {
                if (!plugin.IsClient && plugin.hosting && !gm.IsLoadingLevel
                    && __instance != null && interactor != null && interactor == gm.PrimaryPlayer
                    && interactor.CurrentRoom != null
                    && interactor.CurrentRoom.GetNearestInteractable(interactor.CenterPosition, 1f, interactor) == __instance)
                {
                    plugin.PrepareSequentialPastQueueOnArk();
                    plugin.BeginArkScene(__instance);
                    return true;
                }
                return false;
            }
            if (!plugin.IsClient) return true;
            plugin.floorsState.pastDoorRefusals++;
            if (plugin.floorsState.pastDoorRefusals <= PastDoorRefusalLogLimit)
                plugin.LogBoth("PAST-DOOR refused: the Ark decides the whole party's destination; only the host "
                    + "may start a Past (slot=" + plugin.mySlot + " refusals=" + plugin.floorsState.pastDoorRefusals + ")");
            return false;
        }

        public static void ArkEnteredRangePostfix(ArkController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return;
            if (GameManager.Instance.CurrentLevelOverrideState == GameManager.LevelOverrideState.END_TIMES)
            {
                int holders = !plugin.IsClient ? plugin.BuildPastBulletHoldersSnapshot().Count : 0;
                string hint = holders > 1
                    ? MenuText(
                        holders + " teammates hold the Bullet That Can Kill The Past. Each Past will run sequentially before final settlement.",
                        "检测到 " + holders + " 位队友持有过去的子弹，将按顺序逐一挑战各位的过去，全部完成后统一结算。")
                    : MenuText(
                        "Only the host aims and enters the Aimless Void. Past holders will challenge their Pasts sequentially before settlement.",
                        "由主机瞄准选择全队目的地，持有过去的子弹的队友将依次挑战过去，全部完成后结算。");
                TextBoxManager.ShowInfoBox(__instance.transform.position + new Vector3(0f, 2f, 0f),
                    __instance.transform, 5f, hint);
            }
            else if (plugin.IsClient)
                TextBoxManager.ShowInfoBox(__instance.transform.position + new Vector3(0f, 2f, 0f),
                    __instance.transform, 5f, MenuText("Only the host can enter the Aimless Void here.", "该入口只能由主机发起，客机不能自行进入。"));
        }

        private static readonly FieldInfo GuidePastDogField = AccessTools.Field(typeof(GuidePastController), "m_dog");

        private static System.Collections.IEnumerator EmptyPastCoroutine()
        {
            yield break;
        }

        public static bool GuidePastDogGoingNutsPrefix(GuidePastController __instance, ref System.Collections.IEnumerator __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null) return true;
            object dogObj = GuidePastDogField != null ? GuidePastDogField.GetValue(__instance) : null;
            if ((dogObj as UnityEngine.Object) == null)
            {
                __result = EmptyPastCoroutine();
                return false;
            }
            return true;
        }

        private int cachedParadoxInfiniteStarterGunId = -1;

        public static bool FoyerGungeonDoorTriggeredPrefix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.sessionStarted && plugin.CoopPastDuelActive())
                return false;
            return true;
        }

        private void CaptureParadoxInfiniteStarterGun(PlayerController player)
        {
            if (player == null || player.characterIdentity != PlayableCharacters.Eevee) return;
            if (cachedParadoxInfiniteStarterGunId >= 0) return;
            if (player.inventory != null && player.inventory.AllGuns != null)
            {
                for (int i = 0; i < player.inventory.AllGuns.Count; i++)
                {
                    Gun gun = player.inventory.AllGuns[i];
                    if (gun != null && gun.InfiniteAmmo && (gun.PreventStartingOwnerFromDropping || !gun.CanBeDropped))
                    {
                        cachedParadoxInfiniteStarterGunId = gun.PickupObjectId;
                        return;
                    }
                }
            }
            if (preArkLoadoutSnapshot != null && preArkLoadoutSnapshot.guns != null)
            {
                for (int i = 0; i < preArkLoadoutSnapshot.guns.Count; i++)
                {
                    Gun prefab = PickupObjectDatabase.GetById(preArkLoadoutSnapshot.guns[i].pickupId) as Gun;
                    if (prefab != null && prefab.InfiniteAmmo && (prefab.PreventStartingOwnerFromDropping || !prefab.CanBeDropped))
                    {
                        cachedParadoxInfiniteStarterGunId = prefab.PickupObjectId;
                        return;
                    }
                }
            }
        }

        private void ApplyCoopPastLoadoutAndCleanup(PlayerController player)
        {
            bool inCoopPast = GameManager.IsCoopPast || IsCoopPastScene();
            if (player == null || !inCoopPast) return;
            // Spec §7.3: Gun Soul hollow cleanup on fs_coop entry.
            if (player.healthHaver != null && (player.IsDarkSoulsHollow || player.healthHaver.CursedMaximum < float.MaxValue))
            {
                player.HandleDarkSoulsHollowTransition(false);
                player.healthHaver.CursedMaximum = float.MaxValue;
                if (player.stats != null) player.stats.RecalculateStats(player, true, false);
                if (player.characterIdentity == PlayableCharacters.Robot)
                    player.healthHaver.Armor = Mathf.Max(player.healthHaver.Armor, 6f);
                else
                    player.healthHaver.FullHeal();
            }
            // Vanilla fs_coop sets StripPlayerOnArrival = true for every character so all players
            // start unarmed and pick up the arena weapon symmetrically. Do not re-grant Bullet's
            // Blasphemy or Paradox's starter sidearm here.
        }

        public static void ArkResetPlayersPrefix(bool isGunslingerPast)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && GameManager.HasInstance && GameManager.Instance != null)
                plugin.CaptureParadoxInfiniteStarterGun(GameManager.Instance.PrimaryPlayer);
            if (plugin != null && plugin.sessionStarted && plugin.hosting && !plugin.IsClient)
            {
                plugin.pendingArkReset = isGunslingerPast ? (byte)2 : (byte)1;
                if (!isGunslingerPast) plugin.preArkLoadoutClearedByPriorPast = true;
            }
        }

        public static void ArkResetPlayersPostfix(bool isGunslingerPast)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || isGunslingerPast) return;
            if (GameManager.HasInstance && GameManager.Instance != null && GameManager.Instance.PrimaryPlayer != null)
                plugin.ApplyCoopPastLoadoutAndCleanup(GameManager.Instance.PrimaryPlayer);
        }

        private static void ResetArkPlayer(PlayerController player, byte reset)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null) plugin.CaptureParadoxInfiniteStarterGun(player);
            ArkController.IsResettingPlayers = true;
            try
            {
                if (reset == 1)
                {
                    player.ResetToFactorySettings(true, true);
                    player.CharacterUsesRandomGuns = false;
                    if (plugin != null)
                    {
                        plugin.preArkLoadoutClearedByPriorPast = true;
                        plugin.ApplyCoopPastLoadoutAndCleanup(player);
                    }
                }
                else if (reset == 2 && plugin != null)
                {
                    plugin.RestorePreArkLoadoutSnapshot(player);
                }
                player.IsVisible = true;
                player.ClearInputOverride("ark");
                player.ClearAllInputOverrides();
            }
            finally
            {
                ArkController.IsResettingPlayers = false;
            }
        }

        // 无参数判据（boss-rush 的 `DelayedLoadBossrushFloor` 挂载与离线夹具都按这个名字调用）。
        // #237 之后两条普通入口走下面两个**记账版**前缀，判据逐项相同，只是多记一条待办请求。
        public static bool ClientDelayedFloorGuard()
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin == null || !plugin.sessionStarted || !plugin.IsClient || plugin.followingHostLoad;
        }

        // #237：`DelayedLoadNextLevel` 是引擎自己发起的换层入口（`FoyerGungeonDoor.cs:122`、
        // `ExitController.cs:45`、`ElevatorDepartureController.cs:333` …）。客机在非 follow 窗口
        // 仍然**不能**执行它，但这一次把请求记进待办槽，等本端 follow 装载时消费。
        public static bool ClientDelayedFloorNextGuard(float delay)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            if (plugin.IsClient && !plugin.followingHostLoad)
            {
                plugin.DeferNativeFloorRequest(DeferredFloorDelayedNext, delay, null);
                return false;
            }
            // 主机：目的地（`dungeonFloors[nextLevelIndex]`）此刻已经确定、原生装载还没开始，
            // 这是描述符前移的真正注入点。客机不受影响（原判据逐项保留）。
            if (!plugin.IsClient) plugin.TryEarlyFloorDescriptor(true, null);
            return true;
        }

        // #237：同上，`DelayedLoadCustomLevel` 的入口（`ElevatorDepartureController.cs:324/327`、
        // `CrestDoorController.cs:138`、`TeleporterPrototypeItem.cs:168/174` …）。目的地由宿主决定，
        // 这里的 custom 只作为取证字段记进待办槽。
        public static bool ClientDelayedFloorCustomGuard(float delay, string customLevel)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            if (plugin.IsClient && !plugin.followingHostLoad)
            {
                plugin.DeferNativeFloorRequest(DeferredFloorDelayedCustom, delay, customLevel);
                return false;
            }
            // 主机：custom 参数本身就是 `LoadCustomLevel` 的原样入参 ⇒ 目的地已定，同上去前移。
            if (!plugin.IsClient) plugin.TryEarlyFloorDescriptor(false, customLevel);
            return true;
        }

        public static bool LoadCustomLevelHook(string custom, ref bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            // #237：客户端在这一行被挡下时，先把引擎的请求记进待办槽，再按**原判据**返回。
            // 注意这里也覆盖"内层入口"：原生 `LoadCustomLevel` 自己会置 `m_loadingLevel = true`
            // （`decompiled/GameManager.cs:1474`），挡在它外面既不会改这个标志，也不会留下半完成态。
            if (plugin.IsClient && !plugin.followingHostLoad)
                plugin.DeferNativeFloorRequest(DeferredFloorCustomLevel, 0f, custom);
            if (plugin.IsClient) return plugin.followingHostLoad;
            plugin.NotifyHostCustomLevelLoadedForSequentialPast(custom);
            if (!plugin.hosting || plugin.nativeFloorLoadDepth > 0) return true;
            if (plugin.hostFloorLoading) return false;
            FloorDescriptor floor = plugin.hostContinuationPending && custom == ResourcefulRatScene
                ? plugin.continuingHostCheckpoint.floor : plugin.DescribeNativeDestination(custom, false);
            if (floor == null) return true;
            if (plugin.TryBeginHostCheckpoint(floor, false, custom)) return false;
            plugin.BeginHostFloor(floor);
            plugin.nativeFloorLoadDepth++;
            __state = true;
            return true;
        }

        public static void LoadCustomLevelPostfix(bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            if (__state || plugin.followingHostLoad) plugin.OnAfterLoadNextLevel();
        }

        public static Exception NativeFloorLoadFinalizer(bool __state, Exception __exception)
        {
            if (__state && Instance != null && Instance.nativeFloorLoadDepth > 0) Instance.nativeFloorLoadDepth--;
            return __exception;
        }

        private FloorDescriptor DescribeNativeDestination(string custom, bool next)
        {
            FloorDescriptor floor = PreviewNativeDestination(custom, next);
            if (floor != null) floor.difficultyRules = LockOrGetFloorDifficulty(floor.epoch, (uint)floor.generation);
            return floor;
        }

        private FloorDescriptor PreviewNativeDestination(string custom, bool next)
        {
            GameManager gm = GameManager.Instance;
            if (gm == null || gm.dungeonFloors == null || gm.dungeonFloors.Count == 0 || NativeNextFloor == null) return null;
            int index = (int)NativeNextFloor.GetValue(gm);
            string scene = custom;
            if (next)
            {
                if (!string.IsNullOrEmpty(gm.InjectedLevelName)) scene = gm.InjectedLevelName;
                else
                {
                    if (GameManager.SKIP_FOYER && index == 0) index = 1;
                    if (index < 0 || index >= gm.dungeonFloors.Count) index = 0;
                    scene = gm.dungeonFloors[index].dungeonSceneName;
                }
            }
            GameLevelDefinition definition = gm.GetLevelDefinitionFromName(scene);
            if (definition == null || string.IsNullOrEmpty(definition.dungeonPrefabPath)) return null;
            int after = index;
            for (int i = 0; i < gm.dungeonFloors.Count; i++)
                if (gm.dungeonFloors[i] == definition) { after = i + 1; break; }
            // P5-18（E1a）：Past 场景只命中 `customFloors`，而原生 `LoadCustomLevel` 的 custom 分支
            // **不会**改 `nextLevelIndex`（`decompiled/GameManager.cs:1485-1518`），所以 `after` 会原样
            // 等于"站在 Forge 里时的 nextLevelIndex"（实测 20260920-152548-754：`nativeNext=6`）。
            // 接收端 `AcceptFloorDescriptor` 拿 `floor.nextIndex > gm.dungeonFloors.Count` 把描述符整个丢掉
            // （本文件 `:231`）⇒ 这里夹到 Count：今天 6 <= Count **恰好**过，属脆弱巧合（Forge 之后
            // nextLevelIndex 再涨一格，整个 Past 目的地就会静默消失）。不要因为"现在能过"删掉这一行。
            // LoadCustomLevel resets this custom route to index zero, unlike other custom floors.
            if (string.Equals(scene, "tt_tutorial", StringComparison.Ordinal)) after = 0;
            else if (IsPastScene(scene)) after = Math.Min(after, gm.dungeonFloors.Count);
            FloorDescriptor floor = new FloorDescriptor();
            floor.epoch = sessionEpoch;
            floor.generation = hostFloorCounter + 1;
            floor.seed = DerivedSeed(hostSeed, floor.generation);
            floor.nextIndex = after;
            floor.scene = scene;
            string customKey;
            if (CompatApi.CustomFloors.TryGetKey(scene, out customKey))
            {
                floor.customFloorKey = customKey;
                floor.nextIndex = Math.Min(Math.Max(0, after), gm.dungeonFloors.Count);
            }
            floor.bossRushMode = gm.CurrentGameMode == GameManager.GameMode.BOSSRUSH ? BossRushRoutes.OrdinaryNormal
                : gm.CurrentGameMode == GameManager.GameMode.SUPERBOSSRUSH ? BossRushRoutes.OrdinarySuper : (byte)0;
            floor.restart = nextFloorRestartsRun;
            floor.cloneSlot = teamCloneSlot;
            floor.pastMode = (byte)((GameManager.IsCoopPast ? 1 : 0) | (GameManager.IsGunslingerPast ? 2 : 0));
            floor.arkReset = pendingArkReset;
            if (gm.CurrentGameMode == GameManager.GameMode.SHORTCUT && floor.customFloorKey == null)
            {
                floor.shortcutFloor = (byte)gm.LastShortcutFloorLoaded;
                floor.firstShortcutFloor = gm.IsLoadingFirstShortcutFloor;
            }
            if (floor.scene == ResourcefulRatScene) floor.ratSolution = CaptureRatSolution();
            return floor;
        }

        // ================= #237 描述符前移：真正的"目的地已定"注入点 =================
        // 注入点不是电梯交互 `DoDeparture`：那一刻目的地**还没定**。
        //   `decompiled/ElevatorDepartureController.cs:494-513` 的 `DoDeparture` 只做
        //   "关门动画 + 全员 NoInput + PreventAllTeleports"，目的地要到门关完的
        //   `TransitionToDepart`（同文件 :287-341）才落到 `DelayedLoadNextLevel` /
        //   `DelayedLoadCustomLevel`。
        // 原生所有"团队换层"都汇聚到 `GameManager` 这两个入口，调用处为：
        //   `ElevatorDepartureController.cs:333`（下潜，`DelayedLoadNextLevel(0.5f)`）
        //   `ElevatorDepartureController.cs:324/327`（`tt_catacombs` / `tt_forge`）
        //   `ExitController.cs:45`（房间出口，`DelayedLoadNextLevel(0.5f)`）
        //   `FoyerGungeonDoor.cs:122` / `:118`（离开 Breach）
        // 这两个方法被调用时目的地**已经确定**：
        //   · custom 分支：参数本身就是 `LoadCustomLevel` 的原样入参（`GameManager.cs:1465`）；
        //   · next 分支：目的地是 `dungeonFloors[nextLevelIndex]`（`GameManager.cs:1968-1986`），
        //     而 `nextLevelIndex` 只由 `LoadNextLevel` 自己在 :1987 递增、或由 `SetNextLevelIndex`
        //     改动；`DelayedLoadNextLevel_CR`（:1920-1933）只等 `delay`，中途不碰它。
        // 因此此刻 `DescribeNativeDestination(...)` 的输入（hostSeed / hostFloorCounter+1 /
        // nextLevelIndex / 场景名）与稍后 `BeginHostFloor` 那次完全相同 ⇒ epoch/generation/seed/
        // scene 逐项一致，重复广播天然幂等（接收端 `AcceptFloorDescriptor` :686-687 只认更大的世代）。
        //
        // 但它**不能无条件前移**：主机在"目的地已定"和"原生装载开始"之间还会跑检查点屏障
        // （`LoadNextLevelHook` → `TryBeginHostCheckpoint`，`EtgMultiplayerMod.cs:1839`），
        // 而屏障的客机侧判据要求描述符晚于它的上传：
        //   `EtgMultiplayerCheckpointTransfer.cs:286` 的 `floor != myFloor + 1`（描述符一旦被接受，
        //   客机的 `myFloor` 就等于目的地世代，Prepare 会被静默拒收）；
        //   `EtgMultiplayerCheckpointTransfer.cs:346` 的 `myFloor >= client.floor`（客机会在收到
        //   描述符的那一刻释放屏障）。
        // 前移与屏障同时成立 ⇒ 主机等满 20 秒（:387）丢检查点。所以只在**确定不会建屏障**的换层上
        // 前移，判据一条没动（下面每条都与 `TryBeginHostCheckpoint` 的提前返回一一对应）。
        private bool HostEarlyFloorDescriptorAllowed(FloorDescriptor floor)
        {
            if (floor == null) return false;
            if (!recoveryRuntimeEnabled) return true;  // 整条检查点路径关闭
            if (checkpointLoadBypass) return true;     // CheckpointTransfer.cs:229
            if (floor.restart) return true;            // 同 :229
            if (hostContinuationPending) return true;  // 同 :230
            if (IsPastScene(floor.scene)) return true; // 同 :236（Past 不发检查点屏障）
            return false;
        }

        // 只在"目的地已定、原生装载未开始"时被两个 DelayedLoad* 前缀调用。
        private void TryEarlyFloorDescriptor(bool next, string custom)
        {
            if (!hosting || IsClient || !sessionStarted || sessionEpoch == 0) return;
            GameManager gm = GameManager.Instance;
            // `DelayedLoad*_CR` 自己的前置条件（decompiled/GameManager.cs:1907、:1922）：
            // 已经在加载时这次请求根本不会走到 `LoadNextLevel`/`LoadCustomLevel`，
            // 前移出去等于让客机等一个永远不会开始的目的地（180 秒预算到期即退会话）。
            if (gm == null || gm.IsLoadingLevel || gm.IsFoyer || hostFloorLoading || nativeFloorLoadDepth > 0) return;
            // Boss Rush 的目的地不来自 `dungeonFloors[nextLevelIndex]`，而是
            // `LoadCustomFlowForDebug` 的路由表（EtgMultiplayerBossRushFloors.cs:26 的
            // `BossRushRoutes.TryDescribe`）。用 `DescribeNativeDestination` 前移会广播一个
            // 形状不对的描述符，所以这两种模式一律不前移（它们本来走
            // `DelayedLoadBossrushFloor`，挂的是另一个前缀）。
            byte gameMode = (byte)gm.CurrentGameMode;
            if (gameMode == BossRushRoutes.Normal || gameMode == BossRushRoutes.Super) return;
            FloorDescriptor floor = PreviewNativeDestination(next ? null : custom, next);
            // 世代 1 带着大厅冻结掩码，而 `lobbyMembers` 只有 `BeginHostFloor` 才填（本文件 :613），
            // 前移会把首层的屏障语义改掉 ⇒ 首层永远不前移。
            if (floor == null || floor.generation < 2) return;
            if (floor.epoch == floorsState.earlyDescriptorEpoch && floor.generation == floorsState.earlyDescriptorFloor) return;
            if (!HostEarlyFloorDescriptorAllowed(floor))
            {
                floorsState.earlyDescriptorSkips++;
                if (floorsState.earlyDescriptorSkipFloor == floor.generation) return;
                floorsState.earlyDescriptorSkipFloor = floor.generation;
                LogBoth("FLOOR-DESCRIPTOR-EARLY-SKIP gen=" + floor.generation + " scene=" + floor.scene
                    + " reason=checkpoint-barrier-pending (descriptor stays at BeginHostFloor;"
                    + " moving it earlier would cancel the client's checkpoint upload) skips="
                    + floorsState.earlyDescriptorSkips);
                return;
            }
            floorsState.earlyDescriptorEpoch = floor.epoch;
            floorsState.earlyDescriptorFloor = floor.generation;
            int sent = SendEarlyFloorDescriptor(floor);
            floorsState.earlyDescriptorSends++;
            floorsState.earlyDescriptorAt = Time.unscaledTime;
            LogBoth("FLOOR-DESCRIPTOR-EARLY gen=" + floor.generation + " epoch=" + floor.epoch
                + " scene=" + floor.scene + " seed=" + floor.seed + " nativeNext=" + floor.nextIndex
                + " peers=" + sent + " sends=" + floorsState.earlyDescriptorSends
                + " (destination fixed, host native load not started)");
        }

        // 与 `BroadcastSessionState`（EtgMultiplayerSession.cs:950-956）逐项相同的发送形状，
        // 包括 `hostResumeRequired` 那一位；区别只是它不改主机自己的 `currentFloorDescriptor`。
        private int SendEarlyFloorDescriptor(FloorDescriptor floor)
        {
            int sent = 0;
            if (!hosting || IsClient || floor == null) return 0;
            floor.difficultyRules = LockOrGetFloorDifficulty(floor.epoch, (uint)floor.generation);
            floor.noFriendlyGoopDamage = !FoyerLobbyRules.FriendlyGoopDamageAllowed(lobbyRules);
            byte[] template;
            if (!TryBuildFloorDescriptor(floor, "SendEarlyFloorDescriptor", out template)) return 0;
            foreach (Peer peer in peers.Values)
            {
                if (peer.assignedSlot <= 0 || peer.lastRx >= EffectivePeerTimeout(peer)) continue;
                byte[] packet = new byte[template.Length];
                Array.Copy(template, packet, template.Length);
                packet[25] = peer.hostResumeRequired ? (byte)1 : (byte)0;
                SendTo(packet, peer.handle);
                sent++;
            }
            return sent;
        }

        // ---- FLOOR-TIMING：两端各一条（外加两条里程碑），每层每端有界 ----
        private static long FloorTimingWallMs()
        {
            return (long)DateTime.Now.TimeOfDay.TotalMilliseconds;
        }

        private static string FloorTimingDeltaMs(float later, float earlier)
        {
            if (later < 0f || earlier < 0f) return "none";
            float delta = (later - earlier) * 1000f;
            if (float.IsNaN(delta) || float.IsInfinity(delta)) return "none";
            return Mathf.RoundToInt(delta).ToString();
        }

        private void BeginHostFloorTiming(FloorDescriptor floor)
        {
            floorTimingHostFloor = floor.generation;
            floorsState.floorTimingHostEpoch = floor.epoch;
            floorsState.floorTimingHostBroadcastAt = Time.unscaledTime;
            floorsState.floorTimingHostBroadcastWall = FloorTimingWallMs();
            // 这一层的描述符是不是"前移"出去的，按前移时记下的幂等键判定（不是按时间先后猜）。
            floorsState.floorTimingHostEarlyAt =
                floorsState.earlyDescriptorEpoch == floor.epoch && floorsState.earlyDescriptorFloor == floor.generation
                    ? floorsState.earlyDescriptorAt : -1f;
            floorsState.floorTimingHostLogged = false;
            floorsState.floorTimingHostPeerReadyAt = -1f;
        }

        private void LogHostFloorTiming()
        {
            if (floorsState.floorTimingHostLogged || floorsState.floorTimingHostBroadcastAt < 0f) return;
            floorsState.floorTimingHostLogged = true;
            bool early = floorsState.floorTimingHostEarlyAt >= 0f;
            LogBoth("FLOOR-TIMING role=host event=load-end gen=" + floorTimingHostFloor
                + " epoch=" + floorsState.floorTimingHostEpoch
                + " scene=" + (currentFloorDescriptor == null ? "?" : currentFloorDescriptor.scene)
                + " early=" + (early ? 1 : 0)
                + " earlyLeadMs=" + (early ? FloorTimingDeltaMs(floorsState.floorTimingHostBroadcastAt, floorsState.floorTimingHostEarlyAt)
                    : "none")
                + " descriptorWallMs=" + floorsState.floorTimingHostBroadcastWall
                // 主机这一端的"广播"就是原生装载入口本身（`BeginHostFloor` 由 `LoadNextLevel` /
                // `LoadCustomLevel` 的 Harmony 前缀调用），所以它同时也是 load-start。
                + " loadMs=" + FloorTimingDeltaMs(Time.unscaledTime, floorsState.floorTimingHostBroadcastAt)
                + " earlySendsTotal=" + floorsState.earlyDescriptorSends + " earlySkipsTotal=" + floorsState.earlyDescriptorSkips
                + " peerReady=" + (floorsState.floorTimingHostPeerReadyAt >= 0f
                    ? FloorTimingDeltaMs(floorsState.floorTimingHostPeerReadyAt, floorsState.floorTimingHostBroadcastAt) : "none")
                + " wallMs=" + FloorTimingWallMs());
        }

        private void BeginClientFloorTiming(FloorDescriptor floor)
        {
            floorsState.floorTimingClientFloor = floor.generation;
            floorsState.floorTimingClientEpoch = floor.epoch;
            floorsState.floorTimingClientDescriptorAt = Time.unscaledTime;
            floorsState.floorTimingClientDescriptorWall = FloorTimingWallMs();
            floorsState.floorTimingClientTimerAt = -1f;
            floorsState.floorTimingClientSnapshotAt = -1f;
            floorsState.floorTimingClientLoadStartAt = -1f;
            floorsState.floorTimingClientLoadEndAt = -1f;
            floorsState.floorTimingClientReadyAt = -1f;
            floorsState.floorTimingClientLogged = false;
        }

        private void LogClientFloorTimingLoadEnd()
        {
            if (floorsState.floorTimingClientLogged || floorsState.floorTimingClientDescriptorAt < 0f) return;
            floorsState.floorTimingClientLogged = true;
            LogBoth("FLOOR-TIMING role=client event=load-end gen=" + floorsState.floorTimingClientFloor
                + " epoch=" + floorsState.floorTimingClientEpoch
                + " scene=" + (currentFloorDescriptor == null ? "?" : currentFloorDescriptor.scene)
                + " descriptorWallMs=" + floorsState.floorTimingClientDescriptorWall
                + " descriptorToLoadStartMs=" + FloorTimingDeltaMs(floorsState.floorTimingClientLoadStartAt, floorsState.floorTimingClientDescriptorAt)
                + " startup=[timerMs=" + FloorTimingDeltaMs(floorsState.floorTimingClientTimerAt, floorsState.floorTimingClientDescriptorAt)
                + ",snapshotWaitMs=" + FloorTimingDeltaMs(floorsState.floorTimingClientSnapshotAt, floorsState.floorTimingClientTimerAt)
                + ",prepareMs=" + FloorTimingDeltaMs(floorsState.floorTimingClientLoadStartAt, floorsState.floorTimingClientSnapshotAt) + "]"
                + " loadMs=" + FloorTimingDeltaMs(floorsState.floorTimingClientLoadEndAt, floorsState.floorTimingClientLoadStartAt)
                + " wallMs=" + FloorTimingWallMs());
        }

        private void LogClientFloorTimingReadySent()
        {
            if (floorsState.floorTimingClientReadyAt < 0f || floorsState.floorTimingClientDescriptorAt < 0f) return;
            LogBoth("FLOOR-TIMING role=client event=ready-sent gen=" + floorsState.floorTimingClientFloor
                + " epoch=" + floorsState.floorTimingClientEpoch + " slot=" + mySlot
                + " loadEndToReadyMs=" + FloorTimingDeltaMs(floorsState.floorTimingClientReadyAt, floorsState.floorTimingClientLoadEndAt)
                + " descriptorToReadyMs=" + FloorTimingDeltaMs(floorsState.floorTimingClientReadyAt, floorsState.floorTimingClientDescriptorAt)
                + " wallMs=" + FloorTimingWallMs());
        }

        private void LogHostPeerFloorTiming(int slot, float now)
        {
            if (floorsState.floorTimingHostPeerReadyAt >= 0f || floorsState.floorTimingHostBroadcastAt < 0f) return;
            floorsState.floorTimingHostPeerReadyAt = now;
            LogBoth("FLOOR-TIMING role=host event=peer-ready gen=" + hostFloorCounter
                + " epoch=" + sessionEpoch + " slot=" + slot
                + " descriptorToPeerReadyMs=" + FloorTimingDeltaMs(now, floorsState.floorTimingHostBroadcastAt)
                + " wallMs=" + FloorTimingWallMs());
        }

        // BBC1 is checked against runId on both ends. Use the admitted wire session and
        // epoch, never a client-local random id; a seat rebind must not reset spent blanks.
        private Guid GameplayRunId()
        {
            byte[] bytes = wireSessionId.ToByteArray();
            WriteFloorsWire(bytes, 0, sessionEpoch);
            return new Guid(bytes);
        }

        private void BeginHostFloor(FloorDescriptor floor)
        {
            RequireRecovery(FlushRecoveryWrites(), "Cannot begin host floor before recovery writes complete.");
            floor.difficultyRules = LockOrGetFloorDifficulty(floor.epoch, (uint)floor.generation);
            floor.rainbow = floor.difficultyRules.HasFlag(RunDifficultyRules.FlagRainbow);
            floor.noFriendlyGoopDamage = !FoyerLobbyRules.FriendlyGoopDamageAllowed(lobbyRules);
            RequireRatSolution(floor);
            pendingArkReset = 0;
            PrepareCoopFloorLoad(floor.generation);
            ResetLayoutForHostFloor();
            nextFloorRestartsRun = false;
            ClearEnemies();
            ResetMapTeleportPending();
            currentFloorDescriptor = floor;
            ApplyAuthoritativeFloorDifficulty(floor.difficultyRules);
            teamCloneSlot = 0;
            if (floor.generation == 1)
                floor.lobbyMembers = FoyerLobbyRules.Count(lobbyLoadMembers) >= 2 ? lobbyLoadMembers : (byte)0;
            sessionAuthority.PublishHostFloor(floor.generation);
            AdvanceSharedKeysFloor(hostFloorCounter);
            ResetBlankBossCapForNewFloor(hostFloorCounter);
            ResetPitSweepFloorState(true);
            ResetHeartStorageFloor();
            hostFloorLoading = true;
            HoldLobbyLoadInput();
            InitializeSeed(floor.seed);
            // FLOOR-TIMING：这一行就是主机"广播描述符 + 原生装载开始"的时刻（两者同一个调用栈）。
            BeginHostFloorTiming(floor);
            BroadcastSessionState();
            LogBoth("World " + floor.generation + " destination=" + floor.scene + " seed=" + floor.seed
                + " nativeNext=" + floor.nextIndex + " bossRushMode=" + floor.bossRushMode);
            if (IsPastScene(floor.scene))
            {
                // P5-18 判据：`BeginHostFloor` 每层只跑一次 ⇒ 这一行每层恰好一条（有界）。
                floorsState.pastDestinations++;
                PlayerController local = GameManager.Instance != null ? GameManager.Instance.PrimaryPlayer : null;
                LogBoth("PAST-ENTER scene=" + floor.scene + " gen=" + floor.generation + " star=self char="
                    + (local == null ? "unknown" : local.characterIdentity.ToString())
                    + " participants=" + (CountAssigned() + 1) + " following=0 destinations=" + floorsState.pastDestinations);
            }
        }

        private bool TryBuildFloorDescriptor(FloorDescriptor floor, string source, out byte[] packet)
        {
            packet = null;
            if (floor == null) return false;
            try
            {
                packet = BuildFloorDescriptor(floor);
                return true;
            }
            catch (InvalidOperationException error)
            {
                float now = Time.unscaledTime;
                if (now >= floorsState.floorDescriptorInvalidLogAt)
                {
                    floorsState.floorDescriptorInvalidLogAt = now + 5f;
                    LogBoth("FLOOR-DESC-SKIP source=" + source + " scene=" + (floor.scene ?? "")
                        + " customKey=" + (floor.customFloorKey ?? "") + " error=" + error.Message);
                }
                return false;
            }
        }

        private static byte[] BuildFloorDescriptor(FloorDescriptor floor)
        {
            RequireRatSolution(floor);
            string wireDestination;
            bool customDestination;
            if (!CompatCustomFloorWire.TrySelectHostWireDestination(floor.scene, floor.customFloorKey,
                floor.bossRushMode, floor.pastMode, floor.arkReset, floor.shortcutFloor,
                out wireDestination, out customDestination))
                throw new InvalidOperationException("Invalid custom floor destination: " + floor.scene);
            byte[] scene = Encoding.ASCII.GetBytes(wireDestination);
            byte[] packet = new byte[CompatCustomFloorWire.HeaderBytes + scene.Length + (!customDestination && floor.scene == ResourcefulRatScene ? RatSolutionBytes : 0)];
            WriteFloorsWire(packet, 0, Magic);
            packet[4] = MsgFloorDescriptor;
            packet[5] = floor.cloneSlot;
            packet[6] = (byte)scene.Length;
            packet[7] = (byte)(floor.pastMode | (floor.arkReset << 2)
                | (floor.shortcutFloor << 4) | (floor.firstShortcutFloor ? 128 : 0));
            WriteFloorsWire(packet, 8, floor.epoch);
            WriteFloorsWire(packet, 12, floor.generation);
            WriteFloorsWire(packet, 16, floor.seed);
            WriteFloorsWire(packet, 20, floor.nextIndex);
            packet[24] = (byte)((floor.restart ? 1 : 0) | (floor.difficultyRules.HasFlag(RunDifficultyRules.FlagRainbow) ? 2 : 0)
                | (customDestination ? CompatCustomFloorWire.FlagCustomDestination : 0)
                | (floor.noFriendlyGoopDamage ? CompatCustomFloorWire.FlagNoFriendlyGoopDamage : 0));
            packet[25] = floor.resume ? (byte)1 : (byte)0;
            packet[26] = floor.resume ? (byte)0 : floor.lobbyMembers;
            packet[27] = floor.bossRushMode;
            DifficultyRulesWire.Write(packet, 28, floor.difficultyRules);
            Array.Copy(scene, 0, packet, CompatCustomFloorWire.HeaderBytes, scene.Length);
            if (!customDestination && floor.scene == ResourcefulRatScene)
                Array.Copy(floor.ratSolution, 0, packet, CompatCustomFloorWire.HeaderBytes + scene.Length, RatSolutionBytes);
            return packet;
        }

        private static bool IsFloorDescriptorPacket(byte[] data)
        {
            return CompatCustomFloorWire.IsCompletePacket(data);
        }

        private void AcceptFloorDescriptor(byte[] packet)
        {
            if (!CompatCustomFloorWire.IsCompletePacket(packet)) return;
            string resolvedScene, resolvedCustomKey;
            bool isCustomDestination;
            CompatCustomFloorRejectReason customReject;
            if (!CompatCustomFloorWire.TryResolveClientWireDestination(packet, CompatApi.CustomFloors,
                out resolvedScene, out resolvedCustomKey, out isCustomDestination, out customReject))
            {
                if (customReject == CompatCustomFloorRejectReason.UnregisteredDestination)
                {
                    connectionState.SetLinkError("Missing local custom floor destination: " + resolvedCustomKey);
                    LogBoth("CUSTOM-FLOOR-REFUSED key=" + resolvedCustomKey
                        + " gen=" + BitConverter.ToInt32(packet, 12)
                        + " epoch=" + BitConverter.ToUInt32(packet, 8)
                        + " reason=unregistered-local-destination (no fallback; readiness remains false)");
                }
                return;
            }
            FloorDescriptor floor = new FloorDescriptor();
            floor.epoch = BitConverter.ToUInt32(packet, 8);
            floor.generation = BitConverter.ToInt32(packet, 12);
            floor.seed = BitConverter.ToInt32(packet, 16);
            floor.nextIndex = BitConverter.ToInt32(packet, 20);
            floor.scene = resolvedScene;
            floor.customFloorKey = resolvedCustomKey;
            floor.restart = (packet[24] & 1) != 0;
            floor.pendingDifficultyPacket = packet;
            floor.noFriendlyGoopDamage = (packet[24] & CompatCustomFloorWire.FlagNoFriendlyGoopDamage) != 0;
            floor.resume = packet[25] == 1;
            floor.lobbyMembers = packet[26];
            floor.bossRushMode = packet[27];
            floor.cloneSlot = packet[5];
            floor.pastMode = (byte)(packet[7] & 3);
            floor.arkReset = (byte)((packet[7] >> 2) & 3);
            floor.shortcutFloor = (byte)((packet[7] >> 4) & 7);
            floor.firstShortcutFloor = (packet[7] & 128) != 0;
            if (!isCustomDestination && floor.scene == ResourcefulRatScene)
            {
                if (packet.Length != CompatCustomFloorWire.HeaderBytes + floor.scene.Length + RatSolutionBytes) return;
                floor.ratSolution = new byte[RatSolutionBytes];
                Array.Copy(packet, CompatCustomFloorWire.HeaderBytes + floor.scene.Length, floor.ratSolution, 0, RatSolutionBytes);
                if (!ValidRatSolution(floor.ratSolution)) return;
            }
            if (floor.epoch == 0 || floor.generation < 1 || floor.generation > ushort.MaxValue
                || floor.seed < 0 || floor.nextIndex < 0 || floor.nextIndex > 100
                || (isCustomDestination
                    ? (packet[24] & ~CompatCustomFloorWire.ValidFlagsMask) != 0
                    : (packet[24] & ~CompatCustomFloorWire.ValidVanillaFlagsMask) != 0)
                || packet[25] > 1 || floor.cloneSlot > MaxPeers + 1
                || !BossRushRoutes.ValidDestination(floor.bossRushMode, floor.nextIndex, floor.scene)
                || !ValidPastRoute(floor)
                || !ValidShortcutRoute(floor)
                || (floor.restart && floor.generation != 1)
                || (floor.restart && floor.resume)
                || (floor.lobbyMembers != 0 && (floor.generation != 1 || floor.resume
                    || (floor.lobbyMembers & 1) == 0 || (floor.lobbyMembers & 0xF0) != 0
                    || FoyerLobbyRules.Count(floor.lobbyMembers) < 2))) return;
            if (!isCustomDestination)
            {
                for (int i = 0; i < floor.scene.Length; i++)
                {
                    char c = floor.scene[i];
                    if (!(char.IsLetterOrDigit(c) || c == '_')) return;
                }
            }
            GameManager gm = GameManager.Instance;
            if (gm != null && gm.dungeonFloors != null && gm.dungeonFloors.Count > 0)
            {
                if (!FloorDestinationAvailable(floor, gm)) return;
            }
            QueueRecoveryFloor(floor);
        }

        // #20261210-r2 #06: isolates a just-failed (epoch, generation) after a timeout/invalid-layout
        // foyer return so periodic host descriptor broadcasts do not immediately re-admit the same
        // failed generation while keeping subsequent new runs (new epoch), floor advances, or new
        // wire sessions unblocked. Keep as a private field; never pass by value or expose as a property.
        internal struct TimedOutFloorGate
        {
            public bool active;
            public uint epoch;
            public int generation;
            public Guid wireSession;

            public void Arm(uint floorEpoch, int floorGeneration, Guid sessionWireId)
            {
                if (floorEpoch == 0 || floorGeneration < 1) return;
                active = true;
                epoch = floorEpoch;
                generation = floorGeneration;
                wireSession = sessionWireId;
            }

            public void Clear()
            {
                active = false;
                epoch = 0u;
                generation = 0;
                wireSession = Guid.Empty;
            }

            public bool ShouldSuppressAndUpdate(uint incomingEpoch, int incomingGeneration, Guid currentWireSession)
            {
                if (!active) return false;
                if (currentWireSession != wireSession)
                {
                    Clear();
                    return false;
                }
                int epochDelta = unchecked((int)(incomingEpoch - epoch));
                if (epochDelta > 0 || (epochDelta == 0 && incomingGeneration > generation))
                {
                    Clear();
                    return false;
                }
                return true;
            }
        }

        private void ArmTimedOutFloorGate(FloorDescriptor floor, string reason)
        {
            if (floor == null) return;
            ArmTimedOutFloorGate(floor.epoch, floor.generation, reason);
        }

        private void ArmTimedOutFloorGate(uint floorEpoch, int floorGeneration, string reason)
        {
            if (floorEpoch == 0 || floorGeneration < 1) return;
            floorsState.timedOutFloorGate.Arm(floorEpoch, floorGeneration, wireSessionId);
            floorsState.timedOutFloorSuppressLogged = 0;
            LogBoth("FLOOR-RECOVERY-GATE armed epoch=" + floorEpoch + " gen=" + floorGeneration
                + " reason=" + (reason ?? ""));
        }

        private void ClearTimedOutFloorGate()
        {
            floorsState.timedOutFloorGate.Clear();
            floorsState.timedOutFloorSuppressLogged = 0;
        }

        private bool ShouldSuppressTimedOutFloor(FloorDescriptor floor)
        {
            if (floor == null) return false;
            if (!floorsState.timedOutFloorGate.ShouldSuppressAndUpdate(floor.epoch, floor.generation, wireSessionId))
                return false;
            if (floorsState.timedOutFloorSuppressLogged == 0)
            {
                floorsState.timedOutFloorSuppressLogged++;
                LogBoth("FLOOR-RECOVERY-GATE suppressed re-entry of failed floor epoch=" + floor.epoch
                    + " gen=" + floor.generation + " scene=" + (floor.scene ?? "")
                    + " (waiting for new session or newer floor)");
            }
            return true;
        }

        private void QueueRecoveryFloor(FloorDescriptor floor)
        {
            // A descriptor may outrun the initial slot assignment on UDP. Wait for
            // the host's next descriptor rather than binding to an empty wire session.
            if (wireSessionId == Guid.Empty || ShouldSuppressTimedOutFloor(floor)) return;
            bool newSession = !sessionStarted || floor.epoch != sessionEpoch;
            if (sessionStarted && newSession && unchecked((int)(floor.epoch - sessionEpoch)) < 0) return;
            if (!newSession && currentFloorDescriptor != null && floor.generation <= currentFloorDescriptor.generation)
                return;
            if (!newSession && floor.generation < myFloor) return;
            if (floorsState.pendingRecoveryFloor != null && (unchecked((int)(floor.epoch - floorsState.pendingRecoveryFloor.epoch)) < 0
                || (floor.epoch == floorsState.pendingRecoveryFloor.epoch && floor.generation <= floorsState.pendingRecoveryFloor.generation))) return;
            // The transport may reuse its receive buffer while recovery writes drain.
            floor.pendingDifficultyPacket = (byte[])floor.pendingDifficultyPacket.Clone();
            floorsState.pendingRecoveryFloor = floor;
            floorsState.pendingRecoveryFloorWire = wireSessionId;
            floorsState.pendingRecoveryFloorPeer = manualPeer;
        }

        private void TickRecoveryFloor()
        {
            if (pendingFoyerRestart) return;
            FloorDescriptor floor = floorsState.pendingRecoveryFloor;
            if (floor == null) return;
            if (!IsClient || floorsState.pendingRecoveryFloorWire != wireSessionId || !floorsState.pendingRecoveryFloorPeer.Equals(manualPeer))
            {
                floorsState.pendingRecoveryFloor = null;
                return;
            }
            bool captureClient = sessionStarted && currentFloorDescriptor != null && myFloor > 0
                && lastFollowedFloor == myFloor && !clientRecoveryRequired && !clientHostResumeRequired;
            if (!FlushRecoveryWrites(captureClient)) return;
            floorsState.pendingRecoveryFloor = null;
            ApplyRecoveryFloor(floor);
        }

        private void ApplyRecoveryFloor(FloorDescriptor floor)
        {
            string reason;
            if (!DifficultyRulesWire.TryRead(floor.pendingDifficultyPacket, 28, DifficultyRulesWire.ByteLength,
                true, out floor.difficultyRules, out reason)) return;
            floor.rainbow = floor.difficultyRules.HasFlag(RunDifficultyRules.FlagRainbow);
            if (floor.rainbow != ((floor.pendingDifficultyPacket[24] & CompatCustomFloorWire.FlagRainbow) != 0)) return;
            floor.pendingDifficultyPacket = null;
            GameManager gm = GameManager.Instance;
            bool newSession = !sessionStarted || floor.epoch != sessionEpoch;
            bool lobbyFirstLoad = newSession && floor.lobbyMembers != 0;
            byte arkReset = !newSession && floor.generation > myFloor && !floor.resume
                && (!clientRecoveryRequired || clientRecoveryApplied)
                && !clientHostResumeRequired && gm != null && gm.PrimaryPlayer != null
                ? floor.arkReset : (byte)0;
            TraceFloorTransition("superseded", true);
            // A newer descriptor supersedes the old readiness waiter, not the native coroutine.
            // Tick still waits for gm.IsLoadingLevel before invoking the new destination.
            clientLoadingFloor = null;
            if (!newSession && floor.generation > myFloor)
            {
                ClearClientInventoryPreparation();
                BeginBlankFloorNamespace(myFloor, floor.generation);
                ResetHeartStorageFloor();
            }
            ReleaseClientCheckpoint();
            if (newSession)
            {
                ResetClientRecoveryForEpoch(floor.epoch);
                ResetRemotePoseState("floor-descriptor-epoch");
                ResetCombatSession();
                ResetFloorDescriptors();
                ResetSequentialPastQueue(true);
                sessionAuthority.AcceptClientEpoch(floor.epoch);
                runId = GameplayRunId();
                ResetSharedKeysForNewRun();
                ResetBlankBossCapForNewRun();
                if (floor.restart) runBranchId = Guid.Empty;
                if (floor.restart || !floor.resume) ResetIncomeState();
                sessionAuthority.ResetLocalFloor();
                ResetHeartStorageSession();
                // Entry checkpoints do not contain the current mutable world. Even the same
                // destination and seed must pass through native generation and input readiness.
                lastFollowedFloor = 0;
            }
            else if (floor.generation > myFloor)
            {
                if (floor.cloneSlot != 0) BeginLocalClone(floor.generation, floor.cloneSlot);
                PrepareCoopFloorLoad(floor.generation);
            }
            if (floor.resume)
            {
                clientHostResumeRequired = true;
                clientRecoveryRequired = false;
                pendingClientJournal = null;
            }
            if (newSession && floor.restart && gm != null && gm.PrimaryPlayer != null)
            {
                networkRestartLockedPlayer = gm.PrimaryPlayer;
                networkRestartLockedPlayer.SetInputOverride("etgm-network-restart");
                networkRestartInputHeld = true;
            }
            ClearEnemies();
            ResetMapTeleportPending();
            currentFloorDescriptor = floor;
            ApplyAuthoritativeFloorDifficulty(floor.difficultyRules);
            // Capture the outgoing character while the restart input lock still owns it.
            if (newSession) RefreshBossFlagProgressRun();
            if (floor.noFriendlyGoopDamage)
                lobbyRules = (byte)(lobbyRules & ~FoyerLobbyRules.RuleFriendlyGoopDamage);
            else
                lobbyRules = (byte)(lobbyRules | FoyerLobbyRules.RuleFriendlyGoopDamage);
            clientArkReset = arkReset;
            // FLOOR-TIMING：客机收到描述符的时刻（全部既有判据都已经过了才会走到这里）。
            BeginClientFloorTiming(floor);
            if (lobbyFirstLoad)
            {
                lobbyLoadMembers = floor.lobbyMembers;
                lobbyGameplayBegun = false;
                lobbyGameplayBeginSeen = mySlot > 0 && (floor.lobbyMembers & (1 << mySlot)) == 0;
                lobbyLoadDeadline = Time.unscaledTime + 120f;
                lobbyLoadStartedAt = Time.unscaledTime;
            }
            else if (floor.generation > 1 && lobbyLoadMembers != 0 && !lobbyGameplayBegun)
            {
                // #330：客机已跟到同一会话更新的世代，首层屏障的 begin/超时/提示都只认 generation 1，
                // 再也不会放行；与描述符同帧竞争而丢失的 begin 会把 etgm-lobby-load 留到整局结束。
                lobbyGameplayBegun = true;
                ReleaseLobbyLoadInput();
                LogBoth("LOBBY GAMEPLAY_BEGIN client epoch=" + sessionEpoch
                    + " via=descriptor gen=" + floor.generation + " beginSeen=" + lobbyGameplayBeginSeen);
            }
            HoldLobbyLoadInput();
            sessionAuthority.PublishClientFloor(floor.generation);
            AdvanceSharedKeysFloor(myFloor);
            ResetBlankBossCapForNewFloor(myFloor);
            clientHotJoinWarpPending = newSession && !floor.restart && !floor.resume
                && !clientRecoveryRequired && !clientHostResumeRequired
                && (floor.generation > 1 || floor.lobbyMembers == 0
                    || mySlot == 0 || (floor.lobbyMembers & (1 << mySlot)) == 0);
            clientHotJoinWarpFloor = clientHotJoinWarpPending ? floor.generation : 0;
            BeginClientFloorWait(floor);
            sessionSeedCache = floor.seed;
            // #237：描述符这条主线**不再有固定延时**，改成"条件满足即走"。
            // 置 `0f` = 窗口已到期：下面 `TickExplicitFloor` 的 gate（:1378 `followLoadTimer > 0f`）
            // 当场放行，本层唯一还要等的前置就是真实事件 —— `ClientGenAuthorityReadyForFloor`
            // （:1392）：本层主机权威快照按 offset+位图收齐、SHA256 逐片校验通过、并且已装进覆盖表。
            // 它比"等 1.5 秒"强：那份快照只有在**主机自己的楼层原生就绪、生成诊断关窗**那一刻才被
            // 捕获（EtgMultiplayerLayoutBarrier.cs:324-331 → CaptureHostGenAuthoritySnapshot），也就是
            // 它成立时"主机已经加载完这一层"；而 1.5 秒连"主机开始加载"都保证不了。
            // 原来那个 1.5f 是"客机不要抢在主机前面自己 LoadNextLevel"的墙钟替代品（旧语义见
            // EtgMultiplayerMod.cs:899 的 `delayed LoadNextLevel (client follow)`，唯一消费点曾是
            // Mod.cs:3007-3019 那次客机自发的 `gm.LoadNextLevel()`）：今天"主机已经开始原生加载"
            // 已经由描述符本身保证 —— 普通路径的广播就发生在 `BeginHostFloor` 里，而它由
            // `LoadNextLevel`/`LoadCustomLevel` 的 Harmony 前缀同步调用（Floors.cs:338-356、:606-620）；
            // 超前广播（`FLOOR-TIMING early=1`）时描述符早于主机加载，则由下面的快照门兜住。
            // 协议里也没有"主机开始加载"这种单独报文（Msg* 表里描述符之后只有 MsgGenAuthority /
            // MsgCheckpoint），所以快照门就是客机可观测的最强真实事件。
            // 保留 `0f` 而不是 `-1f`：这个字段同时充当"客机正处于换层窗口"的既有判据
            // （Currency.cs:447/516/618、DoorLock.cs:682、Goop.cs:1642、Vitals.cs:240、Pickups.cs:293、
            // Mod.cs:1761/2776/2786/2845/6659 都按 `>= 0f` 判），置 -1 会放宽它们。
            // 真正的定时器只保留在"必须靠时间退避"或"根本没有描述符可等"的路径上：本文件 :1466
            // （原生入口抛异常后的有界重试）、Mod.cs:3031（客机回 Foyer 后的旧跟随）、
            // Session.cs:1100（旧 MsgSessionStart/MsgFloorSync 跟随，已整体退役——策略表与 ControlScopedTypes 已移除，仅保留旧端接收解析与首层判据）。
            followLoadTimer = 0f;
            pendingStartSeen = gm == null || gm.PrimaryPlayer == null || gm.IsLoadingLevel;
            floorReadySendTimer = 0f;
            hasPendingRoomSeal = false;
            ResetPitSweepFloorState(false);
            InvalidateRemoteFloorPosition();
            BeginFloorTransitionTrace(floor);
            LogBoth("Accepted world " + floor.generation + " destination=" + floor.scene + " seed=" + floor.seed);
        }

        private static bool NativeFloorDestinationMatches(FloorDescriptor floor, GameManager gm,
            GameLevelDefinition definition)
        {
            if (floor == null || gm == null || definition == null || definition.dungeonSceneName != floor.scene
                || !FloorDestinationAvailable(floor, gm) || !NativeBossRushFloorMatches(floor, gm, definition)) return false;
            // Past endings deliberately do not advance/set the client's mainline cursor.
            // All indexed routes, including Boss Rush and the tutorial reset, must agree.
            return (BossRushRoutes.UsesOrdinaryLoader(floor.bossRushMode) && IsPastScene(floor.scene))
                || (NativeNextFloor != null && (int)NativeNextFloor.GetValue(gm) == floor.nextIndex);
        }

        private static bool FloorAlreadyStandsHere(FloorDescriptor floor)
        {
            GameManager gm = GameManager.Instance;
            if (floor == null || gm == null || gm.IsLoadingLevel || gm.IsFoyer || gm.PrimaryPlayer == null
                || Dungeonator.Dungeon.IsGenerating || gm.Dungeon == null || gm.Dungeon.data == null) return false;
            GameLevelDefinition definition = gm.GetLastLoadedLevelDefinition();
            PlayerController player = gm.PrimaryPlayer;
            return NativeFloorDestinationMatches(floor, gm, definition)
                && player.CurrentRoom != null && gm.Dungeon.data.rooms.Contains(player.CurrentRoom);
        }

        private static bool NativeFloorReady(FloorDescriptor floor)
        {
            GameManager gm = GameManager.Instance;
            if (floor == null || gm == null || gm.IsLoadingLevel || gm.IsFoyer || gm.PrimaryPlayer == null
                || Dungeonator.Dungeon.IsGenerating || gm.Dungeon == null || gm.Dungeon.data == null) return false;
            PlayerController player = gm.PrimaryPlayer;
            GameLevelDefinition definition = gm.GetLastLoadedLevelDefinition();
            return NativeFloorDestinationMatches(floor, gm, definition)
                && player.specRigidbody != null && !player.IsFalling && player.CurrentRoom != null
                && gm.Dungeon.data.rooms.Contains(player.CurrentRoom) && NativePlayerInputReady(player);
        }

        // #327：本层已确立 = 已为当前会话、当前世代报过就绪，且原生楼层仍在原地（不看输入锁与坠落）。
        private bool ClientFloorEstablished()
        {
            FloorDescriptor floor = currentFloorDescriptor;
            return floor != null && floor.epoch == sessionEpoch && floor.generation == myFloor
                && clientReadyAdvertisedEpoch == sessionEpoch && clientReadyAdvertisedFloor == floor.generation
                && lastFollowedFloor == floor.generation && clientLoadingFloor == null
                && FloorAlreadyStandsHere(floor);
        }

        // Used by the explicit-ready sender and by recovery's handshake provider. A cached
        // layout hash alone is insufficient after the native player/scene starts changing.
        private bool ExplicitFloorRecoveryReady()
        {
            FloorDescriptor floor = currentFloorDescriptor;
            return mySlot != 0 && ClientFloorWaitAllowsReady()
                && floor != null && floor.epoch == sessionEpoch && floor.generation == myFloor
                && lastFollowedFloor == floor.generation && clientLoadingFloor == null
                && NativeFloorReady(floor) && LocalLayoutHash() != 0u && RatMazeBaselineReady;
        }

        private void BeginClientFloorWait(FloorDescriptor floor)
        {
            ClearBossRevival();
            ClearChestRevival();
            ClearCookieRevival();
            SetCoopChestMode(false);
            ClearHeroSacrifice();
            clientFloorWait = floor;
            clientFloorWaitWire = wireSessionId;
            clientFloorWaitHost = manualPeer;
            clientFloorWaitSlot = mySlot;
            floorsState.clientFloorWaitStartedAt = Time.realtimeSinceStartup;
            floorsState.clientFloorNativeWaitStarted = floorsState.clientFloorWaitFailed = false;
        }

        private bool ClientFloorWaitMatches()
        {
            return clientFloorWait != null && clientFloorWait == currentFloorDescriptor
                && clientFloorWait.epoch == sessionEpoch && clientFloorWait.generation == myFloor
                && clientFloorWaitWire == wireSessionId && clientFloorWaitHost.Equals(manualPeer)
                && clientFloorWaitSlot == mySlot;
        }

        private bool ClientFloorWaitBelongsToCurrentFloor()
        {
            return clientFloorWait != null && clientFloorWait == currentFloorDescriptor
                && clientFloorWait.epoch == sessionEpoch && clientFloorWait.generation == myFloor
                && clientFloorWaitWire == wireSessionId && clientFloorWaitHost.Equals(manualPeer)
                && (clientFloorWaitSlot == mySlot || mySlot == 0);
        }

        private bool ClientFloorWaitExpired()
        {
            float elapsed = Time.realtimeSinceStartup - floorsState.clientFloorWaitStartedAt;
            return elapsed < 0f || float.IsNaN(elapsed) || float.IsInfinity(elapsed)
                || elapsed >= ClientFloorWaitSeconds;
        }

        private bool ClientFloorWaitAllowsReady()
        {
            // Recovery can ask before the floor tick. Expiry must not become a late Ready.
            return !floorsState.clientFloorWaitFailed && (clientFloorWait == null
                || (ClientFloorWaitMatches() && !ClientFloorWaitExpired()));
        }

        private void FailClientFloorWait()
        {
            // Latch before calling teardown: even a failed native menu load cannot publish Ready.
            floorsState.clientFloorWaitFailed = true;
            pendingStartSeen = true;
            followLoadTimer = -1f;
            connectionState.SetLinkError("Timed out waiting for the host's native floor.");
            TraceFloorTransition(floorsState.clientFloorNativeWaitStarted ? "native-timeout" : "admission-timeout", true);
            LogBoth("FLOOR-LOAD-TIMEOUT floor=" + clientFloorWait.generation
                + " epoch=" + clientFloorWait.epoch + " nativeStarted=" + floorsState.clientFloorNativeWaitStarted
                + " (leaving session; readiness remains false)");
            LeaveMultiplayerToMainMenu();
        }

        private void ReleaseNetworkRestartInput()
        {
            // Release the exact player that acquired our tag, even after native replacement.
            if (networkRestartLockedPlayer != null)
                networkRestartLockedPlayer.ClearInputOverride("etgm-network-restart");
            networkRestartLockedPlayer = null;
            networkRestartInputHeld = false;
        }

        private void HoldLobbyLoadInput()
        {
            if (lobbyLoadMembers == 0) return;
            if (lobbyGameplayBegun) return;
            PlayerController player = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (lobbyLoadLockedPlayer == player) return;
            ReleaseLobbyLoadInput();
            if (player == null) return;
            player.SetInputOverride(LobbyLoadInput);
            lobbyLoadLockedPlayer = player;
        }

        private void ReleaseLobbyLoadInput()
        {
            if (lobbyLoadLockedPlayer != null)
                lobbyLoadLockedPlayer.ClearInputOverride(LobbyLoadInput);
            lobbyLoadLockedPlayer = null;
        }

        private void TickLobbyLoadBarrier()
        {
            if (currentFloorDescriptor == null || currentFloorDescriptor.generation != 1
                || lobbyLoadMembers == 0) return;
            if (IsClient && !lobbyGameplayBegun && mySlot > 0 && (lobbyLoadMembers & (1 << mySlot)) == 0)
            {
                // Mid-run joiner on floor 1: do not wait for historical MsgLobbyGameplayBegin,
                // but still wait for full ExplicitFloorRecoveryReady before unlocking.
                lobbyGameplayBeginSeen = true;
            }
            if (!lobbyGameplayBegun) HoldLobbyLoadInput();
            if (IsClient)
            {
                if (!lobbyGameplayBegun && Time.unscaledTime >= lobbyLoadDeadline)
                {
                    LogBoth("LOBBY LOAD_TIMEOUT: host begin not received; leaving session.");
                    LeaveMultiplayerToMainMenu();
                    return;
                }
                if (lobbyGameplayBeginSeen && !lobbyGameplayBegun
                    && ExplicitFloorRecoveryReady()
                    && !clientHostResumeRequired && !clientRecoveryRequired)
                {
                    lobbyGameplayBegun = true;
                    ReleaseLobbyLoadInput();
                    LogBoth("LOBBY GAMEPLAY_BEGIN client epoch=" + sessionEpoch);
                }
                return;
            }
            // #12-D3/D4：出发集合只对**真正永久离开**的座位收缩，判据是席位身份是否仍被保留
            // （`participants` 里的参与者记录），**不是**连接是否在线。运行中的会话里超时断线
            // 会保留原身份等重连（Session.cs 的 expired 分支不删 participants），按连通掩码收缩
            // 会把一个只是掉线的队友当成离开：要么提前放行，要么把不到两人的队伍直接判回家。
            // 收缩必须在 Begin **之前和之后**都成立：Begin 已经放行输入之后，一个还没 ACK 的座位若永久离开，
            // 没人收缩它，下面那条 0.5 秒一次的 Begin 重播会一直占到本层结束（那是一次真实的频道占用，
            // 不是显示问题）。这里始终只收缩：不新增成员、不替任何人放行、不碰原生门禁，
            // 也不为"人少了"发明新的回家时机（回家时机仍只有既有期限那一条）。
            byte reservedLobbyMembers = LobbySeatReservationMask();
            byte departedLobbyMembers = (byte)(lobbyLoadMembers & ~reservedLobbyMembers);
            if (departedLobbyMembers != 0)
            {
                lobbyLoadMembers &= reservedLobbyMembers;
                lobbyLoadAcks &= lobbyLoadMembers;
                for (int slot = 1; slot <= MaxPeers; slot++)
                    if ((departedLobbyMembers & (1 << slot)) != 0)
                    {
                        lobbyLoadReadyOwner[slot] = Guid.Empty;
                        lobbyLoadReadyHandle[slot] = default(PeerHandle);
                        lobbyLoadReadyOrigin[slot] = 0u;
                    }
                // 冻结掩码同时是发给各端的描述符里的一份**副本**：主机本地收缩后不同步它，
                // 下一次 BroadcastSessionState 就会把已经释放的座位随旧描述符并回客户端冻结集合。
                if (currentFloorDescriptor != null && currentFloorDescriptor.generation == 1)
                    currentFloorDescriptor.lobbyMembers = FoyerLobbyRules.Count(lobbyLoadMembers) >= 2
                        ? lobbyLoadMembers : (byte)0;
                LogBoth("LOBBY LOAD_SEAT_RELEASED dropped=" + departedLobbyMembers + " members=" + lobbyLoadMembers);
            }
            if (lobbyGameplayBegun)
            {
                // D4：Begin 之后的 ACK 位同样必须按**席位身份 + 连接**重新核验。同槽位换了身份、
                // 或同一身份换了连接（重连/端点迁移）之后，旧 ACK 不再代表"这条连接收到过 Begin"，
                // 主动摘位，而不是等下一次回执才可能清。这只影响主机的重播条件，
                // **不会**把任何人重新锁回屏障（`lobbyGameplayBegun` 不回退，输入也不会被重新接管）。
                if (lobbyLoadAcks != 0) lobbyLoadAcks &= LobbyAckSeatsStillBound();
            }
            else
            {
                byte loaded = 1;
                foreach (Peer peer in peers.Values)
                    if (peer.assignedSlot > 0 && peer.loadedFloor == 1
                        && peer.lastRx < EffectivePeerTimeout(peer) && !peer.recoveryRequired
                        && PeerLayoutAllowsBegin(peer)
                        && LobbySeatReadyBindingMatches(peer))
                        loaded |= (byte)(1 << peer.assignedSlot);
                if (FoyerLobbyRules.CanBeginGameplay(lobbyLoadMembers, ConnectedLobbyMembers(),
                    loaded, !hostFloorLoading && NativeFloorReady(currentFloorDescriptor)))
                {
                    lobbyGameplayBegun = true;
                    lobbyLoadAcks |= 1;
                    ReleaseLobbyLoadInput();
                    floorsState.lobbyBeginBroadcastAt = 0f;
                    LogBoth("LOBBY GAMEPLAY_BEGIN host epoch=" + sessionEpoch);
                }
                else if (Time.unscaledTime >= lobbyLoadDeadline)
                {
                    if (GameManager.Instance.IsLoadingLevel)
                    {
                        LogBoth("LOBBY LOAD_TIMEOUT: native loading stalled; disbanding session.");
                        LeaveMultiplayerToMainMenu();
                    }
                    else
                    {
                        LogBoth("LOBBY LOAD_TIMEOUT: returning the whole party to the foyer.");
                        RestartToFoyer();
                    }
                    return;
                }
            }
            if (lobbyGameplayBegun && (lobbyLoadAcks & lobbyLoadMembers) != lobbyLoadMembers
                && Time.unscaledTime >= floorsState.lobbyBeginBroadcastAt)
            {
                byte[] packet = BuildPacket(MsgLobbyGameplayBegin, 0, Vector3.zero);
                packet[7] = ProtocolRevision;
                WriteFloorsWire(packet, 8, sessionEpoch);
                WriteFloorsWire(packet, 12, 1);
                BroadcastPacket(packet);
                floorsState.lobbyBeginBroadcastAt = Time.unscaledTime + 0.5f;
            }
        }

        private void AcceptLobbyGameplayBegin(byte[] packet)
        {
            if (!IsClient || !sessionStarted || currentFloorDescriptor == null
                || currentFloorDescriptor.generation != 1 || myFloor != 1
                || BitConverter.ToUInt32(packet, 8) != sessionEpoch) return;
            lobbyGameplayBeginSeen = true;
        }

        private void DrawLobbyLoadNotice()
        {
            if (seqPastOverlayPhase == SeqPastOverlayPhase.Opaque && !settlementVisible) return;
            if (!sessionStarted || lobbyLoadMembers == 0 || lobbyGameplayBegun
                || currentFloorDescriptor == null || currentFloorDescriptor.generation != 1) return;
            string text;
            if (IsClient)
                text = (lastFollowedFloor != 1
                    ? MenuText("LOADING FIRST FLOOR", "正在加载首层")
                    : MenuText("WAITING FOR PARTY", "等待全队加载完成"))
                    + (Time.unscaledTime - lobbyLoadStartedAt > 45f
                        ? MenuText("  SLOW", "  加载较慢") : "");
            else
            {
                byte loaded = hostFloorLoading ? (byte)0 : (byte)1;
                foreach (Peer peer in peers.Values)
                    if (peer.assignedSlot > 0 && peer.loadedFloor == 1)
                        loaded |= (byte)(1 << peer.assignedSlot);
                byte present = (byte)(loaded & lobbyLoadMembers);
                // 设计 §8：45 秒软提醒（不是假进度），并点名还没就绪的成员。
                string slow = Time.unscaledTime - lobbyLoadStartedAt > 45f
                    ? MenuText("  SLOW", "  加载较慢") : "";
                text = MenuText("LOADING PARTY ", "全队加载中 ")
                    + FoyerLobbyRules.Count(present)
                    + "/" + FoyerLobbyRules.Count(lobbyLoadMembers)
                    + LobbyMissingMembers(present) + slow;
            }
            UiSkin.DrawBanner(UiSkin.BannerRect(Screen.width * 0.5f,
                Screen.height * 0.18f, Mathf.Min(460f, Screen.width - 32f), 54f), text, 16);
        }

        // ================= #243：客机"等待主机加载楼层"提示 =================
        // 背景（Gitea #243，用户原话："主机黑屏加载时，在客机视角主机会消失，能否增加一个等待提示"）：
        // 换层时客机不生成楼层，只重放主机布局 —— 必须等主机加载完、权威快照按片收齐才动作
        // （实测 snapshotWaitMs ≈ 主机 loadMs：floor 1 5042–5141ms vs 4936–5038ms，
        //   floor 2 5792–6094ms vs 5686–5993ms）。这段等待里主机角色不再出现在客机画面上，
        //   此前没有任何提示，容易被误认为掉线。
        //
        // 判据（**只读**，与 TickExplicitFloor 的真实等待路径逐项对齐）：客机、会话在跑、
        // 这一层的等待窗口仍有效、客机自己的原生跟随装载还没开始、这一层还没被跟随过、
        // 且主机权威布局快照尚未到齐。最后一项就是本文件 :1392 那条 snapshot-wait 的判据
        // （EtgMultiplayerGenerationAuthority.cs:347）：它成立时客机**确实**在等主机加载，
        // 一成立就立刻不等。这里没有任何"隔多久就算在等"的猜测，也没有新增/放宽任何既有判据。
        //
        // 超时上限 20 秒的依据：实测最坏一次是 floor 2 的 6094ms（snapshotWait）+ 5117ms
        // （就绪时差），正常等待在 6 秒量级；20 秒 ≈ 3.3 倍余量，同时又明显低于本层等待窗口
        // 的既有硬超时（ClientFloorWaitSeconds=180s，本文件 :31）与布局快照硬超时
        // （GenAuthorityWaitSeconds=90s，EtgMultiplayerGenerationAuthority.cs:145），
        // 所以"超时"提示一定先于会话被拆掉出现，且不会把正常等待误报成超时。
        //
        // 分配约束（#23 已查明卡顿根因是每帧数 MB 托管分配触发全堆回收）：本段每帧只做布尔与
        // 浮点比较，外加两个栈上 struct（Rect），**不拼接字符串、不 new 任何对象**；
        // 文案只在"整数秒变化"或"进入/离开超时"时重建一次（≈1 次/秒、不到 100 字节）。
        private const float FloorWaitTimeoutSeconds = 20f;
        // 超时后不再转圈的配色（沿用倒地提示的暖色，见 DrawCenteredHint）。
        private static readonly Color FloorWaitTimeoutColor = new Color(1f, 0.55f, 0.4f);

        // 本帧是否真的"在等主机加载这一层"。返回 false 时不产生任何分配。
        private bool ClientWaitingForHostFloor(out int generation)
        {
            generation = 0;
            if (!IsClient || !sessionStarted) return false;
            FloorDescriptor floor = currentFloorDescriptor;
            if (floor == null || floor.epoch != sessionEpoch) return false;
            // 等待窗口已失效（超时/换代/换了连接）时不显示：那时 TickExplicitFloor 已经不再推进，
            // 把失败画成"正在等待"才是误导。
            if (!ClientFloorWaitAllowsReady()) return false;
            // 客机自己的原生装载期间由游戏自己的加载画面负责，不叠加提示。
            if (clientLoadingFloor != null) return false;
            if (lastFollowedFloor == floor.generation) return false;
            generation = floor.generation;
            return true;
        }

        // 只在"从显示翻到不显示"那一刻调用一次：每段等待最多一行 hide 日志。
        private string FloorWaitEndReason()
        {
            if (!IsClient) return "host";
            if (!sessionStarted) return "session-ended";
            FloorDescriptor floor = currentFloorDescriptor;
            if (floor == null || floor.epoch != sessionEpoch) return "session-ended";
            if (floorsState.clientFloorWaitFailed) return "wait-failed";
            if (!ClientFloorWaitAllowsReady()) return "wait-invalidated";
            if (clientLoadingFloor != null) return "native-start";
            if (lastFollowedFloor == floor.generation) return "followed";
            return "wait-cleared";
        }

        private static string FloorWaitMsText(float waited)
        {
            return Mathf.RoundToInt(waited * 1000f).ToString();
        }

        // 位置固定在下缘居中：距底 164×S .. 134×S（S=HudScale）。
        // 该带避开了准心（屏幕中心）与原生血量（左上角 160×S 列，见 NativeHealthBottom）；
        // 与本文件既有下缘提示分层：居中大字提示在 130×S..102×S、按键冲突框在 (h+18)×S 以内，
        // 因此几条提示在任何分辨率下都不会叠在一起。样式跟随 UiSkin.DrawTip（深底金边的既有面板）。
        private void DrawClientFloorWaitNotice()
        {
            if (seqPastOverlayPhase == SeqPastOverlayPhase.Opaque && !settlementVisible) return;
            int generation;
            if (!ClientWaitingForHostFloor(out generation))
            {
                if (!floorsState.floorWaitNoticeShown) return;
                string reason = FloorWaitEndReason();
                LogBoth("FLOOR-WAIT role=client phase=hide gen=" + floorsState.floorWaitNoticeFloor
                    + " epoch=" + floorsState.floorWaitNoticeEpoch
                    + " waitedMs=" + FloorWaitMsText(Time.unscaledTime - floorsState.floorWaitNoticeStartedAt)
                    + " reason=" + reason);
                floorsState.floorWaitNoticeShown = false;
                floorsState.floorWaitNoticeStartedAt = -1f;
                floorsState.floorWaitNoticeSeconds = -1;
                floorsState.floorWaitNoticeTimedOut = floorsState.floorWaitNoticeTimeoutLogged = false;
                floorsState.floorWaitNoticeText = null;
                return;
            }
            if (!floorsState.floorWaitNoticeShown || floorsState.floorWaitNoticeFloor != generation
                || floorsState.floorWaitNoticeEpoch != sessionEpoch)
            {
                // 新的一段等待（世代变了就是新的一层）：重置计时，并且只在这里打一行 show。
                floorsState.floorWaitNoticeShown = true;
                floorsState.floorWaitNoticeFloor = generation;
                floorsState.floorWaitNoticeEpoch = sessionEpoch;
                floorsState.floorWaitNoticeStartedAt = Time.unscaledTime;
                floorsState.floorWaitNoticeSeconds = -1;
                floorsState.floorWaitNoticeTimedOut = floorsState.floorWaitNoticeTimeoutLogged = false;
                floorsState.floorWaitNoticeText = null;
                LogBoth("FLOOR-WAIT role=client phase=show gen=" + generation
                    + " epoch=" + sessionEpoch + " slot=" + mySlot
                    + " waitedMs=0 reason=host-layout-pending");
            }
            float waited = Time.unscaledTime - floorsState.floorWaitNoticeStartedAt;
            bool timedOut = waited >= FloorWaitTimeoutSeconds;
            int seconds = Mathf.Max(0, Mathf.FloorToInt(waited));
            // 只有"整数秒"或"超时状态"变了才重建一次字符串：其余帧完全零分配。
            if (floorsState.floorWaitNoticeText == null || seconds != floorsState.floorWaitNoticeSeconds
                || timedOut != floorsState.floorWaitNoticeTimedOut)
            {
                floorsState.floorWaitNoticeSeconds = seconds;
                floorsState.floorWaitNoticeTimedOut = timedOut;
                // 不显示进度百分比：主机真实进度客机看不到，编一个数字只会误导。
                floorsState.floorWaitNoticeText = timedOut
                    ? MenuText("WAITING FOR HOST LOAD TIMED OUT", "等待主机加载楼层超时")
                        + MenuText("  " + seconds + "s elapsed", "  已等待 " + seconds + " 秒")
                    : MenuText("WAITING FOR HOST TO LOAD THE FLOOR", "正在等待主机加载楼层")
                        + MenuText("  " + seconds + "s elapsed", "  已等待 " + seconds + " 秒");
            }
            if (timedOut && !floorsState.floorWaitNoticeTimeoutLogged)
            {
                floorsState.floorWaitNoticeTimeoutLogged = true;
                LogBoth("FLOOR-WAIT role=client phase=timeout gen=" + generation
                    + " epoch=" + sessionEpoch
                    + " waitedMs=" + FloorWaitMsText(waited)
                    + " reason=host-layout-not-ready");
            }
            float scale = HudScale();
            Rect rect = new Rect((Screen.width - 460f * scale) * 0.5f,
                Screen.height - 164f * scale, Mathf.Min(460f * scale, Screen.width - 32f * scale),
                30f * scale);
            UiSkin.DrawTip(rect, floorsState.floorWaitNoticeText, Mathf.Max(14, Mathf.RoundToInt(14f * scale)),
                timedOut ? FloorWaitTimeoutColor : UiSkin.InkColor);
        }

        // 同一个判据的**逐项**读数，只用在诊断行里：客户端在主机续局后等 `NativeFloorReady` 时，
        // "哪一项为假"必须直接读出来（否则只能靠猜，而这条链上的猜测已经在 2026-09-19 浪费过一轮）。
        private static string NativeFloorReadyBreakdown(FloorDescriptor floor)
        {
            GameManager gm = GameManager.Instance;
            if (floor == null) return "floor=none";
            if (gm == null) return "gm=none";
            PlayerController player = gm.PrimaryPlayer;
            GameLevelDefinition definition = gm.GetLastLoadedLevelDefinition();
            return "loading=" + gm.IsLoadingLevel + " foyer=" + gm.IsFoyer
                + " generating=" + Dungeonator.Dungeon.IsGenerating
                + " timeScale=" + Time.timeScale
                + " player=" + (player != null)
                + " dungeon=" + (gm.Dungeon != null && gm.Dungeon.data != null)
                + " definition=" + (definition == null ? "none" : definition.dungeonSceneName)
                + " want=" + floor.scene
                + " nativeNext=" + (NativeNextFloor == null ? "unknown" : Convert.ToString(NativeNextFloor.GetValue(gm)))
                + " wantNext=" + floor.nextIndex
                + " destinationReady=" + NativeFloorDestinationMatches(floor, gm, definition)
                + " bossRushMode=" + floor.bossRushMode
                + " bossRushFlowReady=" + NativeBossRushFloorMatches(floor, gm, definition)
                + " rigidbody=" + (player != null && player.specRigidbody != null)
                + " falling=" + (player != null && player.IsFalling)
                + " room=" + (player != null && player.CurrentRoom != null
                    ? player.CurrentRoom.GetRoomName() : "none")
                + " roomInDungeon=" + (player != null && player.CurrentRoom != null && gm.Dungeon != null
                    && gm.Dungeon.data != null && gm.Dungeon.data.rooms.Contains(player.CurrentRoom))
                + " inputReady=" + (player != null && NativePlayerInputReady(player))
                + " braveInput=" + (player != null && BraveInput.HasInstanceForPlayer(player.PlayerIDX))
                + " overrides=[" + InputOverrideBreakdown(player) + "]";
        }

        // 原生 `PlayerController.m_disableInput` 里到底挂着谁的理由。`inputReady=False` 只说明
        // "有东西压着输入"，压着的是**谁**必须读出来：产品自己的恢复保护、别的玩法钩子、
        // 还是游戏自己（复活/演出）。只读，不改状态。
        private static string InputOverrideBreakdown(PlayerController player)
        {
            if (player == null) return "no-player";
            try
            {
                FieldInfo disable = typeof(PlayerController).GetField("m_disableInput",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                object overridable = disable == null ? null : disable.GetValue(player);
                if (overridable == null) return "absent";
                FieldInfo list = overridable.GetType().GetField("m_overrides",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                System.Collections.IEnumerable items = list == null ? null
                    : list.GetValue(overridable) as System.Collections.IEnumerable;
                if (items == null) return "none";
                StringBuilder keys = new StringBuilder();
                foreach (object item in items)
                {
                    if (item == null) continue;
                    FieldInfo key = item.GetType().GetField("key",
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    if (key == null) continue;
                    if (keys.Length > 0) keys.Append(',');
                    keys.Append(Convert.ToString(key.GetValue(item)));
                }
                return keys.Length == 0 ? "none" : keys.ToString();
            }
            catch (Exception error) { return "error:" + error.GetType().Name; }
        }

        private void CaptureNativeFloorError(string message, string stackTrace, LogType type)
        {
            if (fileLog == null || (type != LogType.Exception && type != LogType.Error && type != LogType.Assert)) return;
            if (!sessionStarted || !IsClient || clientLoadingFloor == null)
            {
                FlushFileLog();
                return;
            }
            bool isException = type == LogType.Exception;
            if (!isException && !string.IsNullOrEmpty(message)
                && message.IndexOf("BraveInput.GetInstanceForPlayer", StringComparison.Ordinal) >= 0)
            {
                floorsState.clientNativeLoadNoiseSuppressed++;
                if (floorsState.clientNativeLoadNoiseSuppressed > 1) return;
            }
            int count;
            if (isException)
            {
                if (floorsState.clientNativeLoadExceptions >= 16) { FlushFileLog(); return; }
                count = ++floorsState.clientNativeLoadExceptions;
            }
            else
            {
                if (floorsState.clientNativeLoadErrors >= 16) { FlushFileLog(); return; }
                count = ++floorsState.clientNativeLoadErrors;
            }
            // Do not feed Unity's log callback back through the Unity/BepInEx logger.
            try
            {
                fileLog.WriteLine(DateTime.Now.ToString("HH:mm:ss.fff")
                    + " FLOOR-NATIVE-ERROR floor=" + clientLoadingFloor.generation
                    + " epoch=" + clientLoadingFloor.epoch + " type=" + type
                    + " count=" + count
                    + (floorsState.clientNativeLoadNoiseSuppressed > 0 ? " noise=" + floorsState.clientNativeLoadNoiseSuppressed : "")
                    + " " + message);
                fileLog.WriteLine(stackTrace);
                fileLog.Flush();
            }
            catch (Exception) { }
        }

        private void TickExplicitFloor(float dt)
        {
            if (clonePreparationPending) return;
            if (!sessionStarted || currentFloorDescriptor == null
                || currentFloorDescriptor.epoch != sessionEpoch
                || (IsClient && currentFloorDescriptor.generation != myFloor)) return;
            // `etgm-network-restart` 是**我们自己**加在原生玩家上的输入锁，此前没有任何清除点：
            // 一旦在一次网络重开局里置上，它就永远压着输入（`NativePlayerInputReady` 只摘它自己那把
            // `RecoveryInput`，管不到这个 tag），而 `NativeFloorReady` 又要求输入可用——于是重开局
            // 会以"地板永远不就绪"的形式卡死。判据用 `FloorAlreadyStandsHere`（不含输入项）：
            // 目标楼层一旦真的就位，这把锁就没有理由继续挂着。
            if (networkRestartInputHeld && FloorAlreadyStandsHere(currentFloorDescriptor))
            {
                ReleaseNetworkRestartInput();
                LogBoth("Network restart input lock released: the descriptor's floor is in place.");
            }
            if (seqPastInputLocked
                && currentFloorDescriptor.generation != seqPastLockedSourceFloor
                && FloorAlreadyStandsHere(currentFloorDescriptor))
            {
                bool clientSafe = !IsClient
                    || clientLoadingFloor != null
                    || lastFollowedFloor == currentFloorDescriptor.generation;
                if (clientSafe)
                {
                    ReleaseSequentialPastInputLockOnly();
                    LogBoth("SEQ-PAST: input lock released on target floor " + currentFloorDescriptor.generation
                        + " (" + currentFloorDescriptor.scene + ") prior to NativeFloorReady.");
                }
            }
            if (!IsClient)
            {
                if (hostFloorLoading && NativeFloorReady(currentFloorDescriptor))
                {
                    hostFloorLoading = false;
                    if (sequentialPastPhase == SequentialPastPhase.LoadingTarget)
                        sequentialPastPhase = SequentialPastPhase.ActivePast;
                    BeginFadeOutSequentialPastTransitionOverlay(true);
                    LogBoth("Host world ready: " + currentFloorDescriptor.generation + " " + currentFloorDescriptor.scene);
                    LogHostFloorTiming();
                }
                TickLayoutBarrier();
                TickLobbyLoadBarrier();
                return;
            }
            if (floorsState.clientFloorWaitFailed) return;
            if (clientFloorWait != null)
            {
                if (!ClientFloorWaitBelongsToCurrentFloor()) return;
                if (ClientFloorWaitExpired()) { FailClientFloorWait(); return; }
            }
            TickLobbyLoadBarrier();
            // The lobby timeout can synchronously reset the entire session.
            if (!sessionStarted || currentFloorDescriptor == null) return;
            GameManager gm = GameManager.Instance;
            if (clientLoadingFloor != null)
            {
                if (!NativeFloorReady(clientLoadingFloor))
                {
                    TraceFloorTransition("native-wait");
                    float now = Time.unscaledTime;
                    if (now >= floorsState.clientNativeLoadLogAt)
                    {
                        floorsState.clientNativeLoadLogAt = now + 5f;
                        LogBoth("FLOOR-NATIVE-WAIT floor=" + clientLoadingFloor.generation
                            + " epoch=" + clientLoadingFloor.epoch
                            + " waited=" + (now - floorsState.clientNativeLoadStartedAt).ToString("0.0")
                            + " assemblyOpen=" + generationAssemblyOpen
                            + " stages=[" + NativeGenerationTraceSummary() + "]"
                            + " " + NativeFloorReadyBreakdown(clientLoadingFloor));
                    }
                    return;
                }
                LogBoth("FLOOR-NATIVE-READY floor=" + clientLoadingFloor.generation
                    + " epoch=" + clientLoadingFloor.epoch
                    + " waited=" + (Time.unscaledTime - floorsState.clientNativeLoadStartedAt).ToString("0.0"));
                TraceFloorTransition("native-ready");
                OnClientFloorNativeReady(gm);
                if (!corpseShadersPrewarmed) PrewarmCorpseShaders();
                if (floorsState.floorTimingClientFloor == clientLoadingFloor.generation)
                {
                    floorsState.floorTimingClientLoadEndAt = Time.unscaledTime;
                    LogClientFloorTimingLoadEnd();
                }
                lastFollowedFloor = clientLoadingFloor.generation;
                clientLoadingFloor = null;
                // #327 D2：窗口解除只认「这次原生装载完成」，不再依赖 lastFollowedFloor ==
                // currentFloorDescriptor.generation（描述符前进一代时等式不成立，会把窗口闩在 0）。
                followLoadTimer = FloorWindowState.Complete(followLoadTimer,
                    lastFollowedFloor == currentFloorDescriptor.generation);
                // 布局屏障：就在"原生就绪"成立的这一刻固定本层指纹，之后的 MsgFloorReady 都带它。
                LocalLayoutHash();
                // #237：这次 follow 装载**执行完毕**了 —— 把被挡下的引擎请求按"是否已被这次装载覆盖"
                // 结账（覆盖 ⇒ CONSUMED；更晚的请求 ⇒ 留在槽里并重新武装下一次 follow）。
                ConsumeDeferredFloorRequests(lastFollowedFloor, "follow-complete");
            }
            if (lastFollowedFloor == currentFloorDescriptor.generation)
            {
                followLoadTimer = -1f;
                // R12-U05：不重载地板不等于不换状态。`PrepareHostContinuationForFloorLoad` 正是
                // "保留原生玩家、只换检查点状态"那一步（夹具等的 `clientHostResumeRestores` 也只由它
                // 递增），而它原本挂在**重载路径**上——跳过重载就没人调用它，恢复会永远停在
                // `prepared=False`。Restore this authorized checkpoint even while native input is locked;
                // input/layout readiness gates publication below, not checkpoint preparation.
                if (clientHostResumeRequired && !clientHostResumePrepared
                    && !PrepareHostContinuationForFloorLoad(false))
                {
                    TraceFloorTransition("resume-prepare");
                    return;
                }
                if (!ExplicitFloorRecoveryReady())
                {
                    // Never reload an already-followed floor merely because input is locked,
                    // and never re-arm pendingStartSeen once this floor is already established
                    // (e.g. during NPC conversations like GunberMuncher/Witches that lock input,
                    // which would otherwise block PersistClientRecovery -> PersistLocalNpcTrades).
                    if (!ClientFloorEstablished()) pendingStartSeen = true;
                    TraceFloorTransition("readiness-wait");
                    return;
                }
                if (!corpseShadersPrewarmed) PrewarmCorpseShaders();
                clientFloorWait = null;
                pendingStartSeen = false;
                if (hasPendingRoomSeal)
                {
                    hasPendingRoomSeal = false;
                    HandleRoomSeal(BuildPacket(MsgRoomSeal, 0, Vector3.zero, pendingRoomSealed ? (byte)1 : (byte)0));
                }
                floorReadySendTimer -= dt;
                if (floorReadySendTimer <= 0f)
                {
                    floorReadySendTimer = 0.5f;
                    byte[] ready = BuildVisualFloorReady();
                    SendTo(ready, manualPeer);
                    // Only a successfully assembled host page set enables owner repair.
                    if (mySlot != 0 && compatPersistentVisualController != null
                        && compatPersistentVisualController.PagedHost && compatPersistentVisualController.HasSource(mySlot))
                        SendVisualPages(manualPeer, mySlot, 0, false);
                    if (mySlot != 0 && !clientRecoveryRequired && !clientHostResumeRequired
                        && (clientReadyAdvertisedEpoch != sessionEpoch || clientReadyAdvertisedFloor != myFloor))
                        RepublishLocalDoctorPresentation();
                    clientReadyAdvertisedEpoch = sessionEpoch;
                    clientReadyAdvertisedFloor = myFloor;
                    // FLOOR-TIMING：客机第一条 MsgFloorReady 发出的时刻（之后每 0.5 秒重发不再记）。
                    if (floorsState.floorTimingClientFloor == myFloor && floorsState.floorTimingClientReadyAt < 0f)
                    {
                        floorsState.floorTimingClientReadyAt = Time.unscaledTime;
                        LogClientFloorTimingReadySent();
                    }
                    TraceFloorTransition("ready-send-attempt", true);
                }
                return;
            }
            bool playerInitReady = gm != null && gm.PrimaryPlayer != null;
            if (playerInitReady) CheckClientPlayerReadyForFloorLoad(gm.PrimaryPlayer, ref playerInitReady);
            if (gm == null || gm.PrimaryPlayer == null || !playerInitReady || gm.IsLoadingLevel)
            {
                pendingStartSeen = true;
                TraceFloorTransition(gm == null ? "game-missing"
                    : gm.PrimaryPlayer == null ? "player-missing"
                    : !playerInitReady ? "player-init-pending" : "already-loading");
                return;
            }
            // #327 D1：只在 >0f 时递减；空闲哨兵 -1（或已到 0）不得被 Mathf.Max(0f, ...)
            // 复活成"窗口进行中"。
            followLoadTimer = FloorWindowState.Decay(followLoadTimer, dt);
            if (followLoadTimer > 0f) { TraceFloorTransition("initial-delay"); return; }
            // FLOOR-TIMING：描述符已到 -> follow 延迟到期，这个分界点用于拆开启动耗时。
            if (floorsState.floorTimingClientFloor == currentFloorDescriptor.generation && floorsState.floorTimingClientTimerAt < 0f)
                floorsState.floorTimingClientTimerAt = Time.unscaledTime;
            GameLevelDefinition destination = gm.GetLevelDefinitionFromName(currentFloorDescriptor.scene);
            if (destination == null || string.IsNullOrEmpty(destination.dungeonPrefabPath)
                || !FloorDestinationAvailable(currentFloorDescriptor, gm))
            {
                connectionState.SetLinkError("Missing or inconsistent native destination: " + currentFloorDescriptor.scene);
                TraceFloorTransition("destination-missing");
                return;
            }
            // Keep pumping transport while the host generates. A timeout is a failed load,
            // never permission to generate from this client's unrelated save.
            if (!ClientGenAuthorityReadyForFloor(currentFloorDescriptor.generation))
            {
                TraceFloorTransition("snapshot-wait");
                if (clientGenAuthorityWaitStartFloor != currentFloorDescriptor.generation)
                {
                    clientGenAuthorityWaitStartFloor = currentFloorDescriptor.generation;
                    clientGenAuthorityWaitStartAt = Time.unscaledTime;
                    LogBoth("GENAUTH-WAIT floor=" + currentFloorDescriptor.generation);
                }
                float waited = Time.unscaledTime - clientGenAuthorityWaitStartAt;
                if (waited < GenAuthorityWaitSeconds) return; // 本拍不触发，下拍重试
                LogBoth("GENAUTH-WAIT-TIMEOUT floor=" + currentFloorDescriptor.generation
                    + " waited=" + waited.ToString("0.0") + "s pending=" + (ClientGenAuthorityPendingForFloor(currentFloorDescriptor.generation) ? 1 : 0)
                    + " (generation cancelled; returning to foyer)");
                ArmTimedOutFloorGate(currentFloorDescriptor, "genauth-timeout");
                pendingFoyerRestart = true;
                TraceFloorTransition("snapshot-timeout", true);
                return;
            }
            // FLOOR-TIMING：本层主机权威快照到齐（客机可以开始生成的唯一前置）。
            if (floorsState.floorTimingClientFloor == currentFloorDescriptor.generation && floorsState.floorTimingClientSnapshotAt < 0f)
                floorsState.floorTimingClientSnapshotAt = Time.unscaledTime;
            if (!PrepareHostContinuationForFloorLoad(true))
            {
                TraceFloorTransition("continuation-prepare");
                return;
            }
            // The recovery gate owns its inventory credential. Do not start native loading on a
            // partial or retired preparation, even if the original destination was already ready.
            FloorDescriptor recoveryDestination = currentFloorDescriptor;
            if (!PrepareRecoveryForFloorLoad() || !ReferenceEquals(currentFloorDescriptor, recoveryDestination))
            {
                TraceFloorTransition("recovery-prepare");
                return;
            }
            InitializeSeed(currentFloorDescriptor.seed);
            // P5-18（E1c）：Past 目的地不改 `nextLevelIndex`——原生 `LoadCustomLevel` 的 custom 分支自己
            // 就不改（`decompiled/GameManager.cs:1485-1518`），照常写描述符里的 nextIndex 等于在客户端
            // 伪造一个"下一层"（Past 结束后走的是结算页，不是下一层）。
            if (IsPastScene(currentFloorDescriptor.scene))
            {
                // P5-18 判据：follow 装载每次一条（`clientLoadingFloor` 已把这条路收敛成一次）。
                floorsState.pastEnterLogged++;
                LogBoth("PAST-ENTER scene=" + currentFloorDescriptor.scene + " gen="
                    + currentFloorDescriptor.generation + " following=1 enter=" + floorsState.pastEnterLogged);
            }
            else
            {
                gm.SetNextLevelIndex(currentFloorDescriptor.nextIndex);
            }
            // #237：把这次装载的世代固定下来 —— `finally` 里的待办槽结账要用它，而失败分支会把
            // `clientLoadingFloor` 清空，不能拿它当世代来源。
            int followedGeneration = currentFloorDescriptor.generation;
            clientLoadingFloor = currentFloorDescriptor;
            // Admission and native generation have separate budgets. Retries never renew either.
            if (!floorsState.clientFloorNativeWaitStarted)
            {
                floorsState.clientFloorNativeWaitStarted = true;
                floorsState.clientFloorWaitStartedAt = Time.realtimeSinceStartup;
            }
            floorsState.clientNativeLoadStartedAt = Time.unscaledTime;
            floorsState.clientNativeLoadLogAt = floorsState.clientNativeLoadStartedAt + 5f;
            floorsState.clientNativeLoadErrors = 0;
            floorsState.clientNativeLoadExceptions = 0;
            floorsState.clientNativeLoadNoiseSuppressed = 0;
            // FLOOR-TIMING：客机真正开始原生生成的时刻（与主机同一锚点口径，可直接相减）。
            if (floorsState.floorTimingClientFloor == currentFloorDescriptor.generation)
                floorsState.floorTimingClientLoadStartAt = floorsState.clientNativeLoadStartedAt;
            followingHostLoad = true;
            pendingStartSeen = false;
            try
            {
                nativeDescriptorLoads++;
                TraceFloorTransition("native-invoke");
                byte arkReset = clientArkReset;
                clientArkReset = 0;
                PlayerController arkPlayer = gm.PrimaryPlayer;
                if (arkReset != 0 && !clientHostResumeRequired
                    && (!clientRecoveryRequired || clientRecoveryApplied) && arkPlayer != null)
                {
                    if (gm.CurrentLevelOverrideState == GameManager.LevelOverrideState.END_TIMES)
                        CapturePreArkLoadoutSnapshot();
                    ResetArkPlayer(arkPlayer, arkReset);
                    if (clientRecoveryRequired && arkReset == 1) clientRecoveryArkFactoryReset = true;
                }
                ClearStalePlayerSupportingPlatforms(gm, null, true);
                if (currentFloorDescriptor.restart)
                {
                    ResetSequentialPastQueue();
                    InvokeNativeCoopRestart(currentFloorDescriptor);
                }
                else InvokeNativeFloorDestination(currentFloorDescriptor);
            }
            catch (Exception error)
            {
                clientLoadingFloor = null;
                followLoadTimer = 1.5f;
                TraceFloorTransition("native-invoke-failed");
                LogCritical("Explicit floor load failed: " + error);
            }
            finally
            {
                // #237：先关掉 follow 窗口，再给待办槽结账 —— 记账万一抛异常，也绝不能把挡板留在
                // "开着"的状态。已被本次装载覆盖的引擎请求 ⇒ 消费；更晚的请求 ⇒ 留在槽里，
                // 由下一次宿主授权的 follow 执行。
                followingHostLoad = false;
                ConsumeDeferredFloorRequests(followedGeneration, "follow-invoke");
            }
        }

        // Keep the exact 32-byte @PV1 Ready, including its owner bit and binding.
        // Older hosts ignore Ready[7] (not a revision on this control packet).
        private const uint VisualReadyTag = 0x31565040u; // @PV1; low bit: owner needs reconciliation
        private const byte BoundVisualReady = CompatPersistentVisualWire.KindBoundPage;
        private readonly byte[] visualFloorReady = new byte[PacketSize + 8];
        private readonly float[] nextVisualRepair = new float[MaxPeers + 1];
        private readonly byte[][] visualPages = new byte[CompatPersistentVisualWire.MaxPages][];
        private readonly byte[][] hostVisualPages = new byte[CompatPersistentVisualWire.MaxPages][];
        private bool sendingVisualPages;

        private byte[] BuildVisualFloorReady()
        {
            byte[] ready = visualFloorReady;
            WritePacketHeader(ready, MsgFloorReady, mySlot, Vector3.zero, 0, 0, 0);
            ready[6] = lobbyGameplayBegun && myFloor == 1 ? (byte)1 : (byte)0;
            WriteFloorsWire(ready, 8, sessionEpoch);
            WriteFloorsWire(ready, 12, myFloor);
            WriteLayoutHashToFloorReady(ready);
            bool own = compatPersistentVisualController != null && compatPersistentVisualController.HasSource(mySlot);
            uint binding = LocalOriginBinding();
            ready[7] = binding == 0 ? (byte)0 : BoundVisualReady;
            WriteFloorsWire(ready, PacketSize, binding == 0 ? 0u : VisualReadyTag | (own ? 1u : 0u));
            WriteFloorsWire(ready, PacketSize + 4, binding);
            return ready;
        }

        private void SendVisualPages(PeerHandle target, byte source, int recipient, bool immediate, bool hostOnly = false)
        {
            if (sendingVisualPages || !sessionStarted || compatPersistentVisualController == null) return;
            float now = Time.unscaledTime;
            if (!immediate && now < nextVisualRepair[recipient]) return;
            nextVisualRepair[recipient] = now + 2f;
            sendingVisualPages = true;
            try
            {
                byte[][] pages = hostOnly ? hostVisualPages : visualPages;
                int count = compatPersistentVisualController.BuildSnapshotPages(ProtocolRevision, source, pages, hostOnly);
                for (int i = 0; i < count; i++) SendWorldPacket(pages[i], target);
            }
            finally { sendingVisualPages = false; }
        }

        private readonly float[] nextBlankCapRepair = new float[MaxPeers + 1];

        private void ReplayFloorStateToPeer(Peer peer, bool pagedVisuals = false, bool boundVisuals = false)
        {
            if (peer == null) return;
            ReplayMeduziCorpseTerminals(peer.handle);
            ReplayDoctorPresentation(peer);
            ReplayRatBossRoomStateTo(peer.handle);
            SendSharedKeySnapshotToPeer(peer.handle);
            SendBlankBossCapSnapshotToPeer(peer.handle);
            nextBlankCapRepair[peer.assignedSlot] = Time.unscaledTime + 3f;
            ReplayDoorLockSnapshotsTo(peer.handle);
            ReplayParallelPunchoutTo(peer.handle);
            if (pagedVisuals) SendVisualPages(peer.handle, 0, peer.assignedSlot, true, !boundVisuals);
            else ReplayCompatPersistentVisualsTo(peer.handle); // only a complete legacy packet that fits
            ReplayCompatChestReconnectSnapshotsTo(peer.handle);
            ReplayMineCartBaselineTo(peer.handle);
            peer.floorReplayedFloor = hostFloorCounter;
        }

        private void HandleFloorReady(byte[] packet, PeerHandle source)
        {
            Peer peer;
            if (!hosting || IsClient || !sessionStarted || !peers.TryGetValue(source, out peer)
                || peer.assignedSlot < 1 || peer.assignedSlot > MaxPeers || peer.recoveryRequired
                || packet[5] != peer.assignedSlot
                || packet[6] > 1 || BitConverter.ToUInt32(packet, 8) != sessionEpoch
                || BitConverter.ToInt32(packet, 12) != hostFloorCounter) return;
            bool pagedVisuals = packet.Length == PacketSize + 8
                && (BitConverter.ToUInt32(packet, PacketSize) & ~1u) == VisualReadyTag;
            if (pagedVisuals && (peer.originBinding == 0u
                || BitConverter.ToUInt32(packet, PacketSize + 4) != peer.originBinding)) return;
            peer.lastRx = 0f;
            if (hostFloorLoading) return;
            AcceptPeerLayoutHash(peer, packet);
            // Receipt is not admission: this flag is consumed outside the first-floor lobby.
            // Preserve mismatch diagnostics/debug opt-in, but a missing hash is never ready.
            if (peer.layoutHash == 0u || !PeerLayoutAllowsBegin(peer))
            {
                peer.loadedFloor = 0;
                peer.floorReplayedFloor = 0;
                return;
            }
            if (!NativeFloorReady(currentFloorDescriptor)) return;
            bool needReplay = peer.loadedFloor != hostFloorCounter || peer.floorReplayedFloor != hostFloorCounter;
            peer.loadedFloor = hostFloorCounter;
            MarkHostCommittedRecoveryJournal(peer.participantId);
            SendHeartStorageFull();
            BeginDrillRoomReplay(peer);
            // Even the very first Attach (or the last Detach) can be lost on UDP.
            if (pagedVisuals && (packet[PacketSize] & 1) != 0) EnsureCompatPersistentVisualController();
            // Bare @PV1 is shared by clients that reject kind 6 and clients that
            // reject unbound peer cuts. Only slot zero is safe for both.
            bool boundVisuals = pagedVisuals && packet[7] == BoundVisualReady;
            if (needReplay) ReplayFloorStateToPeer(peer, pagedVisuals, boundVisuals);
            else
            {
                bool rebound = !LobbySeatReadyBindingMatches(peer);
                if (rebound) SendSharedKeySnapshotToPeer(peer.handle);
                // UDP can lose a begin/end or deliver the first replay before identity admission.
                if (rebound || (Time.unscaledTime >= nextBlankCapRepair[peer.assignedSlot] && BlankBossFloorCap() > 0))
                {
                    SendBlankBossCapSnapshotToPeer(peer.handle);
                    nextBlankCapRepair[peer.assignedSlot] = Time.unscaledTime + 3f;
                }
                if (pagedVisuals) SendVisualPages(peer.handle, 0, peer.assignedSlot, rebound, !boundVisuals);
            }
            // FLOOR-TIMING：主机侧观测到的客机 MsgFloorReady 时刻（每层只记第一条）。
            if (hostFloorCounter == floorTimingHostFloor) LogHostPeerFloorTiming(peer.assignedSlot, Time.unscaledTime);
            // #12-D3/D4：把这份回执绑定到产出它的身份、连接与连接命名空间。
            lobbyLoadReadyOwner[peer.assignedSlot] = peer.participantId;
            lobbyLoadReadyHandle[peer.assignedSlot] = peer.handle;
            lobbyLoadReadyOrigin[peer.assignedSlot] = peer.originBinding;
            if (hostFloorCounter == 1 && lobbyGameplayBegun
                && (lobbyLoadMembers & (1 << peer.assignedSlot)) != 0)
            {
                byte member = (byte)(1 << peer.assignedSlot);
                if (packet[6] == 1) lobbyLoadAcks |= member;
                // A restarted client re-enters the barrier, even if this seat acknowledged
                // Begin in its previous process. Keep retrying until its new report is 1.
                else lobbyLoadAcks &= (byte)~member;
            }
        }

        // #12-D3：席位保留掩码 = 房主自家位 + 仍有参与者身份记录的座位。产品语义：断线超时**保留**
        // 身份等原身份重连（`participants` 不删），只有显式离开走 `ReleaseDepartedSeat` 才删身份。
        private byte LobbySeatReservationMask()
        {
            byte reserved = 1;
            foreach (Peer occupant in participants.Values)
                if (occupant != null && occupant.assignedSlot > 0 && occupant.assignedSlot <= MaxPeers)
                    reserved |= (byte)(1 << occupant.assignedSlot);
            return reserved;
        }

        // #12-D3：回执绑定。产出那一份 `loadedFloor` 的身份与连接必须仍是当前这个座位上的同一个，
        // 否则视为"没有回执"：新身份/新连接都要自己重新装载并重新上报。
        // 连接代次的真实来源（已读源）：`PeerHandle` 的 id 由进程级分配器发号，跨 UDP/Steam adapter 共用，
        // 从 1 起、**永不返回 0、到上限明确失败而不回绕**（Transport.cs:286-301），`Equals` 只比 id
        // （Transport.cs:265-268）；因此"新连接必得不同句柄"不是假设，而是分配器的既有契约。
        // 另外再用 `originBinding`（participantId+incarnation 的连接命名空间，连接被替换时会被 retire）
        // 做一次收紧：两侧都非 0 时必须相等。
        private bool LobbySeatReadyBindingMatches(Peer peer)
        {
            int slot = peer.assignedSlot;
            if (slot < 1 || slot > MaxPeers) return false;
            if (lobbyLoadReadyOwner[slot] == Guid.Empty || lobbyLoadReadyOwner[slot] != peer.participantId) return false;
            // 连接代次以句柄为准：同身份的端点迁移（Identity.cs 的 endpointMoved）会换句柄但**保留** originBinding
            // （BindPeerOrigin 命中既有 originBinding 就原样返回），所以 origin 只能当附加命名空间，不能替代句柄。
            if (!lobbyLoadReadyHandle[slot].Equals(peer.handle)) return false;
            if (peer.originBinding != 0u || lobbyLoadReadyOrigin[slot] != 0u)
                return peer.originBinding == lobbyLoadReadyOrigin[slot];
            return true;
        }

        // #12-D4：Begin 之后仍站得住的 ACK = 房主自家位 + 连接与身份仍与那份回执匹配的座位。
        private byte LobbyAckSeatsStillBound()
        {
            byte stillBound = 1;
            foreach (Peer peer in peers.Values)
                if (peer.assignedSlot > 0 && peer.assignedSlot <= MaxPeers
                    && LobbySeatReadyBindingMatches(peer))
                    stillBound |= (byte)(1 << peer.assignedSlot);
            return stillBound;
        }

        private void ResetFloorDescriptors()
        {
            ResetRunDifficultyState();
            recoveryReceiveQueue.Clear();
            floorsState.pendingRecoveryFloor = null;
            ClearNativeGenerationTrace();
            TraceFloorTransition("reset", true);
            ClearGenAuthority();
            ReleaseNetworkRestartInput();
            ReleaseLobbyLoadInput();
            lobbyLoadMembers = lobbyLoadAcks = 0;
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                lobbyLoadReadyOwner[slot] = Guid.Empty;
                lobbyLoadReadyHandle[slot] = default(PeerHandle);
                lobbyLoadReadyOrigin[slot] = 0u;
            }
            lobbyGameplayBegun = lobbyGameplayBeginSeen = false;
            lobbyLoadDeadline = floorsState.lobbyBeginBroadcastAt = 0f;
            CancelCheckpointTransactions();
            currentFloorDescriptor = null;
            clientLoadingFloor = null;
            clientReadyAdvertisedEpoch = 0u;
            clientReadyAdvertisedFloor = -1;
            clientFloorWait = null;
            clientFloorWaitWire = Guid.Empty;
            clientFloorWaitHost = default(PeerHandle);
            clientFloorWaitSlot = 0;
            floorsState.clientFloorWaitStartedAt = 0f;
            floorsState.clientFloorNativeWaitStarted = floorsState.clientFloorWaitFailed = false;
            hostFloorLoading = false;
            nativeFloorLoadDepth = 0;
            pendingArkReset = 0;
            clientArkReset = 0;
            hasPendingRoomSeal = false;
            floorReadySendTimer = 0f;
            // 前移广播的幂等键与 FLOOR-TIMING 锚点跟着世代一起清，避免下一会话拿旧世代复用。
            floorsState.earlyDescriptorFloor = -1;
            floorsState.earlyDescriptorEpoch = 0u;
            floorsState.earlyDescriptorAt = -1f;
            floorsState.earlyDescriptorSkipFloor = -1;
            floorTimingHostFloor = -1;
            floorsState.floorTimingHostEpoch = 0u;
            floorsState.floorTimingHostBroadcastAt = -1f;
            floorsState.floorTimingHostEarlyAt = -1f;
            floorsState.floorTimingHostPeerReadyAt = -1f;
            floorsState.floorTimingHostLogged = false;
            floorsState.floorTimingClientFloor = -1;
            floorsState.floorTimingClientEpoch = 0u;
            floorsState.floorTimingClientDescriptorAt = -1f;
            floorsState.floorTimingClientTimerAt = -1f;
            floorsState.floorTimingClientSnapshotAt = -1f;
            floorsState.floorTimingClientLoadStartAt = -1f;
            floorsState.floorTimingClientLoadEndAt = -1f;
            floorsState.floorTimingClientReadyAt = -1f;
            floorsState.floorTimingClientLogged = false;
            // #237：会话/世代被重置时，待办槽里的原生换层请求已经没有"宿主授权的 follow"可以承接，
            // 必须显式丢弃并记账，不能留给下一个会话（跨 epoch 的请求正是旧代码静默丢失的那批）。
            ClearDeferredFloorRequests("floor-descriptors-reset");
        }
    }
}
