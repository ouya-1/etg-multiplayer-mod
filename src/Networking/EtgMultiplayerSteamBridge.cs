using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using Steamworks;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // R13（计划 16.1 / 16.2 / 16.4）：真实 Steamworks 适配层。
        //
        // 分工写清楚，免得后来者把两层混在一起：
        //   * `EtgMultiplayerSteamLobby.cs` 是**纯状态机**（不引用 Steamworks/Unity），它决定
        //     "现在该不该建 lobby / 开 P2P / 进 baseline"，可以在离线合同套件里跑；
        //   * 本文件只做三件事：把 Steam 回调翻译成状态机事件、把状态机的"决定"翻译成 Steam 调用、
        //     记录诊断读数。**它不复制任何权威/账本/ACL**（与计划 16.2 的边界一致）。
        //
        // runtime 归游戏（计划 16.1 硬约束）：不调用 `SteamAPI.Init/Shutdown/RestartAppIfNecessary`，
        // 不引入第三份 Steamworks，不改 AppID。`Callback<T>` / `CallResult<T>` 由游戏的
        // `SteamManager.Update` → `SteamAPI.RunCallbacks()` 派发；**这一点必须实测**（能力表 §2 明写
        // 只证明代码路径存在），所以下面每个回调都计数，`-etgm-steam-probe` 会把它写成可读的读数。

        private SteamLobbySession steamLobby;
        private bool steamBridgeInstalled;
        private int steamOperation = -1;
        private CSteamID steamLobbyId;
        private CSteamID steamHostId;
        private string steamContentHash = "";
        private string steamLastEvent = "none";
        private readonly SteamRoomDispositionCore steamRoomDisposition = new SteamRoomDispositionCore();
        private string steamError { get { return steamRoomDisposition.Error; } }
        private string steamAvailabilityReason = "";

        private sealed class SteamBridgeState
        {
            internal readonly SteamMembershipRecovery<SteamLobbyCalls<LobbyEnter_t>.Slot> membershipRecovery =
                new SteamMembershipRecovery<SteamLobbyCalls<LobbyEnter_t>.Slot>();
            internal SteamMembershipRecoveryPortAdapter membershipRecoveryPort;
            internal float steamNextStatusAt;
            // R13.2：`+connect_lobby` 的冷启动打算（游戏外点"加入游戏"）、房间成员列表缓存、
            // 以及给玩家看的一次性提示。三者都只在菜单/覆盖层读，不参与任何权威判定。
            internal string steamColdStartLobby = "";
            internal bool steamColdStartQueued;
            internal int steamRosterCount;
            internal List<SteamRosterMember> steamRosterMembers = new List<SteamRosterMember>();
            internal string steamNoticeShownFor = "";
            // 回调句柄：装一次、卸一次（计划 16.3 "Leave 释放回调/owned 状态"）。
            internal Callback<GameLobbyJoinRequested_t> steamJoinRequested;
            internal Callback<LobbyChatUpdate_t> steamChatUpdate;
            internal Callback<P2PSessionRequest_t> steamSessionRequest;
            internal Callback<P2PSessionConnectFail_t> steamSessionFail;
            internal string pendingSteamMenuAction = "";
            internal bool steamProbeRequestFlag, steamProbeRequestChecked;
            internal float steamAvailabilityRetryAt;
            internal readonly SteamRelayWarmup steamRelayWarmup = new SteamRelayWarmup();
            internal bool steamStartupChecked;
            internal string steamProbeStage = "idle";
            internal float steamProbeTimer;
            internal long steamProbeStep;
            internal bool steamProbeDone;
            internal string steamProbeLobby = "";
            internal readonly List<string> steamProbeLines = new List<string>();
            internal SteamP2PTransport steamProbeTransport;
            internal string steamSocketsDetail = "";
            internal string steamSocketsProbeSummary = "";
            internal double steamLastFlowAt = -1d;
            internal long steamCallbackGaps;
            internal double steamWorstCallbackGapSeconds;
            // R01：泵故障的全局闩锁。一旦置位，本进程内不再自动安装 Sockets 后端——重装只会拿到
            // 同一个损坏状态并再次失败，形成每帧卸载/重装抖动。只有显式用户动作
            // `RetryFaultedSteamSockets()`（或重启 Mod）才能清除。普通远端断开**不**设置它。
            internal bool steamSocketsFaulted;
            // 好友从游戏外加入（好友列表/邀请/`+connect_lobby`）时不经过网络菜单，所以
            // "连接成功后进前厅"这一步必须由 Steam 这条链自己完成，否则玩家连上了却停在主菜单。
            internal float steamClientEnterAt = -1f;
            internal bool steamHostReadyLogged;
        }

        private readonly SteamBridgeState steamBridgeState = new SteamBridgeState();

        private string steamRosterText = "";
        private float steamRosterAt = -1f;
        private readonly SteamNoticeCore steamNoticeCore = new SteamNoticeCore();
        private readonly SteamRoomPresence steamRoomPresence = new SteamRoomPresence();

        // 诊断读数：谁被派发了、谁迟到了、谁被拒了。前四项一起构成"回调泵真的在跑"的证据。
        public long steamCallbacks, steamCreateResults, steamEnterResults, steamInvites;
        public long steamSessionRequests, steamSessionFailures, steamStaleResults;
        public long steamMetadataPublished, steamMetadataFailed, steamLeaves;
        public long steamPacketsAccepted, steamPacketsRefusedOversize;
        public long steamHostSessions, steamClientBridgesPending;
        // R13.3：业务层之前被 roster 闸门挡下的 Steam 包数（名册外/身份不明）。
        public long steamUnexpectedPeers;

        private void NoteUnexpectedSteamPeer() { steamUnexpectedPeers++; }

        private static readonly string[] SteamProbeArgs = new string[] { "-etgm-steam-probe" };
        private readonly SteamLobbyCalls<LobbyCreated_t> steamPendingCreates = new SteamLobbyCalls<LobbyCreated_t>();
        private readonly SteamLobbyCalls<LobbyEnter_t> steamPendingJoins = new SteamLobbyCalls<LobbyEnter_t>();

        private SteamMembershipRecoveryPortAdapter SteamMembershipRecoveryPort
        {
            get
            {
                if (steamBridgeState.membershipRecoveryPort == null)
                    steamBridgeState.membershipRecoveryPort = new SteamMembershipRecoveryPortAdapter(this);
                return steamBridgeState.membershipRecoveryPort;
            }
        }

        private void CancelSteamMembershipRecovery() { steamBridgeState.membershipRecovery.Cancel(); }
        private void TickSteamMembershipRecovery() { steamBridgeState.membershipRecovery.ExpireIfDue(SteamMembershipRecoveryPort); }
        private void BeginSteamMembershipRecovery() { steamBridgeState.membershipRecovery.Begin(SteamMembershipRecoveryPort); }

        private sealed class SteamMembershipRecoveryPortAdapter : ISteamMembershipRecoveryPort<SteamLobbyCalls<LobbyEnter_t>.Slot>
        {
            private readonly EtgMultiplayerPlugin plugin;

            public SteamMembershipRecoveryPortAdapter(EtgMultiplayerPlugin plugin) { this.plugin = plugin; }

            public SteamLobbySession Session { get { return plugin.steamLobby; } }
            public CSteamID Target { get { return plugin.steamLobbyId; } }
            public bool Client { get { return plugin.IsClient; } }
            public int PendingJoins { get { return plugin.steamPendingJoins.Count; } }

            public bool Retained(CSteamID target, SteamLobbySession session, bool requestData)
            {
                if (requestData)
                {
                    SteamMatchmaking.RequestLobbyData(target);
                    SteamLobbyMetadata meta;
                    string error;
                    return SteamLobbyMetadata.TryParse(SteamMatchmaking.GetLobbyData(target, SteamLobbyMetadata.Key), out meta, out error)
                        && meta.HostSteamId == session.HostSteamId
                        && SteamRejoinRules.CanJoin(meta.Joinable, SteamMatchmaking.GetLobbyData(target, "etgm_phase"),
                            SteamMatchmaking.GetLobbyData(target, SteamRejoinRules.MetadataKey), OwnSteamId());
                }
                bool recovering;
                return plugin.ValidateSteamRoomAuthority(target, SteamMatchmaking.GetLobbyData(target, SteamLobbyMetadata.Key), out recovering)
                    && (recovering || SteamMatchmaking.GetLobbyData(target, "etgm_phase") == "lobby")
                    && SteamMatchmaking.GetLobbyOwner(target).m_SteamID.ToString(CultureInfo.InvariantCulture) == session.HostSteamId;
            }
            public bool Member(CSteamID target) { return IsActualSteamMember(target, OwnSteamId()); }
            public SteamLobbyCalls<LobbyEnter_t>.Slot Reserve(Action<LobbyEnter_t, bool> callback) { return plugin.steamPendingJoins.Reserve(callback); }
            public void Join(SteamLobbyCalls<LobbyEnter_t>.Slot call, CSteamID target) { call.Set(SteamMatchmaking.JoinLobby(target)); }
            public void CancelSlot(SteamLobbyCalls<LobbyEnter_t>.Slot call) { call.Cancel(); }
            public void Note(bool stale) { plugin.NoteSteamCallback("membership-recovery", stale); }
            public void Release(ulong lobby) { plugin.ReleaseStaleSteamLobby(lobby); }
            public void LeaveUnverified(CSteamID target) { SteamMatchmaking.LeaveLobby(target); }
            public string Text(string english, string chinese) { return MenuText(english, chinese); }
            public void Report(string reason) { plugin.steamRoomDisposition.RecordError(reason); }
            public void LeaveExhausted() { plugin.LeaveSteamLobby("membership-recovery-exhausted"); }

            void ISteamMembershipRecoveryPort<SteamLobbyCalls<LobbyEnter_t>.Slot>.Restored()
            {
                plugin.steamDirectoryVisibility.InvalidateMembership();
                plugin.RefreshSteamRoster();
                plugin.steamRoomDisposition.ClearError();
                plugin.runIdentityHello.RequestImmediateHello();
                plugin.LogBoth("Steam room membership restored; resuming the existing participant.");
            }
        }

        private sealed class SteamLobbyCalls<T>
        {
            public sealed class Slot
            {
                private readonly CallResult<T> result;
                private Action<T, bool> completion;
                private bool dispatching;

                public Slot() { result = CallResult<T>.Create(Complete); }
                public bool Pending { get { return completion != null; } }
                public bool Idle { get { return !Pending && !dispatching; } }

                public Slot Reserve(Action<T, bool> handler)
                {
                    completion = handler;
                    return this;
                }

                public void Set(SteamAPICall_t call)
                {
                    if (call == SteamAPICall_t.Invalid) throw new InvalidOperationException("Steam did not start the lobby request.");
                    result.Set(call);
                }

                public void Cancel()
                {
                    completion = null;
                    result.Cancel();
                }

                private void Complete(T value, bool io)
                {
                    Action<T, bool> handler = completion;
                    completion = null;
                    if (handler == null) return;
                    dispatching = true;
                    try { handler(value, io); }
                    finally { dispatching = false; }
                }
            }

            private readonly List<Slot> slots = new List<Slot>(4);

            public int Count
            {
                get
                {
                    int pending = 0;
                    foreach (Slot slot in slots) if (slot.Pending) pending++;
                    return pending;
                }
            }

            public Slot Reserve(Action<T, bool> handler)
            {
                foreach (Slot slot in slots) if (slot.Idle) return slot.Reserve(handler);
                Slot created = new Slot();
                slots.Add(created);
                return created.Reserve(handler);
            }

            public void CancelAll()
            {
                foreach (Slot slot in slots) if (slot.Pending) slot.Cancel();
            }
        }
        private float steamOperationDeadline;

        // ---- SteamNetworkingSockets 后端（计划 6.1）-------------------------
        // bridge 模块与它的 context 由 Mod 持有：加载时校验受信根目录、PE 架构、build stamp 与全部
        // 导出，任何一步失败都对称清理（第 5 步），**绝不静默回退到 Legacy**（计划 4.2/5.3）。
        // 游戏默认使用此后端；显式 Legacy 仅可用于好友房。
        private SteamSocketsRoomPolicy steamSocketsRoomPolicy;
        private SteamSocketsNative steamSocketsNative;
        private ulong steamSocketsContextToken;
        private string steamSocketsFailure = "";
        // 计划 6.2–6.6：Sockets 会话流程的记账。虚拟端口是**两端约定值**、不是 UDP 端口
        // （bridge 头文件写明它不参与 UDP 绑定），本端固定 17（计划 6.2 的建议值）。
        private const int SteamSocketsVirtualPort = 17;
        // 连接尝试的等待上限：查找路由/Bootstrap 可能持续几秒；超时必须显式失败，
        // 不能让会话永远停在 Connecting（计划 6.4/7.1）。
        private const double SteamSocketsConnectTimeoutSeconds = 20.0;
        // 计划 7.3（d）：两次 tick 之间超过这个间隔就算"回调间隔异常"（地图加载、主线程卡顿）。它只
        // 记账并把超时判定顺延，**不**触发任何断开——断开只能来自 SDK 事件或到达判定点的超时。
        private const double SteamCallbackStallSeconds = 0.5;
        // 计划 6.3 第 4 条：正常同时最多三条客户端连接；额外 pending 只给很小的上限并**立刻**
        // 拒绝，恶意请求不能靠"挂着不回答"把记录表撑大。
        private const int SteamSocketsPendingInboundLimit = 3;
        // 计划 5.4 的代次纪律：每次 listen/connect 尝试都换新代次，事件按代次与句柄匹配，
        // 旧代次的事件一律丢弃（native 句柄会复用，只有代次能分辨）。
        private long steamSocketsOperation;
        // 计划 6.4/6.5/7.1：一次连接尝试的「开始」与「完成」之间隔着若干帧和多次 SDK 事件。这段
        // 时间里必须稳定的东西（尝试编号、是否恢复、句柄、超时时刻、"完成只认一次"）集中在
        // `SteamConnectFlow` 里，不再散成几个全局字段——细则 §6 指出的缺陷正是"完成分支读了与
        // 事件无关的全局布尔"。
        private SteamConnectFlow steamSocketsFlow;
        // 最近一次尝试编号（单调、进程内不复用）。**只**用于事件代次过滤：更早尝试的回调即使在
        // 尝试结束后才到达也必须丢掉，所以这个值在尝试结束时不归零。
        private long steamSocketsAttempt;
        // R05（细则 §6.1）：稳定 host 与已绑定 peer。`Attempt` 记录"这一次尝试连的是谁"，
        // `Bound` 记录"这一局认的是谁"——普通断开保留 BoundHost 供重连核验，真正 Leave/卸载才清零。
        private ulong steamSocketsAttemptHost;
        private ulong steamSocketsBoundHost;
        private readonly SteamBoundPeerHandleCore steamBoundPeerHandle = new SteamBoundPeerHandleCore();

        // The connection handle is ephemeral; the stable host survives a disconnect.
        private sealed class SteamBoundPeerHandleCore
        {
            private PeerHandle steamSocketsBoundPeer = default(PeerHandle);

            internal bool Matches(PeerHandle peer)
            {
                return steamSocketsBoundPeer.IsValid && peer.Equals(steamSocketsBoundPeer);
            }

            internal void Bind(PeerHandle peer) { steamSocketsBoundPeer = peer; }
            internal void Clear() { steamSocketsBoundPeer = default(PeerHandle); }
        }
        // 计划 7.3 第 6 条：帧停顿（地图加载占住主线程）不算网络超时，但只把判定往后顺延**停顿本身**
        // 的时长，不会把真故障无限期藏起来。
        private double steamTimeoutGraceUntil;
        private readonly Dictionary<PeerHandle, double> pendingInboundHandshakeAt = new Dictionary<PeerHandle, double>();
        private readonly List<PeerHandle> expiredInboundHandshakes = new List<PeerHandle>();
        // 只增不减的诊断计数（有界日志的替代品：每帧被问到的拒绝只累计，不打印）。
        private long steamSocketsEventsSeen;
        private long steamSocketsIncomingRefused;
        private long steamSocketsAttemptsStarted;
        private long steamSocketsStaleEvents;

        // 计划 6.1 第 1 步的读数缓存（只读探测，无副作用）＋"bridge/context 是否装好"的唯一判据。
        internal bool SteamSocketsBackendReady
        {
            get { return !steamBridgeState.steamSocketsFaulted && steamSocketsNative != null && steamSocketsNative.IsLoaded && steamSocketsContextToken != 0UL; }
        }

        // ---- 可用性（不触发 Init）-----------------------------------------

        // 只读游戏自己的生命周期拥有者，**不替它建实例**：`SteamManager.Initialized` 是
        // `Instance.m_bInitialized`，而 `Instance => s_instance ?? new GameObject("SteamManager")`
        // 会顺手 `SteamAPI.Init()`。在游戏自己的 SteamManager 还没起来时读那个属性，等于让本 Mod
        // 触发一次 Init——计划 16.1 明令不做。所以这里读私有的 `s_instance`。
        private static bool SteamRuntimeReady()
        {
            string reason;
            return SteamRuntimeReady(out reason);
        }

        private static bool SteamRuntimeReady(out string reason)
        {
            reason = "";
            try
            {
                if (!SteamAPI.IsSteamRunning()) { reason = "steam-not-running"; return false; }
                FieldInfo instance = typeof(SteamManager).GetField("s_instance",
                    BindingFlags.Static | BindingFlags.NonPublic);
                if (instance == null) { reason = "manager-field-missing"; return false; }
                object manager = instance.GetValue(null);
                if (manager == null) { reason = "waiting-for-game-steam"; return false; }
                FieldInfo initialized = typeof(SteamManager).GetField("m_bInitialized",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                if (initialized == null) { reason = "init-field-missing"; return false; }
                if (!(bool)initialized.GetValue(manager)) { reason = "game-steam-init-failed"; return false; }
                return true;
            }
            catch (Exception error) { reason = "runtime-check:" + error.GetType().Name; return false; }
        }

        private static ulong cachedOwnSteamId;
        private static string cachedOwnSteamIdText = "";

        private static ulong OwnSteamIdValue()
        {
            if (cachedOwnSteamId != 0UL) return cachedOwnSteamId;
            try
            {
                cachedOwnSteamId = SteamUser.GetSteamID().m_SteamID;
                if (cachedOwnSteamId != 0UL) cachedOwnSteamIdText = SteamIdText(cachedOwnSteamId);
            }
            catch (Exception) { }
            return cachedOwnSteamId;
        }

        private static string OwnSteamId()
        {
            OwnSteamIdValue();
            return cachedOwnSteamIdText;
        }

        private bool SteamPeerPacketAuthorized(PeerHandle peer, byte[] packet, int offset, int count)
        {
            if (SelectedSteamBackendKind() == SteamBackendKind.Sockets)
            {
                ulong id;
                return steamSocketsTransport != null && steamSocketsTransport.TryGetSteamId(peer, out id)
                    && SteamPacketAuthorized(id, packet, offset, count);
            }
            CSteamID legacyId;
            return steamTransport != null && steamTransport.TryPeerId(peer, out legacyId)
                && SteamPacketAuthorized(legacyId.m_SteamID, packet, offset, count);
        }

        // ---- 安装/卸载 -----------------------------------------------------

        // bridge 只从 Mod 自己的插件依赖目录加载（计划 §284）：优先插件 DLL 同级 `etgm_native/`
        // （兼容 Thunderstore/r2modman 的 `BepInEx/plugins/<Team>-<Mod>/` 安装结构），
        // 找不到时回退 `BepInEx/plugins/etgm_native`。真实路径由 `SteamSocketsNative.TryLoad`
        // 再校验一次（必须在根下、stamp 一致、架构一致、导出齐全），不做当前目录/PATH 搜索。
        private static string SteamSocketsBridgeRoot()
        {
            string assemblyLocation = typeof(EtgMultiplayerPlugin).Assembly.Location;
            if (!string.IsNullOrEmpty(assemblyLocation))
            {
                string pluginDir = Path.GetDirectoryName(assemblyLocation);
                if (!string.IsNullOrEmpty(pluginDir))
                {
                    string adjacentRoot = Path.Combine(pluginDir, "etgm_native");
                    if (File.Exists(Path.Combine(adjacentRoot, SteamSocketsNative.ModuleFileName)))
                        return adjacentRoot;
                }
            }
            return Path.Combine(BepInEx.Paths.PluginPath, "etgm_native");
        }

        private static string SteamSocketsBridgePath()
        {
            return Path.Combine(SteamSocketsBridgeRoot(), SteamSocketsNative.ModuleFileName);
        }

        // 计划 6.1：Sockets 后端的安装 = ①只读能力探测并缓存 ②建 bridge context（唯一连接通知接入）
        // ③relay/authentication 预热。第 4 步（传输工厂）在 `InstallSteamTransport` 里做：
        // 本函数**不**假装 Listening/Connected，也不发任何包。
        // 任何一步抛异常都由调用方（`InstallSteamBridge` 的 catch）做对称清理。
        private void InstallSteamSocketsBackend()
        {
            if (steamSocketsNative != null)
            {
                UninstallSteamSocketsBackend();
                if (steamSocketsNative != null)
                    throw new InvalidOperationException("Previous Steam sockets context cleanup is incomplete.");
            }
            string bridgePath = SteamSocketsBridgePath();
            SteamSocketsNative native;
            SteamSocketsNativeFailure failure;
            string error;
            if (!SteamSocketsNative.TryLoad(bridgePath, SteamSocketsBridgeRoot(), out native,
                    out failure, out error, SteamGameBridge.RequiredBuild))
            {
                steamAvailabilityReason = SteamGameBridge.InstallFailure;
                steamSocketsFailure = "bridge-load:" + failure;
                steamBridgeState.steamSocketsDetail = error == null ? "" : error;
                throw new InvalidOperationException(steamSocketsFailure + ":" + steamBridgeState.steamSocketsDetail);
            }
            steamSocketsNative = native;
            try
            {
                ulong ownSteamId = OwnSteamIdValue();
                if (ownSteamId == 0UL)
                    throw new InvalidOperationException("bridge-probe: no local SteamID to cross-check");

                // ①只读探测：接口/身份/回调模式读数先拿到手。它只读游戏已经拥有的 runtime，
                // 不会替游戏 Init（计划 16.1）。
                EgmNetProbeResult probe = new EgmNetProbeResult();
                // `structSize` 由包装层自己填（与 `OpenContext` 同一约定），这里不重复算。
                int probeResult = native.ProbeCapabilities(ownSteamId, out probe);
                steamBridgeState.steamSocketsProbeSummary = "stage=" + probe.failureStage
                    + " sockets=" + SteamSocketsNativeText.Read(probe.socketsInterfaceAcquired_Text)
                    + " utils=" + SteamSocketsNativeText.Read(probe.utilsInterfaceAcquired_Text)
                    + " identity=" + probe.localIdentityMatchesGame
                    + " relay=" + probe.relayAvailability
                    + " auth=" + probe.authenticationAvailability;
                if (probeResult != (int)EgmNetResult.EGMT_OK)
                {
                    steamSocketsFailure = "bridge-probe:" + SteamSocketsNative.DescribeResult(probeResult);
                    steamBridgeState.steamSocketsDetail = SteamSocketsNativeText.Read(probe.detail);
                    throw new InvalidOperationException(steamSocketsFailure + ":" + steamBridgeState.steamSocketsDetail);
                }

                // ②context：bridge 绑定并校验**游戏已经初始化**的 runtime（本 Mod 不调 Init/Shutdown）。
                EgmNetContextInfo info = new EgmNetContextInfo();
                int openResult = native.OpenContext(ownSteamId, out info);
                if (openResult != (int)EgmNetResult.EGMT_OK)
                {
                    steamSocketsFailure = "bridge-open:" + SteamSocketsNative.DescribeResult(openResult);
                    steamBridgeState.steamSocketsDetail = "stage=" + info.failureStage + " "
                        + SteamSocketsNativeText.Read(info.detail);
                    throw new InvalidOperationException(steamSocketsFailure + ":" + steamBridgeState.steamSocketsDetail);
                }
                steamSocketsContextToken = info.contextToken;
                if (steamSocketsContextToken == 0UL)
                {
                    steamSocketsFailure = "bridge-open: the bridge reported OK without a context token";
                    steamBridgeState.steamSocketsDetail = "";
                    throw new InvalidOperationException(steamSocketsFailure);
                }

                // ③预热：relay 与 authentication 的 availability 只上报，不当失败判据
                // （`Waiting`/`Attempting` 就是"刚开始试"）。
                int relayAvailability;
                int authenticationAvailability;
                int warmResult = native.InitRelay(steamSocketsContextToken,
                    out relayAvailability, out authenticationAvailability);
                if (warmResult != (int)EgmNetResult.EGMT_OK)
                {
                    steamSocketsFailure = "bridge-relay:" + SteamSocketsNative.DescribeResult(warmResult);
                    steamBridgeState.steamSocketsDetail = "";
                    throw new InvalidOperationException(steamSocketsFailure);
                }

                steamSocketsFailure = "";
                steamBridgeState.steamSocketsDetail = "";
                LogBoth("Steam sockets backend installed: bridge=" + native.ModulePath
                    + " build=" + native.BuildId + " sdk=" + native.SdkHeaderId
                    + " context=" + steamSocketsContextToken
                    + " sockets=" + SteamSocketsNativeText.Read(info.socketsInterfaceAcquired)
                    + " utils=" + SteamSocketsNativeText.Read(info.utilsInterfaceAcquired)
                    + " callback=" + info.callbackDeliveryMode + " queue=" + info.queueCapacity
                    + " relay=" + relayAvailability + " auth=" + authenticationAvailability
                    + " probe[" + steamBridgeState.steamSocketsProbeSummary + "]");
            }
            catch
            {
                UninstallSteamSocketsBackend();
                throw;
            }
        }

        // 计划 6.1 第 5 步的对称清理：先让传输对象释放自己的 listener/poll group/连接，再关 context
        // （bridge 关闭时注销回调并清掉剩余资源），最后归还包装器的加载引用。
        private void UninstallSteamSocketsBackend()
        {
            // 被拆掉的实例不能留在 `activeTransport` 里悬空（上层会用 TransportReady 看状态）。
            hostTransportSelection.DetachSockets(this, steamSocketsTransport);
            stateCoalescer.Clear();
            steamBackendTransportSlots.RetireSockets(steamRoomDisposition);
            if (steamSocketsNative != null)
            {
                if (steamSocketsContextToken != 0UL)
                {
                    try
                    {
                        int result = steamSocketsNative.CloseContext(steamSocketsContextToken);
                        if (result != (int)EgmNetResult.EGMT_OK)
                            LogBoth("Steam sockets context close returned "
                                + SteamSocketsNative.DescribeResult(result) + ".");
                    }
                    catch (Exception error)
                    {
                        steamBridgeState.steamSocketsFaulted = true;
                        steamRoomDisposition.RecordError(error.Message);
                    }
                    steamSocketsContextToken = 0UL;
                }
                try { steamSocketsNative.Dispose(); }
                catch (Exception error) { steamRoomDisposition.RecordError(error.Message); }
                steamSocketsNative = null;
            }
            steamBridgeState.steamSocketsProbeSummary = "";
        }

        // ---- 计划 6.2–6.6：Sockets 的会话流程 -------------------------------
        //
        // 与 Legacy 的根本差别：这里**没有一件事是同步的**。`BeginConnect` 成功只代表"尝试已创建"，
        // `AcceptConnection` 成功只代表"已接受"，真正的连通性来自连接事件泵里的 `Connected`。
        // 所以主机 listener、客户端连接、重连三件事都拆成"发起"与"完成"两半，中间靠下面这些
        // 记账字段维系；任一步失败都显式上报，绝不静默落到 Legacy（计划 4.2/5.3）。

        // 计划 6.2：主机 listener 的建立。poll group 与 listener 两个句柄由 adapter 自己管，
        // 这里只认"两个都建好了"这一件事——失败**不**留下 half-open 的主机状态，也不让房间
        // 显示成"可加入"却在等某个隐式 listener。
        private bool BeginSteamHostListener(out string error)
        {
            error = "";
            if (SelectedSteamBackendKind() == SteamBackendKind.Sockets)
            {
                if (steamSocketsTransport == null)
                {
                    error = "the sockets transport is not installed";
                    return false;
                }
                if (steamSocketsTransport.GetStats().Listening != 0) return true;
                // An incoming peer is not known at listener creation. Do not share ICE candidates here.
                if (!steamSocketsRoomPolicy.Configure(steamSocketsTransport, false, out error)) return false;
                steamSocketsOperation++;
                if (!steamSocketsTransport.BeginListen(SteamSocketsVirtualPort, steamSocketsOperation, out error))
                    return false;
                LogBoth("Steam sockets listener open: virtualPort=" + SteamSocketsVirtualPort
                    + " operation=" + steamSocketsOperation);
                return true;
            }
            if (steamTransport == null)
            {
                error = "the legacy transport is not installed";
                return false;
            }
            if (!steamTransport.Listen())
            {
                error = "listen-refused";
                return false;
            }
            return true;
        }

        // 计划 6.4/6.5：客户端**发起**连接。成功只代表尝试已创建——这里不 `NoteTransportOpened`、
        // 不发 HELLO、不置 `sessionStarted`：那些都属于"完成绑定之后"的业务层。
        private bool StartSteamClientConnect(ulong host, bool recovering)
        {
            if (SelectedSteamBackendKind() != SteamBackendKind.Sockets) return false;
            // 计划 7.4：正在离开时不再发起新连接（离场/被踢之后的自动重连由恢复流程决定，不由这里抢先）。
            if (steamLobby != null && steamLobby.Phase == SteamLobbyPhase.Leaving)
            {
                steamRoomDisposition.RecordError("the Steam session is leaving; refusing a new connect attempt.");
                return false;
            }
            if (!UseSteamTransport()) return false;
            if (steamSocketsTransport == null)
            {
                steamRoomDisposition.RecordError("Steam sockets transport unavailable.");
                SetSteamEvent("transport-not-selected");
                return false;
            }
            // 计划 7.1：已经有在途尝试就等它，**不**每帧重复 ConnectP2P；新尝试由退避驱动。
            if (steamSocketsFlow == null)
                steamSocketsFlow = new SteamConnectFlow(SteamSocketsConnectTimeoutSeconds);
            if (steamSocketsFlow.HasActiveAttempt)
            {
                steamRoomDisposition.RecordError("a Steam connect attempt is already in flight.");
                return false;
            }
            string error = "";
            bool allowIce = SteamSocketsRoomPolicy.AllowFriendIce(steamLobbyId, new CSteamID(host), true);
            if (!steamSocketsRoomPolicy.Configure(steamSocketsTransport, allowIce, out error))
            {
                steamRoomDisposition.RecordError(error);
                return false;
            }
            steamSocketsOperation++;
            // 计划 6.4：尝试编号与"是否恢复"一起写进**记录**；完成分支只读这条记录。
            long attempt = steamSocketsFlow.Begin(host, steamSocketsOperation, recovering, out error);
            if (attempt == 0L)
            {
                steamRoomDisposition.RecordError("Steam connect was not started: " + error);
                return false;
            }
            steamSocketsAttempt = attempt;
            PeerHandle pending;
            if (!steamSocketsTransport.BeginConnect(host, SteamSocketsVirtualPort, steamSocketsOperation,
                attempt, out pending, out error))
            {
                steamSocketsFlow.Fail(attempt, "connect-refused");
                steamRoomDisposition.RecordError("Steam connect failed: " + error);
                return false;
            }
            // 计划 7.1：拿到有效句柄才记 deadline，此时仍在 Connecting，**不**算完成。
            if (!steamSocketsFlow.RecordPeer(attempt, pending, Time.realtimeSinceStartup, out error))
            {
                steamSocketsFlow.Fail(attempt, "peer-not-recorded");
                steamRoomDisposition.RecordError("Steam connect failed: " + error);
                return false;
            }
            // R05（细则 §6.1）：完成绑定必须核验"连到的就是这个 host"，所以发起时先记下预期值。
            steamSocketsAttemptHost = host;
            steamSocketsAttemptsStarted++;
            connectionState.SetLinkWithError(LinkState.Connecting, "");
            LogBoth("Steam sockets connect started: host=" + host.ToString(CultureInfo.InvariantCulture)
                + " virtualPort=" + SteamSocketsVirtualPort + " operation=" + steamSocketsOperation
                + " attempt=" + attempt + " peer=" + pending
                + " deadline=" + SteamSocketsConnectTimeoutSeconds.ToString("0", CultureInfo.InvariantCulture)
                + "s" + (recovering ? " (reconnect)" : ""));
            return true;
        }

        // 计划 6.4：创建失败/超时/握手前被拒都走这里。对**仍匹配的**操作报失败，恢复尝试则回到
        // 既有退避（六次、0.5s 起、上限 8s）；不把旧状态带进新尝试。
        private void FailSteamConnectAttempt(bool recovering, string reason)
        {
            // 失败先作废当前尝试记录：此后到达的迟到事件不再属于任何当前尝试（计划 5.4/7.2）。
            if (steamSocketsFlow != null) steamSocketsFlow.Fail(steamSocketsAttempt, reason);
            string message = recovering
                ? "Steam reconnect attempt failed: " + reason
                : "Steam connect failed: " + reason;
            if (recovering)
            {
                steamRoomDisposition.RecordError(message);
                // D1-P0-3: invalidate cached lobby membership and request fresh lobby data so asymmetric
                // host-side member-left is detected on the next reconnect tick instead of looping socket-only.
                steamDirectoryVisibility.InvalidateMembership();
                if (steamLobbyId.m_SteamID != 0UL)
                {
                    try { SteamMatchmaking.RequestLobbyData(steamLobbyId); }
                    catch (Exception) { }
                }
                double delay;
                if (!steamLobby.BeginReconnect(Time.realtimeSinceStartup, out delay))
                {
                    LeaveSteamLobby("reconnect-exhausted");
                    return;
                }
                LogBoth("Steam reconnect failed (" + reason + "); next attempt in "
                    + delay.ToString("0.00", CultureInfo.InvariantCulture) + "s.");
                return;
            }
            if (steamLobby != null) steamLobby.NoteTransportOpened(false, reason);
            LeaveSteamLobby(reason);
            steamRoomDisposition.RecordError(message);
            SetSteamEvent("transport-failed:" + reason);
            LogBoth(steamError);
        }

        // 计划 6.6：连接事件的消费点。它必须在**业务传输就绪判断之前**运行（见 `PumpReceive`
        // 顶部那个 `TransportReady` 守卫）——否则会话会永远等一个还没被处理过的 `Connected`。
        private void TickSteamSocketsFlow()
        {
            if (SelectedSteamBackendKind() != SteamBackendKind.Sockets || steamSocketsTransport == null) return;
            // 计划 7.3（d）：把"回调间隔"与"业务心跳/网络状态"分开记。长时间没有 tick（地图加载、
            // 主线程卡顿）不是网络事件：这里只累计读数，并把超时判定顺延**停顿本身**的时长。
            double flowNow = Time.realtimeSinceStartup;
            if (steamBridgeState.steamLastFlowAt >= 0d)
            {
                double gap = flowNow - steamBridgeState.steamLastFlowAt;
                if (gap > SteamCallbackStallSeconds)
                {
                    steamBridgeState.steamCallbackGaps++;
                    if (gap > steamBridgeState.steamWorstCallbackGapSeconds) steamBridgeState.steamWorstCallbackGapSeconds = gap;
                    double defer = gap > SteamSocketsConnectTimeoutSeconds
                        ? SteamSocketsConnectTimeoutSeconds : gap;
                    double grace = flowNow + defer;
                    if (grace > steamTimeoutGraceUntil) steamTimeoutGraceUntil = grace;
                    LogBoth("Steam flow callback gap " + gap.ToString("0.00", CultureInfo.InvariantCulture)
                        + "s (level loading or a stall); the connect timeout is deferred by "
                        + defer.ToString("0.00", CultureInfo.InvariantCulture) + "s.");
                }
            }
            steamBridgeState.steamLastFlowAt = flowNow;
            steamSocketsTransport.PumpEvents();
            // R01：泵失败必须在这里结束会话。旧实现只把错误留在 adapter 的 lastError 里，
            // 上层会继续等满 20 秒连接超时（审查 W01 的观察点：-10 被静默吞掉）。
            if (steamSocketsTransport.HasFatalError)
            {
                string error = steamSocketsTransport.LastError;
                // 闩锁必须**先**置位：Leave/Uninstall 会让本帧后续的自动安装检查重新触发，
                // 不先挡住就会立刻重装、重装后又泵出同一个故障，形成抖动循环。
                steamBridgeState.steamSocketsFaulted = true;
                bool hadLobby = steamLobby != null;
                LeaveSteamLobby("sockets-pump-failed");
                if (!hadLobby)
                {
                    try { ClearSteamParticipantBindings(); } catch { }
                    try { CloseSteamTransportSessions(); } catch { }
                    if (activeTransportKind == TransportKind.Steam && (IsClient || hosting || sessionStarted))
                    {
                        bool wasInRunFallback = sessionStarted;
                        ReleaseRecoveryProtection();
                        ResetLocalSessionState();
                        if (wasInRunFallback)
                        {
                            try { SaveManager.DeleteCurrentSlotMidGameSave(); }
                            catch (Exception saveError) { LogBoth("Failed to delete multiplayer mid-game save: " + saveError.Message); }
                        }
                        if (udpTransport != null && !listenFailed)
                        {
                            stateCoalescer.Clear();
                            hostTransportSelection.ReturnToUdpAfterSteam(this);
                        }
                        connectionState.SetLinkError(MenuText("Steam network connection failed; returned to main menu.",
                            "Steam 网络连接失败，已返回主菜单。"));
                        SetSteamNotice(linkError, 8f);
                        if (!leavingSession && wasInRunFallback && GameManager.HasInstance && GameManager.Instance != null
                            && !GameManager.Instance.IsFoyer)
                        {
                            if (GameManager.Instance.IsLoadingLevel)
                                steamRoomDisposition.DeferMenuReturn();
                            else
                            {
                                if (GameManager.Instance.IsPaused) GameManager.Instance.ForceUnpause();
                                GameManager.Instance.LoadMainMenu();
                                sessionAdmission.RequestMenuReopenAfterLeave();
                            }
                        }
                    }
                }
                UninstallSteamBridge();
                steamRoomDisposition.RecordError(error);
                SetSteamEvent("sockets-pump-failed");
                LogBoth("Steam sockets pump failed; the sockets backend stays latched off until an explicit retry "
                    + "or a mod reload: " + error);
                return;
            }
            SteamPeerEvent ev;
            while (steamSocketsTransport.TryDequeueEvent(out ev)) HandleSteamSocketsEvent(ev);
            TickSteamConnectTimeout();
            TickSteamInboundHandshakeTimeout(flowNow);
        }

        private void TickSteamInboundHandshakeTimeout(double now)
        {
            if (now < steamTimeoutGraceUntil) return;
            foreach (KeyValuePair<PeerHandle, double> handshake in pendingInboundHandshakeAt)
                if (now - handshake.Value >= PeerTimeout) expiredInboundHandshakes.Add(handshake.Key);
            for (int i = 0; i < expiredInboundHandshakes.Count; i++)
            {
                PeerHandle handle = expiredInboundHandshakes[i];
                pendingInboundHandshakeAt.Remove(handle);
                DropDeferredPacketsFrom(handle);
                if (hybridHostTransport != null) hybridHostTransport.ForgetPeer(handle);
                steamSocketsTransport.Close(handle, DisconnectReason.Timeout);
            }
            expiredInboundHandshakes.Clear();
        }

        private void TickSteamConnectTimeout()
        {
            if (steamSocketsFlow == null || !steamSocketsFlow.HasActiveAttempt) return;
            double now = Time.realtimeSinceStartup;
            // 计划 7.3 第 6 条：帧停顿（地图加载、主线程被占住）不是"网络超时"。停顿记在
            // `steamTimeoutGraceUntil` 里，本 tick 不判超时；grace 只等于停顿本身的时长，不会
            // 把真故障无限期藏起来。
            if (now < steamTimeoutGraceUntil) return;
            SteamConnectFlow.AttemptRecord expired;
            string expireError;
            // 计划 7.1：有有效句柄才记 deadline；没句柄的尝试没有可超时的时刻。
            if (!steamSocketsFlow.TryExpire(now, out expired, out expireError)) return;
            // 超时的尝试要真的关掉：留着它会让下一个 attempt 与它抢同一个 native 句柄空间。
            steamSocketsTransport.Close(expired.Peer, DisconnectReason.Timeout);
            LogBoth("Steam sockets connect attempt " + expired.Attempt.ToString(CultureInfo.InvariantCulture)
                + " timed out after " + SteamSocketsConnectTimeoutSeconds.ToString("0", CultureInfo.InvariantCulture)
                + "s.");
            FailSteamConnectAttempt(expired.Recovering, "connect-timeout");
        }

        private void HandleSteamSocketsEvent(SteamPeerEvent ev)
        {
            steamSocketsEventsSeen++;
            // 计划 5.4/7.2：native 句柄会复用，只有**代次**能说明这条事件属于哪一次尝试。尝试句柄是
            // 进程唯一且不复用的，代次在这里是第二道锁：代次不符的事件绝不当成"我的"。
            // R03/R04（细则 §4.4）：这里必须**真的丢掉**，不能只记账 —— 否则新 record 会把旧回调
            // "洗成"当前 attempt，旧连接的终态还能让当前连接失效。入站事件带 AttemptGeneration == 0，
            // 但同样必须属于**当前 listener 的那一次 operation**，否则一样丢弃。
            if (ev.OperationGeneration != steamSocketsOperation
                || (ev.AttemptGeneration != 0 && ev.AttemptGeneration != steamSocketsAttempt))
            {
                steamSocketsStaleEvents++;
                return;
            }
            PeerHandle pending;
            bool mine = steamSocketsFlow != null
                && steamSocketsFlow.TryGetPeer(steamSocketsAttempt, out pending)
                && ev.Peer.IsValid && ev.Peer.Equals(pending);
            if (ev.Kind == SteamPeerEventKind.Connected)
            {
                if (mine) CompleteSteamClientBinding(ev);
                else NoteSteamInboundConnected(ev);
                return;
            }
            if (ev.Kind == SteamPeerEventKind.IncomingConnection)
            {
                AdmitSteamIncoming(ev);
                return;
            }
            if (mine)
            {
                // 计划 6.4：这次尝试是不是恢复尝试，只由**它自己的记录**回答。
                bool recovering = steamSocketsFlow.IsRecovery(steamSocketsAttempt);
                FailSteamConnectAttempt(recovering,
                    ev.Kind == SteamPeerEventKind.Failed ? "connect-failed" : "connect-closed");
                return;
            }
            // R05（细则 §6.3）：断开范围处理。先记账（诊断不丢），再按角色**只处理这一条连接**：
            // 主机走超时清理（保留席位与原身份等重连），客户端只认已绑定 peer 并保留稳定 host/journal。
            LogBoth("Steam sockets peer " + (ev.Kind == SteamPeerEventKind.Failed ? "failed" : "closed")
                + ": peer=" + ev.Peer + " reason=" + ev.EndReason
                + (string.IsNullOrEmpty(ev.EndDebug) ? "" : " debug=" + ev.EndDebug));
            if (SteamIsHostSide())
            {
                HandleSteamHostPeerDisconnected(ev.Peer);
                return;
            }
            if (IsClient && steamBoundPeerHandle.Matches(ev.Peer))
                NoteSteamBoundPeerDisconnected(ev);
        }

        // 计划 6.3：入站 Connecting 的准入。连接级准入用**成员/预期对端**逻辑
        // （`IsSteamControlPeer`），不能用只允许 SessionHandshake/Playing 的数据包授权函数——
        // 新连接还没握手，那样会被自己拒掉。身份取 SDK 报的 remote identity；消息里的
        // SteamID/昵称/metadata 都覆盖不了它。
        private void AdmitSteamIncoming(SteamPeerEvent ev)
        {
            PeerHandle peer = ev.Peer;
            if (steamSocketsTransport == null || !peer.IsValid) return;
            if (ev.RemoteSteamId == 0UL)
            {
                RefuseSteamIncoming(peer, "no-remote-identity", DisconnectReason.ProtocolError);
                return;
            }
            string id = SteamIdText(ev.RemoteSteamId);
            if (!SteamIsHostSide())
            {
                // 计划 6.3 第 2 条：客户端不接受其他客户端发起的连接。
                RefuseSteamIncoming(peer, "client-side-inbound:" + id, DisconnectReason.LocalClose);
                return;
            }
            if (id == OwnSteamId())
            {
                RefuseSteamIncoming(peer, "self-connection", DisconnectReason.LocalClose);
                return;
            }
            if (!IsSteamControlPeer(id))
            {
                RefuseSteamIncoming(peer, "not-an-expected-peer:" + id, DisconnectReason.LocalClose);
                return;
            }
            PeerHandle existing;
            // 审查 R02：必须把**当前这条**入站记录排除掉，否则第一个入站请求（自己也已经在
            // 记录表里、状态 Connecting）会被自己判成重复连接直接拒掉。
            // 若旧句柄已是业务 peer（例如切层 30s 超时窗口内客机断线重连），放行新入站进入待握手队列，
            // 由业务层 HandleHello 校验通过后原子替换旧句柄，避免 30s > 23.5s 导致客机耗尽重连被踢回主菜单。
            if (steamSocketsTransport.HasLivePeerForSteamId(ev.RemoteSteamId, peer, out existing)
                && !peers.ContainsKey(existing))
            {
                RefuseSteamIncoming(peer, "duplicate-connection:" + id, DisconnectReason.LocalClose);
                return;
            }
            if (steamSocketsTransport.GetStats().IncomingPending > SteamSocketsPendingInboundLimit)
            {
                RefuseSteamIncoming(peer, "too-many-pending:" + id, DisconnectReason.LocalClose);
                return;
            }
            string error = "";
            bool allowIce = steamRoomVisibility == SteamRoomVisibility.Friends && !lobbyRemovedSteamIds.Contains(id)
                && SteamSocketsRoomPolicy.AllowFriendIce(steamLobbyId, new CSteamID(ev.RemoteSteamId), false);
            if (!steamSocketsTransport.TryAcceptIncoming(peer, allowIce, out error))
            {
                RefuseSteamIncoming(peer, "accept-failed:" + error, DisconnectReason.LocalClose);
                return;
            }
            // accept 只代表"已接受"，**不等于** Connected：业务流量仍然等 Connected 与 Hello。
            LogBoth("Steam sockets inbound accepted: peer=" + peer + " steamId=" + id
                + " token=" + ev.ConnectionToken + " (waiting for Connected)");
        }

        // 计划 6.3 第 8 条：任何校验失败都**显式关闭**，不能放着等它自己超时。
        private void RefuseSteamIncoming(PeerHandle peer, string reason, DisconnectReason close)
        {
            steamSocketsIncomingRefused++;
            LogBoth("Steam sockets inbound refused: peer=" + peer + " reason=" + reason);
            if (steamSocketsTransport != null) steamSocketsTransport.Close(peer, close);
        }

        // 入站连接真的 Connected：主机侧**只**记账——slot 准入仍由业务层的 Hello 决定（计划 6.4），
        // 这里不建 business peer、不设 manual peer。
        private void NoteSteamInboundConnected(SteamPeerEvent ev)
        {
            if (steamSocketsTransport == null) return;
            if (ev.AttemptGeneration == 0) pendingInboundHandshakeAt[ev.Peer] = Time.realtimeSinceStartup;
            ulong steamId;
            string id = steamSocketsTransport.TryGetSteamId(ev.Peer, out steamId)
                ? SteamIdText(steamId) : "?";
            LogBoth("Steam sockets inbound connected: peer=" + ev.Peer + " steamId=" + id
                + " (slot admission happens at the business handshake)");
        }

        // 计划 6.4/6.5：客户端**完成**绑定。只有事件匹配当前 attempt 且连接确实 Connected 才走到
        // 这里；`sessionStarted` 仍由业务握手设置，重复的 Connected 也不会再换 admission id
        // （`SetManualPeer` 只在句柄真的变了时才换）。
        private void CompleteSteamClientBinding(SteamPeerEvent ev)
        {
            if (steamSocketsTransport == null) return;
            // 计划 6.4：本次是不是恢复尝试，由**事件匹配到的那条记录**回答，不读任何全局标志。
            bool recovering = steamSocketsFlow != null && steamSocketsFlow.IsRecovery(steamSocketsAttempt);
            if (ev.RemoteSteamId == 0UL || !steamSocketsTransport.IsPeerConnected(ev.Peer))
            {
                steamSocketsTransport.Close(ev.Peer, DisconnectReason.ProtocolError);
                FailSteamConnectAttempt(recovering, "connected-without-identity");
                return;
            }
            string id = SteamIdText(ev.RemoteSteamId);
            // R05（细则 §6.1）：绑定只认**这一次尝试预期的那个 host**——不能只判断"它是任意合法成员"，
            // 否则任何合法成员（换了次序/换了名字）都能把客户端绑走。
            if (!IsExpectedSteamMember(id) || steamSocketsAttemptHost == 0UL
                || ev.RemoteSteamId != steamSocketsAttemptHost)
            {
                // 出站尝试连到的对端也必须是**仍然是预期的那个**（host 换人了就重来，而不是接着用）。
                steamSocketsTransport.Close(ev.Peer, DisconnectReason.LocalClose);
                FailSteamConnectAttempt(recovering, "unexpected-peer:" + id);
                return;
            }
            // 房主已经换人：走原来的拒绝/恢复流程，**不**换绑新房主。
            ulong lobbyHost;
            if (steamLobby == null || !ulong.TryParse(steamLobby.HostSteamId, out lobbyHost)
                || lobbyHost != ev.RemoteSteamId)
            {
                steamSocketsTransport.Close(ev.Peer, DisconnectReason.LocalClose);
                FailSteamConnectAttempt(recovering, "host-changed:" + id);
                return;
            }
            PeerHandle target = ev.Peer;
            // 计划 6.5 / T02 / T03：完成只认一次。重复的、迟到的 Connected 不得再绑定一次 peer，
            // 也不得再换一次 admission id（那会让正在进行的握手失效）；被拒绝时不改动任何状态。
            SteamConnectFlow.AttemptRecord completed;
            string completeError = "";
            if (steamSocketsFlow == null
                || !steamSocketsFlow.CompleteOnce(steamSocketsAttempt, out completed, out completeError))
            {
                LogBoth("Steam sockets Connected without a current attempt ignored: peer=" + target
                    + " reason=" + (steamSocketsFlow == null ? "no attempt record" : completeError));
                return;
            }
            // 完成分支的"是否恢复"以记录为准（计划 6.4）。
            recovering = completed.Recovering;
            if (recovering)
            {
                // R05（细则 §6.2）：重连必须**换绑到新句柄**并复用恢复重置；失败仍能调度下一次退避。
                // 注意 §7.1：退避由 lobby 的 `BeginReconnect` 安排，不依赖桥里"有没有在途尝试"。
                if (!RebindSteamClientForReconnect(target, ev.RemoteSteamId))
                {
                    steamSocketsTransport.Close(target, DisconnectReason.ProtocolError);
                    FailSteamConnectAttempt(true, "reconnect-rebind-failed");
                    return;
                }
                if (steamLobby != null) steamLobby.NoteReconnectEstablished();
                LogBoth("Steam sockets reconnect established: peer=" + target + " steamId=" + id);
                return;
            }
            // 恢复入口若已经负责绑定（同一句柄的重连），这里不再重复清状态。
            if (ReconnectCurrentClient(target)) return;
            PrepareClientRecovery(target);
            ClearPeerState();
            ClearEnemies();
            sessionAuthority.PrepareJoin();
            SetManualPeer(target);
            // R05（细则 §6.1）：首次成功绑定记下"这一局认的 host/peer"，之后重连必须核验同一个 host。
            steamSocketsBoundHost = ev.RemoteSteamId;
            steamBoundPeerHandle.Bind(target);
            connectionState.SetLinkWithError(LinkState.Connecting, "");
            connectionState.SetSinceLastRx(999f);
            runIdentityHello.RequestImmediateHello();
            // 加入进度从此由既有的连接链路报告（`mySlot>0 && link==Connected` 才进前厅）。
            networkMenuJoinView.ClearSteamJoin();
            if (steamLobby != null) steamLobby.NoteTransportOpened(true, "sockets-connected");
            SetSteamEvent("transport-open");
            LogBoth("Steam sockets client session: host=" + id + " peer=" + target
                + " transport=" + TransportName(activeTransportKind)
                + " limit=" + SteamTransportLimitText());
        }

        // R05（细则 §6.3）：客户端已绑定的那条连接断了。只对**绑定的那个 peer** 报会话失败，
        // 保留稳定 host（`steamSocketsBoundHost`）、有效 journal 与会话身份；相位推回 Connecting，
        // 退避交给既有的 `TickSteamReconnect`——**不**在回调里递归 Connect。
        private void NoteSteamBoundPeerDisconnected(SteamPeerEvent ev)
        {
            if (steamLobby != null) steamLobby.NoteSessionFailure("sockets-bound-peer-closed");
            steamBoundPeerHandle.Clear();
            if (IsClient)
            {
                connectionState.SetSinceLastRx(PeerTimeout);
                connectionState.SetLinkWithError(LinkState.Connecting, "");
            }
            LogBoth("Steam sockets bound peer lost: peer=" + ev.Peer + " reason=" + ev.EndReason
                + "; the stable host and the recovery journal are kept for the reconnect backoff.");
        }

        private void HandleSteamClientPeerTimeout()
        {
            if (activeTransportKind != TransportKind.Steam) return;
            if (SelectedSteamBackendKind() == SteamBackendKind.Sockets)
            {
                steamBoundPeerHandle.Clear();
                if (activeTransport != null) activeTransport.Close(manualPeer, DisconnectReason.Timeout);
            }
            if (steamLobby != null
                && steamLobby.Phase != SteamLobbyPhase.Suspended
                && steamLobby.Phase != SteamLobbyPhase.Reconnecting)
            {
                steamLobby.NoteSessionFailure("peer-timeout");
            }
        }

        // R05（细则 §6.3）：主机侧的连接终态只处理**这一条**连接。必须复用超时清理那条路
        // （`DropConnection(..., "expired")` 保留席位与原身份，等对应客户端重连），**禁止**调用显式
        // 离开的 `HandlePeerLeaveRequest`——它会 `ReleaseDepartedSeat`，把本该留给重连恢复的席位释放掉。
        // 也不关 host listener、不动其他客户端。
        private void HandleSteamHostPeerDisconnected(PeerHandle handle)
        {
            pendingInboundHandshakeAt.Remove(handle);
            Peer old;
            if (!peers.TryGetValue(handle, out old) || old == null) return;
            RemovePeerAndRetire(handle);
            DropDeferredPacketsFrom(handle);
            if (TryHoldLobbySeat(handle, old)) return;
            DropConnection(handle, old, "expired");
        }

        // 当前 Steam 后端的载荷上限（主机/客户端两条会话入口的日志共用一处取值）。
        private string SteamTransportLimitText()
        {
            ITransport instance = SelectedSteamTransportInstance();
            return (instance == null ? 0 : instance.MaxDatagramBytes) + "B";
        }

        private static string SteamIdText(ulong steamId)
        {
            return steamId.ToString(CultureInfo.InvariantCulture);
        }

        // 游戏自己的 Awake 已完成 Steam 初始化。只唤醒下次主线程 Tick，不在菜单或
        // Steam 回调里装桥；已安装与安装失败的退避均不重置。若 Awake 更早，首次 Tick 照旧探测。
        private static void SteamManagerAwakePostfix(bool ___m_bInitialized)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (___m_bInitialized && plugin != null && !plugin.steamBridgeState.steamSocketsFaulted &&
                (!plugin.steamBridgeInstalled || (plugin.steamLobby != null && !plugin.steamLobby.SteamEntryAvailable
                    && plugin.steamAvailabilityReason != "bridge-install-failed"
                    && plugin.steamAvailabilityReason != SteamGameBridge.InstallFailure)))
                plugin.steamBridgeState.steamAvailabilityRetryAt = 0f;
        }

        private void InstallSteamBridge()
        {
            if (steamBridgeInstalled) return;
            // R01：闩锁存在时任何安装入口都直接拒绝（含菜单、探测、5 秒重试），
            // 唯一例外是 `RetryFaultedSteamSockets()` 先清闩锁再调用。
            if (steamBridgeState.steamSocketsFaulted)
            {
                steamRoomDisposition.RecordError("Steam sockets backend is faulted; an explicit retry or a mod reload is required.");
                SetSteamEvent("sockets-faulted");
                return;
            }
            bool available = SteamRuntimeReady(out steamAvailabilityReason);
            steamLobby = new SteamLobbySession(available);
            steamBridgeInstalled = true;
            steamLastEvent = available ? "steam-ready" : "steam-unavailable";
            ReadSteamCommandLine();
            if (!available)
            {
                LogBoth("Steam lobby bridge installed UNAVAILABLE: reason=" + steamAvailabilityReason
                    + " (IP entries stay usable).");
                return;
            }
            try
            {
                steamBridgeState.steamJoinRequested = Callback<GameLobbyJoinRequested_t>.Create(OnSteamGameLobbyJoinRequested);
                steamRoomPresence.Install(ReceiveSteamLobbyInvite);
                steamBridgeState.steamChatUpdate = Callback<LobbyChatUpdate_t>.Create(OnSteamLobbyChatUpdate);
                if (SelectedSteamBackendKind() == SteamBackendKind.Sockets)
                {
                    // 计划 6.1：Sockets 后端**不注册** P2PSessionRequest/ConnectFail，也不调
                    // AllowP2PPacketRelay——入站连接走 Sockets 的显式 accept 流程（计划 6.3），
                    // 中继由 SDR 自己决定。装不成功就抛，下面的 catch 做对称清理。
                    InstallSteamSocketsBackend();
                }
                else
                {
                    steamBridgeState.steamSessionRequest = Callback<P2PSessionRequest_t>.Create(OnSteamP2PSessionRequest);
                    steamBridgeState.steamSessionFail = Callback<P2PSessionConnectFail_t>.Create(OnSteamP2PSessionConnectFail);
                    // NAT 交给 Steam；"允许 relay"只是允许，不等于已经中继（计划 16.3），
                    // 真的有没有中继要看 `GetP2PSessionState().m_bUsingRelay` 的读数。
                    SteamNetworking.AllowP2PPacketRelay(true);
                    steamBridgeState.steamRelayWarmup.RequestOnce(SteamSocketsBridgePath(), SteamSocketsBridgeRoot(), LogBoth);
                }
                steamContentHash = LocalContentFingerprint().ToString("X8", CultureInfo.InvariantCulture);
                string identity = OwnSteamId();
                LogBoth("Steam lobby bridge installed: available=True own=" + (identity.Length == 0 ? "none" : identity)
                    + " app=" + SteamUtils.GetAppID().m_AppId + " content=" + steamContentHash
                    + " backend=" + TransportName(TransportKind.Steam)
                    + " capability=" + ActiveSteamTransportCapability
                    + " callbacks=lobby-created/lobby-enter/join-requested/rich-presence-join/chat-update"
                    + (SelectedSteamBackendKind() == SteamBackendKind.Sockets
                        ? "+sockets-context" : "/p2p-request/p2p-fail"));
                steamRoomDisposition.ClearError();
            }
            catch (Exception error)
            {
                // Partial callback installation is not availability; allow the existing retry loop to recover.
                UninstallSteamBridge();
                steamLobby = new SteamLobbySession(false);
                steamBridgeInstalled = true;
                if (steamAvailabilityReason != SteamGameBridge.InstallFailure) steamAvailabilityReason = "bridge-install-failed";
                steamBridgeState.steamAvailabilityRetryAt = Time.unscaledTime + 5f;
                steamRoomDisposition.RecordError(SteamAvailabilityDetail());
                SetSteamEvent("install-failed:" + error.Message);
                LogBoth("Steam lobby bridge install failed: " + error.Message);
            }
        }

        private void UninstallSteamBridge()
        {
            cachedOwnSteamId = 0UL;
            cachedOwnSteamIdText = "";
            try { steamRoomPresence.Uninstall(); }
            catch (Exception error) { steamRoomDisposition.RecordError(error.Message); }
            CancelSteamMembershipRecovery();
            CancelSteamDirectory();
            directoryLocations.Dispose();
            steamPendingCreates.CancelAll();
            steamPendingJoins.CancelAll();
            steamBridgeInstalled = false;
            try
            {
                if (steamBridgeState.steamJoinRequested != null) steamBridgeState.steamJoinRequested.Unregister();
                if (steamBridgeState.steamChatUpdate != null) steamBridgeState.steamChatUpdate.Unregister();
                if (steamBridgeState.steamSessionRequest != null) steamBridgeState.steamSessionRequest.Unregister();
                if (steamBridgeState.steamSessionFail != null) steamBridgeState.steamSessionFail.Unregister();
            }
            catch (Exception error) { steamRoomDisposition.RecordError(error.Message); }
            steamBridgeState.steamJoinRequested = null; steamBridgeState.steamChatUpdate = null;
            steamBridgeState.steamSessionRequest = null; steamBridgeState.steamSessionFail = null;
            // Sockets 后端关闭 context，但已验证的 DLL 保持进程常驻。
            // 计划 7.4 第 7 步：逐步隔离——某一步抛异常不许跳过后面的清理。
            try { UninstallSteamSocketsBackend(); }
            catch (Exception error) { steamRoomDisposition.RecordError(error.Message); }
            UninstallSteamLegacyBackend();
            // R05（细则 §6.1）：卸载 = 这一局彻底结束，绑定与在途尝试的 host/peer 一并清零。
            if (steamSocketsFlow != null) steamSocketsFlow.Clear();
            steamSocketsAttemptHost = 0UL;
            steamSocketsBoundHost = 0UL;
            steamBoundPeerHandle.Clear();
        }

        private void UninstallSteamLegacyBackend()
        {
            if (steamTransport == null) return;
            if (ReferenceEquals(activeTransport, steamTransport))
                hostTransportSelection.UnbindSteam(this);
            steamBackendTransportSlots.RetireLegacy(steamRoomDisposition);
        }

        private void SetSteamEvent(string what)
        {
            steamLastEvent = what;
        }

        private void NoteSteamCallback(string what, bool stale)
        {
            steamCallbacks++;
            if (stale) { steamStaleResults++; steamLastEvent = "stale:" + what; return; }
            steamLastEvent = what;
        }

        // ---- 主机侧：建 lobby（计划 16.2 第 2、3 条）-------------------------

        // 只有带显式名字与可见性的版本：设计 §7 要求建房前必须选可见性，调用方必须自己说清楚，
        // 不允许这里替它猜一个"当前选择"——那正是单账号探针被静默拒掉过的地方。
        private bool BeginSteamHostLobby(string name, SteamRoomVisibility visibility)
        {
            InstallSteamBridge();
            if (steamLobby == null) return false;
            if (!steamLobby.SteamEntryAvailable)
            {
                steamRoomDisposition.RecordError(SteamAvailabilityDetail());
                SetSteamEvent("unavailable");
                return false;
            }
            if (visibility == SteamRoomVisibility.Unselected || SteamRoomText.Clean(name, 64).Length == 0)
            { steamRoomDisposition.RecordError(MenuText("Choose public or friends only.", "请选择公开或仅好友可见。")); return false; }
            if (visibility == SteamRoomVisibility.Public && SelectedSteamBackendKind() != SteamBackendKind.Sockets)
            { steamRoomDisposition.RecordError(MenuText("Legacy P2P supports friends-only rooms.", "Legacy P2P 仅支持好友房。")); return false; }
            if (hosting || HasManualPeer || sessionStarted || steamPendingCreates.Count >= 4
                || steamLobby.Phase != SteamLobbyPhase.Idle) return false;
            uint content = LocalContentFingerprint();
            if (content == 0) { steamRoomDisposition.RecordError(MenuText("Game content is still loading.", "游戏内容仍在加载，请稍后重试。")); return false; }
            steamContentHash = content.ToString("X8", CultureInfo.InvariantCulture);
            steamRoomName = SteamRoomText.Clean(name, 64);
            steamDirectoryVisibility.SelectRoomVisibility(visibility);
            string own = OwnSteamId();
            if (string.IsNullOrEmpty(own)) { SetSteamEvent("no-steam-id"); return false; }
            steamOperation = steamLobby.BeginCreateLobby(own);
            steamHostId = new CSteamID(OwnSteamIdValue());
            SteamLobbyCalls<LobbyCreated_t>.Slot result = null;
            try
            {
                int generation = steamOperation;
                result = steamPendingCreates.Reserve(delegate(LobbyCreated_t value, bool io)
                {
                    HandleSteamLobbyCreated(generation, value, io);
                });
                SteamAPICall_t call = SteamMatchmaking.CreateLobby(
                    visibility == SteamRoomVisibility.Public ? ELobbyType.k_ELobbyTypePublic
                        : ELobbyType.k_ELobbyTypeFriendsOnly, SteamLobbySession.Capacity);
                result.Set(call);
                steamOperationDeadline = Time.unscaledTime + 20f;
            }
            catch (Exception error)
            {
                if (result != null) result.Cancel();
                steamRoomDisposition.RecordError(error.Message);
                steamLobby.HandleLobbyCreated(steamOperation, false, "");
                SetSteamEvent("create-call-failed:" + error.Message);
                return false;
            }
            LogBoth("Steam lobby create requested: " + visibility + " capacity=" + SteamLobbySession.Capacity
                + " gen=" + steamOperation);
            return true;
        }

        private void HandleSteamLobbyCreated(int generation, LobbyCreated_t result, bool ioFailure)
        {
            bool stale = steamLobby == null || steamLobby.OperationGeneration != generation;
            NoteSteamCallback("lobby-created", stale);
            steamCreateResults++;
            if (stale)
            {
                ReleaseStaleSteamLobby(result.m_ulSteamIDLobby);
                return;
            }
            steamOperationDeadline = 0f;
            bool ok = !ioFailure && result.m_eResult == EResult.k_EResultOK && result.m_ulSteamIDLobby != 0UL;
            string lobbyId = result.m_ulSteamIDLobby.ToString(CultureInfo.InvariantCulture);
            LogBoth("Steam lobby created callback: result=" + result.m_eResult + " io=" + ioFailure
                + " lobby=" + (ok ? lobbyId : "none") + " gen=" + steamOperation);
            if (steamLobby == null) return;
            bool accepted = steamLobby.HandleLobbyCreated(generation, ok, lobbyId);
            if (!accepted) { SetSteamEvent("lobby-created-rejected"); return; }
            steamLobbyId = new CSteamID(result.m_ulSteamIDLobby);
            if (!PublishSteamMetadata(steamLobbyId))
            {
                LeaveSteamLobby("publish-failed");
                steamRoomDisposition.RecordError(MenuText("Room publication failed. Please retry.", "房间发布失败，请重试。"));
                return;
            }
            SetSteamEvent("lobby-ready");
        }

        // 计划 16.2 第 3 条：metadata 只放协议/资产能力、host id、非秘密 session 标识、可加入状态。
        // 白名单在状态机那一侧（`SteamLobbyMetadata.TryParse`），这里只负责写和读回验证。
        // 计划 11.2 定的发布顺序：先不可加入 → 写 v=2/t 的草稿（j=false，phase=publishing）并核读回
        // → 把 host session 真的建起来（listener + poll group）→ 再写可加入并核读回
        // → 最后才放开 SDK joinable。任一步失败都保持不可加入：宁可不出现，
        // 也不出现一个"别人看得见进得去、其实没有 listener"的半成品房间。
        private bool PublishSteamMetadata(CSteamID lobby)
        {
            try
            {
                if (!SteamMatchmaking.SetLobbyJoinable(lobby, false)) return false;

                // 传输能力只有一处取值。发布出去的能力串必须与目录侧、加入侧用的是同一个，
                // 否则会出现"房间标签写 sns1、本端却在发 P2P"这种最坏情况（计划 11.1）。
                string capability = ActiveSteamTransportCapability;
                if (string.IsNullOrEmpty(capability))
                {
                    steamMetadataFailed++;
                    SetSteamEvent("metadata-no-transport");
                    return false;
                }

                SteamLobbyMetadata meta = new SteamLobbyMetadata();
                meta.MetadataVersion = SteamLobbyMetadata.SchemaVersion;
                meta.TransportCapability = capability;
                meta.Protocol = WireProtocol.CompatibilityRevision;
                meta.Recovery = RecoveryFormat;
                meta.ContentHash = steamContentHash;
                meta.HostSteamId = OwnSteamId();
                meta.SessionLabel = SteamLobbyMetadata.SanitizeLabel(participantId.ToString("N").Substring(0, 8));

                // 第 2 步：草稿先写 j=false。目录侧看见的是 publishing 且不可加入，
                // 即使有客户端恰好在两次写之间拉目录，也不会看到一个还没 listener 的房间。
                meta.Joinable = false;
                if (!WriteSteamMetadata(lobby, meta, "publishing")) return false;

                SteamLobbyMetadata draft;
                if (!VerifySteamMetadataReadback(lobby, false, out draft)) return false;

                // 第 3 步：真的建成 listener/poll group 之后，才允许把自己标成可加入。
                if (!SteamProbeRequested() && !BeginSteamHostSession()) return false;

                // 第 4/5 步：写回可加入位，再核一次读回；两次都对才放开 SDK joinable。
                meta.Joinable = true;
                if (!WriteSteamMetadata(lobby, meta, "publishing")) return false;
                SteamLobbyMetadata final;
                if (!VerifySteamMetadataReadback(lobby, true, out final)) return false;
                if (!PublishSteamDiscovery("lobby") || !SteamMatchmaking.SetLobbyJoinable(lobby, true)) return false;
                RefreshSteamRoster();
                return true;
            }
            catch (Exception error)
            {
                steamMetadataFailed++;
                steamRoomDisposition.RecordError(error.Message);
                SetSteamEvent("metadata-exception:" + error.Message);
                return false;
            }
        }

        // 写一次 metadata。失败计数与事件名集中在这里，避免两次写各自的错误处理漂移。
        private bool WriteSteamMetadata(CSteamID lobby, SteamLobbyMetadata meta, string phase)
        {
            string text = meta.Serialize();
            bool wrote = SteamMatchmaking.SetLobbyData(lobby, SteamLobbyMetadata.Key, text);
            if (!wrote || !PublishSteamDiscovery(phase))
            {
                steamMetadataFailed++;
                SetSteamEvent("metadata-write-failed");
                return false;
            }
            // 只把"可加入的那一版"记成一次发布：否则计数会把草稿也算进去，读起来像发了两次房间。
            if (meta.Joinable) steamMetadataPublished++;
            LogBoth("Steam lobby metadata published: bytes=" + Encoding.UTF8.GetByteCount(text)
                + " v=" + meta.MetadataVersion + " t=" + meta.TransportCapability
                + " joinable=" + (meta.Joinable ? "1" : "0") + " label=" + meta.SessionLabel
                + " protocol=" + meta.Protocol + " recovery=" + meta.Recovery);
            SetSteamEvent("metadata-published");
            return true;
        }

        // 计划 11.2 的读回验证。写入成功不等于别人读得到（"send success != applied" 的同一条规矩），
        // 而且本端缓存的 meta 不算证据：必须重新 GetLobbyData、重新解析，再完整校验
        // schema/传输能力/协议/恢复/内容/可加入位。
        private bool VerifySteamMetadataReadback(CSteamID lobby, bool expectedJoinable, out SteamLobbyMetadata parsed)
        {
            parsed = null;
            string readBack = SteamMatchmaking.GetLobbyData(lobby, SteamLobbyMetadata.Key);
            string error;
            if (!SteamLobbyMetadata.TryParse(readBack, out parsed, out error))
            {
                steamMetadataFailed++;
                SetSteamEvent("metadata-readback:" + error);
                return false;
            }
            if (!parsed.MatchesCapabilities(WireProtocol.CompatibilityRevision, RecoveryFormat, steamContentHash,
                                            ActiveSteamTransportCapability))
            {
                steamMetadataFailed++;
                SetSteamEvent("metadata-readback-mismatch");
                return false;
            }
            if (parsed.Joinable != expectedJoinable)
            {
                steamMetadataFailed++;
                SetSteamEvent("metadata-readback-joinable");
                return false;
            }
            return true;
        }

        // ---- 加入侧：进 lobby → 校验 metadata → 开 P2P（计划 16.2 第 5 条）----

        private bool TryResolveSteamPeerLobbyId(ulong hostSteamId, out string lobbyId)
        {
            lobbyId = null;
            if (hostSteamId == 0UL || !SteamRuntimeReady()) return false;
            try
            {
                FriendGameInfo_t friendGame;
                if (SteamFriends.GetFriendGamePlayed(new CSteamID(hostSteamId), out friendGame)
                    && friendGame.m_gameID.AppID() == SteamUtils.GetAppID()
                    && friendGame.m_steamIDLobby.IsLobby())
                {
                    lobbyId = friendGame.m_steamIDLobby.m_SteamID.ToString(CultureInfo.InvariantCulture);
                    return true;
                }
            }
            catch (Exception) { }
            return false;
        }

        public bool BeginSteamJoinLobby(string lobbyId)
        {
            steamRoomDisposition.ClearError(); // 重试先清掉上一次的失败提示
            InstallSteamBridge();
            if (steamLobby == null || !steamLobby.SteamEntryAvailable)
            {
                steamRoomDisposition.RecordError(SteamAvailabilityDetail());
                SetSteamEvent("unavailable");
                return false;
            }
            if (hosting || HasManualPeer || sessionStarted || steamLobby.Phase != SteamLobbyPhase.Idle
                || steamPendingJoins.Count >= 4) return false;
            string value = (lobbyId ?? "").Trim();
            ulong parsed;
            CSteamID targetLobby;
            if (!ulong.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out parsed)
                || !SteamJoinTargets.IsLobbySteamId(parsed)
                || !(targetLobby = new CSteamID(parsed)).IsLobby())
            {
                steamRoomDisposition.RecordError(MenuText("Invalid Steam room ID. Paste a Steam lobby ID (not a user SteamID).",
                    "无效的 Steam 房间号，请粘贴 Steam 房间 ID（而非个人 SteamID）。"));
                SetSteamEvent("bad-lobby-id");
                return false;
            }
            uint content = LocalContentFingerprint();
            if (content == 0) { steamRoomDisposition.RecordError(MenuText("Game content is still loading.", "游戏内容仍在加载，请稍后重试。")); return false; }
            steamContentHash = content.ToString("X8", CultureInfo.InvariantCulture);
            steamOperation = steamLobby.BeginJoinLobby(value);
            SteamLobbyCalls<LobbyEnter_t>.Slot result = null;
            try
            {
                int generation = steamOperation;
                string expected = value;
                result = steamPendingJoins.Reserve(delegate(LobbyEnter_t entered, bool io)
                {
                    HandleSteamLobbyEnter(generation, expected, entered, io);
                });
                SteamAPICall_t call = SteamMatchmaking.JoinLobby(targetLobby);
                result.Set(call);
                steamOperationDeadline = Time.unscaledTime + 20f;
            }
            catch (Exception error)
            {
                if (result != null) result.Cancel();
                steamRoomDisposition.RecordError(error.Message);
                steamLobby.HandleLobbyEnter(steamOperation, false, "", "", 0,
                    WireProtocol.CompatibilityRevision, RecoveryFormat, steamContentHash, ActiveSteamTransportCapability);
                SetSteamEvent("join-call-failed:" + error.Message);
                return false;
            }
            LogBoth("Steam lobby join requested: lobby=" + value + " gen=" + steamOperation);
            return true;
        }

        private void HandleSteamLobbyEnter(int generation, string expected, LobbyEnter_t result, bool ioFailure)
        {
            bool stale = steamLobby == null || steamLobby.OperationGeneration != generation
                || result.m_ulSteamIDLobby.ToString(CultureInfo.InvariantCulture) != expected;
            NoteSteamCallback("lobby-enter", stale);
            steamEnterResults++;
            if (stale) { ReleaseStaleSteamLobby(result.m_ulSteamIDLobby); return; }
            steamOperationDeadline = 0f;
            bool ok = !ioFailure && result.m_EChatRoomEnterResponse == (uint)EChatRoomEnterResponse.k_EChatRoomEnterResponseSuccess;
            CSteamID lobby = new CSteamID(result.m_ulSteamIDLobby);
            string lobbyId = result.m_ulSteamIDLobby.ToString(CultureInfo.InvariantCulture);
            string metadata = ok ? SteamMatchmaking.GetLobbyData(lobby, SteamLobbyMetadata.Key) : "";
            int members = ok ? SteamMatchmaking.GetNumLobbyMembers(lobby) : 0;
            steamRoomDisposition.RecordEnterResult(result.m_EChatRoomEnterResponse, result.m_bLocked, ioFailure, members);
            LogBoth("Steam lobby enter callback: response=" + result.m_EChatRoomEnterResponse + " io=" + ioFailure
                + " lobby=" + lobbyId + " members=" + members + " gen=" + steamOperation);
            if (steamLobby == null) return;
            bool recovering = false;
            if (ok && !ValidateSteamRoomAuthority(lobby, metadata, out recovering))
            {
                SteamMatchmaking.LeaveLobby(lobby);
                steamLobby.Leave("authority-or-discovery-invalid");
                steamRoomDisposition.RecordError(MenuText("Room unavailable or incompatible.", "房间已失效、权限不足或版本不兼容。"));
                return;
            }
            int lobbyCap = ok ? SteamMatchmaking.GetLobbyMemberLimit(lobby) : 0;
            bool midRunJoin = ok && !recovering
                && SteamMatchmaking.GetLobbyData(lobby, "etgm_phase") == "in_run"
                && SteamMatchmaking.GetLobbyData(lobby, SteamRejoinRules.MidRunJoinMetadataKey) == "1"
                && lobbyCap > 0 && members <= lobbyCap;
            SteamLobbyDecision decision = steamLobby.HandleLobbyEnter(generation, ok, lobbyId, metadata,
                members, WireProtocol.CompatibilityRevision, RecoveryFormat, steamContentHash,
                ActiveSteamTransportCapability, recovering, midRunJoin);
            // 迟到的成功回调不许留下"当前 lobby"：状态机那边已经拒了它，这里也不能把它记成自己的房间
            // （否则邀请面板会把好友拉进一个已经不属于这次操作的 lobby）。
            steamLobbyId = ok && !stale ? lobby : default(CSteamID);
            if (ok)
            {
                steamRoomName = SteamRoomText.Clean(SteamMatchmaking.GetLobbyData(lobby, "etgm_name"), 64);
                steamDirectoryVisibility.SelectRoomVisibility(SteamMatchmaking.GetLobbyData(lobby, "etgm_visibility") == "public"
                    ? SteamRoomVisibility.Public : SteamRoomVisibility.Friends);
                RefreshSteamRoster();
            }
            SetSteamEvent(decision.Reason);
            if (decision.OpenTransport) OpenSteamTransport(steamLobby.HostSteamId);
            else if (decision.ReleaseHalfBuilt) LeaveSteamLobby(decision.Reason);
        }

        // 计划 16.2 第 5/6 条：只看**已验证 metadata 里的 host**，再建 P2P；准入由状态机判定。
        private void OpenSteamTransport(string hostSteamId)
        {
            InstallSteamTransport();
            ulong host;
            if (SelectedSteamBackendKind() == SteamBackendKind.Sockets)
            {
                // 计划 6.4：这里只**发起**连接，然后立刻返回——`NoteTransportOpened`、HELLO 与
                // `sessionStarted` 都等 `Connected` 事件到了再做。
                if (steamSocketsTransport == null || !ulong.TryParse(hostSteamId, out host))
                {
                    FailSteamConnectAttempt(false, "no-host-id");
                    return;
                }
                if (!StartSteamClientConnect(host, false))
                {
                    string reason = steamError.Length == 0 ? "connect-start-failed" : steamError;
                    FailSteamConnectAttempt(false, reason);
                    return;
                }
                SetSteamEvent("transport-connecting");
                return;
            }
            string error = "";
            if (steamTransport == null || !ulong.TryParse(hostSteamId, out host))
            {
                FailSteamConnectAttempt(false, "no-host-id");
                return;
            }
            bool ok = steamTransport.Accept(new CSteamID(host), out error);
            LogBoth("Steam P2P session open to host " + hostSteamId + ": ok=" + ok
                + (ok ? "" : " error=" + error) + " limit=" + SteamTransportPolicy.StartDatagramBytes
                + "B mode=per-policy");
            if (!ok)
            {
                FailSteamConnectAttempt(false, error);
                return;
            }
            if (steamLobby != null) steamLobby.NoteTransportOpened(true, error);
            SetSteamEvent("transport-open");
            BeginSteamClientSession(new CSteamID(host));
        }

        // 客户端进入 Steam 玩法会话：选定 transport、把对端设成**已验证 metadata 里的 host**、
        // 清掉上一局状态，然后由既有的 Hello/握手链路接管（与 IP 路径同一套业务层）。
        private void BeginSteamClientSession(CSteamID host)
        {
            steamRoomDisposition.ClearDeferredMenuReturn();
            if (!UseSteamTransport())
            {
                steamRoomDisposition.RecordError("Steam transport unavailable.");
                SetSteamEvent("transport-not-selected");
                return;
            }
            PeerHandle target = steamTransport.HandleFor(host);
            if (!target.IsValid)
            {
                steamRoomDisposition.RecordError("Steam peer handle unavailable.");
                SetSteamEvent("transport-no-handle");
                return;
            }
            if (ReconnectCurrentClient(target)) return;
            PrepareClientRecovery(target);
            ClearPeerState();
            ClearEnemies();
            sessionAuthority.PrepareJoin();
            SetManualPeer(target);
            connectionState.SetLinkWithError(LinkState.Connecting, "");
            connectionState.SetSinceLastRx(999f);
            runIdentityHello.RequestImmediateHello();
            // 加入进度从此由既有的连接链路报告（`mySlot>0 && link==Connected` 才进前厅），
            // 所以 Steam 那条"只看状态行"的进度分支到此结束。
            networkMenuJoinView.ClearSteamJoin();
            LogBoth("Steam client session: host=" + host.m_SteamID.ToString(CultureInfo.InvariantCulture)
                + " transport=" + TransportName(activeTransportKind) + " limit="
                + SteamTransportPolicy.StartDatagramBytes + "B");
        }

        // 主机进入 Steam 玩法会话：LobbyCreated 成功之后才允许（计划 16.2 第 2 条）。
        // 默认开启 Steam + 局域网双通道（Hybrid），若 UDP 不可用则自动退回纯 Steam。
        private bool BeginSteamHostSession()
        {
            steamRoomDisposition.ClearDeferredMenuReturn();
            if (hosting && UsesSteamTransport) return true;
            if (!UseHybridHostTransport()) return false;
            string listenError = "";
            if (!BeginSteamHostListener(out listenError))
            {
                // 计划 6.2：创建失败 ⇒ 不显示房间可加入、不留下 half-open 的主机状态。
                steamRoomDisposition.RecordError("Steam host session refused: " + listenError);
                SetSteamEvent("host-listen-failed");
                LogBoth(steamError);
                return false;
            }
            ClearPeerState();
            ClearEnemies();
            ClearManualPeer();
            sessionAuthority.OpenHostLobby();
            connectionState.SetLinkWithError(LinkState.Listening, "");
            EnsureWireSession();
            if (SelectedSteamBackendKind() != SteamBackendKind.Sockets && steamTransport != null)
            {
                // Legacy 的逐包授权委托只属于旧 adapter；Sockets 的准入在连接层
                // （`AdmitSteamIncoming`）与业务层（`SteamPacketAuthorized`）。
                steamTransport.Authorize = IsSteamControlPeer;
            }
            LogBoth("Steam host session OPENED (lobby " + (steamLobby == null ? "?" : steamLobby.CurrentLobbyId)
                + ") transport=" + TransportName(activeTransportKind) + " limit="
                + SteamTransportLimitText() + " backend=" + ActiveSteamTransportCapability);
            return true;
        }

        // ---- 邀请（计划 16.2 第 4 条）--------------------------------------

        private void OnSteamGameLobbyJoinRequested(GameLobbyJoinRequested_t request)
        {
            ReceiveSteamLobbyInvite(request.m_steamIDLobby.m_SteamID.ToString(CultureInfo.InvariantCulture));
        }

        private void ReceiveSteamLobbyInvite(string lobbyId)
        {
            NoteSteamCallback("join-requested", false);
            steamInvites++;
            bool runtimeReady = SteamRuntimeReady() && GameManager.HasInstance && !GameManager.Instance.IsLoadingLevel;
            if (hosting || HasManualPeer || sessionStarted)
            {
                SetSteamNotice(MenuText("Leave the current session before joining another room.",
                    "请先退出当前联机，再加入其他房间。"), 8f);
                return;
            }
            if (steamLobby == null) InstallSteamBridge();
            SteamJoinDecision decision = steamLobby == null
                ? SteamJoinDecision.RefusedUnavailable
                : steamLobby.HandleJoinRequested(lobbyId, runtimeReady);
            LogBoth("Steam invite received (lobby " + lobbyId + " gen untouched): " + decision
                + " runtimeReady=" + runtimeReady + " phase="
                + (steamLobby == null ? "none" : SteamLobbySession.PhaseName(steamLobby.Phase)));
            switch (decision)
            {
                case SteamJoinDecision.RequiresExplicitLeave:
                    SetSteamNotice(MenuText("Already in a session: leave multiplayer before accepting an invite.",
                        "已在一局里：请先退出联机再接受邀请。"), 10f);
                    steamRoomDisposition.RecordError(MenuText("Leave the current session before accepting an invite.",
                        "\u5df2\u5728\u4e00\u5c40\u91cc\uff1a\u8bf7\u5148\u9000\u51fa\u8054\u673a\u518d\u63a5\u53d7\u9080\u8bf7\u3002"));
                    break;
                case SteamJoinDecision.RefusedUnavailable:
                    steamRoomDisposition.RecordError(MenuText("Steam is unavailable.", "Steam \u4e0d\u53ef\u7528\u3002"));
                    break;
                default:
                    // 排队成功：告诉玩家"邀请收到了、正在进入房间"，而不是让邀请石沉大海。
                    SetSteamNotice(MenuText("A friend invited you to a Steam room...",
                        "收到好友的 Steam 房间邀请，正在进入…"), 10f);
                    break;
            }
        }

        private void OnSteamLobbyChatUpdate(LobbyChatUpdate_t update)
        {
            if (steamLobbyId.m_SteamID == 0UL || update.m_ulSteamIDLobby != steamLobbyId.m_SteamID) return;
            steamDirectoryVisibility.InvalidateMembership();
            NoteSteamCallback("chat-update", false);
            // EChatMemberStateChange：Entered=0x1 / Left=0x2 / Disconnected=0x4 / Kicked=0x8 / Banned=0x10。
            const uint LeftMask = 0x2u | 0x4u | 0x8u | 0x10u;
            // 计划 7.3（c）：被踢/被封是"被移除"，不是"掉线"——两者必须走不同的路。
            const uint RemovedMask = 0x8u | 0x10u;
            try
            {
                CSteamID lobby = new CSteamID(update.m_ulSteamIDLobby);
                string changed = update.m_ulSteamIDUserChanged.ToString(CultureInfo.InvariantCulture);
                bool entered = (update.m_rgfChatMemberStateChange & 0x1u) != 0u;
                bool left = (update.m_rgfChatMemberStateChange & LeftMask) != 0u;
                // 房间名单变了就立刻重读一次：成员列表每秒刷新的缓存会在这里被提前作废，
                // 玩家在菜单里看到的"谁在房间里"不会滞后一整秒。
                steamRosterAt = Time.unscaledTime + SteamMembershipRefreshSeconds;
                if (entered) LogBoth("Steam lobby member entered: " + changed);
                if (left) LogBoth("Steam lobby member left: " + changed);
                if (left) RefreshSteamMembership(update.m_ulSteamIDUserChanged);
                RefreshSteamRoster();
                if (left && steamLobby != null) steamLobby.ForgetPeer(changed);
                if (!sessionStarted && !lobbyReturning && lobbyStage == 0 && SteamIsHostSide() && changed != OwnSteamId()
                    && (left || (entered && OccupiedRunSeats() == SteamLobbySession.Capacity)))
                    SetSteamRoomJoinable(true, "lobby");
                // 计划 7.3（c）：被移除（Kicked/Banned）要撤销准入并整局退出，**绝不**自动重连把
                // 自己加回去；只有普通的 Left/Disconnected（掉线）才走 §7.1 的有限退避重连。
                if (left && changed == OwnSteamId()
                    && (update.m_rgfChatMemberStateChange & RemovedMask) != 0u)
                {
                    if (leavingSession) return;
                    LogBoth("Steam lobby removed us (" + changed + "); leaving without auto-rejoin.");
                    SetSteamNotice(MenuText("You were removed from the Steam room.",
                        "你已被移出 Steam 房间。"), 8f);
                    bool wasInRun = sessionStarted;
                    ReleaseRecoveryProtection();
                    ResetLocalSessionState();
                    LeaveSteamLobby("removed-from-lobby");
                    steamRoomDisposition.RecordError(MenuText("Removed from the Steam room.", "已被移出 Steam 房间。"));
                    connectionState.SetLinkError(MenuText("Removed from the Steam room.", "已被移出 Steam 房间。"));
                    if (wasInRun && GameManager.HasInstance && GameManager.Instance != null
                        && !GameManager.Instance.IsFoyer)
                    {
                        if (GameManager.Instance.IsLoadingLevel)
                        {
                            steamRoomDisposition.DeferMenuReturn();
                        }
                        else
                        {
                            if (GameManager.Instance.IsPaused) GameManager.Instance.ForceUnpause();
                            GameManager.Instance.LoadMainMenu();
                            sessionAdmission.RequestMenuReopenAfterLeave();
                        }
                    }
                    return;
                }
                if (left && IsClient && changed == OwnSteamId())
                {
                    CancelPendingSteamConnection();
                    steamLobby.NoteSessionFailure("own-lobby-membership-lost");
                }
                // 房主离开当前 lobby：玩法连不上了，按计划 16.3 进 Suspended（有限的退避重连），
                // 而不是假装还在一局里。权威本身**不**因为 owner 变化而转移（第 7 条）。
                if (left && steamLobby != null && steamLobby.HostSteamId.Length > 0
                    && changed == steamLobby.HostSteamId)
                {
                    if (SteamIsHostSide())
                    {
                        LeaveSteamLobby("host-left-lobby");
                        SetSteamNotice(MenuText("You left the Steam room.",
                            "你已离开 Steam 房间。"), 8f);
                        LogBoth("Steam host " + changed + " left the lobby; host Steam session closed.");
                        return;
                    }
                    steamLobby.NoteSessionFailure("host-left-lobby");
                    SetSteamNotice(MenuText("The host left the Steam room.",
                        "房主已离开 Steam 房间。"), 8f);
                    LogBoth("Steam host " + changed + " left the lobby; session moved to Suspended.");
                }
                // owner 变化只记账：权威仍是 gameplay host（计划 16.2 第 7 条）。
                CSteamID owner = SteamMatchmaking.GetLobbyOwner(lobby);
                string ownerId = owner.m_SteamID.ToString(CultureInfo.InvariantCulture);
                if (steamLobby != null && ownerId != steamLobby.LobbyOwnerSteamId)
                {
                    bool authorityKept = steamLobby.NoteLobbyOwnerChanged(ownerId);
                    LogBoth("Steam lobby owner changed to " + ownerId + "; gameplay authority kept=" + authorityKept);
                }
            }
            catch (Exception error) { steamRoomDisposition.RecordError(error.Message); }
        }

        public bool SteamInviteFriends()
        {
            if (steamLobbyId.m_SteamID == 0UL)
            {
                SetSteamEvent("invite-without-lobby");
                return false;
            }
            try
            {
                SteamFriends.ActivateGameOverlayInviteDialog(steamLobbyId);
                steamLastEvent = "invite-dialog";
                return true;
            }
            catch (Exception error)
            {
                steamRoomDisposition.RecordError(error.Message);
                SetSteamEvent("invite-failed:" + error.Message);
                return false;
            }
        }

        // ---- R13.2：房间成员、邀请入口与提示 --------------------------------

        private bool SteamIsHostSide()
        {
            return steamLobby != null && steamLobby.HostSteamIdValue != 0UL
                && steamLobby.HostSteamIdValue == OwnSteamIdValue();
        }

        public bool SteamHasLobby
        {
            get { return steamLobby != null && steamLobby.CurrentLobbyId.Length > 0; }
        }

        // 游戏外点"加入游戏"时 Steam 放在启动参数里的房间号（计划 16.2 第 4 条）。
        // 解析归纯函数 `SteamCommandLine`（离线套件逐条测过），这里只取结果并记账。
        private void ReadSteamCommandLine()
        {
            if (steamBridgeState.steamColdStartLobby.Length > 0 || steamBridgeState.steamColdStartQueued) return;
            string error;
            string lobby = SteamCommandLine.FindConnectLobby(Environment.GetCommandLineArgs(), out error);
            if (lobby.Length > 0)
            {
                steamBridgeState.steamColdStartLobby = lobby;
                LogBoth("Steam cold-start join request found in the command line (+connect_lobby="
                    + lobby + ").");
                return;
            }
            if (error.Length > 0)
                LogBoth("Steam command line carried an unusable +connect_lobby argument (" + error
                    + "); the IP entries stay usable and nothing is queued.");
        }

        // 冷启动邀请和热邀请走**同一个**排队入口：这样"未就绪先排队、已在别局要先明确离局"
        // 只有一份语义（计划 16.2 第 4 条）。
        private void SteamQueueColdStartInvite()
        {
            if (steamBridgeState.steamColdStartLobby.Length == 0 || steamBridgeState.steamColdStartQueued) return;
            if (steamLobby == null || !steamLobby.SteamEntryAvailable) return;
            if (steamLobby.Phase != SteamLobbyPhase.Idle) return;
            steamBridgeState.steamColdStartQueued = true;
            SteamJoinDecision decision = steamLobby.HandleJoinRequested(steamBridgeState.steamColdStartLobby, true);
            LogBoth("Steam cold-start join queued: lobby=" + steamBridgeState.steamColdStartLobby + " decision=" + decision);
            SetSteamNotice(MenuText("Joining the Steam room a friend invited you to...",
                "正在进入好友邀请的 Steam 房间…"), 10f);
        }

        // Do not send a final gameplay packet over the disallowed route. Reset the role/peer as
        // well as Steam membership; merely leaving the SDK lobby would leave a live game session.
        private void LeaveLegacyPublicRoom()
        {
            LeaveNetworkSession("legacy-room-became-public", false);
            connectionState.SetLinkError(MenuText("Left the public room. Legacy P2P supports friends-only rooms.", "房间已改为公开，已离开。Legacy P2P 仅支持好友房。"));
            SetSteamNotice(linkError, 8f);
        }

        private void TickSteamRoster()
        {
            if (Time.unscaledTime < steamRosterAt) return;
            steamRosterAt = Time.unscaledTime + SteamMembershipRefreshSeconds;
            RefreshSteamRoster();
            if (IsClient && steamLobby != null
                && (steamLobby.Phase == SteamLobbyPhase.Playing
                    || steamLobby.Phase == SteamLobbyPhase.BaselineSync
                    || steamLobby.Phase == SteamLobbyPhase.SessionHandshake)
                && IsActualSteamMember(steamLobby.HostSteamId) && !IsActualSteamMember(OwnSteamId()))
                steamLobby.NoteSessionFailure("own-lobby-membership-lost");
        }

        // 成员列表只读 Steam 的成员索引/房主/昵称，自己不做任何权威判断：谁是 host 由
        // 已验证的 metadata 决定（计划 16.2 第 6 条），这里只为了"让玩家看见房间里的人"。
        private void RefreshSteamRoster()
        {
            steamRosterText = "";
            steamBridgeState.steamRosterCount = 0;
            steamBridgeState.steamRosterMembers.Clear();
            try
            {
                if (steamLobby == null || steamLobbyId.m_SteamID == 0UL)
                {
                    // Leave may have lost Steam before it could withdraw our last published room.
                    if (steamRoomPresence.Published && SteamRuntimeReady()) steamRoomPresence.Clear();
                    return;
                }
                // An older Legacy host can widen this same room ID without a new join or connection.
                if (activeTransportKind == TransportKind.Steam && IsClient && SelectedSteamBackendKind() == SteamBackendKind.LegacyP2P
                    && SteamMatchmaking.GetLobbyData(steamLobbyId, "etgm_visibility") == "public")
                {
                    LeaveLegacyPublicRoom();
                    return;
                }
                // 在名单刷新时跟随房主收窄可见性，避免大厅每帧查询 Steam。
                if (activeTransportKind == TransportKind.Steam && IsClient && SteamBoardActive()
                    && steamRoomVisibility == SteamRoomVisibility.Public
                    && SteamMatchmaking.GetLobbyData(steamLobbyId, "etgm_visibility") == "friends")
                    steamDirectoryVisibility.SelectRoomVisibility(SteamRoomVisibility.Friends);
                if (!RefreshSteamMembership())
                {
                    if (steamRoomPresence.Published) steamRoomPresence.Clear();
                    return;
                }
                int members = steamMembershipOrder.Count;
                steamBridgeState.steamRosterCount = members;
                CSteamID owner = SteamMatchmaking.GetLobbyOwner(steamLobbyId);
                string own = OwnSteamId();
                List<SteamRosterMember> roster = new List<SteamRosterMember>();
                for (int i = 0; i < members && i < SteamLobbySession.Capacity; i++)
                {
                    ulong memberId = steamMembershipOrder[i];
                    CSteamID member = new CSteamID(memberId);
                    SteamRosterMember entry = new SteamRosterMember();
                    entry.SteamId = steamMembershipSnapshot[memberId];
                    entry.Name = SteamFriends.GetFriendPersonaName(member);
                    entry.IsOwner = member == owner;
                    entry.IsSelf = entry.SteamId == own;
                    entry.IsHost = entry.SteamId == steamLobby.HostSteamId;
                    roster.Add(entry);
                }
                int[] slots = SteamRoster.Slots(roster, SteamLobbySession.Capacity);
                StringBuilder sb = new StringBuilder();
                for (int line = 0; line < slots.Length; line++)
                {
                    if (line > 0) sb.Append('\n');
                    sb.Append(line + 1).Append(". ");
                    int index = slots[line];
                    if (index < 0) { sb.Append(MenuText("(empty)", "（空位）")); continue; }
                    SteamRosterMember member = roster[index];
                    // 显示层按宽度截断：24 字节的存储上限对中文只有 8 个字，但英文昵称
                    // 可以很长，不截会把名单行撑乱（四格面板格子更窄，另有截断）。
                    sb.Append(SteamRoster.FitDisplayWidth(SteamRoster.CleanName(member.Name), 22));
                    if (member.IsHost) sb.Append(MenuText(" [host]", "（房主）"));
                    else if (member.IsOwner) sb.Append(MenuText(" [owner]", "（房主）"));
                    if (member.IsSelf) sb.Append(MenuText(" (you)", "（你）"));
                }
                int overflow = SteamRoster.Overflow(roster, SteamLobbySession.Capacity);
                if (overflow > 0)
                    sb.Append('\n').Append(MenuText("and " + overflow + " more", "还有 " + overflow + " 人未显示"));
                steamRosterText = sb.ToString();
                steamBridgeState.steamRosterMembers = roster;
                steamRoomPresence.Refresh(steamLobbyId, steamMembershipNames, members, own, steamLobby.HostSteamId,
                    owner.m_SteamID.ToString(CultureInfo.InvariantCulture), !sessionStarted && !lobbyReturning
                    && lobbyStage == 0 && !steamRoomPublicationPending && steamLobby.Phase != SteamLobbyPhase.Suspended
                    && steamLobby.Phase != SteamLobbyPhase.Reconnecting && steamLobby.Phase != SteamLobbyPhase.Leaving);
            }
            catch (Exception error)
            {
                steamRoomDisposition.RecordError(error.Message);
                steamRosterText = "";
            }
        }

        public string SteamRosterText()
        {
            return steamRosterText;
        }

        // 四格大厅的数据源：Steam 名单按序填进 4 个格子，空位用默认结构（素材原字）。
        // 房间阶段的“slot”只是显示位置——真正的 slot 在玩法握手后由主机分配。
        // 单设备预览：cfgDebugFakeJoin 打开时在真名单后补“假人”格子（只改显示，不进会话）。
        public LobbyBoardEntry[] SteamLobbyBoardEntries()
        {
            LobbyBoardEntry[] entries = new LobbyBoardEntry[SteamLobbySession.Capacity];
            for (int i = 0; i < entries.Length; i++)
            {
                if (i >= steamBridgeState.steamRosterMembers.Count) break;
                SteamRosterMember member = steamBridgeState.steamRosterMembers[i];
                entries[i] = new LobbyBoardEntry
                {
                    Present = true,
                    Name = SteamRoster.CleanName(member.Name),
                    SteamId = member.SteamId,
                    Host = member.IsHost || member.IsOwner,
                    Self = member.IsSelf,
                    Origin = PeerTransportOrigin.Steam,
                };
            }
            if (steamBoardFakeCount > 0)
            {
                for (int i = 0; i < steamBoardFakeCount && steamBridgeState.steamRosterMembers.Count + i < entries.Length; i++)
                {
                    entries[steamBridgeState.steamRosterMembers.Count + i] = new LobbyBoardEntry
                    {
                        Present = true,
                        Name = MenuText("GUEST ", "假人 ") + (i + 1),
                    };
                }
            }
            return entries;
        }

        public int SteamRosterCount()
        {
            return steamBridgeState.steamRosterCount;
        }

        private void SetSteamNotice(string text, float seconds)
        {
            if (string.IsNullOrEmpty(text)) return;
            steamNoticeCore.Show(text, Time.unscaledTime, seconds);
        }

        // 阶段真的变化时提示一次（不每帧刷屏）。文案如实说明当前 Steam 只承担房间/邀请，
        // 玩法数据仍走既有 IP 直连通道——不把"进了房间"说成"已经能一起玩"。
        private void TickSteamNotice()
        {
            if (steamLobby == null) return;
            string key = SteamLobbySession.PhaseName(steamLobby.Phase) + ":" + steamLobby.CurrentLobbyId
                + ":" + steamLobby.RejectLog.Count;
            if (key == steamBridgeState.steamNoticeShownFor) return;
            steamBridgeState.steamNoticeShownFor = key;
            bool host = SteamIsHostSide();
            switch (steamLobby.Phase)
            {
                case SteamLobbyPhase.LobbyReady:
                    SetSteamNotice(MenuText("Steam room created. Invite friends from the room page.",
                        "Steam 房间已创建，可在房间页邀请好友。"), 8f);
                    break;
                case SteamLobbyPhase.SessionHandshake:
                    SetSteamNotice(host
                        ? MenuText("Steam room ready (" + steamBridgeState.steamRosterCount + "/"
                            + SteamLobbySession.Capacity + "). Friends can join from their friends list.",
                            "Steam 房间已就绪（" + steamBridgeState.steamRosterCount + "/" + SteamLobbySession.Capacity
                            + "）。好友可从好友列表直接加入。")
                        : MenuText("Entered the Steam room; the gameplay link is being opened over Steam P2P.",
                            "已进入 Steam 房间，正在通过 Steam P2P 建立玩法连接…"), 10f);
                    break;
                case SteamLobbyPhase.Idle:
                    if (steamLobby.LastReason.StartsWith("leave:", StringComparison.Ordinal)
                        || steamLobby.LastReason.StartsWith("lobby-", StringComparison.Ordinal))
                        SetSteamNotice(MenuText("Steam room closed.", "已离开 Steam 房间。"), 5f);
                    break;
            }
        }

        private void DrawSteamNotice()
        {
            if (steamNoticeCore.Text.Length == 0 || Time.unscaledTime >= steamNoticeCore.Until) return;
            if (SteamBoardActive()) return; // 四格大厅已显示房间信息，通知叠上去只会压字
            // 像素骨框横幅（顶部居中）；断线横幅等同样式。
            // P5-27：宽/高/字号随 HudScale() 缩放；top 已是屏高比例（0.14）不需要再乘。
            float scale = HudScale();
            float width = Mathf.Min(460f * scale, Screen.width - 40f * scale);
            float top = Screen.height * 0.14f;
            Rect box = UiSkin.BannerRect(Screen.width * 0.5f, top, width, 66f * scale);
            UiSkin.DrawBanner(box, steamNoticeCore.Text, Mathf.Max(15, Mathf.RoundToInt(15f * scale)));
        }

        // 游戏内的邀请入口（暂停菜单/快捷键都调它）。房间只在主菜单里创建，所以这里
        // 只对"已经有房间"的会话有效；没有房间时明确说清楚，而不是静默失败。
        public bool SteamInviteFromGame()
        {
            steamRoomDisposition.ClearError();
            if (!SteamHasLobby)
            {
                SetSteamNotice(MenuText("No Steam room in this session.",
                    "本局没有 Steam 房间（只有从房间页开局才有）。"), 6f);
                return false;
            }
            bool opened = SteamInviteFriends();
            SetSteamNotice(opened
                ? MenuText("Steam invite dialog opened.", "已打开 Steam 邀请面板。")
                : MenuText("Could not open the Steam invite dialog.", "无法打开 Steam 邀请面板。"), 6f);
            return opened;
        }

        // 主菜单的 Steam 页用它显示"房间号 + 阶段"，成员列表另有一行（见 RefreshSteamRoster）。
        public string SteamRoomSummary()
        {
            if (steamLobby == null) return "";
            string id = steamLobby.CurrentLobbyId;
            if (id.Length == 0) return "";
            return MenuText("Room " + id + "  ", "房间 " + id + "  ")
                + steamBridgeState.steamRosterCount + "/" + SteamLobbySession.Capacity;
        }

        // ---- 离开（幂等，计划 16.3）----------------------------------------

        public void LeaveSteamLobby(string reason)
        {
            CancelSteamMembershipRecovery();
            steamRoomDisposition.ClearError(); // 主动离开不是错误；catch 里的真异常仍会写回
            if (steamLobby == null) return;
            ClearSteamParticipantBindings();
            // 计划 7.4 第 2 步：本地权限在上一步**已经**撤销，不等任何 Lobby 回执；主机离场前再尽量
            // 把房间置为不可加入——这一步失败也不允许挡住后面的清理。
            if (steamLobbyId.m_SteamID != 0UL && SteamIsHostSide())
            {
                try { SteamMatchmaking.SetLobbyJoinable(steamLobbyId, false); }
                catch (Exception error) { steamRoomDisposition.RecordError(error.Message); }
                // Steam may transfer this lobby to another owner when we leave.
                try { SteamMatchmaking.DeleteLobbyData(steamLobbyId, SteamLobbyMetadata.PingLocationKey); }
                catch (Exception) { } // Removing display data must never prevent LeaveLobby.
            }
            // 计划 7.4 第 7 步：清理逐步隔离——前一步抛异常不允许跳过后面的清理。
            // 先关传输会话再退 Steam Lobby，减少对端先收到 LobbyChatUpdate_t 拒收尾包的竞态。
            try { CloseSteamTransportSessions(); }
            catch (Exception error) { steamRoomDisposition.RecordError(error.Message); }
            try
            {
                if (steamLobbyId.m_SteamID != 0UL) SteamMatchmaking.LeaveLobby(steamLobbyId);
            }
            catch (Exception error) { steamRoomDisposition.RecordError(error.Message); }
            steamLeaves++;
            steamLobbyId = default(CSteamID);
            steamOperation = -1;
            steamOperationDeadline = 0f;
            steamLobby.Leave(reason);
            bool exhausted = !hosting
                && (reason == "reconnect-exhausted" || reason == "membership-recovery-exhausted")
                && (IsClient || sessionStarted);
            bool socketsFatal = reason == "sockets-pump-failed"
                && activeTransportKind == TransportKind.Steam
                && (IsClient || hosting || sessionStarted);
            bool fatalTerminate = exhausted || socketsFatal;
            bool wasInRun = sessionStarted;
            if (fatalTerminate)
            {
                ReleaseRecoveryProtection();
                ResetLocalSessionState();
                if (wasInRun)
                {
                    try { SaveManager.DeleteCurrentSlotMidGameSave(); }
                    catch (Exception saveError) { LogBoth("Failed to delete multiplayer mid-game save: " + saveError.Message); }
                }
                connectionState.SetLinkError(socketsFatal
                    ? MenuText("Steam network connection failed; returned to main menu.",
                        "Steam 网络连接失败，已返回主菜单。")
                    : MenuText("Steam reconnect failed; returned to main menu.",
                        "Steam 重连失败，已返回主菜单。"));
            }
            // 一局结束（或从未开局）时把通道选择还给默认的 UDP：否则下一次 IP 联机会
            // 仍然指着已经关闭的 Steam 通道，表现为"端口明明在却连不上"。
            // 会话仍在进行时**不换**：一局固定一种 transport（计划 16.3 第 1 条）。
            if (hosting && activeTransportKind == TransportKind.Hybrid && udpTransport != null)
            {
                stateCoalescer.Clear();
                hostTransportSelection.ReturnToUdpAfterSteam(this);
            }
            if (!sessionStarted && !hosting && !HasManualPeer && udpTransport != null && !listenFailed)
            {
                stateCoalescer.Clear();
                hostTransportSelection.ReturnToUdpAfterSteam(this);
            }
            if (fatalTerminate)
            {
                SetSteamNotice(linkError, 8f);
                if (!leavingSession && wasInRun && GameManager.HasInstance && GameManager.Instance != null
                    && !GameManager.Instance.IsFoyer)
                {
                    if (GameManager.Instance.IsLoadingLevel)
                    {
                        steamRoomDisposition.DeferMenuReturn();
                    }
                    else
                    {
                        if (GameManager.Instance.IsPaused) GameManager.Instance.ForceUnpause();
                        GameManager.Instance.LoadMainMenu();
                        sessionAdmission.RequestMenuReopenAfterLeave();
                    }
                }
            }
            else if (reason == "reconnect-exhausted")
            {
                SetSteamNotice("Steam reconnect failed. Use Pause Menu -> Leave Multiplayer to exit.", 8f);
            }
            SetSteamEvent("leave:" + reason);
            LogBoth("Steam lobby left (" + reason + "); IP entries and the game's Steam runtime are untouched. "
                + SteamDiagnosticsLine());
        }

        // ---- 每帧：消费状态机的决定、处理排队邀请、刷新菜单状态 ------------

        private bool SteamProbeRequested()
        {
            if (!steamBridgeState.steamProbeRequestChecked)
            {
                steamBridgeState.steamProbeRequestChecked = true;
                steamBridgeState.steamProbeRequestFlag = Array.IndexOf(Environment.GetCommandLineArgs(), SteamProbeArgs[0]) >= 0;
            }
            return steamBridgeState.steamProbeRequestFlag;
        }

        private void TickSteamClientEntry()
        {
            if (activeTransportKind != TransportKind.Steam || !IsClient || mySlot == 0
                || link != LinkState.Connected)
            {
                steamBridgeState.steamClientEnterAt = -1f;
                return;
            }
            if (!Foyer.DoMainMenu || !GameManager.HasInstance || GameManager.Instance.IsLoadingLevel)
            {
                steamBridgeState.steamClientEnterAt = -1f;
                return;
            }
            if (!clientTeamEntryGranted && !clientRecoveryRequired && !clientHostResumeRequired && !sessionStarted)
            {
                steamBridgeState.steamClientEnterAt = -1f;
                if (networkMenuView != NetworkMenuView.Steam) ShowTeamRoom();
                return;
            }
            // 菜单里那条路（Connecting 视图）自己会进前厅，这里不抢。
            if (networkMenuView == NetworkMenuView.Connecting) return;
            if (steamBridgeState.steamClientEnterAt < 0f)
            {
                steamBridgeState.steamClientEnterAt = Time.unscaledTime + 0.35f;
                return;
            }
            if (Time.unscaledTime < steamBridgeState.steamClientEnterAt) return;
            steamBridgeState.steamClientEnterAt = -1f;
            LogBoth("Steam client connected (slot " + mySlot + "); entering the foyer.");
            EnterFoyerFromNetworkMenu();
        }

        private void TickSteamBridge(float dt)
        {
            if (steamRoomDisposition.MenuReturnPending && sessionStarted)
                steamRoomDisposition.ClearDeferredMenuReturn();
            if (steamRoomDisposition.MenuReturnPending && !sessionStarted && GameManager.HasInstance && GameManager.Instance != null
                && !GameManager.Instance.IsLoadingLevel)
            {
                steamRoomDisposition.ClearDeferredMenuReturn();
                if (!GameManager.Instance.IsFoyer)
                {
                    if (GameManager.Instance.IsPaused) GameManager.Instance.ForceUnpause();
                    GameManager.Instance.LoadMainMenu();
                    sessionAdmission.RequestMenuReopenAfterLeave();
                }
            }
            if (!steamBridgeState.steamStartupChecked) { steamBridgeState.steamStartupChecked = true; ReadSteamCommandLine(); }
            if (!steamBridgeInstalled && Time.unscaledTime >= steamBridgeState.steamAvailabilityRetryAt)
            {
                steamBridgeState.steamAvailabilityRetryAt = Time.unscaledTime + 5f;
                // R01：泵故障闩锁存在时不自动安装——那是用户必须显式选择重试的状态。
                if (!steamBridgeState.steamSocketsFaulted && SteamRuntimeReady()) InstallSteamBridge();
            }
            if (SteamProbeRequested() && !steamBridgeInstalled && !steamBridgeState.steamSocketsFaulted) InstallSteamBridge();
            if (steamBridgeInstalled && steamLobby != null && !steamLobby.SteamEntryAvailable)
                RetrySteamAvailability();
            if (!steamBridgeInstalled) return;
            if (steamLobby == null) return;
            TickSteamDirectory();
            TickSteamRoomPublication();
            TickSteamMembershipRecovery();
            if (steamOperationDeadline > 0f && Time.unscaledTime >= steamOperationDeadline)
            {
                LeaveSteamLobby("operation-timeout");
                steamRoomDisposition.RecordError(MenuText("Steam request timed out. Please retry.", "Steam 请求超时，请重试。"));
            }
            SteamQueueColdStartInvite();
            ConsumeSteamDecisions();
            ConsumePendingSteamInvite();
            if (!string.IsNullOrEmpty(steamBridgeState.pendingSteamMenuAction)) ConsumeSteamMenuAction();
            TickSteamReconnect(dt);
            TickSteamClientEntry();
            TickSteamRoster();
            TickSteamNotice();
            TickSteamProbe(dt);
            steamBridgeState.steamNextStatusAt -= dt;
            if (steamBridgeState.steamNextStatusAt <= 0f && MenuOpenForSteam())
            {
                steamBridgeState.steamNextStatusAt = 1f;
                RefreshSteamMenuStatus();
            }
        }

        // "不可用"不是终局：游戏自己的 SteamManager 可能在 Mod 第一次问的时候还没建起来
        // （`SteamRuntimeReady` 读的是私有 `s_instance`，绝不替它创建）。所以每 5 秒重探一次，
        // 真的起来了就把桥装好——否则玩家会一直看到"Steam 不可用"。
        private void RetrySteamAvailability()
        {
            if (Time.unscaledTime < steamBridgeState.steamAvailabilityRetryAt) return;
            steamBridgeState.steamAvailabilityRetryAt = Time.unscaledTime + 5f;
            string reason;
            if (!SteamRuntimeReady(out reason))
            {
                if (reason != steamAvailabilityReason)
                    LogBoth("Steam availability changed: " + reason);
                steamAvailabilityReason = reason;
                return;
            }
            UninstallSteamBridge();
            InstallSteamBridge();
        }

        private void ConsumeSteamDecisions()
        {
            SteamLobbyDecision decision = steamLobby.LobbyReadyDecision();
            if (!decision.StartHostSession) return;
            if (SteamProbeRequested())
            {
                // 探针只读控制面：它建 lobby 是为了取读数，不能把游戏带进一局
                // （真的进局后主菜单消失，`Foyer.DoMainMenu` 变假，探针后面的步骤就没法跑了）。
                steamLobby.NoteHostSessionStarted();
                LogBoth("Steam probe: host session NOT started on purpose (lobby="
                    + steamLobby.CurrentLobbyId + " phase=" + SteamLobbySession.PhaseName(steamLobby.Phase) + ").");
                return;
            }
            // R13.4（用户 2026-09-19：主机进房后怎么邀请好友）：房间建好之后主机**留在房间页**，
            // 由房主自己按"开始游戏"再进前厅。早先这里直接开局并把菜单收掉，房间页一闪而过，
            // 主机既看不到名单也没有邀请入口——而邀请正是建房之后要做的第一件事。
            // SessionHandshake 只表示允许队伍控制连接，不能据此自动进入选角前厅。
            if (SteamIsHostSide() && !SteamProbeRequested())
            {
                // Allow the control handshake in the team room, not character
                // selection. Only the explicit Start action grants that step.
                steamLobby.NoteHostSessionStarted();
                ShowTeamRoom();
            }
        }

        // 房间控制连接已经建立；此操作只授权全队进入原生选角前厅。
        public bool StartSteamHostFromRoom()
        {
            if (!SteamIsHostSide() || steamLobby == null || !TeamRoomOpen()
                || steamLobby.Phase == SteamLobbyPhase.Suspended
                || steamLobby.Phase == SteamLobbyPhase.Reconnecting) return false;
            if (steamLobby.Phase == SteamLobbyPhase.LobbyReady && !steamLobby.NoteHostSessionStarted()) return false;
            if (!BeginSteamHostSession()) return false;
            if (!StartTeamCharacterSelection()) return false;
            steamHostSessions++;
            steamBridgeState.steamHostReadyLogged = false;
            SetSteamNotice(MenuText("The team is entering character selection.",
                "队伍正在进入选角前厅。"), 5f);
            return true;
        }

        private void ConsumePendingSteamInvite()
        {
            if (steamLobby.PendingInviteCount == 0) return;
            string lobbyId;
            bool ready = SteamLobbyPhase.Idle == steamLobby.Phase && SteamRuntimeReady()
                && GameManager.HasInstance && !GameManager.Instance.IsLoadingLevel;
            if (!steamLobby.TryConsumePendingInvite(ready, out lobbyId)) return;
            LogBoth("Pending Steam invite consumed: lobby=" + lobbyId);
            steamBridgeState.pendingSteamMenuAction = "join:" + lobbyId;
        }

        private void ConsumeSteamMenuAction()
        {
            string action = steamBridgeState.pendingSteamMenuAction;
            steamBridgeState.pendingSteamMenuAction = "";
            if (action == "host-session")
            {
                // R13.3：Steam 房间开局走 Steam transport 的 host session，**不再**落到 UDP。
                if (Foyer.DoMainMenu && BeginSteamHostSession()) ShowTeamRoom();
                return;
            }
            if (action.StartsWith("join:", StringComparison.Ordinal))
            {
                BeginSteamJoinLobby(action.Substring(5));
                return;
            }
        }

        private void CancelPendingSteamConnection()
        {
            PeerHandle pending;
            if (steamSocketsFlow == null || !steamSocketsFlow.TryGetPeer(steamSocketsAttempt, out pending)) return;
            steamSocketsFlow.Fail(steamSocketsAttempt, "membership-lost");
            steamSocketsTransport.Close(pending, DisconnectReason.LocalClose);
        }

        private void TickSteamReconnect(float dt)
        {
            if (steamLobby.Phase != SteamLobbyPhase.Suspended && steamLobby.Phase != SteamLobbyPhase.Reconnecting) return;
            if (SteamIsHostSide())
            {
                LeaveSteamLobby("host-session-lost");
                return;
            }
            double now = Time.realtimeSinceStartup;
            if (steamLobby.Phase == SteamLobbyPhase.Suspended)
            {
                double delay;
                if (!steamLobby.BeginReconnect(now, out delay))
                {
                    LeaveSteamLobby("reconnect-exhausted");
                    return;
                }
                LogBoth("Steam reconnect scheduled in " + delay.ToString("0.00", CultureInfo.InvariantCulture)
                    + "s attempt=" + steamLobby.ReconnectAttempts);
                return;
            }
            if (!steamLobby.ReconnectDue(now)) return;
            if (steamBridgeState.membershipRecovery.RequiresConfirmation || !IsActualSteamMember(OwnSteamId()))
            {
                CancelPendingSteamConnection();
                BeginSteamMembershipRecovery();
                return;
            }
            if (!IsActualSteamMember(steamLobby.HostSteamId))
            {
                steamRoomDisposition.RecordError(MenuText("Waiting for the original room host.",
                    "正在等待原房主恢复连接。"));
                double next;
                if (!steamLobby.BeginReconnect(now, out next)) LeaveSteamLobby("reconnect-exhausted");
                return;
            }
            // 计划 7.1：Sockets 路径下"发起"与"建立"是分开的；真正的 NoteReconnectEstablished
            // 在 `CompleteSteamClientBinding`。有在途尝试就等它（超时由连接事件泵处理）。
            if (SelectedSteamBackendKind() == SteamBackendKind.Sockets)
            {
                // 计划 7.1：有在途尝试就等它（超时由连接事件泵处理），不每帧重新 ConnectP2P。
                if (steamSocketsFlow != null && steamSocketsFlow.HasActiveAttempt) return;
                ulong reconnectHost;
                if (!ulong.TryParse(steamLobby.HostSteamId, out reconnectHost)
                    || !StartSteamClientConnect(reconnectHost, true))
                {
                    double retry;
                    if (!steamLobby.BeginReconnect(now, out retry)) LeaveSteamLobby("reconnect-exhausted");
                }
                return;
            }
            // Already a Steam lobby member: no LobbyEnter will recheck visibility for this reconnect.
            string visibility = SteamMatchmaking.GetLobbyData(steamLobbyId, "etgm_visibility");
            if (visibility == "public") { LeaveLegacyPublicRoom(); return; }
            string error;
            ulong host;
            if (visibility == "friends" && ulong.TryParse(steamLobby.HostSteamId, out host) && steamTransport != null
                && steamTransport.Accept(new CSteamID(host), out error))
            {
                runIdentityHello.RequestImmediateHello();
                steamLobby.NoteReconnectEstablished();
            }
            else
            {
                double next;
                if (!steamLobby.BeginReconnect(now, out next)) LeaveSteamLobby("reconnect-exhausted");
            }
        }

        private void OnSteamP2PSessionRequest(P2PSessionRequest_t request)
        {
            NoteSteamCallback("p2p-session-request", false);
            steamSessionRequests++;
            // An old host may widen its existing Legacy room. A request can observe the change
            // before the next roster refresh; do not accept, announce presence or send a leave packet.
            string sender = request.m_steamIDRemote.m_SteamID.ToString(CultureInfo.InvariantCulture);
            bool expected = IsSteamControlPeer(sender);
            if (expected && !SteamIsHostSide())
            {
                string visibility = SteamMatchmaking.GetLobbyData(steamLobbyId, "etgm_visibility");
                if (visibility == "public") { LeaveLegacyPublicRoom(); return; }
                expected = visibility == "friends";
            }
            if (expected)
            {
                try
                {
                    string error;
                    if (steamTransport != null) steamTransport.Accept(request.m_steamIDRemote, out error);
                }
                catch (Exception error) { steamRoomDisposition.RecordError(error.Message); }
                steamPacketsAccepted++;
                SetSteamEvent("p2p-session-accepted");
                LogBoth("Steam P2P session request accepted from " + sender);
                return;
            }
            steamRoomDisposition.RecordError("unexpected-peer:" + sender);
            SetSteamEvent("p2p-session-refused");
            LogBoth("Steam P2P session request REFUSED from " + sender
                + " (not in the expected roster of this lobby).");
        }

        private void OnSteamP2PSessionConnectFail(P2PSessionConnectFail_t failure)
        {
            string sender = failure.m_steamIDRemote.m_SteamID.ToString(CultureInfo.InvariantCulture);
            if (!IsExpectedSteamMember(sender)) return;
            NoteSteamCallback("p2p-connect-fail", false);
            steamSessionFailures++;
            if (!SteamIsHostSide() && steamLobby != null)
                steamLobby.NoteSessionFailure("p2p-error-" + failure.m_eP2PSessionError);
            if (steamTransport != null)
            {
                SteamNetworking.CloseP2PSessionWithUser(failure.m_steamIDRemote);
                steamTransport.NotePeerFailed(sender);
            }
            LogBoth("Steam P2P connect fail from " + sender + " error=" + failure.m_eP2PSessionError
                + " -> Suspended (durable participant state kept)");
            SetSteamEvent("p2p-connect-fail");
            // 失败必须让玩家看见（2026-09-19 用户反馈"P2P 连接失败没有提示"）：
            // steamError 进菜单状态行；还在主菜单等加入的人再弹一条像素横幅
            // （已进局的 P2P 断开由断线/恢复横幅负责，不在这里重复弹）。
            string reason = MenuText("Steam P2P connection failed (error " + failure.m_eP2PSessionError + ").",
                "Steam P2P 连接失败（错误 " + failure.m_eP2PSessionError + "）。");
            steamRoomDisposition.RecordError(reason);
            if (!sessionStarted) SetSteamNotice(reason, 8f);
        }

        // ---- 菜单状态行 ----------------------------------------------------

        private bool MenuOpenForSteam()
        {
            return Foyer.DoMainMenu && networkMenuView != NetworkMenuView.Closed;
        }

        private string SteamStatusText()
        {
            InstallSteamBridge();
            if (steamLobby == null) return MenuText("Steam unavailable", "Steam \u4e0d\u53ef\u7528");
            if (steamAvailabilityReason == SteamGameBridge.InstallFailure) return SteamAvailabilityDetail();
            if (!steamLobby.SteamEntryAvailable)
                return MenuText("Steam unavailable (IP still works)", "Steam \u4e0d\u53ef\u7528\uff08IP \u65b9\u5f0f\u4ecd\u53ef\u7528\uff09")
                    + "\n" + SteamAvailabilityDetail();
            string line = MenuText("Steam: ", "Steam\uff1a") + SteamLobbySession.PhaseName(steamLobby.Phase);
            string room = SteamRoomSummary();
            if (room.Length > 0) line = line + "  " + room;
            // 一次性通知（“房间已创建…”）不再拼进状态行：label 高度装不下换行，
            // 溢出就压住下面的成员名单（用户报的“名字显示不全”）。通知由顶部像素横幅负责。
            if (!string.IsNullOrEmpty(steamError)) line = line + "\n" + steamError;
            return line;
        }

        private void RefreshSteamMenuStatus()
        {
            // Choose must refresh too when the game-owned Steam runtime becomes ready later.
            RefreshSteamEntryButton();
            if (networkSteamStatus == null) return;
            if (networkMenuView != NetworkMenuView.Steam && networkMenuView != NetworkMenuView.Join) return;
            networkSteamStatus.Text = SteamStatusText();
            if (networkMenuView == NetworkMenuView.Steam && networkSteamHostButton != null)
                networkSteamHostButton.Text = steamLobby != null && steamLobby.CurrentLobbyId.Length > 0
                    ? MenuText("INVITE FRIENDS (STEAM)", "邀请好友（Steam）")
                    : MenuText("CREATE STEAM LOBBY", "Steam 创建房间");
        }

        private void RefreshSteamEntryButton()
        {
            if (networkSteamButton == null) return;
            string text = steamLobby == null
                ? MenuText("STEAM", "Steam 联机")
                : steamLobby.SteamEntryAvailable
                    ? MenuText("STEAM LOBBY", "Steam 联机")
                    : MenuText("STEAM UNAVAILABLE", "Steam 不可用");
            if (networkSteamButton.Text != text) networkSteamButton.Text = text;
        }

        private string SteamAvailabilityDetail()
        {
            bool english = !UiLanguageIsChinese();
            switch (steamAvailabilityReason)
            {
                case SteamGameBridge.InstallFailure:
                    return SteamGameBridge.RepairText(english);
                case "steam-not-running":
                    return english ? "Start Steam and sign in." : "请启动 Steam 并登录。";
                case "waiting-for-game-steam":
                    return english ? "Waiting for the game's Steam runtime." : "正在等待游戏初始化 Steam。";
                case "game-steam-init-failed":
                    return english ? "Game Steam initialization failed; launch from Steam." : "游戏初始化 Steam 失败，请从 Steam 启动游戏。";
                case "bridge-install-failed":
                    return english ? "Steam bridge setup failed; retrying. See the log." : "Steam 联机组件初始化失败，正在重试；详见日志。";
                default:
                    return english ? "Steam runtime check failed; see the log." : "Steam 运行环境检测失败，详见日志。";
            }
        }

        // 一行诊断：lobby 状态机 + 传输 + 回调计数。日志与"Steam 联机"状态行共用它。
        private string SteamDiagnosticsLine()
        {
            if (steamLobby == null) return "steam=none";
            if (steamTransport != null)
            {
                steamPacketsRefusedOversize = steamTransport.SendsRefusedOversize + steamTransport.OversizeDrained;
            }
            return steamLobby.Diagnostics()
                + ":cb=" + steamCallbacks + "/" + steamCreateResults + "/" + steamEnterResults
                + ":inv=" + steamInvites + ":p2p=" + steamSessionRequests + "/" + steamSessionFailures
                + ":stale=" + steamStaleResults
                + ":meta=" + steamMetadataPublished + "/" + steamMetadataFailed
                + ":leave=" + steamLeaves + ":hostsess=" + steamHostSessions
                + ":big=" + steamPacketsRefusedOversize
                + (steamTransport == null ? "" : ":" + steamTransport.Diagnostics())
                + SteamSocketsDiagnostics()
                + AuthoredAudioCaptureDiagnostics()
                + (steamError.Length == 0 ? "" : ":err=" + steamError);
        }

        // 计划 6.1/6.6：Sockets 侧的对账读数。每帧被问到的状态（listener/连接/pending/事件队列/
        // 丢事件/尝试代次/拒绝数）都在这里，日志里能直接与 adapter 的记账对上。
        private string SteamSocketsDiagnostics()
        {
            if (steamSocketsTransport == null) return "";
            SteamTransportStats stats = steamSocketsTransport.GetStats();
            return ":sock=" + stats.Backend + "/" + stats.State
                + ":sockRx=" + stats.MessagesReceived + ":sockTx=" + stats.MessagesSent
                + ":sockBytes=" + stats.BytesReceived + "/" + stats.BytesSent
                + ":sockTypesRxTx=" + steamSocketsTransport.MessageTrafficDiagnostics()
                + ":sockLive=" + stats.Listening + "/" + stats.Connections + "/" + stats.IncomingPending
                + ":sockEv=" + stats.EventsQueued + "/" + stats.EventsDropped
                + ":sockPump=" + stats.LastCallbackPumpMs + "ms"
                + ":sockRefused=" + steamSocketsIncomingRefused
                + ":sockTries=" + steamSocketsAttempt + "/" + steamSocketsAttemptsStarted
                + ":sockSeen=" + steamSocketsEventsSeen
                + ":sockStale=" + steamSocketsStaleEvents
                + ":sockOp=" + steamSocketsOperation + "/" + steamSocketsAttempt
                // 对账计数只存在于 Sockets adapter 本身（SteamTransportStats 是两端共用的结构，不放
                // 只有新后端才有的读数）。
                + ":sockRecon=" + steamSocketsTransport.EventsReconciled
                + ":sockContra=" + steamSocketsTransport.EventsContradicted
                + ":sockSnapDiverge=" + steamSocketsTransport.EventsSnapshotDiverged
                + ":sockNoUd=" + steamSocketsTransport.EventsWithoutUserData
                + ":sockAtt=" + (steamSocketsFlow != null && steamSocketsFlow.HasActiveAttempt ? "1" : "0")
                // 计划 7.3（d）：回调间隔异常只记账、只顺延超时判定，绝不触发断开；这里是它的读数。
                + ":sockGap=" + steamBridgeState.steamCallbackGaps + "/"
                + steamBridgeState.steamWorstCallbackGapSeconds.ToString("0.00", CultureInfo.InvariantCulture) + "s"
                // §8.3/§8.5：交付条数（staging 之外的真正交付）与时间戳换算健康度。
                + ":sockDeliv=" + steamSocketsTransport.MessagesDelivered
                + ":sockStaged=" + steamSocketsTransport.StagedCount
                + ":sockTsAnchor=" + steamSocketsTransport.TimestampAnchors
                + ":sockTsMissing=" + steamSocketsTransport.TimestampMissing
                + ":sockTsFuture=" + steamSocketsTransport.TimestampFuture
                + ":sockDblFree=" + stats.DoubleFreeCallbacks + ":sockLiveBuf=" + stats.LiveBuffers;
        }

        // 供暂停菜单/退出路径调用：真正离开时释放 lobby 与回调，但不碰游戏自己的 Steam runtime。
        private void SteamSessionTeardown(string reason)
        {
            if (!steamBridgeInstalled) return;
            LeaveSteamLobby(reason);
        }

        // 计划 7.4：离场/卸载时把两个后端的连接与在途尝试一起清干净（只有一个实例存在，
        // 但两边的簿记都要归零：留着 attempt 记账会让下一次会话以为还有连接在飞）。
        private void CloseSteamTransportSessions()
        {
            // 计划 7.4 第 1 步：先让在途代次作废（此后任何还在飞的旧事件都会被上面那道代次闸门挡下），
            // 挡住新建连与自动重连，再按序释放。这段是同步的，离开函数时已经没有在途对象。
            // R03/R04：`CloseAll` 自己会**先清掉 managed 事件队列**再按序释放（见 transport 的 §5.3 顺序），
            // 所以这里不需要另建一套队列清理 —— 上层不会在释放之后还看到属于旧代次的事件。
            steamSocketsOperation++;
            // 计划 7.4 第 1 步：在途尝试随代次一起作废（记录清空即"没有当前尝试"；最新尝试编号
            // 保留，迟到事件仍会被上面的代次闸门丢掉）。
            if (steamSocketsFlow != null) steamSocketsFlow.Clear();
            steamTimeoutGraceUntil = 0d;
            pendingInboundHandshakeAt.Clear();
            // R05（细则 §6.1）：真正离场 = 这一局结束，"认的 host/peer"一并清零；普通断连**不**清
            // （重连要靠 `steamSocketsBoundHost` 核验事件对端还是原来那个 host）。
            steamSocketsAttemptHost = 0UL;
            steamSocketsBoundHost = 0UL;
            steamBoundPeerHandle.Clear();
            if (steamSocketsTransport != null) steamSocketsTransport.CloseAll(DisconnectReason.LocalClose);
            if (steamTransport != null) steamTransport.CloseAll(DisconnectReason.LocalClose);
        }

        // ---- `-etgm-steam-probe`：在真实 Steam runtime 上取可读读数 --------------
        //
        // 能力表 §2 留了一条"必须实测"的事：`Callback<T>`/`CallResult<T>` 是否真的被游戏的
        // `SteamAPI.RunCallbacks()` 派发。没有第二个账号/第二台机器也能测的是**本机这一段**：
        // 建一个 FriendsOnly lobby → 写 metadata → 读回来 → 读成员数/owner → P2P 自环收发 →
        // 对一个不存在的房间号走一次失败路径 → LeaveLobby。每一步都写进 `steam-probe.tsv`，
        // 无论成败（失败也是读数）。**这不关闭真实 P2P**：跨账号/跨 NAT/relay 只能在四账号环境里测。
        private void TickSteamProbe(float dt)
        {
            if (steamBridgeState.steamProbeDone) return;
            if (!SteamProbeRequested()) return;
            if (!GameManager.HasInstance || !Foyer.DoMainMenu || GameManager.Instance.IsLoadingLevel) return;
            InstallSteamBridge();
            if (steamLobby == null) return;
            steamBridgeState.steamProbeTimer -= dt;
            if (steamBridgeState.steamProbeStage == "idle")
            {
                RegisterSteamProbe("available", steamLobby.SteamEntryAvailable ? "1" : "0");
                RegisterSteamProbe("own-id", OwnSteamId());
                if (!steamLobby.SteamEntryAvailable)
                {
                    FinishSteamProbe("steam-unavailable");
                    return;
                }
                steamBridgeState.steamProbeStage = "create";
                steamBridgeState.steamProbeTimer = 0f;
                return;
            }
            if (steamBridgeState.steamProbeStage == "create")
            {
                // 快照回调计数：等这次操作自己的回调落地，而不是等"某个回调"。
                steamBridgeState.steamProbeStep = steamCreateResults;
                // 探针自己带名字与可见性：它不是玩家，没有"创建页上选过的那一次"，靠默认值会撞上
                // "创建前必须选可见性"的前置条件而被静默拒绝（2026-09-25 就是这么复现出 create-failed 的）。
                BeginSteamHostLobby("EtG MP probe", SteamRoomVisibility.Friends);
                steamBridgeState.steamProbeStage = "create-wait";
                steamBridgeState.steamProbeTimer = 20f;
                return;
            }
            if (steamBridgeState.steamProbeStage == "create-wait")
            {
                if (steamCreateResults > steamBridgeState.steamProbeStep || steamBridgeState.steamProbeTimer <= 0f)
                {
                    RegisterSteamProbe("lobby-created", steamLobby.CurrentLobbyId);
                    steamBridgeState.steamProbeLobby = steamLobby.CurrentLobbyId;
                    if (steamBridgeState.steamProbeLobby.Length == 0) { FinishSteamProbe("create-failed"); return; }
                    steamBridgeState.steamProbeStage = "metadata";
                    steamBridgeState.steamProbeTimer = 0f;
                }
                return;
            }
            if (steamBridgeState.steamProbeStage == "metadata")
            {
                ProbeLobbyReadback();
                steamBridgeState.steamProbeStage = "p2p";
                steamBridgeState.steamProbeTimer = 0f;
                return;
            }
            if (steamBridgeState.steamProbeStage == "p2p")
            {
                // 计划 15.1（P5 预备）：Sockets 后端下这条自环探针**不碰** Legacy P2P —— 它的读数
                // 只有 ISteamNetworking 数据 API 才有，在 Sockets 会话里跑它会让"这局走了哪条路"
                // 在报告里仍然像 P2P。"没测"要显式写出来，不让读数静默缺失（阶段机照常往前走）。
                if (SelectedSteamBackendKind() == SteamBackendKind.Sockets)
                    RegisterSteamProbe("p2p-self", "skipped:sockets-backend");
                else
                    ProbeSelfP2P();
                steamBridgeState.steamProbeStage = "join-missing";
                steamBridgeState.steamProbeTimer = 0f;
                return;
            }
            if (steamBridgeState.steamProbeStage == "join-missing")
            {
                // 先退掉探针自己建的房间：产品在"已经在一个房间里"时会拒绝再加入另一个（设计 §8），
                // 不退房就直接 JoinLobby 会被静默拒绝，这份"失败加入"读数就变成没测过的空读数
                // （2026-09-25 重跑时读到的 join=0 就是这么来的）。
                LeaveSteamLobby("probe-host-done");
                // 失败路径也要有读数：对一个格式合法但不存在的房间号 JoinLobby。
                steamBridgeState.steamProbeStep = steamEnterResults;
                BeginSteamJoinLobby("109775241000000001");
                steamBridgeState.steamProbeStage = "join-missing-wait";
                steamBridgeState.steamProbeTimer = 20f;
                return;
            }
            if (steamBridgeState.steamProbeStage == "join-missing-wait")
            {
                if (steamEnterResults > steamBridgeState.steamProbeStep || steamBridgeState.steamProbeTimer <= 0f)
                {
                    RegisterSteamProbe("join-missing-phase", SteamLobbySession.PhaseName(steamLobby.Phase));
                    RegisterSteamProbe("join-missing-reason", steamLobby.LastReason);
                    RegisterSteamProbe("join-missing-detail", steamRoomDisposition.LastEnterDetail);
                    FinishSteamProbe("done");
                }
                return;
            }
        }

        private void ProbeLobbyReadback()
        {
            try
            {
                SteamLobbyMetadata meta;
                string error;
                string text = SteamMatchmaking.GetLobbyData(steamLobbyId, SteamLobbyMetadata.Key);
                bool parsed = SteamLobbyMetadata.TryParse(text, out meta, out error);
                RegisterSteamProbe("metadata-bytes", text == null ? "0" : Encoding.UTF8.GetByteCount(text).ToString(CultureInfo.InvariantCulture));
                RegisterSteamProbe("metadata-parse", parsed ? "ok" : error);
                RegisterSteamProbe("metadata-joinable", parsed && meta.Joinable ? "1" : "0");
                RegisterSteamProbe("lobby-members", SteamMatchmaking.GetNumLobbyMembers(steamLobbyId).ToString(CultureInfo.InvariantCulture));
                RegisterSteamProbe("lobby-owner", SteamMatchmaking.GetLobbyOwner(steamLobbyId).m_SteamID.ToString(CultureInfo.InvariantCulture));
                RegisterSteamProbe("lobby-owner-matches-host", steamLobby.HostSteamId ==
                    SteamMatchmaking.GetLobbyOwner(steamLobbyId).m_SteamID.ToString(CultureInfo.InvariantCulture) ? "1" : "0");
                RegisterSteamProbe("lobby-member0", SteamMatchmaking.GetLobbyMemberByIndex(steamLobbyId, 0).m_SteamID
                    .ToString(CultureInfo.InvariantCulture));
                RegisterSteamProbe("persona", SteamLobbySession.SanitizeDisplayName(SteamFriends.GetFriendPersonaName(SteamUser.GetSteamID())));
                RegisterSteamProbe("callbacks-so-far", steamCallbacks.ToString(CultureInfo.InvariantCulture));
            }
            catch (Exception error)
            {
                RegisterSteamProbe("readback-exception", error.Message);
            }
        }

        // 探针没有业务 opcode，仍用显式档位构造请求；不把它当成生产的全局可靠模式。
        // 旧可靠探针用 EP2PSendReliable（无 Nagle），现在明确表达为 ReliableNoNagle。
        private static TransportSendPolicy ProbeSendPolicy(ChannelId channel)
        {
            TransportSendPolicy policy = default(TransportSendPolicy);
            policy.Channel = channel;
            policy.Delivery = SteamTransportPolicy.ReliabilityFor(channel) == SteamReliability.Reliable
                ? DeliveryKind.ReliableNoNagle
                : DeliveryKind.UnreliableNoDelay;
            return policy;
        }

        // 单账号能测的 P2P：**自环**。`relay`/跨账号连通性不在这里声称（能力表 §4）。
        private void ProbeSelfP2P()
        {
            try
            {
                if (steamBridgeState.steamProbeTransport == null) steamBridgeState.steamProbeTransport = new SteamP2PTransport();
                string own = OwnSteamId();
                ulong ownId;
                if (!ulong.TryParse(own, NumberStyles.Integer, CultureInfo.InvariantCulture, out ownId))
                {
                    RegisterSteamProbe("p2p-self", "no-own-id");
                    return;
                }
                string error;
                bool accepted = steamBridgeState.steamProbeTransport.Accept(new CSteamID(ownId), out error);
                RegisterSteamProbe("p2p-self-accept", accepted ? "ok" : error);
                PeerHandle self = steamBridgeState.steamProbeTransport.HandleFor(new CSteamID(ownId));
                byte[] payload = new byte[SteamTransportPolicy.StartDatagramBytes];
                for (int i = 0; i < payload.Length; i++) payload[i] = (byte)(i & 0xFF);
                SendResult sent = steamBridgeState.steamProbeTransport.TrySend(
                    self, ProbeSendPolicy(ChannelId.State), payload, 0, payload.Length);
                RegisterSteamProbe("p2p-self-send", sent.ToString());
                byte[] oversize = new byte[SteamTransportPolicy.StartDatagramBytes + 1];
                SendResult refused = steamBridgeState.steamProbeTransport.TrySend(
                    self, ProbeSendPolicy(ChannelId.State), oversize, 0, oversize.Length);
                // R14：超限从 `Failed` 改判 `InvalidPacket`（包本身不合法，不是 adapter 故障）。
                RegisterSteamProbe("p2p-oversize-send", refused + ":" + steamBridgeState.steamProbeTransport.LastError);
                // 自环回包要几次 Tick 才到位：用一个短等待把它读出来。
                SteamPacket packet = default(SteamPacket);
                int guard = 0;
                while (guard++ < 200 && !steamBridgeState.steamProbeTransport.TryReceiveSteam(out packet)) System.Threading.Thread.Sleep(10);
                if (packet.buffer == null)
                    RegisterSteamProbe("p2p-self-recv", "none:" + steamBridgeState.steamProbeTransport.LastReceiveError);
                else
                {
                    bool identical = packet.count == payload.Length;
                    for (int i = 0; identical && i < payload.Length; i++)
                        if (packet.buffer[i] != payload[i]) identical = false;
                    RegisterSteamProbe("p2p-self-recv", packet.count + "B:" + packet.senderSteamId
                        + ":identical=" + (identical ? "1" : "0"));
                    RegisterSteamProbe("p2p-self-channel", packet.channel.ToString());
                }
                RegisterSteamProbe("p2p-session-state", steamBridgeState.steamProbeTransport.SessionReadings(own));
            }
            catch (Exception error)
            {
                RegisterSteamProbe("p2p-exception", error.Message);
            }
        }

        private void RegisterSteamProbe(string key, string value)
        {
            steamBridgeState.steamProbeLines.Add(key + "\t" + (value ?? ""));
            LogBoth("STEAM-PROBE " + key + "=" + (value ?? ""));
        }

        private void FinishSteamProbe(string reason)
        {
            steamBridgeState.steamProbeDone = true;
            RegisterSteamProbe("callback-total", steamCallbacks.ToString(CultureInfo.InvariantCulture));
            RegisterSteamProbe("result", reason);
            RegisterSteamProbe("lobby-phase", SteamLobbySession.PhaseName(steamLobby == null
                ? SteamLobbyPhase.Unavailable : steamLobby.Phase));
            RegisterSteamProbe("lobby-diagnostics", steamLobby == null ? "none" : steamLobby.Diagnostics());
            LeaveSteamLobby("probe-done");
            if (steamBridgeState.steamProbeTransport != null) { steamBridgeState.steamProbeTransport.Dispose(); steamBridgeState.steamProbeTransport = null; }
            try
            {
                string path = Path.Combine(recoveryDirectory, "steam-probe.tsv");
                StringBuilder sb = new StringBuilder();
                sb.Append("key\tvalue\n");
                foreach (string line in steamBridgeState.steamProbeLines) sb.Append(line).Append('\n');
                File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
                LogBoth("Steam probe evidence written: " + path);
            }
            catch (Exception error) { LogBoth("Steam probe evidence write failed: " + error.Message); }
        }
    }
}
