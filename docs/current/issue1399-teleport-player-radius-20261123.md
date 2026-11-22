# #1399：敌人传送落点玩家距离

基线 `origin/main` `a101ab4f`（compat335/wire255）。范围仅限原生 `TeleportBehavior.DoTeleport()` 的 Min/Max 距离候选过滤。

Wiki 的 PhaseSpider 实际落地映射包含该函数。只读解析安装资源 `enemies_base_001` 中 PhaseSpider 的序列化 `AttackBehaviorGroup`，确认 `TeleportBehavior` 配置 `MinDistanceFromPlayer=4`、`MaxDistanceFromPlayer=-1`。

`TickRemoteTargets` 将最近远端玩家作为 `AIActor.OverrideTarget`，但 `PlayerTarget` 仍是本地 `PlayerController`。原生 `DoTeleport` 的 validator 检查 `TargetRigidbody`，COOP 模式下另检查 `GetOtherPlayer(PlayerTarget)`；一般网络主机为 `SINGLE_PLAYER`，同房其它本地/远端参与者不会全部进入距离判定。现有视口 hook 仍传递原 validator。

候选在 `TeleportBehavior` 作用域内保留原 validator，并补同房遗漏参与者的原生碰撞盒 Min/Max 距离判定；跨房时按实际候选房间收集。未改变 Spectre、Shelleton 或其它敌人的传送实现。

离线验证：CLR 候选房间/收集器/距离模型及实际 RoomHandler prefix 10/10；覆盖同房遗漏本地/远端、异房代理排除、COOP 原生第二玩家去重、Min/Max 边界、原 validator 组合与跨房重定向。没有启动 Unity/游戏、未实机、未用 WINDOW；N/T 不适用。完整产品编译与旧视口 runner 未运行：本机无 .NET SDK/Roslyn 7.3，Framework C#5 不能编译该 runner 的反编译参数顺序。

当前进度：已勾 2/2（本轮 +2）。修复候选在 PR #1400；源码未合入，完整产品编译和原生场景未验，不据离线模型宣称原生验收。

清理：TEMP 下本轮 `etgm-enemy-teleport-radius-1399-r1` 至 `r9`、`etgm-remote-shoot-viewport-1399-r1` 至 `r3` 与工作树 `tests/__pycache__` 均属本轮输出。检查确认 TEMP 路径无重解析点且无相关活跃进程；`CLEANUP_BLOCKED`，定点清理命令被策略拒绝，未重试，输出保留。
