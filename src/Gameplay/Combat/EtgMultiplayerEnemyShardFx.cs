using System;
using System.Collections.Generic;
using System.Text;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    // #205「Mouser：死亡：头盔脱落与碎片」的线上契约与权威/客机实现（**加法型**通道，
    // 主机 → 全体，Event/ReliableNoNagle；旧端在 IsCompletePacket/IsWorldPayload/策略表三处静默丢弃）。
    //
    // 为什么必须是一条新通道：0x1A `MsgEnemyDeath` 的死亡描述符（id/angle/cause/category/flags）
    // 不含"碎片簇/对象索引/触发力/触发位置"；0x10 根身体记录只是根 clip/frame，票面失败条明确
    // 禁止用 0x10 代证子物体相位。0x1B 只携带主机原生 SpawnShardsOnDeath.HandleShardSpawns
    // 实际产生的**事实**：enemy wireId + clusterIndex + objectIndex + 触发力（×100 量化）+
    // 触发位置（×16 量化）+ 主机帧/UTC；不携带对象引用，不收/不放伤害、物理或死亡权威。
    //
    // 布局（真源就是本文件，tests/EnemyShardFxWireTests.cs 离线复算）：
    //   [0..3] magic | [4] 0x1B | [5] 保留(=0) | [6] count | [7] ProtocolRevision
    //   记录 28B：id u16@0 | cluster u8@2 | object u8@3
    //            | forceX/Y/Z i16@4/6/20 | spawnX/Y i16@8/10 | hostFrame u32@12 | hostUtcMs u32@16
    //            | height u16@22 | additionalHeightBoost i16@24 | 保留 u16@26（=0）
    // 主机每次死亡受 PerDeathMax=16 / 每包 ChunkMax=16 / pending PendingMax=256 有界。
    // PerDeathMax 必须 ≥ 资源卡允许的最大一次死亡碎片数：Mimic 一族 Σmax=16（`shardClusters` 六个簇
    // 各 1..4），原值 8 会在主机侧就截断掉第 9 条以后，客机看到的分明比原生少（#370 native-370f
    // 实测 fresh=13 captured=8）。上限取 16 与单包上限一致，一次死亡的事实正好一包发完。
    // 客机按 record 重放：记录实际高度/额外高度速度，以同一 prefab 的原生 SpawnDebris + Trigger
    // （rotationMultiplier/inertialMass）还原，簇/对象索引必须命中本端资源卡。
    public partial class EtgMultiplayerPlugin
    {
        private const byte MsgEnemyShardBurst = 0x1B;
        private const int EnemyShardBurstHeaderSize = 8;
        private const int EnemyShardBurstRecordSize = 28;
        private const int EnemyShardBurstMaxRecords =
            (WireProtocol.MaxInnerPayload - EnemyShardBurstHeaderSize) / EnemyShardBurstRecordSize;
        private const int EnemyShardBurstPerDeathMax = 64;
        private const int EnemyShardBurstChunkMax = 16;
        private const int EnemyShardBurstPendingMax = 256;
        private const float EnemyShardBurstForceUnits = 100f;
        private const float EnemyShardBurstSpawnUnits = 16f;
        private const int EnemyShardBurstDeathOwnerMax = 512;

        private sealed class EnemyShardBurstRecord
        {
            public ushort id;
            public byte cluster;
            public byte objectIndex;
            public short forceX;
            public short forceY;
            public short forceZ;
            public short spawnX;
            public short spawnY;
            public ushort height;
            public short additionalHeightBoost;
            public uint hostFrame;
            public uint hostUtcMs;
            public float expiresAt; // Client pending queue only; not on the wire.
        }

        private const int ShardPrefabFlatClusterCacheCap = 256;
        private static readonly List<SpawnShardsOnDeath> shardComponentScratch = new List<SpawnShardsOnDeath>(8);
        private readonly Dictionary<int, ShardCluster[]> shardPrefabFlatClusters = new Dictionary<int, ShardCluster[]>();
        private readonly Dictionary<int, ushort> shardDeathWireIds = new Dictionary<int, ushort>();
        private readonly HashSet<int> shardCaptureBeforeIds = new HashSet<int>();
        private readonly List<EnemyShardBurstRecord> shardBurstBatch = new List<EnemyShardBurstRecord>();
        private sealed class EnemyShardFxState
        {
            public readonly List<EnemyShardBurstRecord> shardBurstPending = new List<EnemyShardBurstRecord>();
            public EnemyShardBurstRecord shardBurstScratch = new EnemyShardBurstRecord();
            public int shardReplayFrameMax;
            public long shardBurstLogLines;
            public bool shardHookLogged;
            public int shardTraceLines;
        }

        private readonly EnemyShardFxState enemyShardFxState = new EnemyShardFxState();
        private SpawnShardsOnDeath shardCaptureOwner;
        private bool shardCaptureActive;
        private long shardBurstsCaptured, shardRecordsSent, shardRecordsReceived;
        private long shardReplays, shardReplayMissing, shardDropped, shardInvalid;
        // #370 逐项判据的只读证据出口：`ETGM_SHARD_TRACE=1` 时每条碎片事实打一行
        // 「哪一具 / 第几个簇 / 第几个对象 / 同机毫秒」。默认关闭，不改变捕获、发送与重放行为。
        private long shardCapTruncated;
        private static int shardTraceMode = -1;

        private bool CanTraceShard()
        {
            if (shardTraceMode < 0)
            {
                string value = null;
                try { value = Environment.GetEnvironmentVariable("ETGM_SHARD_TRACE"); }
                catch (Exception) { value = null; }
                shardTraceMode = value == "1" ? 1 : 0;
            }
            return shardTraceMode == 1 && enemyShardFxState.shardTraceLines < 4096;
        }

        private void ShardTrace(string line)
        {
            enemyShardFxState.shardTraceLines++;
            LogBoth("[shard] " + line);
        }

        private static uint ShardClock() { return unchecked((uint)Environment.TickCount); }

        private string ShardGuidFor(ushort wireId)
        {
            EnemyState state;
            if (enemyStates.TryGetValue(wireId, out state) && state != null
                && !String.IsNullOrEmpty(state.guid)) return state.guid;
            string guid = DeadEnemyGuid(wireId);
            return String.IsNullOrEmpty(guid) ? "-" : guid;
        }

        private static short QuantizeShardForce(float value)
        {
            if (Single.IsNaN(value)) return 0;
            return (short)Math.Max(-32000f, Math.Min(32000f,
                (float)Math.Round(value * EnemyShardBurstForceUnits)));
        }

        private static short QuantizeShardSpawn(float value)
        {
            if (Single.IsNaN(value)) return 0;
            return (short)Math.Max(-32000f, Math.Min(32000f,
                (float)Math.Round(value * EnemyShardBurstSpawnUnits)));
        }

        private static byte[] BuildEnemyShardBurstPacket(byte revision,
            List<EnemyShardBurstRecord> records, int start, int count)
        {
            if (records == null) return null;
            if (count <= 0 || count > EnemyShardBurstMaxRecords) return null;
            if (start < 0 || start + count > records.Count) return null;
            byte[] packet = new byte[EnemyShardBurstHeaderSize + EnemyShardBurstRecordSize * count];
            ProjectileWire.WriteUInt32(packet, 0, WireProtocol.Magic);
            packet[4] = MsgEnemyShardBurst;
            packet[5] = 0;
            packet[6] = (byte)count;
            packet[7] = revision;
            for (int i = 0; i < count; i++)
            {
                int off = EnemyShardBurstHeaderSize + i * EnemyShardBurstRecordSize;
                EnemyShardBurstRecord record = records[start + i];
                if (record == null) return null;
                ProjectileWire.WriteUInt16(packet, off, record.id);
                packet[off + 2] = record.cluster;
                packet[off + 3] = record.objectIndex;
                ProjectileWire.WriteUInt16(packet, off + 4, unchecked((ushort)record.forceX));
                ProjectileWire.WriteUInt16(packet, off + 6, unchecked((ushort)record.forceY));
                ProjectileWire.WriteUInt16(packet, off + 8, unchecked((ushort)record.spawnX));
                ProjectileWire.WriteUInt16(packet, off + 10, unchecked((ushort)record.spawnY));
                ProjectileWire.WriteUInt32(packet, off + 12, record.hostFrame);
                ProjectileWire.WriteUInt32(packet, off + 16, record.hostUtcMs);
                ProjectileWire.WriteUInt16(packet, off + 20, unchecked((ushort)record.forceZ));
                ProjectileWire.WriteUInt16(packet, off + 22, record.height);
                ProjectileWire.WriteUInt16(packet, off + 24, unchecked((ushort)record.additionalHeightBoost));
            }
            return packet;
        }

        private static bool ReadEnemyShardBurstRecord(byte[] data, int index,
            EnemyShardBurstRecord record)
        {
            if (data == null || record == null || index < 0) return false;
            int off = EnemyShardBurstHeaderSize + index * EnemyShardBurstRecordSize;
            if (off + EnemyShardBurstRecordSize > data.Length) return false;
            record.id = BitConverter.ToUInt16(data, off + 0);
            record.cluster = data[off + 2];
            record.objectIndex = data[off + 3];
            record.forceX = BitConverter.ToInt16(data, off + 4);
            record.forceY = BitConverter.ToInt16(data, off + 6);
            record.forceZ = BitConverter.ToInt16(data, off + 20);
            record.height = BitConverter.ToUInt16(data, off + 22);
            record.additionalHeightBoost = BitConverter.ToInt16(data, off + 24);
            record.spawnX = BitConverter.ToInt16(data, off + 8);
            record.spawnY = BitConverter.ToInt16(data, off + 10);
            record.hostFrame = BitConverter.ToUInt32(data, off + 12);
            record.hostUtcMs = BitConverter.ToUInt32(data, off + 16);
            return true;
        }

        private static bool ValidateEnemyShardBurst(byte[] data, byte revision, int start = 0, int packetLength = -1)
        {
            if (packetLength < 0) packetLength = data == null ? 0 : data.Length;
            if (data == null || packetLength < EnemyShardBurstHeaderSize) return false;
            if (BitConverter.ToUInt32(data, start) != WireProtocol.Magic) return false;
            if (data[start + 4] != MsgEnemyShardBurst) return false;
            if (data[start + 5] != 0) return false;
            int count = data[start + 6];
            if (count <= 0 || count > EnemyShardBurstMaxRecords) return false;
            if (data[start + 7] != revision) return false;
            if (packetLength != EnemyShardBurstHeaderSize + EnemyShardBurstRecordSize * count) return false;
            for (int i = 0; i < count; i++)
            {
                int off = EnemyShardBurstHeaderSize + i * EnemyShardBurstRecordSize;
                // 新尾部是有效数据；仅最后两字节继续保留为零。
                if (BitConverter.ToUInt16(data, start + off + 26) != 0u) return false;
            }
            return true;
        }

        internal void NoteDeathShardOwner(int deathInstance, ushort wireId)
        {
            if (!hosting || deathInstance == 0) return;
            if (shardDeathWireIds.Count >= EnemyShardBurstDeathOwnerMax)
            {
                shardDeathWireIds.Clear();
            }
            shardDeathWireIds[deathInstance] = wireId;
        }

        private static AIActor ShardOwnerActor(SpawnShardsOnDeath owner)
        {
            if (owner == null) return null;
            AIActor actor = null;
            try { actor = owner.aiActor; } catch (Exception) { actor = null; }
            if (actor != null) return actor;
            try
            {
                Transform cursor = owner.transform;
                while (cursor != null)
                {
                    actor = cursor.GetComponent<AIActor>();
                    if (actor != null) return actor;
                    cursor = cursor.parent;
                }
            }
            catch (Exception) { actor = null; }
            return actor;
        }

        internal static int FlattenShardClusterOffset(int[] componentClusterCounts, int ownerComponentIndex)
        {
            if (componentClusterCounts == null || ownerComponentIndex < 0
                || ownerComponentIndex >= componentClusterCounts.Length) return -1;
            int offset = 0;
            for (int i = 0; i < ownerComponentIndex; i++)
            {
                int count = componentClusterCounts[i];
                if (count > 0) offset += count;
            }
            return offset;
        }

        internal static bool ResolveFlattenedShardClusterIndex(int[] componentClusterCounts, int flatClusterIndex,
            out int componentIndex, out int localClusterIndex)
        {
            componentIndex = -1;
            localClusterIndex = -1;
            if (componentClusterCounts == null || flatClusterIndex < 0) return false;
            int offset = 0;
            for (int i = 0; i < componentClusterCounts.Length; i++)
            {
                int count = componentClusterCounts[i];
                if (count <= 0) continue;
                if (flatClusterIndex < offset + count)
                {
                    componentIndex = i;
                    localClusterIndex = flatClusterIndex - offset;
                    return true;
                }
                offset += count;
            }
            return false;
        }

        private static int ShardClusterOffsetFor(SpawnShardsOnDeath owner)
        {
            if (owner == null) return -1;
            AIActor actor = ShardOwnerActor(owner);
            if (actor == null || actor.gameObject == null) return -1;
            shardComponentScratch.Clear();
            actor.gameObject.GetComponentsInChildren<SpawnShardsOnDeath>(true, shardComponentScratch);
            int offset = 0;
            int found = -1;
            for (int i = 0; i < shardComponentScratch.Count; i++)
            {
                SpawnShardsOnDeath candidate = shardComponentScratch[i];
                if (ReferenceEquals(candidate, owner)) { found = offset; break; }
                if (candidate != null && candidate.shardClusters != null)
                    offset += candidate.shardClusters.Length;
            }
            shardComponentScratch.Clear();
            return found;
        }

        private ShardCluster ResolveFlattenedShardCluster(AIActor prefab, byte flatCluster)
        {
            if (prefab == null || prefab.gameObject == null) return null;
            int prefabId = prefab.gameObject.GetInstanceID();
            ShardCluster[] flat;
            if (!shardPrefabFlatClusters.TryGetValue(prefabId, out flat))
            {
                shardComponentScratch.Clear();
                prefab.gameObject.GetComponentsInChildren<SpawnShardsOnDeath>(true, shardComponentScratch);
                int total = 0;
                for (int i = 0; i < shardComponentScratch.Count; i++)
                {
                    SpawnShardsOnDeath shards = shardComponentScratch[i];
                    if (shards != null && shards.shardClusters != null)
                        total += shards.shardClusters.Length;
                }
                flat = total > 0 ? new ShardCluster[total] : new ShardCluster[0];
                int write = 0;
                for (int i = 0; i < shardComponentScratch.Count; i++)
                {
                    SpawnShardsOnDeath shards = shardComponentScratch[i];
                    if (shards == null || shards.shardClusters == null) continue;
                    for (int c = 0; c < shards.shardClusters.Length; c++)
                        flat[write++] = shards.shardClusters[c];
                }
                shardComponentScratch.Clear();
                if (shardPrefabFlatClusters.Count >= ShardPrefabFlatClusterCacheCap)
                    shardPrefabFlatClusters.Clear();
                shardPrefabFlatClusters[prefabId] = flat;
            }
            return flatCluster < flat.Length ? flat[flatCluster] : null;
        }

        private int ShardWireIdFor(SpawnShardsOnDeath owner)
        {
            if (owner == null) return -1;
            AIActor actor = ShardOwnerActor(owner);
            if (actor == null || actor.gameObject == null) return -1;
            int instance = actor.gameObject.GetInstanceID();
            ushort wireId;
            if (shardDeathWireIds.TryGetValue(instance, out wireId)) return wireId;
            int resolved = EnemyIdForActor(actor);
            return resolved >= 0 && resolved <= UInt16.MaxValue ? resolved : -1;
        }

        public static void ShardSpawnPrefix(SpawnShardsOnDeath __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.hosting || __instance == null) return;
            plugin.shardCaptureOwner = __instance;
            plugin.shardCaptureActive = true;
            plugin.shardCaptureBeforeIds.Clear();
            List<DebrisObject> all = StaticReferenceManager.AllDebris;
            if (all == null) return;
            for (int i = 0; i < all.Count; i++)
                if (all[i] != null && all[i].gameObject != null)
                    plugin.shardCaptureBeforeIds.Add(all[i].gameObject.GetInstanceID());
        }

        public static void ShardSpawnPostfix(SpawnShardsOnDeath __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.shardCaptureActive || plugin.shardCaptureOwner == null) return;
            if (!ReferenceEquals(plugin.shardCaptureOwner, __instance))
            {
                plugin.shardCaptureActive = false;
                return;
            }
            plugin.shardCaptureActive = false;
            int wireId = plugin.ShardWireIdFor(__instance);
            if (wireId < 0) return;
            int clusterOffset = ShardClusterOffsetFor(__instance);
            if (clusterOffset < 0) return;
            int clusterCount = __instance.shardClusters == null ? 0 : __instance.shardClusters.Length;
            List<DebrisObject> all = StaticReferenceManager.AllDebris;
            if (all == null) return;
            int captured = 0;
            // 上限仍存在（每次死亡 64 条、单包 16 条分块发送），但必须盖住资源卡允许的最大值。真的截断时，
            // 客机拿到的碎片就比原生少，而「少了几条」在汇总计数里看不出来；这里只读地数出被截断的条数，
            // 让判据能回答「资源卡说 10 条、客机画了 8 条」这类差。
            int fresh = 0;
            for (int i = 0; i < all.Count; i++)
            {
                DebrisObject debris = all[i];
                if (debris == null || debris.gameObject == null) continue;
                if (plugin.shardCaptureBeforeIds.Contains(debris.gameObject.GetInstanceID())) continue;
                byte clusterIndex;
                byte objectIndex;
                if (!plugin.ResolveShardSlot(__instance, debris, clusterCount, clusterOffset,
                    out clusterIndex, out objectIndex)) continue;
                fresh++;
                if (captured >= EnemyShardBurstPerDeathMax) continue;
                Vector3 force = plugin.ShardTriggerForce(debris);
                Vector3 position = debris.transform.position;
                EnemyShardBurstRecord record = new EnemyShardBurstRecord();
                record.id = (ushort)wireId;
                record.cluster = clusterIndex;
                record.objectIndex = objectIndex;
                record.forceX = QuantizeShardForce(force.x);
                record.forceY = QuantizeShardForce(force.y);
                record.forceZ = QuantizeShardForce(force.z);
                record.height = EnemyDeathDropWire.QuantizeHeight(StartingHeightOf(debris));
                record.additionalHeightBoost = EnemyDeathDropWire.QuantizeAdditionalHeightBoost(debris.additionalHeightBoost);
                record.spawnX = QuantizeShardSpawn(position.x);
                record.spawnY = QuantizeShardSpawn(position.y);
                record.hostFrame = (uint)Time.frameCount;
                record.hostUtcMs = (uint)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0,
                    DateTimeKind.Utc)).TotalMilliseconds;
                plugin.CaptureShardRecord(record);
                plugin.shardBurstsCaptured++;
                captured++;
            }
            if (fresh > captured)
            {
                plugin.shardCapTruncated += fresh - captured;
                if (plugin.CanTraceShard())
                    plugin.ShardTrace("truncated id=" + wireId + " guid=" + plugin.ShardGuidFor((ushort)wireId)
                        + " fresh=" + fresh + " captured=" + captured + " cap=" + EnemyShardBurstPerDeathMax
                        + " tc=" + ShardClock());
            }
            if (captured > 0) plugin.FlushShardBurstBatch();
            plugin.LogShardCaptureOnce(captured);
        }

        private void CaptureShardRecord(EnemyShardBurstRecord record)
        {
            if (CanTraceShard())
                ShardTrace("tx id=" + record.id + " guid=" + ShardGuidFor(record.id)
                    + " cluster=" + record.cluster + " object=" + record.objectIndex
                    + " hframe=" + record.hostFrame + " tc=" + ShardClock());
            shardBurstBatch.Add(record);
            if (shardBurstBatch.Count >= EnemyShardBurstChunkMax) FlushShardBurstBatch();
        }

        private void FlushShardBurstBatch()
        {
            if (shardBurstBatch.Count == 0) return;
            int start = 0;
            while (start < shardBurstBatch.Count)
            {
                int count = Math.Min(EnemyShardBurstChunkMax, shardBurstBatch.Count - start);
                if (count > EnemyShardBurstMaxRecords) count = EnemyShardBurstMaxRecords;
                byte[] packet = BuildEnemyShardBurstPacket(ProtocolRevision, shardBurstBatch, start, count);
                if (packet == null) break;
                if (!BroadcastWorldPacket(packet))
                {
                    shardDropped += shardBurstBatch.Count - start;
                    shardBurstBatch.Clear();
                    return;
                }
                shardRecordsSent += count;
                start += count;
            }
            if (start > 0) shardBurstBatch.RemoveRange(0, Math.Min(start, shardBurstBatch.Count));
        }

        private void LogShardCaptureOnce(int captured)
        {
            if (enemyShardFxState.shardHookLogged) return;
            enemyShardFxState.shardHookLogged = true;
            LogBoth("SHARD-FX capture first wireId=" + ShardWireIdFor(shardCaptureOwner)
                + " newDebris=" + captured
                + " clusters=" + (shardCaptureOwner == null || shardCaptureOwner.shardClusters == null
                    ? -1 : shardCaptureOwner.shardClusters.Length));
        }

        private bool ResolveShardSlot(SpawnShardsOnDeath owner, DebrisObject debris, int clusterCount,
            int clusterOffset, out byte clusterIndex, out byte objectIndex)
        {
            clusterIndex = 0;
            objectIndex = 0;
            if (owner.shardClusters == null || clusterOffset < 0) return false;
            string debrisName = debris.gameObject.name;
            for (int c = 0; c < owner.shardClusters.Length; c++)
            {
                ShardCluster cluster = owner.shardClusters[c];
                if (cluster == null || cluster.clusterObjects == null) continue;
                int flatCluster = clusterOffset + c;
                if (flatCluster > Byte.MaxValue) continue;
                for (int o = 0; o < cluster.clusterObjects.Length; o++)
                {
                    DebrisObject prefab = cluster.clusterObjects[o];
                    if (prefab == null || prefab.gameObject == null) continue;
                    if (!String.Equals(prefab.gameObject.name + "(Clone)", debrisName, StringComparison.Ordinal)
                        && !debrisName.StartsWith(prefab.gameObject.name, StringComparison.Ordinal)) continue;
                    if (o > Byte.MaxValue) continue;
                    clusterIndex = (byte)flatCluster;
                    objectIndex = (byte)o;
                    return true;
                }
            }
            if (clusterCount == 1 && owner.shardClusters[0] != null
                && owner.shardClusters[0].clusterObjects != null
                && owner.shardClusters[0].clusterObjects.Length == 1
                && clusterOffset <= Byte.MaxValue)
            {
                clusterIndex = (byte)clusterOffset;
                objectIndex = 0;
                return true;
            }
            return false;
        }

        private Vector3 ShardTriggerForce(DebrisObject debris)
        {
            try
            {
                System.Reflection.FieldInfo velocityField = AccessTools.Field(typeof(DebrisObject), "m_velocity");
                if (velocityField == null) return Vector3.zero;
                Vector3 velocity = (Vector3)velocityField.GetValue(debris);
                return velocity * Mathf.Max(0.01f, debris.inertialMass);
            }
            catch (Exception) { return Vector3.zero; }
        }

        private void HandleEnemyShardBurst(byte[] data)
        {
            if (!IsClient) return;
            if (!ValidateEnemyShardBurst(data, ProtocolRevision))
            {
                shardInvalid++;
                return;
            }
            int count = data[6];
            for (int i = 0; i < count; i++)
            {
                EnemyShardBurstRecord record = enemyShardFxState.shardBurstScratch;
                if (!ReadEnemyShardBurstRecord(data, i, record))
                {
                    shardInvalid++;
                    continue;
                }
                shardRecordsReceived++;
                bool shardReplayed = ReplayShardRecord(record);
                if (CanTraceShard())
                    ShardTrace("rx id=" + record.id + " guid=" + ShardGuidFor(record.id)
                        + " cluster=" + record.cluster + " object=" + record.objectIndex
                        + " hframe=" + record.hostFrame + " ok=" + (shardReplayed ? 1 : 0)
                        + " pending=" + (shardReplayed ? 0 : 1) + " tc=" + ShardClock());
                if (!shardReplayed)
                {
                    if (enemyShardFxState.shardBurstPending.Count >= EnemyShardBurstPendingMax)
                    {
                        shardDropped++;
                        continue;
                    }
                    // The queue owns this decoded record until replay or expiry.
                    record.expiresAt = Time.unscaledTime + 6f;
                    enemyShardFxState.shardBurstPending.Add(record);
                    enemyShardFxState.shardBurstScratch = new EnemyShardBurstRecord();
                }
            }
        }

        // countMissing=false 是 pending 的重试路径：一条记录在实体到达前每帧都会重试，逐帧记 missing
        // 会把「一次没落地」膨胀成上万次（实机 meas 19,366）。只有首次尝试记一次。
        private bool ReplayShardRecord(EnemyShardBurstRecord record)
        {
            return ReplayShardRecord(record, true);
        }

        private bool ReplayShardRecord(EnemyShardBurstRecord record, bool countMissing)
        {
            int miss = countMissing ? 1 : 0;
            int replayStartFrame = Time.frameCount;
            AIActor prefab = ShardPrefabFor(record.id);
            if (prefab == null)
            {
                shardReplayMissing += miss;
                return false;
            }
            ShardCluster cluster = ResolveFlattenedShardCluster(prefab, record.cluster);
            if (cluster == null || cluster.clusterObjects == null
                || record.objectIndex >= cluster.clusterObjects.Length)
            {
                shardReplayMissing += miss;
                return false;
            }
            DebrisObject template = cluster.clusterObjects[record.objectIndex];
            if (template == null || template.gameObject == null)
            {
                shardReplayMissing += miss;
                return false;
            }
            Vector3 position = new Vector3(
                record.spawnX / EnemyShardBurstSpawnUnits,
                record.spawnY / EnemyShardBurstSpawnUnits, 0f);
            Vector3 force = new Vector3(
                record.forceX / EnemyShardBurstForceUnits,
                record.forceY / EnemyShardBurstForceUnits,
                record.forceZ / EnemyShardBurstForceUnits);
            GameObject spawned = SpawnManager.SpawnDebris(template.gameObject, position, Quaternion.identity);
            if (spawned == null)
            {
                shardReplayMissing += miss;
                return false;
            }
            DebrisObject debris = spawned.GetComponent<DebrisObject>();
            if (debris == null)
            {
                shardReplayMissing += miss;
                return false;
            }
            float height = record.height / EnemyDeathDropWire.HeightUnits;
            float angular = cluster.rotationMultiplier > 0f ? cluster.rotationMultiplier : 1f;
            debris.Trigger(force, height, angular);
            debris.additionalHeightBoost = record.additionalHeightBoost / EnemyDeathDropWire.HeightUnits;
            int replayDelayFrames = Time.frameCount - replayStartFrame;
            if (replayDelayFrames > enemyShardFxState.shardReplayFrameMax) enemyShardFxState.shardReplayFrameMax = replayDelayFrames;
            shardReplays++;
            return true;
        }

        private AIActor ShardPrefabFor(ushort wireId)
        {
            // #370 实机读到的缺陷（native-370d，客机 shardRecv 99 / shardReplay 46 / missing 19,366）：
            // 碎片事实与死亡终态是同一笔事务，终态先到就把 `enemyStates` 里的这一具删掉了
            // （`ParseDeathRecords` → `BuryEnemyId`），于是这里永远拿不到 guid，记录攒到 pending 过期为止，
            // 期间每帧重试还把 missing 记一遍。`deadEnemyGuids` 正是为这件事保留的身份：
            // 与 0x1A 的迟到描述符、迟到弹丸同一条记忆，只用 guid 解析本端 prefab，不复活实体。
            string guid = null;
            EnemyState state;
            if (enemyStates.TryGetValue(wireId, out state) && state != null) guid = state.guid;
            if (String.IsNullOrEmpty(guid)) guid = DeadEnemyGuid(wireId);
            if (String.IsNullOrEmpty(guid)) return null;
            try { return ResolveEnemyResourcePrefab(guid); }
            catch (Exception) { return null; }
        }

        private void TickEnemyShardFx()
        {
            if (enemyShardFxState.shardBurstPending.Count == 0) return;
            float now = Time.unscaledTime;
            for (int i = enemyShardFxState.shardBurstPending.Count - 1; i >= 0; i--)
            {
                EnemyShardBurstRecord pending = enemyShardFxState.shardBurstPending[i];
                if (pending == null) { enemyShardFxState.shardBurstPending.RemoveAt(i); continue; }
                if (now > pending.expiresAt)
                {
                    enemyShardFxState.shardBurstPending.RemoveAt(i);
                    shardDropped++;
                    continue;
                }
                if (ReplayShardRecord(pending, false))
                {
                    if (CanTraceShard())
                        ShardTrace("rx-late id=" + pending.id + " guid=" + ShardGuidFor(pending.id)
                            + " cluster=" + pending.cluster + " object=" + pending.objectIndex
                            + " hframe=" + pending.hostFrame + " ok=1 pending=0 tc=" + ShardClock());
                    enemyShardFxState.shardBurstPending.RemoveAt(i);
                }
            }
        }

        private void ClearEnemyShardFx()
        {
            shardCaptureActive = false;
            shardCaptureOwner = null;
            shardComponentScratch.Clear();
            shardPrefabFlatClusters.Clear();
            shardDeathWireIds.Clear();
            shardCaptureBeforeIds.Clear();
            shardBurstBatch.Clear();
            enemyShardFxState.shardBurstPending.Clear();
        }

        // 只读证据出口（供原生夹具发布 Axis A 的通道计数；不改变任何发送/接收行为）。
        public static long ShardFxBurstsCaptured { get { return Instance == null ? 0 : Instance.shardBurstsCaptured; } }
        public static long ShardFxRecordsSent { get { return Instance == null ? 0 : Instance.shardRecordsSent; } }
        public static long ShardFxRecordsReceived { get { return Instance == null ? 0 : Instance.shardRecordsReceived; } }
        public static long ShardFxReplays { get { return Instance == null ? 0 : Instance.shardReplays; } }
        public static long ShardFxReplayMissing { get { return Instance == null ? 0 : Instance.shardReplayMissing; } }
        public static long ShardFxDropped { get { return Instance == null ? 0 : Instance.shardDropped; } }
        public static int ShardFxReplayFrameMax { get { return Instance == null ? 0 : Instance.enemyShardFxState.shardReplayFrameMax; } }
        public static long ShardFxInvalid { get { return Instance == null ? 0 : Instance.shardInvalid; } }
        public static long ShardFxCapTruncated { get { return Instance == null ? 0 : Instance.shardCapTruncated; } }
        public static int ShardFxRecordSize { get { return EnemyShardBurstRecordSize; } }
        public static int ShardFxRecordMax { get { return EnemyShardBurstMaxRecords; } }
        public static int ShardFxHeaderSize { get { return EnemyShardBurstHeaderSize; } }

        private void LogEnemyShardFx()
        {
            if (enemyShardFxState.shardBurstLogLines >= 24) return;
            enemyShardFxState.shardBurstLogLines++;
            LogBoth("SHARD-FX captured=" + shardBurstsCaptured
                + " sent=" + shardRecordsSent
                + " recv=" + shardRecordsReceived
                + " replay=" + shardReplays
                + " missing=" + shardReplayMissing
                + " dropped=" + shardDropped
                + " invalid=" + shardInvalid);
        }
    }
}
