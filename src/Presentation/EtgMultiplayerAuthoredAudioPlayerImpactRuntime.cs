using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // #250 运行端：发送（client→host 上行 / host→all 广播）、host 收包→本地播放+中继、
        // 收端 per-slot 缓冲/世代/去重/TTL、one-shot emitter 池与每 tick 播放预算、周期诊断。
        private const int PlayerImpactRecvBufferLimit = 128;
        private const int PlayerImpactPlayBudget = 32;
        private const int PlayerImpactPlaybackEmitterLimit = 8;
        private const int PlayerImpactShotsPerSlot = 64;
        private const float PlayerImpactTtlSeconds = 0.5f;
        private const float PlayerImpactDiagnosticSeconds = 10f;

        private struct PlayerImpactPlayback
        {
            internal uint shotId;
            internal ushort ordinal;
            internal uint sourceMillis;
            internal float x, y, z;
            internal string token;
        }

        // 自包含 sourceMillis offset 估计器（RF-3：不依赖 PlayerShotLease.SourceMillisNow /
        // ProjectileMotion.SourceOffsetEstimator）：前 8 个样本取最小 offset 后固定。
        private sealed class PlayerImpactOffsetEstimator
        {
            private int samples;
            private int offsetMs;
            private bool seeded;

            internal void Observe(uint localNowMs, uint sourceMillis)
            {
                int delta = unchecked((int)(localNowMs - sourceMillis));
                if (!seeded)
                {
                    offsetMs = delta;
                    samples = 1;
                    seeded = true;
                    return;
                }
                if (samples < 8)
                {
                    if (delta < offsetMs) offsetMs = delta;
                    samples++;
                }
            }

            internal bool TryAgeMs(uint localNowMs, uint sourceMillis, out int ageMs)
            {
                ageMs = 0;
                if (!seeded) return false;
                ageMs = unchecked((int)(localNowMs - sourceMillis)) - offsetMs;
                if (ageMs < 0) ageMs = 0;
                return true;
            }

            internal void Reset()
            {
                samples = 0;
                offsetMs = 0;
                seeded = false;
            }
        }

        private sealed class PlayerImpactReceiveSlot
        {
            internal ushort generation;
            internal bool generationKnown;
            internal readonly Queue<PlayerImpactPlayback> buffer = new Queue<PlayerImpactPlayback>();
            internal readonly Dictionary<uint, ushort> lastOrdinal = new Dictionary<uint, ushort>();
            internal readonly Queue<uint> shotOrder = new Queue<uint>();
            internal PlayerImpactOffsetEstimator offset = new PlayerImpactOffsetEstimator();

            internal void Reset()
            {
                buffer.Clear();
                lastOrdinal.Clear();
                shotOrder.Clear();
                generationKnown = false;
                generation = 0;
                offset.Reset();
            }
        }

        private sealed class PlayerImpactRuntimeState
        {
            public readonly PlayerImpactReceiveSlot[] playerImpactSlots
                = new PlayerImpactReceiveSlot[MaxPeers + 1];
            public int playerImpactEmitterCursor;
            public bool playerImpactEmittersAttempted;
            public bool playerImpactRuntimeKnown, playerImpactRuntimeActive;
            public Guid playerImpactRuntimeWire;
            public uint playerImpactRuntimeEpoch;
            public int playerImpactRuntimeFloor, playerImpactRuntimeSlot;
            public float playerImpactDiagnosticAt = -1f;
            public long playerImpactBytes;
            public long playerImpactSendNotConnected, playerImpactSendWouldBlock;
            public long playerImpactRecvRejected;
            public long playerImpactRecvCapacity;
            public long playerImpactFrameDrops, playerImpactPlayTicks, playerImpactPlayFailures;
            public long playerImpactEmitterPoolExhausted;
        }

        private readonly PlayerImpactRuntimeState impactRuntime = new PlayerImpactRuntimeState();

        private readonly GameObject[] playerImpactEmitters
            = new GameObject[PlayerImpactPlaybackEmitterLimit];
        private long playerImpactSent, playerImpactPackets;
        private long playerImpactSendFailed;
        private long playerImpactSendTicks;
        private long playerImpactRecv, playerImpactPlayed;
        private long playerImpactRecvDup, playerImpactRecvOutOfOrder;
        private long playerImpactRecvOldBinding, playerImpactRecvOwnSlot, playerImpactRecvStale;

        // W-8 每帧入口：cheap return（无会话/无 hooks/无状态时不遍历任何表）。
        private void TickPlayerImpactAudio(float dt)
        {
            if (!sessionStarted || sessionEpoch == 0 || wireSessionId == Guid.Empty)
            {
                if (impactRuntime.playerImpactRuntimeActive) PlayerImpactClearRuntime();
                if (playerImpactOriginKnown || playerImpactSendQueue.Count > 0)
                    PlayerImpactClearCaptureState();
                return;
            }
            if (IsClient && mySlot <= 0)
            {
                if (impactRuntime.playerImpactRuntimeActive) PlayerImpactClearRuntime();
                return;
            }
            if (!playerImpactHooksReady && !impactRuntime.playerImpactRuntimeActive) return;
            if (!PlayerImpactRuntimeScopeCurrent())
            {
                PlayerImpactClearRuntime();
            }
            impactRuntime.playerImpactRuntimeActive = true;
            PlayerImpactTickCapture();
            PlayerImpactFlushSends();
            PlayerImpactTickPlayback();
            PlayerImpactTickDiagnostics();
        }

        private bool PlayerImpactRuntimeScopeCurrent()
        {
            if (IsClient && mySlot <= 0) return false;
            int slot = IsClient ? mySlot : 0;
            int floor = IsClient ? myFloor : hostFloorCounter;
            if (!impactRuntime.playerImpactRuntimeKnown || impactRuntime.playerImpactRuntimeWire != wireSessionId
                || impactRuntime.playerImpactRuntimeEpoch != sessionEpoch || impactRuntime.playerImpactRuntimeFloor != floor
                || impactRuntime.playerImpactRuntimeSlot != slot)
            {
                impactRuntime.playerImpactRuntimeKnown = true;
                impactRuntime.playerImpactRuntimeWire = wireSessionId;
                impactRuntime.playerImpactRuntimeEpoch = sessionEpoch;
                impactRuntime.playerImpactRuntimeFloor = floor;
                impactRuntime.playerImpactRuntimeSlot = slot;
                return false;
            }
            return true;
        }

        private void PlayerImpactClearRuntime()
        {
            for (int index = 0; index < impactRuntime.playerImpactSlots.Length; index++)
            {
                PlayerImpactReceiveSlot slot = impactRuntime.playerImpactSlots[index];
                if (slot == null) continue;
                if (slot.buffer.Count > 0) impactRuntime.playerImpactFrameDrops += slot.buffer.Count;
                slot.Reset();
            }
            impactRuntime.playerImpactRuntimeActive = false;
        }

        private PlayerImpactReceiveSlot PlayerImpactSlot(int slot)
        {
            PlayerImpactReceiveSlot state = impactRuntime.playerImpactSlots[slot];
            if (state == null)
            {
                state = new PlayerImpactReceiveSlot();
                impactRuntime.playerImpactSlots[slot] = state;
            }
            return state;
        }

        // client 收 host 广播（W-5 分发）。
        private void HandlePlayerImpactAudio(byte[] data)
        {
            if (!IsClient) return;
            PlayerImpactAudioPacket packet;
            if (!PlayerImpactAudioWire.TryRead(data, ProtocolRevision, out packet))
            {
                impactRuntime.playerImpactRecvRejected++;
                return;
            }
            if (packet.ownerSlot == mySlot)
            {
                playerImpactRecvOwnSlot += packet.records.Length;
                return;
            }
            PlayerImpactAcceptPacket(packet, packet.ownerSlot);
        }

        // host 收 client 上行（W-3 分支）：本地播放 + 广播给全部 client（保留源 ownerSlot）。
        private void HandlePlayerImpactAudioUplink(byte[] data, Peer connection)
        {
            if (!hosting || IsClient || connection == null) return;
            int sourceSlot = connection.assignedSlot;
            if (sourceSlot <= 0)
            {
                playerImpactRecvOldBinding++;
                return;
            }
            PlayerImpactAudioPacket packet;
            if (!PlayerImpactAudioWire.TryRead(data, ProtocolRevision, out packet))
            {
                impactRuntime.playerImpactRecvRejected++;
                return;
            }
            // 源槽取连接分配结果，不信包内自称。
            if (packet.ownerSlot != sourceSlot)
            {
                playerImpactRecvOldBinding++;
                return;
            }
            PlayerImpactAcceptPacket(packet, sourceSlot);
            if (!BroadcastWorldPacket(data)) playerImpactSendFailed++;
        }

        private void PlayerImpactAcceptPacket(PlayerImpactAudioPacket packet, int slotIndex)
        {
            if (slotIndex < 0 || slotIndex > MaxPeers)
            {
                impactRuntime.playerImpactRecvRejected += packet.records.Length;
                return;
            }
            PlayerImpactReceiveSlot slot = PlayerImpactSlot(slotIndex);
            if (!PlayerImpactApplyGeneration(slot, packet.generation)) return;
            uint localNow = (uint)(Time.unscaledTime * 1000f);
            for (int i = 0; i < packet.records.Length; i++)
            {
                PlayerImpactAudioRecord record = packet.records[i];
                ushort last;
                if (slot.lastOrdinal.TryGetValue(record.shotId, out last))
                {
                    int delta = unchecked((short)(record.ordinal - last));
                    if (delta <= 0)
                    {
                        if (delta == 0) playerImpactRecvDup++;
                        else playerImpactRecvOutOfOrder++;
                        continue;
                    }
                    slot.lastOrdinal[record.shotId] = record.ordinal;
                }
                else
                {
                    if (slot.lastOrdinal.Count >= PlayerImpactShotsPerSlot) PlayerImpactEvictShot(slot);
                    slot.lastOrdinal[record.shotId] = record.ordinal;
                    slot.shotOrder.Enqueue(record.shotId);
                }
                playerImpactRecv++;
                slot.offset.Observe(localNow, record.sourceMillis);
                if (slot.buffer.Count >= PlayerImpactRecvBufferLimit)
                {
                    slot.buffer.Dequeue();
                    impactRuntime.playerImpactRecvCapacity++;
                }
                PlayerImpactPlayback entry;
                entry.shotId = record.shotId;
                entry.ordinal = record.ordinal;
                entry.sourceMillis = record.sourceMillis;
                entry.x = record.x;
                entry.y = record.y;
                entry.z = record.z;
                entry.token = record.token;
                slot.buffer.Enqueue(entry);
            }
        }

        private bool PlayerImpactApplyGeneration(PlayerImpactReceiveSlot slot, ushort generation)
        {
            if (!slot.generationKnown)
            {
                slot.generationKnown = true;
                slot.generation = generation;
                return true;
            }
            int delta = PlayerImpactAudioWire.SignedGenerationDelta(generation, slot.generation);
            if (delta < 0)
            {
                playerImpactRecvOldBinding++;
                return false;
            }
            if (delta > 0)
            {
                if (slot.buffer.Count > 0) impactRuntime.playerImpactFrameDrops += slot.buffer.Count;
                slot.Reset();
                slot.generationKnown = true;
                slot.generation = generation;
            }
            return true;
        }

        private void PlayerImpactEvictShot(PlayerImpactReceiveSlot slot)
        {
            while (slot.shotOrder.Count > 0 && slot.lastOrdinal.Count >= PlayerImpactShotsPerSlot)
            {
                uint id = slot.shotOrder.Dequeue();
                if (slot.lastOrdinal.Remove(id) && slot.lastOrdinal.Count < PlayerImpactShotsPerSlot) return;
            }
            if (slot.lastOrdinal.Count >= PlayerImpactShotsPerSlot) slot.lastOrdinal.Clear();
        }

        // 发送侧：每 tick 每源槽最多 1 包、≤15 记录；无 ACK、不重传，失败/过龄如实计数。
        private void PlayerImpactFlushSends()
        {
            if (playerImpactSendQueue.Count == 0) return;
            long started = System.Diagnostics.Stopwatch.GetTimestamp();
            int count = playerImpactSendQueue.Count < PlayerImpactAudioWire.MaxRecords
                ? playerImpactSendQueue.Count : PlayerImpactAudioWire.MaxRecords;
            PlayerImpactAudioRecord[] records = new PlayerImpactAudioRecord[count];
            for (int i = 0; i < count; i++)
            {
                PlayerImpactPending pending = playerImpactSendQueue.Dequeue();
                records[i].shotId = pending.shotId;
                records[i].ordinal = pending.ordinal;
                records[i].sourceMillis = pending.sourceMillis;
                records[i].x = pending.x;
                records[i].y = pending.y;
                records[i].z = pending.z;
                records[i].token = pending.token;
            }
            byte[] packet = PlayerImpactAudioWire.Encode((byte)playerImpactCaptureSlot,
                playerImpactGeneration, records, 0, count, ProtocolRevision);
            if (packet == null)
            {
                playerImpactSendFailed += count;
                return;
            }
            bool sent = false;
            if (IsClient)
            {
                if (!HasManualPeer) impactRuntime.playerImpactSendNotConnected += count;
                else
                {
                    SendResult result = TrySendWorldPacketToPeer(packet, manualPeer);
                    if (result == SendResult.Sent) sent = true;
                    else if (result == SendResult.NotConnected) impactRuntime.playerImpactSendNotConnected += count;
                    else if (result == SendResult.WouldBlock || result == SendResult.BufferConsumed)
                        impactRuntime.playerImpactSendWouldBlock += count;
                    else playerImpactSendFailed += count;
                }
            }
            else
            {
                sent = BroadcastWorldPacket(packet);
                if (!sent) impactRuntime.playerImpactSendNotConnected += count;
            }
            if (sent)
            {
                playerImpactSent += count;
                playerImpactPackets++;
                impactRuntime.playerImpactBytes += packet.Length;
            }
            playerImpactSendTicks += System.Diagnostics.Stopwatch.GetTimestamp() - started;
        }

        private void PlayerImpactTickPlayback()
        {
            long started = System.Diagnostics.Stopwatch.GetTimestamp();
            int budget = PlayerImpactPlayBudget;
            for (int index = 0; index <= MaxPeers && budget > 0; index++)
            {
                PlayerImpactReceiveSlot slot = impactRuntime.playerImpactSlots[index];
                if (slot == null) continue;
                uint localNow = (uint)(Time.unscaledTime * 1000f);
                while (budget > 0 && slot.buffer.Count > 0)
                {
                    PlayerImpactPlayback entry = slot.buffer.Dequeue();
                    int ageMs;
                    if (slot.offset.TryAgeMs(localNow, entry.sourceMillis, out ageMs)
                        && ageMs > (int)(PlayerImpactTtlSeconds * 1000f))
                    {
                        playerImpactRecvStale++;
                        continue;
                    }
                    if (!PlayerImpactPlayEvent(entry))
                    {
                        impactRuntime.playerImpactPlayFailures++;
                        continue;
                    }
                    playerImpactPlayed++;
                    budget--;
                }
            }
            impactRuntime.playerImpactPlayTicks += System.Diagnostics.Stopwatch.GetTimestamp() - started;
        }

        private bool PlayerImpactPlayEvent(PlayerImpactPlayback entry)
        {
            GameObject emitter = PlayerImpactNextEmitter();
            if (emitter == null)
            {
                impactRuntime.playerImpactEmitterPoolExhausted++;
                return false;
            }
            string eventName = PlayerImpactAudioWire.BuildEventName(entry.token);
            if (string.IsNullOrEmpty(eventName)) return false;
            emitter.transform.position = new Vector3(entry.x, entry.y, entry.z);
            try
            {
                if (AkSoundEngine.SetObjectPosition(emitter, entry.x, entry.y, entry.y,
                    0f, 0f, 1f, 0f, 1f, 0f) != AKRESULT.AK_Success) return false;
                playerImpactNativePlaybackDepth++;
                try { AkSoundEngine.PostEvent(eventName, emitter); }
                finally { playerImpactNativePlaybackDepth--; }
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private GameObject PlayerImpactNextEmitter()
        {
            if (!impactRuntime.playerImpactEmittersAttempted)
            {
                impactRuntime.playerImpactEmittersAttempted = true;
                for (int i = 0; i < playerImpactEmitters.Length; i++) PlayerImpactEnsureEmitter(i);
            }
            int index = impactRuntime.playerImpactEmitterCursor;
            impactRuntime.playerImpactEmitterCursor = (impactRuntime.playerImpactEmitterCursor + 1) % playerImpactEmitters.Length;
            if (playerImpactEmitters[index] == null) PlayerImpactEnsureEmitter(index);
            return playerImpactEmitters[index];
        }

        private void PlayerImpactEnsureEmitter(int index)
        {
            if (playerImpactEmitters[index] != null) return;
            try
            {
                GameObject emitter = new GameObject("EtgmImpactAudio_" + index);
                if (AkSoundEngine.RegisterGameObj(emitter) != AKRESULT.AK_Success)
                {
                    impactRuntime.playerImpactEmitterPoolExhausted++;
                    UnityEngine.Object.Destroy(emitter);
                    return;
                }
                emitter.AddComponent<OwnedAudioEmitter>();
                playerImpactEmitters[index] = emitter;
            }
            catch (Exception)
            {
                impactRuntime.playerImpactEmitterPoolExhausted++;
            }
        }

        partial void MarkOwnedAudioEmitterRegistered(GameObject target, bool value)
        {
            OwnedAudioEmitter.MarkRegistered(target, value);
        }

        // 固定周期诊断行（T-6 analyze 按字段名读）。
        private void PlayerImpactTickDiagnostics()
        {
            if (!verboseLogs) return;
            float now = Time.unscaledTime;
            if (impactRuntime.playerImpactDiagnosticAt >= 0f && now - impactRuntime.playerImpactDiagnosticAt < PlayerImpactDiagnosticSeconds) return;
            impactRuntime.playerImpactDiagnosticAt = now;
            LogBoth("[impact-audio] captured=" + playerImpactCaptured
                + " sent=" + playerImpactSent
                + " recv=" + playerImpactRecv
                + " played=" + playerImpactPlayed
                + " bytes=" + impactRuntime.playerImpactBytes
                + " packets=" + playerImpactPackets
                + " queueFull=" + playerImpactSendQueueFull
                + " stale=" + (playerImpactSendStale + playerImpactRecvStale)
                + " capacity=" + impactRuntime.playerImpactRecvCapacity
                + " dup=" + playerImpactRecvDup
                + " outOfOrder=" + playerImpactRecvOutOfOrder
                + " oldBinding=" + playerImpactRecvOldBinding
                + " ownSlot=" + playerImpactRecvOwnSlot
                + " nameRejected=" + playerImpactNameRejected
                + " ownerRejected=" + playerImpactOwnerRejected
                + " originRejects=" + playerImpactOriginRejects
                + " streamEvicted=" + playerImpactStreamEvicted
                + " ordinalExhausted=" + playerImpactOrdinalExhausted
                + " captureFailures=" + playerImpactCaptureFailures
                + " captureTicks=" + playerImpactCaptureTicks
                + " sendTicks=" + playerImpactSendTicks
                + " playTicks=" + impactRuntime.playerImpactPlayTicks
                + " frameDrops=" + impactRuntime.playerImpactFrameDrops
                + " pumpOverflow=" + pumpOverflow
                + " notConnected=" + impactRuntime.playerImpactSendNotConnected
                + " wouldBlock=" + impactRuntime.playerImpactSendWouldBlock
                + " sendFailed=" + playerImpactSendFailed
                + " emitterPoolExhausted=" + impactRuntime.playerImpactEmitterPoolExhausted
                + " playFailures=" + impactRuntime.playerImpactPlayFailures);
        }
    }
}
