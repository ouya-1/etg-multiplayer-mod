# 多人关卡流程复审

2026-11-21，审查起点 `ecca6475`（compat332/wire255）。本轮按普通/隐藏入口、终局生产者、页面交接、恢复与出口分开追踪。原主树的未提交测试和 CodeGraph 配置保持原样，产品在独立工作树修改；游戏父目录及祖先未找到 AGENTS.md，使用 PowerShell 7 禁 profile 和现行仓库规则。CodeGraph 先查调用关系，陈旧位置以当前源码及 `decompiled` 为准，不修改索引。

开场读取39张开放 Issue、0开放 PR、3里程碑；11月22日续核42张开放Issue、PR1362、3里程碑及当前相关票正文/全部评论，列表末页核完。#12评论21条已逐条读完，但分页接口后续页返回重复内容，未把重复当新评论。既有 #1009/#1134/#1270/#1341 的失败与未验项保留。源码审查不是 Unity、Steam、双端或全流程验收；未用 WINDOW，N/T 不适用。

## 已审路线与边界

#1357/#1358已由PR1359合入`355bebe6`，各2/3按源码口径行政关闭，实机项未勾；#1360/#1361限定离线/独核完成，PR1362合入`873a34e5`，各2/3行政关闭、实机未验，compat333拒旧终局语义。鼠锁原报告的全队共享开锁定性经补核撤回为归属/入口衔接疑点，不当通过。

| 范围 | 已追踪的当前链 | 剩余边界 |
|---|---|---|
| 主线/隐藏层 | 普通电梯、Oubliette、Abbey献纹章、鼠表面井与地下咬痕锁、迷宫/拳击/奖励门及双出口、R&G卖货坑与直升机、Bullet Hell抓取 | #1360坑误伤已合；鼠锁普通在线归属矛盾经独核未成立，个人已开锁同层恢复仍缺证。真实主客进入/门/换层时序未验 |
| 模式与附加入层 | Shortcut、BossRush/Super专用flow、故障箱、原型传送、教程、Cryo、Continue、Clone | #1363已确认Rush可正常获得原型449，普通flow后模式不同导致ready卡住，修复在途；网络教程政策、Turbo/Blessed恢复未核完 |
| 真终点 | Ark直接胜利/角色Past/Hell选路；Pilot、Convict、Marine、Guide、Robot、Bullet、Coop；Lich三阶段/双Lich；Paradox接力；BossRush/Super | #1361协调已合，完整演出实机未验。Coop到达两旗已有#699裁定/代码，固定Cultist完成账仍缺合法完成事实映射，不能按到达/冠军/断线无条件授旗 |
| 结算与退出 | Begin/ready/六秒截止/Freeze/补正/ACK/页面归属；原生胜利书/死亡多人页；QuickRestart/返回菜单/团队回厅 | #1357修页面交接；#1358修结果页早拦截及无效模式收费；通用终点时机仍待后续修复 |
| 恢复与全灭 | 大厅恢复选角、同层/跨层journal、主机checkpoint、Clone、枪魂、猪/圣骑士垃圾骑士、接力新局 | 原枪魂0/4、1134的1/3、五FAIL等不改；离线跨接力、中途协程断点、真实四端和正常难度全流程仍未验 |

## #1357：客机权威胜利页交接

确定链：`OpenClientPastVictoryPage` 直接开书，而原版 `AmmonomiconController.OpenAmmonomicon` 在普通书已开/打开中时不进入结果页，也不暂停。Mod却登记原生结果归属，隐藏自绘结算；随后 `ClearPastScene` 归还唯一客机演出锁并恢复旧 `PreventPausing`。若Outcome先到且此前未清普通书/暂停，可漏结果页；若无其它输入锁，开书阶段可恢复移动或被个人菜单抢占。不是声称每次ESC永久覆盖。

修复只在已有客机helper早退之后增加两次已有调用：先 `ClearPastScene()`，再 `GameManager.Instance.PauseRaw(true)`，然后原授权开书。清演出必须在暂停之前，否则旧保存值会覆盖原生禁退；PauseRaw复用当前PersonalBook关普通书和退出个人菜单，不再另造清理/重试/输入锁框架。主机原生终点、死亡多人页、决斗自绘页及消息结构不变。

独立静核已反驳生产顺序保证，确认两行顺序合理。独立执行相邻Outcome36/0、结算296/0、完整549源0错100警告；真实原生开书/暂停/PersonalBook与Harmony交接套件1703/0，覆盖10个普通书阶段及new/pending/finalized、重复/无书边界。真旧源码反例、去清理/去暂停/交换顺序及两项旧书负控均编译0后命中指定业务FAIL；Warp/settled-world/跳过原生开页负控另保。当前仅源码/离线，完整构建不代运行；实机项不执行。

