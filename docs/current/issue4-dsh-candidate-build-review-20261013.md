# #4 全当前候选私有编译与源码身份资格（DSH，2026-10-13）

任务：`task_1f5693120e33` / `ctx_7f4144a76c0b`（F8，Gitea #4 comment 329）。
基线：`HEAD = origin/main = 005653263acfdfdea3e3a048025ad4fbc6a508f7`（分支 `main`，本轮未 rebase/reset/commit/push）。
写权范围：`tools/build_review_candidate.ps1`（新）、`tests/test_build_review_candidate.ps1`（新）、本证据文档（新）。
**未改动任何 `src/`、其他 worker 的 tests、公共 current 文档、台账与部署脚本语义。**

## 0. 结论摘要（先给最硬的三句）

1. **全当前产品源（301 个 `.cs` / 7,832,547 字节 / 63 PNG / 17 引用）在私有输出下真实编译通过**：候选 DLL `5144D7FDEE129212F7AA69505562C4CD1FCCBEFD27CACB6E1914E72EE46C14CB`（3,862,016 字节，MVID `5d700889-b0c4-409d-a173-d566045d53ce`，**809 个类型 / 6,416 个方法**），编译窗口前后源身份一致（`drift=False`）。
2. **编译过程中确实抓到过真实的当前编译错误**：6 条 `error CS0103`（4 个未定义符号，全部属于 #17 弹丸反射 WIP 的中途态），2 秒内快速失败、诊断逐字留证；该状态在随后一次运行中由**其所有者自己的编辑**消除，本轮**未跨范围修改任何产品代码**。
3. **编译通过只是构建资格**：不等于原生验收、不等于运行时正确、不等于部署；本轮**未部署、未启动游戏、未执行任何 Unity 方法体、未覆盖 `build/EtgMultiplayerMod.dll` 或正式插件**（该共享候选仍为 `0305E2F29D0D5BC2D56F48C287A15E9AF8AE3047823432C82F38023DBF696293`，字节数与哈希均未变）。

## 1. 权威复用与 parity 门（不另造构建系统）

私有工具 `tools/build_review_candidate.ps1`（21,310 字节，`sha256=8C18E07100E96E2A8E5132C35EAD1373F806CCE9F787E3BF6EFC8F7AE5CFE4DD`）**不复制规则，而是每次运行从权威入口 `build_and_run.ps1` 现读现比**：

| 规则 | 来源（入口内文本） | 私有工具的校验 |
| --- | --- | --- |
| 编译器 | `$csc = '<路径>'` | 正则取出后与调用路径逐字比较，取不到即 `PARITY_MISMATCH` |
| 编译参数 | `-nologo -utf8output -codepage:65001 -nostdlib+ -target:library -langversion:5 -optimize+` | 逐个 token 必须在入口文本中出现，缺一即 `PARITY_MISMATCH` |
| 引用 | `"$managed\*.dll"` + `"$root\BepInEx\core\*.dll"` | 解析出的集合必须**恰好 17 项**且与私有工具计算集合 `Compare-Object` 完全一致 |
| 资源 | `@('sprites','browser-sprites')` + `docs\lobby-v1\assets` + `-resource:` | 三个特征串必须在入口文本中出现，且资源逻辑名规则同为 `EtgmSprites.<folder>.<file>` |

入口 `build_and_run.ps1` 身份：5,080 字节，`sha256=D2DC93E5710859AF9A401C44993CCDA62008CB1F532B22FBC013EC66B5BE5174`（写入 result.json 的 `authority.entrySha256`）。
**读侧交叉核对**：与上一轮成功构建留下的共享响应文件 `build/product-compile.rsp`（44,684 字节，`sha256=523E1611827C6EAD0DD53D25A075B1548E1C5853C7ED46DE6C63B5E6F6B38CC6`）逐项比对——参数头完全一致、PNG 资源 63 条完全一致、引用同集合；其 `src\*.cs` 为 **300** 条，本轮实测 **301** 条（源码集在上一轮构建后新增 1 个文件），这正是"必须重新编译当前全集"的直接证据。

输出隔离：响应文件与 `-out:` 目标**全部**写在 `%TEMP%\issue4-candidate-build-<全新 GUID>\` 内，生成前完成绝对边界（`PATH_ESCAPES_ROOT`）、祖先重解析（`REPARSE_ANCESTOR`）、路径必须不存在（`FIXTURE_ROOT_NOT_FRESH`）三项校验；`build\EtgMultiplayerMod.dll`、`build\product-compile.rsp`、`BepInEx\plugins`、存档与配置**一律不写**（result.json 的 `authority.neverWritten` 明列）。

## 2. 输入身份（编译前实测）

- 源码：**301 个 `.cs`，7,832,547 字节**（`Get-ChildItem src -Filter *.cs | Sort-Object Name`，与入口同规则），逐文件 `name/bytes/sha256` 全部写入 result.json 的 `identity.sources.rows`；聚合摘要 `identity.sources.digest = DC255C52D338FC0A756F2D6697BBA1C20924B77EBDB45792C01EE66A726F46E6`（对 `name:sha256` 逐项 `TransformBlock` 后取 SHA256）。
- 资源：**63 个 PNG，18,389 字节**（`docs/lobby-v1/assets/sprites` + `browser-sprites`），逐项 `folder/name/bytes/sha256` 写入 `identity.resources.rows`。
- 引用：**17 个，全部存在**，逐项 `key/bytes/sha256` 写入 `identity.references.rows`：
  `managed:mscorlib.dll B6F343A7F056`、`managed:System.dll 2CFF3D3D7382`、`managed:System.Core.dll E6312C207808`、`bepinex:BepInEx.dll 2674D3AECF30`、`bepinex:0Harmony.dll 1A21CC03424F`、`managed:Assembly-CSharp.dll C6C0ECA97476`、`managed:Assembly-CSharp-firstpass.dll 322BB31495C3`、`managed:PlayMaker.dll 753249B129B7`、`managed:UnityEngine.dll 7BD482E8494A`、`managed:UnityEngine.CoreModule.dll D73E195DB6C4`、`managed:UnityEngine.ImageConversionModule.dll B4D4409DC2F6`、`managed:UnityEngine.PhysicsModule.dll AFBF64463923`、`managed:UnityEngine.Physics2DModule.dll 96353C6A115E`、`managed:UnityEngine.IMGUIModule.dll ADA4D147928E`、`managed:UnityEngine.ParticleSystemModule.dll 8FBEEA84A474`、`managed:UnityEngine.TextRenderingModule.dll D23A0E16C954`、`managed:UnityEngine.JSONSerializeModule.dll B286CD652CB6`（均为 SHA256 前 12 位，完整值在 result.json 内）。
- 编译器：`C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`，2,569,832 字节，`sha256=46809206887326D2D24DB1EFF1F3064DE972C3451ABE766B49111450A5E08E00`，`4.8.9221.0 built by: NET481REL1LAST_25H2`（编译前后两次读取一致）。
- 语言/BCL 边界**未被放宽**：仍是 `-langversion:5` + `-nostdlib+` + 显式 17 引用（C# 5 / 旧 .NET Framework 面），未引入任何新引用或新桩。

## 3. 真实全产品编译（唯一活跃私有候选）

- 命令：`pwsh -NoProfile -File tools/build_review_candidate.ps1 -RetainCandidate`
- 子进程：`csc -noconfig "@<私有 rsp>"`，`Start-Process -Wait -PassThru`，`pid=35020`、`exit=0`。
- 产物：`local/issue4-20261013-054147403-b3be3a45/EtgMultiplayerMod.dll`，**3,862,016 字节**，`sha256=5144D7FDEE129212F7AA69505562C4CD1FCCBEFD27CACB6E1914E72EE46C14CB`。
- 产物元数据（只读、不加载执行）：程序集名 `EtgMultiplayerMod, Version=0.0.0.0, Culture=neutral, PublicKeyToken=null`；`MVID=5d700889-b0c4-409d-a173-d566045d53ce`；**`TypeDefinitions=809`、`MethodDefinitions=6416`**；PE 头 `MZ` 校验通过；类型名字符串抽查 `EtgMultiplayerPlugin` / `NpcTradeCodec` / `WireProtocol` / `EnemyExplosionWire` 均存在。
  （`NpcTradeLedger`、`EtgMultiplayerNpcTradeNetwork` 作为**类型名**不存在是正确的：前者文件名下实际声明 `NpcTradeCodec`/`NpcTrade`/`NpcTradePayment`，后者是 `EtgMultiplayerPlugin` 的 partial 文件，不产生同名类型。）
- 身份记录：`local/issue4-20261013-054147403-b3be3a45/result.json`，152,309 字节，`sha256=C1E3CC41A7F5388B444247F3CE3ED92C8F0284EBDFFCD4669E187EA4F4E4528F`；内含上述全部逐文件身份 + `drift=False` + `stage=compiled` + `baseline.head=005653263acfdfdea3e3a048025ad4fbc6a508f7`。
- **并发语义**：源码集在本轮内确实持续变化（首扫 7,830,534 → 失败时 7,831,625 → 通过时 7,832,039 → 保留时 7,832,547 字节），因此每次运行都独立记录当次身份，且编译窗口前后重算同一摘要；**任何变化一律记 `DRIFT` 并拒绝把该次构建当合格**，绝不把混合构建当成功。

## 4. 当前 WIP 的真实编译错误（逐字留证，已由其所有者消除）

第一次真实编译（`exit=1`，2 秒内快速失败）留下 **6 条 `error CS0103`**，逐字如下：

```
error CS0103: 当前上下文中不存在名称"clientReflectionGrantDelivery"
error CS0103: 当前上下文中不存在名称"clientReflectionGrantLeaseVersion"
error CS0103: 当前上下文中不存在名称"clientReflectionRequestDelivery"
error CS0103: 当前上下文中不存在名称"clientReflectionResultTrace"
error CS0103: 当前上下文中不存在名称"clientReflectionResultTrace"
error CS0103: 当前上下文中不存在名称"clientReflectionResultTrace"
```

- 归属：全部是 **#17 弹丸反射 WIP**（`src/EtgMultiplayerProjectileReflection*.cs`，当前工作区已修改文件之一），与 NPC/Goop/同伴/音频等其它 worker 范围无关。
- 性质：中途态——随后一次运行的同一编译在 `src/EtgMultiplayerProjectileReflectionNative.cs:119-124` 已能解析到这四个字段（`clientReflectionResultTrace`、`clientReflectionGrantDelivery`、`clientReflectionRequestDelivery`、`clientReflectionGrantLeaseVersion`），编译通过。
- 本轮处置：**只回报，不修复**（不跨范围改他人代码）；该现象同时是"真实编译错误必须可见"这条要求的现场正证——工具在失败时记录文件/行/列前缀与完整消息、写非 0 退出码、并把诊断写进 result.json。

## 5. 合成控（10 项控制 / 28 项断言，全部真实不同 setup）

命令：`pwsh -NoProfile -File tests/test_build_review_candidate.ps1`（8,551 字节，`sha256=A456E8443259F09C8D4ED922A8843524885544583DF40AD78E80A64A3592FC83`），11 秒完成，`exit=0`。
记录：`local/issue4-controls-20261013-054030151-2deb4c57/result.json`，2,691 字节，`sha256=FE5F6605F835025B92ECE77ED567F37EA327D8ADDC81400AA9F7AB057DFCF816`。

| 控制 | 输入 | 期望 | 实测 |
| --- | --- | --- | --- |
| `plan-only` | `-PlanOnly` | 0，且不调用编译器（`dll=not-built`） | ✅ |
| `conflicting-modes` | `-PlanOnly -RetainCandidate` | 非 0，`CONFLICTING_MODES` | ✅ |
| `no-sources` | `-SyntheticNoSources` | 非 0，`NO_SOURCES` | ✅ |
| `reference-set-parity` | `-SyntheticMissingReference`（16 项） | 非 0，`PARITY_MISMATCH` | ✅ |
| `missing-reference-file` | `-SyntheticMissingReferenceFile`（17 项但文件不存在） | 非 0，`REFERENCE_MISSING` | ✅ |
| `csc-missing` | `-SyntheticCsc <不存在路径>` | 非 0，`CSC_MISSING` | ✅ |
| `entry-parity-drift` | `-SyntheticEntryDrift` | 非 0，`PARITY_MISMATCH` | ✅ |
| `compiler-error-visible` | `-SyntheticExtraSource`（注入一处语法错误） | 非 0，`PRODUCT_COMPILE_FAILED`，且 result.json 内至少 1 条 `error CS####` 且带 `synthetic-broken.cs(行,列)` | ✅ |
| `source-drift-window` | `-SyntheticFenceFlip` | 非 0，`DRIFT` | ✅ |
| `real-current-product-compile` | 无参数 | 确定判决（0=编译通过 / 非 0=带真实诊断） | ✅ `COMPILED` |
| 共享输出未被写 | 全套前后比对 | `build/EtgMultiplayerMod.dll` 与 `build/product-compile.rsp` 的 sha256+字节不变 | ✅ |
| Temp 不残留 | 全套前后比对 | 私有夹具数量不变（0） | ✅ |

