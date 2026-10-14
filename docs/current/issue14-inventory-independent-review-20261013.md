# #14 I14/I15 机制目录：21 路径独立只读审查（2026-10-13）

**一句话**：§17.2 的 20 个可提交路径 **SHA256 全部逐字节吻合**，工具与 runner 的关键门（写一次输出、
nonce 归属、reparse 门、子进程终态、漂移即失败）在源码层面确实存在；但我找到 **6 处可靠缺口**，
其中 **G1 会让主审按 §17.4 复跑时对不上数**，**G2/G3/G4 是 reparse 与漂移检测的真实空白**。

> 本文档为**纯只读静态审查**：不改原工具/runner/产品/fixtures/ledger/current，不编译、不测试、
> 不建 Temp、不删除、不部署、不 push。**源码静态不是运行通过**——所有计数都是静态计数，
> 不是执行结果。

---

## 1. 源身份（读前 / 读后）

| 角色 | 路径 | 字节 | SHA256 |
|---|---|---|---|
| 工具 | `tools/inventory_sync_mechanisms.ps1` | 77402 | `935E67AE7C675C75334A5BBB98ED09ACA20D7953B1783E948F807A5A57B4C3DE` |
| runner | `tests/test_inventory_sync_mechanisms.ps1` | 144240 | `6339E823F5A99E3A123CF4763C31923B3A31A886D84F02C0999066509ECB8572` |
| 目录文档 | `docs/current/issue14-dsh-mechanism-inventory-20261013.md` | 93522 | `E48AD85A63F02DDBF83AE473BC9E93C5E4EB5FFB1EF24E6FDF42057ED0BB4DAC` |
| 夹具树 | `tests/fixtures/sync-mechanism-inventory-20261013/**` | 18 文件 / 33075 | （逐条见 §2） |

**读后**：见 §8。本轮**只新建本文档**。

### 1.1 CodeGraph 前置

`codegraph explore "inventory_sync_mechanisms FrozenInputs FreezeInputs Safety Temp cleanup output path"`
返回 81 符号 / 5 文件，但命中面是 `tools/gitea_sync.py`、`tools/variant_inventory/`、
`tools/audio_inventory/`、`src/EtgMultiplayerGoopWire.cs` —— **索引不覆盖本次两个 `.ps1`**
（`.codegraph` 索引 mtime 2026-09-14，早于 I9/I12/I14 工作）。已按规则先查后用，不重建索引。

---

## 2. §17.2 的 21 路径逐条核验（**20/20 全对**）

| # | 路径 | 文档字节 | 实测 | SHA256 |
|---|---|---|---|---|
| 1 | `tools/inventory_sync_mechanisms.ps1` | 77,402 | 77402 | ✅ 完全一致 |
| 2 | `tests/test_inventory_sync_mechanisms.ps1` | 144,240 | 144240 | ✅ |
| 3 | `…/model/FixturePlugin.cs` | 2,519 | 2519 | ✅ |
| 4 | `…/model/FixtureNativeHooks.cs` | 2,647 | 2647 | ✅ |
| 5 | `…/model/FixtureNativeIdentity.cs` | 6,128 | 6128 | ✅ |
| 6 | `…/model/FixtureState.cs` | 1,047 | 1047 | ✅ |
| 7 | `…/model/FixtureWire.cs` | 471 | 471 | ✅ |
| 8 | `…/model/FixtureShared.cs` | 817 | 817 | ✅ |
| 9 | `…/native/FixtureNative.cs` | 3,948 | 3948 | ✅ |
| 10 | `…/native/FixtureNativeSecond.cs` | 1,279 | 1279 | ✅ |
| 11 | `…/native/ScopeCorrectLibrary.cs` | 640 | 640 | ✅ |
| 12 | `…/native/ScopeWrongLibrary.cs` | 587 | 587 | ✅ |
| 13 | `…/native/ScopeHiddenLibrary.cs` | 784 | 784 | ✅ |
| 14 | `…/native/ScopeDerived.cs` | 1,231 | 1231 | ✅ |
| 15 | `…/expected.json` | 1,590 | 1590 | ✅ |
| 16 | `…/identity-assertions.json` | 5,062 | 5062 | ✅ |
| 17 | `…/matrix.json` | 1,229 | 1229 | ✅ |
| 18 | `…/scope-model/matrix.json` | 1,212 | 1212 | ✅ |
| 19 | `…/scope-model/expected.json` | 493 | 493 | ✅ |
| 20 | `…/scope-model/model/FixtureScopeTargets.cs` | 1,391 | 1391 | ✅ |
| 21 | `docs/current/issue14-dsh-mechanism-inventory-20261013.md` | 不自记 | 93522 | 未跟踪（按设计） |

