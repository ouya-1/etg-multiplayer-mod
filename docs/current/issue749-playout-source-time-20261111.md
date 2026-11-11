# 播放历史源时间

2026-11-11，关联[#749](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/749)，产品候选`ea6e3d303813163ec250fc108f463667a07f10d3`，基线`458b5d9a`。

## 修复与独立核验

`PlayoutClock.Observe`改为返回稳定的相对源秒，`RenderTime`统一将本地时间减delay与offset。历史样本间隔不再随着offset重估被压缩，不新增速度限幅或更大的时间兜底。两处产品调用Observe→Add、RenderTime→Sample保持同域；同seq修订不更改原时间。独立静态核验confirmed该窄修复与调用链。

原反例：源tick1000/1050ms、位置0/0.3在本地arrival10秒一起收到，旧stamp约10/10.001，让0.3/50ms变成0.3/1ms并产生约30.3的外推。修后历史0/0.05，中点0.15、外推终点0.9。

## 当前组合交付

PR760 `5679a338`基线，组合受检`0c7d4a39`，协议249不变。按授权合入后关闭#749，保3/3（本轮+0），实机未验。execute-715一次独立执行：全产品442源/63PNG/18refs compile0、0错误73警告；播放compile0/test0，28/0及静态接线4项；同批死亡宽限15/0。verify-534-product读实际代码、wrapper日志及full结果，限定共存与当前离线结果confirmed。

runner补可选独占TEMP输出及删除前owner/祖先重解析/实际消费者检查，Stop-Transcript放内层finally使清理异常时也收尾。原清理缺口先经独立核验；主控保原编译参数/断言，组合verifier未独立比较适配前差异，不扩大其结论。

命令/退出在`%TEMP%\etgm-triage-20261110\integrated-747-749-r1/checks.json`：指定PS7禁profile，full180000ms/compile150s，本票120000ms；该根`playout.log`保存完整C#28/0输出，不仅依赖transcript。JITTER仍97/711对0/711，extrapolated7/delay0.138，仅合成读数。`%TEMP%\etgm749-integrated-r1`的EXE已清、保result.log，full保当前DLL/result、scratch已清。用户主检出test_playout.ps1 WIP未动，旧checker BLOCKED未改写。未实机、部署、发行或WINDOW。

## 原独立检查

编辑代理未执行检查。专用checker因旧固定身份回执要求与当前禁新增身份工程冲突而BLOCKED，未运行任何测试；此记录保留。主会话未编辑这三个产品/测试文件，之后直接独立执行以下两项，再交独立静态核验代理审查代码和证据。

1. 指定PowerShell7 `-NoProfile -NonInteractive -File <candidate>/tests/test_playout_temp.ps1`，timeout120000ms，exit0。真实候选Playout/SampleHistory与PlayoutTests编译exit0、执行**28项/0失败**；另4项字符串接线检查通过。旧21项保留，新增7项同arrival反例。输出包括`JITTER legacy backwards=97/711 playout backwards=0/711 extrapolated=7 delay=0.138`，仅合成模型读数。
2. 主树`tools/build_review_candidate.ps1 -Target Product -SourceDirectory <candidate>/src -OutputDirectory <TEMP>/etgm-full-749-20261111-52 -CompileTimeoutSeconds 120`，timeout180000ms，exit0，**440源/63PNG/18引用，0错误、73警告**。

证据：本机`%TEMP%/etgm-playout-20261111-154153-719-10580/result.log`记录编译/测试exit0与wiring；C#的28/0行见本会话PowerShell原始工具输出，transcript文件未捕获该行，不能说该日志逐字含28/0。完整编译`%TEMP%/etgm-full-749-20261111-52/result.json`指向上述commit与候选源目录。

## 边界

未执行修改前反例、游戏/Unity/Steam/真实网络或像素验收；接线字符串检查不等于真实Session调用测试；离线模型不是整体卡顿根因证明。未使用WINDOW、未部署/发行，主检出用户未提交的`tests/test_playout.ps1`未动。

新runner仅TEMP输出，生成EXE已删除；完整编译临时目录已自清，仅留轻量结果/日志。开放源码候选保留，不触碰local/.codegraph/用户产物。
