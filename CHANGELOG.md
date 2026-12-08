# Changelog

## [v0.392.6](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.392.6) (2026-12-08)

- **一口气修掉 53 项经多轮排查实锤的联机大大小小毛病，并完成合入后两轮深度复查与热修加固（#2208–#2224，PR #2209–#2225）**：
  - **防卡死与软锁**：老鼠拳击战异常退出全项安全还原镜头、血条/小地图、全队按键与受击状态、音乐和时间流速，绝不黑屏或永久无敌；连续打多个过去关时先确认有可用武器再替换，全枪装完重算协同后再回填弹药，防空手软锁与协同弹容被误砍；重连与枪魂复活彻底清理并门禁旧的小地图传送请求；换层与主客机切换后诅咒（红怪）同步不再卡死或被旧层延迟包污染。
  - **战斗、爆炸特效与翻桌**：特殊爆炸物特效加上安全缓存与逐项异常隔离，不再反复卡顿或被个别异常道具打断房主发包；联机翻桌道具改用作用域安全恢复，不再互相串味或清丢外层触发源；矿车、变身枪、电钻、传送宝箱与熔炉锤同步全面加固；本地开火与换弹特效队列清理更彻底。
  - **音画与体验细节**：远端影子弹丸子节点沿物体父链向上识别，不再漏拦发声；同伴、放逐、老鼠陷阱、挑战神龛、出口、医生描边、材质清理、大厅暂停与重连清理等全链路打磨。
- **兼容性与验证**：协议兼容代保持 **`392`**（`wire=255`，原生网络桥 ABI 5 / `buildId=2026120301`，**与 `v0.392.0`～`v0.392.5` 完全兼容互通**，不兼容 `v0.391.x`）。全量编译 0 错误，全套离线回归与三包校验通过，并已完成双进程真实 `EtG.exe` 引擎内 9/9 专项验证及有窗口双开实机进图联机验证（双端 0 异常）。
## [v0.392.5](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.392.5) (2026-12-07)

- **一口气修掉 2 项严重问题、19 项高风险隐患与 16 项细节问题（共 37 项，#2202 / #2205，PR #2203 + #2204 + #2206 + #2207）**：
  - **补给与切层防带崩**：客机打光弹药后终于能正常叫到应急空投，并加上防刷屏冷却；房主倒地变成观战幽灵后，不再误把全队拖进隐藏层或枪弹地狱。
  - **战斗、武器与水潭同步**：客机主动护盾挡子弹同步更稳并修掉实机挂钩冲突；客机流血效果、奶酪化效果与非超级蓄力反射武器全部生效；冰冻/魅惑小怪物理碰撞同步给客机，Boss 伤害加成对齐原版；水潭结冰精准对齐单格、通电先查格子有效性、客机地面液体到期正常清零不留僵尸格。
  - **机关、宝箱、门锁与诅咒**：倒地观战幽灵不再误踩压力板或吸走地上弹壳与霸权点数；门锁与宝箱撬锁失败回滚彻底对齐（不再一边开一边锁或宝箱永久封印）；客机开镜子宝箱时房主不再白挨 +3 诅咒；老鼠宝箱去重与锁定拟态怪退钥匙理顺；抓手怪放逐客机增加超时兜底。
  - **暂停、界面、音效与单机还原**：退出联机回单机不再永久卡在 0.05 倍慢动作；客机 Boss 入场自动关闭个人暂停与图鉴，所有结算入口正确交还暂停权，倒地/暂停/锁输入时不可从小地图底栏误丢被动道具；修掉 Boss 音乐残留、标题界面双光标、香烟尾帧粒子丢弃、以及奶酪/纸箱/光束/宇宙皮肤材质残留；加固过去线视角、逃生绳超时、Boss/宝箱/饼干复活与方舟重置。
  - **网络与减负**：开火状态转发与 Steam P2P 发包去除不必要内存分配，移出队友或退房时清理旧状态缓存槽位，UDP 读取加异常保护且双通道同时失效明确报断开。
- **兼容性与验证**：协议兼容代保持 **`392`**（`wire=255`，原生网络桥 ABI 5 / `buildId=2026120301`，**与 `v0.392.0`～`v0.392.4` 完全兼容互通**，不兼容 `v0.391.x`）。全量编译 0 错误，核心离线回归与三包校验通过，并已完成隔离无头双端全流程实机战斗验证（双端 0 条 Mod 异常，战斗窗口稳定 60 FPS 且 `gc=0`）。
## [v0.392.4](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.392.4) (2026-12-07)

- **一口气修掉 12 项高风险隐患与 11 项细节问题（#2197 / #2200，PR #2198 + #2199 + #2201）**：
  - **战斗、道具与异常状态**：队友射出的火焰/冰冻/魅惑/眩晕等特效子弹不再误伤队友或漏同步；队友抽香烟自损加冷静值不再连累别人或报错；死神雕塑与英雄祭坛献祭收尾更稳；地牢门锁拒收与镜子交互防重入更可靠。
  - **UI、音效、视角与传送**：全队团灭进入结算面板时自动退出个人暂停；地图传送执行前增加临门安全复检（切层、Boss 开场或禁传瞬间不再强传）；Boss 音乐停播改为只停音乐事件，不再误杀全局与界面音效；进入角色“过去”场景切视角补全判空保护；补齐死亡结算、主被动道具与地面液体边界同步。
  - **网络收发与性能减负**：混合通道非法包拒收优先于空包；5 处退房入口统一“先清本地状态再拆 Steam 会话”；非房主空闲大厅不再接收陌生包写入对端列表；玩家光束/网格、子弹命名、地面液体打包与 HUD 消耗品图标查找改用零分配写法或会话缓存，降低游玩卡顿。
- **兼容性与验证**：协议兼容代保持 **`392`**（`wire=255`，原生网络桥 ABI 5 / `buildId=2026120301`，**与 `v0.392.0` / `v0.392.1` / `v0.392.2` / `v0.392.3` 完全兼容互通**，不兼容 `v0.391.x`）。全量编译 0 错误，核心离线回归与三包校验通过，并已完成隔离无头双端全流程实机战斗验证（双端 0 条 Mod 异常，战斗窗口 `gc=0`）。

