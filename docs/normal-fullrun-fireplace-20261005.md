# 普通 FullRun 壁炉支线

## 范围

沿用 `tests/run_real_play_probe.ps1 -FullRun`、`RealPlayFullRun.cs` 和原有正常战斗／行走循环，不另建运行器，不使用 Boss Rush 代替正常游玩验收。

第一层在前往主线首领之前尝试原生壁炉支线：各端确认同一初始位置的水桶，最后一个参与端正常走到水桶后方并发送现有 InControl 交互输入，各端观察位移与灭火，随后正常交互开关并走入已经揭露的秘密房间。测试代码不直接调用 Kick、Interact、Break、OpenDoor 或 LoadCustomLevel，不写物体位置、门碰撞或生命值。

初版选桶仅支持同房间、北向、无阻挡的一次踢动路线。2026-10-06候选增加双人侧踢／主机身体停桶／再次北踢，详见末节；它仍不是任意布局搬桶规划器。没有满足条件的桶、壁炉已灭或缺少可识别入口时记录 UNCOVERED，没有修改地图、生成桶或补发水迹。

## 证据与判定

- 各端 `fireplace-route.tsv` 分别记录 `barrel-motion`、`fire-extinguished`、`switch`、`secret-passage`。
- 已开始但中断的阶段由最终收尾转为 FAIL；未观察的阶段保留 UNCOVERED，不能伪造通过。
- 灭火需要 FireObject 不活动且 GrateRigidbody 已禁用，不能只看画面。
- 开关的 IsOpen 先于原生开门动画完成，因此不能当作穿门证明。
- 实际通行复用原生离房判定：同一 DungeonData、同一网络楼层、正常存活／输入状态、相邻原生房间连接，以及 CurrentRoom 和刚体中心所在格同时抵达目标。
- `combat-result.json` 单独提供 `fireplaceRouteComplete`。UNCOVERED 不会否定普通五层已完成的事实，但不能计为壁炉或全量验收通过；支线 FAIL 会使战斗验收失败。

## 离线验证

最终导航回归：`build/fullrun-navigation-20261005-005012-749/`，403 项检查、121 种变异检出；`summary.json` 明确 `nativeUnityExecution=false`，`source-manifest.json` 保存冻结输入身份。

相邻终局回归：`build/fullrun-ending-20261005-004737-950/`，52 项检查、13 种变异。按键绑定回归：`build/fullrun-bindings-20261005-004738-111/`，21 项检查、7 种变异。

当前入口仅编译：`build/real-play-20261005-005012-864/`，`COMPILE_ONLY`、`launched=0`。该轮体验报告缺少帧率、卡顿、连接、CPU／GC 和原生运行数据，均为未知／未采集，不是零或流畅。

| 文件 | SHA256 |
| --- | --- |
| tests/RealPlayFullRun.cs | 0BA6237BDACC5A18A093EBFBBD136883C82D135D5660C6A358EFA5178DA51AFE |
| tests/RealPlayCombat.cs | 7565A3AE777368594F440A4FA0EF4E4186CD3C0E76C4CC8F11AB291E836C547F |
| tests/FullRunNavigationTests.cs | D5B49AE7C5F3FDA8634330D3388FA267CB970B10D5B094596C4BB3F73FEFD979 |
| tests/test_fullrun_navigation.ps1 | 00B405A0BBB06F3DF557CCAAB099F79278218D93DC4F989DA3E99F7B03497E6E |
| build/EtgMultiplayerMod.dll | 864B73681F5B8924B8F4010CDE3A0403B2270F67221FB306DA15C9B576BB78C7 |

## 历史冻结时未完成

本增量只覆盖同层壁炉秘密通道，不包括开锁并下到下水道、取得并保留徽章、开启修道院、老国王战斗及战后离房。隐藏路线、多局编排和所有任务的逐项总报告仍需接入。产品仍为 p99 水桶／壁炉候选，未部署正式插件，未启动实机；LOG1004-02／04 等任务保持开放。

## 当前隐藏路线取证

同一入口已经接入Abbey七世界路线。此前第五轮实际找到原生壁炉并正常
激活房间，但未选到满足北向一次踢动条件的水桶；不能据此说地图没有桶。
当前在正常走入壁炉房之前、走入后各增加一次只读候选快照：
扫描房间层级中的未激活KickableObject，并合并同房间已脱离层级的活动对象，
记录原生实例、位置／速度、破损状态、水迹配置和两条北向路线判定。
每阶段最多64条明细，额外数量明确报告，缺失属性记unknown。
两次集合不同仅证明对象离开本次扫描集合，不直接等同于已被玩家打坏。

未改原来的选桶、交互、运动、破坏或灭火判定，不补桶、不激活对象。
实际诊断方法及既有导航回归550项／174种变异通过：
`build/fullrun-navigation-20261005-162509-118`，原生边界为桩。
现有Abbey入口原生引用编译通过：
`build/real-play-20261005-162509-293`，launched=0。
下一轮合并总击杀候选，沿用种子892748981、原备份主机存档、全新客机、
glcore／single、window捕获和原生过场，实际尝试Abbey路线。
图形配置是诊断配置，不能作为默认D3D11或性能ABBA通过。

## 原生双人运桶候选（2026-10-06）

针对第38轮战前自然桶偏离单次北踢路线、战后不再可选的缺口：

- 走向壁炉的正常战斗期间，仅在射击或翻滚路径会穿过已观察的天然完整水桶时不发该输入，
  包含身体余量及当前枪的散布角；不保护桶、不改敌弹、生命、碰撞或原生破坏。
- 优先单次北踢，否则仅双人考虑同房间两段垂直路线。横向2至40单位，按0.25单位检查天然地面、
  占用和房间归属；随后仍复用北踢候选检查。不是运行时物理成功预测。
- 主机读取实际可碰撞的非触发PlayerCollider与桶的边界，正常行走到侧向停止位置。
  客机正常走到另一侧，经双端屏障后按原生交互键，产品在主机原生执行。
- 两端都必须观察原桶移动超过0.25、实际停点距目标不超过0.35、速度平方不超过0.01，
  位置漂移不超过0.05并保持0.5秒；沿用20秒等待。镜像速度为零不单独算停桶。
- 实际停止后再次检查北踢地面和原生最近交互准入，随后原有灭火／开关／双端实际穿门检查不变。
  不直接调用Kick／StopRolling／Interact，不写位置、速度或碰撞。

`build/fullrun-navigation-20261006-013623-636/`：606项检查、189种变异拒绝，
其中新增15种运桶变异；`nativeUnityExecution=false`。
新增用例覆盖两方向、横向障碍、距离、非对称碰撞边界、射击／翻滚避让、
世界范围、坏桶、散布、实际协程观察的镜像漂移／原生运动／超时／换世界／破碎。
运动、输入和屏障边界为桩，不能把这些当真实停桶或双端通行。
此前 `build/fullrun-navigation-20261006-013136-159/` 为602项／原有174变异，保留不追改。

原生引用编译 `build/real-play-20261006-014011-475/` 为COMPILE_ONLY、launched=0，
已核对Abbey七世界、seed892748981、bounded/source/glcore/single/room/window、原主机备份。
产品SHA256 `9E2CE59F7ACAF4F7CA03FB7E9EF7C051577393A61736CE4540157E41A2BC73EC`，
fixture SHA256 `D25E2875EBB32FA6D6646947246FC1E13682DE601A26EF823703FEA860DF6587`。
收尾无进程／失败，存档审计无失败；正式插件未部署。
较早 `build/real-play-20261006-013220-768/` 调用拼错部分参数名，入口忽略后实际为default线程／unity截图，
虽编译成功但不代表指定配置。已从旧冻结JSON取实际参数名并对AST参数表逐键核对后重新编译，
不改写旧输出，不把那次当single/window证据。

OMP报告已收到并主审释放，详见 `build/review-native-barrel-stop-20261006.md`。
“取反玩家层掩码给玩家加ghost”及“桶移动后必然重算ID”均与当前源码不符，未采纳。
真实接触停桶仍需实机证明，候选没有据此修改产品。
下一批冻结同一当前产品、源码与配置，统一Abbey七世界+WaterFixture，兼验即时房间击杀收据。
本节尚未提供新实机结果，LOG1004-02等任务仍开放。

## 第39轮结果与破碎诊断候选（2026-10-06）

冻结 `build/combined-live-abbey-barrel-turn-20261006-014605-774/` 共1182项，
测试输入、编译输入、8项原主机存档及83个任务ID逐项核对。
`build/real-play-20261006-014737-822/` 为首轮当前Abbey七世界+WaterFixture实机，
seed892748981、PrimaryDisplay 960×540、bounded/source/glcore/single/room/window、
原主机存档不变；最终FAIL：
`System.InvalidOperationException: FULLRUN Abbey route requires actual fireplace passage`，
调用路径 `RealPlayProbe.Check` -> `DepartFullRunSewer.MoveNext` -> `Start.MoveNext`。
session77502已退出，不恢复。

- A `realplay.log:256`（70.91秒）和B `realplay.log:376`（38.21秒）都观察到原生完整静止水桶，
  中心108.5625,128.6875，实例分别-106198/-100786，均不满足单次北踢。
- A `realplay.log:549`（170.44秒）和B `realplay.log:709`（137.73秒）在普通战斗走到壁炉房后
  候选均为0。两端选择none；本轮没有执行侧踢／身体停桶，不能据此说物理停桶失败或成功。
- A271.03秒、B238.30秒在下水道前置检查失败。没有生成补桶、修改门或绕过检查。
  射击／翻滚输入避让未能保住本轮天然桶，但缺少破碎调用与碰撞对手日志，具体原因未证。
- 受控WaterFixture仍双端PASS，ID796031808，位移2.75／2.625，目标采样点灭火、干燥对照仍燃烧。
  这不替代天然壁炉或隐藏入口，不新增关闭任务。
- 主机第一层33条死亡与33条房间收据一一对应、无重复／缺失，统计候选取得局部实机证据，
  详见 `docs/settlement-damage-20261005.md`；没有完整结算或高层样本。

实际产品SHA256 `9E2CE59F7ACAF4F7CA03FB7E9EF7C051577393A61736CE4540157E41A2BC73EC`，
实机fixture `DDF96478C22012A4B0BFB81C7B66AE3B7CD2A9823EE28790C53E11042AB5F10B`。
四个GAME/CAPTURE进程均disposed、收尾failures为空；五个正式文件未变，未部署正式插件。
存档审计只读、无读取错误，changed=0、missing=8、added=8、metadataChanged=3，
列出差异均在Unity Analytics；保留
`FORMAL_SAVE_MISSING / SAVE_FILE_SET_CHANGED / FORMAL_SAVE_METADATA_CHANGED`，不称隔离PASS。

体验报告 `build/real-play-20261006-014737-822/experience-20261006-015242-160/report.md`：
进层后非加载A13317帧／64.90FPS／p95 28.58ms／p99 38.16ms／max384.06ms，
B15358帧／74.87FPS／p95 23.55ms／p99 69.73ms／max297.49ms；
>50ms为109／165，其中GC0发生区间106／164，相关性不是根因。
RTT p50/p95/max为81/95/378与12/162/162ms，接收年龄峰值148／102ms，
待收1925／43085字节、预算用尽8／46；不据零发送错误声称零丢包。
双端实测OpenGLCore、RX9070XT、OpenGL4.5驱动26.6.1.260513、
Unity2017.4.27f1、multithreaded=false；不是默认D3D11、性能ABBA或公网Steam验收。