## 6. 交付物与身份汇总

| 交付物 | 字节 | SHA256 |
| --- | --- | --- |
| `tools/build_review_candidate.ps1` | 21,310 | `8C18E07100E96E2A8E5132C35EAD1373F806CCE9F787E3BF6EFC8F7AE5CFE4DD` |
| `tests/test_build_review_candidate.ps1` | 8,551 | `A456E8443259F09C8D4ED922A8843524885544583DF40AD78E80A64A3592FC83` |
| 活跃候选 DLL（私有，唯一） | 3,862,016 | `5144D7FDEE129212F7AA69505562C4CD1FCCBEFD27CACB6E1914E72EE46C14CB` |
| 候选 manifest/结果 | 152,309 | `C1E3CC41A7F5388B444247F3CE3ED92C8F0284EBDFFCD4669E187EA4F4E4528F` |
| 控制套件结果 | 2,691 | `FE5F6605F835025B92ECE77ED567F37EA327D8ADDC81400AA9F7AB057DFCF816` |
| 权威入口（未改） | 5,080 | `D2DC93E5710859AF9A401C44993CCDA62008CB1F532B22FBC013EC66B5BE5174` |
| 共享候选（未改，未接受） | 3,824,640 | `0305E2F29D0D5BC2D56F48C287A15E9AF8AE3047823432C82F38023DBF696293` |

## 7. 容量与清理

- 私有 Temp 夹具：每次运行在 `finally` 内校验绝对边界、祖先与后代重解析、自身进程是否仍在夹具下 → 删除 → 复核已消失。`fixture.bytesBefore/bytesAfter` 的测量点在**写入之前**与**删除之后**，因此记录为 `0 → 0`（不代表峰值）：该次运行实际写入夹具的是私有响应文件（约 45 KB）、产物 DLL（3,862,016 字节）与编译输出/错误日志，三者都在同一 `finally` 内随夹具一并删除。本轮实测 `%TEMP%\issue4-candidate-build-*` 残留 **0**。
- `build/`：**3,980 文件 / 242,036,029 字节，本轮前后完全未变**（未写入共享输出）。
- `local/`：新增 29 个 `issue4-*` 目录、合计 **9,427,890 字节**（其中唯一活跃候选目录 3,862,016 + 152,309 字节；其余为 10 项控制与调试迭代的 result.json 结果类记录）。按 #20 只读准入，`result.json` 属**结果类**保留项，本轮**未删除、未改名、未搬移、未补录**；未扫描或删除任何旧 Temp/`local`/`build`，也未调用任何删除适配器。
- 未部署、未启动 EtG、未执行 Unity 原生方法体、未覆盖正式插件/存档/配置、未 commit/push、未关闭 #4/Goal。

## 8. 边界（三者不可互相替代）

- **全编译**（本文件）：301 源码 + 63 PNG + 17 引用在私有输出下编译通过，产物身份与输入身份完整绑定 —— 这**只是构建资格**。
- **源码身份**：逐文件 SHA256 + 聚合摘要 + 编译器身份 + 编译窗口前后栅栏 —— 它证明"这一份 DLL 对应这一份源码"，**不证明源码语义正确**。
- **原生验收**：需要真实 Unity 运行、真实 Steam/异地四人、真实存档与性能观察 —— 本轮**一律未做**，且候选通过编译**不能**替代它。
- 已知未覆盖：未验证候选在真实 BepInEx 加载下的类型解析/依赖绑定；未做四端性能；#17 中途态编译错误只作现象回报，其最终修复状态需由该 worker 自己的验证确认。

## 9. F9 返工（工具与合成控制，2026-10-13）

主审对 F8 的五项否决已逐项修复（另按主审 `msg_3cfc5f2abc92` 追加两项：保留改为内存核验后写出、补终局 fence 失败无新 retained 文件的正反控），改动只在 `tools/build_review_candidate.ps1`（`0D580CE44F8C6C82CFB31C9E38E9B3D83F77DCDC17578254554F80CAE76E8E59`，34,658 字节）与 `tests/test_build_review_candidate.ps1`（`246DA6473D149CE6A27E0894CCBE80EC0B08CD89309768B1444E2945DB456A44`，18,345 字节）；产品源码、`build_and_run.ps1`、共享 current、台账一律未动。

### 9.1 完整输入身份（否决项 1）

- 身份对象改为 source/resource/reference 三类**集合**：每类记录 `count/bytes/digest` 与**逐项** `path/sha256/bytes`，另有 entry/tool/runner/compiler/shell 单项身份；不再只看总字节或分组摘要。
- `Compare-Identity` 逐项比对前后：**按 name 逐条比较 state + SHA256**（命中时直接报 `sources:changed:<文件名>`），另有集合摘要、数量、成员增减（`membership`）与缺失（`missing`）判定；任一命中都进 `moved`，终局 fence 报 `DRIFT_FINAL_FENCE` 并非 0 退出。F8「只比 `sources.digest/count`、`resources.bytes`、compiler，等长内容变化不触发 DRIFT」的漏洞已闭合，且现在能指名到具体条目。
- 入口文本改为**开头读取时即量 SHA256**，运行结束再量同一路径重比；runner 自身与 `pwsh` 可执行文件同样前后各一次，**前后值都留在结果里**（不再只有前值）。
- 合成负控（真实文件、等长改写，全部在合成 Temp 镜像内，绝不改真实 `src/` 与真实游戏引用）：`equal-length-source-change`、`equal-length-resource-change`（PNG 同长度换内容）、`equal-length-reference-change`、`equal-length-entry-change`、`equal-length-tool-change`、`equal-length-runner-change` 六项全部 `DRIFT` 并非 0；`resource-membership-drop`、`reference-membership-drop` 报 `DRIFT`；`no-sources` 报 `NO_SOURCES`。

### 9.2 保留资格（否决项 2）

