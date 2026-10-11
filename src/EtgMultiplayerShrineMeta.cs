using System;
using System.Collections.Generic;
using System.IO;

namespace EtgMultiplayer
{
    // P5-9 神龛的**跨层/跨局持久状态**（放进 host checkpoint 的不透明 blob，`CheckpointNativeContext` 多一块）。
    //
    // 为什么它必须存在（原版语义逐条核对，见下），以及"重进之后什么还在"：
    //   · `BeholsterShrineController` 的"上交了哪几把枪"不是实例状态，而是**元进度标志**
    //     `GungeonFlags.SHRINE_BEHOLSTER_GUN_01..06`（`decompiled/BeholsterShrineController.cs:53-56,79-87,113-140`）。
    //     4P 下每台机器各自 `SetFlag`，于是"我已经交过这把枪"这件事四端不同步：A 端交过 01，
    //     B 端再交 01 时 B 自己的 `NeedsGun` 仍认为需要（`BeholsterShrineController.cs:144-166`），
    //     两边各自记一次 ⇒ 六把枪的"集齐"会在错误的时候发生。⇒ **掩码由主机持有**（`beholsterDonationMask`），
    //     并在验收时把每一位镜像进本端原生 `GameStatsManager` 的标志（`EtgMultiplayerShrines.ReplayShrineConsumed`）。
    //     生命周期：跨层保留、跨局清空（新一局六把枪重新上交；原版 flags 也是每局重置）。
    //   · **使用次数**（`usesByShrine`）：原生 `AdvancedShrineController.m_useCount` 是**实例**字段，
    //     而每层的神龛是**新实例**（层生成重建），所以原生的"次数"天然每层归零。但两条原生规则
    //     要求它跨层连续：
    //       · Y.V. 神龛的 `IncrementMoneyCostEachUse`：每用一次，本端实例的 `Costs[i].cost += 10`
    //         （`decompiled/AdvancedShrineController.cs:389-397`），换层后回到 10 ⇒ 原版在单机上
    //         也是每层重置；本项按设计包 §4.5 的断言 4 把它做成**主机累计**（"计数单调且跨层不被清零"）。
    //       · Blank 神龛的递减概率 `m_curChanceToBlankChestIntoExistence`：90% → −45%/次 → 下限 25%
    //         （`:57`、`:556-568`）。概率状态必须由主机持有（否则四端各自掷点 + 各自 −45%），
    //         所以主机的这个计数也不能随换层归零，否则"每次 −45%"会退化成"每层重新 90%"。
    //     键：`shrineId`（`EnvironmentId(kind, position)` 的 FNV-1a，见 `EtgMultiplayerEnvironment.cs:524-540`
    //     的同构公式；神龛用自己那一份 `ShrineRules.ShrineIdOf`），值：`u8` 累计次数（稀疏表，
    //     照 `RunData.AgdInjectionRunCounts` 的"计数 + 数组"写法，`decompiled/RunData.cs`）。
    //   · **Cleanse 神龛用过的房间**（`cleanseRooms`）：房间身份用**房间基准坐标的 FNV-1a**（同一间房
    //     在四端/换层前后算出同一个数）。设计包 §4.5 的断言 4（"Cleanse 的房产标记在换层后仍认得出
    //     同一间房"）断的就是这个函数。生命周期：跨层保留、跨局清空。
    //   · **Hero 神龛的"杀过 Past"不在这里**：它是 `GameStatsManager` 的元进度，而本 mod 的 checkpoint
    //     已经把 `m_flags`（`CheckpointNativeContext.flags`，`src/EtgMultiplayerHostCheckpointState.cs:39`）
    //     整份存/读 ⇒ **复用它**，不新造第二份集合（设计包 §4.9 的字段集 ④ 明确要求）。
    //
    // 格式（写进 checkpoint 的 `ShrineMeta` 块；`RequireRecovery` 风格的校验一律抛 `InvalidDataException`，
    // 与 `EtgMultiplayerRecoveryState.cs:92-96` 同一纪律：**拒绝，不半解码**）：
    //   byte  mask                             上交位掩码（bit0..5 = GUN_01..06；bit6/7 必须为 0）
    //   u16   useCount                          记录条数（≤ MaxUseEntries）
    //   [i]   int shrineId | byte count         按 shrineId **升序**写，读侧拒绝重复/非升序
    //   u16   cleanseCount                      房间数（≤ MaxCleanseRooms）
    //   [i]   int roomHash                      按升序写，读侧拒绝重复/非升序
    public sealed class ShrineMeta
    {
        // 六把枪的位掩码（原生 `SHRINE_BEHOLSTER_GUN_01..06`，`GungeonFlags.cs:268-273`）。
        public const byte DonationMaskAll = 0x3F;
        public const int MaxUseEntries = 4096;
        public const int MaxCleanseRooms = 4096;
        public const int MaxUseCount = 255;

        public byte beholsterDonationMask;
        // Unity 的 2.0 profile 里**没有** `SortedSet<T>`（它是 .NET 4 才进 System.dll 的）：
        // 产品同款引用集（`mscorlib/System/System.Core`）里可用的是 `SortedDictionary<K,V>`
        // 与 `SortedList<K,V>`（两者都是 2.0 的），这里就用它们——稀疏表的键有序是写/读
        // "严格升序 + 唯一"这条校验的前提。`SortedList` 的键天然唯一且按序枚举。
        public readonly SortedDictionary<int, byte> usesByShrine = new SortedDictionary<int, byte>();
        public readonly SortedList<int, byte> cleanseRooms = new SortedList<int, byte>();

