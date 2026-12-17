// #642 运行端：`KickableObject.Interact` 那一声音，以及接收端的重放。
//
// 采集挂在现役 `KickableInteractPrefix` 里（`src/EtgMultiplayerKickable.cs`）：
// 那条 prefix 已经拿到 `binding`，而且主机上走到那里的**两种真实来源**都要记 ——
//   A. 主机自己踢：`requestedKickable` 未置位，requesterSlot = 0；
//   B. 代远端踢：`ApplyKickableRequest` 在调用 `binding.item.Interact(...)` 前把
//      `requestedKickable` 置成这一具、退出时恢复（`EtgMultiplayerKickable.cs` 的
//      `ApplyKickableRequest`），requesterSlot = 该次请求的 slot。
// 两者都是读现役状态，不是从滚动速度、快照或音名反推。
//
// 网络只补观测端：主机的原生 `PostEvent` 在自己身上照常响一次；0xDA 的收端处理只对
// `IsClient` 生效，主机不消费自己发出的这条包，所以记录不会造成主机重复播。
//
// 只在主机侧采集：客机的原生 Interact 被同一条 prefix 挡掉（`return false`），
// 本来就不会发声，也就不存在"客机自己发过、再补一遍"的重复。
//
// 接收端把声音放在 **host primary 此刻的世界位置**上：原生 emitter 就是 host primary
//（两种情形都是），而客机这边 `remotePlayers[0].netPos` 就是它的位置。
// 用一次性的已注册 emitter + `SetObjectPosition`（与 #250 的 0xC9 同一条做法），
// 不往玩家身上挂对象，也不把声音放到被踢的桶上（原生 emitter 本来就不是桶）。
using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const int KickableKickAudioQueueLimit = 32;
        private const int KickableKickAudioLogLimit = 40;

        private readonly Queue<KickableKickAudioWire.Record> kickableKickAudioQueue
            = new Queue<KickableKickAudioWire.Record>();
        private sealed class KickableKickAudioPending
        {
            public KickableKickAudioWire.Record[] records;
            public int start, count;
            public byte[] packet;
            public readonly List<PeerHandle> targets = new List<PeerHandle>();
        }
        private KickableKickAudioPending kickableKickAudioPending;

        private sealed class KickAudioState
        {
            public uint kickableKickAudioEpoch;
            public Guid kickableKickAudioSession;
            public int kickableKickAudioFloor;
            public uint kickableKickAudioNextSeq;
            public long kickableKickAudioCaptured, kickableKickAudioQueueFull, kickableKickAudioNoBinding;
            // Sent/Attempts 是事件×目标计数；Buffered 是交给既有 GunSoul 暂存的事件数，非 SDK 接受。
            public long kickableKickAudioSent, kickableKickAudioSendAttempts, kickableKickAudioBuffered;
            public long kickableKickAudioSendFailed;
            public long kickableKickAudioReceived, kickableKickAudioReplayed, kickableKickAudioRejected;
            public long kickableKickAudioDuplicate, kickableKickAudioMissingEmitter, kickableKickAudioReplayFailed;
            public long kickableKickAudioLogLines;
            public int kickableKickAudioEmitterCursor;
        }

        private readonly KickAudioState kickAudio = new KickAudioState();

        private readonly Dictionary<int, uint> kickableKickAudioSeen = new Dictionary<int, uint>();
        private long kickableKickAudioSendNotConnected;

        // 主机侧：`KickableInteractPrefix` 在 return true 之前对两种真实来源各调一次
        // （主机自己踢 = slot 0，代远端踢 = 请求者 slot）。原生 PostEvent 随后在主机本机照响一次，
        // 这里只补观测端。
        private void CaptureKickableKickAudio(KickableBinding binding, int requesterSlot)
        {
            if (!hosting || IsClient || !sessionStarted) return;
            // 换 scope 时先让现有 Tick 退休旧待发内容，再采集新事件。
            if (kickAudio.kickableKickAudioEpoch != sessionEpoch || kickAudio.kickableKickAudioSession != wireSessionId
                || kickAudio.kickableKickAudioFloor != hostFloorCounter) TickKickableKickAudio();
            if (binding == null || binding.id <= 0)
            {
                kickAudio.kickableKickAudioNoBinding++;
                return;
            }
            int pendingCount = kickableKickAudioPending == null ? 0 : kickableKickAudioPending.count;
            if (kickableKickAudioQueue.Count + pendingCount >= KickableKickAudioQueueLimit)
            {
                // 已接受的目标不回退；容量溢出仍淘汰最旧的待发事件。
                if (pendingCount > 0)
                {
                    KickableKickAudioPending pending = kickableKickAudioPending;
                    pending.start++;
                    pending.count--;
                    if (pending.count == 0) kickableKickAudioPending = null;
                    else pending.packet = KickableKickAudioWire.Build(0, pending.records,
                        pending.start, pending.count, ProtocolRevision);
                }
                else kickableKickAudioQueue.Dequeue();
                kickAudio.kickableKickAudioQueueFull++;
            }
            KickableKickAudioWire.Record record;
            record.kickId = (uint)binding.id;
            record.eventSeq = ++kickAudio.kickableKickAudioNextSeq;
            record.requesterSlot = (byte)(requesterSlot < 0 ? 0 : requesterSlot);
            if (!KickableKickAudioWire.ValidRecord(record))
            {
                kickAudio.kickableKickAudioNoBinding++;
                return;
            }
            kickableKickAudioQueue.Enqueue(record);
            kickAudio.kickableKickAudioCaptured++;
            KickableKickAudioLog("capture kick=" + record.kickId + " seq=" + record.eventSeq
                + " requester=" + record.requesterSlot);
        }

        // 只重试 SDK 未接受的目标。旧批次完成前不发后批，保收端 eventSeq 高水位的顺序。
        private void TickKickableKickAudio()
        {
            if (kickAudio.kickableKickAudioEpoch != sessionEpoch || kickAudio.kickableKickAudioSession != wireSessionId
                || kickAudio.kickableKickAudioFloor != hostFloorCounter)
            {
                kickableKickAudioSendNotConnected += kickableKickAudioQueue.Count
                    + (kickableKickAudioPending == null ? 0 : kickableKickAudioPending.count);
                kickableKickAudioQueue.Clear();
                kickableKickAudioPending = null;
                kickAudio.kickableKickAudioEpoch = sessionEpoch;
                kickAudio.kickableKickAudioSession = wireSessionId;
                kickAudio.kickableKickAudioFloor = hostFloorCounter;
            }
            if (kickableKickAudioQueue.Count == 0 && kickableKickAudioPending == null) return;
            if (!hosting || IsClient || !sessionStarted || sessionEpoch == 0
                || wireSessionId == Guid.Empty)
            {
                kickableKickAudioSendNotConnected += kickableKickAudioQueue.Count
                    + (kickableKickAudioPending == null ? 0 : kickableKickAudioPending.count);
                kickableKickAudioQueue.Clear();
                kickableKickAudioPending = null;
                return;
            }
            bool buffering = gunSoulReset != null && gunSoulReset.worldStarted && gunSoulReset.frame.phase < 3;
            // 不能直发越过 GunSoul 屏障，也不能将部分已接受的旧批次交给全体广播重发。
            if (buffering && kickableKickAudioPending != null) return;
            if (kickableKickAudioPending == null)
            {
                int count = kickableKickAudioQueue.Count < KickableKickAudioWire.MaxRecords
                    ? kickableKickAudioQueue.Count : KickableKickAudioWire.MaxRecords;
                KickableKickAudioWire.Record[] records = new KickableKickAudioWire.Record[count];
                for (int i = 0; i < count; i++) records[i] = kickableKickAudioQueue.Dequeue();
                byte[] packet = KickableKickAudioWire.Build(0, records, 0, count, ProtocolRevision);
                if (packet == null)
                {
                    kickAudio.kickableKickAudioSendFailed += count;
                    return;
                }
                if (buffering)
                {
                    // 保持既有 reset 暂存/phase3 flush 语义；暂存成功不是 SDK 接受。
                    if (BroadcastWorldPacket(packet)) kickAudio.kickableKickAudioBuffered += count;
                    else kickableKickAudioSendNotConnected += count;
                    return;
                }
                KickableKickAudioPending pending = new KickableKickAudioPending {
                    records = records, count = count, packet = packet };
                if (TransportReady)
                    foreach (KeyValuePair<PeerHandle, Peer> pair in peers)
                        if (pair.Value.assignedSlot > 0 && pair.Value.lastRx < PeerTimeout && PeerSendable(pair.Key))
                            pending.targets.Add(pair.Key);
                if (pending.targets.Count == 0)
                {
                    kickableKickAudioSendNotConnected += count;
                    return;
                }
                kickableKickAudioPending = pending;
            }
            KickableKickAudioPending batch = kickableKickAudioPending;
            for (int i = batch.targets.Count - 1; i >= 0; i--)
            {
                PeerHandle target = batch.targets[i];
                Peer peer;
                if (!peers.TryGetValue(target, out peer) || peer.assignedSlot <= 0 || peer.lastRx >= PeerTimeout)
                {
                    kickableKickAudioSendNotConnected += batch.count;
                    batch.targets.RemoveAt(i);
                    continue;
                }
                if (!TransportReady || !PeerSendable(target)) continue;
                kickAudio.kickableKickAudioSendAttempts += batch.count;
                SendResult result = TrySendWorldPacketToPeer(batch.packet, target);
                if (result == SendResult.Sent || result == SendResult.BufferConsumed)
                {
                    kickAudio.kickableKickAudioSent += batch.count;
                    batch.targets.RemoveAt(i);
                }
                else if (result != SendResult.WouldBlock && result != SendResult.NotConnected)
                    kickAudio.kickableKickAudioSendFailed += batch.count;
            }
            if (batch.targets.Count == 0) kickableKickAudioPending = null;
        }

        private void HandleKickableKickAudio(byte[] data)
        {
            if (!IsClient) return;
            byte ownerSlot;
            KickableKickAudioWire.Record[] records;
            if (!KickableKickAudioWire.TryRead(data, ProtocolRevision, out ownerSlot, out records))
            {
                kickAudio.kickableKickAudioRejected++;
                return;
            }
            PlayKickableKickAudio(records, ownerSlot);
        }

        private void PlayKickableKickAudio(KickableKickAudioWire.Record[] records, byte ownerSlot)
        {
            if (records == null) return;
            for (int i = 0; i < records.Length; i++)
            {
                KickableKickAudioWire.Record record = records[i];
                kickAudio.kickableKickAudioReceived++;
                uint highest;
                if (kickableKickAudioSeen.TryGetValue(ownerSlot, out highest)
                    && unchecked((int)(record.eventSeq - highest)) <= 0)
                {
                    kickAudio.kickableKickAudioDuplicate++;
                    continue;
                }
                kickableKickAudioSeen[ownerSlot] = record.eventSeq;
                // 原生 emitter 是 host primary；客机上它的位置就是 remotePlayers[0].netPos。
                Peer host;
                if (!remotePlayers.TryGetValue(0, out host) || !host.hasPos)
                {
                    kickAudio.kickableKickAudioMissingEmitter++;
                    continue;
                }
                GameObject emitter = KickableKickAudioEmitter();
                if (emitter == null)
                {
                    kickAudio.kickableKickAudioMissingEmitter++;
                    continue;
                }
                Vector3 at = host.netPos;
                emitter.transform.position = at;
                try
                {
                    if (AkSoundEngine.SetObjectPosition(emitter, at.x, at.y, at.y,
                        0f, 0f, 1f, 0f, 1f, 0f) != AKRESULT.AK_Success)
                    {
                        kickAudio.kickableKickAudioReplayFailed++;
                        continue;
                    }
                    AkSoundEngine.PostEvent(KickableKickAudioWire.EventName, emitter);
                    kickAudio.kickableKickAudioReplayed++;
                    KickableKickAudioLog("replay kick=" + record.kickId + " seq=" + record.eventSeq
                        + " requester=" + record.requesterSlot);
                }
                catch (Exception e)
                {
                    kickAudio.kickableKickAudioReplayFailed++;
                    KickableKickAudioLog("replay failed: " + e.Message);
                }
            }
        }

        // 一次性已注册 emitter，轮转使用（与 #250 的 0xC9 同一做法）。
        private const int KickableKickAudioEmitterCount = 4;
        private readonly GameObject[] kickableKickAudioEmitters
            = new GameObject[KickableKickAudioEmitterCount];

        private GameObject KickableKickAudioEmitter()
        {
            int index = kickAudio.kickableKickAudioEmitterCursor;
            kickAudio.kickableKickAudioEmitterCursor = (kickAudio.kickableKickAudioEmitterCursor + 1) % KickableKickAudioEmitterCount;
            if (kickableKickAudioEmitters[index] != null) return kickableKickAudioEmitters[index];
            try
            {
                GameObject emitter = new GameObject("EtgmKickAudio_" + index);
                if (AkSoundEngine.RegisterGameObj(emitter) != AKRESULT.AK_Success)
                {
                    UnityEngine.Object.Destroy(emitter);
                    return null;
                }
                emitter.AddComponent<OwnedAudioEmitter>();
                kickableKickAudioEmitters[index] = emitter;
                return emitter;
            }
            catch (Exception) { return null; }
        }

        private void KickableKickAudioLog(string line)
        {
            if (kickAudio.kickableKickAudioLogLines >= KickableKickAudioLogLimit) return;
            kickAudio.kickableKickAudioLogLines++;
            LogBoth("[kick-audio] " + line);
        }
    }
}
