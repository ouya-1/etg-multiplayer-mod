# 最后副本死亡宽限

关联[#747](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/747)，2026-11-11，基线`6db9c5fd`。仅修既有到期处理调度，不改协议/碰撞/死亡表现内容。

## 修复

`TickEnemyGhosts`原在`enemyStates.Count==0`早退后才调用`ExpireCorpseGraces`。最后一具普通非streamed敌人移出表、尚无死亡描述符时，1.5秒宽限无法到期。把已有条件与调用移至早退前，删除旧位置；每tick仍只调一次。迟到描述符原本可独立消费宽限，本修复不把问题说成已生成尸体永久泄漏。

## 当前组合交付

PR760 `5679a338`基线，组合受检`0c7d4a39`，协议249不变。按授权合入后关闭#747，保3/3（本轮+0），实机未验。execute-715独立一次执行：442源/63PNG/18refs compile0、0错误73警告；本票15/0、4条既有fixture警告；同批播放28/0及静态接线4项。verify-534-product独立回读实际候选/执行记录，限定共存与离线结果confirmed，不当原生生命周期通过。

runner补可选OutputDirectory，保独占TEMP；删除前核owner、祖先/叶重解析和所有实际消费者，不仅匹配测试进程。原文缺口先经独立核验，本轮补齐，不追改历史清理。编译参数/测试断言的前后比较由主控负责，组合verifier仅核当前runner，未独立核适配前差异。

精确命令/退出在`%TEMP%\etgm-triage-20261110\integrated-747-749-r1/checks.json`，指定PS7禁profile，full180000ms/compile150s、本票120000ms；`corpse.log`含15条PASS及清理结果，`%TEMP%\etgm747-integrated-r1`保compile/test日志，生成.cs/EXE已清。全产品结果/DLL留`%TEMP%\etgm-integrated-747-749-build-r1`，scratch已清。未实机、部署或WINDOW。

## 原独立检查

编辑、命令检查与静态核验由不同执行者完成。冻结候选为`.claude/worktrees/agent-a96e1194c2fe77e7e`的三文件暂存补丁：`src/EtgMultiplayerMod.cs`、`tests/EnemyCorpseGraceTests.cs`、`tests/test_enemy_corpse_grace.ps1`。

1. 指定PowerShell 7 `-NoProfile -NonInteractive -File <candidate>/tests/test_enemy_corpse_grace.ps1`，timeout120000ms，exit0；**15项/0失败**，4条CS0649桩字段警告。测试提取完整真实Tick与Grace字段/方法，不复制核心算法。覆盖空表未到期、恰到期一次Replay(null)、Take后不重复。
2. 主检出现役`tools/build_review_candidate.ps1 -Target Product -SourceDirectory <candidate>/src -OutputDirectory <TEMP>/etgm-full-747-20261111-52 -CompileTimeoutSeconds 120`，timeout180000ms，exit0。**439源、63PNG、18引用，0错误、73警告**。不RetainCandidate、不部署。
3. 独立静态核验confirmed限定修复及核心回归；产品差异只有前移调用。非空主体保留，但expiry与非空处理先后顺序改变，不宣称未测回调顺序全面等价。

本机最小证据：`%TEMP%/etgm-corpse-grace-747-b79f99773132454fbe020d379d437060/{compile.log,test.log}`；完整编译`%TEMP%/etgm-full-747-20261111-52/result.json`。完整编译原始compiler日志由现役runner删除，仅保包装输出和结构结果，不声称保留73条警告全文。

## 边界与清理

Replay是调用边界桩、Take后的描述符消费由调用方模拟；没有真实terminal/descriptor收包端到端、非空tick、Unity动画或最终尸体收尾验收。未实机、未部署、未发行、未使用WINDOW。

runner已删除本轮生成源码/EXE及完整编译临时目录，保轻量日志与结果；开放候选保留。历史local、用户WIP、.codegraph、正式插件/资源/存档均未触碰。后续顺序合入时保持这些未验边界。
