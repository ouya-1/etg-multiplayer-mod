namespace EtgMultiplayer
{
    // P5-5 的**纯逻辑**（不引用任何 UnityEngine 类型）：两个包的线上布局 + 形状校验 + 触发规则。
    // 与 `EtgMultiplayerProtocol.cs` 的 `WireProtocol`/`GoopWire`、以及 P5-10/P5-26 的
    // `MagnificenceRules` 式做法同一个理由：**被测试的字节就是发布的字节**（离线夹具直接断言的
    // 就是这两个 Build/Validate 函数，不需要真机）。
    public static class LordOfTheJammedRules
    {
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]
        private struct NativeBytes
        {
            [System.Runtime.InteropServices.FieldOffset(0)] public ushort UshortValue;
            [System.Runtime.InteropServices.FieldOffset(0)] public uint UintValue;
            [System.Runtime.InteropServices.FieldOffset(0)] public float FloatValue;
            [System.Runtime.InteropServices.FieldOffset(0)] public byte B0;
            [System.Runtime.InteropServices.FieldOffset(1)] public byte B1;
            [System.Runtime.InteropServices.FieldOffset(2)] public byte B2;
            [System.Runtime.InteropServices.FieldOffset(3)] public byte B3;
        }

        private static void WriteNative(byte[] data, int offset, ushort value)
        {
            NativeBytes bits = new NativeBytes { UshortValue = value };
            data[offset] = bits.B0;
            data[offset + 1] = bits.B1;
        }

        private static void WriteNative(byte[] data, int offset, uint value)
        {
            NativeBytes bits = new NativeBytes { UintValue = value };
            data[offset] = bits.B0;
            data[offset + 1] = bits.B1;
            data[offset + 2] = bits.B2;
            data[offset + 3] = bits.B3;
        }

        private static void WriteNative(byte[] data, int offset, float value)
        {
            NativeBytes bits = new NativeBytes { FloatValue = value };
            data[offset] = bits.B0;
            data[offset + 1] = bits.B1;
            data[offset + 2] = bits.B2;
            data[offset + 3] = bits.B3;
        }

        // 0x92/0x93 是**同版追加**（不动 `WireProtocol.Revision`，与 0x8C/0x8D 矿车、0x8E/0x8F
        // Magnificence、0x90/0x91 Jammed 同例）：旧端不认识这两个类型，`IsCompletePacket` 的
        // `default: return false` 与 `IsWorldPayload` 的白名单两处都会静默丢掉它们。
        public const byte MsgPulse = 0x92;      // client -> host（楼层作用域）
        public const byte MsgState = 0x93;      // host -> all（楼层作用域）

        // 0x92 布局（定长 16）：
        //   0..3 magic | 4 type | 5 epoch | 6 localCurse(u8) | 7 protocolRevision
        //   8..11 pulseSeq(u32) | 12..13 floor(u16) | 14..15 reserved(u16)=0
        // `epoch` 是上报方**已采纳的主机 epoch**（0 = 还没收到过状态包，仍合法：第一层第一次
        // 触发不该因为"心跳还没到"被丢掉）；`localCurse` 是上报方本机的原生 `GetTotalCurse()`，
        // 只作证据（裁决用的均值在主机手里，绝不采信包内自称）。
        public const int PulseSize = 16;

        // 0x93 布局（定长 24）：
        //   0..3 magic | 4 type | 5 epoch | 6 flags | 7 protocolRevision
        //   8..11 stateRevision(u32) | 12..13 floor(u16) | 14..15 reserved(u16)=0
        //   16..19 curseMean(f32) | 20..23 decisions(u32)
        public const int StateSize = 24;

        public const byte FlagPresent = 0x01;         // 本层"应当有 LotJ"
        public const byte FlagAuthoritative = 0x02;   // 这一包来自主机（接纳门要求这一位）
        public const byte FlagMask = FlagPresent | FlagAuthoritative;

        // 原生门槛：`decompiled/PlayerStats.cs:521` `if (totalCurse2 >= 10 && ...)`。
        // 清单原文同样是"10 点召唤"，所以这里是**唯一**一处阈值（主机的裁决与夹具的断言共用它）。
        public const int CurseThreshold = 10;

        // 触发规则（原生语义的**替换输入**）：原生读本端 `GetTotalCurse()`，本 mod 的四人拓扑下
        // 那是"这一端自己的 Curse" ⇒ 四端各自到达 10 点时各自召唤。清单 P5-5 要求把它换成四人
        // Curse 均值（`D34`/Mimic/P5-26 同一个口径，见 `AverageCurse()`），因此这里只做一次比较。
        public static bool ShouldSummon(int curseMean) { return curseMean >= CurseThreshold; }

        public static byte[] BuildPulsePacket(byte epoch, uint seq, int localCurse, int floor)
        {
            byte[] packet = new byte[PulseSize];
            WriteNative(packet, 0, WireProtocol.Magic);
            packet[4] = MsgPulse;
            packet[5] = epoch;
            packet[6] = localCurse <= 0 ? (byte)0 : (localCurse >= 255 ? (byte)255 : (byte)localCurse);
            packet[7] = WireProtocol.Revision;
            WriteNative(packet, 8, seq);
            ushort wireFloor = floor <= 0 ? (ushort)0 : (floor >= 65535 ? (ushort)65535 : (ushort)floor);
            WriteNative(packet, 12, wireFloor);
            packet[14] = 0;
            packet[15] = 0;
            return packet;
        }

        public static byte[] BuildStatePacket(byte epoch, uint revision, bool present, float curseMean,
            int floor, uint decisions)
        {
            byte[] packet = new byte[StateSize];
            WriteNative(packet, 0, WireProtocol.Magic);
            packet[4] = MsgState;
            packet[5] = epoch;
            byte flags = FlagAuthoritative;
            if (present) flags |= FlagPresent;
            packet[6] = flags;
            packet[7] = WireProtocol.Revision;
            WriteNative(packet, 8, revision);
            ushort wireFloor = floor <= 0 ? (ushort)0 : (floor >= 65535 ? (ushort)65535 : (ushort)floor);
            WriteNative(packet, 12, wireFloor);
            packet[14] = 0;
            packet[15] = 0;
            WriteNative(packet, 16, curseMean < 0f ? 0f : curseMean);
            WriteNative(packet, 20, decisions);
            return packet;
        }

        // 完整性：定长 16、magic/类型/版本一致、保留位为 0。`epoch` **允许**为 0（见布局注释）。
        public static bool IsPulseShape(byte[] data, byte protocolRevision)
        {
            return IsPulseShapeSlice(new PacketSlice(data), protocolRevision);
        }

        internal static bool IsPulseShapeSlice(PacketSlice data, byte protocolRevision)
        {
            if (data.Length != PulseSize) return false;
            if (data.ReadUInt32(0) != WireProtocol.Magic) return false;
            if (data[4] != MsgPulse || data[7] != protocolRevision) return false;
            if (data[14] != 0 || data[15] != 0) return false;
            return true;
        }

        // 完整性：定长 24、magic/类型/版本一致、`epoch != 0`（0 = "还不知道本层"，永远不是合法
        // 发布值）、flags 无未知位、保留位为 0、均值有限且非负（NaN/负数都只能来自损坏的包）。
        public static bool IsStateShape(byte[] data, byte protocolRevision)
        {
            return IsStateShapeSlice(new PacketSlice(data), protocolRevision);
        }

        internal static bool IsStateShapeSlice(PacketSlice data, byte protocolRevision)
        {
            if (data.Length != StateSize) return false;
            if (data.ReadUInt32(0) != WireProtocol.Magic) return false;
            if (data[4] != MsgState || data[7] != protocolRevision) return false;
            if (data[5] == 0) return false;
            if ((data[6] & ~FlagMask) != 0) return false;
            if (data[14] != 0 || data[15] != 0) return false;
            float mean = data.ReadSingle(16);
            if (float.IsNaN(mean) || float.IsInfinity(mean) || mean < 0f) return false;
            return true;
        }
    }
}
