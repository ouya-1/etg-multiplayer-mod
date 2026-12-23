// EtgMultiplayerTransportPolicy.cs
//
// 计划 §9.2/§9.3：opcode ->（业务通道 / 投递语义 / SDK lane）的**统一策略表**。
//
// 这个文件不引用 Unity、也不引用 Steam：它要能被纯托管夹具和离线门
// （`tests/test_opcode_reachability.ps1`）直接按文本读，不受游戏程序集与 Steam runtime 影响。
//
// 两个档位（计划 §9.1 要求分两次落地，**不是**重复劳动）：
//   * 历史兼容档（`LiveChannelFor`）：保留迁移前的通道分类（State/Bulk/Control 三个集合 + 其余
//     Event）供诊断对照；旧 `ReliabilityFor` 全局档只供兼容 helper / 探针构造请求，不控制生产发送。
//   * 正式档（`Table` + `TryGet`，P3 已生效）：§9.3 那张表的逐 opcode 分类。每一行都能追溯到 §9.3：
//     `Audited` = §9.3 明确列出；`Planned` = §9.3 标为「候选」，必须在 P3 的逐 opcode 审计
//     （是否完整快照 / 是否含一次性事件 / 谁拥有重试 / 丢失后靠什么修复 / 依赖哪种应用确认）后定版。
//     没有落进表里的 opcode 就是「尚未审计」：正式档**不允许**拿它兜底 —— §9.3 的保守规则要求未知/非法
//     opcode 在发送边界显式拒绝并计数，所以 `TryGet` 只回答「在不在表里」，不提供默认行。
//
// 别把两档的通道差异当 bug：`LiveChannelFor` 与 `TryGet` 的差异清单就是 P3 的审计输入，
// `tests/test_opcode_reachability.ps1` 会逐条打印（`POLICY_DELTA ...`）并钉住兼容档的三个集合。

namespace EtgMultiplayer
{
    // SDK lane（计划 §9.2）：lane 是**传输层资源**，与业务 channel 分开编号 —— 业务通道变了不该连带
    // 改 SDK 侧资源，反之亦然。State 占 lane 0 是因为非零 lane 有少量 wire 额外开销；
    // Control/Event/Bulk 依次 1/2/3。
    internal enum TransportLane
    {
        State = 0,
        Control = 1,
        Event = 2,
        Bulk = 3,
    }

    // 策略行的来源（计划 §9.3）。`Planned` 行在 P3 审计定版前**不得**当成已审计结论使用。
    internal enum TransportPolicySource
    {
        Audited = 0,
        Planned = 1,
    }

    // 一条 opcode 策略：业务通道 + 投递语义 + SDK lane。
    // `Channel`/`Delivery` 是当前生产发送边界使用的正式策略；`LiveChannelFor` 仅保留历史分类对照。
    internal struct TransportOpcodePolicy
    {
        public byte Opcode;
        public ChannelId Channel;
        public DeliveryKind Delivery;
        public TransportLane Lane;
        public TransportPolicySource Source;
        public string Name;
    }

    internal static class EtgMultiplayerTransportPolicy
    {
        // 计划 §9.2：四条 lane，首版**同 priority**、权重 {4,8,4,1}。
        // 权重是初始建议、不是已测最优值；同 priority 是为了不让 strict priority 把 Bulk 永久饿死。
        // Control 权重更大并不够，还需同时限制其他类别的入队量（P3 的背压工作）。
        internal const int LaneCount = 4;
        internal static readonly ushort[] LaneWeights = new ushort[] { 4, 8, 4, 1 };

        internal static bool IsRealtimeState(byte opcode)
        {
            return opcode == 0x01 || opcode == 0x10 || opcode == 0x30 || opcode == 0x77;
        }

        internal static bool ContainsRealtimeState(byte[] packet, int offset, int length)
        {
            if (packet == null || offset < 0 || length < 8 || offset > packet.Length - length) return false;
            if (!HasRealtimePacketMagic(packet, offset)) return false;
            int end = offset + length;
            if (packet[offset + 4] == 0x0F)
            {
                if (length < 44) return false;
                int innerLength = packet[offset + 32] | (packet[offset + 33] << 8);
                if (innerLength < 8 || innerLength > 1164 || innerLength != length - 36
                    || packet[offset + 34] != 0 || packet[offset + 35] != 0) return false;
                offset += 36;
                if (!HasRealtimePacketMagic(packet, offset)) return false;
            }
            byte opcode = packet[offset + 4];
            if (IsRealtimeState(opcode)) return true;
            if (opcode != 0x2C || end - offset > 1164 || packet[offset + 5] != 1
                || packet[offset + 7] != 0) return false;
            int count = packet[offset + 6];
            if (count < 2 || count > 64) return false;
            int position = offset + 8;
            bool realtime = false;
            for (int index = 0; index < count; index++)
            {
                if (end - position < 2) return false;
                int size = packet[position] | (packet[position + 1] << 8);
                position += 2;
                if (size < 8 || size > 1154 || size > end - position
                    || !HasRealtimePacketMagic(packet, position)) return false;
                byte innerOpcode = packet[position + 4];
                if (innerOpcode == 0x01 || innerOpcode == 0x0F || innerOpcode == 0x2C
                    || innerOpcode == 0xF5 || innerOpcode == 0x22 || innerOpcode == 0x45
                    || innerOpcode == 0x60 || innerOpcode == 0x9E || innerOpcode == 0xCF || innerOpcode == 0xEB) return false;
                TransportOpcodePolicy innerPolicy;
                if (!TryGet(innerOpcode, out innerPolicy) || innerPolicy.Channel != ChannelId.State
                    || innerPolicy.Delivery != DeliveryKind.UnreliableNoDelay) return false;
                if ((innerOpcode == 0x30 || innerOpcode == 0x77) && (packet[position + 6] & 0x80) != 0) return false;
                realtime |= IsRealtimeState(innerOpcode);
                position += size;
            }
            return position == end && realtime;
        }