## [v0.392.3](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.392.3) (2026-12-07)

- **一口气修掉 15 个联机隐藏 Bug（#2194 / PR #2195 + PR #2196）**：
  - **复用子弹彻底不再穿人穿怪**：画队友子弹前先记住原碰撞开关，还回池子时原样擦干净。
  - **队友火/毒拖尾不再把你的同类武器变“0 伤害哑火”**：队友火径/毒径独立生成，不再污染公用池子。
  - **客机神灯 / 扫射枪 / 俄罗斯方块枪 / 粘性弩引爆现在正常掉血**：补齐这 4 把叠层/粘弹武器的伤害归属记录与切层清理。
  - **水洼通电不再让客机“被空气幽灵电死”**：电系子弹触发水洼通电统一由主机权威计算并同步。
  - **满屏空响弹清屏不再瞬间卡一下，平时开枪更省内存**：同帧多颗子弹移除改为打包发送，玩家开枪检查加缓存减少 GC 卡顿。
  - **异教徒过去三大顽疾一并解决**：平局进加时赛不再下一帧秒判客机出局或无限死循环；穿苹果皮肤通关正常解锁备用初始枪并立即落盘；连玩多局客机不再因旧序号未清零而卡死操作。
  - **空响弹神龛远处放空响弹不再白扣空响弹**：改为同房间内即有效，不再硬卡 5 格贴脸距离。
  - **房主倒地或没进 Boss 房不再白蹭无伤胜者弹与成就**；**宝箱陷阱重放同步重新生效**；**电钻打完/切层断线不再卡响“嗡嗡嗡”循环音效**。
  - **切层读条瞬间热加入不再丢人**，**旧版 Steam P2P 卸载不再残留坏掉的连接句柄**。
- **兼容性与验证**：协议兼容代保持 **`392`**（`wire=255`，原生网络桥 ABI 5 / `buildId=2026120301`，**与 `v0.392.0` / `v0.392.1` / `v0.392.2` 完全兼容互通**，不兼容 `v0.391.x`）。全量编译 0 错误，12 套核心离线回归与三包校验通过，并已完成隔离无头双端第一层同房实机战斗回归（16/16 Hook 挂载、4,202 帧稳态压测、双端第一层同房真实开火 32 发、双端 0 条 Mod 异常）。
## [v0.392.2](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.392.2) (2026-12-07)

- **一口气修复 7 项经过三轮对抗审查实锤的联机核心缺陷（#2191 / PR #2192）**：
  - **客机复用子弹池不再莫名穿墙穿怪**：还回对象池时精准只擦除 Mod 临时叠加的碰撞忽略层位，不再污染后续本地子弹，也不误伤原版穿墙弹。
  - **预备弹被空响弹或清房提前清掉后不再变成“隐形哑弹”**：`BirthGroup` 预备子弹提前销毁回池时自动恢复贴图、碰撞体及被临时禁用的组件状态。
  - **大厅捷径 / Boss Rush 电梯同步包不再被收包闸门静默拦截**：将 `MsgFoyerShortcutSync`（`0xC5`）补齐接入 `IsCompletePacket` 与高位世界包白名单 `TryValidateHighWorldRange`。
  - **中途加入等待下一层的队友不再把整层普通宝箱变成“白吞钥匙的复活箱”**：宝箱复活目标查找明确排除 `LifeReasonMidRunWait` 以及 `deaths <= 0` 或 `revivedDeaths >= deaths` 的玩家。
  - **教徒过去决斗中的远端空响弹现在能正确识别归属**：移除静态方法上的非法 `__instance` 参数，改为在 `HandleSilence` 协程执行期间传递当前实例。
  - **同层复用池化子弹时，剑反 / 反弹不再误判成旧房主子弹拒之门外**：改用 `spawningRemoteProjectileReplica` 作用域计数精确区分房主子弹副本与本地借用子弹。
  - **被房主硬拒绝（版本/内容不匹配）后不再死循环重连，也不会短暂假显示“已连接”**：硬拒绝时立即清理 `manualPeer` 停止重连并保留错误提示，同时收紧 `LinkState.Connected` 的切换门槛。
- **2 项弹丸池清理收尾微修（#2191 / PR #2193）**：
  - 同场景重置时将 `ClearPooledProjectileState()` 调整到 `ClearBirthGroupState()` 之后，确保释放预备弹时恢复记录表尚未被提前清空。
  - 当 `colliders == null || colliders.Count == 0` 时直接返回，移除可能触发空引用异常的无效兜底分支。
- **兼容性与验证**：协议兼容代保持 **`392`**（`wire=255`，原生网络桥 ABI 5 / `buildId=2026120301`，**与 `v0.392.0` / `v0.392.1` 完全兼容互通**，不兼容 `v0.391.x`）。全量编译 0 错误，离线回归与三包校验通过；**本版本实机联机效果待复测**。

## [v0.392.1](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.392.1) (2026-12-06)

- **自绘“全队战绩结算面板”上现在能稳稳看到系统鼠标了（#2190）**：
  - 以前弹出自绘全队结算面板后，游戏原版每帧画准星的代码会继续把系统鼠标隐藏，同时整屏不透明暗紫底色又压在原版像素准星上面，导致既看不到鼠标也看不到准星、只能盲点「解散房间 / 退出房间 / 返回集结前厅」按钮。
  - 现在只要自绘全队战绩结算面板开着，Mod 会接管光标控制：解除无边框窗口锁边（并清掉时空枪阶段可能残留的准星隐藏标记），每帧稳稳保持系统鼠标可见并隐藏原版准星避免重影；回到集结前厅后自动恢复原版准星。
- **兼容性与验证**：协议兼容代保持 **`392`**（`wire=255`，原生网络桥 ABI 5 / `buildId=2026120301`，**与 `v0.392.0` 完全兼容互通**，不兼容 `v0.391.x`）。全量编译 0 错误，离线回归（42/0、7/7、18 项、54/0）与三包校验通过；**本补丁实机联机效果待复测**。

