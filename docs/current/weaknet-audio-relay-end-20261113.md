# 音频中继终点背压

2026-11-13，关联[#899](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/899)、#220/#372。不混#898位置误播、不改父票历史。

## 限定修复

受检基线6306b1b8829bf08b99474140c3aee0df9b90c266，wire255/compat267。独立worktree四路径暂存停止后由main非编辑执行；installed wf-checker仍要求取消的hash回执，BLOCKED保，不改配置或伪称checker执行。

source单退役时，目的peer音频sender因最早ACK缺失达到序号跨度64，即使仅一条pending也无法入队。原SendRelayEnd跳过满窗口、随后退休identity删除，End未进入outbox，ACK解压后无再生成依据。

产品只在既有Transport两个局部改动：满窗目的端已有relay emitter时，将退休End保在tracked.frame、加入原lifecycle；原生命周期CanEnqueue先检查，窗口解压后编码/入queue/删除tracked。只对已经排进退休队列的relayed记录判End；正常alive relay仍不进队列。未满peer原即时End路径、normal源End、host自身租约、peer/floor/scope清理、wire/版本不改。不新增ACK框架、pending表、baseline或罕见guard。

## 实际夹具与执行

新RelayEndTests以合法按序同身份source uplink wire作为外部边界，非实际native source捕获。产品HandleUplink、relay sender、destination Feed/Inbox/ACK/Pump以及nativeFake完整运行。64个具体Event被destination实际接收/消费，只首ACK暂不返回，后63个逐个返回host；sender Count1/Next65/span64。source FixtureDropPeer后正常Tick退休，destination连接对象/sender/stream保持原物；返回首ACK后End同identity/seq65送达、Stop/Unregister/Destroy一次；duck→gun升级恢复stop，重复Pump/ACK不二次清理。正常源End、未满第三端、双租约、floor/wire清理与目的断连作具体控制。

| 检查 | 结果 |
|---|---|
| 当前完整音频 | compile/test/native元数据读取0，401项全PASS（旧395+新6） |
| 同夹具Git6306修前 | compile0/test1；401项中3FAIL，其它398PASS |
| 精确负控 | gun、duck升级End及two-owned-leases控制都在第221行实际终点数量断言红；不是仅两个目标红，也不是前置pending断言 |
| 全产品 | 464源/63资源/18引用，compiler0、0错误/100警告，builder摘要非逐条warning审计 |
| 固定执行 | 三outer0/1/0，无超时；四路径停止编辑且执行前后未变由main记录 |

normal源End/清scope/目的断连三控制在两侧PASS；双租约控制同样检出旧退休End遗漏。native IL只Cecil元数据，不运行游戏或Wwise。负控日志不打印received实际少/多数量，raw审核单独只确认数量判据失败；遗漏机制来自独立产品源码与夹具调用链联结，不以exit或汇总自行证明。

## 核验与来源

产品实际补丁11调用/3源限定confirmed；raw12调用逐读401/0与398/3、具体失败/控制/metadata及builder回执限定confirmed。夹具初轮非空/身份/退休路径已核，但错误回执路径与必要seam范围不足保unverifiable；补证3Read/2份seam与正确回执限定confirmed：Feed/Pump/ACK和FixtureDropPeer真调用产品，nativeFake仅记录对象，观察不混主机/第三端；原unverifiable报告保。verifier不执行命令；source/Git/归档/清理main来源，不冒完整输入独立binding。

[轻量原始结果及核验](evidence-weaknet899-20261113/result.json)保命令、退出、raw和缺证，不提交生成EXE/DLL/游戏反编译源码或资源。当前进度按票面原三项逐句判，不追加全量binding门；正式commit/PR交付时写票面。

## 清理与未验

四899-r1 TEMP生成副本已核绝对范围、祖先/叶reparse、SID owner、子进程终点、可取得消费者后退役；最小raw、实际候选、Git原版保留，重验重新生成输入。不可取得系统进程字段保持未知。未触旧#898r1/#887保护拒清、local、正式插件、资源、存档配置/.codegraph；不统计回收字节。

无native游戏/真实Wwise/听感/Steam/公网弱网/部署/发行，未用WINDOW。合对应PR后行政关功能票不补实机通过、不关父表；全项目弱网审查仍未完成。
