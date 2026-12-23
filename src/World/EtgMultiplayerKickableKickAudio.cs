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
    internal static class KickableKickAudio
    {
        private const int KickableKickAudioQueueLimit = 32;
        private const int KickableKickAudioLogLimit = 40;
        private const int KickableKickAudioEmitterCount = 4;

        internal interface IHost : KickableAudioPendingDeliveryCore.IHost, IEtgDiagnosticsSink
        {
            bool CanPublish { get; }
            bool Buffering { get; }
            bool TryGetReplayEmitter(out GameObject emitter, out Vector3 at);
        }

        // 队列、收端高水位与 emitter 池由各插件实例独占。
        internal sealed class KickAudioState
        {
            internal readonly KickableAudioPendingDeliveryCore Delivery = new KickableAudioPendingDeliveryCore();
            internal readonly Dictionary<int, uint> Seen = new Dictionary<int, uint>();
            internal readonly GameObject[] Emitters = new GameObject[KickableKickAudioEmitterCount];
            internal uint kickableKickAudioEpoch;
            internal Guid kickableKickAudioSession;
            internal int kickableKickAudioFloor;
            internal uint kickableKickAudioNextSeq;
            internal long kickableKickAudioCaptured, kickableKickAudioQueueFull, kickableKickAudioNoBinding;
            // Sent/Attempts 是事件×目标计数；Buffered 是交给既有 GunSoul 暂存的事件数，非 SDK 接受。
            internal long kickableKickAudioSent, kickableKickAudioSendAttempts, kickableKickAudioBuffered;
            internal long kickableKickAudioSendFailed;
            internal long kickableKickAudioReceived, kickableKickAudioReplayed, kickableKickAudioRejected;
            internal long kickableKickAudioDuplicate, kickableKickAudioMissingEmitter, kickableKickAudioReplayFailed;
            internal long kickableKickAudioLogLines;
            internal int kickableKickAudioEmitterCursor;
        }

        // 主机侧：`KickableInteractPrefix` 在 return true 之前对两种真实来源各调一次
        // （主机自己踢 = slot 0，代远端踢 = 请求者 slot）。原生 PostEvent 随后在主机本机照响一次，
        // 这里只补观测端。
        internal static void Capture(KickAudioState kickAudio, IHost host, uint sessionEpoch, Guid wireSessionId,
            int hostFloorCounter, int kickId, int requesterSlot)
        {
            if (!host.CanPublish) return;
            // 换 scope 时先让现有 Tick 退休旧待发内容，再采集新事件。
            if (kickAudio.kickableKickAudioEpoch != sessionEpoch || kickAudio.kickableKickAudioSession != wireSessionId
                || kickAudio.kickableKickAudioFloor != hostFloorCounter)
                Tick(kickAudio, host, sessionEpoch, wireSessionId, hostFloorCounter);
            if (kickId <= 0)
            {
                kickAudio.kickableKickAudioNoBinding++;
                return;
            }
            if (kickAudio.Delivery.MakeRoomForCapture(KickableKickAudioQueueLimit)) kickAudio.kickableKickAudioQueueFull++;
            KickableKickAudioWire.Record record;
            record.kickId = (uint)kickId;
            record.eventSeq = ++kickAudio.kickableKickAudioNextSeq;
            record.requesterSlot = (byte)(requesterSlot < 0 ? 0 : requesterSlot);
            if (!KickableKickAudioWire.ValidRecord(record))
            {
                kickAudio.kickableKickAudioNoBinding++;
                return;
            }
            kickAudio.Delivery.Enqueue(record);
            kickAudio.kickableKickAudioCaptured++;
            Log(kickAudio, host, "capture kick=" + record.kickId + " seq=" + record.eventSeq
                + " requester=" + record.requesterSlot);
        }

        // 只重试 SDK 未接受的目标。旧批次完成前不发后批，保收端 eventSeq 高水位的顺序。
        internal static void Tick(KickAudioState kickAudio, IHost host, uint sessionEpoch, Guid wireSessionId, int hostFloorCounter)
        {
            if (kickAudio.kickableKickAudioEpoch != sessionEpoch || kickAudio.kickableKickAudioSession != wireSessionId
                || kickAudio.kickableKickAudioFloor != hostFloorCounter)
            {
                kickAudio.Delivery.RetireUndelivered();
                kickAudio.kickableKickAudioEpoch = sessionEpoch;
                kickAudio.kickableKickAudioSession = wireSessionId;
                kickAudio.kickableKickAudioFloor = hostFloorCounter;
            }
            if (!kickAudio.Delivery.HasWork()) return;
            if (!host.CanPublish || sessionEpoch == 0 || wireSessionId == Guid.Empty)
            {
                kickAudio.Delivery.RetireUndelivered();
                return;
            }
            kickAudio.Delivery.Deliver(host, host.Buffering);
        }

        internal static void Handle(KickAudioState kickAudio, IHost host, bool isClient, byte revision, byte[] data)
        {
            if (!isClient) return;
            byte ownerSlot;
            KickableKickAudioWire.Record[] records;
            if (!KickableKickAudioWire.TryRead(data, revision, out ownerSlot, out records))
            {
                kickAudio.kickableKickAudioRejected++;
                return;
            }
            Play(kickAudio, host, records, ownerSlot);
        }

        private static void Play(KickAudioState kickAudio, IHost host, KickableKickAudioWire.Record[] records, byte ownerSlot)
        {
            if (records == null) return;
            for (int i = 0; i < records.Length; i++)
            {
                KickableKickAudioWire.Record record = records[i];
                kickAudio.kickableKickAudioReceived++;
                uint highest;
                if (kickAudio.Seen.TryGetValue(ownerSlot, out highest)
                    && unchecked((int)(record.eventSeq - highest)) <= 0)
                {
                    kickAudio.kickableKickAudioDuplicate++;
                    continue;
                }
                kickAudio.Seen[ownerSlot] = record.eventSeq;
                // 原生 emitter 是 host primary；客机上它的位置就是 remotePlayers[0].netPos。
                GameObject emitter;
                Vector3 at;
                if (!host.TryGetReplayEmitter(out emitter, out at))
                {
                    kickAudio.kickableKickAudioMissingEmitter++;
                    continue;
                }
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
                    Log(kickAudio, host, "replay kick=" + record.kickId + " seq=" + record.eventSeq
                        + " requester=" + record.requesterSlot);
                }
                catch (Exception e)
                {
                    kickAudio.kickableKickAudioReplayFailed++;
                    Log(kickAudio, host, "replay failed: " + e.Message);
                }
            }
        }

        // 一次性已注册 emitter，轮转使用（与 #250 的 0xC9 同一做法）。
        internal static GameObject GetEmitter(KickAudioState kickAudio)
        {
            int index = kickAudio.kickableKickAudioEmitterCursor;
            kickAudio.kickableKickAudioEmitterCursor = (kickAudio.kickableKickAudioEmitterCursor + 1) % KickableKickAudioEmitterCount;
            if (kickAudio.Emitters[index] != null) return kickAudio.Emitters[index];
            try
            {
                GameObject emitter = new GameObject("EtgmKickAudio_" + index);
                if (AkSoundEngine.RegisterGameObj(emitter) != AKRESULT.AK_Success)
                {
                    UnityEngine.Object.Destroy(emitter);
                    return null;
                }
                emitter.AddComponent<OwnedAudioEmitter>();
                kickAudio.Emitters[index] = emitter;
                return emitter;
            }
            catch (Exception) { return null; }
        }

        private static void Log(KickAudioState kickAudio, IEtgDiagnosticsSink log, string line)
        {
            if (kickAudio.kickableKickAudioLogLines >= KickableKickAudioLogLimit) return;
            kickAudio.kickableKickAudioLogLines++;
            log.LogBoth("[kick-audio] " + line);
        }
    }
}
