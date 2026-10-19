# 当前项目状态与整体进度分析

## 2026-10-19（#23 记录仪子任务收口）：记录仪修复已接受，HP20 单轮定位观察完成，总体性能未验收

- 记录仪修复已接受：未入选帧不再构造诊断摘要（`AllocRecorderFrameBegin` 先判定后生成）；
  相机条目进入新帧时清零另外两个端点（`AllocRecorderPlan.CameraTouch`，含实际更新序列离线回归 41/41）；
  每帧 `gc0`/`heapDelta` 与 `wallMs`/`cpuMs` 统一在帧首边界采样。候选
  `build/EtgMultiplayerMod.dll` SHA256 `1F7F8E4CE62BB9CCA7EFADE49C82FC0EE7345D45FC92BDD99099512231A1CDDB`。
- 六轮固定弹幕 A/B（enemy-ring，双端记录仪候选对比，非“仅改客机”）已接受为记录仪自身开销的可测结果：
  回收帧与 >100 ms 帧数各降约一半，**收益是次数减少，不是每次减半**；p50/p90/p99/used 未分辨。
  未重跑。
- HP20 单轮定位观察：9 条 >150 ms 长帧（TSV 口径：回收 6、无回收 3），无回收三条全在开局 10.4 s 内；
  记录仪 20 条样本中 18 条 `gc0=1`、2 条 `gc0=0`——两套采样边界不同，不按近似时间合并。
  保留目录无全量 `frame-times.tsv`，全量分位数与帧/回收计数均为跑测方报告值。
- 仍未结案且**不升级为后续前置条件**：旧 671 ms 未归因；1000 心形控件对占用的贡献未测。
- 细节见 [L 轮记录](GOAL_TICKET_ROUND_20261019L-flight-recorder-gap-gc.md)；#23 保持 open，接回弹幕专项主线。

## 2026-10-18（T2 轮，用户中途暂停）：夹具血量结构性修复；#52 两轴退回修正

- 结构性夹具血量修复已落地并提交 `754fa90703e9b5858f5f4932e9c51dfc89705334`：Awake 只捕获
  (`tests/RealPlayProbe.cs:107`)、LateUpdate 逐帧无条件 apply (:214，不用 instancePhase 门禁)、
  Finish 统一还原 (:644)、唯一抬高入口 `RequestFixtureHealth()` (`tests/RealPlayProjectileInstance.cs:1397`)，
  26 处驱动的裸抬血全部改走该入口。独立复核（只读 + 隔离 worktree 编译 CSC_EXIT=0）确认
  「先捕获后抬高」是构造性事实、未转换的玩家抬血点 = 0。
- 同提交修掉 #52 两条确认缺陷：波簇间隔阈值 80→20；第一波期望中心改用 `waves[0].aimAtFire`
  （不再自比自），包装脚本补 NaN 守卫。
- **#52 两轴原生跑测均 FAIL_NATIVE**（冻结身份同上；Motion 45s/4 组、Performance 45s/4组×3样本）：
  失败全部落在 large 样本——瞄准只推动 7.47°，未达原版 30° 条件重瞄阈值，第二波中心与第一波相同。
  判定：**退回修正（第 1 次，票保持 open）**，票面评论 5004；失败点是夹具缺陷，产品是否重瞄本轮无证据。
- #57 / #59 两轴**未跑**（用户暂停）；准入与命令已核准，见
  [T2 轮交接](GOAL_TICKET_ROUND_20261018T2-settlement.md)。
- 需用新夹具行为重审的已通过票见交接文档第四节（A/B/C 三类）。
- 清理：删 `build/off52c`(编译临时副本 2,297,404B→0) 与 `build/t9-blue-shotgun-options-20261018T1522`(224B→0)；
  保留 `build/issue52-motion-20261018T1535`(56M) 与 `build/issue52-perf-20261018T1535`(59M) 作为票面证据指针，
  保留 `build/native49o`/`build/native49p`。`local/ttmp/` 本轮产物为 .json/.md/.py 原始回执（实测 27MB / 23 项，含 t5raw 原始 JSON；prune_local 执行只接受 .exe/.log/.cs，见 tools/prune_local.ps1:158），
  prune_local schema-3 执行只接受 `.exe`/`.log`/工具生成 `.cs`，**BLOCKED**：未清理，残留清单与用途见交接文档。

## 2026-10-18：21张卡住票的源码决策

本轮按用户要求只作决策，实时盘点215张open及21张“卡住了”，逐票结论见
[源码决策记录](issue-decisions-20261018.md)。该记录替代相同事项的“等待业务决定”，
不是产品改动、跑测通过或自动关票；原标签/失败/负责人和在途W1-W7所有权保持。
21/21已回写并逐字回读，评论4951至4971；源稿、身份和回执均在同批决策记录中。

关键结果：#38普通362号枪被误判为协同来源；#39普通230号枪的同Volley两模块
原本就是inverted=0/1，mirror=0不代表没有成对弹。本轮直接解析当前原版资源确认，
不再要求用户批准协同载体、降为单相或提供特殊存档。#30允许复用#31原版根及真实bank
作直接构造专项；#33接续已有WIP，#34复用已交付夹具；#61脚本寿命与碰撞终止分流；
#62完整80碎屑仍属范围，缺1发不得豁免，现有计数尚不能定为网络丢包。

#7新身份可入真正空席，采用角色原生起始装备/个人资源、主机模式，不复制队友库存；
#12后续目标保留原生Ark合法路线，由主机决定全队目的地，真正结束才结算，
本轮不改旧实现/验收记录，不让过去全流程阻断普通换层或#23。
其余12票按既有具名增量、六域定稿与分拓扑证据继续，不以整组未闭合阻止基础工作。
#12/#236的换层冻结仍需真实主线程栈，Steam/异地样本不能由源码补齐。
只在指定修正实际交付并新冻结后进入下一验证轮，不清零旧失败、不盲重跑。
本轮未编译/原生/部署，测试临时产物0B到0B；#17继续暂缓，未干预其他会话合并。

## 2026-10-17：枪械21票明细与夹具交付

用户要求的#215至#235文件级方案已逐票追加并回读21/21，包含改动文件、具体动作、验证入口、
结果处置与执行顺序；见[本批索引](gun-sync-fixtures-20261017/index.md)和
[夹具入口](gun-sync-fixtures-20261017/README.md)。只交付测试/文档，不改产品或原关闭条件，不接管在途W1-W7主线。

独立完整自检1848项、1378次准入，夹具/预加载器C#5编译均exit0，PS7 AST 4/4通过；
原生样本0，41个case不是41项原生通过。4个重连相关case只完成状态准备/交接，自动重连恢复仍未完成。
完整身份、首轮失败、最终验证及未覆盖见[交付回执](gun-sync-fixtures-20261017/delivery.json)。
两轮编译副本清理437326字节；两份重复catalog退役被策略拒绝，698516字节残留记BLOCKED，未绕过。
本轮未提交/推送，核对HEAD=origin/main为`6ba986dfe35b488df3b51a998d16c5db45d95b04`；他人WIP保留，#17继续暂缓。

