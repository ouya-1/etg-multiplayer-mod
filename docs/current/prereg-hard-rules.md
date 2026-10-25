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

### R9 补充：签名对象 vs 合并后复核（两种对象，别混）
1. **签名对象**永远是 lane HEAD 对 `merge-base(main, HEAD)` 的 diff：
   `git diff --binary $(git merge-base main HEAD)..HEAD -- src tests | sha256sum`
2. **合并后复核不得用 `base..merge` 的全量 diff** —— 它会把 base 之后合入的**别的票**一并算进。
   要么把路径**限定到本批文件**，要么用第 3 条。
3. **最稳的合并后复核 = 逐文件 blob 相等**（不依赖 diff 渲染、不受路径集影响）：
   `for f in <本批文件>; do [ "$(git rev-parse <laneHEAD>:$f)" = "$(git rev-parse <merge>:$f)" ] || echo DIFF $f; done`

反例（历史）：#77 批 4 签的是 `09ce1b0a / 13,832 B / 3 文件`；合并后若用 `5725195a..merge` 全量 diff 会得
`d8698785 / 19,987 B / 5 文件` —— 差额 **19,987 − 13,832 = 6,155** 恰是 #92 实例身份批的 canonical 字节数，
多出的 2 个文件正是 #92 的。**两个数字都对，但只有一个是身份。**

**排查口诀**：遇到「数字对不上但都自洽」，**先比文件集，再看字节差是否等于某张已知票的 patch 大小**。

## R15 字符串反射必须自证「类型全名 + 成员种类」
用字符串反射读产品状态时，必须自证两件事：**类型的全限定名**（含命名空间）与**成员种类**（Type / Field / Property / Method）。
只断言「名字在 `src/**` 出现」**不算自证** —— 它查的是名字，不是解析结果。

三次同形状事故（同一根因，第三次才立规则）：
1. `GullReplicaIntroCount()` 反射不存在的类型名 + 把 static **字段** `Instance` 当**属性** ⇒ 恒 `-1`；历史 `replicaTable=-1` 被读成 `0`。
2. `enqueued`/`consumed`：`GetType("EtgMultiplayerPlugin")` **缺命名空间**（真名 `EtgMultiplayer.EtgMultiplayerPlugin`）+ `GetProperty("Instance")` 而 `Instance` 是 **field** ⇒ 恒 `-1` ⇒ `unobserved(input-missing)`。
3. `ReflectedProductNames` 只断言「名字出现在 `src/**`」⇒ 抓不到前两条。

**要求**：①反射调用点必须有**解析成功的正控**（对测试替身断言 `GetType(全限定名)` / `GetField(...)` 非 null）②必须有**负控**（故意写错命名空间或成员种类 ⇒ 必须落 `unobserved(...)`，证明哨兵路径没被绕过）③读不到一律落哨兵，**不许落 `0`/`false`/`-1` 冒充读数**。

**审计**：`tests/` 里所有用字符串反射读产品状态的调用点（`GetType(`/`GetField(`/`GetProperty(`/`GetMethod(`）必须逐个标注「类型全名是否含命名空间 / 成员种类是否正确 / 有无自证断言」。**没有审计的控制点等于没有控制点。**

## R16 清空必须可证，且只限定「哪条证据不可用」
**清空必须发生在生成之前，且必须有清空前/生成后的成对读数（`pinBeforeClear` 与 `pinAfterGen`）；缺任一侧，该批多 run 结果不得用于自然抽签类结论。**

**规则的边界应该是「哪些证据不可用」，不是「哪类做法一律禁止」** —— 宽版本会把可用的 `dungeonSha` 一起误杀。

### 立规则前必须先回答一个前置问题
**立规则前必须先回答：代码/工具的语义是否支持这个现象；答不上来就只能记观察，不能立规则。**

这条比 R16 本身更重要。本轮两次「现象 → 规则」跳步被证据纠正：
1. `awk '/\r/'` 数出「CR 行 0 ⇒ 仓库皆 LF」⇒ 实际是 awk 不解释 `\r`（工具语义不支持该现象的解释，见 R14）；
2. GO-SEED-3 观测到 `pinBeforeClear` 0→1→1 ⇒ 我据此要立「多 run 一律不可用」⇒ 实际探针在生成前已清 pin（`GenerationProbe.cs:175`，同一协程步内），floor 选择上多 run 仍可比。

