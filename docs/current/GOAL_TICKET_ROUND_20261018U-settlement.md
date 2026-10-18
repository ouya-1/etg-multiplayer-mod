# 票收口 U 轮 — 第 1 批（5 张已定状态）

日期：2026-10-18（本轮会话）
执行：主协调（Lead）+ 并行 worktree 修正方 + 唯一实机跑测位（native-runner）

本轮从 T2 暂停点接续，按 open 票号升序领 A 档（有固定用例 ID + 独立入口 + 关闭条件）的专项票。
一份原生两轴跑测在同一时间只占一个实机位；夹具修正全部在隔离 worktree 里做，主工作树只在跑测间隙提交。

## 一、本批已定状态的 5 张

| 票 | 贴纸 | 冻结身份 | 证据指针 | 未覆盖 / 下一步 |
|---|---|---|---|---|
| **#37** boomerang-return | **退回修正**（第 1 次） | `671d6f1` / DLL `D130E89A…8140` | 评论 5011；`build/native37-motion-20261018-091336Z`、`build/native37-perf-20261018-091527Z` | 两轴 A 12 项 / B 6 项全过，但票面「独立压力」未满足：`peakAlive=1`（6 次投掷全串行，无重叠负载），峰值只发布不判读。修正方在 `etgm-r1-37` 处理。另记三处非阻断漏判（`config.synergy` 死判据、`:1442` 同量真假并存、`boomerangQueueAdvanced` 不区分真出队）。 |
| **#40** input-guided-owner-aim | **退回修正**（计第 3 次） | `671d6f1` / DLL `D130E89A…8140` | 评论 5012；`build/native40-motion-20261018-091730Z`、`build/native40-perf-20261018-091900Z` | 两轴同一条 probe 断言失败：`ownerSteerObserved` 恒 False（而「原版确实离开 dumbfire 并转向」为真）、`ended=0 of 6`（六发全部未结束而 `peakAlive=0`）。产品侧读数无一条指向产品。**只剩 1 次机会**（3851、4856 为本票前两次退回）。 |
| **#57** gatlinggull-bigshot-death-ring | **退回修正**（第 1 次） | `671d6f1` / DLL `D130E89A…8140` | 评论 5013；`build/native57-motion-20261018-092053Z`、`build/native57-perf-20261018-092259Z` | 两轴子跑测器全绿（A 1129/2960 项、B 15 项，0 失败），卡在 wrapper:274 的 id 一致性：`clientIds` 取客机收到的**全部**复制弹，`hostIds` 只记本票环。另记客机缺 host id（Motion 1 个、Performance 3 个）未归因。 |
| **#41** robotech-lock-countercurve | **退回修正**（第 1 次） | `fea18e3` / DLL `EDCB490C…397D` | 评论 5018 + 5019（Performance 轴补）；`build/native41-motion-20261018-092802Z`、`build/native41-perf-20261018-092944Z` | 两轴同一个门槛：`initialFlightObserved=False`，而同一份证据里 checks 同名判据 `passed=True`、uncovered 又写 `created=0`（实测 `created=12`）——同一个量三处说法不一致。反向弯曲 `shots=9`、`>0.50 度` 已实测。 |
| **#59** mineflayer-seeking-mine-convert | **退回修正**（第 1 次） | `fea18e3` / DLL `EDCB490C…397D` | 评论 5020；`build/native59-motion-20261018-092510Z` | 探针在 `Awake` 被自己的 Harmony 补丁打断（`Failed to patch UnityEngine.Object::Destroy: Parameter "target" not found`，`InstallMineFlayerDiagnostics`），`STARTUP_NO_FRAME_HEARTBEAT A`、`launched=1`，**本票零行为读数**。另有静态确认的 Performance 预算冲突（16 样本约 200s vs `-ProjectileSeconds` 上限 90）。 |

## 二、本批提交（origin/main）

