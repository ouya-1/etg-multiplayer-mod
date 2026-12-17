using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // #250 捕获端：自带 AkSoundEngine.PostEvent prefix 安装（不依赖 #220 gun 形状门、
        // 不改 src/EtgMultiplayerAuthoredAudioCapture.cs）。判定顺序=常量名形状→Projectile 组件
        // →Owner==GameManager.Instance.PrimaryPlayer；命中后才取位置/入队。
        private const int PlayerImpactStreamLimit = 256;
        private const int PlayerImpactSendQueueLimit = 64;
        private const float PlayerImpactSendStaleSeconds = 0.25f;

        private sealed class PlayerImpactStream
        {
            internal uint shotId;
            internal ushort ordinal;
            internal float lastSeen;
            internal UnityEngine.Object projectile;
        }

        private struct PlayerImpactPending
        {
            internal uint shotId;
            internal ushort ordinal;
            internal ushort generation;
            internal byte ownerSlot;
            internal uint sourceMillis;
            internal float x, y, z;
            internal float enqueuedAt;
            internal string token;
        }

        private sealed class AuthoredAudioPlayerImpactCaptureTailState
        {
            internal readonly Dictionary<UnityEngine.Object, PlayerImpactStream> playerImpactStreams
                = new Dictionary<UnityEngine.Object, PlayerImpactStream>();
            internal uint playerImpactNextShotId;
            internal Guid playerImpactCaptureWire;
            internal uint playerImpactCaptureEpoch;
            internal int playerImpactCaptureFloor;
            internal long playerImpactSendOriginChange;
        }
        private readonly AuthoredAudioPlayerImpactCaptureTailState impactCaptureTail
            = new AuthoredAudioPlayerImpactCaptureTailState();

        private readonly Queue<PlayerImpactPending> playerImpactSendQueue
            = new Queue<PlayerImpactPending>();
        private ushort playerImpactGeneration;
        private bool playerImpactOriginKnown;
        private int playerImpactCaptureSlot;
        private long playerImpactCaptured, playerImpactOwnerRejected, playerImpactOriginRejects;
        private long playerImpactNameRejected;
        private long playerImpactStreamEvicted, playerImpactOrdinalExhausted, playerImpactCaptureFailures;
        private long playerImpactSendQueueFull, playerImpactSendStale;
        private long playerImpactCaptureTicks;
        private static bool playerImpactHooksReady, playerImpactCaptureReady;
        // 自有等价 playback-depth 守卫（O-v3-1：不引用 Capture.cs 私有符号）。
        [ThreadStatic] private static int playerImpactNativePlaybackDepth;

        // W-7 由 Mod.cs 安装点调用；内部自行 try/catch，失败只经 LogBoth 诊断，不影响启动。
        private void PlayerImpactAudioInstall(Action<string> log)
        {
            playerImpactHooksReady = false;
            playerImpactCaptureReady = false;
            try
            {
                MethodInfo post = AccessTools.Method(typeof(AkSoundEngine), "PostEvent",
                    new Type[] { typeof(string), typeof(GameObject) });
                if (post == null || !post.IsStatic || post.ReturnType != typeof(uint))
                    throw new MissingMemberException("AkSoundEngine.PostEvent(string,GameObject)");
                Harmony harmony = new Harmony("etgm.player-impact-audio");
                harmony.Patch(post,
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PlayerImpactAudioPostPrefix"));
                playerImpactHooksReady = true;
                playerImpactCaptureReady = true;
                if (log != null) log("Player impact audio capture installed");
            }
            catch (Exception e)
            {
                playerImpactHooksReady = false;
                playerImpactCaptureReady = false;
                if (log != null)
                {
                    try { log("Player impact audio install failed: " + e.Message); }
                    catch (Exception) { }
                }
            }
        }

        // Harmony prefix：绝不允许抛异常穿透到原生 PostEvent 调用。
        private static void PlayerImpactAudioPostPrefix(string __0, GameObject __1)
        {
            if (playerImpactNativePlaybackDepth != 0) return;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            try
            {
                if (!playerImpactHooksReady || !playerImpactCaptureReady) return;
                string eventName = __0;
                GameObject emitter = __1;
                if (emitter == null) return;
                string token;
                if (!PlayerImpactAudioWire.TryExtractToken(eventName, out token))
                {
                    if (PlayerImpactAudioWire.HasImpactNameShape(eventName)) plugin.playerImpactNameRejected++;
                    return;
                }
                long started = System.Diagnostics.Stopwatch.GetTimestamp();
                Projectile projectile = emitter.GetComponent<Projectile>();
                if (projectile == null) return;
                GameManager manager = GameManager.HasInstance ? GameManager.Instance : null;
                PlayerController primary = manager == null ? null : manager.PrimaryPlayer;
                if (primary == null || !object.ReferenceEquals(projectile.Owner, primary))
                {
                    plugin.playerImpactOwnerRejected++;
                    return;
                }
                plugin.PlayerImpactCaptureImpact(token, emitter, projectile);
                plugin.playerImpactCaptureTicks += System.Diagnostics.Stopwatch.GetTimestamp() - started;
            }
            catch (Exception)
            {
                EtgMultiplayerPlugin failed = Instance;
                if (failed != null) failed.playerImpactCaptureFailures++;
            }
        }

        // 发送侧 origin 世代：session/wire/epoch/floor/slot 变更 → generation+1 并清空发送队列+流表。
        private bool PlayerImpactRefreshOrigin()
        {
            if (!sessionStarted || wireSessionId == Guid.Empty || sessionEpoch == 0) return false;
            if (IsClient)
            {
                if (mySlot <= 0 || !HasManualPeer) return false;
            }
            else if (!hosting) return false;
            int slot = IsClient ? mySlot : 0;
            int floor = IsClient ? myFloor : hostFloorCounter;
            if (playerImpactOriginKnown && impactCaptureTail.playerImpactCaptureWire == wireSessionId
                && impactCaptureTail.playerImpactCaptureEpoch == sessionEpoch
                && impactCaptureTail.playerImpactCaptureFloor == floor && playerImpactCaptureSlot == slot) return true;
            PlayerImpactClearCaptureState();
            playerImpactOriginKnown = true;
            impactCaptureTail.playerImpactCaptureWire = wireSessionId;
            impactCaptureTail.playerImpactCaptureEpoch = sessionEpoch;
            impactCaptureTail.playerImpactCaptureFloor = floor;
            playerImpactCaptureSlot = slot;
            playerImpactGeneration = unchecked((ushort)(playerImpactGeneration + 1));
            return true;
        }

        // session/floor/wire/epoch 变化或会话结束时清空发送队列+流表（RF-4），丢弃如实计数。
        private void PlayerImpactClearCaptureState()
        {
            int dropped = playerImpactSendQueue.Count;
            playerImpactSendQueue.Clear();
            impactCaptureTail.playerImpactStreams.Clear();
            playerImpactOriginKnown = false;
            if (dropped > 0) impactCaptureTail.playerImpactSendOriginChange += dropped;
        }

        private void PlayerImpactCaptureImpact(string token, GameObject emitter, Projectile projectile)
        {
            if (!PlayerImpactRefreshOrigin())
            {
                playerImpactOriginRejects++;
                return;
            }
            PlayerImpactStream stream = PlayerImpactStreamFor(projectile);
            if (stream == null) return;
            if (stream.ordinal == ushort.MaxValue)
            {
                playerImpactOrdinalExhausted++;
                return;
            }
            float now = Time.unscaledTime;
            stream.ordinal = unchecked((ushort)(stream.ordinal + 1));
            stream.lastSeen = now;
            // 发送队列有界：满则丢最旧（计数），不阻塞捕获路径。
            if (playerImpactSendQueue.Count >= PlayerImpactSendQueueLimit)
            {
                playerImpactSendQueue.Dequeue();
                playerImpactSendQueueFull++;
            }
            Vector3 position = emitter.transform.position;
            PlayerImpactPending pending;
            pending.shotId = stream.shotId;
            pending.ordinal = stream.ordinal;
            pending.generation = playerImpactGeneration;
            pending.ownerSlot = (byte)playerImpactCaptureSlot;
            pending.sourceMillis = (uint)(now * 1000f);
            pending.x = position.x;
            pending.y = position.y;
            pending.z = position.z;
            pending.enqueuedAt = now;
            pending.token = token;
            playerImpactSendQueue.Enqueue(pending);
            playerImpactCaptured++;
        }

        private PlayerImpactStream PlayerImpactStreamFor(Projectile projectile)
        {
            PlayerImpactStream stream;
            if (impactCaptureTail.playerImpactStreams.TryGetValue(projectile, out stream))
            {
                stream.lastSeen = Time.unscaledTime;
                return stream;
            }
            if (impactCaptureTail.playerImpactStreams.Count >= PlayerImpactStreamLimit) PlayerImpactEvictStream();
            if (impactCaptureTail.playerImpactNextShotId == uint.MaxValue)
            {
                playerImpactCaptureFailures++;
                return null;
            }
            stream = new PlayerImpactStream();
            stream.shotId = ++impactCaptureTail.playerImpactNextShotId;
            stream.projectile = projectile;
            stream.lastSeen = Time.unscaledTime;
            impactCaptureTail.playerImpactStreams[projectile] = stream;
            return stream;
        }

        private void PlayerImpactEvictStream()
        {
            UnityEngine.Object oldestKey = null;
            float oldest = float.MaxValue;
            foreach (KeyValuePair<UnityEngine.Object, PlayerImpactStream> pair in impactCaptureTail.playerImpactStreams)
            {
                if (pair.Value == null) continue;
                if (pair.Value.lastSeen < oldest)
                {
                    oldest = pair.Value.lastSeen;
                    oldestKey = pair.Key;
                }
            }
            if (oldestKey != null)
            {
                impactCaptureTail.playerImpactStreams.Remove(oldestKey);
                playerImpactStreamEvicted++;
            }
            else impactCaptureTail.playerImpactStreams.Clear();
        }

        // 每帧捕获侧：origin 失效丢弃队列；发送前清 >250ms 的滞留记录（无 ACK、不重传）。
        private void PlayerImpactTickCapture()
        {
            if (!PlayerImpactRefreshOrigin())
            {
                if (playerImpactSendQueue.Count > 0)
                {
                    int dropped = playerImpactSendQueue.Count;
                    playerImpactSendQueue.Clear();
                    impactCaptureTail.playerImpactSendOriginChange += dropped;
                }
                return;
            }
            float now = Time.unscaledTime;
            while (playerImpactSendQueue.Count > 0)
            {
                PlayerImpactPending head = playerImpactSendQueue.Peek();
                if (now - head.enqueuedAt <= PlayerImpactSendStaleSeconds) break;
                playerImpactSendQueue.Dequeue();
                playerImpactSendStale++;
            }
        }
    }
}