下一候选仅补测试夹具只读诊断：原生 `MinorBreakable.OnPreCollision` 前记录对手、弹丸属主类型、
是否本机属主、玩家翻滚状态、原生破碎限制；两个原生Break重载之后记录真正IsBroken、
原实例、帧号、位置和调用栈。只接受当前DungeonData与已登记天然桶，破碎后inactive仍可记录；
接触最多32条、破碎独立最多8条，日志异常隔离。它不写原生状态，也不宣称已修复桶丢失。

`build/fullrun-navigation-20261006-020622-628/`：617检查／195变异PASS；
新增11项诊断检查与6种变异，`nativeUnityExecution=false`。
`build/real-play-20261006-020622-932/` 指定Abbey配置COMPILE_ONLY、launched=0，
fixture `2F538FA7CEB53BE958B620EE4BA53E424CA10DFBD960246160F9ADA5B7C24D00`，
产品不变、存档审计无失败。新诊断尚未实机；须重新冻结后按原配置取得破碎证据，
再决定输入或路线修正，不通过关闭桶伤害解决。

## 第40轮天然运桶已执行，开关前失败（2026-10-06）

冻结 `build/combined-live-abbey-barrel-break-20261006-021503-131/` 1182项，
40个运行输入、8项存档和83个任务ID核对通过；仅复制8项改变输入，其余复用已验哈希快照。
`build/real-play-20261006-021518-212/` 使用同一Abbey七世界+WaterFixture配置、
seed892748981与原存档，最终FAIL：
`System.TimeoutException: FULLRUN native fireplace secret reveal`。
session91504已退出，四个所属GAME/CAPTURE均disposed、收尾failures为空。

本轮与第39轮不同，桶保留到普通战斗结束，首次真正执行了原生两次客机踢桶：

- A `realplay.log:537`（163.01秒）和B `realplay.log:692`（130.33秒）仍有原桶，
  实例-106214／-100744、中心108.5625,128.6875、完整静止。
  第39轮丢桶没有复现，不能把只读日志加入认定为修复原因。
- A `realplay.log:545` 原生主机挡桶站位116.3,128.7；B `realplay.log:708-709`
  通过侧踢方向和原生nearest交互资格后按交互键。
  A `realplay.log:704` 与B `realplay.log:880` 均观察原桶从108.6,128.7移至115.3,128.7，
  满足移动、真实速度／位置稳定窗及再次北踢准入。
  这支持本布局主机身体停桶可行，否定旧OMP静态“不可能”结论，不外推所有碰撞布局。
- B `realplay.log:892-893` 再次通过原生方向与nearest资格，北踢后A174.27秒／B142.34秒
  均先观察位移再观察熄火；两端 `fireplace-route.tsv` 的barrel-motion与fire-extinguished均PASS，
  actor=B、FireObject inactive且GrateRigidbody disabled。不只是原地销毁终态。
- B `realplay.log:897` 开始走向实际InteractPoint(116.0,147.4)，最后
  `realplay.log:941` 仍在(115.5,144.1)、距离3.411836、nearest=null，
  没有开关交互提交证据。A已先进入20秒reveal等待，于195.03秒超时；
  B的45秒走近阶段尚未结束。两端计时起点不同，不能直接相减。
  A switch=FAIL、B switch=PENDING、secret-passage均UNCOVERED，不能报七世界或暗门通过。

本轮战斗观察期A有32条接触、无破碎日志，前期BulletMan接触时actorInvulnerable=True。
接触不是致因证据；重复接触可耗尽接触预算，破碎预算独立。
当前观察登记在普通战斗路线finally后清除，因此这批日志不提供踢桶后破坏位置与完整水迹逐帧验收。
LOG1003-04先记客机移动与真正熄火的新增实证，完整轨迹／破坏位置／水迹仍须匹配取证；
LOG1004-02继续等待开关、暗门及双端实际通行，不因局部绿色关闭。

下一步针对已观察到的交互点可达性与两端阶段顺序，不拉长超时掩盖卡住。
原生 `decompiled/FireplaceController.cs:43-82` 将炉内部分格标occupied并标IsFireplaceCell；
`:126-144` 灭火只停用栅栏与火对象，不清这些格；
`:157-159` 交互距离直接取InteractPoint，`:167-179` 真正Interact才触发秘密房OpenDoor。
这些静态事实尚不证明当前卡住由某一格或碰撞体造成。不得改原生碰撞、传送或强制OpenDoor。

实机产品 `9E2CE59F7ACAF4F7CA03FB7E9EF7C051577393A61736CE4540157E41A2BC73EC`，
fixture `301CC0D4DE41D9A3B4A3531E2248F4E0DD9B61084C8E617F78CB24DE7594AB35`；
五个正式文件均未变，正式插件仍未部署。只读存档审计changed=0、missing=8、added=0、
metadataChanged=3，均Unity Analytics路径；保留
`FORMAL_SAVE_MISSING / FORMAL_SAVE_METADATA_CHANGED`，无读取错误，不报隔离PASS。

体验报告 `build/real-play-20261006-021518-212/experience-20261006-021905-227/report.md`：
进层后非加载A8448帧／65.41FPS／p95 23.19ms／p99 29.62ms／max114.66ms，
B9344帧／72.31FPS／p95 20.62ms／p99 67.10ms／max201.10ms；
>50ms为58／96，GC0重叠57／87，只是相关性。
RTT p50/p95/max为90/96/442与11/112/112ms，接收年龄峰值369／77ms、
待收1846／42760字节、预算用尽9／33。双端实际OpenGLCore／RX9070XT／
OpenGL4.5驱动26.6.1.260513／Unity2017.4.27f1／multithreaded=false。
没有据零异常／发送错误声称零丢包，也不是默认D3D11、ABBA或Steam公网验收。

## 第41轮候选：原生范围内选点与开关阶段屏障

第40轮双端 `fullrun-terrain-1.tsv` 提供了此前未使用的直接地形证据：
x=114..118、y=147/148都是occupied WALL，y=145/146是occupied FLOOR。
开关原目标(116,147.4)所在格不可走；相邻下方地板仍需原生寻路及碰撞验证，
不能据地形表直接宣称可达或把occupied一律当作实体碰撞。

`FullRunFireplaceSwitchCandidates` 围绕实际InteractPoint查询7×7个四分之一单位偏移，
保留半径0.8以内的37个点，按距玩家远近排序，不写死地图坐标。
复用 `ReselectFullRunInteractionGoal` 的当前世界、原生nearest及严格距离、
地板／支撑／碰撞、房间和完整原生路径检查；只有普通路径失败才尝试已有的
allowOccupied路径，WALL仍不通过。选点和走近共用原有45秒绝对截止时间。
之后双方经过positioned屏障，指定客机执行原生交互键，再经过submitted屏障，
才开始原有20秒reveal等待；仍只观察native IsOpen，不调用OpenDoor或改碰撞。

离线证据 `build/fullrun-navigation-20261006-024158-657/summary.json`：
649检查／204变异PASS，`nativeUnityExecution=false`。新增覆盖37点范围、偏移、
距离排序、中心墙格和不完整路径拒绝、共享截止时间、唯一输入角色、
两个屏障的顺序、原生开门观察及世界替换拒绝。
路径求解、输入、屏障及引擎对象是测试替身，不冒充原生执行。
首轮649基线通过，但旧nearest变异先被新增严格距离断言捕获，导致旧失败文本
匹配不符，证据保留在 `build/fullrun-navigation-20261006-023746-201/`；
将新增测试移至旧测试组之后，再完整重跑得到上述PASS，没有放宽原断言。

指定Abbey配置的原生引用编译：
`build/real-play-20261006-023949-443/result.json` 为COMPILE_ONLY、launched=0。
本候选仅修改夹具与测试，产品仍为
`9E2CE59F7ACAF4F7CA03FB7E9EF7C051577393A61736CE4540157E41A2BC73EC`。
接着冻结统一Abbey七世界＋WaterFixture，沿用原种子、存档、PrimaryDisplay及
glcore/single/room/window配置；第40轮及第39轮失败不追改，尚不关闭壁炉任务。

## 第41轮结束：原生爆炸破桶，开关未覆盖

冻结 `build/combined-live-abbey-switch-stand-20261006-025429-528/` 共1182项，
7项更新，其余复用经当前／快照SHA核验的文件；8份基线存档未变。
运行 `build/real-play-20261006-025506-100/`，session98189已退出，外层FAIL：
`System.InvalidOperationException: FULLRUN Abbey route requires actual fireplace passage`。
两端在下水道前置拒绝，A258.62秒、B225.91秒；没有强开门或越过前置。
仍是Abbey七世界＋WaterFixture、2角色、种子892748981、原存档、
PrimaryDisplay 960×540、bounded/source/glcore/single/room/window。

本轮新增了丢桶的直接调用链，不能再把本轮原因说成完全未知：

- A/realplay.log:500：153.56秒、frame10681，原桶-106160在(108.6,128.7)
  `broken=True`。随后堆栈明确为
  `MinorBreakable.Break(Vector2) <- Exploder.HandleExplosion.MoveNext`
  经NativeExplosionScope迭代器及Unity原生协程推进。
- B/realplay.log:651：120.89秒、frame10078，原桶-100798在同位置破碎；
  堆栈为`MinorBreakable.Break <- TryReplayEnvironmentState <- ReplayKickable
  <- TickKickables <- TickEnvironment <- Update`。两端时钟起点不同，
  不直接相减当网络延迟；这里证明客机回放，不是客机独自运行爆炸伤害。
- 主机邻近153.11／153.26／153.46秒记录guid
  `4d37ce3d-666b-4ddd-a803-9929225b7ede`的爆炸视觉，位置分别
  (114.5,129.1875)、(115.875,130)、(111.25,128.125)。
  邻近日志没有把Break调用与某个爆炸seq逐事件绑定，不能据此指定唯一seq。
- A547行167.08秒、B697行134.36秒战后候选均为0。两端
  `fireplace-route.tsv` 四项均UNCOVERED，新的37站位／双屏障开关候选未执行；
  不算开关候选FAIL或PASS，也不改变第40轮真实运桶／灭火PASS。

当前只抑制玩家可能命中桶的开火／翻滚输入，不能防止原生爆炸。下一步检查
自然桶处理时机或战斗走位，不给桶无敌、不削弱爆炸／伤害／弹幕，不生成替代桶。
本轮不能倒推第39轮同因；静止原桶的同位置破碎回放也不补齐移动破碎及完整水迹。
LOG1003-04／LOG1004-02仍开放，总账仍83项、8关闭／75开放。

受控WaterFixture双端PASS，距离2.8125／2.625，目标采样点灭火、干对照仍燃烧；
双向共享分别net1/item208和net2/item176，四个事务观察均True。
第一层33条死亡／33条唯一房间收据按(floor,native)逐项匹配房间、身份和
observed=True，分组主机12、客机16、全零5；不是多世界结算证明。

产品仍`9E2CE59F7ACAF4F7CA03FB7E9EF7C051577393A61736CE4540157E41A2BC73EC`，
fixture为`08633E8C027F1292631C267FEAA83EB751B598E61D9E24CC86794DFD6D10D875`。
四个GAME／CAPTURE所属进程disposed=True、failures为空，无残留游戏／捕获进程；
五个正式文件unchanged=True，未部署正式插件。只读存档审计无读取错误，
changed=0、missing=0、added=8、metadataChanged=3，均Unity Analytics路径；
保留`SAVE_FILE_SET_CHANGED / FORMAL_SAVE_METADATA_CHANGED`，不称隔离PASS。