## R18 一个字段一种语义（`seedBaseline` 不许塞 `pin`）
`seedBaseline` 取值域**只有** `unset | unknown | diverged | matches`（`tests/ProbeBossRoutePlan.ps1:221-247`），**不许扩展**。
pin 路径「这条基线怎么来的」用**另一个字段** `bossRoomSource ∈ {seed-derived, prereq-derived, pin}`；
汇总表里 BK 的「seed 命中」列写 **`n/a(pin-path)`** 且 `bossRoomSource=pin`。

**禁止把 `pin` 塞进 `seedBaseline`** —— 一个字段两种语义，就是我们在 `checked=` 上已经踩过的坑。

**来源**：本规则来自一次我方的判据发明 —— Lead 曾要求「首行必须出现 `seedBaseline=pin`」，而实现层取值域里根本没有这个值；
#77 查到取值域后该要求被正式撤回。**教训：写判据前先查该字段的取值域，别把「我想要的状态」写成「该字段的一个值」。**

## R19 预注册三段式（预注册的可执行定义）
一条判据只有在同时满足下列三条时才算**预注册**，否则一律记**事后追认**：
1. **时序**：判据文本存在于仓库（或窗产物日志内），且其提交/写入时间**早于**该窗第一条读数行。
   旁证 = `git log -1 --format=%cI <commit>` 早于日志首行时间，或日志内 `WINDOW-PREREG` 行位于所有读数行之前。
2. **可证伪**：判据必须写出**证伪条件**（「若观察到 X 而没有 Y ⇒ 结论 Z 不成立」），并写明**不算证伪**的情形（去重、采样、范围外）。
   只写「我们将根据 X 判读」**不构成**预注册。
3. **计数可判**：判据涉及的量必须给出**分子与分母的来源**（例：「离场尝试次数」与「`source=prefix` 行数」各自怎么数），否则事后无法判「有没有 X」。

### 三档记账
| 档 | 条件 | 台账写法 |
| --- | --- | --- |
| A | 仓库落盘 **+** 日志首行 都做 | 「判据先于读数，仓库与窗内双重时序证据」 |
| B | 只有日志首行 | 「判据先于读数，落盘滞后（<时长>）」 |
| C | 都没做 | 「事后追认，时序不可核验」—— 结论可用，**不得**称事先预言 |

### 两条附则（防退化）
- **改判据即降档**：预注册后若因新证据需要修改判据，**必须新开一条并注明「取代原档第 N 条」**，原判据保留不改；否则整条降为 C 档。
- **预注册不是免责**：A 档只说明「判据事先存在」，**不说明判据正确**。判据本身若违反 R1–R18（把观察当判据、用形似值冒充读数），照样驳回。

**首次应用（A 档范本）**：#92 的 GO-92d 预注册 —— 判据写入既有 PREREG §9.22（docs-only，`-- src tests` 0 B，`b76694c8`），判据写的是**证伪条件**（「确有离场尝试却无 `source=prefix` 行 ⇒ 产品侧结论不成立」）而非「我们会看日志」，并给出**不算证伪**的例外（`tick` 同 verdict 去重）。

## R20 一个 token 的名字，不得宣称比它实际测到的事实更大的范围
**且每个 token 必须有一条「把它改小 / 改错就会红」的负控。**

三次同形状实例（缺一条就看不出严重性）：

| token | 名字宣称 | 实际测到 |
| --- | --- | --- |
| `pinWasNull` | 读前 pin 为空 | **恒 1（恒真）** |
| `names=2` | 名字数量 | **硬编码字面量** |
| `armedBeforeSelect` | arm 早于 select | **prefix 跑过 ≥1 次** |

**共同点：名字让人放心，所以没人去核实现。** 这比缺字段更难发现 —— 缺字段会报错，vacuous token 只会让人以为已经在监控了。
**这比「没有监控」更糟，因为它消耗了警惕心。**

### 改名不算修
把 `armedBeforeSelect` 改名成 `hookInvoked` 只是**把谎言改成真话，没修掉盲区** —— 若 `FinishPin` 前 `SelectBossRoom` 被调 ≥2 次（换层就会调），只要后面任一次写过 pin，`writes>0` 就过，而「第一层那次没钉上」依然查不出来。
⇒ **名字与实际不符时，先修实现让名字成真；改不动实现才改名，并且同时补负控。**

