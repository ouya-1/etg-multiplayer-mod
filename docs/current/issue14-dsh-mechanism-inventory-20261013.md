# #14 机制候选分母与覆盖空洞（DSH 实施 · 2026-10-13）

- 任务：I8 / `task_0c32621c8b46` / dispatch `ctx_3d38661b7f6a`，起点 HEAD `005653263acfdfdea3e3a048025ad4fbc6a508f7`。
- 范围：新增 `tools/inventory_sync_mechanisms.ps1`、`tests/test_inventory_sync_mechanisms.ps1`、
  `tests/fixtures/sync-mechanism-inventory-20261013/`（合成夹具）与本文件；产品源码与其它 worker 的模块**只读**。
- **本文不是完成率，也不是验收结论**：`partial=true`、`denominatorKnown=false`、`notCompletion=true`
  是工具输出的一部分，任何引用本文件的结论都必须带上这三项。

> **§1–§10 是 I8 轮的历史记录（不改写、不美化）。主审在 I9 派发里指出其中五处结论过强或分类错误，
> 已在 §11 逐条更正并给出 v2 的真实数字与负控；引用本文件时必须同时读 §11。**
> 具体更正包括：删除 20.6% / 79.4% 的「覆盖率」说法（改为纯入口文件交集，明确非覆盖）；
> 不再把三组状态机称作「产品覆盖空洞」（改为目录模型盲区 `SURFACE_ONLY_UNMODELED_SEMANTICS`）；
> 不再用「名字存在」当原生绑定（改为精确类型/签名/token 身份 + 继承链）；wire 同名跨类按声明类型限定；
> 「IMPLEMENTED」这一会误导的静态状态已从输出合同中移除。

## 1. 结论（先说清楚能证明什么、不能证明什么）

1. **能证明**：以当前产品源码（301 个 `.cs`，Roslyn 语法级解析 814,945 节点）与当前
   `Assembly-CSharp.dll`（7,888,896 字节，Cecil 只读元数据 6,453 类型 / 40,506 方法）为源绑定，
   可以稳定枚举出 **792 个机制候选条目**，并按稳定的机制键（入口/来源/所有者/资源语义）去重、
   记录证据行与不确定性。
2. **能证明**：既有 8 组 × 29 行验收矩阵**只覆盖了 16 个入口文件 / 163 个候选条目**
   （20.6%），其余 **629 个候选条目（79.4%）落在矩阵入口文件之外**——所以「8 组 + 29 行」
   是代表性矩阵，**不能当作全部玩家可见机制的分母**。
3. **能证明**：8 组里 `clock-and-budget` / `lease-aware-visual` / `recovery-namespace`
   三组**没有任何一个五族机制键命中**（`keyedMechanisms=0`），只有 108 条目里的
   10 / 5 / 7 条「已声明表面但未编目」的 claim。也就是说这三组的矩阵行**目前没有可解释的候选目录**，
   属于必须补的覆盖空洞。
4. **不能证明**：不能把这些数字当作「实现了多少 / 缺多少」。`UNKNOWN=134` 条、`295` 条
   不确定性记录、运行时 item 数据库、Unity 资产目录、动态反射注册、序列化资产与条件变体
   **一律不猜**；`MISSING_CALLSITE`/`MISSING_CASE` 只说明静态证据里没有命中，不等于产品没有功能。
5. **待调查（源绑定，不是断言的 bug）**：3 个注册/补丁目标在**当前** `Assembly-CSharp.dll`
   元数据里不存在（§5.1），1 个消息常量名在 4 个规则类里重名且取值互不相同（§5.2）。

## 2. 复用与「不另造竞争进度」

| 既有资产（只读） | 身份 | 本任务的用法 |
| --- | --- | --- |
| `tools/audit_player_visible_sync.ps1` | 57,632 字节 / `6E9D1354…`（上一轮已核） | 不重写、不接管；只复用其已同步的矩阵与身份思路 |
| `docs/current/issue14-sync-acceptance-matrix-20261012.md` | 62,101 字节 / `6B14C2DCD991EE8482B3D1207D3BA4AD94BFAE3DA9B4DFE66155FC6841345B11` | 作为**交叉检查输入**（8 组 / 29 行 / 16 入口文件），不当分母 |
| `tools/extract_product_members.ps1`、`tools/sync_inventory/*` | 未改动 | 本工具**不**驱动 `sync_inventory.py`（需要本地运行 + python）；Roslyn/Cecil 就地复用，不做第三份实现 |
| 冻结矩阵的 `entry`/`group` 字段 | 未改动 | 只解析这两个字段做覆盖交叉检查 |

没有新增「竞争进度文件」、没有复制旧实现、没有改动任何既有工具或状态台账。

## 3. 方法：机制键、族与不确定性规则

**解析泵**：Roslyn（语法，不执行、不反编译）+ Mono.Cecil（原生程序集只读元数据，不执行 IL）。
一次运行输出一个 JSON 目录（`-OutputPath`，`CreateNew` 写，拒绝覆盖）。

**机制键（去重规则）**：`<族>:<稳定标识>`，同键合并证据、**不同状态记 `statusConflicts`**
（不静默取一个状态）。

| 族 | 键形态 | 判定依据 |
| --- | --- | --- |
| hook | `hook:InstallXHooks` | 安装器声明 + 调用点；无调用点 → `MISSING_CALLSITE`；产品既有 `// try { Install…(` 标记 → `DISABLED_BY_DESIGN` |
| hooktarget | `hooktarget:<Type>.<Method>` | `harmony.Patch(...)` / 大写接收者 `Type.Register…()`；目标名非字面量 → `UNKNOWN` |
| wire | `wire:<MsgName>`（同名多类型时 `wire:<Type>.<MsgName>`） | 消息常量 + `case` 标签（按叶名匹配限定标签）；handler/validator/两者皆无分别记 `IMPLEMENTED`/`VALIDATOR_ONLY`/`MISSING_CASE`；别名只解析**唯一**字面量，跨类歧义保持 `unresolved` |
| profile | `profile:active-item:<n>` | `ActiveProfile*` 常量族 + 编号缺口记 UNKNOWN |
| register / ownercall | `register:RegisterX` / `ownercall:<M>@<file>:<line>` | 声明与使用；接收者小写=实例/拥有者适配（`OBSERVED`），大写=原生候选 |
| claim | `claim:<file>.<Method>` | 矩阵组入口文件里机制形态的方法声明 → `UNCATALOGUED`（**待调查**，既不是实现也不是缺失） |

**不确定性（必须留在目录里）**：动态补丁目标、无调用点的安装器、无 case 的消息、
形状校验器专属消息、别名不可解析、原生元数据不可读、矩阵 group 无法解析等，
逐条写入 `unknownEntries`（含 reason + 源位置）。`-Strict` 下：任何 `failures` 非空、
输入 SHA 与声明不符、矩阵缺失/组数不足，都会让退出码非 0。

## 4. I8 候选目录快照（历史；原标题「真实分母快照」与 `denominatorKnown=false` 冲突，见 §11.2 更正）

工具：`-SourceDirectory src -AssemblyPath ..\EtG_Data\Managed\Assembly-CSharp.dll -MatrixPath docs/current/issue14-sync-acceptance-matrix-20261012.md -Strict`，
`EXIT=0`。目录 511,235 字节 / `F39028F770DE65C2BBBB5783414535868FD23317A11AE1E25A3080DB4C1ED4CC`（原始 JSON 在 Temp，只有轻量摘要留在 `local/`，见 §8）。

```
PARSED files=301 nodes=814945 methods=5232 fields=10329 cases=410 invocations=30172 patches=270
MECHANISMS mode=current-product hooks=81 hooktargets=245 wire=154 profiles=11 registers=19 \
  nativeChecked=111 nativeBound=108 nativeMissing=3 unknown=295 groups=8 omissions=0
STATUS partial=True denominatorKnown=False notCompletion=True failures=0
```

**候选条目构成（合计 792）**：hooks 81、hooktargets 245、wire 消息 154、wire 声明 154、
profiles 11、registers 19、ownercalls 20、claims（未编目表面）108。

**状态分布（合计 792）**：

| 状态 | 数量 | 含义 |
| --- | --- | --- |
| `IMPLEMENTED` | 254 | 有调用点/case 的静态实现证据 |
| `BOUND_NATIVE` | 108 | 目标符号在当前原生元数据中存在 |
| `NOT_FOUND_IN_METADATA` | 3 | 目标符号**不在**当前原生元数据（§5.1） |
| `OBSERVED` | 174 | 声明/实例调用等观察到的表面，不做实现判定 |
| `UNCATALOGUED` | 108 | 矩阵组入口的已声明表面，**待编目** |
| `UNKNOWN` | 134 | 动态/不可静态解析 |
| `MISSING_CASE` | 9 | 消息常量存在但没有任何 case |
| `MISSING_USE` | 1 | 注册声明无人调用 |
| `DISABLED_BY_DESIGN` | 1 | 产品注释标记为设计停用 |

**8 组覆盖交叉检查（矩阵行数来自冻结矩阵）**：

| 组 | 矩阵行 | 入口文件 | 五族命中 | claim（待编目） |
| --- | --- | --- | --- | --- |
| authority-events | 4 | 2 | 19 | 29 |
| clock-and-budget | 2 | 2 | **0** | 10 |
| floor-readiness | 3 | 2 | 7 | 7 |
| goop-authority | 4 | 2 | 19 | 22 |
| lease-aware-visual | 3 | 2 | **0** | 5 |
| owned-presentation | 7 | 3 | 11 | 36 |
| recovery-namespace | 3 | 2 | **0** | 7 |
| transaction-result | 3 | 2 | 3 | 15 |

`omissions=0`：每一组都至少有一个可解释条目（五族命中或 claim）。**反例见 §6 的
`orphan-fixture-group` 控制**——遗漏检测不是空集 PASS。

**矩阵覆盖面（本轮最重要的分母结论）**：

```
insideMatrixEntryFiles = 163    （20.6%）
outsideMatrixEntryFiles = 629   （79.4%）
outsideByKind: hook=75 hooktarget=226 ownercall=20 profile=11 register=19 wire=139 wire-declaration=139
矩阵之外最集中的入口文件：ActiveEffects=32 Mod=30 Pickups=28 Environment=26 Currency=22 GoopWire=14 FoyerLobby=14 WorldLoot=13
```

## 5. 缺口 / 缺验收 / 待调查（源绑定）

### 5.1 补丁/注册目标不在当前原生元数据（3 条，`NOT_FOUND_IN_METADATA`）

| 键 | 源绑定 | 说明 |
| --- | --- | --- |
| `hooktarget:TalkDoerLite.SendPlaymakerEvent` | `src/EtgMultiplayerNpcTalkAdmission.cs` | 目标方法名**不在**当前 `Assembly-CSharp.dll` 元数据里。若这是 Harmony 目标，补丁会静默不生效——**待调查**，需要按人读源码确认是改名、被裁剪还是工具解析偏差 |
| `hooktarget:Instance.RegisterOverlappingGhostCollisionExceptions` | `src/EtgMultiplayerPedestal.cs` | 接收者 `Instance` 是静态实例属性而非类型，属工具分类偏差（应为 ownercall）——**工具限制**，已在 §9 记明 |
| `hooktarget:Instance.RegisterDeathSummaryPage` | `src/EtgMultiplayerDeathSummary.cs` | 同上 |

`nativeChecked=111 = 108 BOUND + 3 NOT_FOUND`，即**每一个原生候选都被检查过并给出结论**，
没有被隐藏的「未检查」条目。

### 5.2 同名消息常量跨类异值（1 条重名记录，`AMBIGUOUS_SOURCE=0`）

```
MsgState is declared in CompanionsWire,JammedRules,LordOfTheJammedRules,ShrineRules with values 145,147,151,158
```

四个规则类各自声明 `MsgState` 且取值不同（`0x91/0x93/0x97/0x9E`）。当前产品里**没有**
非限定 `case MsgState:`（`AMBIGUOUS_SOURCE=0`），所以现在不是缺陷；但它是重构陷阱：
任何把 switch 改成非限定标签的改动都会静默改变消息映射。**列为待调查/风险**，不是 bug 断言。

### 5.3 三组无五族机制键（覆盖空洞，给后续任务的具体输入）

`clock-and-budget` / `lease-aware-visual` / `recovery-namespace` 三组的矩阵行没有任何
hook/hooktarget/wire/profile/register 命中。可解释的原因：这三组的入口是
**状态机/时间预算/租约**形态的方法（如 `Apply…/Settle…/Reconcile…/Commit…`），
不落在现有五族里。后续任务应当**新增机制族**（例如 `state:<File>.<Method>` 族的进入/退出/取消语义），
而不是把它们的矩阵行改成「无实现」。

### 5.4 108 条 claim 未编目 + 295 条 UNKNOWN

`claims` 是「矩阵组入口文件里机制形态的方法声明」，全部标 `UNCATALOGUED`；
`unknownEntries` 295 条按原因分类（动态补丁目标最多，例如
`src/EtgMultiplayerActiveEffects.cs:355/366/374` 的 `strike/circle/line` 动态目标）。
两者都是**待调查输入**，不得计入实现，也不得计入缺失。

## 6. 正负控与自查（真实命令与真实输出）

```
& C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe -NoProfile \
  -File tests/test_inventory_sync_mechanisms.ps1 -Label main2
```

```
PASS real-product-run-exit-zero / real-product-schema-and-honesty-flags /
     real-product-denominator-baseline / real-product-mechanism-entries-are-bound /
     real-product-native-misses-are-listed-not-hidden / real-product-output-path-is-write-once
PASS synthetic-model-exit-zero / synthetic-expected-keys-and-missing-key /
     synthetic-status-matrix-controls / synthetic-alias-resolution-and-ambiguity /
     synthetic-dynamic-entry-stays-unknown / synthetic-omission-detector-fires-on-orphan-group
PASS negative-missing-matrix-input-fails / negative-wrong-sha-fails
SYNC-MECHANISM-INVENTORY checks=14 failures=0 status=PASS
CLEANUP removed=True attempted=True bytesBefore=588748 filesBefore=6 bytesAfter=0 residual=0
```

