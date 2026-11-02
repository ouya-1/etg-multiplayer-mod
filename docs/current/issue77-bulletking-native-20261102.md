# #77 Bullet King 入场/侍从/死亡秀：主机原生全绿（2026-11-02）

## 结果

`build/real-play-20261102-bulletking-r13`（以及 r9/r10/r11/r12 复现），A 端
`status=NATIVE_OBSERVED_REVIEW_REQUIRED passed=True checks=29 unobserved=0 uncovered=0`，
25 条具名检查 + 4 个分组全部 True，**连续 5 轮 0 条 False**。三轮各 19.4 / 19.8 / 19.9 秒走完整个死亡秀。

B 端（客机重放）R1 已全绿，R2/R3 仍失败，原因见下节，**不是产品缺陷**。

## 之前 5 轮为什么全红：5 个夹具缺陷，产品从未有问题

| # | 夹具缺陷 | 证据 | 修法 |
|---|---|---|---|
| 1 | `BossPresentationKingRegistered` 拿 **0** 当"没登记"哨兵 | 产品日志 `boss children mapped id=0 … valid=True`；`src/EtgMultiplayerEntityIds.cs:12-13` 明写 "enemy ids start at 0, so 0 is a live id, never a sentinel" | 改成返回 `bool`，id 走 out |
| 2 | 死亡秀门限写死 **12 s**，原生实际 **19.4 s** | 伤害 41.60 s → 15 次爆炸 ×0.68 s → 大爆炸 52.61 s → `throne_fall` 60.96 s → `Destroy` 61.04 s | 改 30 s，并把实测依据写进注释 |
| 3 | 组件引用在 cleanup/下一轮开头被置空，校验回头读空字段 | `BossPresentationCleanupHost`/`BossPresentationRunRound` 会 `= null`；校验在其后 | spawn 那一刻记 `bossPresentationKingComponentsPresent` / `bossPresentationToadieSpawned` |
| 4 | `intro.kingIntroClip` 拿方向动画名 `"intro"` 去比 tk2d 剪辑名 | `GenericIntroDoer.cs:338-346` 要先经 AIAnimator 解析 | 走 private `GetDirectionalAnimation` 解析，**根 + ChildAnimator** 都收（`AIActor.PlayUntilFinished:511-514` 先递归 ChildAnimator） |
| 5 | 事件序列上限按单轮算（96），跨轮累积必然截断 | r5 实测 97 条即溢出 | 上限 × 轮数 |

另外两处判据本身不成立，已按原生语义收窄：

- `intro.bossBar`：血条是**每场一次**的原生对象。`HealthHaver.cs:978-995` 死亡时
  `DeregisterBossHealthHaver` + `DisableBossHealth`，同一具身体第二次被杀不会重新注册。
  夹具每轮杀同一个 Boss，只有第 1 轮能有血条 ⇒ 该判据对第 2/3 轮不适用；
  `BossPresentationRoundResetFlags` 也因此不清 `bossPresentationBarSeen`（否则第 1 轮的真观测被第 2 轮擦掉）。
- `death` 用例窗口：原实现先等死亡秀结束、再开 death 用例，导致窗口恒为 0 帧、
  所有死亡事实落进 toadie 收据。改成**先开窗再等**。

## B 端为何 R2/R3 仍红（已定位，未修）

客机产品侧**三轮全部正常**：

```
BK-takeover id=0 token=-56906 root=1 child=1 lights0=0
boss death show started via BulletKingDeathController.OnBossDeath
BK-show reason=ClipDone lights0=0 lights=1 lightsAdded=1 throne=1 lightColor=0.875,… lightIntensity=3.5 lightRadius=15
```

（`reason=ClipDone` 表示原生协程自己走到终点，不是看门狗超时；`throne=1` 王座已注册。）
客机探针事件流也记到了 `native:OnBossDeath` / `native:king-destroyed` / `native:throne-light`，
且 `throne-registered` 在 r13 已三轮齐全。客机的 Boss 帧通道本身一直在收：
`bossRx=acc` 首末实测 0 → 2217。

R1 已全绿（`introSeen`/`introReleased`/`deathLights`/`throne`）。R2/R3 仍红的是读
产品 `bossFrames` 字典的那几项：该字典在 `ClearBossState()`（`src/EtgMultiplayerBosses.cs:1539`）
里被清空，Boss 死亡后到下一轮之间没有恢复写入。产品清表是正确行为（Boss 已死），
**但探针假设了帧表整轮常驻**。

本轮已修的两处同源缺陷（都会让结果假红）：

- 灯/王座/退休的判据按 **轮起点** 计数，不再按 death 用例开窗时刻（客机死亡重放由主机驱动，
  常整个落在 intro 窗口里，按 death 开窗算永远为 0）。r13 的 `deathLights`/`throne` 已三轮全绿。
- `introReleased` 原来只在「帧表非空」分支里判断，帧表一空就永远进不来；已移出该分支。
- 客机不跑 `BossPresentationSpawnHost`，作者级 prefab 名一直为空 ⇒ `throne-registered` 记不到。
  新增 `BossPresentationSampleClientReplicaNames` 从客机自己的复制体读，每帧补扫。

**结论**：B 端 R2/R3 失败是探针假设"帧表整轮常驻"，产品清表是正确行为，不计为产品缺陷。
下一步应改读产品自己的常驻计数（`bossRx`/`bossChildren`）而不是会被清空的 `bossFrames`。

## 为什么这些不算产品问题

每一处都直接落到产品自己打印的字段或 decompiled 源码上：`id=0 valid=True`、
`reason=ClipDone throne=1`、`bossRx=acc:2390`、`HealthHaver.cs:978-995`。
没有一处是"看起来应该更稳"的推测。

## 本轮**未使用 WINDOW**

A 端 29 项全部是 STRICT 同窗/同轮直读（原生调用点钩子 + 同帧采样），没有跨序列配对。
死亡的时序（19.4 s vs 12 s 门限）属时间敏感项，按原口径处理，不套窗口。

## 后续

1. 客机探针：在 `bossFrames` 被清空前把 `client.*` 需要的事实采样下来（或改读产品自己的
   `bossRx`/`bossChildren` 常驻计数），再跑一次双端。
2. `#332` 逐 Boss 六维仍按原判据，本票只收 #77。

## 清理

12 轮中间产物（r2–r12 运行目录 + 对应 compile 目录）已删，1.9 GB → 181 MB。

保留：

- `build/real-play-20261102-bulletking-r13/`（117 MB）：最终候选完整双端原生目录，可复查原始日志；
- `build/compile-20261102-bulletking-r13/`（64 MB）：同一候选的离线编译产物；
- `build/issue77-final/`（25 KB）：轻量结果——A/B 事件表、A 全绿 29 项检查、B 失败项、
  B 产品侧 `BK-show`/`BK-takeover` 原文。

`local/` 未改动，不涉及 `tools/prune_local.ps1`。
