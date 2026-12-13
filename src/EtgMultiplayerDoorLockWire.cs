using System;
using System.Runtime.InteropServices;

namespace EtgMultiplayer
{
    // 门锁上行 + 广播（用户裁定 2026-09-20：「带钥匙的门**任一人解锁即对全队开启**」）的**纯数据层**。
    //
    // 现状（A 级源码，台账 F.121 的 A 级证据）：
    //   * `decompiled/DungeonDoorController.cs:1264` 的交互条件 `!isLocked || interactor.carriedConsumables.KeyBullets > 0 || InfiniteKeys`，
    //     `:1327-1340` 从**交互者自己**身上扣一把钥匙（`interactor.carriedConsumables.KeyBullets--`）后 `Unlock()`；
    //   * `decompiled/InteractableLock.cs` 的 NORMAL 模式（lock-a-doora / 迷你奖励房）同一形态（`:174-250`）：
    //     判定 `KeyBullets >= 1`（`:181-183`）⇒ `IsLocked = false`（`:221`）⇒ 扣自己一把（`:226-228`）；
    //   * 本 mod 此前只接管 Boss 门（`src/EtgMultiplayerBossAssembly.cs:59` 的 `DungeonDoorController.DoUnseal`），
    //     普通门锁**没有任何同步** ⇒ 四人局里 A 用自己钥匙开门后 B/C/D 那份门实例**仍是锁着的**（各付各的钥匙）。
    //
    // 裁定后的契约（本文件只管字节与纯函数）：
    //   * 客户端按下交互 ⇒ **不本地解锁**，改为上行 `MsgDoorLockRequest`（0xA0）；
    //   * 主机校验（对象在册 + 请求者真的在门旁）后跑**原生解锁**并广播 `MsgDoorLockState`（0xA1）；
    //   * **开门者扣自己的钥匙**：只有"主机认定这次解锁由我发起"的那一端在收到状态包时扣 1 把
    //     （`KeyBullets--`，`InfiniteKeys` 不扣）；其余端只开不扣；
    //   * **反方向**：状态包里 `state = LOCKED` 时**以权威为准** —— 某端本地已开（例如它在钩子生效前
    //     自己用过钥匙、或本地走了一次数值不一致的原生路径）就把它改回锁着，并留一行诊断；
    //   * **锁撬开（busted）也是状态**：`LockpicksItem`/`PaydayDrillItem` 走 `Unlock()` 或
    //     `BreakLock()`（`decompiled/LockpicksItem.cs:110,115`），后者只把 `lockIsBusted = true`
    //     （`decompiled/DungeonDoorController.cs:1315-1318`）⇒ 也必须广播，否则撬锁的人过去了、别人还锁着。
    //
    // 线格式（inner payload；[0..3] magic、[4] type、[7] revision 是共用头）：
    //   MsgDoorLockRequest 0xA0  client -> host  floor  定长 32
    //     [5] slot u8 | [6] doorClass u8 | [8..11] txn u32 | [12..15] doorId u32
    //     [16..19] x f32 | [20..23] y f32 | [24] lockMode u8 | [25..31] reserved 0
    //   MsgDoorLockState   0xA1  host -> all     floor  定长 32
    //     [5] doorClass u8 | [6] state u8 | [8..11] doorId u32 | [12..15] txn u32 (0 = 快照)
    //     [16..19] x f32 | [20..23] y f32 | [24] unlockedBy u8 (255 = 无) | [25] lockMode u8
    //     [26] doorRevision u8 | [27] flags u8 (bit 0 = StateFlagRefund) | [28..31] reserved 0
    //
    // 身份（`doorId`）：与 `EnvironmentId` 同一套 FNV-1a 形状，但用**门类 + 锁模式 + 房间基准格 + 位置*2**
    // 混入 —— 位置在四端是同一份层生成数据（`V-2` 结论），所以门 id 四端一致；用类别而不是环境 kind 字节，
    // 是为了**不去扩展**共享的环境枚举空间（那正是本批决定不升版的部分）。
    internal static class DoorLockWire
    {
        [StructLayout(LayoutKind.Explicit)]
        private struct WireBits
        {
            [FieldOffset(0)] public uint UInt32;
            [FieldOffset(0)] public float Single;
            [FieldOffset(0)] public byte B0;
            [FieldOffset(1)] public byte B1;
            [FieldOffset(2)] public byte B2;
            [FieldOffset(3)] public byte B3;
        }
        private static void Write32(byte[] data, int offset, WireBits bits)
        {
            data[offset] = bits.B0;
            data[offset + 1] = bits.B1;
            data[offset + 2] = bits.B2;
            data[offset + 3] = bits.B3;
        }

