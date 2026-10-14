# Issue #9 两个 runner 的安全加固与冻结基线（DSH, 2026-10-13）

对象：`tests/test_goop_source_cause.ps1`、`tests/test_issue9_goop_suite_replay.ps1`。
产品执行语义本轮**冻结**：`src/EtgMultiplayerGoop*.cs` 一个字节都没动。旧 `local/` / Temp /
`build/` 本轮**零删除**。未 commit、未 push、未部署。

## 0. 前置核查

| 项 | 结果 |
| --- | --- |
| 我自己的后台子作业 | `job_list` = **无**（没有任何 product-path / 编译子作业在等） |
| 因此是否喂正式 DLL | **否**。没有用 `build/EtgMultiplayerMod.dll` 或父目录 BepInEx 插件做过 `-ProductPath` 之类的输入 |
| 未知进程 | 未杀、未触碰 |
| 协议修订 | `src/EtgMultiplayerProtocol.cs` = `public const byte Revision = 132;`；夹具写的是 `private const byte ProtocolRevision = WireProtocol.Revision;`（**只读绑定，无硬编码**），所以 132 是自动跟随的 |
| 冻结基线 | `git cat-file blob 23dde1d70818ccaa98ef4d8f2dcb44d7ab62c076:src/EtgMultiplayerGoopWire.cs` = **45,597 字节** / `C4F40DB90083FE9323571E81121CF6B07607AF8DA4CA54BFF71EAD1E77B408B8` |

## 1. 四个已落实的修复

### 1.1 `try` / `finally`：抛错也必须拆干净
两个 runner 的构建体全部包进 `try`，Temp 树的可验证拆卸、`result.json` 落盘都在 `finally` 里。
抛错被捕获进 `$failure`，结果仍写出（`status = ABORTED` + `error` + `inputFence.note`），
最后才重新抛出。修复前任何一处 `throw`（例如 pre-fix 源码取不到）都会把整个 GUID Temp 树留在盘上。

### 1.2 input 后栅栏
`Identity()` 在**第一次构建之前**对全部输入取（路径 / 字节数 / SHA256）；最后一个构建之后再由
`Test-InputFence()` 重取一遍逐项比对，任何一项变了就 `INPUT_FENCE: inputs changed during the run`
并置 `ABORTED`。栅栏结果无论正负都写进 `result.json.inputFence`（`stable` / `drifted` / `after`）。
这样"结果属于哪个修订"是可核的，而不是靠自述。

### 1.3 compiler 初始绑定
`csc.exe` 从**第一个**构建之前就进入绑定：先核存在与路径形状
（`Framework64/v4.0.30319/csc.exe`，否则 `COMPILER_BINDING` 抛错），再进 `$inputPaths` 参与栅栏，
并单独记录到 `sources.compiler`（source-cause）/ `compiler`（suite replay）。修复前编译器身份是
在**最后一次**构建之后才取的，等于用报告时刻的值去证明运行时刻的事。

### 1.4 pre-fix 基线改为固定提交 + 校验 blob
source-cause 之前用 `git show HEAD:src/EtgMultiplayerGoopWire.cs` 当"修复前源码"——这批工作一旦
提交，HEAD 就变成修好的版本，证明会自己撞自己（walkers 与自身比较，恒真）。
现在改为 `-PreFixCommit`（默认 `23dde1d70818ccaa98ef4d8f2dcb44d7ab62c076`）+
`-PreFixBlobSha`（默认 `C4F40DB9…`），用 `git cat-file blob` **按字节**取进内存并校验哈希，
不符立即抛错；不再写任何 cmd 临时探针文件。

## 2. 证据

### 2.1 正控（本轮实跑，全部离线 `nativeUnityExecution=false`）