## [v0.392.0](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.392.0) (2026-12-06)

- **断线重连后机器人冷却液又能正常灭火，主动道具也能正常按 G 丢掉了（#2189）**：
  - 以前队友退房重进或断线重连后，客机还留着上一局的身份声明，房主一对比就误把人当“已退役幽灵”把主动道具使用和丢弃权全拦住了；现在退房/重置时会彻底清干净旧账本并保护 0 号位。*(注：原版游戏里机器人自带的“冷却液”本就设为初始持有者不能按 G 丢掉，其它正常可丢的主动道具现已恢复丢弃，冷却液灭火也已恢复正常。)*
- **打 Boss 时中途加入，幽灵不再卡在门口不动，也不会堵死 Boss 奖励（#2189）**：
  - 以前 Boss 战中途热加入的幽灵会待在楼层最开头大门口还动不了，甚至落在 Boss 房中心奖励台位置挡住战利品；现在会放到安全门边且刻意避开奖励中心 5 格以上，点亮所在房间并赋予正常幽灵移动速度可自由飘着观战，打完 Boss 自动复活。
- **中途加入的补偿（钥匙、武器、被动道具）只发给刚进来的那个人（#2189）**：
  - 以前中途加入补发钥匙/装备时可能掉在地上或给老队友也每人多塞一把钥匙；现在全部通过主机直发背包通道点对点发给中途加入的新人自己，不掉地上也不重复领。
- **异教徒过去模式大混战，子弹人也和其他角色一样空手捡枪公平开局（#2189）**：
  - 去掉了异教徒过去（`fs_coop`）里给子弹人/悖论额外发回英雄剑或初始枪的逻辑，全员一视同仁空手进场捡枪干架。
- **异教徒过去里被子弹人砍中，现在能清楚看到队友受击白闪和音效（#2189）**：
  - 修复剑弧方向改回跟准星一致、每次挥砍独立计次不漏判，砍中远端队友时所有队友都能看到白光一闪、持续受击闪烁并听到受击音效。
- **连续打多个“过去”关卡时，改成 ~2 秒自绘短过场（#2189）**：
  - 当还有下一位队友的“过去”要打时，跳过几十秒冗长的原版时空管道制作人员名单，换成约 2 秒的自绘复古黄铜深紫红转场画面，清清楚楚显示刚过关的玩家、下一站与剩余场次。
- **全部游戏结局统一使用自绘“全队战绩结算面板”，展示每人装备图标（#2189）**：
  - 一律拦截原版 Ammonomicon 胜利大书页面并清干净时空管道扭曲与黑屏遮罩，所有胜利结局统一弹出自绘全队结算面板，并在每张玩家卡片底部显示本局带过的武器和主动/被动道具图标。
- **⚠️ 兼容性与验证**：协议兼容代升级为 **`392`**（`wire=255`，原生网络桥 ABI 5 / `buildId=2026120301`，**与 `v0.391.x` 及更早版本不再互通，请全队统一升级至 `v0.392.0`**）。全量编译 0 错误，11 套离线回归与三包校验通过；**本版本真人实机联机效果待复测**。

## [v0.391.2](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.391.2) (2026-12-06)

- **隐藏房捡完钥匙和盾牌，原位置不再留“假影子”（#2188）**：
  - 以前房主用空响弹炸开隐藏房时，如果队友离得太远，隐藏房在队友电脑里还没亮起来；等队友走过去捡完钥匙和护甲后，屋里原先没删干净的本地老道具就会变成一个永远捡不起来的假道具留在地上。现在不管隐藏房当时亮没亮，都会连未激活的旧拷贝一起清掉。
- **队友“方向键”武器打空掉出来的宝箱，开出的东西不再消失（#2188）**：
  - 以前客机把“方向键（Directional Pad）”武器子弹打空后掉出来的宝箱忘了贴“个人专属箱”标签，开箱掉出来的枪/道具一落地就被误当成违规掉落销毁了。现在补上标签后，开出的物品能正常留在地上拾取。
- **房主用电钻钻普通清房给的宝箱，打完怪后不再被关在电钻房回不来（#2188）**：
  - 以前普通房间打完小怪随机送的宝箱没有同步到队友电脑里，客机没法一起进电钻房间；偏偏如果当时恰好有队友路过被算进队列，等房主打完怪要退房时就会一直傻等门外那位队友靠近箱子，导致房主永远被困在电钻房里。现在既把普通清房宝箱同步给了队友，也让退出检查只等真正进了电钻房的队友。
- **兼容性与验证**：协议兼容代保持 **`391`**（`wire=255`，原生网络桥 ABI 5 / `buildId=2026120301`，**与 `v0.391.0` / `v0.391.1` 完全兼容互通**，不兼容 `v0.390.x`）。全量编译 0 错误，离线回归与三包校验通过；本补丁实机联机效果待复测。

## [v0.391.1](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.391.1) (2026-12-06)

- **中途加入武器缺失与切枪卡死修复（#2187）**：
  - 修复客机中途加入刚选完角色离厅切层时，因下一帧 `HandleFrameDelayedEnteredFoyer` 仍触发 `Foyer.ProcessPlayerEnteredFoyer` 导致 `inventory.ForceNoGun` 被重锁为 `true`、手上无武器且拾取地面武器后也无法切换卡死的问题；切层前增加玩家背包初始化等待（`player-init-pending`），并在 `FLOOR-NATIVE-READY` 补充兜底解锁。
  - 将中途加入的楼层追赶补偿武器改为通过可靠拾取结算通道直接发放到加入玩家背包并装备到手（`CommitDirectHostPickup`），不再掉落在地面或复制给主机与其他队友。
- **兼容性与验证**：协议兼容代保持 **`391`**（`wire=255`，原生网络桥 ABI 5 / `buildId=2026120301`，与 `v0.391.0` 完全兼容互通，不兼容 `v0.390.x`）。全量编译 0 错误，离线回归（`test_hybrid_and_midrun_join` 30/0、`test_cultist_past_ffa` 8/0、`test_version_badge` 42/0）通过；本补丁实机联机效果待复测。