        public const byte MsgDoorLockRequest = 0xA0;
        public const byte MsgDoorLockState = 0xA1;
        public const int RequestSize = 32;
        public const int StateSize = 32;

        // 请求：[5] slot、[6] doorClass。状态：[5] doorClass、[6] state。
        public const int SlotOffset = 5;
        public const int RequestDoorClassOffset = 6;
        public const int StateDoorClassOffset = 5;
        public const int StateOffset = 6;
        public const int RevisionOffset = 7;
        public const int TxnOffset = 8;
        public const int DoorIdOffset = 12;
        public const int XYOffset = 16;
        public const int RequestLockModeOffset = 24;
        // [25] = 请求意图（`WantKey/WantUnlocked/WantBusted`）。[26..31] 保留 0。
        public const int WantOffset = 25;
        public const int StateUnlockedByOffset = 24;
        public const int StateLockModeOffset = 25;
        public const int StateDoorRevisionOffset = 26;
        // [27] = 状态标志位（保留位扩展，默认 0 兼容旧包）；[28..31] 保留 0。
        public const int StateFlagsOffset = 27;
        public const byte StateFlagRefund = 1;

        // 门类：两条原生路径各一个值（形状校验只认这两个）。
        public const byte ClassDoorController = 0;
        public const byte ClassInteractableLock = 1;

        // 权威状态。
        public const byte StateLocked = 0;
        public const byte StateUnlocked = 1;   // 用钥匙开的（开门者已扣、其余端不扣）
        public const byte StateBusted = 2;     // 锁被撬/打坏（原生 `lockIsBusted` / `IsBusted`）
        public const byte NoUnlocker = 255;
        // 状态包里的槽位字段（[5]）只用来区分"上行请求"与"下行状态"，接收端不看它。
        public const byte StateSlotMarker = 255;

        // 槽位数（host = 0，客户端 1..3）。本层是独立静态类，读不到插件实例里的 private `MaxPeers`。
        public const int MaxSlots = 3;

        // 请求意图（[25]）：主机据此决定"扣不扣钥匙 / 是解锁还是置 busted"。
        //   WantKey      = 本端按交互键、手上有钥匙 ⇒ 主机解锁，**钥匙由发起者付**（它收到权威状态时扣）
        //   WantUnlocked = 本端已经开过（撬锁工具成功等，不走钥匙）⇒ 主机只把门打开，无人扣钥匙
        //   WantBusted   = 本端把锁撬坏了 ⇒ 主机置"锁已坏"，无人扣钥匙
        public const byte WantKey = 0;
        public const byte WantUnlocked = 1;
        public const byte WantBusted = 2;

        // `InteractableLock.InteractableLockMode`（`decompiled/InteractableLock.cs:9-15`）：
        // NORMAL（0）由客户端拦截上行 `WantKey`；RESOURCEFUL_RAT（1，鼠巢穴入口）与 RAT_REWARD（3，鼠奖励门）
        // 走原生付款 + 事后上行 `WantUnlocked`（#1493 恢复同机合作"任一人付、全队通行"语义）；
        // NPC_JAIL（2）由独立的 `EtgMultiplayerNpcJailKey`/`Recovery` 通道接管，其余值一律拒绝。
        public const byte LockModeNormal = 0;
        public const byte LockModeResourcefulRat = 1;
        public const byte LockModeRatReward = 3;

        public static bool IsSyncedLockMode(byte lockMode)
        {
            return lockMode == LockModeNormal
                || lockMode == LockModeResourcefulRat
                || lockMode == LockModeRatReward;
        }

        public static bool IsRatLockMode(byte lockMode)
        {
            return lockMode == LockModeResourcefulRat
                || lockMode == LockModeRatReward;
        }

        // `doorRevision` 的 wrap-safe 比较（与 `HandleEnvironmentState` 同一口径）。
        public static bool IsNewerRevision(byte incoming, byte current)
        {
            return unchecked((sbyte)(incoming - current)) > 0;
        }

        // 与服务端/客户端无关的纯哈希：同一扇门在四端算出同一个 id。
        public static int ComputeDoorId(byte doorClass, byte lockMode, int roomBaseX, int roomBaseY, int doubledX,
            int doubledY)
        {
            unchecked
            {
                uint hash = 2166136261u;
                hash = (hash ^ 0xD1u) * 16777619u;
                hash = (hash ^ doorClass) * 16777619u;
                hash = (hash ^ lockMode) * 16777619u;
                hash = (hash ^ (uint)roomBaseX) * 16777619u;
                hash = (hash ^ (uint)roomBaseY) * 16777619u;
                hash = (hash ^ (uint)doubledX) * 16777619u;
                hash = (hash ^ (uint)doubledY) * 16777619u;
                int id = (int)(hash & 0x7fffffff);
                return id == 0 ? 1 : id;
            }
        }

