# 玩家烟团与踢击声音的来源退休

2026-11-20，refs #640 refs #642 refs #647。基线 `b36e61bd`，隔离分支 `fix/player-event-retirement-20261120`。仅修原有去重水位及待发内容的退休；兼容版本由集成方统一，本候选不改 Mod/Protocol/Environment/Stats 或全局状态文档，不调用API、不推送、不实机。

## 改动

- `RemoveRemotePlayer` 移除对应槽的 poof/kick 接收水位，其他槽保留。
- `ClearPeerState` 与客机 `DropConnection` 改走 `ClearRemotePlayers`，清玩家表、两类接收水位、poof待发队列、kick待发队列及未被SDK接受的目标批次。
- `ResetRemotePoseState` 在新wire/epoch时清两类接收水位，并退休本地旧poof队列。`slot-assignment` 仅表示本机来源重新绑定，保留未换代的远端水位；本地旧待发事件仍退休。
- 发送序号保持进程内单调，未在换层或换体时归零。新进程从低序号开始，由上述身份/会话退休接纳；同来源重包继续拒绝。
- 普通换层/身体暂时不在场仍只执行原 `ClearGhosts`，不清水位。kick原有wire/epoch/floor待发批次退休继续保留。
- poof白名单检查更新为生产现状的4类5字段，保原禁止来源；没有扩大产品白名单。三个直接提取 `RemoveRemotePlayer` 的旧夹具仅补两张域外字典依赖。

曾在编辑中尝试poof发送scope轮询清队列，发现 `TeleporterInstantiateTelefrag` 直接写同一队列，可能误丢其新范围首事件，已撤回该尝试。最终产品只改Session，在既有来源退休入口清理，不修改PlayerItemPoof/KickableKickAudio本体、不添加监控框架。普通换层时poof既有待发行为未扩修；本轮验证的是同源序号不会重置、已播事件不会因清ghost再播。

## 精确接线交接

对主仓当前源码只读穷举 `remotePlayers.Clear()` 仅两处：

| 主仓b36行号 | 所在路径/理由 | 本候选 |
|---|---|---|
| `src/EtgMultiplayerSession.cs:949` | `ClearPeerState`：整场离线/退会退休，旧水位不能压住新会话低序号 | 已换成 `ClearRemotePlayers()` |
| `src/EtgMultiplayerSession.cs:978` | `DropConnection` 的客机分支：失去主机后整张观察表退休 | 已换成 `ClearRemotePlayers()` |

无额外Mod接线需要。`EtgMultiplayerMod.cs:5558` 是 `TickGhosts` 在不在游戏/结算时清视觉；`:6407` 是 `ClearGhosts` 本体，两者都不能清同源事件水位。`:9664` 在插件 `OnDestroy`，实例随卸载释放，不为此窄修添加重复接线。集成后以方法名定位，行号会随Session插入移动。

## 自测与边界

最终独立复核已完成：当前41/0、真实基线41/20，接线42/0、poof/kick wire52/45，源码退休范围限定接受；[独核原文](evidence-open-review-20261120/events-review.md)。PR1272统一compat324，最终组合544源0错102警告。以下编辑者过程/旧切片失败保留，未重跑已结束测试。

输出均在本隔离树 `build/player-event-retirement-20261120-*`。本节是编辑者自测，独立复验待集成方执行。

| 检查 | 实际结果 |
|---|---|
| 新源码绑定夹具r3 | 当前compile0/run0，41项0失败；真实b36基线compile0/run1，41项20失败，命中指定退役与待发反例 |
| poof接线检查 | PASS；包含原字段归属、原生调用完成后摆位、同源去重等原检查 |
| poof/kick wire | 52/45项通过；线上布局未改 |
| 完整产品编译 | 542源码、63PNG、18引用，0错误、102既有警告；只编译，不部署；工具清理其编译scratch |
| 金属皮、围巾、挑战房旧切片 | 均编译失败；以相同当前夹具对b36产品重新提取，逐项复现相同缺依赖。金属皮/围巾缺Hollow、死亡/救援等已有接口；挑战房缺gameObject/localNpcGunslingTarget。不称兼容回归通过，不扩修这些既有缺陷 |

新夹具编译完整生产 `PlayerItemPoof`、`KickableKickAudio` 和各自wire文件；按方法原样提取 `RemoveRemotePlayer`、`ClearPeerState`、`DropConnection`、`ClearRemotePlayers`（候选才有）、`ResetRemotePoseState` 及Mod原 `ClearGhosts`。实际执行消费者的SpawnVFX/PostEvent边界，验证Blink/Smoke资源与最终位置；Unity/Wwise/transport及其它域清理均为显式桩。不是只检查Clear字符串，也不是Unity/Harmony/Steam/网络验收。

覆盖：旧高→新低、同来源重复、非目标槽保留、host上行消费者、显式全退、客机掉线、新epoch、本机binding变化不清其他来源、普通换层/清ghost不重复播放、poof新范围只发新事件、kick旧待发批次退休及发送序号持续递增。外层完整握手、真实网络延迟/重排及现场画面/声音未执行。

r1为已撤回的scope轮询候选，r2为尚未加入本机binding保留分支的中间候选；其日志只作编辑过程记录，不当最终证据。r3产品后来仅移动 `ClearRemotePlayers` 的声明位置，避免旧挑战夹具以Remove→ClearPeerState截取时多吞整个helper，行为未改。

## 独立复验命令

在指定隔离树、pwsh7 `-NoProfile` 下，用新的输出目录执行：

```powershell
./tests/test_player_event_retirement.ps1 -CandidateRoot . -BaselineRef b36e61bd -OutputDirectory ./build/player-event-retirement-independent
./tests/test_player_item_poof_wiring.ps1 -OutputDirectory ./build/player-event-retirement-independent-wiring
./tests/test_player_item_poof_wire.ps1 -OutputDirectory ./build/player-event-retirement-independent-poof-wire
./tests/test_kickable_kick_audio_wire.ps1 -OutputDirectory ./build/player-event-retirement-independent-kick-wire
& 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon\multiplayer_mod\tools\build_review_candidate.ps1' -SourceDirectory 'C:\Users\admin\AppData\Local\Temp\etg-player-events-20261120\src' -OutputDirectory 'C:\Users\admin\AppData\Local\Temp\etg-player-events-20261120\build\player-event-retirement-independent-full' -CompileTimeoutSeconds 60
```

完整编译只读主仓工具/原生引用/资源，所有写出都在指定隔离树；不调用部署入口。新测试runner的输出目录必须不存在，基线必须成功编译并实际断言红才算负控通过。

当前不补三票勾选；#640/#647原正文2/4但清单0/4的矛盾保持，#642原2/4及原生缺证保持。未使用WINDOW，N/T不适用。API、compat324、合入与行政关票由主流程负责。

## 清理

本轮针对隔离树 `build/player-event-retirement-20261120-*` 中生成源码副本、测试EXE及中间rsp的单次清理请求，在CreateProcess前被自动策略拒绝（`blocked by policy`）。整条命令内的路径/所有权/消费者检查和删除均未执行，不声称已清理，不换方式续删。编译工具自身的full scratch清理此前已成功；其余生成物保留是清理BLOCKED，不是永久运行依赖。result JSON和编译/运行日志仍是必要复验依据，三组旧切片失败及b36对照日志保留。没有触碰local、正式插件、资源、存档或他人输出。
