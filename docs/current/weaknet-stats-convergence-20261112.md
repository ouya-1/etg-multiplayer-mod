# 弱网属性镜像收敛（#837）

日期2026-11-12，基线 `de9cd89e`。只处理末份0x95丢失后稳定镜像不更新、已存在自槽漂移补发被同值去重吞掉，以及0x94发送暂拒却被记作成功。关联 #8/#10，不更改原生属性或房间奖励规则。

## 当前接收

2026-11-12，当前进度：已勾 3/3（本轮 +0）。基线已接受PR844/main `b90d9283`，正常融合原PR843，四产品/测试与原交付相同；摘要不恢复旧状态。受检`5526b194`当前独立完整458源编译compiler0/0diag/100warnings（builder摘要），62Check/0失败、22CS0649原始中文诊断乱码保，named compile/test0/无超时、两child/outer0，各一次。源码范围与[当前原文结果](evidence-weaknet837-20261112/current-r1/verification.md)分别限定独立confirmed；执行者后置只读foreach命令语法错误exit1，改只读核后0，suite未改/未重跑。不重复原r1修前对照。稳态下行重发/已有自槽漂移纠正/暂拒不提交为本票范围；初始SDK接受但全部上行丢且host缺自槽仍未修，未实机/部署/发行/WINDOW。已PR846合入并关#837/原843，不因本票关闭#8/#10。重复compile/test日志与旧#829 DLL已核归属/无消费者后退役，保当前#837/回退#830与Git原文；peer原证据/输入由原消费者管理，local及旧拒绝不碰。

## 修复与成本

主机沿用0.2秒计时器周期发送全快照，稳定期即使revision不变也发送。四人payload408B，名义每peer2040B/s、三个6120B/s，不含信封和传输开销；已有属性变化立即将timer置0，不能把稳定5Hz估计说成所有事件下硬上限。

自槽不一致将baseline置未发送，绕过普通同值去重；0.25秒上行下限仍保留。只有Sent/BufferConsumed才提交lastSent/baseline/dirty/本地镜像；暂拒保留任务，下次采集当前值，不重发已过时的拒收副本。

接收端只拒旧revision，同revision仍对账，避免SDK收下但UDP丢纠正上行之后再被同revision门永久挡住。相同表值Apply不增revision，匹配自槽不触发上行回声，新revision计数保持。过时“无消费者”注释改为实际WorldLoot主机Coolness消费者；纯下行丢包不等于主机奖励错误。

## 执行与独立核验

原editor遇API402中断只留下两源文件，main补齐两测试和同revision修复后冻结四文件。原wf-checker因固定内容哈希规则冲突BLOCKED、零执行；不改写它为通过。另一会话委派非编辑者 `execute-peer-stats837-r1` 各运行约定三条命令一次，tool timeout120000ms，测试内部30秒/编译90秒。

- 候选完整Stats/StatsWire/Transport + 真实try-send/协议声明切片：compile0、test0、外层0，62检查0失败；22条CS0649边界桩警告。
- 同一测试与修前七产品源：compile0、test1、外层1，62检查31失败/31通过，无超时。失败是具体断言，后续多项共用失败对象，不称31独立缺陷。
- 全产品：458源/63资源/18引用，compiler0、0 diagnostics、100 warnings，工具head a2ab3f60/source base de9cd89e，输入实际冻结候选src，不是只编干净HEAD。生成DLL/scratch自清，只有聚合JSON，未核compiler诊断原文。
- 独立Opus verifier亲读冻结patch/源码及测试seam，确认限定源码行为；另亲读正负test.log/result.json和全编译JSON，确认62/0、62/31及完整编译passed证据。外层命令exit/各一次/警告数由执行会话提供，不冒称verifier亲跑或核过编译全文。精确命令、结果与原始日志见 [轻量记录](evidence-weaknet837-20261112/result.json)。

## 未验边界

初始0x94被SDK收下但全丢、host从未有mine槽时，全快照缺mine并不会触发self drift。这是既有未修范围，不能称全部属性初始收敛。本票匹配修复快照由实际BuildSnapshot构造，未串实际纠正uplink到host Accept再回snapshot的完整网络链。

GetStatValue/readiness/SDK接受/广播是明确桩；未Unity/Steam/公网、真实奖励、四端或像素验收，未部署发行，未用WINDOW。无限实际丢包仍可能有界反复纠正，不承诺脱离交付前提的收敛。

生成切片/EXE与编译scratch/DLL已由runner核归属后清理，保留当前候选、修前必要输入和轻量结果等待PR组合。worktree含历史tracked local，不能直接force删除；未触碰正式插件/游戏资源/存档配置/.codegraph。最新main组合仍由合并会话复核，不借本基线通过冒充组合通过。
