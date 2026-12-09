// #643 血红围巾（ID 436 BlinkPassiveItem）的持续飘动网格。
//
// 原生 producer（`decompiled/BlinkPassiveItem.cs:27-77`）：
//   Pickup(player) { ... m_scarf = Instantiate(ScarfPrefab.gameObject).GetComponent<ScarfAttachmentDoer>();
//                   m_scarf.Initialize(player); }
// `ScarfAttachmentDoer.Initialize`（`decompiled/ScarfAttachmentDoer.cs:56-87`）建 20 个顶点的
// `m_mesh`、固定 54 个三角索引（9 段 × 6），并把 `MeshFilter`/`MeshRenderer` 挂在**另一个独立的**
// `new GameObject("balloon string")` 上（`:79-82`，与组件自己不是父子关系）；材质取该组件的
// 公有序列化字段 `ScarfMaterial`，来源是物品模板上的 `BlinkPassiveItem.ScarfPrefab`
// （`:82` 的 `m_mr.material = ScarfMaterial`），不是物品 GO 上的某个组件。
// `LateUpdate`（`:89-164`）每帧重写全部 20 个顶点（世界坐标，z = y + offset）、
// `RecalculateBounds` 与 `RecalculateNormals`，并每帧写 `m_mr.enabled` 与 `m_mr.gameObject.layer`
// （`:105-106`、`:117-120`）。
//
// 这些顶点由追踪/插值/正弦扰动决定，接收端无法重算，所以传**顶点本身**；拓扑（54 索引）、
// UV（恒零）与材质（模板上那份）在接收端本地复用，不上线：它们是固定的。
//
// 布局（真源就是本文件，`tests/ScarfMeshWireTests.cs` 离线复算）：
//   头 16B：[0..3] magic | [4] 0xDB | [5] count（**只有 0 或 20**）| [6] ownerSlot
//           | [7] revision | [8..9] itemId u16 LE | [10] flags（bit0 = 可见）| [11] layer
//           | [12..15] seq u32（发送端按槽位单调，接收端按槽位去重/拒乱序）
//   count = 20 时后面跟 20 × 12B：每个顶点 x f32 | y f32 | z f32（世界坐标，原样上线）。
//   count = 0 表示**这一槽位此刻没有围巾源**（没拿到物品 / m_scarf 已销毁 / 原生网格不是 20 顶点）：
//   它是可重复的缺席状态，不是一次性的 end，丢了下一拍照样补上，不留残影。
using System;
using System.Runtime.InteropServices;

namespace EtgMultiplayer
{
    public static class ScarfMeshWire
    {
        // 0xDB：0xD9 已让 #572 占用；0xDA 是 #642、0xD8 是 #640/#647，本票用 0xDB。
        public const byte Message = 0xDB;
        public const int HeaderSize = 16;
        public const int VertexSize = 12;
        public const int MaxOwnerSlot = 3;
        // 原生围巾顶点数固定 20（`ScarfAttachmentDoer.cs:62`）。
        public const int VertexCount = 20;
        // count = 0：这一槽位没有源（缺席状态）。
        public const int AbsentCount = 0;
        // 原生围巾所在的物品 id（#643，Bloodied Scarf / 资源名 Red Bandana）。
        public const int ItemId = 436;
        public const int MaxLayer = 31;
        public const byte FlagVisible = 0x01;
        public const byte KnownFlags = FlagVisible;
        public const int PacketSize = HeaderSize + VertexCount * VertexSize;

        [StructLayout(LayoutKind.Explicit)]
        private struct FloatBits
        {
            [FieldOffset(0)] public float Value;
            [FieldOffset(0)] public uint Bits;
        }

        private static void WriteUInt32(byte[] dst, int offset, uint value)
        {
            dst[offset] = (byte)value;
            dst[offset + 1] = (byte)(value >> 8);
            dst[offset + 2] = (byte)(value >> 16);
            dst[offset + 3] = (byte)(value >> 24);
        }

        private static void WriteSingle(byte[] dst, int offset, float value)
        {
            FloatBits fb = new FloatBits();
            fb.Value = value;
            WriteUInt32(dst, offset, fb.Bits);
        }

