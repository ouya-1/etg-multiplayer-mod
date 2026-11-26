# #458 Adrenaline：A，实际产品候选

原审计基线 `5c6e46be`、协议151只作为历史输入保留。refs #458；关联 #8/#14/#7，依赖 #457；[PR462](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/462)原文档交付不算产品实现，真实Adrenaline产品/线格式/测试及公共接线已经实现。本轮从 `24061f82` 正常合入父#457真实受击/快照候选 `90b59396`，保共享钟，候选协议174、插件0.174.0、0xE2，避开其他开放候选172及父173。PR保持open/unmerged，不推main、不实机、部署或发行。

## 当前280组合（2026-11-14）

从接受mainb801cc46正常融合原PR462，当前ED避现Marine/Ghost；原gain/cap、共享钟及尝试事件规则不变。独立核发现连接Peer没有角色pose，合法客端翻滚错查房被拒；ef79c3d4最小改查remotePlayers[assignedSlot]，计数仍按连接originBinding。真实新替身94/0；同替身仅编原95产品12/1正常FAIL，后续82未跑，旧92/0错误模型不改写。源码/原文限定独核完成，证据[修补](evidence-final280-20261114/adrenaline-r2.md)。当前2/3（本轮+0），组合已由原PR707合mainb6b1e24c并行政关票，源码合入实机未验，不补原验收、正式271不动，未WINDOW。

## 2026-11-27：#1882 修复现行夹具编译

`7e1488b1` 的默认入口提取真实 `ReleasePeerOrigin` 时，夹具 `Peer` 缺三个 `bool`（`hasClover`、`hasChestFriendship`、`hasBankBag`）和一个 `uint cloverSequence`。父版实跑报四个 CS1061，EXE 未启动，行为检查 0 项。仅在替身补同名同型字段，未改产品、原断言或清理脚本。独立核对了实际源码差异。

修后同一入口编译成功，桌面 CLR 94 项通过、0 失败，EXE 退出 0；包括释放旧连接保房倍率，以及同句柄/换句柄重连首次翻滚不重计。**两次外层脚本均退出 1**：TEMP 所有者不匹配，清理 BLOCKED。父版 `etgm-adrenaline-offline-f10368d4d6f84005aad3563788726b99` 和候选 `etgm-adrenaline-offline-b3a515fcb9cc41008c97c38f86a398f9` 均保留，不重试删除。本轮没有实机、真实传输、WINDOW 或生产源码变更；#458 原 2/3 不变。

## 1. 原版行为

