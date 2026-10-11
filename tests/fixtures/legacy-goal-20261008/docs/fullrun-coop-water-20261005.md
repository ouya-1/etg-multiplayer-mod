# 普通FullRun协作与固定水桶测试

> 当前任务入口为[GOAL.md](../GOAL.md)第1.0节。本文按时间追加证据；旧段落的“当前／下一轮”仅对应当时。最新补记为文末“第三十五轮结果与可达站位候选”，候选尚未冻结实机。

## 范围

2026-10-05用户新增四项协作场景以及电梯附近水桶、火堆夹具。
全部接入既有`tests/run_real_play_probe.ps1`，没有另建实机运行器。
普通FullRun仍为主验收入口，Boss Rush只用于首领视觉同步。
最初批次只改测试和报告；后续实际反例促成救援HUD、原生死亡奖励、
生命心跳、救援输入、目标保留与台座布局修正，详见各轮记录。
不以直接提交倒地／复活、强制清房或关闭伤害代替原生流程。

- `LOG1005-06`：实际`tt5`首领战主机、客机各自然倒地一次，另一人持续原生交互救援；获救者恢复控制并命中仍存活的首领。
- `LOG1005-07`：`tt_castle`主机倒地，客机完成首领战、原生清场后救援。
- `LOG1005-08`：`tt_mines`客机倒地，主机清场后救援。
- `LOG1005-09`：一层双方各共享一个自然台座奖励，由对方原生领取；验证唯一库存收据、发送者库存不变及双端展示退役。
- `LOG1005-10`：可选`-WaterFixture`在一层到达电梯附近放置原生水桶与两处油迹火堆，主机踢桶，双端观察。未触水火堆必须继续燃烧，目标位置必须有水且稳定熄灭。

协作场景当前明确限于两端，三／四端报告未覆盖，不混用槽位身份。
场景按实际楼层名称选择，Abbey七世界序号不冒充普通楼层。
自然伤害等待有界；用户追加授权先把指定目标大于1的当前HP降至1，再由首领打倒。
原本不高于1不回血、不修改护甲，不调用倒地／复活提交，不改变首领伤害或弹幕。
保留原有测试装备及百点初始生命设置；救援后不由测试补血。
共享输入仅替代键盘采样，仍走产品实际共享准入、请求、广播和领取流程。

## 证据

实机输出`coop-rescue.tsv`、`coop-sharing.tsv`、`water-fixture.tsv`、
逐帧`water-fixture-motion.tsv`及前后截图；既有台座唯一收据继续复用。
覆盖报告逐端校验身份、楼层、倒地代次、救援进度、战前／战后时序、
控制恢复、再次命中以及双向共享结果。缺失记未覆盖，待定／无效记失败。
受控水桶不等于自然壁炉、开关或隐藏通道通过。

离线结果：

- `build/fullrun-coop-20261005-165042-819/`：实际判据82项、18个变异通过。
- `build/fullrun-pedestals-20261005-164834-066/`：49项、16个变异通过。
- `build/fullrun-coverage-test-20261005-165042-774/`：覆盖报告70项、6个变异通过。
- `build/real-play-20261005-164654-452/`：原生程序集引用编译通过，未启动游戏。

这些不是Unity协程执行或玩法验收。水桶资源是否已加载、电梯房是否有足够
净空、油迹燃烧时间、实际救援和共享时序仍须实机核验，失败必须保留。
追加救援者HUD遮挡反馈后，全部82项总账仍开放。

## 第十九轮启动失败与修正

`build/real-play-20261005-165315-761/`未进入游戏场景。
主机`InstallCombatProbe`在Awake访问尚未由Start赋值的`mod`，出现
`NullReferenceException: Object reference not set to an instance of an object`。
外层为`STARTUP_NO_FRAME_HEARTBEAT A`，不是本轮已证实的GPU等待。
所属进程收尾完成；失败与原输入保留，不记作水桶或救援通过。

静态`ReadShareKey`钩子现按产品类型解析，不依赖产品实例已赋值。
`build/fullrun-coop-20261005-165749-866/`提取实际初始化方法，
在空实例条件下连同原判据完成83项检查、19个变异；还原实例访问的变异被拒绝。
此回归的Harmony为桩，不替代Unity实际安装验证。
`build/real-play-20261005-165828-842/`原生引用编译通过、未启动游戏。

## 第二十轮资源失败与修正

`build/real-play-20261005-165938-193/`双端正常启动并走出一层电梯，
但在`WATER-FIXTURE loaded native water barrel prefab and oil definition`失败。
当时合并判定未区分缺失资源，不能仅凭该日志断言具体缺失哪一个。
未发生踢桶或进入协作场景。游戏／捕获进程已收尾，失败数组为空，
五个正式文件未变；存档审计保留缺失、文件集合及元数据变化，不称隔离通过。

结构化读取游戏原生资源包确认：
`shared_auto_002`内为`assets/data/prefabs/interactable objects/blue drum.prefab`；
`shared_auto_001`内为`assets/data/goops/oil goop.asset`。
蓝桶有原生KickableObject、MinorBreakable、水迹及刚体，油迹可点燃，
原生点燃寿命8秒。夹具现直接加载两项，分别报错，不再依赖已加载对象扫描。
站位和火堆相对原生刚体，而非带偏移的模型原点；未改原生组件或燃烧寿命。

`build/fullrun-coop-20261005-170801-076/`实际方法提取回归96项／29变异通过，
包括资源缺失、错误资源／场景实例、非水迹及缺失原生组件；资源API为桩。
`build/real-play-20261005-170801-199/`原生引用编译通过，未启动。
下一轮保持原普通Mainline、WaterFixture、存档、种子及glcore／single配置，
冻结后统一双端取证；真实踢动、灭火、救援及共享仍未通过。

## 第二十一轮行走失败与修正

`build/real-play-20261005-170932-854/`双方已加载准确原生资源，
同一位置生成水桶并核对环境ID。主机在`WalkFullRunFixturePoint`
抛出`System.TimeoutException: Water fixture walk`，未踢桶。
所属四个游戏／捕获进程已处置、收尾无失败、五个正式文件未变；
存档审计保留`FORMAL_SAVE_MISSING`、`SAVE_FILE_SET_CHANGED`、
`FORMAL_SAVE_METADATA_CHANGED`，不称隔离通过。

该协程等待距离不大于0.3格，但调用移动方法的默认停止距离为0.55格。
提取实际协程、以按给定容差停止的移动桩执行，旧实现首先在0.31格反例失败：
`build/fullrun-coop-20261005-171408-083/baseline.log`。
现显式使用0.2格移动容差，并每两秒记录实际位置与距离。
`build/fullrun-coop-20261005-171500-287/`101项／30变异通过，
涵盖五个起始距离，恢复旧调用的变异被检出。
这验证协程的终止条件，不冒充Unity导航或碰撞测试。
`build/real-play-20261005-171500-411/`原生引用编译通过、未启动游戏。

第二十二轮保持相同普通Mainline批次、产品、存档、种子和诊断图形配置，
冻结后继续统一双端取证；所有历史失败及81项开放状态保留。

## 第二十二轮速度误判

`build/real-play-20261005-171640-789/`主机水桶行走、原生踢动已执行。
两端环境ID为`796031808`。主机53帧观察中36帧目标有水且熄灭、
对照仍燃烧，位移2.75格，分项PASS。客机1401帧中1241帧记录目标水迹，
803帧记录目标熄灭但对照仍燃烧，位移最大8.125格且有精灵动画变化；
由于`moved`错误检查刚体速度，等待12秒后油／水自然过期，最终分项FAIL。
不能把最终过期状态反推为整个观察期都没有水或灭火。

产品`PositionKickable`在权威位置回放前把客机速度归零，这是避免重复物理及出水的既有设计。
测试现核对至少两次大于0.01格的有效位置变化，不再要求客机速度；
单次终态跳变、重复位置、微小抖动及非有限值不足以证明滚动。
其他动画、水迹、0.5格位移和0.3秒稳定干燥燃烧对照要求不变。
`build/fullrun-coop-20261005-172442-108/`109项／33变异通过；
`build/real-play-20261005-172442-371/`原生引用编译通过、未启动。
覆盖分析器相邻回归`build/fullrun-coverage-test-20261005-171852-284/`70项／6变异通过。

