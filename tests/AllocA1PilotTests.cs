using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using UnityEngine;

// #300 P0-W1 的 S11 fixture：只编译产品 BuildPlayerShotPacket / BuildPlayerShotHeader 的
// 逐字抽取（由 tests/test_alloc_a1_pilot.ps1 用 Roslyn 生成 Product.cs），用固定输入生成
// 0x77 包。同一 exe 在 ETGM_ALLOC_A1_LEGACY=16（旧 BitConverter 路径）与默认（ProjectileWire
// 手写小端）下各跑一遍，由脚本比较字节并核对分配。Unity 类型 / 租约 / 弹体是显式最小替身，
// 不含任何产品或收端逻辑；本夹具不执行 Unity、Harmony、网络或原生代码。
namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
    }

    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
    }

    public struct Color32
    {
        public byte r, g, b, a;
        public Color32(byte r, byte g, byte b, byte a) { this.r = r; this.g = g; this.b = b; this.a = a; }
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class PlayerShotOwnerLease
        {
            public int slot, floor;
            public uint binding;
        }

        private sealed class PlayerShot
        {
            public PlayerShotOwnerLease ownerLease;
            public NetworkProjectile frame;
            public bool shell;
            public float height;
            public Color32 color;
        }

        private sealed class NetworkProjectile
        {
            public uint id;
            public ushort template;
            public byte module, variant, kind, flags;
            public ushort spriteId;
            public Vector3 position;
            public Vector2 velocity;
            public float angle;
            public Vector2 scale;
        }

        private PlayerShotOwnerLease localPlayerShotOwner;
        private static int checks;
        private static readonly List<string> failures = new List<string>();
        private static byte[] packetSink;
        private static long lengthSink;

        // 产品 BuildPlayerShotHeader 只调用本引导填写租约；夹具给固定值。
        private bool PrepareLocalPlayerShotOwner()
        {
            if (localPlayerShotOwner == null)
                localPlayerShotOwner = new PlayerShotOwnerLease { slot = 3, floor = 2, binding = 0xDEADBEEFu };
            return true;
        }

        private PlayerShot BuildShot(int index)
        {
            PlayerShot shot = new PlayerShot();
            shot.ownerLease = localPlayerShotOwner;
            NetworkProjectile frame = new NetworkProjectile();
            // 每个多字节字段都带高位（端序负控需要非零高字节），float 覆盖正负值。
            frame.id = 0x01020304u + (uint)index * 0x01010101u;
            frame.template = (ushort)(0x0A0B + index * 0x0101);
            frame.module = (byte)(1 + index);
            frame.variant = (byte)(2 + index);
            frame.kind = (byte)(1 + index % 2);
            frame.flags = (byte)(1 + index % 7);
            frame.spriteId = (ushort)(0x1234 + index * 0x0101);
            frame.position = new Vector3(index + 0.5f, -index - 1.25f, index * 2f + 0.75f);
            frame.velocity = new Vector2(0.25f * index, -3.75f + index);
            frame.angle = 45f * index + 0.5f;
            frame.scale = new Vector2(1f + index * 0.5f, 2f - index * 0.25f);
            shot.frame = frame;
            shot.height = 0.75f * index + 0.125f;
            shot.color = new Color32((byte)(10 + index), (byte)(20 + index), (byte)(30 + index), (byte)(200 + index));
            return shot;
        }

        private List<PlayerShot> BuildShots(int count)
        {
            List<PlayerShot> shots = new List<PlayerShot>(count);
            for (int i = 0; i < count; i++) shots.Add(BuildShot(i));
            return shots;
        }

        private static bool SameBits(byte[] packet, int offset, float value)
        {
            byte[] bits = BitConverter.GetBytes(value);
            for (int i = 0; i < 4; i++) if (packet[offset + i] != bits[i]) return false;
            return true;
        }

        private static string Hex(byte[] packet)
        {
            StringBuilder text = new StringBuilder(packet.Length * 2);
            for (int i = 0; i < packet.Length; i++) text.Append(packet[i].ToString("x2"));
            return text.ToString();
        }

        private static void Pass(string name)
        {
            checks++;
            Console.WriteLine("PASS " + name);
        }

        private static void Fail(string name)
        {
            failures.Add(name);
        }

        private static int Main()
        {
            bool legacy = AllocA1Pilot.Legacy(AllocA1Pilot.PlayerShotWireBit);
            Console.WriteLine("MODE " + (legacy ? "legacy" : "new"));
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            plugin.PrepareLocalPlayerShotOwner();
            uint expectedSequence = 0;

            // 1) count=1..20 的完整包：逐字段对照固定输入的期望字节（独立于产品的两条写入路径，
            //    期望值由夹具用 BitConverter 计算）。同时打印整包十六进制供脚本做旧/新逐字节比较。
            for (int count = 1; count <= 20; count++)
            {
                List<PlayerShot> shots = plugin.BuildShots(count);
                uint sourceMillis = 0x0B0C0D0Eu + (uint)(count * 0x00010101);
                byte[] packet = plugin.BuildPlayerShotPacket(shots, 0, count, sourceMillis);
                expectedSequence++;
                if (packet == null)
                {
                    Fail("w1-null count=" + count);
                    continue;
                }
                bool ok = packet.Length == PlayerShotHeaderSize + count * PlayerShotRecordSize;
                ok &= BitConverter.ToUInt32(packet, 0) == Magic;
                ok &= packet[4] == MsgPlayerShots;
                ok &= packet[5] == 3;
                ok &= packet[6] == count;
                ok &= packet[7] == ProtocolRevision;
                ok &= BitConverter.ToUInt32(packet, 8) == expectedSequence;
                ok &= BitConverter.ToInt32(packet, 12) == 2;
                ok &= BitConverter.ToUInt32(packet, 16) == 0xDEADBEEFu;
                ok &= BitConverter.ToUInt32(packet, 20) == sourceMillis;
                for (int i = 0; i < count; i++)
                {
                    int o = PlayerShotHeaderSize + i * PlayerShotRecordSize;
                    PlayerShot shot = shots[i];
                    NetworkProjectile frame = shot.frame;
                    ok &= BitConverter.ToUInt32(packet, o) == frame.id;
                    ok &= BitConverter.ToUInt16(packet, o + 4) == frame.template;
                    ok &= packet[o + 6] == frame.module;
                    ok &= packet[o + 7] == frame.variant;
                    ok &= packet[o + 8] == frame.kind;
                    ok &= packet[o + 9] == frame.flags;
                    ok &= BitConverter.ToUInt16(packet, o + 10) == frame.spriteId;
                    ok &= SameBits(packet, o + 12, frame.position.x);
                    ok &= SameBits(packet, o + 16, frame.position.y);
                    ok &= SameBits(packet, o + 20, frame.position.z);
                    ok &= SameBits(packet, o + 24, frame.velocity.x);
                    ok &= SameBits(packet, o + 28, frame.velocity.y);
                    ok &= SameBits(packet, o + 32, frame.angle);
                    ok &= SameBits(packet, o + 36, frame.scale.x);
                    ok &= SameBits(packet, o + 40, frame.scale.y);
                    ok &= SameBits(packet, o + 44, shot.height);
                    ok &= packet[o + 48] == shot.color.r && packet[o + 49] == shot.color.g
                        && packet[o + 50] == shot.color.b && packet[o + 51] == shot.color.a;
                }
                if (!ok)
                {
                    Fail("w1-layout count=" + count);
                    continue;
                }
                Console.WriteLine("BYTES count=" + count + " hex=" + Hex(packet));
                Pass("w1-bytes count=" + count);
            }

            // 2) 边界值：负 floor 的 int→uint 补码往返、sourceMillis=uint.MaxValue。
            plugin.localPlayerShotOwner.floor = -3;
            byte[] negative = plugin.BuildPlayerShotHeader(MsgPlayerShots, 1, PlayerShotRecordSize, uint.MaxValue);
            bool neg = negative != null && negative.Length == PlayerShotHeaderSize + PlayerShotRecordSize
                && BitConverter.ToInt32(negative, 12) == -3
                && BitConverter.ToUInt32(negative, 16) == 0xDEADBEEFu
                && BitConverter.ToUInt32(negative, 20) == uint.MaxValue;
            plugin.localPlayerShotOwner.floor = 2;
            if (!neg) Fail("w1-negative-floor");
            else
            {
                Console.WriteLine("BYTES negfloor hex=" + Hex(negative));
                Pass("w1-negative-floor");
            }

            // 3) 分配：total=产品调用总分配；packetOnly=同尺寸 byte[] 单独分配；fill=两者之差
            //    （新路径的记录填充应精确为 0B/次，旧路径的临时数组计入 fill）。
            MethodInfo counter = typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes);
            Func<long> bytes = counter == null
                ? null
                : (Func<long>)Delegate.CreateDelegate(typeof(Func<long>), counter);
            if (bytes == null)
            {
                Fail("w1-alloc-counter-unavailable");
            }
            else
            {
                const int warmup = 100;
                const int iterations = 1000;
                for (int count = 1; count <= 20; count++)
                {
                    List<PlayerShot> shots = plugin.BuildShots(count);
                    for (int i = 0; i < warmup; i++)
                    {
                        packetSink = plugin.BuildPlayerShotPacket(shots, 0, count, 7u);
                        lengthSink += packetSink.Length;
                    }
                    long before = bytes();
                    for (int i = 0; i < iterations; i++)
                    {
                        packetSink = plugin.BuildPlayerShotPacket(shots, 0, count, 7u);
                        lengthSink += packetSink.Length;
                    }
                    long total = bytes() - before;
                    for (int i = 0; i < warmup; i++)
                    {
                        packetSink = new byte[PlayerShotHeaderSize + count * PlayerShotRecordSize];
                        lengthSink += packetSink.Length;
                    }
                    long packetBefore = bytes();
                    for (int i = 0; i < iterations; i++)
                    {
                        packetSink = new byte[PlayerShotHeaderSize + count * PlayerShotRecordSize];
                        lengthSink += packetSink.Length;
                    }
                    long packetOnly = bytes() - packetBefore;
                    if (total % iterations != 0 || packetOnly % iterations != 0)
                    {
                        Fail("w1-alloc-divisibility count=" + count);
                        continue;
                    }
                    long fill = (total - packetOnly) / iterations;
                    Console.WriteLine("ALLOC count=" + count + " total=" + (total / iterations)
                        + " packetOnly=" + (packetOnly / iterations) + " fill=" + fill);
                    Pass("w1-alloc count=" + count);
                }
            }

            foreach (string failure in failures) Console.WriteLine("FAIL " + failure);
            Console.WriteLine("ALLOC-A1-PILOT checks=" + checks + " failures=" + failures.Count
                + " mode=" + (legacy ? "legacy" : "new"));
            return failures.Count == 0 ? 0 : 1;
        }
    }
}
