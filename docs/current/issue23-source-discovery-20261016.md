# #23 源码探索与补票索引（2026-10-16）

用户指定另一个 Codex 会话继续修弹幕同步，本会话仅探索和完善 Issues。
开工及补票基线为 `305fe1748392a20a97bb2ec79a40a34ec6070eb3`，产品仍 g137 / protocol132。
已读取 Gitea 全部36张既有票、相关评论、里程碑、最新提交和 origin/main 当前入口，
并核对原版反编译源码与 Mod 现有通道；没有修改产品/测试、构建、部署或启动游戏。

## 结果与口径

新增 **40张开放票 #37-#76**，每张已回读核验正文、自身编号、里程碑3和
“待验收/证据与范围”标签。其中28张是具名弹体、攻击或模式，12张是具体组件行为
的资源待核线索。后者没有冒充已确认的武器、道具或 Prefab 实例。
每张包含既有20字段、源码路径/行号/SHA256、相关 Mod 通道、唯一条目与测试ID、
原生主路径和压力设计。所有测试均为 `planned_not_implemented`，
原生/性能 `not_run`、`close_eligible=false`。

完整字段和43份源文件身份（35原版、8 Mod）保存在
[机器可读发现清单](issue23-source-discovery-20261016.json)。
清单只登记本轮源码发现；它不是现有
[可执行实例台账](projectile-inventory.json)的新测试结果。
原台账7个源码用例、1个资源专项、原生/压力/完成均0的口径不因本轮增加；
#33已有原生观察待审核的事实不变。新测试ID尚未接入任何 runner。

- #30-#36 的7个实例保持原票，不重复建票；#24-#29的6个自编诊断不算原版实例。
- #9/#13等通道父票不替代具体攻击验收；55个网上分类只作检索提示，不是固定分母。
- 新票不自动成为 #25 当前修复的前置，不恢复 #17，也不改另一会话的文件所有权。
- 本轮不是全游戏穷举，不报告覆盖率；类/脚本存在不证明资源装配、原生失败或通过。

## 玩家与组件待核（12票）