| 入口 | 结果 |
| --- | --- |
| `tests/test_goop_source_cause.ps1` | `status=PASS`，**12 case，209 checks / 0 failures**，11 个变异全部被杀 |
| ↳ 证明输出 | `WIRE_SOURCE_PROOF preFixCommit=23dde1d7… preFixBlob=C4F40DB90083 preFixMaxField=39 freeBytes=1 recordSize=44 currentMaxField=39 formByte=43` |
| ↳ 栅栏 | `inputFence.stable=True`，`drifted=0`，覆盖 14 个输入（含编译器） |
| ↳ 拆卸 | `scratch.removed=True`、`residue=False`、`insideTemp=True`、`reparseAncestors=0`、`activeProcesses=0`、95 文件 |
| `tests/test_issue9_goop_suite_replay.ps1` | `status=PASS`：goop-ops 48/0、goop-effects 39/0、goop-definitions 47/0；`inputFence.stable=True`；`scratch.removed=True`、`residue=False` |

### 2.2 负控（抛错路径的清理，最硬的一条）

用 `-PreFixBlobSha 0000…` 触发 `WIRE_SOURCE_PROOF` 抛错（错误哈希是**参数**，没有改任何产品代码）：

| 观测 | 值 |
| --- | --- |
| 退出码 | `1` |
| `status` | `ABORTED`（`cases=0`） |
| `error` | `WIRE_SOURCE_PROOF: pre-fix blob 23dde1d7…:src/EtgMultiplayerGoopWire.cs is C4F40DB90083…, expected 0000…` |
| `inputFence.note` | `fence not reached: …`（栅栏没到，如实记录而不是伪造 stable） |
| `scratch.removed` | **`True`**，`residue=False` |
| 被清掉的量 | **4 个文件 / 838,144 字节**（已复制的依赖 DLL 集）——抛错前拷贝的整套依赖没有留下 |
| 前后 Temp 残留 | 跑前 0 → 跑后 **0** |
| 证据 | `local/issue9-source-cause-20261013/source-cause-abort-control-20261013-052313-315/`（9,023 字节） |

没有 `finally` 时这一跑会留下 838 KB 的重复 DLL 集；现在留下的是 9 KB 的证据。

### 2.3 完整产品编译核实（"前次 Goop 编译错误"）

用 `tools/sync_implementation.ps1:234-246` 的原配方（`csc.exe -noconfig @rsp`、
`-langversion:5 -nostdlib+ -target:library`、`src/*.cs` 全部 301 个源文件、17 个引用：
Managed 的 15 个 + `BepInEx.dll` + `0Harmony.dll`），**输出到全新 GUID Temp**：

| 观测 | 值 |
| --- | --- |
| `compileExit` | **0** |
| 错误 | **0** |
| Goop 相关错误 | **0** |
| 警告 | 52 |
| 产物 | 3,838,976 字节 / SHA256 `43F03AB0952CD239426AF41A87955B13249DF31D5A3E000C8A299D555546E320`（**Temp 内，跑完即拆**） |
| `build/EtgMultiplayerMod.dll` | 未触碰，仍 `0305E2F2F…F696293` |

即：在当前工作树上，我的 Goop 改动在**完整产品上下文**里编译通过，
"前次完整产品编译 Goop 错误"**不可复现**。踩到的两个坑（都不是产品问题）：
响应文件里带 `-noconfig` 太晚（csc 先读框架 `csc.rsp`），必须像原配方那样放在命令行；
以及命令行太长必须走响应文件。

## 3. 清理

本轮只生成新 GUID Temp 与 `local/issue9-source-cause-20261013/` 下的新批次：
新增 3 个批次（source-cause 正控 2 个 + 负控 1 个）与 2 个 suite replay 批次。
**未删除任何旧 `local/`、Temp、`build/` 内容**（目录数 2 → 7，只增不减）。Temp 残留 **0**。
上一次候选编译因命令行过长抛错留下的 1 个 `issue9-product-candidate-*` 树，
按"逐目标复核绝对路径 + 祖先 reparse + 活跃进程"清掉（属本任务当轮自建 GUID Temp）。

## 4. 身份

