# #810 r1 命令

工作目录为multiplayer_mod；每条PowerShell工具一次，指定PS7、禁profile，候选绝对目录固定。

```powershell
& 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe' -NoProfile -File 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\build\lan-review-20261111-f9\check-810-direct.ps1' -CandidateRoot 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-lan810-f9' -Suite foyer; exit $LASTEXITCODE
# 工具timeout120000ms；actualouter0。

& 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe' -NoProfile -File 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\build\lan-review-20261111-f9\check-810-direct.ps1' -CandidateRoot 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-lan810-f9' -Suite diagnostics; exit $LASTEXITCODE
# 工具timeout120000ms；actualouter1（failed），内部负控test1保。

& 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe' -NoProfile -File 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\build\lan-review-20261111-f9\check-810-direct.ps1' -CandidateRoot 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-lan810-f9' -Suite build; exit $LASTEXITCODE
# 工具timeout180000ms，compilerchild120s；actualouter0。
```

原命令transcript31/36/41，结果33/38/43，各回执JSON仅摘原toolUseResult与来源，不归档完整session/权限元数据。此文件主会话基于亲读原命令整理，不独立执行。原scratch将于本轮结束退役；原r1固定脚本留direct-r1.ps1、foyer-launch.ps1，重跑须新绝对Out，不续用旧run。没有游戏/部署/发行。