        private static bool HasRealtimePacketMagic(byte[] packet, int offset)
        {
            return packet[offset] == 0x45 && packet[offset + 1] == 0x54
                && packet[offset + 2] == 0x47 && packet[offset + 3] == 0x4D;
        }

        // 业务通道 -> SDK lane。P2/P3 的 Sockets adapter 在建 listen/connect 时按这张表申请 lanes。
        internal static TransportLane LaneOf(ChannelId channel)
        {
            switch (channel)
            {
                case ChannelId.State: return TransportLane.State;
                case ChannelId.Control: return TransportLane.Control;
                case ChannelId.Event: return TransportLane.Event;
                case ChannelId.Bulk: return TransportLane.Bulk;
            }
            // adapter 之外的调用方不该走到这里（通道只有四个值）；给可解释的默认而不是崩溃。
            return TransportLane.Event;
        }

        // 兼容档：迁移前的通道分类，逐字照搬 `EtgMultiplayerMod.ChannelIdOf` 的三个集合 + 其余 Event。
        // **不要**在这里顺手「修正」分类：§9.1 要求正式策略与 4 lane/背压一起在 P3 落地，单独提前改通道
        // 会让回归无法定位（通道同时决定 SDK lane 与旧 P2P 的 channel 索引，两种后端都受影响）。
        // `innerType` 是 `InnerTypeOf` 解出**内层** opcode 后的值（世界信封已经拆开）；0 表示解析不出类型，
        // 沿用迁移前的 Event 兜底。
        internal static ChannelId LiveChannelFor(byte innerType)
        {
            // State：高频、可丢、按最新覆盖。
            if (innerType == 0x01       // MsgPlayerState
                || innerType == 0x10    // MsgEnemySnap
                || innerType == 0x30    // MsgProjectileSnapshot
                || innerType == 0x35    // MsgVitalsSnapshot
                || innerType == 0x79)   // MsgPlayerMesh
                return ChannelId.State;

            // Bulk：地板/检查点这类有序大块传输。
            if (innerType == 0x0E       // MsgCheckpoint
                || innerType == 0x4D    // MsgGoopBaselineBegin
                || innerType == 0x4E    // MsgGoopChunk
                || innerType == 0x4F)   // MsgGoopBaselineEnd
                return ChannelId.Bulk;

            // Control：准入、会话/楼层、Lobby 与心跳。
            if (innerType == 0x02       // MsgHeartbeat
                || innerType == 0x03    // MsgSlotAssign
                || innerType == 0x04    // MsgSessionStart
                || innerType == 0x05    // MsgFloorSync
                || innerType == 0x06    // MsgIdentity
                || innerType == 0x07    // MsgRoster
                || innerType == 0x08    // MsgReject
                || innerType == 0x09    // MsgHello
                || innerType == 0xA5    // MsgLobbyReady
                || innerType == 0xA6    // MsgLobbyState
                || innerType == 0xA7    // MsgLobbyAck
                || innerType == 0xA8    // MsgLobbyName
                || innerType == 0xA9    // MsgLobbyFoyerReady
                || innerType == 0xAA    // MsgLobbyGameplayBegin
                || innerType == 0xAB)   // MsgLobbyKick
                return ChannelId.Control;

            return ChannelId.Event;
        }

        // 正式档查询（P3 的发送边界用它做「解析一次 inner opcode -> 查一次 policy」）。
        // 返回 false = 这个 opcode **还没进策略表**：调用方必须显式拒绝/计数，不能拿某个默认通道兜底。
        internal static bool TryGet(byte opcode, out TransportOpcodePolicy policy)
        {
            int slot = RowByOpcode[opcode];
            if (slot != 0)
            {
                policy = Table[slot - 1];
                return true;
            }
            policy = default(TransportOpcodePolicy);
            return false;
        }