## [v0.391.0](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.391.0) (2026-12-06)

- **大厅异教徒（Cultist）选角与生命周期支持（PR #2186 阶段 A）**：
  - 将裂隙大厅异教徒 NPC 改造为普通联机可选角（`CoopCultist = 7`），补齐待机动作、信息板、Y 轴偏移、换角交互、显隐与着色器，并支持中途入房同步及断线重连/房主续局/整局重开恢复。
  - 隔离悖论换异教徒的随机初装（保留祝福模式语义）；处理同大厅退会回调交接与对白取消、离线返新大厅隐藏与换出恢复、苹果皮衣架复位；选异教徒不覆写菜单快速开始默认角色；单人/离线模式拦截原生 `fs_coop` 并正常结束冒险。
- **异教徒过去：原版发枪 + 2–4 人同场混战（PR #2186 阶段 B）**：
  - **统一路由、原版发枪与场地安全**：主客异教徒免过去子弹、全队最多一次 `fs_coop` 排在过去队列末尾，新增 `FloorReady` 本层集结与各端本地到达落盘；子弹人在 `fs_coop` 兜底初始/备用剑（417/813），悖论保留随机品质枪并补回无限初始副武器；`0xFB` 升级为 `aliveMask` 多人掩码，结合场景与坑碰撞体分配安全出生点并拦截场内无关门触发器。
  - **全武器 PvP、死亡隔离、加时重赛与发奖闭环**：打通默认影子枪下直飞弹、剑气、近战、持续光束的多目标排序命中与按施放者过滤的空响弹；隔离五处死亡/倒地/结算路径，同批裁决加有界终局窗口，全灭时仅复位批初最后存活者加时重赛（已阵亡玩家保持观战）；完善开场剧情 → 独立/观战跟随 → 最终对白/片尾交接（房主先倒仍可推完，单句 20 秒房主可接管）；通过 `0xE9` 按固定 `participantId` 定向发永久角色旗与备用服装并立即存盘，退厅前最多等待 3 秒确认。
- **实机验收与兼容性**：同步修复实机验收中发现的 4 项联机缺陷（客机状态包上行、远端对手碰撞边界、最终对白/片尾镜头时序、存档与退厅收口）。协议兼容代升级为 **`391`**（`wire=255`，原生网络桥 ABI 5 / `buildId=2026120301`，**与 `v0.390.x` 不兼容**），全量编译、阶段 A/B 离线回归及**三端真实 `EtG.exe` LAN 实机验收**全部通过（0 错误 0 异常）。
## [v0.390.5](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.390.5) (2026-12-05)

- **Blasphemy（英雄剑）防护闪光与近战消弹联机修复（#2180–#2182 / PR #2185）**：
  - **客机近战消弹不再误杀主机已反射弹丸（#2180）**：客机 `BlankSkipsProjectile` 跳过已反射为友方的远端弹丸副本（`!collidesWithPlayer && collidesWithEnemies`）；主机 `HandleProjectileContact` 收到 `0x32` 接触消弹包时豁免已反射友方弹丸不予退休，并照常回复 `0x33` ACK。
  - **武器帧事件音效不再被回环守卫吞掉（#2181）**：非敌人武器动画帧事件音效（如 Blasphemy 换弹防护闪光音效）在原生播放收尾且回环深度归零后，转发给 `AuthoredAudioObserveGunPost` 捕获并同步给队友。
  - **影子端换弹预输入误挥砍、PhaseSlash 脉冲与空池 VFX 计数修复（#2182）**：影子端 `PhaseReload` 期间屏蔽开火预输入误挥砍；`ShadowShotPulse.Sample` 放行 `PhaseSlash`；空/None 换弹特效池提前返回，不再误增 `gunVfxDropped`。
- **鼠王捕鼠夹重连重放与离线测试修复（#2183–#2184 / PR #2185）**：
  - 主机记录鼠王房生成的捕鼠夹实例，晚加入/重连重放时跳过已失效或已触发（非 `Ready`）的夹具；修复 `test_reflection_pause_retirement_temp.ps1 -EarlyDeath` 重复桩冲突并新增 `tests/test_blasphemy_guard_flash_fixes.ps1`。
- **兼容性与验证**：协议兼容代保持 **`390`**（与 `v0.390.0`～`v0.390.4` 兼容），全量编译、18/18 核心离线回归、Blasphemy 防护闪光（14/14）、H4 武器（63/63）、近战相位（18/18）与反射早死离线回归全部通过（实机联机待验）。
## [v0.390.4](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.390.4) (2026-12-05)

- **修复锁定 NPC / 神龛 / 医生帐篷中断及切房传送残留锁（#2178 / PR #2179）**：
  - **锁定对话不可逆中断收尾**：`TickNpcConversationLocks` 在 NPC 失活（如队友 Boss 集结传送）、FSM 结束或会话重置时彻底释放 `HasPlayerLocked`、`IsTalking`、`TalkingPlayer`/`TalkPartner`、`Minimap`、`Pixelator` 与手动相机，防止本层后续所有 NPC 按 `E` 全部失灵。
  - **神龛与医生帐篷插件托管租约 + `WarpToPoint` 传送前预清理**：在 Boss 集结或跨房 `WarpToPoint` 停用房间前主动中止神龛/医生租约并结束对话，解决 Unity 强杀协程不触发 `finally` 导致 `shrineConversation` / `smash test` 永久锁操作的问题。
  - **同房空闲 `TalkPartner`、孤立 `IsTalking` 与直接重绑定清理**：自动清理 `TalkingState.None` 同房旧绑定、自愈无 `TalkPartner` 的孤立 `IsTalking` 状态，并在温彻斯特等直接写入 `TalkingPlayer` 时断开旧未锁定关联。
- **兼容性与验证**：协议兼容代保持 **`390`**（与 `v0.390.0`～`v0.390.3` 兼容），全量编译、18/18 核心离线回归、`test_npc_conversation_locks`（78/0，18 变异）、`test_npc_talk_admission`（117/0，11 变异）与 `test_npc_coop_fixes` 全部通过（实机联机待验）。