第二十二轮FAIL原样保留，不追改通过；四个所属进程收尾无失败，
五个正式文件未变，存档缺失／集合／元数据变化继续审计，不称隔离通过。
截图只作表现证据，当前灭火判据针对目标采样位置，不证明整片火焰粒子已消失。
尚未进入新增救援和台座共享。第二十三轮冻结相同产品及普通FullRun配置重新取证。

## 第二十三轮与救援HUD增量

`build/real-play-20261005-172808-561/`水桶窄判据双端PASS：同ID796031808，
位移主机2.8125、客机2.625格；双方都有连续位置变化、动画、水迹和目标采样位置熄灭，
对照保持干燥燃烧。截图仍有残留火焰，不证明整片火焰粒子消失。
本轮最终FAIL：第一层指定主机420秒仍未被自然伤害击倒，未到救援或共享。
四个所属进程收尾无失败、五个正式文件未变；存档缺失／集合／元数据变化继续保留。

指定目标现通过正常移动靠近存活首领，并按用户授权仅在准备阶段将大于1的HP降至1。
准备之后重新采集HP，实际倒地仍必须有后续原生伤害和正确倒地代次。
`build/fullrun-coop-20261005-174833-623/`139项／42变异通过；
其中包含目标／救援者区分、低血不治疗、护甲不动及非法／死亡状态拒绝。

LOG1005-11源码冲突：原进度条在角色屏幕Y-22到Y-18，
后绘制的救援提示在Y-26到Y，正好覆盖；被救援者不画此提示。
姓名、进度轨道和救援提示现统一布局并整体约束在游戏视口，姓名只显示一次且限长。
旧版冻结源码在`build/rescue-hud-20261005-174941-178/baseline.log`
复现`FAIL: rescuer prompt/name does not cover progress`。
修正版`build/rescue-hud-20261005-174941-138/`7560项／8变异通过，
提取实际绘制方法、以绘制记录桩检查几何；不是Unity字体或实机截图验收。
产品BuildOnly及`build/real-play-20261005-174941-505/`原生引用编译通过，未部署正式插件。

第二十四轮将统一普通FullRun、WaterFixture、原种子及存档、glcore／single，
各救援场景双端在进度达到0.5秒后各保存一张`*-rescuing.png`。
82项整体仍开放；不凭读条数值或几何测试关闭画面反馈。

## 第二十四轮：主机倒地后的首领致命伤

`build/real-play-20261005-175149-206/`最终FAIL：主机191.84秒从96.5HP
降至1HP，196.41秒被原生伤害击倒；双方确认同一death=1、首领仍存活。
客机把Gatling Gull打至1/700后持续命中仍无法击杀，240秒战后救援前置条件超时。
没有实际救援截图或共享证据，不能验收HUD。水桶窄判据双方通过但不证明整片火焰消失。
四个所属进程收尾无失败，五个正式文件未变；存档缺失／集合／元数据变化继续保留。

原生`HealthHaver.BossHealthSanityCheck(float)`在主玩家死亡、非本地双人模式下
拒绝致命伤，不知道LAN队友。后置钩子只补这个否定结果：
权威主机、有效协作倒地、未结算、有连接且身份匹配的队友，位置与生命上报有效，
同世界／同首领房间，生命代次已恢复且不处于倒地阶段，才允许原生伤害继续。
不直接扣首领血、不调用死亡、不替换其他伤害门控。

`build/boss-coop-death-20261005-180617-722/baseline.log`提取实际原生方法、无补充钩子时
复现`FAIL: living LAN survivor can finish boss after host down`。
修正版`build/boss-coop-death-20261005-180617-665/`46项／23变异通过；
这些是实际判定方法加依赖桩，不是Unity实机。
相邻`build/rescue-hud-20261005-180647-026/`7560项／8变异、
`build/fullrun-coop-20261005-180647-125/`139项／42变异通过；
产品BuildOnly及`build/real-play-20261005-180647-241/`普通FullRun编译通过。

第二十五轮冻结同一产品及场景配置，仍由普通五层流程统一覆盖水桶、
四次指定倒地救援、救援HUD和一层台座双向共享；全82项仍开放。

## 第二十五轮：倒地后的原生奖励上下文

`build/real-play-20261005-180837-808/`最终FAIL。主机倒地后，客机已完成
首领致命伤，主机219.84秒记录结束音乐及归属客机的死亡统计；
随后`AIActor.HandleLootPinata`抛出空引用，首领房保持封闭，240秒等待超时。
这轮未进入救援、共享，也没有有效读条截图，不能验收HUD。
四个所属进程收尾无失败，五个正式文件未变；存档缺失、集合和元数据变化保留。

原生`GameManager.BestActivePlayer`在主玩家死亡时返回SecondaryPlayer，
LAN主机没有这个本地玩家，因而返回空。`HandleLootPinata`未判空读取随机枪属性；
异常打断奖励及后续DeregisterEnemy，不能通过强制清房绕过。
现仅改写`AIActor.HandleLootPinata`、`AIActor.HandleRewards`和
`RoomHandler.HandleBossClearReward`里的该属性调用，非空原生结果原样保留；
只有原生结果为空且既有严格LAN存活队友校验通过，才使用主机原生角色的奖励元数据。
不全局修改属性、不复活主机，不重跑客机奖励，也不更改首领伤害或清房规则。

实际程序集经Cecil核对分别3、1、1个调用点；数量变化会拒绝安装该改写。
`build/boss-coop-death-20261005-182113-527/baseline.log`无奖励适配时复现
`FAIL: living LAN survivor allows native boss reward metadata`。
修正版`build/boss-coop-death-20261005-182214-877/`120项／35变异通过，
包含实际原生属性、实际适配与判定方法、IL参数栈／标签／异常块／调用点保护。
这些仍是依赖桩及离线IL测试，不是Unity奖励流程验收。
相邻`build/rescue-hud-20261005-182247-088/`7560项／8变异、
`build/fullrun-coop-20261005-182247-122/`139项／42变异通过；
产品BuildOnly及`build/real-play-20261005-182325-967/`原生引用编译通过，未部署。

第二十五轮进层后非加载帧：主机p95/p99为18.14/23.89ms，客机23.17/30.27ms；
大于50ms帧分别75／155，其中73／154与GC计数变化重合，不据此断言因果。
两端首连后非连接采样均0；应用RTT p95主机96ms、客机164ms，
内核待收峰值2224／32910字节，预算用尽累计峰值10／48。
首领奖励异常是明确稳定性失败；后续性能调查仍需对齐GC、截图、日志和战斗窗口，
本地UDP及诊断图形配置不能代替公网、默认D3D11或ABBA验收。
完整体验报告保留在该轮`experience-20261005-181621-407/`。

第二十六轮继续同一普通Mainline＋WaterFixture协作批次，五层、相同种子及存档、
glcore／single；产品SHA256为
`56BF66D75621FF28B8B5475CC75ED5D4704695BFE92810BEFE572C0B82225064`。
冻结后统一验证首领死亡奖励、四次倒地救援、双端HUD、共享和水桶，82项仍开放。

## 第二十六轮结果与生命心跳

`build/real-play-20261005-182538-481/`最终FAIL，首领致命伤后仍出现一次
`AIActor.HandleLootPinata`空引用，房间未清理而超时；另有三次`SkyRocket.Update`
空引用。水桶窄判据通过，但没有救援／共享或有效读条截图。
四个所属进程全部收尾、失败列表为空，五个正式文件未变；存档审计保留
FORMAL_SAVE_MISSING、SAVE_FILE_SET_CHANGED、FORMAL_SAVE_METADATA_CHANGED。

