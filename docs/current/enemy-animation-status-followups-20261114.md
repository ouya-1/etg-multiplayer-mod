# 小怪状态后续实现与核验（2026-11-14）

父审查#928，候选台账#942。原实现基线96701a6b；本次从已合944–946的main667053d2正常融合947/952/957/958及其它积压，完整组合状态见[积压台账](issue411-pr-backlog-20261111.md)。本页只记状态三票的当前实现与原失败，不作实机验收。

## #1905 射手本地接触与权威受击的边界（2026-11-27）

基线 `1bd40f24`。`0x8B` 是主机的敌怪状态与受击序列，首份建立基线、序列变化才播权威闪光；`0x21` 确认客机报出的命中请求，另有 LifeOrb、Punchout 等既有确认效果。本项只给射手本机一个物理接触提示，不以接触代表扣血、击杀或结算。主线离线对照：`0x8B` 序列 600/600，九种破坏序列的变异均被检出；LifeOrb 回执 20/20，Punchout 既有回执 26/26。这些是改动前的对照，不证明新提示已显示。

安装程序集的 `Projectile.OnRigidbodyCollision` 先判断 ghost 碰撞例外，之后只有一条虚调用 `HandleDamage`。提示在这次调用前取原碰撞点，不改其参数和返回值；物理接触包括最终未扣血的情况。客机只认本机玩家持有、且非世界弹表中的弹丸。目标须是同层仍登记的同一副本；蛇身分离刚体通过其显式 `aiActor` 归属，不能只查身体父节点。UI 只保存最近一次接触，在下个可绘制帧用原视口投影画空心框，0.12 秒失效。无新增包、材质写入或逐发游戏对象。整合源码按安装版引用全编：647 源、63 PNG、18 引用，0 错 48 警。

`tests/test_shooter_contact_cue.ps1` 直接读安装程序集的碰撞前段，对比原虚调用与经产品插桩的虚调用；引擎、伤害返回和 GUI 是托管替身。在未收包、伤害还没返回时，HUD 已向 `GUI.DrawTexture` 提交接触点周围的四条边。随后依次处理首份和增序 `0x8B`、指定序号 `0x21`、框到期和迟到回包。另测独立蛇身节段、连续接触只留最近一点、遮罩与换层清除；ghost、无主、他人弹、世界弹、非敌目标、退役、同号换身、异层和主机均不画。

独立执行者在集成候选 `2ed77b61` 用四个单独的 PowerShell 7 进程复跑同一入口。`Current` 通过；`NoContact` 在 1.000 秒缺框，`SuppressFlash` 丢失增序权威闪光，`ReplayAck` 在 1.121 秒仍画框。三个负控均成功编译，在预期运行期断言失败而被检出，四个检查进程均退出 0。这里的时间是夹具时钟，不是网络延迟。

独立静核未见阻断。视口裁接触点中心，贴黑边时框线可越出约半框，不以敌人根渲染器可见为触发条件。集成产品上另跑既有 `0x8B` 600/600（九种变异均检出）、LifeOrb 20/20、Punchout 26/26。状态序列两次 TEMP 均归管理员组、无活跃可执行文件，按所有权边界保留；全编临时编译文件和 Punchout 生成物由入口清除。专门回归只在内存编译。未用 WINDOW，未做 Unity 像素、帧延迟或真实 Steam 实测。

## #948 稳态颜色与Flash

PR952读CurrentOverrideColor，FlashState以elapsed=-1表示未播放。合并独核发现原候选在绘色后累计旧帧delta，10→30ms与暂停首拍不合原生yield恢复顺序；现首次绘白，后续先累计当前BraveTime.DeltaTime，再判断40ms终点与Lerp。新增变delta/暂停首拍/长首帧与再次触发检查：当前23/0，旧源码配新用例23/5真FAIL。

已实际执行：修前15checks/5FAIL、修后15/0；sequence600/0和9/9变体；完整编译482源/63PNG/18依赖、compiler/runner0、101warnings/0errors。完整执行与清理日志：`C:/Users/admin/AppData/Local/Temp/etgm-enemy948-checker-20261114-20dd149c3e2e4be9b4e19f306894410c/result.log`；build轻量result.json同GUID目录。自有TEMP生成物清完，无清理BLOCKED。

此前独立静态代理因API403终止，旧BLOCKED保。本次新独核已完成：无代码阻断，确认真实三方法切片、稳态读色、游戏时间曲线与pending/首序号/回绕/重复分支。未动态覆盖中途换源色、同帧两次新seq、缺失材质分支；同帧Apply先写稳态/下一Flash Tick恢复曲线是明确帧内边界。独核未重读主仓原生反编译原文，原合同由前次反驳与本轮主控核对。不是实机/像素验收，不追加这些为票面子项。

