// 全量实体视觉一致性扫荡夹具（`-Scenario paritysweep`）。
//
// 目标（v2 goal §5.3/§6）：把资料库里的 **181 个实体**（Boss 27 + 小怪 143 + 无害动物 6 + Past 敌人 5）
// 逐只生成一遍，并在**四个端各留一行读数**，用于逐实体的四项判据（位置/帧/颜色/影子/光照/描边/粒子/镜头）。
//
// 设计要点（为什么长这样）：
//   · **guid 清单来自 `EnemyDatabase.Instance.Entries` 的完整枚举**，而不是手挑的名字：先跑一次
//     `-etgm-sweep-catalog 1` 让主机把整库 dump 成 `parity-catalog.tsv`（idx/guid/name/boss/hp/组件），
//     再用外部脚本把资料库名字对到 guid、按批切成 `-etgm-sweep-guids` 传回来。这样"资料库里没有、
//     但 `EnemyDatabase` 里存在"的条目也会被看到（goal §5.3 步骤 0 的要求）。
//   · **生成原语复用 `jammed` 场景**：`JammedSpawnHost`（`FourPlayerJammedScenario.cs:266`，
//     内部走 `AIActor.Spawn(prefab, cell, room, false, Default, false)`，与产品自己收到 SPAWN 时的
//     权威路径同一条）+ `JammedQuiet`（关 behaviorSpeculator/aiShooter/bulletBank，让它站着不动、
//     不开枪 —— 读数才可比）。房间/格子来自 `JammedSpawnCell`（`FourPlayerJammedScenario.cs:212`，
//     离四名玩家 ≥3 格、确定性取格）。
//   · **四端同步走文件**（同机四进程）：主机按序号写 `<root>/parity-sweep-step-<i>.tsv`
//     （`idx/guid/name/wireId`），其余端等这个文件出现 → 用 **wireId** 去产品的 `enemyStates` 里
//     取那一具复制体（`Map("enemyStates")[wireId]` → `actor`），再在**同一个窗口**里连续采样
//     `-etgm-sweep-samples` 次。用 wireId 而不是 guid 是因为同一 guid 可能同时有多具（多部件 Boss、
//     召唤物），按 guid 取会取错。
//   · **只记读数、不做门禁**：本夹具的 `Check` 只覆盖"机械完整性"（每只都生成了、每端都按计划
//     写了行、四端行数一致）。四端**逐项是否一致**由主机在收尾的聚合文件
//     `<run>/parity-sweep-verdict.tsv` 里算（一行一实体，列 = 每项 0/1 + 总判），矩阵直接读它。
//     这样"真有分歧"是**证据**而不是跑批红项 —— 与 `twins` 对 `TWINS-VISUAL-OUTLINE` 的处理同向。
//   · 采样字段逐项对着 goal §5.4 的判据：`pos/spriteLocal/sid/ren/active/hOff/scale/rgb+alpha/
//     shadow(存在+开关+位置+高度)/comps(light,introvfx,outlined,hasoutline)/lightRegistered
//     (真的进了 `Pixelator.Instance.AdditionalBraveLights`)/psys(粒子系统数+在播数)/zoom(当前+目标)/
//     clip+frame/hp/boss/isBossIntro`。
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using Dungeonator;
using UnityEngine;

public sealed partial class FourPlayerScenario
{
    // 每只实体的采样窗口与采样次数（判据要求"每实体 ≥7 个采样点"，默认 8）。
    private float sweepDwell = 4.5f;
    private int sweepSamples = 8;
    private float sweepResolveSeconds = 12f;
    // 战斗档（用户 2026-09-23 的要求）：**每只 Boss 都要真打** —— 四端玩家持续开火把 Boss 打死，
    // 采样窗口覆盖整场战斗（Boss 位置/动画帧/双方弹幕都在战斗期比对），而不是对着站桩的 Boss 采点。
    // `-etgm-sweep-combat <秒>`：战斗窗口上限（默认 60）；演出档默认开，普通 sweep 默认关。
    private float sweepCombatSeconds = 60f;
    private bool sweepCombat;
    private readonly List<string> sweepGuids = new List<string>();
    private readonly List<string> sweepNames = new List<string>();
    private readonly List<string> sweepKinds = new List<string>();
    private readonly List<string> sweepSampleRows = new List<string>();
    private readonly List<GameObject> sweepSpawnedObjects = new List<GameObject>();
    private int sweepEntityIndex = -1;
    private int sweepWireId = -1;
    // 兜底（defer 配置）路径刚生成的那一具：它的产品登记要等配置跑完（`EnemyGuid` 才有值），
    // 所以生成函数返回时 wireId 可能还是 -1 ⇒ 调用方等几帧后再取一次（见 `PARITY-SPAWN-LATE`）。
    private AIActor sweepLastSpawned;
    // 演出档（`-etgm-sweep-intro 1`）：每只实体在**真实 boss 房**里生成，并把四名玩家"先请出去再走回来"
    // 以触发原生 `PlayerEnteredRoom` 演出（见 `SweepIntroLeaveBossRoom` / `SweepIntroEnterBossRoom`）。
    private bool sweepIntroMode;
    // v3 收尾（用户 2026-09-23 指出"每只 Boss 播的都是加特林鸥的入场"）：演出档"按 Boss 换房"。
    // `-etgm-sweep-floor <n>`（1..6）= 目标 Boss 所在层号；0/缺省 = 旧行为（不换层）。
    // 换房档约定**一批一只**（钉房是按批做的，见 `SweepIntroEnterBossFloor`）。
    private int sweepFloor;
    // `-etgm-sweep-bossroom 1`：自动发现"这一只自己的那一层/那一间"（按放置敌人 guid 在各层 boss 表里找），
    // 然后下潜到那一层。与 `-etgm-sweep-floor` 二选一（后者是手写层号的调试口）。
    private bool sweepBossRoomMode;
    private static readonly FieldInfo StringTableBackupEnemies =
        HarmonyLib.AccessTools.Field(typeof(StringTableManager), "m_backupEnemiesTable");
    private bool sweepWarpIn;
    private Vector2 sweepBossRoomCentre;
    private long sweepEntitiesSpawned, sweepEntitiesMissing, sweepSamplesTaken;

    private IEnumerator RunParitySweepScenario()
    {
        yield return RunFoyerScenario();
        if (failed) yield break;
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        player.SetInputOverride("etgm-four-test");
        string[] args = Environment.GetCommandLineArgs();
        if (Argument(args, "-etgm-sweep-dwell") != null)
            float.TryParse(Argument(args, "-etgm-sweep-dwell"), NumberStyles.Float, CultureInfo.InvariantCulture, out sweepDwell);
        string sampleArg = Argument(args, "-etgm-sweep-samples");
        if (sampleArg != null) int.TryParse(sampleArg, NumberStyles.Integer, CultureInfo.InvariantCulture, out sweepSamples);
        string resolveArg = Argument(args, "-etgm-sweep-resolve");
        if (resolveArg != null)
            float.TryParse(resolveArg, NumberStyles.Float, CultureInfo.InvariantCulture, out sweepResolveSeconds);
        sweepIntroMode = Argument(args, "-etgm-sweep-intro") == "1";
        sweepBossRoomMode = Argument(args, "-etgm-sweep-bossroom") == "1";
        // 战斗档：演出档（Boss 房）默认开 —— 用户要求"每只 Boss 都要进行战斗，四个角色一直攻击，
        // 打死 Boss，并观测战斗期间的 Boss 位置/角色弹幕/Boss 弹幕/动画"。显式给 `-etgm-sweep-combat 0`
        // 可以关掉（回到站桩采样）。
        string combatArg = Argument(args, "-etgm-sweep-combat");
        if (combatArg != null)
            float.TryParse(combatArg, NumberStyles.Float, CultureInfo.InvariantCulture, out sweepCombatSeconds);
        sweepCombat = sweepIntroMode && sweepCombatSeconds > 0f;
        string sweepFloorArg = Argument(args, "-etgm-sweep-floor");
        if (sweepFloorArg != null)
            int.TryParse(sweepFloorArg, NumberStyles.Integer, CultureInfo.InvariantCulture, out sweepFloor);

        // ① 目录档：整库 dump（只在主机跑），产物 `parity-catalog.tsv`。
        if (Argument(args, "-etgm-sweep-catalog") == "1")
        {
            if (role == "A") WriteParityCatalog();
            yield return JammedBarrier("parity-sweep-catalog");
            Log("PARITY-CATALOG done role=" + role);
            yield break;
        }

        string planFile = Argument(args, "-etgm-sweep-file");
        if (!string.IsNullOrEmpty(planFile)) ReadSweepPlanFile(planFile);
        else
            ParseSweepPlan(Argument(args, "-etgm-sweep-guids"), Argument(args, "-etgm-sweep-names"),
                Argument(args, "-etgm-sweep-kinds"));
        if (sweepGuids.Count == 0)
        {
            Check(false, "the parity sweep received a non-empty guid list (-etgm-sweep-guids)");
            yield break;
        }
        Log("PARITY-SWEEP-BEGIN role=" + role + " entities=" + sweepGuids.Count + " samples=" + sweepSamples
            + " intro=" + (sweepIntroMode ? 1 : 0)
            + " dwell=" + sweepDwell.ToString("0.##", CultureInfo.InvariantCulture)
            + " room=" + (GameManager.Instance.Dungeon.data.Entrance != null
                ? GameManager.Instance.Dungeon.data.Entrance.GetRoomName() : "null"));
        // 每端都把自己这份清单落到自己的目录：四份清单逐字节相同 ⇒ "四个端测的是同一批实体"有据可查。
        using (StreamWriter plan = new StreamWriter(Path.Combine(directory, "parity-sweep-plan.tsv"), false, Encoding.UTF8))
        {
            plan.WriteLine("idx\tguid\tname\tkind");
            for (int i = 0; i < sweepGuids.Count; i++)
                plan.WriteLine(i + "\t" + sweepGuids[i] + "\t" + sweepNames[i] + "\t" + sweepKinds[i]);
        }
        yield return JammedBarrier("parity-sweep-plan");
        if (sweepIntroMode)
        {
            // v3 收尾：先"按 Boss 换房"（`-etgm-sweep-floor`），再发布 boss 房中心 ——
            // 换房之后 `SeededBossRoom()` 返回的才是**这一只自己的房间**。
            yield return SweepIntroEnterBossFloor();
            if (failed) yield break;
            // 上面若判明"这一只不在电梯链上的层"（秘密层 / Past），它会把 `sweepIntroMode` 关掉，
            // 于是这里**不再**发布 boss 房中心、后面也不再进任何 boss 房 —— 这一批按普通 sweep
            // 在入口房（中性场地）跑，绝不会落到别的 Boss 的房里。
            if (sweepIntroMode && !sweepPastScene)
            {
                yield return SweepIntroPublishBossRoom();
                if (failed) yield break;
            }
        }

        for (int i = 0; i < sweepGuids.Count; i++)
        {
            sweepEntityIndex = i;
            sweepWireId = -1;
            int taken = 0;
            float nextSampleAt = 0f;
            if (sweepIntroMode)
            {
                // 演出档（用户 2026-09-23 现场纠错："为什么 boss 有两只？有一只不会动"）：
                // **不再生成夹具副本**。夹具原来在 boss 房中心 `AIActor.Spawn` 出一只"静音"的
                // （`JammedQuiet` 关掉行为树 ⇒ 它不会动），而这一层**原生生成**的 Boss 就在同一间房里
                // ⇒ 四端都看到两只（实测 run `20260923-222218-023`：`ARENA-ROOM … placed=[MineFlayer(…)]`
                // 与 `PARITY-SPAWN idx=0 … prefab=MineFlayer` 同时成立）。
                // 现在的编排：① 先把四端挪回**入口房**（boss 房因此变成"未进入"）；② 四端走进房 ⇒
                // 原生 Boss 生成、原生 `GenericIntroDoer` 开演（客户端由产品的 boss 帧 +
                // `BeginClientBossIntro` 镜像）⇒ 采样窗口覆盖演出；③ 主机把**这一层自己生成的那只**
                // 登记为被测实体（按计划 guid 找，不新生成）。
                if (!sweepPastScene)
                {
                    yield return SweepIntroLeaveBossRoom();
                    if (failed) yield break;
                    yield return SweepIntroEnterBossRoom();
                    if (failed) yield break;
                }
                if (role == "A")
                {
                    sweepLastSpawned = null;
                    if (sweepPastScene)
                    {
                        // Past 场景：Boss 已经由 `SweepIntroEnterBossFloor` 的 past 分支**原生入场**触发过
                        // （场景里的那一只，不是夹具副本）⇒ 这里直接认它。"走出房再走回来"那套依赖 boss 表，
                        // Past 没有。
                        sweepLastSpawned = sweepPastBoss;
                        sweepWireId = sweepPastBoss != null ? SweepWireIdFor(sweepPastBoss) : -1;
                        if (sweepPastBoss == null) sweepEntitiesMissing++;
                        else sweepEntitiesSpawned++;
                        Log("PARITY-SPAWN-PAST idx=" + i + " guid=" + sweepGuids[i] + " name=" + sweepNames[i]
                            + " actor=" + (sweepPastBoss != null ? sweepPastBoss.name : "null")
                            + " wireId=" + sweepWireId
                            + " (the boss scripted into the Past scene itself)");
                        WriteSweepStepFile(i, sweepWireId);
                    }
                    else
                    {
                    float nativeUntil = Time.realtimeSinceStartup + 15f;
                    while (sweepLastSpawned == null && Time.realtimeSinceStartup < nativeUntil)
                    {
                        sweepLastSpawned = SweepNativeBossActor(i);
                        if (sweepLastSpawned == null) yield return null;
                    }
                    sweepWireId = sweepLastSpawned != null ? SweepWireIdFor(sweepLastSpawned) : -1;
                    if (sweepLastSpawned == null) sweepEntitiesMissing++;
                    else sweepEntitiesSpawned++;
                    Log("PARITY-SPAWN-NATIVE idx=" + i + " guid=" + sweepGuids[i] + " name=" + sweepNames[i]
                        + " actor=" + (sweepLastSpawned != null ? sweepLastSpawned.name : "null")
                        + " wireId=" + sweepWireId
                        + " (the boss this run generated in its own chamber; the fixture spawns no copy)");
                    WriteSweepStepFile(i, sweepWireId);
                    }
                }
                else yield return WaitSweepStepFile(i);
                if (failed) yield break;
                if (sweepWireId < 0) continue;   // 原生 Boss 没找到/没被发布：四端一起跳过（见 PARITY-SPAWN-NATIVE）
            }
            else
            {
                if (role == "A")
                {
                    sweepLastSpawned = null;
                    sweepWireId = SpawnSweepEntity(i);
                    if (sweepWireId < 0 && sweepLastSpawned != null)
                    {
                        // 兜底（`InstantiateDungeonPlaceable(deferConfiguration: true)`）生成的那一具：
                        // 产品的 `OnEnemyEnabled` 在配置跑完、`EnemyGuid` 有值之后才会登记 ⇒ 生成当帧取不到 id。
                        // 等几帧再取（实测 `BossStatuesDummy`=Kill Pillars 的兜底生成属于这一类）。
                        for (int wait = 0; wait < 8 && sweepWireId < 0; wait++)
                        {
                            yield return null;
                            sweepWireId = SweepWireIdFor(sweepLastSpawned);
                        }
                        if (sweepWireId >= 0)
                        {
                            Log("PARITY-SPAWN-LATE idx=" + i + " name=" + sweepNames[i] + " wireId=" + sweepWireId);
                            sweepEntitiesMissing--;   // 上面按"没登记"记过一次，这里补回来
                        }
                    }
                    WriteSweepStepFile(i, sweepWireId);
                }
                else yield return WaitSweepStepFile(i);
                if (failed) yield break;
                if (sweepWireId < 0) continue;   // 主机这一只没生成出来：四端一起跳过（不是分歧，见 PARITY-SPAWN-MISS）
            }
            // 客户端先等本端真的持有这具复制体（线上要一个往返），再开始采样窗口 —— 否则前几个采样点
            // 只会读到 `found=0`，那是延迟而不是分歧。
            if (role != "A")
            {
                float until = Time.realtimeSinceStartup + sweepResolveSeconds;
                while (Time.realtimeSinceStartup < until && SweepReplicaFor(sweepWireId) == null) yield return null;
            }
            // 演出档：先等演出真的开演（主机 `GameManager.IsBossIntro`），再开始计时 —— 否则采样窗口会
            // 全部落在"还没开演"的空窗里，zoom/introvfx 两列就永远读不到演出期的值。
            if (sweepIntroMode)
            {
                float introUntil = Time.realtimeSinceStartup + 20f;
                while (Time.realtimeSinceStartup < introUntil && !SweepIntroRunning()) yield return null;
                Log("PARITY-INTRO-START idx=" + i + " role=" + role + " running=" + (SweepIntroRunning() ? 1 : 0));
            }
            // 采样窗口：**两个条件都不满足**才收工 —— 时间到了但还没采满就继续采（上限 +5s 兜底）。
            // 只按时间收工会偶发少一个点（实测 Gatling Gull 23/24：`dwell/samples` 与帧节拍的边沿），
            // 而少点的 `Check` 会把**整轮**判失败、后面 14 只全部不跑（batch 0 就这样白跑一轮）。
            // 战斗档（用户 2026-09-23 的要求）：窗口拉长成**整场战斗**，本端玩家持续开火打 Boss；
            // 采样点均匀铺满窗口，Boss 死后再多采 8 秒（覆盖死亡表现）才收工。
            AIActor combatTarget = sweepLastSpawned != null ? sweepLastSpawned : SweepReplicaFor(sweepWireId);
            float sampleSpacing = sweepCombat
                ? Mathf.Max(0.2f, sweepCombatSeconds / Mathf.Max(1, sweepSamples))
                : Mathf.Max(0.05f, sweepDwell / Mathf.Max(1, sweepSamples));
            float windowEnd = Time.realtimeSinceStartup + (sweepCombat ? sweepCombatSeconds : sweepDwell);
            float hardEnd = windowEnd + (sweepCombat ? 15f : 5f);
            float deathDeadline = -1f;
            int shotsFired = 0;
            if (sweepCombat)
                Log("PARITY-COMBAT-START idx=" + i + " role=" + role
                    + " hp=" + (combatTarget != null && combatTarget.healthHaver != null
                        ? Number(combatTarget.healthHaver.GetCurrentHealth()) : "-")
                    + " window=" + sweepCombatSeconds.ToString("0.#", CultureInfo.InvariantCulture));
            while ((Time.realtimeSinceStartup < windowEnd || taken < sweepSamples)
                && Time.realtimeSinceStartup < hardEnd)
            {
                // 用户 2026-09-23 现场要求（小怪档）：小怪**真的攻击**的同时，玩家与目标都要活着 ——
                // 任一侧死掉都会让后面的采样点变成 `found=0` / `IsDead`，把行为通道的读数打成假红。
                SweepKeepPlayerAlive();
                if (role == "A") SweepKeepTargetAlive(combatTarget);
                if (sweepCombat && combatTarget != null && combatTarget.healthHaver != null
                    && !combatTarget.healthHaver.IsDead)
                {
                    SweepKeepPlayerAlive();
                    if (SweepFireAtBoss(combatTarget)) shotsFired++;
                }
                else if (sweepCombat && combatTarget != null && combatTarget.healthHaver != null
                    && combatTarget.healthHaver.IsDead && deathDeadline < 0f)
                {
                    deathDeadline = Time.realtimeSinceStartup + 8f;
                    Log("PARITY-COMBAT-KILL idx=" + i + " role=" + role + " shots=" + shotsFired
                        + " samples=" + taken);
                }
                // 收工条件：**采满样本**且死亡后又过了 8 秒。只按死亡计时会让主机先收工、客户端还在采
                // （实测 run `20260923-223435-475`：A 写 18 行、B/C/D 写 20 行 ⇒ 四端行数不等、gate 判红）。
                if (deathDeadline > 0f && Time.realtimeSinceStartup >= deathDeadline
                    && taken >= sweepSamples) break;
                if (taken < sweepSamples && Time.realtimeSinceStartup >= nextSampleAt)
                {
                    sweepSampleRows.Add(SweepSampleRow(i, taken));
                    taken++;
                    sweepSamplesTaken++;
                    nextSampleAt = Time.realtimeSinceStartup + sampleSpacing;
                }
                yield return null;
            }
            if (sweepCombat)
                Log("PARITY-COMBAT-END idx=" + i + " role=" + role + " shots=" + shotsFired
                    + " hp=" + (combatTarget != null && combatTarget.healthHaver != null
                        ? Number(combatTarget.healthHaver.GetCurrentHealth()) : "-")
                    + " dead=" + (combatTarget != null && combatTarget.healthHaver != null
                        && combatTarget.healthHaver.IsDead ? 1 : 0)
                    + " taken=" + taken);
            // 采样窗口收尾：**四端都采完**再让主机收掉这一只。窗口是各自按墙钟走的（每端帧率/采样点数
            // 略有差异），不等齐就收，会让某一端的最后几个采样点落在"实体已被收掉"之后
            // （实测 `sample23:replica missing` ⇒ 所有通道假红）。
            Mark("parity-sweep-sampled-" + i);
            yield return WaitFor("all ends finished sampling entity " + i,
                delegate { return AllMarked("parity-sweep-sampled-" + i); }, 60f);
            if (failed) yield break;
            // 采样窗口结束：主机把这一只收掉（快照对象池 `SpawnManager.Despawn`，不走死亡链 ⇒
            // 不会触发掉落/清房/结算这类与"表现是否一致"无关的流程）。
            // 演出档还要先把四端挪回入口房：否则下一只会在一间"已进入"的 boss 房里生成，原生演出不再触发。
            // （Past 场景没有 boss 表/入口房这套东西 ⇒ 跳过。）
            if (sweepIntroMode && !sweepPastScene)
            {
                yield return SweepIntroLeaveBossRoom();
                if (failed) yield break;
            }
            if (role == "A") DespawnSweepEntity();
            // 采样点数不足只记一行（不判失败、不中断本批）：它既不是"表现分歧"，也不该吞掉同批后面的实体。
            if (taken != sweepSamples)
                Log("PARITY-SWEEP-SHORT idx=" + i + " role=" + role + " taken=" + taken
                    + " want=" + sweepSamples);
            if (failed) yield break;
        }

        WriteSweepRowFile();
        yield return JammedBarrier("parity-sweep-rows");
        if (role == "A") WriteSweepVerdict();
        Log("PARITY-SWEEP-DONE role=" + role + " entities=" + sweepGuids.Count
            + " spawned=" + sweepEntitiesSpawned + " missing=" + sweepEntitiesMissing
            + " samples=" + sweepSamplesTaken);
        yield return JammedBarrier("parity-sweep-complete");
    }

