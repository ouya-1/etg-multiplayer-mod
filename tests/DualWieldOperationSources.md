# 双持操作号夹具（#1050）

基线 `cc9011c7`；产品提交 `9ac3ca57`。只修两手操作号的归属，不变 footer 长度、wire255、compat290/plugin0.290.0。接收端原已按手读取两个 ushort，不要求跨手操作号唯一；旧接收端可解释修复后的包。旧发送端仍有旧问题，不据此声称混用旧发送端也获修复。#225历史验收不改，charged残余不纳本次验收。

## 实际调用链和边界

`test_dual_wield_operation_temp.ps1 -Suite DualWield` 从当前源码或真实基线抽取完整 `WriteWeaponFooter`、`GunPhase`、`GunStateFlags`、`UpdateOperation`、`IngestWeaponFooter`、`IngestRemoteGunOperation`、`BeginRemoteGunOperation`、`StartRemoteReloadCasings`、`RemoteReloadCasingRoutine`，以及实际 queue/drain、`QueueReloadSceneEvent` 与相关 helper/字段。未替换产品方法体；字段声明按文件和 span 去重，多变量声明不重复注入；重载全部抽取。真实基线仅缺副手字段，按可选成员处理，不补新字段或新逻辑。

Unity数据类型直接复用 `WeaponPresentationTests.cs` 中 EtgMultiplayer 命名空间之外的类型，排除其旧 operation 无声桩及入口。该模型增加 animator clip 查询和 Gun.GetComponent 对模型 animator 的返回，允许实际 `RemoteGunClipFps` 读取12fps。新夹具提供实际队列调度的 IEnumerator 宿主和时钟；挂点、debris生成出口、DB、descriptor发送、0x77诊断相关资源查询仍是边界桩。统计实际 StartCoroutine 调度数及实际协程到达每枚 shell 出口的次数，不复制 op判定或弹壳延时逻辑。

footer由完整 writer 写出，再由完整 reader读入；不是手写 transport 字段片段。主手 operation 记录的连接/epoch/origin条件由有效 fixture身份满足。完整pose准入/传输、Unity池/动画/像素与原生输入未执行。scene测试直接调用真实捕获队列入口，验证字段隔离，不声称22/35资源拥有Spawn/Dig功能。

## 35／22输入依据

只读安装资源 `brave_resources_001`、`shared_auto_001`、`shared_auto_002` 的 PickupObjectDatabase及synergy数据：35 Green与22 Red互相配置DualWieldSynergyProcessor，synergy58 `#TRIGGERTWINS`；两者SemiAutomatic，冷却0.1/0.3秒、基础弹夹6，组合容量倍率1.5即9发。两者装填配置为6枚ShellCasing、第2帧，reload动画9帧/12fps，无reload clip、reload effect pool为空。35原始reloadTime为0.7秒、22为1.5秒。

原生源码只读依据（不复制入库）：

- `DualWieldSynergyProcessor.cs:121` 合法配对；`GunInventory.cs:267` 允许先交换主副手。
- `PlayerController.cs:8415` 独立处理副手、主手；每枪受自己cooldown控制，Shoot松开分别CeaseAttack。
- `Gun.cs:2936` 空仓进入该枪 `AttemptedFireNeedReload`；`:3214` 只装填该枪；`:2859`／`:4912` 已装填枪不会因下一次点击启动第二次普通reload。
- `Gun.cs:647` 副手AdjustedReloadTime继承主手。因此模型35主手、22副手都填0.7秒；反例依据不同耗弹速度/装填起点，而非同时装填后原始时长不同。
- `Gun.cs:5069` 的单个reload协程由 `hasLaunchedShellCasings` 保每次一次抛壳。

约0.14秒一次分离点击可先耗尽35的9发，22尚有弹。夹具从此后合法相位开始：t=0主手Reload、副手Fire；t=0.05副手Idle；t=0.20首批6枚已到出口；t=0.35副手再次Fire；t=0.55查看有无第二次调度/第二批；t=0.70主手结束；之后另一个主手reload应正常调度。时间是确定性模型输入，不是实机测得时序。完整Gun.Attack/Reload未在夹具中伪造或运行。

## 正反控

新夹具25项。候选预期全部通过；真实 `cc9011c7` 预期仅以下9项行为失败，其余16项通过。编译失败、ERROR、少跑/多跑断言、其他失败、超时均判执行失败，不作负控成功：

