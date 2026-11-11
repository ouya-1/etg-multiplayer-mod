# #565：原PR567补实际玩家尘效

## 2026-11-11 主线整合

基线PR742 `16ef5c3d`；独立候选`6a27f216`，最终与#560顺序整合`5edb733a`，协议246/0.246.0。保原0xDC/48B/ReliableNoNagle、owner不回声及原资源位置/颜色/池语义，不改玩家移动伤害。旧诊断/失败/缺证作为下文历史保留。

独立候选435源编译通过；组合439源/63PNG/18引用、compile0/0错误73警告。两次真实模型正例140/0，五负控85/21、140/1、140/3、140/2、140/3，全compile0，负控runtime1/unexpected0。140构成为20 wire、86模型、31 Cecil计数/有限签名和3静态字符串检查，不是140个Unity行为。drop-capture反转LocalVitalsReady导致缺包，各分支先FAIL再跳后续55项（31+16+1+1+6），故只跑85；不是删hook或旧Git基线。echo后两红含累计计数级联，不称独立产品缺陷。

夹具从真实Protocol源码生成当前Revision常量，不再固定227。组合opcode188可达/0不可达，policy187行/1未分类/88分流差异只按脚本诊断记录；角标42/0与0.246.0。独立静态与模型证据核验支持有限源码接线/行为，真实Harmony作用于手写假体；实际pool、动画/粒子自然退休、运输及原生条件未验。

命令与原日志：`%TEMP%/etgm-triage-20261110/parallel-565-r1/`及`integrated-560-565-{build,models}-r1/`；内部模型`%TEMP%/etgm565-{parallel,integrated}-model-r1/`。两模型compile目录已清，保全部原日志/result和组合DLL；旧Pending清理字段不改，后续cleanup.json补记。

**当前进度：已勾 1/4（本轮 +0）**。S2真实旧基线红绿仍缺，不以五变异补勾；R1/R2实机未验。按用户要求合入即关本票及原PR567，行政关闭不等验收。未实机、部署、发行，未用WINDOW，N/T不适用。

## 基线与范围

原PR567只有93行诊断，不是产品。本輪main owner将当前状态文档提交/同步`8437eb87`、释放写集后，重新核tracked/index空，才创建自有无local sparse `etgm-565-dust-runtime`，原topic正常merge基线`ff094f9b`。产品提交`f4f32fa7`，6src +295/-2。不改主树/他人候选；协议227/0.227.0、消息0xDC已与原生/内容owner协调（DB/155、224/228分别让位）。

原版事实：`decompiled/GameActor.cs:431`至`:515`八个实际SpawnVFX保原timer、隐藏/飞行/pit/地面/冰/Goop及Override/Ghost/Table选择；水`:468`后写材质色，Table`:520`后改高度/深度。`PlayerController.cs:1841`真实grounded边沿生Land，`:7388`Custom优先，`:7392`调用原DustUpVFX八向映射。不能从body帧、位置差、固定0.2秒猜事件。

## 实际实现

- `EtgMultiplayerPlayerDust.cs`：只安装原GameActor.Update、PlayerController.Update/PlayDodgeRollAnimation、DustUpVFX两个Instantiate共五方法。transpiler替原spawn/调用处，所有原函数先执行，保原参数和返回值；不全局hook SpawnManager、不重跑玩家移动/伤害。
- 原Update postfix读取真正spawn结果的world position、FlipX/Y、HeightOffGround和water `_OverrideColor`；Land/Dodge包住原DustUpVFX、原方向镜像写完才完成捕获；Custom独立原分支。原actor必须是本端Primary，AI不冒领玩家slot。
- 资源键为具名DustUp字段/sharedSettings额外Cheese/Web/Table、Ghost/RatDoor固定资源与角色Custom；没有任意外部资源路径。接收原SpawnVFX、池选项、最终颜色/朝向/高度，不把VFX挂到会继续移动的ghost上。
- `EtgMultiplayerPlayerDustWire.cs`为48B typed event，Mod入站一次校验。World双向接线、TransportPolicy ReliableNoNagle事件。host收到client原事件在本地播放并广播，client owner不回声；连接上行水位/host统一下行序列、现floor清理照旧，不建另一重试框架。

## 只读资源核对

原PlayerBullet.CustomDodgeRollEffect根`-498016886127579008`是`VFX_RubberBullet_Launch`，原root含tk2dSprite/Animator/SpriteAnimatorKiller，无子层；不是通用八向尘效。其他常规player Custom空，RogueShip/CoopShip原DoDustUps=0，不补造它们的尘效。

实读三包及Castle sharedSettings：RatDoor、Ghost、Run、FootSplash、WaterRipple、Land、四具方向资源、Cheese/Web/Table均为root绘制/Killer；WaterRipple另有AudioAnimatorListener，保原prefab，不在本票声称其声音实听通过。共享配置原Cheese根`-751980655475761673`、Web`-645864779144280731`、Table`-1331756574767548769`；RatDoor唯一运行期Override writer是原隐藏门位置逻辑，不修改它。

首次错误AssetBundles路径、只加载brave导致外部CAB未解析两个只读失败保留；沿实际`StreamingAssets/Assets`三包加载核实，没有写资源/副本/缓存，不提交游戏材料。