**正控**：真实产品跑通且 `failures=0`、目录 schema/诚实标志齐全、`parsedFiles>200`、
`mechanisms>300`、`hooks>20`、`nativeChecked>50`、8 组全覆盖、条目全部带源绑定且键唯一；
合成模型给出**逐键状态表**（`hook:InstallFixtureHooks=IMPLEMENTED`、
`hook:InstallUnusedHooks=MISSING_CALLSITE`、`hook:InstallFixtureDisabledHooks=DISABLED_BY_DESIGN`、
`hooktarget:FixtureNative.BoundMethod=BOUND_NATIVE`、
`hooktarget:FixtureNative.AbsentMethodFromFixtureAssembly=NOT_FOUND_IN_METADATA`、
`hooktarget:dynamic:…=UNKNOWN`、`wire:MsgFixtureGamma=MISSING_CASE`、
`wire:MsgFixtureDelta=VALIDATOR_ONLY`、`register:RegisterFixtureAdapters=MISSING_USE`、
`profile:active-item:1=IMPLEMENTED`）。

**负控（每条都必须真的失败）**：

| 控制 | 构造 | 断言 |
| --- | --- | --- |
| 缺输入 | 指向不存在的矩阵 | 退出码非 0 且 `MATRIX_MISSING` |
| 错 SHA | 矩阵 + `-MatrixExpectSha 000…0` | 退出码非 0 且 `MATRIX_SHA_MISMATCH` |
| 重复键 | 同名 `MsgFixtureAlpha` 在两类取值 0x40/0x99 + 非限定 case | `AMBIGUOUS_SOURCE` 命中 + `nameReuse` 记录，**不静默取一个值** |
| 别名歧义 | 别名指向同名异值目标 | 资源值保持 `unresolved`，不猜 |
| 动态入口 | `AccessTools.Method(..., DynamicTargetName)` | 状态 `UNKNOWN` + unknown 记录说明 |
| 遗漏组 | 矩阵里 `orphan-fixture-group` 入口文件不存在 | `omissions` 恰好 1 条且点名该组 |
| 覆盖写 | 同一 `-OutputPath` 跑第二次 | 第二次失败且第一次目录字节不变 |

**runner 自身控制（`-SafetySelfTest`，6 项全 PASS）**：已存在输出根被拒且内容原样存活、
nonce 不匹配时清理被拒、结果文件一次写不得覆盖、读回校验能发现状态不一致、
活跃文件句柄下清理拒绝并记录字节、句柄释放后可回收（`bytesBefore≥bytesAfter`）。

**诚实记录的失败**：首次主跑曾 `checks=14 failures=2`，两条都因 runner 断言里
`[int]$x.PSObject.Properties.Count` 触发的 PowerShell 类型错误（非产品缺口）；
修正为 `@(...).Count` 后复跑 14/14。失败与修正都留在 `local/` 的两份 result 里。

## 7. 身份（SHA256）

| 物件 | 字节 | SHA256 |
| --- | --- | --- |
| `tools/inventory_sync_mechanisms.ps1` | 34,304 | `BBEBDCBEC7AE54C917D28D5496F803207A607FD65E2BBB30ED4F483BFC3CE3D9` |
| `tests/test_inventory_sync_mechanisms.ps1` | 30,349 | `1CF058A5F4125823844F26B5955F15EF888F84F6A07841CF59C18EE5FB5A4C13` |
| `tests/fixtures/…/expected.json` | 651 | `7223C8EF544C1E1AC01CDF670B12B2C62EF23D210D56C59CC7275784331D44F2` |
| `tests/fixtures/…/matrix.json` | 1,163 | `5F3894F2267B5E4C69D46801603026FC6288DEE10BFA39355A93973CA6D57BB2` |
| `tests/fixtures/…/model/FixturePlugin.cs` | 2,460 | `2434A84DAD651D9735F2994A43C62FD7E0208C4BD897E8046A26FA1E898E6A9D` |
| `tests/fixtures/…/model/FixtureWire.cs` | 512 | `976E20FE0F150C42636A5DBB2EFBF2E778BB18C27D6F761566583B906B6865DF` |
| `tests/fixtures/…/model/FixtureNativeHooks.cs` | 1,669 | `AB19D29A32C885F0A5D360BBB1208FA1823C1AE91747512948BC3A813D28216F` |
| `tests/fixtures/…/native/FixtureNative.cs` | 543 | `171AF84D2740EDDF3032626007E4C02112EBD2B700915F749522C1B830208D56` |
| 冻结矩阵（只读输入） | 62,101 | `6B14C2DCD991EE8482B3D1207D3BA4AD94BFAE3DA9B4DFE66155FC6841345B11` |
| `EtG_Data/Managed/Assembly-CSharp.dll`（只读元数据） | 7,888,896 | `C6C0ECA9747651BBE3EEACEAB5E9F391C89E2A7DFB22A0D20F7034A42A9845C3` |
| `csc.exe`（合成夹具私有编译） | 2,569,832 | `46809206887326D2D24DB1EFF1F3064DE972C3451ABE766B49111450A5E08E00` |

本轮没有复制原生程序集、反编译代码或大型审计库进仓库；原生身份只保留 hash/元数据统计。

## 8. 清理（真实数字）

- 每轮都在 `%TEMP%` 下用**全新 GUID 根**（`etgm-issue14-mech-*` / `etgm-issue14-digest-*`），
  根内 `round-owner.json`（runId/nonce）归属校验，清理前核绝对路径、祖先重解析点、
  活跃进程引用，逐轮 `finally` 自清；本轮结束 `%TEMP%` 下 `etgm-issue14-*` 根 **0 个**。
- 运行期根（主跑一次 588,748 字节 / 6 文件；摘要跑一次 511,235 字节 / 1 文件）→ 0 字节。
- `local/issue14-mechanism-inventory-20261013/` 只留**轻量结果**（合计 61,087 字节 / 5 文件）：
  - `result-20261013-054739-480-711b873f.json`（自检 6/6，`92AF7868…`）
  - `result-20261013-054750-477-8a144644.json`（首次主跑 2 FAIL 的真实记录，`77D08452…`）
  - `result-20261013-054832-471-93c120b8.json`（主跑 14/14，`B8A61EB6…`）
  - `digest-20261013-054932-050.json`（真实分母摘要 46,489 字节，`98EDE56F…`）
  - `result-20261013-055038-143-8b18c655.json`（用最终 runner SHA 复跑的自检 6/6，`F193C634…`）
- **没有**扫描、删除、搬移或补录任何旧 `Temp`/`local` 物件；没有调用 `prune_local.ps1` 处理旧物。

## 9. 未覆盖边界（必须随结论一起引用）

1. **运行时**：Unity/native/Wwise 方法体未执行，游戏未启动；item 数据库与 Unity 资产目录
   **离线不可得** → 相关机制一律 `UNKNOWN`，不假设实现或缺失。
2. **动态**：反射/运行时注册/条件编译变体无法静态枚举；动态补丁目标按 UNKNOWN 记录
   （真实产品 295 条，样例 `src/EtgMultiplayerActiveEffects.cs:355/366/374`）。
3. **分类偏差（已知）**：大写接收者 `Instance.Register…` 被当作原生候选（应为 ownercall），
   造成 §5.1 中 2 条 `NOT_FOUND_IN_METADATA` 属工具限制而非产品缺口。
4. **分母**：工具输出的是**静态可绑定的候选目录**，不是「全部玩家可见机制」的全集；
   792 也必须与 `partial/denominatorKnown=false/notCompletion` 一起引用。
5. **三组覆盖空洞**只用 claim（已声明表面）兜底，没有新增机制族；
   本文不宣称这三组「已覆盖」。

## 10. 给后续任务的输入（不是完成率）

1. 为 `clock-and-budget` / `lease-aware-visual` / `recovery-namespace` 补机制族键
   （状态机进入/退出/取消/租约语义），把 §4 表里的 `k0` 变成有源绑定的命中。
2. 按 §5.1 逐条核对 3 个 `NOT_FOUND_IN_METADATA`：`TalkDoerLite.SendPlaymakerEvent` 需
   按人读源码判断补丁是否静默失效；`Instance.*` 两条先修工具分类。
3. 把 108 条 `UNCATALOGUED` claim 收敛成机制键（或明确标为「非机制」），
   并把 295 条 UNKNOWN 按原因拆成可执行的调查项。
4. 以 629 条矩阵外候选为输入，挑真正影响玩家可见同步的族（hook=75 / hooktarget=226 /
   wire=139）建下一批验收行；不要在矩阵里直接写「无实现」。

## 11. I9 语义返工：精确身份、作用域解析、状态机盲区与真实合成负控（2026-10-13）

- 任务：I9 / `task_ae64e2d7bf1c` / dispatch `ctx_f469d08afc7e`，起点 HEAD `b23b663818a14e3a0ca98e343d09ff818cd50d40`。
- 只改：`tools/inventory_sync_mechanisms.ps1`、`tests/test_inventory_sync_mechanisms.ps1`、
  `tests/fixtures/sync-mechanism-inventory-20261013/`（含新增 `identity-assertions.json`）与本文件。
  产品源码、`docs/current/issue14-sync-acceptance-matrix-20261012.md`、其它 worker 文件**只读未改**。
- 主审未接受 I8 的「792/163 覆盖」结论（§1 第 1–3 条、§4 表），本节按五条意见逐条更正。

### 11.1 主审五条 → 实际处置

| # | 主审意见 | 处置（v2 输出合同里的可验证事实） |
|---|---|---|
| 1 | 只用 entry 文件名与候选文件相交就把同文件所有候选叫「覆盖」 | **删除 20.6% / 79.4% 说法**；`matrixFileIntersection` 只报「候选文件同时是矩阵 entry 文件」的数量并附 `note: … does NOT verify … not a coverage, completion or denominator ratio`；行级验证只认 `caseResolution`/`nativeIdentity` 这类精确证据，否则 `UNKNOWN` |
| 2 | 五族设计没覆盖纯恢复/时钟/租约状态机，`keyed=0` 被当成产品空洞 | 三组改为 `SURFACE_ONLY_UNMODELED_SEMANTICS` 并进 `modelGaps`（明确是**目录模型盲区**）；同组内记录真实状态表面键 `state:<Type>.<Method>`（真实产品 10/9/14 条），不再下「产品没入口」的结论 |
| 3 | 按接收者首字母大写当原生类型会误判 `Instance.Register`；只查当前类型方法会漏继承/重载/其它程序集 | 原生绑定改为「精确类型 + 方法 + 重载参数个数 + 元数据 token」，沿 `BaseType` 链解析（`depth`），类型不在供给元数据里记 `UNKNOWN` 而非 `NOT_FOUND`；`Instance.*` 这类接收者按 `ownercall` 记 `OBSERVED`（`unknown-receiver-registration` / `instance-registration`），**永不进原生绑定** |
| 4 | wire 同名跨类必须区分声明类型；不能靠 case 叶名全局匹配；`IMPLEMENTED` 不能从声明推出 | wire 键改为 `wire:<声明类型>.<常量名>`；case 解析顺序 = 外层类型 → `using static` → 同文件 → 编译单元唯一，否则 `CASE_UNRESOLVED` 并写出理由；状态全集去掉 `IMPLEMENTED`，改为 `HANDLER_CASE_PRESENT` / `VALIDATOR_CASE_PRESENT` / `DECLARED_ONLY` / `CASE_UNRESOLVED` / `CASE_WITHOUT_DECLARATION`，每条都带 `evidenceGrade`（syntax/metadata/semantic-unavailable）与 `why` |
| 5 | wire 154 与声明 154 是不是同一事实双计 | `dedup` 字段写明去重规则；**族之和 == 机制总数**（真实产品 81+241+154+11+19+24+97 = 627）由 runner 断言锁住；`wireDeclarations` 明确为观察面（facet），不是额外机制 |

### 11.2 v2 输出合同（锁住的字段）

- `schema=issue14-mechanism-catalog-v2`、`catalogIsNotDenominator=true`、`coverageClaim=none`、
  `partial=true`、`denominatorKnown=false`、`notCompletion=true`，
  `title='mechanism candidate catalogue (not a denominator, not a coverage measurement)'`。
- `statusCounts`（真实产品）：`HAS_CALLSITE=80` `UNKNOWN=134` `BOUND_NATIVE=106`
  `BOUND_NATIVE_INHERITED=1` `DISABLED_BY_DESIGN=1` `VALIDATOR_CASE_PRESENT=141`
  `DECLARED_ONLY=24` `HAS_USE=18` `MISSING_USE=1` `OBSERVED=24` `SURFACE_ONLY=97`（合计 627）。
- `groupCoverage.<group>`：`{matrixRows, entryFiles, entryFilesMissingFromSource, familyKeyed,
  stateSurface, status∈{FAMILY_BOUND_SURFACE, SURFACE_ONLY_UNMODELED_SEMANTICS, UNMODELED},
  note='counts are candidate-catalogue entries bound by file, not verified coverage…'}`。
- `modelGaps`：`clock-and-budget` / `lease-aware-visual` / `recovery-namespace`（各带真实入口类型与状态表面键）。
- `identityCheck`：逐条核对候选的精确身份（`assertions` / `failures`），合成模型 3 条断言必须全过。
- 硬失败（`-Strict` 下 exit 3）：`MATRIX_ENTRY_FILE_MISSING`（entry 文件不存在即 `UNMODELED`）、
  `MATRIX_SHA_MISMATCH`、`MATRIX_MISSING`、`NATIVE_IDENTITY_MISMATCH`、`STATUS_CONFLICT`、`SYNTAX_ERROR`、
  `EMPTY_SOURCE_SET`。

### 11.3 真实产品数字（v2，含对 I8 的更正）

- 解析：301 个 `.cs`、814,945 节点、5,232 方法、10,329 字段、410 个 `case`、30,172 次调用、270 处补丁、832 个类型。
- 候选：**627** 条（`hooks=81` `hooktargets=241` `wire=154` `profiles=11` `registers=19`
  `ownercalls=24` `stateSurfaces=97`；矩阵 entry 文件交集 = 137）。
- 原生：`checked=107` `bound=107` `missing=0` `unknown=0`，**107/107 都带 token 与声明类型**；
  其中 1 条走继承链：`hooktarget:TalkDoerLite.SendPlaymakerEvent` → `BOUND_NATIVE_INHERITED`，
  声明类型 `BraveBehaviour`，深度 1。
