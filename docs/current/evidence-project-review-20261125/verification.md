# 联机项目审查验证

2026-11-26，第十八轮，开场基线`c8323c85`，#44瞬时单目标compat375/plugin0.375.0、wire255。实际PR1700已合`8701de74`，独立专项/相邻验证及最新并行main组合构建全部通过；#44原0/8行政关、父#373仍0/22开放，正文/短评论已回读，整体Goal未完成。PowerShell7/NoProfile，无游戏/Unity/Wwise/Steam执行、部署或发行；未用WINDOW，N/T不适用。

主线产品/集成、Mill隔离表现、Faraday隔离伤害夹具、Arendt独立资源/静核、Russell独立执行。前十七轮固定在[c8323c85验证](http://192.168.5.4:51873/admin/etg-multiplayer-mod/src/commit/c8323c85ee3c31c2bedd2147ff21b8cecc36ab4a/docs/current/evidence-project-review-20261125/verification.md)，保旧失败/作废/r5接受，不改写。

## 已取得证据

| 项目 | 结果 | 限制 |
|---|---|---|
| 实际资源 | 三共享包379枪/18815组件，gun537启用单一Critical替换，761默认禁用；伤害100/力150/白闪/sticky0.6/Firework | 3空脚本+1内置skin未解析，不代全游戏资产覆盖 |
| 安装程序集IL | Move原房间/active/瞄点/最近目标、ProcessEnemy原伤害8参数及HandleKnockback true,false已核 | 只读Cecil，不执行Unity |
| 伤害阶段全量构建 | 独立638源/63PNG/18引用、0错48警 | 早于表现整合，只算阶段构建 |
| 既有Combat回归 | 独立33/33、compileSuccess=true/testExit0 | 实际Before/Queue/Host/Deferred/ACK，Health/Unity/transport为模型；不代新#44行为验收 |
| 相邻剑/刀/翻滚/Devolver | 独立31/0、29/0、78/0、182/0 | 原生方法与产品提取的CLR回归；原编译失败/剑旧shape失败保留 |
| 相邻Freeze | 独立219/0、compile0/test0 | 仅Freeze正控，不代其余状态效果suite；scratch已清 |
| 表现整合阶段构建 | 独立640源0错48警；并行PR1699合并后组合也640源0错48警 | 早于副枪资源归属修正，保为阶段结果 |
| 最终源码d6e7a0e9构建 | 独立640源/63PNG/18引用、0错48警、compiler0、scratch已清 | 包含副枪地址修正与并行PR1697/1699；不代专项行为 |
| 独立静核 | 伤害/击退与最终视觉源均无产品阻断 | 核原生力/权重/0.5秒、源选敌、副枪资源归属、最终VFX位置及绑定转发；未实机 |
| Hello375 | 独立30/0 | 实际握手内容投影，不代Steam |
| opcode与策略 | 241/241可达、0不可达，SelfTest退出0 | 独立控制台输出，未单独落日志，不代内容行为 |
| 可复现资源入口 | 独立执行InstantSingleResources.py退出0，379枪、唯一启用537、761禁用 | DB critical替换遍历，未遍历全部MonoBehaviour或普通/充能/final |
| 瞬时表现独立行为 | 正控85/0，12类负控均有效 | 实际Move/ProcessEnemy/PlayEffectOnActor、三个SpawnVFX体与产品Harmony；Unity/池/传输为模型，不代像素 |
| 瞬时单目标独立伤害 | 正控8/0；固定基线与5负控均各1个指定FAIL、无ERROR | 实际原生Move/ProcessEnemy/HandleKnockback与产品选敌/伤害/包验证/重试/ACK；Health/Knockback终端为模型 |
| 合入PR1702后组合构建 | 45253ded：640源0错48警、compiler0、scratch已清 | 包含并行奇异蛋/宝箱怪修复 |
| 最后组合构建 | d3be018d：640源/63PNG/18引用、0错48警、compiler0、scratch已清 | 保留并行PR1697/1699/1702/1704；后续仅文档状态修改 |

专项正控、固定基线与17类定向负控均已独立核验。负控测试失败是预期反例，不是产品通过项；本轮未重跑旧实机，不以旧5727作废读数作正控。

## 已暴露并处理的问题

- 相邻剑/刀/翻滚/Devolver入口首次编译缺BlueGuon、Nova、新Single常量以及刀圈的roll伤害转发依赖。已从实际产品抽取这些成员，并补最小模型字段，不用虚构常量掩盖依赖；首编译失败不算产品失败或有效负控。
- 剑入口随后编译成功，但旧包长场景把所有非剑包当成至少32字节，未反映BlueGuon/Nova精确32B与Single精确36B。按现役子类型明确检查实际包长，不跳过这三个类型；旧行为失败保留，修正后独立31/0。
- 视觉夹具首轮在历史IL sidecar条件判断停止，未进入编译，不是行为负控。改为直接只读安装程序集IL后继续，保原结果。
- 主线审查发现Projectile.Owner按player.CurrentGun填PossibleSourceGun，副枪发出的537暴击可能携主枪资源号；已改按实际VFX引用反查启用Critical资源，独核确认原双持路径可达，最终正控与TrustPossibleGun负控覆盖。
- 独立TrustPossibleGun首轮编译成功，目标断言已失败，但后续无PossibleSourceGun场景抛空引用，82/8仍判无效负控。只改该mutant：非空时故意取错误枪号，空值保原资源路径；新输出85/7命中指定断言且无ERROR，旧失败不改。没有修改产品迎合负控。
- 伤害夹具阶段曾缺模型字段编译失败、共享knockback空终端未记录力、重试用例未容纳合法重复ACK、房间模型状态遗漏及汇总计数检查错误；这些阶段失败不当产品负控。修正夹具后8场景及固定基线/5负控全部独立完成，未修改产品去迎合桩。
- 作者更新#44票面时误把候选分支检查点写成PR已合入。主线回读发现PR仍开放，立即更正正文并评论说明；该记录不作合入或验收证据，最终状态只按服务器实际merge结果记录。

## 独立伤害与选择

以下目录前缀为`TEMP/etgm-r18-single-damage-`，每项均编译成功，scratch清理。Current执行8场景退出0；其余各1场景退出1、仅指定FAIL、无ERROR。Knockback模型倍率2用于验证乘法和300力度，不冒原生默认5；100伤害/150力来自实际资源。

| 控制 | 结果 | 目录后缀 |
|---|---|---|
| Current | 8/0 | current-ac8efc2b668b4f98b890f4abf891b6a8 |
| Baseline | 选择失败 | baseline-4b25e71913954ddbb237b8006327c644 |
| NoTargets | 选择失败 | notargets-2dccb79584c746fcad4c3871f8d68e3d |
| DisabledActor | 选择失败 | disabledactor-8751fc6e50384c45ae36f5cd84c4df7d |
| BossMultiply | 实际伤害包断言失败 | bossmultiply-3b84d777c9534f71bea5a0a5b9577ec7 |
| NoForce | 力度包断言失败 | noforce-1efeb0f53c1747c1b419f7a6ccb259c5 |
| WrongDamageDirection | 原生零伤害方向断言失败 | wrongdamagedirection-160663feef554b2e8a74995d0a56bc2c |

## 独立表现负控

全部编译退出0，正控test0，以下负控test1且指定FAIL命中，无运行ERROR。检查数随实际实例数改变，不是功能完成率。目录前缀为`TEMP/etgm-r18-instant-visual-`。

| 控制 | 检查/失败 | 目录后缀 |
|---|---:|---|
| None | 85/0 | none-9e2004c2f2b8443f9dee6676f604622b |
| DropSpawnTwo | 80/8 | dropspawntwo-2df04358c11c48b49731c341bc34d2d5 |
| DropSpawnThree | 80/8 | dropspawnthree-17e06a41482149998fa0dd751aa17f09 |
| DropSpawnFour | 80/6 | dropspawnfour-e17deb4c37b346a5915a894b47259d90 |
| CaptureSpawnPose | 85/5 | capturespawnpose-fa94c1addd224596b3e9821b69634aeb |
| NoWhite | 85/7 | nowhite-f898156308484ff6951f249b372173f1 |
| NoSticky | 85/8 | nosticky-3e7c8347a2654f8fb73a34218ef628f3 |
| OnePose | 77/6 | onepose-ddf0a03597624ae58c2529f19a44cd32 |
| WrongGun | 85/3 | wronggun-f0a837f02805468a8c22b4515433f4ac |
| TrustPossibleGun | 85/7 | trustpossiblegun-fixed-682e7006e62b4414a16c645e29b30050 |
| NoDedup | 85/3 | nodedup-91c5d86202f447ef941125f9ffc1dad6 |
| WrongBinding | 85/1 | wrongbinding-426181de845a4977b51eab22a2c0010f |
| NoAddressCheck | 85/2 | noaddresscheck-ea8c0159bd644eeebe8e555ba189fb38 |

无效TrustPossibleGun目录为`trustpossiblegun-ab14e1afe83a49cda11b1455f72376ea`。作者早期sidecar/缺模型编译失败、NoSticky与NoAddressCheck负控异常均保留为无效阶段结果；独立最终版本不依赖临时IL侧文件。

## 最小证据与清理

独占输出均在`C:/Users/admin/AppData/Local/Temp/`：

- `etgm-review18-20261126`：开场API与原#44完整正文/评论。
- `etgm-review18-resource-a56669688bc840ffb14fd2b734edd92f/resources.json`、`native-il.json`：独立资源与安装程序集IL只读结果。
- `etgm-r18-independent-combat-481f061803834128969ce362b0727c88/result.json`：33/33；生成源码/程序集由runner清理。
- `etgm-r18-sword-1699-507c9cddcb0142bfbcd708dfe68788a5`、`etgm-r18-knife-rerun-58e827cb91d24b9286c8b8a3a8ae022d`、`etgm-r18-roll-rerun-d7517f49ad6c49c8ba2c5444ca4f0919`、`etgm-r18-devolver-rerun-b9bf7fa68a6d401a84bbf754c881ab30`：四相邻最终阶段结果。
- `issue4-candidate-build-21458a1d07f34ecd94584ff6b040d6e6`与`issue4-candidate-build-3c1a7e23acf34376b5f192c1c08addfc`：640源阶段/并行main组合构建，scratch已清。
- `issue4-candidate-build-079e3a14177442a998aee56fb5ca3bc4`：最终源码d6e7a0e9完整构建640源0错48警，scratch已清。
- `issue4-candidate-build-b7fa748900964d4f9062a2f3d0cda003`：45253ded组合构建640源0错48警，scratch已清。
- `issue4-candidate-build-ff7f8b9563bc4d27b28239453c3c05fb`：d3be018d最后组合构建640源0错48警，scratch已清。
- `etgm-r18-hello-375-f408467b018444f59684e9c04fe49090`：Hello30/0。
- `etgm-r18-freeze-positive-3747e70fc11d4cdeb47d2bf1df8fb95d`：Freeze219/0，scratch已清。
- `etgm-r18-fresh-instant-resources-6fb6d450bad740cca0f8ecab543af870.json`：独立重新读取安装资源，供最终两套夹具消费；无历史IL sidecar依赖。

独立构建与专项CLR scratch已清。两作者树及集成树均干净、变更已合入主线，四工作者已关闭；核绝对TEMP路径、祖先/后代无reparse、Administrators归属及无消费者后，三树均已通过git worktree移除。主仓保持原detached状态，sync助手不支持detached而退出后，明确HEAD:main正常快进推送并回读HEAD=origin/main，未改分支/强推；历史未跟踪工具不动。本轮一条TEMP直接文件清理请求被自动审批以`blocked by policy`在执行前拒绝，没有删除。涉及以下首轮输出，全部原地保留，不重试或递归包含根绕过：

- `etgm-r18-sword-0cbdea138e1544b0b5d1b8ee8d17910b`与`etgm-r18-knife-46ce8b00d5b741308fedbfe25f0793da`各自的`generated-sources.json`、`spans.json`。
- `etgm-r18-roll-31a8c854b9674e73bb9f0f1b80db90b7`内`0Harmony.dll`、`Combat.cs`、`EtgMultiplayerDeathStreamWire.cs`、`EtgMultiplayerEnemyDeathProfiles.cs`、`EtgMultiplayerProjectileWire.cs`、`Mono.Cecil.dll`、`MonoMod.RuntimeDetour.dll`、`MonoMod.Utils.dll`、`NativeRoll.cs`、`Roll.cs`、`RollDamageFixture.cs`、`RollDamageFixture.exe`、`RollDamageStubs.cs`、`SwordDamageStubs.cs`。
- 请求还枚举`etgm-r18-devolver-1602be66688a4110bc3a47168d2ec3d1`，当时两个日志/结果均在保留名单，没有拟删文件。Roll rerun与其他rerun不在该拒绝请求范围内。

随后主线只读确认Roll rerun为直接TEMP子目录、祖先无reparse、归属Administrators且无活跃消费者，尝试删除该目录同名14个生成源码/程序集（保留compile.log/result.json/result.txt）。该独立请求也在执行前被自动审批以`blocked by policy`拒绝；`etgm-r18-roll-rerun-d7517f49ad6c49c8ba2c5444ca4f0919`及其14文件现同样冻结保留，不再重试。上述两次拒绝均不改变离线测试结果。

第十七轮作者pyc及包含测试树、此前16文件/七根/14文件/八DLL拒绝保留，不重试、不递归整树绕过；本轮清理不触正式插件、资源、存档、local或.codegraph。