## 真实离线执行

`tests/test_player_dust.ps1`编译两份实际新产品源码＋`PlayerDustTests.cs`，真正Harmony installer在手写native fake上运行；Cecil只读原程序集，不运行Unity方法体。输出`%TEMP%/etgm565-dust-clr-0083a80bb6bb458ca364824285ca0222/result.json`。

| 切片 | compile / run | checks / failures / unexpected |
|---|---|---|
| 原产品 | 0 / 0 | 140 / 0 / 0 |
| 删除捕获 | 0 / 1 | 85 / 21 / 0 |
| 删除原water后改色 | 0 / 1 | 140 / 1 / 0 |
| 删除接收FlipX | 0 / 1 | 140 / 3 / 0 |
| 删除池选择 | 0 / 1 | 140 / 2 / 0 |
| owner重复播放 | 0 / 1 | 140 / 3 / 0 |

正控覆盖原run/两water/cheese/web/table/ghost/rat选择、后改水色/table深度、原节拍/无事件分支、八向/Custom/Land、client上行→host播/转发→owner与observer、重复/槽位；五负控普通断言红而非编译/异常假红。fake运动/timer/地图/资源/pool是边界替身，不代表原游戏所有条件的执行覆盖。

Cecil实际GameActor8、PlayerController Update0直Spawn/roll1、DustUpLand1、DustUpDodge16调用及3/4参数签名通过。原source接线静态另分；CLR中重置接收位是fixture操作，不代真实floor流程。真正Unity pool/AnimatorKiller/粒子退休、光照/碰撞/真实传输/Steam四端、发收same tick均未验，R1/R2不勾。未用WINDOW，N/T不适用。

现役main opcode gate显式本src：173/173可达、0unreachable；policy172行/0reasons，剩1未分类为外包络，无新消息遗漏。executor首用Get-Command不存在误替代“无活跃csc”核法，不能据此证明执行前独占；命令运行结果本身保留。随后完整编译要求实际Win32_Process核，不改成旧核验已成功。

唯一PR417 tool`c9be5d38`显式本src，Plan/full各一次：397src/63PNG/18refs，full exit0/0错误73警告，child EXITED/drained、无Retain、scratch自清。结果分别`%TEMP%/etgm565-dust-plan-a10920b8280346f99adc1ec944b91626/result.json`、`%TEMP%/etgm565-dust-full-bfefb160ffa5474da994f7a8848a4b1f/result.json`。sourceHead记录提交前`ff094f9b`，该次实际6src随后提交`f4f32fa7`，不借原base无改源证明本产品。

版本角标新候选42/0、规则0.227.0，`%TEMP%/etgm565-badge-d91c39c8f40346a98f94b2a40f3dcc87/result.json`及result.log，脚本自清副本/EXE。Hume独立测试静审确认实际两个产品源、Harmony行为及五普通负控，未发现具体测试错误；“没有额外GetPatchInfo断言”不等于补丁未执行，fake行为链成立，但真实Unity安装/生命周期仍未验。

Parfit源码终审有限接受。其初将原Goop读取先后当同步缺陷，经原`GameActor:462/468`实际SetColor→同spawn结果postfix→typed RGBA→同prefab重放链证伪后撤回；原版写旧色/clear/新色都如实传，不提前重跑HandleGoopChecks或补原本没发生的事件。不为原游戏本地时序私改玩法。

当前进度：已勾1/4（本轮+1），只S1 STATIC/产品。S2已有完整编译、源绑定、实际fake绿/五负控红与独立审，但条款还要求真实旧基线红绿，现drop-capture是候选变异、不是原Git基线执行，故S2仍未勾；不把测试计数代未做的要求。R1/R2均未验。旧93行诊断/PlanOnly/失败不重跑或改写。

## 旧空实现PR复核

2026-11-07本票产品推回原PR567后，再分页读取121张开放PR，逐张按当前base/head实际Git差异核src，所有Git对象可读。零src仅三张：PR417是有工具源码的构建工具，PR468是明确S0设计（后续S1–S5另有产品PR），PR600是正常反例证伪后撤回44行无效防护的纠错报告。它们不应为凑src添加无必要产品。旧诊断#555/PR556、#560/PR562、#565/PR567和#572/PR573均已有真实源码；#457/PR461为22src、#458/PR462为9src，不能再按历史标题称尚无实现。

此核查只回答“以前提的修复PR是否没有实际代码”，不证明每PR质量、所有Issue都有实现、12机制族矩阵已穷尽或原生验收通过。完整原Goal仍未完成，须继续具名矩阵/八项判定与必要产品，不把本轮零空修复当终点。

## 清理与交付边界

CLR执行/独立测试审后核绝对范围/owner/祖先与后代reparse/活跃消费者，已清本轮compile，仅留result、十二compile/run日志与三份opcode gate结果。Plan/full仅result，badge仅result/log。唯一full入口PR417默认无Retain，不共享build/plugins/local。旧#560等清理拒绝不续删、不搬移绕过。不实机/启停游戏或Steam、部署、合并、main、发行或关票；只原PR567提交src/tests/本专题与短状态。
