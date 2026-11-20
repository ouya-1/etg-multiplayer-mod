# 敌怪根动画、复制体与形态第三轮审计

2026-11-20，基线 `eb77029b`。隔离工作树 `etgm-anim-review3-20261120/root`、分支 `fix/anim-review3-root-20261120`，启动已核绝对路径、Git根/分支/干净状态/HEAD，PowerShell 7.6.5实际命令含 `-NoProfile`。父规则缺失沿主控确认；主仓CodeGraph只读查询，结论回到当前源码和反编译。已读前两轮专题，未重复其验收。无游戏执行、部署或发行；未用WINDOW，N/T不适用。

## #1314：形态记录遗漏公共存在状态

`ReadEnemyForm` 的Bloodbulon/TBulon/Shelleton只填state，Keybullet只采IsGone；接收 `ApplyEnemyForm` 却无条件应用隐藏和碰撞两位。#1299只修GripMaster，没有覆盖其余适配器。

正常触发可由Shelleton落坑再生说明：原生 `AIActor.FallDownCR` 在3397行起写 `CollideWithOthers=false`、`IsGone=true`；`ShelletonRespawnController.CustomPitDeathHandling` 在首次落坑调用 `RecoverFromFall` 并进入 `RegenerateFromNothingCR`，身体继续存在。处于掉落阶段的D4不能把原生存在状态恢复到默认值。主仓实际 `enemies_base_001` 已读Shelleton根AIActor、AIAnimator及形态组件绑定；未执行Unity落坑。

补丁在形态采样入口统一采两位，删除GripMaster/Transform/Keybullet重复读取。原adapter/state、transition、刷新和序号不变，不增协议字段。

作者回归：`test_enemy_form_receive.ps1` 编译完整Form/Keybullet/Wire产品文件，新增四适配器的隐藏/碰撞组合、同state改变、同号刷新和恢复；同一157项在基线48失败，候选0失败。测试用边界桩设置原生状态，不冒称运行了原生掉落协程。邻接D4 wire84项、Keybullet133项通过。

输出位于 `%TEMP%/etgm-root-r3-form-red-20261120`、`etgm-root-r3-form-green-20261120`、`etgm-root-r3-form-wire-20261120`、`etgm-root-r3-keybullet-20261120`；红例是真实行为断言失败，保留结果。完整组合编译、独立命令与反驳核验由主控另记，作者测试不替代独核。

## #1313：根与原生绑定子动画遗漏局部时钟

`BroadcastEnemySnapshotChunk` 原先只采 `ClipFps`，但原生 `tk2dSpriteAnimator.GetDeltaTime` 还读取 `AIActor.LocalDeltaTime`。正常主动道具 `RadialSlowItem` 经 `ActiveItemRadialControlPrefix` 转交主机，主机 `RadialSlowProgram` 修改 `LocalTimeScale`；客机旧根快照不传该值。Met的8帧14fps循环最大环距4，达不到既有>6纠偏阈值，局部减速时会持续全速播放。InstantSlow另有客机协程也写LocalTimeScale，不能把倍率直接乘到ClipFps后又由原生再乘，或依赖Update写actor覆盖协程。

本修复把0x10记录扩为32B，在+28携带原始主机LocalTimeScale，现有边界拒非有限/负值，0合法。每包最多36条、内包1160B；实时、pending和延迟建体沿既有序号消费。兼容代由主控统一升328，wire byte仍255。

已有 `ReplicaRootPlayback` 接管时用AIActor作键登记，`GetDeltaTime` hook通过动画器原生缓存的 `aiActor` 一次查询，读取该主机倍率。随后保原生黑化倍率、OverrideTimeScale、ignoreTimeScale和maximumDeltaOneFrame顺序。未接管、Boss/Meduzi专属、同伴、无actor或不同actor均回原方法。没有每帧层级扫描、新子动画映射或InstantSlow/Compose改动。进入0倍率时沿现有冻结对齐逻辑恢复正确停帧，提前完成的Once可在解除停时后续播。

主控明确扩入同根因的原生绑定子动画：Tesla独立只读资源确认PhaseSpider/thorax（6帧7fps Loop）、Tarnisher/vfx（12帧10fps Once）、DynamiteGuy/vfx（4帧6fps Loop）三者 `AIAnimator.SpecifyAiActor` 都指根，根与子GO均active、AIAnimator enabled，ignoreTimeScale为0。原生 `AIAnimator.Awake:353` 通过 `BraveBehaviour.aiActor` 设置共享BraveCache；Mod在Instantiate后才关闭组件，不清缓存。同actor动画自然使用同一主机倍率。Coal eyes和ToadieScepter没有该actor绑定，保原生时钟。资源/源码顺序证明不是Unity Awake执行证据。

