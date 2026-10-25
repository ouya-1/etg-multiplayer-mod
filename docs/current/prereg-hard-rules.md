# PREREG 硬规则（跨票通用，违反即退回）

本文件是**跨票通用**的硬规则集合，不是某一票的 PREREG。任何 PREREG 若与本文件冲突，以本文件为准；
若认为本文件某条不适用于本票，必须在 PREREG 里写明理由与替代判据，不得默默忽略。

## R1 连续同结果先解释机制
**连续 N=3 个 seed 得到同一结果时，必须先解释机制，再决定是否继续扫描。**

- 依据：#77 第 1 轮 10 个 floor-1 seed 全部产出 `GatlingGullRoom02`，加前两轮累计 12 个 seed 全灭。
  最终结论不是「seed 选得不好」，而是 `BossFloorData[0]` 三条目中 `BossTable_01_BulletKing` 需
  「该存档已遭遇 GatlingGullRoom02」才过 `GlobalPrereqsValid()`，`GatlingGull` 无门槛且其 5 间房只有
  `Room02` 不带前置 ⇒ **virgin 存档 floor 1 恒为 Gull02，与 seed 无关**。
- 代价对比：两轮共 12 个 seed 的原生扫描无信息增益；一次只读分析（UnityPy + 反编译源码）给出可复算结论。
- 因此：**先解释机制，再决定要不要烧窗口**。

## R2 三态不许压两态
未观测必须是显式的 `unobserved(<原因>:<细节>)` / `MISSING(<字段>)`，**不得落 `0`/`false`/`-`**。
反例（历史）：`pinUsed` 曾对未观测写成 `false`；`replicaTable=-1` 曾被当作 `0`。

## R3 身份串不可推测补全
只核到前缀就写 `sha8=…（未取全串）`。**不得补全看似合理的后缀** —— 错误长串会静默进入台账，之后无人复算。

## R4 写「某 seed → 某 boss 房」前先查门槛
必须查该层 `BossFloorData` 三条目与表级/房级门槛；**floor 1 另查 `GatlingGullRoom02` 遭遇计数**。
查不明白不许写基线行。基线行四字段（`floor : seed : saveMode → room.name`）+ `dungeonSha` + **来源路径**缺一不可。

## R5 基线行删除或改写必须留三件
`原值 / 现结论 / 依据来源`。**「删掉一行」不等于「说明为什么删」**。两源结论相反时写「两源结论相反」，不许含糊成 `missed`。

## R6 断言要能自证输入
布尔项给**正反两侧**；计数型 token 自带**分母**且分母**独立于数组长度**；合成用例把实际输入 **echo 到日志**；
「缺失即失败」必须落在**唯一出口**函数里，不得散落写死。
反例（历史）：`failed=[]` 曾是字面量，靠前一行 `throw` 才成立 ⇒ 该顺序依赖必须留字，改累加须同步改计数。

## R7 盘前三件
执行体干净 / `src` 干净 / **执行体 blob 绑定写首行**并断言 `git hash-object <path>` 与 `HEAD:<path>` 相等；
存量脏项以 `WINDOW-DIRTY-IGNORED=<n>` 如实计数。

## R8 首行身份四值 + 派生公式
GO 首行必须回显：DLL sha256（lower+UPPER）/ bytes / mtime / rsp sha256，并带 `baseMainTree` 与 `product.srcTree`。
**`floor N seed = base + 7919·N`**（`src/EtgMultiplayerMod.cs:161`、`:2956-2958`）—— 收据必须**分开**写「请求 seed」与「实际 floor seed」。

## R9 口径尺子必须标注
任何 patch / 增量 / 字节数 / sha256 必须同时标注**路径过滤口径**之一，并给出一条**可复算命令**：

- `canonical` = `git diff --binary <base>..<rev> -- src tests | wc -c`（**签章、合入校验、漂移复核一律用这一口径**）
- `with-docs` = 含 `docs/` 的全量
- `subset` = 明确列出的子集（须写出路径列表）

反例（历史）：#86 报了 12,023 B（含 docs）与 8,547 B（`-- src tests`）两个数，读者无法判断哪个是身份；
#82 报了 31,174 / 6,525 / 24,649 三个子集，而 canonical 是 **15,531 B / 6 文件**。

**规则**：没有口径标注的数字**不得进入台账、签章说明或回执**。

