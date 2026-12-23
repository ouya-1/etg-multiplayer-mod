using System.Runtime.InteropServices;

namespace EtgMultiplayer
{
    // P5-26 的**纯逻辑**（不引用任何 UnityEngine 类型）：判定频率表、数值规则常量与两个包的
    // 线上布局 + 形状校验。放在这里而不是散进插件类，是为了让"同一份源码"既能编进插件、
    // 又能被离线夹具反射/合同套件直接断言（与 `EtgMultiplayerProtocol.cs` 里
    // `WireProtocol`/`GoopWire` 的既有做法同一个理由：**被测试的字节就是发布的字节**）。
    public static class JammedRules
    {
        [StructLayout(LayoutKind.Explicit)]
        private struct WireBits
        {
            [FieldOffset(0)] public uint UInt32;
            [FieldOffset(0)] public ushort UInt16;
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
        private static void Write16(byte[] data, int offset, ushort value)
        {
            WireBits bits = new WireBits { UInt16 = value };
            data[offset] = bits.B0;
            data[offset + 1] = bits.B1;
        }

        public const byte MsgAssign = 0x90;      // host -> all（楼层作用域）
        public const byte MsgState = 0x91;       // host -> all（楼层作用域）

        // 0x90 布局（定长 32）：
        //   0..3 magic | 4 type | 5 epoch | 6 flags | 7 protocolRevision
        //   8..9 enemyId(u16) | 10..13 assignmentRevision(u32) | 14..15 floor(u16)
        //   16..19 curseMean(f32) | 20..23 roll(f32)
        //   24..27 healthMaxAfter(f32) | 28..31 healthMaxBefore(f32)
        public const int AssignSize = 32;
        // 0x91 布局（14 + 4×count）：
        //   0..3 magic | 4 type | 5 epoch | 6 count | 7 protocolRevision
        //   8..11 snapshotRevision(u32) | 12 chunk | 13 chunkCount
        //   14.. 记录：id(u16) | flags(u8) | 0(u8)
        public const int StateHeader = 14;
        public const int StateRecordSize = 4;
        public const int StatePerChunk = 48;
        public const int StateMaxChunks = 8;     // 最多 384 具同时 Jam（超出记 fallback，不再涨包长）

        public const byte FlagJammed = 0x01;
        public const byte FlagBoss = 0x02;
        public const byte FlagForced = 0x04;

        // 清单 P5-26 的数值规则（钉在原生 `BlackPhantomProperties` 上；见文件头的公式推导）。
        public const float NormalPercentIncrease = 2.5f;    // 1 + 2.5 = 3.5 ⇒ base × 3.5 + 10
        public const float NormalFlatIncrease = 10f;
        public const float BossPercentIncrease = 0.2f;      // 1 + 0.2 = 1.2 ⇒ base × 1.2 + 100
        public const float BossFlatIncrease = 100f;
        public const float NormalHealthCap = 175f;          // 原生再乘 `BaseLevelHealthModifier`（层倍率）
        public const float MovementSpeedMultiplier = 1.5f;  // 移速 +50%
        public const float CooldownMultiplier = 1f / 1.5f;  // 冷却 ×0.667 ⇒ 射速 +50%

        // 清单 P5-26 的频率表（两列：普通敌人 / Boss）。
        //   Curse  0 → 0%   / 0%
        //          1-2 → 1%  / 0%
        //          3-4 → 2%  / 0%
        //          5-6 → 5%  / 0%
        //          7-8 → 10% / 20%
        //          9   → 25% / 30%
        //          10+ → 50% / 50%
        // `curse` 是四人 Curse 的整数均值（`D34`/Mimic 同一口径，见 `JammedMeanCurse`）。
        public static float ChanceForCurse(int curse, bool boss)
        {
            if (curse <= 0) return 0f;
            if (!boss)
            {
                if (curse <= 2) return 0.01f;
                if (curse <= 4) return 0.02f;
                if (curse <= 6) return 0.05f;
                if (curse <= 8) return 0.10f;
                if (curse == 9) return 0.25f;
                return 0.50f;                     // 10+
            }
            // Boss：7 点以下**永不** Jam（这正是"Trigger Twins 在 7+ 才各自独立判定"的来源）。
            if (curse < 7) return 0f;
            if (curse < 9) return 0.20f;
            if (curse == 9) return 0.30f;
            return 0.50f;                         // 10+
        }

