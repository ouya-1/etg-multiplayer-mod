# #527 战斗旗帜来源与交接

2026-11-26，第十三轮。基线 `5013d2a6`，隔离树 `etgm-r13-banner-20261126`、分支 `review/r13-banner-20261126`。启动核 cwd/Git根/HEAD/clean、PS7.6.5实际 `-NoProfile`；父游戏目录AGENTS不存在，遵守已提供规则。主仓CodeGraph只作导航后回实际源码；完整读取主线提供的 #527 body及4条full_comments。仅本旗专属文件；不改共享Mod/World/Session/Protocol/Policy、版本或票面，不push。S1/S2的共享接线与独立检查交主线，R1/R2未执行，原0/4不在本编辑树改勾。

## 产品与来源

- 原生 `decompiled/BattleStandardItem.cs`：Pickup→EngageEffect实际登记root；Update每10帧失父重建、fall只隐藏、恢复显示、IsBackfacing切34/60并Y±0.25、FlipX反转X、END_TIMES撤除/恢复；Drop/OnDestroy→DisengageEffect。采私有 `m_instanceOverhead` / `m_instanceOverheadSprite`，仅真正529；背包枚举只定位对象，存在性完全由真实引用决定。没有旗时不按装备卡、枪aim或level override推造。
- `PlayerController.RegisterAttachedObject/DeregisterAttachedObject`、`HandleAttachedSpriteDepth`、`IsBackfacing`和 `tk2dSpriteAttachPoint.UpdateAttachPointTransform`、`tk2dBaseSprite.UpdateZDepthAttached`：真实jetpack挂点、roll锁定朝向、附着Height与最终Z。生产只在真实PlayerController.LateUpdate的Harmony postfix采本人；不执行远端Pickup/EngageEffect/原生PlayerController，不改1.5/1.8增益。
- 当前资源只读UnityPy1.25.4：database Objects[529]→BattleStandardItem，OverheadVFXSprite→BattleStandardAttachment，root只有Transform；唯一child只有Transform/MeshRenderer/MeshFilter/tk2dSprite，无动画/玩法。collection `2970343435019116206`，34=`battle_standard_001`、60=`battle_standard_back_001`，局部(-0.375,-0.25,-0.25)，无材质override。资源脚本10项全过；没有复制游戏资源入仓。

消费端每次Tick从**当前最终body.Collection.GetAttachPoints(body.spriteId)**取jetpack定义。专属anchor使用原生 `position * body.scale`、`scale=body.scale`、`angle * sign(scale.x)*sign(scale.y)`；叠加源真实sprite相对root.parent的局部位移/旋转/缩放。身体帧或服装collection在下一旗包之前改变也更新anchor；没有重新按角度算旗正反。真实失父且原生尚未重建的短段，包标无Attached并使用实际世界姿态，重建后恢复anchor。

层深只复制一次：源记录 `r=(sprite.z-body.z)+s*(sprite.y-body.y)`，其中perpendicular时s=1，否则s=-1；这是原生最终附着Z去掉挂点Y投影后的残差，含已经计算好的Height。消费端 `z=currentBody.z+r-sCurrent*currentDeltaY`，只换成当前挂点的Y投影。**不再减Height、不AttachRenderer、不调用UpdateZDepth**，sprite `ignoresTiltworldDepth=true`；Height字段保实际值。测试用非零Height/原生深度方法及新身体帧/服装变化反证二算。

## wire与主线接线

主线分配 **0x26 State**，别名 `MsgPlayerBattleStandardState = PlayerBattleStandardWire.Message`；不使用0x28。统一compat370/wire255由主线维护。本树协议仍基线369，仅新增合同。

0x26为floor-scope State完整快照。opcode policy/delivery/audit由主线注册；本线没有声称当前policy表已有0x26。header20B：magic、opcode、slot、revision、flags、sequence、sourceTick、instance。无实例20B，flags/instance=0；有实例92B，加sprite/layer/sorting、局部pose、spriteScale、Height、RGBA、depth residual。6个flag为Present/Visible/FlipX/FlipY/Perpendicular/Attached。解包入口一次Valid检查长度、版本、slot、flags、34/60和有限数值，内部ReadValidated不重复验包。

真正存在时按ProjectileSnapshotInterval发送；存在状态变化不等采样闸，首个原生LateUpdate postfix立即发。**never-active不创建/发送空byte[]**；存在→不存在立即20B终点，之后仅按现有GameplayHeartbeatInterval=1秒重述，丢一个终点仍可收敛。没有新增可靠事件/租约/watchdog。Capture返回值类型Frame，不分配空状态对象。采样seq保持单调，接收按来源binding归属拒旧序列；Host中继保原来源binding。