        public static byte[] BuildRequest(uint txn, byte slot, byte doorClass, int doorId, float x, float y,
            byte lockMode)
        {
            byte[] packet = new byte[RequestSize];
            Write32(packet, 0, new WireBits { UInt32 = WireProtocol.Magic });
            packet[4] = MsgDoorLockRequest;
            packet[SlotOffset] = slot;
            packet[RequestDoorClassOffset] = doorClass;
            packet[RevisionOffset] = WireProtocol.Revision;
            Write32(packet, TxnOffset, new WireBits { UInt32 = txn });
            Write32(packet, DoorIdOffset, new WireBits { UInt32 = unchecked((uint)doorId) });
            Write32(packet, XYOffset, new WireBits { Single = x });
            Write32(packet, XYOffset + 4, new WireBits { Single = y });
            packet[RequestLockModeOffset] = lockMode;
            return packet;
        }

        public static bool ValidateRequest(byte[] data)
        {
            return ValidateRequestRange(data, 0, data == null ? 0 : data.Length);
        }

        internal static bool ValidateRequestRange(byte[] data, int packetOffset, int packetLength)
        {
            uint txn;
            byte slot, doorClass;
            int doorId;
            float x, y;
            byte lockMode;
            return ReadRequestRange(data, packetOffset, packetLength, out txn, out slot, out doorClass, out doorId, out x, out y, out lockMode);
        }

        // `want` 不在 out 参数里：调用者直接读 `packet[WantOffset]`（`ReadRequest` 只做域校验）。
        public static bool ReadRequest(byte[] data, out uint txn, out byte slot, out byte doorClass, out int doorId,
            out float x, out float y, out byte lockMode)
        {
            return ReadRequestRange(data, 0, data == null ? 0 : data.Length, out txn, out slot, out doorClass, out doorId, out x, out y, out lockMode);
        }

        private static bool ReadRequestRange(byte[] data, int packetOffset, int packetLength, out uint txn, out byte slot, out byte doorClass, out int doorId,
            out float x, out float y, out byte lockMode)
        {
            txn = 0u;
            slot = 0;
            doorClass = 0;
            doorId = 0;
            x = 0f;
            y = 0f;
            lockMode = 0;
            if (data == null || packetLength != RequestSize) return false;
            if (data[packetOffset + RevisionOffset] != WireProtocol.Revision) return false;
            slot = data[packetOffset + SlotOffset];
            if (slot > MaxSlots) return false;
            doorClass = data[packetOffset + RequestDoorClassOffset];
            if (doorClass != ClassDoorController && doorClass != ClassInteractableLock) return false;
            txn = BitConverter.ToUInt32(data, packetOffset + TxnOffset);
            if (txn == 0u) return false;
            doorId = BitConverter.ToInt32(data, packetOffset + DoorIdOffset);
            if (doorId <= 0) return false;
            x = BitConverter.ToSingle(data, packetOffset + XYOffset);
            y = BitConverter.ToSingle(data, packetOffset + XYOffset + 4);
            if (!IsFinite(x) || !IsFinite(y)) return false;
            lockMode = data[packetOffset + RequestLockModeOffset];
            if (doorClass == ClassInteractableLock && !IsSyncedLockMode(lockMode)) return false;
            if (data[packetOffset + WantOffset] > WantBusted) return false;
            return true;
        }

        public static byte[] BuildState(byte doorClass, byte state, int doorId, uint txn, float x, float y,
            byte unlockedBy, byte lockMode, byte doorRevision)
        {
            return BuildState(doorClass, state, doorId, txn, x, y, unlockedBy, lockMode, doorRevision, 0);
        }

        public static byte[] BuildState(byte doorClass, byte state, int doorId, uint txn, float x, float y,
            byte unlockedBy, byte lockMode, byte doorRevision, byte flags)
        {
            byte[] packet = new byte[StateSize];
            Write32(packet, 0, new WireBits { UInt32 = WireProtocol.Magic });
            packet[4] = MsgDoorLockState;
            packet[StateDoorClassOffset] = doorClass;
            packet[StateOffset] = state;
            packet[RevisionOffset] = WireProtocol.Revision;
            Write32(packet, DoorIdOffset, new WireBits { UInt32 = unchecked((uint)doorId) });
            Write32(packet, TxnOffset, new WireBits { UInt32 = txn });
            Write32(packet, XYOffset, new WireBits { Single = x });
            Write32(packet, XYOffset + 4, new WireBits { Single = y });
            packet[StateUnlockedByOffset] = unlockedBy;
            packet[StateLockModeOffset] = lockMode;
            packet[StateDoorRevisionOffset] = doorRevision;
            packet[StateFlagsOffset] = flags;
            return packet;
        }