**结论**：`PATH-VERIFY ok=20 bad=0 total=20`。20 条**一条不差**，与文档表格逐字节吻合。

`git status`：四条全部 `??` 未跟踪，与文档标注一致：
`tools/inventory_sync_mechanisms.ps1`、`tests/test_inventory_sync_mechanisms.ps1`、
`tests/fixtures/sync-mechanism-inventory-20261013/`、`docs/current/issue14-…md`。

---

## 3. 正面确认（带真实锚点，不是复述）

| # | 结论 | 锚点 |
|---|---|---|
| V1 | 输出**写一次**，同名覆盖由内核拒绝 | `tools/inventory_sync_mechanisms.ps1:1114` `[IO.File]::Open($OutputPath, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write)` |
| V2 | 工具自声明"不是分母" | `tools:1124` `CONTRACT catalogIsNotDenominator=True coverageClaim=none partial=True denominatorKnown=False notCompletion=True` |
| V3 | limits 明确"文件级交集不是覆盖测量" | `tools:1096-1102`（第 5 条原文：`file-level intersections with the frozen matrix are NOT coverage measurements`） |
| V4 | 解析字段/协议号**没有**被当作已同步机制 | `tools:1096-1102` 第 2/3 条：运行时注册、反射、Unity 资产、序列化数据一律 `UNKNOWN`，**绝不推成"无实现"**；callsite / case label 只是静态证据，不证明机制会跑 |
| V5 | 围栏 before/after **都在**，漂移即失败 | before `tests:1183`；after `tests:1790`；`tests:1792` `$failures.Add('INPUT_FENCE_DRIFT: ' + …)` |
| V6 | 清理门是**六重**，任一不确定即拒删 | 直接 TEMP 子目录 `tests:300`；nonce+runId `tests:307`；祖先链 reparse `tests:318/327`；子树 reparse `tests:321-322/328`；**枚举出错=用途未知 → 拒删** `tests:329`；子进程终态 `tests:331-351`；活进程引用 `tests:361-372`；删后存在性复查 `tests:377-378` |
| V7 | 状态 PASS 但根没删 → 追加失败并非零退出 | `tests:1824-1826`；`tests:1847-1848` 的 `$bad` 还包含 `bytesAfterSource -eq 'unknown'`、`extraResidual -gt 0` |
| V8 | 冻结模式是**双遍全量采集 + 逐文件副本核对** | `tests:435-507`：`Get-SourceSetIdentity` 两遍（449/467）+ 每份副本 SHA 与第一遍比对（458-461）+ `stable` 要求 7 项计数全 0（480-481） |
| V9 | 依赖的 26MB 构建产物**不会误入库** | `git check-ignore -v` → `.gitignore:33 **/bin/` 命中；`tools/sync_audit` 下**零**未跟踪文件 |
| V10 | 夹具树未被本机改动 | 18 文件 / 33075 B，与文档一致 |

### 3.1 三组反例控的实际覆盖面（静态枚举）

