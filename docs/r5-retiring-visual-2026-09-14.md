# R5 第六增量：RetiringVisual 生命周期与三个终态延迟指标（计划 8.5.3/8.5.4/8.6，R5-E01/E02）

候选：**`r5-6f25fbf6f9c8`**（**协议 22** / recovery 3；build == deployed；profile 98 项
`build/candidates/r5-6f25fbf6f9c8.json`；门禁 `R4_CONTRACT_FAILURES 0 cases=23`，
`build/next-round/r4-contracts-20260914-065138-704`）。

本增量把“终态之后的死亡演出”从**发起即忘的协程**变成**有账本、有出口、有延迟的退役视觉**：

- 计划 8.5.4 要求 clip 完成、缺资源、异常、超时、换层、断连都走**同一个释放**；
- 计划 8.6 要求新增三个指标：`spawnReceived -> renderer/colliderReady`、
  `terminalReceived -> collisionOff`、`terminalReceived -> visualDisposed`，
  且“危害终态目标不超过接收后 2 帧”；
- R5-E01 要求死亡演出期间从 body 位置**穿过**不吃伤害；R5-E02 要求“同 ID 新 namespace”
  时旧退役视觉**不污染**新实体。

---

## 1. 实现（产品）

### 1a. Unity-free 账本（新 `src/EtgMultiplayerRetiring.cs`）

`RetiringVisualLedger`：

- **按 token 记账**（token = 该原生对象的 `GetInstanceID()`，**不是** wire id —— wire id 是
  namespace 局部的，换层后会重新发放）；多个演出可同时进行（一帧内多个敌人死亡）；
- `Begin(token, now)`：token 为 0（没有可拥有的实体）或已在飞行中 → 拒绝，
  防止重复终态为同一实体漏出第二个 body；
- `Dispose(token, reason, now)`：**只有持有该 token 时才释放**；未知/已释放的 token 记为
  `Mismatches` 并返回 `TokenMismatch`，**绝不会把 gauge 减成负数**（旧代码没有这层防护）；
- `ReclaimAll(reason, now)`：换层/断连时释放全部在飞演出，按 reason 记账，
  协程随场景一起死掉时 gauge 也不会卡在非零；
- `RetiringVisualReason`：`ClipDone / Timeout / MissingEntry / TokenMismatch / Reset / Disconnect`
  —— 每个出口都有自己的原因，不是“静默消失”；
- 延迟：`LastLatencyMs / MaxLatencyMs`（terminal → 释放），供 8.6 的“危害终态”目标核对。

### 1b. 产品接线（`src/EtgMultiplayerDeathFx.cs`、`src/EtgMultiplayerMod.cs`）

- `ReplayEnemyDeathVisuals`：没有 body 可退役时记 `MissingEntry`（不再静默返回）；
  正常路径先 `Begin(token)`，重复终态直接销毁多余 body 并保留第一个演出的所有权；
- `PlayDeathAnimationThenCorpse` 末尾（复制尸体、销毁本体之后）统一 `Dispose(token, reason)`，
  reason 由真实分支决定：无 body/animator/clip → `MissingEntry`；clip 播完 → `ClipDone`；
  等满固定 1.2s 窗口 → `Timeout`；异常路径也落到 `MissingEntry`；
- `ClearDeathFx`（换层/epoch/断连清理）在清尸体列表的同时 `ReclaimAll(Reset)`；
- 另两个指标：
  `enemySpawnToReadyMs/Max`（spawn 包到达 → 副本 renderer/collider 就绪；延迟生成的副本
  从**原始到达时刻**起算，不用重试时刻凑数）、
  `terminalToCollisionOffMs/Max`（终态处理内关闭玩法的实际耗时，同一帧完成）。

## 2. 离线证据（门禁 23 用例）

新增 **R5-P10**（旧语义反例在 `tests/R5LegacyRetiringVisualReference.cs`：没有账本、
dispose 两次会把计数减到 -1、换层不回收、不检查实例 token）：

| 断言 | 内容 |
| --- | --- |
| 只开始一次 | 同一 token 第二次 `Begin` 被拒绝且 gauge 不变；不同 token 可并行 |
| 只释放一次 | `ClipDone` 释放后 gauge=0、`Disposed=1`、按原因计数=1 |
| 延迟记录 | `LastLatencyMs≈500`（10.0→10.5s）、`MaxLatencyMs ≥ Last` |
| 重复释放安全 | 再次释放同一 token → `TokenMismatch`、gauge 仍 0、`Timeout` 计数不增（旧语义此处得 -1） |
| 出口可区分 | `Timeout` 与 `MissingEntry` 分别记账，互不混淆 |
| 换层回收 | 两个在飞演出被 `ReclaimAll(Reset)` 一次回收（`Reclaimed=2`、gauge=0、再次回收返回 0） |
| 零 token 拒绝 | `Begin(0)` 永不开始 |

门禁结果：`R4_CONTRACT_FAILURES 0 cases=23`（protocol=22 recovery=3 由二进制交叉校验，
profile 98 项逐项哈希；两个新源文件进入门禁源列表与 profile）。

## 3. 旧候选真实反例（`neg-e03-vs-retiring` 配置）

为了在**旧候选**上形成真实反例，本增量同时补上了上一增量暴露的流程缺口：
用归档的旧 `src/` + 旧 DLL + **当前夹具**生成一份“反例 profile”
（`build/candidates/neg-e03-vs-retiring.json`，由 `build/_r2-compile-check/make_neg_profile.py`
从归档目录读取源码哈希，不是从工作树），runner 的版本化输入校验因此仍然成立。