## [v0.390.3](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.390.3) (2026-12-05)

- **左侧掉落/NPC 信息图鉴支持一键开关与改键**：默认按 **`F8`** 一键隐藏或重新显示左侧图鉴（附 1.8 秒非侵入式状态提示，状态持久化至 `UI/DropInfoEnabled` / `UI/DropInfoToggleKey`）；同步在 `F9` 设置面板增加勾选开关、在原生 `ESC → 选项 → 键盘设置` 新增第 5 项联机热键绑定（含冲突检测），并在图鉴底栏提示 `[F8] 隐藏图鉴`。
- **NPC 图鉴接入中文 Wiki 实战要点**：整理 35 位功能 NPC 外加 2 种嚼枪怪共 **37 条** 独立条目，每条精炼为 3~5 行实战要点（触发条件、花费代价、收益与避坑提示）；商店类 NPC 优先按 `BaseShopController.AdditionalShopType` 枚举精确识别，辅以别名最长匹配与父节点回退。
- **兼容性与验证**：协议兼容代保持 **`390`**（与 `v0.390.0`、`v0.390.1`、`v0.390.2` 兼容），已完成全量编译、18/18 核心离线回归门禁与图鉴/键位/NPC Wiki 专项离线测试（实机联机待验）。

## [v0.390.2](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.390.2) (2026-12-05)

- **修复切房后铁匠等非锁定对话 NPC 按 `E` 没反应（#2174 / PR #2175）**：补充 `TalkDoerLite.OnDisable` 非锁定会话释放逻辑，并在 `NpcTalkAdmissionPrefix` 加入 `ReleaseStaleTalkPartner`，当先前互动的非锁定 NPC 已销毁、随房间切出失活或处于 `Passive` 状态时自动自愈让位（同时严格保护活跃锁定对话与正常外部活跃对话），彻底消除切房后对铁匠等 NPC 按 `E` 被静默拦截的问题。
- **准入诊断日志与离线回归验证**：补充 1.0 秒节流的对话准入拒绝/自愈日志及 6 项离线回归测试；兼容代保持 **`390`**（与 `v0.390.0`、`v0.390.1` 兼容），全量编译、18/18 核心离线回归门禁与 NPC 专项/变异回归全部通过（实机联机待验）。

## [v0.390.1](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.390.1) (2026-12-05)

- **Thunderstore / r2modman 原生兼容（PR #2172 / #2171）**：`SteamSocketsBridgeRoot()` 优先读取 `EtgMultiplayerMod.dll` 同级 `etgm_native/` 目录，缺失时回退 `BepInEx/plugins/etgm_native/`，使用 r2modman / Thunderstore Mod Manager 安装后 LAN/UDP 与 Steam Sockets 开箱即用。
- **附带 Thunderstore 标准发行包**：新增 `ouya_1-EtgMultiplayerMod-0.390.1.zip`（含正式 Logo、manifest 与完整插件产物）。兼容代保持 **`390`**（与 `v0.390.0` 兼容）。

## [v0.390.0](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.390.0) (2026-12-05)

- **协议兼容代升级 389 → 390（PR #2170 / #2166）**：新增 `MsgFoyerShortcutSync (0xC5)`，大厅捷径/Boss Rush 入口电梯支持主机与客机双向同步，并保护客机本地存档选项不被污染；与 `v0.389.0` 及更早版本不兼容，全员需同步升级。
- **变形枪（TrickGun）影子同步与射线清理（PR #2167 / #2163）**：修复远端队友切换双形态武器时缺少 `m_moduleData` 引发的崩溃及射线残留。
- **过去场景 `0xF5` 同步风暴治理与解码减负（PR #2168 / #2164）**：为变化发布增加 `0.10s` 最小间隔，`PastSceneWire` 改栈上零拷贝解码，细化卡顿打点并去重缓存日志。
- **Boss Rush 客机首枪保底与 9 基座越界防护（PR #2169 / #2165）**：为每层客机增加个人首枪硬保底与跨槽位软优先分配，修复 `GetNextBossReward` 9 基座越界崩溃。注：本版已完成全量编译、18/18 核心离线回归门禁与专项离线测试，实机待验。

## [v0.389.0](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.389.0) (2026-12-04)

- **协议兼容代升级 388 → 389（PR #2159）**：`CompatibilityRevision` 升至 `389`、`PluginVersion` 升至 `0.389.0`（原生桥仍为 ABI 5 / `buildId=2026120301`），与 `v0.388.x` 及更早版本不兼容，联机全员需同步升级。
- **机制 A — Channel A 主机权威拟态箱清壳（PR #2160）**：基于兼容代 `389` 引入 Channel A（`status 12 + kind 24`）拟态清壳状态机并移除旧 `EtgMultiplayerMimicSources.cs`。
- **机制 B — 延迟奖励账本 `DeferredRewardLedger`（PR #2157）**：统一托管拳击队列化奖励发放与枪王（Gunsling）地面交付状态 `groundDeliveryState`。
- **机制 C — 金币通告预算队列与 38B 滑动水位（PR #2158、#2161）**：先入表后入队、每帧发送预算与 HOL 唤醒，引入 38B 滑动水位窗口与 24-bit 环形序比较，并将残留 `peers.Remove` 统一收口至 `RemovePeerAndRetire`。
- **三人联机审查修复（PR #2147–#2156）**：涵盖附加场景漏扫、矿车/小蛇/底座怪/拟态残影、`dfLabel` 字体与真实 FLOOR 校验、鼠层 LOS 周期卡顿、子弹人过去关 Agunim 挥剑反射及过去关本地导演隔离，以及两轮评审修复（B1–B4/H2/H3/M1/M5 与 R1–R5）。注：本版已完成全量离线编译、18/18 核心门禁与各机制专项离线测试，实机联机待验证。

## [v0.388.9](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.388.9) (2026-12-04)

