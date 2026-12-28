using System;
using System.Collections;
using System.Collections.Generic;
using System.Net;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte MsgPlayerShots = 0x77;
        private const byte MsgPlayerShotEnds = 0x78;
        private const int PlayerShotRecordSize = 52;
        private const byte PlayerShotTerminalReplay = 0x10;
        private const byte PlayerShotDerivedVisual = 0x40; // visual projectile, not an independent gun discharge
        private const int CloneShotSource820 = int.MinValue;
        private static readonly List<Renderer> playerShotBodyRenderers = new List<Renderer>(32);
        private readonly Dictionary<Projectile, PlayerShot> localPlayerShots = new Dictionary<Projectile, PlayerShot>(PlayerShotLocalCapacity);
        private const int TeammateShotCapacity = 1024;
        private readonly Dictionary<ulong, PlayerShot> teammateShots = new Dictionary<ulong, PlayerShot>(TeammateShotCapacity);
        // End retries can outlive an entire 1,024-visual turnover.
        private const int EndedShotsPerSlotCapacity = PlayerShotProductionCapacity;
        private sealed class SlotEndedShots
        {
            public readonly HashSet<uint> ids = new HashSet<uint>();
            public readonly Queue<uint> order = new Queue<uint>();

            // Silence retires a visual, not the source shot. Keep the last accepted
            // identity until a newer sample resumes it, independently of real ends.
            // Undrawn rows need the same checks but have not fired presentation callbacks yet.
            public int visible;
            public struct Timeout
            {
                public uint sequence, firstSequence;
                public bool undrawn;
                public ushort template;
                public byte module, variant, kind;
                public bool shell, derivedVisual;
                public float firstSeen;
            }
            public readonly Dictionary<uint, Timeout> silent = new Dictionary<uint, Timeout>();
            public readonly Queue<KeyValuePair<uint, uint>> timeouts = new Queue<KeyValuePair<uint, uint>>();

            public void Remember(uint id, Timeout sample)
            {
                if (timeouts.Count == TeammateShotCapacity)
                {
                    var old = timeouts.Dequeue();
                    Timeout prior;
                    if (silent.TryGetValue(old.Key, out prior) && prior.firstSequence == old.Value) silent.Remove(old.Key);
                }
                sample.firstSequence = sample.sequence;
                silent[id] = sample;
                timeouts.Enqueue(new KeyValuePair<uint, uint>(id, sample.sequence));
            }
        }
        private readonly SlotEndedShots[] endedTeammateShotsBySlot = CreateEndedTeammateShotsBySlot();
        private readonly HashSet<uint> scratchShotEndIds = new HashSet<uint>();
        private readonly Queue<GameObject> deferredShotDestroyQueue = new Queue<GameObject>();
        private const int DeferredShotDestroysPerFrame = 16;

        private static SlotEndedShots[] CreateEndedTeammateShotsBySlot()
        {
            SlotEndedShots[] tables = new SlotEndedShots[MaxPeers + 1];
            for (int i = 0; i < tables.Length; i++) tables[i] = new SlotEndedShots();
            return tables;
        }

        private bool IsTeammateShotEnded(int slot, uint id)
        {
            if (slot < 0 || slot >= endedTeammateShotsBySlot.Length || id == 0) return false;
            return endedTeammateShotsBySlot[slot].ids.Contains(id);
        }

        private void MarkTeammateShotEnded(int slot, uint id)
        {
            if (slot < 0 || slot >= endedTeammateShotsBySlot.Length || id == 0) return;
            SlotEndedShots table = endedTeammateShotsBySlot[slot];
            if (!table.ids.Add(id)) return;
            table.silent.Remove(id);
            table.order.Enqueue(id);
            while (table.order.Count > EndedShotsPerSlotCapacity)
            {
                uint evicted = table.order.Dequeue();
                table.ids.Remove(evicted);
            }
        }

        private void ClearEndedTeammateShotsForSlot(int slot)
        {
            if (slot < 0 || slot >= endedTeammateShotsBySlot.Length) return;
            endedTeammateShotsBySlot[slot].ids.Clear();
            endedTeammateShotsBySlot[slot].order.Clear();
            endedTeammateShotsBySlot[slot].silent.Clear();
            endedTeammateShotsBySlot[slot].timeouts.Clear();
            endedTeammateShotsBySlot[slot].visible = 0;
            if (playerShotRelayCounts[slot] != 0)
                for (var entry = playerShotProductionHead; entry != null; )
                {
                    var next = entry.orderNext;
                    if (entry.slot == slot && entry.local == null) RemovePlayerShotProduction(entry.Ticket);
                    entry = next;
                }
        }

        private void ClearAllEndedTeammateShots()
        {
            for (int i = 0; i < endedTeammateShotsBySlot.Length; i++)
                ClearEndedTeammateShotsForSlot(i);
        }

        private void EnqueueDeferredShotDestroy(GameObject go)
        {
            if (go == null) return;
            go.SetActive(false);
            deferredShotDestroyQueue.Enqueue(go);
        }

        private void DrainDeferredShotDestroys(int maxPerFrame)
        {
            int limit = maxPerFrame <= 0 ? int.MaxValue : maxPerFrame;
            int count = 0;
            while (count < limit && deferredShotDestroyQueue.Count > 0)
            {
                GameObject go = deferredShotDestroyQueue.Dequeue();
                if (go != null) UnityEngine.Object.Destroy(go);
                count++;
            }
        }
        private struct ShotTemplateKey : IEquatable<ShotTemplateKey>
        {
            public int GunId;
            public int CollectionId;
            public int SpriteId;
            private string name;
            private int nameLength;

            public void SetName(string value)
            {
                name = value;
                nameLength = name == null ? -1 : name.Length;
                // Match only PrefabPool's positive (Clone)### suffix, as in
                // ProjectileMatches. Compare the prefix without allocating a substring.
                int i = nameLength;
                bool positive = false;
                while (i > 0 && name[i - 1] >= '0' && name[i - 1] <= '9')
                    if (name[--i] != '0') positive = true;
                if (positive && nameLength - i >= 3 && i >= 7
                    && string.CompareOrdinal(name, i - 7, "(Clone)", 0, 7) == 0) nameLength = i;
            }

            public bool Equals(ShotTemplateKey other)
            {
                return GunId == other.GunId
                    && CollectionId == other.CollectionId
                    && SpriteId == other.SpriteId
                    && nameLength == other.nameLength
                    && (nameLength <= 0 || string.CompareOrdinal(name, 0, other.name, 0, nameLength) == 0);
            }

            public override bool Equals(object obj)
            {
                return obj is ShotTemplateKey && Equals((ShotTemplateKey)obj);
            }

            public override int GetHashCode()
            {
                unchecked
                {
                    int h = 17;
                    h = h * 31 + GunId;
                    h = h * 31 + CollectionId;
                    h = h * 31 + SpriteId;
                    for (int i = 0; i < nameLength; i++) h = h * 31 + name[i];
                    return h;
                }
            }
        }

        private const float UnresolvedShotNegativeCacheTtlSeconds = 8.0f;
        private const int MaxUnresolvedShotNegativeCacheEntries = 512;
        private const int MaxPlayerShotTemplatesEntries = 2048;
        private readonly Dictionary<uint, float> pendingPlayerShotEnds = new Dictionary<uint, float>(PlayerShotLocalCapacity);
        private readonly Dictionary<ShotTemplateKey, NetworkProjectile> playerShotTemplates =
            new Dictionary<ShotTemplateKey, NetworkProjectile>(256);
        private readonly Dictionary<ShotTemplateKey, float> unresolvedPlayerShotKeys =
            new Dictionary<ShotTemplateKey, float>(64);
        private readonly HashSet<string> unknownPlayerShots = new HashSet<string>();
        // Ground-drop cosmetics for teammates: the native casing is spawned by
        // the shooter's own gun, so no other process ever sees it.  Rather than
        // replicate debris, each process spawns its own casing when it first
        // sees a teammate shot - the effect is cosmetic, so the local roll is
        // what the user asked for and costs no extra network traffic.
        // #218: the native gun drives the casing count, the frame delay and the launch
        // point; the wire only carries the shot event (0x77 record template = gun id), so
        // the receiver rebuilds them from the same Gun resource.  Retired with this change:
        // the old "one shell per new shot id, at the shot position, no frame delay" path,
        // and the per-gun prefab cache it needed (PickupObjectDatabase.GetById is typed).
        private const float RemoteCasingVolleyWindow = 0.04f;     // same trigger pull only
        private const float RemoteCasingVolleyRadiusSqr = 1.44f;  // same trigger pull only
        // One trigger pull can carry several projectiles (a volley), and each
        // projectile arrives as its own shot id, so casings are grouped per
        // slot by a short time and distance window: a volley ejects one casing
        // batch, a follow-up shot at a later time still ejects its own.  The
        // window is grouping only, never the casing delay itself.
        private const int CasingHands = 2 * (MaxPeers + 1);
        private readonly float[] lastCasingTime = new float[CasingHands];
        private readonly Vector2[] lastCasingPosition = new Vector2[CasingHands];
        private readonly RemoteCasingTrigger[] casingTriggers = new RemoteCasingTrigger[CasingHands];
        // #246：每个 slot（owner）一份源时钟 offset 估计器；前 8 包取 min、之后常数。会话/owner 变更时重置。
        private readonly SourceOffsetEstimator[] playerShotSourceOffset = new SourceOffsetEstimator[MaxPeers + 1];
        private long remoteCasingsSpawned;
        // #218 bounded [casing] read-out (fire side): every scheduled volley says
        // slot/gun/n/frames/fps/mount/fallback/volley, and the counters separate the ways
        // an incoming shot event produces no fresh volley (grouped / no config / mount).
        private const int RemoteCasingLogLimit = 60;
        private const float RemoteCasingLogSeconds = 1f;
        private int remoteCasingLogs;
        private float remoteCasingLogAt;
        private long remoteCasingVolleys, remoteCasingNoConfig;
        private long remoteCasingMountFallbacks, remoteCasingRetiredSkips;
        private sealed class PlayerShotsState
        {
            // Per-tick reuse: the sync pass ran every 50ms and allocated both a
            // live list and a full dictionary snapshot.
            public readonly List<PlayerShot> scratchLiveShots = new List<PlayerShot>();
            public readonly List<KeyValuePair<Projectile, PlayerShot>> scratchShotSnapshot =
                new List<KeyValuePair<Projectile, PlayerShot>>();
            public readonly List<KeyValuePair<uint, float>> scratchShotEnds =
                new List<KeyValuePair<uint, float>>();
            public readonly List<KeyValuePair<ulong, PlayerShot>> scratchTeammateShotSnapshot =
                new List<KeyValuePair<ulong, PlayerShot>>();
            public readonly List<Collider> scratchTeammateShotColliders = new List<Collider>();
            public bool teammateShotScratchInUse;
            public float shotMakeLogWindowAt;
            public int shotMakeLogsInWindow;
            public float shotMakeSendLogAt, shotMakeRecvLogAt;
            public long shotMakeLogSuppressed;
            // 闩那一行的有界日志（1s 节流 + 每 id 只报一次 + 总量上限），与 `MineCartLog`/`TrapAuthorityLog`
            // 同一套写法：诊断行永远不能变成洪水。
            public readonly HashSet<uint> loggedEndedLatchIds = new HashSet<uint>();
            public readonly HashSet<string> unknownPlayerShotBodies = new HashSet<string>();
            public readonly HashSet<string> unknownPlayerShotVisuals = new HashSet<string>();
            public readonly List<PlayerShot> scratchShotReplays = new List<PlayerShot>();
            public long playerShotModelFramesRendered, playerShotModelCorrectionsApplied,
                playerShotModelExtrapFrames, playerShotModelHoldFrames, playerShotModelDemotionsObserved;
            // #619 诊断：这一条只回答「钩子有没有被调用、命中的是哪一类 owner」，
            // 有界（前 8 条）。首版没有它时无法区分「patch 没挂上」与「挂了但没命中飞船」。
            public long shipBulletHookCalls;
            public long shipBulletHookMatched;
        }

        private readonly PlayerShotsState playerShotsState = new PlayerShotsState();
        private readonly PlayerShotLifecycleCountersCore playerShotLifecycleCounters = new PlayerShotLifecycleCountersCore();
        private uint playerShotSequence;
        private long teammateShotsCreated;
        private long playerShotSnapshotsReceived;
        // R7.1 (plan 10.3) witness chain, per mechanism: what the shooter actually put on the
        // wire (frames and ends), what the receiver made of it (a real local object), and what
        // finally ended it.  Counted where the work happens, so the chain table is a join of
        // measurements rather than a restatement of the fixture's intent.
        private long playerShotFramesSent, playerShotEndsSent;
        private long teammateShotsEnded { get { return playerShotLifecycleCounters.EndedCount; } }
        // 用户要求"弹幕超距"之后的有界读数：有多少发玩家弹幕被解除了射程上限。
        private static long playerShotRangeUncapped;
        // Membership means the native value was false. Never claim an already
        // uncapped vanilla shot, even when both capture callbacks see it.
        private readonly HashSet<Projectile> playerShotRangeOverrides = new HashSet<Projectile>();

        private void UncapPlayerShotRange(Projectile projectile)
        {
            if (projectile.SkipDistanceElapsedCheck) return;
            playerShotRangeOverrides.Add(projectile);
            projectile.SkipDistanceElapsedCheck = true;
        }

        // Half the native 270-pixel view at 16 pixels/unit. Preserve close-range ends without
        // depending on either peer's current zoom, or capping ordinary room-crossing shots.
        private const float ShortPlayerShotRange = 270f / (2f * 16f);

        private bool ApplyPlayerShotRange(Projectile p)
        {
            ProjectileData data = p.baseData;
            bool finiteRange = data != null && data.range >= 0f && !float.IsInfinity(data.range);
            if (finiteRange && p is RobotechProjectile)
            {
                // Without a target, native steering can orbit its initial point. Let travel
                // distance end this borrow; release only the skip bit that we set, not replica range.
                if (playerShotRangeOverrides.Remove(p)) p.SkipDistanceElapsedCheck = false;
                return false;
            }
            SpawnProjModifier dieInAirSpawner = finiteRange ? p.GetComponent<SpawnProjModifier>() : null;
            if (dieInAirSpawner != null && dieInAirSpawner.spawnProjecitlesOnDieInAir)
            {
                // Projectiles like BSG (range=10, spawnProjectilesOnCollision=false,
                // spawnProjecitlesOnDieInAir=true) rely on range-expiry DieInAir() to spawn
                // their secondary full-screen blast; uncapping range skips DieInAir() on wall hit.
                if (p.SkipDistanceElapsedCheck && playerShotRangeOverrides.Contains(p)) RestoreProjectileRange(p);
                return false;
            }
            if (finiteRange
                && (data.range <= ShortPlayerShotRange || (data.UsesCustomAccelerationCurve
                    ? data.AccelerationCurve != null && data.AccelerationCurve.Evaluate(1f) == 0f
                    : data.damping > 0f))
                && !p.ManualControl && !p.IsBulletScript && p.OverrideMotionModule == null
                && p.PreMoveModifiers == null && p.ModifyVelocity == null
                && p.DestroyMode == Projectile.ProjectileDestroyMode.Destroy && p.GetComponent<BeamController>() == null)
            {
                // Owner is assigned before Gun applies stat multipliers and post-processing.
                // Reconsider only our own override, never a native or third-party skip.
                if (p.SkipDistanceElapsedCheck && playerShotRangeOverrides.Contains(p)) RestoreProjectileRange(p);
                return false;
            }
            if (p.SkipDistanceElapsedCheck) return false;
            UncapPlayerShotRange(p);
            return true;
        }

        // P3-2: why a local projectile did not enter 0x77.  `notReady` is the charge-shot
        // "sprite not built yet" population (the periodic rescan retries it), `unresolved` is
        // the template-resolution failure, `tiled` counts the tiled sprites that are now
        // captured instead of being excluded outright.
        private long playerShotNotReady, playerShotUnresolved, playerShotTiledCaptured;
        // The rest of the "teammates cannot see this shot" population.  Every one of these
        // used to be a bare `return`: the projectile was dropped with no counter, no log and
        // no retry, so a user report like "my teammates never see the BSG" had nothing to
        // point at.  Split per reason, they say *which* gate lost it.
        private long playerShotNoSprite, playerShotForeignOwner, playerShotBeamSkipped;
        private long playerShotNoPrefab, playerShotNoVisual;
        // 第 16 轮（runId 20260921-053137-276 的 `no-replica`/bee 分诊）：收端还有三处**能整条丢掉**、
        // 但此前一个计数器都没有的位置 —— 它们让 "帧根本没到" 与 "到了被闸掉" 在读数上无法区分：
        //   * `shotFrameRejected`：整包被每帧合理性校验打回（`HandlePlayerShots` 里那条复合 `if`）；
        //   * `shotEndedLatchDrops`：该 (slot,id) 已经收到过结束宣告 ⇒ 之后的帧一律忽略（`endedTeammateShots`）；
        //   * `shotCapacityDrops`：ghost 表满（1024）时新 id 被拒。
        // 只加观测，不改任何行为；三个数进 `[diag]` 的 `shots=` 段（`src/EtgMultiplayerMod.cs:5504` 起）。
        private long shotFrameRejected, shotEndedLatchDrops, shotCapacityDrops;
        // 第 26 轮：`[shots-end]` 定向读数的有界预算（每端最多 30 条），用于 `SHOT-LIFE-FAIL` 归因。
        private int shotEndArrivalLogs;
        // #1447：shotReplayCapDrops（:rcap）已退役——pendingPlayerShotReplays 在 EtgMultiplayerPlayerShotProduction.cs 已无 16 条上限分支。
        // 第 22 轮：`HandlePlayerShots` 里**剩下的三个静默闸**（此前一律裸 `continue`/`return`，于是
        // "帧到了但被闸掉"与"帧根本没到"在读数上分不开 —— 这正是 bee 那条 `no-replica` 的盲区）：
        //   `:hdr` 头部闸（slot/own-slot/sequence==0）——整包拒，**主机拒则连中继都不做**（全端一起看不见）；
        //   `:seq` 同一发上乱序/重复包被丢；`:desc` 同一 id 的描述变了（理论上不该发生）。
        private long shotHeaderRejected, shotStaleSequenceDrops, shotDescriptionDrops;
        // `[shots-make]`/`[shots-make-send]` 的有界对齐日志：**每 60s 窗口最多 60 条**且 1s 节流，
        // 超限只累计（`shotMakeLogSuppressed`）。用窗口而不是"全程 60 条"，是因为 stage 4 的 bee 在整轮
        // 靠后，全程 60 条 @1s 会在它开火前就把预算花光（那样这次仪器就白装了）。
        private const int ShotMakeLogLimit = 60;
        private const float ShotMakeLogWindow = 60f;
        private float shotDropLogAt;
        private long shotDropLogSuppressed;
        // A shot that only ever produced one snapshot - a charged projectile that detonates on its
        // first wall or enemy contact, for example - is invisible to every teammate if that single
        // datagram is lost: 0x77's only recovery is its periodic resend, and that needs the
        // projectile to still be alive (this run measured `frames=1` for a full-charge BSG release
        // against `frames=45` for a long-lived missile).  The last known frames are therefore
        // replayed for a short bounded window after the shot ends, in the same record format (same
        // id, next sequence).
        // 第 20 轮修正：**结束包必须等这个窗口走完**才允许出去（`ForgetLocalPlayerShot` 写的是首批
        // 宣告时间，`TickPlayerShots` 在 `now < value` 时一律不宣告）。此前的实现把那个时间当
        // "过期即发"，于是宣告比最后一个重放帧还早了约 0.15s，收端的结束闩把这批重放帧全数丢掉
        // （四端实测 `rply`=77/45/73/238 对 `latch`=280/304/283/147）⇒ 这个窗口等于白开。
        private const float PlayerShotReplayWindow = 0.2f;
        private readonly List<PlayerShot> pendingPlayerShotReplays = new List<PlayerShot>(PlayerShotLocalCapacity);
        private long playerShotReplayFramesSent;
        // #247 hybrid-player-linear 计数（发送端在 PlayerShotProduction 计数，收端在 Handle/Tick 计数）。
        private long playerShotModelCreated, playerShotModelWarmups, playerShotModelCorrectionsVisual,
            playerShotModelCorrectionsAngle, playerShotModelCorrectionsPosition, playerShotModelKeepalives,
            playerShotModelDemotions, playerShotModelBounceReanchors, playerShotModelFramesSent, playerShotModelBytesSent, playerShotModelIneligible;
        private long playerShotModelScanTicks, playerShotModelEncodeTicks;
        private float playerShotModelDiagAt;
        // #280：客机 trail zone 复现的有界读数：每次成功 spawn 记 1 行（与夹具 TRAILZONE-ZONE 行
        // 1:1 配对），硬上限 60 行；超限置 truncated（C5 随之 UNCOVERED，不得判过）。
        private const int TeammateTrailZoneLogLimit = 60;
        private int teammateTrailZoneLogs;
        private bool teammateTrailZoneLogTruncated;
        private long teammateTrailZonesSpawned, teammateTrailZonesSkipped, teammateTrailZonesFailed;

        private const int TeammateShotPoolCapacity = 512;
        private readonly Stack<PlayerShot> teammateShotPool = new Stack<PlayerShot>();
        private long teammateShotPoolHits, teammateShotPoolMisses;

        private sealed class PlayerShot
        {
            public PlayerShotOwnerLease ownerLease;
            public ulong productionLease;
            public NetworkProjectile frame;
            public ProjectileMotionHistory motion;
            public bool smoothHomingAngle;
            public float previousAngle, previousAngleTime;
            // #246：共享表现钟（源时间映射/≤120ms 有界外推/单帧回正限速）；0x77 无重定位位。
            public SourceSampleClock clock;
            public tk2dSprite visual;
            public bool shell, neutralVisual, derivedVisual;
            public bool fallbackFormat, fallbackEligible, suppressFallbackArt;
            public tk2dBaseSprite sampledTrailArt, boundTrailArt;
            public ReplaySpriteMesh mesh;
            public PlayerShotAfterImage afterImage;
            public float height;
            public Color32 color;
            // 第 26 轮：本端**第一次**见到这一发（首个 0x77 帧到达）的时刻，用于 `[shots-end]` 的存活读数。
            public float firstSeen;
            // Set when the shot leaves localPlayerShots: until then its frames are still replayed.
            public float replayUntil;
            // Kept with the visual across snapshots, so a missing resource is reported once.
            public bool countedMissing;
            // #247 hybrid-player-linear：收端模型弹状态。资格由创建记录 identity->prefab 判定（双端同源）；
            // 速度一致样本 >=2 后才启用长续算；速度明显变化则单向退模，回 120ms 路径。
            public bool modelEligible, modelLinear;
            public int modelSamples;
            public LinearShotModel model;
            public int modelBounceReanchors;
            public float modelLastReanchorTime;
            // Client visual property dirty-gating state.
            public bool visualPrimed, appliedFlipX, appliedFlipY, appliedVisible;
            public float appliedScaleX, appliedScaleY, appliedHeight, appliedPosY;
            public int appliedColorKey;
            // #280：客机对 0x77 幽灵复现原版 trail zone（仅表现、无伤害）。字段全部由原版 prefab 的
            // ProjectileSpawnedTrailModifier 解析；寿命仍由原版 ProjectileTrailDamageZone 协程自净。
            // 只存已 stub 的类型（GameObject/Vector3/float/bool/int），不存 game 组件类型。
            public bool trailResolved;
            public GameObject trailZonePrefab;
            public float trailSpawnPeriod;
            public Vector3 trailSpawnOffset;
            public float trailSpawnElapsed;
            public int trailZoneSpawns;
            public int trailFrame = -1;   // 同帧重入守卫，保证 C5「同 (slot,id,frame) ≤1」
        }

        private PlayerShot AcquireTeammateShot(PlayerShotOwnerLease lease, int clockCalibration)
        {
            PlayerShot shot;
            if (teammateShotPool.Count > 0)
            {
                shot = teammateShotPool.Pop();
                teammateShotPoolHits++;
            }
            else
            {
                shot = new PlayerShot { frame = new NetworkProjectile(), mesh = new ReplaySpriteMesh() };
                teammateShotPoolMisses++;
            }
            ResetTeammateShot(shot, lease, clockCalibration);
            return shot;
        }

        private static void ResetTeammateShot(PlayerShot shot, PlayerShotOwnerLease lease, int clockCalibration, bool localOnly = false)
        {
            shot.sampledTrailArt = shot.boundTrailArt = null;
            shot.productionLease = 0;
            shot.fallbackFormat = shot.fallbackEligible = shot.suppressFallbackArt = false;
            shot.ownerLease = lease;
            if (shot.frame == null) shot.frame = new NetworkProjectile();
            NetworkProjectile frame = shot.frame;
            frame.id = 0u;
            frame.sequence = 0u;
            frame.sourceMillis = 0u;
            frame.projectile = null;
            frame.owner = 0;
            frame.kind = 0;
            frame.module = 0;
            frame.variant = 0;
            frame.flags = 0;
            frame.template = 0;
            frame.spriteId = 0;
            frame.position = Vector3.zero;
            frame.velocity = Vector2.zero;
            frame.scale = Vector2.one;
            frame.damage = 0f;
            frame.angle = 0f;
            frame.lastPacket = 0f;
            frame.receivedAt = 0f;
            frame.createdAt = 0f;
            frame.damageTypes = CoreDamageTypes.None;
            frame.clockCalibration = clockCalibration;
            frame.silence = 0f;
            frame.silenceFrame = -1;
            shot.motion = default(ProjectileMotionHistory);
            shot.smoothHomingAngle = false;
            shot.clock.Reset();
            shot.visual = null;
            shot.shell = false;
            shot.neutralVisual = false;
            shot.derivedVisual = false;
            if (localOnly) shot.mesh = null;
            else if (shot.mesh == null) shot.mesh = new ReplaySpriteMesh();
            else shot.mesh.Reset();
            shot.afterImage = null;
            shot.height = 0f;
            shot.color = default(Color32);
            shot.firstSeen = 0f;
            shot.replayUntil = 0f;
            shot.countedMissing = false;
            shot.modelEligible = false;
            shot.modelLinear = false;
            shot.modelSamples = 0;
            shot.model = default(LinearShotModel);
            shot.modelBounceReanchors = 0;
            shot.modelLastReanchorTime = -10f;
            shot.visualPrimed = false;
            shot.appliedFlipX = false;
            shot.appliedFlipY = false;
            shot.appliedVisible = false;
            shot.appliedScaleX = 0f;
            shot.appliedScaleY = 0f;
            shot.appliedHeight = 0f;
            shot.appliedPosY = 0f;
            shot.appliedColorKey = 0;
            shot.trailResolved = false;
            shot.trailZonePrefab = null;
            shot.trailSpawnPeriod = 0f;
            shot.trailSpawnOffset = Vector3.zero;
            shot.trailSpawnElapsed = 0f;
            shot.trailZoneSpawns = 0;
            shot.trailFrame = -1;
        }

        private void ReleaseTeammateShotToPool(PlayerShot shot)
        {
            if (shot == null) return;
            ReleaseTeammateShotVisual(shot);
            ResetTeammateShot(shot, null, 0);
            if (teammateShotPool.Count < TeammateShotPoolCapacity)
                teammateShotPool.Push(shot);
        }

        private void InstallPlayerShotHooks(Harmony harmony)
        {
            foreach (string name in new string[] { "DoPostProcessProjectile", "CustomPostProcessProjectile" })
                harmony.Patch(AccessTools.Method(typeof(PlayerController), name),
                    postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("PlayerShotCreated")));
            HarmonyMethod ownerChanging = new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("PlayerShotOwnerChanging"));
            harmony.Patch(AccessTools.PropertySetter(typeof(Projectile), "Owner"), prefix: ownerChanging);
            harmony.Patch(AccessTools.Method(typeof(Projectile), "SetOwnerSafe",
                new Type[] { typeof(GameActor), typeof(string) }), prefix: ownerChanging);
            // #619 Pilot Past：飞船的舰载激光/导弹**不走**上面那两条 post-process 回调。
            // `PlayerSpaceshipController.FireBullet`（decompiled:104-111）直接
            // `base.bulletBank.CreateProjectileFromBank(...)` 然后把 `Owner` 指到自己，
            // 因此这一族弹丸从来没进过 0x77 玩家射击通道 —— 客机开火时主机屏幕上什么都没有
            // （用户 2026-11-08：「客机飞机无法攻击」；w64 客机 boss 血量 1892→76 证明伤害是生效的，
            //  缺的只是弹丸的呈现）。
            // 捕获点选 `Projectile.Owner` 的 **postfix**：`FireBullet` 只做这一件能被观察到的事，
            // 而 setter 的 postfix 手里正好有 `__instance` 与设进去的 `GameActor`。
            harmony.Patch(AccessTools.PropertySetter(typeof(Projectile), "Owner"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("PlayerShipBulletOwnerSet")));
            MethodInfo derivedSpawn = AccessTools.Method(typeof(SpawnProjModifier), "SpawnProjectile",
                new[] { typeof(Projectile), typeof(Vector3), typeof(float), typeof(SpeculativeRigidbody) });
            if (derivedSpawn != null)
                harmony.Patch(derivedSpawn, transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ObserveInitializedDerivedShot"));
            else LogBoth("SpawnProjModifier.SpawnProjectile missing: timely child capture disabled.");
            if (verboseLogs)
                LogBoth("ship projectile capture hooked=" + (AccessTools.PropertySetter(typeof(Projectile), "Owner") != null ? 1 : 0));
            LogBoth("Teammate projectile visuals use native sprite assets without projectile or damage components.");
        }

        // 只认「owner 是本端玩家、且该玩家是 `PlayerSpaceshipController`」的弹丸，其余第一行返回。
        // 走的是与枪械同一条 `CaptureLocalPlayerShot`，所以 0x77/0x78 的记账、射程解除、
        // 结束包全部共用，没有第二条通道。
        public static void PlayerShipBulletOwnerSet(Projectile __instance, GameActor __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || __0 == null) return;
            plugin.playerShotsState.shipBulletHookCalls++;
            if (!(__0 is PlayerSpaceshipController)) return;
            plugin.playerShotsState.shipBulletHookMatched++;
            if (plugin.verboseLogs && (plugin.playerShotsState.shipBulletHookCalls <= 8 || plugin.playerShotsState.shipBulletHookMatched <= 4))
                plugin.LogBoth("SHIP-SHOT hook calls=" + plugin.playerShotsState.shipBulletHookCalls
                    + " matched=" + plugin.playerShotsState.shipBulletHookMatched
                    + " owner=" + __0.GetType().Name + " name=" + __instance.name);
            plugin.CaptureLocalPlayerShot(__instance);
        }

        public static void PlayerShotOwnerChanging(Projectile __instance, GameActor __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return;
            try
            {
                PlayerShot shot;
                PlayerShotProductionEntry entry;
                if (!plugin.localPlayerShots.TryGetValue(__instance, out shot) || shot == null || shot.ownerLease == null
                    || !plugin.playerShotProduction.TryGetValue(PlayerShotKey(shot.ownerLease.slot, shot.frame.id), out entry)
                    || !ReferenceEquals(entry.local, shot) || entry.lease != shot.productionLease || entry.context == null) return;
                var ticket = entry.Ticket;
                entry.pins++;
                try
                {
                    if (__0 != entry.context.player && ticket.Matches(plugin))
                        plugin.RetireLocalPlayerShotWithoutReplay(ticket, Time.unscaledTime);
                }
                finally { plugin.productionPool.Unpin(ticket); }
            }
            catch (Exception error)
            {
                if (plugin.TakeShotDropLog()) plugin.WriteShotDropLog("owner-change", error.Message);
            }
        }

        // 用户 2026-09-23 现场要求：**四人联机里角色弹幕要能"超距"**（不能出屏幕就消失）。
        // 实测（有据）：同步链路本身**没有**相机/距离过滤（`CaptureLocalPlayerShot` 只按 owner/sprite 判），
        // 消失的是**弹幕自己**——原生 `decompiled/Projectile.cs:1418-1422`
        // `if (!SkipDistanceElapsedCheck && m_distanceElapsed > baseData.range) DieInAir();`，
        // 而 `baseData.range` 是武器射程（`decompiled/Gun.cs:4566` 按 `RangeMultiplier` 缩放），
        // ETG 玩家武器射程本来就只有屏幕尺度。弹幕一死，射出端立刻发结束包、收端复制体销毁
        // （`[shots-end] livedMs` 7114 条样本：中位数 421ms、p90 1027ms）⇒ 观感就是"刚出屏幕就没了"。
        // 普通长程弹保留超距；短程和减速弹由两端按相同规则保留原生距离检查。敌弹不变。
        public static void PlayerShotCreated(Projectile p)
        {
            if (IsShadowProjectile(p))
            {
                if (p.enabled && Instance != null && Instance.sessionStarted) Instance.ApplyPlayerShotRange(p);
                return;
            }
            if (IsShadowPlayer(p != null ? p.Owner as GameActor : null)) return;
            if (Instance != null && Instance.sessionStarted && p != null
                && p.Owner is PlayerController && Instance.ApplyPlayerShotRange(p))
            {
                playerShotRangeUncapped++;
                if (playerShotRangeUncapped == 1 && Instance.verboseLogs)
                    Instance.LogBoth("extended player projectile range (SkipDistanceElapsedCheck) for eligible shots");
            }
            if (Instance != null && Instance.sessionStarted && p != null) Instance.ConfirmDirectShadowShot(p);
            if (Instance != null) Instance.CaptureLocalPlayerShot(p);
        }

        private static ulong PlayerShotKey(int slot, uint id)
        {
            return ((ulong)(uint)slot << 32) | id;
        }

        private static tk2dBaseSprite PlayerShotSprite(Projectile projectile)
        {
            return projectile == null ? null : projectile.sprite != null ? projectile.sprite
                : projectile.GetComponentInChildren<tk2dBaseSprite>(true);
        }

        private static bool TryGunShotModule(Gun gun, int moduleIndex, out ProjectileModule module)
        {
            module = null;
            ProjectileVolleyData main = gun.RawSourceVolley;
            ProjectileVolleyData alternate = gun.alternateVolley;
            int mainCount = main != null ? main.projectiles.Count : 1;
            int alternateCount = alternate != null ? alternate.projectiles.Count : 0;
            if (moduleIndex < mainCount)
            {
                module = main != null ? main.projectiles[moduleIndex] : gun.singleModule;
                return true;
            }
            moduleIndex -= mainCount;
            if (moduleIndex < alternateCount)
            {
                module = alternate.projectiles[moduleIndex];
                return true;
            }
            moduleIndex -= alternateCount;
            for (int sourceIndex = 0; sourceIndex < mainCount + alternateCount; sourceIndex++)
            {
                ProjectileModule source = sourceIndex < mainCount
                    ? (main != null ? main.projectiles[sourceIndex] : gun.singleModule)
                    : alternate.projectiles[sourceIndex - mainCount];
                ProjectileVolleyData final = source != null ? source.finalVolley : null;
                if (final == null) continue;
                if (moduleIndex < final.projectiles.Count)
                {
                    module = final.projectiles[moduleIndex];
                    return true;
                }
                moduleIndex -= final.projectiles.Count;
            }
            return false;
        }

        private static Projectile GunShotProjectileAt(ProjectileModule module, int kind, int variant)
        {
            if (kind == 1)
            {
                int count = module.projectiles == null ? 0 : module.projectiles.Count;
                if (variant < count) return module.projectiles[variant];
                return variant == count ? module.finalProjectile : null;
            }
            if (kind == 2 && module.chargeProjectiles != null && variant < module.chargeProjectiles.Count)
            {
                var charge = module.chargeProjectiles[variant];
                return charge == null ? null : charge.Projectile;
            }
            return null;
        }

        private NetworkProjectile DescribeGunShot(Gun gun, Projectile projectile, int matchMode, bool requireSprite = true)
        {
            ushort wireId = gun != null ? ToWireGunId(gun.PickupObjectId) : NoRemoteGun;
            if (wireId == NoRemoteGun) return null;
            gun = PickupObjectDatabase.GetById(gun.PickupObjectId) as Gun;
            if (gun == null) return null;
            bool useSprites = requireSprite || matchMode != 0;
            tk2dBaseSprite liveSprite = useSprites ? PlayerShotSprite(projectile) : null;
            if (useSprites && liveSprite == null) return null;
            for (int moduleIndex = 0; moduleIndex < 256; moduleIndex++)
            {
                ProjectileModule module;
                if (!TryGunShotModule(gun, moduleIndex, out module)) break;
                if (module == null) continue;
                // A charged module *fires* one of its charge projectiles: Gun.cs:4458-4470 picks
                // `chargeProjectiles[GetChargeProjectile(chargeTime)].Projectile` and
                // ShootSingleProjectile spawns exactly that prefab.  So for a charged module the
                // charge list is the list that names the live object, and it is searched first -
                // a gun whose charge levels share a sprite collection with its uncharged shot
                // (BSG-style "the same ball, five growth stages") would otherwise be described
                // as the uncharged prefab and drawn at that prefab's size on every teammate.
                for (int pass = 0; pass < 2; pass++)
                {
                    int kind = module.shootStyle == ProjectileModule.ShootStyle.Charged
                        ? (pass == 0 ? 2 : 1) : (pass == 0 ? 1 : 2);
                    int count = kind == 1 ? (module.projectiles == null ? 0 : module.projectiles.Count) + (module.finalProjectile != null ? 1 : 0)
                        : module.chargeProjectiles != null ? module.chargeProjectiles.Count : 0;
                    for (int variant = 0; variant < count && variant < 256; variant++)
                    {
                        Projectile source = GunShotProjectileAt(module, kind, variant);
                        tk2dBaseSprite sourceSprite = useSprites ? PlayerShotSprite(source) : null;
                        if (source == null || (useSprites && sourceSprite == null)) continue;
                        if (matchMode == 0 ? !ProjectileMatches(source, projectile, true)
                            : !PlayerShotFrameMatches(sourceSprite, liveSprite, matchMode == 2)) continue;
                        NetworkProjectile description = new NetworkProjectile();
                        description.kind = (byte)kind; description.template = wireId;
                        description.module = (byte)moduleIndex; description.variant = (byte)variant;
                        // Round-trip the description through the receiver's own resolver before
                        // it is allowed onto the wire: a description that resolves to nothing is
                        // the worst case in this channel, because it arrives, counts as received
                        // and draws nothing on every teammate (silently, forever).
                        if (ResolvePlayerShotPrefab(description) == null) continue;
                        return description;
                    }
                }
            }
            return null;
        }

        // Frame identity has to be read through the sprite lookup, never through Projectile.sprite:
        // a prefab asset never runs Projectile.Awake (decompiled/Projectile.cs:646) and that is
        // where `sprite` is filled, so the collection/spriteId clause inside ProjectileMatches
        // could not fire for the very prefabs this method compares against - the name clause was
        // the only one that worked.  A collection-only match stays available to the caller that
        // asks for it (the database-wide scan), where the frame is free anyway because the
        // receiver re-applies the live frame id over whatever prefab it resolved.
        private static bool PlayerShotFrameMatches(tk2dBaseSprite source, tk2dBaseSprite live, bool allowCollectionMatch)
        {
            if (source == null || live == null || source.Collection != live.Collection) return false;
            return source.spriteId == live.spriteId || allowCollectionMatch;
        }

        // What the receiver will make of a 0x77 description.  It mirrors the kind 1/2 arm of
        // ResolveProjectilePrefab (the enemy resolver) without the enemy-only branches and its
        // owner-keyed cache, so sender and receiver agree by construction.
        private Projectile ResolvePlayerShotPrefab(NetworkProjectile description)
        {
            if (description == null) return null;
            Gun source = ResolveWireGun(description.template);
            if (source == null) return null;
            ProjectileModule module;
            if (!TryGunShotModule(source, description.module, out module) || module == null) return null;
            return GunShotProjectileAt(module, description.kind, description.variant);
        }

        private NetworkProjectile DescribePlayerShot(Projectile projectile)
        {
            if (projectile == null) return null;
            // Batch 2 (#12): first-frame uninitialized sprite guard — never write negative cache
            // when the sprite or its collection is not ready yet.
            tk2dBaseSprite projSprite = PlayerShotSprite(projectile);
            if (projSprite == null || projSprite.Collection == null) return null;

            // A visual template hint is useful even for an item-spawned shot. It is
            // not proof that the remote shadow gun will fire this projectile.
            int sourceId = PlayerShotSourceId(projectile);
            Gun gun = sourceId >= 0 ? PickupObjectDatabase.GetById(sourceId) as Gun : null;
            if (gun == null)
            {
                BeamController beam = projectile.GetComponent<BeamController>();
                gun = beam != null && beam.Gun != null ? beam.Gun : projectile.PossibleSourceGun;
            }
            if (gun == null && GameManager.HasInstance && GameManager.Instance.PrimaryPlayer != null)
                gun = GameManager.Instance.PrimaryPlayer.CurrentGun;

            ShotTemplateKey key = default(ShotTemplateKey);
            key.GunId = gun != null ? gun.PickupObjectId : -1;
            key.CollectionId = projSprite.Collection.GetInstanceID();
            key.SpriteId = projSprite.spriteId;
            key.SetName(projectile.name);

            NetworkProjectile description;
            if (playerShotTemplates.TryGetValue(key, out description)) return description;

            float now = Time.unscaledTime;
            float failedAt;
            if (unresolvedPlayerShotKeys.TryGetValue(key, out failedAt))
            {
                if (now - failedAt < UnresolvedShotNegativeCacheTtlSeconds) return null;
                unresolvedPlayerShotKeys.Remove(key);
            }

            for (int matchMode = 0; matchMode < 3 && description == null; matchMode++)
            {
                description = DescribeGunShot(gun, projectile, matchMode);
                if (description == null)
                    foreach (PickupObject pickup in PickupObjectDatabase.Instance.Objects)
                    {
                        if (pickup == gun) continue;
                        description = DescribeGunShot(pickup as Gun, projectile, matchMode);
                        if (description != null) break;
                    }
            }
            if (description != null)
            {
                if (playerShotTemplates.Count >= MaxPlayerShotTemplatesEntries)
                    playerShotTemplates.Clear();
                playerShotTemplates[key] = description;
            }
            else
            {
                if (unresolvedPlayerShotKeys.Count >= MaxUnresolvedShotNegativeCacheEntries)
                    unresolvedPlayerShotKeys.Clear();
                unresolvedPlayerShotKeys[key] = now;
                if (verboseLogs && unknownPlayerShots.Count < 30)
                {
                    string logKey = (gun != null ? gun.PickupObjectId.ToString() : "-") + ":" + projectile.name + ":" + projSprite.Collection.name;
                    if (unknownPlayerShots.Add(logKey))
                        LogBoth("Teammate projectile asset unresolved: " + logKey);
                }
            }
            return description;
        }

        private void CaptureLocalPlayerShot(Projectile projectile)
        {
            PlayerShotProductionContext context;
            if (!BeginPlayerShotCapture(projectile, out context)) return;
            try { CapturePlayerShotNative(projectile, context); }
            catch (Exception error)
            {
                if (TakeShotDropLog()) WriteShotDropLog("production-capture", error.Message);
            }
            finally { shotCapture.Exit(); }
        }

        private void CapturePlayerShotNative(Projectile projectile, PlayerShotProductionContext context)
        {
            if (!sessionStarted || !LocalVitalsReady() || projectile == null
                || !PrepareLocalPlayerShotOwner()
                || !ReferenceEquals(context, playerShotProductionContext) || !PlayerShotProductionContextCurrent(context)
                || localPlayerShots.ContainsKey(projectile)) return;
            var owner = localPlayerShotOwner;
            // Not this machine's shot (a companion's, an orbital's, another player's): the
            // original guard folded this in with the rest and left no trace.
            if (projectile.Owner != GameManager.Instance.PrimaryPlayer) { playerShotForeignOwner++; return; }
            // Split/secondary shots may bypass the player's post-process callback.
            ApplyPlayerShotRange(projectile);
            if (ShadowDrawsPlayerShot(GameManager.Instance.PrimaryPlayer, projectile))
            {
                ProjectileAudioBirth(projectile,0);
                TrackCoopPastDuelShadowProjectile(projectile);
                return;
            }
            // Beams are carried by the mesh channel (0x79/0x7A) on purpose, so they are skipped
            // here to avoid drawing the same thing twice - counted so "why is my shot missing
            // from 0x77" is answerable.
            if (projectile.GetComponent<BeamController>() != null) { ProjectileAudioBirth(projectile,0); playerShotBeamSkipped++; return; }
            tk2dBaseSprite sprite = PlayerShotSprite(projectile);
            // Preserve the actual template when a charge sprite is still being initialized.
            if (sprite != null && sprite.Collection == null) { playerShotNotReady++; return; }
            NetworkProjectile description = sprite == null ? null : DescribePlayerShot(projectile);
            if (sprite == null) NoteUnknownPlayerShotBody(projectile);
            else if (description == null) playerShotUnresolved++;
            if (!PlayerShotCaptureCurrent(projectile, context, owner) || localPlayerShots.ContainsKey(projectile)) return;
            // P3-2: tiled sprites (a large share of charge/continuous non-beam projectiles)
            // used to be excluded outright, so a whole class of charged shots was invisible to
            // teammates.  The receiver draws the source sprite's frame through its own
            // tk2dSprite (not a tiled stretch), so the same collection is a valid source.
            if (sprite is tk2dTiledSprite) playerShotTiledCaptured++;
            uint reservedAudioWire=ProjectileAudioReservedWire(projectile);
            if (reservedAudioWire==0 && !shotCapture.CheckNextId(playerShotLifecycleCounters.CurrentId)) return;
            var entry = productionPool.Reserve(PlayerShotKey(context.slot, reservedAudioWire!=0 ? reservedAudioWire : playerShotLifecycleCounters.CurrentId + 1u), true);
            if (entry == null) { shotCapture.RecordCapacityDrop(); return; }
            var ticket = entry.Ticket;
            bool keep = false;
            try
            {
                PlayerShot shot = entry.local;
                shot.ownerLease = owner;
                shot.frame.id = reservedAudioWire!=0 ? reservedAudioWire : playerShotLifecycleCounters.AllocateShotId();
                shot.frame.projectile = projectile;
                int source;
                shot.derivedVisual = firedShotSources.TryGetValue(projectile, out source) && source == CloneShotSource820;
                if (description == null)
                {
                    shot.shell = true;
                    shot.frame.kind = CompatShotShell.Kind;
                    shot.frame.template = NoRemoteGun;
                }
                else
                {
                    int fired = PlayerShotSourceId(projectile);
                    shot.shell = fired >= 0 && pickupWireMap != null && pickupWireMap.ShadowGun(fired) == null;
                    shot.frame.kind = description.kind; shot.frame.template = description.template;
                    shot.frame.module = description.module; shot.frame.variant = description.variant;
                }
                ReadLocalPlayerShot(shot);
                if (!PlayerShotLocalFrameValid(shot)) { shotCapture.RecordInvalidFrame(); return; }
                if (!PlayerShotCaptureCurrent(projectile, context, owner)
                    || !RegisterPlayerShotProduction(entry, context)) return;
                WatchProjectile(projectile);
                if (!ticket.Matches(this) || !PlayerShotProductionEntryCurrent(entry) || entry.ended) return;
                if (!PlayerShotCaptureCurrent(projectile, context, owner))
                {
                    RetireLocalPlayerShotWithoutReplay(ticket, Time.unscaledTime);
                    return;
                }
                ShotMakeLog(true, shot.frame);
                if (!ticket.Matches(this) || !PlayerShotProductionEntryCurrent(entry)) return;
                keep = true;
                ProjectileAudioBirth(projectile, shot.frame.id);
                playerShotLifecycleCounters.WakeSnapshots();
            }
            finally
            {
                try
                {
                    if (!keep && ticket.Matches(this) && (!entry.ended || !PlayerShotProductionEntryCurrent(entry)))
                        RemovePlayerShotProduction(ticket);
                    productionPool.AbortReserved(ticket);
                }
                finally { productionPool.Unpin(ticket); }
            }
        }

        private bool PlayerShotCaptureCurrent(Projectile projectile, PlayerShotProductionContext context, PlayerShotOwnerLease owner)
        {
            return owner != null && projectile != null && projectile.gameObject.activeInHierarchy && projectile.Owner == context.player
                && !PlayerShotTrackedByWorld(projectile) && ReferenceEquals(owner, localPlayerShotOwner)
                && ReferenceEquals(owner.lifetime, playerShotLifetime) && PlayerShotProductionContextCurrent(context)
                && ReferenceEquals(context, playerShotProductionContext);
        }

        // One line per (gun, projectile) that this channel cannot carry, so a run answers
        // "which weapon was it" with a weapon id instead of with a zero.
        private void NoteUnknownPlayerShotBody(Projectile projectile)
        {
            playerShotNoSprite++;
            if (!verboseLogs || playerShotsState.unknownPlayerShotBodies.Count >= 30) return;
            Gun gun = projectile.PossibleSourceGun;
            string key = (gun != null ? gun.PickupObjectId.ToString() : "-") + ":" + projectile.name;
            if (!playerShotsState.unknownPlayerShotBodies.Add(key)) return;
            List<string> parts = new List<string>();
            foreach (Component component in projectile.GetComponents<Component>())
                if (component != null) parts.Add(component.GetType().Name);
            LogBoth("Teammate projectile body is not a tk2d sprite: " + key + " comps="
                + string.Join(",", parts.ToArray()) + " children="
                + projectile.GetComponentsInChildren<Component>(true).Length);
        }

        // The receiving half of the same class: a description whose prefab cannot be resolved or
        // whose prefab has no tk2d sprite draws nothing while the frames keep arriving, which
        // looks exactly like "the packet was lost" from the outside.
        private void NotePlayerShotVisualMissing(NetworkProjectile frame, string reason)
        {
            if (reason == "prefab") playerShotNoPrefab++; else playerShotNoVisual++;
            if (!verboseLogs || playerShotsState.unknownPlayerShotVisuals.Count >= 30) return;
            string key = frame.template + ":" + frame.kind + ":" + frame.module + ":" + frame.variant + ":" + reason;
            if (!playerShotsState.unknownPlayerShotVisuals.Add(key)) return;
            LogBoth("Teammate projectile visual unresolved (" + reason + "): " + key);
        }

        private static void ReadLocalPlayerShot(PlayerShot shot)
        {
            Projectile projectile = shot.frame.projectile;
            tk2dBaseSprite sprite = PlayerShotSprite(projectile);
            // A detached bound child is not a body pose, even when Projectile.sprite still caches it.
            if (SameBoundTrailArt(shot, sprite)) sprite = null;
            // Finish native reads first. Forget may latch a terminal pose during any of them.
            Vector2 velocity = projectile.specRigidbody != null ? projectile.specRigidbody.Velocity : Vector2.zero;
            velocity *= BraveTime.DeltaTime > 0f ? Time.timeScale : 0f;
            Vector3 position;
            Vector2 scale;
            float angle, height;
            ushort spriteId;
            byte flags;
            Color32 color;
            if (sprite == null)
            {
                Transform root = projectile.transform;
                position = root.position;
                angle = root.eulerAngles.z;
                scale = root.lossyScale;
                flags = 0;
                spriteId = 0;
                height = 0f;
                color = projectile.HasDefaultTint ? projectile.DefaultTintColor : Color.white;
            }
            else
            {
                position = sprite.transform.position;
                spriteId = (ushort)Mathf.Clamp(sprite.spriteId, 0, ushort.MaxValue);
                angle = sprite.transform.eulerAngles.z;
                Vector3 worldScale = sprite.transform.lossyScale;
                scale = new Vector2(sprite.scale.x * worldScale.x, sprite.scale.y * worldScale.y);
                flags = (byte)((sprite.FlipX ? 2 : 0)
                    | (sprite.FlipY ? 4 : 0) | (sprite.IsPerpendicular ? 8 : 0));
                height = sprite.HeightOffGround;
                color = sprite.color;
            }
            // A known template replays its primary art, not an independent trail or particle effect.
            Renderer primary = sprite != null ? sprite.renderer : null;
            bool hasSprite = primary != null && sprite.Collection != null;
            if (hasSprite && primary.enabled && primary.gameObject.activeInHierarchy
                && (shot.frame.template != NoRemoteGun || PlayerShotRendererHasGeometry(primary)))
                flags |= 1;
            else if (!hasSprite || shot.frame.template == NoRemoteGun)
            {
                try
                {
                    projectile.GetComponentsInChildren<Renderer>(false, playerShotBodyRenderers);
                    foreach (Renderer body in playerShotBodyRenderers)
                    {
                        if (body == null || !body.enabled || !body.gameObject.activeInHierarchy) continue;
                        if (shot.boundTrailArt != null && ReferenceEquals(body, shot.boundTrailArt.renderer)) continue;
                        if (!PlayerShotRendererHasGeometry(body)) continue;
                        flags |= 1;
                        break;
                    }
                }
                finally { playerShotBodyRenderers.Clear(); }
            }
            NetworkProjectile frame = shot.frame;
            if ((frame.flags & PlayerShotTerminalReplay) != 0) return;
            // Only the exact sampled native art removed from the legacy visibility test
            // is a fallback. Never promote a hidden, inactive or unrelated particle/root.
            tk2dBaseSprite bound = shot.boundTrailArt;
            shot.fallbackEligible = shot.fallbackFormat && (flags & 1) == 0 && bound != null
                && SameBoundTrailArt(shot, shot.sampledTrailArt) && sprite == null && bound.Collection != null
                && bound.renderer != null && bound.renderer.enabled && bound.renderer.gameObject.activeInHierarchy;
            frame.velocity = velocity;
            frame.position = position;
            frame.angle = angle;
            // Sprite-less shells use the root appearance. A bound sprite shot whose child
            // detached uses the root pose but keeps the last sampled art, never sprite 0.
            if (sprite == null && frame.kind != CompatShotShell.Kind)
            {
                if (SameBoundTrailArt(shot, shot.sampledTrailArt))
                    frame.flags = (byte)((frame.flags & ~1) | (flags & 1));
                return;
            }
            shot.sampledTrailArt = sprite;
            frame.spriteId = spriteId;
            frame.scale = scale;
            frame.flags = flags;
            shot.height = height;
            shot.color = color;
        }

        private static bool SameBoundTrailArt(PlayerShot shot, tk2dBaseSprite sampled)
        {
            return !ReferenceEquals(shot.boundTrailArt,null) && ReferenceEquals(sampled,shot.boundTrailArt);
        }

        private static void BindRegisteredTrailArt(PlayerShot shot, tk2dBaseSprite sprite, uint id, ulong lease)
        {
            if (id == 0 || shot.frame.id != id || shot.productionLease != lease || shot.shell
                || !ReferenceEquals(shot.sampledTrailArt, sprite) || (shot.frame.flags & PlayerShotTerminalReplay) != 0) return;
            shot.boundTrailArt = sprite;
            ReadLocalPlayerShot(shot);
        }

        private static bool PlayerShotHasIndexedMesh(Mesh mesh)
        {
            if (mesh == null || mesh.vertexCount == 0) return false;
            int count = mesh.subMeshCount;
            for (int i = 0; i < count; i++)
                if (mesh.GetIndexCount(i) > 0) return true;
            return false;
        }

        private static bool PlayerShotRendererHasGeometry(Renderer body)
        {
            if (body is MeshRenderer)
            {
                // A tk2d collection/id describes possible art, not this renderer's current mesh.
                MeshFilter filter = body.GetComponent<MeshFilter>();
                return PlayerShotHasIndexedMesh(filter != null ? filter.sharedMesh : null);
            }
            if (body is SkinnedMeshRenderer) return PlayerShotHasIndexedMesh(((SkinnedMeshRenderer)body).sharedMesh);
            if (body is LineRenderer) return ((LineRenderer)body).positionCount >= 2;
            if (body is TrailRenderer) return ((TrailRenderer)body).positionCount >= 2;
            ParticleSystemRenderer psr = body as ParticleSystemRenderer;
            if (psr != null)
            {
                ParticleSystem particles = psr.GetComponent<ParticleSystem>();
                return particles != null && particles.particleCount > 0
                    && (psr.renderMode != ParticleSystemRenderMode.None || particles.trails.enabled);
            }
            // Unknown renderer types have no cheap common geometry query.
            return true;
        }

        // #246：sourceMillis 是这一批记录的源采样时刻（同一采样 tick 的条目才可同批；见 Production 分组）。
        private byte[] BuildPlayerShotPacket(List<PlayerShot> shots, int start, int count, uint sourceMillis,
            bool acceptsShell = true, byte[] packet = null)
        {
            if (shots == null || start < 0 || count <= 0 || start > shots.Count - count) return null;
            packet = BuildPlayerShotHeader(MsgPlayerShots, count, PlayerShotRecordSize, sourceMillis, packet);
            if (packet == null) return null;
            bool legacy = AllocA1Pilot.Legacy(AllocA1Pilot.PlayerShotWireBit);
            for (int i = 0; i < count; i++)
            {
                PlayerShot shot = shots[start + i];
                if (shot == null || !ReferenceEquals(shot.ownerLease, localPlayerShotOwner)) return null;
                NetworkProjectile frame = shot.frame;
                int o = PlayerShotHeaderSize + i * PlayerShotRecordSize;
                // #300 P0-W1：52B 记录字段偏移不变（id+0/template+4/module+6/variant+7/kind+8/
                // flags+9/spriteId+10/9×float +12..+47/color +48..+51）。默认用 ProjectileWire
                // 手写小端直写（.NET 4.0 无 BinaryPrimitives/Span），bit16 下逐字保留旧路径。
                if (legacy)
                {
                    Array.Copy(BitConverter.GetBytes(frame.id), 0, packet, o, 4);
                    Array.Copy(BitConverter.GetBytes(frame.template), 0, packet, o + 4, 2);
                    packet[o + 6] = frame.module; packet[o + 7] = frame.variant;
                    packet[o + 8] = frame.kind; packet[o + 9] = frame.flags;
                    Array.Copy(BitConverter.GetBytes(frame.spriteId), 0, packet, o + 10, 2);
                    float[] values = new float[] { frame.position.x, frame.position.y, frame.position.z,
                        frame.velocity.x, frame.velocity.y, frame.angle, frame.scale.x, frame.scale.y, shot.height };
                    for (int n = 0; n < values.Length; n++) Array.Copy(BitConverter.GetBytes(values[n]), 0, packet, o + 12 + n * 4, 4);
                }
                else
                {
                    ProjectileWire.WriteUInt32(packet, o, frame.id);
                    ProjectileWire.WriteUInt16(packet, o + 4, frame.template);
                    packet[o + 6] = frame.module; packet[o + 7] = frame.variant;
                    packet[o + 8] = frame.kind; packet[o + 9] = frame.flags;
                    ProjectileWire.WriteUInt16(packet, o + 10, frame.spriteId);
                    ProjectileWire.WriteSingle(packet, o + 12, frame.position.x);
                    ProjectileWire.WriteSingle(packet, o + 16, frame.position.y);
                    ProjectileWire.WriteSingle(packet, o + 20, frame.position.z);
                    ProjectileWire.WriteSingle(packet, o + 24, frame.velocity.x);
                    ProjectileWire.WriteSingle(packet, o + 28, frame.velocity.y);
                    ProjectileWire.WriteSingle(packet, o + 32, frame.angle);
                    ProjectileWire.WriteSingle(packet, o + 36, frame.scale.x);
                    ProjectileWire.WriteSingle(packet, o + 40, frame.scale.y);
                    ProjectileWire.WriteSingle(packet, o + 44, shot.height);
                }
                if (shot.derivedVisual) packet[o + 9] |= PlayerShotDerivedVisual;
                if (acceptsShell && shot.shell)
                {
                    packet[o + 8] = CompatShotShell.Kind;
                    if (frame.kind == 2) packet[o + 9] |= CompatShotShell.ChargedArt;
                }
                packet[o + 48] = shot.color.r; packet[o + 49] = shot.color.g;
                packet[o + 50] = shot.color.b; packet[o + 51] = shot.color.a;
            }
            return packet;
        }

        // 收端丢弃点的有界日志：每 1s 最多一行（其余只累计到 `shotDropLogSuppressed`），
        // 与 `MineCartLog`/`TrapAuthorityLog` 同一取舍 —— 诊断行不能变成洪水。
        private bool TakeShotDropLog()
        {
            if (!verboseLogs) return false;
            if (Time.unscaledTime - shotDropLogAt < 1f)
            {
                shotDropLogSuppressed++;
                return false;
            }
            shotDropLogAt = Time.unscaledTime;
            return true;
        }

        private void ShotDropLog(string channel, string message)
        {
            if (TakeShotDropLog()) WriteShotDropLog(channel, message);
        }

        private void WriteShotDropLog(string channel, string message)
        {
            LogBoth("[shots-drop] " + channel + ": " + message
                + (shotDropLogSuppressed > 0 ? " (+" + shotDropLogSuppressed + " suppressed)" : ""));
            shotDropLogSuppressed = 0;
        }

        // 第 22 轮：id 对齐日志的有界写法（窗口 + 节流 + 抑制计数），与 `ShotDropLog` 同一取舍。
        // 节流按**通道各一条/秒**：stage 里各端会同时打自己的 `send`（本端那一类）和 `recv`（别人的类），
        // 共用一个 1s 闸会把我们要对齐的那条（如 bee 的 `recv`）让给自己那一发 —— 那样仪器就白装了。
        // 预算仍是**每端每 60s 窗口 60 条**（含抑制计数 `shotMakeLogSuppressed`）。
        private void ShotMakeLog(bool sending, NetworkProjectile frame)
        {
            if (!verboseLogs && !PlayerShotModel.Diag && !PlayerShotModel.Trace) return;
            if (Time.unscaledTime - playerShotsState.shotMakeLogWindowAt > ShotMakeLogWindow)
            {
                playerShotsState.shotMakeLogWindowAt = Time.unscaledTime;
                playerShotsState.shotMakeLogsInWindow = 0;
            }
            if (playerShotsState.shotMakeLogsInWindow >= ShotMakeLogLimit
                || Time.unscaledTime - (sending ? playerShotsState.shotMakeSendLogAt : playerShotsState.shotMakeRecvLogAt) < 1f)
            {
                playerShotsState.shotMakeLogSuppressed++;
                return;
            }
            if (sending) playerShotsState.shotMakeSendLogAt = Time.unscaledTime; else playerShotsState.shotMakeRecvLogAt = Time.unscaledTime;
            playerShotsState.shotMakeLogsInWindow++;
            LogBoth((sending ? "[shots-make] send: " : "[shots-make] recv: slot=" + frame.owner + " ")
                + "id=" + frame.id + " tmpl=" + frame.template + " kind=" + frame.kind
                + " mv=" + frame.module + ":" + frame.variant + " flags=" + frame.flags
                + " pos=" + frame.position.x.ToString("F1") + "," + frame.position.y.ToString("F1")
                + (playerShotsState.shotMakeLogSuppressed > 0 ? " (+" + playerShotsState.shotMakeLogSuppressed + " suppressed)" : ""));
            playerShotsState.shotMakeLogSuppressed = 0;
        }

        private bool ValidatePlayerShotFrames(byte[] packet, int slot)
        {
            uint unusedMask;
            return ValidatePlayerShotFrames(packet, slot, out unusedMask);
        }

        private bool ValidatePlayerShotFrames(byte[] packet, int slot, out uint unknownTemplateMask, bool marker77 = false)
        {
            unknownTemplateMask = 0u;
            // IsComplete bounds this packet to 20 records before either receive path.
            // Validate the whole packet before touching any live shot.
            for (int i = 0; i < packet[6]; i++)
            {
                int o = PlayerShotHeaderSize + i * PlayerShotRecordSize;
                for (int n = 0; n < 9; n++)
                    if (!IsFinite(BitConverter.ToSingle(packet, o + 12 + n * 4))) return false;
                uint id = BitConverter.ToUInt32(packet, o);
                bool duplicate = false;
                for (int prior = 0; prior < i; prior++)
                    if (BitConverter.ToUInt32(packet, PlayerShotHeaderSize + prior * PlayerShotRecordSize) == id)
                    { duplicate = true; break; }
                byte kind = packet[o + 8], flags = packet[o + 9];
                Vector3 position = new Vector3(BitConverter.ToSingle(packet, o + 12),
                    BitConverter.ToSingle(packet, o + 16), BitConverter.ToSingle(packet, o + 20));
                Vector2 velocity = new Vector2(BitConverter.ToSingle(packet, o + 24), BitConverter.ToSingle(packet, o + 28));
                Vector2 scale = new Vector2(BitConverter.ToSingle(packet, o + 36), BitConverter.ToSingle(packet, o + 40));
                float height = BitConverter.ToSingle(packet, o + 44);
                ushort template = BitConverter.ToUInt16(packet, o + 4);
                bool neutral = kind == CompatShotShell.Kind && template == NoRemoteGun;
                int allowedFlags = 15 | PlayerShotTerminalReplay | PlayerShotDerivedVisual;
                if (marker77 && (flags & 1) != 0) allowedFlags |= CompatShotShell.FallbackOnly;
                if (kind == CompatShotShell.Kind && !neutral) allowedFlags |= CompatShotShell.ChargedArt;
                if (id == 0 || duplicate || kind < 1 || kind > CompatShotShell.Kind || (flags & ~allowedFlags) != 0
                    || (neutral && (packet[o + 6] != 0 || packet[o + 7] != 0))
                    || position.sqrMagnitude > 1e10f || velocity.sqrMagnitude > 1e10f
                    || Mathf.Abs(scale.x) > 100f || Mathf.Abs(scale.y) > 100f || Mathf.Abs(height) > 1000f)
                {
                    shotFrameRejected++;
                    if (TakeShotDropLog())
                        WriteShotDropLog("frame-rejected", "0x77 frame rejected by the sanity check (slot=" + slot
                            + " kind=" + kind + " flags=" + flags + " scale=" + scale.x + ","
                            + scale.y + " height=" + height + "): the whole packet is dropped, "
                            + "rejected=" + shotFrameRejected);
                    return false;
                }
                if (!neutral && FromWireGunId(template) == NoRemoteGun && i < 32)
                    unknownTemplateMask |= (1u << i);
            }
            return true;
        }

        // #246：sourceMillis 来自包头 [20..23]（发送端源采样时刻）；mappedTime 是映射到本地真实时间轴
        // 后的 history key，receivedAt 仍只用于 TTL/新鲜度，两者不混。
        private static void ReadPlayerShotFrame(byte[] packet, int o, PlayerShot shot, uint sequence, int slot,
            float receivedAt, uint sourceMillis, float mappedTime)
        {
            NetworkProjectile frame = shot.frame;
            frame.id = BitConverter.ToUInt32(packet, o); frame.template = BitConverter.ToUInt16(packet, o + 4);
            frame.module = packet[o + 6]; frame.variant = packet[o + 7];
            shot.shell = packet[o + 8] == CompatShotShell.Kind;
            shot.derivedVisual = (packet[o + 9] & PlayerShotDerivedVisual) != 0;
            frame.kind = CompatShotShell.ArtKind(packet[o + 8], frame.template, packet[o + 9]);
            frame.flags = (byte)(packet[o + 9] & ~(CompatShotShell.ChargedArt | PlayerShotDerivedVisual));
            frame.spriteId = BitConverter.ToUInt16(packet, o + 10);
            frame.position = new Vector3(BitConverter.ToSingle(packet, o + 12),
                BitConverter.ToSingle(packet, o + 16), BitConverter.ToSingle(packet, o + 20));
            frame.velocity = new Vector2(BitConverter.ToSingle(packet, o + 24), BitConverter.ToSingle(packet, o + 28));
            if (shot.motion.Count > 0 && mappedTime > shot.motion.NewestTime)
            {
                shot.previousAngle = frame.angle;
                shot.previousAngleTime = shot.motion.NewestTime;
            }
            frame.angle = BitConverter.ToSingle(packet, o + 32);
            frame.scale = new Vector2(BitConverter.ToSingle(packet, o + 36), BitConverter.ToSingle(packet, o + 40));
            shot.height = BitConverter.ToSingle(packet, o + 44);
            shot.color = new Color32(packet[o + 48], packet[o + 49], packet[o + 50], packet[o + 51]);
            frame.sequence = sequence; frame.lastPacket = receivedAt; frame.owner = slot;
            frame.silence = 0f;
            frame.sourceMillis = sourceMillis;
            shot.motion.Add(frame.position.x, frame.position.y, frame.position.z, mappedTime, sequence,
                frame.velocity.x, frame.velocity.y);
        }

        private void HideTeammateShot(ulong key, PlayerShot shot)
        {
            var frame = shot.frame;
            endedTeammateShotsBySlot[frame.owner].Remember(frame.id, new SlotEndedShots.Timeout {
                sequence = frame.sequence, template = frame.template, module = frame.module, variant = frame.variant,
                kind = frame.kind, shell = shot.shell, derivedVisual = shot.derivedVisual, firstSeen = shot.firstSeen
            });
            // Neither silence nor a capacity eviction ends the armed shot.
            DestroyTeammateShot(key, shot, temporary: true);
        }

        // Unused shares are borrowable. Only reclaim from a larger source on admission,
        // never churn equal shares or turn a presentation eviction into a wire end.
        private bool ReclaimTeammateShot(int slot)
        {
            var slots = endedTeammateShotsBySlot;
            int total = 0;
            for (int i = 0; i < slots.Length; i++) total += slots[i].visible;
            if (total != teammateShots.Count) // Duel cleanup can remove directly from the table.
            {
                for (int i = 0; i < slots.Length; i++) slots[i].visible = 0;
                foreach (var shot in teammateShots.Values) slots[shot.frame.owner].visible++;
            }
            int donor = slot;
            for (int i = 0; i < slots.Length; i++)
                if (slots[i].visible > slots[donor].visible) donor = i;
            if (slots[donor].visible <= slots[slot].visible + 1) return false;
            foreach (var pair in teammateShots)
                if (pair.Value.frame.owner == donor)
                {
                    HideTeammateShot(pair.Key, pair.Value);
                    return teammateShots.Count < TeammateShotCapacity;
                }
            return false;
        }

        private bool HandlePlayerShots(byte[] packet, bool marker77 = false)
        {
            PlayerShotProductionEntry.AdmittedRows unused;
            return HandlePlayerShots(packet, out unused, marker77);
        }

        private bool HandlePlayerShots(byte[] packet, out PlayerShotProductionEntry.AdmittedRows acceptedRows, bool marker77 = false)
        {
            acceptedRows = new PlayerShotProductionEntry.AdmittedRows();
            if (!IsCompletePlayerShotPacket(packet, false)) { shotHeaderRejected++; return false; }
            int slot = packet[5];
            uint sequence = BitConverter.ToUInt32(packet, 8);
            if (slot > MaxPeers || slot == (IsClient ? mySlot : 0) || sequence == 0)
            {
                shotHeaderRejected++;
                return false;
            }
            uint unknownTemplateMask;
            if (!ValidatePlayerShotFrames(packet, slot, out unknownTemplateMask, marker77)) return false;
            PlayerShotOwnerLease lease;
            if (!TryPlayerShotOwner(packet, out lease)) { shotHeaderRejected++; return false; }
            float receivedAt = SampleArrivalTime();
            // #246：整包 = 同一源采样 tick；源时刻经 per-slot 常数 offset 映射到本地真实时间轴再进历史。
            // legacy 开关下退回 134 语义（到达时间 key、无外推）。
            uint sourceMillis = BitConverter.ToUInt32(packet, PlayerShotSourceOffset);
            float mappedSource = receivedAt;
            if (!SourceClock.Legacy)
            {
                if (!playerShotSourceOffset[slot].Observe(sourceMillis, receivedAt, sequence))
                {
                    playerShotSourceClock.RecordAnomaly();
                    return false;
                }
                // #246 分类计数：源端停顿与网络缺口分开（只读；有界日志见 SourceClockDiagLog）。
                byte gapKind = playerShotSourceOffset[slot].Classify(sourceMillis, receivedAt);
                playerShotSourceClock.RecordGap(gapKind);
                mappedSource = playerShotSourceOffset[slot].Map(sourceMillis);
            }
            acceptedRows.receivedAt = receivedAt;
            playerShotSnapshotsReceived++;
            for (int i = 0; i < packet[6]; i++)
            {
                if (!PlayerShotOwnerCurrent(lease)) return false;
                int o = PlayerShotHeaderSize + i * PlayerShotRecordSize;
                uint id = BitConverter.ToUInt32(packet, o);
                ulong key = PlayerShotKey(slot, id);
                if (IsTeammateShotEnded(slot, id))
                {
                    // 这一发的结束宣告已经到过 ⇒ 之后的帧一律忽略。**这是"队友再也看不到这发"的
                    // 一个候选根因**（0x77 的补发帧与 0x78 的到达顺序），所以计数 + 按 id 报一次。
                    shotEndedLatchDrops++;
                    if (verboseLogs && playerShotsState.loggedEndedLatchIds.Count < 20 && playerShotsState.loggedEndedLatchIds.Add(id) && TakeShotDropLog())
                        WriteShotDropLog("ended-latch", "0x77 frame ignored: slot=" + slot + " id=" + id
                            + " was already announced as ended (latch=" + shotEndedLatchDrops + ")");
                    continue;
                }
                PlayerShot shot;
                bool existing = teammateShots.TryGetValue(key, out shot);
                SlotEndedShots.Timeout prior = default(SlotEndedShots.Timeout);
                var table = endedTeammateShotsBySlot[slot];
                bool resumed = !existing && table.silent.TryGetValue(id, out prior);
                ushort template = BitConverter.ToUInt16(packet, o + 4);
                byte wireKind = packet[o + 8];
                bool maskedShell = (unknownTemplateMask & (1u << i)) != 0u;
                bool expectedShell = maskedShell || wireKind == CompatShotShell.Kind;
                bool derivedVisual = (packet[o + 9] & PlayerShotDerivedVisual) != 0;
                byte expectedArtKind = maskedShell ? CompatShotShell.Kind : CompatShotShell.ArtKind(wireKind, template, packet[o + 9]);
                if (existing || resumed)
                {
                    if (unchecked((int)(sequence - (existing ? shot.frame.sequence : prior.sequence))) <= 0)
                    {
                        // 第 22 轮：乱序/重复包在这一发上被丢 —— 此前无计数器。
                        shotStaleSequenceDrops++;
                        continue;
                    }
                    if ((existing ? shot.frame.template : prior.template) != template
                        || (existing ? shot.shell : prior.shell) != expectedShell
                        || (existing ? shot.derivedVisual : prior.derivedVisual) != derivedVisual
                        || (existing ? shot.frame.kind : prior.kind) != expectedArtKind
                        || (existing ? shot.frame.module : prior.module) != packet[o + 6]
                        || (existing ? shot.frame.variant : prior.variant) != packet[o + 7])
                    {
                        // 第 22 轮：同一个 id 的描述变了（本不该发生：描述在捕获时定死）—— 此前无计数器。
                        shotDescriptionDrops++;
                        continue;
                    }
                }
                if (expectedArtKind == CompatShotShell.Kind) acceptedRows.neutralMask |= 1u << i;
                if (!existing && teammateShots.Count >= TeammateShotCapacity)
                {
                    bool room = ReclaimTeammateShot(slot);
                    if (!PlayerShotOwnerCurrent(lease)) return false;
                    if (IsTeammateShotEnded(slot, id) || teammateShots.ContainsKey(key)) continue;
                    if (!room)
                    {
                        // Advance the admission watermark even when this host cannot draw the row.
                        // Refresh in place: a busy hidden ID must not evict other timeout history.
                        if (resumed)
                        {
                            prior.sequence = sequence;
                            table.silent[id] = prior;
                        }
                        else table.Remember(id, new SlotEndedShots.Timeout {
                            sequence = sequence, template = template, module = packet[o + 6], variant = packet[o + 7],
                            kind = expectedArtKind, shell = expectedShell, derivedVisual = derivedVisual, undrawn = true
                        });
                        acceptedRows.Set(i);
                        shotCapacityDrops++;
                        if (TakeShotDropLog())
                            WriteShotDropLog("capacity", "0x77 visual deferred: slot=" + slot + " id=" + id
                                + " capacity=" + shotCapacityDrops);
                        continue;
                    }
                }
                if (!existing) shot = AcquireTeammateShot(lease, playerShotSourceOffset[slot].Recalibrations);
                if (!SourceClock.Legacy)
                {
                    // #246：异常判在写历史前。0x77 没有源端重定位位 ⇒ 不可解释的跳变只计 unknown/HOLD，
                    // 不回拉、不按距离判；首帧把表现钟锚到本地 goal。
                    // 首样本只做锚定、不做异常判定（首个包延迟大时不会让该 id 永久被丢）。
                    bool firstSample = !shot.clock.Seeded;
                    if (firstSample) shot.clock.Seed(SourceClock.InitialDisplayTime(projectilesState.replicaPresentationTime, Time.unscaledTime));
                    if (shot.frame.clockCalibration != playerShotSourceOffset[slot].Recalibrations)
                    {
                        shot.frame.clockCalibration = playerShotSourceOffset[slot].Recalibrations;
                        shot.motion = new ProjectileMotionHistory();
                        shot.clock.Align(Time.unscaledTime - ProjectileMotionHistory.Delay);
                    }
                    // #829：网络延迟上升会让有序源样本落后表现钟；仍写入历史，否则持续来包也会永久停在旧点。
                    // seq/描述已在上方校验，历史自身合并非递增时间；这里只拒绝异常超前，不把迟到当时钟跳变。
                    if (!firstSample && SourceClock.IsFutureSampleAnomaly(mappedSource, shot.clock.DisplayTime, receivedAt))
                    {
                        shot.clock.Anomaly();
                        playerShotSourceClock.RecordAnomaly();
                        continue;
                    }
                }
                acceptedRows.Set(i);
                ReadPlayerShotFrame(packet, o, shot, sequence, slot, receivedAt, sourceMillis, mappedSource);
                if (maskedShell)
                {
                    shot.shell = true;
                    shot.neutralVisual = true;
                    shot.frame.kind = CompatShotShell.Kind;
                }
                // #247：首条记录=创建描述（建模型候选）；后续记录=可变更新（安全门/退模观察）。
                UpdateTeammateShotModel(shot, existing, mappedSource);
                teammateShots[key] = shot;
                if (!existing) table.visible++;
                if (resumed)
                {
                    table.silent.Remove(id);
                    if (!prior.undrawn)
                    {
                        shot.firstSeen = prior.firstSeen;
                        continue;
                    }
                }
                // A brand-new teammate shot id is one trigger pull, which is
                // exactly when the native gun ejects its casing.
                if (!existing)
                {
                    // 第 22 轮：**本端第一次见到这一发**。`[shots-make]` 与射手端的 `[shots-make-send]` 用同一个
                    // id/template/kind/module:variant 对齐 ⇒ 下一跑"某类弹丸的副本在收端到底有没有被创建"可以直接
                    // 对 id 判定，而不再靠 `presented`（它分不开"从未创建"和"创建了但不可见"，见 `tests` 侧读法）。
                    ShotMakeLog(false, shot.frame);
                    shot.firstSeen = Time.unscaledTime;   // 第 26 轮：存活读数的起点 = 本端首个 0x77 帧。
                    if (!shot.shell && !shot.derivedVisual)
                    {
                        LatchRemoteGunShot(shot);
                        SpawnRemoteFireCasing(shot);
                    }
                }
            }
            return PlayerShotOwnerCurrent(lease);
        }

        // #218: mirrors Gun.HandleShootEffects / Gun.HandleShellCasingFireDelay (decompiled/
        // Gun.cs:3292-3336, 3454-3468) for a teammate's shot.  The native casing is only ever
        // created by the shooter's own gun, so no other process would see it at all; the wire
        // carries the shot event and the gun id (0x77 record+4 template), so the count, the
        // frame delay and the launch point are rebuilt from that Gun resource.  The debris
        // roll stays local: the ticket does not require identical random landing points.
        private struct RemoteCasingTrigger
        {
            internal PlayerShotOwnerLease Owner;
            internal Peer Body;
            internal ushort Gun, Operation;
            internal int Equipment, Floor;
            internal bool Secondary, Active;
            internal GameObject Mount;
            internal uint Generation;
            internal int Index { get { return Owner.slot + (Secondary ? MaxPeers + 1 : 0); } }

            internal bool SameHand(RemoteCasingTrigger other)
            {
                return ReferenceEquals(Owner, other.Owner) && ReferenceEquals(Body, other.Body)
                    && Floor == other.Floor && Gun == other.Gun
                    && Equipment == other.Equipment && Operation == other.Operation && Secondary == other.Secondary
                    && Active == other.Active && ReferenceEquals(Mount, other.Mount);
            }
        }

        private RemoteCasingTrigger CaptureCasingTrigger(PlayerShotOwnerLease owner, ushort gunId)
        {
            int slot = owner.slot;
            // The authenticated shot owner is the transport peer on the host;
            // accepted poses and both hands belong to the slot peer instead.
            Peer body = WeaponOwnerForSlot(slot);
            if (body == null || body.originBinding != owner.binding) return default(RemoteCasingTrigger);
            RemoteWeaponDescriptor descriptor = DescriptorFor(slot);
            bool secondary = body.remoteGunId != gunId && descriptor != null
                && (descriptor.secondaryFlags & 1) != 0 && descriptor.secondaryGunId == gunId;
            RemoteSecondarySample sample;
            bool sampled = weaponsState.remoteSecondarySamples.TryGetValue(slot, out sample) && sample.Matches(descriptor);
            RemoteGunVisual visual;
            GameObject mount;
            if ((secondary ? weaponsState.remoteSecondaryGunVisuals : weaponsState.remoteGunVisuals).TryGetValue(slot, out visual)
                && visual.go != null && visual.gunId == gunId) mount = visual.go;
            else ghosts.TryGetValue(slot, out mount); // The fallback body can also be replaced during the wait.
            return new RemoteCasingTrigger {
                Owner = owner, Body = body, Floor = owner.floor, Gun = gunId, Secondary = secondary,
                Active = secondary ? sampled : body.remoteGunId == gunId,
                Operation = secondary ? sample.operationId : body.remoteOperationId,
                Equipment = descriptor != null ? descriptor.equipmentRevision : -1,
                Mount = mount != null ? mount : null
            };
        }

        private bool CasingTriggerCurrent(RemoteCasingTrigger trigger)
        {
            return trigger.Active && PlayerShotOwnerCurrent(trigger.Owner)
                && casingTriggers[trigger.Index].Generation == trigger.Generation
                && trigger.SameHand(CaptureCasingTrigger(trigger.Owner, trigger.Gun));
        }

        private void SpawnRemoteFireCasing(PlayerShot shot)
        {
            int slot = shot.frame.owner;
            if (slot > MaxPeers || !PlayerShotOwnerCurrent(shot.ownerLease)) return;
            ushort gunId = FromWireGunId(shot.frame.template);
            RemoteCasingTrigger trigger = CaptureCasingTrigger(shot.ownerLease, gunId);
            // An unmatched late shot has no hand. The default index would cancel the
            // primary's pending casing and move its volley window.
            if (!trigger.Active || gunId == NoRemoteGun)
            {
                remoteCasingRetiredSkips++;
                return;
            }
            int hand = trigger.Index;
            RemoteCasingTrigger previous = casingTriggers[hand];
            Vector3 position = shot.frame.position;
            bool sameVolley = trigger.SameHand(previous)
                && Time.unscaledTime - lastCasingTime[hand] < RemoteCasingVolleyWindow
                && ((Vector2)position - lastCasingPosition[hand]).sqrMagnitude < RemoteCasingVolleyRadiusSqr;
            // Pellets refresh the grouping window without invalidating their own pending casing.
            lastCasingTime[hand] = Time.unscaledTime;
            lastCasingPosition[hand] = position;
            if (sameVolley)
            {
                // The retired 40ms branch treated this as the casing delay itself; it is only
                // the same-trigger-pull grouping now.
                remoteCasingRetiredSkips++;
                return;
            }
            trigger.Generation = unchecked(previous.Generation + 1u);
            casingTriggers[hand] = trigger;
            Gun gun = pickupWireMap != null ? pickupWireMap.ShadowGun(gunId) : null;
            GameObject prefab = gun != null ? gun.shellCasing : null;
            int shells = gun != null ? gun.shellsToLaunchOnFire : 0;
            int frames = gun != null ? gun.shellCasingOnFireFrameDelay : 0;
            bool fpsFallback;
            float fps = RemoteGunClipFps(gun, gun != null ? gun.shootAnimation : null, out fpsFallback);
            if (gun == null || prefab == null || shells <= 0)
            {
                // Gun 38 (shellsToLaunchOnFire = 0): the native gun ejects nothing, so the old
                // unconditional one-shell compensation was a false positive; counted, not hidden.
                remoteCasingNoConfig++;
                if (TakeRemoteCasingLog())
                    LogBoth("[casing] fire slot=" + slot + " gun=" + gunId + " n=" + shells
                        + " frames=" + frames + " fps=" + fps + " mount=none fallback=false volley=0"
                        + " fpsFallback=" + (fpsFallback ? "true" : "false") + " cause=no-config");
                return;
            }
            remoteCasingVolleys++;
            float delay = frames > 0 ? frames / fps : 0f;
            StartCoroutine(RemoteCasingRoutine(trigger, prefab, shells, frames,
                fps, fpsFallback, delay, position, shot.frame.angle));
        }

        // #218: the native coroutine waits frameLength * shellCasingOnFireFrameDelay where
        // frameLength = 1/current-clip.fps; frames <= 0 takes the native immediate branch.
        private IEnumerator RemoteCasingRoutine(RemoteCasingTrigger trigger, GameObject prefab, int shells,
            int frames, float fps, bool fpsFallback, float delay, Vector3 shotPosition, float shotAngle)
        {
            if (delay > 0f)
            {
                yield return new WaitForSeconds(delay);
                if (prefab == null || !CasingTriggerCurrent(trigger))
                {
                    remoteCasingRetiredSkips++;
                    yield break;
                }
            }
            int slot = trigger.Owner.slot;
            ushort gunId = trigger.Gun;
            Vector3 position;
            string source;
            bool fallback;
            if (!RemoteCasingWorldPosition(slot, gunId, "Casing", shotAngle, out position, out source, out fallback,
                trigger.Active ? (bool?)trigger.Secondary : null))
                position = shotPosition;   // nothing local to mount on: the shot position.
            for (int i = 0; i < shells; i++) SpawnRemoteShellCasing(prefab, position, shotAngle);
            if (TakeRemoteCasingLog())
                LogBoth("[casing] fire slot=" + slot + " gun=" + gunId + " n=" + shells
                    + " frames=" + frames + " fps=" + fps + " mount=" + source
                    + " fallback=" + (fallback ? "true" : "false") + " volley=" + remoteCasingVolleys
                    + " spawn=" + remoteCasingsSpawned + " fpsFallback=" + (fpsFallback ? "true" : "false"));
        }

        // #218 bounded [casing] writer: first 60 lines, at most one per second, then silence.
        private bool TakeRemoteCasingLog()
        {
            if (!verboseLogs || remoteCasingLogs >= RemoteCasingLogLimit) return false;
            float now = Time.unscaledTime;
            if (now - remoteCasingLogAt < RemoteCasingLogSeconds) return false;
            remoteCasingLogAt = now;
            remoteCasingLogs++;
            return true;
        }

        // The fps the native delays are expressed in: HandleShellCasingFireDelay uses the
        // current shoot clip's fps and HandleReload waits on the reload clip's frames.  A
        // missing resource says so and falls back to 15 instead of dividing by zero.
        private static float RemoteGunClipFps(Gun gun, string clipName, out bool fallback)
        {
            fallback = false;
            try
            {
                if (gun != null && !string.IsNullOrEmpty(clipName))
                {
                    tk2dSpriteAnimator animator = gun.GetComponent<tk2dSpriteAnimator>();
                    if (animator != null)
                    {
                        tk2dSpriteAnimationClip clip = animator.GetClipByName(clipName);
                        if (clip != null && clip.fps > 0f) return clip.fps;
                    }
                }
            }
            catch (Exception) { }
            fallback = true;
            return 15f;
        }

        // #218 mount point: the native launch points are children of the gun prefab
        // (transform.Find("Casing"/"Clip"), decompiled/Gun.cs:803-805,1491-1498; Casing falls
        // back to barrelOffset).  The prefab local offset is rotated by the remote gun visual
        // root; without that visual, the ghost root plus the sampled hand offset is the
        // fallback, and false means neither exists (the caller decides where the debris goes).
        private bool RemoteCasingWorldPosition(int slot, ushort gunId, string childName, float aimAngle,
            out Vector3 position, out string source, out bool fallback, bool? secondaryHand = null)
        {
            position = Vector3.zero;
            source = "none";
            fallback = false;
            Vector3 local = Vector3.zero;
            Gun gun = gunId != NoRemoteGun ? PickupObjectDatabase.GetById(gunId) as Gun : null;
            if (gun != null)
            {
                try
                {
                    Transform attach = gun.transform.Find(childName);
                    if (attach != null)
                    {
                        local = gun.transform.InverseTransformPoint(attach.position);
                        source = childName;
                    }
                    else if (childName == "Casing" && gun.barrelOffset != null)
                    {
                        local = gun.transform.InverseTransformPoint(gun.barrelOffset.position);
                        source = "Barrel";
                    }
                }
                catch (Exception) { local = Vector3.zero; source = "none"; }
            }
            RemoteGunVisual visual;
            if (secondaryHand != true && weaponsState.remoteGunVisuals.TryGetValue(slot, out visual) && visual.go != null && visual.gunId == gunId)
            {
                Transform root = visual.go.transform;
                position = root.position + root.rotation * local;
                return true;
            }
            if (secondaryHand != false && weaponsState.remoteSecondaryGunVisuals.TryGetValue(slot, out visual) && visual.go != null && visual.gunId == gunId)
            {
                Transform root = visual.go.transform;
                position = root.position + root.rotation * local;
                return true;
            }
            GameObject ghost;
            if (ghosts.TryGetValue(slot, out ghost) && ghost != null)
            {
                Peer peer = WeaponOwnerForSlot(slot);
                Vector2 offset = peer != null ? peer.remoteGunOffset : Vector2.zero;
                RemoteSecondarySample sample;
                if (secondaryHand == true && weaponsState.remoteSecondarySamples.TryGetValue(slot, out sample) && sample.Matches(DescriptorFor(slot)))
                    offset = sample.offset;
                Vector3 rootPosition = ghost.transform.position + new Vector3(offset.x, offset.y, 0f);
                position = rootPosition + Quaternion.Euler(0f, 0f, aimAngle) * local;
                fallback = true;
                remoteCasingMountFallbacks++;
                return true;
            }
            fallback = true;
            remoteCasingMountFallbacks++;
            return false;
        }

        // #218: mirrors Gun.SpawnShellCasingAtPosition (decompiled/Gun.cs:3470-3511) with the
        // existing receiver-side height correction (the native trigger aims the fall at the
        // first player's height; aim at the shooter's launch height instead).  The random
        // landing roll is deliberately local, as the ticket allows.
        private void SpawnRemoteShellCasing(GameObject prefab, Vector3 position, float angle)
        {
            if (prefab == null) return;
            GameObject go = SpawnManager.SpawnDebris(prefab, position, Quaternion.Euler(0f, 0f, angle));
            if (go == null) return;
            ShellCasing casing = go.GetComponent<ShellCasing>();
            if (casing != null)
            {
                casing.usesCustomTargetHeight = true;
                casing.customTargetHeight = position.y;
                casing.Trigger();
            }
            DebrisObject debris = go.GetComponent<DebrisObject>();
            if (debris == null) return;
            int side = debris.transform.right.x > 0f ? 1 : -1;
            Vector3 vector = Vector3.up * (UnityEngine.Random.value * 1.5f + 1f)
                - 1.5f * Vector3.right * side * (UnityEngine.Random.value + 1.5f);
            debris.Trigger(new Vector3(vector.x, 0f, vector.y), 0.05f);
            remoteCasingsSpawned++;
        }

        private void RelayPlayerShotPacket(byte[] packet, PeerHandle source, bool ending)
        {
            Peer peer;
            if (!hosting || IsClient || !peers.TryGetValue(source, out peer) || peer == null
                || peer.assignedSlot <= 0 || peer.assignedSlot > MaxPeers
                || peer.recoveryRequired || peer.transportRecoveryPending
                || !IsCompletePlayerShotPacket(packet, ending)
                || currentEnvelopeBinding != peer.originBinding
                || BitConverter.ToUInt32(packet, 16) != peer.originBinding
                || BitConverter.ToInt32(packet, 12) != hostFloorCounter) return;
            Guid session = wireSessionId;
            uint epoch = sessionEpoch, binding = peer.originBinding;
            int floor = hostFloorCounter;
            packet[5] = (byte)peer.assignedSlot;
            PlayerShotProductionTarget sourceIdentity = AcceptedPlayerShotTarget(peer) ?? CapturePlayerShotTarget(peer);
            var savedContext = playerShotProductionContext;
            object lifetime = playerShotLifetime;
            PlayerShotOwnerLease incomingOwner;
            if (!TryPlayerShotOwner(packet, out incomingOwner)
                || !PlayerShotTargetIdentityCurrent(sourceIdentity)) return;
            PlayerShotProductionEntry.AdmittedRows acceptedRows;
            if (ending ? !HandlePlayerShotEnds(packet, out acceptedRows)
                : !HandlePlayerShots(packet, out acceptedRows, NegotiatedMarker77Source(source))) return;
            Peer current;
            PlayerShotOwnerLease lease;
            if (!sessionStarted || session != wireSessionId || epoch != sessionEpoch || floor != hostFloorCounter
                || !ReferenceEquals(lifetime, playerShotLifetime)
                || (savedContext != null && !ReferenceEquals(savedContext, playerShotProductionContext))
                || !peers.TryGetValue(source, out current) || !ReferenceEquals(peer, current)
                || peer.originBinding != binding
                || !PlayerShotTargetIdentityCurrent(sourceIdentity)
                || !playerShotOwners.TryGetValue(peer.assignedSlot, out lease)
                || !ReferenceEquals(incomingOwner, lease) || !PlayerShotOwnerCurrent(lease)) return;
            for (int index = 0; index < packet[6]; index++)
                peer.highestPlayerShotId = Math.Max(peer.highestPlayerShotId,
                    BitConverter.ToUInt32(packet, PlayerShotHeaderSize + index * (ending ? 4 : PlayerShotRecordSize)));
            EnqueuePlayerShotRelay(packet, lease, sourceIdentity, ending, acceptedRows);
        }

        private void ForgetLocalPlayerShot(Projectile projectile, bool captureFinalPosition = true)
        {
            PlayerShot shot;
            PlayerShotProductionEntry entry;
            if (ReferenceEquals(projectile, null) || !localPlayerShots.TryGetValue(projectile, out shot)
                || shot.ownerLease == null || !playerShotProduction.TryGetValue(PlayerShotKey(shot.ownerLease.slot, shot.frame.id), out entry)
                || !ReferenceEquals(entry.local, shot) || shot.productionLease != entry.lease) return;
            var ticket = entry.Ticket;
            var owner = shot.ownerLease;
            entry.pins++;
            try
            {
                if (!PrepareLocalPlayerShotOwner() || !ReferenceEquals(owner, localPlayerShotOwner) || !ticket.Matches(this)) return;
                if (projectile != null && (projectile.Owner != entry.context.player || PlayerShotTrackedByWorld(projectile)))
                    RetireLocalPlayerShotWithoutReplay(ticket, Time.unscaledTime);
                else EndPlayerShotProduction(ticket, captureFinalPosition);
                if (!ticket.Matches(this) || !entry.ended) return;
                RemoveLocalPlayerShotMapping(ticket);
                ChallengeFriendlyFireVisualEnded(ticket.key);
                if (ticket.Matches(this)) playerShotLifecycleCounters.WakeSnapshots();
            }
            finally { productionPool.Unpin(ticket); }
        }

        private bool HandlePlayerShotEnds(byte[] packet)
        {
            PlayerShotProductionEntry.AdmittedRows unused;
            return HandlePlayerShotEnds(packet, out unused);
        }

        private bool HandlePlayerShotEnds(byte[] packet, out PlayerShotProductionEntry.AdmittedRows acceptedRows)
        {
            acceptedRows = new PlayerShotProductionEntry.AdmittedRows();
            if (!IsCompletePlayerShotPacket(packet, true)) return false;
            int slot = packet[5];
            if (slot > MaxPeers || slot == (IsClient ? mySlot : 0)) return false;
            PlayerShotOwnerLease lease;
            if (!TryPlayerShotOwner(packet, out lease)) return false;
            int count = packet[6];
            acceptedRows = ClassifyPlayerShotEnds(packet, slot, count);
            for (int i = 0; i < count; i++)
            {
                if (!PlayerShotOwnerCurrent(lease)) return false;
                if (!acceptedRows.Test(i)) continue;
                uint id = BitConverter.ToUInt32(packet, PlayerShotHeaderSize + i * 4);
                ulong key = PlayerShotKey(slot, id);
                PlayerShot ending;
                if ((verboseLogs || PlayerShotModel.Trace) && teammateShots.TryGetValue(key, out ending) && shotEndArrivalLogs < 30)
                {
                    shotEndArrivalLogs++;
                    float lived = ending.firstSeen > 0f ? (Time.unscaledTime - ending.firstSeen) * 1000f : -1f;
                    LogBoth("[shots-end] slot=" + slot + " id=" + id + " livedMs=" + Mathf.RoundToInt(lived)
                        + " visual=" + (ending.visual != null ? 1 : 0) + " lastSeq=" + (ending.frame != null ? ending.frame.sequence : 0));
                }
                MarkTeammateShotEnded(slot, id);
                DestroyTeammateShot(key);
            }
            return PlayerShotOwnerCurrent(lease);
        }

        // No callbacks during classification: only the value mask survives
        // into the commit pass, where FIFO eviction and reentry can occur.
        private PlayerShotProductionEntry.AdmittedRows ClassifyPlayerShotEnds(byte[] packet, int slot, int count)
        {
            var mask = new PlayerShotProductionEntry.AdmittedRows();
            scratchShotEndIds.Clear();
            for (int i = 0; i < count; i++)
            {
                uint id = BitConverter.ToUInt32(packet, PlayerShotHeaderSize + i * 4);
                if (id != 0 && scratchShotEndIds.Add(id) && !IsTeammateShotEnded(slot, id)) mask.Set(i);
            }
            return mask;
        }

        private void DestroyTeammateShot(ulong key, PlayerShot expected = null, bool temporary = false)
        {
            PlayerShot shot;
            teammateShots.TryGetValue(key, out shot);
            if (expected != null && !ReferenceEquals(expected, shot)) return;
            if (shot != null)
            {
                teammateShots.Remove(key);
                endedTeammateShotsBySlot[shot.frame.owner].visible--;
            }
            // A real 0x78 must also retire the observer while the visual is hidden.
            if (!temporary) ChallengeFriendlyFireVisualEnded(key);
            if (shot == null) return;
            playerShotLifecycleCounters.RecordRetiredShot();
            ReleaseTeammateShotToPool(shot);
        }

        private void TickPlayerShots(float dt)
        {
            // 全灭已经交给自绘结算页后，停止继续采集/同步射击表现；否则暂停前最后一枚
            // 瞄准弹道仍可能在结算页背后播放。
            if (gameOverRequested || settlementFinalized) return;
            if (!sessionStarted || !CanCreateEnemyDummies()) return;
            TickPlayerShotProduction(dt);
            TickTeammateShots(dt);
            TickChallengeFriendlyFire(dt);
            PlayerShotModelDiagLog();
        }

        private void TickTeammateShots(float dt)
        {
            DrainDeferredShotDestroys(DeferredShotDestroysPerFrame);
            // Native callbacks may re-enter rendering; each nested pass keeps its own snapshot.
            bool ownsScratch = !playerShotsState.teammateShotScratchInUse;
            List<KeyValuePair<ulong, PlayerShot>> snapshot = ownsScratch
                ? playerShotsState.scratchTeammateShotSnapshot : new List<KeyValuePair<ulong, PlayerShot>>();
            List<Collider> colliders = ownsScratch ? playerShotsState.scratchTeammateShotColliders : new List<Collider>();
            if (ownsScratch) playerShotsState.teammateShotScratchInUse = true;
            try
            {
                foreach (KeyValuePair<ulong, PlayerShot> entry in teammateShots) snapshot.Add(entry);
                foreach (KeyValuePair<ulong, PlayerShot> pair in snapshot)
                    TickTeammateShot(pair.Key, pair.Value, dt, colliders);
            }
            finally
            {
                snapshot.Clear();
                colliders.Clear();
                if (ownsScratch) playerShotsState.teammateShotScratchInUse = false;
            }
        }

        private void TickTeammateShot(ulong key, PlayerShot shot, float dt, List<Collider> colliders)
        {
            PlayerShot current;
            if (!teammateShots.TryGetValue(key, out current) || !ReferenceEquals(current, shot)) return;
            if (!PlayerShotOwnerCurrent(shot.ownerLease))
            {
                RetirePlayerShotOwner(shot.frame.owner, shot.ownerLease);
                DestroyTeammateShot(key, shot);
                return;
            }
            if (shot.frame.AdvanceSilence(BraveTime.DeltaTime, Time.frameCount) > 0.75f)
            {
                HideTeammateShot(key, shot);
                return;
            }
            bool refreshColliders = false;
            tk2dBaseSprite afterImageSource = null;
            if (shot.visual == null)
            {
                Projectile prefab = ResolvePlayerShotPrefab(shot.frame);
                if (!PlayerShotRenderCurrent(key, shot)) return;
                tk2dBaseSprite sourceSprite = PlayerShotSprite(prefab);
                if (sourceSprite == null || sourceSprite.Collection == null)
                {
                    if (!shot.shell)
                    {
                        if (!shot.countedMissing) { shot.countedMissing = true; NotePlayerShotVisualMissing(shot.frame, prefab == null ? "prefab" : "sprite"); }
                        return;
                    }
                    shot.neutralVisual = true;
                }
                string name = verboseLogs ? string.Concat("EtgmTeammateShot_", shot.frame.owner.ToString(), "_", shot.frame.id.ToString()) : "EtgmTeammateShot";
                tk2dSprite created = shot.neutralVisual ? AcquireNeutralTeammateShotVisual(name) : AcquireTeammateShotVisual(sourceSprite, name);
                if (!PlayerShotRenderCurrent(key, shot))
                {
                    if (created != null) UnityEngine.Object.Destroy(created.gameObject);
                    return;
                }
                if (created == null) return;
                shot.visual = created;
                shot.smoothHomingAngle = !shot.shell && prefab != null && prefab.shouldRotate
                    && prefab.GetComponent<HomingModifier>() != null;
                shot.visualPrimed = false;
                if (shot.mesh != null) shot.mesh.Reset();
                shot.visual.transform.position = shot.frame.position;
                afterImageSource = shot.neutralVisual ? null : sourceSprite;
                refreshColliders = true;
                teammateShotsCreated++;
            }
            tk2dSprite sprite = shot.visual;
            bool terminal = (shot.frame.flags & PlayerShotTerminalReplay) != 0;
            float x, y, z;
            Vector3 displayed;
            if (!SourceClock.Legacy && BraveTime.DeltaTime <= 0f)
            {
                displayed = sprite.transform.position;
            }
            else if (!SourceClock.Legacy && shot.motion.Count > 0)
            {
                // #246 共享取样合同（与 0x30 同一套）：表现钟按 BraveTime.DeltaTime 推进（本地 hit-stop
                // 停钟）；历史内插值、≤120ms 有界外推、超限 HOLD；最后走单帧回正限速（0x77 无重定位位）。
                shot.clock.Advance(Time.unscaledTime - ProjectileMotionHistory.Delay,
                    BraveTime.DeltaTime > 0f ? Time.unscaledDeltaTime : 0f);
                byte mode;
                if (!terminal && shot.modelLinear && !PlayerShotModel.Legacy && shot.clock.DisplayTime > shot.motion.NewestTime)
                {
                    // #247：已确认线性弹在稀疏修正之间按最近一条权威记录本地匀速续算。上限 0.35s（保活
                    // 250ms+tick 量化扣 Delay 后仍有余量），超限 HOLD，绝不回拉；0x77 无 RELOCATE 位。
                    float forward = shot.clock.DisplayTime - shot.motion.NewestTime;
                    float capped = forward < PlayerShotModelExtrapolationLimit ? forward : PlayerShotModelExtrapolationLimit;
                    shot.model.EvalForward(capped, out x, out y, out z);
                    if (forward < PlayerShotModelExtrapolationLimit) { mode = SourceSampleClock.ModeExtrap; playerShotsState.playerShotModelExtrapFrames++; }
                    else { mode = SourceSampleClock.ModeHold; playerShotsState.playerShotModelHoldFrames++; }
                }
                else
                {
                    // Even a zero-velocity frame can extrapolate via the last secant.
                    mode = shot.clock.SampleTarget(ref shot.motion, terminal ? 0f : SourceSampleClock.ExtrapolationLimit,
                        shot.frame.velocity.x, shot.frame.velocity.y, out x, out y, out z);
                }
                SourceClockCountMode(mode);
                SourceClockTraceRecord(1, shot.frame.owner, shot.frame.id, shot.frame.sourceMillis,
                    shot.frame.lastPacket, shot.clock.DisplayTime, mode, shot.frame.flags);
                if (replicaJumpCap)
                    // #279：#246 回正限速改为表现钟实例内的 distance-ring 长帧拆分预算。
                    shot.clock.ClampCorrection(ref x, ref y,
                        sprite.transform.position.x, sprite.transform.position.y,
                        shot.motion.RecentSpeed(), BraveTime.DeltaTime > 0f ? Time.unscaledDeltaTime : 0f, shot.frame.velocity.magnitude);
                displayed = new Vector3(x, y, z);
            }
            else
            {
                displayed = shot.motion.TrySample(Time.unscaledTime - ProjectileMotionHistory.Delay, out x, out y, out z)
                    ? new Vector3(x, y, z) : shot.frame.position;
            }
            sprite.transform.position = displayed;
            float displayedAngle = shot.frame.angle;
            if (shot.smoothHomingAngle && !terminal && shot.motion.Count > 1)
            {
                float displayTime = SourceClock.Legacy ? Time.unscaledTime - ProjectileMotionHistory.Delay : shot.clock.DisplayTime;
                float fraction = Mathf.InverseLerp(shot.previousAngleTime, shot.motion.NewestTime, displayTime);
                displayedAngle = Mathf.LerpAngle(shot.previousAngle, displayedAngle, fraction);
            }
            sprite.transform.rotation = Quaternion.Euler(0f, 0f, displayedAngle);
            try
            {
                if (!shot.neutralVisual && shot.frame.spriteId < sprite.Collection.spriteDefinitions.Length && sprite.spriteId != shot.frame.spriteId)
                {
                    refreshColliders = true;
                    sprite.SetSprite(shot.frame.spriteId);
                    shot.visualPrimed = false;
                }
            }
            finally
            {
                // SetSprite can replace colliders, including before a callback throws.
                if (refreshColliders && PlayerShotRenderCurrent(key, shot) && ReferenceEquals(shot.visual, sprite))
                {
                    colliders.Clear();
                    sprite.GetComponents<Collider>(colliders);
                    foreach (Collider collider in colliders)
                    {
                        if (!PlayerShotRenderCurrent(key, shot) || !ReferenceEquals(shot.visual, sprite)) break;
                        if (collider != null) collider.enabled = false;
                    }
                }
            }
            if (!PlayerShotRenderCurrent(key, shot) || !ReferenceEquals(shot.visual, sprite)) return;
            float scaleX = shot.frame.scale.x, scaleY = shot.frame.scale.y;
            if (!shot.visualPrimed || shot.appliedScaleX != scaleX || shot.appliedScaleY != scaleY)
            {
                sprite.scale = new Vector3(scaleX, scaleY, 1f);
                shot.appliedScaleX = scaleX;
                shot.appliedScaleY = scaleY;
            }
            bool flipX = (shot.frame.flags & 2) != 0;
            bool flipY = (shot.frame.flags & 4) != 0;
            if (!shot.visualPrimed || shot.appliedFlipX != flipX)
            {
                sprite.FlipX = flipX;
                shot.appliedFlipX = flipX;
            }
            if (!shot.visualPrimed || shot.appliedFlipY != flipY)
            {
                sprite.FlipY = flipY;
                shot.appliedFlipY = flipY;
            }
            if (shot.mesh == null) shot.mesh = new ReplaySpriteMesh();
            shot.mesh.Apply(sprite, (shot.frame.flags & 8) != 0);
            if (!shot.visualPrimed || shot.appliedHeight != shot.height)
                sprite.HeightOffGround = shot.height;
            int colorKey = PlayerShotModelColorKey(shot.color);
            if (!shot.visualPrimed || shot.appliedColorKey != colorKey)
            {
                sprite.color = shot.color;
                shot.appliedColorKey = colorKey;
            }
            // Sender eligibility is not a receiver flag. Only an authenticated SameArtTrail
            // mapping scoped to the owner and frozen projectile descriptor suppresses 77.
            shot.suppressFallbackArt = TrailFallbackSuppressed(shot);
            bool visible = (shot.frame.flags & 1) != 0 && !shot.suppressFallbackArt;
            if (!shot.visualPrimed || shot.appliedVisible != visible)
            {
                sprite.renderer.enabled = visible;
                shot.appliedVisible = visible;
            }
            if (!shot.visualPrimed || shot.appliedHeight != shot.height || Math.Abs(displayed.y - shot.appliedPosY) > 0.0001f)
            {
                sprite.UpdateZDepth();
                shot.appliedHeight = shot.height;
                shot.appliedPosY = displayed.y;
            }
            shot.visualPrimed = true;
            if (afterImageSource != null) shot.afterImage = PlayerShotAfterImage.Create(afterImageSource, sprite);
            if (!terminal) TickTeammateTrailZone(shot, displayed);
        }

        // #280 逃生门：默认关（未设/非 "1" ⇒ 复制开启）；仅关闭客机表现复制，
        // 不影响协议/主机/0x77/幽灵。必须放在 InstallPlayerShotHooks 之后，避免被离线抽取门带上。
        private static readonly bool TeammateTrailZoneDisabled =
            Environment.GetEnvironmentVariable("ETGM_TRAIL_ZONE_CLIENT_OFF") == "1";

        private void TickTeammateTrailZone(PlayerShot shot, Vector3 displayed)
        {
            if (TeammateTrailZoneDisabled) return;
            if (!IsClient || shot == null || shot.frame == null) return;
            if (!shot.trailResolved)
            {
                ResolveTeammateTrailZone(shot);   // 内部 try/catch 包住 ResolvePlayerShotPrefab(:294-309) 与全部字段访问
            }
            if (shot.trailZonePrefab == null || !(shot.trailSpawnPeriod > 0f)) return;
            // 原版 ProjectileSpawnedTrailModifier.Update 每帧只跑一次；嵌套渲染重入同帧时
            // 不得重复累加/生成。Time.frameCount 也用于 [trailzone] 行与夹具按帧配对。
            if (shot.trailFrame == Time.frameCount) return;
            shot.trailFrame = Time.frameCount;
            // 原生生产者同源：BraveTime.DeltaTime（decompiled/ProjectileSpawnedTrailModifier.cs:29）；
            // 不得用 TickTeammateShot 的 unscaled dt（src/EtgMultiplayerMod.cs:1482）。
            shot.trailSpawnElapsed += BraveTime.DeltaTime;
            if (!(shot.trailSpawnElapsed > shot.trailSpawnPeriod)) return;
            shot.trailSpawnElapsed -= shot.trailSpawnPeriod;   // 原版：每帧最多一个，不 while 补齐
            // 主机口径 = srb.UnitCenter.ToVector3ZisY() + WorldSpaceSpawnOffset
            // （:40；Vector2Extensions.cs:71-74 ⇒ (x, y, y) + off）。displayed 是 0x77 的 sprite 位置。
            Vector3 position = new Vector3(displayed.x, displayed.y, displayed.y) + shot.trailSpawnOffset;
            SpawnTeammateTrailZone(shot, position);
        }

        private void ResolveTeammateTrailZone(PlayerShot shot)
        {
            shot.trailResolved = true;   // 只尝试一次；失败结构化 skip，不每帧重试
            try
            {
                if (shot.frame == null || pickupWireMap == null || pickupWireMap.ShadowGun(pickupWireMap.FromWirePickupId(shot.frame.template, true)) == null) return;
                Projectile prefab = ResolvePlayerShotPrefab(shot.frame);
                ProjectileSpawnedTrailModifier modifier = prefab == null ? null
                    : prefab.GetComponent<ProjectileSpawnedTrailModifier>();
                if (modifier == null) { TeammateTrailZoneSkip(shot, "no-modifier", ""); return; }
                if (modifier.InFlightSpawnTransform != null)
                {
                    // 客机幽灵没有该子挂点；位置语义不可复原 ⇒ 结构化跳过，记 UNCOVERED。
                    TeammateTrailZoneSkip(shot, "no-modifier", "in-flight");
                    return;
                }
                if (!(modifier.SpawnPeriod > 0f))
                {
                    TeammateTrailZoneSkip(shot, "no-modifier", "period-le");
                    return;
                }
                GameObject zonePrefab = modifier.TrailPrefab;
                if (zonePrefab == null) { TeammateTrailZoneSkip(shot, "no-prefab", ""); return; }
                ProjectileTrailDamageZone zone = zonePrefab.GetComponent<ProjectileTrailDamageZone>();
                if (zone == null) { TeammateTrailZoneSkip(shot, "no-zone", ""); return; }
                if (!(zone.delayTime > 0f))
                {
                    // delayTime<=0 时 SpawnVFX 内的 OnSpawned 协程会同步跑完，返回后归零已来不及；
                    // 本 prefab zoneDelay=0.4，不受影响；其它 prefab 记 skip，不冒险。
                    TeammateTrailZoneSkip(shot, "delay-le", "");
                    return;
                }
                shot.trailZonePrefab = zonePrefab;
                shot.trailSpawnPeriod = modifier.SpawnPeriod;
                shot.trailSpawnOffset = modifier.WorldSpaceSpawnOffset;
            }
            catch (Exception error)
            {
                shot.trailZonePrefab = null;
                teammateTrailZonesFailed++;
                if (TakeTeammateTrailZoneLog())
                    LogBoth("[trailzone] resolve-fail id=" + (shot.frame == null ? 0u : shot.frame.id)
                        + " cause=" + error.GetType().Name + " failed=" + teammateTrailZonesFailed);
            }
        }

        private void SpawnTeammateTrailZone(PlayerShot shot, Vector3 position)
        {
            try
            {
                GameObject zoneObject = SpawnManager.SpawnVFX(shot.trailZonePrefab, position, Quaternion.identity, true);
                if (zoneObject == null)
                {
                    teammateTrailZonesFailed++;
                    TeammateTrailZoneSkip(shot, "spawn-null", "instance");
                    return;
                }
                // 仅表现：清零伤害位；寿命仍由原版协程 delay→query→additional→Despawn 收尾。
                // 绝不在客机 Destroy 该组件（协程是唯一 Despawn 路径）；有效 zone 也不手动 Despawn。
                ProjectileTrailDamageZone zone = zoneObject.GetComponent<ProjectileTrailDamageZone>();
                if (zone == null)
                {
                    // 解析已确认 prefab 带 zone；此分支只可能是池/资源异常。防御性清掉**非 zone** 实例；
                    // 有效 zone 一律不手动 Despawn（原版协程是唯一退休路径）。
                    teammateTrailZonesFailed++;
                    SpawnManager.Despawn(zoneObject);
                    TeammateTrailZoneSkip(shot, "no-zone", "instance");
                    return;
                }
                zone.damageToDeal = 0f;
                zone.AppliesFire = false;
                teammateTrailZonesSpawned++;
                shot.trailZoneSpawns++;
                // FREEZE v3.1 C5：每次成功 spawn 必须写 1 条 log 行，与夹具 TRAILZONE-ZONE 1:1。
                if (TakeTeammateTrailZoneLog())
                    LogBoth("[trailzone] spawn slot=" + shot.frame.owner + " id=" + shot.frame.id
                        + " n=" + shot.trailZoneSpawns + " prefab=" + shot.trailZonePrefab.name
                        + " pos=" + position.x.ToString("F1") + "," + position.y.ToString("F1")
                        + " frame=" + Time.frameCount + " dmg=0 fire=0");
            }
            catch (Exception error)
            {
                teammateTrailZonesFailed++;
                if (TakeTeammateTrailZoneLog())
                    LogBoth("[trailzone] spawn-fail id=" + (shot.frame == null ? 0u : shot.frame.id)
                        + " cause=" + error.GetType().Name + " failed=" + teammateTrailZonesFailed);
            }
        }

        private void TeammateTrailZoneSkip(PlayerShot shot, string cause, string detail)
        {
            teammateTrailZonesSkipped++;
            if (TakeTeammateTrailZoneLog(skip: true))
                LogBoth("[trailzone] skip id=" + (shot == null || shot.frame == null ? 0u : shot.frame.id)
                    + " cause=" + cause + (String.IsNullOrEmpty(detail) ? "" : " detail=" + detail)
                    + " skipped=" + teammateTrailZonesSkipped + " failed=" + teammateTrailZonesFailed);
        }

        private bool TakeTeammateTrailZoneLog(bool skip = false)
        {
            if (!verboseLogs) return false;
            // Most shots have no modifier. Sample skips before spending the shared line budget.
            if (skip && teammateTrailZonesSkipped != 1 && teammateTrailZonesSkipped % 10 != 0) return false;
            if (teammateTrailZoneLogs >= TeammateTrailZoneLogLimit)
            {
                if (!teammateTrailZoneLogTruncated)
                {
                    teammateTrailZoneLogTruncated = true;
                    // 超限后额外写 1 条标志行（不参与 spawn↔zone 配对）；C5 见 truncated=1 ⇒ UNCOVERED。
                    LogBoth("[trailzone] truncated=1 total=" + teammateTrailZonesSpawned
                        + " skipped=" + teammateTrailZonesSkipped + " failed=" + teammateTrailZonesFailed);
                }
                return false;
            }
            teammateTrailZoneLogs++;
            return true;
        }
        // ===== #247 hybrid-player-linear（A2：Unity-free helper 留在本文件，可被离线夹具抽取；0 新 src 文件） =====
        // 合同：0x77/0x78 头/记录/精确门逐字不动；仅 Revision 137 显式断代。每 (slot,id) 首条全记录=创建描述
        // （身份+初始运动+初始外观+sourceMillis），后续全记录=可变更新（外观/角度/偏差修正+250ms 保活），
        // 0x78=显式结束。资源事实确认可线性的弹才稀疏；未证明/非线性弹保持现行 50ms 全记录。
        private const float PlayerShotModelKeepaliveSeconds = 0.25f;
        private const float PlayerShotModelWarmupSeconds = 0.05f;
        private const int PlayerShotModelWarmupCount = 2;
        // 续算上限推导：保活 250ms + tick 量化 <=50ms => 锚点缺口 <=300ms；显示端 Delay=75ms 先扣掉
        // => 最大前推约 225ms，再留丢一包/抖动余量 => 0.35s（且 < 收端 TTL 0.75s/2）。
        private const float PlayerShotModelExtrapolationLimit = 0.35f;
        private const float PlayerShotModelAngleThreshold = 0.5f;     // 度
        private const float PlayerShotModelMinCorrection = 0.5f;      // 世界单位（与 wire 位置同口径）
        private const float PlayerShotModelVelocityAbsolute = 1.0f;   // 世界单位/秒
        private const float PlayerShotModelVelocityFraction = 0.01f;
        private const int PlayerShotModelMaxBounceReanchors = 8;
        private const float PlayerShotModelMinBounceReanchorInterval = 0.09f;
        private const int PlayerShotHighDensityMidThreshold = 48;
        private const int PlayerShotHighDensityHighThreshold = 120;
        private const float PlayerShotHighDensityMidInterval = 0.075f;
        private const float PlayerShotHighDensityHighInterval = 0.10f;

        // A/B 与负控：同 DLL 上回到 136 语义（发送 50ms 全记录、收端不做模型续算）。只读一次环境变量。
        private static class PlayerShotModel
        {
            internal static readonly bool Legacy =
                Environment.GetEnvironmentVariable("ETGM_PLAYER_SHOT_MODEL") == "legacy";
            internal static readonly bool Diag =
                Environment.GetEnvironmentVariable("ETGM_PLAYER_SHOT_MODEL_DIAG") == "1";
            internal static readonly bool Trace =
                Environment.GetEnvironmentVariable("ETGM_PLAYER_SHOT_MODEL_TRACE") == "1";
        }

        // 发送决策（Unity-free 纯函数，C3 离线断言对象）。
        private enum PlayerShotSendDecision : byte
        {
            None = 0, Warmup = 1, Correction = 2, Keepalive = 3, Full = 4
        }

        private struct PlayerShotSendState
        {
            internal bool modelLive;
            internal bool ended;
            internal bool birthSent;
            internal bool warmupPending;
            internal bool appearanceChanged;
            internal bool angleChanged;
            internal bool deviationOverThreshold;
            internal bool keepaliveDue;
            internal bool velocityChanged;
        }

        internal struct ShotSendReasons
        {
            internal long first, velocity, sprite, drift, other, keepalive, warmup, full;
        }
        internal static ShotSendReasons shotSendReasons;
        // The sender checks appearance and immediately decides on the game thread.
        private static bool shotSpriteOnly;
        internal static void ResetShotSendReasons()
        {
            shotSendReasons = new ShotSendReasons();
            shotSpriteOnly = false;
        }

        private static PlayerShotSendDecision DecidePlayerShotSend(PlayerShotSendState state)
        {
            bool sprite = shotSpriteOnly;
            shotSpriteOnly = false;
            PlayerShotSendDecision decision = ClassifyShotDecision(state);
            if (decision == PlayerShotSendDecision.Correction)
            {
                if (state.angleChanged) shotSendReasons.velocity++;
                else if (state.deviationOverThreshold) shotSendReasons.drift++;
                else if (sprite) shotSendReasons.sprite++;
                else shotSendReasons.other++;
            }
            else if (decision == PlayerShotSendDecision.Keepalive) shotSendReasons.keepalive++;
            else if (decision == PlayerShotSendDecision.Warmup)
            {
                if (state.birthSent) shotSendReasons.warmup++;
                else shotSendReasons.first++;
            }
            else if (decision == PlayerShotSendDecision.Full)
            {
                if (state.velocityChanged) shotSendReasons.velocity++;
                else shotSendReasons.full++;
            }
            return decision;
        }

        private static PlayerShotSendDecision ClassifyShotDecision(PlayerShotSendState state)
        {
            // ended/replay 恒 Full（RF-4：决策只在 local!=null && !ended 分支计算）。
            if (state.ended || !state.modelLive || state.velocityChanged) return PlayerShotSendDecision.Full;
            if (!state.birthSent) return PlayerShotSendDecision.Warmup;   // 首条=创建描述
            if (state.appearanceChanged || state.angleChanged || state.deviationOverThreshold)
                return PlayerShotSendDecision.Correction;
            if (state.warmupPending) return PlayerShotSendDecision.Warmup;
            if (state.keepaliveDue) return PlayerShotSendDecision.Keepalive;
            return PlayerShotSendDecision.None;
        }

        // 位置修正阈值 = max(0.5, |v|/120+0.05)：半帧行程（60fps）+ 余量，单位与 wire 位置一致（世界单位）。
        private static float PlayerShotCorrectionThreshold(float speed)
        {
            float bySpeed = speed * (1f / 120f) + 0.05f;
            return bySpeed > PlayerShotModelMinCorrection ? bySpeed : PlayerShotModelMinCorrection;
        }

        // 速度变化退模阈值：max(1.0, 1%|v|)。
        private static bool PlayerShotVelocityChanged(float vx, float vy, float anchorVx, float anchorVy)
        {
            // Sender exits before DecidePlayerShotSend on velocity changes.
            bool changed = ShotVelocityDeltaExceeded(vx, vy, anchorVx, anchorVy);
            if (changed) shotSendReasons.velocity++;
            return changed;
        }

        private static bool ShotVelocityDeltaExceeded(float vx, float vy, float anchorVx, float anchorVy)
        {
            float dx = vx - anchorVx, dy = vy - anchorVy;
            float change = (float)Math.Sqrt((double)(dx * dx + dy * dy));
            float speed = (float)Math.Sqrt((double)(anchorVx * anchorVx + anchorVy * anchorVy));
            float limit = speed * PlayerShotModelVelocityFraction;
            if (limit < PlayerShotModelVelocityAbsolute) limit = PlayerShotModelVelocityAbsolute;
            return change > limit;
        }

        private static float PlayerShotAngleDelta(float left, float right)
        {
            float delta = left - right;
            while (delta > 180f) delta -= 360f;
            while (delta < -180f) delta += 360f;
            return delta < 0f ? -delta : delta;
        }

        // 外观可变字段比较：spriteId/flags/scale/height/color 任一变化都必须发修正（不得当常量缓存）。
        private static bool PlayerShotAppearanceChanged(ushort spriteId, byte flags, float scaleX, float scaleY,
            float height, int color, ushort sentSpriteId, byte sentFlags, float sentScaleX, float sentScaleY,
            float sentHeight, int sentColor)
        {
            bool other = flags != sentFlags || scaleX != sentScaleX
                || scaleY != sentScaleY || height != sentHeight || color != sentColor;
            shotSpriteOnly = !other && spriteId != sentSpriteId;
            return other || shotSpriteOnly;
        }

        private static int PlayerShotModelColorKey(Color32 color)
        {
            return color.r | (color.g << 8) | (color.b << 16) | (color.a << 24);
        }

        // 线性锚点模型：pos(t) = p0 + v*(t-t0)。t 域 = 发送端源秒 / 收端映射到本地时间轴后的秒（#246 同域）。
        private struct LinearShotModel
        {
            internal bool valid;
            internal float time, x, y, z, vx, vy;

            internal void Seed(float anchorTime, float px, float py, float pz, float pvx, float pvy)
            {
                valid = true; time = anchorTime; x = px; y = py; z = pz; vx = pvx; vy = pvy;
            }

            internal void EvalForward(float forward, out float px, out float py, out float pz)
            {
                px = x + vx * forward; py = y + vy * forward; pz = z;
            }

            internal void Eval(float displayTime, out float px, out float py, out float pz)
            {
                EvalForward(displayTime - time, out px, out py, out pz);
            }

            internal float Deviation(float px, float py, float displayTime)
            {
                float forward = displayTime - time;
                float dx = px - (x + vx * forward), dy = py - (y + vy * forward);
                return (float)Math.Sqrt((double)(dx * dx + dy * dy));
            }
        }

        // 资格（sender 与 receiver 同源）：identity -> ResolvePlayerShotPrefab；精确类型白名单拒绝一切
        // 覆写 Move 的子类（InputGuidedProjectile/HelixProjectile/BoomerangProjectile/ArcProjectile 等）。
        // 组件面按类型名黑名单拒绝 BulletScriptBehavior/HomingModifier/LockOnHomingModifier/BounceProjModifier，
        // 覆写运动模块用反射探测 Projectile.OverrideMotionModule（存在且非 null 即拒）——都不硬引用 game
        // 子类型，离线夹具可同源抽取/断言。实弹面（类型/禁用组件/运动模块覆写）由 sender 额外核对；
        // 收端无实弹，只能按 prefab 判定。
        private static readonly Dictionary<Type, System.Reflection.FieldInfo> playerShotOverrideMotionFields =
            new Dictionary<Type, System.Reflection.FieldInfo>();

        private bool PlayerShotModelEligible(NetworkProjectile identity, Projectile prefab, Projectile live)
        {
            if (identity == null || prefab == null || PlayerShotModel.Legacy) return false;
            if (prefab.GetType() != typeof(Projectile)) return false;
            if (PlayerShotModelModuleCharged(identity)) return false;
            if (PlayerShotHasOverrideMotion(prefab)) return false;
            if (PlayerShotHasForbiddenComponent(prefab)) return false;
            if (live != null && !PlayerShotModelSampleMatchesPrefab(live, prefab)) return false;
            return true;
        }

        // Projectile.OverrideMotionModule（decompiled/Projectile.cs:256）是字段而不是组件；反射探测避免
        // 硬引用 game 类型，按 Type 字典缓存 FieldInfo（多武器/多子类切换不 thrash、无逐帧分配）。
        private static bool PlayerShotHasOverrideMotion(Projectile prefab)
        {
            Type type = prefab.GetType();
            System.Reflection.FieldInfo field;
            if (!playerShotOverrideMotionFields.TryGetValue(type, out field))
            {
                field = type.GetField("OverrideMotionModule",
                    System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
                playerShotOverrideMotionFields[type] = field;
            }
            return field != null && field.GetValue(prefab) != null;
        }

        private static readonly List<Component> scratchPlayerShotComponents = new List<Component>(16);

        private static bool PlayerShotHasForbiddenComponent(Projectile prefab)
        {
            scratchPlayerShotComponents.Clear();
            prefab.GetComponents<Component>(scratchPlayerShotComponents);
            for (int i = 0; i < scratchPlayerShotComponents.Count; i++)
            {
                Component component = scratchPlayerShotComponents[i];
                if (component == null) continue;
                string name = component.GetType().Name;
                if (name == "BulletScriptBehavior" || name == "HomingModifier"
                    || name == "LockOnHomingModifier")
                {
                    scratchPlayerShotComponents.Clear();
                    return true;
                }
            }
            scratchPlayerShotComponents.Clear();
            return false;
        }

        // 识别可发生离散拐点或瞬时变速的直线模型弹修饰器（反弹/传送/穿透/吞弹），
        // 使其走有界分段直线重锚而不是首次速度跳变就永久退回高频全量发包。
        private static bool PlayerShotHasBounceModifier(Projectile projectile)
        {
            if (projectile == null) return false;
            scratchPlayerShotComponents.Clear();
            projectile.GetComponents<Component>(scratchPlayerShotComponents);
            for (int i = 0; i < scratchPlayerShotComponents.Count; i++)
            {
                Component component = scratchPlayerShotComponents[i];
                if (component == null) continue;
                string name = component.GetType().Name;
                if (name == "BounceProjModifier"
                    || name == "TeleportProjModifier"
                    || name == "PierceProjModifier"
                    || name == "HungryProjectileModifier")
                {
                    scratchPlayerShotComponents.Clear();
                    return true;
                }
            }
            scratchPlayerShotComponents.Clear();
            return false;
        }

        private static float PlayerShotNonModelInterval(int activeLocalShotCount)
        {
            if (activeLocalShotCount > PlayerShotHighDensityHighThreshold) return PlayerShotHighDensityHighInterval;
            if (activeLocalShotCount > PlayerShotHighDensityMidThreshold) return PlayerShotHighDensityMidInterval;
            return ProjectileSnapshotInterval;
        }

        // 实弹面同构：同运行时类型，且实弹上不得出现禁用组件或运动模块覆写。不做整组件集相等比较
        // （prefab 与实例的良性运行时组件差异会误杀正常直线弹）；"多出即拒"只针对本模型要挡的偏离。
        private static bool PlayerShotModelSampleMatchesPrefab(Projectile live, Projectile prefab)
        {
            if (live == null || prefab == null || live.GetType() != prefab.GetType()) return false;
            if (PlayerShotHasForbiddenComponent(live)) return false;
            if (PlayerShotHasOverrideMotion(live)) return false;
            return true;
        }

        private bool PlayerShotModelModuleCharged(NetworkProjectile identity)
        {
            Gun gun = ResolveWireGun(identity.template);
            if (gun == null) return true;   // 解析失败保守拒（走非线性全量路径）
            ProjectileModule module;
            return !TryGunShotModule(gun, identity.module, out module)
                || module == null || module.shootStyle == ProjectileModule.ShootStyle.Charged;
        }

        // 收端：首条记录建模型候选；后续记录做安全门（>=2 个速度一致样本才启用长续算）与退模观察。
        private void UpdateTeammateShotModel(PlayerShot shot, bool existing, float mappedSource)
        {
            if (PlayerShotModel.Legacy || SourceClock.Legacy || shot == null || shot.frame == null) return;
            NetworkProjectile frame = shot.frame;
            if (!existing)
            {
                shot.modelEligible = PlayerShotModelEligible(frame, ResolvePlayerShotPrefab(frame), null);
                shot.modelSamples = 0;
                shot.modelLinear = false;
                shot.modelBounceReanchors = 0;
                shot.modelLastReanchorTime = -10f;
                if (shot.modelEligible) playerShotsState.playerShotModelFramesRendered++;
            }
            else if (shot.modelEligible)
            {
                playerShotsState.playerShotModelCorrectionsApplied++;
            }
            if (!shot.modelEligible) return;
            float vx = frame.velocity.x, vy = frame.velocity.y;
            if (shot.modelSamples == 0)
            {
                shot.model.Seed(mappedSource, frame.position.x, frame.position.y, frame.position.z, vx, vy);
                shot.modelSamples = 1;
                return;
            }
            if (ShotVelocityDeltaExceeded(vx, vy, shot.model.vx, shot.model.vy))
            {
                // 孤立的速度突变（例如撞墙反弹）在有界次数/间隔内按新速度重锚，不永久退模；
                // 连续拐弯或耗尽次数再单向退回 120ms 路径。
                bool canReanchor = shot.modelBounceReanchors < PlayerShotModelMaxBounceReanchors
                    && (mappedSource - shot.modelLastReanchorTime) >= PlayerShotModelMinBounceReanchorInterval
                    && IsFinite(vx) && IsFinite(vy) && (vx * vx + vy * vy) > 0.000001f;
                if (canReanchor)
                {
                    shot.modelBounceReanchors++;
                    shot.modelLastReanchorTime = mappedSource;
                    shot.model.Seed(mappedSource, frame.position.x, frame.position.y, frame.position.z, vx, vy);
                    shot.modelSamples = 1;
                    shot.modelLinear = false;
                    return;
                }
                // 速度持续变化 => 单向退模（此后按 120ms HOLD/外推路径，不再长续算）。
                shot.modelEligible = false;
                shot.modelLinear = false;
                playerShotsState.playerShotModelDemotionsObserved++;
                return;
            }
            shot.model.Seed(mappedSource, frame.position.x, frame.position.y, frame.position.z, vx, vy);
            if (shot.modelSamples < int.MaxValue) shot.modelSamples++;
            if (shot.modelSamples >= 2) shot.modelLinear = true;
        }

        // [shots-model] 有界诊断行（5s 节流；ETGM_PLAYER_SHOT_MODEL_DIAG=1），零逐帧分配。
        private void PlayerShotModelDiagLog()
        {
            if (!PlayerShotModel.Diag) return;
            float now = Time.unscaledTime;
            if (now - playerShotModelDiagAt < 5f) return;
            playerShotModelDiagAt = now;
            LogBoth("[shots-model] role=" + (IsClient ? "client" : "host")
                + " created=" + playerShotModelCreated + " warn=" + playerShotModelWarmups
                + " corr=" + (playerShotModelCorrectionsVisual + playerShotModelCorrectionsAngle + playerShotModelCorrectionsPosition)
                + "(" + playerShotModelCorrectionsVisual + "/" + playerShotModelCorrectionsAngle + "/" + playerShotModelCorrectionsPosition + ")"
                + " keep=" + playerShotModelKeepalives + " demote=" + playerShotModelDemotions
                + " ineligible=" + playerShotModelIneligible
                + " frames=" + playerShotModelFramesSent + " bytes=" + playerShotModelBytesSent
                + " recvFrames=" + playerShotsState.playerShotModelFramesRendered + " recvCorr=" + playerShotsState.playerShotModelCorrectionsApplied
                + " extrap=" + playerShotsState.playerShotModelExtrapFrames + " hold=" + playerShotsState.playerShotModelHoldFrames
                + " recvDemote=" + playerShotsState.playerShotModelDemotionsObserved
                + " scanUs=" + TicksToMicros(playerShotModelScanTicks)
                + " encodeUs=" + TicksToMicros(playerShotModelEncodeTicks));
        }

        private static long TicksToMicros(long ticks)
        {
            if (ticks <= 0) return 0;
            return ticks * 1000000L / System.Diagnostics.Stopwatch.Frequency;
        }
        private void ClearPlayerShotState(bool preservePools = false)
        {
            List<PlayerShot> retired = new List<PlayerShot>(teammateShots.Values);
            playerShotLifetime = new object();
            Array.Clear(casingTriggers, 0, casingTriggers.Length);
            foreach (Projectile projectile in playerShotRangeOverrides)
                if (projectile != null) projectile.SkipDistanceElapsedCheck = false;
            playerShotRangeOverrides.Clear();
            ClearPlayerShotProduction();
            teammateShots.Clear();
            ClearChallengeFriendlyFire();
            playerShotOwners.Clear();
            // #246：会话/owner 变更后源时钟 offset 必须重新播种（前 8 包）。
            for (int i = 0; i < playerShotSourceOffset.Length; i++) playerShotSourceOffset[i].Reset();
            playerShotSourceClock.RevokeLocalLease();
            localPlayerShots.Clear();
            pendingPlayerShotReplays.Clear();
            ClearAllEndedTeammateShots();
            pendingPlayerShotEnds.Clear();
            playerShotsState.loggedEndedLatchIds.Clear();
            playerShotTemplates.Clear();
            unresolvedPlayerShotKeys.Clear();
            shotDropLogSuppressed = 0;
            shotEndArrivalLogs = 0;   // 第 26 轮：`[shots-end]` 读数预算随会话清理复位。
            teammateTrailZoneLogs = 0;   // #280：日志预算随会话复位；累计计数与 truncated 保留。
            playerShotLifecycleCounters.WakeSnapshots();
            playerShotLifecycleCounters.RecordRetiredBatch(retired.Count);
            if (!preservePools)
            {
                foreach (PlayerShot shot in retired) DestroyPlayerShotVisual(shot);
                ClearTeammateShotVisualPool();
                DrainDeferredShotDestroys(0);
                teammateShotPool.Clear();
            }
            else
            {
                foreach (PlayerShot shot in retired) ReleaseTeammateShotToPool(shot);
            }
            ClearPlayerMeshState();
        }

        // Native SpawnProjectile is void: the first argument is a prefab, not the return value.
        // This is the four-argument stock method, with a fresh (ignoresPools=true) result in
        // local 1. Refuse changed IL rather than guessing at any other instantiation or exit.
        public static IEnumerable<CodeInstruction> ObserveInitializedDerivedShot(IEnumerable<CodeInstruction> instructions,
            ILGenerator generator)
        {
            var code = new List<CodeInstruction>(instructions);
            var spawn = AccessTools.Method(typeof(SpawnManager), "SpawnProjectile",
                new[] { typeof(GameObject), typeof(Vector3), typeof(Quaternion), typeof(bool) });
            var childFlag = AccessTools.Field(typeof(Projectile), "SpawnedFromOtherPlayerProjectile");
            var childAccessor = code.Count == 267 ? code[11].operand as MethodInfo : null;
            var owner = AccessTools.PropertySetter(typeof(Projectile), "Owner");
            var shooter = AccessTools.PropertySetter(typeof(Projectile), "Shooter");
            var collide = AccessTools.Method(typeof(PhysicsEngine), "RegisterOverlappingGhostCollisionExceptions",
                new[] { typeof(SpeculativeRigidbody), typeof(int?), typeof(bool) });
            var force = AccessTools.Field(typeof(ProjectileData), "force");
            if (code.Count != 267 || code[0].opcode != OpCodes.Ldarg_1
                || code[7].opcode != OpCodes.Ldc_I4_1 || !code[8].Calls(spawn)
                || code[9].opcode != OpCodes.Stloc_0 || code[10].opcode != OpCodes.Ldloc_0
                || code[11].opcode != OpCodes.Callvirt || childAccessor == null
                || childAccessor.DeclaringType != typeof(GameObject) || childAccessor.Name != "GetComponent"
                || !childAccessor.IsGenericMethod || childAccessor.ReturnType != typeof(Projectile)
                || code[12].opcode != OpCodes.Stloc_1 || code[16].opcode != OpCodes.Ldloc_1
                || code[17].opcode != OpCodes.Ldc_I4_1 || code[18].opcode != OpCodes.Stfld || !Equals(code[18].operand, childFlag)
                || !code[166].Calls(owner) || !code[171].Calls(shooter)
                || code[243].opcode != OpCodes.Stfld || !Equals(code[243].operand, force)
                || !code[265].Calls(collide) || code[266].opcode != OpCodes.Ret)
            {
                if (Instance != null) Instance.LogBoth("SpawnProjModifier.SpawnProjectile IL changed: timely child capture disabled.");
                return code;
            }
            for (int i = 0; i < code.Count; i++)
            {
                // The child local is assigned exactly once, by the native GetComponent.
                if (code[i].blocks.Count != 0 || (i != 266 && code[i].opcode == OpCodes.Ret)
                    || (i != 12 && code[i].opcode == OpCodes.Stloc_1)
                    || ((code[i].opcode == OpCodes.Stloc || code[i].opcode == OpCodes.Stloc_S
                        || code[i].opcode == OpCodes.Ldloca || code[i].opcode == OpCodes.Ldloca_S)
                        && code[i].operand is LocalVariableInfo && ((LocalVariableInfo)code[i].operand).LocalIndex == 1))
                    return code;
            }
            var before = generator.DeclareLocal(typeof(DerivedShotOrigin));
            var enter = AccessTools.Method(typeof(EtgMultiplayerPlugin), "BeginDerivedShotOrigin");
            var finish = AccessTools.Method(typeof(EtgMultiplayerPlugin), "CaptureInitializedDerivedShot");
            var ret = code[266];
            var atReturn = new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(ret);
            code.InsertRange(266, new[] { atReturn, new CodeInstruction(OpCodes.Ldloc, before),
                new CodeInstruction(OpCodes.Ldloc_1), new CodeInstruction(OpCodes.Call, finish) });
            code.InsertRange(0, new[] { new CodeInstruction(OpCodes.Ldarg_0),
                new CodeInstruction(OpCodes.Call, enter), new CodeInstruction(OpCodes.Stloc, before) });
            return code;
        }

        private struct DerivedShotOrigin
        {
            public Projectile parent;
            public PlayerController owner;
            public object lifetime;
        }

        private static DerivedShotOrigin BeginDerivedShotOrigin(SpawnProjModifier modifier)
        {
            var plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !GameManager.HasInstance || modifier == null)
                return default(DerivedShotOrigin);
            Projectile parent = modifier.p;
            PlayerController owner = GameManager.Instance.PrimaryPlayer;
            if (parent == null || owner == null || !ReferenceEquals(parent.Owner, owner)
                || IsShadowPlayer(owner) || IsShadowProjectile(parent) || parent.GetComponent<BeamController>() != null
                || plugin.PlayerShotTrackedByWorld(parent)) return default(DerivedShotOrigin);
            return new DerivedShotOrigin { parent = parent, owner = owner, lifetime = plugin.playerShotLifetime };
        }

        private static void CaptureInitializedDerivedShot(SpawnProjModifier modifier, DerivedShotOrigin origin, Projectile child)
        {
            var plugin = Instance;
            if (origin.parent == null || plugin == null || !plugin.sessionStarted || !GameManager.HasInstance
                || !ReferenceEquals(origin.lifetime, plugin.playerShotLifetime) || modifier == null
                || !ReferenceEquals(modifier.p, origin.parent) || !ReferenceEquals(GameManager.Instance.PrimaryPlayer, origin.owner)
                || !ReferenceEquals(origin.parent.Owner, origin.owner) || IsShadowProjectile(origin.parent)
                || child == null || ReferenceEquals(child, origin.parent) || !child.SpawnedFromOtherPlayerProjectile
                || !ReferenceEquals(child.Owner, origin.owner)
                || !child.enabled || !child.gameObject.activeInHierarchy || child.baseData == null || child.specRigidbody == null
                || IsShadowProjectile(child) || child.GetComponent<BeamController>() != null
                || plugin.localPlayerShots.ContainsKey(child)) return;
            SpeculativeRigidbody parentShooter = origin.parent.Shooter, childShooter = child.Shooter;
            if (!parentShooter || !childShooter || !ReferenceEquals(parentShooter, childShooter)) return;
            // A template, a collection/id, or a nested projectile's geometry does not belong to this child.
            tk2dBaseSprite sprite = PlayerShotSprite(child);
            if (sprite == null || sprite.Collection == null || !ReferenceEquals(sprite.GetComponentInParent<Projectile>(), child)) return;
            Renderer renderer = sprite.renderer;
            if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy
                || !ReferenceEquals(renderer.GetComponentInParent<Projectile>(), child)
                || !PlayerShotRendererHasGeometry(renderer)) return;
            plugin.CaptureLocalPlayerShot(child);
        }
    }
}