`Restore` 先移除actor映射，才恢复根音频/帧/完成委托；`NetworkEnemyReplica.OnDestroy` 复用Restore。正常交还再销毁不重复订阅，直接超时销毁/清场也释放映射。同actor子在根交还后一起回原生取时。

作者最终回归 `test_enemy_root_time_scale.ps1`：真实发送/接收方法、完整pending采纳区块、根播放、取时hook、产品清理方法，加实际反编译 `GetDeltaTime`/`LocalDeltaTime` 方法体。相同13例在基线13例行为失败（每例首失败停止），候选13例117项0失败。覆盖零/0.25/1/1.25倍率、延迟绑定、旧包拒收、晚协程写0.73/0.67不覆盖权威时钟、InstantSlow同倍率不双乘、原生覆写优先级、Once停时/恢复、同actor三子槽与无actor正控、交还/销毁。网络、Unity对象、协程调度与画面仍为边界桩，不宣称真实游戏调用。

`inspect_enemy_root_clock_binding.ps1` 只读安装程序集IL，6项确认Awake、共享缓存setter/getter、同GO缓存、实际GetDeltaTime调用及黑化倍率。第一次工具匹配把callvirt写成call而失败，已修匹配；原失败保留。不是运行原生方法。根夹具第一次缺sprite.gameObject.activeInHierarchy桩而编译失败，后补桩；编译失败不计产品红例。

邻接：根33例132项、特殊动画15项、身体高度46项、枪姿1412项、BeamHold全接线58项、状态/形态刷新33项及8变异通过。最终完整545源编译0错误100警告（`etgm-root-r3-build2-20261120`），无部署。旧 `test_enemy_presence.ps1` 缺既有AIBeamShooter桩，编译BLOCKED；旧replica lifecycle入口含哈希门未运行，不把旧失败改绿。

根输出为 `%TEMP%/etgm-root-r3-clock-red2-20261120`、`etgm-root-r3-clock-green4-20261120`、`etgm-root-r3-native-binding2-20261120`；旧red/green1-3保其真实日志。独立静态/执行结论和组合兼容验证由主控另记。

独核曾担心销毁/排除用例未绑定actor，后核 `State` 工厂已统一赋值而撤回误报。期间已补6个纯测试断言，显式要求直接销毁前确实接管、五排除例都有actor；产品不改。作者新输出 `etgm-root-r3-clock-green5-20261120` 为13例123项0失败，旧117项通过记录保留；该增补不声明额外产品缺陷。

## 审计覆盖与排除

- 已沿根快照采样、准入/序号、pending建体、根播放、存在与碰撞施加、根接管/交还、离屏停车、断流保留和复制体清场追踪。子动画、枪姿、Boss和死亡表现本体由其他支线负责，只读取必要交界。
- 已核六个形态适配器、分组行为扫描、D4序号/刷新与Keybullet普通/黑化淡出恢复。#371正文及26条评论、#1287/#1289/#1299正文/评论已读；#202与#242旧材料用于边界对照，旧失败、尾11失配和原实机验收均不改写。
- 根库特殊wrap只读扫 `enemies_base_001`、`shared_auto_001`、`shared_auto_002`，正常小怪未找到实际调用的RandomLoop/RandomFrame/PingPong根链。PotFairy的pot_idle和PedestalMimic的tell_idle仍未由根AIAnimator绑定，不凭库命中加分支；Shelleton四条头部move为Single，本来不续播。
- 普通根主动Stop/Pause/清clip的全反编译检索未发现本范围新增具名路径；AIAnimator的Stop紧接Play，不按中间态新立故障。停车时原生时钟仍可推进，但无新的可见失败证据，本轮不猜测冻结策略。
- Form修复独立提交 `a1193b34`；根时钟另立#1313提交，不混入#1314。

当前结论仅对应具名源码与离线机制；真实Steam、四端、像素、帧时收益、全流程及跨通道时序未验。

## 生成物清理

完整编译入口已清自有compile scratch且不保DLL；高度、枪姿、BeamHold、旧presence入口各自清掉登记生成源/EXE并保日志。根、Form、Keybullet、特殊动画、刷新套件TEMP生成源/EXE的清理命令被自动审批拒绝，理由仅为blocked by policy，整条未执行。记BLOCKED，不改方式绕过；这些目录仍留生成物，必要红绿日志/结果保留。未触local、正式插件、游戏资源、存档配置或.codegraph。
