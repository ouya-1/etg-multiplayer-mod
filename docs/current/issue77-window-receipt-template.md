# #77 窗内收据模板（B 节专用草稿）

> **模板本身不算交付，不得当作 B 节证据。**
> 未填字段一律视为「未取得」，不得读作通过；**A 节（门自证）与 B 节（窗读数）必须分栏**（§7.29.6）。
> 本文件由 #77 lane 起草，供窗口执行者按位填写；填写人负责给出原始日志路径。

## 0. 身份行（每次窗必填，四值齐全才算一次合法 run）

```
WINDOW-START main=<main sha> src=<src 树 sha> stamp=<patch sha8>@<head sha8> plan=<prereg sha8>
```

| 位 | 值 | 来源 |
| --- | --- | --- |
| `main=` | `<unfilled>` | `git rev-parse --short main`（窗口开始那一刻） |
| `src=` | `<unfilled>` | `git rev-parse main:src`（产品源树；应等于戳里的 `src`） |
| `stamp=` | `<patch sha8>@<head sha8>` | 送签读数的 canonical patch sha8 与被测 HEAD |
| `plan=` | `<unfilled>` | PREREG 文件 sha256 前 8 位 |

```
client-observation checks=<n> passed=<n> notRun=<n>
TEMPLATE-SHA=<填表时本模板文件 sha256 前 8 位>
filled-by=<name> at=<YYYY-MM-DDTHH:MM:SS+08:00> log-sha256=<原始收据日志 sha256>
```

**两个 sha 语义不同，必须同时出现**：`plan=` = **PREREG** 的 sha256 前 8 位（要求什么）；`TEMPLATE-SHA=` = **本模板**的 sha256 前 8 位（按哪版模板填的）。**不要把模板 sha 填进 `plan=`。**

**日志会随清理消失**（我们的纪律是每轮清 `build/`）⇒ 收据必须自带 **`log-sha256`** 以及**关键行原文摘录**（至少：`WINDOW-START` 行、`COMPILE_ONLY_SOURCES/DENOMINATORS` 行、`accessor …` 三行、`by=product-gate` 行，**以及 notRun 的两行**：`PASS client observation checks=<n> passed=<n> notRun=<n>` 与（有则逐条）`NOTRUN <name> reason=<...>`）。这样即使日志被清，收据仍可核：谁填、何时、基于哪份文件。

**自检**：`src` 必须等于戳记中的 `src`；不等 ⇒ 本 run 作废（产品树变了，读数不可归因）。

**为什么摘录清单里必须有 `notRun` 两行**：⑮ 立了「`notRun>0` ⇒ 判据记为未取得」，但若收据**没有** `notRun=` 与 `NOTRUN … reason=` 的原文，这个「未取得」在收据上就**没有出处** —— 追责时会变成「你说未取得，凭什么？」。这是同一问题**第四次**换层：状态层 → 日志层 → 收据层 → **摘录层**。

**`notRun>0` ⇒ 对应判据记为「未取得」**（否则「跳过」在收据层又隐身一次 —— 这是同一问题第三次换位置：状态层 → 日志层 → 收据层）。

## 1. 客机 N1..N5 三态（判据 1）

**规则**：每格必须是三态之一——`observed(...)` / `unobserved(phase-absent:<token>)` / `gauge-pending:<token>`；**不许整行 `unobserved` 了事**（那就是「没测」冒充「测过」）。`gauge-pending:*` 只允许出现在镜像列，且必须列出对应 #317 条目。

| 通道 | 客机（client） | 主机（host，对照） | 备注 |
| --- | --- | --- | --- |
| N1 粒子/入场 | `<observed(...) 原文载荷>` | `<unfilled>` | 允许 `gauge-pending:n1-client-fields-retargeted` |
| — | — | — | **规则：B 侧每格也必须贴 `observed(...)` 的括号内容原文**（只写 `observed` 三个字无法核，也无法做 A/B 比对） |
| N2 王座/body/attachment | `<unfilled>` | `<unfilled>` | |
| N3 帽子/权杖/暴走 | `<unfilled>` | `<unfilled>` | |
| N4 死亡灯/粒子 | `<unfilled>` | `<unfilled>` | |
| N5 墙/碰撞体 | `<unfilled>` | `<unfilled>` | |

**证据位**：原始日志路径 `<unfilled>`；对应 `grep` 到的行号 `<unfilled>`。

## 2. bossId 解析路径（判据 2）

| 位 | 值 | 允许取值 |
| --- | --- | --- |
| `bossId` | `<unfilled>` | 具体 id 或 `-1` |
| `bossIdPath` | `<unfilled>` | `client-mirror-id` / `host-actor-id-unavailable` / `unresolved` |
| `bossIdReason` | `<unfilled>` | 例如 `host-actor-id-unavailable`、`fixture-mod-missing`、空 |

