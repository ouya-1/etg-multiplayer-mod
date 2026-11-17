# #1191 主机传送箱登记的离局/新局清理

基线 `e273d49f`，分支 `fix/chest-carry-session-reset-20261117`。用户通知后续 main `ff9cc088` 仅文档，本工作树不合并/改基线。范围仅主机登记、已落地 token/包及其顺序表的会话生命周期；不修改 `EtgMultiplayerChestCarry.cs`，#1190 的 hook 修改由另一 worker 处理。

## 调用与修复边界

- 原离局链：`ResetLocalSessionState → ClearEnemies → ClearEnvironmentState → ClearChestCarrySources`。最后一项清来源事务/客户端落地去重、摘离 accepted source 身份并安排宣告重发，保留主机登记与落地重发事实。
- 普通换层：`BeginHostFloor` 和 `AcceptFloorDescriptor` 也调用 `ClearEnemies`，继而走上面同一楼层链。未消费箱子、部分落地和未收到 owner receipt 的结果必须跨层保留。
- 新增 `ChestCarrySource.cs::ClearHostChestCarries`，清 `hostChestCarries/hostChestCarryOrder`、`hostCarryResolvedTokens/hostCarryResolvedOrder`、`hostCarryResolvePackets/hostCarryResolvePacketOrder`，复位 `chestCarryFloor=-1`、`chestCarryPlanAt=0`。由 `StartSession` 的 `EndHostCheckpoint` 后和 `ResetLocalSessionState` 的 `RetireSessionRecovery` 后各调用一次。
- `StartSession(true)` 是 Gunslinger 接力的真实新局入口，同样清旧主机登记。新方法没有加入 `ClearEnemies`、`ClearEnvironmentState` 或 `ClearChestCarrySources`。不清原生道具缓存/存档，不声称原生恢复或完整客户端新会话已验收。

## 待主执行者运行

runner：`tests/test_chest_carry_session_reset.ps1`；夹具：`tests/ChestCarrySessionResetTests.cs`。本 worker 未编译或执行行为测试，未跑游戏/Gitea，未用 WINDOW。仅做 C#/PowerShell 语法解析、diff 和仓库安全检查，不能代替下列验收。

每次指定尚不存在的 TEMP 直属输出目录，用 PowerShell 7 `-NoProfile`：

```powershell
pwsh -NoProfile -File tests/test_chest_carry_session_reset.ps1 -SourceDirectory ./src -OutputDirectory "$env:TEMP/etgm1191-reset-positive"
pwsh -NoProfile -File tests/test_chest_carry_session_reset.ps1 -SourceDirectory ./src -OutputDirectory "$env:TEMP/etgm1191-reset-skip-leave" -NegativeControl skip-leave
```

正控执行完整产品 `StartSession` / `ResetLocalSessionState`，编译完整传送箱、来源、wire、ledger 产品代码；种子/恢复/战斗/NPC等无关服务是显式端口。复用 `ChestSourceRetirementTests.cs` 世界夹具，生成副本仅将 `GameManager` 声明改为 partial。楼层链为具名 AST 投影，保留真实直接语句 `ClearEnemies → ClearEnvironmentState → ClearChestCarrySources` 和 `environmentStates.Clear()`，不执行其他世界清理。

用真实登记/放置方法先产生一个已落地远端事务与两个未落地本地/远端来源事务，然后验：

1. 离局、普通开新局、`nativeRestart` 开新局都清六个集合。
2. 旧结果不能再重发，模拟新局高层计划不消费旧登记；新局同远端 token 能重新登记并只生成新箱。
3. 普通楼层链保留两个登记和原结果重发，下一层只消费一次。

负控分别使用独立新输出目录：`skip-leave`、`skip-start`、`keep-registry`、`keep-order`、`keep-resolved-tokens`、`keep-resolved-order`、`keep-packets`、`keep-packet-order`、`floor-clears-host`。共九项；必须编译成功、执行返回 1 且命中具名 FAIL 才算抓到，不把编译失败算通过。runner 同时输出 `result.json` 的原执行码/失败数和负控判定。

相邻 `cancel_join_recovery` / `replace_stop_session` / `foyer_recovery_restart` / `recovery_save_slot` / `foyer_bossrush` / `gunslinger_relay` 六套抽取测试新增五处显式空清理端口，避免新增产品调用造成抽取编译缺方法；这些端口不提供主机箱清理验收。未运行相邻回归，不声称通过。

原生物件生命周期、真实切场/重启/恢复、Unity/Harmony/Steam/Wwise 和像素均未验。主执行者负责执行结果、独立核验、Issue 正文/评论与当前台账更新；worker 不访问 Gitea、暂不推送。
