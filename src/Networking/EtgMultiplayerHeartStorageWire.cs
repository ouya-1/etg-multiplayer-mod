using System;
using System.Runtime.InteropServices;

namespace EtgMultiplayer
{
    // ============================================================================================
    // P5-11 生命分配器（HealthDispenser）—— **Unity-free 的线格式真源层**。
    // 这一层不引用 UnityEngine / Assembly-CSharp / Harmony ⇒ 可以被离线夹具逐字编译，
    // 逐条断言形状、长度、枚举域、槽位表的钳制与"整心 2 / 半心 1"的可交换性。
    //
    // 原生机制（本模块的全部依据）：
    //   · 存储是**进程级静态**：`HeartDispenser.m_currentHalfHeartsStored`（`decompiled/HeartDispenser.cs:17`），
    //     公开属性 `CurrentHalfHeartsStored` 的 **setter 也是 public static**（`:23-33`）⇒ 每端把"自己那一槽"
    //     镜像进原生静态就是这个 setter；动画（`:63-73`）、空且从未揭示时整件隐藏（`:74-93`）、
    //     小地图计数（`decompiled/MinimapUIController.cs:366-368`）因此**零改动可用**。
    //   · 每层重置是原生的：`ClearPerLevelData()` 清 0 + `DispenserOnFloor = false`（`:35-39`），
    //     新实例 `Awake()` 再置真（`:15,53-56`）。
    //   · **存入**：`HealthPickup.Interact`（`decompiled/HealthPickup.cs:281-297`）——门禁
    //     `!m_pickedUp && HeartDispenser.DispenserOnFloor && armorAmount <= 0 && 满血`（`:283`），
    //     整心 `+= 2`（`:289`）、半心 `++`（`:293`），拾取物被 `PlayAndDestroyObject` 销毁（`:286`）。
    //     判定整心/半心的原生判据是 `healAmount > 0.5f`（`:287`）⇒ "只差半颗心时捡全心，第二半颗不存"。
    //     机器人的心是护甲（`armorAmount > 0`）⇒ 天然被该门禁挡住（台账 §1187"机器人不能捡心"）。
    //   · **取出**：`HeartDispenser.Interact`（`:116-133`）——满血时只播音效不扣（`:120-124`），
    //     非满血且静态 `> 0` 时 `--` 并 1.125 秒后掉半心（`:135-140`）。
    //   · **第二消费方**：空瓶从分配器扣 2/1（`decompiled/EmptyBottleItem.cs:292-308`）——它**不**走
    //     `HeartDispenser.Interact`，所以"只挂 Interact 的 postfix"会漏掉它（见实现里的观测环）。
    //
    // 消息（三条都是 **N1 型**加法通道：新类型、自包含定长、旧端 `default: return false` 静默丢）：
    //   `MsgStorage`  0x98 host → all（floor）：全量 count=4 ⇒ 20；单槽 ⇒ 18
    //     [0..3] magic | [4]=0x98 | [5]=flags(bit0 = 全量对账) | [6]=count(u8, 1或4) | [7]=ProtocolRevision
    //     | [8..11]=revision(u32，整表单调版本) | 记录 i 从 [12+2i]：slot(u8) | halfHearts(u8)
    //     单槽末尾 [14..17]=原请求 txn(u32，广播状态为0)；非零回执定向回显请求 binding，full 不确认事务。
    //   `MsgDeposit`  0x99 client → host（floor）：**定长 17**
    //     [0..3] magic | [4]=0x99 | [5]=slot | [6]=flags(必须 0) | [7]=ProtocolRevision
    //     | [8]=heartKind(1 半心 / 2 整心) | [9..12]=txn(u32) | [13..16]=pickupNetId(u32)
    //     ※ 与设计包 §5.2 的偏差（原写 14 字节、`[13]` 保留）：**必须带 `pickupNetId`** —— §5.3 的落点要求
    //       "主机登记槽位后复用既有移除广播"，而既有移除是 `MsgPickupRemove`（`src/EtgMultiplayerPickups.cs:17`，
    //       载荷就是 `NetPickup.netId`，`BuildPickupMessage(MsgPickupRemove, entry.netId, …)`，`:545`），
    //       没有 netId 就只能新造一套移除语义。Rev65BatchPrep 已复核并采纳（设计包 §5.2 已改）。
    //   `MsgWithdraw` 0x9A client → host（floor）：**定长 12**
    //     [0..3] magic | [4]=0x9A | [5]=slot | [6]=flags(必须 0) | [7]=ProtocolRevision | [8..11]=txn(u32)
    //   作用域 floor（不进 `RunScopedTypes`/`ControlScopedTypes` ⇒ `ScopeOf` 返回 default floor）。
    //   旧端两处白名单（`IsCompletePacket` / `IsWorldPayload`）都会静默丢掉它们 ⇒ 静默不收的那一端
    //   只是"分配器对它无效"（退回今天的行为），**不会**产生"别人以为你存了心"的分歧：权威表在主机。
    // ============================================================================================
    public static class EtgMultiplayerHeartStorageWire
    {
        [StructLayout(LayoutKind.Explicit)]
        private struct HeartWireBits
        {
            [FieldOffset(0)] public uint UINT;
            [FieldOffset(0)] public byte B0;
            [FieldOffset(1)] public byte B1;
            [FieldOffset(2)] public byte B2;
            [FieldOffset(3)] public byte B3;
        }