        public static bool Finite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        // count 只接受 0 或 20；vertices 只在 count = 20 时必填。
        public static byte[] Build(byte ownerSlot, ushort itemId, byte flags, byte layer, uint seq,
            float[] vertices, int count, byte revision)
        {
            if (ownerSlot > MaxOwnerSlot || itemId != ItemId || layer > MaxLayer || seq == 0u) return null;
            if ((flags & ~KnownFlags) != 0) return null;
            if (count != AbsentCount && count != VertexCount) return null;
            if (count == VertexCount && (vertices == null || vertices.Length < VertexCount * 3)) return null;
            byte[] data = new byte[HeaderSize + count * VertexSize];
            WriteUInt32(data, 0, WireProtocol.Magic);
            data[4] = Message;
            data[5] = (byte)count;
            data[6] = ownerSlot;
            data[7] = revision;
            data[8] = (byte)itemId;
            data[9] = (byte)(itemId >> 8);
            data[10] = flags;
            data[11] = layer;
            WriteUInt32(data, 12, seq);
            if (count == AbsentCount) return data;
            for (int i = 0; i < count; i++)
            {
                float x = vertices[i * 3], y = vertices[i * 3 + 1], z = vertices[i * 3 + 2];
                if (!Finite(x) || !Finite(y) || !Finite(z)) return null;
                int at = HeaderSize + i * VertexSize;
                WriteSingle(data, at, x);
                WriteSingle(data, at + 4, y);
                WriteSingle(data, at + 8, z);
            }
            return data;
        }

        // 网络边界检查形状与数值；内部处理器只解码已经通过这一关的包。
        public static bool Validate(byte[] data, byte revision)
        {
            return ValidateRange(data, 0, data == null ? 0 : data.Length, revision);
        }

        internal static bool ValidateRange(byte[] data, int packetOffset, int packetLength, byte revision)
        {
            if (data == null || packetLength < HeaderSize) return false;
            if (BitConverter.ToUInt32(data, packetOffset + 0) != WireProtocol.Magic || data[packetOffset + 4] != Message) return false;
            if (data[packetOffset + 7] != revision || data[packetOffset + 6] > MaxOwnerSlot) return false;
            int count = data[packetOffset + 5];
            if (count != AbsentCount && count != VertexCount) return false;
            if (packetLength != HeaderSize + count * VertexSize) return false;
            if ((data[packetOffset + 8] | (data[packetOffset + 9] << 8)) != ItemId) return false;
            if ((data[packetOffset + 10] & ~KnownFlags) != 0 || data[packetOffset + 11] > MaxLayer) return false;
            if (BitConverter.ToUInt32(data, packetOffset + 12) == 0u) return false;
            for (int i = 0; i < count * 3; i++)
                if (!Finite(BitConverter.ToSingle(data, packetOffset + HeaderSize + i * 4))) return false;
            return true;
        }

        public static void ReadValidated(byte[] data, out byte ownerSlot, out ushort itemId,
            out byte flags, out byte layer, out uint seq, out float[] vertices)
        {
            ownerSlot = data[6];
            itemId = (ushort)(data[8] | (data[9] << 8));
            flags = data[10];
            layer = data[11];
            seq = BitConverter.ToUInt32(data, 12);
            int count = data[5];
            vertices = count == AbsentCount ? null : new float[count * 3];
            for (int i = 0; i < count * 3; i++)
                vertices[i] = BitConverter.ToSingle(data, HeaderSize + i * 4);
        }

        // 独立codec调用者的边界入口；游戏处理器已有IsCompletePacket检查，不再调它。
        public static bool TryRead(byte[] data, byte revision, out byte ownerSlot, out ushort itemId,
            out byte flags, out byte layer, out uint seq, out float[] vertices)
        {
            ownerSlot = 0;
            itemId = 0;
            flags = 0;
            layer = 0;
            seq = 0u;
            vertices = null;
            if (!Validate(data, revision)) return false;
            ReadValidated(data, out ownerSlot, out itemId, out flags, out layer, out seq, out vertices);
            return true;
        }
    }
}