| Issue | 具体源码行为 | 独立测试ID |
| --- | --- | --- |
| [#37](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/37) | BoomerangProjectile：目标队列、回旋返还、眩晕 | `boomerang-return` |
| [#38](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/38) | CerebralBoreProjectile：追踪、附着钻孔、爆炸 | `cerebral-bore-attach` |
| [#39](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/39) | HelixProjectile：正反相位螺旋 | `helix-inverted-phase` |
| [#40](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/40) | InputGuidedProjectile：射手输入制导 | `input-guided-owner-aim` |
| [#41](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/41) | RobotechProjectile：锁定状态与反向弯曲 | `robotech-lock-countercurve` |
| [#42](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/42) | TachyonProjectile：远端出生、反向飞回 | `tachyon-endpoint-reverse` |
| [#43](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/43) | GrenadeProjectile：高度重力与落地弹跳 | `grenade-height-bounce` |
| [#44](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/44) | InstantDamageOneEnemyProjectile：单目标瞬时攻击 | `instant-single-target` |
| [#45](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/45) | InstantlyDamageAllProjectile：整房攻击与附加慢速 | `instant-room-damage` |
| [#46](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/46) | RaidenBeamController：多目标贝塞尔光束 | `raiden-multitarget-beam` |
| [#47](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/47) | BlackHoleDoer：引力、吞弹、后处理 | `black-hole-base-field` |
| [#48](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/48) | ProjectileTrailDamageZone：延时一次接触伤害 | `trail-zone-delayed-hit` |

具体武器ID、Prefab挂载和实际配置尚待绑定。#48的区域生产者也未确认，
不能仅因另有 `ProjectileSpawnedTrailModifier` 就宣称两者存在资源连接。
字段初始化值不当作实际Prefab值；#47限非协同基础黑洞，不自动扩展所有协同。

## 普通敌人（8票）

| Issue | 具体攻击 | 独立测试ID |
| --- | --- | --- |
| [#49](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/49) | LeadMaidenSustain1.SpikeBullet：碰墙停驻、再瞄准 | `leadmaiden-wall-reaim` |
| [#50](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/50) | ShotgrubManAttack1.GrossBullet：延迟散开、死亡六分裂 | `shotgrub-gross-split` |
| [#51](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/51) | ShotgrubManAttack1.GrubBullet：分裂后的横向摆动 | `shotgrub-grub-wiggle` |
| [#52](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/52) | 蓝霰弹人 BlueBasicAttack1：5+4交错波与条件重瞄 | `blue-shotgun-staggered-waves` |
| [#53](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/53) | WizardPurpleHomingShots1.KnightBullet：偏移追踪 | `purple-wizard-knight` |
| [#54](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/54) | WizardPurpleHomingShots1.MageBullet：移动发射器 | `purple-wizard-mage-emitter` |
| [#55](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/55) | WizardPurpleHomingShots1.BardBullet：反弹后恢复转向 | `purple-wizard-bard-bounce` |
| [#56](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/56) | WizardPurpleHomingShots1.RogueBullet：原生瞬移 | `purple-wizard-rogue-teleport` |

紫色枪巫四种角色共享基类但行为不同，分别登记；蓝霰弹人不并入 #36 红霰弹人。
Shotgrub父弹5发角偏移末项是13.5度，不是22.5度；父弹产生子弹与子弹运动分别出结果。

## Boss（17票）

| Issue | 具体攻击或模式 | 独立测试ID |
| --- | --- | --- |
| [#57](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/57) | GatlingGullBigShot1.BigBullet：死亡32发环 | `gatlinggull-bigshot-death-ring` |
| [#58](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/58) | GatlingGullRocketBehavior / SkyRocket：预警与落地 | `gatlinggull-skyrocket` |
| [#59](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/59) | MineFlayerMineSeeking1：飞行地雷转为AIActor | `mineflayer-seeking-mine-convert` |
| [#60](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/60) | TankTreaderAreaDenial1.HugeBullet：驻留发射器 | `tanktreader-area-denial-emitter` |
| [#61](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/61) | ResourcefulRatCheeseWheel1.CheeseWedgeBullet：拼合与撤退 | `rat-cheese-wedge` |
| [#62](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/62) | ResourcefulRatCheeseWheel1.CheeseWheelBullet：中心轮与碎屑 | `rat-cheese-wheel-burst` |
| [#63](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/63) | ResourcefulRatCheeseWheel1：三波四壁拼合模式 | `rat-cheese-wheel-pattern` |
| [#64](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/64) | DraGunNegativeSpace1.WiggleBullet：二维摆动与边界弹 | `dragun-negative-wiggle` |
| [#65](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/65) | DraGunNegativeSpace1：普通难度安全圈弹幕墙 | `dragun-negative-space-pattern` |
| [#66](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/66) | DraGunRocket1.Rocket：死亡125发扇形加12碎片 | `dragun-rocket1-burst` |
| [#67](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/67) | DraGunRocket1.ShrapnelBullet：随机延迟摆动碎片 | `dragun-rocket1-shrapnel` |
| [#68](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/68) | MetalGearRatLaserBullets1.LaserBullet：光束端点生弹 | `metalgearrat-laser-tip-bullet` |
| [#69](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/69) | DemonWallSpew1：并发弹墙与多枪口波次 | `demonwall-spew-pattern` |
| [#70](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/70) | HelicopterLightning1.LightningBullet：递归短命节点 | `helicopter-lightning-nodes` |
| [#71](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/71) | MeduziStoneEyesBehavior：扩张石眼波与朝向判定 | `meduzi-stone-eyes-wave` |
| [#75](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/75) | BossDoorMimicPuke1.PulseBullet：径向呼吸环 | `doormimic-puke-pulse` |
| [#76](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/76) | BossDoorMimicPuke1.SnakeBullet：错峰蛇列与限时追踪 | `doormimic-puke-snake` |

Boss弹体与组合模式分开：例如 #61/#62 不替代 #63，#64 不替代 #65。
这些是源码具名行为记录，实际bank/Prefab和视觉装配仍待核实；
并非17个Boss，也不是所有Boss攻击的完整清单。

## 特殊与环境（3票）

| Issue | 具体攻击 | 独立测试ID |
| --- | --- | --- |
| [#72](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/72) | CircleBurstChallengeModifier：预警后闭合电链环 | `challenge-circle-electric-links` |
| [#73](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/73) | ProjectileTrapController：模块直生机关弹 | `projectile-trap-module-shot` |
| [#74](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/74) | ForgeFlamePipeController：受击激活的火焰接触区 | `forge-flame-pipe-contact` |

## 对同步判断有用的区别

1. **原版跳跃不能强行抹平。** #56的瞬移、#42的远端出生、#41的反向弯曲，
   需要与 #23 的额外网络回拉区分，而不是统一要求轨迹永不跳变或反向。
2. **相似名字不是同一种机制。** #70是递归短命弹节点，不是光束/电链；
   #72才明确装配 `ChainLightningModifier` 并闭环；#68是光束末端生成的普通弹。
3. **不止根精灵在飞。** #54/#60是移动或驻留发射器，#59会转成敌人，
   #44/#45/#71是瞬时/范围状态攻击，#47有独立后处理，#48有独立延时区域寿命。
4. **现有通道不能忽略，也不能当作专项通过。** 玩家已有0x77/0x78回放，
   Beam已有0x79/0x7A网格，SkyRocket已有0x71/0x72/0x73，
   世界弹体已有0x30/0x31和位置历史，环境也有陷阱触发重放。
   世界弹体副本停用多数附加MonoBehaviour是专项需核的边界，不是本轮已复现故障。
5. **主路径以调用为准。** #74已读 `HandleBurst` 主循环是接触伤害与粒子，
   并未调用同类的 `FireBullet()`；外部动画事件是否调用仍待核，不据方法名补造弹种。

具体源码路径、行号和现有Mod证据均在各票及JSON，不提交反编译代码、游戏程序集或资源。
普通/挑战模式、同名第二套攻击、所有Prefab变体与协同均没有被此轮自动覆盖；
以后发现具体新实例再单独补票，不把本索引变成越来越细的当前修复前置清单。

## 核验与收尾

- 元数据校验：40条目、40唯一测试ID、43输入SHA256、66处引用核同；
  与既有36张票的唯一实例标记无冲突。这只是 `PASS_METADATA_ONLY`。
- API逐票创建、回填自身 `issue_id` 后GET回读，40/40正文及开放状态/标签/里程碑一致。
- 不修改 `projectile-inventory.json`、现有源码用例、实现台账或任何产品源码；
  两份 current 入口只补本探索导航，不覆盖另一会话的在审记录。
- 本轮无测试运行副本、临时程序集、缓存或原始日志，清理范围 **0B -> 0B**，
  不执行删除；保留本索引/JSON及导航作为后续选题和源码身份输入。
  另一会话的工作区改动和测试产物不属于本轮清理/提交范围。

主线 [#23](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/23) 与范围
[#14](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/14)记录本批汇总。
本批未关闭任何 Issue，也未改变任何原生通过判断。