        // 上交一把枪：返回 false 表示这一位本来就已置位（重复上交，主机不再记账）。
        public bool NoteDonation(int slot)
        {
            if (slot < 1 || slot > 6) return false;
            byte bit = (byte)(1 << (slot - 1));
            if ((beholsterDonationMask & bit) != 0) return false;
            beholsterDonationMask |= bit;
            return true;
        }

        public int DonationCount()
        {
            int count = 0;
            for (int bit = 0; bit < 6; bit++) if ((beholsterDonationMask & (1 << bit)) != 0) count++;
            return count;
        }

        public bool AllDonationsIn()
        {
            return beholsterDonationMask == DonationMaskAll;
        }

        public int UseCountOf(int shrineId)
        {
            byte count;
            return usesByShrine.TryGetValue(shrineId, out count) ? count : 0;
        }

        // 累计 +1（钳到 u8 上限，不静默回绕）。
        public int NoteUse(int shrineId)
        {
            if (shrineId <= 0) return 0;
            int next = UseCountOf(shrineId) + 1;
            if (next > MaxUseCount) next = MaxUseCount;
            usesByShrine[shrineId] = (byte)next;
            return next;
        }

        public void NoteCleanseRoom(int roomHash)
        {
            if (roomHash == 0) return;
            if (cleanseRooms.ContainsKey(roomHash)) return;
            if (cleanseRooms.Count >= MaxCleanseRooms) return;
            cleanseRooms[roomHash] = 1;
        }

        // 写：调用方（checkpoint）负责在 blob 里先写长度或块的边界；这里只写这一块的内容。
        public static void Write(BinaryWriter writer, ShrineMeta meta)
        {
            if (writer == null) throw new InvalidDataException("Missing shrine meta writer.");
            if (meta == null) throw new InvalidDataException("Missing shrine meta.");
            if ((meta.beholsterDonationMask & ~DonationMaskAll) != 0)
                throw new InvalidDataException("Invalid Beholster donation mask.");
            if (meta.usesByShrine.Count > MaxUseEntries)
                throw new InvalidDataException("Too many shrine use counters.");
            if (meta.cleanseRooms.Count > MaxCleanseRooms)
                throw new InvalidDataException("Too many cleansed rooms.");
            writer.Write(meta.beholsterDonationMask);
            writer.Write((ushort)meta.usesByShrine.Count);
            foreach (KeyValuePair<int, byte> pair in meta.usesByShrine)
            {
                if (pair.Key <= 0) throw new InvalidDataException("Invalid shrine id.");
                if (pair.Value < 1 || pair.Value > MaxUseCount)
                    throw new InvalidDataException("Invalid shrine use count.");
                writer.Write(pair.Key);
                writer.Write(pair.Value);
            }
            writer.Write((ushort)meta.cleanseRooms.Count);
            foreach (KeyValuePair<int, byte> room in meta.cleanseRooms)
            {
                if (room.Key == 0) throw new InvalidDataException("Invalid cleansed room hash.");
                writer.Write(room.Key);
            }
        }

        public static ShrineMeta Read(BinaryReader reader)
        {
            if (reader == null) throw new InvalidDataException("Missing shrine meta reader.");
            ShrineMeta meta = new ShrineMeta();
            meta.beholsterDonationMask = reader.ReadByte();
            if ((meta.beholsterDonationMask & ~DonationMaskAll) != 0)
                throw new InvalidDataException("Invalid Beholster donation mask.");
            int count = reader.ReadUInt16();
            if (count > MaxUseEntries) throw new InvalidDataException("Too many shrine use counters.");
            int previous = 0;
            for (int i = 0; i < count; i++)
            {
                int id = reader.ReadInt32();
                byte uses = reader.ReadByte();
                // 未知神龛 id 无法判（它是实例位置的 FNV-1a 哈希，不是枚举）；能判也必须判的是
                // "id 为正、计数在 1..255、整表严格升序"——升序 + 唯一性一起把重复记录挡在门外，
                // 与 `ReadCheckpointNativeContext` 对 flags 的 `HashSet.Add` 拒绝同形。
                if (id <= 0 || id <= previous)
                    throw new InvalidDataException("Invalid or unordered shrine id.");
                if (uses < 1 || uses > MaxUseCount)
                    throw new InvalidDataException("Invalid shrine use count.");
                meta.usesByShrine.Add(id, uses);
                previous = id;
            }
            count = reader.ReadUInt16();
            if (count > MaxCleanseRooms) throw new InvalidDataException("Too many cleansed rooms.");
            previous = 0;
            for (int i = 0; i < count; i++)
            {
                int hash = reader.ReadInt32();
                if (hash == 0 || hash <= previous)
                    throw new InvalidDataException("Invalid or unordered cleansed room hash.");
                meta.cleanseRooms[hash] = 1;
                previous = hash;
            }
            if (reader.BaseStream.Position > reader.BaseStream.Length)
                throw new InvalidDataException("Truncated shrine meta.");
            return meta;
        }

        // 诊断串（`LogBoth` 与跑批断言都读它）：`sh=[don=3:N2:c=1]` 形式。
        public string Describe()
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            sb.Append("sh=[don=").Append(beholsterDonationMask).Append(":N").Append(usesByShrine.Count)
                .Append(":rooms=").Append(cleanseRooms.Count).Append(']');
            return sb.ToString();
        }
    }
}
