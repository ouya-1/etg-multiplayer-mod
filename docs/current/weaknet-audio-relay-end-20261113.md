# 音频中继终点背压

2026-11-13，关联[#899](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/899)、原PR905、#220/#372。保已接受#898位置误播修复，不代#906冷初始化/#907，不改父票历史。

## 当前51主线整合

从clean accepted `51b009161ed80d813b11dadac46592f01fb23c04`（#492/908及cleanup）在独立worktree正常no-commit/no-ff融合原PR905/head `ddb0d42e0ca2d2d33904da33afd442e4dd3e0228`，原base `6306b1b8829bf08b99474140c3aee0df9b90c266`。保原祖先及#898/904位置帧、#492/268、#494/#887/#892/S4/S5与全部主线；wire255/compat268/plugin0.268.0不变。

只八个原路径融合：产品仍原Transport两hunks；Residual保当前#898八例、byte slot及helpers，仅追加RegisterRelayEndTests；新六例原样；child保已接受GameDirectory/ExtractorPath/OutputDirectory处理，仅新增编译清单两行。当前进度：已勾 3/3（本轮 +0），仅原有限离线条款。main非编辑实际current409/0、actualGit51修前409/3三指定End数量断言（另406据summary）、full465/63/18/0diag100warn、badge42/0+wiring5/0.268.0通过；原6306结果只历史。产品/fixture主体/raw限定分核完，Destroy恰一次仍缺证；当前只表述StopAll/Unregister各一次、目标已destroyed，重复ACK/Pump无第二End/Post，不改产品或加验收门。W受检e9e8e854应用C9868645e，src/tests/tools空diff只mainGit来源，应用后full/badge另通过，原文3Read/3证据限定核完；已PR910合main1dcdd616并关899/原905，正文state精确回读。

## 限定修复

原受检基线6306b1b8829bf08b99474140c3aee0df9b90c266，wire255/compat267。原独立worktree四路径暂存停止后由main非编辑执行；installed wf-checker仍要求取消的hash回执，BLOCKED保，不改配置或伪称checker执行。

source单退役时，目的peer音频sender因最早ACK缺失达到序号跨度64，即使仅一条pending也无法入队。原SendRelayEnd跳过满窗口、随后退休identity删除，End未进入outbox，ACK解压后无再生成依据。

产品只在既有Transport两个局部改动：满窗目的端已有relay emitter时，将退休End保在tracked.frame、加入原lifecycle；原生命周期CanEnqueue先检查，窗口解压后编码/入queue/删除tracked。只对已经排进退休队列的relayed记录判End；正常alive relay仍不进队列。未满peer原即时End路径、normal源End、host自身租约、peer/floor/scope清理、wire/版本不改。不新增ACK框架、pending表、baseline或罕见guard。

## 原6306夹具与执行（历史）

RelayEndTests以合法按序同身份source uplink wire作为外部边界，非实际native source捕获。产品HandleUplink、relay sender、destination Feed/Inbox/ACK/Pump运行，nativeFake/Wwise明确为记录对象的桩，不是真实Wwise。64个具体Event被destination实际接收/消费，只首ACK暂不返回，后63个逐个返回host；sender Count1/Next65/span64。source FixtureDropPeer后正常Tick退休，destination连接对象/sender/stream保持原物；返回首ACK后End同identity/seq65送达、Stop/Unregister/Destroy一次；duck→gun升级恢复stop，重复Pump/ACK不二次清理。正常源End、未满第三端、双租约、floor/wire清理与目的断连作具体控制。

| 检查 | 原6306结果，非当前51执行 |
|---|---|
| 原current完整音频 | compile/test/native元数据读取0，401项全PASS（旧395+新6） |
| 同夹具Git6306修前 | compile0/test1；401项中3FAIL，其它398PASS |
| 精确负控 | gun、duck升级End及two-owned-leases控制都在第221行实际终点数量断言红；不是仅两个目标红，也不是前置pending断言 |
| 全产品 | 464源/63资源/18引用，compiler0、0错误/100警告，builder摘要非逐条warning审计 |
| 固定执行 | 三outer0/1/0，无超时；原四路径停止编辑且执行前后未变由main记录 |

normal源End/清scope/目的断连三控制在两侧PASS；双租约控制同样检出旧退休End遗漏。native IL只Cecil元数据，不运行游戏或Wwise。负控日志不打印received实际少/多数量，raw审核单独只确认数量判据失败；遗漏机制来自独立产品源码与夹具调用链联结，不以exit或汇总自行证明。

## 当前限定核验

产品10调用/3源、fixture12调用/6源、raw7调用/3证据分开：满窗存End→ACK开窗→现生命周期用当前stream/seq入队并移除，活relay不在队列；fixture64实际Event/仅首ACK暂留/源退休/目的保持/六case对象字段成立，child只一注册+两源清单行，保898八例。原文确认409/0与409/3三标签line221，但未逐409核同序列，不用count失败独证遗漏。旧395完整语义未逐项重核，所有输入binding与现场清理非独立。旧“Stop/Unregister/Destroy一次”简称需收窄：Destroy只有布尔结果，没有调用计数；旧原result不改，本轮不声称Destroy精确次数。见[当前证据](evidence-audio899-current-20261113/staged-r1/source-verification.md)。

## 原核验与来源

产品实际补丁11调用/3源限定confirmed；raw12调用逐读401/0与398/3、具体失败/控制/metadata及builder回执限定confirmed。夹具初轮非空/身份/退休路径已核，但错误回执路径与必要seam范围不足保unverifiable；补证3Read/2份seam与正确回执限定confirmed：Feed/Pump/ACK和FixtureDropPeer真调用产品，nativeFake仅记录对象，观察不混主机/第三端；原unverifiable报告保。verifier不执行命令；source/Git/归档/清理main来源，不冒完整输入独立binding。

[轻量原始结果及核验](evidence-weaknet899-20261113/result.json)历史原样保命令、退出、raw和缺证，不改写为本轮执行，不提交生成EXE/DLL/游戏反编译源码或资源。原三项仅限定离线，不追加全量binding门；当前仍3/3（本轮+0），不因主线融合补勾。

## 清理与未验

原四899-r1 TEMP生成副本已核绝对范围、祖先/叶reparse、SID owner、子进程终点、可取得消费者后退役；最小raw、实际候选、Git原版保留，重验重新生成输入。不可取得系统进程字段保持未知。原清理未触旧#898r1/#887保护拒清、local、正式插件、资源、存档配置/.codegraph；当前51新生成源/EXE/依赖/member-span metadata与Git原十一源副本已按事前登记及owner/reparse/可取得消费者核后退役，最小raw/result与candidate保；native-compile.log在跑前就列可选，不是修改已拒门。W badge重复日志也已字面归档后清。所有旧拒清包含898current63/r1/887/492/local均不触、不扩大scope；不统计回收字节。

无native游戏/真实Wwise/听感/Steam/公网弱网/部署/发行，完整独立binding仍缺证，未用WINDOW。合对应PR后行政关功能票不补实机通过、不关父表；全项目弱网审查仍未完成。