| 文件 | 字节 | SHA256 |
| --- | --- | --- |
| `tests/test_goop_source_cause.ps1` | 24,279 | `5EFF5254371C063FA33C60F56F010106A1571CD69DCACB8ADC934A8129651A85` |
| `tests/test_issue9_goop_suite_replay.ps1` | 11,435 | `DFDF3BD4CB1CB334A0805080B05FB19F9D219E88B2C1C352A1375A5DE5D03D47` |
| `src/EtgMultiplayerGoop.cs` | 114,796 | `A22A1DB3B4B1AD9796042FF3DAC3A6D52076EAFC181797B44E9B8AEB4DA6C10B` |
| `src/EtgMultiplayerGoopWire.cs` | 48,470 | `DA9EC7D6BD5E6F4A522DE12187D414861EEB239AA57EBC888464C6E1DC60A7FA` |
| `tests/GoopSourceCauseTests.cs` | 42,034 | `5EA4355E5F7DE305BEB6D96EADB995C4E11AE072F4020E91E36655993C49568E` |

编译器身份（本轮实测）：`%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe` = 46 字节前缀
`46809206887326D2D24DB1EFF1F3064DE972C3451ABE766B49111450A5E08E00`。

## 5. 仍未覆盖

- 产品执行语义未动，因此上一轮列出的原生边界仍然成立（快照/恢复路仍搬运宿主帧号、
  恢复路 `suppressSplashes = true` 与重放路不同、变换类 op 不经带源入口）。
- 清理越权那件事的处置仍等主审裁决；本 doc 不改变
  `docs/current/issue9-dsh-cleanup-incident-20261013.md` 里的 UNKNOWN 与不可重放结论。
- 52 条编译警告未逐条归类（不含 Goop 错误；警告不是本轮验收项）。

## 6. 第二轮加固（runner v2，2026-10-13 DSH）：静态交付

**本轮只改两个 runner**，没有编译、没有跑产品、没有跑任何安全自测（等主审批准，见 6.5）。
`src/*.cs`（含 `src/EtgMultiplayerGoop.cs`、`src/EtgMultiplayerGoopWire.cs`、`src/EtgMultiplayerGoopBaseline.cs`）
与 `tests/GoopSourceCauseTests.cs` **逐字节未动**（6.2 有哈希对照）。第 2 节那套红绿结果只属于 v1 的字节，
本节不冒充新跑出来的结论。

### 6.1 六项要求 → 实现（行号以本节字节为准）

| 要求 | 实现位置（v2） | 不变量 |
| --- | --- | --- |
| 冻结副本 / 执行身份相同 / 前后栅栏 | `tests/test_goop_source_cause.ps1:246` `Copy-FrozenInputs`、`:264` `Test-InputFence`；冻结在守卫之后、绑定在第一个子进程之前，栅栏在最后 | 编译器与提取器只读 `<Temp>/frozen/**`；每个冻结副本的 SHA256+size 必须等于当时 live 输入（`identicalAtCopy`，绑定时再核一次）；跑完对 **live + frozen 双侧全部**重新取身份，任一漂移 → ABORTED |
| 真实子进程记录 PID / 实际 StartTime / 映像 | `:166` `Invoke-BoundedChild` | `Start` 成功即记 `pid`、`startTimeUtc`（`Process.StartTime`）、`image`（**进程活着时**读 `MainModule.FileName`，退出后读不到）；`Start` 抛错 → `startError`，记为启动失败，不是产品结论 |
| 有界 wait / kill / drain | 同上 `:202`-`:232` | `WaitForExit(timeout)`；超时 → `Kill($true)` 整树 + 15s 再确认 → `killConfirmed`；stdout/stderr 从启动起就异步排空，两条流各自 15s 有界 `Task.WaitAll`；`terminal`（生命周期已证明）与 `drainComplete`（输出已排空）分列，未排空 → 该 case 只能 undecided |
| 未知拒删 | `:276` `Remove-OwnedScratch` | 只有同时满足：Temp 直系子目录、祖先链 reparse=0 且全部可读、创建时 `.owner.json` 的 nonce 哈希仍一致、**所有记录过的子进程 `terminal=true`**、`Win32_Process` 扫描成功、无活跃进程引用该树、无"映像名未知且创建时间晚于本树"的进程 → 才 `Remove-Item`；否则 `removed=false` + 残留 + `blockedReason`，且绝不 PASS |
| 全新 GUID Temp / 不碰旧 local | `:143` `New-OwnedScratch`、`:125` `Assert-NewEvidenceRoot` | Temp 名 = 前缀+GUID，`New-Item` 不带 `-Force`；证据目录必须是 `local/issue9*/` 下**尚不存在**的新叶子，创建前完成祖先链 reparse 检查；两个 runner 都不删 `local/`、不重跑旧 BLOCKED 批次 |
| 证据 CreateNew + Flush(true) + 回读 | `:83` `Write-EvidenceFile`、`:96` `Write-CaseEvidence` | `FileMode::CreateNew` + `Flush(true)` + 重新打开读回并比对长度与 SHA256；写失败进 `evidenceErrors` → 状态不可能 PASS；`result.json` 的写入记录另存 `result.write.json`（含 `recordedStatus` / `finalStatus` / `superseded`） |
| 正控与 mutant 分列 / 只有已定义产品失败算 killed | `:556` `Invoke-SourceCauseCase` | `positiveControls` 与 `mutants` 两组数组 + 计数；`killed` 仅当 `observed='product-fail'`，即**恰好一行 `SUMMARY` + `failures>0` + 夹具自身 exit=1**；`compile-error` / `launch-error` / `fixture-crash` / `no-summary` / `harness-timeout` / `harness-unknown` / `inconsistent-exit` 一律 `undecided`，状态为 `INCONCLUSIVE`（**不是产品红**） |