新套件的`ClearPastScene`只模拟归还输入锁/旧禁退值及状态复位，不执行真实视觉/相机清理；表状态是预置，网络收包/Unity画面/ESC移动未执行。无书null由端点注入，不能称原生ForceInstance返回null。源码方法、原生开书/关闭/PauseRaw及Harmony执行与这些替身边界分开记。轻量结果与独立报告在[证据目录](evidence-level-flow-20261121/1357-book-all-r1.json)。

新夹具独核有限接受1703/0与交接设计，无产品阻断；其中“本地Past胜利被prefix拒绝”用例先打开普通书，原生占位早退会遮蔽授权断言，不能由该条单独证明拒绝分支。已有完整Outcome套件独立验证消息/授权范围，新书交接结论不依赖该条。保旧日志，不借改夹具重写历史或扩大为完整授权/实机验收。

## #1358：终局重开与无效收费

原生结果页客机QuickRestart先关书、淡出、隐藏UI，到DelayedQuickRestart才被拒绝；暂停菜单早门不覆盖该同名方法。主机在两处选择保留模式会先扣霸主币，随后协调回厅无参数QuickRestart丢弃options。修复在副作用前分主客，两处菜单协程复用零费用选项，仍保主机普通确认/取消、单机和协调接力；按钮显示真实回厅动作。独立实际程序集目标/产品与夹具静核无阻断；键鼠主机按下态仍短暂原生“快速重开”文案，不是错误收费或晚权限回归。

独立重开209/0，8负控均编译0/业务1，FAIL数依次26/3/1/5/11/9/5/84且命中指定断言；相邻个人菜单636/0、readiness仍UNVERIFIABLE。组合550源0错100警告。费用回调用真实提取原生闭包但账存储是桩；QuickRestart主体、网络、UI/调度/标签初始化及存档均替身，非实机。结果在[证据目录](evidence-level-flow-20261121/1358-restart-r1.json)，原失败保留。

## 待修，不提前建无实现票

- #1360特殊坑已PR1362合入：在Fall缓存目的地过滤前识别本次合法特殊坑，沿原FallDownCR/PitRespawn枚举器作用域免去误分类伤害，仍本层正常回坑并等主机选层。完整原方法/Harmony324/0、9新增具名负控、550源编译及独立实际IL/作用域静核接受；真实游戏Harmony并装缺证。相邻ghost form静态5合同/10负控过，ghost lifecycle仍因已退役RequestNativeGameOver断言失败；pit-camera r1三编译失败保，补两恢复桩声明后r2正控/两负控过。不将静态或桩落点当实机。
- 鼠锁：RESOURCEFUL_RAT/RAT_REWARD不走通用广播；11月22日个人政策窄独核确认主机合法入层后客机按描述符加载，不再过个人锁资格，正常在线链无确证矛盾，撤“必须全队共享”定性，不当产品PASS。个人已付开锁后同层进程重建的结果恢复仍UNVERIFIABLE，待实际资产/必经位置绑定；不能改用KeyBullets付费或擅自授主机资格。
- #1361真终局限定收口、PR1362已合：主机真true/true统一Outcome，客机专用开书准入；Guide/Convict保现有完整原生剧情，Finished/Driver.Completed/原生终点及主机授权都满足才交接。合法胜利final缓存/ACK与展示分开，可兜底UDP丢Outcome，不将phase生命或本地书调用当胜利。旧Outcome36/结算296/原生书1736/用时55、551源编译过；PS单项define展开r1编译失败保，修runner后r2另记。新专项r1漏const编译失败保，修抽取r2为186/0；独核要求的Finish真实失败退休/锁恢复、原Reset→Clear顺序与缓存final清除、真实迟到DeathView Begin/Handle/Tick已补，r3为255/0且增量独核无阻断。原13负控及新增reset-retains-final各编译0/业务1精确具名命中，两个受影响负控另记r2。不代完整对白/上车/credits、NPC恢复/checkpoint/vitals、子协程时机、真实UDP/Steam或Unity画面；S1/S2仅按票面限定源码/离线口径，R1不勾。
- #1363模式交叉候选已PR1364：原型449在Rush可正常获得，Next按原版走普通flow，旧mode0令客机NORMAL、主机保Rush且ready拒绝。byte27扩4/5承载普通loader+原Rush/Super，保模式/cursor与checkpoint原Next/Injected语义、Past/Clone相邻；不改物品抽签/原版跳法、不仅放宽ready。compat334/wire255。原版五个GameManager方法投影及实际DoEffect IL限定检查、codec/恢复外层/loader/ready/Past/Clone共300/0，29具名整行业务负控各编译0/业务1；fixture独核接受真实源码链接，最终产品独核无确证阻断，完整551源0错100警告、准入30/0及协议9项过。原生生成/Harmony/恢复内部装备统计/layout/真实网络均桩或缺证，旧hash checker未执行、历史失败保；四输出目录清理完成、最小日志/result保，full仅留result。教程custom门政策另核，不私自永久禁止代路线支持。

