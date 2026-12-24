# 弱网体验审查

2026-12-24 #3423：客机死亡流按持有后继的初次到达时间计空洞，严格超过 3 秒才跳过；补头不重新计时。已执行包重投仅触发累计 ACK，保留 0.1 秒限频及 5 秒保活。`8eafa3811` 上定向 23/23、Core 11/11、构建、Harmony、2096 通过；四种重连负控在初始基线命中。此前 `6ebf78248` 扩选 633 过、10 失败、59 未准入，不作全绿结论。仅离线，未用 WINDOW。

PR #3428 集成复验（`c6f223254`）：保留 #3444 的 `UdpConnectTarget`，`test_reconnect_broadcast_streams.ps1` 在新入口仍为 23/23。补头、不同年龄缺口、同拍多洞和重投 ACK 均通过；这是离线接收器结果，不证明公网能按时补包。

2026-11-26接续：#860随#1658实际修复[PR1661](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/1661)合入并按3/3关闭，逐格保新地面/清旧余部；独立128/0、旧128/42、首修128/43，591源0错49警，实机未验。父#9开放；以下11月旧诊断、48/3失败和缺证保留，最新证据见[项目审查](project-review-20261125.md)。

更新：2026-11-13。审查起点 `5086228f`；另一会话继续顺序合入主线，本轮只提交隔离候选，不覆盖主检出WIP。目标是弱网联机体验，不把一次扫描或一张PR当成全项目验收。

## #826当前整合

已PR836合入并关#826/原832，保3/3(+0)、实机未验。主控接受后核绝对路径/owner/祖先与叶重解析点/活跃消费者/证据依赖，删本轮重复Transcript及空模型目录、旧#470 DLL；保Git当前完整stdout/result/核验和peer旧负控原文、aggregate、当前#826及回退#469 DLL。peer原TEMP/负控输入由原会话管理，不越权清理；local/旧拒绝/正式资源存档不碰，无回收统计。

2026-11-12，当前进度：已勾 3/3（本轮 +0）。基线已接受PR833/main `d8190f56`；原PR832正常merge为`65bd573e`，4行产品和两测试保持原候选，自动文档融合保本会话进度。实际受检`f5f93d5c`：独立完整编译458源/63资源/18引用、compiler0/0diag/100warnings（builder摘要、非逐条警告审计），当前6例314项/0失败、compile/test0、四CS0649，两个child/outer0、前后clean。主控捕获真实stdout而非可能漏行的Transcript，源码/旧负控限制及[当前原始执行接受合同](evidence-weaknet826-20261112/current-r1/verification.md)分别独立限定confirmed。原修前6例4失败/112断言仅原508基线证据，不冒当前重跑，ordering/TTL被frame前置失败遮挡的边界保持。已PR836合入并关#826/原832，不改#196历史、不关#11。未实机/部署/发行/WINDOW。

## 已交付候选

