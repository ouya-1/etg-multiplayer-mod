# #560：原PR562补墙火把与壁灯实际状态

## 2026-11-11 主线整合

基线PR742 `16ef5c3d`；独立候选`b60af84c`完成接口适配与离线检查，最终和#565顺序整合为`5edb733a`。Torch分配协议245，组合最终246/0.246.0；保既有首领结算、Number Two及Gun Soul路径。下文旧候选、首失败及清理拒绝保持历史含义。

独立候选435源编译通过，组合439源/63PNG/18引用编译0错误、73警告。独立及组合两次模型的实际结果相同：正例87/0；五负控58/6、74/9、87/2、87/1、87/1，全部compile0，负控runtime1/unexpected0。58是缺发送后两分支提前return少29项；74是缺广播和碎片后少13项，均先记录目标FAIL，跳过部分不算通过。独立产品核对原TorchController的renderer/Cell/VFX/shards/动画分支，未发现有限范围内需修问题；模型真实Harmony仅安装在手写原生假体，Cecil只读，不是Unity/运输/粒子退休实测。

夹具改从真实CursePots源码抽常量，用明确抛异常端口标记未测分流；协议来自实际Revision，不再固定226。组合opcode：188可达/0不可达；policy187行，1未分类及88分流差异是诊断，不说全分类/零差异。角标42/0、规则0.246.0，像素未验。

证据：`%TEMP%/etgm-triage-20261110/parallel-560-r1/`、`integrated-560-565-{build,models}-r1/`，模型`%TEMP%/etgm560-{parallel,integrated}-model-r1/`。原日志/result留存，编译scratch已清，当前组合DLL保留；原result的Pending owner cleanup不改，后续cleanup.json记录实际清理。PR742退役中间DLL记录`cleanup-742-intermediates.json`；已合三editor树含local，仅保留并记现役prune限制，不整树绕删。

**当前进度：已勾 2/4（本轮 +0）**。按用户要求合入后关闭本票与原PR562，R1/R2实机未验，旧失败/缺证不变。未实机、部署或发行，未用WINDOW，N/T不适用。

## 当前范围

从原tests-only topic `b1b50058` 正常合入main `2764a75e`，新sparse基线`31323a06`。真实产品提交`38fd189a`，5src +288/-14。旧79行诊断和旧清理拒绝保留；本轮在新`etgm-560-torch-runtime`写产品，不动旧`etgm-560-audit`/`etgm-560-review-tool`。

A主机同Torch裁决原状态。普通Castle Sconce按原anyProjectileBreaks熄灭且不能重燃；Gungeon DefaultTorch按原Water熄灭、Fire重燃。仅原`OnEnterTrigger`已经取到的真实Projectile调用边界发请求，保原damageTypes/LastVelocity，不制造假Projectile、猜中弹或修改玩法数值。

`TorchController.AnyCollision`原renderer/visibility ignored/Cell灯/douseVfx/碎片/动画两分支由主机远端请求及客机状态应用消费。host/offline本地命中仍调用原方法。前段spark/deployGoop/igniteGoop保原样，`BeamCollision`不hook；不能宣称beam/Goop全量同步。

## 实际实现

- 新`EtgMultiplayerTorch.cs`：原Start保存同Dungeon/id；唯一bullet调用transpiler，主机原生本地路径/客机typed请求；host查同物、按原两条件转换并发布，client按revision应用。没有任意邻居回退、冻结框架、字段缺失静默门或额外try/catch。
- `TorchApply`是原lit/doused两分支的单函数：原renderer/灯开关、Add/RemoveIgnoredRenderer、SpawnAtPosition保持keepReferences与spriteParent；原反向LastVelocity、归一化偏移、-30/30/0/0.5/1碎片参数；五类原动画终点不改。
- 新`EtgMultiplayerTorchWire.cs`：0x7D40B kind14，request7、state lit1/doused2；slot/id/revision、位置、damageTypes及velocity按固定字段。只在Mod边界Valid一次，内部Read/typed流转。Protocol226 / 0.226.0，无新opcode。
- `Environment`只补原queue typed字段、Admit Busy、执行后ledger/ACK、原stale Unknown和原0.75tick/clear。ACK按事务收，不因一条状态取消同物后续合法Water/Fire请求。
- 网络清理只清torchStates；Start-only活体表按Dungeon/销毁清理，原同层灯状态不伪重置。原tick周期重新发送当前状态，覆盖state早到与原网络清理后的恢复。

