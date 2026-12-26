using System;
using System.Collections.Generic;
using System.Net;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private readonly EtgMultiplayerEnvironmentState environmentState = new EtgMultiplayerEnvironmentState();
        private readonly EnvironmentTableReplayCore tableReplay = new EnvironmentTableReplayCore();

        internal sealed class NpcTutorialBinding
        {
            internal int Id;
            internal TalkDoerLite Npc;
            internal PlayMakerFSM Machine;
            internal uint AppliedSequence;
        }

        internal sealed class NpcTutorialTailState
        {
            internal readonly Dictionary<int, NpcTutorialBinding> npcTutorialBindings =
                new Dictionary<int, NpcTutorialBinding>();
            internal readonly Dictionary<int, NpcTutorialKill> npcTutorialPending =
                new Dictionary<int, NpcTutorialKill>();
            internal readonly HashSet<int> npcTutorialFinalized = new HashSet<int>();
            internal uint npcTutorialSequence;
            internal float npcTutorialScanAt;
        }

        private readonly NpcTutorialTailState npcTutorialTail = new NpcTutorialTailState();

        internal static int TutorialRoomKey(IntVector2 origin) { return NetworkRoomKey(origin); }
        internal bool TutorialIsClient { get { return IsClient; } }

        private void CaptureNpcTutorialKill(HealthHaver health)
        {
            GameManager manager = GameManager.Instance;
            if (manager == null || !manager.InTutorial || !sessionStarted || IsClient) return;
            NpcTutorialKill kill;
            if (TutorialKnightKillReplay.Capture(npcTutorialTail, health, out kill))
                BroadcastWorldPacket(NpcTutorialWire.Write(kill, ProtocolRevision));
        }

        private void HandleNpcTutorialKill(byte[] packet)
        {
            if (!IsClient) return;
            NpcTutorialKill value;
            if (!NpcTutorialWire.TryRead(packet, ProtocolRevision, out value)) return;
            int id = NetworkRoomKey(new IntVector2(value.RoomX, value.RoomY));
            TutorialKnightKillReplay.Handle(npcTutorialTail, id, value);
        }

        private void TickNpcTutorial()
        {
            if (!sessionStarted || Time.unscaledTime < npcTutorialTail.npcTutorialScanAt) return;
            npcTutorialTail.npcTutorialScanAt = Time.unscaledTime + 1f;
            TutorialKnightKillReplay.Tick(this, npcTutorialTail);
        }

        private void ClearNpcTutorial()
        {
            TutorialKnightKillReplay.Clear(npcTutorialTail);
        }

        private const byte MsgTableFlip = 0x7C;
        private const byte MsgEnvironmentState = 0x7D;
        private const int TableFlipPacketSize = 32;
        private const int EnvironmentPacketSize = 40;
        private const float ChestFuseDuration = 10f;
        private const byte EnvironmentMinor = 1;
        private const byte EnvironmentMajor = 2;
        private const byte EnvironmentObject = 3;
        private const byte EnvironmentTableSpawn = 4;
        private const byte EnvironmentChest = 5;
        // P5-23：场景陷阱（`TrapController` 家族）作为**第 6 类**环境对象参与事务。
        // 触发是"纯状态变化"（尖刺/活板门/火焰陷阱对本端玩家造成伤害属于各端本地结算），
        // 所以只需要把"这一台陷阱已被触发"广播到四端，让四端看到同一个动画状态。
        private const byte EnvironmentTrap = 6;
        private const byte EnvironmentAlive = 0;
        private const byte EnvironmentBroken = 1;
        private const byte EnvironmentSpawned = 2;
        private const byte EnvironmentOpened = 3;
        private const byte EnvironmentDamaged = 4;
        private const byte EnvironmentTriggered = EnvironmentWire.Triggered;
        // Client -> host only (R9.9b): "my own trigger flipped this table, decide it authoritatively".
        // The status space is part of the environment packet's meaning, which is why this slice carries
        // its own protocol revision: an older host would ignore the status and the client's flip would
        // be dropped again, which is exactly the failure this transaction removes.
        private const byte EnvironmentFlipRequest = 5;
        private const byte EnvironmentTrapRequest = 6;
        // The direction the requester's own trigger resolved.  The damage field is unused by this
        // request and byte 26 was reserved, so no existing meaning moves.
        private const int EnvironmentFlipDirectionOffset = 26;
        // R87: TankTreader `BreakableColumn` is environment kind 12. Kinds 8..11
        // belong to pressure doors, fireplaces, kickables and crest doors. Local entry is
        // OnPreRigidbodyCollision (Default->Damaged->Destroyed); the native
        // Destroyed branch runs Exploder.Explode (the damage authority) which must
        // never be replayed on a client. Kind 12 exceeds the warm/index bitmask
        // range, so columns resolve via a dedicated FindObjectsOfType scan (like
        // FindTrap). The cracked intermediate state uses its own status, below.
        private const byte EnvironmentColumn = 12;
        private const byte EnvironmentPedestal = 24;
        // Host->client-only status for the "cracked but standing" state; it exceeds
        // EnvironmentTriggered, so HandleEnvironmentState explicitly admits
        // (kind==Column && status==ColumnCracked).
        private const byte EnvironmentColumnCracked = 6;

        // Wire values are not ordered. Keep the two revision streams independent;
        // only the presentation of a particular native Chest joins their outcomes.
        internal enum ChestEnd : byte { Live, Opened, Broken, Retired }

        internal static ChestEnd ChestEndFor(byte kind, byte status)
        {
            if (kind == EnvironmentMajor)
                return status == EnvironmentBroken ? ChestEnd.Broken : ChestEnd.Live;
            if (kind != EnvironmentChest) return ChestEnd.Live;
            if (status == EnvironmentChestCarried || status == EnvironmentChestMimicTransformed)
                return ChestEnd.Retired;
            if (status == EnvironmentBroken || status == EnvironmentChestFuseExploded)
                return ChestEnd.Broken;
            return status == EnvironmentOpened ? ChestEnd.Opened : ChestEnd.Live;
        }

        internal sealed class ChestTerminalView
        {
            internal ChestEnd end;
            internal string animation;
            internal float finishAt;
            internal tk2dSpriteAnimationClip originalBreak;
            internal bool visualOpen; // custom shell visuals do not grant gameplay state
        }

        internal sealed class EnvironmentState
        {
            public int id;
            public EnvironmentLedger ledger;
            private byte _kind;
            public byte kind
            {
                get { return _kind; }
                set { if (_kind != value) { _kind = value; if (ledger != null) ledger.Wake(this); } }
            }
            private uint _revision;
            public uint revision
            {
                get { return _revision; }
                set { if (_revision != value) { _revision = value; if (ledger != null) ledger.Wake(this); } }
            }
            private byte _lastStatus;
            public byte lastStatus
            {
                get { return _lastStatus; }
                set { if (_lastStatus != value) { _lastStatus = value; if (ledger != null) ledger.Wake(this); } }
            }
            private bool _terminalTrigger;
            public bool terminalTrigger
            {
                get { return _terminalTrigger; }
                set { if (_terminalTrigger != value) { _terminalTrigger = value; if (ledger != null) ledger.Wake(this); } }
            }
            private bool _destroyed;
            public bool destroyed
            {
                get { return _destroyed; }
                set { if (_destroyed != value) { _destroyed = value; if (ledger != null) ledger.Wake(this); } }
            }

            public Vector2 position;
            public float hitPoints;
            public Vector2? majorBreakDirection;
            public int tableSourceWire;
            public FlippableCover tablePrefab;
            public uint moduleShotHash;
            public float? flamePipeEndsAt;
            public int moduleTriggerFrame = -1;
            public float lastPublished;
            public float convergenceUntil;
            public uint convergenceRevision;
            public float replayOnSnapshotAt;
            public int snapshotReplayCycles;
            public bool terminalApplied;
            public uint publishedAudience;
            public DraGunRoomPlaceable waitingDragunBridge;
            public float dragunBridgeDiscoveryAt;
            public byte chestCarrySlot;
            public uint chestCarryToken;
            public bool chestCarryApplied;
            public bool coopChest;
            public bool chestRevival;
            public bool truthChest;
            public ShrineChestResult bossRewardChest;
            public bool bossRewardChestSpawned;
            public Chest bossRewardChestInstance;
            public Chest fuseChest;
            public float fuseEndsAt;
            public float fuseKillRepublishUntil;
            public byte switchDirection;
        }

        // Track writes from all partial classes, including same-key replacements.
        // The ledger only grows until floor clear; stale queued instances are detached.
        internal sealed class EnvironmentLedger : Dictionary<int, EnvironmentState>
        {
            public readonly Queue<EnvironmentState> pending = new Queue<EnvironmentState>();
            private readonly HashSet<EnvironmentState> queued = new HashSet<EnvironmentState>();
            public readonly EnvironmentDue due = new EnvironmentDue();

            public new EnvironmentState this[int id]
            {
                get { return base[id]; }
                set
                {
                    EnvironmentState old;
                    if (TryGetValue(id, out old)) old.ledger = null;
                    base[id] = value;
                    value.ledger = this;
                    Wake(value);
                }
            }

            public new void Add(int id, EnvironmentState value)
            {
                base.Add(id, value);
                value.ledger = this;
                Wake(value);
            }

            public void Wake(EnvironmentState state)
            {
                Retain(state);
                due.Wake();
            }

            public void Retain(EnvironmentState state)
            {
                if (queued.Add(state)) pending.Enqueue(state);
            }

            public EnvironmentState Take()
            {
                EnvironmentState state = pending.Dequeue();
                queued.Remove(state);
                return state;
            }

            public void Replay()
            {
                foreach (EnvironmentState state in Values) Retain(state);
                due.Wake();
            }

            public new void Clear()
            {
                foreach (EnvironmentState state in Values) state.ledger = null;
                base.Clear();
                queued.Clear();
                pending.Clear();
                due.Wake();
            }
        }

        // Sleep only after a complete bounded sweep. A mutation invalidates
        // the deadline without rewinding the round-robin order.
        internal sealed class EnvironmentDue
        {
            private int remaining;
            private float next;
            public void Wake() { remaining = 0; next = 0f; }
            public void Schedule(float at) { if (at < next) next = at; }
            public int Budget(int count, int limit, float now)
            {
                if (remaining == 0)
                {
                    if (now < next) return 0;
                    next = float.PositiveInfinity;
                    remaining = count;
                }
                int n = Math.Min(limit, remaining);
                remaining -= n;
                return n;
            }
        }

        // Client-side pending requests are keyed by transaction, not by object:
        // two legitimate attacks on the same object are two transactions, and
        // the host's precise ACK names the one it answered.
        internal sealed class ClientEnvironmentRequest
        {
            public byte[] packet;
            public int id;
            public uint txn;
            public float firstSentAt;
            public float nextRetryAt;
            public int attempts;
        }

        internal struct ChestKeyEscrow
        {
            public int id;
            public PlayerConsumables payer;
            public bool ratKey;
            public float queuedAt;

            public void Refund()
            {
                if (ratKey) payer.ResourcefulRatKeys++; // Only rat keys are locally escrowed.
            }
        }

        private uint ResolveEnvironmentTransaction(uint txn = 0u)
        {
            return environmentState.environmentRequestCursor.Resolve(txn);
        }

        private uint NextEnvironmentRequestId() { return ResolveEnvironmentTransaction(); }
        private uint PeekEnvironmentRequestId() { return environmentState.environmentRequestCursor.Current; }
        private void ResetEnvironmentRequestCursor() { environmentState.environmentRequestCursor.Reset(); }

        // The request deadline is anchored to the first send and never moves:
        // retries get their own schedule so a host that never answers still
        // fails after the total timeout instead of being retried forever.
        private const float EnvironmentRequestRetryInterval = 0.35f;
        // Client-side send pacing.  A room full of breakables can break a dozen
        // objects in one frame; sending them all at once puts a burst into the
        // host's admission queue that no per-frame native scheduler can drain
        // inside the plan's queue bound (7.1: a message must not sit 200ms just
        // because the queue is not full).  The client therefore spreads its
        // own requests with a small token bucket; the host still sees every
        // transaction, just not all in one frame.
        private const float EnvironmentSendRatePerSecond = 20f;
        // The pacer's burst is deliberately no larger than a couple of frames
        // of the host's drain budget: a bigger burst would only build a queue
        // the host cannot drain inside the plan's queue bound.
        internal const float EnvironmentSendBurst = 4f;
        private const int PendingEnvironmentSendsCapacity = 256;
        private const float EnvironmentRequestTotalTimeout = 5f;
        private const float EnvironmentMissingCacheSeconds = 0.5f;
        private const int EnvironmentIndexCapacity = 4096;
        private const int EnvironmentMissingCacheCapacity = 512;
        // 冻结的"作者位置"身份（本次修复的核心，仿表的 `environmentTableIdByInstance` 先例）。
        // `EnvironmentId` 的哈希把**调用时刻的坐标**盖进去 ⇒ 一口被 destabilize 的锅漂移后重算出的 id
        // 就变了：索引条目被判 stale、线性查必然失配、只剩半径 3f 的兜底。这里把 id 冻结在**列表重建**
        // 那一刻（那时对象还在作者位置上），之后一律读冻结值 ⇒ 请求端与主机端读到同一个数，与漂移无关。
        // 表 / 宝箱 / 陷阱**不参与**：表有自己的冻结与移动重索引（`ReindexTableAfterMove`），
        // 宝箱与陷阱不会漂移。
        internal sealed class FrozenEnvironmentId
        {
            public byte kind;
            public int id;
        }

        private enum ChestRejectReason : byte
        {
            None = 0,
            NotFound = 1,
            Terminal = 2,
            TemporarilyUnopenable = 3,
            DrillInProgress = 4,
            KeyRequired = 5,
            Mimic = 6,
            Busy = 7,
            LockBroken = 8,
            Sealed = 9,
            CustomBlocked = 10
        }

        private const int EnvironmentFrozenIdCapacity = 8192;
        private const int EnvironmentMissLogCap = 8;
        private const int EnvironmentIdDetailNearCap = 6;
        private const float EnvironmentIdDetailNearSq = 64f;
        // Keep legacy diagnostic fields stable; protocol 77 never rekeys a table.
        private const long tableReKeys = 0;
        private const int EnvironmentTableFlipMaxAttempts = 8;
        private const long tableFlipsReKeyed = 0;
        private const byte EnvironmentSourceState = 0;
        private const byte EnvironmentSourceReporter = 1;
        private const byte EnvironmentSourceDrain = 2;
        private const byte EnvironmentSourceHostPush = 3;
        private const byte EnvironmentSourceHostRequest = 4;
        // R4 诊断：每层一次的 ENV-IDS 转储（按 kind 排序的冻结 id 列表，供四端日志差集点名差额物体）。
        private const int EnvironmentIdsDumpPerKindCap = 64;
        // C-1（第 22 轮裁定）：每层一次的 `ENV-PROBE`（本层可破坏装饰的 `name+type`），用来判定
        // "可破坏柱"落在哪一类原生组件上。有界：每类最多 32 个去重名字，超限打 `<截断> n=<总数>`。
        private const int EnvironmentProbePerKindCap = 32;
        private const float EnvironmentIdsWarmDeadlineSeconds = 15f;
        private const int EnvironmentReplayMaxAttempts = 8;
        private const float EnvironmentTerminalReplayRetrySeconds = 5f;
        private const float EnvironmentSnapshotReplayMaxBackoffSeconds = 30f;
        private const float EnvironmentReplayAttemptWindowSeconds = 2f;
        private const int EnvironmentReplayGiveUpLogCap = 8;
        private const float EnvironmentIndexRebuildSeconds = 1f;
        // A scene walk is ~4.6ms, and entering a room delivers that room's whole
        // environment snapshot at once: replaying every state in one frame cost
        // 127ms on a client (STALL-OURS phases: world=127.3ms).  The work is now
        // bounded per frame; anything over budget stays pending and is retried on
        // the next frame, which is the plan's fair-budget rule.
        private const int EnvironmentScansPerFrame = 1;
        private const int EnvironmentStatesPerTick = 8;
        // Environment replay itself is the expensive part: a single
        // MsgEnvironmentState datagram costs 5-6ms because it runs a native
        // Break()/flip with VFX and debris (measured: SLOW PACKET inner=0x7D
        // len=52 ms=5.40-5.97). Receive only queues; native replay runs in TickEnvironment.
        internal const int EnvironmentReplaysPerFrame = 0;
        private const int EnvironmentReplayDrainPerFrame = 2;
        // The host applies a client's damage request through the same native
        // break path (5-8ms with VFX and debris: RECV-SLOW samples of
        // 5.09-8.37ms@0x7D).  Running that inside the receive pump pushed the
        // host's receive p99 to 5.5-5.75ms against the plan's 4ms bar, so the
        // pump now only validates and queues; the tick applies one per frame.
        // One admitted host-side request.  It carries the isolation identity it
        // was received with (session epoch, floor, connection generation) so the
        // per-frame application can re-check it after a floor change or a
        // reconnect (review P1-02/P1-05).
        internal sealed class PendingEnvironmentRequest
        {
            public CrestOfferingFrame crestOffering;
            public NpcPersonalVariant personalVariant;
            public TorchEvent torch;
            public DemonFaceWaterEvent demonFaceWater;
            public byte[] packet;
            public int slot;
            public uint txn;
            public int floor;
            public uint epoch;
            public uint connectionGeneration;
            public uint bigShotgunBinding;
            public float receivedAt;
            public float trapRetryAt;
            public byte trapAck;
            public bool trapDeferredToExternalQueue;
            public PeerHandle source;
        }

        // Per-connection queues drained in a rotating order: a client that
        // floods requests cannot push another client's work behind its own
        // backlog (plan 7.1/7.2; review P2-12).
        internal sealed class HostEnvironmentQueue
        {
            public Peer connection;
            public readonly Queue<PendingEnvironmentRequest> requests = new Queue<PendingEnvironmentRequest>();
        }

        // Plan 7.1 capacity for pending reliable events: 256 per connection
        // (the previous 16/64 was far below the plan's own initial value and
        // overflowed on a normal room-entry burst).
        private const int PendingHostRequestCapacity = 1024;
        private const int PendingHostRequestPerConnection = 256;
        // Native applies per frame on the host (see TickHostEnvironmentRequests).
        private const int HostEnvironmentRequestsPerFrame = 3;
        private const byte MsgEnvironmentAck = 0x85;
        private const byte EnvironmentAckApplied = 1;
        private const byte EnvironmentAckTerminal = 2;
        private const byte EnvironmentAckUnknown = 3;
        private const byte EnvironmentAckBusy = 4;
        private const byte EnvironmentLedgerRetryable = 5;
        // A parked replay whose object cannot be resolved yet is retried on a
        // slow cadence: retrying it every frame turned one unresolvable pot into
        // ~120 lookups and ~120 log lines per second on that client.
        private const float EnvironmentReplayRetrySeconds = 0.25f;
        // HangingInteractionPolicy reads the native flags. Host application and client
        // replay both use the cached TriggerFallInteracted method in CallHangingFall.
        private static MethodInfo hangingFallInteracted;
        private static readonly FieldInfo ChestExtantFuseField = AccessTools.Field(typeof(Chest), "extantFuse");
        private static readonly FieldInfo ChestBreakOverride = AccessTools.Field(typeof(Chest), "overrideBreakAnimName");
        private static readonly FieldInfo ChestSpawnPending = AccessTools.Field(typeof(Chest), "m_temporarilyUnopenable");
        private static readonly MethodInfo ChestExplodeInSadnessMethod = AccessTools.Method(typeof(Chest), "ExplodeInSadness");
        private static readonly FieldInfo GungeonEggBrokenField = AccessTools.Field(typeof(GungeonEggItem), "m_isBroken");
        private static readonly MethodInfo GungeonEggHatchMethod = AccessTools.Method(typeof(GungeonEggItem), "HatchToDragun");

        private void InstallEnvironmentHooks(Harmony harmony)
        {
            foreach (Type type in new[] { typeof(MinorBreakable), typeof(MajorBreakable), typeof(BreakableObject), typeof(FlippableCover) })
                harmony.Patch(AccessTools.Method(type, "Start"),
                    postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "EnvironmentObjectStarted"));
            InstallTruthChestHooks(harmony);
            InstallMirrorShatterHooks(harmony);
            InstallFireplaceHooks(harmony);
            InstallKickableHooks(harmony);
            InstallCrestStateHooks(harmony);
            InstallTorchHooks(harmony);
            InstallDemonFaceWaterHooks(harmony);
            InstallSellPresentationHooks(harmony);
            InstallRatTheftHooks(harmony);
            Type hooks = typeof(EtgMultiplayerPlugin);
            harmony.Patch(AccessTools.Method(typeof(CursePotController), "Update"),
                prefix: new HarmonyMethod(hooks.GetMethod("CursePotUpdatePrefix")),
                postfix: new HarmonyMethod(hooks.GetMethod("CursePotUpdatePostfix")));
            MethodInfo flipDirection = AccessTools.Method(typeof(FlippableCover), "Flip",
                new Type[] { typeof(DungeonData.Direction) });
            if (flipDirection != null)
                harmony.Patch(flipDirection,
                    prefix: new HarmonyMethod(hooks.GetMethod("TableFlipPrefix")),
                    postfix: new HarmonyMethod(hooks.GetMethod("TableFlipPostfix")));
            MethodInfo flipBody = AccessTools.Method(typeof(FlippableCover), "Flip",
                new Type[] { typeof(SpeculativeRigidbody) });
            if (flipBody != null)
                harmony.Patch(flipBody,
                    prefix: new HarmonyMethod(hooks.GetMethod("TablePlayerFlipPrefix")),
                    finalizer: new HarmonyMethod(hooks.GetMethod("TablePlayerFlipFinalizer")));

            // D-2（第 22 轮裁定）：悬挂物（吊灯/塌方）的两条**纯本地**入口各挂一个 postfix ——
            //   `Trigger(int)`：`triggerObjectPrefab == null` 时落到 `TriggerFallBroken`（远端玩家踩触发区走这条）；
            //   `Interact(PlayerController)`：落到 `TriggerFallInteracted`（玩家按交互键走这条）。
            // 两条都只管"主机登记 + 发布"，客户端由 `HandleEnvironmentState` 重放（CallFallInteracted）。
            MethodInfo hangingTrigger = AccessTools.Method(typeof(HangingObjectController), "Trigger", new Type[] { typeof(int) });
            if (hangingTrigger != null)
                harmony.Patch(hangingTrigger,
                    prefix: new HarmonyMethod(hooks.GetMethod("HangingObjectTriggerPrefix")),
                    postfix: new HarmonyMethod(hooks.GetMethod("HangingObjectTriggerPostfix")));
            MethodInfo hangingInteract = AccessTools.Method(typeof(HangingObjectController), "Interact", new Type[] { typeof(PlayerController) });
            if (hangingInteract != null)
                harmony.Patch(hangingInteract,
                    prefix: new HarmonyMethod(hooks.GetMethod("HangingObjectInteractPrefix")),
                    postfix: new HarmonyMethod(hooks.GetMethod("HangingObjectInteractPostfix")));
            // Breakable callbacks bypass Trigger/Interact; observe the actual native fall too.
            foreach (string name in new string[] { "TriggerFallBroken", "TriggerFallInteracted" })
            {
                try
                {
                    MethodInfo fall = AccessTools.Method(typeof(HangingObjectController), name);
                    if (fall == null) { LogBoth("Hanging fall hook target missing: " + name); continue; }
                    harmony.Patch(fall, postfix: new HarmonyMethod(hooks.GetMethod("HangingObjectInteractPostfix")));
                }
                catch (Exception error) { LogBoth("Hanging fall hook failed: " + name + ": " + error.Message); }
            }

            MethodInfo trapTrigger = AccessTools.Method(typeof(BasicTrapController), "TriggerTrap",
                new Type[] { typeof(SpeculativeRigidbody) });
            if (trapTrigger != null)
                harmony.Patch(trapTrigger,
                    prefix: new HarmonyMethod(hooks.GetMethod("BasicTrapTriggerTrapPrefix")),
                    postfix: new HarmonyMethod(hooks.GetMethod("BasicTrapTriggerTrapPostfix")));

            MethodInfo trapDamage = AccessTools.Method(typeof(BasicTrapController), "Damage",
                new Type[] { typeof(SpeculativeRigidbody) });
            if (trapDamage != null)
                harmony.Patch(trapDamage,
                    prefix: new HarmonyMethod(hooks.GetMethod("BasicTrapDamageRescueGuardPrefix")));

            MethodInfo cartTurretUpdate = AccessTools.Method(typeof(CartTurretController), "Update", Type.EmptyTypes);
            if (cartTurretUpdate != null)
                harmony.Patch(cartTurretUpdate,
                    prefix: new HarmonyMethod(hooks.GetMethod("CartTurretUpdatePrefix")));

            MethodInfo simpleTurretUpdate = AccessTools.Method(typeof(SimpleTurretController), "Update", Type.EmptyTypes);
            if (simpleTurretUpdate != null)
                harmony.Patch(simpleTurretUpdate,
                    prefix: new HarmonyMethod(hooks.GetMethod("SimpleTurretUpdatePrefix")));

            MethodInfo projTrapTrigger = AccessTools.Method(typeof(ProjectileTrapController), "TriggerTrap",
                new Type[] { typeof(SpeculativeRigidbody) });
            if (projTrapTrigger != null)
                harmony.Patch(projTrapTrigger,
                    prefix: new HarmonyMethod(hooks.GetMethod("ProjectileTrapRescueGuardPrefix")));

            Type trapStateType = ChallengeTrapPhase != null
                ? ChallengeTrapPhase.FieldType
                : AccessTools.Inner(typeof(BasicTrapController), "State");
            MethodInfo pitTrapBeginState = trapStateType != null
                ? AccessTools.Method(typeof(PitTrapController), "BeginState", new Type[] { trapStateType })
                : null;
            if (pitTrapBeginState != null)
                harmony.Patch(pitTrapBeginState,
                    prefix: new HarmonyMethod(hooks.GetMethod("PitTrapBeginStateRescuePrefix")));

            MethodInfo pathingTrapDamage = AccessTools.Method(typeof(PathingTrapController), "Damage",
                new Type[] { typeof(SpeculativeRigidbody), typeof(float), typeof(float) });
            if (pathingTrapDamage != null)
                harmony.Patch(pathingTrapDamage,
                    prefix: new HarmonyMethod(hooks.GetMethod("PathingTrapDamageRescueGuardPrefix")));

            HarmonyMethod registerFloorTrap = new HarmonyMethod(hooks.GetMethod("FloorTrapStartedPostfix"));
            foreach (Type trapType in new[] { typeof(BasicTrapController), typeof(HangingObjectController),
                typeof(ForgeCrushDoorController), typeof(MineCartSwitch), typeof(ForgeFlamePipeController),
                typeof(BrazierController), typeof(AlarmMushroom) })
            {
                MethodInfo start = AccessTools.DeclaredMethod(trapType, "Start");
                if (start != null) harmony.Patch(start, postfix: registerFloorTrap);
            }

            MethodInfo mineCartSwitchCollision = AccessTools.Method(typeof(MineCartSwitch), "HandleRigidbodyCollision",
                new Type[] { typeof(CollisionData) });
            if (mineCartSwitchCollision != null)
                harmony.Patch(mineCartSwitchCollision,
                    prefix: new HarmonyMethod(hooks.GetMethod("MineCartSwitchCollisionPrefix")),
                    postfix: new HarmonyMethod(hooks.GetMethod("MineCartSwitchCollisionPostfix")));

            MethodInfo flamePipeCollision = AccessTools.Method(typeof(ForgeFlamePipeController), "HandleRigidbodyCollision",
                new Type[] { typeof(CollisionData) });
            if (flamePipeCollision != null)
                harmony.Patch(flamePipeCollision,
                    prefix: new HarmonyMethod(hooks.GetMethod("FlamePipeCollisionPrefix")),
                    postfix: new HarmonyMethod(hooks.GetMethod("FlamePipeCollisionPostfix")));
            MethodInfo flamePipeBeam = AccessTools.Method(typeof(ForgeFlamePipeController), "HandleBeamCollision",
                new Type[] { typeof(BeamController) });
            if (flamePipeBeam != null)
                harmony.Patch(flamePipeBeam,
                    prefix: new HarmonyMethod(hooks.GetMethod("FlamePipeBeamPrefix")),
                    postfix: new HarmonyMethod(hooks.GetMethod("FlamePipeBeamPostfix")));

            MethodInfo brazierInteract = AccessTools.Method(typeof(BrazierController), "Interact",
                new Type[] { typeof(PlayerController) });
            if (brazierInteract != null)
                harmony.Patch(brazierInteract,
                    prefix: new HarmonyMethod(hooks.GetMethod("BrazierInteractPrefix")),
                    postfix: new HarmonyMethod(hooks.GetMethod("BrazierInteractPostfix")));
            MethodInfo brazierCollision = AccessTools.Method(typeof(BrazierController), "OnPlayerCollision",
                new Type[] { typeof(PlayerController) });
            if (brazierCollision != null)
                harmony.Patch(brazierCollision,
                    prefix: new HarmonyMethod(hooks.GetMethod("BrazierCollisionPrefix")),
                    postfix: new HarmonyMethod(hooks.GetMethod("BrazierCollisionPostfix")));

            MethodInfo warpWingTrigger = AccessTools.Method(typeof(WarpWingPortalController), "HandleTriggerEntered",
                new Type[] { typeof(SpeculativeRigidbody), typeof(SpeculativeRigidbody), typeof(CollisionData) });
            if (warpWingTrigger != null)
                harmony.Patch(warpWingTrigger, prefix: new HarmonyMethod(hooks.GetMethod("WarpWingTriggerPrefix")));
            MethodInfo warpWingTeleport = AccessTools.Method(typeof(WarpWingPortalController), "DoTeleport",
                new Type[] { typeof(PlayerController) });
            if (warpWingTeleport != null)
                harmony.Patch(warpWingTeleport, prefix: new HarmonyMethod(hooks.GetMethod("WarpWingTeleportPrefix")));
            MethodInfo marineLavaTrigger = AccessTools.Method(typeof(BossFinalMarineLavaController), "OnTriggerCollision",
                new Type[] { typeof(SpeculativeRigidbody), typeof(SpeculativeRigidbody), typeof(CollisionData) });
            if (marineLavaTrigger != null)
                harmony.Patch(marineLavaTrigger, prefix: new HarmonyMethod(hooks.GetMethod("MarineLavaTriggerPrefix")));

            MethodInfo alarmCollision = AccessTools.Method(typeof(AlarmMushroom), "HandleTriggerCollision",
                new Type[] { typeof(SpeculativeRigidbody), typeof(SpeculativeRigidbody), typeof(CollisionData) });
            if (alarmCollision != null)
                harmony.Patch(alarmCollision, prefix: new HarmonyMethod(hooks.GetMethod("AlarmMushroomCollisionPrefix")));
            MethodInfo alarmTrigger = AccessTools.Method(typeof(AlarmMushroom), "Trigger");
            if (alarmTrigger != null)
                harmony.Patch(alarmTrigger, prefix: new HarmonyMethod(hooks.GetMethod("AlarmMushroomTriggerPrefix")));

            MethodInfo warpPointTrigger = AccessTools.Method(typeof(WarpPointHandler), "HandleTriggerEntered",
                new Type[] { typeof(SpeculativeRigidbody), typeof(SpeculativeRigidbody), typeof(CollisionData) });
            if (warpPointTrigger != null)
                harmony.Patch(warpPointTrigger, prefix: new HarmonyMethod(hooks.GetMethod("WarpPointTriggerPrefix")));

            MethodInfo babyDragunUpdate = AccessTools.Method(typeof(BabyDragunJailController), "Update");
            if (babyDragunUpdate != null)
                harmony.Patch(babyDragunUpdate,
                    prefix: new HarmonyMethod(hooks.GetMethod("BabyDragunJailUpdatePrefix")),
                    postfix: new HarmonyMethod(hooks.GetMethod("BabyDragunJailUpdatePostfix")));
            foreach (string name in new[] { "EatCorpse", "HandleSoldItem" })
            {
                MethodInfo feed = AccessTools.Method(typeof(BabyDragunJailController), name);
                harmony.Patch(AccessTools.EnumeratorMoveNext(feed),
                    transpiler: new HarmonyMethod(hooks, "BabyDragunRewardTranspiler"));
                harmony.Patch(feed, prefix: new HarmonyMethod(hooks, "BabyDragunFeedPrefix"));
            }
            MethodInfo babyDragunDestroy = AccessTools.Method(typeof(BabyDragunJailController), "OnDestroy");
            if (babyDragunDestroy != null)
                harmony.Patch(babyDragunDestroy, prefix: new HarmonyMethod(hooks.GetMethod("BabyDragunJailDestroyPrefix")));

            MethodInfo secretSwitchInteract = AccessTools.Method(typeof(SimpleSecretRoomTrigger), "Interact",
                new Type[] { typeof(PlayerController) });
            if (secretSwitchInteract != null)
                harmony.Patch(secretSwitchInteract,
                    prefix: new HarmonyMethod(hooks.GetMethod("SimpleSecretSwitchInteractPrefix")),
                    postfix: new HarmonyMethod(hooks.GetMethod("SimpleSecretSwitchInteractPostfix")));
            MethodInfo secretSwitchTrigger = AccessTools.Method(typeof(SimpleSecretRoomTrigger), "HandleTrigger",
                new Type[] { typeof(SpeculativeRigidbody), typeof(SpeculativeRigidbody) });
            if (secretSwitchTrigger != null)
                harmony.Patch(secretSwitchTrigger,
                    prefix: new HarmonyMethod(hooks.GetMethod("SimpleSecretSwitchTriggerPrefix")),
                    postfix: new HarmonyMethod(hooks.GetMethod("SimpleSecretSwitchTriggerPostfix")));

            MethodInfo interactableDoorInteract = AccessTools.Method(typeof(InteractableDoorController), "Interact",
                new Type[] { typeof(PlayerController) });
            if (interactableDoorInteract != null)
                harmony.Patch(interactableDoorInteract,
                    prefix: new HarmonyMethod(hooks.GetMethod("InteractableDoorInteractPrefix")),
                    postfix: new HarmonyMethod(hooks.GetMethod("InteractableDoorInteractPostfix")));
            MethodInfo interactableDoorOpen = AccessTools.Method(typeof(InteractableDoorController), "Open");
            if (interactableDoorOpen != null)
                harmony.Patch(interactableDoorOpen,
                    postfix: new HarmonyMethod(hooks.GetMethod("InteractableDoorOpenPostfix")));

            MethodInfo secretRoomOpenDoor = AccessTools.Method(typeof(SecretRoomManager), "OpenDoor", Type.EmptyTypes);
            if (secretRoomOpenDoor != null)
                harmony.Patch(secretRoomOpenDoor,
                    postfix: new HarmonyMethod(hooks.GetMethod("ComplexSecretDoorOpenPostfix")));

            MethodInfo portalGunTrigger = AccessTools.Method(typeof(PortalGunPortalController), "HandleTriggerCollision",
                new Type[] { typeof(SpeculativeRigidbody), typeof(SpeculativeRigidbody), typeof(CollisionData) });
            if (portalGunTrigger != null)
                harmony.Patch(portalGunTrigger, prefix: new HarmonyMethod(hooks.GetMethod("PortalGunTriggerPrefix")));

            MethodInfo slideCollision = AccessTools.Method(typeof(SlideSurface), "OnPreRigidbodyCollision",
                new Type[] { typeof(SpeculativeRigidbody), typeof(PixelCollider),
                    typeof(SpeculativeRigidbody), typeof(PixelCollider) });
            if (slideCollision != null)
                harmony.Patch(slideCollision, prefix: new HarmonyMethod(hooks.GetMethod("SlideSurfaceCollisionPrefix")));

            MethodInfo bridgeRegen = AccessTools.Method(typeof(InvisibleBridgeMaker), "RegenerateBridge");
            if (bridgeRegen != null)
                harmony.Patch(bridgeRegen,
                    prefix: new HarmonyMethod(hooks.GetMethod("InvisibleBridgeRegeneratePrefix")),
                    postfix: new HarmonyMethod(hooks.GetMethod("InvisibleBridgeRegeneratePostfix")));
            MethodInfo bridgeDamaged = AccessTools.Method(typeof(InvisibleBridgeMaker), "HandlePlayerDamaged",
                new Type[] { typeof(PlayerController) });
            if (bridgeDamaged != null)
                harmony.Patch(bridgeDamaged, prefix: new HarmonyMethod(hooks.GetMethod("InvisibleBridgeDamagedPrefix")));

            MethodInfo trapEnemyActivate = AccessTools.Method(typeof(TrapEnemyConfigurator), "Activate",
                new Type[] { typeof(PlayerController) });
            if (trapEnemyActivate != null)
                harmony.Patch(trapEnemyActivate, prefix: new HarmonyMethod(hooks.GetMethod("TrapEnemyActivatePrefix")));
            MethodInfo trapEnemyUpdate = AccessTools.Method(typeof(TrapEnemyConfigurator), "Update");
            if (trapEnemyUpdate != null)
                harmony.Patch(trapEnemyUpdate, prefix: new HarmonyMethod(hooks.GetMethod("TrapEnemyUpdatePrefix")));

            MethodInfo eggTrigger = AccessTools.Method(typeof(GungeonEggItem), "HandleTriggerCollision",
                new Type[] { typeof(SpeculativeRigidbody), typeof(SpeculativeRigidbody), typeof(CollisionData) });
            if (eggTrigger != null)
                harmony.Patch(eggTrigger, prefix: new HarmonyMethod(hooks.GetMethod("GungeonEggTriggerPrefix")));
            MethodInfo eggHatch = AccessTools.Method(typeof(GungeonEggItem), "HatchToDragun");
            if (eggHatch != null)
                harmony.Patch(eggHatch,
                    prefix: new HarmonyMethod(hooks.GetMethod("GungeonEggHatchPrefix")),
                    postfix: new HarmonyMethod(hooks.GetMethod("GungeonEggHatchPostfix")));

            MethodInfo crushTrigger = AccessTools.Method(typeof(ForgeCrushDoorController), "HandleTrigger");
            if (crushTrigger != null)
                harmony.Patch(crushTrigger,
                    prefix: new HarmonyMethod(hooks.GetMethod("CrushDoorTriggerPrefix")),
                    postfix: new HarmonyMethod(hooks.GetMethod("CrushDoorTriggerPostfix")));
            MethodInfo crushImpact = AccessTools.Method(typeof(ForgeCrushDoorController), "HandleAnimationEvent");
            if (crushImpact != null)
                harmony.Patch(crushImpact,
                    prefix: new HarmonyMethod(hooks.GetMethod("CrushDoorImpactPrefix")));

            harmony.Patch(AccessTools.Method(typeof(BasicBeamController), "FindBeamTarget"),
                transpiler: new HarmonyMethod(hooks, "BeamTargetMinorTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(BasicBeamController), "HandleBeamFrame"),
                transpiler: new HarmonyMethod(hooks, "BeamFrameMinorTranspiler"));
            MethodInfo minorContact = AccessTools.Method(typeof(MinorBreakable), "OnPreCollision",
                new Type[] { typeof(SpeculativeRigidbody), typeof(PixelCollider),
                    typeof(SpeculativeRigidbody), typeof(PixelCollider) });
            if (minorContact != null)
                harmony.Patch(minorContact, prefix: new HarmonyMethod(hooks.GetMethod("MinorProjectileCollisionPrefix")));
            MethodInfo minorBreak = AccessTools.Method(typeof(MinorBreakable), "Break", Type.EmptyTypes);
            if (minorBreak != null)
                harmony.Patch(minorBreak, prefix: new HarmonyMethod(hooks.GetMethod("MinorBreakPrefix")),
                    postfix: new HarmonyMethod(hooks.GetMethod("MinorBreakPostfix")));
            MethodInfo minorBreakDirection = AccessTools.Method(typeof(MinorBreakable), "Break",
                new Type[] { typeof(Vector2) });
            if (minorBreakDirection != null)
                harmony.Patch(minorBreakDirection, prefix: new HarmonyMethod(hooks.GetMethod("MinorBreakPrefix")),
                    postfix: new HarmonyMethod(hooks.GetMethod("MinorBreakPostfix")));
            harmony.Patch(AccessTools.Method(typeof(MinorBreakable), "HandleSynergies"),
                transpiler: new HarmonyMethod(hooks.GetMethod("MinorBlankTranspiler")));
            MethodInfo majorBreak = AccessTools.Method(typeof(MajorBreakable), "Break",
                new Type[] { typeof(Vector2) });
            if (majorBreak != null)
                harmony.Patch(majorBreak, prefix: new HarmonyMethod(hooks.GetMethod("MajorBreakPrefix")),
                    postfix: new HarmonyMethod(hooks.GetMethod("MajorBreakPostfix")));
            MethodInfo majorDamage = AccessTools.Method(typeof(MajorBreakable), "ApplyDamage",
                new Type[] { typeof(float), typeof(Vector2), typeof(bool), typeof(bool), typeof(bool) });
            if (majorDamage != null)
                harmony.Patch(majorDamage, prefix: new HarmonyMethod(hooks.GetMethod("MajorDamagePrefix")),
                    postfix: new HarmonyMethod(hooks.GetMethod("MajorDamagePostfix")));
            MethodInfo objectBreak = AccessTools.Method(typeof(BreakableObject), "Break",
                Type.EmptyTypes);
            if (objectBreak != null)
                harmony.Patch(objectBreak, prefix: new HarmonyMethod(hooks.GetMethod("BreakableObjectPrefix")),
                    postfix: new HarmonyMethod(hooks.GetMethod("BreakableObjectPostfix")));
            MethodInfo foldingEffect = AccessTools.Method(typeof(FoldingTableItem), "DoEffect",
                new Type[] { typeof(PlayerController) });
            if (foldingEffect != null)
                harmony.Patch(foldingEffect,
                    prefix: new HarmonyMethod(hooks.GetMethod("FoldingTablePrePrefix")),
                    postfix: new HarmonyMethod(hooks.GetMethod("FoldingTablePostfix")));
            MethodInfo tableFlocking = AccessTools.Method(typeof(TableFlipItem), "HandleTableFlocking");
            if (tableFlocking != null)
                harmony.Patch(tableFlocking, prefix: new HarmonyMethod(hooks.GetMethod("TableFlockingPrefix")),
                    finalizer: new HarmonyMethod(hooks.GetMethod("TableFlockingFinalizer")));
            MethodInfo tableRocket = AccessTools.Method(typeof(TableFlipItem), "HandleProjectileEffect");
            if (tableRocket != null)
                harmony.Patch(tableRocket, prefix: new HarmonyMethod(hooks.GetMethod("TableRocketPrefix")));
            InstallTableRageHooks(harmony);
            harmony.Patch(AccessTools.Method(typeof(Chest), "Interact", new Type[] { typeof(PlayerController) }),
                prefix: new HarmonyMethod(hooks, "ChestKeyInteractPrefix"),
                transpiler: new HarmonyMethod(hooks, "RatChestInteractTranspiler"),
                finalizer: new HarmonyMethod(hooks, "ChestSharedKeyFinalizer"));
            MethodInfo chestOpen = AccessTools.Method(typeof(Chest), "Open",
                new Type[] { typeof(PlayerController) });
            if (chestOpen != null)
                harmony.Patch(chestOpen, prefix: new HarmonyMethod(hooks.GetMethod("ChestOpenPrefix")),
                    postfix: new HarmonyMethod(hooks.GetMethod("ChestOpenPostfix")),
                    transpiler: new HarmonyMethod(hooks, "CoopChestTranspiler"));
            MethodInfo synergyChest = AccessTools.Method(typeof(Chest), "HandleSynergyGambleChest");
            harmony.Patch(synergyChest, postfix: new HarmonyMethod(hooks, "ChestSynergyStarted"));
            harmony.Patch(AccessTools.EnumeratorMoveNext(synergyChest),
                transpiler: new HarmonyMethod(hooks, "CoopChestModeTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(Chest), "OnBroken"),
                prefix: new HarmonyMethod(hooks, "CoopChestBrokenPrefix"),
                transpiler: new HarmonyMethod(hooks, "CoopChestTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(Chest), "Initialize"),
                prefix: new HarmonyMethod(hooks, "CoopChestInitializePrefix"),
                transpiler: new HarmonyMethod(hooks, "CoopChestTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(Chest), "ConfigureOnPlacement"),
                postfix: new HarmonyMethod(hooks, "CoopChestPlacementPostfix"));
            MethodInfo floorChestPlacer = AccessTools.Method(typeof(FloorChestPlacer), "ConfigureOnPlacement",
                new Type[] { typeof(RoomHandler) });
            if (floorChestPlacer != null)
                harmony.Patch(floorChestPlacer,
                    prefix: new HarmonyMethod(hooks, "FloorChestPlacerPrefix"),
                    postfix: new HarmonyMethod(hooks, "FloorChestPlacerPostfix"));
            harmony.Patch(AccessTools.Method(typeof(Chest), "ToggleCoopChests"),
                prefix: new HarmonyMethod(hooks, "CoopChestTogglePrefix"));
            foreach (string method in new string[] { "BecomeCoopChest", "UnbecomeCoopChest" })
                harmony.Patch(AccessTools.Method(typeof(Chest), method),
                    prefix: new HarmonyMethod(hooks, "CoopChestTransformPrefix"));
            harmony.Patch(AccessTools.Method(typeof(Chest), "GiveCoopPartnerBack"),
                prefix: new HarmonyMethod(hooks, "CoopChestGivePrefix"));
            harmony.Patch(NativeChestResurrection,
                transpiler: new HarmonyMethod(hooks, "ChestResurrectionTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(Chest), "SpawnBehavior_CR"),
                postfix: new HarmonyMethod(hooks, "ChestTerminalSpawnPostfix"));
            MethodInfo chestRoomEntered = AccessTools.Method(typeof(Chest), "RoomEntered",
                new Type[] { typeof(PlayerController) });
            if (chestRoomEntered != null)
                harmony.Patch(chestRoomEntered, prefix: new HarmonyMethod(hooks.GetMethod("ChestRoomEnteredPrefix")));
            MethodInfo chestTriggerCountdown = AccessTools.Method(typeof(Chest), "TriggerCountdownTimer");
            if (chestTriggerCountdown != null)
                harmony.Patch(chestTriggerCountdown, postfix: new HarmonyMethod(hooks.GetMethod("ChestTriggerCountdownPostfix")));
            MethodInfo chestCountdown = AccessTools.Method(typeof(Chest), "HandleExplosionCountdown",
                new Type[] { typeof(ChestFuseController) });
            if (chestCountdown != null)
                harmony.Patch(chestCountdown, postfix: new HarmonyMethod(hooks.GetMethod("ChestFuseCountdownPostfix")));
            MethodInfo chestForceKillFuse = AccessTools.Method(typeof(Chest), "ForceKillFuse", Type.EmptyTypes);
            if (chestForceKillFuse != null)
                harmony.Patch(chestForceKillFuse,
                    prefix: new HarmonyMethod(hooks.GetMethod("ChestForceKillFusePrefix")),
                    postfix: new HarmonyMethod(hooks.GetMethod("ChestForceKillFusePostfix")));
            if (ChestExplodeInSadnessMethod != null)
                harmony.Patch(ChestExplodeInSadnessMethod,
                    prefix: new HarmonyMethod(hooks.GetMethod("ChestExplodeInSadnessPrefix")),
                    postfix: new HarmonyMethod(hooks.GetMethod("ChestExplodeInSadnessPostfix")));
            // R87：TankTreader 石柱。原生 `OnPreRigidbodyCollision` 是唯一入口，且是**纯本地**
            // 状态机（Default/Damaged/Destroyed，Destroyed 时 `Exploder.Explode` 造成伤害）。
            // 主机 postfix 读 `m_state` 发布权威态；客户端 prefix 在远程 TankTreader 弹跳物命中时
            // 抑制本地原生转移（返回 false），由重放应用主机态 —— 绝不本地触发 Exploder。
            MethodInfo column = AccessTools.Method(typeof(BreakableColumn), "OnPreRigidbodyCollision",
                new Type[] { typeof(SpeculativeRigidbody), typeof(PixelCollider),
                    typeof(SpeculativeRigidbody), typeof(PixelCollider) });
            if (column != null)
                harmony.Patch(column,
                    prefix: new HarmonyMethod(hooks.GetMethod("BreakableColumnCollisionPrefix")),
                    postfix: new HarmonyMethod(hooks.GetMethod("BreakableColumnCollisionPostfix")));
            else LogBoth("Column hook target missing: BreakableColumn.OnPreRigidbodyCollision");
            // Mark only silencers whose source already has a host-side blank relay.
            // Kept after PitTrapBeginStateRescuePrefix so ReviewedReflection #13 ordinal stays unchanged.
            foreach (MethodInfo origin in new[] { AccessTools.Method(typeof(PlayerController), "ForceBlank"),
                AccessTools.Method(typeof(TableFlipItem), "InternalForceBlank"), AccessTools.Method(typeof(SilencerItem), "DoEffect"),
                AccessTools.Method(typeof(EtgMultiplayerPlugin), "ExecuteBlankEffect") })
                harmony.Patch(origin, transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ModuleBlankOriginIL"));
            harmony.Patch(AccessTools.Method(typeof(SilencerInstance), "OnDestroy"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ForgetModuleBlank"));
            harmony.Patch(AccessTools.Method(typeof(SilencerInstance), "DestroyBulletsInRange"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ModuleBlankRangeIL"));
            LogBoth("Environment hooks applied: breakables, tables and chests are host-authoritative.");
        }

        // 0x85 only flows host -> client (request transactions). Use the existing
        // 40-byte 0x7D return path with kind zero and a reserved status: C399
        // hosts ignore it before transaction admission. Never infer ACKs from order.
        private const byte EnvironmentAppliedReceipt = 254;

        private const float TrapIndexRefreshSeconds = 0.5f;
        private static Dungeon trapIndexDungeon;
        private static FloorScenes trapIndexScenes;
        private static float trapIndexRefreshAt;
        private static readonly List<GameObject> trapIndexRoots = new List<GameObject>();
        private static readonly List<BraveBehaviour> trapIndexScratch = new List<BraveBehaviour>();
        private static readonly FloorTrapTargets<HangingObjectController> cachedHangingTraps =
            new FloorTrapTargets<HangingObjectController>(false);
        private static readonly FloorTrapTargets<BasicTrapController> cachedBasicTraps =
            new FloorTrapTargets<BasicTrapController>(false);
        private static readonly FloorTrapTargets<ForgeCrushDoorController> cachedCrushDoors =
            new FloorTrapTargets<ForgeCrushDoorController>(true);
        private static readonly FloorTrapTargets<MineCartSwitch> cachedMineCartSwitches =
            new FloorTrapTargets<MineCartSwitch>(true, true);
        private static readonly FloorTrapTargets<ForgeFlamePipeController> cachedFlamePipes =
            new FloorTrapTargets<ForgeFlamePipeController>(true);
        private static readonly FloorTrapTargets<BrazierController> cachedBraziers =
            new FloorTrapTargets<BrazierController>(true);
        private static readonly FloorTrapTargets<AlarmMushroom> cachedAlarmMushrooms =
            new FloorTrapTargets<AlarmMushroom>(true, true);

        private void SettleChestKey(uint txn, byte status)
        {
            ChestKeyEscrow escrow;
            if (!environmentState.chestKeyEscrows.TryGetValue(txn, out escrow)) return;
            environmentState.chestKeyEscrows.Remove(txn);
            if (!environmentState.settledChestKeyTxnTombstones.Add(txn)) return;
            if (status != EnvironmentAckApplied) escrow.Refund();
            else if (!escrow.ratKey) GameStatsManager.Instance.RegisterStatChange(TrackedStats.CHESTS_UNLOCKED_WITH_KEY_BULLETS, 1f);
        }

        private void CancelUnsentChestKeys(float now)
        {
            if (environmentState.chestKeyEscrows.Count == 0) return;
            bool connected = ChestRequestConnectionReady;
            for (int index = environmentState.pendingEnvironmentSends.Count - 1; index >= 0; index--)
            {
                byte[] packet = environmentState.pendingEnvironmentSends[index];
                if (packet[25] != EnvironmentChest) continue;
                uint txn = BitConverter.ToUInt32(packet, 12);
                ChestKeyEscrow escrow;
                if (!environmentState.chestKeyEscrows.TryGetValue(txn, out escrow)
                    || (connected && now < escrow.queuedAt + EnvironmentRequestTotalTimeout)) continue;
                environmentState.pendingEnvironmentSends.RemoveAt(index);
                SettleChestKey(txn, EnvironmentAckUnknown);
            }
            if (environmentState.chestKeyEscrows.Count == 0) return;
            environmentState.chestKeyEscrowCleanupScratch.Clear();
            foreach (KeyValuePair<uint, ChestKeyEscrow> pair in environmentState.chestKeyEscrows)
            {
                if (!environmentState.pendingEnvironmentRequests.ContainsKey(pair.Key)
                    && ((!connected && now >= pair.Value.queuedAt + 0.5f)
                        || now >= pair.Value.queuedAt + 5.5f))
                {
                    environmentState.chestKeyEscrowCleanupScratch.Add(pair.Key);
                }
            }
            for (int i = 0; i < environmentState.chestKeyEscrowCleanupScratch.Count; i++)
            {
                uint orphanTxn = environmentState.chestKeyEscrowCleanupScratch[i];
                environmentState.pendingEnvironmentRequests.Remove(orphanTxn);
                SettleChestKey(orphanTxn, EnvironmentAckUnknown);
            }
            environmentState.chestKeyEscrowCleanupScratch.Clear();
        }

        private void RefundChestKeyEscrows()
        {
            foreach (ChestKeyEscrow escrow in environmentState.chestKeyEscrows.Values) escrow.Refund();
            environmentState.chestKeyEscrows.Clear();
        }

        private const float UnknownBreakableCooldownSeconds = 2.0f;

        // Pure decision seam for the retry loop, so the "a retry never extends
        // the deadline" rule is testable without waiting on the wall clock.
        //   0 = keep waiting, 1 = resend now, 2 = give up (failure).
        private const int EnvironmentRequestWait = 0;
        private const int EnvironmentRequestResend = 1;
        private const int EnvironmentRequestExpire = 2;

        // Client -> host: "my player pushed this flipped table here".  The
        // packet reuses the table-flip format with [6]=1 marking a push
        // report, so no protocol version change is needed.
        private const float TablePushDistanceSq = 0.04f;

        // The old postfix picked the table nearest the player within 3
        // units - usually one the floor already shipped.  Clients then
        // spawned a duplicate next to it whenever their native copy had
        // drifted out of the 1.5-unit match radius (the stray silver
        // tables).  Publish only tables DoEffect actually created, by
        // diffing the table set before and after the native call.
        private static readonly System.Collections.Generic.HashSet<FlippableCover> tablesBeforeFoldingEffect =
            new System.Collections.Generic.HashSet<FlippableCover>();

        private bool EnvironmentSceneReady()
        {
            return !generationAssemblyOpen && currentFloorDescriptor != null
                && !IsHostOrClientLoading() && NativeFloorReady(currentFloorDescriptor);
        }

        private void TickEnvironment(float dt)
        {
            TickNpcBlockner();
            TickNpcTutorial();
            if (!sessionStarted || !EnvironmentSceneReady())
            {
                if (environmentState.chestKeyEscrows.Count != 0) CancelUnsentChestKeys(Time.unscaledTime);
                return;
            }
            environmentState.replayQueue.BeginEnvironmentTick();
            TickRatMaze(dt);
            TickRatBossRooms(dt);
            TickRatTrapdoors(dt);
            TickSellPresentation();
            TickRatTheft();
            TickCursePotStates();
            TickPressureDoorTerminals(dt);
            TickFireplaces(dt);
            TickKickables(dt);
            TickCrestDoorStates(dt);
            TickCompatChestReconnect(dt);
            // Pushing a flipped table must feel continuous, so its report runs
            // on its own fast cadence instead of the 0.75s environment tick.
            if (IsClient) TickClientTablePush(dt);
            else TickHostTablePush(dt);
            DrainEnvironmentReplays(EnvironmentReplayDrainPerFrame);
            TickHostEnvironmentRequests();
            if (!IsClient)
            {
                TickHostSponges();
                TickEnvironmentConvergence();
            }
            environmentState.environmentSnapshotTimer -= dt;
            if (environmentState.environmentSnapshotTimer <= 0f && environmentState.environmentMaintenanceStage < 0) environmentState.environmentMaintenanceStage = 0;
            switch (environmentState.environmentMaintenanceStage)
            {
                case 0: TickTorches(); break;
                case 1: TickDemonFaceWater(); break;
                case 2: WarmEnvironmentKindsForIdsDump(); break;
                case 3: LogPathingTrapVis(); break;
                case 4: if (IsClient) TickClientDragunBridge(); break;
            }
            if (environmentState.environmentMaintenanceStage >= 0)
                environmentState.environmentMaintenanceStage = environmentState.environmentMaintenanceStage == 4 ? -1 : environmentState.environmentMaintenanceStage + 1;
            if (environmentState.environmentSnapshotTimer > 0f) return;
            environmentState.environmentSnapshotTimer = 0.75f;
            if (IsClient)
            {
                if (!ClientRecoveryEnvironmentHeld()) RepairTerminalChests();
                foreach (EnvironmentState state in environmentState.environmentStates.Values)
                    if (state.kind == EnvironmentSellPit && !state.terminalTrigger) ApplySellPitState(state);
                // Bounded per tick: a room's whole snapshot arrives at once and
                // replaying all of it in one frame is what produced the 127ms
                // client frame.  Leftovers stay pending for the next tick.
                DrainPendingEnvironmentObjects(EnvironmentStatesPerTick / 2);
                DrainPendingTableFlips(EnvironmentStatesPerTick / 2);
                TickEnvironmentRequests();
                return;
            }
            // Flipped tables stay pushable (native CanBePushed physics).
            // A player pushing one moves it only locally: republish the new
            // authoritative pose with a bumped revision until convergence.
            RefreshPushScratch();
            int hostProcessed = Math.Min(EnvironmentStatesPerTick, environmentState.tablePushScratch.Count);
            while (hostProcessed-- > 0)
            {
                if (environmentState.environmentPushCursor >= environmentState.tablePushScratch.Count) environmentState.environmentPushCursor = 0;
                KeyValuePair<int, Vector2> flip = environmentState.tablePushScratch[environmentState.environmentPushCursor++];
                FlippableCover pushed = FindTable(flip.Key, flip.Value, EnvironmentSourceDrain);
                if (pushed == null || !pushed.IsFlipped) continue;
                Vector2 now = TableWorldPosition(pushed);
                if (((Vector2)now - flip.Value).sqrMagnitude > 0.03f)
                {
                    environmentState.tableFlipPositions[flip.Key] = now;
                    tableReplay.InvalidatePushSnapshot();
                    environmentState.flipDue.Wake();
                    uint bumped = environmentState.tableRevisions[flip.Key] + 1u;
                    if (bumped == 0) bumped = 1;
                    environmentState.tableRevisions[flip.Key] = bumped;
                    environmentState.tablePushAuthors[flip.Key] = 0;
                    environmentState.tableFlipSentAt[flip.Key] = -99f;  // resend immediately
                    LogBoth("Pushed table id=" + flip.Key + " moved to " + now.ToString("0.0"));
                }
            }
            RepublishCustomChestVisuals();
        }

        private void TickEnvironmentConvergence()
        {
            int peerCount = RefreshTerminalPeers();
            if (environmentState.scannedAudience != environmentState.terminalAudience || environmentState.scannedPeerCount != peerCount)
            {
                environmentState.scannedAudience = environmentState.terminalAudience;
                environmentState.scannedPeerCount = peerCount;
                environmentState.environmentStates.Replay();
                environmentState.flipDue.Wake();
            }
            // Keys are append-only until reset. Always fetch the live pose below.
            if (environmentState.environmentFlipBroadcastScratch.Count != environmentState.tableFlipPositions.Count)
            {
                environmentState.environmentFlipBroadcastScratch.Clear();
                foreach (KeyValuePair<int, Vector2> flip in environmentState.tableFlipPositions) environmentState.environmentFlipBroadcastScratch.Add(flip);
            }
            int flipSweepGen = environmentState.environmentSweepResetGen;
            int flipBudget = environmentState.flipDue.Budget(environmentState.environmentFlipBroadcastScratch.Count, 2, Time.unscaledTime);
            while (flipBudget-- > 0 && flipSweepGen == environmentState.environmentSweepResetGen && environmentState.environmentFlipBroadcastScratch.Count > 0)
            {
                if (environmentState.environmentFlipBroadcastCursor >= environmentState.environmentFlipBroadcastScratch.Count) environmentState.environmentFlipBroadcastCursor = 0;
                KeyValuePair<int, Vector2> flip = environmentState.environmentFlipBroadcastScratch[environmentState.environmentFlipBroadcastCursor++];
                uint revision;
                byte direction;
                if (!environmentState.tableRevisions.TryGetValue(flip.Key, out revision)
                    || !environmentState.tableDirections.TryGetValue(flip.Key, out direction)) continue;
                uint sentRevision;
                if (!environmentState.environmentFlipConvergenceRevision.TryGetValue(flip.Key, out sentRevision) || sentRevision != revision)
                {
                    environmentState.environmentFlipConvergenceRevision[flip.Key] = revision;
                    environmentState.environmentFlipConvergenceUntil[flip.Key] = Time.unscaledTime + 3f;
                }
                float sent;
                float interval = Time.unscaledTime < environmentState.environmentFlipConvergenceUntil[flip.Key] ? 0.75f : 5f;
                if (!environmentState.tableFlipSentAt.TryGetValue(flip.Key, out sent)) continue;
                if (Time.unscaledTime - sent <= interval)
                {
                    environmentState.flipDue.Schedule(sent + interval);
                    continue;
                }
                environmentState.flipDue.Schedule(Time.unscaledTime + interval);
                Vector2 position;
                if (!environmentState.tableFlipPositions.TryGetValue(flip.Key, out position)) continue;
                environmentState.tableFlipSentAt[flip.Key] = Time.unscaledTime;
                byte[] packet = new byte[TableFlipPacketSize];
                ProjectileWire.WriteUInt32(packet, 0, Magic);
                packet[4] = MsgTableFlip;
                packet[7] = ProtocolRevision;
                ProjectileWire.WriteUInt32(packet, 8, unchecked((uint)flip.Key));
                ProjectileWire.WriteUInt32(packet, 12, revision);
                ProjectileWire.WriteSingle(packet, 16, position.x);
                ProjectileWire.WriteSingle(packet, 20, position.y);
                packet[24] = direction;
                packet[25] = 1;
                byte pushingSlot;
                if (environmentState.tablePushAuthors.TryGetValue(flip.Key, out pushingSlot)) packet[26] = pushingSlot;
                WriteTableFlipOrigin(packet, flip.Key);
                BroadcastWorldPacket(packet);
            }
            // Terminal states are lossy-UDP critical, exactly like flips: a
            // single lost datagram would otherwise leave a pot unbroken or a
            // chest closed on one client forever, so republish until every
            // client has converged (receivers dedupe by revision).
            EnvironmentDue due = environmentState.environmentStates.due;
            int stateSweepGen = environmentState.environmentSweepResetGen;
            int stateBudget = due.Budget(environmentState.environmentStates.pending.Count, EnvironmentStatesPerTick - 2, Time.unscaledTime);
            while (stateBudget-- > 0 && stateSweepGen == environmentState.environmentSweepResetGen && environmentState.environmentStates.pending.Count > 0)
            {
                EnvironmentState state = environmentState.environmentStates.Take();
                if (state.ledger != environmentState.environmentStates) continue;
                bool terminal = IsReceiptTerminal(state);
                if (terminal && environmentState.AllTerminalPeersApplied(state)) continue;
                environmentState.environmentStates.Retain(state);
                if (state.kind == EnvironmentMinor && state.destroyed && HasCapturedKickableBreak(state.id))
                {
                    due.Schedule(0f);
                    continue;
                }
                if (state.convergenceRevision != state.revision)
                {
                    state.convergenceRevision = state.revision;
                    state.convergenceUntil = Time.unscaledTime + 3f;
                }
                if (state.lastStatus == EnvironmentChestFuseLit && (state.fuseChest == null || state.fuseChest.IsBroken || state.fuseChest.IsOpen))
                {
                    if (state.fuseChest != null && state.fuseChest.IsBroken) { state.destroyed = true; state.lastStatus = EnvironmentBroken; }
                    else state.lastStatus = EnvironmentOpened;
                    continue;
                }
                bool activeFuseRepublish = state.lastStatus == EnvironmentChestFuseLit
                    || (state.lastStatus == EnvironmentChestFuseKilled && Time.unscaledTime < state.fuseKillRepublishUntil);
                float interval = activeFuseRepublish || Time.unscaledTime < state.convergenceUntil ? 0.75f : 5f;
                if ((state.bossRewardChest != null || state.destroyed || state.lastStatus == EnvironmentOpened
                        || (state.kind == EnvironmentTableSpawn && state.lastStatus == EnvironmentSpawned)
                        || state.lastStatus == EnvironmentChestCarried
                        || state.lastStatus == EnvironmentTruthChestUnsealed
                        || activeFuseRepublish
                        || (state.terminalTrigger && state.lastStatus == EnvironmentTriggered)
                        || (state.kind == EnvironmentTrap && state.lastStatus == EnvironmentTriggered && state.switchDirection != 0))
                    && ((terminal && state.publishedAudience != environmentState.terminalAudience)
                        || Time.unscaledTime - state.lastPublished > interval))
                    PublishEnvironmentState(state, state.lastStatus, state.switchDirection);
                // A lit fuse also depends on mutable Unity state, so poll it.
                due.Schedule(state.lastStatus == EnvironmentChestFuseLit ? 0f : state.lastPublished + interval);
            }
        }

        partial void ResetEnvironmentIdentityStorm();

        private void ClearEnvironmentState()
        {
            ClearBossLightHelpers();
            ClearCustomChestVisuals();
            ClearCompatChestReconnectState();
            ClearRatMaze();
            ClearRatBossRooms();
            ClearRatTrapdoors();
            ClearBigShotgun();
            ClearNpcBlockner();
            ClearNpcTutorial();
            ClearSellPresentation();
            ClearRatTheftState();
            mirrorShatterCore.Reset();
            cursePotStates.Clear();
            cursePotReportLedgers.Clear();
            torchStates.Clear();
            ClearChestCarrySources();
            ClearDoorLockState();
            ClearPressureDoorTerminals();
            ClearFireplaces();
            ClearKickables();
            ClearDecoyEntities();
            ClearCrestDoorStates();
            environmentState.tablePushScratch.Clear();
            tableReplay.ResetPushClocks();
            environmentState.tableRevisions.Clear();
            environmentState.tableDirections.Clear();
            environmentState.tableFlipPositions.Clear();
            environmentState.tablePushAuthors.Clear();
            tableFlipOrigins.Clear();
            tableEffectSources.ClearEnvironment();
            environmentState.tablePendingPushRevisions.Clear();
            environmentState.tableFlipSentAt.Clear();
            ClearColumnState();
            RefundChestKeyEscrows();
            environmentState.pendingEnvironmentRequests.Clear();
            environmentState.clientKnownUnknownBreakables.Clear();
            ResetEnvironmentIdentityStorm();
            // Review P1-02: the deferred host queue and the queued client
            // replays are part of the world generation too; a request admitted
            // before a floor change must not be applied to the next floor.
            environmentState.pendingHostEnvironmentRequests.Clear();
            environmentState.replayQueue.ClearHostQueue();
            // P2-1 (H1): the per-connection dedup ledger must share the queue's lifecycle.
            // Clearing the pending queue but not the ledger left every txn already Admitted
            // on the old floor "known" forever, so a fresh request that reused the txn number
            // after a floor change was answered `Applied` without the host ever executing the
            // break ("fresh ACK for a break the host never made").  Peers survive floor
            // changes, so their ledgers have to be cleared here.
            foreach (KeyValuePair<PeerHandle, Peer> kv in peers)
                if (kv.Value != null && kv.Value.environmentLedger != null) kv.Value.environmentLedger.Clear();
            // P2-2 (H2): the client transaction counter is the other half of the same
            // lifecycle - it must not keep counting across a floor boundary that resets the
            // ledger, or the ledger and the counter stay permanently out of step.
            ResetEnvironmentRequestCursor();
            // P2-3 (M12): a client's queued sends belong to the floor that produced them;
            // replaying them onto the next floor would break terrain the host rebuilt.
            environmentState.pendingEnvironmentSends.Clear();
            environmentState.environmentRequestCounterResets++;
            environmentState.pendingEnvironmentReplays.Clear();
            environmentState.pendingEnvironmentReplayAt.Clear();
            environmentState.pendingEnvironmentReplayEpoch.Clear();
            environmentState.pendingEnvironmentReplayFloor.Clear();
            environmentState.pendingEnvironmentReplayDeferredAt.Clear();
            environmentState.pendingEnvironmentReplayAttempts.Clear();
            environmentState.pendingEnvironmentReplayFirstAt.Clear();
            environmentState.pendingTableFlipAttempts.Clear();
            environmentState.pendingTableFlipFirstAt.Clear();
            environmentState.pendingTableFlipRetryAt.Clear();
            environmentState.pendingEnvironmentScratch.Clear();
            environmentState.pendingTableFlipScratch.Clear();
            tableReplay.ResetReplayCursors();
            environmentState.flipDue.Wake();
            environmentState.scannedAudience = 0;
            environmentState.scannedPeerCount = 0;
            tableReplay.FinishFloorClear();
            environmentState.environmentSweepResetGen++;
            environmentState.environmentFlipBroadcastScratch.Clear();
            environmentState.environmentFlipConvergenceUntil.Clear();
            environmentState.environmentFlipConvergenceRevision.Clear();
            environmentState.environmentFlipBroadcastCursor = environmentState.environmentPushCursor = 0;
            environmentState.warmup.ResetForFloor(environmentState.environmentIdsDumpScratch);
            environmentState.environmentIndex.Clear();
            environmentState.environmentTableIdByInstance.Clear();
            if (bossRevival != null) RestoreCoopPlayer(bossRevivingPlayer.healthHaver.IsDead);
            if (chestRevival != null) RestoreCoopPlayer(chestRevivingPlayer.healthHaver.IsDead);
            if (cookieRevival != null) RestoreCoopPlayer(cookieRevivingPlayer != null && cookieRevivingPlayer.healthHaver.IsDead);
            if (chestRevivalContext.ChangeMode(false))
            {
                NativeCoopChestMode.SetValue(null, false);
            }
            foreach (KeyValuePair<Chest, CoopChestTransform> entry in coopChestTransforms)
            {
                CoopChestTransform transform = entry.Value;
                if (transform.routine != null)
                {
                    if (transform.owner != null) transform.owner.StopCoroutine(transform.routine);
                    ((IDisposable)transform.routine).Dispose();
                }
                if (entry.Key != null && transform.owner != null
                    && entry.Key.overrideOpenAnimName == "coop_chest_open")
                    transform.owner.StartCoroutine((System.Collections.IEnumerator)NativeChestTransform.Invoke(entry.Key, new object[] { true }));
            }
            coopChestTransforms.Clear();
            // 冻结 id 属于"这一层那些对象"：换层后实例全换，冻结表必须跟着换（否则新对象会继承旧 id）。
            environmentState.environmentFrozenIdByInstance.Clear();
            environmentState.chestTerminalViews.Clear();
            environmentState.chestFrozenIdByInstance.Clear();
            environmentState.chestIdAliases.Clear();
            environmentState.pendingUnlockedChestOpens.Clear();
            environmentState.hostOpeningChestInstances.Clear();
            remoteChestAcquisitions.Clear();
            appliedChestAcquisitions.Clear();
            environmentState.settledChestKeyTxnTombstones.Clear();
            environmentState.completedMimicChestSources.Clear();
            environmentState.completedMimicPedestalSources.Clear();
            environmentState.environmentMissLoggedIds.Clear();
            environmentState.environmentIndexMissingUntil.Clear();
            environmentState.minorList.Clear();
            environmentState.majorList.Clear();
            environmentState.breakableList.Clear();
            environmentState.tableList.Clear();
            environmentState.environmentSceneObjects.Clear();
            for (int i = 0; i < environmentState.environmentKindWarm.Length; i++)
            {
                environmentState.environmentKindWarm[i] = false;
                environmentState.environmentKindNextRebuildAt[i] = 0f;
            }
            environmentState.ClearTerminalAudience();
            environmentState.environmentStates.Clear();
            environmentState.pendingEnvironmentStates.Clear();
            ClearTrapLookupCaches();
            ExtraTrapLookupCache.Clear();
            environmentState.pendingTableFlips.Clear();
            environmentState.replayQueue.ClearFloorReplay();
            environmentState.flamePipeRequestAt.Clear();
            environmentState.alarmMushroomRequestAt.Clear();
            environmentState.hostBabyDragunEatenPublished.Clear();
            environmentState.hostBabyDragunFeeder.Clear();
            environmentState.invisibleBridgeGeneration.Clear();
            environmentState.invisibleBridgeRequestAt.Clear();
            environmentState.environmentSnapshotTimer = 0f;
            environmentState.environmentMaintenanceStage = -1;
        }
    }
}