体验报告 `experience-20261006-025958-988/report.md`：进层后非加载
A12814帧／66.49FPS／p95 27.79ms／p99 39.60ms／max132.51ms，
B14390帧／74.67FPS／p95 23.82ms／p99 66.56ms／max338.15ms；
>50ms为113／147，>100ms为11／2，GC0重叠109／145只是相关性。
RTT p50/p95/max为70/93/433与13/107/107ms，接收年龄峰值160／96ms，
待收峰值1720／42539字节，预算用尽11／49。
双端实际OpenGLCore／RX9070XT／OpenGL4.5驱动26.6.1.260513／
Unity2017.4.27f1／multithreaded=false；零异常行／发送错误不是零丢包、
默认D3D11、性能ABBA或Steam公网验收。

## 第42轮候选：原生爆炸范围下的输入战术

复核`decompiled/Exploder.cs:651`起的原生minor-breakable循环：破坏距离采用
`pushRadius * pushRadius`，不是`damageRadius`，也不由`doDamage`决定；
`resistsExplosions`或`OnlyBrokenByCode`会免疫，但本候选不写这些属性。
原生`ExplodeOnDeath`读取实际基础配置，连锁范围另含ChainDistance与连锁配置。
第41轮日志没有pushRadius数值；没有按旧怪物名单硬编码半径。

仅修改测试夹具：

- 从当前敌人的ExplodeOnDeath组件读取pushRadius，按原生规则解析默认配置，
  连锁采用距离加半径的保守包络。客机镜像禁用组件不意味着主机不会爆炸，
  因而不按组件enabled漏掉其配置。无此组件的敌人不凭空增加爆炸范围。
- 当前房间尚有完整原生水桶时，爆炸敌人离桶的MinorBreakable.CenterPoint
  不超过范围加1.5单位，角色暂缓开火；战斗站位争取范围加3单位。
  这两个值是输入战术余量，不是产品交互／爆炸范围。
- 站位只从现有房间地面选取，过滤当前连通区、occupied和原生碰撞，再走
  既有原生路径；改向时不盲目沿旧切线翻滚。场景不匹配或原桶已破碎则停用。
  每敌人配置缓存在路线开始／结束清空，战术日志每2秒最多一条。
- 不改敌人／桶／玩家位置、伤害、爆炸、碰撞、AI或计时预算，不执行
  Explode／Break／传送，也不保证能规避自爆、已发射弹或所有其它爆炸来源。
  第40轮运桶和第41轮破桶证据不追改，37站位开关候选仍待原生执行。

离线`build/fullrun-navigation-20261006-032729-740/`为671检查／212变异PASS，
包括新增22检查和8变异；引擎／输入边界是替身，nativeUnityExecution=false。
此前671／204结果`build/fullrun-navigation-20261006-032233-257/`保留。
合作回归最初在`build/fullrun-coop-20261006-032910-246/`出现CS0246 PixelCollider：
此前增加的原生接触观察hook进入bootstrap提取，而旧替身缺类型；仅补空类型，
未改救援实现。随后`build/fullrun-coop-20261006-033148-511/`459检查／83变异PASS。

原生引用编译`build/real-play-20261006-032544-178/`为COMPILE_ONLY、launched=0，
fixture `52D3363CEC102B07F7940675CB640621F6A9470F80A42AD3F4503307DE4D385D`，
产品仍`9E2CE59F7ACAF4F7CA03FB7E9EF7C051577393A61736CE4540157E41A2BC73EC`。
编译存档审计readOnly、无读取错误／失败，无游戏启动；不是实机隔离证明。
下一批冻结后沿用原存档、种子892748981、PrimaryDisplay及
bounded/source/glcore/single/room/window跑Abbey七世界＋WaterFixture，不跳过前置。

## 第42轮最终：开关与通行通过，入口查找失败

冻结`build/combined-live-abbey-barrel-combat-20261006-033448-594/`1182输入，
8个原存档输入不变；实机`build/real-play-20261006-033639-273/`。
产品仍9E2CE59F7ACAF4F7CA03FB7E9EF7C051577393A61736CE4540157E41A2BC73EC，
fixture BFBE667C565800344559F0A10F7FA3F8A4D8D8551B43D01ACB989BA60F048468。
原种子892748981、两端、PrimaryDisplay960×540、Abbey七世界配置及
WaterFixture、bounded/source/glcore/single/room/window不变。

A日志137.86秒起出现BARREL-COMBAT holdFire=True、clearance=18，
150.89秒为8，154.91秒恢复False；173.12秒原桶-106166仍完整，
B140.45秒原桶-100786同样保留。不是给桶无敌，也不因本轮存活宣称
所有爆炸风险或第39轮具体原因已解决。随后侧踢／身体停桶／北踢执行，
两端真实位移及灭火均PASS。

客机原生走近目标(115.8,146.7)，154.03秒就位，154.19秒交互提交屏障，
154.26秒观察原生暗门揭示；主机分别186.71／186.86／186.86秒。
角色时钟起点不同，不跨端相减。两端之后实际走入
Castle_Special_SewersEntrance_01，房间／刚体终点A(35.9,92.2)、B(35.9,92.1)。
`fireplace-route.tsv`四行均PASS，关闭LOG1004-02原入口通行反馈；
完整破碎位置／水迹仍保持LOG1003-04开放，关闭依据另见任务关闭文档。

Boss战后下水道步骤FAIL：
`System.InvalidOperationException: FULLRUN native sewer entrance exists`，
Check -> DepartFullRunSewer.MoveNext -> Start.MoveNext。
当前查找仅接受active的SecretFloorInteractableController且
targetLevelName=="tt_sewer"，没有匹配项；尚不能判断组件类型、配置或激活原因。
未按结果直接LoadLevel、生成入口或强制开锁，下水道未进入。
session43277退出1，原失败完整保留。

四个GAME／CAPTURE对象disposed=true，收尾failures为空，无遗留游戏进程，
五个正式文件unchanged=true。存档审计readOnly、error为空，
changed=0、missing=8、added=8、metadataChanged=3，均属于Unity Analytics；
FORMAL_SAVE_MISSING／SAVE_FILE_SET_CHANGED／FORMAL_SAVE_METADATA_CHANGED保留，
授权变化不解释为隔离PASS。

进层后非加载采样A23238帧、71.88FPS、p95/p99=25.97/36.56ms、
max131.23ms，>50/100ms=151/22；
B25112帧、77.70FPS、23.04/34.41ms、max334.10ms，223/2。
GC0与>50ms重叠147/151、218/223，仅相关性。
RTT p50/p95/max A102/102/167、B11/165/165ms，
接收年龄233/335ms、待收2296/42514字节、预算用尽11/83。
本地UDP、失败的截断路线和诊断图形配置不能代替Steam公网、
默认D3D11或性能ABBA验收，零异常／发送错误不是零丢包证明。

## 第43轮最终记录及OMP主审（2026-10-06）

`build/real-play-20261006-043101-623/`，Abbey七世界目标、
WaterFixture、两角色、种子892748981、原存档、PrimaryDisplay 960×540、
bounded/source/single/glcore/room/window，未部署正式插件。
产品9E2CE59F7ACAF4F7CA03FB7E9EF7C051577393A61736CE4540157E41A2BC73EC；
实机fixture9A7CEE2A09712CCC44AD4264588F1B12290AFEB0DBA2C05E509CE549CE7D2FEF。

A/realplay.log第496／504行记录原桶-106400于147.76／147.90秒破坏，
位置(108.6,128.7)，栈为MinorBreakable.Break(Vector2)、
Exploder.HandleExplosion.MoveNext、ScopedNativeIterator<NativeExplosionScope>、
UnityEngine.SetupCoroutine.InvokeMoveNext。
B第643行114.94秒原桶-100764在相同位置破坏，栈为
TryReplayEnvironmentState -> ReplayKickable -> TickKickables -> TickEnvironment。
这是主机原生爆炸破坏及客机环境回放，不是客户端独立破坏或标识丢失。
同一原桶的重复Break日志不按两只桶计数。

主机相邻原生爆炸seq2／3／4发生于147.46／147.59／147.79秒，
位置(115.4375,127)、(112.8125,127.25)、(111.9375,130.8125)，
GUID 4d37ce3d-666b-4ddd-a803-9929225b7ede。
没有Break与某个seq的直接关联，不指定其中一个为唯一致因。
144.67／146.69秒仍记录holdFire=True、clearance=8；
暂缓开火不等于清除此前发射物、其它伤害或敌人的原生触发。
不能仅凭上述栈就断言是接近自爆、排除既有子弹致死，或解释第39轮。

桶未保住，双端fireplace-route.tsv四项均UNCOVERED，运桶、开关及下水道
新候选没有执行。最终B于247.07秒FAIL：
`System.TimeoutException: FULLRUN interaction walk pedestal net=3`。
该独立夹具路径问题及修复另见台座专项文档；session66615退出1。
此前状态更新曾误称已通过壁炉段，已按实际四项UNCOVERED更正。
第42轮双端实际通行证据及LOG1004-02关闭保留，不改写为本轮通过。

OMP审计task_0de13744015a、ctx_cd17dda3679e以内联报告交付；
accepted succeeded消息msg_621bedc66cdb后释放并确认收件箱为空，
run回收列表为空、累计released=9。未采用其以下推断：
- “每2秒检测”不实：FullRunBarrelThreats每次CombatTick读取敌人当前位置；
  缓存的是每实例爆炸范围，2秒仅限制诊断日志。
- “接近目标没有退避覆盖”不实：普通goal计算后已调用FullRunBarrelFightGoal，
  再以retreat覆盖goal。不能重复加入同一覆盖作为已证修复。
- 原生爆炸栈没有记录具体触发原因，报告的“自爆已根因确认”超出证据。
后续须结合新波次、原生触发链及双方位置改进输入战术；
不采用生成禁区、无敌桶、削弱爆炸或其它原生状态改写。

四个GAME／CAPTURE均disposed=true，收尾failures为空，无遗留游戏进程；
五个正式文件unchanged=true。存档审计readOnly、error为空，
changed=0、missing=8、added=4、metadataChanged=3，逐项均为Unity Analytics。
FORMAL_SAVE_MISSING／SAVE_FILE_SET_CHANGED／FORMAL_SAVE_METADATA_CHANGED保留，
授权变化不当隔离PASS。

体验报告 `experience-20261006-043615-035/report.md`：
进层后非加载A13806帧、64.36FPS、p95/p99=27.38/37.22ms、
max148.49ms、>50/100ms=110/12；
B16001帧、74.93FPS、22.77/34.61ms、max113.48ms、148/1。
GC0与>50ms重叠108/110、147/148，仅相关性；
RTT p50/p95/max A79/94/381、B11/165/165ms，
接收年龄383/85ms、待收2233/43093字节、预算用尽13/55。
双方实际OpenGLCore、RX9070XT、OpenGL4.5驱动26.6.1.260513、
Unity2017.4.27f1、multithreaded=false。零异常／发送错误不证明零丢包；
本地UDP、截断路线、诊断图形模式不替代公网Steam、默认D3D11或ABBA。

## 第44轮候选：客机镜像房间筛选遗漏

继续主审第43轮发现可直接证明的夹具缺陷，而非推测自爆触发：
`B/realplay.log:630-633`的四个Grenade GUID镜像均为
`parentRoom=none physicalRoom=Castle_Hub_003`。
`CombatEnemies`已兼容实际房间，但`FullRunBarrelThreats`旧条件只接受
`enemy.ParentRoom == combatPlayer.CurrentRoom`，因此客机危险对象全部被排除。
该轮B没有BARREL-COMBAT记录；B自身时钟112.272到114.861秒，
shots由120增至125、hits由77增至81，113.293秒位置112.69,126.25。
A在144.758到147.858秒shots=110、hits=81不变。两端时钟不能直接相减；
这些证据推翻“两端均停火”，不证明某发客机子弹就是某次爆炸的直接触发者。