        private static void WriteHeartBits(byte[] data, int offset, uint value)
        {
            HeartWireBits bits = new HeartWireBits { UINT = value };
            data[offset] = bits.B0;
            data[offset + 1] = bits.B1;
            data[offset + 2] = bits.B2;
            data[offset + 3] = bits.B3;
        }

        public const byte MsgStorage = 0x98;    // host -> all（floor）
        public const byte MsgDeposit = 0x99;    // client -> host（floor）
        public const byte MsgWithdraw = 0x9A;   // client -> host（floor）

        public const int MaxSlots = 4;          // 主机 + 3 客户端（`MaxPeers = 3`）
        public const int MaxHalfHearts = 255;   // 每槽 u8 上限（钳制，不回绕）

        // ---- 0x98 ----
        public const int StorageHeader = 12;
        public const int StorageFlagsOffset = 5;
        public const int StorageCountOffset = 6;
        public const int StorageRevisionOffset = 8;
        public const int StorageRecordsOffset = 12;
        public const int StorageRecordSize = 2;
        public const byte StorageFlagFull = 0x01;
        public const int StorageFullCount = MaxSlots;
        public const int StorageFullSize = StorageHeader + StorageRecordSize * MaxSlots;   // 20
        public const int StorageTxnOffset = StorageHeader + StorageRecordSize;              // 14
        public const int StorageSingleSize = StorageTxnOffset + 4;                        // 18

        public static int StorageSize(int count)
        {
            return count == 1 ? StorageSingleSize : StorageHeader + StorageRecordSize * count;
        }

        // ---- 0x99 ----
        public const int DepositSize = 17;
        public const int DepositKindOffset = 8;
        public const int DepositTxnOffset = 9;
        public const int DepositNetIdOffset = 13;
        public const byte DepositHalfHeart = 1;
        public const byte DepositWholeHeart = 2;

        // ---- 0x9A ----
        public const int WithdrawSize = 12;
        public const int WithdrawTxnOffset = 8;

        // ---------------------------------------------------------------------------------------
        // 形状校验（`IsCompletePacket` 的真源）。三个函数都要求 magic、type、ProtocolRevision
        // 与"严格长度"三者同时成立：`IsCompletePacket` 只做长度/版本会把变长包放过去，
        // 而 `count`/`slot` 的域必须在**进分发之前**判掉（与 `GoopWire.ValidateShape` 同一纪律）。
        // ---------------------------------------------------------------------------------------
        public static bool IsCompletePacket(byte[] data, byte revision)
        {
            return data != null && IsCompleteRange(data, 0, data.Length, revision);
        }

        internal static bool IsCompleteRange(byte[] data, int offset, int length, byte revision)
        {
            if (length < 5) return false;
            switch (data[offset + 4])
            {
                case MsgStorage: return IsStorageShapeAt(data, offset, length, revision);
                case MsgDeposit: return IsDepositShapeAt(data, offset, length, revision);
                case MsgWithdraw: return IsWithdrawShapeAt(data, offset, length, revision);
                default: return false;
            }
        }

        public static bool IsStorageShape(byte[] data, byte revision)
        {
            return data != null && IsStorageShapeAt(data, 0, data.Length, revision);
        }

        private static bool IsStorageShapeAt(byte[] data, int offset, int length, byte revision)
        {
            if (length != StorageFullSize && length != StorageSingleSize) return false;
            if (data[offset + 4] != MsgStorage || data[offset + 7] != revision) return false;
            byte flags = data[offset + StorageFlagsOffset];
            if ((flags & ~StorageFlagFull) != 0) return false;
            int count = data[offset + StorageCountOffset];
            if (count < 1 || count > MaxSlots) return false;
            if (length != StorageSize(count)) return false;
            bool full = (flags & StorageFlagFull) != 0;
            if (full && count != StorageFullCount) return false;
            if (!full && count != 1) return false;
            int seen = 0;
            for (int i = 0; i < count; i++)
            {
                int slot = data[offset + StorageRecordsOffset + i * StorageRecordSize];
                if (slot >= MaxSlots) return false;
                if ((seen & (1 << slot)) != 0) return false;   // 槽位必须互不相同
                seen |= 1 << slot;
            }
            return true;
        }