`tests/test_issue9_goop_suite_replay.ps1`（三套件回放）用同一套 helper：`:32` 以 `-EmitHelpers` 点源 source-cause runner
（不再维护第二份进程/证据机制；点源会覆盖本脚本自己的参数，所以先用 `$self*` 存下再 `:33`-`:36` 恢复），
`:123` 输出守卫后建目录，三套件编译/运行在 `:191`/`:214` 两个受界子进程调用点，`:277` 同一套可验证拆卸。
三套件同样只认"一行 `checks=N failures=M` + 夹具自身 exit=1"为产品红。

### 6.2 身份（本轮工作树实测）

| 文件 | 字节 | SHA256 | 与第 4 节关系 |
| --- | --- | --- | --- |
| `tests/test_goop_source_cause.ps1` | 54,910 | `75285BD30A0D52D7B1CE6FCA3DADCBB357661074760550DC3906496FE110C94E` | v2 重写（旧 `5EFF5254…` 成为历史值，保留不改写） |
| `tests/test_issue9_goop_suite_replay.ps1` | 23,375 | `3FF04728C6084DF1E123F15B54DE2B15C956B70EFEA728BB209D604B246D6F6C` | v2 重写（旧 `DFDF3BD4…` 同上） |
| `tests/GoopSourceCauseTests.cs` | 42,034 | `5EA4355E5F7DE305BEB6D96EADB995C4E11AE072F4020E91E36655993C49568E` | **未改**，判定为不需要改，理由见 6.4 |
| `src/EtgMultiplayerGoop.cs` | 114,796 | `A22A1DB3B4B1AD9796042FF3DAC3A6D52076EAFC181797B44E9B8AEB4DA6C10B` | **未改** |
| `src/EtgMultiplayerGoopWire.cs` | 48,470 | `DA9EC7D6BD5E6F4A522DE12187D414861EEB239AA57EBC888464C6E1DC60A7FA` | **未改** |
| `src/EtgMultiplayerGoopBaseline.cs` | 108,721 | `5E97F7F36AE55448A62DE79DFCA62F77E1BAACC71830F4A03927413667426058` | **未改**（J 的文件，只读） |

