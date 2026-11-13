# 修补后第二轮实际检查

候选`f67a6f81`，含Adrenaline、Drill、FF最小修补及PR932 D2编码。19条命令各一次：14 outer exit0、5 exit1，均无timeout；不是整轮全绿。完整结果与argv/原文在`build/goal-final280-20261114-r2/`，只对应本候选。

| 范围 | 实际结果 |
|---|---|
| full | 482源/63PNG/18引用，编译0、101警告、0diagnostics，EXITED/drained |
| Authority | 原290/0，compile/run0；extra controls0不等于原用例未跑 |
| Gunslinger | None两个order各25/0；16负控compile0/test1且真FAIL，6个负控提前结束于5项，其余10个25项 |
| JammedCLR | 正44/0；三变异各44项、12/9/5 FAIL，fixture testExit实际0，runner按mutationDetected判，不冒test1 |
| BossIL | 48/0；后段Jammed真实23/1，旧发布者count5量具失败 |
| DayIL | 40/0及1 UNVERIFIABLE，缺证不计通过 |
| Drill | metadata94/0、runtime371/0（原354+17）；skip-retransmit360/2，compile0/test1/wrapper0/unexpected0 |
| FF | 正26scenarios/139checks PASS；同新fixture编95源26scenarios/123checks/7真实FAIL，compile0/test1/wrapper0 |
| D2 | 97checks PASS；只编码范围，不代实际帧或全传输分配 |
| Opcode | 210可达、自测捕获；不冒完整策略/机制验收 |
| Creation正+三变异 | 四项CS0102重复lateAttempted字段，checks0/testExit空；NOTRUN，不算负控成功 |

Drill正原文覆盖丢首/中段/ACK、重复无重复几何/warp/unlock、三peer水位与重连/reset。负控两个具名FAIL是首个未确认事件未重发、未接认证累计ACK/定时retry；仅loss方法提前少11项，原其它继续，不冒371全跑。Cecil只读原module；physics/TileMap/warp/transport/Harmony仍fake，不冒真实UDP。

FF旧源七FAIL覆盖Claim/Blank重发、结果/收据丢失、多端水位及后序Stop超车；不是编译失败或崩溃。修后不用重掷proc或双伤。两项手改ACK字段的前报已反驳为异常/防越权边界未核，不追加guard；不能称上层非pose origin已统一校验。

独立raw核完成：命令/计划、full与关键真实结果及失败范围确认；Drill专项由另一只读核验者亲读原文，职责分开，均未重跑。清理只按runner报告来源，当前其它生成物待主控精确收尾。

r1与本轮5项失败保留。Creation占位与Jammed23最后量具修订只影响对应检查，后续仅这5项补跑；新增PR933合法zero状态另作增量，r2full不含它。其余成功终态不重启，Adrenaline94新正/旧源12/1已独立成立，不重复。

验收+0，源码组合尚未远端接受；实机/平台/存档/Steam/四端/像素未验，未部署/发行/WINDOW。
