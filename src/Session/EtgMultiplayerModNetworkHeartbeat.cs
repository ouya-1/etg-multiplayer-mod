#if !ETGM_DIFFICULTY_OFFLINE_TEST
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using BepInEx;
using BepInEx.Configuration;
using Dungeonator;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // 第 16 轮（会话丢失定性，纯读数，不改行为）：每条连接最近 N 条收/发记录。
        // 只有这几个字节的开销（每条连接 8 × 12B，稳态零分配），换来的是"对端突然收不到东西"这类
        // 事故在日志里可归因：`Connection expired` 那一刻直接打印最后一条来自对端的消息（类型+通道）
        // 与最后一条发给它的消息，而不是只留一个倒计时读数。
        private const int LinkTraceSize = 8;
        internal struct LinkTraceEntry
        {
            public float at;        // Time.unscaledTime
            public byte type;       // 外层消息类型（包头 [4]）
            public byte channel;    // ChannelIdOf 的映射结果
            public bool tx;         // true = 本端发往该连接
        }

        internal sealed class Peer
        {
            public uint playerDustSequence;
            public bool hasPlayerDustSequence;
            public uint consumablePickupVfxSequence;
            public bool hasConsumablePickupVfxSequence;
            public SuperhotSample superhot;
            public uint superhotSequence;
            public int superhotFloor;
            public GenAuthoritySendState genAuthoritySend;
            public int drillRoomReplayCursor;
            public int drillRoomAcknowledgedCursor;
            public float drillRoomRetryAt;
            public uint drillRoomReplayCut;
            public bool drillRoomReplayStarted;
            public Guid drillRoomRecoveryAttempt;
            // R13.3（计划 16.3）：连接身份是 transport-neutral 的句柄，不再是 IP 地址。
            // UDP 会话里它带 endpoint；Steam 会话里它带真实 SteamID 的映射，
            // 业务代码只拿它做键与比较（计划 15.2 第 7 条：地址不是永久身份）。
            public PeerHandle handle;
            public Guid participantId;
            public Guid processIdentity;
            public Guid admissionAttempt;
            // R2 identity: the origin binding is the incarnation anchor.  It is
            // allocated when the connection attaches and released with it, so a
            // late datagram from a replaced connection cannot resolve.
            public Guid incarnationId;
            public uint originBinding;
            public byte spiceStage;
            public uint spiceSequence;
            public bool hasClover;
            public bool hasChestFriendship;
            public bool hasBankBag;
            public uint cloverSequence;
            public bool recoveryRequired;
            public bool hostResumeRequired;
            public bool checkpointDeflate, playerShotShell, stablePoof;
            public CheckpointSender hostResumeSender;
            public int lastDropOperation;
            public uint highestPlayerShotId, highestPlayerMeshId;
            public uint armorDropSequence;
            public bool hasArmorDropSequence;
            public PlayerViewport viewport;
            public byte claimedSlot;     // what the peer sends in its packets
            public int assignedSlot;     // host view: slot granted to this peer
            // R5 (plan 8.2.6): a slot is only granted to a peer whose content
            // manifest was verified by a hello, never to a bare ping.
            public bool contentVerified;
            public float lastRx;
            // 第 16 轮（会话丢失定性，纯读数）：这条连接最近一次**成功发出**的时刻，以及最近
            // `LinkTraceSize` 条收/发记录。`lastRx` 是倒计时（0=刚收到），`lastTxAt` 是绝对时刻，
            // 打印时统一换算成"距现在多少 ms"。要区分"我们一直在发、它一条都没到"和"我们根本没在发"，
            // 这两个读数缺一不可。
            public float lastTxAt = -1f;
            public readonly LinkTraceEntry[] trace = new LinkTraceEntry[LinkTraceSize];
            public int traceWrites;
            // V-1②（`Revision` 不动，同版追加）：**每连接**的数据报记账。对端在自己心跳的尾部
            // [24..27] 自报"我到目前为止成功发了多少个数据报"，本端在 `HandlePacket` 里按连接
            // 累加"我解出了多少个"——两者相减就是线路上真正丢掉的（内核缓冲溢出、网络丢包、
            // 解析前丢弃都算在内，这正是 Windows 用户态读不到 `SO_RCVBUF` 溢出计数的替代口径）。
            // 基线按 (sessionEpoch, origin binding) 记：对端重启或换局后它的自报值从新的小数字
            // 重来，拿旧基线去减会算出负数，所以基线一换两边归零、重新学。
            public uint peerDatagramsSent;
            public uint peerDatagramsDecoded;
            public uint lastPeerStamp;
            public uint lastSentStamp;
            public float rttMs = -1f;
            public float nextPingAt;
            public float lastRttSampleAt;
            // V-1②：这条连接上本端累计**成功发送**的数据报数（心跳尾部报它），
            // 以及心跳自己的复用缓冲（尾部是每连接的，不能共用别的类型那一份）。
            public uint datagramsSentTo;
            public byte[] heartbeatPacket;
            public uint datagramSentBase;
            public uint datagramDecodedBase;
            public bool hasDatagramBaseline;
            public uint datagramBaselineEpoch;
            public uint datagramBaselineBinding;
            // P3 §8.4：这条连接上**不可丢语义**的数据报被本地丢掉的次数（接收 backlog 溢出、
            // 广播闸门跳过等）。SDK 不会补发 ⇒ 累计到 `UntoleratedDropLimit` 就升级
            // （见 `NoteUntoleratedDrop`），而不是继续假装健康。只做计数与升级判定。
            public uint untoleratedDrops;
            public bool transportRecoveryPending;
            public Vector3 lastPos;
            public bool hasPos;
            public RoomFootprint roomFootprint;
            public RoomHandler remoteOccupiedRoom;
            public int remoteOccupiedFloor = -1;
            // Receiver arrival time, excluding our local receive backlog.
            // Source-derived render time may legitimately be ahead of this clock.
            public float poseUpdatedAt = -99f;
        // 诊断计数：心跳回显没对上"我最近一次发出的时刻"的次数（只增不减，有界）。
        public int rttEchoMisses;
            public Vector2 velocity;
            public byte charIdentity;    // PlayableCharacters of the remote player
            public bool hasIdentity;
            public byte clipIndex;       // remote body animation clip index
            public byte clipFrame;       // remote animation frame within the clip
            public bool flipX;           // remote sprite flip
            public float sprLocalX;      // remote sprite anchor-compensation offset
            public ushort floor;
            public int loadedFloor;
            public int floorReplayedFloor;
            // 2026-09-26 布局屏障：该席位在 MsgFloorReady [16..19] 上报的布局指纹（0 = 未上报/旧端）。
            public int layoutFloor;
            public uint layoutHash;
            public int layoutJudgedFloor;
            // F3: per-connection pose watermark.  The player state packet
            // carries a monotonic source sequence; an older or equal one is a
            // delayed/duplicated datagram and must not roll the pose back.
            // Heartbeats and identity packets never touch this watermark.
            public uint poseSeq;
            public bool hasPoseSeq;
            // Blank transactions (review action 2): every connection owns its
            // own ledger, so a reconnect starts a fresh generation and an old
            // transaction id can never suppress a new request.  The generation
            // is stamped for diagnostics and for the ledgers' logs.
            public uint connectionGeneration = ++connectionGenerationCounter;
            public readonly TransactionLedger blankLedger = new TransactionLedger();
            // Environment damage requests are reliable transactions as well:
            // retries must not damage an object twice, and a queue-full
            // rejection must leave the transaction admissible.
            public readonly EnvironmentTransactionLedger environmentLedger = new EnvironmentTransactionLedger();
            // Admitted-but-not-yet-applied environment requests for this
            // connection (the ledger status stays "accepted" as the dedup
            // answer, so it cannot double as a counter).
            public int environmentInFlight;
            // entity interpolation: render sweeps from the previous packet's
            // position to the newest one over one send interval
            public Vector3 prevNetPos;
            public Vector3 netPos;
            public Vector2 smoothVel;
            public float lastPacketTime = -99f; // arrival freshness, never source render time
            public float lastPoseRenderTime = -99f;
            public readonly PositionSampleHistory history = new PositionSampleHistory(1f / 60f);
            // 2026-10-27 播放缓冲（src/EtgMultiplayerPlayout.cs）：按发送端时间轴插值的远端身体，
            // 与它同一时刻的动画/朝向（pres*），由幽灵驱动每帧取出后交给 DriveGhostAnimation。
            public readonly PlayoutClock playoutClock = new PlayoutClock();
            public readonly PlayoutHistory playoutHistory = new PlayoutHistory();
            public byte clipFlags, presClipFlags;
            public byte presClip, presFrame, presOverrideAnimKind;
            public float ghostFrameNudgeAt = -99f;
            public bool presFlip;
            public float presSprX;
            public bool presGunPlayed;
            public ushort presGunId, presGunAngle;
            public Vector2 presGunOffset;
            // R2 dual watermark: sequence + source clock + position validity are
            // reset together per (WireSession, origin binding).
            public readonly RemotePoseGate poseGate = new RemotePoseGate();
            public bool hasLifeOrbReleasePose;
            public uint lastLifeOrbReleasePose;
            // R8.2: the last weapon footer this peer sent (gun id / visual revision / aim angle /
            // gun state).  Read by the ghost drive to build the sprite-only gun visual.
            public ushort remoteGunId = NoRemoteGun;
            // R8.3: the sprite the shooter's own gun was drawing at this sample.
            public ushort remoteGunSprite;
            public ushort remoteGunAngle;
            public byte remoteGunState;
            // R8.3: the hand the shooter's own game was drawing at (character-root relative), so
            // the receiver never has to guess where a teammate's gun sits.
            public Vector2 remoteGunOffset;
            // R10.3 (protocol 46): the shooter's own `GameActor.CurrentOverrideColor` at the last
            // pose sample - the colour its body material carries while an effect is active.
            public Color remoteOverrideColor = new Color(1f, 1f, 1f, 0f);
            public bool hasRemoteOverrideColor;
            public bool remoteOverrideColorShown;
            public Color remoteOverrideColorShownValue = new Color(1f, 1f, 1f, 0f);
            // R10.3 (protocol 46): the same sample's *flat* colour (`_FlatColor`) - the channel the
            // native player writes fire into, and the override stack carries poison/curse/drain.
            // Both are replicated because either one alone leaves a real status invisible.
            public Color remoteFlatColor = new Color(0f, 0f, 0f, 0f);
            public bool hasRemoteFlatColor;
            public bool remoteFlatColorShown;
            public Color remoteFlatColorShownValue = new Color(0f, 0f, 0f, 0f);
            // R8.3 phase/operation state of that peer's held weapon, and the descriptor gate.
            public byte remotePhase;
            public ushort remoteOperationId;
            public byte remoteOperationFlags;
            public uint remoteMuzzleOverrideAddress;
            public bool remoteGunGated;
            public float lastDescriptorRequestAt;
            // P0-1: the last time the host cut and sent a FRESH goop snapshot to this peer
            // (the "cut is below the journal" answer).  A goop-heavy floor can have a peer
            // ask every repair attempt; without this the host rotates baseline ids every
            // 0.1-0.5s (measured "id 658 -> 671+"), each one re-queueing tens of thousands
            // of cells at the receiver.  One fresh snapshot per window is the answer; the
            // requester keeps asking otherwise (the want bit is not cleared until applied).
            public float goopFreshBaselineAt = -1000f;
            // The first goop op id this peer's next settle band must cover: its reported cut + 1,
            // recomputed from every request (see HandleGoopRequest).  It is what the host settles in
            // the op channel when the journal can no longer replay those ids: without it the peer's cut
            // stays pinned below the journal and every repair costs another full snapshot.
            public ulong goopBandFirst;
            public uint poseSourceTick;
            public bool hasPoseSourceTick;
            // R8.4: presentation inputs that only the shooter's own game knows (its body renderer
            // state and its stealth state).  Both ride the existing pose flags byte.
            public bool remoteBodyHidden;
            public bool remoteStealthed;
            public bool remoteAltCostume;
            // #646：对端身体此刻处在金属皮 shader 下。
            public bool remoteMetalSkin;
            public bool remotePetting;
            public bool remoteHollow;
            public byte remoteOverrideAnimKind;
            public byte remoteCorpseFlags;
            public int remoteCorpseDeaths = -1;
            public int remoteCorpseFloor = -1;
        }
        private static uint connectionGenerationCounter;

        private ConfigEntry<int> cfgListenPort;
        private ConfigEntry<int> cfgRemotePort;
        private ConfigEntry<float> cfgSendRateHz;

        // R12（计划 15.1）：传输边界。IP 实现是 `UdpTransport`；Steam 入口用 `SteamP2PTransport`/`SteamSocketsTransport`。
        // 主机支持 Hybrid 复合传输（Steam + 局域网 UDP 同时开放，按 PeerHandle 路由）。
        private UdpTransport udpTransport;
        private CompositeHostTransport hybridHostTransport;
        private ITransport boundReceiveTransport;
        private ITransport activeTransport
        {
            get { return boundReceiveTransport; }
            set
            {
                if (boundReceiveTransport == value) return;
                ClearDeferredDatagrams();
                boundReceiveTransport = value;
            }
        }
        private TransportKind activeTransportKind = TransportKind.None;

        internal enum TransportKind { None = 0, Udp = 1, Steam = 2, Hybrid = 3 }

        private bool UsesSteamTransport
        {
            get { return activeTransportKind == TransportKind.Steam || activeTransportKind == TransportKind.Hybrid; }
        }

        private bool UsesUdpTransport
        {
            get { return activeTransportKind == TransportKind.Udp || activeTransportKind == TransportKind.Hybrid; }
        }

        private bool IsSteamPeerHandle(PeerHandle handle)
        {
            if (!handle.IsValid) return false;
            if (activeTransportKind == TransportKind.Steam) return true;
            if (activeTransportKind == TransportKind.Hybrid && hybridHostTransport != null)
                return hybridHostTransport.GetPeerOrigin(handle) == PeerTransportOrigin.Steam;
            return false;
        }

        private PeerTransportOrigin PeerOriginOf(PeerHandle handle)
        {
            if (!handle.IsValid) return PeerTransportOrigin.Unknown;
            if (activeTransportKind == TransportKind.Steam) return PeerTransportOrigin.Steam;
            if (activeTransportKind == TransportKind.Udp) return PeerTransportOrigin.Lan;
            if (activeTransportKind == TransportKind.Hybrid && hybridHostTransport != null)
                return hybridHostTransport.GetPeerOrigin(handle);
            return handle.endpoint != null ? PeerTransportOrigin.Lan : PeerTransportOrigin.Unknown;
        }

        // The game uses Sockets unless Legacy is explicitly requested. A failed install does not select a transport.
        private static SteamBackendKind requestedSteamBackend = SteamBackendKind.Sockets;

        internal static SteamBackendKind SelectedSteamBackendKind()
        {
            return requestedSteamBackend;
        }

        // 传输能力串（metadata 的 `t=`）唯一来源：发布、目录过滤、加入后校验三处都取它。
        // 它是 Mod 自己的传输契约版本，不是 Steam SDK 的 interface version（计划 11.1）。
        internal static string ActiveSteamTransportCapability
        {
            get { return SteamTransportCapabilities.For(SelectedSteamBackendKind()); }
        }

        private static string TransportName(TransportKind kind)
        {
            if (kind == TransportKind.Hybrid)
            {
                return SelectedSteamBackendKind() == SteamBackendKind.Sockets
                    ? "hybrid(steam-sockets+udp)" : "hybrid(steam-p2p+udp)";
            }
            if (kind == TransportKind.Steam)
            {
                return SelectedSteamBackendKind() == SteamBackendKind.Sockets ? "steam-sockets" : "steam-p2p";
            }
            return kind == TransportKind.Udp ? "udp" : "none";
        }

        // R13.3（计划 16.3 第 1 条）：一局固定一种 transport。切换只在**开局前**允许，
        // 而且必须显式——没有"发失败就改走 IP"这种静默降级。
        private bool UseUdpTransport()
        {
            if (udpTransport == null) return false;
            if (steamLobby != null && steamLobby.Phase != SteamLobbyPhase.Idle
                && steamLobby.Phase != SteamLobbyPhase.Unavailable) return false;
            if (activeTransportKind == TransportKind.Udp && activeTransport == udpTransport) return true;
            if (sessionStarted || hosting || HasManualPeer)
            {
                LogBoth("Transport switch to udp refused: a session is already bound to "
                    + TransportName(activeTransportKind) + ".");
                return false;
            }
            activeTransport = udpTransport;
            activeTransportKind = TransportKind.Udp;
            return true;
        }

        private bool UseSteamTransport()
        {
            if (activeTransportKind == TransportKind.Steam && activeTransport != null
                && activeTransport == SelectedSteamTransportInstance()) return true;
            if (sessionStarted || hosting || HasManualPeer)
            {
                LogBoth("Transport switch to steam refused: a session is already bound to "
                    + TransportName(activeTransportKind) + ".");
                return false;
            }
            InstallSteamTransport();
            ITransport chosen = SelectedSteamTransportInstance();
            if (chosen == null) return false;
            activeTransport = chosen;
            activeTransportKind = TransportKind.Steam;
            return true;
        }

        // 房主默认双通道：同时开放 Steam 与局域网 UDP；若 UDP 不可用则退回纯 Steam，若 Steam 不可用则退回纯 UDP。
        private bool UseHybridHostTransport()
        {
            if (HasManualPeer) return false;
            InstallSteamTransport();
            ITransport steamBackend = SelectedSteamTransportInstance();
            bool udpReady = udpTransport != null && !listenFailed
                && udpTransport.State != TransportState.Closed
                && udpTransport.State != TransportState.Failed;
            if (steamBackend != null && udpReady)
            {
                if (activeTransportKind == TransportKind.Hybrid && hybridHostTransport != null
                    && hybridHostTransport.HasSteam && hybridHostTransport.HasUdp)
                    return true;
                hybridHostTransport = new CompositeHostTransport(udpTransport, steamBackend);
                activeTransport = hybridHostTransport;
                activeTransportKind = TransportKind.Hybrid;
                return true;
            }
            if (steamBackend != null)
            {
                activeTransport = steamBackend;
                activeTransportKind = TransportKind.Steam;
                return true;
            }
            if (udpReady)
            {
                activeTransport = udpTransport;
                activeTransportKind = TransportKind.Udp;
                return true;
            }
            return false;
        }

        // 传输是否可用。**所有调用点都问这一个**：字段非空与"链路真的能发"是两件事。
        private bool TransportReady
        {
            get
            {
                return activeTransport != null && (activeTransportKind != TransportKind.Udp || !listenFailed)
                    && activeTransport.State != TransportState.Closed
                    && activeTransport.State != TransportState.Failed;
            }
        }
        // 客户端目标对端。UDP 会话里带 endpoint（与旧行为逐字一致），Steam 会话里带真实 SteamID 映射。
        private PeerHandle manualPeer;
        private bool HasManualPeer;

        // 目标对端的设置只此两处：句柄与"有没有"必须一起改，否则 `IsClient` 与发送目标会脱节。
        private void SetManualPeer(PeerHandle handle)
        {
            if (!HasManualPeer || !manualPeer.Equals(handle)) admissionAttemptId = Guid.NewGuid();
            manualPeer = handle;
            HasManualPeer = handle.IsValid;
        }

        private void ClearManualPeer()
        {
            admissionAttemptId = Guid.Empty;
            manualPeer = default(PeerHandle);
            HasManualPeer = false;
        }

        // `-etgm-connect` 的目标：解析发生在 adapter 绑定之前，所以先存 endpoint，
        // 绑定成功后（`StartListen`）再换成句柄。少了这一步客户端会静默不发包。
        private IPEndPoint pendingConnectEndpoint;

        private void ApplyPendingConnectTarget()
        {
            if (pendingConnectEndpoint == null || udpTransport == null) return;
            PeerHandle handle = udpTransport.HandleFor(pendingConnectEndpoint);
            if (!handle.IsValid) return;
            SetManualPeer(handle);
            LogBoth("Client target set from the command line: " + ConnectionText(handle) + " (udp).");
        }

        // 连接身份的可写文本（恢复存档的"同一对端"判据）：UDP 是 ip:port，Steam 是 steam:<id>。
        // 它不是地址簿——只用来回答"这份恢复存档属于这个对端吗"。
        internal string ConnectionText(PeerHandle handle)
        {
            if (!handle.IsValid) return "";
            if (IsSteamPeerHandle(handle))
            {
                string id = SteamIdOfPeer(handle);
                if (id.Length > 0) return SteamJoinTargets.PeerPrefix + id;
            }
            return handle.endpoint == null ? "" : handle.endpoint.ToString();
        }

        internal bool ConnectionMatches(PeerHandle handle, string text)
        {
            if (!handle.IsValid || string.IsNullOrEmpty(text)) return false;
            return string.Equals(ConnectionText(handle), text, StringComparison.Ordinal);
        }

        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private int boundPort = -1;
        private readonly EtgMultiplayerConnectionStateCore connectionState = new EtgMultiplayerConnectionStateCore();
        private LinkState link { get { return connectionState.Link; } }
        private string linkError { get { return connectionState.LinkError; } }
        private float sinceLastRx { get { return connectionState.SinceLastRx; } }

        private bool IsClient
        {
            get { return HasManualPeer; }
        }

        private bool listenFailed;
        // The OS granted sizes of this socket's buffers (a request can be clamped by
        // the system), reported so the number the loss model assumes is visible.
        private int receiveBufferBytes;
        private float connectionRetryTimer;
        private int connectionRetryCount;
        private float sendAccumulator;
        private const float EnemyOutageMinimumGap = 1f;
        private float linkSilenceLastFrame = 999f;
        private float lastDownlinkGap;
        private float lastDownlinkGapEndedAt = -100f;

        // Called once per frame from TickSend. A reset of sinceLastRx since the previous frame ended a
        // downlink gap; only a real gap (>= EnemyOutageMinimumGap) is remembered, so the steady stream of
        // packets right after an outage does not overwrite it. A silence of PeerTimeout or more is not an
        // outage the link rode out: the connect and reconnect paths park sinceLastRx at 999 or PeerTimeout.
        private void AdvanceDownlinkSilence(float dt)
        {
            if (sinceLastRx < linkSilenceLastFrame && linkSilenceLastFrame >= EnemyOutageMinimumGap
                && linkSilenceLastFrame < PeerTimeout)
            {
                lastDownlinkGap = linkSilenceLastFrame;
                lastDownlinkGapEndedAt = Time.unscaledTime;
            }
            connectionState.AdvanceSinceLastRx(dt);
            linkSilenceLastFrame = sinceLastRx;
        }

        private void StartListen()
        {
            int basePort = requestedListenPort > 0 ? requestedListenPort : cfgListenPort.Value;
            // An explicit command-line port is a connection contract. Do not
            // silently move it while clients are still targeting the requested
            // endpoint; config-only launches retain the bounded fallback range.
            int attempts = requestedListenPort > 0 ? 1 : 8;
            SocketError lastError = SocketError.SocketError;
            // R12（计划 15.2 第 2 条）：bind 循环搬进 `UdpTransport`，这里只消费它的结果。
            // 端口、auto-avoid 范围、就绪标记、失败语义**一律保持原样**。
            udpTransport = new UdpTransport();
            int boundPortLocal = 0;
            string bindLog = "";
            if (udpTransport.TryBind(basePort, attempts, out boundPortLocal, out lastError, out bindLog))
            {
                receiveBufferBytes = udpTransport.ReceiveBufferBytes;
                modNetworkHeartbeatTailState.sendBufferBytes = udpTransport.SendBufferBytes;
                boundPort = boundPortLocal;
                listenFailed = false;
                // R13.3：默认传输是 UDP。Steam 房间开局时由 bridge 显式换成 Steam transport
                // （`UseSteamTransport`），**只有**在会话还没开始时才允许换。
                if (!UsesSteamTransport)
                {
                    activeTransport = udpTransport;
                    activeTransportKind = TransportKind.Udp;
                }
                ApplyPendingConnectTarget();
                ApplyPortScopedIdentity();
                if (link != LinkState.Connecting) connectionState.SetLink(LinkState.Listening);
                LogBoth(bindLog);
                try
                {
                    modNetworkHeartbeatTailState.readyFilePath = Path.Combine(Path.Combine(Paths.PluginPath, "etgm_logs"), "udp-ready-"
                        + Process.GetCurrentProcess().Id + ".txt");
                    File.WriteAllText(modNetworkHeartbeatTailState.readyFilePath, bindLog + Environment.NewLine + boundPortLocal);
                }
                catch (Exception e) { LogBoth("UDP ready marker failed: " + e.Message); }
                return;
            }
            if (!string.IsNullOrEmpty(bindLog)) LogBoth(bindLog);
            listenFailed = true;
            connectionState.SetLinkWithError(LinkState.Idle, "UDP bind failed at " + basePort + " (" + lastError + ")");
            LogCritical("UDP listen failed: " + linkError);
        }

        // Accepts an IPv4 address (default port) or "IPv4:port".
        private static bool ParseConnectTarget(string text, int defaultPort, out IPEndPoint target)
        {
            target = null;
            if (string.IsNullOrEmpty(text)) return false;
            string value = text.Trim();
            if (value.Length == 0) return false;
            int port = defaultPort;
            int colon = value.LastIndexOf(':');
            if (colon > 0)
            {
                string host = value.Substring(0, colon);
                string tail = value.Substring(colon + 1);
                int parsed;
                if (tail.Length > 0 && tail.Length <= 5 && int.TryParse(tail, out parsed)
                    && parsed > 0 && parsed <= 65535)
                {
                    IPAddress probe;
                    if (IPAddress.TryParse(host, out probe)) { value = host; port = parsed; }
                }
            }
            IPAddress address;
            if (!IPAddress.TryParse(value, out address) || address.AddressFamily != AddressFamily.InterNetwork) return false;
            if (port <= 0 || port > 65535) return false;
            target = new IPEndPoint(address, port);
            return true;
        }

        // 计划 6.6：主机 Listening 不等于每个 peer 都 Connected。发送前必须查明目标连接状态，
        // 否则会把包写进一个还没握完手（或已经断开）的连接里。通用后端（UDP）没有 per-peer
        // 连接状态，按可发处理；Steam 后端读 ISteamPeerTransport。
        private bool PeerSendable(PeerHandle peer)
        {
            Peer record;
            if (peers.TryGetValue(peer, out record) && record != null
                && record.transportRecoveryPending) return false;
            IPeerConnectionProbe steamPeer = activeTransport as IPeerConnectionProbe;
            if (steamPeer == null) return true;
            return steamPeer.IsPeerConnected(peer);
        }

        private int CountAssigned()
        {
            int n = 0;
            foreach (KeyValuePair<PeerHandle, Peer> kv in peers)
                if (kv.Value.assignedSlot > 0) n++;
            return n;
        }

        private int NextFreeSlot()
        {
            for (int s = 1; s <= MaxPeers; s++)
            {
                bool used = false;
                foreach (KeyValuePair<PeerHandle, Peer> kv in peers)
                    if (kv.Value.assignedSlot == s) { used = true; break; }
                if (!used && !ParticipantSlotReserved(s) && !LobbySeatHeld(s)) return s;
            }
            return 0; // session full
        }

        // Reusable per-frame scratch buffers.  Short-lived collections were the
        // plugin's main contribution to gen0 churn, and every collection is a
        // stop-the-world pause on this engine.
        private readonly List<PeerHandle> sendTargets = new List<PeerHandle>();
        private uint playerStateSendSeq;
        private uint playerStateSourceTick;
        private long positionPacketsIn;
        // F3: player state packets rejected by the per-connection pose
        // sequence watermark (delayed or duplicated datagrams).
        private long stalePlayerStateRejects;
        // 用户现场"队友一直闪烁"的归因（有界计数器，见 `MsgPlayerState` 的采样处）：
        // 发出过多少条"我的身体被原生藏起来了"的包，其中多少条当时本端处于无敌帧。
        private long bodyHiddenSamples, bodyHiddenInvulnSamples;
        private byte lastSentIdentity = 255;
        private Vector3 lastLocalPos = Vector3.zero;
        private bool lastLocalValid;

        private const ushort PingUnknown = 0xFFFF;
        private const byte PingTableFlag = 1;
        private const float PingReportInterval = 5f;
        private const float PingReportStaleSeconds = 15f;
        // #327 观测：心跳发送尝试次数（构造时计数，非确认送达）与最近一次位置门原因。
        private long heartbeatAttempts;
        private long heartbeatCountAbsent;

        private readonly byte[] localPoseScratch = new byte[PlayerStatePacketSize];
        private tk2dBaseSprite localPoseSprite;
        private tk2dSpriteAnimator localPoseAnimator;
        private tk2dSpriteAnimationClip localPoseClip;
        private tk2dSpriteAnimationClip[] localPoseClips;
        private sealed class ModNetworkHeartbeatTailState
        {
            internal string readyFilePath;
            internal int sendBufferBytes;
            internal bool localPosePilot;
            internal int localPoseClipIndex = -1;
        }
        private readonly ModNetworkHeartbeatTailState modNetworkHeartbeatTailState = new ModNetworkHeartbeatTailState();
        private byte localPoseOverrideKind;

        private void TickSend(float dt)
        {
            // 规格 B：本端按原生"保存并退出"离开会话之后**不再发任何东西**（姿态、心跳、身份、包裹）。
            // 这一条就是"主机永不判超时 ⇒ 出口闸门永久阻塞"的正面修复：心跳停下，主机最迟 8s
            // 走 `TickPeerMaintenance` 的超时清理（与收到 `MsgLeaveSession` 时同一条路径）。
            if (localSessionLeftNatively) return;
            if (!TransportReady) return;

            AdvanceDownlinkSilence(dt);
            if (IsClient && mySlot == 0) return;
            if (ClientUplinkMuted)
            {
                // 恢复/续局静默上行期间仍需刷新本地在场状态，否则 TickGhosts 会误判
                // localInGame=false 并在每帧清空队友幽灵（导致看不见主机人物）。
                Vector3 mutedLocalPos;
                lastLocalValid = TryGetLocalPlayerPosition(out mutedLocalPos);
                if (lastLocalValid) lastLocalPos = mutedLocalPos;
                return;
            }
            sendAccumulator += dt;
            identityAnnounceTimer += dt;
            gameplayHeartbeatTimer += dt;

            // Host that has not opened the session stays silent (clients keep
            // seeing "waiting for host to open"). Client always sends.
            if (!hosting && !HasManualPeer) return;

            float interval = 1f / Mathf.Max(cfgSendRateHz.Value, 1f);
            // Player pose is replaceable state: after a long frame only the
            // current pose is sent, never several copies stamped with the same
            // moment.  The accumulator is clamped so a stall cannot bank a
            // burst that keeps firing later.
            if (sendAccumulator >= interval)
            {
                sendAccumulator = Mathf.Min(sendAccumulator - interval, interval);

                // Only build the recipient list when a send is actually due,
                // and reuse the buffer: this ran every frame and allocated.
                sendTargets.Clear();
                if (IsClient) sendTargets.Add(manualPeer);
                else foreach (KeyValuePair<PeerHandle, Peer> kv in peers)
                {
                    Peer p = kv.Value;
                    if (p.assignedSlot > 0 && p.lastRx < PeerTimeout) sendTargets.Add(kv.Key);
                }
                if (sendTargets.Count == 0) return;

                Vector3 pos = Vector3.zero;
                byte type;
                byte flags = 0;
                byte clipIdx = 0;
                byte frameIdx = 0;
                byte ident = byte.MaxValue;
                byte sprX = 128; // encoded sprite localPos.x (x*8+128)
                if (TryGetLocalPlayerPosition(out pos))
                {
                    type = MsgPlayerState;
                    localPoseOverrideKind = OverrideAnimNone;
                    try
                    {
                        PlayerController pc = GameManager.Instance.PrimaryPlayer;
                        int character = (int)pc.characterIdentity;
                        if ((uint)character <= MaxLobbyCharacterIdentity) ident = (byte)character;
                        tk2dBaseSprite ps = pc.sprite;
                        if (ps != null && ps.FlipX) flags |= FlagFlipX;
                        // R8.4: the shooter is the only authority on whether its own game is
                        // drawing its body (teleport, spawn, any native hide) and on its stealth
                        // state.  Both are read here, at the sample, never inferred by the receiver.
                        if (ps != null && ps.renderer != null && !ps.renderer.enabled)
                        {
                            flags |= FlagBodyHidden;
                            // 用户 2026-09-23 现场"角色/队友一直闪烁"的**归因**：实测修前
                            // `hiddenBy[shooter]`≈1079/~2000（约一半时间），即以包速率翻转 ⇒ 不是
                            // "偶发传送隐藏"而是**高频闪烁**。这里把"藏起来时本端是否处于无敌帧"
                            // 分开计数（有界计数器）：无敌帧闪烁是原生对**本端玩家**的表现，
                            // 逐包镜像到队友身上就是相位错开的两份闪烁 = 更难看。
                            bodyHiddenSamples++;
                            if (pc.healthHaver != null && !pc.healthHaver.IsVulnerable) bodyHiddenInvulnSamples++;
                        }
                        if (pc.IsStealthed) flags |= FlagStealthed;
                        // R8.6: an alternate costume is a different animation library (and often a
                        // different atlas), so the receiver cannot infer it from the character id.
                        if (pc.IsUsingAlternateCostume) flags |= FlagAltCostume;
                        // #646：身体此刻是否处在金属皮 shader 下。
                        if (LocalMetalSkinActive(pc)) flags |= FlagMetalSkin;
                        if (pc.IsPetting) flags |= FlagPetting;
                        if (ps != null && (localPoseSprite != ps || localPoseAnimator == null))
                        {
                            localPoseSprite = ps;
                            localPoseAnimator = ps.GetComponent<tk2dSpriteAnimator>();
                        }
                        tk2dSpriteAnimator pa = ps != null ? localPoseAnimator : null;
                        tk2dSpriteAnimation sourceLibrary = pa != null ? pa.Library : null;
                        localPoseOverrideKind = ClassifyOverrideAnimationLibrary(pc, sourceLibrary);
                        bool pilotPose = CompatShadowCharacter.IsCustomIdentity(character) && !GhostWantsShip()
                            && localPoseOverrideKind == OverrideAnimNone;
                        if (pilotPose)
                        {
                            flags |= FlagPilotPose;
                            clipIdx = byte.MaxValue; // Position may be ready before the first animation.
                        }
                        if (sourceLibrary != null)
                        {
                            tk2dSpriteAnimation library = pilotPose ? PilotPoseLibrary : sourceLibrary;
                            tk2dSpriteAnimationClip[] clips = library != null ? library.clips : null;
                            tk2dSpriteAnimationClip current = PlayablePoseClip(pa.CurrentClip) ? pa.CurrentClip : null;
                            if (localPoseClip != current || modNetworkHeartbeatTailState.localPosePilot != pilotPose || localPoseClips != clips)
                            {
                                localPoseClip = current;
                                localPoseClips = clips;
                                modNetworkHeartbeatTailState.localPosePilot = pilotPose;
                                modNetworkHeartbeatTailState.localPoseClipIndex = -1;
                                if (clips != null && current != null)
                                {
                                    // During a swap CurrentClip can still be from the old library.
                                    if (!pilotPose) modNetworkHeartbeatTailState.localPoseClipIndex = Array.IndexOf(clips, current);
                                    if (modNetworkHeartbeatTailState.localPoseClipIndex < 0)
                                        modNetworkHeartbeatTailState.localPoseClipIndex = PoseClipIndexByName(clips, current.name);
                                }
                            }
                            int idx = modNetworkHeartbeatTailState.localPoseClipIndex;
                            if ((uint)idx <= (pilotPose ? 254u : 255u))
                            {
                                clipIdx = (byte)idx;
                                frameIdx = (byte)Mathf.Clamp(EnemyChildPlayback.ReadFrame(pa), 0, 255);
                            }
                            else if (!pilotPose && clips != null)
                            {
                                int idle = PoseClipIndexByName(clips, "idle");
                                if ((uint)idle <= 255u) clipIdx = (byte)idle;
                            }
                        }
                        if (ps != null)
                        {
                            // the game compensates the asymmetric sprite anchor on
                            // turn-around by shifting sprite localPos.x (e.g. +1.375)
                            sprX = (byte)(int)Mathf.Round(Mathf.Clamp(ps.transform.localPosition.x, -15f, 15f) * 8f + 128f);
                        }
                    }
                    catch { }
                    lastLocalPos = pos;
                    lastLocalValid = true;
                }
                else
                {
                    type = MsgHeartbeat; // lobby/foyer keeps sessions warm
                    lastLocalValid = false;
                }
                if (type == MsgPlayerState)
                {
                    // F3: the sequence only moves forward for this process; it
                    // is never reset by a floor change so an in-flight packet
                    // from the previous floor cannot outrank the current one.
                    playerStateSendSeq++;
                    uint nextTick = (uint)(Time.unscaledTime * 1000f);
                    if (playerStateSourceTick != 0u && unchecked((int)(nextTick - playerStateSourceTick)) <= 0)
                        nextTick = unchecked(playerStateSourceTick + 1u);
                    playerStateSourceTick = nextTick;
                    ushort poseFloor = (ushort)(IsClient ? myFloor : hostFloorCounter);
                    poseTx++;
                    byte[] inner = BuildPlayerStatePacket(mySlot, pos, flags, clipIdx, frameIdx, sprX,
                        poseFloor, playerStateSendSeq, playerStateSourceTick, localPoseScratch);
                    // R8.2: the weapon footer is written from the live local gun state at this
                    // same sample, so the receiver never infers a gun from the body pose.
                    WriteWeaponFooter(inner);
                    WriteRoomFootprint(inner);
                    SendLocalPose(inner, poseFloor);
                    if (gameplayHeartbeatTimer >= GameplayHeartbeatInterval)
                        SendHeartbeatBatch(Vector3.zero, 0, 0, 0, 128);
                    envelopedPosePacketsOut++;
                }
                else SendHeartbeatBatch(pos, flags, clipIdx, frameIdx, sprX);

                // announce our character whenever it changes (ghost rebuild hook)
                if (type == MsgPlayerState && ident != byte.MaxValue && (ident != lastSentIdentity || identityAnnounceTimer >= 1f))
                {
                    identityAnnounceTimer = 0f;
                    bool changed = ident != lastSentIdentity;
                    lastSentIdentity = ident;
                    byte[] idPkt = BuildIdentityPacket(mySlot, ident, participantId);
                    for (int i = 0; i < sendTargets.Count; i++) SendTo(idPkt, sendTargets[i]);
                    if (changed) LogBoth("Announced identity " + ident);
                }
            }
        }

        // #360：游戏中心跳节拍（大厅/加载期仍随姿态节拍、在「无位置」分支里发）。
        private const float GameplayHeartbeatInterval = 1f;
        private float gameplayHeartbeatTimer;

        // 一批心跳：本帧的 sendTargets 各一条。用户需求（2026-09-22）：Host 权威 Ping 表**每个 5s 窗口
        // 对每个对端各发一次** —— 窗口翻转时填一次表、本批所有对端共用，批末清标志（异常也清）。
        private void SendHeartbeatBatch(Vector3 pos, byte flags, byte clipIdx, byte frameIdx, byte sprX)
        {
            gameplayHeartbeatTimer = 0f;
            heartbeatAttempts++;
            ushort heartbeatFloor = (ushort)(IsClient ? myFloor : hostFloorCounter);
            if (!IsClient && Time.unscaledTime >= nextPingReportAt)
            {
                nextPingReportAt = Time.unscaledTime + PingReportInterval;
                BuildPingTable();
                // #361：主机自己的显示也读这份**已发布**的四槽表——与本批发给每个客户端的四个值同源，
                // 不再直接读之后还会继续变化的连接 RTT。
                PublishPingSnapshot(heartbeatPingTable, Time.unscaledTime);
                pingTableBroadcastDue = true;
            }
            try
            {
                for (int i = 0; i < sendTargets.Count; i++)
                    SendHeartbeatTo(sendTargets[i], mySlot, pos, flags, clipIdx, frameIdx, sprX, heartbeatFloor);
            }
            finally { pingTableBroadcastDue = false; }
        }

        private byte[] heartbeatFallbackPacket;
        private void SendHeartbeatTo(PeerHandle to, byte slot, Vector3 pos, byte flags, byte anim,
            byte frameIdx, byte sprX, ushort floor, uint echo = 0u)
        {
            Peer peer;
            peers.TryGetValue(to, out peer);
            byte[] pkt = peer != null ? peer.heartbeatPacket : heartbeatFallbackPacket;
            if (pkt == null)
            {
                pkt = new byte[PacketSize + HeartbeatDatagramCountSize + HeartbeatPingSize + HeartbeatPingTableSize];
                if (peer != null) peer.heartbeatPacket = pkt;
                else heartbeatFallbackPacket = pkt;
            }
            uint stamp = 0u;
            if (echo == 0u && peer != null && Time.unscaledTime >= peer.nextPingAt)
            {
                uint now = NowStampMs();
                if (peer.lastSentStamp == 0u || unchecked(now - peer.lastSentStamp) >= RttStaleMs)
                {
                    stamp = now;
                }
            }
            // Host 权威：只有主机填表，且**每个 5s 窗口只发一次**（复用心跳，不新增高频通信）。
            byte tableFlags = pingTableBroadcastDue ? PingTableFlag : (byte)0;
            FillHeartbeatPacket(pkt, slot, pos, flags, anim, frameIdx, sprX, floor,
                peer != null ? peer.datagramsSentTo : 0u, stamp, echo, tableFlags, heartbeatPingTable);
            SendResult result = SendTo(pkt, to);
            if (stamp != 0u && (result == SendResult.Sent || result == SendResult.BufferConsumed))
            {
                peer.lastSentStamp = stamp;
                peer.nextPingAt = Time.unscaledTime + GameplayHeartbeatInterval;
            }
        }

        private const float RttStaleMs = 5000f;
        private const float RttSmoothing = 0.3f;

        private void NoteHeartbeatPing(Peer peer, uint stamp, uint echo, uint now)
        {
            if (peer == null) return;
            peer.lastPeerStamp = stamp;
            if (echo == 0u) return;
            if (peer.lastSentStamp == 0u || echo != peer.lastSentStamp)
            {
                peer.rttEchoMisses++;
                return;
            }
            peer.lastSentStamp = 0u;
            float sample = unchecked(now - echo);
            if (sample > RttStaleMs) return;
            peer.rttMs = peer.rttMs < 0f || Time.unscaledTime - peer.lastRttSampleAt > PingReportStaleSeconds
                ? sample : peer.rttMs + (sample - peer.rttMs) * RttSmoothing;
            peer.lastRttSampleAt = Time.unscaledTime;
        }

        private void PromptHeartbeatReply(PeerHandle to, Peer peer)
        {
            if (peer == null || peer.lastPeerStamp == 0u) return;
            SendHeartbeatTo(to, mySlot, Vector3.zero, 0, 0, 0, 0,
                (ushort)(IsClient ? myFloor : hostFloorCounter), peer.lastPeerStamp);
            peer.lastPeerStamp = 0u;
        }

        // 主机侧填表：槽位 0 = 主机自己（没有"到主机"的链路 ⇒ 未知），其余 = 该客户端 ↔ 主机的平滑 RTT。
        // 已断开的连接不写值 ⇒ 接收端读到 0xFFFF 就会显示 `--`。
        private void BuildPingTable()
        {
            heartbeatPingTable[0] = PingUnknown;
            for (int index = 1; index < 4; index++) heartbeatPingTable[index] = PingUnknown;
            foreach (KeyValuePair<PeerHandle, Peer> entry in peers)
            {
                Peer connection = entry.Value;
                if (connection == null || connection.assignedSlot <= 0 || connection.assignedSlot > 3) continue;
                if (connection.rttMs < 0f || Time.unscaledTime - connection.lastRttSampleAt > PingReportStaleSeconds) continue;
                heartbeatPingTable[connection.assignedSlot] =
                    (ushort)Mathf.Clamp(Mathf.RoundToInt(connection.rttMs), 0, 60000);
            }
        }

        // 诊断（有界：跟 HUD-PING 同一行）：心跳回显链的现场 —— 每个连接一行
        // `slot:rtt/sent/peer/echoMiss`，用来定位"为什么主机侧测不到 RTT"。
        internal string PingChainProbe()
        {
            string text = "chain[";
            foreach (KeyValuePair<PeerHandle, Peer> entry in peers)
            {
                Peer connection = entry.Value;
                if (connection == null) continue;
                text += connection.assignedSlot + ":" + Mathf.RoundToInt(connection.rttMs)
                    + "/" + connection.lastSentStamp + "/" + connection.lastPeerStamp
                    + "/" + connection.rttEchoMisses + " ";
            }
            return text + "]";
        }

        // 诊断用：该槽位连接上**本地测到**的平滑 RTT（没有连接/还没测到 ⇒ -1）。#361 起不再决定玩家看到的延迟列。
        internal float LocalPingMs(int slot)
        {
            if (slot <= 0 || slot > 3) return -1f;
            foreach (KeyValuePair<PeerHandle, Peer> entry in peers)
            {
                Peer connection = entry.Value;
                if (connection == null || connection.assignedSlot != slot) continue;
                return connection.rttMs;
            }
            return -1f;
        }

        // #361：四端**唯一**的延迟显示源——主机最近一次发布的四槽快照（主机在发布时写入，客户端收到主机
        // 权威表时写入）。槽位 0、未连接、无表、主机明确上报未知、超过 `PingReportStaleSeconds` 一律 -1 ⇒ `--`；
        // 不回退到本端独立测得的 RTT，否则同一槽位在不同屏幕上会来自不同的测量。
        internal float DisplayedPingMs(int slot)
        {
            if (slot < 0 || slot > 3) return -1f;
            if (reportedPingMs[slot] < 0f) return -1f;
            if (Time.unscaledTime - reportedPingAt[slot] > PingReportStaleSeconds) return -1f;
            return reportedPingMs[slot];
        }

        private void PublishPingSnapshot(ushort[] table, float now)
        {
            for (int index = 0; index < 4; index++) StorePingSnapshotSlot(index, table[index], now);
            // #362 取证：每个 5s 窗口一行（有界），客户端收到后记 PING-RECV，两端按四槽值对账。
            if (verboseLogs) LogBoth("PING-PUBLISH table=" + PingTableText(table));
        }

        private static string PingTableText(ushort[] table)
        {
            return (table[0] == PingUnknown ? "--" : table[0].ToString()) + "/"
                + (table[1] == PingUnknown ? "--" : table[1].ToString()) + "/"
                + (table[2] == PingUnknown ? "--" : table[2].ToString()) + "/"
                + (table[3] == PingUnknown ? "--" : table[3].ToString());
        }

        private void StorePingSnapshotSlot(int index, ushort value, float now)
        {
            reportedPingMs[index] = value == PingUnknown ? -1f : value;
            reportedPingAt[index] = now;
        }

        // 离会/会话重建：旧表不能冒充新会话；主机下一批心跳立刻重新发布。
        private void ClearPingSnapshot()
        {
            for (int index = 0; index < 4; index++) { reportedPingMs[index] = -1f; reportedPingAt[index] = 0f; }
            nextPingReportAt = 0f;
        }

        // 主机释放座位：该槽位的旧值立即失效，并让下一批心跳（≤1s）重新发布，客户端不必等满 5s 窗口。
        private void InvalidatePingSlot(int slot)
        {
            if (slot < 0 || slot > 3) return;
            reportedPingMs[slot] = -1f;
            reportedPingAt[slot] = 0f;
            nextPingReportAt = 0f;
        }

        private void NotePingReport(byte[] data, int offset)
        {
            // 主机的显示只来自自己发布的那份；客户端心跳从不置表标志，主机也不接受别人写它的权威表。
            if (!IsClient) return;
            if (data == null || data.Length < offset + HeartbeatPingTableSize) return;
            if ((data[offset] & PingTableFlag) == 0) return;
            float now = Time.unscaledTime;
            for (int index = 0; index < 4; index++)
            {
                ushort value = BitConverter.ToUInt16(data, offset + 1 + index * 2);
                pingRecvScratch[index] = value;
                StorePingSnapshotSlot(index, value, now);
            }
            if (verboseLogs) LogBoth("PING-RECV table=" + PingTableText(pingRecvScratch));
        }
        private readonly ushort[] pingRecvScratch = new ushort[4];

        // V-1②（`Revision` 不动，同版追加）：心跳尾部 [24..27] 是本端**这一条连接上累计成功发送**
        // 的数据报数（u32 小端）——对端拿它减掉自己解出的数量，就是线上丢掉的。
        // 为什么只有心跳能加尾：`MsgPlayerState` 的长度是**精确**判据（`data.Length ==
        // PlayerStatePacketSize`，加长会被整包拒掉，位置同步全灭），`MsgIdentity` 的尾部已被
        // origin binding 用掉（`EtgMultiplayerIdentity.cs:205-207`）。心跳的判据是
        // `data.Length >= PacketSize`，旧端只读 [0..23]、从不看尾部，所以加尾对旧端既可见又不破
        // （同 `MsgIdentity` 的尾字段先例）。
        private static void FillHeartbeatPacket(byte[] pkt, byte slot, Vector3 pos, byte flags, byte anim,
            byte frameIdx, byte sprX, ushort floor, uint datagramsSent, uint stampMs, uint echoStamp,
            byte pingTableFlags, ushort[] pingTable)
        {
            WritePacketHeader(pkt, MsgHeartbeat, slot, pos, flags, anim, floor);
            pkt[20] = frameIdx;
            pkt[21] = sprX;
            ProjectileWire.WriteUInt32(pkt, PacketSize, datagramsSent);
            ProjectileWire.WriteUInt32(pkt, PacketSize + HeartbeatDatagramCountSize, stampMs);
            ProjectileWire.WriteUInt32(pkt, PacketSize + HeartbeatDatagramCountSize + 4, echoStamp);
            // Host 权威 Ping 表（低频）：标志为 0 时读侧一个字节都不碰。
            int tableOffset = PacketSize + HeartbeatDatagramCountSize + HeartbeatPingSize;
            pkt[tableOffset] = pingTableFlags;
            for (int index = 0; index < 4; index++)
                ProjectileWire.WriteUInt16(pkt, tableOffset + 1 + index * 2, pingTable[index]);
        }

        // Host 权威 Ping 表：主机每 5s 填一次并广播；客户端只读（不自己算别人的延迟）。
        private readonly ushort[] heartbeatPingTable = new ushort[4] { PingUnknown, PingUnknown, PingUnknown, PingUnknown };
        private float nextPingReportAt;
        private bool pingTableBroadcastDue;
        private readonly float[] reportedPingMs = new float[4] { -1f, -1f, -1f, -1f };
        private readonly float[] reportedPingAt = new float[4];

        private static uint NowStampMs()
        {
            return (uint)(Time.realtimeSinceStartup * 1000f);
        }

        // V-1②：学对端自报的累计发送数。取**最大值**（乱序/重复的心跳不许让它倒退，与姿态序号同一
        // 纪律）。基线是**两个计数器的快照**，不是"把解码数清零"——差值按偏移量算：
        //   lost = (自报 − 自报基线) − (解出 − 解出基线)，钳 0
        // 这样"对端重启后自报值从 20 重来、而本端已解出 25"只会读成 0，绝不出现负数；基线一换
        // （对端重启 = origin binding 变，或换局 = sessionEpoch 变）就重新取快照。
        private void NotePeerDatagramsSent(Peer peer, uint sent, uint epoch)
        {
            if (!peer.hasDatagramBaseline || peer.datagramBaselineEpoch != epoch
                || peer.datagramBaselineBinding != peer.originBinding)
            {
                peer.hasDatagramBaseline = true;
                peer.datagramBaselineEpoch = epoch;
                peer.datagramBaselineBinding = peer.originBinding;
                peer.peerDatagramsSent = sent;
                peer.datagramSentBase = sent;
                peer.datagramDecodedBase = peer.peerDatagramsDecoded;
                return;
            }
            if (sent > peer.peerDatagramsSent) peer.peerDatagramsSent = sent;
        }

        // V-1②：本端为这条连接解出的数据报数（`HandlePacket` 通过完整性闸门的每一条）。
        // 第 16 轮（会话丢失定性）：同一步里记下类型/通道/时刻——"它最后发来的是什么、什么时候"
        // 从此永远可查，而不是只能看到一个倒计时读数。
        private static void NotePeerDatagramDecoded(Peer peer, byte type, byte channel)
        {
            if (peer.peerDatagramsDecoded != uint.MaxValue) peer.peerDatagramsDecoded++;
            NotePeerTrace(peer, type, channel, false);
        }

        // F3: PLAYER_STATE carries a monotonic per-connection sequence in
        // [24..27].  The receiver rejects an older or equal sequence before it
        // touches position, animation or history, so a delayed or duplicated
        // datagram can never roll a player back (protocol 17).
        // R2/protocol 18: [28..31] carries the sender's own millisecond tick, so
        // the render timeline follows the real sampling interval instead of the
        // local arrival frame or a fixed 50ms assumption.
        private static byte[] BuildPlayerStatePacket(byte slot, Vector3 pos, byte flags, byte clipIdx,
            byte frameIdx, byte sprX, ushort floor, uint seq, uint sourceTick, byte[] buffer = null)
        {
            // The buffer is the wire size itself: a hand-typed length here is how the pose packet
            // and its validator drift apart, and the failure lands in the send path as an
            // IndexOutOfRange from the footer writer instead of as a packet.
            byte[] pkt = buffer ?? new byte[PlayerStatePacketSize];
            if (buffer != null) Array.Clear(pkt, 32, PlayerStatePacketSize - 32);
            ProjectileWire.WriteUInt32(pkt, 0, Magic);
            pkt[4] = MsgPlayerState;
            pkt[5] = slot;
            pkt[6] = flags;
            pkt[7] = clipIdx;
            ProjectileWire.WriteSingle(pkt, 8, pos.x);
            ProjectileWire.WriteSingle(pkt, 12, pos.y);
            ProjectileWire.WriteSingle(pkt, 16, pos.z);
            pkt[20] = frameIdx;
            pkt[21] = sprX;
            ProjectileWire.WriteUInt16(pkt, 22, floor);
            ProjectileWire.WriteUInt32(pkt, 24, seq);
            ProjectileWire.WriteUInt32(pkt, 28, sourceTick);
            return pkt;
        }

        private bool TryGetLocalPlayerPosition(out Vector3 pos)
        {
            pos = Vector3.zero;
            try
            {
                GameManager gm = GameManager.Instance;
                if (gm == null || gm.IsLoadingLevel) { poseGate = "loading"; return false; }
                if (IsClient)
                {
                    string gate = FloorWindowState.PoseGate(pendingStartSeen, followLoadTimer >= 0f,
                        pendingStartSeen && ClientFloorEstablished());
                    if (gate != null) { poseGate = gate; return false; }
                }
                PlayerController pc = gm.PrimaryPlayer;
                if (pc == null || pc.gameObject == null) { poseGate = "no-player"; return false; }
                pos = pc.transform.position;
                poseGate = "ok";
                return true;
            }
            catch (Exception error)
            {
                // 与 no-player 区分：有 PlayerController 但读取 position 抛异常。
                poseGate = "exception:" + error.GetType().Name;
                return false;
            }
        }
    }
}
#endif
