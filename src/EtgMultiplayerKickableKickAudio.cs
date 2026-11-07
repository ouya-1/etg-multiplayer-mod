// #642 运行端：`KickableObject.Interact` 那一声音，以及接收端的重放。
//
// 采集挂在现役 `KickableInteractPrefix` 里（`src/EtgMultiplayerKickable.cs`）：
// 那条 prefix 已经拿到 `binding`，而且**恰好知道这次 Interact 是不是主机替远端执行的** ——
// `ApplyKickableRequest` 在调用 `binding.item.Interact(...)` 前把 `requestedKickable` 置成
// 这一具、退出时恢复（`EtgMultiplayerKickable.cs:179-197`）。所以：
//   `requesterSlot = requestedKickable == __instance ? 该次请求的 slot : 0`
// 是**读现役状态**，不是从滚动速度、快照或音名反推。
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
        private readonly Dictionary<int, uint> kickableKickAudioSeen = new Dictionary<int, uint>();
        private uint kickableKickAudioNextSeq;
        private long kickableKickAudioCaptured, kickableKickAudioQueueFull, kickableKickAudioNoBinding;
        private long kickableKickAudioSent, kickableKickAudioSendFailed, kickableKickAudioSendNotConnected;
        private long kickableKickAudioReceived, kickableKickAudioReplayed, kickableKickAudioRejected;
        private long kickableKickAudioDuplicate, kickableKickAudioMissingEmitter, kickableKickAudioReplayFailed;
        private long kickableKickAudioLogLines;

        // 主机侧：在 `Interact` 真正执行完之后调用（`KickableInteractPrefix` 在 return true 之前）。
        // requesterSlot 由调用方从现役 `requestedKickable` 读出来传入。
        private void CaptureKickableKickAudio(KickableBinding binding, int requesterSlot)
        {
            if (!hosting || IsClient || !sessionStarted) return;
            if (binding == null || binding.id <= 0)
            {
                kickableKickAudioNoBinding++;
                return;
            }
            if (kickableKickAudioQueue.Count >= KickableKickAudioQueueLimit)
            {
                kickableKickAudioQueue.Dequeue();
                kickableKickAudioQueueFull++;
            }
            KickableKickAudioWire.Record record;
            record.kickId = (uint)binding.id;
            record.eventSeq = ++kickableKickAudioNextSeq;
            record.requesterSlot = (byte)(requesterSlot < 0 ? 0 : requesterSlot);
            if (!KickableKickAudioWire.ValidRecord(record))
            {
                kickableKickAudioNoBinding++;
                return;
            }
            kickableKickAudioQueue.Enqueue(record);
            kickableKickAudioCaptured++;
            KickableKickAudioLog("capture kick=" + record.kickId + " seq=" + record.eventSeq
                + " requester=" + record.requesterSlot);
        }

        // 每帧：有队列就发一包。无 ACK、不重传，失败如实计数。
        private void TickKickableKickAudio()
        {
            if (kickableKickAudioQueue.Count == 0) return;
            if (!hosting || IsClient || !sessionStarted || sessionEpoch == 0
                || wireSessionId == Guid.Empty)
            {
                kickableKickAudioSendNotConnected += kickableKickAudioQueue.Count;
                kickableKickAudioQueue.Clear();
                return;
            }
            int count = kickableKickAudioQueue.Count < KickableKickAudioWire.MaxRecords
                ? kickableKickAudioQueue.Count : KickableKickAudioWire.MaxRecords;
            KickableKickAudioWire.Record[] records = new KickableKickAudioWire.Record[count];
            for (int i = 0; i < count; i++) records[i] = kickableKickAudioQueue.Dequeue();
            byte[] packet = KickableKickAudioWire.Build(0, records, 0, count, ProtocolRevision);
            if (packet == null)
            {
                kickableKickAudioSendFailed += count;
                return;
            }
            if (!BroadcastWorldPacket(packet))
            {
                kickableKickAudioSendNotConnected += count;
                return;
            }
            kickableKickAudioSent += count;
        }

        private void HandleKickableKickAudio(byte[] data)
        {
            if (!IsClient) return;
            byte ownerSlot;
            KickableKickAudioWire.Record[] records;
            if (!KickableKickAudioWire.TryRead(data, ProtocolRevision, out ownerSlot, out records))
            {
                kickableKickAudioRejected++;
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
                kickableKickAudioReceived++;
                uint highest;
                if (kickableKickAudioSeen.TryGetValue(ownerSlot, out highest)
                    && unchecked((int)(record.eventSeq - highest)) <= 0)
                {
                    kickableKickAudioDuplicate++;
                    continue;
                }
                kickableKickAudioSeen[ownerSlot] = record.eventSeq;
                // 原生 emitter 是 host primary；客机上它的位置就是 remotePlayers[0].netPos。
                Peer host;
                if (!remotePlayers.TryGetValue(0, out host) || !host.hasPos)
                {
                    kickableKickAudioMissingEmitter++;
                    continue;
                }
                GameObject emitter = KickableKickAudioEmitter();
                if (emitter == null)
                {
                    kickableKickAudioMissingEmitter++;
                    continue;
                }
                Vector3 at = host.netPos;
                emitter.transform.position = at;
                try
                {
                    if (AkSoundEngine.SetObjectPosition(emitter, at.x, at.y, at.z,
                        0f, 0f, 1f, 0f, 1f, 0f) != AKRESULT.AK_Success)
                    {
                        kickableKickAudioReplayFailed++;
                        continue;
                    }
                    AkSoundEngine.PostEvent(KickableKickAudioWire.EventName, emitter);
                    kickableKickAudioReplayed++;
                    KickableKickAudioLog("replay kick=" + record.kickId + " seq=" + record.eventSeq
                        + " requester=" + record.requesterSlot);
                }
                catch (Exception e)
                {
                    kickableKickAudioReplayFailed++;
                    KickableKickAudioLog("replay failed: " + e.Message);
                }
            }
        }

        // 一次性已注册 emitter，轮转使用（与 #250 的 0xC9 同一做法）。
        private const int KickableKickAudioEmitterCount = 4;
        private readonly GameObject[] kickableKickAudioEmitters
            = new GameObject[KickableKickAudioEmitterCount];
        private int kickableKickAudioEmitterCursor;

        private GameObject KickableKickAudioEmitter()
        {
            int index = kickableKickAudioEmitterCursor;
            kickableKickAudioEmitterCursor = (kickableKickAudioEmitterCursor + 1) % KickableKickAudioEmitterCount;
            if (kickableKickAudioEmitters[index] != null) return kickableKickAudioEmitters[index];
            try
            {
                GameObject emitter = new GameObject("EtgmKickAudio_" + index);
                if (AkSoundEngine.RegisterGameObj(emitter) != AKRESULT.AK_Success)
                {
                    UnityEngine.Object.Destroy(emitter);
                    return null;
                }
                kickableKickAudioEmitters[index] = emitter;
                return emitter;
            }
            catch (Exception) { return null; }
        }

        private void KickableKickAudioLog(string line)
        {
            if (kickableKickAudioLogLines >= KickableKickAudioLogLimit) return;
            kickableKickAudioLogLines++;
            LogBoth("[kick-audio] " + line);
        }
    }
}
