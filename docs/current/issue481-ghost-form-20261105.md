# #481：S1 原角色灰色幽灵、冻结速度与基本进入退出

## 范围、候选与前置

本轮只S1；不启用S4弹幕、不补全S5所有边界。S0 #466/PR468、S2 #469/PR471、S3 #473/PR478保持open、不修改、不合并。主工作树未切分支/提交/写源码；自有`../etgm-481-ghost-form`，分支`fix/481-ghost-form`。

父候选为S3分支tip `5e764bc1`；必要S2输入前置另作 `b74c5146`（仅原输入partial、安装点/提示与原checker，不把既有实现重算为S1）。S1增量单独提交，PR与验证同时注明前置。当前main从`78e6e910`推进至`c3649ce0`，只有#93产品/夹具与#94测试/文档；本票不重放/覆盖。共享dirty曾为#93证据/高级枪龙夹具、#94RatCase，均非S1目标，按用户文件级口径不阻断；没有触碰Bosses或他人票/分支/进程。

Goal已由用户恢复active；上轮S3是进展，不重计验收。S3清理保护拒绝历史不改、不换方式续删；其worktree/旧TEMP仍待清理。没有用整树dirty或“游戏仍在跑”阻断仅TEMP的获准静态编译。

## 设计修订与实际接线

| 条款 | 本轮做法与证据 | 静态边界 |
|---|---|---|
| T1 同体ghost | `src/EtgMultiplayerLifecycle.cs:739`进入保原PC/装备/0HP，解除自身input/immobile，每拍不再清速度；只接IsGhost、墙/其他碰撞、Enemy层ignore、ghostliness。飞船Die接同一个prefix、普通FireProjectiles在ghost时不放行 | 不调用HandleCoopDeath/BecomeGhost，不造第二个可操控实体。原HP/目标资格继续排除倒地者，普通未改 |
| P7 冻结能力 | `src/EtgMultiplayerGhostForm.cs:24`在HealthHaver.Die前置、OnPreDeath之前按正常stat/非战斗倍率/40格Mimic门及当前MovementModifiers一次计算，取单位voluntary长度×1.5；静止/roll/击退Velocity不当能力 | 原生玩家modifier已核为shield零速/freeze等向；不为假想未来非等向委托加框架。0合法，不设人为下限；OnDamaged已发生，不声称“伤害前所有状态” |
| 原生速度执行 | `GhostForm.cs:48`只在networkghost时将ApplyMovementModifiers结果改为命令方向×本episode冻结值；普通原方法放行 | 不再次使用当前stat/modifiers/非战斗倍率，不改永久stat。物理撞墙与S3MovementRestrictor仍执行 |
| T2/T4 一处灰值 | 仅GhostFormColor常量。本地两个私有端点同灰，Flat入口写灰/透明Override/白vertex；SpecialFlags只接x，shadow入口抑制gaseous到期恢复 | FlatColorOverridden不当ghost写入门；普通颜色不改。退出恢复原私有字段，并交还既有状态色；shader/像素仍unverified |
| T3/角色动画 | GetBaseAnimationName与HandleFlipping内仅替换IsGhost/IsFlying读法，networkghost选现有普通idle/run/armorless；沿用原outline/collection/服装，远端仍现有outline管理 | 不临时翻转全局IsGhost，不新画精灵。原HandleAnimations已按命令方向定gunAngle，无单用方向prefix。灰色可读性/特殊角色未实机 |
| 独立相机 | `GhostForm.cs:124`只在原LateUpdate的ManualControl条件替换返回值，跳ghost原生本机双人回拉；不改相机字段、不传送/改其它camera控制 | 实际Cecil确认唯一ManualControl调用；相机跟本端Primary的既有路径保留 |
| T5 基本恢复 | 既有RestoreCoopPlayerNative退出IsGhost/ignore/ghostliness/灰字段/shadow，保#413、1HP/至少2甲和2秒无敌；RecoveryCompletion已有gun观察改实际inventory getter | ghost时CurrentGun视图为null，不能当inventory已丢；没有新复活通道/FullHeal/Blank/清装备/清整表 |
| 坑后段反例 | #413安全格收尾先于本人anchor冻结；原PitRespawn致死调用后窄插networkghost→MoveNext返回false，防协程后段再次覆盖anchor/shadow | 仍执行原坑伤与OnPreDeath；只有本票downing已成功才停止该段后续，不Stop其它协程/进程，不把旧S3结论改成通过 |

### 原生证据与两次反证

- `decompiled/PlayerController.cs:1725-1753`正常移动是input×stat×非战斗倍率后过GameActor.MovementModifiers。`decompiled/GameActor.cs:707`返回voluntary+involuntary；event backing字段Cecil确认私有delegate。`ActiveShieldItem.cs:122`清voluntary、`GameActorFreezeEffect.cs:54`按FreezeAmount等向缩放；AI专用Waft并非玩家证据。
- 最初在PlayerController.Die捕获会错：`decompiled/HealthHaver.cs:864`先OnPreDeath，freeze会先清FreezeAmount；所以前移到HealthHaver.Die入口。额外命OnPreDeath回血时`:872`返回，不执行Player.Die或本票downing，保既有额外命语义。主机楼层checkpoint/结算的直接ApplyLocalDowning旁路不代表新正常死亡速度，前者马上走楼层准备、后者不移动；S5再核完整边界，不改存档。
- 原生 `PlayerController.cs:6581/6605`选ghost/jetpack，而P8要原角色。只对两个动画函数替换读法，不全局假装活人。`HandleAnimations:6676`已按命令方向确定角度，删初版重复方向prefix。两端点见`:502/504`，晚帧写灰见`:2247`；gaseous到期调用ChangeSpecialShaderFlag/ToggleShadowVisiblity会与ghost竞争，因此只在这些真实写入口保持本票结果。
- `PitRespawn:6072`同步致死后，单机`:6130`虽会退，但另一GameType路径`:6193`仍可重定位且直接亮shadow；不能把单机yieldbreak当全部。当前真实`<PitRespawn>c__Iterator13.MoveNext`只有一处ApplyDamage、无ExceptionHandlers、`$this`为PlayerController；注入在void调用后仅networkghost置`$PC=-1`、返回bool false，普通/额外命不写该状态并继续。PitClipping/stencil/高度在伤害前已复位；IsVisible setter同值可能不启renderer，故入口明确打开本体/outline并还原原生身体FG_Reflection层，shadow保持隐藏。没有为猜测“未来Harmony可能不返回MethodInfo”新增自证guard，实际安装仍unverified。

