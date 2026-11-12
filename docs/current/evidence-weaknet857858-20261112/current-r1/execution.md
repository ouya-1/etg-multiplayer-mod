# 当前组合执行

候选24196a6fa6af850e110bed83af0802976d542f75，基线已接受PR867/main6f8d344c。执行来源：非编辑general-purpose/Sonnet `execute-wire857858-current-r1`，最多12调用；旧wf-checker身份回执定义冲突不用于本轮，不修改代理配置。编辑/执行/独立静态核分开。

固定命令：

```powershell
& 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe' -NoProfile -NonInteractive -File 'C:\Users\17559\AppData\Local\Temp\etgm-triage-20261110\scripts\check_wire857858_current.ps1' -ExpectedCommit 24196a6fa6af850e110bed83af0802976d542f75
```

工具timeout600000ms，outer exit0，三入口各一次。完整编译外180000ms/compiler150秒，两个局部外120000ms/各child30000ms。精确子命令、参数、cwd、exits和日志位置在[result.json](result.json)，字面日志在[raw.json](raw.json)。

- 完整产品：唯一case ran=true/exit0；460源码、63PNG、18refs，0诊断/100warnings。完整compiler/rsp自清，只结构摘要；没有逐warning全文审计。
- Boss：compile/run各0，VALIDATION checks742，TRACE COMPLETE published120，最终PASS checks4521。4521为Check次数，不是独立场景数。
- Hover：pose与existing-wire四compile/run均0、无timeout。自编译WriteHoverPose和QuantiseHoverRel均GetBytes0/directArrays0。SUMMARY checks186 functionalFailures0 allocationFailures0 failures0；精确总186=185功能Check+1IL断言。旧literal49条HOVERWIRE PASS后HOVERWIRE OK。
- Boss/Hover编译stdout及全部stderr为空；aggregate accepted=true。旧原负控、本轮之前的r1失败不重跑或改写。

执行者亲核前后HEAD同上述候选，status --porcelain=v1均空，运行后停写。所有四输出owner OUYA-PC\17559、祖先/条目无reparse，相关活进程空，残留.cs/.exe空；Boss exe/Hover生成物由各runner清理，无额外手删。完整产品RetainCandidate DLL与轻量结果保留，非正式部署。

输出为TEMP/etgm-wire857858-build-current-r1、TEMP/etgm-boss857-model-current-r1、TEMP/etgm-hover858-model-current-r1，以及TEMP/etgm-triage-20261110/wire857858-current-r1。当前独立原文核另记；Git/清理是执行者来源，不能冒称无shell verifier亲执行。

未Unity/EtG/SDK/Steam/native/shippingIL/GC/FPS/像素/全流程；未WINDOW，N/T不适用。原生缺证不因离线通过或行政关票消失。