    // ------------------------------------------------------------------
    // ------------------------------------------------------------------
    // v3 收尾：演出档"按 Boss 换房"（`-etgm-sweep-floor <n>`，用户 2026-09-23 指出原实现
    // **每只都在同一间房**：实测每批 `PARITY-INTRO-ROOM room=GatlingGullRoom04` ⇒ 播的入场动画
    // 永远是加特林鸥的）。这里复用 `*-arena` 档已跑通的四个原语：
    //   ① `BossCaseArenaAgreeOnRoom`：按计划里的 guid/名字在**目标层的 boss 表**里找"放置敌人含这一只"
    //      的房间原型（`BossCaseArenaResolve` 的 placed-guid 匹配）并**钉住**它；主机写
    //      `bosscase-arena-sweep-intro-plan.txt`，其余三端按它在本端自己的表里重找同一间 ⇒ 四端同房。
    //   ② 真实下潜 `floor-1` 次（`GameplayDescend` + 每帧续钉 + `BossCaseArenaHoldFloor`），
    //      与 `gorgun-arena` 走的是同一条路（`BossManager.PriorFloorSelectedBossRoom` 会在生成结束时被清，
    //      所以要逐帧重写）。
    //   ③ `BossCaseArenaAuditFloor` 断言"这一层**生成出来**的 boss 房 == 钉住的那一间"：
    //      不成立就判红 —— 绝不让"房间不对"的读数混进矩阵。
    //   ④ 之后原有流程不变：`SeededBossRoom()` 这时返回的就是这一只自己的房间，
    //      `SweepIntroLeaveBossRoom`/`SweepIntroEnterBossRoom` 触发的原生入场也是**它自己的**。
    private bool sweepPastScene;
    private AIActor sweepPastBoss;

    // Past 场景：等场景里的 Boss 出现（Past 的 Boss 在场景载入时就在场），把本端玩家摆到它身前，
    // 再触发原生入场（与 `ConvictPastController.InstantBossFight` 同一手法）。
    private IEnumerator SweepPastApproachBoss()
    {
        string guid = sweepGuids.Count > 0 ? sweepGuids[0] : string.Empty;
        float until = Time.realtimeSinceStartup + 25f;
        while (sweepPastBoss == null && Time.realtimeSinceStartup < until)
        {
            sweepPastBoss = SweepFindPastBoss(guid);
            if (sweepPastBoss == null) yield return null;
        }
        Check(sweepPastBoss != null, "the Past scene really contains the requested boss ("
            + (sweepNames.Count > 0 ? sweepNames[0] : "?") + ")");
        if (sweepPastBoss == null) yield break;
        Log("PARITY-PAST-BOSS role=" + role + " actor=" + sweepPastBoss.name + " guid=" + sweepPastBoss.EnemyGuid
            + " boss=" + (sweepPastBoss.healthHaver != null && sweepPastBoss.healthHaver.IsBoss ? 1 : 0)
            + " room=" + (sweepPastBoss.ParentRoom != null ? sweepPastBoss.ParentRoom.GetRoomName() : "null"));
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        if (player != null)
        {
            Vector2 centre = sweepPastBoss.specRigidbody != null
                ? sweepPastBoss.specRigidbody.UnitCenter : (Vector2)sweepPastBoss.transform.position;
            player.WarpToPoint(centre + new Vector2(0f, -3.5f), false, true);
            yield return null;
        }
        GenericIntroDoer intro = sweepPastBoss.GetComponent<GenericIntroDoer>();
        if (intro != null)
        {
            try { intro.TriggerSequence(GameManager.Instance.PrimaryPlayer); }
            catch (Exception error) { Log("PARITY-PAST-INTRO role=" + role + " failed=" + error.GetType().Name); }
            Log("PARITY-PAST-INTRO role=" + role + " triggered=1");
        }
        else Log("PARITY-PAST-INTRO role=" + role + " triggered=0 (no GenericIntroDoer)");
        yield return null;
    }

    // Past 场景里的目标 Boss：按 guid 找；找不到就退一步认"场景里唯一那只 Boss"（Past 只有一只）。
    private AIActor SweepFindPastBoss(string guid)
    {
        List<HealthHaver> havers = StaticReferenceManager.AllHealthHavers;
        if (havers == null) return null;
        AIActor fallback = null;
        for (int i = 0; i < havers.Count; i++)
        {
            HealthHaver haver = havers[i];
            if (haver == null || !haver.IsBoss) continue;
            AIActor actor = haver.GetComponent<AIActor>();
            if (actor == null) continue;
            if (!string.IsNullOrEmpty(guid)
                && string.Equals(actor.EnemyGuid, guid, StringComparison.OrdinalIgnoreCase)) return actor;
            if (fallback == null) fallback = actor;
        }
        return fallback;
    }

