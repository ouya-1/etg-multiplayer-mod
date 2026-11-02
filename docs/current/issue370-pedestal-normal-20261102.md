# #370 基座拟态普通枪击终局

更新：2026-11-02。#370仍为 **5/11（本轮 +0）**；本专题只承接#154基座拟态的正常死亡子范围，不替代合法零号专项或整个总票。

## 基线与原判据

- 开场本地与origin/main均为`9bcf77ad`，产品源码检查点`c657728c`及其有限验收保留；已读实时开放票、里程碑、五张优先总票与#154的全部正文/评论。
- #154主体为`796a7ed4ad804984859088fc91672c7f`（PedestalMimic）。根身体0x10不代子物体：独立shadow子动画/两个death debris launcher仍按clip一致、帧差≤2、30帧或500ms判；SpawnShardsOnDeath两簇数量为`(3,5)+(2,3)=[5,8]`。
- 原数量卡为`build/goal-20261030/370-shard-cards.json`；子节点数据为`tests/fixtures/enemy-roster/child-inventory-369.json`。它们仍是输入，不因结束本轮清理而删。

## 限定实现

只改测试，不改src、协议、正式插件、资源或存档配置：

1. `tests/RealPlayEnemyRoster.cs`：新增名单`shoot`模式，入口按条目存bool；普通路径驻留后先只读绑定同具wire id，再复用既有CombatTick走路、瞄准、原生扳机，最长30秒。只以该具IsDead/OnPreDeath判死，不把对象消失当死；无正常死亡抛异常，由现役协程栈进入FAIL，不用强杀/擦除兜底。
2. `tests/fixtures/enemy-roster/roster-370-pedestal-normal.tsv`：只列基座拟态，`dwell=6;shoot;death=debris;root;attach`。现役楼层夹具先装备原生Mask_Gun338；诊断血量100，普通模式跳过持续补血与强杀清场，原伤害/碰撞保留。默认旧名单路径不回头删除。
3. `tests/test_enemy_roster_shoot.ps1`：把真实终局分支和现役RealPlayProbe协程栈切入CLR，检查无死失败/真实死亡完成两个控制。日志和父协程为显式形状桩，不模拟Unity计时、HealthHaver、扳机、碰撞或死亡副作用；不能代原生验收。

候选在`.claude/worktrees/agent-a159ce8bafbf52056`，基于`9bcf77ad`，完整三交付路径已冻结。独立静态核验confirmed限定普通路径、一次解析与终局异常传播，并实读CLR两个控制日志；其余编译/回归只核checker回执，未重复审全部原stdout。三路径随后干净应用到功能分支，暂存安全检查通过，明确路径提交为`2c3ae1c2`。产品src未改变。下述原生窗使用该实际commit，未替换正式插件；正常Git同步另核。

## 已结束检查（不改旧结果）

| 候选 | 真实执行 | 独立静态结论与边界 |
|---|---|---|
| r1 | 固定10门均exit0：整插件385源/18引用/63资源，probe138源/155警告/0错误，noclip52、capture63/0、wire80 | 两处refuted：无死只yield break会恢复父协程写PASS；shoot解析两次。不接纳原候选，不把离线绿当原生通过 |
| r2 | 两点最小修正后11门10过/1失败；新终局测试在切片前抛异常，CLR控制0执行 | 独立confirmed：正则结构12/16空格与实际16/20不符；只修新测试匹配，不归产品 |
| r3 | 缩进修正后仍10过/1失败；生成C#的Stack<T>报CS0308，CLR控制0执行 | 编译失败原样保留；未以方向性using诊断当定论 |

原始准确命令、每项exit和日志、各候选staged diff见`.claude/goal-20261102-d4/checks/offline-r1`至`offline-r4`。r4仅给新测试csc补显式System.dll引用后，固定11门实际全exit0；终局控制实际`NO-NATURAL-DEATH=FAIL/progressionPassed=False`、`NATURAL-DEATH=PASS/True`，2检查0失败。此前两个控制0执行的失败不改写。独立静态接纳仅confirmed上节限定路径与CLR证据；这些都只是CLR/CompileOnly，不记原生或整票通过。

