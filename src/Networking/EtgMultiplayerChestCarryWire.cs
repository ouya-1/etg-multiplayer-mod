using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace EtgMultiplayer
{
    // P5-19 宝箱传送器（`ChestTeleporterItem`）的**纯数据层**：三条消息的组包/校验/解读 + `CachedChestData`
    // 五字段缓存、源箱身份/楼层/位置与 19 字节记录的映射 + 升档链、50% 目标房判定。
    //
    // 为什么需要这条通道（A 级源码）：
    //   * 宝箱传送器缓存的是**世界物件消失**（`decompiled/ChestTeleporterItem.cs:186-213`：取最近 1 单位内
    //     的未开箱 ⇒ `CachedChestData` ⇒ `DeregisterInteractable` + `DeregisterChestOnMinimap` ⇒ 0.8s 后
    //     `Destroy`），换层时在入口房（50% 改 Boss 前厅并**升档**）重放（`:69-151`）；
    //   * 重放的实例化点在 `decompiled/CachedChestData.cs:87-113` 的 `Chest.Spawn(...)`，**不经**
    //     `LootEngine.SpawnItem` ⇒ 通用世界生成观察点抓不到（`src/EtgMultiplayerWorldLoot.cs:203-205` 的钩子
    //     只认 `CurrencyPickup`，见同文件 `:379-400`）；而 `Chest : DungeonPlaceableBehaviour`
    //     （`decompiled/Chest.cs:7`、`decompiled/PickupObject.cs:9`）**不是** `PickupObject` ⇒
    //     `RegisterOwnedHostPickup`（`src/EtgMultiplayerPickups.cs:430`）在宝箱上根本用不了 ⇒ 必须有本条通道。
    //
    // 线格式（inner payload；[0..3] magic、[4] type、[7] revision 是**所有**消息共用的头，故字段从 [5]/[8] 起）：
    //   MsgChestCarry        0x9B  client -> host  floor
    //     [5] slot u8 | [6] count u8 (1..4) | [8..11] token u32
    //     每条记录 i（19 字节，起点 12+19i）：quality i8 | flags u8 | pad u8 | x f32 | y f32
    //       | sourceId i32 | sourceFloor i32；有源箱时 count=1，旧存档缓存的 sourceId/sourceFloor 为 0。
    //     总长 = 12 + 19*count
    //   MsgChestCarryAck     0x9C  host -> client floor
    //     [8..11] token u32 | [12] status u8 (1 登记 / 2 重复 / 3 拒绝) | [13] reason u8
    //     [6] count u8 (0..4)，[14..]每项quality i8 / flags u8 / pad u8；总长14+3*count。
    //     登记和未落地重复答复携带权威缓存；已落地重复可无记录并补发0x9D，拒绝无记录。
    //   MsgChestCarryRemove  0x9D  host -> all    floor
    //     [5] owner slot u8 | [6] count u8 | [8..11] token u32
    //     每条记录 i（18 字节，起点 13+18i）：chestOrdinal u16 | x f32 | y f32 | quality i8 | flags u8
    //                                      | pad u8 | reserved u8 | placedFloor i32
    //     总长 = 13 + 18*count；已在旧层放置的记录只结清缓存，不在新层再次生成。
    //
    // 两处与设计包 §6.2 的**刻意偏差**（都已复核源码，且已报协议所有者照录）：
    //   1) 设计包把记录里的 `pad` 写成 `u16`（那样字段表是 12 字节），但同一张表的**偏移表达式
    //      `[12+11i .. 22+11i]`、每记录 11、总长 `12+11*count` 三处互相印证** ⇒ `pad` 是 `u8` 的笔误。
    //      原版取 11 字节 / pad u8；源箱通道再追加 sourceId/sourceFloor 共 8 字节。
    //   2) 设计包 §6.3 让主机把生成的箱子交给 `RegisterHostPickup`（现为 `RegisterOwnedHostPickup`）—— 那条路只吃 `PickupObject`，宝箱不是
    //      （证据见上）⇒ 0x9D 在包定义的 `token u32 | count u8 | 逐条 chestOrdinal u16` 之上**每条再带
    //      主机裁决出来的落点与外观**（x/y/quality/flags）。客户端因此**不掷任何点**，只按主机给的格坐标
    //      在本地长出同一口箱子；开箱的奖励仍走既有"主机权威 + 视觉重放"（`src/EtgMultiplayerEnvironment.cs`
    //      的 `ChestOpenPrefix/Postfix` 与 `TryReplayChestOpen`）。
    //
    // 0x9B 有源箱时 x/y 是未经取整的 transform.position，配合源 id 定位同一箱；旧存档缓存为 0。
    // 0x9D 的 x/y 仍是目标格坐标（IntVector2），用于 CachedChestData.SpawnChest。
    //
    // `pad` 的 bit0 = `DOUBLE_TELEPORTERS` 协同（原生把它把 50% 判定变成必然升档：
    // `decompiled/ChestTeleporterItem.cs:87-92`）。它只能由**上报端**带：主机进程里没有远端玩家的
    // `PlayerController`（拓扑 D9：每进程只有本机一名玩家），`LastOwner.HasActiveBonusSynergy` 在主机上
    // 查不到别人的协同。其余位保留 0（读侧掩码，不因脏位整包拒绝）。
    internal static class ChestCarryWire
    {
        // Overlapping fields expose native byte order, including float payload bits.
        [StructLayout(LayoutKind.Explicit)]
        private struct NativeBytes
        {
            [FieldOffset(0)] public uint U32;
            [FieldOffset(0)] public int I32;
            [FieldOffset(0)] public float F32;
            [FieldOffset(0)] public ushort U16;
            [FieldOffset(0)] private byte b0;
            [FieldOffset(1)] private byte b1;
            [FieldOffset(2)] private byte b2;
            [FieldOffset(3)] private byte b3;

            public void Write16(byte[] packet, int offset)
            {
                packet[offset] = b0;
                packet[offset + 1] = b1;
            }

            public void Write32(byte[] packet, int offset)
            {
                Write16(packet, offset);
                packet[offset + 2] = b2;
                packet[offset + 3] = b3;
            }
        }

        public const byte MsgChestCarry = 0x9B;
        public const byte MsgChestCarryAck = 0x9C;
        public const byte MsgChestCarryRemove = 0x9D;

        public const int CarryHeaderSize = 12;
        public const int CarryRecordSize = 19;
        public const int CarryMaxCount = 4;
        public const int AckSize = 14;
        public const int AckRecordSize = 3;
        public const int RemoveHeaderSize = 13;
        public const int RemoveRecordSize = 18;
        public const int RemoveMaxCount = 4;

        public const int SlotOffset = 5;
        public const int CarryCountOffset = 6;
        public const int RevisionOffset = 7;
        public const int TokenOffset = 8;
        public const int CarryRecordOffset = CarryHeaderSize;
        public const int AckStatusOffset = 12;
        public const int AckReasonOffset = 13;
        public const int RemoveCountOffset = 6;
        public const int RemoveRecordOffset = RemoveHeaderSize;
        // 记录内的相对偏移（两种记录都从各自的起点算）。
        public const int RecordQualityOffset = 0;
        public const int RecordFlagsOffset = 1;
        public const int RecordPadOffset = 2;
        public const int RecordXYOffset = 3;
        public const int RecordSourceIdOffset = 11;
        public const int RecordSourceFloorOffset = 15;
        public const int RemoveRecordOrdinalOffset = 0;
        public const int RemoveRecordXYOffset = 2;
        public const int RemoveRecordQualityOffset = 10;
        public const int RemoveRecordFlagsOffset = 11;
        public const int RemoveRecordPadOffset = 12;
        public const int RemoveRecordReservedOffset = 13;
        public const int RemoveRecordFloorOffset = 14;

        public const byte FlagGlitch = 0x01;
        public const byte FlagRainbow = 0x02;
        public const byte FlagLocked = 0x04;
        public const byte FlagSynergy = 0x08;
        public const byte FlagMask = 0x0F;
        public const byte PadDoubleTeleporters = 0x01;
        public const byte PadMask = 0x01;

        public const byte AckRegistered = 1;
        public const byte AckDuplicate = 2;
        public const byte AckRejected = 3;

        public const byte ReasonNone = 0;
        public const byte ReasonShape = 1;
        public const byte ReasonQuality = 2;
        public const byte ReasonCell = 3;
        public const byte ReasonCapacity = 4;
        public const byte ReasonStale = 5;
        public const byte ReasonSource = 6;

        // `PickupObject.ItemQuality` 的**线上编码**（`decompiled/PickupObject.cs:11-21` 实测：
        // COMMON=0, D=1, C=2, B=3, A=4, S=5）。`EXCLUDED=-100` / `SPECIAL=-50` 不会出现在这条路径上
        // （`CachedChestData` 只从 `Chest` 名字里判 D/C/B/A/S，`decompiled/CachedChestData.cs:21-45`）。
        public const int QualityCommon = 0;
        public const int QualityD = 1;
        public const int QualityC = 2;
        public const int QualityB = 3;
        public const int QualityA = 4;
        public const int QualityS = 5;
        public const int QualityMin = 0;
        public const int QualityMax = 5;
        public const int QualityExcluded = -100;
        public const int QualitySpecial = -50;

        // 格坐标的合法范围（地牢格数是几百量级；给足余量，同时挡掉 NaN/Inf 与明显坏值）。
        public const int CellLimit = 4096;
        // 槽位数（host = 0，客户端 1..3）：本层的静态类不能读插件实例的 （private），
        // 所以这里自带一份同值常量，只用于包内自称的槽位是否可能是合法槽位这一条形状校验。
        public const int MaxSlots = 3;

        internal struct Record
        {
            public sbyte quality;
            public byte flags;
            public byte pad;
            public float x;
            public float y;
            public int sourceId;
            public int sourceFloor;

            public bool DoubleTeleporters { get { return (pad & PadDoubleTeleporters) != 0; } }
        }

        internal struct RemoveRecord
        {
            public ushort ordinal;
            public int floor;
            public float x;
            public float y;
            public sbyte quality;
            public byte flags;
            public byte pad;
        }

        // ---------------------------------------------------------------
        // `CachedChestData` 五字段 <-> sbyte/byte
        // ---------------------------------------------------------------
        public static string QualityName(int code)
        {
            switch (code)
            {
                case QualityCommon: return "COMMON";
                case QualityD: return "D";
                case QualityC: return "C";
                case QualityB: return "B";
                case QualityA: return "A";
                case QualityS: return "S";
                default: return null;
            }
        }

        public static bool TryQualityCode(string name, out int code)
        {
            code = 0;
            if (string.IsNullOrEmpty(name)) return false;
            switch (name.Trim())
            {
                case "COMMON": code = QualityCommon; return true;
                case "D": code = QualityD; return true;
                case "C": code = QualityC; return true;
                case "B": code = QualityB; return true;
                case "A": code = QualityA; return true;
                case "S": code = QualityS; return true;
                default:
                    // 数值写法（存档里可能是枚举名，也可能是数字）也接受，但只接受 0..5。
                    int parsed;
                    if (int.TryParse(name.Trim(), out parsed) && parsed >= QualityMin && parsed <= QualityMax)
                    {
                        code = parsed;
                        return true;
                    }
                    return false;
            }
        }

        public static bool IsKnownQuality(int code)
        {
            return code >= QualityMin && code <= QualityMax;
        }

        // 升档链（`decompiled/CachedChestData.cs:47-66`）：COMMON→D→C→B→A→S，S 再升**不变**。
        // `CachedChestData.Upgrade()` 的 switch 里没有 default，所以 S/未知档位都是**幂等上界**。
        public static int UpgradeCode(int code)
        {
            switch (code)
            {
                case QualityCommon: return QualityD;
                case QualityD: return QualityC;
                case QualityC: return QualityB;
                case QualityB: return QualityA;
                case QualityA: return QualityS;
                default: return code;
            }
        }

        public static byte FlagsOf(bool glitch, bool rainbow, bool locked, bool synergy)
        {
            byte flags = 0;
            if (glitch) flags |= FlagGlitch;
            if (rainbow) flags |= FlagRainbow;
            if (locked) flags |= FlagLocked;
            if (synergy) flags |= FlagSynergy;
            return flags;
        }

        // `CachedChestData.Serialize()` 的逆（`decompiled/CachedChestData.cs:69-72` 的
        // `quality|glitch|rainbow|locked|synergy`）。第 5 段**总是**写出来：`Deserialize` 在
        // 第 5 段缺失时把 synergy 留成 false（`:74-85`），而 Synergy 宝箱走的正是这一位
        // （`CachedChestData.cs:29` 的 `lootTable.CompletesSynergy`）—— 少写一段就是丢箱子。
        public static string Serialize(int quality, byte flags)
        {
            string name = QualityName(quality);
            if (name == null) return null;
            return name
                + "|" + ((flags & FlagGlitch) != 0)
                + "|" + ((flags & FlagRainbow) != 0)
                + "|" + ((flags & FlagLocked) != 0)
                + "|" + ((flags & FlagSynergy) != 0);
        }

        // `CachedChestData.Serialize()` 的输出 -> 记录。段数 4 也接受（旧档兼容口径同 `Deserialize`）。
        public static bool TryParseSerialized(string data, out Record record)
        {
            record = new Record();
            if (string.IsNullOrEmpty(data)) return false;
            string[] parts = data.Split('|');
            if (parts.Length < 4) return false;
            int quality;
            if (!TryQualityCode(parts[0], out quality) || !IsKnownQuality(quality)) return false;
            bool glitch, rainbow, locked, synergy = false;
            if (!bool.TryParse(parts[1], out glitch)) return false;
            if (!bool.TryParse(parts[2], out rainbow)) return false;
            if (!bool.TryParse(parts[3], out locked)) return false;
            if (parts.Length > 4 && !bool.TryParse(parts[4], out synergy)) return false;
            record.quality = (sbyte)quality;
            record.flags = FlagsOf(glitch, rainbow, locked, synergy);
            record.pad = 0;
            return true;
        }

        // ---------------------------------------------------------------
        // 主机侧的两处**纯决策**（把 `UnityEngine.Random` 抽成入参，离线可断言"同一 roll 两端同决定"）
        // ---------------------------------------------------------------
        // 原生：`num = ChanceToBossFoyerAndUpgrade`（0.5），带 `DOUBLE_TELEPORTERS` 协同时 `num = 1f`；
        // 判定是 `UnityEngine.Random.value <= num`（`decompiled/ChestTeleporterItem.cs:87-92`）。
        public static bool TargetsBossFoyer(bool doubleTeleporters, float roll)
        {
            if (doubleTeleporters) return true;
            return roll <= 0.5f;
        }

        // 落点是格坐标，必须是有限值且**整格**（原生入参是 `IntVector2`）。
        public static bool IsCell(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value)) return false;
            if (value != (float)Math.Round((double)value)) return false;
            return value >= -(float)CellLimit && value <= (float)CellLimit;
        }

        public static bool IsUsableRecord(Record record)
        {
            if (!IsKnownQuality(record.quality)) return false;
            if ((record.flags & ~FlagMask) != 0) return false;
            if (record.sourceId < 0 || record.sourceFloor < 0) return false;
            if (record.sourceId == 0)
                return record.sourceFloor == 0 && IsCell(record.x) && IsCell(record.y);
            return !float.IsNaN(record.x) && !float.IsInfinity(record.x)
                && !float.IsNaN(record.y) && !float.IsInfinity(record.y)
                && Math.Abs(record.x) <= CellLimit && Math.Abs(record.y) <= CellLimit;
        }

        // ---------------------------------------------------------------
        // MsgChestCarry 0x9B
        // ---------------------------------------------------------------
        public static byte[] BuildCarry(uint token, byte slot, List<Record> records)
        {
            if (records == null || records.Count < 1 || records.Count > CarryMaxCount) return null;
            byte[] packet = new byte[CarryHeaderSize + CarryRecordSize * records.Count];
            new NativeBytes { U32 = unchecked((uint)WireProtocol.Magic) }.Write32(packet, 0);
            packet[4] = MsgChestCarry;
            packet[SlotOffset] = slot;
            packet[CarryCountOffset] = (byte)records.Count;
            packet[RevisionOffset] = WireProtocol.Revision;
            new NativeBytes { U32 = token }.Write32(packet, TokenOffset);
            for (int i = 0; i < records.Count; i++)
            {
                Record record = records[i];
                int at = CarryRecordOffset + CarryRecordSize * i;
                packet[at + RecordQualityOffset] = unchecked((byte)record.quality);
                packet[at + RecordFlagsOffset] = (byte)(record.flags & FlagMask);
                packet[at + RecordPadOffset] = (byte)(record.pad & PadMask);
                new NativeBytes { F32 = record.x }.Write32(packet, at + RecordXYOffset);
                new NativeBytes { F32 = record.y }.Write32(packet, at + RecordXYOffset + 4);
                new NativeBytes { I32 = record.sourceId }.Write32(packet, at + RecordSourceIdOffset);
                new NativeBytes { I32 = record.sourceFloor }.Write32(packet, at + RecordSourceFloorOffset);
            }
            return packet;
        }

        public static bool ValidateCarry(byte[] data)
        {
            return ValidateCarrySlice(new PacketSlice(data));
        }

        internal static bool ValidateCarrySlice(PacketSlice data)
        {
            byte slot;
            uint token;
            List<Record> records;
            return ReadCarrySlice(data, false, out slot, out token, out records);
        }

        public static bool ReadCarry(byte[] data, out byte slot, out uint token, out List<Record> records)
        {
            return ReadCarrySlice(new PacketSlice(data), true, out slot, out token, out records);
        }

        private static bool ReadCarrySlice(PacketSlice data, bool decode, out byte slot, out uint token, out List<Record> records)
        {
            slot = 0;
            token = 0u;
            records = null;
            if (data.Length < CarryHeaderSize) return false;
            if (data[RevisionOffset] != WireProtocol.Revision) return false;
            byte count = data[CarryCountOffset];
            if (count < 1 || count > CarryMaxCount) return false;
            // **精确**长度：截断或多余尾巴都不许半解读。
            if (data.Length != CarryHeaderSize + CarryRecordSize * count) return false;
            if (data[SlotOffset] > MaxSlots) return false;
            slot = data[SlotOffset];
            token = data.ReadUInt32(TokenOffset);
            if (token == 0u) return false;
            List<Record> list = decode ? new List<Record>(count) : null;
            for (int i = 0; i < count; i++)
            {
                int at = CarryRecordOffset + CarryRecordSize * i;
                Record record = new Record();
                record.quality = unchecked((sbyte)data[at + RecordQualityOffset]);
                record.flags = (byte)(data[at + RecordFlagsOffset] & FlagMask);
                record.pad = (byte)(data[at + RecordPadOffset] & PadMask);
                record.x = data.ReadSingle(at + RecordXYOffset);
                record.y = data.ReadSingle(at + RecordXYOffset + 4);
                record.sourceId = data.ReadInt32(at + RecordSourceIdOffset);
                record.sourceFloor = data.ReadInt32(at + RecordSourceFloorOffset);
                if (!IsUsableRecord(record)) return false;
                if (record.sourceId != 0 && count != 1) return false;
                if (decode) list.Add(record);
            }
            records = list;
            return true;
        }

        // ---------------------------------------------------------------
        // MsgChestCarryAck 0x9C
        // ---------------------------------------------------------------
        public static byte[] BuildAck(uint token, byte status, byte reason, List<Record> records = null)
        {
            int count = records == null ? 0 : records.Count;
            byte[] packet = new byte[AckSize + AckRecordSize * count];
            new NativeBytes { U32 = unchecked((uint)WireProtocol.Magic) }.Write32(packet, 0);
            packet[4] = MsgChestCarryAck;
            packet[RevisionOffset] = WireProtocol.Revision;
            new NativeBytes { U32 = token }.Write32(packet, TokenOffset);
            packet[AckStatusOffset] = status;
            packet[AckReasonOffset] = reason;
            packet[CarryCountOffset] = (byte)count;
            for (int index = 0; index < count; index++)
            {
                int offset = AckSize + AckRecordSize * index;
                packet[offset] = unchecked((byte)records[index].quality);
                packet[offset + 1] = (byte)(records[index].flags & FlagMask);
                packet[offset + 2] = (byte)(records[index].pad & PadMask);
            }
            return packet;
        }

        public static bool ValidateCarryAck(byte[] data)
        {
            return ValidateCarryAckSlice(new PacketSlice(data));
        }

        internal static bool ValidateCarryAckSlice(PacketSlice data)
        {
            uint token;
            byte status, reason;
            List<Record> records;
            return ReadAckSlice(data, false, out token, out status, out reason, out records);
        }

        public static bool ReadAck(byte[] data, out uint token, out byte status, out byte reason, out List<Record> records)
        {
            return ReadAckSlice(new PacketSlice(data), true, out token, out status, out reason, out records);
        }

        private static bool ReadAckSlice(PacketSlice data, bool decode, out uint token, out byte status, out byte reason,
            out List<Record> records)
        {
            token = 0u;
            status = 0;
            reason = 0;
            records = null;
            if (data.Length < AckSize) return false;
            if (data[RevisionOffset] != WireProtocol.Revision) return false;
            token = data.ReadUInt32(TokenOffset);
            if (token == 0u) return false;
            status = data[AckStatusOffset];
            if (status < AckRegistered || status > AckRejected) return false;
            reason = data[AckReasonOffset];
            int count = data[CarryCountOffset];
            if (count > CarryMaxCount || data.Length != AckSize + AckRecordSize * count
                || (status == AckRegistered && count == 0) || (status == AckRejected && count != 0)) return false;
            List<Record> accepted = decode ? new List<Record>(count) : null;
            for (int index = 0; index < count; index++)
            {
                int offset = AckSize + AckRecordSize * index;
                Record record = new Record();
                record.quality = unchecked((sbyte)data[offset]);
                if (!IsKnownQuality(record.quality)) return false;
                record.flags = (byte)(data[offset + 1] & FlagMask);
                record.pad = (byte)(data[offset + 2] & PadMask);
                if (decode) accepted.Add(record);
            }
            records = accepted;
            return true;
        }

        // ---------------------------------------------------------------
        // MsgChestCarryRemove 0x9D
        // ---------------------------------------------------------------
        public static byte[] BuildRemove(uint token, List<RemoveRecord> entries, byte ownerSlot = 0)
        {
            if (entries == null || entries.Count < 1 || entries.Count > RemoveMaxCount) return null;
            byte[] packet = new byte[RemoveHeaderSize + RemoveRecordSize * entries.Count];
            new NativeBytes { U32 = unchecked((uint)WireProtocol.Magic) }.Write32(packet, 0);
            packet[4] = MsgChestCarryRemove;
            packet[SlotOffset] = ownerSlot;
            packet[RemoveCountOffset] = (byte)entries.Count;
            packet[RevisionOffset] = WireProtocol.Revision;
            new NativeBytes { U32 = token }.Write32(packet, TokenOffset);
            for (int i = 0; i < entries.Count; i++)
            {
                RemoveRecord entry = entries[i];
                int at = RemoveRecordOffset + RemoveRecordSize * i;
                new NativeBytes { U16 = entry.ordinal }.Write16(packet, at + RemoveRecordOrdinalOffset);
                new NativeBytes { F32 = entry.x }.Write32(packet, at + RemoveRecordXYOffset);
                new NativeBytes { F32 = entry.y }.Write32(packet, at + RemoveRecordXYOffset + 4);
                packet[at + RemoveRecordQualityOffset] = unchecked((byte)entry.quality);
                packet[at + RemoveRecordFlagsOffset] = (byte)(entry.flags & FlagMask);
                packet[at + RemoveRecordPadOffset] = (byte)(entry.pad & PadMask);
                packet[at + RemoveRecordReservedOffset] = 0;
                new NativeBytes { I32 = entry.floor }.Write32(packet, at + RemoveRecordFloorOffset);
            }
            return packet;
        }

        public static bool ValidateCarryRemove(byte[] data)
        {
            return ValidateCarryRemoveSlice(new PacketSlice(data));
        }

        internal static bool ValidateCarryRemoveSlice(PacketSlice data)
        {
            uint token;
            List<RemoveRecord> entries;
            return ReadRemoveSlice(data, false, out token, out entries);
        }

        public static bool ReadRemove(byte[] data, out uint token, out List<RemoveRecord> entries)
        {
            return ReadRemoveSlice(new PacketSlice(data), true, out token, out entries);
        }

        private static bool ReadRemoveSlice(PacketSlice data, bool decode, out uint token, out List<RemoveRecord> entries)
        {
            token = 0u;
            entries = null;
            if (data.Length < RemoveHeaderSize) return false;
            if (data[RevisionOffset] != WireProtocol.Revision) return false;
            if (data[SlotOffset] > MaxSlots) return false;
            byte count = data[RemoveCountOffset];
            if (count < 1 || count > RemoveMaxCount) return false;
            if (data.Length != RemoveHeaderSize + RemoveRecordSize * count) return false;
            token = data.ReadUInt32(TokenOffset);
            if (token == 0u) return false;
            List<RemoveRecord> list = decode ? new List<RemoveRecord>(count) : null;
            for (int i = 0; i < count; i++)
            {
                int at = RemoveRecordOffset + RemoveRecordSize * i;
                RemoveRecord entry = new RemoveRecord();
                entry.ordinal = data.ReadUInt16(at + RemoveRecordOrdinalOffset);
                entry.x = data.ReadSingle(at + RemoveRecordXYOffset);
                entry.y = data.ReadSingle(at + RemoveRecordXYOffset + 4);
                entry.quality = unchecked((sbyte)data[at + RemoveRecordQualityOffset]);
                entry.flags = (byte)(data[at + RemoveRecordFlagsOffset] & FlagMask);
                entry.pad = (byte)(data[at + RemoveRecordPadOffset] & PadMask);
                entry.floor = data.ReadInt32(at + RemoveRecordFloorOffset);
                if (entry.ordinal >= RemoveMaxCount) return false;
                if (entry.floor < 0) return false;
                if (!IsKnownQuality(entry.quality)) return false;
                if (!IsCell(entry.x) || !IsCell(entry.y)) return false;
                if (decode) list.Add(entry);
            }
            entries = list;
            return true;
        }

        // 一条 0x9D 的"人类可读"形状：夹具用它断言主机的裁决（落点/档位/标志）。
        public static string DescribeRemove(byte[] packet)
        {
            uint token;
            List<RemoveRecord> entries;
            if (!ReadRemove(packet, out token, out entries)) return "invalid";
            string text = "token=" + token + " count=" + entries.Count;
            for (int i = 0; i < entries.Count; i++)
            {
                RemoveRecord entry = entries[i];
                text += " [" + entry.ordinal + ":" + QualityName(entry.quality)
                    + " flags=" + entry.flags + " pad=" + entry.pad
                    + " cell=" + (int)entry.x + "," + (int)entry.y + "]";
            }
            return text;
        }

    }
}