| 模式 | 静态断言数 | 覆盖的真实反例 |
|---|---|---|
| `-FrozenProbe` | **7** | 静默镜像可判定（正控）、窗口内写文件被拒、**同尺寸改字节**被拒、**只改成员名**被拒、**新增文件**被拒、**删除文件**被拒、**旧单遍逻辑会接受 A/D 混合快照**（`tests:938-970`，主审原文反例的可执行复现） |
| `-SafetySelfTest` | **13** | 已存在输出根被拒、nonce 不符被拒、结果写一次、结果读回能发现分歧、**嵌套根**被拒、被占用清理 BLOCKED 且测真实残留、释放后可回收、围栏漂移可检测、**子进程有界等待**、**终态未知的子进程拒删**、额外根被回收、额外根失败被记录、额外根留给 finally |
| `-FreezeInputs`（主体） | **35** | 见 §4 G1。含 1 条冻结窗口断言 + 6 条真实产品断言 + 1 条**合成模型**断言 ×多、5 条 `legacy-*`（旧算法会误绑的可执行反例）、5 条负控、1 条子进程真实退出码 |

**重要**：`-FrozenProbe` 与 `-SafetySelfTest` 这两组控**不碰真实 `src/`、不跑工具、不跑 csc**
（`tests:876-877` 明写"只在合成镜像上验证…不写真实 src、不跑工具/编译器"），
所以它们是**低风险可随时复跑**的；`-FreezeInputs` 会真实扫描并复制整棵 `src/`。

---

## 4. 可靠缺口（逐条：真实函数 / 关键条件 / 最小复现）

### G1 —— 文档期望的 `-FreezeInputs` 检查数与冻结 runner 静态计数**差 1**（高）

- 文档声明：`docs:807`、`docs:919`、`docs:1064` 三处都写 `-FreezeInputs` → `checks=34 failures=0`。
- 静态计数：`tests:1165` 的 `if (-not $SafetySelfTest -and -not $FrozenProbe)` 块内共 **35** 条 `Assert-Check`，
  其中 **34 条 indent=8（无条件）**，**1 条 indent=12** 位于 `tests:1166` `if ($FreezeInputs)` 之内的
  `frozen-inputs-come-from-a-verified-stable-window`（`tests:1170`）。
- 对照：`-FrozenProbe` = 7（与文档一致）、`-SafetySelfTest` = 13（与文档一致）。
- 诊断：文档写的 34 恰好等于**无条件**条数，即"冻结窗口"这条断言加入后，§16.3/§17.4 的期望值**没有跟着加 1**。
- **影响**：主审按 §17.4 独立复跑 `-FreezeInputs`，终端会打 `checks=35`，与"期望 checks=34"不符 —— 
  这条**会被误判成失败**，而它其实只是期望值过期。
- 最小复现（纯静态，一步）：
  ```
  Select-String -Path tests/test_inventory_sync_mechanisms.ps1 -Pattern "Assert-Check\s+'" |
    Where-Object { $_.LineNumber -gt 1163 } | Measure-Object      # → 35
  ```
  或实跑一次读 `SYNC-MECHANISM-INVENTORY checks=`（`tests:1838`）。

### G2 —— 围栏只在**运行前后**各采一次，运行期间的 A→B→A 回滚不可见（中）

- 关键条件：`tests:1183` 采 `$fenceBefore`，`tests:1790` 采 `$fenceAfter`，两者之间是**整段工具运行**。
- 工具在这段窗口里真实读取 `$MatrixPath`（`tools:565` `[IO.File]::ReadAllText($MatrixPath)`）
  与 `$AssemblyPath`（`tools:610` `AssemblyDefinition.ReadAssembly($path)`）。
- `Get-FenceDrift`（`tests:178`）只是**两个采样点的字典对比**；若某输入在窗口内被改成 B、运行结束前
  又还原成 A，两个采样点读到的都是 A → `FENCE drift=0`，但工具实际解析的是 B。
- **`-FreezeInputs` 挡不住这个窗口**：`New-FrozenSource` 只复制 `*.cs`（`tests:435-465`，
  `-Filter '*.cs'`），**矩阵与原生程序集不在冻结范围**。