修正仅在夹具：复用CombatEnemies的“父房间或实际房间匹配”规则，
距离计算传当前已匹配房间，不再传可能为空的ParentRoom。
当前世界、原桶、爆炸范围、原生伤害、客户端AI停用、碰撞和移动均不改。
不采用额外扩大爆炸隔离半径或永久停火来替代这个实际筛选错误。

先加入无父房间反例，旧代码在
`build/fullrun-navigation-20261006-051446-625/result.log`
以`FAIL barrel threat includes physical-room mirror with no parent`失败。
修正后`build/fullrun-navigation-20261006-051635-602/summary.json`
729检查／235变异PASS，nativeUnityExecution=false。
新增9项检查覆盖无父房间、过时父房间、实时距离、停放／外房镜像、
原生父房间、无实际房间、缺失刚体及不改写游戏状态；
新增3个变异验证双房间逻辑与距离计算所用房间。仍非Unity执行。

`build/real-play-20261006-051704-775/`原生引用编译通过，COMPILE_ONLY、
launched=0，进程为空、收尾failures=[]、存档审计readOnly=true/error为空/
failures=[]。产品9E2CE59F7ACAF4F7CA03FB7E9EF7C051577393A61736CE4540157E41A2BC73EC，
fixture53CA2648EDEF2779AFEFEA8F368BC0A55AB924CC646652A2A4A85E82EA3C68E9。
此轮无运行时FPS／RTT，不据编译声称体验或隔离通过。
下一批与奖励路径重选、下水道原生入口一起冻结，沿用原Abbey+WaterFixture
配置及备份存档；当前没有新增关闭项，完整83项仍9关闭／74开放。

## 第44轮最终结果与第45轮换枪候选

第44轮`build/real-play-20261006-052318-650/`最终FAIL：
`FULLRUN Abbey route requires actual fireplace passage`，壁炉四项UNCOVERED，
下水道候选未执行。共享net3/item208及net4/item292双向PASS，首层台座PASS，
但本轮不能证明曾发生并通过第43轮的动态路径失效重选分支。
水桶受控样本两端位移2.75／2.5625，原有标志PASS；没有新任务关闭。

原因更正：A/realplay.log:512，155.79/frame10524，原桶-106318，
调用链为`MinorBreakable.Break <- ApplyEnvironmentRequest <- TickHostEnvironmentRequests`。
B/realplay.log:694-696，122.84/frame10114，原桶-100802接触
`Mask_Gun_Projectile(Clone)`，projectile=True/ownerType=PlayerController/localOwner=True；
下一帧通过`TryReplayEnvironmentState <- HandleEnvironmentState`回放破碎。
主机156.87才记录后续爆炸，不能作为先前破桶的原因。早期口头“爆炸破桶”推断撤回；
第41／43轮原生Exploder栈仍有效。没有把碰桶对象绑定到唯一发射消息，
也没有证明它在碰桶前具体发生了哪一次反弹；不据此修改产品合法破碎请求。

只读UnityPy资源核对：brave_resources_001的数据库id338为Mask Gun，
枪和弹体都包含BounceProjModifier/PierceProjModifier，枪还有TalkingGunModifier；
其原生房间进度后处理可增加弹跳或追踪。此前直线/散布射界不足以覆盖这类弹道。
跨bundle读取id80 Budget Revolver、86 Marine Sidearm、89 Rogue Special：
StarterGunForAchievement=1、LocalInfiniteAmmo=1、rawVolley空、单模块SemiAutomatic，
弹体组件仅SpeculativeRigidbody与Projectile，没有弹跳／追踪／爆炸修饰器。
这些是资源事实，不是本轮具体弹体轨迹证明。

第45轮候选仅修改夹具：增强前保留当前已有初始枪实例，检查原生初始枪标记、
无限弹、单普通弹体、非追踪/非多模块/无最终替代弹体及上述修饰器。
进入天然桶战斗路线前，用原有GunDownAction按下/释放循环切枪，观察CurrentGun
精确实例后双方屏障；没有新增枪、直接装备、写弹道/伤害或更改原生生命周期。
清房后用同一输入循环切回测试枪；世界/所有权变化和取消会释放所捕获按键。
保桶作用域内未选中该初始枪就不按开火，原生枪口偏移、模块偏移和angleFromAim
加入保守射界。爆炸退避与房间筛选保留，不能保证敌方爆炸永不破桶。

离线`build/fullrun-gun-selection-20261006-055401-163/`：57检查／16变异PASS；
`build/fullrun-navigation-20261006-055556-973/`：739检查／239变异PASS。
覆盖原生输入观察/取消/失去所有权、修饰器拒绝、错误实例禁火、枪口/模块/角度偏移；
引擎边界是替身，nativeUnityExecution=false。初次脚本条件换行解析失败已修复，
保留失败记录。原生引用编译`build/real-play-20261006-055557-004/`为COMPILE_ONLY，
launched=0；fixture DB966BEED9A184D477759C8E0881BC59472990E90397FBBDAAD4D720A06CC6E6。
产品仍9E2CE59F7ACAF4F7CA03FB7E9EF7C051577393A61736CE4540157E41A2BC73EC，
正式插件未部署。编译无FPS/RTT，不声称实机或隔离通过。

第44轮收尾：四GAME/CAPTURE disposed=true/failures=[]，五正式文件未变，无遗留进程。
存档只读审计changed0/missing4/added8/metadata3，均UnityAnalytics；
保留FORMAL_SAVE_MISSING/SAVE_FILE_SET_CHANGED/FORMAL_SAVE_METADATA_CHANGED，
授权测试变化不是隔离PASS。
就绪非加载帧A12386、63.67FPS、p95/p99 29.14/44.48ms、max327.85、>50/100ms115/31；
B14193、72.98FPS、25.24/71.07ms、max321.19、149/4。
GC0重叠110/115、147/149仅相关性。RTT p50/p95/max87/99/473与19/115/115ms；
接收年龄154/91ms、队列2001/30178bytes、预算耗尽9/49。
两端实际OpenGLCore/RX9070XT/OpenGL4.5驱动26.6.1.260513、
Unity2017.4.27f1/multithreaded=false，本地UDP不是Steam/公网或默认D3D11/ABBA证明。

OMP task_5f00f08cca5b/ctx_cf1e86077aa3只读inline审查已accepted并释放，回收为空、
累计released=10。采纳修饰器风险，但未采纳普通换枪会跨Gun转移回调的推断：
其报告没有把TransformToTargetGun与本夹具原生GunDown切换建立调用关系。
无文件修改，不动产品回调；不继续轮询已释放worker或用户管理的pi。

## 第45轮准备失败与第46轮有效Volley候选

`build/real-play-20261006-060625-108/`最终FAIL，A69.83／B36.77各自时钟：
`System.InvalidOperationException: FULLRUN native starter gun retained before enhancement`。
调用链Check -> PrepareFullRunPlayer -> Run -> Start；没有执行切枪、天然壁炉或下水道。
冻结`build/combined-live-abbey-starter-gun-20261006-060604-337/`1184项，
产品仍9E2CE59F7ACAF4F7CA03FB7E9EF7C051577393A61736CE4540157E41A2BC73EC，
实机fixture DAF88E40BFBC6089175A4C0AE10F01F288802A4C3E5C2567ED291AC30CF4BCC1。
四GAME/CAPTURE disposed=true、failures=[]，五正式文件未变，无遗留游戏进程；
存档只读审计changed0/missing8/added8/metadata3，均UnityAnalytics，保留
FORMAL_SAVE_MISSING/SAVE_FILE_SET_CHANGED/FORMAL_SAVE_METADATA_CHANGED，不是隔离PASS。

原生源码`decompiled/PlayerStats.cs:172-198`在重算时清空旧modifiedVolley、
克隆singleModule到新ProjectileVolleyData，再赋给gun.modifiedVolley；
`decompiled/Gun.cs:572-576`的Volley返回modifiedVolley优先，DefaultModule读取有效首模块。
夹具恰在属性重算后检查，旧代码`gun.Volley != null`一律拒绝，离线替身却一直用null。
这证明旧判断不兼容原生重算；第45轮没有记录实际模块内容，不能补造它的字段日志。

候选仅修改夹具检查和诊断：允许有效Volley恰有一个非空、非分级模块，
继续检查该有效模块的普通单弹体、半自动、非追踪／弹跳／爆炸及原有资格；
不改rawVolley、modifiedVolley、原生属性或枪实例。增强前新增starter admission日志，
记录id、是否在库存、rawVolley存在性、有效模块数与资格结果。
新增替身按有效Volley读取DefaultModule，覆盖单模块重算、无列表／空模块、
多模块／分级及有效弹体上的三类修饰器。旧代码先得到
`FAIL native single-module modified volley admitted`，再修正，不以放宽其它条件通过。

`build/fullrun-gun-selection-20261006-061554-611/`66检查／18变异PASS；
`build/fullrun-navigation-20261006-061554-908/`739检查／239变异PASS，
均nativeUnityExecution=false。`build/real-play-20261006-061555-002/`
COMPILE_ONLY、launched=0，fixture096575A2895ED1E9C731C2CF5F745216E653FD716A0E8E796F911BEF678DC0C2。
准备与已有奖励路径、天然壁炉、两锁坑洞下水道候选统一冻结同配置Abbey+WaterFixture，
不加新启动参数，不把资格离线PASS写成实际切枪或路线通过。83项仍9关闭／74开放。

第45轮仅启动样本：就绪非加载A353帧113.43FPS、p95/p99 11.27/20.41ms、
max80.77、>50/100ms1/0；B344帧111.63FPS、12.28/21.52ms、max56.31、1/0。
GC0与>50ms重叠A1/1、B0/1只作相关性；RTT p50/p95/max98/439/439与113/113/113ms，
接收年龄217/58ms、队列713/42663bytes、预算耗尽1/6。样本不含正常战斗性能。
两端实际OpenGLCore/RX9070XT/OpenGL4.5驱动26.6.1.260513、
Unity2017.4.27f1/multithreaded=false；本地UDP不是Steam/公网或默认D3D11/ABBA验证。

## 第46轮有效Volley与切枪通过，敌方弹体接触后的请求破桶

`build/real-play-20261006-062327-596/`最终FAIL，session13809退出1：
`System.InvalidOperationException: FULLRUN Abbey route requires actual fireplace passage`，
Check -> DepartFullRunSewer -> Start；A324.38／B291.78为各端独立时钟。
没有执行下水道候选。冻结
`build/combined-live-abbey-effective-volley-20261006-062248-907/`1184项，
40个编译运行输入、导航6个输入、换枪4个输入及8个存档输入均在启动前核验；
同Abbey七世界／五章节、WaterFixture、2角色、seed892748981及原存档，
PrimaryDisplay、bounded/source、glcore/single、room/window、1800秒配置不变。
产品9E2CE59F7ACAF4F7CA03FB7E9EF7C051577393A61736CE4540157E41A2BC73EC，
fixture1D7CE82AC2B2724A3F2B602360C54B5CF5B251C2FF0EC3553D2C81C15F5E4098，
正式插件仍83F034C141E4577B52A075656AFC01F93EA2C7440F3868F4181434F4E935EEF4。

### 本轮实际通过的边界

- A/realplay.log:124、B/realplay.log:129分别在68.82／36.21记录：
  id=89、owned=True、rawVolley=False、effectiveModules=1、eligible=True。
  此次实际字段证明有效单模块资格已通过，不追造第45轮字段。
- A/realplay.log:263、B/realplay.log:385原生gun-selection PASS gun=89，
  各一次GunDown尝试；战斗采样持续为gun89。A:749、B:981清房后
  PASS gun=338，各一次尝试。没有修改枪属性或直接装备。
