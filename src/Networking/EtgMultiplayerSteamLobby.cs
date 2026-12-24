using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace EtgMultiplayer
{
    // R13（计划 16.2/16.4）：Steam lobby 与连接状态机。
    //
    // 这一份是**可离线验证的状态机**：它不引用 `Steamworks`、不引用 UnityEngine，只吃"事件"
    // 并给出"决定"。理由与计划 16.4 一致——fake bridge 先关状态机单元层（回调顺序/迟到/取消、
    // metadata 不符、满房、wrong sender/slot、超大包、Steam 不可用），真实 P2P 只能在四账号
    // 实机上关闭。
    //
    // 状态机本身不管玩法：它只决定"现在该不该开始 host session / 建 P2P / 进 baseline"，
    // 权威与账本仍在既有的 Session/Authority 层，本文件不复制任何 ACL 或 ledger。

    public enum SteamLobbyPhase
    {
        Unavailable = 0,       // 没有 Steam 运行时（离线/未登录），IP 入口照旧可用
        Idle = 1,
        CreatingLobby = 2,
        LobbyReady = 3,
        JoiningLobby = 4,
        ValidatingMetadata = 5,
        OpeningTransport = 6,
        SessionHandshake = 7,
        BaselineSync = 8,
        Playing = 9,
        Suspended = 10,
        Reconnecting = 11,
        Leaving = 12,
    }

    public enum SteamAdmission
    {
        Accepted = 0,
        RejectedNotInSession = 1,   // 还没到握手/基线阶段，任何业务包都不收
        RejectedUnknownPeer = 2,    // 不在本 lobby 的预期 peer 里
        RejectedNotExpectedRole = 3,// 主机侧不许再收一个 host；客户端侧只认 host
        RejectedSlotTaken = 4,
        RejectedSlotOutOfRange = 5, // payload 不能自称别人的 slot/身份
        RejectedTooManyClients = 6,
        RejectedDuplicate = 7,
    }

    public enum SteamJoinDecision
    {
        Accepted = 0,
        QueuedPendingInvite = 1,     // 冷启动/未就绪：先排队
        RequiresExplicitLeave = 2,   // 已在别的一局里：不许覆盖现有进度
        RefusedUnavailable = 3,      // Steam 不可用
    }

    public sealed class SteamLobbyMetadata
    {
        // 计划 16.2 第 3 条：metadata 只放协议/资产能力、host id、非秘密 session 标识、可加入状态。
        // 这里用**白名单**实现——只有列出来的键能被解析，多一个键就是不合格，而不是"忽略未知键"。
        public const string Key = "etgm";
        internal const string PingLocationKey = "etgm_ping_location"; // Separate optional SDK key, not part of the admission record.
        internal const string DifficultyKey = "etgm_diff"; // 仅供目录展示，不进 etgm 准入或恢复记录。
        public const int MaxProtocol = int.MaxValue;
        public const int MaxTextBytes = 512;
        public const int MaxLabelLength = 24;

        // 计划 11.1：版本化 schema。v=1 是迁移前的六键 `p/r/c/h/s/j`（那时不含 v/t 键本身），
        // v=2 是正式八键 `v/t/p/r/c/h/s/j`。旧六键仍能解析，但只用于目录里显示"不兼容"，
        // **不能**作为加入目标（`MatchesTransport` 要求 v==2 且 t 相等）。
        public const int LegacySchemaVersion = 1;
        public const int SchemaVersion = 2;
        // 能力串的**形状**上限：值本身不在这里校验（未知 t 要能被解析出来并明确判为不匹配，
        // 而不是当成 Legacy 或 Sockets）。
        public const int MaxTransportCharacters = 16;

        // 默认写 v=2：新建的 metadata 是"本端要发布的房间"，它必须带能力串。
        // 忘记填 TransportCapability 会在发布读回校验时立刻失败，而不是悄悄发一个旧格式房间。
        public int MetadataVersion = SchemaVersion;
        public string TransportCapability = "";
        public int Protocol;
        public int Recovery;
        public string ContentHash = "";
        public string HostSteamId = "";
        public string SessionLabel = "";
        public bool Joinable;

        private static readonly string[] ForbiddenMarkers = new string[]
        {
            // 明写的否定判据：钱包/checkpoint/秘密/本机路径都不许出现在这里。
            "wallet", "checkpoint", "secret", "token", "password", "auth",
            "coin", "escrow", "save", "path", "\\\\", ":/", "\\\\?\\",
        };

        public string Serialize()
        {
            StringBuilder sb = new StringBuilder();
            if (MetadataVersion >= SchemaVersion)
            {
                // 计划 11.1：新格式**恰好**八键 `v/t/p/r/c/h/s/j`，键序固定，便于 readback 对比。
                sb.Append("v=").Append(SchemaVersion.ToString(CultureInfo.InvariantCulture));
                sb.Append(";t=").Append(TransportCapability);
            }
            sb.Append(";p=").Append(Protocol.ToString(CultureInfo.InvariantCulture));
            sb.Append(";r=").Append(Recovery.ToString(CultureInfo.InvariantCulture));
            sb.Append(";c=").Append(ContentHash);
            sb.Append(";h=").Append(HostSteamId);
            sb.Append(";s=").Append(SessionLabel);
            sb.Append(";j=").Append(Joinable ? "1" : "0");
            return sb.ToString();
        }

        // 解析即校验：键必须**恰好**是这六个，值必须能过各自的形状检查。
        public static bool TryParse(string text, out SteamLobbyMetadata meta, out string error)
        {
            meta = null;
            error = "";
            if (string.IsNullOrEmpty(text)) { error = "empty-metadata"; return false; }
            if (Encoding.UTF8.GetByteCount(text) > MaxTextBytes) { error = "oversize-metadata"; return false; }

            string lower = text.ToLowerInvariant();
            foreach (string marker in ForbiddenMarkers)
            {
                if (lower.IndexOf(marker, StringComparison.Ordinal) >= 0)
                {
                    error = "forbidden-metadata-content:" + marker;
                    return false;
                }
            }

            SteamLobbyMetadata parsed = new SteamLobbyMetadata();
            HashSet<string> seen = new HashSet<string>();
            string[] parts = text.Split(';');
            foreach (string part in parts)
            {
                if (part.Length == 0) continue;
                int eq = part.IndexOf('=');
                if (eq <= 0) { error = "malformed-metadata-field"; return false; }
                string k = part.Substring(0, eq);
                string v = part.Substring(eq + 1);
                if (!seen.Add(k)) { error = "duplicate-metadata-key:" + k; return false; }
                switch (k)
                {
                    case "v":
                        // 显式版本号必须与键集合自洽：v=1 只允许配六键，v=2 只允许配八键（下面统一检查）。
                        int version;
                        if (!int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out version)
                            || version < LegacySchemaVersion || version > SchemaVersion)
                        { error = "bad-metadata-version"; return false; }
                        parsed.MetadataVersion = version;
                        break;
                    case "t":
                        // 只校验形状，不校验取值：未知 t 必须能被解析出来（好让目录显示"不兼容"），
                        // 但绝不默认成 Legacy 或 Sockets（计划 11.1）。
                        if (!IsCapability(v)) { error = "bad-transport-capability"; return false; }
                        parsed.TransportCapability = v;
                        break;
                    case "p":
                        int protocol;
                        if (!int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out protocol)
                            || protocol <= 0 || protocol > MaxProtocol) { error = "bad-protocol"; return false; }
                        parsed.Protocol = protocol;
                        break;
                    case "r":
                        int recovery;
                        if (!int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out recovery)
                            || recovery <= 0) { error = "bad-recovery"; return false; }
                        parsed.Recovery = recovery;
                        break;
                    case "c":
                        if (!IsHex(v, 8, 64)) { error = "bad-content-hash"; return false; }
                        parsed.ContentHash = v;
                        break;
                    case "h":
                        if (!IsDecimal(v, 1, 20)) { error = "bad-host-id"; return false; }
                        parsed.HostSteamId = v;
                        break;
                    case "s":
                        if (SanitizeLabel(v) != v || v.Length == 0) { error = "bad-session-label"; return false; }
                        parsed.SessionLabel = v;
                        break;
                    case "j":
                        if (v != "0" && v != "1") { error = "bad-joinable"; return false; }
                        parsed.Joinable = v == "1";
                        break;
                    default:
                        error = "unknown-metadata-key:" + k;
                        return false;
                }
            }
            // 六键旧格式与八键新格式各自必须**完整**；只有 v 或只有 t 的"半升级"一律拒绝——
            // 半升级的房间无法判断它到底是哪种传输，放行就等于默认猜一个（计划 11.1）。
            // 因此合法形状恰好两种：`{p,r,c,h,s,j}` 与 `{v,t,p,r,c,h,s,j}`。
            if (seen.Contains("v") != seen.Contains("t"))
            {
                error = "half-upgraded-metadata";
                return false;
            }
            if (!seen.Contains("c") || !seen.Contains("j") || !seen.Contains("p")
                || !seen.Contains("r") || !seen.Contains("h") || !seen.Contains("s"))
            {
                error = "incomplete-metadata";
                return false;
            }
            if (seen.Contains("v"))
            {
                if (seen.Count != 8 || parsed.MetadataVersion != SchemaVersion
                    || parsed.TransportCapability.Length == 0)
                { error = "bad-metadata-version"; return false; }
            }
            else
            {
                // 六键旧格式必须**显式**把版本降回 1：字段默认值是 SchemaVersion（新格式），
                // 只拿默认值去比较会把每一个旧房间都当成损坏 metadata 拒掉。
                if (seen.Count != 6) { error = "incomplete-metadata"; return false; }
                parsed.MetadataVersion = LegacySchemaVersion;
            }
            meta = parsed;
            return true;
        }

        // 计划 11.1：传输能力必须单独判，并且**先**判——协议/恢复/内容都对但传输不同的两个房间
        // 是最危险的情况（一端走旧 P2P、另一端只收 Sockets），不能混进一条 metadata-mismatch 里
        // 让人分不清。expectedTransport 为空 ⇒ 视为不匹配（调用方必须显式给出预期能力）。
        public bool MatchesTransport(string expectedTransport)
        {
            if (MetadataVersion != SchemaVersion) return false;
            if (string.IsNullOrEmpty(expectedTransport)) return false;
            return string.Equals(TransportCapability, expectedTransport, StringComparison.Ordinal);
        }

        public bool MatchesCapabilities(int protocol, int recovery, string contentHash, string expectedTransport)
        {
            if (!MatchesTransport(expectedTransport)) return false;
            if (Protocol != protocol || Recovery != recovery) return false;
            return !string.IsNullOrEmpty(contentHash) && !string.IsNullOrEmpty(ContentHash)
                && string.Equals(ContentHash, contentHash, StringComparison.OrdinalIgnoreCase);
        }

        // 能力串形状：小写字母/数字，1..MaxTransportCharacters。取值语义交给 MatchesTransport，
        // 这里只负责挡住空串、路径、控制字符这类根本不该进 metadata 的东西。
        private static bool IsCapability(string value)
        {
            if (value.Length < 1 || value.Length > MaxTransportCharacters) return false;
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                bool ok = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'z');
                if (!ok) return false;
            }
            return true;
        }

        private static bool IsHex(string value, int min, int max)
        {
            if (value.Length < min || value.Length > max) return false;
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                bool hex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
                if (!hex) return false;
            }
            return true;
        }

        private static bool IsDecimal(string value, int min, int max)
        {
            if (value.Length < min || value.Length > max) return false;
            for (int i = 0; i < value.Length; i++)
            {
                if (value[i] < '0' || value[i] > '9') return false;
            }
            return true;
        }

        // session 标识只允许短标签：不给它放本机路径、控制字符或任意 UI 文本的空间。
        public static string SanitizeLabel(string value)
        {
            if (string.IsNullOrEmpty(value)) return "";
            StringBuilder sb = new StringBuilder(value.Length);
            for (int i = 0; i < value.Length && sb.Length < MaxLabelLength; i++)
            {
                char c = value[i];
                bool ok = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z')
                    || c == '-' || c == '_';
                if (ok) sb.Append(c);
            }
            return sb.ToString();
        }
    }

    public struct SteamPacket
    {
        public string senderSteamId;
        public ChannelId channel;
        public byte[] buffer;
        public int offset;
        public int count;
        public double receivedAt;
        public bool synthetic;
        public int Length { get { return count; } }
    }

    // R13（计划 16.2 第 1 条）：菜单只有一个地址框——"IP 入口保留"和"Steam 加入"共用它。
    // 所以"这串文本是 IP 还是 Steam 房间号"必须是一条**可离线验证**的判断，而不是散在 UI 里的 if。
    // 房间号是 64 位 steamID 的十进制写法（15~20 位），IPv4/主机名都到不了这个长度。
    public enum SteamJoinTarget
    {
        Invalid = 0,
        IpAddress = 1,
        SteamLobbyId = 2,
        SteamPeerAddress = 3,
    }

    public static class SteamJoinTargets
    {
        public const int MinLobbyDigits = 15;
        public const int MaxLobbyDigits = 20;
        // 恢复存档里 Steam 对端的写法前缀（`steam:<steamID64>`）。它与房间号同形：
        // 两者都是 SteamID64 的十进制写法，所以复用同一条形状判据，不另造一套。
        public const string PeerPrefix = "steam:";

        private static bool IsDecimalSteamId(string value)
        {
            if (string.IsNullOrEmpty(value) || value.Length < MinLobbyDigits || value.Length > MaxLobbyDigits)
                return false;
            for (int i = 0; i < value.Length; i++)
                if (value[i] < '0' || value[i] > '9') return false;
            return true;
        }

        public static bool IsSteamPeerAddress(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            string value = text.Trim();
            if (value.Length <= PeerPrefix.Length || !value.StartsWith(PeerPrefix, StringComparison.Ordinal))
                return false;
            return IsDecimalSteamId(value.Substring(PeerPrefix.Length));
        }

        public static bool TryExtractSteamPeerId(string text, out ulong steamId)
        {
            steamId = 0UL;
            if (!IsSteamPeerAddress(text)) return false;
            string digits = text.Trim().Substring(PeerPrefix.Length);
            return ulong.TryParse(digits, System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out steamId) && steamId != 0UL;
        }

        // SteamID64 bit layout: accountType = bits[52..55] == 8 (k_EAccountTypeChat),
        // instance = bits[32..51] contains k_EChatInstanceFlagLobby (0x40000).
        public static bool IsLobbySteamId(ulong id)
        {
            uint accountType = (uint)((id >> 52) & 0xFu);
            uint instance = (uint)((id >> 32) & 0xFFFFFu);
            return id != 0UL && accountType == 8u && (instance & 0x40000u) != 0u;
        }

        public static SteamJoinTarget Classify(string text)
        {
            if (string.IsNullOrEmpty(text)) return SteamJoinTarget.Invalid;
            string value = text.Trim();
            if (value.Length == 0) return SteamJoinTarget.Invalid;
            if (IsSteamPeerAddress(value)) return SteamJoinTarget.SteamPeerAddress;
            if (IsDecimalSteamId(value)) return SteamJoinTarget.SteamLobbyId;
            return SteamJoinTarget.IpAddress;   // 其余的仍交给既有 IP/主机名解析（不在这里判死）
        }
    }

    // R13（计划 16.3）：Steam 传输的**策略**部分（尺寸/通道/可靠性）放在可离线编译的这一侧，
    // 真正调 Steamworks 的部分在 EtgMultiplayerSteamTransport.cs。这样"1200B 起步、超限明确报错、
    // 不截断"和 channel 映射都有可复跑的离线读数，而不是只能靠实机。
    public enum SteamReliability
    {
        UnreliableNoDelay = 0,   // 历史 helper / 探针的默认请求，不代表生产传输的全局模式
        Reliable = 1,            // 探针显式请求可靠、无 Nagle 的旧档
    }

    public static class SteamTransportPolicy
    {
        public const int StartDatagramBytes = 1200;
        public const int ChannelCount = 4;
        public const string OversizeError = "oversize-datagram";
        public const string ChannelError = "bad-channel";

        // 仅保留历史兼容 helper / 探针的显式档位；不覆盖生产每包的 TransportSendPolicy。
        // 生产可靠性来自 opcode 策略表，Legacy / Sockets adapter 均按 policy.Delivery 发送。
        public static bool ReliableMode;

        public static int ChannelIndex(ChannelId channel)
        {
            return (int)channel;
        }

        public static bool AcceptChannel(ChannelId channel, out string error)
        {
            error = "";
            int index = ChannelIndex(channel);
            if (index < 0 || index >= ChannelCount) { error = ChannelError; return false; }
            return true;
        }

        public static SteamReliability ReliabilityFor(ChannelId channel)
        {
            return ReliableMode ? SteamReliability.Reliable : SteamReliability.UnreliableNoDelay;
        }

        // 收发用同一条判据：超限**明确报错**，绝不截断（计划 16.3 第 2 条）。
        public static bool AcceptSize(int length, out string error)
        {
            error = "";
            if (length < 0) { error = "bad-length"; return false; }
            if (length > StartDatagramBytes) { error = OversizeError; return false; }
            return true;
        }

        public static bool AcceptIncomingSize(int length, out string error)
        {
            return AcceptSize(length, out error);
        }

        public static bool AcceptSendSize(int length, out string error)
        {
            return AcceptSize(length, out error);
        }
    }

    // R13.2（计划 16.2 第 4 条）：好友在游戏外点"加入游戏"（Steam 好友列表 / 邀请）时，
    // Steam 把房间号作为 `+connect_lobby <id>` 放进**启动参数**。接 Steam 之前这段参数没被读，
    // 于是冷启动的好友落到普通主菜单，看到的加入入口就是"输入 IP"——正是用户报的形态。
    // 这里和菜单里的分类器同源：房间号的形状只有一种（15..20 位十进制）。
    public static class SteamCommandLine
    {
        public const string ConnectLobbySwitch = "+connect_lobby";

        // 只认两种写法：`+connect_lobby <id>` 与 `+connect_lobby=<id>`。
        // 失败时**不回显**参数内容（它是外部输入，可能带控制字符），只报形状原因。
        public static string FindConnectLobby(string[] args, out string error)
        {
            error = "";
            if (args == null) return "";
            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i] == null ? "" : args[i];
                string value = null;
                if (string.Equals(arg, ConnectLobbySwitch, StringComparison.OrdinalIgnoreCase))
                {
                    if (i + 1 < args.Length) value = args[i + 1];
                    else
                    {
                        // 光有开关没有值：明确报错，而不是当成"没有邀请"悄悄过去。
                        error = "empty-lobby-argument";
                        return "";
                    }
                }
                else if (arg.Length > ConnectLobbySwitch.Length + 1
                    && arg.StartsWith(ConnectLobbySwitch, StringComparison.OrdinalIgnoreCase)
                    && arg[ConnectLobbySwitch.Length] == '=')
                {
                    value = arg.Substring(ConnectLobbySwitch.Length + 1);
                }
                if (value == null) continue;
                string trimmed = value.Trim().Trim('"').Trim();
                if (trimmed.Length == 0)
                {
                    error = "empty-lobby-argument";
                    return "";
                }
                if (SteamJoinTargets.Classify(trimmed) != SteamJoinTarget.SteamLobbyId)
                {
                    error = "bad-lobby-argument:len=" + trimmed.Length.ToString(CultureInfo.InvariantCulture);
                    return "";
                }
                return trimmed;
            }
            return "";
        }

        public static string FindConnectLobby(string[] args)
        {
            string error;
            return FindConnectLobby(args, out error);
        }
    }

    // ---- 房间成员（R13.2，计划 16.2 第 3 条） ---------------------------
    //
    // 昵称是不可信输入（计划 16.3 末条）。这里只做两件**纯**事：清洗与排布；真正的
    // `SteamFriends` 读取和中文文案在 bridge/menu 那一侧——所以这两条可以在离线套件里跑。
    public struct SteamRosterMember
    {
        public string SteamId;
        public string Name;
        public bool IsOwner;
        public bool IsHost;
        public bool IsSelf;
    }

    public static class SteamRoster
    {
        public const int Capacity = SteamLobbySession.Capacity;
        public const int MaxNameLength = 24;
        public const string UnknownName = "?";

        // 复用状态机那条清洗（控制字符/方括号/花括号/反斜杠/尖括号剥掉、空白折叠、32 上限），
        // 这里只补"空名字给占位符"和房间列表自己的长度上限：名字再长也不能把一行挤爆。
        public static string CleanName(string raw)
        {
            string clean = SteamLobbySession.SanitizeDisplayName(raw);
            if (clean.Length == 0) return UnknownName;
            if (clean.Length > MaxNameLength)
            {
                int length = MaxNameLength;
                if (char.IsHighSurrogate(clean[length - 1])) length--;
                clean = clean.Substring(0, length).Trim();
            }
            return clean.Length == 0 ? UnknownName : clean;
        }

        // 按显示宽度截断（CJK/全角按 2 个单位、其余按 1），超长补省略号。
        // 房间名单行和四格面板的格子都拿它防“长名字把版面挤爆”，纯函数方便离线测试。
        public static string FitDisplayWidth(string text, int maxUnits)
        {
            if (string.IsNullOrEmpty(text) || maxUnits < 2) return text;
            if (DisplayWidth(text) <= maxUnits) return text;
            int units = 0;
            for (int i = 0; i < text.Length; i++)
            {
                units += DisplayWidth(text[i]);
                if (units >= maxUnits)
                {
                    int length = i;
                    if (length > 0 && char.IsHighSurrogate(text[length - 1])) length--;
                    return text.Substring(0, length) + "…";
                }
            }
            return text;
        }

        public static int DisplayWidth(string text)
        {
            int units = 0;
            if (!string.IsNullOrEmpty(text))
                for (int i = 0; i < text.Length; i++) units += DisplayWidth(text[i]);
            return units;
        }

        public static int DisplayWidth(char c) { return c > 0x2E7F ? 2 : 1; }

        // 每行放谁：返回长度为 capacity 的数组，元素是成员下标，-1 表示空位。
        // 成员多于容量时只排前 capacity 个——被省略的人数由 `Overflow` 如实报出，
        // 不能像旧写法那样"列表里看不见就当没有"。
        public static int[] Slots(IList<SteamRosterMember> members, int capacity)
        {
            if (capacity < 0) capacity = 0;
            int[] slots = new int[capacity];
            int count = members == null ? 0 : members.Count;
            for (int i = 0; i < capacity; i++) slots[i] = i < count ? i : -1;
            return slots;
        }

        public static int Overflow(IList<SteamRosterMember> members, int capacity)
        {
            int count = members == null ? 0 : members.Count;
            return count > capacity ? count - capacity : 0;
        }
    }

    // 状态机的全部对外动作都返回"决定"，由 bridge 去执行真正的 Steamworks 调用。
    public struct SteamLobbyDecision
    {
        public bool StartHostSession;      // LobbyCreated 成功后才允许
        public bool OpenTransport;         // metadata 校验通过后才允许
        public bool BeginBaseline;         // P2P + Hello 之后
        public bool ReleaseHalfBuilt;      // 失败/取消要释放半成品
        public string Reason;
    }

    public sealed class SteamLobbySession
    {
        // 计划 16.2 第 2 条：FriendsOnly、容量 4；第 6 条：host 最多三 client。
        public const int Capacity = 4;
        public const int MaxClients = Capacity - 1;
        public const int PacketSizeBegin = 1200;
        public const int MaxReconnectAttempts = 6;
        public const double ReconnectBaseSeconds = 0.5;
        public const double ReconnectCapSeconds = 8.0;

        private readonly Dictionary<string, int> admitted = new Dictionary<string, int>();  // steamId -> slot
        private readonly Dictionary<int, string> slotOwner = new Dictionary<int, string>();
        private readonly List<string> pendingInvites = new List<string>();
        private readonly List<string> rejectLog = new List<string>();
        // 设计 §6：异常 sender 不能把缓存撑大——两处列表都有严格上限，满了丢最旧的一条。
        public const int MaxRejectLog = 16;
        public const int MaxPendingInvites = 8;

        private void PushReject(string reason)
        {
            if (rejectLog.Count >= MaxRejectLog) rejectLog.RemoveAt(0);
            rejectLog.Add(reason);
        }

        private int operationGeneration;
        private int reconnectAttempts;
        private string currentLobbyId = "";
        private string role = "";
        private string hostSteamId = "";
        internal ulong HostSteamIdValue { get; private set; }
        private string lobbyOwnerSteamId = "";
        private string lastReason = "init";
        private double nextReconnectAt;

        public SteamLobbyPhase Phase { get; private set; }
        public bool Available { get; private set; }
        public int OperationGeneration { get { return operationGeneration; } }
        public string CurrentLobbyId { get { return currentLobbyId; } }
        public string HostSteamId { get { return hostSteamId; } }
        public string LastReason { get { return lastReason; } }
        public int PendingInviteCount { get { return pendingInvites.Count; } }
        public int ReconnectAttempts { get { return reconnectAttempts; } }
        public bool ReconnectBudgetExhausted { get { return reconnectAttempts >= MaxReconnectAttempts; } }
        // IP 入口不受 Steam 可用性影响（计划 16.2 第 1 条）。
        public bool IpEntryAvailable { get { return true; } }
        public bool SteamEntryAvailable { get { return Available; } }
        public int MaxDatagramBytes { get { return PacketSizeBegin; } }

        public long StartHostRequests, LobbyCreatedOk, LobbyCreatedFailed;
        public long JoinRequests, MetadataRejected, LobbyFullRejects;
        public long Admits, Rejects, OwnerChanges, OversizePackets, StaleCallbacks;
        public long Cancels, Releases, InviteQueued, InviteRefusedInSession;
        public long SessionStartFailures, Suspends, Reconnects, ReconnectGivesUp;
        public long SanitizedNames;

        public SteamLobbySession(bool steamAvailable)
        {
            Available = steamAvailable;
            Phase = steamAvailable ? SteamLobbyPhase.Idle : SteamLobbyPhase.Unavailable;
            lastReason = steamAvailable ? "idle" : "steam-unavailable";
        }

        public static string PhaseName(SteamLobbyPhase phase)
        {
            switch (phase)
            {
                case SteamLobbyPhase.Unavailable: return "Unavailable";
                case SteamLobbyPhase.Idle: return "Idle";
                case SteamLobbyPhase.CreatingLobby: return "CreatingLobby";
                case SteamLobbyPhase.LobbyReady: return "LobbyReady";
                case SteamLobbyPhase.JoiningLobby: return "JoiningLobby";
                case SteamLobbyPhase.ValidatingMetadata: return "ValidatingMetadata";
                case SteamLobbyPhase.OpeningTransport: return "OpeningTransport";
                case SteamLobbyPhase.SessionHandshake: return "SessionHandshake";
                case SteamLobbyPhase.BaselineSync: return "BaselineSync";
                case SteamLobbyPhase.Playing: return "Playing";
                case SteamLobbyPhase.Suspended: return "Suspended";
                case SteamLobbyPhase.Reconnecting: return "Reconnecting";
                case SteamLobbyPhase.Leaving: return "Leaving";
                default: return "?";
            }
        }

        public string Diagnostics()
        {
            return "st=" + PhaseName(Phase) + ":gen=" + operationGeneration
                + ":avail=" + (Available ? 1 : 0)
                + ":host=" + StartHostRequests + "/" + LobbyCreatedOk + "/" + LobbyCreatedFailed
                + ":join=" + JoinRequests + ":mrej=" + MetadataRejected + ":full=" + LobbyFullRejects
                + ":admit=" + Admits + ":rej=" + Rejects
                + ":own=" + OwnerChanges + ":big=" + OversizePackets + ":stale=" + StaleCallbacks
                + ":cancel=" + Cancels + ":rel=" + Releases
                + ":inv=" + InviteQueued + ":invref=" + InviteRefusedInSession
                + ":sessfail=" + SessionStartFailures + ":susp=" + Suspends
                + ":recon=" + Reconnects + ":giveup=" + ReconnectGivesUp;
        }

        // ---- 主机侧 ----------------------------------------------------

        public int BeginCreateLobby(string hostId)
        {
            operationGeneration++;
            if (!Available)
            {
                lastReason = "steam-unavailable";
                Phase = SteamLobbyPhase.Unavailable;
                return operationGeneration;
            }
            if (!IsDecimalId(hostId))
            {
                lastReason = "bad-host-id";
                Phase = SteamLobbyPhase.Idle;
                return operationGeneration;
            }
            hostSteamId = hostId;
            ulong hostValue;
            ulong.TryParse(hostId, NumberStyles.None, CultureInfo.InvariantCulture, out hostValue);
            HostSteamIdValue = hostValue;
            lobbyOwnerSteamId = hostId;
            role = "host";
            StartHostRequests++;
            Phase = SteamLobbyPhase.CreatingLobby;
            lastReason = "creating-lobby";
            return operationGeneration;
        }

        // 计划 16.2 第 8 条：迟到的成功回调不许复活旧 lobby。
        public bool HandleLobbyCreated(int generation, bool ok, string lobbyId)
        {
            if (generation != operationGeneration)
            {
                StaleCallbacks++;
                lastReason = "stale-lobby-created";
                return false;
            }
            // 运行时不在（离线/未登录）时，"成功"回调只可能来自别处的旧操作，不能拿它开房。
            if (!Available)
            {
                Releases++;
                Phase = SteamLobbyPhase.Unavailable;
                lastReason = "lobby-created-without-steam";
                return false;
            }
            if (!ok || string.IsNullOrEmpty(lobbyId))
            {
                LobbyCreatedFailed++;
                // 计划 16.2 第 2 条：失败要释放半建资源。
                Releases++;
                lastReason = "lobby-create-failed";
                Phase = SteamLobbyPhase.Idle;
                return false;
            }
            LobbyCreatedOk++;
            currentLobbyId = lobbyId;
            Phase = SteamLobbyPhase.LobbyReady;
            lastReason = "lobby-ready";
            return true;
        }

        // 只有 LobbyCreated 成功之后才允许启动 host session。
        public SteamLobbyDecision LobbyReadyDecision()
        {
            SteamLobbyDecision decision = new SteamLobbyDecision();
            if (Phase == SteamLobbyPhase.LobbyReady)
            {
                decision.StartHostSession = true;
                decision.Reason = "lobby-created";
            }
            else
            {
                decision.Reason = "phase-" + PhaseName(Phase);
            }
            return decision;
        }

        // 主机侧：lobby 建好并且 host session 真的起来了，才进入"等握手"。
        // 这一步是必需的——在它之前 AdmitPeer 一律拒收，避免"lobby 刚创建"就被当成开局。
        public bool NoteHostSessionStarted()
        {
            if (Phase != SteamLobbyPhase.LobbyReady) return false;
            Phase = SteamLobbyPhase.SessionHandshake;
            lastReason = "host-awaiting-hello";
            return true;
        }

        // ---- 加入侧 ----------------------------------------------------

        public int BeginJoinLobby(string lobbyId)
        {
            operationGeneration++;
            if (!Available)
            {
                lastReason = "steam-unavailable";
                Phase = SteamLobbyPhase.Unavailable;
                return operationGeneration;
            }
            if (string.IsNullOrEmpty(lobbyId))
            {
                lastReason = "bad-lobby-id";
                Phase = SteamLobbyPhase.Idle;
                return operationGeneration;
            }
            role = "client";
            currentLobbyId = lobbyId;
            JoinRequests++;
            Phase = SteamLobbyPhase.JoiningLobby;
            lastReason = "joining-lobby";
            return operationGeneration;
        }

        public SteamLobbyDecision HandleLobbyEnter(int generation, bool ok, string lobbyId,
            string metadataText, int memberCount, int protocol, int recovery, string contentHash,
            string expectedTransport, bool recoveringMember = false, bool midRunJoin = false)
        {
            SteamLobbyDecision decision = new SteamLobbyDecision();
            if (generation != operationGeneration)
            {
                StaleCallbacks++;
                decision.Reason = "stale-lobby-enter";
                lastReason = decision.Reason;
                return decision;
            }
            if (!ok)
            {
                decision.ReleaseHalfBuilt = true;
                Releases++;
                Phase = SteamLobbyPhase.Idle;
                decision.Reason = "lobby-enter-failed";
                lastReason = decision.Reason;
                return decision;
            }
            currentLobbyId = lobbyId;
            Phase = SteamLobbyPhase.ValidatingMetadata;

            if (memberCount > Capacity)
            {
                LobbyFullRejects++;
                decision.ReleaseHalfBuilt = true;
                Releases++;
                Phase = SteamLobbyPhase.Leaving;
                decision.Reason = "lobby-full";
                lastReason = decision.Reason;
                Phase = SteamLobbyPhase.Idle;
                return decision;
            }

            SteamLobbyMetadata meta;
            string error;
            if (!SteamLobbyMetadata.TryParse(metadataText, out meta, out error))
            {
                MetadataRejected++;
                decision.ReleaseHalfBuilt = true;
                Releases++;
                Phase = SteamLobbyPhase.Idle;
                decision.Reason = "metadata:" + error;
                lastReason = decision.Reason;
                return decision;
            }
            // 计划 11.1/11.3：传输能力不匹配必须单独报，不能混进 metadata-mismatch。
            // 迁移期最危险的组合是"传输不同、其余全同"（一端 p2p1、另一端只收 sns1），
            // 把它显示成普通版本差会让人以为是内容/版本问题而去重试。
            if (!meta.MatchesTransport(expectedTransport))
            {
                MetadataRejected++;
                decision.ReleaseHalfBuilt = true;
                Releases++;
                Phase = SteamLobbyPhase.Idle;
                decision.Reason = "metadata-transport";
                lastReason = decision.Reason;
                return decision;
            }
            if (!meta.MatchesCapabilities(protocol, recovery, contentHash, expectedTransport))
            {
                MetadataRejected++;
                decision.ReleaseHalfBuilt = true;
                Releases++;
                Phase = SteamLobbyPhase.Idle;
                decision.Reason = "metadata-mismatch";
                lastReason = decision.Reason;
                return decision;
            }
            if (!meta.Joinable && !recoveringMember && !midRunJoin)
            {
                MetadataRejected++;
                decision.ReleaseHalfBuilt = true;
                Releases++;
                Phase = SteamLobbyPhase.Idle;
                decision.Reason = "lobby-not-joinable";
                lastReason = decision.Reason;
                return decision;
            }

            // 主机身份来自已验证的 metadata，不来自 payload。
            hostSteamId = meta.HostSteamId;
            ulong hostValue;
            ulong.TryParse(hostSteamId, NumberStyles.None, CultureInfo.InvariantCulture, out hostValue);
            HostSteamIdValue = hostValue;
            Phase = SteamLobbyPhase.OpeningTransport;
            decision.OpenTransport = true;
            decision.Reason = "metadata-ok";
            lastReason = decision.Reason;
            return decision;
        }

        public void NoteTransportOpened(bool ok, string reason)
        {
            if (Phase != SteamLobbyPhase.OpeningTransport) return;
            if (!ok)
            {
                SessionStartFailures++;
                Phase = SteamLobbyPhase.Idle;
                lastReason = "transport-open-failed:" + reason;
                return;
            }
            Phase = SteamLobbyPhase.SessionHandshake;
            lastReason = "awaiting-hello";
        }

        public void NoteSessionEstablished()
        {
            if (Phase != SteamLobbyPhase.SessionHandshake) return;
            Phase = SteamLobbyPhase.BaselineSync;
            lastReason = "baseline";
        }

        public void NoteBaselineInstalled()
        {
            if (Phase != SteamLobbyPhase.BaselineSync && Phase != SteamLobbyPhase.Reconnecting) return;
            reconnectAttempts = 0;
            Phase = SteamLobbyPhase.Playing;
            lastReason = "playing";
        }

        // ---- 准入（计划 16.2 第 6 条 / 16.3） --------------------------

        public SteamAdmission AdmitPeer(string senderSteamId, int claimedSlot, bool senderIsHost)
        {
            if (!ExpectedPeer(senderSteamId, senderIsHost))
                return SteamAdmission.RejectedUnknownPeer;
            if (Phase != SteamLobbyPhase.SessionHandshake && Phase != SteamLobbyPhase.BaselineSync
                && Phase != SteamLobbyPhase.Playing && Phase != SteamLobbyPhase.Suspended)
            {
                Rejects++;
                PushReject("not-in-session:" + senderSteamId);
                return SteamAdmission.RejectedNotInSession;
            }
            if (!IsDecimalId(senderSteamId))
            {
                Rejects++;
                PushReject("unknown-peer:" + senderSteamId);
                return SteamAdmission.RejectedUnknownPeer;
            }
            if (role == "host")
            {
                if (senderIsHost)
                {
                    Rejects++;
                    PushReject("second-host:" + senderSteamId);
                    return SteamAdmission.RejectedNotExpectedRole;
                }
                if (admitted.Count >= MaxClients && !admitted.ContainsKey(senderSteamId))
                {
                    Rejects++;
                    PushReject("too-many:" + senderSteamId);
                    return SteamAdmission.RejectedTooManyClients;
                }
            }
            else if (!senderIsHost)
            {
                // 客户端只认 host：本 lobby 里的另一个客户端不能直接给我们发身份声明。
                Rejects++;
                PushReject("non-host:" + senderSteamId);
                return SteamAdmission.RejectedNotExpectedRole;
            }

            if (claimedSlot < 0 || claimedSlot >= Capacity)
            {
                Rejects++;
                PushReject("slot-range:" + claimedSlot);
                return SteamAdmission.RejectedSlotOutOfRange;
            }
            int existingSlot;
            if (admitted.TryGetValue(senderSteamId, out existingSlot))
            {
                if (existingSlot != claimedSlot)
                {
                    Rejects++;
                    PushReject("slot-taken:" + claimedSlot + "->" + existingSlot);
                    return SteamAdmission.RejectedSlotTaken;
                }
                return SteamAdmission.RejectedDuplicate;
            }
            string owner;
            if (slotOwner.TryGetValue(claimedSlot, out owner) && owner != senderSteamId)
            {
                Rejects++;
                PushReject("slot-owned:" + claimedSlot);
                return SteamAdmission.RejectedSlotTaken;
            }
            admitted[senderSteamId] = claimedSlot;
            slotOwner[claimedSlot] = senderSteamId;
            Admits++;
            return SteamAdmission.Accepted;
        }

        public int SlotOf(string steamId)
        {
            int slot;
            return admitted.TryGetValue(steamId, out slot) ? slot : -1;
        }

        // 只读查询：这个 sender 是不是"当前 lobby 的预期 peer"（计划 16.2 第 6 条）。
        // 真正的准入（占 slot）仍然只走 `AdmitPeer`；这里回答的是"要不要跟它开 P2P 会话"。
        public bool ExpectedPeer(string senderSteamId, bool senderIsHost)
        {
            return IsDecimalId(senderSteamId) && ExpectedLobbyMember(senderSteamId, senderIsHost);
        }

        internal bool ExpectedLobbyMember(string senderSteamId, bool senderIsHost)
        {
            if (Phase != SteamLobbyPhase.SessionHandshake && Phase != SteamLobbyPhase.BaselineSync
                && Phase != SteamLobbyPhase.Playing && Phase != SteamLobbyPhase.Suspended
                && Phase != SteamLobbyPhase.OpeningTransport && Phase != SteamLobbyPhase.Reconnecting) return false;
            if (role == "host")
            {
                if (senderIsHost) return false;   // 主机不再接受另一个"主机"
                return lobbyMembers.Contains(senderSteamId)
                    && (admitted.ContainsKey(senderSteamId) || admitted.Count < MaxClients);
            }
            // 客户端只认 host：lobby 里的另一个客户端不能靠 P2P 会话冒充权威。
            return senderIsHost && hostSteamId.Length > 0 && senderSteamId == hostSteamId;
        }

        private readonly HashSet<string> lobbyMembers = new HashSet<string>();
        private readonly List<string> retiredLobbyMembers = new List<string>(MaxClients);
        internal int LobbyMembersVersion { get; private set; }

        public void SetLobbyMembers(IEnumerable<string> members)
        {
            if (role == "host" && members != null && lobbyMembers.SetEquals(members)) return;
            lobbyMembers.Clear();
            LobbyMembersVersion++;
            if (members != null)
                foreach (string member in members)
                    if (IsDecimalId(member) && lobbyMembers.Count < Capacity) lobbyMembers.Add(member);
            foreach (string id in admitted.Keys)
                if (!lobbyMembers.Contains(id)) retiredLobbyMembers.Add(id);
            foreach (string id in retiredLobbyMembers) ForgetPeer(id);
            retiredLobbyMembers.Clear();
        }

        public void ForgetPeer(string id)
        {
            int slot;
            if (admitted.TryGetValue(id, out slot)) slotOwner.Remove(slot);
            admitted.Remove(id);
            if (lobbyMembers.Remove(id)) LobbyMembersVersion++;
        }

        public int AdmittedCount { get { return admitted.Count; } }

        public IList<string> RejectLog { get { return rejectLog; } }

        // ---- 包尺寸（计划 16.3：起 1200B，超限明确报错，不截断） --------

        public bool NoteIncomingPacket(string senderSteamId, int length, out string error)
        {
            error = "";
            if (length > MaxDatagramBytes)
            {
                OversizePackets++;
                error = "oversize-datagram";
                return false;
            }
            if (!admitted.ContainsKey(senderSteamId))
            {
                Rejects++;
                PushReject("packet-unadmitted:" + senderSteamId);
                error = "unadmitted-sender";
                return false;
            }
            return true;
        }

        // ---- 邀请（计划 16.2 第 4 条） --------------------------------

        public SteamJoinDecision HandleJoinRequested(string lobbyId, bool runtimeReady)
        {
            // 热邀请：已经在另一局里时**不许**覆盖现有进度，要求明确离局。
            if (Phase != SteamLobbyPhase.Idle && Phase != SteamLobbyPhase.Unavailable)
            {
                InviteRefusedInSession++;
                lastReason = "invite-requires-explicit-leave";
                return SteamJoinDecision.RequiresExplicitLeave;
            }
            if (!Available)
            {
                lastReason = "invite-steam-unavailable";
                return SteamJoinDecision.RefusedUnavailable;
            }
            // 冷启动：连接参数先排队，等游戏/Steam 就绪（runtimeReady）再处理。
            if (!pendingInvites.Contains(lobbyId))
            {
                if (pendingInvites.Count >= MaxPendingInvites) pendingInvites.RemoveAt(0);
                pendingInvites.Add(lobbyId);
            }
            InviteQueued++;
            lastReason = runtimeReady ? "invite-queued-real" : "invite-queued-cold";
            return SteamJoinDecision.QueuedPendingInvite;
        }

        public bool TryConsumePendingInvite(bool runtimeReady, out string lobbyId)
        {
            lobbyId = "";
            if (!runtimeReady || Phase != SteamLobbyPhase.Idle || pendingInvites.Count == 0) return false;
            lobbyId = pendingInvites[0];
            pendingInvites.RemoveAt(0);
            lastReason = "pending-invite-consumed";
            return true;
        }

        // ---- 掉线与重连（计划 16.3） -----------------------------------

        public void NoteSessionFailure(string reason)
        {
            if (Phase == SteamLobbyPhase.Idle || Phase == SteamLobbyPhase.Unavailable
                || Phase == SteamLobbyPhase.Leaving) return;
            Suspends++;
            Phase = SteamLobbyPhase.Suspended;
            lastReason = "suspended:" + reason;
        }

        public bool BeginReconnect(double now, out double delaySeconds)
        {
            delaySeconds = 0;
            if (Phase != SteamLobbyPhase.Suspended && Phase != SteamLobbyPhase.Reconnecting) return false;
            if (reconnectAttempts >= MaxReconnectAttempts)
            {
                ReconnectGivesUp++;
                Phase = SteamLobbyPhase.Leaving;
                lastReason = "reconnect-gave-up";
                return false;
            }
            double delay = ReconnectBaseSeconds * Math.Pow(2, reconnectAttempts);
            if (delay > ReconnectCapSeconds) delay = ReconnectCapSeconds;
            reconnectAttempts++;
            Reconnects++;
            nextReconnectAt = now + delay;
            Phase = SteamLobbyPhase.Reconnecting;
            delaySeconds = delay;
            lastReason = "reconnecting:" + reconnectAttempts;
            return true;
        }

        public bool ReconnectDue(double now)
        {
            return Phase == SteamLobbyPhase.Reconnecting && now >= nextReconnectAt;
        }

        // 重连成功后要重新走 baseline；这里只负责把阶段摆回去。
        public void NoteReconnectEstablished()
        {
            if (Phase != SteamLobbyPhase.Reconnecting) return;
            Phase = SteamLobbyPhase.BaselineSync;
            lastReason = "reconnected-baseline";
        }

        // ---- 离开与取消（幂等） ----------------------------------------

        public void Leave(string reason)
        {
            Cancels++;
            pendingInvites.Clear();
            admitted.Clear();
            lobbyMembers.Clear();
            slotOwner.Clear();
            reconnectAttempts = 0;
            Phase = SteamLobbyPhase.Idle;
            currentLobbyId = "";
            hostSteamId = "";
            HostSteamIdValue = 0UL;
            lobbyOwnerSteamId = "";
            lastReason = "leave:" + reason;
            operationGeneration++;   // 让所有在途回调作废
        }

        // ---- Lobby owner 只是发现/管理，不改玩法权威（计划 16.2 第 7 条）---

        public bool NoteLobbyOwnerChanged(string newOwnerSteamId)
        {
            OwnerChanges++;
            string previousAuthority = hostSteamId;
            lobbyOwnerSteamId = newOwnerSteamId;
            lastReason = "owner-changed";
            // 权威不变：只有受验证的恢复流程能换 host，owner 变化不授予权威。
            return hostSteamId == previousAuthority;
        }

        public string LobbyOwnerSteamId { get { return lobbyOwnerSteamId; } }

        // ---- 昵称按不可信输入处理（计划 16.3 末条） --------------------

        public static string SanitizeDisplayName(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            StringBuilder sb = new StringBuilder(raw.Length);
            foreach (char c in raw)
            {
                if (char.IsControl(c)) continue;
                if (c == '[' || c == ']' || c == '{' || c == '}' || c == '\\' || c == '<' || c == '>') continue;
                sb.Append(c);
                if (sb.Length >= 32)
                {
                    if (char.IsHighSurrogate(c)) sb.Length--;
                    break;
                }
            }
            string trimmed = sb.ToString().Trim();
            while (trimmed.IndexOf("  ", StringComparison.Ordinal) >= 0)
                trimmed = trimmed.Replace("  ", " ");
            return trimmed;
        }

        private static bool IsDecimalId(string value)
        {
            if (string.IsNullOrEmpty(value) || value.Length > 20) return false;
            for (int i = 0; i < value.Length; i++)
            {
                if (value[i] < '0' || value[i] > '9') return false;
            }
            return true;
        }
    }

    // 粘贴进地址框/房间号框的内容清洗：主机地址与 Steam 房间号都不含换行和控制字符，
    // 从聊天窗口/网页复制过来的内容经常带着这些，直接插进 dfTextbox 会把单行输入框顶乱。
    public static class ClipboardText
    {
        public const int MaxPasteLength = 96;

        public static string Clean(string raw)
        {
            return Clean(raw, MaxPasteLength);
        }

        internal static string Clean(string raw, int maxLength)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            char[] buffer = new char[raw.Length];
            int count = 0;
            for (int i = 0; i < raw.Length && count < maxLength; i++)
            {
                char c = raw[i];
                if (c < 0x20 || c == 0x7F) continue;
                if (count == maxLength - 1 && char.IsSurrogatePair(raw, i)) break;
                buffer[count++] = c;
            }
            return new string(buffer, 0, count).Trim();
        }
    }
}