## 协议与恢复数据

最初暂选173；首次核main151、33个开放PR最高172（PR475）。提交前再核已新增PR482使用173，故本票改**174**，不改别人的候选、不沿用S3的168。0x34长度`20+VitalsRecordSize=124`，原104记录及固定anchor不动，尾部`16+104`新增float速度。0x60每record`56→60`，速度在+56，头部16与anchorFloor保持；收包边界一次检查有限/非负，不给内部叠校验。

新death episode才同时写anchor/ghostSpeed；重复heartbeat不改冻结值。重连Apply/Publish读取同一life速度，copy/compare包含它。恢复core56及个人存档格式未改、不操作存档。S3 checker只更新真实增长的包长/修订号，原6合同/6负控保持；旧S3记录56仍是该开放候选的事实，不改旧报告。

## 验证记录

- 只用开放PR417 `../etgm-414-audit/tools/build_review_candidate.ps1`；工具21项静态检查通过，只AST读取build_and_run声明，没有执行它。
- 本轮独占TEMP `etgm-ghost-s1-13f274d00f454e32a6a1f3b608477702`，393源/63PNG/18引用。r1 PlanOnly/完整编译成功，但之后删单用动画方向prefix；r2亦0错/73既有警告，后来补坑协程窄退出；r3成功后独立审查指出缺renderer/outline/layer交还，补齐并只在ghost分支结束iterator状态；r4功能最终但仍173，不当新协议最终候选。最终r5 PlanOnly/完整编译成功，协议174、0错/73既有警告、compiler EXITED/drained，scratch已清；最终DLL用Cecil读Revision174。
- `test_ghost_form_static.py`：5组当前源码合同、10个实际源码内存负控；`test_ghost_form_color_static.py`：4组/9负控。S2原checker6项；S3探索6合同/6负控、地图2合同/7负控保持。检查不加载/执行产品/游戏、不编译测试，不靠toy字符串；不代真实Harmony安装。
- Cecil只读实际游戏签名：ApplyMovementModifiers Vector2(Vector2,Vector2)、颜色写入口、飞船Die/FireProjectiles、三个窄替换函数；GetBaseAnimationName IsGhost2/IsFlying1，HandleFlipping IsGhost1，LateUpdate ManualControl1。最终DLL读Revision与挂点，仅元数据。
- 独立静态复核确认速度前移、额外命、普通放行、网络冻结、动画/相机；地图前置不回退。远端隔离草稿收为2个原state字段/单一复位helper，不采用单用Clear helper、重复布尔/完整vector副本、注释；独立回看确认材料换代/释放恢复x，实际shownValue照最终写值记录。
- 既有RecoveryCompletion stub更新可见ghost/实际inventory gun与必要类型；各ObserveCoopVitals反射调用新增speed。旧PS1 runner仍写共享/旧hash，本轮不跑，修改桩不称旧套件通过。

## 未验边界与交付

当前进度：已勾 5/5（本轮 +5），C1–C5只统计静态/构建。S1产品7文件增315/删35行，另有前置S2复用提交；两者不混算。全部运行期unverified。移动/墙与秘密入口、真实pit/灰色shader/描边、普通与飞船动画/输入、受击/零速能力、重连及换层完整收尾仍待实机。S4灰弹未实施，飞船普通射击暂被拦，不当“可射击已完成”；S5另票。没有WINDOW，不设置N/T。

不启动/停止游戏或Steam，不探针/部署/联机/存档读写复制迁移删除、不写共享build/local/product-compile.rsp、不改AGENTS/README/decompiled/资源。不碰其他会话票/里程碑/分支/进程。静态候选只推自有branch，PR保持open；主树与main不强制对齐，不推main/合并/Release/关闭票。

PR #484保持open；自有分支tip已正常推送并回读一致，S1静态5/5、运行期unverified。最终build-r5 DLL/result保留审查。已核自有树/TEMP绝对路径、祖先/子项无重解析点、同用户所有权和树无活跃命令行消费者；计划删S1旧build-r1–r4/plan-r1–r5时，命令在CreateProcess前被环境保护拒绝，**TEMP清理BLOCKED，不换方式重试**，上述旧输出和API输入均仍在。色worker之前同样保留`etgm-481-color-worker/tests/__pycache__`及TEMP下`etgm-481-color-worker.patch`、`etgm-481-color-worker-test.patch`、`etgm-481-ghost-scan.py`；该worker不移除，避免以整树删除绕过已拒缓存。自有交付树在后续文档提交/推送和API回读后按正常git移除；实际结果票面登记，未执行不记成功。S3被拒对象不续删。所有清理受阻不改变功能结论。