`TickPlayerVitals`每0.2秒上报未变状态，但`AcceptPlayerVitals`把相同序号直接丢弃，
导致`lastPacket`实际表示最后状态变化而非最近接收。新增首领存活校验要求该时间
不超过1.5秒，因此长时间未受伤的存活队友也会被拒绝。此机制已用实际接收方法
及旧冻结源码复现；本轮异常究竟命中哪一个拒绝条件尚无瞬间日志，不能仅凭它
断言全部空引用已解释。

修正仅在同序号、生命核心字段一致、接收时间单调且不超前时刷新原记录时间；
不替换记录、不重复累计伤害／死亡、不触发生命转换或广播修订。旧序号和矛盾
状态不刷新，原有Curse／meter独立更新及装备序号语义不变。
`build/boss-coop-death-20261005-183633-473/baseline.log`旧源码反例失败：
`unchanged heartbeat refreshes receipt without replacing life state`。
`build/boss-coop-death-20261005-183633-367/`142项／48变异通过，
包括延迟奖励、重复心跳、矛盾核心、旧包、时间、计数去重和序号回绕。
这仍是实际方法加依赖桩，不是实机奖励流程验收。
相邻HUD `build/rescue-hud-20261005-183829-588/`7560项／8变异、
协作`build/fullrun-coop-20261005-183829-575/`139项／42变异通过；
产品BuildOnly及`build/real-play-20261005-183851-617/`原生引用编译通过。

火箭原生Update先读取Target.UnitCenter再判空，但本轮没有目标瞬间信息，
尚不能确认空引用位置。只在现有异常收尾前增加ROCKET-FAULT状态、目标、
计时器和固定落点诊断，不改攻击、爆炸或原有异常行为。
第二十七轮产品SHA256为
`422B35BDCF90ADD3B7F3189C09162D3B6576F222FD35022934F7FB32F47BB861`；
仍为相同普通五层Mainline＋WaterFixture批次，正式插件未部署，82项全部开放。

## 第二十七轮结果与第二十八轮候选

`build/real-play-20261005-184043-206/`最终FAIL，但双方首次记录
f1-host-postboss同world、同死亡代次、客机自然清房后救援PASS。
实际960×540救援截图中，客机视角姓名、进度条、长按提示分开；
主机被救视角正常。这是该视口的实机证据，不代表所有分辨率验收。
水桶仍仅通过采样点灭火及干燥燃烧对照判据。

后续共享失败不是奖励未生成：客机日志7147行已收到net4／item82，
7201行在救援附近触发PICKUP-CLAIM，7205行确认granted=True。
原生HandlePlayerInput与救援逻辑读取同一InteractAction，救援时先拾取了奖励。
现共享有效救援目标选择，只改写原生HandlePlayerInput中两处InteractAction
WasPressed读取，救援时保留按住状态给救援逻辑，不影响射击或其他输入。
目标须满足身份、房间、距离、存活和输入状态；救援结束后恢复普通交互。
`build/rescue-interaction-20261005-190534-659/`实际方法／原生IL检查65项、
25变异通过；依赖桩不等同Unity实际按键流程。

主机日志4731、4739行ROCKET-FAULT均为Hang、target=none、fixedTarget=(0,0)。
原生Gull把AIActor.TargetRigidbody赋给火箭，SkyRocket随后直接读取Target.UnitCenter。
既有联机选目标每次重新要求视线，会丢弃原生ObjectPermanence允许保留的目标。
旧代码实际反例`build/room-admission-20261005-190349-678/`两项失败；
候选仅在原生唯一TargetPlayerBehavior确实配置ObjectPermanence时保留已有、
仍有效且同房间的远端目标，新目标仍要求视线，较近存活本地玩家仍优先。
`build/room-admission-20261005-190438-912/`289项／54变异通过。
实际Gull配置及异常是否消失仍待实机，普通流程新增只读配置记录。

相邻`build/boss-coop-death-20261005-190534-733/`142项／48变异、
`build/fullrun-coop-20261005-190725-227/`139项／42变异通过；
产品BuildOnly与`build/real-play-20261005-190725-364/`原生引用编译通过。
第二十七轮所属四进程收尾无失败，五个正式文件未变；
存档审计仍保留FORMAL_SAVE_MISSING、SAVE_FILE_SET_CHANGED、
FORMAL_SAVE_METADATA_CHANGED，不能称为隔离通过。

第二十八轮产品SHA256：
`54B1126627F3BECEFF3FF1B13273237A1C15FFA1F26BC2611E35BC50D094DAF2`。
冻结后保持普通五层Mainline＋WaterFixture、原种子／存档及glcore／single。
正式插件未部署，全82项仍开放，不能以一层救援通过代替其余救援及共享。

## 第二十八轮结果与第二十九轮候选

`build/real-play-20261005-190918-606/`最终FAIL：
`No walking or native-roll route: GatlingGullRoom05`。
该错误之前，客机已记录共享net3交互候选为0；权威清单中net3、net4
均为(140.1875,175)。原生最近交互使用严格小于比较，相同台座边界始终由
先注册者获选，另一件不是通过走近即可领取。不能先吃掉本人的奖励绕过双向共享。

本轮一层战后救援通过，未观察到提前领取；Gull原生配置记录为唯一
TargetPlayerBehavior、ObjectPermanence=True，未观察到ROCKET-FAULT或原生空引用。
这是一次不复现，不代表全部首领、断线或目标切换场景已经验收。
二／三层救援和完整双向共享仍未覆盖。所属四进程收尾无失败、五个正式文件未变；
存档仍记录FORMAL_SAVE_MISSING、SAVE_FILE_SET_CHANGED、FORMAL_SAVE_METADATA_CHANGED。

候选仅在主机首次生成远端个人台座时分配位置：使用原生同房间可用地面查询，
保留原台座及全部未领取逻辑台座的边界和间隔，限制在原奖励附近。
主机原生台座不移动；位置沿现有定义报文传输，共享时不再次移动或重抽物品。
无可用位置则保留待生成状态并限频重试，不消耗奖励，也不放宽交互距离。

旧代码实际反例`build/pedestal-20261005-193203-337-None/`：
`personal pedestal positions do not tie after sharing`失败。
修正后`build/pedestal-20261005-193728-138-None/`116项及22种变异通过；
`build/pedestal-native-il-20261005-193728-289/`原生IL22项、
`build/fullrun-pedestals-20261005-193728-580/`49项／16变异、
`build/fullrun-coop-20261005-193730-925/`139项／42变异通过。
产品BuildOnly及`build/real-play-20261005-193802-092/`原生引用编译通过。
以上不等于Unity中真实地形放置、路径和双向领取验收。

第二十九轮产品SHA256：
`76DA1087EE36A74AE54FFAC94DB9F75BCAF5D4F0CB2717FCF6D0CCBC4902846E`。
冻结后继续普通五层Mainline＋WaterFixture、原种子／存档及glcore／single。
正式插件未部署，总账82项全部开放。

## 第二十九轮结果与第三十轮诊断

`build/real-play-20261005-194038-683/`最终FAIL，客机共享net5仍有0个交互候选。
权威清单中主机net5在(140.1875,175)，客机net6在(138.75,173.75)，
因此位置分离已生效，但没有解决全部交互问题；不能将前轮重叠推断当完整根因。
最终路径异常发生在候选已经全部被筛掉之后，不证明实际存在无法通行的路径。
本轮一层战后救援通过，固定水桶的移动、动画、水迹及采样点灭火窄检查通过；
二／三层救援、双向共享、整片火焰及全部视觉状态仍未验收。

新增只读候选诊断：记录原生距离、最大距离、实际最近交互物、
原生实例与网络身份、领取状态及房间／未分配注册状态。
每点最多记录16个近处竞争对象并报告遗漏，跨列表去重，不改变任何交互或路径选择。
候选为0时直接报告原生交互失败，不再进入无候选路径回退。
`build/fullrun-pedestals-20261005-195455-799/`55项／18变异通过；
`build/real-play-20261005-195455-916/`原生引用编译通过，未启动游戏。

