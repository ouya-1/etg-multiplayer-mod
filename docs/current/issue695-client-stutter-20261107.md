# #695 当前构建客机卡顿诊断

## 当前结论

2026-11-07，用户已明确允许空闲后本机双开；只改变本会话“不双开”限制，其余不干扰、存档保护、唯一私有编译入口、不合并/部署/发布边界不变。

**当前进度：已勾 4/4（本轮 +1，仅M4有限单点）**。按原票而非后加“全游戏视听/GC必须下降”判据，#713原列项3/3：Idle/Combat产品单变量Inventory均−97.84/−97.85%、getter频次下降，r98/r104所列三模式/preStart/同值/替换/销毁/真实重开等价成立。勾清单不关闭票、不完成整体Goal；GC仍每窗1、collector未改善、客机独有大暂停和完整视听/后层负载仍缺证。旧r78大帧/r87死亡与未解释world尾保留，未用WINDOW/N/T不适用、PR开放无部署。此前把“所列回归”扩成全游戏视听而不勾，属于口径扩大，本轮明确纠正，不改写旧失败；详见[有限收益与原生边界](issue695-native-gc-20261108.md)、[轻量结果](issue695-packetnet-summary-20261108.json)。

堆内容已查但没有完整答案：2026-11-08再次只读核实际Mono的806个具名导出，GC_dump/mono_gc_walk_heap/GC_get_free_bytes均无，头文件和native helper不使内部函数可动态链接。r51原类表复算主/客1134530/1136684对象、逻辑shallow141.008/142.475MiB；客机used316.852MiB中约44.97%由该静态根子集浅字节解释，差额174.377MiB只是未归属，不叫碎片。字符串/向量数组/CellData等排行有据；r50截断/世界重启缺证保留。全GC根、allocator空槽/块、151大堆代表性仍UNCOVERED，mark占约90–93%也不证明live或碎片主导。6项堆分析测试通过仅核统计口径；没有新dump、强制GC、产品或堆策略修改。

此前锁60FullRun r30：客机首层等elapsed前缀GC率降42.11%、事件wall约95–96ms，完整间隔均值19.2571s，不是稳定25秒；到第二层Boss后截图遮挡终止，close与三至五层缺证。旧失败不重跑/洗绿，不代表151重载、独立GC暂停或产品修复。

用户随后问日志是否可能造成卡顿。本轮仅只读源码与本会话既有证据：确认测试逐帧格式化/写表和反复成功日志是实在混杂，产品亦有同步日志sink；但没有关闭日志的受控窗，`UNCOVERED(日志贡献及是否主因)`。不启动新游戏、不改产品或测试行为，勾选仍+0。

用户补充pre方向后，本轮只读复核：151客机`36.8/33.2KB/f`确为第二层单个10秒窗，约90.22%；完整楼层内段帧加权为`29.9744/25.9918KB/f`、86.71%，支持pre正净堆差主导，不是九成实际申请量。前置7调用没有slot属实，但“全落现有residual”已证伪。方向保留，未新增堆读/slot、未跑安静或Boss窗、未改产品；#695仍2/4（本轮+0）。

**2026-11-08最新布局指纹线索已定向实跑**：安静r35与真实GatlingGull/产品复制体r36各端3120剔120取3000完整。客机`CheckpointLayoutHash`正净堆18.833/17.203KiB/f，占父`TickSession`正部99.763%/99.826%，支持它是当前净堆热点；不是实际申请量或暂停根因。r36客机GC2、唯一间隔33.686s、>100=0，仍不代表151长局557MiB。同floor1先前厅4房、后地牢23房实测反驳简单层号缓存保持当前日志语义；稳定层内所有变化来源仍缺证。仅加默认关闭嵌套观测，未改哈希算法、缓存或产品行为；原r32FAIL与r31/r33证据保留，M2/M4未验，2/4（本轮+0）。

- [x] M1 当前构建同场景主/客固定窗口帧表已采样、可复算。依据r20真实role/场景/相机/帧范围、完整3120行与独立复核；预热120后取3000。
- [x] M2 每帧heap、gc0/1/2与Update/LateUpdate/render段账有据，残差按实标注。r46/r48/r49各端3000帧相邻native净used/ticks闭合；插件Update/Late、probeLate及带相机ID回调有锚点，其余显式residual。仅净used证据，不是实际申请、完整engine或STW暂停。
- [x] M3 至少一条长帧→段→调用点证据链成立，或明确无法归因的工具缺口。仅后者已满足；恢复六方法未解释本轮长帧，长帧具体触发点及真实分配栈仍缺。
- [x] M4 证据指向的单点修复完成同法复测与可见行为回归。仅#713原列项：r94/r96与r100/r101同法产品A/B及r98/r104有限原生等价；不要求未写入原判据的GC率下降/全游戏视听，不代共享大暂停修复。

**后续单点#711已实施但不代本票完成**：仅`CheckpointLayoutHash`就地规范化，不缓存/改算法/调用频率。r39/r40客机正净used降64.595%/65.065%，164等价/完整私有编译、独立raw和所列行为回归通过；安静客机容量459MiB且仍111.309ms，不能称暂停改善。r41/r42客机GC5→4、有限率降20.056%，但容量/负载混杂、max97.792→106.224，独立频率因果仍缺证。#711仍兼容/回归2/3（本轮+0），#695新增M2只是量具证据，不勾M4，详见[#711专题](issue711-layout-allocation-20261108.md)。

## 基线与候选