- **对 I8 的更正**：§5.1 的「3 条 `NOT_FOUND_IN_METADATA`」是错的——2 条是 `Instance.*` 接收者被误当原生类型
  （v2 记 `ownercall/OBSERVED`），1 条是漏查基类链（v2 记 `BOUND_NATIVE_INHERITED`）。**当前真实产品 0 条 NOT_FOUND**。
- `caseResolution` 未解析 = 0（真实产品）；wire 状态为静态证据等级，**不代表机制已实现**。

### 11.4 合成夹具的控制（主审点名的 5 项 + 2 项真实负控）

| 控制 | 夹具事实 | runner 断言 |
|---|---|---|
| 同文件未验证候选 | `hook:InstallFixtureNativeHooks` 与已验证候选同处 `model/FixtureNativeHooks.cs`（矩阵 entry 文件） | 仍为 `MISSING_CALLSITE`，`matrixFileIntersection` 只记交集且 `note` 否认覆盖 |
| 跨类同名不同 case | `FixturePlugin.MsgFixtureAlpha=0x40` vs `FixtureWire.MsgFixtureAlpha=0x99`；`case FixtureWire.MsgFixtureAlpha` 在另一个类里 | 两个机制键各自解析到**自己的声明类型**；限定写法允许 `caseOwner≠resolvedOwner`，但 `resolvedOwner` 必须真的声明该标签 |
| `Instance` 接收者 | `Instance.RegisterDeathSummaryPage()`（大写）与 `owner.RegisterEffect()`（小写） | 都记 `ownercall/OBSERVED`，`nativeIdentity` 必须为空，资源分别是 `unknown-receiver-registration` / `instance-registration` |
| 继承目标 | `FixtureNativeDerived.BaseOnlyMethod` 只声明在基类 `FixtureNativeBase` | `BOUND_NATIVE_INHERITED` + `resolvedType=…Derived` + `declaringType=…Base` + `depth≥1` |
| 纯状态机组 | `FixtureClockBudget` / `FixtureLeaseState` / `FixtureRecoveryStateSurface` 共 12 个状态表面 | 三组 `SURFACE_ONLY_UNMODELED_SEMANTICS` + 进 `modelGaps`，且 `familyKeyed=0`、`stateSurface≥1` |
| **新增负控 A** | 复制夹具并把 `matrix.json` 某行 entry 改成不存在的文件 | 工具 exit≠0，报 `MATRIX_ENTRY_FILE_MISSING`，该组变 `UNMODELED` |
| **新增负控 B** | 复制夹具并把 `identity-assertions.json` 的 `declaringType` 改错 | 工具 exit≠0，报 `NATIVE_IDENTITY_MISMATCH`（这条同时锁住「token/声明类型静默为空」这类回归） |

runner 自身的安全控（`-SafetySelfTest`，7 项全过）：已存在输出根拒绝、nonce 不符拒绝、
结果文件只写一次、结果读回核验能发现分歧、清理被占用时记 BLOCKED 且**根保留**、
释放后可回收且字节记账正确、**输入围栏能发现漂移且内容不变时稳定**。

### 11.5 真实命令与真实结果（离线、全新 GUID Temp 根）

```powershell
# 每次固定使用
C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe -NoProfile
# 主路径（真实产品 + 冻结矩阵 + 真实 Assembly-CSharp 元数据 + 合成正负控 + 输入围栏）
pwsh -NoProfile -File tests/test_inventory_sync_mechanisms.ps1 -Label i9main3
# 安全自检
pwsh -NoProfile -File tests/test_inventory_sync_mechanisms.ps1 -Label i9self -SafetySelfTest
```

- 主路径：`SYNC-MECHANISM-INVENTORY checks=20 failures=0 status=PASS`、`RUNNER_EXIT=0`；
  子进程 7 次真实调用（`Start-Process -WindowStyle Hidden -PassThru -Wait`，记 PID/exitCode：
  `13516→0`、`23976→1`（重复写同一 catalog 被拒）、`21548→0`、`21560→3`、`1464→3`、`30440→3`、`13776→3`）；
  输入围栏 `before == after`（13 个输入文件，`drift=0`）；
  `CLEANUP removed=True bytesBefore=912183 filesBefore=40 bytesAfter=0 residual=0`。
- 安全自检：`SYNC-MECHANISM-INVENTORY checks=7 failures=0 status=PASS`、`RUNNER_EXIT=0`；
  `CLEANUP removed=True bytesBefore=506 filesBefore=6 bytesAfter=0`。
- 迭代过程中的真实失败（保留，不美化）：本轮先出现 5 条断言失败——
  `real-product-mechanism-entries-are-bound`（`IMPLEMENTED` 已不存在 / dedup 文案）、
  `real-product-native-identities-are-complete`（241 个 hooktarget 中 134 条是「表达式非字面量目标、不能静态绑定」的
  `UNKNOWN`，不是被 check 的 107 条）、`synthetic-status-matrix-controls` 与
  `synthetic-native-identity-assertions-hold`（`Require-True ([string]…)` 传了字符串当 bool）、
  `synthetic-wire-scope-and-case-resolution`（限定跨类 case 的 `resolvedOwner` 本来就该不同于 `caseOwner`）；
  全部修的是**断言与工具语义的对齐**，未放宽工具阈值。

### 11.6 身份（SHA256）

| 文件 | 字节 | SHA256 |
|---|---|---|
| `tools/inventory_sync_mechanisms.ps1` | 51,515 | `59DA0232B9B09959FBC2482C18153D78BF78144DD818AC304921F38684980AC4` |
| `tests/test_inventory_sync_mechanisms.ps1` | 51,224 | `FF93DA6F4A3F3AC8AA82136A1E22FB512D286DB0ED0FD61D2EAC7D3AE49CB4D0` |
| `…/identity-assertions.json`（新增） | 1,102 | `6F4F86304FF3297E23C10D100047718F4FE7BF5DECEA294E7D06BCDF8E84AB08` |
| `…/expected.json` | 1,123 | `DFA13F37C6674B33A0D77327AAEC8C9AF348540FB55E4ACA503C8A3F026E8CE5` |
| `…/matrix.json` | 1,229 | `E4462FC6810B801332F679061B3FC31E902889BE837221F64ACCEF91885D2AAD` |
| `…/model/FixtureNativeHooks.cs` | 2,647 | `0C1D5CBF24951E4222F1BF4442C081F787C283F82541E480F3C4D5F57E72865B` |
| `…/model/FixturePlugin.cs` | 2,519 | `BB8EBB8933A32CDB6F6447D066EAD21E53E8CB2E421044FE90DA24E6B76BF09F` |
| `…/model/FixtureShared.cs` | 817 | `3D5CE29DFADE3A4DA0A914930DE23C7399E2F21D4B1E22C4339AAF786C005F7E` |
| `…/model/FixtureState.cs` | 1,047 | `AFE11EC9B89599A925023BC25807A3940012FBB9D13F8809306EE0ED7C8F85E1` |
| `…/model/FixtureWire.cs` | 471 | `509DF7A2DB7246BA21C46F51AEB46872CB555D82097AB8C32E2919FF96897D75` |
| `…/native/FixtureNative.cs` | 997 | `BA9A284230237770BD1FBE21C0EA46C57ABD1063EA4C4A16C8568F4941A351C8` |
| `docs/current/issue14-sync-acceptance-matrix-20261012.md`（只读） | 62,101 | `6B14C2DCD991EE8482B3D1207D3BA4AD94BFAE3DA9B4DFE66155FC6841345B11` |
| `..\EtG_Data\Managed\Assembly-CSharp.dll`（只读） | 7,888,896 | `C6C0ECA9747651BBE3EEACEAB5E9F391C89E2A7DFB22A0D20F7034A42A9845C3` |
| `csc.exe` | 2,569,832 | `46809206887326D2D24DB1EFF1F3064DE972C3451ABE766B49111450A5E08E00` |
| `local/…/result-20261013-062204-954-890aa233.json`（主路径） | 11,574 | `2455FC8B5A05A31BFDE1FC851CBF8605BA1290ACCF09693411DB8A5152678968` |
| `local/…/result-20261013-062259-604-ca2c0fd5.json`（自检） | 3,290 | `5D5D6C3D3D692F90A98FD821D138ACB75375974D5043C961D203155D5CF34122` |
| `local/…/result-20261013-062449-978-4a085dd5.json`（最终确认 · 主路径 20/0 PASS） | 11,573 | `C995A23418553520421A5B9DEA06A8DDB6D8A63A12696C65A8A2E515DBDBA928` |
| `local/…/result-20261013-062545-086-b0a50c15.json`（最终确认 · 自检 7/0 PASS） | 3,295 | `957D465C881DB1BF709C3102E2B11C17CFD67AEEE7E6560A3900700DC4E19E71` |

### 11.7 清理

- 每轮 `Remove-OwnedRoot` 自清：主路径 `912,183` 字节 / 40 文件 → 0；自检 `506` 字节 / 6 文件 → 0；
  `%TEMP%` 下 `etgm-issue14-*` 根计数 = **0**。
- 只保留轻量结果：`local/issue14-mechanism-inventory-20261013/` 共 **9 文件 / 100,374 字节**
  （I8 的 4 份 + I9 的 4 份 `result-*.json` 与 1 份 `digest-*.json`），全部 `CreateNew` 写入、不覆盖旧结果。

### 11.8 未覆盖边界（与 §9 一起读）

1. **仍是静态证据**：不执行 Unity/native/Wwise 方法体、不启动游戏、不部署；运行期注册、反射、
   Unity 资产与序列化数据一律 `UNKNOWN`，**绝不当缺失**。
2. **语义分辨率有限**：case/常量作用域按「外层类型 → using static → 同文件 → 唯一」四级解析，
   仍是 Roslyn 语法级近似，不是完整 C# 语义模型；无法判定的一律 `CASE_UNRESOLVED`/`UNKNOWN`。
3. **原生绑定只对供给的程序集**：只解析传进来的 `Assembly-CSharp.dll`（本次只查了直接基类链），
   其它参考程序集未提供 → 相关目标保持 `UNKNOWN`，不写 `NOT_FOUND`。
4. **三组状态机**只记录了已声明表面（`state:` 键）与所在文件/行，**没有**状态机的进入/退出/取消/租约语义族；
   这是目录模型盲区，不是产品缺口的证明。
5. **不是分母**：627 只是「当前源码 + 当前元数据下可静态枚举的候选」，`denominatorKnown=false`；
   任何比例（包括 137/627 的交集）都不得当作覆盖率或完成率。

### 11.9 下一批真产品缺口（源绑定，供主审派活）

1. **wire 处理器缺 case（真实产品 `DECLARED_ONLY=24`）**：24 个消息常量有声明但没有解析到任何
   handler/validator case，逐条核对是真缺口还是「处理在别处（反射/表驱动）」。
2. **注册入口无使用点（`MISSING_USE=1`、`MISSING_CALLSITE=80` 中的产品侧子集）**：
   `register:` 家族里 1 条声明了适配器注册但没有任何使用点，需要人工确认是否死代码。
3. **`ownercall` 24 条未建模语义**：真实产品有 24 条「接收者式注册」只记了 `OBSERVED`，
   需要为耐用/一次性的注册语义建族键，否则它们永远停在目录层。
4. **`stateSurfaces=97` 未进入机制族**：三组状态机 + 其它组共有 97 条状态表面键，
   下一批验收行应从这里挑「进入/退出/取消/重放」语义，而不是继续按文件名配对。
5. **wire 154 条**需要按「发送方/接收方」拆出可解释的机制键，当前只按声明常量计数。

---

## 12. I10 返工：精确身份、真红控与 runner 硬修（2026-10-13）

本轮只动四个自有件：`tools/inventory_sync_mechanisms.ps1`、`tests/test_inventory_sync_mechanisms.ps1`、
`tests/fixtures/sync-mechanism-inventory-20261013/`、本文件。产品源码、已接受矩阵、其它 runner、
`docs/current` 台账均未改动。起点 HEAD `eeb7292f131f347cdab773cde39c567a80b43726`。

### 12.1 主审 0B 反例的逐条处置

| 主审反例（I9 工具 `59DA0232…`） | I10 处置 |
| --- | --- |
| 同 arity 双 overload 被 `@($match)[0]` 直接 `BOUND_NATIVE` | 每个调用点独立解析；聚合时同 arity 多候选或不同调用点绑定不同元数据方法 → `AMBIGUOUS_OVERLOADS`，**不绑定、无 token、保留候选** |
| `WrongNamespace.Native` 被叶名/后缀回退绑到 `Example.Native` | 类型解析**只做全名精确匹配**，找不到 → `UNKNOWN`（原因 `no exact name match`），叶名/后缀回退已删除 |
| 参数只存 `Count` | `nativeIdentity.parameterTypes` 存完整参数类型全名 + `parameterCount`；每个调用点也有 `typeArrayMode/typeArray/typeArrayText` |
| 动态/泛型/flags 未证明 | 泛型方法且无类型实参 → `UNKNOWN`；动态或非字面量 → 保持 `UNKNOWN` 并写明原因；绑定条目附 `isStatic/isVirtual/isAbstract/isPublic/hasBody/genericArity/depth` |
| 引用程序集身份写成主程序集 `assemblyInfo.sha256` | 每个方法记录**自己所属程序集**的 `assemblySha256` + `assemblyMvid`；夹具新增只在第二个程序集存在的类型，绑定 SHA/MVID 必须等于引用程序集自身（见 §12.3） |

### 12.2 真红控：同一份夹具字节上的旧算法探针

`legacy-algorithm-misbinds-where-v3-refuses` 在 runner 内复刻上一版算法（后缀/叶名匹配 + 同 arity
取第一个，工具 blob `59DA0232B9B09959FBC2482C18153D78BF78144DD818AC304921F38684980AC4`），
对同一批夹具原生程序集给出如下对照（`local/…/result-20261013-070609-569-c2bec624.json` 内
`cases[legacy-algorithm-probe]` 逐项可核）：