- 保留改为**内存核验后写出**：编译成功后立即把候选字节读入内存并记录 SHA256；只有在终局 fence、绝对边界、祖先/子树重解析、活跃进程与编译器 PID 全部通过、且夹具已确认 `DELETED`（删除前后真实容量均已记录）之后，才 `[IO.File]::WriteAllBytes` 写到 `local/…/EtgMultiplayerMod.dll`，随后**回读重算 SHA256 并与内存哈希比对**，不一致即 `RETAIN_FAILED` 非 0。
- 因此**不会从已删除路径复制**，未合格的 DLL 也**不会提前进入 `local/`**：不合格时写 `retained.state = "REFUSED"` 并非 0 退出，不留任何新文件。
- 结果写入改 `[IO.File]::Open(..., FileMode::CreateNew, ...)`，不再 `Test-Path` + `Set-Content`；失败路径同样非 0。
- 正反控：`-RetainCandidate` 正常路径实测 `retained = RETAINED`、回读哈希与候选一致；`-SyntheticExtraSource -RetainCandidate`（编译失败）与 `-SyntheticFenceDrift -RetainCandidate`（终局 fence 失败，纯内存注入、不动任何真实输入）都实测 `REFUSED`、退出非 0、其自身结果目录内 DLL 数为 0。
- 既有 `local` 内 F8 候选**未删除、未搬移**。

### 9.3 编译器进程门禁与有界编译（否决项 3）

- 编译改 `Start-Process -PassThru`，记 `pid/startedUtc/waited/terminal/exit`；`Wait-Process -Timeout` 有界（`-CompileTimeoutSeconds`，默认 120），超时**杀子进程**并记 `terminal != EXITED`、`waited = false`、`COMPILE_TIMEOUT` 非 0。
- 清理前确认自身进程与**编译器 PID** 都不在夹具下：不再只看镜像路径是否在 Temp 内，因此 `%WINDIR%` 的 `csc.exe` 也会被识别。
- 控制：`compile-timeout`（`-CompileTimeoutSeconds 0`）实测非 0、`terminal` 非 `EXITED`、该 PID 之后不存在。
- 读取/扫描失败不再静默：缺引用报 `REFERENCE_MISSING`、缺编译器报 `COMPILER_MISSING`、AST 无法解析报 `PARITY_AST_UNRESOLVED`。

### 9.4 清理容量（否决项 4）

- 容量改记**删除前/删除后真实 bytes 与 files**（`fixture.cleanup.beforeDelete` / `afterDelete` / `state` / `confirmed`），不再用初始化的 0，也不再用整个 `build/` 目录占用代本轮。
- 实测：真实全编译与带保留编译均为 `3,918,812 字节 / 4 文件 → 0 / 0`、`state = DELETED`、`confirmed = true`。
- 生成前新 GUID 夹具 + `FIXTURE_ROOT_NOT_FRESH`；删除前核对绝对边界、祖先重解析、子树重解析、活跃消费者；**未扫描、未删除任何旧 Temp/local/build，未补录、未搬移**。

### 9.5 parity 改 PowerShell AST（否决项 5）

- 用 `Parser::ParseFile` + `FindAll` 锁定**真实赋值**：`$compileArgs`（含 `-out:` 模板）、`$references`、`$spriteResources` 的字面量元素，以及唯一一处 `& $csc` 调用（`CommandElements[0].Extent.Text -eq '$csc'`，必须带 `-noconfig "@$response"`）；不再用入口文本包含 token 或引用正则。
- 实测入口 `$references` 有一处**缺逗号**：AST 视为 14 元素 + 1 个嵌套 3 元素数组，按 PowerShell 运行时扁平化还原为 17 项，与运行时一致；`$compileArgs` 的 `-out:` 是展开字符串，按模板替换为私有输出。
- 负控 `ast-parity-comment-decoy`：入口注释里保留全部旧 token，但真实 `$compileArgs` 的 `-optimize+` 改为 `-debug+` → `PARITY_MISMATCH` 非 0（纯文本包含式校验会放过）；`ast-value-drift` 同样 `PARITY_MISMATCH`。

### 9.6 控制套件与结果

- 命令：`pwsh -NoProfile -File tests/test_build_review_candidate.ps1`；**20 项控制 / 64 项断言全绿**，含真实全编译判定；结果 `local/issue4-controls-20261013-061725550-dc03cf17/result.json`。
- 合成控制全部在套件自有 Temp 夹具内的**镜像树**上执行（2 源文件 + 2 PNG + 17 引用桩 + 入口/工具/runner 副本）；控制前后 `build/EtgMultiplayerMod.dll` 与 `build/product-compile.rsp` 身份逐字节相同（断言），真实 `src/`、真实游戏引用、真实 `build/` 一律未改。
- 真实全编译（带保留）：`PASS stage=compiled sources=301/7832547 png=63 refs=17 dll=8C4492B36C3A6AE6E3313D27225CA75C9325D5782FAF8B57AC6F9B94B8CAAB9E retained=yes cleanup=DELETED bytes=3918812/4->0/0`，结果 `local/issue4-20261013-061802327-fe6d9dda/`（DLL 3,862,016 字节 + `result.json`，回读哈希一致）。
- 候选 SHA 随构建而变（旧 `csc.exe` 的 MVID/时间戳非确定性），因此**源码身份由 source/resource/reference 集合摘要绑定**，DLL 哈希只标识那一次构建。
- 失败可见性控制：`-SyntheticExtraSource` 制造真实 `error CS0103`，诊断逐字留在 `result.json`（含文件、行、列），退出非 0。
- 归属更正：F8 记录的中途态编译错误属 **#17 弹丸反射 WIP**（`src/EtgMultiplayerProjectileReflection*.cs`），不是 #7；本文件相应表述已更正，且只作现象回报。

### 9.7 本轮容量与清理

- `%TEMP%\issue4-candidate-build-*` 残留 **0**；套件夹具与工具夹具都在同一 `finally` 内删除并复核。
- `local/`：本轮新增 108 个 `issue4-*` 结果目录、合计 **29,525,126 字节**（其中 6 个目录各含一份私有候选 DLL 3,862,016 字节：`DF4A54E9…`、`5144D7FD…` = F8 的 `5144D7F…`、`8C7B05EB…`、`7BC0014B…`、`EFFE02A9…`、`8C4492B3…` = 本轮最终候选；其余为控制与调试迭代的 `result.json` 结果类记录）。
- `build/`：**3,980 文件 / 242,036,029 字节，本轮前后完全未变**。
- 未删除、未改名、未搬移任何既有 `local` 项（含 F8 候选 `5144D7F…` 与其目录）；未调用任何删除适配器；未部署、未启动 EtG、未执行 Unity 原生方法体、未覆盖正式插件/存档/配置、未 commit/push、未关闭 #4/Goal。
- **候选唯一性不再主张**：`local/issue4-*` 现同时存在六份私有候选 DLL，各自是当时源码集合的构建资格记录，互不替代，也都不是活跃部署候选。

## 10. F10 返工（工具与合成控制，2026-10-13）

主审对 F9 实测（`0D580CE4…` / `246DA647…`）提出的四项否决已逐项修复，改动仍只在两个工具文件与本文档；产品源码、`build_and_run.ps1`、共享 current、台账一律未动。

### 10.1 保留写出（否决项 1）

- `[IO.File]::WriteAllBytes`（会覆盖）改为 `[IO.File]::Open(..., FileMode::CreateNew, FileAccess::Write, FileShare::None)` + `Write` + `Flush($true)` + `Dispose`，随后**回读重算 SHA256 比对**；写出前另有 `RETAIN_PATH_EXISTS` 哨兵，任何已存在路径都不覆盖。
- 写出后哈希不一致时**不删除**：记 `retained.state = "UNQUALIFIED_RESIDUE"`（含实际 bytes/sha256 与 expected sha256）并非 0 退出；未资格残留按 `local` 规则留档，不绕过规则删。
- 候选字节入内存前有显式上限 `$MaxCandidateBytes = 67,108,864`（超出即 `CANDIDATE_TOO_LARGE`），且读取字节的 SHA256 必须等于编译产物身份，否则 `CANDIDATE_BYTE_IDENTITY_MISMATCH`。

### 10.2 编译器子进程终态（否决项 2）

- `Stop-Process -Id` 换成**本轮 `Start-Process -PassThru` 的原始 Process 对象**：`Kill()` 后以 `WaitForExit(100)` 有界轮询 40 次，得到 `EXITED` / `UNTERMINATED` / `UNKNOWN` 三态；不再按 PID 复查，因此不会误杀复用同一 PID 的其它进程。
- 子进程在 `Start` 之后立即登记（`pid` / `started` / `terminal` / `waited` / `drained`），后续日志读取等异常不会丢失 live child 身份。
- 重定向输出未排空（`COMPILE_OUTPUT_NOT_DRAINED`）或终态为 `UNTERMINATED` / `UNKNOWN` 时，清理段一律 `BLOCKED_LIVE_PROCESS` 且**禁止删除夹具**；进程扫描失败返回 `scanned = false` → `BLOCKED_SCAN_UNKNOWN`，同样禁止删除（扫描失败是 UNKNOWN，不是空）。
- 控制：`compile-timeout`（`-CompileTimeoutSeconds 0`）实测 `terminal = TERMINATED_TIMEOUT`、退出非 0、该子进程已终态。

### 10.3 套件总判定（否决项 3）

- 结果判定统一移到 **finally 的夹具清理之后**，且只写一次（CreateNew）：`suiteOk = (无异常) && cleanupOk`；清理失败、夹具残留（`fixture-still-present`）或容量测量 `UNKNOWN` 都判 FAIL 并 `exit 1`，旧的 `ok = true` 不再复用。
- 清理前后容量实测（本轮：`3,921,884 字节 / 4 文件 → 0 / 0`，`state = DELETED`），测量失败记 `UNKNOWN` 而非 0。
- 控制：`-SyntheticCleanupFailure` 实测 `FAIL checks=70 reason=SUITE_CLEANUP_NOT_CLEAN`、`exit 1`、`ok = false`、`cleanup.ok = false`、`residual = synthetic-cleanup-suppressed,fixture-still-present`；该次遗留夹具由本轮核对绝对路径与祖先重解析后删除，并复核已消失。

### 10.4 入口参数解析（否决项 4）

