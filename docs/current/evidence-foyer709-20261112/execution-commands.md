# #709 三组独立执行命令与输出

执行者 execute-709-checks；下面命令实际各执行一次，工具退出均0。PS7：`C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe`，全部 `-NoProfile -NonInteractive`，无游戏/WINDOW。

## 诊断（timeout120000ms）

```powershell
& 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe' -NoProfile -NonInteractive -Command '$c = "G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\.claude\worktrees\agent-a496977275334bcda"; Get-ChildItem -LiteralPath $c -Force | Select-Object Name, Mode; & "C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe" -NoProfile -NonInteractive -File "$c\tests\test_foyer_lobby_diagnostics.ps1" -SourceRoot $c -BaselineSourceRoot "G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-lan709-f9" -Out "$c\build\foyer709-diagnostics-20261112-f9"; $runnerExit = $LASTEXITCODE; [Console]::WriteLine("DIAGNOSTICS_RUNNER_EXIT=$runnerExit"); exit $runnerExit'
```

```text
FOYER_DIAGNOSTICS candidate checks=207 failed=0 exit=0 status=passed
FOYER_DIAGNOSTICS baseline checks=207 failed=48 exit=1 status=passed
FOYER_DIAGNOSTICS no-log checks=207 failed=45 exit=1 status=passed
FOYER_DIAGNOSTICS passed output=G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\.claude\worktrees\agent-a496977275334bcda\build\foyer709-diagnostics-20261112-f9
DIAGNOSTICS_RUNNER_EXIT=0
```

## 产品编译（timeout180000ms，编译子进程预算120s）

```powershell
& 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe' -NoProfile -NonInteractive -Command 'Get-ChildItem -LiteralPath "C:\Users\17559\AppData\Local\Temp" -Force | Select-Object -First 4 Name, Mode; & "C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe" -NoProfile -NonInteractive -File "G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\tools\build_review_candidate.ps1" -SourceDirectory "G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\.claude\worktrees\agent-a496977275334bcda\src" -OutputDirectory "C:\Users\17559\AppData\Local\Temp\lan709-build-f9-20261112" -CompileTimeoutSeconds 120; $compileExit = $LASTEXITCODE; [Console]::WriteLine("PRODUCT_BUILD_RUNNER_EXIT=$compileExit"); exit $compileExit'
```

```text
C:\Users\17559\AppData\Local\Temp\lan709-build-f9-20261112
PASS stage=compiled sources=446 png=63 refs=18 warnings=73 retained=no cleanup=DELETED result=C:\Users\17559\AppData\Local\Temp\lan709-build-f9-20261112\result.json
PRODUCT_BUILD_RUNNER_EXIT=0
```

原compiler stdout/stderr已被现役工具退役，仅上述runner原stdout和compile-result.json统计留存；不称保留73条warning原文。

## 大厅回归（timeout120000ms）

```powershell
& 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe' -NoProfile -NonInteractive -Command '$c = "G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\.claude\worktrees\agent-a496977275334bcda"; Get-ChildItem -LiteralPath "$c\build" -Force | Select-Object Name, Mode; & "C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe" -NoProfile -NonInteractive -File "G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\build\lan-review-20261111-f9\check-foyer709.ps1" -CandidateRoot $c -Out "$c\build\foyer709-regression-20261112-f9"; $regressionExit = $LASTEXITCODE; [Console]::WriteLine("FOYER_REGRESSION_RUNNER_EXIT=$regressionExit"); exit $regressionExit'
```

```text
FOYER_LOBBY_RULES 60 PASS
TEAM_ENTRY_WIRE PASS checks=62
LOBBY_NAVIGATION PASS checks=14
FOYER_LOBBY_INTEGRATION PASS native assembly, default duplicates, no floating-panel dependency, pause-room exit
FOYER_REGRESSION passed; heartbeat tail not run (legacy hash runner); output=G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\.claude\worktrees\agent-a496977275334bcda\build\foyer709-regression-20261112-f9
FOYER_REGRESSION_RUNNER_EXIT=0
```

`native assembly`是原静态接线摘要，不是游戏执行。原旧hash heartbeat尾未跑。内部compileCommand/testCommand及exit保在各结果JSON；raw诊断/回归test stdout另存txt。源冻结后无写者、初末Git HEAD/五staged/stat一致且diffquiet/cachedcheck0；无内容hash/逐字节断言，不证明另候选或未来merge。
