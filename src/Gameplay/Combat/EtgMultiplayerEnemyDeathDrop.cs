using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    // #370「死亡头盔脱落与碎片」的通用一半：主机把原生 OnPreDeath 真的甩出来的附属物作为**事实**
    // 发给客机，客机用自己的同一具 prefab 重放同样的原生调用。
    //
    // 只收两类来源（真源就是这两个组件的原生方法，见 decompiled/）：
    //   1. HelmetController.OnPreDeath(Vector2)（decompiled/HelmetController.cs:20-31）：
    //      SpawnDebris(helmetEffect, specRigidbody.UnitTopLeft) + Trigger(dir.normalized * helmetForce, 1f)。
    //   2. ExplosionDebrisLauncher.Launch / Launch(Vector2)（decompiled/ExplosionDebrisLauncher.cs:110-178）：
    //      该组件自己 debrisSources 里的预制体，位置是组件 transform.position。
    // 碎片簇（SpawnShardsOnDeath）不走这条通道，沿用 #205 的 0x1B，不重复实现。
    //
    // 客机侧：helmetEffect / debrisSources 都从**本端**同一 prefab 上取，线上只传 kind+index，
    // 不传预制体/对象引用。索引在两端按同一枚举顺序算出（层级顺序 + 数组顺序），对不上就计 missing，
    // 绝不「取第一个凑数」。
    public partial class EtgMultiplayerPlugin
    {
        // 逐次死亡有界：每具身体最多 8 个附属物、单包 8 条、待重放 128 条、TTL 6 s。
        private const float DeathDropPendingTtl = 6f;

        private sealed class EnemyDeathDropState
        {
            public readonly List<EnemyDeathDropWire.Record> deathDropBatch = new List<EnemyDeathDropWire.Record>();
            public readonly List<EnemyDeathDropWire.Record> deathDropPending = new List<EnemyDeathDropWire.Record>();
            public readonly List<float> deathDropPendingAt = new List<float>();
            public long deathDropCaptured, deathDropSent, deathDropReceived, deathDropReplayed;
            // #318: bone records are counted on their own so the window line can show them arriving on the
            // client instead of hiding them inside the shared totals.
            public long deathDropBonesCaptured, deathDropBonesReplayed, deathDropBonesMissing;
            // One-shot diagnosis of the bone path: without it a silent skip (no tracked id, no matching
            // prefab, depth already held) looks exactly like "the native code never ran".
            public bool deathDropBonesProbeLogged;
            public int deathDropLogLines;
            public bool deathDropHookLogged;
            public int deathDropTraceLines;
            public long deathDropLoggedRecv = -1, deathDropLoggedReplay = -1, deathDropLoggedMissing = -1;
            public long deathDropLoggedDropped, deathDropLoggedInvalid;
            public long deathDropLoggedShardRecv = -1, deathDropLoggedShardReplay = -1;
            public long deathDropLoggedShardDropped, deathDropLoggedShardInvalid;
            public int deathDropClientLogFrame;
        }

        private readonly EnemyDeathDropState enemyDeathDropState = new EnemyDeathDropState();
        private readonly HashSet<int> deathDropBeforeIds = new HashSet<int>();
        private int deathDropCaptureDepth;
        private long deathDropMissing, deathDropDropped, deathDropInvalid;
        // The Dragun bone coroutine reaches `SpawnBones` 9.3 s after the killing blow
        // (decompiled/DraGunDeathController.cs: 0.3 + heart_burst + 3 + 1.5 + 0.75 + 0.75), by which
        // time #368's 8 s dying-body entry has expired and `enemyStates` has long dropped the body.
        // This map is registered at the same death sweep and lives long enough to cover the longest
        // staged death the game ships. Values are wire ids, so 0 is a live enemy, not a sentinel.
        private const float DeathDropDeathIdSeconds = 30f;
        private const int DeathDropDeathIdMax = 512;
        private readonly Dictionary<int, ushort> deathDropDeathIds = new Dictionary<int, ushort>();
        private readonly Dictionary<int, float> deathDropDeathIdAt = new Dictionary<int, float>();
        private readonly List<int> deathDropDeathIdStale = new List<int>();
        // #370 逐项判据的只读证据出口：`ETGM_DEATH_DROP_TRACE=1` 时每条事实打一行
        // 「哪一具 / 哪一类附属物 / 索引 / 同机毫秒」。默认关闭，不改变捕获、发送与重放行为；
        // 主机的行是「原生 OnPreDeath 真的甩出来了」，客机的行是「这一条被真的重放/没被重放」。
        private static int deathDropTraceMode = -1;

        private bool CanTraceDeathDrop()
        {
            if (deathDropTraceMode < 0)
            {
                string value = null;
                try { value = Environment.GetEnvironmentVariable("ETGM_DEATH_DROP_TRACE"); }
                catch (Exception) { value = null; }
                deathDropTraceMode = value == "1" ? 1 : 0;
            }
            return deathDropTraceMode == 1 && enemyDeathDropState.deathDropTraceLines < 4096;
        }

        private void DeathDropTrace(string line)
        {
            enemyDeathDropState.deathDropTraceLines++;
            LogBoth("[death-drop] " + line);
        }

        // 与碎片通道同一把尺子（系统启动毫秒数）：两端同一台机器上可直接相减。
        private static uint DeathDropClock() { return unchecked((uint)Environment.TickCount); }

        private static string DeathDropKindName(byte kind)
        {
            return kind == EnemyDeathDropWire.KindHelmet ? "helmet"
                : kind == EnemyDeathDropWire.KindSpawnBones ? "bones" : "debris";
        }

        private string DeathDropGuidFor(ushort id)
        {
            EnemyState state;
            if (enemyStates.TryGetValue(id, out state) && state != null
                && !String.IsNullOrEmpty(state.guid)) return state.guid;
            string guid = DeadEnemyGuid(id);
            return String.IsNullOrEmpty(guid) ? "-" : guid;
        }

        private static void InstallEnemyDeathDropHooks(Harmony harmony)
        {
            MethodInfo helmet = AccessTools.Method(typeof(HelmetController), "OnPreDeath",
                new[] { typeof(Vector2) });
            if (helmet != null)
                harmony.Patch(helmet, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "HelmetDropPrefix"));
            // Launch(Vector2) 是 OnPreDeath 路径；无参 Launch() 是另外两个触发点（OnDeath / 动画事件），
            // 一并装，宿主判据在方法体里（只抓真的产生的 debris，不改变原生行为）。
            MethodInfo launchNormal = AccessTools.Method(typeof(ExplosionDebrisLauncher), "Launch",
                new[] { typeof(Vector2) });
            MethodInfo launchBurst = AccessTools.Method(typeof(ExplosionDebrisLauncher), "Launch", Type.EmptyTypes);
            foreach (MethodInfo target in new[] { launchNormal, launchBurst })
            {
                if (target == null) continue;
                harmony.Patch(target,
                    prefix: new HarmonyMethod(typeof(DeathDropScope), "LauncherPrefix"),
                    postfix: new HarmonyMethod(typeof(DeathDropScope), "LauncherPostfix"),
                    finalizer: new HarmonyMethod(typeof(DeathDropScope), "Finalizer"));
            }
            // #318/dragun-spawnbones-debris：Dragun 的骨屑**不经过** ExplosionDebrisLauncher，
            // `DraGunDeathController.SpawnBones`（decompiled/DraGunDeathController.cs:183-213）自己
            // `SpawnManager.SpawnVFX(bonePrefab, ...)` + `GetOrAddComponent<DebrisObject>()` + `Trigger`。
            // 这两个方法都是 private，前缀只记差集基线，后缀按同一套"真的产生了 debris"的判据取出来。
            foreach (Type deathController in new[] { typeof(DraGunDeathController),
                typeof(AdvancedDraGunDeathController) })
            {
                MethodInfo bones = AccessTools.Method(deathController, "SpawnBones");
                if (bones == null) continue;
                harmony.Patch(bones,
                    prefix: new HarmonyMethod(typeof(DeathDropScope), "BonesPrefix"),
                    postfix: new HarmonyMethod(typeof(DeathDropScope), "BonesPostfix"),
                    finalizer: new HarmonyMethod(typeof(DeathDropScope), "Finalizer"));
            }
            if (helmet == null && launchNormal == null && launchBurst == null)
                throw new MissingMemberException("Enemy death drop targets");
            deathDropHooksReady = true;
        }

        private static bool deathDropHooksReady;

        // ---- 主机侧 --------------------------------------------------------------------------

        public static void HelmetDropPrefix(HelmetController __instance, Vector2 __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.hosting || !deathDropHooksReady || __instance == null) return;
            plugin.CaptureHelmetDrop(__instance, __0);
        }

        private void CaptureHelmetDrop(HelmetController helmet, Vector2 finalDamageDirection)
        {
            try
            {
                AIActor actor = null;
                try { actor = helmet.aiActor; } catch (Exception) { actor = null; }
                if (actor == null || actor.gameObject == null) return;
                // 原生条件：正在坠落的身体不脱盔（HelmetController.OnPreDeath 的 !IsFalling）。
                bool falling = false;
                try { falling = actor.IsFalling; } catch (Exception) { falling = false; }
                if (falling) return;
                if (helmet.helmetEffect == null) return;
                int id = EnemyIdForActor(actor);
                // 敌人 id 从 0 开始分配，0 是线上合法 id（见 EntityIdAllocator 注释）；只有 -1（查不到）算无效。
                if (id < 0 || id > UInt16.MaxValue) return;
                int helmetIndex = HelmetIndexFor(actor, helmet);
                if (helmetIndex < 0) return;
                Vector2 position = helmet.specRigidbody != null
                    ? helmet.specRigidbody.UnitTopLeft
                    : (Vector2)actor.transform.position;
                Vector2 force = finalDamageDirection.normalized * helmet.helmetForce;
                EnemyDeathDropWire.Record record = new EnemyDeathDropWire.Record();
                record.id = (ushort)id;
                record.kind = EnemyDeathDropWire.KindHelmet;
                record.index = (byte)Mathf.Clamp(helmetIndex, 0, 255);
                record.nameHash = EnemyDeathDropWire.NameHash(helmet.helmetEffect.name);
                record.forceX = EnemyDeathDropWire.QuantizeForce(force.x);
                record.forceY = EnemyDeathDropWire.QuantizeForce(force.y);
                record.spawnX = EnemyDeathDropWire.QuantizeSpawn(position.x);
                record.spawnY = EnemyDeathDropWire.QuantizeSpawn(position.y);
                record.height = EnemyDeathDropWire.QuantizeHeight(1f);
                record.spin = EnemyDeathDropWire.QuantizeSpin(1f);
                record.hostFrame = (uint)Time.frameCount;
                record.hostUtcMs = (uint)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0,
                    DateTimeKind.Utc)).TotalMilliseconds;
                CaptureDeathDrop(record);
                LogDeathDropOnce("helmet");
            }
            catch (Exception error)
            {
                deathDropDropped++;
                LogBoth("death-drop helmet capture failed: " + error.Message);
            }
        }

        // ExplosionDebrisLauncher.Launch 的前缀只记差集基线，后缀把这两次调用真的产生的 debris 取出来。
        private static class DeathDropScope
        {
            public static void LauncherPrefix(ExplosionDebrisLauncher __instance, out EtgMultiplayerPlugin __state)
            {
                __state = null;
                EtgMultiplayerPlugin plugin = Instance;
                if (plugin == null || !plugin.hosting || !deathDropHooksReady || __instance == null) return;
                if (plugin.CanTraceDeathDrop())
                    plugin.DeathDropTrace("launch-enter component=" + __instance.gameObject.name
                        + " hframe=" + Time.frameCount + " tc=" + DeathDropClock());
                __state = plugin;
                plugin.BeginDebrisCapture();
            }

            public static void LauncherPostfix(ExplosionDebrisLauncher __instance, ref EtgMultiplayerPlugin __state)
            {
                EtgMultiplayerPlugin plugin = __state;
                __state = null;
                if (plugin != null) plugin.EndDebrisCapture(__instance);
            }

            public static void BonesPrefix(BraveBehaviour __instance, out EtgMultiplayerPlugin __state)
            {
                __state = null;
                EtgMultiplayerPlugin plugin = Instance;
                if (plugin == null || !plugin.hosting || !deathDropHooksReady || __instance == null) return;
                __state = plugin;
                plugin.BeginDebrisCapture();
            }

            public static void BonesPostfix(BraveBehaviour __instance, ref EtgMultiplayerPlugin __state)
            {
                EtgMultiplayerPlugin plugin = __state;
                __state = null;
                if (plugin != null) plugin.EndSpawnBonesCapture(__instance);
            }

            public static Exception Finalizer(EtgMultiplayerPlugin __state, Exception __exception)
            {
                if (__state != null && __state.deathDropCaptureDepth > 0 && --__state.deathDropCaptureDepth == 0)
                    __state.deathDropBeforeIds.Clear();
                return __exception;
            }
        }

        private void BeginDebrisCapture()
        {
            deathDropCaptureDepth++;
            if (deathDropCaptureDepth > 1) return;
            deathDropBeforeIds.Clear();
            List<DebrisObject> all = StaticReferenceManager.AllDebris;
            if (all == null) return;
            for (int i = 0; i < all.Count; i++)
                if (all[i] != null && all[i].gameObject != null)
                    deathDropBeforeIds.Add(all[i].gameObject.GetInstanceID());
        }

        // Same diff as EndDebrisCapture, but the debris come from `SpawnBones`. The source index is the
        // bone prefab's position in the death controller's own field order (finger, neck, skull); the
        // client resolves it back through those same serialized fields, so nothing but an index travels.
        private void EndSpawnBonesCapture(BraveBehaviour controller)
        {
            if (deathDropCaptureDepth <= 0) return;
            deathDropCaptureDepth--;
            if (deathDropCaptureDepth > 0) return;
            int scanned = 0, matched = 0, fresh = 0;
            int bonesId = int.MinValue;
            bool dyingBones = false;
            try
            {
                DraGunDeathController dragun = controller as DraGunDeathController;
                AdvancedDraGunDeathController advanced = controller as AdvancedDraGunDeathController;
                // Advanced 形态只有两块骨（decompiled/AdvancedDraGunDeathController.cs:7/9）。
                GameObject[] prefabs = dragun != null
                    ? new[] { dragun.fingerDebris, dragun.neckDebris, dragun.skullDebris }
                    : advanced != null
                        ? new[] { advanced.fingerDebris, advanced.neckDebris }
                        : null;
                if (prefabs == null) return;
                AIActor actor = controller.aiActor;
                if (actor == null || actor.gameObject == null) return;
                // Only the death transaction: the bone coroutine runs from `OnDeathExplosionsCR` after the
                // boss is already dead, so the same health test the launcher path uses applies here.
                bool dying = false;
                try
                {
                    HealthHaver health = actor.healthHaver;
                    dying = health != null && (health.IsDead || health.GetCurrentHealth() <= 0f);
                }
                catch (Exception) { dying = false; }
                if (!dying) return;
                // The id cannot come from `enemyStates` alone.  This coroutine reaches the bones
                // ~9 s after the killing blow (decompiled/DraGunDeathController.cs: `WaitForSeconds`
                // 0.3+3+1.5+0.75+0.75 then SpawnBones), and by then the death sweep has already
                // dropped the entry - observed as `id=-1` while the body is still dying.  Two
                // registrations this process made at the death sweep are still live, so they carry
                // the id across that gap: #205's death-instance -> wire id table, then #368's
                // dying-body table.  Nothing is allocated here; an id that none of the three knows
                // is a refused capture, not a new id.
                int id = EnemyIdForActor(actor);
                if (id < 0 && actor.gameObject != null) id = DeathDropIdForInstance(actor.gameObject.GetInstanceID());
                if (id < 0) id = EnemyVfxDyingIdFor(actor);
                bonesId = id;
                dyingBones = dying;
                if (id < 0 || id > UInt16.MaxValue) return;
                List<DebrisObject> all = StaticReferenceManager.AllDebris;
                if (all == null) return;
                int captured = 0;
                for (int i = 0; i < all.Count && captured < EnemyDeathDropWire.PerDeathMax; i++)
                {
                    DebrisObject debris = all[i];
                    if (debris == null || debris.gameObject == null) continue;
                    scanned++;
                    if (deathDropBeforeIds.Contains(debris.gameObject.GetInstanceID())) continue;
                    fresh++;
                    bool corpse = false;
                    try { corpse = debris.IsCorpse; } catch (Exception) { corpse = false; }
                    if (corpse) continue;
                    int index = IndexOfBoneSource(prefabs, debris);
                    if (index < 0) continue;
                    matched++;
                    Vector3 force = ShardTriggerForce(debris);
                    Vector3 position = debris.transform.position;
                    float height = StartingHeightOf(debris);
                    EnemyDeathDropWire.Record record = new EnemyDeathDropWire.Record();
                    record.id = (ushort)id;
                    record.kind = EnemyDeathDropWire.KindSpawnBones;
                    record.index = (byte)Mathf.Clamp(index, 0, 255);
                    enemyDeathDropState.deathDropBonesCaptured++;
                    record.nameHash = EnemyDeathDropWire.NameHash(
                        prefabs[index] != null ? prefabs[index].name : string.Empty);
                    record.forceX = EnemyDeathDropWire.QuantizeForce(force.x);
                    record.forceY = EnemyDeathDropWire.QuantizeForce(force.y);
                    record.forceZ = EnemyDeathDropWire.QuantizeForce(force.z);
                    record.additionalHeightBoost = EnemyDeathDropWire.QuantizeAdditionalHeightBoost(debris.additionalHeightBoost);
                    record.spawnX = EnemyDeathDropWire.QuantizeSpawn(position.x);
                    record.spawnY = EnemyDeathDropWire.QuantizeSpawn(position.y);
                    record.height = EnemyDeathDropWire.QuantizeHeight(height);
                    record.spin = EnemyDeathDropWire.QuantizeSpin(1f);
                    record.hostFrame = (uint)Time.frameCount;
                    record.hostUtcMs = (uint)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0,
                        DateTimeKind.Utc)).TotalMilliseconds;
                    CaptureDeathDrop(record);
                    captured++;
                }
                if (captured > 0)
                {
                    // The five SpawnBones calls run in one frame, so the batch's own ChunkMax flush
                    // stops short and leaves the tail waiting for the next host tick - which the
                    // boss's own `Destroy(base.gameObject)` and the floor transition can outlive.
                    // The debris exist now; send them now.
                    FlushDeathDropBatch();
                    LogDeathDropOnce("spawnbones");
                    // The capped window line (24 per process) is spent long before the boss's staged
                    // death reaches its debris, so the capture reports its own totals here.
                    LogBoth("DEATH-DROP bones id=" + id + " captured=" + captured
                        + " totalCaptured=" + enemyDeathDropState.deathDropCaptured + " totalSent=" + enemyDeathDropState.deathDropSent);
                }
            }
            catch (Exception error)
            {
                deathDropDropped++;
                LogBoth("death-drop spawnbones capture failed: " + error.Message);
            }
            finally
            {
                if (!enemyDeathDropState.deathDropBonesProbeLogged)
                {
                    enemyDeathDropState.deathDropBonesProbeLogged = true;
                    LogBoth("death-drop spawnbones probe id=" + bonesId + " dying=" + dyingBones
                        + " scanned=" + scanned + " fresh=" + fresh + " matched=" + matched
                        + " captured=" + enemyDeathDropState.deathDropBonesCaptured);
                }
                deathDropBeforeIds.Clear();
            }
        }

        // Registered where the death sweep already has the wire id and the body in hand
        // (BroadcastEnemySnap's dead branch), so no new bookkeeping point is invented.
        private void NoteDeathDropDeathId(int deathInstance, int id)
        {
            if (!hosting || deathInstance == 0 || id < 0 || id > UInt16.MaxValue) return;
            float now = BraveTime.ScaledTimeSinceStartup;
            if (deathDropDeathIds.Count >= DeathDropDeathIdMax)
            {
                deathDropDeathIdStale.Clear();
                foreach (KeyValuePair<int, float> pair in deathDropDeathIdAt)
                    if (now > pair.Value) deathDropDeathIdStale.Add(pair.Key);
                for (int i = 0; i < deathDropDeathIdStale.Count; i++)
                {
                    deathDropDeathIds.Remove(deathDropDeathIdStale[i]);
                    deathDropDeathIdAt.Remove(deathDropDeathIdStale[i]);
                }
                deathDropDeathIdStale.Clear();
                if (deathDropDeathIds.Count >= DeathDropDeathIdMax) deathDropDeathIds.Clear();
            }
            deathDropDeathIds[deathInstance] = (ushort)id;
            deathDropDeathIdAt[deathInstance] = now + DeathDropDeathIdSeconds;
        }

        private int DeathDropIdForInstance(int deathInstance)
        {
            float until;
            ushort id;
            if (deathDropDeathIdAt.TryGetValue(deathInstance, out until) && BraveTime.ScaledTimeSinceStartup > until)
            {
                deathDropDeathIds.Remove(deathInstance);
                deathDropDeathIdAt.Remove(deathInstance);
                return -1;
            }
            return deathDropDeathIds.TryGetValue(deathInstance, out id) ? id : -1;
        }

        // Which serialized bone field produced this debris.  `SpawnBones` spawns through
        // `SpawnManager.SpawnVFX` -> the PathologicalGames pool, and `PrefabPool.SpawnNew`
        // instantiates the prefab and then appends a zero-padded counter to the instance name
        // (`nameInstance`, decompiled/PathologicalGames/PrefabPool.cs:414).  So the live object is
        // called "<prefab>(Clone)NNN", and neither the bare prefab name nor a plain "(Clone)" test
        // is ever true on this path.  The name is therefore matched as prefix + clone suffix +
        // optional counter; anything else is -1, i.e. "came from none of them", never a guess.
        private static int IndexOfBoneSource(GameObject[] prefabs, DebrisObject debris)
        {
            string name = debris.gameObject.name;
            for (int i = 0; i < prefabs.Length; i++)
            {
                GameObject prefab = prefabs[i];
                if (prefab == null) continue;
                string prefix = prefab.name;
                if (prefix.Length == 0 || !name.StartsWith(prefix)) continue;
                if (IsSpawnedNameOf(name, prefix)) return i;
            }
            return -1;
        }

        // "<prefix>" + "(Clone)"? + digits?  — the three shapes this engine's spawn paths produce:
        // the pool's "<prefix>(Clone)NNN", a plain Unity "<prefix>(Clone)", and "<prefix>" itself
        // (only reachable if a caller instantiates without the pool).
        private static bool IsSpawnedNameOf(string name, string prefix)
        {
            string tail = name.Substring(prefix.Length);
            const string clone = "(Clone)";
            if (tail.StartsWith(clone)) tail = tail.Substring(clone.Length);
            for (int i = 0; i < tail.Length; i++)
                if (tail[i] < '0' || tail[i] > '9') return false;
            return true;
        }

        private void EndDebrisCapture(ExplosionDebrisLauncher launcher)
        {
            if (deathDropCaptureDepth <= 0) return;
            deathDropCaptureDepth--;
            if (deathDropCaptureDepth > 0) return;
            try
            {
                AIActor actor = null;
                // 原生 Launch 的两条调用方都把 `SpecifyActor` 指到本组件所属的敌人（Start 里
                // `SpecifyActor = base.aiActor`，ExplodeOnDeath 直接传 actor），所以先读它；
                // 组件不在敌人层级上时才会是空。
                try { actor = launcher.SpecifyActor; } catch (Exception) { actor = null; }
                if (actor == null)
                    try { actor = launcher.aiActor; } catch (Exception) { actor = null; }
                if (actor == null || actor.gameObject == null) return;
                // 只收**死亡事务**里的 debris：`Launch` 也被爆炸等非死亡路径调用，那些不属于本票，
                // 复制出去只会在客机多出一份无来由的碎屑。死亡事务的判据是原生自己的血量：
                // `HealthHaver.Die` 在调 `OnPreDeath` 之前血已经 <= 0，`OnDeath`/终态只会更低。
                bool dying = false;
                try
                {
                    HealthHaver health = actor.healthHaver;
                    dying = health != null && (health.IsDead || health.GetCurrentHealth() <= 0f);
                }
                catch (Exception) { dying = false; }
                if (!dying) return;
                int id = EnemyIdForActor(actor);
                int liveId = id;
                // 死亡动画事件晚于活体表移除，仍用同一具身体已登记的死亡归属。
                if (id < 0) id = DeathDropIdForInstance(actor.gameObject.GetInstanceID());
                if (CanTraceDeathDrop())
                    DeathDropTrace("launch-exit component=" + launcher.gameObject.name
                        + " instance=" + actor.gameObject.GetInstanceID() + " liveId=" + liveId + " id=" + id
                        + " hframe=" + Time.frameCount + " tc=" + DeathDropClock());
                // 与头盔通道同一口径：id 从 0 开始分配，0 是线上合法 id；只有 -1（查不到）算无效。
                if (id < 0 || id > UInt16.MaxValue) return;
                List<DebrisObject> sources = FlattenDebrisSources(actor);
                if (sources.Count == 0) return;
                List<DebrisObject> all = StaticReferenceManager.AllDebris;
                if (all == null) return;
                int captured = 0;
                for (int i = 0; i < all.Count && captured < EnemyDeathDropWire.PerDeathMax; i++)
                {
                    DebrisObject debris = all[i];
                    if (debris == null || debris.gameObject == null) continue;
                    if (deathDropBeforeIds.Contains(debris.gameObject.GetInstanceID())) continue;
                    // 尸体本身走尸体通道，不是附属物（原生 AIActor.ForceDeath 也用 SpawnDebris）。
                    bool corpse = false;
                    try { corpse = debris.IsCorpse; } catch (Exception) { corpse = false; }
                    if (corpse) continue;
                    int index = IndexOfDebrisSource(sources, debris);
                    if (index < 0) continue;
                    Vector3 force = ShardTriggerForce(debris);
                    Vector3 position = debris.transform.position;
                    float height = StartingHeightOf(debris);
                    EnemyDeathDropWire.Record record = new EnemyDeathDropWire.Record();
                    record.id = (ushort)id;
                    record.kind = EnemyDeathDropWire.KindDebris;
                    record.index = (byte)Mathf.Clamp(index, 0, 255);
                    record.nameHash = EnemyDeathDropWire.NameHash(
                        sources[index] != null && sources[index].gameObject != null
                            ? sources[index].gameObject.name : string.Empty);
                    record.forceX = EnemyDeathDropWire.QuantizeForce(force.x);
                    record.forceY = EnemyDeathDropWire.QuantizeForce(force.y);
                    record.forceZ = EnemyDeathDropWire.QuantizeForce(force.z);
                    record.additionalHeightBoost = EnemyDeathDropWire.QuantizeAdditionalHeightBoost(debris.additionalHeightBoost);
                    record.spawnX = EnemyDeathDropWire.QuantizeSpawn(position.x);
                    record.spawnY = EnemyDeathDropWire.QuantizeSpawn(position.y);
                    record.height = EnemyDeathDropWire.QuantizeHeight(height);
                    record.spin = EnemyDeathDropWire.QuantizeSpin(1f);
                    record.hostFrame = (uint)Time.frameCount;
                    record.hostUtcMs = (uint)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0,
                        DateTimeKind.Utc)).TotalMilliseconds;
                    CaptureDeathDrop(record);
                    captured++;
                }
                if (captured > 0) LogDeathDropOnce("debris");
            }
            catch (Exception error)
            {
                deathDropDropped++;
                LogBoth("death-drop debris capture failed: " + error.Message);
            }
            finally { deathDropBeforeIds.Clear(); }
        }

        // m_startingHeightOffGround 是 protected：反射只读一次，拿不到就用 DebrisObject 自己的默认高度。
        private static readonly FieldInfo DeathDropStartHeightField =
            AccessTools.Field(typeof(DebrisObject), "m_startingHeightOffGround");

        private static float StartingHeightOf(DebrisObject debris)
        {
            if (debris == null || DeathDropStartHeightField == null) return 0.5f;
            try
            {
                object raw = DeathDropStartHeightField.GetValue(debris);
                return raw is float ? (float)raw : 0.5f;
            }
            catch (Exception) { return 0.5f; }
        }

        // 两端同一枚举顺序：层级顺序的 ExplosionDebrisLauncher（含未激活节点），每个组件的
        // debrisSources 按数组顺序摊平。
        private static List<DebrisObject> FlattenDebrisSources(AIActor actor)
        {
            List<DebrisObject> result = new List<DebrisObject>();
            if (actor == null || actor.gameObject == null) return result;
            ExplosionDebrisLauncher[] launchers =
                actor.gameObject.GetComponentsInChildren<ExplosionDebrisLauncher>(true);
            for (int i = 0; i < launchers.Length; i++)
            {
                ExplosionDebrisLauncher launcher = launchers[i];
                if (launcher == null || launcher.debrisSources == null) continue;
                for (int j = 0; j < launcher.debrisSources.Length; j++)
                    result.Add(launcher.debrisSources[j]);
            }
            return result;
        }

        // 同名源出现不止一次时返回 -1：两端靠名字对不上就是「不知道是哪一个」，记 missing 比赌第一个安全。
        private static int IndexOfDebrisSource(List<DebrisObject> sources, DebrisObject spawned)
        {
            if (sources == null || spawned == null || spawned.gameObject == null) return -1;
            string spawnedName = spawned.gameObject.name;
            int found = -1;
            for (int i = 0; i < sources.Count; i++)
            {
                DebrisObject prefab = sources[i];
                if (prefab == null || prefab.gameObject == null) continue;
                string prefabName = prefab.gameObject.name;
                if (!String.Equals(spawnedName, prefabName + "(Clone)", StringComparison.Ordinal)
                    && !String.Equals(spawnedName, prefabName, StringComparison.Ordinal))
                    continue;
                if (found >= 0) return -1;
                found = i;
            }
            return found;
        }

        // 头盔组件自己的位置：两端用同一个枚举（层级顺序、含未激活）算，和线上 index 一致。
        private static int HelmetIndexFor(AIActor actor, HelmetController helmet)
        {
            if (actor == null || actor.gameObject == null || helmet == null) return -1;
            HelmetController[] all = actor.gameObject.GetComponentsInChildren<HelmetController>(true);
            for (int i = 0; i < all.Length; i++)
                if (ReferenceEquals(all[i], helmet)) return i;
            return -1;
        }

        private void CaptureDeathDrop(EnemyDeathDropWire.Record record)
        {
            enemyDeathDropState.deathDropCaptured++;
            enemyDeathDropState.deathDropBatch.Add(record);
            if (CanTraceDeathDrop())
                DeathDropTrace("tx id=" + record.id + " guid=" + DeathDropGuidFor(record.id)
                    + " kind=" + DeathDropKindName(record.kind) + "(" + record.kind + ")"
                    + " index=" + record.index + " hframe=" + record.hostFrame
                    + " tc=" + DeathDropClock());
            if (enemyDeathDropState.deathDropBatch.Count >= EnemyDeathDropWire.ChunkMax) FlushDeathDropBatch();
        }

        private void FlushDeathDropBatch()
        {
            if (enemyDeathDropState.deathDropBatch.Count == 0) return;
            int queued = enemyDeathDropState.deathDropBatch.Count;
            int chunk = Math.Min(EnemyDeathDropWire.ChunkMax, EnemyDeathDropWire.MaxRecords);
            IList<EnemyDeathDropWire.Record> snapshot = enemyDeathDropState.deathDropBatch;
            if (queued > chunk) snapshot = enemyDeathDropState.deathDropBatch.ToArray();
            int start = 0;
            while (start < queued)
            {
                int count = Math.Min(chunk, queued - start);
                byte[] packet = EnemyDeathDropWire.BuildBatch(ProtocolRevision, snapshot, start, count);
                if (packet == null) { deathDropDropped += count; break; }
                if (!BroadcastWorldPacket(packet)) { deathDropDropped += count; break; }
                enemyDeathDropState.deathDropSent += count;
                start += count;
            }
            if (start > 0) enemyDeathDropState.deathDropBatch.RemoveRange(0, Math.Min(start, enemyDeathDropState.deathDropBatch.Count));
        }

        private void LogDeathDropOnce(string what)
        {
            if (enemyDeathDropState.deathDropHookLogged) return;
            enemyDeathDropState.deathDropHookLogged = true;
            LogBoth("DEATH-DROP capture first kind=" + what + " frame=" + Time.frameCount);
        }

        // ---- 客机侧 --------------------------------------------------------------------------

        private void HandleEnemyDeathDrop(byte[] data)
        {
            if (!IsClient) return;
            if (!EnemyDeathDropWire.Valid(data, ProtocolRevision))
            {
                deathDropInvalid++;
                return;
            }
            int count = data[5];
            int lastBody = -1;
            for (int i = 0; i < count; i++)
            {
                EnemyDeathDropWire.Record record;
                if (!EnemyDeathDropWire.TryRead(data, i, out record))
                {
                    deathDropInvalid++;
                    continue;
                }
                enemyDeathDropState.deathDropReceived++;
                // 建体可能晚于上次重试。先回放这具身体已就绪的旧记录，其他身体仍按帧重试。
                if (record.id != lastBody && enemyDeathDropState.deathDropPending.Count != 0)
                    RetryPendingDeathDrops(record.id);
                lastBody = record.id;
                bool replayed = ReplayDeathDrop(record, true);
                if (CanTraceDeathDrop())
                    DeathDropTrace("rx id=" + record.id + " guid=" + DeathDropGuidFor(record.id)
                        + " kind=" + DeathDropKindName(record.kind) + "(" + record.kind + ")"
                        + " index=" + record.index + " hframe=" + record.hostFrame
                        + " ok=" + (replayed ? 1 : 0) + " pending=" + (replayed ? 0 : 1)
                        + " tc=" + DeathDropClock());
                if (!replayed)
                {
                    if (enemyDeathDropState.deathDropPending.Count >= EnemyDeathDropWire.PendingMax)
                    {
                        deathDropDropped++;
                        continue;
                    }
                    enemyDeathDropState.deathDropPending.Add(record);
                    enemyDeathDropState.deathDropPendingAt.Add(Time.unscaledTime + DeathDropPendingTtl);
                }
            }
        }

        private AIActor DeathDropBodyFor(ushort id)
        {
            EnemyState state;
            if (enemyStates.TryGetValue(id, out state) && state != null && state.actor != null
                && state.actor.gameObject != null)
                return state.actor;
            // #368's dying-body entry covers 8 s, but the Dragun's staged death reaches its last
            // debris at 9.3 s (decompiled/DraGunDeathController.cs), so that table has already
            // expired when the records land.  The streamed-boss retirement owns exactly the body
            // this channel needs for the whole show (BossPresentationLifetime.MaximumSeconds), so it
            // is the last fallback - and it is the same body the death view is drawing.
            AIActor retiring;
            if (TryGetBossChildrenActor(id, out retiring) && retiring != null && retiring.gameObject != null)
                return retiring;
            return EnemyVfxDyingBodyFor(id);
        }

        // countMissing=false 是**重试**路径：一条记录在实体到达前会每帧重试，逐帧记 missing 会把
        // 「一次没落地」膨胀成几百次，读数就不可用了。只有首次尝试记一次。
        private bool ReplayDeathDrop(EnemyDeathDropWire.Record record, bool countMissing)
        {
            int miss = countMissing ? 1 : 0;
            AIActor body = DeathDropBodyFor(record.id);
            if (body == null || body.gameObject == null)
            {
                deathDropMissing += miss;
                return false;
            }
            Vector3 position = new Vector3(EnemyDeathDropWire.SpawnOf(record.spawnX),
                EnemyDeathDropWire.SpawnOf(record.spawnY), 0f);
            Vector3 force = new Vector3(EnemyDeathDropWire.ForceOf(record.forceX),
                EnemyDeathDropWire.ForceOf(record.forceY), EnemyDeathDropWire.ForceOf(record.forceZ));
            float height = EnemyDeathDropWire.HeightOf(record.height);
            float spin = EnemyDeathDropWire.SpinOf(record.spin);
            GameObject spawned = null;
            if (record.kind == EnemyDeathDropWire.KindHelmet)
            {
                HelmetController[] helmets = body.gameObject.GetComponentsInChildren<HelmetController>(true);
                if (record.index >= helmets.Length) { deathDropMissing += miss; return false; }
                HelmetController helmet = helmets[record.index];
                if (helmet == null || helmet.helmetEffect == null) { deathDropMissing += miss; return false; }
                // 身份闸：本端这个位置上的头盔特效名必须和主机的记录一致，否则是资源/预制体漂移，
                // 记 missing，不拿一个别的特效顶上。
                if (EnemyDeathDropWire.NameHash(helmet.helmetEffect.name) != record.nameHash)
                {
                    deathDropMissing += miss;
                    return false;
                }
                spawned = SpawnManager.SpawnDebris(helmet.helmetEffect, position, Quaternion.identity);
            }
            else if (record.kind == EnemyDeathDropWire.KindSpawnBones)
            {
                // #318: the bones are not in the body's debrisSources, they are prefab fields on the death
                // controller. Resolve the same field on this end, and refuse (no substitution) when the
                // prefab name does not match the host's record.
                GameObject bone = BonePrefabAt(body, record.index);
                if (bone == null) { deathDropMissing += miss; enemyDeathDropState.deathDropBonesMissing += miss; return false; }
                if (EnemyDeathDropWire.NameHash(bone.name) != record.nameHash)
                {
                    deathDropMissing += miss;
                    enemyDeathDropState.deathDropBonesMissing += miss;
                    return false;
                }
                spawned = SpawnManager.SpawnDebris(bone, position, Quaternion.identity);
                if (spawned != null)
                {
                    MajorBreakable[] breakables = spawned.GetComponentsInChildren<MajorBreakable>(true);
                    if (breakables != null)
                    {
                        for (int b = 0; b < breakables.Length; b++)
                        {
                            if (breakables[b] == null) continue;
                            breakables[b].SpawnItemOnBreak = false;
                            breakables[b].ItemIdToSpawnOnBreak = -1;
                        }
                    }
                }
            }
            else
            {
                List<DebrisObject> sources = FlattenDebrisSources(body);
                if (record.index >= sources.Count) { deathDropMissing += miss; return false; }
                DebrisObject template = sources[record.index];
                if (template == null || template.gameObject == null) { deathDropMissing += miss; return false; }
                if (EnemyDeathDropWire.NameHash(template.gameObject.name) != record.nameHash)
                {
                    deathDropMissing += miss;
                    return false;
                }
                spawned = SpawnManager.SpawnDebris(template.gameObject, position, Quaternion.identity);
            }
            if (spawned == null) { deathDropMissing += miss; return false; }
            DebrisObject debris;
            if (record.kind == EnemyDeathDropWire.KindSpawnBones)
            {
                // 两种枪龙的 SpawnBones 都在 Trigger 前补齐组件并覆盖预制体上的物理参数。
                debris = spawned.GetOrAddComponent<DebrisObject>();
                debris.decayOnBounce = 0.5f;
                debris.bounceCount = 1;
                debris.canRotate = true;
            }
            else
            {
                debris = spawned.GetComponent<DebrisObject>();
                if (debris == null)
                {
                    // 计数之后立刻收掉这个对象：这一条没能重放，就不该在客机场景里留一份无主碎屑。
                    UnityEngine.Object.Destroy(spawned);
                    deathDropMissing += miss;
                    return false;
                }
            }
            debris.Trigger(force, height, spin > 0f ? spin : 1f);
            // 仅通用无参launcher有此原生额外高度速度；头盔/骨屑不改。
            if (record.kind == EnemyDeathDropWire.KindDebris)
                debris.additionalHeightBoost = EnemyDeathDropWire.AdditionalHeightBoostOf(record.additionalHeightBoost);
            enemyDeathDropState.deathDropReplayed++;
            if (record.kind == EnemyDeathDropWire.KindSpawnBones) enemyDeathDropState.deathDropBonesReplayed++;
            return true;
        }

        // The death controller on this end (either variant); index order matches EndSpawnBonesCapture.
        private static GameObject BonePrefabAt(AIActor body, int index)
        {
            if (body == null || index < 0) return null;
            DraGunDeathController dragun = body.GetComponent<DraGunDeathController>();
            if (dragun != null)
            {
                GameObject[] prefabs = { dragun.fingerDebris, dragun.neckDebris, dragun.skullDebris };
                return index < prefabs.Length ? prefabs[index] : null;
            }
            AdvancedDraGunDeathController advanced = body.GetComponent<AdvancedDraGunDeathController>();
            if (advanced != null)
            {
                GameObject[] prefabs = { advanced.fingerDebris, advanced.neckDebris };
                return index < prefabs.Length ? prefabs[index] : null;
            }
            return null;
        }

        // 客机侧读数：计数器一变就打一行，用与夹具同源的 Environment.TickCount 时标，
        // 分析器才能按主机的 ROSTER-KILL 窗口把每一具身体的到达/重放量归到对应的 GUID。
        private void LogEnemyDeathDropClient()
        {
            if (!IsClient) return;
            // 0x1B 的碎片通道在同一次死亡里也会动；两条一起看，客户端才有一行能回答「这一具的
            // 附属物与碎片各自到了多少」。
            EnemyDeathDropState state = enemyDeathDropState;
            if (state.deathDropReceived == state.deathDropLoggedRecv
                && state.deathDropReplayed == state.deathDropLoggedReplay
                && deathDropMissing == state.deathDropLoggedMissing
                && deathDropDropped == state.deathDropLoggedDropped
                && deathDropInvalid == state.deathDropLoggedInvalid
                && shardRecordsReceived == state.deathDropLoggedShardRecv
                && shardReplays == state.deathDropLoggedShardReplay
                && shardDropped == state.deathDropLoggedShardDropped
                && shardInvalid == state.deathDropLoggedShardInvalid) return;
            if (Time.frameCount - state.deathDropClientLogFrame < 15 && state.deathDropLoggedRecv >= 0) return;
            state.deathDropClientLogFrame = Time.frameCount;
            state.deathDropLoggedRecv = state.deathDropReceived;
            state.deathDropLoggedReplay = state.deathDropReplayed;
            state.deathDropLoggedMissing = deathDropMissing;
            state.deathDropLoggedDropped = deathDropDropped;
            state.deathDropLoggedInvalid = deathDropInvalid;
            state.deathDropLoggedShardRecv = shardRecordsReceived;
            state.deathDropLoggedShardReplay = shardReplays;
            state.deathDropLoggedShardDropped = shardDropped;
            state.deathDropLoggedShardInvalid = shardInvalid;
            LogBoth("DEATH-DROP-CLIENT tc=" + unchecked((uint)Environment.TickCount)
                + " recv=" + state.deathDropReceived + " replay=" + state.deathDropReplayed
                + " missing=" + deathDropMissing + " dropped=" + deathDropDropped
                + " invalid=" + deathDropInvalid
                + " shardRecv=" + shardRecordsReceived + " shardReplay=" + shardReplays
                + " shardMissing=" + shardReplayMissing + " shardDropped=" + shardDropped
                + " shardInvalid=" + shardInvalid
                + " bonesReplay=" + state.deathDropBonesReplayed
                + " bonesMissing=" + state.deathDropBonesMissing);
        }

        private void TickEnemyDeathDrop()
        {
            LogEnemyDeathDropClient();
            RetryPendingDeathDrops(-1);
        }

        private void RetryPendingDeathDrops(int bodyId)
        {
            List<EnemyDeathDropWire.Record> pending = enemyDeathDropState.deathDropPending;
            List<float> deadlines = enemyDeathDropState.deathDropPendingAt;
            if (pending.Count == 0) return;
            float now = Time.unscaledTime;
            // 按到达顺序重试，仍在等身体的记录连同原期限一起前移。
            int kept = 0;
            for (int i = 0; i < pending.Count; i++)
            {
                if (i >= deadlines.Count || now > deadlines[i])
                {
                    deathDropDropped++;
                    continue;
                }
                EnemyDeathDropWire.Record record = pending[i];
                if ((bodyId >= 0 && record.id != bodyId) || !ReplayDeathDrop(record, false))
                {
                    if (kept != i)
                    {
                        pending[kept] = record;
                        deadlines[kept] = deadlines[i];
                    }
                    kept++;
                    continue;
                }
                // 迟到重放的时标取实际落地时刻。
                if (CanTraceDeathDrop())
                    DeathDropTrace("rx-late id=" + record.id + " guid=" + DeathDropGuidFor(record.id)
                        + " kind=" + DeathDropKindName(record.kind) + "(" + record.kind + ")"
                        + " index=" + record.index + " hframe=" + record.hostFrame
                        + " ok=1 pending=0 tc=" + DeathDropClock());
            }
            pending.RemoveRange(kept, pending.Count - kept);
            deadlines.RemoveRange(kept, deadlines.Count - kept);
        }

        private void ClearEnemyDeathDrop()
        {
            enemyDeathDropState.deathDropBatch.Clear();
            enemyDeathDropState.deathDropPending.Clear();
            enemyDeathDropState.deathDropPendingAt.Clear();
            deathDropBeforeIds.Clear();
            // Floor reset re-zeroes the id allocator and Unity recycles instance ids for destroyed
            // objects, so a mapping kept across a floor could name a different body: drop it here.
            deathDropDeathIds.Clear();
            deathDropDeathIdAt.Clear();
            deathDropCaptureDepth = 0;
        }

        // 只读证据出口（原生夹具读；不改变发送/接收行为）。
        public static long DeathDropCaptured { get { return Instance == null ? 0 : Instance.enemyDeathDropState.deathDropCaptured; } }
        public static long DeathDropSent { get { return Instance == null ? 0 : Instance.enemyDeathDropState.deathDropSent; } }
        public static long DeathDropReceived { get { return Instance == null ? 0 : Instance.enemyDeathDropState.deathDropReceived; } }
        public static long DeathDropReplayed { get { return Instance == null ? 0 : Instance.enemyDeathDropState.deathDropReplayed; } }
        public static long DeathDropMissing { get { return Instance == null ? 0 : Instance.deathDropMissing; } }
        public static long DeathDropDropped { get { return Instance == null ? 0 : Instance.deathDropDropped; } }
        public static long DeathDropInvalid { get { return Instance == null ? 0 : Instance.deathDropInvalid; } }

        private void LogEnemyDeathDrop()
        {
            if (enemyDeathDropState.deathDropLogLines >= 24) return;
            enemyDeathDropState.deathDropLogLines++;
            LogBoth("DEATH-DROP captured=" + enemyDeathDropState.deathDropCaptured
                + " sent=" + enemyDeathDropState.deathDropSent
                + " recv=" + enemyDeathDropState.deathDropReceived
                + " replay=" + enemyDeathDropState.deathDropReplayed
                + " missing=" + deathDropMissing
                + " dropped=" + deathDropDropped
                + " invalid=" + deathDropInvalid
                + " bonesCaptured=" + enemyDeathDropState.deathDropBonesCaptured
                + " bonesReplay=" + enemyDeathDropState.deathDropBonesReplayed
                + " bonesMissing=" + enemyDeathDropState.deathDropBonesMissing);
        }
    }
}