        // Jam 后血量的期望值（普通 `base × 3.5 + 10` 上限 `175 × 层倍率`；Boss `base × 1.2 + 100`）。
        // 只给夹具核对用；真正的施加仍在原生 `AIActor.BecomeBlackPhantom` 里。
        public static float ExpectedHealthAfter(bool boss, float baseHealth, float levelMultiplier)
        {
            if (boss) return baseHealth * (1f + BossPercentIncrease) + BossFlatIncrease;
            float normal = baseHealth * (1f + NormalPercentIncrease) + NormalFlatIncrease;
            float cap = NormalHealthCap * levelMultiplier;
            return normal < cap ? normal : cap;
        }

        public static byte[] BuildAssignPacket(byte epoch, uint revision, ushort floor, int id,
            bool jammed, bool boss, bool forced, float curseMean, float roll,
            float healthBefore, float healthAfter)
        {
            byte[] packet = new byte[AssignSize];
            Write32(packet, 0, new WireBits { UInt32 = WireProtocol.Magic });
            packet[4] = MsgAssign;
            packet[5] = epoch;
            byte flags = 0;
            if (jammed) flags |= FlagJammed;
            if (boss) flags |= FlagBoss;
            if (forced) flags |= FlagForced;
            packet[6] = flags;
            packet[7] = WireProtocol.Revision;
            Write16(packet, 8, (ushort)id);
            Write32(packet, 10, new WireBits { UInt32 = revision });
            Write16(packet, 14, floor);
            Write32(packet, 16, new WireBits { Single = curseMean });
            Write32(packet, 20, new WireBits { Single = roll });
            Write32(packet, 24, new WireBits { Single = healthAfter });
            Write32(packet, 28, new WireBits { Single = healthBefore });
            return packet;
        }

        public static byte[] BuildStatePacket(byte epoch, uint revision, System.Collections.Generic.IList<int> ids,
            System.Collections.Generic.IList<byte> flagsList, int chunk, int chunkCount, int start, int count)
        {
            byte[] packet = new byte[StateHeader + count * StateRecordSize];
            Write32(packet, 0, new WireBits { UInt32 = WireProtocol.Magic });
            packet[4] = MsgState;
            packet[5] = epoch;
            packet[6] = (byte)count;
            packet[7] = WireProtocol.Revision;
            Write32(packet, 8, new WireBits { UInt32 = revision });
            packet[12] = (byte)chunk;
            packet[13] = (byte)chunkCount;
            for (int i = 0; i < count; i++)
            {
                byte flags = FlagJammed;
                if (flagsList != null && start + i < flagsList.Count) flags = flagsList[start + i];
                int offset = StateHeader + i * StateRecordSize;
                Write16(packet, offset, (ushort)ids[start + i]);
                packet[offset + 2] = flags;
                packet[offset + 3] = 0;
            }
            return packet;
        }

        // 完整性：定长 32、版本一致、epoch 非 0（0 = "还不知道本局"，永远不是合法发布值）。
        public static bool IsAssignShape(byte[] data, byte protocolRevision)
        {
            return IsAssignShapeSlice(new PacketSlice(data), protocolRevision);
        }

        internal static bool IsAssignShapeSlice(PacketSlice data, byte protocolRevision)
        {
            if (data.Length != AssignSize) return false;
            if (data.ReadUInt32(0) != WireProtocol.Magic) return false;
            if (data[4] != MsgAssign || data[7] != protocolRevision) return false;
            if (data[5] == 0) return false;
            if ((data[6] & ~(FlagJammed | FlagBoss | FlagForced)) != 0) return false;
            return true;
        }

        // 完整性：长度必须**恰好**是 `14 + 4×count`（截断的包不许被半解码），分块号与块数都在界内。
        public static bool IsStateShape(byte[] data, byte protocolRevision)
        {
            return IsStateShapeSlice(new PacketSlice(data), protocolRevision);
        }

        internal static bool IsStateShapeSlice(PacketSlice data, byte protocolRevision)
        {
            if (data.Length < StateHeader) return false;
            if (data.ReadUInt32(0) != WireProtocol.Magic) return false;
            if (data[4] != MsgState || data[7] != protocolRevision) return false;
            if (data[5] == 0) return false;
            int count = data[6];
            if (count > StatePerChunk) return false;
            if (data.Length != StateHeader + count * StateRecordSize) return false;
            if (data[13] < 1 || data[13] > StateMaxChunks) return false;
            if (data[12] >= data[13]) return false;
            return true;
        }
    }
}