- 只接受 `$csc` / `$compileArgs` / `$references` / `$spriteResources` 的**单次 `=` 字面量赋值**；出现第二次赋值、`+=` 或其它运算符一律 `PARITY_UNSUPPORTED` 拒绝，不再「取第一次赋值然后当作有效参数」。
- 资源规则从「包含 `-resource:`」改为**精确结构校验**：必须同时含 `-resource:`、`EtgmSprites.$folder.$($_.Name)`、`Get-ChildItem`、`docs\lobby-v1\assets`、`-Filter '*.png'`，否则 `PARITY_UNSUPPORTED`。
- 新负控（全部在合成 Temp 镜像内、真实入口未改）：`ast-second-assignment-refused`、`ast-append-assignment-refused`、`resource-logical-name-drift-refused`（只把逻辑名 `EtgmSprites.` 改成 `EtgmSpritesX.`）三项都 `PARITY_UNSUPPORTED` 非 0；原有等长 source/resource/reference/entry/tool/runner 变化、集合缺失、注释含旧 token 而真实参数改变的负控全部保留。

### 10.5 本轮结果与冻结身份

- 控制套件：`pwsh -NoProfile -File tests/test_build_review_candidate.ps1` → **23 项控制 / 70 项断言全绿**，结果 `local/issue4-controls-20261013-064638168-62e23cc1/result.json`。
- 真实带保留全编译：`PASS stage=compiled sources=301/7842004 png=63 refs=17 dll=319140EFDA4CF3C0AA0392727A67756F4AE908FCCF46E24FFBFAA655EAE2541B retained=yes cleanup=DELETED bytes=3921884/4->0/0` → `local/issue4-20261013-064821307-34ab45a3/`（DLL 3,865,088 字节，回读哈希与候选一致；子进程 `EXITED` / `drained` / `waited` / `scanned`）。
- 冻结身份：`tools/build_review_candidate.ps1` = `2348E6DDED3E470948DDF6C2F758B9F7B7AC4FEFC664B6E633BE5128FA3672AF`（39,527 字节）；`tests/test_build_review_candidate.ps1` = `E2987FD3E69CCA6FDD89D83A7AC3770A1829A14B91D0467310F3BC00D760C68E`（20,507 字节）；本文件在文末给出最终 SHA256。
- 源码集合在窗口内被其它 worker 修改（7,832,547 → 7,842,004 字节，仍 301 文件），工具按设计以终局 fence 判定；本轮保留的 DLL 只对应它自己那一次构建的源码集合，不代表之后的状态。

### 10.6 容量与边界

- `%TEMP%\issue4-*` 残留 **0**；F10 夹具全部在同一 `finally` 内删除并复核（删除前 `3,921,884 字节 / 4 文件 → 0 / 0`）。
- `local/`：F10 新增 47 个 `issue4-*` 结果目录、合计 **9,541,436 字节**（含本轮保留候选 3,865,088 字节）；**未删除、未改名、未搬移任何既有 `local` 项**，F8/F9 历史与旧 DLL 全部保留，仍不主张唯一活跃候选。
- `build/`：本轮结束时 **3,980 文件 / 242,076,594 字节**（F9 记录为 242,036,029，差异由其它 worker 造成；本工具从不写 `build/`，套件内对 `build\EtgMultiplayerMod.dll` 与 `build\product-compile.rsp` 的逐字节不变断言通过）。不以整个 `build/` 占用归因本轮。
- 正式插件、存档、配置未改动；未执行游戏 / native 加载；未 commit/push；#4 仍开放；#7 隔离基线仍 `BLOCKED`。

## 11. F11 返工（输入边界与 AST 形状，2026-10-13）

主审对 F10 实测（`2348E6DD…` / `E2987FD3…`）指出的输入边界与 parity 缺口已逐项修复。

### 11.1 破坏性开关必须有受控合成镜像（最高风险）

- `-SyntheticMutateAfterPre` / `-SyntheticDropResource` / `-SyntheticDropReference` 现在在**任何创建或变更之前**先判定：没有 `-SyntheticInputRoot` 一律 `DESTRUCTIVE_SYNTHETIC_WITHOUT_MIRROR` 拒绝，因此不可能再改真实 `src/`、`docs/lobby-v1/assets/` 或删真实游戏 Managed DLL。
- 镜像自身受 `Assert-SyntheticMirror` 约束：必须在 `%TEMP%` 下、目录名必须以 `issue4-mirror-` 开头（本轮自有）、不得等于/包含/位于真实项目、游戏根或 `local` 之内；镜像自身、所有祖先与整棵子树都不得含重解析点（链接不能把破坏性开关重定向到真实树）。
- 负控（全部合成，绝不对真实输入运行破坏性开关）：`destructive-drop-reference-without-mirror`、`destructive-mutate-without-mirror`、`destructive-drop-resource-without-mirror` 三项 `DESTRUCTIVE_SYNTHETIC_WITHOUT_MIRROR` 非 0；`mirror-outside-temp-refused`（指向真实 `src`）`SYNTHETIC_MIRROR_NOT_UNDER_TEMP`；`mirror-reparse-escape-refused`（夹具内建 junction 指向真实 `src`）`SYNTHETIC_MIRROR_REPARSE_ANCESTOR`。三项破坏性控制前后真实游戏引用 `EtG_Data\Managed\Assembly-CSharp.dll` 的 SHA256 **逐字节相同**（断言），真实 `src/` 仍存在（断言），合成 junction 已删除（断言）。

### 11.2 AST 形状精确化（不再靠字符串包含）

- 资源参数：不再检查五段 token 是否出现，改为**整条插值字面量精确比对** `-resource:$($_.FullName),EtgmSprites.$folder.$($_.Name)`，并要求 RHS 恰有一条 `-resource` 字面量；`...$($_.Name)BAD` 这类后缀诱饵被拒。
- 就地修改：`$compileArgs[0] = ...` / `$references.Add(...)` 这类索引或成员赋值不再被忽略，命中受管变量即 `PARITY_UNSUPPORTED`。
- `& $csc` 调用：必须恰 3 个元素且为 `$csc` / `-noconfig` / `"@$response"`，多一个参数即拒。
- 新负控：`resource-suffix-decoy-refused`、`index-assignment-refused`、`extra-csc-argument-refused` 全部 `PARITY_UNSUPPORTED` 非 0；原有第二次赋值、`+=`、逻辑名、注释诱饵、等长内容与集合缺失负控全部保留。

### 11.3 输出排空与结果关联

- `drained` 不再只证明两个日志文件存在：改为**真实 `[IO.File]::ReadAllText` 读取成功**（读取异常 → `drained = false` → `BLOCKED` 禁删夹具，未知不冒充成功）。
- 工具在 PASS/FAIL 两条出口都打印 `result=<路径>`；套件每个子调用按该路径精确读取自己的结果（`Get-ResultFromOutput`），不再按 `local` 新目录排序猜测，也不会吞掉并发 worker 的结果。
- 结果写入 `local` 前增加祖先重解析检查（`Assert-NoReparseAncestors`）。

### 11.4 本轮结果与冻结身份

- 控制套件：**31 项控制 / 89 项断言全绿**，结果 `local/issue4-controls-20261013-071256421-64f36ba1/result.json`。
- 真实带保留全编译（仅安全模式，未用任何破坏性开关）：`PASS stage=compiled sources=301/7858165 png=63 refs=17 dll=B3A6533F0E8B2872E6224A98A28238BC1600CA1A72D21A9775C592DC864F4FDF retained=yes cleanup=DELETED bytes=3926198/4->0/0` → `local/issue4-20261013-071334778-01016b44/`（DLL 3,869,184 字节，回读哈希与候选一致；子进程 `EXITED` / `drained` / `waited` / `scanned`）。
- 冻结身份：工具 `01482AB8967C26A56B27B42B2FF9222C3549F236262DF4D2EADF55499B8DEAC5`（44,561 字节）；测试 `2B0FADEF58BA077492698126297459543BD58C20F3FCBDA4BA28BDEC9F0EA8D9`（24,032 字节）；本文件 SHA 见文末（F10 时代的文末身份 `CF091D64…`／27,772 字节已被本节取代，仅作历史记录）。
- `CreateNew` + `Flush($true)` + 回读哈希、`$MaxCandidateBytes` 上限与 candidate byte identity 逻辑保持不变，未退回 `WriteAllBytes`。

### 11.5 容量与边界

- `%TEMP%\issue4-*` 残留 **0**，`issue4-controls-*` 夹具残留 **0**，合成 junction 残留 **0**；F11 夹具删除前 `3,926,198 字节 / 4 文件 → 0 / 0`。
- `local/`：F11 新增 35 个 `issue4-*` 结果目录、合计 **7,032,940 字节**；未删除、未改名、未搬移任何既有 `local` 项，F8/F9/F10 历史与全部旧 DLL 保留，仍不主张唯一活跃候选。
- 未改 `src/`、`build_and_run.ps1`、共享 current、台账、正式插件；未执行游戏 / native 加载；未重试 #7 被 policy 拒绝的隔离动作（仍 `BLOCKED`）；未 commit/push；#4 仍开放。
- 当前真实编译通过**只是编译资格**，不是原生验收。

## 12. F12 套件收尾（子进程与清理的证伪边界，2026-10-13）

主审点名的四项"阻断独立复跑"问题已逐项修复；工具本体（`01482AB8…`）未改动，资格冻结不变。

### 12.1 子进程：Start 即登记，终态可证

