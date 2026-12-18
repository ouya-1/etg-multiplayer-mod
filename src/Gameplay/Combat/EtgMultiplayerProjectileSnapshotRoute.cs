using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    using NetworkProjectile = EtgMultiplayer.EtgMultiplayerPlugin.NetworkProjectile;

    internal static class ProjectileSnapshotRouter
    {
        private const int ProjectileHeaderSize = EtgMultiplayerPlugin.ProjectileHeaderSize;
        private const int ProjectileRecordSize = EtgMultiplayerPlugin.ProjectileRecordSize;

        // Packet state stays with the session. Only operations that need the plugin cross this boundary.
        internal interface IRuntime
        {
            void Seal(byte[] packet);
            void ProfileRecords(int count);
            float ArrivalTime();
            void RecordAnomaly();
            void RecordGap(byte kind);
            void RecordRelocation();
            void PruneLateCreates();
            bool IsChallengeTrap(ushort owner, byte kind);
            NetworkProjectile NewRecord();
            void AcceptSprite(NetworkProjectile state, ushort spriteId);
            void TraceBirth(uint id, uint key);
        }

        // #246：sourceMillis 由调用方在"采样 tick"取一次并传给本 tick 的所有分包（不得在 send 时
        // 重取）；包体一旦构建，源时刻随包保存，跨帧排队时不会改变。
        internal static byte[] BuildChunk(EtgMultiplayerProjectilesState projectilesState, List<NetworkProjectile> states,
            int start, int count, uint sourceMillis, int sourceOffset)
        {
            byte[] packet = ChunkScratch(projectilesState, count);
            ProjectileWire.WriteUInt32(packet, 0, WireProtocol.Magic);
            packet[4] = BirthGroupPolicy.MessageTypeProjectile;
            packet[5] = WireProtocol.Revision;   // #246：版本字节（原来恒 0 的保留位）
            packet[6] = (byte)count;
            packet[7] = 0x00; // 扫描、OFF、失败重发均复用组片缓冲，显式清标记。
            ProjectileWire.WriteUInt32(packet, 8, projectilesState.captureLedger.NextSequence());
            ProjectileWire.WriteUInt32(packet, sourceOffset, sourceMillis);
            for (int i = 0; i < count; i++)
            {
                NetworkProjectile state = states[start + i];
                state.sourceMillis = sourceMillis;
                WriteRecord(packet, ProjectileHeaderSize + i * ProjectileRecordSize, state);
            }
            int mask;
            int packedLength = ProjectileWire.GetPackedRecordsLength(packet, ProjectileHeaderSize, out mask);
            if (packedLength != 0)
            {
                int slot = packedLength / 4;
                byte[] packed = projectilesState.packedProjectileChunks[slot];
                if (packed == null) projectilesState.packedProjectileChunks[slot] = packed = new byte[packedLength];
                ProjectileWire.PackRecordsInto(packet, ProjectileHeaderSize, mask, packed);
                packet = packed;
            }
            return packet;
        }

        internal static byte[] ChunkScratch(EtgMultiplayerProjectilesState projectilesState, int count)
        {
            byte[] packet = projectilesState.projectileChunks[count];
            if (packet == null) projectilesState.projectileChunks[count] = packet = new byte[ProjectileHeaderSize + count * ProjectileRecordSize];
            return packet;
        }

        // #248：52B 记录编码（原 BroadcastProjectileChunk 循环内联体抽取）；发送帧批在抓取时刻
        // 用它写捕获快照，flush 只复制字节、不重读 state（保 #246 样本值=样本时刻语义）。
        internal static void WriteRecord(byte[] packet, int offset, NetworkProjectile state)
        {
            ProjectileWire.WriteUInt32(packet, offset, state.id);
            ProjectileWire.WriteUInt16(packet, offset + 4, (ushort)state.owner);
            packet[offset + 6] = state.kind;
            packet[offset + 7] = state.flags;
            ProjectileWire.WriteUInt16(packet, offset + 8, state.template);
            packet[offset + 10] = state.module;
            packet[offset + 11] = state.variant;
            ProjectileWire.WriteSingle(packet, offset + 12, state.position.x);
            ProjectileWire.WriteSingle(packet, offset + 16, state.position.y);
            ProjectileWire.WriteSingle(packet, offset + 20, state.velocity.x);
            ProjectileWire.WriteSingle(packet, offset + 24, state.velocity.y);
            ProjectileWire.WriteSingle(packet, offset + 28, state.damage);
            ProjectileWire.WriteUInt32(packet, offset + 32, unchecked((uint)(int)state.damageTypes));
            ProjectileWire.WriteUInt16(packet, offset + 36, state.spriteId);
            ProjectileWire.WriteUInt16(packet, offset + 38, (ushort)(Mathf.Repeat(state.angle, 360f) * 65535f / 360f));
            ProjectileWire.WriteSingle(packet, offset + 40, state.scale.x);
            ProjectileWire.WriteSingle(packet, offset + 44, state.scale.y);
            ProjectileWire.WriteSingle(packet, offset + 48, state.stoppingTrailLifetime);
        }

        // Sequence comparison for one entity, correct across uint wrap-around:
        // the signed difference of the two unsigned values is positive exactly
        // when `incoming` is logically newer than `previous`.
        internal static bool IsNewer(uint incoming, uint previous)
        {
            return unchecked((int)(incoming - previous)) > 0;
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        internal static void Receive(IRuntime runtime, EtgMultiplayerProjectilesState projectilesState, byte[] packet,
            int sourceOffset, int corpseKind)
        {
            if (packet == null || !ShotRecordLayout.IsCompleteProjectileAt(packet, 0, packet.Length))
            {
                projectilesState.captureLedger.RejectSnapshotShape();
                return;
            }
            if (packet[6] == 0)
            {
                // #248：count=0 是出生组封口（[8..11]=totalMembers、[12..15]=组键）。
                // 必须在 ProfileEntityRecords/Observe/Classify 之前分流（§19.2/§21.2）：
                // 封口不计 projectileSnapshotsReceived、不进 offset 估计、不进记录循环。
                runtime.Seal(packet);
                return;
            }
            bool explicitBirth = packet[7] == ShotRecordLayout.BirthMemberPacket;
            runtime.ProfileRecords(packet[6]);
            uint sequence = BitConverter.ToUInt32(packet, 8);
            // #246：16B 头的源采样时刻（本次采样 tick 共用）；经 host 常数 offset 映射到本地真实时间轴。
            // legacy 开关下退回 134 语义（到达时间 key、无外推）。
            uint sourceMillis = BitConverter.ToUInt32(packet, sourceOffset);
            float arrivedAt = runtime.ArrivalTime();
            float mappedTime = arrivedAt;
            if (!SourceClock.Legacy)
            {
                if (!projectilesState.projectileSourceOffset.Observe(sourceMillis, arrivedAt, sequence))
                {
                    runtime.RecordAnomaly();
                    return;
                }
                mappedTime = projectilesState.projectileSourceOffset.Map(sourceMillis);
                // #246 分类计数：源端停顿与网络缺口分开（只读，有界日志见 SourceClockDiagLog）。
                byte gapKind = projectilesState.projectileSourceOffset.Classify(sourceMillis, arrivedAt);
                runtime.RecordGap(gapKind);
            }
            projectilesState.projectileSnapshotsReceived++;
            runtime.PruneLateCreates();
            for (int i = 0; i < packet[6]; i++)
            {
                int offset = ProjectileHeaderSize + i * ProjectileRecordSize;
                uint id = BitConverter.ToUInt32(packet, offset);
                bool tombstoned = projectilesState.removedProjectileIds.Contains(id);
                if (tombstoned)
                {
                    projectilesState.captureLedger.RecordTombstoneSkip();
                    if (!explicitBirth) continue;
                }
                else if (projectilesState.lateCreateProjectileIds.ContainsKey(id))
                {
                    // #70: the remove arrived before this create（短命弹：可靠 remove 追上了不可靠的
                    // 首个快照）. The marker is consumed only where the create really materializes (the
                    // pending pass), so a record this run later refuses (kind/queue/template) counts as
                    // an attempt here and is never reported as a recovered create (momus-70b).
                    projectilesState.captureLedger.RecordLateCreateAttempt();
                }
                // Decode and validate from the packet before touching any state
                // object, so an existing sample can be updated in place instead
                // of allocating a replacement every 50ms for every bullet.
                ushort owner = BitConverter.ToUInt16(packet, offset + 4);
                byte kind = packet[offset + 6];
                byte flags = packet[offset + 7];
                ushort template = BitConverter.ToUInt16(packet, offset + 8);
                byte module = packet[offset + 10];
                byte variant = packet[offset + 11];
                Vector3 position = new Vector3(BitConverter.ToSingle(packet, offset + 12),
                    BitConverter.ToSingle(packet, offset + 16), -1f);
                Vector2 velocity = new Vector2(BitConverter.ToSingle(packet, offset + 20),
                    BitConverter.ToSingle(packet, offset + 24));
                float damage = BitConverter.ToSingle(packet, offset + 28);
                CoreDamageTypes damageTypes = (CoreDamageTypes)BitConverter.ToInt32(packet, offset + 32);
                ushort spriteId = BitConverter.ToUInt16(packet, offset + 36);
                float angle = BitConverter.ToUInt16(packet, offset + 38) * 360f / 65535f;
                Vector2 scale = new Vector2(BitConverter.ToSingle(packet, offset + 40),
                    BitConverter.ToSingle(packet, offset + 44));
                float stoppingTrailLifetime = BitConverter.ToSingle(packet, offset + 48);
                if (id == 0 || (kind > 3 && !runtime.IsChallengeTrap(owner, kind) && kind != corpseKind)
                    || (kind == corpseKind && template == 0 && module == 0 && variant == 0)
                    || damage < 0f
                    || !IsFinite(position.x) || !IsFinite(position.y) || !IsFinite(velocity.x)
                    || !IsFinite(velocity.y) || !IsFinite(damage) || !IsFinite(scale.x)
                    || !IsFinite(scale.y) || !IsFinite(stoppingTrailLifetime)
                    || stoppingTrailLifetime < 0f) continue;
                if (tombstoned)
                {
                    projectilesState.birthGroupLedger.NoteTombstonedMember(sourceMillis, id, Time.unscaledTime, explicitBirth);
                    continue;
                }
                NetworkProjectile previous;
                bool existed = projectilesState.remoteProjectiles.TryGetValue(id, out previous)
                    || projectilesState.pendingProjectiles.TryGetValue(id, out previous)
                    || projectilesState.preparedProjectiles.TryGetValue(id, out previous);
                if (existed && !IsNewer(sequence, previous.sequence)) continue;
                if (existed && (previous.kind == corpseKind || kind == corpseKind)
                    && (previous.kind != kind || previous.template != template || previous.module != module
                        || previous.variant != variant || previous.owner != owner)) continue;
                NetworkProjectile state = existed ? previous : runtime.NewRecord();
                if (!existed)
                {
                    state.receivedAt = Time.unscaledTime;
                    state.clockCalibration = projectilesState.projectileSourceOffset.Recalibrations;
                }
                if (!SourceClock.Legacy)
                {
                    // #246/#829/#920：写历史前只拒源时间领先表现钟 >250ms；负漂移的迟到样本仍按 seq 入历史。
                    // bit7 明确重定位则对齐表现钟并豁免一次回正限速。
                    bool relocated = (flags & 0x80) != 0;
                    // 首样本只做锚定、不做异常判定（首个包延迟大时不会让该 id 永久被丢）。
                    bool firstSample = !state.clock.Seeded;
                    if (firstSample) state.clock.Seed(SourceClock.InitialDisplayTime(projectilesState.replicaPresentationTime, Time.unscaledTime));
                    if (state.clockCalibration != projectilesState.projectileSourceOffset.Recalibrations)
                    {
                        state.clockCalibration = projectilesState.projectileSourceOffset.Recalibrations;
                        state.motion = default(ProjectileMotionHistory);
                        state.clock.Align(Time.unscaledTime - ProjectileMotionHistory.Delay);
                    }
                    if (relocated)
                    {
                        state.clock.Relocate(Time.unscaledTime - ProjectileMotionHistory.Delay);
                        state.relocateFrame = true;
                        runtime.RecordRelocation();
                    }
                    else if (!firstSample)
                    {
                        if (SourceClock.IsFutureSampleAnomaly(mappedTime, state.clock.DisplayTime, arrivedAt))
                        {
                            state.clock.Anomaly();
                            runtime.RecordAnomaly();
                            continue;
                        }
                    }
                }
                state.id = id;
                state.owner = owner;
                state.kind = kind;
                state.flags = flags;
                state.template = template;
                state.module = module;
                state.variant = variant;
                state.position = position;
                state.velocity = velocity;
                state.damage = damage;
                state.damageTypes = damageTypes;
                runtime.AcceptSprite(state, spriteId);
                state.angle = angle;
                state.scale = scale;
                state.stoppingTrailLifetime = stoppingTrailLifetime;
                state.sequence = sequence;
                state.sourceMillis = sourceMillis;
                // TTL/新鲜度仍用到达时间（lastPacket），历史 key 用源时间映射值；两者不混。
                state.lastPacket = arrivedAt;
                state.silence = 0f;
                if (existed && state.projectile != null)
                {
                    state.clientSnapped = true;
                    state.clientPendingSampleTime = mappedTime;
                    state.clientHasPendingSample = true;
                }
                state.motion.Add(position.x, position.y, position.z, mappedTime, sequence, velocity.x, velocity.y);
                if (!existed)
                {
                    // 普通首见不碰组账本（即使同毫秒）；后续更新不清除已有归属。
                    BirthGroupLedger.MemberAction groupAction = explicitBirth
                        ? projectilesState.birthGroupLedger.NoteMember(sourceMillis, id, Time.unscaledTime, explicitBirth)
                        : BirthGroupLedger.MemberAction.Passthrough;
                    if (groupAction == BirthGroupLedger.MemberAction.Claim
                        || groupAction == BirthGroupLedger.MemberAction.Candidate)
                    {
                        state.birthGroupKey = sourceMillis;
                        runtime.TraceBirth(id, sourceMillis);
                    }
                    else
                    {
                        state.birthGroupKey = 0u;
                    }
                }
                if (state.projectile == null) projectilesState.pendingProjectiles[id] = state;
                else if (!projectilesState.preparedProjectiles.ContainsKey(id)) projectilesState.remoteProjectiles[id] = state;
                // prepared 成员的逐 tick 更新只原地更新 state，不写 live 两表（§22.1③）。
            }
        }
    }
}