| run | 产品修订 | 结果 |
| --- | --- | --- |
| `build/four-player/r5-neg6-t0302` | 上一候选 `r5-ad71884addd9`（无账本/无延迟指标） | 见 §3a |
| `build/four-player/r5-retiring-t0302` | 新候选 `r5-6f25fbf6f9c8` | 见 §4 |

### 3a. 反例观测

`build/four-player/r5-neg6-t0302c`（旧候选 `r5-ad71884addd9` = 上一增量的 E03 构建，
`infra=PASS product=FAIL`，保留）：

| 端 | 失败项 |
| --- | --- |
| B（被扣下 owner 定义的一端） | 4 项：`the retiring-visual ledger exists` / `the release is recorded with a reason` / `the release names its exit path` / `terminal to visual disposed stays inside the fixed windows` |
| C / D | 各 5 项：上述 4 项 + `the terminal kills gameplay within two frames, and the metric exists` |

两次更早的 attempt 原样保留并说明：`r5-neg6-t0302`（夹具在编译期引用了新产品枚举
→ `CS0234`，INVALID；已改为完全反射读取），`r5-neg6-t0302b`
（夹具的嵌套读取对缺失字段直接解引用 → NRE；已把 helper 改为 null-safe，
产品 FAIL 那一次已经在日志里可见）。两次都属夹具缺陷，不是产品行为。

## 4. 新候选四端实测

| run | 场景 | 结果 |
| --- | --- | --- |
| `build/four-player/r5-retiring-t0302b` | T03-02（含 E01 穿越、E02 账本、三个指标） | **四端 `infra=PASS product=PASS`**（A 4 / B 11 / C 12 / D 12） |
| `<foyer>` | `-Scenario foyer` | 见 §4a |
| `<meshes>` | `-Scenario meshes` | 见 §4a |
| `<t0601>` | T06-01 | 见 §4a |

C/D 端观测（真实数值）：

```
terminal-latency   present=True collisionOffMs=0.00        （终态当帧关闭玩法，远低于 2 帧上限 33ms）
retiring-visual    active=0 disposed=1 clipDone=0 timeouts=1 missingEntry=0
                   maxLatencyMs=1199.3 / 1201.8  corpses=1 （固定窗口释放，尸体克隆仍在淡出，≤4）
retiring-visual-scope hadReplica=True
```

B 端（被扣下定义、没有副本）观测：`hadReplica=False`、账本 `disposed=0`、`corpses=0`
—— 该端没有可退役的 body，断言“没有演出被凭空造出、也没有留下垃圾”。

诚实说明：实机触发的出口是 **Timeout**（死亡 clip 未在 1.2s 窗口内报告结束，
由固定窗口收口）与 `MissingEntry`；`ClipDone` 出口只在离线用例中被驱动，
实机未观测到。三个指标里只有 `terminalReceived -> collisionOff` 设了上限并实测通过；
另外两个记录了真实数值（`spawnReceived -> ready` 见 T03-02 的 enemy spawn 路径）但未设阈值。

### 4a. 回归结果

| run | 场景 | 结果 |
| --- | --- | --- |
| `build/next-round/r4-contracts-20260914-071916-544` | 门禁 23 用例 | `R4_CONTRACT_FAILURES 0 cases=23`（protocol=22 recovery=3 由二进制校验，profile 98 项） |
| `build/four-player/20260914-071414-112` | foyer | 四端 32/32，`FOUR-PLAYER-PASS` |
| `build/four-player/20260914-071503-161` | meshes | 四端 132/132/134/132，`FOUR-PLAYER-PASS` |
| `build/four-player/r5-retiring-t0601` | T06-01 | 四端 `infra=PASS product=PASS`（A 5 / B 4 / C 3 / D 3） |

失败/INVALID attempt 原样保留：`r5-neg6-t0302`（夹具编译期引用新产品枚举）、
`r5-neg6-t0302b`（夹具嵌套读取解引用缺失字段）、`r5-retiring-t0302`
（夹具把“无副本端”也要求有演出 → B 3 FAIL；已改为 role-aware 后 `r5-retiring-t0302b` 四端全绿）。

## 5. 明确未做（不得当作已验证）

- E02 的 **Boss 无视觉入口**与“换层/退出中途”实机路径：本增量只做了产品侧回收与账本，
  Boss 分支（`ReplayBossDeathShow`）尚未接入同一账本，实机未验；
- R5-E03 的 600s 重放 soak；R5-P02 实机容量边界压力；M02 真实 UDP 定向变体；T04/T08 弱网分层；
- 三个指标的“不超过接收后 2 帧”只对 `terminalReceived -> collisionOff` 做了实机断言
  （`<= 33ms`），`spawnReceived -> ready` 与 `terminalReceived -> visualDisposed` 只记录数值，
  未设上限（固定窗口 1.2s/2.2s 已由账本约束）。

## 6. 与既有记录的关系

- 协议仍为 22，recovery 3；本增量不改写任何既有记录。
- 第四增量见 [R5 协商表/manifest/资源键记录](r5-negotiation-2026-09-14.md)；
  第五增量（ID 空间）见 [R5 E03 ID 空间记录](r5-e03-ids-2026-09-14.md)；
  两槽 mesh 见 [R5 两槽 mesh 记录](r5-mesh-twoslot-2026-09-14.md)。
- 归档：`build/next-round/r5-retiring-20260914/`（含当前 `src` 快照与证据索引）；
  失败 attempt 原样保留。
