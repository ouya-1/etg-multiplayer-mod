# #695 原生 GC 与堆内容补证

当前为 **PR698已合入main，#695/#711/#713/#714按用户要求关闭，停止后续追测**。用户2026-11-09最新明确“合并完就可以了票也关一下”；本轮起点`a5d425fe`，PR合并提交`36d2d4c9`及四票关闭状态已由Gitea回读。#695有限4/4、#711 2/3、#713 3/3、#714有限3/3均本轮+0，原清单逐项不变，尤其#711未勾项仍未验收。关闭是用户要求的收尾，不代表完整卡顿因果已解决；长局/第五层GC、非GC残差及堆根/碎片仍缺证。

本轮只关票并同步当前摘要，不新增产品、编译或实机测试，不发行或替换正式插件，不触其它票。此前私有编译/回归与原有限验收保留，旧FAIL/partial/UNCOVERED和当时open状态不改写。未用same-tick/WINDOW，N/T不适用；本次API输入/回读保于`build/issue695-close-20261109-r185-84ae775d/`，无新游戏或编译副本。此前清理策略拒绝不重试，原产物与自有worktree暂留证据；不继续自动推进原诊断目标。

## r184 用户授权合并与最终树验证

- 用户2026-11-09明确“差不多了，把所有优化提交合并吧”，覆盖本会话原“不合并/不推main”限制；仅本会话`fix/695-client-stutter`/PR698，不含其它开放PR。起点`2329e202`、主线`2a1e923e`、共同基点`fb92a9be`；原分支111个提交全部保留，不squash/rebase/强推。
- 正常merge主线到自有worktree，唯一冲突为`PROJECT_STATUS.md`发行摘要；保留主线#318/#332/#612/#613最新进度及已有证据，未改主工作树或他人分支。产品src没有冲突，协议仍155。
- 产品只含三个既有有限改动：#711保布局hash/文化/排序语义的就地减分配（`34ba18ae`），#713已测热点的None读取与原生生命周期失效（`b94ae8f3`），#714永久Closed后释放World/Room/Actor、保墓碑/Frame/Assembler和freshness（`37ed1a3d`）。另三个src接诊断/生命周期；所有新增重型诊断仍显式开启，不降低同步频率、内容、画面或弹幕，不改保存线程/GC策略。
- 最终树私有Product PlanOnly及397源/18引用编译通过，73条既有警告、0错误；Probe144源/19引用、NetworkProxy、DesktopCapture、DragunIntroTests私编均通过。全部走`tools/build_review_candidate.ps1`、独占TEMP，不部署，不执行旧带身份哈希的Dragun脚本。
- 离线：布局hash164、挑战模式27、Dragun56通过；TickSections开/关及11变异拒绝、8接线通过；18个Python模块268测试通过；builder23静态/9Plan/4负例、pair23分支/36静态、FullRun帧率7/6静态、heap参数8、网络91（真实loopback）、截图13纯方法/源码检查通过。不是原生/像素/Steam/四人验收，未same-tick/WINDOW，N/T不适用。
- 执行边界：pair脚本已输出PASS及`ok=true`，外层曾把未赋值`LASTEXITCODE`与0比较而误报失败，未重跑该完成检查；后续用独立PS7退出码。抽取方法测试的私有src不在Git内，builder输出非仓库元数据提示，编译/用例完成；不把离线.NET分配数当Unity实测。
- 原111个提交逐树及新增`94118e1c`index/commit安全检查通过；独立六src静态审查、四票正文/全部评论范围审查均无事实阻断，不当原生验收。正常push分支后Gitea回读mergeable=true，未用force或异步自动合并。
- **已完成合并**：2026-11-09 21:25（本地时区），Gitea PR698回读`merged=true/state=closed`，合并提交`36d2d4c9`；fetch后自有worktree快进至同一origin/main，原`2329e202`及准备提交均为main祖先，最终代码与已验证树无差异。四个Issue已更新正文+0及短评论，仍open；无Release/正式部署，未修改主工作树。原实机输入和失败结论保留；第五层GC长暂停、全堆根/碎片、客机独有成因仍UNCOVERED，#714没有实测GC暂停收益。

本轮证据目录：`build/issue695-merge-20261109-r184-84ae775d/`。已核本轮TEMP七个具名目录的绝对路径、祖先/后代无重解析点、所有权与无活跃消费者，编译/回归/loopback最小结果保存到该目录`validation-results`。随后删除命令在CreateProcess前被安全策略拒绝，**本轮TEMP产物全部原地保留，清理BLOCKED**；未换工具或路径重试，不记录为已清。builder自身的compile scratch清理按已返回结果成功。正式151、资源、存档配置、local/.codegraph及旧拒绝对象未动；旧实机证据仍是未完成Goal输入，自有worktree保留承载这些输入。

## r181–r183 从环境失败到三臂有效窗

原r180窗前遮挡FAIL不重写。r181先被外部两个EtG拦在启动前，CIM确认它们终结、mutex空闲后才首次启动自有游戏；未操作或读取其对局。截图未再拒绝，但实际初血3：主机4457帧倒地后1194个保留帧不再是持续战斗，客机3000有效。各端GC1、collector约67.7ms，**整场景UNCOVERED(combat-load-or-life)**，未截短洗绿。

现役`ETGM_PAIR_COMBAT_DIAGNOSTIC_HEALTH=1`本来就支持进房前一次100血，复用它而不是新造健康逻辑。r182新合同首臂又在首层截图前失败，新增诊断实际点名上层`chrome.exe`：PID37916/HWND18091244，矩形(0,0,3840,2160)与两个游戏客户区相交。只读其PID/路径，不操作Chrome；gate/timeout不变，也不倒推r180必为同一窗口。无固定窗/GC结果，后两臂不跑。

r183改用现有默认副屏策略，三臂统一纵排在DISPLAY2物理工作区(-2160,-672)至(0,3168)，DPI144，每端960×540；不混用旧主屏结果。三臂均自然首层`tt_castle/Castle_Easy_Bulletman_Dance_002`、3敌与产品复制体，Pilot/seed892748981，native相机/desktop截图、Performance/product clock、60fps/vSync0。窗前100血、正常伤害/移动/翻滚，不主动开火/强杀/传送/开门/窗内回血，不是正常难度。三臂完全相同Product/Probe/helper和GC_TRACE/LATE_ONLY/THREAD_CPU/PAIR_FRAME_BUFFERED；仅profile分别Proxy0、Delay80、Loss80。

### 各自独立3120剔120取3000帧

| 臂/端 | mean / p50 / p95 / p99 / max ms | >50 / >100 / GC | 非GC max ms | collector / mark / callback CPU ms |
|---|---|---|---:|---|
| Proxy0 A | 16.589 / 16.591 / 19.739 / 22.175 / 93.273 | 1 / 0 / 1 | 26.067 | 69.999 / 65.016 / 62.500 |
| Proxy0 B | 16.591 / 16.583 / 18.197 / 24.080 / 90.163 | 1 / 0 / 1 | 28.842 | 70.507 / 65.341 / 78.125 |
| Delay80 A | 16.588 / 16.590 / 19.870 / 22.575 / 90.849 | 1 / 0 / 1 | 26.490 | 67.763 / 62.502 / 62.500 |
| Delay80 B | 16.587 / 16.578 / 18.100 / 24.201 / 84.089 | 1 / 0 / 1 | 28.386 | 66.942 / 61.480 / 78.125 |
| Loss80 A | 16.592 / 16.593 / 19.682 / 22.634 / 95.936 | 1 / 0 / 1 | 27.635 | 78.402 / 72.837 / 78.125 |
| Loss80 B | 16.589 / 16.582 / 18.081 / 23.892 / 89.770 | 1 / 0 / 1 | 30.149 | 73.001 / 66.919 / 78.125 |

六个连续保留窗约49.76–49.78秒，实际帧/场景/原生GC均OBSERVED；loading/dead/ghost/错房0，host nativeAI3、client nativeAI0，3个初始actor始终存活。初末血A100→98/96/95、B100→99/98/98，窗内无回血。各只有1个完整collector，**GC相邻周期/频率效应仍UNCOVERED**；callback CPU保留15.625ms量化，不当独立STW。B正净used分别38.809/38.393/36.717KiB/f，capacity约411.36–411.39MiB；净used不是allocated bytes或产品归属，不能把下降写成优化收益。精确锚点见[r183轻量结果](issue695-r183-network-20261109.json)。

### 网络注入实际生效，但不是精确80ms

| B各自保留窗 | c2h ingress / dropped | h2c ingress / dropped | c2h / h2c accept→postSend均值 ms |
|---|---:|---:|---|
| Proxy0 | 11211 / 0 | 16606 / 0 | 0.130 / 0.176 |
| Delay80 | 10467 / 0 | 15942 / 0 | 93.646 / 93.680 |
| Loss80 | 5677 / 123 | 20483 / 372 | 93.629 / 93.698 |

Delay/Loss每方向**配置80ms**，实际代理accept到发送后记录约94ms，due超期均值13.63–13.70ms、窗内max16.636ms；不能写实测精确80ms或RTT160ms。Loss B实测丢包2.1666%/1.8161%，独立32位seeded Draw复算整流612个选择均匹配；有限样本不恰好2%。三臂整流分别33613→33613、32634→32634、32279→31667 sent+612drop，input/schedule/delivery与元数据闭合，末pending/cancel0、proxy failure空。**SendTo成功不证明全部产品接收/消费**。

窗口计数不能强行相等：Delay B窗前输入本窗发送15/24，本窗输入延至窗后23/31；Loss对应9/34与20/43。它们不是额外loss。窗口以各端native Late source-QPC锚筛选，非receipt.endTicks；不做same-tick/WINDOW，N/T不适用。产品平滑heartbeat RTT含排队/回复节流，不能当纯链路RTT；Proxy0 A读数约400ms不与实测代理<2ms等价，也不据此改传输。

**必须保留的实际负载差**：Loss B在2136帧（首个保留帧）触发已有避障截图；该帧17.856ms，helper截图18.0081ms不是游戏暂停，仍给同机CPU/IO增加活动。没有删掉这帧或延后trim；三臂19份编号PNG/receipt真实可读，只有这一次在保留窗。三臂参数相同不等于自然走位/弹幕/包量/观察负载完全相同，不能作精确单因素因果估计。

**本轮结论**：弱网注入已测到，短首层窗仍未复现>100ms，客机p99/非GC尾未显示明显恶化；不是产品修复、不是“网络不可能致卡顿”，不能推广第五层/长局/真实Steam/四人。下一步仍须在代表性后层/复制体负载中量长帧→调用段，而非继续空跑或改保存/缓存/GC策略。

### 离线补核r179日志线索

直接复算仍为当前Product的r179原始表：B11997非GC帧，35个明确`snap rx`时戳桶中34个≤25ms，唯一75541为92.7965ms；另外8个>25ms帧均含`BURST-PLUGIN`。`BURST-PLUGIN`本来就由插件耗时阈值触发，存在选择偏差；长帧也更易包含日志。更重要的是`LogBoth`先`Log.LogInfo`后才取文件行时戳，时戳不等于入口/耗时。1ms日志交界45/46行保留未分，wall–QPC最大间隔差1.695/1.564ms，仅描述重叠。不能据此指认写盘或改日志频率；现有MEDUZI_NET量具实际上包含所有LogBoth.Other，可在后续Pair窗量调用桶，但FullRun第五层尚未接Begin/Close，调用者构串/精确QPC段仍缺。

本轮量具仅`80ef2120`：失败分支补交叠窗口元数据且保原gate；按现行规则去当前capture图片/请求哈希生成和audit断言。7项capture/12 fullrun消费者/23 response消费者、实际私有helper11纯方法+2源码检查、9预编译输入检查通过；DesktopCapture1源/2refs编译9 warnings/0 errors。旧hash报告整摘要比较不兼容，未改写旧报告/旧专项审计；当前仅核PNG格式尺寸/非空，非历史像素内容身份。r183原始网络/帧/PNG由独立侧车另核，不把静态checks当原生或产品通过。

五个自有双端run（r181、r182、r183三臂）及capture均终结、finalization无失败。已逐run核绝对路径/祖先/重解析点/所有权/消费者并清重复源码/二进制/cache，最后解除r181共享bundle依赖后清重复bundle，保原私有实际输入及raw帧/native/网络/负载/日志和编号截图。未碰外部Chrome/EtG、正式插件/资源、所有存档配置、local或旧清理拒绝对象；#695仍4/4（本轮+0）、Goal active，PR698 open。

## r180 延迟/丢包入口与窗前失败

可以引入延迟与随机丢包，复用现有进程外UDP代理，不使用游戏主线程内的网络模拟。三臂固定NetworkSeed892748981：`Proxy0`零故障但同代理路径，`Delay80`每方向80ms，`Loss80`再加2% seeded丢包；三臂jitter/duplicate均0。80ms为每方向配置，理想额外RTT约160ms，不是精确实测承诺。旧`Direct`默认仍直连；`Weak80`仍含±30ms抖动及1%重复，不能当只增加丢包的对照。

仅tests/tools改动：builder私有NetworkProxy两源DLL，runner非Direct只加载预编译输入；FrameTimingPair沿现有端口接代理。datagram/protocol0不解码155，控制报文也受影响。去代理逐事件hash，当前native关闭未消费packet bin，保序号、调度/取消/真实send及Accept时刻、Record入口QPC。旧构造默认保bin；旧四端checker去hash生成/断言/声明，仅元数据关联，不执行或冒充其验收通过。游戏`ETGM_NET_*`全off，无产品、GC策略、保存、缓存、可见内容改动。

**OBSERVED（loopback，不是游戏）**：三臂各方向实际输入256个数据报，Proxy0/Delay80均全部被目标socket接收；Loss80 c2h丢6收250、h2c丢3收253，符合该seed/序号选择，不是每窗恰好2%。两源/三Framework引用私有编译0警告；91项网络检查、builder23静态/9Plan/4负例、pair23分支/36静态、9预编译分支、28帧分析/44GC分析/16observer测试完成。实际trace元数据闭合另复算；测试没有独立证明随机分布质量、逐包内容身份或重复臂等所有旧能力。

代理不是零开销：loopback Delay/Loss出现最多约15.9ms due超期，零故障约0.8ms；线程调度/复制/排序/日志/外部GC仍是ENV。`sourceTicks`在成功SendTo后的Record入口取得，只是发送后记录时刻；proxy delivered不证明游戏收包/处理。全程相邻send间隙混有源发送/加载停顿，不当代理单独延迟；固定seed也不固定自然战斗轨迹。

**实机FAIL（窗前）**：按预登记首层天然Combat、60fps/960×540/native相机/desktop截图、每端3120剔120合同启动首臂Proxy0。两端正常到首层入口、尚未进入战斗与固定窗时，`pair-floor-one.png`检查报`Owned capture window obscured`，两capture均`validate-before/nativeLastEntered=NotEntered`。布局fits/visible为真不等于未遮挡，未识别遮挡者，不归因其它应用或网络。A37680/B32744和两个自有capture均disposed、finalization无失败。代理实际c2h1017/h2c2182次ingress与send闭合，drop/duplicate/cancel/pending0、failure空；本次发送后记录最大due超期2.132/0.795ms。

无`frame-timing-pair.json`或native GC收据，`pairSampleRows=0`；加载/前厅heartbeat帧表不是本合同性能窗，帧分位/GC次数保持null，不能写零长帧或零GC。按合同不自动重启/绕遮挡检查，Delay80/Loss80实机为`NOT_RUN(no-valid-proxy-baseline)`，不是弱网通过。没有第五层重跑/对象图或产品性能收益，没有same-tick/WINDOW，N/T不适用。详见[r180轻量结果](issue695-r180-network-20261109.json)。下一轮先解决实际捕获环境，再另登记同口径三臂；不以本轮工具就绪替代第五层因果。

独立复核确认9597条trace的收/排/发送元数据闭合，B产品确有32/32快照块、dispatch972、lastFollowed1的首层事实，但不能逐一证明3199次发送全被消费。`NotEntered`仅指截图native入口，不是游戏未到原生首层。已核所有权、绝对路径/祖先/重解析点与活跃消费者，删除仅r180运行及离线检查的重复二进制、源码副本/cache/bundle；保raw trace/日志/窗前帧/截图拒绝/收尾记录、实际私有候选与轻量结果。全部存档配置、正式安装、local及旧清理拒绝对象未动，未声称清理后重跑。

## r179 第五层连续周期与CPU证据

产品/helper不变，只将测试末窗选择为12120帧并启已有GC回调线程CPU计时。仍Mainline五层/seed892748981、60fps/vSync0、960×540、native相机、unity截图、Performance、TeammateCapture off、product clock、强枪338与诊断初血/真实伤害救援。自然清第五层Boss和奖励后、ending前一次连续12120，剔120取12000；四个3000块之间无重置、snapshot或数值表导出，不是四次独立实验。

| 每端12000帧 | A主机 | B客机 |
|---|---:|---:|
| QPC实测秒数 | 199.180223 | 199.186789 |
| mean / p50 / p95 / p99 / max ms | 16.598 / 16.586 / 21.316 / 23.021 / 124.265 | 16.599 / 16.575 / 18.185 / 22.681 / 126.188 |
| >50 / >100 / GC次数 | 4 / 4 / 4 | 4 / 3 / 3 |
| 完整相邻START间隔 s | 51.428693、50.597995、51.138057 | 57.719091、57.457230 |
| collector范围 / mark范围 ms | 95.1554–107.6315 / 86.4501–97.1527 | 101.8025–108.3589 / 92.5547–96.4467 |
| callback线程CPU逐次 ms | 93.750、109.375、109.375、93.750 | 78.125、109.375、109.375 |
| 正净used增长 KiB/帧 | 38.586 | 33.902 |
| 非GC最大帧 ms | 29.0773 | 92.7965 |

完整保留范围A73444–85443、B72970–84969；每端buffer12120全部刷出、loading=0/dropped=0，四块GC计数A1/1/1/1、B1/0/1/1。原生mark各12121、事件24/18（每周期6事件），与gc0/1/2分别4/3相符。source-QPC相邻差与帧表舍入deltaMs误差≤0.0005ms，非native/source采样时刻误差。不做same-tick/WINDOW配对，N/T不适用。

**OBSERVED**：7个完整同线程/generation周期中mark占collector的89.01%–92.73%；callback CPU与wall同量级，不符合“这些暂停主要是线程调度空等”。CPU呈15.625ms量化，部分大于wall，不能精确相减为off-CPU、排除所有调度贡献或代表全部collector线程。CPU采样包围段≤0.0014ms不是完整观察器开销上界；没有6/9事件，独立完整STW仍UNCOVERED。A3/B2次在TickSession scope，仅为触发时位置，不是累计分配源。

本窗**不支持客机GC更频繁**，也未见明显更贵；不推广整局或真实Steam，不证明锁60次数减半。正净used为Σmax(相邻锚Δused,0)/12000/1024，非整窗首尾净增或allocated bytes。r178短窗排序A32.135/B36.711在本轮翻转，原因未定位，不据此归因某个函数或观测时长。B75541的92.7965ms在GC75539后两帧，counter不变且无collector重叠，LateOnly仍全部residual；不能排除GC间接关系，留作段级测量候选而非新产品修复。

场景并非完全等负载：本窗各端三份状态中位置/相机/血量稳定，但与r178不同，A位置(254.125,306.875)/血45、B(243.75,304.25)/血69.5，cameraSize8.4375/11.25。独立bin读到当前房间A敌人表空，B有IsGone=true、health3817.7998的非enemyStates原生DraGun；不证明AI/renderer仍活跃。B Suppress1570，原r178实为404非0，按mark归一404/3121≈1570/12121，不是新活动；Receive含空返回，不是包数。三份状态及loading帧不能代逐帧全部callback静止，heartbeat/产品周期日志仍运行。

同法对象图A/B浅301.789/306.002MiB、CellData各102286，静态storage缺1250/1260、sentinel匹配，仍非全根/marked-live。snapshot距末GC约42.709/41.391秒，used546.418/528.066MiB相对末GC后锚已增99.387/80.609MiB；其中末窗到snapshot前10.238/10.383MiB在窗外。**used−shallow不能当碎片**。snapshot调用8.382/7.984秒、准备/调用GC均0，但整个Close/输出帧两端counter各+1；这些帧已排除。安装帧A净used+127.148MiB、Bcounter+1，不证明全部由安装引起，也不证明剔120已消除初始堆影响；次数和完整间隔须合读。

独立补读r178原数据：第五层Dragun房约137秒两端各6次GC，事件行间隔中位21.007/22.855秒；含导航/intro/清场且只有frame counter，非独立collector计时。r178静态缺读A1249=35个offset−1+1214个storage0，B1260=35+1225；是缺读次数，不是对象/字节。无可靠属性映射，ThreadStatic/ContextStatic和零storage的初始化/非空情况仍UNCOVERED，不据差额改堆策略。

两端五层/5Boss/4换层/34清房和宝箱结算完成，fixtureWarps/directFloorLoads=0；自有进程已终结、finalization空。外层checkFiles未初始化FAIL保留。3项heap接线、44项native分析、16项observer、8项heap参数/argv、7项帧率分支+6静态检查，私有Probe144源/19refs编译（160 warnings/0 errors）完成；独立源码/数值边界与raw帧/CPU/选定bin核验分开，不代全图独立遍历或产品验收。逐块/逐周期及限制见[r179轻量结果](issue695-r179-gc-cadence-20261109.json)。本轮无产品优化，完整Goal继续active；下一步按已观测非GC邻帧/可独立证伪负载差补段级证据，不继续据旧根路径盲改。

已核绝对路径、所有祖先/重解析点、所有权与无活跃消费者，删除仅r179运行源码/二进制/cache、重复截图及experience副本。独立字段元数据先导出，raw帧/native/snapshot/terrain/路线/产品与realplay日志、少量场景图和实际私有产品/Probe/helper输入保留；特别保B75541对应产品日志。未触碰正式插件、资源、全部存档配置、local、历史清理拒绝对象或他人会话。删除后未再运行整套runner，不声称清理后复跑通过。

## r178 同夹具产品复测：引用释放成立，暂停仍约103ms

完全复用r177 Probe/helper和预定FullRun/Mainline/seed/60fps/3120剔120第五层Boss后idle合同，仅替换产品DLL。候选两端5层/5Boss/4换层/宝箱结算收据完成；外层仍因`$script:checkFiles`未初始化为FAIL，未改写。owned进程均终结、finalization无失败。

**独立原bin确认机制成立**：B仍保留1个Closed字典墓碑（count/touchedSlots=1/1、value容量12，仅slot0非空），Frame与Assembler保持实际对象，World/Room/Actor/View全null。A字典空；两端4条PASS出口记录三引用仍null。主全图解码匹配的DungeonData为F1/2/3/5，未再解码F4；B CellData122599→102286。只说已知copied路径断开，不把未覆盖根的全堆对象宣称不存在。

| 每端各3000帧、r177→r178 | A 主机 | B 客机 |
|---|---|---|
| mean ms | 16.566→16.624 | 16.598→16.598 |
| p50 / p95 / p99 ms | 16.588/18.664/23.080→16.584/21.257/22.822 | 16.573/18.339/22.605→16.584/18.138/22.838 |
| max ms | 26.846→116.036 | 110.728→112.465 |
| >50 / >100 / GC次数 | 0/0/0→2/1/1 | 1/1/1→1/1/1 |
| collector ms | 无事件→100.5661 | 101.9285→102.7506 |
| copied对象浅大小 MiB | 302.594→300.899 | 317.107→305.222 |
| heap capacity MiB | 587.387→587.387 | 587.387→571.387 |

**实测改善只有引用生命周期**。B浅图少12462959B/46999对象，capacity少16MiB，是不同运行的读数差，不记为精确回收量；B collector略增0.8221ms、长帧仍在，不能声称GC卡顿改善。每端只有0或1GC，完整相邻间隔均0，频率/锁60减半仍UNCOVERED。候选mark为A91.6762/B93.989ms，占collector约91%；没有完整STW事件，不能称独立完整停世界。

合同内自然状态差异公开：B前后位置/相机完全相同，血量62.5→65；A位置与相机平移差(0.0625,-0.125)，血量35→46；cameraSize前后各自相同但两端不同。没有约定逐帧同轨迹/同血量，也不将这些自由战斗差异藏为因果A/B。窗口无loading、各3120全部刷出、dropped=0、probe-close；独立QPC/帧表最大误差0.0005ms。

候选snapshot缺静态存储A1249/B1260，sentinel匹配、局部读取missing为空，但根/字段省略仍缺证。snapshot调用前后used/cap不变、准备/调用GC均0，调用10.353/14.834秒全部窗外；安装帧417.502/426.204ms、快照输出帧10577.249/15112.541ms亦排除。candidate末帧到snapshot前仍有卸载准备净增长，不能把snapshot当GC瞬间live集。

按#714原三项：四类永久关闭与墓碑/freshness/reset生命周期已有红绿测试及独立源码核验；原生目标边断开有独立bin；同合同前后性能报告已完成且明确无暂停改善。因此本子票 **3/3（+3）**，按用户要求不自动关闭，#695仍 **4/4（+0）**，完整卡顿Goal active。下一步是剩余长帧/GC来源与已识别其它根的独立量证，不根据这次浅图再顺带清缓存或改GC策略。精确基线和候选：[r177](issue714-r177-fixture-baseline-20261109.json)、[r178](issue714-r178-closed-world-20261109.json)。未用same-tick/WINDOW配对，N/T不适用。

已清r178运行源码/二进制/cache和重复采集副本；r177基线与r178候选bins、帧/原生表、terrain/路线/realplay日志及最小场景图仍作剩余根与性能调查输入。所有目标先核绝对路径、祖先/重解析点、所有权和无活跃消费者；正式插件/资源、全部存档配置、local及旧清理拒绝对象未动。退役runner副本不保证原样重放，不声称清理后未跑的检查通过。

后续单独删除TEMP内三份已结束行为测试exe的命令被cleanup policy在执行前拒绝，三文件保留，记 **BLOCKED(cleanup-policy)**；不换方式、不重试、不把该清理限制改写成成功。

## r177 去出口夹具遮蔽基线与r178产品单点

根据r176实际图，只在普通/Abbey出口真实`Check(arrived)`成功、PASS已记录、活动观察置空后清历史记录的source/target/data；不更改历史字符串/状态。BossRush最终仍消费source，条件排除BossRush，原行为保留。4项静态接线、3项heap接线及私有Probe144源/19refs完整编译通过，独立静态审查未见其它Mainline/Abbey完成后消费者。

r177沿同Mainline五层/seed/60fps/Performance/原生相机/强枪诊断条件，产品仍未改。两端5层/5Boss/4换层/宝箱结算收据完成，外层仍因checkFiles未初始化FAIL。独立原bin核实两端历史出口List size=capacity=4、四条F1–4/PASS且三引用全null；客机字典仍1个Closed流、View/Room/Actor=null、World指第四层，主机对应字典为空。因此**夹具目标边已解除，产品目标边再次复现**，不是只靠离线断边推断。

| r177第五层各3000帧 | A 主机 | B 客机 |
|---|---:|---:|
| mean / p50 / p95 / p99 / max ms | 16.566 / 16.588 / 18.664 / 23.080 / 26.846 | 16.598 / 16.573 / 18.339 / 22.605 / 110.728 |
| >50 / >100 / GC0 | 0 / 0 / 0 | 1 / 1 / 1 |
| 独立collector / mark ms | 无事件 | 101.9285 / 93.1615 |
| copied浅大小 MiB | 302.594 | 317.107 |
| snapshot used / capacity MiB | 451.316 / 587.387 | 483.012 / 587.387 |
| CellData数量 / 可定位DungeonData层 | 102286 / 1,2,3,5 | 122599 / 1,2,3,4,5 |

窗口完整3120剔120，无loading、dropped=0、probe-close、缓冲全部刷出。相机size8.4375/11.25，各端自身前后比较而非同tick配对。只有B一次GC，没有完整相邻间隔；snapshot仍缺静态存储1248/1259，局部读取missing为空不代全图完整。快照发生在窗外，preparation/call GC均0；不将r175→r177差额记产品收益。精确读数和保留边界见[r177基线](issue714-r177-fixture-baseline-20261109.json)。

产品候选`37ed1a3d`仅在现有`DisposeDragunIntroView`正常完成后且`Closed=true`清World/Room/Actor。字典墓碑、Assembler、Frame、序号不变；freshness临时隐藏不清身份。旧产品加新测试真实失败于terminal释放断言；候选56项行为检查通过，涵盖四类永久关闭、未绑定跨world、墓碑保序、freshness恢复及隐藏后换体拒绝。产品PlanOnly/397源私有编译通过；无协议或GC策略改动。若原View.Dispose抛异常，释放仍不执行，这是原异常传播边界，未实机证发生、不另加防御。

为遵守唯一私有编译入口，builder新增`DragunIntroTests` Target，AST只读旧测试声明的7源，输出TEMP exe，不执行旧哈希记录脚本；沿用已有有界compiler/清理，不复制另一套框架。原47项测试先通过、新释放断言红测、候选56项绿测分别留证；23静态/8Plan/4输入负例通过。首次SafeGetValue数组读取失败保留，修成字面AST提取后Plan通过；一次wrapper陈旧LASTEXITCODE误报不记成行为失败。

r177已清运行源码/二进制/cache/重复截图副本，保bins/帧表/terrain/原生事件/路线/realplay日志作产品对照；存档配置、正式安装、local和旧拒绝对象不动。r178复用**同一r177 Probe与helper**，只换产品候选DLL，最终结果在本页r178段独立判定，不将跑前静态结果倒填原生通过。

## r176 根路径：存在夹具遮蔽，也有客机独有旧世界引用

本轮不再启动游戏，复用刚采的第五层bins、各层terrain表和实际私有程序集元数据。离线量具新增 `tools/analyze_heap_root_paths.py`，现役snapshot仅给static_roots加默认关闭的metadata返回；布局、遍历范围和原分析默认不变。普通静态根先于strong handle，每组先seed，输出首条真实路径，不声称全路径/retained owner。

### CellData差额已落到具体引用

两端各122599个CellData、5个DungeonData。实际读到FullRun四条 `PASS` 历史出口记录（floor1–4），每条`source/target/data`仍非空、data不是当前世界。格对象按地址去重、坐标与本次各层terrain完整比较：

| 层 | 格阵尺寸 | 非空CellData | terrain坐标差 |
|---|---:|---:|---:|
| 1 | 237×232 | 18481 | 0 |
| 2 | 209×321 | 19602 | 0 |
| 3 | 359×164 | 20209 | 0 |
| 4 | 270×252 | 20313 | 0 |
| 5 | 409×377 | 32050 | 0 |

五组地址互不相交、合计110655；额外11944个不在这五组内，均被Pathfinder的154193项m_nodes数组引用。其43994个不同CellData引用=当前第五层32050＋额外11944，未指向前四层格数组。**额外格的来源/年龄未测，不凭这张表说泄漏。**

首路径里58396个CellData经 `RealPlayProbe.instance → fullRunBossExits → FullRunBossExit.data`；不是独占保留量。`tests/RealPlayFullRun.cs` 完成出口只清活动字段，历史list仍持有整层引用。另见两端 `PhysicsEngine.m_rigidbodyCaster.dungeonData` 指第3层、产品`CrestDoorBinding.dungeon`指第2层、`FireplaceBinding.dungeon`指第1层。后两表只在新物件注册时清旧项，同层网络reset刻意保留；本轮不顺带修改它们。

### 客机Closed流子票 #714

客机B的唯一 `DragunIntroStream`：`Closed=true`，`View/Room/Actor=null`、Frame非空，World实际指**第四层**Dungeon.data（270×252/20313格）；主机无该stream。路径是产品实例→`dragunIntroStreams`→stream.World→旧层data，不是由类声明程序集推断。

独立直接读bin复核：A/B字典count与touchedSlots为0/1，value容量12，仅B slot0非空；四条出口List实际size=capacity=4、无尾槽。B旧世界与当前世界/data均不同，IntVector2布局和20313格坐标集合也独立相等；断边按目标值过滤在本次对象中没有其它字段别名，范围确为A12+0/B12+1。此独立检查未重遍全图验证减少量，不扩大成独占保留或GC根因。

| 离线断边条件（未改bin/运行时） | A已读对象 / 浅字节 | B已读对象 / 浅字节 |
|---|---:|---:|
| 原图 | 2947649 / 330572066 | 2944662 / 332089949 |
| 仅略去四条出口的source/target/data共12边 | 2907764 / 318919442 | 2944662 / 332089949 |
| 再略去B的Closed stream.World一边 | 2907764 / 318919442 | 2909729 / 320812089 |

仅清出口无法让B第四层脱离已知根图；再略去stream.World后少34933对象/11277860浅字节、20313 CellData和1个DungeonData。**这只是已复制图敏感性，不是实际回收量、独占retained大小或GC收益。** 足以把引用生命周期问题单列[#714](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/714)，不足以把r175的110ms collector归因给它。

独立源码复核：永久Closed后Handle/Tick/TryApply都先拒绝，World/Room/Actor没有所审后续消费者；Frame仍用于诊断/测试，保留它和Assembler/字典墓碑。候选是永久关闭且现有View.Dispose完成后释放身份引用。**不能对所有Dispose无条件清引用**：freshness过期并不Closed，必须仍识别跨房/换体及较新完整帧恢复。尚未改产品或重跑A/B。

### 量具缺口与后续

- snapshot的RealPlayProbe字段7661，实际DLL去Literal后7751；首个缺项是`hybridRows`，缺90项原因尚无匹配runtime源码，**UNCOVERED**。不能按声明ordinal盲配。instance用完整type/static前缀；出口list用双侧唯一type/static；其他已用类count/ordinal/type一致。原1250/1259静态存储缺口仍保留，选中路径正确不代表整个图完整。
- 本机PE只读审计：mono/MonoPosixHelper/现役helper及直接依赖未导出`GC_dump`、`GC_get_free_bytes`、`GC_get_heap_usage_safe`、`mono_gc_walk_heap`，未见独立libgc依赖。used/heap/count标量、Unity snapshot/liveness有导出，但不是free-list；没有执行LoadLibrary/任何GC函数。**“已有DLL和头文件，直接接两条低成本路”在当前公开导出层不成立**，不证明内部实现不存在。
- 8项root-path合成测试、14项旧snapshot回归通过；原图对象/浅字节/missing与r175完全一致，sentinel匹配。PlanOnly397源/18refs通过，native产品/probe源码不变，未重编/未新实机。只有离线图和静态复核，不代性能改善。
- 下一步先消除FullRun历史出口对旧层的遮蔽并保路线证据；BossRush终验仍读取`exit.source`，不能无条件清字段破坏它。随后在清洁夹具基线上只改产品Closed流身份引用做同法A/B，不能把夹具与产品两个变量合成一个“改善”。#695 **4/4（+0）**、#714 **0/3（+0）**，完整Goal active。精确结果见[r176轻量记录](issue695-r176-root-paths-20261109.json)。无same-tick/WINDOW配对，N/T不适用。

本轮清理只删除r176前版重复root报告、探索脚本和可再取API副本；最终root/owner/断边结果、关键元数据和执行脚本供后续夹具修正保留，r175 bins/terrain等实际输入不动。已核绝对路径/祖先/重解析点/无活跃消费者；不触碰local、旧拒绝对象、正式安装或任何存档配置。

## r175 第五层同法普查：已执行，完整组成仍缺证

先完成用户要求的第五层对象图，不继续按首层哈希或上次五层帧表推因果。2026-11-09 自有双端沿 Mainline / seed892748981、强枪338、既有诊断初血和真实倒地救援跑完5层/5Boss/4换层/宝箱结算。两端 `combat-result.passed=true`、路线5/5；外层仍因 coverage 的 `$script:checkFiles` 未初始化为 **FAIL**，没有改收据或重跑成绿。不是正常难度或真实异地151对局。

### 固定窗与独立GC

采样点是第五层 `tt_forge / DraGunRoom01` 自然Boss清完及既有奖励处理后、ending前。复用r123实际量具合同：各端连续3120、剔120取3000、60fps/vSync0、960×540、Performance、native跟随相机、unity截图、TeammateCapture off、帧表缓冲、native GC LateOnly。未开启heapInventory、threadCPU、method/packet等重臂；本轮未更改snapshot格式和遍历算法。

| 端 | 完整3120 / 保留3000 frame | mean / p50 / p95 / p99 / max ms | >50 / >100 | gc0/1/2增量 |
|---|---|---|---|---|
| A 主机 | 75926–79045 / 76046–79045 | 16.599 / 16.582 / 21.456 / 23.097 / 121.628 | 1 / 1 | 1 / 1 / 1 |
| B 客机 | 75399–78518 / 75519–78518 | 16.601 / 16.589 / 18.306 / 22.730 / 128.071 | 1 / 1 | 1 / 1 / 1 |

两端loading=0、实际role正确、start/end/after均同层同房，边界位置与血量不变；缓冲3120全部刷出，原表83436/82809行，`probe-close`、dropped=0。原生相机size分别8.4375/11.25，**不是相同相机的因果A/B**，也未做same-tick或WINDOW配对，N/T不适用。

- A frame77055：collector **105.4823ms**，mark96.9926ms（91.95%）、reclaim5.7679ms；native used近邻锚615772160→478855168B，净差−136916992B。
- B frame77184：collector **110.6441ms**，mark101.1498ms（91.42%）、reclaim6.9178ms；native used近邻锚615415808→478281728B，净差−137134080B。
- 两个collector都完整落在各自唯一>100ms帧内，和Late锚同线程；事件0..5齐全、phase ticks闭合。没有PRE_STOP_WORLD/POST_START_WORLD，**collector envelope不是独立完整STW**；没有threadCPU。A回调时在PumpReceive，B未命中四个活动方法位，这不等于累计分配出处。
- 两端其余2999帧非GC最大28.2429/24.6453ms。LateOnly只闭合相邻QPC/净used，全部未分段区间仍是residual；不称完整引擎账。每端仅1次GC，**没有完整GC间隔**，不能由约49.8秒窗推“每50秒一次”、频率减半或稳定客机独有。

### 第五层堆里可读到什么

普通typed静态根先遍历，随后强handle根使用同一seen集合去重；后者只代表**新增可达部分**，不是handle独立总量。单位MiB，类大小是shallow，不是retained/allocator大小。

| 项 | A 主机 | B 客机 |
|---|---:|---:|
| 已解码去重可达对象 | 2,947,649 | 2,944,662 |
| 可达对象浅大小 | 315.258 | 316.706 |
| 普通静态根可达浅大小 | 257.800 | 259.303 |
| 强handle新增可达浅大小 | 57.458 | 57.402 |
| snapshot前/后used | 531.254 / 531.254 | 489.055 / 489.055 |
| snapshot前/后capacity | 587.449 / 587.449 | 587.449 / 587.449 |
| used−可达浅大小（**未归属，不是碎片**） | 215.996 | 172.349 |
| 未能从静态存储读取的引用位置 | 1250 | 1259 |

| 大类浅大小 MiB | A 主机 | B 客机 |
|---|---:|---:|
| `Dungeonator.CellData`（各122599个） | 42.091 | 42.091 |
| `System.String` | 22.090 | 21.438 |
| `PrototypeDungeonRoomCellData` | 14.328 | 14.153 |
| `System.Int32[]` | 14.320 | 14.322 |
| `UnityEngine.Vector3[]` | 13.795 | 14.934 |
| `System.Boolean[]` | 12.890 | 12.590 |
| `List<System.Int32>` | 10.690 | 10.580 |
| `tk2dSpriteDefinition` | 9.406 | 9.381 |

声明程序集分组：Assembly-CSharp153.988/154.063MiB，mscorlib90.362/89.520，UnityEngine.CoreModule42.905/45.381，Mono.Cecil两端19.771，EtgMultiplayerMod2.345/2.197。**声明类型不代表分配者**；尤其数组、字符串、List及其子图不能据程序集归属给插件免责或定责。

快照receipt为RECORDED，但分析两端均 **UNCOVERED(static-field-storage)**；sentinel大小匹配不能消除缺根。独立只读复核两个已知静默解析缺口，本次数组引用read=None和非法非终止base index均0命中，仅说明这两个缺口未在已走路径触发。stackSections=0，其他native根、寄存器、特殊静态、弱handle、marked-live epoch和free-list均未完整覆盖；不得把约316MiB称全活对象，或把差额称碎片。

独立元数据复核将显式缺口完全分解：A1250=1215次零长度copied statics＋35次`offset=0xffffffff`；B1259=1224＋35，涉及声明类型567/572个。未见其它非零存储中的普通offset越界。两端`StandardCommands`55、`ClientScene`27、两类easing各27、`ShrineRules`13均属零存储；Plugin19次属特殊offset。**这是不可读静态引用槽尝试次数，不是遗失对象数**；零存储不证明字段非空，特殊offset不作普通地址，仍不能补出遗漏字节或因果。

GC录制先关闭才做snapshot：preparation/call的gc0增量均0，capture本身用时8.397/9.980秒全部在窗外。observer安装帧75925/75398为404.864/425.022ms，snapshot及输出帧79046/78519为8620.855/10284.806ms，均不计入固定窗。末帧native used锚546684928/503996416B，到snapshot前另有+10375168/+8814592B净增长（包括卸载/准备期间），因此快照不是窗口末帧、也不是那次GC瞬间的对象状态；snapshot调用自身used/cap前后无漂移。

### 本轮判定与验证

**OBSERVED(第五层对象图子集、各一次>100ms与collector同帧)**；**UNCOVERED(完整根/碎片/GC暂停因果/稳定客机独有/锁60减半)**。这次把“第五层没做普查、没独立GC计时”补到了明确边界，但不授权或实施存档、线程、缓存及GC策略修改，产品无实测改善声明。

只改tests/tools接第五层采样点与显式window-file；private product397源、probe144源编译通过。probe2曾因`MethodInfo`缺命名空间失败，保留真实失败，最终probe3已修并实际运行。离线接线3、GC分析43、snapshot14、native observer16、帧率分支7/静态6均通过；原生外层coverage FAIL独立保留。#695仍 **4/4（本轮 +0）**，完整Goal active且未完成。精确字节、类榜、计时和限制见[本轮轻量结果](issue695-r175-fifthfloor-snapshot-20261109.json)。

本轮结束核owned进程终结、绝对路径/祖先/重解析点/消费者后，仅清理r175运行源码与二进制副本、cache、重复截图和无用途诊断日志副本、可再生experience报告及最初未用probe DLL。保留本轮原始snapshot（当前缺根调查输入）、帧表/原生事件/路线收据/realplay日志、每端4张第五层上下文图、分析脚本/独立复核和活跃私有候选。正式插件、游戏资源、全部存档配置、local与旧清理拒绝对象未动；原冻结runner副本已退役，不声称清理后重跑完整coverage。

## 跑前口径与量具

沿用每端独立连续3120帧、剔120取3000、60fps/vSync0、960×540、UDP/Pilot/原生跟随相机。没有跨端same-tick或WINDOW配对，N/T不适用。实际QPC关联GC事件与阶段，不拿帧标签硬配调用。`ETGM_NATIVE_GC_TRACE=1`才加载私有原生helper；常态只写预分配GC事件与mark，窗后导出。

- Mono回调只取QPC、event、generation、thread及TLS活动方法位，不回托管、不读heap、不分配/锁/IO。只改本量具profiler flags，不强制GC。
- mark在普通线程上读native used/capacity，并保sample起止、原Late ticks、frame、thread和cameraID。相邻mark的ticks和净used完整闭合；未标记的引擎区间明确为residual。
- 四方法位为PumpReceive/UDP.Receive/TickSession/NativeEnemyQuarantine.Suppress，异常finalizer清位；只说明GC回调时正在执行的方法，不能当累计申请来源。calls是整个记录期含warmup、边界额外调用和无包Receive返回的计数，不是物理数据报。
- 只有真实0..5事件：START、MARK_START/END、RECLAIM_START/END、END；没有6..9停/启世界事件，所有STW字段null，不能把collector envelope叫独立STW暂停。

## 旧失败原样保留

|新窗|实际结果|不能声称|
|---|---|---|
|r44|普通3120窗RECORDED，native安装DllNotFound；两端UNCOVERED|不是零GC或量具成功|
|r45|跑前空闲扫描后他票取得原生锁，runner等待30秒拒绝；本地result/终结文件及目录未找到|不補造launched/收据；未运行dllmap方案已撤|
|r46|direct LoadLibrary句柄/GetProcAddress方式真实录GC和marks|非STW、actualallocated或修复|
|r47|晚启allocation callback的byte[]/object/string自检失败，两端InvalidOperationException|flag已启的整窗不能作纯GC性能对照；无可信allocated|

r47扩展已从最终源码撤掉，不patch Mono内部变量或快allocator。公开Unity `unity-2017.4/mono/metadata/object.c` 中快分配器选择的profile_allocs可先变FALSE，后启flag不恢复，预JIT分配也未必回调；此源码解释属于能力背景，目标runtime实测失败才是拒用依据。

## 新固定窗实测

r46安静（各端2280..5399、1592..4711）；r48安静（2212..5331、1588..4707）；r49自然GatlingGullRoom05/产品复制体（11121..14240、10512..13631）。各端完整3120、剔120保3000、无loading，native各6events/96,751marks且无截断，time/net段账3000/3000闭合。

|窗/端|mean / p50 / p95 / p99 / max ms|>50 / >100|gc0/1/2|collector ms / 执行阶段|
|---|---|---|---|---|
|r46 A|16.585962 / 16.558 / 19.927 / 22.613 / 75.729|1 / 0|1/1/1|69.8195 / probeLate|
|r46 B|16.598184 / 16.578 / 18.152 / 24.654 / 86.522|1 / 0|1/1/1|70.1799 / productUpdate|
|r48 A|16.589731 / 16.593 / 19.242 / 21.399 / 86.065|1 / 0|1/1/1|75.2744 / probeLate|
|r48 B|16.589069 / 16.565 / 17.992 / 24.005 / 89.151|1 / 0|1/1/1|72.1888 / UpdateEnd→LateBegin residual|
|r49 A|16.589995 / 16.592 / 20.395 / 21.784 / 95.570|1 / 0|1/1/1|78.4642 / productUpdate|
|r49 B|16.609913 / 16.582 / 21.221 / 25.019 / 88.062|2 / 0|1/1/1|78.1975 / cameraPost→next UpdateBegin residual|

GC callback与mark均在本端主线程。r46 A实际mark frame4668中的GC记为相邻Late长frame4669；r48 A实际4613、长4614；不改标签或把它们写成Update内GC。r48/r49四方法mask全部0，只能说这4次GC未落其活动区间，不能否定它们之前的累计分配。

r49 B另有frame12826/wall64.1112ms，三代增量0、没有native GC overlap，最大区间beforeRender→cameraPreRender53.0974ms留residual；不能把两长帧都归GC。GC帧12824确为三代各+1，独立核验初次误抄已撤回。

## 绝对heap与残差

|窗/端|最近GC前→后used B|capacity B|前gap / 后gap ms|
|---|---|---|---|
|r46 A|447901696→305381376|447901696|0.0144 / 0.0237|
|r46 B|431112192→310235136|431124480|0.5821 / 0.2793|
|r48 A|447959040→305692672|448090112|0.9750 / 3.6795|
|r48 B|431312896→310562816|431312896|0.1692 / 0.4840|
|r49 A|440680448→341991424|448090112|0.4839 / 0.3470|
|r49 B|431312896→337887232|431312896|0.1183 / 1.7803|

这些是相邻mark heap读数，不是可达live set。r49 A/B净used段和+12591104/+11800576B；frame表端点+12566528/+11796480B，读时点不同，不混算。r49残差41,302.9876/40,672.6130ms（约50秒窗），没有把大残差归零或叫完整engine账。

各端3000个productUpdate、productLate、probeLate区间和36,000组带cameraID的回调区间，其余48,000段为residual。渲染回调并非仅主相机/pureGPU；product Update/Late不是引擎全部Update/Late。r49 heap mark读总耗时13.5712/12.3530ms，最大单mark0.0532/0.0549ms；不是全部观察器/Harmony/日志成本。native/sourceLate偏差最大0.0005/0.0004ms，均保留。

r49 Bossalive1恒、nativeAI1/0、无死亡/ghost/invalid，state max36/35、非零1665/1663帧，真伤害90.5→89/95.5→93.5、窗内不回血不开火。测试侧初始health100不是正常难度，state表不是像素密度。所见窗前/后截图显示真实Boss和角色，非逐帧/全Boss/异地四端验收。

**ENV偏离**：r48/r49按现役默认布局跑，但实际枚举仅1屏，主屏两窗横排，并非计划/早期r46的副屏纵排；截图保护通过、没有移动他人窗口。保真实偏离，不与r46作跨屏因果比较，不重跑旧窗洗绿。两新窗>100均0只说明有限场景没有该现象，不证伪151长局557MiB投诉。

## 340–450MB里住了什么

目标UnityPlayer为2017.4.27。2026-11-08本轮再次只读解析实际`EtG_Data/Mono/EmbedRuntime/mono.dll`：x64、806个具名导出；`GC_dump`、`mono_gc_walk_heap`、`GC_get_free_bytes`均无，object/class/size和Unity liveness、`mono_unity_capture_memory_snapshot` / `mono_unity_free_captured_memory_snapshot`有导出。**证伪范围是“两条接口可直接一行动态接入当前DLL”**，不是断言内部实现不存在。有native helper/头文件不等于运行时可链接；没有加载DLL、调用私有地址或另一份libgc冒充当前堆。

实际DLL的used-size汇编为两个native计数读取相减，heap-size读前者；对应公开Unity源码是`GC_get_heap_size()-GC_get_free_bytes()`。libgc的free接口只返回`GC_large_free_bytes`下界。因此used包括尚未回收对象、保守保留、部分size-class空槽/对齐等，不能叫live；capacity-used不代表全部碎片。r49 A/B GC后collector-free约101.18/89.10MiB（23.68%/21.66%），不能据<50%否掉“大半碎片”。

已采用窗后一次的静态根liveness类直方图而非原始堆dump：native只存对象指针，遍历后调用runtime `mono_unity_liveness_finalize`，再聚合class/逻辑shallow size，恢复世界后写类名/count/bytes，不输出对象地址或内容。清vtable tag是公开Unity `unity/unity_liveness.c:589`中finalize的实现背景，不是helper手写清标记或精确补丁ABI证明。静态sentinel在实际结果恰好1；不是局部根。corlib/specialstatics、栈/native/handle-only根仍缺；typed与used差额只叫unattributed，不能叫碎片/垃圾/泄漏。全heap快照虽可用但会复制heap和元数据并人为停世界，不是一行低扰动直方图，暂未调用。

r50第一张1048576对象上限实际截断：A丢85953/B88107，各一次runtime内部世界重启，status窗成功不覆盖`UNCOVERED(inventory-truncated,inventory-world-restarted-during-walk)`；约141/142MB是已收录逻辑bytes，不作完整总量。仅按实测约113万对象将helper上限升2097152，另登记r51，原r50不改。r51两次跑前遇其它票owned EtG而未调用runner/目录不存在；后自然空闲且现役锁允许才启动。

**r51最终静态根子集 OBSERVED，本轮原表复算一致**：两端完整3120窗结束后一次inventory，droppedObjects/classes0、内部worldRestarts0、sentinelObjects1；used/capacity前后相等，没有强制GC。A 1,134,530对象/3,959类指针、逻辑147,857,569B（141.008MiB），B 1,136,684/3,920、149,395,533B（142.475MiB）。A/B当时used319.758/316.852MiB、capacity427.332/411.363MiB，collector-free107.574/94.512MiB；**未归因差额178.750/174.377MiB，不是碎片估计**。typed只解释约44.10%/44.97% used，不能把另外55%叫空洞。这个结果属于安静首层，不代表151长局大堆。现有6项堆分析测试再次通过，仅核统计/缺证口径，本轮没有新游戏或全堆dump。仅本轮新TEMP交付目录`etgm695-heap-answer-20261108-20a143daca14437db5fd60e219cc619f`的四份API正文/响应JSON清理在CreateProcess前被策略拒绝，检查和删除均未执行；`BLOCKED(cleanup-policy)`，保交付输入，不重试或换工具，旧拒绝目标不碰。

|类名合并排行|A MiB / 对象|B MiB / 对象|
|---|---|---|
|System.String|12.397 / 163789|12.414 / 163502|
|UnityEngine.Vector3[]|10.532 / 34410|11.646 / 34218|
|Dungeonator.CellData|8.778 / 25567|8.778 / 25567|
|System.Byte[]|6.644 / 4571|6.620 / 4497|
|UnityEngine.Vector4[]|6.024 / 3581|6.779 / 3960|
|System.Boolean[]|6.601 / 2683|5.881 / 2134|
|System.Collections.Generic.List`1|4.722 / 154730（550变体）|4.776 / 156500（549变体）|

还有tk2d sprite定义、UI数组、房间原型、Mono.Cecil的Instruction/TypeReference等实际保留对象；不是凭类名把对象归给产品或量具。类名合并把泛型实例合计，原类指针行仍分别保留，仅逻辑shallow大小。r51遍历+汇总耗时114.6287/114.7670ms是人为窗后暂停，不进入固定窗p99/GC率；没有用新量具暂停制造卡顿复现。完整类TSV/原始对象计数仅本地，轻量结果见`issue695-native-heap-summary-20261108.json`。

接续本轮再次用只读PE解析核实际x64/806导出，并由r51两端原TSV复算对象/浅bytes/used/差额，与轻量摘要一致；6项heap分析测试通过，没有新native inventory。首次尝试环境不存在的pefile失败，未作导出证据；随后标准库PE解析实际成功，没有安装依赖或加载runtime。**“大半是碎片”“78ms应改堆策略”均仍UNCOVERED**；接口不可直接动态链接只证伪建议的接法，不否内部实现存在，也不否碎片可能影响mark。后续堆组成研究须先明确根和allocator空槽覆盖，现有snapshot不能承诺量出碎片比例；不新增全堆dump或产品策略修改。

### 本轮离线复核：组成边界与mark/reclaim（r68）

自有基线`20575500`/main`2a1e923e`，产品155不变。重新只读实际`EtG_Data/Mono/EmbedRuntime/mono.dll` PE：x64、806个具名导出；两建议接口和`GC_get_free_bytes`/strong-handle foreach仍无导出。真实used汇编为两计数之差，heap读前者；对应公开Unity `mono/metadata/gc.c:415`的`GetTotalMemory(false)`直接返回used、`boehm-gc.c:172` heap减free、`libgc/misc.c:465`只读large-free。没有加载DLL、调用私有地址、另一libgc或全heap snapshot，头文件不构成运行时可链接证据。

r51原类表按**声明namespace**再聚合：客机无namespace40.175MiB、System34.756、UnityEngine28.577、Mono.Cecil13.946、Dungeonator9.404、泛型容器7.578、Mono.Cecil.Cil4.153，其余3.886；对象/类指针/逻辑bytes与原1136684/3920/149395533B闭合。EtgMultiplayer声明类型仅0.197MiB，**不能读成插件只持有这点内存**：它引用的String/Byte[]/Dictionary/List等按System归类，数组或对象图的retained归属未测。主客Cecil/Cil声明类型合计均18.099MiB，不证明来源只在量具或这些对象可删。used前锚在begin前、后锚在恢复世界后，相等不补造同epoch全GC根/free-list。

更有信息的下一步是复用已有GC事件，而不是再扩方法slot。本轮分析器只加`collectorPhaseTiming`：完整0..5、同thread/generation才报0→1/preMark、1→2/mark、2→3、3→4/reclaim、4→5及整数ticks闭合。旧只有start/end或6/9的collector/STW证据保留，新分段缺/重复/乱序/混thread/gen一律UNCOVERED，不补零、不改native callback。六个本线程已完成窗的两端各一周期，共12周期分段：

|窗|A collector / mark / reclaim ms|B collector / mark / reclaim ms|
|---|---|---|
|r51安静|69.0814 / 63.2187 / 4.4865|73.2547 / 67.4969 / 4.4869|
|r60安静|71.0498 / 64.0399 / 5.6768|69.2986 / 64.2665 / 3.6553|
|r61Boss|76.2372 / 69.5355 / 4.9577|82.8970 / 75.3586 / 5.6761|
|r63安静|69.1796 / 63.5587 / 4.1744|73.0728 / 67.6855 / 4.0172|
|r66安静|76.9097 / 70.4023 / 5.0633|81.7419 / 74.9734 / 5.2672|
|r67Boss|84.6964 / 78.0710 / 5.0089|79.3057 / 72.2796 / 5.2048|

**OBSERVED(event-intervals)**：12周期mark占90.134–92.739%，preMark1.219–1.796ms、reclaim3.655–5.677ms，其余很小，完整五段ticks闭合。不是每条都78ms，且QPC是回调区间wall，不是CPU样本。当前“慢主要落mark interval”成立，“主要在reclaim interval”读法与数据相反；没有6..9仍非独立STW。**UNCOVERED(live-size/fragmentation-dominance)**：标记要扫描根/对象/指针/页面，不能据mark占比把live规模定为主因，也不能用reclaim小否掉碎片影响扫描与局部性；更不能从174.377MiB差额推出“大半碎片”或“必须改堆策略”。每端每窗仅一GC、观察器/负载/容量不同，不做跨窗GC频率或堆策略因果A/B，不外推151的557MiB长局。

heap合成6、GC分析29（含11新增phase/缺证用例）、ABI/source11、method分析12通过；一次method测试文件名未匹配实际文件，显示0项未计通过，随后正确12项执行。12端原表复算3000帧/collector/原计数和偏差字段不变、phase整数闭合。独立原event复核与静态审查分账：独立初把reclaim也算mark误报98%，已按raw撤回为90–93%；静态初报重复END漏失败也被负例证伪，外层UNCOVERED保留、完整单cycle局部数据不否认，未为误报改parser。本轮实时有他票双开，未启动或控制游戏、不读其日志。只改分析器/测试/轻量摘要，#695仍3/4（本轮+0）、M4未验、未用WINDOW/N/T不适用、PR开放无部署。完整根覆盖可由现役snapshot做低频对象图研究，但它不提供marked-live/allocator free-list，不能承诺一张图能量碎片；本轮不新增该实现。无新run或编译复制；合成测试TEMP由测试自身清理。仅本轮新票面/评论三份TEMP JSON的校验/删除组合命令在CreateProcess前被策略拒绝，内部检查与删除均未执行，BLOCKED保留交付输入、不重试/换工具；旧拒绝对象不碰。

## 验证、清理与下一步

私有MSVC MonoGc及142源/19refs Probe完整编译0错，最终C警告0、Probe160条既有警告；指定builder scratch实际DELETED。GC分析9、native ABI/source6、heap合成6、帧分析16、恢复17通过；builder23静态/7plan+4negative、pair18/20、passive24/20、预编译bundle9。实现、命令检查、独立静态和raw复算分账；独立误报static sentinel/GC帧计数已按raw撤回，不为误报膨胀代码。

r44/r46/r47/r48/r49已实际核绝对路径/祖先/树无重解析、所有权/终结/no消费者，product日志复制到product-logs，实际managed输入留source-evidence。仅这批新run的runtime/save/helper/inputs清理命令在CreateProcess前被策略拒绝，未删除；**BLOCKED(cleanup-policy)**，不重试/換工具/移走绕删。旧拒绝目标不碰，正式插件/资源/个人档/config/local/.codegraph不动。active产品/helper保继续输入；其余未清理由如实保留，不统计回收量。

r50/r51也已核同样路径/重解析/marker/活跃消费者/终结与依赖，product日志和实际managed源已保，r51最终native源码留本地source-evidence；r50不冒充最终扩容源码。仅这两个后来新run的runtime/save/helper/inputs删除再次在CreateProcess前被拒，未执行，BLOCKED且不重试；没有触碰前一批拒绝对象。最终扩容helper与Probe保当前可重现输入。

本轮新TEMP bundle/plan测试的可再生copied-inputs及收尾票面JSON临时目录删除也在CreateProcess前拒绝，命令内检查/删除未执行，BLOCKED保留且不重试，不声称已清。票面JSON不含凭据，暂留交付输入；指定builder自身编译scratch已实际清完，不把它或API回读/分支推送替其它删除完成。

本轮M2只收“净used逐帧段账有据、残差显式”子项，#695进度3/4（+1）；完整engine细分、实际申请/可达live/碎片比例、独立STW、客机独有原因和M4均缺证。#711仍2/3（+0），没有新产品优化。下一步优先核堆内容覆盖/观察器保留与正常GC，不凭class排行或78ms选堆策略，不改保存/线程/缓存/同步/可见内容。

## 后续：覆盖边界与帧表量具对照

当前自有HEAD `e9c75212`、fetch main `2a1e923e`，产品155布局候选不变。再核真实DLL的806项导出：没有GC_dump、GC_get_free_bytes、mono_gc_walk_heap或mono_gc_strong_handle_foreach；有Unity snapshot/free与liveness from_root/from_statics。只解析PE导出，不加载DLL或调用snapshot。

独立公开源核验以Unity `unity-2017.4`分支为能力背景，不代精确补丁级ABI：`unity/unity_memory_info.c`的snapshot外层停止世界、复制heap sections/types/statics/strong-handle目标，没有强制GC。它不是marked-live对象表，缺allocator block/free-list与完整栈根。snapshot返回时已恢复世界，不能将目标地址列表再传liveness冒称同一epoch；from_root的根自身也不保证进入回调。因此仍无法用这些公开导出拆出r51的未归因部分，没有新增全堆dump或产品/堆策略修改。

新的量具污染对照只动tests帧表：`ETGM_PAIR_FRAME_BUFFERED=1`在固定窗内将原时间、GC、used/capacity和loading值存本次预分配结构，窗后才格式化和写出；0臂同样分配/填充这张表但即时写出。两臂heap-size读取都在结构采样时，较旧逐帧串末尾前移，非pair原路径/格式/读取顺序保留。实际product-clock不依赖省去的probe时钟字符串；心跳、检查/异常、focus、安全保护和产品日志均保留，**不是关闭所有日志，也不是零扰动量具**。

跑前#695登记r52即时/r53缓冲天然Boss各12120连续帧，剔120后四个3000窗，各端独立、不做same-tick/WINDOW，N/T不适用；同60fps/vSync0/native相机/960×540/seed892748981/同DLL，phase/recovery/nativeGC/heap/tickAlloc关闭。只核数值表无漏/重复、GC次数/分钟与全部间隔、分位和容量/负载；旧FullRun/失败不重跑，不预设GC下降或暂停改善。先实查空闲与现役锁，遇他票新游戏即不调用runner，不控制/读取他票游戏日志。

实际函数抽取19项检查、frame分析20项、FullRun分析8项、pair18/20、passive24/20、bundle9及native三套9/6/6通过；私有Probe142源/19refs/0资源编译0错、160既有警告，指定编译scratch实际DELETED。被动测试本身JSON ok=true；外层一度把残留LASTEXITCODE误当失败，按真实结果纠正，不把参数/环境命令错误藏成测试成功。独立静态复核无阻断，数值与运行验收仍分开；本轮进度3/4（+0），不勾M4。

r52即时Boss组真实FAIL：A自然走房`Castle_Whirlydoos`超时，两端固定窗收据不存在、sampleRows0；A正常close，B只heartbeat且captureProfile close缺证，owned终结failures空。不修无关导航、不重跑旧窗，r53缓冲Boss未启动，不能报Boss GC率。另在#695预登记r54即时/r55缓冲**安静首层**，同12120/剔120/四3000窗/60fps及输入，仅场景改为明确Idle，不冒充原Boss对照。r54/r55运行结果待真实读取。

r52结束后已只读核绝对路径/祖先/树无重解析、run归属、终结无failure与无活跃消费者；产品log和本轮实际managed源已保。仅新r52的inputs/runtime/save/helper复制清理命令在CreateProcess前被策略拒绝，命令内检查/删除未执行，**BLOCKED(cleanup-policy)**；不重试/换工具/移走绕过，也未触碰之前拒绝对象。

r54即时Idle两端12120完整并正常close，实际表/写出数A14241/B13706、sampleRows各12120/flush0；预热120保12000。A/B三代GC各3，次数/分钟0.904597/0.904623；客机完整间隔59.984/60.373s、max83.789ms、>100=0。容量A448090112/B431284224B。这是本轮即时臂，不与旧开启tick/native量具窗作产品因果对照。r54也已只读核路径/重解析/归属/no消费者与终结，product/source证据保；仅这个后来新run清理命令再次在CreateProcess前拒绝，未执行且不重试，没有碰r52或历史拒绝目标。

r55缓冲Idle也完整12120并正常close，A14245/B13703条实际表和writtenRows一致，sample/flush各12120；窗内心跳连续显示writtenRows停在窗前A2125/B1583、sample增长、flush0，确认未删数值采样。窗后dump不进入保留12000的帧时/GC分母。两臂start/end均同静止3血/Pilot/tt_castle/Gungeon Entrance/native相机及60fps/vSync0，真实显示均一屏横排，没有same-tick或WINDOW；capacity/used起止不同，不伪造相同堆。

|臂/端|mean / p50 / p95 / p99 / max ms|>50 / >100|三代GC / 次每分钟|完整相邻间隔s|
|---|---|---|---|---|
|r54即时A|16.581962 / 16.581 / 19.456 / 20.999 / 94.069|3 / 0|3/3/3 / 0.904597|52.026,55.334|
|r55缓冲A|16.581096 / 16.591 / 19.023 / 20.867 / 87.222|3 / 0|3/3/3 / 0.904645|55.274,60.084|
|r54即时B|16.581486 / 16.569 / 18.026 / 23.888 / 83.789|3 / 0|3/3/3 / 0.904623|59.984,60.373|
|r55缓冲B|16.581731 / 16.560 / 18.113 / 24.050 / 86.213|3 / 0|3/3/3 / 0.904610|63.775,65.695|

客机逐帧**正部net-used增量均值**32.012→29.242KiB/f（约−8.65%）：定义为每个相邻used差先截负为0、累加再除12000/1024，负帧另计各3；不是整窗堆增长、allocated或writer自身申请率。整窗signed差分别40144896/7806976B；capacity431284224→431370240B、used起点346091520→345837568B、终点386236416→353644544B，端点/回收不同，不称堆增长改善。phase/残差未开启，不作完整heap账。GC次数仍3→3，有限率差约0.0015%；两个完整间隔稍长不足稳定因果，客机max83.789→86.213没有暂停改善。**证伪本窗“移后基础帧表会使GC次数减半”读法；UNCOVERED(全部日志贡献、151主因、稳定GC间隔和独立暂停)**，没有预设或据此改产品。轻量完整值和四块计数见[framewriter-summary](issue695-framewriter-summary-20261108.json)。

r55终结后已同样只读核绝对路径/重解析/归属/no消费者/四owned终结无failure、保product/source证据；仅新r55运行复制删除及本轮新TEMP测试copied-inputs删除也在CreateProcess前被拒，命令内检查/删除未执行、BLOCKED且不重试，不触碰旧拒绝目标。active Product/私有Probe bundle留继续输入，原始表/所见图/失败证据本地保留，没有完整清理或正常難度/Steam/四端结论。下一步仍需当前负载客机独有归因，不能再把量具闭合/子集排行当整体Goal完成。

## 当前六方法定向量（r56/r57）

基线自有HEAD `55870f62`、main `2a1e923e`，协议155布局候选仍不变；仅tests原nativeGC增加`ETGM_NATIVE_METHOD_NET=1`时的64-byte span。六方法为PumpReceive、UDP.Receive、TickSession、NativeEnemyQuarantine.Suppress、ReleaseNativeQuarantineObstacles、TickEnemyGhosts。native逐线程/逐槽保存QPC及首尾used，预分配65536条，窗后导出；GC callback仍无heap读/分配/IO。旧4槽activeScopeCalls保原合同，新增两槽calls在完整span表与分析显式列。异常finalizer原样返回，目标源码没有同方法递归，不新增理论guard。

候选来自当前源码而非旧日志：客机隔离组件每0.5s及预热时重新查询blocker/renderer数组；cells非null时才反射清注册。客机TickEnemyGhosts逐帧驱动已经有快照的实体，包含姿态/刚体对齐/动画/visibility/统计；ApplyEnemyVisibility每具都调用UpdateZDepth。收包adapter为每包独立byte[count]及ReceivedPacket，不能无依据复用，因为deferred消费者持有包。本轮先量这些，不改缓存/保存/线程/内容或频率。

各端独立3120剔120取3000、60fps/vSync0/native相机/960×540/UDP/Pilot/原seed，缓冲基础帧表，其它重量臂关，原伤害/不开火。r56安静、r57正常走到天然三敌房；没有在客机spawn原生AI。四端span分别12836/20223/19144/27790均无截断/无fault，native邻段时间/net各3000闭合，source-Late偏差如实保留。父子Pump/Receive、Suppress/Release是inclusive，**不能相加或把减差当完整exclusive申请账**；每调用与每3000帧均摊分母分开。

|客机方法|r56 calls / 正部净KiB每帧 / mean,max ms|r57 calls / 正部净KiB每帧 / mean,max ms|
|---|---|---|
|PumpReceive|3000 / 1.887 / 0.0385,0.2354|3000 / 6.723 / 0.1057,1.4772|
|UDP.Receive（含空返回）|9655 / 0.921 / 0.0039,0.1657|17210 / 2.005 / 0.0034,0.1653|
|TickSession|3000 / 6.884 / 0.0708,70.4089|3000 / 6.337 / 0.0459,0.2388|
|Suppress|388 / 0.0107 / 0.0050,0.0171|485 / 0.0107 / 0.0045,0.0170|
|Release obstacles|388 / 0.0027 / 0.0032,0.0134|485 / 0.0067 / 0.0029,0.0114|
|TickEnemyGhosts|3000 / 0.0480 / 0.2814,0.6254|2477 / 0.0347 / 0.2849,0.6265|

**OBSERVED**：隔离查询在此规模的时间/净used都很小、无GC overlap，不足解释这两个窗的约80ms暂停；不因源码看到数组就优化。TickEnemyGhosts是真客机成本，但mean约0.28ms/max0.63ms，不能当80ms主因。r57客机Pump正部净增更大，仍非实际申请来源/唯一原因。r56 B TickSession唯一负调用signed总−98443264B、GC overlap1，collector70.3372ms实际mask是TickSession；这只定位回收执行处，不能把累计分配全归Session。r56 A/r57 A/B collector71.1883/72.5466/69.6109ms，mask空、STW均null；各窗只有1周期，无完整相邻间隔。

四端frame mean/p50/p95/p99/max：r56 A16.591429/16.586/19.725/22.113/81.099、B16.590597/16.576/18.119/24.463/87.115；r57 A16.589754/16.590/18.787/21.017/95.992、B16.608259/16.583/17.852/27.585/86.235，>100均0。但r57 A4667/B4532倒地，保留3000分母的invalid968/524；TickEnemyGhosts客机少于3000正与死后状态有关。故r57整体`UNCOVERED(combat-load-or-life)`，不能称稳定有效战斗窗或证伪151投诉，不重跑洗绿。完整轻量值见[methodnet-summary](issue695-methodnet-summary-20261108.json)。

MonoGc私有编译0错0警告、Probe142源/19refs/0资源0错160既有警告，指定scratch DELETED；method分析7、native ABI/source7、GC分析10、heap6、frame20、bundle9通过。真实dll Marshal.SizeOf=64、field偏移0/8/16/24/32/40/48/52/56/60；独立最初48字节算术/旧四槽误报已证伪撤回，不为误报加新delegate或guard。r56/r57结束已只读核绝对路径/重解析/归属/no消费者/owned终结，保actual native/managed source和product-logs；仅各新run复制删除及本轮新TEMP bundle-test copied-inputs删除再次CreateProcess前拒绝，命令内检查/删除未执行、BLOCKED且不重试，旧拒绝目标不碰。active helper/Product/Probe bundle保继续输入，不把编译scratch清完替其它清理完成。

本轮3/4（+0），M4与客机独有长暂停主因、完整allocated/live/碎片、151代表性仍缺证。下一步应定向收包处理/复制体更新细分或代表负载，而不是据此减少可见内容或任意改GC策略。

## 当前收包细分准备（r58，未实机）

本轮基线自有HEAD `9862fd49`、main `2a1e923e`；产品155布局候选不变，#695已先登记只做离线子范围。即时扫描到他会话两个EtG，且之后换成另一组他票双端，均未调用runner、不读其游戏日志、不控制窗口/进程。本轮没有新固定窗、帧时或GC改善结论，旧r52/r57失败与缺证不重跑洗绿。

当前收包链已定位到`EtgMultiplayerSession.cs:43`的HandlePacket：Pump的即时和deferred两路调用它，世界包经`EtgMultiplayerWorld.cs:579`的HandleWorldEnvelope后分流到EnemySnap/ProjectileSnapshot等处理。`EtgMultiplayerUdpTransport.cs:194`已使用预分配ReceiveFrom，不能重修旧64KiB UdpClient申请；`:210`的每包数组/ReceivedPacket和world`:651`的inner复制仍存在，但deferred持有数据，未经定量与兼容核验不能复用buffer。EnemySnap已有sample池，ProjectileSnapshot只对首见id建state；不能把每record当新对象或把r57 Pump份额直接叫包申请量。

仅tests现有native span增加默认关闭`ETGM_NATIVE_PACKET_NET=1`，还必须METHOD_NET=1才生效。旧四GC活动槽和六方法编号不变，新增6..9分别HandlePacket、HandleWorldEnvelope、HandleEnemySnap、HandleProjectileSnapshot；status记录实际有效开关，runner记录请求开关。TLS槽扩至10，表从65536扩131072条，ABI仍64B，无新delegate/对象记录格式。按r57完整客机27790span/17941Receive calls给每次Receive最多三个新增嵌套方法的数量级估算为81613，旧65536不足；这是预分配容量依据，不是新实跑计数或绝对上界。GC callback仍只QPC/event/thread/TLS，不读heap/分配/锁/IO；普通方法首尾读used、窗后导出，异常finalizer原样返回。当前目标源码没有同方法递归，不加理论guard。

所有span仍inclusive，Pump→HandlePacket→Envelope→快照的净used不能相加或减成完整exclusive账。每方法正部/signed/negative/calls、每调用均值及每3000帧均摊保留；heap量化、回收、其它线程与nested observer成本仍混杂，不是actualallocated。旧r56/r57原六方法表用新分析器复算仍OBSERVED，未给它们补造新四槽；新packet模式及嵌套bit只经合成/静态验证，不能当运行覆盖。

r51堆内容另经独立raw复核：两端对象/类指针/浅bytes均与receipt闭合，dropped0/worldRestart0/sentinel1；客机149395533B浅对象只解释used332242944B的44.97%，未归因182847411B（174.377MiB）不是碎片。真实DLL806导出仍无GC_dump/mono_gc_walk_heap/GC_get_free_bytes，现有liveness只静态根子集；corlib/specialstatics/栈/native/handle-only根及allocator block/free-list缺口仍`UNCOVERED(root-and-allocator-coverage)`。有DLL/头文件不能推出这两条一行动态接入可用；全heap snapshot也不是marked-live/空槽表，不据差额或78ms改堆策略。

专项分析/ABI-source55项（method10、observer8、GC11、heap6、frame20）通过，pair实际分支18/静态20与预编译copy9通过；r56/r57旧格式CLI复算成功。只走指定builder PlanOnly→私有MonoGc0错0警告、最终Probe142源/19refs/0资源0错160既有警告，scratch真实DELETED。一次pair检查未传必需OutputDirectory的命令错误已纠正再执行；补充PowerShell Reflection.GetType返回null、后续调用错误，不作“缺方法”结论或ABI通过。独立静态复核确认slot/owner/bit、实际source无同方法递归、有效/请求开关及旧合同一致、未见阻断；其额外重复29项Python测试不新增验收，原缩进错位已修并最终重编。静态、编译、原生与产品验收分账；新四槽真实native覆盖仍未验。

新离线目录`build/issue695-packetnet-offline-20261108-r58-84ae775d`保登记及旧格式复算。最终TEMP Product/native/Probe保下一窗输入；初版重复Probe与本轮bundle测试copied-inputs已实际只读核绝对路径/祖先/树无重解析、成功receipt归属、无活跃消费者和真实依赖。仅这两个新目标的删除命令再次在CreateProcess前拒绝，命令内检查/删除未执行，**BLOCKED(cleanup-policy)**且不重试/换工具/移走；旧拒绝目标/正式插件/资源/个人档config/local/.codegraph不动。编译scratch清完不替其它清理完成。

当前进度：已勾3/4（本轮+0），M4与整体Goal仍未完成，未用WINDOW/N/T不适用。下一步空闲时先另登记安静/代表Boss固定窗与新唯一目录，沿3120剔120取3000、60fps/native相机/独立连续窗，只核收包子方法calls/时间/正净used与GC执行处；没有代表性或定量单点依据，不改产品/保存/线程/缓存/内容/频率/GC策略。

## 当前十方法实跑（r60/r61）

基线自有HEAD `34839182`、main `2a1e923e`，155布局产品不变。r59先准备独占TEMP bundle、实查r58最终编译结果/输入；实际PE元数据只读核四方法存在（EtgMultiplayer.EtgMultiplayerPlugin），不执行游戏程序集，撤掉上一轮Reflection空值作为存在性证据的可能误读。Probe MethodSpan元数据为SequentialLayout/六Int64及四32-bit字段，仍不冒充运行期Marshal验收。预编译copy9再通过。对他票同一live PID分次Wait-Process，A先自然结束、B后结束；最终实查无EtG才启动，现役锁各等1ms，没有绕锁或结束他票进程。

已先在#695登记r60安静/r61天然Boss唯一目录与合同：各端独立3120剔120取3000，60fps/vSync0/960×540/native跟随相机/Pilot/UDP/seed892748981/同DLL，buffered帧表/nativeGC/methodNet/packetNet开，heap/tickalloc/tickworld/phase/recovery/modinstr/chunks关。两个窗均完整RECORDED、正常close/rows/sample/flush闭合，四端native各6events/96751marks，span19552/33915/42542/88237无截断/fault；native时间/net3000/3000闭合。实际仅1屏两窗横排，ENV显示布局如实保留；没有same-tick/WINDOW配对，N/T不适用。

|窗/端|mean / p50 / p95 / p99 / max ms|>50 / >100|三代GC|collector ms / 实际执行区间|
|---|---|---|---|---|
|r60 A|16.585928 / 16.598 / 18.858 / 20.922 / 77.322|1 / 0|1/1/1|71.0498 / cameraPost→next Update残差|
|r60 B|16.592868 / 16.569 / 18.034 / 23.976 / 85.941|1 / 0|1/1/1|69.2986 / TickSession|
|r61 A|16.596261 / 16.580 / 19.702 / 21.188 / 92.626|1 / 0|1/1/1|76.2372 / PumpReceive→HandlePacket|
|r61 B|16.596423 / 16.586 / 20.577 / 23.957 / 100.420|1 / 1|1/1/1|82.8970 / productUpdate，十方法mask空|

r61双方自然到GatlingGullRoom05，初血100受控设置，窗前A92/B96.5→窗后88.5/93.5；窗内无回血/开火、保真伤害。Boss alive恒1、A原生AI1/B0、loading/dead/ghost/inputOverride/sameRoom等invalid均0，state max38、非零1259/1253帧。窗前/后所见图有真实Gull/产品复制体与Boss血条；state数不是完整像素弹幕密度，角色初血100不是正常难度/全流程验收。路线曾正常绕障碍，最终到房，没有修改旧r52失败或复制其窗口。

|客机方法|r60 calls / 正部净KiB每帧 / mean,max ms|r61同口径|
|---|---|---|
|PumpReceive|3000 / 1.932 / 0.0413,0.4598|3000 / 7.564 / 0.1376,1.3579|
|UDP.Receive（含空返回）|9714 / 0.931 / 0.0038,0.0922|26498 / 2.964 / 0.0029,0.1979|
|HandlePacket|6714 / 1.001 / 0.0078,0.2593|23498 / 4.600 / 0.0119,0.9009|
|HandleWorldEnvelope|5942 / 0.752 / 0.0053,0.0772|22729 / 3.540 / 0.0105,0.8994|
|HandleEnemySnap|433 / 0.0067 / 0.0104,0.0749|433 / 0.0027 / 0.0052,0.0659|
|HandleProjectileSnapshot|0 / 未执行，不测每调用成本|500 / 0.0213 / 0.0066,0.0365|

**OBSERVED**：Boss收包频次和净used份额变重；EnemySnap/ProjectileSnapshot在此窗很小且无GC overlap，不支持这两方法执行本身解释长暂停。不把parent−child变成完整exclusive实际申请或把world copy判主因；不同场景/堆状态不是单变量产品优化A/B。r61 B唯一长frame13711 wall100.4195、GC82.897全在productUpdate83.9191ms，nearest used445165568→338124800B、帧边界net−107032576B。回调和QPC十目标span均未包含此周期，mask空不是无GC，而是未定位到这十方法执行区间。r61 A的回收在Pump/HandlePacket，但未落Envelope；主端的执行位置不能移给客端或当累计申请来源。

**UNCOVERED**：单条>100只证明本窗出现过，不是稳定复现151长局557MiB/80–170ms、客机独有主因或修复。各窗仅一GC、无完整相邻间隔，0..5仍非独立STW。r61 A/B容量427.137/426.715MiB；native/source Late最大偏差0.0074/0.0004ms保留。插件Update均值A0.9365/B1.2152ms（含回收/嵌套观察器），不是引擎全部耗时或纯插件可优化账。

独立r60 raw复核确认帧与GC/终结；其报告中“所有span正值”、A Session均值和“只有四events”已按原表证伪：B Session唯一负调用、A mean0.0418426/max0.373ms，events确六条0..5。零span表示该方法在该工况未执行，不是采到零成本调用；主机client-only槽本就不调用。heap差额使用warmup最后Late→保留最后Late，是3000相邻区间；改成首保留endpoint→末endpoint会丢首间隔，故独立所谓“一帧偏移”不改分析器。pair start/end QPC与Late表不同读取点/收尾不直接相减冒充同区间误差；native/source偏差按实际同锚另报。r61另独立raw确认十槽/QPC/帧/负载/终结：B六GC events全mask0，GC之前末Envelope距START0.6759ms，不能据时间接近称包触发；A六events mask65且未落Envelope。retained span40854/84598、无fault，保留窗健康91.5→88.5/96→93.5与窗前边界92/96.5分开，不混时点。完整数值见[packetnet-summary](issue695-packetnet-summary-20261108.json)。

本轮未改产品或量具源码，没有新增编译；仅使用r58已完整私有编译的实际输入。四owned终结均disposed/failures空；新run实际source-evidence与product-logs已保。绝对目录/祖先/树无重解析/launch归属/no消费者/依赖实际只读核完；仅新r60/r61运行inputs/BepInEx/save/save-legacy复制及后来新r59copy-test copied-inputs删除在CreateProcess前拒绝，内检查/删除未执行、BLOCKED且不重试/换工具/移走。旧拒绝目标不碰，final Product/native/Probe/bundle和raw最小证据保继续输入，正式插件/资源/个人档/config/local/.codegraph不动。

当前进度：已勾3/4（本轮+0），M4与完整Goal仍未完成。下一步应核此次客机productUpdate内未覆盖方法及GC前累计净used来源，保收包数据为已测候选，不继续凭小快照/碎片猜测优化，也不把量具闭合当卡顿修好。

## 当前Update阶段定位（r62/r63；r64锁拒）

本轮基线自有HEAD `2aadc28b`、main `2a1e923e`，155布局产品仍不变。r62只在tests复用native marks加默认关`ETGM_NATIVE_UPDATE_PHASES`，hook现有ProfileBegin后、十ProfileMark前后、AllocFrameBegin/ProfileFrame/AllocFrameEnd前后；产品调用点一行不动。0→9..35→1为29边界/28相邻段，包含startup、诊断自身与业务段，不把ProfileMark自己开销藏进业务。marks从131072升262144，按旧实测96751+3121×27=181018容量登记；事件/方法span容量与ABI不变，GC callback不读heap/分配/IO/锁，未强制GC。

分析器保旧格式与父Update整段net正部口径，子段另表；父每帧只用0→1两端截负，不能把子段正部加总当父申请。零时长保段；缺/重复/穿插边界UNCOVERED，实际29顺序+同thread+28相邻段及ticks/net端点闭合才计一帧。旧r61CLI复算原帧/collector/cap/闭合字段不变，新子段null不补造。

独立静态初报的参数名风险与重复/交错假闭合已反证撤回：产品ProfileMark(string phase)与prefix/postfix参数名类型一致；重复序列破坏完整scope顺序，非phase穿插破坏28映射段数；新增负例实际验证，不加理论guard。其firstFrame前Late要求也撤回，真实要求firstFrame+119预热末锚。27项专项（GC17/ABI-source10）、method10/heap6/frame20、pair分支18/静态20、bundle copy9通过。指定builder PlanOnly→MonoGc0错0警告、Probe142源/19refs/0资源0错160既有警告，scratch实际DELETED。

已先登记r63安静/r64天然Boss合同，沿3120剔120取3000、60fps/vSync0/native相机/960×540/UDP/Pilot/原seed/同155产品，nativeGC/methodNet/packetNet/updatePhases/buffered表开，其它重量臂关。对他票同一live客机handle等待自然结束，即时无EtG才调用r63，现役锁允许。r63 A2282..5401/B1601..4720完整RECORDED/正常close，181018marks/6events各端无截断，method19438/33799无fault，28子段各3000、Update及全帧native net/time各3000闭合。实际一屏横排，未用same-tick/WINDOW，N/T不适用。

|r63安静|mean / p50 / p95 / p99 / max ms|>50 / >100|三代GC|collector / 执行阶段|
|---|---|---|---|---|
|A|16.591358 / 16.562 / 18.443 / 25.300 / 96.580|1 / 0|1/1/1|69.1796ms / session|
|B|16.589784 / 16.561 / 18.114 / 24.555 / 83.443|1 / 0|1/1/1|73.0728ms / combat|

**OBSERVED**：B frame4202的collector全在ProfileMarkGhostsEnd→ProfileMarkCombatBegin内，used431345664→312512512B、该frame net−118808576B，十方法mask空。现有产品PROFILE又给`combat-part=projectiles n=600 total=86.043ms max=73.226ms peakFrame=4202`，与本端nativeGC/阶段同frame吻合；该子段在`Mod.cs:1825→1834`包含TickProjectileSync、TickProjectileReflectionTransport、RefreshResourceTelemetry，不是某一个分配函数。B常态session/net/combat正部net分别8.440/2.212/2.449KiB/f，ProfileFrame/TickLog1.740/0.680KiB/f；这些是净used读数，不是日志或业务的实际申请所有权。诊断自身AllocFrameBegin/ProfileMark/ProfileFrame/TickLog等区间本次未包住GC，不证明全部日志无贡献。

**UNCOVERED**：r63仍安静，projectileSnapshot调用0、末端product map rp/pp均0，不能外推Boss复制体规模或151长局。projectiles子段GC执行位置不说明之前累计申请来源，当前源码反射传输每帧列表/预算等只是新待量候选，不直接优化缓存/池。各端一周期、无完整相邻间隔；events0..5非独立STW。A/B native/source Late最大偏差0.0007/0.0119ms保留，mark读取总18.2804/18.5476ms不是全部Harmony成本，不能与旧run帧时相减当产品改善。独立raw报告仅帧数/收据/终结和部分方法数核准，其“Update无负net”、分位数与阶段标签误报已由直接线性原表复算证伪：A frame4816 parent−139853824B/15→16 session，B frame4202 parent−118816768B/19→20 combat；ceil分位保持表中值。6000帧逐29边界/28段各3000的QPC与signed净used完整闭合，不以该独立错误改量具或虚报独立全量通过。

r64即时扫空闲后，他票先取得现役锁并起两EtG；runner等30012ms后明确`REJECTED Another controlled probe is active`，未launch本轮游戏，实际r64目录/收据不存在。终端附带缺帧表/capture文本不补造本地结果或launched字段；不再启动这个失败窗、不绕锁、不控制/读他票游戏。Boss阶段与r61具体GC执行位置仍缺证，旧r61一次>100不洗绿或反改。

新r63实际source-evidence/product-logs/原帧/marks/最小图与终结保留，四owned GAME/CAPTURE disposed、failures空、原PID已不存在。绝对路径/祖先/树无重解析与launch归属核完；初次收尾检测到本run分析消费者，未删运行副本。独立任务结束后其owned reader12868/29956已自然收束并核不存在、run无消费者，随后只对新r63运行inputs/BepInEx/save/save-legacy复制执行清理，命令在CreateProcess前拒绝，内检查/删除未执行。本轮新TEMP copy-test copied-inputs no消费者/成功receipt已核，其删除也同样拒绝，BLOCKED且两组均不重试/换工具。旧拒绝对象、正式插件/资源/个人档config/local/.codegraph不碰，final候选/bundle保后续输入。

轻量值见[updatephases-summary](issue695-updatephases-summary-20261108.json)。当前进度：已勾3/4（本轮+0），M4与完整Goal未完成；下一步复用已有projectiles子段界标定向三个调用，先量具体申请/执行，不能以阶段量具闭合或小分配优化代卡顿修复。

## 当前弹丸三调用实跑（r65/r66/r67）

基线自有HEAD `74a372c5`、main `2a1e923e`，155产品不变；r65仅tests复用method-net加默认关闭`ETGM_NATIVE_PROJECTILE_NET`，还需methodNet/packetNet才有效，旧4/6/10槽不改。新10 TickProjectileSync、11 TickProjectileReflectionTransport、12 RefreshResourceTelemetry；GC bit1024/2048/4096、native TLS13，表131072/marks262144与ABI不变。反射传输源码支持grant-dispatch nested分支、既有回调测试会驱动重入，但生产调用点只在Update，不宣称当前生产链已实证Tick递归；hook只在ThreadStatic深度0以Harmony __state保存根首尾与活动位，若nested则包含在root耗时/net、calls明确outer-only，不覆盖原起点。异常finalizer原样返回/减depth，不改产品递归或加理论guard。

指定builder PlanOnly→MonoGc0错0警告、Probe142源/19refs/0资源0错160既有警告，scratchDELETED。method12/ABI-source11/GC18通过，pair分支18/静态20与bundle copy9通过；旧r63 method表复算未补新槽。实际compiled Probe metadata六新hook存在/byref __state签名，仅读PE不执行游戏程序集，不代真实递归验收。r66/r67已真实安装与调用，反射三slot每端3000、按frame+slot唯一/10→11→12顺序，无fault/截断；没有在本窗主动制造grant重入，outer-only机制仍只静态合同与实际根span证据。

已先登记新安静/Boss唯一目录，仍每端独立3120剔120取3000、60fps/vSync0/native相机/960×540/UDP/Pilot/seed892748981/同155DLL；nativeGC/methodNet/packetNet/projectileNet/updatePhases/buffered表开，其余重臂关。等待他票同一live handle自然结束并即时无EtG+现役锁才起，没有控制他票。四端完整RECORDED/正常close，181018marks/6events各无截断，method28834/43179/55621/101784无fault，28Update段与全帧net/time各3000闭合。实际一屏横排，未用same-tick/WINDOW，N/T不适用。

|窗/端|mean / p50 / p95 / p99 / max ms|>50 / >100|三代GC|collector / 活动区间|
|---|---|---|---|---|
|r66 A|16.589350 / 16.593 / 19.682 / 22.173 / 93.604|1 / 0|1/1/1|76.9097ms / UpdateEnd→LateBegin残差|
|r66 B|16.590628 / 16.567 / 18.069 / 23.844 / 89.206|1 / 0|1/1/1|81.7419ms / cameraPost→next Update残差|
|r67 A|16.592699 / 16.589 / 20.129 / 21.818 / 101.414|1 / 1|1/1/1|84.6964ms / PumpReceive+UDP.Receive|
|r67 B|16.598473 / 16.565 / 20.904 / 24.766 / 88.452|1 / 0|1/1/1|79.3057ms / cameraPost→next Update残差|

|新方法（每窗各3000）|r66客机 正部净KiB/f / mean,max ms|r67客机同口径|主机正部r66/r67 KiB/f|
|---|---|---|---|
|TickProjectileSync|0.0560 / 0.0037,0.0759|0.0533 / 0.0223,0.4572|0.0267 / 0.2360|
|TickProjectileReflectionTransport（outer）|1.3427 / 0.0170,0.2364|1.4107 / 0.0256,0.2148|1.3893 / 1.4000|
|RefreshResourceTelemetry|0 / 0.0008,0.0157|0 / 0.0028,0.0374|0 / 0|

**OBSERVED**：三个方法在两工况均为小额/亚毫秒实际成本且无GC overlap；反射传输净used稳定较大但主客近似，不是客机独有原因，也不足解释80ms暂停。原源码`:204→206`想复用budget dictionary，`:311`root finally又置null，真实每帧创建分支会反复进入；同时两peer snapshot因真实重入不能共享scratch。此为后续单点净used候选，不据1.4KiB/f直接改缓存/池、归为唯一申请或宣布卡顿修复。原transport测试强制退出后dictionary null且带旧SHA入口，本轮未调用/绕过该测试，不改产品来迁就旧断言。

r67天然GatlingGullRoom05，Bossalive1恒、A原生AI1/B0、invalid0，state峰35/非零2109/2098帧；边界健康A92→90.5/B92.5→87.5，retained91.5→90.5/92→87.5分开。初血100受控/正常伤害不开火，所见窗前/后图有真实Gull/复制体与Boss血条，不当正常难度/完整像素密度。B回收在cameraPost→nextUpdate、三新槽与其它已测槽均不含该周期；A回收在收包，不能据执行位置归之前累计申请。当前各窗只有一GC，无相邻间隔，events0..5非独立STW，151长局557MiB/稳定客机独有长停仍缺证。

本地线性raw按各frame三slot复算与量具一致；另独立raw确认calls/net/time/分位、Boss负载/GC QPC/终结，不虚报独立全28phase重建。独立静态确认slot/owner/ABI和outer __state/异常归还，无阻断；并区分原生ReflectBullet实际重入与Tick仅源码支持的nested分支，不把测试回调重入当生产已发生。原phase已本地主分析逐3000闭合，signed子段和父端点相等，父正部不加总。独立将B说“十槽空”应读本轮十三槽均未活动，不是减少新槽范围；outer-only数据不证明实际发生递归。r66 B native/source Late最大差0.0556ms保留，不归零或把差异叫产品改善。

本轮新run actualsource/productlogs/raw最小图已保，四owned终结disposed/noFailure且原PID不存在。只读绝对路径/祖先/树无重解析/归属/依赖/no消费者核完；仅新r66/r67运行inputs/BepInEx/save/save-legacy复制及本轮新TEMP copy-test copied-inputs删除在CreateProcess前拒绝，内检查/删除未执行、BLOCKED且不重试/换工具。final Product/native/Probe/bundle保继续输入，旧拒绝目标与正式插件/资源/个人档/config/local/.codegraph不碰。

完整轻量值见[projectilemethods-summary](issue695-projectilemethods-summary-20261108.json)。当前进度：已勾3/4（本轮+0），M4与完整Goal未完成；下一步应依据剩余申请/负载选择，不继续把小成本/GC执行处当客机独有主因，不能用局部减分配代暂停修好。

## 当前收包消息族实跑（r69/r70/r71）

基线自有`2dcc4d5c`/main`2a1e923e`，155布局Product不变。先复算r66/r67阶段：Boss客机net正部8.568KiB/f、主4.489，但父Update27.029/27.732KiB/f近似，不能以收包差額叫客机总申请更大。仅tests给旧slot6/7附消息标签：默认关`ETGM_NATIVE_PACKET_TYPES`且依赖methodNet/packetNet，保十三slot/131072容量；MethodSpan末尾增两int为72B（messageType64/packetBytes68），native begin每次−1/0，随后setter就地写标签。两scope都按包头取envelope内type/bare外type；短头−1缺证，不另decode/copy。GC callback仍不读heap/分配/锁/IO，产品调用点不改。关新开关仍原十列TSV，新分析无标签不补造分型。

原group函数复用于同slot/类型，正净先每call截负、signed/negative/fault/calls保留；每call用calls、每帧用3000。inputPacketBytes是入参数组长、不是物理收包或allocated；slot6/7 inclusive不相加/相减叫exclusive账。17分析/12ABI-source/29GC通过，r66/r67四端旧十三方法指标精确不变。指定builder PlanOnly→MonoGc0错0警告、Probe142源/19refs/0资源0错160既有警告，scratch实际DELETED；pair分支18/静态20、bundle复制9通过。独立静态确认72B与__0参数绑定；其“slot6一直outer”误报已按共同函数源码撤回，不为误报改实现。

先登记r70安静/r71天然Boss独占目录与原3120剔120保3000、60fps/vSync0/960×540/native相机/Pilot/UDP/原seed/同DLL，buffered/nativeGC/method/packet/projectile/updatePhase/packetTypes开、其余重臂关。首次调用前发现他票23092活跃，runner未调用、r70目录未生成；同一live handle先等120s超时仍活、后等180s自然结束，再即时无EtG+现役锁才起。没有把观察超时当终结/重启他票。两个run完整RECORDED正常close；四端method28817/43185/53107/97932无截断/fault，marks各181018、native帧/28phase各3000闭合。8个slot类型分组calls/signed/positive/negative/fault/time与原同槽闭合；scope6/7 negative/fault/GC overlap全0，无−1类型缺证。实际仍一屏横排，无same-tick/WINDOW，N/T不适用。

|窗/端|mean / p50 / p95 / p99 / max ms|>50/>100|GC三代|collector / 区间|
|---|---|---|---|---|
|r70 A|16.587671 / 16.568 / 19.718 / 21.989 / 79.011|1/0|1/1/1|73.4922 / cameraPost→nextUpdate residual|
|r70 B|16.594388 / 16.571 / 18.152 / 24.470 / 77.657|1/0|1/1/1|72.0361 / 同残差|
|r71 A|16.593205 / 16.580 / 19.354 / 21.632 / 85.638|1/0|1/1/1|71.9563 / 同残差|
|r71 B|16.592165 / 16.583 / 20.922 / 24.399 / 92.850|1/0|1/1/1|75.1277 / session中TickSession|

|0xBF authored-audio族|A calls / 正部KiB/f / 槽内份额|B同口径|
|---|---|---|
|r71 HandlePacket|2620 / 1.3400 / 43.696%|4654 / 2.5267 / 51.037%|
|r71 HandleWorldEnvelope|2620 / 1.1427 / 46.051%|4654 / 2.0387 / 53.312%|

**OBSERVED(packet-family-net)**：Boss客机最大正净族是0xBF而非先前静态建议的EnemySnap；后者433calls/slot6 .0280、slot7 .0147KiB/f，ProjectileSnapshot711/.0480/.0480很小。0xBF客机两slot mean/max .03213/.2129、.02943/.2111ms；主.03871/.3653、.03482/.1898ms，不是客机单call特别慢。包族主客都有，只是频次/输入量不同；它是更强后续累计净used候选，不当客机独有长停主因或actualallocated。安静最大族改为不同state/pose消息，0xBF未执行，不能拿Boss百分比套静止。各端仅一GC/无相邻间隔，>100全0只说明这些有限窗没出现，旧r61/151结论不反改。native/source Late最大偏差.0004/.0005/.0039/.0004ms保留。

当前源码链有可解释候选：非ProjectileSnapshot先在`World.cs:501`复制inner做完整校验，0xBF的`Mod.cs:6745`又`Validate→TryRead`，`Delivery.cs:136`两Text.GetString；分发在`World.cs:651`再copy，client Inbox.Receive再TryRead/保raw clone，playback TryPeek clone后再TryRead；host uplink也有inbox/tick重复decode。`EnvelopeCodec.ReadGuid`当前数值构造不申请byte[16]，nested envelope被scope拒绝，不追不存在的递归。当前先量的是整个0xBF族，未细量哪次decode/copy，**不因此改缓存/池/Frame保留/保存/线程/频率/GC策略**。raw用于Equal/retry/hold/retired仍被依赖，不能删raw换内存。下一步应定向此族重复校验/解析成本，优先量具体可就地改点，而不是扩所有handler或再追EnemySnap。

r71真实GatlingGull/产品复制体、Bossalive恒1、AI1/0、invalid0；状态峰32、非零1847/1836帧，边界health89→87.5/91.5→88.5（retained B91→88.5），窗内真伤害无增加。初血100受控、不当正常难度/完整像素；所见start两图有真实Boss/血条/原生与复制体，非逐帧等价验收。独立raw与静态/编译分账，所见截图不代四端或151长局。详细槽值见[packetnet-summary](issue695-packetnet-summary-20261108.json)新增packetTypeWindows，旧r60/r61值保留。当前进度：已勾3/4（本轮+0），M4/整体Goal未完成，无产品改动，PR开放无合并部署。

独立raw最初把r71GC误写为slot6/7覆盖、把r71两表数套给四端，已重读tiny events/线性method并撤回：A mask0/所有method未含，B mask4且仅slot2 TickSession；两收包slot overlap确0，表数28817/43185/53107/97932。分型份额/帧/负载结果核准，不据误报改量具。四owned GAME/CAPTURE均disposed/noFailure、原PID已不存在，新他票游戏仅只读归属未控/未读日志。r70/r71原表/source-evidence/产品logs/边界与图已保；绝对路径/祖先/树无重解析/所有权/依赖/no消费者只读核完。仅新r70/r71执行复制inputs/BepInEx/save/save-legacy清理再次CreateProcess前被策略拒绝，内部检查/删除未执行，BLOCKED且不重试/换工具，旧拒绝对象不碰。当前Product/native/Probe/bundle保后续复现；r69 bundle-copy测试copied-inputs与API输入保交付证据，本轮未重复删除。编译scratch实际DELETED不替执行副本清完，正式插件/资源/档/config/local/.codegraph不动。

## 音频单点定向：校验很小，转测Inbox（r72/r73/r74）

自有基线`a784ad14`/main`2a1e923e`，155布局Product未改。只加默认关`ETGM_NATIVE_AUDIO_VALIDATE`（依赖projectileNet/packetTypes）的slot13，目标`AuthoredAudioDeliveryWire.Validate`；native ScopeCount14/原131072表、72B ABI不变，GC callback原样。18method/13ABI-source/29GC及r70/r71四端旧13槽/类型精确一致，指定PlanOnly和MonoGc0错0警告/Probe142源19refs0错160既有警告，scratch DELETED；pair18/20、bundle9通过。先等他票24684同一live handle，两次180s中首超时仍活、后自然结束，即时无EtG与现役锁才起r73，没有重启他票或旧失败。

r73天然GatlingGull/产品复制体，双方独立3120剔120保3000、60fps/vSync0/native相机/960×540/UDP/Pilot/原seed、buffered/旧13槽/28phase保持，只新Validate观察。完整RECORDED/正常close，method A59625/B107152无截断/fault，marks各181018、净used/time/28phase各3000闭合。slot13实际两端7291录制调用，保留7053/7045；仅标签BF/C0，分型calls/signed/positive/negative/fault/time闭合，negative/fault/GC overlap均0。实际单屏横排、不same-tick/WINDOW，N/T不适用。

|r73|mean / p50 / p95 / p99 / max ms|GC三代|collector / 执行段|Validate calls / 正净KiB/f / mean,max ms|
|---|---|---|---|---|
|A|16.590129 / 16.571 / 19.882 / 21.421 / 98.453|1/1/1|81.4919 / Pump+UDP.Receive，net|7053 / .1000 / .001139,.0578|
|B|16.602031 / 16.575 / 20.820 / 24.421 / 104.169|1/1/1|87.4663 / tail，14方法均未含|7045 / .1493 / .001218,.0449|

BF Validate A2663/.1000、B4386/.1493KiB/f；C0 A4390/B2659正部均0。BF父HandlePacket正部1.3053/2.2853，子/父正净指标7.661%/6.534%，**不是actualallocated占比或exclusive账**。**OBSERVED(small-validation-cost)**：校验解码字符串确有实测净used，但量很小，当前不支持把复杂zero-string重写当优先卡顿修复；因此本轮放弃该改法，没有修改Validate/TryRead/产品。B一次>100、GC在tail不在Validate，不能由“它每包分配”倒归本次暂停来源。

等待期间新增合法窄测试`tests/test_audio_validation.ps1`，只用指定builder编译真实整个Delivery源码与5项实际协议常量，`Validate`对`TryRead`15,444包对照全等；覆盖六kind、六site、slot/gun前导零/OwnerId0、截短/尾随/每字节及随机变异、lease/seq/浮点、NUL/孤立代理/合法代理对/256长串。源码之外的测试不替代Mono；离线.NET10万次旧Validate最终实alloc880000B、全部接受，是改前测试量，不是新产品改善。初次880104B包含打印表达式串构造，已把读数存到local后再打印复跑纠正、不倒改初结果。builder对TEMP source Git元数据查询报not-a-repository/sourceHead=null，只证明这三源窄切片编译与对照，不是完整产品候选；编译和实际测试仍0错且成功。独立静态确认真实Delivery/实际常量与测试调用，不把同一seed变异当穷举证明。未调用旧Audio ps1的强SHA/直调csc/local流程。

随后r74只复用同一slot13转`AuthoredAudioDeliveryInbox.Receive`：`ETGM_NATIVE_AUDIO_INBOX`依赖原audioValidate，status记实际模式，method和GC位8192按本run status命名；旧Validate数据不重标，原72B/14scope native r72未变无需重编。19method/13ABI-source/30GC、r73原指标/名字精确一致、指定Probe plan/私有编译与copy9通过。独立静态对r72误认13scope而报越界，已由实际source-evidence14与r73真实slot13撤回；无此缺陷，不添guard。Inbox hook覆盖client与host uplink所有实例，不当client-only。

已在#695预登记r75同合同新Boss唯一目录，但他票32624/25732随后启动；两轮各180s同一live handles等到超时仍存活，本轮不调用runner、r75目录不存在，**NOT_RUN(other-owned-live-processes)**，不当原生失败/零Inbox成本。保r74当前Probe/bundle及r72 native、Product为下次输入。r73真伤害health93→88/96→94.5、Bossalive1/AI1/0/invalid0、state峰39/非零1637/1629，仍初血100受控/非正常难度/151557MiB代表性；native/source Late差.0295/.0004ms保留。独立raw确认slot13/类型/帧/负载/GC及终结，静态不当运行。四owned GAME/CAPTURE终结noFailure，原PID不存在；本run原表/实际native及inputs中真实managed/runner/productlogs已保，source-evidence不把后来Inbox source冒充Validate源。路径/祖先/树无重解析/归属/no消费者只读核准，执行副本清理按本轮记录，不绕旧拒绝。当前进度：已勾3/4（本轮+0），M4/客机独有原因/全Goal未完成，PR开放无部署。详细轻量值见[packetnet-summary](issue695-packetnet-summary-20261108.json)的audioValidationWindow。

仅新r73执行副本inputs/BepInEx/save/save-legacy清理命令在CreateProcess前策略拒绝，内部检查/删除均未执行，BLOCKED且不重试/換工具；此前只读核准不等于这次删除完成。新r72/r74 copy-test与等价测试input/build、API TEMP保交付/兼容输入，本轮未声称清完。编译scratch DELETED不替执行复制清理；旧拒绝对象/正式插件/资源/档config/local/.codegraph不碰。

## Inbox实际成本与直接长窗问题（r75/r76）

基线自有`1262c1f8`/main`2a1e923e`，树干净、155布局Product未改，复用已指定builder编译的r74 Probe/r72 native（14scope/72B）与同bundle。此前r75未运行事实保留；这次对他票25732同一live handle180s先超时仍活、后再等到自然结束，实查无EtG+现役锁才接原登记的新r75。无重启已结束失败/非本owned进程，也不读他票日志。

r75天然GatlingGull/产品复制体、各3120剔120保3000/60fps/vSync0/native镜头/960×540/Pilot/UDP/原seed，14方法/28phase/帧净used与ticks各3000闭合。A记录54371 span、B100078，retained52344/96250，无截断/fault，marks各181018。slot13实际为Inbox.Receive、只标签BF，A2644/B4254次，正净1,331,200/2,265,088B即.4333/.7373KiB/f，signed等正部、负/fault/GC overlap均0，mean/max .003126/.0303、.002746/.0575ms。BF父HandlePacket1.3067/2.172KiB/f，子/父33.163%/33.947%只是净used指标，不是allocated所有权或exclusive账；未拆ACK份额、未据此优化GetBytes或删raw clone。

|r75|mean / p50 / p95 / p99 / max ms|>50/>100|保留GC三代|collector / 执行段|
|---|---|---|---|---|
|A|16.588986 / 16.555 / 19.720 / 21.135 / 88.013|1/0|1/1/1|74.099 / UpdateEnd→LateBegin residual|
|B|16.589503 / 16.528 / 19.719 / 23.765 / 88.872|1/0|1/1/1|71.768 / combat，14方法mask0|

**OBSERVED(shared-small-inbox-cost)**：客机调用更多但单call并不更慢，shared Inbox正净也不支持客机独有长停主因；相比Validate较大仍亚KiB/f。不以同一bundle/同seed就说跨run堆和攻击负载一致，r73/r75不是产品优化A/B。容量两端448090112B、native/source Late最大差.0004/.0002ms保留。A录制期12条GC events含warmup11249与保留14072两周期，B录制6条、保留13360一周期；保留各仅1，无完整相邻间隔。独立首次误把warmup帧当保留已纠正，我方把录制events与保留周期混为6也按实际12/6撤回，原表未改。真实Bossalive1/AI1/0/invalid0、状态峰A33/B32、非零1871/1868，边界health93.5→90/97.5→95.5（retained93→90/96.5→95.5），初血100诊断/原伤害不开火不回血，未当正常难度/151557MiB/完整像素。所见start两图有Boss/原生与复制体及弹幕，不代逐帧视听等价。四owned正常终结/noFailure，actual inputs/source/productlogs和raw最小图已保；路径/重解析/归属/依赖/no消费者只读核准，清理不绕旧拒绝。详情见[packetnet-summary](issue695-packetnet-summary-20261108.json)新增audioInboxWindow，旧r73未运行检查点不改写。

小方法定位收益已低，r76改问持续负载是否真的客机更高GC/更多长帧。已先在#695登记唯一`build/issue695-boss-frequency-20261108-r76-84ae775d`：原天然Boss/复制体、60fps/native相机/同DLL/r74Probe/seed/角色，**120+10×3000=30120**连续帧，剔120取30000、每端独立十块，不same-tick/WINDOW，N/T不适用。只buffered基础逐帧used/capacity/gc与原load/心跳/产品日志，关闭native/method/slot/phase/heap/tickalloc/recovery/chunks/modinstr，不当全部日志关闭或与r75观察器因果对照；缺native阶段账如实UNCOVERED。初血100、原伤害碰撞/不开火不补血，death/invalid保分母缺证，不改敌人/弹幕/特效/频率。

分析器仅opt-in增加frequency_windows10（旧1/4合同保留）、每相邻used差逐帧截正与负帧单计，23合成用例通过，r73/r75所有原帧结果键不变，pair分支18/静态20通过。十块rate用gc0末减首前驱的counter差/真实观测秒，阳性采样帧间隔不能还原同一帧多次GC；专门delta=2负例确认rate按20而阳性样本10，仍无独立STW。独立最初漏读rate覆盖而报事件帧分母，已按源码撤回，未为误报改产品。r76尚待即时空闲/现役锁，不预设稳定151复现或客机更差，整Goal与M4保持未验。

新r75仅inputs/BepInEx/save/save-legacy运行复制清理在CreateProcess前策略拒绝，内部检查/删除均未执行、BLOCKED不重试/换工具；此前只读核不当删除完成。raw/实际源码/产品logs保最小继续输入；旧拒绝对象与正式插件/资源/档config/local/.codegraph不碰。

## 持续Boss十块实测（r76）

自有基线`c0cf5668`/main`2a1e923e`，仍155布局Product/r74既有Probe，无新产品或native编译。跑前已登记的30120连续帧剔120保30000、十块3000、60fps/vSync0/native镜头/960×540/Pilot/UDP/seed892748981不变。只buffered基础帧表和现有load/心跳/产品日志，nativeGC/method/packet/audio/phase/heap/tickalloc/recovery/chunks/modinstr关闭；不是全部日志关闭或零开销量具，不与r75做观察器因果A/B。无same-tick/WINDOW，N/T不适用。

先等他票26844/36452原live handles自然终结，超时未当终结；即时无EtG和现役锁允许（等待1ms）才起。`build/issue695-boss-frequency-20261108-r76-84ae775d`真实RECORDED/failure空、launched2；A记录11885..42004、保留12005..42004，B记录11310..41429、保留11430..41429。sample/flush各30120，原表实际written行42007/41431一致且正常close，无丢行。秒数是全部30000行deltaMs之和，含首保留行自身的前驱区间，不是seconds末减首的29999区间。

|指标|A主机|B客机|
|---|---:|---:|
|观测秒|497.783884|497.826526|
|mean/p50/p95/p99/max ms|16.592796/16.582/20.031/21.699/97.406|16.594218/16.580/20.799/24.255/96.474|
|>50/>100|11/0|11/0|
|gc0/1/2各自增量|11/11/11|10/10/10|
|gc0次/分钟|1.325877|1.205239|
|正部相邻净used B / KiB/f|971452416 / 31.622800|1112182784 / 36.203867|
|负used帧 / signed整窗B|11 / +30150656|10 / +71233536|
|capacity B（全窗恒定）|448368640|448016384|
|used前驱起点→末B|390717440→420868096|339337216→410570752|

十块的signed/positive/negative/GC/秒数与30000整窗闭合，used前驱/末端连续；capacity范围取本块3000采样行，不含前驱。A各块gc0为1,1,1,2,1,1,1,1,1,1，B各块1；完整阳性采样间隔A10个min/mean/max41.850/44.6174/45.828s，B9个44.115/46.733/47.955s，全部阳性帧counter增量1。间隔不是collector独立起止；本窗native events不存在，阶段闭合/STW/actualallocated均未补造。

A11条>50都同帧GC阳性，wall83.037–97.406ms；B10条GC阳性wall83.143–96.474ms，另有frame36616/wall72.149ms、gc0/1/2相邻增量均0（累计计数各88），此帧原因UNCOVERED，不凭相邻GC猜原因。GC阳性帧wall不是GC独立暂停。

客机正部相邻净used高14.4866%，但GC率低9.0987%；正部不等于actualallocated，起点/回收不同，signed正差不是泄漏证据。GC后used首→末A329.386719→352.093750MiB（+22.707031），B325.476563→329.269531（+3.792969）；它们不是live锚点，不支持客机保留规模增长更多，完整对象根/allocator组成缺口不变。

天然GatlingGullRoom05/真实Boss与产品复制体持续，30000帧invalid0/Bossalive1/AI1:0，state峰两端38、非零18286/18250；保留health92.5→60/94.5→70且无任何增加，窗内不开火不回血、正常伤害碰撞。初血100仅受控诊断，state不是完整像素密度；已看两端end图有Boss/血条/弹幕/复制体，不代逐帧、正常难度、全流程或异地四端。

**OBSERVED(finite-Boss-host-client-frequency)**：本约498秒窗客机GC不更频繁，GC阳性帧wall范围未更高，>100两端均0；但客机p95/p99仍高，不能说整个帧时尾部无差异，也未量独立GC暂停。**UNCOVERED(151-long-session/client-specific-cause)**：capacity约427MiB，未达到151长局557MiB或跨层积累；不能把未见>100写成稳定不可复现、否掉真实投诉或卡顿修复。小额共同音频方法路线停止，下一步选择更代表长局/较大堆与复制体累积的场景，而非盲扩slot或改GC策略。日志开销因果未测，不据本窗关闭部分臂就否掉日志方向。

分析器只给十块补used端点/正负signed/capacity/秒数，23专项测试通过、旧r75原帧字段不变。独立静态确认块级闭合；独立raw复核帧/GC/负载/终结，首次误用29999个interval作rate分母及净KiB/f倍率已撤回，按实际30000条deltaMs之和确认，未为误报加guard或改产品。

owned游戏30288/372已终结，四owned GAME/CAPTURE均disposed、failures空。已保actual inputs四份源码、product-logs、raw帧/load/边界/最小图与分析；绝对路径/祖先/树无重解析/归属/依赖/no消费者已只读核准。仅本新run的inputs/BepInEx/save/save-legacy/helper执行复制清理在CreateProcess前策略拒绝，内部删除未执行，**BLOCKED(cleanup-policy)**，不重试/换工具，旧拒绝目标不碰。当前进度：已勾3/4（本轮+0），M4和整个Goal未完成；PR698开放，无合并/main推送/部署/Release。详情见[轻量结果](issue695-packetnet-summary-20261108.json)的bossFrequencyWindow，旧NOT_RUN交付检查点保留不改写。

## 后层轻量诊断入口（r77/r78）

自有`d53c3340`/main`2a1e923e`，155布局Product不变。首层持续窗不能代长局大堆，故只在tests扩`PairFloor`默认1、Boss可选2..5，参数/result/start/end/analyzer都登记目标层。旧未传argv与文件名/Barrier保持，旧r75/r76全分析结果精确不变；不得把首层结果重标后层。

复用现有无warp移动段为`WalkPairCombatRoute`，前层正常射击杀Boss，`FindFloorProgressionElevator`只选出口及邻房原生电梯，再用`FullRunBoardElevator`换层；不打开FullRun模式，不调用有warp的WalkCombatRoom或协作压血/回血/新枪逻辑。初始health100只第一次配置，此后换层不补血；真实伤害/死亡/导航失败保留。碰撞与shot订阅正常流程成对、换层清导航障碍。独立静态指出全局首电梯可能选arrival cabin，已改复用出口筛选；其重复shot订阅误报按release分开的两周期撤回，不添finally或理论guard。

指定builder PlanOnly与最终Probe142源/19refs/0错/160既有警告、scratch DELETED；25分析、21参数分支/23静态合同及precompiled9执行通过，不当到层或产品验收。首次新合成Boss用例缺load表真实报错，补合成输入后25通过；外层一度把旧LASTEXITCODE误报为已通过PowerShell合同失败，按实际结果更正，不改运行逻辑。

已先在#695登记唯一`build/issue695-secondfloor-frequency-20261108-r78-84ae775d`：PairFloor2/天然Boss与产品复制体/原seed/Pilot/UDP/60fps/vSync0/native镜头/960×540，30120剔120保30000、十块3000各端独立，无same-tick/WINDOW/N/T不适用。只buffered基础frame/load与既有日志，其余native/method/audio/packet/phase/heap/tickalloc/recovery/chunks/modinstr关闭；30,000 deltaMs作秒数分母、不补STW/allocated/live/碎片。只查后层长帧/GC/used/capacity，未预设557MiB、客机更差或正常难度/五层通关。他票29204/25368同live handles第一轮180秒仍活，第二轮29204自然退出、25368仍活，继续等客机而不重启，runner尚未调用；独立静态最终无剩余阻断，必须即时空闲及现役mutex才起。当前进度：已勾3/4（本轮+0），M4/整体Goal未验，产品未改/PR开放。

r77早期两份Probe DLL及precompiled copied-inputs已只读核绝对TEMP/祖先/树无重解析、归属/no消费者；最终r77c Probe/bundle与Product仍为活跃输入，轻量编译/合同结果保留。仅这些本轮退役副本清理在CreateProcess前策略拒绝，删除未执行，BLOCKED不重试或换工具。原r76及旧拒绝目标不碰；本轮没有新game输出或原生成功可报。

## 第二层重复长帧实测（r78）

自有`77f6417b`/main`2a1e923e`，155布局Product/r77c既有Probe不变。另等同一他票客机25368实际live handle，40秒后自然终结，即时无EtG+mutex等待1ms才起。原登记r78完整RECORDED/failure空；owned32248/4736自然终结，四GAME/CAPTURE均disposed/failures空。原入口正常首层Boss射击击杀/电梯到第二层，再天然MeduziRoom01/Meduzi与产品复制体；初始100血仅一次，换层不补血、没有FullRun协作压血或传送。30120连续帧剔120保30000、十块3000，60fps/vSync0/native镜头/960×540/Pilot/UDP/原seed，基础buffered frame/load与既有日志，其余重量臂关闭。无same-tick/WINDOW，N/T不适用。

A记录28240..58359、保留28360..58359，B记录27682..57801、保留27802..57801；sample/flush各30120、written实际58363/57804、normal probe-close/dropped0。分析器另外修scope文字按真实目标层，未改变旧r75/r76全结果，25专项测试通过；未改实际run源码/输入。十块signed/positive/negative/GC/秒数完整闭合，rate分母全部30000行deltaMs之和。

|指标|A主机|B客机|
|---|---:|---:|
|观测秒|499.009122|500.005699|
|mean/p50/p95/p99/max ms|16.633637/16.578/20.322/23.030/168.514|16.666857/16.580/21.611/25.734/165.745|
|>50/>100|22/17|23/10|
|gc0/1/2各自增量|22/22/22|23/23/23|
|gc0次/分钟|2.645242|2.759969|
|完整阳性采样间隔count/min/mean/max s|21/2.864/21.871048/28.746|22/10.185/21.396091/26.080|
|正部相邻净used B / KiB/f|2153959424 / 70.115867|2175836160 / 70.828000|
|负used帧 / signed整窗B|22 / +75870208|23 / +38207488|
|capacity最小→最大B|498421760→498487296|464941056→498561024|
|used前驱起点→末B|390836224→466706432|372588544→410796032|

A十块GC2,2,2,2,2,2,2,3,2,3、>100为2,2,1,0,2,2,2,3,2,1；B GC2,2,3,2,3,2,2,2,2,3、>100为0,1,1,1,2,1,1,2,0,1。客机10个>100分布八块，不再只是空房/首层偶发一个；**OBSERVED(repeated-over100-in-this-floor2-window)**，尚非独立重跑的稳定复现、151全长局或客机独有原因。主机>100反而更多，客机率仅高4.337%，正部净used近似；不能把它写成独有主因成立或产品修复。

所有>50样本同帧GC三代各+1，无非GC阳性长帧；这是相邻采样计数，不是独立GC暂停。最大A frame46773/wall168.514/used498348032→397254656，B frame49326/wall165.745/used481681408→379490304；两帧capacity恰+65536B。A唯一capacity变化在46773；B另39882 +16777216、55596 +16777216，49326 +65536，总+33619968。容量与长帧关联是待查锚点，不从页扩展字段猜libgc策略或多次GC；native events/阶段账本窗未请求，STW/allocated均UNCOVERED。GC后used首末A390672384→399364096（+8.2890625MiB）、B372965376→381181952（+7.835938MiB），不是live/泄漏。容量约A475.33–475.39MiB、B443.40–475.46MiB，仍未达到151557MiB。

**负载缺口原样保留**：A 5274个离散帧initialActorsAlive/bossAlive/AI为0（20段，首次29653、末次58359），B30000帧bossAlive1/nativeAI0；两端loading/inputOverride/dead/ghost/sameRoom异常全0。保留health83→11.5/76→15、无任何增加；边界83.5→11.5/76.5→15。state峰595/593、非零24373/24333，远高首层，但不当像素密度等价。已看start/end图有原生/复制体、血条及弹幕，不代逐帧或正常难度验收。

独立静态证实`MeduziUnderwaterBehavior`原生下潜把同actor `IsGone=true`，当前采样要求`!IsGone`必然排除这类阶段；StoneEyes不设它。但raw无IsGone/phase/instance，不能把这20段逐一归下潜、不能把A负载缺口改PASS；整窗保持**UNCOVERED(combat-load-or-life)**，客机有效窗的重复长帧事实另报。下一步只在采样旁保原始boss存在/IsGone/active/instance，旧计数不改写，再定向已复现的GC/长帧而非共同小额函数；不改产品、缓存、保存、线程或GC策略。

独立raw核准30000分母/帧/GC/堆块/生命/终结，最初把离散zero首尾写成连续范围、漏B的64KiB capacity变化已按原表撤回。actual inputs六份源码、owned product-logs/raw帧/load/边界/start/end图与分析已保；绝对路径/祖先/树无重解析、ownership/owned终结/no消费者核准。仅本新run inputs/BepInEx/save/save-legacy/helper复制清理被CreateProcess前策略拒绝，未执行、不重试/换工具；新他票32520/26484仅读PID、不读日志/控制。当前进度：已勾3/4（本轮+0），M4和完整Goal未完成；PR698开放，无合并/推main/部署/Release。轻量结果见[packetnet-summary](issue695-packetnet-summary-20261108.json)的secondFloorFrequencyWindow，不改r77 NOT_RUN交付检查点。

## 原始Boss状态短窗接续（r79/r80）

自有`a8cc7c00`/main`2a1e923e`，155产品不变。tests仅在现有PairCombatSample追加bossPresent/Gone/Active/Living/InRoom/Instance六数值，旧attackable计数条件原样；analyzer兼容旧Boss列、新presence另报，不用presence改combatLoad判词。快照仍是首次actor列表，不当全房集合；单boss记实例，多boss记0不伪造身份。没有新增产品、防御、缓存或GC策略。26合成/21参数24静态合同/precompiled9通过，指定Probe PlanOnly/142源19refs0错160既有警告、scratch DELETED；旧r75/r76/r78全分析精确不变、r78缺证不倒填。

独立静态无实缺陷，确认下潜仍旧attackable缺证、presence只快照内存在；最初“多boss保第一个”误读已按第二以后置0澄清，不据误报改实现。已先在#695登记唯一`build/issue695-secondfloor-native-20261108-r80-84ae775d`：同第二层/Meduzi自然路线/原seed/Pilot/UDP/60fps/native镜头/960×540/Product，3120剔120保3000各端独立，无same-tick/WINDOW/N/T不适用。新增raw字段+nativeGC为不同观察器，不与r78作性能因果A/B；仅启原r72 native0..5/基本marks，method/packet/audio/updatePhases/heapInventory及其它重臂关，短窗不扩262144容量，截断缺证。只问这次IsGone原字段和长帧→collector五段/容量锚，仍非STW/actualallocated/live/碎片。当前他票32520已自然退出、26484同handle仍活，r80未调用/目录不存在；等待即时空闲和mutex，不控制其进程或读日志。当前进度：已勾3/4（本轮+0），M4/整个Goal未完成。

## r80真实导航失败，未开始固定窗

另等他票26484同live handle95秒后自然终结，即时无EtG/mutex1ms才起。自有`18bcd050`/main`2a1e923e`，Product155/r79 Probe/r72 native按登记，owned26872/32920。两端正常击杀首层Boss/原生电梯到第二层，但B在361.88s于Gungeon_Joe_Trap_004→Gungeon_Brent_Hub_02导航fallback exhausted，runner报PROBE_FAILED B；A被本run终结时captureProfile close缺失，CAPTURE_PROFILE_RECEIPT_INVALID保留。**FAIL**不是第二层窗口成功、不重跑此run、不修无关导航或传送/强开门绕路。

pair-start/receipt与load表两端都不存在、sample/flush均0；A frame表heartbeat21675行，B正常close21018行，都是到房前输出，不代3000固定窗。B native status/events/marks是0计数空表，因为Begin未发生，不是“第二层零GC”或原生量具零成本；A原生表缺失，不补造collector结果。四owned GAME/CAPTURE全部disposed/failures空，actual sources/旧r72 native源/owned产品logs/失败与终结已保；错读inputs里不存在的native C源已改保r73实际helper来源，不把后来源码冒充实际源。

已核绝对run/祖先/树无重解析、ownedPID不存在、no消费者/依赖；仅本新run inputs/BepInEx/save/save-legacy/helper复制清理CreateProcess前策略拒绝，未执行、不重试换工具。r78重复长帧和A负载缺口不改写。下一步若另选新seed/新自然路线，须先另登记，不能伪装r80重跑成功；不给新产品机制、GC策略或导航修复。当前进度：已勾3/4（本轮+0），M4/整个Goal未完成，PR开放无部署。

独立raw核准r80采样0/无pair receipt、B空GC头表、A heartbeat/B close及四owned终结；“combat=false”只是runner模式字段，原正常射击/到第二层事实从日志独立读，不写成无战斗。已先登记新r81唯一`build/issue695-secondfloor-newseed-native-20261108-r81-84ae775d`，只改场景seed为892748982，原Product/Probe/native及3120剔120取3000/第二层/60fps/原镜头等合同不变，实际Boss按结果记，不筛能过地图，不与r80当产品性能A/B。启动前第二次即时检查发现他票4172/4212（parent17284）已活，**runner未调用/r81目录不存在**；按同handles等待，不控/读其日志，不重启r80失败。当前进度仍3/4（本轮+0）。

继续等4172/4212同handles125秒后自然终结，再即时空闲尝试r81时在参数入口报`FRAME_TIMING_PAIR_PARAMETER_UNSUPPORTED: Seed`，锁/游戏/输出目录都尚未建立。只在白名单放行原已有Seed参数，原ValidateRange/默认892748981/real-seed argv/result完全不改；22参数分支/25静态合同通过，独立静态确认无需Probe/native重编且其它模式默认不变。此为工具参数缺口，不当新seed原生失败。等待间他票24560/25860（parent27920）新启动，继续同handles等；r81尚未运行，已登记seed892748982合同不变。当前进度3/4（本轮+0），M4/Goal未完成。

24560/25860三轮180秒同handles仍活，后实际复查已终结；紧接着调用前即时检查发现他票35812/33448（parent25188）新双端，r81仍未调用/目录不存在。等同handles600秒到观察超时仍活，不当终结，不重启；正式151与他票进程/日志未触碰。

**新静态候选，尚未归因**：客机除本地GC长帧外，也可能看到主机采样空档造成复制体外推/停住。当前`TickProjectileSync`原约50ms发样，`SourceSampleClock`按75ms Delay和末样本后120ms外推上限；达上限才HOLD，不能把任意>100ms主机帧直接叫客机HOLD。源码可达不证明r78的具体GC造成空档，主/客长帧统计也不能相加当主观停顿次数。`SourceClockDiagLog`的hold/extrap与Frozen/Advance聚合混0x30/0x77，Frozen还包含自然目标不动，均不能当主机GC因果指标；线性0x77另有250ms keepalive/0.35s续算，不套120ms规则。当前缺逐实体sourceMillis/arrival/displayTime/mode和主机GC的实际因果链，维持UNCOVERED，不改播放时钟/频率/缓存。独立静态核准这条可达和统计限制；下一步先完成r81原生GC，不盲增trace或把此候选替卡顿修复。

## 新seed第二层原生短窗实测（r81）

他票35812/33448同handles600秒仍活，后另一段85秒实际终结，即时无EtG/mutex1ms才起已登记r81。自有`dc6e8c98`/main`2a1e923e`，Product155/r79Probe/r72native不变，seed892748982实际Boss为BeholsterRoom_AG&D_03/Beholster，不是Meduzi。完整RECORDED/failure空，各3120剔120保3000：A24904..28023保25024..28023，B24183..27302保24303..27302。written28028/27305、sample/flush3120、正常close/dropped0；owned23344/4512四GAME/CAPTURE全部disposed/failures空。无same-tick/WINDOW，N/T不适用；不与不同Boss/容量/窗口/观察器的r78作修复A/B。

|指标|A主机|B客机|
|---|---:|---:|
|mean/p50/p95/p99/max ms|16.613592/16.586/20.858/22.337/99.143|16.727232/16.562/19.395/28.764/100.629|
|>50/>100|2/0|3/1|
|gc0/1/2各自增量|2/2/2|3/3/3|
|保留秒 / gc0次每分钟|49.840776 / 2.407667|50.181696 / 3.586965|
|完整阳性采样间隔s|30.185|20.088,19.106|
|capacity B恒定|481832960|447934464|
|正部相邻净used KiB/f|58.229333|76.534667|
|整窗signed净used B|−29667328|−37912576|
|plugin Update均ms（含GC/量具）|1.097116|1.521258|

native各96751marks，无截断；A12/B18事件组成2/3完整0..5周期、各同本端主线程/generation0，所有GC落productUpdate。A collector81.2700/76.5013ms，mark73.5946/70.1909、reclaim5.5886/4.5637；B76.7901/75.6554/80.5681，mark71.0050/70.6055/74.5451、reclaim3.9405/3.5545/4.0943。五段整数ticks各完整闭合，mark占90.556–93.325%，仍无独立STW。活动位A为PumpReceive/空，B为PumpReceive/TickSession/空，只是GC执行位置，非累计分配源。

客机frame26812长100.629ms含collector80.5681，位于productUpdate但四instrumented method位全0；before used446287872→after356429824、capacity447934464不变。另一客机24467/25672 wall93.272/93.099分别collector76.7901/75.6554；主机25382/27200 wall99.143/93.678。这个新窗只单条>100，未捕r78约166ms+64KiB容量变化，不能以本窗mark主导解释那个峰值或推出堆策略。

全3000相邻native段net/time闭合，五类productUpdate/Late/probeLate/cameraCallbacks/residual各如实报；updatePhases=false，28细分未请求不说闭合。原生总net A−29667328/B−37912576与frame表净差相等。residual wall41773.4457/41041.6051ms，仍不当完整engine账；Update正部44.178667/69.365333KiB/f是净used而非allocated。native/source Late偏差max0.0004/0.0332ms，全部mark采样max0.0913/0.2133ms、总12.6970/12.6766ms保留，不当全部观察器成本。

load两端invalid0/Bossalive1/AI1:0，raw presence/living/inRoom恒1、gone/inactive0、单instance−196684/−234094；state峰54/54、非零2700/2694。保留health70→66/74→71.5无增加，边界71→66/74.5→71.5；初始100诊断/原伤害，已看end图Boss/复制体/激光与弹幕可见，未当正常难度或像素等价。此Boss没有下潜，**不能补r78的Meduzi IsGone缺口**。OBSERVED只限新窗GC分段/净used/真实负载，客机独有成因/稳定频率/暂停改善保持UNCOVERED。

独立raw核准边界/3000分母/GC/五段/净账/生命/原始presence/终结；其初次错位相邻事件得到mark0.05ms已按0..5定义撤回，未改量具。actual inputs七managed/runner与r72实际native C源、owned产品logs/frame/native/load/边界/end图已保。绝对run/祖先/树无重解析、ownedPID不存在、no消费者/依赖核准；仅本新run执行复制清理CreateProcess前策略拒绝，未执行、不重试/换工具。当前新他票16436/34620仅读PID，不读日志/控制。当前进度：已勾3/4（本轮+0），M4/整个Goal未完成，PR698开放无部署；详细轻量结果见[packetnet-summary](issue695-packetnet-summary-20261108.json)的secondFloorNewSeedNativeWindow。

## 长窗原生GC轻锚接续（r83/r84）

自有`f7d695ec`/main`2a1e923e`，155产品/r72原native不变。仅tests加默认关`ETGM_NATIVE_GC_LATE_ONLY`：只写scope4 Late heap/QPC，跳render回调注册，保原GC callback/flags/262144容量；其它方法hook的普通边界不写mark。长窗30120只需30120marks，不扩native容量。native分析opt-in频率1/4/10精确120+3000*n，默认3120不变；scope4缺/重复/首前驱缺都仍拒绝。只有scope4时30000段全为residual，不补造Update/render或把关观察器当性能优化。

31native分析/14ABI-callback/26frame分析、22参数25静态/precompiled9通过；指定Probe PlanOnly/142源19refs0错160既有警告、scratch DELETED；旧r81两端完整native结果精确不变。独立静态无实缺陷，native C/ABI/callback不变，不添guard。已先登记唯一`build/issue695-secondfloor-longgc-20261108-r84-84ae775d`：同seed892748982/自然第二层Boss/Product/native相机/960×540/Pilot/UDP/60fps/vSync0，30120剔120保30000十块各端独立，无same-tick/WINDOW/N/T不适用。只LateOnly/base buffer/native0..5开，其余重臂关，初health100一次、不补血/不开火；只追>100/>150的collector五段/容量变化，不预设166ms或归因堆策略。

等他票16436/34620同handles255秒自然终结后，调用前第二次即时检查又见新他票32536/24008（parent35096）；r84 runner未调用/目录不存在，不当原生失败，继续等待自然窗口，不读/控制其日志进程。当前进度：已勾3/4（本轮+0），M4/Goal未完成，产品未改，PR开放。

## r84长窗到房前失败，转换调查方向

等32536/24008同handles105秒自然终结、即时无EtG/mutex1ms后起已登记r84，自有`a6a6908c`/main`2a1e923e`、Product155/r83Probe/r72native不变。两端正常首层BulletKing/电梯到第二层，拟进入BeholsterRoom_AG&D_03；A334.54s在Gungeon_AG&D_Room_020 walk超时，B被本run终结时close缺失，result **FAIL(PROBE_FAILED A/CAPTURE_PROFILE_RECEIPT_INVALID B)**。没有30120/30000采样，pair receipt/load不存在，两端sample/flush0。A frame表19484行/正常close，B18817/heartbeat只是到房前输出；bufferedRequested=true而未Begin的内部pairFrameBuffered=false不是缓冲臂结果。A native空头表/计数0因为未调用Begin，B无native文件，不是零GC或量具零成本。

owned32000/36676与四GAME/CAPTURE均disposed/failures空。actual source及原native来源、owned productlogs、路径/终结/失败最小证据已保；核绝对run/祖先/树无重解析/no消费者/依赖后，仅新run执行复制清理CreateProcess前策略拒绝，未执行/未重试或换工具。独立raw核准失败/无pair/到层/终结，mode combat=false不当无正常战斗，空native不当全进程未GC。旧r80导航失败/r81短窗成功/r78重复长帧原样保留；不重启r84、不换seed继续碰运气或修无关导航。

下一步转到已经能自然抵达的场景中，按现有逐实体源时刻/到达/表现钟判断复制体是否在**本地无长帧时**受源样本空档影响，或用当前有效长窗的主机/客机实际日志定位其它申请来源；不把r84未捕峰值替解释完成。主机GC→客机样本空档仍仅静态可达，需新的实际证据，禁止累计Frozen或两端GC次数相加当因果。当前进度：已勾3/4（本轮+0），M4/整个Goal未完成，产品与正式151未改，PR698开放。

## 源样本空档量具与真实普通战斗窗（r85/r86/r87）

自有`fab50df8`/main`2a1e923e`，Product155未改。tests新默认关ETGM_SOURCE_GAP_TRACE：只0x30非seal包，host BroadcastWorldPacket wrapper接受后与client HandleProjectileSnapshot入口保QPC/frame/source/sequence/count/first8成员，SourceClockTraceRecord入口最多8槽、每id每帧一条产品mode/arrival/display/gameDelta，预分配frames×4包/frames×8样本，窗后写盘。非SDK投递/record验收/像素停顿；满表整体缺证。8槽保上一帧ID，帧N全部换新时N+1可漏一帧，N+2才释放旧槽，不做全体或完整轨迹结论；独立初次误称N+1能全释放已撤回。

分析用同机QPC、精确source/member/sequence的对应端点，HOLD episode要求连续同id/source且前后邻帧非HOLD，客机<=50ms/无GC/存活同房/游戏钟前进分别报告；source前进按uint32半周口径。任何hostGC overlap仅association不排network/queue/自然内容。9合成、26frame、22参数25静态/precompiled9通过，指定Probe PlanOnly/143源19refs/最终编译0错160既有警告、scratch DELETED；首次缺namespace真实编译失败，补using后另编。独立绑定与新life/gameDelta/exact anchors静态无阻断，不添产品防御或新GC策略。

r86原登记首层Boss/30120长窗，owned24828/3156实际起；B129.04s在Castle_Whirlydoos walk超时，A close缺失，**FAIL**、sample0/0、source-gap/pair/load全不存在。A heartbeat7883/B close7218仅到房前帧表，四GAME/CAPTURE终结failures空；不重跑洗绿或用0行作0HOLD。实际r86源已独立保，不把后来gameDelta扩展源码冒充旧run输入。

另先登记r87自然普通Combat首层3120剔120保3000，原seed892748981/Pilot/UDP/60fps/vSync0/native镜头/960×540/Product155，source-gap/nativeGC LateOnly/base buffer开，其余重臂及旧SOURCE_CLOCK_TRACE/DIAG关。保原生3血、不加血/给枪/免伤/回血/传送，不开火；不是Boss/151大堆窗口。owned14984/7960实际完整RECORDED，A2522..5641保2642..5641、B1944..5063保2064..5063，write5645/5066正常close/sampleflush3120，四owned终结failure空。

|指标|A主机|B客机|
|---|---:|---:|
|mean/p50/p95/p99/max ms|16.588556/16.581/19.818/22.453/93.033|16.619654/16.591/17.971/27.652/86.722|
|>50/>100、GC各代增量|1/0、1/1/1|1/0、1/1/1|
|观测秒|49.765667|49.858961|
|capacity B恒定|448090112|431345664|
|source-gap包行/丢行|765/0|765/0|
|playback sample行/丢行|0/0|5185/0|

实际房Castle_Easy_Bulletman_Dance_002，tracked初始3/3、AI3:0、state峰5/5，非零2583/2571。A原生死亡从frame4554起，保留3000内1088 invalid、health3→0；B活着3→1.5、invalid0。**整窗UNCOVERED(combat-load-or-life)**，不能报完整负载PASS或稳定不可复现。native全Late residual各3000算术闭合，A collector71.4505/B68.9037ms、各一次；不是独立STW或allocated。

source hook真实执行：B保留样本5032行、71个累计id，mode0=5024、mode1=8、HOLD=0。仅8条外推是末端id90/91各4帧，没有完整HOLD episode，不当客机样本从未冻结或151投诉否证。主机GC原QPC704165701035..704166415540，两侧同成员45/46/47 source70807→70889、sequence325→326，dispatch gap82.0457ms；GC前包在704165698834、后包704166519291。此一次GC没有达到120ms外推上限的HOLD证据，亦未量可见像素。两端全包distinct-source751，最大header gap约1525ms但可能因无活弹/新实体间断，不拿全体包空档代同实体HOLD。

本轮只证采样可用与有限无HOLD，客机独有主因仍UNCOVERED；不能据普通轻负载短窗改播放上限、缓存或同步频率。下一步在可持续真实负载下取更长同合同，或按已测共有GC与客机更高p99另查受控内容差异，不把零HOLD工具结果代整个Goal。r86/r87已核绝对路径/祖先/树无重解析/owned终结/no消费者，actual sources/产品logs/frame/native/source-gap/load/边界/所见图保最小证据；各新run执行复制清理CreateProcess前策略拒绝，未执行、不重试/换工具，旧拒绝目标不碰。当前进度：已勾3/4（本轮+0），M4/整个Goal未完成，PR698开放无部署。

## 当前非GC长尾：先拆已有原表，再复用恢复量具（r88）

自有`e0a0323e`/main`2a1e923e`，Product155布局候选不变。本轮不继续查旧堆导出或扩native方法slot；现有分析器新增`nonGcTiming`，在每端独立保留3000帧内同时排除native collector区间重叠和三代counter变化，再选`wallMs>25`。分位沿既有nearest-rank，native QPC四位与frame表三位不强行相等。逐帧类别仍上一Late→本Late，Update细分按真实scope，camera按实际ID，residual不叫engine CPU/GPU；缺counter列或native覆盖缺证分别保留。没有运行时探针或产品变化。

|当前构建窗|A/B 非GC帧|A/B 非GC p99 ms|A/B >25帧|客机尾帧Update/session均值ms|
|---|---|---|---|---|
|r63 Idle|2999/2999|25.3003/24.5552|35/14|9.7280/4.1141|
|r67 Boss|2999/2999|21.8181/24.7661|0/21|9.1569/7.9773|
|r75 Boss|2999/2999|21.1345/23.7645|0/7|9.8276/6.5273|

r75七条尾帧native类别总和182.7046ms：Update68.7934、Late0.0028、probeLate1.8297、camera8.8312、residual103.2475。客机frame11860 wall28.0072，Update11.0751，session(scope15→16)6.6968、world(scope25→26)3.7719；frame10992主要tail9.5942而非session，不能说一个调用解释所有尾帧。Boss额外尾帧实际落插件Update、其中session常7–9ms；安静窗则主机尾帧更多。每端各一GC的排除帧native/counter一致；旧GC/phase/残差等已有字段逐值复算不变，新增分段不倒填旧数据。

候选依据当前源码：session内TickClientRecovery每0.5s驱动PersistClientRecovery→CaptureClientJournal；当前TICKS有7–8ms峰，但聚合不能配到具体尾帧，TickSession自身native span仍小。**待证的是周期快照CPU区间，不是已否的写盘大暂停假说**。仅复用既有`ETGM_RECOVERY_TRACE`六方法(parent/span/QPC/observer)与原native28阶段，不新增slot、不改保存/线程/cache/GC策略。恢复表Late时刻在frame表之后，只用同端绝对ticks/包含关系，不能按标签硬配。逐帧writer污染明确单列，非零扰动或产品因果A/B。

已跑前登记新唯一`build/issue695-recovery-tail-idle-20261108-r88-84ae775d`：原seed/Pilot/UDP/首层Idle/3120剔120取3000、60fps/vSync0/native相机/960×540/原生3血，r39Product/r85dProbe/r72native复用，无spawn/加血/给枪/传送；nativeGC/updatePhases/recoveryTrace/base buffer开，其余方法、packet、audio、source-gap、heap、tickalloc重臂关。只问非GC尾帧与实际Persist/Capture是否关联，write/pack另报、不预设结果；不代表151战斗负载，不same-tick/WINDOW，N/T不适用。

34native分析及17恢复分析测试通过；首次新test插入位置错误导致原断言进入新作用域，已原位修正后完整执行，0项匹配的另一命令不计通过。独立初误按行位置/不完整首末区间把Update/camera/residual读错，已按真实scope/QPC撤回；未为误报改产品。原生r88先因他票34468及后起5928/30604未执行，后来同handles自然结束、即时无EtG与现役锁允许后实际完成，结果见下；先前NOT_RUN不改成失败或不可复现。当前进度：已勾3/4（本轮+0），M4/完整Goal未完成、PR开放无部署。

### r88同端QPC：五条尾帧包含采集，仍不是全部原因

自有`2166a81b`/main`2a1e923e`、Product155未改。空闲后r88现役锁等待2383ms，owned6016/9680实际起；天然前厅走入首层静止，原生3血/同房/无loading。A记录2234..5353、保2354..5353；B记录1596..4715、保1716..4715，各3120/3000完整。result RECORDED/failure空、四GAME/CAPTURE disposed/failures空。frame/native/recovery分析均OBSERVED，native相邻time/net与28Update各3000闭合，marks各181018，无截断；恢复dropped/offthread/active0。

|指标|A主机|B客机|
|---|---:|---:|
|mean/p50/p95/p99/max ms|16.588557/16.573/19.672/22.771/92.178|16.586237/16.579/18.243/24.090/84.097|
|>50/>100、三代GC增量|1/0、1/1/1|1/0、1/1/1|
|collector ms、非GC>25|75.492、8|67.4338、6|
|TickClientRecovery calls/均ms|3000/0.0002181|3000/0.1277785|
|Persist calls/均ms|0/无样本|97/3.9365866|
|CaptureClientJournal calls/均ms|0/无样本|97/3.8980052|
|EncodeClientJournal calls/均ms|0/无样本|97/0.0288990|
|Write/Pack calls|0/0|0/0|
|前Late writer均/max ms|0.0093001/0.1021|0.0093669/0.2899|

客机frame1978/2257/2350/3931/3993的native sourceLate绝对QPC区间内，实际Capture span分别4.7399/4.7408/4.1865/4.9343/4.1302ms，parent链Tick→Persist→Capture/Encode完整，所有span无GC/fault；五帧wall25.1770/25.6995/25.2588/25.2295/25.2137ms。**OBSERVED(same-end-QPC-capture-association)**：周期采集确实占这五帧的插件session区间，但不是排他CPU归因。另frame1724 wall29.1742主要world12.2892，恢复tick仅0.0005且无Capture；不能说恢复解释所有尾帧。客机GC4003在session中，但其恢复span无GC，不能把执行段当累计申请源；大暂停仍未解释。

客机GC前锚1715 counters79/79/79→终点4715的80/80/80确为1/1/1，独立初误报0已按raw撤回。used/capacity不是live/碎片：A capacity448077824、B431345664恒定；两端生命3→3。只静止首层，不外推战斗7–9ms/151长局或称产品修复。现有六方法尚未分开Capture内部，下一步复用槽位而不是修改保存策略。

r88已只读核绝对路径/祖先/树无重解析、marker归属、owned终结；actual inputs/source和产品logs保在本run。仅新r88 runtime/save/inputs复制清理CreateProcess前策略拒绝，检查/删除未执行，BLOCKED不重试/换工具。旧拒绝目标、正式插件/资源/个人存档/config/local/.codegraph不动，当前产品/helper继续保输入。

### r89复用槽位细分采集，r90原生已量到库存本体

只tests新增默认关闭`ETGM_RECOVERY_CAPTURE_DETAIL`：原0..3不变，原slot4/5分别改量`CaptureRecoveryInventory(PlayerController)`/`CaptureRecoveryEquipment(PickupObject)`；按真实nested返回类型/静态签名校验，仍六方法/原parent与__state支持嵌套，无新native ABI、容量或产品变化。status和methodmap明确真实方法，旧write/pack表按旧status保原名。分析新增signed/正部net总和、negative calls与每实际选帧/每calls分母，不叫allocated，父子不相加；无调用每call无样本。所有r88已有字段逐值保持。

指定builder PlanOnly→Probe143源/19refs/0错/160既有警告、scratch DELETED，20恢复/34native/预编译bundle9通过；曾按不存在Python测试文件得到0项，未计通过。独立static/append算术无阻断。r90在他票8340/27432自然结束、即时无EtG后现役锁2373ms实际启动，owned34580/10848；不是重启r88。原Idle/3血/3120剔1203000/60fps/seed/Product/helper/native28阶段，write/pack本窗未请求不补零，非产品性能A/B。

A记录2255..5374保2375..5374，B记录1595..4714保1715..4714，各3000完整。result RECORDED、四GAME/CAPTURE disposed/failures空，native/恢复分析OBSERVED，28phase/net/time各3000闭合。主/客mean16.586727/16.587452、p99 22.184/23.650、max78.293/82.759ms，GC各1、>100均0；不把r88→r90差异当产品改善。

客机CaptureClientJournal97均3.7018753ms；Inventory97 inclusive3.6800299、自身扣直接equipment子span后3.6183670ms；Equipment388均0.0154157ms，四次/capture合0.0616629ms。Persist97均3.7337701ms、Encode97均0.0253732ms，所有测得调用fault/GC0。A保留窗无Persist/Inventory/Equipment，窗外frame1789有1次Inventory/4次Equipment不能写全进程零。当前成本指向**库存采集本体**，不是装备序列化；self包含未标原生getter、interop/调度和观察开销，不叫纯CPU。

r90 actualsource/产品logs/最小原表、绝对路径/祖先/树无重解析、marker/owned终结已核。仅新run runtime/save/inputs删除CreateProcess前策略拒绝，未执行/BLOCKED、不重试或换工具，不触r88或更早拒绝目标。

### r91挑战模式getter候选，r92已直接量到慢调用

当前`RecoveryState`库存采集读取`ChallengeManager.ChallengeModeType`；实际原生getter通过`Instance`，当`m_instance`空时每次`FindObjectOfType<ChallengeManager>`。普通无挑战场景可能每0.5s全场景扫描，是待量具体候选；不能因看见代码就把3.6ms全部归给它。**已静态证伪`CHALLENGE_MODE_ACTIVE ? getter : None`替代**：`GunslingKingTemporary`的Start不置true，preStart也可已有对象，bool不能等价表征实例是否存在。未改产品/保存策略/缓存。

只复用slot5进一步量`ChallengeManager.get_ChallengeModeType`，owner为实际ChallengeManager、无参返回enum；`ETGM_RECOVERY_CHALLENGE_DETAIL`默认关且需captureDetail，status/methodmap真实记录，旧r90仍Equipment不重标，native与总六slot/parent/容量不变。本模式Inventory self包含未标equipment，不能与r90的self直接当收益比较。22恢复合成、指定PlanOnly与143源/19refsProbe私编0错160既有警告、scratch DELETED及bundle9通过，独立静态无阻断。

新唯一`build/issue695-challenge-getter-idle-20261108-r92-84ae775d`在他票16572/27536自然结束、即时空闲后实际执行，锁2236ms、owned1984/16336；原Idle/3血/seed/Pilot/UDP/3120剔1203000/60fps/vSync0/native镜头960×540/Product155/helper，仅r91Probe测getter，不是产品因果A/B。A2367..5486保2487..5486、B1603..4722保1723..4722，两端frame/native/recovery OBSERVED、相邻net/time与28phase各3000闭合、四GAME/CAPTURE disposed/failures空。

主/客mean16.588038/16.595562、p99 22.174/24.487、max91.700/97.606ms，GC各1、>100均0。B getter97mean3.6930010/p95 4.3925/max5.1389ms，无GC/fault；Inventory97mean3.7858330、扣getter子span后0.0928320ms，getter占其inclusive **97.5479%**。客机12条非GC>25尾帧中11条绝对sourceLateQPC包住getter3.4494–5.1389ms，另一1728无getter；仍不是全部尾帧/大GC暂停或排他CPU归因。返回值旧result均-1未采，**不能称已实测None或m_instance空**。独立raw核准统计/范围/mode/关联，实际源与owned产品logs保本run；r92新runtime/save/inputs清理CreateProcess前拒绝，未执行/BLOCKED，不重试/换工具，旧拒绝目标不碰。

已新建单因 **#713（0/3，本轮+0）**：只针对客机库存读取挑战模式的实测热点，预期getter/Inventory周期wall降≥90%，需单变量产品复测和None/Challenge/Mega/临时挑战/首读/创建前Start/替换/销毁QuickRestart等价。没有因测到慢getter就上缓存或改保存频率。当前#695仍3/4+0、M4/大暂停/整个Goal未完成。

### #713 r93读取实际返回，r94待原生

只tests getter采用typed finalizer把真实`ChallengeModeType __result`写既有result字段，异常保-1及原异常；不改getter/新增heap读或slot。分析仅该方法接受-1/0..3并分returnModes，旧r92未知-1不补None，旧Persist布尔合同不变。24恢复合成、指定PlanOnly→Probe143源19refs0错160既有警告/scratch DELETED及bundle9通过；独立typed/provenance静态无阻断。

新唯一`build/issue713-getter-mode-idle-20261108-r94-84ae775d`在31416/33196自然结束后实际执行，现役锁2065ms、owned19296/36160终结正常。A2349..5468、B1597..4716，各3120剔120保3000，原生3血/静止同房；frame/native/recovery均OBSERVED，B getter97次**真实返回0(None)**、均3.8989866ms，Inventory97均3.9941680ms，调用fault/GC0。主/客p99 22.212/24.582、GC各1、>100均0。None返回仍不单独证明不存在实例；原生慢getter机制与实例锚分开。r94actualsource/ownedlogs/终结已保，新runtime/save/inputs删除CreateProcess前拒绝/BLOCKED，未执行/不重试，不碰旧拒绝目标。

### #713 r95单点读取候选与r96同法复测

27源码抽取生命周期测试通过；完整Product397源/18refs/63PNG按指定builder PlanOnly/私编0错73既有警告、scratch DELETED。只`CaptureRecoveryChallengeMode`缓存完整原getter的None，非None每次原getter；原生setter prefix/finalizer维护mutationdepth并失效，创建中的同步capture不缓存；Startprefix/OnDestroypostfix/sceneLoaded失效，plugin卸载解绑。不使用active bool，不改存档内容/频率、线程/同步/可见内容或GC策略。固定版本targets已核、安装沿既有floor try/catch；独立guard误报撤回，没有为未来目标重命名加防御。任意外部mod绕过当前原生通知的直接Instantiate不宣称覆盖。

r96 `build/issue713-challenge-cache-idle-20261108-r96-84ae775d`只Product换r95，同r94的Probe/helper/seed/Idle/3120剔1203000/60fps/vSync0/native镜头960×540/3血，现役锁1933ms、owned15288/8296实际完整并终结。A2284..5403、B1597..4716，frame/native/recoveryOBSERVED/28phase/time/net各3000，所有测得调用fault/GC0。不是换量具臂。

|同法指标|r94改前B|r96改后B|
|---|---:|---:|
|Inventory calls / mean ms|97 / 3.9941680|97 / 0.0864144|
|原生getter calls|97|0|
|Persist calls / mean ms|97 / 4.0615845|97 / 0.1375959|
|mean/p50/p95/p99/max ms|16.595633/16.578/18.341/24.582/96.139|16.587998/16.561/17.993/21.180/87.565|
|非GC>25、GC各代|15、1/1/1|1、1/1/1|

**OBSERVED局部收益**：Inventory均值下降97.8365%、采集频次仍97、getter在保留窗无实际调用；空returnModes不补造返回。GC次数没降、A p99由22.212反增25.108且非GC尾2→31，不能称整体帧率、稳定GC或大暂停修复。B容量431312896→431345664/used起点348684288→348807168分别保留；物理环境不被“只Product变量”消除。已有恢复输出可读None不代挑战全生命周期回归。r96 actualsource/logs/绝对路径与marker/无重解析/owned终结保最小证据，runtime/save/inputs清理CreateProcess前拒绝、未执行/BLOCKED不绕过。

### #713 r97原生生命周期夹具，r98待空闲

仅tests在固定帧窗、native关闭与buffer写出后，默认关`ETGM_RECOVERY_CHALLENGE_LIFECYCLE`才真实设置Challenge/Mega/临时挑战，比较setter即时capture/native、等待实际manager请求mode与m_init，samevalue setter，再直接Destroy或Mega退出走None setter，等待原Unity对象为null后比None。actualHarmony三个patch owner核对；不是强杀敌人、造readiness或性能窗，失败原样保。r97/97b指定Probe143源19refs0错160既有警告/scratch DELETED、26frame分析通过，owner误报已按new Harmony(PluginGuid)撤回。此夹具不代场景/QuickRestart完整验收。

新唯一`build/issue713-challenge-lifecycle-20261108-r98-84ae775d`在16772/17108自然结束、即时空闲后实际执行，锁2054ms、owned23428/24904终结正常。A2241..5360、B1593..4712各3120剔1203000；frame/native/recoveryOBSERVED，B保留窗Inventory97、getter0，不是r96性能A/B。窗后原生生命周期两端三个Harmony patch owner成立；初始两次capture/native0，mode1/2/3的setter即时、真实m_init就绪、samevalue设置、原对象销毁后capture/native一致，Mega经None setter退出，其余直接Destroy。lifecycle.txt每端14行，所列有限原生路径成立，不能代scene/QuickRestart/任意直接Instantiate全部回归。

actualsource/ownedlogs/frame/生命周期原表及绝对路径、marker、无重解析和终结保留；仅新r98 runtime/save/inputs清理CreateProcess前拒绝/BLOCKED未执行、不重试绕过。#713进度0/3（本轮+0），S1实例前锚与S2场景/QuickRestart、S3战斗可见回归仍未齐，#695仍3/4+0/完整Goal未完成，未用WINDOW/N/T不适用，PR开放无部署。下一步保留本单点候选，在同法战斗/真实换层边界补证，不因局部97.84%收益关闭Goal。

### #713 r100/r101战斗单变量复测与实际实例锚

自有基线`b94ae8f3`，fetch main仍`2a1e923e`，正式151不动。#713评论14834已跑前登记：首层Combat、天然`Castle_Easy_Bulletman_Dance_002`三敌与产品复制体、seed892748981/Pilot/UDP/60fps/vSync0/native镜头960×540，各端独立3120剔120取3000；两臂同r99 Probe/r72 helper，只Product从r39布局候选换r95挑战None读取候选。初血100仅窗前一次诊断设置，正常伤害、移动/翻滚/碰撞继续，不开火/给枪，不代表正常难度。未用same-tick/WINDOW，N/T不适用。

r99仅tests增加默认关闭实例锚：slot5在getter计时首尾之外读取真实`m_instance`并按Unity-null记0/1，旧表不补造；普通Combat首次进房可选择既有Boss初血设置，不在窗口回血。26恢复、26frame、bundle9及指定Probe143源19refs私编0错160既有警告/scratch DELETED；本轮补前锚顺序断言，6项堆分析通过，编译/合成不代原生。

r100/r101均RECORDED，frame/native/recovery各OBSERVED；四端native时间/net与28phase各3000闭合，无dropped/fault/offthread。r100保留A2801..5800/B2077..5076；r101 A2749..5748/B2067..5066。独立审查曾把未剔120的3120帧调用102/101和尾100/17误当保留窗，已用实际receipt、分析selection与绝对QPC纠正，不改分析器迁就误报。

|臂/端|mean / p50 / p95 / p99 / max ms|>50 / >100|GC周期 / 非GC>25|
|---|---|---|---|
|r100前A|16.589635 / 16.580 / 19.954 / 22.464 / 92.851|1 / 0|1 / 2|
|r101后A|16.589933 / 16.569 / 20.132 / 22.402 / 93.563|1 / 0|1 / 0|
|r100前B|16.667252 / 16.579 / 18.137 / 28.507 / 95.149|1 / 0|1 / 96|
|r101后B|16.595019 / 16.565 / 18.396 / 24.466 / 85.030|1 / 0|1 / 17|

客机getter98次均3.922867ms，实际返回全None、实例前后均0→0；Inventory98均4.021699ms。96条非GC>25尾帧在各自native Late绝对QPC区间**全部完整包含**getter/Inventory/Persist，不按方法frame标签或跨端配对。结合原生getter→Instance空引用搜索分支，S1成因证据补齐；仍非CPU采样、排他全帧因果或GC分配来源。

改后Inventory97均0.086512ms，**实测−97.8489%**，getter0次；不是改后返回值或实例0→0直采。Persist98→97，对应约50秒窗边界与原0.5s节流，未减少采集频率；均7.608337→3.654467ms（−51.9676%），扣已观测直接子span的self仍3.533619→3.521490ms，原有基底未解决。后17尾也完整包含Persist/Inventory，不能把self全叫写盘：本模式slots4/5量Inventory/getter，**未hook Write/Pack**；自然运动/伤害会改变payload，旧Idle write0不能倒填Combat。剩余self归因`UNCOVERED(uninstrumented-persist-children-and-runtime)`，不据源码另修。

两臂每端GC0/1/2各增1，是1周期而非3次；客机collector76.1594→77.5222ms，mark70.1365→72.2584ms（92.09%→93.21%），**没有单次回收改善或完整相邻GC间隔证据**。容量B431124480→431345664B，起始used371671040→371929088B；两臂堆端点、伤害与时序不完全相同。四端load invalid0、三敌始终存活，A nativeAI3/B0、projectile peak4，nonzero帧A2844→2875/B2837→2866；初/终健康r100 A100→95.5/B100→97、r101 A100→97/B100→99。截图只证所见时点，不代完整视听/挑战/scene/QuickRestart验收，>100均0不证伪后层大暂停。

本轮重新解析实际x64 Mono仍806导出，GC_dump/mono_gc_walk_heap/GC_get_free_bytes不导出；object/class/size、Unity liveness与snapshot有。堆回答仍是r51静态根浅对象142.475MiB/used316.852MiB，差174.377MiB未归属；不能把约55%差额叫碎片。snapshot可研究对象图，不提供marked-live/allocator free-list；不新增dump/强制GC或堆策略改动。

r100/r101已核绝对run/祖先/树无重解析、归属marker、owned1856/11612/26552/34596终结与四GAME/CAPTURE无failure，actual七份managed/runner源及product-logs另保本run，帧/native/recovery/load/边界/所见图保留。仅这两新run的inputs/runtime/save/helper清理再次CreateProcess前策略拒绝，未执行、不重试/换工具，旧拒绝目标不碰。独立静态确认实际单次health调用与getter首尾锚在计时外，独立raw确认保留98/97调用与98次None/0→0；静态没有独立复算96尾集合，不把它的静态结论替原表QPC核验。#713 S1验收为1/3（本轮+1），S2场景/QuickRestart与S3完整可见回归仍缺；#695仍3/4（本轮+0），M4/整个Goal未完成、PR698开放无部署。下一步补原生场景/重开边界，并分开量剩余Persist子调用，不以局部收益代共享大GC修复。

交付末尾新生成的重复API分页输出`r101/gitea-read.txt`单文件清理也在CreateProcess前被拒，未执行、不重试；不是重新删除上述运行副本。API comments响应实际忽略分页并返回全量，先前按len翻页造成重复输出；已停止该会话，并以no-cache/X-Total-Count核68条评论全读、开放Issue四页读完，不改API工具或把重复页计成新证据。正式清理仍BLOCKED，当前票面/评论回读另执行，不据未执行的组合命令声称通过。

### r102剩余恢复self：只切回原Write/Pack量具

本轮自有`61d2bf8e`，fetch main仍`2a1e923e`。#695评论14843登记唯一`build/issue695-recovery-write-combat-20261108-r102-84ae775d`，原r99Probe/r95Product/r72helper和r101同Combat/房间/seed/角色/相机/帧率/初100诊断血合同，只将恢复量具切回原六槽Write/Pack，关闭capture/getter/instance细分。**是新诊断工况，不拿r101→r102称产品改善**，不改产品/保存内容频率/线程/GC策略。第一次命令误显式传pair禁用的ProbeProfile，被入口拒绝、输出目录不存在/游戏未启动；按现役pair内部固定Performance/native/desktop参数纠正后首次实际启动，不是重跑失败窗。

r102两端RECORDED并终结owned32756/23496无failure。保留A2809..5808/B2074..5073各3000，frame/native/recoveryOBSERVED，native时间/net/28phase闭合。A mean/p50/p95/p99/max16.589623/16.566/20.030/22.694/89.182ms，B16.588114/16.556/18.206/24.334/87.835ms，>50各1/>100各0，GC0/1/2各增1（1周期），非GC>25 A2/B10。

B Persist97均3.900464ms，Capture97均0.099928/Encode0.028316ms；**实际Write97均3.764522/self3.739981ms，Pack97均0.024540ms**。Write归属client-persist97，Persist扣已观测直接子span后self0.007698ms；各槽fault/GCoverlap/负净heapcalls0，正部net-used Write0.709333KiB/f、21.938144KiB/call，Pack0.037333KiB/f、1.154639KiB/call。父子不能相加成allocated或总CPU；Write self含运行时/路径/目录/file写/flush/replace与调度，不是纯disk latency。

客机10非GC>25尾有9条QPC完整含一次Persist/Write/Pack：2425/3320/3506/3630/3878/4312/4436/4622/5056；4171不含三者，保未解释。唯一GC大帧3309无Persist/Write，collector70.112ms实际在net相邻段，Write与GC overlap0；主机collector71.935ms。**仅证明此战斗负载的周期写方法成本约3.7ms，不恢复“每0.5s写盘造成20–90ms暂停”旧假设，不据此改保存策略。**独立raw复算确认97调用、9尾/1无写与GC无写。

四端工况load invalid0/三敌始终活，nativeAI A3/B0、projectile峰5/nonzero2911/2909，初终血A100→96.5/B100→98；容量A448090112/B431312896B，used起点368123904/371716096、终点383909888/381353984B。未用same-tick/WINDOW，N/T不适用。七份实际managed/runner源和product-logs已另保，绝对run/祖先/树无重解析、marker/owned终结核完；只新r102运行副本清理CreateProcess前拒绝/BLOCKED未执行，不重试绕过。原拒绝对象不碰。

### r103/r104真实场景/QuickRestart补证（跑前）

仅tests新增默认关`ETGM_RECOVERY_CHALLENGE_RESTART`：在固定窗/native关闭/buffer写出/所见图之后，两端创建真实ChallengeMode并等m_init，barrier后只A调用`GameManager.QuickRestart()`，走既有CoopQuickRestartPrefix→RestartToFoyer→EnterFoyerRestart与0x83客机路径。postfix实际产品sceneLoaded处理读取失效结果；等待两端foyer/player/旧manager Unity-null/实际callback，再比较None，创建真实GunslingTemporary replacement和原None setter销毁。没有fake场景加载/补造销毁，不代自然挑战完整视听。

27frame/26recovery专项、指定Probe143源19refs PlanOnly→私编0错160既有警告/scratch DELETED。独立静态初把验收等待可能timeout说成阻断、少用mode参数说成绑定风险，已按现役路径与Harmony参数合同撤回；没有源码必不满足前置，不为理论风险增guard。#713评论14844登记唯一`build/issue713-challenge-restart-20261108-r104-84ae775d`，原r95Product/r72helper/r103Probe、Idle/首层原seed/Pilot/UDP/native960×540/60fps/3120剔1203000/原3血，窗后另测重开。实际空闲+现役mutex后已启动owned A8448，等待同一runner，不重启；目前只是测试进行中，不勾S2/S3，#713仍1/3（本轮+0）、#6953/4+0/完整Goal未完成。

### r104原生协调重开最终结果

r104实际RECORDED并自然结束，owned8448/22900及四GAME/CAPTURE终结failure空。frame/native/recovery均OBSERVED，保留A2464..5463/B1720..4719各3000相邻time/net/28phase闭合，无dropped/fault/offthread/跨选中边界。A/B mean16.587591/16.589154、p50 16.560/16.584、p95 20.063/18.031、p99 22.578/21.225、max89.589/91.414ms；>50各1/>100各0/GC各1，非GC>25为2/1。B窗内Persist97、Inventory均0.084871ms、getter0，这不是与旧量具的产品A/B。

窗后两端`recovery-challenge-restart.txt`均四条实际结果：beforeRestart capture/native1/1、原scene tt_castle；afterRestart0/0、oldDestroyedTrue、Foyer、实际callbacks3且callbackInvalidatedTrue；foyerReplacement3/3；foyerReplacementDestroyed0/0。realplay每个Start/重开/销毁Wait都READY、Check全true，两端产品log实际“Host requested a coordinated return”与“Returned to the foyer”成立。A原native入口走现役协调重开，B实际接控制包后走同重开；不是手动LoadScene/fake manager或scene终点补造。

**收紧失效措辞**：before正mode1本来就使NoneKnown=false；posthook false只证真实callback之后状态为false，**不直接证明cachedNone true→false跃迁**。该额外跃迁研究保持`UNCOVERED(scene-cachedNone-transition)`，不把它追加成原S2新条件。按原S2“None/三正模式/首读/preStart/同值setter/replacement/destroy/QuickRestart等价”有限判据，合并已有27实际源码合成、r98三模式与r104真实重开/场景/替换证据，**S2可勾，#713为2/3（本轮+1）**。任意外部mod直接Instantiate、正常挑战完整视听、S3完整可见回归、独立GC主因及整个Goal仍未验；不因这条生命周期PASS勾#695 M4。

r104七份实际managed/runner源和产品logs另保本run，路径/祖先/树无重解析、marker/owned终结核完；仅新r104 inputs/runtime/save/helper清理CreateProcess前拒绝/BLOCKED未执行、不重试/换工具，旧拒绝对象不碰。自有r103活跃Probe/bundle留继续输入，未部署正式151。当前#6953/4（本轮+0）、PR698开放、完整卡顿Goal继续；下一步补S3所列真实可见回归及代表后层非GC/GC负载，不以约3.7ms写方法或一次重开代80–170ms暂停归因。

### r105–r108真实分配接口机制：晚装回调沉默

自有基线`2d3575de`/main`2a1e923e`，产品155/r95不变。再次解析实际Mono806具名导出，`mono_profiler_install_allocation`存在；这不等于回调可用。原source-gap短窗无HOLD不证明更长窗必无，但普通首层延长仍可能低信息；本轮改验证actual allocation能力，不再用净used当allocated。只tests默认关`ETGM_NATIVE_ALLOC_SMOKE`在固定窗结束、GC捕获关闭后启独立profiler token，allocation flag1<<7；原GC callback一行不动。不运行旧alloc291 hash/Frida身份流程，不调用私有地址/强制GC/另一libgc。

公开Unity unity-2017.4的profiler.h签名是单参install_allocation(callback)、三参callback(profiler,obj,class)，flag128；object.c正常数组max_length/string length在allocation通知前初始化，size读逻辑shallow非allocator bytes。native smoke只size/atomic main-other计数，main前64phase/size预分配，不输出对象指针/内容、不分配字符串/IO；托管byte[16]/[4096]和Mono原生相同两数组用四phase区分，窗后导出，other没有known control不作全线程覆盖。

#695评论14850预登记唯一r106 `build/issue695-alloc-smoke-idle-20261108-r106-84ae775d`，原r95Product/r105新Probe/helper，Idle首层原seed/Pilot/UDP/native960×540/60fps/3120剔1203000/原3血，其余重量臂关。实际owned4648/23308完整终结，frame/nativeOBSERVED，保留A2396..5395/B1716..4715；两端native原生数组logical size56/4136可读，**managed/native四phase callback全0**。alloc分析两端UNCOVERED(managed/native-known-array-callback)，旧r106未录flags另保UNCOVERED(allocation-event-flag)，不能把RECORDED写出状态当观测PASS，也不能叫零分配。

r107仅补公开`mono_profiler_get_events()`读取before/during/after，新的helper/Probe均重新私编；是全局OR mask不是per-token直读。#695评论14851登记唯一r108 `build/issue695-alloc-flags-idle-20261108-r108-84ae775d`，同产品/场景合同。实际owned37456/29836终结无failure，两端flags **0→128→0**，native sizes仍56/4136，callback/sampleRows/main/other仍0，TSV只有表头。全局位开启/恢复有据，token回调是否执行无据；`UNCOVERED(managed/native-known-array-callback)`，不把globalOR叫独立token回读。分析校验完整flags/前existing位/后恢复、callbackCount/writtenRows/dropped分开、已知数组尺寸差4080、空/截断都缺证，旧表不补flags。

|窗/端|mean / p50 / p95 / p99 / max ms|>50 / >100|GC周期|
|---|---|---|---|
|r106 A|16.585638 / 16.573 / 19.107 / 21.007 / 75.480|1 / 0|1|
|r106 B|16.589926 / 16.568 / 17.940 / 20.965 / 92.172|1 / 0|1|
|r108 A|16.593670 / 16.570 / 20.114 / 23.106 / 98.934|1 / 0|1|
|r108 B|16.600129 / 16.569 / 18.240 / 21.684 / 114.951|1 / 1|1|

r108保留A2440..5439/B1719..4718，B4228长帧114.951/collector92.2948ms在**先前固定窗**，不因窗后smoke制造复现；Acollector74.876ms。r106A/Bcollector68.5598/74.5856ms。各窗仅1周期无完整相邻间隔，新观察器不拿窗间分位当产品改善。独立raw确认原表/终结/0回调/globalflags与B长帧实际先后。

公开object.c的static profile_allocs初TRUE，在`mono_class_get_allocation_ftn`首次无allocation位时永久置FALSE，后加flag不恢复；这是晚装沉默的源码候选，不代精确补丁级私有值实测。只读实际DLL反汇编确认install_allocation单参写callback、per-profiler设置OR全局、get_events读同全局；array_new_specific先写length，再由一个private布尔门决定是否通知。**未读运行时私有门、不调用私有地址或改它**，不能断言已精确归因沉默。mono_gc_enable_events仅通知GC/heapresize，不是分配开关，不调用。两次同路线已给新信息（第二次global位），不第三次重复追成功；下一步如继续此方向必须合法更早安装或换可覆盖方法，不修产品来迁就量具。

8→10个smoke合成、15ABI/source、34nativeGC与27frame测试通过；指定MonoGc1源0refs0错0警告、Probe143源19refs0错160既有警告，PlanOnly→私编两组scratch DELETED。静态审查最初将RECORDED与sampleRows语义当假PASS，分析器已明写OBSERVED/UNCOVERED与64容量/实际写出/丢行，口径澄清后不增guard；flags全局归属限制保留。r106/r108实际managed/runner源/产品logs与最小原表已另保，r108当前native源另保；r106 native编译前未单独冻结源码，不能以r108新flags源码冒充它。各run路径/祖先/树无重解析/marker/owned终结核完；各新执行副本清理CreateProcess前拒绝/BLOCKED未执行、不重试/换工具，旧拒绝对象不碰。

### 原票验收口径纠正（不改写历史失败）

重新逐字核#713 S3：只产品变量、getter/Inventory至少−90%、列帧分位/GC/calls/net/负值与“所列可见行为回归”；“所列”是S2的None/三正模式/首读/preStart/同值/replacement/destroy/QuickRestart，不是全游戏像素视听。r94/r96 Idle与r100/r101 Combat单变量分别−97.8365/−97.8489%，getter97→0/98→0、GC如实1→1；r98/r104原列有限原生等价已验。此前因后加“完整视听未齐”阻止S3属于扩大验收，本轮明确纠正：**#713 S3可勾，3/3（本轮+1）**，不关闭票、不将它称共享大GC或整个Goal修完。scene-cachedNone跃迁、自然挑战完整视听/任意外部mod与后层负载边界继续缺证，不额外追加成原票拒收条件。

#695 M4原文只要求证据指向的“单点修复完成同法复测与可见行为回归”，未要求GC率下降/共享大GC全部修复；#713有限修复因此支持 **M4勾选，4/4（本轮+1）**。这是有限诊断清单，不等于用户原始“客机卡顿成因修掉”的完整Goal；大GC暂停/客机独有后层负载/完整性能目标仍未解决，Goal保持active，两票及PR保持open，正式151未动。下一步推进真正剩余大暂停与代表负载问题，不再为已验有限票凭空新增验收门或重复跑小热点。

### r109持续战斗：源间隙与主机GC关联，不是HOLD因果

本轮自有`dadd1b81`、fetch main仍`2a1e923e`，155/r95Product不变。先只读核更早安装：实际Mono导出`mono_profiler_load`与Mono driver的--profile/mono_profiler_startup有实现；嵌入宿主须主动调用，实际UnityPlayer没有该接口/--profile字符串，managed preloader执行时已可能触发sticky profile_allocs。**UNCOVERED(early-allocation-install)**，不冒称Unity支持该启动参数，不试私有钩子/改私有门/堆策略。后转现有源时钟路径，不第三次重跑晚装回调。

只tools在原HOLD分析之外加固定**>100ms观察到的相邻成员dispatch间隙**：host发送与client handler的同host0x30 `(sequence,sourceMillis,id)`匹配，保QPC/本端frame实际锚、client正常帧/生命/GC与hostGC overlap分开。member与unique packet pair、joint去重各有分母；arrival区间另列采到的mode，空样本不是mode0。host/client各自retained边界，缺life或未匹配均null；初始actor计数可缺不能补三敌。first8只观测成员，不默认连续发包或全量。16sourcegap合成、34nativeGC、27frame通过；独立静态最初混B本地id的误报已按host0x30 wire实际域撤回，未为误报加guard。旧本会话r87原表复算零>100成员间隙/零HOLD，未重跑或洗绿死亡缺证。

#695评论14858已预登记唯一`build/issue695-sourcegap-combat-long-20261108-r109-84ae775d`：首层天然`Castle_Easy_Bulletman_Dance_002`/产品复制体、原seed/Pilot/UDP/native960×540/60fps/vSync0，**30120剔120保30000，各端独立十块3000**，不same-tick/WINDOW，N/T不适用。原r107Probe/helper、r95Product复用，只buffered基本frame/load/nativeGC LateOnly/sourcegap开，其它重臂/窗后smoke关；初100诊断血一次、原伤害/移动翻滚、不回血/开火/给枪。不是产品A/B或正常难度。先前他票37332/38120同handles自然终结后，重新扫描空闲+现役mutex1ms才实际启动owned22828/35176，不读控他票日志，不因观测timeout重启。

r109最终RECORDED、四GAME/CAPTURE disposed/failure空，原表/flush/close数闭合；native time/net各30000闭合、sourcegap无丢。**frame整体UNCOVERED(combat-load-or-life)**：初三敌逐步减少，A三/二/一/零各13305/862/8498/7335帧，B13298/866/8493/7343。A首次少于三16146、全无25506；B15380/24739。玩家全程活且同房、HP A100→76/B100→88.5，B nativeAI全0/A随actor0..3；projectile peak6/nonzero21130/21041。原30000分母保留，不把后段抽掉制造固定负载或通关通过。

|端/保留范围|mean / p50 / p95 / p99 / max ms|>50 / >100|GC周期 / 次每分钟|
|---|---|---|---|
|A2841..32840|16.595666 / 16.577 / 20.064 / 21.981 / 102.586|11 / 4|11 / 1.325647|
|B2082..32081|16.600173 / 16.567 / 18.371 / 24.953 / 101.858|12 / 2|12 / 1.445768|

所有>50同帧GC0/1/2各1（不是相加三次），Acollector77.8934–91.6827/B76.4828–88.0567ms。A完整间隔41.594/45.650/45.121/45.049/45.208/49.228/48.684/48.714/50.661/62.063s；B40.693/40.542/40.624/40.615/40.535/40.711/43.280/43.336/44.190/46.857/50.346s。A十块GC1,2,1,1,1,1,1,1,1,1，>100为1,0,0,1,1,0,0,0,0,1；B2,1,1,1,1,2,1,1,1,1，>100为1,0,0,1,0,0,0,0,0,0。B非GC>25有273/A21，不能因较高尾数就归因某未量段；本臂LateOnly所有未标记工作仍residual。

**新关联OBSERVED**：A/B0x30 packets各6013行、sequence集合20..6032/source/member同条一致，最大records6，故本窗first8包含所有这些包记录；保留A5979/B5980包。B实际playback40201，剔预热后40057/518实体，mode0=40014、mode1=43、**HOLD0**。15个>100ms成员间隙/9个packet pairs重叠**8个唯一hostGC周期**；均exact arrival、client retained正常≤50ms、活/同房/无本地GC。dispatch116.3108–144.3094ms、arrival115.4883–149.1469ms；区间采样均插值/外推无HOLD，不把source-gap或Extrap改称可见卡顿因果。只有其中10成员/5packet pairs两端仍三初始敌，另外5保actor下降/最后一条host零初始敌边界。hostGC可能影响源样本间隔成立为关联，不排除网络/队列/自然采样，不据此调Delay/120ms/同步频率/内容。

容量A448163840→464941056/B431345664→448122880B；used起点413016064/416444416、终点370749440/366559232B，正部net-used31.6777/33.8835KiB/f、负帧11/12。不是actualallocated/live/碎片或同堆对照。原>100零的短窗现在捕到重复GC长帧，但主机>100更多、轻弹幕/渐降负载与151长局不同，客机独有大暂停主因和稳定重载复现仍缺证。

本run七份实际managed/runner源、native源码与产品logs另保，最小frame/native/source/load/边界/所见图本地留。绝对路径/祖先/树无重解析、marker/owned终结核完；仅新r109运行副本清理CreateProcess前拒绝/BLOCKED未执行、不重试/换工具，旧对象不碰。独立raw按30000确认GC/源包同键/actor下降/终结；其40201/520ids与mode40157/44为含预热，已明确不混保留40057/518/40014/43。#695有限4/4（本轮+0）、#7133/3+0，两票/PR开放无正式部署，完整卡顿Goal仍active。下一步应测同关联中的实际显示轨迹或可持续代表后层负载，不以零HOLD或source间隙关联代修复，不再重复已验库存热点。

### r110位置投影量具；r111已登记、尚未启动

本轮自有`849a2862`/main`2a1e923e`、r95Product155保持不变。r109 source mode在`SourceClockTraceRecord`处只读取target查询模式，后面仍有ClampCorrection和刚体Velocity应用，不能用mode0/1或该回调时点替最终显示位置。复用现役lightRecording→LatePassiveClient采样入口，只tests新增默认关`ETGM_SOURCE_GAP_POSITION`：原最多8个当帧selected0x30实体，在Late读取实际sprite.transform位置、主相机WorldToScreenPoint/pixelRect投影、camera位置、objectId/active/rendererEnabled（缺renderer记−1）、BraveTime gameDelta，预分配frames×8值类型缓冲，窗后一次导出。非全像素、非遮挡/整组可见性，Late顺序不保证最终物理/渲染顺序。

反射字段与remoteProjectiles映射只窗前取；boxed uint仅id入槽时存一次，不每Late分配key。产品src/native/helper不改，不减弹幕/更新/频率。常态不开新开关不创建位置缓冲或采样；观察器自身成本仍在下一相邻帧间隔内，是ENV混杂，不能拿r109→新臂当产品改善。

sourcegap分析只在位置明确请求时读取新表，旧录制不补造。每个exactarrival gap按本端绝对QPC取**实际内部样本跨度**，连续frame/递增ticks/同objectId才比较；active/renderer/inView、gameDelta>0、local QPC wall≤50ms分项输出。缺/丢/非有限位置/跨对象保持UNCOVERED。world步≤0.0001、screen步≤0.5px是跑前固定的diagnostic阈值，分别统计次数及连续QPC停步跨度；world/screen分开、screen包括camera运动，不称任何阈值为玩家投诉或HOLD像素判据。采样不足完整arrival gap不外推未采端点。

23sourcegap专项合成（含旧表无位置、file丢行、非有限数、内部ticks筛选、真实表接线、暂停vs正常墙帧/对象变化/停步跨度）、27frame通过。指定builder PlanOnly→最终r110b Probe143源19refs0错160既有警告/scratch DELETED，私有TEMP候选已接r110 bundle；只一行positionStage元数据补清后最终重编，未将前一候选称最终原生。独立静态最初误报IDictionary/boxeduint与lightRecording分流、跨gap/双时钟，已据System.Collections.IDictionary合同和实际入口撤回；没有真实阻断，不为误报新增guard。编译/合成不代native轨迹证据。

#695评论14884跑前登记r111唯一`build/issue695-sourcegap-position-20261108-r111-84ae775d`：原r95Product/r107helper/r110bProbe，首层Combat天然三敌/产品复制体、原seed/Pilot/UDP/native960×540/60fps/vSync0、**12120剔120保12000四个3000独立块**，无same-tick/WINDOW、N/T不适用。初100诊断一次、正常伤害/移动翻滚、不回血/开火/给枪，缩短时长是另一观测窗，不筛r109尾帧或改变原30000失败/缺证。native LateOnly/sourcegap+position/basebuffer开，其余重臂/窗后smoke关。只问源间隙中的Late轨迹是否停步，不预设有HOLD/停顿，不据新工具改外推策略。

实际**r111未启动/目录不存在**：他票11244/38364即时live后，同handle依次等待自然终结；重新扫描发现新他票8028/12320，launch前check拒绝，未调用runner或创建输出目录，非一次实际运行失败。其后再次等同handles180s仍活；接续本轮8028/12320自然结束，重新扫描已有新他票38596/12228，没有读其日志/控窗口/暂停/停止或抢锁。原生结果`UNCOVERED(native-position-window-not-run)`，#695有限4/4（本轮+0）、#7133/3（本轮+0），两票/PR开放、整体Goal继续。r110b私有Probe/bundle保下一合法实机输入，builder scratch实际删除；没有游戏运行副本可清。仅此前新中间候选`%TEMP%/etgm695-position-probe-20261108-r110-84ae775d`删除组合命令在CreateProcess前被拒，内部检查/删除均未执行，**BLOCKED(cleanup-policy)**；未删除、不重试或换工具/移走绕过，最终r110b和active bundle仍为后续输入。旧清理拒绝目标不碰。

接续专项再次通过6heap/23sourcegap/27frame分析用例；一次frame文件名未匹配显示0项，不计通过，随后按实际文件执行27项。r109原表新分析器仍HOLD0/15成员间隙、positionRequested=false，不给旧表补轨迹。静态、合成、原表复算与私编均不代r111原生或像素证据。下一步真正空闲时只执行已登记r111，不因为观测等待结束就重定义成功或补造轨迹；本轮没有新产品/堆策略/保存/线程/频率变更，未用WINDOW、N/T不适用。

#695/#713票面已回读为4/4、3/3（本轮+0），评论14896/14897只报诊断进展。仅本轮新TEMP交付输入`etgm695-position-delivery-20261108-r110c-84ae775d`四份正文/评论JSON的检查和删除组合命令也在CreateProcess前被拒，内部核验/删除未执行，BLOCKED且不重试/换工具；API输入已使用并回读但未清理，不含凭据。拒绝前未声称完成核验或删除；旧拒绝目标不碰。

### r111已实际完成：源间隙没有对应世界停步

本轮基线`4f1f53e8`/main`2a1e923e`，原r95Product155不变。原他票12228/38596按已确认live同handle自然终结，即时无EtG/现役mutex等待1ms后首次实际执行已登记r111，没有重跑旧失败；owned A36504/B38056，四GAME/CAPTURE均disposed/failures空。RECORDED两端12120剔120取12000，A2652..14651/B2053..14052，四个3000独立块，无same-tick/WINDOW、N/T不适用。场景/seed/Pilot/UDP/native960×540/60fps/vSync0依合同，实际副屏纵排；初100一次/正常伤害/移动翻滚、不开火回血。两端三初始敌全程3、A nativeAI3/B0，load invalid0，HP100→87.5/93.5，projectileStates峰5/非零11412/11383；是有效轻载三敌窗，不代表151密弹幕/后层长局。

|r111保留帧|mean / p50 / p95 / p99 / max ms|>50 / >100|GC / 每分钟|
|---|---|---|---|
|A 12000|16.598716 / 16.572 / 19.887 / 21.775 / 94.724|5 / 0|5 / 1.506141|
|B 12000|16.600159 / 16.577 / 18.114 / 24.563 / 103.102|5 / 2|5 / 1.506010|

native time/net各12000闭合，但LateOnly只整帧between-boundary residual，不冒称完整engine细分/allocated。全部>50同区间GC；B10357/12862 wall103.102/101.1591、collector84.7724/79.4059、净used−96649216/−96378880B。主机collector71.2666–76.4748、客机70.7088–84.7724ms，只有0..5、独立STW缺证；非GC>25 A6/B64/max42.5389/32.7242，未细分不叫CPU来源。A完整GC间隔37.923/41.023/43.599/40.698s，B44.370/43.290/43.086/41.580s；capacity431386624/431529984B，used始405991424/409931776终396341248/369831936B，正部net35.9537/36.4280KiB/f不是allocated/live或堆策略对照。

source A3309/B3310包，B额外seq18在A首包之前；公共seq19..3327/source/member同键，maxrecords5。B保留playback24142/306entities，mode0=24111/mode1=31/HOLD0；保留位置24129、全表24265/playback24278差13，均保留窗但不在本次9gap内。没有skip原因字段，不倒推13条为何消失，也不补target冒充实际sprite。buffer丢0不代表没有条件跳过。

9成员>100 dispatch聚5packet pairs，均同实际seq/source/id exactarrival、living同房、client≤50ms/无localGC、5个hostGC重叠；三初始敌各端均3。7轨迹全部active/renderer/inView，另id90始终screenY<0、id227前4样本screenY>540后入屏，两个可见性仍UNCOVERED。每条内部连续同objectId/递增QPC、BraveTime>0；9条世界步全部>1e−4，**本次内部观察跨度未见世界停步**。只有id30一个screen步0.4091px≤0.5、跨度16.2497ms，其世界仍移动，不能称持续卡顿，screen含camera。观测span82.8262–131.4858ms小于arrival99.7071–149.2825ms，不外推gap未采端点；末组dispatch102.7873而arrival99.7071，不能把全部arrival叫>100。不是像素/遮挡/最终渲染顺序、不是投诉否证或排他hostGC因果，不据此改Delay/外推/频率/内容。轻量完整数见`issue695-source-position-summary-20261108.json`。

独立raw核保留帧范围/四块、GC/超限、三敌/生活边界、包键、13缺采和9轨迹与所见相符；其分位仅读取未独立重算，不声称独立全量通过。七份实际managed/runner源及当前native源、product-logs另保；原表/GC/load/截图与轻量结果留。仅新r111运行副本inputs/runtime/save/BepInEx/helpers检查删除组合命令CreateProcess前拒绝，内部核验/删除未执行；随后另一次只读核绝对路径/祖先/树无reparse、marker/terminal/noConsumer，未重删或换工具。**BLOCKED(cleanup-policy)**，原拒绝对象不碰，正式插件/资源/存档config/local/.codegraph不动。

### r112默认关GC线程CPU量具；r113已登记启动

客机>100仍伴自身GC，单个wall envelope不能区分回调线程CPU与调度/worker等待。只tests native新增`ETGM_NATIVE_GC_THREAD_CPU`，原GcEvent24B/QPC/ABI不变，旁表40B/8192预分配同event index；CPU开时GetThreadTimes(GetCurrentThread)取kernel/user FILETIME和独立QPC采样括号，无managed/heap/IO/锁，窗后导出。原helperCPU关不绑定新exports。parser仅valid/同thread/非负单调/对应index才给collector与五phase CPU；旧表`UNCOVERED(thread-cpu-not-recorded)`，signed wall−CPU不截0或叫精确offCPU。100ns是单位不是精度，总CPU不含worker、观察器成本和计账粒度仍混杂，非STW/live/碎片/堆策略因果。

指定builder PlanOnly→native1源0refs0错0警告/Probe143源19refs0错160既有警告，scratch DELETED；16ABI/source、41GC分析和23sourcegap通过。首observer新增测试误带旧body变量NameError已修再跑16通过，未计首失败；r111旧表新parser原数不变、CPU仍缺证。独立静态无真实阻断、只确认接口/事件QPC/默认关/缺证/量化限制，不当原生CPU通过。

评论14905跑前登记唯一r113 `build/issue695-gccpu-position-20261108-r113-84ae775d`：原r111合同/12120剔12012000四块、r95Product不变/r112新native-Probe，仅新CPU臂开，原sourcegap/position/LateOnly/buffer保、其余关，非productAB。他票5908/29932按confirmed-live同handles自然结束，实查空闲/现役mutex1ms后启动，owned A38876/B32544；同runner一直等到RECORDED、四GAME/CAPTURE disposed/failures空，没有超时重启。A2699..14698/B2061..14060各12000，frame/native time/net闭合，CPU各30/30行/valid1/同线程/计数单调。第1个B周期active在Pump/Receive只说明执行点，不能把累计申请归它。

|r113各5个collector|QPC wall ms|callback线程CPU ms|
|---|---|---|
|A|69.5896 / 73.2575 / 76.8608 / 77.8969 / 72.3977|62.5 / 78.125 / 78.125 / 78.125 / 62.5|
|B|89.6116 / 82.6414 / 88.5689 / 93.8490 / 91.1736|93.75 / 78.125 / 78.125 / 93.75 / 93.75|

**OBSERVED(callback-thread-cpu)，归因仍UNCOVERED**：raw kernel/user全是156250个100ns单位的整数倍，即本窗读数呈15.625ms粒度；并非微秒精度。累计A CPU359.375/wall370.0025、B437.5/445.8445ms，单次signed wall−CPU有负，原样保留。最大GetThreadTimes采样wall0.0016ms、event→sampleEnd0.0024ms只是括号，不是整个observer成本或计账误差上界。不能用这些数把精确offCPU设为0、排除调度/worker等待、把各phase零CPU读作没工作，或将角色CPU差归heap/live/碎片；完整allworker和独立STW仍缺证。

r113 A frame mean/p50/p95/p99/max16.597195/16.567/19.913/21.768/96.833ms、>50=5/>100=0；B16.603320/16.574/18.191/24.633/110.913ms、>50=5/>100=4，GC各5（不把三代相加）。B2697/8242/11031/13866四帧wall106.8895/105.1130/110.9128/108.5649、collector89.6116/88.5689/93.8490/91.1736，净used约−103至−108MB；仍是localGC而非正常客机源间隙。非GC>25 A6/B72。GC完整间隔A37.527/40.676/41.744/41.282s、B46.255/45.783/46.294/47.055s，均约1.506次/分钟，不作r111→r113产品改善。B容量481644544 vsA431345664B，used始451444736/406753280；起始堆已不同，不归新增CPU量具或定为heap causal。初始敌自然下降3→2→1：A8887/1188/1925、B8889/1207/1904帧，首次少三A11586/B10950，完整分母保留；没有dead/loading/input问题，但三敌固定负载的后段缺口明确保留。HP100→84.5/93，B nativeAI0、弹丸状态峰5。

r113 source各3085包/seq19..3103，保留playback21647/285entities（mode0=21625/1=22，HOLD0），位置21633（全表21778、playback21792，差14未补）；8成员间隙聚3packet pairs且client本地正常/living无GC，均active/inview，但末1成员各端只余1初始敌，三敌条件只7。仅id150有1个world停步16.7317ms、同段screen仍0.9338px>0.5，其余连续运动，screen停步0；不叫持续可见暂停或据此调整表现策略。完整gap内跨度小于arrival仍不补端点。当前`>100`已在轻载客机重复捕到（r1112/r1134），但不是151167帧密弹幕同现象/客机独有原因闭环。

七份实际managed/runner/native源码与产品logs已另保，本轮帧/GC/CPU/位置/load/截图本地留。当前#695有限4/4、#713所列3/3本轮+0，PRopen/正式151未部署、完整Goal仍active；下一步优先客机大堆构成/可持续代表负载或分辨率更高的CPU证据，不能据source零HOLD、单步停住或粗CPU读数改产品/堆策略。

独立CPU原表核10周期delta/15.625ms粒度、两端累计/terminal/12000一致，无raw反例；非allworker或因果验收。仅新r113运行副本清理组合命令同样CreateProcess前被拒，内部检查/删除未执行；随后只读核绝对路径/祖先/树无reparse、marker/终结/noConsumer，未重删。**BLOCKED(cleanup-policy)**，保最小证据及active Product/r112native-Probe-bundle继续输入，运行复制未清理，不重试/换工具/搬移绕过；旧拒绝目标不碰。

#695/#713本轮票面4/4、3/3（+0）已回读，评论14910/14911仅报诊断/缺证/下一步。仅新r112离线目录四份API请求正文/评论JSON的检查删除组合命令也CreateProcess前拒绝，内部检查/删除均未执行；不含凭据，已用并回读但未清理，BLOCKED且不重试/换工具，登记评论输入保本轮跑法依据。旧拒绝目标不碰。

### r114战斗静态根类普查：used差不等于对象/碎片差

基线自有`6c3a5da3`/main`2a1e923e`，r95Product155/r112Probe-native不变；评论14915登记现役Combat首层天然三敌/产品复制体、原seed/Pilot/UDP/native960×540/60fps/vSync0、12120剔120取12000四独立块、初100一次正常伤害/移动翻滚不开火回血。只buffer/nativeLateOnly与窗后inventory开，CPU/sourcegap/position/方法关，是堆组成诊断非productAB。即时无他票EtG/现役mutex1ms首次起，owned28488/10520四terminal disposed/failures空。A2705..14704/B2064..14063，各time/net12000闭合、frameOBSERVED；A mean/p50/p95/p99/max16.588677/16.572/18.722/21.962/87.468、B16.596426/16.573/18.112/24.664/93.611ms，>50各4/>100各0、GC各4。非GC>25 A13/B82仍未归因。后段3→2初始敌保留A11101/899、B11118/882帧，BnativeAI0；无death/loading，不冒称持续三敌固定重载/151复现。

窗后静态根类普查A1177802对象/4012类指针、154760698B浅对象（147.5913MiB）；B1159033/3959、154742714B（147.5742MiB），drop0/worldRestart0/sentinel1、原TSV字节/对象计数闭合。inventory usedA341127168/B401809408B（325.3242/383.1953MiB）、capacity431345664/431108096B，前后相等；unattributed186366470/247066694B（177.7329/235.6212MiB），不是碎片。B−A used60682240B而子集浅差−17984B；这**不证明多出的used是什么**，不能据相同浅总量断言活对象相等或大半碎片。

类组成同总量不等于同内容：B−A Vector3[]+1112840、Vector4[]+793440、Vector2[]+302936B；Boolean[]−585808、tk2dSpriteDefinition−349272、Projectile−241056B。Strings约12.60/12.66MiB、CellData各8.7777MiB、Byte[]6.6467/6.6361MiB等；类namespace不代表所有者、shallow不含引用子图retained。对象内容与完整corlib/specialstatics/栈/native/handle-only根和allocator block空槽仍缺。原始full类表只本地，轻量`issue695-heap-combat-summary-20261108.json`。

**UNCOVERED(inventory-gc-counters-not-recorded)**：最后recordedGC end→inventory begin A42518.2897/B32790.498ms不能当实际lastGC年龄。结束上一帧→close后下一帧GC0 A82→83/B80→81，native已etgm_gc_end；A used窗口末419495936→inventory341127168、B389189632→401809408，无法知道新增GC发生在准备/调用/输出哪段。原r114不倒填epoch，capture120.2686/147.0005ms是人为窗后普查，不纳固定窗分位/GC率。

独立raw只核原类/sidecar计数、类名差、窗口/负载/terminal，分位仅读未独立重算；其将unattributed报约61–102MiB的算术口误由原bytes证伪，真实为177.73/235.62MiB。六份实际managed/runner+native源/产品logs另保，绝对路径/祖先/树无reparse/marker/终结/noConsumer只读核准；仅新r114输入/runtime/save/BepInEx/helpers清理CreateProcess前拒绝，命令内检查/删除未执行，BLOCKED且不重试/换工具/移走，旧拒绝对象不碰。

### r115普查GC三锚；r116已登记启动

只tests `Close`在heap开时追加GC0窗关闭/准备完调用前/调用后读数，不新增native接口或强制GC；prep delta与call delta分别记录。parser旧表gcEpoch缺证，新during-call delta>0使整体UNCOVERED，计数倒退INVALID；三个计数不代表精确时刻或marked-live/root覆盖，不为r114补造。11heap/16ABI测试通过，首ABI笼统禁GC.Collect字符串误伤CollectionCount已收紧到`GC.Collect(`，真实无强制调用。指定PlanOnly→Probe143源19refs0错160既有警告/scratchDELETED；独立静态无真实阻断，测试/编译不替实跑。

评论14916登记r116唯一`build/issue695-heapepoch-combat-20261108-r116-84ae775d`，原r114合同/场景/r95Product/r112native不变，只r115Probe三锚；实查无EtG/现役mutex1ms起ownedA24300/B6208，正常终结RECORDED、四GAME/CAPTURE disposed/failures空，未超时重启。A2713..14712/B2051..14050各12000，time/net闭合；frame mean/p50/p95/p99/max A16.589360/16.575/19.559/21.674/90.605、B16.593420/16.569/18.109/24.620/90.609ms，>50各4/>100各0、GC各4；非GC>25 A8/B62未归因。原始三敌自然降2：A9887/2113、B9889/2111帧，无dead/loading/input问题，BnativeAI0、弹丸峰5，不抽掉尾段称三敌恒载。HP100→89.5/93.5。

**OBSERVED(inventory-call-counter-boundaries)**：A close/before/after GC0=82/83/83，准备阶段+1、调用阶段0；B80/80/80，准备与调用均0。B下一帧计数81，说明close之后还会GC，不能将输出时读数归普查期间。A used窗口末426795008→inventory340992000、B397574144→410226688，preGC相位不同，不把这两个endpoint差当live/碎片或固定窗净增长。

r116 inventory无drop/restart且sentinel1，A1176564对象/4009类、154669706B浅（147.5045MiB），B1167228/3959、155536816B（148.3315MiB）；used340992000/410226688B（325.1953/391.2227MiB）、capacity431386624/431005696B前后相等。unattributed186322294/254689872B（177.6908/242.8912MiB）不叫碎片；B−A浅+867110B与used+69234688B不是同义分母。主机刚经准备GC而客机未经、完整根仍缺，**“多出的used主要是存活对象/碎片”均UNCOVERED**。类构成B较多Vector3[]+1160408、Vector4[]+793440、Vector2[]+392792、String+209124B，只逻辑shallow与类名非所有权。捕获122.049/117.4254ms人为窗后暂停不算GC或帧性能改善。

本轮没有新的公开低成本全根/class普查接口：具体已持有根可定点liveness，但实际DLL不导出全strong handles/corlib/specialstatics/栈/native roots枚举；类元数据/class profiler不是实例普查。这个结论来自独立只读能力核验、不调用私有地址/另一libgc/snapshot；不再重复同路线求完整coverage。仍需选择能覆盖明确额外根的对象图研究或代表负载，不凭used差额改产品/堆策略。

六份实际managed/runner与native源、productlogs另保，原heap/GC/frame/load/截图与轻量证据本地保；#695有限4/4/#7133/3（+0）保留、PRopen/正式151未部署、完整Goalactive。未用WINDOW、N/T不适用。

独立raw有限核counter/sidecar/window/terminal无反例，分位未独立复算；只读核r116绝对路径/祖先/树无reparse、marker/noConsumer、owned终结后，唯一新r116执行复制检查删除组合命令CreateProcess前拒绝，内部检查/删除未执行，**BLOCKED(cleanup-policy)**；不重试换工具/移走，原拒绝目标不碰。active r95Product/r112native/r115Probe-bundle保继续输入，运行复制未清理。

#695/#713本轮4/4、3/3（+0）票面回读成立，评论14917/14918≤300字只报诊断及缺口。仅新r115离线目录四份已用API正文/评论请求JSON的检查删除组合命令也CreateProcess前拒绝，内部检查/删除未执行，BLOCKED且不重试换工具；不含凭据、已用并回读但未清理，登记输入保本轮依据，旧拒绝目标不碰。11heap/16ABI/41GC/27frame分析测试最终均通过，静态/原表复算/实机分账，不替整体性能目标完成。

### r117持续第二层Boss入口失败；r118独立首层窗登记

本轮起点`f938594a`/main`2a1e923e`，原r95Product155/r115Probe/r112native保持不变。结束同一静态根路线，转持续Boss负载；评论14922登记r117第二层Boss/seed892748982/Pilot/UDP/native960×540/60fps/vSync0、12120剔12012000四独立块，buffer/nativeLateOnly/sourcegap-position开、CPU/heap/方法等重臂关。原生空闲/现役mutex1ms首次启动ownedA38916/B35860，正常首层BulletKing清房和原生电梯到第二层成立，但A319.65s在`Gungeon_AG&D_Room_020`自然走房超时，**FAIL**；B被本run终结时capture-profile close缺证，四GAME/CAPTURE disposed/failures空不覆盖本次失败。没有固定窗receipt/load/sourcegap，sample/flush各0；A普通frame18519正常close/B17962 heartbeat，不作目标Boss性能数字，A native空表因为Begin未发生不是零GC，B原生表缺失。原r117不重启/洗绿，不修无关导航，不传送/强开门。

六实际managed/runner+native源和productlogs另保、失败/路线/terminal最小证据留；只读绝对路径/祖先/树无reparse、marker/owned终结/noConsumer核准。唯一新r117运行复制清理组合命令CreateProcess前拒绝，内部检查/删除未执行，BLOCKED且不重试换工具/移走，旧拒绝对象不碰。

独立静态最初把prior-floor `CombatTick`自动开火误迁到目标固定窗，已根据原源码撤回：`ReleaseCombatInput()`在到房后设置combatActive=false并清fire状态，fixed loop只有移动/翻滚，无CombatTick或CombatTrigger(true)。因此目标固定窗不开火的口径保留，不据误报改产品/夹具。initialActors只是准备时product enemyStates快照，BossPresence非完整阶段/像素攻击密度，B nativeAI0是预期，不当无负载。

评论14923另登记r118唯一`build/issue695-firstboss-load-20261108-r118-84ae775d`：首层Boss/seed892748982、原12000独立口径/原产品与观察器，实际Boss按结果不筛；这是不同观测工况、不是产品改善或r117通过。先等他票11080/31240同confirmed-live handles自然结束后，即时再次扫描发现新19460/27376，runner尚未调用、run目录不存在，非原生失败/重启。继续同handles240s、再次确认live后180s，两轮观察均仍活；未把timeout当终结，不读其日志或控制窗口/抢锁。没有新增测试/编译或产品修改，原合法r95/r115/r112与已登记r118保继续输入。完整持续代表负载/客机独有原因未验，#695有限4/4/#7133/3本轮+0、PRopen/正式151未部署、整体Goal仍active；未用WINDOW、N/T不适用。

票面4/4和3/3（本轮+0）已回读，评论14931/14932只报真实失败/等待/下一步。仅新r118离线目录四份已用API请求JSON检查删除组合命令CreateProcess前拒绝，内部检查/删除未执行，BLOCKED且不重试换工具/移走；输入无凭据、已用未清理，登记依据和active候选保继续，旧拒绝目标不碰。本轮只读/运行证据无新源码或测试通过主张。

### 密包成员连续性缺口与r118实际结果

本轮起点`9f2555a7`/main`2a1e923e`，r95Product155/r115Probe/r112native不变；先核19460实际仍live，240s观察仍活后再核同handle、自然终结。启动前即时检查已出现新他票38156/38228，runner未调用/r118目录不存在。两新实际live进程同handles分别观察240s和180s，仍活；不是停止或运行失败，不读其日志/控窗口/抢锁，保已登记r118待合法窗口。本轮没有新原生数据/私编或产品修改。

为密Boss包保缺证，offline分析器新增gap级`hostMemberContinuity`：只要gap实际内部QPC范围出现records>8的host包，标`UNCOVERED(intervening-unrecorded-packet-members)`并列sequence/frame/records，不把该成员可能藏在第9位以后误当完整断样。仍仅前8成员；完全在第9位以后的id不生gap行，status只“可能未录”，不是已定位第9成员或全包census。没有partial时只说明所录成员连续性，不提供payload/SDK接收证明。原diagnostic成员/unique pair/hostGC关联计数与轨迹均保留，不因缺证删样洗绿；密包时这些聚合必须连gap缺证字段一起读。

新增9/8records合成反例后24sourcegap通过；r111原表仍9gap/0partial/HOLD0、r113仍8/0/0，不补造旧表身份或改变旧数量。独立只读静态确认真实边界、无阻断；未重复实机或把测试当卡顿改善。没有产品src/helper/线程/缓存/GC策略/内容/频率改变；#695有限4/4/#7133/3（本轮+0）、PRopen、正式151未部署，完整Goalactive。下一步真正空闲后执行现有r118，密包gap保持缺证而非追求绿结论；未用WINDOW、N/T不适用。

本轮票面4/4与3/3（+0）已回读，评论14939/14940只报工具/等待/下一步；新r119离线目录四份已用API请求JSON检查删除组合命令在CreateProcess前被拒，内部检查/删除未执行，BLOCKED且不重试/换工具/移走；输入无凭据、已用未清理，旧拒绝目标不碰，没有新游戏复制。

r118此前等待是历史状态，现已实际完成：38156自然结束后即时空闲扫描/现役mutex允许才首次启动owned A38668/B38280；同runner最终RECORDED、failure空、四GAME/CAPTURE disposed/failures空，无观察超时重启。原r95Product/r115Probe/r112native、评论14923首层Boss合同不变。真实BulletKingRoom01/BulletKing，A8645..20764/B7968..20087连续12120，剔120保A8765..20764/B8088..20087各12000、四块3000，不same-tick/WINDOW，N/T不适用。路线开始前100血一次、普通伤害，固定窗仅移动/翻滚不开火回血；边界血96.5→71/96→77，不混保留首帧血。

|r118端|mean / p50 / p95 / p99 / max ms|>50 / >100|GC周期 / 次每分钟|完整GC间隔秒|
|---|---|---|---|---|
|A|16.601128 / 16.575 / 19.033 / 21.565 / 96.119|6 / 0|6 / 1.807106|31.973 / 31.399 / 33.572 / 32.002 / 32.757|
|B|16.610291 / 16.577 / 20.339 / 21.586 / 96.176|8 / 0|8 / 2.408146|25.327 / 22.170 / 22.032 / 24.250 / 24.931 / 22.193 / 22.835|

全部>50均GC关联，collector A70.9503–79.1331/B68.5498–77.1856ms；非GC>25 A2/B4、max25.467/25.9325ms。相邻native time/net各12000闭合，四块GC A[1,2,1,2]/B[2,2,2,2]，>100全0。持续初始actor2/Boss1、missing/gone/inactive/death/loading均0、nativeAI1/0；projectile状态峰175，两端非零10439/10405帧。**OBSERVED(持续首层Boss)，本窗未复现>100**；不是全密弹幕像素验收、正常难度或151后层167帧投诉被证伪。容量A431345664/B397832192B与used起末不同，不归产品/堆策略因果；正净used40.412/38.1387KiB/f非actualallocated。

原前8成员量具在此负载失去完整成员连续性：各7324包/seq886..8209、source/record匹配，实际共124837记录，各5578包records>8、max23。5999诊断成员gap/4416packet pairs中5995内部含未录成员，GC关联200成员/90正常客机unique pairs仍须附缺证，不能叫丢包/完全断样或5999次独立卡顿。仅4个无partial gap是同5237→5238 pair，均可见性缺证/offscreen，无world停步。保留playback71100、mode0=69578/mode1(EXTRAP)=1522/mode2(HOLD)=0、1313所选id；position71096，四处missing保原frame/slot/id。id3410所见screen停步66.6496ms但hostGC overlap0且成员连续性UNCOVERED，不能据此改表现策略。轻量数字更新已有boss-load-summary，原表/实际六managed-runner+native源/productlogs与所见Boss截图本地保。

r118路径/祖先/树无reparse、marker/owned终结/noConsumer只读核准；其唯一新运行复制清理在CreateProcess前被拒，检查删除未执行，**BLOCKED(cleanup-policy)**且不重试/换工具/移走，旧拒绝目标不碰。

### r120全成员观察器与r121登记

仅tests默认关`ETGM_SOURCE_GAP_ALL_MEMBERS=1`，包表预分配`frames*4*15`个uint保存第8..22成员；原wire边界≤23和16+records×48沿用，不新增每包数组/产品内容/频率。关时旧前8表不变，开时TSV加id8..id22及capacity23；位置/模式仍最多8个当时选具，非全像素。分析按实际列容量计算成员到达/连续性，旧表不补第9身份，status23却缺列保持UNCOVERED。新增第9成员合成反例后27sourcegap通过；首旧literal断言失败已改动态scope后重跑，不计首失败。指定PlanOnly/私编Probe143源19refs0错160既有警告、scratch DELETED；独立静态仅确认wire容量/偏移/默认关/预分配无阻断，不代实机或暂停修复。

评论14946预登记r121唯一`build/issue695-allmembers-boss-20261108-r121-84ae775d`：同r118合同/r95Product/r112native，仅r120Probe全成员身份臂开，buffer/nativeLateOnly/sourcegap-position保、其余重臂关，不是产品A/B。先核其它37632/39456确live，同handle自然结束后瞬时无EtG/现役mutex1705ms允许才起owned A4656/B16112。已等同runner真实terminal exit0/RECORDED/failure空，四GAME/CAPTURE disposed/failures空，没有另启或观察超时重启。原r118缺口不倒填，完整Goal仍active，#695有限4/4/#713所列3/3本轮+0。

|r121端|mean / p50 / p95 / p99 / max ms|>50 / >100|GC周期 / 次每分钟|完整GC间隔秒|
|---|---|---|---|---|
|A|16.601732 / 16.579 / 20.077 / 21.901 / 96.477|6 / 0|6 / 1.807040|31.849 / 32.101 / 31.703 / 31.573 / 32.302|
|B|16.606254 / 16.573 / 20.396 / 21.591 / 96.186|7 / 0|7 / 2.107640|27.403 / 27.074 / 27.550 / 27.328 / 26.287 / 26.854|

各12120剔120保A9694..21693/B9069..21068各12000，native time/net完整闭合；四块GC A[1,2,1,2]/B[2,1,2,2]、>100全0。全部>50有计数和collector同QPC关联，collector A68.4620–78.9278/B73.3039–78.8689ms；非GC>25 A7/B4、max30.5694/29.7128ms未归因。Boss1恒、无missing/gone/inactive/death/loading，projectile峰165/非零10389/10362；初始actor2自然变1，完整分母A5750/6250、B5751/6249，首次下降15444/14820，不称双actor恒载。nativeAI A1..2/B0；边界血94.5→69.5/95.5→76。容量431300608/414240768B、positive净used39.2507/40.5993KiB/f；与r118堆/负载不同，不据B8→7GC称观察器或产品改善。两轮首层持续Boss未复现>100，保当前其它轻载>100及151后层缺证。

**OBSERVED(完整0x30成员身份)**：各7142包/seq922..8063、121108成员记录、5429包>8、max23，TSV全23列/drop0。诊断gap203成员/24unique packet pairs，全部无partial内部包且hostGC关联、exactarrival/正常客机/活同房/no localGC；dispatch100.5259–136.3221ms、arrival98.8382–149.6856ms，不把203叫203次卡顿或排他GC因果。包handler不是SDK/每record接受直证。原r1185999不补造新身份或改绿。

保留playback70625、1306id，mode0=68977/mode1(EXTRAP)=1648/HOLD0；positions70617、8处missing未补理由，具体frame/slot/id见`issue695-boss-allmembers-summary-20261108.json`。203gap中169位置样本不足、13active/inView条件不满足、仅21轨迹OBSERVED，后者所见内部span没有world或screen停步；13缺证轨迹仅各1步最长21.0677/16.3841ms，不当可见停顿。不是203全轨迹或全像素、遮挡、末端证伪。已看客机起点截图确为BulletKing，非全窗口像素验收。

三个分析入口实际成功，27sourcegap再次通过；实际六managed/runner+native源与etgm_pid/LogOutput另保、active r95/r112/r120-bundle保继续输入。r121只读核绝对路径/祖先/树无reparse、markers、owned终结/noConsumer成立；唯一新inputs/BepInEx/save/helpers清理命令CreateProcess前被拒，内部检查/删除均未执行，**BLOCKED(cleanup-policy)**，不重试/換工具/移走，旧拒绝目标不碰。未用WINDOW、N/T不适用；无产品/存档/线程/内容/频率/GC策略改变，下一步仍需代表长局堆与全根/allocator覆盖，不凭未归属字节选策略。

#6954/4与#7133/3（本轮+0）票面已回读、评论14951/14952≤300字；27sourcegap/41nativeGC/27frame最终通过，两个轻量summary核心帧/GC/collector/闭合量同分析输出复算一致。仅本轮r120离线目录八份已用API正文/评论请求和响应JSON检查删除命令CreateProcess前被拒，内部检查/删除未执行；不含凭据，**BLOCKED(cleanup-policy)**且不重试/换工具/移走，预登记输入和旧拒绝目标不碰。PR698仍open，有限票面全勾不替完整Goal。

独立raw仅核r121包列/seq/source/成员对等、drop、负载/窗口/终结与missing：A/B各7142连续包所有23列身份差0，但4026包records=23、3116包不足23，不将“全23列”写成包包满载；8missing均mode0且不在203gap内，原因仍缺。独立文档静态无真实阻断，确认203/24分母、169+13+21轨迹分母/仅内部span、EXTRAP非HOLD与容量/负载混杂均有界；不代全轨迹、像素、分位独立复算或产品因果验收。

### r122窗后快照：增加明确根，不冒充全live/碎片

停止重复静态根普查，评论14958登记tests/tools默认关`ETGM_NATIVE_HEAP_SNAPSHOT`。实际DLL806具名导出中snapshot/free有；只读dumpbin核capture分配0x60、metadata+0x20、handles+0x30/指针+0x38、runtime+0x40，type stride0x48及statics/name偏移与公开`unity/unity_memory_info.h`一致。实际runtime8/16/32/16/24/16，object_class为对象首指针→vtable首指针；object_size字符串26+2len、数组40+length×elementSize（引用元素仍从32起，bounds另4对齐+rank×8）。初合成误按32浅基部，已据实际汇编修40，不让分支默认盖过当前构建。

native只调用公开capture/free、array_element_size及sentinel object_size/handle_target，捕获后导出本地metadata/ordinary静态blob/强handle地址/复制section，不通过class_vtable初始化、私有地址调用或live内存兜底。offline沿typed引用从普通静态和强GCHandle根遍历，先静态再扣重补handle-only图，汇总逻辑shallow/count/类排行；只读copied vtable首klass地址匹配独立metadata，不读MonoClass内容。缺header/vtable/type/storage/range保UNCOVERED，specialstatic偏移不补造；primitive自身字段不误当对象指针。两公开路径新增corlib普通static与强handle目标，**栈/寄存器/specialstatic/其他native根、GC marked-live与allocator free-list仍缺**。

source及实际copy路径只填GC和当前domain mempool，image pool只分配未复制；不把section总和叫heap容量或读取image内容作class字段。正常runtime/proxy vtable由domain allocator分配且当前域已复制；跨域或缺copied vtable仍缺证。独立初“class未copy必须停”已因仅地址映射撤回；另一“Q+16跨到+24长度”误报因8字节只16..23/fixture真实bounds0被证伪撤回，不为误报加guard。理论shortwrite未实证，保ferror/fclose与offline精确长度检查，不膨胀代码。

13snapshot合成/16ABI source与11旧heap分析通过，指定PlanOnly→native1源0refs0错0警告、Probe143源19refs0错160既有警告，scratch DELETED；独立静态最终无真实阻断，非原生ABI或性能通过。窗后handle sentinel为byte4096与String.Empty，比较真实object_size与offline尺寸；捕获GC0准备/调用前/后分记，人为停世界/复制时间不纳固定窗GC/分位，不强制GC。产品/保存/线程/内容/频率/heap策略不变。

评论14959登记r123唯一`build/issue695-snapshot-idle-20261108-r123-84ae775d`，r95Product/r122native-Probe，Idle原seed892748981/Pilot/UDP/native960×540/60fps/vSync0，各3120剔1203000、buffer/nativeLateOnly+窗后snapshot开、其他臂关，无same-tick/WINDOW、N/T不适用。首次入口因bundle漏Probe子目录在创建run/游戏前拒绝，补齐非原生重启；即时检查他票已占用，runner未起/run不存在。后核40228/23656确live、同handles240/180秒仍活；再核300秒内40228自然结束而23656仍活，后者再核180秒仍活。所有wait工具均terminal、未调用runner，19:42仍HasExited=false；19:44回读票面后即时扫描已无EtG，再次实际空闲/mutex1ms才首起owned37380/41360，未读控他票或timeout重启。已等同runner terminal exit0/RECORDED/failure空、四GAME/CAPTURE disposed/failures空，前述未运行是历史观察状态。

**r123实际ABI与部分typed图有新证据，整体静态存储仍UNCOVERED**：binary精确长度解析和runtime都成立，两端byte4096/String.Empty sentinel逻辑4136/26B与实际getter一致。A30345类/5065sections、ordinary根2679/stronghandle66011；B30254/5979、2643/68441；stackSections0。对象头/vtable/type/range等missing0，唯static-field-storage A1336/B1337（35 special offset、1301/1302无static blob）如实保缺；不能以getter/metadata字段存在补造存储。corlib实际静态blob1567/1541类共15897/15681B，不是全部corlib根。

|r123对象图|A|B|
|---|---|---|
|ordinary static对象/浅B|1148749 / 149106608|1151520 / 150599541|
|扣重后额外stronghandle对象/浅B|1587252 / 87048869|1594255 / 88858718|
|合计对象/浅B|2736001 / 236155477|2745775 / 239458259|
|used B / 未归属差额B|343289856 / 107134379|324505600 / 85047341|
|GC0准备/调用前/后|79 / 79 / 79|77 / 77 / 77|
|capture ms（非性能样本）|3436.569|3928.851|

额外handle图83.016/84.742MiB是真正新增root可达浅字节，合计225.215/228.365MiB解释当时used约68.79%/73.79%，剩102.171/81.107MiB只未归属，不叫碎片。额外图主要PrototypeDungeonRoomCellData约18.86/18.62MB、List<int>13.10/12.95MB、CellAppearance8.71/8.59MB、IndexOverride相关等；handle直接根多数Unity GameObject/Transform/tk2dSprite等。这是shared房间/资源类组成，不证明插件所有权、retained/leak或客机独有原因，不据此删缓存/改堆策略。窗口后一次快照就耗3.4–3.9秒，**不是低扰动持续量具**，未把它加进固定窗帧/GC指标。

r123保留A2388..5387/B1732..4731各3000、无loading、native time/net闭合；A mean/p50/p95/p99/max16.588284/16.582/18.836/21.625/84.678ms，B16.586701/16.564/18.041/21.260/76.074ms，>50各1/>100各0/GC各1；collector65.7391/69.1624ms，单周期无完整相邻间隔。此Idle只是ABI初验，不是151后层代表工况、GC策略AB或卡顿修复。轻量`issue695-snapshot-summary-20261108.json`已更新真实结果，不倒填旧等占用结论为PASS。

实际managed/runner/native/parser源、etgm_pid/LogOutput与原snapshot/表另保；raw binary仍为继续分析输入，不入Git。r123只读核绝对路径/祖先/树无reparse、marker、四owned终结/noConsumer成立；唯一新inputs/BepInEx/save/helpers清理CreateProcess前拒绝、内部检查删除未执行，BLOCKED不重试/換工具/移走，旧拒绝目标不碰。之前本轮误放bundle根重复DLL单文件清理及r122离线八份API输入/响应检查删除命令也CreateProcess前拒绝，内部回读/检查/删除未执行；随后单独只读票面4/4、3/3（+0）及评论14969/14970回读成立，不含凭据但未清理，预登记/active输入保。完整Goal仍active，本轮无产品/保存/线程/频率/内容/GC策略变更。

独立raw窄核实际binary头/精确长度/runtime/type/handlecounts、sentinel类型及4136/26尺寸、两组byte和差0、1336/1337静态缺失分类、GC0与3000窗/终结均一致；没有重新独立遍历全部图或像素/性能因果验收。下一步在代表战斗/长局补同法快照或分辨额外根来源，不重复全静态子集普查、不据shared房间资源图改产品或堆策略。

实际结果票面4/4、3/3（本轮+0）再次回读，评论14972/14973≤300字；仅本轮另生成的八份actual API正文/评论请求响应清理CreateProcess前拒绝，内部检查删除未执行、不含凭据、BLOCKED且不重试/换工具/搬移，前一批拒绝输入不碰。无需把实跑前等待票面改写为当时已运行；新段落记录随后首次结果，旧失败与缺证保留。

### r124持续Boss快照与类型归类

评论14977跑前登记唯一`build/issue695-snapshot-boss-20261108-r124-84ae775d`：r95Product/r122native-Probe不变，原首层BulletKingRoom01/seed892748982/Pilot/UDP/native960×540/60fps/vSync0，12120剔12012000四块，初100一次真伤害/固定窗移动翻滚不开火回血，buffer/nativeLateOnly及窗后snapshot开、其余关。无产品AB/same-tick/WINDOW，N/T不适用。其它24976/41832同confirmed-live handles观察300秒，前者自然结束、后者当时仍活；随后调用前后者已自然结束，即时empty/mutex1ms首起owned38740/37256。同runner terminal exit0/RECORDED/failure空，四GAME/CAPTURE disposed/failures空，未控制他票或timeout重启。

|r124端|mean / p50 / p95 / p99 / max ms|>50 / >100|GC周期 / 次每分钟|完整间隔秒|
|---|---|---|---|---|
|A|16.600450 / 16.573 / 19.925 / 21.530 / 96.758|6 / 0|6 / 1.807180|32.598 / 31.519 / 32.306 / 32.363 / 31.247|
|B|16.603926 / 16.567 / 20.190 / 21.420 / 100.076|7 / 1|7 / 2.107935|26.966 / 27.267 / 25.956 / 28.988 / 27.889 / 25.578|

保A9564..21563/B8915..20914各12000，native time/net闭合；四块GC A[1,2,1,2]/B[1,2,2,2]，>100仅B末块1。B18717原wall100.0762ms、collector82.6195ms同线程完整重叠、netUsed−68804608B（397795328→328990720），active mask0，独立STW缺。**OBSERVED(持续Boss窗单个>100)，不称稳定复现或151167次投诉重现**；此前r118/r121都>100为0保原结果。非GC>25 A3/B7、max25.9361/26.1651ms未归因。actor2/Boss1恒、无loading/death/missing/gone/inactive，nativeAI1/0，projectile状态峰176/175、非零10303/10266；状态峰非密度像素，边界血95→70/96.5→77.5，初100非正常难度。

窗后图ordinary浅152124152/154175389B、额外扣重handle90457654/91414748B，合计242581806/245590137B（231.344/234.213MiB），对象2795872/2793900；used351207424/351543296，未归属108625618/105953159B（103.593/101.045MiB），**不是碎片**。GC0准备/调用前/后两端89/89/89、used前后相等，sentinel4136/26匹配；capture5201.5143/4694.0596ms不纳固定窗。stack0、static storage1330/1333（35special+1295/1298无blob）仍缺，其它头/vtable/type/range等missing0。额外图仍房间原型CellData约18.7/18.6MB、List<int>13.1/12.9MB、CellAppearance/IndexOverride等shared资源；不属已证产品泄漏或客机独有live堆原因。

仅offline按declared type assembly新增`assemblyTotals/productClasses`，14合成通过、旧r123原binary重算全部rootGroups/总量不变。Idle产品类型浅A2202220/B2162132B，Boss2280584/2224648；B新增62516B而总图约增6.13MB/used约增27.04MB，但不同工况/路线/GC相位，不能作分配/产品AB。约2MiB仅声明类型浅字节，不包括其持有System数组/Unity资产子图，不可据此排除产品逐帧申请。Boss客机`NetworkEnemyReplica`28/672B、`NativeEnemyQuarantine`44/2464B、`ReplicaStackView`28/4704B；原Idle59/55具只是不同阶段快照，不据下降断言回收/泄漏闭环。组件存在的client-only归属成立，80ms或累计allocated贡献仍UNCOVERED。

独立源码给的BossActorVisuals候选只用于Bro enrage，当前BulletKing快照没有state对象，仅空容量数组；Beholster guns同样不属此Boss工况，不因“Boss路径”自动加埋点/改产品。BossChildren在两端各一state且不足以定位可见合成对象来源；shared collection/material/room class不当client拥有者。下一步需针对真正观测到的client组件逐帧成本或代表后层，不泛派“更像性能”的优化。

独立raw只核binary精确长度/runtime/计数/sentinel、static缺失分类/图和差0、GC序列/12000恒载/终结及B单长帧，同原表一致；assembly只declared-type，不全图独立重遍/像素验收。实际managed/runner/native/parser源和productlogs另保、原binary/frame/native/load与所见BulletKing截图本地。只读绝对路径/祖先/树无reparse、markers、four-owned/noConsumer核完；唯一新inputs/BepInEx/save/helpers清理CreateProcess前拒绝、内部检查删除未执行，BLOCKED且不重试/换工具/移走，旧拒绝目标不碰。产品/保存/线程/频率/内容/GC策略未改，有限4/4与3/3本轮+0，完整Goal仍active。

票面4/4、3/3（本轮+0）回读、评论14978/14979≤300字；仅本轮r124离线目录八份已用API正文/评论请求响应的清理命令CreateProcess前拒绝，内部检查删除未执行、不含凭据、BLOCKED且不重试/换工具/移走，旧拒绝输入不碰。14snapshot/16ABI最终通过，轻量summary核心frame/GC/collector/图与输出逐项复算相同，静态/分析/原生和产品验收仍分账。

### r125–r127实际组件净堆与wall：不凭浅图选优化

停止以静态heap类排行推累计申请，评论14983/14984登记默认关`ETGM_NATIVE_COMPONENT_NET`及Idle/Boss两独立窗。实际游戏Assembly-CSharp经Cecil只读确认tk2dSpriteAnimator无Update、逐帧入口LateUpdate；主链LateUpdate/VisibilityCheck/UpdateAnimation/SetFrameInternal无直接引用newobj/newarr，但ProcessEvents条件分支可创建emissive iterator或VFX闭包/实例，不能用静态主链否认所有分配。独立IL核验只背景，不当运行时次数。

仅tests在fixedwindow Begin一次枚举animator按祖先NetworkEnemyReplica/NativeEnemyQuarantine/Other分类，后出现id保Unclassified；每调用首尾GetTotalMemory(false)/GC0/QPC，预分配frames×6桶，Close后才写表。新增Suppress/Ghosts独立组，异常finalizer原样返回，产品/内容/组件开关/频率/保存/线程/GC策略不改。逐次正差截断、负调用另计，signed/positive/calls/wall按600帧约10秒窗汇总；壁时非CPU、不剔全部Harmony/观察器成本，global页粒度净used非actualallocated/独占所有权。9分析/16ABI测试、指定PlanOnly/143源19refsProbe私编0错160既有警告/scratch DELETED；独立静态当前契约无真实阻断，不为理论目标丢失加guard。

r126 Idle原seed892748981/native960×540/Pilot/UDP/60fps/vSync0、3120剔1203000；即时空闲/mutex1ms首起owned12300/38616、同runnerterminal RECORDED/failure空，四GAME/CAPTURE disposed/failures空。保A2319..5318/B1713..4712、native time/net各3000闭合。A mean/p50/p95/p99/max16.591559/16.578/20.123/22.753/100.486ms，B16.586097/16.573/18.162/21.187/83.159；>50各1/>100 A1/B0/GC各1，collector85.061/66.3404ms。容量A481677312/B431300608B不同，不把量具/角色差作GC因果。B wholeframe正净28.0067KiB/f与组件桶独立。

r127 Boss即时无EtG/mutex1ms首起owned2700/31916、同runnerterminal RECORDED/failure空，四终结空失败；原seed892748982/BulletKingRoom01/初100一次正常伤害、固定窗移动翻滚不开火回血/3120剔1203000。保A9251..12250/B8514..11513、time/net闭合。A frame16.588095/16.573/20.072/21.290/91.176ms，B16.608872/16.551/19.413/21.155/89.890；>50 A1/B2/>100全0/GC1/2，collector69.8422与72.5058/72.7804ms，客机唯一完整间隔29.080s。Boss1恒，无death/loading/gone/missing；另初actor2→1，A2334/666帧、B2363/637帧，首下降11585/10877，保全分母不称双actor恒载。弹丸状态峰165/164非像素密度，边界血96→92/96→90.5；wholeframe正净39.2587/40.8093KiB/f。

|客机组|Idle calls / 正净KiB每帧 / wall ms每帧|Boss calls / 正净KiB每帧 / wall ms每帧|
|---|---|---|
|Animator.Other|846000 / 0.017333 / 0.103054|1130401 / 0.002667 / 0.124046|
|Animator.Quarantine|24000 / 0 / 0.003864|27000 / 0 / 0.003964|
|Animator.Replica|0 / 无实际调用 / 无实际调用|44362 / 0 / 0.010848|
|Animator.Unclassified|12000 / 0 / 0.002560|24276 / 0.028000 / 0.022755|
|Suppress|388 / 0.004000 / 0.000547|485 / 0.002667 / 0.000783|
|TickEnemyGhosts|3000 / 0.062667 / 0.308010|3000 / 0.025333 / 0.116373|

主机Idle Other870000/0.014667KiB/f/0.109922ms/f、其余0calls；Boss Other978607/0.046667/0.108588，Unclassified49108/0.056/0.030300，其余0calls。所有桶负调用/fault/组件内GC0变化均0；原frame/native有GC而无组件变化，不能把这些组当collector执行点。9analysis测试复跑，四表各18720=3120×6行，12组五600块signed/positive/calls/ticks精确回总，独立raw一致。B Idle初分类321/8/24但Replica0calls，Unclassified12000保缺；Boss初514/9/44、两端都有Unclassified，**未补祖先分类**。各组不可相加当全engine exclusive账，raw曾将组和0.058667KiB/f叫全帧已指出：真正frame表B40.809333KiB/f独立。

**证伪范围：本窗“已分类复制体/隔离动画是主要正净used信号来源”不成立**；不是zeroallocated，页粒度/回收/其它线程及埋点外申请仍缺证。未分类动画与更深事件来源UNCOVERED；既有Ghosts wall也只0.12–0.31ms/f，不足解释80ms暂停，不据此改动画/隔离/缓存。两工况是诊断而非产品AB，不把分类少或zero净当完整Goal通过。

实际managed/runner/native/parser源与productlogs另保、原frame/native/组件/load/所见Boss图本地。两run分别只读核绝对路径/祖先/树无reparse、marker、four-owned终结/noConsumer；各唯一新inputs/BepInEx/save/helpers清理CreateProcess前拒绝、内部检查删除未执行，BLOCKED且不重试/換工具/移走，旧拒绝目标不碰。未用same-tick/WINDOW、N/T不适用，有限4/4与3/3本轮+0、PRopen/正式151未动，完整Goalactive；下一步转实测尚未归属的client主路径/engine环节，不重复已否的动画主净源或静态堆census。

票面4/4、3/3（本轮+0）回读，评论14985/14986≤300字；仅本轮r125离线目录八份已用API正文/评论请求响应的清理命令CreateProcess前拒绝，内部检查删除未执行、不含凭据、BLOCKED且不重试/换工具/移走，旧拒绝输入不碰。9component/16ABI最终通过、轻量summary四端frame/GC/group/分类/collector与现有输出逐项一致，不将统计或私编代完整性能修复。

### r128第二层负载与r129阶段窗：现象已有，非GC来源未闭合

评论14990/14991分别跑前登记独占r128/r129。保r95Product155/r125Probe/r122native，同seed892748981/Pilot/UDP/native960×540/60fps/vSync0；自然清首层、正常电梯到第二层MeduziRoom01，不传送/强门/强杀。初100一次正常伤害，目标窗移动翻滚不开火回血，非正常难度验收。r128每端12120剔120保12000四块，仅buffer/nativeLateOnly；r129每端3120剔120保3000，唯一诊断变量改为既有完整Update/Late/camera与updatePhases，非产品AB。各端独立连续窗、不用same-tick/WINDOW，N/T不适用。

两runner均已真实terminal exit0/RECORDED/failure空，四GAME/CAPTURE disposed/failures空。r128 owned10692/40508、captures41292/228；r129 owned29720/33648、captures33372/13940。开始前只观察他票同live handle自然结束，再瞬时empty和现役mutex首起；不读取其日志、不控制他人、不用观察超时重启。

|窗/端|mean / p50 / p95 / p99 / max ms|>50 / >100|GC周期 / 每分钟|保留帧|
|---|---|---|---|---|
|r128 A|16.637891 / 16.579 / 21.001 / 23.080 / 113.458|9 / 6|8 / 2.404151|27453..39452|
|r128 B|16.690667 / 16.581 / 20.454 / 25.114 / 164.671|12 / 8|10 / 2.995686|26895..38894|
|r129 A|16.632243 / 16.580 / 21.251 / 23.644 / 108.255|2 / 2|2 / 2.404967|27956..30955|
|r129 B|16.634311 / 16.587 / 20.939 / 22.846 / 109.634|2 / 2|2 / 2.404668|27337..30336|

r128四块GC A[2,2,2,2]/B[2,3,2,3]，>100 A[1,2,1,2]/B[2,2,2,2]。完整GC间隔A22.755/22.113/27.827/20.816/21.388/24.445/25.168秒，B20.934/19.813/20.007/20.326/21.876/18.611/20.825/21.298/20.058秒。**OBSERVED(当前第二层客机四块均复现>100)**，不是正式151的167次/557MiB密度重现或客机独有因果；主机也有长帧。r128主机IsGone1967帧、r129443帧仍按旧parser保UNCOVERED(combat-load-or-life)，不因为Boss实体物理存在或无死/loading而洗绿。两客机各完整窗Boss1/actor1、nativeAI0、无gone/death/loading；弹丸状态峰r128591/591、r129591/588，非像素密度证据。

r128 B32542 wall164.6709ms，collector150.3133ms同端QPC全重叠、gc0 101→102、netused−88285184B；32543真实存在且delta11.748ms。**32544 wall151.865ms，无nativeGC overlap、gc0仍102、netused+16384B**；两长帧相差2帧，不叫相邻连续帧。另B34939非GC56.7442ms/A35485非GC51.260ms。nonGC>25 A26/B123、max51.260/151.865ms仍未归因。日志密度只是线索：保留窗B Meduzi15699行，其中动画帧/回放/挂点高频诊断，不把数量或时间戳邻近当写盘原因，不恢复已否的“每0.5s保存造成80ms”假设。

r129四个>100都含完整collector：A29157 95.6355ms落Late→beforeRender residual99.0996ms；A30876 86.178ms落Update tail87.1386ms；B28460 92.0482ms落Update net93.0828ms、活动PumpReceive/UdpReceive；B29162 90.3639ms落Update tail91.1714ms。**不同执行点不能当累计申请来源**。nonGC>25 A8/B4、max29.393/28.0905ms，非GC151ms本窗未复现，不声称量具改善。native time/net与28 Update段均各3000闭合；r128 time/net各12000闭合。native/source最大偏差r1280.1048/0.1158ms、r1290.0015/0.0011ms保留。

wholeframe正净used r12874.0613/72.3797KiB/f、r12970.0307/66.4627，不是actualallocated；r129 B阶段net34.7693/session7.8613/combat6.4200KiB/f，不能加子段正部当父申请。r128容量A498454528B/B464924672→464990208B，r129A498421760B/B464941056→481718272B，未控制堆相位，不能作堆策略AB。边界血r12878.5→50/77.5→48，r12978.5→70/67.5→60.5。r129唯一完整GC间隔A28.574/B11.727秒（native START差28.5923068/11.7315326秒另口径），不从60fps推定恒25秒；需要同场景单变量帧率对照才能验线性关系。

独立raw窄核r129帧/collector/主要阶段/主机443gone分类/终结一致；r128四块帧/GC、32542..32544真实跨度/GC ticks/net、主机1967gone与终结另核一致，不称全图或像素验收。轻量结果见`issue695-secondfloor-summary-20261108.json`。r129实际r125 managed/runner源取本run冻结inputs，native取同r122冻结r128source-evidence，产品日志窗后另保，不用后改r130源码冒充r129输入。r128只读清理前置已完成、唯一运行复制删除CreateProcess前拒绝；r129同样核绝对路径/祖先/树无reparse、marker、四owned终结/noConsumer后唯一inputs/BepInEx/save/helpers删除拒绝。都未执行、不重试/换工具/搬移，BLOCKED(cleanup-policy)。必要源/raw/日志/图保，正式资源/存档配置/local/.codegraph不碰。

### r130 Meduzi窄量具：原生导航失败，没有固定窗

停止重复已否动画主净源/静态全堆census。实际mscorlib无GetAllocatedBytes接口；公开Unity2017.4 boehm实现未注册累计allocated计数，“gc_total_bytes”是回收末used快照，GC-section计数只有Maps size，不接另一条伪累计计数路径或重复沉默alloc callback。

评论14992/14993登记仅tests默认关ETGM_NATIVE_MEDUZI_NET，复用现有6bucket，不枚举/patch全体Animator。组为Apply（真实SampleAnimation/Play与诊断混合）、TracePose（纯诊断getter/cache/log）、准确4参LogBodyFrame（纯诊断读/格式/IO）、Tick（真实生命周期/重放混合）、LogBoth.Meduzi/Other。LogBoth caller字符串构造在span外，内部ProfileLog/LogInfo/DateTime.ToString/WriteLine在span内；StartsWith在QPC前，ENV只在Begin。逐调用used/QPC/GC0、负差另计、600帧聚合/按calls算节流均沿用；inclusive nested不相加/减成exclusive，观察器开销未知。

11component合成和16ABI最终执行通过，首ABI文件名未匹配显示0不计通过；旧r126/r127四组表和classification逐项复算不变。指定builder PlanOnly→Probe143源19refs0错160既有警告/scratch DELETED；独立四参/Harmony/finalizer/默认关/六组及纯诊断边界静态无阻断，不代实机。审查者额外py_compile产生两条新pyc已明确归属，唯一删除在CreateProcess前拒绝、检查删除未执行、不重试，BLOCKED保留。

本次他票31504/35652同handle自然结束，21:22:20瞬时empty、现役mutex1793ms才首次启动已登记r130：owned A27568/B32612、captures10408/10496。同第二层合同、3120剔1203000，r95/r122不变，仅r130Probe窄组和完整phase开启，其他重臂关。**同runner真实terminal exit1/FAIL**：客机自然进房`Gungeon_Brent_Hub_02`超时，附加A `CAPTURE_PROFILE_RECEIPT_INVALID`（仅start/open收据）。四GAME/CAPTURE disposed/failures空，未另起或重启。两端pair固定窗及component表都不存在；B Close导出native空表0events/marks，A无native close表，不能把前置导航期零记录叫zeroGC/零调用、量具ABI失败或性能改善。没有新Meduzi归因链，保持UNCOVERED(no-fixed-window-after-navigation-failure)，不为过窗改导航/强门传送或产品日志。

r130实际managed/runner源取本run冻结inputs、同r122native源与产品日志另保。独立只读核失败/缺pair和component表/四owned终结一致，B空native内容另由本地回读确认，非独立ABI执行。只读核绝对路径/祖先/树无reparse、markers、四owned终结/noConsumer后唯一inputs/BepInEx/save/helpers删除CreateProcess前拒绝、内部检查删除未执行，BLOCKED且不重试/换工具/搬移；不是因为失败自动保留整套产物。旧拒绝输入不碰，活跃候选/bundle保继续输入。

有限#6954/4、#713原3/3本轮+0、PR698open/正式151未动，完整Goal仍active。下一步另登记可自然到达的当前代表负载窗，旧r130失败保留，再按同端实际span定位日志/重放/其它非GC区间；没有完整证据不静默日志、不改动画、缓存、保存、线程、同步频率或GC策略。

本轮票面4/4、3/3（本轮+0）与评论14994/14995（163/138字）回读成立，PR摘要已纠正过期进度且仍open/unmerged；源候选明确六路径检查后提交并正常推自有分支，远端tip核一致，不推main。仅新r130离线目录11份delivery正文/评论/PR输入响应及note经只读路径/祖先/归属/noConsumer与远端保留结论核准后，唯一删除CreateProcess前拒绝，内部检查删除未执行；不含凭据、不重试/换工具/搬移，BLOCKED保留，不碰旧拒绝对象。11component/16ABI最终通过、r128/r129轻量核心值与原分析逐项复算一致，r130失败/缺固定窗另核一致，未用WINDOW/N/T不适用，完整Goal未完成。

### r131/r132导航失败与r133 Pair中途房冲突修正、r134新路径缺口

上轮属progress：当前二层四块长帧/非GC证据与默认关Meduzi量具已交付；完整Goal继续，本轮不是重做S0或重复heap census。实时fetch main2a1e923e、Issue695/713正文/全部评论与开放票分页/里程碑已读，PR698open且head与自有edc42463一致。游戏占用只对当场live handle等待自然结束，未读控他票日志，所有新run先即时empty/现役mutex，不以观察超时重启。

评论15003登记r131原seed892748981、r95Product/r122native/r130Probe保，12120剔12012000四块，仅buffer/nativeLateOnly+Meduzi6组，不开完整phase以免旧marks容量不足；初100一次真伤害、自然首层清房/正常电梯、目标窗不开火回血。真实terminal exit1/FAIL：A `Castle_SDU_Joe_006`自然walk超时、B capture close receipt invalid。Owned24952/41108、captures29988/35284四终结空失败，两端无pair/component窗，A Close native空表、B无Close。不是零GC/调用、量具ABI失败或性能改善，不延长/重启旧窗。

停止同地图重复试跑，评论15004另登记r132仅seed换3，产品/量具/帧数/原生路线合同不变，实际二层生成BeholsterRoom01而非Meduzi，非Meduzi来源不能替证。先对16400/31328同live handle等自然结束、21:43:37empty/mutex1667ms首起12628/40084、captures32292/32688。真实terminal exit1/FAIL：B `Gungeon_Normal_fightshoot_002`自然walk超时、A close receipt invalid。四终结空失败，两端无pair/component，B Close native空表、A缺Close。换seed也未得到固定窗，停止试种子，不把配置12120写成已保留样本。

**具体夹具冲突有据，非产品原因**：r131 A已经在目标中途房`Castle_SDU_Joe_006`、门开/targetable0，仍距旧roomcenter13.45、path1/20/forced0等到超时；r132 B已在`Gungeon_Normal_fightshoot_002`、targetable0、距中心12.06、path1/18/forced0。`WalkPairCombatRoute`每中途房要求center≤1，同时CombatTick会改fightgoal且walk fallback继续覆盖移动。不能据此说客机GC来自导航，但它直接阻止测量。独立只读核当前源码与两失败锚一致，未发现事实blocking。

评论15005限定r133只改`tests/RealPlayFrameTimingPair.cs`：Boss场景的中途房在真实`CurrentRoom==room`后结束walk、先`CombatWalkDisarm()`，随后**仍等待原`room.IsSealed||CombatEnemies(room)>0`正常战斗清房**；下一房重新Arm。目标Boss和普通Combat保持原center≤1/FullRunBossWalkGoal meeting，不改门/坐标/伤害/生成/产品/通用fallback，不用入房代清房。新增五个从实际C#条件转译的分支反例（未入房、中途已入远中心、目标Boss远近、普通Combat），首次PowerShell换行转换语法失败未计通过，合并空白后原22branch/新增5分支/26静态检查通过。11component/16ABI最终重跑通过；指定builder PlanOnly→Probe143源19refs0错160既有警告/scratch DELETED。独立静态当前4行改动无阻断，不代新实机或性能改善。

评论15006登记r134原seed/二层/12120合同，仅Probe改r133，buffer/nativeLateOnly+Meduzi6组，其它关；先对31308/39860同live handles自然结束、21:57:32empty/mutex1635ms首起31888/41024、captures3060/9640。真实terminal exit1/FAIL：两端均在`Gungeon_Joe_Trap_004`向下一房`Gungeon_Brent_Hub_02`停滞，level3 reason=budget/path1/4/queries61/emptyQueries0/stalls8，门sealed=false/locked=false，位置约46.8,186.9、nearest59.5,184.5。实际MeduziRoom01已生成，但尚未进入fixedwindow；两端pair/component缺，native Close空表。四终结空失败，旧r130/r131/r132失败不改绿，不再以试seed或延长失败应付缺口。

独立raw核r134属于向下一房的实际路径停滞，不再是前两例中途房center等待。此前`Gungeon_SDU_Joe_020`实际有一笔原生roll gap3.00/reach3.49/from33.7,211.3→38.7,211.4/ok=true；在失败房没有新roll。**UNCOVERED(具体候选方向/状态/预算拒绝)**：raw没有每条roll早退原因、tile或PIT/陷阱对象，不能只凭Trap房名定性陷阱/坑障碍，更不能据此放宽roll/传送/门/伤害。本轮不再扩改全局导航，下一步需要失败地点真实路径/格子/roll拒绝锚或另一条自然可达代表入口，不重复未产生信息的同法实跑。

Meduzi产品候选仅静态审，不先改。实际r95四参BodyFrame IL是一笔`Concat(object[30])`与11个整数box/两个F4字符串，不是多次Concat链；独立初报“必然多次中间串”已撤回。局部StringBuilder可能移除数组/box但自身/整数格式分配仍须实测，不能先称净收益。Trace GetComponentsInChildren(true)数组为线索；自定义preorder的顺序原生InternalCall静态未证，不据源码加缓存/列表/递归或改日志内容频率。LogBoth caller构造在外内部IO在内的边界保留，桶无绝对QPC起止，不把Time.frameCount硬配native Late span或加nested组当exclusive。新三run都无调用窗，日志/重放与非GC151ms因果仍UNCOVERED。

各run实际managed/runner/native源与产品日志窗后另保，r134还保真实Combat源；只读核各自绝对路径/祖先/树无reparse、markers、四owned终结/noConsumer后，r131/r132/r134唯一inputs/BepInEx/save/helpers删除均CreateProcess前拒绝、内部检查删除未执行，BLOCKED且不重试/换工具/搬移。新候选/bundle为继续输入保，旧拒绝目标/正式资源存档配置/local/.codegraph不碰，失败不作为整套永久保留理由。

本轮有限4/4和3/3均+0、产品r95及正式151不变、PR698open/不合并不推main，完整Goal仍active。只交付具体测量前置工具修正与三真实失败、没有新帧时/GC率或卡顿改善；下一步优先补真实可达负载与具体调用成本，不恢复已否保存周期假设或继续泛堆/静默日志优化。

票面4/4、3/3（本轮+0）回读，评论15029/15030为152/129字，PR当前摘要更新且open/unmerged。原22branch/新增5实际条件/26静态结果最后已补actualConditionBranchCases=5字段并重跑通过，11component/16ABI最终通过；三run终结/seed/owned/缺pair与component/前置空native表轻量值逐项复算一致。仅本轮r133离线目录11份delivery API/正文/comment/note输入响应只读核路径/祖先/归属/noConsumer与远端保留结论后唯一删除CreateProcess前拒绝、检查删除未执行，BLOCKED且不重试/换工具/搬移、不含凭据，旧拒绝目标不碰。新候选/私编bundle仍为继续输入，不统计回收或恢复旧清理。

### r135–r142真实坑格、强枪与中间翻滚观测缺口

用户明确可换更强武器，并指出截图中的房间须从中间翻滚；只用于测量前置路线，不据此改产品。当前自有a6d49118/main2a1e923e、PR698open/unmerged核实；开放Issue189项四页、两关联票全部评论与里程碑已读。comments接口忽略分页并返回全量，按票面的117/23条核对，不称只读50条。r95产品/native122保持，正式151未动，完整Goal继续。

r135（评论15035）仅默认关`ETGM_PAIR_PATH_DIAG_ROOM`，匹配房首个stall后写一次路径/五个原roll候选/格子/实际碰撞器快照并请求所见截图。采样位于`CombatMoveTo`及其原roll步骤之后，不能当历史拒绝或before-roll日志；未写stallHeld/segmentReady等字段，F4坐标保精度边界。指定Probe私编和静态通过不代实际导航。

|窗|真实结果|owned GAME / CAPTURE|目标固定窗|
|---|---|---|---|
|r136，评论15036|ENV：capture sequence1在nativeNotEntered前报outside active monitor；预检选负坐标DISPLAY2|26616/22704；36600/39020|两端无；无path snapshot|
|r137，评论15037|现役PrimaryDisplay捕获有效，单3840×2160两960×540；实际Trap004→Hub02路径budget FAIL|22548/38336；23388/12488|两端无；path snapshot两份有|
|r140，评论15046|实际221为教程AK47，ammo0后首层Bossclear1超时|17632/40344；26972/16628|两端无；未到中间roll|
|r141，评论15053|338强枪到二层，A第一笔中间roll实际floorlanding FAIL；B close receipt invalid|25852/36608；24736/3816|两端无；A原terrain/start通过|

四runner均terminal exit1，各四GAME/CAPTURE disposed且finalization failures空。不把前置`frame-times.tsv`存在当固定pair窗、native空表当zeroGC或component无表当零调用。失败均保，未重启/延长旧run。

r137实际两端地形与五候选一致：sample A `(46.5,184.125)`、aim `(60.5,184.5)`，native airborne reach3.48539019。地形三连通块西92格x42..46/y184..202、中**9格x50..52/y191..193**、东91格x56..61/y184..201；原五角度0/±22.5/±45全部落PIT拒绝。用户中间通路与实际格子一致；按west launch `(46.75,192.5)`、middle east launch `(52.75,192.5)`的原probe数值步进firstPit.3/farEdge3.3、airEnd50.235/56.235均floor，只证地形准入，不证实际roll落地。独立曾把launch当landing并报中心距blocker，已明确撤回，不保错误结论。

r138/r139（评论15040/15043）只tests默认关`ETGM_PAIR_ROUTE_GUN_ID`和`ETGM_PAIR_MIDDLE_ROLL`：首层ready后真实GetById/AddGunToInventory并核equipped、保原枪/原属性；只实际Trap004西入口自然走launch、解除forcedInput、等原ready、原probe/ForceStartDodgeRoll、等真实roll结束再核floor，原60sdeadline/门/PIT/伤害/坐标/rollStats不写。普通路径与目标fixedwindow不开火/不回血规则不变，不以强枪前置路线作旧窗性能AB。

r140实际221 `AK-47_tutorial` damage2.5/cooldown.1/range1000/ammo385/infiniteFalse，starter89为5/.25/13；不能宣称选到足够强枪或更快clear。两端ammo0仍正常伤害，未补弹/强杀，真实超时保。r141改实际338 `Mask_Gun`，两端damage6/.1/range50/ammo400/infiniteTrue（枪自身原属性），未改无限弹/伤害。等待他票自然结束后22:56:03empty，现役mutex2237ms才首起。

r141 A t235.66 first start `(46.6875,192.5)`、expectedAirEnd `(50.1729,192.5)`、reach3.48539019/gap3/totalDistance5，原terrain/start CHECK真；t236.33 actualfloorlanding CHECK假。B t224.73 start `(46.75,192.5)`、expected50.2354，同reach/gap/total5，没等到落地记录即runner终结。**UNCOVERED(实际落点/落坑或状态原因)**：`landed/floorCell`原来在失败Check之后，决定性记录丢失；不推越岛/输入/碰撞/击退，也不据此证伪用户中间通路。

r142（评论15066）修量具观测顺序：50ms有界、只pre-window记录center/body/velocity/rolling/state/timer/falling/forced；实际landed/cell/type/standable/falling在原`Check(!IsFalling && standable)`前写。原launch、roll、deadline、谓词不放宽。独立静态纯读/默认关/同谓词成立，既有Member字段与body API用法已读，实际字段可读性待实跑。指定PlanOnly→Probe143源19refs0错160既有警告、scratch DELETED；22runner分支+5实际条件+30static，11component与16ABI执行通过，非产品/像素/性能验收。

另实际Assembly-CSharp IL只读补native语义：vector ForceStart→Start锁定方向，usingForcedInput可优先速度；HandleContinue→roll速度→HandlePitChecks→cachedGrounded。QueryGroundedFrame依据计时/动画groundedFrame，不是物理floor；原ForceStart不保证落地。独立摘要曾漏HandlePitChecks的virtual grounded门而误说没有air豁免，已撤；本地actual IL002B callvirt与PlayerController override0035..005E核普通roll在timer<.555×modifiedTime明确return false，房间maintenance可override。五采样/grounded/OnAboutToFall都满足才Fall，不能省略准入条件讲因果。此为静态控制链，不补r141缺失轨迹或称原因已定，不把反编译/IL提交Git。

四run实际managed/runner/native源均从各自冻结输入另保，productlogs、路径格子/所见截图与最小结果本地保。r136/r137/r140运行复制清理拒绝此前已记；r141终结后只读核绝对路径/祖先无reparse/树0/markers/四owned不活/noConsumer，保run输入源后唯一runtime/save/helpers删除在CreateProcess前拒绝，内部删除未执行、不重试/换工具/搬移，BLOCKED(cleanup-policy)。正式资源/配置存档/local/.codegraph不碰，活跃候选供继续输入。

评论15069登记r143仅r142观测变量，同338/r95/native122/seed892748981/二层Meduzi自然入口/PrimaryDisplay/60fps/12120剔12012000四块，各端独立不same-tick/WINDOW、N/T不适用；buffer/nativeLateOnly+Meduzi6组、其它重臂关。他票37040/12640实际同handle自然结束，但瞬时scan发现新36932/37636，guard拒绝且未建run；继续只等新live自然结束，23:16:18.888empty/现役mutex1676ms才首次启动A4248/B41040、capture40788/15044。runner真实terminal exit1/FAIL A首roll actualfloorlanding，B close receipt invalid；四owned终结空失败，两端固定pair/component窗无。观察器runtime字段可读和轨迹有据，不把配置帧数当已保留数据。

r143 **OBSERVED(向右roll发生额外下移)**：A248.76 start46.6875,192.5→249.44 actual50.3125,189.75/cell50,189/PIT/standableFalse/fallingFalse/stateNone，原Check假。14296..14308 InAir/forcedFalse/fallingFalse，bodyY191.5313→190.7188而所见velocityY均0；不是只sprite动画偏移，body实际下移。B238.25 start46.6875,192.5625，同方向下移，238.62 center50.375,191.25首次所见fallingTrue/OnGround，240.63回西岸46.5625,192.75/floor46,192。B原floor-only Check真**不是到中岛或跨坑成功**，实际回坑恢复暴露该谓词覆盖不足；不洗绿或拿最终floor当完成。用户中间路线未证伪，额外位移来源仍UNCOVERED(position-write/imparted/knockback)，不据VelocityY零直接指产品或carrier。

r143冻结输入源与own日志另保、原轨迹/图/receipt本地；终结后只读核绝对路径/祖先/树无reparse、markers、owned不活/noConsumer，唯一runtime/save/helpers删除CreateProcess前拒绝未执行、不重试/换工具/搬移，BLOCKED。独立raw与静态审分开，不能从周期route表代替realplay轨迹。

r144（评论15076）只默认关`ETGM_PAIR_MIDDLE_PHYSICS`：在两roll生命周期复用已有FullRun bounded90row pre/post、Position setter前6个y写/6carrier stack（一个setter hook+两个事件，6是记录上限）；trace补公开knockback/immutable/ImpartedVelocity及impartedPixels。实际DLL公开字段已只读核，原roll/launch/deadline/floor谓词不改，不写物理/坐标/门/PIT；finally取消订阅/UnpatchSelf在landingCheck前，不把前置观察器带入fixedwindow。独立静态纯读/原谓词/生命周期无当前blocker，低概率Patch异常不私添防御。22runner分支+5实际条件+31static、11component/16ABI通过，指定Probe143源19refs0错160既有警告/scratch DELETED，非runtime结果。r145（评论15077）另登记同合同、唯一开physics：16560/41712同handle自然结束，但scan新38140/38060live阻首起；当前只等其自然结束，未建立run。一次空枚举错误在runner之前失败，非实机重启，不拿没有owned/source/result记测试失败。

r139/r142两份过期Probe与两bundle四自有TEMP目标另只读核绝对路径/祖先/树无reparse、noConsumer，当前r144输入与冻结run源保留后，唯一删除CreateProcess前拒绝、检查删除未执行，不重试/换工具/搬移，BLOCKED。旧被拒目标不重碰，活跃r144/r95/native122仍继续输入。

有限4/4、3/3本轮+0，正式151未动/PRopen、完整Goal继续，没有新固定窗帧时/GC率或卡顿改善；下一步获取额外下移实际写入来源，再恢复代表负载调用归因，不恢复保存周期假设、泛堆census、静默日志或减内容/频率。

本轮票面4/4、3/3（+0）与评论15084/15085（148/127字）已回读，PR698摘要纠正仍open/unmerged。当前r145未首起，23:40:58实际同handle两轮等待末38140/38060仍live，未读控其日志，不能把候选编译或配置12120写成固定窗完成；r143轨迹/四owned终结/缺pair与component主要值独立窄核成立，审阅者误查同JSON名md与运行中未有result推未起的摘要已纠正，不沿用过期状态。13份已用API issue/PR正文/comment请求响应仅本轮r144offline中另核绝对路径/祖先/无reparse/noConsumer，唯一删除CreateProcess前拒绝、内部检查删除未执行、不含凭据、不重试/换工具/移走，BLOCKED；不把旧拒绝对象混入，不称清理完成。

### r145实际物理步进与r146接触源锚

上轮属progress，当前f75dcbfd/main2a1e923e核实、r95产品/native122不变。r145此前已登记15077，等待他票38140/38060同handle结束后23:43:32.041empty、现役mutex1ms首次启动A30648/B17868/capture17348/6080；同原338/seed/60fps/PrimaryDisplay/二层12120合同，未读控他票或重启旧窗。

runner真实terminal exit1/FAIL，两端firstroll实际floorCheck假，A错误作runner主因；四GAME/CAPTURE disposed/failures空，fixedpair/component目标窗两端无，不把前置frame表或配置12120当完整测量。新增runtime字段可读、pre/post/Position回调有据，但不代卡顿修复。

|端|start / expectedAirEnd|InAir实际bodyY|首次所见knockback / NaN|actual ending|
|---|---|---|---|---|
|A|233.04 `(46.75,192.5)` / `(50.2354,192.5)`|191.8887恒|13339/13343均NaN，OnGround/timer.3641989，knockback−2.6159,9.8480|233.83 `(51.0625,194.375)` cell51,194 PIT/fallingFalse|
|B|222.46 `(46.6875,192.5)` / `(50.1729,192.5)`|191.8710恒|12762一笔NaN，InAir/timer.3478984，knockback−2.6157,9.8473；12766已恢复速度|223.24 `(51,194.375)` 同PIT/fallingFalse|

**OBSERVED(本窗roll正Y击退/物理写入)**：两端各40pre/40post、6y-write、0carrier，写入真实stack均`ObserveFullRunPositionWrite → SpeculativeRigidbody.DMD<set_Position> → PhysicsEngine.LateUpdate`，正Y物理movement/pixels与measuredDelta同向；InAir knockback/immutable/impartedVelocity/impartedPixels零，接近转Ground时knockback约−2.6,9.85、随后向北顶出岛。B也有NaN，之前“B无NaN”快速摘要已独立raw反驳并纠正。这些是时序相关，不是原ApplyKnockback调用/碰撞归因；source仍UNCOVERED(contact-source)。**r143额外持续向下本窗未复现**，不能称observer改善或据零carrier反推旧窗没有carrier。

r145真实八managed/runner源取本run冻结inputs、native同r122冻结源，own产品日志/原轨迹与物理stack/所见图本地保。终结后只读核run绝对路径/祖先/树无reparse、marker、四owned不活/noConsumer，唯一runtime/save/helpers删除CreateProcess前拒绝未执行、不重试/换工具/搬移，BLOCKED(cleanup-policy)。原失败不因新量具可用改绿。

r146（评论15089）仅tests同默认关physics臂复用已有OnCollision(max12)、两个ApplyKnockback4/5参输入结果stack(max12)、两个restrictor前后bool(max12)，只roll期间临时patch/finally全撤。原ObserveFullRunKnockback早退允许`FullRunMode || pairMiddlePhysics`且受ownedbody限；不写bool、速度、碰撞、位置、地形门/伤害，不改FullRun原行为。actualPrimary/health/locked方向起点日志补；首次直接读private lockedDodgeRollDirection私编CS1061失败/scratchDELETED保，改既有Member<Vector2>后143源19refs0错160既有warning/scratchDELETED，22runner分支+5实际条件/32static、11component/16ABI通过。独立静态重载签名/默认关/纯读/生命周期无最终blocker，runtime反射读性仍待新窗。

实际DLL只读RollPitMovementRestrictor为OnGround非飞行时原生四向像素准入，只有false回写、没有ApplyKnockback；OnPreRigidbodyCollision所见ApplyKnockback是对被冻结AIActor、不能拿该静态点当自身击退原因。未跑IL/静态候选不据此改产品，接触/伤害或其它调用需要真实输入/结果stack。

r147（评论15090）同338/r95/native122/seed/60fps/PrimaryDisplay/12120剔12012000四独立块，仅新增contact观察器。等待他票7000/10004同handle自然结束后00:01:34.053empty/现役mutex1ms首次启动A28964/B33516/capture8648/40812；terminal exit1/FAIL BfirstfloorCheck、A capture close receipt invalid，四owned终结空失败。两端fixedpair/component目标窗仍无；并非配置12120已录制，未same-tick/WINDOW/N/T不适用。

**r147 OBSERVED(客机native平台→额外位移链)**：A第一roll246.95 `(46.75,192.5625)`→247.63 `(51.75,192.5625)` 中岛floor51,192，第二247.77 `(52.6875,192.5)`→248.46 `(57.8125,192.5)` 东岸floor57,192；82pre/82post、carrier/knockback零。B234.78start46.6875,192.5，actual locked right，234.79..234.86六次`OmniMovingPlatform(Clone)`的真实`CarriedRigidbodies.Contains(playerBody)`、平台pixelsY−1/−2，记录合计−7px，随后玩家`ImpartedPixelsToMove=0,-1`与负YPosition write/physics movement/measuredDelta，而nativeVelocityY=0。stack均PhysicsEngine.LateUpdate；235.47落50.375,189.6875/PIT/cell50,189/fallingFalse。B41pre/41post、6ywrite/6carrier、12原RollPitMovementRestrictor true→false/12MovementRestriction碰撞，knockback-call0。这些6/12均上限而非完整事件计数；首帧velocityY−4.9497仍不能把每个像素单独归carrier。足以解释**本窗B额外下移**，不倒填r143或称GC/产品bug；r145正Y击退来源本窗没复现保UNCOVERED。

原生ref bool以Harmony按值读prefix/postfix当前值，__state真/postfix假能证明单次true→false且不写原ref。独立“按值读不到最终值”的误报已撤回，r147现在真实命中12笔；其额外net8 toy私编成功但Harmony AccessTools初始化失败，非Unity/Mono证据，不据toy失败否原生量具。新toy绝对路径/祖先/树无reparse/noConsumer核后唯一删除CreateProcess前拒绝未执行、不重试，未读他票日志，仅本票owned旧r29/r30不作本轮因果依据。r144 supersededProbe/bundle与r146 failed report三TEMP目标另核相同前置后删除拒绝未执行，旧拒绝对象不碰。

r147实际冻结managed/runner/native源与own产品日志另保，原carrier/imparted/restriction/physics stack/所见图本地；终结后核绝对run/祖先/树无reparse、marker/four-owned不活/noConsumer，唯一runtime/save/helpers删除CreateProcess前拒绝未执行、不重试/换工具/移走，BLOCKED。新来源锚不洗旧失败，当前fixedwindow来源性能归因仍缺。

r148（评论15091）只默认关`ETGM_PAIR_MIDDLE_CLEARANCE`：保原natural launch walk/.12tol/ready，未开立即原break；开后当前MovingPlatform实际carrying或既有`FullRunRollPlatformsClear(here, here+right*GetModifiedDistance)`不成立则正常停步等相位，带离launch只自然重走，仍原60sdeadline不另加。已有包络检查整次roll含OnGround，所以destination用原fullDistance5而不是airReach3.485；actual不carrying与未来包络互补，不改CanBeCarried/速度坐标/地形门/伤害。独立静态默认关/原流程/几何口径无blocker；指定PlanOnly→Probe143源19refs0错160既有warning/scratchDELETED、22branch+5actual/33static、11component/16ABI通过，非runtime与性能。

r149（评论15092）同合同、唯一开clearance保r146contact量具；9960同handle自然结束后仍35040live，继续只观察其自然结束，00:20:49.572empty/现役mutex1895ms首次启动A39952/B40068/capture10972/14916。两端自然等平台/trap相位，A271.48/276.67落middle51,192与east57,192，B232.64/247.67落同中島與东岸；旧失败不洗绿，carrier/包络未就绪时都只走停，不写门/PIT/伤害。前置physics finally卸载后自然到Meduzi、fixedwindow开始。

### r149第二层六桶实际固定窗：长帧关联GC，轻调用不是暂停执行点

runner真实terminal exit0/RECORDED/failure空，四owned GAME/CAPTURE disposed/failures空。每端12120剔120保12000、四独立3000块，A20189..32308保20309..32308，B19563..31682保19683..31682；60fps/vSync0/Pilot/UDP/native960×540/MeduziRoom01，r95产品仍不变、338只前置正常清房，fixedwindow不开火回血、正常伤害。截图是所见点而非像素全验；未same-tick/WINDOW/N/T不适用。

|端|mean / p50 / p95 / p99 / max ms|>50 / >100|GC / 每分钟|四块 >100 / GC|
|---|---|---|---|---|
|A|16.641203 / 16.583 / 21.005 / 23.411 / 122.454|9 / 8|9 / 2.704131|[1,3,2,2] / [2,3,2,2]|
|B|16.707916 / 16.561 / 19.629 / 25.935 / 108.397|10 / 5|10 / 2.992593|[2,1,2,0] / [2,3,3,2]|

A1982 IsGone/zeroattackable行，首21241，仍按原parser **UNCOVERED(combat-load-or-life)**，不因Boss实体始终存在/health活或无loading/death洗绿。B完整12000有效、nativeAI0/Boss1/无gone/loading/death；弹丸状态峰A592/B591，不代真实像素密度。边界healthA86.5→58.5/B91.5→71。**本窗客机末块>100=0，不能称四块稳定重现**；当前>100存在但不等正式151密度或客机独有因果。

native time/net各12000闭合，仅LateOnly相邻段，所有stage来源仍betweenBoundaryResidual；A/B native-source最大偏差.0381/.0101ms。两端全部>100条（A8/B5）都含同端绝对QPC完整collector overlap，A83.2441–104.5429/B77.5045–88.8473ms，gen0是GC0/1/2同涨的一周期而非相加；独立STW/CPU仍无。客机B20398 wall108.3974/collector82.5183/net−83410944，28465 wall102.4203/collector87.3323/net−78409728。nonGC>25 A40/B230、max35.1482/42.7078ms，**r128非GC151ms本窗未复现**，不能称量具或产品改善。完整GC间隔A20.479/21.422/20.961/22.550/23.704/20.880/23.280/21.455秒；B18.844/20.922/17.677/19.055/19.396/20.178/18.655/19.082/18.922秒，不从锁60外推固定25秒。

|六bucket|A calls / 正净KiB/f / wall ms/f|B calls / 正净KiB/f / wall ms/f|
|---|---|---|
|Meduzi.Apply|0 / 0 / 0|1609 / 1.2590 / .016762|
|Meduzi.TracePose|1592 / .834667 / .007491|1593 / 1.041333 / .007352|
|Meduzi.LogBodyFrame|3477 / .797333 / .007929|6633 / 1.686333 / .022431|
|Meduzi.Tick|0 / 0 / 0|12000 / .864333 / .017204|
|LogBoth.Meduzi|14291 / 1.972333 / .029586|15767 / 2.446333 / .034342|
|LogBoth.Other|1701 / .359333 / .005844|2110 / .508667 / .006829|

全部六组negativeCalls/gcCounterChanged/fault=0，最大单调用A≤.3477/B≤.4172ms；非GC尾同帧所见桶也很小，**证伪“这些被测调用是本窗80–100ms暂停执行点”**，不等全部日志或引擎运行时已排除。净used是4KiB量化全局端点，非实际allocated/线程所有权；wholeframe正净A76.2933/B70.46KiB/f、各组是inclusive nested，不相加成完整申请账，也不按帧tag硬配Late QPC。LogBoth内部不含caller字符串构造；不能凭日志多就静默/缓存/改产品，六组不是wholeframe主要净信号来源的证据仅限量化净指标。

两角色容量分别恒498479104/464924672B，used范围A393621504..498462720/B381374464..464916480，容量/GC相位没有被控制，不作堆策略或强枪前后性能AB。actualmanaged/runner/native/parser源取本run冻结inputs/同helper源另保，own产品日志/帧/native/六桶/load/原物理/所见图保。终结后绝对run/祖先/树无reparse、markers、four-owned不活，前置命令自身pwsh consumer确认终结后zero consumers，唯一runtime/save/helpers删除CreateProcess前拒绝未执行、不重试换工具/移走，BLOCKED。

独立raw六桶与四块/总GC/load缺口核一致，独立摘要A块GC误少漏第二块第三次已由实际JSON[2,3,2,2]与本地差分更正；另一审阅者无命令能力只能核前缀，不冒充完整QPC复算。全部>100collector交集另由当前native原表parser与同端QPC回读确认，静态不代实机。有限4/4、3/3本轮+0、完整Goal继续/PRopen正式151未动；下一步用已有完整phase与原恢复span定位客机额外非GC>25尾，不静默日志或改内容/保存线程/缓存/GC策略。

r150（评论15095）新诊断窗仅量具配置：r148Probe不重编/产品不改，nativeLateOnly关/updatePhases开，原recovery Write/Pack六span开；同自然入口/338/clearance/60fps/二层3120剔1203000。原marks262144容量不足38mark×12120，所以先短窗，不能拿作r149同法产品AB。23232/6992实际handle自然结束后00:43:48.377empty/现役mutex1ms首次启动A40244/B36952/capture33892/8012；未读控其日志、未same-tick/WINDOW，N/T不适用。

### r150完整phase与恢复span：额外非GC尾有贡献点，未等于全因果

runner真实terminal exit0/RECORDED/failure空、四owned disposed/failures空。每端3120剔120保3000，A19648..22767保19768..22767，B19009..22128保19129..22128；自然中岛/东岸都通过，目标fixedwindow不开火回血/正常伤害，产品/场景/量具边界保持。native time/net与28 Update段各3000闭合；frame/recovery/component原表存在，恢复跨度无丢弃/异常/offthread/未闭call，解析各OBSERVED，整体load仍缺。

|端|mean / p50 / p95 / p99 / max ms|>50 / >100 / GC|nonGC>25 / max|
|---|---|---|---|
|A|16.630536 / 16.598 / 21.108 / 23.620 / 110.010|2 / 2 / 2|8 / 30.6751|
|B|16.661967 / 16.586 / 20.560 / 25.704 / 105.955|3 / 1 / 3|49 / 30.8455|

A531gone/zeroattackable，首20708，保UNCOVERED(combat-load-or-life)；B完整3000有效，不以hostgone改口洗绿。healthA90.5→83/B86→78.5；容量A498409472恒、B464867328→481644544，未控制堆/相位，不叫优化AB。GC间隔A唯一21.298秒，B20.091/10.813，不从60fps外推固定25秒。native-source maxA.014/B.0034ms，正净used88.0507/74.128KiB/f非allocated/所有权。

五个>50全同端QPC含collector：A20835 105.2861ms/88.3907ms在world、22115 110.0095/92.5455在residual；B19940 96.5609/80.1512在net，21147 105.9552/87.3768在combat，21794 97.845/82.3775在tail。运行点各异不是累计申请来源；同frame recovery只有Tick、无Write，不恢复“每0.5s保存产生80ms”已否假设，不强制GC或调整策略。Meduzi六桶最大单callA.3049/B.2635ms，仍不指大暂停。

**OBSERVED(46/49客机非GC尾包含原恢复写span)**：按同端native adjacentLate QPC关联，49个>25尾中46个各完整含WriteRecoveryFile；这些write2.9863–4.1397ms，对应Session3.2657–4.5432ms（包含关系，不是exclusive相加）。全窗Persist/Write/Pack各97：Persistmean3.663326/self.007097，Capture.112775、Encode.024894、Write3.518560/self3.502324、Pack.016236ms；Write最大4.3109、gcChanged/fault0。原getter优化后仍有真实恢复IO wall，但只有几ms，不是大GC暂停来源，也不是纯磁盘延迟。没有改保存/线程/频率。

三无write尾19662/20384/20798，wall25.544/25.5869/25.5372，仅Tick.0004/.0004/.0006ms；tail分别5.0958/6.7305/.0759，不能把其当Write间接效果。49尾45条World4–6ms，最大21148 9.0973ms；最大非GC21826 30.8455ms含Session4.4505（Persist4.2206/Write4.0702）、World4.5736、Tail5.3294。World具体调用和Tail偶发段仍UNCOVERED，不把两个贡献点代整帧或排他因果。49尾均值Update10.5771/Probe.4030/Camera1.2788/Residual13.8064ms，残差仍不是CPU/GPU或产品来源；客机非GC尾比主机多，但未拿改observer/短窗当性能改善。

独立raw retained/49tail/46wholeWrite/QPC/三个无Write/World/恢复mean与GC无Write窄核一致；26recovery/27frame/41nativeGC合成执行通过，11component/16ABI保，统计不代native。源/runner/native/parser取本run冻结inputs与同helper源另保，原frame/native/fullphase/component/recovery/load/own日志/四roll图本地；绝对run/祖先/树无reparse、markers/four-owned终结/noConsumer后唯一runtime/save/helpers删除CreateProcess前拒绝未执行、不重试/换工具/搬移，BLOCKED。

本轮没有证据授权的产品新改动，没有共享大GC/全堆/客机独有大暂停修复；有限4/4、3/3本轮+0，完整Goal继续，PRopen/正式151未动。下一步沿实测World/Tail具体调用找客机额外尾的第二贡献点，或补日志caller外申请；不盲改缓存/保存/GC/内容频率，也不重复已否六桶暂停执行点。

本轮最终票面4/4、3/3（+0）与评论15098/15099（155/134字）已回读，PR摘要更新到r150真实已运行而非待起，仍open/unmerged；没有产品或完整Goal验收新增。13份r150offline已用API正文/PR/comment快照请求响应另核绝对路径/祖先/无reparse/noConsumer、无凭据，唯一删除CreateProcess前拒绝/内部检查删除未执行，BLOCKED且不重试换工具/移走；不同于此前16份r146/r148已拒草稿，旧目标不再碰。两RECORDED窗与两失败窗原始/轻量核心值独立分账，当前最小输入/真实源码及活动候选保，未统计回收或声称清理完成。

### r151 39槽绝对时间量具与 r152 导航失败

r151（评论15103）只加默认关闭的 tests 量具，产品 `src/` 未改：固定窗内复用既有 `WorldTickSectionBegin/End` 与 `TickSectionBegin(out long)/End(int,long,long)` 的 Harmony postfix，记录 18 个 World 与 Tail 14..34（映射到 39 槽的 18..38）的 Begin/End 绝对 QPC、全局 `GC.GetTotalMemory(false)` 端点与 GC0；不新增产品调用点、频率、顺序、节流或 guard，热路径不写 IO。首轮 parser 测试把 `GC.Collect` 子串误命中 `GC.CollectionCount`，随后收紧为 `GC.Collect(`；首轮私有 Probe 编译因 runner 复制/编译清单未含新源 CS0103 失败；补两处清单后指定 144 源/19 refs/0 errors/160 既有 warnings/scratch DELETED。独立静态复核未发现事实 blocker：World 与 Tail 分开、映射与源码一致、phase 段来自真实相邻边界和 `UPDATE_SEGMENTS`、QPC containment 不是 frame label 硬配、env 关闭时在分配和 Patch 前返回。保留的边界：wrapper wall 包含 helper/observers，不是 CPU/独立 STW/actual allocated；`faults=0` 是常量，不是无异常证明；缺失/重复/dropped/off-thread 或同线程 End 缺证都只能是 `UNCOVERED(tick-span-coverage)`；禁用/早退 wrapper 调用仍计 calls，不是有效工作量。本轮重跑 8 项 tick-span 合成测试全部通过，静态和合成不代原生。

r152（评论15104）按原合同唯一新增 `ETGM_NATIVE_TICK_SPANS=1`：`build/issue695-tickspans-native-20261109-r152-84ae775d`，r95 Product155/native122、PairFloor2/Boss、seed 892748981、Pilot/UDP、native 960×540、PrimaryDisplay、60fps/vSync0、3120 帧剔 120 取 3000。启动前瞬时空扫描 `01:17:50.6245857+08:00`、现役 mutex 1ms；owned A33652/B16664，capture 收据另记。运行中出现其他票游戏 handle（37780/22904 → 26792/40512）并自然结束，本会话未读控其日志或窗口。

r152 最终 `FAIL`（runner exit1）：`PROBE_FAILED A: System.TimeoutException: pair middle platform launch walk`，B 为 `CAPTURE_PROFILE_RECEIPT_INVALID`；四 owned GAME/CAPTURE 均 disposed、`failures: []`。A 第一段平台翻滚在 t245.44 正常落地 `landed=(51.7500, 192.4375) floorCell=51,192 cellType=FLOOR standable=True`、`CHECK True`；落地后从 t245.60 起点 `(52.7,192.5)` 只报一次 `rejection=trap-envelope`，随后 `COMBAT-MOVE` 反复把角色拉回 x≈46，`COMBAT-AVOID` 在 x≈46.1–46.4 横移，第二段目标 `(52.8,192.5)` 始终未到，t284.25 超时。对照 r149/r150 同 seed/clearance：r149 落地后 t275.62 已到第二段并 t275.93 第二滚；r150 落地后 t250.94 立即到第二段并 t254.38 第二滚。故这是本轮路线导航的偶发卡死，不是 r151 探针异常，也不是平台从未给出机会；不据此放宽 roll/门/PIT/伤害或改产品。

r152 没有固定窗收据、`tick-spans.tsv`、component/native 固定窗表；A 的 `native-gc-status.json` 只有 `gcEvents=0`、marks0 的空 close，不能读成零 GC；B 仅 heartbeat/start-open。`source-evidence` 已保 r151 五份实际源/parser、r152 result/finalization、A/B realplay.log、A native close 与 B recovery close；本轮不清理 `inputs/A/B` 执行副本。唯一删除命令在 `CreateProcess` 前被策略拒绝，内部检查与删除均未执行，记 `BLOCKED(cleanup-policy)`，不重试或换工具。此后观察到 01:56 起的两个外部 `EtG.exe`（3912/8680），本会话未控制、未读日志、未抢锁；因此不重跑 r152 或起新原生窗。

当前 #695 有限 4/4、#713所列 3/3 本轮 +0；PR698 仍 open/unmerged，正式151未动。r151 量具可提交，r152 仅记导航失败；完整Goal继续，下一步是真正空闲且路线可达后用同一 r151 量具重跑登记合同，不把本次 FAIL 当性能数据。本轮两条结论评论为15105/15106，均≤300字；对应请求正文/响应已留在本轮 delivery 目录。

票面4/4、3/3（本轮+0）与评论15093/15094（146/118字）回读，PR摘要仍open/unmerged。两新run关键raw/owned终结/无目标fixedpair与component、r147真实carrier与refbool拒绝链独立核一致，r146及r148最终33static/11component/16ABI与指定私编分账，首次编译失败/失败toy不洗绿；r149新run正在前置而非fixedwindow，不补造帧数/原生数据。16份已用r146/r148 API issue/PR正文/comment请求响应另核绝对路径/祖先无reparse；前置命令自己的pwsh消费者确认终结后zero消费者回读，唯一删除CreateProcess前拒绝/检查删除未执行，不含凭据、不重试/换工具/搬移，BLOCKED，旧拒绝对象不碰。

## 151真实日志复算：持续长帧、槽位成本与堆关系（+0）

本轮只读用户指定的两份协议151日志，未启动、控制或读取其他会话的游戏；两个外部EtG进程仍在运行，因此固定窗复现和 `-FullRun` 均未执行。产品r95/协议155与正式151均未修改。分析入口复用 `tools/analyze_play_stutter.py`，新增17项合成用例覆盖角色分离、`detail=off` 最槽重建、累计差分、重复峰值和堆样本筛选。

### 可核实读数

- **TICKS角色与细节**：客机文件437窗，其中 `role=client` 407、较早 `role=host` 30；407客机窗全部 `detail=off`。347/407（85.26%）最槽为 `sess:TickClientRecovery`；`worst=` 只表示相对 `sessTick+tailTick` 的最大槽，不是长帧因果。其他槽无绝对明细。
- **恢复槽绝对成本**：对347个Recovery最槽窗按 `(sessTick+tailTick)*share/100` 重建，Recovery总量127.661–601.269ms/10秒窗，按各窗真实帧数折合0.1158–0.6552ms/帧，帧加权约0.2805ms/帧。**可证伪“Recovery自身贡献一次80–170ms暂停”**；不能把Recovery每0.5秒采集的持续成本当零，也不能据此改保存/缓存/线程。
- **主机最槽**：主机409窗为GroundLootSweep 198、Currency 87、GoopBaselineOutbox 44、Session 31，Recovery 0；仅是聚合份额，不证主机不做恢复或客机独有因果。
- **真实长帧**：客机 `FRAME-STATS` 累计 `over100Total` 差分显示约第5分钟起每分钟持续新增 >100ms 帧，整局约185帧；主机约189帧。两端是不同机器/角色/窗口，不能比较“谁更卡”。客机1475.36ms、主机5367.17ms是加载/退出邻域孤立极端值，不能混入80–170ms群体。
- **PROFILE混杂**：客机401个 `PROFILE` 窗帧数717–2755（折合约72–276fps），其中52个 `worst>=150ms` 窗为717–2755；主机408窗为145–598帧。本轮无目标帧率/刷新实测元数据，**“锁60帧可让GC频率减半”仍 UNCOVERED**。
- **堆规模关系**：`ALLOC-SPIKE` 是退出时按wall排序的Top20，不是完整暂停分布。客机GC阳性17条wall 162.6–1283.2ms、used 376.4–461.4MiB、capacity 557.2/573.2MiB，used-wall Pearson `r≈−0.80`；主机GC阳性18条wall 223.4–542ms，`r≈0.05`。仅取两端楼层内各15条（客机used 438.0–461.4MiB、wall 162.6–182.9ms）复核，客机样本内相关仍为负（约`−0.117`），主机约`−0.206`；**没有**“存活堆越大、暂停越长”的单调关系。该复核只加强“Top20内不支持简单堆规模解释”，不能外推全局，不能据此改堆策略；`GetTotalMemory(false)` 仍是used估计，不是可达live set。
- **pre段**：客机 `ALLOC-ATTR` 407个client窗帧加权 `pre=25.9918KB/f`、`mod=29.9744KB/f`，约占86.7%；但4KB页粒度正净堆差（负值截断）不是实际申请量。先前单窗36.8/33.2KB/f和“约九成”只保留为该窗读数。
- **TickSession/LayoutHash**：静态源确认 `TickSession` 首句 `LogFloorFingerprint` 每帧执行，hash调用在“floor/日志上限”早退之前；但151日志无独立hash子槽，不能把静态路径直接归为停顿来源。已有155 r35/r36证据仍只支持“该窗口正净堆热点”，不支持暂停因果。
- **PROFILE阶段对照**：客机全文件375个有phase的窗口，`worst>=150ms` 52窗与 `worst<80ms` 211窗的每帧成本非常接近；`session/world/ghosts/combat/net/tail` 的慢/快比值约0.94–1.35，绝对差约0.02–0.11ms/帧。`world` 最大（0.4387 vs 0.3241ms/帧，差约0.1146），但不足以解释100–160ms的单帧暂停。主机同样只有约1.17–1.33倍差值。**UNCOVERED(phase-share)**：这些是top-8聚合而非逐帧覆盖，不能把慢窗任何phase定为长停来源。
- **同刻窗口弱对照**：按墙钟±3秒把客机与主机 `PROFILE` 配对，得到137对；客机`>=150ms`且主机`<100ms`有7对，反方向（客机`<80ms`且主机`>=150ms`）有21对，双方都`>=150ms`有5对。**WEAK-OBSERVATION，不可当因果或客机独有证明**：两台机器角色、帧率、负载不同，不是same-tick配对。
- **外部进程**：本轮观察到外部EtG PID仍在响应；未控制、未读其日志、未抢锁。因游戏被占用，未运行登记的3120剔120取3000固定窗，也未跑 `-FullRun`。

### 判定与下一步

**OBSERVED(real-play-windows)**：151客机真实游玩中确实持续出现 >100ms 帧，第6层有15条162.6–182.9ms、capacity 557.2MiB、GC阳性样本。**UNCOVERED(fixed-window-reproduction)**：没有同场景、同帧率、各自连续3120剔120取3000的A/B固定窗；“稳定复现”和“不可复现”都还不能下。**UNCOVERED(client-specific-cause)**：槽位、堆规模、日志I/O、网络输入、帧率与引擎残差均不足以排他解释这些暂停。**UNREPRODUCED(heap-dominance)**：当前Top20不支持简单堆规模主导，不足以支持“先补heap锚点再补M2”或“改堆策略”。

下一步仍应先取得真正空闲窗口，在登记合同下跑r151固定窗；若导航再次失败，保留失败而不放宽roll/门/PIT/伤害。真实151日志结果只写入轻量结果与现状，不改产品、保存/线程/缓存/GC策略或可见内容。

收尾清理只拟删本轮新TEMP分析JSON；命令在 `CreateProcess` 前被策略拒绝，内部检查与删除均未执行，记 `BLOCKED(cleanup-policy)`，不重试、不换工具或搬移。仓库工作树保持干净，提交范围仅为上述文档、轻量结果与分析/测试源。

## r153 同合同原生尝试：路线阻塞，量具设置错误，无固定窗

外部 EtG 自然退出后，按 #695 预登记（评论15128）用 r152 冻结输入和 r151 tick-spans 量具启动唯一新目录 `build/issue695-tickspans-native-20261109-r153-84ae775d`：PairScenario=Boss、PairFloor=2、seed=892748981、3120帧、60fps、native相机/960×540/UDP、PrimaryDisplay；现役 mutex 实测1ms取得，A/B为本次自有39736/17252，窗口并排无重叠。未改产品、导航门限、门/PIT/伤害或内容。

r153 真实 `FAIL`（runner exit1）：在 `Gungeon_Joe_Trap_004` 向 `Gungeon_Brent_Hub_02` 的普通战斗路线 fallback 耗尽，goal=(84.5,174.5)、nearest=(59.5,184.5)、path=1/4、stalls=8、stallReason=blocked、door=IronWoodDoor_Horizontal_Gungeon(Clone)@(62.0,185.0,185.0)、sealed=false/locked=false/data=ok。四 owned GAME/CAPTURE 均 disposed、failures空；该失败与 r152 的第二段平台卡死不同：这次是二层普通路线门/路径预算耗尽，均为路线可达性失败，不是产品性能数据。

**设置错误（必须与路线失败分开记）**：r153 的 `result.json` 实际为 `nativeGcTraceRequested=False`、`nativeUpdatePhasesRequested=False`，`captureEnv` 也没有 `ETGM_NATIVE_TICK_SPANS=1`；启动命令未显式设置这三个环境变量。r151 tick-spans 代码虽在冻结输入中，但 `RealPlayTickSpans.Begin` 的首句开关检查直接返回，native GC/Update phase 观察同样未请求。因此 r153 不能证明 tick-spans 量具或固定窗 ABI 运行失败，也不能据此判断这些量具是否工作；它的有效结论只有“该路线在固定窗前 FAIL”。预登记评论15128与实际启动不一致，按设置错误保留，不把“无 tick-spans 表”解释为零调用或量具缺陷。

旧失败保留，不放宽 roll/门/PIT/伤害或盲重跑。下一轮若继续原生测量，必须在启动前显式设置并记录 `ETGM_NATIVE_TICK_SPANS=1`、`ETGM_NATIVE_GC_TRACE`、`ETGM_NATIVE_UPDATE_PHASES` 等实际所需开关，并在 `result.json` 回读为 true 后才讨论量具数据。

r153 的日志同时给出一个可复用的可达性事实：`PairFloor=2` 的首层天然路线已经实际进入 `Castle_Easy_Bulletman_Dance_002`、`Castle_SDU_Joe_006`、`Castle_Whirlydoos`、`Castle_Monicas_Apartment_001`、`Castle_Hub_003`，loot/elevator路线后到 `GatlingGullRoom05`，并在 t283.21 完成首层Boss清房（`CHECK True COMBAT native room graph reaches target`）。失败发生在 t284.55 以后从首层走向二层的 `pair-boss-route`，不是首层窗口前。也就是说，`PairFloor=1` 在首层清房后会直接进入固定窗（`RunFrameTimingPair` 的 `for (floor=1; floor<pairFloor; ...)` 不执行），可避开本次二层长路线；它仍是有限首层战斗/Boss负载，不是151长局复现。

**r154 预登记（评论15134）**：`build/issue695-tickspans-native-20261109-r154-84ae775d`，复用 r152 冻结输入、r151 预编译 bundle、r122 native helper；`PairScenario=Combat`、`PairFloor=1`、seed892748981、3120帧/60fps/PrimaryDisplay/UDP，显式设 `ETGM_NATIVE_TICK_SPANS=1`、`ETGM_NATIVE_GC_TRACE=1`、`ETGM_NATIVE_UPDATE_PHASES=1`。起跑前须无其他 EtG 并取得现役 mutex；若仍在固定窗前失败，只记 FAIL。该轮预登记时外部 EtG 32608/34036 在运行，本会话未控制、未读其日志、未抢锁；其后外部进程自然退出，已按上述合同实际运行，结果见下节。

## r154 首层战斗固定窗：录到一次 GC 长帧，未复现 >100ms（+0）

2026-11-09 03:49–03:51，现役 mutex 以 1ms 取得，运行唯一目录 `build/issue695-tickspans-native-20261109-r154-84ae775d`；A/B 为本次自有 9848/35884，两窗 960×540 并排、overlap=false，四 GAME/CAPTURE 均 disposed、failures 空。`result.json` 回读 `nativeGcTraceRequested=true`、`nativeUpdatePhasesRequested=true`，两 tick-spans 均 `RECORDED`、3120 帧、121680 spans、dropped=0/offThread=0；native 6 events/6 written、181018 marks。首层 `Castle_Easy_Bulletman_Dance_002` 战斗房间成功，A/B 的 invalidFrames=0；主机原生 AI=3，客机原生 AI=0、项目状态计数峰 5。3120 帧剔前 120 取 3000，**不做 same-tick/WINDOW 配对**，N/T 不适用。设计、环境开关与两窗读数见[r154 轻量结果](issue695-r154-window-summary-20261109.json)。

| 端 | n | mean/p50/p95/p99/max ms | >50 / >100 | GC | collector ms（pre/mark/reclaim） |
|---|---|---|---|---|---|
| A 主机 | 3000 | 16.5863/16.578/20.177/22.549/85.9105 | 1 / 0 | 1 | 68.8787（1.2285/64.2786/3.3172） |
| B 客机 | 3000 | 16.5867/16.5806/18.0798/24.1489/74.6 | 1 / 0 | 1 | 67.7076（1.5077/62.2852/3.8471） |

**OBSERVED(repeated-near-80ms-not-over-100)**：本轮录到两个长帧窗，A/B 分别为 85.91/74.60ms；两端 collector 周期 68.88/67.71ms 均完整落在对应长帧窗内，mark 占 64.28/62.29ms。这支持“本窗长帧在 collector 内、以 mark 为主”。但 3000 帧内 >100ms 为 0，A/B 各仅 1 个 >50ms；该有限首层战斗窗**未能复现 151 客机持续的 >100ms**。不能把“一次 85.91”写成稳定复现，也不能用它证明客机独有；主机这次反而更高。

**OBSERVED(recovery-write-not-this-long-frame)**：B 的 97 次恢复写盘不在 GC 帧：Persist/Write/Pack 各 97，Write 均值/最大 3.4533/4.3169ms，Capture 均值/最大 0.0959/0.2406ms，TickClientRecovery self 最大 0.1015ms。它仍有约 3.4ms 常态成本，但不解释 74.6ms 长帧；六个 `TICKS` client 窗最槽均为 Recovery，每帧约 0.112–0.133ms，只是聚合相对值。**证伪本窗“恢复写盘是长帧主因”的读法**，保留151保存方向未被此窗闭合。

两端 capacity 全程恒定（448077824/431345664B），used 端点分别 392.0/396.4MiB 起、413.5/412.5MiB 终，窗内峰值 427.3/411.4MiB，均低于151客机 557.2MiB；30 个 tick 组均无 GC 变更调用，故“哪个 tick 槽分配导致 GC”在本窗仍为 **UNCOVERED(tick-slot-gc-attribution)**。正净堆端点仍是 4KB 页粒度净差，不是 allocated/live/free/碎片；**UNCOVERED(151-long-session/后层累积/客机独有>100ms主因)**。本轮没有产品改动、没有性能改善结论；#695 仍 4/4、#713 仍 3/3，本轮 +0，整 Goal 未完成。

## 151 全窗复算：GC 频率与正净堆的关系（+0）

对同一两份151日志按全部 `ALLOC-ATTR` 重算（`9.5 <= win <= 10.5` 且 `frames >= 30`；不做楼层内段筛选），客机 `role=client` 407 窗/471014 帧/207 GC，主机 410 窗/238932 帧/194 GC。客机中位 110.39fps，主机 59.05fps；客机 GC 约 2.72 次/分钟，主机约 2.31 次/分钟。若 GC 仅由每帧固定分配驱动，客机锁60应接近把频率减半，但这里并不是这种简单比例——**证伪“只靠锁60即可把GC次数减半”的强版本**；不由此改产品。

客机全窗正净堆中位 83.7KB/f（GC>0 82.5、GC=0 84.45），主机全窗 123.7KB/f（GC>0 126.15、GC=0 121.4）；正净堆与10秒窗GC计数的 Pearson 分别为 0.4541/0.6122。**OBSERVED(weak-positive-association)**：只是描述性相关，不能推出“GC前必须重新长满整个堆”或“堆越大暂停越长”；两端帧率、角色、窗口与负载不同。完整定义、计数和未覆盖项见[分配窗口轻量结果](issue695-alloc-window-rate-20261109.json)。

**UNCOVERED**：`ALLOC-ATTR` 的4KB页粒度正净差不是实际 allocated bytes；负帧截断、采样时点与分配发生点不同，不能和 `ALLOC-SPIKE` Top20 拼成完整分配/暂停台账。heap dump 与按类字节直方图本轮没有读取或新增，不能据此判定 live/free/碎片占比。**没有证据授权改保存、线程、缓存、GC策略、日志频率或可见内容。**

## r155–r157 同合同阶段观察：多相位，未稳定客机独有（+0）

三窗都沿用 r154 的 Combat/首层 `Castle_Easy_Bulletman_Dance_002`/seed892748981/3120帧剔120取3000/60fps/vSync0/Direct-UDP/PrimaryDisplay 合同，A/B 各自连续、**不做 same-tick 或 WINDOW 配对**，N/T 不适用；产品仍是同候选 `37b8787e`，没有 `src/` 改动。r155 加 phase trace，r156 加 `ETGM_PROBE_CHUNKS=1`，r157 显式 `ETGM_RECORDER_MODE=heavy`、`ETGM_ALLOC_SPIKE_MS=30`。三窗 `process-finalization.json` 均为四个 owned GAME/CAPTURE `disposed=true`、`failures=[]`。

| 窗/端 | p50 / p95 / p99 / max ms | >50 / >100 | GC | 最长分析帧的阶段 |
|---|---|---|---|---|
| r155 A | 16.584 / 19.344 / 21.262 / 89.925 | 1 / 0 | 1 | frame3454 `otherUpdate` 74.161、modHook 73.451、行内gc0Δ0/下一采样1 |
| r155 B | 16.566 / 17.994 / 24.575 / 75.113 | 1 / 0 | 1 | frame2633 `probeLate` 68.439、otherUpdate 1.894、行内gc0Δ1 |
| r156 A | 16.582 / 19.878 / 22.122 / 88.449 | 1 / 0 | 1 | frame3914 `otherUpdate` 73.058、modHook 72.311、行内gc0Δ0/下一采样1 |
| r156 B | 16.584 / 18.207 / 24.731 / 86.121 | 1 / 0 | 1 | frame3101 `otherUpdate` 70.602、modHook 69.852、probeLate 0.294、行内gc0Δ0/下一采样1 |
| r157 A（heavy） | 16.575 / 20.022 / 22.683 / 103.42 | 6 / 1 | 6 | frame5011 `otherUpdate` 88.629、行内gc0Δ0/下一采样1；frame5543 `probeLate` 90.387、行内gc0Δ1 |
| r157 B（heavy） | 16.578 / 18.204 / 24.530 / 106.251 | 6 / 3 | 6 | frame2387 `otherUpdate` 92.200、行内gc0Δ0/下一采样1；frame2916 `probeLate` 86.226、行内gc0Δ1；frame5042 `renderPresent` 88.783、unaccounted 88.744、行内gc0Δ0/下一采样1 |

**OBSERVED(variable-long-frame-phase)**：r155 两端长帧分别落在 `otherUpdate`/`probeLate`；r156 两端都落在 `otherUpdate`；r157 的 80–107ms 帧分散在 `otherUpdate`、`probeLate` 和 `renderPresent/unaccounted`。三次运行没有给出一个稳定、客机独有的阶段。**UNREPRODUCED(stable-client-only-phase)**：r155 B 的 68.4ms `probeLate` 在 r156 B 只有 0.294ms；r157 连主机 A 也出现 90.4ms `probeLate`。因此不能把这个单次读数升级成客机独有成因。

**GC采样对齐**：phase 与 frame 表是相邻探针采样，长帧行的 `gc0Delta` 和“到下一帧的计数变化”必须分开。A-r155、A-r156、B-r156 及 heavy 的 A5011/B2387/B5042 都是行内0、下一采样1，不能把那一次 collection 写成发生在这条长帧行内；B-r155 与 A5543/B2916 的 probeLate 长帧行本行为1。该对齐修正不改变帧时或阶段分桶，只收紧 GC 与长帧的关联措辞。

**r154 归属纠错**：r154 帧表的 `gc0` 增量在最长帧行本身——A frame3643 `82`→frame3644 `83`，B frame2771 `79`→frame2772 `80`。独立重算 native marks 后，A collector `1271723060198→1271723748985`（68.8787ms）完整位于 frame3644 的 `profileMarkNetEnd→profileMarkSessionBegin` 段；B collector `1271681515780→1271682192856`（67.7076ms）完整位于 frame2772 的 `cameraPostRender→productUpdateBegin` 段。两端均为 `crossesFrame=false`、`fullyInsideFrameWindow=true`。因此此前“r154 也在下一行才 +1”是把 r155–r157 的 phase-trace 行语义错误套到 r154 帧表，现予撤回；帧时、阶段分桶和旧表不改写。collector envelope 仍是已测区间，不等于独立 STW 或完整暂停归因；r155–r157 的相邻采样差异照原记录保留。

**r156 chunk 缺口**：请求了 `ETGM_PROBE_CHUNKS=1`，但 A/B `player.log` 均没有 `PROBE-CHUNK` 行。长帧本来就在 `otherUpdate`，不在探针 LateUpdate 的 chunk 边界内；这**不能**被读成“探针采样零成本”，只说明该窗口没有生成 chunk 行。

**r157 必须按观察器污染保留**：`ALLOC-RECORDER` 回读两端都是 `mode=heavy`、`methodTimers=551`、`methodTimersFailed=2216`、`hookTimers=4`、`gapRing=1`，`METHOD-PATCHES update=445 late=106 failed=2216`。同一轻合同下 r155/r156 各端只有 1 个 GC 周期，heavy 下各端变成 6 个；因此 r157 的 >100ms 计数和六条约 90–106ms GC 帧**不是产品 A/B、也不是改善或回归**，只用于分段观察。方法补丁只覆盖部分类型，top 方法也不能当完整 managed 账。

**重型端尾 spike（分析窗外）**：A 在 t106.7/frame5735、B 在 t94.6/frame5055 各有一条约 355ms 的收尾 spike，均在已分析的 3000 帧之后，只作终点观察：`late` 347.9/348.6ms，`GAP ms=347/348 from=update-end to=beforeRender-in gc=1`，cpu 343.8/359.4ms；`managedMs` 仅 1.7/5.7ms，top 方法 `dfGUIManager.LateUpdate 0.4ms`/`RealPlayProbe.LateUpdate 4.4ms`。可见它不是所列插件 top 方法的 managed CPU，也不能仅凭同帧 `gc0=1` 把完整 355ms 全归 GC。B 另有一条 t40.7/frame1856、wall 100.6ms、`postRender=92.7ms`、`GAP 89ms from=preRender to=preRender-out cam=SlaveCamera gc=0` 的样本，同样只是单条重型观察。

**槽位分布（r155 原表复算，两端口径相同）**：3000 帧里 A 的最槽是 `world:TickEnvironment` 2301、`tail:TickPickupHighlight` 269、`world:TickBossAssemblies` 159、`world:TickMineCart` 95；B 是 `TickEnvironment` 1960、`TickPickupHighlight` 715、`TickMineCart` 99、`TickPauseMenuLabel` 50。两端都不是 Recovery 最槽。该结果**不支持把 151 的 `sess:TickClientRecovery` 85% 聚合份额直接泛化成客机长帧主因**，但槽位份额仍不是因果，151 长局的分化也未被这个首层窗否定。

**状态偏差（必须保留）**：三份 `phase-trace-status.json`/`realplay.log` 实际都是 `state=recording-close`、`reason=recording-close`、`dropped=0`，而 r155 登记要求 `state=closed`。因此帧表可读、dropped 可核，但登记中的“closed”前置没有原样满足，不能写成已按登记 closed。r155 两 tick-spans `RECORDED` 3120 帧/121680 spans/dropped0/offThread0；r156/r157 未开 tick-spans，不能补造槽位表。

**结论等级**：`OBSERVED(variable-long-frame-phase)`、`OBSERVED(probe-chunks-no-line)`、`OBSERVED(heavy-recorder-changes-load)`、`OBSERVED(slot-share-not-causal)`、`OBSERVED(registration-state-mismatch)`；`UNREPRODUCED(stable-client-only-phase)`；`UNCOVERED(client-specific-cause, actual allocated/live/free/fragmentation, complete engine render/GC attribution)`。轻量值见[r155–r157 合并结果](issue695-phase-chunks-heavy-r155-r157-summary-20261109.json)。#695 仍 4/4、#713 仍 3/3，本轮 +0；不据此改产品、保存、线程、缓存、GC 策略、日志频率或可见内容，PR698 仍 open、正式151未动。

## r158 同合同复跑：轻战斗窗仍未复现 >100ms（+0）

2026-11-09 04:52–04:54，在外部 `boss641-main-sync-20261107b/native-622-bullet-w30` 会话的两个 EtG 自然退出后，按评论15162启动唯一目录 `build/issue695-repro-20261109-r158-84ae775d`；现役 mutex 等待1ms，自有 A/B 为 9040/36596，四 GAME/CAPTURE 终结均 disposed、failures 空。复用 r155 同产品 DLL、同预编译 Probe、同 r122 native helper 及同一 `Combat`/首层 `Castle_Easy_Bulletman_Dance_002`/seed892748981/3120帧剔120取3000/60fps/vSync0/Direct-UDP/PrimaryDisplay 合同；只看 `>100ms` 是否复现，**不是产品 A/B、不做 same-tick 或 WINDOW 配对**，N/T 不适用。

| 端 | mean / p50 / p95 / p99 / max ms | >50 / >100 | GC 周期 | 长帧 |
|---|---|---|---|---|
| A 主机 | 16.6099 / 16.578 / 20.135 / 22.614 / 95.238 | 2 / 0 | 2（3344/5425） | 89.405、95.238ms，均与 collector 同帧 |
| B 客机 | 16.5869 / 16.565 / 18.01 / 24.466 / 73.81 | 1 / 0 | 1（2753） | 73.81ms，与 collector 同帧 |

**OBSERVED(no-over100-in-r158)**：本轮两端 `>100ms` 均为 0，和 r154 的 0/0、r155 的 0/0、r156 的 0/0 同向；但只覆盖首层三敌、capacity 431345664B 的轻窗，不能写成 151 长局/后层/557.2MiB 的稳定不可复现。A 在 frame4175 后被真实弹幕打死（1504 个 dead/inputOverridden 帧），死亡前 1496 帧 `>100ms` 仍为 0；B 全程有效、无死亡/ghost/loading，三敌与复制体状态稳定，`nativeAiEnabled=0` 与客机产品路径一致。轻量值见[r158 复现结果](issue695-r158-reproduction-summary-20261109.json)。

## r159 当前构建二层实跑：固定窗前的同型门路线失败（+0）

2026-11-09，复用 r95 产品、r151 轻量 Probe 和 r122 native helper，按 #695 评论15168 在唯一目录 `build/issue695-secondfloor-current-20261109-r159-84ae775d` 运行 `Boss`/`PairFloor=2`/seed892748981/12120帧/60fps/PrimaryDisplay/Direct-UDP。现役 mutex 等待1ms，自有 A/B 为23236/21468，两窗口并排无重叠；四 owned GAME/CAPTURE 均 `disposed=true`、`failures=[]`，自有 PID 已退出。`result.json` 为 `FAIL`、runner exit1。

实际路线正常清掉了首层 GatlingGull Boss，经原生电梯进入 `Floor_02_Gungeon_Entrance`，经过 `Gungeon_SDU_Joe_020` 后进入 `Gungeon_Joe_Trap_004`；失败发生在该房间向 `Gungeon_Brent_Hub_02` 的普通路线，`goal=(84.5,174.5)`、`nearest=(59.5,184.5)`、`path=1/4`、`stalls=8`、`stallReason=blocked`、`queries=61`、`emptyQueries=0`，门为 `IronWoodDoor_Horizontal_Gungeon(Clone)@(62.0,185.0,185.0)`，`sealed=false/locked=false/data=ok`。角色约在 `(46.8,186.9)`，与 r153、r134 的同房同门、同 `path=1/4`、同 `stalls=8` 完全同型。

**FAIL(fixed-window-not-reached)**：失败发生在固定窗开始前，因此本轮没有二层固定窗帧时、GC、`>100ms`、tick-spans/component/native 固定窗收据；空 native 表和窗前 `frame-times.tsv` 不能读成零 GC/零调用，也不能把旧 r128（不同产品/Probe）倒填成当前 r95 结果。本轮**没有性能失败、产品 A/B 或性能改善结论**，正式151未动，仍有 `UNCOVERED(current-floor2-performance-window)`。轻量事实见[r159 失败记录](issue695-r159-secondfloor-failure-20261109.json)。

## r160/r161 路径诊断：真实坑带与端侧第二段 launch 失败（+0）

按评论15170在 `build/issue695-route-heavy-20261109-r161-84ae775d` 只开启既有测试变量（route gun 338、middle roll、clearance；产品/门/PIT/伤害阈值不改），并保留 native GC/update phase。实际 r161 `FAIL`：B 在 `Gungeon_Joe_Trap_004` 的第一段中间岛已落地 `(51.75,192.50)`/cell51,192 FLOOR，但第二段 launch `(52.8,192.5)` 连续 60 秒未到，最后约在 `(46.2..46.4,192.6..193.4)`；A 端反而跨过两道坑进入 `Gungeon_Brent_Hub_02`，后来到 Meduzi。四 owned GAME/CAPTURE 均 disposed、failures空；A/CAPTURE 另报 `CAPTURE_PROFILE_RECEIPT_INVALID`，这不是路线失败原因，也不能替代固定窗。

r160 只读诊断（仅开 `ETGM_PAIR_PATH_DIAG_ROOM`，未开路线枪/roll）：A/B 都在同一门前 stall；A `here=(46.8125,185.3750)`、B `here=(46.5000,184.1250)`、aim=(60.5,184.5)，x47..55/y183..185 连续 PIT，x56 才恢复 FLOOR；快照五条直接方向候选全部 rejected。该快照是 stall 后的一次只读采样，不是历史 roll 拒绝记录。

**结论等级**：`FAIL(fixed-window-not-reached-client-route)`；r161 的 A 路线进展不构成客机证据，r160/r161 都没有 pair frame 固定窗或固定窗 native 表，故仍 `UNCOVERED(current-floor2-performance-window)`，不能把旧 r128/r149 窗或主机进展倒填为当前 r95 结果。没有产品性能 A/B、没有改善结论，正式151未动。轻量事实见[r160/r161 路径诊断](issue695-r160-r161-route-diagnostics-20261109.json)。

## r163 八入口模块观察：收包段含一次 66ms GC，固定窗仍未见 >100ms（+0）

2026-11-09 05:42–05:44，在外部 EtG 8984/36912 自然退出后，现役 mutex 等待 2.3ms 取得允许，按 #695 评论15179 启动唯一目录 `build/issue695-clientmodules-20261109-r163-84ae775d`。自有 A/B 为 17588/41460，两窗 960×540 并排无重叠；四 owned GAME/CAPTURE 均 disposed、failures 空，`result.json` 为 `RECORDED`、exit 0。

本轮只新增 tests 侧默认关闭的八入口观察器，产品/存档/线程/缓存/GC策略/日志频率/内容均未改。固定窗仍是 `Combat`/首层 `Castle_Easy_Bulletman_Dance_002`/seed892748981/3120帧剔120取3000/60fps/vSync0/Direct-UDP/PrimaryDisplay；A 保存 2530..5649、B 保存 1935..5054，`frame-timing-pair.json` 各 `frames=3120`，两端 `client-modules.tsv` 各 24960 数据行、8 模块、faults=0。**不做 same-tick/WINDOW 配对，N/T 不适用**。

| 端 | mean / p50 / p95 / p99 / max ms | >50 / >100 | GC0 增量 | 唯一 >=10ms 模块帧 |
|---|---|---|---|---|
| A 主机 | 16.582 / 16.588 / 18.871 / 21.247 / 84.236 | 1 / 0 | 1 | 无 |
| B 客机 | 16.582 / 16.581 / 18.152 / 24.438 / 73.255 | 1 / 0 | 1 | `PumpReceive` 66.022ms（frame3238） |

**OBSERVED(module-hotspot-not-over100)**：客机最大帧 73.255ms 中 `PumpReceive` 为 66.022ms，且该调用内 GC0 +1；它是 inclusive QPC，包含 GC/排队/其他工作，不能拆成“收包分配”或独立 STW。A 的 84.236ms 长帧没有任何已测模块 >=10ms，故这一帧的剩余时间仍 `UNCOVERED`。两端其余 7 个入口最大单帧均 <1ms；`TickEnemySync` 包含 `TickEnemyGhosts`，不能把各入口时间相加当 exclusive。`positiveBytes` 是 `GC.GetTotalMemory(false)` 正差汇总，不是 actual allocated bytes；B `PumpReceive` 25,448,448B 只能说明本窗净增长，不能称逐帧实际申请。

**UNREPRODUCED(stable-over-100)**：这条锁 60fps 的首层轻战斗窗 A/B `>100ms` 均为 0，和 r154/r155/r156/r158 同向；仍不能外推到 151 长局 557.2MiB、后层或密弹幕。已有 151 全窗记录客机中位约 110fps、主机约 59fps，故本轮**没有检验锁60是否使客机 GC 次数减半**，不能把两端被测试入口锁60的结果当该假说证据。

**启动告警保留**：A/B `player.log` 仍各有一条 `AccessTools.Method: Could not find method ... PumpReceive ... (float)`；当前观察器用无参 `PumpReceive()` 查找，四行表有实际逐帧调用，故不能把该旧警告当作本轮无数据。它也不能证明参数探测完全无副作用，保留为 `UNCOVERED(harmony-legacy-probe-warning)`。r162 的共享 prefix 崩溃仍为 `FAIL(test-instrumentation-startup)`，不因 r163 成功而改写。

**结论等级**：`OBSERVED(client-PumpReceive-66ms-inclusive)`、`UNREPRODUCED(stable-over-100)`、`UNCOVERED(actual-allocated/live/free/fragmentation, complete-engine attribution, lock60-GC-causal)`。不新增验收勾选，#695 仍 **4/4（本轮 +0）**、#713 仍 **3/3（本轮 +0）**，完整 Goal 未完成；PR698 open、正式151未部署。轻量结果见[r163 模块结果](issue695-client-modules-r163-20261109.json)。
