# #23 队友弹幕跳变与客机敌弹阵列错位

Issue：<http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/23>

## 2026-11-23：本地暂停与新弹时钟

基线`a101ab4f`，候选见[PR1403](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/1403)。本轮只处理0x30敌弹及0x77队友弹的新实体接收：首样本沿本端表现钟播种；已建立映射的后续超前判定同时比较表现钟与按到达时刻推导的播放目标，避免本端hit-stop期间把正常新包当未来时钟异常。Legacy、首样本和显式0x30重定位沿旧路径；源偏移播种期的原始时间跳变仍未覆盖。

按真实Gitea票面保持#23 **0/0（本轮+0）**，未新增或勾验收项。红测分别复现了暂停中新弹墙钟起钟、以及冻结超过250ms后合法续包被拒；修后`tests/test_projectile_motion.ps1`完整31/0，`tests/test_player_shot_delay_step.ps1`31/0，`tests/test_source_offset_estimator.ps1`14/0。整包编译551源、0错误/101警告。独立静态复核未发现时钟初始化副作用；测试使用真实抽取的接收/运动源码，但Unity、Rigidbody、原生显示/命中均为夹具。

本轮没有WINDOW配对。未做实机、Steam或像素验收；g155 WaveBullet仍是源端观察，#33同时间主客机几何与压力未测，#373仍0/22。原负控、长帧及清理失败保持原状；本修复不等于#23或完整Goal收口。

### 本轮输出清理

测试入口已移除其生成的临时源码/可执行文件；下列诊断输出清理未执行：PowerShell清理命令被策略拒绝，拒绝发生在进程创建前，未删除目标且未重试。相关目录没有后续测试消费者，但按规则保留现场并记录为`BLOCKED`：

- `C:\Users\admin\.codex\worktrees\f14b\multiplayer_mod\build\issue23-projectile-clock-red-20261123`
- `C:\Users\admin\.codex\worktrees\f14b\multiplayer_mod\build\issue23-projectile-clock-red-r2-20261123`
- `C:\Users\admin\.codex\worktrees\f14b\multiplayer_mod\build\issue23-projectile-clock-red-r3-20261123`
- `C:\Users\admin\.codex\worktrees\f14b\multiplayer_mod\build\issue23-projectile-motion-all-20261123`
- `C:\Users\admin\.codex\worktrees\f14b\multiplayer_mod\build\issue23-teammate-clock-red-r2-20261123`
- `C:\Users\admin\.codex\worktrees\f14b\multiplayer_mod\build\issue23-teammate-clock-red-r3-20261123`
- `C:\Users\admin\.codex\worktrees\f14b\multiplayer_mod\build\issue23-teammate-clock-red-r4-20261123`
- `C:\Users\admin\AppData\Local\Temp\issue23-shot-pause-anomaly-red-20261123`
- `C:\Users\admin\AppData\Local\Temp\issue23-shot-pause-anomaly-red-r2-20261123`
- `C:\Users\admin\AppData\Local\Temp\etgm-issue23-live-20261123.json`
- `C:\Users\admin\AppData\Local\Temp\etgm-issue23-update-20261123.json`

## 用户反馈与优先级

2026-10-15用户反馈：

> 我发现队友弹幕会闪变（来回跳动或者瞬移），客机视角敌人弹幕不规整
> （和主机侧排列不一样，而且会来回跳动和瞬移）

本项优先于#17后续反射边界审查。完整#4不缩小；
[所有Issue长期实机授权](NATIVE_TEST_AUTHORIZATION.md)继续有效，不再逐轮询问。

用户随后明确：当前重点是弹幕流畅及密集弹幕/高级特效下不卡顿。
#17 为低优先级、暂缓，不因本项结束或旧接续自动恢复。
实机只用于确认问题与症状，不是闯关验收；倒地不否定已取得观察。
需要延长可在夹具增血，罕见场景设计专项脚本，不重复自然闯关碰运气。

## 当前身份

- 本轮同步前基线`889101053b8c2cb65b7c991f4777d05e9be3b387`，新增普通客机副本池化，
  protocol132不变；未更改预算、正式角色、伤害、碰撞或特效。
- g179当前候选：3900416B，SHA256
  `327D4EED873AD13489B1B3B9E79C6E907135D5B7C2E05D0B0ED2A37CF8C5AC42`，
  `local/issue4-20261016-041652853-6b3535e5/EtgMultiplayerMod.dll`。
  同目录构建result SHA256
  `7DAF5EF992353232CD0D8277314CF22022AA53A84FD73BE7C97E2A6C2A353C69`。
- 主协调独立`tools/build_review_candidate.ps1 -RetainCandidate`通过：
  304源/8019148B、63PNG、17真实引用；源码digest
  `69FDC6E349733D488526C5144123F48EEC6A1AC819A59EAF73FFD6D5EC50365F`。
  前/后/最终围栏无漂移，唯一Temp3957964B/4文件已清零，编译进程EXITED；
  候选及manifest作为当前输入保留。已用于g191/g192及g194/g195，与g180等先前诊断同候选，
  不是永久部署或整票通过。
- g137保留为g177改动前对照。正式插件仍为下面记录的`0305E2F2...F696293`。

## g193/g194：队友入口已接入，首次原生停在加载

基线`2d6c27298e7d5c8f68c168480cb184cddc748916`，范围见#23评论1829至1832。
只补此前缺失的`teammate-straight`真实玩家开火入口，产品仍g179，
`RealPlayCombat.cs`、Motion采样器及清理工具均未改动。
Count是输入脉冲数，不是弹数；12回合双方各6次，使用自己的实际起始枪，
经forceFire/forceFireDown/forceFireUp与forceAimPoint输入开火。
复用T00ARENA33、现有Barrier及localPlayerShots/teammateShots，
记录双方实际ID、回合和结束，不造敌弹替身或手写轨迹。
共享world负载不充当玩家负载，独立结果写入teammate-case.json及其帧表。

### 交付与独立核验

zcode原任务`task_47566587697f/ctx_f4425d8e9baa`交付后已结算；
主协调发现瞄准点仅计算未写入玩家，同一终端复用
`task_231697e9a1c0/ctx_7bdd7f64252f`只补这一处，不增加边界矩阵。
最终`tests/RealPlayTeammateProjectileCase.cs:409`应用瞄准，`:423`保留释放，
文件SHA256=`04664C533DEEEAD103B1A6B39DC8A22BFA343C4C33716C40D880DF7F8721034D`。
跟进worker_done succeeded，release=closed_agent_terminal；
原终端`term_a3d306a0-c77e-420a-8ff7-312ac5ec6e0f`确认exited，
两delivery均ack，当前无本轮实现工作者。
任务、原报告及跟进记录保留在`local/issue23-teammate-g193-zcode-20261016/`，
不改写原报告的数量/身份笔误。

主协调独立执行：

- `tests/test_teammate_projectile_case_options.ps1`：29/0；补瞄准后重跑仍29/0。
- `tests/test_projectile_case_arena_options.ps1`：101/0。
- `tests/test_projectile_case_observation.ps1 -Case all -Out build/issue23-teammate-g193-coordinator-observation-20261016`：
  40用例、483检查、0失败，真实Harmony但Unity/native仍为替身。

观察回归6份生成物删除逐项核实，268497到53926B，回执写入后62621B；
result SHA256=`8343CFD5885C2B2265961352ECC3F8B5A54E3CE6E3C2CB442D888F9052BB0376`。
工作者原compile-only回执与DLL一致，旧夹具SHA为`9EA81748...D0523`；
其build目录现存1252033B已核，清理前21814457B仅为工作者回报。
旧options/实例场地红项已记录为HEAD既有失败，本轮不重审、不修成前置；
这些离线检查和编译都不当成原生队友通过。

### g194实跑与失败

```powershell
tests/test_projectile_case.ps1 -Case teammate-straight -Mode Native -Count 12 -Seconds 15 `
  -Measurement Motion -GraphicsThreading default -WaveMode legacy -FixtureArena `
  -ProductPath local/issue4-20261016-041652853-6b3535e5/EtgMultiplayerMod.dll `
  -Out build/issue23-native-g194-teammate-motion-20261016
```

启动前304源逐项长度/SHA核同，产品SHA不变。
08:23:31.184至08:24:21.723，A/B28192/38528均诊断退出0，
外层FAIL_NATIVE/childExit1，原因为FRAME_HEARTBEAT_STALLED B。
本轮真实编译夹具SHA256=`FC7B48CA35BFDE247A6A9ED99CD9E7A7D1450B5283AC7EAFAD69F1648370EBF5`。
`native/B/realplay.log:74`停在WAIT native floor 1；A的`:75`已设置场地flow，
但双方都未进入队友用例测量，未生成teammate-case.json、projectile-case.json、
projectile-case-frames.tsv或projectile-motion.tsv。
没有逐帧样本、有效开火数或帧耗时分位数，不能以缺文件写成已测量零负载，
也没有据此定位队友开火失败。

结束后立即审阅并一次执行现有cleanup工具，native22474124到3419093B；
132删除项均不存在，81保留项逐项长度/SHA核同。
保留两端末段日志、小型stall.dmp、关键夹具输入、源身份及结果/恢复证据。
正式5文件前/后SHA均一致；存档内容changed0，
Analytics缺8条、增0条、元数据3条变化，16089685B恢复备份保留，不称隔离成立。

- case-result SHA256：`162C09C1F08367EE2296F806C2840BFF1BB10C317999A9749A74EDF8E2CD424C`。
- cleanup-plan SHA256：`A9CADA4E775CFECEA760DC7260B5795D7B9DFC80FADE64BB6B25684566BE2072`。
- cleanup-result SHA256：`9D0B43D1E0FA183C4F630EB2D6FFA60EDABCE62960AF431598F56736155386FE`。

不原样重跑g194，也不把加载内部研究扩成新的主任务。
下一次g195仅使用既有single/Motion诊断入口、保持其余输入，
尝试取得缺失的队友轨迹；单线程不能替代默认性能，失败仍原样保留。
未永久部署，#23/#25/Goal开放，#17暂缓。

## g195：普通队友弹单线程诊断

沿用g194的全部输入，只把GraphicsThreading改为single，输出
`build/issue23-native-g195-teammate-single-motion-20261016`。
范围见#23评论1832；nativeDiagnostic=true、defaultPerformanceEligible=false，
不拿此轮代替默认线程、重压力或正式发布验收。
08:29:15.645至08:30:15.032，A/B34796/46476均已退出，外层FAIL_NATIVE/childExit1。
本轮夹具SHA256=`5315E7777B4ED8BDC611F1BFD3DAB45E74CEAA26E9257253E58D1DCAF3E027D2`，
产品仍g179，未永久部署。

### 实际开火、身份与失败

`native/A/realplay.log:110`及`B:118`确认同一T00ARENA33。
A用99/Rusty_Sidearm，B用80/SNS，均为实际SemiAutomatic起始枪，
各6次输入脉冲，0.12秒按住、每回合1.25秒；100血仅夹具，正常伤害碰撞不改。
两端各自记录本地弹和对端弹，完成交换的原始证据在A`:147`至`:150`、
B`:156`至`:159`；不是用共享world计数替代玩家弹数。

| 角色 | 本地实际发弹 | 对端弹观测 | 本地/对端已结束 | 未结束 | 空射手回合 |
| --- | --- | --- | --- | --- | --- |
| A | 6，ID1至6 | 5，ID1至5 | 6/5 | 0/0 | 0 |
| B | 5，ID1至5 | 6，ID1至6 | 5/6 | 0/0 | 1 |

双方实际发出的ID均出现在对端记录中，没有未观测ID，drainObserved/inputRestored=true。
B的第12回合（turn11）未产弹，原始日志`:154`及`:165`明确判红，
`:167`抛出every shooter turn really produced at least one bullet。
A停在teammate-case-complete，不能把其局部OBSERVED_REVIEW_REQUIRED写成整轮通过。
不继续追这一个空回合，不放宽断言，也不为补齐其后的导出重跑整轮。

### 有效轨迹与原始帧

B的Motion实际导出2135行，exportComplete=true、omittedStates=0；
A状态文件仅记录缓冲1791行、exportRows=0、exportComplete=false，
没有A/projectile-motion.tsv，不能把缓冲计数当有效源端逐帧。
主协调使用PowerShell Import-Csv读取B实际TSV，
筛选phase=late、active=1、有限ax/ay，按channel/id/objectId分组并按frame排序。
每发首末位置定义直线正向，相邻位移投影小于-0.0001才计反向；
分位数使用最近秩，原始QPC频率10000000。没有用位置目标px/py冒充实际显示位置ax/ay。

| B端通道 | ID数 | 实际位置数 | 帧号缺口 | 反向步进 | 最大步长 | 最大横向偏差 |
| --- | --- | --- | --- | --- | --- | --- |
| 本地枪弹 | 5 | 261 | 0 | 0 | 0.44700679 | 0.00001113 |
| 队友枪弹 | 6 | 476 | 0 | 0 | 0.38587358 | 0.00001143 |

两通道为不同枪械，不是同一发的主客机误差比较。
队友有62个驻留步，最长连续约0.1333154秒，保留观察、不继续细分起止边界，
也不据未见反向宣称完整流畅。
HandlePlayerShots-before/after按frame/id配对，131组同一既有对象实际位置变化0，
另6组非一对一不纳入；仅说明这份样本内没有该处理器直接改写已有显示位置。

原始projectile-case-frames.tsv的phase=2区间独立复算如下；
玩家峰值取独立teammate-case-frames.tsv，不取worldProjectiles。

| 角色 | phase2帧 | QPC秒 | 本地/队友峰值 | p50 ms | p95 ms | p99 ms | 最大ms | >50ms |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| A | 911 | 15.2043687 | 1/1 | 16.7123 | 19.0365 | 21.3440 | 26.9167 | 0 |
| B | 911 | 15.1994202 | 1/1 | 16.6912 | 18.6910 | 23.0035 | 28.3015 | 0 |

帧表全量1242/1240行，独立玩家表919/920行，drop均0。
这是低负载single/Motion诊断，不是无观察开销的默认性能或#25压力通过。
本轮取得普通队友弹的局部样本，但缺双向逐帧、特殊弹种和相应压力验收。

### 清理与身份

结束后立即用现有cleanup工具准备、审阅并精确SHA一次Apply；
native22520782到3363404B，185删除项均不存在、93保留项长度/SHA逐项核同。
保留唯一B轨迹、双端实际弹ID/帧表、原始失败、关键输入和恢复证据；
计划后新增6938B分析JSON在外层，不改写原生清理回执。
正式5文件前/后及当前SHA均一致；存档内容changed0，
Analytics缺0/增4条、元数据3条变化，16088513B恢复备份保留，不称隔离成立。

| 证据 | SHA256 |
| --- | --- |
| native/B/projectile-motion.tsv | F01E01073AD3C01B4F8E14F8482B964AC2B15AF0E1191B9189AE77733C47552B |
| native/A/teammate-case.json | 5BBFF472765758861DB58F029D08EAA8D421390963FB83266701E5A6EE7D41F2 |
| native/B/teammate-case.json | F88C1C8E40DE467748469F7AB80DFFD95646D5ADCFF280F39656BE8EAB9621F8 |
| native/A/projectile-case-frames.tsv | A14D2AF48A2E18CFBDEA01636AE07567A93910BDE8BD4421B3FD159AECFB239E |
| native/B/projectile-case-frames.tsv | 577B9ADA9DB7881281263D74CE73AA70AB9C09F64732028B09A04D14B04A6EDF |
| teammate-analysis.json | 29643ECC75668201318D181274A1A15FA957341EF33B4D82B0525A36FDEA7E74 |
| case-result.json | 28F2B0D2C5B858E68D5B8D4403380916D1AB794A4EE1B544B2F036F0E3732B61 |
| cleanup-plan.json | 64BFCAAE226EAB1CE8A952F76429E93ACED3B078348B7F90145E043344FE9741 |
| cleanup-result.json | 7C46B86C0DA002C3E51816DE23AF0CAFE6FCAF621A3DD3B0EFB1DD6B06156796 |

普通队友基础入口已存在，不继续打磨空回合、A导出或起止边界；
下一步从当前Gitea选取尚无专项能力的高级弹种，#25已有长帧也保持开放。
没有新增原版实例通过数，#23/#25/Goal开放，#17暂缓。

## g192：同场地默认线程圆环轨迹

基线`ceee87c870872c8092657f1d961a359a5f640e16`，#25范围评论1821。
304源SHA/长度与数量启动前逐项核同，产品仍g179，没有实现工作者或产品改动。
本轮只补同场地轨迹，不深挖g191单目标、旧摘要字段或加载驱动。

```powershell
tests/test_projectile_case.ps1 -Case enemy-ring -Mode Native -Count 512 -Seconds 15 `
  -Measurement Motion -GraphicsThreading default -WaveMode script-overlap -FixtureArena `
  -ProductPath local/issue4-20261016-041652853-6b3535e5/EtgMultiplayerMod.dll `
  -Out build/issue25-native-g192-default-arena-motion-20261016
tests/analyze_projectile_ring.ps1 `
  -Run build/issue25-native-g192-default-arena-motion-20261016/native `
  -OutputPath build/issue25-native-g192-default-arena-motion-20261016/native/ring-analysis.json
```

07:25:47.205至07:26:45.514，A/B46964/30784已退出，childExit0；
内层PASS、外层NATIVE_OBSERVED_REVIEW_REQUIRED，不是流畅或整票通过。
本轮真实夹具SHA256=`07A7B923713EC755405D695BDD8C6EB2B211DC8BB48EA451910D6B9407336480`。
原生result为default/native/product、60FPS，Motion=true、Allocation=false。
100血仅夹具，正常伤害/碰撞不改，未永久部署。

### 实际负载与抽样几何

原始目录均为上述输出的`native/`：
`A/realplay.log:108`和`B/realplay.log:116`核同真实T00ARENA33身份；
`A:123`至`:127`五波各512发，真实tick1/91/180/270/360，累计2560。
`A:128`四次实际重叠、峰3波，tick861覆盖540生命周期；
双方`:129`及`:137`记录完成交换闭合，`:136`确认排空。

两端Motion均完整导出100000行后row-limit停止，每阶段最多24状态；
omittedStates A/B=763980/1982504，不能外推完整圆环或全时段。
既有分析器不改动，SHA256=`B6CDF6742AFD1B8C1A6E3C392A991CFA27C636CEBB028AAFD88C73F42395A6AB`。
按A/source_created识别2560目标，302源圆环帧，中心约(31.0000084,46.0000134)，
源半径中位2.799957676；A确认69个圆环ID，B实际覆盖其中23个。

| 角色 | 位置数 | 半径误差p95 | 最大半径误差 | 邻接对数 | 间距误差p95 | 反向步进 | 偏大步进 | 最大步长 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| A | 6946 | 0.00001981 | 0.00002370 | 6644 | 0.00000828 | 0 | 0 | 0.13999710 |
| B | 3082 | 0.00040385 | 0.00120665 | 2948 | 0.00001057 | 0 | 23 | 0.18663902 |

仅为源确认ID的部分几何诊断，不是同时间全阵列或跨机器时钟验收。
保留23次偏大步进，不逐个追加调查、边界或退回条件；主路径已有足够证据继续补缺失能力。

### 原始帧与创建延迟

沿用g191原始TSV/phase2/QPC与最近秩口径，未改写旧摘要秒数字段。

| 角色 | phase2帧 | QPC秒 | 峰弹数 | p50 ms | p95 ms | p99 ms | 最大ms | >50ms | >100ms |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| A | 890 | 15.0491790 | 1535 | 16.5701 | 21.8511 | 42.5473 | 159.3773 | 6 | 2 |
| B | 902 | 15.0489417 | 1454 | 16.6875 | 19.5774 | 23.6189 | 76.7069 | 2 | 0 |

全表1222/1233帧，phase2帧1295至2184/785至1686，帧号/QPC gap0、drop0。
2560目标均收包，2559创建；同端首个snapshot_received到replica_created的2559组：
p50=20.42、p95=251.53、p99=267.63、max=268.78ms，负值0。ID386未创建如实保留。
Motion有观察开销，不当g191无Motion性能对照；长帧未解决，也没有队友轨迹样本。

