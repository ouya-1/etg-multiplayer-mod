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

        private readonly Dictionary<UnityEngine.Object, PlayerImpactStream> playerImpactStreams
            = new Dictionary<UnityEngine.Object, PlayerImpactStream>();
        private readonly Queue<PlayerImpactPending> playerImpactSendQueue
            = new Queue<PlayerImpactPending>();
        private uint playerImpactNextShotId;
        private ushort playerImpactGeneration;
        private bool playerImpactOriginKnown;
        private Guid playerImpactCaptureWire;
        private uint playerImpactCaptureEpoch;
        private int playerImpactCaptureFloor;
        private int playerImpactCaptureSlot;
        private long playerImpactCaptured, playerImpactOwnerRejected, playerImpactOriginRejects;
        private long playerImpactNameRejected;
        private long playerImpactStreamEvicted, playerImpactOrdinalExhausted, playerImpactCaptureFailures;
        private long playerImpactSendQueueFull, playerImpactSendStale, playerImpactSendOriginChange;
        private long playerImpactCaptureTicks;
        private static bool playerImpactHooksReady, playerImpactCaptureReady;
        private static Type playerImpactProjectileType, playerImpactGameManagerType;
        private static PropertyInfo playerImpactProjectileOwnerProperty;
        private static PropertyInfo playerImpactManagerInstanceProperty, playerImpactManagerPrimaryProperty;
        private static FieldInfo playerImpactManagerInstanceField, playerImpactManagerPrimaryField;
        private static MethodInfo playerImpactGameObjectGetComponentType;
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
                playerImpactProjectileType = AccessTools.TypeByName("Projectile");
                playerImpactGameManagerType = AccessTools.TypeByName("GameManager");
                if (playerImpactProjectileType == null || playerImpactGameManagerType == null)
                    throw new MissingMemberException("Projectile/GameManager type");
                playerImpactProjectileOwnerProperty = playerImpactProjectileType.GetProperty("Owner",
                    BindingFlags.Public | BindingFlags.Instance);
                playerImpactGameObjectGetComponentType = typeof(GameObject).GetMethod("GetComponent",
                    new Type[] { typeof(Type) });
                if (playerImpactProjectileOwnerProperty == null || playerImpactGameObjectGetComponentType == null)
                    throw new MissingMemberException("Projectile.Owner/GameObject.GetComponent(Type)");
                playerImpactManagerInstanceProperty = playerImpactGameManagerType.GetProperty("Instance",
                    BindingFlags.Public | BindingFlags.Static);
                playerImpactManagerInstanceField = playerImpactGameManagerType.GetField("Instance",
                    BindingFlags.Public | BindingFlags.Static);
                playerImpactManagerPrimaryProperty = playerImpactGameManagerType.GetProperty("PrimaryPlayer",
                    BindingFlags.Public | BindingFlags.Instance);
                playerImpactManagerPrimaryField = playerImpactGameManagerType.GetField("PrimaryPlayer",
                    BindingFlags.Public | BindingFlags.Instance);
                if ((playerImpactManagerInstanceProperty == null && playerImpactManagerInstanceField == null)
                    || (playerImpactManagerPrimaryProperty == null && playerImpactManagerPrimaryField == null))
                    throw new MissingMemberException("GameManager.Instance/PrimaryPlayer");
                if (typeof(EtgMultiplayerPlugin).GetMethod("PlayerImpactAudioPostPrefix",
                    BindingFlags.Static | BindingFlags.NonPublic) == null)
                    throw new MissingMemberException("PlayerImpactAudioPostPrefix");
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
        private static void PlayerImpactAudioPostPrefix(object[] __args)
        {
            if (playerImpactNativePlaybackDepth != 0) return;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            try
            {
                if (!playerImpactHooksReady || !playerImpactCaptureReady) return;
                if (__args == null || __args.Length < 2) return;
                string eventName = __args[0] as string;
                GameObject emitter = __args[1] as GameObject;
                if (emitter == null) return;
                string token;
                if (!PlayerImpactAudioWire.TryExtractToken(eventName, out token))
                {
                    if (PlayerImpactAudioWire.HasImpactNameShape(eventName)) plugin.playerImpactNameRejected++;
                    return;
                }
                long started = System.Diagnostics.Stopwatch.GetTimestamp();
                object projectile = playerImpactGameObjectGetComponentType.Invoke(emitter,
                    new object[] { playerImpactProjectileType });
                if (projectile == null) return;
                object owner = playerImpactProjectileOwnerProperty.GetValue(projectile, null);
                object primary = plugin.PlayerImpactPrimaryPlayer();
                if (owner == null || primary == null || !object.ReferenceEquals(owner, primary))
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

        private object PlayerImpactPrimaryPlayer()
        {
            object manager = null;
            try
            {
                if (playerImpactManagerInstanceProperty != null)
                    manager = playerImpactManagerInstanceProperty.GetValue(null, null);
                else if (playerImpactManagerInstanceField != null)
                    manager = playerImpactManagerInstanceField.GetValue(null);
            }
            catch (Exception) { return null; }
            if (manager == null) return null;
            try
            {
                if (playerImpactManagerPrimaryProperty != null)
                    return playerImpactManagerPrimaryProperty.GetValue(manager, null);
                if (playerImpactManagerPrimaryField != null)
                    return playerImpactManagerPrimaryField.GetValue(manager);
            }
            catch (Exception) { }
            return null;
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
            if (playerImpactOriginKnown && playerImpactCaptureWire == wireSessionId
                && playerImpactCaptureEpoch == sessionEpoch
                && playerImpactCaptureFloor == floor && playerImpactCaptureSlot == slot) return true;
            PlayerImpactClearCaptureState();
            playerImpactOriginKnown = true;
            playerImpactCaptureWire = wireSessionId;
            playerImpactCaptureEpoch = sessionEpoch;
            playerImpactCaptureFloor = floor;
            playerImpactCaptureSlot = slot;
            playerImpactGeneration = unchecked((ushort)(playerImpactGeneration + 1));
            return true;
        }

        // session/floor/wire/epoch 变化或会话结束时清空发送队列+流表（RF-4），丢弃如实计数。
        private void PlayerImpactClearCaptureState()
        {
            int dropped = playerImpactSendQueue.Count;
            playerImpactSendQueue.Clear();
            playerImpactStreams.Clear();
            playerImpactOriginKnown = false;
            if (dropped > 0) playerImpactSendOriginChange += dropped;
        }

        private void PlayerImpactCaptureImpact(string token, GameObject emitter, object projectile)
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

        private PlayerImpactStream PlayerImpactStreamFor(object projectile)
        {
            UnityEngine.Object key = projectile as UnityEngine.Object;
            if (key == null) return null;
            PlayerImpactStream stream;
            if (playerImpactStreams.TryGetValue(key, out stream))
            {
                stream.lastSeen = Time.unscaledTime;
                return stream;
            }
            if (playerImpactStreams.Count >= PlayerImpactStreamLimit) PlayerImpactEvictStream();
            if (playerImpactNextShotId == uint.MaxValue)
            {
                playerImpactCaptureFailures++;
                return null;
            }
            stream = new PlayerImpactStream();
            stream.shotId = ++playerImpactNextShotId;
            stream.projectile = key;
            stream.lastSeen = Time.unscaledTime;
            playerImpactStreams[key] = stream;
            return stream;
        }

        private void PlayerImpactEvictStream()
        {
            UnityEngine.Object oldestKey = null;
            float oldest = float.MaxValue;
            foreach (KeyValuePair<UnityEngine.Object, PlayerImpactStream> pair in playerImpactStreams)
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
                playerImpactStreams.Remove(oldestKey);
                playerImpactStreamEvicted++;
            }
            else playerImpactStreams.Clear();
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
                    playerImpactSendOriginChange += dropped;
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
