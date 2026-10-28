# #360/#361/#362/#364 延迟显示同源、持续测量与常驻版本角标（2026-10-28）

## 结论

- **#361**：四端延迟列统一读「主机最近一次发布的四槽快照」。主机发布时把同一份四个值写进自己的显示缓存，
  HUD 与大厅都只读 `DisplayedPingMs`；主机不再读之后还会变化的连接 RTT，客户端不再在表缺失/过期时回退
  本端 RTT；无表、主机明确未知、超过 15 s 一律 `--`。
- **#360**：游戏中心跳节拍（`GameplayHeartbeatInterval = 1s`，已在 v0.143.1）原生实测在整局持续：
  两端 83 s 内主机发布 17 次、四端 124 s 内 25 次，间隔约 5.1 s，含地牢内。
- **#362**：真实方法离线回归（26 条行为 + 7 条接线静态检查，7 个变异全拒）、证据采样修正（HUD-PING 改为全部行
  取值后记一行）、两端与四端原生对账分析器均已交付，结果见下。
- **#364**：版本角标在主菜单、前厅、地牢内、原生暂停菜单、结算五个画面均可见，未遮挡原生 HUD 关键元素。

## 修改（分支 `fix/361-ping-display-snapshot`）

`src/EtgMultiplayerMod.cs`
- `SendHeartbeatBatch` 在窗口到期、`BuildPingTable` 之后调用 `PublishPingSnapshot(heartbeatPingTable, now)`，
  与本批发给每个客户端的四个值同源。
- 新 `DisplayedPingMs`（原 `ReportedPingMs` 改名并成为唯一显示源）、`StorePingSnapshotSlot`（0xFFFF → -1）、
  `ClearPingSnapshot`、`InvalidatePingSlot`。
- `NotePingReport` 只在客户端生效（主机不接受别人写它的权威表）。
- 取证行（有界）：主机 `PING-PUBLISH table=a/b/c/d`、客户端 `PING-RECV table=a/b/c/d`，各 5 s 一行。

`src/EtgMultiplayerHud.cs`：`DrawTeamVitals` 读 `DisplayedPingMs(slot)`，删除 `WorstLatencyMs()` 兜底与过时注释；
`LogPingRows()` 移到全部行绘制之后（#362 证据采样）。

`src/EtgMultiplayerFoyerLobby.cs`：`LobbyLatencyText` 同一规则，客户端自己的行不再一律 `--`。

`src/EtgMultiplayerSession.cs`：`ClearPeerState` 清快照；`ReleaseDepartedSeat` 让该槽立即失效并在下一批心跳重新发布；
`RemoveRemotePlayer`（客户端名单移除等）同样让该槽立即回到 `--`（独立核验指出：那一包重发的表若丢失，客户端会把前一位
玩家的延迟多显示一个窗口）。

测试：`tests/test_ping_display.ps1` + `tests/PingDisplayTests.cs`（切产品真方法：心跳批、组包、表、快照、
大厅文本）、`tests/analyze_ping_display_native.py`（原生日志对账）、UiCapture 夹具补「地牢普通画面」与
「原生暂停菜单」两张截图。

## 验证

### 离线

| 运行 | 结果 |
|---|---|
| `test_ping_display.ps1 -Mutations` | 行为 26/0、接线静态 8/0；7 个变异全拒：`host-reads-unpublished`、`no-staleness`、`host-accepts-peer-table`、`no-seat-invalidation`、`reset-keeps-snapshot`、`flag-leaks-out-of-batch`、`unknown-decoded-as-value` |
| `test_heartbeat_pose.ps1` | 92/0，与 main 相同（两个既有变异照常被抓） |
| 产品 `build_and_run.ps1 -BuildOnly` | BUILD-OK |

覆盖的场景包括：同一批对全部目标发同一份带标志的表；主机显示即发布值；三客户端各自本地 RTT 与表不同仍逐槽一致；
窗口内原始 RTT 变化不影响显示；14.99/15.00/15.01 s 边界；无表/显式未知/过期均 `--`；普通心跳不续期；
主机拒收对端表；座位释放立即失效且下一批即重发；会话重置清表；发送异常后标志仍复位；即时回包不带表；
大厅客户端本人行显示、主机行 `--`。

### 原生（同机回环 UDP，Weak80：80 ms 延迟 / 30 ms 抖动 / 2% 丢包 / 1% 重复）

最终候选 `1B08528E…`（含名单移除失效那一行）：

| 运行 | 结论 |
|---|---|
| `native-ui-weak80-2e-final`（2 端，UiCapture） | runner `PASS`；分析器 6/6：主机发布 17 次（82.7 s），客机按序收到 17/17；两端 HUD 行 11/10 行全部等于各自当时持有的快照；客机本人行显示真实数值 |
| `native-ui-weak80-4p-final`（4 端，UiCapture） | runner `PASS`；分析器 10/10：主机发布 27 次（128.9 s）；B 按序收到 26（丢 1），C/D 自加入后按序全收（D 有 1 次网络重复投递）；四端 HUD 行 12/11/11/11 行全部匹配 |

前一候选 `CBBFEFB4…`（差别只有上面那一行与注释）同样两端 6/6、四端 10/10；四端截图同刻显示
`P2 175 / P3 206 / P4 178`，与主机该窗口发布值一致。

同一时刻（20:35:30.71）主客两端地牢截图都显示 `P2 183ms`、`P1 --`；主机 HUD-PING 行里 `local[]`（实时 RTT，
如 308 ms）与显示值（208 ms）不同，证明主机不再读实时值。四次运行正式存档前后哈希一致，无残留 EtG 进程。

#364 截图（960x540）：`ui-menu`、`ui-foyer`、`ui-dungeon`、`ui-pause`（A 端原生暂停后 `ForceUnpause` 复原，
`pausedAfter=False`）、`ui-settlement`（2 人与 4 人两版），角标均可见；结算页角标在左下，与按钮/卡片不重叠。

## 边界

- 同机回环 UDP 多进程，不是真实 Steam/异地；Steam 传输上的心跳/表时序未实测（心跳与表走同一 `SendTo` 出口，与传输无关的部分已覆盖）。
- 「停止发布 > 15 s 后恢复」只做了离线反例，没有在原生里注入表停发故障。
- 断线重连后的重建只覆盖会话重置清表 + 下一批重发的离线路径，没有原生断线重连窗口。
- 正式插件未部署（候选是开发构建，角标显示的版本号仍是 0.143.1，DLL 身份以 SHA 前缀区分）。