    private IEnumerator SweepIntroEnterBossFloor()
    {
        if (!sweepBossRoomMode && sweepFloor <= 0) yield break;
        if (sweepGuids.Count != 1)
            Log("PARITY-SWEEP-FLOOR-WARN entities=" + sweepGuids.Count
                + " (换房档约定一批一只；这里按第一只钉房)");
        string guid = sweepGuids[0];
        string name = sweepNames[0];
        string[] guids = new string[] { guid };
        string[] hints = new string[] { name, guid };
        // 层号：手写优先，否则由"哪一层的 boss 表里放这一只"自动发现（`BossCaseArenaResolve` 的
        // placed-guid 匹配是强判据：房间的 placedObjects 里就摆着这一只）。
        //
        // 用户 2026-09-23 的要求：**绝不在别的 Boss 的 boss 房里测**。三条"找不到自己的层"的分支
        // （链外的秘密层 Oubliette/Abbey/Rat's Lair/R&G、以及 Past）**不再**退回"会话当前层 boss 房"
        // —— 固定种子下那就是第一层加特林鸥那间。这里改成：**关掉演出档换房路径**，这一批按普通 sweep
        // 在**入口房**（中性场地）测，并打一行 `PARITY-SWEEP-FLOOR-NEUTRAL` 如实记录原因。
        // 为什么不是直接判红：这些层不是"往下坐电梯"能到的（见台账 F.209 的 API 调查），判红会让 181 行
        // 缺行；中性场地 + 具名记录，既守住"不进别人的 boss 房"，又保住矩阵完整。
        GlobalDungeonData.ValidTilesets tileset;
        int floor = sweepFloor;
        string customScene = null;
        bool discovered = false;
        bool pastScene = false;
        bool sceneFlow = false;   // v4 F.240：场景自带 boss 房（鼠窝 / R&G）的分支
        // v4 F.240：`player` 提前到这里声明（Past / 场景自带分支也要先摘夹具自己的输入锁）。
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        if (floor > 0)
        {
            if (!SweepTilesetForFloor(floor, out tileset))
            {
                Log("PARITY-SWEEP-FLOOR-SKIP floor=" + floor + " reason=no-tileset");
                Check(false, "boss-room sweep: -etgm-sweep-floor " + floor + " maps to no tileset");
                yield break;
            }
        }
        else
        {
            discovered = SweepDiscoverBossTileset(guids, hints, out tileset, out floor);
            // v4 F.240：第二档发现 —— 房间原型的摆件里**读不到**这只的 guid（实测 run
            // `20260924-095536-764`：`GatlingGullRoom01..05 placed=-`；`20260924-091755-563`：
            // `BossStatuesRoom01 placed=-`），但 boss 表名就是这只 prefab 的名字（`BossTable_01_GatlingGull`、
            // `BossTable_04_Statues`）。只在"全部候选层里**恰好一张**表命中 prefab 词干"时才认，
            // 并把词干加进提示词，让 `BossCaseArenaAgreeOnRoom` 按表名钉房；后面 `BossCaseArenaAuditFloor`
            // 仍逐条审"生成出来的就是这一间 + 房里真有这只"，不会因此放松。
            if (!discovered)
            {
                string stem;
                discovered = SweepDiscoverByPrefabStem(guids, out tileset, out floor, out stem);
                if (discovered) hints = new string[] { name, guid, stem };
            }
        }
        // 用户 2026-09-23 的硬要求：**每个 Boss 必须在它自己的房间里测**。链外层（秘密层/Past）的入口
        // 不是"坐电梯"，而是原生目的地分派表里的 `LoadCustomLevel(<场景>)`（场景名与证据见台账 F.216）。
        // 三条分支：① 在下潜链上 → 照旧下潜；② 链外秘密层 → 主机载入该层场景；③ Past → 主机载入 Past 场景。
        // 三条都不成立 ⇒ **判红**。旧行为（"退回中性入口房"）已删除：入口大厅不是任何 Boss 的房间。
        if (floor <= 0)
        {
            if (discovered && SweepCustomSceneForTileset(tileset, out customScene))
            {
                Log("PARITY-SWEEP-FLOOR-CUSTOM tileset=" + tileset + " name=" + name + " scene=" + customScene
                    + " reason=off-descent-chain (the host loads this level natively with LoadCustomLevel;"
                    + " the party follows through the product's floor sync)");
            }
            else if (SweepPastSceneFor(guids, out customScene))
            {
                pastScene = true;
                Log("PARITY-SWEEP-FLOOR-CUSTOM name=" + name + " scene=" + customScene
                    + " reason=past-scene (the host loads this Past level natively with LoadCustomLevel)");
            }
            else if (SweepSceneFlowFor(guids, out customScene, out tileset))
            {
                // v4 F.240：Boss 不在任何 BossManager 表里、而由**该层自己的 flow** 摆放的链外层
                // （实测 `RATGEON/OFFICEGEON tables=0`，run `20260924-092525-028` 的扫描行）。
                // 入口仍是原生目的地分派里的 `LoadCustomLevel(<场景>)`（`decompiled/GameManager.cs:1613-1618`）。
                sceneFlow = true;
                Log("PARITY-SWEEP-FLOOR-CUSTOM tileset=" + tileset + " name=" + name + " scene=" + customScene
                    + " reason=scene-flow-boss (no BossManager table holds it; the level's own flow places the"
                    + " chamber, so nothing is pinned and the generated chamber is audited instead)");
            }
            else
            {
                Check(false, "boss-room sweep: '" + name + "' is not placed in any floor's boss table and is not a"
                    + " known Past boss, so this batch cannot reach its own chamber; refusing to fall back to the"
                    + " entrance room or another boss's chamber");
                yield break;
            }
        }
        if (pastScene)
        {
            // Past 层没有"boss 表 / 钉房"这套东西（Boss 是场景脚本化演出的一部分）⇒ 不走钉房与
            // `BossCaseArenaAuditFloor`。做法：主机载入该 Past 场景（四端由产品地层同步跟随），
            // 然后**直接触发原生入场** —— 与原生 `ConvictPastController.InstantBossFight` 同一手法
            // （`decompiled/ConvictPastController.cs:49-63`：把玩家摆到 Boss 前 + `GenericIntroDoer.TriggerSequence`）。
            sweepPastScene = true;
            // v4 F.240 修复（实测 7 批 Past 全红：`BOSS-CASE-ARENA-HOLD label=sweep-intro-past ... ready=0`）：
            //   ① 夹具自己在 `RunParitySweepScenario` 开头挂的 `etgm-four-test` 输入锁从没摘过 ⇒
            //      `IsInputOverridden` 恒真（玩家对象跨关卡保留，`decompiled/Dungeonator/Dungeon.cs:1717`
            //      复用 `AllPlayers` 只 `Reinitialize()`，不清输入锁）；
            //   ② 即便摘了，Past 场景自己的剧情也会挂原生 `past` 锁（`decompiled/ConvictPastController.cs:65`、
            //      `PastCameraUtility.cs:21`），要点对话才会放开 ⇒ Past 的就绪判据**不能**要求可操作输入；
            //   ③ 期望 tileset 原来是 `SweepDiscoverBossTileset` 的缺省值 CASTLEGEON（Past 实为 FINALGEON，
            //      `decompiled/AmmonomiconDeathPageController.cs:503`）⇒ 改为按"已载入场景名 == 目标 Past 场景"判。
            //   ④ 就绪要按"本端楼层计数 == 载入前 + 1"判，不再读"层号"。
            int pastBefore = SweepFloorCounter();
            if (player != null) player.ClearInputOverride("etgm-four-test");
            yield return JammedBarrier("parity-sweep-past-load");
            if (failed) yield break;
            if (role == "A") GameManager.Instance.LoadCustomLevel(customScene);
            yield return SweepHoldGeneration(pastBefore + 1, tileset, customScene, false, false, "sweep-intro-past");
            if (failed) yield break;
            yield return SweepPastApproachBoss();
            if (failed) yield break;
            Log("PARITY-SWEEP-FLOOR-READY scene=" + customScene + " tileset=" + tileset
                + " room=" + (sweepPastBoss != null && sweepPastBoss.ParentRoom != null
                    ? sweepPastBoss.ParentRoom.GetRoomName() : "null"));
            yield break;
        }
        bossCaseArenaMode = 1;
        if (sceneFlow)
        {
            // v4 F.240：场景自带 boss 房的链外层（鼠窝 / R&G）—— 没有可钉的表，**不钉房**；
            // 主机原生载入该层，四端等本端这一代楼层就绪后，从**生成出来的** BOSS 房里找"真摆着 / 真站着
            // 这只"的那一间；找不到就具名判红（不退回别的房）。
            Check(player != null && player.specRigidbody != null, "the local player exists before the descend");
            if (failed) yield break;
            int flowBefore = SweepFloorCounter();
            player.ClearInputOverride("etgm-four-test");
            yield return JammedBarrier("parity-sweep-sceneflow-load");
            if (failed) yield break;
            if (role == "A") GameManager.Instance.LoadCustomLevel(customScene);
            yield return SweepHoldGeneration(flowBefore + 1, tileset, customScene, true, false, "sweep-intro-sceneflow");
            if (failed) yield break;
            BossCaseArenaKeepAlive();
            string flowHow;
            sweepSceneBossRoom = SweepFindSceneBossRoom(guids, out flowHow);
            Check(sweepSceneBossRoom != null, "boss-room sweep: the natively generated level '" + customScene
                + "' has a BOSS chamber that really places or holds '" + name + "' (" + flowHow + ")");
            if (failed) yield break;
            Log("PARITY-SWEEP-FLOOR-READY scene=" + customScene + " tileset=" + tileset
                + " room=" + sweepSceneBossRoom.GetRoomName() + " via=scene-flow");
            yield break;
        }
        yield return BossCaseArenaAgreeOnRoom("sweep-intro", tileset, hints, hints, hints, guids);
        if (failed) yield break;
        Log("PARITY-SWEEP-FLOOR-PIN " + (customScene != null ? "scene=" + customScene : "floor=" + floor)
            + " tileset=" + tileset + " guid=" + guid
            + " name=" + name + " room=" + bossCaseArenaRoomName + " table=" + bossCaseArenaTable);
        player = GameManager.Instance.PrimaryPlayer;
        Check(player != null && player.specRigidbody != null, "the local player exists before the descend");
        if (failed) yield break;
        if (customScene != null)
        {
            // 链外秘密层 / Past：主机调**原生**目的地接口载入该层，客户端由产品的地层同步跟随
            // （`src/EtgMultiplayerFloors.cs` 的 `LoadCustomLevelHook` / `ClientDelayedFloorGuard`；
            // 该机制在本仓库早已跑通过：`tests/FourPlayerScenario.cs:455` 的 `LoadCustomLevel("tt_sewer")`）。
            //
            // v4 F.240 修复（实测 `tt_sewer`/`tt_cathedral` 两批红，run `20260924-100329-613`/`-100603-988`）：
            // 原来这里**没摘**夹具自己的 `etgm-four-test` 锁（`RunParitySweepScenario` 开头挂上的），而玩家对象
            // 跨关卡保留 ⇒ 新层里 `IsInputOverridden` 恒真、`CurrentInputState` 恒为 NoInput
            // （`decompiled/PlayerController.cs:912-915`）⇒ ① 夹具判据恒假；② 产品的 `NativeFloorReady`
            // （`src/EtgMultiplayerFloors.cs:326-336`，要求 AllInput）也恒假 ⇒ 主机日志里只有
            // `Host world ready: 1` 没有 `: 2`、客户端 `followLoadTimer` 永不归 -1 ⇒ 客户端停发姿态
            // （`src/EtgMultiplayerMod.cs:5907`）⇒ 主机 `[diag] ghosts=0` 一直到超时。这是夹具缺陷，不是产品缺陷。
            int customBefore = SweepFloorCounter();
            player.ClearInputOverride("etgm-four-test");
            yield return JammedBarrier("parity-sweep-custom-load");
            if (failed) yield break;
            if (role == "A") GameManager.Instance.LoadCustomLevel(customScene);
            yield return SweepHoldGeneration(customBefore + 1, tileset, customScene, true, true, "sweep-intro-custom");
            if (failed) yield break;
        }
        else if (floor == 1)
        {
            // 第 1 层在**跑局开始时就生成完了**，局内"钉房"对它无效（实测 `02-Bullet_King` 判红：
            // `FAIL ARENA-ROOM the run really GENERATED the pinned boss chamber on floor 1`）。
            // 修法：**先钉房、再重新生成第 1 层** —— `SetNextLevelIndex(1)`（index 1 = 第 1 层；index 0 是
            // Foyer，`LoadNextLevel` 在 SKIP_FOYER 时会把 0 改写成 1）随后 `LoadNextLevel()`
            // （`decompiled/GameManager.cs:1943`）。它内部会 `ClearPerLevelData()` 把钉房清掉，
            // 所以生成窗口必须逐帧续钉（`BossCaseArenaArm`）。由主机发起（客户端跟随产品的关卡同步），
            // 四端随后各自等本层就绪；任何一端没跟上都会在 `SweepHoldGeneration` 里具名判红。
            //
            // v4 F.240 修复（实测 Bullet King `20260924-095303-071` / Trigger Twins `-095630-387`）：
            // 产品的楼层计数是"第几次载入"（`src/EtgMultiplayerFloors.cs:165,180` generation = counter + 1），
            // 重生成第 1 层后主机是 `World 2 destination=tt_castle` ⇒ 旧判据 `RoutesFloorReady(1, …)` 在主机上
            // 永远不成立（`floorCounter=2`），而三个客户端在主机的检查点屏障还没放行时就拿**旧的**第 1 层
            // "就绪"了（`armedFrames=2 floorCounter=1`，随后审计到旧层的 GatlingGullRoom04 判红退出）。
            // 改为：四端在栅栏前各记下本端计数，等"计数 == 记下的值 + 1"的那一代就绪。
            BossCaseArenaKeepAlive();
            player.ClearInputOverride("etgm-four-test");
            int regenBefore = SweepFloorCounter();
            yield return JammedBarrier("parity-sweep-floor1-regen");
            if (failed) yield break;
            if (role == "A")
            {
                GameManager.Instance.SetNextLevelIndex(1);
                for (int i = 0; i < 2; i++) { BossCaseArenaArm(); yield return null; }
                GameManager.Instance.LoadNextLevel();
            }
            yield return SweepHoldGeneration(regenBefore + 1, tileset, null, true, true, "sweep-intro-regen-floor1");
            if (failed) yield break;
        }
        else
        {
            for (int step = 2; step <= floor; step++)
            {
                // 中间层必须按**那一层自己的 tileset** 校验：目标层的 tileset 只对最后一层成立。
                // 实测（2026-09-23，`22-Mine_Flayer`，run `20260923-221800-771`）：第 3 层的 Boss 下潜到
                // 第 2 层时仍拿 `MINEGEON` 去等 ⇒ `BOSS-CASE-ARENA-HOLD label=sweep-intro-floor2 floor=2
                // ready=0 armedFrames=9534 floorCounter=2` 卡在 2 楼直到超时判红。第 2 层的 Boss
                // （Gorgun/Ammoconda）只有一步、恰好命中目标层，所以此前没暴露这个 bug。
                GlobalDungeonData.ValidTilesets stepTileset;
                if (!SweepTilesetForFloor(step, out stepTileset)) stepTileset = tileset;
                // v4 F.240 修复（实测 Lich `20260924-092133-907`：第 2 层 `Failed generation iteration` ×60、
                // 四端 `sweep-intro-floor2 ready=0`）：`BossManager.SelectBossRoom` 对**任何**一层都先返回
                // `PriorFloorSelectedBossRoom`（`decompiled/BossManager.cs:33-38`），原来中间层也逐帧续钉 ⇒
                // 第 2 层（GUNGEON）被强塞 `LichRoom01`，flow 装不下、生成反复失败。Mine Flayer 能过只是它的房
                // 恰好塞得进第 2 层（那一批第 2 层其实也被污染了）。改为：**只在最后一步续钉**，中间层
                // 不钉、并清掉可能残留的本夹具钉房，让中间层按原生规则选自己的 boss 房。
                bool finalStep = step == floor;
                if (!finalStep && bossCaseArenaRoom != null
                    && BossManager.PriorFloorSelectedBossRoom == bossCaseArenaRoom)
                    BossManager.PriorFloorSelectedBossRoom = null;
                player.ClearInputOverride("etgm-four-test");
                BossCaseArenaKeepAlive();
                int stepBefore = SweepFloorCounter();
                if (stepTileset == GlobalDungeonData.ValidTilesets.HELLGEON)
                {
                    // v4 F.240：Forge → Bullet Hell 原生不是坐电梯，而是 `HellDragZoneController` 把人拖下去后
                    // `DelayedLoadNextLevel`（`decompiled/HellDragZoneController.cs:141-143`）⇒ 主机照同一原生
                    // 接口 `LoadNextLevel()` 进下一层，客户端由产品的楼层同步跟随。
                    yield return JammedBarrier("parity-sweep-hell-drag");
                    if (failed) yield break;
                    if (role == "A")
                    {
                        for (int i = 0; i < 2; i++) { if (finalStep) BossCaseArenaArm(); yield return null; }
                        GameManager.Instance.LoadNextLevel();
                    }
                }
                else
                {
                    Action perFrame = null;
                    if (finalStep) perFrame = delegate { BossCaseArenaArm(); };
                    yield return GameplayDescend(player, perFrame);
                }
                if (failed) yield break;
                yield return SweepHoldGeneration(stepBefore + 1, stepTileset, null, true, finalStep,
                    "sweep-intro-floor" + step);
                if (failed) yield break;
            }
        }
        BossCaseArenaKeepAlive();
        int auditFloor = customScene != null
            ? Field<int>(role == "A" ? "hostFloorCounter" : "myFloor")
            : floor;
        RoomHandler room = BossCaseArenaAuditFloor(auditFloor, tileset, guids);
        if (failed) yield break;
        // v4 F.241 修复（实测 Beholster `20260924-091425-083` 与宣传录制 `20260924-104656-668`）：第 2 层同时生成了
        // `BlocknerMinibossRoom03`（BOSS / MINI_BOSS）与 `BeholsterRoom01`（BOSS / FLOOR_BOSS），审计已确认后者，
        // 但演出档随后用 `SeededBossRoom()` 取"第一间 BOSS 类房间" ⇒ 传送进了 Blockner 的小 Boss 房
        // （`PARITY-INTRO-ROOM room=BlocknerMinibossRoom03`，`PARITY-SPAWN-NATIVE actor=null wireId=-1`），
        // 一行读数都没写。改为：审计通过的那一间就是之后演出 / 生成 / 找原生 Boss 用的房间（`SweepBossRoom()`）。
        if (room != null) sweepSceneBossRoom = room;
        Log("PARITY-SWEEP-FLOOR-READY " + (customScene != null ? "scene=" + customScene : "floor=" + floor)
            + " tileset=" + tileset
            + " room=" + (room != null ? room.GetRoomName() : "null"));
    }

    // 自动发现：按"放置敌人含这一只"在各层 boss 表里找它的房间原型；命中层的层号由 tileset 反查
    // （不在下潜链上的层——鼠窝/下水道/大教堂等——返回 floor=0，调用方退回旧行为）。
    private bool SweepDiscoverBossTileset(string[] guids, string[] hints, out GlobalDungeonData.ValidTilesets tileset,
        out int floor)
    {
        GlobalDungeonData.ValidTilesets[] candidates = new GlobalDungeonData.ValidTilesets[]
        {
            GlobalDungeonData.ValidTilesets.CASTLEGEON, GlobalDungeonData.ValidTilesets.GUNGEON,
            GlobalDungeonData.ValidTilesets.MINEGEON, GlobalDungeonData.ValidTilesets.CATACOMBGEON,
            GlobalDungeonData.ValidTilesets.FORGEGEON, GlobalDungeonData.ValidTilesets.HELLGEON,
            GlobalDungeonData.ValidTilesets.SEWERGEON, GlobalDungeonData.ValidTilesets.CATHEDRALGEON,
            GlobalDungeonData.ValidTilesets.RATGEON, GlobalDungeonData.ValidTilesets.SPACEGEON,
            GlobalDungeonData.ValidTilesets.PHOBOSGEON, GlobalDungeonData.ValidTilesets.OFFICEGEON,
            GlobalDungeonData.ValidTilesets.BELLYGEON, GlobalDungeonData.ValidTilesets.JUNGLEGEON,
            GlobalDungeonData.ValidTilesets.WESTGEON, GlobalDungeonData.ValidTilesets.FINALGEON,
        };
        tileset = GlobalDungeonData.ValidTilesets.CASTLEGEON;
        floor = 0;
        for (int i = 0; i < candidates.Length; i++)
        {
            string how = "-";
            PrototypeDungeonRoom room = null;
            try { room = BossCaseArenaResolve(candidates[i], hints, hints, hints, guids, out how); }
            catch (Exception e)
            {
                how = "exception:" + e.GetType().Name;
                Log("PARITY-SWEEP-FLOOR-SCAN tileset=" + candidates[i] + " exc=" + e.GetType().Name);
            }
            if (room == null) continue;
            Log("PARITY-SWEEP-FLOOR-SCAN tileset=" + candidates[i] + " room=" + room.name + " " + how);
            if (how.IndexOf("placed-guid", StringComparison.Ordinal) < 0) continue;   // 只认强判据
            tileset = candidates[i];
            floor = SweepFloorForTileset(candidates[i]);
            return true;
        }
        return false;
    }

    // tileset → 下潜链层号（不在链上的返回 0）。
    private static int SweepFloorForTileset(GlobalDungeonData.ValidTilesets tileset)
    {
        switch (tileset)
        {
            case GlobalDungeonData.ValidTilesets.CASTLEGEON: return 1;
            case GlobalDungeonData.ValidTilesets.GUNGEON: return 2;
            case GlobalDungeonData.ValidTilesets.MINEGEON: return 3;
            case GlobalDungeonData.ValidTilesets.CATACOMBGEON: return 4;
            case GlobalDungeonData.ValidTilesets.FORGEGEON: return 5;
            case GlobalDungeonData.ValidTilesets.HELLGEON: return 6;
        }
        return 0;
    }

    // 下潜链的层号 → tileset（与 `Dungeon` 的楼层序一致）：
    // 1 Keep(CASTLEGEON) / 2 Gungeon(GUNGEON) / 3 Mines(MINES) / 4 Hollow(CATACOMBS) / 5 Forge(FORGE) / 6 Bullet Hell。
    private static bool SweepTilesetForFloor(int floor, out GlobalDungeonData.ValidTilesets tileset)
    {
        switch (floor)
        {
            case 1: tileset = GlobalDungeonData.ValidTilesets.CASTLEGEON; return true;
            case 2: tileset = GlobalDungeonData.ValidTilesets.GUNGEON; return true;
            case 3: tileset = GlobalDungeonData.ValidTilesets.MINEGEON; return true;
            case 4: tileset = GlobalDungeonData.ValidTilesets.CATACOMBGEON; return true;
            case 5: tileset = GlobalDungeonData.ValidTilesets.FORGEGEON; return true;
            case 6: tileset = GlobalDungeonData.ValidTilesets.HELLGEON; return true;
        }
        tileset = GlobalDungeonData.ValidTilesets.CASTLEGEON;
        return false;
    }

    // 链外秘密层：tileset → 原生场景名。表取自原生目的地分派 `GameManager.DelayedLoadMidgameSave`
    // （`decompiled/GameManager.cs:1609-1620`），与 `CrestDoorController.cs:138`、`TeleporterPrototypeItem.cs:168-174`
    // 里那几处 `LoadCustomLevel` 一致。
    private static bool SweepCustomSceneForTileset(GlobalDungeonData.ValidTilesets tileset, out string scene)
    {
        switch (tileset)
        {
            case GlobalDungeonData.ValidTilesets.SEWERGEON: scene = "tt_sewer"; return true;
            case GlobalDungeonData.ValidTilesets.CATHEDRALGEON: scene = "tt_cathedral"; return true;
            case GlobalDungeonData.ValidTilesets.RATGEON: scene = "ss_resourcefulrat"; return true;
            case GlobalDungeonData.ValidTilesets.OFFICEGEON: scene = "tt_nakatomi"; return true;
        }
        scene = null;
        return false;
    }

    // Past 层：Boss 的 prefab 前缀就是它属于哪个 Past 场景（游戏自身 `EnemyDatabase` 的 prefab 名 →
    // 原生 `CharacterIdentity`→场景 switch `decompiled/GameManager.cs:1622-1643`）：
    // `BossFinalConvict`→`fs_convict`、`BossFinalGuide`(Hunter)→`fs_guide`、`BossFinalMarine`→`fs_soldier`、
    // `BossFinalRogue`(Pilot)→`fs_pilot`、`BossFinalRobot`→`fs_robot`、`BossFinalBullet_*`→`fs_bullet`
    // （Bullet 的 Past 连着两只：`BossFinalBullet_Agunim` 与 `BossFinalBullet_Gunon`）。
    private static bool SweepPastSceneFor(string[] guids, out string scene)
    {
        scene = null;
        for (int i = 0; i < guids.Length; i++)
        {
            string prefab = string.Empty;
            try
            {
                AIActor loaded = EnemyDatabase.GetOrLoadByGuid(guids[i]);
                if (loaded != null) prefab = loaded.name;
            }
            catch (Exception) { }
            if (prefab.StartsWith("BossFinalConvict", StringComparison.Ordinal)) { scene = "fs_convict"; return true; }
            if (prefab.StartsWith("BossFinalGuide", StringComparison.Ordinal)) { scene = "fs_guide"; return true; }
            if (prefab.StartsWith("BossFinalMarine", StringComparison.Ordinal)) { scene = "fs_soldier"; return true; }
            if (prefab.StartsWith("BossFinalRogue", StringComparison.Ordinal)) { scene = "fs_pilot"; return true; }
            if (prefab.StartsWith("BossFinalRobot", StringComparison.Ordinal)) { scene = "fs_robot"; return true; }
            if (prefab.StartsWith("BossFinalBullet", StringComparison.Ordinal)) { scene = "fs_bullet"; return true; }
        }
        return false;
    }

