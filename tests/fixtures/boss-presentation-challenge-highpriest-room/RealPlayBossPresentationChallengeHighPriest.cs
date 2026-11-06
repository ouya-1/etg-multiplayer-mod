// C# 5 only: runner uses -langversion:5. Do not use string interpolation (C#6), expression-bodied members (C#6), out var (C#7), tuples/nameof (C#7).
// Generated Boss-specific native presentation observer. Shared native attack is NOT edited.
//
// #119 挑战大祭司变体：黑房退出生蜡烛与 Goop 清理。
//
// 本驱动只回答一个问题：主机进入挑战模式后，`HighPriestChallengeModifier` 的三个副作用
// （把 Mergo 权重拉到 1000、退出黑房时 SpawnWave 六具蜡烛、销毁时清 Goop）在客机上到底
// 有没有对应的可见结果。它不重跑 #89 的普通大祭司矩阵。
//
// 场景输入只有一个：主机在**观测起点**按原生入口打开挑战模式 ——
// `ChallengeManager.ChallengeModeType = ChallengeModeType.ChallengeMode`，与原生 NPC 动作
// `SetExoticPlayerFlag.OnEnter` 的 `SetChallengeModTrue` 分支是同一句
// （`decompiled/HutongGames.PlayMaker.Actions/SetExoticPlayerFlag.cs:30`）。产品的 `src/`
// 里没有任何代码触碰 `_ChallengeManager`/`CHALLENGE_MODE_ACTIVE`，所以客机端不会自己装修饰器：
// 这不是驱动的省略，而是要测的事实之一（`clientModifierSeen`）。
//
// 原生链条（只读核对，未改）：
//   boss 死 → `RoomHandler.DeregisterEnemy` (`RoomHandler.cs:4195`) → `ON_ENEMIES_CLEARED`
//   → 下一帧 `PlayerController.Update` 置 `m_isInCombat=false` (`PlayerController.cs:2059`)
//   → `ChallengeManager.Update` (`:111-116`) → `CleanupChallenges` (`:393`)
//   → `Object.Destroy` 帧尾 → `HighPriestChallengeModifier.OnDestroy` (`:63`)
//   → `DelayedClearGoopsInRadius(player.CenterPosition, 100f)`，名字带 Delayed，实现是同步遍历
//     `StaticReferenceManager.AllGoops` 调 `RemoveGoopCircle` (`DeadlyDeadlyGoopManager.cs:298`)。
using System;
using System.Collections;
using System.Collections.Generic;
using Dungeonator;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private static readonly BossPresentationFixtureObservation ChallengeHighPriestObservation = new BossPresentationFixtureObservation();

    private const string ChallengeHighPriestTestId = "boss-presentation-challenge-highpriest-room";
    // `HighPriestChallengeModifier.CandleGuid` 的 prefab 序列化值（UnityPy 直读 brave_resources_001，
    // 2026-11-06）。这具实体 maximumHealth=1、无 BehaviorSpeculator 行为、IgnoreForRoomClear=0、
    // GoopDoer.updateOnDeath=1 —— 是纯可见的 1 血道具体，死亡时留一摊 Goop。
    private const string ChallengeHighPriestCandleGuid = "eeb33c3a5a8e4eaaaaf39a743e8767bc";
    // 蜡烛 GoopDoer 引用的定义名（UnityPy 直读 enemies_base_001，pathId 2095988450790512265）：
    // `lifespan=15.0` 但 `usesLifespan=0` ⇒ `LateUpdate` 直接跳过寿命扣减，这摊 Goop 不会自然消失。
    private const string ChallengeHighPriestCandleGoopDefinition = "EternalBlackFire";
    private const float ChallengeHighPriestGoopSampleHz = 4f;
    private const int ChallengeHighPriestRowsCap = 240;
    private const float ChallengeHighPriestBudgetSeconds = 240f;

    private bool challengeHighPriestRunning;
    private RoomHandler challengeHighPriestRoom;
    private AIActor challengeHighPriestBoss;
    private float challengeHighPriestStarted;
    private string challengeHighPriestProblem;

    // ---- 主机：挑战模式与修饰器装配
    private bool challengeHighPriestModeSet;
    private int challengeHighPriestModeValueBefore = -1;
    private int challengeHighPriestModeValueAfter = -1;
    private bool challengeHighPriestModeActiveFlag;
    private int challengeHighPriestModeFrame = -1;
    private object challengeHighPriestModifier;
    private int challengeHighPriestModifierFrame = -1;
    private int challengeHighPriestModifierGoneFrame = -1;
    private bool challengeHighPriestModifierBoundBoss;
    private float challengeHighPriestMergoWeight = -1f;
    private float challengeHighPriestMergoCooldown = -1f;
    private int challengeHighPriestMergoWeightFrame = -1;
    private bool challengeHighPriestWeightBaselineLogged;

    // ---- 两端：蜡烛与 Goop
    private readonly Dictionary<int, int> challengeHighPriestCandleFirstFrame = new Dictionary<int, int>();
    private int challengeHighPriestCandleMax;
    private int challengeHighPriestCandleSeenTotal;
    private int challengeHighPriestCandleSamples;
    private int challengeHighPriestCandleVisibleFrames;
    private readonly Dictionary<int, int> challengeHighPriestClientCandleFirstFrame = new Dictionary<int, int>();
    private int challengeHighPriestClientCandleMax;
    private int challengeHighPriestClientCandleVisibleFrames;
    private int challengeHighPriestClientSamples;

    // ---- 两端：黑房与 Goop 计数
    private bool challengeHighPriestDark;
    private bool challengeHighPriestDarkSeen;
    private int challengeHighPriestDarkOnFrame = -1;
    private int challengeHighPriestDarkOffFrame = -1;
    private int challengeHighPriestDarkReenterFrame = -1;
    private int challengeHighPriestDarkEdges;
    private int challengeHighPriestGoopMax = -1;
    // 最近一拍里属于蜡烛定义（`EternalBlackFire`）的格子数。-1 = 本拍没读到。
    private int challengeHighPriestGoopCandleCells = -1;
    private int challengeHighPriestGoopAtModifierGone = -1;
    private int challengeHighPriestGoopAfterClear = -1;
    private float challengeHighPriestNextGoopSample;

    // ---- 客机：结构性事实
    private bool challengeHighPriestClientModifierSeen;
    private bool challengeHighPriestClientChallengeActive;
    // 客机看到自己的 Boss 副本退休（产品的 0x11 移除）才是「主机已经打死它」的本端信号。
    private bool challengeHighPriestClientBossGone;
    private int challengeHighPriestClientBossGoneFrame = -1;
    private float challengeHighPriestClientBossGoneSeconds = -1f;
    private bool challengeHighPriestClientBossSeen;
    // 客机在「副本消失」之后还要跟多久。取共享夹具 postKillHoldSeconds 同一量级：主机的
    // 挑战修饰器要等清房（蜡烛全部死掉）+ `IsInCombat` 翻假 + 帧尾 Destroy 才销毁，这段
    // 在窗口 5 实测约 20 s（副本消失 141.80 → 主机 modifierGone 157.31）。
    private const float ChallengeHighPriestClientTailSeconds = 40f;

    private readonly List<string> challengeHighPriestUnobserved = new List<string>();
    private int challengeHighPriestRowSequence;
    private float challengeHighPriestHeartbeatAt = -1f;

    private static void RegisterBossFixtureObserver()
    {
        RegisterBossPresentationFixture(new BossPresentationFixtureIdentity {
            testId = ChallengeHighPriestTestId, issue = 119, bossGuid = "6c43fddfd401456c916089fdd1c99b1c",
            targetFloor = 4, expectedRoom = "HighPriestRoom01",
            observationSeconds = 120f
        },
        delegate(RealPlayProbe probe, RoomHandler room) {
            return probe.ObserveChallengeHighPriestPresentation(room);
        },
        ChallengeHighPriestObservation);
        ChallengeHighPriestObservation.status = "INCOMPLETE(read-only-sample-only)";
        ChallengeHighPriestObservation.notes = "read-only bounded sample of the challenge modifier's three side effects; no PASS claim";
    }

    private void ChallengeHighPriestRow(string kind, string payload)
    {
        challengeHighPriestRowSequence++;
        BossFixtureLogBoth("CHP|" + role + "|" + Time.frameCount + "|" + kind + "|" + payload);
    }

    private static string ChallengeHighPriestInt(int value)
    {
        return value.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    private static string ChallengeHighPriestNum(float value)
    {
        return value.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
    }

    private static string ChallengeHighPriestFlag(bool value) { return value ? "1" : "0"; }

    private IEnumerator ObserveChallengeHighPriestPresentation(RoomHandler room)
    {
        challengeHighPriestRoom = room;
        challengeHighPriestStarted = Time.realtimeSinceStartup;
        challengeHighPriestRunning = true;
        BossFixtureLogBoth(ChallengeHighPriestTestId + " observer start role=" + role
            + " readOnly=1 boundedSeconds=" + ChallengeHighPriestInt((int)ChallengeHighPriestBudgetSeconds)
            + " challengeMode=" + ChallengeHighPriestInt((int)ChallengeManager.ChallengeModeType)
            + " challengeActive=" + ChallengeHighPriestFlag(ChallengeManager.CHALLENGE_MODE_ACTIVE));
        if (role == "A")
        {
            // 场景输入：原生 NPC 动作的同一句。只在本端（主机）执行，客机端保持「从未有过
            // ChallengeManager」这个真实状态，那正是本票要观测的对照。
            try
            {
                challengeHighPriestModeValueBefore = (int)ChallengeManager.ChallengeModeType;
                ChallengeManager.ChallengeModeType = ChallengeModeType.ChallengeMode;
                challengeHighPriestModeValueAfter = (int)ChallengeManager.ChallengeModeType;
                challengeHighPriestModeSet = challengeHighPriestModeValueAfter == (int)ChallengeModeType.ChallengeMode;
                challengeHighPriestModeFrame = Time.frameCount;
                BossFixtureLogBoth("CHP-MODE role=A before=" + ChallengeHighPriestInt(challengeHighPriestModeValueBefore)
                    + " after=" + ChallengeHighPriestInt(challengeHighPriestModeAfterSafe())
                    + " active=" + ChallengeHighPriestFlag(ChallengeManager.CHALLENGE_MODE_ACTIVE)
                    + " frame=" + ChallengeHighPriestInt(challengeHighPriestModeFrame));
            }
            catch (Exception error)
            {
                challengeHighPriestProblem = "challenge mode could not be engaged: " + error;
                BossFixtureLogBoth("CHP-MODE role=A FAILED " + error.GetType().Name + " " + error.Message);
            }
        }
        else
        {
            // 客机结构性事实：产品从不给客户端造 ChallengeManager（`src/` 零引用）。
            // 记一次就够，不是判据失败。
            challengeHighPriestClientChallengeActive = ChallengeManager.CHALLENGE_MODE_ACTIVE;
            challengeHighPriestClientModifierSeen = UnityEngine.Object.FindObjectOfType<HighPriestChallengeModifier>() != null;
            BossFixtureLogBoth("CHP-MODE role=B challengeActive=" + ChallengeHighPriestFlag(challengeHighPriestClientChallengeActive)
                + " modifierSeen=" + ChallengeHighPriestFlag(challengeHighPriestClientModifierSeen)
                + " mode=" + ChallengeHighPriestInt((int)ChallengeManager.ChallengeModeType));
        }

        float deadline = challengeHighPriestStarted + ChallengeHighPriestBudgetSeconds;
        while (Time.realtimeSinceStartup < deadline)
        {
            try
            {
                if (role == "A") ChallengeHighPriestSampleAuthority();
                else ChallengeHighPriestSampleClient();
            }
            catch (Exception error)
            {
                if (challengeHighPriestProblem == null)
                {
                    challengeHighPriestProblem = "frame observation threw: " + error;
                    BossFixtureLogBoth("CHP-SAMPLE failed once " + error.GetType().Name + " " + error.Message);
                }
            }
            // 主机的退出条件：修饰器已经销毁并且 Goop 清理后的读数已经落地。
            if (role == "A" && challengeHighPriestModifierGoneFrame >= 0 && challengeHighPriestGoopAfterClear >= 0) break;
            // 客机的退出条件不能用帧数猜主机什么时候清理 —— 那是用一个固定常数去套一段
            // 「击杀后多久清房」的未知延迟。三次猜错（窗 1 见到蜡烛后 600 帧、窗 3/4/5 副本消失后
            // 600 帧）都读到了「还没清」的中间值，而那既不是产品行为也不是产品缺陷，是量具离场。
            //
            // 改成按**观测事实**退出：见过 Boss 副本消失之后，本端 Goop 归零（= 清理已到达本端）
            // 或者已经到达「副本消失 + 保活窗」的尽头（= 主机侧清理窗口走完），两者取先到。
            // 后者的长度取自 fixture.json 的 postKillHoldSeconds，与共享夹具的保活窗同一个值。
            if (role != "A" && challengeHighPriestClientBossGone
                && (challengeHighPriestGoopAfterClear == 0
                    || Time.realtimeSinceStartup >= challengeHighPriestClientBossGoneSeconds
                        + ChallengeHighPriestClientTailSeconds)) break;
            yield return null;
        }
        challengeHighPriestRunning = false;
        ChallengeHighPriestSummarize();
    }

    private int challengeHighPriestModeAfterSafe()
    {
        try { return (int)ChallengeManager.ChallengeModeType; }
        catch (Exception) { return -1; }
    }
    // ---------------------------------------------------------------- authority
    private void ChallengeHighPriestSampleAuthority()
    {
        RoomHandler room = challengeHighPriestRoom;
        if (room == null) return;
        if (challengeHighPriestBoss == null) challengeHighPriestBoss = BossFixtureFindBoss(room);

        // ① 修饰器：本端是不是真的装上了、绑到的是不是这间房的 Boss。
        if (challengeHighPriestModifier == null && challengeHighPriestModifierGoneFrame < 0)
        {
            HighPriestChallengeModifier found = UnityEngine.Object.FindObjectOfType<HighPriestChallengeModifier>();
            if (found != null)
            {
                challengeHighPriestModifier = found;
                challengeHighPriestModifierFrame = Time.frameCount;
                AIActor bound = BossFixtureMemberValue(found, "m_boss") as AIActor;
                challengeHighPriestModifierBoundBoss = bound != null && challengeHighPriestBoss != null
                    && ReferenceEquals(bound, challengeHighPriestBoss);
                ChallengeHighPriestRow("modifier",
                    "seen=1;boundBoss=" + ChallengeHighPriestFlag(challengeHighPriestModifierBoundBoss)
                    + ";frame=" + ChallengeHighPriestInt(challengeHighPriestModifierFrame));
            }
        }
        else if (challengeHighPriestModifier != null && challengeHighPriestModifierGoneFrame < 0)
        {
            UnityEngine.Object asObject = challengeHighPriestModifier as UnityEngine.Object;
            if (asObject == null)
            {
                challengeHighPriestModifierGoneFrame = Time.frameCount;
                ChallengeHighPriestRow("modifier", "seen=0;goneFrame=" + ChallengeHighPriestInt(challengeHighPriestModifierGoneFrame));
                // 销毁那一刻的 Goop 读数，以及清理后的读数，是 N5 的判据对。
                challengeHighPriestGoopAtModifierGone = ChallengeHighPriestGoopInRoom(challengeHighPriestRoom);
            }
        }

        // ② Mergo 权重：修饰器把 AttackBehaviorGroup 里那一条拉到 1000 / 冷却 25。
        if (challengeHighPriestBoss != null && challengeHighPriestMergoWeightFrame < 0)
        {
            float weight, cooldown;
            if (ChallengeHighPriestReadMergoWeight(challengeHighPriestBoss, out weight, out cooldown)
                && weight >= 1000f)
            {
                challengeHighPriestMergoWeight = weight;
                challengeHighPriestMergoCooldown = cooldown;
                challengeHighPriestMergoWeightFrame = Time.frameCount;
                ChallengeHighPriestRow("mergoWeight", "weight=" + ChallengeHighPriestNum(weight)
                    + ";cooldown=" + ChallengeHighPriestNum(cooldown)
                    + ";frame=" + ChallengeHighPriestInt(challengeHighPriestMergoWeightFrame));
            }
            else if (weight > 0f && !challengeHighPriestWeightBaselineLogged)
            {
                // 记录基线（原生 1.0），证明后面的 1000 是修饰器写的，不是一开始就有。
                challengeHighPriestWeightBaselineLogged = true;
                challengeHighPriestMergoCooldown = cooldown;
                ChallengeHighPriestRow("mergoWeight", "baseline=" + ChallengeHighPriestNum(weight)
                    + ";cooldown=" + ChallengeHighPriestNum(cooldown));
            }
        }

        // ③ 蜡烛：修饰器在**退出黑房**时 SpawnWave 六具。
        ChallengeHighPriestCountCandles(room, true);

        // ④ 黑房边：SpawnWave 由 OnChangedTerrifyingDarkState(false) 触发，所以黑房必须先亮过。
        ChallengeHighPriestSampleDarkness(room);

        // ⑤ Goop：清理由 OnDestroy 里那句 DelayedClearGoopsInRadius 完成，判据是「先有、后无」。
        if (Time.realtimeSinceStartup >= challengeHighPriestNextGoopSample)
        {
            challengeHighPriestNextGoopSample = Time.realtimeSinceStartup + 1f / ChallengeHighPriestGoopSampleHz;
            int candle;
            int count = ChallengeHighPriestGoopInRoom(challengeHighPriestRoom, true, out candle);
            if (count > challengeHighPriestGoopMax) challengeHighPriestGoopMax = count;
            challengeHighPriestGoopCandleCells = candle;
            if (challengeHighPriestModifierGoneFrame >= 0 && challengeHighPriestGoopAfterClear < 0)
                challengeHighPriestGoopAfterClear = count;
            if (challengeHighPriestRowSequence < ChallengeHighPriestRowsCap && ChallengeHighPriestHeartbeat())
                ChallengeHighPriestRow("goop", "room=" + ChallengeHighPriestInt(count)
                    + ";candle=" + ChallengeHighPriestInt(candle)
                    + ";max=" + ChallengeHighPriestInt(challengeHighPriestGoopMax)
                    + ";modifierGone=" + ChallengeHighPriestInt(challengeHighPriestModifierGoneFrame));
        }
    }

    private static bool ChallengeHighPriestReadMergoWeight(AIActor actor, out float weight, out float cooldown)
    {
        weight = -1f;
        cooldown = -1f;
        if (actor == null || actor.behaviorSpeculator == null || actor.behaviorSpeculator.AttackBehaviors == null) return false;
        List<AttackBehaviorBase> roots = actor.behaviorSpeculator.AttackBehaviors;
        for (int i = 0; i < roots.Count; i++)
        {
            AttackBehaviorGroup group = roots[i] as AttackBehaviorGroup;
            if (group == null || group.AttackBehaviors == null) continue;
            for (int j = 0; j < group.AttackBehaviors.Count; j++)
            {
                AttackBehaviorGroup.AttackGroupItem item = group.AttackBehaviors[j];
                if (item == null) continue;
                HighPriestMergoBehavior mergo = item.Behavior as HighPriestMergoBehavior;
                if (mergo == null) continue;
                weight = item.Probability;
                cooldown = mergo.Cooldown;
                return true;
            }
        }
        return false;
    }

    private void ChallengeHighPriestCountCandles(RoomHandler room, bool authority)
    {
        List<AIActor> enemies = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
        if (enemies == null) return;
        int alive = 0;
        for (int i = 0; i < enemies.Count; i++)
        {
            AIActor enemy = enemies[i];
            if (enemy == null || enemy.healthHaver == null || !enemy.healthHaver.IsAlive) continue;
            if (!string.Equals(enemy.EnemyGuid, ChallengeHighPriestCandleGuid, StringComparison.Ordinal)) continue;
            alive++;
            if (authority)
            {
                int id = enemy.gameObject.GetInstanceID();
                if (!challengeHighPriestCandleFirstFrame.ContainsKey(id))
                {
                    challengeHighPriestCandleFirstFrame[id] = Time.frameCount;
                    challengeHighPriestCandleSeenTotal++;
                    if (challengeHighPriestRowSequence < ChallengeHighPriestRowsCap)
                        ChallengeHighPriestRow("candle", "spawn=1;idx=" + ChallengeHighPriestInt(challengeHighPriestCandleSeenTotal)
                            + ";frame=" + ChallengeHighPriestInt(Time.frameCount));
                }
                if (ChallengeHighPriestRendererVisible(enemy)) challengeHighPriestCandleVisibleFrames++;
            }
        }
        challengeHighPriestCandleSamples++;
        if (alive > challengeHighPriestCandleMax) challengeHighPriestCandleMax = alive;
    }

    private static bool ChallengeHighPriestRendererVisible(AIActor actor)
    {
        try
        {
            return actor != null && actor.sprite != null && actor.sprite.renderer != null
                && actor.sprite.renderer.enabled && actor.gameObject != null && actor.gameObject.activeInHierarchy;
        }
        catch (Exception) { return false; }
    }

    // Goop 清理的量具必须把**整间 Boss 房**包进来，而且两端必须用同一个几何。
    // 原生清理是 `DelayedClearGoopsInRadius(PrimaryPlayer.CenterPosition, 100f)` —— 以玩家为中心。
    // 但本夹具两端各自绕着房间中心转（A 顺时针、B 逆时针），玩家位置不同 ⇒ 同一个半径圈住的
    // 格子不同，读数会随绕圈漂移（窗口 4 实测：主机 2617→3090→3796→4856，客机 2617→5553）；
    // 那份漂移是量具的圆心在动，不是 Goop 在变。
    // 所以判据用**房间中心 + 覆盖整间房的半径**（房间对角线的两倍，对所有 Boss 房够大），
    // 它只回答「这间房里还有没有 Goop」，两端同几何、同分母。
    private static int ChallengeHighPriestGoopInRoom(RoomHandler room)
    {
        if (room == null || room.area == null) return -1;
        int ignored;
        return ChallengeHighPriestGoopInRoom(room, false, out ignored);
    }

    // 残留判定需要知道那 1111 格**属于哪种 Goop**：蜡烛的 GoopDefinition 是 `EternalBlackFire`，
    // 若残留全是别的定义，就说明修饰器的清理其实已经做完，剩下的与本票无关。
    // `DeadlyDeadlyGoopManager.goopDefinition` 是 public（`decompiled/DeadlyDeadlyGoopManager.cs:163`），
    // `CountGoopCircle` 也是 public（`:1861`），所以按定义分别计数就能把残留拆开。
    private static int ChallengeHighPriestGoopInRoom(RoomHandler room, bool perDefinition, out int candleCells)
    {
        candleCells = -1;
        if (room == null || room.area == null) return -1;
        try
        {
            Vector2 center = room.area.UnitCenter;
            Vector2 size = room.area.dimensions.ToVector2();
            float radius = Mathf.Max(size.x, size.y) * 2f;
            if (!perDefinition) return DeadlyDeadlyGoopManager.CountGoopsInRadius(center, radius);
            int total = 0;
            candleCells = 0;
            List<DeadlyDeadlyGoopManager> all = StaticReferenceManager.AllGoops;
            for (int i = 0; i < all.Count; i++)
            {
                DeadlyDeadlyGoopManager manager = all[i];
                if (manager == null) continue;
                int cells = manager.CountGoopCircle(center, radius);
                if (cells <= 0) continue;
                total += cells;
                if (manager.goopDefinition != null
                    && string.Equals(manager.goopDefinition.name, ChallengeHighPriestCandleGoopDefinition,
                        StringComparison.Ordinal))
                    candleCells += cells;
            }
            return total;
        }
        catch (Exception) { return -1; }
    }

    private void ChallengeHighPriestSampleDarkness(RoomHandler room)
    {
        bool dark = room.IsDarkAndTerrifying;
        if (dark == challengeHighPriestDark) return;
        challengeHighPriestDark = dark;
        challengeHighPriestDarkEdges++;
        if (dark)
        {
            challengeHighPriestDarkSeen = true;
            if (challengeHighPriestDarkOnFrame < 0) challengeHighPriestDarkOnFrame = Time.frameCount;
            else if (challengeHighPriestDarkReenterFrame < 0) challengeHighPriestDarkReenterFrame = Time.frameCount;
        }
        else if (challengeHighPriestDarkOnFrame >= 0 && challengeHighPriestDarkOffFrame < 0)
            challengeHighPriestDarkOffFrame = Time.frameCount;
        ChallengeHighPriestRow("dark", "on=" + ChallengeHighPriestFlag(dark)
            + ";edges=" + ChallengeHighPriestInt(challengeHighPriestDarkEdges)
            + ";candles=" + ChallengeHighPriestInt(challengeHighPriestCandleMax));
    }

    // ---------------------------------------------------------------- client
    private void ChallengeHighPriestSampleClient()
    {
        RoomHandler room = challengeHighPriestRoom;
        if (room == null) return;
        challengeHighPriestClientSamples++;
        // 客机端的蜡烛只能是主机 0x13 出生包造出来的复制体；这里按产品的 `enemyStates`
        // 记账（与 `BossFixtureFindReplicaBoss` 同一读法），不扫本端房间对象。
        System.Collections.IDictionary states = Field<System.Collections.IDictionary>("enemyStates");
        if (states != null)
        {
            int alive = 0;
            bool bossSeen = false;
            foreach (System.Collections.DictionaryEntry entry in states)
            {
                object state = entry.Value;
                if (state == null) continue;
                AIActor actor = BossFixtureMemberValue(state, "actor") as AIActor;
                if (actor == null || actor.healthHaver == null) continue;
                if (string.Equals(actor.EnemyGuid, "6c43fddfd401456c916089fdd1c99b1c", StringComparison.Ordinal)
                    && actor.healthHaver.IsAlive)
                {
                    bossSeen = true;
                    challengeHighPriestClientBossSeen = true;
                    continue;
                }
                if (!string.Equals(actor.EnemyGuid, ChallengeHighPriestCandleGuid, StringComparison.Ordinal)) continue;
                alive++;
                int key = Convert.ToInt32(entry.Key, System.Globalization.CultureInfo.InvariantCulture);
                if (!challengeHighPriestClientCandleFirstFrame.ContainsKey(key))
                {
                    challengeHighPriestClientCandleFirstFrame[key] = Time.frameCount;
                    if (challengeHighPriestRowSequence < ChallengeHighPriestRowsCap)
                        ChallengeHighPriestRow("clientCandle", "id=" + ChallengeHighPriestInt(key)
                            + ";frame=" + ChallengeHighPriestInt(Time.frameCount)
                            + ";total=" + ChallengeHighPriestInt(challengeHighPriestClientCandleFirstFrame.Count));
                }
                if (ChallengeHighPriestRendererVisible(actor)) challengeHighPriestClientCandleVisibleFrames++;
            }
            if (alive > challengeHighPriestClientCandleMax) challengeHighPriestClientCandleMax = alive;
            if (!bossSeen && challengeHighPriestClientBossSeen && !challengeHighPriestClientBossGone)
            {
                challengeHighPriestClientBossGone = true;
                challengeHighPriestClientBossGoneFrame = Time.frameCount;
                challengeHighPriestClientBossGoneSeconds = Time.realtimeSinceStartup;
                ChallengeHighPriestRow("clientBoss", "gone=1;frame=" + ChallengeHighPriestInt(challengeHighPriestClientBossGoneFrame));
            }
        }
        ChallengeHighPriestSampleDarkness(room);
        if (Time.realtimeSinceStartup >= challengeHighPriestNextGoopSample)
        {
            challengeHighPriestNextGoopSample = Time.realtimeSinceStartup + 1f / ChallengeHighPriestGoopSampleHz;
            int candle;
            int count = ChallengeHighPriestGoopInRoom(challengeHighPriestRoom, true, out candle);
            if (count > challengeHighPriestGoopMax) challengeHighPriestGoopMax = count;
            challengeHighPriestGoopCandleCells = candle;
            // 客机侧「清理后的读数」：副本消失之后第一次归零。它与主机侧的 `goopAfterClear`
            // 是同一口径的对照值，不是同一个量具。
            if (challengeHighPriestClientBossGone && count == 0 && challengeHighPriestGoopAfterClear < 0)
                challengeHighPriestGoopAfterClear = 0;
            if (challengeHighPriestRowSequence < ChallengeHighPriestRowsCap && ChallengeHighPriestHeartbeat())
                ChallengeHighPriestRow("clientGoop", "room=" + ChallengeHighPriestInt(count)
                    + ";candle=" + ChallengeHighPriestInt(candle)
                    + ";max=" + ChallengeHighPriestInt(challengeHighPriestGoopMax));
        }
    }

    private bool ChallengeHighPriestHeartbeat()
    {
        if (Time.realtimeSinceStartup - challengeHighPriestHeartbeatAt < 1f) return false;
        challengeHighPriestHeartbeatAt = Time.realtimeSinceStartup;
        return true;
    }

    // ---------------------------------------------------------------- publish
    private void ChallengeHighPriestSummarize()
    {
        string modifier = role == "A"
            ? "seen=" + ChallengeHighPriestFlag(challengeHighPriestModifier != null)
                + " boundBoss=" + ChallengeHighPriestFlag(challengeHighPriestModifierBoundBoss)
                + " gone=" + ChallengeHighPriestInt(challengeHighPriestModifierGoneFrame)
            : "seen=" + ChallengeHighPriestFlag(challengeHighPriestClientModifierSeen) + " (client)";
        string weight = "weight=" + ChallengeHighPriestNum(challengeHighPriestMergoWeight)
            + " cooldown=" + ChallengeHighPriestNum(challengeHighPriestMergoCooldown)
            + " frame=" + ChallengeHighPriestInt(challengeHighPriestMergoWeightFrame);
        string candles = role == "A"
            ? "spawned=" + ChallengeHighPriestInt(challengeHighPriestCandleSeenTotal)
                + " maxAlive=" + ChallengeHighPriestInt(challengeHighPriestCandleMax)
                + " visibleFrames=" + ChallengeHighPriestInt(challengeHighPriestCandleVisibleFrames)
            : "replicas=" + ChallengeHighPriestInt(challengeHighPriestClientCandleFirstFrame.Count)
                + " maxAlive=" + ChallengeHighPriestInt(challengeHighPriestClientCandleMax)
                + " visibleFrames=" + ChallengeHighPriestInt(challengeHighPriestClientCandleVisibleFrames);
        string dark = "edges=" + ChallengeHighPriestInt(challengeHighPriestDarkEdges)
            + " on=" + ChallengeHighPriestInt(challengeHighPriestDarkOnFrame)
            + " off=" + ChallengeHighPriestInt(challengeHighPriestDarkOffFrame)
            + " reenter=" + ChallengeHighPriestInt(challengeHighPriestDarkReenterFrame);
        string goop = "max=" + ChallengeHighPriestInt(challengeHighPriestGoopMax)
            + " atGone=" + ChallengeHighPriestInt(challengeHighPriestGoopAtModifierGone)
            + " afterClear=" + ChallengeHighPriestInt(challengeHighPriestGoopAfterClear)
            + " candleCells=" + ChallengeHighPriestInt(challengeHighPriestGoopCandleCells)
            + " localRejects=" + ChallengeHighPriestInt(ChallengeHighPriestLocalGoopRejects())
            + " sweepRemoved=" + ChallengeHighPriestGoopSweepRemoved().ToString(System.Globalization.CultureInfo.InvariantCulture)
            + " removedAccepted=" + ChallengeHighPriestGoopRemovedAccepted().ToString(System.Globalization.CultureInfo.InvariantCulture)
            + " now=" + ChallengeHighPriestInt(ChallengeHighPriestGoopInRoom(challengeHighPriestRoom));
        BossFixtureLogBoth("CHP-SUMMARY role=" + role + " modeBefore=" + ChallengeHighPriestInt(challengeHighPriestModeValueBefore)
            + " modeAfter=" + ChallengeHighPriestInt(challengeHighPriestModeValueAfter)
            + " modifier:[" + modifier + "] weight:[" + weight + "] candles:[" + candles + "]"
            + " dark:[" + dark + "] goop:[" + goop + "] problem=" + (challengeHighPriestProblem ?? "-"));

        ChallengeHighPriestObservation.N1 = ChallengeHighPriestModeLine();
        ChallengeHighPriestObservation.N2 = ChallengeHighPriestWeightLine();
        ChallengeHighPriestObservation.N3 = ChallengeHighPriestCandleLine();
        ChallengeHighPriestObservation.N4 = ChallengeHighPriestDarkLine();
        ChallengeHighPriestObservation.N5 = ChallengeHighPriestGoopLine();
        ChallengeHighPriestObservation.notes = "read-only bounded sample (no PASS): mode=[" + ChallengeHighPriestModeLine()
            + "] weight=[" + ChallengeHighPriestWeightLine() + "] candles=[" + ChallengeHighPriestCandleLine()
            + "] dark=[" + ChallengeHighPriestDarkLine() + "] goop=[" + ChallengeHighPriestGoopLine()
            + "] problem=" + (challengeHighPriestProblem ?? "-");
        if (challengeHighPriestProblem != null)
            challengeHighPriestUnobserved.Add("sample: problem -- " + challengeHighPriestProblem);
    }

    private const string ChallengeHighPriestAbsent = "unobserved(phase-absent:";

    private string ChallengeHighPriestModeLine()
    {
        if (role != "A")
            return "observed(sample-only) role=client challengeActive="
                + ChallengeHighPriestFlag(challengeHighPriestClientChallengeActive)
                + " modifierSeen=" + ChallengeHighPriestFlag(challengeHighPriestClientModifierSeen);
        if (!challengeHighPriestModeSet) return ChallengeHighPriestAbsent + "challenge-mode-not-engaged)";
        return "observed(sample-only) modeBefore=" + ChallengeHighPriestInt(challengeHighPriestModeValueBefore)
            + " modeAfter=" + ChallengeHighPriestInt(challengeHighPriestModeValueAfter)
            + " modifierSeen=" + ChallengeHighPriestFlag(challengeHighPriestModifier != null)
            + " boundBoss=" + ChallengeHighPriestFlag(challengeHighPriestModifierBoundBoss);
    }

    private string ChallengeHighPriestWeightLine()
    {
        if (role != "A") return "observed(sample-only) role=client host-authoritative-ai";
        if (challengeHighPriestMergoWeightFrame < 0) return ChallengeHighPriestAbsent + "mergo-weight-not-raised)";
        return "observed(sample-only) weight=" + ChallengeHighPriestNum(challengeHighPriestMergoWeight)
            + " cooldown=" + ChallengeHighPriestNum(challengeHighPriestMergoCooldown)
            + " frame=" + ChallengeHighPriestInt(challengeHighPriestMergoWeightFrame);
    }

    private string ChallengeHighPriestCandleLine()
    {
        if (role == "A")
        {
            if (challengeHighPriestDarkOffFrame < 0) return ChallengeHighPriestAbsent + "dark-cleared-never-happened)";
            if (challengeHighPriestCandleSeenTotal <= 0) return ChallengeHighPriestAbsent + "spawn-wave-produced-no-candle)";
            return "observed(sample-only) spawned=" + ChallengeHighPriestInt(challengeHighPriestCandleSeenTotal)
                + " maxAlive=" + ChallengeHighPriestInt(challengeHighPriestCandleMax)
                + " visibleFrames=" + ChallengeHighPriestInt(challengeHighPriestCandleVisibleFrames);
        }
        if (challengeHighPriestClientCandleFirstFrame.Count <= 0)
            return ChallengeHighPriestAbsent + "no-candle-replica-observed)";
        return "observed(sample-only) replicas=" + ChallengeHighPriestInt(challengeHighPriestClientCandleFirstFrame.Count)
            + " maxAlive=" + ChallengeHighPriestInt(challengeHighPriestClientCandleMax)
            + " visibleFrames=" + ChallengeHighPriestInt(challengeHighPriestClientCandleVisibleFrames);
    }

    private string ChallengeHighPriestDarkLine()
    {
        if (challengeHighPriestDarkEdges <= 0) return ChallengeHighPriestAbsent + "no-dark-edge-observed)";
        return "observed(sample-only) edges=" + ChallengeHighPriestInt(challengeHighPriestDarkEdges)
            + " on=" + ChallengeHighPriestInt(challengeHighPriestDarkOnFrame)
            + " off=" + ChallengeHighPriestInt(challengeHighPriestDarkOffFrame)
            + " reenter=" + ChallengeHighPriestInt(challengeHighPriestDarkReenterFrame);
    }

    // 产品自己的计数器：`goopLocalAuthorRejects` 在「非主机端本地的游戏要求改 Goop」时加一
    // （`src/EtgMultiplayerGoop.cs:885` / `:1101`）。它是判定「客机有没有在本地生成 Goop」的
    // 直接读数，不靠猜。读不到返回 -1，不填 0。
    private int ChallengeHighPriestLocalGoopRejects()
    {
        try { return Convert.ToInt32(Field<long>("goopLocalAuthorRejects"), System.Globalization.CultureInfo.InvariantCulture); }
        catch (Exception) { return -1; }
    }

    // 快照（baseline）清扫的读数：产品注释说客机本地改出来的 Goop「只有下一次快照清扫会移除」
    // （`src/EtgMultiplayerGoop.cs:880-885`）。这两个计数器就是那句话的实测口径：
    //   goopBaselineManifestSweepRemoved —— 本端地图里多出来、被清扫掉的格子数
    //   goopBaselineAcceptedRemovedTotal  —— 被接受的「权威已移除」格子总数
    // 两者都在 `src/EtgMultiplayerGoopBaseline.cs`（`:365` / `:396`），读不到返回 -1。
    private long ChallengeHighPriestGoopSweepRemoved()
    {
        try { return Field<long>("goopBaselineManifestSweepRemoved"); }
        catch (Exception) { return -1; }
    }

    private long ChallengeHighPriestGoopRemovedAccepted()
    {
        try { return Field<long>("goopBaselineAcceptedRemovedTotal"); }
        catch (Exception) { return -1; }
    }

    private string ChallengeHighPriestGoopLine()
    {
        if (role != "A")
        {
            if (challengeHighPriestGoopMax <= 0) return ChallengeHighPriestAbsent + "no-goop-observed-on-client)";
            return "observed(sample-only) max=" + ChallengeHighPriestInt(challengeHighPriestGoopMax)
                + " candleCellsNow=" + ChallengeHighPriestInt(challengeHighPriestGoopCandleCells)
                + " localRejects=" + ChallengeHighPriestInt(ChallengeHighPriestLocalGoopRejects())
                + " now=" + ChallengeHighPriestInt(ChallengeHighPriestGoopInRoom(challengeHighPriestRoom));
        }
        if (challengeHighPriestModifierGoneFrame < 0) return ChallengeHighPriestAbsent + "modifier-never-destroyed)";
        if (challengeHighPriestGoopAtModifierGone < 0 || challengeHighPriestGoopAfterClear < 0)
            return ChallengeHighPriestAbsent + "goop-readings-missing)";
        return "observed(sample-only) max=" + ChallengeHighPriestInt(challengeHighPriestGoopMax)
            + " atGone=" + ChallengeHighPriestInt(challengeHighPriestGoopAtModifierGone)
            + " afterClear=" + ChallengeHighPriestInt(challengeHighPriestGoopAfterClear)
            + " candleCellsNow=" + ChallengeHighPriestInt(challengeHighPriestGoopCandleCells);
    }
}