| 预期基线失败 | 精确观察 |
|---|---|
| twin-secondary-fire-keeps-primary-operation | 副手新Fire时主手op仍应为原reload值 |
| twin-secondary-fire-no-second-schedule | 同一主手reload总调度仍应为1 |
| twin-secondary-fire-keeps-reload-window | reload计数/起点不应重开 |
| twin-secondary-fire-no-second-six-shells | shell出口累计应仍为6 |
| fire-drain-keeps-secondary-operation | 主手captured fire不得改变副手op |
| later-secondary-edge-keeps-primary-operation | 下一包副手新phase不得污染主手，排除只保存快照修法 |
| scene-capture-keeps-secondary-operation | 主手scene递增不得改变副手op |
| primary-wrap-keeps-other-hand | 主手65535→1不得改变副手 |
| secondary-wrap-keeps-other-hand | 副手65535→1不得改变主手 |

正常另一次主手reload以增量检查调度+1、shell+6，避免基线前一缺陷污染对照。两手wrap各自跳零和稳定相位不再递增为对照。基线不存在副手字段时，fixture反射只跳过字段预置；其真实writer/UpdateOperation仍按原逻辑运行，不能用该预置分支制造负控结果。

## 待执行入口

实现者不运行测试。executor已完成DualWield候选25/0/0、真实基线精确9失败/16通过，两次编译均0错误/8警告，已结束不重跑。Presentation r1因缺pastSceneViewFlags、PastSceneWire及RestoreRemoteGhostFormMaterial产生11条CS0103，测试未执行；保留 `TEMP/etgm-dual1050-presentation-20261115-r1` 日志/结果，生成物已由runner清理。下列其余项待executor执行；各次使用不同的新建直接TEMP子目录，不运行旧hash runner、不增加旧mutation全套验收。

| 范围 | 入口及预期 |
|---|---|
| #1050（已结束） | `tests/test_dual_wield_operation_temp.ps1 -Suite DualWield`：候选25项＋真实基线精确9失败已完成，不重跑 |
| WeaponPresentation | 同一新runner `-Out <fresh-TEMP-child> -Suite Presentation`：r1编译失败保留，依赖修正后另用r2目录；复用当前旧fixture三文件全部原断言，只以PowerShell AST读取旧runner字面量members表，不执行其代码 |
| #1029 batch | `tests/test_gun_vfx_batch.ps1 -OutputDirectory <fresh-TEMP-child> -Suite Batch`：原73项与原基线语义；仅按实际UpdateOperation参数数目适配fixture调用，不改产品抽取体 |
| #1041 | 同上 `-Suite ReloadSceneDedupe`：原28项、`9bcf6f20`原5项负控；通过共享batch模型适配 |
| #1038 | `tests/test_life_orb_release_temp.ps1 -Out <fresh-TEMP-child> -NativeSource <external-LifeOrbGunModifier.cs> -CoreDirectory <BepInEx/core> -ParserDirectory <Roslyn-dir>`：原10场景；另独立Out加 `-Mutation OldRelease -ExpectRegression`，保8目标失败/2对照 |

LifeOrb的OldRelease仅替换原三个release成员，UpdateOperation仍取当前源码，故其footer wrapper直接传主手ref。WeaponPresentation旧members表增加可选副手字段，新入口原样复用；`test_weapon_presentation.ps1` 自身仍有历史hash/local流程，本轮禁止执行。新runner显式引用Framework System.dll/System.Core.dll，使用当前PowerShell Roslyn，不依赖独立树缺失的 `tools/sync_audit/bin`。

Presentation依赖修正仅增加模型内的 `PastSceneWire.ViewFlags.None` 字段和无操作 `RestoreRemoteGhostFormMaterial` 边界桩；该套不建立ghostMaterial，不断言Past/ghost材质恢复。新runner仅在Presentation分支将完整 `EtgMultiplayerPastSceneWire.cs`、`EtgMultiplayerProtocol.cs`、`EtgMultiplayerReliableStream.cs` 接入编译清单，不伪造wire枚举/功能。这三个源码副本登记进原有TEMP清理清单。原断言和产品成员不删改，不作为Past验收；DualWield分支排除EtgMultiplayer命名空间，两个新增模型成员及三份依赖均不进入已结束的DualWield输入。本次修正尚未编译或执行。

新runner只在新建TEMP目录生成源码/exe，记录编译/执行日志与span列表；finally先检查绝对路径、祖先重解析点、所有者和实际进程消费者，仅逐个删除本次登记的源码/exe，不递归删除，不触碰local、游戏或插件。日志/spans/result保留。未使用WINDOW，无采样N/T。完整插件编译仍由lead/executor另行安排，不由此runner启动。