PR1364已合入`d1b724c0`，#1363按源码口径2/3行政关闭、实机未验。主树安全快进保他人差异，本地与origin/main一致；正式271/Release330不变。本阶段结束后继续退役结算绘制与教程入口，五张功能子票合入不代表整体Goal完成。

#1365/PR1366只移除DrawTeamSettlement后的return至方法尾192行不可达旧表格；最终独核接受单hunk及现役头像/style前置副作用、团队页/原生详情/共享renderer/数据排序保留，未删helper或改协议334。551源编译0错101警告，结算296/0与终局255/0限定源绑定相邻回归过，不将死段行数当功能验收；旧style runner仍含取消的hash/manifest，本票未执行或绕过，独核仅确认其前置抽取输入未变。无实机/像素验收或性能增益结论。

#1367/PR1368只删已无调用的旧结算键盘入口、测宽helper/字段、滚动与布局字段/reset和无消费者next-frame helper，保tab/sort/slot数据模型、原native death-summary与团队/portrait/style前置及DropInfo共用图标链；3个fixture仅删未用scroll桩，Scenario保个人明细数据断言。候选9051468d、5文件44删2增；产品/测试独核接受，551源完整编译0错99警告，结算纠错296/0、终局255/0源绑定相邻回归过。旧style哈希runner不执行；不作GUI/像素验收。
- 路线文档故障箱推进、鼠上游入口、拳击钥匙类型、揭土数值、迷宫失败时刻五处误述已按源码纠正随PR1359合入；不是新玩法验收。

11月22日教程/Coop政策补核：客机未开局独进教程仍被本地敌人隔离且无主机教程世界/死亡生产；共享教程若原生ReturnToFoyer，则旧Mod run未沿该返回退休，两条源码根因不当实机失败。私有/团队教程入口政策仍未定，不能私自封门/踢人/全局放行AI。Coop到达两旗沿#699全队共享既有实现；固定Cultist完成账原writer被抑制但#554仍NO_FAITHFUL_MINIMAL_HOOK_FOUND，正常最后场/断线/双KO事实不能混授；原失败与缺证保。正常离房已有席位清理/决斗裁定，未证单端离场必崩。

教程一次产品决策待用户：个人原生教程意味着实际进门主动离会（客机退席、房主解散，不自动重连）；团队教程意味着全员真实集合提交tt_tutorial、保连接并协调原生结束回厅。既有显式离会代码不等于已授权教程自动退会；团队Begin/ready可复用但须接目的地/首层/回厅，不能单人进门冒全队同意。普通实现细节自行决定，不新增授旗/角色资格或全局AI例外；两种政策未替用户选。

## 清理与交付

本轮1357/1358执行目录只保轻量result/log，生成源、EXE/DLL经自有入口或执行者核依赖/重解析点后清理；未触碰正式插件、游戏资源、存档配置、`.codegraph` 或历史BLOCKED。活跃工作树及其历史tracked local输入保持，不绕现役local清理入口。PR1359已合入，两票正文/短评按2/3行政关闭并保原失败/缺证；原主树安全快进后他人未提交仍在，本地HEAD与origin/main一致。未部署/发行，不将审查矩阵或闭票数量作为目标完成率。

11月22日compat333准入30/0、协议同步9项过；551源/63资源/18引用编译0错100警告。opcode默认parser缺失r1 INFRA保，显式支持parser的r2静态exit0，219值可达、93策略差异及1未分类照实保，不当真实投递通过。兼容/协议/opcode/full输出清理完成、full仅留result；终局四个已审目录定点清理在启动前被拒，仍留生成源/EXE/复制DLL及轻量日志，记BLOCKED、不绕过。执行者无活跃job，未动正式安装或旧local阻断。

#1370/PR1371（候选`76125755`）：前厅Rush/Super首碰仍由共享准备拦截；`StartSession`仅在多人、冻结选择确为Rush/Super且主机时补设原模式并调用`DelayedLoadBossrushFloor(0.5f)`，普通前门/普通捷径/单人/客户端保留原路径，避免第二次碰撞依赖。完整551源0诊断99警告，foyer399/0（两模式各一载、普通0载）及BossRush floor300/0；rush-start/rush-mode/rush-ordinary/client/timer负控均编译0业务1具名。S1仅按源码/离线勾1/3；S2独立审查尚未执行、R1未实机，Unity协程/支付集合/首层到达/连续层/同层重连缺证。未部署发行、未用WINDOW。
