#if !ETGM_DIFFICULTY_OFFLINE_TEST
using System;
using EnemyState = EtgMultiplayer.EtgMultiplayerPlugin.ReplicaEnemyPort;
using PendingEnemyChildAnim = EtgMultiplayer.EtgMultiplayerPlugin.PendingEnemyChildAnim;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    internal sealed class ReplicaPlaybackFlow
    {
        // 复制体补回原生表现初始化的计数（描边光 / 影子对象），进 diag 读数。
        internal long replicaOutlinesRestored;
        private sealed class ReplicaTimingState
        {
            internal long replicaShadowsRestored;
            internal long replicaShadowHeightMatched;
            internal long enemyBodyFrameInvalid;
            internal int replicaVisOn, replicaVisOff, replicaRendererOff, replicaNoGeometry, replicaAlphaZero;
            internal float enemyBodyDiagAt;
            internal int enemyChildAnimQueued;
            internal float enemyChildAnimPendingTimer;
            internal long enemyChildAnimLogLines;
        }

        private readonly ReplicaTimingState replicaTimingState = new ReplicaTimingState();
        // 影子三路各自的有界计数器（2026-09-23 P0）：原生反射成功 / 反射拿不到方法 / 自建兜底成功 /
        // 兜底也建不出来（`ShadowPrefab` 为空）。三者之和 + 失败数 = 走过影子补建分支的复制体数，
        // 所以"影子为什么没有"永远能从这四个数里读出来，不必靠日志有没有出现。
        internal long replicaShadowReflectionOk, replicaShadowReflectionMissing;
        internal long replicaShadowFallbackOk, replicaShadowFallbackFailed;
        // 复制体不建影子、因为 prefab 自己就没有（`HasShadow == false`，例如 `Agonizer`、`DraGun_Knife`）：
        // 主机也没有 ⇒ 这是**对齐**，不是失败（2026-09-23 全量扫荡后加的门禁，见 `RestoreReplicaNativeVisuals`）。
        internal long replicaShadowSkippedNoHasShadow;
        // 复制体影子按原生 `AIActor.Start` 的三条收尾（AttachRenderer / HeightOffGround=-0.05 / ShadowParent）对齐的次数。
        // 复制体影子补了原生 `SetIsFlying(true, "innate flight")` 那 -0.3 世界 Y 位移的次数
        // （`PathableTiles & CellTypes.PIT` 的 prefab；v3 主线 B 的根因，见 `RestoreReplicaNativeVisuals`）。
        internal long replicaShadowInnateFlight;
        // 描边补建的两条失败路径（原来那只 `catch (Exception) { }` 是**空**的，静默失败 ⇒ 客户端
        // `comps=…nooutline` 时无从判断"没进分支"还是"进了但建不出来"）。
        internal long replicaOutlineFailures, replicaOutlineExceptions;

        // `GenerateDefaultBlobShadow` **只定义在 `GameActor`**（`decompiled/GameActor.cs:1073`，protected，
        // 签名 `(float heightOffset = 0f)`；`AIActor` 只有调用点 `decompiled/AIActor.cs:989-993`，没有自己的
        // 重载）。原来的写法 `AccessTools.Method(typeof(AIActor), "GenerateDefaultBlobShadow")` 传了**参数表
        // = null**：HarmonyX 在 `parameters == null && generics == null` 时会走 `FindIncludingBaseTypes`
        // 的裸名字查找，这条路径对**带默认参数的单个重载**并不保证命中；一旦拿不到方法，影子分支就只剩那句
        // "method not found"（这条日志在实机里一次都没出现过 —— 因为当时的候选 profile 指向的是**没有这段
        // 代码的旧 DLL**，见台账 2026-09-23 的候选 md5 取证）。现在按**声明类型 + 精确参数表**取，
        // 并保留两条退路（原生反射 → `AIActor` 基类查找），取法本身也进有界计数。
        internal static System.Reflection.MethodInfo ResolveBlobShadowBuilder()
        {
            try
            {
                System.Reflection.MethodInfo method = AccessTools.Method(typeof(GameActor), "GenerateDefaultBlobShadow",
                    new Type[] { typeof(float) });
                if (method != null) return method;
                method = typeof(GameActor).GetMethod("GenerateDefaultBlobShadow",
                    BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public,
                    null, new Type[] { typeof(float) }, null);
                if (method != null) return method;
                return AccessTools.Method(typeof(AIActor), "GenerateDefaultBlobShadow", new Type[] { typeof(float) });
            }
            catch (Exception) { return null; }
        }

        /// 不依赖反射的兜底：照 `GameActor.GenerateDefaultBlobShadow`（`decompiled/GameActor.cs:1073-1121`）的
        /// `ShadowPrefab` 分支自己建一块影子。原生那一段做的事逐条复刻：`Instantiate(ShadowPrefab)` →
        /// `parent = actor.transform` → 按 `specRigidbody.UnitCenter` 摆局部位置 → `DepthLookupManager
        /// .ProcessRenderer(renderer, BACKGROUND)` → `ShadowHeightOffGround` 写进 `HeightOffGround` →
        /// 落到 `ShadowObject`。**只建表现**，不碰任何游戏状态（与原生同一处写的东西完全一致）。
        internal static GameObject BuildReplicaBlobShadow(AIActor actor)
        {
            if (actor == null || actor.ShadowObject != null || actor.ShadowPrefab == null) return null;
            GameObject shadow = UnityEngine.Object.Instantiate(actor.ShadowPrefab);
            shadow.transform.parent = actor.transform;
            SpeculativeRigidbody body = actor.specRigidbody;
            if (body != null)
            {
                body.Reinitialize();
                shadow.transform.localPosition = body.UnitCenter.ToVector3ZUp() - actor.transform.position.WithZ(0f);
            }
            else shadow.transform.localPosition = Vector3.zero;
            Renderer shadowRenderer = shadow.GetComponent<Renderer>();
            if (shadowRenderer != null)
                DepthLookupManager.ProcessRenderer(shadowRenderer, DepthLookupManager.GungeonSortingLayer.BACKGROUND);
            tk2dBaseSprite shadowSprite = shadow.GetComponent<tk2dBaseSprite>();
            if (shadowSprite != null && actor.ShadowHeightOffGround != 0f)
                shadowSprite.HeightOffGround = actor.ShadowHeightOffGround;
            actor.ShadowObject = shadow;
            return shadow;
        }

        /// 复制体**不跑原生生命周期**（`Instantiate` 之后我们立刻关掉它全部 MonoBehaviour ⇒ `AIActor.Start()`
        /// 永不执行），所以原生在那里做的**纯表现**初始化要手动补：
        ///
        /// * `procedurallyOutlined → SetOutlines(true)`（`decompiled/AIActor.cs:1029-1036`）—— 就是 Boss/
        ///   精英身上那圈描边光。用户 2026-09-22 实测："主机 Boss 模型周围有微弱的光芒，但是非主机是没有的"。
        /// * `HasShadow → GenerateDefaultBlobShadow(...)`（`decompiled/AIActor.cs:989-993`，在 `Awake` 里；
        ///   正常情况下 Instantiate 时已执行，这里只兜底"影子对象缺失"）。
        internal void RestoreReplicaNativeVisuals(EtgMultiplayerPlugin host, EnemyState state)
        {
            if (state.IsMissing || state.actor == null) return;
            if (host.ReplicaIsClient) host.ReplicaTrackBoss(state);
            AIActor actor = state.actor;
            try
            {
                if (actor.procedurallyOutlined && actor.sprite != null
                    && !SpriteOutlineManager.HasOutline(actor.sprite))
                {
                    actor.SetOutlines(true);
                    if (SpriteOutlineManager.HasOutline(actor.sprite)) replicaOutlinesRestored++;
                    else if (replicaOutlineFailures++ < 3)
                        host.ReplicaLog("replica outline not created for " + state.guid + " sprite=" + actor.sprite.name);
                }
            }
            catch (Exception e)
            {
                replicaOutlineExceptions++;
                if (replicaOutlineExceptions <= 3)
                    host.ReplicaLog("replica outline failed for " + state.guid + ": " + e.GetType().Name + " " + e.Message);
            }
            try
            {
                // 只看"有没有影子对象"：原生在 `AIActor.Start()` 里 `if (HasShadow) GenerateDefaultBlobShadow(...)`
                // （`decompiled/AIActor.cs:989-993`），而复制体的 `Start()` 不会跑 ⇒ 这里必须补。
                //
                // 2026-09-23 修正（全量扫荡读数）：**门禁必须是 `HasShadow`**。`HasShadow` 是 prefab 上的
                // 序列化字段（`decompiled/GameActor.cs:20` `public bool HasShadow = true;`），复制体与主机
                // 用的是同一份 prefab ⇒ 取值必然相同；主机 `Start()` 不建影子就等价于 `HasShadow == false`
                // （`AIActor.cs:989` 的 if 就是全部条件）。此前"不拿它当门禁"的写法让**主机根本没有影子对象**
                // 的实体在客户端凭空多出一块：实测 `Agonizer` 与 `DraGun_Knife`（召唤物）主机
                // `shadowPresent=0`、三个客户端 `present=1 on=1 sid=10/71`（run `20260923-015213-396` /
                // `20260923-015521-150`）⇒ 客户端多画一块影子，与主机画面不一致。
                // 三路有界计数（见字段声明）：反射成功 / 反射缺方法 / 自建兜底成功 / 兜底失败。
                if (!actor.HasShadow)
                {
                    replicaShadowSkippedNoHasShadow++;
                }
                else
                {
                    if (actor.ShadowObject == null)
                    {
                        if (EtgMultiplayerPlugin.ReplicaNativeShadowBuilder != null)
                        {
                            EtgMultiplayerPlugin.ReplicaNativeShadowBuilder.Invoke(actor, new object[] { actor.shadowHeightOffset });
                            if (actor.ShadowObject != null) replicaShadowReflectionOk++;
                        }
                        else replicaShadowReflectionMissing++;
                        if (actor.ShadowObject == null)
                        {
                            if (BuildReplicaBlobShadow(actor) != null) replicaShadowFallbackOk++;
                            else replicaShadowFallbackFailed++;
                        }
                    }
                    // 影子**已经存在**（prefab 的 `Awake` 建好了 —— 大多数复制体走的就是这条）时，上面那段
                    // 建影子的分支整段跳过 ⇒ 收尾也必须放在这一层，否则高度对齐永远不生效。
                    if (actor.ShadowObject != null)
                    {
                        // 原生 `AIActor.Start` 在同一个 `if (HasShadow)` 块里还有三件事（`decompiled/AIActor.cs:995-1004`），
                        // 复制体不跑 `Start` ⇒ 必须照抄，否则影子**高度**会停在生成时的原生值、与主机不一致：
                        //   ① `base.sprite.AttachRenderer(shadowSprite)` —— 影子并进身体的渲染器表（层序/像素化归属）；
                        //   ② `shadowSprite.HeightOffGround = -0.05f` —— **就是这一条**：主机稳态 -0.05，
                        //      复制体原来停在 `GenerateDefaultBlobShadow` 写下的 -1.5/-2.0（实测 11 只：
                        //      `Cactus`/`Mimic`/`Bloodbulon`/`Snake Guy`/`Dead Blow`/`Bullet Shark`/`Great Bullet Shark`/
                        //      `Jamerlengo`/三种 `Titan`；DoD §7-1 要求"同 sprite/位置/高度"）；
                        //   ③ `ShadowParent` 存在时把影子挂过去并归零局部位置。
                        tk2dBaseSprite shadowSprite = actor.ShadowObject.GetComponent<tk2dSprite>();
                        if (shadowSprite != null)
                        {
                            if (actor.sprite != null) actor.sprite.AttachRenderer(shadowSprite);
                            shadowSprite.HeightOffGround = -0.05f;
                            if (actor.ShadowParent != null)
                            {
                                shadowSprite.transform.parent = actor.ShadowParent;
                                shadowSprite.transform.localPosition = Vector3.zero;
                            }
                            replicaTimingState.replicaShadowHeightMatched++;
                            // ④ **先天飞行的影子位移**（v3 主线 B 的根因，`decompiled/AIActor.cs:1019-1022`）：
                            //    原生 `AIActor.Start` 在同一个 `if (HasShadow)` 块之后还有
                            //      `if ((PathableTiles & CellTypes.PIT) == CellTypes.PIT) SetIsFlying(true, "innate flight");`
                            //    而 `GameActor.SetIsFlying`（`decompiled/GameActor.cs:295-308`）在 `adjustShadow` 默认
                            //    为 true 时把影子**世界** Y 减 0.3（`transform.position + (0,-0.3,0)`）。
                            //    复制体不跑 `Start` ⇒ 影子停在"没减过 0.3"的位置：实测四端逐列对差里
                            //    36 只（Dead Blow/Hollowpoint/Bullat 系/Bullet Shark/…）**恒定** `Δy=+0.30`
                            //    （客户端比主机高 0.3 单位 = 4.8px@1080p），是 v2 之后唯一剩下的影子残项。
                            //    只搬**表现**那一句（世界 Y -0.3），不碰 `m_isFlying`/`CanBeCarried` 这类游戏状态。
                            if ((actor.PathableTiles & Dungeonator.CellTypes.PIT) == Dungeonator.CellTypes.PIT)
                            {
                                shadowSprite.transform.position =
                                    shadowSprite.transform.position + new Vector3(0f, -0.3f, 0f);
                                replicaShadowInnateFlight++;
                            }
                        }
                        replicaTimingState.replicaShadowsRestored++;
                        if (replicaTimingState.replicaShadowsRestored <= 3)
                            host.ReplicaLog("replica blob shadow created for " + state.guid + " (total=" + replicaTimingState.replicaShadowsRestored
                                + " reflect=" + replicaShadowReflectionOk + " fallback=" + replicaShadowFallbackOk + ")");
                    }
                    else if (replicaShadowFallbackFailed + replicaShadowReflectionMissing <= 3)
                        host.ReplicaLog("replica blob shadow unavailable for " + state.guid
                            + " (method=" + (EtgMultiplayerPlugin.ReplicaNativeShadowBuilder == null ? "missing" : "found")
                            + " prefab=" + (actor.ShadowPrefab == null ? "none" : "set") + ")");
                }
            }
            catch (Exception e) { host.ReplicaLog("replica blob shadow failed: " + e.Message); }
        }

        internal void ApplyEnemyChildVisibility(EtgMultiplayerPlugin host, int id, AIActor actor, Renderer renderer, bool visible)
        {
            if (renderer == null) return;
            EnemyState state;
            if (host.ReplicaFindEnemy(id, out state) && state.actor == actor)
            {
                if (state.visibilityChildren == null) state.visibilityChildren = new Dictionary<Renderer, bool>();
                bool previous;
                if (!state.visibilityChildren.TryGetValue(renderer, out previous))
                {
                    state.visibilityRenderers = null;
                    state.visibilityPrimed = false;
                }
                else if (previous != visible) state.visibilityPrimed = false;
                state.visibilityChildren[renderer] = visible;
                visible &= state.visible;
            }
            if (renderer.enabled != visible) renderer.enabled = visible;
        }

        internal static void ApplyEnemyVisibility(EnemyState state)
        {
            if (state.IsMissing || state.actor == null) return;
            tk2dBaseSprite sprite = state.actor.sprite;
            if (sprite == null || sprite.renderer == null) return;
            if (state.replica != null && state.replica.rootPlayback != null)
                state.replica.rootPlayback.ObserveVisibility(state.visible && sprite.renderer.isVisible);
            bool hasShooter = state.actor.aiShooter != null;
            int hierarchyCount = state.actor.transform.hierarchyCount;
            bool cacheChanged = state.visibilityRenderers == null || state.visibilitySprite != sprite
                || state.visibilityShadowObject != state.actor.ShadowObject
                || state.visibilityHierarchyCount != hierarchyCount || state.visibilityHasShooter != hasShooter;
            bool refresh = cacheChanged || Time.unscaledTime >= state.visibilityRefreshAt;
            if (refresh)
            {
                List<Renderer> renderers = state.visibilityScratch;
                renderers.Clear();
                if (state.visibilityChildren != null)
                {
                    foreach (Renderer child in state.visibilityChildren.Keys)
                        if (child == null) renderers.Add(child);
                    foreach (Renderer child in renderers) state.visibilityChildren.Remove(child);
                    renderers.Clear();
                }
                state.actor.GetComponentsInChildren<Renderer>(true, renderers);
                if (!cacheChanged)
                {
                    cacheChanged = renderers.Count != state.visibilityRenderers.Length;
                    for (int index = 0; !cacheChanged && index < renderers.Count; index++)
                        cacheChanged = renderers[index] != state.visibilityRenderers[index];
                }
                if (cacheChanged) state.visibilityRenderers = renderers.ToArray();
                state.visibilityHasGunHandController = state.actor.GetComponentInChildren<GunHandController>(true) != null
                    || state.actor.GetComponentInParent<GunHandController>() != null;
                int kept = 0;
                for (int index = 0; index < renderers.Count; index++)
                {
                    Renderer renderer = renderers[index];
                    if (renderer == null || renderer is ParticleSystemRenderer) continue;
                    if (!state.visibilityHasGunHandController) { renderers[kept++] = renderer; continue; }
                    Transform ancestor = renderer.transform;
                    while (ancestor != null && ancestor.GetComponent<GunHandController>() == null)
                        ancestor = ancestor.parent;
                    if (ancestor == null) renderers[kept++] = renderer;
                }
                renderers.RemoveRange(kept, renderers.Count - kept);
                bool bodyChanged = state.visibilityBodyRenderers == null
                    || renderers.Count != state.visibilityBodyRenderers.Length;
                for (int index = 0; !bodyChanged && index < renderers.Count; index++)
                    bodyChanged = renderers[index] != state.visibilityBodyRenderers[index];
                if (bodyChanged)
                {
                    state.visibilityBodyRenderers = renderers.ToArray();
                    cacheChanged = true;
                }
                if (cacheChanged)
                {
                    Transform outline = sprite.transform.Find("BraveOutlineSprite");
                    state.visibilityOutline = outline != null ? outline.GetComponent<Renderer>() : null;
                    state.visibilityShadowObject = state.actor.ShadowObject;
                    state.visibilityShadow = state.visibilityShadowObject != null
                        ? state.visibilityShadowObject.GetComponent<Renderer>() : null;
                    state.visibilitySprite = sprite;
                    state.visibilityHierarchyCount = hierarchyCount;
                    state.visibilityHasShooter = hasShooter;
                    state.visibilityPrimed = false;
                }
                renderers.Clear();
                int staggerSeed = Math.Abs(state.actor.GetInstanceID()) & 31;
                state.visibilityRefreshAt = Time.unscaledTime + 2.5f + staggerSeed * 0.08f;
            }
            bool apply = !state.visibilityPrimed || state.visibilityApplied != state.visible || refresh
                || !sprite.enabled || sprite.renderer.enabled != state.visible;
            if (!sprite.enabled) sprite.enabled = true;
            float depthOffset = sprite.depthUsesTrimmedBounds && sprite.IsPerpendicular
                ? 2f * sprite.GetBounds().min.y : 0f;
            if (!state.visibilityPrimed || sprite.HeightOffGround != state.bodyHeight
                || state.visibilityDepthOffset != depthOffset
                || sprite.IsZDepthDirty || (sprite.transform.position - state.visibilityDepthPosition).sqrMagnitude > 0f)
            {
                sprite.HeightOffGround = state.bodyHeight;
                sprite.UpdateZDepth();
                state.visibilityDepthPosition = sprite.transform.position;
                state.visibilityDepthOffset = depthOffset;
            }
            if (state.visible)
            {
                if (state.visibilityOutline != null && !state.visibilityOutline.enabled) state.visibilityOutline.enabled = true;
                if (state.visibilityShadow != null && !state.visibilityShadow.enabled) state.visibilityShadow.enabled = true;
            }
            if (!apply) return;
            state.visibilityPrimed = true;
            state.visibilityApplied = state.visible;
            if (sprite.renderer.enabled != state.visible) sprite.renderer.enabled = state.visible;
            if (!state.visible)
            {
                for (int index = 0; index < state.visibilityRenderers.Length; index++)
                {
                    Renderer renderer = state.visibilityRenderers[index];
                    if (renderer != null && renderer.enabled) renderer.enabled = false;
                }
                return;
            }
            if (!hasShooter)
            {
                for (int index = 0; index < state.visibilityBodyRenderers.Length; index++)
                {
                    Renderer renderer = state.visibilityBodyRenderers[index];
                    if (renderer != null && renderer.gameObject.activeInHierarchy && !renderer.enabled)
                        renderer.enabled = true;
                }
            }
            if (state.visibilityChildren != null)
                foreach (KeyValuePair<Renderer, bool> child in state.visibilityChildren)
                    if (child.Key != null && child.Key.enabled != child.Value) child.Key.enabled = child.Value;
        }

        internal static Vector3 InterpEntity(Vector3 prev, Vector3 net, float lastPacketTime, float interval)
        {
            float sinceLast = Time.unscaledTime - lastPacketTime;
            float alpha = (sinceLast - interval) / interval;
            if (alpha <= 0f) return prev;
            if (alpha < 1f) return Vector3.LerpUnclamped(prev, net, alpha);
            Vector3 velocity = (net - prev) / interval;
            float excessSec = Mathf.Min(sinceLast - 2f * interval, 0.25f);
            return net + velocity * excessSec;
        }

        // Same contract as InterpEntity, but sampled from the entity's own
        // history when it has one: the alpha then comes from the real time
        // between the two newest samples instead of the configured 20Hz/10Hz
        // interval, which is what the plan requires when a stream jitters or
        // drops datagrams (sections 6.2/6.3).
        internal static Vector3 InterpEntityHistory(PositionSampleHistory history, Vector3 prev,
            Vector3 net, float lastPacketTime, float interval)
        {
            if (history == null || history.Count < 2)
                return InterpEntity(prev, net, lastPacketTime, interval);
            float x, y, vx, vy;
            if (!history.TrySample(Time.unscaledTime, out x, out y, out vx, out vy))
                return InterpEntity(prev, net, lastPacketTime, interval);
            return new Vector3(x, y, net.z);
        }

        // One replica's presentation state, read from the live objects (no shadow values).
        internal void MeasureReplicaPresentation(tk2dBaseSprite spr, EnemyState st)
        {
            if (spr == null || spr.renderer == null) { replicaTimingState.replicaNoGeometry++; return; }
            if (st.visible)
            {
                if (spr.renderer.enabled) replicaTimingState.replicaVisOn++;
                else replicaTimingState.replicaRendererOff++;
                if (spr.Collection == null || spr.Collection.spriteDefinitions == null
                    || spr.spriteId < 0 || spr.spriteId >= spr.Collection.spriteDefinitions.Length)
                    replicaTimingState.replicaNoGeometry++;
                else if (spr.color.a <= 0.001f) replicaTimingState.replicaAlphaZero++;
            }
            else
            {
                replicaTimingState.replicaVisOff++;
            }
        }

        // Printed once per diag line, then zeroed so the numbers describe that window only.
        internal string DescribeReplicaPresentation()
        {
            string text = "rep=on" + replicaTimingState.replicaVisOn + "/off" + replicaTimingState.replicaVisOff + "/ren" + replicaTimingState.replicaRendererOff
                + ":geo" + replicaTimingState.replicaNoGeometry + ":a0" + replicaTimingState.replicaAlphaZero;
            replicaTimingState.replicaVisOn = replicaTimingState.replicaVisOff = replicaTimingState.replicaRendererOff = replicaTimingState.replicaNoGeometry = replicaTimingState.replicaAlphaZero = 0;
            return text;
        }

        // E2: apply one enemy body frame the way the native animator does, as
        // a (collection, spriteId) pair, with every resource resolved and
        // bounds-checked before any assignment.  No native SetFrame/Play is
        // used here: the replica must show the frame without re-running
        // animation events (bullets, goop, sounds, drops).  Failures are
        // counted and reported at a bounded rate instead of being silently
        // swallowed into a long-lived broken visual.
        // Replica presentation counters (why a materialized enemy can still be invisible).
        // "materialized" and "rendered" are different facts: the fixture's hosts-only
        // enemies exist on every client as replicas and are driven every tick, yet the
        // party reports an empty room.  These four numbers separate the cases without
        // guessing: the host said hidden, the renderer is off, the body has no geometry
        // (collection), or the sprite was left fully transparent.
        // P6-1：缓存命中/未命中与真正调用 `Reinitialize()` 的次数。改前 `replicaReinitializes` 每帧
        // 每副本各加一次（86 副本 ⇒ 每秒数千次）；改后只在碰撞态变化/首次施加时加。
        internal long replicaAnimatorLookups;
        internal long replicaReinitializes;
        // #242：复制体本地动画驱动（见 `TickReplicaBody` 里"让复制体自己走帧"那段）。
        // 漂移阈值刻意放大到 6 帧：主机快照是 10Hz，`st.frameIndex` 天生滞后最多 100ms，
        // 按 2~3 帧判漂移会把采样噪声当成失步，反而制造频闪（玩家幽灵那条路径已记录过该教训）。
        // tk2d.CurrentFrame and Play can take a modulo by (length - loopStart).
        internal static bool IsReplicaLoopSectionStartValid(tk2dSpriteAnimationClip clip)
        {
            return clip != null && clip.frames != null && clip.frames.Length > 0
                && (clip.wrapMode != tk2dSpriteAnimationClip.WrapMode.LoopSection
                    || (clip.loopStart >= 0 && clip.loopStart < clip.frames.Length));
        }

        private const int ReplicaFrameDriftMax = 6;
        private const float ReplicaFrameNudgeSeconds = 0.5f;
        internal long replicaFrameNudges, replicaAnimatorEnabled;

        internal void ApplyEnemyBodyFrame(EtgMultiplayerPlugin host, int enemyId, EnemyState st, tk2dBaseSprite spr)
        {
            bool invalid = false;
            do
            {
                if (st.actor == null) return;
                // v3（附属 E）：主机这一刻**没有当前 clip** ⇒ 快照带 `frameIndex = 255` 哨兵。
                // 这一刻主机自己画的是 prefab 默认贴片，复制体**保持现状**就是最接近的还原；
                // 拿 `clip 0 第 0 帧` 去猜会把复制体摆到 `shadow_in` 第 0 帧（实测 Kill Pillars
                // 主机 77 / 客户端 278）。这里**不能**落到下面的 `Mathf.Clamp`（那会取最后一帧）。
                ReplicaRootPlayback root = st.replica != null ? st.replica.rootPlayback : null;
                // 可见性独立于片段下发。255 只保留画面，不消费下一条有效姿态的对齐机会。
                if (root != null && (!st.visible || st.frameIndex == 255))
                    root.checkOnWake = true;
                if (st.frameIndex == 255) return;
                // P6-1：动画器**缓存**在 state 上。原来每帧对每个副本做一次 `GetComponent` +
                // 一次 `GetComponentInChildren`（后者会走层级树）——86 个副本就是每帧 ~172 次查找，
                // 全是无谓功（副本的 Collider 已禁用，动画也是逐帧手工贴的）。
                // 失效条件写清楚：组件被销毁（Unity 的 `== null` 重载会命中）或 actor 换了人。
                tk2dSpriteAnimator pa = st.animator;
                if (pa == null || pa.gameObject != st.actor.gameObject)
                {
                    try
                    {
                        pa = st.actor.GetComponent<tk2dSpriteAnimator>();
                        if (pa == null) pa = st.actor.GetComponentInChildren<tk2dSpriteAnimator>();
                    }
                    catch (Exception) { return; }
                    st.animator = pa;
                    replicaAnimatorLookups++;
                }
                if (pa == null || pa.Library == null || pa.Library.clips == null)
                { invalid = true; break; }
                if (st.clipIndex >= pa.Library.clips.Length) { invalid = true; break; }
                tk2dSpriteAnimationClip clip = pa.Library.clips[st.clipIndex];
                if (clip == null || clip.frames == null || clip.frames.Length == 0
                    || (clip.wrapMode == tk2dSpriteAnimationClip.WrapMode.LoopSection
                        && (clip.loopStart < 0 || clip.loopStart >= clip.frames.Length)))
                { invalid = true; break; }
                int frameIndex = Mathf.Clamp(st.frameIndex, 0, clip.frames.Length - 1);
                tk2dSpriteAnimationFrame frame = clip.frames[frameIndex];
                if (frame == null) { invalid = true; break; }
                tk2dSpriteCollectionData collection = frame.spriteCollection != null
                    ? frame.spriteCollection
                    : (spr != null ? spr.Collection : null);
                if (collection == null || collection.spriteDefinitions == null)
                { invalid = true; break; }
                if (frame.spriteId < 0 || frame.spriteId >= collection.spriteDefinitions.Length)
                { invalid = true; break; }
                if (spr == null) return;
                // #242 修正（用户 2026-10-19 实机："boss 动画还是卡住"）：
                // 原来这里**每次快照**都把主机采到的 `frameIndex` 直接 `SetSprite` 上去，
                // 于是客机的 boss / 敌人动画被硬性锁死在**快照频率**（10Hz）——
                // 看起来就是"一跳一跳"或"卡住"。主机自己按 60fps 播，两端根本不同频。
                //
                // 改法与玩家幽灵那条已修好的路径（本文件 `ghostFrameNudgeAt` 那段，
                // "换 clip 才 Play、同 clip 内挪播放头并限流"）保持一致：
                //   * **换 clip** 才 `Play`，并把播放头跳到主机采到的相位；
                //   * 同一条 clip 内让**本地 animator 自己按本帧率走**，不再逐快照贴图；
                //   * 只有相位漂移超过阈值时才挪播放头并贴图，且逐实体限流，避免网络抖动
                //     把动画打成频闪（那条路径的注释里记着实测过的频闪原因）。
                // animator 不可用（被禁用且打不开 / 不在同一 GameObject / 无动画库）时，
                // 退回原来的逐帧贴图，行为与改动前完全一致。
                tk2dSpriteAnimator liveAnim = pa;
                // Boss intro controllers explicitly drive the authored animators while native time
                // is paused. A client-side free-running animator instead advances idle under scaled
                // time and then overwrites the streamed intro (Twins: stClip=27 but visible idle).
                // Boss replicas therefore use the authoritative clip/frame directly; frameIndex=255
                // above still means "authority has no clip", so their current presentation is kept.
                // Other enemies retain the smooth local playback introduced for #242.
                bool bossPresentation = st.actor.healthHaver != null && st.actor.healthHaver.HasHealthBar;
                if (st.guid == MeduziMuzzle.Guid
                    && host.ReplicaApplyMeduzi(enemyId, st, liveAnim, clip)) return;
                if (!bossPresentation && liveAnim != null && liveAnim.Library != null
                    && ReferenceEquals(liveAnim.gameObject, spr.gameObject))
                {
                    if (st.replica != null && (st.clientTerminal || st.inactive || st.lastPacket < -50f
                        || !liveAnim.gameObject.activeInHierarchy))
                    {
                        if (root != null) root.checkOnWake = true;
                        return;
                    }
                    bool takingOverRoot = st.replica != null && root == null && st.guid != MeduziMuzzle.Guid
                        && ReferenceEquals(liveAnim.gameObject, st.actor.gameObject)
                        && st.actor.healthHaver != null && !st.actor.healthHaver.IsBoss
                        && !CompanionAdmission.ActorIsCompanion(st.actor);
                    if (takingOverRoot)
                        root = st.replica.rootPlayback = new ReplicaRootPlayback(liveAnim, st.actor);
                    if (root != null && !root.Owns(liveAnim)) return;
                    if (!liveAnim.enabled)
                    {
                        // 造副本时统一关掉了 MonoBehaviour，animator 也一起被关；
                        // 不打开它就只能逐帧贴图，动画永远停在快照频率上。
                        if (root != null) root.checkOnWake = true;
                        liveAnim.enabled = true;
                        replicaAnimatorEnabled++;
                    }
                    bool liveClipChanged = liveAnim.CurrentClip != clip;
                    if (root != null)
                    {
                        bool first = takingOverRoot || liveClipChanged;
                        float fps = st.clipFps > 0f ? st.clipFps : clip.fps;
                        bool frozen = st.rootTimeScale == 0f || fps <= 0.001f;
                        bool wasFrozen = root.timeScale == 0f || liveAnim.ClipFps <= 0.001f;
                        root.timeScale = st.rootTimeScale;
                        bool once = clip.wrapMode == tk2dSpriteAnimationClip.WrapMode.Once;
                        bool loop = clip.wrapMode == tk2dSpriteAnimationClip.WrapMode.Loop
                            || clip.wrapMode == tk2dSpriteAnimationClip.WrapMode.RandomLoop
                            || clip.wrapMode == tk2dSpriteAnimationClip.WrapMode.LoopSection
                            || clip.wrapMode == tk2dSpriteAnimationClip.WrapMode.LoopFidget
                            || clip.wrapMode == tk2dSpriteAnimationClip.WrapMode.PingPong;
                        bool running = !frozen && !tk2dSpriteAnimator.g_Paused && BraveTime.DeltaTime > 0f
                            && clip.frames.Length > 1 && (once || loop);
                        bool wake = running && st.visible && root.checkOnWake;
                        if (wake) root.checkOnWake = false;
                        if (!running || !st.visible || wake) root.ResetProgress(frameIndex, spr);
                        bool replay = running && (loop ? !liveAnim.Playing : st.bodyFrameRewound);
                        if (first || running || !once) st.bodyFrameRewound = false;
                        if (first || replay)
                        {
                            if (first) root.BeginClip();
                            if (replay && !first && once) liveAnim.Stop();
                            liveAnim.Play(clip, 0f, st.clipFps, true);
                        }
                        else if (liveAnim.ClipFps != fps) liveAnim.ClipFps = st.clipFps;
                        // tk2d 的 PingPong 在 LateUpdate 把周期本身折回 0（即使 dt=0）。
                        // 可见的受控根仅由主机帧驱动；隐藏时仍保留原有冻结/解冻语义。
                        bool drivePingPong = clip.wrapMode == tk2dSpriteAnimationClip.WrapMode.PingPong
                            && clip.frames.Length > 1 && (st.visible || frozen);
                        root.SetPingPongPause(drivePingPong);
                        if (!drivePingPong && running && liveAnim.Playing && liveAnim.Paused) liveAnim.Resume();
                        // Freeze entry seeks once, but only a host rewind can restart a stopped Once.
                        if (!first && !replay && !(frozen && !wasFrozen))
                        {
                            if (!running) return;
                            int currentFrame = EnemyChildPlayback.ReadFrame(liveAnim);
                            if (drivePingPong || wake || !liveAnim.Playing)
                            {
                                // 重入先核对贴图和播放头。已停止的 Once 仍只跟随主机，不自行重播。
                                if (currentFrame == frameIndex && spr.spriteId == frame.spriteId
                                    && spr.Collection == collection) return;
                            }
                            else
                            {
                                bool restart = false;
                                bool stale = st.visible && root.NeedsCorrection(spr, currentFrame,
                                    frameIndex, ReplicaFrameNudgeSeconds, out restart);
                                if ((!stale && EnemyChildPlayback.Drift(currentFrame, frameIndex, clip)
                                    <= ReplicaFrameDriftMax) || Time.unscaledTime - st.replicaFrameNudgeAt
                                    < ReplicaFrameNudgeSeconds) return;
                                st.replicaFrameNudgeAt = Time.unscaledTime;
                                replicaFrameNudges++;
                                if (restart)
                                {
                                    // tk2d.Play(同片段, 0) 在 Playing 时只更新 fps。
                                    liveAnim.Stop();
                                    liveAnim.Play(clip, 0f, st.clipFps, true);
                                    replay = true;
                                }
                            }
                        }
                        EnemyChildPlayback.Seek(liveAnim, frameIndex, !first && !replay);
                        // SetFrameInternal 命中 previousFrame 会跳过写图，离屏缓存可能仍是旧图。
                        if (spr.spriteId != frame.spriteId || spr.Collection != collection)
                            spr.SetSprite(collection, frame.spriteId);
                        root.ResetProgress(frameIndex, spr);
                        root.RestoreOutlineAt(clip, frameIndex);
                        return;
                    }
                    bool enteringFreeze = !liveClipChanged && liveAnim.ClipFps != st.clipFps
                        && st.clipFps > 0f && st.clipFps <= 0.001f;
                    bool rewound = st.bodyFrameRewound;
                    st.bodyFrameRewound = false;
                    if (liveClipChanged)
                    {
                        float startTime = (clip.fps > 0f && st.frameIndex > 0)
                            ? Mathf.Min(st.frameIndex / clip.fps, (clip.frames.Length - 0.01f) / clip.fps)
                            : 0f;
                        liveAnim.Play(clip, startTime, 0f);
                        liveAnim.ClipFps = st.clipFps;
                    }
                    else if (clip.wrapMode == tk2dSpriteAnimationClip.WrapMode.Once && clip.frames.Length > 1
                        && (rewound || (enteringFreeze && !liveAnim.Playing && frameIndex < clip.frames.Length - 1)))
                    {
                        liveAnim.Stop();
                        liveAnim.Play(clip, 0f, st.clipFps, true);
                        EnemyChildPlayback.Seek(liveAnim, frameIndex, false);
                    }
                    else
                    {
                        if (liveAnim.ClipFps != st.clipFps) liveAnim.ClipFps = st.clipFps;
                        if (enteringFreeze && liveAnim.CurrentFrame != frameIndex)
                            EnemyChildPlayback.Seek(liveAnim, frameIndex, true);
                        else if (EnemyChildPlayback.Drift(liveAnim.CurrentFrame, frameIndex, clip) > ReplicaFrameDriftMax
                            && Time.unscaledTime - st.replicaFrameNudgeAt >= ReplicaFrameNudgeSeconds)
                        {
                            st.replicaFrameNudgeAt = Time.unscaledTime;
                            replicaFrameNudges++;
                            EnemyChildPlayback.Seek(liveAnim, frameIndex, true);
                        }
                    }
                    return;
                }
                if (spr.spriteId == frame.spriteId && spr.Collection == collection) return;
                spr.SetSprite(collection, frame.spriteId);
            } while (false);
            if (invalid)
            {
                replicaTimingState.enemyBodyFrameInvalid++;
                if (Time.unscaledTime - replicaTimingState.enemyBodyDiagAt > 2f
                    && st.actor != null
                    && host.ReplicaEnemyBodyDiagReported.Add(st.actor.GetInstanceID()))
                {
                    replicaTimingState.enemyBodyDiagAt = Time.unscaledTime;
                    host.ReplicaLog("Enemy body frame invalid: enemyId=" + enemyId + " clip=" + st.clipIndex
                        + " frame=" + st.frameIndex + " (total=" + replicaTimingState.enemyBodyFrameInvalid + ")");
                }
            }
        }

        // =========================================================================================
        // #207：SnakeGuy 的 vfx 子物体独立相位通道（0xC4，主机 → 全体，floor 作用域）。
        //
        // 票面 5327 的退回原文要求补一条独立子物体相位通道：子物体路径/挂点 + clip 名 + frame
        // （含局部变换），并且不得用根身体 0x10 顶替。SnakeGuy（GUID e861e59012954ab2b9b6977da85cb83c）
        // 的 vfx 子物体上有自己的 tk2dSpriteAnimator（可渲染 clip 仅 attack_vfx，19 帧 @ 12fps；
        // 根是 attack，15 帧 @ 12fps），所以这里单独为它记一份相位：
        //   * 主机：每一帧读子物体自己的 clip 名/帧/可见性/局部变换，只有变化或 30 帧心跳才发一条
        //     记录（逐实体 seq 递增，≤ MaxRecords 一条数据报）；只采样注册表里的 guid。
        //   * 客机：收到后按路径 hash 解析本端复制体上的同一个子物体，用子动画器自己的
        //     Play + SetFrame 手工贴相位（不启用副本动画器、不跑 AI），并按可见位切 renderer。
        //   * 既有 0x10 一个字节都不改：本通道是加法型，旧端在 IsCompletePacket 的 default 与
        //     IsWorldPayload 白名单两处静默丢掉它（行为退回到今天）。
        // 线上布局/量化的真源是 EtgMultiplayerEnemyChildAnimWire；本段只做采样/应用与有界计数。
        // =========================================================================================

        private const int EnemyChildAnimHeartbeatFrames = 30;
        private const float EnemyChildAnimPendingSeconds = 6f;
        private const int EnemyChildAnimPendingMax = 64;
        private const int EnemyChildAnimLogCap = 12;
        private const float EnemyChildAnimLogSeconds = 1f;

        private long enemyChildAnimSentRecords, enemyChildAnimReceived, enemyChildAnimApplied;
        private long enemyChildAnimStaleSeq, enemyChildAnimUnknownPath, enemyChildAnimUnknownClip;
        private long enemyChildAnimMissingActor, enemyChildAnimResolveFailed, enemyChildAnimIndexMismatch;
        private long enemyChildAnimRejected;

        private static uint EnemyChildAnimNowUtcMs()
        {
            return (uint)(DateTime.UtcNow.Ticks / TimeSpan.TicksPerMillisecond);
        }

        private EnemyChildAnimWire.Record GetEnemyChildAnimRecord(EtgMultiplayerPlugin host, int index)
        {
            while (host.ReplicaEnemyChildAnimBatch.Count <= index) host.ReplicaEnemyChildAnimBatch.Add(new EnemyChildAnimWire.Record());
            return host.ReplicaEnemyChildAnimBatch[index];
        }

        // 解析/缓存子物体与动画器。路径来自注册表（本票只有 SnakeGuy → vfx），找不到就保持未绑定、
        // 下一帧重试；不臆造挂点、不退化成根动画器（票面失败条：不得用根 0x10 顶替）。
        private bool BindEnemyChildAnimState(EtgMultiplayerPlugin host, EnemyState state, string path)
        {
            if (state.IsMissing || state.actor == null) return false;
            if (ReferenceEquals(state.childAnimActor, state.actor) && state.childAnimTransform != null
                && state.childAnimAnimator != null && state.childAnimSprite != null
                && state.childAnimTransform.IsChildOf(state.actor.transform))
                return true;
            Transform child = null;
            try { child = state.actor.transform.Find(path); }
            catch (Exception) { child = null; }
            if (child == null)
            {
                try
                {
                    Transform[] all = state.actor.GetComponentsInChildren<Transform>(true);
                    for (int i = 0; i < all.Length; i++)
                    {
                        if (all[i] == null) continue;
                        if (!String.Equals(all[i].name, path, StringComparison.Ordinal)) continue;
                        child = all[i];
                        break;
                    }
                }
                catch (Exception) { child = null; }
            }
            if (child == null)
            {
                enemyChildAnimResolveFailed++;
                return false;
            }
            tk2dSpriteAnimator animator = null;
            try { animator = child.GetComponent<tk2dSpriteAnimator>(); }
            catch (Exception) { animator = null; }
            if (animator == null)
            {
                try
                {
                    AIAnimator ai = child.GetComponent<AIAnimator>();
                    if (ai != null) animator = ai.spriteAnimator;
                }
                catch (Exception) { animator = null; }
            }
            tk2dBaseSprite sprite = null;
            try { sprite = child.GetComponent<tk2dBaseSprite>(); }
            catch (Exception) { sprite = null; }
            if (sprite == null && animator != null) sprite = animator.sprite;
            if (animator == null || sprite == null)
            {
                enemyChildAnimResolveFailed++;
                return false;
            }
            state.childAnimActor = state.actor;
            state.childAnimPathHash = EnemyChildAnimWire.HashText(path);
            state.childAnimTransform = child;
            state.childAnimAnimator = animator;
            state.childAnimSprite = sprite;
            if (host.ReplicaHosting) state.childAnimPrimed = false;
            return true;
        }

        internal void TrackHostEnemyChild(EtgMultiplayerPlugin host, int id, EnemyState state)
        {
            string path;
            bool found = EnemyChildAnimWire.TryGetChildPath(state.guid, out path);
            state.hostChildAnimPath = path;
            if (found)
                host.ReplicaRegisterCandidate(id, state);
            else
                host.ReplicaTrackAlternateChild((ushort)id, state.guid);
        }

        // 主机：只采样注册表里的 enemy，变化或心跳才排队；组包成功才记账（会话未开时下一帧重试）。
        internal void TickEnemyChildAnim(EtgMultiplayerPlugin host)
        {
            if (host.ReplicaCandidateCount == 0) { replicaTimingState.enemyChildAnimQueued = 0; return; }
            // 会话未开时单机不该为这一票的怪反复组包：没有接收方，广播必然失败，
            // 记账也不会前进（childAnimSentFrame 不动 → 每帧都“变化”）。直接跳过，
            // 会话一旦开始 childAnimPrimed 仍是 false，第一条变化记录会把当前相位补齐。
            if (!host.ReplicaSessionStarted) { replicaTimingState.enemyChildAnimQueued = 0; return; }
            int frame = Time.frameCount;
            foreach (KeyValuePair<int, EnemyState> kv in host.ReplicaCandidates())
            {
                EnemyState state = kv.Value;
                if (state.floor != host.ReplicaHostFloor || !BindEnemyChildAnimState(host, state, state.hostChildAnimPath)) continue;
                tk2dSpriteAnimator animator = state.childAnimAnimator;
                Transform child = state.childAnimTransform;
                if (animator == null || child == null) continue;
                tk2dSpriteAnimationClip clip = animator.CurrentClip;
                if (!IsReplicaLoopSectionStartValid(clip) || clip.name == null) continue;
                tk2dSpriteAnimation library = animator.Library;
                tk2dSpriteAnimationClip[] clips = library != null ? library.clips : null;
                if (!ReferenceEquals(state.childAnimLastClip, clip) || !ReferenceEquals(state.childAnimLastClips, clips)
                    || state.childAnimLastClipName != clip.name)
                {
                    int index = clips != null ? Array.IndexOf(clips, clip) : -1;
                    state.childAnimLastClip = clip;
                    state.childAnimLastClips = clips;
                    state.childAnimLastClipName = clip.name;
                    state.childAnimLastClipHash = EnemyChildAnimWire.HashText(clip.name);
                    state.childAnimLastClipIndex = index >= 0 && index <= byte.MaxValue ? (byte)index : (byte)0;
                }
                uint clipHash = state.childAnimLastClipHash;
                byte clipIndex = state.childAnimLastClipIndex;
                int frameIndex = Mathf.Clamp(animator.CurrentFrame, 0, clip.frames.Length - 1);
                bool visible = false;
                tk2dBaseSprite sprite = state.childAnimSprite;
                if (sprite != null && sprite.renderer != null)
                    visible = sprite.renderer.enabled && sprite.gameObject.activeInHierarchy;
                Vector3 localPosition = child.localPosition;
                Vector3 localEuler = child.localEulerAngles;
                Vector3 localScale = child.localScale;
                short x = EnemyChildAnimWire.QuantizePosition(localPosition.x);
                short y = EnemyChildAnimWire.QuantizePosition(localPosition.y);
                short z = EnemyChildAnimWire.QuantizePosition(localPosition.z);
                short rot = EnemyChildAnimWire.QuantizeRotationZ(localEuler.z);
                short scale = EnemyChildAnimWire.QuantizeScale(localScale.x);
                bool changed = !state.childAnimPrimed
                    || state.childAnimClipHash != clipHash
                    || state.childAnimClipIndex != clipIndex
                    || state.childAnimFrame != (byte)frameIndex
                    || state.childAnimVisible != visible
                    || state.childAnimX != x || state.childAnimY != y || state.childAnimZ != z
                    || state.childAnimRot != rot || state.childAnimScale != scale;
                bool heartbeat = frame - state.childAnimSentFrame >= EnemyChildAnimHeartbeatFrames;
                if (!changed && !heartbeat) continue;
                if (replicaTimingState.enemyChildAnimQueued >= EnemyChildAnimWire.MaxRecords) FlushEnemyChildAnimBatch(host);
                EnemyChildAnimWire.Record record = GetEnemyChildAnimRecord(host, replicaTimingState.enemyChildAnimQueued);
                record.id = (ushort)kv.Key;
                record.pathHash = state.childAnimPathHash;
                record.clipHash = clipHash;
                record.clipIndex = clipIndex;
                record.frame = (byte)frameIndex;
                record.flags = (byte)(EnemyChildAnimWire.FlagClipValid
                    | (visible ? EnemyChildAnimWire.FlagVisible : 0)
                    | EnemyChildAnimWire.FlagTransformValid);
                record.x = x;
                record.y = y;
                record.z = z;
                record.rot = rot;
                record.scale = scale;
                record.seq = state.childAnimSeq + 1u;
                record.hostUtcMs = EnemyChildAnimNowUtcMs();
                replicaTimingState.enemyChildAnimQueued++;
            }
            FlushEnemyChildAnimBatch(host);
        }

        private void FlushEnemyChildAnimBatch(EtgMultiplayerPlugin host)
        {
            int queued = replicaTimingState.enemyChildAnimQueued;
            replicaTimingState.enemyChildAnimQueued = 0;
            int start = 0;
            while (start < queued)
            {
                int count = Math.Min(EnemyChildAnimWire.MaxRecords, queued - start);
                byte[] packet = EnemyChildAnimWire.Build(EtgMultiplayerPlugin.ReplicaProtocolRevision, host.ReplicaEnemyChildAnimBatch, start, count);
                if (packet == null) break;
                if (!host.ReplicaBroadcast(packet)) break;   // 会话未开：不留账，下一帧重来
                for (int i = 0; i < count; i++) CommitEnemyChildAnimHost(host, host.ReplicaEnemyChildAnimBatch[start + i]);
                enemyChildAnimSentRecords += count;
                start += count;
            }
        }

        private void CommitEnemyChildAnimHost(EtgMultiplayerPlugin host, EnemyChildAnimWire.Record record)
        {
            EnemyState state;
            if (!host.ReplicaFindEnemy(record.id, out state) || state.IsMissing) return;
            state.childAnimPathHash = record.pathHash;
            state.childAnimClipHash = record.clipHash;
            state.childAnimClipIndex = record.clipIndex;
            state.childAnimFrame = record.frame;
            state.childAnimVisible = (record.flags & EnemyChildAnimWire.FlagVisible) != 0;
            state.childAnimX = record.x;
            state.childAnimY = record.y;
            state.childAnimZ = record.z;
            state.childAnimRot = record.rot;
            state.childAnimScale = record.scale;
            state.childAnimSeq = record.seq;
            state.childAnimHostUtcMs = record.hostUtcMs;
            state.childAnimSentFrame = Time.frameCount;
            state.childAnimPrimed = true;
        }

        internal void HandleEnemyChildAnim(EtgMultiplayerPlugin host, byte[] data)
        {
            if (!host.ReplicaIsClient) return;
            if (!EnemyChildAnimWire.Validate(data, EtgMultiplayerPlugin.ReplicaProtocolRevision)) { enemyChildAnimRejected++; return; }
            int count = data[EnemyChildAnimWire.CountOffset];
            for (int i = 0; i < count; i++)
            {
                EnemyChildAnimWire.Record record = host.ReplicaEnemyChildAnimScratchRecord;
                if (!EnemyChildAnimWire.ReadRecord(data, i, record)) continue;
                enemyChildAnimReceived++;
                int id = record.id;
                EnemyState state;
                AIActor actor = null;
                if (host.ReplicaFindEnemy(id, out state) && !state.IsMissing) actor = state.actor;
                if (actor == null) { DeferEnemyChildAnim(host, record); continue; }
                ApplyEnemyChildAnimRecord(host, id, state, actor, record);
            }
        }

        private void DeferEnemyChildAnim(EtgMultiplayerPlugin host, EnemyChildAnimWire.Record record)
        {
            enemyChildAnimMissingActor++;
            PendingEnemyChildAnim existing;
            if (host.ReplicaEnemyChildAnimPending.TryGetValue(record.id, out existing)
                && !EtgMultiplayerPlugin.ReplicaSequenceIsNewer(record.seq, existing.seq)) return;
            if (!host.ReplicaEnemyChildAnimPending.ContainsKey(record.id)
                && host.ReplicaEnemyChildAnimPending.Count >= EnemyChildAnimPendingMax) return;
            PendingEnemyChildAnim pending = new PendingEnemyChildAnim();
            pending.pathHash = record.pathHash;
            pending.clipHash = record.clipHash;
            pending.clipIndex = record.clipIndex;
            pending.frame = record.frame;
            pending.flags = record.flags;
            pending.x = record.x;
            pending.y = record.y;
            pending.z = record.z;
            pending.rot = record.rot;
            pending.scale = record.scale;
            pending.seq = record.seq;
            pending.hostUtcMs = record.hostUtcMs;
            pending.until = Time.unscaledTime + EnemyChildAnimPendingSeconds;
            host.ReplicaEnemyChildAnimPending[record.id] = pending;
        }

        // 定义比读数晚到（新实体的 MsgEnemySpawn 晚一个往返）：建出镜像时把等着的那条落上去。
        internal void ApplyPendingEnemyChildAnim(EtgMultiplayerPlugin host, int id, AIActor actor)
        {
            if (actor == null) return;
            PendingEnemyChildAnim pending;
            if (!host.ReplicaEnemyChildAnimPending.TryGetValue(id, out pending)) return;
            host.ReplicaEnemyChildAnimPending.Remove(id);
            if (Time.unscaledTime >= pending.until) return;
            EnemyState state;
            if (!host.ReplicaFindEnemy(id, out state) || state.IsMissing) return;
            EnemyChildAnimWire.Record record = host.ReplicaEnemyChildAnimScratchRecord;
            record.id = (ushort)id;
            record.pathHash = pending.pathHash;
            record.clipHash = pending.clipHash;
            record.clipIndex = pending.clipIndex;
            record.frame = pending.frame;
            record.flags = pending.flags;
            record.x = pending.x;
            record.y = pending.y;
            record.z = pending.z;
            record.rot = pending.rot;
            record.scale = pending.scale;
            record.seq = pending.seq;
            record.hostUtcMs = pending.hostUtcMs;
            ApplyEnemyChildAnimRecord(host, id, state, actor, record);
        }

        internal void TickPendingEnemyChildAnim(EtgMultiplayerPlugin host, float dt)
        {
            replicaTimingState.enemyChildAnimPendingTimer += dt;
            if (replicaTimingState.enemyChildAnimPendingTimer < 0.5f) return;
            replicaTimingState.enemyChildAnimPendingTimer = 0f;
            if (host.ReplicaEnemyChildAnimPending.Count == 0) return;
            host.ReplicaEnemyChildAnimScratch.Clear();
            foreach (KeyValuePair<int, PendingEnemyChildAnim> kv in host.ReplicaEnemyChildAnimPending)
                if (Time.unscaledTime >= kv.Value.until) host.ReplicaEnemyChildAnimScratch.Add(kv.Key);
            for (int i = 0; i < host.ReplicaEnemyChildAnimScratch.Count; i++) host.ReplicaEnemyChildAnimPending.Remove(host.ReplicaEnemyChildAnimScratch[i]);
            host.ReplicaEnemyChildAnimScratch.Clear();
        }

        // 客机落写：clip 名 hash 是真源（clipIndex 交叉校验）、seq 拒乱序，Play+SetFrame 手工贴帧，
        // 不启用副本动画器、不跑 AI；可见位与局部变换照抄权威端。
        private void ApplyEnemyChildAnimRecord(EtgMultiplayerPlugin host, int id, EnemyState state, AIActor actor,
            EnemyChildAnimWire.Record record)
        {
            if (actor == null || state.IsMissing) return;
            string path;
            if (!EnemyChildAnimWire.TryGetChildPath(state.guid, out path))
            {
                enemyChildAnimUnknownPath++;
                return;
            }
            if (record.pathHash != EnemyChildAnimWire.HashText(path))
            {
                enemyChildAnimUnknownPath++;
                return;
            }
            if (!BindEnemyChildAnimState(host, state, path)) return;
            if (state.childAnimPrimed && !EtgMultiplayerPlugin.ReplicaSequenceIsNewer(record.seq, state.childAnimSeq))
            {
                enemyChildAnimStaleSeq++;
                return;
            }
            tk2dSpriteAnimator animator = state.childAnimAnimator;
            tk2dSpriteAnimationClip clip = null;
            bool clipValid = (record.flags & EnemyChildAnimWire.FlagClipValid) != 0;
            if (clipValid)
            {
                if (animator == null || animator.Library == null || animator.Library.clips == null)
                {
                    enemyChildAnimUnknownClip++;
                    return;
                }
                tk2dSpriteAnimationClip[] clips = animator.Library.clips;
                for (int i = 0; i < clips.Length; i++)
                {
                    if (clips[i] == null || clips[i].name == null) continue;
                    if (EnemyChildAnimWire.HashText(clips[i].name) != record.clipHash) continue;
                    clip = clips[i];
                    break;
                }
                if (!IsReplicaLoopSectionStartValid(clip))
                {
                    enemyChildAnimUnknownClip++;
                    return;
                }
                if (clips.Length > 0)
                {
                    int expected = Array.IndexOf(clips, clip);
                    if (expected >= 0 && expected != record.clipIndex) enemyChildAnimIndexMismatch++;
                }
                int frameIndex = Mathf.Clamp((int)record.frame, 0, clip.frames.Length - 1);
                try
                {
                    // 只在换 clip 时 Play：同一 clip 内逐条 SetFrame 贴相位，避免每包重播动画事件。
                    if (animator.CurrentClip != clip) animator.Play(clip);
                    animator.SetFrame(frameIndex, false);
                }
                catch (Exception)
                {
                    enemyChildAnimUnknownClip++;
                    return;
                }
                state.childAnimClipHash = record.clipHash;
                state.childAnimClipIndex = record.clipIndex;
                state.childAnimFrame = (byte)frameIndex;
            }
            if ((record.flags & EnemyChildAnimWire.FlagVisible) != 0)
            {
                if (state.childAnimSprite != null && state.childAnimSprite.renderer != null)
                    state.childAnimSprite.renderer.enabled = true;
                state.childAnimVisible = true;
            }
            else
            {
                if (state.childAnimSprite != null && state.childAnimSprite.renderer != null)
                    state.childAnimSprite.renderer.enabled = false;
                state.childAnimVisible = false;
            }
            if ((record.flags & EnemyChildAnimWire.FlagTransformValid) != 0 && state.childAnimTransform != null)
            {
                Transform child = state.childAnimTransform;
                child.localPosition = new Vector3(
                    EnemyChildAnimWire.DequantizePosition(record.x),
                    EnemyChildAnimWire.DequantizePosition(record.y),
                    EnemyChildAnimWire.DequantizePosition(record.z));
                float scale = EnemyChildAnimWire.DequantizeScale(record.scale);
                if (scale > 0f) child.localScale = new Vector3(scale, scale, scale);
                child.localRotation = Quaternion.Euler(0f, 0f, EnemyChildAnimWire.DequantizeRotationZ(record.rot));
                state.childAnimX = record.x;
                state.childAnimY = record.y;
                state.childAnimZ = record.z;
                state.childAnimRot = record.rot;
                state.childAnimScale = record.scale;
            }
            state.childAnimPathHash = record.pathHash;
            state.childAnimSeq = record.seq;
            state.childAnimHostUtcMs = record.hostUtcMs;
            state.childAnimAppliedUtcMs = EnemyChildAnimNowUtcMs();
            state.childAnimPrimed = true;
            enemyChildAnimApplied++;
            LogEnemyChildAnimClient(host, id, state);
        }

        private void LogEnemyChildAnimClient(EtgMultiplayerPlugin host, int id, EnemyState state)
        {
            if (replicaTimingState.enemyChildAnimLogLines >= EnemyChildAnimLogCap) return;
            float now = Time.unscaledTime;
            float last;
            if (host.ReplicaEnemyChildAnimLogAt.TryGetValue(id, out last) && now - last < EnemyChildAnimLogSeconds) return;
            host.ReplicaEnemyChildAnimLogAt[id] = now;
            replicaTimingState.enemyChildAnimLogLines++;
            host.ReplicaLog("ENEMY-CHILD-ANIM key=" + id
                + " clip=" + state.childAnimClipHash.ToString("X8")
                + " index=" + state.childAnimClipIndex
                + " frame=" + state.childAnimFrame
                + " visible=" + (state.childAnimVisible ? 1 : 0)
                + " seq=" + state.childAnimSeq
                + " hostUtcMs=" + state.childAnimHostUtcMs
                + " appliedUtcMs=" + state.childAnimAppliedUtcMs);
        }

        // 楼层/会话级清理：与 ResetEnemyHealthState 同一处调用（逐实体表按层重开）。
        internal void ResetEnemyChildAnimState(EtgMultiplayerPlugin host)
        {
            replicaTimingState.enemyChildAnimQueued = 0;
            host.ReplicaClearCandidates();
            host.ReplicaEnemyChildAnimPending.Clear();
            host.ReplicaEnemyChildAnimScratch.Clear();
            host.ReplicaEnemyChildAnimLogAt.Clear();
            replicaTimingState.enemyChildAnimPendingTimer = 0f;
        }

        internal string DescribeEnemyChildAnim(EtgMultiplayerPlugin host)
        {
            return "echild[tx=" + enemyChildAnimSentRecords
                + ":rx" + enemyChildAnimReceived
                + ":app" + enemyChildAnimApplied
                + ":stale" + enemyChildAnimStaleSeq
                + ":nopath" + enemyChildAnimUnknownPath
                + ":noclip" + enemyChildAnimUnknownClip
                + ":noactor" + enemyChildAnimMissingActor
                + ":resolve" + enemyChildAnimResolveFailed
                + ":idx" + enemyChildAnimIndexMismatch
                + ":rej" + enemyChildAnimRejected
                + ":pend" + host.ReplicaEnemyChildAnimPending.Count
                + ":log" + replicaTimingState.enemyChildAnimLogLines + "]";
        }
    }
}
#endif
