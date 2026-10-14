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
原生验收条件和压力验收条件。当前独立入口只执行源码身份与语法检查，
**原生驱动尚未实现**，不能把用例定义或源码参数存在写成原生行为通过。
g65结果路径、SHA256及实际检查数绑定在各实例的 `source_result`，Gitea评论1094至1100。
检查时的台账输入与后来补结果后的台账身份不同；旧结果不改写。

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
- `verification.native`、`verification.performance`：独立记录未运行、失败或通过。
- `complete`：实现、原生和压力证据齐全，20字段没有待核实项，再由主审关闭对应Issue。

确认分母与处理状态分开：`instances`只收已确认的独立源码行为，
`source_confirmed`推进到`in_progress`或`complete`不减少`confirmedSourceInstances`。
候选始终留在`unverified_candidates`，自编诊断留在`diagnostic_cases`。

## 当前统计

g79台账校验 `PASS_SCHEMA`；修复处理状态推进导致确认分母减少的计数问题后，
正控、六项负控及状态推进计数回归合计8/0。既有覆盖报告
`build/projectile-coverage-g79.json`，18968B，SHA256
`769AB26B9F74FE9E0BB9C597FCCD64A31B76C90311745F69B61F8ED92AF4A3D1`。
当前数据未推进状态，修后纯内存报告与该报告完全相同，没有重写历史结果或生成重复副本。
g68的7/0为旧校验器记录，不改写为新8/0。

- 55个待调查分类；12个暂有已发现例子，**0个已完整盘点**。
- 7个源码确认记录，7个源码检查通过；原生通过0、压力通过0、完成0。
- 5个玩家武器候选仅来自测试清单，尚不计入已确认实例。
- #24至#29的6个自编诊断夹具排除在原版实例分母之外。
- 完整游戏实例总数未知，不报告全游戏覆盖率；字段无未知标记的数量也不是语义完成率。

生成当前报告和运行一个独立源码用例：

```powershell
.\tests\test_projectile_inventory.ps1 -SelfTest
.\tests\test_projectile_inventory.ps1 -Out "$PWD\build\projectile-coverage-new.json"
.\tests\test_projectile_instance.ps1 -ProjectileId PRJ-BOSS-BULLETKING-HOMING-RING -Out "$PWD\build\issue30-source-new"
```

输出须全新；源码用例只保留轻量结果，不生成反编译源码副本或二进制。
实机按长期授权直接诊断，不要求通关，保留正常碰撞伤害；罕见场景用专项脚本。
每轮立即清理，逐票记录输出、身份、前后占用及必要保留项。