## 验证分层

测试`tests/test_torch_state.ps1`编入真实两新src、原TransactionLedger及Roslyn原Environment queue/pacer/ACK/identity方法；实际Harmony安装到手写native fake。`TorchStateTests.cs`执行真实产品TorchApply，不手抄产品当被测函数；fake只提供native边界，不是Unity方法。

首版runner漏抽原`EnvironmentAckTerminal`，六个变体compile1，运行未开始。这是夹具编译失败，不是产品full失败或负控检出；旧 `%TEMP%/etgm560-torch-clr-4010840bbc7140efb99e8be5e370d886/result.json` 与六compile日志保持FAIL。

补齐真实常量后的新r2：`%TEMP%/etgm560-torch-clr-r2-c3f3003474994ce3b67c2cee0c188692/result.json`。

| 切片 | compile / run | checks / failures / unexpected |
|---|---|---|
| 原产品 | 0 / 0 | 87 / 0 / 0 |
| 客机放行本地原状态 | 0 / 1 | 58 / 6 / 0 |
| 删除主机真实分派 | 0 / 1 | 74 / 9 / 0 |
| 删除Cell灯开关 | 0 / 1 | 87 / 2 / 0 |
| 允许不可重燃Sconce重燃 | 0 / 1 | 87 / 1 / 0 |
| 删除state revision顺序 | 0 / 1 | 87 / 1 / 0 |

正控分别核client原spark旁路不当地置lit→queue/ledger→host原状态分支→真ACK处理→client原可见状态；五动画终点、Sconce无重燃、DefaultTorch重燃再灭、碎片方向/参数、旧/重复state、未知id不借邻居、Start前state、同Dungeon网络恢复、旧Dungeon清理。负控是普通断言红，非异常/编译假红。

Cecil只读原bullet/beam各唯一AnyCollision及资格/原视效分支，不执行游戏体。fake NativeAnyCollision只变bool，host-local正控仅证明原函数/发布路径，不证明实际粒子/动画退休；wire/Mod/slowtick/clear有静态接线检查，不能代Unity、完整transport、真实光照/碰撞/Goop/四端生命周期。原生R1/R2未执行，未用WINDOW，N/T不适用。

唯一PR417 tool `c9be5d38` 显式本src，Plan/full各一次：397src/63PNG/18refs；full exit0、0错误73警告、retained=null、scratch自清。结果：`%TEMP%/etgm560-torch-plan-e84f3ac77b854b9e92fb9021828eee0c/result.json`、`%TEMP%/etgm560-torch-full-cb639e5914154ed285e711c2008a11f0/result.json`。构建记录基线是提交前`31323a06`，该次真实5src差异随后提交`38fd189a`，不是对原base空改动构建的借证。

独立Goodall核实际输入、真实Harmony/queue/Ledger、原视效分支与五普通负控有限接受；不把native fake参数断言当原资源生命周期。源码独立审的“应再次Valid/重放会重出视觉/前段先改lit”疑点，前两条按已知边界/同lit去重不成立；原OnEnterTrigger前段只有spark/Goop没有lit写，普通bullet无本地先行熄灭。未为这些条件猜测加guard或重复校验。

当前进度：已勾2/4（本轮+2），只S1/S2 STATIC/BUILD/CLR；R1/R2未验。worker两版未执行草案的过防御/接线错误已由主线程撤销，不把未跑的草案写成运行失败。

## 清理与边界

本轮首失败root的compile删除被执行策略拒绝，明确BLOCKED；不续删、不换法。旧#560拒绝树/旧临时root也不碰。r2独立审后核绝对范围、祖先/后代无重解析点、同用户与无活跃消费者，已删compile，保result和十二日志；Plan/full仅result。自有新候选树同步后退役。未启停游戏/Steam、未实机/部署/共享build/资源/存档配置、未推main/合并/发行/关票，不改规则或哈希回执工具。