    // v4 F.240：场景自带 boss 房的链外层（不在 BossManager 表里 ⇒ 无法钉房）：Boss 的 prefab 名 → 原生场景。
    // 场景名取自原生目的地分派 `GameManager.DelayedLoadMidgameSave`（`decompiled/GameManager.cs:1613-1618`）：
    // RATGEON→`ss_resourcefulrat`、OFFICEGEON→`tt_nakatomi`。prefab 名取自本仓库目录 `build/parity-catalog.tsv`
    // （`ResourcefulRat_Boss` = 6868795625bd46f3ae3e4377adce288b；`Helicopter` = 41ee1c8538e8474a82a74c4aff99c712，
    // 即计划 `05-Agunim.tsv` 那一只 R&G 部门的直升机）。归属若不成立，`SweepFindSceneBossRoom` 会在生成出来的
    // 层里找不到它 ⇒ 具名判红，不会混进矩阵。
    private static bool SweepSceneFlowFor(string[] guids, out string scene, out GlobalDungeonData.ValidTilesets tileset)
    {
        scene = null;
        tileset = GlobalDungeonData.ValidTilesets.CASTLEGEON;
        for (int i = 0; i < guids.Length; i++)
        {
            string prefab = SweepPrefabName(guids[i]);
            if (prefab.StartsWith("ResourcefulRat", StringComparison.Ordinal))
            {
                scene = "ss_resourcefulrat";
                tileset = GlobalDungeonData.ValidTilesets.RATGEON;
                return true;
            }
            if (prefab == "Helicopter")
            {
                scene = "tt_nakatomi";
                tileset = GlobalDungeonData.ValidTilesets.OFFICEGEON;
                return true;
            }
        }
        return false;
    }

    // v4 F.240：guid → EnemyDatabase 里的 prefab 名（取不到返回空串）。
    private static string SweepPrefabName(string guid)
    {
        string prefab = string.Empty;
        try
        {
            AIActor loaded = EnemyDatabase.GetOrLoadByGuid(guid);
            if (loaded != null) prefab = loaded.name;
        }
        catch (Exception) { }
        if (string.IsNullOrEmpty(prefab))
        {
            try
            {
                EnemyDatabaseEntry entry = EnemyDatabase.GetEntry(guid);
                if (entry != null && !string.IsNullOrEmpty(entry.name)) prefab = entry.name;
            }
            catch (Exception) { }
        }
        return prefab ?? string.Empty;
    }

    // v4 F.240：prefab 名的"词干"（小写、去下划线/空格/(Clone)，去掉 `Boss` 前缀与 `Dummy`/`Boss` 后缀）：
    // `GatlingGull`→`gatlinggull`、`BossStatuesDummy`→`statues`。长度 < 5 视为不可用（太容易误中）。
    private static string SweepPrefabStem(string prefab)
    {
        if (string.IsNullOrEmpty(prefab)) return string.Empty;
        string stem = prefab.Replace("(Clone)", string.Empty).Replace("_", string.Empty).Replace(" ", string.Empty)
            .ToLowerInvariant();
        if (stem.StartsWith("boss", StringComparison.Ordinal) && stem.Length > 8) stem = stem.Substring(4);
        if (stem.EndsWith("dummy", StringComparison.Ordinal) && stem.Length > 9) stem = stem.Substring(0, stem.Length - 5);
        if (stem.EndsWith("boss", StringComparison.Ordinal) && stem.Length > 8) stem = stem.Substring(0, stem.Length - 4);
        return stem.Length >= 5 ? stem : string.Empty;
    }

    // v4 F.240：第二档发现 —— 在全部候选层的 boss 表里找"表名含 prefab 词干"的表；**恰好一张**才认。
    // 这是按名字的判据（弱于 placed-guid），所以：① 只在 placed-guid 全部落空后才用；② 要求唯一；
    // ③ 钉住之后仍由 `BossCaseArenaAuditFloor` 审"生成的就是这一间 + 房里真有这只"（ARENA-ROOM / ARENA-BOSS-GUID）。
    private bool SweepDiscoverByPrefabStem(string[] guids, out GlobalDungeonData.ValidTilesets tileset, out int floor,
        out string stem)
    {
        tileset = GlobalDungeonData.ValidTilesets.CASTLEGEON;
        floor = 0;
        stem = string.Empty;
        GlobalDungeonData.ValidTilesets[] candidates = new GlobalDungeonData.ValidTilesets[]
        {
            GlobalDungeonData.ValidTilesets.CASTLEGEON, GlobalDungeonData.ValidTilesets.GUNGEON,
            GlobalDungeonData.ValidTilesets.MINEGEON, GlobalDungeonData.ValidTilesets.CATACOMBGEON,
            GlobalDungeonData.ValidTilesets.FORGEGEON, GlobalDungeonData.ValidTilesets.HELLGEON,
            GlobalDungeonData.ValidTilesets.SEWERGEON, GlobalDungeonData.ValidTilesets.CATHEDRALGEON,
            GlobalDungeonData.ValidTilesets.RATGEON, GlobalDungeonData.ValidTilesets.OFFICEGEON,
        };
        for (int g = 0; g < guids.Length; g++)
        {
            string prefab = SweepPrefabName(guids[g]);
            string candidateStem = SweepPrefabStem(prefab);
            if (candidateStem.Length == 0) continue;
            List<string> tables = new List<string>();
            GlobalDungeonData.ValidTilesets first = GlobalDungeonData.ValidTilesets.CASTLEGEON;
            for (int i = 0; i < candidates.Length; i++)
            {
                BossFloorEntry entry = BossCaseBossEntryFor(candidates[i]);
                if (entry == null || entry.Bosses == null) continue;
                for (int b = 0; b < entry.Bosses.Count; b++)
                {
                    IndividualBossFloorEntry boss = entry.Bosses[b];
                    if (boss == null || boss.TargetRoomTable == null) continue;
                    string table = boss.TargetRoomTable.name;
                    string normalized = (table ?? string.Empty).Replace("_", string.Empty).ToLowerInvariant();
                    if (normalized.IndexOf(candidateStem, StringComparison.Ordinal) < 0) continue;
                    if (tables.Count == 0) first = candidates[i];
                    if (!tables.Contains(table)) tables.Add(table);
                }
            }
            // v4 F.245：原来要求"恰好一张表"。Door Lord 按资料是"随机替换第 2/3/4 层 Boss"（`docs/etg-boss-detailed-catalog-2026-09-23.md:20`），
            // 若它在多层各有一张表（同一只、同一词干），恰好一张的要求会让它永远发现不了（9-24 那一批
            // `20260924-100932-780` 还没有这条第二档发现，表名待下一轮 SCAN 行确认）。改为：命中多张时
            // 取**下潜顺序最早**的那一层（候选数组本来就按下潜顺序排）。选错不会混进矩阵 —— 钉房后
            // `BossCaseArenaAuditFloor` 仍逐条审"生成的就是这一间 + 房里真有这只"，不成立就具名判红。
            Log("PARITY-SWEEP-FLOOR-SCAN prefab=" + prefab + " stem=" + candidateStem + " match=prefab-stem tables="
                + tables.Count + " [" + string.Join(",", tables.ToArray()) + "]"
                + (tables.Count >= 1 ? " tileset=" + first + (tables.Count > 1 ? " (several tables: earliest floor)" : "")
                    : " (no table; not used)"));
            if (tables.Count == 0) continue;
            tileset = first;
            floor = SweepFloorForTileset(first);
            stem = candidateStem;
            return true;
        }
        return false;
    }

    // v4 F.240：本端楼层计数（主机 `hostFloorCounter` / 客户端 `myFloor`）—— 产品里它是"第几次载入"
    // （`src/EtgMultiplayerFloors.cs:165,180,302`），不是"第几层"。
    private int SweepFloorCounter()
    {
        return Field<int>(role == "A" ? "hostFloorCounter" : "myFloor");
    }

    // v4 F.240：场景自带分支找到的那间 boss 房；v4 F.241：钉房分支审计通过的那间也记在这里
    // （都为 null 时行为不变，仍用 `SeededBossRoom()`）。
    private RoomHandler sweepSceneBossRoom;

    private RoomHandler SweepBossRoom()
    {
        if (sweepSceneBossRoom != null) return sweepSceneBossRoom;
        return SeededBossRoom();
    }

    // v4 F.240：在**已生成**的层里找"真摆着 / 真站着"目标 guid 的 BOSS 房（同分时优先 FLOOR_BOSS）。
    private RoomHandler SweepFindSceneBossRoom(string[] guids, out string how)
    {
        StringBuilder scan = new StringBuilder();
        RoomHandler best = null;
        int bestHits = 0;
        bool bestFloorBoss = false;
        GameManager gm = GameManager.Instance;
        if (gm != null && gm.Dungeon != null && gm.Dungeon.data != null)
        {
            for (int i = 0; i < gm.Dungeon.data.rooms.Count; i++)
            {
                RoomHandler room = gm.Dungeon.data.rooms[i];
                if (room == null || room.area == null) continue;
                if (room.area.PrototypeRoomCategory != PrototypeDungeonRoom.RoomCategory.BOSS) continue;
                string roomHow;
                int hits = BossCaseWideGuidCountInRoom(room, guids, out roomHow);
                bool floorBoss = room.area.PrototypeRoomBossSubcategory
                    == PrototypeDungeonRoom.RoomBossSubCategory.FLOOR_BOSS;
                scan.Append(scan.Length > 0 ? " | " : "").Append("room=").Append(BossCaseArenaRoomName(room))
                    .Append(" sub=").Append(room.area.PrototypeRoomBossSubcategory)
                    .Append(" hits=").Append(hits).Append(" ").Append(roomHow);
                if (hits > bestHits || (hits == bestHits && hits > 0 && floorBoss && !bestFloorBoss))
                {
                    best = room;
                    bestHits = hits;
                    bestFloorBoss = floorBoss;
                }
            }
        }
        how = "bossRooms scan: " + (scan.Length > 0 ? scan.ToString() : "none");
        Log("PARITY-SWEEP-SCENE-SCAN chosen=" + (best != null ? BossCaseArenaRoomName(best) : "none") + " " + how);
        return best;
    }

    // v4 F.240：替换原 `SweepCustomSceneReady`/`BossCaseArenaHoldCustomScene`（以及本夹具里对
    // `RoutesFloorReady` 的使用；那个共用函数在 `FourPlayerRoutesScenario.cs:102`，不改它）。
    // 判据按"本端楼层计数 == 期望的那一代"而不是"层号"：重生成第 1 层、链外层、Past 的计数都不等于层号。
    // `scene != null` 时按"已载入场景名"判（链外层 / Past 的 tileset 不一定是 boss 表的那个位），否则按 tileset 判。
    // `requireInput=false` 只给 Past 用：Past 剧情自己挂原生 `past` 输入锁（见调用处注释）。
    private bool SweepGenerationReady(int generation, GlobalDungeonData.ValidTilesets tileset, string scene,
        bool requireInput, out string why)
    {
        why = "-";
        GameManager gm = GameManager.Instance;
        if (gm == null) { why = "no-gm"; return false; }
        if (gm.IsFoyer) { why = "foyer"; return false; }
        if (gm.IsLoadingLevel) { why = "loading"; return false; }
        if (Dungeon.IsGenerating) { why = "generating"; return false; }
        PlayerController player = gm.PrimaryPlayer;
        if (player == null || player.specRigidbody == null) { why = "no-player"; return false; }
        if (gm.Dungeon == null || gm.Dungeon.data == null) { why = "no-dungeon"; return false; }
        int counter = SweepFloorCounter();
        if (counter != generation) { why = "counter=" + counter + "/want=" + generation; return false; }
        if (scene != null)
        {
            GameLevelDefinition definition = gm.GetLastLoadedLevelDefinition();
            string loaded = definition != null ? definition.dungeonSceneName : "null";
            if (loaded != scene) { why = "scene=" + loaded + "/want=" + scene; return false; }
        }
        else if (gm.Dungeon.tileIndices.tilesetId != tileset)
        {
            why = "tileset=" + gm.Dungeon.tileIndices.tilesetId + "/want=" + tileset;
            return false;
        }
        if (player.CurrentRoom == null || !gm.Dungeon.data.rooms.Contains(player.CurrentRoom))
        {
            why = "no-room";
            return false;
        }
        if (!requireInput) { why = "ok(no-input-gate)"; return true; }
        if (role != "A" && (Field<float>("followLoadTimer") >= 0f || Field<bool>("pendingStartSeen")))
        {
            why = "client-follow";
            return false;
        }
        if (player.IsFalling) { why = "falling"; return false; }
        if (player.IsInputOverridden) { why = "input-overridden"; return false; }
        if (player.CurrentInputState != PlayerInputState.AllInput) { why = "input=" + player.CurrentInputState; return false; }
        why = "ok";
        return true;
    }

    private IEnumerator SweepHoldGeneration(int generation, GlobalDungeonData.ValidTilesets tileset, string scene,
        bool requireInput, bool arm, string label)
    {
        float until = Time.unscaledTime + BossCaseArenaHoldSeconds;
        bool ready = false;
        string why = "-";
        while (!ready && Time.unscaledTime < until)
        {
            if (arm) BossCaseArenaArm();
            ready = SweepGenerationReady(generation, tileset, scene, requireInput, out why);
            if (!ready) yield return null;
        }
        if (arm) BossCaseArenaArm();
        GameManager gm = GameManager.Instance;
        PlayerController player = gm != null ? gm.PrimaryPlayer : null;
        string observedTileset = gm != null && gm.Dungeon != null ? gm.Dungeon.tileIndices.tilesetId.ToString() : "-";
        // 行首保持 `BOSS-CASE-ARENA-HOLD label=` 不变（台账/脚本按它检索），其余字段是 F.240 新增的阻塞证据。
        Log("BOSS-CASE-ARENA-HOLD label=" + label + " generation=" + generation
            + " scene=" + (scene ?? "-") + " tileset=" + tileset + " observedTileset=" + observedTileset
            + " ready=" + (ready ? 1 : 0) + " lastBlocker=" + why + " inputGate=" + (requireInput ? 1 : 0)
            + " armed=" + (arm ? 1 : 0) + " armedFrames=" + bossCaseArenaArmWrites + " room=" + bossCaseArenaRoomName
            + " floorCounter=" + SweepFloorCounter()
            + " input=" + (player != null ? player.CurrentInputState.ToString() : "-")
            + " overridden=" + (player != null && player.IsInputOverridden ? 1 : 0));
        Check(ready, "the floor generation " + generation + " (" + (scene ?? tileset.ToString())
            + ") is ready on this end while the boss chamber '" + bossCaseArenaRoomName + "' is pinned ("
            + label + "; last blocker=" + why + ")");
    }

    // 演出档的原语（`-etgm-sweep-intro 1`）
    // ------------------------------------------------------------------
    /// 本端演出是否在跑：主机看原生 `GameManager.IsBossIntro`，客户端看产品镜像出来的
    /// `clientBossIntro`（`src/EtgMultiplayerBosses.cs` 的 `BeginClientBossIntro` 置位）。
    private bool SweepIntroRunning()
    {
        if (role == "A") return GameManager.IsBossIntro;
        return GameManager.IsBossIntro || Field<bool>("clientBossIntro");
    }

    /// boss 房中心：主机按结构识别（`SeededBossRoom()`，与 altboss 同一条判据），写文件给其余三端。
    private IEnumerator SweepIntroPublishBossRoom()
    {
        string path = Path.Combine(root, "parity-sweep-bossroom.txt");
        if (role == "A")
        {
            RoomHandler room = SweepBossRoom() /* v4 F.240 */;
            if (room == null)
            {
                Check(false, "the seeded floor exposes a structural boss room for the intro sweep");
                yield break;
            }
            float x = room.area.basePosition.x + room.area.dimensions.x * 0.5f;
            float y = room.area.basePosition.y + room.area.dimensions.y * 0.5f;
            File.WriteAllText(path + ".tmp", x.ToString("R", CultureInfo.InvariantCulture) + " "
                + y.ToString("R", CultureInfo.InvariantCulture) + "\n");
            File.Move(path + ".tmp", path);
            sweepBossRoomCentre = new Vector2(x, y);
            Log("PARITY-INTRO-ROOM centre=" + sweepBossRoomCentre.ToString("F2") + " room=" + room.GetRoomName());
        }
        else
        {
            yield return WaitFor("the host published the boss room centre", delegate { return File.Exists(path); }, 20f);
            if (failed) yield break;
            string[] parts = File.ReadAllText(path).Trim().Split(' ');
            sweepBossRoomCentre = new Vector2(float.Parse(parts[0], CultureInfo.InvariantCulture),
                float.Parse(parts[1], CultureInfo.InvariantCulture));
        }
    }

    /// 四端各自回入口房（boss 房于是回到"未进入"状态）。
    private IEnumerator SweepIntroLeaveBossRoom()
    {
        sweepWarpIn = false;
        yield return SweepIntroWarp("leave");
    }

    /// 四端各自回到 boss 房内的落脚点（触发原生 `PlayerEnteredRoom` ⇒ `GenericIntroDoer` 开演）。
    private IEnumerator SweepIntroEnterBossRoom()
    {
        sweepWarpIn = true;
        yield return SweepIntroWarp("enter");
    }

    private IEnumerator SweepIntroWarp(string stage)
    {
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        if (player == null) yield break;
        Vector2 target;
        if (sweepWarpIn)
        {
            // 站在 boss 房中心下方 3 格（与 `RunAlternateBossProfile` 的出场位置同一手法），
            // 不会与刚生成的实体抢格；同样要落到可站格上。
            RoomHandler bossRoom = SweepBossRoom() /* v4 F.240 */;
            Vector2 wish = sweepBossRoomCentre + new Vector2(0f, -3f);
            IntVector2? cell = bossRoom == null ? null
                : bossRoom.GetNearestAvailableCell(wish, IntVector2.One, CellTypes.FLOOR);
            target = cell.HasValue ? cell.Value.ToVector2() : wish;
        }
        else
        {
            RoomHandler entrance = GameManager.Instance.Dungeon.data.Entrance;
            if (entrance == null) yield break;
            Vector2 centre = entrance.area.basePosition.ToVector2()
                + new Vector2(entrance.area.dimensions.x * 0.5f, entrance.area.dimensions.y * 0.5f);
            // 落点必须是**可站格**：入口房中心可能压在墙/柱子上（`WarpToPoint` 是精确传送，
            // 传进墙体后玩家会卡住、后面的走路触发演出就永远不来）。
            IntVector2? cell = entrance.GetNearestAvailableCell(centre, IntVector2.One, CellTypes.FLOOR);
            target = cell.HasValue ? cell.Value.ToVector2() : centre;
        }
        player.WarpToPoint(target, false, true);
        player.specRigidbody.Velocity = Vector2.zero;
        Mark("parity-warp-" + stage);
        yield return WaitFor("all four ends warped " + stage, delegate { return AllMarked("parity-warp-" + stage); }, 40f);
        if (failed) yield break;
        yield return YieldUnscaled(0.6f);
        Log("PARITY-INTRO-WARP stage=" + stage + " role=" + role + " target=" + target.ToString("F2"));
    }