### 「声称有的校验」必须能被一条负控证伪
若某个校验声称存在（例如「`route.json` 与 `fixture.route` 的 `seedBaseline` 逐字相等校验」），**必须有一条负控证明它真的会红**（改一侧 ⇒ 必红），并给出 `文件:行`。
**没有负控的校验，等于没有校验。**

## R21 更新读数 ≠ 使读数可用
任何写入共用状态的分支，必须显式说明它是否同时置位该状态的**可用性标记**（如 `hasPos` / `lastPacketTime`）；
只写值不置标记的路径要在注释与门里标注，并给该路径一个计数器 —— 否则该字段的「缺失」**不可与「未发送」区分**。

**与 R20 分开记**：R20 管「名字 / 断言的范围」，R21 管「数据可用性」；合并会让两条都变模糊。

**实例（A 侧证据确认的产品缺陷，票 #325）**：`src/EtgMultiplayerSession.cs:527` 先写 `poseSourceTick`，`:528` 的 `SameSampleRevision` 分支更新 `netPos`/history/flags 后 `return`，**不置 `hasPos`、不更新 `lastPacketTime`**；`:557` 只有非修订路径才置位；而 `ResetRemotePoseSpatialState`（`:349-357`）**故意保留 `poseSourceTick`**。
⇒ 换层清 `hasPos` 后，对端若继续发同一 source tick 的修订包，主机端**永久** `hasPos=false` 且 freshness 卡在 `-99f` ⇒ 离场门恒 `veto:readings-missing:position` ⇒ **多人下行直接不可用**。
窗口证据：`[s1 … seq=156]` **25 次完全同 seq 且无坐标**、五类拒绝计数**全 0**（不是被拒，是被当作同源修订接受）、同 `seq=68` 出现带坐标与不带坐标两行（`hasPos` 在其间翻转过）。

## R22 快照行只能判状态，不能判频次
**「同一读数出现 N 次」在证据里只算 1 次，除非能证明 N 次来自 N 个独立事件。**
诊断行必须声明它是「**逐事件打印**」还是「**定时快照**」；否则其重复次数不构成样本量 —— 台账里出现的任何「25 次」「29 条」只是**打印次数**，不是事件次数。

**实例（本轮第五次同族误判）**：`src/EtgMultiplayerMod.cs` 的 `TickLog(float dt)` 是**定时快照**（`logAccumulator -= dt; if (logAccumulator > 0f) return; logAccumulator = cfgLogInterval.Value;`）⇒ 25 条 `[s1 … seq=156]` 是**同一个事实打印 25 次（n=1）**，不是 25 个独立样本。

**要判「有没有发生 N 次」必须用逐事件计数**（如 `poseTx` / `poseRx` / `drop:<reason>`），不能用快照行取差。

## R24 编译前置必须绑在合并门上
**任何触碰 `tests/*.cs` 或 `src/**` 的批次，合并前必须有一次该树的 `-CompileOnly` / `-BuildOnly` 绿读数，写进送签六项；缺失即拒签、拒合。**
理由：`tests/*.cs` 属于探针编译源集，它编译不过 ⇒ **所有窗口都开不了**；而它没有被任何门拦下，因为**门是「跑的人跑」而不是「合的人核」**。

**附则**：`-CompileOnly` 失败时失败码必须写 `COMPILE_FAILED(<文件:行> <CSxxxx>)`，**不许只写 `COMPILE_FAILED`**。

## R25 编译/门读数必须自带「被测对象在范围内」的证明
**任何编译/门读数，必须自带「被测对象在范围内」的证明 —— 给出命令行实参，或源清单中出现该文件名；仅有计数（`sources=N` / `checks=N` / `warnings=N`）不构成范围证明。**
**与 R23 的分工**：**R23 管「断言还连不连得上被测对象」，R25 管「这次运行还含不含被测对象」** —— 一个测断言活性，一个测执行覆盖面。

**附则一**：凡是「与基线一致」的声明，必须写全 **`src` 树哈希 + run 目录 + 命令行**，否则只是两个数字相等。
**附则三（最强的范围证明）**：凡争议「编译/检查读数是否覆盖被改文件」，优先找**同一命令的「先红后绿」**（同集、同参、同树、改前改后）—— 它比任何清单都硬，也免去让人自证清单的来回。