| 输入 | 旧算法（红） | v3（绿） |
| --- | --- | --- |
| `WrongNamespace.Native.Ambiguous` | `BOUND_NATIVE`，规则 `leaf/suffix fallback`，落到 `Example.Native` | `UNKNOWN`（不回退叶名） |
| `Example.Native.Ambiguous` | `BOUND_NATIVE`，2 个候选里取第一个 | `AMBIGUOUS_OVERLOADS` |
| `Example.Wilson.Hidden` | `BOUND_NATIVE`，派生类优先 | `AMBIGUOUS_HIDING` |
| `Example.Cross.Alpha` | `BOUND_NATIVE`，取第一个程序集 | `AMBIGUOUS_TYPE` |

即"先补真红控、再修"：旧算法 4/4 误绑，v3 对同样输入 4/4 拒绝。

### 12.3 夹具新增/更新的负控（`identity-assertions.json` 现 12 条，工具 12/12 通过）

| 机制键 | 期望状态 | 证明点 |
| --- | --- | --- |
| `Example.Native.Ambiguous` | `AMBIGUOUS_OVERLOADS` | 同 arity 不同类型、调用点无 Type[] → 绝不挑第一个 |
| `Example.Native.Exact` | `BOUND_NATIVE`（`System.Int32,System.String`） | 字面量 `new[]{typeof(int),typeof(string)}` 精确命中 |
| `Example.Native.Nada` | `BOUND_NATIVE`（0 参） | `Type.EmptyTypes` 只命中 0 参重载 |
| `Example.Native.OnlyInt` | `NOT_FOUND_IN_METADATA` | `Type.EmptyTypes` 与 1 参重载不匹配 |
| `Example.Native.Generic` | `UNKNOWN` | 泛型方法无类型实参 |
| `Example.Wilson.Hidden` | `AMBIGUOUS_HIDING` | 派生/基类同名 → 不猜 |
| `WrongNamespace.Native.Ambiguous` | `UNKNOWN` | 错误完全限定名 → 不回退叶名 |
| `Example.Cross.Alpha` | `AMBIGUOUS_TYPE` | 跨程序集同全名 |
| `Example.SecondOnly.Beta` | `BOUND_NATIVE` | **引用程序集身份自证**：`assemblySha256=7FBE1792EBD74C556F8737799352BDDE9CE9260EF6DC658F4D2AF90F2C7A2404`（=第二个夹具程序集），`assemblyMvid=f3aaa474-9251-4ed4-a612-dc1bc0097e46`，均 ≠ 主程序集 `63308C53A5D60D1880D6DD7024DC2CF30BEFE24437CAC312600FFE5079A2F804` |

### 12.4 输出合同与计数语义（保持"目录而非分母"）

- 合同字段不变：`catalogIsNotDenominator=true`、`coverageClaim=none`、`partial=true`、
  `denominatorKnown=false`、`notCompletion=true`。
- 计数：`nativeChecked` = 进入元数据解析的 hooktarget 机制数；`nativeBound`（含 `nativeInherited`）、
  `nativeMissing`、`nativeUnknown`、`nativeAmbiguous` 互斥且**不重叠**；`AMBIGUOUS_*`/`UNKNOWN`
  一律同时写入 `unknowns`，不计入 bound。
- 每个非绑定条目必须给 `why` + `nativeResolution.callSites`（逐调用点 file/line/typeText/method/
  typeArrayMode/status/declaringType/parameterTypes/token/assemblySha256/assemblyMvid/reason）。
- 覆盖率语义不变：`matrixFileIntersection` 只表示"候选所在文件与矩阵入口文件同名"，**不是**行级验证，
  更不是覆盖率；三组状态机仍 `SURFACE_ONLY_UNMODELED_SEMANTICS`。

### 12.5 runner 四项硬修（主审逐条）

1. **输入围栏绑全真实输入**：`Get-InputFencePaths` 现含 `src/**/*.cs` 全集（排除 bin/obj/node_modules）、
   工具、runner、夹具全树、冻结矩阵、真实 `Assembly-CSharp.dll`、`csc.exe`、pwsh、Roslyn 两个 DLL、
   Cecil —— 实测 **321 个文件**，前后各算一次摘要；任何漂移整轮非 0，并把漂移项的
   **before/after SHA256** 一并写进失败信息（见 §12.6 的真实漂移证据）。
2. **生成前边界**：`New-OwnedRoot` 只接受"本轮新 GUID 名、且是 `%TEMP%` 直接子目录、祖先链无重解析点"
   的路径；任何其它 requested 路径在**创建之前**被拒；创建意图先登记，nonce 写失败时记录
   `directoryCreated=true / ownerNonceWritten=false / ownerNonceError`，**绝不谎称没创建**，
   并由 finally 按真实路径清理或留残留。
3. **清理硬核**：`Remove-OwnedRoot` 复验"仍是 TEMP 直接子目录"、本轮 nonce（或已登记的部分创建）、
   祖先链 + **整棵子树** reparse、本轮真实 child 进程**有界等待 10s 到终态**、其它进程引用扫描
   （扫描出错即视为用途未知 → 拒删）；被拒时 `bytesAfter/filesAfter` 必须报**实测残留**
   （测不到写 `unknown`，绝不默认 0），并给出 `residualPaths/residualBytes/blockedReason`。
4. **语义异常也走完**：结束围栏、清理、结果落盘全部在 `finally`，结果文件 `CreateNew` + 读回逐项校验；
   任何失败、漂移、残留、写失败 → 非 0（`KeepTemp` 为显式 `KEPT_TEMP`，退出码 2，不算通过）。

### 12.6 真实结果（离线、全新 GUID Temp）

| 场景 | 命令 | 结果 |
| --- | --- | --- |
| 主路径（真实产品 + 合成夹具 + 4 个负控） | `pwsh -NoProfile -File tests/test_inventory_sync_mechanisms.ps1 -Label accept-2` | `checks=22 failures=0 status=PASS`；`FENCE files=321 drift=0`；`CLEANUP removed=True bytesBefore=1364928 filesBefore=45 bytesAfter=0`；`EXIT=0`；结果 `local/issue14-mechanism-inventory-20261013/result-20261013-070609-569-c2bec624.json` |
| 自检 | 同 runner `-SafetySelfTest` | `checks=8 failures=0 status=PASS`；`CLEANUP 511B/7 → 0`；`EXIT=0`（结果 `result-20261013-070724-149-5fdb086d.json`） |
| 围栏真红（同一命令的前一次尝试） | `-Label accept-1` | `INPUT_FENCE_DRIFT: changed: src/EtgMultiplayerActiveEffects.cs (before=7847E453… after=FA40B4D2…)` → 整轮 FAIL、`EXIT=1`（另一工作者并发编辑被围栏真实抓到，非本次改动） |
| 工具直跑夹具（12 条身份断言） | `tools/inventory_sync_mechanisms.ps1 -SyntheticModel … -AssemblyPath … -ReferenceAssembly … -Strict` | `CATALOG mechanisms=49 hooks=10 hooktargets=14 wire=9 profiles=1 registers=1 ownercalls=2 stateSurfaces=12`；`NATIVE checked=13 bound=6 inherited=1 missing=2 unknown=2 ambiguous=3`；`IDENTITY assertions=12 failures=0`；`EXIT=0` |

真实产品（同一轮主路径内）：`mechanisms=627 entryFileIntersection=137`；
`native targets=241 checked=107 bound=81 inherited=1 missing=11 unresolved=15 ambiguous=6`
—— 严格化之后不再有"107/107 全绑定"的假象：11 条确实不在元数据里、15 条（含 6 条歧义）明确拒绝猜测。

### 12.7 身份（本轮结束）

| 对象 | SHA256 |
| --- | --- |
| runner `tests/test_inventory_sync_mechanisms.ps1` | `42B901509E827F1B2E10D9D663AA0CCB8642C59928A979FABE81E0FE75482A31` |
| 工具 `tools/inventory_sync_mechanisms.ps1` | `4335D32361CD410DDEAA45BBD8A33EFDCD37C13B1B7F5B45364B099AE703941F` |
| 夹具 `expected.json` / `matrix.json` | `D0D9E94E1E8E66421DCEFCB4E738A7C169DB9A6CC551CDE258290DA32837EE8E` / `E4462FC6810B801332F679061B3FC31E902889BE837221F64ACCEF91885D2AAD` |
| 冻结矩阵 `docs/current/issue14-sync-acceptance-matrix-20261012.md` | `6B14C2DCD991EE8482B3D1207D3BA4AD94BFAE3DA9B4DFE66155FC6841345B11` |
| 真实元数据 `…/EtG_Data/Managed/Assembly-CSharp.dll` | `C6C0ECA9747651BBE3EEACEAB5E9F391C89E2A7DFB22A0D20F7034A42A9845C3` |
| `csc.exe` / pwsh7 | `46809206887326D2D24DB1EFF1F3064DE972C3451ABE766B49111450A5E08E00` / `362A356CE7F0940EC74F73A8FC2C990A2CC24A38A11C90BBD8ECA947110AD139` |
| Cecil / Roslyn（Analysis, CSharp） | `769A59793D4B8885BBBFBC5AEE8F57A0D4E34D275C56C60C03994309B87F67E9` / `A273EDFFB1D5F02CCE14BE1B52804F532E25B2BDD80F90BA78D6E2BBD29599C8`, `CEE45314CD9FE049F6B5D7E9B7C601B1A22F53186A05930A52E4B7FAA0ACE50B` |
| 真实/合成目录 JSON | `CB0DD3125D866A40CD7B49409B82B9A4DA151911C488C4AAF721E77B76C42325` / `69C07D1F1027F9D9BB0F18D22699A3C4F5472C04A9E72BD95271A1338AD93938` |

### 12.8 清理

- runner 自清：主路径 `1,364,928 B / 45 文件 → 0`（`bytesAfterSource=measured`）；自检 `511 B / 7 → 0`；
  工具直跑夹具的探针目录 `100,907 B / 3 → 0`。
- 两次历史残留（`etgm-issue14-mech-80ce5052…`、`etgm-issue14-mech-430b32f5…`，各 `1,364,928 B / 45 文件`）
  因当时清理函数抛 `Collection was of a fixed size` 而残留；修好后用同 pwsh、逐项核验
  （TEMP 直接子目录、nonce 与 runId 匹配、子树无 reparse、无活跃进程引用）后删除 → 0。
- 复核 `%TEMP%\etgm-issue14-mech-*`：**0 个**。`local/issue14-mechanism-inventory-20261013/` 保留 18 个
  轻量结果 `203,432 B`（本轮 6 份 result + 历史结果，均 `CreateNew` 不覆盖）；未删除任何旧 local 文件。

### 12.9 未覆盖边界（诚实声明）

1. **不是完整 C# 语义解析**：只静态支持调用点里能直接读到的字面量 `Type[]`、`Type.EmptyTypes`、
   `typeof(X)` 形态；`dynamic`、开放泛型、`GetMethod` 运行时查找、反射/表驱动注册一律 `UNKNOWN`。
2. **不做 IL 执行/反编译**：Cecil 只读元数据；方法体（`hasBody`）只作为属性记录，从不执行。
3. **引用程序集必须显式供给**：未提供的参考程序集 → 相关目标保持 `UNKNOWN`，不写 `NOT_FOUND`。
4. **围栏会因他人并发编辑而 FAIL**：这是设计意图（本轮 accept-1 即真实抓到 `src/EtgMultiplayerActiveEffects.cs`
   被另一工作者改写）；它不区分"谁改的"，只保证"我没在漂移的输入上出结论"。
5. **候选目录 ≠ 分母**：627 条仍是当前源码 + 当前元数据下可静态枚举的候选；`137` 只是入口文件交集，
   **不是覆盖率、不是完成率**，三组状态机仍是模型盲区而非产品缺口证明。

---

## 13. I11 返工：精确大小写身份、跨程序集 base 链与 runner 终态（2026-10-13）

本轮只动自有四件（工具 / runner / 夹具 / 本文件）；产品源码、已接受矩阵、`docs/current` 台账未改。
起点 HEAD `eeb7292f131f347cdab773cde39c567a80b43726`。

### 13.1 主审 0B 大小写探针：先红控、再修

主审对 I10 工具 `4335D323…` 的原文探针证明：同一份元数据 `Example.Native.Hit(System.Int32)` 上，
`example.Native`、`hit`、`system.int32` 三种错误大小写**也全部 BOUND_NATIVE**。根因是默认 PowerShell
Hashtable（OrdinalIgnoreCase）、方法表与 `-eq` 字符串比较都不区分大小写。

**修**：所有按 C# 名字索引的表改为 Ordinal 比较器（`nativeTypes` / `nativeBySimple` / `methods` /
`sourceTypes` / `leafOwners` / `litByName` / `byKey` / `staticUsings`），字符串比较统一走
`Test-SameName`（`StringComparison::Ordinal`），C# 关键字别名表也改 Ordinal（只有全小写 `int` 才是别名，
`Int`/`INT` 不是），标识符元组去重加 `-CaseSensitive`。

**真红控**（同一份夹具字节，runner 内复刻旧机制）：`legacy-case-insensitive-lookup-would-misbind`
用默认 Hashtable + `-eq` 索引同一批程序集 → `example.Native`/`hit` 被误绑到 `Example.Native::Hit`
（`cases[legacy-case-insensitive-probe]` 可核）；v3 对同样输入拒绝。

**新夹具负控**（`identity-assertions.json` 现 17 条，工具 17/17 通过）：

| 机制键 | 期望 | 证明 |
| --- | --- | --- |
| `hooktarget:Example.Native.Hit` | `BOUND_NATIVE`（`System.Int32`） | 精确大小写正控 |
| `hooktarget:example.Native.Hit` | `UNKNOWN` | 类型大小写错 → 绝不绑到 `Example.Native` |
| `hooktarget:Example.Native.hit` | `NOT_FOUND_IN_METADATA` | 方法大小写错 → 绝不绑到 `Hit` |
| `hooktarget:Example.Native.Hit` 的第二个调用点（`typeof(system.int32)`） | `NOT_FOUND_IN_METADATA` | 参数类型大小写错；同键混用调用点被记录（`mixedCallSites=true`） |

### 13.2 跨程序集 base 链：按实际程序集范围解析，走不完就 UNKNOWN

