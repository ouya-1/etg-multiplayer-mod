# 秘密房Manuel个人赠物来源

2026-11-15，refs #10。基线`57676130`（compat301），独立`etgm-npc-manuel-reward-20261115`。产品与夹具作者未执行；待独立正控/真实修前对照、完整编译及限定核验。不是教程Boss战修复，无实机、部署、发行或WINDOW。

## 实际绑定

- `shared_auto_001`的NPC_Monster_Manuel对象`-4638820916491260596`、TalkDoerLite组件`9146738905336972012`、FSM`6366335478682298829`名`Tutorial Knight Intro FSM`。名称含Tutorial，实际放置是秘密房`NPC_Monster_Manuel_Room`（`-5067487908687884760`），不是base_tutorial的007_boss。
- `_Global Injected Secret Plus Table`（`-5169007354495781831`）的InjectionData[3] annotation=`monster manuel`，exactRoom指上述房间；前置2003=true、权重0.05、chanceToSpawn=1。`_Meta Injection Data`（`2975576931885027261`）entries[3]引用此表，OverallChance=1、Min/Max=1、validTilesets=127，无castle排除。原生MetaInjectionData创建CurrentRunBlueprint，LoopFlowBuilder载入此集合；不因名字含Tutorial当不可达废资产。
- 首次/其它会面对白结束均进入state7 `Set Mode`，启用SetMode和SpawnPickup；后者mode=2（DaveStyleFloorReward）、spawnLocation=0（GiveToPlayer）。FINISHED到`Give Item`对白后重新等待。后续同房交互走`Repeat`，不更改原领取次数。
- 原生SpawnPickup:65使用实际TalkingPlayer、DaveStyle随机池及Rainbow便条；TryGivePrefabToPlayer在满active栏时走SpewItem。当前个人来源只纳Doctor/Lost/Manservantes且统一要求Dungeon FSM，因此这件溢出奖励在客机扫地时被丢弃，主机则进入共享重掷。

## 修改及验证边界

仅在NpcPersonalGivePrefab加入具名owner（含Clone）、实际FSM、Set Mode和DaveStyle条件；共用GiveToPlayer边界及现有个人来源生命周期。保本人可放入时直接获得、满栏落地、原先持有物、领取后正常Drop分享；不改随机池/解锁旗/支付/储存格式。

现有Manservantes定向用例抽为带owner/FSM/state参数的NamedDaveGifts，原断言、分支和数量保留，增加`-Case manuel`执行新绑定。默认all和原manservantes入口不自动重跑。实际调用原SpawnPickup、TryGive/Spew、PlayerItem领取/复制/Drop和产品ground扫除；当前TalkingPlayer、host/client、Clone、空栏/满栏、身份不匹配和Rainbow沿同一组断言核查。随机奖励固定为可溢出的active，FSM/Unity物理/网络/磁盘及真实生成房间未执行。

独立执行命令：现役`tests/test_npc_personal_rewards.ps1`显式传GameDirectory、DecompiledRoot，`-Case manuel -SourceRevision <冻结提交>`；修前选择`57676130`，修后选择本候选，新GUID独占TEMP。不运行旧477、原Manservantes106或七变异。完整编译单独记录；等待结果，不预填通过。