        public static bool ValidateState(byte[] data)
        {
            return ValidateStateRange(data, 0, data == null ? 0 : data.Length);
        }

        internal static bool ValidateStateRange(byte[] data, int packetOffset, int packetLength)
        {
            byte doorClass, state, unlockedBy, lockMode, revision, flags;
            int doorId;
            uint txn;
            float x, y;
            return ReadStateRange(data, packetOffset, packetLength, out doorClass, out state, out doorId, out txn, out x, out y, out unlockedBy,
                out lockMode, out revision, out flags);
        }

        public static bool ReadState(byte[] data, out byte doorClass, out byte state, out int doorId, out uint txn,
            out float x, out float y, out byte unlockedBy, out byte lockMode, out byte doorRevision)
        {
            byte flags;
            return ReadState(data, out doorClass, out state, out doorId, out txn, out x, out y, out unlockedBy,
                out lockMode, out doorRevision, out flags);
        }

        public static bool ReadState(byte[] data, out byte doorClass, out byte state, out int doorId, out uint txn,
            out float x, out float y, out byte unlockedBy, out byte lockMode, out byte doorRevision, out byte flags)
        {
            return ReadStateRange(data, 0, data == null ? 0 : data.Length, out doorClass, out state, out doorId, out txn, out x, out y, out unlockedBy, out lockMode, out doorRevision, out flags);
        }

        private static bool ReadStateRange(byte[] data, int packetOffset, int packetLength, out byte doorClass, out byte state, out int doorId, out uint txn,
            out float x, out float y, out byte unlockedBy, out byte lockMode, out byte doorRevision, out byte flags)
        {
            doorClass = 0;
            state = 0;
            doorId = 0;
            txn = 0u;
            x = 0f;
            y = 0f;
            unlockedBy = NoUnlocker;
            lockMode = 0;
            doorRevision = 0;
            flags = 0;
            if (data == null || packetLength != StateSize) return false;
            if (data[packetOffset + RevisionOffset] != WireProtocol.Revision) return false;
            doorClass = data[packetOffset + StateDoorClassOffset];
            if (doorClass != ClassDoorController && doorClass != ClassInteractableLock) return false;
            state = data[packetOffset + StateOffset];
            if (state > StateBusted) return false;
            doorId = BitConverter.ToInt32(data, packetOffset + DoorIdOffset);
            if (doorId <= 0) return false;
            txn = BitConverter.ToUInt32(data, packetOffset + TxnOffset);
            x = BitConverter.ToSingle(data, packetOffset + XYOffset);
            y = BitConverter.ToSingle(data, packetOffset + XYOffset + 4);
            if (!IsFinite(x) || !IsFinite(y)) return false;
            unlockedBy = data[packetOffset + StateUnlockedByOffset];
            if (state == StateUnlocked)
            {
                if (unlockedBy > MaxSlots && unlockedBy != NoUnlocker) return false;
            }
            else if (unlockedBy != NoUnlocker) return false;
            lockMode = data[packetOffset + StateLockModeOffset];
            if (doorClass == ClassInteractableLock && !IsSyncedLockMode(lockMode)) return false;
            doorRevision = data[packetOffset + StateDoorRevisionOffset];
            if (doorRevision == 0) return false;
            flags = data[packetOffset + StateFlagsOffset];
            return true;
        }

        public static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        // 诊断串（用户裁定的可抓取格式）：`DOOR: key=<id> locked=<0/1> unlockedBy=<slot> ends=<n>`。
        // `state` 为 BUSTED 时 `locked` 记 0（门已经能过了），另有 `state=` 字段区分"钥匙开的/撬开的"。
        public static string Describe(int doorId, byte state, byte unlockedBy, int ends, byte doorClass,
            byte lockMode, string extra)
        {
            string line = "DOOR: key=" + doorId
                + " locked=" + (state == StateLocked ? 1 : 0)
                + " unlockedBy=" + (unlockedBy == NoUnlocker ? "-" : unlockedBy.ToString())
                + " ends=" + ends
                + " state=" + state
                + " class=" + doorClass
                + " lockMode=" + lockMode;
            if (!string.IsNullOrEmpty(extra)) line += " " + extra;
            return line;
        }
    }
}
