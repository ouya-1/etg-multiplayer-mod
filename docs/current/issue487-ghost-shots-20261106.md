# #487：S4 灰色弹幕、主机最终非致死与无击杀归属

## 当前组合（2026-11-13，已合关闭）

本次唯一S4编辑从已接受main `0cda694b`开始，在隔离工作树normal `--no-ff --no-commit` merge原PR499 `aeb3ad64`，保留原祖先，不cherry-pick、不把旧整文件覆盖当前主线。主检出的PROJECT_STATUS/native-summary/test_playout三份tracked WIP不带入；Environment未改，#874现Alive门不回退。

- 原三新源主体保留；Combat仅增加ghost入口早退，保后续矿车/房间/归属。Lifecycle保Hero/GunSoul/S1速度、Recovery/NumberTwo/坑边界，仅增加最终伤害transpiler和基本ClearGhostShots。TickGhostShots放在TickCoopLifecycle之后，原PastDuel→NumberTwo→RemoteTargets相对顺序不变；保#868首枪与shownprimary、Session/DamageCause和全部既有包形。
- 原DA/DB/DC已分别用于KickAudio/Scarf/PlayerDust，本候选普通分配**E2 intent / E3 state / E4 end**，同步codec/dispatch/shape/policy/test；opcode审计保DB Scarf State，另加E3 State。前期有限只读核对仅说明当前supported 222声明/196值与195策略不含三值，不作为所有间接域未知用法的全面保证；本轮暂存组合实际opcode/SelfTest与完整编译均0，不把有限工具域扩大成全面空闲证明，不加自证guard。
- wire byte Revision继续**255**；整数CompatibilityRevision **265**、PluginVersion **0.265.0**。保S1冻结速度/60B生活记录与当前其他格式。World intent仍取connection.assignedSlot，保信封、Goop/audio ACK、恢复和readiness；受害者正常回调与间接死亡仍是原未验边界。
- 原GhostShots 5合同/18内存负控、Wire 2合同/11负控保留；wire tick合同改核当前合法顺序而非旧三tick直接相邻。S1/S3只适配当前版本token。真实Cookie runner切入PrepareCoopFloorLoad/ResetCoopSession，故FriendshipCookieTests只增ClearGhostShots空seam与receivedGhostShotSequence字段，原断言/负控不动；不是S4 CLR行为模型。未见相关切片依据的Hero/Chest/Boss/NumberTwo不机械改。

**当前进度：已勾 6/6（本轮 +0）**，仍仅原静态/构建勾选。停止编辑的17stage实际11入口各0：full464/63PNG/18refs、compiler0/0diag100warnings；七源码合同、opcode225声明/199值可达、198policy/0reason与全部内存SelfTest；Cookie80/0与badge42/0、5wiring/0.265.0。接线/最终门/已定位签名及执行原文分立限定核完成。Cookie新增空clear seam仅闭包，非S4行为模型；未知间接opcode域及真实Harmony仍unverifiable。

W候选`9e0a363b`经cached binary `git apply --3way`应用C，非docs输入与受检Git候选相同，再normal merge保原PR祖先为`771665c7`。应用后full464/0diag100warnings与badge42/0、两compile/test/outer0；当前原文限定核另记。全部Git/应用来源主控，不独立checker；源码checker不代实机。原D6 SelfTest FAIL、旧396源/175、构建/探针失败、清理BLOCKED与native缺证保持，不用本次0改写旧失败。未实机/部署/发行/WINDOW，不关幽灵父票。见[暂存执行](evidence-ghost487-20261113/staged-r1/execution.md)与[当前执行](evidence-ghost487-20261113/current-r1/execution.md)。

已PR880合main并关本票与原499，正文回读6/6(+0)、源码已合/实机未验；行政关闭不加验收。合后核路径/owner/祖先和叶重解析点/活跃消费者/原文依赖，退役重复Cookie/badge日志、stagedS4与旧S1 DLL，保currentS4/rollbackEnv与轻量证据/实际Parser/core；W含trackedlocal未强删，不绕local prune或旧拒绝，无回收统计。下一S5/原507，父幽灵不关。

## 原PR499历史记录（不改写）

## 范围与基线

本轮只交S4。父候选为S1开放PR #484、分支`fix/481-ghost-form`、tip`97678fec`，其中已经含S2输入与S3探索/固定锚点；前置不重新计验收、不修改或合并PR #468/#471/#478/#484。自有交付树`../etgm-487-ghost-shots`、分支`fix/487-ghost-shots`；wire工作者独立`../etgm-487-wire-worker`，最终整合只在交付树。

