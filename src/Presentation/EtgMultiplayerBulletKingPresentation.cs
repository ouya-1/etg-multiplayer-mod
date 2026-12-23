using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    // #77 子弹王 Bullet King：王座 / 侍从 / 死亡灯光 —— 客户端表现与主机原生一致。
    //
    // 本文件只承担两件事，且都限定在 Bullet King 本体：
    //
    // ① **原生接管的准备**（PrepareBulletKingNativeDeathShow）。客机复制体的组件按
    //    src/EtgMultiplayerMod.cs:2473-2499 的策略全部禁用，而 BulletKingDeathController 的
    //    OnDeathExplosionsCR（decompiled/BulletKingDeathController.cs:36-81）最后要
    //    PlayUntilFinished("throne_fall")（:59）、复制 AdditionalBraveLight（:64-74）、
    //    Instantiate(thronePrefab)（:75）并 Object.Destroy（:80）。这些步骤只要动画器是启用的
    //    就会自然发生，所以本文件的接管**不替代**原生链路，只把复制体恢复到主机在
    //    GenericIntroDoer.EndSequence（decompiled/GenericIntroDoer.cs:784-829）之后的状态：
    //    根 AIAnimator / 根 tk2dSpriteAnimator / 子 AIAnimator（King Sprite）/ 子 tk2dSpriteAnimator
    //    四个都启用，并恢复被 0xAD 子件镜像藏起来的作者级渲染器。收尾仍由 BossDeath 的
    //    6s 看门狗与 RetireBossBody 负责，失败时按记录回滚。
    //
    // ② **侍从一次性事件**（0xCE，BulletKingToadieWire）。主机侧用 Harmony postfix 钩住
    //    BulletKingToadieController 的两个私有副作用方法 —— DropScepter()（:156-163）与
    //    LoseHat(Vector2?)（:165-183）—— 把「权杖落地 / 帽子飞出」按线上 id 发给客机；客机在
    //    同一复制体控制器上**调用同一个原生私有方法**，因此 VFX 预制体、DebrisObject 参数、
    //    重挂父节点全部由原生代码自己产生，不需要逐字段转述。哭泣落杖（:62-66）不需要事件：
    //    它由「国王死亡」这一个事实触发，客机在回放死亡 show 的同一次调用里补做。
    //
    // 明确不做：不改游戏状态（RunData.SpawnAngryToadie / ForceSetCurrentHealth / DiesOnCollison
    // / CollisionDamage / behaviorSpeculator 启停都是权威端状态）、不碰其它 Boss 的动画器、
    // 不在客机运行侍从的 Update/Start（组件保持禁用，只借用它的两个纯表现方法）。
    public partial class EtgMultiplayerPlugin
    {
        // 原生 show 的接管记录：既用于幂等，也用于失败回滚。
        private sealed class BulletKingNativeShow
        {
            public AIAnimator rootAnimator;
            public bool rootAnimatorEnabled;
            public tk2dSpriteAnimator rootSpriteAnimator;
            public bool rootSpriteAnimatorEnabled;
            public AIAnimator childAnimator;
            public bool childAnimatorEnabled;
            public bool childActive;
            public readonly List<tk2dBaseSprite> sprites = new List<tk2dBaseSprite>();
            public readonly List<bool> spriteRendererStates = new List<bool>();
            public readonly List<tk2dSpriteAnimator> animators = new List<tk2dSpriteAnimator>();
            public readonly List<bool> animatorStates = new List<bool>();
            public int lightsAtStart;
            public bool prepared;

            public void RecordSprite(tk2dBaseSprite sprite)
            {
                if (sprite == null || sprite.renderer == null) return;
                for (int i = 0; i < sprites.Count; i++)
                    if (ReferenceEquals(sprites[i], sprite)) return;
                sprites.Add(sprite);
                spriteRendererStates.Add(sprite.renderer.enabled);
            }

            public void RecordAnimator(tk2dSpriteAnimator animator)
            {
                if (animator == null) return;
                for (int i = 0; i < animators.Count; i++)
                    if (ReferenceEquals(animators[i], animator)) return;
                animators.Add(animator);
                animatorStates.Add(animator.enabled);
            }
        }

        private const string BulletKingDeathControllerName = "BulletKingDeathController";
        private const string BulletKingLightName = "bullet king light";
        private const string BulletKingThroneName = "BulletKingThrone(Clone)";
        private static readonly MethodInfo ToadieDropScepterMethod =
            AccessTools.Method(typeof(BulletKingToadieController), "DropScepter");
        private static readonly MethodInfo ToadieLoseHatMethod =
            AccessTools.Method(typeof(BulletKingToadieController), "LoseHat", new Type[] { typeof(Vector2?) });

        private readonly Dictionary<int, BulletKingNativeShow> bulletKingNativeShows =
            new Dictionary<int, BulletKingNativeShow>();

        private sealed class BulletKingPresentationState
        {
            // 主机：每个线上 id 已经发过哪些 kind（bit = 1 << kind），防止同一副作用重发。
            internal readonly Dictionary<int, int> toadieEventsSent = new Dictionary<int, int>();
            // 客机：每个线上 id 已经回放过哪些 kind；重发与乱序由它吸收。
            internal readonly Dictionary<int, int> toadieEventsReplayed = new Dictionary<int, int>();
            internal int toadieEventSequence;
            internal int toadieEventsPublished, toadieEventsApplied, toadieEventsMissed, toadieEventErrors;
            internal int bulletKingTakeovers, bulletKingShowResults, bulletKingShowErrors;
        }

        private readonly BulletKingPresentationState bulletKingState = new BulletKingPresentationState();

        // Only admitted births can own these records. Their spawn queue owns eviction and floor lifetime.
        private readonly Dictionary<int, List<BulletKingToadieWire.Record>> pendingToadieEvents =
            new Dictionary<int, List<BulletKingToadieWire.Record>>();

        // 楼层/会话级清理：`nextEnemyId` 在同一处归零（`EtgMultiplayerMod.cs:5661`），所以线上 id
        // 在换层/新局后会被复用。这两张表按 id 记「已发过/已回放过哪些 kind」，不随 id 空间一起清
        // 就会把下一层同一 id 的落杖/掉帽当成重复而静默吞掉（两层都有侍从的局里必然命中）。
        // 与同处调用的 `ResetEnemyChildAnimState` / `ResetEnemyHealthState` 同口径。
        private void ResetBulletKingToadieState()
        {
            bulletKingState.toadieEventsSent.Clear();
            bulletKingState.toadieEventsReplayed.Clear();
            pendingToadieEvents.Clear();
        }

        private void InstallBulletKingHooks(Harmony harmony)
        {
            if (ToadieDropScepterMethod == null || ToadieLoseHatMethod == null)
                throw new MissingMemberException("Bullet King toadie observation: drop="
                    + (ToadieDropScepterMethod == null ? "missing" : "ok") + " hat="
                    + (ToadieLoseHatMethod == null ? "missing" : "ok"));
            harmony.Patch(ToadieDropScepterMethod,
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ToadieDropScepterPostfix"));
            harmony.Patch(ToadieLoseHatMethod,
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ToadieLoseHatPostfix"));
        }

        public static void ToadieDropScepterPostfix(BulletKingToadieController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null) plugin.PublishToadieEvent(__instance, BulletKingToadieWire.ScepterDrop, Vector2.zero, false);
        }

        public static void ToadieLoseHatPostfix(BulletKingToadieController __instance, object[] __args)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            Vector2 direction = Vector2.zero;
            bool hasDirection = false;
            if (__args != null && __args.Length > 0 && __args[0] is Vector2)
            {
                // Projectile collisions pass velocity; native LoseHat uses its unit direction.
                direction = ((Vector2)__args[0]).normalized;
                hasDirection = true;
            }
            plugin.PublishToadieEvent(__instance, BulletKingToadieWire.HatLoss, direction, hasDirection);
        }

        // 主机：把原生副作用变成一条可回放的事件。守卫与 0xB2/0xB5 家族一致：
        // 只有权威端、只有会话内、只有在本端真的持有这具敌人时才发。
        private void PublishToadieEvent(BulletKingToadieController controller, byte kind, Vector2 direction, bool hasDirection)
        {
            if (controller == null || IsClient || !hosting || !sessionStarted) return;
            try
            {
                AIActor actor = controller.GetComponent<AIActor>();
                if (actor == null) return;
                int id;
                if (!TryFindEnemyActor(actor, out id)) return;
                EnemyState state;
                if (!enemyStates.TryGetValue(id, out state) || state == null || state.actor != actor) return;
                if (state.floor != hostFloorCounter) return;
                int mask = 1 << kind;
                int priorMask;
                if (bulletKingState.toadieEventsSent.TryGetValue(id, out priorMask) && (priorMask & mask) != 0) return;
                bulletKingState.toadieEventsSent[id] = priorMask | mask;
                bulletKingState.toadieEventSequence++;
                if (bulletKingState.toadieEventSequence == 0) bulletKingState.toadieEventSequence = 1;
                BulletKingToadieWire.Record record = new BulletKingToadieWire.Record
                {
                    Id = (ushort)id,
                    Kind = kind,
                    Flags = (byte)(hasDirection ? BulletKingToadieWire.FlagHasDirection : 0),
                    DirectionX = hasDirection ? BulletKingToadieWire.QuantizeDirection(direction.x) : (short)0,
                    DirectionY = hasDirection ? BulletKingToadieWire.QuantizeDirection(direction.y) : (short)0,
                    Sequence = (uint)bulletKingState.toadieEventSequence
                };
                byte[] packet = BulletKingToadieWire.Encode(
                    new BulletKingToadieWire.Batch { Records = new BulletKingToadieWire.Record[] { record } },
                    ProtocolRevision);
                if (packet == null) return;
                if (++bulletKingState.toadieEventsPublished <= 8)
                    LogBoth("BK-toadie publish id=" + id + " kind=" + kind + " dir=" + record.DirectionX + "," + record.DirectionY);
                StartCoroutine(ResendToadieEvent(packet));
            }
            catch (Exception error)
            {
                if (++bulletKingState.toadieEventErrors <= 8) LogBoth("BK-toadie publish failed: " + error.Message);
            }
        }

        private IEnumerator ResendToadieEvent(byte[] packet)
        {
            for (int i = 0; i < BulletKingToadieWire.ResendCount; i++)
            {
                if (!BroadcastWorldPacket(packet)) yield break;
                yield return new WaitForSeconds(BulletKingToadieWire.ResendInterval);
            }
        }

        // 客机：0xCE 的入口（Mod.cs 的 HandleWorldPacket 已接上分支；接线提交见 refs #77 第二笔）。
        private void HandleBulletKingToadieEvents(byte[] data)
        {
            if (!IsClient || !sessionStarted) return;
            BulletKingToadieWire.Batch batch;
            if (!BulletKingToadieWire.TryRead(data, ProtocolRevision, out batch)) return;
            for (int i = 0; i < batch.Records.Length; i++)
            {
                BulletKingToadieWire.Record record = batch.Records[i];
                if (record == null) continue;
                byte[] definition;
                if (pendingEnemySpawns.TryGetValue(record.Id, out definition)
                    && !IsEnemyTombstoned(record.Id) && BulletKingToadieWire.IsRegisteredGuid(EnemyGuidFromSpawnPacket(definition)))
                {
                    List<BulletKingToadieWire.Record> events;
                    if (!pendingToadieEvents.TryGetValue(record.Id, out events))
                        pendingToadieEvents[record.Id] = events = new List<BulletKingToadieWire.Record>(2);
                    // The host publishes each kind once. Keep the first copy, in arrival order.
                    if (!events.Exists(prior => prior.Kind == record.Kind)) events.Add(record);
                }
                else ReplayToadieRecord(record);
            }
        }

        private void ReplayToadieRecord(BulletKingToadieWire.Record record)
        {
            bool hasDirection = BulletKingToadieWire.HasDirection(record.Flags);
            Vector2 direction = hasDirection
                ? new Vector2(record.DirectionX / BulletKingToadieWire.DirectionScale,
                    record.DirectionY / BulletKingToadieWire.DirectionScale)
                : Vector2.zero;
            ApplyToadieEvent(record.Id, record.Kind, direction, hasDirection);
        }

        private void ApplyToadieEvent(int id, byte kind, Vector2 direction, bool hasDirection)
        {
            if (!IsClient || !sessionStarted || id < 0) return;
            if (IsEnemyTombstoned(id)) return;
            EnemyState state;
            if (!enemyStates.TryGetValue(id, out state) || state == null || state.actor == null)
            {
                bulletKingState.toadieEventsMissed++;
                return;
            }
            if (!BulletKingToadieWire.IsRegisteredGuid(state.guid))
            {
                bulletKingState.toadieEventsMissed++;
                return;
            }
            BulletKingToadieController controller = state.actor.GetComponent<BulletKingToadieController>();
            if (controller == null)
            {
                bulletKingState.toadieEventsMissed++;
                return;
            }
            int mask = 1 << kind;
            int priorMask;
            if (bulletKingState.toadieEventsReplayed.TryGetValue(id, out priorMask) && (priorMask & mask) != 0) return;
            bool applied;
            if (kind == BulletKingToadieWire.ScepterDrop)
            {
                // 原生 DropScepter 的整段效果都挂在这支 scepterAnimator 上（:158-162），而复制体
                // 的它按复制策略是禁用的；这里只把这一支启用到「一次性 clip 能播完」为止，
                // 侍从本体的其它组件仍然保持禁用。
                tk2dSpriteAnimator scepter = controller.scepterAnimator;
                if (scepter != null)
                {
                    scepter.enabled = true;
                    tk2dBaseSprite scepterSprite = scepter.sprite;
                    if (scepterSprite != null && scepterSprite.renderer != null)
                        scepterSprite.renderer.enabled = true;
                }
                applied = InvokeToadieNative(controller, ToadieDropScepterMethod, null);
            }
            else
            {
                object argument = hasDirection ? (object)direction : null;
                applied = InvokeToadieNative(controller, ToadieLoseHatMethod, new object[] { argument });
            }
            // 只有真正调用成功才吸收这条事件；失败时保留位，让重发的下一份再试一次。
            if (applied)
            {
                bulletKingState.toadieEventsReplayed[id] = priorMask | mask;
                if (++bulletKingState.toadieEventsApplied <= 8)
                    LogBoth("BK-toadie replay id=" + id + " kind=" + kind);
            }
        }

        private bool InvokeToadieNative(BulletKingToadieController controller, MethodInfo method, object[] arguments)
        {
            if (controller == null || method == null) return false;
            try
            {
                method.Invoke(controller, arguments);
                return true;
            }
            catch (Exception error)
            {
                Exception inner = error is TargetInvocationException && error.InnerException != null
                    ? error.InnerException : error;
                if (++bulletKingState.toadieEventErrors <= 8)
                    LogBoth("BK-toadie replay failed " + (method != null ? method.Name : "?") + ": " + inner.Message);
                return false;
            }
        }

        // 客机：国王死亡就等于「哭泣」这个事实。BulletKingToadieController.cs:62-66 在主机上
        // 用同一条件把权杖 play("scepter_drop") 并挂到 SpawnManager.VFX 下，所以这里对同房间
        // 每个 ShouldCry 的侍从复制体调用同一个原生方法即可，不需要额外协议。
        private void ReplayToadieCryDrops(AIActor king)
        {
            if (!IsClient || !sessionStarted || king == null) return;
            RoomHandler room = king.ParentRoom;
            List<int> pending = new List<int>();
            foreach (KeyValuePair<int, EnemyState> entry in enemyStates)
            {
                EnemyState state = entry.Value;
                if (state == null || state.actor == null || state.actor == king) continue;
                if (state.actor.ParentRoom != room) continue;
                if (!BulletKingToadieWire.IsRegisteredGuid(state.guid)) continue;
                BulletKingToadieController controller = state.actor.GetComponent<BulletKingToadieController>();
                if (controller == null || !controller.ShouldCry) continue;
                pending.Add(entry.Key);
            }
            for (int i = 0; i < pending.Count; i++)
                ApplyToadieEvent(pending[i], BulletKingToadieWire.ScepterDrop, Vector2.zero, false);
        }

        // ① 原生接管的准备。只有 BulletKingDeathController 这一种实体才会被碰。
        private bool PrepareBulletKingNativeDeathShow(AIActor actor, Component controller, EnemyState state)
        {
            if (actor == null || controller == null || actor.gameObject == null) return false;
            if (controller.GetType().Name != BulletKingDeathControllerName) return false;
            int token = actor.gameObject.GetInstanceID();
            int id = state != null ? state.wireId : -1;
            BulletKingNativeShow prior;
            if (bulletKingNativeShows.TryGetValue(token, out prior) && prior != null && prior.prepared) return true;
            prior = new BulletKingNativeShow();
            try
            {
                // a) 释放 0xAD 镜像并恢复作者级渲染器（DropBossChildren 只会销毁镜像，不恢复源）。
                RestoreBulletKingChildForNativeShow(actor, state, prior);
                // b) 子动画器：King Sprite 的 AIAnimator + tk2dSpriteAnimator。
                AIAnimator root = actor.aiAnimator;
                AIAnimator child = root != null ? root.ChildAnimator : null;
                if (child != null)
                {
                    prior.childAnimator = child;
                    prior.childAnimatorEnabled = child.enabled;
                    prior.childActive = child.gameObject != null && child.gameObject.activeSelf;
                    if (child.gameObject != null && !child.gameObject.activeSelf) child.gameObject.SetActive(true);
                    tk2dSpriteAnimator childAnimator = child.spriteAnimator;
                    if (childAnimator != null)
                    {
                        prior.RecordAnimator(childAnimator);
                        childAnimator.enabled = true;
                    }
                    tk2dBaseSprite childSprite = child.sprite;
                    if (childSprite != null)
                    {
                        prior.RecordSprite(childSprite);
                        if (childSprite.renderer != null) childSprite.renderer.enabled = true;
                    }
                    child.enabled = true;
                }
                // c) 根动画器：王座的 throne_idle / throne_death 由它推进。
                if (root != null)
                {
                    prior.rootAnimator = root;
                    prior.rootAnimatorEnabled = root.enabled;
                    root.enabled = true;
                }
                tk2dSpriteAnimator spriteAnimator = actor.spriteAnimator;
                if (spriteAnimator != null)
                {
                    prior.rootSpriteAnimator = spriteAnimator;
                    prior.rootSpriteAnimatorEnabled = spriteAnimator.enabled;
                    spriteAnimator.enabled = true;
                }
                tk2dBaseSprite sprite = actor.sprite;
                if (sprite != null)
                {
                    prior.RecordSprite(sprite);
                    if (sprite.renderer != null) sprite.renderer.enabled = true;
                }
                prior.lightsAtStart = CountBulletKingLights();
                prior.prepared = true;
                bulletKingNativeShows[token] = prior;
                if (++bulletKingState.bulletKingTakeovers <= 8)
                    LogBoth("BK-takeover id=" + id + " token=" + token + " root=" + (root != null ? 1 : 0)
                        + " child=" + (child != null ? 1 : 0) + " lights0=" + prior.lightsAtStart);
                // d) 侍从的哭泣落杖与国王死亡是同一个事实，在这里补做。
                ReplayToadieCryDrops(actor);
                return true;
            }
            catch (Exception error)
            {
                if (++bulletKingState.bulletKingShowErrors <= 8)
                    LogBoth("BK-takeover failed id=" + id + ": " + error.Message);
                RestoreBulletKingNativeShow(prior);
                return false;
            }
        }

        private void RestoreBulletKingChildForNativeShow(AIActor actor, EnemyState state, BulletKingNativeShow prior)
        {
            // 常见路径：0xAD 的镜像已经被 DropBossChildren 释放（只销毁镜像、不恢复源渲染器），
            // 所以要从自身的 King Sprite 子树上把作者级渲染器重新打开。
            BossChildren children;
            if (state != null && bossChildren.TryGetValue(state.wireId, out children) && children != null)
            {
                foreach (BossChildView part in children.parts.Values)
                {
                    if (part == null) continue;
                    if (part.source != null)
                    {
                        prior.RecordSprite(part.source);
                        if (part.source.renderer != null) part.source.renderer.enabled = true;
                    }
                    if (part.outlines != null)
                        for (int i = 0; i < part.outlines.Length; i++)
                        {
                            tk2dSprite outline = part.outlines[i];
                            if (outline == null) continue;
                            prior.RecordSprite(outline);
                            if (outline.renderer != null) outline.renderer.enabled = true;
                        }
                    if (part.outlineOwner != null)
                    {
                        prior.RecordSprite(part.outlineOwner);
                        if (part.outlineOwner.renderer != null) part.outlineOwner.renderer.enabled = true;
                    }
                    if (part.replicaOutlineChildren != null)
                        for (int i = 0; i < part.replicaOutlineChildren.Length; i++)
                        {
                            tk2dBaseSprite extra = part.replicaOutlineChildren[i];
                            if (extra == null) continue;
                            prior.RecordSprite(extra);
                            if (extra.renderer != null) extra.renderer.enabled = true;
                        }
                    if (part.sprite != null) UnityEngine.Object.Destroy(part.sprite.gameObject);
                    if (part.material != null) UnityEngine.Object.Destroy(part.material);
                }
                children.parts.Clear();
                bossChildren.Remove(state.wireId);
                bossChildrenFrames.Remove(state.wireId);
            }
            AIAnimator root = actor.aiAnimator;
            AIAnimator child = root != null ? root.ChildAnimator : null;
            if (child == null || child.transform == null) return;
            tk2dBaseSprite[] sprites = child.transform.GetComponentsInChildren<tk2dBaseSprite>(true);
            for (int i = 0; i < sprites.Length; i++)
            {
                tk2dBaseSprite partSprite = sprites[i];
                if (partSprite == null || partSprite.renderer == null) continue;
                prior.RecordSprite(partSprite);
                partSprite.renderer.enabled = true;
            }
            tk2dSpriteAnimator[] animators = child.transform.GetComponentsInChildren<tk2dSpriteAnimator>(true);
            for (int i = 0; i < animators.Length; i++)
            {
                tk2dSpriteAnimator partAnimator = animators[i];
                if (partAnimator == null) continue;
                prior.RecordAnimator(partAnimator);
                partAnimator.enabled = true;
            }
        }

        private void RestoreBulletKingNativeShow(BulletKingNativeShow prior)
        {
            if (prior == null) return;
            try
            {
                for (int i = 0; i < prior.sprites.Count; i++)
                {
                    tk2dBaseSprite sprite = prior.sprites[i];
                    if (sprite != null && sprite.renderer != null)
                        sprite.renderer.enabled = prior.spriteRendererStates[i];
                }
                for (int i = 0; i < prior.animators.Count; i++)
                {
                    tk2dSpriteAnimator animator = prior.animators[i];
                    if (animator != null) animator.enabled = prior.animatorStates[i];
                }
                if (prior.childAnimator != null)
                {
                    prior.childAnimator.enabled = prior.childAnimatorEnabled;
                    if (prior.childAnimator.gameObject != null && !prior.childActive)
                        prior.childAnimator.gameObject.SetActive(false);
                }
                if (prior.rootAnimator != null) prior.rootAnimator.enabled = prior.rootAnimatorEnabled;
                if (prior.rootSpriteAnimator != null) prior.rootSpriteAnimator.enabled = prior.rootSpriteAnimatorEnabled;
            }
            catch (Exception) { }
        }

        // 收尾诊断：由 BossDeath.RetireBossBody 调用（无论原生销毁、超时还是异常）。
        // 这几行是 N4 的证据入口：lightsAdded 证明:64-74 的灯光真的产生了，throne 证明:75 的王座
        // 真的例化了，childHidden 证明:57 的隐藏被原生执行过。
        private void LogBulletKingNativeShow(int token, RetiringVisualReason reason)
        {
            BulletKingNativeShow prior;
            if (!bulletKingNativeShows.TryGetValue(token, out prior) || prior == null) return;
            bulletKingNativeShows.Remove(token);
            int lights = CountBulletKingLights();
            int throne = 0;
            try
            {
                if (GameObject.Find(BulletKingThroneName) != null) throne = 1;
            }
            catch (Exception) { }
            int childHidden = prior.childAnimator != null && prior.childAnimator.gameObject != null
                && !prior.childAnimator.gameObject.activeSelf ? 1 : 0;
            if (++bulletKingState.bulletKingShowResults <= 8)
                LogBoth("BK-show reason=" + reason + " lights0=" + prior.lightsAtStart + " lights=" + lights
                    + " lightsAdded=" + (lights - prior.lightsAtStart) + " throne=" + throne
                    + " childHidden=" + childHidden + BulletKingLightText());
        }

        private static AdditionalBraveLight FindBulletKingLight()
        {
            try
            {
                AdditionalBraveLight[] lights = UnityEngine.Object.FindObjectsOfType<AdditionalBraveLight>();
                for (int i = 0; i < lights.Length; i++)
                    if (lights[i] != null && lights[i].gameObject != null
                        && lights[i].gameObject.name == BulletKingLightName) return lights[i];
            }
            catch (Exception) { }
            return null;
        }

        private static int CountBulletKingLights()
        {
            try
            {
                AdditionalBraveLight[] lights = UnityEngine.Object.FindObjectsOfType<AdditionalBraveLight>();
                int count = 0;
                for (int i = 0; i < lights.Length; i++)
                    if (lights[i] != null && lights[i].gameObject != null
                        && lights[i].gameObject.name == BulletKingLightName) count++;
                return count;
            }
            catch (Exception) { return 0; }
        }

        private static string BulletKingLightText()
        {
            AdditionalBraveLight light = FindBulletKingLight();
            if (light == null) return " light=-";
            return " lightColor=" + light.LightColor.r + "," + light.LightColor.g + ","
                + light.LightColor.b + "," + light.LightColor.a
                + " lightIntensity=" + light.LightIntensity + " lightRadius=" + light.LightRadius;
        }
    }
}