第二十九轮所属四进程收尾无失败，五个正式文件未变。
存档保留FORMAL_SAVE_MISSING、SAVE_FILE_SET_CHANGED、FORMAL_SAVE_METADATA_CHANGED，
属于授权游玩变化记录，不是隔离验收通过。就绪后A/B帧时p95为22.81/26.54ms，
p99为28.27/76.61ms；大于50ms的69/181帧中66/175帧与GC采样重合，
仅为相关性，不能认定GC根因或性能通过。未观察到ROCKET-FAULT或原生空引用。
第三十轮产品SHA256仍为
`76DA1087EE36A74AE54FFAC94DB9F75BCAF5D4F0CB2717FCF6D0CCBC4902846E`，
冻结后保持原普通五层Mainline＋WaterFixture批次，82项全部开放。

## 第三十轮结果

`build/real-play-20261005-195816-931/`最终FAIL：
`FULLRUN native pedestal interaction candidates net=3`。
客机realplay.log第1558、1562、1567行显示三个固定候选点均选中了其他物体：
下侧与左侧选中net4个人掉落物台座，距离分别0.625、0.28125，
小于目标net3的0.6499939；右侧选中红心，距离0.5375061。
这是固定候选位置不足的实际反例，不证明所有位置都不可领取，
也不能直接改成指定目标交互或扩大领取距离来通过。
后续先验证候选点搜索，再统一复测；本轮未据此修改产品或运行器。

此处“双向共享”始终指台座上的武器／道具归属与领取，不是共享台座本身。
所属四进程全部收尾，无收尾失败，五个正式文件未变。
存档仍保留FORMAL_SAVE_MISSING、SAVE_FILE_SET_CHANGED、
FORMAL_SAVE_METADATA_CHANGED，不宣称隔离验收通过。

## 第三十一轮候选：有界交互站位

夹具保留原三个点，再按四边、五个边上位置及0.35／0.5／0.65／0.8间距采样，
最多83个去重候选；拒绝非有限、倒置、零尺寸和大于8单位的台座边界。
所有候选仍须通过原生最近交互及原有路径／实际站位检查，
随后仅用原生按键领取并核对收据、库存和展示退役，不移动或消耗竞争物品。
详细竞争诊断仍只记录最初三个点，避免采样数放大日志。

`build/fullrun-pedestals-20261005-201358-941/`66项／24变异通过；
旧三点反例拒绝在`alternatives escape competing loot at legacy points`。
几何边界／原生比较边界由桩模拟，不等于Unity碰撞或真实可走通。
相邻`build/fullrun-coop-20261005-201422-669/`139项／42变异、
`build/fullrun-navigation-20261005-201422-691/`550项／174变异通过。
`build/real-play-20261005-201306-040/`原生引用编译通过，未启动游戏。

产品SHA256仍为`76DA1087EE36A74AE54FFAC94DB9F75BCAF5D4F0CB2717FCF6D0CCBC4902846E`。
第三十一轮冻结后沿用普通Mainline＋WaterFixture、五层、原存档／种子及glcore／single；
正式插件未部署，全82项仍开放。pi专项由用户对接，主代理不轮询。

## 第三十一轮结果与救援按键优先级

`build/real-play-20261005-201647-466/`保留FAIL：
`Combat bot downed; survival not passed`。
两端一层战后救援通过；双方共享掉落物的两个方向均记录共享、确切领取、
展示退役及发送者库存不变。二／三层救援仍未覆盖，不能把一层样本当完整验收。

该轮主机启动日志同时记录`Cooperative interaction input call sites changed`
和`Lifecycle hooks failed`。原因是原生IL调用声明在
`InControl.OneAxisInputControl`的`WasPressed`，旧匹配使用从
`PlayerAction`反射所得的继承成员；两者MethodInfo比较不相等。
因此本轮虽有救援和共享成功，不能证明普通交互已经让位。

现改用声明类型getter，并保留只替换原生两个交互读取点的约束。
救援读取当前绑定的InteractAction；普通交互及冲突的共享键让位，
持续按住的动作仍供正常救援计时，其他动作不受影响。
救援提示不再写死E，也不假设另一端使用相同按键。
原生夹具要求补丁安装调用成功返回且Harmony注册中确有本插件transpiler，
不能仅凭失败后残留的补丁记录放行。

继承关系反例`build/rescue-interaction-20261005-203138-844/`旧代码失败；
修正后`build/rescue-interaction-20261005-203738-016/`78项／27变异通过，
`build/rescue-hud-20261005-203738-021/`8640项／8变异、
`build/fullrun-coop-20261005-203738-105/`139项／42变异通过。
这些是实际方法及IL配合边界桩的检查，不是Unity实际改键或补丁安装证据。
产品BuildOnly通过，SHA256为
`DE5D33B04B3711FFF1429C6F728B5BE2F134CAD4D434194592E59CA2F7AE4997`；
正式插件仍为`83F034C141E4577B52A075656AFC01F93EA2C7440F3868F4181434F4E935EEF4`。
新增LOG1005-12，总账83项仍开放，待下一批冻结统一实机验证。

## 第三十二轮：原生救援输入安装验证

冻结上述同一批救援输入、冲突共享按键、提示和安装审计候选，
保持普通Mainline五层、WaterFixture、原种子／存档、glcore／single及主显示器。
`build/real-play-20261005-204101-408/`原生引用编译通过，未启动；
`build/fullrun-coverage-test-20261005-204101-550/`70项／6变异通过。
本轮首先要求两端补丁实际安装成功，再观察正常战斗、救援与双向共享；
不补血绕过后续倒地，不把安装成功当作改键或全部协作场景通过。
正式插件不部署，保留本轮进程、文件及存档变化审计。

## 第三十二轮结果与Meduzi存活判断

`build/real-play-20261005-204519-547/`最终FAIL：
`FULLRUN boss stays alive until planned downing f2-host-incombat`。
两端启动均确认原生救援优先级补丁成功安装；一层战后救援、双向共享掉落物通过。
双端救援截图中姓名、进度条与提示分离，证据仅限此次960×540画面。
实际重新绑定交互键尚未测试，不能以补丁安装或默认键样本代替。

主机447.61秒记录Meduzi生命值974.999939、IsDead=False、IsGone=True，
449.87秒触发夹具断言。原`FullRunLiveBosses`复用攻击目标筛选，错误排除了IsGone；
临时不可攻击不等于死亡。现在从原生房间敌人列表单独统计仍活着的Boss，
核验房间、生命值、非同伴并去重，不改变可攻击目标、伤害或原生清房条件。

旧方法反例`build/fullrun-coop-20261005-205923-490/`：
`hidden Meduzi remains alive during rescue`失败。
修正后`build/fullrun-coop-20261005-210004-395/`155项／49变异通过；
`build/real-play-20261005-210037-046/`原生引用编译通过，未启动新一轮。
这些测试使用实际方法和原生边界桩，二层双向战中救援、三层战后救援仍待实机。

本轮所属四进程收尾无失败，五个正式文件未变。
存档仍记录FORMAL_SAVE_MISSING、SAVE_FILE_SET_CHANGED、FORMAL_SAVE_METADATA_CHANGED；
这是已授权变化审计，不是隔离通过。产品SHA256保持
`DE5D33B04B3711FFF1429C6F728B5BE2F134CAD4D434194592E59CA2F7AE4997`，
正式插件未部署，总账83项全部开放。

## 第三十三轮批次

本轮合并Meduzi暂时隐藏时的存活判断修正与原生加载诊断新鲜度修正。
协作155项／49变异，生成观察68项／19变异、实际程序集28项和错误回调12项通过；
产品及普通FullRun编译通过。没有调整伤害、复活血量、清房、加载放行或期限。
统一冻结后继续Mainline五层＋WaterFixture及原glcore／single配置，
重点补二层双方战中救援、三层战后救援，并回归一层共享／输入优先级和正常换层。
产品SHA256为`C91660D280153FF007F6DD392BC36A2AEB3FA9EC25E8038318E65509C5D2EAE5`。
尚无本轮实机结果；原生改键、历史卡层与全部83项不因离线结果关闭。

## 第三十三轮结果与共享分段诊断

