using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    // ============================================================================================
    // P5-7/P5-8/P5-9 神龛：**主机权威的事务框架**（插件侧）。
    //
    // 一句话：神龛"被谁用掉"是**四端共享的一个决定**，收给主机一次提交；而"收益落在谁身上"是
    // **交互者一个人的事**，永远在交互者自己的进程里用原生路径执行。
    //
    // --------------------------------------------------------------------------------------------
    // 1) 为什么收益侧**不需要**主机权威（设计包 §4.3 要求写进代码的理由）
    //    `ShrineBenefit.ApplyBenefit(interactor)` 的 12 个 case（`decompiled/ShrineBenefit.cs:51-185`）里
    //    有 11 个只碰 `interactor` 自己的对象：
    //      MONEY(:51) `interactor.carriedConsumables` · HEALTH(:54) `interactor.healthHaver` ·
    //      ARMOR(:64) · BLANK(:67) `interactor.Blanks` · KEY(:70) · AMMO_PERCENTAGE(:73) `interactor.inventory` ·
    //      STATS(:112) `interactor.ownerlessStatModifiers` + `stats.RecalculateStats` ·
    //      CLEANSE_CURSE(:125) 同上 · SPECIFIC_ITEM(:156) 给这名玩家 · COMPANION(:159) 给这名玩家 ·
    //      BLOODTHIRST(:181) 给这名玩家的物体。
    //    代价侧同理：`ShrineCost.ApplyCost`（`decompiled/ShrineCost.cs:96-153`）扣的是交互者的钱/血/护甲/
    //    空响弹/钥匙/当前枪/passive —— 全是**个人资源**。
    //    关键事实：**主机对一名远端玩家没有 `PlayerController`**（它那边只有 ghost 视图，
    //    `GameManager.AllPlayers` 只有本进程那一名真玩家）⇒ "把收益搬到主机执行"在本拓扑下不是
    //    "更权威"，而是"根本执行不了"。所以主机只裁决"还算不算数"，收益由交互者本地原生执行。
    //    推论：同一座神龛的加权抽签（`AdvancedShrineController.GetRandomCost/GetRandomBenefit`，`:139-166`）
    //    在系统里**只被抽一次**（在交互者进程里），其余端从不掷点 ⇒ 设计包 §4.5 断言 8 要的
    //    "四端读到同一对 (cost, benefit)"由"只有一个掷点"保证，而不是靠"主机掷点 + 跨端搬运数值"
    //    （后者要把卷出来的 cost/benefit 与 `DoShrineEffect` 体内**再掷一次**的数量 `:241-269` 一起搬，
    //    等于复制原生表 —— 正是清单 §0.1 明文禁止的）。
    //
    // 2) 为什么 `SPAWN_CHEST` / Blank 出箱 / 挑战神龛是**例外**
    //    `SPAWN_CHEST`（`ShrineBenefit.cs:135-153`）生成**世界物件**，位置来自
    //    `interactor.CurrentRoom.GetBestRewardLocation(...)`，而该函数的默认锚点是
    //    `BraveUtility.ScreenCenterWorldPoint()`（`decompiled/Dungeonator/RoomHandler.cs:1538-1540`），
    //    且 `CellValidator` 要避开**本端**玩家的占位 ⇒ 同一个调用四端得到**不同格子**。
    //    Blank 神龛的 `OnBlank`（`AdvancedShrineController.cs:556-568`）更狠：概率状态是本实例字段、
    //    位置用 `GetRandomAvailableCell` ⇒ 四端各自掷点、各自 −45%。Challenge 神龛的第一波
    //    （`ChallengeShrineController.cs:77-95`）生成的是**世界敌人**，只能由主机生成。
    //    ⇒ 这三处由主机**单点决定**，再经 0x96 relay 把"种类 + 格子"广播，四端各自用原生入口重放。
    //    位置一律以 **`IntVector2` 格子**上线（三个原生入口都是格子参数：`RewardManager.cs:944/967/1007`）。
    //
    // 3) 链路（每个环节的原生入口都标出来，便于逐点核对）
    //    客户端：原生 `Interact` 照旧（`m_useCount++` + `DeregisterInteractable` + 对话；`ShrineController.cs:195-203`、
    //      `AdvancedShrineController.cs:541-556`）
    //      → 玩家接受后原生 `DoShrineEffect` 被**前缀拦下**（收益不能先跑：主机说"已用过"时收不回来）
    //      → 上行 0x96（phase 1，带本端 `CheckCosts` 的门禁结论）
    //      → 得到 `Granted` 后，tick 里**放行一次**原生 `DoShrineEffect`（`replayingShrine`），收益单点落地；
    //        若收益要生成世界物件，原生 `RewardManager.SpawnXxx` 被**捕获并拦下**（`capturingShrineOutcome`），
    //        随后 phase 2 上行，等主机的 relay 到了四端各自生成同一个箱子。
    //      → `Rejected`：回退（`m_useCount--` + `RegisterInteractable`/`ResetForReuse`），神龛保持可用（断言 7）。
    //    主机：`HandleShrineUsePacket` 只做形状/槽位校验并入队（不在收包泵里跑原生，照
    //      `TickHostEnvironmentRequests` 的纪律）；`TickHostShrineUses` 每帧 ≤2 笔裁决：
    //      重算 id 找实例（`ShrineIdOf` 纯函数）、远端玩家观测位置的距离门禁、本层是否已被用掉、
    //      本端 `CheckCosts` 的结论、幂等台账 ⇒ 登记消耗 + 回 0x97（点名得主槽位）+ 广播 0x97。
    //    其余端：收到 0x97 后把**本端那一份实例**标记"用掉"（`CanBeReused=false` + 摘小地图图标，
    //      这就是"按原生入口重放用掉"），并镜像 Beholster 的上交位。
    //    Blank 神龛：客户端拦下本地掷点、请求主机掷点（`hostRoll`）；主机让原生体照旧跑（它的 `m_curChance`
    //      就是权威概率状态），但把出箱拦下来捕获格子 → relay → 四端重放。对话路径与它无关
    //      （`Interact` 里 `IsBlankShrine` 只显示"已用"文案，`:541-546`）。
    //    Challenge 神龛：主机执行原生 `DoShrineEffect`（第一波由主机生成，敌人走既有复制通道），
    //      其余端只被标记"用掉"。后续波次仍由各端房间事件推进（既有的房间事件/敌人生成面，见 `N-10`），
    //      本项不新造。
    //    Alt Gun 神龛（foyer）：纯个人元进度（`FoyerAlternateGunShrineController.cs:26-38`：
    //      只改 `UsingAlternateStartingGuns` + `ReinitializeGuns`）⇒ 规则表 `hostAuthority=false`，**不挂钩子**。
    //
    // 4) 可靠性：客户端对 0x96 一直重发（0.35s / 5s 上限，与环境事务同一组常量）直到看见 (shrineId, txn)
    //    的 0x97；主机的幂等台账使重发**只登记一次**（断言 4），且对重复请求重发同一个裁决 ⇒ 丢包自愈。
    //    已消耗状态另有 3 秒兜底重播（一层的神龛是个位数）。读数见 `DescribeShrines()`。
    // ============================================================================================
    public partial class EtgMultiplayerPlugin
    {
        // The tail is the sole host-side owner of this transaction coordinator.
        private const int PendingLocalShrineCapacity = 64;
        private const float ShrinePoseMaxAge = 1.5f;
        private const int ShrineDeliverySendsPerTick = 4;
        private const int ShrineDeliveryScanBudget = 128;
        private static readonly FieldInfo AdvancedTotalUseCountField =
            AccessTools.Field(typeof(AdvancedShrineController), "m_totalUseCount");
        private static readonly FieldInfo ChallengeParentRoomField =
            AccessTools.Field(typeof(ChallengeShrineController), "m_parentRoom");

        internal sealed class ShrineTransactionsTailState
        {
            internal readonly global::EtgMultiplayer.ShrineTransactionCoordinator Coordinator = new global::EtgMultiplayer.ShrineTransactionCoordinator();
            internal ShrineConversationStep shrineConversationStep;
            internal bool shrineDeliveryActive;
            internal int shrineReplayRefillCursor, shrineDeliveryCursor;
            internal readonly Dictionary<int, ShrineAcceptedState> appliedSpentShrineStates = new Dictionary<int, ShrineAcceptedState>();
            internal readonly List<ShrineAcceptedState> retainedShrineReplayStates = new List<ShrineAcceptedState>();
        }

        private readonly ShrineTransactionsTailState shrineTransactionsTail = new ShrineTransactionsTailState();

        internal sealed class ShrineLease
        {
            public object lifetime;
            public bool client, started, enabled, hosting, transportReady, recoveryBlocked;
            public int floor, localSlot, ownerSlot;
            public uint epoch, localBinding, ownerBinding, ownerGeneration, hostGeneration, hostBinding;
            public uint hostTransportBinding, hostIdentityGeneration, ownerIdentityGeneration;
            public Guid wire, localParticipant, ownerParticipant, hostParticipant, hostTransportParticipant;
            public Peer owner, ownerIdentity, hostPeer, hostIdentity;
            public PlayerController localPlayer;
            public PeerHandle host, ownerHandle, ownerIdentityHandle;
            public UnityEngine.Object dungeon;
            public CheckpointNativeContext checkpoint;
        }

        internal sealed class ShrineAcceptedState
        {
            public ShrineTransactionKey key;
            public ShrineLease lease;
            public byte flags;
            public ShrineVerdict verdict;
            public bool donationEvent;
            public uint donationRevision;
            public Component shrine;
            public bool targetBound, stateAttempted, stateDone, stateFailed;
            public bool stateFeedbackAttempted;
            public bool ammoAcceptAttempted;
            public bool reusableShrineAcceptAttempted;
            public bool reusableCostIncremented;
            public bool standardShrineAcceptAttempted;
            public ShrineReplayEntry stateReplay, outcomeReplay;
        }

        internal sealed class ShrineDeliveryTarget
        {
            public Peer peer, identity;
            public PeerHandle handle, identityHandle;
            public int slot;
            public uint binding, generation, identityGeneration;
            public Guid participant;
            public bool stateSent, retired;
            public float due, lastAttempt;
        }

        internal sealed class ShrineDelivery
        {
            public ShrineTransactionKey key;
            public ShrineLease lease;
            public byte[] state, outcome;
            public List<ShrineDeliveryTarget> targets;
            public int cursor;
            public bool repeat;
        }

        internal sealed class ShrineAuthorityTransaction
        {
            public ShrineUseRequest request;
            public ShrineLease lease;
            public Component shrine;
            public PlayerController player;
            public bool nativeAttempted, nativeSucceeded, failed;
            public ShrineOutcome outcome;
            public IntVector2 cell;
        }

        internal sealed class ShrineNativeInvocation
        {
            public EtgMultiplayerPlugin plugin;
            public ShrineLease lease;
            public Component shrine;
            public PlayerController player;
            public ShrineAuthorityTransaction transaction;
            public bool allowEntry, finished, failed, costRejected;
            public int usesAtEntry;
            public byte donationMask;
        }

        internal sealed class ShrineConversationStep
        {
            public Component shrine;
            public ShrineLease lease;
            public bool suppressed, reusable, releaseExtra;
            public int uses, total;
            public PendingShrineInteraction pending;
        }

        private sealed class ShrineConversationIterator : IEnumerator, IDisposable
        {
            private readonly EtgMultiplayerPlugin plugin;
            private readonly Component shrine;
            private readonly IEnumerator original;
            public ShrineConversationIterator(EtgMultiplayerPlugin plugin, Component shrine, IEnumerator original)
            {
                this.plugin = plugin; this.shrine = shrine; this.original = original;
            }
            public object Current { get { return original.Current; } }
            public bool MoveNext()
            {
                ShrineConversationStep previous = plugin.shrineTransactionsTail.shrineConversationStep;
                ShrineConversationStep step = new ShrineConversationStep { shrine = shrine,
                    lease = plugin.CaptureShrineLease(null) };
                plugin.shrineTransactionsTail.shrineConversationStep = step;
                try { return original.MoveNext(); }
                finally
                {
                    plugin.shrineTransactionsTail.shrineConversationStep = previous;
                    plugin.FinishShrineConversationStep(step);
                }
            }
            public void Reset() { original.Reset(); }
            public void Dispose()
            {
                IDisposable disposable = original as IDisposable;
                if (disposable != null) disposable.Dispose();
            }
        }

        private ShrineLease shrineContext { get { return shrineTransactionsTail.Coordinator.shrineContext; } set { shrineTransactionsTail.Coordinator.shrineContext = value; } }
        private ShrineNativeInvocation shrineNativeInvocation { get { return shrineTransactionsTail.Coordinator.shrineNativeInvocation; } }
        private bool shrineTickActive { get { return shrineTransactionsTail.Coordinator.shrineTickActive; } set { shrineTransactionsTail.Coordinator.shrineTickActive = value; } }
        private bool shrineHostTickActive { get { return shrineTransactionsTail.Coordinator.shrineHostTickActive; } set { shrineTransactionsTail.Coordinator.shrineHostTickActive = value; } }
        private bool shrineDeferredActive { get { return shrineTransactionsTail.Coordinator.shrineDeferredActive; } set { shrineTransactionsTail.Coordinator.shrineDeferredActive = value; } }
        private bool shrineReplayActive { get { return shrineTransactionsTail.Coordinator.shrineReplayActive; } set { shrineTransactionsTail.Coordinator.shrineReplayActive = value; } }
        private System.Collections.Generic.Dictionary<ShrineTransactionKey, ShrineAcceptedState> acceptedShrineStates { get { return shrineTransactionsTail.Coordinator.acceptedShrineStates; } }
        private System.Collections.Generic.Dictionary<int, ShrineAcceptedState> repeatedShrineStates { get { return shrineTransactionsTail.Coordinator.repeatedShrineStates; } }
        private System.Collections.Generic.Dictionary<ShrineTransactionKey, ShrineDelivery> shrineDeliveries { get { return shrineTransactionsTail.Coordinator.shrineDeliveries; } }
        private System.Collections.Generic.Dictionary<uint, PendingShrineInteraction> retiredShrineSettlements { get { return shrineTransactionsTail.Coordinator.retiredShrineSettlements; } }

        private ShrineLease CaptureShrineLease(Peer owner) { return shrineTransactionsTail.Coordinator.CaptureShrineLease(new ShrineTransactionPort(this), owner); }
        private bool ShrineNativeContextCurrent(ShrineLease lease) { return shrineTransactionsTail.Coordinator.ShrineNativeContextCurrent(new ShrineTransactionPort(this), lease); }
        private bool ShrineLeaseCurrent(ShrineLease lease) { return shrineTransactionsTail.Coordinator.ShrineLeaseCurrent(new ShrineTransactionPort(this), lease); }
        private bool PendingShrineCurrent(PendingShrineInteraction pending) { return shrineTransactionsTail.Coordinator.PendingShrineCurrent(new ShrineTransactionPort(this), pending); }
        private void RemovePendingShrine(PendingShrineInteraction pending, bool unlock) { shrineTransactionsTail.Coordinator.RemovePendingShrine(new ShrineTransactionPort(this), pending, unlock); }
        private void RetireShrineWork(bool newRun, bool clearLedger = true) { shrineTransactionsTail.Coordinator.RetireShrineWork(new ShrineTransactionPort(this), newRun, clearLedger); }
        private bool ShrineSettlementIdentityCurrent(ShrineLease previous, ShrineLease current) { return shrineTransactionsTail.Coordinator.ShrineSettlementIdentityCurrent(new ShrineTransactionPort(this), previous, current); }
        private void RestoreShrineSettlements() { shrineTransactionsTail.Coordinator.RestoreShrineSettlements(new ShrineTransactionPort(this)); }
        private bool RenewShrineAuthorityTransaction(ShrineAuthorityTransaction transaction, ShrineLease lease) { return shrineTransactionsTail.Coordinator.RenewShrineAuthorityTransaction(new ShrineTransactionPort(this), transaction, lease); }
        private static int ShrineTotalUses(UnityEngine.Component shrine) { return global::EtgMultiplayer.ShrineTransactionCoordinator.ShrineTotalUses(shrine); }
        private void HoldShrineConversation(UnityEngine.Component shrine, PendingShrineInteraction pending) { shrineTransactionsTail.Coordinator.HoldShrineConversation(new ShrineTransactionPort(this), shrine, pending); }
        private void FinishShrineConversationStep(ShrineConversationStep step) { shrineTransactionsTail.Coordinator.FinishShrineConversationStep(new ShrineTransactionPort(this), step); }
        private void ReleaseShrineConversationLock(UnityEngine.Component shrine) { shrineTransactionsTail.Coordinator.ReleaseShrineConversationLock(new ShrineTransactionPort(this), shrine); }
        private bool ShrineHeldStateCurrent(PendingShrineInteraction pending) { return shrineTransactionsTail.Coordinator.ShrineHeldStateCurrent(new ShrineTransactionPort(this), pending); }
        private void AdvanceDeferredShrineConversation(PendingShrineInteraction pending) { shrineTransactionsTail.Coordinator.AdvanceDeferredShrineConversation(new ShrineTransactionPort(this), pending); }
        private static void InvokeShrineReuse(UnityEngine.Component shrine) { global::EtgMultiplayer.ShrineTransactionCoordinator.InvokeShrineReuse(shrine); }
        private bool GateShrineTransaction(UnityEngine.Component shrine, global::PlayerController player, bool blank, out object state) { return shrineTransactionsTail.Coordinator.GateShrineTransaction(new ShrineTransactionPort(this), shrine, player, blank, out state); }
        private ShrineUseRequest MakeShrineReservation(UnityEngine.Component shrine, ShrineKind kind, int id, uint txn, int slot, uint binding, bool blank, int donation) { return shrineTransactionsTail.Coordinator.MakeShrineReservation(new ShrineTransactionPort(this), shrine, kind, id, txn, slot, binding, blank, donation); }
        private ShrineNativeInvocation BeginShrineNative(UnityEngine.Component shrine, global::PlayerController player, ShrineLease lease, ShrineAuthorityTransaction transaction, bool allowEntry, bool capture, byte donationMask = 0) { return shrineTransactionsTail.Coordinator.BeginShrineNative(new ShrineTransactionPort(this), shrine, player, lease, transaction, allowEntry, capture, donationMask); }
        private void EndShrineNative(ShrineNativeInvocation invocation) { shrineTransactionsTail.Coordinator.EndShrineNative(new ShrineTransactionPort(this), invocation); }
        private void FinishShrineNative(ShrineNativeInvocation invocation, System.Exception error) { shrineTransactionsTail.Coordinator.FinishShrineNative(new ShrineTransactionPort(this), invocation, error); }
        private static bool ShrineNativePaymentRejected(ShrineNativeInvocation invocation) { return global::EtgMultiplayer.ShrineTransactionCoordinator.ShrineNativePaymentRejected(invocation); }
        private bool InvokeReservedShrineNative(UnityEngine.Component shrine, global::PlayerController player, ShrineLease lease, bool blank, bool capture, out ShrineOutcome outcome, out global::IntVector2 cell, out bool costRejected, byte donationMask = 0) { return shrineTransactionsTail.Coordinator.InvokeReservedShrineNative(new ShrineTransactionPort(this), shrine, player, lease, blank, capture, out outcome, out cell, out costRejected, donationMask); }
        private System.Collections.Generic.List<ShrineDeliveryTarget> CaptureShrineAudience() { return shrineTransactionsTail.Coordinator.CaptureShrineAudience(new ShrineTransactionPort(this)); }
        private bool ShrineDeliveryTargetCurrent(ShrineDeliveryTarget target) { return shrineTransactionsTail.Coordinator.ShrineDeliveryTargetCurrent(new ShrineTransactionPort(this), target); }
        private bool ShrineDeliveryCurrent(ShrineDelivery delivery) { return shrineTransactionsTail.Coordinator.ShrineDeliveryCurrent(new ShrineTransactionPort(this), delivery); }
        private void RetainShrineDelivery(ShrineTransactionKey key, ShrineLease lease, byte[] state, byte[] outcome, PeerHandle source, bool repeat) { shrineTransactionsTail.Coordinator.RetainShrineDelivery(new ShrineTransactionPort(this), key, lease, state, outcome, source, repeat); }
        private void FlushShrineDeliveries() { shrineTransactionsTail.Coordinator.FlushShrineDeliveries(new ShrineTransactionPort(this)); }
        private void PublishShrineDecision(ShrineAuthorityTransaction transaction, ShrineDecision decision, PeerHandle source, bool applyNativeState) { shrineTransactionsTail.Coordinator.PublishShrineDecision(new ShrineTransactionPort(this), transaction, decision, source, applyNativeState); }
        private bool TryShrineHostLease(out ShrineLease lease) { return shrineTransactionsTail.Coordinator.TryShrineHostLease(new ShrineTransactionPort(this), out lease); }
        private bool ShrineResultOwnerCurrent(int slot, uint binding) { return shrineTransactionsTail.Coordinator.ShrineResultOwnerCurrent(new ShrineTransactionPort(this), slot, binding); }
        private bool TryAcceptedShrineState(ShrineTransactionKey key, out ShrineAcceptedState accepted) { return shrineTransactionsTail.Coordinator.TryAcceptedShrineState(new ShrineTransactionPort(this), key, out accepted); }
        private ShrineAcceptedState NewShrineAcceptedState(ShrineTransactionKey key, byte flags, ShrineLease lease, ShrineVerdict verdict) { return shrineTransactionsTail.Coordinator.NewShrineAcceptedState(new ShrineTransactionPort(this), key, flags, lease, verdict); }
        private ShrineReplayEntry RenewShrineReplay(ShrineReplayEntry entry) { return shrineTransactionsTail.Coordinator.RenewShrineReplay(new ShrineTransactionPort(this), entry); }
        private void QueueShrineReplay(ShrineReplayEntry entry) { shrineTransactionsTail.Coordinator.QueueShrineReplay(new ShrineTransactionPort(this), entry); }
        private static bool ShrineReplayDue(ShrineReplayEntry entry) { return global::EtgMultiplayer.ShrineTransactionCoordinator.ShrineReplayDue(entry); }
        private static ShrineReplayEntry ReopenShrineReplay(ShrineReplayEntry entry) { return global::EtgMultiplayer.ShrineTransactionCoordinator.ReopenShrineReplay(entry); }
        private void RefillShrineReplays() { shrineTransactionsTail.Coordinator.RefillShrineReplays(new ShrineTransactionPort(this)); }
        private bool ShrineReplayTargetCurrent(ShrineReplayEntry entry) { return shrineTransactionsTail.Coordinator.ShrineReplayTargetCurrent(new ShrineTransactionPort(this), entry); }
        private bool ApplyShrineStateReplay(ShrineReplayEntry entry) { return shrineTransactionsTail.Coordinator.ApplyShrineStateReplay(new ShrineTransactionPort(this), entry); }

        internal struct ShrineTransactionPort
        {
            private readonly EtgMultiplayerPlugin owner;
            internal ShrineTransactionPort(EtgMultiplayerPlugin owner) { this.owner = owner; }
            internal EtgMultiplayerPlugin Owner { get { return owner; } }
            internal bool TryGetGhost(int slot, out UnityEngine.GameObject ghost) { return owner.ghosts.TryGetValue(slot, out ghost); }
            internal bool IsClient { get { return owner.IsClient; } }
            internal System.Collections.Generic.Dictionary<PeerHandle, Peer> peers { get { return owner.peers; } }
            internal PeerHandle manualPeer { get { return owner.manualPeer; } }
            internal System.Collections.Generic.Dictionary<int, Peer> remotePlayers { get { return owner.remotePlayers; } }
            internal bool sessionStarted { get { return owner.sessionStarted; } }
            internal bool hosting { get { return owner.hosting; } }
            internal bool TransportReady { get { return owner.TransportReady; } }
            internal bool ClientRecoveryBlocked { get { return owner.ClientRecoveryBlocked; } }
            internal int myFloor { get { return owner.myFloor; } }
            internal int hostFloorCounter { get { return owner.hostFloorCounter; } }
            internal byte mySlot { get { return owner.mySlot; } }
            internal uint sessionEpoch { get { return owner.sessionEpoch; } }
            internal System.Guid participantId { get { return owner.participantId; } }
            internal System.Guid wireSessionId { get { return owner.wireSessionId; } }
            internal CheckpointNativeContext checkpointGenerationContext { get { return owner.checkpointGenerationContext; } }
            internal System.Collections.Generic.Dictionary<uint, PendingShrineInteraction> pendingShrineUses { get { return owner.pendingShrineUses; } }
            internal System.Collections.Generic.List<ShrineReplayEntry> pendingShrineReplays { get { return owner.pendingShrineReplays; } }
            internal ShrineDispatchManager shrineDispatch { get { return owner.shrineDispatch; } }
            internal System.Collections.Generic.Dictionary<ShrineTransactionKey, ShrineAuthorityTransaction> shrineTransactions { get { return owner.shrineTransactions; } }
            internal ShrineUseLedger shrineLedger { get { return owner.shrineLedger; } }
            internal long shrineFloorResets { get { return owner.shrineFloorResets; } set { owner.shrineFloorResets = value; } }
            internal bool replayingShrine { get { return owner.replayingShrine; } set { owner.replayingShrine = value; } }
            internal bool capturingShrineOutcome { get { return owner.capturingShrineOutcome; } set { owner.capturingShrineOutcome = value; } }
            internal long shrineStateBroadcasts { get { return owner.shrineStateBroadcasts; } set { owner.shrineStateBroadcasts = value; } }
            internal long shrineRequestsAnswered { get { return owner.shrineRequestsAnswered; } set { owner.shrineRequestsAnswered = value; } }
            internal uint currentEnvelopeBinding { get { return owner.currentEnvelopeBinding; } }
            internal long shrineReplaysDeferred { get { return owner.shrineReplaysDeferred; } set { owner.shrineReplaysDeferred = value; } }
            internal ShrineTransactionsTailState shrineTransactionsTail { get { return owner.shrineTransactionsTail; } }
            internal static bool ShrineAuthorityEnabled { get { return EtgMultiplayerPlugin.ShrineAuthorityEnabled; } }
            internal static System.Reflection.FieldInfo ShrineParentRoomField { get { return EtgMultiplayerPlugin.ShrineParentRoomField; } }
            internal static System.Reflection.FieldInfo AdvancedTotalUseCountField { get { return EtgMultiplayerPlugin.AdvancedTotalUseCountField; } }
            internal static System.Reflection.FieldInfo ChallengeParentRoomField { get { return EtgMultiplayerPlugin.ChallengeParentRoomField; } }
            internal static float ShrineRequestRetryInterval { get { return EtgMultiplayerPlugin.ShrineRequestRetryInterval; } }
            internal static float ShrineStateRepeatSeconds { get { return EtgMultiplayerPlugin.ShrineStateRepeatSeconds; } }
            internal static byte ProtocolRevision { get { return EtgMultiplayerPlugin.ProtocolRevision; } }
            internal static uint ShrineRepeatTxn { get { return EtgMultiplayerPlugin.ShrineRepeatTxn; } }
            internal static int ShrineReplayCapacity { get { return EtgMultiplayerPlugin.ShrineReplayCapacity; } }
            internal static float ShrineReplayLifetime { get { return EtgMultiplayerPlugin.ShrineReplayLifetime; } }
            internal static int ShrineDeliverySendsPerTick { get { return EtgMultiplayerPlugin.ShrineDeliverySendsPerTick; } }
            internal static int ShrineDeliveryScanBudget { get { return EtgMultiplayerPlugin.ShrineDeliveryScanBudget; } }
            internal void ClearPendingHostShrineUses() { owner.pendingHostShrineUses.Clear(); }
            internal void ClearShrineIndex() { owner.shrineIndex.Clear(); }
            internal void ClearSpentShrineRepeatAt() { owner.spentShrineRepeatAt.Clear(); }
            internal void ClearBeholsterCompletionMasks() { owner.beholsterCompletionMasks.Clear(); }
            internal void ClearReplayedShrineOutcomes() { owner.replayedShrineOutcomes.Clear(); }
            internal uint LocalOriginBinding() { return owner.LocalOriginBinding(); }
            internal bool ShrineAuthorityOn() { return owner.ShrineAuthorityOn(); }
            internal bool RemoteIdentityAdmitted(int a, uint b, Peer p) { return owner.RemoteIdentityAdmitted(a, b, p); }
            internal void RollbackLocalShrine(PendingShrineInteraction p) { owner.RollbackLocalShrine(p); }
            internal void RequestShrineOutcome(PendingShrineInteraction p) { owner.RequestShrineOutcome(p); }
            internal static int ShrineUseCountOf(UnityEngine.Component c) { return EtgMultiplayerPlugin.ShrineUseCountOf(c); }
            internal static void SetShrineUseCount(UnityEngine.Component c, int uses) { EtgMultiplayerPlugin.SetShrineUseCount(c, uses); }
            internal void LogBoth(string message) { owner.LogBoth(message); }
            internal void TrackShrineFloor() { owner.TrackShrineFloor(); }
            internal void InitializeBeholsterRecipe() { owner.InitializeBeholsterRecipe(); }
            internal ShrineMarkers ShrineMarkersOf(UnityEngine.Component c) { return owner.ShrineMarkersOf(c); }
            internal bool RequestBlankShrineRoll(global::AdvancedShrineController c) { return owner.RequestBlankShrineRoll(c); }
            internal bool RequestShrineConsumption(UnityEngine.Component c, global::PlayerController p, ShrineKind k, bool hostRoll = false) { return owner.RequestShrineConsumption(c, p, k, hostRoll); }
            internal static int ShrineIdOf(UnityEngine.Component c) { return EtgMultiplayerPlugin.ShrineIdOf(c); }
            internal uint NextShrineTxn() { return owner.NextShrineTxn(); }
            internal static byte BeholsterDonationSlot(UnityEngine.Component c, global::PlayerController p) { return EtgMultiplayerPlugin.BeholsterDonationSlot(c, p); }
            internal SendResult TrySendWorldPacketToPeer(byte[] data, PeerHandle target) { return owner.TrySendWorldPacketToPeer(data, target); }
            internal bool EnqueueShrineReplay(ShrineTransactionKey key, byte flags, bool spawn, global::IntVector2 cell, ShrineOutcome outcome, ShrineLease lease) { return owner.EnqueueShrineReplay(key, flags, spawn, cell, outcome, lease); }
            internal UnityEngine.Component FindShrine(int id) { return owner.FindShrine(id); }
            internal bool ApplyShrineConsumedLocally(int id, byte flags, UnityEngine.Component c, ShrineLease lease, bool mirrorDonation) { return owner.ApplyShrineConsumedLocally(id, flags, c, lease, mirrorDonation); }
            internal global::tk2dBaseSprite BodySpriteFor(int slot, UnityEngine.GameObject ghost) { return owner.BodySpriteFor(slot, ghost); }
        }

        // 开关（默认开；由 `Config.Bind("Gameplay","ShrineAuthorityV2",true,…)` 控制）。
        private static bool configuredShrineAuthority = true;
        // CaptureShrineLease snapshots this value as well as ShrineAuthorityOn().
        // Keep both gates open for shared keys, without rewriting the saved preference.
        public static bool ShrineAuthorityEnabled
        {
            get { return configuredShrineAuthority || (Instance != null && Instance.SharedKeysActive); }
            set { configuredShrineAuthority = value; }
        }

        private bool UseShrineAuthority(Component shrine)
        {
            return sessionStarted && SharedKeySettlement.UseAuthority(configuredShrineAuthority,
                SharedKeysActive, !configuredShrineAuthority && DescribeSharedShrine(shrine) != null);
        }

        private const byte MsgShrineUse = ShrineRules.MsgUse;
        private const byte MsgShrineState = ShrineRules.MsgState;
        // 主机自发的"重复状态"包用的伪事务号：它不绑定任何客户端请求（客户端真正的 txn 从 1 起且
        // 主机自发的 txn 带高位，见 `NextShrineTxn`），接收端只按它把本地实例标记"用掉"。
        private const uint ShrineRepeatTxn = 0xFFFFFFFFu;
        // 本地请求的重试节奏（与环境事务同一组数值，便于跑批读数对比）。
        private const float ShrineRequestRetryInterval = 0.35f;
        private const float ShrineRequestTotalTimeout = 5f;
        // 主机侧按帧预算（pump 只入队，tick 才做原生工作）。
        private const int HostShrineUsesPerFrame = 2;
        private const int PendingHostShrineCapacity = 256;
        private const int ShrineIndexCapacity = 64;
        private const int ShrineOutcomeDedupeCapacity = ShrineUseLedger.MaxVerdicts;
        // 交互距离：主机只拿得到远端玩家的**观测位置**（没有碰撞体）。翻桌请求用的是 16f（4 单位），
        // 神龛自己的 `GetDistanceToPoint` 除以 1.5（`ShrineController.cs:161-163`）⇒ 取 5 单位（25f），
        // 仍足以把"换层/漂移后的陈旧请求"挡在外面。
        private const float ShrineInteractRangeSq = 25f;
        private const float ShrineStateRepeatSeconds = 3f;

        private readonly ShrineUseLedger shrineLedger = new ShrineUseLedger();
        private readonly Dictionary<BeholsterShrineController, byte> beholsterCompletionMasks =
            new Dictionary<BeholsterShrineController, byte>();
        private readonly Dictionary<int, Component> shrineIndex = new Dictionary<int, Component>();
        private const float ShrineScanMissSeconds = 2f;
        private readonly Dictionary<uint, PendingShrineInteraction> pendingShrineUses =
            new Dictionary<uint, PendingShrineInteraction>();
        private readonly Dictionary<ShrineTransactionKey, ShrineReplayEntry> replayedShrineOutcomes =
            new Dictionary<ShrineTransactionKey, ShrineReplayEntry>();
        private readonly Queue<PendingHostShrineUse> pendingHostShrineUses = new Queue<PendingHostShrineUse>();
        private readonly Dictionary<int, float> spentShrineRepeatAt = new Dictionary<int, float>();
        private readonly Dictionary<ShrineTransactionKey, ShrineAuthorityTransaction> shrineTransactions =
            new Dictionary<ShrineTransactionKey, ShrineAuthorityTransaction>();
        // 收包泵**不跑原生**（照 `EnvironmentReplaysPerFrame` 的纪律：环境状态的一次重放实测 5-6ms，
        // 而这里的一次 `FindShrine` 未命中要扫 5 类对象、生成宝箱还要走 `RewardManager`）。
        // 泵里只入队，`TickShrines` 每帧放行一笔。
        private readonly List<ShrineReplayEntry> pendingShrineReplays = new List<ShrineReplayEntry>();
        private const int ShrineReplayCapacity = 128;
        private const int ShrineReplaysPerTick = 1;
        private const float ShrineReplayLifetime = 15f;

        private sealed class ShrinesState
        {
            public readonly List<int> spentShrineScratch = new List<int>();
            public uint shrineRequestCounter;
            public UnityEngine.Object shrineFloorDungeon;
            public long shrineRequestsSent, shrineRequestsGranted, shrineRequestsSpent, shrineRequestsRejected,
                shrineRequestsExpired, shrineRequestsDropped, shrineRelaysApplied, shrineRelaysDeduped,
                shrineRollbacks, shrineHostQueueMax, shrineGateFailures, shrineDonationsMirrored,
                shrineReplaysDropped, shrineEffectsSkipped;
            // #1447：shrineRelayTimeouts（:relayTimeout=）与 shrineRollCacheHits（:rollHit=）已退役——
            // 已提交神龛中继按层重播无独立超时分支（执行前超时记入 shrineRequestsExpired），主机掷点去重已统一收归 shrineLedger（记入 shrineRequestsDuplicate）。
            public float shrineReadyLogged;

            public CheckpointNativeContext shrineAppliedContext;
        }

        private readonly ShrinesState shrinesState = new ShrinesState();
        private readonly ShrineDispatchManager shrineDispatch = new ShrineDispatchManager();

        internal sealed class ShrineDispatchManager
        {
            private float beholsterRecipeSendAt, shrineScanAgainAt;
            private bool beholsterVisualsDirty;
            private ShrineOutcome capturedShrineOutcome;
            private IntVector2 capturedShrineCell;
            private int shrineSpentRepeatCursor, shrineDeliveryBudget;
            private long shrineRelaysSent, shrineEffectsRun;

            public ShrineOutcome Outcome { get { return capturedShrineOutcome; } }
            public IntVector2 Cell { get { return capturedShrineCell; } }
            public long RelaysSent { get { return shrineRelaysSent; } }
            public long EffectsRun { get { return shrineEffectsRun; } }

            public void ResetCapture()
            {
                capturedShrineOutcome = ShrineOutcome.None;
                capturedShrineCell = IntVector2.Zero;
            }

            public bool TryCapture(ShrineOutcome outcome, IntVector2 position)
            {
                if (capturedShrineOutcome != ShrineOutcome.None
                    || position.x < -32768 || position.x > 32767 || position.y < -32768 || position.y > 32767)
                    return false;
                capturedShrineOutcome = outcome;
                capturedShrineCell = position;
                return true;
            }

            public void RecordEffect() { shrineEffectsRun++; }
            public void RecordRelay() { shrineRelaysSent++; }

            public void BeginTick() { shrineDeliveryBudget = ShrineDeliverySendsPerTick; }
            public bool HasDeliveryBudget { get { return shrineDeliveryBudget > 0; } }

            public bool TrySpendDelivery()
            {
                if (shrineDeliveryBudget <= 0) return false;
                shrineDeliveryBudget--;
                return true;
            }

            // Tick 内沿用剩余预算，独立 flush 不占用下一次 tick。
            public int BeginFlush(bool shared)
            {
                return shared ? shrineDeliveryBudget : ShrineDeliverySendsPerTick;
            }

            public void EndFlush(bool shared, int remaining)
            {
                if (shared) shrineDeliveryBudget = remaining;
            }

            public void ResetScan() { shrineScanAgainAt = 0f; }
            public bool TryBeginScan(float now)
            {
                if (now < shrineScanAgainAt) return false;
                shrineScanAgainAt = now + ShrineScanMissSeconds;
                return true;
            }

            public void ResetRecipe() { beholsterRecipeSendAt = 0f; }
            public bool TryBeginRecipe(float now)
            {
                if (!(now >= beholsterRecipeSendAt)) return false;
                beholsterRecipeSendAt = now + ShrineStateRepeatSeconds;
                return true;
            }

            public void InvalidateVisuals() { beholsterVisualsDirty = true; }
            public bool TakeVisualRefresh()
            {
                if (!beholsterVisualsDirty) return false;
                beholsterVisualsDirty = false;
                return true;
            }

            public void ResetSpentRotation() { shrineSpentRepeatCursor = 0; }
            public int NextSpentIndex(int count)
            {
                if (shrineSpentRepeatCursor >= count) shrineSpentRepeatCursor = 0;
                return shrineSpentRepeatCursor++;
            }
        }

        private bool replayingShrine;
        private bool capturingShrineOutcome;

        private long shrineRequestsAnswered, shrineRequestsDuplicate,
            shrineFloorResets, shrineStateBroadcasts, shrineReplaysDeferred;

        // Keep the key lease attached to the existing shrine transaction.
        // A replayed outcome, cancellation or timeout never pays a second time.
        private sealed class SharedShrineKeys
        {
            public Guid player;
            public int cost, reward, limit;
            public bool random, received;
            public float expires;
            public SharedKeyTxOutcome hold;
            public readonly List<int> costs = new List<int>();
            public readonly List<int> rewards = new List<int>();
        }

        private readonly Dictionary<ShrineTransactionKey, SharedShrineKeys> sharedKeyShrines =
            new Dictionary<ShrineTransactionKey, SharedShrineKeys>();
        private readonly ShrineSharedKeyRollContextCore shrineRollContext = new ShrineSharedKeyRollContextCore();

        private sealed class ShrineSharedKeyRollContextCore
        {
            private SharedShrineKeys sharedShrineRoll;

            internal int? CurrentLimit
            {
                get { return sharedShrineRoll == null ? (int?)null : sharedShrineRoll.limit; }
            }

            internal void BindForNative(SharedShrineKeys keys) { sharedShrineRoll = keys; }
            internal void Clear() { sharedShrineRoll = null; }

            internal void FinishTransaction(SharedShrineKeys keys)
            {
                if (ReferenceEquals(keys, sharedShrineRoll)) Clear();
            }

            internal void RecordRandomCost(int cost)
            {
                if (sharedShrineRoll != null && sharedShrineRoll.random)
                    sharedShrineRoll.cost = Math.Max(0, cost);
            }

            internal void RecordRandomReward(float amount)
            {
                if (sharedShrineRoll != null && sharedShrineRoll.random)
                    sharedShrineRoll.reward = Math.Max(0, Mathf.RoundToInt(amount));
            }
        }

        private static void InstallSharedShrineKeyHooks(Harmony harmony)
        {
            Type hooks = typeof(EtgMultiplayerPlugin);
            Type[] args = { typeof(PlayerController) };
            harmony.Patch(AccessTools.Method(typeof(ShrineCost), "CheckCost", args),
                prefix: new HarmonyMethod(hooks, "SharedShrineCheckPrefix"));
            harmony.Patch(AccessTools.Method(typeof(ShrineCost), "ApplyCost", args),
                prefix: new HarmonyMethod(hooks, "SharedShrineCostPrefix"));
            harmony.Patch(AccessTools.Method(typeof(ShrineBenefit), "ApplyBenefit", args),
                prefix: new HarmonyMethod(hooks, "SharedShrineBenefitPrefix"));
        }

        public static bool SharedShrineCheckPrefix(ShrineCost __instance, PlayerController __0, ref bool __result)
        {
            EtgMultiplayerPlugin p = Instance;
            if (p == null || !p.SharedKeysActive || __instance.costType != ShrineCost.CostType.KEY) return true;
            __result = __0 != null && __0.carriedConsumables != null
                && (IsLocalPlayerHoldingInfiniteKey(__0) || __0.carriedConsumables.KeyBullets >= __instance.cost);
            int? limit = p.shrineRollContext.CurrentLimit;
            if (limit.HasValue && !p.IsClient) __result = limit.Value >= __instance.cost;
            return false;
        }

        public static bool SharedShrineCostPrefix(ShrineCost __instance)
        {
            EtgMultiplayerPlugin p = Instance;
            if (p == null || !p.SharedKeysActive || __instance.costType != ShrineCost.CostType.KEY) return true;
            p.shrineRollContext.RecordRandomCost(__instance.cost);
            return false;
        }

        public static bool SharedShrineBenefitPrefix(ShrineBenefit __instance)
        {
            EtgMultiplayerPlugin p = Instance;
            if (p == null || !p.SharedKeysActive || __instance.benefitType != ShrineBenefit.BenefitType.KEY) return true;
            p.shrineRollContext.RecordRandomReward(__instance.amount);
            return false;
        }

        private static SharedShrineKeys DescribeSharedShrine(Component shrine)
        {
            AdvancedShrineController advanced = shrine as AdvancedShrineController;
            if (advanced == null || advanced.IsBlankShrine || advanced.IsLegendaryHeroShrine
                || advanced.IsHealthArmorSwapShrine) return null;
            SharedShrineKeys keys = new SharedShrineKeys { random = advanced.IsRNGShrine };
            if (advanced.Costs != null)
                foreach (ShrineCost cost in advanced.Costs)
                    if (cost != null && cost.costType == ShrineCost.CostType.KEY && cost.cost > 0)
                    {
                        keys.costs.Add(cost.cost);
                        if (!keys.random) keys.cost += cost.cost;
                    }
            if (advanced.Benefits != null)
                foreach (ShrineBenefit benefit in advanced.Benefits)
                    if (benefit != null && benefit.benefitType == ShrineBenefit.BenefitType.KEY)
                    {
                        int amount = Math.Max(0, Mathf.RoundToInt(benefit.amount));
                        keys.rewards.Add(amount);
                        if (!keys.random) keys.reward += amount;
                    }
            return keys.costs.Count == 0 && keys.rewards.Count == 0 ? null : keys;
        }

        private bool BeginSharedShrineKeys(ShrineTransactionKey key, Component shrine, out SharedShrineKeys keys)
        {
            keys = DescribeSharedShrine(shrine);
            if (keys == null) return true;
            if (!SharedKeyHostReady()) return false;
            keys.player = ParticipantForSlot(key.slot);
            keys.expires = Time.unscaledTime + ShrineReservationTimeoutSeconds;
            keys.limit = keys.cost;
            if (keys.random)
            {
                // Dice chooses a single cost inside native code. Hold at most
                // the largest payable key option; never debit all the options.
                int available = HostVerifiedInfiniteKey(key.slot) ? int.MaxValue
                    : sharedKeyLedger.SharedKeyCount - sharedKeyLedger.TotalReserved;
                foreach (int n in keys.costs) if (n <= available) keys.limit = Math.Max(n, keys.limit);
            }
            if (keys.limit > 0 && !ReserveSharedKeys(key.slot, 0x2000000000000000L | (uint)key.shrineId,
                keys.limit, SharedKeyCategory.Lock, true, out keys.hold)) return false;
            sharedKeyShrines[key] = keys;
            return true;
        }

        private void FinishSharedShrineKeys(ShrineTransactionKey key, bool success)
        {
            SharedShrineKeys keys;
            if (!sharedKeyShrines.TryGetValue(key, out keys)) return;
            sharedKeyShrines.Remove(key);
            shrineRollContext.FinishTransaction(keys);
            if (!success || keys.cost > keys.limit || keys.player != ParticipantForSlot(key.slot))
            {
                SettleSharedKeys(keys.hold, false);
                return;
            }
            if (keys.hold.ReservedCost > keys.cost)
            {
                SettleSharedKeys(keys.hold, false);
                if (keys.cost > 0 && !ReserveSharedKeys(key.slot, 0x2000000000000000L | (uint)key.shrineId,
                    keys.cost, SharedKeyCategory.Lock, false, out keys.hold)) return;
            }
            if (keys.cost > 0) SettleSharedKeys(keys.hold, true);
            else if (keys.hold.ReservedCost == 0) SettleSharedKeys(keys.hold, false);
            if (keys.reward > 0 && sharedKeyLedger.TryCreditDirect(keys.player, sharedKeyTransactionIds.Allocate(), keys.reward,
                SharedKeyReason.Shrine)) BroadcastSharedKeySnapshot();
        }

        private void CompleteSharedShrineNative(ShrineNativeInvocation invocation, Exception error)
        {
            if (invocation.finished) return;
            try { FinishShrineNative(invocation, error); }
            finally
            {
                if (invocation.transaction != null)
                    FinishSharedShrineKeys(ShrineUseLedger.KeyOf(invocation.transaction.request),
                        invocation.transaction.nativeSucceeded);
            }
        }

        // Only a Dice roll needs a receipt. The host already knows every
        // deterministic cost/benefit from its own shrine, not from the peer.
        private void ReceiveSharedKeyShrineReceipt(SharedKeyPacket packet, Peer connection)
        {
            if (packet.Phase != SharedKeyPhase.Credit || packet.Category != SharedKeyCategory.Direct
                || packet.TargetId <= 0 || packet.TargetId > int.MaxValue || packet.Draw == 0
                || packet.Flags != 0 || packet.Token != 0 || currentEnvelopeBinding == 0) return;
            ShrineTransactionKey key = new ShrineTransactionKey((int)packet.TargetId, connection.assignedSlot,
                currentEnvelopeBinding, packet.Draw);
            SharedShrineKeys keys;
            if (!sharedKeyShrines.TryGetValue(key, out keys) || keys.player != connection.participantId
                || !keys.random || keys.received || packet.Cost > keys.limit
                || (packet.Cost != 0 && !keys.costs.Contains(packet.Cost))
                || (packet.Amount != 1 && !keys.rewards.Contains(packet.Amount - 1))) return;
            keys.cost = packet.Cost;
            keys.reward = packet.Amount - 1; // Wire.Credit requires a positive amount, including a no-key roll.
            keys.received = true;
        }

        internal sealed class PendingShrineInteraction
        {
            public byte[] sharedKeyReceipt;
            public int shrineId;
            public uint txn;
            public Component shrine;
            public PlayerController player;
            public Gun paymentGun;
            public bool requiresPaymentGun;
            public byte donationSlot;
            public byte donationMask;
            public ShrineKind kind;
            public ShrineOutcome outcome;
            public IntVector2 outcomeCell;
            public byte[] packet;
            public float firstSentAt;
            public float nextRetryAt;
            public int attempts;
            public bool granted;
            public bool expectRelay;   // 授权带世界物件结果（或主机掷点）⇒ 等 relay，等不到就重发请求
            public bool effectQueued;
            public bool effectDone;
            public float grantedAt;
            public ShrineLease lease;
            public bool effectStarted, failed, cancelled, committed, relayReceived, lockReleased, conversationHeld, admitting, hostRoll, stateApplied;
            public int heldUses, heldTotal;
            public bool heldReusable;
            public byte stateFlags;
            public ShrineConversationStep conversation;
            public bool settlementOnly;

            public PendingShrineInteraction CopyForSettlement(ShrineLease current)
            {
                PendingShrineInteraction copy = (PendingShrineInteraction)MemberwiseClone();
                copy.lease = current;
                copy.settlementOnly = true;
                copy.effectQueued = false;
                copy.admitting = false;
                copy.conversation = null;
                return copy;
            }
        }

        // 主机已经掷过点的 (shrineId, txn) → 结果（含"这次没出箱"）：重发的请求**不能再跑一次**原生掷点
        // （`OnBlank` 会推进概率状态并可能再生成一口箱），只能重发同一份答案。
        internal sealed class ShrineReplayEntry
        {
            public int shrineId;
            public byte stateFlags;
            public uint txn;
            public ShrineOutcome outcome;
            public IntVector2 cell;
            public ShrineChestResult chestResult;
            public readonly List<ShrineDeliveryTarget> chestTargets = new List<ShrineDeliveryTarget>();
            public bool spawn;          // true = 世界物件结果；false = "这座神龛被用掉了"
            public float queuedAt, nextAttemptAt, retryDelay;
            public ShrineLease lease;
            public ShrineTransactionKey key;
            public ShrineAcceptedState accepted;
            public bool attempted, done, failed, queued;

            public ShrineReplayEntry CopyForReplay(ShrineLease current)
            {
                ShrineReplayEntry copy = (ShrineReplayEntry)MemberwiseClone();
                copy.lease = current;
                copy.queued = false;
                return copy;
            }
        }

        private sealed class PendingHostShrineUse
        {
            public byte[] packet;
            public int slot;
            public int floor;
            public uint epoch;
            public uint connectionGeneration;
            public PeerHandle source;
            public float receivedAt;
            public ShrineLease lease;
        }

        private bool ShrineAuthorityOn()
        {
            return ShrineAuthorityEnabled && sessionStarted;
        }

        // Slot and binding are part of the transaction key. IDs never wrap within this process.
        private uint NextShrineTxn()
        {
            if (shrinesState.shrineRequestCounter >= uint.MaxValue - 1) return 0;
            return ++shrinesState.shrineRequestCounter;
        }

        // ------------------------------------------------------------------ 挂点
        private void InstallShrineHooks(Harmony harmony)
        {
            Type hooks = typeof(EtgMultiplayerPlugin);
            InstallShrineChestHooks(harmony);
            // 四个"对话型"家族：收益入口统一拦在 `DoShrineEffect`（原生体内部的顺序是
            // 「先扣成本再给收益」，所以拦在它前面才不会出现"主机说已用、成本已经扣了"）。
            // 每个家族写一份**精确类型**的前缀/后缀（Harmony 的参数绑定按声明类型，不用基类兜底）。
            PatchShrineEffect(harmony, hooks, typeof(ShrineController), "ShrineSimpleEffectPrefix", "ShrineEffectPostfix");
            PatchShrineEffect(harmony, hooks, typeof(AdvancedShrineController), "ShrineAdvancedEffectPrefix", "ShrineEffectPostfix");
            PatchShrineEffect(harmony, hooks, typeof(BeholsterShrineController), "ShrineBeholsterEffectPrefix", "ShrineEffectPostfix");
            PatchShrineEffect(harmony, hooks, typeof(ChallengeShrineController), "ShrineChallengeEffectPrefix", "ShrineEffectPostfix");
            foreach (string method in new string[] { "NeedsGun", "DoShrineEffect", "UpdateSpriteVisibility" })
                harmony.Patch(AccessTools.Method(typeof(BeholsterShrineController), method),
                    transpiler: new HarmonyMethod(hooks.GetMethod("BeholsterFlagTranspiler")));
            harmony.Patch(AccessTools.Method(typeof(BeholsterShrineController), "CheckCanBeUsed"),
                prefix: new HarmonyMethod(hooks.GetMethod("BeholsterRecipeReadyPrefix")));
            MethodInfo completion = AccessTools.Method(typeof(BeholsterShrineController), "HandleShrineCompletionVisuals");
            harmony.Patch(completion, postfix: new HarmonyMethod(hooks.GetMethod("BeholsterCompletionPostfix")));
            harmony.Patch(AccessTools.EnumeratorMoveNext(completion),
                transpiler: new HarmonyMethod(hooks.GetMethod("BeholsterFlagTranspiler")));
            // Blank 神龛的触发点（`PlayerController.cs:5422-5426`：本机玩家在自己房间里用空响弹时调用）。
            MethodInfo onBlank = AccessTools.Method(typeof(AdvancedShrineController), "OnBlank", Type.EmptyTypes);
            if (onBlank != null)
                harmony.Patch(onBlank, prefix: new HarmonyMethod(hooks.GetMethod("BlankShrinePrefix")),
                    postfix: new HarmonyMethod(hooks.GetMethod("ShrineEffectPostfix")),
                    finalizer: new HarmonyMethod(hooks.GetMethod("ShrineEffectFinalizer")));
            MethodInfo costs = AccessTools.Method(typeof(AdvancedShrineController), "CheckAndApplyCosts",
                new Type[] { typeof(PlayerController) });
            if (costs != null)
                harmony.Patch(costs, postfix: new HarmonyMethod(hooks.GetMethod("ShrineCostsPostfix")));
            // 三个世界物件生成入口（`RewardManager.cs:944/967/1007`）：各一份前缀，避免用调用栈判来源。
            MethodInfo rngChest = AccessTools.Method(typeof(RewardManager), "SpawnTotallyRandomChest",
                new Type[] { typeof(IntVector2) });
            if (rngChest != null)
                harmony.Patch(rngChest, prefix: new HarmonyMethod(hooks.GetMethod("ShrineRngChestPrefix")));
            MethodInfo rewardChest = AccessTools.Method(typeof(RewardManager), "SpawnRewardChestAt");
            if (rewardChest != null)
                harmony.Patch(rewardChest, prefix: new HarmonyMethod(hooks.GetMethod("ShrineRewardChestPrefix")));
            MethodInfo clearChest = AccessTools.Method(typeof(RewardManager), "SpawnRoomClearChestAt",
                new Type[] { typeof(IntVector2) });
            if (clearChest != null)
                harmony.Patch(clearChest, prefix: new HarmonyMethod(hooks.GetMethod("ShrineRoomClearChestPrefix")));
            LogBoth("Shrine hooks applied (authority=" + (ShrineAuthorityEnabled ? 1 : 0) + "): consumption is "
                + "host-authoritative; benefits stay on the interacting player's own process.");
        }

        private static void PatchShrineEffect(Harmony harmony, Type hooks, Type family,
            string prefixName, string postfixName)
        {
            MethodInfo effect = AccessTools.Method(family, "DoShrineEffect", new Type[] { typeof(PlayerController) });
            if (effect == null) return;
            harmony.Patch(effect,
                prefix: new HarmonyMethod(hooks.GetMethod(prefixName)),
                postfix: new HarmonyMethod(hooks.GetMethod(postfixName)),
                finalizer: new HarmonyMethod(hooks.GetMethod("ShrineEffectFinalizer")));
            MethodInfo conversation = AccessTools.Method(family, "HandleShrineConversation",
                new Type[] { typeof(PlayerController) });
            if (conversation != null)
                harmony.Patch(conversation, postfix: new HarmonyMethod(hooks.GetMethod("ShrineConversationPostfix")));
        }

        // ---- 四个家族的前缀（都转调到同一个判定），后缀共用一个 ----
        public static bool ShrineSimpleEffectPrefix(ShrineController __instance, PlayerController __0, out object __state)
        {
            return GateShrineEffect(__instance, __0, out __state);
        }

        public static bool ShrineAdvancedEffectPrefix(AdvancedShrineController __instance, PlayerController __0, out object __state)
        {
            return GateShrineEffect(__instance, __0, out __state);
        }

        public static bool ShrineBeholsterEffectPrefix(BeholsterShrineController __instance, PlayerController __0, out object __state)
        {
            return GateShrineEffect(__instance, __0, out __state);
        }

        public static bool ShrineChallengeEffectPrefix(ChallengeShrineController __instance, PlayerController __0, out object __state)
        {
            return GateShrineEffect(__instance, __0, out __state);
        }

        private static bool GateShrineEffect(Component shrine, PlayerController player, out object state)
        {
            state = null;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || shrine == null) return true;
            try
            {
                if (!plugin.UseShrineAuthority(shrine)) return true;
                if (!plugin.GateShrineTransaction(shrine, player, false, out state)) return false;
                ShrineNativeInvocation local = state as ShrineNativeInvocation;
                if (local != null && local.transaction != null && plugin.SharedKeysActive)
                {
                    SharedShrineKeys keys;
                    if (!plugin.BeginSharedShrineKeys(ShrineUseLedger.KeyOf(local.transaction.request), shrine, out keys))
                    {
                        local.costRejected = true;
                        return false;
                    }
                    plugin.shrineRollContext.BindForNative(keys);
                }
                return true;
            }
            catch (Exception e)
            {
                plugin.LogBoth("Shrine effect gate failed closed: " + e.Message);
                plugin.HoldShrineConversation(shrine, null);
                return false;
            }
        }

        // 后缀：主机侧收网（登记消耗 + 广播 + 世界物件结果）；客户端侧只计数 —— 客户端的收益执行
        // 是"主机裁决之后的那一次"，它没有第二条记账路径。
        public static void ShrineEffectPostfix(object __state)
        {
            ShrineNativeInvocation invocation = __state as ShrineNativeInvocation;
            if (invocation != null) invocation.plugin.CompleteSharedShrineNative(invocation, null);
        }

        public static Exception ShrineEffectFinalizer(Exception __exception, object __state)
        {
            ShrineNativeInvocation invocation = __state as ShrineNativeInvocation;
            if (invocation != null) invocation.plugin.CompleteSharedShrineNative(invocation, __exception);
            return __exception;
        }

        public static void ShrineCostsPostfix(AdvancedShrineController __instance, bool __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && !__result && plugin.shrineNativeInvocation != null
                && ReferenceEquals(plugin.shrineNativeInvocation.shrine, __instance))
                plugin.shrineNativeInvocation.costRejected = true;
        }

        public static void ShrineConversationPostfix(Component __instance, ref IEnumerator __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && __result != null && plugin.UseShrineAuthority(__instance))
                __result = new ShrineConversationIterator(plugin, __instance, __result);
        }

        // Blank 神龛：客户端拦下本地掷点（概率状态必须单点），主机照旧原生但把出箱捕获下来。
        public static bool BlankShrinePrefix(AdvancedShrineController __instance, out object __state)
        {
            __state = null;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || !__instance.IsBlankShrine || !configuredShrineAuthority) return true;
            try
            {
                return plugin.GateShrineTransaction(__instance,
                    GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null, true, out __state);
            }
            catch (Exception e) { plugin.LogBoth("Blank shrine gate failed closed: " + e.Message); return false; }
        }

        public static bool ShrineRngChestPrefix(IntVector2 position)
        {
            return CaptureShrineChest(ShrineOutcome.RngChest, position);
        }

        public static bool ShrineRewardChestPrefix(IntVector2 position)
        {
            return CaptureShrineChest(ShrineOutcome.RewardChest, position);
        }

        public static bool ShrineRoomClearChestPrefix(IntVector2 position)
        {
            return CaptureShrineChest(ShrineOutcome.RoomClearChest, position);
        }

        private static bool CaptureShrineChest(ShrineOutcome outcome, IntVector2 position)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.capturingShrineOutcome) return true;
            ShrineNativeInvocation invocation = plugin.shrineNativeInvocation;
            if (invocation == null || !plugin.ShrineLeaseCurrent(invocation.lease)
                || !plugin.shrineDispatch.TryCapture(outcome, position))
            {
                if (invocation != null) invocation.failed = true;
                return false;
            }
            return false;   // 拦下本地生成：位置由主机单点决定，四端在 relay 之后各自生成
        }

        // ------------------------------------------------------------------ 观测与索引
        private static readonly FieldInfo SimpleUseCountField = AccessTools.Field(typeof(ShrineController), "m_useCount");
        private static readonly FieldInfo AdvancedUseCountField = AccessTools.Field(typeof(AdvancedShrineController), "m_useCount");
        private static readonly FieldInfo BeholsterUseCountField = AccessTools.Field(typeof(BeholsterShrineController), "m_useCount");
        private static readonly FieldInfo ChallengeUseCountField = AccessTools.Field(typeof(ChallengeShrineController), "m_useCount");
        private static readonly FieldInfo ShrineParentRoomField = AccessTools.Field(typeof(ShrineController), "m_parentRoom");

        private static FieldInfo ShrineUseCountFieldOf(Component component)
        {
            if (component is AdvancedShrineController) return AdvancedUseCountField;
            if (component is BeholsterShrineController) return BeholsterUseCountField;
            if (component is ChallengeShrineController) return ChallengeUseCountField;
            if (component is ShrineController) return SimpleUseCountField;
            return null;
        }

        private static int ShrineUseCountOf(Component component)
        {
            FieldInfo field = ShrineUseCountFieldOf(component);
            if (field == null) return -1;
            object value = field.GetValue(component);
            return value is int ? (int)value : -1;
        }

        private static void SetShrineUseCount(Component component, int value)
        {
            FieldInfo field = ShrineUseCountFieldOf(component);
            if (field != null) field.SetValue(component, value);
        }

        // 与 `EtgMultiplayerEnvironment.EnvironmentId` 同构（`:524-540`）：房间基准 + 双倍坐标的 FNV-1a，
        // 四端对同一座神龛算出同一个 id（离线断言 1 断的就是这个纯函数的可重算性）。
        private static int ShrineIdOf(Component component)
        {
            if (component == null || component.transform == null) return 0;
            RoomHandler room = component.transform.position.GetAbsoluteRoom();
            IntVector2 origin = room != null ? room.area.basePosition : IntVector2.Zero;
            int x = Mathf.RoundToInt(component.transform.position.x * 2f);
            int y = Mathf.RoundToInt(component.transform.position.y * 2f);
            return ShrineRules.ShrineIdOf(origin.x, origin.y, x, y);
        }

        private ShrineMarkers ShrineMarkersOf(Component component)
        {
            ShrineMarkers markers = new ShrineMarkers();
            markers.costKind = ShrineRules.NoCostKind;
            markers.benefitKind = -1;
            if (component is ShrineController) { markers.simple = true; return markers; }
            AdvancedShrineController advanced = component as AdvancedShrineController;
            if (advanced != null)
            {
                markers.advanced = true;
                markers.blank = advanced.IsBlankShrine;
                markers.rng = advanced.IsRNGShrine;
                markers.healthArmorSwap = advanced.IsHealthArmorSwapShrine;
                markers.junk = advanced.IsJunkShrine;
                markers.blood = advanced.IsBloodShrine;
                markers.glass = advanced.IsGlassShrine;
                markers.cleanse = advanced.IsCleanseShrine;
                markers.hero = advanced.IsLegendaryHeroShrine;
                markers.incrementMoneyCost = advanced.IncrementMoneyCostEachUse;
                markers.canBeReused = advanced.CanBeReused;
                FillShrineCostMarkers(advanced.Costs, advanced.Benefits, ref markers);
                return markers;
            }
            if (component is BeholsterShrineController) { markers.beholster = true; return markers; }
            if (component is ChallengeShrineController) { markers.challenge = true; return markers; }
            if (component is FoyerAlternateGunShrineController) { markers.alternateGun = true; return markers; }
            return markers;
        }

        // 只读 prefab 的 `Costs`/`Benefits` 的**类型**（数值不复制：四端同一份 prefab）。
        private static void FillShrineCostMarkers(List<ShrineCost> costs, List<ShrineBenefit> benefits,
            ref ShrineMarkers markers)
        {
            if (costs != null)
                for (int i = 0; i < costs.Count; i++)
                {
                    ShrineCost cost = costs[i];
                    if (cost == null) continue;
                    if (i == 0) markers.costKind = (int)cost.costType;
                    if (cost.costType == ShrineCost.CostType.CURRENT_GUN) markers.costIsCurrentGun = true;
                    if (cost.costType == ShrineCost.CostType.STATS && cost.statMods != null
                        && cost.statMods.Length > 0
                        && cost.statMods[0].statToBoost == PlayerStats.StatType.Health)
                        markers.costIsHealthStat = true;
                }
            if (benefits != null)
            {
                if (benefits.Count == 1 && benefits[0] != null) markers.benefitKind = (int)benefits[0].benefitType;
                for (int i = 0; i < benefits.Count; i++)
                {
                    ShrineBenefit benefit = benefits[i];
                    if (benefit == null) continue;
                    switch (benefit.benefitType)
                    {
                        case ShrineBenefit.BenefitType.SPAWN_CHEST: markers.hasSpawnChestBenefit = true; break;
                        case ShrineBenefit.BenefitType.COMPANION: markers.hasCompanionBenefit = true; break;
                        case ShrineBenefit.BenefitType.HEALTH: markers.benefitIsHealth = true; break;
                        case ShrineBenefit.BenefitType.AMMO_PERCENTAGE: markers.benefitIsAmmoPercent = true; break;
                        case ShrineBenefit.BenefitType.ARMOR: markers.benefitIsArmor = true; break;
                        case ShrineBenefit.BenefitType.STATS:
                            markers.benefitIsStats = true;
                            if (benefit.statMods != null)
                                foreach (StatModifier modifier in benefit.statMods)
                                    if (modifier.statToBoost == PlayerStats.StatType.Curse)
                                        markers.benefitIsCurse = true;
                            break;
                    }
                }
            }
        }

        private Component FindShrine(int id)
        {
            if (id <= 0) return null;
            Component cached;
            if (shrineIndex.TryGetValue(id, out cached))
            {
                if (cached != null && cached.gameObject.scene.isLoaded && ShrineIdOf(cached) == id) return cached;
                shrineIndex.Remove(id);
            }
            float now = Time.unscaledTime;
            if (!shrineDispatch.TryBeginScan(now)) return null;
            return ScanShrinesForId(id);
        }

        private Component ScanShrinesForId(int id)
        {
            shrineIndex.Clear();
            IndexSceneShrines(Resources.FindObjectsOfTypeAll<AdvancedShrineController>());
            IndexSceneShrines(Resources.FindObjectsOfTypeAll<ShrineController>());
            IndexSceneShrines(Resources.FindObjectsOfTypeAll<BeholsterShrineController>());
            IndexSceneShrines(Resources.FindObjectsOfTypeAll<ChallengeShrineController>());
            Component found;
            return shrineIndex.TryGetValue(id, out found) ? found : null;
        }

        private void IndexSceneShrines(Component[] components)
        {
            foreach (Component component in components)
            {
                if (component == null || !component.gameObject.scene.IsValid() || !component.gameObject.scene.isLoaded) continue;
                int id = ShrineIdOf(component);
                if (id <= 0) continue;
                Component current;
                if (shrineIndex.TryGetValue(id, out current))
                {
                    if (!current.gameObject.activeInHierarchy && component.gameObject.activeInHierarchy) shrineIndex[id] = component;
                }
                else if (shrineIndex.Count < ShrineIndexCapacity) shrineIndex.Add(id, component);
            }
        }

        // ------------------------------------------------------------------ 客户端：上行
        private bool RequestShrineConsumption(Component shrine, PlayerController player, ShrineKind kind, bool hostRoll = false)
        {
            ShrineLease lease = CaptureShrineLease(null);
            if (!IsClient || shrine == null || player == null || !ShrineLeaseCurrent(lease)) return false;
            int id = ShrineIdOf(shrine);
            if (id <= 0) return false;
            if (!hostRoll)
            {
                foreach (PendingShrineInteraction existing in pendingShrineUses.Values)
                    if (ReferenceEquals(existing.shrine, shrine) && !existing.cancelled)
                        return PendingShrineCurrent(existing) && !existing.failed;
                foreach (PendingShrineInteraction retired in retiredShrineSettlements.Values)
                    if (ReferenceEquals(retired.shrine, shrine)) return false;
            }
            if (pendingShrineUses.Count + retiredShrineSettlements.Count >= PendingLocalShrineCapacity) return false;
            uint txn = NextShrineTxn();
            if (txn == 0) return false;
            PendingShrineInteraction pending = new PendingShrineInteraction { shrineId = id, txn = txn,
                shrine = shrine, player = player, kind = kind, lease = lease, admitting = true, hostRoll = hostRoll,
                firstSentAt = Time.unscaledTime, nextRetryAt = Time.unscaledTime + ShrineRequestRetryInterval };
            pendingShrineUses.Add(txn, pending);
            if (!hostRoll) HoldShrineConversation(shrine, pending);
            try
            {
                pending.requiresPaymentGun = ShrineRequiresPaymentGun(shrine);
                pending.paymentGun = pending.requiresPaymentGun ? player.CurrentGun : null;
                pending.donationSlot = kind == ShrineKind.Beholster ? BeholsterDonationSlot(shrine, player) : (byte)0;
                bool gateFailed = ShrineLocalGateFailed(shrine, player)
                    || (kind == ShrineKind.Beholster && pending.donationSlot == 0);
                if (gateFailed || !PendingShrineCurrent(pending) || shrine == null || ShrineIdOf(shrine) != id
                    || (pending.requiresPaymentGun && !ReferenceEquals(pending.paymentGun, player.CurrentGun)))
                {
                    if (gateFailed) shrinesState.shrineGateFailures++;
                    RemovePendingShrine(pending, true);
                    return false;
                }
                byte flags = (byte)((pending.donationSlot & 0x07) << ShrineRules.UseFlagDonationShift);
                if (hostRoll) flags |= ShrineRules.UseFlagHostRollRequested;
                Vector3 at = shrine.transform.position;
                pending.packet = ShrineRules.BuildUse(ProtocolRevision, (byte)lease.localSlot, id, txn, at.x, at.y,
                    ShrineRules.UseEffectRequested, flags, lease.localBinding);
            }
            catch (Exception error)
            {
                RemovePendingShrine(pending, true);
                LogBoth("Shrine admission rejected: " + error.Message);
                return false;
            }
            finally { pending.admitting = false; }
            pending.attempts = 1;
            TrySendWorldPacketToPeer(pending.packet, lease.host);
            shrinesState.shrineRequestsSent++;
            return PendingShrineCurrent(pending);
        }

        // Blank 神龛：请主机掷点（本端不掷、不推概率）。
        private bool RequestBlankShrineRoll(AdvancedShrineController shrine)
        {
            return shrine != null && shrine.IsBlankShrine
                && RequestShrineConsumption(shrine, GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null,
                    ShrineKind.Blank, true);
        }

        // phase 2：本端原生体已经算出世界物件（被捕获拦下），请主机回放给全体。
        private void RequestShrineOutcome(PendingShrineInteraction pending)
        {
            if (!PendingShrineCurrent(pending)) return;
            uint mode = pending.failed ? ShrineRules.UseFailed
                : pending.cancelled ? ShrineRules.UseCancelled : ShrineRules.UseOutcomeRequested;
            ShrineOutcome outcome = pending.failed || pending.cancelled ? ShrineOutcome.None : pending.outcome;
            IntVector2 cell = outcome == ShrineOutcome.None ? IntVector2.Zero : pending.outcomeCell;
            pending.packet = ShrineRules.BuildUse(ProtocolRevision, (byte)pending.lease.localSlot, pending.shrineId,
                pending.txn, cell.x, cell.y, mode, (byte)outcome, pending.lease.localBinding);
            pending.nextRetryAt = Time.unscaledTime;
        }

        // 发起端自己的原生成本门禁（照原生入口调用，不复制逻辑）：普通 Advanced 家族的
        // `CheckCosts(interactor)`（`AdvancedShrineController.cs:118-129`）就是原版的"够不够"判据。
        // Dice/Hero/HealthArmorSwap 三支自己处理成本（`:210-345`），此处不判（判了反而与原生不同）。
        private static bool ShrineLocalGateFailed(Component shrine, PlayerController player)
        {
            if (player == null) return true;
            ShrineController simple = shrine as ShrineController;
            if (simple != null && simple.takesCurrentGun)
                return player.CurrentGun == null || !player.CurrentGun.CanActuallyBeDropped(player);
            BeholsterShrineController beholster = shrine as BeholsterShrineController;
            if (beholster != null)
            {
                MethodInfo canUse = AccessTools.Method(typeof(BeholsterShrineController), "CheckCanBeUsed",
                    new Type[] { typeof(PlayerController) });
                return canUse == null || !Equals(canUse.Invoke(beholster, new object[] { player }), true);
            }
            AdvancedShrineController advanced = shrine as AdvancedShrineController;
            if (advanced == null) return false;
            if (advanced.IsRNGShrine || advanced.IsLegendaryHeroShrine || advanced.IsHealthArmorSwapShrine) return false;
            MethodInfo checkCosts = AccessTools.Method(typeof(AdvancedShrineController), "CheckCosts",
                new Type[] { typeof(PlayerController) });
            if (checkCosts == null) return true;
            object result = checkCosts.Invoke(advanced, new object[] { player });
            return result is bool && !(bool)result;
        }

        private static bool ShrineRequiresPaymentGun(Component shrine)
        {
            ShrineController simple = shrine as ShrineController;
            if (simple != null) return simple.takesCurrentGun;
            if (shrine is BeholsterShrineController) return true;
            AdvancedShrineController advanced = shrine as AdvancedShrineController;
            if (advanced != null && advanced.Costs != null)
                foreach (ShrineCost cost in advanced.Costs)
                    if (cost != null && cost.costType == ShrineCost.CostType.CURRENT_GUN) return true;
            return false;
        }

        // Beholster 上交槽位：本端手持枪命中实例的 Gun0xID 时给出槽位号（1..6）。
        private static byte BeholsterDonationSlot(Component shrine, PlayerController player)
        {
            BeholsterShrineController beholster = shrine as BeholsterShrineController;
            if (beholster == null || player == null || player.CurrentGun == null) return 0;
            int id = player.CurrentGun.PickupObjectId;
            if (id == beholster.Gun01ID) return 1;
            if (id == beholster.Gun02ID) return 2;
            if (id == beholster.Gun03ID) return 3;
            if (id == beholster.Gun04ID) return 4;
            if (id == beholster.Gun05ID) return 5;
            if (id == beholster.Gun06ID) return 6;
            return 0;
        }

        // ------------------------------------------------------------------ 主机：裁决
        private void HandleShrineUsePacket(byte[] packet, Peer connection)
        {
            if (IsClient || !hosting || connection == null || connection.assignedSlot <= 0) return;
            ShrineUseFields fields;
            if (!ShrineRules.ReadUse(packet, ProtocolRevision, out fields)) return;
            ShrineLease lease = CaptureShrineLease(connection);
            if (fields.senderSlot != connection.assignedSlot || fields.requesterBinding != currentEnvelopeBinding
                || fields.requesterBinding != lease.ownerBinding || !ShrineLeaseCurrent(lease)
                || (fields.decision & (ShrineRules.UseOutcomeRelay | ShrineRules.UseOutcomeHostDecided)) != 0)
            {
                shrinesState.shrineRequestsDropped++;
                return;
            }
            if (pendingHostShrineUses.Count >= PendingHostShrineCapacity)
            {
                // 满了就丢：客户端的重发循环会再来一次（既不给假裁决、也不占队列）。
                shrinesState.shrineRequestsDropped++;
                return;
            }
            PendingHostShrineUse pending = new PendingHostShrineUse();
            pending.packet = (byte[])packet.Clone();
            pending.lease = lease;
            pending.slot = connection.assignedSlot;
            pending.floor = hostFloorCounter;
            pending.epoch = sessionEpoch;
            pending.connectionGeneration = connection.connectionGeneration;
            pending.source = connection.handle;
            pending.receivedAt = Time.unscaledTime;
            pendingHostShrineUses.Enqueue(pending);
            if (pendingHostShrineUses.Count > shrinesState.shrineHostQueueMax) shrinesState.shrineHostQueueMax = pendingHostShrineUses.Count;
        }

        private void TickHostShrineUses()
        {
            if (shrineHostTickActive || shrineReplayActive || shrineNativeInvocation != null) return;
            if (!shrineTickActive) shrineDispatch.BeginTick();
            shrineHostTickActive = true;
            try
            {
                TrackShrineFloor();
                int budget = HostShrineUsesPerFrame;
                while (budget > 0 && pendingHostShrineUses.Count > 0)
                {
                    budget--;
                    PendingHostShrineUse pending = pendingHostShrineUses.Dequeue();
                    if (!ShrineLeaseCurrent(pending.lease) || pending.floor != hostFloorCounter
                        || pending.epoch != sessionEpoch || Time.unscaledTime < pending.receivedAt
                        || Time.unscaledTime - pending.receivedAt >= ShrineRequestTotalTimeout) continue;
                    try { DecideShrineUse(pending); }
                    catch (Exception e) { LogBoth("Shrine decide failed: " + e.Message); }
                }
            }
            finally { shrineHostTickActive = false; }
        }

        private void DecideShrineUse(PendingHostShrineUse pending)
        {
            ShrineUseFields fields;
            if (!ShrineLeaseCurrent(pending.lease) || !ShrineRules.ReadUse(pending.packet, ProtocolRevision, out fields)) return;
            ShrineUseKind kind = fields.decision == ShrineRules.UseEffectRequested ? ShrineUseKind.Consumption
                : fields.decision == ShrineRules.UseOutcomeRequested ? ShrineUseKind.OutcomeRequest
                : fields.decision == ShrineRules.UseCancelled ? ShrineUseKind.Cancel : ShrineUseKind.Failure;
            ShrineTransactionKey key = new ShrineTransactionKey(fields.shrineId, pending.slot, fields.requesterBinding, fields.txn);
            ShrineAuthorityTransaction transaction;
            bool exists = shrineTransactions.TryGetValue(key, out transaction);
            if (!exists && kind != ShrineUseKind.Consumption && !shrineLedger.HasTransaction(key)
                && pending.lease.ownerParticipant != Guid.Empty)
            {
                foreach (ShrineAuthorityTransaction candidate in shrineTransactions.Values)
                {
                    if (candidate.request.donationSlot == 0 || candidate.request.txn != fields.txn
                        || candidate.request.shrineId != fields.shrineId || candidate.request.requesterSlot != pending.slot
                        || candidate.lease.ownerParticipant != pending.lease.ownerParticipant) continue;
                    if (transaction != null) return;
                    transaction = candidate;
                }
                if (transaction != null)
                {
                    exists = true;
                    key = ShrineUseLedger.KeyOf(transaction.request);
                }
            }
            if (exists && !RenewShrineAuthorityTransaction(transaction, pending.lease)) return;
            if (exists && transaction.nativeAttempted && transaction.failed)
            {
                ShrineUseRequest failed = transaction.request;
                failed.kind = ShrineUseKind.Failure;
                shrineLedger.Decide(failed);
            }
            Component shrine = exists ? transaction.shrine : kind == ShrineUseKind.Consumption ? FindShrine(fields.shrineId) : null;
            if (!exists && kind == ShrineUseKind.Consumption && !UseShrineAuthority(shrine)) return;
            ShrineKind shrineKind = shrine != null ? ShrineRules.Classify(ShrineMarkersOf(shrine)) : ShrineKind.Unknown;
            ShrineRule rule = ShrineRules.RuleOf(shrineKind);
            bool hostRoll = (fields.flags & ShrineRules.UseFlagHostRollRequested) != 0;
            ShrineUseRequest request = MakeShrineReservation(shrine, shrineKind, fields.shrineId, fields.txn,
                pending.slot, key.binding, hostRoll, ShrineRules.DonationSlotOf(fields.flags));
            request.kind = kind;
            bool inBlankRoom = hostRoll && shrine != null
                && ShrineRequesterInSameRoom(pending.slot, shrine.transform.position);
            request.inRange = shrine != null && (inBlankRoom || ShrineRequesterInRange(pending.slot, shrine.transform.position));
            AdvancedShrineController advanced = shrine as AdvancedShrineController;
            request.gateFailed = (fields.flags & ShrineRules.UseFlagGateFailed) != 0
                || (hostRoll != (advanced != null && advanced.IsBlankShrine))
                || (shrine is BeholsterShrineController && request.donationSlot == 0)
                || (request.donationSlot != 0 && !(shrine is BeholsterShrineController));
            request.outcome = (ShrineOutcome)ShrineRules.OutcomeOf(fields.flags);
            if (kind == ShrineUseKind.OutcomeRequest)
            {
                request.cellX = (int)fields.x; request.cellY = (int)fields.y;
                if (!exists || shrine == null
                    || (request.outcome != ShrineOutcome.None && !ReferenceEquals(
                        shrine.transform.position.GetAbsoluteRoom(), new Vector2(fields.x, fields.y).GetAbsoluteRoom())))
                    return;
            }
            if (!exists && kind != ShrineUseKind.Consumption && kind != ShrineUseKind.Cancel) return;
            if (!exists && shrineTransactions.Count >= ShrineUseLedger.MaxVerdicts) return;
            SharedShrineKeys keys;
            if (sharedKeyShrines.TryGetValue(key, out keys) && keys.random && !keys.received
                && kind == ShrineUseKind.OutcomeRequest && !rule.hostExecutes) return;
            ShrineDecision decision = shrineLedger.Decide(request, Time.unscaledTime);
            if (!exists && decision.verdict == ShrineVerdict.Reserved && SharedKeysActive
                && !BeginSharedShrineKeys(key, shrine, out keys))
            {
                ShrineUseRequest cancel = request;
                cancel.kind = ShrineUseKind.Cancel;
                decision = shrineLedger.Decide(cancel);
            }
            if (!exists)
            {
                transaction = new ShrineAuthorityTransaction { request = request, shrine = shrine,
                    lease = pending.lease, player = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null };
                if (decision.verdict == ShrineVerdict.Reserved) shrineTransactions.Add(key, transaction);
            }
            if (decision.verdict == ShrineVerdict.Reserved && kind == ShrineUseKind.Consumption
                && !decision.duplicate && (hostRoll || rule.hostExecutes))
            {
                transaction.nativeAttempted = true;
                bool costRejected;
                bool ran;
                shrineRollContext.BindForNative(keys);
                try
                {
                    ran = InvokeReservedShrineNative(shrine, transaction.player, transaction.lease,
                        hostRoll, hostRoll || rule.worldObjectBenefit, out transaction.outcome, out transaction.cell, out costRejected);
                }
                finally { shrineRollContext.Clear(); }
                transaction.failed = !ran || !ShrineLeaseCurrent(transaction.lease);
                if (!ShrineLeaseCurrent(transaction.lease)) return;
                transaction.nativeSucceeded = ran && !costRejected;
                ShrineUseRequest completion = request;
                completion.kind = !ran ? ShrineUseKind.Failure
                    : costRejected ? ShrineUseKind.Cancel : ShrineUseKind.OutcomeRequest;
                completion.outcome = transaction.outcome;
                completion.cellX = transaction.cell.x; completion.cellY = transaction.cell.y;
                decision = shrineLedger.Decide(completion);
                if (transaction.nativeSucceeded) shrineDispatch.RecordEffect();
            }
            else if (kind == ShrineUseKind.OutcomeRequest && decision.verdict == ShrineVerdict.Granted && !decision.duplicate)
            {
                transaction.outcome = request.outcome;
                transaction.cell = new IntVector2(request.cellX, request.cellY);
            }
            if (decision.duplicate) shrineRequestsDuplicate++;
            if (decision.verdict == ShrineVerdict.Granted) shrinesState.shrineRequestsGranted++;
            else if (decision.verdict == ShrineVerdict.Spent) shrinesState.shrineRequestsSpent++;
            else if (decision.verdict == ShrineVerdict.Rejected || decision.verdict == ShrineVerdict.Failed) shrinesState.shrineRequestsRejected++;
            if (decision.verdict != ShrineVerdict.Reserved)
                FinishSharedShrineKeys(key, decision.verdict == ShrineVerdict.Granted);
            PublishShrineDecision(transaction, decision, pending.source, true);
        }

        private bool ShrineRequesterInRange(int slot, Vector2 position)
        {
            Peer remote;
            if (!remotePlayers.TryGetValue(slot, out remote) || !remote.hasPos) return false;
            float age = Time.unscaledTime - remote.poseUpdatedAt;
            if (float.IsNaN(age) || float.IsInfinity(age) || age < 0 || age > ShrinePoseMaxAge) return false;
            return ((Vector2)remote.netPos - position).sqrMagnitude <= ShrineInteractRangeSq;
        }

        private bool ShrineRequesterInSameRoom(int slot, Vector2 position)
        {
            Peer remote;
            if (!remotePlayers.TryGetValue(slot, out remote) || !remote.hasPos) return false;
            float age = Time.unscaledTime - remote.poseUpdatedAt;
            if (float.IsNaN(age) || float.IsInfinity(age) || age < 0 || age > ShrinePoseMaxAge) return false;
            if (((Vector2)remote.netPos - position).sqrMagnitude > 45f * 45f) return false;
            RoomHandler shrineRoom = position.GetAbsoluteRoom();
            return shrineRoom != null && ReferenceEquals(shrineRoom, ((Vector2)remote.netPos).GetAbsoluteRoom());
        }

        // ------------------------------------------------------------------ 客户端：下行
        private void HandleShrineStatePacket(byte[] data)
        {
            ShrineLease lease;
            ShrineStateFields fields;
            if (!TryShrineHostLease(out lease) || !ShrineRules.ReadState(data, ProtocolRevision, out fields)) return;
            if (configuredShrineAuthority && fields.donationRevision > shrineLedger.beholsterDonationRevision)
            {
                shrineLedger.beholsterDonationMask = fields.donationMask;
                shrineLedger.beholsterDonationRevision = fields.donationRevision;
                shrineLedger.beholsterCompletedRevision = fields.donationCompletedRevision;
                shrineDispatch.InvalidateVisuals();
            }
            if (fields.verdict == ShrineVerdict.Recipe) return;
            bool repeat = fields.txn == ShrineRepeatTxn;
            if (!repeat && !ShrineResultOwnerCurrent(fields.requesterSlot, fields.requesterBinding)) return;
            if (!repeat && fields.requesterSlot != mySlot)
            {
                Peer owner;
                if (!remotePlayers.TryGetValue(fields.requesterSlot, out owner)) return;
                lease = CaptureShrineLease(owner);
                if (!ShrineLeaseCurrent(lease)) return;
            }
            ShrineTransactionKey key = new ShrineTransactionKey(fields.shrineId, fields.requesterSlot,
                fields.requesterBinding, fields.txn);
            PendingShrineInteraction pending;
            if (!pendingShrineUses.TryGetValue(fields.txn, out pending) || pending.shrineId != fields.shrineId
                || pending.lease.localSlot != fields.requesterSlot || pending.lease.localBinding != fields.requesterBinding
                || !PendingShrineCurrent(pending)) pending = null;
            if (fields.verdict == ShrineVerdict.Reserved)
            {
                if (pending == null || pending.cancelled || pending.failed || pending.committed) return;
                pending.granted = true;
                pending.grantedAt = Time.unscaledTime;
                pending.donationMask = fields.donationMask;
                return;
            }
            if (fields.verdict == ShrineVerdict.Rejected || fields.verdict == ShrineVerdict.Failed)
            {
                if (pending == null || pending.committed) return;
                if (pending.effectStarted || fields.verdict == ShrineVerdict.Failed)
                {
                    pending.failed = true;
                    pending.packet = null;
                }
                else
                {
                    pending.cancelled = true;
                    RemovePendingShrine(pending, true);
                }
                return;
            }
            ShrineAcceptedState accepted;
            if (TryAcceptedShrineState(key, out accepted) && accepted.flags != fields.flags) return;
            if (pending != null && fields.verdict == ShrineVerdict.Granted)
            {
                bool hostEffect = pending.hostRoll || ShrineRules.RuleOf(pending.kind).hostExecutes;
                if (hostEffect && pending.settlementOnly && pending.cancelled && !pending.failed)
                {
                    pending.cancelled = false;
                    pending.effectStarted = pending.effectDone = true;
                }
                if (pending.cancelled || pending.failed || (!hostEffect && !pending.effectDone)
                    || (!hostEffect && (byte)pending.outcome != ShrineRules.StateOutcomeOf(fields.flags))) return;
                pending.committed = true;
                pending.granted = true;
                pending.stateFlags = fields.flags;
                pending.expectRelay = ShrineRules.StateRelayPending(fields.flags);
            }
            else if (pending != null && fields.verdict == ShrineVerdict.Spent)
            {
                if (pending.effectStarted) { pending.failed = true; return; }
                pending.cancelled = true;
                RemovePendingShrine(pending, true);
            }
            if (accepted == null)
            {
                int count = repeat ? repeatedShrineStates.Count : acceptedShrineStates.Count;
                if (count >= ShrineUseLedger.MaxVerdicts) { shrinesState.shrineReplaysDropped++; return; }
                accepted = NewShrineAcceptedState(key, fields.flags, lease, fields.verdict);
                accepted.donationEvent = fields.verdict == ShrineVerdict.Granted;
                accepted.donationRevision = fields.donationRevision;
                if (repeat) repeatedShrineStates.Add(key.shrineId, accepted);
                else acceptedShrineStates.Add(key, accepted);
            }
            EnqueueShrineReplay(key, fields.flags, false, IntVector2.Zero, ShrineOutcome.None, lease);
        }

        private void HandleShrineUseRelayPacket(byte[] data)
        {
            ShrineLease lease;
            ShrineUseFields fields;
            if (!TryShrineHostLease(out lease) || !ShrineRules.ReadUse(data, ProtocolRevision, out fields)
                || fields.decision != (ShrineRules.UseOutcomeRelay | ShrineRules.UseOutcomeHostDecided)) return;
            ShrineTransactionKey key = new ShrineTransactionKey(fields.shrineId, fields.senderSlot,
                fields.requesterBinding, fields.txn);
            ShrineAcceptedState state;
            if (!acceptedShrineStates.TryGetValue(key, out state))
            {
                if (acceptedShrineStates.Count >= ShrineUseLedger.MaxVerdicts) return;
                state = NewShrineAcceptedState(key, fields.chest.stateFlags,
                    lease, ShrineVerdict.Granted);
                acceptedShrineStates.Add(key, state);
            }
            if (state.flags != fields.chest.stateFlags) return;
            if (state.outcomeReplay != null)
            {
                if (state.outcomeReplay.done) NoteShrineReplayDone(state.outcomeReplay);
                else QueueShrineReplay(RenewShrineReplay(ReopenShrineReplay(state.outcomeReplay)));
                return;
            }
            ShrineReplayEntry entry = new ShrineReplayEntry { key = key, shrineId = key.shrineId,
                txn = key.txn, accepted = state, stateFlags = state.flags, lease = lease, spawn = true,
                outcome = (ShrineOutcome)ShrineRules.OutcomeOf(fields.flags),
                cell = new IntVector2((int)fields.x, (int)fields.y), chestResult = fields.chest,
                queuedAt = Time.unscaledTime };
            state.outcomeReplay = entry;
            QueueShrineReplay(entry);
        }

        // ------------------------------------------------------------------ 重放
        private bool EnqueueShrineReplay(ShrineTransactionKey key, byte stateFlags, bool spawn, IntVector2 cell,
            ShrineOutcome outcome, ShrineLease lease)
        {
            if (!ShrineLeaseCurrent(lease)) return false;
            ShrineAcceptedState accepted;
            if (!TryAcceptedShrineState(key, out accepted) || accepted.flags != stateFlags
                || !ShrineSettlementIdentityCurrent(accepted.lease, lease)) return false;
            ShrineReplayEntry entry = spawn ? accepted.outcomeReplay : accepted.stateReplay;
            if (entry != null)
            {
                if (entry.outcome != outcome || entry.cell.x != cell.x || entry.cell.y != cell.y) return false;
                if (entry.done) { NoteShrineReplayDone(entry); return true; }
                QueueShrineReplay(RenewShrineReplay(ReopenShrineReplay(entry)));
                return !entry.failed;
            }
            entry = new ShrineReplayEntry();
            entry.key = key;
            entry.lease = lease;
            entry.accepted = accepted;
            entry.shrineId = key.shrineId;
            entry.stateFlags = stateFlags;
            entry.txn = key.txn;
            entry.spawn = spawn;
            entry.cell = cell;
            entry.outcome = outcome;
            entry.queuedAt = Time.unscaledTime;
            // The immutable first result survives active-queue backpressure, even before it can be scheduled.
            if (spawn) accepted.outcomeReplay = entry; else accepted.stateReplay = entry;
            QueueShrineReplay(entry);
            return true;
        }

        // 收包泵只入队，这里按帧预算放行（一笔/帧）。
        private void DrainShrineReplays()
        {
            if (shrineReplayActive || shrineNativeInvocation != null) return;
            shrineReplayActive = true;
            try
            {
                RefillShrineReplays();
                int budget = ShrineReplaysPerTick;
                while (budget > 0 && pendingShrineReplays.Count > 0)
                {
                    ShrineReplayEntry entry = pendingShrineReplays[0];
                    pendingShrineReplays.RemoveAt(0);
                    entry.queued = false;
                    if (!ShrineReplayDue(entry) || !ShrineLeaseCurrent(entry.lease)) continue;
                    budget--;
                    try
                    {
                        bool done = entry.spawn ? ReplayShrineOutcome(entry) : ApplyShrineStateReplay(entry);
                        entry.done = done && ShrineLeaseCurrent(entry.lease);
                        if (entry.done) NoteShrineReplayDone(entry);
                        else if (entry.attempted) entry.failed = true;
                        // Missing dependencies rejoin through the bounded round-robin refill, not a permanent queue slot.
                    }
                    catch (Exception e)
                    {
                        entry.failed = entry.attempted;
                        LogBoth("Shrine replay failed: " + e.Message);
                    }
                    if (!entry.done && !entry.failed && !entry.attempted)
                    {
                        entry.retryDelay = entry.retryDelay == 0f ? 0.25f : Math.Min(2f, entry.retryDelay * 2f);
                        entry.nextAttemptAt = Time.unscaledTime + entry.retryDelay;
                    }
                }
                RefillShrineReplays();
            }
            finally { shrineReplayActive = false; }
        }

        private void NoteShrineReplayDone(ShrineReplayEntry entry)
        {
            PendingShrineInteraction pending;
            if (!pendingShrineUses.TryGetValue(entry.key.txn, out pending) || !PendingShrineCurrent(pending)
                || pending.shrineId != entry.key.shrineId || pending.lease.localSlot != entry.key.slot
                || pending.lease.localBinding != entry.key.binding || !pending.committed) return;
            if (entry.spawn) pending.relayReceived = true; else pending.stateApplied = true;
            if (pending.effectDone && pending.stateApplied && (!pending.expectRelay || pending.relayReceived))
                RemovePendingShrine(pending, false);
        }

        // 各端"按原生入口重放用掉"：只动本端那一份实例的**门禁与表现**（原生字段 + 小地图图标），
        // 不再跑收益（收益只在交互者那一端跑过一次）。
        private bool ApplyShrineConsumedLocally(int shrineId, byte stateFlags, Component exactShrine = null,
            ShrineLease lease = null, bool mirrorDonation = true)
        {
            if (lease == null) lease = CaptureShrineLease(null);
            if (!ShrineLeaseCurrent(lease)) return false;
            Component shrine = ReferenceEquals(exactShrine, null) ? FindShrine(shrineId) : exactShrine;
            if (shrine == null || ShrineIdOf(shrine) != shrineId) return false;
            if ((mirrorDonation && !ApplyShrineDonation(stateFlags)) || !ShrineLeaseCurrent(lease)) return false;
            BeholsterShrineController beholster = shrine as BeholsterShrineController;
            if (beholster != null && mirrorDonation && (stateFlags & ShrineRules.StateFlagSpent) == 0)
                InvokeNoArg(beholster, typeof(BeholsterShrineController), "UpdateSpriteVisibility");
            if ((stateFlags & ShrineRules.StateFlagSpent) == 0) return true;
            try
            {
                AdvancedShrineController advanced = shrine as AdvancedShrineController;
                if (advanced != null)
                {
                    advanced.CanBeReused = false;
                    SetShrineUseCount(advanced, 100);
                    InvokeNoArg(advanced, typeof(AdvancedShrineController), "GetRidOfMinimapIcon");
                    return ShrineLeaseCurrent(lease);
                }
                ShrineController simple = shrine as ShrineController;
                if (simple != null)
                {
                    SetShrineUseCount(simple, 100);
                    InvokeNoArg(simple, typeof(ShrineController), "GetRidOfMinimapIcon");
                    if (!ShrineLeaseCurrent(lease)) return false;
                    RoomHandler room = ShrineParentRoomField != null
                        ? ShrineParentRoomField.GetValue(simple) as RoomHandler : null;
                    if (room != null) room.DeregisterInteractable(simple);
                    return ShrineLeaseCurrent(lease);
                }
                ChallengeShrineController challenge = shrine as ChallengeShrineController;
                if (challenge != null)
                {
                    SetShrineUseCount(challenge, 100);
                    InvokeNoArg(challenge, typeof(ChallengeShrineController), "GetRidOfMinimapIcon");
                    if (!ShrineLeaseCurrent(lease)) return false;
                    RoomHandler room = ChallengeParentRoomField != null
                        ? ChallengeParentRoomField.GetValue(challenge) as RoomHandler : null;
                    if (room != null) room.DeregisterInteractable(challenge);
                    return ShrineLeaseCurrent(lease);
                }
                if (beholster != null)
                {
                    SetShrineUseCount(beholster, 100);
                    if (mirrorDonation)
                    {
                        IEnumerator routine = (IEnumerator)AccessTools.Method(typeof(BeholsterShrineController),
                            "HandleShrineCompletionVisuals").Invoke(beholster, null);
                        beholster.StartCoroutine(routine);
                    }
                }
                return ShrineLeaseCurrent(lease);
            }
            catch (Exception e) { LogBoth("Shrine consume replay failed: " + e.Message); return false; }
        }

        private static void InvokeNoArg(object target, Type type, string method)
        {
            MethodInfo info = AccessTools.Method(type, method, Type.EmptyTypes);
            if (info != null) info.Invoke(target, null);
        }

        // Beholster 上交位的**原生标志镜像**：主机是掩码的真源，各端把"这一次生效的槽位"置进自己的
        // `GameStatsManager`（`GungeonFlags.SHRINE_BEHOLSTER_GUN_01..06`，`GungeonFlags.cs:268-273`），
        // 让 `NeedsGun`/`UpdateSpriteVisibility`（`BeholsterShrineController.cs:79-103,144-166`）四端一致。
        private bool ApplyShrineDonation(byte stateFlags)
        {
            byte slot = ShrineRules.StateDonationSlotOf(stateFlags);
            if (slot < 1 || slot > ShrineRules.DonationSlotCount) return true;
            if (!GameStatsManager.HasInstance) return false;
            try
            {
                GameStatsManager.Instance.SetFlag(BeholsterFlagForSlot(slot), true);
                shrinesState.shrineDonationsMirrored++;
                return true;
            }
            catch (Exception e) { LogBoth("Beholster flag mirror failed: " + e.Message); return false; }
        }

        private static GungeonFlags BeholsterFlagForSlot(byte slot)
        {
            switch (slot)
            {
                case 1: return GungeonFlags.SHRINE_BEHOLSTER_GUN_01;
                case 2: return GungeonFlags.SHRINE_BEHOLSTER_GUN_02;
                case 3: return GungeonFlags.SHRINE_BEHOLSTER_GUN_03;
                case 4: return GungeonFlags.SHRINE_BEHOLSTER_GUN_04;
                case 5: return GungeonFlags.SHRINE_BEHOLSTER_GUN_05;
                default: return GungeonFlags.SHRINE_BEHOLSTER_GUN_06;
            }
        }

        private void InitializeBeholsterRecipe()
        {
            if (!configuredShrineAuthority) return;
            ApplyRestoredShrineMeta();
            if (IsClient || shrineLedger.beholsterDonationRevision != 0 || !GameStatsManager.HasInstance) return;
            for (byte slot = 1; slot <= ShrineRules.DonationSlotCount; slot++)
                if (GameStatsManager.Instance.m_flags.Contains(BeholsterFlagForSlot(slot)))
                    shrineLedger.beholsterDonationMask |= (byte)(1 << (slot - 1));
            shrineLedger.beholsterDonationRevision = 1;
            shrineDispatch.InvalidateVisuals();
        }

        public static bool BeholsterRecipeReadyPrefix(ref bool __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !configuredShrineAuthority || !plugin.ShrineAuthorityOn()) return true;
            plugin.InitializeBeholsterRecipe();
            if (plugin.shrineLedger.beholsterDonationRevision != 0) return true;
            __result = false;
            return false;
        }

        public static bool BeholsterReadFlag(GameStatsManager stats, GungeonFlags flag, BeholsterShrineController shrine)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !configuredShrineAuthority || !plugin.ShrineAuthorityOn()) return stats.GetFlag(flag);
            plugin.InitializeBeholsterRecipe();
            byte mask;
            if (!plugin.beholsterCompletionMasks.TryGetValue(shrine, out mask))
            {
                ShrineNativeInvocation invocation = plugin.shrineNativeInvocation;
                mask = invocation != null && ReferenceEquals(invocation.shrine, shrine)
                    ? invocation.donationMask : plugin.shrineLedger.beholsterDonationMask;
            }
            return (mask & (1 << ((int)flag - (int)GungeonFlags.SHRINE_BEHOLSTER_GUN_01))) != 0;
        }

        public static void BeholsterCompletionPostfix(BeholsterShrineController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && configuredShrineAuthority && plugin.ShrineAuthorityOn())
            {
                plugin.beholsterCompletionMasks[__instance] = ShrineMeta.DonationMaskAll;
                InvokeNoArg(__instance, typeof(BeholsterShrineController), "UpdateSpriteVisibility");
            }
        }

        public static void BeholsterClearFlag(GameStatsManager stats, GungeonFlags flag, bool value,
            BeholsterShrineController shrine)
        {
            stats.SetFlag(flag, value);
            EtgMultiplayerPlugin plugin = Instance;
            byte mask;
            if (plugin != null && plugin.beholsterCompletionMasks.TryGetValue(shrine, out mask))
                plugin.beholsterCompletionMasks[shrine] = (byte)(mask & ~(1 <<
                    ((int)flag - (int)GungeonFlags.SHRINE_BEHOLSTER_GUN_01)));
        }

        public static IEnumerable<CodeInstruction> BeholsterFlagTranspiler(IEnumerable<CodeInstruction> original,
            MethodBase __originalMethod)
        {
            bool completion = __originalMethod.DeclaringType != typeof(BeholsterShrineController);
            MethodInfo native = AccessTools.Method(typeof(GameStatsManager), completion ? "SetFlag" : "GetFlag");
            MethodInfo replacement = AccessTools.Method(typeof(EtgMultiplayerPlugin),
                completion ? "BeholsterClearFlag" : "BeholsterReadFlag");
            FieldInfo owner = completion ? Array.Find(__originalMethod.DeclaringType.GetFields(
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic),
                delegate(FieldInfo field) { return field.FieldType == typeof(BeholsterShrineController); }) : null;
            foreach (CodeInstruction instruction in original)
            {
                CodeInstruction copy = new CodeInstruction(instruction);
                if (Equals(copy.operand, native) && (copy.opcode == OpCodes.Call || copy.opcode == OpCodes.Callvirt))
                {
                    CodeInstruction load = new CodeInstruction(OpCodes.Ldarg_0);
                    load.labels.AddRange(copy.labels);
                    copy.labels.Clear();
                    yield return load;
                    if (completion) yield return new CodeInstruction(OpCodes.Ldfld, owner);
                    copy.opcode = OpCodes.Call;
                    copy.operand = replacement;
                }
                yield return copy;
            }
        }

        private bool ReplayShrineOutcome(ShrineReplayEntry entry)
        {
            if (entry.outcome == ShrineOutcome.None) return false;
            if (IsClient && entry.accepted.targetBound && !ShrineReplayTargetCurrent(entry)) return false;
            if (!IsClient && (!ShrineReplayTargetCurrent(entry)
                || !entry.accepted.stateDone || entry.accepted.stateFailed)) return false;
            ShrineReplayEntry previous;
            if (replayedShrineOutcomes.TryGetValue(entry.key, out previous))
            {
                shrinesState.shrineRelaysDeduped++;
                return previous.done && previous.outcome == entry.outcome
                    && previous.cell.x == entry.cell.x && previous.cell.y == entry.cell.y;
            }
            if (replayedShrineOutcomes.Count >= ShrineOutcomeDedupeCapacity || shrineNativeInvocation != null) return false;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.RewardManager == null) return false;
            RoomHandler room = (IsClient ? new Vector2(entry.chestResult.x, entry.chestResult.y)
                : (Vector2)entry.cell).GetAbsoluteRoom();
            if (room == null) return false;
            entry.attempted = true;
            replayedShrineOutcomes.Add(entry.key, entry);
            try
            {
                Chest chest = IsClient ? SpawnShrineChestResult(entry.chestResult, room)
                    : AuthorShrineChestResult(entry);
                if (chest == null || !ShrineLeaseCurrent(entry.lease)) { entry.failed = true; return false; }
                if (room != null)
                {
                    chest.RegisterChestOnMinimap(room);
                    if (!ShrineLeaseCurrent(entry.lease)) { entry.failed = true; return false; }
                }
                entry.done = true;
                shrinesState.shrineRelaysApplied++;
                return true;
            }
            catch (Exception e)
            {
                entry.failed = true;
                LogBoth("Shrine outcome replay quarantined: " + e.Message);
                return false;
            }
        }

        // 本地回退（设计包断言 7）：把本端那一份实例恢复成"还能用"。照原生两处回退写法：
        // `ShrineController.cs:191-192`（`m_useCount--` + `RegisterInteractable`）与
        // `AdvancedShrineController.cs:113-116`（`ResetForReuse` = `m_useCount--`）。
        private void RollbackLocalShrine(PendingShrineInteraction pending)
        {
            if (pending == null || pending.effectStarted || pending.lockReleased || !pending.conversationHeld
                || pending.shrine == null || !ShrineNativeContextCurrent(pending.lease)) return;
            pending.lockReleased = true;
            if (pending.conversation != null) return;
            if (!ShrineHeldStateCurrent(pending)) return;
            shrinesState.shrineRollbacks++;
            try
            {
                ReleaseShrineConversationLock(pending.shrine);
            }
            catch (Exception e) { LogBoth("Shrine rollback failed: " + e.Message); }
        }

        // ------------------------------------------------------------------ tick
        private void TickShrines(float dt)
        {
            if (shrineTickActive) return;
            shrineTickActive = true;
            try
            {
                shrineDispatch.BeginTick();
                TrackShrineFloor();
                if (!ShrineAuthorityOn()) return;
                InitializeBeholsterRecipe();
                RestoreShrineSettlements();
                if (!IsClient && hosting) TickHostShrineUses();
                float now = Time.unscaledTime;
                if (pendingShrineUses.Count > 0)
                {
                    List<PendingShrineInteraction> pendingSnapshot = new List<PendingShrineInteraction>(pendingShrineUses.Values);
                    foreach (PendingShrineInteraction pending in pendingSnapshot)
                    {
                        if (!PendingShrineCurrent(pending))
                        {
                            RemovePendingShrine(pending, true);
                            continue;
                        }
                        if (pending.admitting || pending.conversation != null
                            || (pending.effectStarted && !pending.effectDone && !pending.failed)) continue;
                        if (!pending.effectStarted && !pending.cancelled && !pending.failed
                            && (now < pending.firstSentAt || now - pending.firstSentAt >= ShrineRequestTotalTimeout))
                        {
                            shrinesState.shrineRequestsExpired++;
                            pending.cancelled = true;
                            RollbackLocalShrine(pending);
                            if (PendingShrineCurrent(pending)) RequestShrineOutcome(pending);
                            continue;
                        }
                        if (pending.granted && !pending.failed && !pending.cancelled && !pending.settlementOnly)
                            pending.effectQueued = true;
                    }
                    RunDeferredShrineEffects();
                    // Oldest due first keeps retries from starving newly queued completion or cancellation packets.
                    pendingSnapshot = new List<PendingShrineInteraction>(pendingShrineUses.Values);
                    pendingSnapshot.Sort(delegate(PendingShrineInteraction a, PendingShrineInteraction b)
                        { return a.nextRetryAt.CompareTo(b.nextRetryAt); });
                    int sendBudget = 4;
                    foreach (PendingShrineInteraction pending in pendingSnapshot)
                    {
                        if (sendBudget == 0) break;
                        if (!PendingShrineCurrent(pending) || pending.admitting || pending.conversation != null
                            || pending.packet == null || now < pending.nextRetryAt) continue;
                        sendBudget--;
                        pending.nextRetryAt = now + ShrineRequestRetryInterval;
                        pending.attempts++;
                        try
                        {
                            if (pending.sharedKeyReceipt != null && !pending.failed && !pending.cancelled)
                                TrySendWorldPacketToPeer(pending.sharedKeyReceipt, pending.lease.host);
                            TrySendWorldPacketToPeer(pending.packet, pending.lease.host);
                            shrinesState.shrineRequestsSent++;
                        }
                        catch (Exception error) { LogBoth("Shrine send deferred: " + error.Message); }
                    }
                }
                DrainShrineReplays();
                if (!IsClient && hosting) RefreshShrineChestDeliveries();
                if (shrineDispatch.TakeVisualRefresh())
                {
                    foreach (BeholsterShrineController shrine in UnityEngine.Object.FindObjectsOfType<BeholsterShrineController>())
                        InvokeNoArg(shrine, typeof(BeholsterShrineController), "UpdateSpriteVisibility");
                }
                if (!IsClient && hosting)
                {
                    PruneStaleShrineReservations(now);
                    if (configuredShrineAuthority && shrineLedger.beholsterDonationRevision != 0 && shrineDispatch.TryBeginRecipe(now))
                    {
                        byte[] recipe = ShrineRules.BuildState(ProtocolRevision, 0, 0, ShrineVerdict.Recipe, 0, 0, 0,
                            LocalOriginBinding(), shrineLedger.beholsterDonationMask, shrineLedger.beholsterDonationRevision,
                            shrineLedger.beholsterCompletedRevision);
                        RetainShrineDelivery(new ShrineTransactionKey(0, 0, LocalOriginBinding(), 0),
                            CaptureShrineLease(null), recipe, null, new PeerHandle(), true);
                    }
                    RepeatSpentShrineStates();
                    FlushShrineDeliveries();
                }
                if (shrinesState.shrineReadyLogged <= 0f)
                {
                    shrinesState.shrineReadyLogged = now;
                    LogBoth("Shrine authority ready | " + shrineLedger.Describe());
                }
            }
            finally { shrineTickActive = false; }
        }

        // 收益执行放在 tick（收包泵里不跑原生：照 `TickHostEnvironmentRequests` 的纪律）。
        private void RunDeferredShrineEffects()
        {
            if (pendingShrineUses.Count == 0 || shrineNativeInvocation != null || shrineReplayActive || shrineDeferredActive) return;
            shrineDeferredActive = true;
            try
            {
                int budget = HostShrineUsesPerFrame;
                List<PendingShrineInteraction> snapshot = new List<PendingShrineInteraction>(pendingShrineUses.Values);
                foreach (PendingShrineInteraction pending in snapshot)
                {
                    if (budget == 0) break;
                    if (!PendingShrineCurrent(pending) || pending.admitting || pending.conversation != null
                        || !pending.granted || !pending.effectQueued || pending.effectStarted || pending.effectDone
                        || pending.failed || pending.cancelled) continue;
                    budget--;
                    RunDeferredShrineEffect(pending);
                }
            }
            finally { shrineDeferredActive = false; }
        }

        private bool RunDeferredShrineEffect(PendingShrineInteraction pending)
        {
            if (!PendingShrineCurrent(pending)) return false;
            Component shrine = pending.shrine;
            if (shrine == null || pending.player == null || ShrineIdOf(shrine) != pending.shrineId
                || !ShrineHeldStateCurrent(pending)
                || (pending.requiresPaymentGun && !ReferenceEquals(pending.paymentGun, pending.player.CurrentGun)))
            {
                shrinesState.shrineEffectsSkipped++;
                pending.cancelled = true;
                RollbackLocalShrine(pending);
                if (PendingShrineCurrent(pending)) RequestShrineOutcome(pending);
                return false;
            }
            ShrineKind kind = ShrineRules.Classify(ShrineMarkersOf(shrine));
            ShrineRule rule = ShrineRules.RuleOf(kind);
            if (rule.hostExecutes || pending.hostRoll)
            {
                if (!pending.committed) return false;
                pending.effectStarted = true;
                pending.effectDone = true;
                return true;
            }
            try
            {
                bool gateFailed = ShrineLocalGateFailed(shrine, pending.player);
                if (!PendingShrineCurrent(pending)) return false;
                if (gateFailed || shrine == null || ShrineIdOf(shrine) != pending.shrineId
                    || !ShrineHeldStateCurrent(pending)
                    || (pending.requiresPaymentGun && !ReferenceEquals(pending.paymentGun, pending.player.CurrentGun)))
                {
                    pending.cancelled = true;
                    RollbackLocalShrine(pending);
                    if (PendingShrineCurrent(pending)) RequestShrineOutcome(pending);
                    return false;
                }
            }
            catch (Exception error)
            {
                pending.cancelled = true;
                RollbackLocalShrine(pending);
                if (PendingShrineCurrent(pending)) RequestShrineOutcome(pending);
                LogBoth("Shrine deferred admission rejected: " + error.Message);
                return false;
            }
            MethodInfo effect = AccessTools.Method(shrine.GetType(), "DoShrineEffect",
                new Type[] { typeof(PlayerController) });
            if (effect == null)
            {
                pending.cancelled = true;
                RollbackLocalShrine(pending);
                if (PendingShrineCurrent(pending)) RequestShrineOutcome(pending);
                return false;
            }
            pending.effectStarted = true;
            ShrineOutcome outcome;
            IntVector2 cell;
            bool costRejected;
            bool success;
            SharedShrineKeys keys = SharedKeysActive ? DescribeSharedShrine(shrine) : null;
            shrineRollContext.BindForNative(keys);
            try
            {
                success = InvokeReservedShrineNative(shrine, pending.player, pending.lease, false,
                    rule.worldObjectBenefit, out outcome, out cell, out costRejected, pending.donationMask);
            }
            finally { shrineRollContext.Clear(); }
            if (success && !costRejected && keys != null && keys.random && sharedKeyRun != Guid.Empty)
                pending.sharedKeyReceipt = SharedKeyWire.Encode(new SharedKeyPacket {
                    MessageCode = SharedKeyWire.Request, Phase = SharedKeyPhase.Credit,
                    Category = SharedKeyCategory.Direct, Reason = SharedKeyReason.Shrine,
                    RunId = sharedKeyRun, FloorGeneration = sharedKeyFloor, PlayerId = participantId,
                    TxId = sharedKeyTransactionIds.Allocate(), Draw = pending.txn, TargetId = pending.shrineId,
                    Cost = keys.cost, Amount = keys.reward + 1 });
            if (!PendingShrineCurrent(pending)) return false;
            if (!success)
            {
                pending.failed = true;
                RequestShrineOutcome(pending);
                return false;
            }
            if (costRejected)
            {
                pending.effectStarted = false;
                pending.cancelled = true;
                RollbackLocalShrine(pending);
                if (PendingShrineCurrent(pending)) RequestShrineOutcome(pending);
                return false;
            }
            try
            {
                AdvanceDeferredShrineConversation(pending);
            }
            catch (Exception error)
            {
                pending.failed = true;
                LogBoth("Shrine continuation quarantined: " + error.Message);
                if (PendingShrineCurrent(pending)) RequestShrineOutcome(pending);
                return false;
            }
            if (!PendingShrineCurrent(pending)) return false;
            pending.outcome = outcome;
            pending.outcomeCell = cell;
            pending.expectRelay = outcome != ShrineOutcome.None;
            pending.effectDone = true;
            shrineDispatch.RecordEffect();
            RequestShrineOutcome(pending);
            return true;
        }

        // 已消耗状态的兜底重播（丢包自愈）。txn 用 `ShrineRepeatTxn`：它不绑定任何客户端请求，
        // 接收端只把它当"这座神龛已被用掉"的登记。
        private const float ShrineReservationTimeoutSeconds = 15f;

        private void PruneStaleShrineReservations(float now)
        {
            shrineLedger.ReleaseExpiredReservations(now, ShrineReservationTimeoutSeconds, shrineNativeInvocation != null);
            if (sharedKeyShrines.Count != 0)
                foreach (ShrineTransactionKey key in new List<ShrineTransactionKey>(sharedKeyShrines.Keys))
                {
                    if (key.slot == 0 && shrineNativeInvocation != null) continue;
                    Peer owner = FindPeerBySlot(key.slot);
                    if (sharedKeyShrines[key].expires <= now || owner == null
                        || owner.recoveryRequired || owner.lastRx >= EffectivePeerTimeout(owner))
                        FinishSharedShrineKeys(key, false);
                }
            for (int slot = 1; slot <= MaxPeers; slot++)
            {
                Peer peer = FindPeerBySlot(slot);
                if (peer == null || peer.lastRx >= EffectivePeerTimeout(peer) || peer.recoveryRequired)
                    shrineLedger.ReleaseReservationsForSlot(slot, 0u);
            }
        }

        private void RepeatSpentShrineStates()
        {
            if (shrineLedger.SpentCount == 0) return;
            ShrineLease lease = CaptureShrineLease(null);
            if (!ShrineLeaseCurrent(lease)) return;
            float now = Time.unscaledTime;
            List<int> spent = new List<int>();
            shrineLedger.CopySpentIds(spent);
            int budget = Math.Min(HostShrineUsesPerFrame, spent.Count);
            while (budget-- > 0)
            {
                if (!ShrineLeaseCurrent(lease)) return;
                int id = spent[shrineDispatch.NextSpentIndex(spent.Count)];
                float due;
                if (spentShrineRepeatAt.TryGetValue(id, out due) && now < due) continue;
                ShrineTransactionKey owner;
                byte flags;
                if (!shrineLedger.TrySpent(id, out owner, out flags)) continue;
                spentShrineRepeatAt[id] = now + ShrineStateRepeatSeconds;
                byte[] packet = ShrineRules.BuildState(ProtocolRevision, 0, id, ShrineVerdict.Spent, ShrineRepeatTxn,
                    (byte)owner.slot, flags, owner.binding,
                    shrineLedger.beholsterDonationMask, shrineLedger.beholsterDonationRevision,
                    shrineLedger.beholsterCompletedRevision);
                ShrineTransactionKey key = new ShrineTransactionKey(id, owner.slot, owner.binding, ShrineRepeatTxn);
                RetainShrineDelivery(key, lease, packet, null, new PeerHandle(), true);
            }
        }

        // 换层检测：每层是一个新的 `Dungeon` 实例（与 Magnificence 模块同一判据）。
        // 本层的"已消耗"随层清空（每层的神龛是新实例），累计次数与上交掩码保留（P5-9）。
        private void TrackShrineFloor()
        {
            ShrineLease previous = shrineContext;
            ShrineLease current = CaptureShrineLease(null);
            if (previous != null)
            {
                bool newRun = previous.wire != current.wire || previous.epoch != current.epoch
                    || previous.client != current.client || previous.started != current.started;
                bool newFloor = !ShrineNativeContextCurrent(previous);
                bool admissionChanged = previous.enabled != current.enabled || previous.hosting != current.hosting
                    || previous.transportReady != current.transportReady || previous.recoveryBlocked != current.recoveryBlocked
                    || previous.localBinding != current.localBinding || previous.localSlot != current.localSlot
                    || previous.localParticipant != current.localParticipant
                    || !ReferenceEquals(previous.localPlayer, current.localPlayer)
                    || !previous.host.Equals(current.host) || !ReferenceEquals(previous.hostPeer, current.hostPeer)
                    || previous.hostGeneration != current.hostGeneration || previous.hostBinding != current.hostBinding
                    || previous.hostParticipant != current.hostParticipant
                    || previous.hostTransportBinding != current.hostTransportBinding
                    || previous.hostTransportParticipant != current.hostTransportParticipant
                    || !ReferenceEquals(previous.hostIdentity, current.hostIdentity)
                    || previous.hostIdentityGeneration != current.hostIdentityGeneration;
                if (newRun || newFloor || admissionChanged) RetireShrineWork(newRun, newRun || newFloor);
            }
            shrineContext = CaptureShrineLease(null);
            shrinesState.shrineFloorDungeon = shrineContext.dungeon;
        }

        // ------------------------------------------------------------------ P5-9 持久（checkpoint）

        // checkpoint 恢复的观测点：`ApplyCheckpointNativeContext`（主机与客户端两条路都调它，
        // `src/EtgMultiplayerHostContinuation.cs:268-283,319,389`）把整份 native context 挂到
        // `checkpointGenerationContext`。这里按"这一份 context 还没装过"判定，**不改别人的文件**。
        private void ApplyRestoredShrineMeta()
        {
            CheckpointNativeContext context = checkpointGenerationContext;
            if (context == null || ReferenceEquals(context, shrinesState.shrineAppliedContext)) return;
            shrinesState.shrineAppliedContext = context;
            InstallShrineMetaFromCheckpoint(context.shrine);
        }

        private ShrineMeta ShrineMetaForCheckpoint()
        {
            InitializeBeholsterRecipe();
            return shrineLedger.CaptureMeta();
        }

        private void InstallShrineMetaFromCheckpoint(ShrineMeta meta)
        {
            RetireShrineWork(false);
            shrineLedger.RestoreMeta(meta);
            shrineContext = CaptureShrineLease(null);
            LogBoth("Shrine meta restored from checkpoint meta=" + (meta != null ? meta.Describe() : "null")
                + " | " + shrineLedger.Describe());
        }

        private string DescribeShrines()
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("shrine[on=").Append(ShrineAuthorityEnabled ? 1 : 0)
                .Append(":sent=").Append(shrinesState.shrineRequestsSent).Append(":ans=").Append(shrineRequestsAnswered)
                .Append(":grant=").Append(shrinesState.shrineRequestsGranted).Append(":spent=").Append(shrinesState.shrineRequestsSpent)
                .Append(":rej=").Append(shrinesState.shrineRequestsRejected).Append(":dup=").Append(shrineRequestsDuplicate)
                .Append(":exp=").Append(shrinesState.shrineRequestsExpired).Append(":drop=").Append(shrinesState.shrineRequestsDropped)
                .Append(":cast=").Append(shrineStateBroadcasts).Append(":relay=").Append(shrineDispatch.RelaysSent)
                .Append(":replay=").Append(shrineReplaysDeferred).Append(":replayDrop=").Append(shrinesState.shrineReplaysDropped)
                .Append(":fxSkip=").Append(shrinesState.shrineEffectsSkipped)
                .Append(":relayOk=").Append(shrinesState.shrineRelaysApplied).Append(":relayDup=").Append(shrinesState.shrineRelaysDeduped)
                .Append(":fx=").Append(shrineDispatch.EffectsRun).Append(":rollback=").Append(shrinesState.shrineRollbacks)
                .Append(":gateFail=").Append(shrinesState.shrineGateFailures).Append(":donMirror=").Append(shrinesState.shrineDonationsMirrored)
                .Append(":floor=").Append(shrineFloorResets).Append(":qMax=").Append(shrinesState.shrineHostQueueMax)
                .Append(":pending=").Append(pendingShrineUses.Count)
                .Append(":retired=").Append(retiredShrineSettlements.Count).Append(']').Append(shrineLedger.Describe());
            return sb.ToString();
        }
    }
}
