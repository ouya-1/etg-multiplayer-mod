# 小怪动画全链审查（2026-11-14）

父票 [#928](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/928)。2026-11-18接续基线8c255897，正常快进文档提交f35a0571（产品无差异）；wire255/compat317。11月14日原发现和失败保留，下列原PR均已通过PR968等合入，不能再按“未合候选”排期。正式271未动；他人codegraph.json/OFFLINE_FAST与历史untracked不触。

## 2026-11-18接续审查

#1248 与 #1252 组合保留帧编码复用、共享材质只读、SIMPLE/COMPLEX 语义及原生 Spotlight 采样。组合回归81项、18个变异负控及完整532源编译通过。此前单项红绿不改写；实机未验，未用 WINDOW。

#1252 独核补充：原生脚本先关闭 `SpotlightEnabled`，已有灯根下一次 Update 才失活。采样改按灯根实际激活状态，不提前消掉贴图和灯光。新增启停交错两项在首版均失败，修订后64项通过。主机原版时点不修改，客机材质与 Pixelator 注册仅供表现，实机未验，未用 WINDOW。

#1252 独立候选接 `53e86787`，不融合 #1248。高级龙资源 `VFX_AdvancedDraGun_SpotLightSprite` 在层 22，`Dolphin_Enemy_Projectiles` 第 108 项 `smaug_eye_spotlight_circle_001`，仅贴图组件，无游戏逻辑。灯光资源为 `GBuffer_Custom_DragunSpotlight`。普通龙两项引用均为空。主机复用 0xBB 的现有 50ms 采样，按原生控制器持有的层级外灯光实例加入 live roots；贴图复用精灵记录，灯光使用 kind4 的64B记录，X/Y/Z为位置、Angle为强度、ScaleX为半径、ScaleY/SpriteScaleX为实际 `_LightOrigin`。插件0.321.0/compat321/wire255，320/321双向 HELLO 与 ASSIGN 拒收。

客机仅创建精灵与 AdditionalBraveLight，复制材质并注册 Pixelator；运动、缩放、强度和光源起点均来自主机实际值。原生 Spotlight 控制器、弹幕、追踪选择与伤害不改。关闭时该采样不再包含两条贡献，客机销毁自己的精灵、灯光和材质；流退役、离房、换层沿原有 Dispose。资源解析改用已登记的 state.guid，沿高级龙专用资源身份解析，不靠可能为空的演员 EnemyGuid。房间暗化仍由既有 RoomLighting 通道；不外推本票已补全部坑 caustics 或玩家照明限制。

固定基线同组62项修前9败、修后0败；原生第30tick启用、缩放协程4/9与8/9及第479tick归零、实际灯光强度、低质量分支、改光源点、旧序拒收、跨次攻击、退役与普通龙空资源均覆盖。SmoothDamp、Unity对象和Pixelator为边界桩，原生Update/启用/缩放方法体实际抽取，不称像素或正常实机通过。wire4742项、资源20项、传输56项通过，完整私有构建531源/0错/102警告。轻量证据在 `%TEMP%/etgm-1252-final-red`、`etgm-1252-final-green`、`etgm-1252-adjacent-a` 与 `etgm-1252-final-build`。独核待交审，不动票、不推；用户处理 #1248 同文件交界。未用WINDOW。

#1251 基线 `71d3e509`。飞行员与陆战队过去死亡协程的五处 `SpawnVFX` 调用均为三参；原版三参直接进 `Spawn`，不转调四参。保原四参挂钩，补三参到同一个 `PastSceneSpawnPostfix`。实际安装语句、死亡预制体登记、renderer 采帧、编码发送与客机视觉重放切片，修前两组三参失败、两组四参通过；修后 60 项通过，覆盖同 renderer 去重、重复包、源退役 End 和非登记/客机排除。原版 IL 31 项、渲染 30 项、协议 260 项、场景 484 项、结局 36 项通过。完整私有编译 530 源、102 警告、0 错误。仅离线验证，未用 WINDOW。

#1251 修正提交 `35bc1ca0` 融合主线 `53e86787` 后，上述爆炸、原版 IL、渲染、协议、场景与结局回归全部复过。死亡交接 99 项、根动画 82 项通过；完整私有编译 531 源、102 警告、0 错误。未实机、未部署。

#1240 基于已合主线 `4031f122`。普通复制体根动画只消费帧上的描边开关，音频由主机投递，死亡交接恢复原生委托。`AIActor.HandleAnimationEvent` 同时处理描边、音频和 `finishedSpawning`，后者会写碰撞与易伤。tk2d 直接处理的具名 `eventVfx` / `eventStopVfx` 继续走既有通道。原版 Keybullet 的完成回调可注销实体，TankTreader 的起播回调和 AIAnimator 的完成回调各自驱动下一段演出。子动画音频按实际 D2 槽位或原有显式来源登记，投递前复核父物体与槽位，覆盖 Spectre 分身换父。Meduzi 入场音效走 site 4，战斗音乐由原生切曲并经 `0xCF` 镜像。

本轮离线根动画 26/26、Met/Spectre 15/15、死亡交接与时序 55/55、音频 439/439、音乐应用 5/5，原版四个音频站点 IL 核验通过。完整私有编译 531 源、102 警告、0 错误。扩展 Mimic 夹具中三个写死协议 122 的断言仍失败。实机听感未验，未用 WINDOW。

#1240 描边复核以 `50e25fdd` 为基线。Blizzbulon 的 `spawn` 第 0 帧关描边，第 5 帧开描边。首包在第 2 帧接管、换片、Met 重播和漂移纠偏时，从目标帧向前找最近的有效开关。稳定播放由原有逐帧描边委托接续。`test_enemy_body_animation_clock.ps1` 修前新增 5 例均红，修后 11 例 38 项通过。

融合 #1239（`4316915e`）后，根动画在进入冻结时从第 4 帧跳至第 6 帧，`RestoreOutlineAt` 补第 5 帧的 `TurnOn`。切片接线前该例失败，接线后 13 例 52 项通过。连续三个冻结渲染周期内，帧事件读取与描边写入均增加 0 次，小数时钟继续推进。已停 Once 的重播与解冻续播通过。D2 冻结三档速率、wire 102 项、pending 945 项、枪姿 1412 项、Met/Spectre 15 项、死亡交接 55 项、音频 439 项和原版四站点 IL 均通过。Gull 执行阶段和候选程序集身份 11 项通过。完整私有编译 531 源、102 警告、0 错误。本轮为离线验证，未用 WINDOW。

#1240 在 `9c88d0e2` 分别复现 Cubulead、Meduzi、Fusebomb 三处反例。Cubulead 的 `attack_left` 自然到第 47 帧关闭描边，冻结回到第 46 帧时恢复此次进入 clip 的描边。Meduzi 入场第 17、29、40 帧音频由主机投递，客机专用根在入场、身体动作和潜水交接期间静音，交回根或移除时恢复原值。原版 Meduzi 的 `SpinAttackBehavior.SpawnMuzzleVfx=false`，`spinVfx=spin_vfx` 在 `AIAnimator.OtherVFX`，产品 `ApplyMeduziBodyCommand` 已回归同名 `PlayVfx` 和 `StopVfx`。Fusebomb 的 `SubbossBar` 符合 D2 的 `HasHealthBar=false` 条件，子槽 `flame vfx#0` 上 `intro_flame` 第 8 帧归主机。修后身体切片 82 项、音频 441 项通过，原版音频四站点 IL 复核通过。

`385ac1bc` 融合主线 `58a72fb2` 后，鼠王格栅与死亡交接组合切片 99 项通过，直升机死亡回放 36 项与接线 19 项通过。根动画 82 项、音频 441 项、Met/Spectre 15 项及 Meduzi 三种诊断配置各 23 项复验通过。完整私有编译 531 源、102 警告、0 错误。以上为离线验证。

#1247 基于 `2bf0b84e`。`enemies_base_001` 的 Tarnisher 根 `ChildAnimator` 指向 `vfx`，咬空剪辑 `bite_miss_vfx` 有 12 帧、10 fps。积冻时 `GameActorFreezeEffect` 调整 `AIAnimator.FpsScale`，递归写入正在播放的子动画。C3 每拍采实际 `ClipFps`，由有序 pending 交给同一槽的播放器。入冻对齐权威帧，解冻保留播放相位。C3 每条 30B，+26 为小端 float，满包 38 条共 1148B。插件 0.320.0，compat320，wire255。

用同一播放切片对照 24 项，旧版 5 败，修后全过。37.5% 积冻、全冻、解冻依次重放 6.25、0.001、10 fps，覆盖提前结束的 Once、迟到旧序和脱杖。四种专用 wire 3638 项、C3 pending/清场 38 项、子弹王 71 项、Met/Spectre 15 项通过。319、320 各自的 HELLO 与 ASSIGN 切片均拒收对方。完整私有编译 530 源、0 错、102 警告。限定离线证据，未用 WINDOW。

同包资源另核了其他专用槽。普通侍从的权杖只有 tk2d 动画器，根没有 ChildAnimator，脱杖由 0xCE 接管。Tarnisher 的 shadow 只有精灵。CoalGuy 的 eyes 由 CoalGuyController 按资源 fps 起播。DynamiteGuy 与 DynaM80_Guy 的 vfx 自带 AIAnimator，两者根的 ChildAnimator 均为空，spark 只传开关。SnakeGuy 的 vfx、BossFinalGuide 的 top half 均绑定为原生 ChildAnimator，受速率传播，客机 0xC4 按权威帧贴图。这些槽未找到与 Tarnisher 同类的积冻自由播放反例。C3 普通中途主动停播或清 clip 仍缺具名触发。

按当前实现追查根快照/复制体建立与退役、专用0x1D/C3/C4/C6、通用D2与共享播放、普通AIShooter和拟态枪手、状态/Form/Keybullet/死亡碎片、Boss根与Meduzi专用交界、双子狂暴及详细诊断。对照decompiled的tk2d、GameActor、AIActor、AIAnimator、枪手/手、Bro与具名控制器；只读原版源码，不入Git。不声称逐字通读全仓全部文件或已发现所有潜在缺陷。

| Issue | 确证与限定修复 | 当前证据 |
|---|---|---|
| #1223 | 普通状态挂件每帧取当前碰撞体上/下中心，按 1/16 量化，显隐跟随 IsGone | 修前 35 项中 8 败，修后加深度用例 38/0。序号 600 项、刷新 33 项通过，分别检出 9、8 个变异 |
| #1224 | 四条专用Wire复用已有小端writer，取消每字段GetBytes数组 | 修前3706项8FAIL→修后3706/0；单条/满批8组仅分配返回数组，不称传输零分配或帧时收益 |
| #1225 | C3 Tarnisher和Toadie同clip纠偏同步clipTime/贴图，保>2与0xCE脱落早退 | 原13/7保；独核补阈值3与权杖换clip后15/7→15/0；PingPong仅纠偏方向模型，不称原生续帧 |
| #1226 | Coal记录池每拍写当前名字，无clip清空上个实体残留 | 修前新两用例ReadRecord拒绝→修后11cases/943项；旧344项保持 |
| #1227 | 双子狂暴脸谱由墙钟改BraveTime.DeltaTime累计，保>1.5与光环 | 修前14/4→修后14/0；暂停/慢速/单次生成，仅CLR边界 |
| #1228 | `ETGM_MEDUZI_ANIMATION_TRACE=1` 开启层级、身体帧和 Unity 逐样本明细。删去 `cancelled/observed` 两个只写字段 | 初版遗漏可视跟踪入口，再次独核发现每轮射击仍输出 60 条客机日志。真实发送与接收切片在 unset、0、1 三模式复核，修前分别 2、2、0 败，修后各 20/0 |
| #1229 | 专用动作、基础动画覆盖和入场持有身体。动作交还后停用本地写帧，恢复根快照。移除实体时死亡演出接管 | 原 5 例 10 项中 1 败，首修 14/0。独核发现 BodyEnd 后仍错贴第 10 帧，退出回归 14 项中 1 败，修后 17/0 |
| #963 / PR1231 | 普通枪姿态在 24B 根快照中同步角度、翻转、挂点侧和高度。旧 33B 候选因混版准入退回 | 修后枪姿态 1144 项通过，8 个变异均触发失败，317/318 双向握手拒收 |
| #1232 / PR1234 | 普通死亡保留最后一帧的完整时长，结束时从碰撞盒中心发尸尘。鼠王按原生格栅距离选钻地分支 | 死亡时序 50 项从 24 败至全过，覆盖暂停、慢速及近格栅 |
| #1233 / PR1235 | Met 同一射击剪辑再次起播时重放。Spectre 两个分身分别交给 D2，C3 只采有权杖的侍从 | 专项 15 项从 9 败至全过 |
| #1236 / PR1237、#1241 / PR1242 | 换层清除死亡碎片，限制逐条诊断工作。形态、死亡、碎片和 Boss 状态直接编码，Coal 按现有注册表采样 | 16 条碎片在 x64 CLR 从 6144 降为 480 B/批。Coal 12 例 945 项通过，跨批失败覆盖直接追加记录的边界 |
| #1246 | 直升机死亡时独占会自行还池的小爆炸 `VFX_Explosion_Newtiny`，防止换层误删后续借用者。大爆炸 `VFX_Ring_Explosion_001` 沿原生池化路径启动灯光和尘环，根播完只禁用显示 | 旧源误删后续借用者。首修灯光掩码从 `0x00180000` 变成 `0xFFFFFFFF`，修订保留原生掩码与尘环首帧。原版 35 小、10 大爆炸逐次采样后清表，已撤回累计 45 条导致溢出的判断 |

七票修复对应 [PR #1230](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/1230)。独立执行者核对已有离线结果并私有编译。Meduzi 两处退回修订后再次编译 528 源、63 资源、18 引用，0 错误、103 警告。BulletKing 原 byte 常量溢出已修，71 项通过。状态配对初跑 10 项中 1 败，修订后候选和两种负控均得到预期结果。

冻结速率候选沿用普通枪 PR1231 的前 24B。根 `0x10` 在 +24 携带小端 `ClipFps`，满包 41 条共 1156B。D2 在 +32 携带同一字段，满包 32 条共 1160B。兼容号 319，wire255。每槽速率变化触发发送，接收端在播放或校相后写入实际速率。GunNut 根走平滑播放，PhaseSpider 的 thorax 走 D2。`test_enemy_freeze_rate.ps1` 抽取原生冻结、解冻和父子动画器速率代码。旧源三例失败，候选依次重放 8.235937、0.001、13.125 fps。根时钟、pending、保留位、端序、旧长度以及 Meduzi 专用播放已有离线回归，具名实机画面待验。

PR1239 三项共用 compat319。入冻时根和 D2 对齐权威停帧，提前播完的 Met `Once` 在解冻后从第 5 帧走到第 6 帧，根时钟修后 28/0。拟态按 `GunFlipMaster` 绑定左右槽，宝箱和墙拟态遍历顺序相反，组合枪姿回归 1412/0。Gull 的羽毛、震屏、肖像使用实际执行相位，跳过肖像和延迟落地覆盖后续剪辑的旧失败均已复现并修正，50/0。双端接纳切片 30/0，实机未验，未用 WINDOW。

#1238 的根广播头、id、x、y、身体高度与序号改用小端 writer。固定采样夹具每组调用 1000 次，1 条和 41 条满包都只分配返回数组。Met 多帧 Once 按最新相位和速率重播。已合 PR1239 的 compat319 使用 +18..21 携带双枪，+22/+23 保留，+24 为根速率。实机未验，未用 WINDOW。

清理：各实现者/独立执行者清自有可再生输入、EXE/DLL/编译scratch并保轻量红绿结果。codec旧pending因活跃消费者保护拒绝、Boss测试TEMP清理被自动策略拒绝均记BLOCKED，不换方式续删。当前隔离源码供PR复核保留；未触local/正式插件/游戏资源/档配置/.codegraph。

### #1244 鼠王死亡格栅（接续 #94、#1232）

#94 的 arena 借用鼠王身体动画器，记录了 `rat_grate` 缺失。#1232 修了近格栅直接 `pitfall` 和身体的三段时钟。两者都留有真实房间格栅的漏播。`ResourcefulRatDeathController.BossDeathCR` 等 0.66 游戏秒后调用 `OpenGrate`，该入口先封房和锁门，再播放剪辑。随后等 0.33 游戏秒才开始身体演出。原生开坑与镜头倒计时在 `pitfall` 之后。

用 UnityPy 1.25.4 直读 `base_resourcefulrat`。`ResourcefulRatRoom01` 在房间偏移 `(0,0)` 放置一个必出的 `ResourcefulRatBossRoomPlaceable`，原生 `RoomHandler` 将房间放置物挂到本房 `hierarchyParent`。控制器的 `grateAnimator` 引用子物体 `grate`，局部位置 `(16,10,10.02)`。这个物体只带渲染和 tk2d 动画组件。身体原生目标另取房间左下角加 `(17,12)`。现有房间表现路径未发现其他格栅剪辑播放器。

主机最后的身体根位置按 1/16 单位写入快照。客机在死亡移除交接前用最近已收到的 `st.net` 定位身体，按该位置向下取整，从该格的 `parentRoom` 绑定格栅。客机等 0.66 游戏秒，有绑定就把库内 `rat_grate` 交给该动画器的 `Play`。无论格栅是否存在，都从此次协程恢复的帧再等 0.33 游戏秒进入身体段。

`shared_auto_002` 中原剪辑共 9 帧、14 fps，`LoopSection` 从索引 8 持有末帧。唯一的帧事件是索引 1 的 `Play_OBJ_floorgrate_open_01`。格栅动画器没有 `AIActor` 归属，0xBF 的敌怪音频捕获据此跳过该声，播放源是格栅自己的原生帧事件。若原剪辑已在播，tk2d 按剪辑对象判定并保留播放头。门锁、坑格与镜头仍由原生导演管理。

原 73 项在发现基线有 5 项失败，清除帧事件的首版曾全过。独核发现该版失声、会倒回播放头，且缺格栅时合并等待会提前启动身体。修订的 `test_enemy_death_animation_timing.ps1` 在主线 94 项中 15 败，在首版 10 败，修正后 94 项全过。覆盖播放中索引 4、末帧循环、唯一帧声、相邻房诱饵与缺绑定。0.75 秒跨过首段时点，1.00 秒仍等待，1.08 秒启动身体。导演拒绝回归 20 项通过，私有完整构建通过。#94 的真实格栅实机画面、可听结果和双端同帧仍缺证，未用 WINDOW。

## 覆盖与诚实边界

- 已审查相关源与实际Mod/World接线片段：根身体快照/可见性/复制体绑定退役、武器/枪手、激光tell/BeamHold、Spectre、0x1D Coal眼睛、0xC4 Snake/Wolf上半身、0xC6 Dynamite vfx/spark、0xC3 Tarnisher/Toadie、0xD2通用子动画、死亡头盔/debris/碎片/爆炸/粒子、状态/形态/Keybullet与音频来源。
- 对照decompiled的tk2d Play/SetFrame/Update/事件、控制器及死亡生成合同；反编译源只读、不提交。
- #928 身体/武器从根采样、live/pending、绑定、停放与退役读至普通枪和双枪挂点。死亡/状态从描述符迟到、末帧、尸体、头盔与碎片读至表现退役，区分材质稳态与受击瞬态、Form 周期刷新及 Keybullet 影子换绑。两项均已独立复核，按源码审查勾选。明确缺证见各子票。
- 11月14日Boss intro、敌弹0x30由当时另一会话处理；本次追加Boss动画交界和时钟审查，不重复旧弹幕或挑战/钻头修复。

## 已交修复

| Issue / PR | 最小产品变化 | 真实离线证据 |
|---|---|---|
| #929 / #932 | D2编码复用已有小端writer，消除每记录11个临时GetBytes数组及包头1个 | 修前分配断言FAIL，修后97项PASS；单记录/36记录仅返回数组计量一致。不是整条传输零分配或实机帧收益 |
| #930 / #933 | C6零flags是合法全关闭状态，不再因spark关闭丢整包 | 修前真实FAIL；修后45检查、7变体、15接线PASS。第一次after旧测试针FAIL保，修针后重新完整局部验 |
| #931 / #936 | Coal/Dynamite同clip纠偏同步clipTime；诊断frame与实际lookup各如实记录 | 修前9cases/330checks三FAIL，修后9/344/0；C4冻结贴图不套此缺陷，收到frame不等实时播放帧 |
| #934/#935 / #943 | 零号碎片内部int/-1归属；状态sender cap60匹配原rx | #934两编译BLOCKED保，真实红后8checksPASS；#935旧预算桩FAIL保，真实预算595/4FAIL→600/0且9变体PASS。两产品只共享一次full |
| #937 / #944 | 根动画复用现有Seek，限流时间移到每具EnemyState | 原修前3cases/5checks/2FAIL→修后4/9/0；新增PingPong仅修后桩证据，原生Update续帧未验 |
| #938 / #945 | C3六表/水位/队列随楼层清，Toadie合法id0接受 | 修前38checks/29FAIL→38/0；完整ClearEnemies仅源码关联STATIC，对象所有权为边界桩 |
| #939 / #946 | GunHand枪/手描边分别入各自缓存，绑定一次查询 | 修前191项103FAIL→191/0；四组合/12Apply/4查询，完整Tick稳态仅静态 |

各已交票都有独立窄静态核验、固定命令执行、完整私有编译和待推index/HEAD安全检查，职责分开。#929–#935按各实际早期基线full为467源/63PNG/18依赖、100warnings/0errors；#937–#939在现役入口下各482源/63PNG/18依赖、101warnings/0error diagnostics。编译不代产品/原生通过。PR分支HEAD=各自远端已核；公共main由合并会话管理，不切/覆盖其工作区。#944–#946后续接纳，不承诺后台合并。

专题：[禁用状态](enemy-animation-disabled-state-20261114.md)、[专用播放头](enemy-animation-playback-head-20261114.md)、[零号与批容量](enemy-animation-status-shards-20261114.md)、根动画/C3/GunHand专题在各PR中。

## 11月14日遗留与当前去向

- #940/PR956、#941/PR947及#948/#949/#950均已PR968合入；实际旧失败/缺证见[状态后续](enemy-animation-status-followups-20261114.md)。三旧Scenario反射字段只作兼容，旧门不改PASS。
- #942 状态恢复、稳态色/Flash、Keybullet、枪姿态、根/D2 冻结和 Met 重播均有对应实现。C3 正常中途停播仍缺实际写者。Tarnisher 的咬空减速有原生写者和具名资源，跟踪 #1247。Fusebomb 的入场火焰子槽与 Meduzi 入场音频跟踪 #1240。

## 基线与历史证据

实际基线D2 wire95、共享播放28、Coal pending6cases/314checks、分析器32tests均exit0；旧Pending桩Play漏同步头后由#931修，不拿原绿证明连续播放。#369 23/23、#370 11/11、#371 10/10保持；v7 Spectre两槽FAIL/max12及#194粒子散布缺证不改写。严格同seq收到值、播放头与像素分开。

本轮不做实机/Steam/异地四端/全流程，不部署或发行，未用WINDOW、不倒填N/T。各功能票合入后行政关闭仍注明实机未验，不当全功能通过；父#928继续开放。

## 输出与清理

已结束固定检查的自有TEMP生成源码/EXE/编译scratch/DLL均核绝对路径、祖先重解析点、owner与活跃消费者后清理；保全部修前BLOCKED/FAIL及修后轻量result.log/result.json，无清理BLOCKED。基线wire/playback生成物也已清，不重跑删除后未运行检查。当前活跃候选源码worktree用于PR/回退保留。local、正式插件、游戏资源、存档配置、.codegraph及他人产物未动；不统计回收字节。