`build/real-play-20261005-211341-496/`最终FAIL：
`FULLRUN public sharing definition and display f1-client-to-host`超时。
双方一层战后救援与主机向客机共享掉落物通过；反向net2、物品129保持私人状态，
没有领取或公开定义证据。现有日志不能区分按键未采样、本地拒绝或主机拒绝，
不能直接归因丢包或位置延迟。二／三层救援未覆盖。
固定水桶仍仅取得运动、水迹与采样点灭火证据，不证明整片火焰或隐藏入口。

四个所属游戏／截图进程均已收尾，五个正式文件未变；存档审计保留
FORMAL_SAVE_MISSING、SAVE_FILE_SET_CHANGED、FORMAL_SAVE_METADATA_CHANGED，
不称为隔离通过。就绪后主机／客机帧时p95分别20.30／26.28ms，
p99为25.63／73.42ms；GC重叠仅为相关，不能代替性能根因结论。

夹具新增五处共享流程观察，并保留原有精确帧按键输入：
区分实际采样、本地请求结果、传输调用、主机收到请求及结果字节。
读取当时的归属、最近掉落物、坐标和距离；最多64个事件键，每键四条，
观察失败输出unknown且不改变事务结果。未改产品、协议、共享距离或重试行为。
`build/fullrun-coop-20261005-212642-261/`175项／54变异通过；
`build/real-play-20261005-212642-407/`原生引用编译通过，未启动。
实际方法测试使用原生边界桩，不等同Unity时序验证。

第三十四轮保持当前产品
`C91660D280153FF007F6DD392BC36A2AEB3FA9EC25E8038318E65509C5D2EAE5`，
冻结源码／测试后沿用普通Mainline五层＋WaterFixture、原种子／存档、
glcore／single进行统一取证，并继续原二／三层救援及正常换层。
正式插件未部署，全83项仍开放。

## 第三十四轮结果与停稳共享候选

`build/real-play-20261005-213128-966/`最终FAIL，反向共享等待公开定义超时。
双方一层战后救援与主机向客机共享通过，二／三层未覆盖。
本次分段证据明确，不是未按键或请求未送达：
客机`B/realplay.log`2332至2338行记录第17240帧按键、最近私人掉落物4、
本地接受并发送；角色(140.75,172.5)相对掉落物(138.75,173.75)距离平方5.5625。
主机`A/realplay.log`1583行收到槽位1请求，当时权威位置(141.0625,172.5625)，
距离平方6.7578125，高于原生共享阈值6.25；客机随后收到拒绝字节0。
这证明本轮为两端位置差异下的距离拒绝，不能倒推第三十三轮也必然同因。

夹具此前一旦`NearestPrivatePickup`选中目标就退出走路循环，并未走到预定点。
现保留自然行走、原生共享键和产品2.5距离校验，走入1.5距离后停止输入；
双方分别观察发送方的新鲜原生位置，连续0.5秒位移不超过0.05，再经测试屏障按键。
位置缺失、对象错误或无法停稳仍超时失败，不直接调用共享事务、不放宽产品范围。
诊断的客机世界号改读`myFloor`，不再误读主机计数为0。
此改动只控制测试操作时机，不宣称已解决移动边缘场景的产品体验。

`build/fullrun-coop-20261005-214301-221/`实际方法190项／60变异通过；
`build/fullrun-pedestals-20261005-214301-772/`66项／24变异通过；
`build/real-play-20261005-214105-827/`原生引用编译通过、未启动。
测试包含本轮两端真实坐标、停稳前移动、延迟远端位置、漂移重计时及缺失超时。
首次运行的第60个变异生成非法else，编译失败未算检出；修正后全量重跑通过。
以上使用原生边界桩，仍须Unity确认。

第三十四轮所属四进程已收尾、五个正式文件未变；存档审计保留
FORMAL_SAVE_MISSING、SAVE_FILE_SET_CHANGED、FORMAL_SAVE_METADATA_CHANGED，
不称为隔离通过。产品和正式插件身份未变。
第三十五轮冻结后继续同一Mainline五层＋WaterFixture、原种子／存档和glcore／single；
保留救援、共享、普通战斗、换层及全部83项要求。

## 第三十五轮结果与可达站位候选

`build/real-play-20261005-214724-605/`最终FAIL：
`System.TimeoutException: Sharing sender did not settle f1-host-to-client`。
session67718已结束exit1，不恢复或重启旧会话。四个所属游戏／采集进程均已收尾，
五个正式文件未变；存档审计仍保留FORMAL_SAVE_MISSING、SAVE_FILE_SET_CHANGED、
FORMAL_SAVE_METADATA_CHANGED，不称为隔离通过。

本轮夹具选择原生网格站位(140.5,173.5)，掉落物在(140.1875,175)，
旧就位条件要求距离<=1.5，二者不兼容，因而一直无法停稳通过且未发共享请求。
这是第35轮夹具失败，不等于第34轮已发请求后主机按距离拒绝，也不能倒推第33轮根因。
二／三层救援没有新增验收结果。

当前只改夹具选点，不改产品共享2.5距离、协议、重试或事务：

- `FullRunSharePositionReady`要求实际位置距离<=2。
- `FullRunShareWalkGoal`以当前掉落物为原点，查询25个相对方向的原生可达网格目标；
  计入角色HitBox与移动中心偏移，预测距离<=1.8，预留0.2行走容差。
- 无合法站位明确失败；不传送、不移动掉落物、不直接调用共享事务。
- 双方仍观察发送方连续0.5秒停稳、漂移<=0.05，再经屏障按原生共享键。
- 固定日志坐标只作反例回归，运行逻辑不绑定当前地图。64种模拟布局覆盖位置、
  障碍、碰撞中心偏移和无合法站位，不等同64个游戏种子实测。

`build/fullrun-coop-20261005-220031-154/summary.json`记录359检查／62变异PASS，
`nativeUnityExecution=false`；其中`tests/RealPlayFullRunCoop.cs`的SHA256为
`FC01CBFC7EF74E42FCE3B411630030A139F65095CB700A0C2F6D39B5BDE6CFB8`。
`build/real-play-20261005-215852-503/result.json`为COMPILE_ONLY、launched=0。
产品仍为`C91660D280153FF007F6DD392BC36A2AEB3FA9EC25E8038318E65509C5D2EAE5`，
正式插件仍为`83F034C141E4577B52A075656AFC01F93EA2C7440F3868F4181434F4E935EEF4`。

旧冻结`build/combined-live-share-settled-20261005-214712-948/source-manifest.json`
不包含最新选点修正。接续先审查候选／补必要离线验证，重新冻结后统一复测普通Mainline
五层＋WaterFixture，继续二层双向战中救援、三层战后救援、共享及正常换层；
随后安排真实不同种子／布局验证。没有本候选新增Unity、帧率或网络体验数据，
不把离线绿色当作实机收益。全部83项仍开放，天然壁炉／隐藏路线及其它原任务不缩减。

## 接续核验与第三十六轮批次计划

接续重新读取交接附件、总账及专项记录，并以当前文件核验暂停前新增证据：
`build/fullrun-coop-20261005-221355-021/summary.json`为359检查／62变异PASS，
其五个源码清单条目的当前SHA256全部匹配，`nativeUnityExecution=false`；
`build/fullrun-pedestals-20261005-221355-164/summary.json`为66检查／24变异PASS；
`build/real-play-20261005-221422-110/result.json`为COMPILE_ONLY、launched=0，
41个编译输入与接续时的当前文件全部一致。没有因交接重复运行同一离线测试，
没有修改产品／夹具；总账补记后GOAL哈希将自然变化，不冒充原编译输入未变。

已复核当前选点使用原生网格、HitBox偏移与距离余量，就位仍由双方观察后经屏障
触发原生共享键，不直接发送事务。运行器在启动前冻结产品及夹具输入，并在结束时
收回所属进程、审计存档及五个正式文件；启动前未发现EtG或旧采集进程。
本批包含可达站位、双向奖励共享、一层战后救援／HUD、二层双向战中救援及再次命中Boss、
三层战后救援、固定水桶及正常换层回归。统一入口仍为Mainline五层＋WaterFixture，
seed=892748981，HostSaveDirectory=`build/real-play-20261005-091831-873/real-save-backup`，
两端、主屏、960×540、room视野、window采集、bounded生成调度、source位置时钟、
glcore／single、GenerationTrace及PerfCounters，超时1800秒。
新源码冻结另存清单及参数，不复用旧冻结冒充当前候选；真实结果待本轮取证。
正式插件不部署，默认D3D11与完整83项验收不因本批计划而关闭。