[wiki实际索引](https://r.jina.ai/https://enterthegungeon.wiki.gg/wiki/Challenge_Mode?action=raw)写普通每次翻滚+2.5%、最大150%，Boss+1%、最大130%。[官方raw](https://enterthegungeon.wiki.gg/wiki/Challenge_Mode?action=raw)直连403。`decompiled/DodgeRollGameSpeedChallengeModifier.cs:5`、`:10` 保默认gain/cap；`:18`订AllPlayers.OnPreDodgeRoll，`:24`每次clear/register自身GO，`:38`注销/清源。原生事件在`decompiled/PlayerController.cs:7046`，早于`:7050`静止拒滚：**保尝试事件，不改成成功起滚，不从动画猜次数**。

## 2. 单人假设

AllPlayers包括所有真实参与者；Primary房类型可代表每次翻滚；一组modifier源代表唯一战斗房。引擎最终写全局Time.timeScale，不存在每个人或每个房自己的世界钟。

## 3. 多人破坏点

远端Ghost剥掉PlayerController（`src/EtgMultiplayerMod.cs:5370`），主机本地订阅收不到其原生事件。各端独立Register会导致命中、冷却和世界推进分叉。跨房用Primary判Boss会错gain/cap；TickSend姿态（`:6993`）没有真实OnPreDodgeRoll事件。

## 4. 候选（3项）

- A：主机按挑战房合格参与者的原生尝试事件累计、共享最终世界钟；需要房实例事件/倍率/结束状态及协议。
- B：改成触发者个人枪/移动加成；省世界干扰，但重做原钟、数值效果与手感，不选。
- D：多人禁用并提示；实现小但删内容，不作默认。

## 5. 推荐A与组合规则

同房合格参与者尝试事件贡献该房source；其他房不贡献该source，但同受最终全局钟。普通每次+0.025、单源≤1.5；Boss+0.01、单源≤1.3。不同活跃挑战房source保原相乘；`decompiled/BraveTime.cs:83`合成后`:95`挑战模式最终Clamp≤1.5，非挑战≤1。**两Boss房可以合成1.5，不是全局1.3，更非无限加速**。

钟状态层级写定为**仅Adrenaline的未Clamp房源乘积**，不发送含手表/Boss等其他源的最终Time.timeScale。主机按房保存原累计因子，合成一个Adrenaline权威输出；主客各以一个专属镜像source通过现有SetTimeScaleMultiplier替值，由各自原BraveTime栈同其他来源相乘并最终Clamp。客机不订roll后自行裁决/Register，只应用这个主机值；它是权威镜像，不是第二个随机/时间裁决源。主机不同时把每房因子再Register到栈，避免自我重复；客机也不把最终钟再次乘入/直接覆盖Time.timeScale。

某房组结束只从主机合成中移去该房因子，重发乘积；全部Adrenaline结束才清专属镜像source。其他活跃房因子、手表、Boss镜头和揭示manager源保持，不ClearAll。两房普通源的乘积可在最终Clamp前超过1.5，**不能提前把Adrenaline乘积夹到1.5**，否则与其他慢镜相乘会改原公式。原生同源Register相乘，更新只用Set。此层级已接公共路由，但未经真实双端运行，不声称已上线。

## 6. 实际结构与主接线

`AdrenalineRoomFor`扫描每房 `Manager.ActiveChallenges` 的真实Dodge modifier，按该房普通/Boss类别读取原prefab参数。host的每帧Tick初始化所有房，包括远端独占、没有跑原Start的房；不依赖本端加入。原Start/OnDestroy订阅仍由 #457 固定Subscriber对象且同步退启，#458只prefix原 `OnDodgeRoll`：网络正文改累计尝试事件，离线照旧。OnDestroy内原Clear调用替为网络不执行、离线原Clear；不另挂第二个翻滚订阅、不从姿态猜事件。

个人退场的同步OnDestroy**不等于房组结束**。它只注销本端事件，房内远端继续打时必须保住共享累计；host Tick以 `challengeRoomGroups`、Generation及ActiveChallenges成员变化撤房因子，全部结束输出零房快照。这个区别已经产品源测试覆盖。ClearNetworkAdrenaline只清自己的mirror和计数；不会操作其他倍率source。

已完成公共接线：

- 安装一次 `InstallNetworkAdrenalineHooks(harmony)`。
- 每frame在 `TickNetworkChallengeRooms(dt)`之后调用 `TickNetworkAdrenaline(dt)`；`ClearNetworkChallengeRooms()`入口先清本模块，覆盖session/楼层及根manager结束。
- `IsCompletePacket`的0xE2分支调用 `AdrenalineWire.Valid(data, ProtocolRevision)`，只在此做外部wire校验；handler用Read读取已验证对象，不重复Valid。
- 0xE2注册为Floor/world消息。客机既有host来源路由调用 `HandleAdrenalinePacket(packet)`；主机既有PeerHandle认证、recovery/readiness通过后调用 `HandleClientAdrenalinePacket(packet, source)`。该handler直接使用已认证 `peers[source]`，再在事件边界核当前ResolveRemoteRoom、活group/generation及Dodge归属，不另造身份。
- ProtocolRevision当前为174。0xE2布局不变，承载累计尝试与host完整聚合快照；累计尝试每0.35s重发，host变化即时下发并每0.35s重播完整结果。使用Event/可靠投递，不给多房累计上行做opcode级单样本合并。

0xE2固定20字节：0–3沿Magic，4消息号，5发送slot（上行1–3、下行0），6种类（0尝试、1快照），7协议。尝试8–11 roomKey、12–15 generation、16–19累计attempt ordinal；快照8–11 host sequence、12–15活Adrenaline房数、16–19未Clamp乘积。roomKey=0合法；零房快照倍率=1，负责清source。主机以已认证Peer的现役 `originBinding` 而非payload slot或裸传输句柄分记水位；丢中间包由下一累计恢复，重复/乱序不重复加。#120的Boss局部Rage仍归 #332，不改旧条款。

独立审查的同进程重连疑点已复现为实际缺陷：新句柄会把旧累计再加一次。只在现役身份边界修正：接受新binding触发的 `RotateLocalIncarnation` 清本端尝试；`ReleasePeerOrigin` 清旧binding水位但保房倍率。没有新增epoch、身份合同或轮询防护。

## 7. 静态判据与实际结果

运行 `tests/test_adrenaline_offline.ps1`，编译两个完整产品源，并提取真实RotateLocalIncarnation/ReleasePeerOrigin；使用实际0Harmony.dll在fake引擎安装执行prefix/OnDestroy transpiler，不复制产品数学。原版PC、modifier、BraveTime、房和transport是fixture：不是原Unity事件、实际接包或引擎副作用验证。最终92检查/0失败、exit0；新重连用例修前92检查4失败，保留红例结论。最终TEMP为 `etgm-adrenaline-offline-240175149b3a479dbab8687fe11e4a32`，结束按绝对路径、祖先/所有权和已终止消费者核验后自清，结果记录在本专题及终端输出；未重试历史拒绝。

已覆盖普通/Boss原gain/cap、自定义prefab值、同房累计去重/丢中间包、连接binding独立序列、错房/代次、远端独占房无Start初始化、个人退场保因子、原事件注销、换代撤源、延后旧Destroy、未Clamp乘积叠慢源、客机仅上报/镜像、零房终止及session清理。另有同句柄/换句柄重连实际identity边界红绿。

身份边界修订和#457依赖同步后已先PlanOnly、再PR417私有全编译：397源、0错误/73警告，结果 `%TEMP%/etgm458-review-final-build-550b60261f3940aa85b44a0aa4e7a90a/result.json`。独立静态复核三处originBinding/本端轮换/旧源释放改动通过；不借fixture编译代整插件编译。

本轮父依赖更新后重新执行：

- 当前父合入 `90b59396` 后候选 `4f2ea138`：实际 `test_adrenaline_offline.ps1` 仍92检查/0失败、exit0，独占TEMP `etgm-adrenaline-offline-6469bbef2d294fc78f825e6aaed0eea3` 已由runner自清。版本角标42项＋5接线检查通过，0.174.0与174一致，结果 `etgm458-p174-version-18767f3257604c6bafa90b34dceb95da/result.json`，副本/EXE自清，不是像素验收。
- 唯一PR417入口先PlanOnly后协议174完整405源/63PNG/18引用编译，0错误/74警告、exit0，无RetainCandidate，scratch/DLL自清。结果 `%TEMP%/etgm458-p174-plan-8b6004a06f8346a485aa74e9a12aa3d1/result.json` 与 `%TEMP%/etgm458-p174-build-f27e5919ff234810ac49b2bf571609e4/result.json`。只使用该合法新结果，不跑本树旧同名工具。
- 本轮仅短状态和两版本常量发生merge冲突，正常解决后保Adrenaline两产品文件和Identity原接线；独立静审实际核安装/tick/0xE2上下行/shape/Policy及clear均保留，父FF完整源无丢失。父本轮115项真实源fake和17项快照、实际资产范围与原normal-death只按父专题声明，不当本钟新验收。下面171结果是上轮实际记录，不代174。

- `tests/test_adrenaline_offline.ps1`：真实产品源/identity提取与真实Harmony fake引擎92检查、0失败、exit0。输出`%TEMP%/etgm-adrenaline-offline-240b5819519f41adb9d22f949cf54902`已由runner核路径/所有权/消费者后自清，不重启旧测试。
- PR417纯TEMP入口先PlanOnly、再协议171完整编译：405源/63PNG/18引用、0错误/74警告、exit0。`%TEMP%/etgm458-p171-plan-568e35e8bd9a4fe1a355b07eedc636a3/result.json`及`%TEMP%/etgm458-p171-build-aa7c6018bf6f4fd1b412aaa89a24625d/result.json`；scratch/DLL自清，无RetainCandidate。
- 六处正常merge冲突保两侧安装/tick/上下行/单次shape/清理，Identity两处原恢复修正保留。父候选实际新增动态Flame/Curse/Web/前三层锤、真实Circle出生/链/tell、基础PVP/穿透/Blank及DemonWall静默收尾，详见父专题；这些不是本票新增验收项。
- 独立只读审查确认冲突合并没有丢两侧接线：Adrenaline/Placeables/Forge/Circle位于房tick，FF仍在PlayerShots推进；E1/E2/E3/E4/锤shape与World/Policy均保留，Identity旋转/Release与合并前语义一致。只认静态接线资格，不当原生通过。

## 8. 待实机与进度

四人同房交替/同帧尝试翻滚、普通/Boss累计；两房source组合与最终Clamp；房组终止/断线/换层无残留；叠手表/Boss慢镜不清其他源。命中/冷却/发收顺序/超时门限验证只限本加速机制影响，不扩整套网络终验；时间敏感项严格时序，不窗口替代。未用WINDOW。

- [x] C1 真实OnPreDodgeRoll事件按原语义到主机、关联本房/参与者，编译通过。
- [x] C2 主机钟保原gain/cap/最终Clamp，房组启动/终止/恢复完整。
- [ ] C3 四人同房/两房原生累计、生命周期与命中/冷却/超时验证。

当前进度：已勾 2/3（本轮 +0）。C1/C2原验收保留，本轮只是父候选集成与174回归，不重新累计旧勾；C3未运行。#457已补本轮具名PVP受击链，C2实际snapshot/迟到/NPC静态＋fake证据收口1/3；C1原生启动/终止、精确几何及C3仍未验，不把父源码和离线数字称为26类原生全量验收。

旧文档轮的TEMP策略拒绝与local旧SHA门仍保留其历史结论，本轮没有恢复旧清理、没有删树。本次专属离线生成物已按本轮独占路径清理，仅留源码、测试和本专题摘要。未用WINDOW。

统一收尾补记：本票Adrenaline runner与私有构建已自清；其他五票指定CLR/生成源码副本在路径、重解析点、所有者及无活跃消费者核验后，删除命令被策略在CreateProcess前拒绝，未删、不重试。交付请求目录保作回读与待续父票输入；父票两处Boss夹具旧拒绝/local同样不绕过，不改变本票2/3与C3未验结论。

本轮执行偏差：借用此树的FF工作者误用本树旧构建入口，生成`local/issue4-20261105-212414544-02ccb2ba/result.json`。已停止并核仅私有编译、临时DLL已删、无共享build/插件/存档配置写入记录；该旧398源结果不计验收，报告不入Git、不绕local prune。实际FF源码和测试已迁入父#457，本树通过正常merge取得，不残留借用差异。正式本轮编译只采用上述PR417纯TEMP171结果。

本轮最终API payload `%TEMP%/etgm-457-delivery-20261105-7d093416`已完成Issue/PR回读；核路径/无重解析/所有者/无消费者后，一次删除请求在CreateProcess前被拒，未删、不重试。父候选与本票结果保留服务端和轻量专题，清理受阻不改本票2/3（+0）。

当前174交付回读后，本轮7份非秘密API请求payload及独占目录已核TEMP绝对路径、祖先无重解析、当前owner及无消费者后删除成功；新Adrenaline/角标/PR417生成物此前自清。以上旧拒绝目录未动，两原PR仍open/unmerged、topic/PR head一致，不因清理增加验收项。