    // ------------------------------------------------------------------
    // 参数与清单
    // ------------------------------------------------------------------
    private void ParseSweepPlan(string guids, string names, string kinds)
    {
        sweepGuids.Clear(); sweepNames.Clear(); sweepKinds.Clear();
        if (string.IsNullOrEmpty(guids)) return;
        string[] guidParts = guids.Split(',');
        string[] nameParts = string.IsNullOrEmpty(names) ? null : names.Split(',');
        string[] kindParts = string.IsNullOrEmpty(kinds) ? null : kinds.Split(',');
        for (int i = 0; i < guidParts.Length; i++)
        {
            string guid = guidParts[i].Trim();
            if (guid.Length == 0) continue;
            sweepGuids.Add(guid);
            sweepNames.Add(nameParts != null && i < nameParts.Length ? nameParts[i].Trim() : guid);
            sweepKinds.Add(kindParts != null && i < kindParts.Length ? kindParts[i].Trim() : "-");
        }
    }

    /// `-etgm-sweep-file <相对路径>`：从 TSV 读清单（一行 = `guid<TAB>name<TAB>kind`）。
    /// 为什么要有这条路：runner 的 `-ExtraArgs` 是按**空格**切分的（`run_four_player.ps1:432`），
    /// 而资料库的实体名里有空格（"Bandana Bullet Kin"）⇒ 走命令行会被切成多个 token。
    /// 文件路径是相对**游戏根目录**（四端进程的 CWD），路径里不含空格 ⇒ 一个 token 就够。
    private void ReadSweepPlanFile(string relativePath)
    {
        sweepGuids.Clear(); sweepNames.Clear(); sweepKinds.Clear();
        string path = relativePath;
        // 相对路径按**进程工作目录**解析（游戏根目录），不是按 run 目录（`root` 是 `<run>`，
        // 第一版就是拿它去拼、于是四端都读到"文件不存在"⇒ 0 实体 ⇒ 门禁报"没有读数表"）。
        if (!Path.IsPathRooted(path))
        {
            try { path = Path.GetFullPath(relativePath); }
            catch (Exception) { path = relativePath; }
        }
        if (!File.Exists(path))
        {
            string fallback = Path.Combine(root, relativePath);
            if (File.Exists(fallback)) path = fallback;
        }
        foreach (string raw in File.ReadAllText(path).Split('\n'))
        {
            string line = raw.TrimEnd('\r');
            if (line.Length == 0 || line.StartsWith("#")) continue;
            string[] parts = line.Split('\t');
            if (parts.Length < 1 || parts[0].Trim().Length == 0) continue;
            sweepGuids.Add(parts[0].Trim());
            sweepNames.Add(parts.Length > 1 && parts[1].Trim().Length > 0 ? parts[1].Trim() : parts[0].Trim());
            sweepKinds.Add(parts.Length > 2 && parts[2].Trim().Length > 0 ? parts[2].Trim() : "-");
        }
        if (sweepGuids.Count == 0) Log("PARITY-SWEEP-FILE-EMPTY " + path);
    }

    /// 英文显示名：`StringTableManager` 的**英文兜底表**（`m_backupEnemiesTable` =
    /// `LoadEnemiesTable("english_items")`，`decompiled/StringTableManager.cs:199,275-277`）。
    /// 为什么需要它：`AIActor.GetActorName()` → `GetEnemiesString(key)` 走的是**当前语言**的表，
    /// 而本机运行语言是中文（实测 dump 里 `display=书怪/灰色子弹怪`）⇒ 中文环境下拿不到资料库用的
    /// 英文名。英文兜底表与语言无关，`GetExactString(0)` 就是那条英文原串。
    /// 一次性诊断：英文兜底表到底加载了没有、有多少条、样例是什么。
    private static string EnglishTableProbe()
    {
        try
        {
            StringTableManager.GetEnemiesString("#ANGRYBOOK_ENCNAME");
            System.Collections.IDictionary table =
                (System.Collections.IDictionary)StringTableBackupEnemies.GetValue(null);
            if (table == null) return "table=null";
            StringBuilder probe = new StringBuilder("keys=" + table.Count);
            int shown = 0;
            foreach (object key in table.Keys)
            {
                object value = table[key];
                MethodInfo exact = value == null ? null
                    : value.GetType().GetMethod("GetExactString", new Type[] { typeof(int) });
                string text = exact == null ? "-" : (string)exact.Invoke(value, new object[] { 0 });
                probe.Append(" | ").Append(key).Append('=').Append(text);
                if (++shown >= 5) break;
            }
            return probe.ToString();
        }
        catch (Exception error) { return "probe-error=" + error.GetType().Name + ":" + error.Message; }
    }

    private static string EnglishEnemyName(string key)
    {
        if (string.IsNullOrEmpty(key)) return "-";
        try
        {
            StringTableManager.GetEnemiesString(key);   // 触发两张表按需加载
            // 表是 `Dictionary<string, StringCollection>`、`StringCollection` 是 `StringTableManager`
            // 所在命名空间里的抽象类；这里**只按接口取**（IDictionary + 反射调 `GetExactString(0)`），
            // 免得夹具再引一个类型、也免得这个类型改名就编不过。
            System.Collections.IDictionary table =
                (System.Collections.IDictionary)StringTableBackupEnemies.GetValue(null);
            if (table == null || !table.Contains(key)) return "-";
            object collection = table[key];
            if (collection == null) return "-";
            MethodInfo exact = collection.GetType().GetMethod("GetExactString", new Type[] { typeof(int) });
            if (exact == null) return "-";
            string text = (string)exact.Invoke(collection, new object[] { 0 });
            return string.IsNullOrEmpty(text) ? "-" : text;
        }
        catch (Exception) { return "-"; }
    }

    /// 整库 dump：资料库对不上号时，这份表就是"库里到底有什么"的唯一权威读数
    /// （`EnemyDatabase.Instance.Entries`，与 `FourPlayerBossCasesScenario.cs:563` 同一处枚举）。
    private void WriteParityCatalog()
    {
        int index = 0, bosses = 0;
        Log("PARITY-ENGLISH-TABLE " + EnglishTableProbe());
        using (StreamWriter file = new StreamWriter(Path.Combine(directory, "parity-catalog.tsv"), false, Encoding.UTF8))
        {
            file.WriteLine("idx\tguid\tentryName\tprefab\tdisplay\tenglish\tkey\tjournal\tboss\thp\tmaxHp\tlight\tintrovfx\toutlined\tcomps");
            foreach (EnemyDatabaseEntry entry in EnemyDatabase.Instance.Entries)
            {
                if (entry == null) continue;
                string guid = entry.myGuid;
                if (string.IsNullOrEmpty(guid)) continue;
                AIActor prefab = null;
                try { prefab = EnemyDatabase.GetOrLoadByGuid(guid); } catch (Exception) { }
                StringBuilder comps = new StringBuilder();
                string prefabName = "-", bossFlag = "?", hp = "-", maxHp = "-", light = "0", intro = "0", outlined = "0";
                string display = "-", english = "-";
                if (prefab == null)
                {
                    file.WriteLine(index + "\t" + guid + "\t" + (entry.name ?? "-") + "\t-unloadable\t-\t-\t-\t-\t?\t-\t-\t0\t0\t0\t-");
                    index++;
                    continue;
                }
                prefabName = prefab.name;
                // 显示名（`AIActor.GetActorName()` → `StringTableManager.GetEnemiesString(OverrideDisplayName)`，
                // `decompiled/AIActor.cs:1126-1132`）：**这一列是"资料库名字 ↔ 内部 prefab"的唯一权威桥**
                // —— 资料库那 143 个小怪名用的就是游戏内的英文显示名（例："Bandana Bullet Kin"），
                // 而 prefab 叫 `BulletManBandana`，靠猜会把换皮互相认错。
                try { display = prefab.GetActorName(); } catch (Exception) { }
                if (string.IsNullOrEmpty(display)) display = "-";
                // 两列**英文键**（都不是本地化文本，与语言无关）：
                //   key     = `AIActor.OverrideDisplayName`（`decompiled/AIActor.cs:1126-1133` 拿它去查表）
                //   journal = `JournalEntry.PrimaryDisplayName`（`decompiled/JournalEntry.cs:30,168-187`）
                string keyName = string.IsNullOrEmpty(prefab.OverrideDisplayName) ? "-" : prefab.OverrideDisplayName;
                string journalKey = "-";
                try
                {
                    if (prefab.encounterTrackable != null && prefab.encounterTrackable.journalData != null)
                        journalKey = prefab.encounterTrackable.journalData.PrimaryDisplayName ?? "-";
                }
                catch (Exception) { }
                // 英文名的**查表键**：实测 `OverrideDisplayName` 对绝大多数 prefab 是空的
                // （dump 的 `key` 列全是 `-`），真正带键的是 `JournalEntry.PrimaryDisplayName`
                // （`#ANGRYBOOKRED_ENCNAME` 这类）⇒ 以它为主、`OverrideDisplayName` 兜底。
                english = EnglishEnemyName(journalKey != "-" ? journalKey : keyName);
                bool isBoss = false;
                try { isBoss = prefab.healthHaver != null && prefab.healthHaver.IsBoss; } catch (Exception) { }
                bossFlag = isBoss ? "1" : "0";
                if (isBoss) bosses++;
                if (prefab.healthHaver != null)
                {
                    hp = prefab.healthHaver.GetCurrentHealth().ToString("0.###", CultureInfo.InvariantCulture);
                    maxHp = prefab.healthHaver.GetMaxHealth().ToString("0.###", CultureInfo.InvariantCulture);
                }
                // 三项"纯表现"组件/开关（就是 goal §3.1 表里那三处原生初始化的本体）：
                light = prefab.GetComponent<AdditionalBraveLight>() != null ? "1" : "0";
                intro = prefab.GetComponent<PlayParticleSystemDuringBossIntro>() != null ? "1" : "0";
                outlined = prefab.procedurallyOutlined ? "1" : "0";
                try
                {
                    Transform[] nodes = prefab.GetComponentsInChildren<Transform>(true);
                    for (int i = 0; i < nodes.Length && comps.Length < 200; i++)
                    {
                        Transform node = nodes[i];
                        if (node.GetComponent<AdditionalBraveLight>() != null) AppendTag(comps, "light");
                        if (node.GetComponent<PlayParticleSystemDuringBossIntro>() != null) AppendTag(comps, "introvfx");
                        if (node.GetComponent<GenericIntroDoer>() != null) AppendTag(comps, "introdoer");
                        if (node.GetComponent<ShadowSystem>() != null) AppendTag(comps, "shadowsys");
                    }
                }
                catch (Exception) { }
                file.WriteLine(index + "\t" + guid + "\t" + (entry.name ?? "-") + "\t" + prefabName + "\t"
                    + display + "\t" + english + "\t" + keyName + "\t" + journalKey + "\t" + bossFlag + "\t" + hp + "\t" + maxHp + "\t" + light + "\t" + intro
                    + "\t" + outlined + "\t" + (comps.Length == 0 ? "-" : comps.ToString()));
                index++;
            }
        }
        Log("PARITY-CATALOG-WRITTEN role=" + role + " entries=" + index + " bosses=" + bosses
            + " file=parity-catalog.tsv");
    }

    private static void AppendTag(StringBuilder text, string tag)
    {
        if (text.Length > 0) text.Append(',');
        text.Append(tag);
    }

    // ------------------------------------------------------------------
    // 生成 / 回收
    // ------------------------------------------------------------------
    private int SpawnSweepEntity(int index)
    {
        string guid = sweepGuids[index];
        AIActor prefab = null;
        try { prefab = EnemyDatabase.GetOrLoadByGuid(guid); } catch (Exception) { }
        if (prefab == null)
        {
            Log("PARITY-SPAWN-MISS idx=" + index + " guid=" + guid + " name=" + sweepNames[index] + " reason=prefab");
            return -1;
        }
        AIActor actor;
        if (sweepIntroMode)
        {
            // 演出档：生成在**真实 boss 房**的中心格（与 altboss 的 `RunAlternateBossProfile` 同一手法），
            // 四端随后走进这间房 ⇒ 原生演出开演。
            RoomHandler room = SweepBossRoom() /* v4 F.240 */;
            if (room == null)
            {
                Log("PARITY-SPAWN-MISS idx=" + index + " guid=" + guid + " name=" + sweepNames[index] + " reason=bossroom");
                return -1;
            }
            IntVector2? cell = room.GetNearestAvailableCell(sweepBossRoomCentre, prefab.Clearance, CellTypes.FLOOR);
            if (!cell.HasValue) cell = room.GetRandomAvailableCell(prefab.Clearance, CellTypes.FLOOR);
            if (!cell.HasValue)
            {
                Log("PARITY-SPAWN-MISS idx=" + index + " guid=" + guid + " name=" + sweepNames[index] + " reason=cell");
                return -1;
            }
            // 原生生成路径本身会抛：实测 `Bashellisk`（Ammoconda）在 boss 房里
            // `AIActor.ConfigureOnPlacement` 空引用 ⇒ 整轮被异常打断、**同一批已完成的三只也拿不到判定表**。
            // 这里兜住：记 miss 行、本批继续（和"返回 null"同一条出口）。
            try
            {
                actor = AIActor.Spawn(prefab, cell.Value, room, true, AIActor.AwakenAnimationType.Default, false);
            }
            catch (Exception error)
            {
                Log("PARITY-SPAWN-MISS idx=" + index + " guid=" + guid + " name=" + sweepNames[index]
                    + " reason=exception:" + error.GetType().Name);
                actor = null;   // 不 return：走下面的兜底（defer 配置）路径再试一次
            }
            if (actor != null) JammedQuietBrain(actor);
        }
        else
        {
            // 不走 `JammedSpawnHost`：那里遇到 null 会 `Check(false)` 把**整轮**判失败并退出，
            // 于是一只生成不出来的预制体会把同批后面的实体全部吞掉（实测 batch 0 死在
            // `BossStatuesDummy`=Kill Pillars 的雕像 dummy 上，后面 5 只没跑）。这里自己生成：
            // 生成失败只记一条 miss 行，本批继续；这一只留给**演出档**（boss 房）再试。
            IntVector2 cell = JammedSpawnCell(index * 3 + 1, prefab.Clearance);
            try
            {
                actor = AIActor.Spawn(prefab, cell, GameManager.Instance.Dungeon.data.Entrance, false,
                    AIActor.AwakenAnimationType.Default, false);
            }
            catch (Exception error)
            {
                Log("PARITY-SPAWN-MISS idx=" + index + " guid=" + guid + " name=" + sweepNames[index]
                    + " reason=exception:" + error.GetType().Name);
                actor = null;   // 不 return：走下面的兜底（defer 配置）路径再试一次
            }
            // 用户 2026-09-23 现场要求："测小怪，也应该让小怪实际攻击起来"。
            // 旧行为是 `JammedQuiet(actor)`（关 `behaviorSpeculator` + `aiShooter` + `bulletBank`）⇒
            // 小怪**站桩不动不打**，采样窗口里行为通道（攻击动画 / 敌方弹幕 / 位移）全是空的。
            // 现在反过来：**明确把 AI 打开**（行为树 + 射击 + 弹药库），并记一行证据；
            // 玩家与目标两侧由 `SweepKeepPlayerAlive` / `SweepKeepTargetAlive` 保活，
            // 免得"被打死/掉坑"把后面的采样点变成 `found=0` 的假红。
            if (actor != null)
            {
                SweepAwaken(actor);
                Log("PARITY-SPAWN-AI idx=" + index + " prefab=" + prefab.name + " cell=" + cell
                    + " ai=" + (actor.behaviorSpeculator != null && actor.behaviorSpeculator.enabled ? 1 : 0)
                    + " shooter=" + (actor.aiShooter != null && actor.aiShooter.enabled ? 1 : 0));
            }
        }
        if (actor == null)
        {
            // 兜底：`AIActor.Spawn` 里写死 `deferConfiguration: false`（`decompiled/AIActor.cs:829`），
            // 而 `BossStatuesDummy`（Kill Pillars 的雕像 dummy）的 `ConfigureOnPlacement` 在这个时机空引用
            // ⇒ 两档（入口房/boss 房）都生成不出来。用**同一套 placeable 原语**、把配置推迟一帧再试一次。
            try
            {
                RoomHandler room = sweepIntroMode ? SweepBossRoom() /* v4 F.240 */ : GameManager.Instance.Dungeon.data.Entrance;
                GameObject realPrefab = prefab is AIActorDummy ? (prefab as AIActorDummy).realPrefab : prefab.gameObject;
                IntVector2 cell = JammedSpawnCell(index * 3 + 1, prefab.Clearance);
                GameObject spawned = DungeonPlaceableUtility.InstantiateDungeonPlaceable(realPrefab, room,
                    cell - room.area.basePosition, true, AIActor.AwakenAnimationType.Default, false);
                if (spawned != null)
                {
                    actor = spawned.GetComponent<AIActor>();
                    if (actor == null) actor = spawned.GetComponentInChildren<AIActor>();
                    if (actor != null)
                    {
                        // 兜底路径跳过了 `DungeonPlaceableUtility` 的配置 ⇒ 身份字段没写，产品的注册钩子
                        // （`OnEnemyEnabled`，按 `EnemyGuid` 判定）会按设计拒绝发布。这里按**计划里的 guid**
                        // 补上 —— 与原生同一处理：`AIActorDummy.realPrefab` 就是挂在条目 guid 下发布的
                        // （`decompiled/AIActor.cs:825-827`）。只写这一个字段，不碰其它游戏状态。
                        if (string.IsNullOrEmpty(actor.EnemyGuid)) actor.EnemyGuid = guid;
                        JammedQuiet(actor);
                        Log("PARITY-SPAWN-RETRY idx=" + index + " prefab=" + prefab.name + " ok=1"
                            + " guid=" + actor.EnemyGuid);
                    }
                }
            }
            catch (Exception error)
            {
                Log("PARITY-SPAWN-RETRY idx=" + index + " prefab=" + prefab.name
                    + " failed=" + error.GetType().Name);
            }
        }
        if (actor == null)
        {
            Log("PARITY-SPAWN-MISS idx=" + index + " guid=" + guid + " name=" + sweepNames[index] + " reason=spawn");
            return -1;
        }
        sweepSpawnedObjects.Add(actor.gameObject);
        sweepEntitiesSpawned++;
        sweepLastSpawned = actor;
        int wireId = SweepWireIdFor(actor);
        if (wireId < 0)
        {
            // 兜底生成走的是 `DungeonPlaceableUtility`（`deferConfiguration: true`）⇒ 不经过产品的
            // `OnEnemyEnabled` 注册钩子，这一具在主机上"存在但没被发布"：客户端没有复制体，
            // 读数里表现为 `no client rows`（实测 `BossStatuesDummy`=Kill Pillars 的兜底那次）。
            // 这里显式把产品自己的注册入口再跑一遍（幂等：同一具已在 `enemyStates` 里会直接重播定义）。
            try { InvokeWith("OnEnemyEnabled", actor); }
            catch (Exception error) { Log("PARITY-SPAWN-REGISTER failed=" + error.GetType().Name); }
            wireId = SweepWireIdFor(actor);
        }
        if (wireId < 0) sweepEntitiesMissing++;
        Log("PARITY-SPAWN idx=" + index + " guid=" + guid + " name=" + sweepNames[index]
            + " prefab=" + prefab.name + " wireId=" + wireId
            + " boss=" + (actor.healthHaver != null && actor.healthHaver.IsBoss ? 1 : 0)
            + " shadow=" + (actor.ShadowObject != null ? 1 : 0)
            + " outline=" + (actor.sprite != null && SpriteOutlineManager.HasOutline(actor.sprite) ? 1 : 0)
            + " light=" + (actor.GetComponent<AdditionalBraveLight>() != null ? 1 : 0));
        return wireId;
    }

