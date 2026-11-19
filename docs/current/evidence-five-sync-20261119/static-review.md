# 独立静态复核结论

2026-11-19。本文件汇总与实现、命令执行分开的只读核查；LIMITED ACCEPT不代表实机验收。未使用WINDOW。

| 范围 | 反驳核查与修订后结论 |
|---|---|
| #1265 / #19 | 原生Pause被拒后仍调用两个菜单开书入口的缺口成立；上传行被Revert销毁后每帧重建，单机Esc持续走子菜单。PR1269入口拦截、上传退役及原生子菜单判定恢复有限接受。Book旧替身放宽动画行为已改提取真实公开开关书入口，旧结果/夹具失败保留。 |
| #1266 | 核对实际游戏程序集Update与Landing转译匹配，保原生失败/成功、远端driver脚底补偿和主机ghost。首次进入多揭示出口改为捕获真实原生遮挡调用；同进程恢复旧缓存位置抢先应用、同epoch再次重连不进journal的漏口经a8ff6950修复。重新获席清旧frame/水位，等新状态；恢复期间不抢Apply，在线重复不拉人。两处修订限定接受。 |
| #1267 | 实际0x6C信封白名单漏口已补；主机checkpoint迁移旧Crest epoch导致编码失败已在既有Rebase步骤更新所有玩家帧。两阻断消除，限定接受。最终删队列未读packet/txn/source，正常/失效Crest分支都先处理专属帧，receivedAt仍用于耗时统计，静核无行为影响。真实发送使用Event/ReliableNoNagle；run scope允许跨楼层消费，认证来源/slot/participant/operation和epoch继续归属。Crest未另核OriginBinding等价，未将其描述为已验证条件。SDK可靠投递不代业务应用确认。 |
| #1268 | 变长环境包、操作码/ACK、分块重播序号、三房原点/扩容和本地爆炸来源核查成立。迟到建房后挂起位置缺续接已修：只在本次鼠三房包含目标FLOOR格时启动现役RestoreTeleporterJournalPosition；等待后沿原身份、玩家、epoch、floor、data及XY检查。修订限定接受。 |
| #1270 | 实际IL证明ForceTerminateClosing后单次MoveNext跳过原关闭等待并执行尾段；书控制器/书签协程停止范围正确。queuedUnlock的真实Instantiate重载及$this字段匹配，临时根失活销毁不补确认。PauseRaw后交接保真正暂停/禁退/他源锁，同次DoGameOver可进入结果书；四页shader/缓存保留，限定接受。 |

命令结果分别见各子目录。所有接受仅针对明确源码、IL和离线范围；Unity真实协程调度、对象销毁、资源加载、设备输入、像素、Steam/LAN多端及正常完整流程未运行。测试中的引擎、IO或网络端点由各结果说明，不以断言数代替产品完成率。