**附则二**：三态标记优先于布尔标记 —— 例 `fixtureIncluded` 的 `false` 既可能「没传开关」也可能「路径不对」，必须拆成 `not-requested` / `requested-and-compiled` / `requested-but-missing`，且**`requested-but-missing` 直接失败**；读数行同时打印 `touchedInSourceSet=True/False`。

## R23 断言活性体检
**每条门做一次「期望值反向负控」：把期望改成不可能出现的值，确认门变红，再改回。**
用于暴露三类空转：

| 类型 | 症状 | 实例 |
| --- | --- | --- |
| **死变异** | 期望 token 永不打印 | `wire-accepts-tail` 期望 `FAIL exact wire length 74`，而尺寸数组 `{0,24,32,56,70,86,88,100}` + wire 87 ⇒ 74 永不出现 |
| **死 wiring** | 钉死常量已过期 | 钉 `Revision = 120`，而基线 `a6fb50e5:563` 已是 `139` ⇒ 基线就必红 |
| **死分母** | 断言数不随被测集合变 | `fieldChecks=3` 曾漏计 4 处 `throw` |

**与 R20/R22 的分工**：R20 管「名字/断言的范围」，R22 管「重复是否构成样本」，**R23 管「断言是否还连着被测对象」**。

### 附则一：删改行必须逐条交代
只写 `+30/-5` 而不说明删了哪五行，直接扣 —— **删改判定行是最难事后发现的一类**；`-` 侧出现判定表达式/赋值时必须逐条列出。

### 附则二：post-hoc 签章必须标 `post-hoc`
post-hoc 只能确认「**进 main 的字节 = 核过的字节**」（blob 相等），**不能确认「合入前候选 = 核过的候选」**（中间经 rebase/合并无签名链）⇒ **不与正常签章并列**。

### 附则三：两个方向都要变异
只测「多打」不测「少打」等于只测一半 —— 例：日志去重要同时有 `always-log`（⇒ 必红）与 `never-log`（⇒ **也必须红**）两个变异。

### 水位类字段必须带作用域
`seq=` 这类水位字段**必须带「谁的、哪条流」的限定**才能比较；同一名字在不同 slot 上语义不同 ⇒ **token 名字没限定作用域就等于两个不同的量**（R20 的另一面）。
实例：B 的 `[s0 …]` 是「B 收到的**主机姿态**」水位，A 的 `[s1 …]` 是「A 收到的**客机姿态**」水位 —— 两个数**不可相减**。

### EOL 不随批改基线
若某批只是新增字段却把整文件换行尾（CRLF → LF），**恢复 CRLF 让 diff 只剩语义行**。
理由：**改 EOL 基线会让 `git blame` 失效**，而 blame 是追查「这行是谁为什么改的」的唯一手段。省下的 30 秒会变成以后每次追查多花的 10 分钟。
（判据仍按 R14 用字节计数，EOL 不进签，但**不许悄悄改基线**。）

## R17 重跑三分法 + 窗口必须回执代码身份
改了哪一层，就跑到哪一层，**不许写笼统的「按口径无需重跑」**：
1. 改 `src/**` ⇒ **必跑 `-BuildOnly`**（报 `errors=` / `warnings=` + 产品路径基线）；
2. 改 C# 夹具/探针（`tests/*.cs`）⇒ **必跑 `-CompileOnly`**（报 `warnings=` + `SOURCES=`）；
3. **只改 `.ps1` 门脚本** ⇒ **只跑该门**（报文写「仅改门脚本，已跑该门 X」）；
4. 跨类按**最高要求**（`src` + 夹具 ⇒ 两条都跑）。

**窗口必须回执代码身份**：`git rev-parse <rev>:src`（`HEAD_src=`）+ 已签 patch sha8；
并保存那次 `COMPILE_ONLY_SOURCES` 清单（或 `SOURCES=` 数值 + 清单 sha）。
没有清单，「窗口 warnings 与探针基线差多少」只能永远写「未归因」。

**身份不可跨基线拼接**：`src` 树变化前后跑出的窗口读数**不是同一产品**，不得拼同比；
`src` 树一变，必须重新基线化（新 `src` 树 + 新 canonical patch + 新 `-BuildOnly` 读数）。