- 双端coop-sharing.tsv两向PASS：net3/item208及net4/item175，
  shared/claimed/retired/senderUnchanged均True。world1 pedestal-route.tsv
  PASS，包括原生展示、输入领取、收据、撤销展示与3秒库存稳定。
  不证明本轮触发过第43轮的动态路径失效重选。
- 双端water-fixture.tsv受控样本ID796031808 PASS，位移2.8125／2.5625，
  动画、水迹、目标采样点熄灭、干燥对照仍燃烧；不替代天然壁炉。
  fireplace-route.tsv四行均UNCOVERED，world2～7台座未覆盖。

### 新破碎证据与不确定性

A/realplay.log:598在180.47、frame12868记录原桶-106170、(108.6,128.7)破碎：
MinorBreakable.Break <- ApplyEnvironmentRequest <- TickHostEnvironmentRequests
<- TickEnvironment <- Update。
B/realplay.log:812在147.86、frame12320记录原桶-100748与
8x8_enemy_projectile_dark(Clone)接触，projectile=True、ownerType=AIActor、
localOwner=False、OnlyPlayerProjectilesCanBreak=False。
紧随B:813在147.87、frame12321由TryReplayEnvironmentState
<- HandleEnvironmentState <- HandleWorldPacket回放破碎。
这与第44轮本地玩家Mask_Gun弹体接触不同，也不是第41／43轮主机原生爆炸栈。
各端时钟不可相减；接触、环境请求未记录共同弹体ID／事务号，
不能仅凭相邻日志断言唯一请求发起者或对应主机弹体命运。

主审当前src/EtgMultiplayerEnvironment.cs:1022的MinorBreakPrefix：
客户端、场景就绪且非环境回放时，原生Break转为EnvironmentMinor请求；
该入口没有触发者字段。原生decompiled/MinorBreakable.cs:244-300在
OnlyPlayerProjectilesCanBreak=False时允许敌方弹体触发Break。
两者的组合解释了可达链路，但尚不证明产品权责错误；不以“保桶”要求
直接屏蔽敌方破坏、不修改OnlyPlayerProjectilesCanBreak、爆炸或危险弹幕。
下一步审查同源主机／镜像弹体和环境事务权责，必要时增加有界关联证据，
再与未实机下水道候选统一复测。此轮没有新增产品或夹具代码修改。

### 收尾与体验

四GAME/CAPTURE disposed=true、failures=[]，审计只读，无遗留游戏／捕获进程；
五正式文件未变。存档changed0/missing8/added8/metadata3，均UnityAnalytics，
保留FORMAL_SAVE_MISSING/SAVE_FILE_SET_CHANGED/FORMAL_SAVE_METADATA_CHANGED，
授权变化不是隔离PASS。
`experience-20261006-062924-899/report.md`就绪非加载样本：
A16328帧63.13FPS、p95/p99 28.29/74.98ms、max343.48、>50/100ms181/17；
B18384帧71.08FPS、25.09/72.66ms、max350.92、224/2。
GC0与长帧重叠176/181、223/224，仅相关性。RTT p50/p95/max
99/99/440与10/106/106ms，接收年龄341/93ms、队列1940/42443bytes、
预算耗尽8/50。发送错误／丢弃峰值0/0不是零丢包证明。
两端实际OpenGLCore/RX9070XT/OpenGL4.5驱动26.6.1.260513、
Unity2017.4.27f1/multithreaded=false，仍为本地UDP诊断条件，
不外推Steam／公网、默认D3D11或性能ABBA。总账仍83项、9关闭／74开放。

## 第47轮候选：镜像小型场景物接触权责

第46轮具体接触弹体与环境事务仍未绑定，不追认其所有细节。但当前代码存在
可直接构造的权责缺口：已登记远程弹丸在客机触发MinorBreakable原生接触，
接着MinorBreakPrefix把Break转成主机请求，镜像因此可以发起世界破坏。

实际资源证据`build/blue-drum-collision-20261006.json`为只读UnityPy解析：
shared_auto_002 SHA256 `0021834D7BD7473BC84490DFB6AADCA4422195DCD1798BCED3209D71E055C53F`，
Blue Drum Kickable pathId6239228403898304978，碰撞层6／8／10／9，
OnlyPlayerProjectilesCanBreak=0，不含BulletBreakable(12)。这不是运行实例观测。
原生PhysicsEngine先调用接触双方的OnPreRigidbodyCollision，再检查SkipCollision；
因此仅在弹体侧设置Skip仍不能阻止小型场景物回调先调用Break。

产品新增MinorProjectileCollisionPrefix，只识别client、sessionStarted及
remoteProjectileIds中的精确弹体实例；在该MinorBreakable回调中设置SkipCollision
并跳过回调。没有按Owner类型猜测来源，不改碰撞层、玩家受伤、弹体伤害、桶属性、
登记生命周期或主机原生碰撞；普通本地弹体请求和主机破坏回放保持原路径。

`build/replica-minor-collision-20261006-064900-745/`旧路径反例失败：
`FAIL: replica contact does not locally consume the bullet`。
`build/replica-minor-collision-20261006-064957-815/` 35检查／6变异PASS，
覆盖登记、无Owner、离线／主机、场景准备、普通子弹、移除登记及回放等边界。
`build/environment-break-completion-b86227db251e498c9ee8d1aa61ecb64c/`
原破坏回放10检查通过。以上nativeUnityExecution=false，接触分发及网络为替身；
字段不变断言不是原生玩家伤害实测。

产品BuildOnly输出BUILD-OK NOT-DEPLOYED，SHA256
`BCFA957E9E0EFEEB03A802EA94FAA7689CB375E7468EA11CEC53047D00BCE8E7`。
`build/real-play-20261006-065316-352/`原生引用编译COMPILE_ONLY、launched0，
fixture `42C3DBDA3666A8F25E37C964C3E663CE1AB31C5D476EFF210B7FA0C3E8F201D3`。
待冻结同原存档／种子／PrimaryDisplay／glcore-single的Abbey+WaterFixture批次。
实机仍须检查钩子、伤害和回放，不把桶存活本身当完整权责验收。

OMP inline审查已accepted worker_done、释放并确认收件，回收列表为空，
累计released=11，无文件修改。其BulletBreakable建议不符合实际桶碰撞层，
且未覆盖双回调顺序，未采纳；主代理选择上述局部守卫。pi未轮询。

## 第47轮最终结果：主机原生敌弹破桶

`build/real-play-20261006-065545-221/`最终FAIL、launched2；
`System.InvalidOperationException: FULLRUN Abbey route requires actual fireplace passage`，
调用栈`Check(Boolean ok, System.String text) -> <DepartFullRunSewer>d__fd.MoveNext()
-> <Start>d__a.MoveNext()`。A323.11秒、B290.38秒各自记录失败；
session11504已退出1，未延长期限、跳过前置或强行载层。

冻结`build/combined-live-abbey-replica-contact-20261006-065526-188/`共1187项。
产品`BCFA957E9E0EFEEB03A802EA94FAA7689CB375E7468EA11CEC53047D00BCE8E7`，
实机fixture `53FC609D0910595A89D54F11CC8D9C1C72D1EE49E05C154F249AFAD43FB82890`。
沿用Abbey七世界／五章节、WaterFixture、两角色、种子892748981、
原主机存档、PrimaryDisplay 960×540、bounded/source/single/glcore/room/window、
GenerationTrace/PerfCounters和1800秒期限。冻结后未修改运行输入。

### 原生破坏证据

- `A/realplay.log:711`：213.34秒／frame14189，原桶-106228、位置108.6,128.7，
  接触`8x8_enemy_projectile_dark(Clone)023`，projectile=True、ownerType=AIActor、
  localOwner=False、onlyPlayerShots=False。
- `A/realplay.log:712`：213.35秒同帧，同桶Break；堆栈为
  `MinorBreakable.Break(Vector2) <- MinorBreakable.OnPreCollision
  <- PhysicsEngine.SingleCollision <- CollideWithRigidbodiesQuery
  <- BraveDynamicTree.Query <- PhysicsEngine.LateUpdate`。
  这是主机原生碰撞链，不是ApplyEnvironmentRequest，也不是爆炸协程。
- `B/realplay.log:934`：180.65秒／frame14073，原桶-100774破碎，
  `TryReplayEnvironmentState <- HandleEnvironmentState <- HandleWorldPacket
  <- HandleWorldEnvelope <- HandlePacket <- PumpReceive <- Update`。
  此前记录本地玩家普通身体接触、rolling=False；不把该身体接触推定为破坏原因。
- 两端时钟原点不同，不相减推定延迟。主机同桶同帧接触和原生堆栈证明本轮
  合法主机敌弹破坏仍然生效；第46轮客机接触／环境请求历史不追认同一因果。

客机`realplay.log:420`在44.95秒记录敌方弹体碰撞，`combat.tsv`的44.923秒
HP100、45.429秒HP99.5；后续战斗继续受伤。它反驳本轮全程免伤，
但不是逐发匹配的所有伤害路径验收。没有守卫逐次命中日志，
不能以未见客机环境请求证明所有镜像接触均被实际覆盖；
35检查／6变异仍明确是离线分发替身。

### 其它场景与边界

两端共享均PASS：net1/item208主机到客机，net2/item33客机到主机，
shared/claimed/retired/senderUnchanged均True。第一世界台座PASS，
原生显示、输入、收据及退役后3秒库存稳定；其余六世界UNCOVERED。
受控水桶796031808两端PASS，位移A2.75／B2.5625，
动画、水迹和目标采样点灭火True、干燥对照仍燃烧。
天然壁炉四项均UNCOVERED，下水道入口／两锁／原生跌落未执行。
不据此关闭完整水迹、隐藏路线或守卫所有边界；总账9关闭／74开放不变。

下一步先复核普通敌弹阶段双方站位和移动路径，避免把天然桶放在交火路径上。
只调整测试角色的原生输入，不禁止主机敌弹破坏、不改桶无敌、不减弹幕。
本轮不是新产品权责修正失败的直接证据，也不是Abbey通过。

### 收尾与体验

`process-finalization.json`四项GAME/CAPTURE均disposed=True、failures=[]、
auditsReadOnly=True，收尾后无EtG／EtgmWindowCapture。五个正式文件unchanged=True；
正式插件仍`83F034C141E4577B52A075656AFC01F93EA2C7440F3868F4181434F4E935EEF4`。
存档审计readOnly=True、error空，changed0／missing8／added8／metadataChanged3
均为Unity Analytics路径；保留FORMAL_SAVE_MISSING、SAVE_FILE_SET_CHANGED、
FORMAL_SAVE_METADATA_CHANGED，不声称隔离PASS。

`experience-20261006-070142-422/report.md`进层后非加载样本：
A16332帧，等效63.51FPS，p95/p99 28.35/77.09ms，最长150.24ms，
>50/>100ms为180/23；B18612帧，72.39FPS，24.29/73.63ms，最长333.64ms，
232/2。GC0与>50ms重合178/180和231/232，仅是相关性。
应用RTT p50/p95/max为A88/92/372ms、B18/164/164ms；
接收年龄max377/100ms、队列峰值1841/42556bytes、预算用尽峰值3/49。
首连后非连接采样0、发送错误／丢弃峰值0不等于零丢包。
两端运行时异常相关日志0、Windows故障查询完成，仍是失败截断批次。

两端`graphics-runtime.json`均为OpenGLCore、AMD Radeon RX9070XT、
OpenGL4.5驱动26.6.1.260513、Unity2017.4.27f1、multithreaded=False。
上述本地UDP、room镜头、glcore/single诊断值不是Steam／公网、默认D3D11、
ABBA或完整性能验收。

## 第48轮候选：普通敌人与空波次站位保持