        // P3 §8.4：这条 opcode 在**接收侧**能不能被静默丢弃。
        //
        // 判据只看表里的投递语义，不另造一张"可丢清单"：投递语义是 `UnreliableNoDelay` 的消息
        // （State 快照 + 心跳这类周期件）按 §9.3 的审计要求都带有"下一份覆盖 / 周期重发"的修复路径，
        // 丢一条不会留下不可恢复的事务；`Reliable`/`ReliableNoNagle` 全部由应用层重试或事务确认兜底。
        //
        // 传输层事实（V04 核对，2026-09-29，修正了这里原来的说法"SDK 不会替我们补发"）：
        // ① SteamSockets 适配器把 `ReliableNoNagle` 映射成 flags=9（`Reliable|NoNagle`，见本文件的
        //    `SteamSocketsSendFlags`）⇒ **线上**丢包由 SDK 重传，可靠语义成立；
        // ② 真正会丢的是另外两条路：UDP 适配器（那一层没有可靠性，`TrySend` 仍照签 `Sent`）与断线重连窗口；
        // ③ 一旦消息已被适配器收下并 `Release` 给应用层，应用层再丢（deferred FIFO 溢出、广播闸跳过某个
        //    peer、背压暂停）就是**真的丢了、没人补发** —— 这正是本判定存在的理由。
        //
        // 用途：接收侧 deferred FIFO 溢出、广播闸跳过某个 peer、被背压暂停时，调用方必须用这个判定
        // 决定"能不能静默丢"，并把不可丢的丢弃计数/升级（§8.4 硬要求：不得静默丢不可恢复事务）。
        // 实现口径：未入表的 opcode 一律按**不可丢**处理（`TryGet` 失败 ⇒ false）。
        internal static bool IsLossTolerant(byte opcode)
        {
            TransportOpcodePolicy row;
            if (!TryGet(opcode, out row)) return false;
            return row.Delivery == DeliveryKind.UnreliableNoDelay;
        }

        private static TransportOpcodePolicy Row(byte opcode, ChannelId channel, DeliveryKind delivery,
            TransportPolicySource source, string name)
        {
            TransportOpcodePolicy row = default(TransportOpcodePolicy);
            row.Opcode = opcode;
            row.Channel = channel;
            row.Delivery = delivery;
            row.Lane = LaneOf(channel);
            row.Source = source;
            row.Name = name;
            return row;
        }