进冻结集合的其余输入（v2 运行时逐个核对 live=frozen）：
`tools/extract_product_members.ps1` 3,174 / `19B871C33448336EBBE1D05AE3DEE399A7214452DBA4ADC85EB9688520872A16`；
`Microsoft.CodeAnalysis.dll` 8,091,432 / `A273EDFFB1D5F02CCE14BE1B52804F532E25B2BDD80F90BA78D6E2BBD29599C8`；
`Microsoft.CodeAnalysis.CSharp.dll` 18,024,232 / `CEE45314CD9FE049F6B5D7E9B7C601B1A22F53186A05930A52E4B7FAA0ACE50B`；
`src/EtgMultiplayerProtocol.cs` 87,412 / `70171C7A4F6CEEBCC17A16BF29791BD8725BE299959E7F43CD866CDC01D06213`；
`src/EtgMultiplayerRecoveryReadiness.cs` 17,800 / `B62A353D8AD601E14E667AA5A7BFE6825B0E668956662D8CF36F374812467CEE`；
`src/EtgMultiplayerReliableStream.cs` 27,928 / `6F3C15539441CA51C9B95C8F47B44ECB9589DA07DF9ECAA1942A57D0B76CEA9C`；
三套件夹具 `GoopOperationTests.cs` 12,313 / `1D28F1B51CFD083BCEB5652C9B86906208AB2CB7C67C3EE4D82807A621B35797`、
`GoopEffectAuthorityTests.cs` 8,255 / `AA3A6D5986E510E95C0278BDB76B0F06CB5A9861A8D71F720D5AF829AA3788E4`、
`GoopDefinitionTests.cs` 21,210 / `7CD9F14C7314CCB75B0FA45D37C6FA46413FF72EDEE42AA06252B9924EEF1E29`。

宿主身份（本轮实测，进栅栏）：编译器 `csc.exe` 2,569,832 /
`46809206887326D2D24DB1EFF1F3064DE972C3451ABE766B49111450A5E08E00`（与第 4 节一致）；
pwsh 宿主映像 `…WindowsApps\Microsoft.PowerShell_7.6.6.0_x64…\pwsh.exe` 301,368 / `BFB46AF89433268872DDB43D1CA7A3F433452EE91ED356A9786940F90118E285`；
git 启动器 `C:\Program Files\Git\cmd\git.exe` 46,464 / `37C5725818D602E951BA2563B870D62763322956B73373DA4C33A0B566A80BC9`；
原生 `Assembly-CSharp.dll` 按身份绑定不复制，`BepInEx/core` 4 个依赖复制并核对。

冻结分两种写清楚了：**执行副本**（源码 / 夹具 / 提取器 / Roslyn → 编译器与提取器只读 `<Temp>/frozen/**`）与
**仅身份绑定**（csc / pwsh / git / 7.9 MB 游戏程序集：把 csc 搬离它的框架目录会直接坏掉，游戏程序集每轮复制纯属 I/O）。

### 6.3 精确运行命令（批准后即可跑，不依赖我的终端）

```powershell
# 源因果：12 case + 11 变异。退出码 0 PASS / 1 FAIL / 2 ABORTED / 3 INCONCLUSIVE
pwsh -NoProfile -File "G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\tests\test_goop_source_cause.ps1"

# 三套件回放：goop-ops / goop-effects / goop-definitions
pwsh -NoProfile -File "G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\tests\test_issue9_goop_suite_replay.ps1"

# 只演示"修复前是红的"（把正控期望翻成 product-fail；不改产品，只换期望）
pwsh -NoProfile -File "G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\tests\test_goop_source_cause.ps1" -ExpectCurrentFailure -Label red
```

工作目录任意（脚本用 `$PSScriptRoot` 定位仓库）；证据落在
`local/issue9-source-cause-20261013/source-cause-<label>-<yyyyMMdd-HHmmss-fff>/` 或 `…/goop-suites-<时间戳>/`，
每轮都是全新目录；跑完 Temp 不留树（`scratch.removed=true` 才算干净）。
子进程默认受界：source-cause 600s、suite replay 300s，可用 `-ChildTimeoutMs` 收窄。

### 6.4 本轮做过的静态检查（不执行脚本）