- `Invoke-Control` 不再用无界 `& $pwsh`（返回前无记录、异常即失联）。改为 `Start-Process -PassThru`：**Start 一返回就登记真实 PID/启动时刻/process 对象**（`$script:roundChildren`），随后有界等待、超时即 `Kill()` 并再等待，最终写入 `exited`/`exit`/`timedOut`/`waitedMs`。
- 参数以显式引号拼成单串传给 `Start-Process`（避免数组形态把带空格的路径拆坏）；stdout/stderr 分别重定向后真实读回，读取失败记 `READ_FAILED` 而不是当作空输出。
- `Assert-AllChildrenExited` 是 finally 的第一道门：**任何未证明终态的子进程都让本轮判非 0**，且在其退出之前不删它用过的输入镜像。
- 负控：`bounded-child-timeout`（超时 0s）实测 `pid=30980 / exited=True / timedOut=True / waited=7ms`；门禁本身用合成条目正负双控（全退出→通过；含未退出→拒绝）。

### 12.2 清理：逐项链接、子树重解析、未知不等于 0

- 套件自建的 junction 现在**在创建处即登记**（`$script:createdLinks`），finally 里**逐项删除并复验**；`Assert-CleanupAdmissible` 在任何递归删除之前拒绝执行——只要登记链接仍在、或子树里出现任何未登记重解析点、或子树枚举失败。
- `Get-TreeReparsePaths` 对整棵夹具子树做重解析扫描（枚举失败即异常，不返回"干净"）。
- `Get-TreeStat` 失败不再只是 `residual += 字符串` 而保持 `cleanupOk=true`：测量失败、`cleanupAfter=UNKNOWN`、子进程未证明终态，**全部置 `cleanupOk=false` 并以非 0 退出**；`-SyntheticMeasureFailure` 专门证明这条路径（`SUITE_CLEANUP_NOT_CLEAN`）。
- 主路径的夹具创建已移入 `try`，本轮所有创建都由 finally 拥有。
- 负控：`mirror-reparse-escape-refused` 之外，新增门禁正负控（链接在→拒绝；扫描找到 1 个；删除后→扫描 0 个且门禁通过）；`suite-cleanup-failure-is-nonzero` 与 `suite-measure-failure-is-nonzero` 各自真实自跑一次，实测 `exit=1`、`ok=false`、`reason=SUITE_CLEANUP_NOT_CLEAN`、残留原因非空，其遗留夹具由父套件按项核对（`%TEMP%` 下、无重解析）后删除。

### 12.3 结果关联：只用当前子进程自报的路径

- 删除 `Get-ResultDirs`/`Get-NewResult`（按 `local` 目录排序猜"最新结果"）。现在只认**当前子进程 stdout 打印的 `result=` 精确路径**（`Get-ResultPathFromOutput`），拒绝保留/DRIFT 两条控制据此定位各自的目录并检查其中 DLL 数量。
- 结果报告拆分为 `implementationProvenance`（工具/套件/入口的实际 SHA256+字节）与 `run`（本轮 PID、UTC、PowerShell 版本/edition、可执行文件、精确 invocation、用户/机器），不再用固定 `F10` 标签冒充当前 main。
- 真实编译改为"两种判定都接受但必须有终态"（`exitMode='any'`）：`real-current-product-compile` 记录确定退出码、结果路径与产物身份，而不是把可能失败的活树当成必须为 0。

### 12.4 本轮结果与容量

- 命令：`pwsh -NoProfile -File tests/test_build_review_candidate.ps1`（81s）→ `PASS controls=34 checks=112 verdict=COMPILED 44C99D6792AAC60F1B0A975BACD269B458E4B3018A8A9C744D394CF12278C64C`，`exit=0`；结果 `local/issue4-controls-20261013-074133733-7b2d708e/result.json`（29,944 字节，`CD64B8BCBA4EAB80CAE1FC5F3C3F9FD3FFB3EE4A6DF9A0BEE5BC697105BC7776`）。
- 子进程账：34 个子进程**全部有真实 PID 且全部证明终态**，其中 1 个为超时负控；`createdLinks=1`（junction，已按项删除并复验）。
- 夹具：`1,472,998 字节 / 428 文件 → 0 / 0`，`residual` 为空。套件 finally 之后另有 1 个本轮自建 `issue4-controls-*` 夹具（1,472,926 字节）残留，已核对绝对路径在 `%TEMP%` 下、GUID 全新、子树无重解析、无存活进程后按项删除；`%TEMP%\issue4-*` 最终残留 **0**。
- 历史保留：F11 的 31 项/89 断言与主审实测结果（`2348E6DD…`/`E2987FD3…`、`local/issue4-20261013-072458977-278b0bee/result.json`）未改动、未覆盖。
- `local/`：本轮新增 3 个 `issue4-controls-*` 结果目录（252,530 字节）；`local/issue4-*` 合计 291 目录 / 71,293,292 字节，**未删除、未改名、未搬移任何既有项**。`build/` 242,080,690 字节 / 3,980 文件，共享 `build/EtgMultiplayerMod.dll` 仍为 `45B9E65344C90016B56CFCECCC111D36BC3C4AB0A6F8070FB8C7209AB613A837`（本轮断言未改）。
- 冻结身份：套件 `F82A8058E654228E8D1BAF3B626D3CDB2CEACF23EFBB1CBF21FA95AD16F1A1E6`（31,994 字节）；工具与入口身份由结果内 `implementationProvenance` 逐次记录（工具仍 `01482AB8…`）。本文件 SHA 见文末。
- 边界不变：真实编译通过**只是编译资格**；未 `commit/push`、未改共享 current/台账、未部署、未跑 native/game，#4 开放。

## 13. F13 拒删条件返工（删除准入与单层控，2026-10-13）

主审用真实原文 AST 指出 F12 的致命缺口：`Assert-AllChildrenExited` 确实在 finally 里、确实把 `cleanupOk` 置假，**但 catch 只改旗标，后面的 try 仍然摘 link 并递归删除**——实测 `mockDeleteCalls=1`，即"状态失败但已经删了"。本节记录该缺口的修复、修复过程中的真实事故与现在的证据边界。

### 13.1 单一删除准入（先判决，后动手）

- finally 重写为**一次判决、其后才允许任何破坏性动作**：先登记（含 `-SyntheticUnprovenChild` 的合成记录），再依次求值 `Assert-AllChildrenExited`、`Assert-NoLiveDescendants`、`Get-TreeStat`、测量/清理合成开关、`Assert-Under`+`Assert-NoReparseAncestors`+`Assert-CleanupAdmissible`；**只要 `$blocked` 非空就一次也不删**（不摘 link、不递归），只记录 `deletionAdmission.performed=0 / refused=true / blocked=[...]` 并以非 0 退出。
- 删除路径与准入路径**互斥且顺序固定**：判决在 `if ($blocked.Count -eq 0)` 之内，删除在另一个 `if ($blocked.Count -eq 0)` 之内，`performed` 只在实际执行 `Remove-Item` 时自增。
- 真实删除入口的负控（不是单独调用断言函数）：`suite-unproven-child-blocks-deletion` 真实自跑 `-SkipRealCompile -SyntheticUnprovenChild -NestedControl` → `ok=false`、**`performed=0`**、`refused=true`、`blocked=children:ROUND_CHILD_NOT_EXITED: synthetic-unproven:12345 | fixture-not-empty`、夹具**真实残留**（`afterBytes=1558426`），结果 `local/issue4-controls-20261013-083241498-26a29f9f/result.json`。
- 合法终态正控：`suite-legal-terminal-deletes-fixture`（`-SkipRealCompile -NestedControl`）→ `ok=true`、**`performed=1`**、夹具真的消失，结果 `local/issue4-controls-20261013-083309791-932cfa20/result.json`。
- 合成记录与真实未退出**独立区分**：合成条目带 `synthetic=true` 且只声明 `exited=false`，套件断言"恰有一条被标记为合成"，不把 `pid=12345` 当 OS 事实；真实子进程的 `exited/exit` 一律来自 `Start-Process` 句柄的 `HasExited/ExitCode`。**未覆盖边界**：本轮没有制造"真实且杀不死的子进程"，真实未退出路径由超时负控（`exited=true` 但 `timedOut=true`）与门禁的合成条目共同界定，不声称已测过不可杀进程。

### 13.2 子进程：Hidden、后代、有界排空

- `-NoNewWindow` 改为 `-WindowStyle Hidden`（不再依赖可见控制台）。
- 每个子进程在退出后查询 `Win32_Process(ParentProcessId=<pid>)` 记录**已知后代**；查询失败返回 `-1` 即 UNKNOWN，**UNKNOWN 视为有后代并阻止删除**；已知后代仍存活同样阻止删除。父 PID 退出不再被当作"它启动的东西都没了"。
- 输出日志只在子进程**已证明终态**后才有界读取（最多 3 次、每次间隔 200ms）；未证明终态的子进程其日志**既不读也不删**（`logsRetained=true`），避免读/删正在写入的文件。

### 13.3 真实事故：单层控缺参数声明导致自递归（TEST_HANG）

- 主审先于本人读到实际 PID 链：`34372 → 3532 → 33900 → 21720`（创建 08:21:09 / 08:22:48 / 08:24:30 / 08:25:18），四者均为同一脚本且带 `-NestedControl`。
- **根因**：`Invoke-Control` 已用 `-NestedControl` 调用自身，但 `param(...)` **漏声明**该开关 → 子进程收不到该形参、守卫条件恒假 → 单层控退化为无限递归。主审消息 `msg_eaf3da8ddfcc` 精确指出这一点。
- 处置（含一次不当操作，如实记录）：本人先前用"命令行含脚本名 + 30 分钟"的宽范围筛选批杀 5 个进程，主审 `msg_978564c7a5b3` 指出**这不是本轮所有权的精确证明**；随后改为逐 PID 记录 `PID/PPID/CREATED/CMD` 后按精确 PID 终止，并复核归零。宽范围批杀**不得**再作为所有权证据。
- 另有一次错误尝试：加 `ISSUE4_SUITE_NESTED` 环境变量旁路守卫，主审明确要求**不得新增环境旁路掩盖问题**，已完全移除（当前文件中该标识 0 处），只保留正确声明并传递的 `-NestedControl`，递归层数限制为**单层**。
- 递归期间产生的结果目录**保留为失败回执**（未扫前缀清场）；本轮的 Temp 夹具按项核对后删除：08:06–08:09 批 26 个 / 39,082,992 字节、08:21–08:28 批 40 个 / 58,737,294 字节、末尾 2 个 / 3,085,514 字节。
- 先跑**最小已界定控**（`-SkipRealCompile -NestedControl`，单层、不进同一组）：`PASS controls=31 checks=93`，35s，`exit=0`（`local/issue4-controls-20261013-082935867-3346448d/result.json`），确认不再自递归后才跑完整矩阵。

