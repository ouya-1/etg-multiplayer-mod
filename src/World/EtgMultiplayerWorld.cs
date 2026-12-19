using System;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Net;
using System.Text;
using Dungeonator;
using UnityEngine;
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin : IEtgWorldPacketRoute
    {
        // These synchronous ports accept the caller's existing buffer. The two
        // receive ports are for admitted inner packets, not raw network ingress.
        void IEtgWorldPacketRoute.SendWorldPacket(byte[] packet, PeerHandle target)
        {
            SendWorldPacket(packet, target);
        }

        bool IEtgWorldPacketRoute.BroadcastWorldPacket(byte[] packet)
        {
            return BroadcastWorldPacket(packet);
        }

        void IEtgWorldPacketRoute.HandleAdmittedUpstream(byte[] packet, PeerHandle source)
        {
            HandleClientWorldPacket(packet, source);
        }

        void IEtgWorldPacketRoute.HandleAdmittedDownstream(byte[] packet, PeerHandle source)
        {
            // Keep the ACK lease around the physical HandleWorldPacket Harmony entry.
            DispatchClientWorldPacket(packet, source);
        }

        // 清单裁定：这里原先是与 `WireProtocol.MsgWorldEnvelope` 并列的第二个 `0x0F` 字面量（双声明）。
        // 值不变、线格式不变，改成**别名**指向协议层那一份，避免两处各自漂移。
        private const byte MsgWorldEnvelope = WireProtocol.MsgWorldEnvelope;
        private const byte MsgEnemyRequest = ActorPacketWire.MsgEnemyRequest;
        // R10.3 (plan 13.4): host->client, [6]=count then 6B/entity (2B id, 1B quantised damage
        // direction, 1B killing damage types, 1B damage category, 1B flags), [7]=revision.  It carries the
        // *inputs* of the clip decision the authority's native chain already made, never a clip name, a
        // strength or an object reference: every receiver re-runs the same native order against its own
        // copy of the enemy's library.  The type sits next to the enemy family it belongs to and is
        // otherwise unassigned (0x60 is the life message, so the family's own gap is the correct slot).
        // 0x1A 的真源在 `DeathStreamWire`（Revision 65：本消息带包尾 streamSeq，判长真源同处）。
        private const byte MsgEnemyDeath = DeathStreamWire.MsgEnemyDeath;
        // R2/protocol 18: the envelope is the 36-byte identity header from
        // WireProtocol; the previous 12-byte form is refused by the decoder.
        private const int WorldEnvelopeSize = WireProtocol.EnvelopeSize;
        private long envelopeRejects { get { return sessionAdmission.EnvelopeRejects; } }
        // E7：会话/纪元门里按内层类型分开累计的永久计数（清会话也不清零）。
        private long envDeathEpochRejectsEver, envRemoveEpochRejectsEver;
        private long envelopeSessionRejects;
        private long envelopeFloorRejects;
        // The goop op family inside those two gates.  Before this the only visible number was the
        // gate total: a receiver that dropped 113 datagrams in one floor transition, ~37 of them op
        // datagrams (up to 14 ops each = the 524 op ids one client never applied while its own
        // counters stayed clean), left no trace of *which* family it lost.
        private long envSessionGoopOpRejects;
        private long envFloorGoopOpRejects;
        private long envelopeOriginRejects;
        private long envelopedPosePacketsIn;
        private readonly byte[][] envelopeBorrowBuffers = new byte[WireProtocol.MaxInnerPayload + 1][];

        private static bool CanBorrowEnvelopeInner(byte innerType)
        {
            return innerType == 0x30    // MsgProjectileSnapshot
                || innerType == 0x77    // MsgPlayerShots
                || innerType == 0x10    // MsgEnemySnap
                || innerType == 0x31    // MsgProjectileRemove
                || innerType == 0x86    // MsgGoopBaselineApplied/Refused: decoded synchronously, never retained
                || innerType == 0xE2    // MsgGhostShotIntent: decoded to a value before any view callbacks
                || innerType == MsgVitalsReport || innerType == MsgVitalsSnapshot
                || innerType == MsgBossState || innerType == MsgRoomState || innerType == MsgSpectrePhase
                || innerType == MsgRunStats || innerType == EnemyHealthWire.Message
                || innerType == MsgCorpseState || innerType == MsgCorpseRemove
                || innerType == MsgCorpseKick || innerType == MsgCorpseBlastFx
                || innerType == MsgSuperhotReport || innerType == MsgSuperhotState
                || innerType == MsgEnemyHitAck || innerType == MsgPlayerShotEnds
                || innerType == MsgBlankAck // synchronous, never queued or retained
                || innerType == WireProtocol.MsgEnemyHitBatchAck
                || innerType == WireProtocol.MsgPlayerPoseBatch // synchronous, copies each entry before ingestion
                || innerType == MsgPlayerViewport || innerType == MsgEnvironmentState
                || innerType == MsgEnemyStatus || innerType == EnemyFormWire.Message
                || innerType == EnemyVfxWire.Message || innerType == EnemySubPartsWire.Message
                || innerType == EnemyChildAnimWire.Message || innerType == EnemyChildAnimatorWire.Message
                || innerType == EnemyChildAnimationWire.Message || innerType == EnemyChildPoseWire.Message;
        }

        private byte[] BorrowEnvelopeInnerBuffer(int length)
        {
            if (length < 0 || length >= envelopeBorrowBuffers.Length) return new byte[length];
            byte[] buffer = envelopeBorrowBuffers[length];
            if (buffer == null)
            {
                buffer = new byte[length];
                envelopeBorrowBuffers[length] = buffer;
            }
            return buffer;
        }
        // Lifecycle bounds for the enemy caches (plan 6.4 / 7.1): every dedup set,
        // pending slot and tombstone needs a cap and an expiry, and a tombstone may
        // not be thrown away just because a cap was reached while a late packet can
        // still reference it.
        private const int MaxPendingEnemyPoses = 4096;
        private const int MaxPendingEnemySpawns = 512;
        private const int MaxMissingEnemyIds = 1024;
        private const int MaxEnemyTombstones = 8192;
        private const float PendingEnemyPoseSeconds = 15f;
        private const float EnemyTombstoneSeconds = 600f;
        // id -> burial time
        private readonly Dictionary<int, float> removedEnemyIds = new Dictionary<int, float>();
        private readonly HashSet<int> missingEnemyIds = new HashSet<int>();
        private readonly Dictionary<int, PendingEnemyPose> pendingEnemyPoses = new Dictionary<int, PendingEnemyPose>();
        private readonly Dictionary<int, float> pendingEnemySpawnAt = new Dictionary<int, float>();
        private readonly List<int> scratchEnemyIds = new List<int>();
        private long enemyPoseExpiries;
        private long enemyPoseRejects;
        // Cumulative (never window-reset) count of samples dropped because their
        // per-entity sequence was not newer than the one already applied.  The
        // profiler's profileStaleSamples is a per-10s-window figure, so an
        // end-to-end check that a deliberately replayed sample was rejected
        // needs this session-scoped total.
        private long enemyStaleRejects;
        private long enemySpawnEvictions;
        private long enemyTombstoneEvictions;
        private readonly EnemyReplicaRecoveryCore enemyReplicaRecovery = new EnemyReplicaRecoveryCore();

        private sealed class WorldCacheState
        {
            public float enemyCacheMaintainAt;
            public float enemyCacheLogAt;
            public long lastEnemyCacheLogTotal;
            public readonly List<int> scratchGraceIds = new List<int>();
            public int staleReplicaLogs;
            public long terminalDescriptorReplies, terminalDescriptorRejects;
            // R6-P03: control-class reservations refused (should stay 0 - control
            // keeps its own share, see the work-class block in the governor).
            public long terminalReserveRefusals;
            public long deadEnemyGuidEvictions;
            public readonly List<int> enemyRecoveryIds = new List<int>(100);
            public float catalogRequestTimer;
            public bool catalogBroadcastPending;
            public int catalogBroadcastCursor;
            public long catalogBroadcastChunks;
            public long catalogBroadcastDeferred, catalogBroadcastSkipped;
            public long catalogRequestsSent, catalogInstalls;
            public long terminalDescriptorCatalogMisses;
            public string catalogRequestReason = string.Empty;
        }

        private readonly WorldCacheState worldCache = new WorldCacheState();

        private long enemyRecoveryRequestsSent;
        // P3-2：陈旧复制体回收请求数（诊断用）。
        private long staleReplicaRequests;
        // P3-2：无描述符的补偿移除直接销毁复制体的次数。
        private long enemyReplicasDiscarded;
        // P3-2：终结后兜底复核（3s 后仍在的复制体强制销毁）与其次数。
        private long replicaDiscardFallbacks;
        // A terminal that arrives before its death descriptor must not cost this end its corpse:
        // the removal handler buries the id (`BuryEnemyId`), so a descriptor arriving a frame or two
        // later is written off by the tombstone check in `HandleEnemyDeath` while the body was
        // already destroyed.  Measured on `r1-20260921-030100-850`: B `miss2` with `corpse=0`
        // (both poison-death PRODUCT-FAILs) while C/D lost a different entity of their own (`miss1`).
        // The body is kept for `CorpseGraceSeconds` with its gameplay terminal already applied
        // (`enemyStates` no longer holds it, the damage is credited, the id stays buried), so the
        // descriptor's own replays can still present the death this end owed.  The authority's own
        // chain spends a whole clip before its corpse, so a grace inside that window reads as a late
        // animation, not as a body that refuses to die.
        private const float CorpseGraceSeconds = 1.5f;
        [StructLayout(LayoutKind.Explicit)]
        private struct WorldWireBits
        {
            [FieldOffset(0)] public ushort USHORT;
            [FieldOffset(0)] public uint UINT;
            [FieldOffset(0)] public float FLOAT;
            [FieldOffset(0)] public byte B0;
            [FieldOffset(1)] public byte B1;
            [FieldOffset(2)] public byte B2;
            [FieldOffset(3)] public byte B3;
        }
        private static void WriteWorld(byte[] data, int at, ushort value)
        {
            var bits = new WorldWireBits { USHORT = value };
            data[at] = bits.B0; data[at + 1] = bits.B1;
        }
        private static void WriteWorld(byte[] data, int at, uint value)
        {
            var bits = new WorldWireBits { UINT = value };
            data[at] = bits.B0; data[at + 1] = bits.B1;
            data[at + 2] = bits.B2; data[at + 3] = bits.B3;
        }
        private static void WriteWorld(byte[] data, int at, float value)
        {
            var bits = new WorldWireBits { FLOAT = value };
            data[at] = bits.B0; data[at + 1] = bits.B1;
            data[at + 2] = bits.B2; data[at + 3] = bits.B3;
        }

        private sealed class PendingCorpseGrace
        {
            public EnemyState state;
            public float deadline;
        }
        private readonly Dictionary<int, PendingCorpseGrace> corpseGraces =
            new Dictionary<int, PendingCorpseGrace>();
        private long corpseGraceOpened, corpseGraceResolved, corpseGraceExpired;
        private bool HasCorpseGrace(int id)
        {
            PendingCorpseGrace grace;
            return corpseGraces.TryGetValue(id, out grace) && grace != null;
        }
        private void BeginCorpseGrace(int id, EnemyState state)
        {
            if (state == null) return;
            PendingCorpseGrace grace = new PendingCorpseGrace();
            grace.state = state;
            grace.deadline = Time.unscaledTime + CorpseGraceSeconds;
            corpseGraces[id] = grace;
            corpseGraceOpened++;
        }
        // The descriptor arrived inside the window: hand the kept state back so the caller presents
        // the death (corpse and animation) instead of it being written off as a tombstone hit.
        private EnemyState TakeCorpseGrace(int id)
        {
            PendingCorpseGrace grace;
            if (!corpseGraces.TryGetValue(id, out grace) || grace == null) return null;
            corpseGraces.Remove(id);
            EnemyState state = grace.state;
            if (state == null || state.actor == null) { corpseGraceExpired++; return null; }
            corpseGraceResolved++;
            return state;
        }
        private void ClearCorpseGraces()
        {
            foreach (PendingCorpseGrace grace in corpseGraces.Values)
            {
                AIActor actor = grace.state != null ? grace.state.actor : null;
                if (actor != null) UnityEngine.Object.Destroy(actor.gameObject);
            }
            corpseGraces.Clear();
            worldCache.scratchGraceIds.Clear();
        }

        private void ExpireCorpseGraces()
        {
            if (corpseGraces.Count == 0) return;
            float now = Time.unscaledTime;
            worldCache.scratchGraceIds.Clear();
            foreach (KeyValuePair<int, PendingCorpseGrace> pair in corpseGraces)
                if (now >= pair.Value.deadline) worldCache.scratchGraceIds.Add(pair.Key);
            for (int i = 0; i < worldCache.scratchGraceIds.Count; i++)
            {
                int id = worldCache.scratchGraceIds[i];
                PendingCorpseGrace grace;
                if (!corpseGraces.TryGetValue(id, out grace)) continue;
                corpseGraces.Remove(id);
                corpseGraceExpired++;
                // 第 27 轮续⑭（2026-09-21）：宽限过期以前是**直接销毁复制体**（"和终端路径原来一样"），
                // 结果是"战斗越密死得越难看"（台账 W-1 原话）。现在改成走**无描述符的死亡表现**：
                // 无描述符死亡表现会用尸体自身朝向解析方向 clip（`fbk` 计数），
                // 播完再由它自己收尾（尸体/销毁）—— 语义与旧路径一致，只是多了那段动画。
                EnemyState expired = grace.state;
                if (expired != null && expired.actor != null && expired.actor.gameObject != null)
                {
                    QueueEnemyDeathVisuals(expired, null);
                    enemyReplicasDiscarded++;   // 与旧路径同一个事实：这具复制体被丢弃了
                }
            }
        }
        // P3-2 根因修复：主机侧把“Unity 已销毁但 C# 引用非 null”的敌人从登记表剔除的计数。
        private long hostDeadReplicaPruned;
        private readonly List<int> scratchPrunedDeadIds = new List<int>();
        private int replicaSpawnLogs;
        // R5 descriptor directed-request evidence (plan 8.2.3).
        private long terminalDescriptorsReceived;
        private long missingOwnerDescriptorDrops;
        private long enemyRecoveryIdsSent;

        // F5: the authoritative dead-id memory is exact, not probabilistic.
        // Every buried id lands here and never leaves before the floor does,
        // so a >600s tombstone expiry only drops the timestamp, not the fact.
        private readonly TombstoneLedger exactDeadEnemyIds = new TombstoneLedger();
        // R5 (plan 8.5.1): a removed entity keeps a *terminal descriptor slot*: the
        // guid it was spawned from.  A late projectile whose owner already died still
        // has to resolve its real template, and the owner's live actor is gone by
        // definition, so the descriptor - not the actor - is the identity that
        // survives.  Bounded and cleared with the floor, like the tombstone ledger.
        private readonly Dictionary<int, string> deadEnemyGuids = new Dictionary<int, string>();
        private const int MaxDeadEnemyGuids = 256;
        private void RememberDeadEnemyGuid(int id, string guid)
        {
            if (string.IsNullOrEmpty(guid)) return;
            deadEnemyGuids[id] = guid;
            if (deadEnemyGuids.Count <= MaxDeadEnemyGuids) return;
            int oldest = 0;
            foreach (int key in deadEnemyGuids.Keys) { oldest = key; break; }
            deadEnemyGuids.Remove(oldest);
            worldCache.deadEnemyGuidEvictions++;
        }
        private string DeadEnemyGuid(int id)
        {
            string guid;
            return deadEnemyGuids.TryGetValue(id, out guid) ? guid : null;
        }
        private bool IsEnemyTombstoned(int id)
        {
            if (removedEnemyIds.ContainsKey(id)) return true;
            return exactDeadEnemyIds.Contains(id);
        }
        private List<AIActor> RentReplicaTargetList()
        {
            return freeReplicaTargetLists.Count == 0 ? new List<AIActor>() : freeReplicaTargetLists.Pop();
        }

        private void ReturnReplicaTargetList(List<AIActor> list)
        {
            list.Clear();
            freeReplicaTargetLists.Push(list);
        }

        private static bool BoomerangTargetAlive(AIActor actor)
        {
            return actor != null && actor.gameObject.activeInHierarchy && !actor.IsGone
                && (actor.healthHaver == null || !actor.healthHaver.IsDead);
        }

        private bool CanBoomerangTargetReplica(AIActor actor)
        {
            EnemyState state;
            // hasSampleSeq denotes a full authoritative pose; a position correction alone
            // is not enough. The authority's hittable bit, not renderer/engaged/AI enabled
            // or the replica's native body before collision is applied, admits damage proxies.
            return BoomerangTargetAlive(actor) && TryGetEnemyStateByActor(actor, out state)
                && state != null && state.actor == actor && state.floor == myFloor
                && state.hasSampleSeq && !state.clientTerminal && !state.deathObserved
                && !state.inactive && !state.gone && state.hittable;
        }

        private List<AIActor> PlayerReplicaRoomTargets(RoomHandler room, List<AIActor> targets)
        {
            return CopyPlayerReplicaRoomBucket(room, targets, true);
        }

        private List<AIActor> PlayerReplicaRoomPresence(RoomHandler room, List<AIActor> targets)
        {
            return CopyPlayerReplicaRoomBucket(room, targets, false);
        }

        private List<AIActor> CopyPlayerReplicaRoomBucket(RoomHandler room, List<AIActor> targets,
            bool requireHittable)
        {
            targets.Clear();
            Dungeon level = GameManager.Instance.Dungeon;
            DungeonData dungeon = level == null ? null : level.data;
            if (dungeon == null)
            {
                ClearReplicaTargetRooms();
                return targets;
            }
            int frame = Time.frameCount;
            List<AIActor> bucket;
            if (replicaTargetFrame != frame || replicaTargetFloor != myFloor
                || !ReferenceEquals(replicaTargetDungeon, dungeon) || replicaMovementDepth != 0)
            {
                ClearReplicaTargetRooms();
                foreach (EnemyState state in enemyStates.Values)
                {
                    AIActor actor = state.actor;
                    if (state.floor != myFloor || actor == null || !IsNetworkEnemyReplica(actor)) continue;
                    Vector2 position = actor.CenterPosition;
                    IntVector2 cell = new IntVector2(Mathf.FloorToInt(position.x), Mathf.FloorToInt(position.y));
                    if (!dungeon.CheckInBoundsAndValid(cell)) continue;
                    object key = (object)dungeon.GetAbsoluteRoomFromPosition(cell) ?? dungeon;
                    if (!replicaTargetRooms.TryGetValue(key, out bucket))
                        replicaTargetRooms.Add(key, bucket = RentReplicaTargetList());
                    bucket.Add(actor);
                }
                replicaTargetFloor = myFloor;
                replicaTargetDungeon = dungeon;
                replicaTargetFrame = frame;
            }

            // Cache spatial membership only: an authoritative pose can change readiness
            // between two lookups in the same frame. Never mutate the shared bucket.
            if (replicaTargetRooms.TryGetValue((object)room ?? dungeon, out bucket))
                AppendPlayerReplicaRoomTargets(bucket, targets, requireHittable);
            return targets;
        }

        private void AppendPlayerReplicaRoomTargets(List<AIActor> bucket, List<AIActor> targets,
            bool requireHittable)
        {
            for (int i = 0; i < bucket.Count; i++)
            {
                AIActor actor = bucket[i];
                if (actor != null && (!requireHittable || CanBoomerangTargetReplica(actor)))
                    targets.Add(actor);
            }
        }

        // Managed identity remains stable even when Unity's destroyed wrappers compare equal to null.
        private sealed class EnemyActorIdentity : IEqualityComparer<AIActor>
        {
            public bool Equals(AIActor x, AIActor y) { return object.ReferenceEquals(x, y); }
            public int GetHashCode(AIActor actor) { return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(actor); }
        }

        private readonly Dictionary<AIActor, EnemyState> enemyStatesByActor =
            new Dictionary<AIActor, EnemyState>(new EnemyActorIdentity());
        // A valid cell without a room uses the dungeon itself as its key (Dictionary disallows null).
        private readonly Dictionary<object, List<AIActor>> replicaTargetRooms = new Dictionary<object, List<AIActor>>();
        private readonly Stack<List<AIActor>> freeReplicaTargetLists = new Stack<List<AIActor>>();
        private int replicaTargetFloor;
        private int replicaTargetFrame = -1;
        private object replicaTargetDungeon;
        private readonly Dictionary<int, byte[]> enemyDefinitionsById = new Dictionary<int, byte[]>();

        internal void ClearReplicaTargetRooms()
        {
            InvalidateReplicaTargetFrame();
            replicaTargetDungeon = null;
            foreach (List<AIActor> list in replicaTargetRooms.Values)
            {
                ReturnReplicaTargetList(list);
            }
            replicaTargetRooms.Clear();
        }

        private void InvalidateReplicaTargetFrame() { replicaTargetFrame = -1; }

        private void UnindexEnemyActor(EnemyState st)
        {
            EnemyState owner;
            if (!object.ReferenceEquals(st.actor, null) && enemyStatesByActor.TryGetValue(st.actor, out owner)
                && object.ReferenceEquals(owner, st)) enemyStatesByActor.Remove(st.actor);
        }

        private void BindEnemyState(int id, EnemyState st)
        {
            EnemyState old;
            if (enemyStates.TryGetValue(id, out old)) UnindexEnemyActor(old);
            st.wireId = (ushort)id;
            enemyStates[id] = st;
            InvalidateReplicaTargetFrame();
            if (st.actor != null) enemyStatesByActor[st.actor] = st;
        }

        private void RebindEnemyActor(EnemyState st, AIActor newActor)
        {
            UnindexEnemyActor(st);
            st.actor = newActor;
            InvalidateReplicaTargetFrame();
            if (newActor != null) enemyStatesByActor[newActor] = st;
        }

        private bool RemoveEnemyState(int id)
        {
            EnemyState st;
            if (!enemyStates.TryGetValue(id, out st)) return false;
            UnindexEnemyActor(st);
            InvalidateReplicaTargetFrame();
            return enemyStates.Remove(id);
        }

        private void ClearEnemyStates()
        {
            enemyStatesByActor.Clear();
            enemyStates.Clear();
            ClearReplicaTargetRooms();
        }

        private bool TryGetEnemyStateByActor(AIActor actor, out EnemyState state)
        {
            state = null;
            if (actor == null)
            {
                if (!object.ReferenceEquals(actor, null)) enemyStatesByActor.Remove(actor);
                return false;
            }
            return enemyStatesByActor.TryGetValue(actor, out state);
        }

        private void BuryEnemyId(int id)
        {
            enemyDefinitionsById.Remove(id);
            exactDeadEnemyIds.Add(id);
            removedEnemyIds[id] = Time.unscaledTime;
            if (removedEnemyIds.Count <= MaxEnemyTombstones) return;
            int oldest = 0;
            float oldestAt = float.MaxValue;
            foreach (KeyValuePair<int, float> pair in removedEnemyIds)
                if (pair.Value < oldestAt) { oldestAt = pair.Value; oldest = pair.Key; }
            removedEnemyIds.Remove(oldest);
            enemyReplicaRecovery.RecordTombstoneEviction();
            enemyTombstoneEvictions++;
        }
        // Expiry is the normal path; the caps are a backstop so a hostile or broken
        // peer cannot make these dictionaries grow without bound.
        private void TrimPendingEnemySpawns()
        {
            while (pendingEnemySpawns.Count > MaxPendingEnemySpawns)
            {
                int oldest = 0;
                float oldestAt = float.MaxValue;
                foreach (KeyValuePair<int, float> pair in pendingEnemySpawnAt)
                    if (pair.Value < oldestAt) { oldestAt = pair.Value; oldest = pair.Key; }
                pendingEnemySpawns.Remove(oldest);
                NoteClientRoomClearTerminal(oldest, true);
                pendingToadieEvents.Remove(oldest);
                pendingEnemySpawnAt.Remove(oldest);
                enemySpawnEvictions++;
            }
        }

        private void MaintainEnemyCaches()
        {
            float now = Time.unscaledTime;
            if (now - worldCache.enemyCacheMaintainAt < 1f) return;
            worldCache.enemyCacheMaintainAt = now;
            scratchEnemyIds.Clear();
            foreach (KeyValuePair<int, PendingEnemyPose> pair in pendingEnemyPoses)
                if (now - pair.Value.receivedAt > PendingEnemyPoseSeconds) scratchEnemyIds.Add(pair.Key);
            for (int i = 0; i < scratchEnemyIds.Count; i++)
            {
                pendingEnemyPoses.Remove(scratchEnemyIds[i]);
                enemyPoseExpiries++;
            }
            scratchEnemyIds.Clear();
            foreach (KeyValuePair<int, float> pair in pendingEnemySpawnAt)
                if (now - pair.Value > PendingEnemyPoseSeconds) scratchEnemyIds.Add(pair.Key);
            for (int i = 0; i < scratchEnemyIds.Count; i++)
            {
                pendingEnemySpawns.Remove(scratchEnemyIds[i]);
                NoteClientRoomClearTerminal(scratchEnemyIds[i], true);
                pendingToadieEvents.Remove(scratchEnemyIds[i]);
                pendingEnemySpawnAt.Remove(scratchEnemyIds[i]);
                enemySpawnEvictions++;
            }
            // Tombstones survive far longer: a late spawn or snapshot from an old
            // epoch is exactly what they exist to reject.  F5: expiring a
            // timestamped tombstone drops only the timestamp - the exact
            // ledger keeps the fact until the floor clears its caches.
            scratchEnemyIds.Clear();
            foreach (KeyValuePair<int, float> pair in removedEnemyIds)
                if (now - pair.Value > EnemyTombstoneSeconds) scratchEnemyIds.Add(pair.Key);
            for (int i = 0; i < scratchEnemyIds.Count; i++) removedEnemyIds.Remove(scratchEnemyIds[i]);
            while (pendingEnemyPoses.Count > MaxPendingEnemyPoses)
            {
                int oldest = 0;
                float oldestAt = float.MaxValue;
                foreach (KeyValuePair<int, PendingEnemyPose> pair in pendingEnemyPoses)
                    if (pair.Value.receivedAt < oldestAt) { oldestAt = pair.Value.receivedAt; oldest = pair.Key; }
                pendingEnemyPoses.Remove(oldest);
                enemyPoseExpiries++;
            }
            TrimPendingEnemySpawns();
            if (missingEnemyIds.Count > MaxMissingEnemyIds) { missingEnemyIds.Clear(); enemyReplicaRecovery.RecordMissingClear(); }
            long cacheEventTotal = enemyPoseExpiries + enemyPoseRejects + enemySpawnEvictions + enemyTombstoneEvictions + enemyReplicaRecovery.MissingClears;
            if (cacheEventTotal > worldCache.lastEnemyCacheLogTotal
                && now - worldCache.enemyCacheLogAt > 10f)
            {
                worldCache.lastEnemyCacheLogTotal = cacheEventTotal;
                worldCache.enemyCacheLogAt = now;
                LogBoth("enemy cache: poses=" + pendingEnemyPoses.Count + " spawns=" + pendingEnemySpawns.Count
                    + " tombstones=" + removedEnemyIds.Count + " missing=" + missingEnemyIds.Count
                    + " expiredPoses=" + enemyPoseExpiries + " rejectedPoses=" + enemyPoseRejects
                    + " evictedSpawns=" + enemySpawnEvictions
                    + " evictedTombstones=" + enemyTombstoneEvictions
                    + " evictedRemembered=" + enemyReplicaRecovery.EvictedTombstones
                    + " exactDead=" + exactDeadEnemyIds.Count
                    + " missingClears=" + enemyReplicaRecovery.MissingClears);
            }
        }
        private sealed class PendingEnemyPose
        {
            public bool beamHoldActive;
            public Vector3 position;
            public float receivedAt;
            public bool flip;
            public byte clip;
            public byte frame;
            public bool hittable;
            public bool visible;
            public bool gone;
            public bool inactive;
            public bool engaged;
            // 影子的精灵 id（`MsgEnemySnap` 的 `[off+9]`，revision 68 起；255 = 无影子对象）。
            public byte shadowSprite = 255;
            public float height;
            public float clipFps;
            public float rootTimeScale = 1f;
            public EnemyGunPose gunPose;
            public bool gunHidden;
            public bool handHidden;
            // B1: the sample sequence this pending pose came from, so a late
            // duplicate cannot replace it before the SPAWN definition arrives.
            public uint seq;
        }
        private static bool IsWorldPayload(byte type)
        {
            return type == MsgHuntProgress || type == MsgHuntProgressAck
                || type == MsgEnemyKillProgress || type == MsgEnemyKillProgressAck
                || type == MsgBossFlagProgress || type == MsgBossFlagProgressAck
                || type == MsgEnemySnap || type == MsgEnemySpawn || type == MsgEnemyRemove
                || type == MsgEnemyDeath
                // W-1：死亡流水位回报（client→host，floor；加法型，Revision 65 批次）。
                || type == DeathStreamWire.MsgDeathAck
                || type == MsgRoomSeal || type == MsgEnemyRequest || type == MsgEnemyHit
                || type == WireProtocol.MsgEnemyHitBatch || type == WireProtocol.MsgEnemyHitBatchAck
                || type == WireProtocol.MsgPlayerPoseBatch
                || type == ProjectileDescriptorWire.MsgEnemyTerminalDefinition
                || type == ProjectileDescriptorCatalog.MsgTemplateCatalog
                || type == ProjectileDescriptorCatalog.MsgTemplateCatalogRequest
                || type == MsgEnemyHitAck || type == MsgRunStats || type == MsgProjectileSnapshot
                || type == MsgProjectileRemove || type == MsgProjectileContact || type == MsgProjectileContactAck
                || type == ProjectileDestroyAudioWire.Message
                || type == MsgVitalsReport || type == MsgVitalsSnapshot
                || type == MsgSuperhotReport || type == MsgSuperhotState
                || type == MsgSpiceState
                || type == MsgCloverReport
                || type == MsgPickupDrop || type == MsgPickupSpawn
                || type == MsgSellPickup || type == MsgSellControl || type == RatTheftVisualWire.Message
                || type == MsgPickupClaim || type == MsgPickupRemove || type == MsgSettlement
                || type == MsgPickupAck || type == MsgPickupDropAck || type == MsgPickupReject
                || type == MsgNpcTradeRequest || type == MsgNpcTradeReply
                || type == CrestOfferingWire.Message
                || type == MsgPickupRetract
                || type == MsgCoopLife || type == MsgRescuePulse
                || type == GunSoulResetWire.Message || type == GunSoulResetWire.AckMessage || type == GunSoulResetWire.BonfireMessage
                || type == MsgSettlementAck || type == MsgFinalStatsReady
                || type == MsgBossState || type == BossDialogueWire.Message || type == BossPartsWire.MsgBossParts || type == BossChildrenWire.MsgBossChildren
                || type == MinigameAuthorityWire.Message
                || type == MeduziPresentationWire.StateMessage || type == MeduziPresentationWire.EventMessage
                || type == MeduziPresentationWire.ProjectileMessage || type == MeduziPresentationWire.AnimationMessage
                || type == BossDeathViewWire.MsgBossDeathView || type == PastSceneWire.Message || type == PastSceneWire.MsgPastSceneControl
                || type == BossMusicWire.Message || type == EnemyLaserWire.MsgEnemyLaser
                || type == BossActorVisualWire.Message
                || type == LichCosmicWire.Message
                || type == EnemyVfxWire.Message
                || type == ReinforcementVfxWire.Message
                || type == EnemyChildAnimatorWire.Message
                || type == DaggerReticleWire.Message
                || type == TreadnaughtPresentationWire.Message
                || type == BeholsterChargeWire.Message || type == EnemyExplosionWire.Message || type == CompatExploderVfxWire.Message || type == StatueEyeWire.Message
                || type == FuselierTrapWire.Message
                || type == BabyDragunWire.Message || type == BabyDragunWire.MsgBabyDragunPose
                || type == GullOutroWire.Message
                || type == RoomLightingWire.Message
                || type == BashelliskDeathWire.Message
                || type == MimicBeamWire.Message
                || type == DragunIntroWire.Message
                || type == MineFlayerTrailWire.Message
                || type == CannonbalrogSmokeWire.Message
                || type == DemonWallDeathWire.Message
                || type == HelicopterDeathWire.Message
                || type == MovingHazardWire.Message
                || type == AuthoredAudioDeliveryWire.Message || type == AuthoredAudioDeliveryWire.AckMessage
                || type == PlayerImpactAudioWire.Message
                || type == CoopSignalWire.Message
                || type == ConsumablePickupVfxWire.Message
                // #639：玩家着火跨阈值红径向爆点（楼层作用域的一次性表现事件）。少了这一行，
                // 包会在 IsCompleteWorldEnvelope 这一关被静默丢掉。
                || type == PlayerBurnBurstWire.Message
                // #640/#647：玩家道具一次性 poof（楼层作用域的表现事件）。少了这一行，
                // 包会在 IsCompleteWorldEnvelope 这一关被静默丢掉。
                || type == PlayerItemPoofWire.Message
                || type == CompatAttachedVfxWire.Message
                // PR17：固定世界坐标一次性物品特效（0x3F，楼层作用域）。
                || type == CompatWorldPointVfxWire.Message
                || type == PlayerDustWire.Message
                // #642：可踢物 Interact 音效（楼层作用域的一次性事件）。
                || type == KickableKickAudioWire.Message
                // #643：玩家围巾的持续网格（楼层作用域的表现状态）。
                || type == ScarfMeshWire.Message
                || type == PlayerCheeseWire.Message
                || type == PlayerCardboardWire.Message
                || type == MsgCompatProjectileImpactVfx
                || type == MsgPlayerCigaretteState || type == MsgPlayerCigaretteEvent
                || type == MsgPlayerDownwellAfterImageState || type == MsgPlayerDownwellAfterImageEvent
                || type == MsgPlayerCosmic || type == MsgCompatPersistentVisual || type == MsgPlayerBattleStandardState
                || type == MsgPlayerRageFaceState || type == MsgPlayerRageFaceEvent || type == MsgPlayerJetpackState
                || type == MsgGunLightState
                || type == StateFrameCoalesceWire.Message
                || type == MsgTalkingGunState
                || type == MsgBlackHoleState || type == MsgBlackHoleEnd
                || type == MsgInstantSingleVisual
                || type == MeduziCorpseWire.Message
                || type == MsgPlayerArmorDrop
                || type == ProjectileReflectionTransportWire.Message
                || type == MsgRocketState || type == MsgRocketEnd || type == MsgRocketAck
                || type == MsgRoomState || type == DrillRoomWire.Message || type == MsgBossAssembly || type == MsgBossAssemblyAck
                || type == DoorLordSceneWire.Message
                || type == MsgPickupShare || type == MsgPickupShareResult
                || type == MsgPlayerShots || type == MsgPlayerShotEnds || type == MsgPlayerMesh || type == MsgPlayerMeshEnds
                || type == BigShotgunWire.Message
                || type == InstantSlowWire.Message
                || type == CoopPastDuelWire.Message
                || type == MsgPlayerViewport || type == MsgTableFlip || type == MsgEnvironmentState
                || type == GenerationAuthorityWire.MsgGenAuthority
                // R10（计划 13.5 交互尸体，§13 属 R10）：尸体运动是**楼层状态**（作者在这一层建的尸体），
                // 和隔壁的环境状态同类，所以走世界载荷白名单、作用域取默认的 floor。
                || type == MsgCorpseState
                || type == MsgCorpseRemove
                // 客户端上行的那一脚同样走世界载荷白名单（方向反过来，作用域还是 floor）。
                || type == MsgCorpseKick
                // 爆炸表现也走同一份白名单（主机 → 所有端，作用域还是 floor）。
                || type == MsgCorpseBlastFx
                // 敌人状态表现（毒/火/冻/魅惑的覆盖色）同样是楼层状态。
                || type == MsgEnemyStatus
                // #240：敌人血量的实例级镜像（主机 → 全体）也是楼层状态。少了这一行，
                // 包会在 `IsCompleteWorldEnvelope` 这一关被静默丢掉（与 0x8E/0x8F 同一种坑）。
                || type == EnemyHealthWire.Message
                // #207：SnakeGuy 的 vfx 子物体相位（主机 → 全体）同样是楼层状态。少了这一行，
                // 包会在 `IsCompleteWorldEnvelope` 这一关被静默丢掉（与 0x8E/0x8F 同一种坑）。
                || type == EnemyChildAnimWire.Message
                // #203：Tarnisher 的 vfx/shadow 独立子物体相位（主机 → 全体）同样是楼层状态。
                // 少了这一行，包会在 `IsCompleteWorldEnvelope` 这一关被静默丢掉。
                || type == EnemySubPartsWire.Message
                // #77：子弹王侍从的一次性事件（权杖落地 / 掉帽子，主机 → 全体）同为楼层状态。
                // 少了这一行，包会在 IsCompleteWorldEnvelope 这一关被静默丢掉，客机永远看不到权杖落地。
                || type == BulletKingToadieWire.Message
                // #193：DynamiteGuy 的 vfx/spark 独立子物体相位（主机 → 全体）同样是楼层状态。
                // 少了这一行，包会在 IsCompleteWorldEnvelope 这一关被静默丢掉。
                || type == EnemyChildPoseWire.Message
                // #196：CoalGuy eyes 的独立子物体相位（主机 → 全体）同样是楼层状态。
                || type == EnemyChildAnimationWire.Message
                // #205：Mouser 死亡碎片簇事实包（主机 → 全体）也是楼层状态；少了这一行，
                // 包会在 IsCompleteWorldEnvelope 这一关被静默丢掉（旧端本来就不认识它）。
                || type == MsgEnemyShardBurst
                // #1459：敌人变形一次性事件（主机 → 全体，floor 作用域）。
                || type == EnemyTransmogrifyWire.Message
                // #370：死亡附属物事实（头盔/debris launcher）同样是楼层状态；少了这一行，
                // 包会在 IsCompleteWorldEnvelope 这一关被静默丢掉。
                || type == EnemyDeathDropWire.Message
                // #371：形态状态同样是楼层状态（这一层的这一具现在是什么形态）。
                || type == EnemyFormWire.Message
                || type == StatusCrystalsWire.Message
                || type == ChallengeRoomWire.Message
                || type == NpcOxSourceWire.Message
                || type == AdrenalineWire.Message
                || type == ChallengeCircleWire.Message
                || type == ChallengeFriendlyFireWire.Message
                || type == ForgeHammerWire.Message
                || type == GripMasterBanishWire.Message
                || type == BelloReactionWire.Message
                || type == NpcDoctorWire.Message
                || type == NpcTutorialWire.Message
                || type == GhostShotWire.MsgGhostShotIntent
                || type == GhostShotWire.MsgGhostShotState
                || type == GhostShotWire.MsgGhostShotEnd
                // P5-10：Magnificence 的两个包都是楼层作用域的（状态整份 / 累计量上报）。
                // 少了这一行，两个包都会在 `IsCompleteWorldEnvelope` 这一关被静默丢掉。
                || type == MsgMagnificenceState || type == MsgMagnificencePickup
                // P5-26：Jammed 的判定与整层集合也都是楼层作用域的（敌人与它的 Jam 位都在某个房间里）。
                || type == MsgJammedAssign || type == MsgJammedState
                // P5-5：LotJ 的存在位（主机 → 全体）与触发上报（客户端 → 主机）同样归楼层作用域
                // （"这一层有没有他"就是楼层状态）。少了这一行，两个包都会在
                // `IsCompleteWorldEnvelope` 这一关被静默丢掉。
                || type == MsgLotJState || type == MsgLotJPulse
                // P5-6：属性上报与主机镜像快照都是楼层状态（"这个人在这一层的属性"）。
                // 少了这一行，两个包都会在 `IsCompleteWorldEnvelope` 这一关被静默丢掉。
                || type == PlayerStatsWire.MsgPlayerStats
                || type == PlayerStatsWire.MsgPlayerStatsSnapshot
                // P5-19：宝箱传送器的三条消息都是楼层状态（缓存箱的落点在这一层）。
                || type == ChestCarryWire.MsgChestCarry || type == ChestCarryWire.MsgChestCarryAck
                || type == ChestCarryWire.MsgChestCarryRemove
                // P5-19①（Revision 65）：地图点选传送的请求（上行）与裁决（下行），均为楼层状态。
                || type == MapTeleportWire.MsgMapTeleportRequest
                || type == MapTeleportWire.MsgMapTeleportVerdict
                // P5-12/P5-13：同伴/Guon 的两条消息（run 作用域，但一样要过世界载荷白名单——
                // 白名单判的是"能不能进世界信封"，与 run/floor 的分野是两件事）。
                || type == CompanionsWire.MsgState || type == CompanionsWire.MsgEnds
                || type == CompanionPetWire.Message
                // 门锁：请求（客户端→主机）与权威状态（主机→全体）都是楼层状态。
                || type == DoorLockWire.MsgDoorLockRequest || type == DoorLockWire.MsgDoorLockState
                // P5-7：神龛的使用请求与权威状态都是楼层状态（神龛就在这一层）。
                || type == ShrineRules.MsgUse || type == ShrineRules.MsgState
                // P5-11：生命分配器的权威表、存入与取出（分配器与地面心都在这一层）。
                || type == EtgMultiplayerHeartStorageWire.MsgStorage
                || type == EtgMultiplayerHeartStorageWire.MsgDeposit
                || type == EtgMultiplayerHeartStorageWire.MsgWithdraw
                || type == MsgBlankUsed || type == MsgBlankAck || type == MsgBlankBossCap || type == MsgEnvironmentAck
                // R9.2 (plan 12.3): the first active-item profile's submission and its answer are
                // floor state like the blank family next to them - both carry the aim point in the
                // floor the use happened in.
                || type == MsgActiveItemUse || type == MsgActiveItemUsed
                // R9.13/R9.14: the credited damage ledger rides the same envelope.  Without this entry
                // the envelope gate refuses it before any handler sees it (measured: the datagrams were
                // delivered to every peer by the proxy and dropped here in silence).
                || type == MsgDamageCredit
                || type == MsgWeaponDescriptor || type == MsgWeaponDescriptorRequest
                // D27：矿车契约的两条消息是**楼层状态**（车与乘员都在某个房间里），
                // 作用域取默认的 floor。少了这一条，信封闸门会在任何处理函数看到它们之前整包丢掉。
                || type == MsgMineCartRequest || type == MsgMineCartState
                || type == MsgSpectrePhase || type == MsgPlayerName
                // Floor-scoped coin traffic: the world coin itself, a claim on it,
                // its answer, the adopt that binds a held copy and its no-income
                // terminal states (R3).  The run-scoped coin types
                // (grant/ack/ledger/baseline) ride the same
                // envelope and must be listed here too: the envelope gate
                // checks this list, not the scope registry.
                // accepts only world payloads, and the run-vs-floor scoping
                // happens below by the zeroed floor field.
                // MsgCoinAnnounce was missing here even though the C batch
                // shipped it: a client's announcement therefore failed the
                // completeness check and never reached the host handler, and no
                // run noticed because no run had ever exercised the announce
                // path (the R3-C08 layer guard caught it).
                || type == MsgCoinSpawn || type == MsgCoinClaim || type == MsgCoinRemove
                || type == MsgCoinAnnounce
                || type == MsgCoinAdopt || type == MsgCoinResult
                || type == MsgCoinGrant || type == MsgCoinGrantAck || type == MsgCoinLedger
                || type == MsgCoinBaseline
                || type == PersonalCoinRules.MsgCoinPersonalCredit
                // Goop primitives, the negotiated definition table, journal
                // requests and the cell baseline are all floor state (G/R4).
                || type == MsgGoopOps || type == MsgGoopRequest
                || type == MsgGoopDefinitions || type == MsgGoopBaselineBegin
                || type == MsgGoopChunk || type == MsgGoopBaselineEnd
                || type == MsgGoopBaselineApplied;
        }
        // R3 遗留③（P0-2）：这里曾经是**第二份手写的 run 名单**，与 `WireProtocol.RunScopedTypes`
        // 是两处副本 —— 真源只有注册表一份（协议注释写明"单一表决定通道合法性"），副本在
        // `MsgEnemyHit(0x20)`/`MsgEnemyHitAck(0x21)`/`MsgRunStats(0x22)`/`MsgPlayerShots(0x77)`/
        // `MsgPlayerShotEnds(0x78)` 五个类型上漂了，R3 registry-drift 门因此常报 `registryDrift=5`。
        // 现在**从注册表派生**：两份名单不可能再漂。契约门另外加了真正的两条不变式
        // （run ⇒ 必在世界载荷白名单内；世界载荷 ⇒ 作用域必是 floor 或 run），见
        // `tests/test_r2_contracts.ps1` / `tests/test_r3_contracts.ps1`。
        private static bool IsRunPayload(byte type)
        {
            return WireProtocol.ScopeOf(type) == WireProtocol.ScopeRun;
        }
        private static bool IsCompleteWorldEnvelope(byte[] data)
        {
            return data != null && IsCompleteWorldEnvelopeRange(data, 0, data.Length);
        }

        private static bool IsCompleteWorldEnvelopeRange(byte[] data, int offset, int length)
        {
            WireEnvelope envelope;
            byte innerType;
            if (!TryReadWorldPayload(data, offset, length, out envelope, out innerType)) return false;
            int innerOffset = envelope.InnerOffset, innerLength = envelope.InnerLength;
            if (ShotRecordLayout.IsPackedAt(data, innerOffset, innerLength, innerType))
                return ShotRecordLayout.IsCompleteAt(data, innerOffset, innerLength, innerType);
            if (innerType == WireProtocol.MsgEnemyHitBatchAck)
                return ValidateEnemyHitBatchAckRange(data, innerOffset, innerLength);
            bool valid;
            return TryValidatePacketRange(data, innerOffset, innerLength, out valid) && valid;
        }

        private static bool TryReadWorldPayload(byte[] data, int offset, int length, out WireEnvelope envelope, out byte innerType)
        {
            innerType = 0;
            string error;
            if (!EnvelopeCodec.TryRead(data, offset, length, out envelope, out error)) return false;
            innerType = data[envelope.InnerOffset + 4];
            return IsWorldPayload(innerType) || innerType == MsgPlayerState;
        }

        private static bool TryPrepareWorldEnvelope(byte[] data, int offset, int length,
            StateFrameCoalesceWire.CoalescedSubPacket[] slices, out WireEnvelope envelope, out byte[] ownedInner,
            out int batchCount)
        {
            ownedInner = null;
            batchCount = 0;
            byte innerType;
            if (!TryReadWorldPayload(data, offset, length, out envelope, out innerType)) return false;
            int innerOffset = envelope.InnerOffset;
            int innerLength = envelope.InnerLength;
            if (ShotRecordLayout.IsPackedAt(data, innerOffset, innerLength, innerType))
                return ShotRecordLayout.IsCompleteAt(data, innerOffset, innerLength, innerType);
            if (innerType == WireProtocol.MsgEnemyHitBatchAck)
                return ValidateEnemyHitBatchAckRange(data, innerOffset, innerLength);
            if (innerType == StateFrameCoalesceWire.Message && slices != null)
                return StateFrameCoalesceWire.TryUnpackSlices(data, innerOffset, innerLength, slices, out batchCount);
            bool valid;
            if (TryValidatePacketRange(data, innerOffset, innerLength, out valid)) return valid;
            ownedInner = PacketInput.CopyOwned(data, innerOffset, innerLength);
            return IsCompletePacket(ownedInner);
        }
        // Two main-thread slots: synchronous pose dispatch and wire fan-out can overlap.
        private readonly PoseBufferSlot poseReceiveBuffer = new PoseBufferSlot(PlayerStatePacketSize);
        private readonly PoseBufferSlot poseSendBuffer = new PoseBufferSlot(WorldEnvelopeSize + PlayerStatePacketSize);
        // E9 callbacks can synchronously dispatch another packet before the original ACK is built.
        private readonly PoseBufferSlot bossProgressReceive = new PoseBufferSlot(20);
        private readonly PoseBufferSlot bossCharacterReceive = new PoseBufferSlot(CharacterRelaySize);
        private readonly PoseBufferSlot bossAckReceive = new PoseBufferSlot(12);

        // The scope is decided by the payload, never by the caller: a run-scoped
        // message cannot ride a floor envelope and vice versa.
        private byte[] WrapWithScope(byte[] inner, ushort floor, byte scope)
        {
            EnsureWireSession();
            return EnvelopeCodec.Write(inner, scope, floor, sessionEpoch, wireSessionId, LocalOriginBinding());
        }
        private bool TryWrapWorldPacketInto(byte[] inner, byte[] destination)
        {
            if (!IsWorldSessionEnvelopeReady()) return false;
            if (inner == null || destination == null || object.ReferenceEquals(inner, destination)
                || inner.Length > WireProtocol.MaxInnerPayload
                || destination.Length != WireProtocol.EnvelopeSize + inner.Length)
                throw new ArgumentException("Invalid exact-size world buffer");
            byte scope = WireProtocol.ScopeOf(inner.Length > 4 ? inner[4] : (byte)0);
            if (scope != WireProtocol.ScopeRun && scope != WireProtocol.ScopeFloor) scope = WireProtocol.ScopeFloor;
            EnvelopeCodec.WriteInto(destination, inner, scope, CurrentWorldFloor(),
                sessionEpoch, wireSessionId, LocalOriginBinding());
            return true;
        }

        private byte[] WrapWorldPacket(byte[] inner, bool synchronous = false)
        {
            // 没开会话时**不能裸发**：裸包在 `HandleWorldEnvelope` 那一关一定被拒
            // （它拿不到 epoch/wire session 去比对），于是内容静默消失、计数还留在原地。
            // 会话没开就干脆不发，让上层按自己的节奏重试。
            if (!sessionStarted || sessionEpoch == 0 || wireSessionId == Guid.Empty) return null;
            byte scope = WireProtocol.ScopeOf(inner.Length > 4 ? inner[4] : (byte)0);
            if (scope != WireProtocol.ScopeRun && scope != WireProtocol.ScopeFloor) scope = WireProtocol.ScopeFloor;
            ushort floor = (ushort)(IsClient ? myFloor : hostFloorCounter);
            if (synchronous) return EnvelopeCodec.RentForSend(inner, scope, floor, sessionEpoch, wireSessionId, LocalOriginBinding());
            return WrapWithScope(inner, floor, scope);
        }
        // A pose is floor state but it travels around session control, so it
        // uses the same envelope entry point as world traffic.
        private byte[] WrapPosePacket(byte[] inner, ushort floor)
        {
            if (wireSessionId == Guid.Empty) return inner;
            return WrapWithScope(inner, floor, WireProtocol.ScopeFloor);
        }
        // A local sample is replaceable: no retry queue owns it. Keep the outbound lease
        // across every target; ITransport has finished using the bytes when each call returns.
        private void SendLocalPose(byte[] inner, ushort floor)
        {
            if (wireSessionId == Guid.Empty)
            {
                for (int i = 0; i < sendTargets.Count; i++) SendTo(inner, sendTargets[i]);
                return;
            }
            byte[] packet = poseSendBuffer.Rent(WorldEnvelopeSize + inner.Length);
            try
            {
                EnvelopeCodec.WriteInto(packet, inner, WireProtocol.ScopeFloor, floor, sessionEpoch, wireSessionId, LocalOriginBinding());
                for (int i = 0; i < sendTargets.Count; i++) SendTo(packet, sendTargets[i]);
            }
            finally { poseSendBuffer.Return(packet); }
        }
        // The relay keeps the original origin binding: the receiving client
        // attributes the pose to the sender's namespace, and separately checks
        // that the transport sender is the host.
        private byte[] WrapPoseForOrigin(byte[] inner, ushort floor, uint binding)
        {
            return EnvelopeCodec.Write(inner, WireProtocol.ScopeFloor, floor, sessionEpoch, wireSessionId, binding);
        }

        // Only for synchronous sends: ITransport releases the caller's buffer on return.
        // Retained packets (e.g. RageFace retries) must use WrapPoseForOrigin instead.
        private SendResult SendWrappedPoseForOrigin(byte[] inner, ushort floor, uint binding, PeerHandle target)
        {
            byte[] wrapped = EnvelopeCodec.RentForSend(inner, WireProtocol.ScopeFloor, floor, sessionEpoch, wireSessionId, binding);
            try { return SendTo(wrapped, target); }
            finally { EnvelopeCodec.ReturnAfterSend(wrapped); }
        }

        private void RelayWrappedPoseForOrigin(byte[] inner, ushort floor, Peer connection)
        {
            byte[] wrapped = EnvelopeCodec.RentForSend(inner, WireProtocol.ScopeFloor, floor, sessionEpoch, wireSessionId, connection.originBinding);
            try
            {
                foreach (Peer recipient in peers.Values)
                    if (recipient != connection && recipient.assignedSlot > 0) SendTo(wrapped, recipient.handle);
            }
            finally { EnvelopeCodec.ReturnAfterSend(wrapped); }
        }
        // E7 修复（2026-09-19）：返回**是否真的发出**。原来它是 `void`，于是"会话闸门挡掉"与"已发出"
        // 在调用点无法区分 —— 实测（弱网 `r1-20260920-024*`，主机 `dedx=sent0:ns9:res0`）死亡描述符的
        // 重播路径把被丢掉的包也算作已发送，重播预算被无效消耗，客户端因此一条都收不到。
        private bool IsWorldSessionEnvelopeReady()
        {
            return sessionStarted && sessionEpoch != 0 && wireSessionId != Guid.Empty;
        }

        private ushort CurrentWorldFloor()
        {
            return unchecked((ushort)(IsClient ? myFloor : hostFloorCounter));
        }

        private bool BroadcastWorldPacket(byte[] packet)
        {
            if (!IsClient && gunSoulReset != null && gunSoulReset.worldStarted && gunSoulReset.frame.phase < 3
                && packet[4] != GunSoulResetWire.Message && packet[4] != GunSoulResetWire.AckMessage)
            {
                gunSoulResetOwnership.BufferWorldPacket(packet);
                return true;
            }
            // 会话没开时 `WrapWorldPacket` 返回 null（裸发一定会被对端的会话闸门拒掉），
            // 这些发送点一个都不能把 null 丢进 socket。
            if (!IsWorldSessionEnvelopeReady())
            {
                enemyReplicaRecovery.RecordNoSessionDrop();
                return false;
            }
            if (TryCoalesceWorldBroadcast(packet)) return true;
            byte[] wrapped = WrapWorldPacket(packet, true);
            if (wrapped == null) { enemyReplicaRecovery.RecordNoSessionDrop(); return false; }
            try { BroadcastPacket(wrapped); }
            finally { EnvelopeCodec.ReturnAfterSend(wrapped); }
            return true;
        }
        private void SendWorldPacket(byte[] packet, PeerHandle target)
        {
            if (!IsWorldSessionEnvelopeReady())
            {
                enemyReplicaRecovery.RecordNoSessionDrop();
                return;
            }
            if (packet[4] == MsgBlankAck)
            {
                // As with relayed poses, the host remains the transport sender.
                // Echo the requester's entire binding, not the host's or a bare slot.
                Peer requester;
                if (peers.TryGetValue(target, out requester) && requester.assignedSlot == packet[5])
                    SendWrappedPoseForOrigin(packet, CurrentWorldFloor(), requester.originBinding, target);
                return;
            }
            if (TryCoalesceWorldSend(packet, target)) return;
            byte[] wrapped = WrapWorldPacket(packet, true);
            if (wrapped == null) { enemyReplicaRecovery.RecordNoSessionDrop(); return; }
            try { SendTo(wrapped, target); }
            finally { EnvelopeCodec.ReturnAfterSend(wrapped); }
        }
        // P4 (plan 10.3)：per-peer 基线传输的游标只有在 SDK 真的收下数据报时才能推进，所以这条
        // 路径必须拿到投递结果。上面的 `SendWorldPacket` 保持 `void`（它原有的调用点都处理不了结果，
        // 行为一字不改）；这里是同一个 wrap+send，只是把结果返回。
        private SendResult TrySendWorldPacketToPeer(byte[] packet, PeerHandle target)
        {
            byte[] wrapped = WrapWorldPacket(packet, true);
            if (wrapped == null) { enemyReplicaRecovery.RecordNoSessionDrop(); return SendResult.NotConnected; }
            try { return TrySendTo(wrapped, target); }
            finally { EnvelopeCodec.ReturnAfterSend(wrapped); }
        }
        // 因为"会话还没开"而没发出去的世界包。此前它们是**裸发**的：对端一律按会话未开丢弃，
        // 发送端却以为自己发了（实测 `20260918-140117-819` 的 `shots=tx0/0` 与三发子弹全灭）。
        private long worldPacketsDroppedNoSession { get { return enemyReplicaRecovery.NoSessionDrops; } }
        private byte[] WrapRunPacket(byte[] inner)
        {
            if (!sessionStarted || sessionEpoch == 0 || wireSessionId == Guid.Empty) return inner;
            return WrapWithScope(inner, 0, WireProtocol.ScopeRun);
        }
        private void SendRunPacket(byte[] packet, PeerHandle target)
        {
            SendTo(WrapRunPacket(packet), target);
        }
        private void BroadcastRunPacket(byte[] packet)
        {
            BroadcastPacket(WrapRunPacket(packet));
        }
        private void HandleWorldEnvelope(byte[] packet, PeerHandle source)
        {
            WireEnvelope envelope;
            byte[] ownedInner;
            int batchCount;
            if (!TryPrepareWorldEnvelope(packet, 0, packet.Length, coalescedUnpackScratch,
                out envelope, out ownedInner, out batchCount))
            {
                sessionAdmission.RecordEnvelopeReject();
                ProfileInvalidPacket(MsgWorldEnvelope);
                return;
            }
            DispatchWorldEnvelope(packet, source, envelope, ownedInner, batchCount);
        }

        private void DispatchWorldEnvelope(byte[] packet, PeerHandle source, WireEnvelope envelope,
            byte[] ownedInner, int batchCount)
        {
            int innerOffset = envelope.InnerOffset;
            byte innerType = packet[innerOffset + 4];
            bool posePayload;
            if (!AdmitWorldEnvelope(envelope, innerType, out posePayload)) return;

            worldReplayOrigin.AdmitWorldEnvelope(envelope.OriginBindingId);
            if (posePayload)
            {
                TraceFloorTransitionPacket(innerType, FloorPacketTraceGate.PoseRoute);
                ApplyEnvelopedRemotePose(packet, source, envelope);
                return;
            }
            if (IsClient)
            {
                if (!source.Equals(manualPeer))
                {
                    TraceFloorTransitionPacket(innerType, FloorPacketTraceGate.Source);
                    // R6-P12: same uncounted source gate as HandlePacket's, one layer
                    // deeper - counted so "read from the socket but never dispatched"
                    // can be attributed to the endpoint the datagram actually came from.
                    envSrcMismatch++;
                    if (innerType == MsgGoopChunk) envSrcMismatchChunk++;
                    return;
                }
                // R6-P12: the last point before the dispatch chain, counted for the
                // baseline chunk type so "entered the envelope handler" and "reached
                // the dispatch" can be compared directly.
                if (innerType == MsgGoopChunk) envChunkToDispatch++;
                TraceFloorTransitionPacket(innerType, FloorPacketTraceGate.Dispatch);
            }
            if (batchCount != 0)
            {
                Peer connection;
                if (IsClient || TryGetClientWorldSender(source, innerType, out connection))
                    DispatchStateCoalescedBatch(packet, source, IsClient, batchCount);
                return;
            }
            DeliverWorldInner(packet, source, innerOffset, envelope.InnerLength, innerType, ownedInner);
        }

        private bool AdmitWorldEnvelope(WireEnvelope envelope, byte innerType, out bool posePayload)
        {
            posePayload = innerType == MsgPlayerState;
            // The epoch must always match.  A pose may arrive before the run
            // starts (lobby/foyer), but any other world traffic still requires a
            // live session - that is what keeps pre-Ready requests out.
            // 闸门是"会话开没开"，不是"是不是姿态"：`MsgPlayerShots` 这类游戏内容打包也要求
            // `sessionStarted`（实测 `20260918-140117-819`：开火时主机侧会话还没开，包裹成裸包
            // 发出去、对端整包丢弃，子弹一朵都没落地）。姿态仍然照旧放行——大厅/前厅要靠它。
            bool runPayload = posePayload || WireProtocol.IsRunScopedType(innerType);
            if (envelope.SessionEpoch != sessionEpoch || (!runPayload && !sessionStarted))
            {
                TraceFloorTransitionPacket(innerType, FloorPacketTraceGate.Epoch);
                envelopeSessionRejects++;
                // R6-P12: never-reset tallies for the diagnosis.  The product's own
                // gate counters are cleared with the session, so a transfer refused
                // during an earlier epoch left no trace at all - measured: 512 chunk
                // datagrams read from the socket, 128 reaching the dispatcher, and
                // every printed gate at zero.
                if (innerType == MsgGoopChunk) envChunkEpochRejectsEver++;
                else if (innerType == MsgGoopBaselineBegin) envBeginEpochRejectsEver++;
                else if (innerType == MsgGoopBaselineEnd) envEndEpochRejectsEver++;
                // E7 诊断（2026-09-19，只读）：死亡描述符是否就在这道门里被丢？按内层类型分类累计。
                else if (innerType == MsgEnemyDeath) envDeathEpochRejectsEver++;
                else if (innerType == MsgEnemyRemove) envRemoveEpochRejectsEver++;
                // A live op that arrives while this end is not yet in the session is gone for good
                // once the host's journal trims past it, so the family is counted separately.  Kept
                // out of the chain above on purpose: an `if` in the middle of it would steal the
                // remaining `else if` arms.
                if (innerType == MsgGoopOps) envSessionGoopOpRejects++;
                if (innerType == MsgPlayerViewport) ViewportGateRejected("world-envelope session/epoch", "epoch=" + envelope.SessionEpoch);
                return false;
            }
            // R2: the wire session is part of the identity.  A datagram minted by
            // an earlier host process (or by a build that never learned this
            // session) is refused before any handler sees it.
            if (!envelope.WireSessionId.Equals(wireSessionId))
            {
                TraceFloorTransitionPacket(innerType, FloorPacketTraceGate.Wire);
                wireSessionRejects++;
                if (innerType == MsgGoopChunk) envChunkWireRejectsEver++;
                if (innerType == MsgGoopBaselineBegin) envBeginWireRejectsEver++;
                if (innerType == MsgGoopBaselineEnd) envEndWireRejectsEver++;
                if (innerType == MsgPlayerViewport) ViewportGateRejected("world-envelope wire-session", "wire=" + WireSessionKey.ShortId(envelope.WireSessionId));
                return false;
            }
            bool runScoped = envelope.Scope == WireProtocol.ScopeRun;
            int floor = envelope.Floor;
            // MsgEnemyHit (0x20) is run-scoped but carries the target's floor.
            // A first delivery after ID reuse is not in the host's dedup history yet.
            if ((!runScoped || innerType == 0x20) && floor != (IsClient ? myFloor : hostFloorCounter))
            {
                TraceFloorTransitionPacket(innerType, FloorPacketTraceGate.Floor);
                envelopeFloorRejects++;
                if (innerType == MsgGoopChunk) envFloorRejectsChunk++;
                if (innerType == MsgGoopChunk) envChunkFloorRejectsEver++;
                if (innerType == MsgGoopBaselineBegin) envBeginFloorRejectsEver++;
                if (innerType == MsgGoopBaselineEnd) envEndFloorRejectsEver++;
                // Same reason as the session gate's: the family decides whether the loss is
                // recoverable from the journal or has to be settled by a snapshot.
                if (innerType == MsgGoopOps) envFloorGoopOpRejects++;
                if (innerType == MsgPlayerViewport)
                    ViewportGateRejected("world-envelope floor", "floor=" + floor + " local=" + (IsClient ? myFloor : hostFloorCounter));
                return false;
            }
            return true;
        }

        private void DeliverWorldInner(byte[] packet, PeerHandle source, int innerOffset, int innerLength,
            byte innerType, byte[] ownedInner)
        {
            byte[] inner = ownedInner;
            if (inner == null)
            {
                if (ShotRecordLayout.IsPackedAt(packet, innerOffset, innerLength, innerType))
                {
                    int expandedLength = ShotRecordLayout.ExpandedLengthAt(packet, innerOffset, innerType);
                    inner = BorrowEnvelopeInnerBuffer(expandedLength);
                    ShotRecordLayout.ExpandIntoAt(packet, innerOffset, innerLength, innerType, inner);
                }
                else if (CanBorrowEnvelopeInner(innerType))
                {
                    inner = BorrowEnvelopeInnerBuffer(innerLength);
                    Buffer.BlockCopy(packet, innerOffset, inner, 0, inner.Length);
                }
                else if (innerType == MsgBossFlagProgress || innerType == MsgBossFlagProgressAck)
                {
                    PoseBufferSlot slot = innerType == MsgBossFlagProgressAck ? bossAckReceive
                        : innerLength == CharacterRelaySize ? bossCharacterReceive : bossProgressReceive;
                    inner = slot.Rent(innerLength);
                    try
                    {
                        Buffer.BlockCopy(packet, innerOffset, inner, 0, inner.Length);
                        if (IsClient) DispatchClientWorldPacket(inner, source);
                        else HandleClientWorldPacket(inner, source);
                    }
                    finally { slot.Return(inner); }
                    return;
                }
                else inner = PacketInput.CopyOwned(packet, innerOffset, innerLength);
            }
            if (IsClient) DispatchClientWorldPacket(inner, source);
            else HandleClientWorldPacket(inner, source);
        }

        // HandleWorldPacket itself has Harmony prefixes. Capture before entering
        // any of them, even when no owner exists. Lease the receive buffer across
        // the entire prefix/body stack, including nested, unrelated receives.
        private readonly List<byte[]> nestedHitReceive = new List<byte[]>();
        private int hitReceiveDepth;

        private void DispatchClientWorldPacket(byte[] data, PeerHandle from)
        {
            bool batch = data.Length >= 5 && data[4] == WireProtocol.MsgEnemyHitBatchAck;
            if (!batch && (data.Length < 12 || data[4] != MsgEnemyHitAck))
            {
                HandleWorldPacket(data, from);
                return;
            }
            // At the recursion limit defer to the reliable retry, never alias a live frame.
            if (hitReceiveDepth >= MaxHitAckDepth || (batch && !ValidateEnemyHitBatchAckPacket(data))) return;
            int count = batch ? data[6] : 0;
            int n = data.Length;
            bool borrowed = n < envelopeBorrowBuffers.Length && object.ReferenceEquals(envelopeBorrowBuffers[n], data);
            // Keep a spare per depth and batch size. Alternating counts must not evict
            // each other's buffers during nested receives. Slot zero is the single ACK.
            int slot = hitReceiveDepth * (MaxHitAckRecords + 1) + count;
            if (borrowed)
            {
                while (nestedHitReceive.Count <= slot) nestedHitReceive.Add(null);
                byte[] other = nestedHitReceive[slot];
                envelopeBorrowBuffers[n] = other != null && other.Length == n ? other : null;
            }
            HitTicket previous = combatHitScope.Ack;
            byte[] previousBatch = currentHitAckBatch;
            HitTicket[] owners = null;
            int depth = hitAckScratchDepth;
            ++hitReceiveDepth;
            try
            {
                currentHitAckBatch = batch ? data : null;
                if (batch)
                {
                    combatHitScope.BeginBatchAck();
                    if (hitAckOwners.Count == depth) hitAckOwners.Add(new HitTicket[MaxHitAckRecords]);
                    if (nestedHitAckScratch.Count < depth) nestedHitAckScratch.Add(new byte[24]);
                    owners = hitAckOwners[depth];
                    // Capture missing keys too, before the very first world prefix.
                    for (int i = 0; i < count; i++)
                        owners[i] = CaptureHitAck(BitConverter.ToUInt32(data, 8 + 14 * i));
                    ++hitAckScratchDepth;
                }
                else combatHitScope.BeginAck(CaptureHitAck(BitConverter.ToUInt32(data, 8)));
                HandleWorldPacket(data, from);
            }
            finally
            {
                combatHitScope.RestoreAck(previous);
                currentHitAckBatch = previousBatch;
                hitAckScratchDepth = depth;
                if (owners != null) Array.Clear(owners, 0, count);
                --hitReceiveDepth;
                if (borrowed)
                {
                    nestedHitReceive[slot] = envelopeBorrowBuffers[n];
                    envelopeBorrowBuffers[n] = data;
                }
            }
        }

        private bool TryGetClientWorldSender(PeerHandle source, byte opcode, out Peer connection, byte[] packet = null)
        {
            connection = null;
            if (!hosting || !peers.TryGetValue(source, out connection) || connection == null || connection.assignedSlot <= 0)
            {
                if (opcode == MsgPlayerViewport)
                    ViewportGateRejected("host peer lookup", "hosting=" + hosting + " known=" + peers.ContainsKey(source));
                return false;
            }
            // Rebinding can reuse the handle, slot and hit history. Check the
            // sender before refreshing liveness or looking up a cached answer.
            // 0x89 uses the high bit to negotiate echo/query support, never as part of the slot.
            bool corpseInput = opcode == 0x89 /* MsgCorpseKick */;
            if (corpseInput && (packet == null || packet.Length < 8 || connection.assignedSlot > 3 /* 402 client slots */
                || (packet[5] & 0x7f) != connection.assignedSlot)) return false;
            bool hit = opcode == 0x20 /* MsgEnemyHit */ || opcode == WireProtocol.MsgEnemyHitBatch;
            // BurnBurst, ItemPoof, attached and world-point batches put the owner
            // after the count. Exploder and persistent deltas use [5] directly.
            bool batchVfx = opcode == 0xD7 || opcode == 0xD8 || opcode == 0x3B || opcode == 0x3F;
            bool checkOwner = hit || batchVfx || opcode == 0x3D || opcode == 0x3E;
            if (checkOwner && (packet == null || packet[batchVfx ? 6 : 5] != connection.assignedSlot)) return false;
            // Shared keys put 'K', not the slot, in byte 5. Authenticate the binding here;
            // the ledger handler checks participant, floor and transaction after the recovery gates.
            bool keyRequest = opcode == DoorLockWire.MsgDoorLockRequest && packet != null && packet.Length == SharedKeyWire.Size;
            if ((checkOwner || corpseInput || keyRequest || opcode == MsgActiveItemUse || opcode == MsgGoopBaselineApplied
                || opcode == 0xE2 /* MsgGhostShotIntent */ || opcode == 0xEB /* MsgSpiceState */)
                && (currentEnvelopeBinding == 0u || currentEnvelopeBinding != connection.originBinding)) return false;
            connection.lastRx = 0f;
            return true;
        }

        // A relay arrives over the host link, but belongs to the original identity.
        // Reset sequence-only consumers together, never for an unverified binding.
        private readonly uint[] compatVisualBindings = new uint[MaxPeers + 1];
        private int retiredVisualSlots;

        // 最终消息号别名（指向 CompatPersistentVisualWire.Message = 0x3E）。
        private const byte MsgCompatPersistentVisual = CompatPersistentVisualWire.Message;

        private sealed class PersistentVisualUnityContext : ICompatUnityVisualContext
        {
            private readonly EtgMultiplayerPlugin plugin;
            internal PersistentVisualUnityContext(EtgMultiplayerPlugin plugin) { this.plugin = plugin; }

            public uint[] Bindings { get { return plugin.compatVisualBindings; } }

            public bool Current(int slot, uint binding)
            {
                if (!plugin.IsClient)
                {
                    Peer sender = plugin.FindPeerBySlot(slot);
                    return sender != null && sender.originBinding == binding;
                }
                if (slot == plugin.mySlot) return binding == plugin.localOriginBinding;
                Peer player;
                return plugin.remotePlayers.TryGetValue(slot, out player)
                    && plugin.RemoteIdentityAdmitted(slot, binding, player);
            }

            public uint LegacyBinding(int slot)
            {
                Peer player;
                if ((plugin.retiredVisualSlots & (1 << slot)) != 0
                    || !plugin.remotePlayers.TryGetValue(slot, out player)
                    || !plugin.RemoteIdentityAdmitted(slot, player.originBinding, player)) return 0;
                return player.originBinding;
            }

            public void Adopt(int slot, uint binding)
            {
                plugin.SetCompatVisualOrigin(slot, binding, false);
            }

            public Transform ResolveAttachParent(byte slot, bool attachToBody)
            {
                GameObject ghost;
                if (!plugin.ghosts.TryGetValue(slot, out ghost) || ghost == null) return null;
                if (attachToBody)
                {
                    tk2dBaseSprite body = plugin.BodySpriteFor(slot, ghost);
                    if (body != null) return body.transform;
                }
                return ghost.transform;
            }
        }

        private CompatPersistentVisualUnity compatPersistentVisualUnity;
        private CompatPersistentVisualController compatPersistentVisualController;

        private CompatPersistentVisualController EnsureCompatPersistentVisualController()
        {
            CompatPersistentVisualUnity.EnsureResolver();
            if (compatPersistentVisualController == null)
            {
                compatPersistentVisualUnity = new CompatPersistentVisualUnity(new PersistentVisualUnityContext(this));
                compatPersistentVisualController = compatPersistentVisualUnity.Controller;
            }
            return compatPersistentVisualController;
        }

        internal bool PublishCompatPersistentVisualAttach(
            uint instanceId, string assetKey,
            Vector3 localOffset, Vector3 localScale, Color32 tint,
            bool visible, bool flipX, bool flipY, bool attachToBody, short sortingOrder)
        {
            if (!sessionStarted || !LocalVitalsReady()) return false;
            EnsureCompatPersistentVisualController();
            byte[] packet;
            if (!compatPersistentVisualUnity.TryLocalAttach(IsClient ? mySlot : (byte)0, ProtocolRevision,
                instanceId, assetKey, localOffset, localScale, tint, visible, flipX, flipY, attachToBody,
                sortingOrder, out packet)) return false;
            if (IsClient) SendWorldPacket(packet, manualPeer);
            else BroadcastWorldPacket(packet);
            return true;
        }

        internal bool PublishCompatPersistentVisualDetach(uint instanceId)
        {
            if (!sessionStarted || !LocalVitalsReady()) return false;
            if (compatPersistentVisualController == null) return false;
            byte slot = IsClient ? mySlot : (byte)0;
            byte[] packet;
            if (!compatPersistentVisualController.TryLocalDetach(slot, instanceId, ProtocolRevision, out packet)) return false;
            if (IsClient) SendWorldPacket(packet, manualPeer);
            else BroadcastWorldPacket(packet);
            return true;
        }

        private void HandleCompatPersistentVisualUplink(byte[] packet, Peer connection)
        {
            if (IsClient || CompatPersistentVisualWire.HostSnapshot(packet[7])
                || !AcceptCompatVisualOrigin(packet[5], connection)) return;
            uint binding = currentEnvelopeBinding;
            CompatPersistentVisualController ctrl = EnsureCompatPersistentVisualController();
            bool shouldRelay;
            if (!ctrl.HandleHostUplink(packet, (byte)connection.assignedSlot, ProtocolRevision, out shouldRelay)) return;
            if (!shouldRelay) return;
            RelayCompatVisual(packet, connection, binding);
        }

        private void ReceiveCompatPersistentVisual(byte[] packet)
        {
            if (!IsClient) return;
            // Only a host snapshot may contain records for multiple slots. Deltas
            // must instead match their own slot, including slot zero for host deltas.
            bool snapshot = CompatPersistentVisualWire.HostSnapshot(packet[7]);
            if ((snapshot && packet[5] != 0) || !AcceptCompatVisualOrigin(snapshot ? 0 : packet[5], null)) return;
            CompatPersistentVisualController ctrl = EnsureCompatPersistentVisualController();
            ctrl.ApplyFromHost(packet, mySlot, ProtocolRevision);
        }

        private void ReplayCompatPersistentVisualsTo(PeerHandle target)
        {
            if (IsClient || !sessionStarted || compatPersistentVisualController == null) return;
            byte[] snapshot = compatPersistentVisualController.BuildSnapshotPacket(ProtocolRevision);
            if (snapshot != null) SendWorldPacket(snapshot, target);
        }

        private void TickCompatPersistentVisuals()
        {
            if (compatPersistentVisualController == null || compatPersistentVisualController.ActiveCount == 0) return;
            if (!sessionStarted || GameManager.Instance.IsLoadingLevel)
            {
                ClearCompatPersistentVisuals();
                return;
            }
            if (ClientRecoveryBlocked) return;
            byte localSlot = IsClient ? mySlot : (byte)0;
            compatPersistentVisualUnity.Tick(localSlot);
        }

        private void ClearCompatPersistentVisualSlot(int slot, bool retired = true)
        {
            if (slot < 0 || slot > CompatPersistentVisualWire.MaxSlot) return;
            // Record roster removal even if no visual has arrived yet.
            if (retired && IsClient && slot != 0) retiredVisualSlots |= 1 << slot;
            if (compatPersistentVisualController != null) compatPersistentVisualController.ClearSlot((byte)slot);
        }

        private void ClearCompatPersistentVisuals()
        {
            retiredVisualSlots = 0;
            if (compatPersistentVisualController == null) return;
            compatPersistentVisualUnity.Clear();
        }

        private bool AcceptCompatVisualOrigin(int slot, Peer sender)
        {
            uint binding = currentEnvelopeBinding;
            if (binding == 0 || slot < 0 || slot > MaxPeers) return false;
            if (IsClient)
            {
                Peer owner;
                if (slot == mySlot || !remotePlayers.TryGetValue(slot, out owner)
                    || !RemoteIdentityAdmitted(slot, binding, owner)) return false;
            }
            else if (!hosting || sender == null || slot == 0
                || sender.assignedSlot != slot || sender.originBinding != binding) return false;

            SetCompatVisualOrigin(slot, binding, true);
            return true;
        }

        // A completed host page replaces its own persistent records and history
        // atomically; only reset the other visual consumers in that case.
        private void SetCompatVisualOrigin(int slot, uint binding, bool clearPersistent)
        {
            if (compatVisualBindings[slot] == binding) return;
            if (compatVisualBindings[slot] != 0)
            {
                ClearCompatAttachedVfxSlot(slot);
                ClearCompatWorldPointVfxSlot(slot);
                if (clearPersistent) ClearCompatPersistentVisualSlot(slot, false);
            }
            compatVisualBindings[slot] = binding;
        }

        private void RelayCompatVisual(byte[] packet, Peer sender, uint binding)
        {
            // Playback can run mod callbacks. Never relabel an old event after a rebind.
            if (sender.originBinding == binding)
                RelayWrappedPoseForOrigin(packet, (ushort)hostFloorCounter, sender);
        }

        private void HandleClientWorldPacket(byte[] packet, PeerHandle source)
        {
            Peer connection;
            if (!TryGetClientWorldSender(source, packet[4], out connection, packet)) return;
            if (TryUpBeforeRecovery(packet, source, connection)) return;

            if (connection.recoveryRequired && packet[4] != MsgEnemyRequest)
            {
                if (packet[4] == MsgPlayerViewport) ViewportGateRejected("host recovery pending", "slot=" + connection.assignedSlot);
                return;
            }
            // R2 recovery barrier: no gameplay commit before the baseline of the
            // current (wire session, branch, floor) is installed.  Enemy
            // requests stay allowed - they are how a replica catches up.
            if (packet[4] != MsgEnemyRequest && !recoveryReadiness.AllowGameplayRequest())
            {
                if (packet[4] == MsgPlayerViewport)
                    ViewportGateRejected("recovery barrier", recoveryReadiness.StageName);
                return;
            }

            // A matching route consumes the packet even if its handler does not act on it.
            if (TryUpAudioAndEffects(packet, source, connection)) return;
            if (TryUpPlayerPresentation(packet, connection)) return;
            if (TryUpCombatAndStats(packet, source, connection)) return;
            if (TryUpTransactions(packet, source, connection)) return;
            if (TryUpRelaysAndObjects(packet, source, connection)) return;
            TryUpMotionAndDescriptors(packet, source, connection);
        }

        private bool TryUpBeforeRecovery(byte[] packet, PeerHandle source, Peer connection)
        {
            if (packet[4] == CrestOfferingWire.Message
                && (packet[6] == (byte)CrestOfferingCommand.Ack
                    || packet[6] == (byte)CrestOfferingCommand.Query
                    || packet[6] == (byte)CrestOfferingCommand.Cancel))
            {
                HandleCrestOfferingPacket(packet, source);
                return true;
            }
            // 0x86 install receipt: transport/install confirmation (same class as the authored-audio
            // ACK below), not a gameplay commit: handle before the recovery/readiness gates.
            if (packet[4] == MsgGoopBaselineApplied) { HandleGoopBaselineApplied(packet, source); return true; }
            // Receiver storage ACKs do not authorize gameplay or complete recovery.
            if (packet[4] == AuthoredAudioDeliveryWire.AckMessage)
            { HandleAuthoredAudioDeliveryAck(packet, connection); return true; }
            if (packet[4] == MsgSellControl)
            {
                if (currentEnvelopeBinding == connection.originBinding) HandleSellControl(packet, source);
                return true;
            }
            if (packet[4] == GunSoulResetWire.AckMessage) { HandleGunSoulAck(packet, connection.assignedSlot); return true; }
            if (packet[4] == StateFrameCoalesceWire.Message)
            { HandleStateCoalescedBatch(packet, source, false); return true; }
            if (packet[4] == MsgHuntProgressAck)
            { HandleHuntProgressAck(packet, connection); return true; }
            if (packet[4] == MsgEnemyKillProgressAck)
            { HandleEnemyKillProgressAck(packet, connection); return true; }
            if (packet[4] == MsgBossFlagProgressAck)
            { HandleBossFlagProgressAck(packet, connection); return true; }
            if (packet[4] == DrillRoomWire.Message && packet[5] == (byte)DrillRoomOperation.Acknowledgement)
            {
                if (currentEnvelopeBinding == connection.originBinding) HandleDrillRoomAcknowledgement(packet, connection);
                return true;
            }
            return false;
        }

        private bool TryUpAudioAndEffects(byte[] packet, PeerHandle source, Peer connection)
        {
            // #220：客机的枪/duck 音频上行（0xBF）按 gameplay 口径过上面的 recovery/ready 门；
            // 恢复期这里拒收，客机 sender 会重试（不绕过门，也不回 ACK）。
            if (packet[4] == AuthoredAudioDeliveryWire.Message)
            { HandleAuthoredAudioUplink(packet, connection); return true; }
            if (packet[4] == CrestOfferingWire.Message)
            { HandleCrestOfferingPacket(packet, source); return true; }
            if (packet[4] == CoopSignalWire.Message)
            { HandleCoopSignalUplink(packet, connection); return true; }
            if (packet[4] == PlayerImpactAudioWire.Message)
            { HandlePlayerImpactAudioUplink(packet, connection); return true; }
            if (packet[4] == ConsumablePickupVfxWire.Message)
            { HandleConsumablePickupVfxUplink(packet, connection); return true; }
            // #639：客机自己着火时的那一次爆点上行为主机；主机本地播 + 广播给其余客机。
            if (packet[4] == PlayerBurnBurstWire.Message)
            { HandlePlayerBurnBurstUplink(packet, connection); return true; }
            // #640/#647：客机操作者的翻滚/烟幕弹 poof 上行；主机本地播 + 转发给其余客机。
            if (packet[4] == PlayerItemPoofWire.Message)
            { HandlePlayerItemPoofUplink(packet, connection); return true; }
            if (packet[4] == CompatAttachedVfxWire.Message)
            { HandleCompatAttachedVfxUplink(packet, connection); return true; }
            if (packet[4] == CoopPastDuelWire.Message)
            { HandleCoopPastDuelUplink(packet, connection); return true; }
            // PR17：客机固定世界坐标一次性物品特效上行（0x3F）；主机本地播一次 + 转发给其余客机。
            if (packet[4] == CompatWorldPointVfxWire.Message)
            { HandleCompatWorldPointVfxUplink(packet, connection); return true; }
            if (packet[4] == CompatExploderVfxWire.Message)
            { HandleCompatExploderVfxUplink(packet, connection); return true; }
            return false;
        }

        private bool TryUpPlayerPresentation(byte[] packet, Peer connection)
        {
            // #643：客机自己那份围巾的网格上行；主机本地应用 + 原样转发给其余客机。
            if (packet[4] == ScarfMeshWire.Message)
            { HandleScarfMeshUplink(packet, connection); return true; }
            if (packet[4] == PlayerCheeseWire.Message)
            { HandlePlayerCheeseUplink(packet, connection); return true; }
            if (packet[4] == PlayerCardboardWire.Message)
            { HandlePlayerCardboardUplink(packet, connection); return true; }
            if (packet[4] == MsgPlayerCigaretteState || packet[4] == MsgPlayerCigaretteEvent)
            { HandlePlayerCigaretteUplink(packet, connection); return true; }
            if (packet[4] == MsgPlayerDownwellAfterImageState || packet[4] == MsgPlayerDownwellAfterImageEvent)
            { HandlePlayerDownwellAfterImageUplink(packet, connection); return true; }
            if (packet[4] == MsgPlayerCosmic)
            { HandlePlayerCosmicUplink(packet, connection); return true; }
            if (packet[4] == MsgCompatPersistentVisual)
            { HandleCompatPersistentVisualUplink(packet, connection); return true; }
            if (packet[4] == MsgPlayerBattleStandardState)
            { HandlePlayerBattleStandardUplink(packet, connection); return true; }
            if (packet[4] == MsgPlayerRageFaceState || packet[4] == MsgPlayerRageFaceEvent)
            { HandlePlayerRageFaceUplink(packet, connection); return true; }
            if (packet[4] == MsgPlayerJetpackState)
            { HandlePlayerJetpackUplink(packet, connection); return true; }
            if (packet[4] == MsgGunLightState)
            { HandleGunLightUplink(packet, connection); return true; }
            if (packet[4] == MsgTalkingGunState)
            { HandleTalkingGunUplink(packet, connection); return true; }
            if (packet[4] == MsgBlackHoleState || packet[4] == MsgBlackHoleEnd)
            { HandleBlackHoleUplink(packet, connection); return true; }
            if (packet[4] == MsgInstantSingleVisual)
            { HandleInstantSingleVisualUplink(packet, connection); return true; }
            if (packet[4] == MsgCompatProjectileImpactVfx)
            { HandleCompatProjectileImpactVfxUplink(packet, connection); return true; }
            if (packet[4] == PlayerDustWire.Message)
            { HandlePlayerDustUplink(packet, connection); return true; }
            if (packet[4] == MsgPlayerArmorDrop)
            { HandlePlayerArmorDropUplink(packet, connection); return true; }
            return false;
        }

        private bool TryUpCombatAndStats(byte[] packet, PeerHandle source, Peer connection)
        {
            if (packet[4] == MsgRoomState) HandleRoomState(packet);
            else if (packet[4] == MsgEnemyRequest) HandleEnemyRequest(packet, source);
            else if (packet[4] == ProjectileDescriptorCatalog.MsgTemplateCatalogRequest)
                HandleTemplateCatalogRequest(packet, connection);
            else if (packet[4] == MsgEnemyHit) HandleEnemyHit(packet, source, connection);
            else if (packet[4] == WireProtocol.MsgEnemyHitBatch) HandleEnemyHitBatch(packet, source, connection);
            else if (packet[4] == GripMasterBanishWire.Message)
            {
                GripMasterBanishEvent message;
                if (GripMasterBanishWire.TryRead(packet, ProtocolRevision, out message))
                    HandleGripMasterBanish(message, connection.assignedSlot);
            }
            else if (packet[4] == BelloReactionWire.Message) HandleBelloFiring(packet, connection);
            else if (packet[4] == NpcDoctorWire.Message) HandleDoctorUplink(packet, connection);
            else if (packet[4] == ChallengeRoomWire.Message) HandleClientRoomChallengePacket(packet, connection);
            else if (packet[4] == NpcOxSourceWire.Message) HandleClientNpcOxSource(packet, connection);
            else if (packet[4] == AdrenalineWire.Message) HandleClientAdrenalinePacket(packet, source);
            else if (packet[4] == ChallengeFriendlyFireWire.Message) HandleClientChallengeFriendlyFirePacket(packet, connection);
            else if (packet[4] == MsgCorpseKick) HandleCorpseKick(packet, connection);
            else if (packet[4] == MsgProjectileContact) HandleProjectileContact(packet, source);
            else if (packet[4] == ProjectileReflectionTransportWire.Message) HandleProjectileReflectionTransport(packet, source);
            else if (packet[4] == MsgVitalsReport) AcceptVitalsReport(connection.assignedSlot, packet);
            else if (packet[4] == MsgSuperhotReport && currentEnvelopeBinding == connection.originBinding)
                HandleSuperhotReport(packet, connection);
            else if (packet[4] == MsgSpiceState) HandleSpiceState(packet, connection);
            else if (packet[4] == MsgCloverReport && currentEnvelopeBinding == connection.originBinding)
                HandleCloverReport(packet, connection);
            // P5-10：客户端上报"我（本机这名玩家）累计拾取了多少 A/S"。槽位取这一条连接的分配结果，
            // 不信包内自称；累计量上报因此在主机侧是幂等的（重复到达 delta = 0）。
            else if (packet[4] == MsgMagnificencePickup) HandleMagnificencePickupPacket(connection.assignedSlot, packet);
            // P5-5：客户端上报"本端原生触发点被走到"（它自己 curse ≥ 10 且刚重算）。主机按四人均值
            // 裁决后回 0x93；槽位取这一条连接的分配结果，不信包内自称。
            else if (packet[4] == MsgLotJPulse) HandleLordOfTheJammedPulsePacket(connection.assignedSlot, packet);
            // P5-6：客户端上报"我这一槽位的 19 项属性终值"。槽位取这一条连接的分配结果，
            // 不信包内自称（同 vitals/`P5-10`/`P5-5` 的既有口径）。
            else if (packet[4] == PlayerStatsWire.MsgPlayerStats)
                AcceptPlayerStats(connection.assignedSlot, packet);
            else return false;
            return true;
        }

        private bool TryUpTransactions(byte[] packet, PeerHandle source, Peer connection)
        {
            if (packet[4] == MsgPickupDrop) HandlePickupDrop(packet, source);
            else if (packet[4] == MsgPickupRetract) HandlePickupRetract(packet, source);
            else if (packet[4] == MsgGoopRequest)
            {
                if (packet.Length == GoopWire.RequestSize) HandleGoopRequest(packet, connection);
                else HandleGunGoop(packet, connection);
            }
            else if (packet[4] == MsgCoinClaim) HandleCoinClaim(packet, connection);
            else if (packet[4] == MsgCoinAnnounce) HandleCoinAnnounce(packet, connection);
            else if (packet[4] == MsgCoinGrantAck) HandleCoinGrantAck(packet, connection);
            else if (packet[4] == PersonalCoinRules.MsgCoinPersonalCredit) HandleCoinPersonalCredit(packet, connection);
            else if (packet[4] == MsgPickupClaim) HandlePickupClaim(packet, source);
            else if (packet[4] == MsgPickupAck) HandlePickupAck(packet, source);
            else if (packet[4] == MsgNpcTradeRequest) HandleNpcTradeRequest(packet, source);
            else if (packet[4] == MsgRescuePulse) AcceptRescuePulse(connection.assignedSlot, packet);
            else if (packet[4] == GunSoulResetWire.BonfireMessage) HandleGunSoulBonfire(packet, connection.assignedSlot, source);
            else if (packet[4] == MsgFinalStatsReady) HandleFinalStatsReady(packet, source);
            else if (packet[4] == MsgSettlementAck) HandleSettlementAck(packet, source);
            else if (packet[4] == MsgRocketAck) HandleRocketAck(packet, source);
            else if (packet[4] == MsgBossAssemblyAck) HandleBossAssemblyAck(packet, source);
            else if (packet[4] == MinigameAuthorityWire.Message)
                HandleMinigameAction(packet, connection.assignedSlot);
            else if (packet[4] == MsgBlankUsed) HandleBlankUsed(packet, source);
            // R9.2: a client's active-item strike is submitted here and answered by
            // MsgActiveItemUsed; the host is the only process allowed to run it.
            else if (packet[4] == MsgActiveItemUse) HandleActiveItemUse(packet, source);
            else if (packet[4] == MsgPickupShare) HandlePickupShare(packet, source);
            else return false;
            return true;
        }

        private bool TryUpRelaysAndObjects(byte[] packet, PeerHandle source, Peer connection)
        {
            if (packet[4] == MsgPlayerShots) RelayPlayerShotPacket(packet, source, false);
            else if (packet[4] == GhostShotWire.MsgGhostShotIntent)
                AcceptGhostShotIntent(connection.assignedSlot, GhostShotWire.ReadIntent(packet), connection.originBinding);
            // P5-12/P5-13：同伴/Guon 的上报由主机中继给其余端（持有端 → 主机 → 全体）。
            else if (packet[4] == CompanionsWire.MsgState) RelayCompanionPacket(packet, source, false);
            else if (packet[4] == CompanionsWire.MsgEnds) RelayCompanionPacket(packet, source, true);
            else if (packet[4] == CompanionPetWire.Message) HandleCompanionPetUplink(packet, connection);
            // 门锁：客户端请求 → 主机裁决（槽位取连接的分配结果，不信包内自称）。
            else if (packet[4] == DoorLockWire.MsgDoorLockRequest)
            {
                if (packet.Length == SharedKeyWire.Size)
                    TryHandleSharedKeyPacketFromClient(packet, 0, packet.Length, connection);
                else if (packet.Length == DoorLockWire.RequestSize)
                    HandleDoorLockRequest(packet, connection);
            }
            // P5-19：客户端宣告"我缓存了哪几口箱"（主机登记后负责换层时生成与权威移除）。
            else if (packet[4] == ChestCarryWire.MsgChestCarry) HandleChestCarry(packet, connection);
            // P5-19①（Revision 65）：客户端的地图点选传送请求（主机校验目标房存在性后回裁决；
            // 槽位只用于回包寻址，执行在请求端本地）。
            else if (packet[4] == MapTeleportWire.MsgMapTeleportRequest)
                HandleMapTeleportRequest(packet, connection);
            // W-1：客户端回报的死亡流 terminal 水位（主机据此定向补发；槽位取连接分配结果，
            // 不信包内自称）。
            else if (packet[4] == DeathStreamWire.MsgDeathAck) HandleDeathAckPacket(packet, connection);
            // P5-7：神龛的使用请求（0x96 是**双向**的：主机侧在这里收请求，主机裁决后的世界物件结果
            // 复用它自己那条 28 字节包从 `HandleWorldPacket` 回到客户端）。槽位取连接的分配结果。
            else if (packet[4] == ShrineRules.MsgUse) HandleShrineUsePacket(packet, connection);
            // P5-11：生命分配器的存入/取出请求（槽位取连接的分配结果，不信包内自称）。
            else if (packet[4] == EtgMultiplayerHeartStorageWire.MsgDeposit)
                HandleHeartDepositPacket(packet, connection);
            else if (packet[4] == EtgMultiplayerHeartStorageWire.MsgWithdraw)
                HandleHeartWithdrawPacket(packet, connection);
            else return false;
            return true;
        }

        private bool TryUpMotionAndDescriptors(byte[] packet, PeerHandle source, Peer connection)
        {
            if (packet[4] == MsgPlayerShotEnds) RelayPlayerShotPacket(packet, source, true);
            else if (packet[4] == BigShotgunWire.Message) RelayBigShotgunVisual(packet, source);
            else if (packet[4] == InstantSlowWire.Message) HandleInstantSlow(packet, source);
            else if (packet[4] == MsgPlayerMesh) RelayPlayerMeshPacket(packet, source, false);
            else if (packet[4] == MsgPlayerMeshEnds) RelayPlayerMeshPacket(packet, source, true);
            // Clients can push flipped tables too; the host applies the
            // reported pose and rebroadcasts its authoritative version.
            else if (packet[4] == MsgTableFlip) HandleClientTablePush(packet, connection);
            else if (packet[4] == MsgEnvironmentState) HandleEnvironmentRequest(packet, connection);
            // D27：客户端的上/下车请求与（驾驶者身份的）车姿上报，全部由 host 校验后广播全表。
            else if (packet[4] == MsgMineCartRequest) HandleMineCartRequest(packet, connection);
            else if (packet[4] == MsgPlayerViewport) HandlePlayerViewport(packet, connection);
            // Without this branch the host silently dropped every teammate's
            // name announcement and its team HUD stayed on the P1..P4
            // fallback, even though the packets were arriving.
            else if (packet[4] == MsgPlayerName) HandlePlayerNamePacket(packet);
            // R8.3: a client's weapon descriptor is the host's to relay, exactly like its shots -
            // without this branch the host would ingest nothing and every other client would stay
            // gated on a descriptor that never arrived.
            else if (packet[4] == MsgWeaponDescriptor) HandleClientWeaponDescriptor(packet, connection);
            else if (packet[4] == MsgWeaponDescriptorRequest) HandleClientWeaponDescriptorRequest(packet, connection);
            else return false;
            return true;
        }

        private byte[] BuildEnemyDefinition(int id, EnemyState state)
        {
            string guid = state.guid;
            if (string.IsNullOrEmpty(guid) && state.actor != null) guid = EnemyResourceIdentity(state.actor);
            if (string.IsNullOrEmpty(guid)) guid = "unknown";
            // R5 (plan 8.2.1): every resource the host describes enters the
            // negotiated catalog, so a late bullet is answered by id, not by an
            // inline resource payload.
            if (guid != "unknown") AddCatalogGuid(guid);
            byte[] name = Encoding.ASCII.GetBytes(guid);
            int length = Math.Min(name.Length, 255);
            // R10.3 (plan 13.5, 变形/终态交错那一类): the definition carries the entity's own
            // position.  Without it a replica is born at its prefab's origin and stays there until
            // the first pose sample arrives - and a terminal that arrives first presents every
            // end-anchored effect (the corpse VFX, the `ExplodeOnDeath` body's explosion) at the
            // world origin.  Measured on the predecessor build: `20260916-235033-249` B drew the
            // authority's explosion at (1.0, 1.1) while the authority's death point was
            // (108.5, 121.1) - 107 units away, on the same four-end run that C and D got right
            // (they had a pending pose, B did not).
            Vector3 position = state.actor != null ? state.actor.transform.position : state.net;
            if (state.hasPublishedPosition && (position.x != state.publishedPosition.x
                || position.y != state.publishedPosition.y || position.z != state.publishedPosition.z))
                state.sampleSeq = NextEnemySnapSeq();
            state.publishedPosition = position;
            state.hasPublishedPosition = true;
            // Existing database identities retain the protocol-67 dummy/body flag.
            // Component identities already resolve to one specific native body.
            bool realBody = false;
            if (state.actor != null && !(state.actor is AIActorDummy))
            {
                AIActor entryPrefab = null;
                try { entryPrefab = ResolveEnemyResourcePrefab(guid); } catch (Exception) { }
                realBody = entryPrefab is AIActorDummy;
            }
            byte[] packet = new byte[26 + length];
            WriteWorld(packet, 0, Magic);
            packet[4] = MsgEnemySpawn;
            WriteWorld(packet, 6, (ushort)id);
            packet[8] = (byte)length;
            Array.Copy(name, 0, packet, 9, length);
            int tail = 9 + length;
            WriteWorld(packet, tail, position.x);
            WriteWorld(packet, tail + 4, position.y);
            WriteWorld(packet, tail + 8, position.z);
            packet[tail + 12] = realBody ? (byte)1 : (byte)0;
            WriteWorld(packet, tail + 13, state.sampleSeq);
            return packet;
        }

        private static bool TryReadEnemyDefinitionSampleSequence(byte[] data, int positionOffset, out uint sequence)
        {
            if (data.Length < positionOffset + 17)
            {
                sequence = 0;
                return false;
            }
            sequence = BitConverter.ToUInt32(data, positionOffset + 13);
            return true;
        }

        private void TickEnemyRecovery(float dt)
        {
            MaintainEnemyCaches();
            enemyReplicaRecovery.AdvanceRecovery(dt);
            // P3-2：这里**不能再要求 `missingEnemyIds` 非空** —— 陈旧复制体（有本地状态、但很久没收到姿态）
            // 不会被登记进 `missingEnemyIds`，而它恰恰是"主机早已终结、移除包在我们到达之前就播完"的那种。
            if (enemyReplicaRecovery.RecoveryPending || !TransportReady) return;
            enemyReplicaRecovery.ReloadRecovery();
            List<int> ids = worldCache.enemyRecoveryIds;
            ids.Clear();
            foreach (int id in missingEnemyIds)
            {
                if (pendingEnemySpawns.ContainsKey(id) || enemyDefinitionsById.ContainsKey(id)) continue;
                // R5 (plan 8.2.3): a tombstoned entity can still own a late
                // projectile.  Without a terminal descriptor its template can
                // never resolve, so ask for the descriptor even though the
                // entity itself must never be re-created; once a removal arrives
                // with no descriptor the request set below stops asking.
                if (IsEnemyTombstoned(id) && !string.IsNullOrEmpty(DeadEnemyGuid(id))) continue;
                ids.Add(id);
                if (ids.Count >= 100) break;
            }
            // P3-2：**陈旧复制体回收**。判据是 `lastPacket`（最近一次该复制体的姿态/包时间）——
            // 2.5s 远大于快照间隔；每次最多带 8 个，避免风暴。主机对"自己已经没有的 id"回补偿移除，
            // 客户端收到后走正常的 `HandleEnemyRemove`（墓碑 + 移除），幽灵就此消失。
            if (IsClient)
            {
                float staleBefore = Time.unscaledTime - 1.2f;   // P3-2：窗口收紧（快照间隔 ~0.1s），避免稀疏姿态刷新掩盖真陈旧
                int staleQueued = 0;
                Rect localViewport;
                bool hasViewport = LocalGameplayViewport(out localViewport);
                foreach (KeyValuePair<int, EnemyState> kv in enemyStates)
                {
                    if (staleQueued >= 32) break;
                    EnemyState staleState = kv.Value;
                    if (staleState == null || staleState.actor == null) continue;
                    if (staleState.lastPoseAt > staleBefore) continue;   // P3-2：改用真正会刷新的姿态时间
                    // 规格 A：收敛出视口的活体副本是"停放的"，不是"缺原体的幽灵"——它不收姿态也不再
                    // 每 0.25s 发 `0x14` 请求（否则就是不收敛时的请求风暴）。走回本地玩家视野时，
                    // 正常重校验会给它一次请求，由主机答复决定去留。
                    if (EnemyReplicaParked(staleState, localViewport, hasViewport)) continue;
                    if (missingEnemyIds.Contains(kv.Key)) continue;
                    ids.Add(kv.Key);
                    staleQueued++;
                    staleReplicaRequests++;
                    if (worldCache.staleReplicaLogs < 12)
                    {
                        worldCache.staleReplicaLogs++;
                        LogBoth("stale replica reclaim id=" + kv.Key + " lastPacket=" + staleState.lastPacket.ToString("F1"));
                    }
                }
            }
            if (ids.Count == 0) return;
            byte[] packet = new byte[8 + ids.Count * 2];
            WriteWorld(packet, 0, Magic);
            packet[4] = MsgEnemyRequest;
            packet[5] = mySlot;
            packet[6] = (byte)ids.Count;
            for (int i = 0; i < ids.Count; i++)
                WriteWorld(packet, 8 + i * 2, (ushort)ids[i]);
            SendWorldPacket(packet, manualPeer);
            enemyRecoveryRequestsSent++;
            enemyRecoveryIdsSent += ids.Count;
            ProfileRetry();
        }
        // Single wire format for every host->client removal: [6]=count, then
        // 3B/entry (2B id + 1B death flags).  The periodic broadcast and the
        // compensation reply for a missing ID must build byte-identical
        // packets; the old reply still used 2B records while the receiver
        // validated 3B ones, so a compensation delete was dropped.
        private byte[] BuildEnemyRemovalPacket(List<int> ids, int start, int count, ICollection<int> bossDeathIds,
            ICollection<int> displacerImageIds = null)
        {
            byte[] removal = new byte[8 + 3 * count];
            WriteWorld(removal, 0, Magic);
            removal[4] = MsgEnemyRemove;
            removal[6] = (byte)count;
            for (int i = 0; i < count; i++)
            {
                int id = ids[start + i];
                WriteWorld(removal, 8 + 3 * i, (ushort)id);
                if (silentRetiredEnemyIds.Contains(id))
                {
                    removal[8 + 3 * i + 2] = CompanionAdmission.DeathFlagsSilentRetire;
                    continue;
                }
                removal[8 + 3 * i + 2] = bossDeathIds != null && bossDeathIds.Contains(id)
                    ? DeathFlagsBoss : (byte)0;
                BossChildrenRetirement retirement;
                if (bossChildrenRetirements.TryGetValue(id, out retirement) && !retirement.lifetime.IsReplica
                    && !retirement.lifetime.Finished(Time.unscaledTime, BraveTime.ScaledTimeSinceStartup))
                    removal[8 + 3 * i + 2] |= DeathFlagsStreamedBoss;
                if (displacerImageIds != null && displacerImageIds.Contains(id))
                    removal[8 + 3 * i + 2] |= CompanionAdmission.DeathFlagsDisplacerImage;
            }
            return removal;
        }
        // The death descriptor's own builder and receiver.  Bounded by the envelope like every other
        // world payload, and keyed by the entity id so it is consumed by exactly the terminal for that id.
        private byte[] BuildEnemyDeathPacket(List<EnemyDeathDescriptor> deaths, int start, int count,
            uint streamSeq)
        {
            // Revision 65（W-1）：包尾 +4 字节 streamSeq（可靠流的投递序号，见 `DeathStreamWire`）。
            byte[] packet = new byte[8 + EnemyDeathProfiles.WireRecordSize * count
                + DeathStreamWire.StreamSeqSize];
            ProjectileWire.WriteUInt32(packet, 0, Magic);
            packet[4] = MsgEnemyDeath;
            // The enemy family's count convention with the 0x5x family's revision byte, so the fault
            // engine can address this message's revision at the same offset as its neighbours.
            packet[6] = (byte)count;
            packet[7] = ProtocolRevision;
            for (int i = 0; i < count; i++)
            {
                EnemyDeathDescriptor d = deaths[start + i];
                int off = 8 + EnemyDeathProfiles.WireRecordSize * i;
                ProjectileWire.WriteUInt16(packet, off, (ushort)d.id);
                packet[off + 2] = d.angle;
                packet[off + 3] = d.cause;
                packet[off + 4] = d.category;
                packet[off + 5] = d.flags;
                packet[off + 6] = d.corpsePolicy;
                packet[off + 7] = d.causeFlags;
                packet[off + 8] = d.variant;
                // R10.3 (plan 13.5, fire row): the corpse colour the authority's own corpse path wrote.
                packet[off + 9] = d.tintFlags;
                packet[off + 10] = (byte)Mathf.Clamp(Mathf.RoundToInt(d.deathTint.r * 255f), 0, 255);
                packet[off + 11] = (byte)Mathf.Clamp(Mathf.RoundToInt(d.deathTint.g * 255f), 0, 255);
                packet[off + 12] = (byte)Mathf.Clamp(Mathf.RoundToInt(d.deathTint.b * 255f), 0, 255);
                packet[off + 13] = (byte)Mathf.Clamp(Mathf.RoundToInt(d.deathTint.a * 255f), 0, 255);
            }
            DeathStreamWire.WriteStreamSeq(packet, streamSeq);
            return packet;
        }
        // Revision 65（W-1）：死亡描述符整包进可靠流 —— Observe/去重/挂起/按序消费都在
        // `OfferDeathPacketToStream`（DeathStream.cs），只有"轮到游标"的包才进下面的解析。
        // 主机不接收自己广播的包（世界信封不回环），这条入口事实上只在客户端走。
        private void HandleEnemyDeath(byte[] data)
        {
            OfferDeathPacketToStream(data);
        }
        // 游标命中后的记录解析（原 `HandleEnemyDeath` 的循环体，语义未动：tombstone /
        // 尸体宽限 / pending 缓存 / 毒因与 tint 计数全部照旧）。
        private void ParseDeathRecords(byte[] data)
        {
            long terminalStarted = System.Diagnostics.Stopwatch.GetTimestamp();
            int n = data[6];
            float now = Time.unscaledTime;
            for (int i = 0; i < n && 8 + EnemyDeathProfiles.WireRecordSize * i
                + EnemyDeathProfiles.WireRecordSize <= data.Length; i++)
            {
                int off = 8 + EnemyDeathProfiles.WireRecordSize * i;
                int id = BitConverter.ToUInt16(data, off);
                // A death for an entity this process already finished with (tombstoned) is not a reason to
                // resurrect anything: the id is never reused, so the descriptor is simply dropped - and it is
                // counted, because a descriptor that arrives after its own terminal is a real wire order
                // (fault-delayed), not a silent no-op.
                bool graced = HasCorpseGrace(id);
                if (IsEnemyTombstoned(id) && !graced)
                {
                    deathDescriptorsTombstoned++;
                    continue;
                }
                EnemyState state;
                enemyDefinitionsById.Remove(id);
                if (!graced && enemyStates.TryGetValue(id, out state)) ApplyEnemyTerminal(state, terminalStarted);
                if (pendingDeathDescriptors.Count >= MaxPendingDeathDescriptors)
                    DropOldestDeathDescriptor();
                EnemyDeathDescriptor d = new EnemyDeathDescriptor();
                d.id = id;
                d.angle = data[off + 2];
                d.cause = data[off + 3];
                d.category = data[off + 4];
                d.flags = data[off + 5];
                // Only the three known policies are acted on: anything else presents nothing, which is
                // the safe direction (a corpse is never invented from an unknown byte).
                d.corpsePolicy = data[off + 6] <= EnemyDeathProfiles.CorpseAuthoritative
                    ? data[off + 6] : EnemyDeathProfiles.CorpseNone;
                // The variant is acted on only when it is one this build knows: an unknown byte must
                // never make a receiver invent a timeline it has no rule for (same direction as the
                // corpse policy above).
                d.causeFlags = data[off + 7];
                d.variant = data[off + 8] <= EnemyDeathProfiles.VariantDissolve
                    ? data[off + 8] : EnemyDeathProfiles.VariantNormal;
                // R10.3 (plan 13.5, fire row): the corpse colour the authority's own corpse path wrote.
                // Only the bit this build knows is acted on; an unknown bit presents no tint (the safe
                // direction - a receiver never invents a colour it has no rule for).
                d.tintFlags = (byte)(data[off + 9] & EnemyDeathProfiles.TintDeathTint);
                d.deathTint = new Color(data[off + 10] / 255f, data[off + 11] / 255f,
                    data[off + 12] / 255f, data[off + 13] / 255f);
                d.receivedAt = now;
                // A descriptor whose terminal already arrived is not a tombstone hit when this end
                // kept the body for it (`corpseGraces`): the grace window is exactly the chance to
                // present the death it could not present at terminal time.  It is deliberately not
                // queued as pending - there is no later terminal left to consume it - and every
                // counter below still sees it, so the cause evidence a run/FIXTURE reads is
                // unchanged (`deathCausePoisonedReceived` is asserted by the T06 cases).
                if (!graced) pendingDeathDescriptors[id] = d;
                deathDescriptorsReceived++;
                if ((d.causeFlags & EnemyDeathProfiles.StatusPoisoned) != 0) deathCausePoisonedReceived++;
                if ((d.tintFlags & EnemyDeathProfiles.TintDeathTint) != 0) deathCauseTintReceived++;
                if (d.corpsePolicy == EnemyDeathProfiles.CorpseNone) deathDescriptorsCorpseNone++;
                else if (d.corpsePolicy == EnemyDeathProfiles.CorpseVisualOnly)
                    deathDescriptorsCorpseVisual++;
                if (graced)
                {
                    EnemyState gracedState = TakeCorpseGrace(id);
                    if (gracedState != null) QueueEnemyDeathVisuals(gracedState, d);
                }
            }
        }
        // The cache is bounded by time *and* by size: a descriptor whose terminal never arrives (a lost
        // removal, an entity removed on another path) must not sit there forever, and a burst must not grow
        // the table without limit.
        private void PruneDeathDescriptors()
        {
            if (pendingDeathDescriptors.Count == 0) return;
            float now = Time.unscaledTime;
            List<int> stale = null;
            foreach (KeyValuePair<int, EnemyDeathDescriptor> kv in pendingDeathDescriptors)
            {
                if (now - kv.Value.receivedAt <= DeathDescriptorTtl) continue;
                if (stale == null) stale = new List<int>();
                stale.Add(kv.Key);
            }
            if (stale == null) return;
            for (int i = 0; i < stale.Count; i++)
            {
                pendingDeathDescriptors.Remove(stale[i]);
                deathDescriptorsDropped++;
            }
        }
        private void DropOldestDeathDescriptor()
        {
            int oldest = -1;
            float oldestAt = float.MaxValue;
            foreach (KeyValuePair<int, EnemyDeathDescriptor> kv in pendingDeathDescriptors)
                if (kv.Value.receivedAt < oldestAt) { oldestAt = kv.Value.receivedAt; oldest = kv.Key; }
            if (oldest >= 0)
            {
                pendingDeathDescriptors.Remove(oldest);
                deathDescriptorsDropped++;
            }
        }
        private void HandleEnemyRequest(byte[] request, PeerHandle source)
        {
            List<int> gone = new List<int>();
            for (int i = 0; i < request[6]; i++)
            {
                int id = BitConverter.ToUInt16(request, 8 + i * 2);
                EnemyState state;
                if (enemyStates.TryGetValue(id, out state) && !TryRetireCompanionEnemy(id, state) && state.actor != null
                    && (!sessionStarted || state.floor == hostFloorCounter)
                    && (state.actor.healthHaver == null || !state.actor.healthHaver.IsDead))
                    SendWorldPacket(BuildEnemyDefinition(id, state), source);
                else gone.Add(id);
            }
            if (gone.Count == 0) return;
            // R5 (plan 8.2.3): a projectile spawn can outlive its owner, and a
            // requester that never saw the spawn *or* the removal has no guid at
            // all.  The terminal descriptor slot still remembers it, so answer
            // the directed request with the resource identity before the
            // removal.  The receiver stores the descriptor without creating a
            // replica and without enabling any AI.
            foreach (int id in gone)
            {
                string guid = DeadEnemyGuid(id);
                if (string.IsNullOrEmpty(guid)) continue;
                // R5 (plan 8.2.1): negotiate the resource instead of inlining it.
                // The entry is added to the catalog first (broadcasting the new
                // fingerprint if it grew), then the terminal answer references the
                // id a client that holds the same catalog can resolve locally.
                uint catalogId = CatalogIdFor(guid, 0, 0, 0, 0);
                if (catalogId == 0u) continue;
                byte[] descriptor = ProjectileDescriptorWire.BuildTerminalDefinition(Magic, ProtocolRevision,
                    (ushort)id, catalogId, descriptorCatalogFingerprint);
                if (descriptor == null) continue;
                // R6-P03: the terminal answer is the danger-close control class
                // (plan 9.3 "Control/terminal fence"): it keeps its reserved share
                // and is not deferred because a bulk transfer is in flight.
                double terminalEstimate = workGovernor.WorkEstimateMs(FrameWorkGovernor.WorkClassControl);
                if (!workGovernor.TryReserveWork(FrameWorkGovernor.WorkClassControl, terminalEstimate,
                    (System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency)))
                {
                    workGovernor.NoteWorkDeferred(FrameWorkGovernor.WorkClassControl);
                    worldCache.terminalReserveRefusals++;
                }
                long terminalStarted = profileClock.ElapsedTicks;
                SendWorldPacket(descriptor, source);
                workGovernor.SettleWork(FrameWorkGovernor.WorkClassControl, terminalEstimate,
                    ProfileSeconds(profileClock.ElapsedTicks - terminalStarted) * 1000.0);
                worldCache.terminalDescriptorReplies++;
                missingEnemyIds.Remove(id);
            }
            // Compensation for entities the host no longer tracks.  No death
            // flags: the requester has no replica to animate, and blindly
            // setting the boss bit here would replay a death show for an
            // entity that was already removed and de-duplicated.
            for (int start = 0; start < gone.Count; start += 255)
                SendWorldPacket(BuildEnemyRemovalPacket(gone, start,
                    Math.Min(255, gone.Count - start), null, null), source);
        }
        private void HandleEnemyTerminalDefinition(byte[] packet)
        {
            ushort owner;
            uint catalogId, fingerprint;
            ProjectileDescriptorWire.DescriptorError error;
            if (!ProjectileDescriptorWire.ValidateTerminalDefinition(packet, ProtocolRevision, out owner,
                out catalogId, out fingerprint, out error))
            {
                worldCache.terminalDescriptorRejects++;
                return;
            }
            // R5 (8.2.1): the resource identity comes from the *negotiated* catalog.
            // An id or fingerprint we cannot resolve is never guessed: the catalog
            // is requested and the pending projectile retries inside its window.
            if (fingerprint != descriptorCatalogFingerprint)
            {
                worldCache.terminalDescriptorCatalogMisses++;
                RequestTemplateCatalog("fingerprint");
                missingEnemyIds.Add(owner);
                return;
            }
            ProjectileDescriptorWire2 entry;
            if (!ProjectileDescriptorCatalog.TryResolve(descriptorCatalog, catalogId, out entry)
                || string.IsNullOrEmpty(entry.guid))
            {
                worldCache.terminalDescriptorCatalogMisses++;
                RequestTemplateCatalog("unknown-id");
                missingEnemyIds.Add(owner);
                return;
            }
            // Descriptor only: this is not a spawn.  No replica, no AI, no
            // collision - the guid lands in the terminal slot so the pending
            // projectile can resolve its template.
            RememberDeadEnemyGuid(owner, entry.guid);
            missingEnemyIds.Remove(owner);
            terminalDescriptorsReceived++;
        }
        // ---- R5 descriptor catalog (plan 8.2.1) -----------------------------
        // The host authors the table as it learns resources; ids are positions in
        // the canonical order, so a client that installed the same table resolves
        // the same ids without any per-entry negotiation.
        private readonly List<ProjectileDescriptorWire2> descriptorCatalog =
            new List<ProjectileDescriptorWire2>();
        private readonly ProjectileCatalogAssemblyCore projectileCatalogAssembly = new ProjectileCatalogAssemblyCore();
        // The four-player scenario also reads this scalar by name.
        private uint descriptorCatalogFingerprint { get { return projectileCatalogAssembly.Fingerprint; } }
        // R6: per-peer resume position for a catalog transfer that the frame
        // budget had to interrupt.
        private readonly Dictionary<PeerHandle, int> catalogSendCursor =
            new Dictionary<PeerHandle, int>();
        private long catalogSendDeferred;
        // R6-P10: completed per-peer catalog streams - the fairness ledger's
        // counterpart to catalogSendDeferred (a stream that keeps deferring and
        // never completes is the shape the aging rule exists to prevent).
        private long catalogStreamsCompleted;
        private void ClearCatalogSendCursors()
        {
            catalogSendCursor.Clear();
        }
        private long catalogChunksReceived, catalogRejects;
        private long catalogChunksSent, catalogRequestsReceived;
        private uint CatalogIdFor(string guid, ushort template, byte kind, byte module, byte variant)
        {
            ProjectileDescriptorWire2 entry = new ProjectileDescriptorWire2();
            entry.guid = guid ?? string.Empty;
            if (entry.guid.Length > ProjectileDescriptorCatalog.MaxGuidLength) return 0u;
            entry.template = template;
            entry.kind = kind;
            entry.module = module;
            entry.variant = variant;
            int index = 0;
            while (index < descriptorCatalog.Count)
            {
                int comparison = ProjectileDescriptorCatalog.Compare(descriptorCatalog[index], entry);
                if (comparison == 0) return (uint)(index + 1);
                if (comparison > 0) break;
                index++;
            }
            if (descriptorCatalog.Count >= ProjectileDescriptorCatalog.MaxCatalogEntries) return 0u;
            descriptorCatalog.Insert(index, entry);
            PublishDescriptorCatalog();
            return (uint)(index + 1);
        }
        private void AddCatalogGuid(string guid)
        {
            if (!string.IsNullOrEmpty(guid)) CatalogIdFor(guid, 0, 0, 0, 0);
        }
        // A new entry changes the fingerprint, so the host tells its peers instead
        // of letting them discover the mismatch on a late bullet.
        //
        // R6-P10: this broadcast used to be an unbudgeted burst - the whole table
        // (one datagram per part) left in a single frame with no reservation and no
        // accounting, which is exactly the shape 9.4 step 5 forbids.  The publish is
        // now a resumable bulk transfer: the cursor survives the frame, every part
        // reserves against the bulk class, and the rest resumes on the next host
        // tick (plan 9.3 "Bulk baseline": credit flow control, bounded per frame).
        private void PublishDescriptorCatalog()
        {
            projectileCatalogAssembly.PublishCatalog(descriptorCatalog);
            if (!hosting || descriptorCatalog.Count == 0) return;
            ClearCatalogSendCursors();
            worldCache.catalogBroadcastPending = true;
            worldCache.catalogBroadcastCursor = 0;
            ServiceCatalogBroadcast();
        }
        private void ServiceCatalogBroadcast()
        {
            if (!worldCache.catalogBroadcastPending) return;
            if (!hosting || descriptorCatalog.Count == 0)
            {
                worldCache.catalogBroadcastPending = false;
                return;
            }
            double now = (System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
            workGovernor.Enter(FrameWorkGovernor.PhaseBusiness, now);
            while (worldCache.catalogBroadcastCursor < descriptorCatalog.Count)
            {
                double estimate = workGovernor.WorkEstimateMs(FrameWorkGovernor.WorkClassBulk);
                if (!workGovernor.TryReserveWork(FrameWorkGovernor.WorkClassBulk, estimate,
                    (System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency)))
                {
                    workGovernor.NoteWorkDeferred(FrameWorkGovernor.WorkClassBulk);
                    worldCache.catalogBroadcastDeferred++;
                    break;
                }
                long started = profileClock.ElapsedTicks;
                byte[] chunk = BuildCatalogChunk(worldCache.catalogBroadcastCursor,
                    Math.Min(ProjectileDescriptorCatalog.MaxEntriesPerChunk,
                        descriptorCatalog.Count - worldCache.catalogBroadcastCursor));
                if (chunk != null)
                {
                    BroadcastWorldPacket(chunk);
                    catalogChunksSent++;
                    worldCache.catalogBroadcastChunks++;
                }
                else worldCache.catalogBroadcastSkipped++;
                workGovernor.SettleWork(FrameWorkGovernor.WorkClassBulk, estimate,
                    ProfileSeconds(profileClock.ElapsedTicks - started) * 1000.0);
                worldCache.catalogBroadcastCursor += ProjectileDescriptorCatalog.MaxEntriesPerChunk;
            }
            workGovernor.Exit((System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency));
            if (worldCache.catalogBroadcastCursor >= descriptorCatalog.Count)
            {
                worldCache.catalogBroadcastPending = false;
                worldCache.catalogBroadcastCursor = 0;
            }
        }
        private byte[] BuildCatalogChunk(int start, int count)
        {
            int parts = (descriptorCatalog.Count + ProjectileDescriptorCatalog.MaxEntriesPerChunk - 1)
                / ProjectileDescriptorCatalog.MaxEntriesPerChunk;
            return ProjectileDescriptorCatalog.BuildCatalogChunk(Magic, ProtocolRevision, (ushort)hostFloorCounter,
                start / ProjectileDescriptorCatalog.MaxEntriesPerChunk, parts, descriptorCatalog.Count,
                descriptorCatalogFingerprint, descriptorCatalog, start, count);
        }
        private void HandleTemplateCatalogRequest(byte[] packet, Peer connection)
        {
            ushort floor;
            uint fingerprint;
            ProjectileDescriptorCatalog.CatalogError error;
            if (!ProjectileDescriptorCatalog.ValidateCatalogRequest(packet, ProtocolRevision, out floor,
                out fingerprint, out error)) return;
            catalogRequestsReceived++;
            if (descriptorCatalog.Count == 0) return;
            // R6 (plan 9.4 steps 1-2/9.4 step 5): the table is shipped under the
            // frame's shared work budget.  One chunk is always attempted (a single
            // indivisible step), the rest resumes from a per-peer cursor on the next
            // request - the client re-requests while its table is incomplete, and the
            // request itself is throttled - so no frame can be blown by sending a
            // whole catalog and no chunk is starved.
            //
            // R6-P10 (plan 9.4 step 4/8): this transfer is one stream per peer.  Its
            // head item is the next chunk of the cursor, the order inside the stream
            // is never crossed, and the age of the transfer (from its first
            // unanswered request) drives the escalation thresholds: past 50ms it
            // outranks younger streams, past 150ms it may also spend beyond bulk's
            // soft share while the frame headroom lasts.  A peer that stops asking
            // goes stale and stops outranking anyone (StreamStaleMs).
            int peerStream = connection.assignedSlot;
            double requestNow = (System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
            int cursor;
            catalogSendCursor.TryGetValue(connection.handle, out cursor);
            int start = cursor;
            int sentNow = 0;
            if (start < descriptorCatalog.Count)
                workGovernor.NoteStreamWaiting(FrameWorkGovernor.WorkClassBulk, peerStream, requestNow);
            workGovernor.Enter(FrameWorkGovernor.PhaseBusiness, (System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency));
            while (start < descriptorCatalog.Count)
            {
                // R6-P03: the catalog is bulk work like the goop baseline, so it
                // reserves against the same class instead of reading the frame
                // budget directly.  That keeps the control share aside for ACKs
                // and terminal answers, and the overdue rule still guarantees the
                // transfer a step per service window.  One chunk is always
                // attempted first, so a fresh request always makes progress.
                double chunkEstimate = workGovernor.WorkEstimateMs(FrameWorkGovernor.WorkClassBulk);
                if (sentNow > 0 && !workGovernor.TryReserveWorkFor(FrameWorkGovernor.WorkClassBulk,
                    peerStream, chunkEstimate, (System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency)))
                {
                    workGovernor.NoteStreamDeferred(FrameWorkGovernor.WorkClassBulk, peerStream,
                        (System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency));
                    catalogSendDeferred++;
                    break;
                }
                long chunkStarted = profileClock.ElapsedTicks;
                byte[] chunk = BuildCatalogChunk(start,
                    Math.Min(ProjectileDescriptorCatalog.MaxEntriesPerChunk, descriptorCatalog.Count - start));
                bool accepted = true;
                if (chunk != null)
                {
                    SendResult result = TrySendWorldPacketToPeer(chunk, connection.handle);
                    accepted = result == SendResult.Sent || result == SendResult.BufferConsumed;
                    if (accepted)
                    {
                        catalogChunksSent++;
                        sentNow++;
                    }
                }
                workGovernor.SettleWork(FrameWorkGovernor.WorkClassBulk, chunkEstimate,
                    ProfileSeconds(profileClock.ElapsedTicks - chunkStarted) * 1000.0);
                if (!accepted) break;
                start += ProjectileDescriptorCatalog.MaxEntriesPerChunk;
            }
            workGovernor.Exit((System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency));
            if (start >= descriptorCatalog.Count)
            {
                catalogSendCursor.Remove(connection.handle);
                // The transfer's stream is done: its age must not keep escalating.
                workGovernor.ClearStreamWaiting(FrameWorkGovernor.WorkClassBulk, peerStream);
                catalogStreamsCompleted++;
            }
            else catalogSendCursor[connection.handle] = start;
        }
        private void RequestTemplateCatalog(string reason)
        {
            if (worldCache.catalogRequestTimer > 0f) return;
            worldCache.catalogRequestTimer = 0.25f;
            byte[] request = ProjectileDescriptorCatalog.BuildCatalogRequest(Magic, ProtocolRevision,
                (ushort)myFloor, descriptorCatalogFingerprint);
            SendWorldPacket(request, manualPeer);
            worldCache.catalogRequestsSent++;
            worldCache.catalogRequestReason = reason;
        }
        private void TickCatalogRequests(float dt)
        {
            if (worldCache.catalogRequestTimer > 0f) worldCache.catalogRequestTimer -= dt;
        }
        private void HandleTemplateCatalogChunk(byte[] packet)
        {
            ushort floor;
            int part, parts, totalEntries;
            uint fingerprint;
            List<ProjectileDescriptorWire2> entries;
            ProjectileDescriptorCatalog.CatalogError error;
            if (!ProjectileDescriptorCatalog.ValidateCatalogChunk(packet, ProtocolRevision, out floor, out part,
                out parts, out totalEntries, out fingerprint, out entries, out error))
            {
                catalogRejects++;
                return;
            }
            if (floor != (ushort)myFloor || totalEntries > ProjectileDescriptorCatalog.MaxCatalogEntries)
            {
                catalogRejects++;
                return;
            }
            catalogChunksReceived++;
            switch (projectileCatalogAssembly.ReceiveChunk(floor, part, parts, totalEntries, fingerprint, entries, descriptorCatalog))
            {
                case ProjectileCatalogAssemblyCore.ChunkResult.MissingPart:
                    catalogRejects++;
                    break;
                case ProjectileCatalogAssemblyCore.ChunkResult.FingerprintMismatch:
                    catalogRejects++;
                    projectileCatalogAssembly.ReleaseAssembly();
                    RequestTemplateCatalog("fingerprint-mismatch");
                    break;
                case ProjectileCatalogAssemblyCore.ChunkResult.Installed:
                    worldCache.catalogInstalls++;
                    projectileCatalogAssembly.ReleaseAssembly();
                    break;
            }
        }
    }
}
