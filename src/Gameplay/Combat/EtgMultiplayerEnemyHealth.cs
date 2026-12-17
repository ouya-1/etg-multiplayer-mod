using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace EtgMultiplayer
{
    // #240「客机完全收不到敌人血量更新」。
    //
    // 实测（11 个测量端，跨端墙钟对齐 ±600ms）：客机 59/59 个 key 的 `combat.health` 全程只有
    // 一个取值且等于满血；主机每轮有 6-27 个 key 递减。最干净的一条：clean5 第 71 采样 A（主机）
    // `key=33 health=6/90`（一路 90→72→48→42→24→6），B（客机）同一采样 `key=33 health=90/90`。
    //
    // 根因（三条都已排除，见 §报告）：
    //   ① 客机复制体的 health/maxHealth **来自 prefab**：`HandleEnemySpawn` 只 `Instantiate` 模板
    //      （`src/EtgMultiplayerMod.cs:2338`）再把除精灵外的所有 MonoBehaviour 关掉
    //      （`src/EtgMultiplayerMod.cs:2372-2390`），原生 `AIActor.Awake`（`decompiled/AIActor.cs:903-917`）
    //      与 `HealthHaver.Awake`（`decompiled/HealthHaver.cs:385-410`）在 Instantiate 里已经把
    //      `maximumHealth` 按**本端**的 `BaseLevelHealthModifier` 乘过一次、`currentHealth` 置成满值。
    //      产品侧此后**从不**写这两个字段（全仓 `SetHealthMaximum`/`ForceSetCurrentHealth` 只有
    //      Boss 血条帧那一处：`src/EtgMultiplayerBosses.cs:426-427`）。
    //   ② 主机**从不发送**普通敌人的血量：`EnemyState`（`src/EtgMultiplayerMod.cs:684-737`）与
    //      `EnemySample`（`:742-763`）都没有血量字段，`MsgEnemySnap` 的 16 字节记录（`:3356-3432`）、
    //      `MsgEnemySpawn`（`src/EtgMultiplayerWorld.cs:779-790`）、`MsgEnemyStatus` 的 8 字节记录
    //      （`src/EtgMultiplayerEnemyStatus.cs:25`）里也都没有。唯一带血量的是 Boss 帧
    //      `MsgBossState`，而它只覆盖 `HasHealthBar` 的敌人、且只在客户端与 Boss 同房时落写。
    //   ③ 客机自己也不会改：镜像上的任何伤害都在 `BeforeEnemyDamage` 被整包拦下并转成上行请求
    //      （`src/EtgMultiplayerCombat.cs:400-411` 的 `return false`），本端 AI 全关（见①）⇒
    //      没有第二条能改变这个值的路径。
    //   按 guid 定位这件事在旧实现里**不存在**（全仓没有以 guid 为键写血量/状态的代码），本文件也
    //   坚持用实例级线上 id：`enemyStates` 的 key 就是客户端那具 `EtgmEnemy_<key>` 的数字。
    //
    // 本文件只做"镜像"：主机读自己的 `HealthHaver`，接收端用**同一个原生入口**把数值写到同一具
    // 复制体上。不跑 `ApplyDamage`、不跑 `Die`、不碰伤害判定与权威模型，血量的含义一字不改。
    public partial class EtgMultiplayerPlugin
    {
        // 变化采样间隔：与敌人姿态通道同频（10 Hz），这样"主机掉血"到"客机掉血"的时延 ≤ 一帧 + RTT。
        private const float EnemyHealthSampleInterval = 0.1f;
        // 全量重放间隔：纠偏（本端第二处写上限的地方只有 Jam 重放）与补发（迟到端/丢包）。
        private const float EnemyHealthSnapshotInterval = 1f;
        // 诊断日志：每个 key 每秒最多一行（任务要求的有界口径）。
        private const float EnemyHealthLogSeconds = 1f;
        private const float EnemyHealthPendingSeconds = 6f;
        private const int EnemyHealthPendingMax = 128;
        private const int EnemyHealthHostLogCap = 64;
        private const int EnemyHealthClientLogCap = 6000;

        // 主机侧"这一具上次发出去的值"（变化检测 + 逐实体序号的真源）。
        private sealed class EnemyHealthLast
        {
            public float current;
            public float max;
            public uint seq;
        }

        // 定义还没到就收到的读数（新生成实体的定义比血量晚一个往返）：先存，建出镜像再落。
        private sealed class PendingEnemyHealth
        {
            public float current;
            public float max;
            public uint seq;
            public byte mode;
            public float until;
        }

        // 组包缓冲：三条通道（spawn/delta/snapshot）各自一份，容量随敌人数量增长一次后复用。
        private sealed class EnemyHealthBatch
        {
            public readonly List<ushort> ids = new List<ushort>();
            public readonly List<float> current = new List<float>();
            public readonly List<float> max = new List<float>();
            public readonly List<uint> seq = new List<uint>();
            public int Count { get { return ids.Count; } }
            public void Clear()
            {
                ids.Clear();
                current.Clear();
                max.Clear();
                seq.Clear();
            }
            public void Add(int id, float currentHealth, float maxHealth, uint sequence)
            {
                ids.Add((ushort)id);
                current.Add(currentHealth);
                max.Add(maxHealth);
                seq.Add(sequence);
            }
        }

        private sealed class EnemyHealthState
        {
            public readonly Dictionary<int, EnemyHealthLast> enemyHealthSent =
                new Dictionary<int, EnemyHealthLast>();
            public readonly EnemyHealthBatch enemyHealthSpawnBatch = new EnemyHealthBatch();
            public readonly EnemyHealthBatch enemyHealthDeltaBatch = new EnemyHealthBatch();
            public readonly EnemyHealthBatch enemyHealthSnapshotBatch = new EnemyHealthBatch();
            // 接收端：这一具最后一次被主机读数覆盖到的值（Jam 重放改过上限之后按它写回去）。
            public readonly Dictionary<int, EnemyHealthLast> enemyHealthMirrored =
                new Dictionary<int, EnemyHealthLast>();
            public readonly Dictionary<int, uint> enemyHealthSeqSeen = new Dictionary<int, uint>();
            public readonly Dictionary<int, PendingEnemyHealth> enemyHealthPending =
                new Dictionary<int, PendingEnemyHealth>();
            public readonly List<int> enemyHealthScratchIds = new List<int>();
            public readonly List<int> enemyHealthPendingScratch = new List<int>();
            public readonly Dictionary<int, float> enemyHealthLogAt = new Dictionary<int, float>();
            public readonly HashSet<int> enemyHealthLoggedOnce = new HashSet<int>();
            public float enemyHealthTimer;
            public float enemyHealthSnapshotTimer;
            public float enemyHealthPendingTimer;
            public long enemyHealthSentRecords, enemyHealthSpawnRecords, enemyHealthDeltaRecords,
                enemyHealthSnapshotRecords;
            public long enemyHealthReceived, enemyHealthApplied, enemyHealthStale, enemyHealthMissing,
                enemyHealthFailed;
            public long enemyHealthDeferred, enemyHealthDeferredApplied, enemyHealthDeferredExpired;
            public long enemyHealthLogLines, enemyHealthHostLogs, enemyHealthReapplied;
            public bool enemyHealthLogCapLogged;
        }

        private readonly EnemyHealthState enemyHealthState = new EnemyHealthState();

        private static string EnemyHealthNumber(float value)
        {
            return value.ToString("0.##", CultureInfo.InvariantCulture);
        }

        private void LogEnemyHealthHost(int id, EnemyHealthLast state)
        {
            if (!verboseLogs) return;
            if (enemyHealthState.enemyHealthHostLogs >= EnemyHealthHostLogCap) return;
            enemyHealthState.enemyHealthHostLogs++;
            // 权威端这一行是"真的发过"的凭据：host 与 local 是同一次读数（本端就是权威端）。
            LogBoth("ENEMY-HEALTH key=" + id
                + " host=" + EnemyHealthNumber(state.current)
                + " local=" + EnemyHealthNumber(state.current)
                + " max=" + EnemyHealthNumber(state.max)
                + " src=spawn");
        }

        private void LogEnemyHealthClient(int id, byte mode, float host, HealthHaver health)
        {
            if (!verboseLogs) return;
            float now = Time.unscaledTime;
            float last;
            if (enemyHealthState.enemyHealthLogAt.TryGetValue(id, out last) && now - last < EnemyHealthLogSeconds) return;
            if (enemyHealthState.enemyHealthLogLines >= EnemyHealthClientLogCap)
            {
                if (!enemyHealthState.enemyHealthLogCapLogged)
                {
                    enemyHealthState.enemyHealthLogCapLogged = true;
                    LogBoth("ENEMY-HEALTH log cap reached (" + EnemyHealthClientLogCap + " lines)");
                }
                return;
            }
            enemyHealthState.enemyHealthLogAt[id] = now;
            enemyHealthState.enemyHealthLogLines++;
            // host = 主机读数，local = 本端写完之后的 `GetCurrentHealth()`，max = 本端写完之后的
            // `GetMaxHealth()`。三者一起看：host==local 且 max 等于主机上限 ⇒ 这一具真的跟上了。
            LogBoth("ENEMY-HEALTH key=" + id
                + " host=" + EnemyHealthNumber(host)
                + " local=" + EnemyHealthNumber(health.GetCurrentHealth())
                + " max=" + EnemyHealthNumber(health.GetMaxHealth())
                + " src=" + EnemyHealthWire.ModeName(mode));
        }

        // 主机：每拍读自己的 `HealthHaver`，只把**变了**的（delta）、**第一次见到的**（spawn）和
        // 每秒一次的**全量**（snapshot）发出去。会话没开时 `BroadcastWorldPacket` 返回 false，
        // 这一拍就不记账，下一拍重试（否则"以为发过"会让新实体永远拿不到首值）。
        private void TickEnemyHealth(float dt)
        {
            enemyHealthState.enemyHealthTimer += dt;
            enemyHealthState.enemyHealthSnapshotTimer += dt;
            bool snapshot = enemyHealthState.enemyHealthSnapshotTimer >= EnemyHealthSnapshotInterval;
            if (!snapshot && enemyHealthState.enemyHealthTimer < EnemyHealthSampleInterval) return;
            enemyHealthState.enemyHealthTimer = 0f;
            if (snapshot) enemyHealthState.enemyHealthSnapshotTimer = 0f;
            if (enemyStates.Count == 0)
            {
                if (enemyHealthState.enemyHealthSent.Count > 0) enemyHealthState.enemyHealthSent.Clear();
                return;
            }
            PruneEnemyHealthSent();
            foreach (KeyValuePair<int, EnemyState> kv in enemyStates)
            {
                EnemyState state = kv.Value;
                if (state == null) continue;
                AIActor actor = state.actor;
                if (actor == null) continue;
                if (sessionStarted && state.floor != hostFloorCounter) continue;
                HealthHaver health = actor.healthHaver;
                if (health == null) continue;   // 雕像等没有 HealthHaver 的条目：没有值可镜像
                float current = health.GetCurrentHealth();
                float max = health.GetMaxHealth();
                if (!EnemyHealthWire.Finite(current) || !EnemyHealthWire.Finite(max)) continue;
                if (current < 0f || max < 0f) continue;
                EnemyHealthLast last;
                bool known = enemyHealthState.enemyHealthSent.TryGetValue(kv.Key, out last);
                if (!known)
                {
                    enemyHealthState.enemyHealthSpawnBatch.Add(kv.Key, current, max, 1u);
                }
                else if (last.current != current || last.max != max)
                {
                    enemyHealthState.enemyHealthDeltaBatch.Add(kv.Key, current, max, last.seq + 1u);
                }
                else if (snapshot)
                {
                    enemyHealthState.enemyHealthSnapshotBatch.Add(kv.Key, current, max, last.seq + 1u);
                }
            }
            FlushEnemyHealth(EnemyHealthWire.ModeSpawn, enemyHealthState.enemyHealthSpawnBatch);
            FlushEnemyHealth(EnemyHealthWire.ModeDelta, enemyHealthState.enemyHealthDeltaBatch);
            FlushEnemyHealth(EnemyHealthWire.ModeSnapshot, enemyHealthState.enemyHealthSnapshotBatch);
        }

        private void FlushEnemyHealth(byte mode, EnemyHealthBatch batch)
        {
            int total = batch.Count;
            if (total == 0) return;
            int sent = 0;
            for (int start = 0; start < total; start += EnemyHealthWire.MaxRecords)
            {
                int count = Math.Min(EnemyHealthWire.MaxRecords, total - start);
                byte[] packet = EnemyHealthWire.Build(mode, ProtocolRevision, batch.ids, batch.current,
                    batch.max, batch.seq, start, count);
                if (packet == null) break;
                if (!BroadcastWorldPacket(packet)) break;   // 会话未开：不留账，下一拍重来
                for (int i = 0; i < count; i++)
                {
                    int id = batch.ids[start + i];
                    EnemyHealthLast state;
                    if (!enemyHealthState.enemyHealthSent.TryGetValue(id, out state))
                    {
                        state = new EnemyHealthLast();
                        enemyHealthState.enemyHealthSent[id] = state;
                    }
                    state.current = batch.current[start + i];
                    state.max = batch.max[start + i];
                    state.seq = batch.seq[start + i];
                    if (mode == EnemyHealthWire.ModeSpawn) LogEnemyHealthHost(id, state);
                }
                sent += count;
            }
            if (mode == EnemyHealthWire.ModeSpawn) enemyHealthState.enemyHealthSpawnRecords += sent;
            else if (mode == EnemyHealthWire.ModeDelta) enemyHealthState.enemyHealthDeltaRecords += sent;
            else enemyHealthState.enemyHealthSnapshotRecords += sent;
            enemyHealthState.enemyHealthSentRecords += sent;
            batch.Clear();
        }

        // 敌人退场（`enemyStates` 里没有这个 id）之后，"上次发过的值"就没有意义了。
        // 只在表显著大于当前敌人数时扫一次，稳态零成本。
        private void PruneEnemyHealthSent()
        {
            if (enemyHealthState.enemyHealthSent.Count <= enemyStates.Count + 16) return;
            enemyHealthState.enemyHealthScratchIds.Clear();
            foreach (KeyValuePair<int, EnemyHealthLast> kv in enemyHealthState.enemyHealthSent)
                if (!enemyStates.ContainsKey(kv.Key)) enemyHealthState.enemyHealthScratchIds.Add(kv.Key);
            for (int i = 0; i < enemyHealthState.enemyHealthScratchIds.Count; i++) enemyHealthState.enemyHealthSent.Remove(enemyHealthState.enemyHealthScratchIds[i]);
            enemyHealthState.enemyHealthScratchIds.Clear();
        }

        private void PruneEnemyHealthClientMaps()
        {
            enemyHealthState.enemyHealthScratchIds.Clear();
            foreach (KeyValuePair<int, uint> kv in enemyHealthState.enemyHealthSeqSeen)
                if (!enemyStates.ContainsKey(kv.Key)) enemyHealthState.enemyHealthScratchIds.Add(kv.Key);
            for (int i = 0; i < enemyHealthState.enemyHealthScratchIds.Count; i++) enemyHealthState.enemyHealthSeqSeen.Remove(enemyHealthState.enemyHealthScratchIds[i]);
            enemyHealthState.enemyHealthScratchIds.Clear();
            foreach (KeyValuePair<int, EnemyHealthLast> kv in enemyHealthState.enemyHealthMirrored)
                if (!enemyStates.ContainsKey(kv.Key)) enemyHealthState.enemyHealthScratchIds.Add(kv.Key);
            for (int i = 0; i < enemyHealthState.enemyHealthScratchIds.Count; i++) enemyHealthState.enemyHealthMirrored.Remove(enemyHealthState.enemyHealthScratchIds[i]);
            enemyHealthState.enemyHealthScratchIds.Clear();
            foreach (KeyValuePair<int, float> kv in enemyHealthState.enemyHealthLogAt)
                if (!enemyStates.ContainsKey(kv.Key)) enemyHealthState.enemyHealthScratchIds.Add(kv.Key);
            for (int i = 0; i < enemyHealthState.enemyHealthScratchIds.Count; i++) enemyHealthState.enemyHealthLogAt.Remove(enemyHealthState.enemyHealthScratchIds[i]);
            enemyHealthState.enemyHealthScratchIds.Clear();
        }

        // 接收端：按**实例级线上 id**落写。找不到这一具（定义还没到）就先存起来。
        private void HandleEnemyHealth(byte[] data)
        {
            if (!IsClient) return;
            if (!EnemyHealthWire.Validate(data, ProtocolRevision)) return;
            byte mode = data[5];
            int count = data[6];
            for (int i = 0; i < count; i++)
            {
                ushort rawId;
                float current, max;
                uint seq;
                if (!EnemyHealthWire.ReadRecord(data, i, out rawId, out current, out max, out seq)) continue;
                int id = rawId;
                enemyHealthState.enemyHealthReceived++;
                EnemyState state;
                AIActor actor = null;
                if (enemyStates.TryGetValue(id, out state) && state != null) actor = state.actor;
                if (actor == null)
                {
                    DeferEnemyHealth(id, mode, current, max, seq);
                    continue;
                }
                if (actor.healthHaver == null)
                {
                    enemyHealthState.enemyHealthMissing++;
                    continue;
                }
                ApplyEnemyHealth(id, actor, mode, current, max, seq);
            }
        }

        private void DeferEnemyHealth(int id, byte mode, float current, float max, uint seq)
        {
            PendingEnemyHealth existing;
            if (enemyHealthState.enemyHealthPending.TryGetValue(id, out existing)
                && !IsEnemySampleNewer(seq, existing.seq)) return;
            if (!enemyHealthState.enemyHealthPending.ContainsKey(id) && enemyHealthState.enemyHealthPending.Count >= EnemyHealthPendingMax)
            {
                enemyHealthState.enemyHealthDeferredExpired++;
                return;
            }
            PendingEnemyHealth pending = new PendingEnemyHealth();
            pending.current = current;
            pending.max = max;
            pending.seq = seq;
            pending.mode = mode;
            pending.until = Time.unscaledTime + EnemyHealthPendingSeconds;
            enemyHealthState.enemyHealthPending[id] = pending;
            enemyHealthState.enemyHealthDeferred++;
        }

        // `HandleEnemySpawn` 建出镜像之后立刻调用：把等着的那条读数落上去（通常就是 src=spawn 那条）。
        private void ApplyPendingEnemyHealth(int id, AIActor actor)
        {
            if (actor == null) return;
            PendingEnemyHealth pending;
            if (!enemyHealthState.enemyHealthPending.TryGetValue(id, out pending)) return;
            enemyHealthState.enemyHealthPending.Remove(id);
            if (Time.unscaledTime >= pending.until)
            {
                enemyHealthState.enemyHealthDeferredExpired++;
                return;
            }
            if (actor.healthHaver == null)
            {
                enemyHealthState.enemyHealthMissing++;
                return;
            }
            ApplyEnemyHealth(id, actor, pending.mode, pending.current, pending.max, pending.seq);
            enemyHealthState.enemyHealthDeferredApplied++;
        }

        private void TickPendingEnemyHealth(float dt)
        {
            enemyHealthState.enemyHealthPendingTimer += dt;
            if (enemyHealthState.enemyHealthPendingTimer < 0.5f) return;
            enemyHealthState.enemyHealthPendingTimer = 0f;
            if (enemyHealthState.enemyHealthPending.Count > 0)
            {
                enemyHealthState.enemyHealthPendingScratch.Clear();
                foreach (KeyValuePair<int, PendingEnemyHealth> kv in enemyHealthState.enemyHealthPending)
                    if (Time.unscaledTime >= kv.Value.until) enemyHealthState.enemyHealthPendingScratch.Add(kv.Key);
                for (int i = 0; i < enemyHealthState.enemyHealthPendingScratch.Count; i++)
                {
                    enemyHealthState.enemyHealthPending.Remove(enemyHealthState.enemyHealthPendingScratch[i]);
                    enemyHealthState.enemyHealthDeferredExpired++;
                }
            }
            if (enemyHealthState.enemyHealthSeqSeen.Count > enemyStates.Count + 32
                || enemyHealthState.enemyHealthMirrored.Count > enemyStates.Count + 32
                || enemyHealthState.enemyHealthLogAt.Count > enemyStates.Count + 32)
                PruneEnemyHealthClientMaps();
        }

        // 同一个原生入口（`EtgMultiplayerBosses.cs:426-427`）：**先上限、再当前值**。
        // `ForceSetCurrentHealth` 会按 `GetMaxHealth()` 钳制（`decompiled/HealthHaver.cs:360-368`），
        // 顺序反了会被旧上限截断。两者都只改数值：不跑 `ApplyDamage`/`Die`，不产生伤害、
        // 不产生死亡判定，也不改动任何权威规则。
        private bool WriteEnemyHealth(HealthHaver health, float current, float max, int id)
        {
            if (health == null) return false;
            try
            {
                if (health.GetMaxHealth() != max) health.SetHealthMaximum(max);
                if (health.GetCurrentHealth() != current) health.ForceSetCurrentHealth(current);
                return true;
            }
            catch (Exception e)
            {
                enemyHealthState.enemyHealthFailed++;
                if (enemyHealthState.enemyHealthFailed <= 4)
                    LogBoth("enemy health write failed key=" + id + ": " + e.Message);
                return false;
            }
        }

        private void ApplyEnemyHealth(int id, AIActor actor, byte mode, float current, float max, uint seq)
        {
            if (actor == null) return;
            HealthHaver health = actor.healthHaver;
            if (health == null)
            {
                enemyHealthState.enemyHealthMissing++;
                return;
            }
            uint seen;
            if (enemyHealthState.enemyHealthSeqSeen.TryGetValue(id, out seen) && !IsEnemySampleNewer(seq, seen))
            {
                enemyHealthState.enemyHealthStale++;
                return;
            }
            if (!EnemyHealthWire.Finite(current) || !EnemyHealthWire.Finite(max)
                || current < 0f || max < 0f)
            {
                enemyHealthState.enemyHealthFailed++;
                return;
            }
            float beforeCurrent = health.GetCurrentHealth();
            float beforeMax = health.GetMaxHealth();
            if (!WriteEnemyHealth(health, current, max, id)) return;
            enemyHealthState.enemyHealthSeqSeen[id] = seq;
            EnemyHealthLast mirror;
            if (!enemyHealthState.enemyHealthMirrored.TryGetValue(id, out mirror))
            {
                mirror = new EnemyHealthLast();
                enemyHealthState.enemyHealthMirrored[id] = mirror;
            }
            mirror.current = current;
            mirror.max = max;
            mirror.seq = seq;
            enemyHealthState.enemyHealthApplied++;
            bool changed = beforeCurrent != current || beforeMax != max;
            // 每个 key 第一次拿到主机读数时也记一行（否则"这一具根本没有读数"和"读数没变"分不开）。
            bool first = enemyHealthState.enemyHealthLoggedOnce.Add(id);
            if (!changed && !first) return;
            LogEnemyHealthClient(id, mode, current, health);
        }

        // 本端还有第二处会改敌人的**上限**：Jammed 重放里的 `AIActor.BecomeBlackPhantom`
        // （`src/EtgMultiplayerJammed.cs:882` → `decompiled/AIActor.cs:1931`，按百分比抬血上限）。
        // 它若比主机的读数先落地，复制体上限会被再乘一次。重放完立刻把主机读数写回去，
        // 于是"客机看到的血量"永远等于主机，而不是"主机读数 × 本地 Jam 倍率"。
        private void ReapplyEnemyHealthMirror(int id, AIActor actor)
        {
            if (actor == null) return;
            EnemyHealthLast mirror;
            if (!enemyHealthState.enemyHealthMirrored.TryGetValue(id, out mirror)) return;
            if (WriteEnemyHealth(actor.healthHaver, mirror.current, mirror.max, id)) enemyHealthState.enemyHealthReapplied++;
        }

        // 楼层/会话级清理：与 `ResetEnemyStatusState` 同一处调用（`src/EtgMultiplayerMod.cs:4035`）。
        // 累计计数器保留（诊断要跨层读），逐实体的表全部清掉（id 空间按层重开）。
        private void ResetEnemyHealthState()
        {
            enemyHealthState.enemyHealthSent.Clear();
            enemyHealthState.enemyHealthSpawnBatch.Clear();
            enemyHealthState.enemyHealthDeltaBatch.Clear();
            enemyHealthState.enemyHealthSnapshotBatch.Clear();
            enemyHealthState.enemyHealthMirrored.Clear();
            enemyHealthState.enemyHealthSeqSeen.Clear();
            enemyHealthState.enemyHealthPending.Clear();
            enemyHealthState.enemyHealthPendingScratch.Clear();
            enemyHealthState.enemyHealthScratchIds.Clear();
            enemyHealthState.enemyHealthLogAt.Clear();
            enemyHealthState.enemyHealthLoggedOnce.Clear();
            enemyHealthState.enemyHealthTimer = 0f;
            enemyHealthState.enemyHealthSnapshotTimer = 0f;
            enemyHealthState.enemyHealthPendingTimer = 0f;
        }

        private string DescribeEnemyHealth()
        {
            return "ehealth[tx=" + enemyHealthState.enemyHealthSentRecords
                + ":spawn" + enemyHealthState.enemyHealthSpawnRecords
                + ":delta" + enemyHealthState.enemyHealthDeltaRecords
                + ":snap" + enemyHealthState.enemyHealthSnapshotRecords
                + ":rx" + enemyHealthState.enemyHealthReceived
                + ":app" + enemyHealthState.enemyHealthApplied
                + ":re" + enemyHealthState.enemyHealthReapplied
                + ":stale" + enemyHealthState.enemyHealthStale
                + ":miss" + enemyHealthState.enemyHealthMissing
                + ":fail" + enemyHealthState.enemyHealthFailed
                + ":pend" + enemyHealthState.enemyHealthPending.Count
                + ":defer" + enemyHealthState.enemyHealthDeferred + "/" + enemyHealthState.enemyHealthDeferredApplied
                + "/" + enemyHealthState.enemyHealthDeferredExpired
                + ":log" + enemyHealthState.enemyHealthLogLines + "]";
        }
    }
}