复核第47轮发现，旧站位距离只取当前可见爆炸敌人的距离要求，
普通敌人阶段会回到0；无目标分支也没有调用保桶站位选择。
客机combat.tsv在176.227秒为(111.44,126.94)、1敌人，
176.731秒为(114,127.5)、0敌人，177.234秒为(115.44,129.06)、0敌人。
180.09秒记录角色接触桶、rolling=False；主机随后原生敌弹破桶的证据另存。
这些位置不能唯一重建弹道或识别射手，不据此修改产品破坏权责。

夹具新增按RoomHandler存储的站位距离：当前世界、当前房间存在原有完整水桶时，
距离为max(8,该房间历史值,当前爆炸距离要求)，从有敌人阶段保留到空波次。
8仅是测试站位参数；另一房间独立记录，换世界／失去原桶时不启用，
路线开始和finally均清理记录。目标选择沿用原生连通地面、占用与碰撞检查；
有目标和无目标分支均使用站位目标，此范围内不触发可选的定时切向翻滚。
没有传送、修改速度／碰撞／伤害／爆炸范围，也不屏蔽主机敌弹破桶。
目标点较远不意味着整条原生路径都较远，更不是桶必定存活的保证。

`build/fullrun-navigation-20261006-071228-746/summary.json`：
752检查、245变异PASS、nativeUnityExecution=False。新增13项检查覆盖
最小距离、18的增长／跨波次保持、房间独立、失桶／换世界／清理及空波次目标；
新增6个变异均被拒绝。CombatTick分支接线与清理另有源码契约检查，
这些离线替身和契约不是Unity实机行为。

`build/real-play-20261006-071229-035/`原生引用编译COMPILE_ONLY、launched=0，
processes=[]、failures=[]，存档审计readOnly=True、error空、failures=[]。
产品仍为`BCFA957E9E0EFEEB03A802EA94FAA7689CB375E7468EA11CEC53047D00BCE8E7`；
编译fixture为`47FDDC27175C3989D6C8E2CD34B28D0E3C28B5F6172F7DE886877AE32A64C050`，
正式插件未部署。待冻结后沿用原种子／存档／显示与图形配置统一Abbey+WaterFixture。
本候选不新增任务关闭，仍9关闭／74开放。

## 第48轮最终：原桶存活，北踢后未灭火

`build/real-play-20261006-071547-203/`最终FAIL，session67580退出1：
`PROBE_FAILED A: FAIL combat progression incomplete; FAIL System.TimeoutException: FULLRUN barrel did not extinguish native fireplace`。
冻结为`build/combined-live-abbey-room-standing-20261006-071535-510/source-manifest.json`，
1187项已核验。产品仍为BCFA957E9E0EFEEB03A802EA94FAA7689CB375E7468EA11CEC53047D00BCE8E7，
实机fixture为3C3990FBFB38BE5D1724690D8AD1B472019BD686F3FEC3C2C5B3CBC9E9407560。

两端原桶经过普通战斗存活，从(108.6,128.7)实际侧移至(115.3,128.7)；
A247.25秒观察身体接触，247.77秒完成稳定挡停；B214.99秒准入北踢。
B走至(115.3,127.6)，216.33秒方向／最近目标检查通过并提交原生交互输入；
A249.13秒同步kick-ready。随后A269.15／B236.51秒达到原20秒灭火等待期限。
两端时钟原点不同，不相减。最终战斗血量A92／B86.5，普通伤害没有关闭。

这次缺少北踢后运动、事务结果、碰撞及破碎位置：旧
`fullRunBarrelRouteData`和候选集合在战斗finally已经清空，观察钩子因而返回。
日志缺失不证明踢动没有发生，也不证明主机身体挡住了桶；不通过延长期限修复。
两端fireplace-route.tsv均为barrel-motion FAIL、其余三项UNCOVERED，
下水道未执行。共享、台座及世界1受控水桶PASS不替代天然壁炉。

四个GAME/CAPTURE均disposed=true，process-finalization无失败且auditsReadOnly=true；
formal-files-after.json五项unchanged=true，正式插件未部署。
存档审计readOnly=true、error空，changed0／missing8／added8／metadataChanged3，
保留FORMAL_SAVE_MISSING、SAVE_FILE_SET_CHANGED、FORMAL_SAVE_METADATA_CHANGED，
不声称存储隔离通过。

`experience-20261006-072049-508/report.md`进层后非加载样本：
A11818帧、58.21FPS，p95/p99为32.91/83.29ms，最大123.77ms，>50/>100ms为168/28；
B14289帧、70.34FPS，25.52/75.04ms，最大116.25ms，199/2。
GC0与>50ms重合165/168、197/199只是相关性。
应用RTT p50/p95/max为A91/95/364ms、B10/166/166ms；
接收年龄max384/147ms、队列峰值1145/42765bytes、预算用尽峰值3/34。
两端运行时异常相关日志0，Windows故障查询完成。
仍为本地UDP、glcore/single、room诊断，不是默认D3D11／公网或性能ABBA验收。

## 第49轮候选：独立只读观察范围

观察集合与战斗输入集合分离；战斗finally按原时点结束保桶输入范围，
观察持续覆盖侧踢、北踢及后续壁炉路线。外层迭代器finally释放内层并清理引用，
日志关闭也在释放日志前清理，异常／取消不能遗留旧世界引用。
仅记录当前世界原桶：接触最多32、破碎8、运动96条；北踢等待每0.5秒采样，
原20秒期限不变。Kick返回、StopRolling前后记录nativeID、帧、位置、
速度、刚体启用、完整性及角色位置；返回钩子本身不是动作成功证明。
ApplyKickableRequest返回最多16条，记录原包id、txn、slot及result；
此项覆盖观察范围内的请求，不能把不相关ID自动归到原桶。
没有修改产品、事务、碰撞、速度、桶属性或伤害。

离线证据：
- `build/fullrun-navigation-20261006-073216-454/summary.json`：778检查／256变异PASS；
  新增26检查及11变异，覆盖原桶／世界、独立范围、预算、日志异常、包字段和迭代器清理。
- `build/probe-log-lifetime-20261006-073452-856/`：18检查／10变异PASS；
  提取实际清理方法，确认正常／重复关闭、关闭回调及I/O异常前引用已清空。
- `build/probe-clock-20261006-073516-778/`：23检查／8变异PASS。
- `build/real-play-20261006-073216-577/`：COMPILE_ONLY、launched=0，
  fixture为3C47FFAD5F006A646EC4A43B1FFFE3A8D0E002DE981933B39CC25D821510C053。

以上离线替身及原生引用编译不证明Unity钩子实际命中。候选尚未实机；
冻结后继续同一Abbey+WaterFixture批次覆盖既有权责、站位、交互及隐藏路线。
第48轮不新增关闭，当前仍9关闭／74开放。
## Round 49 Addendum (2026-10-06)

Run `build/real-play-20261006-073900-818/` finished FAIL later in the first
Boss reward route (`FULLRUN interaction route` on B), not in the fireplace.
Both `fireplace-route.tsv` files contain four PASS rows. The original barrel
survived combat, moved sideways, stopped against the host's native body,
then moved north. A241.88 records native kick-return velocity (0,3) and
transaction 183 / id 1380431583 / slot 1 / result 1. Transaction 182 was the
earlier sideways kick. Repeated positions advance toward the fireplace.
A246.87 observes the fire inactive and grate disabled; A247.04 records
original -106194 breaking at (115.4,144.2) through `KickableObject.Update`.
B214.27 records original -100742 replaying the same break position.
Both actual bodies reach `Castle_Special_SewersEntrance_01` at (35.9,92.1);
the room10 screenshots were inspected. Locks and sewer descent were not run.
This does not establish the cause of round 48's missing northward result,
nor close the full water-trail task.

The four owned GAME/CAPTURE processes were disposed with no finalization
failure; all five formal files were unchanged. Read-only save audit:
changed=0, missing=8, added=4, metadataChanged=3; retained failure flags
`FORMAL_SAVE_MISSING`, `SAVE_FILE_SET_CHANGED`,
`FORMAL_SAVE_METADATA_CHANGED`. Storage isolation is not claimed.
Product SHA256:
`BCFA957E9E0EFEEB03A802EA94FAA7689CB375E7468EA11CEC53047D00BCE8E7`;
actual fixture:
`59F3E53D076BB2139D2B297E67A4B331C1F74FC899E9621A73EFC446866FF4B4`.

`experience-20261006-074748-594/report.md` reports after-ready non-loading:
A 28574 frames / 66.43 FPS / p95 30.02 ms / p99 42.55 ms / max 416.30 ms,
273 frames over 50 ms and 48 over 100 ms, GC overlap 270/273.
B 31751 frames / 73.87 FPS / p95 26.35 ms / p99 72.47 ms / max 139.23 ms,
363 over 50 ms and 5 over 100 ms, GC overlap 357/363.
RTT A 85/94/375 ms, B 13/13/165 ms; receive-age maxima 501/116 ms;
queue maxima 1770/42716, budget-exhaust counts 15/91; runtime exception
lines 0/2. This local UDP, glcore/single/room diagnostic is not a default
D3D11, public-network, or controlled performance comparison.
Next candidate addresses native-ready pedestal arrival; see
[pedestal evidence](normal-fullrun-pedestals-20261005.md).

## 第50轮：北踢成功后被原生障碍停住

`build/real-play-20261006-080203-889/` 已结束FAIL，session58420退出。
A的 `realplay.log:901-909` 记录原桶-106174：
233.82秒、帧14404北踢返回速度(0,3)，id1380431583、txn77、slot1返回Applied；
236.16秒、帧14525在(115.2,135.7)接触 `Default Barrel`，
同帧StopRolling前速度(0,3)、返回后(0,0)，此后完整静止至20秒期限。
B原桶-100760也停在相同位置。这证明本轮原生实体阻挡，
不是北踢请求未执行；不反推第48轮原因。
两端壁炉表均为运动FAIL、其余三项UNCOVERED，台座就绪候选及下水道尚未到达。
保留第49轮双端四项PASS及LOG1004-02的原关闭范围。

本轮产品仍为
`BCFA957E9E0EFEEB03A802EA94FAA7689CB375E7468EA11CEC53047D00BCE8E7`，
实际fixture为
`3A4BDA5BA05037F353AD0D1E58DA3C58ADED882472BA9C98BB92293ACFC63842`。
四个所属GAME/CAPTURE均disposed、收尾失败为空；五个正式文件均未变。
只读存档审计changed=0、missing=4、added=8、metadataChanged=3，
保留FORMAL_SAVE_MISSING、SAVE_FILE_SET_CHANGED、FORMAL_SAVE_METADATA_CHANGED，
不声称存储隔离通过。

`experience-20261006-080650-980/report.md` 进层后非加载：
A10998帧／58.52FPS，p95/p99为32.52/86.01ms，最大120.39ms，
>50/>100ms为164/25；B13396帧／71.23FPS，27.24/73.16ms，
最大114.68ms，179/1。GC与>50ms重合163/164、178/179，仅为相关性。
RTT p50/p95/max为A87/96/152ms、B10/164/164ms；
接收年龄最大293/87ms、队列峰值1117/42815bytes、预算用尽峰值3/27。
两端运行时异常相关日志0，Windows故障查询完成。
本地UDP、glcore/single、room诊断不能代替默认D3D11、真实网络或性能对照。

## 第51轮候选：只读实体路径筛选

