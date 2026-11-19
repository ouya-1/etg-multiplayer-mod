# #1268 矿洞鼠层隐藏盖板

基线`a0ce3631`。当前进度：已勾 3/3（本轮 +3），仅源码/离线条件。PR1271已合入main，Issue按源码合入关闭、实机未验；全部共享接线与三房迟建恢复位置补口完成。最终526/0和新增2负控、既有5负控、542源组合编译及独立静核有限接受。[证据](evidence-five-sync-20261119/rat-trapdoor/verification-r3.md)。未部署、未用WINDOW。原6个夹具编译FAIL保留；以下待接/待执行段落为实现阶段记录，当前结果以此段为准。

## 反驳核实

- CodeGraph 定位 `ResourcefulRatMinesHiddenTrapdoor` 后核原文：`UpdatePlayerPositions`只读 `GameManager.AllPlayers`，要求盖板内、grounded/flying、非ghost、Velocity非零。`EtgMultiplayerMod`创建远端ghost时只加Renderer/Filter/tk2dSprite，没有PlayerController，未找到补偿挖掘路径。
- 原生 `LateUpdate`用4096像素红值和RevealPercentage计算平均，超过0.33后启动 `GraduallyReveal`；完成后下一帧解除Lock.Suppress，再由已解锁分支Open。不能仅广播最终开门来替代客机输入。
- `Open`实际调用 `Dungeon.AddRuntimeRoomCluster`，传矿车房及两个秘密房、相对坐标(0,0)/(73,17)/(73,36)、RAT_HALLWAY灯光，然后赋坑洞目标、动画与延时fallingPrevented。`DungeonLayout`只接生成期GenerateDungeonLayoutDeferred；现钻机/眼球路径没有接这个三房调用。
- 原生cluster原点为(data.Width+6,6)。仅令各端各自Open会随既有运行时房间宽度而错位；回放需携主机原点。新增窄transpiler只替换此方法第一次Width读取及数组扩容调用，回放外保持原生。
- `SoftUpdateRadius`和goop写dirty=true，LateUpdate成功SetPixels/Apply后原文没有清零。现窄transpiler在实际Apply成功后清dirty；不是已证帧卡顿根因。
- `PlayerController.DoConsumableBlank`直接调用盖板OnBlank；既有blank重放只调用Silencer，故客机此回调必须上行。远端blank应用保留该盖板所属房间，不借主机BestActivePlayer所在房判断。爆炸仍走原生OnNearbyExplosion的距离、增量和0.3上限。

## 通道与行为

固定既有 `0x7D` / environment kind **19**，不更改TransportPolicy，不假定可靠。compat323由主控统一处理。本分支未触碰Environment、Floors、Mod、Protocol、World、Session或短状态。基线BigShotgun已使用kind18，RatMaze分配由主控协调。

客机仍执行真实UpdatePlayerPositions的所有业务条件和dustup，截获SoftUpdateRadius参数，把同像素非负增量合并，每0.1秒按最多128项提交；一次1064字节，含原40字节头。客户端不自行推进权威遮罩/Reveal/Open。原生UpdateGoopedCells在独立本地采样颜色数组运行，已见goop按256个4×4单元压成32字节请求；主机合并白色像素。blank与有本地玩家来源的explosion使用独立事务请求。主机自己的原生挖掘、goop、blank/explosion保持原调用路径。

**爆炸来源修正（静态发现，未执行）：** 首个实现的客户端OnNearbyExplosion无差别上报存在真实重复路径。`RocketSync.ApplyRocketLanding`在客机复制ExplosionData并为本地玩家伤害调用真实Exploder；原生HandleExplosion在yield之后无条件遍历AllRatTrapdoors，故damage=0也不能防回调。环境Break重放也可能在同步replayingEnvironment标记复位后才到该回调；不能只在回调检查这个短标记。现入口复用 `PlayerExplosionSourceCurrent(activePlayerExplosionSource)`，只允许已由现役PlayerExplosionDamage记录的本地玩家弹药爆炸上报（ExplosiveModifier、MatterAntimatter、CerebralBore）；该来源经ScopedNativeIterator穿过yield。主机Rocket/世界爆炸回放无此来源，客户端既不自行加揭示也不上报；其结果跟随主机state。普通敌爆炸和远端弹药表现路径仅SpawnVFX，不调用Exploder。两个不同的主机/本地玩家爆炸仍各加一次，不按空间/时间窗口吞并。未归属到现役来源记录的客户端独有爆炸不据此宣称覆盖，仍需专项溯源；本轮没有新增爆炸归属框架。

主机继续执行原生阈值、GraduallyReveal、锁和Open。遮罩按16块×256像素编码，每像素两字节：红色揭示值、原goop的G/B值；A恒为原生1。红值最多半个byte量化误差，**只有渲染镜像量化**，主机阈值仍用原生float。状态包552字节，含Reveal、锁显示、Open、主机三房原点；仅变化块按0.1秒发布。另每轮完整快照每tick最多2块，16块发完等3秒重播；丢块由后续快照恢复。每块独立seq处理重复/乱序，元数据保留最新seq。客机同一tick最多一次纹理上传，不因重复包重复Apply。