## 第三十六轮结果与逐项关闭

`build/real-play-20261005-222450-194/`最终FAIL，session26301退出码1。
主机在二层普通房`Gungeon_Brent_Hub_02`，389.53秒撞到
`8x8_enemy_projectile_dark(Clone)202`，随后389.54秒报告
`System.InvalidOperationException: Combat bot downed; survival not passed`；
调用链为`RealPlayProbe.CombatTick(String phase, Vector2 goal)`、
`RealPlayProbe+<WalkCombatRoom>d__73.MoveNext()`、`RealPlayProbe+<Start>d__a.MoveNext()`。
这不是指定Boss倒地场景，未弱化生存断言、回血或自动复活绕过失败。
二层双向战中救援和三层战后救援仍未验收；下一步先检查普通战斗操作与实际受击，
必要修正集中回归后再启动统一批次，不再把第35轮共享站位作为当前阻塞。

同一轮双端一层主机战后救援、自然奖励双向共享、实际离房和固定水桶样本PASS，
双方随后正常进入`tt5`。具体表格证据及四项及时关闭见
[任务关闭记录](task-closure-20261005.md)。主机二层意外倒地不否定已完成的一层独立场景，
也不证明完整复活／生存或后续换层通过。总账83项，关闭4项、开放79项。
用户确认的蛇发女巫原反馈关闭；当前Meduzi离线替身漂移已修复，
`build/meduzi-crawl-20261005-223529-118/`为25检查／6变异PASS，非Unity执行。

### 身份与收尾

启动前冻结`build/combined-live-share-grid-20261005-222439-013/`的1179项输入，
复用旧快照的条目逐项验证当前／快照SHA256；配置与存档输入另有清单。
产品仍为`C91660D280153FF007F6DD392BC36A2AEB3FA9EC25E8038318E65509C5D2EAE5`，
实际夹具SHA256为`40DC64A89239EF50C4A8FAE50FE3A9E6BAE8DA72795CA8A84A9F67140446C733`。
文档、Meduzi离线替身和覆盖报告的后续编辑不追改该冻结及本轮报告。
`process-finalization.json`四个GAME／CAPTURE均disposed=true、failures为空、
auditsReadOnly=true；结束后无EtG／EtgmWindowCapture残留。
`formal-files-after.json`五个正式文件allUnchanged=true，正式插件未部署。
`save-after-audit.json`保留`FORMAL_SAVE_MISSING`、`SAVE_FILE_SET_CHANGED`、
`FORMAL_SAVE_METADATA_CHANGED`；changed为空、missing=8（含目录）、added=4、
metadata=3，仅Unity Analytics相关。授权变化不称为隔离PASS。

### 本轮体验数据

原始报告：`experience-20261005-223153-084/report.md`，仅ready且非loading样本。
双方实际为OpenGLCore、RX9070XT、OpenGL4.5驱动26.6.1.260513、
Unity2017.4.27f1、multithreaded=false；不是默认D3D11验证或同条件ABBA。

| 指标 | A主机 | B客机 |
| --- | --- | --- |
| 样本／FPS | 26031／81.35 | 22466／69.60 |
| 帧时p95／p99／max（ms） | 21.76／26.53／344.68 | 26.93／78.34／332.94 |
| >50ms／>100ms帧数 | 105／8 | 288／9 |
| >50ms帧与GC0重合 | 102／105 | 285／288 |
| RTT p50／p95／max（ms） | 85／98／103 | 11／109／109 |
| receiveAge最大（ms） | 484 | 92 |
| 接收队列峰值（bytes）／预算耗尽计数 | 1977／17 | 56454／66 |

postconnect非connected采样均0，发送错误／drop峰值均0；不外推零丢包。
完整故障查询无产品运行时异常行，夹具上述断言失败单独保留。
GC重合是相关性不是因果；分阶段累计PROFILE不能作单帧耗时，
客机playerShots最大68.825ms（frame25053）需按对应窗口继续取证。
当前仅本机UDP，不外推Steam／公网。后续优化优先定位慢帧与GC、射击处理和队列预算，
同负载前后对照才能认定收益，不通过削减危险弹幕或伤害消除卡顿。

## 第36轮后：用户调整测试血量规则

用户最新要求测试角色获救后通过脚本恢复100血，后续需倒地时再降1血。
此授权覆盖旧“不回血”限制，只调整测试夹具，不改变Mod正常救援的血量。
第36轮原始HP轨迹仍保留：292.897秒获救后1HP，
348.751秒二层仍1HP，375.379秒陷阱房为0.5HP，
389.53秒普通房中弹后失败；375秒扣血来源未有直接证据，不断言是落坑伤害。

`tests/RealPlayFullRunCoop.cs`新增`RestoreFullRunRescuedHealth`：
仅本地获救目标、已原生提交复活且控制恢复、正数倒地代次、当前存活、
localDowned=false、localLifePhase=0、无输入覆盖和伤害保护时，
调用`ForceSetCurrentHealth(100f)`并核对HP／护甲／伤害状态。
接线位于恢复确认后、双方recovered屏障和重新攻击Boss前；每个场景调用一次。
日志`FULLRUN-COOP restored-health`记录case／slot／world／death及前后HP、护甲。
后续`PrepareFullRunDowning`仍只将HP>1降到1，由Boss实际造成倒地；
未获救或普通战斗意外倒地不能通过本函数自动复活或继续。

离线`build/fullrun-coop-20261005-225704-269/summary.json`：
403检查／70变异PASS，`nativeUnityExecution=false`。
新用例覆盖双方身份、仅获救者写血、精确100、后续降1、
未提交／未恢复／仍倒地／生命阶段未退出／已死／受保护／输入覆盖／非法HP拒绝。
原生引用编译`build/real-play-20261005-225808-126/`：
COMPILE_ONLY，launched=0。产品DLL未改。

下一统一批次保留同种子892748981、既定存档、双端、主屏960×540、
Mainline五层＋WaterFixture、glcore／single诊断模式，
回归一层救援／奖励共享／水桶，并继续二层双向战中救援和三层战后救援、
正常换层及终局。新规则未实机前不当作已通过，不重写第36轮或旧冻结。
获救后100血只用于测试续行，不作为原生救援默认血量的产品证据。

本次两个只读OMP因提供方400额度不足，没有执行工具或产出报告；
原Dispatch经worker-stop确认failed后worker-release均为released，
未采纳任何无证据的审查结论。总账关闭状态仍为4／83，其余79项开放。

## 第37轮：100血规则实机通过，二层救援受伤中断

运行`build/real-play-20261005-230006-404/`，session84163已退出，最终FAIL：
`System.TimeoutException: Native hold-interact rescue f2-host-incombat`，
`RealPlayProbe+<RunFullRunRescue>d__1cc.MoveNext()`到`<Start>d__a.MoveNext()`。
不是第36轮普通房意外倒地，未弱化该断言，也没有未获救就回血续行。

冻结`build/combined-live-rescue-health-100-20261005-225948-989/`：
1180个输入，启动前复核；同seed892748981、既定存档、双端、PrimaryDisplay、
960×540、room镜头、Mainline五层＋WaterFixture、bounded／source／single／glcore，
GenerationTrace／PerfCounters开启。产品仍
`C91660D280153FF007F6DD392BC36A2AEB3FA9EC25E8038318E65509C5D2EAE5`；
实际fixture为
`9E703B9EED13AFFDE3640BCD620EBB27F2E1741434E46532C357811E7A1EEB1B`。
文档更新不改冻结输入。

### 实际场景