### 13.4 嵌套失败夹具的清理也受同一准入约束

- 父套件不再对嵌套失败夹具直接 `Recurse`：每个嵌套控制先取**本轮自己的账本条目**（同名子进程），要求 `exited=true` 且 `descendants` 查询为空，再核对 `%TEMP%` 边界、祖先无重解析、子树无重解析，最后逐项删除并复验。没有独立证明就不删。
- 本轮 `local/` 只新增结果目录（19 个 `issue4-controls-*`，含递归期失败回执），**未删除、未改名、未搬移任何既有项**；`local/issue4-*` 合计 1,393 目录（递归期回执包含在内），旧候选 DLL 与 F8–F12 结果全部保留。

### 13.5 本轮结果与冻结身份

- 命令：`pwsh -NoProfile -File tests/test_build_review_candidate.ps1` → `PASS controls=36 checks=133 verdict=COMPILED 55EE6D3DA4556301DA6B66A9D9E5EE47C85A5E2753B3E8A139A4BFDC4B774EF7`，`exit=0`，145s，单层（无递归）；结果 `local/issue4-controls-20261013-083127665-bda93b06/result.json`（34,424 字节，`B3A471D0E78F8916251CD0B973D6490F3CD823EC212BFDF49FF86F87642B64BC`）。
- 36 个子进程全部有真实 PID 且全部 `exited=true`，后代查询合计 0 条存活；`deletionAdmission.performed=1 / refused=false / blocked=0`；夹具 `1,558,426 字节 / 428 文件 → 0 / 0`，`residual` 空；`%TEMP%\issue4-*` 残留 **0**。
- 冻结身份：套件 `1643DF7899F5B16620E350B3035D7DFA67F6E8ED22FD6E481FB0746CB7147B10`（36,740 字节）；工具本体**未改**，仍 `01482AB8967C26A56B27B42B2FF9222C3549F236262DF4D2EADF55499B8DEAC5`（44,561 字节），正常私有全编译回执（主审 `90774D96…`）保留不动；F12 的 34/112 与主审实测结果作为历史保留，未被本节覆盖。
- 共享 `build/EtgMultiplayerMod.dll` 当前为 `C147F62AF8674EAF053CD5649BF9AEF781DBC5306740B30C2115766D7FA29FB9`（本轮开始时为 `45B9E653…`），由其它进程更新，**非本次私有产物**，本轮套件内断言它在运行期间未被修改。
- 边界不变：编译通过只是编译资格；未 `commit/push`、未改共享 current/台账、未部署、未跑 native/game，#4 开放。

## 14. F14 排空证据并入门禁（2026-10-13）

主审用真实原文 AST 给出反例：套件 `1643DF78…` 的 `Assert-AllChildrenExited` **只检查 `exited`**，不核输出读取证据；合成 child `12345`（`exited=true`/`drained=false`/`descendants=[]`）下 `mockDeletes=1`、`cleanupOk=true`、`blocked=[]`，真实 0 文件 0 字节。另指出 `Invoke-Control` 三次日志读失败后仍**无条件** `Remove-Item` 日志，嵌套根回收只看 outer `entry.exited` + 一次空 descendant 查询。本节记录修复、修复中被真实运行打出的两个新问题，以及现在的证据边界。

### 14.1 排空证据成为删除与通过的双门禁

- `Assert-AllChildrenExited` 不再只看 `exited`：逐条要求 **有效 PID（>0）→ 终态 `exited=true` → `exit` 已知 → `drained=true`**，任一不成立即把 `ROUND_CHILD_PID_INVALID / ROUND_CHILD_NOT_EXITED / ROUND_CHILD_EXIT_UNKNOWN / ROUND_CHILD_DRAIN_UNKNOWN` 计入 `$blocked`。`$blocked` 非空 ⇒ 一次也不删（沿用 F13 的单一判决：判决与删除各在独立 `if ($blocked.Count -eq 0)` 内，`performed` 只在实际 `Remove-Item` 时自增），且套件非 0。**没有第四条删除路径**：新场景全部复用同一准入函数与 `roundChildren` 记录结构。
- 读失败不再"置旗标后继续删"：`drained=false` 时日志**保留**（`logsRetained=true`）并记 `drainError`，只在实际排空成功时才删日志。
- 三个不同 setup（都是真实删除入口，不是单独调用断言函数）：
  - **终态已知但 drain=false**：`-SyntheticUndrainedChild` 注入 `synthetic-undrained`（`exited=true`/`exit=0`/`drained=false`/`logsRetained=true`）→ `FAIL checks=93 reason=SUITE_CLEANUP_NOT_CLEAN`、**`performed=0`**、`refused=true`、`blocked=children:ROUND_CHILD_DRAIN_UNKNOWN: synthetic-undrained:54321 | fixture-not-empty`、夹具**真实残留**（结果 `local/issue4-controls-20261013-090003507-2ca9a05b`）。这正是主审的反例，现在被拒。
  - **真实入口读取失败**：`-SyntheticDrainFailure` 把**真实子进程**的输出日志替换成一个同名目录，使真实 `ReadAllText` 必然失败（作用于本轮恰好一个 child）→ 该 child 记录 `exited=true`、**有效 PID**、`synthetic` 未置、`drained=false`、`logsRetained=true`，整轮 `performed=0`、`blocked` 含 `ROUND_CHILD_DRAIN_UNKNOWN`、夹具真实残留（父套件控制 `suite-real-drain-failure-blocks-deletion`）。
  - **合法 drain=true**：`suite-legal-terminal-deletes-fixture` → `performed=1`，夹具真的消失。
- 合成记录与真实子进程独立区分：`synthetic=true` 的记录只声明"不要把它当 OS 事实"，真实子进程的 `exited/exit` 一律来自 `Start-Process` 句柄。**未覆盖边界**：本轮仍未制造"真实且杀不死的子进程"，不声称测过。

### 14.2 嵌套回收改看子运行自己的记录

- 父套件不再只看自己那条 outer `entry`：递归删除前读**子运行结果里的 `roundChildren`**，逐条要求真实 child 有有效 PID / 终态 / `drained`；**只有显式 `synthetic=true` 的记录可以在测试自回收阶段排除，且排除动作本身写进 `nestedObservations`**；真实未知**不排除**且**不穿透删除**，观察结果照实记录。
- 本轮 `nestedObservations`：cleanup-failure（31 children，removed=true）、measure-failure（31，true）、unproven-child（32，`syntheticExcluded=synthetic-unproven:12345`，true）、undrained-child（32，`syntheticExcluded=synthetic-undrained:54321`，true）、**real-drain-failure（1 children，`unproven=mirror-plan-only:27380`，`removed=false`）**——最后一项就是门禁生效的直接证据：真实未排空 child 让递归删除被拒。

### 14.3 真实运行打出的两个新问题（都是被套件自己抓住的）

- **子日志读取竞态**：父进程在 `WaitForExit` 后立刻读子日志，曾读到尚未刷新的空文件，导致真实 `FAIL … SUITE_CLEANUP_NOT_CLEAN` 被误判为"输出里没有该 token"（`suite-cleanup-failure-is-nonzero` 单跑 93 断言正常、在父套件里失败）。修法：排空前先做**有界稳定性轮询**（最多 10 次 × 100ms，要求连续两次尺寸相同，`drainStable`），尺寸始终不稳则该 child `drained=false` 并保留日志；仍然只读已证明终态的子进程。
- **诊断断言依赖"src 干净"**：`compiler-error-visible` 原断言 `diagnostics[0]` 命中 `synthetic-broken.cs(行,列)`。真实运行中别的所有者 WIP 让 `src/EtgMultiplayerActiveEffects.cs(1289,58): error CS0127` 先进了诊断列表（共 16 条），断言因此假失败。改为在**全部** `error CS\d+` 诊断里查找合成文件，仍然要求带文件/行/列，不再要求它是第一条。

### 14.4 结果、身份与容量

- 最小已界定控：`pwsh -NoProfile -File tests/test_build_review_candidate.ps1 -SkipRealCompile -NestedControl -SyntheticUndrainedChild` → `FAIL checks=93 reason=SUITE_CLEANUP_NOT_CLEAN`，exit 1，**单层**（不再自动递归）。
- 完整：`pwsh -NoProfile -File tests/test_build_review_candidate.ps1` → `PASS controls=38 checks=158 verdict=COMPILED 7D1F1B89B4BCAD873F7D65E233704F97949B6CAD6839AE93D5091A1113B9E4A8`，exit 0，221s；结果 `local/issue4-controls-20261013-091403362-bd44828d/result.json`（38,843 字节，`23A788AD4ABC3AC8EF5244E862E677A598B1F752C22AC69C2BE3A5F539118A8D`）。
- 该轮：`roundChildren=38` 全部 `drained=true`、`logsRetained=0`；`deletionAdmission.performed=1 / refused=false / blocked=[]`；夹具 `1,698,772 字节 / 428 文件 → 0 / 0`；`tempFixtureCount` 前后均为 0。
- 冻结身份：套件 `22DF7523E8801ACC65DA849B380889D8C7F43E244C021FA3D293022233584395`（44,537 字节）；工具本体**未改**，仍 `01482AB8967C26A56B27B42B2FF9222C3549F236262DF4D2EADF55499B8DEAC5`。
- 本轮自己的 Temp 残留逐项核对（在 `%TEMP%` 下、祖先无重解析、子树无重解析、无路径落在其下的存活进程）后按**精确 GUID 路径**删除：10 个目录 / **13,531,659 字节 → 0**，`issue4-controls-*` 剩余 0。旧 candidate DLL、旧 Temp/local/build 一律未动、未扫前缀清场。
- 边界：F13 的 36 控/133 只是**历史 worker 结果**，递归 TEST_HANG 与宽筛 kill 的来源/影响仍记 UNKNOWN，不用最后的绿抹掉；工具正常保留主审 comment346，未重做成隔离操作，未代跑 #7 被 policy 拒绝的动作；未 `commit/push`、未改共享 current/台账、未部署、未跑 native/game，#4 开放。