NORMAL锁继续由DoorLock原事务处理，调用原生钥匙消费；本切片不ForceUnlock、不替代扣钥匙。权威Open只重放三房创建，不改其他人的钥匙。三房内RESOURCEFUL_RAT咬痕钥匙保留原生个人道具消费。坑洞与悬停掉落沿用原方法；后续换层仍由现HiddenFloorEntry/Floors规则约束。

## 主控精确接线

以下是必须合入的接线，不是本分支已经做完的动作。

1. **安装**：在Mod现安装入口加入 `InstallRatTrapdoorHooks(harmony);`，与环境/DoorLock安装同生命周期，恰好一次。
2. **完整性校验**：Mod `IsCompletePacket` 的 `case MsgEnvironmentState`，在原 `data.Length == 40` 前分流：`data.Length >= RatTrapdoorWire.Header && data[25] == RatTrapdoorWire.EnvironmentKind` 时返回 `RatTrapdoorWire.Valid(data, ProtocolRevision)`。校验仅在既有接收边界做一次；新Read不重复校验。World外层epoch/floor/origin及0x7D路由保持。
3. **请求入队**：Environment `HandleEnvironmentRequest` 的长度门允许kind19变长包（仍需>=40、当前revision）；增加 `bool ratTrapdoor = packet[25] == RatTrapdoorWire.EnvironmentKind;`。kind19要求 `packet[24] != RatTrapdoorWire.State` 且 `packet[5] == connection.assignedSlot`。id/txn/x/y仍在8/12/16/20，无需新字段。
4. 上述入队方法里，kind19从普通status白名单、kind上限、`status == EnvironmentTrapRequest && kind != EnvironmentTrap ...`、普通damage判定及 `EnvironmentRequestAnswersWithoutWork` 分流中豁免；`damage`对kind19取0。现ledger重复/旧事务ACK、队列容量、epoch/floor/connectionGeneration照用；`ledger.Admit`的Busy种类加入ratTrapdoor。
5. **请求执行**：`TickHostEnvironmentRequests`的失效请求ledger.Update名单加入kind19；正常分派增加kind19分支：

```csharp
byte answer = ApplyRatTrapdoorRequest(RatTrapdoorWire.Read(request.packet));
if (answer == EnvironmentAckBusy && Time.unscaledTime - request.receivedAt < EnvironmentRequestTotalTimeout)
{
    queue.requests.Enqueue(request);
    pendingHostEnvironmentCount++;
    queue.connection.environmentInFlight++;
    continue;
}
if (answer == EnvironmentAckBusy) answer = EnvironmentAckUnknown;
queue.connection.environmentLedger.Update(request.txn, answer);
SendEnvironmentAck(request.source, answer, request.txn, BitConverter.ToInt32(request.packet, 8), 0f);
```

6. **状态接收**：`HandleEnvironmentState`在40字节长度门前：确认IsClient且kind19后，仅允许 `packet[24] == RatTrapdoorWire.State`，调用 `HandleRatTrapdoorState(RatTrapdoorWire.Read(packet)); return;`。否则不能把请求码误作state。镜像接收可先于场景binding；真正纹理/房间操作延后到tick。
7. **tick/reset**：`TickEnvironment(float dt)`在session/EnvironmentSceneReady门后、0.75秒timer早退之前调用 `TickRatTrapdoors(dt);`；`ClearEnvironmentState`调用 `ClearRatTrapdoors();`。现DispatchEnvironmentRequest、TickEnvironmentSends、TickEnvironmentRequests、ACK路由原样复用，保其节流、重发、事务去重和超时。客户端floor恢复期间沿用当前环境入口暂停条件。
8. **版本**：兼容号统一323；wire byte仍255，本分支不另改。0x7D仍State/UnreliableNoDelay；不需单独可靠delivery。迟到重连靠周期完整snapshot，客户端动作靠现事务ACK/retry，断线超时不声称无限保留。

## 独立执行入口

执行者在集成树使用PowerShell7 `-NoProfile`，每次输出用新的TEMP直属子目录：

```powershell
pwsh -NoProfile -File tests/test_rat_trapdoor.ps1 -SourceDirectory src -OutputDirectory "$env:TEMP/etgm-rat-trapdoor-baseline-20261119"
pwsh -NoProfile -File tests/test_rat_trapdoor.ps1 -SourceDirectory src -NegativeControl dirty-not-cleared -OutputDirectory "$env:TEMP/etgm-rat-trapdoor-dirty-20261119"
pwsh -NoProfile -File tests/test_rat_trapdoor.ps1 -SourceDirectory src -NegativeControl drop-client-dig -OutputDirectory "$env:TEMP/etgm-rat-trapdoor-dig-20261119"
pwsh -NoProfile -File tests/test_rat_trapdoor.ps1 -SourceDirectory src -NegativeControl skip-client-open -OutputDirectory "$env:TEMP/etgm-rat-trapdoor-open-20261119"
pwsh -NoProfile -File tests/test_rat_trapdoor.ps1 -SourceDirectory src -NegativeControl local-cluster-origin -OutputDirectory "$env:TEMP/etgm-rat-trapdoor-origin-20261119"
pwsh -NoProfile -File tests/test_rat_trapdoor.ps1 -SourceDirectory src -NegativeControl replayed-explosion-reported -OutputDirectory "$env:TEMP/etgm-rat-trapdoor-explosion-20261119"
```