## 2026-10-17：29票恢复明细已发布，#34夹具先行

用户要求逐票写明恢复方案，再给正在修复Issues的agent一份执行提示词；随后要求先写一份所需测试夹具。
本轮29票为#4–#15、#23、#25、#30、#33、#34、#37–#48，已逐票发表评论并逐字回读29/29，
原标签/state/失败记录未改。见[方案索引](issue-resumption-index-20261017.md)、
[发布回执](issue-resumption-publication-20261017.json)和[完整交接提示词](issue-resumption-agent-prompt-20261017.md)。
方案评论不是跑测结果；用户把提示词交给现有agent后才按各票前置复工，不由旧暂停/伞票模板一概阻止具名增量。

本会话另补#34 `chancebulon-ring` 独立夹具，复用#35原版20ring+1mouth构造，未改产品。
独立核验已完成：ring 35/0、mouth 7/0，完整49单元/18引用C#5编译exit 0（2条既有警告）。
清理可再生产物2502478 -> 0字节；没有本轮原生/同时间几何/性能通过，仍不可关票。
具体身份、核验和未覆盖见[#34夹具交付](issue34-ring-fixture-20261017.md)。
交付提交`23a38481dc8cdba0e54bc6af3880309a7c5330ea`已同步；#4总回执4039及#34交付4037已回读。
main既有#33 WIP和无关未跟踪文件保留，未干预另一会话的#53–#56等在途工作；#17继续暂缓。

## 最新执行点（2026-10-16，四票开发交回齐备，已暂停）

本次用户恢复逐票后又明确：**目前分配出去几个任务完成就暂停总结**。#31、#32、#35、#36四个后台实现代理已交回，现已暂停；不再领取新票，不派原生测试，不自动恢复卡住票。本条覆盖下方旧暂停时间点和旧派单。

接管实测 HEAD=origin/main=782a8894b938cba9474509a4172cfacdc7cb255d；本轮四票只做实现与开发验证：#31开发编译exit0并验证具名序列化；#32修CS0052与首发绑定，开发编译exit0；#35开发编译exit0、选项7/0；#36捕获替身13/0、选项60/0、开发编译exit0。均无本轮原生冻结/样本，不新增通过或关闭。完整回执与清理见[本轮暂停检查点](pause-checkpoint-20261016-resume.md)。本节及暂停检查点随本次文档提交保存；原实现WIP和build证据仍在原工作区、未提交，不整树暂存。

停用 zcode/pi/旧Orca，原生同时一票的后续规则不变。#30/33/34继续卡住，#31仍是1901第一次退回，#17暂缓。

**下次同一Goal的接续点**：本次暂停仅限当前会话；用户在新会话重发原逐票提示词即按实时现场恢复，先接#31→#32→#35→#36已交回开发工作，不重做旧实现。代码仍未提交，须先限定提交同步、新冻结，再由独立方跑原票命令；#31只剩第二轮机会，卡住#30/#33/#34不自动恢复。具体文件边界与本地回执见上述检查点末节。

## 最新执行点（2026-10-16 20:29，按用户要求全部暂停）

用户最后要求“全部暂停，然后保存进度吧”，随后仅要求“继续总结”。**不等当前四票完成，不恢复实现、补修、重编或原生，不再领取新票。** 本节覆盖下方旧派单、zcode排期和“待派跑测”描述；详细现场见[全部暂停检查点](pause-checkpoint-20261016.md)。

- **实现均未提交、未冻结、未原生验收**：暂停前 HEAD=origin/main=`0d1fbef1fda5df94ce1ba41cd0e19dec3f745feb`。本次仅保存AGENTS规则和暂停文档，不把半成品当已接受候选，不新增通过/关闭。
- **#31** 仍为[评论1901：第一次退回修正](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/31#issuecomment-1901)。两个测试文件有未提交修正，无最终实现回执、无第二轮原生；第二次仍不过即卡住，不能第三次。
- **#32** [评论1902](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/32#issuecomment-1902)旧备单仍作废且从未跑测；新的CrazySpin DTO为未提交半成品，最新完整开发编译报 `tests/RealPlayBulletKingCrazySpin.cs:75 CS0052`，已停止，不继续修。
- **#35** mouth独立入口及接线已落盘但未提交、未验收；完整47源编译曾exit0，随后因#32 CS0052变为exit1。7项选项/序列化离线检查通过，无原生样本。**#36** 零发/压力分离修正为半成品；options 60/0、抽取回调引擎替身exit0，完整开发编译曾因#31当时匿名根Add报CS1502/CS1503，无最终重编、无原生。
- **卡住票不自动恢复**：#30[评论1890](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/30#issuecomment-1890)、#33[评论1907](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/33#issuecomment-1907)、#34[评论1908](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/34#issuecomment-1908)，均open。#35共用完整20 ring+1 mouth不等于#34独立通过。
- #35/#36后台代理已TaskStop停止；#31/#32精确Ctrl+C后显示PowerShell提示符，旧Dispatch已abandoned、Task为failed/cancelled:user pause，**不是原生失败**。用户所有PTY仍retained/user_takeover，未关闭、不冒称退出；#34用户终端退出未知。查无EtG/csc/dotnet/MSBuild/RealPlayProbe进程。
- 所有未提交/未跟踪文件保留，不整树暂存。`RealPlayProjectileInstance.cs`中#36仅一行路由增量，其余#33半成品不整文件夹带；runner混合hunk以后提交需 `refs #35 refs #36`。本地差异与23份测试文件身份见 `build/goal-ticket-sweep-20261016/pause-tracked.patch`、`pause-state.json`；这些不是原生冻结身份。暂停阶段无新增删除，local/、正式插件、资源、存档、配置及.codegraph未动，旧清理BLOCKED残留如实保留。
- **不再调用zcode**。下次仍可用相同Goal，先读本节、实时Gitea与git现场，不续旧Task/Dispatch。后续实现与独立跑测使用不同后台代理；实机同时仅一票，先提交同步再新冻结。#17继续暂缓；本次不推进#37或新一批。

## 历史执行点（2026-10-16 晚，Claude Code 会话因额度暂停）

本节覆盖下方旧执行点中 #31/#32 的「待派跑测」描述；其余旧记录仍是历史事实。下次会话用同一 Goal 提示词接续，先读本节。

- **#31 已贴「退回修正」**（[评论1901](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/31#issuecomment-1901)，第一次退回，保持open，只剩一次修正机会）。被测54827ce7/DLL `25F59EFE…DD0`，三条命令均exit1/FAIL_NATIVE；原生实际发出24发原版SmokeBullet并采到逐帧位置。三处夹具缺口：①证据JSON用 `fsSerializer` 序列化匿名类型只写出 `$type`（`tests/RealPlayBulletKingInstance.cs:441-461`、`tests/RealPlayBulletKingPattern.cs:197-208`），外层 `test_bulletking_homing_ring_pattern_native.ps1:83-104` 必然失败；②根脚本先 `Initialize()` 后登记（`RealPlayBulletKingInstance.cs:317-318`），同帧Fire记成unbound；③寿命检查要求每发活满600帧，把正常HitRigidbody判失败（`:359-363`）。**下一步：实现方只修这三处→新提交→重新冻结→全新跑测方跑原三条命令**；第二次仍不过即贴卡住了。
- **#32 旧备单3d139fd作废、从未跑测**：`tests/RealPlayBulletKingCrazySpin.cs:379` 同样匿名类型序列化（空JSON），第280行同类Initialize先于登记。须与#31同样修正后另冻新候选再跑测，不补记失败/通过。
- **#33 实现方中途被停，主工作区留未提交、未编译、未验证的半成品**：改 `tests/RealPlayBashelliskPressure.cs`、`tests/RealPlayProjectileInstance.cs`、`tests/projectile-instances/bashellisk-side-wave.json`；新增 `tests/analyze_bashellisk_side_wave_geometry.ps1`、`tests/test_bashellisk_side_wave_geometry.ps1`；另有g197遗留 `tests/test_bashellisk_side_wave_pressure.ps1`、`tests/test_bashellisk_side_wave_pressure_options.ps1`、`tests/test_projectile_case_wave_mutations.ps1`。目标：补完压力入口（Motion/Performance分离）＋A/B同机时钟的主客机同时间几何对照（误差/瞬移/额外回拉计数）。下次先 `git diff` 审阅，决定续写或丢弃，不要直接当已完成提交。
- **#34/#35、#36 实现方刚启动即停止，未产出任何文件**；对应worktree已移除。#34/#35可仿照#31库存原版根构造路线（实测能发弹），#36须先查g188为何0发/观察窗0.01s。三票都不要沿用上面的匿名类型序列化、Initialize先于登记、要求活满寿命三种写法。
- #30 维持卡住了（评论1890）。#17及伞票#4/#8/#23/#25不单独领。#37–#121尚无入口实现，按票号顺序领。#5–#22为同步组/记录类，排在专项票之后。
- 本会话写代码与跑测分开：实现与跑测都用 Claude Code 后台子代理，主控只负责提交、冻结与清理。实机同一时间只跑一个。冻结辅助流程：HEAD=origin/main且无已跟踪改动 → `tools/build_review_candidate.ps1 -RetainCandidate` → `git clone --depth 1` 到游戏根 `etgm-native-candidate-<短SHA>-<时间>` → identity.json写入 `build/issue<N>-<标签>-freeze-<时间>/`。
- 清理：#31证据290文件19920645B已核SHA迁入 `build/issue31-round1-candidate3-20261016-174315-evidence/`（含archive-map.json，迁移不算回收）；快照54827ce7共2055文件55001860B→0，快照3d139fdc（未跑测）共1764文件35072040B→0。旧 `etgm-frozen-issue30/31` 两树含local，仍BLOCKED未动。local/未动，无EtG进程。
- 同步：`3942ba5`（docs，refs #31 #24 #26）已SYNCED；本节所在提交另见git log。

## 最新执行点（2026-10-16 首批五张已定状态）

- 当前用户规则：每张票/每次重测均新开独立 zcode；完成并结算后立即释放、关闭、核对退出。不复用实例，不设主控审计轮，不新增关闭条件，结果按 Gitea 跑测贴纸机械跟进。
- **并发按验证类型分档（用户最新修订）**：原生双端、真起游戏或 Native 模式同一时间硬上限1，绝不并发；纯离线入口可以同时开多个全新zcode，每个绑定独立票号/用例、全新独立build子目录，互不覆盖、各写各的Gitea票面。一票一轮不是所有终端总数上限1；离线结果仍不得冒充原生通过。
- **#32 还欠实现→入口已接通，只欠原生跑测**：原版普通 `BulletKingCrazySpin1` 配置选择器、`default_novfx` 真实弹体，29×6发（每6逻辑帧、37度）及末64发速度8，单组238；另有8组重叠Performance，不替换Hard分支、不删弹/特效/伤害/碰撞。新增 `tests/test_bulletking_crazy_spin_native.ps1`，本轮完整夹具开发编译exit0、PS解析0；只编译未跑原生。编译临时生成物957501B→0B，保留 `build/issue32-implcompile-20261016/compile.ps1` 与 `compile.log`，无本票通过结论。已提交 `3d139fdc3f872ef4be9a8a0d7d96431b8b9ec890` 并冻结 DLL `426B4A5855CDD09151AA4B4392AA70C627C8AABBB492781DDBB08A1501CEE1BB`；[首轮备单](issue32-round1-task-20261016.md)尚未派发。只读原生输入 `etgm-native-candidate-3d139fdc-20261016-172724` 为1764文件35072040B，无local/.codegraph复制，身份见 `build/issue32-freeze-20261016/identity.json`。#30实机位和#31备单身份不动。
- #24/#26/#27/#28/#29 均由跑测方直接「通过」并关闭。完整身份、回执指针、未覆盖见 [批次01](batch-specialists-20261016-01.md)，评论1848/1845/1861/1865/1875。只结这五张专项，不宣布 #23 整体通过。
- #29 `task_5a26698fa676 / ctx_a9db8e32d8e5` 已 succeeded/completed/settled，release=`released/closed_agent_terminal`；终端 `term_ceb5479b-54eb-4027-a33f-5f881d3372c3` 已核 `exited`。此前 #26/#27/#28 本轮终端也已关闭，不复用。
- #29 旧候选一从未执行；已退役9份复制输入408992B，目录412941B→3949B原身份记录（另保留轻量退役回执），见 `build/issue29-prepared-v1-inputs-20261016-153600/retirement.json`。实际通过的是候选二，不把旧备单补记通过；未动 `local/`。
- **#30 第一轮退回修正**：[跑测方回执1882](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/30#issuecomment-1882)。原版源码核验通过；两条原生命令均在实际选择器查找失败，未取得发射/轨迹/性能样本，不关闭本票。原被测源码 `98fb2d44075d96adc07d0202b50e9aa9d6407a63`、DLL `2046CE2697BB34322C56EE2B7A3E33C1451BB50319319257E02BCD89ABC7982E`，不改原身份或回执。
- 原跑测 `task_e8860992e4ea / ctx_c3b5ecede1c3` 已 completed/succeeded/settled，release=`retained/user_takeover` 后按用户授权关闭 `term_2cb325df-0381-4e79-b64d-a91106f5d55c`，已核 `exited`，不复用。
- **#30 第二轮卡住，挂起不再重试**：[跑测方回执1890](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/30#issuecomment-1890)。原生实际遍历已见CrazySpin等9个子行为，但没有HomingRing1；两命令仍0弹丸/轨迹/性能样本。由跑测方直接贴BLOCKED/open，需用户决定是否突破一次修正上限；本主控不自动恢复。被测4715a118/C0CA身份及原manifest不改。`task_95f95e8ee7d2 / ctx_a5e2dffd67a5` 已 completed/succeeded/settled，release=retained/user_takeover 后按授权关闭 `term_1635f034-65ed-431f-901b-2187c3694a34`，已核exited；消息delivery_44fd38660271已整批确认，待处理0。
- **#31 候选三已提交冻结，只欠跑测**：[首轮交单](issue31-round1-candidate3-task-20261016.md)，源码 `54827ce77381167f46f140da413be6f9773b6f2c`，DLL `25F59EFE308E82F49819A835858660962FEEEEC3F3FBF8243BDF1F7B71D66DD0`。本票直接调用库存原版HomingRing1/真实bank，不再添加必须位于当前Boss攻击菜单的前置；不自写Top/轨迹/伤害/碰撞，不恢复#30。独立原生输入 `etgm-native-candidate-54827ce7-20261016-174315` 为1765文件35081215B，无local/.codegraph；旧70039/4715备单均未测试。开发编译958013B、产品构建3957964B/4文件临时物均已清零；Natural/Blank/Performance三命令交全新zcode直接定状态。
- **#30 R2退役已执行**：关闭实例、核无消费者后，原快照61340668B→0，删除不再用的复制输入58422231B；2918437B轻量证据比SHA迁入 `build/issue30-round2-20261016-165254-evidence/`（移动不计回收），保留archive-map及 `build/issue30-round2-archive-20261016/retirement.json`。原manifest未改，local/正式文件未动。该4715快照及#31候选二不再可原样回放，不伪称曾测试。旧R1两棵含local的树仍BLOCKED，不混称已清。
- **#31 旧备单未派发、未测试**：[原备单](issue31-round1-task-20261016.md)，源码 `70039dcfcd9423d10231efc9c4dd6f4f0af7238e`。其共用旧选择器已由#30第一轮证明缺口，因此不派旧候选；从修正提交重新冻结后再进入测试位，不把备单记为原生失败或通过。
- **旧冻结树退役清理 BLOCKED**：两树含 `local/`，未绕过 prune_local 策略，未删除任何源副本（原合计210533736B）。#30轻量结果156文件3408722B已逐文件比SHA迁入 `build/issue30-round1-20261016-154134-evidence/`，见 `archive-map.json`，原manifest不改；移动不是回收。旧#30树103542269B、旧#31树103582745B仍保留，见 `build/issue30-round1-archive-20261016/retirement.json`。冗余Orca别名688afcc1暂无移除接口，登记元数据清理也记BLOCKED；没有活跃跑测终端。
- 2026-10-16 Orca runtime 从 `c033fd61-37eb-438f-8b21-9208467c7ec5` 重启为 `aa63de71-2417-4517-be6f-f1cbe9316e6a`，首次#30启动因丢失consumer绑定被拒且无新worker；核旧run仍归本主控后，仅重新绑定原 `run_ca9ca65cbe24`（generation3）再启动上述唯一实例，没有重复工作者。

下方保留旧执行记录；与本节冲突时以本节、最新用户指令和实时 Gitea 为准。

## 逐票定状态（2026-10-16 当前用户指令）

每轮一张专项票，按票号领取，排除 #17 与伞票；优先已有固定用例、独立命令和关闭条件的票。
本轮 #24 `enemy-scripted` 为「只欠跑测」，冻结 HEAD/origin/main
`359784a7f578101c4b6b7cc74e99d2279d19587d`；候选 DLL
`local/issue4-20261016-041652853-6b3535e5/EtgMultiplayerMod.dll`，SHA256
`327D4EED873AD13489B1B3B9E79C6E907135D5B7C2E05D0B0ED2A37CF8C5AC42`。
实际遗留测试改动冻结不覆盖，身份由跑测回执逐项登记。
任务书 [#24 本轮任务](issue24-round1-task-20261016.md)。独立 zcode 跑测方
`task_d800ec6d608c/ctx_cb721f92a618`，命名终端
`term_3a850b46-6622-4b1a-afeb-7a6dc001c8cb` 已实际读取该任务书，开工已核。
跑测方已交 **ACCEPTED（通过）**，回执 [#24 结果](issue24-round1-20261016.md)。
主协调只按贴纸关票，不新增审计或改写回执边界；原生240发、双端峰48、15秒负载，
轨迹截断与未做跨端逐点比对仍按回执保留。清理71666210B→51991997B，游戏均已结束。
原 Dispatch 已 completed/succeeded；release 返回 retained/user_takeover，processAction=none，
保留该用户所有终端，不强关、不复用旧生命周期。
用户随后要求派发后继续下一票，不同步等候。#26 `enemy-stop-go` 已领取，票型「只欠跑测」，
独立 zcode `task_52debb432439/ctx_69adee3a26fe`、终端
`term_1ec00749-6581-4ef6-8e72-3156ca3f3ba0` 已实际读取
[本轮任务书](issue26-round1-task-20261016.md)。准备已完成；#24 结算后已通过
`msg_103b10b2b3fd` 的回复授权 #26 独占跑测位，按两条原命令跑测。
#27/#28/#29 按票号预领为只欠跑测，排在 #26 后；协调方不等候、只在自然检查点收回执。
输出仅为两个全新 build/issue24-round1-20261016-134123-{offline,native}。
跑测方按票面定「通过 / 退回修正 / 卡住了」，主协调机械贴票，不设独立审计轮、
不加验收条件、不启用外部复核；实现与跑测均由不同 zcode 承担。每票最多一次修正重测，
第二次仍未通过转卡住并挂起；每五张票写批次小结并同步后继续。
夹具增血按本轮用户修订等价正常难度验收，仅记录数值/作用范围，不削弱伤害碰撞权限。
旧 g197 已 failed/operator_close、原终端 observation=exited，不恢复旧派单；
其未提交文件保留，下面“进行中”的段落仅为旧检查点，不是当前所有权。

## 独立探索补票（2026-10-16）

按用户要求，另一会话继续修同步；本探索会话仅补40张开放票 #37-#76。
见[源码发现索引](issue23-source-discovery-20261016.md)：28个具名弹体/攻击/模式，
另12个具体组件仍待武器/Prefab绑定；43源身份、独立测试ID及验收设计已登记。
全部测试尚未实现，未改产品/测试、未构建或运行游戏，不增加现有7个源码用例
或原生/压力/完成数。新票不是 #25 当前修复的前置，#17继续暂缓；
下方另一会话的主路径状态与文件所有权不变。

## 最新工作方式修正：停止钻牛角尖

用户于2026-10-16明确指出主协调把局部细节不断扩成整个任务、反复提高审查要求，
却让尚不存在的基础能力空缺。主协调承认本轮出现了这一问题。
原话及执行要求已写入[AGENTS.md](../../AGENTS.md)的“防止钻牛角尖”节。
发现继续追边界、二次或链式情况时，直接承认并放下，不解释细节为什么也重要；
先看更重要且尚未存在的基础能力。已派g166/g167不再追加边界验收，
收束必要主路径；下面旧派单的扩展清单不是必须逐项追完的前置条件。
已知失败/未覆盖照实保留，不因放下而改成通过。

## g197进行中：补原版WaveBullet独立压力入口

上一轮g196没有代码进展，本轮不再恢复其资源调查。基线`359784a7f578101c4b6b7cc74e99d2279d19587d`，
选择资源和原生单次发射均已有证据的#33，补重复原版齐射及低开销帧耗时入口。
任务书`local/issue33-pressure-g197-zcode-20261016/task.md`；
zcode `task_c2d069f9e7c6/ctx_53a8bc805040`已实际CodeGraph读源，
终端`term_ea55966a-cb6e-4056-863a-f33fe454783b`，开工已核。
运行时随后标记`retained/user_takeover`，不强关或重启该终端；Dispatch仍在执行。
仅修改列明的测试文件；主协调独占原生、docs、Issue、Git。
主协调旧单次options基线216/0，纯内存0产物，不是新的原生通过。
旧单次入口和产品g179保持不动；当前尚未新增原生/性能通过。

## g196已停止：螺旋弹入口未实现

基线`d9a4b56fc995d44d09a161fce7e513fc7744968f`。本轮选择#39后，
主协调又让离线资源调查挡住了入口实现，已明确承认在钻牛角尖并收住。
zcode `task_c7011b5826b1/ctx_a347c4d42003`有实际读源和扫描，但没有测试代码交付；
收束提醒未证实被消费，主协调的interrupt输入使zcode退出130。
worker-stop回执为failed/alreadySettled，release=closed_exited_terminal；
`term_1cb065df-95aa-40ae-a490-385aa1eb4339`已确认exited，无待释放工作者。
没有重启、替补或新实机；`helix-inverted-phase`仍未实现，#39继续开放。

`build/issue39-helix-g196-zcode-20261016`仅有未核验的扫描候选。
清理命令在创建进程前被策略拒绝，28文件678041B到678041B，删除0，BLOCKED；
不重试或换方式。候选记录与生成脚本有后续核实用途，其余26份为待清临时残留。
任务与主协调失败记录在`local/issue39-helix-g196-zcode-20261016/`。
产品仍g179，src/tests未改，无新增资源、原生、压力或完成通过；Goal仍未完成。
不恢复该扫描链或g195边界，不把资源盘点变成#23/#25主线的前置。

## g193至g195：普通队友弹已有局部原生样本

g192已同步`2d6c27298e7d5c8f68c168480cb184cddc748916`。
g193已接入真实双方轮流开火及既有local/teammate观察；主协调独立选项29/0、
场地101/0、共享观察40用例483/0，观察6生成物已清。
原任务及同终端的瞄准补线跟进均已结算，ctx_7bdd7f64252f已释放，
term_a3d306a0-c77e-420a-8ff7-312ac5ec6e0f确认exited，两delivery均ack；
无本轮实现工作者，不重做旧红项或新增边界矩阵。

g194同g179/default/Motion、Count12脉冲、15秒及FixtureArena已实际启动双端，
但B停在进层加载后FRAME_HEARTBEAT_STALLED；双方均无用例结果、帧表或轨迹TSV。
两端28192/38528已退出，FAIL_NATIVE/childExit1，不是队友开火或流畅通过。
native22474124到3419093B、132删除/81保留逐项核同；正式5文件不变，
Analytics缺8条/元数据3条及16089685B恢复备份保留，不称隔离成立。
详见[g193/g194记录](issue23-projectile-motion-20261015.md#g193g194队友入口已接入首次原生停在加载)。

g195同g179/single/Motion、其余输入不变，双端实际进入同一场地，
A/B发射6/5发，对端分别记录全部对应ID且均排空。
B的第12回合无产弹，FAIL_NATIVE/childExit1；不追这个空回合或放宽失败条件。
B导出2135行，含5个本地/6个队友ID；A缓冲1791行未导出，不算有效轨迹。
独立复算B队友476个位置无反向步进，131组收包前后位置改写0；
仍有驻留步，且缺A源端逐帧，不能称完整流畅或双向几何通过。
原始phase2双方各911帧，p99=21.344/23.0035ms，最大26.9167/28.3015ms；
只是普通枪弹、single/Motion诊断，不替代默认性能或#25压力。

g195两端34796/46476已退出，native22520782到3363404B，
185删除/93保留逐项核同；正式5文件不变，Analytics增4/元数据3，
16088513B恢复备份保留。详细身份与算法见
[g195记录](issue23-projectile-motion-20261015.md#g195普通队友弹单线程诊断)。
先保留现有失败与样本，不补跑追齐缓冲、不追加普通枪弹边界；
下一步继续弹幕主线，优先补尚未存在的高级弹种专项能力。
不改产品/采样器、不新开dsh/OMP/pi；#23/#25/Goal开放，#17暂缓。

## g192：同场地轨迹已取得，队友样本仍缺

当前g179/default/Motion、512乘5波、15秒及FixtureArena已实跑，双方实际场地一致，
五波/四次重叠、完成交换及排空成立；childExit0，仍为NATIVE_OBSERVED_REVIEW_REQUIRED。
既有分析器从双端各100000行中确认A/B为69/23个圆环ID：
半径误差p95约0.000020/0.000404，相邻间距误差p95约0.0000083/0.0000106，
抽样反向步进均0，偏大步进0/23。仅前24状态且触及行数上限，
不是完整圆环、同时间全阵列或队友通过；不继续逐个追这23次步进。

原始phase2 A/B为890/902帧、15.0491790/15.0489417秒、峰1535/1454；
p99=42.5473/23.6189ms、max159.3773/76.7069ms，超过50ms为6/2帧。
2560目标均收包、创建2559，创建延迟p99=267.63ms；Motion不作无观察开销性能对照。
双端已退出，native73929519到54903124B、163删除/94保留逐项核同，
清理后新增4080B分析结果；正式5文件不变，Analytics实际差异及16089685B备份保留。
详见[g192记录](issue23-projectile-motion-20261015.md#g192同场地默认线程圆环轨迹)。

主线仍缺可重复的队友弹幕实机样本，下一步复用真实玩家发射与既有Motion队友通道，
缺少独立驱动时交zcode补齐；不再修采样器、场地或追单个漏创建目标。
本轮未改产品、未永久部署，无活跃实现工作者；#23/#25/Goal开放，#17暂缓。

## g190/g191：默认线程重压力样本已取得

g190已接通显式`-FixtureArena`，只让enemy-ring/Native复用已有T00ARENA33，
默认关闭，不改变产品、图形线程、负载、伤害碰撞及#33/#36入口。
主协调独立场地选项92/0、实例选项216/0、观察回归40用例483/0，六输入稳定。
zcode `task_26255983ada6/ctx_bc48b5538a64`已结算释放，
原终端`term_5fb0b007-c2a3-4b19-823b-abf79f3dd80a`确认exited，delivery已ack；
当前无本轮实现工作者，不重新派发。

g191用当前g179、default/Performance、512发乘5波、15秒script-overlap实跑。
两端实际场地身份一致，五波各512发、四次实际重叠、完成交换及排空成立；
childExit0，外层仍NATIVE_OBSERVED_REVIEW_REQUIRED，不是流畅或整票通过。
原始phase2 A/B为900/902帧、QPC15.0486114/15.0482658秒、峰1536/1262；
最近秩p99=40.8897/23.6206ms、最大77.4805/73.9394ms、超过50ms为6/1帧。
目标2560均收包，客机创建2559，收包至创建p99=133.05ms、最大135.49ms。
未创建ID386如实保留，不把它扩成新边界任务；本轮没有Motion几何或队友样本。

g191双端已退出，native22521437到3493694B，163删除/90保留逐项核同；
正式5文件不变，Analytics新增8条及元数据3条变化，16088513B恢复备份保留，
不称隔离成立。观察回归6生成物已清；工作者local记录292745B保留，
其任务目录外build输出及Bash路由偏差单独记录，不冒充主协调核验。
详见[g190/g191记录](issue23-projectile-motion-20261015.md#g190g191确定性场地接线与默认性能样本)。
下一步用既有同场地default/Motion入口取得圆环轨迹，不重写采样器或追旧驱动等待。
g189自然层失败未修复；产品仍g179未永久部署，#23/#25/Goal开放，#17暂缓。

## g186至g189：选择器已结算，默认性能仍停在加载

g186/g187已完成选择器与默认Bullet正常检查，主协调独立回归为19项检查、
6用例、1 fail-first对照、0失败，现有options60/0，六输入SHA稳定。
两任务均已结算，原终端已释放并确认exited，delivery均ack；当前没有本轮工作者。
不再追加选择器、默认Bullet或TEMP边界审查。

g188使用当前g179、default/Motion、legacy单波，真实编译并启动双端，
已从普通BulletShotgunMan的顶层ShootGunBehavior取到选择器、生成actor/bank。
随后仍FAIL_NATIVE/childExit1：记录的目标弹数0/5，B无副本；
请求15秒但A约0.05秒内已发完成收据，不是15秒有效样本，也未判定未发射或未捕获。
先放下该发射入口的下一层，不把它升级成整个主线。

g189转回#25，以同g179、default/Performance、512乘5波、15秒script-overlap运行。
双端启动后B在加载层时FRAME_HEARTBEAT_STALLED；A/B22636/25044均已退出。
两端帧表只有表头，均无projectile-case结果或phase2数据，不能给出负载、QPC或分位数。
默认线程性能样本仍缺失；下一步从本轮已留日志/小型stall.dmp处理实际加载主路径，
不原样重跑、不改single冒充默认性能，也不细分g183的23次步进。

两轮原生已即时清理并逐项核验：g188 native21934815到2936166B，160删除/94保留；
g189 native22395011到3417367B，131删除/79保留。正式5文件均不变；
Analytics实际差异及16089099/16089685B恢复备份保留，不称隔离成立。
另四个g186/g187离线目录20份重复源94702B删除被策略拒绝，99289B保持原样，
记BLOCKED、不重试。完整身份与证据见
[g186至g189记录](issue23-projectile-motion-20261015.md#g186至g189正常选择器结算与默认性能加载失败)。
产品仍g179未永久部署，#23/#25/#36和Goal开放，#17暂缓。

## g184/g185：阵列分析已结算，选择器失败原记录

g184只修目标筛选和同帧wave/ordinal相邻配对，主协调独立自测10/0，并对原g183
轨迹成功生成全新的`native/ring-review.json`。305个源端圆帧，A/B相邻对6710/2970；
半径误差最大0.00006561/0.00159543，采样内无反向步，但B在frame1164仍有23次
偏大步进，最大0.273436单位/约13.4ms。只接受部分轨迹分析，不是整环或流畅通过。
g184已worker_done、release=closed_agent_terminal，原终端exited、delivery已ack；
误写根目录的报告已按原SHA原样移回任务目录，不扩展该偏差的审查。

g185以同g179、default/Motion、legacy五发单波、15秒实际启动双端。
两端已进入T00ARENA33且场地身份成立，随后都因
`no EnemyDatabase prefab configures the original selector`失败，未发出目标五发；
外层FAIL_NATIVE/childExit1，A/B36288/44136均已退出。此轮不再是层加载失败。
native21619546到2666455B，148删除/92保留逐项核同；保留冻结RedShotgun源和最小失败。
正式5文件不变，Analytics缺8/增4/元数据3及16089685B恢复备份保留，不称隔离成立。

g186当时交付选择器修复，但默认Bullet两处检查与TEMP删除校验尚未落实；
原报告及自报16检查/编译门保留，不作为原生通过。
同终端随后复用给g187收束上述两项，现已独立回归、结算释放，详见上节；
不再持有文件，也不按此旧段重新派发。
产品仍g179/`327D4EED...F8C5AC42`未永久部署，#23/#25/#36及Goal开放，#17暂缓。
详见[g184/g185记录](issue23-projectile-motion-20261015.md#g184g185阵列分析结算与红霰弹选择器缺口)。

## g183：缓冲采样已实机导出

g182已交付并结算释放，原终端确认exited；主协调独立Motion回归188检查/0失败，
9输入仍核同，41列固定合同不变。采集期保存数值、结束导出，未改产品或采样上限。
g183沿用g179候选、single/Motion、512发乘5波及15秒script-overlap，
双端正常结束、childExit0；各100000行均完整导出，原生钩子/导出路径已实际执行。
目标创建2559/2560，ID404在源端仅存活1帧；收包至创建p50=35.03ms、
p99=402.07ms、最大406.64ms。g180旧采样对应2218/2560和p99=3743.69ms，
观察干扰明显降低，但仍不是默认性能或流畅通过。

原始phase2 A/B884/901帧、QPC15.0490586/15.049874秒，峰1534/1526，
p99=44.2458/26.2670ms、最大158.7449/82.6874ms、超过50ms为6/1。
采样范围内同步包前后位置写入0，不是全量几何或队友通过。
g183已即时清理native75273093到56001675B，160删除/97保留逐项核同；
正式5文件不变，Analytics缺8/增8/元数据3及16089685B恢复备份保留，不称隔离成立。

原圆环分析器把非目标ID19混入拟合而失败；主协调按真实source_created筛选后，
已有305帧能拟合圆心约(175,21)，无需重跑游戏或继续改采样器。
当时派出的zcode g184现已交付、独立验收并释放，见上节；不重新派发。
#23/#25/Goal开放，不增加原版实例完成数、不恢复#17。
详情见[g182/g183记录](issue23-projectile-motion-20261015.md#g182g183缓冲采样交付与原生对照)。

## g181：无逐行 Motion 时创建等待回到百毫秒，先处理采样热路径

同g179候选、single、512发乘5波、15秒script-overlap，仅切为现有Allocation观察。
主协调原始事件复算目标创建2559/2560，未创建ID404只活1帧；另有非目标ID19。
目标收包至创建p50=67.52ms、p99=170.95ms、最大186.01ms，
不再出现g180的数秒等待。两种观察模式不同，不据此宣称产品性能通过。
g180客机Motion恰在frame1254封顶100000行，下一帧起创建明显加快；
原采集在产品调用内逐行格式化/写TSV，先移除这项观察干扰，不调整产品预算。

g181双端退出、childExit0、外层REVIEW_REQUIRED，四次实际重叠并完成交换/排空。
原始phase2 A/B892/899帧、QPC15.047624/15.048633秒，峰1536/1308，
p99=44.8483/27.0135ms、最大90.7834/97.7391ms、超过50ms为5/1。
native39591606到20325411B，160删除/103保留逐项核同；正式5文件未变，
Analytics缺8/增8/元数据3及16089685B恢复备份保留，不称隔离成立。

zcode g182 `task_949441992902 / ctx_8131392469f0`已实际读测试/CodeGraph，
终端`term_3603df63-03a8-4d13-9a0a-e70d10b4cc4c`；任务书
`local/issue25-motion-buffer-g182-zcode-20261016/task.md`。
仅拥有Motion采集文件和新增聚焦回归，改为有界数值快照、结束后导出，
保持列合同、时间与采样上限；主协调独占实机/文档/Issue。
初始Bash只读路由偏差已由`msg_f05a9ae5a734`要求纠正，未抹去。
本段为派单时记录；现已交付、独立回归并用于g183，结算退出见上节。
不追加异常矩阵；#23/#25和Goal仍开放。详情见
[g181记录](issue23-projectile-motion-20261015.md#g181观察模式对照与motion热路径)。

## g180：池化已实机证实，创建长延迟仍在

g179已完成普通副本的原生池借出/归还，归还只恢复本次实际禁用的组件，
删除推测复用计数；未改配额、伤害、碰撞或特效。主协调独立创建回归23/0、
运动回归18/0，输入稳定；304源/8019148B全量构建通过，三次围栏无漂移。
当前产品候选为`327D4EED...F8C5AC42`，未永久部署。
g179 `task_9fdf7f021bcf / ctx_a41e743d47e8`已结算，
release=`closed_agent_terminal`，同终端退出及delivery ack已核；本轮无实现工作者。

g180使用与g177相同的single/Motion、512发乘5波、15秒script-overlap。
双端正常结束，childExit0、外层REVIEW_REQUIRED。客机原始轨迹中19个对象ID先后
对应不同目标网络ID；g177采样中为0。这是已观察到的真实复用，不是全量复用率。
但2560目标中仍有342发未创建（g177为389），收包至创建p99仍3743.69ms
（g177为3904.79ms）；不能把池化当作全部延迟根因或声称卡顿解决。
原始phase2 A/B867/898帧、QPC15.048/15.049秒，峰1534/1090，
p99=77.5545/26.5166ms、最大143.8340/78.4189ms、超过50ms为9/4。
Motion每端100000行封顶，不是完整几何或默认性能通过，#23/#25及Goal保持开放。

g180 native75082195到55825527B，160删除/97保留逐项核验；正式5文件未变，
Analytics差异及16089685B恢复备份保留，不称隔离成立。
g178越界报告已原样移回任务目录；旧run1至5原始失败已丢失，不补造。
详情及完整候选身份见[g177至g180记录](issue23-projectile-motion-20261015.md#g177至g180池化主路径已接通)。
下一步处理最初几波的创建等待，不追加池化边界矩阵，不恢复#17。

## g176 收尾：默认性能入口未进入测量

在同步基线`7337b2e265afae1da9d1708909d7241744d928ad`上，g176使用g137、
default/Performance、enemy-ring、512发、15秒及script-overlap；A在加载层时
`FRAME_HEARTBEAT_STALLED`，未取得phase2或性能样本，不作为g171的性能对照。
两端已退出；native运行副本22164673到3349150B，128项删除、79项保留逐项核同。
正式5文件不变；Analytics元数据变化及16088513B恢复备份保留，不称隔离成立。
未改产品、未新派工作者、不重复相同失败启动。详情见
[g176记录](issue23-projectile-motion-20261015.md#g176默认性能入口未进入测量)。

## 当前断点：g171 已复算，#36 停在原生测量前

本轮起始同步基线`5e1635dcd2bd88708ddbaf55898b342dcf22bb6c`，产品仍g137。
g170已结算、release=`closed_agent_terminal`、同终端已确认退出，delivery已ack。
主协调独立完整probe编译42源/18引用通过，观察回归40用例/483检查/0失败；
两者输入稳定。g171已实际运行512乘5波的script-overlap/C1诊断，双端正常结束，
四次实际重叠转换。独立复算A/B phase2为893/900帧、15.048/15.047秒，
峰1536/1211，最近秩p99=43.2594/25.8709ms、最大91.7673/86.2414ms，
超过50ms为6/1；并非默认性能或整票通过。
C1是2265组匹配的LeaseQuery/LeaseReply，每组每端解码两次，不能将4530解码当成4530个包。
原始帧及包表已核，下一步优先客机可见生成延迟（收包至创建p99约169ms），不恢复#17。

g172红霰弹人单波在启动前失败：wrapper外层`$VolleySize`未赋值，
原始runner.log为`Missing an argument for parameter 'ProjectileCount'`，childExit1，
没有native目录、没有启动游戏。旧49项options绿色未覆盖真实argv，不能当入口已通过。
zcode g173已补真实赋值并结算关闭，退出及delivery均已核。
主协调g174实跑已证明runner接到ProjectileCount=5，但A在`WAIT native floor 1`后
FRAME_HEARTBEAT_STALLED，未取得五发测量，两端已退出。正常伤害/碰撞/视觉不改。
g173的新增回归手工注入发数且误用大小写，不证明真实初始化；g175仅修这一小段，
主协调独立options60/0、四输入稳定，真实初始化去除后同一检查失败。
g175已结算释放、同终端退出及delivery已核；没有活跃实现工作者，不追加边界矩阵。
g174运行副本22639816到3744171B，128项删除/80项保留已独立核同；
正式5文件不变，Analytics差异及恢复备份保留。详情见
[本轮原生记录](issue23-projectile-motion-20261015.md#g170至g175真实重叠与c1内容已取得36尚未进入测量)。
g172备份70文件16089685B的受检删除被工具策略拒绝，记为BLOCKED且不换方式重试；
原74文件16285950B仍保留，另有轻量清理回执。工作者自报清理数字不作为主协调通过；
g173目录外临时脚本位置/残留未核，详见记录。#23/#25/#36及Goal保持开放。

## g170 接通前的失败与更正记录

重新fetch及读取Gitea后，HEAD/origin/main/Gitea main为`2aa26be2ecbd14bd03a6a836fce863e79f4f70a8`；
保留另一会话的40票探索。产品仍g137，未新构建、未永久部署。
主协调发现#25真实调用中B的source为null，却进入A的发弹循环；完成收据只写本地对象，
通用Barrier只交换ready文件。旧39用例/470检查绿色不覆盖这条实际调用，
此前“双端离线主路径接受”的表述过宽，现更正，不改写旧结果。
#36新入口也有B本地波数不增长、overlap时无actor的问题。

g169已完成#36真实runner的源清单、场地准入和argv接线；主协调独立复跑49项选项检查/0失败，
三项绑定均true。其42源/18引用编译是工作者报告，主协调待下述输入稳定后独立重编。
原作者的同一zcode终端现复用为g170：`task_6353b8db7eb0/ctx_6ac3e267506e`，
已核实际Cases/Wave/fixture读源，不仅是input_accepted。白名单为Cases/Wave/现有回归、
必要Probe接线及新RedShotgun文件，只补A发弹、B观察并经真实完成交换结束；
不追加边界矩阵、不重做#33场地。任务书`local/issue25-client-path-g170-zcode-20261016/task.md`。
完成后主协调直接组合编译、源绑定原生#25与#36观察；修复前不启动已知必败路径。

## 离线证据与工作者结算

g167正常C1关联/落盘离线20项/0失败/1未覆盖已独立接受，不计原生或性能。
g166最终输入R2独立复跑仍39用例/470检查/0失败，输入稳定；仅证明已抽取的循环/观察成员，
不证明上节真实双端入口。六生成物196127B已删并核不存在，四必要文件61220B保留。
R1和旧失败保留；详情见[主审更正](issue25-g165-review-20261016.md#g166最终输入复跑与双端入口更正)。
g166/g167均已worker_done，release为retained/user_takeover、processAction=none，
不强关用户拥有的zcode；delivery_894e6019b789及delivery_19e62eb40dd6均已ack。
g169报告实际位于`build/issue36-g169-probe/report.md`，同终端移交g170后
delivery_bb901548eb15已ack，不再拥有runner。当前没有新原生通过，#23/#25/#36及Goal仍开放。

## 2026-10-16：dsh 已结算关闭，zcode 已实际开工

本轮g164/g165均已结算、release=`closed_agent_terminal`、同句柄exit wait确认
exited，Delivery均已ack。`exitCode=1/operator_close`为关闭终端状态，
不是测试失败码；Run列表确认两者released，不再拥有编辑文件。
按用户要求不再新开dsh/OMP，pi/astra本轮继续停用。

g164真实驱动仍拒收：A五波后退出，B推进1200次仍不结束；Unity帧冒充原生tick、
计划寿命推算重叠、缺load-complete等见[g164主审记录](issue25-g164-review-20261016.md)。
g165另被真实独立probe编译拒收：41源/18真实引用，C#5内存编译12错误，
sourceStable=true；缺Unity名称解析及访问产品internal类型。自报16项离线绿色
使用产品源同程序集，不证明独立probe可编译。本轮收束独立编译与正常C1观察，
异常/嵌套等扩展边界仅记录未覆盖，不继续加码或作为结算前置。

zcode g166（task_59c50b704901/ctx_659f774a178a）修波次驱动，
g167（task_42979207a2e4/ctx_2552ff56be92）修包观察器及独立编译门。
Orca requested/effective均为zcode；实际screen已见g166读取Cases与复现脚本、
g167读取编译证据并核SHA，不仅是input_accepted。文件白名单不相交。
初始直接Bash只读路由偏差已发消息纠正，不抹去；详见
[g165主审及zcode接续](issue25-g165-review-20261016.md)。
主协调编译证据仅保留31705B，无磁盘程序集/临时源；旧g165重复收据额外审查先放下。
产品仍g137、无新原生或永久部署，草稿不得进实机，#23/#25及Goal保持开放。

## 2026-10-16：现有 dsh 完成后改用 zcode

用户最新要求现有几个 dsh 完成后换成 zcode；不再新开 dsh，也不打断原任务。
主线 Run `run_4214eb90d043` 的 g164/g165 已完成上述结算关闭；
新实现与核实分派已改用 zcode，当前所有权以上节 g166/g167 为准。
本机入口 `G:\ZCODETUI\bin\zcode.cmd`，`zcode --help` 返回版本 `0.16.9`；
入口查询本身不证明开工；上节已有实际两路启动及任务相关读源证据，尚未交付。
旧“只用 dsh/OMP”段仅保留历史事实，`dsh-ops` 只适用于现有 dsh 收尾。
pi/astra 本轮仍停用，不因切换代理恢复旧监督任务；#23/#25 主线和验收边界不变。

## 2026-10-16：g164/g165 接续在审，pi/astra 本轮停用

本轮重新读取 Gitea 开放 Issue、相关评论、里程碑、最新提交及 origin/main current，
HEAD/origin/main/Gitea main 仍为 `5c87aa30f1b35031de26e267b4a608b920fa4bb3`。
产品 303 源/8009227B 与 g137 逐项核同，候选 `10C46F06...D4C10ACF` 未永久部署。
用户明确 pi/astra 额度已耗尽，本轮不启动、不派单、不轮询旧监督任务，也不等待其结果。
下方四路监督段保留历史事实，不作为本轮继续启动或干预的指令。

仅原 dsh g164（`task_9f748ae1770a / ctx_ca0179ab3a18`）实现双端 phase2-ready
和可选 script-overlap；g165（`task_ecb054072aac / ctx_b795aec2a902`）实现
真实 HandlePacket/反射 transport/MessageCodec.TryRead 的同次包内容观察。
均已核实实际读源/日志开工，尚未结算或通过主审，文件所有权分离。
g164 初稿的 Unity 协程帧映射、计划寿命推算重叠和 B 端终止条件已由主审退回；
必须以独立原生 Script 的 tick 调度五波、核实际存活重叠及 load-complete 握手，
不能以理论计划或离线替身替代现场负载。Count 保持每波数量，Seconds 仅为最低
墙钟观察时间，不裁剪五波；全 phase2 与实际负载窗口须分别分析。

g163 的 11 输入身份、17 检查已独立核实；合成 LeaseReply 的 5000 次完整
transport-decode/Receive/Peek/Consume 为 25560000B（5112B/次），仅普通 CLR
窄路径，不是 g161 慢包内容、Mono/FPS 或根因证明。四份必要输入/结果共28184B，
本轮只读无新增副本。#23/#25/#33 及 Goal 保持开放，#17 继续暂缓。

## 2026-10-15：新增 astra 外部只读复核

pi/astra 是慢且限额的临时只读复核通道，不替代 dsh 实现、不阻塞主线。
用户最新要求由一个专职dsh管理四个真正的Orca交互pi，主协调继续弹幕主线。
监督任务 `task_1d71f25c4f3b / ctx_e52881e82dea` 已实际开工，
`local/astra-controller-20261015-202100/` 保存四路白名单及启动/退出记录。
四路为#33证据续接、夹具真实性、20字段源码待核清单、六个诊断用例覆盖；
监督者只能收集候选报告，不能代主协调验收，不按派单数计完成数。
首单 #25 g144 位于 `local/astra-issue25-g144-20261015-192335/`；
“astra + 主协调独立核验”仅接受70.3434/76.0954ms空白、嵌套并集及源码边界，
未接受GC暂停时长、根因或通过判断。11输入再次核同；B内层直接求和重复计入0.3593ms。