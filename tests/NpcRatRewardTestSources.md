# 鼠戒本人奖励窄组来源与执行交接

2026-11-16，refs #1128 / #10。测试树`C:\Users\admin\AppData\Local\Temp\etgm-npc-rat-reward-tests-20261116`，分支`test/npc-rat-reward-20261116`，基于`origin/main`的`d2aa9e4a`新建后合入`7c062737`。产品输入另在`etgm-npc-rat-reward-source-20261116`，修复提交`f628fbd3`；后续`fa6e4ebf`只有构建证据。测试作者未修改产品树；前序独立执行者已跑r1–r5，结果与旧BLOCKED见下方记录，未删除旧目录、未重试。本轮提交只含rat测试接线、cleanup假阳性窄修和状态文字，不新增产品/主线改动。未使用WINDOW、实机未验。当前进度：已勾 0/3（本轮 +0）。

产品来源说明为产品树`tests/NpcRatRewardSources.md`，已只读核对，不覆盖该作者文档。其记录Erdos实际资产/IL限定独核：Ring ID463为B，戒指自身IgnoredByRat=true不保护其它奖；普通枪14/47的IgnoredByRat/HasBeenPickedUp=false；真正HandleGrabby iterator有唯一action owner字段及七参数SpawnItem调用。这里引用该独核来源，不声称测试作者再次解析了实际prefab资源。新runner的rat窄组另有安装Assembly-CSharp Cecil调用边检查，随r3/r5正控执行并通过。

## 最小实际链

沿现`test_npc_personal_rewards.ps1`新增`-Case rat`，并允许`-SourceDirectory`只选择产品源；fixture始终来自runner所在测试树。旧`all/manservantes/manuel`入口和原七mutation不执行。新增C#文件仅在rat组编入；共享fixture的对象销毁真值/父级查询模型扩展仅在`NPC_RAT_FIXTURE`符号下启用。

| 范围 | 实际方法与判据 | 模型/缺证边界 |
| --- | --- | --- |
| 两类奖励与源 | 实际NPC安装器/Harmony→Lost Adventurer `SpawnPickup.OnEnter`（Dungeon FSM/Gift/DaveStyleFloorReward/GiveToPlayer）→`TryGivePrefabToPlayer`→`SpewLoot`。先真实装满枪/active槽再溢出，源由真实产品给当前TalkingPlayer；主机/客机各执行枪及active，不手造source作为正例。 | NPC资源动作参数按已有具名来源输入；选池、容量、Unity克隆/调度为旧夹具边界。枪14/47在本夹具选定相同B，active108/109选定相同C，只证明同品质传入/传出，不冒充这些ID的资源品质或随机分布。 |
| 原生资格/盗取 | 完整`PickupObject.ShouldBeTakenByRat/HandleRatTheft`。验证真实source被扫描排除、未Track导致仍可偷；距离/异房满足时原协程Instantiate配置prefab并遍历FSM动作赋TargetObject。检查戒指自己的防鼠不转移给奖励，附近/同房/loading/死亡/tutorial/目标Ignored门保留。 | 受控房间/距离/碰撞中心；不执行Update的47/50帧采样周期，不证明精确帧时序。 |
| 鼠戒替换 | 完整`ThievingRatGrabby.Awake/OnEnter/OnLateUpdate/HandleGrabby`→实际`LootEngine.SpawnItem`，同类同品质、消费一次flag、原物销毁、互动注销、偷取统计及note。Flag Increment/Decrement/IsFlagSetForCharacter/IsFlagSetAtAll抽取真实方法。 | prefab为单Grabby state/action的接口模型，实际HandleRatTheft负责选action/赋目标；驱动显式调Awake/进入状态/推进协程，Finish后模拟鼠离场。未执行实际资源FSM、导航、动画、Unity协程时间、note资产或鼠戒自身Pickup；flag设定用真实辅助方法。 |
| 首观察 | 完整产品SpawnInternal来源prefix先于夹具SpawnInternal→Gun.DropGun→真实GunDroppedPostfix/ObserveLocalDrop/GroundedLocalDrop。主机真实TickGroundLootSweep、客机非枪显式Observe。具名检查未领替换枪不被销毁、未进共有入口；非枪没有即时DropGun，后续观察仍个人。 | SpawnInternal和Gun.DropGun沿用原夹具的已落地模型，包含真实调用边但未抽完整物理方法。共有RegisterPersonalWorldLoot/发布/重掷为原计数边界，证明误入共有分发入口，不声称执行实际全队随机重掷或网络。 |
| 领取与分享 | 错误local player不能领取；释放原槽后真实Gun/PlayerItem Pickup、OnSharedPickup清防鼠并记录领取位；真实PlayerController.DropActiveItem/PlayerItem.Drop，或gun的原模型Drop，进入真实产品分享登记/客机pending路径。 | Gun.Drop物理、GetEquippedWith、网络及存储仍为替身。领取bit来自真实Pickup/CopyStateFrom，不手设为1。 |
| 原语义 | 无戒只偷不替换；非个人active仍走原共有/客机未领销毁；单机礼物/替换不加个人source、不共享。真实领后Drop使source逻辑失效，共有物Track防鼠保留；另以真实领取后离会Drop产生仍含旧组件的可偷物，验证替换不重激活旧source。 | 离会场景是明确session=false状态边界，没有运行完整StopSession或断线时序。 |
| owner | 补充探针在真实生成gift已有source上设非空owner，替换必须完整继承，主机注册仍归原owner、本地主机不能领取；后续普通Spawn不被player/owner作用域污染。 | 此探针是owner字段语义输入，不声称正常已Track远端owner物可偷；正常Track会IgnoredByRat=true。没有把手造owner探针作为唯一正例。 |