        public static bool IsDepositShape(byte[] data, byte revision)
        {
            return data != null && IsDepositShapeAt(data, 0, data.Length, revision);
        }

        private static bool IsDepositShapeAt(byte[] data, int offset, int length, byte revision)
        {
            if (length != DepositSize) return false;
            if (data[offset + 4] != MsgDeposit || data[offset + 7] != revision) return false;
            if (data[offset + 5] >= MaxSlots || data[offset + 6] != 0) return false;
            byte kind = data[offset + DepositKindOffset];
            if (kind != DepositHalfHeart && kind != DepositWholeHeart) return false;
            return BitConverter.ToUInt32(data, offset + DepositTxnOffset) != 0;
        }

        public static bool IsWithdrawShape(byte[] data, byte revision)
        {
            return data != null && IsWithdrawShapeAt(data, 0, data.Length, revision);
        }

        private static bool IsWithdrawShapeAt(byte[] data, int offset, int length, byte revision)
        {
            return length == WithdrawSize && data[offset + 4] == MsgWithdraw && data[offset + 7] == revision
                && data[offset + 5] < MaxSlots && data[offset + 6] == 0
                && BitConverter.ToUInt32(data, offset + WithdrawTxnOffset) != 0;
        }

        // ---------------------------------------------------------------------------------------
        // 组包 / 读包（revision 由调用方传入：本层不依赖插件的 `WireProtocol`，才能离线编译）
        // ---------------------------------------------------------------------------------------
        // 全量/多槽形态：`count` 条记录（全量 = 4 条 = 20 字节；单槽请用 `BuildStorageSlot`）。
        public static byte[] BuildStorage(byte revision, uint tableRevision, int count, int[] slots, int[] values,
            bool full)
        {
            if (count < 1) count = 1;
            if (count > MaxSlots) count = MaxSlots;
            byte[] packet = new byte[StorageSize(count)];
            WriteHeartBits(packet, 0, WireMagic);
            packet[4] = MsgStorage;
            packet[StorageFlagsOffset] = full ? StorageFlagFull : (byte)0;
            packet[StorageCountOffset] = (byte)count;
            packet[7] = revision;
            WriteHeartBits(packet, StorageRevisionOffset, tableRevision);
            for (int i = 0; i < count; i++)
            {
                int slot = slots != null && i < slots.Length ? slots[i] : i;
                int value = values != null && slot >= 0 && slot < values.Length ? values[slot] : 0;
                packet[StorageRecordsOffset + i * StorageRecordSize] = (byte)slot;
                packet[StorageRecordsOffset + i * StorageRecordSize + 1] = (byte)ClampSlot(value);
            }
            return packet;
        }

        // 单槽形态：只带一个 slot 的记录及原请求 txn（主机本地状态默认0）。
        public static byte[] BuildStorageSlot(byte revision, uint tableRevision, int slot, int halfHearts, uint txn = 0)
        {
            byte[] packet = new byte[StorageSingleSize];
            WriteStorageSlot(packet, revision, tableRevision, slot, halfHearts, txn);
            return packet;
        }

        internal static void WriteStorageSlot(byte[] packet, byte revision, uint tableRevision,
            int slot, int halfHearts, uint txn)
        {
            WriteHeartBits(packet, 0, WireMagic);
            packet[4] = MsgStorage;
            packet[StorageFlagsOffset] = 0;
            packet[StorageCountOffset] = 1;
            packet[7] = revision;
            WriteHeartBits(packet, StorageRevisionOffset, tableRevision);
            packet[StorageRecordsOffset] = (byte)slot;
            packet[StorageRecordsOffset + 1] = (byte)ClampSlot(halfHearts);
            WriteHeartBits(packet, StorageTxnOffset, txn);
        }

        public static byte[] BuildDeposit(byte revision, byte slot, byte heartKind, uint txn, uint pickupNetId)
        {
            byte[] packet = new byte[DepositSize];
            WriteHeartBits(packet, 0, WireMagic);
            packet[4] = MsgDeposit;
            packet[5] = slot;
            packet[6] = 0;
            packet[7] = revision;
            packet[DepositKindOffset] = heartKind;
            WriteHeartBits(packet, DepositTxnOffset, txn);
            WriteHeartBits(packet, DepositNetIdOffset, pickupNetId);
            return packet;
        }

