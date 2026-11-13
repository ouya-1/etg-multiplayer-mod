# 猎杀暂存执行原文限定核

refs #492。独立 `verify-hunt492-staged-raw`，8Read/Grep、3证据、0源码/命令，verdict=confirmed只限五完成记录与字面原文一致，不是产品正确性、patch/input绑定或实机验收。候选Wagent-a1f16d66a66979260/HEAD6943a9be/MERGEce33b14d/十stageSTOP为mainGit来源。

- result.json:19–38/150–166/208–226/282–299/314–330五记录outer0；375–379 notRun=[]/native/windowfalse。
- full:31–38/51–55/110–128与raw:8/14，180000/csc150s、465/63/18、compiler0/ran/waited/EXITED/drained/0diag100warn。警告只builder摘要。
- CLR:165–203/raw26/38，120000/compiletest0、独立数41具名PASS/summary41-0；cleanupCOMPLETE仅入口声明。
- Cecil:225–277/raw50/62，outer120000、twochild30000/exit0/terminaltrue、19PASS/summary19-0，nativeExecutionfalse，不冒原生调用。
- opcode raw68：227声明/201可达、policy200/93delta/1未分类/0reasons；11parser、Goop删除预期1不可达/mutated_exit1、policy漂移及7selftests全部caughttrue，sourceCopies0/filesystemMutations0。不把预期内存变异红当产品失败。
- badge raw74/80/92与result329–356：120000/compiletestouter0/42-0/wiring5/0.268.0，visualpending，没有full式terminal/drained。

raw96/execution3明确执行来源main非editor非installedchecker，重复wrapper/child/嵌入日志不重复计数。独立Git绑定、实际ReadAssembly范围、真实清理、installedchecker阻断根因和旧历史本身均未在该核重新证明；字段中写有限制不升级实际已独证。旧失败、2/4(+0)、N1N2/实机/存档/部署/WINDOW未验保。没有未决原文字段，STOP。
