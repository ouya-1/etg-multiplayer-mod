# Boss 全生命周期表现探索（2026-10-16）

这是独立探索快照，不是新的实时项目状态入口。只读产品与反编译源码，新增文档/Issue；没有构建、测试、游戏启动、部署或工作者操作。

开工基线：`2aa26be2ecbd14bd03a6a836fce863e79f4f70a8`；导出时 HEAD：`5e1635dcd2bd88708ddbaf55898b342dcf22bb6c`。当前产品 g137/protocol132 的候选身份仅引用现有状态文档，本轮未加载或重新验收该 DLL。

本批 45 个票项、58 个形态/路线选择器、1740 个显式矩阵单元格；数量是探索目录，不是完成率或全游戏分母。

[结构化目录](boss-presentation-discovery-20261016.json)；[引用行号/SHA256及检查回执](boss-presentation-discovery-20261016-identity.json)；[Issue 回读](boss-presentation-discovery-20261016-issues.json)。

## 阅读方式

单元格 `适用性/实现 通道`：A=所引原生分支适用，C=条件适用/资源待核，U=未确定，N=有理由的不适用；
P=已有相关实现但本格未完整验收，U=尚未确认完整接线，R=仅路线/房间/结算相关，N=无独立实现要求。
通道 ID 见本票“相关实现”。有通道不等于该生产者已经接入；根身体之外的独立对象不能由身体快照代证。
每格继承下面的证据分层，原生来源 N1-N5 与所在形态对应。

JSON 以 actor 默认项、base_case 和显式覆盖减少重复；本文件已展开每一形态的全部 5×6 格。entry_from 表示进入后续形态承接转阶段，不重播首次 Boss 卡。转阶段格记录该形态参与的转换；与入场引用同一事件不代表原生重复运行。matrix_base 用于不继承 Boss 演出的关联对象。

### 证据分层

| 源码 | 资源装配 | 离线 | 同机原生 | Steam | 异地四端 | 性能 |
| --- | --- | --- | --- | --- | --- | --- |
| 本轮人工核读；U 格仍未定 | 本轮未核运行时 Prefab/FSM/资源 | 本轮未跑；列出已有测试线索 | 本轮未跑，未取得本格完整当前回执 | 未跑 | 未跑 | 未测 |

不撤销旧有界接受，不把旧代表性回归自动提升为本格通过；本票不是已复现的统一缺陷报告。
原生源码是本机反编译文本，未提交其内容；字段默认值不是资源实值，目录不是全游戏穷举。

## 关键边界

- 0x70 是 Boss 状态/入场表现，不是整个 Boss 演出快照；0xAD 是有限白名单，0xAC 仅 Bashellisk 节段。
- 0xAF 流式死亡绑定普通 DraGunDeathController + DragunCracktonMap，不能推广到高级枪龙或全部 Boss。
- 编排音频只捕获四种动画 callsite，不是任意 PostEvent；脚本直发、专曲和循环停止须按来源核对。
- Punchout 与邪教徒决斗不是 AIActor Boss；过去目的地支持与 END_TIMES Ark 团队结算替代要分开记录。
- 旧王、Phantom Blockner、Shadow Magician、Ser Manuel 的部分身份/FSM 尚缺资源证明，明确保留，不拿相似 Boss 代证。
- 不修改另一会话正在维护的 PROJECT_STATUS、NEXT_GOAL、弹幕台账和测试；导航通过本文件及 #13/#14 的探索评论提供。

## Issue 索引

| 条目 | 路线 | 选择器数 | Issue |
| --- | --- | --- | --- |
| `bullet-king` 子弹王 Bullet King：王座、侍从与死亡灯光 | 普通一层 | 1 | [#77](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/77) |
| `old-king` 旧王 Old King：独立资源绑定及整场表现 | 隐藏路线 Abbey | 1 | [#78](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/78) |
| `trigger-twins` 扳机双子 Trigger Twins：双体、两种单存活者与狂暴 | 普通一层 | 3 | [#79](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/79) |
| `gatling-gull` 加特林鸥 Gatling Gull：入场羽毛、落地与群鸦退场 | 普通一层；场地/障碍房型配置另核 | 1 | [#80](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/80) |
| `blobulord` 水滴王 Blobulord：入场粒子与死亡缩小/爬行体 | 隐藏路线 Oubliette | 1 | [#81](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/81) |
| `beholster` 枪弹魔眼 Beholster：六触手、眼睛、充能与停光束 | 普通二层 | 1 | [#82](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/82) |
| `glitch-beholsters` 故障宝箱双魔眼 Glitch Beholsters：双体与独立故障材质 | 隐藏 Glitch Chest / DoubleBeholsterRoom01 | 1 | [#83](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/83) |
| `gorgun` 蛇发女妖 Gorgun/Meduzi：水下爬行、石眼与石化碎裂 | 普通二层 | 1 | [#84](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/84) |
| `ammoconda` 弹药巨蛇 Ammoconda/Bashellisk：身体节段、吞食强化与逐节死亡 | 普通二层 | 2 | [#85](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/85) |
| `cannonbalrog` 加农巴尔罗格 Cannonbalrog：三类烟雾、黑房与眼睛 | 普通三层 | 1 | [#86](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/86) |
| `mine-flayer` 夺心魔 Mine Flayer：铃铛替身、倒计时与原生拖尾 | 普通三层 | 1 | [#87](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/87) |
| `treadnaught` 坦克 Treadnaught：炮塔、驾驶员、舱盖与排气 | 普通三层 | 1 | [#88](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/88) |
| `high-priest` 大祭司 High Priest：独立头部、项链与黑房状态 | 普通四层 | 1 | [#89](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/89) |
| `kill-pillars` 杀戮石柱 Kill Pillars：四体到最后 Kali 的级别与眼尾 | 普通四层 | 4 | [#90](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/90) |
| `wallmonger` 墙魔 Wallmonger：移动房墙、死亡眼睛/油与镜头 | 普通四层 | 1 | [#91](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/91) |
| `dragun` 枪龙 High Dragun：普通/濒死心脏形态与裂纹死亡 | 普通 Forge | 2 | [#92](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/92) |
| `advanced-dragun` 高级枪龙 Advanced Dragun：幼龙合体、金化换体与独立死亡 | 隐藏高级路线：幼龙/蛇参与普通枪龙战斗后的转换 | 2 | [#93](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/93) |
| `resourceful-rat` 资源丰富的鼠王 Resourceful Rat：对白、钻地及机甲房衔接 | 隐藏鼠王巢穴，一阶段 | 1 | [#94](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/94) |
| `metal-gear-rat` 鼠王机甲 Metal Gear Rat：环境灯、机甲部件与拳击接管 | 鼠王巢穴，二阶段 | 1 | [#95](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/95) |
| `rat-punchout` 鼠王拳击 Punchout：三阶段、胜败/逃走与专用 UI | 鼠王巢穴，非普通战斗的第三部分 | 3 | [#96](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/96) |
| `lich-one` 巫妖 Lich 一阶段：入场、战败与二阶段房间转移 | Bullet Hell 普通终点，一阶段 | 1 | [#97](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/97) |
| `megalich` 巨巫妖 Megalich 二阶段：复合身体、阶段音乐与下坠 | Bullet Hell，二阶段 | 1 | [#98](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/98) |
| `infinilich` 终极巫妖 Infinilich 三阶段：死亡时钟准星与结局 | Bullet Hell，三阶段 | 1 | [#99](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/99) |
| `double-lich` 枪手过去双巫妖：普通体/宇宙黑化体与独立结局 | Gunslinger 特殊路线，tt_bullethell | 1 | [#100](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/100) |
| `door-lord` 门之王 Door Lord：真实门替换、入场与光束 | 隐藏替代 Boss，实际可替代楼层/房型由资源表确认 | 1 | [#101](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/101) |
| `rng-agunim` R&G 阿古尼姆 Agunim/Helicopter：旋翼、坠机与音量状态 | 隐藏 R&G Department | 1 | [#102](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/102) |
| `blockner` 布洛克纳 Blockner：骑士随从与复仇战 | 教程复仇关联小 Boss | 1 | [#103](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/103) |
| `phantom-blockner` 幽灵布洛克纳 Phantom Blockner：小 Boss 资源身份与幽灵表现 | 隐藏/随机小 Boss | 1 | [#104](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/104) |
| `fuselier` 炸弹人 Fuselier：浮动身体、机器人与火焰 | 随机关联小 Boss | 1 | [#105](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/105) |
| `shadow-magician` 暗影魔术师 Shadow Magician：PhantomAgunim 绑定与蓄力特效 | 隐藏/随机小 Boss | 1 | [#106](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/106) |
| `ser-manuel` 曼努埃尔爵士 Ser Manuel：教程 Boss 与对话/落败 FSM | 教程 tt_tutorial | 1 | [#107](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/107) |
| `pilot-past` 飞行员过去 H.M. Absolution：巨舰、侧炮/小舰与逃离 | Pilot Past，fs_pilot | 1 | [#108](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/108) |
| `marine-past` 陆战队员过去 Interdimensional Horror：传送门、地面与实验室收尾 | Marine Past，fs_soldier | 1 | [#109](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/109) |
| `hunter-past` 猎人过去 Dr. Wolf 与怪物：双角色、增益/护盾及解救 | Hunter Past，fs_guide | 2 | [#110](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/110) |
| `convict-past` 罪犯过去 Black Stache：增援、车灯/排气与驾车结局 | Convict Past，fs_convict | 1 | [#111](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/111) |
| `robot-past` 机器人过去 Last Human：火炬、终结者 UI 与机器人关闭 | Robot Past，fs_robot | 1 | [#112](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/112) |
| `bullet-agunim` 子弹过去 Agunim：悬浮战、落败与王座房过渡 | Bullet Past，fs_bullet 前段 Boss | 1 | [#113](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/113) |
| `bullet-cannon` 子弹过去 Cannon/Gunon：落坑、战斗死亡与像素结局 | Bullet Past，fs_bullet 最终 Boss | 1 | [#114](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/114) |
| `cultist-past` 邪教徒过去：双玩家决斗、两种胜者与结局输入 | Coop Cultist Past，fs_coop | 2 | [#115](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/115) |
| `jammed-boss-overlay` Boss 黑化变体：合法强制/禁止状态、材质与附属效果 | 横切变体，只施加到原生允许的具名 Boss | 1 | [#116](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/116) |
| `challenge-pillars` 挑战石柱变体：棋盘 Goop 与四阶段主体表现 | Challenge BossStatuesChallengeModifier | 1 | [#117](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/117) |
| `challenge-wallmonger` 挑战墙魔变体：墙上双狙击手与长瞄准线 | Challenge DemonWallChallengeModifier | 1 | [#118](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/118) |
| `challenge-high-priest` 挑战大祭司变体：黑房退出生蜡烛与 Goop 清理 | Challenge HighPriestChallengeModifier | 1 | [#119](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/119) |
| `challenge-dragun` 挑战枪龙 Rage：本地时标、武器节奏与表现相位 | Challenge DragunRageChallengeModifier | 1 | [#120](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/120) |
| `boss-rush-route` Boss Rush/超级 Boss Rush：路线变体与连续演出复原 | BOSSRUSH / SUPERBOSSRUSH | 2 | [#121](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/121) |

### 独立验收

- 以本票每个 variant_id 为独立选择器，测试状态目前均 planned_not_implemented；先绑定实际房间/Prefab/GUID、组件、动画、子对象、粒子材质与音频事件身份，不用相似 Boss 或自编近似演出替代。
- 按矩阵的适用格记录主机原生触发、网络生产、接收、客户端实际呈现和终止；同一时间基准比较动画相位、对象数/位置/显隐、粒子拖尾材质、灯光/屏幕、镜头/UI、事件音效及音乐起停。未确定格须补证或给出有依据的不适用理由。
- 用可重复的小场景直接触发入场、指定攻击/阶段切换、死亡与退场，不靠反复闯关等样本；针对该 Boss 真实的换体/多对象/场景接管路径做验证，不自动扩展到无限链式边界。
- 关闭本票至少需要绑定当前源码候选的独立原生双端观察和实际负载性能结果；只有源码、编译、离线替身、启动或缺样本不能关闭。Steam/异地四端仍逐层记录，由 #15 追踪，局部关闭不等于整体终验。
- 性能与表现正确性分别测量；保留正常碰撞、伤害、权限、粒子和特效，不用减弹/隐藏特效改善结果。已有弹幕实例票单独负责轨迹，本票不重复其关闭条件。
- 记录每轮输入/候选身份、进程终态、清理范围与前后占用。此轮临时测试输出 0B -> 0B、无删除，只保留探索文档和轻量身份/Issue 回读。

## 子弹王 Bullet King：王座、侍从与死亡灯光

条目：`bullet-king`。路线：普通一层。

资源绑定：BulletKingIntroDoer/DeathController 源码明确；具体 Prefab/侍从组件装配待资源核对。

已有 C/D 实现，不误报整只 Boss 未支持。Toadie 是另一个拥有者，帽子/权杖不能只看国王身体。

关联：#13、#14、#15、#30、#31、#32。这些是引用关系，不是给 #23/#25 新增阻塞依赖。

### bullet-king-normal / 普通子弹王

独立测试 ID：`boss-presentation/bullet-king-normal`；`planned_not_implemented`。

| 阶段 | 身体动画 | 附属对象 | 粒子/拖尾/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐 |
| --- | --- | --- | --- | --- | --- | --- |
| 入场 N1 | **A/P** `E+B+C` 王座/国王入场动画 | **A/P** `C+E` 侍从、帽子、权杖与王座子精灵 | **U/U** `C` 独立粒子、拖尾、材质未在此默认项确认 | **U/U** `R` 专属灯光、震屏、后处理未在此默认项确认 | **C/P** `B` GenericIntro 的卡片、锁输入、镜头与 HUD；具体绑定待核 | **C/P** `A+R` 通用入场/音乐与动画事件；脚本直发事件另核 |
| 战斗 N2 | **A/P** `E+B` AIActor 身体动作、姿态、显隐和生命值；不含任意附属驱动 | **A/P** `C+E` 侍从与国王分别活动；同一对象引用/归属待核 | **C/P** `P+C` 普通弹幕见既有三票；王座/附属材质另验 | **U/U** `R` 本 Boss 的独立灯光/屏幕效果待核 | **C/P** `B` Boss 血条；战斗中特殊缩放/锁镜头另核 | **C/P** `A+R` 动画事件/房间战斗音乐；专属脚本发声不自动覆盖 |
| 转阶段 N3 | **U/U** `E+B` 未确认独立形态转换；攻击内状态切换不自动称多阶段 Boss | **U/U** `C+E` 转阶段附属对象适用性待核 | **U/U** `C` 转阶段特效适用性待核 | **U/U** `R` 转阶段灯光/屏幕效果适用性待核 | **U/U** `B` 转阶段镜头/UI 适用性待核 | **U/U** `A+R` 转阶段音效/音乐适用性待核 |
| 死亡 N4 | **A/P** `D` 死亡动画与王座末态 | **A/P** `D+C` 王座分离、碎片与侍从末态 | **A/P** `D` 连续爆炸和碎屑 | **A/U** `D+R` 独立灯光随死亡变化，D 调用不等于时序同步 | **C/P** `B` Boss 血条退休；死亡专用镜头不由此证明 | **C/U** `A+R` HealthHaver 及脚本死亡音效/音乐；四音频 callsite 并非全局捕获 |
| 退场 N5 | **C/P** `E+D` 实体退休/尸体末态；不是所有原生退场动画已回放 | **A/U** `E+C` 侍从哭泣/受击愤怒及之后可再现的状态；不自动扩展到链式追杀验收 | **U/U** `D` 离体粒子/拖尾消散和材质恢复待核 | **U/U** `R` 环境、灯光、后处理复原待核 | **C/R** `B+R+F` 血条/房间出口有通道；具体退场镜头/UI 生命周期待核 | **C/P** `R+A` 清房音乐通知存在；遗留循环/专曲停止待核 |

原生来源按行关联到该行六格；U 格只有检索上下文，不因此变成已确认机制。
- N1：`decompiled/GenericIntroDoer.cs:532`；`decompiled/BulletKingIntroDoer.cs:12`；`decompiled/BulletKingToadieController.cs:30`
- N2：`decompiled/AIAnimator.cs:344`；`decompiled/HealthHaver.cs:385`；`decompiled/BulletKingToadieController.cs:54`
- N3：本条尚未确认原生来源；保持 U，不按 N/A 排除。
- N4：`decompiled/HealthHaver.cs:817`；`decompiled/HealthHaver.cs:1305`；`decompiled/BulletKingDeathController.cs:36`
- N5：`decompiled/HealthHaver.cs:1305`；`decompiled/BulletKingToadieController.cs:54`；`decompiled/BulletKingDeathController.cs:36`

### 相关实现

- `A` 编排音频事件：0xBF/0xC0 捕获/可靠投递/播放；仅挂 tk2d ProcessEvents、WarpClipToLocalTime、AIActor.HandleAnimationEvent、AudioAnimatorListener.HandleAnimationEvent 四处。不是全局 PostEvent 钩子，脚本直发和阶段音乐须另核；ACK 不等于实际发声。 来源：`src/EtgMultiplayerAuthoredAudioCapture.cs:75`；`src/EtgMultiplayerAuthoredAudioDelivery.cs:9`；`src/EtgMultiplayerAuthoredAudioPlayback.cs:1`
  已有测试线索（未运行）：`tests/AuthoredAudioCaptureTests.cs`、`tests/AuthoredAudioWorldRouteTests.cs`、`tests/AuthoredAudioPlaybackTests.cs`。

- `B` Boss 状态/集结：0x70/104B 的健康、显隐、颜色、高度、intro phase、Boss 卡/血条及入场镜头；0x75/0x76 集结。根位置属 E。客户端不执行原生 intro 生命周期，不能指望 SpecificIntro 自动补效果。 来源：`src/EtgMultiplayerBosses.cs:13`；`src/EtgMultiplayerBosses.cs:62`；`src/EtgMultiplayerBosses.cs:546`；`src/EtgMultiplayerBosses.cs:573`；`src/EtgMultiplayerBossAssembly.cs:13`；`src/EtgMultiplayerBossAssembly.cs:162`
  已有测试线索（未运行）：`tests/BossBarTests.cs`、`tests/BossIntroMinimapTests.cs`、`tests/BossAssemblyRuntimeTests.cs`、`tests/FourPlayerBossCasesScenario.cs`。

- `C` 白名单 Boss 子精灵：0xAD；BulletKingIntro、四个指定 GUID、DoorMimic、普通 DraGunIntro、HighPriest、TankTreader、Statue 条件白名单。采样子精灵位置/帧/显隐/颜色及有限材质，不是任意粒子/模型/灯光通道。 来源：`src/EtgMultiplayerBossChildren.cs:59`；`src/EtgMultiplayerBossChildren.cs:166`；`src/EtgMultiplayerBossChildren.cs:281`；`src/EtgMultiplayerBossChildren.cs:403`；`src/EtgMultiplayerBossChildrenWire.cs:8`
  已有测试线索（未运行）：`tests/BossChildrenCoverageTests.cs`、`tests/BossChildMaterialTests.cs`、`tests/BossChildrenWireTests.cs`。

- `D` 敌人死亡/手动死亡演出：0x1A/0xA4 终态与手动演出白名单：BulletKing、Blobulord、Helicopter、TankTreader、Bunker、Gunon、Meduzi、DemonWall、GiantPowderSkull、Infinilich。反射调用和 watchdog 不证明每段原生副作用可安全完整回放。 来源：`src/EtgMultiplayerDeathStreamWire.cs:22`；`src/EtgMultiplayerBossDeath.cs:32`；`src/EtgMultiplayerBossDeath.cs:110`
  已有测试线索（未运行）：`tests/BossCoopDeathTests.cs`、`tests/BossPresentationLifetimeTests.cs`。

- `E` 敌人身体/出生/退休：0x10 姿态/影子帧、0x13 出生、0x11 移除及副本武器/手/剪影显隐处理；只证明相关 AIActor 展示通道存在，不包含任意脚本、Unity Animation 骨架或独立 UI。 来源：`src/EtgMultiplayerMod.cs:57`；`src/EtgMultiplayerMod.cs:79`；`src/EtgMultiplayerMod.cs:83`；`src/EtgMultiplayerEnemyVisuals.cs:310`；`src/EtgMultiplayerEnemyVisuals.cs:338`
  已有测试线索（未运行）：`tests/BossRuntimeTests.cs`。

- `F` 路线/出口/团队结算：0x0B/0x0C 换层、出口门禁和团队结算；Past 场景有目的地支持，但 END_TIMES 的 Ark 被替换为团队胜利，不执行原生 Clockhair/Past 流程。路线可描述不代表 Past Boss 演出已支持。 来源：`src/EtgMultiplayerFloors.cs:12`；`src/EtgMultiplayerFloors.cs:49`；`src/EtgMultiplayerFloors.cs:109`；`src/EtgMultiplayerExits.cs:27`；`src/EtgMultiplayerTeamSettlement.cs:31`
  已有测试线索（未运行）：`tests/ArkSettlementTests.cs`、`tests/BossRushFloorTests.cs`、`tests/BossRushVictoryTests.cs`。

- `P` 弹幕/光束及既有专项：世界弹体、玩家弹体/网格、SkyRocket 等已有独立通道；具体轨迹与阵列由 #23 及现有实例票追踪。本矩阵只记录 Boss 表现关联，不据弹体存在推导周边演出通过。 来源：`src/EtgMultiplayerProjectiles.cs:548`；`src/EtgMultiplayerProjectiles.cs:1104`；`src/EtgMultiplayerPlayerShots.cs:315`；`src/EtgMultiplayerPlayerMeshes.cs:242`；`src/EtgMultiplayerRocketSync.cs:132`

- `R` 房间表现/灯光/音乐：0x74 房间状态与 0xB8 灯光快照；水面/黑房/清房和 RoomMusic 通知已有实现。它们不是所有 AdditionalBraveLight、Pixelator 后处理、震屏或 Boss 专曲的通用同步。 来源：`src/EtgMultiplayerRooms.cs:13`；`src/EtgMultiplayerRoomLighting.cs:19`；`src/EtgMultiplayerRoomLightingWire.cs:8`；`src/EtgMultiplayerRoomDarkness.cs:7`；`src/EtgMultiplayerRoomMusic.cs:93`；`src/EtgMultiplayerRoomPresentation.cs:405`
  已有测试线索（未运行）：`tests/RoomDarknessTests.cs`、`tests/RoomLightingIntegrationTests.cs`。

## 旧王 Old King：独立资源绑定及整场表现

条目：`old-king`。路线：隐藏路线 Abbey。

资源绑定：具名路线范围明确；本轮尚未核得旧王实际 Prefab 到 BulletKing 系控制器/材质/动画的绑定。Hard 弹脚本名称不能作为此绑定证据。

单独保留旧王，不能拿普通子弹王样本替代；下表 C 为待绑定的相关实现，不是确认两者共用全部演出。

关联：#13、#14、#15。这些是引用关系，不是给 #23/#25 新增阻塞依赖。

### old-king-abbey / Abbey 旧王

独立测试 ID：`boss-presentation/old-king-abbey`；`planned_not_implemented`。

| 阶段 | 身体动画 | 附属对象 | 粒子/拖尾/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐 |
| --- | --- | --- | --- | --- | --- | --- |
| 入场 N1 | **C/P** `E+B` 实际绑定 Generic/SpecificIntro 后的根精灵、显隐、入场相位 | **C/U** `C+E` 王座/侍从候选链；旧王装配待核 | **U/U** `C` 独立粒子、拖尾、材质未在此默认项确认 | **U/U** `R` 专属灯光、震屏、后处理未在此默认项确认 | **C/P** `B` GenericIntro 的卡片、锁输入、镜头与 HUD；具体绑定待核 | **C/P** `A+R` 通用入场/音乐与动画事件；脚本直发事件另核 |
| 战斗 N2 | **C/P** `E+B` 旧王 AIActor/GUID/动作集须绑定 | **U/U** `C+E` 武器/召唤物/独立拥有者的资源与生命周期待核 | **C/U** `J+C+P` 旧王配色/材质与其弹幕变体，不能只按 Hard 命名认定 | **U/U** `R` 本 Boss 的独立灯光/屏幕效果待核 | **C/P** `B` Boss 血条；战斗中特殊缩放/锁镜头另核 | **C/P** `A+R` 动画事件/房间战斗音乐；专属脚本发声不自动覆盖 |
| 转阶段 N3 | **U/U** `E+B` 未确认独立形态转换；攻击内状态切换不自动称多阶段 Boss | **U/U** `C+E` 转阶段附属对象适用性待核 | **U/U** `C` 转阶段特效适用性待核 | **U/U** `R` 转阶段灯光/屏幕效果适用性待核 | **U/U** `B` 转阶段镜头/UI 适用性待核 | **U/U** `A+R` 转阶段音效/音乐适用性待核 |
| 死亡 N4 | **C/U** `D` 须证明旧王实际死亡控制器是否进入白名单 | **U/U** `D+C` 碎片、死亡替身、附属对象退休待核 | **U/U** `D` 独立死亡粒子/材质待核 | **C/U** `D+R` 王座死亡灯光若装配则适用 | **C/P** `B` Boss 血条退休；死亡专用镜头不由此证明 | **C/U** `A+R` HealthHaver 及脚本死亡音效/音乐；四音频 callsite 并非全局捕获 |
| 退场 N5 | **C/P** `E+D` 实体退休/尸体末态；不是所有原生退场动画已回放 | **C/U** `E+C` 旧王侍从/遗留对象是否复用普通国王逻辑待核 | **U/U** `D` 离体粒子/拖尾消散和材质恢复待核 | **U/U** `R` 环境、灯光、后处理复原待核 | **C/R** `B+R+F` 血条/房间出口有通道；具体退场镜头/UI 生命周期待核 | **C/P** `R+A` 清房音乐通知存在；遗留循环/专曲停止待核 |

原生来源按行关联到该行六格；U 格只有检索上下文，不因此变成已确认机制。
- N1：`decompiled/GenericIntroDoer.cs:532`；`decompiled/BulletKingIntroDoer.cs:12`；`decompiled/BossManager.cs:1`
- N2：`decompiled/AIAnimator.cs:344`；`decompiled/HealthHaver.cs:385`；`decompiled/BulletKingToadieController.cs:54`
- N3：本条尚未确认原生来源；保持 U，不按 N/A 排除。
- N4：`decompiled/HealthHaver.cs:817`；`decompiled/HealthHaver.cs:1305`；`decompiled/BulletKingDeathController.cs:36`
- N5：`decompiled/HealthHaver.cs:1305`；`decompiled/BulletKingToadieController.cs:54`

### 相关实现

- `A` 编排音频事件：0xBF/0xC0 捕获/可靠投递/播放；仅挂 tk2d ProcessEvents、WarpClipToLocalTime、AIActor.HandleAnimationEvent、AudioAnimatorListener.HandleAnimationEvent 四处。不是全局 PostEvent 钩子，脚本直发和阶段音乐须另核；ACK 不等于实际发声。 来源：`src/EtgMultiplayerAuthoredAudioCapture.cs:75`；`src/EtgMultiplayerAuthoredAudioDelivery.cs:9`；`src/EtgMultiplayerAuthoredAudioPlayback.cs:1`
  已有测试线索（未运行）：`tests/AuthoredAudioCaptureTests.cs`、`tests/AuthoredAudioWorldRouteTests.cs`、`tests/AuthoredAudioPlaybackTests.cs`。

- `B` Boss 状态/集结：0x70/104B 的健康、显隐、颜色、高度、intro phase、Boss 卡/血条及入场镜头；0x75/0x76 集结。根位置属 E。客户端不执行原生 intro 生命周期，不能指望 SpecificIntro 自动补效果。 来源：`src/EtgMultiplayerBosses.cs:13`；`src/EtgMultiplayerBosses.cs:62`；`src/EtgMultiplayerBosses.cs:546`；`src/EtgMultiplayerBosses.cs:573`；`src/EtgMultiplayerBossAssembly.cs:13`；`src/EtgMultiplayerBossAssembly.cs:162`
  已有测试线索（未运行）：`tests/BossBarTests.cs`、`tests/BossIntroMinimapTests.cs`、`tests/BossAssemblyRuntimeTests.cs`、`tests/FourPlayerBossCasesScenario.cs`。

- `C` 白名单 Boss 子精灵：0xAD；BulletKingIntro、四个指定 GUID、DoorMimic、普通 DraGunIntro、HighPriest、TankTreader、Statue 条件白名单。采样子精灵位置/帧/显隐/颜色及有限材质，不是任意粒子/模型/灯光通道。 来源：`src/EtgMultiplayerBossChildren.cs:59`；`src/EtgMultiplayerBossChildren.cs:166`；`src/EtgMultiplayerBossChildren.cs:281`；`src/EtgMultiplayerBossChildren.cs:403`；`src/EtgMultiplayerBossChildrenWire.cs:8`
  已有测试线索（未运行）：`tests/BossChildrenCoverageTests.cs`、`tests/BossChildMaterialTests.cs`、`tests/BossChildrenWireTests.cs`。

- `D` 敌人死亡/手动死亡演出：0x1A/0xA4 终态与手动演出白名单：BulletKing、Blobulord、Helicopter、TankTreader、Bunker、Gunon、Meduzi、DemonWall、GiantPowderSkull、Infinilich。反射调用和 watchdog 不证明每段原生副作用可安全完整回放。 来源：`src/EtgMultiplayerDeathStreamWire.cs:22`；`src/EtgMultiplayerBossDeath.cs:32`；`src/EtgMultiplayerBossDeath.cs:110`
  已有测试线索（未运行）：`tests/BossCoopDeathTests.cs`、`tests/BossPresentationLifetimeTests.cs`。

- `E` 敌人身体/出生/退休：0x10 姿态/影子帧、0x13 出生、0x11 移除及副本武器/手/剪影显隐处理；只证明相关 AIActor 展示通道存在，不包含任意脚本、Unity Animation 骨架或独立 UI。 来源：`src/EtgMultiplayerMod.cs:57`；`src/EtgMultiplayerMod.cs:79`；`src/EtgMultiplayerMod.cs:83`；`src/EtgMultiplayerEnemyVisuals.cs:310`；`src/EtgMultiplayerEnemyVisuals.cs:338`
  已有测试线索（未运行）：`tests/BossRuntimeTests.cs`。

- `F` 路线/出口/团队结算：0x0B/0x0C 换层、出口门禁和团队结算；Past 场景有目的地支持，但 END_TIMES 的 Ark 被替换为团队胜利，不执行原生 Clockhair/Past 流程。路线可描述不代表 Past Boss 演出已支持。 来源：`src/EtgMultiplayerFloors.cs:12`；`src/EtgMultiplayerFloors.cs:49`；`src/EtgMultiplayerFloors.cs:109`；`src/EtgMultiplayerExits.cs:27`；`src/EtgMultiplayerTeamSettlement.cs:31`
  已有测试线索（未运行）：`tests/ArkSettlementTests.cs`、`tests/BossRushFloorTests.cs`、`tests/BossRushVictoryTests.cs`。

- `J` 黑化/Jammed：已有黑化分配/状态协议及强制/禁止状态、表现处理；双巫妖 CosmicTex 等额外材质不因黑化状态同步而自动覆盖。 来源：`src/EtgMultiplayerJammed.cs:17`；`src/EtgMultiplayerJammed.cs:220`；`src/EtgMultiplayerJammed.cs:394`；`src/EtgMultiplayerJammed.cs:440`
  已有测试线索（未运行）：`tests/JammedVisualTests.cs`、`tests/FourPlayerJammedScenario.cs`。

- `P` 弹幕/光束及既有专项：世界弹体、玩家弹体/网格、SkyRocket 等已有独立通道；具体轨迹与阵列由 #23 及现有实例票追踪。本矩阵只记录 Boss 表现关联，不据弹体存在推导周边演出通过。 来源：`src/EtgMultiplayerProjectiles.cs:548`；`src/EtgMultiplayerProjectiles.cs:1104`；`src/EtgMultiplayerPlayerShots.cs:315`；`src/EtgMultiplayerPlayerMeshes.cs:242`；`src/EtgMultiplayerRocketSync.cs:132`

- `R` 房间表现/灯光/音乐：0x74 房间状态与 0xB8 灯光快照；水面/黑房/清房和 RoomMusic 通知已有实现。它们不是所有 AdditionalBraveLight、Pixelator 后处理、震屏或 Boss 专曲的通用同步。 来源：`src/EtgMultiplayerRooms.cs:13`；`src/EtgMultiplayerRoomLighting.cs:19`；`src/EtgMultiplayerRoomLightingWire.cs:8`；`src/EtgMultiplayerRoomDarkness.cs:7`；`src/EtgMultiplayerRoomMusic.cs:93`；`src/EtgMultiplayerRoomPresentation.cs:405`
  已有测试线索（未运行）：`tests/RoomDarknessTests.cs`、`tests/RoomLightingIntegrationTests.cs`。

## 扳机双子 Trigger Twins：双体、两种单存活者与狂暴

条目：`trigger-twins`。路线：普通一层。

资源绑定：BulletBrosIntroDoer、BroController 与 BulletBroDeathController；两具 AIActor 必须独立身份。

两种存活者分别选择和出结果。单体死亡不能提前清掉另一体血条/演出；不新增与当前弹幕无关的无限故障组合。

关联：#13、#14、#15。这些是引用关系，不是给 #23/#25 新增阻塞依赖。

### twins-pair / Smiley + Shades 双体

独立测试 ID：`boss-presentation/twins-pair`；`planned_not_implemented`。

| 阶段 | 身体动画 | 附属对象 | 粒子/拖尾/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐 |
| --- | --- | --- | --- | --- | --- | --- |
| 入场 N1 | **C/P** `E+B` 实际绑定 Generic/SpecificIntro 后的根精灵、显隐、入场相位 | **A/P** `B+E` 双枪/手与 intro shadow dummy，显隐原因表需正确清理 | **U/U** `C` 独立粒子、拖尾、材质未在此默认项确认 | **U/U** `R` 专属灯光、震屏、后处理未在此默认项确认 | **C/P** `B` GenericIntro 的卡片、锁输入、镜头与 HUD；具体绑定待核 | **C/P** `A+R` 通用入场/音乐与动画事件；脚本直发事件另核 |
| 战斗 N2 | **A/P** `E+B` 双体各自动画/枪姿与血条，不按 GUID 合并实例 | **U/U** `C+E` 武器/召唤物/独立拥有者的资源与生命周期待核 | **U/U** `P+C` 弹体可见不等于非弹体特效完整 | **U/U** `R` 本 Boss 的独立灯光/屏幕效果待核 | **C/P** `B` Boss 血条；战斗中特殊缩放/锁镜头另核 | **C/P** `A+R` 动画事件/房间战斗音乐；专属脚本发声不自动覆盖 |
| 转阶段 N3 | **A/P** `E+B` 伙伴死亡后幸存者 Enrage 动画、回血与行动变化 | **A/P** `E` 死亡兄弟退休，幸存者保留自己的枪/手 | **A/U** `J+C` 狂暴染色和 VFX 不是普通黑化状态 | **U/U** `R` 转阶段灯光/屏幕效果适用性待核 | **A/P** `B` 两条血条到单条；不是重新播放整套入场卡 | **C/U** `A+R` 狂暴动作音频事件与专属事件需绑定 |
| 死亡 N4 | **A/P** `D+E` 两体各自死亡/尸体；该类不在手动演出白名单 | **U/U** `D+C` 碎片、死亡替身、附属对象退休待核 | **U/U** `D` 独立死亡粒子/材质待核 | **U/U** `R` 死亡灯光/震屏/淡出不能套用枪龙 DV | **C/P** `B` Boss 血条退休；死亡专用镜头不由此证明 | **C/U** `A+R` HealthHaver 及脚本死亡音效/音乐；四音频 callsite 并非全局捕获 |
| 退场 N5 | **C/P** `E+D` 实体退休/尸体末态；不是所有原生退场动画已回放 | **U/U** `C+E` 遗留对象、奖励关联物及其回收待核 | **U/U** `D` 离体粒子/拖尾消散和材质恢复待核 | **U/U** `R` 环境、灯光、后处理复原待核 | **A/P** `B+R` 仅最后一体死亡后的房间/血条终态 | **C/P** `R+A` 清房音乐通知存在；遗留循环/专曲停止待核 |

原生来源按行关联到该行六格；U 格只有检索上下文，不因此变成已确认机制。
- N1：`decompiled/GenericIntroDoer.cs:532`；`decompiled/BulletBrosIntroDoer.cs:86`
- N2：`decompiled/AIAnimator.cs:344`；`decompiled/HealthHaver.cs:385`；`decompiled/BroController.cs:78`
- N3：`decompiled/BroController.cs:120`；`decompiled/BulletBroDeathController.cs:5`
- N4：`decompiled/HealthHaver.cs:817`；`decompiled/HealthHaver.cs:1305`；`decompiled/BulletBroDeathController.cs:5`
- N5：`decompiled/HealthHaver.cs:1305`；`decompiled/BulletBroDeathController.cs:5`

### twins-smiley-enraged / Smiley 单存活狂暴

独立测试 ID：`boss-presentation/twins-smiley-enraged`；`planned_not_implemented`。

| 阶段 | 身体动画 | 附属对象 | 粒子/拖尾/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐 |
| --- | --- | --- | --- | --- | --- | --- |
| 入场 N1 | **A/P** `E+B` 进入该形态，承接转阶段：伙伴死亡后幸存者 Enrage 动画、回血与行动变化 | **A/P** `E` 死亡兄弟退休，幸存者保留自己的枪/手 | **A/U** `J+C` 狂暴染色和 VFX 不是普通黑化状态 | **U/U** `R` 转阶段灯光/屏幕效果适用性待核 | **A/P** `B` 两条血条到单条；不是重新播放整套入场卡 | **C/U** `A+R` 狂暴动作音频事件与专属事件需绑定 |
| 战斗 N2 | **A/P** `E+B` 双体各自动画/枪姿与血条，不按 GUID 合并实例 | **U/U** `C+E` 武器/召唤物/独立拥有者的资源与生命周期待核 | **U/U** `P+C` 弹体可见不等于非弹体特效完整 | **U/U** `R` 本 Boss 的独立灯光/屏幕效果待核 | **C/P** `B` Boss 血条；战斗中特殊缩放/锁镜头另核 | **C/P** `A+R` 动画事件/房间战斗音乐；专属脚本发声不自动覆盖 |
| 转阶段 N3 | **A/P** `E+B` 伙伴死亡后幸存者 Enrage 动画、回血与行动变化 | **A/P** `E` 死亡兄弟退休，幸存者保留自己的枪/手 | **A/U** `J+C` 狂暴染色和 VFX 不是普通黑化状态 | **U/U** `R` 转阶段灯光/屏幕效果适用性待核 | **A/P** `B` 两条血条到单条；不是重新播放整套入场卡 | **C/U** `A+R` 狂暴动作音频事件与专属事件需绑定 |
| 死亡 N4 | **A/P** `D+E` 两体各自死亡/尸体；该类不在手动演出白名单 | **U/U** `D+C` 碎片、死亡替身、附属对象退休待核 | **U/U** `D` 独立死亡粒子/材质待核 | **U/U** `R` 死亡灯光/震屏/淡出不能套用枪龙 DV | **C/P** `B` Boss 血条退休；死亡专用镜头不由此证明 | **C/U** `A+R` HealthHaver 及脚本死亡音效/音乐；四音频 callsite 并非全局捕获 |
| 退场 N5 | **C/P** `E+D` 实体退休/尸体末态；不是所有原生退场动画已回放 | **U/U** `C+E` 遗留对象、奖励关联物及其回收待核 | **U/U** `D` 离体粒子/拖尾消散和材质恢复待核 | **U/U** `R` 环境、灯光、后处理复原待核 | **A/P** `B+R` 仅最后一体死亡后的房间/血条终态 | **C/P** `R+A` 清房音乐通知存在；遗留循环/专曲停止待核 |

原生来源按行关联到该行六格；U 格只有检索上下文，不因此变成已确认机制。
- N1：`decompiled/BroController.cs:120`；`decompiled/BulletBroDeathController.cs:5`
- N2：`decompiled/AIAnimator.cs:344`；`decompiled/HealthHaver.cs:385`；`decompiled/BroController.cs:78`
- N3：`decompiled/BroController.cs:120`；`decompiled/BulletBroDeathController.cs:5`
- N4：`decompiled/HealthHaver.cs:817`；`decompiled/HealthHaver.cs:1305`；`decompiled/BulletBroDeathController.cs:5`
- N5：`decompiled/HealthHaver.cs:1305`；`decompiled/BulletBroDeathController.cs:5`

### twins-shades-enraged / Shades 单存活狂暴

独立测试 ID：`boss-presentation/twins-shades-enraged`；`planned_not_implemented`。

| 阶段 | 身体动画 | 附属对象 | 粒子/拖尾/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐 |
| --- | --- | --- | --- | --- | --- | --- |
| 入场 N1 | **A/P** `E+B` 进入该形态，承接转阶段：伙伴死亡后幸存者 Enrage 动画、回血与行动变化 | **A/P** `E` 死亡兄弟退休，幸存者保留自己的枪/手 | **A/U** `J+C` 狂暴染色和 VFX 不是普通黑化状态 | **U/U** `R` 转阶段灯光/屏幕效果适用性待核 | **A/P** `B` 两条血条到单条；不是重新播放整套入场卡 | **C/U** `A+R` 狂暴动作音频事件与专属事件需绑定 |
| 战斗 N2 | **A/P** `E+B` 双体各自动画/枪姿与血条，不按 GUID 合并实例 | **U/U** `C+E` 武器/召唤物/独立拥有者的资源与生命周期待核 | **U/U** `P+C` 弹体可见不等于非弹体特效完整 | **U/U** `R` 本 Boss 的独立灯光/屏幕效果待核 | **C/P** `B` Boss 血条；战斗中特殊缩放/锁镜头另核 | **C/P** `A+R` 动画事件/房间战斗音乐；专属脚本发声不自动覆盖 |
| 转阶段 N3 | **A/P** `E+B` 伙伴死亡后幸存者 Enrage 动画、回血与行动变化 | **A/P** `E` 死亡兄弟退休，幸存者保留自己的枪/手 | **A/U** `J+C` 狂暴染色和 VFX 不是普通黑化状态 | **U/U** `R` 转阶段灯光/屏幕效果适用性待核 | **A/P** `B` 两条血条到单条；不是重新播放整套入场卡 | **C/U** `A+R` 狂暴动作音频事件与专属事件需绑定 |
| 死亡 N4 | **A/P** `D+E` 两体各自死亡/尸体；该类不在手动演出白名单 | **U/U** `D+C` 碎片、死亡替身、附属对象退休待核 | **U/U** `D` 独立死亡粒子/材质待核 | **U/U** `R` 死亡灯光/震屏/淡出不能套用枪龙 DV | **C/P** `B` Boss 血条退休；死亡专用镜头不由此证明 | **C/U** `A+R` HealthHaver 及脚本死亡音效/音乐；四音频 callsite 并非全局捕获 |
| 退场 N5 | **C/P** `E+D` 实体退休/尸体末态；不是所有原生退场动画已回放 | **U/U** `C+E` 遗留对象、奖励关联物及其回收待核 | **U/U** `D` 离体粒子/拖尾消散和材质恢复待核 | **U/U** `R` 环境、灯光、后处理复原待核 | **A/P** `B+R` 仅最后一体死亡后的房间/血条终态 | **C/P** `R+A` 清房音乐通知存在；遗留循环/专曲停止待核 |

原生来源按行关联到该行六格；U 格只有检索上下文，不因此变成已确认机制。
- N1：`decompiled/BroController.cs:120`；`decompiled/BulletBroDeathController.cs:5`
- N2：`decompiled/AIAnimator.cs:344`；`decompiled/HealthHaver.cs:385`；`decompiled/BroController.cs:78`
- N3：`decompiled/BroController.cs:120`；`decompiled/BulletBroDeathController.cs:5`
- N4：`decompiled/HealthHaver.cs:817`；`decompiled/HealthHaver.cs:1305`；`decompiled/BulletBroDeathController.cs:5`
- N5：`decompiled/HealthHaver.cs:1305`；`decompiled/BulletBroDeathController.cs:5`

### 相关实现

- `A` 编排音频事件：0xBF/0xC0 捕获/可靠投递/播放；仅挂 tk2d ProcessEvents、WarpClipToLocalTime、AIActor.HandleAnimationEvent、AudioAnimatorListener.HandleAnimationEvent 四处。不是全局 PostEvent 钩子，脚本直发和阶段音乐须另核；ACK 不等于实际发声。 来源：`src/EtgMultiplayerAuthoredAudioCapture.cs:75`；`src/EtgMultiplayerAuthoredAudioDelivery.cs:9`；`src/EtgMultiplayerAuthoredAudioPlayback.cs:1`
  已有测试线索（未运行）：`tests/AuthoredAudioCaptureTests.cs`、`tests/AuthoredAudioWorldRouteTests.cs`、`tests/AuthoredAudioPlaybackTests.cs`。

- `B` Boss 状态/集结：0x70/104B 的健康、显隐、颜色、高度、intro phase、Boss 卡/血条及入场镜头；0x75/0x76 集结。根位置属 E。客户端不执行原生 intro 生命周期，不能指望 SpecificIntro 自动补效果。 来源：`src/EtgMultiplayerBosses.cs:13`；`src/EtgMultiplayerBosses.cs:62`；`src/EtgMultiplayerBosses.cs:546`；`src/EtgMultiplayerBosses.cs:573`；`src/EtgMultiplayerBossAssembly.cs:13`；`src/EtgMultiplayerBossAssembly.cs:162`
  已有测试线索（未运行）：`tests/BossBarTests.cs`、`tests/BossIntroMinimapTests.cs`、`tests/BossAssemblyRuntimeTests.cs`、`tests/FourPlayerBossCasesScenario.cs`。

- `C` 白名单 Boss 子精灵：0xAD；BulletKingIntro、四个指定 GUID、DoorMimic、普通 DraGunIntro、HighPriest、TankTreader、Statue 条件白名单。采样子精灵位置/帧/显隐/颜色及有限材质，不是任意粒子/模型/灯光通道。 来源：`src/EtgMultiplayerBossChildren.cs:59`；`src/EtgMultiplayerBossChildren.cs:166`；`src/EtgMultiplayerBossChildren.cs:281`；`src/EtgMultiplayerBossChildren.cs:403`；`src/EtgMultiplayerBossChildrenWire.cs:8`
  已有测试线索（未运行）：`tests/BossChildrenCoverageTests.cs`、`tests/BossChildMaterialTests.cs`、`tests/BossChildrenWireTests.cs`。

- `D` 敌人死亡/手动死亡演出：0x1A/0xA4 终态与手动演出白名单：BulletKing、Blobulord、Helicopter、TankTreader、Bunker、Gunon、Meduzi、DemonWall、GiantPowderSkull、Infinilich。反射调用和 watchdog 不证明每段原生副作用可安全完整回放。 来源：`src/EtgMultiplayerDeathStreamWire.cs:22`；`src/EtgMultiplayerBossDeath.cs:32`；`src/EtgMultiplayerBossDeath.cs:110`
  已有测试线索（未运行）：`tests/BossCoopDeathTests.cs`、`tests/BossPresentationLifetimeTests.cs`。

- `E` 敌人身体/出生/退休：0x10 姿态/影子帧、0x13 出生、0x11 移除及副本武器/手/剪影显隐处理；只证明相关 AIActor 展示通道存在，不包含任意脚本、Unity Animation 骨架或独立 UI。 来源：`src/EtgMultiplayerMod.cs:57`；`src/EtgMultiplayerMod.cs:79`；`src/EtgMultiplayerMod.cs:83`；`src/EtgMultiplayerEnemyVisuals.cs:310`；`src/EtgMultiplayerEnemyVisuals.cs:338`
  已有测试线索（未运行）：`tests/BossRuntimeTests.cs`。

- `J` 黑化/Jammed：已有黑化分配/状态协议及强制/禁止状态、表现处理；双巫妖 CosmicTex 等额外材质不因黑化状态同步而自动覆盖。 来源：`src/EtgMultiplayerJammed.cs:17`；`src/EtgMultiplayerJammed.cs:220`；`src/EtgMultiplayerJammed.cs:394`；`src/EtgMultiplayerJammed.cs:440`
  已有测试线索（未运行）：`tests/JammedVisualTests.cs`、`tests/FourPlayerJammedScenario.cs`。

- `P` 弹幕/光束及既有专项：世界弹体、玩家弹体/网格、SkyRocket 等已有独立通道；具体轨迹与阵列由 #23 及现有实例票追踪。本矩阵只记录 Boss 表现关联，不据弹体存在推导周边演出通过。 来源：`src/EtgMultiplayerProjectiles.cs:548`；`src/EtgMultiplayerProjectiles.cs:1104`；`src/EtgMultiplayerPlayerShots.cs:315`；`src/EtgMultiplayerPlayerMeshes.cs:242`；`src/EtgMultiplayerRocketSync.cs:132`

- `R` 房间表现/灯光/音乐：0x74 房间状态与 0xB8 灯光快照；水面/黑房/清房和 RoomMusic 通知已有实现。它们不是所有 AdditionalBraveLight、Pixelator 后处理、震屏或 Boss 专曲的通用同步。 来源：`src/EtgMultiplayerRooms.cs:13`；`src/EtgMultiplayerRoomLighting.cs:19`；`src/EtgMultiplayerRoomLightingWire.cs:8`；`src/EtgMultiplayerRoomDarkness.cs:7`；`src/EtgMultiplayerRoomMusic.cs:93`；`src/EtgMultiplayerRoomPresentation.cs:405`
  已有测试线索（未运行）：`tests/RoomDarknessTests.cs`、`tests/RoomLightingIntegrationTests.cs`。

## 加特林鸥 Gatling Gull：入场羽毛、落地与群鸦退场

条目：`gatling-gull`。路线：普通一层；场地/障碍房型配置另核。

资源绑定：GatlingGullIntroDoer 为独立 TimeInvariantMonoBehaviour，不等同 GenericIntroDoer。

GU 退场和 Bosses 入场羽毛已存在；不同房型不凭一次样本全算通过。

关联：#13、#14、#15、#57、#58。这些是引用关系，不是给 #23/#25 新增阻塞依赖。

### gull-normal / 普通 Gull

独立测试 ID：`boss-presentation/gull-normal`；`planned_not_implemented`。

| 阶段 | 身体动画 | 附属对象 | 粒子/拖尾/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐 |
| --- | --- | --- | --- | --- | --- | --- |
| 入场 N1 | **A/P** `B` 空中替身/落地/枪与阴影切换 | **A/P** `B` gullAnimator、枪、阴影独立绘制 | **A/P** `B` 羽毛、落地碎屑 | **A/U** `B+R` 落地震屏需真实画面证据 | **C/P** `B` GenericIntro 的卡片、锁输入、镜头与 HUD；具体绑定待核 | **A/U** `A+R` 脚本落地/羽毛等 PostEvent 与入场音乐 |
| 战斗 N2 | **A/P** `E+B` AIActor 身体动作、姿态、显隐和生命值；不含任意附属驱动 | **U/U** `C+E` 武器/召唤物/独立拥有者的资源与生命周期待核 | **C/P** `P` 枪口/火箭预警、升空落地；弹体/攻击另见 #57/#58 | **U/U** `R` 本 Boss 的独立灯光/屏幕效果待核 | **C/P** `B` Boss 血条；战斗中特殊缩放/锁镜头另核 | **C/P** `A+R` 动画事件/房间战斗音乐；专属脚本发声不自动覆盖 |
| 转阶段 N3 | **U/U** `E+B` 未确认独立形态转换；攻击内状态切换不自动称多阶段 Boss | **U/U** `C+E` 转阶段附属对象适用性待核 | **U/U** `C` 转阶段特效适用性待核 | **U/U** `R` 转阶段灯光/屏幕效果适用性待核 | **U/U** `B` 转阶段镜头/UI 适用性待核 | **U/U** `A+R` 转阶段音效/音乐适用性待核 |
| 死亡 N4 | **A/P** `D+GU` 死亡身体到退场替身 | **A/P** `GU` 群鸦/尸体对象独立生命周期 | **A/P** `GU` 退场羽毛与离体表现 | **U/U** `R` 死亡灯光/震屏/淡出不能套用枪龙 DV | **C/P** `B` Boss 血条退休；死亡专用镜头不由此证明 | **C/U** `A+R` HealthHaver 及脚本死亡音效/音乐；四音频 callsite 并非全局捕获 |
| 退场 N5 | **C/P** `E+D` 实体退休/尸体末态；不是所有原生退场动画已回放 | **A/P** `GU` 携走/离场对象回收 | **A/P** `GU` 羽毛/退场流结束 | **U/U** `R` 环境、灯光、后处理复原待核 | **C/R** `B+R+F` 血条/房间出口有通道；具体退场镜头/UI 生命周期待核 | **C/U** `GU+A+R` 退场音效与清房音乐收尾 |

原生来源按行关联到该行六格；U 格只有检索上下文，不因此变成已确认机制。
- N1：`decompiled/GenericIntroDoer.cs:532`；`decompiled/GatlingGullIntroDoer.cs:194`；`decompiled/GatlingGullIntroDoer.cs:524`
- N2：`decompiled/AIAnimator.cs:344`；`decompiled/HealthHaver.cs:385`；`decompiled/GatlingGullIntroDoer.cs:7`
- N3：本条尚未确认原生来源；保持 U，不按 N/A 排除。
- N4：`decompiled/HealthHaver.cs:817`；`decompiled/HealthHaver.cs:1305`；`decompiled/GatlingGullDeathController.cs:19`；`decompiled/GatlingGullCrowController.cs:22`
- N5：`decompiled/HealthHaver.cs:1305`；`decompiled/GatlingGullCrowController.cs:30`

### 相关实现

- `A` 编排音频事件：0xBF/0xC0 捕获/可靠投递/播放；仅挂 tk2d ProcessEvents、WarpClipToLocalTime、AIActor.HandleAnimationEvent、AudioAnimatorListener.HandleAnimationEvent 四处。不是全局 PostEvent 钩子，脚本直发和阶段音乐须另核；ACK 不等于实际发声。 来源：`src/EtgMultiplayerAuthoredAudioCapture.cs:75`；`src/EtgMultiplayerAuthoredAudioDelivery.cs:9`；`src/EtgMultiplayerAuthoredAudioPlayback.cs:1`
  已有测试线索（未运行）：`tests/AuthoredAudioCaptureTests.cs`、`tests/AuthoredAudioWorldRouteTests.cs`、`tests/AuthoredAudioPlaybackTests.cs`。

- `B` Boss 状态/集结：0x70/104B 的健康、显隐、颜色、高度、intro phase、Boss 卡/血条及入场镜头；0x75/0x76 集结。根位置属 E。客户端不执行原生 intro 生命周期，不能指望 SpecificIntro 自动补效果。 来源：`src/EtgMultiplayerBosses.cs:13`；`src/EtgMultiplayerBosses.cs:62`；`src/EtgMultiplayerBosses.cs:546`；`src/EtgMultiplayerBosses.cs:573`；`src/EtgMultiplayerBossAssembly.cs:13`；`src/EtgMultiplayerBossAssembly.cs:162`
  已有测试线索（未运行）：`tests/BossBarTests.cs`、`tests/BossIntroMinimapTests.cs`、`tests/BossAssemblyRuntimeTests.cs`、`tests/FourPlayerBossCasesScenario.cs`。

- `C` 白名单 Boss 子精灵：0xAD；BulletKingIntro、四个指定 GUID、DoorMimic、普通 DraGunIntro、HighPriest、TankTreader、Statue 条件白名单。采样子精灵位置/帧/显隐/颜色及有限材质，不是任意粒子/模型/灯光通道。 来源：`src/EtgMultiplayerBossChildren.cs:59`；`src/EtgMultiplayerBossChildren.cs:166`；`src/EtgMultiplayerBossChildren.cs:281`；`src/EtgMultiplayerBossChildren.cs:403`；`src/EtgMultiplayerBossChildrenWire.cs:8`
  已有测试线索（未运行）：`tests/BossChildrenCoverageTests.cs`、`tests/BossChildMaterialTests.cs`、`tests/BossChildrenWireTests.cs`。

- `D` 敌人死亡/手动死亡演出：0x1A/0xA4 终态与手动演出白名单：BulletKing、Blobulord、Helicopter、TankTreader、Bunker、Gunon、Meduzi、DemonWall、GiantPowderSkull、Infinilich。反射调用和 watchdog 不证明每段原生副作用可安全完整回放。 来源：`src/EtgMultiplayerDeathStreamWire.cs:22`；`src/EtgMultiplayerBossDeath.cs:32`；`src/EtgMultiplayerBossDeath.cs:110`
  已有测试线索（未运行）：`tests/BossCoopDeathTests.cs`、`tests/BossPresentationLifetimeTests.cs`。

- `E` 敌人身体/出生/退休：0x10 姿态/影子帧、0x13 出生、0x11 移除及副本武器/手/剪影显隐处理；只证明相关 AIActor 展示通道存在，不包含任意脚本、Unity Animation 骨架或独立 UI。 来源：`src/EtgMultiplayerMod.cs:57`；`src/EtgMultiplayerMod.cs:79`；`src/EtgMultiplayerMod.cs:83`；`src/EtgMultiplayerEnemyVisuals.cs:310`；`src/EtgMultiplayerEnemyVisuals.cs:338`
  已有测试线索（未运行）：`tests/BossRuntimeTests.cs`。

- `F` 路线/出口/团队结算：0x0B/0x0C 换层、出口门禁和团队结算；Past 场景有目的地支持，但 END_TIMES 的 Ark 被替换为团队胜利，不执行原生 Clockhair/Past 流程。路线可描述不代表 Past Boss 演出已支持。 来源：`src/EtgMultiplayerFloors.cs:12`；`src/EtgMultiplayerFloors.cs:49`；`src/EtgMultiplayerFloors.cs:109`；`src/EtgMultiplayerExits.cs:27`；`src/EtgMultiplayerTeamSettlement.cs:31`
  已有测试线索（未运行）：`tests/ArkSettlementTests.cs`、`tests/BossRushFloorTests.cs`、`tests/BossRushVictoryTests.cs`。

- `GU` Gull 退场：0xB7 独立退场流；入场羽毛另由 Bosses 的专用绘制处理。 来源：`src/EtgMultiplayerGullOutro.cs:1`；`src/EtgMultiplayerGullOutroWire.cs:9`；`src/EtgMultiplayerBosses.cs:534`
  已有测试线索（未运行）：`tests/GullOutroTests.cs`、`tests/GullOutroNativeIlTests.cs`。

- `P` 弹幕/光束及既有专项：世界弹体、玩家弹体/网格、SkyRocket 等已有独立通道；具体轨迹与阵列由 #23 及现有实例票追踪。本矩阵只记录 Boss 表现关联，不据弹体存在推导周边演出通过。 来源：`src/EtgMultiplayerProjectiles.cs:548`；`src/EtgMultiplayerProjectiles.cs:1104`；`src/EtgMultiplayerPlayerShots.cs:315`；`src/EtgMultiplayerPlayerMeshes.cs:242`；`src/EtgMultiplayerRocketSync.cs:132`

- `R` 房间表现/灯光/音乐：0x74 房间状态与 0xB8 灯光快照；水面/黑房/清房和 RoomMusic 通知已有实现。它们不是所有 AdditionalBraveLight、Pixelator 后处理、震屏或 Boss 专曲的通用同步。 来源：`src/EtgMultiplayerRooms.cs:13`；`src/EtgMultiplayerRoomLighting.cs:19`；`src/EtgMultiplayerRoomLightingWire.cs:8`；`src/EtgMultiplayerRoomDarkness.cs:7`；`src/EtgMultiplayerRoomMusic.cs:93`；`src/EtgMultiplayerRoomPresentation.cs:405`
  已有测试线索（未运行）：`tests/RoomDarknessTests.cs`、`tests/RoomLightingIntegrationTests.cs`。

## 水滴王 Blobulord：入场粒子与死亡缩小/爬行体

条目：`blobulord`。路线：隐藏路线 Oubliette。

资源绑定：BlobulordIntroDoer / BlobulordDeathController。

死亡生成 crawler 是关联对象，不应只把原 Boss 根删除作为表现完成。

关联：#13、#14、#15。这些是引用关系，不是给 #23/#25 新增阻塞依赖。

### blobulord-sewer / Oubliette 水滴王

独立测试 ID：`boss-presentation/blobulord-sewer`；`planned_not_implemented`。

| 阶段 | 身体动画 | 附属对象 | 粒子/拖尾/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐 |
| --- | --- | --- | --- | --- | --- | --- |
| 入场 N1 | **C/P** `E+B` 实际绑定 Generic/SpecificIntro 后的根精灵、显隐、入场相位 | **U/U** `C` 独立附属对象须按该 Prefab 核对，不能由根精灵推断 | **A/U** `B+C` 入场粒子随原生演出开启/收束 | **U/U** `R` 专属灯光、震屏、后处理未在此默认项确认 | **C/P** `B` GenericIntro 的卡片、锁输入、镜头与 HUD；具体绑定待核 | **C/P** `A+R` 通用入场/音乐与动画事件；脚本直发事件另核 |
| 战斗 N2 | **A/P** `E+B` AIActor 身体动作、姿态、显隐和生命值；不含任意附属驱动 | **U/U** `C+E` 武器/召唤物/独立拥有者的资源与生命周期待核 | **U/U** `P+C` 弹体可见不等于非弹体特效完整 | **U/U** `R` 本 Boss 的独立灯光/屏幕效果待核 | **C/P** `B` Boss 血条；战斗中特殊缩放/锁镜头另核 | **C/P** `A+R` 动画事件/房间战斗音乐；专属脚本发声不自动覆盖 |
| 转阶段 N3 | **U/U** `E+B` 未确认独立形态转换；攻击内状态切换不自动称多阶段 Boss | **U/U** `C+E` 转阶段附属对象适用性待核 | **U/U** `C` 转阶段特效适用性待核 | **U/U** `R` 转阶段灯光/屏幕效果适用性待核 | **U/U** `B` 转阶段镜头/UI 适用性待核 | **U/U** `A+R` 转阶段音效/音乐适用性待核 |
| 死亡 N4 | **A/P** `D` 死亡缩小/动画 | **A/U** `D+E` 死亡生成的 crawler 身份与运动 | **A/P** `D` 爆炸与缩小阶段特效 | **U/U** `R` 死亡灯光/震屏/淡出不能套用枪龙 DV | **C/P** `B` Boss 血条退休；死亡专用镜头不由此证明 | **C/U** `A+R` HealthHaver 及脚本死亡音效/音乐；四音频 callsite 并非全局捕获 |
| 退场 N5 | **C/P** `E+D` 实体退休/尸体末态；不是所有原生退场动画已回放 | **A/U** `D+E` 爬行体的独立末态/保留用途，不能随 Boss 墓碑漏掉 | **U/U** `D` 离体粒子/拖尾消散和材质恢复待核 | **U/U** `R` 环境、灯光、后处理复原待核 | **C/R** `B+R+F` 血条/房间出口有通道；具体退场镜头/UI 生命周期待核 | **C/P** `R+A` 清房音乐通知存在；遗留循环/专曲停止待核 |

原生来源按行关联到该行六格；U 格只有检索上下文，不因此变成已确认机制。
- N1：`decompiled/GenericIntroDoer.cs:532`；`decompiled/BlobulordIntroDoer.cs:59`
- N2：`decompiled/AIAnimator.cs:344`；`decompiled/HealthHaver.cs:385`
- N3：本条尚未确认原生来源；保持 U，不按 N/A 排除。
- N4：`decompiled/HealthHaver.cs:817`；`decompiled/HealthHaver.cs:1305`；`decompiled/BlobulordDeathController.cs:39`
- N5：`decompiled/HealthHaver.cs:1305`；`decompiled/BlobulordDeathController.cs:39`

### 相关实现

- `A` 编排音频事件：0xBF/0xC0 捕获/可靠投递/播放；仅挂 tk2d ProcessEvents、WarpClipToLocalTime、AIActor.HandleAnimationEvent、AudioAnimatorListener.HandleAnimationEvent 四处。不是全局 PostEvent 钩子，脚本直发和阶段音乐须另核；ACK 不等于实际发声。 来源：`src/EtgMultiplayerAuthoredAudioCapture.cs:75`；`src/EtgMultiplayerAuthoredAudioDelivery.cs:9`；`src/EtgMultiplayerAuthoredAudioPlayback.cs:1`
  已有测试线索（未运行）：`tests/AuthoredAudioCaptureTests.cs`、`tests/AuthoredAudioWorldRouteTests.cs`、`tests/AuthoredAudioPlaybackTests.cs`。

- `B` Boss 状态/集结：0x70/104B 的健康、显隐、颜色、高度、intro phase、Boss 卡/血条及入场镜头；0x75/0x76 集结。根位置属 E。客户端不执行原生 intro 生命周期，不能指望 SpecificIntro 自动补效果。 来源：`src/EtgMultiplayerBosses.cs:13`；`src/EtgMultiplayerBosses.cs:62`；`src/EtgMultiplayerBosses.cs:546`；`src/EtgMultiplayerBosses.cs:573`；`src/EtgMultiplayerBossAssembly.cs:13`；`src/EtgMultiplayerBossAssembly.cs:162`
  已有测试线索（未运行）：`tests/BossBarTests.cs`、`tests/BossIntroMinimapTests.cs`、`tests/BossAssemblyRuntimeTests.cs`、`tests/FourPlayerBossCasesScenario.cs`。

- `C` 白名单 Boss 子精灵：0xAD；BulletKingIntro、四个指定 GUID、DoorMimic、普通 DraGunIntro、HighPriest、TankTreader、Statue 条件白名单。采样子精灵位置/帧/显隐/颜色及有限材质，不是任意粒子/模型/灯光通道。 来源：`src/EtgMultiplayerBossChildren.cs:59`；`src/EtgMultiplayerBossChildren.cs:166`；`src/EtgMultiplayerBossChildren.cs:281`；`src/EtgMultiplayerBossChildren.cs:403`；`src/EtgMultiplayerBossChildrenWire.cs:8`
  已有测试线索（未运行）：`tests/BossChildrenCoverageTests.cs`、`tests/BossChildMaterialTests.cs`、`tests/BossChildrenWireTests.cs`。

- `D` 敌人死亡/手动死亡演出：0x1A/0xA4 终态与手动演出白名单：BulletKing、Blobulord、Helicopter、TankTreader、Bunker、Gunon、Meduzi、DemonWall、GiantPowderSkull、Infinilich。反射调用和 watchdog 不证明每段原生副作用可安全完整回放。 来源：`src/EtgMultiplayerDeathStreamWire.cs:22`；`src/EtgMultiplayerBossDeath.cs:32`；`src/EtgMultiplayerBossDeath.cs:110`
  已有测试线索（未运行）：`tests/BossCoopDeathTests.cs`、`tests/BossPresentationLifetimeTests.cs`。

- `E` 敌人身体/出生/退休：0x10 姿态/影子帧、0x13 出生、0x11 移除及副本武器/手/剪影显隐处理；只证明相关 AIActor 展示通道存在，不包含任意脚本、Unity Animation 骨架或独立 UI。 来源：`src/EtgMultiplayerMod.cs:57`；`src/EtgMultiplayerMod.cs:79`；`src/EtgMultiplayerMod.cs:83`；`src/EtgMultiplayerEnemyVisuals.cs:310`；`src/EtgMultiplayerEnemyVisuals.cs:338`
  已有测试线索（未运行）：`tests/BossRuntimeTests.cs`。

- `F` 路线/出口/团队结算：0x0B/0x0C 换层、出口门禁和团队结算；Past 场景有目的地支持，但 END_TIMES 的 Ark 被替换为团队胜利，不执行原生 Clockhair/Past 流程。路线可描述不代表 Past Boss 演出已支持。 来源：`src/EtgMultiplayerFloors.cs:12`；`src/EtgMultiplayerFloors.cs:49`；`src/EtgMultiplayerFloors.cs:109`；`src/EtgMultiplayerExits.cs:27`；`src/EtgMultiplayerTeamSettlement.cs:31`
  已有测试线索（未运行）：`tests/ArkSettlementTests.cs`、`tests/BossRushFloorTests.cs`、`tests/BossRushVictoryTests.cs`。

- `P` 弹幕/光束及既有专项：世界弹体、玩家弹体/网格、SkyRocket 等已有独立通道；具体轨迹与阵列由 #23 及现有实例票追踪。本矩阵只记录 Boss 表现关联，不据弹体存在推导周边演出通过。 来源：`src/EtgMultiplayerProjectiles.cs:548`；`src/EtgMultiplayerProjectiles.cs:1104`；`src/EtgMultiplayerPlayerShots.cs:315`；`src/EtgMultiplayerPlayerMeshes.cs:242`；`src/EtgMultiplayerRocketSync.cs:132`

- `R` 房间表现/灯光/音乐：0x74 房间状态与 0xB8 灯光快照；水面/黑房/清房和 RoomMusic 通知已有实现。它们不是所有 AdditionalBraveLight、Pixelator 后处理、震屏或 Boss 专曲的通用同步。 来源：`src/EtgMultiplayerRooms.cs:13`；`src/EtgMultiplayerRoomLighting.cs:19`；`src/EtgMultiplayerRoomLightingWire.cs:8`；`src/EtgMultiplayerRoomDarkness.cs:7`；`src/EtgMultiplayerRoomMusic.cs:93`；`src/EtgMultiplayerRoomPresentation.cs:405`
  已有测试线索（未运行）：`tests/RoomDarknessTests.cs`、`tests/RoomLightingIntegrationTests.cs`。

## 枪弹魔眼 Beholster：六触手、眼睛、充能与停光束

条目：`beholster`。路线：普通二层。

资源绑定：BeholsterController、BeholsterTentacleController；六枪/眼睛的序列化引用待实物核对。

已有 BE 充能与 C 子对象，不将普通充能成功外推到全部武器或 Glitch 双体。

关联：#13、#14、#15。这些是引用关系，不是给 #23/#25 新增阻塞依赖。

### beholster-normal / 普通 Beholster

独立测试 ID：`boss-presentation/beholster-normal`；`planned_not_implemented`。

| 阶段 | 身体动画 | 附属对象 | 粒子/拖尾/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐 |
| --- | --- | --- | --- | --- | --- | --- |
| 入场 N1 | **C/P** `E+B` 实际绑定 Generic/SpecificIntro 后的根精灵、显隐、入场相位 | **A/P** `C` 眼睛/瞳孔、六触手和枪 | **U/U** `C` 独立粒子、拖尾、材质未在此默认项确认 | **U/U** `R` 专属灯光、震屏、后处理未在此默认项确认 | **C/P** `B` GenericIntro 的卡片、锁输入、镜头与 HUD；具体绑定待核 | **C/P** `A+R` 通用入场/音乐与动画事件；脚本直发事件另核 |
| 战斗 N2 | **A/P** `E+B` AIActor 身体动作、姿态、显隐和生命值；不含任意附属驱动 | **A/P** `C` 眼睛追踪和独立触手枪口 | **A/P** `BE+P` 预充能/上下充能 VFX 和眼激光 | **U/U** `R` 本 Boss 的独立灯光/屏幕效果待核 | **C/P** `B` Boss 血条；战斗中特殊缩放/锁镜头另核 | **A/U** `A+BE` charging/deathray charge/shot 与 Stop_ENM_deathray_loop 直发链 |
| 转阶段 N3 | **A/P** `E+B` 攻击子状态 charge -> eyelaser -> 恢复，不是独立第二形态 | **U/U** `C+E` 转阶段附属对象适用性待核 | **A/P** `BE+P` 充能取消/光束结束 | **U/U** `R` 转阶段灯光/屏幕效果适用性待核 | **U/U** `B` 转阶段镜头/UI 适用性待核 | **A/U** `A+BE` 循环声正确停止，不由 ACK 推导 |
| 死亡 N4 | **C/P** `E+D` 普通死亡或手动死亡分支须核对真实控制器 | **A/P** `C+E` 触手/眼睛随死亡停止 | **A/P** `BE+P` chargeUp/chargeDown 销毁和光束清理 | **U/U** `R` 死亡灯光/震屏/淡出不能套用枪龙 DV | **C/P** `B` Boss 血条退休；死亡专用镜头不由此证明 | **C/U** `A+R` HealthHaver 及脚本死亡音效/音乐；四音频 callsite 并非全局捕获 |
| 退场 N5 | **C/P** `E+D` 实体退休/尸体末态；不是所有原生退场动画已回放 | **U/U** `C+E` 遗留对象、奖励关联物及其回收待核 | **U/U** `D` 离体粒子/拖尾消散和材质恢复待核 | **U/U** `R` 环境、灯光、后处理复原待核 | **C/R** `B+R+F` 血条/房间出口有通道；具体退场镜头/UI 生命周期待核 | **A/U** `A+R` 死后激光循环不得残留 |

原生来源按行关联到该行六格；U 格只有检索上下文，不因此变成已确认机制。
- N1：`decompiled/GenericIntroDoer.cs:532`；`decompiled/BeholsterController.cs:68`
- N2：`decompiled/AIAnimator.cs:344`；`decompiled/HealthHaver.cs:385`；`decompiled/BeholsterController.cs:94`；`decompiled/BeholsterController.cs:241`
- N3：`decompiled/BeholsterController.cs:241`；`decompiled/BeholsterController.cs:287`
- N4：`decompiled/HealthHaver.cs:817`；`decompiled/HealthHaver.cs:1305`；`decompiled/BeholsterController.cs:213`
- N5：`decompiled/HealthHaver.cs:1305`；`decompiled/BeholsterController.cs:287`

### 相关实现

- `A` 编排音频事件：0xBF/0xC0 捕获/可靠投递/播放；仅挂 tk2d ProcessEvents、WarpClipToLocalTime、AIActor.HandleAnimationEvent、AudioAnimatorListener.HandleAnimationEvent 四处。不是全局 PostEvent 钩子，脚本直发和阶段音乐须另核；ACK 不等于实际发声。 来源：`src/EtgMultiplayerAuthoredAudioCapture.cs:75`；`src/EtgMultiplayerAuthoredAudioDelivery.cs:9`；`src/EtgMultiplayerAuthoredAudioPlayback.cs:1`
  已有测试线索（未运行）：`tests/AuthoredAudioCaptureTests.cs`、`tests/AuthoredAudioWorldRouteTests.cs`、`tests/AuthoredAudioPlaybackTests.cs`。

- `B` Boss 状态/集结：0x70/104B 的健康、显隐、颜色、高度、intro phase、Boss 卡/血条及入场镜头；0x75/0x76 集结。根位置属 E。客户端不执行原生 intro 生命周期，不能指望 SpecificIntro 自动补效果。 来源：`src/EtgMultiplayerBosses.cs:13`；`src/EtgMultiplayerBosses.cs:62`；`src/EtgMultiplayerBosses.cs:546`；`src/EtgMultiplayerBosses.cs:573`；`src/EtgMultiplayerBossAssembly.cs:13`；`src/EtgMultiplayerBossAssembly.cs:162`
  已有测试线索（未运行）：`tests/BossBarTests.cs`、`tests/BossIntroMinimapTests.cs`、`tests/BossAssemblyRuntimeTests.cs`、`tests/FourPlayerBossCasesScenario.cs`。

- `BE` Beholster 充能：0xB2 充能专项；不等于六触手、双 Glitch 材质、所有直发音效已验。 来源：`src/EtgMultiplayerBeholsterCharge.cs:1`；`src/EtgMultiplayerBeholsterChargeWire.cs:8`
  已有测试线索（未运行）：`tests/BeholsterChargeTests.cs`。

- `C` 白名单 Boss 子精灵：0xAD；BulletKingIntro、四个指定 GUID、DoorMimic、普通 DraGunIntro、HighPriest、TankTreader、Statue 条件白名单。采样子精灵位置/帧/显隐/颜色及有限材质，不是任意粒子/模型/灯光通道。 来源：`src/EtgMultiplayerBossChildren.cs:59`；`src/EtgMultiplayerBossChildren.cs:166`；`src/EtgMultiplayerBossChildren.cs:281`；`src/EtgMultiplayerBossChildren.cs:403`；`src/EtgMultiplayerBossChildrenWire.cs:8`
  已有测试线索（未运行）：`tests/BossChildrenCoverageTests.cs`、`tests/BossChildMaterialTests.cs`、`tests/BossChildrenWireTests.cs`。

- `D` 敌人死亡/手动死亡演出：0x1A/0xA4 终态与手动演出白名单：BulletKing、Blobulord、Helicopter、TankTreader、Bunker、Gunon、Meduzi、DemonWall、GiantPowderSkull、Infinilich。反射调用和 watchdog 不证明每段原生副作用可安全完整回放。 来源：`src/EtgMultiplayerDeathStreamWire.cs:22`；`src/EtgMultiplayerBossDeath.cs:32`；`src/EtgMultiplayerBossDeath.cs:110`
  已有测试线索（未运行）：`tests/BossCoopDeathTests.cs`、`tests/BossPresentationLifetimeTests.cs`。

- `E` 敌人身体/出生/退休：0x10 姿态/影子帧、0x13 出生、0x11 移除及副本武器/手/剪影显隐处理；只证明相关 AIActor 展示通道存在，不包含任意脚本、Unity Animation 骨架或独立 UI。 来源：`src/EtgMultiplayerMod.cs:57`；`src/EtgMultiplayerMod.cs:79`；`src/EtgMultiplayerMod.cs:83`；`src/EtgMultiplayerEnemyVisuals.cs:310`；`src/EtgMultiplayerEnemyVisuals.cs:338`
  已有测试线索（未运行）：`tests/BossRuntimeTests.cs`。

- `F` 路线/出口/团队结算：0x0B/0x0C 换层、出口门禁和团队结算；Past 场景有目的地支持，但 END_TIMES 的 Ark 被替换为团队胜利，不执行原生 Clockhair/Past 流程。路线可描述不代表 Past Boss 演出已支持。 来源：`src/EtgMultiplayerFloors.cs:12`；`src/EtgMultiplayerFloors.cs:49`；`src/EtgMultiplayerFloors.cs:109`；`src/EtgMultiplayerExits.cs:27`；`src/EtgMultiplayerTeamSettlement.cs:31`
  已有测试线索（未运行）：`tests/ArkSettlementTests.cs`、`tests/BossRushFloorTests.cs`、`tests/BossRushVictoryTests.cs`。

- `P` 弹幕/光束及既有专项：世界弹体、玩家弹体/网格、SkyRocket 等已有独立通道；具体轨迹与阵列由 #23 及现有实例票追踪。本矩阵只记录 Boss 表现关联，不据弹体存在推导周边演出通过。 来源：`src/EtgMultiplayerProjectiles.cs:548`；`src/EtgMultiplayerProjectiles.cs:1104`；`src/EtgMultiplayerPlayerShots.cs:315`；`src/EtgMultiplayerPlayerMeshes.cs:242`；`src/EtgMultiplayerRocketSync.cs:132`

- `R` 房间表现/灯光/音乐：0x74 房间状态与 0xB8 灯光快照；水面/黑房/清房和 RoomMusic 通知已有实现。它们不是所有 AdditionalBraveLight、Pixelator 后处理、震屏或 Boss 专曲的通用同步。 来源：`src/EtgMultiplayerRooms.cs:13`；`src/EtgMultiplayerRoomLighting.cs:19`；`src/EtgMultiplayerRoomLightingWire.cs:8`；`src/EtgMultiplayerRoomDarkness.cs:7`；`src/EtgMultiplayerRoomMusic.cs:93`；`src/EtgMultiplayerRoomPresentation.cs:405`
  已有测试线索（未运行）：`tests/RoomDarknessTests.cs`、`tests/RoomLightingIntegrationTests.cs`。

## 故障宝箱双魔眼 Glitch Beholsters：双体与独立故障材质

条目：`glitch-beholsters`。路线：隐藏 Glitch Chest / DoubleBeholsterRoom01。

资源绑定：BeholsterController.Start 明确检查 DoubleBeholsterRoom01，设置 IsGlitchDungeon、生命倍率与 Brave/Internal/Glitch；房间具体双体布局和奖励仍待资源核对。

不能用普通魔眼样本或 J 黑化效果替代 Glitch shader；两具相同 GUID 也必须分开。

关联：#13、#14、#15。这些是引用关系，不是给 #23/#25 新增阻塞依赖。

### beholster-glitch-pair / Glitch 双体

独立测试 ID：`boss-presentation/beholster-glitch-pair`；`planned_not_implemented`。

| 阶段 | 身体动画 | 附属对象 | 粒子/拖尾/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐 |
| --- | --- | --- | --- | --- | --- | --- |
| 入场 N1 | **A/P** `E+B` 房间内两具独立 Boss 身体/血条 | **A/P** `C` 眼睛/瞳孔、六触手和枪 | **A/U** `C+J` Glitch shader 与眼睛材质，J 不是对应实现 | **U/U** `R` 专属灯光、震屏、后处理未在此默认项确认 | **C/P** `B` GenericIntro 的卡片、锁输入、镜头与 HUD；具体绑定待核 | **C/P** `A+R` 通用入场/音乐与动画事件；脚本直发事件另核 |
| 战斗 N2 | **A/P** `E+B` 双 Boss 同场攻击、生命倍率由真实配置确认 | **A/P** `C` 眼睛追踪和独立触手枪口 | **A/U** `BE+C+P` 双体充能可复用 BE；额外 Glitch 材质链未确认 | **U/U** `R` 本 Boss 的独立灯光/屏幕效果待核 | **C/P** `B` Boss 血条；战斗中特殊缩放/锁镜头另核 | **A/U** `A+BE` charging/deathray charge/shot 与 Stop_ENM_deathray_loop 直发链 |
| 转阶段 N3 | **A/P** `E+B` 攻击子状态 charge -> eyelaser -> 恢复，不是独立第二形态 | **U/U** `C+E` 转阶段附属对象适用性待核 | **A/P** `BE+P` 充能取消/光束结束 | **U/U** `R` 转阶段灯光/屏幕效果适用性待核 | **U/U** `B` 转阶段镜头/UI 适用性待核 | **A/U** `A+BE` 循环声正确停止，不由 ACK 推导 |
| 死亡 N4 | **C/P** `E+D` 普通死亡或手动死亡分支须核对真实控制器 | **A/P** `C+E` 触手/眼睛随死亡停止 | **A/P** `BE+P` chargeUp/chargeDown 销毁和光束清理 | **U/U** `R` 死亡灯光/震屏/淡出不能套用枪龙 DV | **C/P** `B` Boss 血条退休；死亡专用镜头不由此证明 | **C/U** `A+R` HealthHaver 及脚本死亡音效/音乐；四音频 callsite 并非全局捕获 |
| 退场 N5 | **C/P** `E+D` 实体退休/尸体末态；不是所有原生退场动画已回放 | **C/U** `E+F` 特殊房间奖励/出口不由普通清房推导 | **U/U** `D` 离体粒子/拖尾消散和材质恢复待核 | **U/U** `R` 环境、灯光、后处理复原待核 | **C/R** `B+R+F` 最后一体死亡及隐藏路线出口 | **A/U** `A+R` 死后激光循环不得残留 |

原生来源按行关联到该行六格；U 格只有检索上下文，不因此变成已确认机制。
- N1：`decompiled/GenericIntroDoer.cs:532`；`decompiled/BeholsterController.cs:68`
- N2：`decompiled/AIAnimator.cs:344`；`decompiled/HealthHaver.cs:385`；`decompiled/BeholsterController.cs:94`；`decompiled/BeholsterController.cs:241`；`decompiled/BeholsterController.cs:68`；`decompiled/BeholsterController.cs:140`
- N3：`decompiled/BeholsterController.cs:241`；`decompiled/BeholsterController.cs:287`
- N4：`decompiled/HealthHaver.cs:817`；`decompiled/HealthHaver.cs:1305`；`decompiled/BeholsterController.cs:213`
- N5：`decompiled/HealthHaver.cs:1305`；`decompiled/BeholsterController.cs:287`；`decompiled/BeholsterController.cs:68`

### 相关实现

- `A` 编排音频事件：0xBF/0xC0 捕获/可靠投递/播放；仅挂 tk2d ProcessEvents、WarpClipToLocalTime、AIActor.HandleAnimationEvent、AudioAnimatorListener.HandleAnimationEvent 四处。不是全局 PostEvent 钩子，脚本直发和阶段音乐须另核；ACK 不等于实际发声。 来源：`src/EtgMultiplayerAuthoredAudioCapture.cs:75`；`src/EtgMultiplayerAuthoredAudioDelivery.cs:9`；`src/EtgMultiplayerAuthoredAudioPlayback.cs:1`
  已有测试线索（未运行）：`tests/AuthoredAudioCaptureTests.cs`、`tests/AuthoredAudioWorldRouteTests.cs`、`tests/AuthoredAudioPlaybackTests.cs`。

- `B` Boss 状态/集结：0x70/104B 的健康、显隐、颜色、高度、intro phase、Boss 卡/血条及入场镜头；0x75/0x76 集结。根位置属 E。客户端不执行原生 intro 生命周期，不能指望 SpecificIntro 自动补效果。 来源：`src/EtgMultiplayerBosses.cs:13`；`src/EtgMultiplayerBosses.cs:62`；`src/EtgMultiplayerBosses.cs:546`；`src/EtgMultiplayerBosses.cs:573`；`src/EtgMultiplayerBossAssembly.cs:13`；`src/EtgMultiplayerBossAssembly.cs:162`
  已有测试线索（未运行）：`tests/BossBarTests.cs`、`tests/BossIntroMinimapTests.cs`、`tests/BossAssemblyRuntimeTests.cs`、`tests/FourPlayerBossCasesScenario.cs`。

- `BE` Beholster 充能：0xB2 充能专项；不等于六触手、双 Glitch 材质、所有直发音效已验。 来源：`src/EtgMultiplayerBeholsterCharge.cs:1`；`src/EtgMultiplayerBeholsterChargeWire.cs:8`
  已有测试线索（未运行）：`tests/BeholsterChargeTests.cs`。

- `C` 白名单 Boss 子精灵：0xAD；BulletKingIntro、四个指定 GUID、DoorMimic、普通 DraGunIntro、HighPriest、TankTreader、Statue 条件白名单。采样子精灵位置/帧/显隐/颜色及有限材质，不是任意粒子/模型/灯光通道。 来源：`src/EtgMultiplayerBossChildren.cs:59`；`src/EtgMultiplayerBossChildren.cs:166`；`src/EtgMultiplayerBossChildren.cs:281`；`src/EtgMultiplayerBossChildren.cs:403`；`src/EtgMultiplayerBossChildrenWire.cs:8`
  已有测试线索（未运行）：`tests/BossChildrenCoverageTests.cs`、`tests/BossChildMaterialTests.cs`、`tests/BossChildrenWireTests.cs`。

- `D` 敌人死亡/手动死亡演出：0x1A/0xA4 终态与手动演出白名单：BulletKing、Blobulord、Helicopter、TankTreader、Bunker、Gunon、Meduzi、DemonWall、GiantPowderSkull、Infinilich。反射调用和 watchdog 不证明每段原生副作用可安全完整回放。 来源：`src/EtgMultiplayerDeathStreamWire.cs:22`；`src/EtgMultiplayerBossDeath.cs:32`；`src/EtgMultiplayerBossDeath.cs:110`
  已有测试线索（未运行）：`tests/BossCoopDeathTests.cs`、`tests/BossPresentationLifetimeTests.cs`。

- `E` 敌人身体/出生/退休：0x10 姿态/影子帧、0x13 出生、0x11 移除及副本武器/手/剪影显隐处理；只证明相关 AIActor 展示通道存在，不包含任意脚本、Unity Animation 骨架或独立 UI。 来源：`src/EtgMultiplayerMod.cs:57`；`src/EtgMultiplayerMod.cs:79`；`src/EtgMultiplayerMod.cs:83`；`src/EtgMultiplayerEnemyVisuals.cs:310`；`src/EtgMultiplayerEnemyVisuals.cs:338`
  已有测试线索（未运行）：`tests/BossRuntimeTests.cs`。

- `F` 路线/出口/团队结算：0x0B/0x0C 换层、出口门禁和团队结算；Past 场景有目的地支持，但 END_TIMES 的 Ark 被替换为团队胜利，不执行原生 Clockhair/Past 流程。路线可描述不代表 Past Boss 演出已支持。 来源：`src/EtgMultiplayerFloors.cs:12`；`src/EtgMultiplayerFloors.cs:49`；`src/EtgMultiplayerFloors.cs:109`；`src/EtgMultiplayerExits.cs:27`；`src/EtgMultiplayerTeamSettlement.cs:31`
  已有测试线索（未运行）：`tests/ArkSettlementTests.cs`、`tests/BossRushFloorTests.cs`、`tests/BossRushVictoryTests.cs`。

- `J` 黑化/Jammed：已有黑化分配/状态协议及强制/禁止状态、表现处理；双巫妖 CosmicTex 等额外材质不因黑化状态同步而自动覆盖。 来源：`src/EtgMultiplayerJammed.cs:17`；`src/EtgMultiplayerJammed.cs:220`；`src/EtgMultiplayerJammed.cs:394`；`src/EtgMultiplayerJammed.cs:440`
  已有测试线索（未运行）：`tests/JammedVisualTests.cs`、`tests/FourPlayerJammedScenario.cs`。

- `P` 弹幕/光束及既有专项：世界弹体、玩家弹体/网格、SkyRocket 等已有独立通道；具体轨迹与阵列由 #23 及现有实例票追踪。本矩阵只记录 Boss 表现关联，不据弹体存在推导周边演出通过。 来源：`src/EtgMultiplayerProjectiles.cs:548`；`src/EtgMultiplayerProjectiles.cs:1104`；`src/EtgMultiplayerPlayerShots.cs:315`；`src/EtgMultiplayerPlayerMeshes.cs:242`；`src/EtgMultiplayerRocketSync.cs:132`

- `R` 房间表现/灯光/音乐：0x74 房间状态与 0xB8 灯光快照；水面/黑房/清房和 RoomMusic 通知已有实现。它们不是所有 AdditionalBraveLight、Pixelator 后处理、震屏或 Boss 专曲的通用同步。 来源：`src/EtgMultiplayerRooms.cs:13`；`src/EtgMultiplayerRoomLighting.cs:19`；`src/EtgMultiplayerRoomLightingWire.cs:8`；`src/EtgMultiplayerRoomDarkness.cs:7`；`src/EtgMultiplayerRoomMusic.cs:93`；`src/EtgMultiplayerRoomPresentation.cs:405`
  已有测试线索（未运行）：`tests/RoomDarknessTests.cs`、`tests/RoomLightingIntegrationTests.cs`。

## 蛇发女妖 Gorgun/Meduzi：水下爬行、石眼与石化碎裂

条目：`gorgun`。路线：普通二层。

资源绑定：MeduziIntroDoer、MeduziUnderwaterBehavior、MeduziDeathController。

ME 专项、C 子精灵和 D 手动死亡均存在；石眼攻击由 #71 追踪，本票补六表现的组合与收尾。

关联：#13、#14、#15、#71。这些是引用关系，不是给 #23/#25 新增阻塞依赖。

### gorgun-normal / Gorgun（含下潜/出水攻击状态）

独立测试 ID：`boss-presentation/gorgun-normal`；`planned_not_implemented`。

| 阶段 | 身体动画 | 附属对象 | 粒子/拖尾/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐 |
| --- | --- | --- | --- | --- | --- | --- |
| 入场 N1 | **C/P** `E+B` 实际绑定 Generic/SpecificIntro 后的根精灵、显隐、入场相位 | **A/P** `C+ME` 双枪、头发/子精灵 | **C/P** `ME+R` 水面和入场显隐，具体粒子绑定待核 | **U/U** `R` 专属灯光、震屏、后处理未在此默认项确认 | **C/P** `B` GenericIntro 的卡片、锁输入、镜头与 HUD；具体绑定待核 | **C/P** `A+R` 通用入场/音乐与动画事件；脚本直发事件另核 |
| 战斗 N2 | **A/P** `E+B` AIActor 身体动作、姿态、显隐和生命值；不含任意附属驱动 | **A/P** `ME+C` 水下 crawl 对象与枪口 | **A/P** `ME+P` 透明材质/爬行与 StoneEyes 波 | **C/U** `R+P` 石眼屏幕/玩家石化表现按 #71 精确绑定 | **C/P** `B` Boss 血条；战斗中特殊缩放/锁镜头另核 | **C/P** `A+R` 动画事件/房间战斗音乐；专属脚本发声不自动覆盖 |
| 转阶段 N3 | **A/P** `E+ME` 下潜/出水显隐切换，属于攻击子状态 | **A/P** `ME` crawl 创建、移动、退出 | **A/P** `ME+C` 水下透明到正常材质 | **U/U** `R` 转阶段灯光/屏幕效果适用性待核 | **U/U** `B` 转阶段镜头/UI 适用性待核 | **U/U** `A+R` 转阶段音效/音乐适用性待核 |
| 死亡 N4 | **A/P** `D` 石化死亡动画 | **A/P** `D+C` 碎裂与枪/附属对象退休 | **A/P** `D` 石化碎片和爆裂 | **U/U** `R` 死亡灯光/震屏/淡出不能套用枪龙 DV | **C/P** `B` Boss 血条退休；死亡专用镜头不由此证明 | **C/U** `A+R` HealthHaver 及脚本死亡音效/音乐；四音频 callsite 并非全局捕获 |
| 退场 N5 | **C/P** `E+D` 实体退休/尸体末态；不是所有原生退场动画已回放 | **U/U** `C+E` 遗留对象、奖励关联物及其回收待核 | **A/P** `ME+D` 水下残留与死亡表现都需结束 | **U/U** `R` 环境、灯光、后处理复原待核 | **C/R** `B+R+F` 血条/房间出口有通道；具体退场镜头/UI 生命周期待核 | **C/P** `R+A` 清房音乐通知存在；遗留循环/专曲停止待核 |

原生来源按行关联到该行六格；U 格只有检索上下文，不因此变成已确认机制。
- N1：`decompiled/GenericIntroDoer.cs:532`；`decompiled/MeduziIntroDoer.cs:22`
- N2：`decompiled/AIAnimator.cs:344`；`decompiled/HealthHaver.cs:385`；`decompiled/MeduziUnderwaterBehavior.cs:7`
- N3：`decompiled/MeduziUnderwaterBehavior.cs:7`
- N4：`decompiled/HealthHaver.cs:817`；`decompiled/HealthHaver.cs:1305`；`decompiled/MeduziDeathController.cs:36`
- N5：`decompiled/HealthHaver.cs:1305`；`decompiled/MeduziDeathController.cs:36`；`decompiled/MeduziUnderwaterBehavior.cs:7`

### 相关实现

- `A` 编排音频事件：0xBF/0xC0 捕获/可靠投递/播放；仅挂 tk2d ProcessEvents、WarpClipToLocalTime、AIActor.HandleAnimationEvent、AudioAnimatorListener.HandleAnimationEvent 四处。不是全局 PostEvent 钩子，脚本直发和阶段音乐须另核；ACK 不等于实际发声。 来源：`src/EtgMultiplayerAuthoredAudioCapture.cs:75`；`src/EtgMultiplayerAuthoredAudioDelivery.cs:9`；`src/EtgMultiplayerAuthoredAudioPlayback.cs:1`
  已有测试线索（未运行）：`tests/AuthoredAudioCaptureTests.cs`、`tests/AuthoredAudioWorldRouteTests.cs`、`tests/AuthoredAudioPlaybackTests.cs`。

- `B` Boss 状态/集结：0x70/104B 的健康、显隐、颜色、高度、intro phase、Boss 卡/血条及入场镜头；0x75/0x76 集结。根位置属 E。客户端不执行原生 intro 生命周期，不能指望 SpecificIntro 自动补效果。 来源：`src/EtgMultiplayerBosses.cs:13`；`src/EtgMultiplayerBosses.cs:62`；`src/EtgMultiplayerBosses.cs:546`；`src/EtgMultiplayerBosses.cs:573`；`src/EtgMultiplayerBossAssembly.cs:13`；`src/EtgMultiplayerBossAssembly.cs:162`
  已有测试线索（未运行）：`tests/BossBarTests.cs`、`tests/BossIntroMinimapTests.cs`、`tests/BossAssemblyRuntimeTests.cs`、`tests/FourPlayerBossCasesScenario.cs`。

- `C` 白名单 Boss 子精灵：0xAD；BulletKingIntro、四个指定 GUID、DoorMimic、普通 DraGunIntro、HighPriest、TankTreader、Statue 条件白名单。采样子精灵位置/帧/显隐/颜色及有限材质，不是任意粒子/模型/灯光通道。 来源：`src/EtgMultiplayerBossChildren.cs:59`；`src/EtgMultiplayerBossChildren.cs:166`；`src/EtgMultiplayerBossChildren.cs:281`；`src/EtgMultiplayerBossChildren.cs:403`；`src/EtgMultiplayerBossChildrenWire.cs:8`
  已有测试线索（未运行）：`tests/BossChildrenCoverageTests.cs`、`tests/BossChildMaterialTests.cs`、`tests/BossChildrenWireTests.cs`。

- `D` 敌人死亡/手动死亡演出：0x1A/0xA4 终态与手动演出白名单：BulletKing、Blobulord、Helicopter、TankTreader、Bunker、Gunon、Meduzi、DemonWall、GiantPowderSkull、Infinilich。反射调用和 watchdog 不证明每段原生副作用可安全完整回放。 来源：`src/EtgMultiplayerDeathStreamWire.cs:22`；`src/EtgMultiplayerBossDeath.cs:32`；`src/EtgMultiplayerBossDeath.cs:110`
  已有测试线索（未运行）：`tests/BossCoopDeathTests.cs`、`tests/BossPresentationLifetimeTests.cs`。

- `E` 敌人身体/出生/退休：0x10 姿态/影子帧、0x13 出生、0x11 移除及副本武器/手/剪影显隐处理；只证明相关 AIActor 展示通道存在，不包含任意脚本、Unity Animation 骨架或独立 UI。 来源：`src/EtgMultiplayerMod.cs:57`；`src/EtgMultiplayerMod.cs:79`；`src/EtgMultiplayerMod.cs:83`；`src/EtgMultiplayerEnemyVisuals.cs:310`；`src/EtgMultiplayerEnemyVisuals.cs:338`
  已有测试线索（未运行）：`tests/BossRuntimeTests.cs`。

- `F` 路线/出口/团队结算：0x0B/0x0C 换层、出口门禁和团队结算；Past 场景有目的地支持，但 END_TIMES 的 Ark 被替换为团队胜利，不执行原生 Clockhair/Past 流程。路线可描述不代表 Past Boss 演出已支持。 来源：`src/EtgMultiplayerFloors.cs:12`；`src/EtgMultiplayerFloors.cs:49`；`src/EtgMultiplayerFloors.cs:109`；`src/EtgMultiplayerExits.cs:27`；`src/EtgMultiplayerTeamSettlement.cs:31`
  已有测试线索（未运行）：`tests/ArkSettlementTests.cs`、`tests/BossRushFloorTests.cs`、`tests/BossRushVictoryTests.cs`。

- `ME` Gorgun 水下爬行/枪口：MeduziCrawl/MeduziMuzzle 及子精灵专项；StoneEyes 波、材质和实际玩家受影响范围另见 #71。 来源：`src/EtgMultiplayerMeduziCrawl.cs:1`；`src/EtgMultiplayerMeduziMuzzle.cs:1`
  已有测试线索（未运行）：`tests/MeduziCrawlTests.cs`、`tests/MeduziMuzzleTests.cs`、`tests/MeduziEgressTests.cs`。

- `P` 弹幕/光束及既有专项：世界弹体、玩家弹体/网格、SkyRocket 等已有独立通道；具体轨迹与阵列由 #23 及现有实例票追踪。本矩阵只记录 Boss 表现关联，不据弹体存在推导周边演出通过。 来源：`src/EtgMultiplayerProjectiles.cs:548`；`src/EtgMultiplayerProjectiles.cs:1104`；`src/EtgMultiplayerPlayerShots.cs:315`；`src/EtgMultiplayerPlayerMeshes.cs:242`；`src/EtgMultiplayerRocketSync.cs:132`

- `R` 房间表现/灯光/音乐：0x74 房间状态与 0xB8 灯光快照；水面/黑房/清房和 RoomMusic 通知已有实现。它们不是所有 AdditionalBraveLight、Pixelator 后处理、震屏或 Boss 专曲的通用同步。 来源：`src/EtgMultiplayerRooms.cs:13`；`src/EtgMultiplayerRoomLighting.cs:19`；`src/EtgMultiplayerRoomLightingWire.cs:8`；`src/EtgMultiplayerRoomDarkness.cs:7`；`src/EtgMultiplayerRoomMusic.cs:93`；`src/EtgMultiplayerRoomPresentation.cs:405`
  已有测试线索（未运行）：`tests/RoomDarknessTests.cs`、`tests/RoomLightingIntegrationTests.cs`。

## 弹药巨蛇 Ammoconda/Bashellisk：身体节段、吞食强化与逐节死亡

条目：`ammoconda`。路线：普通二层。

资源绑定：BashelliskHeadController 维护 Body；PickupCR 改变节段/强化，死亡沿独立节段执行。

BA 是节段/死亡已有实现。吞食目标另为 AIActor，不能只验证头部轨迹。

关联：#13、#14、#15、#33。这些是引用关系，不是给 #23/#25 新增阻塞依赖。

### ammoconda-normal / 普通节段形态

独立测试 ID：`boss-presentation/ammoconda-normal`；`planned_not_implemented`。

| 阶段 | 身体动画 | 附属对象 | 粒子/拖尾/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐 |
| --- | --- | --- | --- | --- | --- | --- |
| 入场 N1 | **C/P** `E+B` 实际绑定 Generic/SpecificIntro 后的根精灵、显隐、入场相位 | **A/P** `BA` 原生生成身体各节与头共享生命 | **U/U** `C` 独立粒子、拖尾、材质未在此默认项确认 | **U/U** `R` 专属灯光、震屏、后处理未在此默认项确认 | **C/P** `B` GenericIntro 的卡片、锁输入、镜头与 HUD；具体绑定待核 | **C/P** `A+R` 通用入场/音乐与动画事件；脚本直发事件另核 |
| 战斗 N2 | **A/P** `E+B` AIActor 身体动作、姿态、显隐和生命值；不含任意附属驱动 | **A/P** `BA+E` 身体路径、朝向、碰撞和可吞食对象 | **C/P** `BA+C` 节段材质与强化表现；SideWave 轨迹见 #33 | **U/U** `R` 本 Boss 的独立灯光/屏幕效果待核 | **C/P** `B` Boss 血条；战斗中特殊缩放/锁镜头另核 | **C/P** `A+R` 动画事件/房间战斗音乐；专属脚本发声不自动覆盖 |
| 转阶段 N3 | **A/P** `E+BA` PickupCR 吞食/强化 | **A/P** `BA+E` 吞食目标消失、身体增长 | **C/U** `BA+C` 吞食特效与强化材质需实际绑定 | **U/U** `R` 转阶段灯光/屏幕效果适用性待核 | **N/N** `未确认专属通道` 这是战斗强化，不假定重播 Boss 入场卡 | **C/U** `A` 吞食/强化事件音频待绑定 |
| 死亡 N4 | **A/P** `BA+D` 头和节段依序死亡 | **A/P** `BA` 每一节独立末态 | **A/P** `BA` 节段爆破粒子/死亡材质 | **U/U** `R` 死亡灯光/震屏/淡出不能套用枪龙 DV | **C/P** `B` Boss 血条退休；死亡专用镜头不由此证明 | **C/U** `A+R` HealthHaver 及脚本死亡音效/音乐；四音频 callsite 并非全局捕获 |
| 退场 N5 | **C/P** `E+D` 实体退休/尸体末态；不是所有原生退场动画已回放 | **A/P** `BA` 尾端及离体对象最终退休 | **A/P** `BA` 死亡流的粒子/材质回收 | **U/U** `R` 环境、灯光、后处理复原待核 | **C/R** `B+R+F` 血条/房间出口有通道；具体退场镜头/UI 生命周期待核 | **C/P** `R+A` 清房音乐通知存在；遗留循环/专曲停止待核 |

原生来源按行关联到该行六格；U 格只有检索上下文，不因此变成已确认机制。
- N1：`decompiled/GenericIntroDoer.cs:532`；`decompiled/BashelliskHeadController.cs:54`
- N2：`decompiled/AIAnimator.cs:344`；`decompiled/HealthHaver.cs:385`；`decompiled/BashelliskHeadController.cs:79`
- N3：`decompiled/BashelliskHeadController.cs:265`
- N4：`decompiled/HealthHaver.cs:817`；`decompiled/HealthHaver.cs:1305`；`decompiled/BashelliskDeathController.cs:25`
- N5：`decompiled/HealthHaver.cs:1305`；`decompiled/BashelliskDeathController.cs:25`

### ammoconda-fed / 吞食后的强化/新增节段

独立测试 ID：`boss-presentation/ammoconda-fed`；`planned_not_implemented`。

| 阶段 | 身体动画 | 附属对象 | 粒子/拖尾/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐 |
| --- | --- | --- | --- | --- | --- | --- |
| 入场 N1 | **A/P** `E+BA` 进入该形态，承接转阶段：PickupCR 吞食/强化 | **A/P** `BA+E` 吞食目标消失、身体增长 | **C/U** `BA+C` 吞食特效与强化材质需实际绑定 | **U/U** `R` 转阶段灯光/屏幕效果适用性待核 | **N/N** `未确认专属通道` 这是战斗强化，不假定重播 Boss 入场卡 | **C/U** `A` 吞食/强化事件音频待绑定 |
| 战斗 N2 | **A/P** `E+B` AIActor 身体动作、姿态、显隐和生命值；不含任意附属驱动 | **A/P** `BA+E` 身体路径、朝向、碰撞和可吞食对象 | **C/P** `BA+C` 节段材质与强化表现；SideWave 轨迹见 #33 | **U/U** `R` 本 Boss 的独立灯光/屏幕效果待核 | **C/P** `B` Boss 血条；战斗中特殊缩放/锁镜头另核 | **C/P** `A+R` 动画事件/房间战斗音乐；专属脚本发声不自动覆盖 |
| 转阶段 N3 | **A/P** `E+BA` PickupCR 吞食/强化 | **A/P** `BA+E` 吞食目标消失、身体增长 | **C/U** `BA+C` 吞食特效与强化材质需实际绑定 | **U/U** `R` 转阶段灯光/屏幕效果适用性待核 | **N/N** `未确认专属通道` 这是战斗强化，不假定重播 Boss 入场卡 | **C/U** `A` 吞食/强化事件音频待绑定 |
| 死亡 N4 | **A/P** `BA+D` 头和节段依序死亡 | **A/P** `BA` 每一节独立末态 | **A/P** `BA` 节段爆破粒子/死亡材质 | **U/U** `R` 死亡灯光/震屏/淡出不能套用枪龙 DV | **C/P** `B` Boss 血条退休；死亡专用镜头不由此证明 | **C/U** `A+R` HealthHaver 及脚本死亡音效/音乐；四音频 callsite 并非全局捕获 |
| 退场 N5 | **C/P** `E+D` 实体退休/尸体末态；不是所有原生退场动画已回放 | **A/P** `BA` 尾端及离体对象最终退休 | **A/P** `BA` 死亡流的粒子/材质回收 | **U/U** `R` 环境、灯光、后处理复原待核 | **C/R** `B+R+F` 血条/房间出口有通道；具体退场镜头/UI 生命周期待核 | **C/P** `R+A` 清房音乐通知存在；遗留循环/专曲停止待核 |

原生来源按行关联到该行六格；U 格只有检索上下文，不因此变成已确认机制。
- N1：`decompiled/BashelliskHeadController.cs:265`
- N2：`decompiled/AIAnimator.cs:344`；`decompiled/HealthHaver.cs:385`；`decompiled/BashelliskHeadController.cs:79`
- N3：`decompiled/BashelliskHeadController.cs:265`
- N4：`decompiled/HealthHaver.cs:817`；`decompiled/HealthHaver.cs:1305`；`decompiled/BashelliskDeathController.cs:25`
- N5：`decompiled/HealthHaver.cs:1305`；`decompiled/BashelliskDeathController.cs:25`

### 相关实现

- `A` 编排音频事件：0xBF/0xC0 捕获/可靠投递/播放；仅挂 tk2d ProcessEvents、WarpClipToLocalTime、AIActor.HandleAnimationEvent、AudioAnimatorListener.HandleAnimationEvent 四处。不是全局 PostEvent 钩子，脚本直发和阶段音乐须另核；ACK 不等于实际发声。 来源：`src/EtgMultiplayerAuthoredAudioCapture.cs:75`；`src/EtgMultiplayerAuthoredAudioDelivery.cs:9`；`src/EtgMultiplayerAuthoredAudioPlayback.cs:1`
  已有测试线索（未运行）：`tests/AuthoredAudioCaptureTests.cs`、`tests/AuthoredAudioWorldRouteTests.cs`、`tests/AuthoredAudioPlaybackTests.cs`。

- `B` Boss 状态/集结：0x70/104B 的健康、显隐、颜色、高度、intro phase、Boss 卡/血条及入场镜头；0x75/0x76 集结。根位置属 E。客户端不执行原生 intro 生命周期，不能指望 SpecificIntro 自动补效果。 来源：`src/EtgMultiplayerBosses.cs:13`；`src/EtgMultiplayerBosses.cs:62`；`src/EtgMultiplayerBosses.cs:546`；`src/EtgMultiplayerBosses.cs:573`；`src/EtgMultiplayerBossAssembly.cs:13`；`src/EtgMultiplayerBossAssembly.cs:162`
  已有测试线索（未运行）：`tests/BossBarTests.cs`、`tests/BossIntroMinimapTests.cs`、`tests/BossAssemblyRuntimeTests.cs`、`tests/FourPlayerBossCasesScenario.cs`。

- `BA` Ammoconda 节段/死亡：0xAC 只用于 Bashellisk 身体节段；0xB9 死亡资源/粒子/材质流，不是任意 Boss 多部件协议。 来源：`src/EtgMultiplayerReplicaParts.cs:35`；`src/EtgMultiplayerReplicaParts.cs:95`；`src/EtgMultiplayerBashelliskDeathWire.cs:9`；`src/EtgMultiplayerBashelliskDeathVisual.cs:1`
  已有测试线索（未运行）：`tests/BossPartsWireTests.cs`、`tests/BashelliskDeathLifecycleTests.cs`、`tests/BashelliskDeathMaterialsTests.cs`。

- `C` 白名单 Boss 子精灵：0xAD；BulletKingIntro、四个指定 GUID、DoorMimic、普通 DraGunIntro、HighPriest、TankTreader、Statue 条件白名单。采样子精灵位置/帧/显隐/颜色及有限材质，不是任意粒子/模型/灯光通道。 来源：`src/EtgMultiplayerBossChildren.cs:59`；`src/EtgMultiplayerBossChildren.cs:166`；`src/EtgMultiplayerBossChildren.cs:281`；`src/EtgMultiplayerBossChildren.cs:403`；`src/EtgMultiplayerBossChildrenWire.cs:8`
  已有测试线索（未运行）：`tests/BossChildrenCoverageTests.cs`、`tests/BossChildMaterialTests.cs`、`tests/BossChildrenWireTests.cs`。

- `D` 敌人死亡/手动死亡演出：0x1A/0xA4 终态与手动演出白名单：BulletKing、Blobulord、Helicopter、TankTreader、Bunker、Gunon、Meduzi、DemonWall、GiantPowderSkull、Infinilich。反射调用和 watchdog 不证明每段原生副作用可安全完整回放。 来源：`src/EtgMultiplayerDeathStreamWire.cs:22`；`src/EtgMultiplayerBossDeath.cs:32`；`src/EtgMultiplayerBossDeath.cs:110`
  已有测试线索（未运行）：`tests/BossCoopDeathTests.cs`、`tests/BossPresentationLifetimeTests.cs`。

- `E` 敌人身体/出生/退休：0x10 姿态/影子帧、0x13 出生、0x11 移除及副本武器/手/剪影显隐处理；只证明相关 AIActor 展示通道存在，不包含任意脚本、Unity Animation 骨架或独立 UI。 来源：`src/EtgMultiplayerMod.cs:57`；`src/EtgMultiplayerMod.cs:79`；`src/EtgMultiplayerMod.cs:83`；`src/EtgMultiplayerEnemyVisuals.cs:310`；`src/EtgMultiplayerEnemyVisuals.cs:338`
  已有测试线索（未运行）：`tests/BossRuntimeTests.cs`。

- `F` 路线/出口/团队结算：0x0B/0x0C 换层、出口门禁和团队结算；Past 场景有目的地支持，但 END_TIMES 的 Ark 被替换为团队胜利，不执行原生 Clockhair/Past 流程。路线可描述不代表 Past Boss 演出已支持。 来源：`src/EtgMultiplayerFloors.cs:12`；`src/EtgMultiplayerFloors.cs:49`；`src/EtgMultiplayerFloors.cs:109`；`src/EtgMultiplayerExits.cs:27`；`src/EtgMultiplayerTeamSettlement.cs:31`
  已有测试线索（未运行）：`tests/ArkSettlementTests.cs`、`tests/BossRushFloorTests.cs`、`tests/BossRushVictoryTests.cs`。

- `R` 房间表现/灯光/音乐：0x74 房间状态与 0xB8 灯光快照；水面/黑房/清房和 RoomMusic 通知已有实现。它们不是所有 AdditionalBraveLight、Pixelator 后处理、震屏或 Boss 专曲的通用同步。 来源：`src/EtgMultiplayerRooms.cs:13`；`src/EtgMultiplayerRoomLighting.cs:19`；`src/EtgMultiplayerRoomLightingWire.cs:8`；`src/EtgMultiplayerRoomDarkness.cs:7`；`src/EtgMultiplayerRoomMusic.cs:93`；`src/EtgMultiplayerRoomPresentation.cs:405`
  已有测试线索（未运行）：`tests/RoomDarknessTests.cs`、`tests/RoomLightingIntegrationTests.cs`。

## 加农巴尔罗格 Cannonbalrog：三类烟雾、黑房与眼睛

条目：`cannonbalrog`。路线：普通三层。

资源绑定：GiantPowderSkull 系控制器；名字中的 Skull 不指另一只 Boss。

CA/R/D 已有相关实现。黑房是攻击子状态，不额外虚构一个永久第二形态。

关联：#13、#14、#15。这些是引用关系，不是给 #23/#25 新增阻塞依赖。

### cannonbalrog-normal / Cannonbalrog（含 Mergo 黑房）

独立测试 ID：`boss-presentation/cannonbalrog-normal`；`planned_not_implemented`。

| 阶段 | 身体动画 | 附属对象 | 粒子/拖尾/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐 |
| --- | --- | --- | --- | --- | --- | --- |
| 入场 N1 | **C/P** `E+B` 实际绑定 Generic/SpecificIntro 后的根精灵、显隐、入场相位 | **U/U** `C` 独立附属对象须按该 Prefab 核对，不能由根精灵推断 | **A/P** `CA` intro/main/trail 粒子与显隐 | **U/U** `R` 专属灯光、震屏、后处理未在此默认项确认 | **C/P** `B` GenericIntro 的卡片、锁输入、镜头与 HUD；具体绑定待核 | **C/P** `A+R` 通用入场/音乐与动画事件；脚本直发事件另核 |
| 战斗 N2 | **A/P** `E+B` AIActor 身体动作、姿态、显隐和生命值；不含任意附属驱动 | **A/P** `CA` 独立眼睛 | **A/P** `CA` 房间烟雾与身体拖尾 | **A/P** `R+CA` 黑房/环境光及可见眼睛 | **C/P** `B` Boss 血条；战斗中特殊缩放/锁镜头另核 | **C/P** `A+R` 动画事件/房间战斗音乐；专属脚本发声不自动覆盖 |
| 转阶段 N3 | **A/P** `E+B` Mergo 进入/离开显隐 | **U/U** `C+E` 转阶段附属对象适用性待核 | **A/P** `CA` 粒子系统切换 | **A/P** `R` 黑房开始及恢复 | **U/U** `B` 转阶段镜头/UI 适用性待核 | **U/U** `A+R` 转阶段音效/音乐适用性待核 |
| 死亡 N4 | **A/P** `D` 死亡与身体消失 | **U/U** `D+C` 碎片、死亡替身、附属对象退休待核 | **A/P** `CA+D` 粒子脱离、停止发射并渐停 | **U/U** `R` 死亡灯光/震屏/淡出不能套用枪龙 DV | **C/P** `B` Boss 血条退休；死亡专用镜头不由此证明 | **C/U** `A+R` HealthHaver 及脚本死亡音效/音乐；四音频 callsite 并非全局捕获 |
| 退场 N5 | **C/P** `E+D` 实体退休/尸体末态；不是所有原生退场动画已回放 | **U/U** `C+E` 遗留对象、奖励关联物及其回收待核 | **A/P** `CA` 离体烟雾仍需自然消散后退休 | **A/P** `R` 清房恢复光照，不遗留黑房 | **C/R** `B+R+F` 血条/房间出口有通道；具体退场镜头/UI 生命周期待核 | **C/P** `R+A` 清房音乐通知存在；遗留循环/专曲停止待核 |

原生来源按行关联到该行六格；U 格只有检索上下文，不因此变成已确认机制。
- N1：`decompiled/GenericIntroDoer.cs:532`；`decompiled/GiantPowderSkullIntroDoer.cs:77`；`decompiled/GiantPowderSkullIntroDoer.cs:102`
- N2：`decompiled/AIAnimator.cs:344`；`decompiled/HealthHaver.cs:385`；`decompiled/GiantPowderSkullMergoBehavior.cs:8`；`decompiled/GiantPowderSkullMergoBehavior.cs:246`
- N3：`decompiled/GiantPowderSkullMergoBehavior.cs:8`
- N4：`decompiled/HealthHaver.cs:817`；`decompiled/HealthHaver.cs:1305`；`decompiled/GiantPowderSkullDeathController.cs:33`；`decompiled/GiantPowderSkullDeathController.cs:58`
- N5：`decompiled/HealthHaver.cs:1305`；`decompiled/GiantPowderSkullDeathController.cs:58`

### 相关实现

- `A` 编排音频事件：0xBF/0xC0 捕获/可靠投递/播放；仅挂 tk2d ProcessEvents、WarpClipToLocalTime、AIActor.HandleAnimationEvent、AudioAnimatorListener.HandleAnimationEvent 四处。不是全局 PostEvent 钩子，脚本直发和阶段音乐须另核；ACK 不等于实际发声。 来源：`src/EtgMultiplayerAuthoredAudioCapture.cs:75`；`src/EtgMultiplayerAuthoredAudioDelivery.cs:9`；`src/EtgMultiplayerAuthoredAudioPlayback.cs:1`
  已有测试线索（未运行）：`tests/AuthoredAudioCaptureTests.cs`、`tests/AuthoredAudioWorldRouteTests.cs`、`tests/AuthoredAudioPlaybackTests.cs`。

- `B` Boss 状态/集结：0x70/104B 的健康、显隐、颜色、高度、intro phase、Boss 卡/血条及入场镜头；0x75/0x76 集结。根位置属 E。客户端不执行原生 intro 生命周期，不能指望 SpecificIntro 自动补效果。 来源：`src/EtgMultiplayerBosses.cs:13`；`src/EtgMultiplayerBosses.cs:62`；`src/EtgMultiplayerBosses.cs:546`；`src/EtgMultiplayerBosses.cs:573`；`src/EtgMultiplayerBossAssembly.cs:13`；`src/EtgMultiplayerBossAssembly.cs:162`
  已有测试线索（未运行）：`tests/BossBarTests.cs`、`tests/BossIntroMinimapTests.cs`、`tests/BossAssemblyRuntimeTests.cs`、`tests/FourPlayerBossCasesScenario.cs`。

- `C` 白名单 Boss 子精灵：0xAD；BulletKingIntro、四个指定 GUID、DoorMimic、普通 DraGunIntro、HighPriest、TankTreader、Statue 条件白名单。采样子精灵位置/帧/显隐/颜色及有限材质，不是任意粒子/模型/灯光通道。 来源：`src/EtgMultiplayerBossChildren.cs:59`；`src/EtgMultiplayerBossChildren.cs:166`；`src/EtgMultiplayerBossChildren.cs:281`；`src/EtgMultiplayerBossChildren.cs:403`；`src/EtgMultiplayerBossChildrenWire.cs:8`
  已有测试线索（未运行）：`tests/BossChildrenCoverageTests.cs`、`tests/BossChildMaterialTests.cs`、`tests/BossChildrenWireTests.cs`。

- `CA` Cannonbalrog 眼睛/烟雾：眼睛专项及 0xBD 三类粒子系统快照/回放；灯光/黑房仍需 R，不能用眼睛通过代替全演出。 来源：`src/EtgMultiplayerCannonbalrogEyes.cs:1`；`src/EtgMultiplayerCannonbalrogSmokeWire.cs:11`；`src/EtgMultiplayerCannonbalrogSmokeVisual.cs:1`
  已有测试线索（未运行）：`tests/CannonbalrogEyeTests.cs`、`tests/CannonbalrogSmokeCaptureTests.cs`、`tests/CannonbalrogSmokeVisualTests.cs`。

- `D` 敌人死亡/手动死亡演出：0x1A/0xA4 终态与手动演出白名单：BulletKing、Blobulord、Helicopter、TankTreader、Bunker、Gunon、Meduzi、DemonWall、GiantPowderSkull、Infinilich。反射调用和 watchdog 不证明每段原生副作用可安全完整回放。 来源：`src/EtgMultiplayerDeathStreamWire.cs:22`；`src/EtgMultiplayerBossDeath.cs:32`；`src/EtgMultiplayerBossDeath.cs:110`
  已有测试线索（未运行）：`tests/BossCoopDeathTests.cs`、`tests/BossPresentationLifetimeTests.cs`。

- `E` 敌人身体/出生/退休：0x10 姿态/影子帧、0x13 出生、0x11 移除及副本武器/手/剪影显隐处理；只证明相关 AIActor 展示通道存在，不包含任意脚本、Unity Animation 骨架或独立 UI。 来源：`src/EtgMultiplayerMod.cs:57`；`src/EtgMultiplayerMod.cs:79`；`src/EtgMultiplayerMod.cs:83`；`src/EtgMultiplayerEnemyVisuals.cs:310`；`src/EtgMultiplayerEnemyVisuals.cs:338`
  已有测试线索（未运行）：`tests/BossRuntimeTests.cs`。

- `F` 路线/出口/团队结算：0x0B/0x0C 换层、出口门禁和团队结算；Past 场景有目的地支持，但 END_TIMES 的 Ark 被替换为团队胜利，不执行原生 Clockhair/Past 流程。路线可描述不代表 Past Boss 演出已支持。 来源：`src/EtgMultiplayerFloors.cs:12`；`src/EtgMultiplayerFloors.cs:49`；`src/EtgMultiplayerFloors.cs:109`；`src/EtgMultiplayerExits.cs:27`；`src/EtgMultiplayerTeamSettlement.cs:31`
  已有测试线索（未运行）：`tests/ArkSettlementTests.cs`、`tests/BossRushFloorTests.cs`、`tests/BossRushVictoryTests.cs`。

- `R` 房间表现/灯光/音乐：0x74 房间状态与 0xB8 灯光快照；水面/黑房/清房和 RoomMusic 通知已有实现。它们不是所有 AdditionalBraveLight、Pixelator 后处理、震屏或 Boss 专曲的通用同步。 来源：`src/EtgMultiplayerRooms.cs:13`；`src/EtgMultiplayerRoomLighting.cs:19`；`src/EtgMultiplayerRoomLightingWire.cs:8`；`src/EtgMultiplayerRoomDarkness.cs:7`；`src/EtgMultiplayerRoomMusic.cs:93`；`src/EtgMultiplayerRoomPresentation.cs:405`
  已有测试线索（未运行）：`tests/RoomDarknessTests.cs`、`tests/RoomLightingIntegrationTests.cs`。

## 夺心魔 Mine Flayer：铃铛替身、倒计时与原生拖尾

条目：`mine-flayer`。路线：普通三层。

资源绑定：MineFlayerShellGameBehavior 的铃铛/本体切换；具体铃铛资源和触发攻击集待核。

MF 已实现倒计时和拖尾；替身不是通过收到倒计时包就算完整。

关联：#13、#14、#15、#59。这些是引用关系，不是给 #23/#25 新增阻塞依赖。

### mine-flayer-normal / Mine Flayer（含 shell game）

独立测试 ID：`boss-presentation/mine-flayer-normal`；`planned_not_implemented`。

| 阶段 | 身体动画 | 附属对象 | 粒子/拖尾/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐 |
| --- | --- | --- | --- | --- | --- | --- |
| 入场 N1 | **C/P** `E+B` 实际绑定 Generic/SpecificIntro 后的根精灵、显隐、入场相位 | **U/U** `C` 独立附属对象须按该 Prefab 核对，不能由根精灵推断 | **U/U** `C` 独立粒子、拖尾、材质未在此默认项确认 | **U/U** `R` 专属灯光、震屏、后处理未在此默认项确认 | **C/P** `B` GenericIntro 的卡片、锁输入、镜头与 HUD；具体绑定待核 | **C/P** `A+R` 通用入场/音乐与动画事件；脚本直发事件另核 |
| 战斗 N2 | **A/P** `E+B` AIActor 身体动作、姿态、显隐和生命值；不含任意附属驱动 | **A/P** `C+E+MF` 铃铛替身、倒计时子对象 | **A/P** `MF+P` 弹尾和倒计时表现；地雷转敌人另见 #59 | **U/U** `R` 本 Boss 的独立灯光/屏幕效果待核 | **C/P** `B` Boss 血条；战斗中特殊缩放/锁镜头另核 | **C/P** `A+R` 动画事件/房间战斗音乐；专属脚本发声不自动覆盖 |
| 转阶段 N3 | **A/P** `E+B` 本体隐藏/返回，属于攻击状态 | **A/U** `C+E` 铃铛创建、选中与销毁的完整身份接线 | **C/P** `MF` 倒计时/尾迹跟随该次实际对象 | **U/U** `R` 转阶段灯光/屏幕效果适用性待核 | **U/U** `B` 转阶段镜头/UI 适用性待核 | **U/U** `A+R` 转阶段音效/音乐适用性待核 |
| 死亡 N4 | **C/P** `E+D` 普通死亡或手动死亡分支须核对真实控制器 | **C/U** `C+E` 死于 shell game 时替身清理 | **A/P** `MF` 活跃拖尾与倒计时退休 | **U/U** `R` 死亡灯光/震屏/淡出不能套用枪龙 DV | **C/P** `B` Boss 血条退休；死亡专用镜头不由此证明 | **C/U** `A+R` HealthHaver 及脚本死亡音效/音乐；四音频 callsite 并非全局捕获 |
| 退场 N5 | **C/P** `E+D` 实体退休/尸体末态；不是所有原生退场动画已回放 | **C/U** `E+C` 清房后铃铛/替身不得残留 | **U/U** `D` 离体粒子/拖尾消散和材质恢复待核 | **U/U** `R` 环境、灯光、后处理复原待核 | **C/R** `B+R+F` 血条/房间出口有通道；具体退场镜头/UI 生命周期待核 | **C/P** `R+A` 清房音乐通知存在；遗留循环/专曲停止待核 |

原生来源按行关联到该行六格；U 格只有检索上下文，不因此变成已确认机制。
- N1：`decompiled/GenericIntroDoer.cs:532`
- N2：`decompiled/AIAnimator.cs:344`；`decompiled/HealthHaver.cs:385`；`decompiled/MineFlayerShellGameBehavior.cs:8`
- N3：`decompiled/MineFlayerShellGameBehavior.cs:8`
- N4：`decompiled/HealthHaver.cs:817`；`decompiled/HealthHaver.cs:1305`；`decompiled/MineFlayerShellGameBehavior.cs:8`
- N5：`decompiled/HealthHaver.cs:1305`；`decompiled/MineFlayerShellGameBehavior.cs:8`

### 相关实现

- `A` 编排音频事件：0xBF/0xC0 捕获/可靠投递/播放；仅挂 tk2d ProcessEvents、WarpClipToLocalTime、AIActor.HandleAnimationEvent、AudioAnimatorListener.HandleAnimationEvent 四处。不是全局 PostEvent 钩子，脚本直发和阶段音乐须另核；ACK 不等于实际发声。 来源：`src/EtgMultiplayerAuthoredAudioCapture.cs:75`；`src/EtgMultiplayerAuthoredAudioDelivery.cs:9`；`src/EtgMultiplayerAuthoredAudioPlayback.cs:1`
  已有测试线索（未运行）：`tests/AuthoredAudioCaptureTests.cs`、`tests/AuthoredAudioWorldRouteTests.cs`、`tests/AuthoredAudioPlaybackTests.cs`。

- `B` Boss 状态/集结：0x70/104B 的健康、显隐、颜色、高度、intro phase、Boss 卡/血条及入场镜头；0x75/0x76 集结。根位置属 E。客户端不执行原生 intro 生命周期，不能指望 SpecificIntro 自动补效果。 来源：`src/EtgMultiplayerBosses.cs:13`；`src/EtgMultiplayerBosses.cs:62`；`src/EtgMultiplayerBosses.cs:546`；`src/EtgMultiplayerBosses.cs:573`；`src/EtgMultiplayerBossAssembly.cs:13`；`src/EtgMultiplayerBossAssembly.cs:162`
  已有测试线索（未运行）：`tests/BossBarTests.cs`、`tests/BossIntroMinimapTests.cs`、`tests/BossAssemblyRuntimeTests.cs`、`tests/FourPlayerBossCasesScenario.cs`。

- `C` 白名单 Boss 子精灵：0xAD；BulletKingIntro、四个指定 GUID、DoorMimic、普通 DraGunIntro、HighPriest、TankTreader、Statue 条件白名单。采样子精灵位置/帧/显隐/颜色及有限材质，不是任意粒子/模型/灯光通道。 来源：`src/EtgMultiplayerBossChildren.cs:59`；`src/EtgMultiplayerBossChildren.cs:166`；`src/EtgMultiplayerBossChildren.cs:281`；`src/EtgMultiplayerBossChildren.cs:403`；`src/EtgMultiplayerBossChildrenWire.cs:8`
  已有测试线索（未运行）：`tests/BossChildrenCoverageTests.cs`、`tests/BossChildMaterialTests.cs`、`tests/BossChildrenWireTests.cs`。

- `D` 敌人死亡/手动死亡演出：0x1A/0xA4 终态与手动演出白名单：BulletKing、Blobulord、Helicopter、TankTreader、Bunker、Gunon、Meduzi、DemonWall、GiantPowderSkull、Infinilich。反射调用和 watchdog 不证明每段原生副作用可安全完整回放。 来源：`src/EtgMultiplayerDeathStreamWire.cs:22`；`src/EtgMultiplayerBossDeath.cs:32`；`src/EtgMultiplayerBossDeath.cs:110`
  已有测试线索（未运行）：`tests/BossCoopDeathTests.cs`、`tests/BossPresentationLifetimeTests.cs`。

- `E` 敌人身体/出生/退休：0x10 姿态/影子帧、0x13 出生、0x11 移除及副本武器/手/剪影显隐处理；只证明相关 AIActor 展示通道存在，不包含任意脚本、Unity Animation 骨架或独立 UI。 来源：`src/EtgMultiplayerMod.cs:57`；`src/EtgMultiplayerMod.cs:79`；`src/EtgMultiplayerMod.cs:83`；`src/EtgMultiplayerEnemyVisuals.cs:310`；`src/EtgMultiplayerEnemyVisuals.cs:338`
  已有测试线索（未运行）：`tests/BossRuntimeTests.cs`。

- `F` 路线/出口/团队结算：0x0B/0x0C 换层、出口门禁和团队结算；Past 场景有目的地支持，但 END_TIMES 的 Ark 被替换为团队胜利，不执行原生 Clockhair/Past 流程。路线可描述不代表 Past Boss 演出已支持。 来源：`src/EtgMultiplayerFloors.cs:12`；`src/EtgMultiplayerFloors.cs:49`；`src/EtgMultiplayerFloors.cs:109`；`src/EtgMultiplayerExits.cs:27`；`src/EtgMultiplayerTeamSettlement.cs:31`
  已有测试线索（未运行）：`tests/ArkSettlementTests.cs`、`tests/BossRushFloorTests.cs`、`tests/BossRushVictoryTests.cs`。

- `MF` Mine Flayer 倒计时/拖尾：已有倒计时与 0xBC 原生拖尾采样/回放；铃铛替身的身份、显隐及完整生命周期须独立核对。 来源：`src/EtgMultiplayerMineFlayerVisuals.cs:1`；`src/EtgMultiplayerMineFlayerTrailWire.cs:11`；`src/EtgMultiplayerMineFlayerTrailVisual.cs:1`
  已有测试线索（未运行）：`tests/MineFlayerCountdownTests.cs`、`tests/MineFlayerTrailTests.cs`。

- `P` 弹幕/光束及既有专项：世界弹体、玩家弹体/网格、SkyRocket 等已有独立通道；具体轨迹与阵列由 #23 及现有实例票追踪。本矩阵只记录 Boss 表现关联，不据弹体存在推导周边演出通过。 来源：`src/EtgMultiplayerProjectiles.cs:548`；`src/EtgMultiplayerProjectiles.cs:1104`；`src/EtgMultiplayerPlayerShots.cs:315`；`src/EtgMultiplayerPlayerMeshes.cs:242`；`src/EtgMultiplayerRocketSync.cs:132`

- `R` 房间表现/灯光/音乐：0x74 房间状态与 0xB8 灯光快照；水面/黑房/清房和 RoomMusic 通知已有实现。它们不是所有 AdditionalBraveLight、Pixelator 后处理、震屏或 Boss 专曲的通用同步。 来源：`src/EtgMultiplayerRooms.cs:13`；`src/EtgMultiplayerRoomLighting.cs:19`；`src/EtgMultiplayerRoomLightingWire.cs:8`；`src/EtgMultiplayerRoomDarkness.cs:7`；`src/EtgMultiplayerRoomMusic.cs:93`；`src/EtgMultiplayerRoomPresentation.cs:405`
  已有测试线索（未运行）：`tests/RoomDarknessTests.cs`、`tests/RoomLightingIntegrationTests.cs`。

## 坦克 Treadnaught：炮塔、驾驶员、舱盖与排气

条目：`treadnaught`。路线：普通三层。

资源绑定：TankTreaderIntroDoer/Controller/DeathController。

C 有明确 TankTreaderController 白名单，D 有死亡回放；排气是独立粒子，不是炮塔子精灵。

关联：#13、#14、#15、#60。这些是引用关系，不是给 #23/#25 新增阻塞依赖。

### treadnaught-normal / 普通 Treadnaught

独立测试 ID：`boss-presentation/treadnaught-normal`；`planned_not_implemented`。

| 阶段 | 身体动画 | 附属对象 | 粒子/拖尾/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐 |
| --- | --- | --- | --- | --- | --- | --- |
| 入场 N1 | **C/P** `E+B` 实际绑定 Generic/SpecificIntro 后的根精灵、显隐、入场相位 | **A/P** `C` 坦克/炮塔/驾驶员入场子对象 | **A/U** `C` 原生排气/烟雾粒子装配 | **U/U** `R` 专属灯光、震屏、后处理未在此默认项确认 | **C/P** `B` GenericIntro 的卡片、锁输入、镜头与 HUD；具体绑定待核 | **C/P** `A+R` 通用入场/音乐与动画事件；脚本直发事件另核 |
| 战斗 N2 | **A/P** `E+B` AIActor 身体动作、姿态、显隐和生命值；不含任意附属驱动 | **A/P** `C+E` 炮塔转向、驾驶员和 PopHatch 舱盖 | **A/U** `C+P` 排气、枪口与召唤伴随表现；驻留弹另见 #60 | **U/U** `R` 本 Boss 的独立灯光/屏幕效果待核 | **C/P** `B` Boss 血条；战斗中特殊缩放/锁镜头另核 | **C/P** `A+R` 动画事件/房间战斗音乐；专属脚本发声不自动覆盖 |
| 转阶段 N3 | **U/U** `E+B` 未确认独立形态转换；攻击内状态切换不自动称多阶段 Boss | **U/U** `C+E` 转阶段附属对象适用性待核 | **U/U** `C` 转阶段特效适用性待核 | **U/U** `R` 转阶段灯光/屏幕效果适用性待核 | **U/U** `B` 转阶段镜头/UI 适用性待核 | **U/U** `A+R` 转阶段音效/音乐适用性待核 |
| 死亡 N4 | **A/P** `D` 坦克死亡序列 | **A/P** `D+C` 舱盖/炮塔碎屑 | **A/P** `D` 连续爆炸、烟和碎片 | **U/U** `R` 死亡灯光/震屏/淡出不能套用枪龙 DV | **C/P** `B` Boss 血条退休；死亡专用镜头不由此证明 | **C/U** `A+R` HealthHaver 及脚本死亡音效/音乐；四音频 callsite 并非全局捕获 |
| 退场 N5 | **C/P** `E+D` 实体退休/尸体末态；不是所有原生退场动画已回放 | **U/U** `C+E` 遗留对象、奖励关联物及其回收待核 | **A/U** `D` 独立排气/死亡烟最终消散与停止 | **U/U** `R` 环境、灯光、后处理复原待核 | **C/R** `B+R+F` 血条/房间出口有通道；具体退场镜头/UI 生命周期待核 | **C/P** `R+A` 清房音乐通知存在；遗留循环/专曲停止待核 |

原生来源按行关联到该行六格；U 格只有检索上下文，不因此变成已确认机制。
- N1：`decompiled/GenericIntroDoer.cs:532`；`decompiled/TankTreaderIntroDoer.cs:79`
- N2：`decompiled/AIAnimator.cs:344`；`decompiled/HealthHaver.cs:385`；`decompiled/TankTreaderController.cs:42`；`decompiled/TankTreaderController.cs:107`
- N3：本条尚未确认原生来源；保持 U，不按 N/A 排除。
- N4：`decompiled/HealthHaver.cs:817`；`decompiled/HealthHaver.cs:1305`；`decompiled/TankTreaderDeathController.cs:60`
- N5：`decompiled/HealthHaver.cs:1305`；`decompiled/TankTreaderDeathController.cs:60`

### 相关实现

- `A` 编排音频事件：0xBF/0xC0 捕获/可靠投递/播放；仅挂 tk2d ProcessEvents、WarpClipToLocalTime、AIActor.HandleAnimationEvent、AudioAnimatorListener.HandleAnimationEvent 四处。不是全局 PostEvent 钩子，脚本直发和阶段音乐须另核；ACK 不等于实际发声。 来源：`src/EtgMultiplayerAuthoredAudioCapture.cs:75`；`src/EtgMultiplayerAuthoredAudioDelivery.cs:9`；`src/EtgMultiplayerAuthoredAudioPlayback.cs:1`
  已有测试线索（未运行）：`tests/AuthoredAudioCaptureTests.cs`、`tests/AuthoredAudioWorldRouteTests.cs`、`tests/AuthoredAudioPlaybackTests.cs`。

- `B` Boss 状态/集结：0x70/104B 的健康、显隐、颜色、高度、intro phase、Boss 卡/血条及入场镜头；0x75/0x76 集结。根位置属 E。客户端不执行原生 intro 生命周期，不能指望 SpecificIntro 自动补效果。 来源：`src/EtgMultiplayerBosses.cs:13`；`src/EtgMultiplayerBosses.cs:62`；`src/EtgMultiplayerBosses.cs:546`；`src/EtgMultiplayerBosses.cs:573`；`src/EtgMultiplayerBossAssembly.cs:13`；`src/EtgMultiplayerBossAssembly.cs:162`
  已有测试线索（未运行）：`tests/BossBarTests.cs`、`tests/BossIntroMinimapTests.cs`、`tests/BossAssemblyRuntimeTests.cs`、`tests/FourPlayerBossCasesScenario.cs`。

- `C` 白名单 Boss 子精灵：0xAD；BulletKingIntro、四个指定 GUID、DoorMimic、普通 DraGunIntro、HighPriest、TankTreader、Statue 条件白名单。采样子精灵位置/帧/显隐/颜色及有限材质，不是任意粒子/模型/灯光通道。 来源：`src/EtgMultiplayerBossChildren.cs:59`；`src/EtgMultiplayerBossChildren.cs:166`；`src/EtgMultiplayerBossChildren.cs:281`；`src/EtgMultiplayerBossChildren.cs:403`；`src/EtgMultiplayerBossChildrenWire.cs:8`
  已有测试线索（未运行）：`tests/BossChildrenCoverageTests.cs`、`tests/BossChildMaterialTests.cs`、`tests/BossChildrenWireTests.cs`。

- `D` 敌人死亡/手动死亡演出：0x1A/0xA4 终态与手动演出白名单：BulletKing、Blobulord、Helicopter、TankTreader、Bunker、Gunon、Meduzi、DemonWall、GiantPowderSkull、Infinilich。反射调用和 watchdog 不证明每段原生副作用可安全完整回放。 来源：`src/EtgMultiplayerDeathStreamWire.cs:22`；`src/EtgMultiplayerBossDeath.cs:32`；`src/EtgMultiplayerBossDeath.cs:110`
  已有测试线索（未运行）：`tests/BossCoopDeathTests.cs`、`tests/BossPresentationLifetimeTests.cs`。

- `E` 敌人身体/出生/退休：0x10 姿态/影子帧、0x13 出生、0x11 移除及副本武器/手/剪影显隐处理；只证明相关 AIActor 展示通道存在，不包含任意脚本、Unity Animation 骨架或独立 UI。 来源：`src/EtgMultiplayerMod.cs:57`；`src/EtgMultiplayerMod.cs:79`；`src/EtgMultiplayerMod.cs:83`；`src/EtgMultiplayerEnemyVisuals.cs:310`；`src/EtgMultiplayerEnemyVisuals.cs:338`
  已有测试线索（未运行）：`tests/BossRuntimeTests.cs`。

- `F` 路线/出口/团队结算：0x0B/0x0C 换层、出口门禁和团队结算；Past 场景有目的地支持，但 END_TIMES 的 Ark 被替换为团队胜利，不执行原生 Clockhair/Past 流程。路线可描述不代表 Past Boss 演出已支持。 来源：`src/EtgMultiplayerFloors.cs:12`；`src/EtgMultiplayerFloors.cs:49`；`src/EtgMultiplayerFloors.cs:109`；`src/EtgMultiplayerExits.cs:27`；`src/EtgMultiplayerTeamSettlement.cs:31`
  已有测试线索（未运行）：`tests/ArkSettlementTests.cs`、`tests/BossRushFloorTests.cs`、`tests/BossRushVictoryTests.cs`。

- `P` 弹幕/光束及既有专项：世界弹体、玩家弹体/网格、SkyRocket 等已有独立通道；具体轨迹与阵列由 #23 及现有实例票追踪。本矩阵只记录 Boss 表现关联，不据弹体存在推导周边演出通过。 来源：`src/EtgMultiplayerProjectiles.cs:548`；`src/EtgMultiplayerProjectiles.cs:1104`；`src/EtgMultiplayerPlayerShots.cs:315`；`src/EtgMultiplayerPlayerMeshes.cs:242`；`src/EtgMultiplayerRocketSync.cs:132`

- `R` 房间表现/灯光/音乐：0x74 房间状态与 0xB8 灯光快照；水面/黑房/清房和 RoomMusic 通知已有实现。它们不是所有 AdditionalBraveLight、Pixelator 后处理、震屏或 Boss 专曲的通用同步。 来源：`src/EtgMultiplayerRooms.cs:13`；`src/EtgMultiplayerRoomLighting.cs:19`；`src/EtgMultiplayerRoomLightingWire.cs:8`；`src/EtgMultiplayerRoomDarkness.cs:7`；`src/EtgMultiplayerRoomMusic.cs:93`；`src/EtgMultiplayerRoomPresentation.cs:405`
  已有测试线索（未运行）：`tests/RoomDarknessTests.cs`、`tests/RoomLightingIntegrationTests.cs`。

## 大祭司 High Priest：独立头部、项链与黑房状态

条目：`high-priest`。路线：普通四层。

资源绑定：HighPriestIntroDoer / HighPriestMergoBehavior。

C 的 HighPriest 专用子来源包含项链；R 黑房恢复已存在，但不等同整个 Mergo 演出通过。

关联：#13、#14、#15。这些是引用关系，不是给 #23/#25 新增阻塞依赖。

### high-priest-normal / 普通大祭司（含 Mergo）

独立测试 ID：`boss-presentation/high-priest-normal`；`planned_not_implemented`。

| 阶段 | 身体动画 | 附属对象 | 粒子/拖尾/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐 |
| --- | --- | --- | --- | --- | --- | --- |
| 入场 N1 | **C/P** `E+B` 实际绑定 Generic/SpecificIntro 后的根精灵、显隐、入场相位 | **A/P** `C` 独立 head/项链子对象 | **U/U** `C` 独立粒子、拖尾、材质未在此默认项确认 | **U/U** `R` 专属灯光、震屏、后处理未在此默认项确认 | **C/P** `B` GenericIntro 的卡片、锁输入、镜头与 HUD；具体绑定待核 | **C/P** `A+R` 通用入场/音乐与动画事件；脚本直发事件另核 |
| 战斗 N2 | **A/P** `E+B` AIActor 身体动作、姿态、显隐和生命值；不含任意附属驱动 | **A/P** `C` 项链、头部等跟随显隐 | **U/U** `P+C` 弹体可见不等于非弹体特效完整 | **A/P** `R` Mergo 黑房 | **C/P** `B` Boss 血条；战斗中特殊缩放/锁镜头另核 | **C/P** `A+R` 动画事件/房间战斗音乐；专属脚本发声不自动覆盖 |
| 转阶段 N3 | **A/P** `E+B` 消失/返回属于攻击子状态 | **A/P** `C` 子对象随本体同步显隐 | **U/U** `C` 转阶段特效适用性待核 | **A/P** `R` 黑房进入/退出 | **U/U** `B` 转阶段镜头/UI 适用性待核 | **U/U** `A+R` 转阶段音效/音乐适用性待核 |
| 死亡 N4 | **C/P** `E+D` 普通死亡或手动死亡分支须核对真实控制器 | **U/U** `D+C` 碎片、死亡替身、附属对象退休待核 | **U/U** `D` 独立死亡粒子/材质待核 | **U/U** `R` 死亡灯光/震屏/淡出不能套用枪龙 DV | **C/P** `B` Boss 血条退休；死亡专用镜头不由此证明 | **C/U** `A+R` HealthHaver 及脚本死亡音效/音乐；四音频 callsite 并非全局捕获 |
| 退场 N5 | **C/P** `E+D` 实体退休/尸体末态；不是所有原生退场动画已回放 | **U/U** `C+E` 遗留对象、奖励关联物及其回收待核 | **U/U** `D` 离体粒子/拖尾消散和材质恢复待核 | **A/P** `R` 清房后的黑暗复原 | **C/R** `B+R+F` 血条/房间出口有通道；具体退场镜头/UI 生命周期待核 | **C/P** `R+A` 清房音乐通知存在；遗留循环/专曲停止待核 |

原生来源按行关联到该行六格；U 格只有检索上下文，不因此变成已确认机制。
- N1：`decompiled/GenericIntroDoer.cs:532`；`decompiled/HighPriestIntroDoer.cs:44`
- N2：`decompiled/AIAnimator.cs:344`；`decompiled/HealthHaver.cs:385`；`decompiled/HighPriestMergoBehavior.cs:7`
- N3：`decompiled/HighPriestMergoBehavior.cs:7`
- N4：`decompiled/HealthHaver.cs:817`；`decompiled/HealthHaver.cs:1305`
- N5：`decompiled/HealthHaver.cs:1305`；`decompiled/HighPriestMergoBehavior.cs:7`

### 相关实现

- `A` 编排音频事件：0xBF/0xC0 捕获/可靠投递/播放；仅挂 tk2d ProcessEvents、WarpClipToLocalTime、AIActor.HandleAnimationEvent、AudioAnimatorListener.HandleAnimationEvent 四处。不是全局 PostEvent 钩子，脚本直发和阶段音乐须另核；ACK 不等于实际发声。 来源：`src/EtgMultiplayerAuthoredAudioCapture.cs:75`；`src/EtgMultiplayerAuthoredAudioDelivery.cs:9`；`src/EtgMultiplayerAuthoredAudioPlayback.cs:1`
  已有测试线索（未运行）：`tests/AuthoredAudioCaptureTests.cs`、`tests/AuthoredAudioWorldRouteTests.cs`、`tests/AuthoredAudioPlaybackTests.cs`。

- `B` Boss 状态/集结：0x70/104B 的健康、显隐、颜色、高度、intro phase、Boss 卡/血条及入场镜头；0x75/0x76 集结。根位置属 E。客户端不执行原生 intro 生命周期，不能指望 SpecificIntro 自动补效果。 来源：`src/EtgMultiplayerBosses.cs:13`；`src/EtgMultiplayerBosses.cs:62`；`src/EtgMultiplayerBosses.cs:546`；`src/EtgMultiplayerBosses.cs:573`；`src/EtgMultiplayerBossAssembly.cs:13`；`src/EtgMultiplayerBossAssembly.cs:162`
  已有测试线索（未运行）：`tests/BossBarTests.cs`、`tests/BossIntroMinimapTests.cs`、`tests/BossAssemblyRuntimeTests.cs`、`tests/FourPlayerBossCasesScenario.cs`。

- `C` 白名单 Boss 子精灵：0xAD；BulletKingIntro、四个指定 GUID、DoorMimic、普通 DraGunIntro、HighPriest、TankTreader、Statue 条件白名单。采样子精灵位置/帧/显隐/颜色及有限材质，不是任意粒子/模型/灯光通道。 来源：`src/EtgMultiplayerBossChildren.cs:59`；`src/EtgMultiplayerBossChildren.cs:166`；`src/EtgMultiplayerBossChildren.cs:281`；`src/EtgMultiplayerBossChildren.cs:403`；`src/EtgMultiplayerBossChildrenWire.cs:8`
  已有测试线索（未运行）：`tests/BossChildrenCoverageTests.cs`、`tests/BossChildMaterialTests.cs`、`tests/BossChildrenWireTests.cs`。

- `D` 敌人死亡/手动死亡演出：0x1A/0xA4 终态与手动演出白名单：BulletKing、Blobulord、Helicopter、TankTreader、Bunker、Gunon、Meduzi、DemonWall、GiantPowderSkull、Infinilich。反射调用和 watchdog 不证明每段原生副作用可安全完整回放。 来源：`src/EtgMultiplayerDeathStreamWire.cs:22`；`src/EtgMultiplayerBossDeath.cs:32`；`src/EtgMultiplayerBossDeath.cs:110`
  已有测试线索（未运行）：`tests/BossCoopDeathTests.cs`、`tests/BossPresentationLifetimeTests.cs`。

- `E` 敌人身体/出生/退休：0x10 姿态/影子帧、0x13 出生、0x11 移除及副本武器/手/剪影显隐处理；只证明相关 AIActor 展示通道存在，不包含任意脚本、Unity Animation 骨架或独立 UI。 来源：`src/EtgMultiplayerMod.cs:57`；`src/EtgMultiplayerMod.cs:79`；`src/EtgMultiplayerMod.cs:83`；`src/EtgMultiplayerEnemyVisuals.cs:310`；`src/EtgMultiplayerEnemyVisuals.cs:338`
  已有测试线索（未运行）：`tests/BossRuntimeTests.cs`。

- `F` 路线/出口/团队结算：0x0B/0x0C 换层、出口门禁和团队结算；Past 场景有目的地支持，但 END_TIMES 的 Ark 被替换为团队胜利，不执行原生 Clockhair/Past 流程。路线可描述不代表 Past Boss 演出已支持。 来源：`src/EtgMultiplayerFloors.cs:12`；`src/EtgMultiplayerFloors.cs:49`；`src/EtgMultiplayerFloors.cs:109`；`src/EtgMultiplayerExits.cs:27`；`src/EtgMultiplayerTeamSettlement.cs:31`
  已有测试线索（未运行）：`tests/ArkSettlementTests.cs`、`tests/BossRushFloorTests.cs`、`tests/BossRushVictoryTests.cs`。

- `P` 弹幕/光束及既有专项：世界弹体、玩家弹体/网格、SkyRocket 等已有独立通道；具体轨迹与阵列由 #23 及现有实例票追踪。本矩阵只记录 Boss 表现关联，不据弹体存在推导周边演出通过。 来源：`src/EtgMultiplayerProjectiles.cs:548`；`src/EtgMultiplayerProjectiles.cs:1104`；`src/EtgMultiplayerPlayerShots.cs:315`；`src/EtgMultiplayerPlayerMeshes.cs:242`；`src/EtgMultiplayerRocketSync.cs:132`

- `R` 房间表现/灯光/音乐：0x74 房间状态与 0xB8 灯光快照；水面/黑房/清房和 RoomMusic 通知已有实现。它们不是所有 AdditionalBraveLight、Pixelator 后处理、震屏或 Boss 专曲的通用同步。 来源：`src/EtgMultiplayerRooms.cs:13`；`src/EtgMultiplayerRoomLighting.cs:19`；`src/EtgMultiplayerRoomLightingWire.cs:8`；`src/EtgMultiplayerRoomDarkness.cs:7`；`src/EtgMultiplayerRoomMusic.cs:93`；`src/EtgMultiplayerRoomPresentation.cs:405`
  已有测试线索（未运行）：`tests/RoomDarknessTests.cs`、`tests/RoomLightingIntegrationTests.cs`。

## 杀戮石柱 Kill Pillars：四体到最后 Kali 的级别与眼尾

条目：`kill-pillars`。路线：普通四层。

资源绑定：BossStatuesIntroDoer、BossStatueController；四个雕像为独立子 actor，Mod 提供 etgm-statue 合成身份。

每个存活数独立选择；LevelData 的实值及最后存活哪一雕像仍需绑定。ST/C 已有眼睛、尾迹、落地/攻击子来源。

关联：#13、#14、#15。这些是引用关系，不是给 #23/#25 新增阻塞依赖。

### pillars-four / 四雕像初始

独立测试 ID：`boss-presentation/pillars-four`；`planned_not_implemented`。

| 阶段 | 身体动画 | 附属对象 | 粒子/拖尾/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐 |
| --- | --- | --- | --- | --- | --- | --- |
| 入场 N1 | **C/P** `E+B` 实际绑定 Generic/SpecificIntro 后的根精灵、显隐、入场相位 | **A/P** `C+ST` 四体、鬼魂、眼睛和落地子对象 | **A/P** `ST+C` 眼睛、尘土和落地效果 | **A/U** `R` 入场/落地震屏 | **C/P** `B` GenericIntro 的卡片、锁输入、镜头与 HUD；具体绑定待核 | **C/P** `A+R` 通用入场/音乐与动画事件；脚本直发事件另核 |
| 战斗 N2 | **A/P** `E+ST` 四种身份各自运动/动画 | **A/P** `C+ST` 眼睛与攻击/落地子对象 | **A/P** `ST` 随当前 LevelData 的眼睛拖尾 | **U/U** `R` 本 Boss 的独立灯光/屏幕效果待核 | **C/P** `B` Boss 血条；战斗中特殊缩放/锁镜头另核 | **C/P** `A+R` 动画事件/房间战斗音乐；专属脚本发声不自动覆盖 |
| 转阶段 N3 | **A/P** `E+B+ST` 一个死亡后其余 LevelUpCR，最后进入 Kali | **A/P** `C+ST` 死亡体退休与存活体身份不串 | **A/P** `ST` 各级眼睛/拖尾变化 | **C/U** `R` 级别切换的震屏/闪光需资源核对 | **A/P** `B` 存活体/共享 Boss 血条更新，不重播完整入场卡 | **C/U** `A+R` LevelUp/落地音效按事件源核对 |
| 死亡 N4 | **A/P** `E+D` 雕像逐体死亡 | **U/U** `D+C` 碎片、死亡替身、附属对象退休待核 | **A/P** `ST+C` 眼睛/拖尾随对应雕像结束 | **U/U** `R` 死亡灯光/震屏/淡出不能套用枪龙 DV | **C/P** `B` Boss 血条退休；死亡专用镜头不由此证明 | **C/U** `A+R` HealthHaver 及脚本死亡音效/音乐；四音频 callsite 并非全局捕获 |
| 退场 N5 | **C/P** `E+D` 实体退休/尸体末态；不是所有原生退场动画已回放 | **A/P** `C+ST` 最后一体及独立 eye/trail 回收 | **U/U** `D` 离体粒子/拖尾消散和材质恢复待核 | **U/U** `R` 环境、灯光、后处理复原待核 | **A/P** `B+R` 最后一体死亡才清房/结束血条 | **C/P** `R+A` 清房音乐通知存在；遗留循环/专曲停止待核 |

原生来源按行关联到该行六格；U 格只有检索上下文，不因此变成已确认机制。
- N1：`decompiled/GenericIntroDoer.cs:532`；`decompiled/BossStatuesIntroDoer.cs:1`
- N2：`decompiled/AIAnimator.cs:344`；`decompiled/HealthHaver.cs:385`；`decompiled/BossStatueController.cs:173`；`decompiled/BossStatueController.cs:191`
- N3：`decompiled/BossStatueController.cs:312`
- N4：`decompiled/HealthHaver.cs:817`；`decompiled/HealthHaver.cs:1305`；`decompiled/BossStatueDeathController.cs:1`
- N5：`decompiled/HealthHaver.cs:1305`；`decompiled/BossStatueDeathController.cs:1`

### pillars-three / 三雕像存活

独立测试 ID：`boss-presentation/pillars-three`；`planned_not_implemented`。

| 阶段 | 身体动画 | 附属对象 | 粒子/拖尾/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐 |
| --- | --- | --- | --- | --- | --- | --- |
| 入场 N1 | **A/P** `E+B+ST` 进入该形态，承接转阶段：一个死亡后其余 LevelUpCR，最后进入 Kali | **A/P** `C+ST` 死亡体退休与存活体身份不串 | **A/P** `ST` 各级眼睛/拖尾变化 | **C/U** `R` 级别切换的震屏/闪光需资源核对 | **A/P** `B` 存活体/共享 Boss 血条更新，不重播完整入场卡 | **C/U** `A+R` LevelUp/落地音效按事件源核对 |
| 战斗 N2 | **A/P** `E+ST` 四种身份各自运动/动画 | **A/P** `C+ST` 眼睛与攻击/落地子对象 | **A/P** `ST` 随当前 LevelData 的眼睛拖尾 | **U/U** `R` 本 Boss 的独立灯光/屏幕效果待核 | **C/P** `B` Boss 血条；战斗中特殊缩放/锁镜头另核 | **C/P** `A+R` 动画事件/房间战斗音乐；专属脚本发声不自动覆盖 |
| 转阶段 N3 | **A/P** `E+B+ST` 一个死亡后其余 LevelUpCR，最后进入 Kali | **A/P** `C+ST` 死亡体退休与存活体身份不串 | **A/P** `ST` 各级眼睛/拖尾变化 | **C/U** `R` 级别切换的震屏/闪光需资源核对 | **A/P** `B` 存活体/共享 Boss 血条更新，不重播完整入场卡 | **C/U** `A+R` LevelUp/落地音效按事件源核对 |
| 死亡 N4 | **A/P** `E+D` 雕像逐体死亡 | **U/U** `D+C` 碎片、死亡替身、附属对象退休待核 | **A/P** `ST+C` 眼睛/拖尾随对应雕像结束 | **U/U** `R` 死亡灯光/震屏/淡出不能套用枪龙 DV | **C/P** `B` Boss 血条退休；死亡专用镜头不由此证明 | **C/U** `A+R` HealthHaver 及脚本死亡音效/音乐；四音频 callsite 并非全局捕获 |
| 退场 N5 | **C/P** `E+D` 实体退休/尸体末态；不是所有原生退场动画已回放 | **A/P** `C+ST` 最后一体及独立 eye/trail 回收 | **U/U** `D` 离体粒子/拖尾消散和材质恢复待核 | **U/U** `R` 环境、灯光、后处理复原待核 | **A/P** `B+R` 最后一体死亡才清房/结束血条 | **C/P** `R+A` 清房音乐通知存在；遗留循环/专曲停止待核 |

原生来源按行关联到该行六格；U 格只有检索上下文，不因此变成已确认机制。
- N1：`decompiled/BossStatueController.cs:312`
- N2：`decompiled/AIAnimator.cs:344`；`decompiled/HealthHaver.cs:385`；`decompiled/BossStatueController.cs:173`；`decompiled/BossStatueController.cs:191`
- N3：`decompiled/BossStatueController.cs:312`
- N4：`decompiled/HealthHaver.cs:817`；`decompiled/HealthHaver.cs:1305`；`decompiled/BossStatueDeathController.cs:1`
- N5：`decompiled/HealthHaver.cs:1305`；`decompiled/BossStatueDeathController.cs:1`

### pillars-two / 两雕像存活

独立测试 ID：`boss-presentation/pillars-two`；`planned_not_implemented`。

| 阶段 | 身体动画 | 附属对象 | 粒子/拖尾/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐 |
| --- | --- | --- | --- | --- | --- | --- |
| 入场 N1 | **A/P** `E+B+ST` 进入该形态，承接转阶段：一个死亡后其余 LevelUpCR，最后进入 Kali | **A/P** `C+ST` 死亡体退休与存活体身份不串 | **A/P** `ST` 各级眼睛/拖尾变化 | **C/U** `R` 级别切换的震屏/闪光需资源核对 | **A/P** `B` 存活体/共享 Boss 血条更新，不重播完整入场卡 | **C/U** `A+R` LevelUp/落地音效按事件源核对 |
| 战斗 N2 | **A/P** `E+ST` 四种身份各自运动/动画 | **A/P** `C+ST` 眼睛与攻击/落地子对象 | **A/P** `ST` 随当前 LevelData 的眼睛拖尾 | **U/U** `R` 本 Boss 的独立灯光/屏幕效果待核 | **C/P** `B` Boss 血条；战斗中特殊缩放/锁镜头另核 | **C/P** `A+R` 动画事件/房间战斗音乐；专属脚本发声不自动覆盖 |
| 转阶段 N3 | **A/P** `E+B+ST` 一个死亡后其余 LevelUpCR，最后进入 Kali | **A/P** `C+ST` 死亡体退休与存活体身份不串 | **A/P** `ST` 各级眼睛/拖尾变化 | **C/U** `R` 级别切换的震屏/闪光需资源核对 | **A/P** `B` 存活体/共享 Boss 血条更新，不重播完整入场卡 | **C/U** `A+R` LevelUp/落地音效按事件源核对 |
| 死亡 N4 | **A/P** `E+D` 雕像逐体死亡 | **U/U** `D+C` 碎片、死亡替身、附属对象退休待核 | **A/P** `ST+C` 眼睛/拖尾随对应雕像结束 | **U/U** `R` 死亡灯光/震屏/淡出不能套用枪龙 DV | **C/P** `B` Boss 血条退休；死亡专用镜头不由此证明 | **C/U** `A+R` HealthHaver 及脚本死亡音效/音乐；四音频 callsite 并非全局捕获 |
| 退场 N5 | **C/P** `E+D` 实体退休/尸体末态；不是所有原生退场动画已回放 | **A/P** `C+ST` 最后一体及独立 eye/trail 回收 | **U/U** `D` 离体粒子/拖尾消散和材质恢复待核 | **U/U** `R` 环境、灯光、后处理复原待核 | **A/P** `B+R` 最后一体死亡才清房/结束血条 | **C/P** `R+A` 清房音乐通知存在；遗留循环/专曲停止待核 |

原生来源按行关联到该行六格；U 格只有检索上下文，不因此变成已确认机制。
- N1：`decompiled/BossStatueController.cs:312`
- N2：`decompiled/AIAnimator.cs:344`；`decompiled/HealthHaver.cs:385`；`decompiled/BossStatueController.cs:173`；`decompiled/BossStatueController.cs:191`
- N3：`decompiled/BossStatueController.cs:312`
- N4：`decompiled/HealthHaver.cs:817`；`decompiled/HealthHaver.cs:1305`；`decompiled/BossStatueDeathController.cs:1`
- N5：`decompiled/HealthHaver.cs:1305`；`decompiled/BossStatueDeathController.cs:1`

### pillars-last-kali / 最后雕像/Kali

独立测试 ID：`boss-presentation/pillars-last-kali`；`planned_not_implemented`。

| 阶段 | 身体动画 | 附属对象 | 粒子/拖尾/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐 |
| --- | --- | --- | --- | --- | --- | --- |
| 入场 N1 | **A/P** `E+B+ST` 进入该形态，承接转阶段：一个死亡后其余 LevelUpCR，最后进入 Kali | **A/P** `C+ST` 死亡体退休与存活体身份不串 | **A/P** `ST` 各级眼睛/拖尾变化 | **C/U** `R` 级别切换的震屏/闪光需资源核对 | **A/P** `B` 存活体/共享 Boss 血条更新，不重播完整入场卡 | **C/U** `A+R` LevelUp/落地音效按事件源核对 |
| 战斗 N2 | **A/P** `E+ST` 最后存活者 Kali 动作；记录具体 AK47/Shotgun/Uzi/DesertEagle 身份 | **A/P** `C+ST` 眼睛与攻击/落地子对象 | **A/P** `ST` 最后级别的 EyeTrail/落地效果，不能拿初始级别代替 | **U/U** `R` 本 Boss 的独立灯光/屏幕效果待核 | **C/P** `B` Boss 血条；战斗中特殊缩放/锁镜头另核 | **C/P** `A+R` 动画事件/房间战斗音乐；专属脚本发声不自动覆盖 |
| 转阶段 N3 | **A/P** `E+B+ST` 一个死亡后其余 LevelUpCR，最后进入 Kali | **A/P** `C+ST` 死亡体退休与存活体身份不串 | **A/P** `ST` 各级眼睛/拖尾变化 | **C/U** `R` 级别切换的震屏/闪光需资源核对 | **A/P** `B` 存活体/共享 Boss 血条更新，不重播完整入场卡 | **C/U** `A+R` LevelUp/落地音效按事件源核对 |
| 死亡 N4 | **A/P** `E+D` 雕像逐体死亡 | **U/U** `D+C` 碎片、死亡替身、附属对象退休待核 | **A/P** `ST+C` 眼睛/拖尾随对应雕像结束 | **U/U** `R` 死亡灯光/震屏/淡出不能套用枪龙 DV | **C/P** `B` Boss 血条退休；死亡专用镜头不由此证明 | **C/U** `A+R` HealthHaver 及脚本死亡音效/音乐；四音频 callsite 并非全局捕获 |
| 退场 N5 | **C/P** `E+D` 实体退休/尸体末态；不是所有原生退场动画已回放 | **A/P** `C+ST` 最后一体及独立 eye/trail 回收 | **U/U** `D` 离体粒子/拖尾消散和材质恢复待核 | **U/U** `R` 环境、灯光、后处理复原待核 | **A/P** `B+R` 最后一体死亡才清房/结束血条 | **C/P** `R+A` 清房音乐通知存在；遗留循环/专曲停止待核 |

原生来源按行关联到该行六格；U 格只有检索上下文，不因此变成已确认机制。
- N1：`decompiled/BossStatueController.cs:312`
- N2：`decompiled/AIAnimator.cs:344`；`decompiled/HealthHaver.cs:385`；`decompiled/BossStatueController.cs:173`；`decompiled/BossStatueController.cs:191`；`decompiled/BossStatueController.cs:312`；`decompiled/BossStatuesKaliSlam1.cs:1`
- N3：`decompiled/BossStatueController.cs:312`
- N4：`decompiled/HealthHaver.cs:817`；`decompiled/HealthHaver.cs:1305`；`decompiled/BossStatueDeathController.cs:1`
- N5：`decompiled/HealthHaver.cs:1305`；`decompiled/BossStatueDeathController.cs:1`

### 相关实现

- `A` 编排音频事件：0xBF/0xC0 捕获/可靠投递/播放；仅挂 tk2d ProcessEvents、WarpClipToLocalTime、AIActor.HandleAnimationEvent、AudioAnimatorListener.HandleAnimationEvent 四处。不是全局 PostEvent 钩子，脚本直发和阶段音乐须另核；ACK 不等于实际发声。 来源：`src/EtgMultiplayerAuthoredAudioCapture.cs:75`；`src/EtgMultiplayerAuthoredAudioDelivery.cs:9`；`src/EtgMultiplayerAuthoredAudioPlayback.cs:1`
  已有测试线索（未运行）：`tests/AuthoredAudioCaptureTests.cs`、`tests/AuthoredAudioWorldRouteTests.cs`、`tests/AuthoredAudioPlaybackTests.cs`。

- `B` Boss 状态/集结：0x70/104B 的健康、显隐、颜色、高度、intro phase、Boss 卡/血条及入场镜头；0x75/0x76 集结。根位置属 E。客户端不执行原生 intro 生命周期，不能指望 SpecificIntro 自动补效果。 来源：`src/EtgMultiplayerBosses.cs:13`；`src/EtgMultiplayerBosses.cs:62`；`src/EtgMultiplayerBosses.cs:546`；`src/EtgMultiplayerBosses.cs:573`；`src/EtgMultiplayerBossAssembly.cs:13`；`src/EtgMultiplayerBossAssembly.cs:162`
  已有测试线索（未运行）：`tests/BossBarTests.cs`、`tests/BossIntroMinimapTests.cs`、`tests/BossAssemblyRuntimeTests.cs`、`tests/FourPlayerBossCasesScenario.cs`。

- `C` 白名单 Boss 子精灵：0xAD；BulletKingIntro、四个指定 GUID、DoorMimic、普通 DraGunIntro、HighPriest、TankTreader、Statue 条件白名单。采样子精灵位置/帧/显隐/颜色及有限材质，不是任意粒子/模型/灯光通道。 来源：`src/EtgMultiplayerBossChildren.cs:59`；`src/EtgMultiplayerBossChildren.cs:166`；`src/EtgMultiplayerBossChildren.cs:281`；`src/EtgMultiplayerBossChildren.cs:403`；`src/EtgMultiplayerBossChildrenWire.cs:8`
  已有测试线索（未运行）：`tests/BossChildrenCoverageTests.cs`、`tests/BossChildMaterialTests.cs`、`tests/BossChildrenWireTests.cs`。

- `D` 敌人死亡/手动死亡演出：0x1A/0xA4 终态与手动演出白名单：BulletKing、Blobulord、Helicopter、TankTreader、Bunker、Gunon、Meduzi、DemonWall、GiantPowderSkull、Infinilich。反射调用和 watchdog 不证明每段原生副作用可安全完整回放。 来源：`src/EtgMultiplayerDeathStreamWire.cs:22`；`src/EtgMultiplayerBossDeath.cs:32`；`src/EtgMultiplayerBossDeath.cs:110`
  已有测试线索（未运行）：`tests/BossCoopDeathTests.cs`、`tests/BossPresentationLifetimeTests.cs`。

- `E` 敌人身体/出生/退休：0x10 姿态/影子帧、0x13 出生、0x11 移除及副本武器/手/剪影显隐处理；只证明相关 AIActor 展示通道存在，不包含任意脚本、Unity Animation 骨架或独立 UI。 来源：`src/EtgMultiplayerMod.cs:57`；`src/EtgMultiplayerMod.cs:79`；`src/EtgMultiplayerMod.cs:83`；`src/EtgMultiplayerEnemyVisuals.cs:310`；`src/EtgMultiplayerEnemyVisuals.cs:338`
  已有测试线索（未运行）：`tests/BossRuntimeTests.cs`。

- `R` 房间表现/灯光/音乐：0x74 房间状态与 0xB8 灯光快照；水面/黑房/清房和 RoomMusic 通知已有实现。它们不是所有 AdditionalBraveLight、Pixelator 后处理、震屏或 Boss 专曲的通用同步。 来源：`src/EtgMultiplayerRooms.cs:13`；`src/EtgMultiplayerRoomLighting.cs:19`；`src/EtgMultiplayerRoomLightingWire.cs:8`；`src/EtgMultiplayerRoomDarkness.cs:7`；`src/EtgMultiplayerRoomMusic.cs:93`；`src/EtgMultiplayerRoomPresentation.cs:405`
  已有测试线索（未运行）：`tests/RoomDarknessTests.cs`、`tests/RoomLightingIntegrationTests.cs`。

- `ST` Kill Pillars 身份/眼睛/拖尾：四雕像有合成敌人资源身份；0xB6 眼睛及拖尾专项与 C。不同级别、最后 Kali 形态需分别证明。 来源：`src/EtgMultiplayerEnemyResources.cs:1`；`src/EtgMultiplayerStatueEyeWire.cs:9`；`src/EtgMultiplayerStatueTrailWire.cs:77`；`src/EtgMultiplayerStatueTrail.cs:1`
  已有测试线索（未运行）：`tests/BossStatueIdentityTests.cs`、`tests/StatueTrailRuntimeTests.cs`、`tests/StatueEyeWireTests.cs`。

## 墙魔 Wallmonger：移动房墙、死亡眼睛/油与镜头

条目：`wallmonger`。路线：普通四层。

资源绑定：DemonWallController / DemonWallDeathController。

WA/D 已有死亡专项；移动墙和锁镜头不能视作普通身体位移。

关联：#13、#14、#15、#69。这些是引用关系，不是给 #23/#25 新增阻塞依赖。

### wallmonger-normal / 普通 Wallmonger

独立测试 ID：`boss-presentation/wallmonger-normal`；`planned_not_implemented`。

| 阶段 | 身体动画 | 附属对象 | 粒子/拖尾/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐 |
| --- | --- | --- | --- | --- | --- | --- |
| 入场 N1 | **C/P** `E+B` 实际绑定 Generic/SpecificIntro 后的根精灵、显隐、入场相位 | **U/U** `C` 独立附属对象须按该 Prefab 核对，不能由根精灵推断 | **U/U** `C` 独立粒子、拖尾、材质未在此默认项确认 | **U/U** `R` 专属灯光、震屏、后处理未在此默认项确认 | **C/P** `B` GenericIntro 的卡片、锁输入、镜头与 HUD；具体绑定待核 | **C/P** `A+R` 通用入场/音乐与动画事件；脚本直发事件另核 |
| 战斗 N2 | **A/P** `E+B` AIActor 身体动作、姿态、显隐和生命值；不含任意附属驱动 | **A/P** `WA+C` 移动墙体及关联碰撞边界 | **C/P** `P+WA` 喷吐弹墙另见 #69；墙自身效果分测 | **U/U** `R` 本 Boss 的独立灯光/屏幕效果待核 | **A/U** `B+WA` 战斗锁镜头/推进，非仅入场 B 镜头 | **C/P** `A+R` 动画事件/房间战斗音乐；专属脚本发声不自动覆盖 |
| 转阶段 N3 | **U/U** `E+B` 未确认独立形态转换；攻击内状态切换不自动称多阶段 Boss | **U/U** `C+E` 转阶段附属对象适用性待核 | **U/U** `C` 转阶段特效适用性待核 | **U/U** `R` 转阶段灯光/屏幕效果适用性待核 | **U/U** `B` 转阶段镜头/UI 适用性待核 | **U/U** `A+R` 转阶段音效/音乐适用性待核 |
| 死亡 N4 | **A/P** `D+WA` 死亡墙体动画 | **A/P** `WA` deathEyes/deathOil 独立对象 | **A/P** `WA` 眼睛和油的原生死亡流 | **U/U** `R` 死亡灯光/震屏/淡出不能套用枪龙 DV | **A/U** `WA+B` 镜头锁定与限制解除需真实验证 | **C/U** `A+R` HealthHaver 及脚本死亡音效/音乐；四音频 callsite 并非全局捕获 |
| 退场 N5 | **C/P** `E+D` 实体退休/尸体末态；不是所有原生退场动画已回放 | **A/P** `WA` 墙体/死亡子对象退出 | **A/P** `WA` 油/眼睛流结束 | **U/U** `R` 环境、灯光、后处理复原待核 | **A/U** `WA+R` 可行走房间/镜头复原 | **C/P** `R+A` 清房音乐通知存在；遗留循环/专曲停止待核 |

原生来源按行关联到该行六格；U 格只有检索上下文，不因此变成已确认机制。
- N1：`decompiled/GenericIntroDoer.cs:532`
- N2：`decompiled/AIAnimator.cs:344`；`decompiled/HealthHaver.cs:385`；`decompiled/DemonWallController.cs:30`；`decompiled/DemonWallController.cs:43`
- N3：本条尚未确认原生来源；保持 U，不按 N/A 排除。
- N4：`decompiled/HealthHaver.cs:817`；`decompiled/HealthHaver.cs:1305`；`decompiled/DemonWallDeathController.cs:54`
- N5：`decompiled/HealthHaver.cs:1305`；`decompiled/DemonWallDeathController.cs:54`

### 相关实现

- `A` 编排音频事件：0xBF/0xC0 捕获/可靠投递/播放；仅挂 tk2d ProcessEvents、WarpClipToLocalTime、AIActor.HandleAnimationEvent、AudioAnimatorListener.HandleAnimationEvent 四处。不是全局 PostEvent 钩子，脚本直发和阶段音乐须另核；ACK 不等于实际发声。 来源：`src/EtgMultiplayerAuthoredAudioCapture.cs:75`；`src/EtgMultiplayerAuthoredAudioDelivery.cs:9`；`src/EtgMultiplayerAuthoredAudioPlayback.cs:1`
  已有测试线索（未运行）：`tests/AuthoredAudioCaptureTests.cs`、`tests/AuthoredAudioWorldRouteTests.cs`、`tests/AuthoredAudioPlaybackTests.cs`。

- `B` Boss 状态/集结：0x70/104B 的健康、显隐、颜色、高度、intro phase、Boss 卡/血条及入场镜头；0x75/0x76 集结。根位置属 E。客户端不执行原生 intro 生命周期，不能指望 SpecificIntro 自动补效果。 来源：`src/EtgMultiplayerBosses.cs:13`；`src/EtgMultiplayerBosses.cs:62`；`src/EtgMultiplayerBosses.cs:546`；`src/EtgMultiplayerBosses.cs:573`；`src/EtgMultiplayerBossAssembly.cs:13`；`src/EtgMultiplayerBossAssembly.cs:162`
  已有测试线索（未运行）：`tests/BossBarTests.cs`、`tests/BossIntroMinimapTests.cs`、`tests/BossAssemblyRuntimeTests.cs`、`tests/FourPlayerBossCasesScenario.cs`。

- `C` 白名单 Boss 子精灵：0xAD；BulletKingIntro、四个指定 GUID、DoorMimic、普通 DraGunIntro、HighPriest、TankTreader、Statue 条件白名单。采样子精灵位置/帧/显隐/颜色及有限材质，不是任意粒子/模型/灯光通道。 来源：`src/EtgMultiplayerBossChildren.cs:59`；`src/EtgMultiplayerBossChildren.cs:166`；`src/EtgMultiplayerBossChildren.cs:281`；`src/EtgMultiplayerBossChildren.cs:403`；`src/EtgMultiplayerBossChildrenWire.cs:8`
  已有测试线索（未运行）：`tests/BossChildrenCoverageTests.cs`、`tests/BossChildMaterialTests.cs`、`tests/BossChildrenWireTests.cs`。

- `D` 敌人死亡/手动死亡演出：0x1A/0xA4 终态与手动演出白名单：BulletKing、Blobulord、Helicopter、TankTreader、Bunker、Gunon、Meduzi、DemonWall、GiantPowderSkull、Infinilich。反射调用和 watchdog 不证明每段原生副作用可安全完整回放。 来源：`src/EtgMultiplayerDeathStreamWire.cs:22`；`src/EtgMultiplayerBossDeath.cs:32`；`src/EtgMultiplayerBossDeath.cs:110`
  已有测试线索（未运行）：`tests/BossCoopDeathTests.cs`、`tests/BossPresentationLifetimeTests.cs`。

- `E` 敌人身体/出生/退休：0x10 姿态/影子帧、0x13 出生、0x11 移除及副本武器/手/剪影显隐处理；只证明相关 AIActor 展示通道存在，不包含任意脚本、Unity Animation 骨架或独立 UI。 来源：`src/EtgMultiplayerMod.cs:57`；`src/EtgMultiplayerMod.cs:79`；`src/EtgMultiplayerMod.cs:83`；`src/EtgMultiplayerEnemyVisuals.cs:310`；`src/EtgMultiplayerEnemyVisuals.cs:338`
  已有测试线索（未运行）：`tests/BossRuntimeTests.cs`。

- `P` 弹幕/光束及既有专项：世界弹体、玩家弹体/网格、SkyRocket 等已有独立通道；具体轨迹与阵列由 #23 及现有实例票追踪。本矩阵只记录 Boss 表现关联，不据弹体存在推导周边演出通过。 来源：`src/EtgMultiplayerProjectiles.cs:548`；`src/EtgMultiplayerProjectiles.cs:1104`；`src/EtgMultiplayerPlayerShots.cs:315`；`src/EtgMultiplayerPlayerMeshes.cs:242`；`src/EtgMultiplayerRocketSync.cs:132`

- `R` 房间表现/灯光/音乐：0x74 房间状态与 0xB8 灯光快照；水面/黑房/清房和 RoomMusic 通知已有实现。它们不是所有 AdditionalBraveLight、Pixelator 后处理、震屏或 Boss 专曲的通用同步。 来源：`src/EtgMultiplayerRooms.cs:13`；`src/EtgMultiplayerRoomLighting.cs:19`；`src/EtgMultiplayerRoomLightingWire.cs:8`；`src/EtgMultiplayerRoomDarkness.cs:7`；`src/EtgMultiplayerRoomMusic.cs:93`；`src/EtgMultiplayerRoomPresentation.cs:405`
  已有测试线索（未运行）：`tests/RoomDarknessTests.cs`、`tests/RoomLightingIntegrationTests.cs`。

- `WA` Wallmonger 死亡/房墙：0xBE 死亡眼睛/油表现及 BossWall 房间配套；不自动覆盖所有镜头锁定或 Challenge 狙击手。 来源：`src/EtgMultiplayerDemonWallDeathWire.cs:11`；`src/EtgMultiplayerDemonWallDeathVisual.cs:1`；`src/EtgMultiplayerBossWall.cs:1`
  已有测试线索（未运行）：`tests/DemonWallDeathVisualTests.cs`、`tests/BossWallTests.cs`。

## 枪龙 High Dragun：普通/濒死心脏形态与裂纹死亡

条目：`dragun`。路线：普通 Forge。

资源绑定：DraGunController.isAdvanced=false 才触发 NearDeath；普通 DraGunIntro/Death 和 DragunCracktonMap。

已有 DR/C/DV、桥与房墙。濒死切换和高级换体分开；isAdvanced 分支没有这里的自动 NearDeath 触发，不能凭印象再造高级濒死形态。

关联：#13、#14、#15、#64、#65、#66、#67。这些是引用关系，不是给 #23/#25 新增阻塞依赖。

### dragun-normal / 普通枪龙

独立测试 ID：`boss-presentation/dragun-normal`；`planned_not_implemented`。

| 阶段 | 身体动画 | 附属对象 | 粒子/拖尾/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐 |
| --- | --- | --- | --- | --- | --- | --- |
| 入场 N1 | **C/P** `E+B` 实际绑定 Generic/SpecificIntro 后的根精灵、显隐、入场相位 | **A/P** `C+DR` 头、双臂、枪和入场子对象 | **A/P** `DR+C` 余烬、烟、火焰入场粒子 | **A/U** `DR+R` 入场灯光/震屏完整链待核 | **C/P** `B` GenericIntro 的卡片、锁输入、镜头与 HUD；具体绑定待核 | **C/P** `A+R` 通用入场/音乐与动画事件；脚本直发事件另核 |
| 战斗 N2 | **A/P** `E+B` AIActor 身体动作、姿态、显隐和生命值；不含任意附属驱动 | **A/P** `C` 头部追踪、手臂/枪与 transition dummy | **A/P** `C+R+P` 坑的 caustic 材质与身体子精灵；弹幕见四票 | **A/U** `R` AdditionalBraveLight spotlight/坑材质强度不是一般房间光照证明 | **A/U** `B+DR` 0.75 战斗镜头及运动限制需分别核对 | **C/P** `A+R` 动画事件/房间战斗音乐；专属脚本发声不自动覆盖 |
| 转阶段 N3 | **A/P** `E+C` NearDeath：hit_react/roar/blank 替身与心脏状态 | **A/P** `C` 头部覆盖位置、手/替身显隐 | **A/P** `C+P` 清弹、心脏阶段材质/动作 | **U/U** `R` 转阶段灯光/屏幕效果适用性待核 | **A/U** `B+DR` 阶段期间相机/输入限制，不能只看健康包 | **C/U** `A+R` 咆哮/转阶段与音乐事件 |
| 死亡 N4 | **A/P** `DV+C` 裂纹、骨骸/死亡替身 | **A/P** `DV+C` 头/手/骨骸和离体碎片 | **A/P** `DV+C` 裂纹纹理、发光色和爆炸 | **A/P** `DV+R` fade/闪光等流式死亡表现 | **A/P** `DV` 死亡镜头/缩放/UI/input 锁流 | **A/U** `A+DV+R` 雷声/爆炸及音乐直发链逐项核对 |
| 退场 N5 | **C/P** `E+D` 实体退休/尸体末态；不是所有原生退场动画已回放 | **A/P** `DR+DV` 死亡桥/坑边界与骨骸末态 | **A/P** `C+DR` 裂纹资源/坑材质清理 | **A/P** `R+DV` spotlight 销毁与灯光复原 | **A/P** `DV+F` 镜头解锁和通往结局；Ark 原生流程与团队结算区别保留 | **C/P** `R+A` 清房音乐通知存在；遗留循环/专曲停止待核 |

原生来源按行关联到该行六格；U 格只有检索上下文，不因此变成已确认机制。
- N1：`decompiled/GenericIntroDoer.cs:532`；`decompiled/DraGunIntroDoer.cs:68`；`decompiled/DraGunIntroDoer.cs:86`
- N2：`decompiled/AIAnimator.cs:344`；`decompiled/HealthHaver.cs:385`；`decompiled/DraGunController.cs:178`；`decompiled/DraGunController.cs:361`；`decompiled/DraGunController.cs:526`
- N3：`decompiled/DraGunController.cs:204`；`decompiled/DraGunController.cs:417`
- N4：`decompiled/HealthHaver.cs:817`；`decompiled/HealthHaver.cs:1305`；`decompiled/DraGunDeathController.cs:49`；`decompiled/DraGunDeathController.cs:78`
- N5：`decompiled/HealthHaver.cs:1305`；`decompiled/DraGunDeathController.cs:78`；`decompiled/DraGunController.cs:266`

### dragun-near-death / 濒死/心脏形态

独立测试 ID：`boss-presentation/dragun-near-death`；`planned_not_implemented`。

| 阶段 | 身体动画 | 附属对象 | 粒子/拖尾/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐 |
| --- | --- | --- | --- | --- | --- | --- |
| 入场 N1 | **A/P** `E+C` 进入该形态，承接转阶段：NearDeath：hit_react/roar/blank 替身与心脏状态 | **A/P** `C` 头部覆盖位置、手/替身显隐 | **A/P** `C+P` 清弹、心脏阶段材质/动作 | **U/U** `R` 转阶段灯光/屏幕效果适用性待核 | **A/U** `B+DR` 阶段期间相机/输入限制，不能只看健康包 | **C/U** `A+R` 咆哮/转阶段与音乐事件 |
| 战斗 N2 | **A/P** `E+B` AIActor 身体动作、姿态、显隐和生命值；不含任意附属驱动 | **A/P** `C` 头部追踪、手臂/枪与 transition dummy | **A/P** `C+R+P` 坑的 caustic 材质与身体子精灵；弹幕见四票 | **A/U** `R` AdditionalBraveLight spotlight/坑材质强度不是一般房间光照证明 | **A/U** `B+DR` 0.75 战斗镜头及运动限制需分别核对 | **C/P** `A+R` 动画事件/房间战斗音乐；专属脚本发声不自动覆盖 |
| 转阶段 N3 | **A/P** `E+C` NearDeath：hit_react/roar/blank 替身与心脏状态 | **A/P** `C` 头部覆盖位置、手/替身显隐 | **A/P** `C+P` 清弹、心脏阶段材质/动作 | **U/U** `R` 转阶段灯光/屏幕效果适用性待核 | **A/U** `B+DR` 阶段期间相机/输入限制，不能只看健康包 | **C/U** `A+R` 咆哮/转阶段与音乐事件 |
| 死亡 N4 | **A/P** `DV+C` 裂纹、骨骸/死亡替身 | **A/P** `DV+C` 头/手/骨骸和离体碎片 | **A/P** `DV+C` 裂纹纹理、发光色和爆炸 | **A/P** `DV+R` fade/闪光等流式死亡表现 | **A/P** `DV` 死亡镜头/缩放/UI/input 锁流 | **A/U** `A+DV+R` 雷声/爆炸及音乐直发链逐项核对 |
| 退场 N5 | **C/P** `E+D` 实体退休/尸体末态；不是所有原生退场动画已回放 | **A/P** `DR+DV` 死亡桥/坑边界与骨骸末态 | **A/P** `C+DR` 裂纹资源/坑材质清理 | **A/P** `R+DV` spotlight 销毁与灯光复原 | **A/P** `DV+F` 镜头解锁和通往结局；Ark 原生流程与团队结算区别保留 | **C/P** `R+A` 清房音乐通知存在；遗留循环/专曲停止待核 |

原生来源按行关联到该行六格；U 格只有检索上下文，不因此变成已确认机制。
- N1：`decompiled/DraGunController.cs:204`；`decompiled/DraGunController.cs:417`
- N2：`decompiled/AIAnimator.cs:344`；`decompiled/HealthHaver.cs:385`；`decompiled/DraGunController.cs:178`；`decompiled/DraGunController.cs:361`；`decompiled/DraGunController.cs:526`
- N3：`decompiled/DraGunController.cs:204`；`decompiled/DraGunController.cs:417`
- N4：`decompiled/HealthHaver.cs:817`；`decompiled/HealthHaver.cs:1305`；`decompiled/DraGunDeathController.cs:49`；`decompiled/DraGunDeathController.cs:78`
- N5：`decompiled/HealthHaver.cs:1305`；`decompiled/DraGunDeathController.cs:78`；`decompiled/DraGunController.cs:266`

### 相关实现

- `A` 编排音频事件：0xBF/0xC0 捕获/可靠投递/播放；仅挂 tk2d ProcessEvents、WarpClipToLocalTime、AIActor.HandleAnimationEvent、AudioAnimatorListener.HandleAnimationEvent 四处。不是全局 PostEvent 钩子，脚本直发和阶段音乐须另核；ACK 不等于实际发声。 来源：`src/EtgMultiplayerAuthoredAudioCapture.cs:75`；`src/EtgMultiplayerAuthoredAudioDelivery.cs:9`；`src/EtgMultiplayerAuthoredAudioPlayback.cs:1`
  已有测试线索（未运行）：`tests/AuthoredAudioCaptureTests.cs`、`tests/AuthoredAudioWorldRouteTests.cs`、`tests/AuthoredAudioPlaybackTests.cs`。

- `B` Boss 状态/集结：0x70/104B 的健康、显隐、颜色、高度、intro phase、Boss 卡/血条及入场镜头；0x75/0x76 集结。根位置属 E。客户端不执行原生 intro 生命周期，不能指望 SpecificIntro 自动补效果。 来源：`src/EtgMultiplayerBosses.cs:13`；`src/EtgMultiplayerBosses.cs:62`；`src/EtgMultiplayerBosses.cs:546`；`src/EtgMultiplayerBosses.cs:573`；`src/EtgMultiplayerBossAssembly.cs:13`；`src/EtgMultiplayerBossAssembly.cs:162`
  已有测试线索（未运行）：`tests/BossBarTests.cs`、`tests/BossIntroMinimapTests.cs`、`tests/BossAssemblyRuntimeTests.cs`、`tests/FourPlayerBossCasesScenario.cs`。

- `C` 白名单 Boss 子精灵：0xAD；BulletKingIntro、四个指定 GUID、DoorMimic、普通 DraGunIntro、HighPriest、TankTreader、Statue 条件白名单。采样子精灵位置/帧/显隐/颜色及有限材质，不是任意粒子/模型/灯光通道。 来源：`src/EtgMultiplayerBossChildren.cs:59`；`src/EtgMultiplayerBossChildren.cs:166`；`src/EtgMultiplayerBossChildren.cs:281`；`src/EtgMultiplayerBossChildren.cs:403`；`src/EtgMultiplayerBossChildrenWire.cs:8`
  已有测试线索（未运行）：`tests/BossChildrenCoverageTests.cs`、`tests/BossChildMaterialTests.cs`、`tests/BossChildrenWireTests.cs`。

- `D` 敌人死亡/手动死亡演出：0x1A/0xA4 终态与手动演出白名单：BulletKing、Blobulord、Helicopter、TankTreader、Bunker、Gunon、Meduzi、DemonWall、GiantPowderSkull、Infinilich。反射调用和 watchdog 不证明每段原生副作用可安全完整回放。 来源：`src/EtgMultiplayerDeathStreamWire.cs:22`；`src/EtgMultiplayerBossDeath.cs:32`；`src/EtgMultiplayerBossDeath.cs:110`
  已有测试线索（未运行）：`tests/BossCoopDeathTests.cs`、`tests/BossPresentationLifetimeTests.cs`。

- `DR` 普通枪龙入场/桥：0xBB 原生入场粒子专项、DragunBridge 和 BossWall。Advanced 的独立 intro/death 控制器不自动包含在普通枪龙白名单内。 来源：`src/EtgMultiplayerDragunIntroWire.cs:10`；`src/EtgMultiplayerDragunIntroVisual.cs:1`；`src/EtgMultiplayerDragunBridge.cs:1`
  已有测试线索（未运行）：`tests/DragunIntroSamplerVisualTests.cs`、`tests/DragunBridgeTests.cs`。

- `DV` 普通枪龙流式死亡/镜头：C 的退休流与 0xAF；入口要求 DraGunDeathController + DragunCracktonMap，不能套用 AdvancedDraGunDeathController 或所有 Boss 的死亡镜头。 来源：`src/EtgMultiplayerBossChildren.cs:73`；`src/EtgMultiplayerBossDeathView.cs:1`；`src/EtgMultiplayerBossDeathViewWire.cs:7`
  已有测试线索（未运行）：`tests/BossDeathViewTests.cs`、`tests/BossChildrenRetirementTests.cs`。

- `E` 敌人身体/出生/退休：0x10 姿态/影子帧、0x13 出生、0x11 移除及副本武器/手/剪影显隐处理；只证明相关 AIActor 展示通道存在，不包含任意脚本、Unity Animation 骨架或独立 UI。 来源：`src/EtgMultiplayerMod.cs:57`；`src/EtgMultiplayerMod.cs:79`；`src/EtgMultiplayerMod.cs:83`；`src/EtgMultiplayerEnemyVisuals.cs:310`；`src/EtgMultiplayerEnemyVisuals.cs:338`
  已有测试线索（未运行）：`tests/BossRuntimeTests.cs`。

- `F` 路线/出口/团队结算：0x0B/0x0C 换层、出口门禁和团队结算；Past 场景有目的地支持，但 END_TIMES 的 Ark 被替换为团队胜利，不执行原生 Clockhair/Past 流程。路线可描述不代表 Past Boss 演出已支持。 来源：`src/EtgMultiplayerFloors.cs:12`；`src/EtgMultiplayerFloors.cs:49`；`src/EtgMultiplayerFloors.cs:109`；`src/EtgMultiplayerExits.cs:27`；`src/EtgMultiplayerTeamSettlement.cs:31`
  已有测试线索（未运行）：`tests/ArkSettlementTests.cs`、`tests/BossRushFloorTests.cs`、`tests/BossRushVictoryTests.cs`。

- `P` 弹幕/光束及既有专项：世界弹体、玩家弹体/网格、SkyRocket 等已有独立通道；具体轨迹与阵列由 #23 及现有实例票追踪。本矩阵只记录 Boss 表现关联，不据弹体存在推导周边演出通过。 来源：`src/EtgMultiplayerProjectiles.cs:548`；`src/EtgMultiplayerProjectiles.cs:1104`；`src/EtgMultiplayerPlayerShots.cs:315`；`src/EtgMultiplayerPlayerMeshes.cs:242`；`src/EtgMultiplayerRocketSync.cs:132`

- `R` 房间表现/灯光/音乐：0x74 房间状态与 0xB8 灯光快照；水面/黑房/清房和 RoomMusic 通知已有实现。它们不是所有 AdditionalBraveLight、Pixelator 后处理、震屏或 Boss 专曲的通用同步。 来源：`src/EtgMultiplayerRooms.cs:13`；`src/EtgMultiplayerRoomLighting.cs:19`；`src/EtgMultiplayerRoomLightingWire.cs:8`；`src/EtgMultiplayerRoomDarkness.cs:7`；`src/EtgMultiplayerRoomMusic.cs:93`；`src/EtgMultiplayerRoomPresentation.cs:405`
  已有测试线索（未运行）：`tests/RoomDarknessTests.cs`、`tests/RoomLightingIntegrationTests.cs`。

## 高级枪龙 Advanced Dragun：幼龙合体、金化换体与独立死亡

条目：`advanced-dragun`。路线：隐藏高级路线：幼龙/蛇参与普通枪龙战斗后的转换。

资源绑定：DraGunController.ConvertToGold 真正 Spawn AdvancedDraGunPrefab 并销毁旧体；AdvancedDraGunIntro/Death 与普通类不同。

不将普通 DR/DV 白名单当高级分支实现。BabyDragun 作为关联对象单列，不称独立 Boss。未确认所有获取幼龙的前置资源。

关联：#13、#14、#15、#64、#65、#66、#67。这些是引用关系，不是给 #23/#25 新增阻塞依赖。

### advanced-dragun-gold / Advanced Dragun 高级金化体

独立测试 ID：`boss-presentation/advanced-dragun-gold`；`planned_not_implemented`。

| 阶段 | 身体动画 | 附属对象 | 粒子/拖尾/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐 |
| --- | --- | --- | --- | --- | --- | --- |
| 入场 N1 | **A/P** `E+B` 高级体入场动画 | **A/U** `C` baby 替身、手臂/头等独立装配 | **A/U** `DR+C` 高级余烬/合体粒子；DR 仅作相关实现线索 | **A/U** `R` 合体发光/屏幕变化 | **C/P** `B` GenericIntro 的卡片、锁输入、镜头与 HUD；具体绑定待核 | **C/U** `A+R` 高级入场直发事件/音乐需绑定 |
| 战斗 N2 | **A/P** `E+B` AIActor 身体动作、姿态、显隐和生命值；不含任意附属驱动 | **A/U** `C` 高级独立头/臂/武器，白名单命中待实物证据 | **A/U** `C+P` 高级体材质/特效；普通弹种票不证明高级配置 | **U/U** `R` 本 Boss 的独立灯光/屏幕效果待核 | **C/P** `B` Boss 血条；战斗中特殊缩放/锁镜头另核 | **C/P** `A+R` 动画事件/房间战斗音乐；专属脚本发声不自动覆盖 |
| 转阶段 N3 | **A/U** `E+B` 普通体 -> Spawn 高级体 -> 销毁旧体，不是同 ID 改颜色 | **A/U** `C+E` 消费幼龙、销毁旧体、绑定新组件 | **A/U** `C+DR` heart_heal/金化及新材质 | **U/U** `R` 转阶段灯光/屏幕效果适用性待核 | **A/U** `B` 新体 TriggerSequence 与旧镜头/输入所有权 | **C/U** `A+R` 合体及重入场音效/音乐 |
| 死亡 N4 | **A/U** `D+DV` 高级独立死亡，不能借普通 DraGunDeathController 的 DV 资格 | **A/U** `C` ExplodeHand/Ball/Shoulder 的臂骨架拆分 | **A/U** `C` 高级 FadeBody、爆炸和碎片 | **A/U** `R+DV` 高级闪光/淡出未确认进入 DV | **A/U** `B+DV` 独立死亡镜头/输入恢复 | **C/U** `A+R` 高级死亡脚本/音乐接线 |
| 退场 N5 | **C/P** `E+D` 实体退休/尸体末态；不是所有原生退场动画已回放 | **A/U** `DR+C` 高级残骸与桥通路 | **A/U** `C` 离体部件/粒子完整消散 | **U/U** `R` 环境、灯光、后处理复原待核 | **A/R** `F+B` 高级退场后路线可继续，F 不是演出证明 | **C/P** `R+A` 清房音乐通知存在；遗留循环/专曲停止待核 |

原生来源按行关联到该行六格；U 格只有检索上下文，不因此变成已确认机制。
- N1：`decompiled/GenericIntroDoer.cs:532`；`decompiled/AdvancedDraGunIntroDoer.cs:63`；`decompiled/AdvancedDraGunIntroDoer.cs:83`
- N2：`decompiled/AIAnimator.cs:344`；`decompiled/HealthHaver.cs:385`；`decompiled/DraGunController.cs:106`；`decompiled/DraGunController.cs:178`
- N3：`decompiled/DraGunController.cs:474`；`decompiled/DraGunController.cs:204`
- N4：`decompiled/HealthHaver.cs:817`；`decompiled/HealthHaver.cs:1305`；`decompiled/AdvancedDraGunDeathController.cs:39`；`decompiled/AdvancedDraGunDeathController.cs:207`；`decompiled/AdvancedDraGunDeathController.cs:270`
- N5：`decompiled/HealthHaver.cs:1305`；`decompiled/AdvancedDraGunDeathController.cs:39`；`decompiled/DraGunController.cs:266`

### baby-dragun-associated / 关联幼龙/蛇（非独立 Boss）

独立测试 ID：`boss-presentation/baby-dragun-associated`；`planned_not_implemented`。

| 阶段 | 身体动画 | 附属对象 | 粒子/拖尾/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐 |
| --- | --- | --- | --- | --- | --- | --- |
| 入场 N1 | **A/U** `E` 独立 MonoBehaviour 跟随者，不是普通 AIActor Boss | **A/U** `C` 幼龙自身分段/跟随对象 | **U/U** `C` 独立粒子、拖尾、材质未在此默认项确认 | **U/U** `R` 专属灯光、震屏、后处理未在此默认项确认 | **N/N** `未确认专属通道` 幼龙不是独立 Boss，不应凭自身生成 Boss 卡/血条 | **C/P** `A+R` 通用入场/音乐与动画事件；脚本直发事件另核 |
| 战斗 N2 | **A/U** `E+C` 跟随路径和各节姿态；不能假定 BA 专用蛇身通道覆盖 | **U/U** `C+E` 武器/召唤物/独立拥有者的资源与生命周期待核 | **U/U** `P+C` 弹体可见不等于非弹体特效完整 | **U/U** `R` 本 Boss 的独立灯光/屏幕效果待核 | **N/N** `未确认专属通道` 沿用当前枪龙战斗的镜头/UI，没有独立幼龙血条 | **C/P** `A+R` 动画事件/房间战斗音乐；专属脚本发声不自动覆盖 |
| 转阶段 N3 | **A/U** `E+C` 合体/幼龙替身进入高级枪龙入场 | **A/U** `C` 旧跟随者销毁和演出替身的身份衔接 | **U/U** `C` 转阶段特效适用性待核 | **U/U** `R` 转阶段灯光/屏幕效果适用性待核 | **U/U** `B` 转阶段镜头/UI 适用性待核 | **U/U** `A+R` 转阶段音效/音乐适用性待核 |
| 死亡 N4 | **N/N** `未确认专属通道` 所引链是被合体流程销毁，不是另打一只幼龙的 Boss 死亡 | **U/U** `D+C` 碎片、死亡替身、附属对象退休待核 | **U/U** `D` 独立死亡粒子/材质待核 | **U/U** `R` 死亡灯光/震屏/淡出不能套用枪龙 DV | **N/N** `未确认专属通道` 不生成独立死亡 Boss UI | **C/U** `A+R` HealthHaver 及脚本死亡音效/音乐；四音频 callsite 并非全局捕获 |
| 退场 N5 | **A/U** `C+E` 被消费后跟随对象必须消失 | **U/U** `C+E` 遗留对象、奖励关联物及其回收待核 | **U/U** `D` 离体粒子/拖尾消散和材质恢复待核 | **U/U** `R` 环境、灯光、后处理复原待核 | **C/R** `B+R+F` 血条/房间出口有通道；具体退场镜头/UI 生命周期待核 | **C/P** `R+A` 清房音乐通知存在；遗留循环/专曲停止待核 |

原生来源按行关联到该行六格；U 格只有检索上下文，不因此变成已确认机制。
- N1：`decompiled/GenericIntroDoer.cs:532`；`decompiled/BabyDragunController.cs:54`
- N2：`decompiled/AIAnimator.cs:344`；`decompiled/HealthHaver.cs:385`；`decompiled/BabyDragunController.cs:76`；`decompiled/BabyDragunController.cs:137`
- N3：`decompiled/DraGunController.cs:474`；`decompiled/AdvancedDraGunIntroDoer.cs:83`
- N4：`decompiled/HealthHaver.cs:817`；`decompiled/HealthHaver.cs:1305`；`decompiled/DraGunController.cs:514`
- N5：`decompiled/HealthHaver.cs:1305`；`decompiled/DraGunController.cs:514`

### 相关实现

- `A` 编排音频事件：0xBF/0xC0 捕获/可靠投递/播放；仅挂 tk2d ProcessEvents、WarpClipToLocalTime、AIActor.HandleAnimationEvent、AudioAnimatorListener.HandleAnimationEvent 四处。不是全局 PostEvent 钩子，脚本直发和阶段音乐须另核；ACK 不等于实际发声。 来源：`src/EtgMultiplayerAuthoredAudioCapture.cs:75`；`src/EtgMultiplayerAuthoredAudioDelivery.cs:9`；`src/EtgMultiplayerAuthoredAudioPlayback.cs:1`
  已有测试线索（未运行）：`tests/AuthoredAudioCaptureTests.cs`、`tests/AuthoredAudioWorldRouteTests.cs`、`tests/AuthoredAudioPlaybackTests.cs`。

- `B` Boss 状态/集结：0x70/104B 的健康、显隐、颜色、高度、intro phase、Boss 卡/血条及入场镜头；0x75/0x76 集结。根位置属 E。客户端不执行原生 intro 生命周期，不能指望 SpecificIntro 自动补效果。 来源：`src/EtgMultiplayerBosses.cs:13`；`src/EtgMultiplayerBosses.cs:62`；`src/EtgMultiplayerBosses.cs:546`；`src/EtgMultiplayerBosses.cs:573`；`src/EtgMultiplayerBossAssembly.cs:13`；`src/EtgMultiplayerBossAssembly.cs:162`
  已有测试线索（未运行）：`tests/BossBarTests.cs`、`tests/BossIntroMinimapTests.cs`、`tests/BossAssemblyRuntimeTests.cs`、`tests/FourPlayerBossCasesScenario.cs`。

- `C` 白名单 Boss 子精灵：0xAD；BulletKingIntro、四个指定 GUID、DoorMimic、普通 DraGunIntro、HighPriest、TankTreader、Statue 条件白名单。采样子精灵位置/帧/显隐/颜色及有限材质，不是任意粒子/模型/灯光通道。 来源：`src/EtgMultiplayerBossChildren.cs:59`；`src/EtgMultiplayerBossChildren.cs:166`；`src/EtgMultiplayerBossChildren.cs:281`；`src/EtgMultiplayerBossChildren.cs:403`；`src/EtgMultiplayerBossChildrenWire.cs:8`
  已有测试线索（未运行）：`tests/BossChildrenCoverageTests.cs`、`tests/BossChildMaterialTests.cs`、`tests/BossChildrenWireTests.cs`。

- `D` 敌人死亡/手动死亡演出：0x1A/0xA4 终态与手动演出白名单：BulletKing、Blobulord、Helicopter、TankTreader、Bunker、Gunon、Meduzi、DemonWall、GiantPowderSkull、Infinilich。反射调用和 watchdog 不证明每段原生副作用可安全完整回放。 来源：`src/EtgMultiplayerDeathStreamWire.cs:22`；`src/EtgMultiplayerBossDeath.cs:32`；`src/EtgMultiplayerBossDeath.cs:110`
  已有测试线索（未运行）：`tests/BossCoopDeathTests.cs`、`tests/BossPresentationLifetimeTests.cs`。

- `DR` 普通枪龙入场/桥：0xBB 原生入场粒子专项、DragunBridge 和 BossWall。Advanced 的独立 intro/death 控制器不自动包含在普通枪龙白名单内。 来源：`src/EtgMultiplayerDragunIntroWire.cs:10`；`src/EtgMultiplayerDragunIntroVisual.cs:1`；`src/EtgMultiplayerDragunBridge.cs:1`
  已有测试线索（未运行）：`tests/DragunIntroSamplerVisualTests.cs`、`tests/DragunBridgeTests.cs`。

- `DV` 普通枪龙流式死亡/镜头：C 的退休流与 0xAF；入口要求 DraGunDeathController + DragunCracktonMap，不能套用 AdvancedDraGunDeathController 或所有 Boss 的死亡镜头。 来源：`src/EtgMultiplayerBossChildren.cs:73`；`src/EtgMultiplayerBossDeathView.cs:1`；`src/EtgMultiplayerBossDeathViewWire.cs:7`
  已有测试线索（未运行）：`tests/BossDeathViewTests.cs`、`tests/BossChildrenRetirementTests.cs`。

- `E` 敌人身体/出生/退休：0x10 姿态/影子帧、0x13 出生、0x11 移除及副本武器/手/剪影显隐处理；只证明相关 AIActor 展示通道存在，不包含任意脚本、Unity Animation 骨架或独立 UI。 来源：`src/EtgMultiplayerMod.cs:57`；`src/EtgMultiplayerMod.cs:79`；`src/EtgMultiplayerMod.cs:83`；`src/EtgMultiplayerEnemyVisuals.cs:310`；`src/EtgMultiplayerEnemyVisuals.cs:338`
  已有测试线索（未运行）：`tests/BossRuntimeTests.cs`。

- `F` 路线/出口/团队结算：0x0B/0x0C 换层、出口门禁和团队结算；Past 场景有目的地支持，但 END_TIMES 的 Ark 被替换为团队胜利，不执行原生 Clockhair/Past 流程。路线可描述不代表 Past Boss 演出已支持。 来源：`src/EtgMultiplayerFloors.cs:12`；`src/EtgMultiplayerFloors.cs:49`；`src/EtgMultiplayerFloors.cs:109`；`src/EtgMultiplayerExits.cs:27`；`src/EtgMultiplayerTeamSettlement.cs:31`
  已有测试线索（未运行）：`tests/ArkSettlementTests.cs`、`tests/BossRushFloorTests.cs`、`tests/BossRushVictoryTests.cs`。

- `P` 弹幕/光束及既有专项：世界弹体、玩家弹体/网格、SkyRocket 等已有独立通道；具体轨迹与阵列由 #23 及现有实例票追踪。本矩阵只记录 Boss 表现关联，不据弹体存在推导周边演出通过。 来源：`src/EtgMultiplayerProjectiles.cs:548`；`src/EtgMultiplayerProjectiles.cs:1104`；`src/EtgMultiplayerPlayerShots.cs:315`；`src/EtgMultiplayerPlayerMeshes.cs:242`；`src/EtgMultiplayerRocketSync.cs:132`

- `R` 房间表现/灯光/音乐：0x74 房间状态与 0xB8 灯光快照；水面/黑房/清房和 RoomMusic 通知已有实现。它们不是所有 AdditionalBraveLight、Pixelator 后处理、震屏或 Boss 专曲的通用同步。 来源：`src/EtgMultiplayerRooms.cs:13`；`src/EtgMultiplayerRoomLighting.cs:19`；`src/EtgMultiplayerRoomLightingWire.cs:8`；`src/EtgMultiplayerRoomDarkness.cs:7`；`src/EtgMultiplayerRoomMusic.cs:93`；`src/EtgMultiplayerRoomPresentation.cs:405`
  已有测试线索（未运行）：`tests/RoomDarknessTests.cs`、`tests/RoomLightingIntegrationTests.cs`。

## 资源丰富的鼠王 Resourceful Rat：对白、钻地及机甲房衔接

条目：`resourceful-rat`。路线：隐藏鼠王巢穴，一阶段。

资源绑定：ResourcefulRatIntroDoer/DeathController/BossRoomController。

RA 只同步特定瞄准线。鼠王到机甲是房间内导演/坠落衔接，不能用普通 F 换层 ACK 代替。

关联：#13、#14、#15、#61、#62、#63。这些是引用关系，不是给 #23/#25 新增阻塞依赖。

### rat-phase-one / 鼠王一阶段

独立测试 ID：`boss-presentation/rat-phase-one`；`planned_not_implemented`。

| 阶段 | 身体动画 | 附属对象 | 粒子/拖尾/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐 |
| --- | --- | --- | --- | --- | --- | --- |
| 入场 N1 | **C/P** `E+B` 实际绑定 Generic/SpecificIntro 后的根精灵、显隐、入场相位 | **U/U** `C` 独立附属对象须按该 Prefab 核对，不能由根精灵推断 | **U/U** `C` 独立粒子、拖尾、材质未在此默认项确认 | **U/U** `R` 专属灯光、震屏、后处理未在此默认项确认 | **A/U** `B` 入场对白框、继续输入与镜头；B Boss 卡不是对白协议 | **C/U** `A+R` 鼠王入场事件和对白伴随音频 |
| 战斗 N2 | **A/P** `E+B` AIActor 身体动作、姿态、显隐和生命值；不含任意附属驱动 | **C/P** `RA+E` 匕首/瞄准线等；其它附属对象待绑定 | **C/P** `RA+P` 鼠王弹幕与瞄准效果，奶酪轮系列见 #61-#63 | **U/U** `R` 本 Boss 的独立灯光/屏幕效果待核 | **C/P** `B` Boss 血条；战斗中特殊缩放/锁镜头另核 | **C/P** `A+R` 动画事件/房间战斗音乐；专属脚本发声不自动覆盖 |
| 转阶段 N3 | **A/U** `E+D` 战败后钻地，随后进入机甲房；不是同体动画续播 | **A/U** `C+R` 格栅/坑洞与房间导演对象 | **C/U** `C` 钻地/坑口演出效果待装配核对 | **U/U** `R` 转阶段灯光/屏幕效果适用性待核 | **A/U** `B+F` 坠落/机甲房接管与玩家控制权 | **C/U** `A+R` 过渡声音与音乐衔接 |
| 死亡 N4 | **A/U** `D` 这里是战败退走，不把 Boss 墓碑当角色彻底死亡 | **A/U** `C` 格栅/离场对象；该死亡类未列入 D 手动白名单 | **U/U** `D` 独立死亡粒子/材质待核 | **U/U** `R` 死亡灯光/震屏/淡出不能套用枪龙 DV | **C/P** `B` Boss 血条退休；死亡专用镜头不由此证明 | **C/U** `A+R` HealthHaver 及脚本死亡音效/音乐；四音频 callsite 并非全局捕获 |
| 退场 N5 | **A/U** `E+F` 一阶段实体退休，玩家坠入下一房 | **A/U** `R+F` 坑口/房间边界与下一 Boss 入场触发 | **U/U** `D` 离体粒子/拖尾消散和材质恢复待核 | **U/U** `R` 环境、灯光、后处理复原待核 | **A/R** `B+F` 同层房间衔接，不能只验证楼层描述符 | **C/P** `R+A` 清房音乐通知存在；遗留循环/专曲停止待核 |

原生来源按行关联到该行六格；U 格只有检索上下文，不因此变成已确认机制。
- N1：`decompiled/GenericIntroDoer.cs:532`；`decompiled/ResourcefulRatIntroDoer.cs:20`；`decompiled/ResourcefulRatIntroDoer.cs:77`
- N2：`decompiled/AIAnimator.cs:344`；`decompiled/HealthHaver.cs:385`；`decompiled/ResourcefulRatIntroDoer.cs:6`
- N3：`decompiled/ResourcefulRatDeathController.cs:25`；`decompiled/ResourcefulRatBossRoomController.cs:113`
- N4：`decompiled/HealthHaver.cs:817`；`decompiled/HealthHaver.cs:1305`；`decompiled/ResourcefulRatDeathController.cs:25`
- N5：`decompiled/HealthHaver.cs:1305`；`decompiled/ResourcefulRatBossRoomController.cs:113`

### 相关实现

- `A` 编排音频事件：0xBF/0xC0 捕获/可靠投递/播放；仅挂 tk2d ProcessEvents、WarpClipToLocalTime、AIActor.HandleAnimationEvent、AudioAnimatorListener.HandleAnimationEvent 四处。不是全局 PostEvent 钩子，脚本直发和阶段音乐须另核；ACK 不等于实际发声。 来源：`src/EtgMultiplayerAuthoredAudioCapture.cs:75`；`src/EtgMultiplayerAuthoredAudioDelivery.cs:9`；`src/EtgMultiplayerAuthoredAudioPlayback.cs:1`
  已有测试线索（未运行）：`tests/AuthoredAudioCaptureTests.cs`、`tests/AuthoredAudioWorldRouteTests.cs`、`tests/AuthoredAudioPlaybackTests.cs`。

- `B` Boss 状态/集结：0x70/104B 的健康、显隐、颜色、高度、intro phase、Boss 卡/血条及入场镜头；0x75/0x76 集结。根位置属 E。客户端不执行原生 intro 生命周期，不能指望 SpecificIntro 自动补效果。 来源：`src/EtgMultiplayerBosses.cs:13`；`src/EtgMultiplayerBosses.cs:62`；`src/EtgMultiplayerBosses.cs:546`；`src/EtgMultiplayerBosses.cs:573`；`src/EtgMultiplayerBossAssembly.cs:13`；`src/EtgMultiplayerBossAssembly.cs:162`
  已有测试线索（未运行）：`tests/BossBarTests.cs`、`tests/BossIntroMinimapTests.cs`、`tests/BossAssemblyRuntimeTests.cs`、`tests/FourPlayerBossCasesScenario.cs`。

- `C` 白名单 Boss 子精灵：0xAD；BulletKingIntro、四个指定 GUID、DoorMimic、普通 DraGunIntro、HighPriest、TankTreader、Statue 条件白名单。采样子精灵位置/帧/显隐/颜色及有限材质，不是任意粒子/模型/灯光通道。 来源：`src/EtgMultiplayerBossChildren.cs:59`；`src/EtgMultiplayerBossChildren.cs:166`；`src/EtgMultiplayerBossChildren.cs:281`；`src/EtgMultiplayerBossChildren.cs:403`；`src/EtgMultiplayerBossChildrenWire.cs:8`
  已有测试线索（未运行）：`tests/BossChildrenCoverageTests.cs`、`tests/BossChildMaterialTests.cs`、`tests/BossChildrenWireTests.cs`。

- `D` 敌人死亡/手动死亡演出：0x1A/0xA4 终态与手动演出白名单：BulletKing、Blobulord、Helicopter、TankTreader、Bunker、Gunon、Meduzi、DemonWall、GiantPowderSkull、Infinilich。反射调用和 watchdog 不证明每段原生副作用可安全完整回放。 来源：`src/EtgMultiplayerDeathStreamWire.cs:22`；`src/EtgMultiplayerBossDeath.cs:32`；`src/EtgMultiplayerBossDeath.cs:110`
  已有测试线索（未运行）：`tests/BossCoopDeathTests.cs`、`tests/BossPresentationLifetimeTests.cs`。

- `E` 敌人身体/出生/退休：0x10 姿态/影子帧、0x13 出生、0x11 移除及副本武器/手/剪影显隐处理；只证明相关 AIActor 展示通道存在，不包含任意脚本、Unity Animation 骨架或独立 UI。 来源：`src/EtgMultiplayerMod.cs:57`；`src/EtgMultiplayerMod.cs:79`；`src/EtgMultiplayerMod.cs:83`；`src/EtgMultiplayerEnemyVisuals.cs:310`；`src/EtgMultiplayerEnemyVisuals.cs:338`
  已有测试线索（未运行）：`tests/BossRuntimeTests.cs`。

- `F` 路线/出口/团队结算：0x0B/0x0C 换层、出口门禁和团队结算；Past 场景有目的地支持，但 END_TIMES 的 Ark 被替换为团队胜利，不执行原生 Clockhair/Past 流程。路线可描述不代表 Past Boss 演出已支持。 来源：`src/EtgMultiplayerFloors.cs:12`；`src/EtgMultiplayerFloors.cs:49`；`src/EtgMultiplayerFloors.cs:109`；`src/EtgMultiplayerExits.cs:27`；`src/EtgMultiplayerTeamSettlement.cs:31`
  已有测试线索（未运行）：`tests/ArkSettlementTests.cs`、`tests/BossRushFloorTests.cs`、`tests/BossRushVictoryTests.cs`。

- `P` 弹幕/光束及既有专项：世界弹体、玩家弹体/网格、SkyRocket 等已有独立通道；具体轨迹与阵列由 #23 及现有实例票追踪。本矩阵只记录 Boss 表现关联，不据弹体存在推导周边演出通过。 来源：`src/EtgMultiplayerProjectiles.cs:548`；`src/EtgMultiplayerProjectiles.cs:1104`；`src/EtgMultiplayerPlayerShots.cs:315`；`src/EtgMultiplayerPlayerMeshes.cs:242`；`src/EtgMultiplayerRocketSync.cs:132`

- `R` 房间表现/灯光/音乐：0x74 房间状态与 0xB8 灯光快照；水面/黑房/清房和 RoomMusic 通知已有实现。它们不是所有 AdditionalBraveLight、Pixelator 后处理、震屏或 Boss 专曲的通用同步。 来源：`src/EtgMultiplayerRooms.cs:13`；`src/EtgMultiplayerRoomLighting.cs:19`；`src/EtgMultiplayerRoomLightingWire.cs:8`；`src/EtgMultiplayerRoomDarkness.cs:7`；`src/EtgMultiplayerRoomMusic.cs:93`；`src/EtgMultiplayerRoomPresentation.cs:405`
  已有测试线索（未运行）：`tests/RoomDarknessTests.cs`、`tests/RoomLightingIntegrationTests.cs`。

- `RA` 鼠王/匕首瞄准线：0xB1 Rat/Knife 瞄准线；不代表 ResourcefulRat、MetalGearRat 或 Punchout 整条演出同步。 来源：`src/EtgMultiplayerDaggerReticleWire.cs:10`；`src/EtgMultiplayerDaggerReticles.cs:181`

## 鼠王机甲 Metal Gear Rat：环境灯、机甲部件与拳击接管

条目：`metal-gear-rat`。路线：鼠王巢穴，二阶段。

资源绑定：MetalGearRatIntroDoer/DeathController/RoomController；死亡创建 Punchout。

未确认机甲专属完整接线。C 的少数 GUID 白名单必须用真实机甲身份核对，不凭类名搜索判整个实现不存在。

关联：#13、#14、#15、#68。这些是引用关系，不是给 #23/#25 新增阻塞依赖。

### rat-mech-phase-two / Metal Gear Rat 机甲

独立测试 ID：`boss-presentation/rat-mech-phase-two`；`planned_not_implemented`。

| 阶段 | 身体动画 | 附属对象 | 粒子/拖尾/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐 |
| --- | --- | --- | --- | --- | --- | --- |
| 入场 N1 | **C/P** `E+B` 实际绑定 Generic/SpecificIntro 后的根精灵、显隐、入场相位 | **A/U** `C` 环境灯替身和机甲多部件 | **U/U** `C` 独立粒子、拖尾、材质未在此默认项确认 | **A/P** `R` 环境光变化，独立灯替身另验 | **A/P** `B` 0.66 入场缩放与 HUD | **A/U** `A+R` RatMech ambience、Stop_MUS_All、专属音乐 |
| 战斗 N2 | **A/P** `E+B` AIActor 身体动作、姿态、显隐和生命值；不含任意附属驱动 | **C/U** `C` 机甲臂/炮口/激光装配待资源核对 | **C/P** `P+C` 激光端点生弹见 #68，完整机甲光束另核 | **U/U** `R` 本 Boss 的独立灯光/屏幕效果待核 | **C/P** `B` Boss 血条；战斗中特殊缩放/锁镜头另核 | **C/P** `A+R` 动画事件/房间战斗音乐；专属脚本发声不自动覆盖 |
| 转阶段 N3 | **A/U** `E+D` 机甲战败后切换 Punchout，根类型发生改变 | **A/U** `C` 创建拳击控制器和场景对象 | **A/U** `D` 机甲爆炸与拳击入口效果 | **A/U** `R` 淡出/房间毁坏/光照移交 | **A/U** `B+F` 机甲镜头到拳击 UI/控制模式 | **A/U** `A+R` 机甲音乐停止与拳击音乐开始 |
| 死亡 N4 | **A/U** `D` 机甲专用死亡不在手动 D 白名单 | **U/U** `D+C` 碎片、死亡替身、附属对象退休待核 | **A/U** `D` 连续爆炸和破坏部件 | **U/U** `R` 死亡灯光/震屏/淡出不能套用枪龙 DV | **C/P** `B` Boss 血条退休；死亡专用镜头不由此证明 | **C/U** `A+R` HealthHaver 及脚本死亡音效/音乐；四音频 callsite 并非全局捕获 |
| 退场 N5 | **C/P** `E+D` 实体退休/尸体末态；不是所有原生退场动画已回放 | **A/U** `R+F` 毁坏房间和奖励坑 | **U/U** `D` 离体粒子/拖尾消散和材质恢复待核 | **U/U** `R` 环境、灯光、后处理复原待核 | **A/R** `F` 拳击后坠入奖励房的导演链 | **C/P** `R+A` 清房音乐通知存在；遗留循环/专曲停止待核 |

原生来源按行关联到该行六格；U 格只有检索上下文，不因此变成已确认机制。
- N1：`decompiled/GenericIntroDoer.cs:532`；`decompiled/MetalGearRatIntroDoer.cs:89`
- N2：`decompiled/AIAnimator.cs:344`；`decompiled/HealthHaver.cs:385`；`decompiled/MetalGearRatIntroDoer.cs:6`
- N3：`decompiled/MetalGearRatDeathController.cs:60`
- N4：`decompiled/HealthHaver.cs:817`；`decompiled/HealthHaver.cs:1305`；`decompiled/MetalGearRatDeathController.cs:42`；`decompiled/MetalGearRatDeathController.cs:60`
- N5：`decompiled/HealthHaver.cs:1305`；`decompiled/MetalGearRatRoomController.cs:12`；`decompiled/MetalGearRatRoomController.cs:40`

### 相关实现

- `A` 编排音频事件：0xBF/0xC0 捕获/可靠投递/播放；仅挂 tk2d ProcessEvents、WarpClipToLocalTime、AIActor.HandleAnimationEvent、AudioAnimatorListener.HandleAnimationEvent 四处。不是全局 PostEvent 钩子，脚本直发和阶段音乐须另核；ACK 不等于实际发声。 来源：`src/EtgMultiplayerAuthoredAudioCapture.cs:75`；`src/EtgMultiplayerAuthoredAudioDelivery.cs:9`；`src/EtgMultiplayerAuthoredAudioPlayback.cs:1`
  已有测试线索（未运行）：`tests/AuthoredAudioCaptureTests.cs`、`tests/AuthoredAudioWorldRouteTests.cs`、`tests/AuthoredAudioPlaybackTests.cs`。

- `B` Boss 状态/集结：0x70/104B 的健康、显隐、颜色、高度、intro phase、Boss 卡/血条及入场镜头；0x75/0x76 集结。根位置属 E。客户端不执行原生 intro 生命周期，不能指望 SpecificIntro 自动补效果。 来源：`src/EtgMultiplayerBosses.cs:13`；`src/EtgMultiplayerBosses.cs:62`；`src/EtgMultiplayerBosses.cs:546`；`src/EtgMultiplayerBosses.cs:573`；`src/EtgMultiplayerBossAssembly.cs:13`；`src/EtgMultiplayerBossAssembly.cs:162`
  已有测试线索（未运行）：`tests/BossBarTests.cs`、`tests/BossIntroMinimapTests.cs`、`tests/BossAssemblyRuntimeTests.cs`、`tests/FourPlayerBossCasesScenario.cs`。

- `C` 白名单 Boss 子精灵：0xAD；BulletKingIntro、四个指定 GUID、DoorMimic、普通 DraGunIntro、HighPriest、TankTreader、Statue 条件白名单。采样子精灵位置/帧/显隐/颜色及有限材质，不是任意粒子/模型/灯光通道。 来源：`src/EtgMultiplayerBossChildren.cs:59`；`src/EtgMultiplayerBossChildren.cs:166`；`src/EtgMultiplayerBossChildren.cs:281`；`src/EtgMultiplayerBossChildren.cs:403`；`src/EtgMultiplayerBossChildrenWire.cs:8`
  已有测试线索（未运行）：`tests/BossChildrenCoverageTests.cs`、`tests/BossChildMaterialTests.cs`、`tests/BossChildrenWireTests.cs`。

- `D` 敌人死亡/手动死亡演出：0x1A/0xA4 终态与手动演出白名单：BulletKing、Blobulord、Helicopter、TankTreader、Bunker、Gunon、Meduzi、DemonWall、GiantPowderSkull、Infinilich。反射调用和 watchdog 不证明每段原生副作用可安全完整回放。 来源：`src/EtgMultiplayerDeathStreamWire.cs:22`；`src/EtgMultiplayerBossDeath.cs:32`；`src/EtgMultiplayerBossDeath.cs:110`
  已有测试线索（未运行）：`tests/BossCoopDeathTests.cs`、`tests/BossPresentationLifetimeTests.cs`。

- `E` 敌人身体/出生/退休：0x10 姿态/影子帧、0x13 出生、0x11 移除及副本武器/手/剪影显隐处理；只证明相关 AIActor 展示通道存在，不包含任意脚本、Unity Animation 骨架或独立 UI。 来源：`src/EtgMultiplayerMod.cs:57`；`src/EtgMultiplayerMod.cs:79`；`src/EtgMultiplayerMod.cs:83`；`src/EtgMultiplayerEnemyVisuals.cs:310`；`src/EtgMultiplayerEnemyVisuals.cs:338`
  已有测试线索（未运行）：`tests/BossRuntimeTests.cs`。

- `F` 路线/出口/团队结算：0x0B/0x0C 换层、出口门禁和团队结算；Past 场景有目的地支持，但 END_TIMES 的 Ark 被替换为团队胜利，不执行原生 Clockhair/Past 流程。路线可描述不代表 Past Boss 演出已支持。 来源：`src/EtgMultiplayerFloors.cs:12`；`src/EtgMultiplayerFloors.cs:49`；`src/EtgMultiplayerFloors.cs:109`；`src/EtgMultiplayerExits.cs:27`；`src/EtgMultiplayerTeamSettlement.cs:31`
  已有测试线索（未运行）：`tests/ArkSettlementTests.cs`、`tests/BossRushFloorTests.cs`、`tests/BossRushVictoryTests.cs`。

- `P` 弹幕/光束及既有专项：世界弹体、玩家弹体/网格、SkyRocket 等已有独立通道；具体轨迹与阵列由 #23 及现有实例票追踪。本矩阵只记录 Boss 表现关联，不据弹体存在推导周边演出通过。 来源：`src/EtgMultiplayerProjectiles.cs:548`；`src/EtgMultiplayerProjectiles.cs:1104`；`src/EtgMultiplayerPlayerShots.cs:315`；`src/EtgMultiplayerPlayerMeshes.cs:242`；`src/EtgMultiplayerRocketSync.cs:132`

- `R` 房间表现/灯光/音乐：0x74 房间状态与 0xB8 灯光快照；水面/黑房/清房和 RoomMusic 通知已有实现。它们不是所有 AdditionalBraveLight、Pixelator 后处理、震屏或 Boss 专曲的通用同步。 来源：`src/EtgMultiplayerRooms.cs:13`；`src/EtgMultiplayerRoomLighting.cs:19`；`src/EtgMultiplayerRoomLightingWire.cs:8`；`src/EtgMultiplayerRoomDarkness.cs:7`；`src/EtgMultiplayerRoomMusic.cs:93`；`src/EtgMultiplayerRoomPresentation.cs:405`
  已有测试线索（未运行）：`tests/RoomDarknessTests.cs`、`tests/RoomLightingIntegrationTests.cs`。

## 鼠王拳击 Punchout：三阶段、胜败/逃走与专用 UI

条目：`rat-punchout`。路线：鼠王巢穴，非普通战斗的第三部分。

资源绑定：PunchoutController : MonoBehaviour；PunchoutAIActor : PunchoutGameActor，不是 AIActor。Phase=0/1/2。

这是需独立建模的核心能力缺口候选，E/B 健康包不能代表拳击输入、UI、灯光或计时。胜、败、逃走/炸弹结果分别取样，不只测试一次胜利。

关联：#13、#14、#15。这些是引用关系，不是给 #23/#25 新增阻塞依赖。

### punchout-phase-0 / 拳击 Phase 0

独立测试 ID：`boss-presentation/punchout-phase-0`；`planned_not_implemented`。

| 阶段 | 身体动画 | 附属对象 | 粒子/拖尾/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐 |
| --- | --- | --- | --- | --- | --- | --- |
| 入场 N1 | **A/U** `未确认专属通道` 拳击主角/鼠王专用动画，不是普通 AIActor 姿态 | **A/U** `未确认专属通道` 拳击双方、场景对象、灯 | **A/U** `未确认专属通道` 入场粒子/拳击表现 | **A/U** `R` 拳击灯光与屏幕淡入 | **A/U** `未确认专属通道` 专用 UI、计时/血量/星数、1.6 镜头与控制接管 | **A/U** `A+R` RatPunch 专曲，非普通房间清敌通知 |
| 战斗 N2 | **A/U** `未确认专属通道` 按 Phase 的拳/上勾拳/尾击/箱子等状态机 | **A/U** `未确认专属通道` 拳套、投掷物、掉落与独立命中反馈 | **A/U** `未确认专属通道` 打击/眩晕/星级效果 | **C/U** `未确认专属通道` 打击闪光/屏幕效果随实际状态取样 | **A/U** `未确认专属通道` 拳击双方 UI/剩余时间/星数与输入 | **A/U** `A` Punch_Hit 等脚本直接 PostEvent |
| 转阶段 N3 | **A/U** `未确认专属通道` PhaseTransitionState/击倒后重新起身 | **A/U** `未确认专属通道` DropKey/DropReward、装备/姿态变化 | **C/U** `未确认专属通道` 升阶段时特效资源待核 | **C/U** `未确认专属通道` 阶段灯光/闪光按原生场景核对 | **A/U** `未确认专属通道` UpdateUI 和 Phase=0/1/2 的健康/计时状态 | **A/U** `A+R` 阶段音乐/提示事件 |
| 死亡 N4 | **A/U** `未确认专属通道` 本格是拳击击倒/胜败/逃走，不是 HealthHaver 死亡 | **A/U** `未确认专属通道` 终局掉落/钥匙/鼠王结果 | **C/U** `未确认专属通道` 击倒/终局特效按胜败分支绑定 | **A/U** `未确认专属通道` 胜败淡出与 Bomb 分支闪光 | **A/U** `未确认专属通道` 结果 UI 与计时终止 | **A/U** `A+R` 胜败/炸弹/停止循环事件 |
| 退场 N5 | **A/U** `未确认专属通道` 专用角色与控制模式销毁/恢复 | **A/U** `F` 结果奖励和后续房间对象 | **A/U** `未确认专属通道` 拳击特效/粒子回收 | **A/U** `R` Teardown 还原灯光/淡出 | **A/U** `F` 恢复普通镜头/UI/玩家控制 | **A/U** `A+R` 拳击音乐结束与房间音乐恢复 |

原生来源按行关联到该行六格；U 格只有检索上下文，不因此变成已确认机制。
- N1：`decompiled/GenericIntroDoer.cs:532`；`decompiled/PunchoutController.cs:91`；`decompiled/PunchoutAIActor.cs:785`
- N2：`decompiled/AIAnimator.cs:344`；`decompiled/HealthHaver.cs:385`；`decompiled/PunchoutAIActor.cs:1384`；`decompiled/PunchoutAIActor.cs:1407`；`decompiled/PunchoutAIActor.cs:1440`
- N3：`decompiled/PunchoutAIActor.cs:1042`；`decompiled/PunchoutAIActor.cs:1695`
- N4：`decompiled/HealthHaver.cs:817`；`decompiled/HealthHaver.cs:1305`；`decompiled/PunchoutAIActor.cs:858`；`decompiled/PunchoutAIActor.cs:932`；`decompiled/PunchoutAIActor.cs:999`；`decompiled/PunchoutAIActor.cs:1013`
- N5：`decompiled/HealthHaver.cs:1305`；`decompiled/PunchoutController.cs:301`；`decompiled/PunchoutController.cs:337`；`decompiled/PunchoutController.cs:421`

### punchout-phase-1 / 拳击 Phase 1

独立测试 ID：`boss-presentation/punchout-phase-1`；`planned_not_implemented`。

| 阶段 | 身体动画 | 附属对象 | 粒子/拖尾/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐 |
| --- | --- | --- | --- | --- | --- | --- |
| 入场 N1 | **A/U** `未确认专属通道` 进入该形态，承接转阶段：PhaseTransitionState/击倒后重新起身 | **A/U** `未确认专属通道` DropKey/DropReward、装备/姿态变化 | **C/U** `未确认专属通道` 升阶段时特效资源待核 | **C/U** `未确认专属通道` 阶段灯光/闪光按原生场景核对 | **A/U** `未确认专属通道` UpdateUI 和 Phase=0/1/2 的健康/计时状态 | **A/U** `A+R` 阶段音乐/提示事件 |
| 战斗 N2 | **A/U** `未确认专属通道` 按 Phase 的拳/上勾拳/尾击/箱子等状态机 | **A/U** `未确认专属通道` 拳套、投掷物、掉落与独立命中反馈 | **A/U** `未确认专属通道` 打击/眩晕/星级效果 | **C/U** `未确认专属通道` 打击闪光/屏幕效果随实际状态取样 | **A/U** `未确认专属通道` 拳击双方 UI/剩余时间/星数与输入 | **A/U** `A` Punch_Hit 等脚本直接 PostEvent |
| 转阶段 N3 | **A/U** `未确认专属通道` PhaseTransitionState/击倒后重新起身 | **A/U** `未确认专属通道` DropKey/DropReward、装备/姿态变化 | **C/U** `未确认专属通道` 升阶段时特效资源待核 | **C/U** `未确认专属通道` 阶段灯光/闪光按原生场景核对 | **A/U** `未确认专属通道` UpdateUI 和 Phase=0/1/2 的健康/计时状态 | **A/U** `A+R` 阶段音乐/提示事件 |
| 死亡 N4 | **A/U** `未确认专属通道` 本格是拳击击倒/胜败/逃走，不是 HealthHaver 死亡 | **A/U** `未确认专属通道` 终局掉落/钥匙/鼠王结果 | **C/U** `未确认专属通道` 击倒/终局特效按胜败分支绑定 | **A/U** `未确认专属通道` 胜败淡出与 Bomb 分支闪光 | **A/U** `未确认专属通道` 结果 UI 与计时终止 | **A/U** `A+R` 胜败/炸弹/停止循环事件 |
| 退场 N5 | **A/U** `未确认专属通道` 专用角色与控制模式销毁/恢复 | **A/U** `F` 结果奖励和后续房间对象 | **A/U** `未确认专属通道` 拳击特效/粒子回收 | **A/U** `R` Teardown 还原灯光/淡出 | **A/U** `F` 恢复普通镜头/UI/玩家控制 | **A/U** `A+R` 拳击音乐结束与房间音乐恢复 |

原生来源按行关联到该行六格；U 格只有检索上下文，不因此变成已确认机制。
- N1：`decompiled/PunchoutAIActor.cs:1042`；`decompiled/PunchoutAIActor.cs:1695`
- N2：`decompiled/AIAnimator.cs:344`；`decompiled/HealthHaver.cs:385`；`decompiled/PunchoutAIActor.cs:1384`；`decompiled/PunchoutAIActor.cs:1407`；`decompiled/PunchoutAIActor.cs:1440`
- N3：`decompiled/PunchoutAIActor.cs:1042`；`decompiled/PunchoutAIActor.cs:1695`
- N4：`decompiled/HealthHaver.cs:817`；`decompiled/HealthHaver.cs:1305`；`decompiled/PunchoutAIActor.cs:858`；`decompiled/PunchoutAIActor.cs:932`；`decompiled/PunchoutAIActor.cs:999`；`decompiled/PunchoutAIActor.cs:1013`
- N5：`decompiled/HealthHaver.cs:1305`；`decompiled/PunchoutController.cs:301`；`decompiled/PunchoutController.cs:337`；`decompiled/PunchoutController.cs:421`

### punchout-phase-2 / 拳击 Phase 2

独立测试 ID：`boss-presentation/punchout-phase-2`；`planned_not_implemented`。

| 阶段 | 身体动画 | 附属对象 | 粒子/拖尾/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐 |
| --- | --- | --- | --- | --- | --- | --- |
| 入场 N1 | **A/U** `未确认专属通道` 进入该形态，承接转阶段：PhaseTransitionState/击倒后重新起身 | **A/U** `未确认专属通道` DropKey/DropReward、装备/姿态变化 | **C/U** `未确认专属通道` 升阶段时特效资源待核 | **C/U** `未确认专属通道` 阶段灯光/闪光按原生场景核对 | **A/U** `未确认专属通道` UpdateUI 和 Phase=0/1/2 的健康/计时状态 | **A/U** `A+R` 阶段音乐/提示事件 |
| 战斗 N2 | **A/U** `未确认专属通道` 按 Phase 的拳/上勾拳/尾击/箱子等状态机 | **A/U** `未确认专属通道` 拳套、投掷物、掉落与独立命中反馈 | **A/U** `未确认专属通道` 打击/眩晕/星级效果 | **C/U** `未确认专属通道` 打击闪光/屏幕效果随实际状态取样 | **A/U** `未确认专属通道` 拳击双方 UI/剩余时间/星数与输入 | **A/U** `A` Punch_Hit 等脚本直接 PostEvent |
| 转阶段 N3 | **A/U** `未确认专属通道` PhaseTransitionState/击倒后重新起身 | **A/U** `未确认专属通道` DropKey/DropReward、装备/姿态变化 | **C/U** `未确认专属通道` 升阶段时特效资源待核 | **C/U** `未确认专属通道` 阶段灯光/闪光按原生场景核对 | **A/U** `未确认专属通道` UpdateUI 和 Phase=0/1/2 的健康/计时状态 | **A/U** `A+R` 阶段音乐/提示事件 |
| 死亡 N4 | **A/U** `未确认专属通道` 本格是拳击击倒/胜败/逃走，不是 HealthHaver 死亡 | **A/U** `未确认专属通道` 终局掉落/钥匙/鼠王结果 | **C/U** `未确认专属通道` 击倒/终局特效按胜败分支绑定 | **A/U** `未确认专属通道` 胜败淡出与 Bomb 分支闪光 | **A/U** `未确认专属通道` 结果 UI 与计时终止 | **A/U** `A+R` 胜败/炸弹/停止循环事件 |
| 退场 N5 | **A/U** `未确认专属通道` 专用角色与控制模式销毁/恢复 | **A/U** `F` 结果奖励和后续房间对象 | **A/U** `未确认专属通道` 拳击特效/粒子回收 | **A/U** `R` Teardown 还原灯光/淡出 | **A/U** `F` 恢复普通镜头/UI/玩家控制 | **A/U** `A+R` 拳击音乐结束与房间音乐恢复 |

原生来源按行关联到该行六格；U 格只有检索上下文，不因此变成已确认机制。
- N1：`decompiled/PunchoutAIActor.cs:1042`；`decompiled/PunchoutAIActor.cs:1695`
- N2：`decompiled/AIAnimator.cs:344`；`decompiled/HealthHaver.cs:385`；`decompiled/PunchoutAIActor.cs:1384`；`decompiled/PunchoutAIActor.cs:1407`；`decompiled/PunchoutAIActor.cs:1440`
- N3：`decompiled/PunchoutAIActor.cs:1042`；`decompiled/PunchoutAIActor.cs:1695`
- N4：`decompiled/HealthHaver.cs:817`；`decompiled/HealthHaver.cs:1305`；`decompiled/PunchoutAIActor.cs:858`；`decompiled/PunchoutAIActor.cs:932`；`decompiled/PunchoutAIActor.cs:999`；`decompiled/PunchoutAIActor.cs:1013`
- N5：`decompiled/HealthHaver.cs:1305`；`decompiled/PunchoutController.cs:301`；`decompiled/PunchoutController.cs:337`；`decompiled/PunchoutController.cs:421`

### 相关实现

- `A` 编排音频事件：0xBF/0xC0 捕获/可靠投递/播放；仅挂 tk2d ProcessEvents、WarpClipToLocalTime、AIActor.HandleAnimationEvent、AudioAnimatorListener.HandleAnimationEvent 四处。不是全局 PostEvent 钩子，脚本直发和阶段音乐须另核；ACK 不等于实际发声。 来源：`src/EtgMultiplayerAuthoredAudioCapture.cs:75`；`src/EtgMultiplayerAuthoredAudioDelivery.cs:9`；`src/EtgMultiplayerAuthoredAudioPlayback.cs:1`
  已有测试线索（未运行）：`tests/AuthoredAudioCaptureTests.cs`、`tests/AuthoredAudioWorldRouteTests.cs`、`tests/AuthoredAudioPlaybackTests.cs`。

- `F` 路线/出口/团队结算：0x0B/0x0C 换层、出口门禁和团队结算；Past 场景有目的地支持，但 END_TIMES 的 Ark 被替换为团队胜利，不执行原生 Clockhair/Past 流程。路线可描述不代表 Past Boss 演出已支持。 来源：`src/EtgMultiplayerFloors.cs:12`；`src/EtgMultiplayerFloors.cs:49`；`src/EtgMultiplayerFloors.cs:109`；`src/EtgMultiplayerExits.cs:27`；`src/EtgMultiplayerTeamSettlement.cs:31`
  已有测试线索（未运行）：`tests/ArkSettlementTests.cs`、`tests/BossRushFloorTests.cs`、`tests/BossRushVictoryTests.cs`。

- `R` 房间表现/灯光/音乐：0x74 房间状态与 0xB8 灯光快照；水面/黑房/清房和 RoomMusic 通知已有实现。它们不是所有 AdditionalBraveLight、Pixelator 后处理、震屏或 Boss 专曲的通用同步。 来源：`src/EtgMultiplayerRooms.cs:13`；`src/EtgMultiplayerRoomLighting.cs:19`；`src/EtgMultiplayerRoomLightingWire.cs:8`；`src/EtgMultiplayerRoomDarkness.cs:7`；`src/EtgMultiplayerRoomMusic.cs:93`；`src/EtgMultiplayerRoomPresentation.cs:405`
  已有测试线索（未运行）：`tests/RoomDarknessTests.cs`、`tests/RoomLightingIntegrationTests.cs`。

## 巫妖 Lich 一阶段：入场、战败与二阶段房间转移

条目：`lich-one`。路线：Bullet Hell 普通终点，一阶段。

资源绑定：LichIntroDoer 普通分支与 LichDeathController.HandlePostDeathCR。

LichDeathController 不在 D 手动白名单。通用 E/B 可表示根体，不证明阶段导演与换房已接线。

关联：#13、#14、#15。这些是引用关系，不是给 #23/#25 新增阻塞依赖。

### lich-phase-one / 普通巫妖 P1

独立测试 ID：`boss-presentation/lich-phase-one`；`planned_not_implemented`。

| 阶段 | 身体动画 | 附属对象 | 粒子/拖尾/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐 |
| --- | --- | --- | --- | --- | --- | --- |
| 入场 N1 | **A/P** `E+B` 一阶段入场与瞄向 | **C/U** `C` 武器/附属动画按 Prefab 核对 | **U/U** `C` 独立粒子、拖尾、材质未在此默认项确认 | **U/U** `R` 专属灯光、震屏、后处理未在此默认项确认 | **C/P** `B` GenericIntro 的卡片、锁输入、镜头与 HUD；具体绑定待核 | **C/P** `A+R` 通用入场/音乐与动画事件；脚本直发事件另核 |
| 战斗 N2 | **A/P** `E+B` AIActor 身体动作、姿态、显隐和生命值；不含任意附属驱动 | **U/U** `C+E` 武器/召唤物/独立拥有者的资源与生命周期待核 | **C/U** `P+C` 巫妖攻击周边效果，不以普通弹体当完整表现 | **U/U** `R` 本 Boss 的独立灯光/屏幕效果待核 | **C/P** `B` Boss 血条；战斗中特殊缩放/锁镜头另核 | **C/P** `A+R` 动画事件/房间战斗音乐；专属脚本发声不自动覆盖 |
| 转阶段 N3 | **A/U** `D+E` 一阶段死亡演出后移交 Megalich | **A/U** `C+F` 抓取/转移相关对象和新房间 Boss | **C/U** `C` 阶段转移特效 | **A/U** `R` 转场淡出/屏幕效果 | **A/U** `B+F` 玩家移动、锁镜头与房间移交 | **A/U** `A+R` Play_MUS_Lich_Transition_01 直发 |
| 死亡 N4 | **A/U** `D` P1 终态不是全局胜利，不进入双巫妖结局分支 | **U/U** `D+C` 碎片、死亡替身、附属对象退休待核 | **U/U** `D` 独立死亡粒子/材质待核 | **U/U** `R` 死亡灯光/震屏/淡出不能套用枪龙 DV | **C/P** `B` Boss 血条退休；死亡专用镜头不由此证明 | **C/U** `A+R` HealthHaver 及脚本死亡音效/音乐；四音频 callsite 并非全局捕获 |
| 退场 N5 | **C/P** `E+D` 实体退休/尸体末态；不是所有原生退场动画已回放 | **U/U** `C+E` 遗留对象、奖励关联物及其回收待核 | **U/U** `D` 离体粒子/拖尾消散和材质恢复待核 | **U/U** `R` 环境、灯光、后处理复原待核 | **A/R** `F+B` 同层 P2 房间/入场可继续，F 不能代替导演接管 | **C/P** `R+A` 清房音乐通知存在；遗留循环/专曲停止待核 |

原生来源按行关联到该行六格；U 格只有检索上下文，不因此变成已确认机制。
- N1：`decompiled/GenericIntroDoer.cs:532`；`decompiled/LichIntroDoer.cs:49`
- N2：`decompiled/AIAnimator.cs:344`；`decompiled/HealthHaver.cs:385`；`decompiled/LichIntroDoer.cs:6`
- N3：`decompiled/LichDeathController.cs:76`；`decompiled/LichDeathController.cs:108`
- N4：`decompiled/HealthHaver.cs:817`；`decompiled/HealthHaver.cs:1305`；`decompiled/LichDeathController.cs:108`
- N5：`decompiled/HealthHaver.cs:1305`；`decompiled/LichDeathController.cs:108`

### 相关实现

- `A` 编排音频事件：0xBF/0xC0 捕获/可靠投递/播放；仅挂 tk2d ProcessEvents、WarpClipToLocalTime、AIActor.HandleAnimationEvent、AudioAnimatorListener.HandleAnimationEvent 四处。不是全局 PostEvent 钩子，脚本直发和阶段音乐须另核；ACK 不等于实际发声。 来源：`src/EtgMultiplayerAuthoredAudioCapture.cs:75`；`src/EtgMultiplayerAuthoredAudioDelivery.cs:9`；`src/EtgMultiplayerAuthoredAudioPlayback.cs:1`
  已有测试线索（未运行）：`tests/AuthoredAudioCaptureTests.cs`、`tests/AuthoredAudioWorldRouteTests.cs`、`tests/AuthoredAudioPlaybackTests.cs`。

- `B` Boss 状态/集结：0x70/104B 的健康、显隐、颜色、高度、intro phase、Boss 卡/血条及入场镜头；0x75/0x76 集结。根位置属 E。客户端不执行原生 intro 生命周期，不能指望 SpecificIntro 自动补效果。 来源：`src/EtgMultiplayerBosses.cs:13`；`src/EtgMultiplayerBosses.cs:62`；`src/EtgMultiplayerBosses.cs:546`；`src/EtgMultiplayerBosses.cs:573`；`src/EtgMultiplayerBossAssembly.cs:13`；`src/EtgMultiplayerBossAssembly.cs:162`
  已有测试线索（未运行）：`tests/BossBarTests.cs`、`tests/BossIntroMinimapTests.cs`、`tests/BossAssemblyRuntimeTests.cs`、`tests/FourPlayerBossCasesScenario.cs`。

- `C` 白名单 Boss 子精灵：0xAD；BulletKingIntro、四个指定 GUID、DoorMimic、普通 DraGunIntro、HighPriest、TankTreader、Statue 条件白名单。采样子精灵位置/帧/显隐/颜色及有限材质，不是任意粒子/模型/灯光通道。 来源：`src/EtgMultiplayerBossChildren.cs:59`；`src/EtgMultiplayerBossChildren.cs:166`；`src/EtgMultiplayerBossChildren.cs:281`；`src/EtgMultiplayerBossChildren.cs:403`；`src/EtgMultiplayerBossChildrenWire.cs:8`
  已有测试线索（未运行）：`tests/BossChildrenCoverageTests.cs`、`tests/BossChildMaterialTests.cs`、`tests/BossChildrenWireTests.cs`。

- `D` 敌人死亡/手动死亡演出：0x1A/0xA4 终态与手动演出白名单：BulletKing、Blobulord、Helicopter、TankTreader、Bunker、Gunon、Meduzi、DemonWall、GiantPowderSkull、Infinilich。反射调用和 watchdog 不证明每段原生副作用可安全完整回放。 来源：`src/EtgMultiplayerDeathStreamWire.cs:22`；`src/EtgMultiplayerBossDeath.cs:32`；`src/EtgMultiplayerBossDeath.cs:110`
  已有测试线索（未运行）：`tests/BossCoopDeathTests.cs`、`tests/BossPresentationLifetimeTests.cs`。

- `E` 敌人身体/出生/退休：0x10 姿态/影子帧、0x13 出生、0x11 移除及副本武器/手/剪影显隐处理；只证明相关 AIActor 展示通道存在，不包含任意脚本、Unity Animation 骨架或独立 UI。 来源：`src/EtgMultiplayerMod.cs:57`；`src/EtgMultiplayerMod.cs:79`；`src/EtgMultiplayerMod.cs:83`；`src/EtgMultiplayerEnemyVisuals.cs:310`；`src/EtgMultiplayerEnemyVisuals.cs:338`
  已有测试线索（未运行）：`tests/BossRuntimeTests.cs`。

- `F` 路线/出口/团队结算：0x0B/0x0C 换层、出口门禁和团队结算；Past 场景有目的地支持，但 END_TIMES 的 Ark 被替换为团队胜利，不执行原生 Clockhair/Past 流程。路线可描述不代表 Past Boss 演出已支持。 来源：`src/EtgMultiplayerFloors.cs:12`；`src/EtgMultiplayerFloors.cs:49`；`src/EtgMultiplayerFloors.cs:109`；`src/EtgMultiplayerExits.cs:27`；`src/EtgMultiplayerTeamSettlement.cs:31`
  已有测试线索（未运行）：`tests/ArkSettlementTests.cs`、`tests/BossRushFloorTests.cs`、`tests/BossRushVictoryTests.cs`。

- `P` 弹幕/光束及既有专项：世界弹体、玩家弹体/网格、SkyRocket 等已有独立通道；具体轨迹与阵列由 #23 及现有实例票追踪。本矩阵只记录 Boss 表现关联，不据弹体存在推导周边演出通过。 来源：`src/EtgMultiplayerProjectiles.cs:548`；`src/EtgMultiplayerProjectiles.cs:1104`；`src/EtgMultiplayerPlayerShots.cs:315`；`src/EtgMultiplayerPlayerMeshes.cs:242`；`src/EtgMultiplayerRocketSync.cs:132`

- `R` 房间表现/灯光/音乐：0x74 房间状态与 0xB8 灯光快照；水面/黑房/清房和 RoomMusic 通知已有实现。它们不是所有 AdditionalBraveLight、Pixelator 后处理、震屏或 Boss 专曲的通用同步。 来源：`src/EtgMultiplayerRooms.cs:13`；`src/EtgMultiplayerRoomLighting.cs:19`；`src/EtgMultiplayerRoomLightingWire.cs:8`；`src/EtgMultiplayerRoomDarkness.cs:7`；`src/EtgMultiplayerRoomMusic.cs:93`；`src/EtgMultiplayerRoomPresentation.cs:405`
  已有测试线索（未运行）：`tests/RoomDarknessTests.cs`、`tests/RoomLightingIntegrationTests.cs`。

## 巨巫妖 Megalich 二阶段：复合身体、阶段音乐与下坠

条目：`megalich`。路线：Bullet Hell，二阶段。

资源绑定：MegalichIntroDoer/DeathController。

Megalich 多部件不是 BA 的 Bashellisk 节段。P2 死亡导演不在通用手动死亡白名单。

关联：#13、#14、#15。这些是引用关系，不是给 #23/#25 新增阻塞依赖。

### lich-phase-two / Megalich P2

独立测试 ID：`boss-presentation/lich-phase-two`；`planned_not_implemented`。

| 阶段 | 身体动画 | 附属对象 | 粒子/拖尾/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐 |
| --- | --- | --- | --- | --- | --- | --- |
| 入场 N1 | **C/P** `E+B` 实际绑定 Generic/SpecificIntro 后的根精灵、显隐、入场相位 | **A/U** `C` 巨型身体/手等独立装配 | **U/U** `C` 独立粒子、拖尾、材质未在此默认项确认 | **U/U** `R` 专属灯光、震屏、后处理未在此默认项确认 | **A/P** `B` 0.75 入场镜头 | **A/U** `A+R` Play_MUS_lich_phase_02 直接事件 |
| 战斗 N2 | **A/P** `E+B` AIActor 身体动作、姿态、显隐和生命值；不含任意附属驱动 | **C/U** `C` 手/身体子物体动作，须核实际 Prefab | **U/U** `P+C` 弹体可见不等于非弹体特效完整 | **U/U** `R` 本 Boss 的独立灯光/屏幕效果待核 | **C/P** `B` Boss 血条；战斗中特殊缩放/锁镜头另核 | **C/P** `A+R` 动画事件/房间战斗音乐；专属脚本发声不自动覆盖 |
| 转阶段 N3 | **A/U** `D+E` P2 战败到 P3 新实体 | **A/U** `C+F` 尸体/下坠对象与 P3 场景 | **A/U** `D` 爆炸与坠落特效 | **A/U** `R` 淡出/转场 | **A/U** `B+F` 坠落、传送与 P3 入场镜头 | **C/U** `A+R` P2 音乐结束及 P3 起点 |
| 死亡 N4 | **A/U** `D` 独立 P2 死亡导演 | **U/U** `D+C` 碎片、死亡替身、附属对象退休待核 | **A/U** `D` 死亡连续爆炸 | **U/U** `R` 死亡灯光/震屏/淡出不能套用枪龙 DV | **C/P** `B` Boss 血条退休；死亡专用镜头不由此证明 | **C/U** `A+R` HealthHaver 及脚本死亡音效/音乐；四音频 callsite 并非全局捕获 |
| 退场 N5 | **C/P** `E+D` 实体退休/尸体末态；不是所有原生退场动画已回放 | **U/U** `C+E` 遗留对象、奖励关联物及其回收待核 | **U/U** `D` 离体粒子/拖尾消散和材质恢复待核 | **U/U** `R` 环境、灯光、后处理复原待核 | **A/R** `F` 移交 P3 不是完成整局结算 | **C/P** `R+A` 清房音乐通知存在；遗留循环/专曲停止待核 |

原生来源按行关联到该行六格；U 格只有检索上下文，不因此变成已确认机制。
- N1：`decompiled/GenericIntroDoer.cs:532`；`decompiled/MegalichIntroDoer.cs:53`
- N2：`decompiled/AIAnimator.cs:344`；`decompiled/HealthHaver.cs:385`；`decompiled/MegalichIntroDoer.cs:7`
- N3：`decompiled/MegalichDeathController.cs:104`
- N4：`decompiled/HealthHaver.cs:817`；`decompiled/HealthHaver.cs:1305`；`decompiled/MegalichDeathController.cs:73`；`decompiled/MegalichDeathController.cs:104`
- N5：`decompiled/HealthHaver.cs:1305`；`decompiled/MegalichDeathController.cs:104`

### 相关实现

- `A` 编排音频事件：0xBF/0xC0 捕获/可靠投递/播放；仅挂 tk2d ProcessEvents、WarpClipToLocalTime、AIActor.HandleAnimationEvent、AudioAnimatorListener.HandleAnimationEvent 四处。不是全局 PostEvent 钩子，脚本直发和阶段音乐须另核；ACK 不等于实际发声。 来源：`src/EtgMultiplayerAuthoredAudioCapture.cs:75`；`src/EtgMultiplayerAuthoredAudioDelivery.cs:9`；`src/EtgMultiplayerAuthoredAudioPlayback.cs:1`
  已有测试线索（未运行）：`tests/AuthoredAudioCaptureTests.cs`、`tests/AuthoredAudioWorldRouteTests.cs`、`tests/AuthoredAudioPlaybackTests.cs`。

- `B` Boss 状态/集结：0x70/104B 的健康、显隐、颜色、高度、intro phase、Boss 卡/血条及入场镜头；0x75/0x76 集结。根位置属 E。客户端不执行原生 intro 生命周期，不能指望 SpecificIntro 自动补效果。 来源：`src/EtgMultiplayerBosses.cs:13`；`src/EtgMultiplayerBosses.cs:62`；`src/EtgMultiplayerBosses.cs:546`；`src/EtgMultiplayerBosses.cs:573`；`src/EtgMultiplayerBossAssembly.cs:13`；`src/EtgMultiplayerBossAssembly.cs:162`
  已有测试线索（未运行）：`tests/BossBarTests.cs`、`tests/BossIntroMinimapTests.cs`、`tests/BossAssemblyRuntimeTests.cs`、`tests/FourPlayerBossCasesScenario.cs`。

- `C` 白名单 Boss 子精灵：0xAD；BulletKingIntro、四个指定 GUID、DoorMimic、普通 DraGunIntro、HighPriest、TankTreader、Statue 条件白名单。采样子精灵位置/帧/显隐/颜色及有限材质，不是任意粒子/模型/灯光通道。 来源：`src/EtgMultiplayerBossChildren.cs:59`；`src/EtgMultiplayerBossChildren.cs:166`；`src/EtgMultiplayerBossChildren.cs:281`；`src/EtgMultiplayerBossChildren.cs:403`；`src/EtgMultiplayerBossChildrenWire.cs:8`
  已有测试线索（未运行）：`tests/BossChildrenCoverageTests.cs`、`tests/BossChildMaterialTests.cs`、`tests/BossChildrenWireTests.cs`。

- `D` 敌人死亡/手动死亡演出：0x1A/0xA4 终态与手动演出白名单：BulletKing、Blobulord、Helicopter、TankTreader、Bunker、Gunon、Meduzi、DemonWall、GiantPowderSkull、Infinilich。反射调用和 watchdog 不证明每段原生副作用可安全完整回放。 来源：`src/EtgMultiplayerDeathStreamWire.cs:22`；`src/EtgMultiplayerBossDeath.cs:32`；`src/EtgMultiplayerBossDeath.cs:110`
  已有测试线索（未运行）：`tests/BossCoopDeathTests.cs`、`tests/BossPresentationLifetimeTests.cs`。

- `E` 敌人身体/出生/退休：0x10 姿态/影子帧、0x13 出生、0x11 移除及副本武器/手/剪影显隐处理；只证明相关 AIActor 展示通道存在，不包含任意脚本、Unity Animation 骨架或独立 UI。 来源：`src/EtgMultiplayerMod.cs:57`；`src/EtgMultiplayerMod.cs:79`；`src/EtgMultiplayerMod.cs:83`；`src/EtgMultiplayerEnemyVisuals.cs:310`；`src/EtgMultiplayerEnemyVisuals.cs:338`
  已有测试线索（未运行）：`tests/BossRuntimeTests.cs`。

- `F` 路线/出口/团队结算：0x0B/0x0C 换层、出口门禁和团队结算；Past 场景有目的地支持，但 END_TIMES 的 Ark 被替换为团队胜利，不执行原生 Clockhair/Past 流程。路线可描述不代表 Past Boss 演出已支持。 来源：`src/EtgMultiplayerFloors.cs:12`；`src/EtgMultiplayerFloors.cs:49`；`src/EtgMultiplayerFloors.cs:109`；`src/EtgMultiplayerExits.cs:27`；`src/EtgMultiplayerTeamSettlement.cs:31`
  已有测试线索（未运行）：`tests/ArkSettlementTests.cs`、`tests/BossRushFloorTests.cs`、`tests/BossRushVictoryTests.cs`。

- `P` 弹幕/光束及既有专项：世界弹体、玩家弹体/网格、SkyRocket 等已有独立通道；具体轨迹与阵列由 #23 及现有实例票追踪。本矩阵只记录 Boss 表现关联，不据弹体存在推导周边演出通过。 来源：`src/EtgMultiplayerProjectiles.cs:548`；`src/EtgMultiplayerProjectiles.cs:1104`；`src/EtgMultiplayerPlayerShots.cs:315`；`src/EtgMultiplayerPlayerMeshes.cs:242`；`src/EtgMultiplayerRocketSync.cs:132`

- `R` 房间表现/灯光/音乐：0x74 房间状态与 0xB8 灯光快照；水面/黑房/清房和 RoomMusic 通知已有实现。它们不是所有 AdditionalBraveLight、Pixelator 后处理、震屏或 Boss 专曲的通用同步。 来源：`src/EtgMultiplayerRooms.cs:13`；`src/EtgMultiplayerRoomLighting.cs:19`；`src/EtgMultiplayerRoomLightingWire.cs:8`；`src/EtgMultiplayerRoomDarkness.cs:7`；`src/EtgMultiplayerRoomMusic.cs:93`；`src/EtgMultiplayerRoomPresentation.cs:405`
  已有测试线索（未运行）：`tests/RoomDarknessTests.cs`、`tests/RoomLightingIntegrationTests.cs`。

## 终极巫妖 Infinilich 三阶段：死亡时钟准星与结局

条目：`infinilich`。路线：Bullet Hell，三阶段。

资源绑定：InfinilichIntroDoer/DeathController；后者已列入 D 手动死亡白名单。

保留 D 实现；调用 OnBossDeath 不能证明 Clockhair、玩家输入、结局/UI 的全部副作用正确同步。

关联：#13、#14、#15。这些是引用关系，不是给 #23/#25 新增阻塞依赖。

### lich-phase-three / Infinilich P3

独立测试 ID：`boss-presentation/lich-phase-three`；`planned_not_implemented`。

| 阶段 | 身体动画 | 附属对象 | 粒子/拖尾/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐 |
| --- | --- | --- | --- | --- | --- | --- |
| 入场 N1 | **A/P** `E+B` P3 入场动画/姿态 | **U/U** `C` 独立附属对象须按该 Prefab 核对，不能由根精灵推断 | **U/U** `C` 独立粒子、拖尾、材质未在此默认项确认 | **U/U** `R` 专属灯光、震屏、后处理未在此默认项确认 | **C/P** `B` GenericIntro 的卡片、锁输入、镜头与 HUD；具体绑定待核 | **A/U** `A+R` Play_MUS_Lich_Phase_03 直接事件 |
| 战斗 N2 | **A/P** `E+B` AIActor 身体动作、姿态、显隐和生命值；不含任意附属驱动 | **C/U** `C+P` P3 附属资源/攻击效果待绑定 | **U/U** `P+C` 弹体可见不等于非弹体特效完整 | **U/U** `R` 本 Boss 的独立灯光/屏幕效果待核 | **C/P** `B` Boss 血条；战斗中特殊缩放/锁镜头另核 | **C/P** `A+R` 动画事件/房间战斗音乐；专属脚本发声不自动覆盖 |
| 转阶段 N3 | **U/U** `E+B` 未确认独立形态转换；攻击内状态切换不自动称多阶段 Boss | **U/U** `C+E` 转阶段附属对象适用性待核 | **U/U** `C` 转阶段特效适用性待核 | **U/U** `R` 转阶段灯光/屏幕效果适用性待核 | **U/U** `B` 转阶段镜头/UI 适用性待核 | **U/U** `A+R` 转阶段音效/音乐适用性待核 |
| 死亡 N4 | **A/P** `D` P3 死亡与冻结姿态 | **A/U** `D` Clockhair 准星/结局对象 | **A/P** `D` 爆炸与最终消散 | **A/U** `D+R` 最终闪光/冻结帧 | **A/U** `D+F` 时钟准星、交互输入和结局镜头；不能套 DV | **A/U** `A+D` final_flash/final_shot 直接事件 |
| 退场 N5 | **A/U** `D+F` 玩家 splash/结局姿态 | **A/U** `D+F` TitleDiorama/结局关联对象 | **U/U** `D` 离体粒子/拖尾消散和材质恢复待核 | **A/U** `D` 结局画面/淡出 | **A/R** `F` 原生结局与团队结算的具体衔接 | **A/U** `A+R` forever_fall/final_splash 与音乐收尾 |

原生来源按行关联到该行六格；U 格只有检索上下文，不因此变成已确认机制。
- N1：`decompiled/GenericIntroDoer.cs:532`；`decompiled/InfinilichIntroDoer.cs:67`
- N2：`decompiled/AIAnimator.cs:344`；`decompiled/HealthHaver.cs:385`；`decompiled/InfinilichIntroDoer.cs:7`
- N3：本条尚未确认原生来源；保持 U，不按 N/A 排除。
- N4：`decompiled/HealthHaver.cs:817`；`decompiled/HealthHaver.cs:1305`；`decompiled/InfinilichDeathController.cs:24`；`decompiled/InfinilichDeathController.cs:47`；`decompiled/InfinilichDeathController.cs:212`
- N5：`decompiled/HealthHaver.cs:1305`；`decompiled/InfinilichDeathController.cs:304`；`decompiled/InfinilichDeathController.cs:353`

### 相关实现

- `A` 编排音频事件：0xBF/0xC0 捕获/可靠投递/播放；仅挂 tk2d ProcessEvents、WarpClipToLocalTime、AIActor.HandleAnimationEvent、AudioAnimatorListener.HandleAnimationEvent 四处。不是全局 PostEvent 钩子，脚本直发和阶段音乐须另核；ACK 不等于实际发声。 来源：`src/EtgMultiplayerAuthoredAudioCapture.cs:75`；`src/EtgMultiplayerAuthoredAudioDelivery.cs:9`；`src/EtgMultiplayerAuthoredAudioPlayback.cs:1`
  已有测试线索（未运行）：`tests/AuthoredAudioCaptureTests.cs`、`tests/AuthoredAudioWorldRouteTests.cs`、`tests/AuthoredAudioPlaybackTests.cs`。

- `B` Boss 状态/集结：0x70/104B 的健康、显隐、颜色、高度、intro phase、Boss 卡/血条及入场镜头；0x75/0x76 集结。根位置属 E。客户端不执行原生 intro 生命周期，不能指望 SpecificIntro 自动补效果。 来源：`src/EtgMultiplayerBosses.cs:13`；`src/EtgMultiplayerBosses.cs:62`；`src/EtgMultiplayerBosses.cs:546`；`src/EtgMultiplayerBosses.cs:573`；`src/EtgMultiplayerBossAssembly.cs:13`；`src/EtgMultiplayerBossAssembly.cs:162`
  已有测试线索（未运行）：`tests/BossBarTests.cs`、`tests/BossIntroMinimapTests.cs`、`tests/BossAssemblyRuntimeTests.cs`、`tests/FourPlayerBossCasesScenario.cs`。

- `C` 白名单 Boss 子精灵：0xAD；BulletKingIntro、四个指定 GUID、DoorMimic、普通 DraGunIntro、HighPriest、TankTreader、Statue 条件白名单。采样子精灵位置/帧/显隐/颜色及有限材质，不是任意粒子/模型/灯光通道。 来源：`src/EtgMultiplayerBossChildren.cs:59`；`src/EtgMultiplayerBossChildren.cs:166`；`src/EtgMultiplayerBossChildren.cs:281`；`src/EtgMultiplayerBossChildren.cs:403`；`src/EtgMultiplayerBossChildrenWire.cs:8`
  已有测试线索（未运行）：`tests/BossChildrenCoverageTests.cs`、`tests/BossChildMaterialTests.cs`、`tests/BossChildrenWireTests.cs`。

- `D` 敌人死亡/手动死亡演出：0x1A/0xA4 终态与手动演出白名单：BulletKing、Blobulord、Helicopter、TankTreader、Bunker、Gunon、Meduzi、DemonWall、GiantPowderSkull、Infinilich。反射调用和 watchdog 不证明每段原生副作用可安全完整回放。 来源：`src/EtgMultiplayerDeathStreamWire.cs:22`；`src/EtgMultiplayerBossDeath.cs:32`；`src/EtgMultiplayerBossDeath.cs:110`
  已有测试线索（未运行）：`tests/BossCoopDeathTests.cs`、`tests/BossPresentationLifetimeTests.cs`。

- `E` 敌人身体/出生/退休：0x10 姿态/影子帧、0x13 出生、0x11 移除及副本武器/手/剪影显隐处理；只证明相关 AIActor 展示通道存在，不包含任意脚本、Unity Animation 骨架或独立 UI。 来源：`src/EtgMultiplayerMod.cs:57`；`src/EtgMultiplayerMod.cs:79`；`src/EtgMultiplayerMod.cs:83`；`src/EtgMultiplayerEnemyVisuals.cs:310`；`src/EtgMultiplayerEnemyVisuals.cs:338`
  已有测试线索（未运行）：`tests/BossRuntimeTests.cs`。

- `F` 路线/出口/团队结算：0x0B/0x0C 换层、出口门禁和团队结算；Past 场景有目的地支持，但 END_TIMES 的 Ark 被替换为团队胜利，不执行原生 Clockhair/Past 流程。路线可描述不代表 Past Boss 演出已支持。 来源：`src/EtgMultiplayerFloors.cs:12`；`src/EtgMultiplayerFloors.cs:49`；`src/EtgMultiplayerFloors.cs:109`；`src/EtgMultiplayerExits.cs:27`；`src/EtgMultiplayerTeamSettlement.cs:31`
  已有测试线索（未运行）：`tests/ArkSettlementTests.cs`、`tests/BossRushFloorTests.cs`、`tests/BossRushVictoryTests.cs`。

- `P` 弹幕/光束及既有专项：世界弹体、玩家弹体/网格、SkyRocket 等已有独立通道；具体轨迹与阵列由 #23 及现有实例票追踪。本矩阵只记录 Boss 表现关联，不据弹体存在推导周边演出通过。 来源：`src/EtgMultiplayerProjectiles.cs:548`；`src/EtgMultiplayerProjectiles.cs:1104`；`src/EtgMultiplayerPlayerShots.cs:315`；`src/EtgMultiplayerPlayerMeshes.cs:242`；`src/EtgMultiplayerRocketSync.cs:132`

- `R` 房间表现/灯光/音乐：0x74 房间状态与 0xB8 灯光快照；水面/黑房/清房和 RoomMusic 通知已有实现。它们不是所有 AdditionalBraveLight、Pixelator 后处理、震屏或 Boss 专曲的通用同步。 来源：`src/EtgMultiplayerRooms.cs:13`；`src/EtgMultiplayerRoomLighting.cs:19`；`src/EtgMultiplayerRoomLightingWire.cs:8`；`src/EtgMultiplayerRoomDarkness.cs:7`；`src/EtgMultiplayerRoomMusic.cs:93`；`src/EtgMultiplayerRoomPresentation.cs:405`
  已有测试线索（未运行）：`tests/RoomDarknessTests.cs`、`tests/RoomLightingIntegrationTests.cs`。

## 枪手过去双巫妖：普通体/宇宙黑化体与独立结局

条目：`double-lich`。路线：Gunslinger 特殊路线，tt_bullethell。

资源绑定：LichIntroDoer 在特殊分支 Spawn 同 GUID 第二体；一体禁止黑化，另一体强制黑化并 CosmicTex。

不把枪手双体当普通三阶段地狱；两体共享 GUID 不共享网络实例。J 只证明黑化状态相关实现，CosmicTex 另核。

关联：#13、#14、#15、#29。这些是引用关系，不是给 #23/#25 新增阻塞依赖。

### gunslinger-double-lich / 普通巫妖 + 宇宙黑化巫妖双体

独立测试 ID：`boss-presentation/gunslinger-double-lich`；`planned_not_implemented`。

| 阶段 | 身体动画 | 附属对象 | 粒子/拖尾/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐 |
| --- | --- | --- | --- | --- | --- | --- |
| 入场 N1 | **A/P** `E+B` 双体出生/入场，按实例区分 | **A/P** `E` 第二具同 GUID 巫妖 | **A/U** `J+C` 强制黑化与延迟 CosmicTex；材质链未确认 | **U/U** `R` 专属灯光、震屏、后处理未在此默认项确认 | **A/P** `B` 双体入场/血条，不把一个当重复出生 | **C/P** `A+R` 通用入场/音乐与动画事件；脚本直发事件另核 |
| 战斗 N2 | **A/P** `E+B` 双体独立动作与健康 | **U/U** `C+E` 武器/召唤物/独立拥有者的资源与生命周期待核 | **A/U** `J+P` 普通体禁止黑化；宇宙体 shader/黑弹状态分别验证 | **U/U** `R` 本 Boss 的独立灯光/屏幕效果待核 | **C/P** `B` Boss 血条；战斗中特殊缩放/锁镜头另核 | **C/P** `A+R` 动画事件/房间战斗音乐；专属脚本发声不自动覆盖 |
| 转阶段 N3 | **A/U** `D+E` 双体死亡分支转结局，不进入 Megalich/Infinilich | **U/U** `C+E` 转阶段附属对象适用性待核 | **U/U** `C` 转阶段特效适用性待核 | **U/U** `R` 转阶段灯光/屏幕效果适用性待核 | **A/U** `B+F` 等待正确终态后触发特殊结局 | **U/U** `A+R` 转阶段音效/音乐适用性待核 |
| 死亡 N4 | **A/U** `D` 双巫妖专属死亡序列 | **U/U** `D+C` 碎片、死亡替身、附属对象退休待核 | **A/U** `D` extra explosions | **U/U** `R` 死亡灯光/震屏/淡出不能套用枪龙 DV | **A/U** `B+F` 两具先后死亡及结局导演 | **C/U** `A+R` HealthHaver 及脚本死亡音效/音乐；四音频 callsite 并非全局捕获 |
| 退场 N5 | **A/U** `F` 枪手结局玩家动画 | **U/U** `C+E` 遗留对象、奖励关联物及其回收待核 | **U/U** `D` 离体粒子/拖尾消散和材质恢复待核 | **A/U** `R` 结局 splash/屏幕 | **A/R** `F` 特殊结局/统计，不以普通 P3 结局替代 | **A/U** `A+R` 结局 fall/splash 事件 |

原生来源按行关联到该行六格；U 格只有检索上下文，不因此变成已确认机制。
- N1：`decompiled/GenericIntroDoer.cs:532`；`decompiled/LichIntroDoer.cs:23`；`decompiled/LichIntroDoer.cs:43`
- N2：`decompiled/AIAnimator.cs:344`；`decompiled/HealthHaver.cs:385`；`decompiled/LichIntroDoer.cs:23`
- N3：`decompiled/LichDeathController.cs:245`；`decompiled/LichDeathController.cs:261`
- N4：`decompiled/HealthHaver.cs:817`；`decompiled/HealthHaver.cs:1305`；`decompiled/LichDeathController.cs:245`；`decompiled/LichDeathController.cs:261`
- N5：`decompiled/HealthHaver.cs:1305`；`decompiled/LichDeathController.cs:325`；`decompiled/LichDeathController.cs:349`

### 相关实现

- `A` 编排音频事件：0xBF/0xC0 捕获/可靠投递/播放；仅挂 tk2d ProcessEvents、WarpClipToLocalTime、AIActor.HandleAnimationEvent、AudioAnimatorListener.HandleAnimationEvent 四处。不是全局 PostEvent 钩子，脚本直发和阶段音乐须另核；ACK 不等于实际发声。 来源：`src/EtgMultiplayerAuthoredAudioCapture.cs:75`；`src/EtgMultiplayerAuthoredAudioDelivery.cs:9`；`src/EtgMultiplayerAuthoredAudioPlayback.cs:1`
  已有测试线索（未运行）：`tests/AuthoredAudioCaptureTests.cs`、`tests/AuthoredAudioWorldRouteTests.cs`、`tests/AuthoredAudioPlaybackTests.cs`。

- `B` Boss 状态/集结：0x70/104B 的健康、显隐、颜色、高度、intro phase、Boss 卡/血条及入场镜头；0x75/0x76 集结。根位置属 E。客户端不执行原生 intro 生命周期，不能指望 SpecificIntro 自动补效果。 来源：`src/EtgMultiplayerBosses.cs:13`；`src/EtgMultiplayerBosses.cs:62`；`src/EtgMultiplayerBosses.cs:546`；`src/EtgMultiplayerBosses.cs:573`；`src/EtgMultiplayerBossAssembly.cs:13`；`src/EtgMultiplayerBossAssembly.cs:162`
  已有测试线索（未运行）：`tests/BossBarTests.cs`、`tests/BossIntroMinimapTests.cs`、`tests/BossAssemblyRuntimeTests.cs`、`tests/FourPlayerBossCasesScenario.cs`。

- `C` 白名单 Boss 子精灵：0xAD；BulletKingIntro、四个指定 GUID、DoorMimic、普通 DraGunIntro、HighPriest、TankTreader、Statue 条件白名单。采样子精灵位置/帧/显隐/颜色及有限材质，不是任意粒子/模型/灯光通道。 来源：`src/EtgMultiplayerBossChildren.cs:59`；`src/EtgMultiplayerBossChildren.cs:166`；`src/EtgMultiplayerBossChildren.cs:281`；`src/EtgMultiplayerBossChildren.cs:403`；`src/EtgMultiplayerBossChildrenWire.cs:8`
  已有测试线索（未运行）：`tests/BossChildrenCoverageTests.cs`、`tests/BossChildMaterialTests.cs`、`tests/BossChildrenWireTests.cs`。

- `D` 敌人死亡/手动死亡演出：0x1A/0xA4 终态与手动演出白名单：BulletKing、Blobulord、Helicopter、TankTreader、Bunker、Gunon、Meduzi、DemonWall、GiantPowderSkull、Infinilich。反射调用和 watchdog 不证明每段原生副作用可安全完整回放。 来源：`src/EtgMultiplayerDeathStreamWire.cs:22`；`src/EtgMultiplayerBossDeath.cs:32`；`src/EtgMultiplayerBossDeath.cs:110`
  已有测试线索（未运行）：`tests/BossCoopDeathTests.cs`、`tests/BossPresentationLifetimeTests.cs`。

- `E` 敌人身体/出生/退休：0x10 姿态/影子帧、0x13 出生、0x11 移除及副本武器/手/剪影显隐处理；只证明相关 AIActor 展示通道存在，不包含任意脚本、Unity Animation 骨架或独立 UI。 来源：`src/EtgMultiplayerMod.cs:57`；`src/EtgMultiplayerMod.cs:79`；`src/EtgMultiplayerMod.cs:83`；`src/EtgMultiplayerEnemyVisuals.cs:310`；`src/EtgMultiplayerEnemyVisuals.cs:338`
  已有测试线索（未运行）：`tests/BossRuntimeTests.cs`。

- `F` 路线/出口/团队结算：0x0B/0x0C 换层、出口门禁和团队结算；Past 场景有目的地支持，但 END_TIMES 的 Ark 被替换为团队胜利，不执行原生 Clockhair/Past 流程。路线可描述不代表 Past Boss 演出已支持。 来源：`src/EtgMultiplayerFloors.cs:12`；`src/EtgMultiplayerFloors.cs:49`；`src/EtgMultiplayerFloors.cs:109`；`src/EtgMultiplayerExits.cs:27`；`src/EtgMultiplayerTeamSettlement.cs:31`
  已有测试线索（未运行）：`tests/ArkSettlementTests.cs`、`tests/BossRushFloorTests.cs`、`tests/BossRushVictoryTests.cs`。

- `J` 黑化/Jammed：已有黑化分配/状态协议及强制/禁止状态、表现处理；双巫妖 CosmicTex 等额外材质不因黑化状态同步而自动覆盖。 来源：`src/EtgMultiplayerJammed.cs:17`；`src/EtgMultiplayerJammed.cs:220`；`src/EtgMultiplayerJammed.cs:394`；`src/EtgMultiplayerJammed.cs:440`
  已有测试线索（未运行）：`tests/JammedVisualTests.cs`、`tests/FourPlayerJammedScenario.cs`。

- `P` 弹幕/光束及既有专项：世界弹体、玩家弹体/网格、SkyRocket 等已有独立通道；具体轨迹与阵列由 #23 及现有实例票追踪。本矩阵只记录 Boss 表现关联，不据弹体存在推导周边演出通过。 来源：`src/EtgMultiplayerProjectiles.cs:548`；`src/EtgMultiplayerProjectiles.cs:1104`；`src/EtgMultiplayerPlayerShots.cs:315`；`src/EtgMultiplayerPlayerMeshes.cs:242`；`src/EtgMultiplayerRocketSync.cs:132`

- `R` 房间表现/灯光/音乐：0x74 房间状态与 0xB8 灯光快照；水面/黑房/清房和 RoomMusic 通知已有实现。它们不是所有 AdditionalBraveLight、Pixelator 后处理、震屏或 Boss 专曲的通用同步。 来源：`src/EtgMultiplayerRooms.cs:13`；`src/EtgMultiplayerRoomLighting.cs:19`；`src/EtgMultiplayerRoomLightingWire.cs:8`；`src/EtgMultiplayerRoomDarkness.cs:7`；`src/EtgMultiplayerRoomMusic.cs:93`；`src/EtgMultiplayerRoomPresentation.cs:405`
  已有测试线索（未运行）：`tests/RoomDarknessTests.cs`、`tests/RoomLightingIntegrationTests.cs`。

## 门之王 Door Lord：真实门替换、入场与光束

条目：`door-lord`。路线：隐藏替代 Boss，实际可替代楼层/房型由资源表确认。

资源绑定：BossDoorMimicIntroDoer/DeathController；门、phantom blocker 与演员并存。

MI/C 已有入场与 beam 实现；不能只看 Actor 死亡而留下原门或 blocker。

关联：#13、#14、#15、#75、#76。这些是引用关系，不是给 #23/#25 新增阻塞依赖。

### door-lord-hidden / Door Lord / Boss Door Mimic

独立测试 ID：`boss-presentation/door-lord-hidden`；`planned_not_implemented`。

| 阶段 | 身体动画 | 附属对象 | 粒子/拖尾/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐 |
| --- | --- | --- | --- | --- | --- | --- |
| 入场 N1 | **A/P** `B+MI` 门到 Boss 的入场变化 | **A/P** `MI+C+R` 真实门、门框、phantom blocker | **C/P** `MI+C` 门变形/子对象材质 | **U/U** `R` 专属灯光、震屏、后处理未在此默认项确认 | **C/P** `B` GenericIntro 的卡片、锁输入、镜头与 HUD；具体绑定待核 | **C/P** `A+R` 通用入场/音乐与动画事件；脚本直发事件另核 |
| 战斗 N2 | **A/P** `E+B` AIActor 身体动作、姿态、显隐和生命值；不含任意附属驱动 | **A/P** `C+MI` 门体子对象 | **C/P** `MI+P` 独立光束通道；Puke 蛇/呼吸环另见 #75/#76 | **U/U** `R` 本 Boss 的独立灯光/屏幕效果待核 | **C/P** `B` Boss 血条；战斗中特殊缩放/锁镜头另核 | **C/P** `A+R` 动画事件/房间战斗音乐；专属脚本发声不自动覆盖 |
| 转阶段 N3 | **U/U** `E+B` 未确认独立形态转换；攻击内状态切换不自动称多阶段 Boss | **U/U** `C+E` 转阶段附属对象适用性待核 | **U/U** `C` 转阶段特效适用性待核 | **U/U** `R` 转阶段灯光/屏幕效果适用性待核 | **U/U** `B` 转阶段镜头/UI 适用性待核 | **U/U** `A+R` 转阶段音效/音乐适用性待核 |
| 死亡 N4 | **A/P** `E+D` 门 Boss 死亡；非 D 手动白名单 | **A/U** `MI+R` 原门和阻挡的退休/复原 | **U/U** `D` 独立死亡粒子/材质待核 | **U/U** `R` 死亡灯光/震屏/淡出不能套用枪龙 DV | **C/P** `B` Boss 血条退休；死亡专用镜头不由此证明 | **C/U** `A+R` HealthHaver 及脚本死亡音效/音乐；四音频 callsite 并非全局捕获 |
| 退场 N5 | **C/P** `E+D` 实体退休/尸体末态；不是所有原生退场动画已回放 | **A/U** `MI+R` 门/phantom blocker 清理 | **A/P** `MI` beam 终止 | **U/U** `R` 环境、灯光、后处理复原待核 | **A/P** `B+R` 通路恢复/血条和入场控制状态复原 | **C/P** `R+A` 清房音乐通知存在；遗留循环/专曲停止待核 |

原生来源按行关联到该行六格；U 格只有检索上下文，不因此变成已确认机制。
- N1：`decompiled/GenericIntroDoer.cs:532`；`decompiled/BossDoorMimicIntroDoer.cs:81`；`decompiled/BossDoorMimicIntroDoer.cs:115`
- N2：`decompiled/AIAnimator.cs:344`；`decompiled/HealthHaver.cs:385`；`decompiled/BossDoorMimicIntroDoer.cs:7`
- N3：本条尚未确认原生来源；保持 U，不按 N/A 排除。
- N4：`decompiled/HealthHaver.cs:817`；`decompiled/HealthHaver.cs:1305`；`decompiled/BossDoorMimicDeathController.cs:15`
- N5：`decompiled/HealthHaver.cs:1305`；`decompiled/BossDoorMimicDeathController.cs:15`

### 相关实现

- `A` 编排音频事件：0xBF/0xC0 捕获/可靠投递/播放；仅挂 tk2d ProcessEvents、WarpClipToLocalTime、AIActor.HandleAnimationEvent、AudioAnimatorListener.HandleAnimationEvent 四处。不是全局 PostEvent 钩子，脚本直发和阶段音乐须另核；ACK 不等于实际发声。 来源：`src/EtgMultiplayerAuthoredAudioCapture.cs:75`；`src/EtgMultiplayerAuthoredAudioDelivery.cs:9`；`src/EtgMultiplayerAuthoredAudioPlayback.cs:1`
  已有测试线索（未运行）：`tests/AuthoredAudioCaptureTests.cs`、`tests/AuthoredAudioWorldRouteTests.cs`、`tests/AuthoredAudioPlaybackTests.cs`。

- `B` Boss 状态/集结：0x70/104B 的健康、显隐、颜色、高度、intro phase、Boss 卡/血条及入场镜头；0x75/0x76 集结。根位置属 E。客户端不执行原生 intro 生命周期，不能指望 SpecificIntro 自动补效果。 来源：`src/EtgMultiplayerBosses.cs:13`；`src/EtgMultiplayerBosses.cs:62`；`src/EtgMultiplayerBosses.cs:546`；`src/EtgMultiplayerBosses.cs:573`；`src/EtgMultiplayerBossAssembly.cs:13`；`src/EtgMultiplayerBossAssembly.cs:162`
  已有测试线索（未运行）：`tests/BossBarTests.cs`、`tests/BossIntroMinimapTests.cs`、`tests/BossAssemblyRuntimeTests.cs`、`tests/FourPlayerBossCasesScenario.cs`。

- `C` 白名单 Boss 子精灵：0xAD；BulletKingIntro、四个指定 GUID、DoorMimic、普通 DraGunIntro、HighPriest、TankTreader、Statue 条件白名单。采样子精灵位置/帧/显隐/颜色及有限材质，不是任意粒子/模型/灯光通道。 来源：`src/EtgMultiplayerBossChildren.cs:59`；`src/EtgMultiplayerBossChildren.cs:166`；`src/EtgMultiplayerBossChildren.cs:281`；`src/EtgMultiplayerBossChildren.cs:403`；`src/EtgMultiplayerBossChildrenWire.cs:8`
  已有测试线索（未运行）：`tests/BossChildrenCoverageTests.cs`、`tests/BossChildMaterialTests.cs`、`tests/BossChildrenWireTests.cs`。

- `D` 敌人死亡/手动死亡演出：0x1A/0xA4 终态与手动演出白名单：BulletKing、Blobulord、Helicopter、TankTreader、Bunker、Gunon、Meduzi、DemonWall、GiantPowderSkull、Infinilich。反射调用和 watchdog 不证明每段原生副作用可安全完整回放。 来源：`src/EtgMultiplayerDeathStreamWire.cs:22`；`src/EtgMultiplayerBossDeath.cs:32`；`src/EtgMultiplayerBossDeath.cs:110`
  已有测试线索（未运行）：`tests/BossCoopDeathTests.cs`、`tests/BossPresentationLifetimeTests.cs`。

- `E` 敌人身体/出生/退休：0x10 姿态/影子帧、0x13 出生、0x11 移除及副本武器/手/剪影显隐处理；只证明相关 AIActor 展示通道存在，不包含任意脚本、Unity Animation 骨架或独立 UI。 来源：`src/EtgMultiplayerMod.cs:57`；`src/EtgMultiplayerMod.cs:79`；`src/EtgMultiplayerMod.cs:83`；`src/EtgMultiplayerEnemyVisuals.cs:310`；`src/EtgMultiplayerEnemyVisuals.cs:338`
  已有测试线索（未运行）：`tests/BossRuntimeTests.cs`。

- `MI` Door Lord 入场/光束：MimicIntro、C 及 0xBA 光束专项；真实门与 phantom blocker 不是根精灵。 来源：`src/EtgMultiplayerMimicIntro.cs:1`；`src/EtgMultiplayerMimicBeamWire.cs:33`；`src/EtgMultiplayerMimicBeam.cs:1`
  已有测试线索（未运行）：`tests/MimicIntroPresentationTests.cs`、`tests/MimicBeamRuntimeTests.cs`。

- `P` 弹幕/光束及既有专项：世界弹体、玩家弹体/网格、SkyRocket 等已有独立通道；具体轨迹与阵列由 #23 及现有实例票追踪。本矩阵只记录 Boss 表现关联，不据弹体存在推导周边演出通过。 来源：`src/EtgMultiplayerProjectiles.cs:548`；`src/EtgMultiplayerProjectiles.cs:1104`；`src/EtgMultiplayerPlayerShots.cs:315`；`src/EtgMultiplayerPlayerMeshes.cs:242`；`src/EtgMultiplayerRocketSync.cs:132`

- `R` 房间表现/灯光/音乐：0x74 房间状态与 0xB8 灯光快照；水面/黑房/清房和 RoomMusic 通知已有实现。它们不是所有 AdditionalBraveLight、Pixelator 后处理、震屏或 Boss 专曲的通用同步。 来源：`src/EtgMultiplayerRooms.cs:13`；`src/EtgMultiplayerRoomLighting.cs:19`；`src/EtgMultiplayerRoomLightingWire.cs:8`；`src/EtgMultiplayerRoomDarkness.cs:7`；`src/EtgMultiplayerRoomMusic.cs:93`；`src/EtgMultiplayerRoomPresentation.cs:405`
  已有测试线索（未运行）：`tests/RoomDarknessTests.cs`、`tests/RoomLightingIntegrationTests.cs`。

## R&G 阿古尼姆 Agunim/Helicopter：旋翼、坠机与音量状态

条目：`rng-agunim`。路线：隐藏 R&G Department。

资源绑定：HelicopterIntroDoer/DeathController；不是 Bullet 过去的 Agunim 控制器。

名字相近但两票独立。D 已有 Helicopter 手动死亡；旋翼/环境声音及音量状态不能由普通动画音频推出。

关联：#13、#14、#15、#70。这些是引用关系，不是给 #23/#25 新增阻塞依赖。

### agunim-rng-helicopter / R&G Agunim

独立测试 ID：`boss-presentation/agunim-rng-helicopter`；`planned_not_implemented`。

| 阶段 | 身体动画 | 附属对象 | 粒子/拖尾/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐 |
| --- | --- | --- | --- | --- | --- | --- |
| 入场 N1 | **C/P** `E+B` 实际绑定 Generic/SpecificIntro 后的根精灵、显隐、入场相位 | **A/U** `C` 旋翼/飞行机体多部件 | **U/U** `C` 独立粒子、拖尾、材质未在此默认项确认 | **U/U** `R` 专属灯光、震屏、后处理未在此默认项确认 | **A/P** `B` 0.75 入场镜头 | **A/U** `A+R` helicopter_loop 和 Volume_Lower 起停/状态 |
| 战斗 N2 | **A/P** `E+B` AIActor 身体动作、姿态、显隐和生命值；不含任意附属驱动 | **C/U** `C` 旋翼持续动作 | **C/P** `P` Lightning 短命节点见 #70；不是把它认作 Beam | **U/U** `R` 本 Boss 的独立灯光/屏幕效果待核 | **C/P** `B` Boss 血条；战斗中特殊缩放/锁镜头另核 | **C/P** `A+R` 动画事件/房间战斗音乐；专属脚本发声不自动覆盖 |
| 转阶段 N3 | **U/U** `E+B` 未确认独立形态转换；攻击内状态切换不自动称多阶段 Boss | **U/U** `C+E` 转阶段附属对象适用性待核 | **U/U** `C` 转阶段特效适用性待核 | **U/U** `R` 转阶段灯光/屏幕效果适用性待核 | **U/U** `B` 转阶段镜头/UI 适用性待核 | **U/U** `A+R` 转阶段音效/音乐适用性待核 |
| 死亡 N4 | **A/P** `D` 坠机/下沉 | **A/P** `D+C` 碎片与坠落机体 | **A/P** `D` 大小爆炸 | **U/U** `R` 死亡灯光/震屏/淡出不能套用枪龙 DV | **A/U** `D+B` 坠机与镜头缩放恢复 | **A/U** `D+A` 死亡声、循环停止与音量状态还原 |
| 退场 N5 | **A/U** `D+F` 飞行/坠落后玩家离场 | **U/U** `C+E` 遗留对象、奖励关联物及其回收待核 | **U/U** `D` 离体粒子/拖尾消散和材质恢复待核 | **U/U** `R` 环境、灯光、后处理复原待核 | **A/U** `D+F` 角色/镜头控制恢复 | **A/U** `A+R` Stop_State_Volume_Lower 与音乐恢复 |

原生来源按行关联到该行六格；U 格只有检索上下文，不因此变成已确认机制。
- N1：`decompiled/GenericIntroDoer.cs:532`；`decompiled/HelicopterIntroDoer.cs:35`
- N2：`decompiled/AIAnimator.cs:344`；`decompiled/HealthHaver.cs:385`；`decompiled/HelicopterIntroDoer.cs:6`
- N3：本条尚未确认原生来源；保持 U，不按 N/A 排除。
- N4：`decompiled/HealthHaver.cs:817`；`decompiled/HealthHaver.cs:1305`；`decompiled/HelicopterDeathController.cs:35`；`decompiled/HelicopterDeathController.cs:63`；`decompiled/HelicopterDeathController.cs:132`
- N5：`decompiled/HealthHaver.cs:1305`；`decompiled/HelicopterDeathController.cs:102`

### 相关实现

- `A` 编排音频事件：0xBF/0xC0 捕获/可靠投递/播放；仅挂 tk2d ProcessEvents、WarpClipToLocalTime、AIActor.HandleAnimationEvent、AudioAnimatorListener.HandleAnimationEvent 四处。不是全局 PostEvent 钩子，脚本直发和阶段音乐须另核；ACK 不等于实际发声。 来源：`src/EtgMultiplayerAuthoredAudioCapture.cs:75`；`src/EtgMultiplayerAuthoredAudioDelivery.cs:9`；`src/EtgMultiplayerAuthoredAudioPlayback.cs:1`
  已有测试线索（未运行）：`tests/AuthoredAudioCaptureTests.cs`、`tests/AuthoredAudioWorldRouteTests.cs`、`tests/AuthoredAudioPlaybackTests.cs`。

- `B` Boss 状态/集结：0x70/104B 的健康、显隐、颜色、高度、intro phase、Boss 卡/血条及入场镜头；0x75/0x76 集结。根位置属 E。客户端不执行原生 intro 生命周期，不能指望 SpecificIntro 自动补效果。 来源：`src/EtgMultiplayerBosses.cs:13`；`src/EtgMultiplayerBosses.cs:62`；`src/EtgMultiplayerBosses.cs:546`；`src/EtgMultiplayerBosses.cs:573`；`src/EtgMultiplayerBossAssembly.cs:13`；`src/EtgMultiplayerBossAssembly.cs:162`
  已有测试线索（未运行）：`tests/BossBarTests.cs`、`tests/BossIntroMinimapTests.cs`、`tests/BossAssemblyRuntimeTests.cs`、`tests/FourPlayerBossCasesScenario.cs`。

- `C` 白名单 Boss 子精灵：0xAD；BulletKingIntro、四个指定 GUID、DoorMimic、普通 DraGunIntro、HighPriest、TankTreader、Statue 条件白名单。采样子精灵位置/帧/显隐/颜色及有限材质，不是任意粒子/模型/灯光通道。 来源：`src/EtgMultiplayerBossChildren.cs:59`；`src/EtgMultiplayerBossChildren.cs:166`；`src/EtgMultiplayerBossChildren.cs:281`；`src/EtgMultiplayerBossChildren.cs:403`；`src/EtgMultiplayerBossChildrenWire.cs:8`
  已有测试线索（未运行）：`tests/BossChildrenCoverageTests.cs`、`tests/BossChildMaterialTests.cs`、`tests/BossChildrenWireTests.cs`。

- `D` 敌人死亡/手动死亡演出：0x1A/0xA4 终态与手动演出白名单：BulletKing、Blobulord、Helicopter、TankTreader、Bunker、Gunon、Meduzi、DemonWall、GiantPowderSkull、Infinilich。反射调用和 watchdog 不证明每段原生副作用可安全完整回放。 来源：`src/EtgMultiplayerDeathStreamWire.cs:22`；`src/EtgMultiplayerBossDeath.cs:32`；`src/EtgMultiplayerBossDeath.cs:110`
  已有测试线索（未运行）：`tests/BossCoopDeathTests.cs`、`tests/BossPresentationLifetimeTests.cs`。

- `E` 敌人身体/出生/退休：0x10 姿态/影子帧、0x13 出生、0x11 移除及副本武器/手/剪影显隐处理；只证明相关 AIActor 展示通道存在，不包含任意脚本、Unity Animation 骨架或独立 UI。 来源：`src/EtgMultiplayerMod.cs:57`；`src/EtgMultiplayerMod.cs:79`；`src/EtgMultiplayerMod.cs:83`；`src/EtgMultiplayerEnemyVisuals.cs:310`；`src/EtgMultiplayerEnemyVisuals.cs:338`
  已有测试线索（未运行）：`tests/BossRuntimeTests.cs`。

- `F` 路线/出口/团队结算：0x0B/0x0C 换层、出口门禁和团队结算；Past 场景有目的地支持，但 END_TIMES 的 Ark 被替换为团队胜利，不执行原生 Clockhair/Past 流程。路线可描述不代表 Past Boss 演出已支持。 来源：`src/EtgMultiplayerFloors.cs:12`；`src/EtgMultiplayerFloors.cs:49`；`src/EtgMultiplayerFloors.cs:109`；`src/EtgMultiplayerExits.cs:27`；`src/EtgMultiplayerTeamSettlement.cs:31`
  已有测试线索（未运行）：`tests/ArkSettlementTests.cs`、`tests/BossRushFloorTests.cs`、`tests/BossRushVictoryTests.cs`。

- `P` 弹幕/光束及既有专项：世界弹体、玩家弹体/网格、SkyRocket 等已有独立通道；具体轨迹与阵列由 #23 及现有实例票追踪。本矩阵只记录 Boss 表现关联，不据弹体存在推导周边演出通过。 来源：`src/EtgMultiplayerProjectiles.cs:548`；`src/EtgMultiplayerProjectiles.cs:1104`；`src/EtgMultiplayerPlayerShots.cs:315`；`src/EtgMultiplayerPlayerMeshes.cs:242`；`src/EtgMultiplayerRocketSync.cs:132`

- `R` 房间表现/灯光/音乐：0x74 房间状态与 0xB8 灯光快照；水面/黑房/清房和 RoomMusic 通知已有实现。它们不是所有 AdditionalBraveLight、Pixelator 后处理、震屏或 Boss 专曲的通用同步。 来源：`src/EtgMultiplayerRooms.cs:13`；`src/EtgMultiplayerRoomLighting.cs:19`；`src/EtgMultiplayerRoomLightingWire.cs:8`；`src/EtgMultiplayerRoomDarkness.cs:7`；`src/EtgMultiplayerRoomMusic.cs:93`；`src/EtgMultiplayerRoomPresentation.cs:405`
  已有测试线索（未运行）：`tests/RoomDarknessTests.cs`、`tests/RoomLightingIntegrationTests.cs`。

## 布洛克纳 Blockner：骑士随从与复仇战

条目：`blockner`。路线：教程复仇关联小 Boss。

资源绑定：ManfredsRivalIntroDoer 与 Knights/NPCKnightsController；具名 Prefab/房间触发待核。

入场显式遍历同房其他 AIActor 加入 animators，不只是 Boss 自己。

关联：#13、#14、#15。这些是引用关系，不是给 #23/#25 新增阻塞依赖。

### blockner-revenge / Blockner 复仇战

独立测试 ID：`boss-presentation/blockner-revenge`；`planned_not_implemented`。

| 阶段 | 身体动画 | 附属对象 | 粒子/拖尾/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐 |
| --- | --- | --- | --- | --- | --- | --- |
| 入场 N1 | **A/P** `E+B` Boss 与骑士共同入场 | **A/U** `E+B` 同房骑士加入入场 animators、锁面向 | **U/U** `C` 独立粒子、拖尾、材质未在此默认项确认 | **U/U** `R` 专属灯光、震屏、后处理未在此默认项确认 | **C/P** `B` GenericIntro 的卡片、锁输入、镜头与 HUD；具体绑定待核 | **C/P** `A+R` 通用入场/音乐与动画事件；脚本直发事件另核 |
| 战斗 N2 | **A/P** `E+B` AIActor 身体动作、姿态、显隐和生命值；不含任意附属驱动 | **A/P** `E` 骑士/NPC 骑士独立身份与显示 | **C/U** `P+C` 盾击/盾投/魔法相关表现需资源绑定 | **U/U** `R` 本 Boss 的独立灯光/屏幕效果待核 | **C/P** `B` Boss 血条；战斗中特殊缩放/锁镜头另核 | **C/P** `A+R` 动画事件/房间战斗音乐；专属脚本发声不自动覆盖 |
| 转阶段 N3 | **U/U** `E+B` 未确认独立形态转换；攻击内状态切换不自动称多阶段 Boss | **U/U** `C+E` 转阶段附属对象适用性待核 | **U/U** `C` 转阶段特效适用性待核 | **U/U** `R` 转阶段灯光/屏幕效果适用性待核 | **U/U** `B` 转阶段镜头/UI 适用性待核 | **U/U** `A+R` 转阶段音效/音乐适用性待核 |
| 死亡 N4 | **C/P** `E+D` 普通死亡或手动死亡分支须核对真实控制器 | **C/U** `E+D` Boss 死亡与骑士终态关联 | **U/U** `D` 独立死亡粒子/材质待核 | **U/U** `R` 死亡灯光/震屏/淡出不能套用枪龙 DV | **C/P** `B` Boss 血条退休；死亡专用镜头不由此证明 | **C/U** `A+R` HealthHaver 及脚本死亡音效/音乐；四音频 callsite 并非全局捕获 |
| 退场 N5 | **C/P** `E+D` 实体退休/尸体末态；不是所有原生退场动画已回放 | **A/U** `E+B` OnCleanup 骑士面向/行为状态不能由 Boss 根退休推出 | **U/U** `D` 离体粒子/拖尾消散和材质恢复待核 | **U/U** `R` 环境、灯光、后处理复原待核 | **C/R** `F+B` 教程复仇进度/后续对白独立核对 | **C/P** `R+A` 清房音乐通知存在；遗留循环/专曲停止待核 |

原生来源按行关联到该行六格；U 格只有检索上下文，不因此变成已确认机制。
- N1：`decompiled/GenericIntroDoer.cs:532`；`decompiled/ManfredsRivalIntroDoer.cs:15`
- N2：`decompiled/AIAnimator.cs:344`；`decompiled/HealthHaver.cs:385`；`decompiled/ManfredsRivalKnightsController.cs:12`；`decompiled/ManfredsRivalNPCKnightsController.cs:13`
- N3：本条尚未确认原生来源；保持 U，不按 N/A 排除。
- N4：`decompiled/HealthHaver.cs:817`；`decompiled/HealthHaver.cs:1305`；`decompiled/ManfredsRivalKnightsController.cs:12`
- N5：`decompiled/HealthHaver.cs:1305`；`decompiled/ManfredsRivalIntroDoer.cs:30`

### 相关实现

- `A` 编排音频事件：0xBF/0xC0 捕获/可靠投递/播放；仅挂 tk2d ProcessEvents、WarpClipToLocalTime、AIActor.HandleAnimationEvent、AudioAnimatorListener.HandleAnimationEvent 四处。不是全局 PostEvent 钩子，脚本直发和阶段音乐须另核；ACK 不等于实际发声。 来源：`src/EtgMultiplayerAuthoredAudioCapture.cs:75`；`src/EtgMultiplayerAuthoredAudioDelivery.cs:9`；`src/EtgMultiplayerAuthoredAudioPlayback.cs:1`
  已有测试线索（未运行）：`tests/AuthoredAudioCaptureTests.cs`、`tests/AuthoredAudioWorldRouteTests.cs`、`tests/AuthoredAudioPlaybackTests.cs`。

- `B` Boss 状态/集结：0x70/104B 的健康、显隐、颜色、高度、intro phase、Boss 卡/血条及入场镜头；0x75/0x76 集结。根位置属 E。客户端不执行原生 intro 生命周期，不能指望 SpecificIntro 自动补效果。 来源：`src/EtgMultiplayerBosses.cs:13`；`src/EtgMultiplayerBosses.cs:62`；`src/EtgMultiplayerBosses.cs:546`；`src/EtgMultiplayerBosses.cs:573`；`src/EtgMultiplayerBossAssembly.cs:13`；`src/EtgMultiplayerBossAssembly.cs:162`
  已有测试线索（未运行）：`tests/BossBarTests.cs`、`tests/BossIntroMinimapTests.cs`、`tests/BossAssemblyRuntimeTests.cs`、`tests/FourPlayerBossCasesScenario.cs`。

- `C` 白名单 Boss 子精灵：0xAD；BulletKingIntro、四个指定 GUID、DoorMimic、普通 DraGunIntro、HighPriest、TankTreader、Statue 条件白名单。采样子精灵位置/帧/显隐/颜色及有限材质，不是任意粒子/模型/灯光通道。 来源：`src/EtgMultiplayerBossChildren.cs:59`；`src/EtgMultiplayerBossChildren.cs:166`；`src/EtgMultiplayerBossChildren.cs:281`；`src/EtgMultiplayerBossChildren.cs:403`；`src/EtgMultiplayerBossChildrenWire.cs:8`
  已有测试线索（未运行）：`tests/BossChildrenCoverageTests.cs`、`tests/BossChildMaterialTests.cs`、`tests/BossChildrenWireTests.cs`。

- `D` 敌人死亡/手动死亡演出：0x1A/0xA4 终态与手动演出白名单：BulletKing、Blobulord、Helicopter、TankTreader、Bunker、Gunon、Meduzi、DemonWall、GiantPowderSkull、Infinilich。反射调用和 watchdog 不证明每段原生副作用可安全完整回放。 来源：`src/EtgMultiplayerDeathStreamWire.cs:22`；`src/EtgMultiplayerBossDeath.cs:32`；`src/EtgMultiplayerBossDeath.cs:110`
  已有测试线索（未运行）：`tests/BossCoopDeathTests.cs`、`tests/BossPresentationLifetimeTests.cs`。

- `E` 敌人身体/出生/退休：0x10 姿态/影子帧、0x13 出生、0x11 移除及副本武器/手/剪影显隐处理；只证明相关 AIActor 展示通道存在，不包含任意脚本、Unity Animation 骨架或独立 UI。 来源：`src/EtgMultiplayerMod.cs:57`；`src/EtgMultiplayerMod.cs:79`；`src/EtgMultiplayerMod.cs:83`；`src/EtgMultiplayerEnemyVisuals.cs:310`；`src/EtgMultiplayerEnemyVisuals.cs:338`
  已有测试线索（未运行）：`tests/BossRuntimeTests.cs`。

- `F` 路线/出口/团队结算：0x0B/0x0C 换层、出口门禁和团队结算；Past 场景有目的地支持，但 END_TIMES 的 Ark 被替换为团队胜利，不执行原生 Clockhair/Past 流程。路线可描述不代表 Past Boss 演出已支持。 来源：`src/EtgMultiplayerFloors.cs:12`；`src/EtgMultiplayerFloors.cs:49`；`src/EtgMultiplayerFloors.cs:109`；`src/EtgMultiplayerExits.cs:27`；`src/EtgMultiplayerTeamSettlement.cs:31`
  已有测试线索（未运行）：`tests/ArkSettlementTests.cs`、`tests/BossRushFloorTests.cs`、`tests/BossRushVictoryTests.cs`。

- `P` 弹幕/光束及既有专项：世界弹体、玩家弹体/网格、SkyRocket 等已有独立通道；具体轨迹与阵列由 #23 及现有实例票追踪。本矩阵只记录 Boss 表现关联，不据弹体存在推导周边演出通过。 来源：`src/EtgMultiplayerProjectiles.cs:548`；`src/EtgMultiplayerProjectiles.cs:1104`；`src/EtgMultiplayerPlayerShots.cs:315`；`src/EtgMultiplayerPlayerMeshes.cs:242`；`src/EtgMultiplayerRocketSync.cs:132`

- `R` 房间表现/灯光/音乐：0x74 房间状态与 0xB8 灯光快照；水面/黑房/清房和 RoomMusic 通知已有实现。它们不是所有 AdditionalBraveLight、Pixelator 后处理、震屏或 Boss 专曲的通用同步。 来源：`src/EtgMultiplayerRooms.cs:13`；`src/EtgMultiplayerRoomLighting.cs:19`；`src/EtgMultiplayerRoomLightingWire.cs:8`；`src/EtgMultiplayerRoomDarkness.cs:7`；`src/EtgMultiplayerRoomMusic.cs:93`；`src/EtgMultiplayerRoomPresentation.cs:405`
  已有测试线索（未运行）：`tests/RoomDarknessTests.cs`、`tests/RoomLightingIntegrationTests.cs`。

## 幽灵布洛克纳 Phantom Blockner：小 Boss 资源身份与幽灵表现

条目：`phantom-blockner`。路线：隐藏/随机小 Boss。

资源绑定：GungeonFlags 中有 BOSSKILLED_MINI_PHANTOM_BLOCKNER；尚缺此命名 Prefab/FSM 到 ManfredsRival 或其他控制器的精确绑定。

单独保留，不把普通 Blockner 的随从、死亡或对话自动复制过来。优先完成资源身份这个基础能力。

关联：#13、#14、#15。这些是引用关系，不是给 #23/#25 新增阻塞依赖。

### blockner-phantom-mini / Phantom Blockner

独立测试 ID：`boss-presentation/blockner-phantom-mini`；`planned_not_implemented`。

| 阶段 | 身体动画 | 附属对象 | 粒子/拖尾/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐 |
| --- | --- | --- | --- | --- | --- | --- |
| 入场 N1 | **C/U** `E+B` 小 Boss 实际 GUID/intro/FSM 待核 | **U/U** `C` 独立附属对象须按该 Prefab 核对，不能由根精灵推断 | **C/U** `J+C` 幽灵材质不是普通黑化的当然别名 | **U/U** `R` 专属灯光、震屏、后处理未在此默认项确认 | **C/P** `B` GenericIntro 的卡片、锁输入、镜头与 HUD；具体绑定待核 | **C/P** `A+R` 通用入场/音乐与动画事件；脚本直发事件另核 |
| 战斗 N2 | **C/P** `E+B` AIActor 通用能力仅为候选；动作集/资源未绑定 | **U/U** `C+E` 不沿用普通 Blockner 骑士数量/对象假设 | **U/U** `P+C` 弹体可见不等于非弹体特效完整 | **U/U** `R` 本 Boss 的独立灯光/屏幕效果待核 | **C/P** `B` Boss 血条；战斗中特殊缩放/锁镜头另核 | **C/P** `A+R` 动画事件/房间战斗音乐；专属脚本发声不自动覆盖 |
| 转阶段 N3 | **U/U** `E+B` 未确认独立形态转换；攻击内状态切换不自动称多阶段 Boss | **U/U** `C+E` 转阶段附属对象适用性待核 | **U/U** `C` 转阶段特效适用性待核 | **U/U** `R` 转阶段灯光/屏幕效果适用性待核 | **U/U** `B` 转阶段镜头/UI 适用性待核 | **U/U** `A+R` 转阶段音效/音乐适用性待核 |
| 死亡 N4 | **C/U** `D+E` 实际死亡动画/控制器/FSM 待资源核对 | **U/U** `D+C` 碎片、死亡替身、附属对象退休待核 | **U/U** `D` 独立死亡粒子/材质待核 | **U/U** `R` 死亡灯光/震屏/淡出不能套用枪龙 DV | **C/P** `B` Boss 血条退休；死亡专用镜头不由此证明 | **C/U** `A+R` HealthHaver 及脚本死亡音效/音乐；四音频 callsite 并非全局捕获 |
| 退场 N5 | **C/P** `E+D` 实体退休/尸体末态；不是所有原生退场动画已回放 | **U/U** `C+E` 遗留对象、奖励关联物及其回收待核 | **C/U** `C+D` 幽灵消散/材质收尾待绑定 | **U/U** `R` 环境、灯光、后处理复原待核 | **C/R** `B+R+F` 血条/房间出口有通道；具体退场镜头/UI 生命周期待核 | **C/P** `R+A` 清房音乐通知存在；遗留循环/专曲停止待核 |

原生来源按行关联到该行六格；U 格只有检索上下文，不因此变成已确认机制。
- N1：`decompiled/GenericIntroDoer.cs:532`；`decompiled/GungeonFlags.cs:85`
- N2：`decompiled/AIAnimator.cs:344`；`decompiled/HealthHaver.cs:385`；`decompiled/GungeonFlags.cs:85`
- N3：本条尚未确认原生来源；保持 U，不按 N/A 排除。
- N4：`decompiled/HealthHaver.cs:817`；`decompiled/HealthHaver.cs:1305`；`decompiled/GungeonFlags.cs:85`
- N5：`decompiled/HealthHaver.cs:1305`；`decompiled/GungeonFlags.cs:85`

### 相关实现

- `A` 编排音频事件：0xBF/0xC0 捕获/可靠投递/播放；仅挂 tk2d ProcessEvents、WarpClipToLocalTime、AIActor.HandleAnimationEvent、AudioAnimatorListener.HandleAnimationEvent 四处。不是全局 PostEvent 钩子，脚本直发和阶段音乐须另核；ACK 不等于实际发声。 来源：`src/EtgMultiplayerAuthoredAudioCapture.cs:75`；`src/EtgMultiplayerAuthoredAudioDelivery.cs:9`；`src/EtgMultiplayerAuthoredAudioPlayback.cs:1`
  已有测试线索（未运行）：`tests/AuthoredAudioCaptureTests.cs`、`tests/AuthoredAudioWorldRouteTests.cs`、`tests/AuthoredAudioPlaybackTests.cs`。

- `B` Boss 状态/集结：0x70/104B 的健康、显隐、颜色、高度、intro phase、Boss 卡/血条及入场镜头；0x75/0x76 集结。根位置属 E。客户端不执行原生 intro 生命周期，不能指望 SpecificIntro 自动补效果。 来源：`src/EtgMultiplayerBosses.cs:13`；`src/EtgMultiplayerBosses.cs:62`；`src/EtgMultiplayerBosses.cs:546`；`src/EtgMultiplayerBosses.cs:573`；`src/EtgMultiplayerBossAssembly.cs:13`；`src/EtgMultiplayerBossAssembly.cs:162`
  已有测试线索（未运行）：`tests/BossBarTests.cs`、`tests/BossIntroMinimapTests.cs`、`tests/BossAssemblyRuntimeTests.cs`、`tests/FourPlayerBossCasesScenario.cs`。

- `C` 白名单 Boss 子精灵：0xAD；BulletKingIntro、四个指定 GUID、DoorMimic、普通 DraGunIntro、HighPriest、TankTreader、Statue 条件白名单。采样子精灵位置/帧/显隐/颜色及有限材质，不是任意粒子/模型/灯光通道。 来源：`src/EtgMultiplayerBossChildren.cs:59`；`src/EtgMultiplayerBossChildren.cs:166`；`src/EtgMultiplayerBossChildren.cs:281`；`src/EtgMultiplayerBossChildren.cs:403`；`src/EtgMultiplayerBossChildrenWire.cs:8`
  已有测试线索（未运行）：`tests/BossChildrenCoverageTests.cs`、`tests/BossChildMaterialTests.cs`、`tests/BossChildrenWireTests.cs`。

- `D` 敌人死亡/手动死亡演出：0x1A/0xA4 终态与手动演出白名单：BulletKing、Blobulord、Helicopter、TankTreader、Bunker、Gunon、Meduzi、DemonWall、GiantPowderSkull、Infinilich。反射调用和 watchdog 不证明每段原生副作用可安全完整回放。 来源：`src/EtgMultiplayerDeathStreamWire.cs:22`；`src/EtgMultiplayerBossDeath.cs:32`；`src/EtgMultiplayerBossDeath.cs:110`
  已有测试线索（未运行）：`tests/BossCoopDeathTests.cs`、`tests/BossPresentationLifetimeTests.cs`。

- `E` 敌人身体/出生/退休：0x10 姿态/影子帧、0x13 出生、0x11 移除及副本武器/手/剪影显隐处理；只证明相关 AIActor 展示通道存在，不包含任意脚本、Unity Animation 骨架或独立 UI。 来源：`src/EtgMultiplayerMod.cs:57`；`src/EtgMultiplayerMod.cs:79`；`src/EtgMultiplayerMod.cs:83`；`src/EtgMultiplayerEnemyVisuals.cs:310`；`src/EtgMultiplayerEnemyVisuals.cs:338`
  已有测试线索（未运行）：`tests/BossRuntimeTests.cs`。

- `F` 路线/出口/团队结算：0x0B/0x0C 换层、出口门禁和团队结算；Past 场景有目的地支持，但 END_TIMES 的 Ark 被替换为团队胜利，不执行原生 Clockhair/Past 流程。路线可描述不代表 Past Boss 演出已支持。 来源：`src/EtgMultiplayerFloors.cs:12`；`src/EtgMultiplayerFloors.cs:49`；`src/EtgMultiplayerFloors.cs:109`；`src/EtgMultiplayerExits.cs:27`；`src/EtgMultiplayerTeamSettlement.cs:31`
  已有测试线索（未运行）：`tests/ArkSettlementTests.cs`、`tests/BossRushFloorTests.cs`、`tests/BossRushVictoryTests.cs`。

- `J` 黑化/Jammed：已有黑化分配/状态协议及强制/禁止状态、表现处理；双巫妖 CosmicTex 等额外材质不因黑化状态同步而自动覆盖。 来源：`src/EtgMultiplayerJammed.cs:17`；`src/EtgMultiplayerJammed.cs:220`；`src/EtgMultiplayerJammed.cs:394`；`src/EtgMultiplayerJammed.cs:440`
  已有测试线索（未运行）：`tests/JammedVisualTests.cs`、`tests/FourPlayerJammedScenario.cs`。

- `P` 弹幕/光束及既有专项：世界弹体、玩家弹体/网格、SkyRocket 等已有独立通道；具体轨迹与阵列由 #23 及现有实例票追踪。本矩阵只记录 Boss 表现关联，不据弹体存在推导周边演出通过。 来源：`src/EtgMultiplayerProjectiles.cs:548`；`src/EtgMultiplayerProjectiles.cs:1104`；`src/EtgMultiplayerPlayerShots.cs:315`；`src/EtgMultiplayerPlayerMeshes.cs:242`；`src/EtgMultiplayerRocketSync.cs:132`

- `R` 房间表现/灯光/音乐：0x74 房间状态与 0xB8 灯光快照；水面/黑房/清房和 RoomMusic 通知已有实现。它们不是所有 AdditionalBraveLight、Pixelator 后处理、震屏或 Boss 专曲的通用同步。 来源：`src/EtgMultiplayerRooms.cs:13`；`src/EtgMultiplayerRoomLighting.cs:19`；`src/EtgMultiplayerRoomLightingWire.cs:8`；`src/EtgMultiplayerRoomDarkness.cs:7`；`src/EtgMultiplayerRoomMusic.cs:93`；`src/EtgMultiplayerRoomPresentation.cs:405`
  已有测试线索（未运行）：`tests/RoomDarknessTests.cs`、`tests/RoomLightingIntegrationTests.cs`。

## 炸弹人 Fuselier：浮动身体、机器人与火焰

条目：`fuselier`。路线：随机关联小 Boss。

资源绑定：FusebombFloatBehavior 与 FusebombBots1/Flames1；GungeonFlags 有具名小 Boss 标记，Prefab 仍需核对。

小 Boss 不从矩阵遗漏。死亡是否为独立爆炸控制器必须读取装配，不能只凭外形猜。

关联：#13、#14、#15。这些是引用关系，不是给 #23/#25 新增阻塞依赖。

### fuselier-mini / Fuselier

独立测试 ID：`boss-presentation/fuselier-mini`；`planned_not_implemented`。

| 阶段 | 身体动画 | 附属对象 | 粒子/拖尾/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐 |
| --- | --- | --- | --- | --- | --- | --- |
| 入场 N1 | **C/P** `E+B` 小 Boss 入场/浮动初态与实际 intro 绑定 | **U/U** `C` 独立附属对象须按该 Prefab 核对，不能由根精灵推断 | **U/U** `C` 独立粒子、拖尾、材质未在此默认项确认 | **U/U** `R` 专属灯光、震屏、后处理未在此默认项确认 | **C/P** `B` GenericIntro 的卡片、锁输入、镜头与 HUD；具体绑定待核 | **C/P** `A+R` 通用入场/音乐与动画事件；脚本直发事件另核 |
| 战斗 N2 | **A/P** `E` 原生浮动运动/动画 | **C/U** `E+P` Bots 脚本的派生对象身份需核原生资源 | **C/U** `P+C` 火焰/炸弹周边粒子和材质 | **U/U** `R` 本 Boss 的独立灯光/屏幕效果待核 | **C/P** `B` Boss 血条；战斗中特殊缩放/锁镜头另核 | **C/P** `A+R` 动画事件/房间战斗音乐；专属脚本发声不自动覆盖 |
| 转阶段 N3 | **U/U** `E+B` 未确认独立形态转换；攻击内状态切换不自动称多阶段 Boss | **U/U** `C+E` 转阶段附属对象适用性待核 | **U/U** `C` 转阶段特效适用性待核 | **U/U** `R` 转阶段灯光/屏幕效果适用性待核 | **U/U** `B` 转阶段镜头/UI 适用性待核 | **U/U** `A+R` 转阶段音效/音乐适用性待核 |
| 死亡 N4 | **C/P** `E+D` 普通死亡或手动死亡分支须核对真实控制器 | **U/U** `D+C` 碎片、死亡替身、附属对象退休待核 | **C/U** `D` 爆炸/消散实际装配待核，不凭类名宣布适用 | **U/U** `R` 死亡灯光/震屏/淡出不能套用枪龙 DV | **C/P** `B` Boss 血条退休；死亡专用镜头不由此证明 | **C/U** `A+R` HealthHaver 及脚本死亡音效/音乐；四音频 callsite 并非全局捕获 |
| 退场 N5 | **C/P** `E+D` 实体退休/尸体末态；不是所有原生退场动画已回放 | **C/U** `E+P` 派生对象是否继续存在及清房结果 | **U/U** `D` 离体粒子/拖尾消散和材质恢复待核 | **U/U** `R` 环境、灯光、后处理复原待核 | **C/R** `B+R+F` 血条/房间出口有通道；具体退场镜头/UI 生命周期待核 | **C/P** `R+A` 清房音乐通知存在；遗留循环/专曲停止待核 |

原生来源按行关联到该行六格；U 格只有检索上下文，不因此变成已确认机制。
- N1：`decompiled/GenericIntroDoer.cs:532`；`decompiled/FusebombFloatBehavior.cs:19`；`decompiled/GungeonFlags.cs:86`
- N2：`decompiled/AIAnimator.cs:344`；`decompiled/HealthHaver.cs:385`；`decompiled/FusebombFloatBehavior.cs:25`；`decompiled/FusebombBots1.cs:1`；`decompiled/FusebombFlames1.cs:1`
- N3：本条尚未确认原生来源；保持 U，不按 N/A 排除。
- N4：`decompiled/HealthHaver.cs:817`；`decompiled/HealthHaver.cs:1305`；`decompiled/GungeonFlags.cs:86`
- N5：`decompiled/HealthHaver.cs:1305`；`decompiled/FusebombBots1.cs:1`

### 相关实现

- `A` 编排音频事件：0xBF/0xC0 捕获/可靠投递/播放；仅挂 tk2d ProcessEvents、WarpClipToLocalTime、AIActor.HandleAnimationEvent、AudioAnimatorListener.HandleAnimationEvent 四处。不是全局 PostEvent 钩子，脚本直发和阶段音乐须另核；ACK 不等于实际发声。 来源：`src/EtgMultiplayerAuthoredAudioCapture.cs:75`；`src/EtgMultiplayerAuthoredAudioDelivery.cs:9`；`src/EtgMultiplayerAuthoredAudioPlayback.cs:1`
  已有测试线索（未运行）：`tests/AuthoredAudioCaptureTests.cs`、`tests/AuthoredAudioWorldRouteTests.cs`、`tests/AuthoredAudioPlaybackTests.cs`。

- `B` Boss 状态/集结：0x70/104B 的健康、显隐、颜色、高度、intro phase、Boss 卡/血条及入场镜头；0x75/0x76 集结。根位置属 E。客户端不执行原生 intro 生命周期，不能指望 SpecificIntro 自动补效果。 来源：`src/EtgMultiplayerBosses.cs:13`；`src/EtgMultiplayerBosses.cs:62`；`src/EtgMultiplayerBosses.cs:546`；`src/EtgMultiplayerBosses.cs:573`；`src/EtgMultiplayerBossAssembly.cs:13`；`src/EtgMultiplayerBossAssembly.cs:162`
  已有测试线索（未运行）：`tests/BossBarTests.cs`、`tests/BossIntroMinimapTests.cs`、`tests/BossAssemblyRuntimeTests.cs`、`tests/FourPlayerBossCasesScenario.cs`。

- `C` 白名单 Boss 子精灵：0xAD；BulletKingIntro、四个指定 GUID、DoorMimic、普通 DraGunIntro、HighPriest、TankTreader、Statue 条件白名单。采样子精灵位置/帧/显隐/颜色及有限材质，不是任意粒子/模型/灯光通道。 来源：`src/EtgMultiplayerBossChildren.cs:59`；`src/EtgMultiplayerBossChildren.cs:166`；`src/EtgMultiplayerBossChildren.cs:281`；`src/EtgMultiplayerBossChildren.cs:403`；`src/EtgMultiplayerBossChildrenWire.cs:8`
  已有测试线索（未运行）：`tests/BossChildrenCoverageTests.cs`、`tests/BossChildMaterialTests.cs`、`tests/BossChildrenWireTests.cs`。

- `D` 敌人死亡/手动死亡演出：0x1A/0xA4 终态与手动演出白名单：BulletKing、Blobulord、Helicopter、TankTreader、Bunker、Gunon、Meduzi、DemonWall、GiantPowderSkull、Infinilich。反射调用和 watchdog 不证明每段原生副作用可安全完整回放。 来源：`src/EtgMultiplayerDeathStreamWire.cs:22`；`src/EtgMultiplayerBossDeath.cs:32`；`src/EtgMultiplayerBossDeath.cs:110`
  已有测试线索（未运行）：`tests/BossCoopDeathTests.cs`、`tests/BossPresentationLifetimeTests.cs`。

- `E` 敌人身体/出生/退休：0x10 姿态/影子帧、0x13 出生、0x11 移除及副本武器/手/剪影显隐处理；只证明相关 AIActor 展示通道存在，不包含任意脚本、Unity Animation 骨架或独立 UI。 来源：`src/EtgMultiplayerMod.cs:57`；`src/EtgMultiplayerMod.cs:79`；`src/EtgMultiplayerMod.cs:83`；`src/EtgMultiplayerEnemyVisuals.cs:310`；`src/EtgMultiplayerEnemyVisuals.cs:338`
  已有测试线索（未运行）：`tests/BossRuntimeTests.cs`。

- `F` 路线/出口/团队结算：0x0B/0x0C 换层、出口门禁和团队结算；Past 场景有目的地支持，但 END_TIMES 的 Ark 被替换为团队胜利，不执行原生 Clockhair/Past 流程。路线可描述不代表 Past Boss 演出已支持。 来源：`src/EtgMultiplayerFloors.cs:12`；`src/EtgMultiplayerFloors.cs:49`；`src/EtgMultiplayerFloors.cs:109`；`src/EtgMultiplayerExits.cs:27`；`src/EtgMultiplayerTeamSettlement.cs:31`
  已有测试线索（未运行）：`tests/ArkSettlementTests.cs`、`tests/BossRushFloorTests.cs`、`tests/BossRushVictoryTests.cs`。

- `P` 弹幕/光束及既有专项：世界弹体、玩家弹体/网格、SkyRocket 等已有独立通道；具体轨迹与阵列由 #23 及现有实例票追踪。本矩阵只记录 Boss 表现关联，不据弹体存在推导周边演出通过。 来源：`src/EtgMultiplayerProjectiles.cs:548`；`src/EtgMultiplayerProjectiles.cs:1104`；`src/EtgMultiplayerPlayerShots.cs:315`；`src/EtgMultiplayerPlayerMeshes.cs:242`；`src/EtgMultiplayerRocketSync.cs:132`

- `R` 房间表现/灯光/音乐：0x74 房间状态与 0xB8 灯光快照；水面/黑房/清房和 RoomMusic 通知已有实现。它们不是所有 AdditionalBraveLight、Pixelator 后处理、震屏或 Boss 专曲的通用同步。 来源：`src/EtgMultiplayerRooms.cs:13`；`src/EtgMultiplayerRoomLighting.cs:19`；`src/EtgMultiplayerRoomLightingWire.cs:8`；`src/EtgMultiplayerRoomDarkness.cs:7`；`src/EtgMultiplayerRoomMusic.cs:93`；`src/EtgMultiplayerRoomPresentation.cs:405`
  已有测试线索（未运行）：`tests/RoomDarknessTests.cs`、`tests/RoomLightingIntegrationTests.cs`。

## 暗影魔术师 Shadow Magician：PhantomAgunim 绑定与蓄力特效

条目：`shadow-magician`。路线：隐藏/随机小 Boss。

资源绑定：PhantomAgunimArc1/NonReflect1 是直接源码线索；具名 Shadow Magician 的 GUID、Prefab 和 intro/death FSM 尚待绑定。

不把它并入 Bullet 过去 Agunim，也不因 NonReflect 名称恢复 #17。

关联：#13、#14、#15。这些是引用关系，不是给 #23/#25 新增阻塞依赖。

### shadow-magician-mini / Shadow Magician（资源绑定待核）

独立测试 ID：`boss-presentation/shadow-magician-mini`；`planned_not_implemented`。

| 阶段 | 身体动画 | 附属对象 | 粒子/拖尾/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐 |
| --- | --- | --- | --- | --- | --- | --- |
| 入场 N1 | **C/U** `E+B` 实际小 Boss intro/FSM 未绑定 | **U/U** `C` 独立附属对象须按该 Prefab 核对，不能由根精灵推断 | **U/U** `C` 独立粒子、拖尾、材质未在此默认项确认 | **U/U** `R` 专属灯光、震屏、后处理未在此默认项确认 | **C/P** `B` GenericIntro 的卡片、锁输入、镜头与 HUD；具体绑定待核 | **C/P** `A+R` 通用入场/音乐与动画事件；脚本直发事件另核 |
| 战斗 N2 | **C/P** `E` 悬浮/施法动作绑定待核 | **U/U** `C+E` 武器/召唤物/独立拥有者的资源与生命周期待核 | **A/U** `C+P` 脚本 PlayVfx hover_charge_loop / hover_charge_end | **U/U** `R` 本 Boss 的独立灯光/屏幕效果待核 | **C/P** `B` Boss 血条；战斗中特殊缩放/锁镜头另核 | **A/U** `A` Play_BOSS_agunim_orb_01 由脚本直发 |
| 转阶段 N3 | **N/N** `未确认专属通道` 所引的是一次攻击结束，不是已确认第二形态 | **U/U** `C+E` 转阶段附属对象适用性待核 | **A/U** `C` OnForceEnded 的蓄力效果终止 | **U/U** `R` 转阶段灯光/屏幕效果适用性待核 | **U/U** `B` 转阶段镜头/UI 适用性待核 | **U/U** `A+R` 转阶段音效/音乐适用性待核 |
| 死亡 N4 | **C/U** `E+D` 实际死亡组件/FSM 未绑定 | **U/U** `D+C` 碎片、死亡替身、附属对象退休待核 | **C/U** `C` 死亡中断蓄力的收尾 | **U/U** `R` 死亡灯光/震屏/淡出不能套用枪龙 DV | **C/P** `B` Boss 血条退休；死亡专用镜头不由此证明 | **C/U** `A+R` HealthHaver 及脚本死亡音效/音乐；四音频 callsite 并非全局捕获 |
| 退场 N5 | **C/P** `E+D` 实体退休/尸体末态；不是所有原生退场动画已回放 | **U/U** `C+E` 遗留对象、奖励关联物及其回收待核 | **C/U** `C` hover_charge 不得遗留，需真实拥有者证据 | **U/U** `R` 环境、灯光、后处理复原待核 | **C/R** `B+R+F` 血条/房间出口有通道；具体退场镜头/UI 生命周期待核 | **C/P** `R+A` 清房音乐通知存在；遗留循环/专曲停止待核 |

原生来源按行关联到该行六格；U 格只有检索上下文，不因此变成已确认机制。
- N1：`decompiled/GenericIntroDoer.cs:532`；`decompiled/PhantomAgunimArc1.cs:7`
- N2：`decompiled/AIAnimator.cs:344`；`decompiled/HealthHaver.cs:385`；`decompiled/PhantomAgunimNonReflect1.cs:70`
- N3：`decompiled/PhantomAgunimNonReflect1.cs:102`
- N4：`decompiled/HealthHaver.cs:817`；`decompiled/HealthHaver.cs:1305`；`decompiled/PhantomAgunimNonReflect1.cs:102`
- N5：`decompiled/HealthHaver.cs:1305`；`decompiled/PhantomAgunimNonReflect1.cs:102`

### 相关实现

- `A` 编排音频事件：0xBF/0xC0 捕获/可靠投递/播放；仅挂 tk2d ProcessEvents、WarpClipToLocalTime、AIActor.HandleAnimationEvent、AudioAnimatorListener.HandleAnimationEvent 四处。不是全局 PostEvent 钩子，脚本直发和阶段音乐须另核；ACK 不等于实际发声。 来源：`src/EtgMultiplayerAuthoredAudioCapture.cs:75`；`src/EtgMultiplayerAuthoredAudioDelivery.cs:9`；`src/EtgMultiplayerAuthoredAudioPlayback.cs:1`
  已有测试线索（未运行）：`tests/AuthoredAudioCaptureTests.cs`、`tests/AuthoredAudioWorldRouteTests.cs`、`tests/AuthoredAudioPlaybackTests.cs`。

- `B` Boss 状态/集结：0x70/104B 的健康、显隐、颜色、高度、intro phase、Boss 卡/血条及入场镜头；0x75/0x76 集结。根位置属 E。客户端不执行原生 intro 生命周期，不能指望 SpecificIntro 自动补效果。 来源：`src/EtgMultiplayerBosses.cs:13`；`src/EtgMultiplayerBosses.cs:62`；`src/EtgMultiplayerBosses.cs:546`；`src/EtgMultiplayerBosses.cs:573`；`src/EtgMultiplayerBossAssembly.cs:13`；`src/EtgMultiplayerBossAssembly.cs:162`
  已有测试线索（未运行）：`tests/BossBarTests.cs`、`tests/BossIntroMinimapTests.cs`、`tests/BossAssemblyRuntimeTests.cs`、`tests/FourPlayerBossCasesScenario.cs`。

- `C` 白名单 Boss 子精灵：0xAD；BulletKingIntro、四个指定 GUID、DoorMimic、普通 DraGunIntro、HighPriest、TankTreader、Statue 条件白名单。采样子精灵位置/帧/显隐/颜色及有限材质，不是任意粒子/模型/灯光通道。 来源：`src/EtgMultiplayerBossChildren.cs:59`；`src/EtgMultiplayerBossChildren.cs:166`；`src/EtgMultiplayerBossChildren.cs:281`；`src/EtgMultiplayerBossChildren.cs:403`；`src/EtgMultiplayerBossChildrenWire.cs:8`
  已有测试线索（未运行）：`tests/BossChildrenCoverageTests.cs`、`tests/BossChildMaterialTests.cs`、`tests/BossChildrenWireTests.cs`。

- `D` 敌人死亡/手动死亡演出：0x1A/0xA4 终态与手动演出白名单：BulletKing、Blobulord、Helicopter、TankTreader、Bunker、Gunon、Meduzi、DemonWall、GiantPowderSkull、Infinilich。反射调用和 watchdog 不证明每段原生副作用可安全完整回放。 来源：`src/EtgMultiplayerDeathStreamWire.cs:22`；`src/EtgMultiplayerBossDeath.cs:32`；`src/EtgMultiplayerBossDeath.cs:110`
  已有测试线索（未运行）：`tests/BossCoopDeathTests.cs`、`tests/BossPresentationLifetimeTests.cs`。

- `E` 敌人身体/出生/退休：0x10 姿态/影子帧、0x13 出生、0x11 移除及副本武器/手/剪影显隐处理；只证明相关 AIActor 展示通道存在，不包含任意脚本、Unity Animation 骨架或独立 UI。 来源：`src/EtgMultiplayerMod.cs:57`；`src/EtgMultiplayerMod.cs:79`；`src/EtgMultiplayerMod.cs:83`；`src/EtgMultiplayerEnemyVisuals.cs:310`；`src/EtgMultiplayerEnemyVisuals.cs:338`
  已有测试线索（未运行）：`tests/BossRuntimeTests.cs`。

- `F` 路线/出口/团队结算：0x0B/0x0C 换层、出口门禁和团队结算；Past 场景有目的地支持，但 END_TIMES 的 Ark 被替换为团队胜利，不执行原生 Clockhair/Past 流程。路线可描述不代表 Past Boss 演出已支持。 来源：`src/EtgMultiplayerFloors.cs:12`；`src/EtgMultiplayerFloors.cs:49`；`src/EtgMultiplayerFloors.cs:109`；`src/EtgMultiplayerExits.cs:27`；`src/EtgMultiplayerTeamSettlement.cs:31`
  已有测试线索（未运行）：`tests/ArkSettlementTests.cs`、`tests/BossRushFloorTests.cs`、`tests/BossRushVictoryTests.cs`。

- `P` 弹幕/光束及既有专项：世界弹体、玩家弹体/网格、SkyRocket 等已有独立通道；具体轨迹与阵列由 #23 及现有实例票追踪。本矩阵只记录 Boss 表现关联，不据弹体存在推导周边演出通过。 来源：`src/EtgMultiplayerProjectiles.cs:548`；`src/EtgMultiplayerProjectiles.cs:1104`；`src/EtgMultiplayerPlayerShots.cs:315`；`src/EtgMultiplayerPlayerMeshes.cs:242`；`src/EtgMultiplayerRocketSync.cs:132`

- `R` 房间表现/灯光/音乐：0x74 房间状态与 0xB8 灯光快照；水面/黑房/清房和 RoomMusic 通知已有实现。它们不是所有 AdditionalBraveLight、Pixelator 后处理、震屏或 Boss 专曲的通用同步。 来源：`src/EtgMultiplayerRooms.cs:13`；`src/EtgMultiplayerRoomLighting.cs:19`；`src/EtgMultiplayerRoomLightingWire.cs:8`；`src/EtgMultiplayerRoomDarkness.cs:7`；`src/EtgMultiplayerRoomMusic.cs:93`；`src/EtgMultiplayerRoomPresentation.cs:405`
  已有测试线索（未运行）：`tests/RoomDarknessTests.cs`、`tests/RoomLightingIntegrationTests.cs`。

## 曼努埃尔爵士 Ser Manuel：教程 Boss 与对话/落败 FSM

条目：`ser-manuel`。路线：教程 tt_tutorial。

资源绑定：TutorialKnightBurstAttack1 与 PreloadBossBar 的 MANFRED_ENCNAME 线索；完整 Prefab/PlayMaker FSM 未被反编译 C# 穷举。

教程落败/对白不等于普通 HealthHaver 尸体清房。只立资源和表现探索票，不启动教程影响另一会话。

关联：#13、#14、#15。这些是引用关系，不是给 #23/#25 新增阻塞依赖。

### ser-manuel-tutorial / Ser Manuel 教程战

独立测试 ID：`boss-presentation/ser-manuel-tutorial`；`planned_not_implemented`。

| 阶段 | 身体动画 | 附属对象 | 粒子/拖尾/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐 |
| --- | --- | --- | --- | --- | --- | --- |
| 入场 N1 | **C/U** `E+B` 教程演员和对话进入战斗的 FSM | **U/U** `C` 独立附属对象须按该 Prefab 核对，不能由根精灵推断 | **U/U** `C` 独立粒子、拖尾、材质未在此默认项确认 | **U/U** `R` 专属灯光、震屏、后处理未在此默认项确认 | **A/U** `B+F` PreloadBossBar 与教程对白/UI 不是同一通道 | **C/P** `A+R` 通用入场/音乐与动画事件；脚本直发事件另核 |
| 战斗 N2 | **C/P** `E` 教程战 actor/动作的实际绑定 | **U/U** `C+E` 武器/召唤物/独立拥有者的资源与生命周期待核 | **A/P** `P` 具名教程弹脚本；身体之外效果仍须资源核对 | **U/U** `R` 本 Boss 的独立灯光/屏幕效果待核 | **C/P** `B` Boss 血条；战斗中特殊缩放/锁镜头另核 | **C/P** `A+R` 动画事件/房间战斗音乐；专属脚本发声不自动覆盖 |
| 转阶段 N3 | **U/U** `E+B` 未确认独立形态转换；攻击内状态切换不自动称多阶段 Boss | **U/U** `C+E` 转阶段附属对象适用性待核 | **U/U** `C` 转阶段特效适用性待核 | **U/U** `R` 转阶段灯光/屏幕效果适用性待核 | **U/U** `B+F` 战斗/教学/对白转换由尚未绑定的 FSM 决定 | **U/U** `A+R` 转阶段音效/音乐适用性待核 |
| 死亡 N4 | **U/U** `D+E` 落败是否仅 FSM 状态、是否真的死亡，不能套普通 D | **U/U** `D+C` 碎片、死亡替身、附属对象退休待核 | **U/U** `D` 独立死亡粒子/材质待核 | **U/U** `R` 死亡灯光/震屏/淡出不能套用枪龙 DV | **C/P** `B` Boss 血条退休；死亡专用镜头不由此证明 | **C/U** `A+R` HealthHaver 及脚本死亡音效/音乐；四音频 callsite 并非全局捕获 |
| 退场 N5 | **C/P** `E+D` 实体退休/尸体末态；不是所有原生退场动画已回放 | **U/U** `C+E` 遗留对象、奖励关联物及其回收待核 | **U/U** `D` 离体粒子/拖尾消散和材质恢复待核 | **U/U** `R` 环境、灯光、后处理复原待核 | **C/R** `F` 教程完成/复仇线索和对白返回的真实接线 | **C/P** `R+A` 清房音乐通知存在；遗留循环/专曲停止待核 |

原生来源按行关联到该行六格；U 格只有检索上下文，不因此变成已确认机制。
- N1：`decompiled/GenericIntroDoer.cs:532`；`decompiled/HutongGames.PlayMaker.Actions/PreloadBossBar.cs:8`
- N2：`decompiled/AIAnimator.cs:344`；`decompiled/HealthHaver.cs:385`；`decompiled/TutorialKnightBurstAttack1.cs:6`
- N3：`decompiled/HutongGames.PlayMaker.Actions/PreloadBossBar.cs:8`
- N4：`decompiled/HealthHaver.cs:817`；`decompiled/HealthHaver.cs:1305`；`decompiled/TutorialKnightBurstAttack1.cs:4`
- N5：`decompiled/HealthHaver.cs:1305`；`decompiled/HutongGames.PlayMaker.Actions/PreloadBossBar.cs:8`

### 相关实现

- `A` 编排音频事件：0xBF/0xC0 捕获/可靠投递/播放；仅挂 tk2d ProcessEvents、WarpClipToLocalTime、AIActor.HandleAnimationEvent、AudioAnimatorListener.HandleAnimationEvent 四处。不是全局 PostEvent 钩子，脚本直发和阶段音乐须另核；ACK 不等于实际发声。 来源：`src/EtgMultiplayerAuthoredAudioCapture.cs:75`；`src/EtgMultiplayerAuthoredAudioDelivery.cs:9`；`src/EtgMultiplayerAuthoredAudioPlayback.cs:1`
  已有测试线索（未运行）：`tests/AuthoredAudioCaptureTests.cs`、`tests/AuthoredAudioWorldRouteTests.cs`、`tests/AuthoredAudioPlaybackTests.cs`。

- `B` Boss 状态/集结：0x70/104B 的健康、显隐、颜色、高度、intro phase、Boss 卡/血条及入场镜头；0x75/0x76 集结。根位置属 E。客户端不执行原生 intro 生命周期，不能指望 SpecificIntro 自动补效果。 来源：`src/EtgMultiplayerBosses.cs:13`；`src/EtgMultiplayerBosses.cs:62`；`src/EtgMultiplayerBosses.cs:546`；`src/EtgMultiplayerBosses.cs:573`；`src/EtgMultiplayerBossAssembly.cs:13`；`src/EtgMultiplayerBossAssembly.cs:162`
  已有测试线索（未运行）：`tests/BossBarTests.cs`、`tests/BossIntroMinimapTests.cs`、`tests/BossAssemblyRuntimeTests.cs`、`tests/FourPlayerBossCasesScenario.cs`。

- `C` 白名单 Boss 子精灵：0xAD；BulletKingIntro、四个指定 GUID、DoorMimic、普通 DraGunIntro、HighPriest、TankTreader、Statue 条件白名单。采样子精灵位置/帧/显隐/颜色及有限材质，不是任意粒子/模型/灯光通道。 来源：`src/EtgMultiplayerBossChildren.cs:59`；`src/EtgMultiplayerBossChildren.cs:166`；`src/EtgMultiplayerBossChildren.cs:281`；`src/EtgMultiplayerBossChildren.cs:403`；`src/EtgMultiplayerBossChildrenWire.cs:8`
  已有测试线索（未运行）：`tests/BossChildrenCoverageTests.cs`、`tests/BossChildMaterialTests.cs`、`tests/BossChildrenWireTests.cs`。

- `D` 敌人死亡/手动死亡演出：0x1A/0xA4 终态与手动演出白名单：BulletKing、Blobulord、Helicopter、TankTreader、Bunker、Gunon、Meduzi、DemonWall、GiantPowderSkull、Infinilich。反射调用和 watchdog 不证明每段原生副作用可安全完整回放。 来源：`src/EtgMultiplayerDeathStreamWire.cs:22`；`src/EtgMultiplayerBossDeath.cs:32`；`src/EtgMultiplayerBossDeath.cs:110`
  已有测试线索（未运行）：`tests/BossCoopDeathTests.cs`、`tests/BossPresentationLifetimeTests.cs`。

- `E` 敌人身体/出生/退休：0x10 姿态/影子帧、0x13 出生、0x11 移除及副本武器/手/剪影显隐处理；只证明相关 AIActor 展示通道存在，不包含任意脚本、Unity Animation 骨架或独立 UI。 来源：`src/EtgMultiplayerMod.cs:57`；`src/EtgMultiplayerMod.cs:79`；`src/EtgMultiplayerMod.cs:83`；`src/EtgMultiplayerEnemyVisuals.cs:310`；`src/EtgMultiplayerEnemyVisuals.cs:338`
  已有测试线索（未运行）：`tests/BossRuntimeTests.cs`。

- `F` 路线/出口/团队结算：0x0B/0x0C 换层、出口门禁和团队结算；Past 场景有目的地支持，但 END_TIMES 的 Ark 被替换为团队胜利，不执行原生 Clockhair/Past 流程。路线可描述不代表 Past Boss 演出已支持。 来源：`src/EtgMultiplayerFloors.cs:12`；`src/EtgMultiplayerFloors.cs:49`；`src/EtgMultiplayerFloors.cs:109`；`src/EtgMultiplayerExits.cs:27`；`src/EtgMultiplayerTeamSettlement.cs:31`
  已有测试线索（未运行）：`tests/ArkSettlementTests.cs`、`tests/BossRushFloorTests.cs`、`tests/BossRushVictoryTests.cs`。

- `P` 弹幕/光束及既有专项：世界弹体、玩家弹体/网格、SkyRocket 等已有独立通道；具体轨迹与阵列由 #23 及现有实例票追踪。本矩阵只记录 Boss 表现关联，不据弹体存在推导周边演出通过。 来源：`src/EtgMultiplayerProjectiles.cs:548`；`src/EtgMultiplayerProjectiles.cs:1104`；`src/EtgMultiplayerPlayerShots.cs:315`；`src/EtgMultiplayerPlayerMeshes.cs:242`；`src/EtgMultiplayerRocketSync.cs:132`

- `R` 房间表现/灯光/音乐：0x74 房间状态与 0xB8 灯光快照；水面/黑房/清房和 RoomMusic 通知已有实现。它们不是所有 AdditionalBraveLight、Pixelator 后处理、震屏或 Boss 专曲的通用同步。 来源：`src/EtgMultiplayerRooms.cs:13`；`src/EtgMultiplayerRoomLighting.cs:19`；`src/EtgMultiplayerRoomLightingWire.cs:8`；`src/EtgMultiplayerRoomDarkness.cs:7`；`src/EtgMultiplayerRoomMusic.cs:93`；`src/EtgMultiplayerRoomPresentation.cs:405`
  已有测试线索（未运行）：`tests/RoomDarknessTests.cs`、`tests/RoomLightingIntegrationTests.cs`。

## 飞行员过去 H.M. Absolution：巨舰、侧炮/小舰与逃离

条目：`pilot-past`。路线：Pilot Past，fs_pilot。

资源绑定：BossFinalRogue 系列与 PilotPastController；Rogue 是内部角色名，不是另一个 Boss。

F 支持 Past 目的地，但 END_TIMES Ark 已改团队结算。本票不擅自撤销该策略；须明确合法进入场景方式及共享呈现范围。

关联：#13、#14、#15。这些是引用关系，不是给 #23/#25 新增阻塞依赖。

### hms-absolution-pilot / H.M. Absolution

独立测试 ID：`boss-presentation/hms-absolution-pilot`；`planned_not_implemented`。

| 阶段 | 身体动画 | 附属对象 | 粒子/拖尾/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐 |
| --- | --- | --- | --- | --- | --- | --- |
| 入场 N1 | **A/P** `E+B` 巨舰 warp 入场和专用飞行员形态 | **A/U** `C` 友舰/残骸与巨舰武器对象 | **A/U** `C` warp/引擎与出现效果 | **C/U** `R` 过去场景淡入/屏幕背景 | **A/U** `B+F` 0.5 场景到 0.6666 Boss 镜头、飞行 UI | **A/U** `A+R` queenship_emerge 及专曲 |
| 战斗 N2 | **A/P** `E+B` AIActor 身体动作、姿态、显隐和生命值；不含任意附属驱动 | **A/U** `C+E+P` 独立侧炮、激光炮、发射小舰 | **C/U** `P+C` 舰体引擎/炮口/光束与攻击周边表现 | **U/U** `R` 本 Boss 的独立灯光/屏幕效果待核 | **A/U** `B` 飞行战斗镜头/专用玩家显示 | **C/P** `A+R` 动画事件/房间战斗音乐；专属脚本发声不自动覆盖 |
| 转阶段 N3 | **U/U** `E+B` 未确认独立形态转换；攻击内状态切换不自动称多阶段 Boss | **C/U** `C+E` 武器子部件状态/毁坏，是否独立阶段由实际配置确认 | **U/U** `C` 转阶段特效适用性待核 | **U/U** `R` 转阶段灯光/屏幕效果适用性待核 | **U/U** `B` 转阶段镜头/UI 适用性待核 | **U/U** `A+R` 转阶段音效/音乐适用性待核 |
| 死亡 N4 | **A/U** `D` 巨舰漂移死亡，未列入 D 手动白名单 | **A/U** `D+C` 舰体碎片/侧炮 | **A/U** `D` 连续爆炸 | **U/U** `R` 死亡灯光/震屏/淡出不能套用枪龙 DV | **C/P** `B` Boss 血条退休；死亡专用镜头不由此证明 | **A/U** `A` queenship_explode 脚本事件 |
| 退场 N5 | **A/U** `F` 友舰/玩家逃离动画 | **U/U** `C+E` 遗留对象、奖励关联物及其回收待核 | **U/U** `D` 离体粒子/拖尾消散和材质恢复待核 | **U/U** `R` 环境、灯光、后处理复原待核 | **A/R** `F` EndPastSuccess/镜头恢复/结局 | **C/U** `A+R` 过去结局音乐与引擎循环收尾 |

原生来源按行关联到该行六格；U 格只有检索上下文，不因此变成已确认机制。
- N1：`decompiled/GenericIntroDoer.cs:532`；`decompiled/PilotPastController.cs:36`；`decompiled/PilotPastController.cs:250`；`decompiled/BossFinalRogueIntroDoer.cs:41`
- N2：`decompiled/AIAnimator.cs:344`；`decompiled/HealthHaver.cs:385`；`decompiled/BossFinalRogueController.cs:1`；`decompiled/BossFinalRogueGunController.cs:1`；`decompiled/BossFinalRogueLaunchShips1.cs:1`
- N3：`decompiled/BossFinalRogueGunController.cs:1`
- N4：`decompiled/HealthHaver.cs:817`；`decompiled/HealthHaver.cs:1305`；`decompiled/BossFinalRogueDeathController.cs:43`；`decompiled/BossFinalRogueDeathController.cs:57`
- N5：`decompiled/HealthHaver.cs:1305`；`decompiled/PilotPastController.cs:225`；`decompiled/PilotPastController.cs:282`

### 相关实现

- `A` 编排音频事件：0xBF/0xC0 捕获/可靠投递/播放；仅挂 tk2d ProcessEvents、WarpClipToLocalTime、AIActor.HandleAnimationEvent、AudioAnimatorListener.HandleAnimationEvent 四处。不是全局 PostEvent 钩子，脚本直发和阶段音乐须另核；ACK 不等于实际发声。 来源：`src/EtgMultiplayerAuthoredAudioCapture.cs:75`；`src/EtgMultiplayerAuthoredAudioDelivery.cs:9`；`src/EtgMultiplayerAuthoredAudioPlayback.cs:1`
  已有测试线索（未运行）：`tests/AuthoredAudioCaptureTests.cs`、`tests/AuthoredAudioWorldRouteTests.cs`、`tests/AuthoredAudioPlaybackTests.cs`。

- `B` Boss 状态/集结：0x70/104B 的健康、显隐、颜色、高度、intro phase、Boss 卡/血条及入场镜头；0x75/0x76 集结。根位置属 E。客户端不执行原生 intro 生命周期，不能指望 SpecificIntro 自动补效果。 来源：`src/EtgMultiplayerBosses.cs:13`；`src/EtgMultiplayerBosses.cs:62`；`src/EtgMultiplayerBosses.cs:546`；`src/EtgMultiplayerBosses.cs:573`；`src/EtgMultiplayerBossAssembly.cs:13`；`src/EtgMultiplayerBossAssembly.cs:162`
  已有测试线索（未运行）：`tests/BossBarTests.cs`、`tests/BossIntroMinimapTests.cs`、`tests/BossAssemblyRuntimeTests.cs`、`tests/FourPlayerBossCasesScenario.cs`。

- `C` 白名单 Boss 子精灵：0xAD；BulletKingIntro、四个指定 GUID、DoorMimic、普通 DraGunIntro、HighPriest、TankTreader、Statue 条件白名单。采样子精灵位置/帧/显隐/颜色及有限材质，不是任意粒子/模型/灯光通道。 来源：`src/EtgMultiplayerBossChildren.cs:59`；`src/EtgMultiplayerBossChildren.cs:166`；`src/EtgMultiplayerBossChildren.cs:281`；`src/EtgMultiplayerBossChildren.cs:403`；`src/EtgMultiplayerBossChildrenWire.cs:8`
  已有测试线索（未运行）：`tests/BossChildrenCoverageTests.cs`、`tests/BossChildMaterialTests.cs`、`tests/BossChildrenWireTests.cs`。

- `D` 敌人死亡/手动死亡演出：0x1A/0xA4 终态与手动演出白名单：BulletKing、Blobulord、Helicopter、TankTreader、Bunker、Gunon、Meduzi、DemonWall、GiantPowderSkull、Infinilich。反射调用和 watchdog 不证明每段原生副作用可安全完整回放。 来源：`src/EtgMultiplayerDeathStreamWire.cs:22`；`src/EtgMultiplayerBossDeath.cs:32`；`src/EtgMultiplayerBossDeath.cs:110`
  已有测试线索（未运行）：`tests/BossCoopDeathTests.cs`、`tests/BossPresentationLifetimeTests.cs`。

- `E` 敌人身体/出生/退休：0x10 姿态/影子帧、0x13 出生、0x11 移除及副本武器/手/剪影显隐处理；只证明相关 AIActor 展示通道存在，不包含任意脚本、Unity Animation 骨架或独立 UI。 来源：`src/EtgMultiplayerMod.cs:57`；`src/EtgMultiplayerMod.cs:79`；`src/EtgMultiplayerMod.cs:83`；`src/EtgMultiplayerEnemyVisuals.cs:310`；`src/EtgMultiplayerEnemyVisuals.cs:338`
  已有测试线索（未运行）：`tests/BossRuntimeTests.cs`。

- `F` 路线/出口/团队结算：0x0B/0x0C 换层、出口门禁和团队结算；Past 场景有目的地支持，但 END_TIMES 的 Ark 被替换为团队胜利，不执行原生 Clockhair/Past 流程。路线可描述不代表 Past Boss 演出已支持。 来源：`src/EtgMultiplayerFloors.cs:12`；`src/EtgMultiplayerFloors.cs:49`；`src/EtgMultiplayerFloors.cs:109`；`src/EtgMultiplayerExits.cs:27`；`src/EtgMultiplayerTeamSettlement.cs:31`
  已有测试线索（未运行）：`tests/ArkSettlementTests.cs`、`tests/BossRushFloorTests.cs`、`tests/BossRushVictoryTests.cs`。

- `P` 弹幕/光束及既有专项：世界弹体、玩家弹体/网格、SkyRocket 等已有独立通道；具体轨迹与阵列由 #23 及现有实例票追踪。本矩阵只记录 Boss 表现关联，不据弹体存在推导周边演出通过。 来源：`src/EtgMultiplayerProjectiles.cs:548`；`src/EtgMultiplayerProjectiles.cs:1104`；`src/EtgMultiplayerPlayerShots.cs:315`；`src/EtgMultiplayerPlayerMeshes.cs:242`；`src/EtgMultiplayerRocketSync.cs:132`

- `R` 房间表现/灯光/音乐：0x74 房间状态与 0xB8 灯光快照；水面/黑房/清房和 RoomMusic 通知已有实现。它们不是所有 AdditionalBraveLight、Pixelator 后处理、震屏或 Boss 专曲的通用同步。 来源：`src/EtgMultiplayerRooms.cs:13`；`src/EtgMultiplayerRoomLighting.cs:19`；`src/EtgMultiplayerRoomLightingWire.cs:8`；`src/EtgMultiplayerRoomDarkness.cs:7`；`src/EtgMultiplayerRoomMusic.cs:93`；`src/EtgMultiplayerRoomPresentation.cs:405`
  已有测试线索（未运行）：`tests/RoomDarknessTests.cs`、`tests/RoomLightingIntegrationTests.cs`。

## 陆战队员过去 Interdimensional Horror：传送门、地面与实验室收尾

条目：`marine-past`。路线：Marine Past，fs_soldier。

资源绑定：BossFinalMarine* 与 PastLabMarineController。

实验室导演对象不一定在 Boss 根下；F 路线存在不能替代传送门/对白/结局。

关联：#13、#14、#15、#9。这些是引用关系，不是给 #23/#25 新增阻塞依赖。

### horror-marine-past / Interdimensional Horror

独立测试 ID：`boss-presentation/horror-marine-past`；`planned_not_implemented`。

| 阶段 | 身体动画 | 附属对象 | 粒子/拖尾/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐 |
| --- | --- | --- | --- | --- | --- | --- |
| 入场 N1 | **C/P** `E+B` 实际绑定 Generic/SpecificIntro 后的根精灵、显隐、入场相位 | **A/U** `C+R` 实验室传送门/同伴 NPC/封锁对象 | **A/U** `C` 传送门效果 | **U/U** `R` 专属灯光、震屏、后处理未在此默认项确认 | **A/U** `B+F` 实验室对白到 Boss 战斗的镜头/UI | **C/P** `A+R` 通用入场/音乐与动画事件；脚本直发事件另核 |
| 战斗 N2 | **A/P** `E+B` AIActor 身体动作、姿态、显隐和生命值；不含任意附属驱动 | **A/U** `C+E` 门与派生敌人 | **A/U** `G+C+P` 地面/熔岩与 portal 特效；是否走 Goop 需按真实组件核对 | **C/U** `R` 实验室局部灯光/屏幕变化 | **C/P** `B` Boss 血条；战斗中特殊缩放/锁镜头另核 | **C/P** `A+R` 动画事件/房间战斗音乐；专属脚本发声不自动覆盖 |
| 转阶段 N3 | **U/U** `E+B` 未确认独立形态转换；攻击内状态切换不自动称多阶段 Boss | **U/U** `C+E` 转阶段附属对象适用性待核 | **U/U** `C` 转阶段特效适用性待核 | **U/U** `R` 转阶段灯光/屏幕效果适用性待核 | **U/U** `B` 转阶段镜头/UI 适用性待核 | **U/U** `A+R` 转阶段音效/音乐适用性待核 |
| 死亡 N4 | **A/U** `D` Marine Boss 专用死亡未入 D 白名单 | **U/U** `D+C` 碎片、死亡替身、附属对象退休待核 | **A/U** `D` 死亡爆炸/消散 | **U/U** `R` 死亡灯光/震屏/淡出不能套用枪龙 DV | **C/P** `B` Boss 血条退休；死亡专用镜头不由此证明 | **C/U** `A+R` HealthHaver 及脚本死亡音效/音乐；四音频 callsite 并非全局捕获 |
| 退场 N5 | **C/P** `E+D` 实体退休/尸体末态；不是所有原生退场动画已回放 | **A/U** `C+F` 实验室 NPC 和场景收尾 | **U/U** `D` 离体粒子/拖尾消散和材质恢复待核 | **C/U** `R` 实验室效果恢复 | **A/R** `F` HandleBossKilled 对白/结局 | **C/U** `A+R` 专属收尾/音乐 |

原生来源按行关联到该行六格；U 格只有检索上下文，不因此变成已确认机制。
- N1：`decompiled/GenericIntroDoer.cs:532`；`decompiled/PastLabMarineController.cs:65`；`decompiled/PastLabMarineController.cs:114`
- N2：`decompiled/AIAnimator.cs:344`；`decompiled/HealthHaver.cs:385`；`decompiled/BossFinalMarinePortalBehavior.cs:1`；`decompiled/BossFinalMarineLavaController.cs:1`
- N3：本条尚未确认原生来源；保持 U，不按 N/A 排除。
- N4：`decompiled/HealthHaver.cs:817`；`decompiled/HealthHaver.cs:1305`；`decompiled/BossFinalMarineDeathController.cs:41`
- N5：`decompiled/HealthHaver.cs:1305`；`decompiled/PastLabMarineController.cs:257`

### 相关实现

- `A` 编排音频事件：0xBF/0xC0 捕获/可靠投递/播放；仅挂 tk2d ProcessEvents、WarpClipToLocalTime、AIActor.HandleAnimationEvent、AudioAnimatorListener.HandleAnimationEvent 四处。不是全局 PostEvent 钩子，脚本直发和阶段音乐须另核；ACK 不等于实际发声。 来源：`src/EtgMultiplayerAuthoredAudioCapture.cs:75`；`src/EtgMultiplayerAuthoredAudioDelivery.cs:9`；`src/EtgMultiplayerAuthoredAudioPlayback.cs:1`
  已有测试线索（未运行）：`tests/AuthoredAudioCaptureTests.cs`、`tests/AuthoredAudioWorldRouteTests.cs`、`tests/AuthoredAudioPlaybackTests.cs`。

- `B` Boss 状态/集结：0x70/104B 的健康、显隐、颜色、高度、intro phase、Boss 卡/血条及入场镜头；0x75/0x76 集结。根位置属 E。客户端不执行原生 intro 生命周期，不能指望 SpecificIntro 自动补效果。 来源：`src/EtgMultiplayerBosses.cs:13`；`src/EtgMultiplayerBosses.cs:62`；`src/EtgMultiplayerBosses.cs:546`；`src/EtgMultiplayerBosses.cs:573`；`src/EtgMultiplayerBossAssembly.cs:13`；`src/EtgMultiplayerBossAssembly.cs:162`
  已有测试线索（未运行）：`tests/BossBarTests.cs`、`tests/BossIntroMinimapTests.cs`、`tests/BossAssemblyRuntimeTests.cs`、`tests/FourPlayerBossCasesScenario.cs`。

- `C` 白名单 Boss 子精灵：0xAD；BulletKingIntro、四个指定 GUID、DoorMimic、普通 DraGunIntro、HighPriest、TankTreader、Statue 条件白名单。采样子精灵位置/帧/显隐/颜色及有限材质，不是任意粒子/模型/灯光通道。 来源：`src/EtgMultiplayerBossChildren.cs:59`；`src/EtgMultiplayerBossChildren.cs:166`；`src/EtgMultiplayerBossChildren.cs:281`；`src/EtgMultiplayerBossChildren.cs:403`；`src/EtgMultiplayerBossChildrenWire.cs:8`
  已有测试线索（未运行）：`tests/BossChildrenCoverageTests.cs`、`tests/BossChildMaterialTests.cs`、`tests/BossChildrenWireTests.cs`。

- `D` 敌人死亡/手动死亡演出：0x1A/0xA4 终态与手动演出白名单：BulletKing、Blobulord、Helicopter、TankTreader、Bunker、Gunon、Meduzi、DemonWall、GiantPowderSkull、Infinilich。反射调用和 watchdog 不证明每段原生副作用可安全完整回放。 来源：`src/EtgMultiplayerDeathStreamWire.cs:22`；`src/EtgMultiplayerBossDeath.cs:32`；`src/EtgMultiplayerBossDeath.cs:110`
  已有测试线索（未运行）：`tests/BossCoopDeathTests.cs`、`tests/BossPresentationLifetimeTests.cs`。

- `E` 敌人身体/出生/退休：0x10 姿态/影子帧、0x13 出生、0x11 移除及副本武器/手/剪影显隐处理；只证明相关 AIActor 展示通道存在，不包含任意脚本、Unity Animation 骨架或独立 UI。 来源：`src/EtgMultiplayerMod.cs:57`；`src/EtgMultiplayerMod.cs:79`；`src/EtgMultiplayerMod.cs:83`；`src/EtgMultiplayerEnemyVisuals.cs:310`；`src/EtgMultiplayerEnemyVisuals.cs:338`
  已有测试线索（未运行）：`tests/BossRuntimeTests.cs`。

- `F` 路线/出口/团队结算：0x0B/0x0C 换层、出口门禁和团队结算；Past 场景有目的地支持，但 END_TIMES 的 Ark 被替换为团队胜利，不执行原生 Clockhair/Past 流程。路线可描述不代表 Past Boss 演出已支持。 来源：`src/EtgMultiplayerFloors.cs:12`；`src/EtgMultiplayerFloors.cs:49`；`src/EtgMultiplayerFloors.cs:109`；`src/EtgMultiplayerExits.cs:27`；`src/EtgMultiplayerTeamSettlement.cs:31`
  已有测试线索（未运行）：`tests/ArkSettlementTests.cs`、`tests/BossRushFloorTests.cs`、`tests/BossRushVictoryTests.cs`。

- `G` Goop 权威：0x48/0x49/0x4C-0x4F/0x86 的操作/定义/基线，已有部分实现；特殊来源、着色/接触/清理由 #9 继续验证。 来源：`src/EtgMultiplayerGoopWire.cs:22`

- `P` 弹幕/光束及既有专项：世界弹体、玩家弹体/网格、SkyRocket 等已有独立通道；具体轨迹与阵列由 #23 及现有实例票追踪。本矩阵只记录 Boss 表现关联，不据弹体存在推导周边演出通过。 来源：`src/EtgMultiplayerProjectiles.cs:548`；`src/EtgMultiplayerProjectiles.cs:1104`；`src/EtgMultiplayerPlayerShots.cs:315`；`src/EtgMultiplayerPlayerMeshes.cs:242`；`src/EtgMultiplayerRocketSync.cs:132`

- `R` 房间表现/灯光/音乐：0x74 房间状态与 0xB8 灯光快照；水面/黑房/清房和 RoomMusic 通知已有实现。它们不是所有 AdditionalBraveLight、Pixelator 后处理、震屏或 Boss 专曲的通用同步。 来源：`src/EtgMultiplayerRooms.cs:13`；`src/EtgMultiplayerRoomLighting.cs:19`；`src/EtgMultiplayerRoomLightingWire.cs:8`；`src/EtgMultiplayerRoomDarkness.cs:7`；`src/EtgMultiplayerRoomMusic.cs:93`；`src/EtgMultiplayerRoomPresentation.cs:405`
  已有测试线索（未运行）：`tests/RoomDarknessTests.cs`、`tests/RoomLightingIntegrationTests.cs`。

## 猎人过去 Dr. Wolf 与怪物：双角色、增益/护盾及解救

条目：`hunter-past`。路线：Hunter Past，fs_guide。

资源绑定：BossFinalGuideIntro/Death/BuffBehavior 与 GuidePastController；博士、怪物和场景角色须分别绑定。

怪物与博士作为组合分别选择，不把辅助角色随怪物根体一起统计成一个对象。

关联：#13、#14、#15。这些是引用关系，不是给 #23/#25 新增阻塞依赖。

### hunter-monster / Wolf 的怪物

独立测试 ID：`boss-presentation/hunter-monster`；`planned_not_implemented`。

| 阶段 | 身体动画 | 附属对象 | 粒子/拖尾/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐 |
| --- | --- | --- | --- | --- | --- | --- |
| 入场 N1 | **C/P** `E+B` 实际绑定 Generic/SpecificIntro 后的根精灵、显隐、入场相位 | **A/U** `C+E` 博士、怪物、实验室和宠物对象 | **A/U** `C` cyborg drop / 护盾 | **U/U** `R` 专属灯光、震屏、后处理未在此默认项确认 | **A/U** `B+F` 剧情对白/跌落到战斗的镜头 | **A/U** `A+R` cyborg_drop/energy_shield/宠物事件 |
| 战斗 N2 | **A/P** `E+B` AIActor 身体动作、姿态、显隐和生命值；不含任意附属驱动 | **A/U** `E+C` 博士增益目标/护盾与怪物独立实体 | **A/U** `C+P` 护盾/强化和怪物攻击周边效果 | **U/U** `R` 本 Boss 的独立灯光/屏幕效果待核 | **C/P** `B` Boss 血条；战斗中特殊缩放/锁镜头另核 | **C/P** `A+R` 动画事件/房间战斗音乐；专属脚本发声不自动覆盖 |
| 转阶段 N3 | **A/P** `E` Buff/Unbuff 改攻击概率和冷却，不臆造永久第二形态 | **U/U** `C+E` 转阶段附属对象适用性待核 | **C/U** `C` 增益可见效果按 BuffEnemiesBehavior/资源实际绑定 | **U/U** `R` 转阶段灯光/屏幕效果适用性待核 | **N/N** `未确认专属通道` 此增益状态不等于重播入场卡 | **U/U** `A+R` 转阶段音效/音乐适用性待核 |
| 死亡 N4 | **A/U** `D` 怪物死亡序列，非 D 手动白名单 | **U/U** `D+C` 碎片、死亡替身、附属对象退休待核 | **A/U** `D` post-death explosion | **U/U** `R` 死亡灯光/震屏/淡出不能套用枪龙 DV | **C/P** `B` Boss 血条退休；死亡专用镜头不由此证明 | **C/U** `A+R` HealthHaver 及脚本死亡音效/音乐；四音频 callsite 并非全局捕获 |
| 退场 N5 | **A/U** `F` 猎人/博士/宠物剧情动作 | **A/U** `C+F` 解救/实验室角色收尾 | **U/U** `D` 离体粒子/拖尾消散和材质恢复待核 | **U/U** `R` 环境、灯光、后处理复原待核 | **A/R** `F` 结局对白、冻结/credits 流程 | **C/U** `A+R` 剧情声音与音乐恢复/结束 |

原生来源按行关联到该行六格；U 格只有检索上下文，不因此变成已确认机制。
- N1：`decompiled/GenericIntroDoer.cs:532`；`decompiled/BossFinalGuideIntroDoer.cs:73`；`decompiled/GuidePastController.cs:105`
- N2：`decompiled/AIAnimator.cs:344`；`decompiled/HealthHaver.cs:385`；`decompiled/BossFinalGuideBuffBehavior.cs:19`；`decompiled/GuidePastController.cs:155`
- N3：`decompiled/BossFinalGuideBuffBehavior.cs:19`；`decompiled/BossFinalGuideBuffBehavior.cs:35`
- N4：`decompiled/HealthHaver.cs:817`；`decompiled/HealthHaver.cs:1305`；`decompiled/BossFinalGuideDeathController.cs:33`
- N5：`decompiled/HealthHaver.cs:1305`；`decompiled/GuidePastController.cs:268`

### hunter-dr-wolf / Dr. Wolf 关联角色

独立测试 ID：`boss-presentation/hunter-dr-wolf`；`planned_not_implemented`。

| 阶段 | 身体动画 | 附属对象 | 粒子/拖尾/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐 |
| --- | --- | --- | --- | --- | --- | --- |
| 入场 N1 | **C/P** `E+B` 实际绑定 Generic/SpecificIntro 后的根精灵、显隐、入场相位 | **A/U** `C+E` 博士、怪物、实验室和宠物对象 | **A/U** `C` cyborg drop / 护盾 | **U/U** `R` 专属灯光、震屏、后处理未在此默认项确认 | **A/U** `B+F` 剧情对白/跌落到战斗的镜头 | **A/U** `A+R` cyborg_drop/energy_shield/宠物事件 |
| 战斗 N2 | **C/U** `E+B` 博士自己的演员身份/动作需资源绑定，不自动当第二个标准血条 Boss | **A/U** `E+C` 对怪物的增益关系、博士和场景交互对象 | **A/U** `C+P` 护盾/强化和怪物攻击周边效果 | **U/U** `R` 本 Boss 的独立灯光/屏幕效果待核 | **C/P** `B` Boss 血条；战斗中特殊缩放/锁镜头另核 | **C/P** `A+R` 动画事件/房间战斗音乐；专属脚本发声不自动覆盖 |
| 转阶段 N3 | **A/P** `E` Buff/Unbuff 改攻击概率和冷却，不臆造永久第二形态 | **U/U** `C+E` 转阶段附属对象适用性待核 | **C/U** `C` 增益可见效果按 BuffEnemiesBehavior/资源实际绑定 | **U/U** `R` 转阶段灯光/屏幕效果适用性待核 | **N/N** `未确认专属通道` 此增益状态不等于重播入场卡 | **U/U** `A+R` 转阶段音效/音乐适用性待核 |
| 死亡 N4 | **C/U** `D+F` 博士的落败/剧情末态与怪物死亡分开 | **U/U** `D+C` 碎片、死亡替身、附属对象退休待核 | **C/U** `D+F` 博士自身落败效果待资源确认，不继承怪物 post-death explosion | **U/U** `R` 死亡灯光/震屏/淡出不能套用枪龙 DV | **C/P** `B` Boss 血条退休；死亡专用镜头不由此证明 | **C/U** `A+R` HealthHaver 及脚本死亡音效/音乐；四音频 callsite 并非全局捕获 |
| 退场 N5 | **A/U** `F` 猎人/博士/宠物剧情动作 | **A/U** `C+F` 解救/实验室角色收尾 | **U/U** `D` 离体粒子/拖尾消散和材质恢复待核 | **U/U** `R` 环境、灯光、后处理复原待核 | **A/R** `F` 结局对白、冻结/credits 流程 | **C/U** `A+R` 剧情声音与音乐恢复/结束 |

原生来源按行关联到该行六格；U 格只有检索上下文，不因此变成已确认机制。
- N1：`decompiled/GenericIntroDoer.cs:532`；`decompiled/BossFinalGuideIntroDoer.cs:73`；`decompiled/GuidePastController.cs:105`
- N2：`decompiled/AIAnimator.cs:344`；`decompiled/HealthHaver.cs:385`；`decompiled/BossFinalGuideBuffBehavior.cs:19`；`decompiled/GuidePastController.cs:155`；`decompiled/GuidePastController.cs:105`
- N3：`decompiled/BossFinalGuideBuffBehavior.cs:19`；`decompiled/BossFinalGuideBuffBehavior.cs:35`
- N4：`decompiled/HealthHaver.cs:817`；`decompiled/HealthHaver.cs:1305`；`decompiled/BossFinalGuideDeathController.cs:33`；`decompiled/GuidePastController.cs:268`
- N5：`decompiled/HealthHaver.cs:1305`；`decompiled/GuidePastController.cs:268`

### 相关实现

- `A` 编排音频事件：0xBF/0xC0 捕获/可靠投递/播放；仅挂 tk2d ProcessEvents、WarpClipToLocalTime、AIActor.HandleAnimationEvent、AudioAnimatorListener.HandleAnimationEvent 四处。不是全局 PostEvent 钩子，脚本直发和阶段音乐须另核；ACK 不等于实际发声。 来源：`src/EtgMultiplayerAuthoredAudioCapture.cs:75`；`src/EtgMultiplayerAuthoredAudioDelivery.cs:9`；`src/EtgMultiplayerAuthoredAudioPlayback.cs:1`
  已有测试线索（未运行）：`tests/AuthoredAudioCaptureTests.cs`、`tests/AuthoredAudioWorldRouteTests.cs`、`tests/AuthoredAudioPlaybackTests.cs`。

- `B` Boss 状态/集结：0x70/104B 的健康、显隐、颜色、高度、intro phase、Boss 卡/血条及入场镜头；0x75/0x76 集结。根位置属 E。客户端不执行原生 intro 生命周期，不能指望 SpecificIntro 自动补效果。 来源：`src/EtgMultiplayerBosses.cs:13`；`src/EtgMultiplayerBosses.cs:62`；`src/EtgMultiplayerBosses.cs:546`；`src/EtgMultiplayerBosses.cs:573`；`src/EtgMultiplayerBossAssembly.cs:13`；`src/EtgMultiplayerBossAssembly.cs:162`
  已有测试线索（未运行）：`tests/BossBarTests.cs`、`tests/BossIntroMinimapTests.cs`、`tests/BossAssemblyRuntimeTests.cs`、`tests/FourPlayerBossCasesScenario.cs`。

- `C` 白名单 Boss 子精灵：0xAD；BulletKingIntro、四个指定 GUID、DoorMimic、普通 DraGunIntro、HighPriest、TankTreader、Statue 条件白名单。采样子精灵位置/帧/显隐/颜色及有限材质，不是任意粒子/模型/灯光通道。 来源：`src/EtgMultiplayerBossChildren.cs:59`；`src/EtgMultiplayerBossChildren.cs:166`；`src/EtgMultiplayerBossChildren.cs:281`；`src/EtgMultiplayerBossChildren.cs:403`；`src/EtgMultiplayerBossChildrenWire.cs:8`
  已有测试线索（未运行）：`tests/BossChildrenCoverageTests.cs`、`tests/BossChildMaterialTests.cs`、`tests/BossChildrenWireTests.cs`。

- `D` 敌人死亡/手动死亡演出：0x1A/0xA4 终态与手动演出白名单：BulletKing、Blobulord、Helicopter、TankTreader、Bunker、Gunon、Meduzi、DemonWall、GiantPowderSkull、Infinilich。反射调用和 watchdog 不证明每段原生副作用可安全完整回放。 来源：`src/EtgMultiplayerDeathStreamWire.cs:22`；`src/EtgMultiplayerBossDeath.cs:32`；`src/EtgMultiplayerBossDeath.cs:110`
  已有测试线索（未运行）：`tests/BossCoopDeathTests.cs`、`tests/BossPresentationLifetimeTests.cs`。

- `E` 敌人身体/出生/退休：0x10 姿态/影子帧、0x13 出生、0x11 移除及副本武器/手/剪影显隐处理；只证明相关 AIActor 展示通道存在，不包含任意脚本、Unity Animation 骨架或独立 UI。 来源：`src/EtgMultiplayerMod.cs:57`；`src/EtgMultiplayerMod.cs:79`；`src/EtgMultiplayerMod.cs:83`；`src/EtgMultiplayerEnemyVisuals.cs:310`；`src/EtgMultiplayerEnemyVisuals.cs:338`
  已有测试线索（未运行）：`tests/BossRuntimeTests.cs`。

- `F` 路线/出口/团队结算：0x0B/0x0C 换层、出口门禁和团队结算；Past 场景有目的地支持，但 END_TIMES 的 Ark 被替换为团队胜利，不执行原生 Clockhair/Past 流程。路线可描述不代表 Past Boss 演出已支持。 来源：`src/EtgMultiplayerFloors.cs:12`；`src/EtgMultiplayerFloors.cs:49`；`src/EtgMultiplayerFloors.cs:109`；`src/EtgMultiplayerExits.cs:27`；`src/EtgMultiplayerTeamSettlement.cs:31`
  已有测试线索（未运行）：`tests/ArkSettlementTests.cs`、`tests/BossRushFloorTests.cs`、`tests/BossRushVictoryTests.cs`。

- `P` 弹幕/光束及既有专项：世界弹体、玩家弹体/网格、SkyRocket 等已有独立通道；具体轨迹与阵列由 #23 及现有实例票追踪。本矩阵只记录 Boss 表现关联，不据弹体存在推导周边演出通过。 来源：`src/EtgMultiplayerProjectiles.cs:548`；`src/EtgMultiplayerProjectiles.cs:1104`；`src/EtgMultiplayerPlayerShots.cs:315`；`src/EtgMultiplayerPlayerMeshes.cs:242`；`src/EtgMultiplayerRocketSync.cs:132`

- `R` 房间表现/灯光/音乐：0x74 房间状态与 0xB8 灯光快照；水面/黑房/清房和 RoomMusic 通知已有实现。它们不是所有 AdditionalBraveLight、Pixelator 后处理、震屏或 Boss 专曲的通用同步。 来源：`src/EtgMultiplayerRooms.cs:13`；`src/EtgMultiplayerRoomLighting.cs:19`；`src/EtgMultiplayerRoomLightingWire.cs:8`；`src/EtgMultiplayerRoomDarkness.cs:7`；`src/EtgMultiplayerRoomMusic.cs:93`；`src/EtgMultiplayerRoomPresentation.cs:405`
  已有测试线索（未运行）：`tests/RoomDarknessTests.cs`、`tests/RoomLightingIntegrationTests.cs`。

## 罪犯过去 Black Stache：增援、车灯/排气与驾车结局

条目：`convict-past`。路线：Convict Past，fs_convict。

资源绑定：BossFinalConvictDeathController/HegemonyReinforceDoer 与 ConvictPastController。

结局汽车是场景拥有对象，不在 Boss 根子精灵保证范围。

关联：#13、#14、#15。这些是引用关系，不是给 #23/#25 新增阻塞依赖。

### black-stache-convict / Black Stache

独立测试 ID：`boss-presentation/black-stache-convict`；`planned_not_implemented`。

| 阶段 | 身体动画 | 附属对象 | 粒子/拖尾/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐 |
| --- | --- | --- | --- | --- | --- | --- |
| 入场 N1 | **C/P** `E+B` 实际绑定 Generic/SpecificIntro 后的根精灵、显隐、入场相位 | **A/U** `E+C` Boss/增援和场景汽车 | **U/U** `C` 独立粒子、拖尾、材质未在此默认项确认 | **A/U** `R` headlights 车灯 | **A/U** `B+F` 过去剧情对白到 Boss 开始 | **C/P** `A+R` 通用入场/音乐与动画事件；脚本直发事件另核 |
| 战斗 N2 | **A/P** `E+B` AIActor 身体动作、姿态、显隐和生命值；不含任意附属驱动 | **A/P** `E+C` Hegemony 增援演员和枪 | **C/U** `P+C` 枪口/手雷/场景周边特效 | **U/U** `R` 本 Boss 的独立灯光/屏幕效果待核 | **C/P** `B` Boss 血条；战斗中特殊缩放/锁镜头另核 | **C/P** `A+R` 动画事件/房间战斗音乐；专属脚本发声不自动覆盖 |
| 转阶段 N3 | **U/U** `E+B` 未确认独立形态转换；攻击内状态切换不自动称多阶段 Boss | **U/U** `C+E` 转阶段附属对象适用性待核 | **U/U** `C` 转阶段特效适用性待核 | **U/U** `R` 转阶段灯光/屏幕效果适用性待核 | **U/U** `B` 转阶段镜头/UI 适用性待核 | **U/U** `A+R` 转阶段音效/音乐适用性待核 |
| 死亡 N4 | **A/U** `D+F` 死亡回调转过去导演，不在 D 手动白名单 | **U/U** `D+C` 碎片、死亡替身、附属对象退休待核 | **U/U** `D` 独立死亡粒子/材质待核 | **U/U** `R` 死亡灯光/震屏/淡出不能套用枪龙 DV | **C/P** `B` Boss 血条退休；死亡专用镜头不由此证明 | **C/U** `A+R` HealthHaver 及脚本死亡音效/音乐；四音频 callsite 并非全局捕获 |
| 退场 N5 | **A/U** `F` 玩家上车与驶离 | **A/U** `C+F` 汽车/场景角色独立对象 | **A/U** `C` 汽车排气 ParticleSystem | **A/U** `R` 车灯/结局冻结画面 | **A/R** `F` 驾车镜头/credits/结局 UI | **A/U** `A+R` Ending_State_02 等场景音乐/引擎音效 |

原生来源按行关联到该行六格；U 格只有检索上下文，不因此变成已确认机制。
- N1：`decompiled/GenericIntroDoer.cs:532`；`decompiled/ConvictPastController.cs:247`；`decompiled/ConvictPastController.cs:314`
- N2：`decompiled/AIAnimator.cs:344`；`decompiled/HealthHaver.cs:385`；`decompiled/BossFinalConvictHegemonyReinforceDoer.cs:1`；`decompiled/BossFinalConvictShootBehavior.cs:1`
- N3：本条尚未确认原生来源；保持 U，不按 N/A 排除。
- N4：`decompiled/HealthHaver.cs:817`；`decompiled/HealthHaver.cs:1305`；`decompiled/BossFinalConvictDeathController.cs:15`
- N5：`decompiled/HealthHaver.cs:1305`；`decompiled/ConvictPastController.cs:330`；`decompiled/ConvictPastController.cs:427`

### 相关实现

- `A` 编排音频事件：0xBF/0xC0 捕获/可靠投递/播放；仅挂 tk2d ProcessEvents、WarpClipToLocalTime、AIActor.HandleAnimationEvent、AudioAnimatorListener.HandleAnimationEvent 四处。不是全局 PostEvent 钩子，脚本直发和阶段音乐须另核；ACK 不等于实际发声。 来源：`src/EtgMultiplayerAuthoredAudioCapture.cs:75`；`src/EtgMultiplayerAuthoredAudioDelivery.cs:9`；`src/EtgMultiplayerAuthoredAudioPlayback.cs:1`
  已有测试线索（未运行）：`tests/AuthoredAudioCaptureTests.cs`、`tests/AuthoredAudioWorldRouteTests.cs`、`tests/AuthoredAudioPlaybackTests.cs`。

- `B` Boss 状态/集结：0x70/104B 的健康、显隐、颜色、高度、intro phase、Boss 卡/血条及入场镜头；0x75/0x76 集结。根位置属 E。客户端不执行原生 intro 生命周期，不能指望 SpecificIntro 自动补效果。 来源：`src/EtgMultiplayerBosses.cs:13`；`src/EtgMultiplayerBosses.cs:62`；`src/EtgMultiplayerBosses.cs:546`；`src/EtgMultiplayerBosses.cs:573`；`src/EtgMultiplayerBossAssembly.cs:13`；`src/EtgMultiplayerBossAssembly.cs:162`
  已有测试线索（未运行）：`tests/BossBarTests.cs`、`tests/BossIntroMinimapTests.cs`、`tests/BossAssemblyRuntimeTests.cs`、`tests/FourPlayerBossCasesScenario.cs`。

- `C` 白名单 Boss 子精灵：0xAD；BulletKingIntro、四个指定 GUID、DoorMimic、普通 DraGunIntro、HighPriest、TankTreader、Statue 条件白名单。采样子精灵位置/帧/显隐/颜色及有限材质，不是任意粒子/模型/灯光通道。 来源：`src/EtgMultiplayerBossChildren.cs:59`；`src/EtgMultiplayerBossChildren.cs:166`；`src/EtgMultiplayerBossChildren.cs:281`；`src/EtgMultiplayerBossChildren.cs:403`；`src/EtgMultiplayerBossChildrenWire.cs:8`
  已有测试线索（未运行）：`tests/BossChildrenCoverageTests.cs`、`tests/BossChildMaterialTests.cs`、`tests/BossChildrenWireTests.cs`。

- `D` 敌人死亡/手动死亡演出：0x1A/0xA4 终态与手动演出白名单：BulletKing、Blobulord、Helicopter、TankTreader、Bunker、Gunon、Meduzi、DemonWall、GiantPowderSkull、Infinilich。反射调用和 watchdog 不证明每段原生副作用可安全完整回放。 来源：`src/EtgMultiplayerDeathStreamWire.cs:22`；`src/EtgMultiplayerBossDeath.cs:32`；`src/EtgMultiplayerBossDeath.cs:110`
  已有测试线索（未运行）：`tests/BossCoopDeathTests.cs`、`tests/BossPresentationLifetimeTests.cs`。

- `E` 敌人身体/出生/退休：0x10 姿态/影子帧、0x13 出生、0x11 移除及副本武器/手/剪影显隐处理；只证明相关 AIActor 展示通道存在，不包含任意脚本、Unity Animation 骨架或独立 UI。 来源：`src/EtgMultiplayerMod.cs:57`；`src/EtgMultiplayerMod.cs:79`；`src/EtgMultiplayerMod.cs:83`；`src/EtgMultiplayerEnemyVisuals.cs:310`；`src/EtgMultiplayerEnemyVisuals.cs:338`
  已有测试线索（未运行）：`tests/BossRuntimeTests.cs`。

- `F` 路线/出口/团队结算：0x0B/0x0C 换层、出口门禁和团队结算；Past 场景有目的地支持，但 END_TIMES 的 Ark 被替换为团队胜利，不执行原生 Clockhair/Past 流程。路线可描述不代表 Past Boss 演出已支持。 来源：`src/EtgMultiplayerFloors.cs:12`；`src/EtgMultiplayerFloors.cs:49`；`src/EtgMultiplayerFloors.cs:109`；`src/EtgMultiplayerExits.cs:27`；`src/EtgMultiplayerTeamSettlement.cs:31`
  已有测试线索（未运行）：`tests/ArkSettlementTests.cs`、`tests/BossRushFloorTests.cs`、`tests/BossRushVictoryTests.cs`。

- `P` 弹幕/光束及既有专项：世界弹体、玩家弹体/网格、SkyRocket 等已有独立通道；具体轨迹与阵列由 #23 及现有实例票追踪。本矩阵只记录 Boss 表现关联，不据弹体存在推导周边演出通过。 来源：`src/EtgMultiplayerProjectiles.cs:548`；`src/EtgMultiplayerProjectiles.cs:1104`；`src/EtgMultiplayerPlayerShots.cs:315`；`src/EtgMultiplayerPlayerMeshes.cs:242`；`src/EtgMultiplayerRocketSync.cs:132`

- `R` 房间表现/灯光/音乐：0x74 房间状态与 0xB8 灯光快照；水面/黑房/清房和 RoomMusic 通知已有实现。它们不是所有 AdditionalBraveLight、Pixelator 后处理、震屏或 Boss 专曲的通用同步。 来源：`src/EtgMultiplayerRooms.cs:13`；`src/EtgMultiplayerRoomLighting.cs:19`；`src/EtgMultiplayerRoomLightingWire.cs:8`；`src/EtgMultiplayerRoomDarkness.cs:7`；`src/EtgMultiplayerRoomMusic.cs:93`；`src/EtgMultiplayerRoomPresentation.cs:405`
  已有测试线索（未运行）：`tests/RoomDarknessTests.cs`、`tests/RoomLightingIntegrationTests.cs`。

## 机器人过去 Last Human：火炬、终结者 UI 与机器人关闭

条目：`robot-past`。路线：Robot Past，fs_robot。

资源绑定：BossFinalRobotIntro/Death 与 RobotPastController。

Intro.EndIntro 显式 StopVfx(torch_intro)，客户端不执行原生 intro 时必须证明另一路收尾。

关联：#13、#14、#15。这些是引用关系，不是给 #23/#25 新增阻塞依赖。

### last-human-robot / Last Human

独立测试 ID：`boss-presentation/last-human-robot`；`planned_not_implemented`。

| 阶段 | 身体动画 | 附属对象 | 粒子/拖尾/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐 |
| --- | --- | --- | --- | --- | --- | --- |
| 入场 N1 | **C/P** `E+B` 实际绑定 Generic/SpecificIntro 后的根精灵、显隐、入场相位 | **U/U** `C` 独立附属对象须按该 Prefab 核对，不能由根精灵推断 | **A/U** `C` torch_intro 的开/停与传送效果 | **U/U** `R` 专属灯光、震屏、后处理未在此默认项确认 | **A/U** `B+F` TerminatorPanel 覆盖 UI、重定中心和战斗开始 | **A/U** `A` chestwarp_use 等场景直接事件 |
| 战斗 N2 | **A/P** `E+B` AIActor 身体动作、姿态、显隐和生命值；不含任意附属驱动 | **C/U** `E+C` 武器与场景机器人各自身份 | **C/P** `G+P` 毒性攻击/地面特效的实际来源和清理 | **U/U** `R` 本 Boss 的独立灯光/屏幕效果待核 | **C/P** `B` Boss 血条；战斗中特殊缩放/锁镜头另核 | **C/P** `A+R` 动画事件/房间战斗音乐；专属脚本发声不自动覆盖 |
| 转阶段 N3 | **U/U** `E+B` 未确认独立形态转换；攻击内状态切换不自动称多阶段 Boss | **U/U** `C+E` 转阶段附属对象适用性待核 | **U/U** `C` 转阶段特效适用性待核 | **U/U** `R` 转阶段灯光/屏幕效果适用性待核 | **U/U** `B` 转阶段镜头/UI 适用性待核 | **U/U** `A+R` 转阶段音效/音乐适用性待核 |
| 死亡 N4 | **A/U** `D+F` 死亡交给 RobotPastController；非 D 手动白名单 | **U/U** `D+C` 碎片、死亡替身、附属对象退休待核 | **U/U** `D` 独立死亡粒子/材质待核 | **U/U** `R` 死亡灯光/震屏/淡出不能套用枪龙 DV | **C/P** `B` Boss 血条退休；死亡专用镜头不由此证明 | **C/U** `A+R` HealthHaver 及脚本死亡音效/音乐；四音频 callsite 并非全局捕获 |
| 退场 N5 | **A/U** `E+F` 场景机器人 TurnRobotsOff 与玩家结局动作 | **A/U** `C+F` 多个机器人/场景对象关闭 | **C/U** `C` 火炬/传送和关机表现清理 | **U/U** `R` 环境、灯光、后处理复原待核 | **A/R** `F` 过去结局 UI/镜头 | **C/U** `A+R` 关机/结局声音 |

原生来源按行关联到该行六格；U 格只有检索上下文，不因此变成已确认机制。
- N1：`decompiled/GenericIntroDoer.cs:532`；`decompiled/BossFinalRobotIntroDoer.cs:11`；`decompiled/RobotPastController.cs:115`；`decompiled/RobotPastController.cs:227`
- N2：`decompiled/AIAnimator.cs:344`；`decompiled/HealthHaver.cs:385`；`decompiled/BossFinalRobotPoisonBehavior.cs:1`
- N3：本条尚未确认原生来源；保持 U，不按 N/A 排除。
- N4：`decompiled/HealthHaver.cs:817`；`decompiled/HealthHaver.cs:1305`；`decompiled/BossFinalRobotDeathController.cs:16`
- N5：`decompiled/HealthHaver.cs:1305`；`decompiled/RobotPastController.cs:257`；`decompiled/RobotPastController.cs:392`

### 相关实现

- `A` 编排音频事件：0xBF/0xC0 捕获/可靠投递/播放；仅挂 tk2d ProcessEvents、WarpClipToLocalTime、AIActor.HandleAnimationEvent、AudioAnimatorListener.HandleAnimationEvent 四处。不是全局 PostEvent 钩子，脚本直发和阶段音乐须另核；ACK 不等于实际发声。 来源：`src/EtgMultiplayerAuthoredAudioCapture.cs:75`；`src/EtgMultiplayerAuthoredAudioDelivery.cs:9`；`src/EtgMultiplayerAuthoredAudioPlayback.cs:1`
  已有测试线索（未运行）：`tests/AuthoredAudioCaptureTests.cs`、`tests/AuthoredAudioWorldRouteTests.cs`、`tests/AuthoredAudioPlaybackTests.cs`。

- `B` Boss 状态/集结：0x70/104B 的健康、显隐、颜色、高度、intro phase、Boss 卡/血条及入场镜头；0x75/0x76 集结。根位置属 E。客户端不执行原生 intro 生命周期，不能指望 SpecificIntro 自动补效果。 来源：`src/EtgMultiplayerBosses.cs:13`；`src/EtgMultiplayerBosses.cs:62`；`src/EtgMultiplayerBosses.cs:546`；`src/EtgMultiplayerBosses.cs:573`；`src/EtgMultiplayerBossAssembly.cs:13`；`src/EtgMultiplayerBossAssembly.cs:162`
  已有测试线索（未运行）：`tests/BossBarTests.cs`、`tests/BossIntroMinimapTests.cs`、`tests/BossAssemblyRuntimeTests.cs`、`tests/FourPlayerBossCasesScenario.cs`。

- `C` 白名单 Boss 子精灵：0xAD；BulletKingIntro、四个指定 GUID、DoorMimic、普通 DraGunIntro、HighPriest、TankTreader、Statue 条件白名单。采样子精灵位置/帧/显隐/颜色及有限材质，不是任意粒子/模型/灯光通道。 来源：`src/EtgMultiplayerBossChildren.cs:59`；`src/EtgMultiplayerBossChildren.cs:166`；`src/EtgMultiplayerBossChildren.cs:281`；`src/EtgMultiplayerBossChildren.cs:403`；`src/EtgMultiplayerBossChildrenWire.cs:8`
  已有测试线索（未运行）：`tests/BossChildrenCoverageTests.cs`、`tests/BossChildMaterialTests.cs`、`tests/BossChildrenWireTests.cs`。

- `D` 敌人死亡/手动死亡演出：0x1A/0xA4 终态与手动演出白名单：BulletKing、Blobulord、Helicopter、TankTreader、Bunker、Gunon、Meduzi、DemonWall、GiantPowderSkull、Infinilich。反射调用和 watchdog 不证明每段原生副作用可安全完整回放。 来源：`src/EtgMultiplayerDeathStreamWire.cs:22`；`src/EtgMultiplayerBossDeath.cs:32`；`src/EtgMultiplayerBossDeath.cs:110`
  已有测试线索（未运行）：`tests/BossCoopDeathTests.cs`、`tests/BossPresentationLifetimeTests.cs`。

- `E` 敌人身体/出生/退休：0x10 姿态/影子帧、0x13 出生、0x11 移除及副本武器/手/剪影显隐处理；只证明相关 AIActor 展示通道存在，不包含任意脚本、Unity Animation 骨架或独立 UI。 来源：`src/EtgMultiplayerMod.cs:57`；`src/EtgMultiplayerMod.cs:79`；`src/EtgMultiplayerMod.cs:83`；`src/EtgMultiplayerEnemyVisuals.cs:310`；`src/EtgMultiplayerEnemyVisuals.cs:338`
  已有测试线索（未运行）：`tests/BossRuntimeTests.cs`。

- `F` 路线/出口/团队结算：0x0B/0x0C 换层、出口门禁和团队结算；Past 场景有目的地支持，但 END_TIMES 的 Ark 被替换为团队胜利，不执行原生 Clockhair/Past 流程。路线可描述不代表 Past Boss 演出已支持。 来源：`src/EtgMultiplayerFloors.cs:12`；`src/EtgMultiplayerFloors.cs:49`；`src/EtgMultiplayerFloors.cs:109`；`src/EtgMultiplayerExits.cs:27`；`src/EtgMultiplayerTeamSettlement.cs:31`
  已有测试线索（未运行）：`tests/ArkSettlementTests.cs`、`tests/BossRushFloorTests.cs`、`tests/BossRushVictoryTests.cs`。

- `G` Goop 权威：0x48/0x49/0x4C-0x4F/0x86 的操作/定义/基线，已有部分实现；特殊来源、着色/接触/清理由 #9 继续验证。 来源：`src/EtgMultiplayerGoopWire.cs:22`

- `P` 弹幕/光束及既有专项：世界弹体、玩家弹体/网格、SkyRocket 等已有独立通道；具体轨迹与阵列由 #23 及现有实例票追踪。本矩阵只记录 Boss 表现关联，不据弹体存在推导周边演出通过。 来源：`src/EtgMultiplayerProjectiles.cs:548`；`src/EtgMultiplayerProjectiles.cs:1104`；`src/EtgMultiplayerPlayerShots.cs:315`；`src/EtgMultiplayerPlayerMeshes.cs:242`；`src/EtgMultiplayerRocketSync.cs:132`

- `R` 房间表现/灯光/音乐：0x74 房间状态与 0xB8 灯光快照；水面/黑房/清房和 RoomMusic 通知已有实现。它们不是所有 AdditionalBraveLight、Pixelator 后处理、震屏或 Boss 专曲的通用同步。 来源：`src/EtgMultiplayerRooms.cs:13`；`src/EtgMultiplayerRoomLighting.cs:19`；`src/EtgMultiplayerRoomLightingWire.cs:8`；`src/EtgMultiplayerRoomDarkness.cs:7`；`src/EtgMultiplayerRoomMusic.cs:93`；`src/EtgMultiplayerRoomPresentation.cs:405`
  已有测试线索（未运行）：`tests/RoomDarknessTests.cs`、`tests/RoomLightingIntegrationTests.cs`。

## 子弹过去 Agunim：悬浮战、落败与王座房过渡

条目：`bullet-agunim`。路线：Bullet Past，fs_bullet 前段 Boss。

资源绑定：AgunimIntroDoer/DeathController、BossFinalBulletAgunim* 与 BulletPastRoomController。

只探索身体/演出；#17 反射边界保持暂缓。此 Agunim 不等于 R&G Helicopter 或 PhantomAgunim 小 Boss。

关联：#13、#14、#15、#17。这些是引用关系，不是给 #23/#25 新增阻塞依赖。

### agunim-bullet-past / Bullet Past Agunim

独立测试 ID：`boss-presentation/agunim-bullet-past`；`planned_not_implemented`。

| 阶段 | 身体动画 | 附属对象 | 粒子/拖尾/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐 |
| --- | --- | --- | --- | --- | --- | --- |
| 入场 N1 | **C/P** `E+B` 实际绑定 Generic/SpecificIntro 后的根精灵、显隐、入场相位 | **C/U** `C` 悬浮演员与王座房剧情对象 | **U/U** `C` 独立粒子、拖尾、材质未在此默认项确认 | **U/U** `R` 专属灯光、震屏、后处理未在此默认项确认 | **A/U** `B+F` 过去对白/镜头与 Agunim 入场 | **C/P** `A+R` 通用入场/音乐与动画事件；脚本直发事件另核 |
| 战斗 N2 | **A/P** `E` 悬浮移动/攻击动画 | **U/U** `C+E` 武器/召唤物/独立拥有者的资源与生命周期待核 | **C/P** `P+C` 蓄力/雷电等可见表现；反射权限不在本票扩展 | **U/U** `R` 本 Boss 的独立灯光/屏幕效果待核 | **C/P** `B` Boss 血条；战斗中特殊缩放/锁镜头另核 | **C/P** `A+R` 动画事件/房间战斗音乐；专属脚本发声不自动覆盖 |
| 转阶段 N3 | **A/U** `D+F` Agunim 战败到后续 Cannon 路线 | **A/U** `C+R` 王座房门移动/房间对象 | **U/U** `C` 转阶段特效适用性待核 | **A/U** `R` 震屏/场景变化 | **A/R** `F` 玩家剧情移动/新房间导演 | **A/U** `A+R` quake_loop 开始/结束 |
| 死亡 N4 | **A/U** `D` Agunim 专属 post-death 爆炸，不在 D 白名单 | **U/U** `D+C` 碎片、死亡替身、附属对象退休待核 | **A/U** `D` 落败爆炸/消散 | **U/U** `R` 死亡灯光/震屏/淡出不能套用枪龙 DV | **C/P** `B` Boss 血条退休；死亡专用镜头不由此证明 | **C/U** `A+R` HealthHaver 及脚本死亡音效/音乐；四音频 callsite 并非全局捕获 |
| 退场 N5 | **C/P** `E+D` 实体退休/尸体末态；不是所有原生退场动画已回放 | **U/U** `C+E` 遗留对象、奖励关联物及其回收待核 | **U/U** `D` 离体粒子/拖尾消散和材质恢复待核 | **U/U** `R` 环境、灯光、后处理复原待核 | **A/R** `F` 不提前结算整段 Bullet Past | **C/P** `R+A` 清房音乐通知存在；遗留循环/专曲停止待核 |

原生来源按行关联到该行六格；U 格只有检索上下文，不因此变成已确认机制。
- N1：`decompiled/GenericIntroDoer.cs:532`；`decompiled/AgunimIntroDoer.cs:7`；`decompiled/BulletPastRoomController.cs:264`
- N2：`decompiled/AIAnimator.cs:344`；`decompiled/HealthHaver.cs:385`；`decompiled/BossFinalBulletAgunimMoveBehavior.cs:1`
- N3：`decompiled/BulletPastRoomController.cs:303`；`decompiled/BulletPastRoomController.cs:225`
- N4：`decompiled/HealthHaver.cs:817`；`decompiled/HealthHaver.cs:1305`；`decompiled/AgunimDeathController.cs:27`
- N5：`decompiled/HealthHaver.cs:1305`；`decompiled/BulletPastRoomController.cs:303`

### 相关实现

- `A` 编排音频事件：0xBF/0xC0 捕获/可靠投递/播放；仅挂 tk2d ProcessEvents、WarpClipToLocalTime、AIActor.HandleAnimationEvent、AudioAnimatorListener.HandleAnimationEvent 四处。不是全局 PostEvent 钩子，脚本直发和阶段音乐须另核；ACK 不等于实际发声。 来源：`src/EtgMultiplayerAuthoredAudioCapture.cs:75`；`src/EtgMultiplayerAuthoredAudioDelivery.cs:9`；`src/EtgMultiplayerAuthoredAudioPlayback.cs:1`
  已有测试线索（未运行）：`tests/AuthoredAudioCaptureTests.cs`、`tests/AuthoredAudioWorldRouteTests.cs`、`tests/AuthoredAudioPlaybackTests.cs`。

- `B` Boss 状态/集结：0x70/104B 的健康、显隐、颜色、高度、intro phase、Boss 卡/血条及入场镜头；0x75/0x76 集结。根位置属 E。客户端不执行原生 intro 生命周期，不能指望 SpecificIntro 自动补效果。 来源：`src/EtgMultiplayerBosses.cs:13`；`src/EtgMultiplayerBosses.cs:62`；`src/EtgMultiplayerBosses.cs:546`；`src/EtgMultiplayerBosses.cs:573`；`src/EtgMultiplayerBossAssembly.cs:13`；`src/EtgMultiplayerBossAssembly.cs:162`
  已有测试线索（未运行）：`tests/BossBarTests.cs`、`tests/BossIntroMinimapTests.cs`、`tests/BossAssemblyRuntimeTests.cs`、`tests/FourPlayerBossCasesScenario.cs`。

- `C` 白名单 Boss 子精灵：0xAD；BulletKingIntro、四个指定 GUID、DoorMimic、普通 DraGunIntro、HighPriest、TankTreader、Statue 条件白名单。采样子精灵位置/帧/显隐/颜色及有限材质，不是任意粒子/模型/灯光通道。 来源：`src/EtgMultiplayerBossChildren.cs:59`；`src/EtgMultiplayerBossChildren.cs:166`；`src/EtgMultiplayerBossChildren.cs:281`；`src/EtgMultiplayerBossChildren.cs:403`；`src/EtgMultiplayerBossChildrenWire.cs:8`
  已有测试线索（未运行）：`tests/BossChildrenCoverageTests.cs`、`tests/BossChildMaterialTests.cs`、`tests/BossChildrenWireTests.cs`。

- `D` 敌人死亡/手动死亡演出：0x1A/0xA4 终态与手动演出白名单：BulletKing、Blobulord、Helicopter、TankTreader、Bunker、Gunon、Meduzi、DemonWall、GiantPowderSkull、Infinilich。反射调用和 watchdog 不证明每段原生副作用可安全完整回放。 来源：`src/EtgMultiplayerDeathStreamWire.cs:22`；`src/EtgMultiplayerBossDeath.cs:32`；`src/EtgMultiplayerBossDeath.cs:110`
  已有测试线索（未运行）：`tests/BossCoopDeathTests.cs`、`tests/BossPresentationLifetimeTests.cs`。

- `E` 敌人身体/出生/退休：0x10 姿态/影子帧、0x13 出生、0x11 移除及副本武器/手/剪影显隐处理；只证明相关 AIActor 展示通道存在，不包含任意脚本、Unity Animation 骨架或独立 UI。 来源：`src/EtgMultiplayerMod.cs:57`；`src/EtgMultiplayerMod.cs:79`；`src/EtgMultiplayerMod.cs:83`；`src/EtgMultiplayerEnemyVisuals.cs:310`；`src/EtgMultiplayerEnemyVisuals.cs:338`
  已有测试线索（未运行）：`tests/BossRuntimeTests.cs`。

- `F` 路线/出口/团队结算：0x0B/0x0C 换层、出口门禁和团队结算；Past 场景有目的地支持，但 END_TIMES 的 Ark 被替换为团队胜利，不执行原生 Clockhair/Past 流程。路线可描述不代表 Past Boss 演出已支持。 来源：`src/EtgMultiplayerFloors.cs:12`；`src/EtgMultiplayerFloors.cs:49`；`src/EtgMultiplayerFloors.cs:109`；`src/EtgMultiplayerExits.cs:27`；`src/EtgMultiplayerTeamSettlement.cs:31`
  已有测试线索（未运行）：`tests/ArkSettlementTests.cs`、`tests/BossRushFloorTests.cs`、`tests/BossRushVictoryTests.cs`。

- `P` 弹幕/光束及既有专项：世界弹体、玩家弹体/网格、SkyRocket 等已有独立通道；具体轨迹与阵列由 #23 及现有实例票追踪。本矩阵只记录 Boss 表现关联，不据弹体存在推导周边演出通过。 来源：`src/EtgMultiplayerProjectiles.cs:548`；`src/EtgMultiplayerProjectiles.cs:1104`；`src/EtgMultiplayerPlayerShots.cs:315`；`src/EtgMultiplayerPlayerMeshes.cs:242`；`src/EtgMultiplayerRocketSync.cs:132`

- `R` 房间表现/灯光/音乐：0x74 房间状态与 0xB8 灯光快照；水面/黑房/清房和 RoomMusic 通知已有实现。它们不是所有 AdditionalBraveLight、Pixelator 后处理、震屏或 Boss 专曲的通用同步。 来源：`src/EtgMultiplayerRooms.cs:13`；`src/EtgMultiplayerRoomLighting.cs:19`；`src/EtgMultiplayerRoomLightingWire.cs:8`；`src/EtgMultiplayerRoomDarkness.cs:7`；`src/EtgMultiplayerRoomMusic.cs:93`；`src/EtgMultiplayerRoomPresentation.cs:405`
  已有测试线索（未运行）：`tests/RoomDarknessTests.cs`、`tests/RoomLightingIntegrationTests.cs`。

## 子弹过去 Cannon/Gunon：落坑、战斗死亡与像素结局

条目：`bullet-cannon`。路线：Bullet Past，fs_bullet 最终 Boss。

资源绑定：GunonIntroDoer/DeathController、BossFinalBulletGunonPitController 与 BulletPastRoomController。

内部名 Gunon，显示名 Cannon；D 已有手动死亡。BulletmanEnding 不因 D 调到入口就当整段结局同步。

关联：#13、#14、#15。这些是引用关系，不是给 #23/#25 新增阻塞依赖。

### cannon-bullet-past / Cannon / Gunon

独立测试 ID：`boss-presentation/cannon-bullet-past`；`planned_not_implemented`。

| 阶段 | 身体动画 | 附属对象 | 粒子/拖尾/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐 |
| --- | --- | --- | --- | --- | --- | --- |
| 入场 N1 | **A/P** `E+B` Cannon 入场/玩家落坑 | **A/U** `C+R` 坑/王座场景装配 | **U/U** `C` 独立粒子、拖尾、材质未在此默认项确认 | **U/U** `R` 专属灯光、震屏、后处理未在此默认项确认 | **A/U** `B+F` 落坑镜头到 Boss 入场 | **C/P** `A+R` 通用入场/音乐与动画事件；脚本直发事件另核 |
| 战斗 N2 | **A/P** `E+B` AIActor 身体动作、姿态、显隐和生命值；不含任意附属驱动 | **A/U** `C+R` 坑与 slam 关联对象 | **C/P** `P+C` slam/环弹周边效果 | **C/U** `R` 落地/攻击震屏实际资源待核 | **C/P** `B` Boss 血条；战斗中特殊缩放/锁镜头另核 | **C/P** `A+R` 动画事件/房间战斗音乐；专属脚本发声不自动覆盖 |
| 转阶段 N3 | **U/U** `E+B` 未确认独立形态转换；攻击内状态切换不自动称多阶段 Boss | **U/U** `C+E` 转阶段附属对象适用性待核 | **U/U** `C` 转阶段特效适用性待核 | **U/U** `R` 转阶段灯光/屏幕效果适用性待核 | **U/U** `B` 转阶段镜头/UI 适用性待核 | **U/U** `A+R` 转阶段音效/音乐适用性待核 |
| 死亡 N4 | **A/P** `D` Gunon 手动死亡已在白名单 | **U/U** `D+C` 碎片、死亡替身、附属对象退休待核 | **A/P** `D` 死亡爆炸 | **U/U** `R` 死亡灯光/震屏/淡出不能套用枪龙 DV | **C/P** `B` Boss 血条退休；死亡专用镜头不由此证明 | **A/U** `A+D` Play_BOSS_lichB_explode_01 直接事件 |
| 退场 N5 | **A/U** `F` BulletmanEnding 玩家/像素动画 | **A/U** `F+C` 动态 spriteFromTexture 等结局对象 | **U/U** `D` 离体粒子/拖尾消散和材质恢复待核 | **A/U** `R` 冻结/结局画面 | **A/R** `F` 结束剧情/credits 与团队结算 | **C/U** `A+R` 最终剧情音乐/音效 |

原生来源按行关联到该行六格；U 格只有检索上下文，不因此变成已确认机制。
- N1：`decompiled/GenericIntroDoer.cs:532`；`decompiled/GunonIntroDoer.cs:6`；`decompiled/BulletPastRoomController.cs:160`
- N2：`decompiled/AIAnimator.cs:344`；`decompiled/HealthHaver.cs:385`；`decompiled/BossFinalBulletGunonSlamBehavior.cs:1`；`decompiled/BossFinalBulletGunonPitController.cs:1`
- N3：本条尚未确认原生来源；保持 U，不按 N/A 排除。
- N4：`decompiled/HealthHaver.cs:817`；`decompiled/HealthHaver.cs:1305`；`decompiled/GunonDeathController.cs:25`；`decompiled/GunonDeathController.cs:33`
- N5：`decompiled/HealthHaver.cs:1305`；`decompiled/BulletPastRoomController.cs:298`；`decompiled/BulletPastRoomController.cs:365`；`decompiled/BulletPastRoomController.cs:420`

### 相关实现

- `A` 编排音频事件：0xBF/0xC0 捕获/可靠投递/播放；仅挂 tk2d ProcessEvents、WarpClipToLocalTime、AIActor.HandleAnimationEvent、AudioAnimatorListener.HandleAnimationEvent 四处。不是全局 PostEvent 钩子，脚本直发和阶段音乐须另核；ACK 不等于实际发声。 来源：`src/EtgMultiplayerAuthoredAudioCapture.cs:75`；`src/EtgMultiplayerAuthoredAudioDelivery.cs:9`；`src/EtgMultiplayerAuthoredAudioPlayback.cs:1`
  已有测试线索（未运行）：`tests/AuthoredAudioCaptureTests.cs`、`tests/AuthoredAudioWorldRouteTests.cs`、`tests/AuthoredAudioPlaybackTests.cs`。

- `B` Boss 状态/集结：0x70/104B 的健康、显隐、颜色、高度、intro phase、Boss 卡/血条及入场镜头；0x75/0x76 集结。根位置属 E。客户端不执行原生 intro 生命周期，不能指望 SpecificIntro 自动补效果。 来源：`src/EtgMultiplayerBosses.cs:13`；`src/EtgMultiplayerBosses.cs:62`；`src/EtgMultiplayerBosses.cs:546`；`src/EtgMultiplayerBosses.cs:573`；`src/EtgMultiplayerBossAssembly.cs:13`；`src/EtgMultiplayerBossAssembly.cs:162`
  已有测试线索（未运行）：`tests/BossBarTests.cs`、`tests/BossIntroMinimapTests.cs`、`tests/BossAssemblyRuntimeTests.cs`、`tests/FourPlayerBossCasesScenario.cs`。

- `C` 白名单 Boss 子精灵：0xAD；BulletKingIntro、四个指定 GUID、DoorMimic、普通 DraGunIntro、HighPriest、TankTreader、Statue 条件白名单。采样子精灵位置/帧/显隐/颜色及有限材质，不是任意粒子/模型/灯光通道。 来源：`src/EtgMultiplayerBossChildren.cs:59`；`src/EtgMultiplayerBossChildren.cs:166`；`src/EtgMultiplayerBossChildren.cs:281`；`src/EtgMultiplayerBossChildren.cs:403`；`src/EtgMultiplayerBossChildrenWire.cs:8`
  已有测试线索（未运行）：`tests/BossChildrenCoverageTests.cs`、`tests/BossChildMaterialTests.cs`、`tests/BossChildrenWireTests.cs`。

- `D` 敌人死亡/手动死亡演出：0x1A/0xA4 终态与手动演出白名单：BulletKing、Blobulord、Helicopter、TankTreader、Bunker、Gunon、Meduzi、DemonWall、GiantPowderSkull、Infinilich。反射调用和 watchdog 不证明每段原生副作用可安全完整回放。 来源：`src/EtgMultiplayerDeathStreamWire.cs:22`；`src/EtgMultiplayerBossDeath.cs:32`；`src/EtgMultiplayerBossDeath.cs:110`
  已有测试线索（未运行）：`tests/BossCoopDeathTests.cs`、`tests/BossPresentationLifetimeTests.cs`。

- `E` 敌人身体/出生/退休：0x10 姿态/影子帧、0x13 出生、0x11 移除及副本武器/手/剪影显隐处理；只证明相关 AIActor 展示通道存在，不包含任意脚本、Unity Animation 骨架或独立 UI。 来源：`src/EtgMultiplayerMod.cs:57`；`src/EtgMultiplayerMod.cs:79`；`src/EtgMultiplayerMod.cs:83`；`src/EtgMultiplayerEnemyVisuals.cs:310`；`src/EtgMultiplayerEnemyVisuals.cs:338`
  已有测试线索（未运行）：`tests/BossRuntimeTests.cs`。

- `F` 路线/出口/团队结算：0x0B/0x0C 换层、出口门禁和团队结算；Past 场景有目的地支持，但 END_TIMES 的 Ark 被替换为团队胜利，不执行原生 Clockhair/Past 流程。路线可描述不代表 Past Boss 演出已支持。 来源：`src/EtgMultiplayerFloors.cs:12`；`src/EtgMultiplayerFloors.cs:49`；`src/EtgMultiplayerFloors.cs:109`；`src/EtgMultiplayerExits.cs:27`；`src/EtgMultiplayerTeamSettlement.cs:31`
  已有测试线索（未运行）：`tests/ArkSettlementTests.cs`、`tests/BossRushFloorTests.cs`、`tests/BossRushVictoryTests.cs`。

- `P` 弹幕/光束及既有专项：世界弹体、玩家弹体/网格、SkyRocket 等已有独立通道；具体轨迹与阵列由 #23 及现有实例票追踪。本矩阵只记录 Boss 表现关联，不据弹体存在推导周边演出通过。 来源：`src/EtgMultiplayerProjectiles.cs:548`；`src/EtgMultiplayerProjectiles.cs:1104`；`src/EtgMultiplayerPlayerShots.cs:315`；`src/EtgMultiplayerPlayerMeshes.cs:242`；`src/EtgMultiplayerRocketSync.cs:132`

- `R` 房间表现/灯光/音乐：0x74 房间状态与 0xB8 灯光快照；水面/黑房/清房和 RoomMusic 通知已有实现。它们不是所有 AdditionalBraveLight、Pixelator 后处理、震屏或 Boss 专曲的通用同步。 来源：`src/EtgMultiplayerRooms.cs:13`；`src/EtgMultiplayerRoomLighting.cs:19`；`src/EtgMultiplayerRoomLightingWire.cs:8`；`src/EtgMultiplayerRoomDarkness.cs:7`；`src/EtgMultiplayerRoomMusic.cs:93`；`src/EtgMultiplayerRoomPresentation.cs:405`
  已有测试线索（未运行）：`tests/RoomDarknessTests.cs`、`tests/RoomLightingIntegrationTests.cs`。

## 邪教徒过去：双玩家决斗、两种胜者与结局输入

条目：`cultist-past`。路线：Coop Cultist Past，fs_coop。

资源绑定：CoopPastController 直接访问 PrimaryPlayer/SecondaryPlayer 和 PVP_ENABLED；不是 AIActor Boss。

仅探索并记录现有二人原生假设与网络席位映射待设计，不能直接将四个远端都设为决斗者，也不能为取样改变正式 PVP/权限规则。

关联：#13、#14、#15。这些是引用关系，不是给 #23/#25 新增阻塞依赖。

### cultist-past-primary-wins / PrimaryPlayer 获胜分支

独立测试 ID：`boss-presentation/cultist-past-primary-wins`；`planned_not_implemented`。

| 阶段 | 身体动画 | 附属对象 | 粒子/拖尾/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐 |
| --- | --- | --- | --- | --- | --- | --- |
| 入场 N1 | **A/U** `未确认专属通道` 两位真实玩家面向/站位；不能走 E Boss 根 | **C/U** `未确认专属通道` 双方持有武器使用现有玩家通道，决斗模式接线另核 | **U/U** `未确认专属通道` 专属入场特效未确认 | **A/U** `R` TriggerPastFadeIn | **A/U** `F` LockConversation/对白框及 OnlyThisPlayerInput=0/1 | **A/U** `R` 明确 SwitchToBossMusic(Beholster) 事件 |
| 战斗 N2 | **A/U** `未确认专属通道` 双玩家 PVP，现有玩家姿态不是该模式已完整支持 | **C/P** `P` 武器/弹体可复用部分玩家表现 | **C/P** `P` 玩家武器粒子/弹体按实物配置 | **U/U** `R` 决斗特有屏幕效果待核 | **A/U** `F` 玩家 UI 和决斗控制权；不应生成普通 Boss 血条 | **A/U** `R` 决斗 Boss 音乐生命周期 |
| 转阶段 N3 | **A/U** `未确认专属通道` 一方死亡后 PVP_ENABLED=false，转胜者结局 | **C/U** `未确认专属通道` 双方武器/残留弹体的终止条件 | **U/U** `未确认专属通道` 胜者转场特效未独立确认 | **A/U** `R` 必要时 FadeToBlack 并重定位 | **A/U** `F` 锁双方输入；镜头对话中心依据胜者分支 | **A/U** `R` EndBossMusic |
| 死亡 N4 | **A/U** `未确认专属通道` 死亡的是玩家而非 Boss；两种胜者分别记录 | **U/U** `未确认专属通道` 玩家死亡附属对象的真实范围待核 | **C/U** `未确认专属通道` 玩家落败表现不可用普通敌人 D 代替 | **C/U** `R` 落败后的屏幕处理见对应胜者分支 | **A/U** `F` 避免普通团队全灭结算抢先接管决斗结局 | **C/U** `R` 落败音效与结局音乐 |
| 退场 N5 | **A/U** `未确认专属通道` 胜者/败者对白与姿态 | **A/U** `F` TimeTubeCredits/结局边框对象 | **C/U** `未确认专属通道` credits 关联可见效果 | **A/U** `R` FreezeFrame 与过去结局 | **A/R** `F` 按胜者 PlayerIDX 的 credits、Ammonomicon/团队结算衔接 | **C/U** `R` 结局音乐收尾 |

原生来源按行关联到该行六格；U 格只有检索上下文，不因此变成已确认机制。
- N1：`decompiled/GenericIntroDoer.cs:532`；`decompiled/CoopPastController.cs:119`；`decompiled/CoopPastController.cs:151`
- N2：`decompiled/AIAnimator.cs:344`；`decompiled/HealthHaver.cs:385`；`decompiled/CoopPastController.cs:15`；`decompiled/CoopPastController.cs:147`
- N3：`decompiled/CoopPastController.cs:15`；`decompiled/CoopPastController.cs:43`
- N4：`decompiled/HealthHaver.cs:817`；`decompiled/HealthHaver.cs:1305`；`decompiled/CoopPastController.cs:15`
- N5：`decompiled/HealthHaver.cs:1305`；`decompiled/CoopPastController.cs:43`；`decompiled/CoopPastController.cs:96`

### cultist-past-cultist-wins / SecondaryPlayer/Cultist 获胜分支

独立测试 ID：`boss-presentation/cultist-past-cultist-wins`；`planned_not_implemented`。

| 阶段 | 身体动画 | 附属对象 | 粒子/拖尾/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐 |
| --- | --- | --- | --- | --- | --- | --- |
| 入场 N1 | **A/U** `未确认专属通道` 两位真实玩家面向/站位；不能走 E Boss 根 | **C/U** `未确认专属通道` 双方持有武器使用现有玩家通道，决斗模式接线另核 | **U/U** `未确认专属通道` 专属入场特效未确认 | **A/U** `R` TriggerPastFadeIn | **A/U** `F` LockConversation/对白框及 OnlyThisPlayerInput=0/1 | **A/U** `R` 明确 SwitchToBossMusic(Beholster) 事件 |
| 战斗 N2 | **A/U** `未确认专属通道` 双玩家 PVP，现有玩家姿态不是该模式已完整支持 | **C/P** `P` 武器/弹体可复用部分玩家表现 | **C/P** `P` 玩家武器粒子/弹体按实物配置 | **U/U** `R` 决斗特有屏幕效果待核 | **A/U** `F` 玩家 UI 和决斗控制权；不应生成普通 Boss 血条 | **A/U** `R` 决斗 Boss 音乐生命周期 |
| 转阶段 N3 | **A/U** `未确认专属通道` 一方死亡后 PVP_ENABLED=false，转胜者结局 | **C/U** `未确认专属通道` 双方武器/残留弹体的终止条件 | **U/U** `未确认专属通道` 胜者转场特效未独立确认 | **A/U** `R` 必要时 FadeToBlack 并重定位 | **A/U** `F` 锁双方输入；镜头对话中心依据胜者分支 | **A/U** `R` EndBossMusic |
| 死亡 N4 | **A/U** `未确认专属通道` 死亡的是玩家而非 Boss；两种胜者分别记录 | **U/U** `未确认专属通道` 玩家死亡附属对象的真实范围待核 | **C/U** `未确认专属通道` 玩家落败表现不可用普通敌人 D 代替 | **C/U** `R` 落败后的屏幕处理见对应胜者分支 | **A/U** `F` 避免普通团队全灭结算抢先接管决斗结局 | **C/U** `R` 落败音效与结局音乐 |
| 退场 N5 | **A/U** `未确认专属通道` 胜者/败者对白与姿态 | **A/U** `F` TimeTubeCredits/结局边框对象 | **C/U** `未确认专属通道` credits 关联可见效果 | **A/U** `R` FreezeFrame 与过去结局 | **A/R** `F` 按胜者 PlayerIDX 的 credits、Ammonomicon/团队结算衔接 | **C/U** `R` 结局音乐收尾 |

原生来源按行关联到该行六格；U 格只有检索上下文，不因此变成已确认机制。
- N1：`decompiled/GenericIntroDoer.cs:532`；`decompiled/CoopPastController.cs:119`；`decompiled/CoopPastController.cs:151`
- N2：`decompiled/AIAnimator.cs:344`；`decompiled/HealthHaver.cs:385`；`decompiled/CoopPastController.cs:15`；`decompiled/CoopPastController.cs:147`
- N3：`decompiled/CoopPastController.cs:15`；`decompiled/CoopPastController.cs:43`
- N4：`decompiled/HealthHaver.cs:817`；`decompiled/HealthHaver.cs:1305`；`decompiled/CoopPastController.cs:15`
- N5：`decompiled/HealthHaver.cs:1305`；`decompiled/CoopPastController.cs:43`；`decompiled/CoopPastController.cs:96`

### 相关实现

- `F` 路线/出口/团队结算：0x0B/0x0C 换层、出口门禁和团队结算；Past 场景有目的地支持，但 END_TIMES 的 Ark 被替换为团队胜利，不执行原生 Clockhair/Past 流程。路线可描述不代表 Past Boss 演出已支持。 来源：`src/EtgMultiplayerFloors.cs:12`；`src/EtgMultiplayerFloors.cs:49`；`src/EtgMultiplayerFloors.cs:109`；`src/EtgMultiplayerExits.cs:27`；`src/EtgMultiplayerTeamSettlement.cs:31`
  已有测试线索（未运行）：`tests/ArkSettlementTests.cs`、`tests/BossRushFloorTests.cs`、`tests/BossRushVictoryTests.cs`。

- `P` 弹幕/光束及既有专项：世界弹体、玩家弹体/网格、SkyRocket 等已有独立通道；具体轨迹与阵列由 #23 及现有实例票追踪。本矩阵只记录 Boss 表现关联，不据弹体存在推导周边演出通过。 来源：`src/EtgMultiplayerProjectiles.cs:548`；`src/EtgMultiplayerProjectiles.cs:1104`；`src/EtgMultiplayerPlayerShots.cs:315`；`src/EtgMultiplayerPlayerMeshes.cs:242`；`src/EtgMultiplayerRocketSync.cs:132`

- `R` 房间表现/灯光/音乐：0x74 房间状态与 0xB8 灯光快照；水面/黑房/清房和 RoomMusic 通知已有实现。它们不是所有 AdditionalBraveLight、Pixelator 后处理、震屏或 Boss 专曲的通用同步。 来源：`src/EtgMultiplayerRooms.cs:13`；`src/EtgMultiplayerRoomLighting.cs:19`；`src/EtgMultiplayerRoomLightingWire.cs:8`；`src/EtgMultiplayerRoomDarkness.cs:7`；`src/EtgMultiplayerRoomMusic.cs:93`；`src/EtgMultiplayerRoomPresentation.cs:405`
  已有测试线索（未运行）：`tests/RoomDarknessTests.cs`、`tests/RoomLightingIntegrationTests.cs`。

## Boss 黑化变体：合法强制/禁止状态、材质与附属效果

条目：`jammed-boss-overlay`。路线：横切变体，只施加到原生允许的具名 Boss。

资源绑定：原生 BlackPhantomProperties/AIActor 黑化逻辑；每个 Boss 的 Prevent/ForceBlackPhantom 与资源装配须单独确认。

这是可复用变体维度，不虚构所有 Boss 都可自然黑化。双巫妖 CosmicTex 仍由独立票追踪；未展开无证据的全 Boss×所有修饰组合。

关联：#13、#14、#15、#29。这些是引用关系，不是给 #23/#25 新增阻塞依赖。

### boss-jammed-legal / 合法黑化 Boss 变体（具体 Boss 作为测试输入）

独立测试 ID：`boss-presentation/boss-jammed-legal`；`planned_not_implemented`。

| 阶段 | 身体动画 | 附属对象 | 粒子/拖尾/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐 |
| --- | --- | --- | --- | --- | --- | --- |
| 入场 N1 | **C/P** `J+E+B` 合法黑化/禁止黑化状态随具名 Boss 入场 | **U/U** `C` 独立附属对象须按该 Prefab 核对，不能由根精灵推断 | **C/P** `J+C` 黑化材质/描边与附属精灵一致性 | **U/U** `R` 专属灯光、震屏、后处理未在此默认项确认 | **C/P** `B` GenericIntro 的卡片、锁输入、镜头与 HUD；具体绑定待核 | **C/P** `A+R` 通用入场/音乐与动画事件；脚本直发事件另核 |
| 战斗 N2 | **C/P** `J+E` 黑化身体色/状态 | **C/U** `J+C` 子精灵/独立部件是否继承同一黑化策略 | **C/P** `J+P` 黑弹状态另由 #29；特殊材质不能通称黑化 | **U/U** `R` 本 Boss 的独立灯光/屏幕效果待核 | **C/P** `B` Boss 血条；战斗中特殊缩放/锁镜头另核 | **C/P** `A+R` 动画事件/房间战斗音乐；专属脚本发声不自动覆盖 |
| 转阶段 N3 | **C/P** `J+E` 原生强制/禁止状态变化与新实体 | **U/U** `C+E` 转阶段附属对象适用性待核 | **C/U** `J+C` 换体后黑化材质/描边重新绑定 | **U/U** `R` 转阶段灯光/屏幕效果适用性待核 | **U/U** `B` 转阶段镜头/UI 适用性待核 | **U/U** `A+R` 转阶段音效/音乐适用性待核 |
| 死亡 N4 | **C/P** `J+D` 同具名 Boss 的死亡协议仍适用 | **U/U** `D+C` 碎片、死亡替身、附属对象退休待核 | **C/U** `J+D` 黑化死亡材质/离体对象是否保持/消散 | **U/U** `R` 死亡灯光/震屏/淡出不能套用枪龙 DV | **C/P** `B` Boss 血条退休；死亡专用镜头不由此证明 | **C/U** `A+R` HealthHaver 及脚本死亡音效/音乐；四音频 callsite 并非全局捕获 |
| 退场 N5 | **C/P** `E+D` 实体退休/尸体末态；不是所有原生退场动画已回放 | **U/U** `C+E` 遗留对象、奖励关联物及其回收待核 | **C/U** `J+D` 黑化材质与子对象回收，不污染下一个拥有者 | **U/U** `R` 环境、灯光、后处理复原待核 | **C/R** `B+R+F` 血条/房间出口有通道；具体退场镜头/UI 生命周期待核 | **C/P** `R+A` 清房音乐通知存在；遗留循环/专曲停止待核 |

原生来源按行关联到该行六格；U 格只有检索上下文，不因此变成已确认机制。
- N1：`decompiled/GenericIntroDoer.cs:532`；`decompiled/BlackPhantomProperties.cs:1`
- N2：`decompiled/AIAnimator.cs:344`；`decompiled/HealthHaver.cs:385`；`decompiled/BlackPhantomProperties.cs:1`
- N3：`decompiled/LichIntroDoer.cs:23`
- N4：`decompiled/HealthHaver.cs:817`；`decompiled/HealthHaver.cs:1305`
- N5：`decompiled/HealthHaver.cs:1305`

### 相关实现

- `A` 编排音频事件：0xBF/0xC0 捕获/可靠投递/播放；仅挂 tk2d ProcessEvents、WarpClipToLocalTime、AIActor.HandleAnimationEvent、AudioAnimatorListener.HandleAnimationEvent 四处。不是全局 PostEvent 钩子，脚本直发和阶段音乐须另核；ACK 不等于实际发声。 来源：`src/EtgMultiplayerAuthoredAudioCapture.cs:75`；`src/EtgMultiplayerAuthoredAudioDelivery.cs:9`；`src/EtgMultiplayerAuthoredAudioPlayback.cs:1`
  已有测试线索（未运行）：`tests/AuthoredAudioCaptureTests.cs`、`tests/AuthoredAudioWorldRouteTests.cs`、`tests/AuthoredAudioPlaybackTests.cs`。

- `B` Boss 状态/集结：0x70/104B 的健康、显隐、颜色、高度、intro phase、Boss 卡/血条及入场镜头；0x75/0x76 集结。根位置属 E。客户端不执行原生 intro 生命周期，不能指望 SpecificIntro 自动补效果。 来源：`src/EtgMultiplayerBosses.cs:13`；`src/EtgMultiplayerBosses.cs:62`；`src/EtgMultiplayerBosses.cs:546`；`src/EtgMultiplayerBosses.cs:573`；`src/EtgMultiplayerBossAssembly.cs:13`；`src/EtgMultiplayerBossAssembly.cs:162`
  已有测试线索（未运行）：`tests/BossBarTests.cs`、`tests/BossIntroMinimapTests.cs`、`tests/BossAssemblyRuntimeTests.cs`、`tests/FourPlayerBossCasesScenario.cs`。

- `C` 白名单 Boss 子精灵：0xAD；BulletKingIntro、四个指定 GUID、DoorMimic、普通 DraGunIntro、HighPriest、TankTreader、Statue 条件白名单。采样子精灵位置/帧/显隐/颜色及有限材质，不是任意粒子/模型/灯光通道。 来源：`src/EtgMultiplayerBossChildren.cs:59`；`src/EtgMultiplayerBossChildren.cs:166`；`src/EtgMultiplayerBossChildren.cs:281`；`src/EtgMultiplayerBossChildren.cs:403`；`src/EtgMultiplayerBossChildrenWire.cs:8`
  已有测试线索（未运行）：`tests/BossChildrenCoverageTests.cs`、`tests/BossChildMaterialTests.cs`、`tests/BossChildrenWireTests.cs`。

- `D` 敌人死亡/手动死亡演出：0x1A/0xA4 终态与手动演出白名单：BulletKing、Blobulord、Helicopter、TankTreader、Bunker、Gunon、Meduzi、DemonWall、GiantPowderSkull、Infinilich。反射调用和 watchdog 不证明每段原生副作用可安全完整回放。 来源：`src/EtgMultiplayerDeathStreamWire.cs:22`；`src/EtgMultiplayerBossDeath.cs:32`；`src/EtgMultiplayerBossDeath.cs:110`
  已有测试线索（未运行）：`tests/BossCoopDeathTests.cs`、`tests/BossPresentationLifetimeTests.cs`。

- `E` 敌人身体/出生/退休：0x10 姿态/影子帧、0x13 出生、0x11 移除及副本武器/手/剪影显隐处理；只证明相关 AIActor 展示通道存在，不包含任意脚本、Unity Animation 骨架或独立 UI。 来源：`src/EtgMultiplayerMod.cs:57`；`src/EtgMultiplayerMod.cs:79`；`src/EtgMultiplayerMod.cs:83`；`src/EtgMultiplayerEnemyVisuals.cs:310`；`src/EtgMultiplayerEnemyVisuals.cs:338`
  已有测试线索（未运行）：`tests/BossRuntimeTests.cs`。

- `F` 路线/出口/团队结算：0x0B/0x0C 换层、出口门禁和团队结算；Past 场景有目的地支持，但 END_TIMES 的 Ark 被替换为团队胜利，不执行原生 Clockhair/Past 流程。路线可描述不代表 Past Boss 演出已支持。 来源：`src/EtgMultiplayerFloors.cs:12`；`src/EtgMultiplayerFloors.cs:49`；`src/EtgMultiplayerFloors.cs:109`；`src/EtgMultiplayerExits.cs:27`；`src/EtgMultiplayerTeamSettlement.cs:31`
  已有测试线索（未运行）：`tests/ArkSettlementTests.cs`、`tests/BossRushFloorTests.cs`、`tests/BossRushVictoryTests.cs`。

- `J` 黑化/Jammed：已有黑化分配/状态协议及强制/禁止状态、表现处理；双巫妖 CosmicTex 等额外材质不因黑化状态同步而自动覆盖。 来源：`src/EtgMultiplayerJammed.cs:17`；`src/EtgMultiplayerJammed.cs:220`；`src/EtgMultiplayerJammed.cs:394`；`src/EtgMultiplayerJammed.cs:440`
  已有测试线索（未运行）：`tests/JammedVisualTests.cs`、`tests/FourPlayerJammedScenario.cs`。

- `P` 弹幕/光束及既有专项：世界弹体、玩家弹体/网格、SkyRocket 等已有独立通道；具体轨迹与阵列由 #23 及现有实例票追踪。本矩阵只记录 Boss 表现关联，不据弹体存在推导周边演出通过。 来源：`src/EtgMultiplayerProjectiles.cs:548`；`src/EtgMultiplayerProjectiles.cs:1104`；`src/EtgMultiplayerPlayerShots.cs:315`；`src/EtgMultiplayerPlayerMeshes.cs:242`；`src/EtgMultiplayerRocketSync.cs:132`

- `R` 房间表现/灯光/音乐：0x74 房间状态与 0xB8 灯光快照；水面/黑房/清房和 RoomMusic 通知已有实现。它们不是所有 AdditionalBraveLight、Pixelator 后处理、震屏或 Boss 专曲的通用同步。 来源：`src/EtgMultiplayerRooms.cs:13`；`src/EtgMultiplayerRoomLighting.cs:19`；`src/EtgMultiplayerRoomLightingWire.cs:8`；`src/EtgMultiplayerRoomDarkness.cs:7`；`src/EtgMultiplayerRoomMusic.cs:93`；`src/EtgMultiplayerRoomPresentation.cs:405`
  已有测试线索（未运行）：`tests/RoomDarknessTests.cs`、`tests/RoomLightingIntegrationTests.cs`。

## 挑战石柱变体：棋盘 Goop 与四阶段主体表现

条目：`challenge-pillars`。路线：Challenge BossStatuesChallengeModifier。

资源绑定：原生 Update 以棋盘交替 TimedAddGoopRect；Goop Definition 与实值来自资源。

继承石柱矩阵但独立取样此修饰。不新增第四套石柱同步；默认 4×4/延时不能当实物配置。

关联：#13、#14、#15、#9。这些是引用关系，不是给 #23/#25 新增阻塞依赖。

### pillars-challenge-chess / 棋盘 Goop 石柱（存活数作为测试输入）

独立测试 ID：`boss-presentation/pillars-challenge-chess`；`planned_not_implemented`。

| 阶段 | 身体动画 | 附属对象 | 粒子/拖尾/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐 |
| --- | --- | --- | --- | --- | --- | --- |
| 入场 N1 | **C/P** `E+B` 实际绑定 Generic/SpecificIntro 后的根精灵、显隐、入场相位 | **A/P** `C+ST` 四体、鬼魂、眼睛和落地子对象 | **A/P** `ST+C` 眼睛、尘土和落地效果 | **A/U** `R` 入场/落地震屏 | **C/P** `B` GenericIntro 的卡片、锁输入、镜头与 HUD；具体绑定待核 | **C/P** `A+R` 通用入场/音乐与动画事件；脚本直发事件另核 |
| 战斗 N2 | **A/P** `E+ST` 四种身份各自运动/动画 | **A/P** `C+ST` 眼睛与攻击/落地子对象 | **A/P** `G+ST` 交替棋盘 Goop + 石柱眼尾，分别观察几何/颜色/生命周期 | **U/U** `R` 本 Boss 的独立灯光/屏幕效果待核 | **C/P** `B` Boss 血条；战斗中特殊缩放/锁镜头另核 | **C/P** `A+R` 动画事件/房间战斗音乐；专属脚本发声不自动覆盖 |
| 转阶段 N3 | **A/P** `E+B+ST` 一个死亡后其余 LevelUpCR，最后进入 Kali | **A/P** `C+ST` 死亡体退休与存活体身份不串 | **A/P** `G+ST` 棋盘轮换与雕像 LevelUp 是不同时间线 | **C/U** `R` 级别切换的震屏/闪光需资源核对 | **A/P** `B` 存活体/共享 Boss 血条更新，不重播完整入场卡 | **C/U** `A+R` LevelUp/落地音效按事件源核对 |
| 死亡 N4 | **A/P** `E+D` 雕像逐体死亡 | **U/U** `D+C` 碎片、死亡替身、附属对象退休待核 | **A/P** `ST+C` 眼睛/拖尾随对应雕像结束 | **U/U** `R` 死亡灯光/震屏/淡出不能套用枪龙 DV | **C/P** `B` Boss 血条退休；死亡专用镜头不由此证明 | **C/U** `A+R` HealthHaver 及脚本死亡音效/音乐；四音频 callsite 并非全局捕获 |
| 退场 N5 | **C/P** `E+D` 实体退休/尸体末态；不是所有原生退场动画已回放 | **A/P** `C+ST` 最后一体及独立 eye/trail 回收 | **C/U** `G` 存活期/清房后的 Goop 残留由真实 Definition 决定 | **U/U** `R` 环境、灯光、后处理复原待核 | **A/P** `B+R` 最后一体死亡才清房/结束血条 | **C/P** `R+A` 清房音乐通知存在；遗留循环/专曲停止待核 |

原生来源按行关联到该行六格；U 格只有检索上下文，不因此变成已确认机制。
- N1：`decompiled/GenericIntroDoer.cs:532`；`decompiled/BossStatuesIntroDoer.cs:1`
- N2：`decompiled/AIAnimator.cs:344`；`decompiled/HealthHaver.cs:385`；`decompiled/BossStatueController.cs:173`；`decompiled/BossStatueController.cs:191`；`decompiled/BossStatuesChallengeModifier.cs:24`；`decompiled/BossStatuesChallengeModifier.cs:31`
- N3：`decompiled/BossStatueController.cs:312`；`decompiled/BossStatuesChallengeModifier.cs:31`
- N4：`decompiled/HealthHaver.cs:817`；`decompiled/HealthHaver.cs:1305`；`decompiled/BossStatueDeathController.cs:1`
- N5：`decompiled/HealthHaver.cs:1305`；`decompiled/BossStatueDeathController.cs:1`；`decompiled/BossStatuesChallengeModifier.cs:31`

### 相关实现

- `A` 编排音频事件：0xBF/0xC0 捕获/可靠投递/播放；仅挂 tk2d ProcessEvents、WarpClipToLocalTime、AIActor.HandleAnimationEvent、AudioAnimatorListener.HandleAnimationEvent 四处。不是全局 PostEvent 钩子，脚本直发和阶段音乐须另核；ACK 不等于实际发声。 来源：`src/EtgMultiplayerAuthoredAudioCapture.cs:75`；`src/EtgMultiplayerAuthoredAudioDelivery.cs:9`；`src/EtgMultiplayerAuthoredAudioPlayback.cs:1`
  已有测试线索（未运行）：`tests/AuthoredAudioCaptureTests.cs`、`tests/AuthoredAudioWorldRouteTests.cs`、`tests/AuthoredAudioPlaybackTests.cs`。

- `B` Boss 状态/集结：0x70/104B 的健康、显隐、颜色、高度、intro phase、Boss 卡/血条及入场镜头；0x75/0x76 集结。根位置属 E。客户端不执行原生 intro 生命周期，不能指望 SpecificIntro 自动补效果。 来源：`src/EtgMultiplayerBosses.cs:13`；`src/EtgMultiplayerBosses.cs:62`；`src/EtgMultiplayerBosses.cs:546`；`src/EtgMultiplayerBosses.cs:573`；`src/EtgMultiplayerBossAssembly.cs:13`；`src/EtgMultiplayerBossAssembly.cs:162`
  已有测试线索（未运行）：`tests/BossBarTests.cs`、`tests/BossIntroMinimapTests.cs`、`tests/BossAssemblyRuntimeTests.cs`、`tests/FourPlayerBossCasesScenario.cs`。

- `C` 白名单 Boss 子精灵：0xAD；BulletKingIntro、四个指定 GUID、DoorMimic、普通 DraGunIntro、HighPriest、TankTreader、Statue 条件白名单。采样子精灵位置/帧/显隐/颜色及有限材质，不是任意粒子/模型/灯光通道。 来源：`src/EtgMultiplayerBossChildren.cs:59`；`src/EtgMultiplayerBossChildren.cs:166`；`src/EtgMultiplayerBossChildren.cs:281`；`src/EtgMultiplayerBossChildren.cs:403`；`src/EtgMultiplayerBossChildrenWire.cs:8`
  已有测试线索（未运行）：`tests/BossChildrenCoverageTests.cs`、`tests/BossChildMaterialTests.cs`、`tests/BossChildrenWireTests.cs`。

- `D` 敌人死亡/手动死亡演出：0x1A/0xA4 终态与手动演出白名单：BulletKing、Blobulord、Helicopter、TankTreader、Bunker、Gunon、Meduzi、DemonWall、GiantPowderSkull、Infinilich。反射调用和 watchdog 不证明每段原生副作用可安全完整回放。 来源：`src/EtgMultiplayerDeathStreamWire.cs:22`；`src/EtgMultiplayerBossDeath.cs:32`；`src/EtgMultiplayerBossDeath.cs:110`
  已有测试线索（未运行）：`tests/BossCoopDeathTests.cs`、`tests/BossPresentationLifetimeTests.cs`。

- `E` 敌人身体/出生/退休：0x10 姿态/影子帧、0x13 出生、0x11 移除及副本武器/手/剪影显隐处理；只证明相关 AIActor 展示通道存在，不包含任意脚本、Unity Animation 骨架或独立 UI。 来源：`src/EtgMultiplayerMod.cs:57`；`src/EtgMultiplayerMod.cs:79`；`src/EtgMultiplayerMod.cs:83`；`src/EtgMultiplayerEnemyVisuals.cs:310`；`src/EtgMultiplayerEnemyVisuals.cs:338`
  已有测试线索（未运行）：`tests/BossRuntimeTests.cs`。

- `G` Goop 权威：0x48/0x49/0x4C-0x4F/0x86 的操作/定义/基线，已有部分实现；特殊来源、着色/接触/清理由 #9 继续验证。 来源：`src/EtgMultiplayerGoopWire.cs:22`

- `R` 房间表现/灯光/音乐：0x74 房间状态与 0xB8 灯光快照；水面/黑房/清房和 RoomMusic 通知已有实现。它们不是所有 AdditionalBraveLight、Pixelator 后处理、震屏或 Boss 专曲的通用同步。 来源：`src/EtgMultiplayerRooms.cs:13`；`src/EtgMultiplayerRoomLighting.cs:19`；`src/EtgMultiplayerRoomLightingWire.cs:8`；`src/EtgMultiplayerRoomDarkness.cs:7`；`src/EtgMultiplayerRoomMusic.cs:93`；`src/EtgMultiplayerRoomPresentation.cs:405`
  已有测试线索（未运行）：`tests/RoomDarknessTests.cs`、`tests/RoomLightingIntegrationTests.cs`。

- `ST` Kill Pillars 身份/眼睛/拖尾：四雕像有合成敌人资源身份；0xB6 眼睛及拖尾专项与 C。不同级别、最后 Kali 形态需分别证明。 来源：`src/EtgMultiplayerEnemyResources.cs:1`；`src/EtgMultiplayerStatueEyeWire.cs:9`；`src/EtgMultiplayerStatueTrailWire.cs:77`；`src/EtgMultiplayerStatueTrail.cs:1`
  已有测试线索（未运行）：`tests/BossStatueIdentityTests.cs`、`tests/StatueTrailRuntimeTests.cs`、`tests/StatueEyeWireTests.cs`。

## 挑战墙魔变体：墙上双狙击手与长瞄准线

条目：`challenge-wallmonger`。路线：Challenge DemonWallChallengeModifier。

资源绑定：Start 创建 SniperGuyGuid 双 actor、长激光并挂到 sniper1/sniper2 节点。

狙击手是独立 AIActor 且有原生无敌/高位设置；不能当静态贴图，也不修改伤害权限来简化测试。

关联：#13、#14、#15、#69。这些是引用关系，不是给 #23/#25 新增阻塞依赖。

### wallmonger-challenge-snipers / 双狙击手墙魔

独立测试 ID：`boss-presentation/wallmonger-challenge-snipers`；`planned_not_implemented`。

| 阶段 | 身体动画 | 附属对象 | 粒子/拖尾/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐 |
| --- | --- | --- | --- | --- | --- | --- |
| 入场 N1 | **C/P** `E+B` 实际绑定 Generic/SpecificIntro 后的根精灵、显隐、入场相位 | **A/U** `E+C+WA` 双狙击手出生并挂到墙节点，作用域与父子位置接线 | **U/U** `C` 独立粒子、拖尾、材质未在此默认项确认 | **U/U** `R` 专属灯光、震屏、后处理未在此默认项确认 | **C/P** `B` GenericIntro 的卡片、锁输入、镜头与 HUD；具体绑定待核 | **C/P** `A+R` 通用入场/音乐与动画事件；脚本直发事件另核 |
| 战斗 N2 | **A/P** `E+B` AIActor 身体动作、姿态、显隐和生命值；不含任意附属驱动 | **A/P** `E+C` 双狙击手跟随墙移动和高位深度 | **A/U** `P+C` 90 距离/7 高度的激光设置是源码值，实际资源/捕获上限另核 | **U/U** `R` 本 Boss 的独立灯光/屏幕效果待核 | **A/U** `B+WA` 战斗锁镜头/推进，非仅入场 B 镜头 | **C/P** `A+R` 动画事件/房间战斗音乐；专属脚本发声不自动覆盖 |
| 转阶段 N3 | **U/U** `E+B` 未确认独立形态转换；攻击内状态切换不自动称多阶段 Boss | **U/U** `C+E` 转阶段附属对象适用性待核 | **U/U** `C` 转阶段特效适用性待核 | **U/U** `R` 转阶段灯光/屏幕效果适用性待核 | **U/U** `B` 转阶段镜头/UI 适用性待核 | **U/U** `A+R` 转阶段音效/音乐适用性待核 |
| 死亡 N4 | **A/P** `D+WA` 死亡墙体动画 | **A/U** `E+WA` 墙死亡和双附属 actor 终态不能互相漏掉 | **A/P** `WA` 眼睛和油的原生死亡流 | **U/U** `R` 死亡灯光/震屏/淡出不能套用枪龙 DV | **A/U** `WA+B` 镜头锁定与限制解除需真实验证 | **C/U** `A+R` HealthHaver 及脚本死亡音效/音乐；四音频 callsite 并非全局捕获 |
| 退场 N5 | **C/P** `E+D` 实体退休/尸体末态；不是所有原生退场动画已回放 | **C/U** `E+WA` 双狙击手/激光回收；保留原版应有末态 | **A/P** `WA` 油/眼睛流结束 | **U/U** `R` 环境、灯光、后处理复原待核 | **A/U** `WA+R` 可行走房间/镜头复原 | **C/P** `R+A` 清房音乐通知存在；遗留循环/专曲停止待核 |

原生来源按行关联到该行六格；U 格只有检索上下文，不因此变成已确认机制。
- N1：`decompiled/GenericIntroDoer.cs:532`；`decompiled/DemonWallChallengeModifier.cs:17`
- N2：`decompiled/AIAnimator.cs:344`；`decompiled/HealthHaver.cs:385`；`decompiled/DemonWallController.cs:30`；`decompiled/DemonWallController.cs:43`；`decompiled/DemonWallChallengeModifier.cs:35`；`decompiled/DemonWallChallengeModifier.cs:56`
- N3：本条尚未确认原生来源；保持 U，不按 N/A 排除。
- N4：`decompiled/HealthHaver.cs:817`；`decompiled/HealthHaver.cs:1305`；`decompiled/DemonWallDeathController.cs:54`；`decompiled/DemonWallChallengeModifier.cs:62`
- N5：`decompiled/HealthHaver.cs:1305`；`decompiled/DemonWallDeathController.cs:54`；`decompiled/DemonWallChallengeModifier.cs:62`

### 相关实现

- `A` 编排音频事件：0xBF/0xC0 捕获/可靠投递/播放；仅挂 tk2d ProcessEvents、WarpClipToLocalTime、AIActor.HandleAnimationEvent、AudioAnimatorListener.HandleAnimationEvent 四处。不是全局 PostEvent 钩子，脚本直发和阶段音乐须另核；ACK 不等于实际发声。 来源：`src/EtgMultiplayerAuthoredAudioCapture.cs:75`；`src/EtgMultiplayerAuthoredAudioDelivery.cs:9`；`src/EtgMultiplayerAuthoredAudioPlayback.cs:1`
  已有测试线索（未运行）：`tests/AuthoredAudioCaptureTests.cs`、`tests/AuthoredAudioWorldRouteTests.cs`、`tests/AuthoredAudioPlaybackTests.cs`。

- `B` Boss 状态/集结：0x70/104B 的健康、显隐、颜色、高度、intro phase、Boss 卡/血条及入场镜头；0x75/0x76 集结。根位置属 E。客户端不执行原生 intro 生命周期，不能指望 SpecificIntro 自动补效果。 来源：`src/EtgMultiplayerBosses.cs:13`；`src/EtgMultiplayerBosses.cs:62`；`src/EtgMultiplayerBosses.cs:546`；`src/EtgMultiplayerBosses.cs:573`；`src/EtgMultiplayerBossAssembly.cs:13`；`src/EtgMultiplayerBossAssembly.cs:162`
  已有测试线索（未运行）：`tests/BossBarTests.cs`、`tests/BossIntroMinimapTests.cs`、`tests/BossAssemblyRuntimeTests.cs`、`tests/FourPlayerBossCasesScenario.cs`。

- `C` 白名单 Boss 子精灵：0xAD；BulletKingIntro、四个指定 GUID、DoorMimic、普通 DraGunIntro、HighPriest、TankTreader、Statue 条件白名单。采样子精灵位置/帧/显隐/颜色及有限材质，不是任意粒子/模型/灯光通道。 来源：`src/EtgMultiplayerBossChildren.cs:59`；`src/EtgMultiplayerBossChildren.cs:166`；`src/EtgMultiplayerBossChildren.cs:281`；`src/EtgMultiplayerBossChildren.cs:403`；`src/EtgMultiplayerBossChildrenWire.cs:8`
  已有测试线索（未运行）：`tests/BossChildrenCoverageTests.cs`、`tests/BossChildMaterialTests.cs`、`tests/BossChildrenWireTests.cs`。

- `D` 敌人死亡/手动死亡演出：0x1A/0xA4 终态与手动演出白名单：BulletKing、Blobulord、Helicopter、TankTreader、Bunker、Gunon、Meduzi、DemonWall、GiantPowderSkull、Infinilich。反射调用和 watchdog 不证明每段原生副作用可安全完整回放。 来源：`src/EtgMultiplayerDeathStreamWire.cs:22`；`src/EtgMultiplayerBossDeath.cs:32`；`src/EtgMultiplayerBossDeath.cs:110`
  已有测试线索（未运行）：`tests/BossCoopDeathTests.cs`、`tests/BossPresentationLifetimeTests.cs`。

- `E` 敌人身体/出生/退休：0x10 姿态/影子帧、0x13 出生、0x11 移除及副本武器/手/剪影显隐处理；只证明相关 AIActor 展示通道存在，不包含任意脚本、Unity Animation 骨架或独立 UI。 来源：`src/EtgMultiplayerMod.cs:57`；`src/EtgMultiplayerMod.cs:79`；`src/EtgMultiplayerMod.cs:83`；`src/EtgMultiplayerEnemyVisuals.cs:310`；`src/EtgMultiplayerEnemyVisuals.cs:338`
  已有测试线索（未运行）：`tests/BossRuntimeTests.cs`。

- `P` 弹幕/光束及既有专项：世界弹体、玩家弹体/网格、SkyRocket 等已有独立通道；具体轨迹与阵列由 #23 及现有实例票追踪。本矩阵只记录 Boss 表现关联，不据弹体存在推导周边演出通过。 来源：`src/EtgMultiplayerProjectiles.cs:548`；`src/EtgMultiplayerProjectiles.cs:1104`；`src/EtgMultiplayerPlayerShots.cs:315`；`src/EtgMultiplayerPlayerMeshes.cs:242`；`src/EtgMultiplayerRocketSync.cs:132`

- `R` 房间表现/灯光/音乐：0x74 房间状态与 0xB8 灯光快照；水面/黑房/清房和 RoomMusic 通知已有实现。它们不是所有 AdditionalBraveLight、Pixelator 后处理、震屏或 Boss 专曲的通用同步。 来源：`src/EtgMultiplayerRooms.cs:13`；`src/EtgMultiplayerRoomLighting.cs:19`；`src/EtgMultiplayerRoomLightingWire.cs:8`；`src/EtgMultiplayerRoomDarkness.cs:7`；`src/EtgMultiplayerRoomMusic.cs:93`；`src/EtgMultiplayerRoomPresentation.cs:405`
  已有测试线索（未运行）：`tests/RoomDarknessTests.cs`、`tests/RoomLightingIntegrationTests.cs`。

- `WA` Wallmonger 死亡/房墙：0xBE 死亡眼睛/油表现及 BossWall 房间配套；不自动覆盖所有镜头锁定或 Challenge 狙击手。 来源：`src/EtgMultiplayerDemonWallDeathWire.cs:11`；`src/EtgMultiplayerDemonWallDeathVisual.cs:1`；`src/EtgMultiplayerBossWall.cs:1`
  已有测试线索（未运行）：`tests/DemonWallDeathVisualTests.cs`、`tests/BossWallTests.cs`。

## 挑战大祭司变体：黑房退出生蜡烛与 Goop 清理

条目：`challenge-high-priest`。路线：Challenge HighPriestChallengeModifier。

资源绑定：修改 Mergo 权重/冷却，监听黑房状态，亮起时 SpawnWave；OnDestroy 清 Goop。

不只改变 Boss 动画速度；场景有真实新 actor 与清理副作用。

关联：#13、#14、#15、#9。这些是引用关系，不是给 #23/#25 新增阻塞依赖。

### high-priest-challenge-candles / 黑房/蜡烛大祭司

独立测试 ID：`boss-presentation/high-priest-challenge-candles`；`planned_not_implemented`。

| 阶段 | 身体动画 | 附属对象 | 粒子/拖尾/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐 |
| --- | --- | --- | --- | --- | --- | --- |
| 入场 N1 | **C/P** `E+B` 实际绑定 Generic/SpecificIntro 后的根精灵、显隐、入场相位 | **A/P** `C` 独立 head/项链子对象 | **U/U** `C` 独立粒子、拖尾、材质未在此默认项确认 | **U/U** `R` 专属灯光、震屏、后处理未在此默认项确认 | **C/P** `B` GenericIntro 的卡片、锁输入、镜头与 HUD；具体绑定待核 | **C/P** `A+R` 通用入场/音乐与动画事件；脚本直发事件另核 |
| 战斗 N2 | **A/P** `E+B` AIActor 身体动作、姿态、显隐和生命值；不含任意附属驱动 | **A/P** `E` CandleGuid 实体及其拥有者/资源绑定 | **U/U** `P+C` 弹体可见不等于非弹体特效完整 | **A/P** `R` Mergo 黑房 | **C/P** `B` Boss 血条；战斗中特殊缩放/锁镜头另核 | **C/P** `A+R` 动画事件/房间战斗音乐；专属脚本发声不自动覆盖 |
| 转阶段 N3 | **A/P** `E+B` 消失/返回属于攻击子状态 | **A/P** `E` 退出黑房时生成蜡烛波，不由 R 亮房包证明出生 | **U/U** `C` 转阶段特效适用性待核 | **A/P** `R` 黑房状态改变与 SpawnWave 的时间关系 | **U/U** `B` 转阶段镜头/UI 适用性待核 | **U/U** `A+R` 转阶段音效/音乐适用性待核 |
| 死亡 N4 | **C/P** `E+D` 普通死亡或手动死亡分支须核对真实控制器 | **U/U** `D+C` 碎片、死亡替身、附属对象退休待核 | **U/U** `D` 独立死亡粒子/材质待核 | **U/U** `R` 死亡灯光/震屏/淡出不能套用枪龙 DV | **C/P** `B` Boss 血条退休；死亡专用镜头不由此证明 | **C/U** `A+R` HealthHaver 及脚本死亡音效/音乐；四音频 callsite 并非全局捕获 |
| 退场 N5 | **C/P** `E+D` 实体退休/尸体末态；不是所有原生退场动画已回放 | **U/U** `C+E` 遗留对象、奖励关联物及其回收待核 | **A/P** `G` OnDestroy 延迟清 Goop，实际范围/来源需验证 | **A/P** `R` 清房后的黑暗复原 | **C/R** `B+R+F` 血条/房间出口有通道；具体退场镜头/UI 生命周期待核 | **C/P** `R+A` 清房音乐通知存在；遗留循环/专曲停止待核 |

原生来源按行关联到该行六格；U 格只有检索上下文，不因此变成已确认机制。
- N1：`decompiled/GenericIntroDoer.cs:532`；`decompiled/HighPriestIntroDoer.cs:44`
- N2：`decompiled/AIAnimator.cs:344`；`decompiled/HealthHaver.cs:385`；`decompiled/HighPriestMergoBehavior.cs:7`；`decompiled/HighPriestChallengeModifier.cs:20`
- N3：`decompiled/HighPriestMergoBehavior.cs:7`；`decompiled/HighPriestChallengeModifier.cs:55`；`decompiled/HighPriestChallengeModifier.cs:68`
- N4：`decompiled/HealthHaver.cs:817`；`decompiled/HealthHaver.cs:1305`
- N5：`decompiled/HealthHaver.cs:1305`；`decompiled/HighPriestMergoBehavior.cs:7`；`decompiled/HighPriestChallengeModifier.cs:63`

### 相关实现

- `A` 编排音频事件：0xBF/0xC0 捕获/可靠投递/播放；仅挂 tk2d ProcessEvents、WarpClipToLocalTime、AIActor.HandleAnimationEvent、AudioAnimatorListener.HandleAnimationEvent 四处。不是全局 PostEvent 钩子，脚本直发和阶段音乐须另核；ACK 不等于实际发声。 来源：`src/EtgMultiplayerAuthoredAudioCapture.cs:75`；`src/EtgMultiplayerAuthoredAudioDelivery.cs:9`；`src/EtgMultiplayerAuthoredAudioPlayback.cs:1`
  已有测试线索（未运行）：`tests/AuthoredAudioCaptureTests.cs`、`tests/AuthoredAudioWorldRouteTests.cs`、`tests/AuthoredAudioPlaybackTests.cs`。

- `B` Boss 状态/集结：0x70/104B 的健康、显隐、颜色、高度、intro phase、Boss 卡/血条及入场镜头；0x75/0x76 集结。根位置属 E。客户端不执行原生 intro 生命周期，不能指望 SpecificIntro 自动补效果。 来源：`src/EtgMultiplayerBosses.cs:13`；`src/EtgMultiplayerBosses.cs:62`；`src/EtgMultiplayerBosses.cs:546`；`src/EtgMultiplayerBosses.cs:573`；`src/EtgMultiplayerBossAssembly.cs:13`；`src/EtgMultiplayerBossAssembly.cs:162`
  已有测试线索（未运行）：`tests/BossBarTests.cs`、`tests/BossIntroMinimapTests.cs`、`tests/BossAssemblyRuntimeTests.cs`、`tests/FourPlayerBossCasesScenario.cs`。

- `C` 白名单 Boss 子精灵：0xAD；BulletKingIntro、四个指定 GUID、DoorMimic、普通 DraGunIntro、HighPriest、TankTreader、Statue 条件白名单。采样子精灵位置/帧/显隐/颜色及有限材质，不是任意粒子/模型/灯光通道。 来源：`src/EtgMultiplayerBossChildren.cs:59`；`src/EtgMultiplayerBossChildren.cs:166`；`src/EtgMultiplayerBossChildren.cs:281`；`src/EtgMultiplayerBossChildren.cs:403`；`src/EtgMultiplayerBossChildrenWire.cs:8`
  已有测试线索（未运行）：`tests/BossChildrenCoverageTests.cs`、`tests/BossChildMaterialTests.cs`、`tests/BossChildrenWireTests.cs`。

- `D` 敌人死亡/手动死亡演出：0x1A/0xA4 终态与手动演出白名单：BulletKing、Blobulord、Helicopter、TankTreader、Bunker、Gunon、Meduzi、DemonWall、GiantPowderSkull、Infinilich。反射调用和 watchdog 不证明每段原生副作用可安全完整回放。 来源：`src/EtgMultiplayerDeathStreamWire.cs:22`；`src/EtgMultiplayerBossDeath.cs:32`；`src/EtgMultiplayerBossDeath.cs:110`
  已有测试线索（未运行）：`tests/BossCoopDeathTests.cs`、`tests/BossPresentationLifetimeTests.cs`。

- `E` 敌人身体/出生/退休：0x10 姿态/影子帧、0x13 出生、0x11 移除及副本武器/手/剪影显隐处理；只证明相关 AIActor 展示通道存在，不包含任意脚本、Unity Animation 骨架或独立 UI。 来源：`src/EtgMultiplayerMod.cs:57`；`src/EtgMultiplayerMod.cs:79`；`src/EtgMultiplayerMod.cs:83`；`src/EtgMultiplayerEnemyVisuals.cs:310`；`src/EtgMultiplayerEnemyVisuals.cs:338`
  已有测试线索（未运行）：`tests/BossRuntimeTests.cs`。

- `F` 路线/出口/团队结算：0x0B/0x0C 换层、出口门禁和团队结算；Past 场景有目的地支持，但 END_TIMES 的 Ark 被替换为团队胜利，不执行原生 Clockhair/Past 流程。路线可描述不代表 Past Boss 演出已支持。 来源：`src/EtgMultiplayerFloors.cs:12`；`src/EtgMultiplayerFloors.cs:49`；`src/EtgMultiplayerFloors.cs:109`；`src/EtgMultiplayerExits.cs:27`；`src/EtgMultiplayerTeamSettlement.cs:31`
  已有测试线索（未运行）：`tests/ArkSettlementTests.cs`、`tests/BossRushFloorTests.cs`、`tests/BossRushVictoryTests.cs`。

- `G` Goop 权威：0x48/0x49/0x4C-0x4F/0x86 的操作/定义/基线，已有部分实现；特殊来源、着色/接触/清理由 #9 继续验证。 来源：`src/EtgMultiplayerGoopWire.cs:22`

- `P` 弹幕/光束及既有专项：世界弹体、玩家弹体/网格、SkyRocket 等已有独立通道；具体轨迹与阵列由 #23 及现有实例票追踪。本矩阵只记录 Boss 表现关联，不据弹体存在推导周边演出通过。 来源：`src/EtgMultiplayerProjectiles.cs:548`；`src/EtgMultiplayerProjectiles.cs:1104`；`src/EtgMultiplayerPlayerShots.cs:315`；`src/EtgMultiplayerPlayerMeshes.cs:242`；`src/EtgMultiplayerRocketSync.cs:132`

- `R` 房间表现/灯光/音乐：0x74 房间状态与 0xB8 灯光快照；水面/黑房/清房和 RoomMusic 通知已有实现。它们不是所有 AdditionalBraveLight、Pixelator 后处理、震屏或 Boss 专曲的通用同步。 来源：`src/EtgMultiplayerRooms.cs:13`；`src/EtgMultiplayerRoomLighting.cs:19`；`src/EtgMultiplayerRoomLightingWire.cs:8`；`src/EtgMultiplayerRoomDarkness.cs:7`；`src/EtgMultiplayerRoomMusic.cs:93`；`src/EtgMultiplayerRoomPresentation.cs:405`
  已有测试线索（未运行）：`tests/RoomDarknessTests.cs`、`tests/RoomLightingIntegrationTests.cs`。

## 挑战枪龙 Rage：本地时标、武器节奏与表现相位

条目：`challenge-dragun`。路线：Challenge DragunRageChallengeModifier。

资源绑定：Update 改 LocalTimeScale，按 Glock 攻击类型选速率；Breath 出生时附加一次地形反弹。

这里只建立 Boss 动画/粒子/音频相位随原生时标的表现验收；弹体反弹轨迹继续既有弹幕主线，不提升 #17。

关联：#13、#14、#15、#23、#28、#64、#65、#66、#67。这些是引用关系，不是给 #23/#25 新增阻塞依赖。

### dragun-challenge-rage / Rage 枪龙（普通/濒死状态作为输入）

独立测试 ID：`boss-presentation/dragun-challenge-rage`；`planned_not_implemented`。

| 阶段 | 身体动画 | 附属对象 | 粒子/拖尾/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐 |
| --- | --- | --- | --- | --- | --- | --- |
| 入场 N1 | **C/P** `E+B` 实际绑定 Generic/SpecificIntro 后的根精灵、显隐、入场相位 | **A/P** `C+DR` 头、双臂、枪和入场子对象 | **A/P** `DR+C` 余烬、烟、火焰入场粒子 | **A/U** `DR+R` 入场灯光/震屏完整链待核 | **C/P** `B` GenericIntro 的卡片、锁输入、镜头与 HUD；具体绑定待核 | **C/P** `A+R` 通用入场/音乐与动画事件；脚本直发事件另核 |
| 战斗 N2 | **A/P** `E+B` LocalTimeScale 随当前攻击变更；源码 1.25/1.5/1.7 不是实物保证 | **A/P** `C` 头部追踪、手臂/枪与 transition dummy | **A/P** `C+P+DR` 身体/武器/特效随原生时标；Breath 弹体另交轨迹票 | **A/U** `R` AdditionalBraveLight spotlight/坑材质强度不是一般房间光照证明 | **A/U** `B+DR` 0.75 战斗镜头及运动限制需分别核对 | **C/U** `A+R` 变速动作事件的时序与循环长度 |
| 转阶段 N3 | **A/P** `E+C` 攻击切换时标与 NearDeath 形态转换分别记录 | **A/P** `C` 头部覆盖位置、手/替身显隐 | **A/P** `C+P` 清弹、心脏阶段材质/动作 | **U/U** `R` 转阶段灯光/屏幕效果适用性待核 | **A/U** `B+DR` 阶段期间相机/输入限制，不能只看健康包 | **C/U** `A+R` 咆哮/转阶段与音乐事件 |
| 死亡 N4 | **A/P** `DV+C` 裂纹、骨骸/死亡替身 | **A/P** `DV+C` 头/手/骨骸和离体碎片 | **A/P** `DV+C` 裂纹纹理、发光色和爆炸 | **A/P** `DV+R` fade/闪光等流式死亡表现 | **A/P** `DV` 死亡镜头/缩放/UI/input 锁流 | **A/U** `A+DV+R` 雷声/爆炸及音乐直发链逐项核对 |
| 退场 N5 | **C/P** `E+D` 修饰拥有者结束后不残留错误动作速率 | **A/P** `DR+DV` 死亡桥/坑边界与骨骸末态 | **A/P** `C+DR` 裂纹资源/坑材质清理 | **A/P** `R+DV` spotlight 销毁与灯光复原 | **A/P** `DV+F` 镜头解锁和通往结局；Ark 原生流程与团队结算区别保留 | **C/P** `R+A` 清房音乐通知存在；遗留循环/专曲停止待核 |

原生来源按行关联到该行六格；U 格只有检索上下文，不因此变成已确认机制。
- N1：`decompiled/GenericIntroDoer.cs:532`；`decompiled/DraGunIntroDoer.cs:68`；`decompiled/DraGunIntroDoer.cs:86`
- N2：`decompiled/AIAnimator.cs:344`；`decompiled/HealthHaver.cs:385`；`decompiled/DraGunController.cs:178`；`decompiled/DraGunController.cs:361`；`decompiled/DraGunController.cs:526`；`decompiled/DragunRageChallengeModifier.cs:30`；`decompiled/DragunRageChallengeModifier.cs:42`
- N3：`decompiled/DraGunController.cs:204`；`decompiled/DraGunController.cs:417`；`decompiled/DragunRageChallengeModifier.cs:42`
- N4：`decompiled/HealthHaver.cs:817`；`decompiled/HealthHaver.cs:1305`；`decompiled/DraGunDeathController.cs:49`；`decompiled/DraGunDeathController.cs:78`
- N5：`decompiled/HealthHaver.cs:1305`；`decompiled/DraGunDeathController.cs:78`；`decompiled/DraGunController.cs:266`；`decompiled/DragunRageChallengeModifier.cs:42`

### 相关实现

- `A` 编排音频事件：0xBF/0xC0 捕获/可靠投递/播放；仅挂 tk2d ProcessEvents、WarpClipToLocalTime、AIActor.HandleAnimationEvent、AudioAnimatorListener.HandleAnimationEvent 四处。不是全局 PostEvent 钩子，脚本直发和阶段音乐须另核；ACK 不等于实际发声。 来源：`src/EtgMultiplayerAuthoredAudioCapture.cs:75`；`src/EtgMultiplayerAuthoredAudioDelivery.cs:9`；`src/EtgMultiplayerAuthoredAudioPlayback.cs:1`
  已有测试线索（未运行）：`tests/AuthoredAudioCaptureTests.cs`、`tests/AuthoredAudioWorldRouteTests.cs`、`tests/AuthoredAudioPlaybackTests.cs`。

- `B` Boss 状态/集结：0x70/104B 的健康、显隐、颜色、高度、intro phase、Boss 卡/血条及入场镜头；0x75/0x76 集结。根位置属 E。客户端不执行原生 intro 生命周期，不能指望 SpecificIntro 自动补效果。 来源：`src/EtgMultiplayerBosses.cs:13`；`src/EtgMultiplayerBosses.cs:62`；`src/EtgMultiplayerBosses.cs:546`；`src/EtgMultiplayerBosses.cs:573`；`src/EtgMultiplayerBossAssembly.cs:13`；`src/EtgMultiplayerBossAssembly.cs:162`
  已有测试线索（未运行）：`tests/BossBarTests.cs`、`tests/BossIntroMinimapTests.cs`、`tests/BossAssemblyRuntimeTests.cs`、`tests/FourPlayerBossCasesScenario.cs`。

- `C` 白名单 Boss 子精灵：0xAD；BulletKingIntro、四个指定 GUID、DoorMimic、普通 DraGunIntro、HighPriest、TankTreader、Statue 条件白名单。采样子精灵位置/帧/显隐/颜色及有限材质，不是任意粒子/模型/灯光通道。 来源：`src/EtgMultiplayerBossChildren.cs:59`；`src/EtgMultiplayerBossChildren.cs:166`；`src/EtgMultiplayerBossChildren.cs:281`；`src/EtgMultiplayerBossChildren.cs:403`；`src/EtgMultiplayerBossChildrenWire.cs:8`
  已有测试线索（未运行）：`tests/BossChildrenCoverageTests.cs`、`tests/BossChildMaterialTests.cs`、`tests/BossChildrenWireTests.cs`。

- `D` 敌人死亡/手动死亡演出：0x1A/0xA4 终态与手动演出白名单：BulletKing、Blobulord、Helicopter、TankTreader、Bunker、Gunon、Meduzi、DemonWall、GiantPowderSkull、Infinilich。反射调用和 watchdog 不证明每段原生副作用可安全完整回放。 来源：`src/EtgMultiplayerDeathStreamWire.cs:22`；`src/EtgMultiplayerBossDeath.cs:32`；`src/EtgMultiplayerBossDeath.cs:110`
  已有测试线索（未运行）：`tests/BossCoopDeathTests.cs`、`tests/BossPresentationLifetimeTests.cs`。

- `DR` 普通枪龙入场/桥：0xBB 原生入场粒子专项、DragunBridge 和 BossWall。Advanced 的独立 intro/death 控制器不自动包含在普通枪龙白名单内。 来源：`src/EtgMultiplayerDragunIntroWire.cs:10`；`src/EtgMultiplayerDragunIntroVisual.cs:1`；`src/EtgMultiplayerDragunBridge.cs:1`
  已有测试线索（未运行）：`tests/DragunIntroSamplerVisualTests.cs`、`tests/DragunBridgeTests.cs`。

- `DV` 普通枪龙流式死亡/镜头：C 的退休流与 0xAF；入口要求 DraGunDeathController + DragunCracktonMap，不能套用 AdvancedDraGunDeathController 或所有 Boss 的死亡镜头。 来源：`src/EtgMultiplayerBossChildren.cs:73`；`src/EtgMultiplayerBossDeathView.cs:1`；`src/EtgMultiplayerBossDeathViewWire.cs:7`
  已有测试线索（未运行）：`tests/BossDeathViewTests.cs`、`tests/BossChildrenRetirementTests.cs`。

- `E` 敌人身体/出生/退休：0x10 姿态/影子帧、0x13 出生、0x11 移除及副本武器/手/剪影显隐处理；只证明相关 AIActor 展示通道存在，不包含任意脚本、Unity Animation 骨架或独立 UI。 来源：`src/EtgMultiplayerMod.cs:57`；`src/EtgMultiplayerMod.cs:79`；`src/EtgMultiplayerMod.cs:83`；`src/EtgMultiplayerEnemyVisuals.cs:310`；`src/EtgMultiplayerEnemyVisuals.cs:338`
  已有测试线索（未运行）：`tests/BossRuntimeTests.cs`。

- `F` 路线/出口/团队结算：0x0B/0x0C 换层、出口门禁和团队结算；Past 场景有目的地支持，但 END_TIMES 的 Ark 被替换为团队胜利，不执行原生 Clockhair/Past 流程。路线可描述不代表 Past Boss 演出已支持。 来源：`src/EtgMultiplayerFloors.cs:12`；`src/EtgMultiplayerFloors.cs:49`；`src/EtgMultiplayerFloors.cs:109`；`src/EtgMultiplayerExits.cs:27`；`src/EtgMultiplayerTeamSettlement.cs:31`
  已有测试线索（未运行）：`tests/ArkSettlementTests.cs`、`tests/BossRushFloorTests.cs`、`tests/BossRushVictoryTests.cs`。

- `P` 弹幕/光束及既有专项：世界弹体、玩家弹体/网格、SkyRocket 等已有独立通道；具体轨迹与阵列由 #23 及现有实例票追踪。本矩阵只记录 Boss 表现关联，不据弹体存在推导周边演出通过。 来源：`src/EtgMultiplayerProjectiles.cs:548`；`src/EtgMultiplayerProjectiles.cs:1104`；`src/EtgMultiplayerPlayerShots.cs:315`；`src/EtgMultiplayerPlayerMeshes.cs:242`；`src/EtgMultiplayerRocketSync.cs:132`

- `R` 房间表现/灯光/音乐：0x74 房间状态与 0xB8 灯光快照；水面/黑房/清房和 RoomMusic 通知已有实现。它们不是所有 AdditionalBraveLight、Pixelator 后处理、震屏或 Boss 专曲的通用同步。 来源：`src/EtgMultiplayerRooms.cs:13`；`src/EtgMultiplayerRoomLighting.cs:19`；`src/EtgMultiplayerRoomLightingWire.cs:8`；`src/EtgMultiplayerRoomDarkness.cs:7`；`src/EtgMultiplayerRoomMusic.cs:93`；`src/EtgMultiplayerRoomPresentation.cs:405`
  已有测试线索（未运行）：`tests/RoomDarknessTests.cs`、`tests/RoomLightingIntegrationTests.cs`。

## Boss Rush/超级 Boss Rush：路线变体与连续演出复原

条目：`boss-rush-route`。路线：BOSSRUSH / SUPERBOSSRUSH。

资源绑定：GameManager.InstantLoadBossRushFloor 与 BossRushRoutes 的 scene/flow/prefab 映射。

路由层矩阵，不虚构一种新 Boss。每房必须引用上述具名 Boss/形态 ID；普通映射5层、超级映射8层不能当房间名单已实物穷举。

关联：#13、#14、#15、#12。这些是引用关系，不是给 #23/#25 新增阻塞依赖。

### boss-rush-normal / 普通 Boss Rush

独立测试 ID：`boss-presentation/boss-rush-normal`；`planned_not_implemented`。

| 阶段 | 身体动画 | 附属对象 | 粒子/拖尾/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐 |
| --- | --- | --- | --- | --- | --- | --- |
| 入场 N1 | **N/N** `未确认专属通道` 路由本身没有身体；逐 Boss 使用其对应入场矩阵 | **C/R** `BR+F` 模式场景/房间资源 | **C/R** `BR` 具体入场特效来自对应 Boss，不继承全通过 | **C/P** `R` 新房间光照基线 | **A/P** `BR+B+F` 模式加载/集结与每房 Boss 入场 | **C/P** `R+A` 每房 Boss 音乐，不把前场循环带入后场 |
| 战斗 N2 | **N/N** `未确认专属通道` 分别测试实际房间 Boss 身体，不存在 Rush 自身身体 | **C/U** `BR+C` 路线上实际 Boss/部件集合待房间表核对 | **C/U** `BR+P` 依实际 Boss/变体矩阵选项取样 | **C/P** `R` 战斗房灯光/屏幕以各 Boss 为准 | **C/P** `B` 各 Boss 的血条/镜头，不共享上场残留 | **C/P** `A+R` 各 Boss 原生音效/音乐 |
| 转阶段 N3 | **N/N** `未确认专属通道` 路线换房不冒充 Boss 换形态 | **A/R** `BR+F` 上一房终态与下一房新实体 | **C/U** `BR+C` 前场离体粒子/拖尾不得污染后场 | **C/P** `R` 上一场暗房/光照释放 | **A/P** `BR+B+F` 镜头/UI/input 锁释放和下一场重新接管 | **A/U** `R+A` 音乐/循环起停与房间变化 |
| 死亡 N4 | **N/N** `未确认专属通道` 路由没有死亡动画；每个 Boss 仍需自己的死亡证据 | **C/P** `D` 各 Boss 原生末态 | **C/P** `D` 不能仅因 Rush 完成就省略死亡特效 | **C/P** `R` 对应 Boss 死亡屏幕效果 | **C/R** `B+F` 本场死亡与全路线终点分开 | **C/P** `A+R` 对应 Boss 的死亡声与清房音乐 |
| 退场 N5 | **N/N** `未确认专属通道` 路由退出无独立 Boss 身体 | **A/R** `BR+F` 正确目的地/模式 nextIndex 与出口 | **C/U** `BR+C` 最后一场遗留特效/拥有者终止 | **C/P** `R` 模式退出光照/后处理复原 | **A/P** `BR+F` 路线终点和团队胜利/返回前厅；不等于全部 Boss 已验 | **C/U** `A+R` 最后 Boss 音乐与前厅音乐切换 |

原生来源按行关联到该行六格；U 格只有检索上下文，不因此变成已确认机制。
- N1：`decompiled/GenericIntroDoer.cs:532`；`decompiled/GameManager.cs:1838`
- N2：`decompiled/AIAnimator.cs:344`；`decompiled/HealthHaver.cs:385`；`decompiled/GameManager.cs:1838`
- N3：`decompiled/GameManager.cs:1838`
- N4：`decompiled/HealthHaver.cs:817`；`decompiled/HealthHaver.cs:1305`；`decompiled/GameManager.cs:1838`
- N5：`decompiled/HealthHaver.cs:1305`；`decompiled/GameManager.cs:1838`

### boss-rush-super / Super Boss Rush

独立测试 ID：`boss-presentation/boss-rush-super`；`planned_not_implemented`。

| 阶段 | 身体动画 | 附属对象 | 粒子/拖尾/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐 |
| --- | --- | --- | --- | --- | --- | --- |
| 入场 N1 | **N/N** `未确认专属通道` 路由本身没有身体；逐 Boss 使用其对应入场矩阵 | **C/R** `BR+F` 模式场景/房间资源 | **C/R** `BR` 具体入场特效来自对应 Boss，不继承全通过 | **C/P** `R` 新房间光照基线 | **A/P** `BR+B+F` 模式加载/集结与每房 Boss 入场 | **C/P** `R+A` 每房 Boss 音乐，不把前场循环带入后场 |
| 战斗 N2 | **N/N** `未确认专属通道` 分别测试实际房间 Boss 身体，不存在 Rush 自身身体 | **C/U** `BR+C` 路线上实际 Boss/部件集合待房间表核对 | **C/U** `BR+P` 依实际 Boss/变体矩阵选项取样 | **C/P** `R` 战斗房灯光/屏幕以各 Boss 为准 | **C/P** `B` 各 Boss 的血条/镜头，不共享上场残留 | **C/P** `A+R` 各 Boss 原生音效/音乐 |
| 转阶段 N3 | **N/N** `未确认专属通道` 路线换房不冒充 Boss 换形态 | **A/R** `BR+F` 上一房终态与下一房新实体 | **C/U** `BR+C` 前场离体粒子/拖尾不得污染后场 | **C/P** `R` 上一场暗房/光照释放 | **A/P** `BR+B+F` 镜头/UI/input 锁释放和下一场重新接管 | **A/U** `R+A` 音乐/循环起停与房间变化 |
| 死亡 N4 | **N/N** `未确认专属通道` 路由没有死亡动画；每个 Boss 仍需自己的死亡证据 | **C/P** `D` 各 Boss 原生末态 | **C/P** `D` 不能仅因 Rush 完成就省略死亡特效 | **C/P** `R` 对应 Boss 死亡屏幕效果 | **C/R** `B+F` 本场死亡与全路线终点分开 | **C/P** `A+R` 对应 Boss 的死亡声与清房音乐 |
| 退场 N5 | **N/N** `未确认专属通道` 路由退出无独立 Boss 身体 | **A/R** `BR+F` 正确目的地/模式 nextIndex 与出口 | **C/U** `BR+C` 最后一场遗留特效/拥有者终止 | **C/P** `R` 模式退出光照/后处理复原 | **A/P** `BR+F` 路线终点和团队胜利/返回前厅；不等于全部 Boss 已验 | **C/U** `A+R` 最后 Boss 音乐与前厅音乐切换 |

原生来源按行关联到该行六格；U 格只有检索上下文，不因此变成已确认机制。
- N1：`decompiled/GenericIntroDoer.cs:532`；`decompiled/GameManager.cs:1838`
- N2：`decompiled/AIAnimator.cs:344`；`decompiled/HealthHaver.cs:385`；`decompiled/GameManager.cs:1838`
- N3：`decompiled/GameManager.cs:1838`
- N4：`decompiled/HealthHaver.cs:817`；`decompiled/HealthHaver.cs:1305`；`decompiled/GameManager.cs:1838`
- N5：`decompiled/HealthHaver.cs:1305`；`decompiled/GameManager.cs:1838`

### 相关实现

- `A` 编排音频事件：0xBF/0xC0 捕获/可靠投递/播放；仅挂 tk2d ProcessEvents、WarpClipToLocalTime、AIActor.HandleAnimationEvent、AudioAnimatorListener.HandleAnimationEvent 四处。不是全局 PostEvent 钩子，脚本直发和阶段音乐须另核；ACK 不等于实际发声。 来源：`src/EtgMultiplayerAuthoredAudioCapture.cs:75`；`src/EtgMultiplayerAuthoredAudioDelivery.cs:9`；`src/EtgMultiplayerAuthoredAudioPlayback.cs:1`
  已有测试线索（未运行）：`tests/AuthoredAudioCaptureTests.cs`、`tests/AuthoredAudioWorldRouteTests.cs`、`tests/AuthoredAudioPlaybackTests.cs`。

- `B` Boss 状态/集结：0x70/104B 的健康、显隐、颜色、高度、intro phase、Boss 卡/血条及入场镜头；0x75/0x76 集结。根位置属 E。客户端不执行原生 intro 生命周期，不能指望 SpecificIntro 自动补效果。 来源：`src/EtgMultiplayerBosses.cs:13`；`src/EtgMultiplayerBosses.cs:62`；`src/EtgMultiplayerBosses.cs:546`；`src/EtgMultiplayerBosses.cs:573`；`src/EtgMultiplayerBossAssembly.cs:13`；`src/EtgMultiplayerBossAssembly.cs:162`
  已有测试线索（未运行）：`tests/BossBarTests.cs`、`tests/BossIntroMinimapTests.cs`、`tests/BossAssemblyRuntimeTests.cs`、`tests/FourPlayerBossCasesScenario.cs`。

- `BR` Boss Rush 路线：普通/超级模式的 scene、flow、prefab 和 nextIndex 映射已存在；房间内 Boss 仍使用各自矩阵。 来源：`src/BossRushRoutes.cs:7`；`src/BossRushRoutes.cs:33`；`src/EtgMultiplayerBossRushFloors.cs:1`
  已有测试线索（未运行）：`tests/BossRushFloorTests.cs`、`tests/BossRushNativeIlTests.cs`。

- `C` 白名单 Boss 子精灵：0xAD；BulletKingIntro、四个指定 GUID、DoorMimic、普通 DraGunIntro、HighPriest、TankTreader、Statue 条件白名单。采样子精灵位置/帧/显隐/颜色及有限材质，不是任意粒子/模型/灯光通道。 来源：`src/EtgMultiplayerBossChildren.cs:59`；`src/EtgMultiplayerBossChildren.cs:166`；`src/EtgMultiplayerBossChildren.cs:281`；`src/EtgMultiplayerBossChildren.cs:403`；`src/EtgMultiplayerBossChildrenWire.cs:8`
  已有测试线索（未运行）：`tests/BossChildrenCoverageTests.cs`、`tests/BossChildMaterialTests.cs`、`tests/BossChildrenWireTests.cs`。

- `D` 敌人死亡/手动死亡演出：0x1A/0xA4 终态与手动演出白名单：BulletKing、Blobulord、Helicopter、TankTreader、Bunker、Gunon、Meduzi、DemonWall、GiantPowderSkull、Infinilich。反射调用和 watchdog 不证明每段原生副作用可安全完整回放。 来源：`src/EtgMultiplayerDeathStreamWire.cs:22`；`src/EtgMultiplayerBossDeath.cs:32`；`src/EtgMultiplayerBossDeath.cs:110`
  已有测试线索（未运行）：`tests/BossCoopDeathTests.cs`、`tests/BossPresentationLifetimeTests.cs`。

- `F` 路线/出口/团队结算：0x0B/0x0C 换层、出口门禁和团队结算；Past 场景有目的地支持，但 END_TIMES 的 Ark 被替换为团队胜利，不执行原生 Clockhair/Past 流程。路线可描述不代表 Past Boss 演出已支持。 来源：`src/EtgMultiplayerFloors.cs:12`；`src/EtgMultiplayerFloors.cs:49`；`src/EtgMultiplayerFloors.cs:109`；`src/EtgMultiplayerExits.cs:27`；`src/EtgMultiplayerTeamSettlement.cs:31`
  已有测试线索（未运行）：`tests/ArkSettlementTests.cs`、`tests/BossRushFloorTests.cs`、`tests/BossRushVictoryTests.cs`。

- `P` 弹幕/光束及既有专项：世界弹体、玩家弹体/网格、SkyRocket 等已有独立通道；具体轨迹与阵列由 #23 及现有实例票追踪。本矩阵只记录 Boss 表现关联，不据弹体存在推导周边演出通过。 来源：`src/EtgMultiplayerProjectiles.cs:548`；`src/EtgMultiplayerProjectiles.cs:1104`；`src/EtgMultiplayerPlayerShots.cs:315`；`src/EtgMultiplayerPlayerMeshes.cs:242`；`src/EtgMultiplayerRocketSync.cs:132`

- `R` 房间表现/灯光/音乐：0x74 房间状态与 0xB8 灯光快照；水面/黑房/清房和 RoomMusic 通知已有实现。它们不是所有 AdditionalBraveLight、Pixelator 后处理、震屏或 Boss 专曲的通用同步。 来源：`src/EtgMultiplayerRooms.cs:13`；`src/EtgMultiplayerRoomLighting.cs:19`；`src/EtgMultiplayerRoomLightingWire.cs:8`；`src/EtgMultiplayerRoomDarkness.cs:7`；`src/EtgMultiplayerRoomMusic.cs:93`；`src/EtgMultiplayerRoomPresentation.cs:405`
  已有测试线索（未运行）：`tests/RoomDarknessTests.cs`、`tests/RoomLightingIntegrationTests.cs`。

## 未确定分母
- 源码 BossManager/BossFloorEntry 指向序列化房间表；本矩阵是具名探索目录，不宣称全游戏资源分母已穷举。
- TowerBoss* 与 BunkerBossDeathController 等代码存在，但未证实属于当前发行版本的可达 Boss 路线，不凭类名新增正式 Boss。
- 房型变种、困难脚本后缀、Challenge 组合和任意强制黑化不是已确认的独立资源变体；实际新增绑定继续补票。

## 历史与清理
- 本轮元数据导出器首次因 PowerShell 方法实参缺少括号而解析失败，未生成结果或调用建票 API；修正后结构/引用检查通过。这是文档工具检查，不是产品测试。
- 建票后独立分页回读 121 张 Issue，其中本批 45 个唯一标记/编号、正文 SHA、标题、open 状态、里程碑3及标签5/6全匹配，均未指派负责人。首个外层检查把 assignees=null 的 PowerShell 数组计成1而误报已指派；直接回读确认 null，过滤 null 后全量复核通过，未修改任何指派。
- 当前 PROJECT_STATUS 保存普通/Abbey/BossRush、Boss 子部件/演出和本机四端历史证据；这些不是本矩阵每格的当前通过证明。
- #13 comment-498/500 保存音频 World 路由离线 90/0 的源绑定接受边界；没有真实听感/Unity/Wwise/Steam/四端/性能验收。
- #14 comment-1501/1505 的 40 张弹幕探索票维持原样，本批不增加 projectile-inventory 的源码用例、原生或完成统计。
- 本轮临时测试输出、运行副本、缓存均未生成：0B -> 0B，无删除。保留本目录探索输入、展开矩阵、身份和 Issue 回读供独立选点；不清理另一会话产物或旧 BLOCKED。