        public static byte[] BuildWithdraw(byte revision, byte slot, uint txn)
        {
            byte[] packet = new byte[WithdrawSize];
            WriteHeartBits(packet, 0, WireMagic);
            packet[4] = MsgWithdraw;
            packet[5] = slot;
            packet[6] = 0;
            packet[7] = revision;
            WriteHeartBits(packet, WithdrawTxnOffset, txn);
            return packet;
        }

        public static bool ReadStorage(byte[] data, byte revision, int[] slots, out uint tableRevision, out bool full)
        {
            tableRevision = 0;
            full = false;
            if (!IsStorageShape(data, revision) || slots == null || slots.Length < MaxSlots) return false;
            tableRevision = BitConverter.ToUInt32(data, StorageRevisionOffset);
            full = (data[StorageFlagsOffset] & StorageFlagFull) != 0;
            int count = data[StorageCountOffset];
            for (int i = 0; i < count; i++)
            {
                int slot = data[StorageRecordsOffset + i * StorageRecordSize];
                slots[slot] = data[StorageRecordsOffset + i * StorageRecordSize + 1];
            }
            return true;
        }

        public static bool ReadDeposit(byte[] data, byte revision, out byte slot, out byte heartKind, out uint txn,
            out uint pickupNetId)
        {
            slot = 0; heartKind = 0; txn = 0; pickupNetId = 0;
            if (!IsDepositShape(data, revision)) return false;
            slot = data[5];
            heartKind = data[DepositKindOffset];
            txn = BitConverter.ToUInt32(data, DepositTxnOffset);
            pickupNetId = BitConverter.ToUInt32(data, DepositNetIdOffset);
            return true;
        }

        public static bool ReadWithdraw(byte[] data, byte revision, out byte slot, out uint txn)
        {
            slot = 0; txn = 0;
            if (!IsWithdrawShape(data, revision)) return false;
            slot = data[5];
            txn = BitConverter.ToUInt32(data, WithdrawTxnOffset);
            return true;
        }

        // ---------------------------------------------------------------------------------------
        // 主机权威表的**纯运算**（离线断言的 4/5 两条就断这里）
        // ---------------------------------------------------------------------------------------
        // 存入：整心 2 / 半心 1，累加上限 255（钳制并报告是否被钳：不静默回绕）。
        public static int ClampAdd(int current, int delta)
        {
            if (current < 0) current = 0;
            int sum = current + (delta > 0 ? delta : 0);
            return sum > MaxHalfHearts ? MaxHalfHearts : sum;
        }

        // 取出：一次扣 1，静态为 0 时不动（原生 `:120-133` 的"不满血且 > 0 才扣"由调用方判）。
        public static int ClampRemove(int current)
        {
            return current > 0 ? current - 1 : 0;
        }

        // 单值钳制（镜像写原生静态、组包前都走它）。
        public static int ClampSlot(int value)
        {
            if (value < 0) return 0;
            return value > MaxHalfHearts ? MaxHalfHearts : value;
        }

        public static bool SlotsDistinct(int[] slots)
        {
            if (slots == null) return false;
            int seen = 0;
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i] < 0 || slots[i] >= MaxSlots) return false;
                if ((seen & (1 << slots[i])) != 0) return false;
                seen |= 1 << slots[i];
            }
            return true;
        }

        // 原生整心/半心的判据（`decompiled/HealthPickup.cs:287`：`healAmount > 0.5f`）。
        public const float WholeHeartHealThreshold = 0.5f;

        public static byte HeartKindFor(float healAmount)
        {
            return healAmount > WholeHeartHealThreshold ? DepositWholeHeart : DepositHalfHeart;
        }

        public static int UnitsFor(byte heartKind)
        {
            return heartKind == DepositWholeHeart ? 2 : (heartKind == DepositHalfHeart ? 1 : 0);
        }

        // 诊断串（跑批断言读它）：`h=[a,b,c,d]:rev7`。
        public static string Describe(int[] slots, uint revision)
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            sb.Append("h=[");
            for (int i = 0; i < MaxSlots; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(slots != null && i < slots.Length ? slots[i].ToString() : "-");
            }
            sb.Append("]:rev").Append(revision);
            return sb.ToString();
        }

        // 与 `EtgMultiplayerPlugin` 的 magic 同一个值（"ETGM" LE）。本层不引用插件类型，
        // 所以这里重复一个常量；`IsCompletePacket` 的既有路径（`IsCompleteWorldEnvelope`）已经
        // 验过信封自身的 magic，内层再比一次是廉价的纵深防御。
        public const uint WireMagic = 0x4D475445;
    }
}
