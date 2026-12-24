using System;
using System.Collections.Generic;
using System.Text;
using EtgMultiplayer;

// R13 合同测试（计划 16.2 / 16.3 / 16.4）。
//
// 与 R12 套件同一个做法：每条先证明**替换前的形态真的会错**（把"接 Steam 之前那种写法"
// 写成可执行的最小复刻），再证明状态机满足计划里写下的性质。
//
// 这一套只关闭"状态机单元层"（计划 16.4 明写 fake bridge 不能关闭真实联机）：
// 它不启动 Steam、不建 P2P、不声称任何真实网络结果。
public static class R13ContractTests
{
    private static int failures;
    private static readonly List<string> lines = new List<string>();

    // 协议版本单一来源：本夹具不写当前值。runner 在编译前从 src/EtgMultiplayerProtocol.cs 读出
    // WireProtocol.Revision，并把锚点里的惰性数字整段替换为真源值；上一代由编译期常量派生，
    // 不引入第二处硬编码。整文件直接喂 csc（docs/lobby-v1/review-tests/run_review.ps1:16/45）时
    // 惰性值 133 即历史语义。
    private const int CurrentProtocol = /*REVISION*/133;
    private const int PreviousProtocol = CurrentProtocol - 1;

    private static void Check(bool ok, string what)
    {
        lines.Add((ok ? "PASS " : "FAIL ") + what);
        if (!ok) failures++;
    }

    // ---- 旧形态（接 Steam 之前的写法）------------------------------------
    //
    // 计划 16.2 之前，Steam 入口最自然的写法是"拿到 lobby id 就建 P2P"：没有阶段、
    // 没有 operation generation、没有准入。下面三小段就是它的可执行复刻。

    private sealed class LegacySteamLobby
    {
        public string LobbyId = "";
        public string HostId = "";
        public readonly List<string> Peers = new List<string>();
        public bool TransportOpen;

        // 旧写法 1：回调直接改状态，不看它属于哪一次操作。
        public void OnLobbyCreated(bool ok, string lobbyId)
        {
            LobbyId = lobbyId;
            TransportOpen = ok;              // 成功与否都往下走
        }

        // 旧写法 2：任何人发来身份声明就当成对端。
        public void OnPeerHello(string claimedId, string claimedSlot)
        {
            Peers.Add(claimedId + "@" + claimedSlot);
        }

        // 旧写法 3：没有包上限，来多少发多少。
        public readonly List<int> SentSizes = new List<int>();
        public void Send(int length) { SentSizes.Add(length); }
    }

    private static string GoodMetadata(int protocol, int recovery,
        string transport = SteamTransportCapabilities.Sockets)
    {
        // 计划 11.1：正式房间是八键 v=2/t；默认按 Sockets 客户端构造，
        // 传别的 transport 就能构造"除了传输全一样"的隔离样本。
        SteamLobbyMetadata meta = new SteamLobbyMetadata();
        meta.MetadataVersion = SteamLobbyMetadata.SchemaVersion;
        meta.TransportCapability = transport;
        meta.Protocol = protocol;
        meta.Recovery = recovery;
        meta.ContentHash = "A1B2C3D4";
        meta.HostSteamId = "76561198000000001";
        meta.SessionLabel = "run-7f3a";
        meta.Joinable = true;
        return meta.Serialize();
    }

    // 旧形态 4：加入目标靠"有没有四段数字"猜。IPv4 与房间号在它手里都会走错路。
    private static SteamJoinTarget LegacyJoinTarget(string text)
    {
        if (string.IsNullOrEmpty(text)) return SteamJoinTarget.Invalid;
        int parts = text.Split('.').Length;
        return parts == 4 ? SteamJoinTarget.SteamLobbyId : SteamJoinTarget.IpAddress;
    }

    // 旧形态 5：超限就截断到上限（长度合法、内容残缺）。
    private static int LegacyTruncatingSender(int length)
    {
        int limit = SteamTransportPolicy.StartDatagramBytes;
        return length > limit ? limit : length;
    }

    // 旧形态 6（R13.2）：启动参数里没人读 `+connect_lobby`。好友在游戏外点"加入游戏"之后，
    // 游戏照常起，玩家看到的加入入口就是"输入 IP"——这一段就是那种写法的可执行复刻。
    private static string LegacyStartupArgs(string[] args)
    {
        return "";
    }

    // 旧形态 7（R13.2）：成员列表直接拼 Steam 昵称，长度与字符都不设限。
    private static string LegacyRosterLine(string rawName)
    {
        return "1. " + rawName;
    }

    private static SteamLobbySession ReadyToPlay()
    {
        return ReadyToPlayWithRoster(new string[]
        {
            "76561198000000001",
            "76561198000000002",
            "76561198000000003",
            "76561198000000004",
        });
    }