- **Batch H1–H4 深度审计修复（PR #2125、#2126、#2133、#2134，36 项 P0/P1 + P2 收口）**：
  - **Batch H1**：修复客机遥控地雷卡死道具槽、感应雷/诱饵残影泄漏、Boss 集结等待倒地/热加入软锁、战后跨房复活与无伤追踪零分配修复。
  - **Batch H2**：`CustomChest` 零分配切片校验、主机退席与客机 Steam Sockets 超时自愈、消除 20 秒切层屏障卡死、客机开箱钥匙托管与竞争失败全额退钥匙、环境账本按实际结果落账。
  - **Batch H3**：收敛客机 17 处 Goop/商店偷窃/敌人状态权威、补齐快速重开与 NPC 枪械弱引用回收、修复全部 3 个 `ApplySourcedKnockback` 重载与空响弹反弹敌弹、Clone/Gun Soul/Past 11 项视图状态恢复。
  - **Batch H4**：弹幕/障碍/武器/人物/Boss/陷阱表现零分配与缓冲复用、敌怪终态合并队列、爆炸视觉上限队列与友谊饼干无敌兜底恢复。
- **验证**：离线核心门禁 18/18、跨批专项回归 34/34 全绿；同机双开 1–6 层（至 `tt_bullethell`）实机全通（0 异常，0 `DOOR unresolved=1`）。

## [v0.388.8](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.388.8) (2026-12-03)

- **矿洞油灯、收包帧预算与 Goop 重放收敛（Batch E，PR #2121 / #2120）**：区分实体弹与水/火光束对油灯的触发语义；将远端敌怪副本生成、冷却、Boss 灯、死亡与爆炸表现移出收包热点并控帧预算；Goop 重放设 512 上限、基线安装裁剪与尾部重试。
- **增量 `_Rooms` 场景门锁索引与 Abbey 下水道修复**：修复增量 `_Rooms` 场景内 `InteractableLock` 漏编索引问题，双开实机通过 Oubliette 23 房与 Blobulord（下水道两把门锁双向 0 `unresolved=1`）。
- **第 6 层切层客户端 `MovingPlatform` 清理修复**：修复客户端站在 `MovingPlatform` 上切层（如 `EndTimes_Chamber` → `tt_bullethell`）时残留已销毁平台导致 `HandlePitChecks()` 连续 `NullReferenceException` 的问题。
- **Batch F & G — 1–6 层 Bullet Hell 双开实机通关（PR #2122）**：同机双开 `Castle -> Forge -> EndTimes -> Bullet Hell` 探针全通（双端指纹、布局哈希与 Goop 检查点一致，0 异常，0 `DOOR: unresolved=1`）。

## [v0.388.7](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.388.7) (2026-12-03)

- **无 Boss 普通房空转治理（Batch A，PR #2113 / #2111）**：7 类 Boss/预警轮询补全 `HasLiveBosses` 与候选集早退；修复 `TickStatueTrailHost` 节流 bug；帧级缓存 `CanCreateEnemyDummies()` 与视口；音频所有者改 O(1) 查表并池化发射器。
- **收包卡顿尖峰清零（Batch B，PR #2114 / #2112）**：`0x11`/`0x1A` 死亡视觉与尸块延至 `Update()` 并预热默认 Shader；`0x2C` 合包补全子包耗时与最慢 opcode 统计；`0x01` 零延迟弹壳推迟下一帧生成；`pumpHardStop` 仅计数已确认积压。
- **战斗收发缓冲复用（Batch C，PR #2117 / #2115）**：12 类同步消费消息支持借用复用；复用敌怪快照、玩家位姿、射击批次与网格缓冲并池化主机 `NetworkProjectile`；修复 Boss 终局后旧 `0x16` 唤醒与切回大厅旧房引用滞留。
- **Publicized 第 2 批 Goop & 战斗去反射（Batch D，PR #2118 / #2116）**：`EtgMultiplayerGoopNativeAdapter` 全面直连 Publicized `DeadlyDeadlyGoopManager.m_goopedCells` 及 5 个原生方法（清除 94 处反射/装箱），同步消除敌怪状态/尸体/弹丸拖尾热路径反射。
- **双开 3,120 帧实测（对比 `v0.388.6`）**：主机 `plugin` 总耗时 `-38% ~ -45%`、`combat` `-65% ~ -67%`；客机 `plugin` `-22.7%`、`net` `-53.6%`，`FRAME-STATS` p99 `19.45ms → 18.16ms`（`gc=0`）。

## [v0.388.6](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.388.6) (2026-12-02)

- **接入社区 Publicized `Assembly-CSharp.dll` 与 `IgnoresAccessChecksTo`（PR #2110 / #2109）**：编译期优先使用去私有化程序集（缺失时通过 `Mono.Cecil` 自动生成兜底），六大核心热点模块（队友影子、美杜莎弹幕弧线、锻造锤与挑战房机关、Boss 房集结、过去关演出、全图机关与交互对象）全面去反射（`reflect_ops=0`）。
- **双开 3,120 帧实测（对比 `v0.388.5`）**：主机 Mod 堆分配 `9.0–9.9 → 8.5–9.4 KB/帧`，客机 `7.1–7.5 → 6.6–6.8 KB/帧`，主机 `FRAME-STATS` p95 `19.46 → 17.19–17.21 ms`。

## [v0.388.5](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.388.5) (2026-12-02)

- **解决 1.5 层下水道卡顿与空扫/发包风暴（PR #2107 / #2105）**：砍掉无液体时的 Goop 空操作风暴，7 类环境机关与热路径全面加缓存与失配冷却，整层墙上火把/杂物限流广播。
- **19 项红队稳定性、软锁与原生桥修复（PR #2108 / #2106）**：拆分共用 Harmony `__state` 解决客机子弹吞冰/毒/火/退化效果；消灭 5 类联机软锁卡死；补齐防刷漏与战斗准确性；原生网络桥升级至 **ABI 5 (`buildId=2026120301`)**（从 `v0.388.4` 及更早版本升级务必同步更新 `etgm_native/`）。

## [v0.388.4](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.388.4) (2026-12-02)