Unity destroyed-vs-C#null模型使已Destroy GameObject的Component在bool判断中为false，原生HandleGrabby之后不会访问已退役目标；结果仍可通过保留C#引用检查具名销毁事实。未增加通用鼠引擎、协议、codec或hash身份门。与本组无关的继承旧产品切片仍需编译绑定，不能把语法检查说成能编译。

## 已执行记录

旧r1–r5结果按原样保留，不删除、不重试、不改写：

| 轮次 | 命令范围 | 实际结果 |
| --- | --- | --- |
| r1 | 正控，工作树 | `ERROR`；compile 1，compilerErrors 3（`encounterTrackable`、`localCloneWaiting`），未运行 |
| r2 | 正控，工作树 | `ERROR`；compile 1，compilerErrors 1（`PickupObject`重复`encounterTrackable`），未运行 |
| r3 | 正控，工作树 | `PASS_SCOPED`；16 case、204/0/0，compile 0、test 0 |
| r4-mut | `rat-source-lost` | `FAIL`；184/11/0，compile 0、test 1，`mutationDetected=true` |
| r5 | 正控，工作树 | `PASS_SCOPED`；16 case、204/0/0，compile 0、test 0 |

r1–r5的`cleanup`均为`BLOCKED/OUTPUT_HAS_LIVE_CONSUMER`、`runnerExit=1`。已独立复现为runner自身缺陷：显式`-OutputDirectory`路径出现在宿主PowerShell命令行，旧检查只排除自身PID，故把祖先shell误判为消费者；进程结束后再查两个输出均为0消费者。本轮只在runner cleanup排除自身及祖先PID链，保留原有“有活跃消费者则BLOCKED”语义；旧BLOCKED与目录不动，也不据此删除或重试。

## 独立执行命令

在测试树运行，均PS7/-NoProfile；每条命令默认新GUID `%TEMP%\etgm-npc-personal-check-*`，由runner打印实际目录，也可另给同级新目录。不重跑旧All/477/106或原七变异。以下命令保留作复现；r1–r5已执行，旧组和旧负控不重跑。

```powershell
pwsh -NoProfile -File tests/test_npc_personal_rewards.ps1 -Case rat -GameDirectory 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon' -DecompiledRoot 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon\multiplayer_mod\decompiled' -SourceDirectory 'C:\Users\admin\AppData\Local\Temp\etgm-npc-rat-reward-source-20261116' -SourceRevision d2aa9e4a
$LASTEXITCODE
pwsh -NoProfile -File tests/test_npc_personal_rewards.ps1 -Case rat -GameDirectory 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon' -DecompiledRoot 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon\multiplayer_mod\decompiled' -SourceDirectory 'C:\Users\admin\AppData\Local\Temp\etgm-npc-rat-reward-source-20261116'
$LASTEXITCODE
pwsh -NoProfile -File tests/test_npc_personal_rewards.ps1 -Case rat -Mutation rat-source-lost -GameDirectory 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon' -DecompiledRoot 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon\multiplayer_mod\decompiled' -SourceDirectory 'C:\Users\admin\AppData\Local\Temp\etgm-npc-rat-reward-source-20261116'
$LASTEXITCODE
```

`rat-source-lost`只在新独占运行副本把实际site transpiler的`replacement = "NpcPersonalRatSpawnItem"`改为null，保原HandleGrabby/SpawnItem原生实现。唯一目标必须出现一次，旧源无此目标不套该mutation。指定具名FAIL为`rat replacement retains real gift source before first observation`；必须compile0/test1/errors0并命中该FAIL才算有效负控。原runner约定有效负控runner0（与test1分开），实际outer须执行者直接记录，不能猜。

旧源预期的行为红也必须compile0/errors0，分别看`rat unclaimed gun survives synchronous DropGun observation without shared registration`及`rat replacement stays personal at first sweep or client observation`；主机误入共有路径与客机未领枪销毁是不同实际后果。前提不成立时保FAIL并停止依赖该前提的场景，不把异常计入行为红。没编译、缺summary、运行异常均ERROR；不因mutationDetected或其它计数掩盖。

保留result.json/compile.log/compile.err.log/run.log/run.err.log；result含cases/checks/failures/errors、compilerWarnings/compilerErrors及compile/test/runner。所有本轮生成源/EXE/依赖只由原runner按独占路径/重解析点/owner/活跃消费者检查后清理，日志/结果保留；旧失败和旧目录不清。提交后的冻结复跑结果另记，此处不预填。没有使用WINDOW，不部署。