上段15/0及旧完整编译属于原候选结果，不替代本次修补。组合序号600/0、9/9变异；不补实机勾选。

## #949 Keybullet

PR957淡出直接读取actor.aiAnimator.CurrentClipProgress，body/shadow按同相位写alpha，保各自原alpha、末写比较、外部新值与shadow替换恢复。原修前106/9、补替换影子用例后110/11失败均保；原最终及当前组合各110/0。原完整482源/101警告/0错误仅属原候选；当前完整组合另见积压台账。

原生进度成员在AIAnimator.CurrentClipProgress，而非tk2dSpriteAnimator；主控已核反编译getter直接读spriteAnimator.ClipTimeSeconds/(CurrentClip.frames.Length/fps)，不依赖AIAnimator.enabled。

## #950 快照稳态恢复

PR958已实现Status/Form每1秒重发当前状态，变化仍即时发；保Status60条与Form64条分包，刷新不递增变化序号、不重启闪光。原修前30/11、中间33/13与33/1及三轮编译BLOCKED保；当前组合33/0、8/8变异。旧sequence夹具新增刷新常量/字段，六次变化用例放在0.6秒内，保独立刷新测试及600/0、9/9变异的辨别力。

## 其它已交与缺证

PR947退役及PR956垂直力已纳入兼容281组合。零号capture夹具补codec依赖后8/0。普通枪、拟态双枪、根/D2积冻与Met重播均已合入。PR1250 同步 Tarnisher 咬空时 C3 的实际速率，普通资源中途停播仍缺具名写者。PR1243 修复 Cubulead 冻结回退描边、Meduzi 入场重复音效与 Fusebomb 火焰子槽发声。compat320 组合通过根 82 项、死亡 99 项、帧声 441 项及原生四处音频调用。父 #928 源码审查4/4，#942候选审查2/2，均开放。

## 2026-11-18 碎片清场与 Boss 部件深度候选（父 #928、#332）

`fix/enemy-animation-shards-r2` 基于 `f35a0571`。`ClearEnemies()` 释放 0x1B 的捕获对象、捕获标记、实例归属、旧碎片 ID、发送批和待重放记录。0x1B 与死亡附属物各自的 4096 行 trace 预算在拼串之前检查。`BossChildren` 和 `ReplicaParts` 只在垂直状态发生变化时调用 setter，每拍仍按所属路径应用材质、更新深度。

离线回归覆盖同层迟到与新层复用零号 ID、trace 关闭与最后一行及满额、平放和竖直的稳态与往返切换。碎片 29 项、零号捕获 8 项、头盔 85 项、Boss 子精灵材质 48 项、节段 531 项均通过。完整插件编译 528 源、0 错、103 警告。实机及独立验收待核。

未用WINDOW，不倒填N/T；无实机/部署/发行，原#369/370/371/v7FAIL/#194缺证保。未触local/正式DLL/资源/存档/.codegraph或他人WIP，不承诺后台合并。

## 2026-11-18 发送批次分配候选

基线 `ae84f557`。形态与死亡附属物单包直接从队列编码，跨包时保留入口快照供外层发送继续使用。形态与旧版一样在刷新结束时清队列。死亡附属物只移除成功前缀，失败尾批及回调追加项继续等待。0x1B、0x1A 和 0x70 直接写入各自拥有的报文。Coal 的普通主机枚举经独立源码核对，绑定写视图表，采样写批，广播成功后写视图序号，发送路径只读 `enemyStates`。

`tests/test_enemy_batch_allocations.ps1` 在 x64 CLR 上用基线和候选实际发送切片预热后各运行 1024 批，按线程统计 B/批。形态64条 3440→952，死亡附属物8条 3952→568，碎片16条 6144→480，死亡描述符8条 472→152，Boss空包 104→40、单条 1128→144。Boss 计量从帧列表就绪开始。单包重入、跨包改队列、部分发送失败、死亡流序号及 Boss 字段布局通过。私有构建 530 源、0 错、102 警告。

## #1248 专用帧成本修复

2026-11-19，PR1255 已合入，#1248 源码交付3/3关闭。原始基线 `79b20e57`，候选快进 `53e86787` 后恢复自有差异，独立修复不改 compat320/wire255。后续与 PR1253 过去爆炸、PR1254 高级龙光斑正常合并，最终源码 compat321/wire255；未发行部署，停止扩审。