- 自有分支 `fix/695-client-stutter`，开放PR [#698](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/698)，关联 [#695](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/695)。首层r20–r22工作区HEAD为`005efe09`，本轮战斗r24–r28为`4aec53e9`；当时tests增量未提交，不用HEAD字段认证测试内容。
- 跑前main `35f8c27c`，收尾fetch为 `2f53fc14`；后者只新增他票文档，核当前src与本票私有155产品参照无差异。`src/EtgMultiplayerProtocol.cs` Revision=155，未替换正式插件。
- 产品输入 `%TEMP%/etgm695-build-20261107-84ae775d-c9be5d38/EtgMultiplayerMod.dll`；完整产品397源/18引用/63PNG的已完成私有编译仍保留。旧发行151日志不是155改前基线。
- r20原生bundle为 `%TEMP%/etgm695-pair-bundle-20261107-r20-84ae775d`；r21/r22均用r21同一bundle。最终r23只消除单行碰撞wrapper并重新私有编译；原生r20–r22对应带wrapper版本，不声称最终r23已原生复跑。
- 本轮r24/r25分别用新的私有Probe bundle；r26/r27/r28共用`%TEMP%/etgm695-combat-bundle-20261107-r26-84ae775d`。每次仍只走指定builder，不调用`build_and_run.ps1`，产品155原输入和src未改。`a6b41111`发行151到本票HEAD的AllocRecorder/Attribution/TickSections源无diff，字段语义可核，帧性能不可跨版当因果对照。
- FullRun r29同r26 bundle和私有155；origin/main在跑前为`fc65c586`，只新增他票文档/src无diff。runner只统一预编译WindowLayout加载，避免普通FullRun额外源Add-Type编译，不改FullRun/产品行为。
- r30继续只读main `fc65c586`/HEAD `423f5fd6`，产品155不变；显式`-FullRunFrameRate 60`测试侧cap新私有Probe141源/19refs/0资源编译0错。仅bound参数才发argv，未传仍旧行为；Awake及非light每Late设target60/vSync0，原status记录纠正数，原帧表复核真实节奏。新bundle `%TEMP%/etgm695-fullrun60-bundle-20261107-r30-84ae775d`，辅助输入复用r26，本轮不改导航/敌人/弹幕/产品。
- 最终源码候选通过本次Git提交/PR辨认，不新增SHA256、逐字节或patch身份回执。安全检查/分支推送与main同步分开；本票不推main、不合并、不发Release、不关票。

## 本轮三条线索的判定

### 绝对堆规模：数值成立，主要决定暂停长度仍缺证

只读用户今天两份明确151日志：主机`etgm_pid780.log`、客机`etgm_pid14132.log`。两端各普通SPIKE20、HEAPMAX1、LOADING1；普通Top20不是所有长帧、也不是167次>100的完整分布。普通样本gc0>0分别18/20、17/20；保守锚定楼层的15条两端均15/15，启动/收尾邻域不塞进楼层因果。

- 客机heapSizeMB/capacity=557.2MiB的一组15条：wall162.6–182.9ms、usedMB=438.0–461.4MiB、gc0均1；14条净heap约−95至−110MiB，另`t4218.9/wall168.9`仅−6.23MiB，不能写“整组都−106MB”。
- `t3707.5`原始行51990：wall179.2ms、used441.3、capacity557.2、gc0=1、heapDelta=−106,450,944B（约−101.52MiB）；pre168.9ms、CPU140.6ms。它证明同帧边界GC计数/净堆下降与长wall并存，不是179.2ms独立GC暂停计时。
- `src/EtgMultiplayerAllocRecorder.cs:258`在下一Update起点结算前帧，used取末端`GC.GetTotalMemory(false)`，capacity取`mono_gc_get_heap_size`；日志MB实际除1048576。used不是可达live set，capacity不是存活对象量，净heap不是申请量；role在`AllocRecorderLine`退出dump时读取，不能把客机样本改叫当时host。
- `UNCOVERED(heap主导暂停长度)`：缺独立GC起止、可达live set/对象图、同场景不同堆规模对照；这一组capacity恒定且Top20选长wall，无法从中估主导比例。分配函数可能触发回收或影响累计频率，暂停执行段也不等于累计分配来源；不是非此即彼的因果选择。

便宜锚点已补：原`frame-times.tsv`本就有逐帧used/capacity/gc0/1/2，本轮只增加分析器的绝对used范围、相邻长帧端点和容量汇总，不加产品探针、不先扩M2闭合段账。r20–r22容量约411.15–427.26MiB、长帧末端used约290.11–296.48MiB，比151上述端点低；版本/层数/负载/时长不同，**这只是环境差异，不是堆规模因果证明**。

### TICKS：用户407/347正确，旧362/326也是不同口径

客机文件共437条报告，其中`report_role=client`407、nonclient30；407中recovery347，**85.26%**。`report_role=host`的30条包括SteamBridge29和ReopenNetworkMenu1。主机409窗中recovery0，GroundLootSweep198（48.41%）、Currency87（21.27%）、GoopBaselineOutbox44（10.76%）、Session31（7.58%），其余49。用户给定口径核实，不因437总数误判407错误。

旧362是ready后剔120及完整前后报告边界均落楼层内段的TICKS窗，326是其中recovery最槽（90.06%），**353才是其中有PROFILE的窗数**；主机同筛选370窗/369有PROFILE。原内段帧计数主机221,652/>100178、客机405,497/>100167保持不变。新增全文件/role分布旁列，不替换旧分母。

`ReportTickSections`选的是累计slot ticks最大者，不是哪个函数制造单帧停顿。恢复capture成本仍有观测，用户撤回的“0.5s写盘引发20–90ms”不再追；r20的97次Capture/Persist、Write/Pack0和长帧恢复根0.0004ms原证据保留，不据槽位份额改保存/线程/缓存。

### 战斗现象：先复现，结论限定轻载与死亡缺口

跑前先在#695登记合同和各次新输出；只做tests/tool、正常走门到天然首个普通敌房，不在B spawn原生AI。真实房`Castle_Easy_Bulletman_Dance_002`（base145,38），Pilot/seed892748981/正常初血3/960×540/60fps/vSync0，原生跟随镜头size8.4375。镜头与角色允许走位，不冒充静止坐标不变或与idle因果配对。

- r24真实FAIL：B已存在产品frozen actors，测试收集器只按ParentRoom而超时，未起3120窗；按既有CombatEnemies补`ParentRoom或实际物理房`只修测试观察，不改产品。
- r25半径4走位、原roll输入下A/B都死亡；r26起按跑前新登记的8点半径8（避开内桶堆）、120帧换目标、B索引+4、60帧普通roll并先释放forcedInput。r26–r28同一bundle/输入；不改血、不免伤、不强杀、不开火、不减弹/效果/同步。旧r24/r25不改判词。
- 每端完整3120剔前120取3000，loading0/同房；只读初始3个产品actor的存活、A原生AI enabled=3/B=0、角色/生命和产品弹state表Count。新load数值预分配缓冲，窗尾写；既有frame writer/heartbeat/导航日志仍有开销。r25有avoid截图，r26–r28捕获收据只见窗前/后图，不声称全部观察器零扰动。

|窗/角色|mean|p50|p95|p99|max ms|>50/>100|gc0/1/2|死亡帧/无效负载帧|
|---|---:|---:|---:|---:|---:|---|---|---|
|r25 A|16.606067|16.580|17.960|22.041|84.034|2/0|2/2/2|9100/2497|
|r25 B|16.619382|16.577|17.479|24.041|96.791|2/0|2/2/2|7920/1914|
|r26 A|16.616253|16.588|19.622|22.019|79.918|2/0|2/2/2|11107/542|
|r26 B|16.637248|16.588|17.886|27.774|87.064|2/0|2/2/2|9028/762|
|r27 A|16.616383|16.584|19.735|22.010|84.284|2/0|2/2/2|11009/1017|
|r27 B|16.647886|16.587|18.364|27.380|88.482|2/0|2/2/2|无/0|
|r28 A|16.586289|16.581|19.674|22.133|75.586|1/0|1/1/1|10566/1505|
|r28 B|16.658820|16.584|17.935|27.743|88.336|2/0|2/2/2|无/0|

全部数字保留死后帧，没有删死亡/缩分母/换窗。r27/r28 B各完整存活3000、initialActorsAlive恒3、弹state最大4/非零2365和2379帧，末端health分别1.0和1.5（真实状态见边界收据）；容量约411.16/411.15MiB，used窗范围约296.32–411.14与299.39–411.14MiB。`projectileStates`只是映射表条目，不是完整可见弹幕密度，initialActors仅初始集合，不是全部新生复制体峰值。

**OBSERVED：这两条客机自然轻载窗没出现>100ms。UNCOVERED：A均死亡，整pair仍不是持续正常战斗窗；151长局/更大堆/密集复制体抱怨尚未被代表性复现。**不能写“稳定不可复现”“玩家反馈被证伪”“产品改善”。有限复核到此结束，不为了攒有效窗继续盲重复。完整轻量结果见[战斗复现JSON](issue695-combat-reproduction-20261107.json)，原始帧/load/图像仅本地。

## FullRun独立诊断与60帧对照

用户随后明确“跑一轮`-FullRun`五层实机试试？”。仅一次新r29，正常现役入口`-FullRun -FloorCount5 -FullRunRoute Mainline -RoleCount2 -ProbeProfile Performance -TeammateCapture off -ClockSource product -CameraView native -ScreenshotCapture desktop -Seed892748981 -TimeoutSeconds1800`，私有155/预编译r26/现役存档豁免；跑前实查空闲，未控制他人。Performance自动帧表，恢复/phase关。详情见[五层尝试JSON](issue695-fullrun-fivefloor-20261107.json)。

**真实FAIL，不是五层通关**：A/B首层`tt_castle` stage PASS并进入第二层`tt5`；A在约293s的`FullRunCrossPits`报`No walking or native-roll route: Gungeon_Joe_Trap_004`，stage2 FAIL。B当时PENDING，被runner只终结本owned进程，close缺失保持缺证。三至五层未到，原coverage脚本另报`checkFiles`未设；不修无关失败、不重跑、不补造后续PASS。owned finalization failures=[]。夹具找不到路线不是玩家无路或产品地形错误的结论。

必须单列受控条件：既有`PrepareFullRunPlayer`加97Health、初始回血100、给Mask_Gun338；共享fixture维持上限100（最大值变化时会设当前100），不是普通初血/武器。实际A还在166.53s用一次room Warp；首层协作把A98.5→1，原生Boss伤害造成倒地、真实救援后1→100；B227.12–230.23s临时rescuer `PreventAllDamage=true`后解除，hp92.5不变。故不能称全程无免伤/回血/传送或正常难度PASS。此次不新增这些逻辑，按用户要求原入口观察，不以受控通过作为产品验收。

分母先拆开：全runtime（含菜单/首行启动）A44,852帧/>10034/max2049.848、B39,226帧/>10031/max2233.762；endpoint loading=True分别331帧/21个>100、124帧/18个>100，不能把34/31称游戏卡顿总数。A表close/rows一致，B只是最后heartbeat刷盘prefix/rows一致，尾端完成缺证。实际目标fps在Awake请求30后被原生节奏影响，没有pair的60fps边界收据；相机跟随走位，不做固定相机/跨端same-tick改善比较。

下面为各端`FLOOR n`实际native-ready后至下一`WAIT native floor`或末刷盘前的相邻两端nonloading段（含setup/走位/战斗/入场/协作/截图，不是纯fight）：

|角色/层|观测帧|mean|p50|p95|p99|max ms|>50/>100|gc0/1/2|
|---|---:|---:|---:|---:|---:|---:|---|---|
|A 首层|33525|6.532843|6.426|8.760|11.771|146.040|20/6|19/19/19|
|B 首层|30571|7.196406|6.615|10.351|15.395|112.828|20/5|19/19/19|
|A 第二层|3531|5.861526|5.375|8.234|12.326|107.822|2/2|2/2/2|
|B 第二层|2343|6.874108|6.532|8.755|21.037|169.607|3/3|2/2/2|

每层看阈值前取第一个连续3120、剔120取3000：A首层7262..10381（>1001/max146.040）、B首层5052..8171（0/max91.652）；A第二层41322..44441（2/max107.822）完整，**只有B第二层2343不足**，不能跨层补窗。日志F2/表F3舍入用同端0.011s边界余量，不是跨端WINDOW，N/T不适用。

native-ready段A8个>100全GC增量，B8个中7个GC增量；例如B16656/t106.509/wall105.363，三代各1、净used−108,310,528B、容量427.402MiB；B39114/t282.169/wall169.607却三代均0，邻近截图请求/room barrier，时间邻近不证明截图成因。B容量首层约411–443MiB、第二层443MiB；仍未达到151那组557MiB。**OBSERVED(受控窗出现>100及GC伴随)，UNCOVERED(主要成因、稳定151重载复现、M2闭合段账与修复)**，不把无>100轻载结论倒改为假或把环境/夹具当产品。

### 用户新要求锁60：只跑r30一次，频率下降不等逐帧分配证明

沿r29同seed/路线/私有155/Performance观察器，仅新增显式cap；新目录`build/issue695-fullrun60-fivefloor-20261107-r30-84ae775d`。两端首层PASS进第二层并过原trap，约A525.58/B515.47s因`DESKTOP_CAPTURE_FAILED A: Owned capture window obscured`（sequence75）终止，第二层PENDING、三至五层UNCOVERED；A/B capture close及帧表close均缺证，旧coverage错误保留。不猜遮挡来源、不绕保护、不重跑。owned终结failures=[]，末后实查无游戏/helper。详情见[锁60GC结果](issue695-fullrun60-gc-20261107.json)。

末刷盘A30,614行/B29,901行，cap每Late执行数各rows+1，原生纠正各3次，末态target60/vSync0。首层实际观测fps A60.041/B59.854、p50 16.574/16.577ms，第二层A59.375/B58.801（含长帧），支持上限生效但不宣称每帧精确60。两端原始startup/loading/max不能当游戏暂停。既有100血/MaskGun/A一次room Warp保留；首层A置1血倒地后救援回血、B短shield；第二层双方各置1血/原伤害倒地/救援1→100及短rescuer shield均实记，非正常难度验收。

跑前登记的首层同端等elapsed对照：各role取两run实际首层较短跨度，A220.23/B220.03s；只相邻两端nonloading，时间余量仍0.011。A r29时间前缀排196个loading端点行，保33,525帧/219.013565观测秒；其余前缀排0，各仅一个连续段。实际秒数按deltaMs之和，频率按事件/分钟，不比较整跑总数。GC事件取所有gc0正增量，不只>100，完整同层连续事件间隔保留，p50采用ceil分位而非偶数median。

|首层共同前缀|观测fps|GC事件/观测秒|次/分钟|完整间隔数/mean秒/p50秒|事件wall mean/p50 ms|
|---|---:|---|---:|---|---|
|A r29|153.073|19/219.013565|5.2052|18/11.4446/11.677|98.0129/96.273|
|A r30|60.055|9/220.198573|2.4523|8/23.5965/23.329|93.4372/92.889|
|B r29|138.958|19/220.001329|5.1818|18/11.9435/11.582|96.3723/96.096|
|B r30|59.836|11/220.002102|3.0000|10/19.2571/20.018|95.4070/95.821|

主机频率降52.89%、客机降42.11%，支持下降方向，不能写客机恰好减半。客机间隔范围2.381–25.478s；2.381s那条同端点容量411.402→427.402MiB、净used仅−3,907,584B，未为25秒假说剔除。客机首个固定3000窗确有一个25.404s间隔，但不能替代所有10个间隔。相隔帧数均值1652.94→1151.7/p50 1577→1200不是恒定，净used增长每帧均值也不同；同seed仍heap、战斗、救援/采集负载不同，frame writer本身逐帧，`UNCOVERED(产品分配主要逐帧)`。首层事件wall均值近似不变只属观察，非GC独立暂停；第二层客机GC事件均值121.736/p50 118.529ms，不能泛化“每次仍96ms”。

|r30首个3120剔120|3000帧秒数|p50/p95/p99 ms|max ms|>50/>100|gc0/1/2|
|---|---:|---|---:|---|---|
|A首层2191..5310|49.921921|16.581/20.409/22.953|92.889|3/0|2/2/2|
|B首层1595..4714|49.949929|16.581/20.604/24.837|89.179|3/0|2/2/2|
|A第二层16268..19387|50.515223|16.568/21.361/27.291|162.499|3/3|2/2/2|
|B第二层15952..19071|52.001165|16.576/23.256/31.036|936.444|7/4|2/2/2|

四窗完整，不缩分母；整native-ready段第二层A14/B17个>100，其中各12个GCpositive。A851.583/B936.444ms两条均gc0/1/2=0，邻近现役trap导航，只报时间邻近、不归产品/截图成因。频率下降不等长帧消失。`OBSERVED(锁60首层GC频率下降、事件wall近似不变)`；稳定151重载复现、live set/GC暂停主因、M2/M4仍缺证，无WINDOW/same-tick配对。

### 日志候选：格式化分配与同步写入分别缺因果证据

只核当前`c5473931`/只读main `fc65c586`及当日r21/r29/r30已落盘输入，没有新native或产品变更。`tests/RealPlayProbe.cs:616`每次Late把时间/数值ToString并拼成帧表行，`frame-times.tsv`用缓冲StreamWriter，约每秒heartbeat Flush；“缓冲写”不消除每帧格式化的托管垃圾。`tests/RealPlayProbe.cs:207`的realplay日志另为AutoFlush=true，`Log:884`直接在调用线程WriteLine。`Check:1033`无论成功失败都打印，FullRun的3秒pedestal/sharing稳定性循环逐帧继续Check/Log（`tests/RealPlayFullRun.cs:447`、`tests/RealPlayFullRunCoop.cs:763`），不是只在状态变化时记录。

既定客机首层220.03s文字日志前缀，按其自身FLOOR ready+0.011至ready+elapsed−0.011统计`realplay.log`有时间前缀的行：r29 **9,626行（43.75行/s），CHECK8,362**；r30 **4,417行（20.07行/s），CHECK3,229**。此文字计数不筛loading、不按frame配因果；客机该前缀实际loading排0，但不能推广主机。同期基础帧表行30,571→13,164。锁60减少了量具调用与成功日志，故GC下降既可能包含产品帧相关负载，也可能包含测试日志/量具，不能只归产品。

两种候选不能合并：①格式化/临时字符串累计分配触发GC，暂停可落在其它函数；②同步WriteLine/Flush阻塞当前线程。已有r21客机80.918ms区间中，恢复量具writer段74.4454ms/三代GC各1，证明writer区间确遇长耗时/GC，**不证明74ms全是文件I/O、也不证明量具触发了该GC**。r22只关恢复量具仍90.063ms，保留基础frame writer/其它日志，不能据此证伪“所有日志”成因；r29/r30恢复/phase虽关，同样没有去掉基础写表/FullRun日志。

产品`src/EtgMultiplayerMod.cs:1533`的LogBoth先LogInfo再写自开AutoFlush文件，周期诊断和事件调用均可能有格式化/同步sink成本；未测BepInEx其它sink成本。AutoFlush只证明刷新到下层stream，不是每行强制物理磁盘持久化。151自己的产品日志也有这一路，但151没有本会话新Probe，不能把r21 writer直接当玩家151原因。相反，151的ALLOC-SPIKE文本只在退出/卸载统一dump（`src/EtgMultiplayerAllocRecorder.cs:529`），这些末尾文本的写入不能造成它们描述的更早暂停；采样器其它开销仍未因此排除。Probe FRAME-SPIKE也在已有frameMs取样后才打印，不倒因为本区间的起因，先前日志及累计分配仍可能影响后续区间。

结论只`OBSERVED(存在日志/量具污染路径)`，`UNCOVERED(日志对151/r29/r30卡顿的贡献及是否主因、格式化申请份额、独立writer/flush耗时)`；原保存写盘假说继续不追。更有区分力的后续是**同60fps/同负载，仅改变测试日志格式化/输出；检查条件和异常照常执行，必要frame/GC数值先存预分配内存，窗后导出**。只在末端吞日志仍可能保留调用方字符串分配，不能冒称“日志分配已关”。该对照尚未实施，本轮不改测试/产品、不启动、不新增验收、未用WINDOW/N/T不适用。

### pre方向：单窗九成成立，完整内段主导；不是实际分配闭合账

本次候选基线为自有HEAD`1d8a7a4f`、只读`origin/main=fc65c586`，两树src无diff。仅核用户明确151日志、当日r29/r30产品日志和当前源码；不重新跑已结束的FullRun，不把不同负载/帧率当版本因果对照。

151客机原始行13035：`t=1217.0 win=10.0s frames=1198 modKB/f=36.8 preKB/f=33.2 midKB/f=3.2 tailKB/f=0.4 gc=0 negFrames=0`。它位于第二层，`pre/mod=90.22%`，数值**没有被推翻**，但来源是一个窗口，不是全局均值或Boss密弹幕场景锚点。其`pre+mid+tail`恰好与mod同为36.8，只是这条打印值相等。

复用`tools/analyze_play_stutter.py`的`parse_log/summarize/interior_rows`。完整内段仍沿既有每层ready后剔至少120帧、前后报告边界都落内段的口径；以各ALLOC行的`frames`加权，分母不是FRAME-STATS累计帧，也不平均报告均值。

|客机产品ALLOC-ATTR范围|报告窗/覆盖帧|mod KiB/f|pre KiB/f|mid KiB/f|tail KiB/f|pre/mod|
|---|---|---:|---:|---:|---:|---:|
|151全文件，含启动/非客机角色|438/547508|24.6543|20.7339|3.0258|0.8956|84.10%|
|151仅报告时role=client|407/471014|28.1721|24.0431|3.2033|0.9284|85.34%|
|151六层完整内段|362/398532|29.9744|25.9918|3.0410|0.9462|86.71%|
|r29首层完整内段，未锁帧|17/22345|26.4980|20.5300|4.7692|1.2175|77.48%|
|r30首层完整内段，锁60|19/11372|32.8464|23.6517|6.3593|2.8142|72.01%|

151主机同法为371窗/218471帧，mod50.5988、pre25.6300、mid23.0403、tail1.9448KiB/f，pre/mod50.65%。主机没有`FLOOR-TRANSITION`也不影响既有parser：`FLOOR-NATIVE-STAGE ... status=created`建楼层、`PROFILE load end`补ready，六层均有完整内段；这不是新增或替换旧筛选口径。r29/r30两端都只闭合首层，第二层尾段没有混入此表。

**OBSERVED**：pre在151客机完整内段及r29/r30客机首层仍是最大的正净堆差内段，值得保留为待定位方向。**UNCOVERED(实际申请字节/调用点、版本因果、稳定九成)**：字段不是实际allocation，场景/帧率/堆规模/覆盖不同，不能用72%推翻151单窗90%，也不能外推全程九成。

源码边界核验：

- `src/EtgMultiplayerMod.cs:1717`的`AllocFrameBegin`在内部最后读取A，`:1797`的`AllocMarkSession`读取B；pre是B−A，横跨window、net、session，且Update中还有若干调用在A之前。不能把mod称为全部插件回调或整个Update的申请量。
- 未包围的7次调用确为`EnforceWindowArrangement`、`TickKeyConflictNotice`、`TickGodMode`、`TickSteamSocketsFlow`、收包前`ProcessTransportRecovery`、`PumpReceive`、收包后`ProcessTransportRecovery`。窗口调用在window相位，其余在net相位；`src/EtgMultiplayerTickSections.cs:379`的residual仅为session+tail聚合时间减这两条链的slot时间。**证伪：这7次调用全落现有residual。**既有tail恢复slot也不是收包前后那两次调用。
- pre还包含`TickContentPrewarm`、预算/Profiler操作、条件UI/邀请调用、slot之间的语句和标记；补7槽不自动闭合pre。现有14个session槽保留其含义，不能把window/net数据塞入session/tail统计或改旧时间residual分母。
- `src/EtgMultiplayerAllocAttribution.cs:113`读`GC.GetTotalMemory(false)`，`AllocFrameEnd:203`及`:235`分别对mod/pre/mid/tail负值截零。只有未截零的相邻净差能相加；截零分段之和不保证等于mod，旧`negFrames`也没有分别统计pre/mid/tail负值。它们不是累计申请字节或可达live set。

对最小量具建议的判断：复用Begin/End能够补**调用区间净used信号**，不必新造帧量具，但不按“加两次堆读再标alloc”直接当真实分配账。4KiB粒度沿用现有源码注释/用户线索，本轮未独立核runtime collector或跨槽量化机制；按10秒汇总有助降噪，不保证消除量化、期间GC回收和其它线程影响。逐调用负值截零会改变细分与大段的可加关系，负值次数应单计，若要核算残差还需保留有符号净和。函数平均成本用入口calls分母，帧均摊份额另用frames，方法内部节流后的真实工作次数不能冒充入口calls。现有TICKS明细总预算400行，用完只留汇总；仅在明细接字段会错过后续Boss，不等全局持续热点记录。新增前置槽的分段和日志成本需单列，不借此扩完整M2或增加产品防护。

GC次数/完整相邻间隔适合作为分配候选的后续观察，但安静房与Boss负载不是同条件改前/改后；新增采样/输出也会改变观察器负载。**“改分配只改变频率、每次暂停必然不变”不成立为普遍判据**：保持live set/对象图等不变时才有这个条件性预期，生命周期/堆布局等变化也可能改变单次成本。当前约95–96ms只是r29/r30首层事件wall观察，不是独立GC暂停。帧时仍需记录，以区分非GC长帧和负载变化，不能仅凭GC次数接受产品修复。

本轮选择仅核验/记录，不新增Begin/End堆读、不补slot、不启动安静/Boss窗。方向没有因全局非90%而丢弃；后续若执行，作为默认关闭、无额外逐帧文本的净堆热点定位，保留原槽/相位含义，并先登记同60fps、各自连续3120剔120取3000和可验证的Boss/产品复制体负载。未具备密弹幕锚点就保留`UNCOVERED`，不把已有普通三具轻载冒充Boss。未用WINDOW/same-tick配对，N/T不适用；M2/M4仍未验。

### 用户随后要求埋点实跑：安静与Boss各一有效窗

本次在自有`a1d47f06`之上只改量具/测试；跑前main`fc65c586`、协议155，正式151插件不动。`ETGM_TICK_ALLOC=1`才在既有Begin/End各读一次`GetTotalMemory(false)`，热路径不拼字符串，预分配数组记positive/signed/negCalls，另记堆读bracket耗时/reads与实际调用帧数。原35槽的session/tail时间worst/share/residual分母不变，新增35..41七前置槽单独`pre:`；它们并入净堆热点，但不塞旧时间相位。窗口仍10秒、明细沿现有预算，跑前明确`ETGM_TICK_DETAIL_LINES=4000`以覆盖Boss；只选完全落入保留3000帧内的四个整窗，不跨端same-tick/WINDOW配对。

`netPosKB/call`用入口calls，`netPosKB/f`/`netKB/f`用实际有测量的`heapFrames`，包含方法内部节流/提前返回；`netWorst`按共同实际帧分母的正净和排序，**不是最贵单次调用**。r31最初候选仍用非loading `profileFrames`，故含loading窗不用于/f；所选4窗都无loading且n=frames=last−first+1。r32/r33候选修为独立heapFrames；启动含加载时与profileFrames不同正是分母区分，不倒改旧窗。探针bracket约2.2–2.4μs/f，不是全部量具/字符串/sink开销；旧帧表/heartbeat/产品同步日志仍在，未宣称测量无污染。

- **r31安静RECORDED**：`build/issue695-pre-idle-20261107-r31-84ae775d`，各端原生Pilot/首层入口/初血3/960×540/原生相机/60fps/vSync0/UDP，同旧固定合同。A7318..10437、B5548..8667，各连续3120后剔120取3000、loading0；owned终结failures=[]。
- **r32真实FAIL**：`build/issue695-pre-boss-20261107-r32-84ae775d`，第1张首层ready截图被`Owned capture window obscured`保护拒绝，尚未选Boss/起窗。没关截图/绕保护/动他人窗口；两端owned终结无failure。它不是Boss非复现结论。
- **r33另登记副屏环境窗RECORDED**：`build/issue695-pre-boss-secondary-20261108-r33-84ae775d`。只读发现主屏全屏矩形覆盖后采用现役默认副屏，不移动其它应用、不改保护、不洗r32。自然首层逐房行走、原枪89清路，走产品meeting，正常产品boarding和intro后真实GatlingGullRoom05；A原生BossAI1、B产品复制体AI0。只Boss测试侧加97Health至100保伤害/碰撞，窗内不补血/不开火，仅既有走位和原生roll；不是正常难度或全流程。

r33 A11096..14215、B10501..13620，各3120剔120取3000，loading0、sameRoom/角色/session/input有效；bossAlive恒1，A nativeBossAI恒1/B恒0，死亡/ghost0。窗内A95→92.5、B95.5→92，血量没有上升，真伤害保留。product projectileStates范围0..31、非零1922/1921帧，只是映射计数，不等像素密度或151密弹幕等价。窗前/后图已看到真实Boss/复制体与子弹，但不宣称逐帧像素或高密度稳定复现。

|3000帧角色/工况|mean/p50 ms|p95/p99 ms|max ms|>50/>100|gc0/1/2|完整GC间隔秒|
|---|---|---|---:|---|---|---|
|A安静|16.591867/16.593|18.768/20.922|103.100|1/1|1/1/1|无第二事件|
|B安静|16.584544/16.573|18.007/24.333|80.419|1/0|1/1/1|无第二事件|
|A Boss|16.618780/16.591|20.083/21.806|100.485|2/1|2/2/2|34.915（仅1个）|
|B Boss|16.626890/16.577|21.340/25.221|95.939|2/0|2/2/2|33.388（仅1个）|

安静容量A459.289/B411.363MiB；Boss A427.332/B411.402MiB。Boss B两个GC事件frame10802/12811，wall95.939/90.828ms、净used−97,918,976/−97,001,472B；不能称独立GC暂停。相比151样本容量557MiB/末端used438–461MiB，当前客机仍低，不能据>100=0推翻真实投诉。

|整10s窗帧加权净used正部KiB/f|A安静（2412帧）|B安静（2413）|A Boss（2412）|B Boss（2412）|
|---|---:|---:|---:|---:|
|pre7+session14槽和（非闭合pre账）|26.9768|22.0156|20.6197|26.3447|
|TickSession|18.8356|19.0850|16.1989|17.3614|
|PumpReceive|1.0248|1.4073|3.4424|7.0247|
|TickClientRecovery|0|0.5555|0|1.1210|
|TickGroundLootSweep|6.1328|0|0.0829|0|
|TickSend|0.4744|0.5103|0.5588|0.5556|
|前置7槽和|1.1507|1.5849|3.5453|7.1457|

两端四窗netWorst均TickSession。B安静TickSession占pre21正和86.69%，Boss65.90%；PumpReceive Boss26.66%。B两工况各有一次TickSession负调用，signed均摊−30.3938/−21.9189KiB/f，正部与有符号和不同，不把负值删除当零GC。负调用只有10秒窗口归属，不拿slot max硬配单帧GC；A无slot负值不代表GC没发生。**OBSERVED：pre内最大正净差槽是TickSession，不是前置收包泵；Boss收包贡献上升。UNCOVERED：实际申请栈/细子方法份额、暂停主因、频率因果、M2闭合账和产品改善。**

该轮静态候选：TickSession首先`LogFloorFingerprint`，后者每帧在“layout未变/日志上限”早退**之前**调用`CheckpointLayoutHash`。`src/EtgMultiplayerHostCheckpointState.cs:489`每次建room字符串List、排序、ToArray、Join及UTF8字节数组。r31/r33当时没有独立子方法份额，不倒填；后续r35/r36定向结果见下一节，仍未改缓存/算法或扩整M2。

明细与可复算结果见[pre轻量JSON](issue695-pre-tick-summary-20261108.json)；完整逐帧表/10秒slot文本/截图仅本地。14个pair分析用例、37默认/12堆桩检查及11个旧变异点名拒绝，pair18/20、passive24/20、precompiled9和私有产品397/18/63及Probe141/19/0均实际通过。独立复算确认两窗全帧/热点/负值与Boss负载；静态审查的range-before-heap、phase1 boarding、heapFrames与非loading差异误报已由实际调用链/所选整窗反证，不扩防护或重跑已结束窗。M2/M4不勾，仍2/4（本轮+0），未用WINDOW，N/T不适用。

收尾fetch`origin/main=13ebb234`，新增仅他票文档，产品src与跑前main无diff；不合并/main推送。最终Product/Probe仍397源/18引用/63资源及141源/19引用/0资源，编译0错，未把窗前writer Dispose的收尾候选当已原生重跑。自有分支正常推送与main检查点区分，PR保持开放。

## 布局指纹定向量（2026-11-08）

用户给出的18KiB候选先量后判，不依据目测选择优化。自有HEAD`f01fafc4`、跑前main`eacbcac3`（最新仅他票文档），协议155私有Product397源/18引用/63PNG和Probe141/19/0资源编译0错。正式151不动，未合并/部署/发行；CheckpointLayoutHash源从151到本票HEAD无diff，但155窗不当151性能因果对照。

`ETGM_TICK_ALLOC=1`复用Begin/End增加`nested:CheckpointLayoutHash`，仅包住LogFloorFingerprint里原有hash调用，不包括checkpoint其它调用者。嵌套Begin把heapStart放局部out变量，父TickSession起点保留；新第43槽不参与42顶槽的正/有符号总账、preTicks、netWorst或原35槽时间份额。汇总`heapCalls`仍是顶槽入口，另报`nestedCalls`；`heapReads`/probe成本包含全部真实堆读。子槽与父槽是包含关系，绝不相加，不按差值声称闭合实际申请账。10秒汇总、按实际heapFrames均摊、calls入口分母、负值不抵正部且保signed/negCalls；无新逐帧文本。分析器仍接受旧42槽证据，新nested另列。

跑前#695评论登记r35/r36，沿现役副屏、60fps/vSync0、960×540、原生相机、Pilot、UDP、各自连续窗，3120剔120取3000；不做same-tick/WINDOW配对，N/T不适用。r35安静入口3血、起止不变；r36自然原枪89清路、产品meeting/boarding后GatlingGullRoom05，仅既有Boss测试加97Health至100延长存活，保伤害/碰撞，窗内不开火/不补血、不强杀/强开门。原生AI与客机产品复制体分别alive1、AI1/0恒，loading/死亡/ghost/invalid均0；弹state最大38/非零1793帧只代表映射计数，不代表逐帧密度或151等价。起止A92→85、B95→93.5。

|新窗/端|完整3120范围|所选整TICKS帧/calls|父TickSession正KiB/f|hash正KiB/f|hash/父正部|hash signed KiB/f / negCalls|
|---|---|---:|---:|---:|---:|---:|
|r35 A|2135..5254|2412 / 2412|19.179385|19.106396|99.6194%|19.106396 / 0|
|r35 B|1584..4703|2412 / 2412|18.877305|18.832558|99.7630%|18.832558 / 0|
|r36 A|12297..15416|2412 / 2412|16.011365|15.955109|99.6487%|15.955109 / 0|
|r36 B|11721..14840|2404 / 2404|17.232937|17.202956|99.8260%|−21.688725 / 1|

每端仅四个完整10秒窗完全落入保留3000范围；4KiB台阶读数按整窗再帧加权，不把单次0字节当零申请。r36 B负调用归12437..13036整窗，父signed−21.658744/negative1，hash该窗正14.153、signed−141.673KiB/f；没有独立GC起止，不把槽max或窗口归属硬配单帧暂停。hash占pre21正和B安静86.469%、Boss66.211%，这里pre21仍不是全部pre闭合账。

全3000帧：r35 A/B max95.155/86.330ms、>100均0、三代各1GC，均无可算相邻间隔；r36 A max94.758、>50/>100=1/0、GC1，B max87.869、>50/>100=3/0、GC2、唯一间隔33.686s。客机capacity均411.152MiB，低于151样本557.2MiB；没有改变产品分配，不能称GC频率改善，更不能称暂停长度已解释。堆读bracket A/B约2.18–2.50μs/f，是部分探针成本而非全部观察器/日志成本。

**OBSERVED：这条线索在当前两种负载站得住，当前TickSession正净堆差近乎全部在布局hash里。UNCOVERED：实际申请栈、可达live set、GC独立暂停、151代表性复现及单点修复后的频率/行为回归。** 不改保存/线程/缓存/同步或日志开关，M2/M4不勾。

“哈希一层只变一次”不能作现有函数不变式：r35 B先`floor=1 foyer=1 rooms=4 layout=B3415992`，后仍`floor=1 foyer=0 rooms=23 layout=F0596608`；r36同样发生。它证伪的是**简单按层号缓存能保持当前观测语义**，不是证伪就绪稳定层“通常不变”。旧函数允许同层最多8次变化输出；`LocalLayoutHash`已有generation+epoch/NativeFloorReady缓存用于楼层屏障，与当前动态日志用途不同。hash还用于恢复比较/检查点布局，数字改算法不能未经兼容核验直接替换；层号+房间数能否覆盖同数重布局、运行期原生新增房间等仍缺证。当前稳定窗只看到一个地牢hash，不据此推全局不变或加防御结构。

轻量结果见[布局hash JSON](issue695-layout-hash-summary-20261108.json)。37默认/17净堆桩检查、11变异点名拒绝、15个分析用例、pair18/20、passive24/20、precompiled9均实际通过；编译/离线不代原生性能验收。两run均RECORDED、trace/table正常close、owned终结failure0；原始帧/load/slot/边界与截图仅本地。独立raw复算确认四端hash/parent/正负窗、3000帧p99/max/GC/容量/生命；另行静态核验确认缓存语义不能盲复用。实现、命令执行和独立只读复核分开记录。

## 首层固定测量合同

独占目录 `build/issue695-pair-floor1-20261107-r20-84ae775d`，后续r21/r22均另建目录；每轮启动前实查无他人EtG，只管理当轮A/B与采集helper。曾遇他票游戏时只读命令行核归属，等其自然退出，未控制或读取其游戏日志。

- A正常产品autohost、B实际UDP loopback连接；不是Steam P2P。原生菜单选 `PlayerRogue`（实际identity=Pilot），双方正常走前厅入口，由产品集合/楼层交易进入首层；不Warp、强门、spawn原生AI、改血、免伤、减弹幕/特效/同步频率。
- 首层真实sessionStarted、NativeFloorReady及各端floor1成立，截图完成/drain后双端Barrier；测量边界重新设置60fps/vSync0。此前Awake的vSync0确被原生改成1，不能仅凭启动配置宣称目标生效。
- 固定 `tt_castle` / `Gungeon Entrance`，玩家 `(174.5,21,21.5)`、原生相机 `(175.25,21.625,-10)`、size=8.4375、health=3、960×540、默认D3D；两端起止实际JSON一致。边界快照不证明逐帧全部属性不变；原生静止无输入、无场景驱动及各端无loading提供限定场景证据。
- 每端记录连续3120帧，排除前120后取3000，不选Top20、不补帧、不缩分母。mean算术平均，p50/p95/p99为排序第ceil(q*n)项；严格>50、>100。每端实际first/last与表行逐一绑定。
- `frame-times.tsv`用相邻probe Late入口ticks；恢复表用稍后的相邻recovery Late mark。两表同frame不等于同一时钟区间，小差值来自边界不同，不是3000/3120导致。归因必须使用真实ticks，不能硬拼标签。
- r20 recovery开启、phase关闭；r21 recovery和phase开启；r22只关recovery，保持phase和同一bundle/场景/帧率/帧数。r21/r22为独立启动的观察器配置对照，不是同进程配对因果试验，不能归为产品改善。

## 已取得的静止基线

以下统一来自 `tools/analyze_frame_timing_pair.py` 对实际 `frame-times.tsv` 的3000帧复算；与recovery表的小差值不混用。三代GC分别报告，不相加；heap是有符号净used变化，不是申请字节。

|窗口/角色|mean ms|p50|p95|p99|max|>50/>100|gc0/1/2|
|---|---:|---:|---:|---:|---:|---|---|
|r20 主机A|16.587542|16.592|19.073|21.010|91.607|1/0|1/1/1|
|r20 客机B|16.591020|16.580|18.018|24.177|90.332|1/0|1/1/1|
|r21 主机A|16.587363|16.574|19.130|20.899|90.191|1/0|1/1/1|
|r21 客机B|16.596298|16.579|18.094|24.381|80.910|1/0|1/1/1|
|r22 主机A|16.605957|16.570|19.242|21.009|77.338|2/0|2/2/2|
|r22 客机B|16.589279|16.575|18.088|24.377|90.063|1/0|1/1/1|

r20 A实际7425..10544、B5386..8505，各3120完整行、loading0；A净heap +42,881,024B、B +19,607,552B，容量各自不变。仅r20的局部长帧A8378净heap -125,902,848B、B6869 -120,668,160B且三代各1，均为frame-times相邻行差；recovery边界的B值另为-120,672,256B，不混用。这只支持同区间GC/回收，不证明谁制造了累计分配。r20/r21的recovery closed、dropped/offThread/activeSpan均0；r21/r22 phase closed、4patch/0failed、drop0。每轮拥有者终结无failure。

## 长帧归因到了哪里

1. **恢复保存候选未解释长帧**：r20 B在3000帧内TickClientRecovery入口3000，Persist/Capture/Encode各97；Capture mean3.7682ms、Persist3.8093ms；Write/Pack=0（变化比较成功no-op不等写盘）。90ms长帧恢复根span只有约0.0004ms，无Persist/Capture/write。局部捕获仍约每0.5s发生，当前只是成本观察，不据此猜缓存、线程或降低保存频率。
2. **量具写表区间实测遇GC**：r21 B frame6498的recovery wall80.918ms，前一Late observer writer区间74.4454ms，gc0/1/2各1，observer区间净heap -120,692,736B；恢复根span0.0003ms、没有保存子调用。phase同窗probeLate74.513ms、mod1.193ms。`RealPlayRecoveryTrace.MarkLate/DrainSpans`拼接字符串写表有实际观察成本，writer区间不是全部Harmony成本，不能把扣observer后的帧时间当产品改善。
3. **关量具不消除长帧**：r22 B仍90.063ms，phase modUpdate74.395ms、probeLate0.059ms；frame-times该帧三代GC各1/净heap -121,692,160B。phase旧GC列在该行是0，说明其GC端点语义不足，不能用它否掉frame-times真实回收。A两长帧则落在render/present及其它区间。结论仅 `OBSERVED(GC长帧可落不同执行段)`，产品具体分配调用点仍 `UNCOVERED`，不宣布ENV是主因。
4. **完整堆账缺口保持**：phase只有Late单点heap和插件Update差，缺完整Update/Late/render的heap/三代锚点。旧FrameLedger只覆盖插件Update后至Late的部分账，含Time.unscaledTime/realtime/Stopwatch混时钟排序、负值截零与字段错位，不能直接接入冒充闭合。本轮不修无关旧ledger，不新增第三套重型量具。

## 入口修正与旧失败

此前tests/tool的FrameTimingPair/lightRecording、预编译输入和扁平收据保留；本轮只加入opt-in`PairScenario=Combat`与数值load缓冲/分析，默认Idle不变。碰撞导航仍复用已有FullRun真实像素；不调用会Warp的`WalkCombatRoom/CombatWalkStuckEscape`，直接调用`CombatMoveTo`。独立审查最初将Warp误归到Arm+Move已按实际caller反证撤回。phase/recovery默认关，战斗窗均关，不修无关旧ledger。

|窗口|原结论（保留）|有限原因|
|---|---|---|
|r15|FAIL，入口60s超时，无固定窗口|漏挂碰撞，A卡前厅NPC旁|
|r16|FAIL，入口60s超时，无固定窗口|简易障碍AABB把整片Facewalls禁行|
|r17|FAIL，入口60s超时，无固定窗口|未经证明的y26直线走位反复回退，不沿用|
|r18|FAIL，入口60s超时，无固定窗口|只排墙AABB仍被真实墙角困住|
|r19|FAIL；已进首层/各3120行|JsonUtility未输出嵌套start/end；runner真实拒绝，不补造状态|
|r20/r21/r22|RECORDED，非产品PASS|完整固定窗；原生/观察器/独立启动边界如上|

r10/r11单B烟测FAIL、r12全nonclient启动黑屏RECORDED，以及前轮151/S0/构建阻塞原结论均保留在不可变Git `005efe09:docs/current/issue695-client-stutter-20261107.md`；此页替换为当前摘要，不改旧证据、不复制另一套历史。151脱敏结果仍见 `issue695-real151-summary.json`，仅来源于用户指定今日日志，不能代155同场景数据。

## 验证与复算

- pre补充：复用现有parser只读复算151单窗/全文件/报告角色/完整内段及r29/r30首层ALLOC，12个既有日志分析用例通过；独立复核数值/边界成立，4KiB/runtime身份措辞已收紧为未独立确认。仅更新文档，不运行含旧哈希流程的tick测试、不编译、不启动游戏。数值和边界核验不代分配归因或产品验收。
- 本轮：pair实际AST17/静态18、passive24/20、预编译输入9、builder23静态/10PlanOnly及输入控制；Python pair12、15112、recovery17通过。私有Probe r24/r25/r26均141源/19引用/0资源、exit0/0错误/160警告，r26源码原生跑r26–r28；编译不是产品PASS。
- FullRun r29：预编译WindowLayout统一接线/回归9用例和pair17/18通过，指定builder PlanOnly141/19/0；新FullRun分析4合成用例及真实`python -I -B -X utf8 tools/analyze_fullrun_frame_timing.py`复算成功。旧CLI import失败已就地去掉跨脚本import并重验，独立审查的过期CLI/A2短窗/粗首窗误报已按现源与落盘结果纠正。
- r30：cap实际AST7/静态6，pair17/18、passive24/20、precompiled9、builder23/10、Python pair12/FullRun8通过；旧passive静态断言未跟上上一轮WindowLayout统一分支，修测试断言后重验，不改runner行为。指定builder私有Probe完整141/19/0、0错/160警告，scratch实际清；真实r29 all-GC及r30 `--reference` CLI通过。独立cap审查核默认/显式分流和Late时序；设置执行不代实际帧率，统计/原生执行分开。
- r30独立复算核首层前缀/全部GC/相邻间隔/四个3000窗/fixture/截图失败与轻量JSON一致；本地抄值中A2三代总计和A非GC长帧frame/t已按实际表纠正后重验，未把已纠正误抄当产品缺陷。数值自洽不证明逐帧分配或产品PASS。
- 独立复算151角色分母/堆字段、r25–r28完整帧/load/死亡与分位，确认仅B两窗负载OBSERVED，整pair缺证。无WINDOW，N/T不适用；未控制他人进程，全部新窗owned finalization failures=[]。

- 最终r23：pair16项实际AST+13源码契约、passive24+20、预编译输入9、builder23静态+10 PlanOnly/输入控制；8个新固定窗合成测试、17个恢复分析与9个151分析用例通过。缺产品输入负例的FAIL是被测拒绝，不是成功编译。
- 仅指定 `tools/build_review_candidate.ps1` 做PlanOnly→Probe完整私有编译：141源/19引用/0资源，exit0/0错/160警告，EXITED/drained、scratch DELETED。最终r23直接绑定已有碰撞回调无多余wrapper；静态语义一致，但没有重跑原生。
- 独立审查核r20完整role/场景/帧表，准许仅M1；核r21 phase时序与完整3120行、r21/r22实际观察器配置。曾误报单窗口/尺寸/帧分母、基于中途未完成快照的结论已撤回，不作为产品缺陷或验收。独立静态不代替实际测量，量具开关与不同时间启动不能混为因果改善。
- 轻量可复算结果见 `issue695-pair-recording-20261107.json`，原始帧/span/phase/截图仅本地。新分析器对实际r20/r21/r22均OBSERVED；r15–r19缺正常收据仍拒绝。

```powershell
python -I -B -X utf8 tools/analyze_frame_timing_pair.py '<本轮完整pair目录>' --output '<新轻量结果.json>'
python -I -B -X utf8 tools/analyze_recovery_trace.py '<实际B目录>' --client-state client --start-frame <firstFrame> --end-frame <lastFrame> --warmup 120 --frames 3000 --output '<新恢复结果.json>'
```

## 清理与下一步

布局hash新r35/r36：绝对路径/祖先及目录树重解析/launch归属/无活跃消费者/RECORDED与owned终结实际只读核完，产品log已实际复制到各端`product-logs/`，原帧/load/边界/截图/分析保留。仅这两个新run的inputs/BepInEx/test-save/helper删除命令在CreateProcess前被策略拒绝，未执行；本轮新TEMP离线桩编译输入/候选副本的另一组删除亦被拒，**BLOCKED(cleanup-policy)**，不重试/换工具/移走绕删。新Product/Probe/bundle保为活跃候选与可重现输入，builder自己的compile scratch实际DELETED；不声称其它运行副本已清。不触碰旧拒绝目标、正式插件/资源/个人档/config/local/.codegraph。

pre实跑新产物：已实际核r31/r32/r33绝对目录、祖先/树无重解析、launch归属、无活跃消费者、owned终结无failure；各端产品log实际复制到本run的`product-logs/`，保帧/load/边界/截图/分析，分析器优先读该证据目录。删除这三run的新inputs/runtime/save副本/Player.log/helper命令在CreateProcess前被策略拒绝，未执行删除；对本轮新TEMP测试/退役bundle的另一组清理同样被拒绝，**BLOCKED(cleanup-policy)**，无重试/换工具。未触碰旧拒绝目标、正式插件/资源/个人档/config/local/.codegraph；r31/r32产品候选及r32c活跃Probe保继续定位输入，builder本轮自己的scratch实际清完。最终源码只补注释与Boss-route writer窗前Dispose，重新编译但未为这一收尾再跑native，实机对应r32c。

旧r15–r29等拒绝对象没有重试或换方式。r30先只读核新目录绝对路径/祖先/重解析/owned标记/活跃消费者/依赖/终结，实际每端保5份测试源及最小负载摘录；仅新runtime inputs/BepInEx/test-save/Player.log/helper删除命令仍在CreateProcess前被拒，其内检查/删除均未执行，**BLOCKED(cleanup-policy)**，无重试/换工具。新测试产物与运行副本暂留，保155/r30 active/r26对照输入和r29/r30原帧/边界/捕获/失败/终结/分析。指定builder已实际清自己的compile scratch，不声称其它删除完成。未触碰正式插件/资源/个人存档配置/local/.codegraph。

最新原生GC及heap内容详见[专题](issue695-native-gc-20261108.md)：M2已按净used/显式残差收口、3/4（本轮+1）；完整engine/actualallocated/live/碎片占比、独立STW、客机独有原因和M4仍缺证。r49有限Boss无>100不代表151大堆；r51子集排行不选堆策略。旧r29/r30/r32失败与三至五层缺证不改成功，不自动重跑，不改保存/线程/缓存/同步/可见内容。原卡顿修复未完成，PR开放。

2026-11-08 r100/r101只产品变量的首层Combat窗补实际实例锚：客机getter98次全None且m_instance0→0，96条非GC>25尾按同端绝对QPC全部含getter。#713改后Inventory4.021699→0.086512ms（−97.85%），Persist7.608337→3.654467ms；仍有约3.52ms未细分self，未hook写盘不能补零。客机p99 28.507→24.466、非GC尾96→17，GC仍1→1/collector76.159→77.522ms。三敌/产品复制体有效，初100血是诊断不是正常难度，scene/QuickRestart/完整视听回归仍缺。#695仍3/4（本轮+0），大暂停/整个Goal未完成；实际Mono无两建议接口导出、未归属堆不是碎片。详细口径、端点与清理BLOCKED见现有专题。