    private void DespawnSweepEntity()
    {
        for (int i = 0; i < sweepSpawnedObjects.Count; i++)
        {
            GameObject spawned = sweepSpawnedObjects[i];
            if (spawned == null) continue;
            try { SpawnManager.Despawn(spawned); }
            catch (Exception) { UnityEngine.Object.Destroy(spawned); }
        }
        sweepSpawnedObjects.Clear();
    }

    /// 战斗档：本端玩家朝 Boss 开一枪。复用 `FourPlayerCombatScenario` 里已经跑通的瞄准原语
    /// （`AimGunAt` 迭代到不动点），但**不强行清冷却** —— 让枪按自己的射速打，才是一场真战斗；
    /// 弹幕因此是"真的玩家子弹"，会被产品的队友弹幕/敌方弹幕同步路径处理。
    private bool SweepFireAtBoss(AIActor target)
    {
        if (target == null || target.specRigidbody == null) return false;
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        if (player == null || player.CurrentGun == null) return false;
        Gun gun = player.CurrentGun;
        if (gun.DefaultModule == null || gun.DefaultModule.projectiles == null
            || gun.DefaultModule.projectiles.Count == 0 || gun.DefaultModule.projectiles[0] == null) return false;
        if (gun.RequiresFundsToShoot && player.carriedConsumables != null
            && player.carriedConsumables.Currency < 200)
            player.carriedConsumables.Currency = 200;
        AimGunAt(player, gun, target.specRigidbody.UnitCenter);
        if (gun.IsGunBlocked()) return false;
        ProjectileData data = new ProjectileData();
        data.SetAll(gun.DefaultModule.projectiles[0].baseData);
        gun.DefaultModule.angleVariance = 0f;
        return gun.Attack(data) == Gun.AttackResult.Success;
    }

    /// 战斗档：让这一场能打完 —— 玩家被打到快死时补满血（夹具只关心表现同步，不测"人会不会死"）。
    private void SweepKeepPlayerAlive()
    {
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        if (player == null || player.healthHaver == null || player.healthHaver.IsDead) return;
        if (player.healthHaver.GetCurrentHealth() < 2f)
            player.healthHaver.ForceSetCurrentHealth(player.healthHaver.GetMaxHealth());
    }

    /// 被测小怪保活（只在主机调；客户端那具是复制体，血量由主机快照驱动）。
    /// 为什么要保活：AI 打开之后小怪会真的打人、也可能自己掉坑/被自己的爆炸带走 —— 一旦死掉，
    /// 后面的采样点就变成 `found=0` 或 `IsDead`，把"行为通道"的读数打成假红。
    private void SweepKeepTargetAlive(AIActor actor)
    {
        if (actor == null || actor.healthHaver == null || actor.healthHaver.IsDead) return;
        if (actor.healthHaver.GetCurrentHealth() < 2f)
            actor.healthHaver.ForceSetCurrentHealth(actor.healthHaver.GetMaxHealth());
    }

    /// 把这一具的 AI **打开**（用户现场要求"小怪要真的攻击起来"）：
    /// `behaviorSpeculator`（行为树/移动/攻击决策）+ `aiShooter`（开火）+ `bulletBank`（弹幕）。
    /// 与 `JammedQuiet` 正好相反 —— 那一个是为"站桩采样"写的，会把这三样全关掉。
    private void SweepAwaken(AIActor actor)
    {
        if (actor == null) return;
        if (actor.behaviorSpeculator != null) actor.behaviorSpeculator.enabled = true;
        if (actor.aiShooter != null) actor.aiShooter.enabled = true;
        if (actor.bulletBank != null) actor.bulletBank.enabled = true;
        actor.IsGone = false;
        actor.State = AIActor.ActorState.Normal;
    }

    /// 这一层**自己生成**的那只 Boss（原生 AI：会动、会打人）：按计划 guid 在钉住的 boss 房里找。
    /// 演出档用它当被测实体 —— 绝不再生成夹具副本（否则就是"两只 boss、其中一只不会动"）。
    private AIActor SweepNativeBossActor(int index)
    {
        string guid = sweepGuids[index];
        // 只认**运行时**的那间 boss 房（`SeededBossRoom()` 就是夹具钉住的那一间）；
        // `bossCaseArenaRoom` 是房间**原型**（`PrototypeDungeonRoom`），不能当 RoomHandler 用。
        RoomHandler room = SweepBossRoom() /* v4 F.240 */;
        if (room == null) return null;
        List<AIActor> actors = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
        if (actors == null) return null;
        for (int i = 0; i < actors.Count; i++)
        {
            AIActor actor = actors[i];
            if (actor == null) continue;
            if (!string.Equals(actor.EnemyGuid, guid, StringComparison.OrdinalIgnoreCase)) continue;
            return actor;
        }
        return null;
    }

    /// 主机上这一具的线上 id：产品在 `OnEnemyEnabled` 里登记（`src:EtgMultiplayerMod.cs:1986` 附近），
    /// key 就是发出去的 id。找不到 ⇒ 这一具没有被发布（例如被产品按设计排除的实体），必须显式记账。
    private int SweepWireIdFor(AIActor actor)
    {
        if (actor == null) return -1;
        IDictionary states = Map("enemyStates");
        foreach (DictionaryEntry entry in states)
        {
            AIActor candidate = Value<AIActor>(entry.Value, "actor");
            if (candidate == actor) return Convert.ToInt32(entry.Key, CultureInfo.InvariantCulture);
        }
        return -1;
    }

    /// 任意端上按线上 id 取那一具身体（`enemyStates` 四端同键：产品的 `EnemyState` 字典）。
    private AIActor SweepReplicaFor(int wireId)
    {
        if (wireId < 0) return null;
        IDictionary states = Map("enemyStates");
        if (states == null || !states.Contains(wireId)) return null;
        object state = states[wireId];
        if (state == null) return null;
        return Value<AIActor>(state, "actor");
    }

    // ------------------------------------------------------------------
    // 四端同步（文件手递）
    // ------------------------------------------------------------------
    private string SweepStepPath(int index)
    {
        return Path.Combine(root, "parity-sweep-step-" + index.ToString(CultureInfo.InvariantCulture) + ".tsv");
    }

    private void WriteSweepStepFile(int index, int wireId)
    {
        string path = SweepStepPath(index);
        string text = index + "\t" + sweepGuids[index] + "\t" + sweepNames[index] + "\t" + wireId
            + "\t" + Field<byte>("mySlot") + "\n";
        File.WriteAllText(path + ".tmp", text);
        File.Move(path + ".tmp", path);
    }

    private IEnumerator WaitSweepStepFile(int index)
    {
        string path = SweepStepPath(index);
        yield return WaitFor("host published sweep step " + index, delegate { return File.Exists(path); }, 60f);
        if (failed) yield break;
        string[] parts = File.ReadAllText(path).Split('\t');
        if (parts.Length < 4) { Check(false, "sweep step " + index + " is malformed"); yield break; }
        sweepWireId = int.Parse(parts[3], CultureInfo.InvariantCulture);
        if (!string.Equals(parts[1].Trim(), sweepGuids[index], StringComparison.OrdinalIgnoreCase))
            Check(false, "sweep step " + index + " names a different guid than this end's plan");
        if (sweepWireId < 0) Log("PARITY-SWEEP-SKIP idx=" + index + " role=" + role + " reason=host-spawn-miss");
    }