作者流程偏差单列：初始编辑实际47工具调用超过20额度；两点修正实际8调用超过5额度。checker另建了未批准的`offline-r3/_diag`并尝试清理被保护拒绝；此范围记BLOCKED，主会话不换方式删除或挪动。作者自查、额外方向性诊断不替代独立结果。

## 当前迟发归属子范围

从已正常同步`a6c05819`继续，源码候选`90adf1de`已完成下述必要原生窗口，并随当前记录`6e30769e`正常同步main/origin。独立静态核验确认普通死亡机制下的条件性缺口：主机移除活体表后，迟发动画Launch不能只用EnemyIdForActor；旧窗是否真实调用Launch仍unverifiable。候选只在EndDebrisCapture就近增加一行同具DeathDropIdForInstance查询，复用既有trace记录进入/退出与liveId/resolved id，不加新账本/保护层/通道。捕获suite实际切入原Note/lookup，而非把归属实现做成桩；shoot模式复用CaptureProbeScreenshot补A/B死亡段图。

固定11门各一次：实际整插件/probe编译、原终局2/0、noclip52、wire80及安全通过；捕获正控compile0/run0、75检查0失败，同一新suite配准确`a6c05819`旧源compile0/run1、67检查2失败，仅late-id0/late-id60的captured-once。原负控suite仍failed，只有control门通过。独立静态核验已confirmed同具归属的限定方法修正及双端截图接线，分别读真实源/正负日志与六文件调用路径；PNG、真实相位与画面仍unverifiable。本11门执行的是`a6c05819`上冻结四项index，main仅正常提交映射为`90adf1de`，不伪称checker已checkout该提交执行；当前原生从`90adf1de`重新编译实际插件，未重跑已结束11门。本轮不预勾#154。

checker额外做了已取消的前后逐行比较和`%TEMP%/late370-offline-r1-check-receipts`身份副本，弃用作证且不跨工作区替删；报告误引用既有bones路径已指出，源码以真实EndDebrisCapture和正常Git diff为准。不为补回执重跑已结束11门。当前交付第4门首次因checker内层作用域未定义pwsh而未启动，所印exit0只是上一命令残留，记无效/0执行；随后单独第一次真实运行固定票面脚本才exit0/PASS，不抹掉这次流程错误。

### 当前源码的原生观察（90adf1de）

独占输出`build/real-play-20261102-pedestal-late-r1`。从当前commit重新编译一次（385源/18引用/63资源、exit0），按现役入口普通枪击一次（exit0、102.931秒）；两端owned PID9016/11888均disposed，结束CIM两PID零行。原生完整报告最初只留子代理transcript，main恢复其已执行记录，不重启游戏；原生checker实际14调查调用超过12、额外status比较及指定模型未认证都保留为流程限制。

- 同具自然死亡：A首枪前wire60、actor component `-117378`；OnPreDeath frame9068/tc40215593，48枪31命中、16.51秒自然死亡，最终spawned1/killed1/erased0。GameObject `-117372`是另一种key，不与actor component混等。
- **两个实际launcher**：death debris1/2各真实进入/退出一次，同GameObject `-117372`、`liveId=-1/id=60`，hframe9113/tc40215953。每个各发一个D3记录index0/1，B两条ok1/pending0，replay2/missing0。主机tx距OnPreDeath360ms，客机重放391ms，发收31ms；原#154是“30帧**或**500ms”，满足毫秒分支。主机帧距45不冒充客机帧耗时，不改分析器/阈值；现窗恢复缺口可证，旧窗D3=0唯一根因仍不倒推。
- **小碎片**：本窗是4+3，不是旧窗5+2；同具7发/7收/7重放、同tc40215593、0ms，数量在[5,8]。三原分析器各一次/120000ms/exit0；drop为2pairs、shards7pairs，未配对/未重放均0，报告仍productAcceptance=false。
- **独立shadow**：仅目标`796a7ed4/60/0`、path shadow#0，pedestal_shadow切换32ms，1366次帧比较全部≤2、最大1、clipMismatch0；死亡附近A/B仍为该独立子clip。不是根0x10，gen0不是协议代号；全窗其它GunNut不计入本例。
- **可见缺证仍在**：main与独立图像核验均实际看三张图。A die为H10:53:24.120、B die为C10:53:24.140，20ms同窗；A predeath H10:53:23.751视野更近且已有弹壳/角状物。无法将散落浅褐小块与两种small簇、两个large部件可靠归属，独立判unverifiable，不是产品failed，也不拿泛紫金死亡团代证。现有sidecar只记玩家子弹/空敌方sprite表，未给debris渲染对应；下一步补资源外观或既有渲染位置对应，不要求逐片肉眼7/7或同轨迹。