## 15. B/J 联合整文件提交资格（只读核对，2026-10-13；本节经 F16 事实更正）

本节是**只读**核对：不跑编译/测试、不建临时目录、不删产物、不改任何 `src`/runner/tools/台账/current。基线 `HEAD=c8ca976117db6826c5468088f832014848a57fdb`。回答"B 房间诊断与 J 预算时钟共用 `src/EtgMultiplayerMod.cs`，整文件提交时会不会夹带未审核的另一侧"，并**更正上一版 §15 的三处事实错误**（hunk 数当行数、编译回执绑定范围、联合清单计数与所有权）。

### 15.1 Mod.cs 差异归属（真实 hunk 统计 + 逐行归属）

**更正**：上一版把 `--numstat` 的 29/26 **行数**写成了"29 块"，这是把行数当块数。真实统计：

- `git diff HEAD -- src/EtgMultiplayerMod.cs` = **13 个 hunk**，`--numstat` = **29 增 / 26 删**。
- 逐行归属（按行内容分类，非按 hunk）：**B = +3/-0**（`InitRoomVisibilityDiagnostics();`、`// Issue #21 取证：房间处理 gate/脚点/visibility/遮挡四轴的有界只读汇总（默认关）。`、`TickRoomVisibilityDiagnostic();`）；**J = +26/-26**（全部是 `workGovernor.BeginFrame/Enter/Exit/EndFrame` 的时间源由 `Time.realtimeSinceStartup * 1000.0` 换成 `System.Diagnostics.Stopwatch.GetTimestamp()` 派生值，覆盖 `PhaseOther/Receive/Control/State/Business/Mesh/Index/Create` 与帧首尾）；**第三方未归属 = 0**。
- 29 = 3(B) + 26(J)，26 删全为 J 的旧时间源，与 `--numstat` 逐字吻合。hunk 归属上 hunk1 为 B 单行、hunk7 为 B 与 J 混合，其余 11 个 hunk 全属 J，所以**按 hunk 分类会误判**，本表以逐行为准。
- J 有意保留 `profileFrameStart = Time.realtimeSinceStartup` 给 `ProfileFrame(...)`（Unity 时钟），只把 governor 换成单调时钟，属 J 的既定取舍，不是漏改。

### 15.2 其余联合文件的归属

- **B**：`src/EtgMultiplayerRooms.cs`（162 增 / 4 删）全部是 #21 房间处理 gate 四分支的取证接线与 `PatchRoomHook` 重构，含 `Issue #21` 注释，0 处涉及 governor/Stopwatch；新增 `src/EtgMultiplayerRoomVisibilityDiagnostics.cs`（24,536B）为 #21 新文件。
- **J9 产品 9 件**：`WorkScheduler`、`Mod`、`World`、`Projectiles`、`GoopBaseline`、`Blanks`、`CannonbalrogSmokeHost`、`MineFlayerTrailHost`、`DemonWallDeathHost`。其中 7 件是**机械时间源替换**（World 9/9、Projectiles 2/2、GoopBaseline 5/5、Blanks 1/1、三件 Host 各 4/4，全部只动 `Time.realtimeSinceStartup`→`Stopwatch`）；`WorkScheduler` 是唯一带真实逻辑的 J 改动：抽出 `PublishCreatePeakAndRearm()` 并由 `BeginFrame` 也调用，用于"提前结束的帧"重新武装每帧创建配额（注释指向 `docs/current/issue8-dsh-clock-budget-review-20261013.md`）。

### 15.3 与主审现有源绑定的逐字节比对

| 路径 | 主审绑定（来源） | 本轮实测 | 结论 |
|---|---|---|---|
| `src/EtgMultiplayerMod.cs` | `E2B54D89…BECC2`（#4/346） | 同 | **一致** |
| `src/EtgMultiplayerRooms.cs` | `98725AD7…AA766`（#4/346） | 同 | **一致** |
| `src/EtgMultiplayerRoomVisibilityDiagnostics.cs` | `EAC84C74…8F51C`（#4/346） | 同 | **一致** |
| `src/EtgMultiplayerWorkScheduler.cs` | `1ABC739C…00DC2D4`（#4/346） | 同 | **一致** |
| `src/EtgMultiplayerProtocol.cs` | `70171C7A…06213`（#4/346，132 未提交候选） | 同 | 一致，但**不纳入**本联合候选 |
| `tests/test_room_visibility_authority.ps1` | `01146675…BAF2F70`（#21/340 主审复跑 runner） | 同 | **一致** |
| `tests/run_work_governor_review.ps1` | `24132484…8B7EA2`（#8/367 J10 最终字节） | 同 | **一致** |

即：共享 `Mod.cs`、B 的两个产品文件、J 的调度器、B 的 runner 与 J 的 driver **都与主审自己验过的字节完全相同**，两侧没有互相夹带。

### 15.4 主审私有全量编译回执的真实绑定范围（**本节更正上一版的错误结论**）

读的是真实 JSON `local/issue4-20261013-072458977-278b0bee/result.json`（438,394B，`SHA256=5303C84D54795D037CA83F48E619EFD1EFCA9FD4B324727A480AFF9E963E42F0`），不是 comment 里的摘要列表。

**三阶段身份记录**（该 JSON 的顶层键为 `identityBefore` / `identityAfter` / `identityFence`，没有 `identityFinal`）：

| 阶段 | sources 行数 | 字节 | digest | missing |
|---|---|---|---|---|
| `identityBefore` | **301** | 7,858,797 | `630DFB781A4367D41CCE7509AAC496F5B1C82B59ED7DB333EDE35291172B77EB` | 0 |
| `identityAfter` | **301** | 7,858,797 | 同 | 0 |
| `identityFence` | **301** | 7,858,797 | 同 | 0 |

即：**每个阶段都逐项记录了全部 301 个源文件的 `name/path/state/bytes/sha256`**，`moved=0`。同回执另含 `resources=63/18,389B`、`references=17/14,384,640B`，以及 `entry D2DC93E5710859AF9A401C44993CCDA62008CB1F532B22FBC013EC66B5BE5174`(5,080B)、`tool 01482AB8967C26A56B27B42B2FF9222C3549F236262DF4D2EADF55499B8DEAC5`(44,561B)、`runner 2B0FADEF58BA077492698126297459543BD58C20F3FCBDA4BA28BDEC9F0EA8D9`(24,032B)、`compiler 46809206887326D2D24DB1EFF1F3064DE972C3451ABE766B49111450A5E08E00`(2,569,832B)、`shell 362A356CE7F0940EC74F73A8FC2C990A2CC24A38A11C90BBD8ECA947110AD139`(301,368B)；`cases[0]` = `pid 3692 / waited True / terminal EXITED / exit 0 / drained True / diagnostics 0`。

**联合 11 个产品与回执逐项比对**（`identityBefore` 行 sha256 与本轮现场 `Get-FileHash`）：

| # | 路径 | bytes | 回执 before/after/fence 均含 | 与当前字节相同 |
|---|---|---|---|---|
| 1 | `src/EtgMultiplayerMod.cs` | 448,488 | 是 | **是** `E2B54D89…BECC2` |
| 2 | `src/EtgMultiplayerRoomVisibilityDiagnostics.cs` | 24,536 | 是 | **是** `EAC84C74…8F51C` |
| 3 | `src/EtgMultiplayerRooms.cs` | 49,180 | 是 | **是** `98725AD7…AA766` |
| 4 | `src/EtgMultiplayerWorkScheduler.cs` | 57,580 | 是 | **是** `1ABC739C…00DC2D4` |
| 5 | `src/EtgMultiplayerWorld.cs` | 87,714 | 是 | **是** `011A77AC…F4F87` |
| 6 | `src/EtgMultiplayerProjectiles.cs` | 80,291 | 是 | **是** `9511A016…9A1A9F` |
| 7 | `src/EtgMultiplayerGoopBaseline.cs` | 108,721 | 是 | **是** `5E97F7F3…426058` |
| 8 | `src/EtgMultiplayerBlanks.cs` | 63,685 | 是 | **是** `634EAD92…8BB9B3` |
| 9 | `src/EtgMultiplayerCannonbalrogSmokeHost.cs` | 9,303 | 是 | **是** `B357EDAF…BECEB137` |
| 10 | `src/EtgMultiplayerMineFlayerTrailHost.cs` | 8,159 | 是 | **是** `DDDFC563…8F04B5CF` |
| 11 | `src/EtgMultiplayerDemonWallDeathHost.cs` | 8,303 | 是 | **是** `00F6FBDB…7765D0F` |

11/11 在三个阶段全部命中且与当前字节相同（合计 945,960B）。**因此上一版 §15.4 的结论"只有 comment 里突出的 5 个文件有绑定、World/Projectiles/GoopBaseline/Blanks/三件 Host 等没有被逐个绑定"是事实错误**：该错误来自按 comment 的摘要清单推断缺输入，而没有读 JSON 的真实 `rows`。本节以 JSON 实测为准。

