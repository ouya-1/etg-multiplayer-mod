using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class NativeCorpseOwner
        {
            public AIActor actor;
            public GameObject prefab;
            public ushort entity;
            public int floor, generation;
            public float expires;
        }

        private sealed class NativeCorpseScope
        {
            public NativeCorpseScope previous;
            public NativeCorpseOwner owner;
            public GameObject spawned;
        }

        [ThreadStatic] private static NativeCorpseScope nativeCorpseScope;
        private readonly Dictionary<int, NativeCorpseOwner> nativeCorpseOwners =
            new Dictionary<int, NativeCorpseOwner>();
        private readonly List<int> nativeCorpseOwnerScratch = new List<int>();
        private int nativeCorpseGeneration;
        private bool nativeCorpseHooksInstalled;
        private long nativeCorpseCaptureErrors, nativeCorpsesCaptured;

        private void InstallNativeCorpseHooks(Harmony harmony)
        {
            Type p = typeof(EtgMultiplayerPlugin);
            harmony.Patch(AccessTools.Method(typeof(SpawnManager), "SpawnDebris",
                new Type[] { typeof(GameObject), typeof(Vector3), typeof(Quaternion) }),
                postfix: new HarmonyMethod(p, "NativeCorpseSpawnPostfix"));
            harmony.Patch(AccessTools.Method(typeof(AIActor), "ForceDeath",
                new Type[] { typeof(Vector2), typeof(bool) }),
                prefix: new HarmonyMethod(p, "NativeCorpseDeathPrefix"),
                finalizer: new HarmonyMethod(p, "NativeCorpseDeathFinalizer"));
            nativeCorpseHooksInstalled = true;
        }

        private void NativeCorpseObservationFailed(Exception error)
        {
            if (++nativeCorpseCaptureErrors <= 8) LogBoth("Native corpse observation failed: " + error);
        }

        private bool NativeCorpseOwnerCurrent(NativeCorpseOwner owner)
        {
            return owner != null && nativeCorpseHooksInstalled && !IsClient && hosting && sessionStarted
                && owner.floor == hostFloorCounter && owner.generation == nativeCorpseGeneration
                && BraveTime.ScaledTimeSinceStartup <= owner.expires && CanCreateEnemyDummies();
        }

        private NativeCorpseOwner MakeNativeCorpseOwner(ushort entity, AIActor actor)
        {
            if (!nativeCorpseHooksInstalled || IsClient || !hosting || !sessionStarted
                || !CanCreateEnemyDummies() || actor == null || actor.CorpseObject == null
                || actor.CompanionOwner != null || actor.GetComponent<CompanionController>() != null) return null;
            return new NativeCorpseOwner { actor = actor, prefab = actor.CorpseObject, entity = entity,
                floor = hostFloorCounter, generation = nativeCorpseGeneration, expires = BraveTime.ScaledTimeSinceStartup + 45f };
        }

        // Manual death shows can outlive the enemy-state entry; retain only its exact native identity.
        private void RememberNativeCorpseOwner(ushort entity)
        {
            EnemyState state;
            if (!enemyStates.TryGetValue(entity, out state) || state == null
                || state.floor != hostFloorCounter) return;
            NativeCorpseOwner owner = MakeNativeCorpseOwner(entity, state.actor);
            if (owner == null) return;
            PruneNativeCorpseOwners();
            if (nativeCorpseOwners.Count >= 256 && !nativeCorpseOwners.ContainsKey(entity)) return;
            nativeCorpseOwners[entity] = owner;
        }

        private void PruneNativeCorpseOwners()
        {
            nativeCorpseOwnerScratch.Clear();
            foreach (KeyValuePair<int, NativeCorpseOwner> pair in nativeCorpseOwners)
                if (!NativeCorpseOwnerCurrent(pair.Value) || pair.Value.actor == null)
                    nativeCorpseOwnerScratch.Add(pair.Key);
            foreach (int id in nativeCorpseOwnerScratch) nativeCorpseOwners.Remove(id);
            nativeCorpseOwnerScratch.Clear();
        }

        private void ResetNativeCorpseCapture()
        {
            nativeCorpseGeneration++;
            nativeCorpseOwners.Clear();
            nativeCorpseOwnerScratch.Clear();
        }

        private NativeCorpseOwner FindNativeCorpseOwner(AIActor actor)
        {
            if (actor == null || actor.CompanionOwner != null
                || actor.GetComponent<CompanionController>() != null) return null;
            int id;
            if (TryFindEnemyActor(actor, out id) && id >= 0 && id <= ushort.MaxValue)
                return MakeNativeCorpseOwner((ushort)id, actor);
            foreach (NativeCorpseOwner owner in nativeCorpseOwners.Values)
                if (ReferenceEquals(owner.actor, actor) && NativeCorpseOwnerCurrent(owner)) return owner;
            return null;
        }

        private static void NativeCorpseDeathPrefix(AIActor __instance, out NativeCorpseScope __state)
        {
            __state = new NativeCorpseScope { previous = nativeCorpseScope };
            // An unrelated nested death must not inherit the outer corpse's ownership.
            nativeCorpseScope = null;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            try
            {
                __state.owner = plugin.FindNativeCorpseOwner(__instance);
                if (__state.owner != null) nativeCorpseScope = __state;
            }
            catch (Exception error) { plugin.NativeCorpseObservationFailed(error); }
        }

        private static void NativeCorpseSpawnPostfix(GameObject prefab, GameObject __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            try
            {
                NativeCorpseScope scope = nativeCorpseScope;
                if (scope == null || !plugin.NativeCorpseOwnerCurrent(scope.owner) || __result == null
                    || !ReferenceEquals(prefab, scope.owner.prefab) || scope.spawned != null) return;
                scope.spawned = __result;
            }
            catch (Exception error) { plugin.NativeCorpseObservationFailed(error); }
        }

        private static Exception NativeCorpseDeathFinalizer(Exception __exception, NativeCorpseScope __state)
        {
            try
            {
                EtgMultiplayerPlugin plugin = Instance;
                if (plugin != null && __state != null && __exception == null
                    && plugin.NativeCorpseOwnerCurrent(__state.owner) && __state.spawned != null
                    && StaticReferenceManager.AllCorpses.Contains(__state.spawned))
                    plugin.BindNativeCorpse(__state.owner, __state.spawned);
            }
            catch (Exception error)
            {
                if (Instance != null) Instance.NativeCorpseObservationFailed(error);
            }
            finally { nativeCorpseScope = __state != null ? __state.previous : null; }
            return __exception;
        }

        private void BindNativeCorpse(NativeCorpseOwner owner, GameObject corpse)
        {
            int instance = corpse.GetInstanceID();
            if (corpseEntityByInstance.ContainsKey(instance) || corpseObjectByEntity.ContainsKey(owner.entity)) return;
            corpseEntityByInstance[instance] = owner.entity;
            corpseBoundObjects[instance] = corpse;
            corpseObjectByEntity[owner.entity] = corpse;
            bool gull = RegisterGullOutroSource(owner.entity, corpse);
            nativeCorpseOwners.Remove(owner.entity);
            for (int i = corpseClaims.Count - 1; i >= 0; i--)
                if (corpseClaims[i].entityId == owner.entity) corpseClaims.RemoveAt(i);
            corpseClaimBindingCounter.RecordSuccessfulBinding();
            if (++nativeCorpsesCaptured <= 32)
                LogBoth("Native corpse captured enemy=" + owner.entity + " instance=" + instance
                    + " debris=" + (corpse.GetComponent<DebrisObject>() != null)
                    + " gull=" + gull);
        }
        // Preserve reflection-facing collection fields and their original per-plugin owner.
        internal const byte MsgCorpseState = 0x87;
        // R11（同批续）：尸体的**移除**也要同步——权威端那具被原生销毁/被移出注册表之后，
        // 其余端必须跟着移除（反例 `r1-20260917-192558-684`：A `referenced=0 inRegistry=0`，
        // 而 B/C/D 仍 `referenced=1 inRegistry=1`，客户端那具还能被尸体玩法看到）。
        internal const byte MsgCorpseRemove = 0x88;
        // R10（同批续）：客户端本地踢动要**上行**。反例（`r1-20260917-210438-400`，T06-01 四端）：
        // 客户端在权威端安静时踢自己那具（本地真被推走，读数 `velocityMoved` 12.61~20.14），
        // 四端坐标 spread=1.503——权威端那份一动没动，客户端这一脚既不会回正也不会被别人看到。
        // 处理：客户端发现"本地那具偏离最后一次权威位置超过阈值、且权威端最近没发采样"就上报
        // 一次速度；权威端把同一个原生冲量施加到自己那一份上，之后由既有的运动广播带回四端。
        // 同一次推动只选峰值或慢速兜底之一；收到权威位置后旧峰值作废。
        internal const byte MsgCorpseKick = 0x89;
        internal const int CorpseKickRecordSize = 6;
        // 402 原有形状不变：空 0x89 是新客户端声明，旧主机会直接忽略。仅对声明过的
        // 连接发 [5]=1 的 0x87：首条为 (floor u16, sample u32)，余下最多 59 条位置。
        internal const byte CorpseSequencedState = 1;
        // Extra empty offer: old 402 hosts ignore a slot with the high bit set. Only
        // an opted-in link sees 0x81 (sequenced) or 0x82 (one queried position).
        internal const byte CorpseEchoOffer = 0x80;
        internal const byte CorpseEchoState = CorpseEchoOffer | CorpseSequencedState;
        internal const byte CorpseQueryAnswer = 0x82;
        internal const float CorpseKickReportEpsilon = 0.35f;  // 本地偏离权威位置多少才上报（慢速推动的兜底）
        internal const float CorpseKickQuietSeconds = 0.35f;   // 权威端最近有采样时不上报（那是它在动）
        internal const float CorpseKickRepeatSeconds = 0.5f;   // 同一具相邻两次上报的最小间隔
        // 踢发生在几帧之内：等它停下再按"偏离/时间"反推只剩 0.75 u/s（实测 `r1-20260917-211228-778`：
        // 权威端照这个速度复现，自己那具只挪了 0.06 单位，四端 spread 还是 1.532）。所以按**逐帧速度**
        // 检测这一脚、峰值保持一个短窗口，窗口关上时把峰值上报出去。
        internal const float CorpseKickDetectSpeed = 1.5f;     // 逐帧速度超过它才认为"本地在推这具尸体"
        internal const float CorpseKickPeakSeconds = 0.25f;    // 峰值保持窗口
        internal const float CorpseKickMaxSpeed = 60f;         // 权威端接受的输入速度上限（真实踢动远低于它）
        internal const float CorpseVelocityScale = 10f;        // 速度量化：0.1 单位/秒
        internal const int CorpseRecordSize = 6;
        internal const int CorpseMaxRecordsPerPacket = 60;
        internal const int CorpseRemovalMaxPerPacket = 120;
        internal static readonly int CorpseStateSendLimit = Math.Min(Math.Max(1, (WireProtocol.MaxInnerPayload - 8) / CorpseRecordSize), CorpseMaxRecordsPerPacket);
        internal static readonly int CorpseRemovalSendLimit = Math.Min(Math.Max(1, (WireProtocol.MaxInnerPayload - 8) / 2), CorpseRemovalMaxPerPacket);
        internal const float CorpseSendInterval = 0.1f;
        internal const int CorpseSettleRepeats = 2;
        // 跨过死亡描述符宽限期 (1.5s) 和演出上限 (6s)，不跨楼层/会话。
        internal const float PendingCorpseSeconds = 8f;
        internal const float CorpsePositionScale = 10f;   // 0.1 单位分辨率
        internal const float CorpseMotionEpsilon = 0.02f; // 位移 > 2cm 才算"在动"
        internal const float CorpseClaimSeconds = 8f;     // 权威端认领自己的尸体所用的期限
        // 移除是**一次性**的消息，断流中的那一端收不到就永远留着那具尸体（计划 13.5 该行的
        // 特殊反例："演出中换层/断连/重启"）。所以移除要在窗口内重发：墓碑保留 45 秒、
        // 每 2 秒重播一次，覆盖一次自动重连（原生传输超时 8 秒 + 重新入场的握手）。
        // 接收端对同一个 id 的重复移除是幂等的（找不到就跳过），重播不会造成二次销毁。
        internal const float CorpseRemovalTombstoneSeconds = 45f;
        internal const float CorpseRemovalResendPeriod = 2f;

        internal sealed class CorpsesState
        {
            internal EtgMultiplayer.CorpseReplication flow;
            internal readonly byte[] corpseOfferPacket = new byte[8];
            internal readonly byte[] corpseQueryPacket = new byte[8 + 3 * CorpseKickRecordSize];
            internal bool corpseCanEcho;
            internal uint corpseQuerySequence;
            internal int corpseOffersLeft = 1;
            internal float corpseOfferAt;
            internal bool corpseLegacySeen;
            internal uint corpseSampleSequence;

            internal readonly List<ushort> corpseRemovals = new List<ushort>();
            internal readonly List<int> corpseRemoveScratch = new List<int>();
            internal readonly List<CorpseRemoval> corpseRemovalJournal = new List<CorpseRemoval>();
            internal readonly List<ushort> corpseRemoveIdScratch = new List<ushort>();
            internal readonly byte[][] corpseStatePacketScratch = new byte[CorpseStateSendLimit + 1][];
            internal readonly byte[][] corpseRemovalPacketScratch = new byte[CorpseRemovalSendLimit + 1][];
            internal readonly byte[] corpseKickPacketScratch = new byte[8 + CorpseKickRecordSize];
            internal readonly CorpseSample[] corpseBatch = new CorpseSample[CorpseStateSendLimit];
            internal readonly HashSet<int> corpseScanInstances = new HashSet<int>();
            internal readonly List<int> corpseKickScratch = new List<int>();

            internal float corpseSendTimer;
            internal float corpseRemovalResendTimer;
            internal long corpseSamplesSent, corpseRecordsSent, corpseRecordsReceived,
                corpseFollowersMoved, corpseFollowMissing, corpseSamplesSkipped,
                corpseRemovalsSent, corpseRemovalsReceived, corpseFollowersRemoved, corpseRemovalsResent,
                corpseDyingSamplesSent;
        }

        private readonly CorpsesState corpsesState = new CorpsesState();

        internal sealed class CorpseRemoval
        {
            public ushort entityId;
            public float firstSentAt;
        }

        internal struct CorpseClaim
        {
            public ushort entityId;
            public Vector2 at;
            public float expireAt;
        }

        // 权威端：尸体实例 -> 实体 id
        private readonly Dictionary<int, ushort> corpseEntityByInstance = new Dictionary<int, ushort>();
        private readonly List<CorpseClaim> corpseClaims = new List<CorpseClaim>();
        private readonly Dictionary<int, GameObject> corpseBoundObjects = new Dictionary<int, GameObject>();
        internal struct CorpseSample
        {
            public readonly ushort id;
            public readonly Vector2 at;
            public readonly short x, y;
            public readonly bool dying;
            public int repeats;

            public CorpseSample(ushort id, Vector2 at, bool dying)
            {
                this.id = id;
                this.at = at;
                x = QuantiseCorpsePosition(at.x);
                y = QuantiseCorpsePosition(at.y);
                this.dying = dying;
                repeats = CorpseSettleRepeats;
            }
        }

        internal sealed class CorpseDelivery
        {
            public uint binding, generation;
            public bool sequenced, echo;
            public readonly Dictionary<ushort, CorpseSample> last = new Dictionary<ushort, CorpseSample>();
            public readonly Dictionary<ushort, uint> queries = new Dictionary<ushort, uint>();
            public readonly List<CorpseKickEvent> kicks = new List<CorpseKickEvent>();

            public bool DuplicateKick(ushort id, uint motion, float now)
            {
                bool duplicate = false;
                for (int i = kicks.Count - 1; i >= 0; i--)
                {
                    CorpseKickEvent prior = kicks[i];
                    if (now - prior.at >= CorpseKickRepeatSeconds)
                    {
                        kicks[i] = kicks[kicks.Count - 1];
                        kicks.RemoveAt(kicks.Count - 1);
                    }
                    else if (prior.id == id && prior.motion == motion) duplicate = true;
                }
                return duplicate;
            }

            public void Reset()
            {
                last.Clear();
                queries.Clear();
                kicks.Clear();
                sequenced = echo = false;
            }
        }
        private readonly CorpseDelivery[] corpseDeliveries = new CorpseDelivery[MaxPeers + 1];
        private readonly List<CorpseSample> corpsePositions = new List<CorpseSample>();
        internal struct CorpseCandidate
        {
            public GameObject body;
            public Vector2 at;
            public int instance, next;
        }
        private readonly List<CorpseCandidate> corpseScan = new List<CorpseCandidate>();
        private readonly Dictionary<long, int> corpseBuckets = new Dictionary<long, int>();
        internal struct CorpseFollower
        {
            public GameObject body;
            public DebrisObject debris;
        }
        // 客户端：实体 id -> 本端那具副本
        private readonly Dictionary<int, CorpseFollower> corpseFollowers = new Dictionary<int, CorpseFollower>();
        internal struct PendingCorpsePosition
        {
            public ushort floor;
            public Vector2 at;
            public float until;
            public bool dyingAligned;
        }
        private readonly Dictionary<int, PendingCorpsePosition> pendingCorpsePositions =
            new Dictionary<int, PendingCorpsePosition>();
        // 水位属于本层实体，不跟待用位置一起过期，也不随死亡演出交给真尸体而丢失。
        internal struct CorpseStamp
        {
            public ushort floor;
            public uint sequence;
        }
        private readonly Dictionary<int, CorpseStamp> corpseStamps = new Dictionary<int, CorpseStamp>();
        // A matching query echo at the unchanged position is the only confirmation.
        internal struct CorpseRefresh
        {
            public Vector2 at;
            public float due;
            public uint query;
            public bool legacyQueried;

            public CorpseRefresh(Vector2 at)
            {
                this.at = at;
                due = Time.unscaledTime + CorpseKickRepeatSeconds;
                query = 0;
                legacyQueried = false;
            }
        }
        private readonly Dictionary<int, CorpseRefresh> corpseRefreshAt = new Dictionary<int, CorpseRefresh>();
        // 权威端：实体 id -> 已绑定的那一具（踢动输入要按实体 id 找回对象）
        private readonly Dictionary<int, GameObject> corpseObjectByEntity = new Dictionary<int, GameObject>();
        // 慢速位移从上次对齐或成功上报的位置起算；静默时间只认权威对齐。
        private readonly Dictionary<int, Vector2> corpseKickOrigin = new Dictionary<int, Vector2>();
        private readonly Dictionary<int, float> corpseFollowerAlignedAt = new Dictionary<int, float>();
        private readonly Dictionary<int, float> corpseFollowerReportedAt = new Dictionary<int, float>();
        private readonly Dictionary<int, Vector2> corpseFollowerLastPos = new Dictionary<int, Vector2>();
        private readonly Dictionary<int, Vector2> corpseKickPeak = new Dictionary<int, Vector2>();
        private readonly Dictionary<int, float> corpseKickPeakUntil = new Dictionary<int, float>();
        // 402 has no kick nonce. Compare exact wire motion and entity within a single
        // origin's repeat window, not approximate velocity across unrelated players.
        internal struct CorpseKickEvent
        {
            public ushort id;
            public uint motion;
            public float at;
        }

        // Lifetime diagnostic: floor/session cleanup retires bindings, not their count.
        internal sealed class CorpseClaimBindingCounterCore
        {
            private long completedCorpseClaimBindings;
            public long Bound { get { return completedCorpseClaimBindings; } }
            public void RecordSuccessfulBinding() { completedCorpseClaimBindings++; }
        }

        private readonly CorpseClaimBindingCounterCore corpseClaimBindingCounter = new CorpseClaimBindingCounterCore();
        private long corpseClaimsBound { get { return corpseClaimBindingCounter.Bound; } }
        private long corpseKicksReported, corpseKicksReceived, corpseKicksApplied,
            corpseKicksDeduped, corpseDyingSamplesApplied;

        internal sealed class CorpsePort
        {
            private readonly EtgMultiplayerPlugin owner;
            internal CorpsePort(EtgMultiplayerPlugin owner) { this.owner = owner; }
            internal CorpsesState corpsesState { get { return owner.corpsesState; } }
            internal Dictionary<int, ushort> corpseEntityByInstance { get { return owner.corpseEntityByInstance; } }
            internal List<CorpseClaim> corpseClaims { get { return owner.corpseClaims; } }
            internal Dictionary<int, GameObject> corpseBoundObjects { get { return owner.corpseBoundObjects; } }
            internal CorpseDelivery[] corpseDeliveries { get { return owner.corpseDeliveries; } }
            internal List<CorpseSample> corpsePositions { get { return owner.corpsePositions; } }
            internal List<CorpseCandidate> corpseScan { get { return owner.corpseScan; } }
            internal Dictionary<long, int> corpseBuckets { get { return owner.corpseBuckets; } }
            internal Dictionary<int, CorpseFollower> corpseFollowers { get { return owner.corpseFollowers; } }
            internal Dictionary<int, PendingCorpsePosition> pendingCorpsePositions { get { return owner.pendingCorpsePositions; } }
            internal Dictionary<int, CorpseStamp> corpseStamps { get { return owner.corpseStamps; } }
            internal Dictionary<int, CorpseRefresh> corpseRefreshAt { get { return owner.corpseRefreshAt; } }
            internal Dictionary<int, GameObject> corpseObjectByEntity { get { return owner.corpseObjectByEntity; } }
            internal Dictionary<int, Vector2> corpseKickOrigin { get { return owner.corpseKickOrigin; } }
            internal Dictionary<int, float> corpseFollowerAlignedAt { get { return owner.corpseFollowerAlignedAt; } }
            internal Dictionary<int, float> corpseFollowerReportedAt { get { return owner.corpseFollowerReportedAt; } }
            internal Dictionary<int, Vector2> corpseFollowerLastPos { get { return owner.corpseFollowerLastPos; } }
            internal Dictionary<int, Vector2> corpseKickPeak { get { return owner.corpseKickPeak; } }
            internal Dictionary<int, float> corpseKickPeakUntil { get { return owner.corpseKickPeakUntil; } }
            internal CorpseClaimBindingCounterCore corpseClaimBindingCounter { get { return owner.corpseClaimBindingCounter; } }
            internal long corpseKicksReported { get { return owner.corpseKicksReported; } set { owner.corpseKicksReported = value; } }
            internal long corpseKicksReceived { get { return owner.corpseKicksReceived; } set { owner.corpseKicksReceived = value; } }
            internal long corpseKicksApplied { get { return owner.corpseKicksApplied; } set { owner.corpseKicksApplied = value; } }
            internal long corpseKicksDeduped { get { return owner.corpseKicksDeduped; } set { owner.corpseKicksDeduped = value; } }
            internal long corpseDyingSamplesApplied { get { return owner.corpseDyingSamplesApplied; } set { owner.corpseDyingSamplesApplied = value; } }
            internal long corpseClaimsBound { get { return owner.corpseClaimsBound; } }
            internal bool hosting { get { return owner.hosting; } }
            internal bool sessionStarted { get { return owner.sessionStarted; } }
            internal bool HasManualPeer { get { return owner.HasManualPeer; } }
            internal bool TransportReady { get { return owner.TransportReady; } }
            internal byte mySlot { get { return owner.mySlot; } }
            internal uint currentEnvelopeBinding { get { return owner.currentEnvelopeBinding; } }
            internal PeerHandle manualPeer { get { return owner.manualPeer; } }
            internal Dictionary<PeerHandle, Peer> peers { get { return owner.peers; } }
            internal void RememberNativeCorpseOwner(ushort id) { owner.RememberNativeCorpseOwner(id); }
            internal void RegisterGullOutroReplica(int id, GameObject go) { owner.RegisterGullOutroReplica(id, go); }
            internal bool RegisterGullOutroSource(int id, GameObject go) { return owner.RegisterGullOutroSource(id, go); }
            internal void ResetNativeCorpseCapture() { owner.ResetNativeCorpseCapture(); }
            internal void ClearGullOutro() { owner.ClearGullOutro(); }
            internal void PruneNativeCorpseOwners() { owner.PruneNativeCorpseOwners(); }
            internal void LogBoth(string text) { owner.LogBoth(text); }
            internal uint LocalOriginBinding() { return owner.LocalOriginBinding(); }
            internal ushort CurrentWorldFloor() { return owner.CurrentWorldFloor(); }
            internal bool PeerSendable(PeerHandle peer) { return owner.PeerSendable(peer); }
            internal void BroadcastWorldPacket(byte[] data) { owner.BroadcastWorldPacket(data); }
            internal AIActor EnemyVfxDyingBodyFor(ushort id) { return owner.EnemyVfxDyingBodyFor(id); }
            internal SendResult TrySendWorldPacketToPeer(byte[] data, PeerHandle peer) { return owner.TrySendWorldPacketToPeer(data, peer); }
            internal static bool Finite(float x) { return EtgMultiplayerPlugin.IsFinite(x); }
            internal const float Timeout = EtgMultiplayerPlugin.PeerTimeout;
            internal const byte Revision = EtgMultiplayerPlugin.ProtocolRevision;
            internal bool HasNativeOwner(ushort id) { return owner.nativeCorpseOwners.ContainsKey(id); }
            internal bool DyingEmpty { get { return owner.enemyVfxDying.Count == 0; } }
            internal bool WaitingForWorld { get { return owner.gunSoulReset != null && owner.gunSoulReset.worldStarted && owner.gunSoulReset.frame.phase < 3; } }
            internal void CollectDying(EtgMultiplayer.CorpseReplication flow)
            {
                foreach (KeyValuePair<ushort, EnemyVfxDyingBody> pair in owner.enemyVfxDying)
                    flow.AddDying(pair.Key, pair.Value != null ? pair.Value.actor : null);
            }
        }
        private EtgMultiplayer.CorpseReplication CorpseFlow
        {
            get { return corpsesState.flow ?? (corpsesState.flow = new EtgMultiplayer.CorpseReplication(new CorpsePort(this))); }
        }
        private void NoteCorpseClaim(ushort entityId, Vector2 at) { CorpseFlow.NoteCorpseClaim(entityId, at); }
        private void RegisterCorpseFollower(int entityId, GameObject corpse) { CorpseFlow.RegisterCorpseFollower(entityId, corpse); }
        private void ReleaseCorpseFollowers() { CorpseFlow.ReleaseCorpseFollowers(); }
        private void ResetCorpseState(string reason) { CorpseFlow.ResetCorpseState(reason); }
        private void TickCorpseSync(float dt) { CorpseFlow.TickCorpseSync(dt); }
        private CorpseDelivery CorpseDeliveryFor(Peer peer) { return CorpseFlow.CorpseDeliveryFor(peer); }
        private void SendCorpsePositions(bool corpseDue) { CorpseFlow.SendCorpsePositions(corpseDue); }
        private static long CorpseCell(int x, int y) { return EtgMultiplayer.CorpseReplication.CorpseCell(x, y); }
        private void FillCorpseScan() { CorpseFlow.FillCorpseScan(); }
        private int TakeCorpseCandidate(Vector2 at) { return CorpseFlow.TakeCorpseCandidate(at); }
        private void SendCorpseRemovals() { CorpseFlow.SendCorpseRemovals(); }
        private void ResendCorpseRemovals() { CorpseFlow.ResendCorpseRemovals(); }
        private int SendCorpseRemovalIds(List<ushort> ids) { return CorpseFlow.SendCorpseRemovalIds(ids); }
        private void HandleCorpseRemove(byte[] data) { CorpseFlow.HandleCorpseRemove(data); }
        private void SendCorpseStatePacket(int count, PeerHandle target, CorpseDelivery delivery, uint query = 0) { CorpseFlow.SendCorpseStatePacket(count, target, delivery, query); }
        private static short QuantiseCorpseDirection(float value) { return EtgMultiplayer.CorpseReplication.QuantiseCorpseDirection(value); }
        private static short QuantiseCorpsePosition(float value) { return EtgMultiplayer.CorpseReplication.QuantiseCorpsePosition(value); }
        private void HandleCorpseState(byte[] data) { CorpseFlow.HandleCorpseState(data); }
        private bool ReadPendingCorpsePosition(int id, out PendingCorpsePosition pending) { return CorpseFlow.ReadPendingCorpsePosition(id, out pending); }
        private void ReplayPendingDyingPosition(int id) { CorpseFlow.ReplayPendingDyingPosition(id); }
        private bool AlignDyingCorpse(int id, Vector2 at) { return CorpseFlow.AlignDyingCorpse(id, at); }
        private void AlignCorpseFollower(int entityId, CorpseFollower follower, Vector2 at, uint query = 0) { CorpseFlow.AlignCorpseFollower(entityId, follower, at, query); }
        private void SetCorpseKickBaseline(int id, Vector2 at) { CorpseFlow.SetCorpseKickBaseline(id, at); }
        private void ForgetCorpseFollower(int id) { CorpseFlow.ForgetCorpseFollower(id); }
        private void TickCorpseKickReports(float dt) { CorpseFlow.TickCorpseKickReports(dt); }
        private bool SendCorpseKick(int entityId, Vector2 velocity) { return CorpseFlow.SendCorpseKick(entityId, velocity); }
        private bool SendCorpseInput(byte[] packet, int entityId, short vx, short vy, bool echo = false) { return CorpseFlow.SendCorpseInput(packet, entityId, vx, vy, echo); }
        private void HandleCorpseKick(byte[] data, Peer sender = null) { CorpseFlow.HandleCorpseKick(data, sender); }
        private static short QuantiseCorpseVelocity(float value) { return EtgMultiplayer.CorpseReplication.QuantiseCorpseVelocity(value); }
        private string DescribeCorpseSync() { return CorpseFlow.DescribeCorpseSync(); }

    }
}