开场main为`c3649ce0`，期间推进至`d7cb3975`，仅#95/#96夹具/专题等其他会话工作；当前共享tracked dirty曾为RatCase/RatChecks及Boss普查文档，非S4目标。冲突按文件判，未写共享主树、Bosses、他人票/分支/进程；未强制共享树回到旧基线。Goal为active，S3静态5/5与S1静态5/5保留不重做。S5仍未实施。

## T8修订与实际实现

- `src/EtgMultiplayerGhostShots.cs:48`只在本端downed/IsGhost且允许非移动输入时读正常Shoot；通过原生DetermineAimPointInWorld取方向，BraveTime累计0.2秒，不借ghost旧Blank或普通Gun。伤害0.1、速度18、寿命1.5秒、scale0.7、alpha0.7，灰值复用S1单一GhostFormColor。基础DPS0.5不是所有原生目标的实际DPS。
- `src/EtgMultiplayerWorld.cs:751`只接受真实连接assignedSlot；0xDA携episode/requestSequence/angle，不重复发送起点。`src/EtgMultiplayerGhostShots.cs:125`以主机已有本人pose/HitBox偏移定起点，匹配当前身份/楼层/death并去重。最初新增主机接收时钟限频会丢掉正常网络抖动聚集的意图，已删除；保本人输入间隔与唯一序号，不加防恶意框架。
- `src/EtgMultiplayerGhostShots.cs:154`主机raw克隆普通197根/实际SpeculativeRigidbody，禁用并移除克隆Projectile与它Awake绑定的原生碰撞委托；不执行Start、HandleDamage、Gun/PostprocessPlayerBullet、范围20/force/墙伤害、暴击/击退/穿透/分裂或额外弹体链。仍由原生PhysicsEngine实际逐像素碰墙，自有OnCollision/OnTriggerCollision落唯一命中。client只克隆Sprite到纯表现父节点、复制原root/child局部变换，没有Projectile/SRB/HealthHaver，只按主机状态移动。
- **实物层级反证**：UnityPy再次沿197的singleModule.projectiles[0]读取brave_resources_001，root/Sprite均active、localPosition零/localScale一；实际light是**Sprite/light**，不是root/light。旧根路径会找不到且client裸克隆Sprite会带light。已在两端取得sprite后、分支外立即移除该已知子树，阻止Light/ObjectHeightController/TimedObjectKiller的Start；checker约束这个位置。仅资产只读，不执行游戏。
- `src/EtgMultiplayerGhostShots.cs:194`的前置碰撞delegate按`decompiled/Projectile.cs:1773`跳过非普通NPC/同伴，避免只不伤害却让它停弹；这是独立审查指出的真实缺陷，已修。0HP仅甲不进入ApplyDamage；参照`decompiled/Projectile.cs:2373`/`:2385`拒ReflectProjectiles及动画无敌帧。后两种拒绝消耗该ghost弹，不生成反射/穿透，普通武器未改。
- `src/EtgMultiplayerGhostDamage.cs:19`最终门接`decompiled/HealthHaver.cs:698`的NextDamageIgnoresArmor清零store之后，`:699`统计/`:725`HP减法之前。此时类型/全体倍率、ModifyDamage、DPS cap、NextShotKills、healthIsNumberOfHits都已经作用；要求currentHP>最终damage，并预测原生QuantizeFloat/Clamp后HP>0。失败直接return，不置damage0继续、不临时改minimumHealth、不事后回血。
- `src/EtgMultiplayerCombat.cs:387`在普通观察/来源回退之前放行本次目标+etgm-ghost来源，不创建DamageObservation，因此不落RoomHit/RunStats/NoteEnemyDeathCredit、不清存活者已有归属；`src/EtgMultiplayerMod.cs:2488`同一来源不改RecordDamageCause。正常受害者ModifyDamage/OnDamaged/OnAnyEnemyTookAnyDamage及充能仍执行，这是S0既定边界；不能声称所有连带副作用或间接死亡均已隔离。

## 线格式与收尾

0xDA：20字节，episode@8/requestSequence@12/angle@16，真实连接定slot。0xDB：12字节头、每记录32字节，id/slot/episode/requestSequence/rootX/Y/angle/age；每包最多32条（1036字节，含36字节信封仍在1200预算内）。0xDC：28字节，sampleSequence/id/outcome/slot/终点，Hit/Blocked/Wall/Expired/Cleared五种结果。意图及终点Event/ReliableNoNagle，状态State/UnreliableNoDelay；shape只在入站边界一次校验，内部不重复。

0xDB周期兼出生补发，同批分包同seq允许分别应用、每shot再去重；0xDC即使迟于较新全局样本也按id移除，并推进接收水位拒旧出生。缺包由下一状态及寿命收敛，不造长期tombstone/hash/身份回执。主机自有shot id不因救起复用；每拍按身份/death/楼层/已检测连接/downed收尾，`RestoreCoopPlayerNative`、PrepareCoopFloorLoad、ResetCoopSession、全灭及ClearGhosts复用明确清理。host伤害碰撞查自有body字典，End后摘除，另一触发回调不会再结算。完整重连/换层所有产品边界仍归S5。

