using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    // #370：通用「敌人死亡附属物」事实通道（加法型，主机 → 全体，Event/ReliableNoGap）。
    //
    // 原生死亡链在 `HealthHaver.OnPreDeath` 上挂了两类**附属物**：`HelmetController` 把头盔
    // （`helmetEffect` 预制体）以 `finalDamageDirection.normalized * helmetForce` 甩出，其它
    // `OnPreDeath` 组件（`ExplosionDebrisLauncher`、`SpawnShardsArbitrary` 一类）也各自甩出
    // `DebrisObject`。这些对象在客机副本上不会出现：副本的 MonoBehaviour 全关，死亡表现由
    // `ReplayEnemyDeathVisuals` 自己重放，它只放死亡剪辑/尸体，不含附属物。
    //
    // 本通道只携带**事实**：哪一具（线上 id）、哪一类附属物、索引、量化触发力、量化位置、主机帧。
    // 线上不携带对象引用、不携带预制体；接收端按本端同一具尸体的 prefab 重新取组件并调用原生
    // `SpawnManager.SpawnDebris` + `DebrisObject.Trigger`（不跑伤害/物理权威，不新增死亡判定）。
    //
    // 布局（真源就是本文件，tests/EnemyDeathDropWireTests.cs 离线复算）：
    //   头 8B：[0..3] magic | [4] 0xD3 | [5] count（1..MaxRecords）| [6] revision | [7] 保留 0
    //   记录 32B：id u16@0 | kind u8@2 | index u8@3 | forceX/forceY i16@4/6（×100）
    //            | spawnX/spawnY i16@8/10（×16）| height u16@12（×1000，DebrisObject.Trigger 的第二参）
    //            | spin i16@14（×100，角度速度修饰）| forceZ i16@16（×100）| additionalHeightBoost i16@18（×1000）
    //            | hostFrame u32@20 | hostUtcMs u32@24 | nameHash u32@28
    // 索引的含义按 kind 分开：头盔是 HelmetController 在 GetComponentsInChildren 里的位置，其余是该敌人
    // 摊平后的 debrisSources 下标。两端用同一个枚举函数算，nameHash 是第二道闸。
    // 逐死亡有界：PerDeathMax=8 / 每包 ChunkMax=8 / 待重放 PendingMax=128。
    // kind：0 = 头盔脱落，1 = 通用死亡附属物，2 = 枪龙骨屑。三种编号互斥。
    // 反量化后的高度/旋转/垂直力及额外高度速度使用记录中的实际采样，按kind回放，不猜本端默认值。
    public static class EnemyDeathDropWire
    {
        public const byte Message = 0xD3;
        public const int HeaderSize = 8;
        public const int RecordSize = 32;
        public const int MaxRecords = (WireProtocol.MaxInnerPayload - HeaderSize) / RecordSize;
        public const int PerDeathMax = 8;
        public const int ChunkMax = 8;
        public const int PendingMax = 128;
        public const float ForceUnits = 100f;
        public const float SpawnUnits = 16f;
        public const float HeightUnits = 1000f;
        public const float SpinUnits = 100f;

        public const byte KindHelmet = 0;
        public const byte KindDebris = 1;
        // #318/dragun-spawnbones-debris：Dragun 的骨屑由 `DraGunDeathController.SpawnBones` 自己投放，
        // 既不经过 `HelmetController` 也不经过 `ExplosionDebrisLauncher`。第三类复用同一条记录：
        // index = 死亡控制器上 finger/neck/skull 三个序列化字段的下标，nameHash 照旧是预制体名。
        public const byte KindSpawnBones = 2;
        // 保留公开位掩码；它也覆盖未定义的 3，不能用来判定类型。
        public const byte KindMask = KindHelmet | KindDebris | KindSpawnBones;

        private static bool IsValidKind(byte kind)
        {
            return kind == KindHelmet || kind == KindDebris || kind == KindSpawnBones;
        }

        public struct Record
        {
            public ushort id;
            public byte kind;
            public byte index;
            public short forceX;
            public short forceY;
            public short spawnX;
            public short spawnY;
            public ushort height;
            public short spin;
            public short forceZ;              // 新增16位，量化×100
            public short additionalHeightBoost; // 新增16位，量化×1000
            public uint hostFrame;
            public uint hostUtcMs;
            public uint nameHash;
        }

        // 预制体名的身份（FNV-1a，32 位）。0 是保留值（空名），所以空名一律不匹配。
        public static uint NameHash(string name)
        {
            if (String.IsNullOrEmpty(name)) return 0u;
            uint hash = 2166136261u;
            for (int i = 0; i < name.Length; i++)
            {
                hash ^= name[i];
                hash *= 16777619u;
            }
            return hash == 0u ? 1u : hash;
        }

        public static short QuantizeForce(float value)
        {
            if (Single.IsNaN(value)) return 0;
            return (short)Math.Max(-32000f, Math.Min(32000f, (float)Math.Round(value * ForceUnits)));
        }

        public static short QuantizeSpawn(float value)
        {
            if (Single.IsNaN(value)) return 0;
            return (short)Math.Max(-32000f, Math.Min(32000f, (float)Math.Round(value * SpawnUnits)));
        }

        public static ushort QuantizeHeight(float value)
        {
            if (Single.IsNaN(value) || value < 0f) return 0;
            if (value > 60f) return 60000;
            return (ushort)Math.Max(0, Math.Min(60000, (int)Math.Round(value * HeightUnits)));
        }

        public static short QuantizeAdditionalHeightBoost(float value)
        {
            if (Single.IsNaN(value)) return 0;
            return (short)Math.Max(-32000f, Math.Min(32000f, (float)Math.Round(value * HeightUnits)));
        }

        public static short QuantizeSpin(float value)
        {
            if (Single.IsNaN(value)) return 0;
            return (short)Math.Max(-32000f, Math.Min(32000f, (float)Math.Round(value * SpinUnits)));
        }

        public static float ForceOf(short quantised) { return quantised / ForceUnits; }
        public static float SpawnOf(short quantised) { return quantised / SpawnUnits; }
        public static float HeightOf(ushort quantised) { return quantised / HeightUnits; }
        public static float AdditionalHeightBoostOf(short quantised) { return quantised / HeightUnits; }
        public static float SpinOf(short quantised) { return quantised / SpinUnits; }

        public static byte[] Build(byte revision, Record[] records, int start, int count)
        {
            return BuildBatch(revision, records, start, count);
        }

        internal static byte[] BuildBatch(byte revision, IList<Record> records, int start, int count)
        {
            if (records == null) return null;
            if (count <= 0 || count > MaxRecords) return null;
            if (start < 0 || start > records.Count - count) return null;
            byte[] packet = new byte[HeaderSize + RecordSize * count];
            ProjectileWire.WriteUInt32(packet, 0, WireProtocol.Magic);
            packet[4] = Message;
            packet[5] = (byte)count;
            packet[6] = revision;
            packet[7] = 0;
            for (int i = 0; i < count; i++)
            {
                Record record = records[start + i];
                if (!IsValidKind(record.kind)) return null;
                int off = HeaderSize + i * RecordSize;
                ProjectileWire.WriteUInt16(packet, off, record.id);
                packet[off + 2] = record.kind;
                packet[off + 3] = record.index;
                ProjectileWire.WriteUInt16(packet, off + 4, unchecked((ushort)record.forceX));
                ProjectileWire.WriteUInt16(packet, off + 6, unchecked((ushort)record.forceY));
                ProjectileWire.WriteUInt16(packet, off + 8, unchecked((ushort)record.spawnX));
                ProjectileWire.WriteUInt16(packet, off + 10, unchecked((ushort)record.spawnY));
                ProjectileWire.WriteUInt16(packet, off + 12, record.height);
                ProjectileWire.WriteUInt16(packet, off + 14, unchecked((ushort)record.spin));
                ProjectileWire.WriteUInt16(packet, off + 16, unchecked((ushort)record.forceZ));
                ProjectileWire.WriteUInt16(packet, off + 18, unchecked((ushort)record.additionalHeightBoost));
                ProjectileWire.WriteUInt32(packet, off + 20, record.hostFrame);
                ProjectileWire.WriteUInt32(packet, off + 24, record.hostUtcMs);
                ProjectileWire.WriteUInt32(packet, off + 28, record.nameHash);
            }
            return packet;
        }

        public static bool TryRead(byte[] data, int index, out Record record)
        {
            record = default(Record);
            if (data == null || index < 0) return false;
            if (data.Length < HeaderSize + RecordSize) return false;
            if (index >= data.Length || index >= data[5]) return false;
            int off = HeaderSize + index * RecordSize;
            if (off + RecordSize > data.Length) return false;
            record.id = BitConverter.ToUInt16(data, off + 0);
            record.kind = data[off + 2];
            record.index = data[off + 3];
            record.forceX = BitConverter.ToInt16(data, off + 4);
            record.forceY = BitConverter.ToInt16(data, off + 6);
            record.spawnX = BitConverter.ToInt16(data, off + 8);
            record.spawnY = BitConverter.ToInt16(data, off + 10);
            record.height = BitConverter.ToUInt16(data, off + 12);
            record.spin = BitConverter.ToInt16(data, off + 14);
            record.forceZ = BitConverter.ToInt16(data, off + 16);
            record.additionalHeightBoost = BitConverter.ToInt16(data, off + 18);
            record.hostFrame = BitConverter.ToUInt32(data, off + 20);
            record.hostUtcMs = BitConverter.ToUInt32(data, off + 24);
            record.nameHash = BitConverter.ToUInt32(data, off + 28);
            return true;
        }

        // 严格长度 + revision + 保留字节 0 + kind 白名单：截断的包绝不半解码成「某几个附属物」。
        public static bool Valid(byte[] data, byte revision)
        {
            return ValidRange(data, 0, data == null ? 0 : data.Length, revision);
        }

        internal static bool ValidRange(byte[] data, int packetOffset, int packetLength, byte revision)
        {
            if (data == null || packetLength < HeaderSize) return false;
            if (BitConverter.ToUInt32(data, packetOffset + 0) != WireProtocol.Magic) return false;
            if (data[packetOffset + 4] != Message) return false;
            if (data[packetOffset + 7] != 0) return false;
            int count = data[packetOffset + 5];
            if (count <= 0 || count > MaxRecords) return false;
            if (data[packetOffset + 6] != revision) return false;
            if (packetLength != HeaderSize + RecordSize * count) return false;
            for (int i = 0; i < count; i++)
            {
                int off = HeaderSize + i * RecordSize;
                if (!IsValidKind(data[packetOffset + off + 2])) return false;
                // 身份哈希是必填：没有它的记录等于「随便挑一个预制体」，不允许上线。
                if (BitConverter.ToUInt32(data, packetOffset + off + 28) == 0u) return false;
            }
            return true;
        }
    }
}