| Issue | 限定修复 | 检查结论 | 未验边界 |
|---|---|---|---|
| [#826](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/826) | CoalGuy 0x1D实体迟到缓存漏frame，旧/重复seq覆盖待应用记录；产品只增加4行 | 独立离线6例314检查通过；修前同测试6例4失败；457源完整编译通过；独立源码与原始执行结果核验confirmed | Unity/tk2d真实播放、画面、真实Steam/异地弱网未验；不改变#196历史验收 |

### #826精确候选与执行

基线 `5086228f`。候选文件只有 `src/EtgMultiplayerEnemyChildAnimation.cs`、`tests/EnemyChildAnimationPendingTests.cs`、`tests/test_enemy_child_animation_pending.ps1`。编辑者停止写入后，独立checker检查暂存候选并各执行一次：

```powershell
# P为仓库指定的PowerShell 7绝对路径，C为该候选worktree；超时均120000ms。
& $P -NoProfile -NonInteractive -File "$C\tests\test_enemy_child_animation_pending.ps1" -OutputDirectory "$env:TEMP\etgm-826-candidate-r1"
# B是5086228f的五个产品输入+同一暂存候选的两个测试文件；由编排方准备。
& $P -NoProfile -NonInteractive -File "$B\tests\test_enemy_child_animation_pending.ps1" -OutputDirectory "$env:TEMP\etgm-826-baseline-r1"
& $P -NoProfile -NonInteractive -File "$Main\tools\build_review_candidate.ps1" -SourceDirectory "$C\src" -OutputDirectory "$env:TEMP\etgm-826-build-r1" -CompileTimeoutSeconds 90
```

- 正控：编译/测试/命令exit均0；六例通过，314条断言；4条夹具未赋值警告。
- 修前负控：编译0、测试/命令1；六例四失败、两通过，112条已执行断言。`frame7`实际为0；回绕后迟到记录覆盖由名称差异检出。
- 负控限制：普通ordering例先被frame断言挡住，不能声称旧/重复seq分支各自独立跑红；TTL例失败在帧起点，不能说原TTL错误。
- 完整编译：457源、63资源、18引用，compiler exit0，100条警告、0错误。入口版本 `db5a4879`，产品来源仍为上述候选；该后继仅付款提示等无关改动，编译规则未改。
- 回归编译完整child-animation及wire源；真实Handle→缓存→ApplyPending→Apply调用链；只有Unity/tk2d和无关依赖为桩。独立verifier亲读补丁、源码、测试、退出码及checker原始工具输出。
- [原始离线输出](evidence-weaknet826-20261112/raw.json)、[编译结果](evidence-weaknet826-20261112/build.json)。Start-Transcript未收下native逐例stdout，raw从同一次checker的原始tool_result导出，未重跑补造。

## 其他范围与当前交付

#848原PR855经PR861已合关，110Check与限定核保；Add3-before-repair另#860 0/3(+0)：原939d8b96实际三kind诊断48/3 FAILED，旧默认110/0；本次从5faf68a1正常融合原PR891，tests-only当前actual交错48/3FAILED/default110/0，已PR894合入main/关原891，产品未修、8600/3和父9仍open；复合unverifiable、自动补偿/完整几何/原生缺证保，见[诊断](weaknet-goop-interleaved-diagnostic-20261113.md)。#849已PR864合关。#851原PR866 1/3 PARTIAL：normal单拒恢复正22/0、原22/10/full458，reset/独立full旧缺证保，多拒绝跨旧升级accept不保证静默。#852原PR869 2/3 PARTIAL：拒绝后Abandon旧assembly、claim保到新Begin，正38/0、原38/7/full458，wholefloorreset未验。本次761a777b组合full460/0diag100warn、tail22/0、install38/0与分立限定核完，851第三据新证据补至2/3(+1)，8522/3(+0)，两第二仍缺wholefloorreset。仅fixture发送闭包维护，原负控不重跑；同cut旧signature可使单拒次tick升级，仅范围更正未新增产品修复。两票已PR873合关功能/原866/869，均PARTIAL2/3、实机未验，父9不关。两模型重复streams/旧Wire DLL已退役，原文与实际输入按各轮清理台账保；#853/#860未修。

- #828已PR839合入关闭：Legacy按逐消息Delivery四模式发送，probe旧NoNagle保；实际Steam/Nagle/HOL未验，见[专题](weaknet-legacy-delivery-20261112.md)。
- #829已PR842合入关闭：非legacy源钟门不拒负drift迟到包；非模型只是已验场景，model-eligible/负向源钟跳变未验，见[专题](weaknet-shot-delay-20261112.md)。
- #830已PR844合入关闭：meta同claim复发保留的当前terminal，须仍pending且恢复包到达；不保证无请求旁观端恢复，见[专题](weaknet-meta-removal-20261112.md)。
- #837已PR846合入关闭：稳定镜像重发、已有自槽漂移强补发与暂拒状态保留；初始丢上行且host缺自槽仍未修，不改变主机奖励规则，见[专题](weaknet-stats-convergence-20261112.md)。
- #849已通过PR864合入关闭：稳定玩家mesh经原预算250ms due刷新，当前完整编译/六例0失败与限定独立核验完成，原负8失败未重跑。signature长稳是条件源码输入，具名原生枪未验；预算/End/TTL保留。见[专题](weaknet-beam-lease-20261112.md)。
- #857：当前组合`24196a6f`非编辑完整460源/0diag100warnings、Boss compile/run0、validation742/trace120/总4521Check无失败；限定源码/单侧适配和当前数值原文分别独立核完，outer/Git/清理保执行者来源，已PR870合关本票/原862、3/3(+0)。原CS2021/修前指定首FAIL保，不冒具名Boss/实机，见[专题](weaknet-boss-assembly-20261112.md)。
- #858：同当前组合pose/旧literal四compile/run0、185功能Check+1IL断言总186零失败，ownIL writer/quantise GetBytes0/directArrays0、literal49 PASS后OK。限定源码/单侧适配及当前数值原文核完、outer/Git/清理保执行者来源，已PR870合关本票/原863、3/3(+0)，原负控未重跑；不报shippingIL/GC-FPS收益，见[专题](weaknet-hover-allocation-20261112.md)。
- #859：当前`d77b32cd`融合PR870，非编辑full460/0diag100warnings、暂拒四case26Check/0及来源26/0各一次；源码/适配与当前原文已分立限定核完，Git/清理保执行者来源，已PR871合关功能/原865、3/3(+0)。原CS1061/negative保，不冒真实Wwise/Steam，见[专题](weaknet-kick-audio-backpressure-20261112.md)。
- #868已PR876合入关闭，PARTIAL2/3(+0)。原PR872修前charge迟滞耦合已修；当前融合`856b3290`完整460源/0错误/100warnings、primary12/charge1/weapon104、haspos49/room290、Monotonic14828+28全0失败，分立限定核验完成。第二wholeSession/shot/damage及原生VFX仍缺证，原失败保留；见[专题](weaknet-primary-playout-20261112.md)。
- #874 Alive误清后续未确认伤害事务：基线814cd537隔离最小修复，最终局部正30/0、实际Git原版18已执行checks/3失败；旧Terminal49/0、Major137/0与完整460源编译通过，产品/旧夹具/原始输出分别限定核验。原编译失败、legacy-r2 outer1及未执行wrapper/原生/SDK边界保留，当前已融合PR878主线，full461/local30/Major137/Terminal49各0，原文分立限定核完、已PR879合关功能/原877，3/3(+0)仅离线/实机未验；见[环境专题](weaknet-environment-alive-20261113.md)。
- #875乱序环境事务：原0cda694b候选使用独立64窗口最大age账本，Common/Curse/S1不改；原新回归91/0（含旧Alive30）、实际Git原版70/3/run1，clock模型修正后执行完成，原CLR异常/诊断失败保。原full461、Major137/Terminal49/Alive30/Common74/Curse75局部通过；产品/新raw/旧回归限定独立核完成，最终输入关联保main来源。原四轴旧CLR最终Fireplace134/Kickable146/Torch87/Water109各compile/run0，原编译/测试FAIL保；原文限定核完成，完整退休/旧提取缺证保。正式PR882已经PR888整合关闭，现从accepted131a6a58（PR885/881已合关、wire255/compat266/0.266.0）正常merge原fe567879并局部融合摘要；本候选21项冻结11入口已实际完成：full464/100warnings/0diagnostics、乱序91/0vs旧70/3、完整环境回归及badge42/5/266均各outer0；应用后7f2c429f的full/badge另各0。产品/适配静态子声明、两轮原文限定独立核完；完整适配/import/Session仍unverifiable，Git匹配仅main来源，保PARTIAL1/3（本轮+0），已PR888合关功能875/原882，见[环境乱序](weaknet-environment-ordering-20261113.md)；#853另票不混改，其它旧RAW未闭合输入仍不报告成确认缺陷。
- #853原PR883停写351aa2c6，保祖先向accepted816e6c4d整合；产品仅Begin max→prefix，最新Goop/环境875/S4/S5、wire255/compat266/0.266.0不改，当前已PR889合入main并关功能853/原883，1/3（本轮+0）。原0cfc4810/full461及普通live/固定cut/安装/尾补正负控和限定核仅历史证据；旧S3current/原baseline均67/2FAIL、手工highercut红/合法前提unverifiable、完整补偿/import/Session缺证保。当前full/ordinary实际子检查通过、首控制器路径误判原FAILED保，单badge另过，新评估集合不冒重跑；原负控基线不冒当前组合修前；见[Goop接纳](weaknet-goop-baseline-admission-20261113.md)。
- #751当前组合`7842772e`正常保原PR753祖先，锁归还+普通HarmonyX `__runOriginal`拒绝衔接；actual r1入口18/6FAILED保，r2当前18/0、实际历史6db9同fixture18/6指定负控、claim101/0、full464/63/18/0diag100warn及badge42/5/266；应用后full/badge另0、产品/tests/tools对受检W9e0a80fc空diff仅main来源。源/原文限定核确认第2原离线条款，3/3（本轮+1），未实机，已PR893合入main3837882d并关功能751/原753；旧skip解释退役、direct旧local/SHA入口BLOCKED/NOTRUN及旧compileFAIL不洗。见[金币](coin-pickup-review-20261111.md)。
- #884援军四集合复用：原PR886停写28805514向accepted939d8b96正常merge，当前已PR890合入main2290e8bd并关功能884/原886，PARTIAL1/3（本轮+0）。产品仅四temporary list/hashset改readonly实例集合并按原路径Clear，空通知/频率/序列/相位/音频/headers及独立snapshot/payload不改，保Goop853/环境875/S4/S5/魔眼wire255compat266。原actual3628局部compile/run0、wholewire294/newdriver累计206、original3628准确MISSING_REUSE负控和full464/0错误/100warnings仅历史证据；[旧result](evidence-weaknet884-20261113/result.json)不改写、不冒当前组合通过。第二第三、oldwire全文独立覆盖/全部input绑定缺证仍未勾；#513原7/9/C4C8及GC/FPS/弱网收益实机未验保，见[专题](weaknet-reinforcement-reuse-20261113.md)。

- #887可选存心：从accepted `1f46c2fd` 正常融合正式PR895 `aac7ecf5`（原base2290），保#486死亡统计及全部已接受内容。single18/原slot+txn回复、四槽水位和单项ACK保原产品，full20原回退/wire255保，兼容267/0.267.0未部署；既有8项事务环不扩改。当前进度：已勾 1/3（本轮 +0），仅原第二局部条款；首无条件sameTxn不重复存取为refuted，第三独立绑定unverifiable，均不补勾。旧2290局部74/0、actualGit2290 70/7、full464/0diag100warn仅历史，原result原样保，不冒本次执行；旧local outer1/resultBLOCKED及Secure System元数据缺失、两generated输入/EXE保，不绕拒绝、不搬移或重跑旧检查。当前组合8f7870e8已main非编辑者实际两轮full464/63/18/0diag100warn和badge42/0+wiring5/267各过，src/tests/tools与受检候选4ae846a5空diff只main来源；源码及暂存/应用后原文分立限定核完，已PR900合main08252357并关887/原895，正文state回读。局部两源/fixture/runner与正式head逐名相同，仅有限复用原历史行为、不重跑；旧BLOCKED不改。原条件源码/适配/raw限定核及早先0源码unverifiable保，native/Session/Steam未验，未用WINDOW；见[存心](weaknet-heart-transactions-20261113.md)。
- #892灯光：当前从accepted `85b885c7`（#887/PR900及cleanup）正常融合正式PR896 `1fabe7e0`（原sourcef71f4496/base2290e8bd），仅owner周期复用current/applied，saved独立、先比旧applied检测外部写再覆盖，Forget/Clear释放三引用；lease/object/player/terminal/suppression/nativeowner/Wireclone/hostcadence保，保HeartStorage、#486及全部主线wire255/compat267/0.267.0。当前五入口实际full464/0diag100warn、Visual原32后980、actualGit85修前原32后MISSING_REUSE/run42、Wire92/Integration15、badge42/5/267均过；应用后76a58ffa full/badge另过，src/tests/tools对受检f4b80de6空diff只main来源，源码及原文有限分核完，已PR901合mainb8e6e8ad并关892/原896、正文state回读。原2290累计980（含原32）、old32后MISSING_REUSE/run42、Wire92/Integration15/full464仅历史，不冒本次重跑，原result不改。PARTIAL2/3（本轮+0），第三完整独立绑定缺证、原hashwrapper/mutation NOTRUN及terminal长期两数组命题refuted保留，GC/FPS/实机未验，不替#77镜头验收；见[灯光](weaknet-lighting-reuse-20261113.md)。

#841已PR850合入关闭，限定游标单调/匀速反例，完整后置冻结partial保；#840已PR854合入关闭，限定当前无槽合法Assign接续旧waiter，非终生首次、Reject再Assign未验。两项均当前编译/相关回归与分立限定核完，未实机，详情见各专题。未交付项仍需最小修复/执行/独立核；连接origin等未核范围不当确认缺陷。

## 当前音频子范围

#898/PR902 本轮仅在隔离W向latest accepted `6306b1b8829bf08b99474140c3aee0df9b90c266` 正常no-commit/no-ff融合原head `0ea8e8fa9d6611355713e73f014ae6293bbf09f6`（base1f46c2fd），保#494/903、#486/897、#887/900、#892/901和全部main，wire255/compat267/0.267.0不改；当前进度：已勾 3/3（本轮 +1），只补原第三限定核验条款；独立逐句核确认不含全量binding过门，原2/3加严判断保为历史，完整binding/归档/清理独立核仍缺证。当前6306组合已main非编辑实际新current403/0、actualGit6306negative403/4恰四target（其余399据summary），full464/63/18/0diag100warn和badge42/0+wiring5/0.267.0过；源/raw分立有限核完，normalmerge候选ec16800a保原祖先，src/tests/tools对受检3133b477空diff只main来源，应用后full/badge另过且原文字段独立限定核完；已PR904合main887e1435并关898/原902、正文state回读。当前生成副本清理行27固定集合缺native-compile.log预检BLOCKED、无删除、不扩集合重试，旧拒清范围不动。

原base1f46历史候选：host Site6仅Event播lower/stop，一行消费修复，End前置及wire不改。原r2真实capture/移动/入箱current403/0，actualGit1f46旧403/4恰四target误播断言、其它399 PASS/full464编译0，产品/夹具/原文限定核验仅历史，不冒本轮current执行；原result原样保。r1 current/original403/8前置FAILED、cold wholeSession unverifiable、四TEMP拒清cleanup BLOCKED保，r2已清仅旧记录，本轮不碰旧输出、不扩白名单。#899满窗RelayEnd当前独立整合见下；recovery identity/音频Switch/NPC残片条件RAW未封口，宝箱永久Recovering RAW已被正常Vitals收敛分支反驳，不新增产品修改。无Unity/Wwise/听感/真实Steam/GC-FPS/部署/发行，未用WINDOW。见[位置误播](weaknet-audio-position-20261113.md)。完整审查仍未完成。

## 当前音频终点子范围

#899/原PR905从clean accepted `51b009161ed80d813b11dadac46592f01fb23c04` 正常no-commit/no-ff融合原head `ddb0d42e0ca2d2d33904da33afd442e4dd3e0228`（base6306b1b8），保#898/904位置修复、#492/908及全部主线，wire255/compat268/0.268.0不变。产品只原Transport两处：既有tracked/lifecycle保满窗退休End，不增ACK/baseline/guard。Residual保当前#898八例/byte slot/helpers并追加原#899六例；child保现役三个路径参数，只增编译清单两行。当前进度：已勾 3/3（本轮 +0），仅原有限离线；main非编辑新current409/0、actualGit51修前409/3三End标签line221、full465/63/18/0diag100warn、badge42/0+wiring5/268过；产品/fixture主体/raw限定分核完，Destroy恰一次缺证收窄为Stop/Unregister各1、目标已destroyed，不改代码或原判据。受检e9e8e854应用C9868645e，src/tests/tools空diff只main来源；应用后full/badge另通过，原文3Read/3证据限定核完；已PR910合main1dcdd616并关899/原905、正文state回读。

原6306历史current401/0、Git修前401/3恰gun/duck/双租约终点数量断言、398其它PASS及full464编译0、分立限定核验均保，不冒当前组合证据；旧result原样。原四899-r1已退役历史与所有旧拒清保；当前51生成副本/十一源Git输入和已归档重复日志已按新来源退役，未触任何旧拒清。source合法wire边界非native捕获，Wwise为fake；真实Wwise/Steam/听感及完整独立binding未验、夹具初轮unverifiable保。#906首次capture冷初始化/#907另票，不混修；NPC片压力整体仍unverifiable。见[中继终点](weaknet-audio-relay-end-20261113.md)。全项目审查未完成，未用WINDOW。

## 冷捕获当前子范围

#906/原PR907本轮从accepted `eb860a22f8c5d9edb8df4489c6b5251bbc14fc4e` 正常no-commit/no-ff融合原head `db13a5ecfd5df38ba49a89cacbeac0281df24994`（source95640d23/base6943a9be），保#899/910 Transport退休End、#898/904 Playback位置修复、#492/908及全部主线，未触ActiveEffects911，wire255/compat268/0.268.0不变。产品仅原Capture44行；Residual保#899六例与#898八例/helper/slot，追加原13 cold tests，child保当前三个路径参数并追加Cold源两行。当前进度：已勾 3/3（本轮 +0），仅原限定离线。已PR913合main389a29c3并行政关906/原907、正文/state回读，实机未验、不关父。固定Git候选c2d0d6e9后，main实际当前422/0、actualGit eb同fixture422/8精确八first-record/scope-sequence标签，其余414据summary；full465/63/18/0diag100warn、badge42/0+wiring5/268，outer0/0/1/0。整合树快进同commit，应用后full/badge另0/0，未重跑422；产品/夹具/raw分立限定静态核不代执行，见[当前轻证](evidence-audio906-current-20261113/current-r1/execution.md)。

原6943基线/受检95640d23历史：枪原资格通过后、tenure lookup前refresh，typedOrigin传Publish，savedstop先原Current资格、refresh后再Current，失效走原fallback。外层提前refresh设计refuted、初unverifiable/强化听感断言及独立binding缺证保。原416/0，Git6943旧416/8精确八first/scope/savedStop首记录或新sequence目标，408其它全过/full464编译0；不冒当前eb组合结果，原result原样。四原TEMP已清仅原main来源；本轮新正负生成源/EXE/依赖/十一Git源及字面归档后的重复日志已按新来源退役，现场清理非独立核，不碰旧拒清；真实Harmony/Wwise/听感/Steam/wholeSession/native未验，不增第三binding门、不做部署。#899已PR910合关，仅保原限定验收，不混修。见[冷捕获](weaknet-audio-cold-capture-20261113.md)。全项目审查未完成，未用WINDOW。

## 当前主动道具慢重试子范围

[#911](weaknet-active-slow-retry-20261113.md)源码候选f9daa231/base1dcdd616，保#899/910及全部主线，wire255/compat268不改。pending当前重试间隔默认150ms、预算耗尽切1s、Send沿用；明确主机Deferred恢复150ms，原终态/水位/确认/权限/退款不改。当前进度：已勾 3/3（本轮 +3），仅本票有限离线。main非编辑固定current290/0，actualGit1dc同fixture290/18，只两budget连续slow第2–4间隔的200ms/990ms/1s标签失败；原211及初快/十次Deferred快/终态/失联/角色控制两侧PASS。full465/63/18、compiler0/0diag100warn，outer0/1/0无timeout；产品/新fixture/raw分别限定独立核完，不冒独立checker执行。原negative runner FAILED/cases空照保，原始日志明确290/18，非runner整体PASS；旧submit_profiles哈希入口及mutation未运行，installedchecker冲突BLOCKED保。三path完整diff范围由main审，旧211逐名执行由raw核；全量独立输入绑定/实机/SDK拥塞/GC-FPS收益未验。

本轮四TEMP副本按所有权、路径/reparse、结束进程、消费者和归档依赖核后退役；原拒清/local/正式资源存档不碰，需新检查时重新生成Git输入。另倒序重试RAW的真实443资源及显式Sockets拒收前提已新增静态补证，不并发混修；真实拥塞发生/频率未验，不声称默认Legacy出现WouldBlock。全项目审查未完成，未使用WINDOW。

## #914 主动道具窗内空洞（2026-11-14）

从main `1c294063`继续，产品`c6ff6d48`与测试`aca41b24`正常融合为受检`1d350d44`；[PR971](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/971)已合main5c01cb87并关#914。主机highest改64位真退休窗口，已有答案优先；执行入口与普通终态拒绝标位，Deferred不标，重绑/reset清两表。客户端即时发送、#911慢重试、权限/冷却/ACK不改，原914本身不改wire255/compat281。只覆盖age0..63空洞，原预检仍可能拒绝，不恢复strike/goop原始相位、不承诺无限弱网。

独立执行固定候选：完整authority328/0，含原290与#911全部79；实际Git旧源同新夹具编译0/运行1、328/15，八指定目标全失败且仅#914新例失败；16变异均编译0/运行1、正常SUMMARY并命中各自目标。完整483源/63PNG/18refs编译0错误103警告，三个runner均exit0、一次执行无重跑。旧C10四Check未删，1→3→2改为1→66→2(age64)、unknown改67，另补近距真实行为；原失败日志不改。三普通空洞均经真实Submit/host/结果/pending链，443字段和传输拒收仍为夹具，不能当资源/SDK或游戏副作用验收。详见[轻量结果](evidence-active914-20261114/result.json)，原始输出在TEMP `etgm-914-check-20261114`。

产品、夹具和原始结果均独立限定confirmed：两侧328个断言同名同序，原290全PASS；16变异逐raw/JSON一致。执行和静态职责分开；103警告仅采用builder统计。随后正常融合已合#969为组合67c5ff94，双方产品路径保持，源码0.282.0/wire255/compat282；独立完整483源/63PNG/18refs编译0错误102警告，未重跑行为套件。当前进度：已勾 3/3（本轮 +3），仅本票离线判据。

runner已清生成程序集与两full候选；旧源导出/zip及重复日志清理被自动审批拒绝，仅报blocked by policy，保留BLOCKED且未绕过。逐项raw/结果/命令保留；含tracked local的工作树整树退役仍受prune旧SHA要求阻断。无实机、部署、发行或WINDOW；原partial/FAIL/BLOCKED保留，父#6不因本修复关闭。

## 实际覆盖

按传输、会话恢复、玩家播放/弹丸/枪、世界事务、敌人/Boss五轴做了首轮只读扫描并深读核心路径。包含UDP/Legacy/Sockets收发与native桥主要收发释放、Session/Identity/Floors/Recovery主链、Playout/SampleHistory/ProjectileMotion、Stats及部分币/拾取/神龛事务、BossChildren与若干专用分片链。本轮同伴/orbital限定16调用/4源读完本轴State/Ends、周期定义、视觉1.6秒/身份15秒及当前Wire/World局部入口，没有成熟RAW；Envelope完整出口、SDK、作用域真源与大厅floor0未核，不当整体通过。枪魂只读无成熟RAW，#710两旧归因不足已限定反驳，根因仍未定。

**不是457个产品源文件逐行覆盖**：完整专用Boss/Goop、所有beam/同伴发送、商店/宝箱/环境事务、所有恢复journal与工具仍有未读范围；反编译源码只按行为需要对照。旧关闭/真实失败不因本扫描改写。首轮旧快照97开放Issue/47开放PR和3里程碑保为历史；2026-11-13交付前重新完整分页128条（90功能票/38PR）、3里程碑，不作完成率。相关票已读，#8/#23超长旧工具/卡顿历史仅任务相关段，不称全部历史全文已读。

## 清理与发布边界

#826正负控生成exe/依赖切片已清理；原完整编译scratch和DLL已入口删除。原会话报告已按来源/文件集/owner/reparse/无消费者退役baseline826及合入后的baseline828/829/830/837，记录在其`.claude/weaknet-20261112/cleanup-merged-baselines.json`（826另记）；主控只引用该所有者报告，未亲执行该删除，不把旧副本作活跃输入，未来重验须重新Git生成。原会话另报baseline841五源和baseline840三源按所属来源/实际消费者核后退役（840记录cleanup840.json）；原失败/轻量raw保，不改旧检查。主控不亲执行该删除；未来验证重新生成输入。保当前#473/回退#849与轻量原文/其它活跃候选；后续主控按各轮来源退役849重复streams/旧840 DLL、完成473r2重复logs及currentbadge重复logs/旧848/W-stage DLL。原peer报告baseline848七复制源已退役（cleanup848.json），主控只引用所有者执行，未来重新Git生成。原失败/raw保、真实ParserRoot依赖不删。新473editor W含385trackedlocal，未force移除/绕prune，待受控清理评估，不把它当永久保留理由。主控已按本轮来源/绝对路径/owner/reparse/无消费者退役848重复四stream与旧841 DLL、473r1完成的重复compile/test日志，Git原文和failed子结果保，真实ParserRoot依赖不删。不强删含tracked local的worktree。没有游戏进程、正式部署或发行，未使用WINDOW；未触碰用户WIP、正式插件、游戏资源/存档、local或.codegraph。不统计回收字节。