```
671d6f1 fix(#37): 包装脚本 Performance 轴读错 rows 字段（顶层是发数，每发轨迹行在 shots[].rows） refs #37
fea18e3 fix(#41 #42): 夹具修正——样本容量按真实观测窗重算、反向弯曲 UNCOVERED 改两端同判硬判、玩家弹 id 通道改 localPlayerShots/teammateShots、Performance 逐弹行门禁改读 shots[].rows 与 writtenRows refs #41 refs #42
4930e91 fix(#43 #46): 玩家榴弹与光束夹具改走玩家弹通道（localPlayerShots/teammateShots）；Raiden 观测器改打真实产品方法 CapturePlayerShotNative 且不再依赖只在 Start 才有的 mod 字段 refs #43 refs #46
```

## 三、方法事实（本轮实测得到，供后续轮次直接复用）

1. **一次原生跑测很便宜**：本批每轴约 70-100 秒（`lib` 双端、`-Seconds 20-60`），比 T 轮的 4-5 分钟估计小一个数量级。瓶颈在夹具静态审计，不在实机时长。
2. **A 档 40 张的真实就绪度远低于 t8 分级**：t8 把「有驱动 + 有包装」当作可直接跑，但静态逐行审计发现 `#43/#44/#45/#47/#48` 全部把**玩家弹**错挂到**敌方注册表**（`hostProjectileIds`/`remoteProjectileIds`），`#46` 的观测器在 `Awake` 依赖只在 `Start` 才赋值的字段。这类缺陷会让两轴必然假失败，必须先修再跑。
3. **同一个量的"三处说法"是本轮主要缺陷形态**：驱动发布的字段、checks 行、uncovered 行、wrapper 断言四者里任意两处不同源，就会出现「checks 全绿但 wrapper 硬红线」或「UNCOVERED 当通过」。修正时必须让四处对同一个观测量给出同一个结论。
4. **包装脚本自身的判据也可能比驱动更严或更松**：`#57` 的 foreign-id 比较把客机收到的全部复制弹与权威端只记本票环的 id 集比；`#42`/`#46` 的 Performance 门禁把"弹数"当"逐弹轨迹行数"。这类 wrapper 缺陷只能靠"先跑一轴、把 wrapper 断言与驱动字段逐条对齐"暴露。

## 四、尚未收口（本批外，正在并行处理）

| 票 | 现状 | 处理方 |
|---|---|---|
| #52 | 上轮两轴 FAIL；large 样本瞄准位移 7.47°（需 >30°），修正中 | `etgm-r1-52` |
| #43 | 两处玩家弹通道缺陷已修（`4930e91`），待跑测 | 实机队列 |
| #46 | 观测器改打真实产品方法并去掉 `mod` 依赖（`4930e91`），待跑测 | 实机队列 |
| #47 / #48 | 玩家弹通道 + Performance 轴 zones 清空缺陷，修正中 | `etgm-r1-47`、`etgm-r1-48` |
| #36 | 驱动**已存在且已准入**（t8 分级把它误判为"无驱动"）；记录已补字段，待跑两轴（Performance 需 `-WaveMode script-overlap`） | 实机队列 |
| #42 | 四处缺陷已修（`fea18e3`），跑测中 | 实机队列 |

## 五、清理

- 本批新增原生证据目录：`native37-*`(2)、`native40-*`(2)、`native41-*`(2)、`native57-*`(2)、`native59-*`(1)，各 42-59MB，作为票面证据指针**保留**。
- 夹具修正方各自的离线编译产物（`build/*compilecheck*`、`build/offline*`）已由修正方自行删除；`local/r1-42-tachyon-compile-20261018/` 因 prune_local 执行只接受 `.exe`/`.log`/工具生成 `.cs` 而**保留待审**。
- 主工作树 `local/ttmp/` 本轮临时回执（open 票分页、票面抓取、评论体）属可再生产物，轮末统一处理。
