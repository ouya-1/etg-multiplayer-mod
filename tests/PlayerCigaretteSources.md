# 第11轮 #662 香烟203：专属候选与接线

基线 `2a504029`，初版提交 `09677706`，分支 `review/r11-smoke-20261126`，指定 worktree `C:/Users/admin/AppData/Local/Temp/etgm-r11-smoke-20261126`。本轮按用户授权修独立静核退回的正常落坑材质和批量断连两处阻断；Session只改ClearRemotePlayers方法的一行，其他共享接线由主线持有。主线冻结 `abb8a8e0`，PR1680仍WIP，统一compat368/wire255，本票不改版本、不push、不改票。#662原S1/S2/R1/R2四项均保留，原0/4未改，无游戏、Unity、Wwise、Steam执行，未用WINDOW，N/T不适用。初版197/0、主线既有607源构建及旧失败均保留，不代表覆盖本次两处反例。

## 两处退回补修与独立执行入口

已读独立 `enemy-static-review-20261126-a1/review.md` 和 `smoke-twofix-wip-review.md`；后者定点静核认为源码已闭合，未代替独立执行。真实烟头prefab及四帧basis均为material0；collection有五个同atlas材质，纹理相同不代表材质身份唯一。当前正常抛出至落坑链保持basis0，不另增理论guard。

捕获实际运行材质的落坑shader位、renderQueue、浮点_OverrideColor、atlas绑定及texture scale/offset；以同纹理找回原basis，而非将未找到的实例一律改成0。观察端建独占材质，复制basis后应用这些实际字段。ApplyRoot拒绝只影响root，独立smoke和完整帧序列仍消费。ClearRemotePlayers在清表前遍历旧slot清view，保留本机cigaretteSources。

新ProductPath：`%TEMP%/etgm-r11-cigarette-return-build-20261126-a/EtgMultiplayerMod.dll`。604源完整构建0错48警、18真实引用。607源主线组合复编译交Harvey，不以此604源结果替代。完整更新闭包235/0；具名Pitfall39/0、Disconnect19/0。四个新负控均编译成功后运行exit1：LegacyPitfall39/6、RootRejectBlocksSmoke39/1、PitfallTextureOff39/1、BulkClearOff19/2。旧九项mutation未重跑。

结果目录均为TEMP直接子目录，`result.json`记录命令退出码、源码依赖、提取成员及cleanup：`etgm-r11-cigarette-return-build-20261126-a`、`return-all-20261126-a`、`return-pitfall-20261126-a`、`return-disconnect-20261126-a`，以及`return-<小写新mutation>-20261126-a`；所有缩写的return-*目录均带`etgm-r11-cigarette-`前缀。新资源输出为 `etgm-r11-cigarette-resources-15c7a99c8b6d4b12a9d5f1b797be4d00/resources.log`，确认原atlas PPtr与ST；16项原资源检查仍成立。

```powershell
$work = 'C:/Users/admin/AppData/Local/Temp/etgm-r11-smoke-20261126'
$product = 'C:/Users/admin/AppData/Local/Temp/etgm-r11-cigarette-return-build-20261126-a/EtgMultiplayerMod.dll'
& "$work/tests/PlayerCigaretteOffline.ps1" -ProductPath $product -Case Pitfall
& "$work/tests/PlayerCigaretteOffline.ps1" -ProductPath $product -Case Disconnect
& "$work/tests/PlayerCigaretteOffline.ps1" -ProductPath $product -Case Pitfall -Mutation LegacyPitfall
& "$work/tests/PlayerCigaretteOffline.ps1" -ProductPath $product -Case Pitfall -Mutation RootRejectBlocksSmoke
& "$work/tests/PlayerCigaretteOffline.ps1" -ProductPath $product -Case Pitfall -Mutation PitfallTextureOff
& "$work/tests/PlayerCigaretteOffline.ps1" -ProductPath $product -Case Disconnect -Mutation BulkClearOff
```

