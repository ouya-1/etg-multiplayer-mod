# #784 第一轮独立执行与启动阻断

execute-784-checks已结束12tools，未fix/retry/删/搬移。真实candidate etgm-lan784-f9@d1f2554c+四staged362+/7-，初末HEAD/status/stat/cachedcheck/diffquiet0一致，无hash身份结论。

- CLI compile三组0；candidate98/0（14exit0），baseline/no-shared98/22（5exit0+9exit1，精确9场景22failure）。checkStatuspassed，overallblocked/outerexit1，cleanup.error="An output consumer is still active."，retired[]；不能算整体pass。
- 完整产品447src/63PNG/18ref/73warnings/0diagnostic，compiler及outerexit0、actualtool/source d1、oktrue、cleanupDELETED、无RetainCandidate，原compilerraw流退役。Temp/lan784-build-f9-20261112/result.json。
- entry仅candidatecompile0/test0/250/0；cleanupblocked中止，两个callerguard负控未执行，不报40/64实测。overallblocked/outer1。
- familycandidatecompile0/test0/60/0，no-familycompile0/test1/60/12；cleanupblocked/outer1。均不实机/socket/WINDOW。

原CLI外层实际PowerShell工具command（执行者转交，不重建建议）：
```powershell
& "C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe" -NoProfile -NonInteractive -Command @'
Get-ChildItem -LiteralPath 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-lan784-f9' -Force | Select-Object Name,Mode
& 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe' -NoProfile -NonInteractive -File 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-lan784-f9\tests\test_lan_command_line.ps1' -SourceRoot 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-lan784-f9' -Out 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-lan784-f9\build\lan784-check-20261112-f9'
$code = $LASTEXITCODE
'CLI_OUTER_EXIT=' + $code
exit $code
'@
```

entry/family同形嵌套外层-Command和inner-File，分别literal Out lan784-entry-20261112-f9、lan784-family-20261112-f9；各timeout120000/outer1。outer父pwsh等待inner，因此其命令行包含完整Out路径；CIM当时实际具体PID/命令行未另观测（checkerbudget用满），不能报现场PID根因已confirmed。独立静态核对filter及启动文本后决定新调用。

旧三目录result/rawteststdout/generatedCS/EXE保原blocked，没有退役或改写：candidate/build/lan784-{check,entry,family}-20261112-f9。完整最终Git+JSON投影工具输出 C:\Users\17559\.claude\projects\G--SteamLibrary-steamapps-common-Enter-the-Gungeon-multiplayer-mod\fabfc78c-1893-4425-aefa-6217f7b13ce2\tool-results\bg6sac1lb.txt。新轮若需要只修调用拓扑不改产品/清理guard，使用in-process脚本调用、独占新Out，旧拒绝不自删/挪。已通过fullcompile不再跑。