- 一层主机death1、客机原生救援双端PASS，最高读条A2.994417／B2.95521832。
  A在286.38秒原生提交／控制恢复后记录hpBefore=1、hpAfter=100、armor=0。
  二层453.73秒指定倒地前hpBefore=95.5、hpAfter=1、armor=0，
  随后Boss原生伤害令death从1变2。两个血量操作及其先后已有主机实机证据，
  不代表未到达的客机恢复场景也已通过。
- 一层双向自然奖励共享再次PASS：net3／item208主→客，net4／item475客→主；
  双端shared／claimed／retired／senderUnchanged均true。
- 固定水桶ID796031808双端PASS，位移A2.75／B2.625，baseline／moved／animated／
  water／targetOut／controlBurning=true、controlWet=false。仍是目标采样点，
  不扩写为整片火效或天然壁炉。
- 一层实际进入电梯房、world1电梯PASS并正常到达tt5。主机通过上轮失败的
  Gungeon_Brent_Hub_02，继续至MeduziRoom01。WORLD-01按第36、37轮原始通行证据
  新增关闭，见`docs/task-closure-20261005.md`；总账5／83关闭、78开放。
- 二层f2-host-incombat双端FAIL：death2、downBosses1，最高进度
  A2.38337755／B2.32666826，committed／recovered／bossHit均false。
  A605.74秒、B573.26秒超时，两个时钟是各自启动相对时间。
  f2-client-incombat和f3-client-postboss均UNCOVERED，不算通过。

### 中断定位

主机`A/player.log`同一`target=0 death=2 rescuer=1`共99条
`Rescue CANCELLED ... reason=4`，未见其它reason。
当前`src/EtgMultiplayerLifecycle.cs:44`定义4为`LifeReasonRescuerDamaged`；
`TickHostRescues`第886～898行比较当前damageTaken与channel.damageAtStart，
不相等则取消。范围、移动和脉冲失联有独立门槛／原因，不能把这次归为按键没发出。
B `realplay.log`在429.51、435.39、438.48秒及后续多次记录Meduzi弹丸碰撞，
接触点约131.5～131.9,28.8～29.5；这是受伤来源线索，尚不能将99次取消逐次
归于具体弹丸或排除其它伤害／统计更新来源。

当前夹具`RunFullRunRescue`接近目标到2单位后停止移动、持续原生Interact；
在战斗中不寻找新站位或等待攻击间隙。因此下一步针对原生站位、伤害来源与
救援时机补证／修正；不关闭受伤／移动中断，不修改RescueDuration=3、
150秒超时、伤害或危险弹幕，不在未原生提交时恢复100血。

### 收尾与体验

`process-finalization.json`四个GAME／CAPTURE均disposed=true、failures为空；
五个正式文件前后SHA相同，正式插件仍
`83F034C141E4577B52A075656AFC01F93EA2C7440F3868F4181434F4E935EEF4`，
进程枚举无EtG／EtgmWindowCapture残留。
存档审计changed为空、missing4、added8、metadataChanged3，列出的差异均属Unity
Analytics；`FORMAL_SAVE_MISSING`／`SAVE_FILE_SET_CHANGED`／
`FORMAL_SAVE_METADATA_CHANGED`如实保留，不声称隔离PASS。

`experience-20261005-231046-183/report.md`：进层后非加载A48782帧，
91.27FPS、p95 18.42ms、p99 23.99ms、max171.46ms、>50ms 140、>100ms 15；
B38539帧，71.94FPS、p95 27.25ms、p99 46.16ms、max388.86ms、
>50ms 363、>100ms 94。GC0重叠慢帧A134／140、B349／363，仅相关性。
RTT p50／p95／max为A102／103／140ms、B16／96／184ms；
接收年龄max467／327ms，队列峰值2664／60856bytes，预算用尽19／125。
发送错误／丢弃峰值0／0、首连后非连接采样0，不证明零丢包。
实际两端OpenGLCore、AMD RX9070XT、OpenGL4.5 driver26.6.1.260513、
Unity2017.4.27f1、multithreaded=false。本机UDP、失败轮、不同场景长度，
不是Steam／公网、默认D3D11修复或性能ABBA对照。

### 额度恢复后的OMP主审

run_bbe9f0a26e79原失败Task分别重试：
task_b5db9c398003／ctx_a9295c24cbcb（存活审查）和
task_349d4716effe／ctx_1f6a308521e2（关闭审查）。
原任务确实缓冲待提交，经屏幕确认各补一次Enter后，观察到实际文件／日志工具读取，
本次不是仅input_accepted。二者各发送一次accepted succeeded worker_done，
释放结果均released；回收枚举workers为空、released共4（含先前两次失败）。
没有操作用户管理的pi。

产物`build/review-r36-survival.md` SHA256
`FC28C3D86A2258A29B4589CA482764D1198B9346E258937E7B94358F9F00E9CB`，
`build/review-r36-ledger.md` SHA256
`EB8ADA62A91AC573A40AC217186830AC989252AC01ABDD84143A93C4CC20DCAC`。
这两份是审查输入而非未经复核的结论：

- 存活报告的第36轮HP轨迹及普通战斗缺乏弹丸响应可复用；旧“不回血”方案已被用户
  授权和第37轮覆盖，不据此实施额外闪避模式。combat.tsv的deaths是敌人击杀计数，
  不能由未增加推断玩家死亡类型；仅凭没有COMBAT-AVOID也不能排除原生翻滚。
  “离线重跑同一实机失败”及固定种子必然重现等建议不构成有效验证。
- 关闭报告只有限审查部分LOG／END；其“零项可关”不能外推全部83项。
  报告UNCOVERED是自动映射范围，不取代原始通行、救援或台座证据；
  p100文档旧哈希也不能抹掉第36／37轮台座实际链路。
  双胞胎、完整台座资格／竞争／重连及终局统计仍缺相应证据，继续开放。
  WORLD-01由主代理另行复核并关闭，不要求为了闭环再证明所有历史根因。
- 两名OMP最初用了Bash管道，已发送PowerShell7／CodeGraph约束纠正；
  不采纳报告“全程仅PowerShell”的自述。它们只写各自报告，没有代码修复。

## 第三十八轮候选：用户授权临时施救护盾

用户在第37轮后明确允许给救援者临时增加护盾，救援完毕移除。
这覆盖此前仅此测试阶段“不加保护”的约束，不是产品救援规则变更。
保留获救后100血、下一次指定倒地前降1及Boss造成实际倒地的授权流程。

`RealPlayFullRunCoop.cs`的`BeginFullRunRescueShield`只作用于当前施救槽位，
要求角色存活、未倒地且无既有保护，绑定确切HealthHaver后开启PreventAllDamage；
不改HP或护甲。原生救援提交后立即经finally撤掉；超时、断言异常、世界或玩家
变化同样清理旧组件，协作外层及最终汇总另有幂等兜底。随后等待原生控制恢复，
被救者恢复100血并按原流程再次攻击仍存活Boss。没有采用此前讨论的站位改动，
没有修改产品RescueDuration=3、受伤／移动中断、150秒超时、弹幕或伤害。

`build/fullrun-coop-20261005-233347-214/summary.json`：
PASS，441检查／82种变异检出，nativeUnityExecution=false；
五个源码输入哈希核对一致。覆盖两槽位、非施救者排除、正常及异常清理、
原组件替换、重复调用、既有保护拒绝、HP／护甲不变及日志异常。
实际协程接线另有源码契约检查，不冒充Unity执行。
`build/real-play-20261005-233958-732/`原生引用编译通过，COMPILE_ONLY，
launched=0。产品DLL仍为C91660D280153FF007F6DD392BC36A2AEB3FA9EC25E8038318E65509C5D2EAE5。

下一批保持Mainline五层+WaterFixture、seed892748981、原存档、PrimaryDisplay、
glcore／single／room及采样配置，统一验证四个救援、双向共享、水桶与正常换层。
重点检查护盾启停日志、原生复活提交、撤盾后再次命中Boss，以及客机获救后100血。
尚未实机验证本候选，不关闭新的任务；无护盾战中存活不在此受控样本结论内。

### 伤害审计主审边界

