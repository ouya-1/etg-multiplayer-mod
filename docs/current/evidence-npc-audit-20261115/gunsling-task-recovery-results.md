# Gunsling个人任务恢复独立执行证据

2026-11-15，refs #1076 / PR1079，父#10。本记录依据独立执行者生成的result.json、编译/运行日志及主代理回传；作者只读核对并补文档，没有重跑。产品/原生源码与资产绑定、验证入口见[冻结说明](../../../tests/gunsling-task-recovery-freeze.md)。不覆盖旧#1047枪标记恢复证据，不更新总表或票面。

## 输入与判定口径

受检源码和runner位于`C:\Users\admin\AppData\Local\Temp\etgm-npc-gunsling-task-recovery-20261115`。局部正控和七变异均使用`49cf8a8cdf734f507b42cb5d1530e8229d9fbceb`，当时compat302/0.302.0、ClientJournal14接受13/12、HostCheckpoint14。安装目录为`C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon`，DecompiledRoot为其`multiplayer_mod\decompiled`；PowerShell7/noProfile，每次默认新GUID输出。

下表输出ID对应绝对目录`C:\Users\admin\AppData\Local\Temp\etgm-npc-gunsling-task-run-<输出ID>`。compile/test、计数、原始状态及清理由result.json核实；outer值来自独立执行者的主代理回传，JSON本身不含outer字段。负控的原始FAIL表示变异命中行为断言，不能改写成正控PASS，也不是runner异常。各表的errors均指运行框架错误，编译诊断另记。

## 首轮编译失败及修复

首输入`8a157e6c38e8db8a31ffa35620b85658e7319381`，默认all/none，输出ID`ac8866b14d424eafafa564ac0ea5e8f5`。原始状态COMPILE_FAILED，compile1、test未执行、outer1，compilerErrors1/warnings0；cases/checks/failures/errors为null，没有行为判定。

compile.log定位`NativeMembers.cs(534,54): CS0172`：Vector3/Vector2双向隐式转换使条件表达式类型不确定。夹具`tests/NpcGunslingTaskFixture.cs:455`将tk2dSprite.WorldCenter错建模为Vector3，而安装反编译`tk2dBaseSprite.cs:375`是Vector2；实际`HutongGames.PlayMaker.Actions/SpawnPickup.cs:115`使用WorldCenter与rigidbody.UnitCenter的条件表达式。

`49cf8a8c`只把该夹具字段改为Vector2；Git差异为这一行，未改产品src或提取的原生方法逻辑。首轮保留为夹具编译失败，不能记作产品行为失败或被后续正控覆盖。

## 正控与七个变异

| Case / Mutation | cases / checks / failures / errors | compile / test / outer | 原始状态 | 输出ID |
|---|---|---|---|---|
| all / none | 9 / 192 / 0 / 0 | 0 / 0 / 0 | PASS | 41fd2d8708a444c7a770e467687bc601 |
| schema / none | 1 / 26 / 0 / 0 | 0 / 0 / 0 | PASS | f4fc5c8187af44368008aca36badee10 |
| paid / paid-double-debit | 2 / 11 / 2 / 0 | 0 / 1 / 1 | FAIL | bc974e3ddd1f4685a3d1961035ebf588 |
| active / fallback-lost | 3 / 55 / 13 / 0 | 0 / 1 / 1 | FAIL | a519b71d208a46dbbb9c6e6ca5623b52 |
| active / gun-cleanup-lost | 3 / 55 / 2 / 0 | 0 / 1 / 1 | FAIL | 606464b4f02c4596aaf5c6e45b66205c |
| rewards / gift-replay | 2 / 41 / 2 / 0 | 0 / 1 / 1 | FAIL | f2f874afa45b4e17bc75277346b53e37 |
| inactive / inactive-gate | 1 / 75 / 8 / 0 | 0 / 1 / 1 | FAIL | 92e6446a66764a849d0f40150a73b0b0 |
| inactive / inactive-dispatch-lost | 1 / 75 / 26 / 0 | 0 / 1 / 1 | FAIL | 2caf09b31eee464fa83ffc8521b042ef |
| schema / legacy13-rejected | 1 / 22 / 1 / 0 | 0 / 1 / 1 | FAIL | 536afeacbeb64fc08483e26e81d91ff2 |

这些完成编译的局部运行compilerErrors均0；行为组16warnings，schema组9warnings。schema负控拒绝旧13后不再执行依赖解码成功的检查，故22checks，不是修改验收条件。

| 变异 | 实际命中范围 |
|---|---|
| paid-double-debit | 新对象恢复及同进程退出重进Accepted再次扣款 |
| fallback-lost | 四类型实际目标丢失，连带Daisuke目标、失败判据、错beam和清理断言 |
| gun-cleanup-lost | 成功移除指定枪及失败清库存 |
| gift-replay | 已完成物品动作/退款动作后续接sequence重复执行对应步骤 |
| inactive-gate | 远房inactive的恢复worldReady被拒 |
| inactive-dispatch-lost | King激活前清房结算、终态、监听解绑及侍从领奖链 |
| legacy13-rejected | 真格式13含jail无task的合法输入被拒 |

## 完整产品编译

实际输入为`8a157e6c38e8db8a31ffa35620b85658e7319381`；工具提交`4edd143c4231503787187df3423c985553c0233b`，现代`tools/build_review_candidate.ps1`读取安装编译入口，未部署。输出为`C:\Users\admin\AppData\Local\Temp\issue4-candidate-build-910c11ce9f4c4c6ba0c9affb5c894078`。

