using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // CacheCensus reads these exact per-plugin fields and the declared fields of its tail.
        private sealed class GullOutroTailState
        {
            internal readonly Dictionary<int, GatlingGullOutroDoer> gullOutroWaiting = new Dictionary<int, GatlingGullOutroDoer>();
            internal readonly Dictionary<int, GullOutroPlayback.GullOutroPending> gullOutroPending = new Dictionary<int, GullOutroPlayback.GullOutroPending>();
            internal readonly VisualWireScratch<GullOutroWire.Part> gullPartBuffer =
                new VisualWireScratch<GullOutroWire.Part>(GullOutroWire.MaxParts);
            internal readonly List<GullOutroWire.Part> gullSampleParts = new List<GullOutroWire.Part>();
            internal readonly List<byte> gullBirdKeys = new List<byte>();
            internal readonly HashSet<byte> gullUsedBirds = new HashSet<byte>();
            internal readonly List<int> gullOutroIds = new List<int>();
            internal float gullOutroAt;
        }

        private readonly GullOutroTailState gullOutroTailState = new GullOutroTailState();
        private readonly Dictionary<int, GullOutroPlayback.GullOutroSource> gullOutroSources = new Dictionary<int, GullOutroPlayback.GullOutroSource>();
        private readonly Dictionary<int, GullOutroPlayback.GullOutroReplica> gullOutroReplicas = new Dictionary<int, GullOutroPlayback.GullOutroReplica>();
        private readonly HashSet<int> gullOutroFinished = new HashSet<int>();
        // Only borrowed by synchronous encoders. The packets they return own their
        // bytes; never put these input buffers into pending or replay state.
        private sealed class VisualWireScratch<T>
        {
            private readonly T[][] byCount;

            internal VisualWireScratch(int maximum)
            {
                byCount = new T[maximum + 1][];
            }

            internal T[] Get(int count)
            {
                // Preserve encoder behavior for oversized inputs without caching them.
                if (count >= byCount.Length) return new T[count];
                return byCount[count] ?? (byCount[count] = new T[count]);
            }

            internal T[] Copy(List<T> source)
            {
                T[] result = Get(source.Count);
                source.CopyTo(result);
                return result;
            }
        }

        private uint gullOutroSequence;
        private int gullOutroErrors, gullOutroFrames;

        internal struct GullOutroCrowSnapshot
        {
            public int id;
            public int crows;
            public int visible;
            public int firstSprite;
            public uint sequence;
            public bool found;
        }

        // A stack-only view of this plugin's existing storage and private services.
        internal struct GullOutroPort
        {
            private readonly EtgMultiplayerPlugin owner;
            internal GullOutroPort(EtgMultiplayerPlugin owner) { this.owner = owner; }
            internal Dictionary<int, GatlingGullOutroDoer> Waiting { get { return owner.gullOutroTailState.gullOutroWaiting; } }
            internal Dictionary<int, GullOutroPlayback.GullOutroPending> Pending { get { return owner.gullOutroTailState.gullOutroPending; } }
            internal List<GullOutroWire.Part> SampleParts { get { return owner.gullOutroTailState.gullSampleParts; } }
            internal List<byte> BirdKeys { get { return owner.gullOutroTailState.gullBirdKeys; } }
            internal HashSet<byte> UsedBirds { get { return owner.gullOutroTailState.gullUsedBirds; } }
            internal List<int> Ids { get { return owner.gullOutroTailState.gullOutroIds; } }
            internal float SampleAt
            {
                get { return owner.gullOutroTailState.gullOutroAt; }
                set { owner.gullOutroTailState.gullOutroAt = value; }
            }
            internal GullOutroWire.Part[] CopyParts(List<GullOutroWire.Part> parts) { return owner.gullOutroTailState.gullPartBuffer.Copy(parts); }
            internal Dictionary<int, GullOutroPlayback.GullOutroSource> Sources { get { return owner.gullOutroSources; } }
            internal Dictionary<int, GullOutroPlayback.GullOutroReplica> Replicas { get { return owner.gullOutroReplicas; } }
            internal HashSet<int> Finished { get { return owner.gullOutroFinished; } }
            internal bool IsClient { get { return owner.IsClient; } }
            internal bool SessionStarted { get { return owner.sessionStarted; } }
            internal bool Hosting { get { return owner.hosting; } }
            internal bool TryGetCorpse(int id, out GameObject corpse) { return owner.corpseObjectByEntity.TryGetValue(id, out corpse); }
            internal void BroadcastWorldPacket(byte[] packet) { owner.BroadcastWorldPacket(packet); }
            internal void LogBoth(string message) { owner.LogBoth(message); }
            internal uint NextSequence()
            {
                if (++owner.gullOutroSequence == 0) ++owner.gullOutroSequence;
                return owner.gullOutroSequence;
            }
            internal int RecordError() { return ++owner.gullOutroErrors; }
            internal int RecordDraw() { return ++owner.gullOutroFrames; }
        }

        // Share the Beholster resource checks without copying its collection table.
        internal struct GullSpriteTemplate
        {
            private readonly ChargeTemplate template;
            internal GullSpriteTemplate(tk2dSprite sprite)
            {
                template = new ChargeTemplate { source = sprite, valid = sprite != null && sprite.renderer != null };
            }
            internal bool valid { get { return template != null && template.valid; } }
            internal tk2dSprite source { get { return template.source; } }
            internal Dictionary<uint, tk2dSpriteCollectionData> collections { get { return template.collections; } }
            internal void AddCollection(tk2dSpriteCollectionData collection) { AddChargeCollection(template, collection); }
            internal static bool CreatesCollider(tk2dSpriteDefinition definition) { return ChargeCreatesCollider(definition); }
            internal static void DestroySprite(tk2dSprite sprite) { DestroyChargeSprite(sprite); }
        }

        private bool RegisterGullOutroSource(int id, GameObject corpse)
        { return GullOutroPlayback.RegisterGullOutroSource(new GullOutroPort(this), id, corpse); }
        private void RegisterGullOutroReplica(int id, GameObject corpse)
        { GullOutroPlayback.RegisterGullOutroReplica(new GullOutroPort(this), id, corpse); }
        private void TickGullOutro() { GullOutroPlayback.TickGullOutro(new GullOutroPort(this)); }
        private void HandleGullOutro(byte[] packet) { GullOutroPlayback.HandleGullOutro(new GullOutroPort(this), packet); }
        private void ClearGullOutro() { GullOutroPlayback.ClearGullOutro(new GullOutroPort(this)); }
        internal GullOutroCrowSnapshot SnapshotGullOutroCrowForActor(AIActor actor)
        { return GullOutroPlayback.SnapshotGullOutroCrowForActor(new GullOutroPort(this), SnapshotBossIntroIdForActor(actor)); }

        // Boss death sequences (BulletKing/Blobulord/Helicopter/TankTreader/…)
        // use ManualDeathHandling: the generic death chain never runs and a
        // dedicated death controller stages a multi-phase show (death clip ->
        // serial explosions -> final big explosion).  The controller is a
        // serialized component on the enemy prefab, so the client's frozen
        // replica carries it - including its VFX prefab references.  The host
        // marks boss deaths in the remove packet; the client then simply
        // invokes the controller's own death coroutine on the replica, which
        // replays the full native show without any per-boss protocol.
        private const byte DeathFlagsBoss = 0x01;

        private long bossDeathShows;

        // Host side: does this dying enemy stage its own death show?
        private static bool HasManualDeathShow(AIActor actor)
        {
            if (actor == null || actor.healthHaver == null) return false;
            // #111 Convict Past: BossFinalConvictDeathController deliberately does NOT set
            // ManualDeathHandling (BossFinalConvictDeathController.cs:5-8). It only subscribes
            // OnPreDeath and forwards the boss transform to ConvictPastController.OnBossKilled, while
            // HealthHaver's ordinary death chain still runs. Admitting it here is what tells the
            // client "this end stages the ending", and the dedicated branch below replays it; the
            // actor's own health chain is unaffected because this flag is only a dispatch decision.
            if (actor.GetComponent("BossFinalConvictDeathController") != null) return true;
            if (actor.GetComponent("BossFinalRobotDeathController") != null) return true;
            if (!actor.healthHaver.ManualDeathHandling) return false;
            // Companion/self-destruct enemies also use the flag but their
            // handlers are behavioral, not shows; only dedicated death
            // controllers stage shows.
            return actor.GetComponent("BulletKingDeathController") != null
                || actor.GetComponent("BlobulordDeathController") != null
                || actor.GetComponent("HelicopterDeathController") != null
                || actor.GetComponent("TankTreaderDeathController") != null
                || actor.GetComponent("BunkerBossDeathController") != null
                || actor.GetComponent("GunonDeathController") != null
                || actor.GetComponent("MeduziDeathController") != null
                || actor.GetComponent("BossFinalGuideDeathController") != null
                || actor.GetComponent("DemonWallDeathController") != null
                || actor.GetComponent("GiantPowderSkullDeathController") != null
                // #94 鼠王：`ResourcefulRatDeathController` 与上面这些同形——`Start()` 里
                // `ManualDeathHandling = true` 并订阅 `OnPreDeath`
                // （decompiled/ResourcefulRatDeathController.cs:8-9），`OnBossDeath` 启
                // `BossDeathCR` 播 move/dodge/pitfall。缺这一条时它进不了 `removeBossDeathIds`，
                // 移除包不带 `DeathFlagsBoss`，客机的 `ReplayBossDeathShow` 根本不触发——
                // 客机实测 `ratGoneFrame=4483 lastClip=-`（窗口 `_94native1`）。
                // 客机**不能**走通用反射入口：`BossDeathCR` 头三句的前提只有真实鼠王房成立
                // （`FindObjectOfType<ResourcefulRatBossRoomController>` 无 null 保护、
                // `OpenGrate`/`EnablePitfalls` 是权威写、副本 `ParentRoom` 为 null），
                // 所以走下面的专用重放，与 Meduzi/Convict 同一条路径。
                || actor.GetComponent("ResourcefulRatDeathController") != null
                // #95 N4：`MetalGearRatDeathController.Start()` 也是
                // `ManualDeathHandling = true` + 订阅 `OnPreDeath`
                // （decompiled/MetalGearRatDeathController.cs:19-20），与鼠王同形。
                // 缺这一条时它的移除包不带 `DeathFlagsBoss`，客机 `ReplayBossDeathShow`
                // 根本不触发。客机**不能**走通用反射入口：`OnDeathCR` 里
                // `WarpToPoint` 传送全部玩家、`TransformToDestroyedRoom` 改房间状态、
                // `Instantiate(PunchoutMinigamePrefab)` 起拳击小游戏
                // （`:107`/`:106`/`:113-115`），全是权威写。所以走专用重放，
                // 与 Meduzi/鼠王同一条路径。
                || actor.GetComponent("MetalGearRatDeathController") != null
                || actor.GetComponent("InfinilichDeathController") != null
                || actor.GetComponent("LichDeathController") != null
                || actor.GetComponent("MegalichDeathController") != null
                || actor.GetComponent("BossFinalRogueDeathController") != null
                || actor.GetComponent("BossFinalMarineDeathController") != null
                || actor.GetComponent("AgunimDeathController") != null;
        }

        // R5 (plan 8.5.4, E02): a boss presentation is a retiring visual like any
        // other, so it must be reclaimed on every exit - including the two paths the
        // old code left hanging: a replica whose prefab carries no death controller
        // (or a controller without a recognisable entry) kept its frozen body
        // forever.  The show itself is staged over several phases, so the watchdog
        // bound is generous but finite, and it is the only thing that can destroy a
        // body the show forgot.
        private const float BossShowDeadlineSeconds = 6f;

        private void ReplayBossDeathShow(EnemyState st)
        {
            ObserveOldKingReplay(st);
            if (st == null || st.actor == null)
            {
                retiringVisuals.Dispose(0, RetiringVisualReason.MissingEntry, Time.unscaledTime);
                return;
            }
            AIActor actor = st.actor;
            foreach (HelicopterDeathLease helicopter in helicopterDeaths.Values)
                if (ReferenceEquals(helicopter.Actor, actor)) return;
            int token = actor.gameObject != null ? actor.gameObject.GetInstanceID() : 0;
            if (!retiringVisuals.Begin(token, Time.unscaledTime))
            {
                // A duplicate terminal must not leak a second boss body.
                if (actor.gameObject != null) UnityEngine.Object.Destroy(actor.gameObject);
                return;
            }
            if (st.replica != null && st.replica.rootPlayback != null) st.replica.rootPlayback.Restore();
            Component controller = null;
            try
            {
                // Locate the death controller the prefab shipped.
                foreach (Component candidate in actor.GetComponents<Component>())
                {
                    if (candidate == null) continue;
                    string name = candidate.GetType().Name;
                    if (name.EndsWith("DeathController")) { controller = candidate; break; }
                }
                if (controller == null)
                {
                    // No visual entry at all: the body is reclaimed immediately
                    // instead of waiting for a show that cannot come (E02).
                    LogBoth("boss death show: no controller on " + st.guid + "; reclaiming the replica");
                    RetireBossBody(actor, token, RetiringVisualReason.MissingEntry);
                    return;
                }

                // HealthHaver.ManualDeathHandling must be true for the native
                // end-of-sequence logic (FinalizeDeath etc.) not to fight the
                // show; the replica's frozen animator gets one last job.
                if (actor.healthHaver != null) actor.healthHaver.ManualDeathHandling = true;

                // #77 子弹王：它的原生 show 要推进作者级 King Sprite（0xAD 镜像把它藏了），
                // 再由同一棵子树例化王座与死亡灯光。进入控制器之前把这套动画器还给原生链路。
                PrepareBulletKingNativeDeathShow(actor, controller, st);

                // Gunon's 14.9-second native show must not inherit the old six-second cutoff.
                // Drive its original enumerator on the plugin so native body destruction cannot
                // silently kill the watchdog and leak the retiring-visual token.
                if (controller.GetType().Name == "GunonDeathController")
                {
                    ReplayGunonDeathShow(actor, controller, token);
                    return;
                }

                if (controller.GetType().Name == "MeduziDeathController")
                {
                    ReplayMeduziDeathShow(actor, token, st.wireId);
                    return;
                }

                // #94 鼠王钻地：原版 `BossDeathCR`（decompiled/ResourcefulRatDeathController.cs:25-70）
                // 的三处前提只有真实鼠王房成立，客机这边三处全不成立：
                //   * `Object.FindObjectOfType<ResourcefulRatBossRoomController>().OpenGrate()`
                //     —— 无 null 保护，arena 没有该组件；上一轮直接放行就是崩在这一行
                //     （窗口 `goal-20261103-i94burrow2`，`NullReferenceException at <BossDeathCR>`）。
                //   * `OpenGrate`/`EnablePitfalls` 本身是**权威写**：房间 `npcSealState`、连接门的
                //     `KeepBossDoorSealed`、`Dungeon.data` 4×4 格 `fallingPrevented`（:73-97）。
                //   * `base.aiActor.ParentRoom.area` —— 副本不走 `ConfigureOnPlacement`，`ParentRoom` 是 null。
                // 所以客机不进入原生协程，只按原版时间轴重放格栅、三个身体剪辑与那段位移，与 Meduzi/Convict
                // 同一条"专用重放"路径；房间/地牢/击杀镜头三项原版副作用不在此端伪造。
                if (controller.GetType().Name == "ResourcefulRatDeathController")
                {
                    EnemyDeathPlayback playback = new EnemyDeathPlayback { body = actor.gameObject,
                        routine = ReplayRatBurrowDeathShowRoutine(actor, token) };
                    activeEnemyDeaths.Add(token, playback);
                    StartCoroutine(playback.routine);
                    return;
                }

                // #95 N4 鼠王机甲：原生 `OnBossDeath`（`decompiled/MetalGearRatDeathController.cs:34-40`）
                // 播 `death`、`PlayVfx("death")` 并并行启动爆炸与后继导演。
                // 真正会毁掉客机的是随后的 `OnDeathCR`（`:60-126`）：`WarpToPoint` 传送全部玩家、
                // `TransformToDestroyedRoom` 改房间、`Instantiate(PunchoutMinigamePrefab)` 起拳击。
                // 客机只重放身体；具名震屏走 0xD1，直接生成的爆炸走 0xB5，不重复造。
                if (controller.GetType().Name == "MetalGearRatDeathController")
                {
                    EnemyDeathPlayback playback = new EnemyDeathPlayback { body = actor.gameObject,
                        routine = ReplayMechDeathShowRoutine(actor, token) };
                    activeEnemyDeaths.Add(token, playback);
                    StartCoroutine(playback.routine);
                    return;
                }

                // M4 (#98/#102): the generic reflection entry below is NOT safe for a death
                // controller whose OnBossDeath also runs the next-stage director. Refuse it and
                // reclaim the body instead of entering it. Whitelisting them (M1) before this
                // guard would hand the client a director that rewrites its own players' state.
                // #110 Hunter Past: the authored chain ends in GuidePastController.OnBossKilled,
                // which writes KILLED_PAST and moves the local players. The dedicated replay keeps
                // the death show and native HandleBossKilled visuals, but fences its three persistent
                // writes and never runs the companion-damaging OnBossDeath on this replica.
                if (controller.GetType().Name == "BossFinalGuideDeathController")
                {
                    ReplayGuideDeathShow(actor, controller, token);
                    return;
                }
                // #111 Convict Past: the controller has no death show of its own; its entire
                // OnBossDeath is `ConvictPastController.OnBossKilled(bossTransform)`, and that
                // ending (Baldo, car, exhaust, headlights, drive-off, credits) is the authored
                // presentation. Name it explicitly because HealthHaver.ManualDeathHandling is false
                // here, so the generic reflection entry below would never find an entry method.
                if (controller.GetType().Name == "BossFinalConvictDeathController")
                {
                    ReplayConvictDeathShow(actor, controller, token);
                    return;
                }
                if (controller.GetType().Name == "HelicopterDeathController")
                {
                    ReplayHelicopterDeathShow(actor, controller, token);
                    return;
                }
                if (DeathDirectorUnsafeOnReplica(controller.GetType().Name))
                {
                    RefuseBossDeathDirector(actor, controller, token);
                    return;
                }

                // Fire the controller's staged entry: most use OnPreDeath
                // (private, invoked by HealthHaver); find any zero-arg void
                // method or coroutine named like the death entry.
                foreach (MethodInfo method in controller.GetType().GetMethods(
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                {
                    if (method.DeclaringType == typeof(object)
                        || method.DeclaringType == typeof(MonoBehaviour)
                        || method.DeclaringType.FullName.StartsWith("Brave.")
                        || (method.Name != "OnBossDeath" && method.Name != "OnDeath"
                            && method.Name != "StartDeathSequence")) continue;
                    ParameterInfo[] parameters = method.GetParameters();
                    if (parameters.Length > 1) continue;
                    object[] args = parameters.Length == 1
                        ? new object[] { Vector2.up } : new object[0];
                    object result = method.Invoke(controller, args);
                    bossDeathShows++;
                    LogBoth("boss death show started via " + controller.GetType().Name
                        + "." + method.Name);
                    if (result is IEnumerator)
                        actor.StartCoroutine((IEnumerator)result);
                    // The show's staging may or may not destroy the frozen replica;
                    // the watchdog makes the release unconditional and records which
                    // of the two happened.
                    // The native show destroys the actor. A coroutine on that actor would die with
                    // it before reaching RetireBossBody, leaving its ledger token active forever.
                    // The persistent plugin owns only the watchdog, not the authored show.
                    EnemyDeathPlayback playback = new EnemyDeathPlayback { body = actor.gameObject,
                        routine = WatchBossDeathShow(actor, token) };
                    activeEnemyDeaths.Add(token, playback);
                    StartCoroutine(playback.routine);
                    return;
                }
                LogBoth("boss death show: no death entry on " + controller.GetType().Name
                    + "; reclaiming the replica");
                RetireBossBody(actor, token, RetiringVisualReason.MissingEntry);
            }
            catch (Exception e)
            {
                LogBoth("boss death show failed: guid=" + st.guid
                    + " controller=" + (controller == null ? "missing" : controller.GetType().FullName)
                    + " token=" + token + " exception=" + e);
                // An exception in the show path is an exit too: release the body and
                // record it, never leave the presentation pinned.
                RetireBossBody(actor, token, RetiringVisualReason.MissingEntry);
            }
        }

        private void ReplayMeduziDeathShow(AIActor actor, int token, ushort id)
        {
            EnemyDeathPlayback playback = new EnemyDeathPlayback { body = actor.gameObject,
                routine = ReplayMeduziDeathShowRoutine(actor, token, id) };
            activeEnemyDeaths.Add(token, playback);
            StartCoroutine(playback.routine);
        }

        private sealed class BossDeathState
        {
            // ------------------------------------------------------------------ M4
            public long bossDeathDirectorRefusals;
            public long ratBurrowShows;
            public long mechDeathShows;
        }

        private readonly BossDeathState bossDeathState = new BossDeathState();

        // M4 (#98/#102): a death controller whose OnBossDeath also runs the next-stage director
        // must never be entered on a replica. Two known cases, both read from the decompiled
        // source rather than assumed:
        //   * HelicopterDeathController.OnBossDeath (:29-33) starts HandleBigExplosionsCR, whose
        //     tail calls Dungeon.StartCoroutine(HandleFlightPitfall()). That routine writes
        //     LevelToLoadOnPitfall="tt_forge" onto GameManager.AllPlayers of THIS process and then
        //     ForceFall()s any local player standing over a pit (:106-133).
        //   * MegalichDeathController.OnBossDeath (:63-71) starts OnDeathCR, which ForceStop()s
        //     the challenge, calls MegalichIntroDoer.BlockPitTiles, and then gives every local
        //     player the "lich transition" input override while moving them into LichRoom03
        //     (:104-170). That is the P2->P3 director, not a death show.
        // Neither is a visual replay, so the safe action is to refuse and reclaim the body, not to
        // approximate the show with a different coroutine (those still read the replica's
        // specRigidbody and the controller's private m_isDestroyed, so a substitute can silently
        // produce a frozen corpse instead).
        private static bool DeathDirectorUnsafeOnReplica(string controllerName)
        {
            return controllerName == "MegalichDeathController";
        }

        private void RefuseBossDeathDirector(AIActor actor, Component controller, int token)
        {
            bossDeathState.bossDeathDirectorRefusals++;
            LogBoth("boss death director refused on replica: controller=" + controller.GetType().Name
                + " refusals=" + bossDeathState.bossDeathDirectorRefusals
                + " reason=OnBossDeath-also-runs-the-next-stage-director; reclaiming the replica");
            RetireBossBody(actor, token, RetiringVisualReason.MissingEntry);
        }

        private IEnumerator ReplayMeduziDeathShowRoutine(AIActor actor, int token, ushort id)
        {
            bool deathStarted = false;
            try
            {
                if (actor.aiAnimator != null) actor.aiAnimator.enabled = true;
                if (actor.spriteAnimator != null) actor.spriteAnimator.enabled = true;
                if (actor.aiAnimator != null) deathStarted = actor.aiAnimator.PlayUntilCancelled("death");
                if (!deathStarted && actor.spriteAnimator != null) actor.spriteAnimator.Play("death");
            }
            catch (Exception error)
            {
                LogBoth("meduzi client death show: could not start death clip: " + error.Message);
            }
            LogBoth("meduzi client death show: started=" + (deathStarted ? 1 : 0));
            while (actor != null && actor.gameObject != null && !meduziCorpseTerminals.Contains(id))
                yield return null;
            if (actor == null || actor.gameObject == null)
            {
                RetireBossBody(actor, token, RetiringVisualReason.ClipDone);
                yield break;
            }
            if (actor.aiAnimator != null) actor.aiAnimator.enabled = false;
            if (actor.specRigidbody != null) actor.specRigidbody.enabled = false;
            actor.spriteAnimator.PlayAndDestroyObject("burst");
            while (actor != null && actor.gameObject != null && actor.gameObject.activeSelf)
                yield return null;
            RetireBossBody(actor, token, RetiringVisualReason.ClipDone);
        }

        // #94：原版时间轴（decompiled/ResourcefulRatDeathController.cs:27-70）与客机只重放的部分。
        // 等 0.66s → 播格栅 → 等 0.33s → move 7 单位/秒朝 (17,12) 偏移点走 → 距 2.5 时切 dodge → 停下 → pitfall
        // → 等当前剪辑长度 → 销毁。房间侧与击杀镜头在客机不执行（见 `ReplayBossDeathShow` 的注释）。
        private IEnumerator ReplayRatBurrowDeathShowRoutine(AIActor actor, int token)
        {
            long shows = ++bossDeathState.ratBurrowShows;
            Vector2 deathPosition = actor.transform.position;
            Dungeon dungeon = GameManager.HasInstance ? GameManager.Instance.Dungeon : null;
            CellData cell = dungeon != null && dungeon.data != null ? dungeon.data.GetCellSafe(
                Mathf.FloorToInt(deathPosition.x), Mathf.FloorToInt(deathPosition.y)) : null;
            RoomHandler room = cell != null ? cell.parentRoom : null;
            ResourcefulRatBossRoomController controller = room != null && room.hierarchyParent != null
                ? room.hierarchyParent.GetComponentInChildren<ResourcefulRatBossRoomController>() : null;
            tk2dSpriteAnimator grate = controller != null ? controller.grateAnimator : null;
            float grateAt = Time.time + .66f;
            while (actor != null && Time.time < grateAt) yield return null;
            if (actor != null && grate != null)
            {
                tk2dSpriteAnimationClip opening = grate.GetClipByName("rat_grate");
                if (opening != null) grate.Play(opening);
            }
            float bodyAt = Time.time + .33f;
            while (actor != null && Time.time < bodyAt) yield return null;
            // 原版目标点是 `ParentRoom.area.UnitBottomLeft + (17,12)`
            // （decompiled/ResourcefulRatDeathController.cs:32）。副本没有 `ParentRoom`，但脚下这一格
            // 属于哪个房间是能查的 —— 与 `BeginBossDeathView` 同一条解析
            // （`Dungeon.data.GetAbsoluteRoomFromPosition`）。这样目标点与原版同一个定义，
            // 不会像"自身位置 + (17,12)"那样凭空多走十几单位（`_94native2` 实测走出来 20.8 单位、
            // 按 7 单位/秒要 3 秒，窗口在收尾前就关了）。
            Vector2 origin = actor != null && actor.transform != null
                ? (Vector2)actor.transform.position : Vector2.zero;
            Vector2 target = RatBurrowTarget(actor, origin);
            Vector2 center = actor != null && actor.specRigidbody != null ? actor.specRigidbody.UnitCenter : origin;
            Vector2 toTarget = target - center;
            bool started = false;
            bool dodgeStarted = false;
            float walked = 0f;
            if (actor != null && actor.aiAnimator != null)
            {
                actor.aiAnimator.enabled = true;
                if (actor.spriteAnimator != null) actor.spriteAnimator.enabled = true;
                actor.aiAnimator.LockFacingDirection = true;
                actor.aiAnimator.FacingDirection = toTarget.ToAngle();
            }
            if (!center.IsWithin(target - new Vector2(2f, 2f), target + new Vector2(2f, 2f)))
            {
                started = PlayRetiringBossClip(actor, "move");
                float distance = toTarget.magnitude;
                Vector2 direction = toTarget / distance;
                float elapsed = 0f;
                while (walked < distance && actor != null && elapsed < BossShowDeadlineSeconds)
                {
                    if (!dodgeStarted && distance - walked < 2.5f)
                        dodgeStarted = PlayRetiringBossClip(actor, "dodge");
                    elapsed += BraveTime.DeltaTime;
                    walked = Mathf.Min(distance, 7f * elapsed);
                    actor.transform.position = origin + direction * walked;
                    yield return null;
                }
            }
            bool pitfallStarted = PlayRetiringBossClip(actor, "pitfall");
            float pitfallLength = 0f;
            try
            {
                if (actor != null && actor.aiAnimator != null) pitfallLength = actor.aiAnimator.CurrentClipLength;
            }
            catch (Exception) { }
            float holdUntil = Time.time + Mathf.Clamp(pitfallLength, 0f, BossShowDeadlineSeconds);
            while (actor != null && actor.gameObject != null && Time.time < holdUntil) yield return null;
            LogBoth("rat client burrow show complete: token=" + token + " move=" + (started ? 1 : 0)
                + " dodge=" + (dodgeStarted ? 1 : 0) + " pitfall=" + (pitfallStarted ? 1 : 0)
                + " pitfallLen=" + pitfallLength.ToString("0.00")
                + " walked=" + walked.ToString("0.0")
                + " shows=" + shows);
            RetireBossBody(actor, token, RetiringVisualReason.ClipDone);
        }

        // `decompiled/ResourcefulRatDeathController.cs:32` 的目标点：房间 `UnitBottomLeft + (17,12)`。
        // 副本的 `ParentRoom` 是 null，所以按脚下格子查房间（与 `BeginBossDeathView` 同一条解析）。
        // 查不到时退回自身位置偏移 —— 方向不变，位移量可能比原版短，不会更长。
        private static Vector2 RatBurrowTarget(AIActor actor, Vector2 fallbackOrigin)
        {
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            try
            {
                if (gm != null && gm.Dungeon != null && gm.Dungeon.data != null)
                {
                    IntVector2 cell = new IntVector2(Mathf.FloorToInt(fallbackOrigin.x),
                        Mathf.FloorToInt(fallbackOrigin.y));
                    if (gm.Dungeon.data.CheckInBoundsAndValid(cell))
                    {
                        RoomHandler room = gm.Dungeon.data.GetAbsoluteRoomFromPosition(cell);
                        if (room != null) return room.area.UnitBottomLeft + new Vector2(17f, 12f);
                    }
                }
            }
            catch (Exception) { }
            return fallbackOrigin + new Vector2(17f, 12f);
        }

        // 原版那三个剪辑名在真实动画库里分别是 move/dodge/pitfall
        // （`decompiled/ResourcefulRatDeathController.cs:40/:46/:52`）。走 `PlayUntilCancelled`
        // 与原生同一条路径，让它按方向选帧；失败时退回精灵动画器。
        private bool PlayRetiringBossClip(AIActor actor, string clip)
        {
            if (actor == null || actor.gameObject == null) return false;
            bool played = false;
            try
            {
                if (actor.aiAnimator != null)
                    played = actor.aiAnimator.PlayUntilCancelled(clip, suppressHitStates: true);
            }
            catch (Exception) { }
            if (played) return true;
            try
            {
                if (actor.spriteAnimator != null && actor.spriteAnimator.GetClipByName(clip) != null)
                {
                    actor.spriteAnimator.enabled = true;
                    actor.spriteAnimator.Play(clip);
                    return true;
                }
            }
            catch (Exception) { }
            return false;
        }

        // #95 N4：鼠王机甲死亡演出。
        // 原版 `OnBossDeath`（`decompiled/MetalGearRatDeathController.cs:34-40`）启动身体与两条协程：
        //   `PlayUntilCancelled("death")`、`PlayVfx("death")`、并行起爆炸与后继导演。
        // 客机只重放第一件——`PlayVfx("death")` 已经由既有具名 VFX 通道（0xD1）带过来，
        // 实际 prefab 的 OtherVFX 为空；30 次直接爆炸由原生协程观察后走 0xB5，
        // 不在这里重新随机生成。
        // 死亡剪辑长度由资源决定，按 `CurrentClipLength` 等它播完再交还退休台账，
        // 与鼠王/Meduzi 同一条「播完再退休」的形状。
        private IEnumerator ReplayMechDeathShowRoutine(AIActor actor, int token)
        {
            long shows = ++bossDeathState.mechDeathShows;
            bool started = false;
            float clipLength = 0f;
            try
            {
                if (actor != null && actor.aiAnimator != null)
                {
                    actor.aiAnimator.enabled = true;
                    if (actor.spriteAnimator != null) actor.spriteAnimator.enabled = true;
                }
                started = PlayRetiringBossClip(actor, "death");
            }
            catch (Exception error)
            {
                LogBoth("mech client death show: could not start death: " + error.Message);
            }
            // `tk2dSpriteAnimator.CurrentClip` 要等播放头推一帧才更新。
            yield return null;
            try
            {
                if (actor != null && actor.aiAnimator != null) clipLength = actor.aiAnimator.CurrentClipLength;
            }
            catch (Exception) { }
            LogBoth("mech client death show: token=" + token + " deathStarted=" + (started ? 1 : 0)
                + " clipLen=" + clipLength.ToString("0.00") + " shows=" + shows);
            // OnDeathCR 与剪辑并行，完整尾段仍未重放；这里仅保持既有剪辑退休，
            // 直接爆炸已独立承载，不依赖这具客机身体的生命周期。
            float elapsed = 0f;
            float holdDuration = Mathf.Clamp(clipLength, 0f, BossShowDeadlineSeconds);
            while (actor != null && actor.gameObject != null && elapsed < holdDuration)
            {
                yield return null;
                elapsed += BraveTime.DeltaTime;
            }
            LogBoth("mech client death show complete: token=" + token + " death=" + (started ? 1 : 0)
                + " clipLen=" + clipLength.ToString("0.00") + " shows=" + shows);
            RetireBossBody(actor, token, RetiringVisualReason.ClipDone);
        }

        private IEnumerator WatchBossDeathShow(AIActor actor, int token)
        {
            GameObject body = actor == null ? null : actor.gameObject;
            float elapsed = 0f;
            while (elapsed < BossShowDeadlineSeconds && body != null)
            {
                elapsed += BraveTime.DeltaTime;
                yield return null;
            }
            // A show that freed its own body released the presentation the good way;
            // one that did not is taken down by the fixed deadline (plan 8.5.4:
            // missing resource, exception and timeout all call the same dispose).
            RetireBossBody(actor, token, body == null ? RetiringVisualReason.ClipDone
                : RetiringVisualReason.Timeout);
        }

        private void RetireBossBody(AIActor actor, int token, RetiringVisualReason reason)
        {
            activeEnemyDeaths.Remove(token);
            ObserveOldKingRetireEntry(token);
            DropBossActorVisual(EnemyIdOfInstance(token));
            // #77 N4 证据：原生 show 是否真的产出了王座/死亡灯光，以及子动画器是否被:57 隐藏。
            LogBulletKingNativeShow(token, reason);
            if (actor != null && actor.gameObject != null)
                try { UnityEngine.Object.Destroy(actor.gameObject); } catch { }
            retiringVisuals.Dispose(token, reason, Time.unscaledTime);
            ObserveOldKingRetired(token, reason);
        }
    }
}