夹具提取真实decompiled FallIntoPit、FadeToOverrideColor、HandleOverrideColorFade、PIT_DEPTH，在纯CLR材质克隆/渲染属性/地形/协程边界中产生普通非水坑输入，原材质实例确实不在collection数组，再经真实capture/wire/visual消费；非零atlas索引只是另一个离线绑定变体，不冒充本机203的basis。另提取实际ClearRemotePlayers运行，构造远端末终态丢失、源已退表、本机source仍在、恢复无旧源可重述的反例。Mono.Cecil被动核DropConnection→ClearRemotePlayers→ClearPlayerCigaretteSlot和真实FallIntoPit的材质调用链；没有执行游戏程序集或Unity。新scratch已按owner/reparse/consumer检查清理，没有新清理拒绝。原版和d继续作为已有独立输入保留。

## 实际来源、可见性与各自终点

- 仅在 `SpawnObjectPlayerItem.DoSpawn(PlayerController,float)` 正常完成后捕获 `spawnedPlayerObject`。限定真实203、IsCigarettes及本机所属玩家；不调用DoEffect、DoSpawn、原丢物、伤害、奖励、点火或声音。
- 从该对象的 `CigaretteItem.smokeSystem` 直接取得真实独立烟迹；不从children猜，不从item active状态生成，不再模拟抛物轨迹。
- `RootAlive`只由Unity对象存在决定；`SmokeAlive`由Unity对象存在或该次真实池引用尚未归还决定。`activeInHierarchy`与renderer.enabled只决定各自Visible；emission.enabled单独记录。隐藏和停发不终结源。
- `PlayerCigarettePoolReference`只挂到真实源烟迹。沿用现有 `EnemyVfxPoolReference.OnDespawned` 的真实池消息口径：回调即时清该源Smoke引用并解除绑定。没有OnDisable回收。`PrefabPool.DespawnInstance`在归池时BroadcastMessage该消息，随后才停用对象。非池对象Destroy走Unity null。归池对象后续复借不会被旧实例重新采到。
- 原 `CigaretteItem.OnHitGround`关emission并停止root animator；实际DestroyOnGrounded=false，保持末帧及root。原 `ParticleKiller.Update`先等自然尾粒子耗尽，再连续30空粒子帧Despawn烟迹；本候选只读取实际粒子集合与真实终点，不重算30帧或设置5秒钟。
- root与烟迹按各自终点退场；正常换层/会话结束清本floor表现。源烟迹逐粒子采GetCurrentColor/GetCurrentSize、位置、旋转、seed与实际寿命；观察端用暂停的SetParticles显示，所有发射由源负责，尾粒子alpha不由接收端再次套寿命曲线。
- 观察端root仅新建tk2dSprite，烟迹仅新建ParticleSystem/Renderer；使用203原资源的collection、material和renderer设置。没有复制CigaretteItem、ParticleKiller、Debris、碰撞玩法或声音。

## 资源证据

`PlayerCigaretteResources.py`使用现有 `%TEMP%/unitypy_site13` 的UnityPy1.25.4，只被动读取安装的brave_resources_001/shared_auto_001/shared_auto_002，不导出资源。

真实链：PickupObjectDatabase.Objects[203] → item `363744058481392433` → Cigarette GO `-1000920614940053242` → smokeSystem CigSmokeTrail GO `-7761247807201826090` → ParticleSystem `-3223277262483372969`。`InitialModule.maxNumParticles=1000`是本机资源实值，wire边界和1000粒子/32片用例据此取值，没有另裁显示数量。

最新资源检查16项全成立：烟头无序列化Debris、DestroyOnGrounded=false、air/spark为空、clip49 `cig_loosey_fling`四帧496/497/494/495均无collider、无材质override；烟迹scalar billboard、simulationSpace=World、无纹理动画、Sprites/Default、独立deparent、未启用5秒timer。

资源输出：`%TEMP%/etgm-r11-cigarette-resources-3de92d4e1c344f55905ffb099f33e718/resources.log`。

## 主线精确接线

主线已确认预留 `0x68` State/UnreliableNoDelay 和 `0x69` Event/ReliableNoNagle；Meduzi使用0xC7，无冲突。本worktree不自行升版本。