I10 的 base 链只接受**同一 MVID** 的候选，于是"基类在已供给的参考程序集里"的继承方法会被漏掉并报
`NOT_FOUND_IN_METADATA`。现在：

- 基类型解析**跨全部已供给程序集**（不再限 MVID）；基类型在多个程序集同名 → 链无法判定 → 不完整；
- 基类型不在任何已供给程序集里 → 链不完整；`System.Object` 的"基类型指向自己"是全类型系统根，算正常终点；
- **只有整条链都在已供给元数据内走完时**才允许 `NOT_FOUND_IN_METADATA`；链不完整时一律 `UNKNOWN`
  （原因写明缺哪个基类型 / 多少个程序集同名 / 超过 12 层）；
- 每条解析都记录 `baseChainComplete` / `baseChainStop`（并进逐调用点证据）。

**正控/负控**：`Example.ChainDerived.ChainOnly`（基类 `Example.ChainRoot` 只在第二个程序集里）
→ `BOUND_NATIVE_INHERITED`，`declaringType=Example.ChainRoot`，且 `assemblySha256`/`assemblyMvid`
等于**参考程序集**自身；`Example.ChainDerived.AbsentEverywhere`（链在已供给元数据内闭合）
→ `NOT_FOUND_IN_METADATA` 且 `baseChainComplete=true`。

### 13.3 runner 终态返工（无界等待 / child 身份 / 清理核验）

1. **有界子进程助手**（本轮唯一一套，不新造框架）：`Invoke-RecordedChild` 在 `Start-Process` 之后
   **立刻**登记身份（pid / 启动时刻 / 参数行，异常也不丢身份），随后 `WaitForExit(timeout)`（默认 900s）
   有界等待；超时按有界 `Kill()`（15s）并记录 `timedOut/killAttempted/killed`；输出合并进日志。
   `Invoke-Tool` 与**两次 csc 编译**都改走它 → 实测 9 个子进程全部带真实 pid/退出码。
2. **清理核验**：`Remove-OwnedRoot` 现在要求 TEMP 直接子目录、本轮 nonce（或已登记的部分创建）、
   祖先链 + **整棵子树** reparse；子树枚举出错 → 拒删；本轮 child：**没拿到 pid** → 拒删、
   **进程消失但没有记录到退出码** → 拒删（不再"查不到 PID 就算退出"）、仍在跑 → 拒删；
   进程枚举/模块扫描出错 → 拒删；结束测量走诚实的 `Get-TreeStat`（`ok=false` 时
   `bytesAfterSource=unknown`，绝不默认 0）。
3. **自检扩到 10 项**：新增 `selftest-child-wait-is-bounded`（30s 睡眠 + 1.5s 界 → timedOut/killed/
   真实退出，总耗时被界住）与 `selftest-cleanup-refuses-unknown-child-state`（未登记 pid 的 child
   存在时拒删、记录残留字节；移除该记录后可回收）。
4. 321 个文件的输入围栏保留，且包含真实参考程序集与工具依赖（csc / pwsh / Roslyn×2 / Cecil），
   漂移项带 before/after SHA。

### 13.4 真实结果（离线、全新 GUID Temp）

| 场景 | 命令 | 结果 |
| --- | --- | --- |
| 主路径 | `pwsh -NoProfile -File tests/test_inventory_sync_mechanisms.ps1 -Label i11-accept` | `checks=25 failures=0 status=PASS`；`FENCE files=321 drift=0`；`CLEANUP removed=True bytesBefore=1519613 filesBefore=58 bytesAfter=0 bytesAfterSource=measured`；`EXIT=0`；结果 `local/issue14-mechanism-inventory-20261013/result-20261013-074753-441-4188d5bb.json`（sha `A2C94AD2CF61FABA1B735308925D42A435132389783A13BC289B3D74762BD54D`） |
| 自检 | 同 runner `-SafetySelfTest` | `checks=10 failures=0 status=PASS`；`CLEANUP 511B/10 → 0`；`EXIT=0`（结果 `result-20261013-074903-739-b26ac31d.json`） |
| 子进程证据 | 主路径 result 的 `childRuns` | 9 条：`csc-reference-native pid=35568 exit=0`、`csc-main-native pid=30124 exit=0`，7 次工具调用（含 4 个负控 exit=3、错 SHA exit=1），全部 `registered=true / exited=true / timedOut=false` |

真实产品同轮：`mechanisms=627 entryFileIntersection=137`；
`native targets=241 checked=107 bound=81 inherited=1 missing=11 unresolved=15 ambiguous=6`
—— 与 I10 相同，**没有靠放宽阈值或提升 UNKNOWN 刷绿**。

### 13.5 身份与清理（本轮结束）

| 对象 | SHA256 |
| --- | --- |
| 工具 `tools/inventory_sync_mechanisms.ps1` | `B73C576158BE55CF0BEB5154AFF0BFA75D7C455B8E9A18A9AD5256C306E54C2F` |
| runner `tests/test_inventory_sync_mechanisms.ps1` | `A007C8C1871190ABD518CD096DBC331ED24D2A007EE8D7C787BFD8B464A03B4F` |
| 夹具 `identity-assertions.json` / `native/FixtureNative*.cs` / `model/FixtureNativeIdentity.cs` | 见 `local/…/result-20261013-074753-441-4188d5bb.json` 的 `cases[synthetic-model-run].catalogSha` 与 `inputs` 身份段 |

- runner 自清：主路径 `1,519,613 B / 58 文件 → 0`；自检 `511 B / 10 → 0`。
- 手工清理：I11 首个探针脚本因自身异常提前退出留下的 `etgm-issue14-mech-934849b9…`（`126,960 B / 3`）
  在核验（TEMP 直接子目录、GUID 名、无 reparse、无活跃进程引用）后删除；探针脚本本体 `3,159 B` 一并删除。
- 复核 `%TEMP%\etgm-issue14-mech-*`：**0**。旧 Temp / local / build / 他人产物一律未动。

### 13.6 未覆盖边界（诚实声明）

1. **仍不是完整 C# 语义解析**：只静态支持字面量 `Type[]` / `Type.EmptyTypes` / `typeof(X)`；
   `dynamic`、开放泛型、`GetMethod` 运行时查找、反射与表驱动注册一律 `UNKNOWN`。
2. **真实产品的 BCL 链仍不完整**：只供给 `Assembly-CSharp.dll`（+夹具参考程序集）时，
   基类型落到 `System.*` 外部程序集 → 链不完整 → 相应缺失断言保持 `UNKNOWN`，不写 `NOT_FOUND`。
   夹具里的 `System.Object` 垫片**只是夹具装置**，用于让夹具链闭合以验证"完整链才允许断言缺失"。
3. **不做 IL 执行/反编译**：Cecil 只读元数据；方法体只作为 `hasBody` 属性记录。
4. **围栏会因他人并发编辑而 FAIL**（设计意图，见 §12.6）。
5. **候选目录 ≠ 分母**：627 仍是可静态枚举的候选数，`137` 只是入口文件交集，不是覆盖率或完成率。

---

## 14. I12 返工：base 链按真实程序集 scope 解析（2026-10-13）

本轮只动自有四件（工具 / runner / 夹具 / 本文件）。主审 I11 原文反例（Gitea #14 comment 354）：
`Example.Derived` 的 `BaseType.Scope` 是 `Correct.Library, Version=1.0.0.0`，只供给 `Wrong.Library`
（内含同全名 `Example.Base`）时，I11 工具 `B73C5761…` 仍报 `BOUND_NATIVE_INHERITED` 且身份指向
`Wrong.Library`。根因确认：`Add-NativeAssembly` 只保留 `BaseType.FullName`，解析时在所有已供给程序集里
按类型名挑选，**AssemblyReference/模块 scope 被丢弃**。

### 14.1 工具修复（三条）

1. **记录真实 scope 身份**：每个类型条目新增 `baseScopeKind`（`module` / `assembly` / `nested` /
   `unresolvable`）与 `baseScopeName`（`AssemblyNameReference.FullName`：名字+版本+文化+PublicKeyToken）
   或 `baseScopeMvid`（同模块），并给每个程序集建立自己的 `typeIndex`（`name` = `AssemblyDefinition.Name.FullName`）。
2. **按 scope 解析，禁止全局名字兜底**：基类型解析只在
   - 同模块 → 该程序集的 `typeIndex`；
   - `assembly` → 已供给程序集里 **FullName 完全相等** 的那一个（0 个 → 链不完整；
     多个同身份 → 显式歧义；在该程序集里找不到该类型 → 链不完整）；
   - 其它 scope → 链不完整。
   任何一条走不通都 `chainComplete=false` 并写明 `chainStop`，绝不回退到"别的程序集里的同名类型"。
3. **同名 self-base 不再当根 + 环检测**：删除 `base.FullName == 当前 FullName → 正常根` 规则
   （不同程序集可以同名，真实 `System.Object` 的判据是 **BaseType 为空**）；改用
   `(MVID, FullName)` 访问集检测复访，复访即 `chainComplete=false`。
4. **局部签名不匹配不再越权断言缺失**：本层有同名方法但签名不匹配时，只有整条链走完才允许
   `NOT_FOUND_IN_METADATA`；链不完整 → `UNKNOWN`（基类可能仍声明匹配重载）。

### 14.2 夹具返工

- **删除假 `System.Object` 垫片**：夹具程序集改为引用**真实 mscorlib**（只读元数据参与解析），
  链的根以 `System.Object.BaseType == null` 为准；runner 把 `mscorlib.dll`
  （5,445,432 B，`5BFFB20E1217BAD314143D7E5C4C809BF9F522E8A0A063C8E7E9B25113DE26EB`）纳入输入围栏。
- 新增四个合成程序集（csc 私有编译，均入 `childRuns`）：
  `Correct.Library.dll`（`Example.Base.Hit()`）、`Wrong.Library.dll`（同全名同签名）、
  `Hidden.Library.dll`（`Example.HiddenBase.Overloaded(string)`，**不供给**）、
  `ScopeDerived.dll`（`Example.Derived : Base`、`Example.Partial : HiddenBase`）。
- 新增 `scope-model/`（独立模型 + 独立矩阵 + 独立 expected.json），避免 scope 场景的"已供给程序集"
  变化牵动主夹具的 20 条身份断言。
- 新增 Cecil 构造的同名 self-base 控制（`SelfRef.Library.dll`）。

### 14.3 正负控（同一份夹具字节，逐条真实断言）

| 控制 | 场景 | 期望 | 结果 |
| --- | --- | --- | --- |
| `synthetic-scope-wrong-assembly-is-not-substituted` | 只供给 Wrong.Library | `Example.Derived.Hit` → `UNKNOWN`，reason 含 `requires assembly scope`，身份 ≠ Wrong SHA | PASS |
| 同上 | 同轮 | `Example.Partial.Overloaded` → `UNKNOWN`（链不完整 + 本层签名不匹配） | PASS |
| `synthetic-scope-correct-assembly-binds-with-its-own-identity` | 正确 + 错误同时供给 | `BOUND_NATIVE_INHERITED`、`declaringType=Example.Base`、`depth=1`、SHA/MVID = **Correct.Library** | PASS |
| `synthetic-scope-correct-only-and-self-name-are-not-roots` | 只供给 Correct（+Cecil 控制） | `Derived.Hit` 仍绑 Correct；`Partial.Overloaded` → `UNKNOWN`（**绝不** `NOT_FOUND`）；`SelfRef.Hit` → `UNKNOWN`，reason 含 `revisits` | PASS |
| `legacy-scope-blind-base-chain-would-misbind` | 红控：复刻 I11 算法（base 只按 FullName 跳转） | 同一份元数据上绑到 **Wrong.Library**（`depth=1`、SHA=Wrong），而 v4 判 `UNKNOWN` | PASS（红绿配对） |
| `legacy-self-name-base-would-be-called-a-root` | 红控：复刻"同名 self-base = 根" | 旧规则对不存在的方法断言 `NOT_FOUND_IN_METADATA`，v4 判 `UNKNOWN` | PASS（红绿配对） |

主夹具身份断言由 17 条扩到 **20 条**（新增 `Example.Derived.Hit` / `Example.Partial.Overloaded` /
`Example.SelfRef.Hit` 三条默认场景断言），全部通过。

### 14.4 本轮真实发现：`pwsh -File` 只绑第一个数组元素（静默丢参考程序集）

新控制一开始全部 `exit 3`，定位到：`pwsh -File tool.ps1 -ReferenceAssembly "a" "b"` 时，
**只有第一个值绑到 `[string[]]` 参数**，其余被当成位置参数（或直接忽略），而工具里
`Add-Input` 对不存在的路径返回 `$null` → **第二个参考程序集被静默丢弃**，base 链判定悄悄变松。
修法：runner 用 `'|'` 把参考程序集合并成**单个 token**，工具侧按 `'|'` 拆分；且请求了却不存在的
参考程序集现在**显式失败**（`REFERENCE_ASSEMBLY_MISSING: <path>`），并新增负控
`negative-missing-reference-assembly-fails`（必须非 0 且按名字报出缺失项）。

### 14.5 真实结果（离线、全新 GUID Temp）

| 场景 | 命令 | 结果 |
| --- | --- | --- |
| 主路径 | `pwsh -NoProfile -File tests/test_inventory_sync_mechanisms.ps1 -Label i12-accept2` | `checks=31 failures=0 status=PASS`；`FENCE files=329 drift=0`；`CLEANUP removed=True bytesBefore=1897914 filesBefore=105 bytesAfter=0 bytesAfterSource=measured`；17 个已登记子进程（csc 6 / 工具 11，全部真实 pid+退出码）；`EXIT=0`；结果 `local/issue14-mechanism-inventory-20261013/result-20261013-082907-857-44df1d71.json`（`3A5871A528C2A7BAD45D910960BDB3EA4125C2E71A5D43A6240D3F693F16EB95`） |
| 自检 | 同 runner `-SafetySelfTest` | `checks=10 failures=0 status=PASS`；`511 B / 10 → 0`；`EXIT=0` |
| 红例（本轮过程） | 同一 runner，未修工具时 | `synthetic-scope-*` 三条失败（工具 `exit 3`）；`legacy-scope-blind-base-chain-would-misbind` 证明旧算法确实误绑 |
| 围栏真实抓到并发编辑 | 主路径有一次 `INPUT_FENCE_DRIFT`（他人正在改 `src/EtgMultiplayerActiveEffects.cs`、`ProjectileReflectionCallers/Native.cs`） | 该轮**保持非 0**（设计意图），随后稳定窗口复跑得 `drift=0` |