| 原始/派生证据 | SHA256 |
| --- | --- |
| A/projectile-motion.tsv | 5A231EDF949AE93004ED5D0AFA8D480DD4F12E01814AA8B6777A4494C18483EE |
| B/projectile-motion.tsv | 5CCF94CC77061E142245696B2DF32C2CF9173EB83DA83E4B2826F4E773ED7986 |
| A/projectile-case-frames.tsv | 7B6A2709D25B01B999620D5879841CE0DA52CF0011030A2315990234F0277750 |
| B/projectile-case-frames.tsv | F080B0348D76EF2610CAF7B292E1C8D5C7A5B46C65D5C05A24DEC9924CA04F54 |
| A/projectile-case-events.tsv | BD2E59A4E58D7B8281F06F35FB28F3CDF1D576FB28919D88561D247BB3096342 |
| B/projectile-case-events.tsv | C31FA9B1A2A6E23A4224E6E8A9F36F0C2DAA29FD6E5D11681A169031C48C659D |
| ring-analysis.json | A88AFDDFB6DB7A0967FA9293BB2E9C6597E5122310DA6A6F18A096426AD672F2 |

### 即时清理与后续

原生结束后先运行`cleanup_projectile_case.ps1 -Run <native>`生成计划，
核绝对范围、无活跃进程、分析器所需输入均保留，再用该计划精确SHA一次Apply。
native73929519到54903124B，163删除项均不存在、94保留项长度/SHA逐项核同。
随后只新增4080B的ring-analysis.json；清理回执不追改。
保留双端轨迹/帧表/生命周期/场地日志、关键夹具输入、配置与恢复证据；
已退役重复运行副本、缓存和临时完成收据，完成交换原始日志仍在。

正式5文件前/后及当前SHA均一致；存档内容changed0，
Analytics缺8/增8条（含目录）及元数据3条变化，16089685B必要恢复备份保留。
不称隔离成立，不恢复已退役隔离研究，不删除正式存档，不重试旧BLOCKED。

- case-result SHA256：`F5B130E66825334B145FB844D6FD6B981922A4D99C5AF35C6E8EFCC5FC229030`。
- cleanup-plan SHA256：`04B3FBB108FD3B15D2EC0A1E971D4F0FAE2864527C44B788ECC447C16ABA5C67`。
- cleanup-result SHA256：`077AAC358003BDE6F4AA0579ACB0C554656A519F751DF4812422F6C537F5D447`。

下一步补可重复的队友弹幕实机主路径，复用真实玩家发射与既有Motion队友通道；
需要独立驱动时交zcode，不改采样器、不以敌弹世界通道替代玩家弹。
本轮未派新工作者，未增加原版实例资源/原生/压力/完成计数，#23/#25/Goal开放、#17暂缓。

## g190/g191：确定性场地接线与默认性能样本

本轮基线`e18292f570a14290468b12aa619924119e628f52`，产品仍为上述g179。
防钻牛角尖原话已保存在AGENTS及两份current，不再重复确认或追g189驱动内部。
g189自然层加载失败原样保留；本次补的是#25到已有确定性场地的入口，不是修复自然层。
范围与启动命令见#25评论1812、1813。

### g190独立核验及结算

wrapper新增默认关闭、仅enemy-ring/Native的`-FixtureArena`，经runner的
`-ProjectileCaseArena`和实际argv接到既有ProjectileInstanceArena。
实例与用例分别准入，保留#33/#36原入口；实际用例房间经已有Validate判定，
两端结果分别记录requested、validated、identity及roomName，外层读回核对。
没有复制场地、改产品、减负载、改图形线程或削弱正常伤害碰撞。

主协调独立运行：

- `tests/test_projectile_case_arena_options.ps1`：92检查/0失败；真实参数、门和计划方法
  在内存执行，静态接线检查另列，不把字符串或负控计数当原生证据。
  原始输出`build/issue25-arena-g190-options-coordinator-20261016.log`。
- `tests/test_bashellisk_side_wave_native_options.ps1`：216/0，原始输出
  `build/issue25-arena-g190-instance-options-coordinator-20261016.log`。
- `tests/test_projectile_case_observation.ps1 -Out
  build/issue25-arena-g190-observation-coordinator-20261016`：40用例、483检查、0失败，
  真实Harmony执行、Unity/native为false；结果SHA256
  `43DAB19C37AEC16B4F5300585FB097DE9CE59D83AE2F08E8DFF3DE99E7BCA167`。
  6个生成物214519B即时删除并核无，268445到53926B为回执写入前口径；
  输入身份、抽取跨度、编译/测试日志和最终结果保留。

| 交付输入 | SHA256 |
| --- | --- |
| tests/test_projectile_case.ps1 | 92030A45D7EEF931CFD66CDD0C6AA41EB978D50BA31B2EE56EC030733562C54F |
| tests/run_real_play_probe.ps1 | 455EB98136B9B354D0D211DFFCE1BAE84933BBD8BBCB37C7443B6FCF3A80A3AC |
| tests/RealPlayProbe.cs | 52E61BD99FB32B05E2A44992836B8B0BEFD3DF34AF8EECB94ED011C40569649E |
| tests/RealPlayProjectileCases.cs | 60968898D67CEEC911646B559A09A10998C50F86BD05EE0A3074684C8F5A2C4B |
| tests/RealPlayProjectileInstanceArena.cs | D1BA1285820297542196A2A42A03B6811C8682F4AC954688A5BDE912934787D6 |
| tests/test_projectile_case_arena_options.ps1 | 029B112B7FC986CDFCA120A0AF36DA006C359C172257E5E04136BC5B36E90F27 |

六输入在独立回归后及原生启动前均核同，Probe原有混合换行保留。
工作者自报#33合同118检查/2失败；主协调只读独立比较HEAD与当前，证实
`runner-arena-wrong-instance-rejected`的单实例旧文本均不存在，
`runner-arena-argument-gated`的旧位置关系均为false，保留既有失败，不追加修票。
工作者compile-only使用`build/EtgMultiplayerMod.dll`，不是当前g179；
不接受其夹具hash为本轮候选验证，当前候选由g191真实runner重新编译验证。

`task_26255983ada6/ctx_bc48b5538a64`已worker_done；
主协调接受接线后release=`closed_agent_terminal`，原终端
`term_5fb0b007-c2a3-4b19-823b-abf79f3dd80a`确认exited/operator_close，
delivery_4ad9db718e4b已ack，reclaimable为空，不重新派发。
报告`local/issue25-arena-g190-zcode-20261016/report.md`，
SHA256=`C38655679370DC98E507EC2CEFE722049CCCD9DFC45784A8443030E7DD15E3BF`。

工作者多次直接Bash业务命令、在任务目录外生成build输出的偏差保留，不因绿色抹去。
主协调已核其五个build目录当前不存在，但删除前容量仅有工作者回报，不冒充独立测量。
local任务目录31文件292745B保留，用于交付、旧失败与混合换行核对；
报告中的“T00ARENA32”为笔误，实际源码/实机均为T00ARENA33。
报告所称scratch脚本“可随时prune”不成立：`.ps1`/`.bin`不在schema3执行范围，
本轮未删local、不补来源或改扩展名绕过；旧BLOCKED未重试。

### g191原生主路径

```powershell
tests/test_projectile_case.ps1 -Case enemy-ring -Mode Native -Count 512 -Seconds 15 `
  -Measurement Performance -GraphicsThreading default -WaveMode script-overlap -FixtureArena `
  -ProductPath local/issue4-20261016-041652853-6b3535e5/EtgMultiplayerMod.dll `
  -Out build/issue25-native-g191-default-arena-performance-20261016