| 共享位置（按基线同名纸箱接线定位） | 主线需要加入 |
| --- | --- |
| Mod的Harmony安装，InstallPlayerCardboardHooks附近 | `InstallPlayerCigaretteHooks(h)`；它只安装DoSpawn postfix，归池由具名Mono回调观察 |
| Mod.Update，TickPlayerCardboard附近 | `TickPlayerCigarette()`；须在正常会话/换层推进中每帧调用 |
| Mod.IsCompletePacket | 两opcode均 `return PlayerCigaretteWire.Valid(data, ProtocolRevision);` |
| World.IsWorldPayload | 加入StateMessage与EventMessage，作用域沿用floor；不加入RunScopedTypes |
| World.HandleWorldPacket，PlayerCardboard上行附近 | 两opcode调用 `HandlePlayerCigaretteUplink(packet, connection)`，保留现有ready/recovery/世界信封入口 |
| Mod.HandlePacket的已验证世界下行派发 | `if (IsClient) ReceivePlayerCigarette(data)`；主机本地消费者已由上行处理 |
| TransportPolicy正式表 | `Row(0x68, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "PlayerCigaretteWire.StateMessage")` 和对应0x69 Event/ReliableNoNagle行 |
| 已有断连/同槽身份替换的RetirePlayerCardboardGhost位置 | `ClearPlayerCigaretteSlot(slot)` |
| Session.ClearRemotePlayers批量断连 | 在remotePlayers.Clear前按旧Keys逐slot调用ClearPlayerCigaretteSlot；本补修只修改该方法这一行 |
| ClearPlayerCardboardGhosts所在会话清理，以及真正的楼层清理入口 | `ClearPlayerCigarette()`；Tick在IsLoadingLevel也会清，显式清理确保两帧间完成的场景替换不留下旧floor状态 |
| Protocol/Mod版本 | 由主线统一compat368/wire255及产品版本；本候选保基线常量 |

上行核槽位/现有origin binding，主机本地显示后以原binding中继其余玩家；接收按slot、binding、实例号绑定。已有世界信封处理session/epoch/floor。两通道分别重组，完整帧再共用实例序列排序；较新但缺片的State不能挡住已收齐的可靠退场Event。

## 线格式

header28：magic@0 u32、type@4 u8、slot@5 u8、wireRevision@6 u8、reserved@7、instance@8 u32、sequence@12 u32、sourceTick@16 u32、bodyLength@20 u32、chunk@24 u16、chunks@26 u16。

body160：初版body124的独立alive/visible/emitting/playing与flip等flags、root运行层/排序/实际sprite、clip与帧、basis纹理绑定索引、世界pose、spriteScale/Height/RGBA、smoke世界pose/运行层/排序/simulationSpace/粒子数保持原偏移；新增Pitfall位512、renderQueue@124、浮点OverrideColor RGBA@128、textureScale@144和textureOffset@152。粒子区改从160开始，每粒子仍36B：position3f、当前size、rotation、startLifetime、remainingLifetime、当前RGBA、seed。每片最多1136B主体；28B头+36B现有信封后≤1200。实际1000上限下仍32片。新建/源开关变化/终点发送完整Event，其余完整State；不使用hash、固定生存钟或自动重发射。

## 初版命令与结果（保留，不覆盖新反例）

所有命令通过 `C:/Program Files/PowerShell/7/pwsh.exe`、login=false执行。测试只运行隔离的托管边界模型与Mono.Cecil被动元数据读取；不加载执行游戏/Unity程序集。

```powershell
$main = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/multiplayer_mod'
$work = 'C:/Users/admin/AppData/Local/Temp/etgm-r11-smoke-20261126'
$candidate = 'C:/Users/admin/AppData/Local/Temp/etgm-r11-cigarette-build-20261126-d/EtgMultiplayerMod.dll'
& "$main/tools/build_review_candidate.ps1" -PlanOnly -SourceDirectory "$work/src" -OutputDirectory "$env:TEMP/etgm-r11-cigarette-plan-20261126-b"
& "$main/tools/build_review_candidate.ps1" -RetainCandidate -SourceDirectory "$work/src" -OutputDirectory "$env:TEMP/etgm-r11-cigarette-build-20261126-d"
& "$work/tests/PlayerCigaretteOffline.ps1" -ProductPath $candidate -OutputDirectory "$env:TEMP/etgm-r11-cigarette-normal-20261126-f"
```