真实产品同轮：`mechanisms=627 entryFileIntersection=137`；
native `targets=241 checked=107 bound=81 inherited=1 **missing=0** unresolved=26 ambiguous=6`
—— 与 I11（`missing=11 / unresolved=15`）相比，**缺失断言减少、未决增加**：只供给
`Assembly-CSharp.dll` 时 BCL 链无法走完，于是"不存在"不再被断言。这是变**严**而非变松，
没有为数字放宽任何阈值，也没有把 `UNKNOWN` 升成完成。

### 14.6 身份（本轮结束）

| 对象 | SHA256 |
| --- | --- |
| 工具 `tools/inventory_sync_mechanisms.ps1` | `DA3398C511B05D4F96864D4EAA92D83453067EDEDC6745BFE4EA52E88BD71426` |
| runner `tests/test_inventory_sync_mechanisms.ps1` | `42F474F9551DF3C10B7ABEA0BC676D82F7BF6704191DB995BE09B42894F26B04` |
| 夹具 `identity-assertions.json`（20 条） | `9807BE7B6F0897682E3DD4E67CA0DF3905456749BB0AA44A5065A48992580EBC` |
| 夹具 `native/ScopeCorrectLibrary.cs` | `679AE87D259FD74E3718BE8F06DA1589F21BBCDB43CB4244DC6DBF8DAA190025` |
| 夹具 `native/ScopeWrongLibrary.cs` | `66442DB0340A9A9F402AB29B21EAAA06831571D5AFAC580DF65E45589D78D353` |
| 夹具 `native/ScopeHiddenLibrary.cs` | `09F3D22DF5F88A3ADD03E4E1C49F752799BCBD080CBC036BC584066078ADAB58` |
| 夹具 `native/ScopeDerived.cs` | `D16A3CE47515B90FBC74EE1C7E87687672EB39F72E4ED86117C994625DB04997` |
| 夹具 `scope-model/`（expected/matrix/model） | `97E7D5C6…` / `28D971DD…` / `8BD99A20…`（见上表文件清单） |
| 参考 BCL `mscorlib.dll`（只读输入） | `5BFFB20E1217BAD314143D7E5C4C809BF9F522E8A0A063C8E7E9B25113DE26EB` |

### 14.7 清理

- runner 自清：主路径 `1,897,914 B / 105 → 0`；自检 `511 B / 10 → 0`。
- 手工清理：`-KeepTemp` 调试轮留下的 `etgm-issue14-mech-4988be6d…`（`2,189,558 B / 95`）
  在核验（TEMP 直接子目录、GUID 名、无 reparse、无活跃进程引用、含本轮 `round-owner.json`）后删除。
- 复核 `%TEMP%\etgm-issue14-mech-*` = **0**，`i12*` 探针文件 = **0**；旧 Temp / local / build /
  他人产物一律未动。旧结果与 I9/I10/I11 历史全部保留。

### 14.8 未覆盖边界（诚实声明）

1. 仍是**静态只读元数据**判定：不执行 IL、不反编译；`dynamic`、开放泛型、运行时注册与反射保持 `UNKNOWN`。
2. 真实产品只供给 `Assembly-CSharp.dll`：基类型落到 `System.*` 外部程序集时链不完整 → `UNKNOWN`，
   绝不写成 `NOT_FOUND`（本轮 `missing 11 → 0`、`unresolved 15 → 26` 正是这条规则的结果）。
3. Cecil 写盘时会把**同名 base 归一成本模块引用**，因此同名 self-base 控制证明的是"同名不是根/复访不算闭合"
   这条规则本身，不宣称它是跨程序集 scope 场景；跨程序集 scope 由 Correct/Wrong/Hidden 三程序集正负控覆盖。
4. 围栏会因他人并发编辑而 FAIL（本轮真实发生一次，已如实记录并保留非 0）。
5. 候选目录 ≠ 分母：`627` 仍是可静态枚举的候选数，`137` 只是入口文件交集，不是覆盖率或完成率。

---

## 15. I13 返工：Type[] 形状与已知 API 识别精确化，附加根归属收尾（task_0179f627e598 / ctx_9ae61fd7273e）

### 15.1 本轮范围与基线

- 起点 `HEAD = eeb7292f131f347cdab773cde39c567a80b43726`，只 DSH 本人实施，未派子代理、未新建 Run、未换提供方。
- 可写路径只有四条：`tools/inventory_sync_mechanisms.ps1`、`tests/test_inventory_sync_mechanisms.ps1`、
  `tests/fixtures/sync-mechanism-inventory-20261013/**`、本文件。产品源码 / 已接受矩阵 / `docs/current` /
  ledger 一律只读，未改一个字节。
- I12 的失败回执**原样保留**：`local/issue14-mechanism-inventory-20261013/result-20261013-084051-671-b0587771.json`
  （`34,700 B`，`89FE638B99471542AC41E1324A5B64F7461D1FEA9E317F6D99A0912B91F9E758`，H 并发改 Playback 导致围栏漂移、
  整轮 `exit 1`），其 Temp 根 `etgm-issue14-mech-b44e47bf17fb4ac5b5401acf41f7c218`（105 文件 / `1,897,914 B` → 0）
  已由主审回查不存在。本轮既不把它当"工具行为失败"，也不靠忽略围栏把它刷绿。

### 15.2 主审四条反例的处置（#14 comment 362）

| # | 反例 | 根因 | 处置 |
|---|------|------|------|
| 1 | `new Type[1]`、`new Type[Length()]` 被当成 `literal-array` / 0 参数 | 旧 `Get-TypeArraySpec` 把"没有 initializer"直接等价于空签名 | 只有 `new Type[0]`（rank=1 且长度是字面量 `0`）与 `Type.EmptyTypes` 才算空签名；其余无 initializer 的数组创建一律 `typeArrayMode='unknown'` |
| 2 | `NotAccessTools.Method`、`accesstools.method`、`SomeHelper.AccessTools.Method` 被当成已知 API 并绑到 `Example.Native::Nada` | 旧判定用 `'AccessTools\.Method$'` 正则，无首边界且 PowerShell `-match` 默认忽略大小写 | 新增 `Test-KnownApiMember`（成员名 Ordinal 相等 **且** 接收者文本逐字符等于 `AccessTools`）；`Patch` 识别改为 `Get-CalleeLeaf` + Ordinal 比较；未识别的一律落 `hooktarget:unresolved:*` = `UNKNOWN` |
| 3 | `selftest-nonce-mismatch-refused` 用的是 owned 下 foreign-root，先被"非 TEMP 直接子目录"拒绝，根本没走到 nonce 门禁 | 控制本身没打到被测门禁 | 改用 `New-OwnedRoot -requested $null` 建**本轮合法直接根**，只篡改 nonce；断言 `directTempChild=true`、`blockedReason` 命中 `nonce`、探针文件存活，并证明**同一记录换回正确 nonce 必须可回收**（否则该控制什么也证明不了） |
| 4 | selftest 的 `locked` / `probeRoot` 在全局 owned 之外手工创建，异常或 `Require` 抛出会跳回收、漏残留 | 额外根没有归属记录、也没有独立收尾 | 额外根全部经 `New-OwnedRoot`（生成前登记归属 + 真 nonce）并注册进 `$script:extraRoots`；`finally` 通过共用函数 `Invoke-ExtraRootCleanup` 逐根回收，收不掉记 `EXTRA_ROOT_NOT_REMOVED` / `EXTRA_ROOT_CLEANUP_THREW` 并**整轮非 0**；结果里输出 `extraRoots` 明细 |

附带修：runner 头部"分母快照 / 覆盖空洞"的过称措辞改为候选目录（`candidate`、`denominatorKnown=false`），
不构成覆盖结论。

### 15.3 新增正控 / 负控 / 红控

- `synthetic-type-array-shapes-are-not-guessed`
  - 正控：`new Type[0]` → `BOUND_NATIVE`、`parameterCount=0`、call site `typeArrayMode='empty'`；
  - 负控：`new Type[1]` 与 `new Type[Length()]` → `UNKNOWN`、无 token、两个 call site 都 `typeArrayMode='unknown'`；
  - 红控：`Get-LegacyTypeArrayProbe` 复刻旧规则，确实把这两种形状"猜"成 0 参数（证明该负控打在真实缺陷上）。
- `synthetic-unknown-apis-are-not-access-tools`
  - 正控：`AccessTools.Method(typeof(Example.Native), "Nada", Type.EmptyTypes)` 仍 `BOUND_NATIVE`，且 `Nada`
    **恰好只有 1 个合法调用点**；
  - 负控：三个假 callee 全部落进 `hooktarget:unresolved:*`（`UNKNOWN`），证据文本里逐字出现；
  - 红控：`Get-LegacyCalleeProbe` 复刻旧正则，确实认下这三个假 API（同时仍认真正的 `AccessTools.Method`）。
- 夹具补充：`native/FixtureNative.cs` 新增 `ShapeUnknownSize()` / `ShapeUnknownSize(int)` 与
  `ShapeZeroSize()` / `ShapeZeroSize(int)`（同名 0 参与 1 参重载，用来暴露"猜 0 参数会误绑"）；
  `model/FixtureNativeIdentity.cs` 新增 6 个 patch 调用点；`identity-assertions.json` 由 20 条增至 **22 条**；
  `expected.json` 增补两个新键。
- SafetySelfTest 由 10 项增至 **13 项**：新增 `selftest-extra-roots-are-reclaimed`、
  `selftest-extra-root-failure-is-recorded`、`selftest-extra-root-left-for-finally`
  （最后一条故意把一个额外根留在注册表里，交给 `finally` 收尾，用来端到端证明"提前抛出也不漏残留"）。

### 15.4 冻结输入模式（`-FreezeInputs`）与并发边界

- 事实：本轮 live 模式跑 3 次，**33/33 语义断言全 PASS**，但整轮都是 `FAIL`，唯一失败项是
  `INPUT_FENCE_DRIFT: changed: src/EtgMultiplayerActiveEffects.cs`（三次的 before/after SHA 都不同，
  即他人正在持续编辑该文件）。这属于外部并发，不是工具行为失败，也不许靠关围栏刷绿。
- 处置：新增 `-FreezeInputs`。它把 `src/**.cs` 逐字节复制进本轮自有根
  （`<root>/frozen-root/src/**.cs`，保留仓库相对布局，矩阵入口文件仍按 `src/xxx.cs` 解析）。
  **I13 当时的口径是"逐文件复制后立刻与 live 哈希比较"（字段 `identicalToLiveAtCapture`），
  该口径已被证明不足以排除"混合快照"：live A/B→C/B→C/D 而快照复制成 A/D 也会报 `true`。
  I14 已改为两遍全量集合采集 + 逐文件副本核对，字段改为 `stable` / `captureWindow`（见 §16）。**
- 这不是放宽围栏：围栏覆盖的正是"本次真正被扫描的那份字节"，且 live 模式的漂移失败全部保留在案。
  边界：冻结模式证明的是"某个时刻的 src 快照被完整扫描"，不声称 live 树此后未变。

### 15.5 本轮真实结果（离线、全新 GUID Temp）

| 运行 | 命令 | 结果 |
|------|------|------|
| live 模式 ×3 | `pwsh -NoProfile -File tests/test_inventory_sync_mechanisms.ps1 -Label i13-main{1,2,3}` | 33/33 语义 PASS，整轮 FAIL（`INPUT_FENCE_DRIFT`，外部并发） |
| 冻结模式（最终） | 同上 `-FreezeInputs -Label i13-final` | `checks=34 failures=0 status=PASS`；`FENCE files=329 drift=0`；`CLEANUP removed=True bytesBefore=9,957,669 filesBefore=406 bytesAfter=0`；`EXTRA-ROOTS count=0 residual=0`；`exit 0` |
| 自检 | 同上 `-SafetySelfTest -Label i13-self4` | `checks=13 failures=0 status=PASS`；`EXTRA-ROOTS count=1 residual=0 bytesAfter=0`（那条 left-for-finally 的根被 `finally` 收掉并留痕）；`exit 0` |

- 最终主路径结果：`local/issue14-mechanism-inventory-20261013/result-20261013-092703-869-61c68c3a.json`
  （`134,187 B`，`FD814D0852E49AD7199374D867B604AE1979A9FDBFC4E4639446873DC0B1940A`）。
- 自检结果：`result-20261013-092636-925-fb63300d.json`（`6,327 B`，`9988DAD8CB00FF38BBC36CA3851DD0CB95AD7CC2EB7B95BEB4A43B66E6C30847`）。
- 子进程：17 个，全部有真实 PID / 启动 / 退出码（6 次 csc + 11 次工具调用，其中负控 5 次非 0 是预期）。
- 冻结快照（**I13 旧口径，已被 §16 取代**）：`files=301`、`identicalToLiveAtCapture=True`、
  `digest=c14d9c00a62dd474d427ef020885f83c29b8cbc7b5bdff9335719d62e680df19`；I14 的"已验证稳定捕获窗口"口径见 §16。

真实产品（收紧规则后，`Assembly-CSharp.dll` 单程序集）：

- 候选机制 **627**（hooks 81 / hookTargets 241 / wire 154 / profiles 11 / registers 19 / ownercalls 24 / stateSurfaces 97），
  `wireDeclarations=154` 是**观察面**而非第二套机制（`dedup.wireDeclarationsNote` 已写明）。
- 原生目标：`nativeChecked=107` → `bound=81` + `inherited=1` + `missing=0` + `unknown=20` + `ambiguous=6`；
  `NOT_FOUND_IN_METADATA` 仍然只允许在整条 base 链闭合时出现。
- `statusCounts`：`HAS_CALLSITE=80, BOUND_NATIVE=80, BOUND_NATIVE_INHERITED=1, UNKNOWN=154, VALIDATOR_CASE_PRESENT=141,
  DECLARED_ONLY=24, HAS_USE=18, MISSING_USE=1, OBSERVED=24, SURFACE_ONLY=97, AMBIGUOUS_{HIDING=4,TYPE=1,OVERLOADS=1},
  DISABLED_BY_DESIGN=1`。