主线接线清单（主线已报告接入，本树不编辑共享文件）：

1. Harmony安装 `InstallPlayerBattleStandardHooks(h)`；采集由其PlayerController postfix负责，不另从插件Update采一次。
2. 最终TickGhosts/身体姿态和可见性完成后调用 `TickPlayerBattleStandard()`。
3. shape：`PlayerBattleStandardWire.Valid(data, ProtocolRevision)`；floor allow/uplink gate加入Msg别名；主机 `HandlePlayerBattleStandardUplink(packet, connection)`，客机 `ReceivePlayerBattleStandard(data)`。继续用现有envelope的session/floor/binding校验。
4. 单槽ghost退休、丢弃连接及binding替换：`ClearPlayerBattleStandardSlot(slot)`（传合法0..3槽位）；全会话/楼层重置：`ClearPlayerBattleStandard()`。远端slot-only清理不重置本人采样历史。
5. Policy/audit登记0x26 State快照；统一compat370/wire255并跑opcode可达性。不能仅安装postfix而漏consumer/清理/路由。

## 作者验证与独立边界

可执行命令（PowerShell7/NoProfile，从本树运行，输出必须为新的TEMP直属目录）：

```powershell
pwsh -NoProfile -File tests/PlayerBattleStandardOffline.ps1 -OutputDirectory "$env:TEMP/etgm-r13-banner-independent-green"
pwsh -NoProfile -File tests/PlayerBattleStandardOffline.ps1 -Mutation StaleAnchor -OutputDirectory "$env:TEMP/etgm-r13-banner-independent-anchor"
python -B tests/PlayerBattleStandardResources.py --game 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon' --unitypy-path 'C:/Users/admin/AppData/Local/Temp/unitypy_site13'
```

最新作者正向 `%TEMP%/etgm-r13-banner-author-f`：**609/0**。实际产品采集→codec/envelope→owner中继/接收→visual执行；主客身份互换。覆盖当前帧/服装重锚、原生roll反面和flip、fall显隐、失父世界姿态/重建、END_TIMES撤回/恢复、Drop/Destroy、终点丢包后心跳收敛、never-active连续120帧无包、0.001秒内撤旗不等采样、ghost替换/退休和换层清除、原body不改。

12个有效负控均编译成功且命中指定行为FAIL，非编译失败算红：`NoCapture`、`GuessFront`、`DoubleDepth`、`IgnoreVisible`、`KeepAbsent`、`NoRetire`、`WrongBinding`、`WrongPose`、`StaleAnchor`、`NeverActiveFlood`、`DelayTerminal`、`NoRestatement`。记录位于 `%TEMP%/etgm-r13-banner-neg-<Mutation>-a/result.json`；前8类在338项阶段运行（NoCapture提前退出为17项），最后4类在609项扩充阶段运行。旧a/b/c为夹具依赖/类型未补齐的编译失败，d为IL声明者误写PlayerController而实际是GameActor；均保旧结果，未当产品失败或有效负控。e阶段338/0，f609/0为后续结果。

夹具逐次从当前decompiled提取整个BattleStandardItem及上述6方法到独占scratch；只在CLR中的Transform、renderer、PassiveItem和实例化模型执行。真实Harmony补丁作用于模型LateUpdate，真实程序集仅Cecil只读核签名/字段/调用。**没有执行游戏/Unity/Wwise/Steam；不能证明真实引擎调度、像素、原生副作用、真实接包或共享入口已接通。** 最终主线入口/静态独核交Boyle，行为/集中构建交Curie；本轮未用WINDOW，N/T不适用。

作者此前两次主仓现役build_review_candidate使用本树SourceDirectory均614源/0错/48警，输出 `%TEMP%/etgm-r13-banner-build-author-a`、`-b`；b早于最终残差/心跳整理，不将它冒称最终组合构建。最终专属3文件已由f夹具再次编译，主线619源组合完整编译尚交独立执行，本编辑不重复占构建。

所有作者OfflineFixture scratch与build scratch由现役入口核绝对路径、祖先/重解析点、owner及活跃消费者后删除；资源输出仅轻量JSON日志。保result/compile/test日志供独核，保本候选源码与现役unitypy_site13依赖。没有改local、正式插件、游戏资源、存档、配置或.codegraph，无清理拒绝，没有新增SHA/身份回执。