- 与已声明限制的**区别**：`docs:1079`（§17.5）诚实声明了"两遍之间 `A→B→A` 按 SHA 无法区分"，
  但那说的是**冻结采集的两遍之间**；本缺口说的是**围栏两点之间**，是另一个窗口，文档未声明。
- 最小复现（不写文件、纯描述即可构造）：在 `tests:1183` 与 `tests:1790` 之间把 `$matrixPath`
  临时替换为改过一字节的副本、`fenceAfter` 之前还原 → 期望 `FENCE drift=0` 且整轮 PASS。

### G3 —— reparse 两道门**零自测覆盖**（中）

- 关键条件：祖先链 reparse 门 `tests:256-258`（`Require-True ($parentHits.Count -eq 0)`）；
  子树 reparse 门 `tests:321-330`（`subtreeReparse` → `blockedReason`）。
- 覆盖现状：`-SafetySelfTest` 的 13 条断言里**没有一条构造 reparse 点**——
  全文件搜不到 `New-Item -ItemType Junction` / `SymbolicLink` / `mklink`。
  也就是说这**两道门从未被真实执行过**，只在代码里存在。
- 最小复现：在 selftest 里对一个本轮自有根建 junction 子目录（指向别处），再调
  `Remove-OwnedRoot -record $probe`，期望 `removed=false` 且 `blockedReason -match 'reparse point inside the owned subtree'`，
  并确认 `subtreeReparse` 非空、`bytesAfter` 为**实测**残留。

### G4 —— 子树 reparse 扫描与 `Remove-Item` 之间存在未封闭的 TOCTOU（中）

- 关键条件：扫描在 `tests:321`（`Get-ChildItem -Recurse`），删除在 `tests:376`
  （`Remove-Item -LiteralPath $path -Recurse -Force`）；两者之间**没有重扫、没有排他句柄**。
- 在该窗口内新建的 reparse 点不会被任何检查看到。**是否导致越界删除取决于
  `Remove-Item -Recurse` 对 reparse 的实际处理，而代码与断言都没有对此下任何结论**——
  这正是必须补一条控的原因（与 G3 同一条最小复现，只是把创建时机挪到扫描之后）。
- 缓解现状：删后存在性复查（`tests:377-378`）只能发现"没删掉"，发现不了"删多了"。

### G5 —— 活进程扫描只覆盖**已加载模块**，不覆盖打开的文件句柄（低-中）

- 关键条件：`tests:363` `$p.Modules | Where-Object { $_.FileName -and $_.FileName.StartsWith($path, …) }`。
- 一个**未从该路径加载模块、但持有其内部文件句柄**的进程不会进 `liveUsers`，
  因此 `tests:371` 的拒删条件不触发，注释里"其它进程引用"（`tests:353`）与实现范围不完全一致。
- 缓解：`Remove-Item` 后 `tests:377-378` 会把"没删掉"记为 `blockedReason`，
  且 `tests:1847-1848` 的 `$bad` 会非零退出 —— 所以是**检测滞后**，不是**静默成功**。
- 最小复现：另起一个进程以 `FileShare.None` 打开自有根内某文件，再跑清理 → `liveUsers` 为空，
  但 `removed=false`、`bytesAfterSource=measured`、退出非零。

### G6 —— 围栏注释与实际集合口径不符（低）

- 关键条件：`tests:190-192` 注释写"全量输入围栏：**真实源码集**（每个 .cs）…"。
- 但在 `-FreezeInputs` 下 `$srcDirectory` 已在 `tests:1168` 被改指冻结快照
  （`$srcDirectory = $frozenSource.snapshotPath`），`Get-InputFencePaths`（`tests:196`）
  枚举到的是**冻结副本**，不是 live `src/`。
- 语义上可辩护（运行本就绑定快照），但 `FENCE files=` 会被读成"live src 没漂移"，而它并不是这个意思。
- 最小复现：`-FreezeInputs` 下把 `FENCE files=` 与 live `src/**/*.cs` 计数并列比较即可看出差源。

---

## 5. 找不到问题但必须声明的残余风险