- 矩阵入口文件交集：`627` 个候选里 `137` 个的源文件同时是矩阵入口文件；结果内固定附注
  "file-level intersection only … not a coverage, completion or denominator ratio"。
- 三组状态机（clock-and-budget / lease-aware-visual / recovery-namespace）仍是 `modelGaps` +
  `SURFACE_ONLY`，不拿 claim 兜底算完成。

### 15.6 本轮身份（冻结）

| 路径 | 字节 | SHA256 |
|------|------|--------|
| `tools/inventory_sync_mechanisms.ps1` | 77,402 | `935E67AE7C675C75334A5BBB98ED09ACA20D7953B1783E948F807A5A57B4C3DE` |
| `tests/test_inventory_sync_mechanisms.ps1` | 128,648 | `B815284A22F611D3445E25B7FFCB767CE9321D40A26BBDF54CDD314070B092B3` |
| `tests/fixtures/.../expected.json` | 1,590 | `CCDB8B869A5495BE4A0C14594CCBD462A740D9E9D95392F8ACAEC09E8360547D` |
| `tests/fixtures/.../identity-assertions.json` | 5,062 | `749174467A0AC3367D710AB348A40402E7CF09F23D20C985809173EBAFB918CE` |
| `tests/fixtures/.../model/FixtureNativeIdentity.cs` | 6,128 | `EA1FB6857B7911D9CCB860EE8DEE56EA2E6059C869DBDA1FE71F3EB4120202BD` |
| `tests/fixtures/.../native/FixtureNative.cs` | 3,948 | `55C481A6D1677B9BBC497C1E5BA3B8ABC989BF724C5674B2C12B568DEE14B9B4` |

产品源码 / 矩阵 / `docs/current` / ledger 本轮 **0 改动**；未 `commit`、未 `push`、未部署、未启动游戏、
未执行 Unity/native/Wwise 方法体。

### 15.7 清理

- 每轮由 runner 自清本轮 GUID Temp 根；主路径最终轮 `9,957,669 B / 406 文件 → 0`，自检轮 `507 B / 9 → 0`。
- 冻结快照随本轮根一并删除（身份留在结果的 `frozenInputs` 里）。
- 复核 `%TEMP%\etgm-issue14-mech-*` = **0**；未扫描、未删除任何旧 Temp / local / build / 他人产物。
- `local/issue14-mechanism-inventory-20261013/` 只增轻量 `result-*.json`（每轮一份、`CreateNew` 不覆盖），
  本轮新增 6 份：3 份 live 漂移 FAIL 记录 + 冻结主路径 + 2 份自检。

### 15.8 未覆盖边界（诚实声明）

1. 仍是静态只读语法 + 元数据判定，不执行 IL、不反编译；运行时注册、反射、Unity 资产、序列化数据一律 `UNKNOWN`。
2. 只供给 `Assembly-CSharp.dll`：基类型落到 `System.*` 外部程序集时链不完整 → `UNKNOWN`（本轮 `unknown=20`），
   绝不写成 `NOT_FOUND`。
3. `new Type[...]` 的**非字面量**形状（变量、`Length()`、多维、隐式数组无 initializer）一律 `UNKNOWN`，
   宁可留白也不猜参数个数；`Type.EmptyTypes` 也只认接收者恰为 `Type` / `System.Type` 的写法。
4. 已知 API 只认 `AccessTools.Method` / `AccessTools.GetMethod` 的精确形状；别名、封装 helper、大小写不同、
   带前缀的接收者全部 `UNKNOWN`（`hooktarget:unresolved:*`）。
5. 冻结模式证明"某时刻 src 快照被完整扫描"；live 树随后的变化不在该轮证据范围内。
6. 候选目录 ≠ 分母：`627` / `137` 仍不是覆盖率、完成率，也不代表每个候选都被某条验收行验证过。

---

## 16. I14 返工：把"冻结输入"改成**已验证稳定捕获窗口**（task_5e3cb2a9f5af / ctx_6e23935e6427）

### 16.1 本轮范围与基线

- 起点 `HEAD = c8ca976117db6826c5468088f832014848a57fdb`，只 DSH 本人实施，未派子代理、未新建 Run、未换提供方。
- 只改测试 runner、对应 fixture、本文件；`tools/inventory_sync_mechanisms.ps1`
  （`935E67AE7C675C75334A5BBB98ED09ACA20D7953B1783E948F807A5A57B4C3DE`）本轮**冻结未改**；
  产品源码 / `docs/current` / ledger / 已接受矩阵一律只读。
- I13 的 live 模式失败与 I13 的 `34/0` 记录全部原样保留（§15 未改写结论，只把被取代的旧口径标注清楚）。

### 16.2 主审原文反例与修复

反例：`New-FrozenSource` 只做"逐文件复制后立刻与当时的 live 哈希比较"。于是 live 依次
`A/B → C/B → C/D` 时，快照可以复制成 `A/D` —— 这个组合**从未在 live 存在过** —— 旧口径仍然给出
`identicalToLiveAtCapture=true`。根因：没有任何一次核对是"对整个集合"做的，逐文件即时哈希只能证明
"该文件在被复制的那一瞬间一致"，不能证明整棵树存在过一个一致的版本。

修复（复用既有函数，不新快照框架）：

1. `Get-SourceSetIdentity($live)`：一次**全量**采集完整 `.cs` 集合（相对路径 + SHA256 + 字节数，Ordinal 排序），
   产出聚合身份摘要 `digest`；枚举/读取失败进 `unreadable`（绝不当作"没这个文件"）。
2. `New-FrozenSource` 变为两遍全量采集 + 逐文件副本核对：
   - 第一遍全量采集 → 逐字节复制（保留 `<root>/frozen-root/src/**.cs` 布局）→ 逐文件核对副本 SHA256 等于第一遍身份；
   - （仅探针用的）窗口注入点 → 第二遍全量采集；
   - 比较两遍：新增 / 删除 / 内容变化 / 不可读 / 副本不一致 **任一非空即 `stable=false`**，整轮 FAIL；
   - 只有全部一致才认定"已验证稳定捕获窗口"，快照才有资格。
3. 结果字段改为 `stable` + `captureWindow{rule,startUtc,endUtc,firstPassFiles,secondPassFiles,firstPassDigest,secondPassDigest,stable,added,removed,changed,unreadableFirst,unreadableSecond,copyMismatch,copyErrors}`，
   并保留 `digest`（身份摘要）与 `copySetDigest`（副本路径集摘要）。**没有靠改字段名降标准**：
   旧字段 `identicalToLiveAtCapture` 在新结果里不再存在，判定反而更严。
4. 声明措辞写死为：`the frozen scan covers exactly the byte version captured during this verified stable window;
   live files may change after endUtc and this is not a claim about the current HEAD or continuous live equality`。
   正文（§15.4）里"单一时刻"的旧说法已按此更正为"已验证稳定捕获窗口"。

### 16.3 新增最小针对性控（`-FrozenProbe`，只在合成镜像上做，绝不写真实 `src`）

镜像：本轮自有根内 `mirror/src/{Alpha,Beta,Gamma}.cs`。7 项断言全 PASS：

| 控制 | 注入（窗口内） | 断言 |
|------|----------------|------|
| `frozen-probe-quiet-mirror-is-stable` | 无 | `stable=true`、两遍 digest 相同、3 文件、两个摘要都记录、窗口两端都有时间戳、声明措辞准确 |
| `frozen-probe-concurrent-write-is-refused` | 改写 `Beta.cs` | `stable=false` 且 `changed` 点名 `Beta.cs` |
| `frozen-probe-same-size-different-bytes-is-refused` | 同长度改字节（`int a` → `int z`） | 长度断言相等、`stable=false`、点名 `Alpha.cs` |
| `frozen-probe-member-change-is-refused` | 只改成员名（`int g` → `int h`，长度不变） | `stable=false`、点名 `Gamma.cs` |
| `frozen-probe-added-file-is-refused` | 新增 `Delta.cs` | `stable=false`、`added` 点名 `Delta.cs` |
| `frozen-probe-removed-file-is-refused` | 删除 `Gamma.cs` | `stable=false`、`removed` 点名 `Gamma.cs` |
| `frozen-probe-legacy-single-pass-accepts-a-mix-that-never-existed` | **红控** | 复刻旧逐文件逻辑：`One.cs` 复制完（live=A，逐文件比较通过）后把 live 推成 `C/D`，`Two.cs` 复制到 `D` → 快照 `A/D`、live `C/D`，旧逻辑仍报 `identical=true`；同一份扰动交给新两遍采集 → `stable=false` 且同时点名 `One.cs` 与 `Two.cs` |

### 16.4 本轮真实结果（离线、全新 GUID Temp）

| 运行 | 命令 | 结果 |
|------|------|------|
| 最小控 | `-FrozenProbe -Label i14-probe2` | `checks=7 failures=0 status=PASS`；`CLEANUP removed=True bytesBefore=327 filesBefore=1 bytesAfter=0`；`EXTRA-ROOTS count=1 residual=0`；`exit 0` |
| 冻结主路径 | `-FreezeInputs -Label i14-frozen` | `checks=34 failures=0 status=PASS`；`FENCE files=329 drift=0`；`CLEANUP removed=True bytesBefore=9,960,944 filesBefore=406 bytesAfter=0`；`EXTRA-ROOTS count=0 residual=0`；`exit 0` |
| 自检 | `-SafetySelfTest -Label i14-self` | `checks=13 failures=0 status=PASS`；`EXTRA-ROOTS count=1 residual=0`；`exit 0` |

稳定窗口实证（冻结主路径结果 `result-20261013-095431-881-21af1407.json`，`5BA3A6CF73C966894E9CAB39550B4BCD01276B14289C15778FFFFEFABE76F1DC`）：

- `captureWindow.startUtc = 2026-10-13T01:54:31.9428566Z`，`endUtc = 2026-10-13T01:54:32.7654727Z`；
- 两遍都是 `301` 个文件，`firstPassDigest == secondPassDigest == 1a3ecd57fcaad1a25c410a558c137dfe2d2c815e5f9590d1719ed7d537088d26`；
- `changed=0 / added=0 / removed=0 / copyMismatch=0 / unreadable=0`，`stable=true`；
- `copySetDigest = 0e111380a9780368d34c176094b3b7a5bc6b48991b01545c589f09467a5eb140`，逐文件身份 301 条随结果落盘；
- 最小控结果 `result-20261013-095419-637-b28da2a6.json`（`D97CDAD8B2D02D596C5664B2E693324879F8EA87884B98FF521FEA10D8F774C8`）；
  自检结果 `result-20261013-095625-701-f8ef40b9.json`（`8F91EA4E0787DC090F199E5AB44702599366E1376CD9781A3BCD5D3805A195D3`）。

### 16.5 准确声明（不许含糊）

- 冻结模式只声明：**窗口 `[startUtc, endUtc]` 内捕获到的那一版字节**被完整扫描，且该版本在窗口内被两遍
  全量采集与逐文件副本核对证明为稳定。
- 窗口之后 live 可以继续变化；这**不是**对"当前 HEAD 一致"或"live 一直一致"的声明。
- live 模式的 `INPUT_FENCE_DRIFT` 失败（§15.4）照旧保留、未被改写、也未靠关围栏刷绿。

### 16.6 本轮身份（冻结）

| 路径 | 字节 | SHA256 |
|------|------|--------|
| `tests/test_inventory_sync_mechanisms.ps1` | 144,240 | `6339E823F5A99E3A123CF4763C31923B3A31A886D84F02C0999066509ECB8572` |
| `tools/inventory_sync_mechanisms.ps1`（冻结未改） | 77,402 | `935E67AE7C675C75334A5BBB98ED09ACA20D7953B1783E948F807A5A57B4C3DE` |

本轮未新增/未改动 fixture 文件（合成镜像只存在于本轮 Temp 根内，随根清理）。产品源码 / 矩阵 /
`docs/current` / ledger **0 改动**；未 `commit`、未 `push`、未部署、未启动游戏、未执行 Unity/native/Wwise 方法体。

### 16.7 清理

- 每轮 runner 自清本轮 GUID Temp 根：最小控 `327 B / 1 → 0`，冻结主路径 `9,960,944 B / 406 → 0`，
  自检 `507 B / 9 → 0`；合成镜像与旧逻辑探针目录都在本轮根内，随根删除。
- 复核 `%TEMP%\etgm-issue14-mech-*` = **0**；未扫描、未删除、未补录、未搬移任何旧 Temp / local / build / 他人产物。
- `local/issue14-mechanism-inventory-20261013/` 只增轻量 `result-*.json`（每轮一份、`CreateNew` 不覆盖）：
  本轮 3 份（最小控 / 冻结主路径 / 自检）。

### 16.8 未覆盖边界（诚实声明）

1. 稳定窗口判定基于"两遍全量采集 + 逐文件副本核对"；若文件在**两遍之间**恰好改回原字节
   （A→B→A），SHA 相同即无法区分 —— 该场景不在本轮判定能力内，属于已知限制。
2. 注入点（`-BetweenPasses` / `-OnBeforeCopy`）只服务探针，主路径不使用；负控只在合成镜像上做，
   不写真实 `src`，也不声称真实并发场景被"复现"。
3. 冻结快照的资格只覆盖窗口内捕获的版本；窗口之后的 live 变化不在本轮证据范围内。
4. 候选目录 ≠ 分母：`627` / `137` 仍不是覆盖率、完成率（与 §15.8 一致）。

---

## 17. 将来提交的精确文件清单（只读准备；task_4dd85f0aec11 / ctx_d7b16bcf5061）

### 17.1 本轮边界

- 本轮**只做只读盘点 + 本文件编辑**：不跑测试、不生成 Temp、不删除任何东西；工具 / runner / fixture /
  产品 / 已接受矩阵 / `docs/current` / ledger 全部冻结只读。