| 检查 | 方法 | 结果 |
| --- | --- | --- |
| 语法 / 结构 | `[Parser]::ParseFile`（只解析 AST） | 两个 runner `parseErrors=0`；A 定义 13 个共享 helper + `Invoke-SourceCauseCase`，B 不再自带函数；`if ($EmitHelpers) { return }` 在 `:347`，位于任何主流程语句之前 |
| 子进程调用点 | AST 枚举 `Invoke-BoundedChild` | A 3 处（git-blob / compile / run）、B 2 处（compile / run），实参名全部匹配 `Name/File/Arguments/TimeoutMs` |
| 证据写入唯一入口 | AST 枚举 `Set-Content` / `Out-File` / `Add-Content` / `Export-Clixml` | 两个 runner 命中 0；`Remove-Item` 只有 `:339` 一处，位于 `Remove-OwnedScratch` 内 |
| 变异靶点仍唯一 | 从 runner 里 AST 取 11 组 `old/new`，在 `src/` **当前字节**上计数 | `old` 11/11 恰好命中 1 次；11 组 `new ≠ old` |
| pinned 前置基线可读 | `ProcessStartInfo.ArgumentList` + `GIT_CONFIG_COUNT=0` 实测 `git cat-file blob 23dde1d…:src/EtgMultiplayerGoopWire.cs` | exit 0、45,597 字节、SHA256 `C4F40DB9…2B8` = 脚本里的 `-PreFixBlobSha`。宿主环境确实注入 `GIT_CONFIG_COUNT=2` 而缺 `GIT_CONFIG_KEY_0`：不中和时任何 git 调用都以 `fatal: unable to parse command-line config` 失败，所以 v2 在**子进程级**中和（不改进程环境） |
| 夹具合同 | 读 `tests/GoopSourceCauseTests.cs:669-694` | 唯一 `SUMMARY checks=N failures=M` 走 stdout、`return failures == 0 ? 0 : 1`、异常路径印 `CRASH` + `return 2` 且**不印 SUMMARY**：正是 v2 判定器依赖的合同 |
| 变更面 | `git status`（只读） | 只动 4 个文件（2 个 runner + 本文 + 复核文档），产品源码 / 夹具 / `build/` / 正式插件未动；未 commit、未 push |

### 6.5 未做 / 未知（诚实清单）

- **没跑**：编译、产品执行、变异杀死、清理演练、安全负控——全部等主审批准。因此 v2 现在**没有红绿结果**；
  第 2 节的 12 case / 209 checks / 11 变异仍是 **worker 自报的 v1 结果**，v2 重写后必须重跑才算数。
- `-EmitHelpers` 点源返回路径只做了 AST 静态核对，**未执行**；B 的参数恢复（先存后恢复）也未经运行验证。
- git 记录的是**启动器**映像（`cmd\git.exe`），它 exec 出的 `mingw64\bin\git.exe` 未单独记录（后代进程树未证明）。
  同理 pwsh 记录的是启动器映像；本机两个 pwsh 位置字节 Hash 不同（`BFB46AF8…` vs `362A356C…`），脚本记的是**实际运行的那一个**。
- 清理判定依赖 `Get-CimInstance Win32_Process`：取不到即 `scan='failed: …'` → 拒绝删除（残留 + 不 PASS）。
  符合"未知拒删"，代价是 CIM 不可用时每轮都会留下 Temp 树。扫描规则仍是启发式（"映像名未知且创建时间晚于本树"才算未知阻塞），
  不是内核级句柄证明。
- `tests/GoopSourceCauseTests.cs` 本轮**判定为不需要改**：已证缺口全在 runner 的判定/进程层；夹具自身合同正是新判定器依赖的那一条，
  且改夹具会改动已接受的 209/12/11 计数。若后续要加覆盖，必须连新基线一起重跑重报，不沿用旧数字。
- 实时 #9 未读取：Gitea 是私网 + 私库，未认证 API 返回 404（我没有使用凭据、没有 dump env）。本轮范围与基线以派单 TASK 与仓库内文档为准，
  **#9 实时正文仍是 UNKNOWN**。
- 公共 build 来源仍是 UNKNOWN（不声称与正式 0305 同源）；本轮不碰 `build/`、不碰正式插件。

### 6.6 清理与边界

- 本轮**未产生任何测试批次**：没有新增 Temp 树、没有 `local/` 新目录、没有删任何旧 `local/` / Temp / `build/` 内容。
  改动仅 4 个文件，全部未提交。
- 边界：I17 的 `GoopReplayTimingTests` 与只读原生 frame/timer 证伪不归我；D23 的 43 字节只读协议兼容、G 的统一 132 协商不在本轮；
  不 commit / 不 push / 不派新 agent。