**仍然成立、但必须精确表述的部分**：该回执是**冻结版本**编译，只对它当时编译的字节有效。自该回执以来，`src` 中内容发生变化的文件恰好 **4 个**：`EtgMultiplayerActiveEffects.cs`、`EtgMultiplayerAuthoredAudioPlayback.cs`、`EtgMultiplayerProjectileReflectionCallers.cs`、`EtgMultiplayerProjectileReflectionNative.cs`——**均不在本联合候选内**。当前 `src/*.cs` 仍是 301 个文件、总字节 **7,900,696**（回执为 301/7,858,797，差 41,899B）。所以正确表述是：**回执对联合 11 产品及当时全部 301 个源文件都是逐个绑定的，且这 11 个至今字节未变，编译资格继续有效；但"冻结版本编译通过"不等于"整个当前 WIP 已被验证"**——那 4 个变化文件与其余全部未提交路径（见 §15.6）都不在该回执范围内。不为刷资格重绑旧证据、不改字节。

### 15.5 联合候选精确路径（**计数更正**：产品 11 项、测试/driver 10 项，合计 21 项）

产品（**11**）：
- `src/EtgMultiplayerMod.cs` 448,488B `E2B54D89466621D26B7E319D9533B2AD5A875343B3E08058D35AD1EF1D1BECC2`
- `src/EtgMultiplayerRoomVisibilityDiagnostics.cs` 24,536B `EAC84C746229BA85DC8BD6A7570E3312925A542E12A409852C01C2942386F51C`
- `src/EtgMultiplayerRooms.cs` 49,180B `98725AD78E8C81833AB1A3FF50892AD8042538E2C45CB0004349F165263AA766`
- `src/EtgMultiplayerWorkScheduler.cs` 57,580B `1ABC739CC8627FDB7ED6A1C41CF3094EF01BF4C34D113153F0621D00300DC2D4`
- `src/EtgMultiplayerWorld.cs` 87,714B `011A77AC65888A60DDDDE264B53D31EC687504B8DF17530F5A8C03EF6EEF4F87`
- `src/EtgMultiplayerProjectiles.cs` 80,291B `9511A016AAF557F0373EFA52D0D152CB4793AE2A1A7A547BF6981D643C9A1A9F`
- `src/EtgMultiplayerGoopBaseline.cs` 108,721B `5E97F7F36AE55448A62DE79DFCA62F77E1BAACC71830F4A03927413667426058`
- `src/EtgMultiplayerBlanks.cs` 63,685B `634EAD929B225050A29C863988CFE39D5FDDBA81057068D7853204766B8BB9B3`
- `src/EtgMultiplayerCannonbalrogSmokeHost.cs` 9,303B `B357EDAF06DD639C05D165925143F71FC4BB922B18E3D627433DE484BECEB137`
- `src/EtgMultiplayerMineFlayerTrailHost.cs` 8,159B `DDDFC563D0F8B56B76D2324DAC5C1BD4961D8842D51F9EF99CED9A6F8F04B5CF`
- `src/EtgMultiplayerDemonWallDeathHost.cs` 8,303B `00F6FBDBF8B42AC897290EFACB7E2AAE97388CF9FC7F5432AB562C46B7765D0F`

测试/driver（**10**）：
- `tests/RoomVisibilityDiagnosticsTests.cs` 53,181B `0E1842FE7C78A142307F6AD4D4AEF59C232C5B50C39E4506DB1472D52449183A`
- `tests/RoomVisibilityAuthorityTests.cs` 25,066B `AB4E8B39C9A2648A9F410961E4AFC89CC070150F94A7264CC67114B8BA89BEAF`
- `tests/RoomVisibilityStubs.cs` 12,144B `C10ED4BA3284187CE4B414D433886455A199164AD7910298251D82CC4682EEDD`
- `tests/test_room_visibility_authority.ps1` 40,543B `01146675E2D401FFBAC61B9FB9E96B0FDAC162BB70336ADFEC594233EBAF2F70`
- `tests/WorkGovernorClockTests.cs` 5,727B `E97E57DEB626AE631774B60EBB94617CE38553F451A76E10F93B0A74E38DED35`
- `tests/WorkGovernorClockBudgetTests.cs` 22,073B `262CC14083503B10F9FA36B1BFA0360AF1FB1CD9BEA3073F0F0045C59DE52C36`
- `tests/test_work_governor_clocks.ps1` 14,940B `F2AD5DA08BAD4329BEB7241956F69CE7F76DE7B45C8D8B50DA1454470CF76DEB`
- `tests/test_work_governor_clockbudget.ps1` 38,628B `63A5315A65335A70674B66D0594C047038132AD23D36C9641F9A50A220202DF4`
- `tests/test_work_governor_reporting.ps1` 12,887B `4CFAF3F535F7E7B2683C6D93641C7AA0FFA27F64B8DAB44B9BB4756937C0C524`
- `tests/run_work_governor_review.ps1` 50,692B `241324846DA7CC88169CB68F38341A599CF952045F84E6DB88CF31B8F98B7EA2`

21 项身份在两次只读读取间完全一致（聚合 `CDDC77436DC65DBBAA91A10E84C99DE1092D7585E9DEE1BA629DDBBFCDE951D8`），本轮未改动其中任何字节。共享文件只列一次（`src/EtgMultiplayerMod.cs`）。

### 15.6 所有权更正与当前 WIP 事实（**按 git status 实列，不回退任何一侧**）

**更正**：上一版 §15.6 把 C 写成"日志抓取工具"、把音频写成 G 的未提交改动，均与实际所有权不符。按当前事实：

- **C = `src/EtgMultiplayerActiveEffects.cs`**（主动道具结果；`tests/ActiveItemAuthorityTests.cs`、`tests/test_active_item_authority.ps1`、`docs/current/issue6-dsh-active-result-review-20261013.md`）。日志抓取工具（`tools/fetch_diagnostic_log.ps1` 等）**已提交**，不属未提交 WIP。
- **H = 音频**：`src/EtgMultiplayerAuthoredAudioPlayback.cs` 与 `tests/AuthoredAudioWorldRouteTests.cs`、`tests/test_authored_audio_world_route.ps1`，且**已由 `c643c29 fix: 恢复音频待办并公平调度发声租约 refs #13` 同步**（`src` 侧现为干净）。不得再写成"G 的未提交音频"。
- **G = `src/EtgMultiplayerCompanions.cs`、`src/EtgMultiplayerCompanionsWire.cs`** 与 `src/EtgMultiplayerProtocol.cs`（Revision 132 候选）；协议面属跨组共享，不随本联合候选提交。
- **A = `src/EtgMultiplayerProjectileReflection*.cs`**（Callers/Native/Handoff/Replicas/Transport）与其测试/driver。
- **E = `src/EtgMultiplayerGoop.cs`、`src/EtgMultiplayerGoopWire.cs`、`src/EtgMultiplayerGoopBaseline.cs`**（GoopBaseline 同时是 J9 时钟件，见 §15.2）。
- **用户 WIP**：`src/EtgMultiplayerRoomPresentation.cs`（不自动收入 B）。
- 当前 `git status --porcelain` 共 **69 项**（36 modified + 33 untracked），其中 `src` 修改 22 个文件、`tests` 修改 14 个文件、未跟踪文档 11 份与未跟踪 `src/EtgMultiplayerRoomVisibilityDiagnostics.cs`、未跟踪 tests/tools 多项（完整清单以现场 `git status` 为准，本节不逐项复写以免与现场漂移）。本联合候选只取 §15.5 的 21 项，其余**只读、不纳入、不触碰、不回退**。

### 15.7 磁盘复查（实际哈希读数，不用旧结论顶替）

- 正式插件 `..\BepInEx\plugins\EtgMultiplayerMod.dll` 3,824,640B `0305E2F29D0D5BC2D56F48C287A15E9AF8AE3047823432C82F38023DBF696293`——与 #4/346 一致，未变。
- 共享 `build\EtgMultiplayerMod.dll` 3,878,400B `38172EAAA83E2B504941B2055ECC32378696947D4C717A29A1445E2B4E2E3373`，mtime `2026-10-13T01:08:46.2421908Z`——**已不是 #4/346 记录的 `45B9E653…`（mtime 2026-10-12T23:06:00Z）**，即共享 build 在两次核对之间又被写过一次，来源仍未知。本轮不覆盖、不当已接受、不据此宣称任何资格。
- 本轮无部署授权：未部署、未启游戏、未执行原生方法体。

### 15.8 能力边界（不得由本节外推）

- 正常源绑定编译与普通 CLR 受控替身测试**不等于**当前所有机制的原生接受。B 侧 `hostLimited=3` 只证明 Harmony 安装身份，那 3 条产品 prefix 在普通 CLR 因 Unity ECall 限制未执行；J 侧 18 clocks / 43 reporting+14 变异 / clockbudget baseline+3 变异+长时钟合成数学都是离线正常路径与合成负载，不是整插件 `Update` 原生耗时；J10 只接受正常与清理写失败两条路径。
- §15.4 的编译回执本身是**主审自己跑的私有候选编译**，其 `cases[0]` 只覆盖一条正常编译路径（`exit 0`、`diagnostics 0`），不含原生执行。
- 四端、真实 Steam、默认 D3D11 的 ABBA、黑屏因果仍 **open**。
- F14 的递归 TEST_HANG 与宽筛 kill 的来源/影响仍记 UNKNOWN，原记录原样保留；F14 的 38 控/158 断言是**worker 自报**，本次只读审核**不**把它转换为主审接受。
- 本轮未 commit/push、未改共享 current/台账、未改任何 `src`/runner/tools，#4 与 #8/#21 均保持开放。