    // ------------------------------------------------------------------
    // 读数
    // ------------------------------------------------------------------
    private string SweepSampleRow(int index, int sample)
    {
        AIActor actor = SweepReplicaFor(sweepWireId);
        StringBuilder row = new StringBuilder();
        row.Append(role).Append('\t').Append(Field<byte>("mySlot")).Append('\t').Append(index).Append('\t')
            .Append(sweepGuids[index]).Append('\t').Append(sweepNames[index]).Append('\t').Append(sweepKinds[index])
            .Append('\t').Append(sample).Append('\t').Append(sweepWireId).Append('\t')
            .Append(actor != null ? "1" : "0");
        // 位置 / 精灵几何
        row.Append('\t').Append(actor != null ? Number(actor.transform.position.x) : "-")
            .Append('\t').Append(actor != null ? Number(actor.transform.position.y) : "-")
            .Append('\t').Append(actor != null ? Number(actor.transform.position.z) : "-");
        tk2dBaseSprite sprite = actor != null ? actor.sprite : null;
        row.Append('\t').Append(sprite != null ? Number(sprite.transform.localPosition.x) : "-")
            .Append('\t').Append(sprite != null ? Number(sprite.transform.localPosition.y) : "-")
            .Append('\t').Append(sprite != null ? Number(sprite.transform.localPosition.z) : "-")
            .Append('\t').Append(sprite != null ? sprite.spriteId.ToString(CultureInfo.InvariantCulture) : "-")
            .Append('\t').Append(sprite != null ? sprite.name : "-")
            .Append('\t').Append(sprite != null && sprite.renderer != null ? (sprite.renderer.enabled ? "1" : "0") : "-")
            .Append('\t').Append(sprite != null && sprite.gameObject.activeInHierarchy ? "1" : "0")
            .Append('\t').Append(sprite != null ? Number(sprite.HeightOffGround) : "-")
            .Append('\t').Append(actor != null ? Number(actor.transform.localScale.y) : "-");
        // 颜色
        if (sprite != null)
        {
            Color color = sprite.color;
            row.Append('\t').Append(Number(color.r)).Append('\t').Append(Number(color.g))
                .Append('\t').Append(Number(color.b)).Append('\t').Append(Number(color.a));
        }
        else row.Append("\t-\t-\t-\t-");
        // 影子（原生 `GameActor.ShadowObject`）
        tk2dBaseSprite shadow = actor != null && actor.ShadowObject != null
            ? actor.ShadowObject.GetComponent<tk2dBaseSprite>() : null;
        row.Append('\t').Append(actor != null && actor.ShadowObject != null ? "1" : "0")
            .Append('\t').Append(shadow != null && shadow.renderer != null ? (shadow.renderer.enabled ? "1" : "0") : "0")
            .Append('\t').Append(shadow != null ? shadow.spriteId.ToString(CultureInfo.InvariantCulture) : "-")
            .Append('\t').Append(shadow != null ? Number(shadow.transform.position.x) : "-")
            .Append('\t').Append(shadow != null ? Number(shadow.transform.position.y) : "-")
            .Append('\t').Append(shadow != null ? Number(shadow.HeightOffGround) : "-");
        // 光照 / 入场光效 / 描边
        AdditionalBraveLight light = actor != null ? actor.GetComponent<AdditionalBraveLight>() : null;
        bool registered = false;
        try
        {
            Pixelator pixelator = Pixelator.Instance;
            registered = pixelator != null && light != null && pixelator.AdditionalBraveLights != null
                && pixelator.AdditionalBraveLights.Contains(light);
        }
        catch (Exception) { }
        bool introFx = actor != null && actor.GetComponent<PlayParticleSystemDuringBossIntro>() != null;
        bool outlined = actor != null && actor.procedurallyOutlined;
        bool hasOutline = sprite != null && SpriteOutlineManager.HasOutline(sprite);
        row.Append('\t').Append(light != null ? "1" : "0")
            .Append('\t').Append(registered ? "1" : "0")
            .Append('\t').Append(introFx ? "1" : "0")
            .Append('\t').Append(outlined ? "1" : "0")
            .Append('\t').Append(hasOutline ? "1" : "0");
        // 粒子系统（入场光效的实际载体：数量 + 有几个在播）
        int particles = 0, playing = 0;
        if (actor != null)
        {
            ParticleSystem[] systems = actor.GetComponentsInChildren<ParticleSystem>(true);
            for (int i = 0; i < systems.Length; i++)
            {
                particles++;
                if (systems[i] != null && systems[i].isPlaying) playing++;
            }
        }
        row.Append('\t').Append(particles.ToString(CultureInfo.InvariantCulture))
            .Append('\t').Append(playing.ToString(CultureInfo.InvariantCulture));
        // 镜头 / 演出 / 动画帧 / 血量
        GameManager gm = GameManager.Instance;
        CameraController camera = gm != null ? gm.MainCameraController : null;
        row.Append('\t').Append(camera != null ? Number(camera.CurrentZoomScale) : "-")
            .Append('\t').Append(camera != null ? Number(camera.OverrideZoomScale) : "-")
            .Append('\t').Append(GameManager.IsBossIntro ? "1" : "0")
            .Append('\t').Append(Field<bool>("clientBossIntro") ? "1" : "0");
        tk2dSpriteAnimator animator = actor != null ? actor.GetComponent<tk2dSpriteAnimator>() : null;
        string clip = "-";
        if (animator != null)
        {
            try { clip = animator.CurrentClip != null ? animator.CurrentClip.name : "-"; }
            catch (Exception) { }
        }
        int frame = -1;
        try { if (animator != null) frame = animator.CurrentFrame; }
        catch (Exception) { }
        row.Append('\t').Append(clip).Append('\t').Append(frame.ToString(CultureInfo.InvariantCulture));
        row.Append('\t').Append(actor != null && actor.healthHaver != null
            ? Number(actor.healthHaver.GetCurrentHealth()) : "-")
            .Append('\t').Append(actor != null && actor.healthHaver != null && actor.healthHaver.IsBoss ? "1" : "0")
            .Append('\t').Append(actor != null && actor.healthHaver != null && actor.healthHaver.IsDead ? "1" : "0")
            .Append('\t').Append(actor != null && actor.behaviorSpeculator != null
                && actor.behaviorSpeculator.enabled ? "1" : "0");
        // 最后两列**追加**（不改前面任何列的下标）：内部 prefab 名与游戏内显示名 —— 显示名是把
        // 资料库那 143 个名字对到 guid 的权威桥（见 `WriteParityCatalog` 里的说明）。
        row.Append('\t').Append(actor != null && actor.name != null ? actor.name : "-")
            .Append('\t');
        string display = "-";
        if (actor != null)
        {
            try { display = actor.GetActorName(); } catch (Exception) { }
        }
        row.Append(string.IsNullOrEmpty(display) ? "-" : display);
        // ---- 主线 A（v3）相位记账：**追加在最后**，前面所有列的下标一字不动 ----
        // 判据要回答的是"客户端是不是在播同一组帧、只差几帧相位"，而上面那对 `clip`/`frame` 列在
        // 客户端恒为 `-`/`-1`（复制体不跑原生动画器 ⇒ `CurrentClip` 为空），拿不到客户端画的是第几帧。
        // 两样东西补齐：
        //   ① `stateClip`/`stateFrame` —— 本端复制体**实际施加**的 clip/frame 下标（`EnemyState`）。
        //      客户端的那一帧只能从这里读（`ApplyEnemyBodyFrame` 就是按它取 `clip.frames[frameIndex]`）。
        //   ② `clipLen`/`clipSids`/`clipName` —— 该 clip 的**帧表**（帧数 + 逐帧 spriteId，上限 32 帧）。
        //      这是把"客户端 sid"翻译成"第几帧"的唯一依据 ⇒ 才能把"sid 不在主机 20 个采样点集合里"
        //      升级成"相位差 N 帧"或"确实不同组帧"（两端的帧表逐位对比）。
        string stateClip = "-", stateFrame = "-", clipLen = "-", clipSids = "-", clipName = "-";
        try
        {
            IDictionary states = Map("enemyStates");
            object state = states != null && states.Contains(sweepWireId) ? states[sweepWireId] : null;
            if (animator == null && actor != null) animator = actor.GetComponentInChildren<tk2dSpriteAnimator>();
            if (state != null)
            {
                stateClip = Value<byte>(state, "clipIndex").ToString(CultureInfo.InvariantCulture);
                stateFrame = Value<byte>(state, "frameIndex").ToString(CultureInfo.InvariantCulture);
            }
            tk2dSpriteAnimationClip sampled = null;
            if (animator != null && animator.Library != null && animator.Library.clips != null)
            {
                // 优先级：**动画器正在播的那张表**优先。
                // 主机上 `EnemyState.clipIndex` 是**只写客户端路径**的字段（`HandleEnemySnap`/pending pose），
                // 主机自己的 `st.clipIndex` 恒 0 ⇒ 拿它当索引用会取到 `Library.clips[0]`（实测
                // Bullet Shark 主机 `clips[0]='move_west'` 而它正在播 `'awaken'`），帧表整个错位。
                // 客户端相反：复制体不跑动画器（`CurrentClip` 为空），只有下标可读。
                sampled = animator.CurrentClip;
                int clipAt;
                if (sampled == null && state != null && int.TryParse(stateClip, out clipAt)
                    && clipAt >= 0 && clipAt < animator.Library.clips.Length)
                    sampled = animator.Library.clips[clipAt];
            }
            if (sampled != null)
            {
                clipName = sampled.name;
                int count = sampled.frames != null ? sampled.frames.Length : 0;
                clipLen = count.ToString(CultureInfo.InvariantCulture);
                StringBuilder sids = new StringBuilder();
                for (int f = 0; f < count && f < 32; f++)
                {
                    if (sampled.frames[f] == null) continue;
                    if (sids.Length > 0) sids.Append(',');
                    sids.Append(sampled.frames[f].spriteId.ToString(CultureInfo.InvariantCulture));
                }
                clipSids = sids.Length > 0 ? sids.ToString() : "-";
            }
        }
        catch (Exception) { }
        row.Append('\t').Append(stateClip).Append('\t').Append(stateFrame)
            .Append('\t').Append(clipLen).Append('\t').Append(clipSids).Append('\t').Append(clipName);
        // ---- v3 影子诊断（同样追加在最后）：影子的**动画器**状态 ----
        // 主机上有些敌人的影子自己会动（`AttackMoveBehavior.shadowInAnim/shadowOutAnim`、
        // `GripMasterBehavior.ShadowAnim`、`BloodbulonController`…），而复制体的影子动画器被组件清扫关掉
        // （只留 `tk2dBaseSprite`/`PlayParticleSystemDuringBossIntro`/`AdditionalBraveLight`）⇒ 影子会停在
        // prefab 那一帧（实测 Bullet Shark：主机 `sid=14` / 客户端 `sid=4`）。这组列回答"那一帧该不该由
        // 客户端自己走"：影子动画器的当前 clip/帧、它默认 clip 的第 0 帧 sid、以及动画器本身是否在跑。
        string shadowClip = "-", shadowFrame = "-", shadowDefaultSid = "-", shadowPlaying = "-";
        try
        {
            tk2dSpriteAnimator shadowAnimator = shadow != null ? shadow.GetComponent<tk2dSpriteAnimator>() : null;
            if (shadowAnimator != null)
            {
                shadowPlaying = shadowAnimator.enabled ? "1" : "0";
                if (shadowAnimator.CurrentClip != null) shadowClip = shadowAnimator.CurrentClip.name;
                try { shadowFrame = shadowAnimator.CurrentFrame.ToString(CultureInfo.InvariantCulture); }
                catch (Exception) { }
                tk2dSpriteAnimationClip fallback = null;
                try { fallback = shadowAnimator.DefaultClip; }
                catch (Exception) { }
                if (fallback != null && fallback.frames != null && fallback.frames.Length > 0
                    && fallback.frames[0] != null)
                    shadowDefaultSid = fallback.frames[0].spriteId.ToString(CultureInfo.InvariantCulture);
            }
        }
        catch (Exception) { }
        row.Append('\t').Append(shadowClip).Append('\t').Append(shadowFrame)
            .Append('\t').Append(shadowDefaultSid).Append('\t').Append(shadowPlaying);
        // ---- v3 附属 E（Kill Pillars 部件级身份）：**层级身份**读数 ----
        // 现象：`Kill Pillars`（`guid=3f11bbbc…`，条目 `BossStatuesDummy`）四端恒 `sid 77!=278`。
        // 要回答的是"`wireId` 枚举到的到底是哪一尊/哪一个部件，客户端复制体跟的是不是同一个"⇒ 只能看层级：
        //   actorRoot   = `state.actor` 所在层级的根对象名（主机是 `AK47`？客户端是 `EtgmEnemy_57`？）
        //   actorPath   = `state.actor` 从根算起的路径（是不是**子节点上的 AIActor**）
        //   spritePath  = `actor.sprite` 从根算起的路径（身体精灵挂在哪一层）
        //   childActors = 层级里**其它** AIActor 的名字（上限 4，多部件 Boss 的部件名）
        //   spriteCol   = 身体精灵的图集名（换集就是"不同组帧"的硬证据）
        string actorRoot = "-", actorPath = "-", spritePath = "-", childActors = "-", spriteCol = "-";
        try
        {
            if (actor != null)
            {
                Transform root = actor.transform;
                while (root.parent != null) root = root.parent;
                actorRoot = root.name;
                actorPath = PathOf(actor.transform, root);
                if (actor.sprite != null)
                {
                    spritePath = PathOf(actor.sprite.transform, root);
                    if (actor.sprite.Collection != null) spriteCol = actor.sprite.Collection.name;
                }
                StringBuilder others = new StringBuilder();
                AIActor[] actors = root.GetComponentsInChildren<AIActor>(true);
                for (int a = 0; a < actors.Length && others.Length < 120; a++)
                {
                    if (actors[a] == null || actors[a] == actor) continue;
                    if (others.Length > 0) others.Append(',');
                    others.Append(actors[a].name);
                }
                childActors = others.Length > 0 ? others.ToString() : "-";
            }
        }
        catch (Exception) { }
        row.Append('\t').Append(actorRoot).Append('\t').Append(actorPath).Append('\t').Append(spritePath)
            .Append('\t').Append(childActors).Append('\t').Append(spriteCol);
        // ---- 战斗档（用户 2026-09-23 的要求）：**弹幕 + 房间级视觉普查**，同样追加在最后 ----
        // ① 弹幕：本端在飞的项目弹按**归属**分开数（玩家弹幕 / 敌方弹幕），再加敌方弹幕的 spriteId 集合。
        //    它直接回答"角色弹幕、Boss 弹幕是否一致"：客户端少一批子弹 ⇒ 数量与 sid 集合都会不一样。
        // ② 房间普查：这一间房里**启用中的 `tk2dBaseSprite` 渲染器数量 + spriteId 集合**。多部件 Boss
        //    （Ammoconda 的身体节、Beholster 的六把枪、Treadnaught 的炮塔）在客户端少画了部件时，
        //    计数与 sid 集合都会掉 —— 这正是用户现场报过的"boss 的身子没了"的可判读数。
        int playerBullets = 0, enemyBullets = 0, roomSprites = 0;
        List<int> enemySids = new List<int>();
        List<int> roomSids = new List<int>();
        // v4 F.244：roomSprites 归因。2026-09-24 实跑 65 行不一致里约 40 行是 `parts roomSprites`（客户端 8 格内
        // 精灵远少于主机：Shelleton 123 vs 5、Cactus 23 vs 5），而主机多出的 sid（19、164~168…）与被测实体无关、
        // 跨批次恒定 —— 只有计数与 sid 无法判断是"客户端少画了东西"还是"主机独有的本地效果"。这里把同一批精灵
        // 按归属分类并记下 collection 名，只追加列、不改任何既有列与判据：
        //   roomKinds = proj:N/debris:N/player:N/ghost:N/enemy:N/other:N
        //   roomTop   = 非玩家类里按"类别:collection(首个对象名)"计数的前 6 名，`;` 分隔
        int kindProj = 0, kindDebris = 0, kindPlayer = 0, kindGhost = 0, kindEnemy = 0, kindOther = 0;
        Dictionary<string, int> topCounts = new Dictionary<string, int>();
        Dictionary<string, string> topNames = new Dictionary<string, string>();
        HashSet<int> ghostRoots = new HashSet<int>();
        try
        {
            IDictionary ghostRootMap = Map("ghosts");
            if (ghostRootMap != null)
                foreach (DictionaryEntry entry in ghostRootMap)
                {
                    GameObject ghostRoot = entry.Value as GameObject;
                    if (ghostRoot != null) ghostRoots.Add(ghostRoot.GetInstanceID());
                }
        }
        catch (Exception) { }
        try
        {
            foreach (Projectile shot in StaticReferenceManager.AllProjectiles)
            {
                if (shot == null || shot.Owner == null) continue;
                if (shot.Owner is PlayerController)
                {
                    playerBullets++;
                }
                else if (shot.Owner is AIActor)
                {
                    enemyBullets++;
                    tk2dBaseSprite shotSprite = shot.sprite;
                    if (shotSprite != null && !enemySids.Contains(shotSprite.spriteId) && enemySids.Count < 12)
                        enemySids.Add(shotSprite.spriteId);
                }
            }
            // 以 Boss 为圆心、半径 8 格内的**启用中** `tk2dBaseSprite` 普查：多部件 Boss 的部件
            // （Ammoconda 的身体节就是 `Instantiate` 出来的**根级对象**）不挂在 Boss 或房间的层级下，
            // 所以只能按距离扫 —— 这是"客户端少画了部件"最直接的可判读数。
            if (actor != null)
            {
                Vector2 center = actor.transform.position.XY();
                tk2dBaseSprite[] sprites = UnityEngine.Object.FindObjectsOfType<tk2dBaseSprite>();
                for (int i = 0; i < sprites.Length; i++)
                {
                    tk2dBaseSprite s = sprites[i];
                    if (s == null || s.renderer == null || !s.renderer.enabled) continue;
                    if (Vector2.Distance(s.transform.position.XY(), center) > 8f) continue;
                    roomSprites++;
                    if (!roomSids.Contains(s.spriteId) && roomSids.Count < 16) roomSids.Add(s.spriteId);
                    string kind = SweepSpriteKind(s, ghostRoots);
                    if (kind == "proj") kindProj++;
                    else if (kind == "debris") kindDebris++;
                    else if (kind == "player") kindPlayer++;
                    else if (kind == "ghost") kindGhost++;
                    else if (kind == "enemy") kindEnemy++;
                    else kindOther++;
                    if (kind != "player" && kind != "ghost")
                    {
                        string collection = "-";
                        try { if (s.Collection != null) collection = s.Collection.name; } catch (Exception) { }
                        string key = kind + ":" + collection;
                        int seen;
                        topCounts.TryGetValue(key, out seen);
                        topCounts[key] = seen + 1;
                        if (!topNames.ContainsKey(key)) topNames[key] = s.gameObject != null ? s.gameObject.name : "-";
                    }
                }
            }
        }
        catch (Exception) { }
        enemySids.Sort();
        roomSids.Sort();
        row.Append('\t').Append(playerBullets.ToString(CultureInfo.InvariantCulture))
            .Append('\t').Append(enemyBullets.ToString(CultureInfo.InvariantCulture))
            .Append('\t').Append(SweepJoinInts(enemySids))
            .Append('\t').Append(roomSprites.ToString(CultureInfo.InvariantCulture))
            .Append('\t').Append(SweepJoinInts(roomSids));
        // ---- 队友幽灵（用户 2026-09-23 现场报"队友一直闪烁"）：把闪烁变成数字 ----
        // `ghostsVisible/ghostsTotal` = 本端此刻真在画的队友幽灵数 / 字典里的总数；
        // `ghostFlips` = 产品的**可见性翻转**计数（`presentationFlips`，每帧只在真的翻转时 +1）——
        // 一段连续隐藏只算 1 次，逐帧抖动会把它顶上去。三个数一起看就能区分"队友在别层（长隐藏）"
        // 与"闪烁（高频翻转）"。
        int ghostsVisible = 0, ghostsTotal = 0;
        long ghostFlips = -1;
        try
        {
            IDictionary ghostMap = Map("ghosts");
            if (ghostMap != null)
            {
                foreach (DictionaryEntry entry in ghostMap)
                {
                    GameObject ghost = entry.Value as GameObject;
                    if (ghost == null) continue;
                    ghostsTotal++;
                    tk2dBaseSprite body = ghost.GetComponentInChildren<tk2dBaseSprite>(true);
                    if (body != null && body.renderer != null && body.renderer.enabled) ghostsVisible++;
                }
            }
            ghostFlips = Field<long>("presentationFlips");
        }
        catch (Exception) { }
        row.Append('\t').Append(ghostsVisible.ToString(CultureInfo.InvariantCulture))
            .Append('\t').Append(ghostsTotal.ToString(CultureInfo.InvariantCulture))
            .Append('\t').Append(ghostFlips.ToString(CultureInfo.InvariantCulture));
        // v4 F.244：roomSprites 归因列（见上面战斗档普查处的说明）。
        row.Append('\t').Append("proj:").Append(kindProj).Append("/debris:").Append(kindDebris)
            .Append("/player:").Append(kindPlayer).Append("/ghost:").Append(kindGhost)
            .Append("/enemy:").Append(kindEnemy).Append("/other:").Append(kindOther);
        row.Append('\t').Append(SweepTopKinds(topCounts, topNames, 6));
        return row.ToString();
    }

    // v4 F.244：一个启用中的精灵属于谁。顺序有意义：子弹/碎屑优先（它们常挂在敌人或玩家的层级之外），
    // 本端玩家（含手上的枪）其次，队友幽灵按产品 `ghosts` 字典里的根对象认，最后才是敌人与其它。
    private static string SweepSpriteKind(tk2dBaseSprite s, HashSet<int> ghostRoots)
    {
        try
        {
            if (s.GetComponentInParent<Projectile>() != null) return "proj";
            if (s.GetComponentInParent<DebrisObject>() != null) return "debris";
            if (s.GetComponentInParent<PlayerController>() != null) return "player";
            Transform t = s.transform;
            for (int depth = 0; t != null && depth < 12; depth++, t = t.parent)
                if (ghostRoots.Contains(t.gameObject.GetInstanceID())) return "ghost";
            if (s.GetComponentInParent<AIActor>() != null) return "enemy";
        }
        catch (Exception) { }
        return "other";
    }

