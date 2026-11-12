# 属性镜像当前源码核验

`verify-stats837-current-source`独立Opus：限定`confirmed`（静态），10调查调用/6源码，无shell/编译/执行日志。候选C Git `5526b194490af55ffbe72a1898f99a1862452293`，PR844/main融合原PR843；冻结/clean与候选关系由main交接，diff为stats837-current.diff，verifier未自行Git。

- Stats:142–147取消revision门，沿0.2s定时全快照；:220–224只拒严格旧版，同版仍对账而不重计snapshotsApplied。:240–247已有self-row drift置baseline=false，:104–121保0.25s门并绕普通同值去重。
- :120–127实际发送分支仅Sent/BufferConsumed推进lastSent/baseline/dirty/localtable/tx；:113先设计时器，暂拒到下一eligible tick重新:112采当前值。普通同值去重:114–118仍可清dirty而不发送，不能概括成所有dirty修改都依赖Sent。
- World:583–587真实wrapper返回NotConnected或TrySendTo结果，:532–540原封套门保；:710–739/:788–789仍过peer/recovery准入。Stats:181–183已有变化可置timer0，所以稳定5Hz不是全部事件硬上限。
- WorldLoot:346–358已连接槽values[4]用于主机reward，StatsWire:54–61对应Coolness；产品diff只Stats/Wire，不改reward算法或原生属性。Wire:38–45/:178–189推四槽408B、稳定名义每peer2040B/s裸payload，不含封套/传输开销。
- runner:58–81完整Stats/Wire/Transport并抽实际wrapper/协议常量；fixture:13/:32/:35–48明确GetStatValue/readiness/SDK接受/广播为stub。:75–77/:156–184用真实BuildSnapshot人工构造matching修复快照，没有corrective uplink→host Accept→snapshot完整网络链。静态分组23+19+6+14=62 Check，不称62独立网络场景。

初始0x94获SDK接受却全丢、host快照从未有mine槽时，Stats:229–247遍历不到mine不触发drift，属于既有未修边界，不扩大候选或声称全部初始收敛。未读当前/历史执行日志，当前执行由另一结果核负责；未Unity/SDK/真实网络/奖励/像素/WINDOW，不代整体正确性。无新raw疑点。