- 起点 `HEAD = c8ca976117db6826c5468088f832014848a57fdb`。下面每一条都是**显式路径**，
  不存在"提交整个 fixture 目录"的自动暂存许可：`tests/fixtures/sync-mechanism-inventory-20261013/`
  是一个目录，`git add` 该目录会把 18 个文件一次性纳入，**这不是本轮给出的许可**，必须逐条按路径暂存。

### 17.2 可提交清单（21 个文件；逐条 git 状态 / 字节 / SHA256 / 作用 / 依赖）

**A. 实现与验证入口（2）**

| # | 路径 | git | 字节 | SHA256 |
|---|------|-----|------|--------|
| 1 | `tools/inventory_sync_mechanisms.ps1` | `??` 未跟踪 | 77,402 | `935E67AE7C675C75334A5BBB98ED09ACA20D7953B1783E948F807A5A57B4C3DE` |
| 2 | `tests/test_inventory_sync_mechanisms.ps1` | `??` 未跟踪 | 144,240 | `6339E823F5A99E3A123CF4763C31923B3A31A886D84F02C0999066509ECB8572` |

- #1 作用：离线"机制候选目录"工具（Roslyn 语法 + Cecil 只读元数据），输出 schema `issue14-mechanism-catalog-v2`，
  固定声明 `catalogIsNotDenominator=true / coverageClaim='none' / partial=true / denominatorKnown=false / notCompletion=true`。
  运行期依赖：`tools/sync_audit/bin/Debug/net8.0/Microsoft.CodeAnalysis.dll`、`.../Microsoft.CodeAnalysis.CSharp.dll`、
  `.../Mono.Cecil.dll`（或 `tools/probe/bin/Debug/net8.0/Mono.Cecil.dll`）——**这些是构建产物，不随本次提交**。
- #2 作用：离线 runner（正控 / 负控 / 红控 / `-SafetySelfTest` / `-RegressionSuite` / `-FreezeInputs` / `-FrozenProbe`），
  负责全新 GUID Temp 根 + nonce 归属、全量输入围栏、真实子进程终态、结果 `CreateNew` 与读回校验、清理与残留测量。
  运行期依赖：仓库矩阵 `docs/current/issue14-sync-acceptance-matrix-20261012.md`（已接受，只读）、
  游戏侧 `..\EtG_Data\Managed\Assembly-CSharp.dll`（**仓库外，永不提交**）、
  `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`、`$PSHOME\pwsh.exe`、`...\mscorlib.dll`（系统路径）。

**B. 合成模型源（被工具当作"产品源码"解析，5）**

| # | 路径 | git | 字节 | SHA256 | 作用 |
|---|------|-----|------|--------|------|
| 3 | `tests/fixtures/sync-mechanism-inventory-20261013/model/FixturePlugin.cs` | `??` | 2,519 | `BB8EBB8933A32CDB6F6447D066EAD21E53E8CB2E421044FE90DA24E6B76BF09F` | `FixturePlugin` 安装器 + 消息常量 + profile 常量 + `InstallFixtureHooks/InstallUnusedHooks` 调用点 |
| 4 | `tests/fixtures/sync-mechanism-inventory-20261013/model/FixtureNativeHooks.cs` | `??` | 2,647 | `0C1D5CBF24951E4222F1BF4442C081F787C283F82541E480F3C4D5F57E72865B` | 原生目标安装器（含 `Instance.RegisterDeathSummaryPage()` / `fixtureProcessor.RegisterEffect()` 未知接收者、`// try { InstallFixtureDisabledHooks(` 设计停用标记） |
| 5 | `tests/fixtures/sync-mechanism-inventory-20261013/model/FixtureNativeIdentity.cs` | `??` | 6,128 | `EA1FB6857B7911D9CCB860EE8DEE56EA2E6059C869DBDA1FE71F3EB4120202BD` | 身份控制调用点（歧义/继承/大小写/scope/`Type[1]`/`Type[Length()]`/`Type[0]`/假 `AccessTools` API） |
| 6 | `tests/fixtures/sync-mechanism-inventory-20261013/model/FixtureState.cs` | `??` | 1,047 | `AFE11EC9B89599A925023BC25807A3940012FBB9D13F8809306EE0ED7C8F85E1` | 三组纯状态机表面（`FixtureClockBudget` / `FixtureLeaseState` / `FixtureRecoveryStateSurface`）→ `state:*` + `SURFACE_ONLY` |
| 7 | `tests/fixtures/sync-mechanism-inventory-20261013/model/FixtureWire.cs` | `??` | 471 | `509DF7A2DB7246BA21C46F51AEB46872CB555D82097AB8C32E2919FF96897D75` | `FixtureWire` 声明类型 + 同叶名不同声明类型/别名歧义控制 |
| 8 | `tests/fixtures/sync-mechanism-inventory-20261013/model/FixtureShared.cs` | `??` | 817 | `3D5CE29DFADE3A4DA0A914930DE23C7399E2F21D4B1E22C4339AAF786C005F7E` | `FixtureSharedA/B` 同叶名两个声明类型 + 使用者 |

**C. 原生夹具（被 csc 编译成合成程序集，6）**

| # | 路径 | git | 字节 | SHA256 | 作用 |
|---|------|-----|------|--------|------|
| 9 | `tests/fixtures/sync-mechanism-inventory-20261013/native/FixtureNative.cs` | `??` | 3,948 | `55C481A6D1677B9BBC497C1E5BA3B8ABC989BF724C5674B2C12B568DEE14B9B4` | 主夹具程序集：`FixtureNativeBase/Derived`、`Example.Native`（含 `Ambiguous/Exact/Nada/OnlyInt/Generic/ShapeUnknownSize/ShapeZeroSize/Hit`）、`Example.Cross`、`HideBase/Wilson`、`ChainDerived` |
| 10 | `tests/fixtures/sync-mechanism-inventory-20261013/native/FixtureNativeSecond.cs` | `??` | 1,279 | `56AE6085F07D62C61C4E588A491DEF6C41D8AF4DEA51C4828A69739744A8B520` | 参考程序集：`Example.Cross` / `Example.SecondOnly`（跨程序集同全名与"只存在于参考程序集"）+ 基链根 `ChainRoot` |
| 11 | `tests/fixtures/sync-mechanism-inventory-20261013/native/ScopeCorrectLibrary.cs` | `??` | 640 | `679AE87D259FD74E3718BE8F06DA1589F21BBCDB43CB4244DC6DBF8DAA190025` | scope 正控程序集 `Correct.Library` 的 `Example.Base` |
| 12 | `tests/fixtures/sync-mechanism-inventory-20261013/native/ScopeWrongLibrary.cs` | `??` | 587 | `66442DB0340A9A9F402AB29B21EAAA06831571D5AFAC580DF65E45589D78D353` | 同全名 `Example.Base`、不同程序集身份（顶替反例） |
| 13 | `tests/fixtures/sync-mechanism-inventory-20261013/native/ScopeHiddenLibrary.cs` | `??` | 784 | `09F3D22DF5F88A3ADD03E4E1C49F752799BCBD080CBC036BC584066078ADAB58` | 不被供给的程序集 `Hidden.Library`（让 `Partial` 的 base 链不完整 → `UNKNOWN`） |
| 14 | `tests/fixtures/sync-mechanism-inventory-20261013/native/ScopeDerived.cs` | `??` | 1,231 | `D16A3CE47515B90FBC74EE1C7E87687672EB39F72E4ED86117C994625DB04997` | `Example.Derived : Correct.Base`、`Example.Partial : Hidden.HiddenBase` |

**D. 合同文件（工具强制读取，3）**

| # | 路径 | git | 字节 | SHA256 | 作用 |
|---|------|-----|------|--------|------|
| 15 | `tests/fixtures/sync-mechanism-inventory-20261013/expected.json` | `??` | 1,590 | `CCDB8B869A5495BE4A0C14594CCBD462A740D9E9D95392F8ACAEC09E8360547D` | 正控键清单（29 键，末键 `hook:DeliberatelyAbsentKeyFixture` 刻意不存在以证明 `missing` 真会报出来） |
| 16 | `tests/fixtures/sync-mechanism-inventory-20261013/identity-assertions.json` | `??` | 5,062 | `749174467A0AC3367D710AB348A40402E7CF09F23D20C985809173EBAFB918CE` | 22 条精确身份断言（状态/声明类型/参数类型/token/程序集 SHA+MVID/候选数/原因） |
| 17 | `tests/fixtures/sync-mechanism-inventory-20261013/matrix.json` | `??` | 1,229 | `E4462FC6810B801332F679061B3FC31E902889BE837221F64ACCEF91885D2AAD` | 合成矩阵（8 组 + 入口文件 + 遗漏组控制） |

- 工具对 `SyntheticModel` 目录的硬要求：必须有 `expected.json`（缺则直接抛错），并按需读取 `identity-assertions.json`。
- runner 会**整树**纳入输入围栏（`Get-ChildItem -Recurse`），并复制该目录做"缺入口文件 / 身份不一致"两个负控。

**E. scope 子模型（独立一次工具运行，3）**

| # | 路径 | git | 字节 | SHA256 | 作用 |
|---|------|-----|------|--------|------|
| 18 | `tests/fixtures/sync-mechanism-inventory-20261013/scope-model/matrix.json` | `??` | 1,212 | `28D971DD292E481ACD122BC5926BAF64FBC19EA41D036C8614120D7B7A684EAF` | scope 控制的矩阵入口 |
| 19 | `tests/fixtures/sync-mechanism-inventory-20261013/scope-model/expected.json` | `??` | 493 | `97E7D5C65EF8B32ABFED9EDDEB0D0E283C38173A1A9A62990030820E864CA46F` | `hook:InstallFixtureScopeHooks` + `Example.Derived.Hit` / `Example.Partial.Overloaded` / `Example.SelfRef.Hit` |
| 20 | `tests/fixtures/sync-mechanism-inventory-20261013/scope-model/model/FixtureScopeTargets.cs` | `??` | 1,391 | `8BD99A20551F51A25A02F1B752FAE0F031F63E5E0A6B9EC3887F09017BB5B3D3` | `InstallFixtureScopeHooks` 与其调用点 |

**F. 专属证据（1）**

| # | 路径 | git | 字节 | 作用 |
|---|------|-----|------|------|
| 21 | `docs/current/issue14-dsh-mechanism-inventory-20261013.md` | `??` 未跟踪 | 见提交回执（本文件不自记哈希） | 本文档：工具语义、正负控、真实结果、身份、清理、未覆盖边界 |

### 17.3 明确**不**提交（排除项）

- `local/issue14-mechanism-inventory-20261013/**`：轻量结果 JSON，**已被 `.gitignore` 忽略**（本轮实测
  `git check-ignore` 为真），仅作本地回执，不入库。
- `tools/sync_audit/bin/Debug/net8.0/{Microsoft.CodeAnalysis.dll,Microsoft.CodeAnalysis.CSharp.dll,Mono.Cecil.dll}`
  与 `tools/probe/bin/Debug/net8.0/Mono.Cecil.dll`：构建产物 / 第三方程序集，不入库。
- 仓库外：`..\EtG_Data\Managed\Assembly-CSharp.dll`（游戏程序集）、`csc.exe`、`pwsh.exe`、`mscorlib.dll`。
- 任何 Temp 根、日志、二进制、缓存、反编译产物：fixture 目录内实测**只有 `.cs` 与 `.json`**
  （非 `.cs/.json` 文件数 = 0），无 `bin/obj`、无 `*.log`、无 `*.dll`。
- 工作区里还有**大量他人**的未跟踪路径（其它 Issue 的 `docs/current/issue*-dsh-*-2026101*.md`、
  `src/EtgMultiplayerRoomVisibilityDiagnostics.cs` 等）：它们**不属于**本次提交清单。
  本清单只覆盖上面 21 条显式路径，禁止全仓 `git add -A`，也禁止用目录级暂存替代逐条路径。
- 清单自校验（本轮只读执行）：§17.2 表中带 SHA256 的 **20** 条逐条与磁盘复核 `mismatches=0`；
  文档中列出的 fixture 文件 **18** 条 = 磁盘上 fixture 文件数 **18**（无遗漏、无缩写）。
- 本轮未运行任何测试、未生成 Temp 根、未删除任何文件；文档追加只用了一次即时删除的临时文本中转，
  `%TEMP%` 中 `issue14-i1*` 残留 = **0**。

### 17.4 可复跑命令与期望结果（**仍为 worker 结果，主审尚未独立复跑**）

```powershell
$pwsh = 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe'
& $pwsh -NoProfile -File tests/test_inventory_sync_mechanisms.ps1 -Label <new> -FreezeInputs   # 期望 checks=34 failures=0 status=PASS
& $pwsh -NoProfile -File tests/test_inventory_sync_mechanisms.ps1 -Label <new> -FrozenProbe    # 期望 checks=7  failures=0 status=PASS
& $pwsh -NoProfile -File tests/test_inventory_sync_mechanisms.ps1 -Label <new> -SafetySelfTest # 期望 checks=13 failures=0 status=PASS
```

- 三项都是 I14 的 **worker 结果**（34/0、7/0、13/13），在本文件中**不得**被写成"主审已独立接受"。
- 主审此前对 I12 的复跑结论是"语义 31 项过、但整轮因 `INPUT_FENCE_DRIFT` FAIL"，该结论**原样保留**，
  不改写、不转成已接受（§15.4 与 §16.5 已按此记录）。
- 复跑会在 `%TEMP%` 建全新 GUID 根并在 `finally` 自清；`-FreezeInputs` 需要 `src/` 在采集窗口内稳定，
  若他人正在编辑，则如实报 `stable=false` / 围栏漂移 FAIL（不许关围栏刷绿）。

### 17.5 计数与冻结口径（不得越界声明）

- 本文档中所有计数（`627` 候选、`241` hookTargets、`107` 原生检查、`137` 入口文件交集等）都是
  **候选清单与模型观察**，**不是分母、不是覆盖率、不是完成率**；`denominatorKnown=false` 依旧成立。
- 冻结模式是**双遍全量采集一致**的"已验证稳定捕获窗口"（`captureWindow.startUtc..endUtc`），
  **不是绝对单点快照**；窗口之后 live 可变，这也不是对当前 HEAD 的声明；
  两遍之间 `A→B→A` 的字节回归按 SHA 无法区分，该限制保留（§16.8）。