原地格检查未检查路径上的刚体。新增 `FullRunBarrelSegmentClear`，
以原桶各启用、非触发像素碰撞体逐像素检查横段和假想转角后的北段，
使用原生 `PixelCollider.Overlaps(other, -offset)`，不移动刚体或碰撞体。
按实际碰撞层对检查，并计入原生Kick的EnemyBlocker覆盖；
保守忽略单帧碰撞豁免，不承诺预测所有未来运动或原生回调。
只有指定炉栅在终点0.75单位内可作为预期末端接触，
不能跳过中间炉栅、旁侧障碍或其它末端物体。
候选先检查火格A、再检查B，保留双方选择一致屏障；
侧踢原生停稳后用实际位置重新检查北段。地格、原生按键、
碰撞、伤害及20秒期限均不变，没有清除障碍。

新增离线23项检查、10个变异反例：转角后障碍、第二火格、
单像素／反向路径、像素空洞、层与启用状态、炉栅边界及不修改原生状态。
引擎像素数据仍为替身，不是Unity实机证明。
原生引用 `build/real-play-20261006-081732-369/` COMPILE_ONLY、launched=0；
fixture `841865227A4D1DDBDECFBC1F691634CD4197C270209DE377D2EDA3599FB1F6DC`。
首次离线编译因Vector2替身缺少除法运算符失败，已补齐替身能力；
保留 `build/fullrun-navigation-20261006-081732-337/compile.log`，不修改有效原生算法。
完整导航回归 `build/fullrun-navigation-20261006-081831-551/summary.json`
824检查／272变异PASS、nativeUnityExecution=false，session26272退出0。
第51轮仍须统一冻结并实机，不能由本候选关闭完整水迹或隐藏路线。

## 第51轮最终结果：战斗中原桶破碎

`build/real-play-20261006-082452-431/` 已结束FAIL，session45473退出1。
主机A218.88、frame14375，原桶-106262先接触
`8x8_enemy_projectile_alternating(Clone)004`，同帧原生
`MinorBreakable.OnPreCollision -> Break`破碎；客机B185.77、
frame14290原桶-100812在同位置回放。该次Owner记录为none，
不能据弹体名称补造具体射手。主机合法原生破坏没有被屏蔽。

候选桶列表为空，实体路径筛选未执行，双方壁炉四项均UNCOVERED，
不是筛选通过或筛选失败。之后第一Boss奖励阶段客机在两个台座附近
寻路超时，详见台座专项文档；下水道未执行。第49轮双端天然通行
证据保留，完整水迹、隐藏路线和老国王仍未关闭。

本轮fixture为
`F5D9067D98A673202A2090A6C5CA4CBE59F7B64BAF703D348970677C3EF8EC57`；
产品仍为`BCFA957E9E0EFEEB03A802EA94FAA7689CB375E7468EA11CEC53047D00BCE8E7`。
四个所属GAME/CAPTURE进程均已收尾，五正式文件未变；
只读存档审计changed=0、missing=8、added=4、metadataChanged=3，
保留三项失败标志，不声称隔离PASS。

体验报告`experience-20261006-083137-248/report.md`：
ready后非加载A18370帧／60FPS，p95/p99=31.96/82.56ms，
max323.39ms，>50/100ms为231/56；B21055帧／68.96FPS，
27.12/76.10ms，max109.41ms，291/4。GC重合228/231及290/291。
RTT为A86/91/350、B13/165/165，接收年龄最大427/92ms，
队列峰值1583/42865、预算耗尽15/62。此为本地UDP、
glcore/single、整房诊断配置，不是默认图形／性能／真实网络验收。

## 第52轮最终结果：起点重叠被预判拒绝

`build/real-play-20261006-084257-677/` 已结束FAIL，session66640退出1：
`FULLRUN Abbey route requires actual fireplace passage`，栈为
`DepartFullRunSewer -> Start`。该前置断言没有被绕过，下水道未执行。
两端原桶本轮存活；A230.38／B197.53的`BARREL-ROUTE`在第一采样点
(108.6,128.7)拒绝两条侧踢路线，阻挡物均为
`Default Barrel Undecorated`，边界(107.9,127.0)->(109.0,128.4)。
未发出踢桶输入，双方壁炉四项均UNCOVERED。这是夹具预判拒绝，
不是本轮原生碰撞停桶，不补造第48轮原因。

之后第一Boss奖励阶段，双端台座领取及两方向分享均PASS；
收据、库存稳定及展示退役都有记录。详见台座专项补记。
完整水迹、隐藏路线、老国王及第51轮寻路失败仍未由本轮解决。

本轮fixture为
`092C3ECF5D2045F61AF460A3712546DF35DA4EBF9A0687E098E70A9EC7BFBB69`，
产品仍为`BCFA957E9E0EFEEB03A802EA94FAA7689CB375E7468EA11CEC53047D00BCE8E7`。
四个所属GAME/CAPTURE进程收尾成功，五正式文件未变；
只读存档审计changed=0、missing=4、added=8、metadataChanged=3，
error为空，保留`FORMAL_SAVE_MISSING`、`SAVE_FILE_SET_CHANGED`、
`FORMAL_SAVE_METADATA_CHANGED`，不声称隔离PASS。

体验报告`experience-20261006-084914-424/report.md`：
ready后非加载A16092帧／57.98FPS，p95/p99=34.57/93.12ms，
max350.29ms，>50/100ms为263/82；B19255帧／69.38FPS，
27.55/76.95ms，max325.41ms，286/5。GC重合249/263及285/286。
RTT为A71/95/348、B11/162/162，接收年龄最大301/116ms，
队列峰值1973/42782，预算耗尽10/43；异常相关日志行双端0。
本地UDP、glcore/single、整房诊断配置不作为默认图形或公网验收。

## 第53轮候选：只读识别起始重叠脱离

原生`KickableObject.Kick`会登记起点重叠物的碰撞例外，
排除PlayerCollider／PlayerHitBox；`PhysicsEngine.LateUpdate`在
可碰撞像素不再重叠后移除例外。旧预判把首个重叠像素立即判为路障，
遗漏了这项原生行为。没有调用原生登记方法或修改碰撞例外。

`FullRunBarrelSegmentClear`现在只对同一像素碰撞体对的起始实心重叠
允许连续脱离，首次分离即终止这项预判例外。仍拒绝玩家两层、
分离后的重新接触、途中新碰撞体／新物体；假想转角使用其自身起点。
这是保守的静态路线筛选，不是对移动物体或整个物体级例外的完整模拟。
只改夹具预判；原生按键、物理、伤害、20秒期限和方向站位均不变。

新增9项离线检查、5个变异反例；像素／引擎仍由替身提供。
原生引用编译`build/real-play-20261006-085322-932/`为COMPILE_ONLY，
launched=0，fixture
`39BE3F2B8A7B5AA6E9F5024BD230E71E0286CD2F33DACD0E345D1CCC3E2B3702`；
未启动游戏，未采集本候选运行帧时／网络／稳定性数据。
邻接台座`build/fullrun-pedestals-20261006-085407-783/summary.json`
66检查／24变异PASS。完整导航回归
`build/fullrun-navigation-20261006-085322-721/summary.json`
842检查／281变异PASS，nativeUnityExecution=false，session11624退出0。
不能以编译、替身检查或变异检出代替实机。

## 第53轮最终结果：实际挡停点偏离可通行北踢路线

`build/real-play-20261006-085906-075/` 已结束FAIL，session37551退出1：
`FULLRUN actual stopped barrel admits north kick`。两端壁炉运动行FAIL，
其余三行UNCOVERED；未发出北踢输入，未抵达台座和下水道测试。

A220.30的只读筛选拒绝x=115.5路线，阻挡物为
`Default Barrel Undecorated`，边界(114.9,136.0)->(116.0,137.4)，
接着选中x=116.5。A223.34的原桶-106164实际横踢速度(3,0)，
事务39、id1380431583、slot1返回Applied。A225.87、frame14349
实际接触玩家并由原生StopRolling停止，A226.40稳定位置约(116.2,128.7)。
实际北踢复核于A226.44拒绝同一普通桶；B原桶-100784也在相同位置拒绝。
因此起点重叠已不再阻止本轮横踢，实际通道守卫仍有效；
这不证明第48轮失败原因，也不是踢桶事务拒绝。

fixture为`F82828DF0C424627892578C273C75FB1D4B0D6FFFD5F2C00F348F9546341EDCC`，
产品仍为`BCFA957E9E0EFEEB03A802EA94FAA7689CB375E7468EA11CEC53047D00BCE8E7`。
四个GAME/CAPTURE进程全部收尾，五正式文件未变。只读存档审计
changed=0、missing=8、added=4、metadataChanged=3，error为空，
保留`FORMAL_SAVE_MISSING`、`SAVE_FILE_SET_CHANGED`、
`FORMAL_SAVE_METADATA_CHANGED`，不声称隔离PASS。

`experience-20261006-090324-372/report.md`记录ready后非加载：
A9954帧／61.96FPS，p95/p99=32.43/85.32ms，max131.13ms，
>50/100ms为143/39；B11447帧／71.26FPS，27.35/74.12ms，
max115.13ms，164/1。GC重合142/143及163/164。
RTT为A85/95/363、B11/162/162，接收年龄最大173/92ms，
队列峰值1248/43071，预算耗尽4/28；双端异常相关日志行0。
本地UDP、glcore/single、整房诊断仍不代表默认图形或真实网络验收。

## 第54轮候选：挡停碰撞体对与原生像素间隔

旧站位计算只取桶PrimaryPixelCollider和第一个PlayerCollider。
实际原生碰撞会遍历可碰撞的像素对；Blue Drum资产包含宽度不同的
多个碰撞体，但资产字段本身不证明第53轮具体哪一对先接触。
`PixelCollider.Max`为`m_position + m_dimensions - IntVector2.One`，
`LinearCast`发现下一像素重叠时返回此前的`NewPixelsToMove`，
所以旧版直接对齐两侧边界还遗漏了一个像素的非重叠间隔。
这些是源码可验证的计算缺口，不把整段实机位置误差都归给某一碰撞体。

`FullRunBarrelBlockStand`现在遍历桶与玩家的全部有效非触发碰撞体对，
仍要求原生CanCollideWith，并限定玩家PlayerCollider／PlayerHitBox层。
按横踢方向取最先可能接触的一对所需站位，保留该对的垂直对齐；
`FullRunBarrelBlockGoal`加入方向性的1/16单位间隔。
只计算输入目标，不移动刚体、修改碰撞体或调用Kick／StopRolling。
实际停稳、0.35转角误差、20秒期限和北踢实体路径复核均不变。
挡停日志新增精确角色中心与目标坐标，便于核对实际到位误差。

新增19项检查和7个变异反例，覆盖次级／顺序／东西方向／玩家HitBox、
无效碰撞体／刚体、非有限值和只读性。初次编译因误用不存在的
`FullRunFinite`失败，保留`build/fullrun-navigation-20261006-091040-242/`
和`build/real-play-20261006-091040-450/`，随后改为现有显式数值检查。
原生引用`build/real-play-20261006-091141-268/`为COMPILE_ONLY，
launched=0，fixture
`E9D972559AC3242F4D93678526E2C5C9BB0AADCF07074CECC45743F1A318B1D0`。
台座`build/fullrun-pedestals-20261006-091203-865/summary.json`
66检查／24变异PASS；本候选尚未实机，不能以替身测试宣称挡停位置已修复。

最终导航`build/fullrun-navigation-20261006-091655-945/summary.json`
861检查／288变异PASS，nativeUnityExecution=false。前一次
`build/fullrun-navigation-20261006-091141-133/`基线通过，但
`disabled-weak-point-selected`的全局替换误改新挡停方法，提前触发
`FAIL barrel blocker rejects inadmissible collider 0`。现将该变异和同样
有跨方法匹配的`disabled-obstacle`分别限定到FullRunAimPoint、
FullRunCellAllowed，保留原预期断言；重跑全部变异均通过。
此修改仅修正测试变异作用域，不改变运行候选，也不把旧失败改写为PASS。