当前有限源码/普通原生发收已接纳；#154整项仍未验，**#370继续5/11（本轮+0）**。准确命令/退出/原日志在`.claude/goal-20261102-d4/checks/late370-native-r1`及`late370-analysis-r1`，轻量摘要更新到同名JSON；同机Direct/诊断血量100不代正常难度、真实Steam、异地四端或全流程，无永久部署/发行。

### 当前资源外观补证（只读，无新原生）

从已同步`6e30769e`继续，仅从实际`enemies_base_001`和所需`shared_auto_001`提取四种资源外观，不改产品、原图、分析器或验收阈值。独占输出在`.claude/goal-20261102-d4/checks/pedestal-appearances-r3`；r1缺`CAB-c08bb01b886a371577487435434d15c0`而exit1，r2依赖已补但错误地比较DebrisObject组件与GameObject引用而exit1，仅留下两个large PNG，没有结果JSON/sheet。按真实ShardCluster的组件类型沿m_GameObject取prefab后，r3一次/120000ms内exit0，四种非空资源PNG与nearest六倍sheet生成；两次失败保持失败，不把静态提取通过当原生验收。

资源映射为`Mimic_Pedestal_Collection`的small01→shard004/sprite2、small02→shard003/4、large01→shard001/22、large02→shard002/3。small01为很小的深褐块、small02为不规则棕褐块，large为带直角棱线/分层边缘的大块；atlas裁剪不是原生朝向证明，允许正常旋转和光照差异。原始贴图/对象数据只留private scratch，不提交或上传Git/Gitea。

main与独立verifier实际对照sheet、两张死亡图及predeath图；原A/B 20ms时窗配对仍成立，右上目标区域约x600–690/y55–150主要被紫金团遮挡，边缘像素与房间原有小点不能可靠归属目标small/large。新证据结论仍**unverifiable**，不是产品failed，不否定既有2→2、7→7、391ms或shadow元数据，不要求逐片肉眼7/7或相同轨迹。独立核验限定六文件/八调查调用，未审计整个提取依赖链、未执行命令；r3执行来自独立checker。#370继续**5/11（本轮+0）**；此只读轮次结束，后续缺口是原时限内可辨认的实际debris渲染对应或未遮挡同窗帧，当前转入#369逐seq应用量具。

## 已结束前一普通枪击窗口（2c3ae1c2）

候选`2c3ae1c2`，独占输出`build/real-play-20261102-pedestal-normal-d4`。现役`run_real_play_probe.ps1`实际启动并驱动两端，Direct、seed892748981、单层；诊断血量100、原生Mask_Gun338，原伤害/碰撞保留。窗口exit0，两端入口PASS，owned进程均disposed，结束后核本轮输出无活跃消费者。存档豁免、`nativeIsolationVerified=false`不证明隔离；未永久部署/发行。

- 同具绑定：首枪前已把actor `-117434`绑定wire60。OnPreDeath为frame9276/tc35979671；普通枪击17.88秒内自然死亡，54枪、终局采样32命中（父层最终33是另一测点），nativePreDeath=1。名单spawned1/killed1/erased0，无强杀或擦除兜底。
- **碎片有限事实**：两簇5+2，共7条主机tx、7条客机rx/replay；全部7对同机时差0ms，数量落在资源卡[5,8]。OnPreDeath与首条tx同frame9276/tc35979671。不能把客机不同进程的frame号直接相减。
- **独立shadow元数据**：目标`796a7ed4/60/0`、path=`shadow#0`，clip=`pedestal_shadow`，切换31ms；1444次帧比较最大差1、clipMismatch0，目标判PAIRED/PASS。这来自0xD2子动画，不是根身体0x10；generation0是代次，不是协议代号，也不是新增阻塞。全窗txRx最大47ms含其他目标，不归为本具专属指标。
- **D3仍缺证**：两端产品/夹具/玩家日志无任何`[death-drop]`记录，capture/tx/rx/replay均0；没有两个launcher的原生Launch调用记录。主机根die@3采样到debris事件仅为根动画事实，不能代实际Launch、捕获或客机对应相位。`death=debris`只是观察事件名，不豁免D3。
- **可见结果未验**：实际查看的A/B截图配对在死亡前；A枪击截图也在死亡前。没有配对死亡/碎片图，不把日志落地当本分支可见结果。stage报告的deathClip=attack/deadFrame=-1是其采样字段，不证明死亡剪辑未播或已完整重放。

