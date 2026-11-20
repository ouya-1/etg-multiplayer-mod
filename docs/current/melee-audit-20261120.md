# 近战武器审查

## 发行状态（2026-11-21）

v0.330.0测试版已由[PR1340](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/1340)随附发行（Release13），累计包含第一轮PR1328、第二轮PR1337及真实ActorName Boss倍率补修PR1338。发行只有源码/离线检查，没有实机、Steam或像素验收。[ELI5累计说明](RELEASE-v0.330.0.md)、[发行证据](evidence-release330-20261121/verification.md)。65远端刀圈、539满星尸体转换、完整原生Owner/Agunim反射生命周期仍开放，旧FAIL/清理BLOCKED不改写。

## 第二轮复审（2026-11-20至21）

**收尾新反例及补修**：PR1337后复核真实PlayerController.Start/GameManager重建赋值为`ActorName="Player ID 0"`；剑使用该ActorName，HealthHaver只对`primaryplayer/secondaryplayer`乘Boss倍率。原夹具默认primaryplayer掩盖真实分支，剑请求一律乘Primary倍率会与主机原生不一致。#1329重开后已[PR1338](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/1338)限定Sword仅真实primaryplayer源乘倍率，原生ID0保持原值、普通flag0不改；真实Start赋值驱动新夹具，独立31/0/0、真实PR1337合入基线六指定FAIL、0ERROR，548源0错100警告与独核完成。源码补修合入后再次关#1329，3/3本轮+0；原24项有限通过/旧accept和新增来源FAIL分别保留，不倒改历史。

接续实际 `origin/main 94188764`，不重复PR1328。主控独立候选 `fix/melee-audit-r2-20261120`，compat330/wire255；原工作区五处修改与历史untracked保留。全547源文件作近战符号/调用关系筛选，按剑、反射、旋转刀、拳套、库存与表现/归属展开原生和跨模块入口；不是逐行全项目终验，也不把索引结果当实际代码。相关开放票39张、最新提交、开放PR及全部里程碑已回读，#223/#374与六项旧修复正文/评论核完；反射独核读#17全部208评论。#13正文及58唯一评论已取回/检索，相关方案细读，10条超长小怪矩阵未逐段审读，不称全部语义读完。

| Issue | 第二轮确定子范围 | 当前结论 |
|---|---|---|
| #1329 | 剑弧原生force未进主机伤害请求；同次选弹捕获默认/override force，36B/0x80，主机即时/延后伤害后击退 | 独立24项当前通过、真实基线18指定FAIL，0ERROR；同次取弹、Boss倍率与边界有限值核验完成 |
| #1330 | 剑挥击/装填提前死亡语义丢失；0x32保early参数，0x31保early终态，原override优先 | 最终独立57+23项通过，真实基线14+4指定FAIL、0ERROR；组合依赖编译FAIL保留 |
| #1331 | 原生清星后迟到致死ACK重新补回旧星；RemoveAllStars取消该controller旧pending补星资格 | 独立当前25项通过、真实基线6指定FAIL，0ERROR；旧来源绑定保留 |
| #1332 | 真实来源迁移后pending枪号无消费者，每次命中仍读当前枪 | 删字段/读取与三处过期断言，保其余pending元数据；无实测帧率收益主张 |
| #1333 | 主机本端Knife Shield未按真实owner记伤害/击杀，可能入unknown或借用环境归属 | 原来源不变，沿既有归属作用域设slot0并恢复；独立26项通过/10指定基线FAIL，0ERROR |
| #1334 | LIGHTKNIVES反射Abort后原刀消耗尾部未执行 | 成功Grant后执行原生DestroyKnife；独立10项通过/4指定基线FAIL，0ERROR |
| #1335 | 在途Grant保旧对象引用，退休复用后可修改新ID弹丸 | 第一次恢复写入前核当前绑定，退池释放执行引用、保可靠报告；独立12项通过/9指定基线FAIL，0ERROR |
| #1336 | Grant出队背压后，已提升租约但授权无待发记录，永久停模 | 保同一Grant待发恢复，不重新Release/Promote；独立9项通过/4指定基线FAIL，0ERROR |

最终548源、63PNG、18引用独立完整产品编译exit0、0错误/100警告。各真实基线均为94188764，未用异常或编译失败代负控；相邻刀伤29项通过。[PR1337](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/1337)已正常合入main，#1329/#1330/#1331/#1333各3/3、#1332/#1334/#1335/#1336各2/2，均仅源码/限定离线，按规则关闭并回读票面；实机未验，总表#17/#374/#13保持开放。独立实现、命令执行与静核分工，[第二轮详细证据](evidence-melee-r2-20261121/verification.md)。正式271/已发325不改变；随后以v0.330.0测试版发行。未用WINDOW，N/T不适用。

### 进一步确认而未实施的整链缺口

- **539满星尸体转换正常可达**：安装资源的满星modifier为`CompletelyBecomeProjectile=1`，BaseProjectile为Placeholder、基础伤害5.5。客机仅伤害ACK不执行转换；主机原生Instantiate产物Owner/Shooter为空，玩家与敌弹捕获均不接收，且换成任意敌人sprite。需整体处理真实致死→转换→无owner弹丸出生/动态sprite→权威碰撞/退休，不能补PlayerController Owner或用普通539模板伪装完成。`Pinball`最大血量×2属于另一分支，正常无sprite目标未证；不能与尸体弹数值混用。
- **65远端刀圈确实缺入口**：真实刀片既不是Projectile、AIActor也不是PlayerOrbital；投掷后item会清effect引用而刀仍飞，不能只扫描item字段。正常D级无前置、掉落表权重1，实际8刀/30伤害；现有刀伤夹具不含Update/OnDestroy。逐刀接同伴20记录上限会在16刀+5已有对象正常组合溢出，group也需真正分包/容量改动、材质深度与真实退休链，不交只能画部分刀的补丁；本轮未实施。
- **主机反射采纳原生归属仍不完整**：adoptedOwner/Shooter仅用于导出，没有完整恢复原生Owner、碰撞例外/mask、BulletScript控制、距离重置；Agunim玩家归属敏感回调因此不由网络身份正确代证。远端没有真实PlayerController，不能拿主机玩家替代。保#17原生整链缺证，不以本轮寿命/排队修复宣称闭合。
- **413/Katana不能按类存在认定常规产品损坏**：413虽注册/有掉落表项，但quality为EXCLUDED、原RewardManager资格拒绝、已读玩家起始道具不含；Katana在824槽无注册且未找到正常获取入口，资源扫描5个脚本解析失败保留。条件性特殊来源伤害不回传线索保留，不猜修或删除原类。
- 本机资源98为Excaliber，345为Excaliber_Green/Fightsabre；均非IsHeroSword，345装填反射实际走Gun→ReflectBulletsInRange，训练机器人已有库存/环绕通道。539两弹DelayedDamageToExploders=0，未找到运行时赋值，不能将未补协程猜作正常故障。

第一轮冻结结果如下，不能因新修复倒改为已验所有边界。

## 第一轮已合检查点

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