## 第54轮：原生战斗破坏，挡停候选未执行

`build/real-play-20261006-092030-954/`最终FAIL，session36572退出1：
`FULLRUN Abbey route requires actual fireplace passage`，Check经
DepartFullRunSewer再到Start。A日志693～703行：206.87秒／frame13275，
原桶-106184位于(108.6,128.7)，接触
`8x8_enemy_projectile_alternating(Clone)004`，同帧Break调用链经过
MinorBreakable.OnPreCollision、PhysicsEngine.SingleCollision、
CollideWithRigidbodiesQuery、LateUpdate。ownerType=none，不据名称补造
具体发射者；这是主机原生破坏，不是本轮客户端镜像提交。
B174.30秒／frame13593原桶-100818在同位置收到权威破碎回放。
没有踢桶输入，双端壁炉四项均UNCOVERED；新的全部体对／像素间隔挡停
未执行，也没有下水道锁、坑洞或加载证据。第53轮实际停点偏差仍待验证。

双端第一世界个人台座PASS：A net4/item124、B net3/item208；
双向分享均有shared/claimed/retired/senderUnchanged通过。
双方实际触发当前原生就绪点领取，无ROUTE-DIAG；不能补造第51轮寻路原因，
世界2～7仍UNCOVERED。第55轮不改运行代码，沿用同配置作一次完整复测；
保留本轮失败，不补桶或压制原生危险来保障路线。

冻结`build/combined-live-abbey-blocker-pairs-20261006-092017-162/`
1187项，40编译输入、10相邻测试输入、83任务行及8存档输入一致。
产品`BCFA957E9E0EFEEB03A802EA94FAA7689CB375E7468EA11CEC53047D00BCE8E7`，
fixture`53F9D53170A89141AD026442401288234E024116418C83D3287296B4D63BBCB1`；
正式插件`83F034C141E4577B52A075656AFC01F93EA2C7440F3868F4181434F4E935EEF4`。
四GAME/CAPTURE disposed=true、failures=[]、auditsReadOnly=true；
五正式文件unchanged=true。存档只读审计error为空，changed=0、missing=4、
added=8、metadataChanged=3；FORMAL_SAVE_MISSING、SAVE_FILE_SET_CHANGED、
FORMAL_SAVE_METADATA_CHANGED保留，不声称隔离PASS。

`experience-20261006-092627-500/report.md`进层后非加载：
A15654帧／60.82FPS，p95/p99 31.99/86.19ms，max364.41ms，
>50/>100ms为203/58，GC重叠197/203；
B18517帧／71.96FPS，26.11/75.45ms，max320.01ms，242/2，GC241/242。
RTT p50/p95/max A80/89/386、B9/164/164ms，接收年龄max365/94，
待收峰值1589/43071bytes，预算用尽峰值12/51；运行时异常相关行均0。
仍为本机UDP、glcore/single、room诊断，不替代公网、默认图形或性能ABBA。

## 第55轮：实际挡停与天然壁炉通过，后续锁同步失败

`build/real-play-20261006-092939-723/`双端fireplace-route.tsv四项PASS。
A原桶-106186在234.38秒事务43 Applied后侧踢速度(3,0)，
236.65秒／frame14183由原生StopRolling在(115.4,128.7)停稳；
237.20秒实际北向检查通过，238.57秒事务44 Applied后北踢速度(0,3)。
位置样本由130.2向142.4推进，243.74秒／frame14551在(115.4,144.2)
由KickableObject.Update触发原生Break。B原桶-100816回放相同路径与破碎位置；
镜像速度为0仍不是主机停桶证据。双端实际身体进入
Castle_Special_SewersEntrance_01，天然开关、门动画与通行均已记录。

全部体对／像素间隔挡停本次在115.5路线实际执行，不外推第53轮116.5路线，
不解释第48轮缺失的北踢因果，也不以这些位置样本关闭完整水迹任务。
后续第一把下水道锁仅主机解开、客机超时，整体仍FAIL；
第55轮身份、审计、性能及主机普通锁发布候选详见
[Abbey第55轮记录](normal-fullrun-abbey-20261005.md)。
LOG1004-02保持既有关闭，其余任务没有新增关闭。

## 第56轮：116.5路线灭火通过，开关事务被拒

`build/real-play-20261006-095624-929/`最终FAIL：
`PROBE_FAILED A: FAIL combat progression incomplete; FAIL System.TimeoutException: FULLRUN native fireplace secret reveal`。
堆栈为Wait d__2、Start d__a，exec47478退出1。
A原桶-106158在243.73秒事务56 Applied侧踢，246.36秒原生StopRolling
停在(116.4,128.7)；248.79秒事务57 Applied北踢，253.97秒
在(116.4,144.2)由KickableObject.Update触发Break。
B镜像-100768位置路径与破碎对应，速度零不作主机停稳证据。
双端fireplace-route.tsv运动／灭火PASS、开关FAIL、通行UNCOVERED。

B选点(116.3,146.7)，225.12秒通过原生最近交互检查，225.28秒提交；
B/BepInEx/LogOutput.log:2092记录
`Environment request for unknown id=66923323 was rejected by the host (txn=58)`。
A/B分别277.97／245.30秒揭示等待超时，没有执行下水道锁候选。
Unknown同时用于多个主机拒绝分支，不能据此断言对象不存在、距离不足或丢包。
本次证明116.5路线实际运动，不回填第48轮原因或完整水迹验收。

产品F5A27F25AFA670090EA7A7C330D70F8C24826DF0074F8AC6731E3B62B634FE98，
fixture150347159BD63823E5636F73C8098C50815C94134BB85E21E1525C596B9C4346；
正式插件83F034C141E4577B52A075656AFC01F93EA2C7440F3868F4181434F4E935EEF4。
四GAME/CAPTURE disposed=true、failures=[]、auditsReadOnly=true；五正式文件未变。
存档只读审计error为空，changed=0、missing=4、added=8、metadataChanged=3；
FORMAL_SAVE_MISSING、SAVE_FILE_SET_CHANGED、FORMAL_SAVE_METADATA_CHANGED保留。

`experience-20261006-100135-863/report.md`进层后非加载：
A12928帧／60.94FPS，p95/p99 32.59/80.06ms，max120.60，>50/>100为171/30，
GC重叠168/171；B15097帧／71.17FPS，26.07/74.72ms，max131.82，205/3，
GC201/205。RTT A100/100/449、B19/115/115ms，接收年龄max395/96，
待收1076/42865bytes，预算用尽8/44，运行时异常相关行均0。
本机UDP、glcore/single/room诊断不代表公网／默认图形／性能ABBA或隔离通过。

### 第57轮候选：限流拒绝分支取证

ApplyFireplaceRequest保留原检查顺序与Unknown回包，分开记录context-or-wire、
slot、down、position-unavailable、position-nonfinite、binding、room、range、
native-incomplete；包含id／txn／slot／对象坐标／主机请求位置／距离／flags。
固定原因键使用既有EnvironmentLogThrottled，日志异常不改变拒绝或原生状态。
未改变1单位距离、20秒等待、原生开关、重试、包格式或身份算法。

`build/fireplace-20261006-100842-401-None/`94检查PASS；
100859-916至100902-915的19个变异均命中预期反例。
`build/fireplace-native-il-20261006-101000-632/`20项结构核验PASS；
`build/native-lock-interact-20261006-100944-497/`31检查／9变异PASS。
这些均nativeUnityExecution=false，位置、网络和Unity边界有替身，不能证明实机原因。
BuildOnly未部署，新产品
5D3A31272D01C29000F7B0F746091123440FCE074D3927E9F290DC77A0740B51；
`build/real-play-20261006-100944-409/` COMPILE_ONLY、launched=0，
fixtureA3207CA6F43D44A2903B58C7745D67DFEC081FB579EBB467AC0AD91662F90109。
新诊断与未实际执行的正常锁发布候选统一复测，不关闭完整任务。

## 第57轮：主机距离拒绝与第58轮候选

`build/real-play-20261006-101527-878/`最终FAIL，session23066退出1：
`PROBE_FAILED A: FAIL combat progression incomplete; FAIL System.TimeoutException: FULLRUN native fireplace secret reveal`。
堆栈Wait d__2、Start d__a；双端运动／灭火PASS、开关FAIL、通行UNCOVERED。
A/B分别267.21／234.56秒超时，没有执行正常锁候选或下水道。
A/BepInEx/LogOutput.log:1538记录：
`Fireplace request rejected reason=range id=66923323 txn=48 slot=1 wireSlot=1 object=112,142 position=116.375,146.4375 distance=1.06800044 flags=1 registeredBindings=1`。
绑定和灭火状态存在，主机实际距离超过原生1单位。B214.39秒通过本地最近交互检查，
214.55秒提交，但没有同帧精确位置日志，不能唯一归因位置包延迟，也不回填第56轮原因。
原生CenterPosition与TryCoopPosition均为HitBox中心，不据此修改坐标语义。

产品5D3A31272D01C29000F7B0F746091123440FCE074D3927E9F290DC77A0740B51，
fixtureEEFDBD5C6446F32F0C5F8DF2FFDEE26FFD050AD3E0E006CD69CBC8183743433C。
四GAME/CAPTURE disposed=true、failures=[]、auditsReadOnly=true；五正式文件未变。
存档readOnly=true、error为空，changed=0、missing=8、added=8、metadataChanged=3；
FORMAL_SAVE_MISSING、SAVE_FILE_SET_CHANGED、FORMAL_SAVE_METADATA_CHANGED保留。
`experience-20261006-102028-032/report.md`进层后非加载：
A12290帧／60.98FPS，p95/p99 32.71/84.10ms，max130.79，>50/>100为170/37，
GC重叠167/170；B14608帧／72.49FPS，23.86/71.46ms，max131.03，186/3，
GC182/186。RTT A78/93/375、B17/162/162ms，接收年龄max483/71，
待收1205/42457bytes，预算用尽7/32，运行时异常相关行均0。
仍是本机UDP、glcore/single/room诊断，不是公网、默认图形、性能ABBA或隔离通过。

第58轮产品仅对队列中的壁炉距离失败使用0.5秒原入队窗口：
返回Busy时保留同一request／事务／receivedAt，容量与inFlight继续占用，
重复包不新增请求；世界、连接代次、房间、存活及有限坐标仍逐次检查。
原生距离必须<1，不扩大半径；窗口后不再等待，但首次后续检查若已合法仍可执行。
队列每帧尝试数以开始时待办量和原预算较小值为限，单个等待请求不在同帧空转。
这修复潜在位置／动作异步时序，尚不证明第57轮唯一原因或实际效果。

`build/fireplace-20261006-103152-170-None/`134检查及同批25变异PASS；
`build/kickable-20261006-103152-360-None/`74检查及同批17变异PASS。
新增40检查／6变异覆盖原事务后续合法执行、11种失效、原期限、容量、
重复请求、其它连接工作及日志失败；旧Range变异先命中新测试的失败保留，
仅将新测试后移以保留旧预期断言，没有放宽产品。
`build/fireplace-native-il-20261006-103235-465/`20检查、
`build/native-lock-interact-20261006-103235-755/`31检查／9变异PASS。
均nativeUnityExecution=false。
BuildOnly未部署，产品B3C8AEFDA5B4D17159DCD0849D13F55DF687E5B3A9622E1DAD260323F722D210；
`build/real-play-20261006-103235-490/` COMPILE_ONLY、launched=0，
fixture7EA249B066B7F9E8A806D8E08AC1C9E25DB26F93E0976A3F948FE4A39352A4F4。
同批包含尚未实际验证的正常锁发布，不因本次离线绿色新增关闭。