- 龙发送采样保留原 `Encode` 产物直接广播；蛇王纯观察采样用共享字段判据，发送时编码一次。两路客户端组帧后不再为校验丢弃编码，单独调用视图的准入保留。`ValidFrame` 与包校验复用身份、姿态、扩展、裁剪判据，没有复制整套 `Encode` 条件。
- 七处专用网格及 #1236 两处仅缓存实例、世界 rotation/lossyScale；首次读取实际取向。稳定姿态不写垂直 setter，旋转/缩放先写 transform 后重建，native 帧/flip/局部scale setter及深度路径保留。clipped 的原生 Build 不消费世界旋转，不为纯转向建网格。BossChild 主机不创建客户端缓存。
- 材质变更不作为网格缓存键，不增加跨路径 shader/纹理缓存。蛇王描述符最终单次应用；节段只销毁显式拥有的材料，不调用 `renderer.material` 隐式克隆。Dragun 的 `Source.sharedMaterial` 只读：每实例独立材料，同资源两实例可处于不同 atlas；SIMPLE 仅写自身 atlas，COMPLEX 保作者纹理和原地属性更新，替换/转 NONE/缺席/Dispose 只退役自有副本。Gull 原生隐藏尾段切 NONE 显式 `ForceUpdateMaterial`，不靠网格重建恢复 atlas。

原生依据：`decompiled/tk2dBaseSprite.cs` 的取向 setter/普通sprite世界姿态顶点，`tk2dSprite.UpdateMaterial` 的 SIMPLE 回填和 COMPLEX 直接返回，`tk2dClippedSprite.Build` 局部裁剪及 `GatlingGullOutroDoer.HandleSequence` 尾段 NONE/ForceUpdateMaterial。Laplace 实际资源盘点的龙 effect 均 mode0；两种 override 反例为真实原生 API/已支持入口的本地机制用例，不声称现役龙资产已发生共享污染或实机失败。

### 本轮红绿与输出

以下路径均相对该隔离树。Dragun `build/dragun-intro-sampler-visual-20261119-002852-521`：67项/18变异及原生 API 编译；借共享写纹理、COMPLEX误回填和自有材料未退役三项变异均编译成功且目标失败。同资源两实例、稳定不建网格、原地属性变化、转 NONE/缺席退役通过。最初夹具未接作者 VFX 池的 `resource not declared` 失败保留。

Gull `build/gull-outro-20261119-004021-782`：228项/30变异通过，`tail-material-mode.log` 目标1败；先前 `003840` 的1败是在错误资源已关闭该流后继续接包的夹具问题，改为直接执行原产品 Draw 尾段，旧失败保留。修前 HEAD 龙稳定重建及节段同取向转动反例见 `build/prior-9337faf408534ab7b9f005be7ec38572`，未改写。

Wall `build/etgm-k2-dw-28d24ce5817f4f11964815299ee00e55`：566项/256变异及原生 API 编译通过。当前涉及测试的哈希计算/同步判定已移除，保输出目录所有权、进程边界、真实来源及失败判定，历史结果不改。B9 `tests/test_bashellisk_frame_parity.ps1` 改为跨旧/新 codec 准入、长度及解码字段语义859用例：正常float、NaN/Inf/边界、seed、clip、presentation、材质、分包/满包/255上限和非对称数值端序；不比较整包字节，不新增哈希门或身份回执。初版比较particle复用槽及NaN失败保留，不代产品失败。

采样→广播原包回归：龙 `build/dragun-intro-transport-20261119-003127-672` 57项/7传输变异/5捕获变异；蛇王捕获 `003131-951` 22项、lease66项/17变异，传输 `003139-043` 50项/10变异及原生 API编译。蛇王 wire `build/bashellisk-death-wire-20261119-004021-874` 5608项/16变异、材质 `build/bashellisk-materials-20261119-004027-248` 1064项/142变异；节段 `build/replica-body-motion-20261119-004124-158` 534项/15变异及原生 API编译；BossChild `build/boss-child-material-20261119-004127-308` 50项/4变异和4接线项；坦克 `build/treadnaught-final-124dd5bdf27940c3939d63f23c4aa8e5` 现役基线/变异及原生 API编译通过。坦克默认输出重复拒绝保留，重跑使用新目录。Beholster `build/beholster-charge-20261119-003706-121` 270项/现役变异及API通过，专用charge/StatueEye切片279项通过；旧基线含退役Meduzi夹具的编译失败保留，最新主线已移除此夹具。首次接线检查仍匹配旧无名transport row失败保留，改匹配现役命名行后通过。

完整插件编译 `build/product-gull-tail-final/result.json`：532源、63PNG、18引用、0错、102警告。固定头 `07cda126` 独立执行覆盖准入语义859项、Dragun67项、Gull228项、Wall566项、节段534项、charge/eye279项、Boss子件50项及Treadnaught220项，全部通过；独核放行，不当原生像素验收。最终光斑组合81项、18变异、根82项、死亡99项、过去爆炸60项及蛇王表现/集成通过，再编译532源0错102警告。三项已勾，原失败/缺证保留，实机未验，未用 WINDOW。
