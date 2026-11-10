# #596 落石尾段整合

## 候选与范围

- 基线`056e5d74`，原PR #597 head `92686d49`；整合产品候选`ceb14b26`，CLR runner显式引用修正后`fc9e1e69`。
- 产品仅`EtgMultiplayerRocketSync.ApplyRocketLanding`增加两行：原VFX之后按真实`template.SpawnObject`和`frame.target`执行Instantiate，identity rotation；原队列参数与终包去重保留。
- 原生依据：`decompiled/SkyRocket.cs:148–165`确有爆炸→VFX→SpawnObject顺序。圈原trigger/10秒与0.3秒收尾不重写，不新增协议、资源、timer或guard。
- 当前工作按2026-11-11新用户口径：**PR合入后直接关闭对应功能Issue，不做实机测试**。行政关闭不增加验收勾选，不证明原生行为。

## 原有夹具兼容与新执行入口

- `test_rocket_landing_queue.ps1`从“VFX必须最后一句”改为“精确顶层VFX if位于爆炸分支之后”，允许其后原生SpawnObject尾段；queue参数与原负控仍检查。
- Queue模型补Vector2→Vector3、Quaternion、Instantiate/SpawnObject边界；Spawn模型补已合入的IgnoreExplosionQueues字段。
- Spawn缺consumer负控不再直接越界取spawns[0]：空时用失败断言继续完成19项，未弱化位置/旋转/对象要求。
- 新`tests/run_rocket_landing_clr.ps1`调用既有AST/Prepare入口，真正编译实际提取的landing、完整Tick/HandleRocketEnd/packet成员并运行；五组分别候选、修前无consumer、错位置、队列候选、强制false。Unity/模板解析/transport仍为明确模型，不是游戏副作用。

## 独立执行（execute-715，只执行、不改源码）

统一PS7：`C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe -NoProfile -NonInteractive`；候选目录`G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-integ-1110`。

1. `tools/build_review_candidate.ps1 -PlanOnly -SourceDirectory <candidate>/src -OutputDirectory %TEMP%/etgm-596-plan-20261111-r1`，timeout120000ms、exit0。419源/63PNG/18引用，compiler未调用。
2. 同工具`-RetainCandidate -CompileTimeoutSeconds 120 -SourceDirectory <candidate>/src -OutputDirectory %TEMP%/etgm-596-build-20261111-r1`，timeout180000ms、exit0，实际419源完整编译0错误/73警告。toolHead/sourceHead均ceb14b26；后续只改测试runner/文档，产品源不变。DLL仅在私有目录，不部署。
3. `tests/run_rocket_landing_clr.ps1 -OutputDirectory %TEMP%/etgm-596-clr-20261111-r3 -Baseline 056e5d74c28d8d5d0f7899f11925b973386d5793`，timeout300000ms、exit0，实际候选fc9e1e69。

| CLR case | compile/test exit | checks/failures | 判定 |
|---|---|---|---|
| spawn-candidate | 0/0 | 19/0 | 候选模型通过 |
| spawn-before | 0/1 | 19/11 | 缺consumer负控按预期拒绝 |
| spawn-wrong-position | 0/1 | 19/1 | 唯一位置负控按预期拒绝 |
| queue-candidate | 0/0 | 35/0 | 队列模型通过 |
| queue-forced | 0/1 | 35/3 | 仅true队列参数三处按预期拒绝 |

对应AST正向/负控另有记录，不能替代上述真实CLR。r1缺System.Core导致3个spawn编译CS0246，r2补Core后仍缺System导致CS0012，均未执行spawn模型；r3补齐显式引用后才通过。旧r1/r2失败不改写。r1→r2失败集合不变为一次无进展，r2→r3降至零。

主日志`build/issue596-{plan,build,clr}-r1.log`及`build/issue596-clr-r2.log`/`-r3.log`；结构化结果位于上述TEMP目录的`result.json`/`clr-result.json`。不引入哈希或manifest门。

## 验证边界

本轮未启动EtG/Steam，没有正常AdvancedDraGun Roar、真实进入圈trigger、禁枪/变灰、10秒寿命、0.3秒缩圈、跨端时刻或像素验收。未用WINDOW，N/T不适用。R1/R2保持未勾；不得因代码合入或行政关票把它们写通过。

## 收尾

原PR #597经PR #717合入`67c40962`后关闭重复入口；Issue #596按用户要求关闭，仍1/4（本轮+0），没有实机验收。三轮CLR的生成源码与执行程序已核归属、重解析点、进程依赖后清理，保留原失败/成功日志与结构化结果、单独候选DLL。不触先前被拒TEMP范围或local保护边界。原主检出WIP未纳入本票。