| # | 风险 | 说明 |
|---|---|---|
| R1 | 工具的 Roslyn/Cecil 依赖是**本机构建产物，不随提交** | 实测 `tools/sync_audit/bin/Debug/net8.0/Microsoft.CodeAnalysis.dll` 8091432 B、`Microsoft.CodeAnalysis.CSharp.dll` 18024232 B、`Mono.Cecil.dll` 356864 B **存在**；`tools/probe/bin/Debug/net8.0/Mono.Cecil.dll` **不存在**（回退路径无效）。换机或清 `bin/` 后必须先构建才能复跑。§17.2 已写明，我确认现状 |
| R2 | `BLOCKED` 时 `checks` 是**中途值** | `tests:1783-1785` 主 try 捕获异常 → `status='BLOCKED'`，此前已跑的断言数被保留。终端行 `tests:1838` 会打 `status=BLOCKED`，因此**必须看 `status` 而不是 `checks`**；把 BLOCKED 的 `checks=` 当"跑了多少用例"是误读 |
| R3 | `-FreezeInputs` 会把整棵 `src/` 复制进 Temp 并在 finally 删除 | §16.3 记录 ~9.96 MB / 406 文件；这是**真实写入用户 Temp** 的行为，不是纯只读。复跑前需确认磁盘与权限 |
| R4 | 本审查**全部为静态结论** | 我没有执行任何一次 runner、没有构造任何 reparse/junction、没有写 Temp。G1–G6 都是**代码级可复现**的判断，不是运行观测 |

---

## 6. 给主审的独立复跑命令（**已存在，最小必要**）

```powershell
$pwsh = 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe'
Set-Location 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod'

# (a)(b) 低风险最小控：只在合成镜像/自有根上做，不碰真实 src、不跑工具、不跑 csc
& $pwsh -NoProfile -File tests/test_inventory_sync_mechanisms.ps1 -Label rev-self  -SafetySelfTest  # 期望 checks=13 failures=0 status=PASS
& $pwsh -NoProfile -File tests/test_inventory_sync_mechanisms.ps1 -Label rev-probe -FrozenProbe    # 期望 checks=7  failures=0 status=PASS

# (c) 冻结主路径：最耗时，会真实复制整棵 src 到 %TEMP% 并在 finally 自清
& $pwsh -NoProfile -File tests/test_inventory_sync_mechanisms.ps1 -Label rev-frozen -FreezeInputs
#     文档 §17.4 写「期望 checks=34 failures=0」；按 §4 G1 的静态计数应为 35 —— 请以 status=PASS
#     与 FENCE drift=0 为准，并在结果 JSON 里核对 status 字段，不要被 checks 数差 1 误导
```

判读要点：
- 终端三行：`SYNC-MECHANISM-INVENTORY checks=… failures=… status=…`（`tests:1838`）、
  `CLEANUP …`（`tests:1839`）、`FENCE files=… drift=…`（`tests:1840`）、`EXTRA-ROOTS …`（`tests:1843`）。
- **整轮判定的真实条件**（`tests:1847-1848`）：`failures>0` 或 `resultErrors>0` 或
  `cleanupRecord` 为空 或 `removed=false` 或 `bytesAfterSource='unknown'` 或 `extraResidual>0`
  或 `status ∉ {PASS, KEPT_TEMP}` —— 任一条成立即非零退出。
- **源码静态不是运行通过**：上面三条命令是唯一能给出运行结论的入口，本审查没有跑过它们。

---

## 7. 明确未做

- 未改 `tools/inventory_sync_mechanisms.ps1`、`tests/test_inventory_sync_mechanisms.ps1`、
  任何 fixture、任何 ledger/current 文档、任何产品源码。
- **未复跑 I12 的失败**，未改写 I12 记录；`docs:753`、`docs:1070` 的"原样保留"结论未被触碰。
- **未基于旧快照执行任何历史待办**。
- 未编译、未测试、未建 Temp、未删除、未部署、未 push、未派 worker / 未建 Run。
- 未输出任何 API 凭据。