- **修复战利品袋等个人掉钱重复发给队友的刷钱漏洞（PR #2104 / #2103）**：新增 `0x1C` 个人返还协议（`MsgCoinPersonalCredit`），个人钱包掉落币无论谁捡都严格退回原掉钱玩家，遵守 6 秒落地与闪烁规则。
- **同机双开测试窗口识别修复**：优先锁定 `UnityWndClass` 游戏主窗。

## v0.388.3 (2026-12-02)

- **弹幕海与特效减卡（PR #2093 / #2094）**：敌弹海高密自适应降频（压测带宽与记录数降 50%）、热路径与刚体列表零分配、我方子弹分段重锚泛化；残影上限与 `0x67`/`0x3D` 合并限流（风暴压测减少 83%–85% 冗余包），爆炸音效/敌人表现对象池化，激光网格缓冲复用。
- **主线程与楼层卡顿优化（PR #2098 / #2095）**：稳定后跳过全层布局哈希重算（0 B 分配）；隐藏层机关按层扫描与按需补充（主机 `tail` 帧耗降 89%）；静止队友代理免每帧物理重算；修复掉坑/翻图鉴误重置客机楼层就绪；文件日志改缓冲批写并去重（刷盘 50,001 → 50 次）。
- **传输收发与空闲广播减负（PR #2100 / #2096）**：收包复用池改分级分桶（预热后 0 B 分配）、世界包原位零拷贝校验；Steam 大厅鉴权缓存（查询 3,600 → 51 次）；无人持有超热表/血围巾/反射武器或无增援特效时空闲包降幅 97%–100%。
- **场景/陷阱/Boss 与长局音频优化（PR #2102 / #2097）**：过去场景低变化帧瘦身 97%（22.58 MB → 0.68 MB）；陷阱查表加缓存与失配冷却（1,941 ms → 39 ms，0 B）；无 Boss 早退、`0xAD` 子部件去重（348 MB → 4.98 MB）及音频重复 ACK 抑制。
- **双开实测（同机同种子首层战斗 3,120 帧，`exceptions=0`）**：Mod 每帧堆分配主机 -41%（19.17 → 11.28 KB/帧）、客机 -56%（18.86 → 8.27 KB/帧）。

