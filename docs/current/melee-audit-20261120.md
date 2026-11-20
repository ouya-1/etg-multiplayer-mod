# 近战武器审查

基线 `origin/main 1096cf83`，compat328/wire255。按2026-11-20用户要求审查近战武器的损坏、不一致、无效开销和退役实现；确定项配套修复Issue与PR。主工作区既有测试、codegraph及untracked改动未纳入本轮；候选在独立worktree。游戏目录AGENTS实际不存在，遵守仓库规则，PowerShell7禁profile。CodeGraph优先查询，再以实际源码和decompiled校正索引（索引有待同步文件，本轮不改索引）。

## 修复范围

| Issue | 根因与限定修复 | 当前验证 |
|---|---|---|
| #1322 | 剑弧查询原房间列表，客机裸Instantiate复制体不在其中。仅本地玩家Gun改用当前楼层/房间复制体，继续执行原生几何、遮挡、alreadyHit及伤害流程；与projectile查询用独立暂存列表 | 实际原生方法/Harmony离线19/0，真实基线4指定失败；独核限定接受 |
| #1323 | SlashPhase锁存没有Gun身份，非剑/空手不清期限。按实际Gun引用重置，装填/投掷结束见证；原剑Reload仅播放动画，补原生动画识别；删除过期protocol133说明 | 实际footer/phase18/0，基线11指定失败。首轮夹具缺依赖失败保留 |
| #1324 | 剑、普通旋转刀和英雄剑装填微清弹只本地DieInAir，主机无0x32退休请求 | 狭窄原生调用点接既有可靠退休；实际死亡后才报告；含Priority.Last及刀伤同装36/0，基线7指定失败 |
| #1325 | 反射父调用只入全局列表，现役授权不摘；旧整体重放无调用者；在途请求先编码后拒绝 | 删无用引用/旧重放，前移pending判断，终态报告不保留父调用。10/0、基线5指定失败；无帧率收益实测 |
| #1326 | 65旋转刀以Knife Shield来源伤敌，客机不认来源，不上报且抑制伤害，刀仍消耗 | 真实owner绑定、专用0x40能力位，保LIGHTKNIVES及Boss原语义。最终组合29/0，基线16指定失败 |
| #1327 | 拳套致死ACK按手持枪号猜来源，翻滚/其他效果击杀也补星 | 从真实拳套弹订阅绑定原controller至pending，切枪不改归属。16/0，基线8指定失败 |

最终产品547源0错误/100警告，compat329/wire255。六项离线正负控及Homing/Chain、双持和武器表现通过；两套扩大相邻伤害runner仍因旧模型依赖缺失编译失败，未执行行为。独核最终限定接受，[PR1328](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/1328)已正常合入main `d3cbfb0b`，#1322–#1327各3/3（本轮+3，仅限定源码/离线）按规则关闭；实机未验，总表未关。[详细证据与失败](evidence-melee-20261120/verification.md)。

## 阅读与反驳范围

| 链路 | 已核对的生产及原生入口 | 结论范围 |
|---|---|---|
| 剑输入/伤害/表现 | Gun.Attack、HandleSlash、HandleHeroSwordSlash、DealDamageToEnemiesInArc、DealSwordDamageToEnemy、HandleShootEffects；Weapons footer/phase、GunPresentation、PlayerShots、Combat、Environment | 417/574/813真剑。满血剑气和非满血挥砍分开；#223原生相位证据保持，近身选敌另修。Minor/MajorBreakable已有环境权威入口，不重复建票；VFXPool实际捕获路径存在 |
| 清弹/反弹 | Projectiles创建/销毁/0x30资格位、Vitals接触请求、ProjectileReflection调用者/授权/尾部/交付/状态及现有剑夹具；原Gun/Projectile | #1061运行时资格位已修，不重复实现。新清弹回传与反射记录/编码单独处理；不把完整#17算已完成 |
| 旋转刀与主动剑 | KnifeShieldItem、KnifeShieldEffect、HeroSwordItem、KatanaItem；ActiveEffects、PlayerInstantEffectDamage、Companions、Combat | 65独立KnifeShieldEffect不属于player.orbitals；413资源已注册但正常取得路径未证，Katana数据库可达性未证，不凭类存在删除或宣称常规产品已坏 |
| 拳套与击剑枪 | PunchoutGunController、KilledEnemiesBecomeProjectileModifier、Projectile.HandleDamage/OnHitEnemy、PunchoutStars、Combat pending/ACK；OrbitalSynergyProcessor/PlayerOrbital | 539实际用Projectile，满星弹另有击杀modifier。98/345非IsHeroSword，345 TrainingDroid已有枪库存创建者与orbital通道，不误报全部漏同步 |
| 历史与资源 | 全部分页Issue索引、39开放票索引、里程碑、最新提交；#223/#374正文及评论，反射独核读取#17全部208评论与#1061；既有resource-verification和武器专题 | 资源快照仅作绑定证据，不作本轮实机验收。#374总表原0/2不因本轮子修复关闭；历史FAIL/BLOCKED保留 |

这里记录近战可达调用链及跨模块依赖，不能解释为545个产品文件的每行均获终验，也不声称找尽所有潜在缺陷。

## 保留的未闭合范围

- 满星拳的KilledEnemiesBecomeProjectileModifier依赖原生致死回调；客机被抑制伤害后回调不知主机致死结果，当前ACK只补星，尸体撞伤/变弹丸尚未闭合。不能通过全量重放回调或只补星冒称实现，需连同原生击退/死亡时序和原生能力参数确定权威方案。
- 客机近战击退、命中特效完整位置/时序、65远端刀圈的独立可见生命周期仍无本轮实机证据。剑弧查询回归中的击退/impact仅验证原生调用参数，不能代主机执行。
- 413主动剑及Katana的特殊来源伤害存在条件性丢弃线索，但正常获取/使用可达性未核齐；不为猜测新增无修复PR的功能票。
- #1324复用0x32的主机既有退休使用killedEarly=false，原剑调用为true；提前死亡特效差异保留，退休修复不等于所有死亡特效一致。
- #17完整Owner/Shooter、Agunim连续反射与原生回调终点、跨端像素/异地Steam/全流程不由本次离线测试代验。原未通过或缺证不改写。

本轮不实机、不部署、不发行，未使用WINDOW，N/T不适用。独立命令执行与独立静态核验分别记录；构建、CLR夹具、静态审查不互相替代。