这些目录已存在；重新运行须用新目录或省略OutputDirectory。PlanOnly604源过；full604源0错48警，18真实引用类型绑定成功，保独占候选。正常真实实现闭包197项0失败，涵盖隐藏恢复/透明变化、各自终点、1000粒子分片乱序、source绑定、复借、重复使用、主机中继、换层清理和跨通道退场。Cecil核实际DoSpawn、落地原逻辑、Despawn/池消息及产品类型绑定，不调用它们。

原版另从未改的主仓src构建600源0错48警，输出 `%TEMP%/etgm-r11-cigarette-original-20261126-a`；Original模式先被动核该真实原版DLL没有本票source/consumer，再运行未接线基线。7项中目标1失败，属预期负控，不是运行原版游戏。命令为同夹具 `-Mutation Original -ProductPath '<原版目录>/EtgMultiplayerMod.dll'`。

有效mutation均先编译成功，再要求运行断言exit1命中特定行为；编译错或异常exit2不算有效负控：NoCapture、MissingSmoke、WrongResource、GroundKillsRoot、RawAlpha、LoseOrigin、InactiveEnds、PoolReferenceOff、MixedLaneAssembly。命令为同夹具 `-Mutation <名称> -ProductPath $candidate`。详细数目和输出路径见本轮TEMP下对应result.json。

最终负控输出统一为 `%TEMP%/etgm-r11-cigarette-control-<小写mutation>-20261126-c`：NoCapture10/1、MissingSmoke17/2、WrongResource10/1、GroundKillsRoot185/3、RawAlpha197/2、LoseOrigin197/1、InactiveEnds32/1、PoolReferenceOff203/4、MixedLaneAssembly197/1（检查数/目标失败数，全部negative-control-rejected）。原版最终输出为 `%TEMP%/etgm-r11-cigarette-original-control-20261126-b`。

旧失败保留：normal-20261126-a的139项/3失败来自夹具浮点精确比较和fake Unity Destroy未传播component销毁；修正后另跑，不改旧日志。control-inactiveends-20261126-a出现两条目标失败后exit2/无summary，未收作有效负控；修正夹具提前报告后另跑。最早NoCapture/RawAlpha外层批调用误把预期child exit1当调用失败，实际result.json已记negative-control-rejected，后续批调用按脚本成功状态处理，原日志保留。

## 边界与清理

这些结果只证明实际源码可编译、隔离托管链路与被动IL/资源绑定。真实发收/同tick出现、shader像素、Unity粒子自然耗尽、正常难度双端/Steam/异地四端和全流程均未验，不补勾S1/S2/R1/R2。初版active/池复借修复及本次落坑/批量断连补修分别记录；最终提交静核和主线607源组合执行由独立工作者接续。

新TEMP夹具scratch经绝对路径、祖先/后代reparse、owner与进程consumer检查后由现役OfflineFixture清理；owner为BUILTIN/Administrators合法。最终只读盘点确认build-a/b/c/d及original-a五个目录均为TEMP直接子目录、owner为BUILTIN\Administrators、无祖先/后代reparse、0活跃consumer，compile scratch均已移除。原版输入与最终d候选继续保留，轻量结果和失败日志保留。

清理BLOCKED：执行策略拒绝了删除本轮过期build-a/b/c三个DLL的命令，仅返回“blocked by policy”，该命令未执行。三份过期DLL因此仍在，未换入口重试；不是产品FAIL或测试通过。记录在 `%TEMP%/etgm-r11-cigarette-build-20261126-d/cleanup.json`。保留 `%TEMP%/unitypy_site13` 依赖和本worktree，不碰local、旧拒绝目录或.codegraph。