夹具运行时直接读取主仓decompiled方法，用Roslyn编译原生ref-local语法，不手抄业务分支。原生LateUpdate/挖掘/blank/explosion/goop/渐显/Open/三房创建/房间出口连通/坑洞/延迟落坑/Interact实际进入真实Harmony installer。覆盖主机原生挖掘、客机独自挖到揭示、客机goop、主机异房的客机blank、两种钥匙分支、动态三房坐标、重复/乱序/迟到与dirty停挖；5个负控应分别命中脚本登记的FAIL标签。爆炸夹具提取现役CapturePlayerExplosionSource/PlayerExplosionIteratorPostfix/PlayerExplosionSourceCurrent及原ScopedNativeIterator，检查来源跨yield保存/恢复、无来源回调不上传及独立本地玩家爆炸仍上传；yield回调本身是endpoint，没有在该夹具执行完整Rocket/Exploder。

UI/GPU/材质渲染、原型房间内容填充、灯光/facewall、pathfinder、动画、协程等待是endpoint；没有像素/时序判定。夹具的网络是显式传包，**没有执行共享Environment队列/事务账本/ACK/世界信封、DoorLock网络扣款或真实Steam**。主控接线仍需集成编译及独立静核，必要补接线验证；不将本夹具当真实双端或网络无丢失证明。本次未生成测试输出，清理不适用。

## 三房迟建后的挂起恢复续接增量

在已冻结交执行的 `6146e897` 上追加，不改写既有执行记录。执行者此前基础及5负控均因灯光桩参数不匹配而编译失败，不能算有效负控；`6146e897` 已单独修正该桩。后续执行结果由主控归档，本增量没有运行测试或编译。

独核指出原 `Reconnect.worldReady` 不等待鼠三房，`RestoreClientJournalTransaction` 在缺目标 FLOOR cell 时记录 `positionPending`，成功提交后保留 `pendingTeleporterJournalPosition`。原鼠盖板镜像仅建房，没有接回这一位置。真实续接方法名为 `RestoreTeleporterJournalPosition`，不是 `RestorePendingTeleporterJournalPosition`。

现为已安装的 `Dungeon.AddRuntimeRoomCluster` 增加窄 postfix：只在鼠盖板权威回放作用域内，且挂起目标格是 FLOOR、其 `parentRoom` 属于本次实际返回的三房列表时，调用现役恢复协程。三房数组、连通、贴图及 pathfinder 的原生创建均已返回；协程沿用0.25秒等待和 `TickTeleporterJournalPosition` 对会话、epoch、楼层、DungeonData、原玩家及等待期间XY位置的检查。其他动态房间目标、墙体缓冲格不消费；重复Open快照不再建房，也不会重复续接。未改共享恢复门、未新建恢复归属框架，无新增共享接线。

增量夹具提取原提交方法的完整位置判定分支及成功挂起安装语句，原样执行现役检查和恢复协程。用已有正常goop揭示、NORMAL钥匙消费后产生的权威Open快照，分别恢复矿车房和两个秘密房的挂起坐标，检查实际Warp端点、所属房、pending清除及一次持久化端点；另覆盖重复包、其他动态房目标、墙体缓冲格，以及等待中epoch/楼层/data/玩家/XY移动/pending撤销。完整事务身份准入、库存提交和恢复握手没有执行；地板格填充、Warp、持久化IO及协程调度是明确端点，不以三房晚建本身冒充玩家恢复。

独立执行者取本增量后可用新输出目录运行，旧5负控仍保留；新增两个负控：

```powershell
pwsh -NoProfile -File tests/test_rat_trapdoor.ps1 -SourceDirectory src -OutputDirectory "$env:TEMP/etgm-rat-trapdoor-journal-baseline-20261119"
pwsh -NoProfile -File tests/test_rat_trapdoor.ps1 -SourceDirectory src -NegativeControl skip-journal-resume -OutputDirectory "$env:TEMP/etgm-rat-trapdoor-journal-skip-20261119"
pwsh -NoProfile -File tests/test_rat_trapdoor.ps1 -SourceDirectory src -NegativeControl journal-any-room -OutputDirectory "$env:TEMP/etgm-rat-trapdoor-journal-room-20261119"
```

`skip-journal-resume` 精确预期 `FAIL rebuilt rat room resumes the actual pending journal position`；`journal-any-room` 精确预期 `FAIL rat cluster leaves another runtime room journal pending`。只有编译成功、退出1且命中登记业务FAIL才算负控有效。当前进度仍0/3（本轮+0），未用WINDOW。
