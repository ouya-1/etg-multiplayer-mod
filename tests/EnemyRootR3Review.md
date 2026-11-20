# 敌怪根动画、复制体与形态第三轮审计

2026-11-20，基线 `eb77029b`。隔离工作树 `etgm-anim-review3-20261120/root`、分支 `fix/anim-review3-root-20261120`，启动已核绝对路径、Git根/分支/干净状态/HEAD，PowerShell 7.6.5实际命令含 `-NoProfile`。父规则缺失沿主控确认；主仓CodeGraph只读查询，结论回到当前源码和反编译。已读前两轮专题，未重复其验收。无游戏执行、部署或发行；未用WINDOW，N/T不适用。

## #1314：形态记录遗漏公共存在状态

`ReadEnemyForm` 的Bloodbulon/TBulon/Shelleton只填state，Keybullet只采IsGone；接收 `ApplyEnemyForm` 却无条件应用隐藏和碰撞两位。#1299只修GripMaster，没有覆盖其余适配器。

正常触发可由Shelleton落坑再生说明：原生 `AIActor.FallDownCR` 在3397行起写 `CollideWithOthers=false`、`IsGone=true`；`ShelletonRespawnController.CustomPitDeathHandling` 在首次落坑调用 `RecoverFromFall` 并进入 `RegenerateFromNothingCR`，身体继续存在。处于掉落阶段的D4不能把原生存在状态恢复到默认值。主仓实际 `enemies_base_001` 已读Shelleton根AIActor、AIAnimator及形态组件绑定；未执行Unity落坑。

补丁在形态采样入口统一采两位，删除GripMaster/Transform/Keybullet重复读取。原adapter/state、transition、刷新和序号不变，不增协议字段。

作者回归：`test_enemy_form_receive.ps1` 编译完整Form/Keybullet/Wire产品文件，新增四适配器的隐藏/碰撞组合、同state改变、同号刷新和恢复；同一157项在基线48失败，候选0失败。测试用边界桩设置原生状态，不冒称运行了原生掉落协程。邻接D4 wire84项、Keybullet133项通过。

输出位于 `%TEMP%/etgm-root-r3-form-red-20261120`、`etgm-root-r3-form-green-20261120`、`etgm-root-r3-form-wire-20261120`、`etgm-root-r3-keybullet-20261120`；红例是真实行为断言失败，保留结果。完整组合编译、独立命令与反驳核验由主控另记，作者测试不替代独核。

## 审计覆盖与排除

- 已沿根快照采样、准入/序号、pending建体、根播放、存在与碰撞施加、根接管/交还、离屏停车、断流保留和复制体清场追踪。子动画、枪姿、Boss和死亡表现本体由其他支线负责，只读取必要交界。
- 已核六个形态适配器、分组行为扫描、D4序号/刷新与Keybullet普通/黑化淡出恢复。#371正文及26条评论、#1287/#1289/#1299正文/评论已读；#202与#242旧材料用于边界对照，旧失败、尾11失配和原实机验收均不改写。
- 根库特殊wrap只读扫 `enemies_base_001`、`shared_auto_001`、`shared_auto_002`，正常小怪未找到实际调用的RandomLoop/RandomFrame/PingPong根链。PotFairy的pot_idle和PedestalMimic的tell_idle仍未由根AIAnimator绑定，不凭库命中加分支；Shelleton四条头部move为Single，本来不续播。
- 普通根主动Stop/Pause/清clip的全反编译检索未发现本范围新增具名路径；AIAnimator的Stop紧接Play，不按中间态新立故障。停车时原生时钟仍可推进，但无新的可见失败证据，本轮不猜测冻结策略。
- 主机根只采ClipFps而遗漏LocalTimeScale的正常减速缺口已交主控建#1313，单独实现与记录，不混入#1314。

当前结论仅对应具名源码与离线机制；真实Steam、四端、像素、帧时收益、全流程及跨通道时序未验。
