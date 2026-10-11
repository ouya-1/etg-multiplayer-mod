using System;
using System.Collections.Generic;
using System.Text;

namespace EtgMultiplayer
{
    // P5-25②（玩家 6 种 meter）：状态位的位定义 + 掩码 + 每槽位权威表。
    //
    // 载体是 `MsgVitalsReport`(0x34) / `MsgVitalsSnapshot`(0x35) 记录的**核心记录偏移 3**——
    // `WriteVitalsCore` 从 P5-1 起就显式写 `packet[offset + 3] = 0`（那一位是 56 字节核心里
    // 最后一个空洞），与 Curse 用掉偏移 2 的论证逐字相同：不改变任何长度，旧包那一字节为 0
    // ⇒ 读作"无状态"，正是缺省语义。所以**不需要新消息、也不需要升 `Revision`**。
    //
    // 位定义（设计包 §2.2；写 0 的位是保留位，**必须**写 0）：
    //   bit0 fire       燃烧（原生 `PlayerController.CurrentFireMeterValue` / `IsOnFire`）
    //   bit1 poison     中毒（`CurrentPoisonMeterValue`）
    //   bit2 curseAura  诅咒罐光环（`CurrentCurseMeterValue`，不是 Curse 属性本身）
    //   bit3 petrified  石化（`CurrentStoneGunTimer`，见下）
    //   bit4 rage       愤怒（`RagePassiveItem.m_isRaged`）
    //   bit5..7 保留
    // **潜行不进这里**：它已经在线上（`FlagStealthed = 0x04` 的 PLAYER_STATE 位），不重复占位。
    //
    // 这一层是**表现级**的：收不到只是"看不到火/石头色"，机制后果仍由既有通道负责
    // （落血走每槽位生命上报、Curse 走 vitals 偏移 2、潜行/石化/愤怒是使用者自身状态）。
    // 所以本项**绝不**把 meter 当判定用（那是 J3，一旦这样用就必须升版）。
    //
    // UnityEngine-free：与 `src/EtgMultiplayerStatsWire.cs` 同例，离线自检直接编译这一份。
    public static class MeterWire
    {
        public const byte Fire = 0x01;
        public const byte Poison = 0x02;
        public const byte CurseAura = 0x04;
        public const byte Petrified = 0x08;
        public const byte Rage = 0x10;
        public const byte KnownMask = Fire | Poison | CurseAura | Petrified | Rage;
        public const byte ReservedMask = 0xE0;
        public const int BitCount = 5;

        // 核心记录里承载状态位的偏移（`src/EtgMultiplayerVitals.cs` 的 `WriteVitalsCore`/`ReadVitalsCore`）。
        // 放在这里是为了让读写两侧与离线夹具共用同一个常量，而不是各自写一个 3。
        public const int StatusOffsetInCore = 3;

        private static readonly byte[] bits = new byte[] { Fire, Poison, CurseAura, Petrified, Rage };
        // 顺序与 `bits` 一一对应：F(火) P(毒) C(诅咒罐) S(石化/石头色) R(愤怒)。
        private static readonly char[] letters = new char[] { 'F', 'P', 'C', 'S', 'R' };

        public static byte BitAt(int position)
        {
            return position < 0 || position >= BitCount ? (byte)0 : bits[position];
        }

        public static char LetterAt(int position)
        {
            return position < 0 || position >= BitCount ? '?' : letters[position];
        }

        public static string BitNameAt(int position)
        {
            switch (position)
            {
                case 0: return "fire";
                case 1: return "poison";
                case 2: return "curseAura";
                case 3: return "petrified";
                case 4: return "rage";
                default: return "?";
            }
        }

        // 写侧：保留位**必须**被掩掉，线上永不出现非零保留位（否则未来无法安全复用那几位）。
        public static byte Mask(byte value)
        {
            return (byte)(value & KnownMask);
        }

        // 读侧：同一个掩码（非法位按"没有这个状态"读），与 `flags & ~1` 同一风格。
        public static byte Read(byte raw)
        {
            return (byte)(raw & KnownMask);
        }

        public static bool Any(byte value, byte bit)
        {
            return (value & bit) != 0;
        }

        // 夹具与诊断共用：`F-C--` 这样 5 个字符，未置位是 `-`。确定性、不依赖任何原生状态。
        public static string Describe(byte value)
        {
            char[] text = new char[BitCount];
            for (int i = 0; i < BitCount; i++)
                text[i] = (value & bits[i]) != 0 ? letters[i] : '-';
            return new string(text);
        }
    }

    // 每槽位的 meter 权威表（主机侧权威，客户端侧镜像）。纯数据、Unity-free：产品里
    // "收下一条上报/快照 → 更新那一槽"与离线断言驱动的是同一个类。
    //
    // 与 Curse 表（`curseBySlot`）同一形态，**不新建第二套聚合**：这里只存位、只报变化，
    // 不参与任何判定。同一个槽位连发 `0x00 → 0x02 → 0x00` 必须按序收敛为 `0x02 → 0x00`
    // （变化即更新，不去重丢中间态）。
    public sealed class MeterTable
    {
        private readonly int maxSlot;
        private readonly Dictionary<int, byte> bySlot = new Dictionary<int, byte>();

        public MeterTable(int maxSlot)
        {
            this.maxSlot = maxSlot < 0 ? 0 : maxSlot;
        }

        public int Revision { get; private set; }
        public long Updates { get; private set; }
        public long Rejections { get; private set; }

        public int Count { get { return bySlot.Count; } }

        public bool Has(int slot)
        {
            return bySlot.ContainsKey(slot);
        }

        public byte BitsFor(int slot)
        {
            byte value;
            return bySlot.TryGetValue(slot, out value) ? value : (byte)0;
        }

        // 逐帧的表现 tick 用这一条：把槽位号拷进调用方给的缓冲（升序），**不分配**。
        public int CopySlots(List<int> into)
        {
            if (into == null) return 0;
            into.Clear();
            foreach (KeyValuePair<int, byte> pair in bySlot) into.Add(pair.Key);
            into.Sort();
            return into.Count;
        }

        public bool Set(int slot, byte rawBits)
        {
            if (slot < 0 || slot > maxSlot)
            {
                Rejections++;
                return false;
            }
            byte value = MeterWire.Mask(rawBits);
            byte previous;
            if (bySlot.TryGetValue(slot, out previous) && previous == value) return false;
            bySlot[slot] = value;
            Updates++;
            Revision++;
            return true;
        }

        public void Clear()
        {
            bySlot.Clear();
            Revision = 0;
            Updates = 0;
            Rejections = 0;
        }

        // `mt=[F-C--,-,P----,-]:mtrevN:mtnN:mtrejN`：槽位 0..maxSlot 依次列出（没有记录的槽是 `-`）。
        // 键名带 `mt` 前缀：诊断行里属性表与 meter 表并存，同名键会让夹具分不清读的是哪一张。
        public string Describe()
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("mt=[");
            for (int slot = 0; slot <= maxSlot; slot++)
            {
                if (slot > 0) sb.Append(',');
                byte value;
                if (!bySlot.TryGetValue(slot, out value)) { sb.Append('-'); continue; }
                sb.Append(MeterWire.Describe(value));
            }
            sb.Append("]:mtrev").Append(Revision).Append(":mtn").Append(bySlot.Count)
                .Append(":mtrej").Append(Rejections);
            return sb.ToString();
        }
    }
}
