# 产品 native 启动器模板与静态门（2026-10-24，task-24）

起因：#297/#90 的 native 窗口连续出现**启动器缺陷**，不是产品或夹具问题：
- 漏 `-LaunchGame` ⇒ runner 走 `run_real_play_probe.ps1:870` 的 compile-only 早退分支，
  窗口 4 秒结束、游戏从未启动（#90 batch-1）。
- 漏 `-UserAuthorizedLive` + `-SaveProtectionWaived` ⇒ `tests/ProbeRunRules.ps1:12` 抛
  `NATIVE_STORAGE_ISOLATION_UNVERIFIED`（#90 batch-2）。
- 传了 runner 不存在的参数（如 -ExternalMonitoringRecord）⇒ 参数绑定失败。
- out 写成相对/另一棵树的路径 ⇒ GO 文本与实际产物目录错位（#90 首次 4 秒窗）。

本页配套两个新文件（tests-only，不改共享三文件、不改 src）：
- `tests/templates/launch-native-template.ps1`：产品 native 启动器模板，hashtable splat。
- `tests/tools/check-launcher-binding.ps1`：静态门，读 launcher 的 splat 键 vs runner 的 param() 块，
  输出 missingKeys/extraKeys/duplicateKeys 与授权三件套，`-DryRun` 另做前置 4 验。

## 1. 用法

```
# 只做绑定 + 前置 4 验（不启动游戏、不编译）
pwsh -NoProfile -File tests/tools/check-launcher-binding.ps1 \
  -Launcher tests/templates/launch-native-template.ps1 \
  -Runner tests/run_real_play_probe.ps1 \
  -OutputDirectory <绝对路径，须不存在> -Candidate <EtgMultiplayerMod.dll> \
  [-ExpectedCandidateSha256 <64HEX>] -DryRun

# 模板自身的 DryRun（内部调用上面的静态门）
pwsh -NoProfile -File tests/templates/launch-native-template.ps1 -Axis motion -WindowId <id> \
  -OutputDirectory <绝对路径，须不存在> -Candidate <DLL> -DryRun

# 真实窗口（只允许 prometheus 在 GO 内执行；默认带授权三件套）
pwsh -NoProfile -File tests/templates/launch-native-template.ps1 -Axis motion -WindowId <id> \
  -OutputDirectory <GO 文本里的绝对路径> -Candidate <DLL>
```

-DryRun 固定输出 JSON：
`launcherSha, runnerSha, splatKeys[], missingKeys[], extraKeys[], duplicateKeys[], launchGame,
userAuthorizedLive, saveProtectionWaived, outputDirectory(absolute), outputExists, candidateSha256, etgProcesses`。

## 2. splat 键清单（15 个，全部存在于 run_real_play_probe.ps1 的 param() 块）

`LaunchGame, UserAuthorizedLive, SaveProtectionWaived, ProductPath, OutputDirectory,
ProjectileInstance, ProjectileInstanceArena, ProjectileObservation, ProjectileSeconds,
TimeoutSeconds, ProbeProfile, TeammateCapture, BossPresentationCases, BossPresentationRepeats,
CameraView`

- `NativeWindowId` 只作启动器标签，**不进 splat**（runner 没有该参数；检查器会把它记为 extraKeys）。
- `-Seconds` 是 GO 文本键，runner 没有该参数；窗口长度用 `-ProjectileSeconds`。
- `-FrameTiming` 不能出现在无 `-ProjectileCase` 的 entry argv（runner:78 拒绝）；
  Performance 轴由 `-ProbeProfile Performance` 自动置 requestedFrameTiming=true（runner:96）。

## 3. 常见坑与证据

| 坑 | 现象 | 证据 |
| --- | --- | --- |
| 漏 LaunchGame | 4 秒结束，输出 `COMPILE-ONLY NOT-LAUNCHED`，0 case | `tests/run_real_play_probe.ps1:870` |
| 漏授权三件套 | `NATIVE_STORAGE_ISOLATION_UNVERIFIED`，launched=0 | `tests/ProbeRunRules.ps1:12`；`tests/ProbeAuthorizedLive.ps1:5-9` |
| 传 runner 不存在的键 | 参数绑定失败（如 -ExternalMonitoringRecord） | 静态门 extraKeys |
| out 用相对路径 | GO 文本目录 ≠ 实际产物目录 | 模板/DryRun 强制绝对路径并打印解析结果 |
| 键重复 | splat 后者覆盖前者，行为静默偏移 | 静态门 duplicateKeys |

## 4. 验收记录（2026-10-24，本机，不启动游戏）

1. 模板 vs `tests/run_real_play_probe.ps1`：missingKeys=[]、extraKeys=[]、duplicateKeys=[]、
   launchGame=true、userAuthorizedLive=true、saveProtectionWaived=true、outputExists=false、
   candidateSha256=4B41B945…1001、etgProcesses=0 ⇒ exit 0。
2. 模板 vs `tests/run_room_snapshot_fixture.ps1`：extraKeys 显式列出 11 个不属于该 runner 的键 ⇒ exit 1
   （证明“参数对不上就报”）。
3. 负控 A（删 `LaunchGame = $true`）：missingKeys=["LaunchGame"]、launchGame=false ⇒ exit 1。
4. 负控 B（删授权两键）：missingKeys=["UserAuthorizedLive","SaveProtectionWaived"]、两 flag=false ⇒ exit 1。

## 5. GO 文本应附的证据行

- `launcherSha` / `runnerSha`（静态门 JSON 前两行）
- DryRun 的 `missingKeys/extraKeys/duplicateKeys`（必须全空）
- `launchGame/userAuthorizedLive/saveProtectionWaived`（必须全 true）
- `outputDirectory` 绝对路径 + `outputExists=false`
- `candidateSha256` 与 GO 的 sha 一致
- `etgProcesses=0`

未启动游戏、未编译、未改共享文件；模板仅为产品 native lane 的启动器骨架。