`build/review-r37-rescue-damage.md`是OMP审查输入，不直接作为根因结论：
reason=4的damageTaken比较链及Damage credit属于主动道具充能可复用；
仅凭client localEnemies=1不能证明本地Boss AI正在运行，停放的本地演员也计数。
报告“无任何HP日志”不成立，`combat.tsv`记录本地HP，`realplay.log`另有弹丸接触；
但没有逐次取消对应的累计伤害值，仍不能把99次取消逐一归因。
重连／检查点等其它写入及跨纪元同步不能仅由静态调用关系宣布排除。
后续使用最新用户护盾授权，不采纳报告旧“不加保护”的建议。

### 第三十八轮启动与一层护盾实机证据

冻结为`build/combined-live-rescue-shield-20261005-234313-769/`，
1180项当前源码与对应快照哈希在启动前复核；83个任务ID及顺序不变，
5项关闭、78项开放。运行目录`build/real-play-20261005-234427-807/`，
沿用上述种子、存档和完整Mainline五层+WaterFixture配置。
实际fixture SHA256为45200A00EBF436B846BE5C9C22BA92754327FDEAE0A85B2B0F5A8F6CA66D1FDB。

本段记录时运行仍在进行，不是整批PASS。一层双端`coop-rescue.tsv`已PASS，
death=1，原生读条最高2.99486113／2.97623444，clearBeforeRescue、
committed、recovered均true。B/realplay.log第1017行238.86秒开启护盾，
第1028行244.84秒以reason=committed撤销，前后HP均91.5、armor均0；
A/realplay.log第663行279.73秒记录获救者HP1恢复100、armor=0。
双方本地时钟起点不同，不将A／B秒数直接相减。
这是战后救援样本，二层双向战中、三层客机战后仍待本轮推进。

### 伤害审计最终主审与回收

OMP最终报告`build/review-r37-rescue-damage.md` SHA256为
A78E469C9AB60425E1E1C1A6FF511C46E1F6B709FC78F03D5AE4E3575DAE904E。
Task task_212ea54491f2／Dispatch ctx_7cfe9de31685的首次worker_done缺少
Dispatch capability被拒，之后同一Dispatch的报告获accepted succeeded；
主代理检查报告后释放并确认收件。当前run_bbe9f0a26e79回收列表为空，
累计released=5，不再轮询已释放工作者。

最终报告虽修正停放Boss及HP日志说法，但新增推断仍不成立：
enemies=0、enemyShots计数不增加不能排除既存弹丸、陷阱、接触或其它原生危险；
0.5步长掉血不证明存在非战斗HP写入。报告将其写成H2“客观存在”不予采纳，
也不以combat.tsv末行房间索引单独判定它是否属于Boss窗口。
第37轮99次reason=4取消仍只证明累计伤害值变化，缺逐次来源关联证据。

工作者越过“仅报告文件”的范围创建／删除过临时脚本，不能称严格只读。
主代理回收时仍见`build/_r37_bhpc.ps1`（789字节）和
`build/_r37_mail.ps1`（457字节），保留不执行、不删除。
报告关于全部临时文件已清理的说法不作为事实。

## 第三十八轮最终结果：Mainline协作批次PASS

2026-10-06收尾，`build/real-play-20261005-234427-807/result.json`为PASS，
session83449退出码0，不再恢复此会话。A／B最终原生终局宝箱交互、直接联机
结算和正常退出均完成；`fullrun-coverage.json`仍为UNCOVERED、complete=false，
因为83项完整目标不等于本批Mainline验收。冻结总账仍是启动时5项关闭，
当前总账依据本轮证据增至8项关闭、75项开放，不追改冻结输入或旧失败。

### 场景结果

- 双端四项`coop-rescue.tsv`全部PASS：一层主机战后、二层主客各战中、
  三层客机战后。每次施救盾均有enabled／reason=committed disabled配对，
  开关前后HP／armor相同；获救两槽位恢复100血，后续指定倒地前降1。
  二层每位获救者再次命中存活Boss。逐行证据见`task-closure-20261005.md`。
- 一层双向共享双方均PASS：net3/item208，host-to-client；
  net4/item51，client-to-host。原生共享输入、领取收据、发送者库存不增加、
  两端退役均检查。受控水桶ID796031808双端位移2.75／2.625，
  动画／水迹／目标点灭火、干燥对照仍燃烧均PASS；非天然壁炉通行验收。
- 双端五个Boss实际离房及四次电梯均PASS，实际场景依次
  tt_castle、tt5、tt_mines、tt_catacombs、tt_forge。前四层个人台座展示、
  留存、原生交互领取、唯一收据及退役后3秒库存稳定PASS；
  第五层无自然台座仍记UNCOVERED，不补模型或发物品冒充覆盖。
- 双端终局截图已查看，直接结算没有普通Clockhair动画；统计表字节一致，
  主客伤害9405.4124088287354／5932.2890907526016，
  首领伤害5569.2374267578125／4034.8122863769531；
  实际画面对应9405.4／5932.3、5569.2／4034.8。
  倒地均2、救援均2。独立总击杀106／69，房间击杀98／63，差8／6；
  不能因为双端一致就认定统计语义正确，END统计任务继续开放。
- 新关闭LOG1005-06／08和LOG1003-06；旧五项保留。
  两张960×540二层施救截图姓名／进度／提示分离，但改键、其它分辨率、
  边缘／中断及完整竞争条件未覆盖，HUD和输入优先级任务仍开放。

### 身份、进程与存档审计

产品C91660D280153FF007F6DD392BC36A2AEB3FA9EC25E8038318E65509C5D2EAE5，
fixture45200A00EBF436B846BE5C9C22BA92754327FDEAE0A85B2B0F5A8F6CA66D1FDB。
运行后40项运行时输入哈希与冻结一致（后续工作总账编辑单独排除）。
83个稳定任务ID及顺序与启动冻结一致。
`process-finalization.json`四个GAME／CAPTURE全部disposed=true、failures=[]，
auditsReadOnly=true，事后无EtG／EtgmWindowCapture进程。
`formal-files-after.json`五项正式程序／插件／配置全部unchanged=true，
正式插件仍83F034C141E4577B52A075656AFC01F93EA2C7440F3868F4181434F4E935EEF4。

存档审计保留FORMAL_SAVE_MISSING、SAVE_FILE_SET_CHANGED、
FORMAL_SAVE_METADATA_CHANGED：changed=0，missing=8，added=8，
metadataChanged=3；均在Unity Analytics内，目录项计入数量。
无审计读取错误且readOnly=true。用户授权所需变化，不声称原生隔离PASS；
日志旧文字“PASS isolated real play”仅是夹具运行结果，不覆盖隔离审计。

### 体验与未完成边界

`experience-20261006-000726-571/report.md`的进层后非加载区间：

| 角色 | 帧数 | 等效FPS | p95／p99 ms | 最长ms | >50／>100ms |
| --- | --- | --- | --- | --- | --- |
| A | 92289 | 73.19 | 23.70／32.75 | 345.06 | 503／281 |
| B | 101077 | 79.77 | 21.68／35.76 | 319.74 | 816／122 |

GC0与>50ms重叠分别487／503、779／816，仅相关性不证明原因或暂停时长。
应用RTT p50／p95／max分别92／109／406ms、11／13／173ms，
接收年龄max567／364ms、内核待收峰值2996／75157bytes，
预算用尽累计峰值52／266。首连后非连接采样0、发送错误／丢弃峰值0／0，
仍不是完整零丢包证明。B最后心跳领先最终有效计时帧1帧，尾部缺口保留。
两端运行时异常相关行0，Windows故障查询完成；不把累计阶段合计当单帧耗时。

实际图形均OpenGLCore，RX9070XT，OpenGL4.5.0驱动26.6.1.260513，
Unity2017.4.27f1、multithreaded=false。原生整房四角几何检查无遗漏，
不等于像素／弹幕／材质同时一致。仍为本机UDP、glcore／single诊断路径；
不替代Steam／公网、默认D3D11、性能ABBA或不同种子。
下一阶段转向既有Abbey隐藏路线／老国王及剩余全量缺口；
复用本轮协作结果，不为交接重复同一批次，也不停止其它83项要求。