**规则**：主机侧不允许出现编造 id；`host-actor-id-unavailable` 是**合法结论**（`AIActor.actorID` 不存在），不等于缺陷。

## 3. 访问器三行 + 分区等式（判据 3）

**按 `role=` 分开记**（host / client 各一份，不得混算）。

```
accessor role=<host|client> TrySlotFields   calls=<n> empty=<n> rows=<n> threw=<n> rowCount=<n> lastReason=<...>
accessor role=<host|client> TryMirrorRows   calls=<n> empty=<n> rows=<n> threw=<n> rowCount=<n> lastReason=<...>
accessor role=<host|client> Capabilities    capabilityReads=<n>
```

**分区等式（硬判据）**：每行必须满足 `calls == empty + rows + threw`，且四个量**都是次数**；`rowCount` 是**总行数**，单独看，不进等式。

**解读纪律**：

**`capabilityReads=<n>` 是夹具自己读的那 n 次，不代表产品「用过」该属性**（收据读一次也会算进来）；


- `calls=0` ⇒ **夹具尚未调用**（接线缺口），**不说明产品访问器不可用**；
- 等式不成立 ⇒ 直接 `INVALID(probe:accessor-partition-mismatch)`，本 run 作废；
- `rows`/`threw` 为 0 是事实，不是缺陷。

## 4. `by=product-gate` 是否出现（判据 4）

| 位 | 值 |
| --- | --- |
| 是否出现 `by=product-gate` | `<yes|no>` |
| 出现位置（文件名:行号） | `<unfilled>` |
| 若 `no`，本次是谁满足了窗口条件 | `<unfilled>`（写清楚，别留空） |

**规则**：`by=product-gate` 缺失时必须写明「实际满足条件的是什么」，不许留空当默认通过。

## 5. A 侧 N1..N5 与 GO-77b4 逐格对照（判据 5）

| 通道 | A 侧（主机，窗 #4 已批读数） | 本次（B 侧/客机） | 是否变化 | **变化原因（必填）** |
| --- | --- | --- | --- | --- |
| N1 | `observed(...)`（窗#4：`unobserved(phase-absent:intro-not-started)` 记录在案） | `<unfilled>` | `<yes|no>` | 观察器接入 / 产品行为变化 / 阶段未到 |
| N2 | `observed(root=throne_spin#66 … toadie=toadie_die_right#107 scepter=scepter_drop#30@VFX fightSamples=159)` | `<unfilled>` | `<yes|no>` | |
| N3 | `observed(hatEvents=1 scepterDrops=1 crazedSamples=3 crazedClip=toadie_crazed#48)` | `<unfilled>` | `<yes|no>` | |
| N4 | `unobserved(phase-absent:no-death)` | `<unfilled>` | `<yes|no>` | |
| N5 | `observed(wall=collider4=0 collider5=0 walls=1 wallSamples=470)` | `<unfilled>` | `<yes|no>` | |

**§0 必摘新增两个数（判别窗口是否越过观察器预算）**：

```
windowAlive=<s>   observerBudget=<s>
```

- `observerBudget` 来自观察器日志 `budgetSeconds=`（`fixture.json` 的 `observationSeconds`）；
- `windowAlive` 由 wrapper/收据侧记录（超短窗下 `finally` 不跑，日志里不会有 `observedSeconds=`）；
- **判读**：`windowAlive < observerBudget` ⇒ N1..N5 只能来自中途快照，必须标 `final=false` + `no-final-snapshot-yet`，**不得判「产品没有该行为」**。

**只接受 `final=true`**：收据里的读数只接受 `final=true` 的快照；若窗口被强制终止，收据必须显式写「本次无 final 快照，仅有中途快照 N 条」，**并禁止把 `final=false` 的中途快照当判据**（可作旁证，不得作结论）。

**脚注**：表里出现的第三类「阶段未到」**仅适用于 `no` 格**（`yes` 格的原因只允许「观察器接入」或「产品行为变化」两类）。

**规则**：**凡 `yes` 的格，原因栏空 ⇒ 该格判为未取得**。原因只允许两类：**观察器接入**（我们新接的探针读到了此前读不到的东西）或**产品行为变化**（真的变了），二者必须能各给一条证据。

## 6. 收单纪律（填完自检）

1. 身份行四值齐全且 `src` 与戳一致；
2. 判据 1 五格无「整行 `unobserved`」；`gauge-pending` 都带 #317 条目；
3. 判据 2 三值互斥且 `bossIdReason` 有值或显式空；
4. 判据 3 每行等式成立、按 `role=` 分开；
5. 判据 4 无空栏；
6. 判据 5 每个 `yes` 都有原因；
7. **A 节（门自证：`client-observation checks=…`、`build errors/warnings`、其他门读数）单独一栏**，不得混进 B 节；
8. 未填 = 未取得；模板不是证据。
