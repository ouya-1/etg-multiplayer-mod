# Legacy逐消息投递修复

2026-11-12，refs #828，承接#8的默认Steam事件可靠性剩余项。候选基于 `db5a4879`；不是自动切换Sockets，不改变协议、通道或业务载荷。

## 当前接收

已PR839合入并关#828/原834，保3/3(+0)、真实Steam/HOL未验。主控接受后核绝对路径/owner/祖先与叶重解析点/消费者/证据依赖，删除本轮五份重复adapter/R13日志及旧#469 DLL；保Git完整raw/result/核验、原result/aggregate、当前#828与回退#826 DLL。切片/EXE/scratch仅runner自清来源；peer历史输入由原会话管理。未来fresh再生、旧结果不改，local/旧拒绝/正式资源存档未触碰。

2026-11-12，当前进度：已勾 3/3（本轮 +0）。基线PR836/main `de9cd89e`，原PR834正常融合为`03dedb96`，唯旧PROJECT_STATUS冲突保现行，未改原产品/测试。实际受检`ac3d889e`：独立完整458源/63资源/18引用、compiler0/0diagnostic/100warnings（builder摘要），adapter80/0及R13失败0、四compile/test0、23/22条CS0649、无超时。源码/实际原文接受门及R13维护分别限定独立confirmed。checker报告前后HEAD/clean不变，但verifier未在归档看到Git终态stdout，身份只保checker/main来源，不补回执。新增undefined Delivery的bad-delivery拒发是switch实际增量，不宣称所有非法policy行为不变。原db5负控42通过/38失败与其R13未跑保旧来源，不冒本轮重跑。主控再次通过Context7核Steam官方EP2PSend：Reliable2无额外Nagle合包，WithBuffering3攒MTU或约200ms；这不证明真实延迟/HOL。检查无待修问题后正常合入关#828/旧834，不关#8/#15，未实机/部署/发行/WINDOW。

## 修复与限定核验

Legacy `SteamP2PTransport.TrySend` 不再用全局探针档覆盖生产逐消息 `DeliveryKind`：

- Unreliable → SDK Unreliable；UnreliableNoDelay → SDK UnreliableNoDelay。
- Reliable → SDK ReliableWithBuffering；ReliableNoNagle → SDK Reliable（不额外Nagle合包）。
- 保留历史helper/探针，显式可靠探针改为ReliableNoNagle以维持旧SDK模式；诊断改为per-policy，移除过时“所有生产包均不可靠”的说明。

[Steam官方EP2PSend文档](https://partner.steamgames.com/doc/api/ISteamNetworking#EP2PSend)由主编排通过Context7读取：WithBuffering额外等待MTU或约200ms；本票不声称可靠流没有队头阻塞成本。

独立verifier确认实际switch与SDK调用实参、探针语义及fake-SDK测试链。新的测试编译原样adapter整类、ProbeSendPolicy和真实策略表，不是另造TrySend模型。

## 实际执行

独立checker与编辑者分离，固定仓库指定PowerShell 7、`-NoProfile -NonInteractive`，每条各执行一次，外层timeout120000ms。

```powershell
& $P -NoProfile -NonInteractive -File "$C\tests\test_steam_legacy_delivery.ps1" -SourceDirectory "$C\src" -OutputDirectory "$env:TEMP\etgm-steam-legacy-delivery-828-r1" -TimeoutSeconds 20
& $P -NoProfile -NonInteractive -File "$B\tests\test_steam_legacy_delivery.ps1" -SourceDirectory "$B\src" -OutputDirectory "$env:TEMP\etgm-steam-legacy-delivery-828-baseline-r1" -TimeoutSeconds 20
& $P -NoProfile -NonInteractive -File "$Main\tools\build_review_candidate.ps1" -SourceDirectory "$C\src" -OutputDirectory "$env:TEMP\etgm-828-build-r1" -CompileTimeoutSeconds 90
```

C为冻结候选；B为 `db5a4879` 五个相关产品源、R13Main加相同候选测试，由主编排准备。[精确命令、原始测试输出和结果](evidence-weaknet828-20261112/result.json)。

- 正控：adapter 80/0，R13 managed contracts 0失败，四次compile/test均exit0。
- 修前负控：编译0、adapter exit1，42通过/38失败。R13未运行，因为前序按预期失败；不能记为基线R13通过。38是断言数，不是38种独立缺陷。
- 完整产品编译：457源、63PNG、18引用，compiler exit0，100警告、0错误，scratch/DLL已清理。
- 独立静态核验亲读正控raw、负控及编译result；负控逐行raw由主编排另读确认，不声称静态verifier亲读了全部编译stdout。

## 边界与清理

真实Steam收发、公网丢包恢复、Nagle时长/HOL、Unity和画面均未运行；旧PS5.1/SHA/正式DLL依赖的R13 wrapper未跑，新入口只复用managed测试。SDK为stub，编译通过不代网络验收。未使用WINDOW，未部署发行。

正负控新exe/切片和完整编译scratch/DLL已清理；保留最小日志/结果、待合候选及必要修前输入，不触碰正式插件、资源、存档、local或.codegraph。主检出WIP不变，提交分支推送不等于已合main。
