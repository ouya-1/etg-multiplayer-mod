# 秘密房Manuel个人赠物来源

2026-11-15，refs #1096，对应PR1097。基线`57676130`（compat301），独立`etgm-npc-manuel-reward-20261115`。作者未自测；独立执行与限定静核结果见下。不是教程Boss战修复，无实机、部署、发行或WINDOW。

## 实际绑定

- `shared_auto_001`的NPC_Monster_Manuel对象`-4638820916491260596`、TalkDoerLite组件`9146738905336972012`、FSM`6366335478682298829`名`Tutorial Knight Intro FSM`。名称含Tutorial，实际放置是秘密房`NPC_Monster_Manuel_Room`（`-5067487908687884760`），不是base_tutorial的007_boss。
- `_Global Injected Secret Plus Table`（`-5169007354495781831`）的InjectionData[3] annotation=`monster manuel`，exactRoom指上述房间；前置2003=true、权重0.05、chanceToSpawn=1。`_Meta Injection Data`（`2975576931885027261`）entries[3]引用此表，OverallChance=1、Min/Max=1、validTilesets=127，无castle排除。原生MetaInjectionData创建CurrentRunBlueprint，LoopFlowBuilder载入此集合；不因名字含Tutorial当不可达废资产。
- 首次/其它会面对白结束均进入state7 `Set Mode`，启用SetMode和SpawnPickup；后者mode=2（DaveStyleFloorReward）、spawnLocation=0（GiveToPlayer）。FINISHED到`Give Item`对白后重新等待。后续同房交互走`Repeat`，不更改原领取次数。
- 原生SpawnPickup:65使用实际TalkingPlayer、DaveStyle随机池及Rainbow便条；TryGivePrefabToPlayer在满active栏时走SpewLoot(single)。当前个人来源只纳Doctor/Lost/Manservantes且统一要求Dungeon FSM，因此这件溢出奖励在客机扫地时被丢弃，主机则进入共享重掷。

## 修改及验证边界

仅在NpcPersonalGivePrefab加入具名owner（含Clone）、实际FSM、Set Mode和DaveStyle条件；共用GiveToPlayer边界及现有个人来源生命周期。保本人可放入时直接获得、满栏落地、原先持有物、领取后正常Drop分享；不改随机池/解锁旗/支付/储存格式。

现有Manservantes定向用例抽为带owner/FSM/state参数的NamedDaveGifts，原断言、分支和数量保留，增加`-Case manuel`执行新绑定。默认all和原manservantes入口不自动重跑。实际调用原SpawnPickup、TryGive/Spew、PlayerItem领取/复制/Drop和产品ground扫除；当前TalkingPlayer、host/client、Clone、空栏/满栏、身份不匹配和Rainbow沿同一组断言核查。随机奖励固定为可溢出的active，FSM/Unity物理/网络/磁盘及真实生成房间未执行。

独立执行命令：现役`tests/test_npc_personal_rewards.ps1`显式传GameDirectory、DecompiledRoot，`-Case manuel -SourceRevision <冻结提交>`；修前选择`57676130`，修后选择`e9ecc136`，各用新GUID独占TEMP。未运行旧477、原Manservantes106或七变异。

| 独立执行输入 | 实际结果 | 独占TEMP目录 |
|---|---|---|
| 修前57676130 | compile0/test1/outer1，82项10失败/errors0 | `etgm-npc-personal-check-252ea346fc65426fb015389c3d6d8fe3` |
| 修后e9ecc136 | compile0/test0/outer0，106项0失败/errors0 | `etgm-npc-personal-check-da904b2bef2d4c1492277bf65e5b30f2` |
| e9ecc136完整编译 | 501源/18引用/63PNG，0错102警告，compiler/outer0 | `issue4-candidate-build-98776a3bd5ff465a805059423d50e078` |

修前来源前提失败后不运行依赖场景，因此实际82项；修后106项不是删除失败断言。两次专测scratch及编译scratch已清，仅保日志/结果和候选DLL。host执行真实TickGroundLootSweep，client Scan手调真实ObserveLocalDrop，不能称两端实际场景扫描。独立限定静核确认发行绑定、本人语义及三文件改动成立；0.05是选择权重，不是每局固定5%。随后只修报告issue归属、SpewLoot函数名和上述边界，没有改变产品/测试判据，不重复已结束测试。最终主线整合编译另记。

最终`fae6a189`正常合入`5b3091eb`并设compat302/0.302.0，CJ13/HCP14不变。独立完整编译501源/18引用/63PNG，0错102警告、compiler/outer0，目录`issue4-candidate-build-261a1b946b704de787913aaaf5020583`；scratch已清，当前DLL及轻量结果保留。没有重复局部106项。最初两份专测result仍写继承的issue1059及SpewItem，保持原件；实际归属为#1096、原生函数为SpewLoot(single)，后续runner报告已纠正，旧结果不重写。
