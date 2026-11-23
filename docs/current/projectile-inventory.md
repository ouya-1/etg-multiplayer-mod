# 弹幕实例盘点与覆盖口径

主线：[#23](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/23)。
当前机器可读台账：[projectile-inventory.json](projectile-inventory.json)。
用户给出的55项是待调查分类，不是原版Prefab清单，也不是55个Issue的固定分母。
代理选择、结算和文件所有权以 [AGENTS.md](../../AGENTS.md) 及两份 current 入口为准，
不沿用旧“只用dsh”排期。
#17低优先级、暂缓，不自动恢复。

## 2026-10-16 独立探索补票

源码探索另补40张开放票 #37-#76：28个具名弹体/攻击/模式，12个具体组件的资源待核线索。
见[发现索引与逐票链接](issue23-source-discovery-20261016.md)及
[源码身份与测试设计](issue23-source-discovery-20261016.json)。
这些条目尚未实现可执行用例，未并入本页 `projectile-inventory.json` 的7个源码用例；
不增加资源、原生、压力或完成数，不把网上分类或人工核读当测试通过。
本会话未改产品/测试、未运行游戏，不改变 #25 当前主线或 #17 暂缓状态。

## 已登记实例

g193新增`teammate-straight`真实玩家枪弹入口，zcode已交付、独立核验并结算退出。
g194默认线程停在进层加载，无有效队友样本；g195仅改single/Motion，
A/B实际发弹6/5发，对端记录全部对应ID且均排空，但B一个回合未产弹，整轮仍FAIL_NATIVE。
B有效轨迹2135行，含5本地/6队友ID；A缓冲未导出。
B队友476位置未见反向步进、131组收包前后实际位置改写0，
只是普通枪弹局部诊断，不是默认性能、双向几何或任何下表原版具名实例通过。
两轮均已即时清理并核验，详细身份/原始失败见
[g193至g195记录](issue23-projectile-motion-20261015.md#g193g194队友入口已接入首次原生停在加载)。
原版7个源码用例及资源/原生/压力/完成计数不变，不把新通用用例并入这些分母。

g192已用同g179/default/Motion、512乘5波、15秒及既有确定性场地补圆环轨迹。
双端各100000行但仅前24状态、row-limit截断，A/B确认69/23个ID；
抽样反向步进0/0、偏大步进0/23，未称完整阵列或不卡顿通过。
原始phase2 p99=42.5473/23.6189ms、max159.3773/76.7069ms，超过50ms为6/2帧。
双端退出，native73929519到54903124B、163删除/94保留逐项核同，
清理后新增4080B分析结果；正式5文件不变，Analytics差异与恢复备份保留。
详见[g192记录](issue23-projectile-motion-20261015.md#g192同场地默认线程圆环轨迹)。
仍是通用自编圆环，不增加下表原版实例的通过计数；主线下一步补队友弹幕实机样本。

#25通用圆环的g180已实机证实普通客机对象池复用：采样中19个对象ID跨网络ID复用，
但2560目标仍有342发未创建，创建p99约3743.69ms且仍有长帧。
这是共享产品能力的进展，不是下面任一原版具名实例的验收；
不增加7个源码用例的资源、原生、压力或完成数。
当前候选`327D4EED...F8C5AC42`未永久部署，详见
[g177至g180记录](issue23-projectile-motion-20261015.md#g177至g180池化主路径已接通)。

g190已接通#25显式FixtureArena，g191同g179/default/Performance在实际T00ARENA33
完成512乘5波及四次重叠；原始phase2为900/902帧、15.0486114/15.0482658秒，
峰1536/1262、最近秩p99=40.8897/23.6206ms，仍6/1帧超过50ms。
客机2559/2560目标创建、收包至创建p99=133.05ms，不是全几何或不卡顿通过。
双端退出，native22521437到3493694B、163删除/90保留已核；
详见[g190/g191记录](issue23-projectile-motion-20261015.md#g190g191确定性场地接线与默认性能样本)。
这是通用自编圆环的默认性能样本，不冒充下表原版实例，所有通过计数不变。

| Issue | 唯一ID | 独立行为 | 记录类型 | g65源码检查 |
| --- | --- | --- | --- | --- |
| [#30](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/30) | PRJ-BOSS-BULLETKING-HOMING-RING | Bullet King / HomingRing1 / SmokeBullet | 弹体 | 22/0 |
| [#31](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/31) | PATTERN-BOSS-BULLETKING-HOMING-RING | Bullet King / HomingRing1 | 攻击模式 | 20/0 |
| [#32](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/32) | PATTERN-BOSS-BULLETKING-CRAZY-SPIN | Bullet King / CrazySpin1，普通难度 | 攻击模式 | 22/0 |
| [#33](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/33) | PRJ-BOSS-BASHELLISK-SIDE-WAVE | Bashellisk / SideWave1 / WaveBullet | 弹体 | 26/0 |
| [#34](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/34) | PRJ-ENEMY-CHANCEBULON-RING | Chancebulon / bouncingRing | 弹体 | 27/0 |
| [#35](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/35) | PRJ-ENEMY-CHANCEBULON-MOUTH | Chancebulon / bouncingMouth | 弹体 | 23/0 |
| [#36](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/36) | PRJ-ENEMY-RED-SHOTGUN-SPREAD | RedBasicAttack1 / 散射发射 | 发射行为 | 15/0 |

每项有独立的 `tests/projectile-instances/*.json`，绑定唯一ID、Issue、源码身份、
原生验收条件和压力验收条件。通用独立入口执行源码身份与语法检查；
#33原生驱动已实际发出两发原版WaveBullet，源端观察成立，客机几何与压力待审核。
#36已接独立原生入口，g188已找到原版选择器但观测到0/5目标弹，尚无有效五发测量；
其余五项原生驱动尚未接入，不能把用例定义或源码参数存在写成原生行为通过。
g65结果路径、SHA256及实际检查数绑定在各实例的 `source_result`，Gitea评论1094至1100。
检查时的台账输入与后来补结果后的台账身份不同；旧结果不改写。

## #36原生入口与当前边界

独立入口`tests/test_red_shotgun_spread_native.ps1`已接入真实runner、场地准入及原版
RedBasicAttack1五发驱动，支持legacy单波和script-overlap多波输入。
g170修正A发弹/B观察/真实完成交换；g172曾漏传ProjectileCount，未启动游戏。
g173补配置发数初始化；g175仅修复该真实初始化的回归，主协调独立options60/0。

g185的选择器查找失败保留；g186/g187已补普通红霰弹name/GUID、
顶层ShootGunBehavior及默认Bullet检查，主协调19检查/6用例/1对照/0失败、
options60/0，工作者已结算释放并确认退出。
最新g188同g179、default/Motion、legacy单波实际找到原版选择器并生成actor/bank，
但目标弹观测0/5、B无副本、完成交换失败；请求15秒不等于有效观察15秒。
FAIL_NATIVE/childExit1，双端已退出；native21934815到2936166B，
160删除/94保留逐项核同，正式5文件不变，Analytics差异与恢复备份保留。
先放下发射入口下一层，不再追加选择器/嵌套矩阵。
详见[g186至g189记录](issue23-projectile-motion-20261015.md#g186至g189正常选择器结算与默认性能加载失败)。
资源、原生、压力及完成计数不变，机器台账仍不将失败启动计为通过。

#25通用圆环g189默认Performance也已尝试，但在加载阶段FRAME_HEARTBEAT_STALLED，
没有phase2、负载或帧耗时样本，不计本页任一原版实例通过。已即时清理并保留
当前g179身份、加载日志及小型dump，不原样重跑。
后续g190/g191通过既有确定性场地取得默认性能样本，见上节；
不把它称为自然层加载修复，也不再把加载内部调查当本页的前置。

g174源绑定g137，单波/Motion/single/15秒，runner确实接到Count=5。
A在`WAIT native floor 1`后FRAME_HEARTBEAT_STALLED，两端退出，未到实例测量。
故资源装配、原生五发几何、命中/消失及本弹压力仍未通过，机器可读台账的资源/
原生/压力/完成数不增加。详细身份、失败及清理见
[本轮原生记录](issue23-projectile-motion-20261015.md#g170至g175真实重叠与c1内容已取得36尚未进入测量)。
本轮只修入口和测试，不修改正式角色、伤害、碰撞或产品；五波25发也不是大量压力验收。

## #33资源核实

g101 OMP报告由主审独立复核；g102为#33绑定独立
`tests/projectile-instances/test_bashellisk_side_wave_resources.py`。
只读取三份精确SHA256/字节绑定的原版资源，不导出或提交资源/反编译代码：

- Bashellisk的bigBullet实际PPtr指向`10x10_enemy_projectile_dark`。
- Prefab基础damage0.5/speed7/range1000/force10；弹库保存speed9/range100，
  但`OverrideProjectile=0`，不能把保存值当生效覆盖，脚本发射速度9另算。
- 根Projectile/SpeculativeRigidbody，唯一Sprite子物体，EnemyProjectile_Collection[433]、
  `10x10_projectile_dark_001`、material4及碰撞配置已解析。
- 只确认BashelliskShootBehavior到BashelliskSideWave1这一攻击配置，
  不外推同数组其余攻击、运行时Owner/Shooter、实际伤害或派生VFX。

正常exit0/PASS_RESOURCE_ONLY，缺game-root负控exit1且stdout为空；实际跨资源指针、
已加载文件范围、解析前后身份均核验。测试SHA256为
`D92BC1A92D90BE5C467CD752FE548459410ED96248BD080DEAC6CB911BBCEBEC`，
stdout只在内存，身份与结果绑定在`resource_result`；测试产物0B，无pycache。
修改后原源码用例26/0，唯一结果
`build/issue33-source-g102-resource-binding/result.json`为4578B，SHA256
`ABBD35C2BFBA940154360984A97A1BFB6714D1007FF115726EB9F956CF65422B`，
没有可删生成物。源码与资源通过不关闭#33；g102当时未跑原生，后续结果见下节。

## #33原生状态

专用入口：`tests/test_bashellisk_side_wave_native.ps1 -Instance bashellisk-side-wave`
配合源绑定`-ProductPath`、全新`-Out`及`-GraphicsThreading single -Measurement Motion`。
驱动调用真实原版selector、bank及WaveBullet，不用自编反向轨迹替代。

g113/g114编译、g115 selector、g117/g121/g143场地、g149私有方法解析失败均保留。
确定性40x30原生入口现已接通，1200地板、layout64540A3B、双端索引均0。
g151首次两发到tick212，但旧观察器起飞报警令原生失败；不改写原回执。
g154依据原版预测/像素取整时序修观察器，脚本0.05余量不变，
真实方法38/0和三个AST负控均已验证，不通过禁止真实反向或统一扩大阈值凑绿。

g155为最新原生：真实selector/bank/WaveBullet两发，各667条profile、
0速度不符/0源端跳变候选、各2真正反向阶段，tick212后script_vanish，无碰撞终止。
A/B帧表1332/1387、drop0，双端ID及场地身份相符；B各4次方向符号切换包含反向再回正。
源端Owner读取Bashellisk(Clone)，Shooter、实际伤害和派生VFX仍待核实。
`verification.native=review_required`、`status=in_progress`、performance=not_run；
childExit0及外层NATIVE_OBSERVED_REVIEW_REQUIRED不是完整原生通过，完成数不增加。

2026-11-23通用0x30/0x77时钟修正候选已有离线接收夹具回归，未重跑WaveBullet。
不增加#33源端、客机几何或压力证据，以上状态不变。

`native_result`绑定g155回执及SHA；当前用例后补状态，与冻结输入身份不同。
同时间主客机几何尚未比较，本弹压力尚未运行。先分析现有轨迹，不再重跑场地。
g155即时清理22586991 -> 3544572B，158删除/89保留逐项核同；
67冻结输入与5正式文件核同，游戏退出，Analytics变化及16089099B恢复备份保留，
不称隔离成立，旧BLOCKED未重试。dsh均已结算关闭。
完整失败、观察合同与逐轮清理见[#23当前记录](issue23-projectile-motion-20261015.md)。

## 指标与状态

各实例及Issue正文均包含用户要求的20字段：

`projectile_id`、`display_name`、`category`、`source_ids`、`prefab_name`、
`runtime_type`、`bullet_script`、`visual_asset`、`motion_model`、`spawn_pattern`、
`lifecycle`、`collision_model`、`damage_effects`、`child_projectiles`、`owner_rules`、
`network_strategy`、`evidence`、`issue_id`、`status`、`confidence`。

未知值明确写“待核实”。BulletBank键不冒充Prefab名，类名不冒充资源装配证据。
`confidence`必须说明证据范围；源码行为可信，不表示原生碰撞、视觉或网络行为可信。
同一实例可关联多个分类；分类归属目前为 `provisional`，发现一个例子不算穷举。

- `source_confirmed`：已确认独立源码行为，不能关闭Issue。
- `verification.source=pass_source_only`：绑定源码的身份/语法检查通过，不证明运行语义。
- `verification.resources=pass_resource_only`：该实例的有界资源专项通过，单独计数，
  不增加实例分母或原生完成数；缺省不算资源通过。二进制证据使用容器定位符，不伪造源码行号。
- `verification.native`、`verification.performance`：独立记录未运行、失败或通过。
  native另允许`review_required`，必须绑定实际发弹且childExit0的待审核回执、
  关闭资格false；不增加原生通过或完成统计。
- `complete`：实现、原生和压力证据齐全，20字段没有待核实项，再由主审关闭对应Issue。

确认分母与处理状态分开：`instances`只收已确认的独立源码行为，
`source_confirmed`推进到`in_progress`或`complete`不减少`confirmedSourceInstances`。
候选始终留在`unverified_candidates`，自编诊断留在`diagnostic_cases`。

## 当前统计

g157补记review_required后：台账自测16/0、原生options216/0，均纯内存无文件产物。
源码26/0、六输入核同，仅保留
`build/issue33-source-g157-review-status/result.json` 4578B，
SHA256 `C8DA2D0ED01A6372D6A206392C65DC1DBB4DF85FE257AC2225A622E870D09336`。
清理前后均4578B，无运行副本/EXE/缓存；以下g124等仅为历史检查点。

g124在补记native失败状态后复核：专项选项215/0、台账12/0，均纯内存且0B产物；
当前台账`D1ABFB6B6AB481F8D0B1725C4B4BECD6FCC479DCA2E422A2CCFEF33C9F75BC31`
为PASS_SCHEMA。#33源码绑定26/0、6输入核同，输出仅
`build/issue33-source-g124-native-status/result.json` 4578B，
SHA256 `95001D539543BEFEDD1F2EEFA63884B0232629B35C3D4CB885EC36E3EA72BF3A`。
无可删副本、EXE或缓存，清理前后均4578B；不是新的原生或性能通过。

g102台账校验 `PASS_SCHEMA`，12/0：保留g79八项，新增缺资源回执、资源误给关闭资格、
测试身份漂移和缺二进制定位符负控。纯内存报告不写重复输出；g102当时台账SHA256
`C12EFCFCE5F8F3E6B00F79F9EA6FDDD7B2E3151541038330C8F1110A3E453F59`。
确认分母不会随处理状态推进减少。

g79旧8/0及既有覆盖报告保留：
`build/projectile-coverage-g79.json`，18968B，SHA256
`769AB26B9F74FE9E0BB9C597FCCD64A31B76C90311745F69B61F8ED92AF4A3D1`。
该旧报告没有g102资源计数，不能声称与当前报告相同；g68旧7/0也不改写。

- 55个待调查分类；12个暂有已发现例子，**0个已完整盘点**。
- 7个源码确认记录，7个源码检查通过，1个资源专项通过；原生通过0、压力通过0、完成0。
- #33原生已观察、待审核，其他六项未运行；处理状态推进不减少7个已确认记录的分母。
- 5个玩家武器候选仅来自测试清单，尚不计入已确认实例。
- #24至#29的6个自编诊断夹具排除在原版实例分母之外。
- 完整游戏实例总数未知，不报告全游戏覆盖率；字段无未知标记的数量也不是语义完成率。

生成当前报告和运行一个独立源码用例：

```powershell
.\tests\test_projectile_inventory.ps1 -SelfTest
.\tests\test_projectile_inventory.ps1 -Out "$PWD\build\projectile-coverage-new.json"
.\tests\test_projectile_instance.ps1 -ProjectileId PRJ-BOSS-BULLETKING-HOMING-RING -Out "$PWD\build\issue30-source-new"
py -3.13 -B tests/projectile-instances/test_bashellisk_side_wave_resources.py
```

指定的文件输出须全新；源码用例只保留轻量结果，资源用例仅stdout，
依赖本机UnityPy（g102实际1.25.4），不生成反编译源码副本或二进制。
实机按长期授权直接诊断，不要求通关，保留正常碰撞伤害；罕见场景用专项脚本。
每轮立即清理，逐票记录输出、身份、前后占用及必要保留项。
