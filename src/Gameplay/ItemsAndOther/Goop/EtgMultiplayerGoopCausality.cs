using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static bool GoopCausalAddPrefix(IntVector2 __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin == null || plugin.goopState.Causality.AllowsAdd(__0);
        }

        public static void GoopCausalAddWritten(DeadlyDeadlyGoopManager manager, IntVector2 cell)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null) plugin.goopState.Causality.RecordWrite(manager, cell, plugin.goopNativeInstalling);
        }

        public static IEnumerable<CodeInstruction> GoopCausalAddTranspiler(IEnumerable<CodeInstruction> original)
        {
            return AddGoopCausalWriteWitnesses(original);
        }

        public static bool GoopCausalRemovePrefix(IntVector2 __0, out bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            __state = plugin == null || plugin.goopState.Causality.AllowsRemove(__0);
            return __state;
        }

        public static void GoopCausalRemovePostfix(DeadlyDeadlyGoopManager __instance,
            IntVector2 __0, bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__state && plugin != null) plugin.goopState.Causality.Remove(__instance, __0);
        }

        public static void GoopCausalClearPostfix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null) plugin.goopState.Causality.Clear();
        }

        internal struct GoopDefinitionKey : IEquatable<GoopDefinitionKey>
        {
            public readonly string Name;
            public readonly ulong Content;
            public GoopDefinitionKey(string name, ulong content) { Name = name; Content = content; }
            public bool Equals(GoopDefinitionKey other) { return Name == other.Name && Content == other.Content; }
            public override bool Equals(object value) { return value is GoopDefinitionKey && Equals((GoopDefinitionKey)value); }
            public override int GetHashCode() { return (Name == null ? 0 : Name.GetHashCode()) ^ Content.GetHashCode(); }
        }

        // Other Goop partials and the compatibility API still call these entries. Pass the
        // original cache storage through, including the per-thread fingerprint scratch.
        internal static ulong GoopDefinitionFingerprint(GoopDefinition definition, bool includeAssetNames = true)
        {
            return GoopDefinitionCatalog.Fingerprint(definition, includeAssetNames, ref goopDefinitionPath);
        }

        private static uint MixBits(uint hash, uint value)
        {
            return GoopDefinitionCatalog.MixBits(hash, value);
        }

        internal static GoopDefinition ResolveGoopDefinition(string key, ulong contentHash = 0)
        {
            return GoopDefinitionCatalog.Resolve(key, contentHash, GoopDefinitionCache,
                GoopNamedDefinitionCache, ref goopDefinitionCatalogRefreshPending);
        }

        internal static GoopDefinitionKey VerifyGoopDefinitionForFrame(GoopDefinition definition)
        {
            return GoopDefinitionCatalog.VerifyForFrame(definition, GoopVerifiedDefinitions, ref goopDefinitionVerifiedFrame);
        }

        private ushort GoopDefinitionIndexFor(GoopDefinition definition)
        {
            return GoopDefinitionCatalog.IndexFor(goopState, definition);
        }

        private GoopDefinition GoopDefinitionByIndex(ushort index)
        {
            return GoopDefinitionCatalog.ByIndex(goopState, index, ref goopDefinitionCatalogRefreshPending);
        }

        private byte[] BuildGoopDefinitionTable()
        {
            return GoopDefinitionCatalog.BuildTable(goopState, ProtocolRevision);
        }

        internal void NoteCatalogDefinitionNeed() { NoteGoopDefinitionNeed(); }
        internal void LogGoopCatalog(string message) { LogBoth(message); }

        private void HandleGoopDefinitions(byte[] packet)
        {
            if (!GoopDefinitionCatalog.AcceptTable(this, goopState, packet, ProtocolRevision)) return;
            // E6 修复（2026-09-19）：表就绪后若"分片已挂载、但 Begin 从未被接受"（`clientGoopBaselineId == 0`），
            // 说明此前每一次基线传输的 Begin 都被**缺表检查**挡掉了（`HandleGoopBaselineBegin` 的
            // `goopDefinitions.Count == 0` 分支只请求"表/重放"，不会让主机再发一次 Begin）。
            // 实测（弱网 80/20/3，`r1-20260920-020751-385`）B 端 `brej4`、`bwhole5`（已有 5 块收齐）、
            // 日志里**没有任何 `announced:` 行**（Begin 从未被接受）⇒ 组装永远不进入验证/安装（`installs=0`），
            // 用例以 `baseline install matches the host's native cells [deadline expired]` 收场。
            // 这里在表就绪的**同一刻**把"要真实格子"的意图打开（受既有 `GoopBaselineWantAllowed` 限流，
            // 不会造成 P0-1 的快照风暴），让主机重发 Begin + 分片后能真正组装。
            if (clientGoopBaselineId == 0 && clientGoopBaselineParts.Count > 0)
            {
                goopState.ArmKeepingThrottle();
                RequestGoopReplay("baseline-begin-missing");
            }
        }

        private void TickGoopDefinitions()
        {
            if (!sessionStarted) return;
            GoopDefinitionCatalog.TickCatalog(goopState, GoopDefinitionCache, GoopNamedDefinitionCache,
                ref goopDefinitionCatalogLoaded, ref goopDefinitionCatalogScene,
                ref goopDefinitionCatalogRefreshPending, ref goopDefinitionCatalogRetryAt);
            if (hosting) GoopDefinitionCatalog.SendPending(this, goopState);
        }

        // No journal state here: this value only reaches private native/session operations.
        internal struct GoopLiveJournalPort
        {
            private readonly EtgMultiplayerPlugin host;
            internal GoopLiveJournalPort(EtgMultiplayerPlugin host) { this.host = host; }

            internal EtgMultiplayerGoopState State { get { return host.goopState; } }
            internal uint HostTick { get { return host.goopHostTick; } }
            internal bool Friendly { get { return host.goopFriendlyAuthorDepth > 0; } }
            internal bool CutActive { get { return host.goopCutStage != GoopCutStageIdle; } }
            internal bool HostStarted { get { return host.hosting && host.sessionStarted; } }
            internal int TransferFloor { get { return host.GoopTransferFloor; } }
            internal Dictionary<PeerHandle, Peer> Peers { get { return host.peers; } }
            internal const int LiveLimit = GoopLiveLimit;
            internal const int JournalCapacity = GoopJournalCapacity;
            internal const int PruneSlack = GoopJournalPruneSlack;
            internal const int DatagramsPerFrame = GoopLiveDatagramsPerFrame;
            internal const uint MinimumLiveTicks = GoopMinimumLiveTicks;
            internal const float ProactiveSeconds = GoopBaselineProactiveSeconds;
            internal const byte Revision = ProtocolRevision;

            internal static bool IsTransform(byte op) { return IsGoopTransformKind(op); }
            internal static float TransformLifespan(byte op, GoopDefinition def) { return GoopTransformLifespanSeconds(op, def); }
            internal void NoteCutMutation(DeadlyDeadlyGoopManager manager) { host.NoteGoopCutManagerMutation(manager); }
            internal void RequestDebtCut(Peer peer, int slot, ulong confirmed)
            {
                if (goopNativeAdapterReady && !CutActive
                    && (!State.goopHostRequests[slot].hasBaseline || !State.goopHostRequests[slot].freshCut)
                    && UnityEngine.Time.unscaledTime - host.goopBaselineServedAt >= GoopBaselineServedWindowSeconds
                    && host.CanOpenBaselineTransfers(peer))
                    host.NoteGoopHostRequest(peer, (ushort)TransferFloor, (uint)Math.Min(confirmed, uint.MaxValue),
                        GoopWire.RequestWantBaseline, true, true, false, false);
            }

            internal void TickBeforeFlush()
            {
                host.FlushGoopPendingLogLines();
                host.CheckGoopRepairResidual();
                host.MaybeRunGoopCellCaptureSelfTest();
                host.TickGoopDefinitions();
                if (State.pendingGoopOps.Count != 0) host.DrainReceivedGoopOps();
                host.TickGoopPostBurstConvergence();
            }

            internal void TickWatermark() { host.TickGoopWatermark(); }
            internal void OfferCut(int pending)
            {
                host.LogBoth("Goop backlog of " + pending + " ops exceeds the journal ("
                    + GoopJournalCapacity + "): offering the real cells to every peer");
                host.QueueGoopProactiveCutOffer();
            }
            internal void Broadcast(byte[] packet) { host.BroadcastWorldPacket(packet); }
            internal void ChargeRepair(GoopOp op, Peer peer, bool provisional = false)
            {
                host.QueueGoopChargeRepair(op, peer, provisional);
            }
        }

        private static void GoopRecord(EtgMultiplayerPlugin plugin, DeadlyDeadlyGoopManager manager,
            byte op, float ax, float ay, float bx, float by, float cx, int sourceCause, bool suppressSplashes)
        {
            GoopLiveJournalPolicy.Record(new GoopLiveJournalPort(plugin), manager, op, ax, ay, bx, by, cx, sourceCause, suppressSplashes);
        }

        private static void GoopRecordCell(EtgMultiplayerPlugin plugin, DeadlyDeadlyGoopManager manager,
            byte op, int x, int y, float fraction, bool burnRefresh = false, int? areaSource = null)
        {
            GoopLiveJournalPolicy.RecordCell(new GoopLiveJournalPort(plugin), manager, op, x, y, fraction, burnRefresh, areaSource);
        }

        private static void GoopAppend(EtgMultiplayerPlugin plugin, DeadlyDeadlyGoopManager manager, GoopOp record)
        {
            GoopLiveJournalPolicy.Append(new GoopLiveJournalPort(plugin), manager, record);
        }

        private void PrepareGoopLiveBatch() { GoopLiveJournalPolicy.Prepare(new GoopLiveJournalPort(this)); }
        private int GoopLiveBudget(int pending) { return GoopLiveJournalPolicy.Budget(goopState, pending); }
        private void TickGoop() { GoopLiveJournalPolicy.Tick(new GoopLiveJournalPort(this)); }

        private byte[] BuildGoopOps(List<GoopOp> ops, int start, int count, uint sequence, bool replay)
        {
            bool needsCut;
            return BuildGoopOps(ops, start, count, sequence, replay, out needsCut);
        }

        private byte[] BuildGoopOps(List<GoopOp> ops, int start, int count, uint sequence, bool replay,
            out bool needsCut, Peer requester = null, byte[][] liveBuffers = null)
        {
            return GoopLiveJournalPolicy.BuildOps(new GoopLiveJournalPort(this), ops, start, count, sequence, replay,
                out needsCut, requester, liveBuffers);
        }

        private uint RemainingTicks(float recordedAt, float lifespanSeconds)
        {
            return GoopLiveJournalPolicy.RemainingTicks(recordedAt, lifespanSeconds);
        }
    }

    internal sealed partial class EtgMultiplayerGoopState
    {
        internal readonly GoopCellCausalityState Causality = new GoopCellCausalityState();
    }

    internal sealed class GoopCellCausalityState
    {
        internal ulong OpId { get; set; }
        internal bool Creating { get; set; }

        private struct Creation
        {
            public DeadlyDeadlyGoopManager manager;
            public DeadlyDeadlyGoopManager.GoopPositionData data;
            public ulong opId;
        }

        private readonly Dictionary<IntVector2, Creation> creations =
            new Dictionary<IntVector2, Creation>(EtgMultiplayerPlugin.GoopCellComparer);

        internal bool HasNewerCreation(IntVector2 cell, ulong opId)
        {
            Creation creation;
            if (!creations.TryGetValue(cell, out creation)) return false;
            if (!ReferenceEquals(EtgMultiplayerPlugin.GoopNativeCellData(creation.manager, cell), creation.data))
            {
                creations.Remove(cell);
                return false;
            }
            return creation.opId > opId;
        }

        internal bool AllowsAdd(IntVector2 cell) { return !Creating || !HasNewerCreation(cell, OpId); }
        internal bool AllowsRemove(IntVector2 cell) { return OpId == 0 || !HasNewerCreation(cell, OpId); }

        internal void RecordWrite(DeadlyDeadlyGoopManager manager, IntVector2 cell, bool installing)
        {
            if (!Creating || installing) return;
            var data = EtgMultiplayerPlugin.GoopNativeCellData(manager, cell);
            if (data != null) creations[cell] = new Creation { manager = manager, data = data, opId = OpId };
        }

        internal void Remove(DeadlyDeadlyGoopManager manager, IntVector2 cell)
        {
            Creation creation;
            if (creations.TryGetValue(cell, out creation) && ReferenceEquals(creation.manager, manager))
                creations.Remove(cell);
        }

        internal void Clear() { creations.Clear(); }
    }
}