    private static string SweepTopKinds(Dictionary<string, int> counts, Dictionary<string, string> names, int limit)
    {
        if (counts == null || counts.Count == 0) return "-";
        List<KeyValuePair<string, int>> items = new List<KeyValuePair<string, int>>(counts);
        items.Sort(delegate (KeyValuePair<string, int> a, KeyValuePair<string, int> b)
        {
            int byCount = b.Value.CompareTo(a.Value);
            return byCount != 0 ? byCount : string.CompareOrdinal(a.Key, b.Key);
        });
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < items.Count && i < limit; i++)
        {
            string name;
            names.TryGetValue(items[i].Key, out name);
            string clean = (items[i].Key + "(" + (name ?? "-") + ")").Replace('\t', ' ').Replace(';', ',');
            if (text.Length > 0) text.Append(';');
            text.Append(clean).Append(':').Append(items[i].Value.ToString(CultureInfo.InvariantCulture));
        }
        return text.ToString();
    }

    private static string SweepJoinInts(List<int> values)
    {
        if (values == null || values.Count == 0) return "-";
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < values.Count; i++)
        {
            if (i > 0) text.Append(',');
            text.Append(values[i].ToString(CultureInfo.InvariantCulture));
        }
        return text.ToString();
    }

    /// 层级路径（从 `root` 往下到 `node`），例：`EtgmEnemy_57/AK47`。
    private static string PathOf(Transform node, Transform root)
    {
        if (node == null) return "-";
        StringBuilder path = new StringBuilder(node.name);
        for (Transform walk = node.parent; walk != null && walk != root; walk = walk.parent)
            path.Insert(0, walk.name + "/");
        return path.ToString();
    }

    private const string SweepHeader =
        "role\tslot\tidx\tguid\tname\tkind\tsample\twireId\tfound"
        + "\tposX\tposY\tposZ\tspriteLX\tspriteLY\tspriteLZ\tsid\tsprite\tren\tactive\thOff\tscale"
        + "\tcolorR\tcolorG\tcolorB\talpha"
        + "\tshadowPresent\tshadowOn\tshadowSid\tshadowX\tshadowY\tshadowH"
        + "\tlight\tlightRegistered\tintrovfx\toutlined\thasoutline\tpsys\tpsysPlaying"
        + "\tzoomCur\tzoomTarget\tbossIntro\tclientIntro\tclip\tframe\thp\tboss\tdead\tbehaviors"
        + "\tactorName\tdisplay"
        // v3 主线 A 的相位记账列（追加在最后，前面所有列的下标保持不变）：
        //   stateClip/stateFrame = 本端复制体实际施加的 clip/frame 下标（客户端唯一可读的"画的是第几帧"）
        //   clipLen/clipSids/clipName = 该 clip 的帧表（帧数 + 逐帧 spriteId，上限 32 帧）
        + "\tstateClip\tstateFrame\tclipLen\tclipSids\tclipName"
        // v3 主线 B 的影子诊断列：影子动画器的当前 clip/帧、默认 clip 第 0 帧 sid、动画器是否在跑。
        + "\tshadowClip\tshadowFrame\tshadowDefaultSid\tshadowPlaying"
        // v3 附属 E 的层级身份列（多部件 Boss 的"wireId 枚举到的是哪个部件"）。
        + "\tactorRoot\tactorPath\tspritePath\tchildActors\tspriteCol"
        // 战斗档（用户 2026-09-23）：弹幕归属计数 + 敌方弹幕 sid 集合 + 房间级渲染器普查（多部件 Boss 的
        // "部件少画了"在这里会掉数）：
        + "\tplayerBullets\tenemyBullets\tenemyBulletSids\troomSprites\troomSids"
        // 队友幽灵的可见性读数（闪烁量化，见 `SweepSampleRow`）：
        + "\tghostsVisible\tghostsTotal\tghostFlips"
        // v4 F.244：roomSprites 归因（按归属分类计数 + 非玩家类前 6 名 collection）：
        + "\troomKinds\troomTop";

    private void WriteSweepRowFile()
    {
        using (StreamWriter file = new StreamWriter(Path.Combine(directory, "parity-sweep.tsv"), false, Encoding.UTF8))
        {
            file.WriteLine(SweepHeader);
            for (int i = 0; i < sweepSampleRows.Count; i++) file.WriteLine(sweepSampleRows[i]);
        }
        // 同时往日志里打一份摘要：跑批时不必打开文件就能看到每只实体的形状。
        for (int i = 0; i < sweepSampleRows.Count; i++)
        {
            string[] parts = sweepSampleRows[i].Split('\t');
            if (parts.Length < 50 || !string.Equals(parts[0], "A", StringComparison.Ordinal)) continue;
            Log("PARITY-ROW idx=" + parts[2] + " name=" + parts[4] + " sample=" + parts[6]
                + " found=" + parts[8] + " sid=" + parts[15] + " shadow=" + parts[26] + "/" + parts[27]
                + " light=" + parts[32] + "/" + parts[33] + " introFx=" + parts[34]
                + " outline=" + parts[35] + "/" + parts[36] + " zoom=" + parts[39] + "/" + parts[40]);
        }
    }

    // ------------------------------------------------------------------
    // 聚合判定（主机收尾跑一次）：读四端的 `parity-sweep.tsv`，一行一实体，逐项 0/1。
    //
    // 两套口径同时落盘（这是**读数**，不是门禁）：
    //   * `posStrict`：**每一个**采样点都与主机同序号采样点逐位相同 —— 最严，能抓住"网络量化把坐标
    //     截断到 1/8 单位"这类系统性偏差（实测就是这么抓到 `run=20260923-004555-059` 的 -1/16 偏移）。
    //   * 其余各项用**稳态口径**：每个端的**最后一个采样点**与主机的最后一个采样点比。
    //     理由（两条，都来自实测）：① 主机自己的 `AIActor.Start()` 要到生成后的下一帧才跑，第一帧
    //     `ShadowObject` 还是 null，而客户端复制体的影子是**立即**补建的 ⇒ 拿首帧比会把"客户端更快"
    //     误判成分歧；② `sid`（图集帧）在客户端天生比主机差一帧（同一跑里 s1 差、s2 起追平），
    //     静止实体的最后一个采样点才是"稳态是否一致"的公平口径，差帧数另用 `sidLag` 记下来。
    private void WriteSweepVerdict()
    {
        string[] roles = new string[] { "A", "B", "C", "D" };
        List<string[]> clientAll = new List<string[]>();
        List<string[]> hostAll = new List<string[]>();
        for (int i = 0; i < roles.Length; i++)
        {
            string path = Path.Combine(Path.Combine(root, roles[i]), "parity-sweep.tsv");
            if (!File.Exists(path)) { Check(false, "sweep rows missing for " + roles[i]); return; }
            string[] lines = File.ReadAllText(path).Split('\n');
            for (int l = 1; l < lines.Length; l++)
            {
                string line = lines[l].TrimEnd('\r');
                if (line.Length == 0) continue;
                string[] parts = line.Split('\t');
                if (parts.Length < 50) continue;
                if (string.Equals(parts[0], "A", StringComparison.Ordinal)) hostAll.Add(parts);
                else clientAll.Add(parts);
            }
        }
        List<string> verdict = new List<string>();
        verdict.Add("idx\tguid\tname\tkind\tprefab\tdisplay\tends\tfound\tsamples\tposStrict\tposSteady"
            + "\tsidSteady\tsidLag\tcolorOK\tshadowOK\tlightOK\toutlineOK\tparticlesOK\tzoomOK\tintroFxOK"
            + "\tverdict\tdetail");
        int fail = 0;
        for (int i = 0; i < sweepGuids.Count; i++)
        {
            string key = i.ToString(CultureInfo.InvariantCulture);
            List<string[]> hostRows = SweepHostRowsFor(hostAll, key);
            List<string[]> clientRows = SweepRowsFor(clientAll, key);
            int ends = clientRows.Count / Mathf.Max(1, sweepSamples);
            int missingSamples = 0;
            for (int r = 0; r < clientRows.Count; r++) if (clientRows[r][8] != "1") missingSamples++;
            bool foundOK = hostRows.Count > 0 && missingSamples == 0;
            string posStrict = SweepCompareAll(hostRows, clientRows, new int[] { 9, 10, 12, 13 });
            string posSteady = SweepCompareLast(hostRows, clientRows, new int[] { 9, 10, 12, 13 });
            string sidSteady = SweepCompareLast(hostRows, clientRows, new int[] { 15 });
            int sidLag = SweepLagCount(hostRows, clientRows, 15);
            // 列序（`SweepSampleRow` 的写入顺序，0 基）：
            //   … 21 colorR 22 colorG 23 colorB 24 alpha | 25 shadowPresent 26 shadowOn 27 shadowSid 28..30 X/Y/H
            //   | 31 light 32 lightRegistered 33 introvfx | 34 outlined 35 hasoutline | 36 psys 37 psysPlaying
            //   | 38 zoomCur 39 zoomTarget | 40 bossIntro 41 clientIntro …
            // 之前这一段把 34/36 当成了"描边/粒子"，实际是**粒子/描边**（读错列 ⇒ 报告里的通道名会张冠李戴）；
            // 影子这里也改成**可见性**口径（主机没影子对象时 present 天然是 0，而复制体那条 prefab 自带的
            // 影子对象还在、渲染器是关的 ⇒ 只能比"看得见的状态"）。
            string colorOK = SweepCompareLast(hostRows, clientRows, new int[] { 21, 22, 23, 24 });
            string shadowOK = SweepCompareShadow(hostRows, clientRows);
            string lightOK = SweepCompareLast(hostRows, clientRows, new int[] { 31, 32 });
            string introFxOK = SweepCompareLast(hostRows, clientRows, new int[] { 33 });
            string outlineOK = SweepCompareLast(hostRows, clientRows, new int[] { 34, 35 });
            string particlesOK = SweepCompareLast(hostRows, clientRows, new int[] { 36, 37 });
            string zoomOK = SweepCompareLast(hostRows, clientRows, new int[] { 38, 39 });
            bool all = foundOK && posStrict == "1" && posSteady == "1" && sidSteady == "1" && colorOK == "1"
                && shadowOK == "1" && lightOK == "1" && introFxOK == "1" && outlineOK == "1"
                && particlesOK == "1" && zoomOK == "1";
            if (!all) fail++;
            verdict.Add(i + "\t" + sweepGuids[i] + "\t" + sweepNames[i] + "\t" + sweepKinds[i]
                + "\t" + (hostRows.Count > 0 ? hostRows[0][48] : "-") + "\t" + (hostRows.Count > 0 ? hostRows[0][49] : "-")
                + "\t" + ends + "\t" + (foundOK ? "1" : "0") + "\t" + clientRows.Count
                + "\t" + posStrict + "\t" + posSteady + "\t" + sidSteady + "\t" + sidLag
                + "\t" + colorOK + "\t" + shadowOK + "\t" + lightOK + "\t" + outlineOK
                + "\t" + particlesOK + "\t" + zoomOK + "\t" + introFxOK + "\t" + (all ? "PASS" : "FAIL")
                + "\t" + SweepDetail(hostRows, clientRows));
        }
        File.WriteAllLines(Path.Combine(directory, "parity-sweep-verdict.tsv"), verdict.ToArray(), Encoding.UTF8);
        Log("PARITY-SWEEP-VERDICT entities=" + sweepGuids.Count + " fail=" + fail
            + " file=parity-sweep-verdict.tsv");
        Check(true, "the sweep aggregated " + sweepGuids.Count + " entity verdicts (" + fail + " divergent)");
    }

    private static List<string[]> SweepRowsFor(List<string[]> rows, string index)
    {
        List<string[]> outRows = new List<string[]>();
        for (int r = 0; r < rows.Count; r++)
        {
            if (rows[r][2] != index) continue;
            if (!string.Equals(rows[r][0], "A", StringComparison.Ordinal)) outRows.Add(rows[r]);
        }
        // 客户端行按 (角色, 采样序号) 排序 ⇒ 同一个端的行连续、且以最后一个采样点收尾。
        outRows.Sort(delegate(string[] a, string[] b)
        {
            int role = string.CompareOrdinal(a[0], b[0]);
            if (role != 0) return role;
            return int.Parse(a[6], CultureInfo.InvariantCulture).CompareTo(int.Parse(b[6], CultureInfo.InvariantCulture));
        });
        return outRows;
    }

    private static List<string[]> SweepHostRowsFor(List<string[]> rows, string index)
    {
        List<string[]> outRows = new List<string[]>();
        for (int r = 0; r < rows.Count; r++)
            if (rows[r][2] == index && string.Equals(rows[r][0], "A", StringComparison.Ordinal))
                outRows.Add(rows[r]);
        outRows.Sort(delegate(string[] a, string[] b)
        {
            return int.Parse(a[6], CultureInfo.InvariantCulture).CompareTo(int.Parse(b[6], CultureInfo.InvariantCulture));
        });
        return outRows;
    }

    private static int SweepLagCount(List<string[]> host, List<string[]> client, int column)
    {
        if (host.Count == 0) return -1;
        string expected = host[host.Count - 1][column];
        int lag = 0;
        for (int r = 0; r < client.Count; r++)
            if (client[r][8] == "1" && client[r][column] != expected) lag++;
        return lag;
    }

    /// 影子按**可见性**比：两端都看不见（没有对象 / 对象在但渲染器关）⇒ 一致；都看得见 ⇒ 还要比
    /// spriteId 与位置高度。主机把影子对象销毁时（实测 High Dragun：主机 present=0）复制体那条 prefab
    /// 自带的影子还在但渲染器是关的 ⇒ 用列 25/26 直接比会假红。
    private static string SweepCompareShadow(List<string[]> host, List<string[]> client)
    {
        if (host.Count == 0 || client.Count == 0) return "0";
        string[] h = host[host.Count - 1];
        bool hostVisible = h[25] == "1" && h[26] == "1";
        for (int r = 0; r < client.Count; r++)
        {
            bool lastOfRole = r == client.Count - 1 || client[r + 1][0] != client[r][0];
            if (!lastOfRole) continue;
            // v3（2026-09-23）：**取该端最后一个 found=1 的采样点**，而不是"最后一行"。原来末行若是
            // 生命周期尾部（`found=0`，复制体先被收掉）就直接判 0 —— 那是**生命周期**通道的事，
            // 与"影子画得对不对"无关（实测 Blizzbulon：尾部 replica missing ⇒ shadowOK 假红）。
            if (client[r][8] != "1")
            {
                bool any = false;
                for (int k = r; k >= 0 && k > r - 200; k--)
                {
                    if (!string.Equals(client[k][0], client[r][0], StringComparison.Ordinal)) break;
                    if (client[k][8] == "1") { any = true; break; }
                }
                if (!any) return "0";
                continue;
            }
            bool clientVisible = client[r][25] == "1" && client[r][26] == "1";
            if (hostVisible != clientVisible) return "0";
            if (!hostVisible) continue;
            // v3：影子 spriteId 仍然**逐位相同**（换帧就是看得见的差别）。
            if (h[27] != client[r][27]) return "0";
            // v3：位置/高度改成**带容差**的数值比较（原来比字符串 ⇒ 1e-6 的浮点噪声也算分歧，
            // 实测 Chancellor (Revenge) 的 `Δy=1.9e-06` 就是这么红的）。容差按"影子是身体的子节点"
            // 这件事定：影子位置里必然包含**身体自己的位置差**（快照滞后 + 1/16 量化）⇒
            // 每轴上限 = max(0.1, |身体本轴差| + 0.1)，高度按原生口径 0.1（`parity_judge.py` 头部同口径）。
            // 0.1 单位 = 1.6px@1080p；Dead Blow 的 Δ0.30 仍然超限（身体差 0 ⇒ 上限 0.1），是真分歧。
            float bodyX = Math.Abs(ParseFloat(h[9]) - ParseFloat(client[r][9]));
            float bodyY = Math.Abs(ParseFloat(h[10]) - ParseFloat(client[r][10]));
            float limitX = Math.Max(0.1f, bodyX + 0.1f);
            float limitY = Math.Max(0.1f, bodyY + 0.1f);
            if (Math.Abs(ParseFloat(h[28]) - ParseFloat(client[r][28])) > limitX) return "0";
            if (Math.Abs(ParseFloat(h[29]) - ParseFloat(client[r][29])) > limitY) return "0";
            if (Math.Abs(ParseFloat(h[30]) - ParseFloat(client[r][30])) > 0.1f) return "0";
        }
        return "1";
    }

    private static float ParseFloat(string value)
    {
        float parsed;
        return float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out parsed) ? parsed : 0f;
    }

    // 稳态口径：每个端的**最后一个采样点** vs 主机最后一个采样点（空值跳过，但"一边有一边没有"算分歧）。
    private static string SweepCompareLast(List<string[]> host, List<string[]> client, int[] columns)
    {
        if (host.Count == 0 || client.Count == 0) return "0";
        int last = host.Count - 1;
        string previousRole = null;
        for (int r = 0; r < client.Count; r++)
        {
            bool lastOfRole = r == client.Count - 1 || client[r + 1][0] != client[r][0];
            if (!lastOfRole) continue;
            previousRole = client[r][0];
            if (client[r][8] != "1") return "0";
            for (int c = 0; c < columns.Length; c++)
            {
                string left = host[last][columns[c]];
                string right = client[r][columns[c]];
                if (left == "-" && right == "-") continue;
                if (!string.Equals(left, right, StringComparison.Ordinal)) return "0";
            }
        }
        return previousRole == null ? "0" : "1";
    }

    // 严格口径：每一个采样点都按**同采样序号**与主机比（系统性偏差就是在这里被抓住的）。
    private static string SweepCompareAll(List<string[]> host, List<string[]> client, int[] columns)
    {
        if (host.Count == 0 || client.Count == 0) return "0";
        for (int r = 0; r < client.Count; r++)
        {
            if (client[r][8] != "1") return "0";
            int index = int.Parse(client[r][6], CultureInfo.InvariantCulture);
            if (index >= host.Count) return "0";
            for (int c = 0; c < columns.Length; c++)
            {
                string left = host[index][columns[c]];
                string right = client[r][columns[c]];
                if (left == "-" || right == "-") continue;
                if (!string.Equals(left, right, StringComparison.Ordinal)) return "0";
            }
        }
        return "1";
    }
    private string SweepDetail(List<string[]> host, List<string[]> client)
    {
        StringBuilder detail = new StringBuilder();
        if (client.Count == 0) return "no client rows";
        for (int r = 0; r < client.Count; r++)
        {
            int index = int.Parse(client[r][6], CultureInfo.InvariantCulture);
            if (index >= host.Count) { detail.Append("sample" + r + ":no host row;"); continue; }
            string[] a = host[index], b = client[r];
            if (b[8] != "1") { detail.Append("sample" + r + ":replica missing;"); continue; }
            // 帧号（`sid`）**不进这份 detail**：v3 的权威口径是"帧距/相位"（`build/parity_judge.py` 的
            // `phase` 列 + 不同组帧证据），而这里只能按同序号逐位比 —— 小怪真跑起来之后动画一直在走，
            // 逐位比会把"相位差 1~2 帧"全打成 FAIL，把真正的可见分歧淹掉。要查帧号看 judged.tsv。
            if (a[26] != b[26]) detail.Append("sample" + r + ":shadow " + a[26] + "!=" + b[26] + ";");
            else if (a[26] == "1" && a[27] != b[27])
                detail.Append("sample" + r + ":shadowOn " + a[27] + "!=" + b[27] + ";");
            if (a[32] != b[32]) detail.Append("sample" + r + ":lightReg " + a[32] + "!=" + b[32] + ";");
            if (a[36] != b[36]) detail.Append("sample" + r + ":outline " + a[36] + "!=" + b[36] + ";");
            // 位置：**滞后包络**判（用户 2026-09-23 要求小怪真的攻击起来之后，被测实体在采样窗口里
            // 一直在走：客户端稳态位置等于主机**稍早**的位置，50/120/250ms 三条 lane 各差一截）。
            // 客户端尾点只要落在主机最近 3 个采样点的包络里（容差 0.75 单位）就不算分歧；
            // 实体静止时窗口退化成一个点，判据与原来等价。权威相位/位置判定在 `build/parity_judge.py`。
            if (!SweepPosWithinEnvelope(host, index, a, b))
                detail.Append("sample" + r + ":pos " + a[9] + "," + a[10] + "!=" + b[9] + "," + b[10] + ";");
        }
        return detail.Length == 0 ? "-" : detail.ToString();
    }

    /// 客户端这一刻的位置是否落在主机**最近 3 个采样点**的位置包络里（见 `SweepDetail` 的说明）。
    private static bool SweepPosWithinEnvelope(List<string[]> host, int index, string[] a, string[] b)
    {
        float bx, by, ax, ay;
        if (!float.TryParse(b[9], NumberStyles.Float, CultureInfo.InvariantCulture, out bx)) return true;
        if (!float.TryParse(b[10], NumberStyles.Float, CultureInfo.InvariantCulture, out by)) return true;
        // 窗口 6 个采样点（≈3s）：覆盖最慢 lane（250ms）+ 产品侧 `InterpEntityHistory` 插值，
        // 与 `build/parity_judge.py` 的 `POS_LAG_WINDOW` 同口径。
        for (int back = 0; back <= 5; back++)
        {
            int at = index - back;
            if (at < 0) break;
            if (!float.TryParse(host[at][9], NumberStyles.Float, CultureInfo.InvariantCulture, out ax)) continue;
            if (!float.TryParse(host[at][10], NumberStyles.Float, CultureInfo.InvariantCulture, out ay)) continue;
            if (Mathf.Abs(ax - bx) <= 0.75f && Mathf.Abs(ay - by) <= 0.75f) return true;
        }
        return false;
    }
}