result.json记录502源文件、18引用、63PNG，compiler exit0、0error/102warnings，terminal EXITED、waited/drained均true、stage compiled、ok true；执行者回传outer0。`49cf8a8c`产品src相对该输入未变，但实际完整编译仍归属8a157e6c，不改写成49cf或后续main组合实跑。

最终组合`dedd790a66aad1c8f8719e708fe2b7eef3eafe62`已由主代理独立完整编译，工具提交仍为上述4edd143c，输出`C:\Users\admin\AppData\Local\Temp\issue4-candidate-build-3069bd8ec245427c9cac6dab0ecccedf`。已核result.json：502src/18refs/63PNG、compiler exit0、0error/102warnings，terminal EXITED、waited/drained true、stage compiled、ok true；执行者回传outer0。scratch记录DELETED/confirmed true/residual空，候选DLL与最小结果保留。该结果限定为含Manuel的303组合编译，不代运行或全票独核。

## 模型边界与静核状态

- 行为组执行整段任务partial、实际Capture/Encode/Decode/Restore事务、真实Harmony及提取的原生checker、付款/给物/退款/统计、CheckRoom和LootEngine给物函数。库存/PickupState/Vitals/空contribution为任务行为替身；192checks不证明旧文件格式合法。
- PlayMaker/Unity生命周期是按所读真实IL建立的模型，不是实际Unity调度。inactive组在King根inactive、Dungeon disabled时提交，玩家伤害/翻滚/错枪及产品Tick先于King激活，随后才启用King/侍从检查终态与领奖；未手工调用inactive checker。正确/错误beam在active组覆盖。
- 主代理先回传inactive真实IL窄核接受，后回传Erdos全票accept dedd790a。首`Fsm.Initialized=false`的Init分支夹具未跑，仅有静核支持，不能用inactive的75checks冒充该分支执行。后续新增夹具依赖及main合解不在这份接受范围内。
- Daisuke检查原生任务模式/目标与清房，不代完整共享modifier传输和游戏战斗。房间激活、权威到达、钱包、UI/动画、通胀固定15、随机奖励池、克隆/物理均有替身；非空无关trade/jail恢复、teleporter待回放位置明确抛范围外。
- 领奖切点是实际动作Finish之后；later TalkingPlayer用当前本地primary更替，不证明双本地玩家库存跨进程迁移。原生全局存档与journal不构成同一磁盘事务，不声称任意掉电时原子提交。
- schema独立使用6560220d旧12、8eb412c9旧13的真实writer，以及当前14 framing/ValidateClientJournal、真实库存/至少31字节PickupState/104字节Vitals/contribution/trade/jail/task codec。输入含合法空drops/contributions/trades及非空jail/task，另以真实MinusOne库存验证旧无task仍未知；world drop处理若被调用则抛范围外。
- schema framing在内存完成，未执行真实磁盘保存/重启、Unity、socket、安装游戏或任意历史存档。全票未用WINDOW，未作双端时序或游戏全流程验收。

## 输出保留与后续组合

首失败、两正控及七变异的result.json均记录`SCRATCH_REMOVED_LOGS_RETAINED`；完整编译记录scratch清理DELETED/confirmed true/residual空，候选DLL及最小结果保留。本轮只读结果，没有删除、停止进程或再次执行。

本证据先提交为`e9a34c06`，再以`d08db81a`正常merge指定main`1e7cb814`，包含Manuel PR1097；受检组合`dedd790a`为compat303/0.303.0，保CJ14接受13/12及HCP14。Gunsling任务产品、行为/schema夹具及runner相对49cf不变；组合完整编译结果已如实补记，主代理回传Erdos全票接受dedd。随后以`d5cf0a38`只补无任务提取依赖，以`1e42bdaa`正常合入main2c55ce2c，并补新main Clone组合的空任务声明，版本与schema不变；具体依赖和既存缺口见冻结说明。该新组合完整编译及新增依赖/合解独核待回，不重复已结束局部。主线flow1098的业务277/0及五个合成观察FAIL按原证据保留。Issue/PR与统一推送安全核由主代理处理。

合并检查发现main带入的23个flow1083/1087 JSON文件有既存行尾空白报告，已核这些文件与指定main相同，未顺手改写。此次新增证据和版本改动单独通过diff空白检查；暂存及提交树另过仓库安全检查，均不代产品测试。

最终依赖及主线组合`0e28a3d3`正常合入`2c55ce2c`，保新增恢复清理和completion.nativeDamage顺序。独立完整编译502源/18引用/63PNG，0错误102警告、compiler/outer0，输出`issue4-candidate-build-274d05b6c2654776a95873b20b596bc5`；scratch清、当前DLL与最小证据保留。独立全票静核已接受任务产品，新增无任务提取消费依赖/Clone条件及合解亦已接受；旧suite既存格式、teleporter声明和hash入口缺口仍未修验，不称整体回归通过。已结束192/26与七负控没有重跑。

PR1079合入为`9e3b5155`时，并行武器PR1092刚进入`8a3a41f7`且也使用compat303；三方合并未冲突，主代理核到版本重复后立即以`6e8b7bd3`统一为compat304/0.304.0，保双方产品、CJ14接受13/12、HCP14。合后303组合独立编译目录`issue4-candidate-build-9980129e0f114f2d9bcc3fbdb822c2c1`，最终304组合目录`issue4-candidate-build-6e1041de31e74772bf8639d1b973c5d7`，均502源/18引用/63PNG，0错误102警告、compiler/outer0；scratch清，当前候选及轻量证据保留。没有部署或发行中间303组合。#1076按源码/离线4/4关闭，源码已合入、实机未验；父#10开放。