Full release packages, upgrade zips, and plain-language (ELI5) release notes are available on [GitHub Releases](https://github.com/ouya-1/etg-multiplayer-mod/releases).

## [v0.388.2](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.388.2) (2026-12-01)

- **Packages**: `EtG-Multiplayer-v0.388.2-full-20261202.zip`, `EtG-Multiplayer-v0.388.2.zip`
- **Release Page**: [v0.388.2](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.388.2)

## [v0.388.1 — 修复混联进1层与局域网大厅显示 + 完整中英文本地化](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.388.1) (2026-12-01)

- **Packages**: `EtG-Multiplayer-v0.388.1-full-20261201.zip`, `EtG-Multiplayer-v0.388.1.zip`
- **Release Page**: [v0.388.1](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.388.1)

## [v0.388.0](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.388.0) (2026-12-01)

- **Packages**: `EtG-Multiplayer-v0.388.0-full-20261201.zip`, `EtG-Multiplayer-v0.388.0.zip`
- **Release Page**: [v0.388.0](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.388.0)

## [v0.386.5](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.386.5) (2026-11-30)

- **Packages**: `EtG-Multiplayer-v0.386.5-full-20261130.zip`, `EtG-Multiplayer-v0.386.5.zip`
- **Release Page**: [v0.386.5](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.386.5)

## [v0.386.4 — 25 项联机体验与稳定性大修复（老鼠 Boss、幼龙、金币、宝箱怪、橘子图鉴与断线重连）](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.386.4) (2026-11-29)

- **Packages**: `EtG-Multiplayer-v0.386.4-full-20261129.zip`, `EtG-Multiplayer-v0.386.4.zip`
- **Release Page**: [v0.386.4](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.386.4)

## [v0.386.3（开箱严格同品级 + 老鼠宝箱4件套原样发放）](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.386.3) (2026-11-29)

- **Packages**: `EtG-Multiplayer-v0.386.3-full-20261129.zip`, `EtG-Multiplayer-v0.386.3.zip`
- **Release Page**: [v0.386.3](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.386.3)

## [v0.386.2 — 修复魔掌抓人房间卡死与子弹地狱切图报错](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.386.2) (2026-11-29)

- **Packages**: `EtG-Multiplayer-v0.386.2-full-20261129.zip`, `EtG-Multiplayer-v0.386.2.zip`
- **Release Page**: [v0.386.2](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.386.2)

## [v0.386.1 — 房门钥匙锁同步修复、跟班换层零报错 & 液体矿车流畅大升级（2026-11-29）](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.386.1) (2026-11-29)

- **Packages**: `EtG-Multiplayer-v0.386.1-full-20261129.zip`, `EtG-Multiplayer-v0.386.1.zip`
- **Release Page**: [v0.386.1](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.386.1)

## [v0.386.0 — 怪物弹幕极致丝滑 & 帧末合包帧率暴涨（2026-11-28）](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.386.0) (2026-11-28)

- **Packages**: `EtG-Multiplayer-v0.386.0-full-20261128.zip`, `EtG-Multiplayer-v0.386.0.zip`
- **Release Page**: [v0.386.0](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.386.0)

## [v0.385.0 — 通用翻译插座全拼齐 & 手感流畅大升级（2026-11-28）](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.385.0) (2026-11-28)

- **Packages**: `EtG-Multiplayer-v0.385.0-full-20261128.zip`, `EtG-Multiplayer-v0.385.0.zip`
- **Release Page**: [v0.385.0](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.385.0)

## [v0.383.0 测试版 — 2026-11-27](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.383.0) (2026-11-27)

- **Packages**: `EtG-Multiplayer-v0.383.0-full-20261127.zip`, `EtG-Multiplayer-v0.383.0.zip`
- **Release Page**: [v0.383.0](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.383.0)

## [v0.378.0 — 2026-11-26 道具/Boss 表现与溶解态累计修复测试版](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.378.0) (2026-11-26)

- **Packages**: `EtG-Multiplayer-v0.378.0-full-20261126.zip`, `EtG-Multiplayer-v0.378.0.zip`
- **Release Page**: [v0.378.0](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.378.0)

## [v0.348.0 — 2026-11-24 敌人权威与动画/传输测试版](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.348.0) (2026-11-24)

- **Packages**: `EtG-Multiplayer-v0.348.0-full-20261124.zip`, `EtG-Multiplayer-v0.348.0.zip`
- **Release Page**: [v0.348.0](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.348.0)

## [v0.336.0 — 2026-11-23 敌人同步与累计修复测试版](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.336.0) (2026-11-23)

- **Packages**: `EtG-Multiplayer-v0.336.0-full-20261123.zip`, `EtG-Multiplayer-v0.336.0.zip`
- **Release Page**: [v0.336.0](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.336.0)

## [v0.335.0 — 2026-11-22 联机流程与玩家反馈测试版](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.335.0) (2026-11-21)

- **Packages**: `EtG-Multiplayer-v0.335.0-full-20261122.zip`, `EtG-Multiplayer-v0.335.0.zip`
- **Release Page**: [v0.335.0](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.335.0)

## [v0.330.0 — 2026-11-21 近战修复测试版（ELI5）](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.330.0) (2026-11-20)

- **Packages**: `EtG-Multiplayer-v0.330.0-full-20261121.zip`, `EtG-Multiplayer-v0.330.0.zip`
- **Release Page**: [v0.330.0](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.330.0)

## [v0.325.0 — Steam性能与鼠层/菜单累计修复测试版](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.325.0) (2026-11-20)

- **Packages**: `EtG-Multiplayer-v0.325.0-full-20261120.zip`, `EtG-Multiplayer-v0.325.0.zip`
- **Release Page**: [v0.325.0](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.325.0)

## [v0.321.0 测试版：敌怪动画与 Boss 表现累计修复](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.321.0) (2026-11-18)

- **Packages**: `EtG-Multiplayer-v0.321.0-full-20261119.zip`, `EtG-Multiplayer-v0.321.0.zip`
- **Release Page**: [v0.321.0](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.321.0)

## [v0.317.0 — 2026-11-17 测试版](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.317.0) (2026-11-17)

- **Packages**: `EtG-Multiplayer-v0.317.0-full-20261117.zip`, `EtG-Multiplayer-v0.317.0.zip`
- **Release Page**: [v0.317.0](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.317.0)

## [v0.315.0 — 2026-11-16](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.315.0) (2026-11-16)

- **Packages**: `EtG-Multiplayer-v0.315.0-full-20261116.zip`, `EtG-Multiplayer-v0.315.0.zip`
- **Release Page**: [v0.315.0](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.315.0)

## [v0.284.0 — 团队七叶草、权威宝箱与销售同步](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.284.0) (2026-11-14)

- **Packages**: `EtG-Multiplayer-v0.284.0-full-20261115.zip`, `EtG-Multiplayer-v0.284.0.zip`
- **Release Page**: [v0.284.0](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.284.0)

## [v0.271.0 测试版 — 2026-11-13（累计修复与 full.zip）](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.271.0) (2026-11-13)

- **Packages**: `EtG-Multiplayer-v0.271.0.zip`, `full.zip`
- **Release Page**: [v0.271.0](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.271.0)

## [v0.151.0 测试版 — 2026-11-01（双包与累计清单已补齐）](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.151.0) (2026-11-01)

- **Packages**: `EtG-Multiplayer-v0.151.0-20261101.zip`, `EtG-Multiplayer-v0.151.0-full.zip`, `EtG-Multiplayer-v0.151.0-test-20261101.zip`
- **Release Page**: [v0.151.0](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.151.0)

## [v0.143.1 — 2026-10-28](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.143.1) (2026-10-27)

- **Packages**: `EtG-Multiplayer-v0.143.1-20261028-020223.zip`, `EtG-Multiplayer-v0.143.1-20261028-020223.zip.sha256`, `EtG-Multiplayer-v0.143.1-full.zip`, `EtG-Multiplayer-v0.143.1-full.zip.sha256`
- **Release Page**: [v0.143.1](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.143.1)

## [v0.138.3 — 2026-10-22](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.138.3) (2026-10-22)

- **Packages**: `EtG-Multiplayer-v0.138.3-20261022-184855.zip`, `EtG-Multiplayer-v0.138.3-20261022-184855.zip.sha256`, `EtG-Multiplayer-v0.138.3-full.zip`, `EtG-Multiplayer-v0.138.3-full.zip.sha256`
- **Release Page**: [v0.138.3](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.138.3)

## [v0.138.2 — 2026-10-22](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.138.2) (2026-10-22)

- **Packages**: `EtG-Multiplayer-v0.138.2-20261022-174254.zip`, `EtG-Multiplayer-v0.138.2-20261022-174254.zip.sha256`, `EtG-Multiplayer-v0.138.2-full.zip`, `EtG-Multiplayer-v0.138.2-full.zip.sha256`
- **Release Page**: [v0.138.2](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.138.2)

## [v0.138.1 — 2026-10-22](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.138.1) (2026-10-22)

- **Packages**: `EtG-Multiplayer-v0.138.1-20261022-125140.zip`, `EtG-Multiplayer-v0.138.1-20261022-125140.zip.sha256`, `EtG-Multiplayer-v0.138.1-full.zip`, `EtG-Multiplayer-v0.138.1-full.zip.sha256`
- **Release Page**: [v0.138.1](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.138.1)

## [V47 测试版：0.9.6 / protocol 131](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.9.6-p131-v47) (2026-10-11)

- **Packages**: `EtG-Multiplayer-v0.9.6-p131-V47-20261011-210731-268.zip`, `EtG-Multiplayer-v0.9.6-p131-V47-20261011-210731-268.zip.sha256`
- **Release Page**: [v0.9.6-p131-v47](https://github.com/ouya-1/etg-multiplayer-mod/releases/tag/v0.9.6-p131-v47)