```

07:04:55.238至07:05:53.930；A/B40268/22764已退出，childExit0，内层PASS、
外层NATIVE_OBSERVED_REVIEW_REQUIRED。304份产品源及候选SHA启动前逐项核同；
本轮真实夹具SHA256=`61E54155ECB15443521A0D4DC2B8E697F1618FCBC032AC96AE3ECF8A82F74F19`。
原生result确认default/native图形、product时钟、60FPS，Motion/Allocation均false。
100血仅夹具，正常伤害/碰撞保留，不是正常难度验收或永久部署。

`native/A/realplay.log:107`和`B/realplay.log:115`均记录实际T00ARENA33、
GUID `etgm-arena33-g138-77c98dcc6f820dcc`、roomId1900348985、40x30、
room/prototype索引0、identity=1，外层两端读回一致。
`A:122`至`:126`逐波记录512发，tick1/90/180/270/360，总2560；
`:127`记录四次实际重叠、峰3波、原生tick863覆盖540生命周期。
`A:128`与`B:128`记录完成收据发送/观察，两端`:136`确认交换闭合并排空。
客机不发源弹，故其waveCount=0不当缺五波；负载由A源与B实际副本分别证明。

### 原始帧及创建复算

直接解析两端`projectile-case-frames.tsv`，取`phase=2`，
以`(最后endTick-最初startTick)/10000000`算时长；
分位数使用排序后`ceil(p*n)-1`最近秩，不沿用摘要秒数或不同分位口径。

| 角色 | phase2帧 | QPC秒 | 峰弹数 | p50 ms | p95 ms | p99 ms | 最大ms | >50ms | >100ms |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| A | 900 | 15.0486114 | 1536 | 16.6102 | 20.2121 | 40.8897 | 77.4805 | 6 | 0 |
| B | 902 | 15.0482658 | 1262 | 16.6628 | 19.4886 | 23.6206 | 73.9394 | 1 | 0 |

全表1232/1237行；phase2帧1269至2168/788至1689，QPC与帧号连续gap0，
frameObservationDrops均0。原摘要A p99=43.7154ms及phase2Seconds等字段保留原样，
不据此把观察时长写成20秒，也不为摘要偏差再扩展采样器任务。

按A端`source_created`筛2560个目标，再用B端同ID的`snapshot_received`及
`replica_created`复算：2560目标均收到、2559目标创建，ID386未创建。
匹配2559组同端时间差，p50=37.04、p95=119.77、p99=133.05、最大135.49ms，
负时间差0；另一个非目标副本不计入目标创建数。
本轮只有Performance与生命周期事件，没有Motion逐帧几何或队友轨迹；
不追ID386下一层，不称全部阵列一致、无卡顿或整票通过。

| 原始证据 | SHA256 |
| --- | --- |
| native/A/projectile-case-frames.tsv | B995B67FE4C490B730430059523B93FA450E44C4DF6A479A1B4907DEC47A4D6B |
| native/B/projectile-case-frames.tsv | 555034A17271B4E0A158C43480425889774BD4BBF34DD41D6BFCFA5613593EA8 |
| native/A/projectile-case-events.tsv | BF3182D96F23E6C220346C5C3D14E71ECFF2D1D906FB9DFCE6D06A4995DF1DC6 |
| native/B/projectile-case-events.tsv | E3C91B889B70EE0D9B2F854640C60060DA6E6BB3C5E77A2A93A4303E694CCB19 |

### g191即时清理与后续

native22521437到3493694B，163项19027743B一次删除；
90保留项长度/SHA逐项核同，删除目标均不存在。
保留帧/事件、实际场地与运行日志、关键夹具输入、配置及恢复证据；
临时完成收据与重复运行输入已退役，完成交换原始日志仍在。
正式5文件运行前/后及当前SHA均一致；存档changed0/missing0、
Analytics新增8条（含目录）及元数据3条变化，16088513B必要恢复备份保留，
不称隔离成立，不自动恢复或删除正式存档。

- case-result SHA256：`35C688D8EDCA476F6DB4DA8D5D0530AE8CF8317552A78628B2414A14F4DF4DC5`。
- cleanup-plan SHA256：`2949A679C29B6505F7146DA33FF6C029C3A13289A3CA7D8B0BAC35F16AED6CD2`。
- cleanup-result SHA256：`0E5BF945CCA8339F1171EEF3F659215B7B07D1C5481CD99F49AD4D6A4C0A1D63`。

接线与默认线程重压力采样入口已成立；长帧仍存在，#23/#25及Goal开放。
下一步用已存在的同场地default/Motion入口补双方轨迹，不再打磨场地或加载内部。
未启动下一轮、未增加原版具名实例的资源/原生/压力/完成计数，#17继续暂缓。

## g186至g189：正常选择器结算与默认性能加载失败

本轮基线`234be5be67d722632fefe9b3658afa043cf4301a`，产品仍为上述g179；
启动g189前304份源SHA及数量独立核同，未改产品、未永久部署。
防钻牛角尖原话继续保存在AGENTS及两份current，不因局部失败恢复旧扩展清单。

### g186/g187已结算

普通红霰弹绑定`BulletShotgunMan/128db2f0781141bcb505d8f00f9e4d47`及实际顶层
ShootGunBehavior，不把共用脚本的Pirate/Titan当本实例。原版发出默认Bullet，
两处判断不再要求嵌套类；只改夹具及聚焦回归，没有改产品。
主协调独立`test_red_shotgun_selector.ps1`为19项检查、6用例、1 fail-first、0失败，
现有`test_red_shotgun_spread_options.ps1`为60/0，六输入SHA前后稳定。
结果`build/issue36-selector-g187-coordinator-20261016/result.json`，
SHA256 `8214F725023A73D702195481B692C3833FEC689DD903826BF12D7EF237AE01C8`；
受检TEMP根的六生成文件已删，临时文件数0。这不是原生/性能通过。

| 最终实现输入 | SHA256 |
| --- | --- |
| tests/RealPlayRedShotgunInstance.cs | AAFB61FEFECB04EE13FE4D61CD572E1E396A3BBF3FA19EFE17D8A476C2AC1218 |
| tests/RedShotgunSelectorTests.cs | 6F49343011AE851AACA63CB67DF44A551393F1F407EB494A70DEAD11D27E2264 |
| tests/test_red_shotgun_selector.ps1 | D02890BF348E7D7994F190F7CF97251CA957626F365F14A5FCE4E3B06F698201 |

g186 `task_7e44132688a8/ctx_da1c5efc6a07`和g187
`task_1dd872fb0ae2/ctx_0672c6fe2e9a`已结算。原终端
`term_b07841e4-f215-408c-8c83-19dde9ea3c47`已release=closed_agent_terminal，
wait确认exited/operator_close；delivery_17ebef03cae0和delivery_a0946b3ff996均ack。
当前无本轮工作者，不追加边界审查。g187首轮清理字符串拼接失败的原BLOCKED回执保留。

另四个已结束离线目录的20份重复源94702B删除，在CreateProcess阶段被
`rejected: blocked by policy`拒绝，未执行、未换Shell或删除方式重试。
独立回查28文件99289B不变、20目标SHA均核同；保留8份结果/身份/失败记录4587B。
计划`build/issue36-selector-g186-g187-cleanup-20261016.json`，SHA256
`0BBD400A1BA233F8D1EE51148F5117D145D1DC6AA4C294301359806156011330`；
同名前缀的`cleanup-result-20261016.json`明确是主协调接续及只读回查记录，不冒充子进程输出。

### g188真实五发观察失败

命令`tests/test_red_shotgun_spread_native.ps1 -Instance red-shotgun-spread
-Measurement Motion -Seconds 15 -GraphicsThreading default -WaveMode legacy
-ProductPath <g179> -Out build/issue36-native-g188-default-20261016`。
06:09:05.666至06:09:48.596，真实Probe编译及A/B33068/14452启动成功，均已退出。
fixture SHA256=`3E46E5E78EF152EA19CE4598FA01079C6519B4830654E724C1DA94CD4DD2ADDF`；
冻结实例输入SHA256=`D3035BF5C2FC5E0D69BCAA6D049D1CE612646A57657F5F65A3A9C36774332557`。
当前用例后来补失败回执，不改写本冻结输入或g187回归身份。

`native/A/realplay.log:107`、`B/realplay.log:115`记录上述name/GUID及
`source=AttackBehaviors[0].BulletScript`，A`:108`记录真实actor/bank生成。
A`:126`仍为`every volley produced exactly 5 native bullets total=0 expected=5`，
B无副本，完成交换失败`B:1/1-draining`；FAIL_NATIVE/childExit1。
A`:118`在30.19秒开始，`:121`/`:122`在30.24秒已有schedule-end/完成收据，
observed-seconds=0.010。请求15秒不是有效观察15秒，也未确定未发射还是未捕获。
先放下这个入口的下一层，不继续追加边界或新派单。

native21934815到2936166B，160项18998649B已一次清理，94保留项长度/SHA核同。
计划SHA256=`F5F810CFD01284C875567468518396EC01B8A435D8CEAF4E7DAC1DEC8B284476`；
case-result SHA256=`51BEDAE890A0FA54141D9467F4B8970EC963FBBC89DB0E31998A08B73131156D`；
cleanup-result SHA256=`385ABC92C723D27DBE76D7BEF854E9016E8E84792340F78C17140924621F1451`。
保留62016B冻结RedShotgun源、两份red-shotgun-load-complete收据及最小失败证据；
正式5文件前后与当前SHA不变。Analytics缺4/增8/元数据3、changed0，
16089099B恢复备份保留，不称隔离成立。

### g189默认性能入口仍未进入负载

命令`tests/test_projectile_case.ps1 -Case enemy-ring -Mode Native -Count 512
-Seconds 15 -Measurement Performance -GraphicsThreading default -WaveMode script-overlap
-ProductPath <g179> -Out build/issue25-native-g189-default-performance-20261016`。
范围已写#25评论1798；06:18:59.296至06:19:47.637，A/B22636/25044均已退出。
fixture SHA256=`0540D3935D5F3403B72EF0A837E4D0988E13F06158E153649A7DC83DF89F08F7`；
原生回执确认default/native图形、product时钟、Motion/Allocation均false。

`native/A/realplay.log:70`、`B/realplay.log:70`均停在WAIT native floor 1；
A`:71`/`:72`随后有生成673对象和FLOOR_INTRO，外层仍因
`FRAME_HEARTBEAT_STALLED B`失败，childExit1。
A/B frame-times.tsv各只有55B表头、数据0行，没有projectile-case.json或专项帧表。
未进入phase2，没有实际512乘5波负载、QPC时长或帧耗时分位数，不作性能对照或通过。
不是旧g176的候选，亦未证明两轮根因相同；不原样重跑、不切single凑通过。

native22395011到3417367B，131项18977644B已一次清理，79保留项长度/SHA核同。
计划SHA256=`4965E320D74BE494B26C601F7DC2EE3E7DF065C0CFDFC637D03B7D7B77631937`；
case-result SHA256=`FB90933CC6D557E0010AED0CE976F3A3165A337BE446A0E0A120A75206FA2B96`；
cleanup-result SHA256=`E4440FD984CADD278E6785D66E0F356BD8DB3949AC8A569C9F3D72D5CA505446`。
保留双端加载日志、stall-threads.tsv及730184/663332B小型stall.dmp、必要输入/恢复证据。
正式5文件前后与当前SHA不变；Analytics缺8/增0/元数据3、changed0，
16089685B恢复备份保留，不称隔离成立。两轮清理均未删目录、local或正式文件。

当前基础缺口是默认线程加载主路径阻塞性能采样；下一步基于g189现有证据选择
能改变结果的修复交zcode，不再细分g183的23次步进，不扩展#36入口或#17。
#23/#25/#36与Goal开放，不增加原版实例的资源、原生、压力或完成数。

## g137及此前身份（保留检查点）

- 当前g158起接续基线：`6bbe0fe19fdf7591a5a5d013591a099091f5aed1`，已包含
  接收和四处空态分配优化。本阶段只改专项测试/观察器及记录，protocol132不变；
  V47/protocol131历史证据不改写。
- 当前303源、63PNG、17引用全量编译通过；源码集合digest
  `52A8B3BAFED1D6AB7329A824D54E7D94A7247FE56E26480222486D96D362CB26`，8009227B。
- g137活跃私有候选：3898880B，
  `10C46F061C14C4F5512A9A2CDF08C087CA86618F2AE8AC515E8CA129D4C10ACF`；
  `local/issue4-20261015-142001018-f89dd048/EtgMultiplayerMod.dll`。
  同目录构建result SHA256
  `09A4F689D41BA8417D4556108FCCC48C0A79D8EB1EC26D94AE3452F2AE4126EF`。
  383项源码/资源/引用及入口、工具、runner、编译器、PS共388项独立核同；
  前/后/最终围栏一致，源码集合未变，相对g128仅四份产品源不同。
  compiler/wrapper均0，子进程EXITED/drained，唯一Temp3956319B已清零。
  候选和必要身份4339360B保留；已用于g143/g144/g149/g151/g155/g161，未永久部署。
- g134实机仍绑定g128对照候选：
  `17C1DEC638214844864BC3802562F69288477C3D49EF1EC79D7337C68F65FDCE`；
  `local/issue4-20261015-131127089-d83a8418/EtgMultiplayerMod.dll`。
  源码8008997B/digest `D5F33640B572879F3DD4EDA2EFA26B4B5E49972D26EE993FC52375F8C35F585B`，
  构建result SHA256 `931BCCB08E06772D604D5E27B22E48B864CBBE4D331E8E2EAE9DD917FB2CED78`。
  不将g134或g123等旧结果覆盖成g137结果。
- 正式插件仍为
  `0305E2F29D0D5BC2D56F48C287A15E9AF8AE3047823432C82F38023DBF696293`；
  本轮未永久部署候选，原始用户观察尚未绑定到某份DLL。

## g184/g185：阵列分析结算与红霰弹选择器缺口

同步基线`7043c4f0d03ea8ae242680f06fa3cda895b89614`，产品仍g179，
SHA256 `327D4EED873AD13489B1B3B9E79C6E907135D5B7C2E05D0B0ED2A37CF8C5AC42`。
本段只接受分析器修复及原生失败位置，不增加原版实例的原生/压力/完成数。

### g184主协调独立验收

`tests/analyze_projectile_ring.ps1`现在先按A端事件表的source_created筛目标，
同帧收齐后按真实wave/ordinal配相邻弹，保留原阈值与部分采样边界。
主协调命令`tests/analyze_projectile_ring.ps1 -SelfTest`输出
`RING-ANALYZER self-test=10/0`；随后以原g183/native为Run、全新
`native/ring-review.json`为OutputPath，成功而未改动原始轨迹。
脚本SHA256=`B6CDF6742AFD1B8C1A6E3C392A991CFA27C636CEBB028AAFD88C73F42395A6AB`，
结果SHA256=`30EDA25DD060370CFA2239BE5D69F7BC1FEB2C0A7D59BB26DAC6B395FE877DDA`。

源事件2560目标、305有效圆帧、69源端确认ID；圆心
`174.99999641741343/20.99997273112322`，半径中位`2.8000763257370394`。

| 部分轨迹指标 | A | B |
| --- | --- | --- |
| 目标ID / 位置行 | 69 / 7015 | 23 / 3105 |
| 相邻对 | 6710 | 2970 |
| 半径误差p95 / 最大 | 0.00004880 / 0.00006561 | 0.00036721 / 0.00159543 |
| 相邻间距误差p95 | 0.00006453 | 0.00005465 |
| 反向步 / 偏大步 | 0 / 0 | 0 / 23 |
| 最大位移步长 | 0.14004355 | 0.27343598 |

B的23次偏大步集中于frame1164，约13.4ms内移动0.2734单位。
这不是整环、同步同时间相位、队友或默认性能通过；不修改阈值掩盖残余跳变。
两端仍为每阶段前24状态、100000行截断。新结果为清理后的必要派生输入，
不把它计入或重写g183旧清理回执。

`task_ce83407d60b3/ctx_dd8ee80c64a0`已worker_done并结算，
release=closed_agent_terminal，原终端`term_fd51287f-2b02-473b-8585-2846c703865a`
经wait确认为exited/operator_close，delivery_1005db5b2ba3已ack。
工作者误写根目录report.md，主协调核SHA后原样移回
`local/issue25-ring-g184-zcode-20261016/report.md`，SHA256
`92284BA2433880791E09D6AC53B3D0C4D58E6280C0843B7B6683CEE317774A50`。
早期直接Bash及末尾Bash调用偏差不抹去，不声称全程合规。
工作者自报复制输入52727324B后清除；当前独立盘点其build目录仅保留
`native/analysis-ring.json`4070B、六份副本已不在，不将自报清理前占用当独立实测。

### g185真实失败与即时清理

命令`tests/test_red_shotgun_spread_native.ps1 -Instance red-shotgun-spread
-Measurement Motion -Seconds 15 -GraphicsThreading default -WaveMode legacy
-ProductPath <当前g179> -Out build/issue36-native-g185-default-20261016`。
2026-10-16 05:32:17至05:32:55，A/B36288/44136均退出；
wrapper/native均失败、childExit1、实例输入身份相符。
`native/A/realplay.log:106`及`B/realplay.log:114`已记录场地身份成立，
两端随后`:107`/`:115`报
`original BulletShotgunManRedBasicAttack1 selector/dry run unavailable:
no EnemyDatabase prefab configures the original selector`。
未发出目标五发，未进入有效运动/压力测量；不回去重做加载或场地。

主协调审清理计划后保留冻结`inputs/RealPlayRedShotgunInstance.cs`58094B，
SHA256 `FA28ADC34092FEC1451DE96F1F7B7051A18B2DAE5A8FB1AA70888FD9F0E8DBF8`。
调用既有`tests/cleanup_projectile_case.ps1 -Run <g185/native> -Apply
-ApprovePlanSha256 E4A6FE8CFABC824AE7E34DD3B7E2FF64B4688F78FD098E771238B217DA8C34D9`；
240文件21619546B到92文件2666455B，148项18953091B已删。
全部删除项不存在，92保留项长度/SHA核同，无EtG进程；没有删目录或local。
保留最小失败日志、源码与输入身份、角色配置/存档和恢复审计，
删除生成运行程序集、重复输入与缓存，不降低验收。

case-result SHA256=`485257BD4F148D62A755A37F660EA73478FBFB5C03C855D5FBC25D42E8DD93FB`，
cleanup-result SHA256=`DE6E9460256BD2500456202D195DF947293AB43F2EE9DA542AC402E53C794CE3`。
正式5文件前后及当前SHA均核同；Analytics缺8/增4/元数据3，changed为空。
16089685B恢复备份保留用于该实际差异的恢复/审计，不称隔离成立或永久部署。

### g186接续范围

以下为派单及g187接续时记录；两任务现已完成独立回归、结算和释放，见上节，
不按下段重新派发、等待或恢复文件所有权。

zcode `task_7e44132688a8/ctx_da1c5efc6a07`，
终端`term_b07841e4-f215-408c-8c83-19dde9ea3c47`，已实际读源与CodeGraph。
任务书`local/issue36-selector-g186-zcode-20261016/task.md`，SHA256
`4A8BFD2D07F14D59CE2F0FC98D45146E3BD1F7D2668DC3C86F68265277A8FC3E`。
只拥有RedShotgun选择器及新聚焦回归，补正常Prefab配置入口；
主协调独占游戏、文档、Issue与清理，不在工作者改输入时运行原生。
早期直接Bash已发msg_fab5edb0b5be纠正。
g186后续已worker_done，修改后源SHA256
`3DC5AD2587459BE06406E10A1A37C7C62EC5C74A095DDEB1DD4F53CC037C132B`；
新增回归自报16项/0失败及42源/18引用编译门，主协调未独立运行旧的未受检递归清理，
不将自报提升为通过。普通红霰弹资源为BulletShotgunMan、
`128db2f0781141bcb505d8f00f9e4d47`，直接配置ShootGunBehavior；
选择器修复保留，实际原生确认仍待运行。
此前msg_5e865324b580/26fa88a4879d要求的默认Bullet正常检查及TEMP删除校验未落实。
两处DeclaringType检查会拒绝原版Top实际产生的默认Bullet，故不启动必败原生。
同一终端已复用给g187 `task_1dd872fb0ae2/ctx_0672c6fe2e9a`，只收束这两项，
任务书`local/issue36-default-bullet-g187-zcode-20261016/task.md`，
SHA256 `C7BFD2FBA0F2EA0DA5E16BE8F0568769347A39939BA81D7B166B14033A89A613`。
g186原报告不改写，delivery_17ebef03cae0已ack；没有额外创建终端。
不新增任意嵌套/链式矩阵，不把边界细节升级成任务，#17继续暂缓。

## g182/g183：缓冲采样交付与原生对照

### g182交付与结算

同步基线`0c25a627e095864762acdfc799fc84e23ca01fdc`上仅改三个测试文件：
`tests/RealPlayProjectileMotion.cs`、`tests/ProjectileMotionTraceTests.cs`、
`tests/test_projectile_motion_trace.ps1`。启用Motion时预分配100000行数值快照，
在现有结束路径导出；41列固定合同、每阶段24状态、90秒限制保持。
超过24状态时按集合Count计遗漏并停止枚举，不改产品或测试负载。

主协调独立命令`tests/test_projectile_motion_trace.ps1 -Out
build/issue25-motion-buffer-g182-coordinator-20261016-r1`：
188检查/0失败、9输入不变；结果SHA256
`4FE9CC9F981C71AA02975211EB3003E1E5CE92F48E04D5095197A54387E86F59`。
12份必要结果34201B保留，无生成程序集/临时源；本次继续前九项输入再次核同。
Motion源SHA256为`DD793FC3BF627DBD2256DDE169A5AE109D87594548DF1C657C7AC2ED0B0AEDDD`，
fixture为`59841DEF7A0516DE40462A6B7C652C29262A760DF6DEB471DCF4934AAD75ECCB`，
runner为`A7A6B273809CDF9C95EDA97017ADE340108C5AA22416401856BD286B2B6073A0`。
工作者独立编译脚本只取Roslyn diagnostics；真正probe编译由g183原生runner完成。

g182 `task_949441992902 / ctx_8131392469f0`已worker_done并结算，
release=`closed_agent_terminal`；原终端`term_3603df63-03a8-4d13-9a0a-e70d10b4cc4c`
确认为exited，`delivery_306c44f85d6c`已ack。本次Orca回读仍为completed/released/exited。
工作者早期rm删除`*-zcode-1`、`*-zcode-compile1`及三个local诊断脚本，
原始失败已丢失、不补造；报告中“自建local脚本无需prune”的解释不接受。
不因这一记录继续扩展采样器边界审查。

### g183原生结果

命令`tests/test_projectile_case.ps1 -Case enemy-ring -Mode Native -Count 512
-Seconds 15 -Measurement Motion -GraphicsThreading single -WaveMode script-overlap`，
指定当前g179 ProductPath，输出`build/issue25-native-g183-single-motion-buffered-20261016`。
2026-10-16 05:07:40至05:08:43，A/B进程42300/11524均退出，childExit0，
native PASS、外层NATIVE_OBSERVED_REVIEW_REQUIRED。100HP只在夹具，
未改正常伤害、碰撞、视觉或产品预算，未永久部署。

两端各100000行、failed=false、exportRows=100000、exportComplete=true、stop=row-limit。
A端`native/A/realplay.log:117`至121记录五波原生tick0/90/180/270/361；
`:122`记录四次实际重叠及排空，`:123`记录完成发送，双端完成收据保留。
主协调按原始事件的source_created/snapshot_received/replica_created复算：
目标2559/2560创建，ID404在源端1510创建、1511原生销毁，寿命65.94ms；
客机收到删除而未创建。另有非目标ID19，不能把总createdIds=2560当目标全部创建。

| 口径 | g180旧采样 | g183缓冲采样 |
| --- | --- | --- |
| 目标创建 / 请求 | 2218 / 2560 | 2559 / 2560 |
| 收包至创建p50毫秒 | 262.62 | 35.03 |
| 收包至创建p99毫秒 | 3743.69 | 402.07 |
| 收包至创建最大毫秒 | 3753.23 | 406.64 |

g183第0至4波p99分别218.37/406.62/82.33/19.55/34.52ms。
这是创建事件而非首渲染帧或跨进程网络耗时；采样干扰明显降低，
但剩余数百毫秒等待仍在，不能据此宣称产品流畅或默认性能通过。

原始`projectile-case-frames.tsv`按endPhase=2，直接以10000000Hz QPC复算：

| 口径 | A | B |
| --- | --- | --- |
| phase2帧 / QPC秒 | 884 / 15.0490586 | 901 / 15.049874 |
| 峰在场 | 1534 | 1526 |
| p99 / 最大毫秒 | 44.2458 / 158.7449 | 26.2670 / 82.6874 |
| 超过50ms帧 | 6 | 1 |

不采用summary中旧phase2Seconds作为QPC时长。Motion分析在采样范围内两端
worldSyncPositionWrites=0，不是完整几何或队友通过。两端轨迹SHA256：
A=`7DDA6AA3AEF84320DE8D64C27939F6193B1987753D71FC7A9E9CA5FA6DEDBABB`，
B=`EB073572B7615D66D35237FF1A08A9E83563AFCFFC555DC6B8E9F9E85EBF623F`。
creation-review SHA256=`3E903D10FF30E234FED0FF54B2F5DC94A7657910B26860C75C363C5C3E768BD3`；
motion-review SHA256=`02ABEB0F3550C5B3B6FC2ECEFC4206F6565868D96E17D7FA1CDEE6C75B2E790C`。

### 清理与阵列分析接续

已审计划SHA256=`03CE52A4F88D0829A510E554C36ADF0890A44AFC0368019AB298EAD9D06409EA`，
调用`tests/cleanup_projectile_case.ps1 -Run <g183/native> -Apply -ApprovePlanSha256 <该SHA>`。
native257文件75273093B到97文件56001675B，160项19271418B已删；
全部删除不存在、保留长度/SHA256一致，无EtG进程。
保留当前轨迹/事件/帧表、双端完成收据、源码身份和必要共享fixture；
删除运行程序集、重复输入与缓存，没有删除目录或local。
case-result SHA256=`46573E583093595C37012AC5AB5020F72FACFF9C0EDF8D56F42F55802C99A5FA`；
cleanup-result SHA256=`263378686A5ADAC8A26A25CA2863430C9CEA606911484289EBB318479B1E361E`。
本轮formal-files-before/after五项SHA一致，且已对当前正式文件再核同；
saveAudit缺8/增8/元数据3均属Unity Analytics，changed为空。
16089685B恢复备份仍有审计/恢复用途，保留且不称隔离成立。

旧`tests/analyze_projectile_ring.ps1`最初因OutputPath不在native中拒绝，未写文件；
改为本轮native/ring-review.json后在第80行报
`Not enough circular source frames to identify the fixture center.`，仍未生成结果。
直接查看原始目标late行发现A每帧倒序、B正序，旧邻接代码只查先出现的id-1，
且拟合混入非本轮source_created的ID19。
主协调只在内存按真实source_created筛选后，A得到7015条目标late行、305有效圆帧，
圆心中位(174.99999641741343,20.99997273112322)、半径中位2.8000763257370394。
这改变下一步：修分析器目标筛选及同帧邻接，不重跑游戏、不继续改采样器。

g184任务书`local/issue25-ring-g184-zcode-20261016/task.md`，
SHA256=`F6A73AF31A9083DB31BD53C66C607759203E34548FD1334B1CB5EA4075CF6C3B`。
zcode `task_ce83407d60b3 / ctx_dd8ee80c64a0`，终端
`term_fd51287f-2b02-473b-8585-2846c703865a`，requested/effective均zcode，
已实际读分析脚本及原始事件；初始Bash路由偏差已发`msg_d401b05c37de`纠正。
仅允许修改圆环分析脚本及其现有自测，g183原件只读，主协调独占正式分析/文档/Issue。
尚未交付验收；不扩大异常或链式矩阵，#23/#25/Goal和特殊实例保持开放。

## g181：观察模式对照与Motion热路径

同步基线`302793f0d09db3071c4927482ee3b0ec5516957c`，产品仍g179。
实际命令为`tests/test_projectile_case.ps1 -Case enemy-ring -Mode Native
-Count 512 -Seconds 15 -Measurement Allocation -GraphicsThreading single
-WaveMode script-overlap`，使用当前g179 ProductPath，输出
`build/issue25-native-g181-single-allocation-pooling-20261016`。
2026-10-16 04:34:37至04:35:42，A/B17696/35420均退出，
childExit0、native PASS、外层NATIVE_OBSERVED_REVIEW_REQUIRED。
100HP只在夹具，伤害、碰撞、视觉与产品预算均未改。

`native/A/realplay.log:116`至120记录原生tick0/90/180/270/360五波，
`:121`记录四次实际重叠；双端`:122`分别记录完成收据发送与观察，
waves5/5、lifetime=True、drained=True。各端生命周期、heap、frame drop均0。
主协调直接解析原始事件及endPhase=2帧表，按最近秩/QPC复算：

| 口径 | A | B |
| --- | --- | --- |
| phase2帧 / QPC秒 | 892 / 15.0476235 | 899 / 15.0486333 |
| 峰在场 | 1536 | 1308 |
| p99 / 最大毫秒 | 44.8483 / 90.7834 | 27.0135 / 97.7391 |
| 超过50ms帧 | 5 | 1 |

QPC频率10000000，时长取首startTick至末endTick，不采用summary旧phase2Seconds。
2560目标中创建2559、未创建1；ID404源端仅1帧63.24ms、收到移除但未创建。
另有非目标ID19，不能把总createdIds=2560当目标全部可见。
目标收包到创建p50=67.52ms、p99=170.95ms、最大186.01ms；
含ID19的分析器p50为67.51ms，口径差异明确保留。
第0至4波创建p99分别185.77/150.20/88.66/85.81/68.36ms。
这是创建事件，不是首次渲染帧或跨进程传输耗时。

g180客机Motion原始100000行的末行frame1254、
phase=HandleProjectileSnapshot-before。before/after包采集分别41980/41967行，
其余late与Tick前后各约5350行；frame1255起创建数7/9/22/28/36，
与观察停止相邻。原`tests/RealPlayProjectileMotion.cs:230`在产品调用内逐字段取值、
数字格式化并写TSV，`:206`在24状态之后仍枚举余项计omitted。
同候选g181不写Motion后等待大幅缩短，足以先处理采样干扰；
但观察模式不同，不能当严格因果实验或默认性能通过，不把数秒等待直接归因于产品调度。

g181 `creation-review.json` SHA256
`09CCF1ACDE2AF2B3319E28CDA5445B656EEE4E7D4722EB318C354089C31B4C44`；
A/B事件SHA分别`D099273CAB6F6EB00925A8B32B5DDFA0882E3041688CE3B989D3E599A6C35AB6`、
`AD63D9B5EF874D00297DA2F99B4FBB8B44ACB9323CD81B1A8E7485AD5A14554A`；
A/B帧表SHA分别`0280B410F87D2410FD0131320581EB8E482AA8738685017EBFE30D9111F1A262`、
`8C3BCB8C346877622D7EA52719A0C369480DAD3FEBFBFBB9910F3D06A5D9F360`。

即时清理native263文件39591606B到103文件20325411B，160项19266195B已删，
全部删除不存在、保留SHA一致；无EtG进程。保留原始帧/事件/分配对照、完成收据、
当前输入身份及冻结共享测试源，删除运行程序集/重复副本/缓存，不删目录或local。
case-result SHA为`43BB6DA124B36AF3DAF17FFBB9BB2CB404D7945F5D6DDC964376268636A2CE5A`；
cleanup-result SHA为`F4B8E9CB4BC8C2C83A751F780A775A714A20271407761459444F0367086BFF7C`。
正式5文件前后SHA不变，存档审计缺8/增8/元数据3均属Unity Analytics，
外层16089685B恢复备份保留，不称隔离成立。

### g182派单

zcode `task_949441992902 / ctx_8131392469f0`，终端
`term_3603df63-03a8-4d13-9a0a-e70d10b4cc4c`，requested/effective均zcode；
已见实际测试读源与CodeGraph，不仅是input_accepted。
任务书`local/issue25-motion-buffer-g182-zcode-20261016/task.md`明确只改Motion
及新增聚焦回归，数值快照/结束导出保持全部列与时间/采样上限，
不改产品、不以少采或少发弹凑绿，不扩展异常矩阵。
初始Bash只读路由偏差已发`msg_f05a9ae5a734`要求改回PS7无profile。
本段为派单时记录；现已交付、独立验证、结算退出并用于g183，见上节。
原生和最终记录由主协调独占，#23/#25/Goal仍开放。

## g177至g180：池化主路径已接通

### 实现与独立回归

主协调核实`decompiled/SpawnManager.cs:233`第四参为`ignoresPools`。
g178/g179将`src/EtgMultiplayerProjectiles.cs:1115`借出改为false，
`DestroyRemoteProjectile`在普通归还时恢复本次关闭的组件，再调用原生Despawn；
引擎拒收、半初始化失败及清场仍有真实Destroy路径。
`src/EtgMultiplayerProjectilePooling.cs:91`只恢复记账组件，不打开预设原本禁用项；
没有推测复用计数或每秒池日志。不扩展#17或特殊组件矩阵。
组件列表按借出重建，不接受工作者报告中“每对象只分配一次”的说法，也不声称零分配。

主协调独立运行：

| 入口及输出 | 结果 | 输入稳定 | 生成物清理 |
| --- | --- | --- | --- |
| `tests/test_projectile_creation.ps1 -Out build/issue25-pooling-g179-coordinator-20261016` | 23/0，PASS_OFFLINE | 10项一致 | 90931到8132B，2生成物已删 |
| `tests/test_projectile_motion.ps1 -Out build/issue25-pooling-g179-motion-coordinator-20261016` | 18/0，PASS_OFFLINE | 9项一致 | 58902到6778B，2生成物已删 |

清理数字不含结果回执；含回执实际分别9449/8224B。两份结果SHA256分别为
`F44244600B82A9D28805092F3E3B7B2B4ECF149AFAE86ECB6C72572EB1A23281`、
`E32CB2BE8D89DAC2A6F9EA95816A968469E0B898573F3263C8D8215EA64B58E8`。
独立抽取产品成员SHA为`53C44D29E25AE36E9447E61B5822BAB90EC15E9AEEC37DDD16DCEEF270E42AD5`，
与工作者最终run3一致；离线原生对象仍为替身，不计实机或FPS。

g179 `task_9fdf7f021bcf / ctx_a41e743d47e8`已worker_done并结算，
release=`closed_agent_terminal`；终端`term_05aab357-2696-48d2-87e9-9a6137369927`
独立wait为exited，exitCode1/operator_close是关闭状态，不是测试失败码。
`delivery_63bd6bdc705c`已ack，当前Run的reclaimable为0；用户拥有的旧终端未干预。
g178报告已原样移至`local/issue25-pooling-g178-zcode-20261016/report-g178.md`，
SHA仍`6676108B791EFB245B2E3B27E8142AE65F6E84407AA531E5E4914BFF39AD03F5`。
g178曾Bash/rm删除run1至5、越界写报告和共享BuildOnly产物，旧失败原件已丢失，
不補造或把其共享DLL当当前候选。g179报告及所留正/负控是工作者证据，不替代上述独立回归。

### 同配置原生与真实复用

g177目录`build/issue25-native-g177-single-motion-baseline-20261016`绑定g137；
g180目录`build/issue25-native-g180-single-motion-pooling-20261016`绑定g179。
两轮均运行`tests/test_projectile_case.ps1 -Case enemy-ring -Mode Native
-Count 512 -Seconds 15 -Measurement Motion -GraphicsThreading single
-WaveMode script-overlap`，各自指定上述候选及全新Out。
这是测试编写的圆环轨迹，不是某个原版Boss具名攻击的验收。
100HP仅测试夹具，正常伤害、碰撞及视觉保留。

g180 A/B进程21988/26988均已结束，childExit0、native PASS、外层
NATIVE_OBSERVED_REVIEW_REQUIRED；五波共2560目标，4次实际重叠，双端load-complete
均记录waves5/dispatched2560，双方排空。不是默认性能或整票通过。

直接对两轮`native/B/projectile-motion.tsv`按active=1、channel=world、
非零objectId及A端source_created目标ID分组：g177采样47对象、0个跨网络ID复用；
g180采样28对象、19个跨ID复用。每端轨迹均100000行封顶，以上是观察下限，不是全量复用率。
例如g180 `native/B/projectile-motion.tsv:443`的对象-108838对应网络ID24，
持续到第63754行/frame1171；第63796行/frame1172起同对象对应ID336。
这已经证明普通真实借出/归还/再借出，不能用传false或离线绿色替代，也不需另建观察器。
两轮B轨迹SHA256分别为
`52DB399921AE13E39B01DCF35930466E398060F4F3993782D7585614766DDC4E`、
`D025CE1F1AF1CE94E0D0E68D48294D41E8E1C861F7AF5D255CBB000E7B16B400`。

### 创建延迟与帧耗时

两轮均由`tests/analyze_projectile_creation.ps1`和
`tests/analyze_projectile_motion.ps1`生成各外层`creation-review.json`、`motion-review.json`；
主协调另对原始事件、帧及objectId复算，不仅采用汇总JSON。
时间分位按最近秩，帧选`projectile-case-frames.tsv`中endPhase=2，
秒数为首startTick至末endTick的QPC差/10000000，不用旧summary的phase2Seconds字段。

| 原生轮次 | A/B帧数 | A/B QPC秒 | A/B峰在场 | A/B p99毫秒 | A/B最大毫秒 | A/B超过50ms |
| --- | --- | --- | --- | --- | --- | --- |
| g177，改动前 | 861/897 | 15.047719/15.0331033 | 1534/1024 | 88.8330/25.8010 | 103.9682/80.9899 | 11/4 |
| g180，池化 | 867/898 | 15.0482034/15.0485021 | 1534/1090 | 77.5545/26.5166 | 143.8340/78.4189 | 9/4 |

| 创建事件口径 | g177 | g180 |
| --- | --- | --- |
| 目标发射数 | 2560 | 2560 |
| 已创建目标/未创建目标 | 2171/389 | 2218/342 |
| 接收ID/创建ID（含非目标19） | 2561/2172 | 2561/2219 |
| 收包至创建p50/p99/最大毫秒 | 336.37/3904.79/3908.98 | 262.62/3743.69/3753.23 |
| 第0/1/2波创建p99毫秒 | 3908.95/2208.15/505.14 | 3752.90/2287.53/438.86 |
| 第3/4波创建p99毫秒 | 118.09/171.05 | 20.10/70.04 |

创建事件不是首次渲染帧，也不测跨进程网络传输耗时。两轮lifecycleViolations为0；
未创建目标不能全部归因于池化，最初几波的长等待仍待处理。
g180 A/B motion omittedStates为760505/45185，每阶段最多24状态；
已采样的worldSyncPositionWrites为0不代表完整轨迹或阵列通过。
本轮只接受“普通客机对象池复用已存在”，不接受“延迟或卡顿已解决”。
先处理已有证据中的创建等待，不在池化上继续追加边界或恢复#17。

### 即时清理与边界

g177 native74796159到55537375B，g180 native75082195到55825527B；
均删除160项、保留97项，主协调逐项核验删除不存在、保留SHA一致，无游戏进程。
保留两轮当前对照轨迹、身份、实际完成交换及冻结RedShotgun共享输入；
删除可再生运行程序集、临时副本、缓存及冗余派生输出，不删目录、不触碰local或正式文件。
g180删除19256668B，case-result SHA256为
`5AAA348B678996CF32DF1C8DCD0634B229AFF1FD621DFE88758CE73A90D786B9`，
cleanup-result为`A13C46011905CA406C3F2A1E3E752550D7558668ED35BAFC19420FA81500EBF6`。
正式5文件前后SHA相同；存档审计缺失8项、新增8项、元数据差异3项均在Unity Analytics，
外层16089685B恢复备份保留，不称隔离成立。g177外层16088513B对照备份仍保留。
实例台账原生/压力/完成数不增加，#23/#25及Goal保持开放。

## g176：默认性能入口未进入测量

起始HEAD为`7337b2e265afae1da9d1708909d7241744d928ad`，产品仍为上节g137，
未修改产品或永久部署，未新派工作者。运行命令为
`tests/test_projectile_case.ps1 -Case enemy-ring -Mode Native -Count 512 -Seconds 15
-Measurement Performance -GraphicsThreading default -WaveMode script-overlap`，
另指定g137的ProductPath及`build/issue25-native-g176-default-performance-20261016`输出。

2026-10-16 03:37:10至03:38:00，A/B进程36040/13500实际启动，
各自`native/A/realplay.log:70`、`native/B/realplay.log:70`停在`WAIT native floor 1`。
runner报`FRAME_HEARTBEAT_STALLED A`，case为FAIL_NATIVE、childExit1；
两个frame-times.tsv均只有表头，没有phase2或负载样本，不能作g171的性能对照。
runner中两端DIAGNOSTIC_EXIT均0，process-finalization失败数组为空，
收尾独立进程检查无EtG残留。不重复相同失败启动，不恢复#17或隔离研究。

按现有cleanup入口审阅计划，保留冻结RedShotgun输入及加载失败证据后执行：
native从207文件22164673B到79文件3349150B，删除128项18815523B；
207项独立核验无失败，删除项不存在、保留项SHA256稳定，没有删除目录或触碰local。
正式5文件SHA256不变。存档审计仅Analytics三处元数据变化，
FORMAL_SAVE_METADATA_CHANGED照实保留；外层16088513B恢复备份暂留，不声称隔离成立。
case-result.json SHA256为`882EC942A113AC454C7E0FC2E1BE7093A4BC670A0AB02FE0F5C420791671932A`，
cleanup-result.json为`90D418236DFC78DD4B12A9522D22AC3F38142F145D585099D824A318972B202F`。
#23/#25及Goal仍开放；用户防钻牛角尖原话已在AGENTS.md，本轮不追加边界条件。

## g170至g175：真实重叠与C1内容已取得，#36尚未进入测量

本轮起始同步基线`5e1635dcd2bd88708ddbaf55898b342dcf22bb6c`，保留另一会话
`2aa26be2`的40票探索。产品仍g137，未改src、未永久部署；用户的防钻牛角尖要求
已原文进入AGENTS.md，后续实现使用zcode，不恢复dsh/OMP/pi或#17边界任务。

### 双端入口和独立编译

g170把A发弹/B观察分开，并通过真实文件交换完成收据；不再让B读取空source或等待
本地永不增长的波数。主协调独立完整probe编译42源/18引用通过，结果
`build/issue25-client-compile-main-g170-20261016-r1/result.json`，SHA256
`DCA97A563C53234B8BF10AA4C4F041FE78BDD6FE610AC6345F9A4C34FFEFC299`。
现有观察回归独立40用例/483检查/0失败，输入稳定，结果
`build/issue25-client-main-g170-20261016-r1/result.json`，SHA256
`1D9A0C1BD9608B1E6C046657EDE345B92A2D632A59A16D5E2B1F922ABCF5769C`。
后者6个生成物211419B已删，4份必要文件62360B保留。编译仅留23194B结果。
g170已worker_done、release=`closed_agent_terminal`，同终端退出及delivery均已核。

### g171确定重叠原生

命令为`tests/test_projectile_case.ps1 -Case enemy-ring -Mode Native -Count 512
-Seconds 15 -Measurement Allocation -GraphicsThreading single -WaveMode script-overlap`
加g137源码绑定候选及全新输出
`build/issue25-native-g171-overlap-c1-20261016`。100血仅夹具，伤害/碰撞/视觉未取消。
childExit0、外层NATIVE_OBSERVED_REVIEW_REQUIRED；A/B实际退出，正常完成交换和排空。

A日志116至122行实录5波2560发，原生tick为0/90/180/270/360；
后四波发射前已有510/1021/512/1023个存活弹体，四次真实重叠。
此压力不同于g161的峰512，也不同于g144；不能直接把最大帧变化说成性能改善。

主协调从原TSV按endPhase=2、最近秩分位数及QPC独立复算：

| 指标 | A | B |
| --- | ---: | ---: |
| 全部连续帧 | 1228 | 1230 |
| phase2帧 | 893 | 900 |
| phase2 QPC秒 | 15.0480091 | 15.0466330 |
| 实际峰值 | 1536 | 1211 |
| p95毫秒 | 22.1397 | 19.8677 |
| p99毫秒 | 43.2594 | 25.8709 |
| 最大毫秒 | 91.7673 | 86.2414 |
| 超过50毫秒 | 6 | 1 |
| GC0增量 | 1 | 1 |

帧号/QPC连续性错误、区间换算错误均0。上述是带分配观察、single诊断，
不是默认Performance通过。summary的phase2Seconds包含不同起点，B的loadSeconds
约0.000093秒不能表示实际负载时长；按记录帧界的load窗口为892/899帧、
15.0333707/15.0291998秒。这里直接使用原始时间，不为修summary字段扩展任务。
B发布值p99=25.8790使用不同索引口径，本表明确采用最近秩，不混用。

A的1799/1893/1987/2079帧各生成512发、帧耗时71.1574/67.6023/66.3053/53.3371ms，
均无GC增长；另1988帧60.4840ms、2207帧91.7673ms。B1626帧86.2414ms。
最后两端长帧各跨一次GC，但对应Update仅0.8579/2.7509ms且区间GC0，
不能把整帧说成某个弹丸方法或GC暂停的耗时。

### 包内容及可见生成延迟

原始outer表A/B为4576/4553行，各有2265个Data和2265个ACK，其他46/23为握手类。
每端4530次成功解码对应2265个唯一`projectileId/lookupNonce`，两端键集合完全相同；
A全为LeaseQuery，B为LeaseReply，其中2260组Available、5组Unavailable。
每组每端一次解码位于外层包调用内、一次位于其外；不能把解码次数当网络包数，
也不能把成功解码当业务接受或授权。

外层内的2265条逐项核对outerId/reflectionId、父ID及QPC包含关系，失败0；
另外2265条outerId/reflectionId均0且callerPending=0，单独计数。
首次复算误将这类外层之外的行当关联失败，R1保留；R2已按实际字段分开，
不是修补原TSV或观察器。drop/栈/关联/观察异常计数均0。
七个长帧中C1外层调用区间并集A为0至0.4173ms，B为0.3485ms；
当前证据不支持把这些整帧停滞直接归因于C1解码，仍不排除累积分配等未测影响。

现有`tests/analyze_projectile_creation.ps1`独立复算：
source_created为2560个，客户端received为2561、created为2560。
其中ID19不在本轮source_created集合，ID404源端只活1帧约54ms，收到移除但未创建；
不能写成“本轮2560个源对象全部可见”。全部源ID均有收包、生命周期次序违规0、末尾待生成0。
收包至创建2560个样本（含ID19）p50=85.41ms、p99=169.34ms、最大184.74ms；
对应p99为10帧、最大11帧，待生成峰458。下一步优先这条与客机阵列直接相关的
可见生成主路径，再分别测轨迹与不带分配观察的性能；不追加反射边界矩阵。

复算脚本及16份原始输入身份在`local/issue25-g171-review-20261016/`，
R2结果SHA256 `4929D8A5F220C41D46C6A63BAD785A648644D4A147847A61D640D53208A82BAA`，
输入前后稳定。原目录`creation-review.json`的SHA256为
`0D44A7712829C7A462EF9B4D8DA6A90AD78B81A2DE4FA0ADF657A35744894E5A`。
case-result为`A71760139F65EE7BF0A16160AE1769E0AF2D9FCA784A90D0EBC0454A2AB9BBD0`；
cleanup-result为`88FC92A5EE5938A2012A78C0B33DFB4604CAF1145E425E6DF712E92C8BBCAFD7`。
native目录263文件39441599B到103文件20181865B，160项19259734B已删并核无；
必要完成收据与冻结RedShotgun源保留。正式5文件不变，Analytics差异及外层
16089685B恢复备份保留，不称隔离成立。复算另留69239B脚本/结果与8452B创建分析，
没有新增运行副本或二进制。

### #36入口修复与两次真实失败

g172目录`build/issue36-native-g172-single-20261016`中runner原始错误为
`Missing an argument for parameter 'ProjectileCount'`：wrapper未给外层VolleySize赋值。
childExit1，没有native目录、没有游戏启动，旧49项options绿色未覆盖真实argv。
g173从已校验实例配置取发数供argv和身份核对共用；初始化修复接受。
其新增回归手工注入发数、误用大小写和bool数组Count，不能防漏赋值；
g175仅修这一段，执行真实初始化和argv，并在内存去掉初始化后确认同一检查失败。
主协调独立`test_red_shotgun_spread_options.ps1`为60/0，四输入稳定，
`build/issue36-g175-main-options-20261016/result.json`的SHA256为
`DB9018F50F89955F5CA6CD382B810CFE405F5EB14C274D7AEB5C3D56CDB393F7`，
两份必要文件4952B。g173/g175均已结算释放、同终端退出及delivery已核，不再拥有文件。
其旧回归错误不倒推为产品失败，也不再追加边界。

g174以新目录`build/issue36-native-g174-single-20261016`实际运行单波/Motion/single/15秒。
真实runner收据ProjectileCount=5、输入匹配、两进程已启动，但A在
`WAIT native floor 1`后FRAME_HEARTBEAT_STALLED；两端都未到五发测量。
主协调只记录加载阶段失败，不把启动当原生通过，也不让此项阻塞#25。
诊断退出A24404/B26112均0，最终无游戏进程；外层/runner仍FAIL_NATIVE/FAIL、childExit1。
正式5文件不变，存档审计缺失8项/元数据差异3项全在Analytics，
16089685B恢复备份保留；不称完整隔离。

g174清理已独立逐项核对：native208文件22639816B到80文件3744171B，
删除128项18895645B；80保留项SHA均同，128删除项不存在。
保留两份stall.dmp、阶段日志、冻结实例源码及必要身份。
case-result SHA256 `FFFA9AEC6A9678083299D37277ED339FE1E146C537ADC902CECD23379CCC232C`；
cleanup-result SHA256 `424C62051CD361549CA69D68E7C16E60A129EB47D995A23DE05B770F246F04A3`。

g172的无用备份70文件16089685B，受检删除命令被工具策略拒绝，BLOCKED且未换方式重试。
原74文件16285950B未删，另留清理回执；残留不是继续开发输入或回退需求。
g173报告提及任务目录外`/tmp/negctl.ps1`，位置/残留未独立核实，不宣称工作者零外写。
g175自报15177到13339B与实测不符，也无prune回执，不采用其清理数字；
当前g173/g175任务目录实测6文件15463B/5文件21393B，保留报告及复现输入，
不把工作者自述冒充主协调清理通过。用户原有未跟踪工具和旧BLOCKED均未处理。

#23/#25/#36及Goal保持开放；没有新增原生、压力或完成数量。

## g158至g162：观察边界核定，长帧与压力口径仍未解决

### 观察器的已接受范围

g158的公开peer替身及未调用真实解析器的负控未整体接受。g159使用真正private
嵌套peer形状、真实DeclaredNestedType/DeclaredMethod及精确重载/缺失签名负控。
人工public-only变异失败只证明负控检出，不能倒推旧AccessTools.all有缺陷。
g160再纠正两处IsNestedPrivate和错误注释，主审在全新
`build/issue25-observation-g160-review/` 独立23用例/394断言/0失败、compiler/test0。
结果SHA256 `73EDDC6056004AB9A6B6DBCA3FAD2C4476653241FFB1D3298A619397FEBD2EB7`。
原14列后追加prefixTick/finalTick/prefixMs/tailMs；两个transport点只时间/GC，
heapSampled=false、delta=NA，没有新增GetTotalMemory。真实抽取方法与Harmony安装，
产品业务、Unity和网络仍替身，不扩展为#17业务通过。

g162只把tail三行注释改成“既有heap/GC/frame读取区间”，明确不含后续容量检查、
Add、finally中的nesting恢复和Harmony包装。主审比较g161冻结源与当前源，
2804个Roslyn可执行token的SHA256均为
`632785F8423922F0E9668AC464DBA98317C68DF02F5352FDD471A1D82113BF5D`，
只此注释差异，不为纯注释重复原生。g159/g160/g162已结算关闭；
g162 `ctx_d6ef97133e21` release返回closed_agent_terminal且Delivery已ack。

### g161原生数据及剩余空白

输出 `build/issue25-native-g161-observer-boundaries/`。g137、DirectUDP双端，
enemy-ring、512弹乘5波、请求15秒、100血、single/Allocation，正常伤害/碰撞/视觉不改。
childExit0，外层NATIVE_OBSERVED_REVIEW_REQUIRED，默认Performance/关闭资格false。

| 指标 | A | B |
| --- | ---: | ---: |
| 实际峰值 | 512 | 512 |
| 全帧连续行数 | 2816 | 2565 |
| phase2帧数（endPhase=2） | 1868 | 1729 |
| p99毫秒 | 16.2179 | 16.9126 |
| 最大帧毫秒 | 84.9653 | 103.9686 |
| 超过50毫秒 | 3 | 2 |
| phase2 GC0增量 | 1 | 1 |
| heap行数 | 53641 | 61732 |

主审从TSV按endPhase筛选及QPC连续性独立复算，边界次序错误/drop均0。
实际transport全表最大3.8831/2.1945ms，B的phase2最大是1.4981ms；
send最大0.2505/0.3834ms，均无GC、无堆值，不能混用全表与phase2。

- A5024：Pump.finalTick=804278705024，Sync.prefixTick=804279447746，
  空白74.2722ms；外层Update为75.3336ms且GC+1。旧Sync.end至Refresh.start
  仅0.3573ms，不能把新的空白仍说成位于反射transport。
- B3756：整帧103.9686ms，Pump 95.0114ms跨GC，仍不是单独的GC暂停计时。
- A5587/B4151：QPC窗口重叠、GC均未增长；帧起点至Update.prefix分别
  75.8566/76.3454ms，而Update仅6.9962/1.9519ms。未记录的引擎/调度区间、
  观察包装和其他工作不能归入弹丸方法，也不能仅据此排除产品的影响。

### 两个不能忽略的夹具缺口

g144的wave=2直到12.01720秒/frame5624才结束，而wave=3在11.92738秒/frame5623
已开始（wave从0计数），实际峰1021；g161逐波先结束再发下一波，峰512。
两轮都请求512乘5波不意味着实际压力相同，不能用最大帧变化宣称性能改善。
`RealPlayProjectileCases.cs:220` 按实时3.25秒排下一波，而`:288`的寿命按180个脚本
Wait(1)，实际时域不同；下一轮必须显式保证并记录重叠，而非碰运气。

g161 B事件为snapshot_received/remove_received各2560ID、replica_created只有2557。
19/403/1939无创建事件；403/1939源寿命均1帧，19却是369帧/3.23521秒，
不能统一解释为源端短命。B2847的phase1 heap包含九次HandleProjectileSnapshot及九次
CreateRemoteProjectile调用（首个5.0927ms），该帧从phase1收于phase2、worldProjectiles=1。
`RealPlayProjectileCaseDiagnostics.cs:215`与`:255`只在phase>=2记录创建事件；
`RealPlayProjectileCases.cs:198`的idle barrier之后各端自行进入phase2，A即可开始发弹。
这证明事件门存在可漏采区间，但heap没有ID，不把该成功对象未经证明就绑定为19。
应以真实驱动专项验证双方已进入phase2才发弹及首个可见帧，不能靠取消门或改计数凑通过。

### astra首单独立接受与四路新监督

首单目录 `local/astra-issue25-g144-20261015-192335/`，19:27:07至19:34:58，
exit0、470.3686秒。stdout中文乱码，session的完整text保留；不读取或引用隐藏推理。
主协调再次核11输入与真实TSV，按“astra + 主协调独立核验”只接受：
A5626的666518260116至666518963550=70.3434ms；
B3907的666488558648至666489319602=76.0954ms。
两帧只有外层Update覆盖该空白且GC各+1，邻接两方法GC0；
内层并集0.0893/0.6418ms，B简单求和1.0011ms重复计入0.3593ms。
产品`:1516/1517/1523`与冻结观察器边界吻合；没有接受“72ms GC暂停”、根因或通过。
三项低开销观察建议只是候选，g161也未覆盖完整观察器尾部。
首单工具自动写入Temp的53136B日志属于越界，不能声称严格零目录外写入。
主审已核绝对路径、非重解析点、所属pi进程0及无后续依赖后单文件删除，
53136到0B；原日志SHA256
`D57ED0E4651BEB3AD795417A2A27DF96C021CDE979B6471351990940837D83DE`，
回执为首单目录的`cleanup-temp-result.json`。原TSV/源输入和会话保留，未删local文件。

原#33 pi在20:05:59迁移为真实Orca TUI，但进程参数变成
`--tools "read grep find ls powershell"`，只返回PARTIAL，未进行TSV复算。
旧headless的44条high demand不等于额度耗尽，也不能证明迁移后工具可用。
已捕获原session/final text及tui-before/after-exit回执，旧终端关闭、所属pi进程0；
旧out.txt为0B，不能改写为已捕获实时输出。
用户最新要求一个dsh监督四个pi：#33同session续接（20:52:59原截止）、
夹具真实性、20字段待核源码、六个诊断用例覆盖。监督任务
`task_1d71f25c4f3b / ctx_e52881e82dea`、目录
`local/astra-controller-20261015-202100/`。主协调继续主线，全部报告仅候选。

### 身份、清理与下一步

g161 case-result SHA256
`EFE1819CC9F2377D5413B2F0234C52CF04D11E7DC4BECD3542415D927A741CCB`；
cleanup-result SHA256
`875DA7B3223C8ECBF39176D19A996A667D751A1BE2DF4BA0F4F149B0F15F7E1B`。
66冻结输入、正式5文件均已核同，游戏退出。单次清理246文件39006594B到90文件19979385B，
156删除目标不存在、90保留项独立核同；Analytics差异及16089684B恢复备份继续保留，
不称隔离成立。g160六生成物146468到33185B，含回执41418B；旧local/BLOCKED不重试。
本次后续复算只在内存读取既有日志，没有再次运行游戏或改变压力结果。
下一步固定实际重叠负载和phase2握手，收窄Pump至Sync及观察器尾部边界；
#33继续几何/原版压力证据审核。#17保持暂缓，#23/#25/#33和Goal均开放。

## g148至g157：原版WaveBullet源端观察成立，几何与压力待核

产品未改，仍g137。#33评论1205至1214记录以下失败、修复和原生结果；
#25当前压力仍为下节g144，不把观察器修正当产品卡顿优化。

### 场地取证及私有方法解析

g146/g147已结算，release返回retained/user_takeover后按用户授权关闭，均ptyKilled=true。
g146/g146a真实125/0，分别774097到29113B、774098到29114B，各13删除项已不存在，
含回执59686/59727B。其自行删除baseline回执10文件33477B及临时16文件1225722B的
事前数仅为工作者报告；主审只核当前不存在，无法补造baseline/56项失败，报告标题130不采纳。
主审评论1205实际内存反例证明空原型重复清理仍可沿用旧捕获，exit1、0B文件输出。

随后仅修三个arena文件：空原型清理带实际Dungeon/data，同一Dungeon或data作废旧捕获；
真正无关floor仍忽略，不写回原型、不跳原生清理。g148真实C#5合同132/0，
正常exit0、九负控exit1，9输入核同；15生成物清理905177到33710B，含回执66081B。
结果`build/issue33-arena-g148-review/result.json`，
SHA256 `CBEE2AFC1AE976F829A6D492280964B53E850539A2BB4061AF0A8861A1130F72`。

g149原生probe编译通过，但A在Awake报MissingMethodException：
`Dungeon.PostDungeonGenerationCleanup()`为private instance，原公共方法查找无法解析。
B未启动、0发弹、FAIL_NATIVE/childExit1。原生清理方法存在，不是需要跳过的原生障碍。
g150共用`ResolveCleanupMethod(Type)`，Instance/Public/NonPublic、无参、IEnumerator、
非泛型均验证；真实解析/不提前推进迭代器/错误签名等146/0、十一负控exit1。
9输入核同，19生成物清理1212554到43291B，含回执80306B；结果
`build/issue33-arena-g150-method-review/result.json`，
SHA256 `F3A53A847807376553A151F478AA159FF8DC50BBEE584CFCD9CFF00CA22659AE`。

### 起飞报警与观察器修正

g151首次真实发出world IDs1/2，两弹到tick212、各713条profile、0速度不符、
各2真正反向阶段，均script_vanish，无碰撞终止。A/B帧表1424/1469、drop0。
但两弹各teleports=1，保留FAIL_NATIVE/childExit1。唯一候选为frame4240/tick1：
脚本位置未变，刚体从(31,46)到(31.1875,46.125)及镜像，
位移0.22534695超过原bound0.20000002。不是反向拐点，不能直接当网络回拉。

主审复核`Bullet.PredictedPosition/FrameUpdate`、`Position.UnitX/Y`、
`SpeculativeRigidbody.UnitCenter`、`BulletScriptBehavior.Update`及`PhysicsEngine.LateUpdate`。
重算全部1424行，1422个相邻同弹对均满足当前rigid=上一观测PredictedPosition逐轴取整
到1/16，0不符，未取整最大欧氏误差0.0390240042。脚本60Hz与LateUpdate物理追赶
不能硬套同tick刚体位移上限。

只修`InstanceObserveBulletTick`：脚本0.05余量不变，预测位移限最大速度的一tick；
本弹固定中心刚体须在当前或前次合法预测的逐轴半像素+0.0001浮点余量内。
缺PhysicsEngine或PPU非正则观察失败，真正反向/profile/死亡处理保持。
不泛化为所有弹种物理模型，不修改产品或碰撞/伤害/视觉。

新增`ProjectileInstanceMotionObservationTests.cs`及独立PS入口，Roslyn抽取真实方法/字段，
C#5/PS7 CLR内存执行，Vector2/Mathf/Bullet/PhysicsEngine为显式替身。
g151录制只重放源端位置，不把重放当新原生、速度profile或客机几何通过。

| 输出目录（build/issue33-motion-observer-） | 检查/失败 | 必要实占B |
| --- | --- | --- |
| g153-red（初始纯量化提案） | 34/8 | 5617 |
| g153a-prediction-red | 38/12 | 6355 |
| g154-green | 38/0 | 6467 |
| g154-legacy | 38/9 | 6670 |
| g154-ignore-rigid | 38/7 | 6607 |
| g154-widen-script | 38/3 | 6611 |

每轮只有输入/跨度/结果三个JSON，无CS/EXE运行副本，清理前后实占相同。
g153a到g154七输入仅实际观察源变化；三个AST变异均真实exit1，正常exit0。
g151重放候选1/1到0/0不改写其原生失败。g154结果SHA256
`5D91303C37D4286F9783E554125AE2B641799FF0687BA5D5573227DBC3206611`；
观察源81760B/SHA256 `0BD9F214579F44CF0D376C9C452050A317C1BB93C992BDC2BFCB16F729218142`。

dsh g152/g156已结算并释放关闭，当前无活跃工作者。g156
task_df83cb1c6fd1/ctx_73c21b531803，只接受主审复算的上一预测取整关系；
不接受同tick最多一像素、按tick归并即可或将MoveProxy的Random.Range当物理积分。
它违反只读边界，用bash写删至少Temp/g156verify.ps1、g156v2.ps1并有语法失败；
主审当前核无残留，事前字节未知，不记0生成/0峰值，不补造回执。

### g155新原生及g157状态门

`build/issue33-native-g155-prediction`，g137、single/Motion、15秒、100血夹具。
双端正常生成40x30入口、1200地板、layout64540A3B，room/prototype index均0；
保留原同房观察位调整、正常原生清理/伤害/碰撞/视觉和净空门。
真实selector/bank/WaveBullet两发IDs1/2，各到tick212、667条profile、
0速度不符/0源端跳变候选、各2真正反向阶段，均script_vanish、无碰撞终止。
A/B帧表1332/1387、drop0；B同ID均观察并删除，各4次方向符号切换包含反向再回正，
不能当额外回拉。Owner读取Bashellisk(Clone)；Shooter、实际伤害/派生VFX仍待核实。

外层NATIVE_OBSERVED_REVIEW_REQUIRED、childExit0，peerIdMatch/arenaIdentityMatch=true；
defaultPerformanceEligible/issueClosureEligible=false。尚未同时间主客机几何比较，
也未跑本弹压力。先分析现有轨迹，再决定新实机，不再重跑场地。
结果SHA256 `A8B18AFA2287E3D560D86C73A0FA7030DC2315D265F2614B623CADCDDCF74626`；
A/B实例JSON SHA256分别
`C6C4E0D0522FF1197B4DAE8CB6BEA27EE1A7DB7904F46F8A3AEC1826962F952C`、
`7CC777267946F2DA9C663412122928E86616DE62F0E564C797C0CA6A2840BF7B`。
冻结用例仍`CCE5C4AFD6CF817BB885450F461D7CF8D1309349882D5E159E3CF1779DAEBCFD`，
后补native=review_required的当前JSON不是同一身份。

g157元数据自测16/0、原生options216/0，纯内存0文件写入/0子进程；
拒绝缺回执、提前关闭或review增加完成统计。源码26/0、六输入独立核同，
`build/issue33-source-g157-review-status/result.json`仅4578B、无可删运行副本，
SHA256 `C8DA2D0ED01A6372D6A206392C65DC1DBB4DF85FE257AC2225A622E870D09336`。
55待核分类、7源码确认/源码检查、资源1、原生/压力/完成0，不按观察行数加完成率。

### 每轮原生即时清理

| 轮次 | native字节前后 | 删除/保留文件 | 必要恢复备份B |
| --- | --- | --- | --- |
| g149 | 20467761 -> 1977484 | 122/48 | 16089685 |
| g151 | 22683266 -> 3617459 | 157/87 | 16089685 |
| g155 | 22586991 -> 3544572 | 158/89 | 16089099 |

各轮67冻结输入及5正式文件前/后/当时当前核同，游戏退出，单次精确SHA计划执行、
删除项不存在/保留项字节与SHA逐项核同。g149存档审计无差异；
g151 changed0/missing8/added4/metadata3，g155 changed0/missing4/added8/metadata3
均Analytics，保留真实失败标签和恢复备份，不称隔离成立。旧local/BLOCKED未重试。
g155计划SHA256 `176D4DDD736E3A51D4AC32D0F5C793F7D0D1F89FE2685396F15FE452EEF6EEEF`，
cleanup-result SHA256 `40A21CCEF75CE24BEF2E42DB17672CA294917E91A117D28B2348665089C38C9C`。

下一优先#25的g144未覆盖transport/观察器区间及首次/重叠创建，只做针对性计时，
不泛加heap采样、不恢复#17完整反射任务。#23/#25/#33和Goal保持开放。

## g138至g147：原生创建观察与确定性场地（历史检查点）

g138/g139原OMP任务均已结算释放，后续按用户最新要求只用dsh。
g140/g145只读任务已结算；先release得到`retained/user_takeover`，再按用户要求
关闭对应完成终端，Orca均确认`ptyKilled=true`。不关闭活跃或无关终端。
g138/g139先前有复用输出目录和覆盖失败回执，最终报告不能补成完整失败历史。

### g141及g142独立复测

g141新增三个精确声明签名：`SpawnManager.Spawn(GameObject,Vector3,Quaternion,Transform,bool)`、
`PrefabPool.SpawnInstance(Vector3,Quaternion)`、`SpawnNew(Vector3,Quaternion)`。
仅Allocation启用，新点无`GetTotalMemory`，输出`heapSampled=false`、delta=`NA`；
typed `__4`记录ignoresPools，不用每调用反射或`object[] __args`。
保留struct/finalizer单次结算、深度、异常及容量/drop。CLR/Harmony独立20用例/245断言/0失败，
12输入核同；结果`build/issue25-observation-g141-review/result.json`，
SHA256 `ABB5E6D52C3E6ADD06C827EE2AA6717669D7CDD0562EBF9983696862BF32C187`。
六生成物即时清理126038到32470B，含回执40151B。

g142主审发现包装器将缺失/null/string/fractional索引转换后放行，
同一套83检查红16到g142a绿0；缺字段、错误JSON类型、空白身份和非法layout均拒绝。
9输入仅包装器变化，原五变异负控保持；两轮八生成物分别349283/350215到12192B，
含回执35944/33451B，删除独立回查。g142a结果SHA256
`68DBC88D3A317CEF92F863377F6033569289F74AFBCAF7C70F86D2F83EEA5DDE`。
原生options216/0及六个实际状态表达式内存正负控通过，0文件产物。

### g143场地失败

`build/issue33-native-g143-arena`，g137、双端、single/Motion、原版两发、
请求15秒和夹具100血。真实生成40x30入口T00ARENA33，全floor1200/1200，
两端layout64540A3B，A捕获、B重放；不是强制readiness或跨房传送。
原实例夹具已有同房观察位`WarpToPoint`仍存在，不声称整个专项无位置调整。

测量时`area.prototypeRoom`已null，严格引用检查拒绝，索引-1，
外层FAIL_NATIVE/childExit1，实际0发弹/0dry ticks，尚未增血或创建源actor。
case-result SHA256 `145D02838E5AFA06D6E78E753ED364007F94CA7F8F5681882C71DDA3790822B1`，
冻结用例SHA256 `CCE5C4AFD6CF817BB885450F461D7CF8D1309349882D5E159E3CF1779DAEBCFD`。
67冻结输入及正式五文件前/后/当时当前核同，游戏退出、finalization无失败。
清理21579073到2743001B，148删除/89保留逐项核同；计划
`34435F73DEBC9EC5D588DEF8AF58FCC5FF04882301295A079F999B9CD15EA50D`只执行一次。

g145主审只读Cecil复核原版程序集
`C6C0ECA9747651BBE3EEACEAB5E9F391C89E2A7DFB22A0D20F7034A42A9845C3`：
`Dungeon.PostDungeonGenerationCleanup`返回迭代器，其MoveNext在IL00CA调用
`RoomHandler.PostGenerationCleanup`，后者IL0102-0109清原型。
Regenerate依次Apply IL03BD、PlacePlayerInRoom IL065C、清理IL070C；
不是Apply自身清除，旧注释只是粗略时序边界。g146只改三个arena文件，
清理前只读捕获、测量时核对同一Dungeon/data/room/area及first-seen索引。
主审发现第二次原型已空的清理会走Ignore而保留旧捕获，已要求补真实路由负控；
当时未接受修复完成；后续结算、主审反例及g148修复见上节，g146不再运行。

### g144压力仍有长帧

`build/issue25-native-g144-pool-focus`，g137、512弹乘5波、single/Allocation、
请求15秒、双端DirectUDP、夹具100血，正常伤害/碰撞/视觉，无详细运动trace。
相对g134产品及观察输入均变，不能作单变量性能因果对照。

| 端 | phase2帧数 | p95/p99/max ms | >50ms / >100ms | GC0 | 峰值 |
| --- | --- | --- | --- | --- | --- |
| A | 1765 | 10.6496 / 16.2969 / 139.8263 | 3 / 1 | 2 | 1021 |
| B | 1758 | 10.7487 / 16.2980 / 83.4022 | 1 / 0 | 1 | 849 |

全帧2626/2565连续gap0，heap47490/53495，帧/heap/事件drop0。
JSON按endPhase2，尾段仅TSV；内层PASS、外层REVIEW_REQUIRED，
defaultPerformanceEligible和issueClosureEligible均false。

- A4428首波512创建131.7686ms，含注册85.0388ms；其中单注册72.0647ms跨GC。
  同帧SpawnManager513次42.9516ms、SpawnNew513次36.0229ms均不跨GC。
- A5623第四波整帧61.8710ms，无GC；512创建53.3919ms，含SpawnManager512次
  38.7674ms、SpawnNew510次31.9763ms、注册11.3304ms。
  包含区间不相加，同帧调用数不证明每次具体Prefab或成功复用。
- phase2 A的SpawnManager4627次均ignoresPools=false，SpawnInstance4627次、
  SpawnNew1536次；B的2560次均ignoresPools=true，无已记录池调用。
  新低层均无异常/GC交叉，delta未采样；不是线程分配或零观察成本。
- A5626整帧82.4972ms、Update70.9393ms跨GC；B3907整帧83.4022ms、
  Update77.4020ms跨GC。TickProjectileSync末至RefreshResourceTelemetry起点
  空白70.3434/76.0954ms，包含反射传输及观察器边界，尚不能定根因。
  g147只读复算并提出有区别的低开销观察，不恢复#17完整任务。
- 客机接收/成功创建/删除各2560唯一ID，CreateRemoteProjectile9570调用不等于
  9570成功创建；没有详细运动，不能接受阵列、首帧可见或高级特效。

66冻结输入和正式五文件核同、游戏退出、finalization无失败。
即时清理32578404到13585353B，156删除/90保留逐项核同；计划
`D4B503CC90933A1940F95B60A8554E7E97425BD04F6F0C074D1A47532429851C`只执行一次，
cleanup SHA256 `79212673193B0C440377A1847424B5C9C833D33B37C6DEE22B42DD8D19261DC6`。
case-result SHA256 `53AB101E5FDEA2A0697876B185298A11D13A611E053323B5A46514071CAE41E5`。
g143/g144各保留16089685B恢复备份，Analytics changed0/missing8/added8/metadata3；
不是隔离证明。旧local/BLOCKED未动，原版原生/压力/完成覆盖仍0，所有Issue保持开放。

## g131至g137：空态分配修复，长帧仍开放

#25评论1180至1185记录核实、观察器、原生诊断和红绿测试。
OMP g131 `task_aaf1abe7be37/ctx_586f536c0bae`、
g132 `task_df5e7a8dacd1/ctx_c610904d60f3`均已结算、释放及ack；
本Run无待结算或活跃编辑工作者，原两个保留终端未操作。

g131接受g130的B3788精确帧对应：Telegraphs日志max74.844ms/peakFrame3788，
在Update76.3438ms内；未有内层GC边界，不能由此认定特效GC源。
报告的空表证明、14对象/约0.5KB每帧、52分钟堆积及首波全在插件外均不接受。
原版`tk2dBaseSprite.scale`已有相等值守卫，未因逐帧赋值修改渲染。

g133仅为Allocation观察器增加八个Telegraphs成员，保留精确帧/tick、
struct/finalizer、嵌套/异常身份及有界drop记录；Motion/Performance不启用这些heap钩子。
独立16用例/136断言/0失败，compiler/test/wrapper0，12输入核同。
结果`build/issue25-observation-g133-telegraphs/result.json`：
`97B2FD5DF61F769ABB74E7F293182CE1EEF241D1C9A4EE8E10AD616754649142`。
这仍是CLR/Harmony与Unity/产品替身，新增观察开销不得当成产品收益。

### g134同产品定向观察

14:04:23至14:05:28，`build/issue25-native-g134-telegraph-focus`。
g128产品、512弹乘5波/请求15秒、single/Allocation、双端DirectUDP、100夹具血量，
伤害/碰撞/视觉正常，无详细运动trace。65冻结输入相对g130仅观察器不同且逐项核同。
内层PASS/childExit0、外层`NATIVE_OBSERVED_REVIEW_REQUIRED`，
默认Performance与关闭资格false。实际峰A1021/B817，仍有波次重叠。

| 端 | phase2帧数 | p95/p99/max ms | >50ms / >100ms | GC0 |
| --- | --- | --- | --- | --- |
| A | 1662 | 11.8000 / 18.1038 / 145.8836 | 4 / 1 | 2 |
| B | 1667 | 11.3566 / 17.4388 / 92.0042 | 1 / 0 | 1 |

全部帧表A2558/B2507行连续gap0，帧/heap/事件drop0；heap35569/51450行。
JSON仍按endPhase2聚合，尾段在TSV不等于计入分位数，60FPS是请求值。
两端八段各2027/1979次记录均不跨GC，最大均低于0.105ms；
没有复现g130的Telegraphs长区间，不证明这些功能没有长期分配。

- B3760整帧`[609017306515,609018226557)`92.0042ms，GC71到72。
  已记录Update`[609018116285,609018219015)`10.273ms、不跨GC；
  帧起点到该Update起点80.977ms尚未定位，全B heap没有跨GC记录。
  这不是插件外证明，也不能排除观察器或其他未覆盖产品钩子。
- A4409首波512创建138.1762ms，包含512注册89.1032ms，不能相加。
  单次注册74.7861ms跨GC，包含于创建74.9059ms。
  后四波创建12.3525/12.1249/54.2863/12.4382ms；
  第四波A5528整帧62.8184ms、无跨GC，注册11.9291ms已包含。
- A5549整帧90.7358ms，Update81.3345ms包含PumpReceive78.5399ms并跨GC；
  A4769另有50.8568ms，Update仅5.8289ms、不跨GC，未定位剩余区间。
  不将任何完整调用时长当成GC停顿或从live-heap残差推线程分配。
- 主机source_created/snapshot_sent/native_destruction及客机
  snapshot_received/replica_created/remove_received各2560唯一ID；
  不是首帧可见、轨迹或阵列验收。该轮也不是g137修复后的结果。

g134外层result SHA256
`8EFB087B1835AE130D60E555458A8CE7126122F23F8CDCEC6EF38518379F36AF`；
A/B弹幕结果分别为
`009E713675E1C116611C9F0AAB3B7C154A19B867C4D6196D89F5CC0833D6BEC1`、
`F58EC1990485FCBCDF27B0F3F63858F52B524335141DC339FD3578BD90AD5F39`。
两GAME disposed、finalization无失败、当前无游戏；五正式文件前/后/当前一致。
存档changed0/missing8/added8/metadata3均Analytics，保留真实
FORMAL_SAVE_MISSING/SAVE_FILE_SET_CHANGED/FORMAL_SAVE_METADATA_CHANGED标签，
必要恢复备份16089684B，不称隔离成立。

### 四处空态守卫与独立回归

OMP g132交付`tests/TelegraphIdleTests.cs`及`tests/test_telegraph_idle.ps1`。
Roslyn唯一成员匹配抽取19个真实跨度，并编译真实纯托管协议/音频投递/爆炸/
轨迹wire/tombstone源；Unity、Wwise、绘制终点及权限门仍是替身。
g132回执17/5，包含12项校准/行为PASS；首次编译失败及普通入口控制的临时子目录
已由OMP删除，其原始回执未保留，不作为主审通过证据。
其“replay测5128次0B”未接受：当时分支被前面的分配失败退出，结果无该PERF行。

主审先将replay测量移到失败断言前，取消BCL空枚举必须分配的假设，
用SentMs哨兵加强重传检查，并限制ExpectFailure只允许指定用例的非零分配失败。
g135旧产品独立17/5，compiler0/test1/wrapper0；普通入口同17/5且wrapper1，
真实失败未记PASS。随后只加四个Count守卫：

- 爆炸视图空表在脉冲/日志之后返回，不跳过主机发送或诊断。
- pending空只跳过键快照，轨迹replay继续绘制/清理。
- 音频清理空列表返回，非空ToArray、重入追加、失败保留所有权及重试不变。
- inbox空表返回false/null，非空排序和独立Clone不变。

g136使用相同fixture/runner，19输入相对g135仅四产品源不同；
17/0，compiler/test/wrapper全0，正常路径、过期/房间/权限、音频重入重试、
有序收包及独立复制保持。真实runner AST门另作8个纯内存正负控，
行为/混合/错用例/不完整结果均拒绝，0B输出。

| 5000次普通CLR线程分配 | g135旧产品 | g136新产品 |
| --- | --- | --- |
| 空爆炸视图，客户端/主机 | 各200000B | 各0B |
| 空pending与空replay | 200000B | 0B |
| 空pending与有效replay | 200000B | 0B |
| 空音频清理列表 | 120000B | 0B |
| 空音频inbox | 400000B | 0B |

replay实际绘制5128次（含128次预热）；主机分配测量中脉冲/日志尚未到期，
到期发送和日志由独立行为用例验证。有限CLR测量不是Mono或帧率收益。
g135/red、normal-red、g136/green结果SHA256依次为：
`1AC33D1BB8323F541B363AEE36D737DE95F8C1655AD473E6558E659031C3D7AF`、
`858F1397461C27120ABB121408419BC66649DFBF02D13C1F29B88A65ABAD4133`、
`92721C9C9855B237F431416179337B53F0362ECDA4120C1A56B2A558099A53EE`。
g137完整构建身份见上节，未永久部署、未实机运行；g134长帧不能由此销账。

### 逐轮清理与下一步

| 轮次与范围 | 清理前后 | 删除及必要保留 |
| --- | --- | --- |
| g132最终红测 | 96153 -> 11480B | 2生成物已删，保留原始红测/输入/跨度；非独立接受 |
| g133观察器 | 104791 -> 30654B | 6生成物已删，含最终回执37920B |
| g134 native | 29949493 -> 11021614B | 156删除项不存在，89保留项字节/哈希核同 |
| g135红测/普通红测各 | 96259 -> 11586B | 各2生成物已删，含回执15575/15659B |
| g136绿测 | 96083 -> 11230B | 2生成物已删，含回执14561B |
| g137唯一Temp | 3956319 -> 0B | 4临时文件，候选和身份另4339360B保留 |

g134计划`83AD703076EADB8B893FACCEC9AC3EAAEF0CC7FE0AA3D217614F846F84572EFB`
只执行一次，删除18927879B，清理result SHA256
`69681E08D9BDE18C3A51339D5E5673A27FD3ED71707DBDD296C146C38F7D43C4`。
保留帧/heap/事件、关键输入、角色配置/恢复状态；新候选、g128实机对照及
必要备份继续使用，旧local/BLOCKED未动，不在Git提交原始运行数据。

不原样重复八段观察或把小额空态分配当成卡顿根因；下一步定位首次/重叠创建、
尚未覆盖的长区间及观察开销，再设计有区别的原生诊断。
默认线程等待/独立Performance、完整队友/敌弹几何与高级特效仍开放。
#33仍是g121场地失败0发弹，未重跑，原版原生/压力/完成覆盖仍0；
确定空场地须先核双端原型/布局。#17暂缓，#23/#25/Goal不关闭。

## g126至g130：接收分配优化，卡顿仍在

#25评论1169至1173记录预登记、红绿及原生结果。OMP g125
`task_60d8d1c7eb48/ctx_9fa0c0be2720`已结算、释放及ack，无活跃编辑任务。
只接受其静态复制/字节序/测试耦合线索；不接受live-heap残差归因、4KiB误差界、
排除观察器主导、暂停发包或未知归属scratch复用建议。报告交付不等于结论全被接受。

产品仅两处改动：

- `IsCompleteWorldEnvelope`直接在0x30内层偏移校验魔数、长度、最多24条及原宽松包尾规则，
  不再为形状检查复制一次完整inner；其他类型仍走原验证器。
- `EnvelopeCodec.ReadGuid`按原字段字节序构造Guid，不创建16B临时数组。
  `HandleWorldEnvelope`自己的独立副本、身份/来源/楼层门、线格式、运动、创建预算、
  碰撞、伤害和视觉不变。

新增`tests/test_projectile_envelope.ps1 -Out <全新build子目录>`及
`ProjectileEnvelopeTests.cs`，提取完整验证/身份处理成员、实际裸包shape分支，
编译完整Protocol/ReliableStream；Peer、其他类型白名单及分发终点仍为替身。
g126首轮runner误读AST的default标签，0用例、未编译，保留失败。
修runner后g126a旧产品19用例/3失败，16行为用例通过，三失败均为分配目标；
g127同断言19/0、compiler/test均0、13输入核同。

| 5000次普通CLR线程分配 | g126a旧产品 | g127新产品 |
| --- | --- | --- |
| GUID读取 | 200000B | 0B |
| snapshot形状验证 | 6160000B | 0B |
| 形状加身份handler | 12320000B | 5960000B |

单份dispatch复制参照也是5960000B。有限路径约减51.6%，不是全接收路径、
Mono/Unity线程分配或实机帧率收益。g126a/g127的result SHA256分别为
`75D2FEFF06D56E66A509C6BF6D94F93014D2605B1FB0E795786303C75DB648BB`、
`5DCE2D99D54FBFCEB5F3ADAF4290EA5E11FF84A27C4E7C3B73B016B61312D554`。

g129用g128实际候选执行既有`test_gull_outro_ingress.ps1 -Dll <候选>`，78/0；
missing-whitelist和skip-inner-validation两个Cecil负控均按原断言检出。
只运行编译后的编码/封包/静态入口，不调用Unity或扩展#17。
输出`build/gull-outro-ingress-20261015-131835-554`，result SHA256
`584D8AFD941FAE914951431BE6D477AFADC62E7026E052A452002F7C9F656EB5`；
6输入与84元数据依赖核同。

### g130原生观察

13:20:30至13:21:36，输出`build/issue25-native-g130-envelope`。新候选运行
512弹乘5波/请求15秒、single/Allocation、双端DirectUDP、100夹具血量，
正常伤害/碰撞/视觉保留，无详细运动trace。与g123的65项冻结输入对照，
只有产品DLL不同；实际峰A1022/B821仍有波次重叠，不是严格性能因果试验。
内层PASS/childExit0，外层`NATIVE_OBSERVED_REVIEW_REQUIRED`；
默认Performance及关闭资格均false，60FPS仍只是请求设置。

| 端 | phase2帧数 | p95/p99/max ms | >50ms / >100ms | GC0 |
| --- | --- | --- | --- | --- |
| A | 1725 | 10.8556 / 16.3711 / 132.1077 | 3 / 1 | 2 |
| B | 1692 | 11.1066 / 16.9245 / 83.9873 | 1 / 0 | 1 |

A/B帧表2603/2493行，起止tick与帧号连续gap0，帧/heap/事件drop均0。
首个1到2区间A4445完整记录132.1077ms、GC73到74；B2968为5.9193ms。
2到3尾段A9.4992/B8.9482ms有TSV行，仍不计入按endPhase2的JSON聚合。
heap A19598/B35044行，方法异常和跨帧0。

- A首波512次创建121.5186ms，含512注册11.9582ms，逐项核实唯一父区间，不相加。
  单次创建69.3583ms跨GC；后四波创建12.7685/12.0193/52.4609/12.5431ms。
  第四波A5605长帧59.7562ms、峰1022，无跨GC；首波和重叠波次创建成本仍在。
- A5620长帧86.2656ms，Update76.7018ms跨GC，PumpReceive0.2636ms未跨GC。
- B3788长帧83.9873ms，Update76.3438ms跨GC，PumpReceive仅0.4086ms且未跨GC；
  本轮phase2的1692个接收调用max1.4312ms、跨GC0。已观测子方法不足以定位
  Update剩余区间，不能由包含式heap残差排除观察器或把整段时长当GC停顿。
- 主机source_created/snapshot_sent/native_destruction各2560唯一ID；
  客机snapshot_received/replica_created/remove_received也各2560。
  这次没有已收到却未创建的ID，不代表首帧可见、轨迹、阵列或删除语义全部验收。

相较g123，客机>50ms帧从2变1，p99并未降低，峰值负载也不同；
只接受分配专项的确定结论，不把单轮长帧数或GC次数变化全归因产品修复。
下一步定向拆分未覆盖的Update阶段与首次/重叠波次原生创建，显式考虑观察开销；
不原样重复本轮，不继续把剩余长帧一概归到PumpReceive。
默认线程、当前全量队友/敌弹几何、高级特效及#33仍开放。

g130外层result SHA256
`6C28A49EA2314C1009DACFC5ACC2486112F97F7053C27822B7E7CCC364804262`；
A/B弹幕结果分别为`B9D93BE3EA59016CA82D77DDDF5E529F9AF2325E10D026AF25B2538F5A077CB1`、
`FC64FD1D65F77B5D8FDC428E2604F522CD803A902D6D676E11E5E96106137597`。
65冻结输入已核同，两个GAME disposed、finalization无失败、当前无游戏；
5正式文件前/后/当前一致。存档changed0/missing8/added8/metadata3均Analytics，
保留真实失败标签和16089685B必要恢复备份，不称隔离成立。

### 逐轮清理

| 轮次与范围 | 清理前后 | 删除及必要保留 |
| --- | --- | --- |
| g126 `build/issue25-envelope-g126-before` | 2990 -> 2990B | AST失败，未生成CS/EXE |
| g126a `build/issue25-envelope-g126a-before` | 57597 -> 7199B | 2生成物已删，容量不含最终result |
| g127 `build/issue25-envelope-g127-after` | 57954 -> 7037B | 2生成物已删，含最终result实占8953B |
| g128唯一Temp | 3956319 -> 0B | 4临时文件；活跃候选和manifest另4339360B |
| g129兼容目录 | 12215448 -> 23593B | 9副本/程序已删，5证据核同；含清理回执实占29415B |
| g130 native | 27231331 -> 8304066B | 156删除项不存在，89保留项字节/哈希核同 |

g130计划`69FB5BC7620320700BAEF20399A1A72EBF086AFA8D8D892208DE15175305E63B`
仅Apply一次，删除18927265B。保留帧/方法/事件、关键输入、配置及恢复状态；
g129只留manifest、结果与轻量日志，原失败不改写。旧local/BLOCKED未动。
#23/#25及Goal保持开放，#17继续低优先级暂缓。

## g120采样回归与g123原生补测

#25评论1160、1162至1163。g119已正式交接，三文件哈希核同，终端已释放、delivery已ack。
主审g120为16用例/120断言/0失败，compiler/test/wrapper均0；12输入核同，
原11用例保留，新增phase切换、重启、容量、真零tick及GC基线，真实驱动接线由语法树核验。
结果`build/issue25-observation-g120/result.json` SHA256
`831A9C9345AE2F6F37B68B1239F18269C6665B29DCABCD20899B2DF643DE1638`。
六个生成物单次清理并逐项核不存在，103559 -> 30654B（写最终回执前），
最终必要实占37766B；普通CLR/Harmony及Unity替身，不是性能改善。

g123于12:24:44至12:25:49，用同g95产品运行512弹乘5波/15秒single/Allocation。
正常伤害、碰撞和视觉保留，夹具100血；没有开启详细运动。内层PASS/childExit0，
外层`NATIVE_OBSERVED_REVIEW_REQUIRED`，默认Performance及关闭资格false。
60FPS是请求设置，不是实测锁定；实际峰A1022/B859，有波次重叠，
不能与g116峰512直接做性能因果比较，也不将ID数量当作逐弹几何或首帧可见通过。

| 端 | phase2帧数 | p95/p99/max ms | >50ms / >100ms | GC0 |
| --- | --- | --- | --- | --- |
| A | 1782 | 10.7554 / 16.1125 / 137.1482 | 3 / 1 | 2 |
| B | 1733 | 10.9432 / 16.5561 / 87.9877 | 2 / 0 | 2 |

帧表A2666/B2581行，逐行起止tick与帧号连续、gap0，观察drop均0。
首个1到2区间A4290为`[549148853651,549150225133)`、137.1482ms、GC73到74；
B2900为14.3577ms。**首波不再漏记，但卡顿仍在。**
2到3尾段A6.6882/B9.0950ms在TSV保留，JSON仍只聚合endPhase2，不称完整尾段统计。

主审按相交的真实tick区间统计，全部为含观察开销的调用时长：

- A首波512创建129.641ms，含512注册13.0566ms，不相加；单次创建70.4934ms跨GC，
  注册无跨GC。后四波创建13.9434/12.0287/49.6931/11.8274ms。
- 第四波A5486长帧56.3824ms、创建49.6931ms且无跨GC；A5491长帧80.3508ms，
  Update71.6338ms跨GC。不是所有长帧均可用GC解释。
- B3702/4631长帧87.9877/83.2301ms，PumpReceive78.484/74.7271ms跨GC，
  嵌套Update80.1478/76.207ms不能重复相加；该轮长帧落在接收路径，
  仍不能把完整时长当GC停顿或把live-heap当线程分配量。
- heap A19833/B35186行，异常及跨帧方法区间0，双方各2560唯一ID；A实际创建2560。
  创建延迟和完整运动未重新独立分析，不替换g100的已有窄结论。

输出`build/issue25-native-g123-phase-continuity`，外层回执SHA256
`DB701F1C40EA1CCCA48DE9FFD177EE7AA389AEECC0377B38EF67660FF2C0A453`；
A/B弹幕结果分别为`FE88F3883E3E9C568B5A695D06D8F350FE07173A1D32D4F9DFBEB0A764CD0F49`、
`BB12086851A20A985373A008430A7A934F13074EF0D54FC3D31A68A328C32645`。
65份冻结输入核同，两GAME disposed、finalization无失败、5正式文件前/后/当前一致。
存档changed0/missing8/added8/metadata3均Analytics，保留真实失败标签及16089685B恢复备份。
计划`02B70A642F5E313C743AC4266F615CDEFECC1C2ABB32D26EA314D290C7103302`仅执行一次：
native27269813 -> 8342665B，156删除项不存在、89保留项字节/哈希核同。
只保留帧/方法/事件、关键输入和恢复状态；旧local/BLOCKED未动，不称隔离成立。

下一步定向定位原生创建和接收路径中的可消除成本，不原样重跑同一负载碰运气。
默认线程性能、队友及当前全量敌弹几何、高级特效仍开放，#23/#25与Goal不关闭。

## g116压力诊断与首波缺口

#25评论1155、1156、1158。g95候选不变，512弹/波、5波、15秒Allocation、
single、60FPS设置和100夹具血量，正常伤害/碰撞/视觉。内层PASS/childExit0，
外层`NATIVE_OBSERVED_REVIEW_REQUIRED`，默认Performance及关闭资格均false。
没有开启详细运动记录，不能据峰值或ID数量认定几何、首帧可见或全量创建通过。

已记录phase2样本：A p95/p99/max为13.2219/19.9725/86.5653ms、2帧超过50ms；
B为11.2184/16.8889/78.808ms、1帧超过50ms。**首波所在帧漏记，以上并非完整发弹窗口。**
A frames从3987跳到3989，遗漏`[498018843087,498019548795)`，70.5708ms。
原因是进入phase2时重置previousTick，下一次LateUpdate只能重建基线，未输出该区间；
不补写或替换冻结回执。

主审按真实Stopwatch区间独立核验：

- 漏记帧3988的512次`AIBulletBank.BulletSpawnedHandler`互不重叠，包含式时长
  合计58.7604ms、单次最大1.142ms，均未跨GC。512次`RegisterHostProjectile`
  各有唯一创建父区间，合计13.6915ms已包含其中，不再相加；Update为0.2899ms。
- 后四波创建分别在4300/4623/4957/5272帧，均512次、无区间重叠或跨GC，
  合计15.7633/12.6801/13.2351/15.0644ms。首波更慢，但尚未确定首次初始化的具体成本。
- A4047的86.5653ms区间跨GC，Update仅1.3265ms且自身未跨GC；
  B3510的78.808ms区间跨GC，Update仅1.3588ms且自身未跨GC。
- A5184区间83.2142ms，Update为74.2603ms并跨GC，但已观测子区间很短。
  不能把整个74ms算作GC停顿，也不能用live-heap扣子区间、求和或相关系数定根因。

65份冻结输入已独立核同；heap A17993/B35022行，异常/跨帧方法/drop均0。
两游戏已退出，5正式文件前/后/当前一致；存档changed0/missing12/added8/metadata3
均在Analytics，真实失败标签与16090140B恢复备份保留，不称隔离成立。
即时清理27005801 -> 8092074B：156删除项不存在，89保留项字节/哈希一致，
计划`902DD7B046F0CCEA1D49A9288720090EEC6F47F7FA464060CE652184AE11C19A`只执行一次。
输出为`build/issue25-native-g116-exact-single`；保留帧/方法/事件、身份、最小失败与恢复输入。

OMP g118报告已结算，接受区间与漏帧线索；不接受heap残差归因、4KiB误差界、
修改冻结输入或Count0负控提议。其非Orca子工作者不算独立核实。
g119仅修改Cases观察器、离线用例和runner三个文件；阶段区间连续、起止phase/
GC基线、重启、容量和真实零tick由g120及g123接续验证，见上节，不是产品性能修复。

## #33原版专项接入与场地失败

g106实现、g112只读审查均已结算释放。原版入口接入两个角色及真实
`BulletScriptSource`、原AIActor弹库、真实世界ID、逐tick/帧及结束事件。
只停止本夹具源actor的无关控制器，不改原版弹体运动、资源、伤害或碰撞。
g112所称根脚本不会立即发弹未接受：原版Top直接Fire两次并return null；
不能加入多余DoTick或用自编反向弹替代。

| 轮次 | 实际结果 | native清理前后 | 删除/保留 |
| --- | --- | --- | --- |
| g113 | 编译缺AnimationModule，0启动 | 5295843 -> 278804B | 75/18 |
| g114 | 编译误用PixelUnitWidth静态属性，0启动 | 5295877 -> 278838B | 75/18 |
| g115 | 双端启动，顶层selector查找失败，0发弹 | 21976279 -> 2869514B | 148/88 |
| g117 | 双端启动，确定净空不足，0发弹 | 22038072 -> 2912977B | 152/88 |
| g121 | 双端启动，有界候选仍无合格路径，0发弹 | 21991844 -> 2875461B | 148/88 |

这些轮次均为真实FAIL_NATIVE/childExit1；各清理计划单次执行，删除目标不存在、
保留项核同，5正式文件未变。g115/g117游戏均退出，存档差异仅Analytics，
每轮16089684B必要恢复备份保留，不称隔离成立。
g113重复备份删除曾被策略拒绝，0删除且保持BLOCKED，不换方式重试。

g117已解析唯一原版selector：
`AttackBehaviors[0].AttackBehaviors[1].Behavior.BulletScript`。
dry为213 ticks、两次反向、初速9及相对正负90度；最大位移11.4166565，
净空要求11.9166565。源actor由产品登记为ID60；20x20入口房间正向净空1、
负向12，障碍为`Candle(Clone)/HighObstacle`及`EnemyBulletBlocker`。
不是发射或同步通过，也不据此关闭碰撞。

g120夹具改为当前房间固定网格/角度选路，同时要求飞行和观察者净空，双端候选屏障后
发射前复验。只在净空查询中按产品`remoteTargetBodies`实际身份排除动态玩家代理。
g115/g117实测JsonUtility漏掉自定义数组，改用游戏FullSerializer并显式检查序列化成功；
外层拒绝缺失弹体/检查数组或失败检查。纯内存选项/回执215/0、CS语法无错误、产物0B，
g121已编译及原生启动，确认真实空bullets/replicas数组与checks中的FAIL_ARENA均输出。
双方完成2916个候选、50次物理扫描，最佳candidate702正向7.5、负向12.3743677，
仍低于所需11.9166565。仅证明有限候选不合格，不是全房间穷举；
失败发生在增血和源actor创建前，100血未应用。rows0，未得到任何实际发弹或运动样本。

g121外层回执SHA256
`6DDA2A0ED14B3AF28A6C1BB9B475F4427351BBD988C5F5EB3D669F531707745A`，
66份冻结输入核同，两个游戏退出、finalization无失败、5正式文件前/后/当前一致。
存档changed0/missing8/added8/metadata3均Analytics，16089685B恢复备份保留。
计划`86F773B84F1BB52308F45203208013B28E5F5E502DB5C9142B2A06E82E5ACF10`单次执行，
删除148项19116383B，88保留项字节/哈希核同，正式文件/local未动。
台账及独立用例后补native=fail和原回执身份，不回写冻结输入、不称隔离成立。

g122 OMP只读结算后已释放、ack，无活跃编辑任务。
主审核`TestDungeonFactory.BuildRoom`关闭地面/墙面装饰并按文档生成原型；
既有probe布局的空房候选可进一步核实，但需两端提前建立相同原型并满足产品布局索引。
当前RealPlay入口尚未接此工厂，依赖范围及真实净空未接受，不采用“仅三处改动即可”
作为已核实方案，不恢复整套旧闯关、隔离或#17任务，不原样重跑入口房。
工作者披露早期Glob先于CodeGraph及路径被bash解释造成一次失败；
其零产物自述不作为独立文件审计。原生/压力通过数仍0，#33保持开放。

g124只核后补状态的入口和台账：options215/0、inventory12/0、PASS_SCHEMA，
纯内存0B产物；#33源码绑定26/0、6输入前后核同，只写4578B必要结果，
`build/issue33-source-g124-native-status/result.json` SHA256
`95001D539543BEFEDD1F2EEFA63884B0232629B35C3D4CB885EC36E3EA72BF3A`。
清理前后4578B、0删除，无源码副本/EXE/缓存；55分类、7源码确认、资源1、
原生/压力/完成0不变，#33状态推进不缩小分母。

## g105至g110精确观察器

#25评论1139、1141至1143绑定本阶段。g105原报告已结算但runner未被接受；
同一终端g107修复入口类型、按源路径/Span去重、fixture命名空间、空buffer的drop
与PS单一清理所有者后结算释放。主协调随后独立测试，未启动游戏或永久部署。

- 帧TSV保留旧列并追加真实`frame/startTick/endTick`；帧耗时是两次LateUpdate采样间隔，
  不是标签所指Update自身耗时，容量耗尽显式计数。
- heap只在Allocation开启；覆盖原7方法、产品注册/移除/销毁等6方法及原生
  `AIBulletBank.BulletSpawnedHandler`。struct状态与唯一finalizer每调用结算一次，
  起止帧/tick、depth、exception和drop可审查；原异常返回、嵌套计数恢复。
  包含式live-heap/进程GC仍不能相加为分配或等同于GC停顿时长。
- g108实际11用例/88断言/1失败；g109将包ID改非零仍88/1，
  因此“ID零被观察器拒绝”的初步判断撤回，源码没有此拒绝。
  仅对被拦截的CLR测试替身加NoInlining后，g110为11用例/89断言/0失败，
  compiler/test/wrapper均0。观察器原文未因失败而改宽；11输入当前核同，
  47成员审核行实际发射42声明。仍非Unity、原生弹幕或性能验收。

结果分别为`build/issue25-observation-g108/result.json`、
`build/issue25-observation-g109/result.json`、`build/issue25-observation-g110/result.json`。
三轮各删除6个明确可再生文件，逐项回查不存在：
88594 -> 28156B、88615 -> 28177B、88538 -> 28100B；
加最终回执实占34836/34878/34607B。只保留身份/跨度/日志/结果，空scratch目录保留，
没有生成物残留、没有清理旧local或旧BLOCKED。

g106的#33原版专项未纳入g110观察器提交；后续结算及原生失败见上节。
#23/#25/#33与Goal仍开放。

## 已实现与回归

- 队友末态采最终有效位置并清零速度，重复补发不重启外推；池复用入口不采下一出生的位置。
- 玩家/敌弹使用四样本位置历史，延迟0.075秒插值；缺样本时停在末个权威点，
  不持续积分BulletScriptBehavior的单帧纠偏速度。敌弹按BraveTime.DeltaTime设置
  刚体扫掠速度，不靠硬写transform/Reinitialize修补漂移；反射提交后重置历史。
- 复用客机热循环列表，保持重入与实际对象身份检查；黑弹只在状态变化时切换。
  玩家实际换帧后禁用tk2d新建Collider，包括SetSprite抛异常时的finally路径；
  稳定帧不反复扫描。
- UDP接收用私有65536B缓冲接Socket.ReceiveFrom，交付按实际长度分配的独立数组，
  不让延后消费者持有复用scratch。弹丸写包直接写LE标量，保留原字段布局与独立发送数组。
- 新弹统一入pending队列，按首次receivedAt及ID排序；缓存比较器，扫描限512，
  缺模板不占创建槽，活owner专有弹库和资源回退均可解析。
  敌人配额仍2，弹丸128仅为数量硬限，实际受共享4ms剩余预算及成本估计限制。
  完整原生初始化在finally结算，空/异常创建不泄漏计时范围，不打开池化，
  不复活先到删除的弹，不改协议、伤害、碰撞或原有结束语义。

| 轮次 | 结果 | 边界 |
| --- | --- | --- |
| g68 UDP | 6/0 | 完整传输源码、真实Windows CLR回环；128包、1至65507B、旧包独立性、端点、重绑和计数 |
| g71 -> g72运动/写包 | 18/1 -> 18/0 | 4000次24弹快照分配44960000 -> 4768000B；1024副本乘240帧热循环0B，仅CLR |
| g72玩家渲染 | 25/0、10变异检出 | 完整提取成员、实际换帧Collider及异常/租约路径；不是原生FPS |
| g76 -> g77必要反射兼容 | 225/1 -> 225/0 | 原失败保留；断言改为权威速度/伤害/归属/水位、历史不被旧包覆盖及无样本不自由外推 |
| g78玩家生产 | 127/0、protocol132 | 当前生产、归属、世界通道和末态完整回归，CLR/Harmony/Unity替身 |

冻结客户端47项文件未改，SHA256
`9BF7756310570593C92C52D2F5AEE49041916EDD24698E35D0284BDBA164FA32`；
本轮未重跑，不把225项等同于47项。#17仍低优先级/暂缓，不据此追加其全套边界研究。

关键结果分别位于 `build/issue25-udp-g68-green/result.json`、
`build/issue25-wire-g71-red/result.json`、`build/issue25-wire-g72-green/result.json`、
`build/issue23-render-g72-regression/result.json`、
`build/issue23-player-g78-current/result.json`。g78结果SHA256
`5A75A3F3297D26763BE1CA3CED146D07E44E04B849AB518E360ED4380DDFCA92`。

## g63部分几何对照

同一分析器读取既有g57/g61轨迹，没有重跑旧轮。原生对象/脚本/物理/渲染真实，
轨迹为自编圆环，不是原版Boss攻击；g61运动候选为
`3850E8D9141D6A7AA3063E80F07A0A375EDC51C15D333B20A7850775C1F5D893`，
不是后来g73双分配修复候选。

| 客机抽样指标 | g57旧运动 | g61位置历史 |
| --- | --- | --- |
| 回退步数 | 222 | 0 |
| 超额位移步数 | 22 | 0 |
| 半径误差p95 | 0.9315741973 | 0.0005481893 |
| 相邻间距误差p95 | 0.0893573138 | 0.0000942809 |

结果是 `build/issue25-native-g57-baseline/native/ring-analysis-g63.json`及
`build/issue25-native-g61-candidate/native/ring-analysis-g63.json`。
只观察每阶段前24状态，客机均达到100000行上限；源确认126/124个ID、客机观察108/113个。
g57峰48，g61峰93/92且波次重叠，不能作为等负载性能对照，也不能外推全环、全部弹种、
当前候选几何复测或异地四端验收。#23/#25保持开放。

## g80至g96创建调度闭环

g80以 `tests/analyze_projectile_creation.ps1` 只读分析g73已有事件，
输出 `build/issue25-creation-g80/result.json`，6625B；原FAIL_COUNTS保留。
源/收各2560个ID、客机创建2557个，同端收到到创建延迟p50=499ms、p95=1000.46ms、
p99=1035.66ms、max=1053.22ms，对应31/60/62/63帧；2276个超过75ms，
317帧恰好创建8颗。观测未创建峰488不是产品pending表，收到到创建也不是首个渲染帧。
三个未创建ID都收到删除，不补建死亡弹；源端1/1/5帧短寿命具体原因仍待查。
分析器含乱序、重复、非法值、终止后创建和端点身份对照，纯内存12/0。

| 轮次 | 实际结果 | 范围与修正 |
| --- | --- | --- |
| g81 | 编译失败、0检查 | 夹具owner字典错用ushort，仅改回产品int；原失败保留 |
| g82 -> g83 | 14/9 -> 14/0 | 原产品积压/预算/异常红测后限定两个产品文件修复 |
| g84/g85 | 创建17/0、运动18/0 | 延迟计数、已有副本、下一帧重置及原运动/写包合同 |
| g86 -> g90 | 必要兼容225/56 -> 225/0 | 夹具接包后补真实Tick，不改225业务断言，不扩展#17 |
| g87/g87a -> g88 | 路径门拒绝/预算FAIL -> 三套normal PASS | 相对路径未产生文件；保留g87a失败，恢复时钟表达式书写、按配额+1循环及新重载接线 |
| g89 | 创建18/0 | 关闭/禁用帧拒绝、同帧重复drain共享硬上限 |
| g91 -> g92 | 创建20/1 -> 20/0 | 活owner-only模板红测后修预检，资源fallback对照保持 |
| g93/g94 | 运动18/0、必要兼容225/0 | 当前产品及完整普通兼容；CLR/Harmony/Unity替身 |
| g95 | 全量编译通过 | 303源、63PNG、17引用，候选与精确身份见上 |
| g96 | FAIL_NATIVE、childExit1 | 首层载入停滞，未进入弹幕专项，无创建延迟/性能结论 |

g88 clocks18/0、reporting43/0及14变异/4接线通过，clockbudget三负控仍检出。
R4只把配额硬编码8改为配置值；旧全套入口要求PS5.1/历史DLL，未运行、未切换，
不声称R4通过。g93的4000次24弹写包4768000B、1024乘240热循环0B仍仅CLR分配证据。
0.05ms受控创建模型512颗7帧建完、峰80/帧、maxUnion4ms，不是原生FPS或延迟验收。
创建用例可通过 `tests/test_projectile_creation.ps1 -Case <用例名> -Out <全新build子目录>`
单独选择；原生延迟分析与该模型分开记录。

OMP三份旧报告已收取并释放，主协调独立核对；未采纳未成立的“帧外放行”、
“同帧多倍配额”及排序O(n² log n)推断，活owner模板问题由定点红测确认后修复。
冻结47项未改也未重跑，不借本次兼容回归恢复#17。

g96输出 `build/issue25-native-g96-creation/native`，仍为512弹/波、15秒Allocation、
双端60FPS、Direct UDP、默认D3D11/线程/原生相机/product时钟、正常伤害碰撞及夹具100血。
A心跳670停、B到1482；A仅Checkpoint barrier started，无World 1 destination，
两端均WAIT native floor 1且无projectile-case.json，后续客机连接超时。
与旧载入停滞相符，但不能据此归因于Allocation开关、创建修复或网络丢弹。
本轮两进程3152/21460已退出，5正式文件前/后/当前哈希核同。
存档changed/missing/added均空，仅3个Unity Analytics元数据变化；
FORMAL_SAVE_METADATA_CHANGED标签及16088513B恢复备份保留，不称隔离成立。
#25评论1118至1123记录分析、红绿、候选和原生失败；#23/#25不关闭。

## g97现有转储定向分析

未重跑游戏，直接读取g96保留的A/B小型stall.dmp。主协调独立解析A转储，
122线程都有栈，栈总215312B；主线程37808有1880B栈及3263B上下文。
本机已安装的
`C:\Program Files\WindowsApps\Microsoft.WinDbg_1.2606.22001.0_x64__8wekyb3d8bbwe\amd64\cdb.exe`
可用，SHA256为 `5F54ABAFCA3AE5638BBF807D402FABB350A64575C1DFA9FBFC7F5732DF5BEE67`。
两次CDB离线读转储均exit0；输入A SHA256
`25CE278223222DC7E3C72711F03284D77F8C705B66A9D3A2BFFABD0050D0BB51`，
B为 `8D5D31F460AE1FEF012E6652A42EE5DE074A36C5B5C9070296F82FB41CB91C39`。

- `build/issue25-stall-g97/A-stack.txt:74`：A主线程37808在Unity到
  WaitForSingleObjectEx的等待中；433起的图形线程11608在Unity到
  `d3d11!CResource<ID3D11Resource>::Map<0,4>`、AMD驱动及WaitForMultipleObjects链上。
- `build/issue25-stall-g97/B-stack.txt:74`：B主线程23028在Unity等待；
  436起的图形线程5692在D3D11/DXGI Present等待。#25评论1124的UXGI为DXGI笔误。
- 以上是抓取时的等待症状，不是具体托管调用、屏障代码或驱动根因确证；
  不能仅凭最后一条Checkpoint barrier日志归因，也不证明B独立死锁。
  A的Map等待与g58相符，不需要先重跑抓FullMemory或更换默认后端。

OMP Task `task_019b25fbc6a1` / Dispatch `ctx_c4e3f1e77e75` 的报告已收取、release及ack，
但其“0x1000转储无栈、机器无调试器、必须重跑”结论未采纳。
Run `run_f235ead99df5` 的四个Dispatch均已released，无待结算工作者。
OMP越过只读约束生成过外层DIAG-noop.txt与Temp/g96_report_body.txt，
现均独立核不存在；未记录峰值字节，不复述“从未产生输出0B”。

两份必要栈报告分别90640/91451B，共182091B，轮末182091 -> 182091B，无副本需删。
A报告SHA256 `73D3715E8D7C6DA32701E0BE4C25AFA302345D040D02C18B3642E511EF73A247`，
B报告SHA256 `AC55016849869F9D7A1160900688DCA9C85B8F489348F6BA5495D2A796AA6D8E`；
g96原74个保留文件再次核同，没有重试旧清理计划。游戏及CDB进程均已退出，
没有产品或正式文件变化。#25评论1124保留纠正过程，原生流畅与压力验收仍未完成。

## g98至g100单变量实机诊断

g98核对现有截图路径：专项floor截图在native floor就绪后，g96尚未走到此处，
没有证据将该截图调用定为载入根因；也不能由托管源码没有ReadPixels就排除Unity内部Map。
g99/g99a只扩展专项入口的`GraphicsThreading=default|single`，默认不变；
single仅准Native的Motion/Allocation，在创建输出或备份前拒绝Offline/Performance。
实际childExit非0仍FAIL_NATIVE，单线程回执不可用于默认Performance或关闭Issue。
主审发现并修正大小写敏感门禁及手写回执测试不足；真实回执测试首轮因作用域失败，
改点源后通过，失败过程保留。指定PS7.6.5独立选项回归67/0、既有清理回执5/0，
三个脚本语法无错，测试产物0B。

g100于07:52:08至07:53:11结束，两游戏PID4964/396退出；与g96同一g95候选、
D3D11/原生相机/product时钟、双端60FPS/Direct UDP、512弹每波乘5波、15秒Allocation，
正常碰撞伤害/特效和夹具100血，仅改single。两端运行时确认Unity2017.4.27f1、
RX9070XT、Direct3D11、multithreaded=false；未复现首层停滞。
内层PASS/childExit0，外层仍`NATIVE_OBSERVED_REVIEW_REQUIRED`，
`nativeDiagnostic=true`、`defaultPerformanceEligible=false`、`issueClosureEligible=false`。
一次非默认线程运行不是默认线程修复或驱动根因证明。

| 指标 | g100实际观察 |
| --- | --- |
| 源/客机收到/客机创建ID | 2560 / 2560 / 2557 |
| 收到至创建p50 / p95 / p99 / max | 55.19 / 133.27 / 136.50 / 137.61ms |
| 收到至创建p95 / max帧数 | 8 / 8 |
| 超过75ms / 150ms | 1066 / 0颗 |
| 末尾观测积压 / 生命周期顺序违规 | 0 / 0 |
| 实际峰值A / B | 1021 / 738，有波次重叠 |
| A帧耗时p95 / p99 / max | 21.7531 / 32.9771 / 87.9760ms |
| B帧耗时p95 / p99 / max | 20.4810 / 25.7787 / 74.7117ms |
| A / B超过50ms帧、GC0增量 | 3 / 2帧，1 / 2次 |

g73旧候选的p95=1000.46ms/60帧仅作参照，线程与实际峰值负载不同，不能把降幅
全归因创建代码，也不是严格性能对照或首个可见帧延迟。g100未启用详细Motion，
没有新增当前候选全量阵列/轨迹接受结论。源未创建ID403/1421/2445寿命1/1/4帧，
三者都收到删除，无源ID漏收；具体源销毁原因仍未知，不补建已死亡弹或降低512门。

保留heap/frames的后续只读关联显示B两长帧均跨GC；A的Update frame1730为70.8202ms
并跨GC。B Update最大9.6855ms、CreateRemoteProjectile最大4.615ms。
这些是含观察开销的包含式区间，不能相加成分配字节、直接归因为某个方法或充当独立Performance。

64份冻结输入、两端候选和fixture核同，fixture为
`821802F47CDCF1EAA9150BD5F8F8EB0E05BCB834F20FF6A03C2C114B9EA2FB47`。
5正式文件前/后/当前一致；存档changed/missing=0、added8/metadataChanged3均在Analytics，
真实审计失败标签与16088513B恢复备份保留，不称隔离成立。
结果位于`build/issue25-native-g100-single`；case-result SHA256
`1BCC749CDE2EDAAACDDEC6F3C8C7B2DE0E50FD161617E54A172A0F7C2C1A2822`。
创建分析8270B，SHA256 `FF9278EBFF45BE19715944F901996B45AD28E9067D2D64F34710E5C652DA40B7`。
#25评论1128至1130记录入口、预登记、实际结果及清理。

## g101至g102原版资源专项

OMP只核实#33 BashelliskSideWave1，主审独立复跑资源测试，并补实际跨资源PPtr解析、
加载范围和解析前后身份检查。bigBullet确实指向`10x10_enemy_projectile_dark`；
Prefab基础speed7/range1000，弹库保存speed9/range100但`OverrideProjectile=0`，
不能将保存值写成生效覆盖，脚本发射速度9另算。
三份资源、组件、精灵和单攻击配置写入[20字段台账](projectile-inventory.json)，
其余攻击、运行时碰撞/伤害、派生VFX和性能仍待核实。

g102资源正常exit0/PASS_RESOURCE_ONLY，缺game-root负控exit1且stdout为空；
正常stdout5055B只在内存，SHA256
`872CE76E16713C9FB55850CF958D0B71CBB75200641B9AED127D7527984D5648`。
资源测试22034B，SHA256 `D92BC1A92D90BE5C467CD752FE548459410ED96248BD080DEAC6CB911BBCEBEC`。
更新后源码接线26/0，唯一4578B结果为
`build/issue33-source-g102-resource-binding/result.json`，SHA256
`ABBD35C2BFBA940154360984A97A1BFB6714D1007FF115726EB9F956CF65422B`；
g65历史结果不改写。统计自测12/0、PASS_SCHEMA，资源核实1、原生/压力/完成仍0。
当前Run `run_a5c1301bff29`六个OMP Dispatch均已结算、释放及ack；报告交付不替代主审接受。

## g73压力诊断与g74启动失败（旧候选）

g73/g74使用g72构建的旧候选
`4ED36C5B4107FDB3C00697D33B97BF7D7FC8C4FDBFBED3D0EC17E0AD025CF08C`。
g73：自编enemy-ring，512弹/波乘5波、活动15秒、双端60FPS、
Direct UDP、默认D3D11/线程/原生相机/product时钟；正常碰撞伤害，夹具100血。
Allocation观察与详细Motion分开，但包含式heap观察仍有开销。

| 指标 | A | B |
| --- | --- | --- |
| 活动帧 | 897 | 899 |
| GC0增量 | 1 | 2 |
| p99帧耗时ms | 28.6069 | 25.3564 |
| 大于50ms帧 | 2 | 2 |
| 峰值弹丸数 | 512 | 511 |

B最大帧83.0713ms，真实FAIL_NATIVE，不降低峰值512断言。
同口径g66旧候选B为GC+10/p99 78.2123ms/10长帧，g69仅UDP修复后为GC+2/
p99 24.7757ms/2长帧；这是诊断观测，不是独立Performance通过。
未跨GC的phase2包含式活堆差值：A TickProjectileSync从g69的95301632B降为17260544B；
B PumpReceive66134016B、TickProjectileSync10256384B。它们不是线程分配字节，
嵌套不能相加，也不把跨GC区间负数充当优化收益。

OMP只读报告已收取，终端已关闭且ptyKilled=true；主协调独立回读逐ID事件：
A创建/发送/销毁各2560，B收快照/删除各2560、实例化2557。
403/1407/2444源寿命1/1/5帧，44.20/12.33/76.48ms，没有script_vanish，
客机均收到删除，不能称已证实网络漏弹。CreateQuota的2/8与每帧逐步出现相符；
pending现场及源端提前销毁具体原因尚无直接证据。

g74关闭逐弹Motion和heap观察后运行Performance，真实FAIL_NATIVE/childExit1：
FRAME_HEARTBEAT_STALLED A，两端最后均WAIT native floor 1，无projectile-case.json，
专项未开始。g58/g70/g74同类启动失败保留，不再原样重跑碰运气，
不换图形后端冒充默认性能通过。先分析保留的启动日志、小型stall.dmp和载入流程。

g73/g74目录为 `build/issue25-native-g73-allocation`、
`build/issue25-native-g74-performance`，case-result SHA256分别为
`6710FCDF4DD93A3003BBA5D11E7A89534FFF8D201BB15EF28BE4249D59323B36`、
`0FCEB2E448DCCF3954B41872A367F2FD5C616A6EDE6D53BB45C41D829ABCF2C1`。
两端均已退出，5项正式文件未变；存档仅Unity Analytics增删/元数据变化，
不构成隔离证明，必要备份及真实审计失败标签保留。

## 本轮清理

| 范围 | 清理前B | 清理后B | 状态 |
| --- | --- | --- | --- |
| g68 UDP | 19962 | 2042 | 已删17920B生成EXE |
| g71写包红测 | 57522 | 6372 | 已删51150B生成CS/EXE |
| g72运动/写包 | 57519 | 6547 | 已删50972B生成CS/EXE |
| g72渲染 | 654218 | 28606 | 已删625612B生成CS/EXE |
| g73原生native | 24066686 | 5337754 | 一次清理155文件18728932B |
| g74原生native | 21342327 | 3060638 | 一次清理128文件18281689B |
| g76反射兼容local | 479380 | 479380 | BLOCKED，437045B生成CS/EXE |
| g77反射兼容local | 478900 | 478900 | BLOCKED，437045B生成CS/EXE |
| g78玩家生产build | 1363183 | 1363183 | BLOCKED，17个生成/复制文件1344093B |
| g81/g82/g83创建 | 27151/72935/73207 | 4803/5531/5295 | 各轮生成CS/EXE已清，失败保留 |
| g84/g85 | 74859/58623 | 5450/6779 | 生成CS/EXE已清 |
| g86/g90兼容local | 488284/480028 | 50367/42623 | 各一次prune删除437917/437405B，用途元数据另2522/2493B |
| g87a/g88预算Temp | 4548783/4547876 | 0/0 | 子进程EXITED/drained，输入围栏不变 |
| g89创建 | 75418 | 5493 | 生成CS/EXE已清 |
| g91/g92/g93 | 76605/76822/58903 | 5656/5593/6779 | 各轮即时清理，保留红测 |
| g94兼容local | 480308 | 42623 | 一次prune删除437685B，用途元数据另2305B |
| g95编译Temp | 3956319 | 0 | 4临时文件已删，候选3898880B及result440480B保留 |
| g96原生native | 21322961 | 3047927 | 一次清理128文件18275034B，74保留项哈希不变 |
| g97离线栈报告 | 182091 | 182091 | 两必要报告保留；越界临时文本已不存在，峰值未记录，不计入此口径 |
| g99/g99a选项与回执测试 | 0 | 0 | 纯内存，无测试文件产物 |
| g100原生native | 23257174 | 4533002 | 一次清理156文件18724172B；88保留项核同 |
| g100创建分析 | 0 | 8270 | 仅保留轻量结果，无临时副本 |
| g102资源/台账测试 | 0 | 0 | stdout/内存结果，无缓存或资源副本 |
| g102源码接线 | 0 | 4578 | 唯一源绑定结果，无可删生成物 |

容量均沿用运行时口径，不含其后新增回执；不把不同目录或共享候选重复相加。
g76/g77受ACTIVE_ISSUE17_EXCLUDED排除，未Prepare/Apply；g78删除命令在创建进程前
被策略拒绝，逐项回查原结果不变，未重试或换方式。其余旧BLOCKED未动。
保留输入身份、提取跨度、结果、有界日志；g73保留逐ID/heap/帧证据，
g74保留A/B小型stall.dmp、启动日志、必要夹具/配置/恢复状态。
g74计划 `AF8C3E68624D96A025B012F765B6F2FEA9F8B9C1A388D305EBB0154000EF9ACA`
一次执行后74保留项哈希核同，128删除项不存在。
g73/g74外层正式存档备份分别16088513/16089099B，当前仍用于必要恢复，不计入native清理后数。

g94计划 `F2F9E5A6FE794AE2EE2BA6538751ABE671470A3BE02EFA1E205949AA7239082C`
已一次Apply；准备目录的result仍为PREPARED_NOT_APPLIED不是最终结论，
真正APPLIED回执为 `local/prune-20261015-064502-569/result.json`。
claim逐项DELETED_VERIFIED，两个目标收尾回查不存在；六份必要结果/输入/跨度/日志/起止回执保留，
不补造未记录的前后哈希。g96计划
`1BD5F11D145CE75C2E64907A7DFBE98AE50104305724A6C885BBAAF34F6EEDEA`
一次Apply，128删除目标不存在、74保留文件完整SHA256核同。
保留两端小型stall.dmp和启动日志；外层16088513B备份、活跃候选与旧BLOCKED不动。

g100计划 `041293320D037B9C8E7041E584C67C9BFDA3858B812EF0F9473827B03398046D`
已一次Apply，不可重试；156删除目标不存在，88保留项哈希核同。
cleanup-result SHA256 `1843C3C01A32E8C2F8571A209AA0A620BE79783224057BD3028D6C7D6C54EF64`。
保留逐ID/heap/帧耗时、最小日志、真实结果、必要夹具/配置/恢复状态；
外层备份及local活跃候选仍有用途，旧BLOCKED未动。

同步前去掉专项Offline外层的重复删除：清理由子测试负责，外层只转录其回执；
缺失/损坏记UNVERIFIED，不覆盖原测试失败，也不重试BLOCKED。
`tests/test_projectile_case_receipt.ps1`提取实际finally块，纯内存五场景5/0；
该阶段统计自测8/0、圆环分析器自测4/0，13份相关PowerShell语法检查无错误。
这批收尾检查输出0B -> 0B，没有生成副本、缓存或子进程，没有清理旧目录。

## 原版实例与下一步

见[弹幕实例台账](projectile-inventory.md)：55分类待调查，7源码确认记录分别绑定#30至#36、
20字段及独立源码用例；#33另有独立资源用例，原生驱动仍未实现。
源码/资源检查通过不等于完整行为或原生压力通过。
5玩家候选、6自编诊断不计原版确认分母，完整游戏分母未知，完成数仍0。

下一步利用g100已有heap/frames缩小剩余GC长帧及创建成本范围，补源端短寿命终止原因
与首帧可见的定向观察；默认线程Map/Present等待和独立Performance仍是缺口，
不把single成功当修复、不原样重跑碰运气。#33资源接线已确认，继续直接执行原版
WaveBullet的原生/压力驱动，并逐项扩展其他特殊弹和高级特效。仅用OMP，不恢复#17。

## 历史诊断身份

- g46旧运动基线：3895296B，
  `950E043340AAC5FBCE529CA55B99FC7CF7BC5580FFF945A959519949373591D5`；
  `local/issue4-20261015-003916295-15cb5ff1/EtgMultiplayerMod.dll`。
- g47输出：`build/real-play-20261015-004252-552`；
  备份/审计/清理：`build/native-live-review-20261015-g47`。

## g47历史证据

g47四端原生真实启动并清4战斗房后失败，0换层，不能当弹幕一致性验收。
四端退出及五项正式文件不变已核，存档审计的变化均在Unity Analytics；
未自动恢复，不声称隔离。完整结果及身份见#17评论1016。

清理450个可再生文件67916038B，83125533B -> 15209495B。
保留107份弹丸快照、12张代表截图、时序/失败日志、各端配置/恢复状态，
以及外层70文件16089684B必要正式存档备份。
这些弹丸快照在截图请求时采样，不是同步视频帧，不能拿异步单帧直接判定轨迹跳变。

## g48 逐帧诊断（已结束）

基线 HEAD/origin/main 为 `3b206a9e1cf8bdd174e53685da9c11b0b9d9f110`，
产品仍为 g46，386项构建输入核同，尚未修产品。新增默认关闭的只读观察器，
夹具 SHA256 为 `80D842B886F845965B8A97A5E7ABC894068C49C4C364D6D50668E32FE18D3D6E`。
双端不同角色、seed892748981、正常伤害、原生相机/Direct3D11/default线程/product时钟。
输出 `build/real-play-20261015-012153-535`；
外层结果 `build/issue23-native-review-20261015-g48`。

- runner 战斗退出1，两端各清4战斗房后A倒地、0换层，原结果保留。
  按用户新规则，这是有效的症状诊断输入，不因倒地重复跑通关。
- 两端均观察90秒，无观察器错误。A45573行/遗漏1358状态，
  B57358行/遗漏2076状态；每阶段最多24状态，不代表全弹丸覆盖或性能基准。
- 末态非零速度重播：源A278包、B309包。收端样本位置相同但新序号使实际位置
  向旧速度反向移动：A271步、B295步。A owner1/id87 在 seq1087至1091期间，
  样本位置不变，实际回拉1.48045单位；销毁后仍用旧速度外推的链条已复现。
- B敌弹同步Tick内156次直接位置改写，全部超过4单位，最大20.15065单位。
  owner34/id107 的seq268刚体速度为(260.6722,-44.165)，约0.05秒相邻源位置
  仅移动约1.55单位；seq269把客机从(123.1185,76.40495)拉回(103.185,79.35526)。
  源端还观察306次位置移动但刚体速度为零。
- 原生 BulletScriptBehavior 每帧按预测位置与刚体位置差除以 BraveTime.DeltaTime
  写入本帧纠偏速度，DisableMotion时清零；不能把该瞬时值持续积分0.75秒。
  远端 Projectile.Update 已被权限闸门拦截，刚体碰撞仍需保留。

两端退出及五项正式文件未变已核。存档审计 changed=[]，逐项增删和元数据变化
均在 Unity Analytics，未观察到 Slot 内容变化；不是隔离证明，未自动恢复。
必要正式备份16090280B保留。
即时清理382文件66690248B -> 133文件32958718B，删除249文件33731530B。
清理计划 `5FC324415AEDF4C2A8BEAB0E4C61FB2338742EDA304B1171F6EDC6B069E602D6`
已一次执行，不重试；保留轨迹、最小截图/失败证据、配置/恢复状态。
local活跃候选及旧BLOCKED未动。

## g48提出的实现与测试方向（历史）

分开0x77队友展示与0x30敌弹世界通道：

- 队友末态采最终有效位置并冻结速度；世界接管、池复用不得采到新对象的新位置。
- 敌弹依据权威位置轨迹平滑跟随，保留原生刚体扫掠碰撞；
  覆盖乱序、合批迟到、零/突变瞬时速度和时间缩放，不只修改硬纠偏阈值。
- 压力专项覆盖密集普通弹、转向/圆环/停走弹和高级特效；
  逐弹观察与低开销性能轮分开，检查分位帧耗时、长帧、分配和同步积压。

保留正常伤害、反射权限、世界/玩家通道排他、原冻结47项和已有失败事实。

## 验收边界

需要当前源码/候选绑定的前后回归及实机轨迹对照，覆盖实际受影响的采样、迟到、
分批、变速/转向、末态和池复用路径。不得以调小显示范围、删除弹丸或关闭伤害来掩盖。
静态、离线、同机四端、真实Steam和异地四端分别记录，#23修复不等于完整Goal完成。

## 2026-11-23 PR1411整合补修

PR1403的暂停起播/续包修复纳入PR1411；独立复核进一步指出八样本历史淘汰后，停住的表现钟仍会取移动中的最旧点，再按0.02下限爬行。新增16次续包并执行真实渲染方法的反例：修前34项1失败，修后34/0，独立执行同样通过。客机零游戏时差时保持当前显示位置，接收/终态/TTL仍照常处理，恢复后继续运动。完整553源0错101警。

当前进度：已勾 0/0（本轮 +0）。本父票保持开放，原失败及#33几何/压力缺证保留；未实机、未用WINDOW、未部署发行。[验证](evidence-enemy-integration-20261123/verification.md)。