        // §9.3 的最低明确集：按登记顺序保留，查询不依赖 opcode 升序。
        // 每行的消息名写在行尾注释里，和 `src/` 里的 `const byte Msg*` 一一对应；
        // 值写的是**字面量**，因为那些常量分散在各个类里且是 `private const`，跨类取不到 —— 这点由
        // `tests/test_opcode_reachability.ps1` 的 POLICY 段守着：行里的值必须真的是已声明的 opcode，
        // 不许出现幽灵值、不许重复、不许给信封 `MsgWorldEnvelope` 建行。
        private static readonly TransportOpcodePolicy[] Table = new TransportOpcodePolicy[]
        {
            Row(0x6C, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "CrestOffering"),
            Row(0xF5, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "PastSceneWire.Message"),
            Row(0xFA, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgPastSceneControl"),
            Row(0xF0, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "GunSoulReset"),
            Row(0xF1, ChannelId.Control, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "GunSoulResetAck"),
            Row(0xF2, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "GunSoulBonfire"),
            // State / UnreliableNoDelay（§9.3 第 6、7 行）。
            Row(0x01, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgPlayerState"),   // MsgPlayerState
            Row(0x0A, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgPlayerPoseBatch"),
            // Control / UnreliableNoDelay（§9.3 第 5 行）：下次新心跳覆盖旧的。
            Row(0x02, ChannelId.Control, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgHeartbeat"), // MsgHeartbeat
            // Control / ReliableNoNagle：准入、参与者确认、会话/楼层屏障（§9.3 第 1~4 行）。
            Row(0x03, ChannelId.Control, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgSlotAssign"),   // MsgSlotAssign
            Row(0x06, ChannelId.Control, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgIdentity"),   // MsgIdentity
            Row(0x07, ChannelId.Control, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgRoster"),   // MsgRoster
            Row(0x08, ChannelId.Control, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgReject"),   // MsgReject
            Row(0x09, ChannelId.Control, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgHello"),   // MsgHello
            Row(0x0B, ChannelId.Control, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgFloorDescriptor"),   // MsgFloorDescriptor
            Row(0x0C, ChannelId.Control, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgFloorReady"),   // MsgFloorReady
            Row(0x0D, ChannelId.Control, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgRecoveryHandshake"),   // MsgRecoveryHandshake
            // Bulk / Reliable：有序大块事务（§9.3 第 11、13 行）。
            Row(0x0E, ChannelId.Bulk, DeliveryKind.Reliable, TransportPolicySource.Audited, "MsgCheckpoint"),             // MsgCheckpoint
            Row(0x10, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgEnemySnap"),   // MsgEnemySnap
            // Event / ReliableNoNagle：对象生命周期与事务（§9.3 第 9 行）。
            Row(0x11, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgEnemyRemove"),     // MsgEnemyRemove
            // P3 审计定版（§9.3 覆盖面补齐，2026-09-28）：下面这段覆盖了 61 个「迁移前靠 `LiveChannelFor`
            // 的 Event 兜底」的 opcode —— 审计后 20 个改到 State（有周期/变化重发，丢包由下一份覆盖）、
            // 17 个改到 Control（请求/裁决/权威发布，可靠且优先于快照与批量）、24 个维持 Event。每条的
            // 五问答案（是否完整快照 / 是否含一次性事件 / 谁拥有重试 / 丢失后靠什么修复 / 依赖哪种应用确认）
            // 在 `docs/SteamNetworkingSockets迁移策略审计_2026-09-28.md`；与兜底的差异逐条钉在
            // `tests/test_opcode_reachability.ps1` 的 `$expectedDeltas`（漏登记/多登记都判失败）。
            // 表覆盖全部声明值之后，发送边界不再有「不认识这个包」的兜底路径（`sendUnknownOpcodes` 必须恒 0）。
            Row(0x12, ChannelId.Control, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgRoomSeal"),   // MsgRoomSeal
            Row(0x13, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgEnemySpawn"),     // MsgEnemySpawn
            // Control / ReliableNoNagle：请求类（§9.3 末行）。P3 审计定版：`*Request` 不可丢、要重试到被答复，
            // `MsgEnemyTerminalDefinition` 是对该请求的答复，所以两者都放 Control。
            Row(0x14, ChannelId.Control, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgEnemyRequest"),   // MsgEnemyRequest
            Row(0x15, ChannelId.Control, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgEnemyTerminalDefinition"),   // MsgEnemyTerminalDefinition
            Row(0x16, ChannelId.Control, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgTemplateCatalogRequest"),   // MsgTemplateCatalogRequest
            Row(0x17, ChannelId.Bulk, DeliveryKind.Reliable, TransportPolicySource.Audited, "MsgTemplateCatalog"),             // MsgTemplateCatalog
            Row(0x18, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgWeaponDescriptor"),     // MsgWeaponDescriptor
            Row(0x19, ChannelId.Control, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgWeaponDescriptorRequest"),   // MsgWeaponDescriptorRequest
            Row(0x1A, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgEnemyDeath"),     // MsgEnemyDeath
            // #205：死亡一次性碎片簇事实（同 0x1A 的死亡事务；无周期重发可修 State 丢包，按 Event/ReliableNoNagle）。
            Row(0x1B, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgEnemyShardBurst"),   // EtgMultiplayerEnemyShardFx.cs
            Row(0x1D, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgEnemyChildAnimation"),   // EnemyChildAnimationWire.Message
            // Event / ReliableNoNagle：玩法事务（§9.3 第 8 行）。
            Row(0x20, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgEnemyHit"),     // MsgEnemyHit
            // Event / ReliableNoNagle：业务 ACK（§9.3 第 10 行）。
            Row(0x21, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgEnemyHitAck"),     // MsgEnemyHitAck
            Row(0x22, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgRunStats"),   // MsgRunStats
            Row(0x23, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgInstantSlow"),
            Row(0x30, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgProjectileSnapshot"),   // MsgProjectileSnapshot
            Row(0x31, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgProjectileRemove"),     // MsgProjectileRemove
            Row(0x32, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgProjectileContact"),     // MsgProjectileContact
            Row(0x33, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgProjectileContactAck"),     // MsgProjectileContactAck
            Row(0x34, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgVitalsReport"),   // MsgVitalsReport
            Row(0x35, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgVitalsSnapshot"),   // MsgVitalsSnapshot
            Row(0x38, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgRatTheftVisual"), // MsgRatTheftVisual (#2246)
            Row(0x39, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgEnemyHitBatch"),
            Row(0x3A, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgEnemyHitBatchAck"),
            Row(0x40, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgCoinSpawn"),     // MsgCoinSpawn
            Row(0x41, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgCoinClaim"),     // MsgCoinClaim
            Row(0x42, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgCoinGrant"),     // MsgCoinGrant
            Row(0x43, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgCoinRemove"),     // MsgCoinRemove
            Row(0x44, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgCoinGrantAck"),     // MsgCoinGrantAck
            Row(0x45, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgCoinLedger"),   // MsgCoinLedger
            Row(0x46, ChannelId.Control, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgCoinAnnounce"),   // MsgCoinAnnounce
            Row(0x47, ChannelId.Control, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgCoinAdopt"),   // MsgCoinAdopt
            Row(0x48, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgGoopOps"),     // MsgGoopOps
            Row(0x49, ChannelId.Control, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgGoopRequest"),   // MsgGoopRequest
            Row(0x4A, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgCoinResult"),     // MsgCoinResult
            Row(0x4B, ChannelId.Bulk, DeliveryKind.Reliable, TransportPolicySource.Audited, "MsgCoinBaseline"),             // MsgCoinBaseline
            Row(0x4C, ChannelId.Bulk, DeliveryKind.Reliable, TransportPolicySource.Audited, "MsgGoopDefinitions"),             // MsgGoopDefinitions
            Row(0x4D, ChannelId.Bulk, DeliveryKind.Reliable, TransportPolicySource.Audited, "MsgGoopBaselineBegin"),             // MsgGoopBaselineBegin
            Row(0x4E, ChannelId.Bulk, DeliveryKind.Reliable, TransportPolicySource.Audited, "MsgGoopChunk"),             // MsgGoopChunk
            Row(0x4F, ChannelId.Bulk, DeliveryKind.Reliable, TransportPolicySource.Audited, "MsgGoopBaselineEnd"),             // MsgGoopBaselineEnd
            Row(0x50, ChannelId.Control, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgPickupDrop"),   // MsgPickupDrop
            Row(0x51, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgPickupSpawn"),     // MsgPickupSpawn
            Row(0x52, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgPickupClaim"),     // MsgPickupClaim
            Row(0x53, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgPickupRemove"),     // MsgPickupRemove
            Row(0x54, ChannelId.Control, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgSettlement"),   // MsgSettlement
            Row(0x55, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgPickupAck"),     // MsgPickupAck
            Row(0x56, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgPickupDropAck"),     // MsgPickupDropAck
            Row(0x57, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgPickupReject"),     // MsgPickupReject
            Row(0x58, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgPickupShare"),     // MsgPickupShare
            Row(0x59, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgPickupShareResult"),     // MsgPickupShareResult
            Row(0x5A, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgPickupRetract"),     // MsgPickupRetract
            Row(0x5B, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgActiveItemUse"),     // MsgActiveItemUse
            Row(0x5C, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgCloverReport"),
            Row(0x5D, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgSellPickup"),
            Row(0x5E, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgActiveItemUsed"),     // MsgActiveItemUsed
            Row(0x5F, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgDamageCredit"),     // MsgDamageCredit
            Row(0x60, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgCoopLife"),   // MsgCoopLife
            Row(0x61, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgRescuePulse"),     // MsgRescuePulse
            Row(0x62, ChannelId.Control, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgSettlementAck"),   // MsgSettlementAck
            Row(0x63, ChannelId.Control, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgFinalStatsReady"),   // MsgFinalStatsReady
            Row(0x64, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgSellControl"),
            Row(0x70, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgBossState"),   // MsgBossState
            Row(0xD6, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "BossDialogueWire"),   // BossDialogueWire
            Row(0x71, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgRocketState"),   // MsgRocketState
            Row(0x72, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgRocketEnd"),     // MsgRocketEnd
            Row(0x73, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgRocketAck"),     // MsgRocketAck
            Row(0x74, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgRoomState"),   // MsgRoomState
            Row(0xF8, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "DrillRoomWire"),
            Row(0x75, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgBossAssembly"),     // MsgBossAssembly
            Row(0x76, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgBossAssemblyAck"),     // MsgBossAssemblyAck
            Row(0xF6, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "DoorLordSceneWire"),     // DoorLordSceneWire
            Row(0x77, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgPlayerShots"),     // MsgPlayerShots
            Row(0x78, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgPlayerShotEnds"),     // MsgPlayerShotEnds
            Row(0x79, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgPlayerMesh"),   // MsgPlayerMesh
            Row(0x7A, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgPlayerMeshEnds"),     // MsgPlayerMeshEnds
            Row(0x7B, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgPlayerViewport"),   // MsgPlayerViewport
            Row(0x7C, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgTableFlip"),     // MsgTableFlip
            Row(0x7D, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgEnvironmentState"),   // MsgEnvironmentState
            // Control / ReliableNoNagle：退出前提交（§9.3 第 4 行）。
            Row(0x7E, ChannelId.Control, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgLeaveSession"),   // MsgLeaveSession
            Row(0x80, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgBlankUsed"),     // MsgBlankUsed
            Row(0x81, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgSpectrePhase"),   // MsgSpectrePhase
            Row(0x82, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgPlayerName"),   // MsgPlayerName
            Row(0x83, ChannelId.Control, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgRestartFoyer"),   // MsgRestartFoyer
            Row(0x84, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgBlankAck"),     // MsgBlankAck
            Row(0x85, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgEnvironmentAck"),     // MsgEnvironmentAck
            // Control / ReliableNoNagle：安装确认，不是运输 ACK（§9.3 第 12 行）。
            Row(0x86, ChannelId.Control, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgGoopBaselineApplied"),   // MsgGoopBaselineApplied
            // 可替换的楼层位置；每端停稳补发由尸体同步计数，不把逐帧死亡演出塞入可靠队列。
            Row(0x87, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgCorpseState"),   // MsgCorpseState
            Row(0x88, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgCorpseRemove"),     // MsgCorpseRemove
            Row(0x89, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgCorpseKick"),     // MsgCorpseKick
            Row(0x8A, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgCorpseBlastFx"),     // MsgCorpseBlastFx
            Row(0x8B, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgEnemyStatus"),   // MsgEnemyStatus
            Row(0x8C, ChannelId.Control, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgMineCartRequest"),   // MsgMineCartRequest
            Row(0x8D, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgMineCartState"),   // MsgMineCartState
            Row(0x8E, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgMagnificenceState"),   // MsgMagnificenceState
            Row(0x8F, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgMagnificencePickup"),     // MsgMagnificencePickup
            Row(0x90, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgAssign"),     // MsgAssign (Jammed)
            Row(0x91, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgState"),   // MsgState (Jammed)
            Row(0x92, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgPulse"),     // MsgPulse (LordOfTheJammed)
            Row(0x93, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgState"),   // MsgState (LordOfTheJammed)
            Row(0x94, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgPlayerStats"),     // MsgPlayerStats
            Row(0x95, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgPlayerStatsSnapshot"),   // MsgPlayerStatsSnapshot
            Row(0x96, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgUse"),     // MsgUse (ShrineRules)
            Row(0x97, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgState"),     // MsgState (ShrineRules)
            Row(0x98, ChannelId.Control, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgStorage"),   // MsgStorage
            Row(0x99, ChannelId.Control, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgDeposit"),   // MsgDeposit
            Row(0x9A, ChannelId.Control, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgWithdraw"),   // MsgWithdraw
            Row(0x9B, ChannelId.Control, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgChestCarry"),   // MsgChestCarry
            Row(0x9C, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgChestCarryAck"),     // MsgChestCarryAck
            Row(0x9D, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgChestCarryRemove"),     // MsgChestCarryRemove
            Row(0x9E, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgState"),   // MsgState (Companions)
            Row(0x9F, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgEnds"),     // MsgEnds (Companions)
            Row(0xA0, ChannelId.Control, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgDoorLockRequest"),   // MsgDoorLockRequest
            Row(0xA1, ChannelId.Control, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgDoorLockState"),   // MsgDoorLockState
            Row(0xFF, ChannelId.Control, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgBlankBossCap"),
            Row(0xA2, ChannelId.Control, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgMapTeleportRequest"),   // MsgMapTeleportRequest
            Row(0xA3, ChannelId.Control, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgMapTeleportVerdict"),   // MsgMapTeleportVerdict
            Row(0xA4, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgDeathAck"),     // MsgDeathAck
            Row(0xA5, ChannelId.Control, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgLobbyReady"),   // MsgLobbyReady
            Row(0xA6, ChannelId.Control, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgLobbyState"),   // MsgLobbyState
            Row(0xA7, ChannelId.Control, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgLobbyAck"),   // MsgLobbyAck
            Row(0xA8, ChannelId.Control, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgLobbyName"),   // MsgLobbyName
            Row(0xA9, ChannelId.Control, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgLobbyFoyerReady"),   // MsgLobbyFoyerReady
            Row(0xAA, ChannelId.Control, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgLobbyGameplayBegin"),   // MsgLobbyGameplayBegin
            Row(0xAB, ChannelId.Control, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgLobbyKick"),   // MsgLobbyKick
            Row(0xC5, ChannelId.Control, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgFoyerShortcutSync"),   // #2166 foyer shortcut/Boss Rush elevator sync
            Row(0xAC, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgBossParts"),   // MsgBossParts
            Row(0xAD, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgBossChildren"),   // MsgBossChildren
            Row(0xAE, ChannelId.Control, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgGenAuthority"),   // MsgGenAuthority
            Row(0xAF, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgBossDeathView"),   // MsgBossDeathView
            Row(0xCF, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgBossMusic"),   // #332 shared boss music state
            Row(0xFB, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgCoopPastDuel"),
            Row(0xD0, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgBossActorVisual"), // #79 authored actor VFX state
            Row(0xD1, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgEnemyVfx"),        // #368 enemy named VFX play/stop events
            Row(0xD2, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgEnemyChildAnimator"), // #369 enemy child animator slots
            Row(0xD3, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgEnemyDeathDrop"), // #370 death attachment facts
            Row(0xD4, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgEnemyForm"), // #371 enemy form state
            Row(0xDE, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgStatusCrystals"),
            Row(0xEC, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgChallengeRoom"),
            Row(0xED, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgAdrenaline"),
            Row(0xEE, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgChallengeCircle"),
            Row(0xEF, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgChallengeFriendlyFire"),
            Row(0xDD, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgForgeHammer"),
            Row(0xE0, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgGripMasterBanish"),
            Row(0xDF, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgBelloReaction"),
            Row(0xD5, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgTreadnaughtPresentation"), // #318 完整原生排气/飞舱盖/pop 表现快照
            Row(0xF3, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgFuselierTraps"),
            Row(0xFC, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgLichCosmic"),
            Row(0xFD, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgReinforcementVfx"),
            Row(0xFE, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgSuperhotReport"),
            Row(0xD9, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgSuperhotState"),
            Row(0xE5, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgHuntProgress"),
            Row(0xE6, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgHuntProgressAck"),
            Row(0xE7, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgEnemyKillProgress"),
            Row(0xE8, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgEnemyKillProgressAck"),
            Row(0xE9, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgBossFlagProgress"),
            Row(0xEA, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgBossFlagProgressAck"),
            Row(0xB0, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgEnemyLaser"),   // MsgEnemyLaser
            Row(0xB1, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgDaggerReticle"),   // DaggerReticleWire.Message
            Row(0xB2, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgBeholsterCharge"),   // BeholsterChargeWire.Message
            Row(0xB3, ChannelId.Bulk, DeliveryKind.Reliable, TransportPolicySource.Audited, "MsgNpcTradeRequest"),             // MsgNpcTradeRequest bounded journal fragments
            Row(0xB4, ChannelId.Bulk, DeliveryKind.Reliable, TransportPolicySource.Audited, "MsgNpcTradeReply"),             // MsgNpcTradeReply bounded authority fragments
            Row(0xB5, ChannelId.Event, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgEnemyExplosion"),   // EnemyExplosionWire.Message: age-limited redundant visual observations
            Row(0xB6, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgStatueEye"),   // StatueEyeWire.Message: observed intro eyes, not combat attack VFX
            Row(0xB7, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgGullOutro"),   // GullOutroWire.Message: atomic observed corpse/crow frames
            Row(0xB8, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgRoomLighting"),   // RoomLightingWire.Message
            Row(0x1C, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgCoinPersonalCredit"),
            Row(0xB9, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgBashelliskDeath"),   // BashelliskDeathWire.Message
            Row(0xBA, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgMimicBeam"),   // MimicBeamWire.Message
            Row(0xBB, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgDragunIntro"),   // DragunIntroWire.Message
            Row(0xBC, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgMineFlayerTrail"),   // MineFlayerTrailWire.Message
            Row(0xBD, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgCannonbalrogSmoke"),   // CannonbalrogSmokeWire.Message
            Row(0xBE, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgDemonWallDeath"),   // DemonWallDeathWire.Message
            Row(0xBF, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "AuthoredAudioDeliveryWire.Message"),
            Row(0xC0, ChannelId.Control, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "AuthoredAudioDeliveryWire.AckMessage"),
            Row(0xC1, ChannelId.Control, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgProjectileReflectionTransport"),
            // #240：敌人血量的实例级镜像。State（高频、可丢、按最新覆盖）——丢一次由每秒的全量快照补回，
            // 逐实体 `seq` 保证乱序数据报不会把血量往回滚。少了这一行，发送边界会按
            // "unknownOpcodes" 显式拒发（`src/EtgMultiplayerMod.cs:6260-6267`），修复等于没接上。
            Row(0xC2, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgEnemyHealth"),
            // #207：SnakeGuy vfx 子物体相位。State（高频、可丢、按最新覆盖）——丢一次由 30 帧心跳补回，
            // 逐实体 seq 保证乱序数据报不会把子相位往回滚。少了这一行，发送边界会按
            // "unknownOpcodes" 显式拒发，修复等于没接上。opcode 0xC4 是 2026-10-20 统一裁定给本票的号段。
            Row(0xC4, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgEnemyChildAnim"),
            // #203：Tarnisher vfx/shadow 独立子物体相位。State（高频、可丢、按当前值重发）——丢一次由
            // 下一拍 10 Hz 快照补回，逐实体逐轨道 seq 保证乱序数据报不会把子相位往回滚。少了这一行，
            // 发送边界会按 "unknownOpcodes" 显式拒发，修复等于没接上。
            Row(0xC3, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgEnemySubParts"),
            // #193：DynamiteGuy vfx/spark 独立子物体相位。State（高频、可丢、按当前值重发）——丢一次由
            // 下一拍 10 Hz 快照补回，逐实体逐轨道 seq 保证乱序数据报不会把子相位往回滚。少了这一行，
            // 发送边界会按 "unknownOpcodes" 显式拒发，修复等于没接上。opcode 0xC6 是 2026-10-20 统一裁定给本票的号段。
            Row(0xC6, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgEnemyChildPose"),
            Row(0xC9, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgPlayerImpactAudio"),   // PlayerImpactAudioWire.Message
            Row(0xD7, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "PlayerBurnBurstWire.Message"),
            // #640/#647：玩家道具的一次性 poof。Event/ReliableNoNagle —— 与 0xD1 同例：一次性表现事件，
            // 没有周期重发能修丢包，也不是可替换状态。
            Row(0xD8, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "PlayerItemPoofWire.Message"),
            // PR17：固定世界坐标的一次性物品特效（正式消息号 0x3F，避开 0x38–0x3A 与 0xC5）。Event/ReliableNoNagle。
            Row(0x3F, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "CompatWorldPointVfxWire.Message"),
            // #642：可踢物 Interact 的那一声。Event/ReliableNoNagle —— 一次性表现事件，无法靠重发修复。
            Row(0xDA, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "KickableKickAudioWire.Message"),
            // #643：玩家围巾的持续网格。State/UnreliableNoDelay —— 与 0x79 玩家网格同例：每 0.05s
            // 按当前值重发，丢一拍由下一拍覆盖；逐槽位 seq 拒乱序。
            Row(0xDB, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "ScarfMeshWire.Message"),
            Row(0x65, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "PlayerCheeseWire.Message"),
            Row(0x66, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "PlayerCardboardWire.Message"),
            Row(0x68, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgPlayerCigaretteState"),
            Row(0x69, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgPlayerCigaretteEvent"),
            Row(0xC8, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgPlayerDownwellAfterImageState"),
            Row(0x24, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgPlayerDownwellAfterImageEvent"),
            Row(0x25, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "CompanionPetWire.Message"),
            Row(0x26, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgPlayerBattleStandardState"),
            Row(0x27, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgPlayerCosmic"),
            // 最终消息号（PR16 持续附着角色外观）：锁定 0x3E，避开 0x38–0x3A 与作废号 0xC5。
            Row(0x3E, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgCompatPersistentVisual"),
            Row(0x28, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgPlayerRageFaceState"),
            Row(0x29, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgPlayerRageFaceEvent"),
            Row(0x2A, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgPlayerJetpackState"),
            Row(0x2B, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgGunLightState"),
            Row(0x2C, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "StateFrameCoalesceWire.Message"),
            Row(0x2D, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgTalkingGunState"),
            Row(0x2E, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgBlackHoleState"),
            Row(0x2F, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgBlackHoleEnd"),
            Row(0x36, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgInstantSingleVisual"),
            Row(0x37, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "CoopSignalWire.Message"),
            Row(0x3B, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "CompatAttachedVfxWire.Message"),
            Row(0x3C, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgCompatProjectileImpactVfx"),
            Row(0x3D, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgCompatExploderVfx"),
            Row(0x67, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "ProjectileDestroyAudioWire.Message"),
            Row(0xDC, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "PlayerDustWire.Message"),
            Row(0x6A, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "NpcOxSourceWire.Message"),
            Row(0x6B, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "NpcDoctorWire.Message"),
            Row(0x6D, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "NpcTutorialWire.Message"),
            Row(0x6E, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "BigShotgunWire.Message"),
            Row(0x1E, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "ConsumablePickupVfxWire.Message"),
            Row(0x1F, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgEnemyTransmogrify"),
            Row(0xCA, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgMeduziVisual"),
            Row(0xCB, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgMeduziEvent"),
            Row(0xC7, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MeduziCorpseWire.Message"),
            Row(0xCC, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgMeduziProjectileVisual"),
            Row(0xCD, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgMeduziAnimation"),
            Row(0xF4, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "BabyDragunWire.Message"),
            Row(0x6F, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "BabyDragunWire.MsgBabyDragunPose"),
            // #77：子弹王侍从的一次性事件（权杖落地 / 掉帽子）。Event/ReliableNoNagle —— 与 0x1B 死亡碎片簇同例：
            // 这是一次性副作用（权杖 DropScepter / 帽子 LoseHat 只会发生一次），没有周期重发能修丢包，
            // 应用层另有三连重发兜底（BulletKingToadieWire.ResendCount）。少了这一行，发送边界会按
            // "unknownOpcodes" 显式拒发，修复等于没接上。opcode 0xCE 是 2026-10-24 统一裁定给 #77 的号段。
            Row(0xCE, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgBulletKingToadie"),
            Row(0xF7, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgHelicopterDeath"),
            Row(0xF9, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgMinigameAuthority"),
            Row(0xEB, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgSpiceState"),
            Row(0xE1, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgPlayerArmorDrop"),
            Row(0xE2, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgGhostShotIntent"),
            Row(0xE3, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgGhostShotState"),
            Row(0xE4, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgGhostShotEnd"),
            Row(0x7F, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgMovingHazard"),
        };

        // 0 表示未登记，其余是行号 + 1；倒序填充保留原查询的首次命中语义。
        private static readonly ushort[] RowByOpcode = IndexRows();

        private static ushort[] IndexRows()
        {
            ushort[] slots = new ushort[256];
            for (int i = Table.Length - 1; i >= 0; i--)
                slots[Table[i].Opcode] = (ushort)(i + 1);
            return slots;
        }

        // 计划 §9.2：把 lane 配置写进调用方给的定长数组（`EgmNetLaneConfigRequest` 的
        // `lanePriorities[8]`/`laneWeights[8]`）。listen/connect/accept 三条路径都走这一个函数，
        // 于是"两侧申请的 lane 数、优先级、权重是否一致"只需要维护一处 —— 两侧不一致时
        // SDK 会各按各的降级，读数是"有时丢包"而不是"配置错了"。
        // 返回值为要申请的 lane 数（`EgmtConstants.EGMT_MAX_LANES` 是 8，这里只要求 4）。
        internal static int FillLanes(int[] priorities, ushort[] weights)
        {
            if (priorities == null) throw new System.ArgumentNullException("priorities");
            if (weights == null) throw new System.ArgumentNullException("weights");
            if (priorities.Length < LaneCount)
                throw new System.ArgumentException("priorities needs room for " + LaneCount + " lanes", "priorities");
            if (weights.Length < LaneCount)
                throw new System.ArgumentException("weights needs room for " + LaneCount + " lanes", "weights");

            for (int i = 0; i < LaneCount; ++i)
            {
                // 同 priority（全 0）：§9.2 明确不让 strict priority 把 Bulk 永久饿死；
                // 带宽比例交给权重表达。
                priorities[i] = 0;
                weights[i] = LaneWeights[i];
            }
            return LaneCount;
        }
    }

    // 计划 §9.5：投递语义 -> SDK 发送标志位（`k_nSteamNetworkingSend_xxx`）。
    //
    // 这里的数值是与 vendored 头文件（`include/steam/steamnetworkingtypes.h`，Steamworks SDK v1.65）
    // **逐字对应**的：C# 侧不能 include C 头，而 bridge 把 `EgmNetSendEntry::flags` 原样交给
    // `SteamNetworkingMessage_t::m_nFlags`，所以这几个位就是线上语义本身。
    //   k_nSteamNetworkingSend_Unreliable        = 0
    //   k_nSteamNetworkingSend_NoNagle           = 1
    //   k_nSteamNetworkingSend_NoDelay           = 4
    //   k_nSteamNetworkingSend_Reliable          = 8
    // 每条投递语义都要连 Nagle 一起表态（interactive 语义 = 不攒包），这是 SDK 文档推荐的写法：
    // 只写 Reliable/Unreliable 会把"立刻发"这件事交给 Nagle 定时器决定。
    internal static class SteamSocketsSendFlags
    {
        internal const int Unreliable = 0;            // Unreliable
        internal const int UnreliableNoDelay = 5;     // Unreliable | NoDelay | NoNagle
        internal const int Reliable = 8;              // Reliable
        internal const int ReliableNoNagle = 9;       // Reliable | NoNagle

        internal static int For(DeliveryKind delivery)
        {
            switch (delivery)
            {
                case DeliveryKind.Unreliable: return Unreliable;
                case DeliveryKind.UnreliableNoDelay: return UnreliableNoDelay;
                case DeliveryKind.Reliable: return Reliable;
                case DeliveryKind.ReliableNoNagle: return ReliableNoNagle;
                default:
                    // 未知投递语义不允许静默降级：它会让"这个包到底可不可靠"变成读不出来的状态。
                    throw new System.ArgumentOutOfRangeException(
                        "delivery", delivery, "no SteamNetworkingSockets send flag is defined for this delivery kind");
            }
        }
    }
}
