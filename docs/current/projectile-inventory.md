# 弹幕实例盘点与覆盖口径

主线：[#23](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/23)。
当前机器可读台账：[projectile-inventory.json](projectile-inventory.json)。
用户给出的55项是待调查分类，不是原版Prefab清单，也不是55个Issue的固定分母。
核实工作使用OMP；dsh不可用，不继续排查。#17低优先级、暂缓，不自动恢复。

## 已登记实例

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
#33另有已接入并实际启动的原生驱动，但最新场地预检失败、0发弹。
其余六项原生驱动尚未接入，不能把用例定义或源码参数存在写成原生行为通过。
g65结果路径、SHA256及实际检查数绑定在各实例的 `source_result`，Gitea评论1094至1100。
检查时的台账输入与后来补结果后的台账身份不同；旧结果不改写。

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

g113/g114编译失败，g115 selector失败，g117/g121场地失败；所有轮次均0发弹。
最新g121在2916个固定候选中做50次物理扫描，最佳正7.5/负12.3743677，
低于要求11.9166565，不能说全房间穷举。失败在增血/源actor创建之前；
FullSerializer已原生验证空数组和失败检查不丢失。`verification.native=fail`、
`status=in_progress`，不是原生运动覆盖，压力仍not_run，完成数不增加。

原回执及SHA绑定在`native_result`；当前用例JSON后补状态，与原冻结输入身份不同，
不改写旧结果。g121清理21991844 -> 2875461B，148删除/88保留独立核同；
66冻结输入与5正式文件核同，游戏退出，Analytics变化及16089685B恢复备份保留，
不称隔离成立，旧BLOCKED未重试。

OMP g122只读核实已结算释放。下一步候选为既有TestDungeonFactory/probe空场地，
须核双端原型和布局索引后限定接入；尚未实现或实跑，不原样重复入口房。
完整失败过程见[#23当前记录](issue23-projectile-motion-20261015.md)。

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
- `complete`：实现、原生和压力证据齐全，20字段没有待核实项，再由主审关闭对应Issue。

确认分母与处理状态分开：`instances`只收已确认的独立源码行为，
`source_confirmed`推进到`in_progress`或`complete`不减少`confirmedSourceInstances`。
候选始终留在`unverified_candidates`，自编诊断留在`diagnostic_cases`。

## 当前统计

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
- #33原生尝试失败，其他六项未运行；处理状态推进不减少7个已确认记录的分母。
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