    private static SteamLobbySession ReadyToPlayWithRoster(string[] members)
    {
        SteamLobbySession session = new SteamLobbySession(true);
        int gen = session.BeginCreateLobby("76561198000000001");
        session.HandleLobbyCreated(gen, true, "109775241000000001");
        session.SetLobbyMembers(members);
        session.NoteHostSessionStarted();
        session.NoteSessionEstablished();
        session.NoteBaselineInstalled();
        return session;
    }

    public static int Run(string outDir)
    {
        failures = 0;
        lines.Clear();
        lines.Add("R13 Steam lobby state machine contract (fake bridge, no Steam runtime)");

        // ---- S-01：Steam 不可用时不许假装能开局 ------------------------
        LegacySteamLobby legacy = new LegacySteamLobby();
        legacy.OnLobbyCreated(true, "109775241000000002");   // 运行时都没起，旧写法照样"成功"
        Check(legacy.TransportOpen && legacy.LobbyId.Length > 0,
            "legacy: a lobby result is applied without asking whether Steam exists at all");

        SteamLobbySession offline = new SteamLobbySession(false);
        Check(offline.Phase == SteamLobbyPhase.Unavailable,
            "unavailable: no Steam runtime means Unavailable, not Idle");
        Check(offline.IpEntryAvailable && !offline.SteamEntryAvailable,
            "unavailable: the IP entry stays available while the Steam entry reports unavailable");
        int offlineGen = offline.BeginCreateLobby("76561198000000001");
        Check(offline.Phase == SteamLobbyPhase.Unavailable
            && !offline.LobbyReadyDecision().StartHostSession,
            "unavailable: a create request cannot move out of Unavailable");
        Check(offline.HandleLobbyCreated(offlineGen, true, "109775241000000002") == false,
            "unavailable: a 'successful' late lobby result is refused");
        Check(offline.HandleJoinRequested("109775241000000002", true)
            == SteamJoinDecision.RefusedUnavailable,
            "unavailable: an invite is refused explicitly instead of queueing forever");

        // ---- S-02：host session 只在 LobbyCreated 成功之后启动 ----------
        SteamLobbySession host = new SteamLobbySession(true);
        int gen = host.BeginCreateLobby("76561198000000001");
        Check(host.Phase == SteamLobbyPhase.CreatingLobby
            && !host.LobbyReadyDecision().StartHostSession,
            "create: a lobby request alone does not start the host session");
        bool created = host.HandleLobbyCreated(gen, true, "109775241000000001");
        host.SetLobbyMembers(new string[]
        {
            "76561198000000001",
            "76561198000000002",
        });
        Check(created && host.Phase == SteamLobbyPhase.LobbyReady
            && host.LobbyReadyDecision().StartHostSession,
            "create: the host session starts only after LobbyCreated succeeds");
        Check(host.AdmitPeer("76561198000000002", 1, false) == SteamAdmission.RejectedUnknownPeer,
            "create: before the handshake a lobby member is not an expected gameplay peer");
        Check(host.NoteHostSessionStarted() && host.Phase == SteamLobbyPhase.SessionHandshake,
            "create: the host enters the handshake only when its own session really started");
        Check(SteamLobbySession.Capacity == 4 && SteamLobbySession.MaxClients == 3,
            "create: the lobby is capacity 4 and the host admits at most three clients");

        SteamLobbySession failedHost = new SteamLobbySession(true);
        int failedGen = failedHost.BeginCreateLobby("76561198000000001");
        failedHost.HandleLobbyCreated(failedGen, false, "");
        Check(failedHost.Phase == SteamLobbyPhase.Idle && failedHost.Releases == 1,
            "create: a failed LobbyCreated releases the half-built state and returns to Idle");

        // ---- S-03：迟到的回调不许复活旧 lobby（operation generation）----
        LegacySteamLobby legacyLate = new LegacySteamLobby();
        legacyLate.OnLobbyCreated(true, "109775241000000003");
        Check(legacyLate.TransportOpen,
            "legacy: a callback that arrives after the user cancelled still revives the old lobby");

        SteamLobbySession cancelling = new SteamLobbySession(true);
        int cancelGen = cancelling.BeginCreateLobby("76561198000000001");
        cancelling.Leave("user-cancelled");
        Check(cancelling.Phase == SteamLobbyPhase.Idle && cancelling.Cancels == 1,
            "cancel: leaving returns to Idle and counts the cancel");
        Check(cancelling.HandleLobbyCreated(cancelGen, true, "109775241000000003") == false,
            "cancel: a late successful callback for the cancelled operation is refused");
        Check(cancelling.Phase == SteamLobbyPhase.Idle && cancelling.StaleCallbacks == 1,
            "cancel: the refused late callback is counted as stale and does not change the phase");
        Check(!cancelling.LobbyReadyDecision().StartHostSession,
            "cancel: no host session can start from a stale callback");

        // ---- S-04：metadata 校验（协议/资产/内容白名单）----------------
        // CurrentProtocol/PreviousProtocol 由类顶部唯一锚点注入值派生（上一代=当前-1）；
        // 会话侧与 metadata 侧都必须显式写出，否则这条控制只是在比两个历史占位号，
        // 冒充"当前版本准入已验"。
        SteamLobbySession joiner = new SteamLobbySession(true);
        int joinGen = joiner.BeginJoinLobby("109775241000000001");
        SteamLobbyDecision decision = joiner.HandleLobbyEnter(joinGen, true, "109775241000000001",
            GoodMetadata(CurrentProtocol, 5), 2, CurrentProtocol, 5, "A1B2C3D4", SteamTransportCapabilities.Sockets);
        Check(decision.OpenTransport && joiner.Phase == SteamLobbyPhase.OpeningTransport,
            "join: the current protocol (" + CurrentProtocol + ") and matching metadata open the transport");

        SteamLobbySession wrongProtocol = new SteamLobbySession(true);
        int wpGen = wrongProtocol.BeginJoinLobby("109775241000000001");
        SteamLobbyDecision wp = wrongProtocol.HandleLobbyEnter(wpGen, true, "109775241000000001",
            GoodMetadata(PreviousProtocol, 5), 2, CurrentProtocol, 5, "A1B2C3D4", SteamTransportCapabilities.Sockets);
        Check(!wp.OpenTransport && wp.ReleaseHalfBuilt && wrongProtocol.MetadataRejected == 1,
            "join: a " + PreviousProtocol + " peer is refused by a " + CurrentProtocol + " session and releases the half-built state");

        SteamLobbySession wrongAssets = new SteamLobbySession(true);
        int waGen = wrongAssets.BeginJoinLobby("109775241000000001");
        SteamLobbyDecision wa = wrongAssets.HandleLobbyEnter(waGen, true, "109775241000000001",
            GoodMetadata(CurrentProtocol, 5), 2, CurrentProtocol, 4, "A1B2C3D4", SteamTransportCapabilities.Sockets);
        Check(!wa.OpenTransport && wrongAssets.MetadataRejected == 1,
            "join: a recovery revision mismatch is refused");

        SteamLobbySession notJoinable = new SteamLobbySession(true);
        SteamLobbyMetadata closed = new SteamLobbyMetadata();
        closed.Protocol = 64; closed.Recovery = 5; closed.ContentHash = "A1B2C3D4";
        closed.TransportCapability = SteamTransportCapabilities.Sockets;
        closed.HostSteamId = "76561198000000001"; closed.SessionLabel = "run-7f3a";
        closed.Joinable = false;
        int njGen = notJoinable.BeginJoinLobby("109775241000000001");
        SteamLobbyDecision nj = notJoinable.HandleLobbyEnter(njGen, true, "109775241000000001",
            closed.Serialize(), 2, 64, 5, "A1B2C3D4", SteamTransportCapabilities.Sockets);
        Check(!nj.OpenTransport && nj.Reason == "lobby-not-joinable",
            "join: a lobby that reports itself not joinable is refused");

        // 计划 11.1/11.3：传输能力不同要**单独**报 reason，不能混进 metadata-mismatch——
        // 迁移期最危险的组合正是"除了传输全一样"（房间里是 p2p1、本端只认 sns1）。
        SteamLobbySession wrongTransport = new SteamLobbySession(true);
        int wtGen = wrongTransport.BeginJoinLobby("109775241000000001");
        SteamLobbyDecision wt = wrongTransport.HandleLobbyEnter(wtGen, true, "109775241000000001",
            GoodMetadata(64, 5, SteamTransportCapabilities.LegacyP2P), 2, 64, 5, "A1B2C3D4",
            SteamTransportCapabilities.Sockets);
        Check(!wt.OpenTransport && wt.ReleaseHalfBuilt && wt.Reason == "metadata-transport"
            && wrongTransport.MetadataRejected == 1,
            "join: a p2p1 room is refused as a transport mismatch while this build speaks sns1");

        // metadata 里不许出现钱包/checkpoint/秘密/本机路径（计划 16.2 第 3 条）。
        string[] forbidden = new string[]
        {
            "p=64;r=5;c=A1B2C3D4;h=76561198000000001;s=run-7f3a;j=1;wallet=12",
            "p=64;r=5;c=A1B2C3D4;h=76561198000000001;s=run-7f3a;j=1;checkpoint=C:\\saves",
            "p=64;r=5;c=A1B2C3D4;h=76561198000000001;s=run-7f3a;j=1;secret=abc",
            "p=64;r=5;c=A1B2C3D4;h=76561198000000001;s=C:\\Users\\me\\run;j=1",
            "p=64;r=5;c=A1B2C3D4;h=76561198000000001;s=run-7f3a;j=1;extra=1",
        };
        int forbiddenRejected = 0;
        foreach (string text in forbidden)
        {
            SteamLobbyMetadata parsed;
            string error;
            if (!SteamLobbyMetadata.TryParse(text, out parsed, out error)) forbiddenRejected++;
        }
        Check(forbiddenRejected == forbidden.Length,
            "metadata: wallet/checkpoint/secret/path/unknown keys are all rejected ("
            + forbiddenRejected + "/" + forbidden.Length + ")");

        SteamLobbyMetadata roundTrip;
        string roundTripError;
        Check(SteamLobbyMetadata.TryParse(GoodMetadata(64, 5), out roundTrip, out roundTripError)
            && roundTrip.Protocol == 64 && roundTrip.Recovery == 5
            && roundTrip.HostSteamId == "76561198000000001" && roundTrip.Joinable
            && roundTrip.MetadataVersion == SteamLobbyMetadata.SchemaVersion
            && roundTrip.TransportCapability == SteamTransportCapabilities.Sockets,
            "metadata: the well-formed payload round-trips (protocol/recovery/host/joinable)");

        // ---- S-05：满房 -------------------------------------------------
        SteamLobbySession full = new SteamLobbySession(true);
        int fullGen = full.BeginJoinLobby("109775241000000001");
        SteamLobbyDecision fullDecision = full.HandleLobbyEnter(fullGen, true, "109775241000000001",
            GoodMetadata(64, 5), 5, 64, 5, "A1B2C3D4", SteamTransportCapabilities.Sockets);
        Check(!fullDecision.OpenTransport && fullDecision.Reason == "lobby-full"
            && full.LobbyFullRejects == 1 && full.Releases == 1,
            "join: a lobby with more members than capacity is refused as full");

        // ---- S-06：准入用真实 sender，payload 不能自称身份/slot ---------
        LegacySteamLobby legacyAdmission = new LegacySteamLobby();
        legacyAdmission.OnPeerHello("76561198999999999", "1");   // 谁说的都算
        Check(legacyAdmission.Peers.Count == 1,
            "legacy: any payload that claims an identity is admitted as that peer");

        SteamLobbySession playing = ReadyToPlay();
        Check(playing.AdmitPeer("76561198000000002", 1, false) == SteamAdmission.Accepted,
            "admission: the host admits a client that names a free slot");
        Check(playing.AdmitPeer("76561198000000002", 2, false) == SteamAdmission.RejectedSlotTaken,
            "admission: an admitted peer cannot move to another slot by claiming it");
        Check(playing.AdmitPeer("76561198000000002", 1, false) == SteamAdmission.RejectedDuplicate,
            "admission: the same peer re-announcing the same slot is a duplicate, not a new admit");
        Check(playing.AdmitPeer("76561198000000006", 1, false) == SteamAdmission.RejectedUnknownPeer,
            "admission: a SteamID outside the lobby roster is refused before slot claims are considered");
        Check(playing.AdmitPeer("76561198000000003", 2, false) == SteamAdmission.Accepted
            && playing.AdmitPeer("76561198000000004", 3, false) == SteamAdmission.Accepted,
            "admission: the host admits up to three clients");
        SteamLobbySession fullRoster = ReadyToPlayWithRoster(new string[]
        {
            "76561198000000002",
            "76561198000000003",
            "76561198000000004",
            "76561198000000005",
        });
        fullRoster.AdmitPeer("76561198000000002", 1, false);
        fullRoster.AdmitPeer("76561198000000003", 2, false);
        fullRoster.AdmitPeer("76561198000000004", 3, false);
        Check(fullRoster.AdmitPeer("76561198000000005", 0, false) == SteamAdmission.RejectedUnknownPeer,
            "admission: once the host has three clients, the roster gate refuses another client");

        SteamLobbySession slotRange = ReadyToPlayWithRoster(new string[] { "76561198999999999" });
        Check(slotRange.AdmitPeer("76561198999999999", 9, false)
            == SteamAdmission.RejectedSlotOutOfRange,
            "admission: a claimed slot outside 0..3 is refused");
        Check(slotRange.AdmitPeer("not-a-steamid", 1, false) == SteamAdmission.RejectedUnknownPeer,
            "admission: a sender that is not a SteamID is refused");
        Check(slotRange.AdmitPeer("76561198000000009", 1, true) == SteamAdmission.RejectedUnknownPeer,
            "admission: a second host outside the roster is refused before role claims are considered");

        SteamLobbySession clientSide = new SteamLobbySession(true);
        int csGen = clientSide.BeginJoinLobby("109775241000000001");
        clientSide.HandleLobbyEnter(csGen, true, "109775241000000001",
            GoodMetadata(64, 5), 2, 64, 5, "A1B2C3D4", SteamTransportCapabilities.Sockets);
        clientSide.NoteTransportOpened(true, "fake");
        clientSide.NoteSessionEstablished();
        Check(clientSide.AdmitPeer("76561198000000001", 0, true) == SteamAdmission.Accepted,
            "admission: a client accepts the host it resolved from validated metadata");
        Check(clientSide.AdmitPeer("76561198000000007", 2, false) == SteamAdmission.RejectedUnknownPeer,
            "admission: a client refuses a non-host sender before it can claim a player slot");

        SteamLobbySession idle = new SteamLobbySession(true);
        idle.SetLobbyMembers(new string[] { "76561198000000002" });
        Check(idle.AdmitPeer("76561198000000002", 1, false) == SteamAdmission.RejectedUnknownPeer,
            "admission: before the session exists no sender is an expected gameplay peer");

        // ---- S-07：包上限与未准入 sender（计划 16.3）-------------------
        LegacySteamLobby legacySizes = new LegacySteamLobby();
        legacySizes.Send(64000);
        Check(legacySizes.SentSizes.Contains(64000),
            "legacy: the send path has no ceiling and hands an oversized payload to the transport");

        string packetError;
        Check(!playing.NoteIncomingPacket("76561198000000002", SteamLobbySession.PacketSizeBegin + 1,
            out packetError) && packetError == "oversize-datagram" && playing.OversizePackets == 1,
            "packets: an oversize datagram is refused with an explicit error, never truncated");
        Check(playing.NoteIncomingPacket("76561198000000002", SteamLobbySession.PacketSizeBegin,
            out packetError),
            "packets: a datagram at the ceiling is accepted");
        Check(!playing.NoteIncomingPacket("76561198999999999", 64, out packetError)
            && packetError == "unadmitted-sender",
            "packets: a packet from a sender that was never admitted is refused");
        Check(SteamLobbySession.PacketSizeBegin == 1200,
            "packets: the first version starts from the shared 1200-byte ceiling");

        // ---- S-08：断线进 Suspended，有限退避后放弃 --------------------
        SteamLobbySession dropped = ReadyToPlay();
        dropped.AdmitPeer("76561198000000002", 1, false);
        dropped.NoteSessionFailure("P2PSessionConnectFail_t");
        Check(dropped.Phase == SteamLobbyPhase.Suspended && dropped.Suspends == 1,
            "drop: a session failure moves the lobby to Suspended instead of ending the run");
        Check(dropped.AdmittedCount > 0 && dropped.SlotOf("76561198000000002") == 1,
            "drop: Suspended keeps the admitted participants (durable state is not discarded)");

        double now = 100.0;
        double delay;
        bool first = dropped.BeginReconnect(now, out delay);
        Check(first && Math.Abs(delay - 0.5) < 0.0001 && dropped.Phase == SteamLobbyPhase.Reconnecting,
            "reconnect: the first attempt backs off 0.5s and leaves Suspended");
        double second;
        dropped.BeginReconnect(now, out second);
        Check(Math.Abs(second - 1.0) < 0.0001, "reconnect: the second attempt doubles the delay");
        for (int i = 0; i < 10; i++) dropped.BeginReconnect(now, out delay);
        Check(dropped.ReconnectBudgetExhausted && !dropped.BeginReconnect(now, out delay)
            && dropped.ReconnectGivesUp == 1,
            "reconnect: the budget is bounded and giving up is counted, not retried forever");
        Check(!dropped.ReconnectDue(now), "reconnect: a giving-up session is not due for another attempt");

        SteamLobbySession recovered = ReadyToPlay();
        recovered.NoteSessionFailure("timeout");
        double d1;
        recovered.BeginReconnect(50.0, out d1);
        Check(!recovered.ReconnectDue(50.2) && recovered.ReconnectDue(50.5),
            "reconnect: the next attempt is due only after its own delay elapsed");
        recovered.NoteBaselineInstalled();
        Check(recovered.Phase == SteamLobbyPhase.Reconnecting && recovered.ReconnectAttempts == 1,
            "reconnect: a baseline from the old link cannot confirm a new transport");
        recovered.NoteReconnectEstablished();
        Check(recovered.Phase == SteamLobbyPhase.BaselineSync,
            "reconnect: a reconnected peer re-enters the baseline instead of jumping to Playing");
        recovered.NoteBaselineInstalled();
        Check(recovered.Phase == SteamLobbyPhase.Playing && recovered.ReconnectAttempts == 0,
            "reconnect: a fresh baseline returns to Playing and clears the attempt count");

        // ---- S-09：lobby owner 变化不改玩法权威 ------------------------
        string authorityBefore = playing.HostSteamId;
        bool authorityHeld = playing.NoteLobbyOwnerChanged("76561198000000003");
        Check(authorityHeld && playing.HostSteamId == authorityBefore
            && playing.LobbyOwnerSteamId == "76561198000000003" && playing.OwnerChanges == 1,
            "owner: a lobby-owner change is recorded for discovery but grants no gameplay authority");

        // ---- S-10：邀请（热邀请要明确离局，冷启动先排队）---------------
        SteamJoinDecision hot = playing.HandleJoinRequested("109775241000000009", true);
        Check(hot == SteamJoinDecision.RequiresExplicitLeave
            && playing.Phase == SteamLobbyPhase.Playing
            && playing.InviteRefusedInSession == 1,
            "invite: while in another run the invite requires an explicit leave and does not touch it");

        SteamLobbySession cold = new SteamLobbySession(true);
        Check(cold.HandleJoinRequested("109775241000000010", false) == SteamJoinDecision.QueuedPendingInvite
            && cold.PendingInviteCount == 1,
            "invite: a cold-start invite is queued for later");
        string pending;
        Check(!cold.TryConsumePendingInvite(false, out pending)
            && cold.TryConsumePendingInvite(true, out pending)
            && pending == "109775241000000010" && cold.PendingInviteCount == 0,
            "invite: the queued invite is consumed only once the runtime is ready");

        // ---- S-11：昵称按不可信输入处理 --------------------------------
        Check(SteamLobbySession.SanitizeDisplayName("bad\u0007name\n[cmd]{x}") == "badnamecmdx",
            "name: control characters and UI-looking brackets are stripped from a Steam name");
        string longName = new string('a', 200);
        Check(SteamLobbySession.SanitizeDisplayName(longName).Length == 32,
            "name: a display name is clamped to 32 characters");
        Check(SteamLobbySession.SanitizeDisplayName("  two   spaces  ") == "two spaces",
            "name: surrounding and repeated spaces are collapsed");

        // ---- S-12：状态机形状与计划 16.2 的阶段表一致 ------------------
        string[] planned = new string[] { "Unavailable", "Idle", "CreatingLobby", "LobbyReady",
            "JoiningLobby", "ValidatingMetadata", "OpeningTransport", "SessionHandshake",
            "BaselineSync", "Playing", "Suspended", "Reconnecting", "Leaving" };
        int named = 0;
        foreach (string name in planned)
        {
            SteamLobbyPhase phase = (SteamLobbyPhase)Enum.Parse(typeof(SteamLobbyPhase), name);
            if (SteamLobbySession.PhaseName(phase) == name) named++;
        }
        Check(named == planned.Length,
            "contract: every phase named by plan 16.2 exists and reports its own name ("
            + named + "/" + planned.Length + ")");

        // ---- S-13：加入目标分类（一个地址框，两种方案）------------------
        // 旧形态反例：Steam 入口最常见的偷懒写法是"有 4 段数字就是 IP，否则当房间号"，
        // 于是 IPv4 被送去 JoinLobby、房间号被送去 UDP 解析——两边都错。下面的
        // `LegacyJoinTarget` 就是它的可执行复刻。
        Check(LegacyJoinTarget("127.0.0.1:7777") != SteamJoinTargets.Classify("127.0.0.1:7777")
            && LegacyJoinTarget("76561198000000001") != SteamJoinTargets.Classify("76561198000000001"),
            "join: the legacy has-four-parts rule misroutes both an IP and a lobby id (counterexample)");
        Check(SteamJoinTargets.Classify("127.0.0.1:7777") == SteamJoinTarget.IpAddress
            && SteamJoinTargets.Classify("192.168.1.20") == SteamJoinTarget.IpAddress,
            "join: an address with a port or plain IPv4 stays on the IP path");
        Check(SteamJoinTargets.Classify("76561198000000001") == SteamJoinTarget.SteamLobbyId
            && SteamJoinTargets.Classify(" 109775241000000001 ") == SteamJoinTarget.SteamLobbyId,
            "join: a 15..20 digit decimal id is routed to the Steam lobby path");
        Check(SteamJoinTargets.Classify("") == SteamJoinTarget.Invalid
            && SteamJoinTargets.Classify("   ") == SteamJoinTarget.Invalid,
            "join: an empty entry is neither an IP nor a lobby id");
        Check(SteamJoinTargets.Classify("12345") == SteamJoinTarget.IpAddress
            && SteamJoinTargets.Classify("live.host.name") == SteamJoinTarget.IpAddress,
            "join: short digit strings and hostnames are left to the existing IP parser, not guessed");
        string longAddress = new string('a', 52) + "." + new string('b', 52) + ".example.org:65535";
        Check(ClipboardText.Clean(longAddress + "\r\n", 260) == longAddress
            && ClipboardText.Clean(longAddress).Length == ClipboardText.MaxPasteLength,
            "join: pasting a long host preserves the port without increasing other input limits");
        Check(SteamJoinTargets.Classify(longAddress) == SteamJoinTarget.IpAddress
            && SteamJoinTargets.Classify("steam:76561198000000001") == SteamJoinTarget.SteamPeerAddress,
            "join: host:port and saved Steam identities stay on separate paths");

        // ---- S-14：Steam 传输策略（1200B 起步、超限不截断、四通道映射）----
        // 旧形态反例：把超限包**截断**到上限再发（`LegacyTruncatingSender`），
        // 对端收到的是一个长度合法、内容残缺的 datagram——比失败更糟。
        string policyError = "";
        Check(LegacyTruncatingSender(1300) == SteamTransportPolicy.StartDatagramBytes
            && !SteamTransportPolicy.AcceptSendSize(1300, out policyError)
            && policyError == SteamTransportPolicy.OversizeError,
            "size: the legacy sender truncates an oversize datagram; the policy refuses it explicitly");
        Check(SteamTransportPolicy.AcceptSendSize(SteamTransportPolicy.StartDatagramBytes, out policyError)
            && SteamTransportPolicy.AcceptIncomingSize(1, out policyError) && policyError.Length == 0,
            "size: a datagram exactly at the 1200B start limit is accepted, an empty one is not judged here");
        Check(!SteamTransportPolicy.AcceptIncomingSize(SteamTransportPolicy.StartDatagramBytes + 1, out policyError)
            && policyError == SteamTransportPolicy.OversizeError,
            "size: an incoming datagram above the limit is refused with a named error");
        Check(!SteamTransportPolicy.AcceptIncomingSize(-1, out policyError) && policyError == "bad-length",
            "size: a negative length is a named error, not a wrap-around");
        int channelHits = 0;
        foreach (ChannelId channel in new ChannelId[] { ChannelId.Control, ChannelId.State, ChannelId.Event, ChannelId.Bulk })
            if (SteamTransportPolicy.ChannelIndex(channel) >= 0
                && SteamTransportPolicy.ChannelIndex(channel) < SteamTransportPolicy.ChannelCount
                && SteamTransportPolicy.AcceptChannel(channel, out policyError)) channelHits++;
        Check(channelHits == 4 && SteamTransportPolicy.ChannelCount == 4,
            "channel: the four application channels map into the four Steam channels");
        Check(!SteamTransportPolicy.AcceptChannel((ChannelId)7, out policyError)
            && policyError == SteamTransportPolicy.ChannelError,
            "channel: a channel outside the contract is refused by name");
        // 这里只测保留的历史 helper / 探针档位，不代表生产 adapter 的可靠性。
        // 生产每包 Delivery 的 SDK 映射由 SteamLegacyDeliveryTests 经真实 TrySend 覆盖。
        bool unreliableProbeDefault = true;
        foreach (ChannelId channel in new ChannelId[] { ChannelId.Control, ChannelId.State, ChannelId.Event, ChannelId.Bulk })
            if (SteamTransportPolicy.ReliabilityFor(channel) != SteamReliability.UnreliableNoDelay)
                unreliableProbeDefault = false;
        Check(unreliableProbeDefault,
            "probe mode: the historical helper defaults to unreliable-no-delay, not a production-wide send mode");
        SteamTransportPolicy.ReliableMode = true;
        bool reliableProbeSwitched = true;
        foreach (ChannelId channel in new ChannelId[] { ChannelId.Control, ChannelId.State, ChannelId.Event, ChannelId.Bulk })
            if (SteamTransportPolicy.ReliabilityFor(channel) != SteamReliability.Reliable)
                reliableProbeSwitched = false;
        SteamTransportPolicy.ReliableMode = false;
        Check(reliableProbeSwitched && SteamTransportPolicy.ReliabilityFor(ChannelId.State) == SteamReliability.UnreliableNoDelay,
            "probe mode: the historical helper switch is explicit and reversible; the adapter follows each send policy");

        // ---- S-15：预期 peer 判据（P2P 会话只开给 roster 里的人）--------
        SteamLobbySession hosting = ReadyToPlay();
        Check(hosting.ExpectedPeer("76561198000000002", false)
            && !hosting.ExpectedPeer("76561198000000002", true)
            && !hosting.ExpectedPeer("not-a-number", false),
            "peer: a host opens P2P to a decimal client id, refuses a second host and a malformed id");
        int admitted = (int)hosting.AdmitPeer("76561198000000002", 1, false);
        Check(admitted == (int)SteamAdmission.Accepted && hosting.SlotOf("76561198000000002") == 1,
            "peer: an admitted client is the only kind the host keeps a session for");
        SteamLobbySession joining = new SteamLobbySession(true);
        int clientGen = joining.BeginJoinLobby("109775241000000001");
        SteamLobbyDecision clientDecision = joining.HandleLobbyEnter(clientGen, true, "109775241000000001",
            GoodMetadata(64, 5), 2, 64, 5, "A1B2C3D4", SteamTransportCapabilities.Sockets);
        joining.NoteTransportOpened(true, "opened");
        Check(clientDecision.OpenTransport && joining.HostSteamId == "76561198000000001"
            && joining.Phase == SteamLobbyPhase.SessionHandshake
            && joining.ExpectedPeer("76561198000000001", true)
            && !joining.ExpectedPeer("76561198000000009", true),
            "peer: a joining client only opens P2P to the host named by the validated metadata");
        Check(!joining.ExpectedPeer("76561198000000001", false),
            "peer: another client in the lobby cannot pose as the authority over P2P");

        // ---- S-16：`+connect_lobby`（好友在游戏外点"加入游戏"）---------
        // 计划 16.2 第 4 条：冷启动的邀请必须先排队、等运行时就绪再处理。R13 之前这一段
        // 没有任何代码读它，于是被邀请的好友落到普通主菜单，加入入口是"输入 IP"。
        string argError;
        Check(LegacyStartupArgs(new string[] { "+connect_lobby", "109775241000000001" }) == ""
            && SteamCommandLine.FindConnectLobby(
                new string[] { "EtG.exe", "+connect_lobby", "109775241000000001" }, out argError)
                == "109775241000000001" && argError.Length == 0,
            "cmdline: the raw startup argument the legacy path ignored is parsed as a room id");
        Check(SteamCommandLine.FindConnectLobby(
                new string[] { "+connect_lobby=109775241000000001" }, out argError)
                == "109775241000000001",
            "cmdline: the +connect_lobby=<id> form is recognised as well");
        Check(SteamCommandLine.FindConnectLobby(
                new string[] { "-windowed", "-etgm-listen", "7777", "127.0.0.1:7777" }, out argError) == ""
                && argError.Length == 0,
            "cmdline: an ordinary command line queues nothing at all");
        Check(SteamCommandLine.FindConnectLobby(new string[] { "+connect_lobby" }, out argError) == ""
            && argError == "empty-lobby-argument",
            "cmdline: a switch with no value is a named error instead of an empty room id");
        Check(SteamCommandLine.FindConnectLobby(new string[] { "+connect_lobby", "not-a-lobby" }, out argError) == ""
            && argError.StartsWith("bad-lobby-argument") && argError.IndexOf("not-a-lobby", StringComparison.Ordinal) < 0,
            "cmdline: a malformed argument is refused without echoing the untrusted text back");
        Check(SteamCommandLine.FindConnectLobby(new string[] { "+CONNECT_LOBBY", "109775241000000001" }) 
                == "109775241000000001",
            "cmdline: the switch is matched case-insensitively like every other Unity argument");
        SteamLobbySession invited = new SteamLobbySession(true);
        string coldLobby;
        invited.HandleJoinRequested(SteamCommandLine.FindConnectLobby(
            new string[] { "+connect_lobby", "109775241000000009" }), false);
        Check(invited.PendingInviteCount == 1 && invited.TryConsumePendingInvite(true, out coldLobby)
            && coldLobby == "109775241000000009",
            "cmdline: a cold-start lobby id goes through the same pending-invite queue as a hot invite");

        // ---- S-17：房间成员列表（昵称不可信 + 空位 + 溢出）-------------
        Check(LegacyRosterLine("bad\u0007name\n[cmd]{x}") != "1. " + SteamRoster.CleanName("bad\u0007name\n[cmd]{x}")
            && SteamRoster.CleanName("bad\u0007name\n[cmd]{x}") == "badnamecmdx",
            "roster: the legacy line keeps control characters and UI-looking brackets; the roster strips them");
        String longSteamName = new string('x', 120);
        Check(LegacyRosterLine(longSteamName).Length > 100
            && SteamRoster.CleanName(longSteamName).Length == SteamRoster.MaxNameLength,
            "roster: a long Steam name is clamped to the row budget instead of pushing the layout");
        Check(SteamRoster.CleanName("") == SteamRoster.UnknownName
            && SteamRoster.CleanName(null) == SteamRoster.UnknownName
            && SteamRoster.CleanName("   ") == SteamRoster.UnknownName,
            "roster: an empty or blank name gets an explicit placeholder");
        List<SteamRosterMember> roster = new List<SteamRosterMember>();
        SteamRosterMember hostMember = new SteamRosterMember();
        hostMember.SteamId = "76561198000000001"; hostMember.Name = "Host";
        hostMember.IsHost = true; hostMember.IsOwner = true;
        SteamRosterMember guestMember = new SteamRosterMember();
        guestMember.SteamId = "76561198000000002"; guestMember.Name = "Guest"; guestMember.IsSelf = true;
        roster.Add(hostMember); roster.Add(guestMember);
        int[] slots = SteamRoster.Slots(roster, SteamLobbySession.Capacity);
        Check(slots.Length == 4 && slots[0] == 0 && slots[1] == 1 && slots[2] == -1 && slots[3] == -1,
            "roster: a four-slot layout keeps empty places explicit (nobody is shown twice)");
        Check(SteamRoster.Overflow(roster, SteamLobbySession.Capacity) == 0,
            "roster: a room that fits reports no overflow");
        List<SteamRosterMember> crowded = new List<SteamRosterMember>(roster);
        for (int i = 0; i < 3; i++) crowded.Add(guestMember);
        Check(SteamRoster.Overflow(crowded, SteamLobbySession.Capacity) == 1
            && SteamRoster.Slots(crowded, SteamLobbySession.Capacity)[3] == 3,
            "roster: members beyond capacity are counted as overflow instead of silently dropped");
        int[] empty = SteamRoster.Slots(null, SteamLobbySession.Capacity);
        Check(empty.Length == 4 && empty[0] == -1 && SteamRoster.Overflow(null, 4) == 0,
            "roster: an empty roster is four empty places, not a null dereference");

        System.IO.File.WriteAllLines(System.IO.Path.Combine(outDir, "r13-contract.log"),
            lines.ToArray(), new UTF8Encoding(false));
        return failures;
    }

    public static string Report()
    {
        StringBuilder sb = new StringBuilder();
        foreach (string line in lines) sb.AppendLine(line);
        return sb.ToString();
    }
}