协议提交前重新核：main151，39个开放PR的其他最高174（PR #484/#462）；D8/D9已被PR #429占用，选择无冲突DA/DB/DC。本票**175**，S1/S3包长与存档核心不再变；只更新前置checker真实revision，不重写旧报告。

## 静态与构建结果

- `tests/test_ghost_shots_static.py`：5组实际源码合同、18个内存源码破坏负控；`tests/test_ghost_shot_wire_static.py`：2组/11负控。测试读取当前产品，不加载游戏、不手造包冒充产品证据。
- 前置回归：S1形态5组/10负控、灰色4组/9负控、S3探索6组/6负控、地图2组/7负控，S2原6项均通过；旧PS1共享build/hash runner未跑。
- opcode reachability：当前195声明/172值全部可达，DA/DB/DC派发及实际策略通过；本票将DB加入expectedDeltas，并允许ParserDirectory只读复用现有Roslyn。整套`-SelfTest` **exit1**，剩余唯一失败是父候选已有D6 BossDialogue的State审计清单漏项，未修无关代码；所有已运行parser/派发/policy破坏负控均被捕获。不把部分可达结果写成整套PASS。
- 只读开放PR #417的`../etgm-414-audit/tools/build_review_candidate.ps1`，工具21项静态检查通过，只AST读取build_and_run声明，没有执行它。独占TEMP根`etgm-ghost-s4-31b86f2f70e54ad7ad16c891c108e4a9`。r1–r3均PlanOnly/完整编译0错/73既有警告，但之后修Sprite/light、本人恢复清理和前置NPC跳过，不当最终。**最终r4**：PlanOnly通过，完整编译396源/63PNG/18引用、exit0、0错误/73既有警告，compiler EXITED/drained，scratch已清，DLL只读Cecil确认Revision175。
- 实际游戏Assembly-CSharp仅Cecil读取：ApplyDamageDirectional唯一`IL_0341 stfld NextDamageIgnoresArmor`，紧接ldarg.1/stloc.3，EH=0；AdjustedMaxHealth getter仅调用GetMaxHealth；委托和方法签名核实。r2 DLL只读Revision175及对应挂点，不安装Harmony/执行方法。
- 独立native/damage审查完成：其初报0HP护甲、minimumHealth、需未来guard等误判已被实际代码和产品口径反证并撤回，修订结论为本范围静态通过；没有因此新增防护/备用路径。wire工作者最后确认只运行Python源码checker，早先“临时wire编译”表述缺命令/产物且已撤回，不计本轮证据。
- 独立C1/C2/C5审查确认NPC“只不伤害却停弹”为真实缺陷，前置skip修复后回看通过；其早报Start覆写、同seq分包丢弃和counter混算均以当前代码证伪并撤回。两位审查者未运行checker/编译，不混作命令执行证据；新增SkipCollision和Sprite/light两个实际源码破坏负控由主代理执行通过。

## 未验与交付边界

开放PR **#499**，base为S1分支；产品提交`8f8b1a25`，仅S4增量、9产品文件增613/删3行，已做待推安全检查并正常推自有branch，远端tip一致。**当前进度：已勾6/6（本轮+6）**，只计C1–C6静态/构建；运行期全部unverified：实际Harmony安装、动态mod委托、5发/秒与碰撞大小、gray shader/alpha/描边、双端出生/终点相位与延迟、量化/倍率边缘、普通武器回归、连带受害者回调/间接击杀、恢复/断开/加载。没有WINDOW判定，不倒填N/T；票与PR保持open。

未启动或停止游戏/Steam，未探针/联机/部署，不读写复制迁移删除存档，不写共享build/local/product-compile.rsp，不改AGENTS/README/decompiled/游戏资源，不改他人票/分支/进程。只提交/推自有分支，PR保持open、不合并、不关票、不Release；外部设计稿已同步且不进Git。

清理前核自有worker与TEMP的绝对路径/祖先及子项无重解析点、同用户所有权、无活跃命令行消费者，worker草稿已整合并撤销，clean工作树正常移除成功。最终build-r4 DLL/result保留审查。旧build-r1–r3及plan-r1–r4删除命令在CreateProcess前被环境保护拒绝，**TEMP清理BLOCKED，不换方式重试**；它们及API输入仍在，仅待清理，不冒称当前运行输入。S1/S3此前被拒目录不续删，不触碰local/.codegraph/他人对象。交付树在提交/推送与API回读后正常移除；未执行不记成功。
