# 挺进地牢四人联机 Mod v0.391.1 发布说明（大白话版）

> **一句话总结**：修复了中途加入联机后手上没有武器、即使捡起地面武器也无法切枪卡死的问题，并将中途加入的楼层追赶补偿武器改为直接发放到加入玩家身上（不再掉落在地面或复制给队友）。
>
> **兼容性与验证状态**：
> - 产品版本 `0.391.1`，协议兼容代保持 **`391`**（玩法内包 `wire=255`，原生网络桥 ABI 5 / `buildId=2026120301`），**与 `v0.391.0` 完全兼容互通**，仍与 `v0.390.x` 及更早版本不互通。
> - **验证状态**：基于 `v0.391.0`（三端真实 `EtG.exe` LAN 实机验收通过）完成全量编译（0 错误）、离线回归（`test_hybrid_and_midrun_join` 30/0、`test_cultist_past_ffa` 8/0、`test_version_badge` 42/0）与三包 468/460 校验；**本补丁实机联机效果待复测**。

## 这次具体修了什么（#2187）

1. **修复中途加入手上无武器且拾取后无法切换导致卡死**
   - **根因**：客机中途加入刚在裂隙大厅选完角色并切层时，`PlayerController.Start()` 触发的下一帧 `HandleFrameDelayedEnteredFoyer` 仍会调用 `Foyer.ProcessPlayerEnteredFoyer`，在已经离厅/正在切层的状态下把 `inventory.ForceNoGun` 重新锁死为 `true`，导致 `CurrentGun` 恒为 `null`、切枪和开火失效。
   - **修复**：新增 `FoyerProcessPlayerEnteredPrefix` 在离厅/切层期间阻断该延迟回调；切层前等待本地玩家背包初始化完毕（`player-init-pending`），并在离厅解锁及 `FLOOR-NATIVE-READY` 时统一清理 `ForceNoGun`、刷新武器激活态、手部附着与枪械 HUD。

2. **中途加入补偿武器改为直接生成到加入玩家身上**
   - **根因**：`GrantMidRunFloorCatchUp` 原先使用 `LootEngine.SpawnItem` 把追赶武器掉在地上，既要加入玩家再去拾取，还会触发个人掉落复制给主机和其他队友。
   - **修复**：新增 `CommitDirectHostPickup`，复用可靠的 run-scoped 拾取结算通道（`MsgPickupRemove` `0x53` / `MsgPickupAck` `0x55`）直接将补偿武器装入中途加入玩家的背包并装备到手，不再掉落地面或复制给队友。