原有death-drop、death-stage、child三门分析器各一次/120000ms/exit0；前两门明确`productAcceptance=false`。准确命令、rawstdout/stderr和输出在`.claude/goal-20261102-d4/checks/native370-analysis-r1`；[轻量结果](issue370-pedestal-normal-20261102.json)只记实际边界。独立verifier在六件证据内确认上述同具/碎片/shadow元数据，未执行命令或另认证DLL绑定；两个launcher与可见碎片判unverifiable。原#154绑定两个launcher与可见碎片，不能用分析器绿或0/0把整项改勾；#370保5/11（+0）。编译/CLR、同机双端、正常难度、真实Steam、异地四端与全流程不互代。

过程限制另记：main-applied终局门首次因checker预建输出目录exit1、控制0执行，删除空目录后该门重跑exit0；产品编译和原生各一次，首轮失败不抹掉。原生checker调用声明Sonnet，但其实际transcript的model/requestedModel是`sub2api/deepseek-v4.1-flash:max`，指定Sonnet5.5执行模型未认证；不据此推断其他代理模型，也不把角色分工说成完整模型流程合规。

## 即时清理

- r1/r2已退役用完的capture/wire生成切片与测试程序、probe编译副本、重复产品DLL；核了绝对路径、稳定祖先/无重解析点、当前所有者和无活跃消费者。
- 保留各轮轻量results、准确argv、原始stdout/stderr、staged diff与编译rsp；输入退休后不承诺旧整套原样重放，不补记未运行检查通过。
- 本窗结束后已退役r4重复产品DLL与main-applied终局门生成的cs/exe三文件；逐路径核祖先/无重解析点、当前所有者与无活跃消费者。保留当前native370-r1/product准确DLL/rsp、命令/原stdout/stderr/轻量分析与活跃D3问题的A/B原行/已看图。
- 当前迟发归属11门结束并核验后，已退役四个测试exe、四个生成cs及用完的单文件Git归档；保留实际当前产品DLL/rsp、已提取的准确修前输入、原命令/退出/原stdout/stderr。核了绝对路径、祖先/无重解析点、当前所有者与无活跃测试进程；未动checker工作区外Temp副本。旧生成测试程序已退役，不保证完整原样重放，也不补记未运行检查通过。
- 只读资源轮次结束后，已逐路径核绝对路径/祖先无重解析点、当前所有者和无活跃消费者，退役r2两个部分图、r3四个重复单图及r1/r2失败输出目录；保r3最小sheet/映射JSON、脚本、实际游戏输入、两失败error/r3执行日志与三张原生图，不保证旧完整六输出原样回放。另退役已结束CompileOnly的RealPlayProbe.dll和生成TestDesktopGuard.cs，保compile-only.log/result及当前原生候选；此前保护拒绝范围完全未动，不统计字节，不补记任何未运行检查通过。
- 两个被当前原生DLL替代的旧副本（`native370-r1/product`、`late370-offline-r1/product`）退役调用被路径保护拒绝，实际仍保留，记BLOCKED；不转脚本/改命令/搬移或换方法重试。这不改变已验功能/缺证判定。
- 原生运行树的现役`prune_build_runtime.ps1`仍要求已取消的SHA256/逐字节/回收统计，记BLOCKED，未调用或换删法。r3 `_diag`已有保护拒绝仍BLOCKED；含385份tracked local输入的整个编辑worktree不通过git删除绕现役prune。未动local、正式插件、游戏资源、存档配置或.codegraph；不统计回收字节，旧完整回放不保证可用。