## R15 附则：warnings 基线必须按路径 + 源码集绑定
报 `warnings=` 时必须同时给 **路径 + 基线 + 源码集**，例如
`warnings=147 baseline=147(probe@077deb18, SOURCES=133) 未增`。
只有一个「72」的基线，会在路径切换时把一个恒定数字读成回归（产品路径 72 全在 `src/**`；探针路径 147 全在 `tests/**`）。

## R10 wrapper 必须透传夹具声明的每个有运行时效果的键（且正负控成对）
`wrapper` 必须显式透传 `fixture.json` 中**有运行时效果**的每一个键：`seed` / `pinBossRoom` / `host&client save dirs`。

**证明方式必须正负控成对**：
- **正控** = 用夹具声明的期望值 ⇒ 必须通过（`seedBaseline=matches`、不抛 `INVALID`）
- **负控** = 改值 ⇒ 必须红（如 `-Seed 4` ⇒ `INVALID(fixture:seed-baseline-diverged)`）

只写负控只能证明「错的时候拦得住」，**不能证明「对的时候过得去」**。

反例（历史，两次都烧掉一整窗）：
- GO-89 第一窗：highpriest wrapper 没有 `-HostSaveDirectory`/`-ClientSaveDirectory` ⇒ `saveIsolation` 永远 `unobserved`
- GO-82b 第一窗：beholster wrapper 的 `$arguments` 无 `Seed` 键、全文无 `$arguments.Seed = …` ⇒ 夹具声明 `seed=3` 却实跑默认 `892748981`，`INVALID(fixture:seed-baseline-diverged)`；`-Seed 4` 负控一直存在，但 `-Seed 3` 从未被证明能过，缺口因此长期未暴露。

## R11 窗口因夹具能力缺口失败 ⇒ 记夹具缺陷
形态写 `BLOCKED(fixture:<原因>)`，并明确写「**本窗未产生任何产品读数**」。
**不许记成产品问题，也不许只写「窗口失败」** —— 否则统计「窗口有效率」时无法区分「产品不行」与「我们的尺子没接上」。

## R12 「字样出现」不等于「判据成立」
判据必须看**数值与请求是否对应**，不看字段名是否出现。
反例：GO-82b 里 `seedBaseline=matches` 字样确实打印了，但那是 runner 默认 seed 的基线，与夹具请求的 `seed=3` 无关 ⇒ 判为**实质未过**。

## R13 观察 ≠ 判据（窗后收单必须两段式）
「观测到某相位 / 某字段」与「该相位 / 该行为合格」是两件事，收单必须分开写。

反例：GO-92 收据 `n5=observed` 只证明「退场相位走过且字段可读」；
复原是否合格必须逐值判读 `ambientRestoredDelta`、`hostRetired`/`clientRetired`、`fade==1`、
`ambientLight` 回到窗口前值 ±0.02、无残留 staging。

规则：
- 只有观测值 ⇒ 只能写「已观测到 X，判据待判读」
- 观测值 + 逐值判读都成立 ⇒ 才允许写「X 通过」

## R14 换行符判定必须用字节计数（不得用 awk）
用 `awk '/\r/'` 数 CR 行是**错的**：POSIX/mawk 把 `\r` 当**字面字母 r**，结果恒为 0。

正确命令：
```
git cat-file blob <rev>:<path> | tr -cd '\r' | wc -c     # CR 字节数
git cat-file blob <rev>:<path> | wc -l                    # 行数
```

**写结论时必须同时给分母**：`CR_bytes=<n> / lines=<m>` —— CRLF 文件的 CR 字节数应≈行数，
只给一个数看不出「308 与 324 谁对、谁是被加的 16 行」。

**EOL 判定不进签章判据**，只进叙事与 R14 自检；签章永远只看 `-- src tests` 的 canonical 与 `src` 树。
理由：EOL 一旦被当成判据，就会出现「为了好看去改换行符」的动机 —— 而那正是制造全文件重写的路径。

反例（历史）：minos 用 awk 数出「CR_lines=0 ⇒ 仓库皆 LF」，据此质疑 #77 的 CRLF 叙事；
改用 `tr` 复算后 `main` 该文件 CR=308/308 行、lane HEAD CR=324/324 行 ⇒ **#77 是对的、工具是错的**。




