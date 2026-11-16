# #1174 地面拾取 trace cap 测试边界

基线 `4734782196f3d2305f13a49f0a085233a8297bf1`。本次只维护 `tests/NpcPersonalRewardTests.cs`、`tests/CoinClaimRecoveryTests.cs` 的产品投影依赖，并补充本范围说明；不改产品、不改既有业务断言、不运行行为测试。

现 `tests/test_npc_personal_rewards.ps1` 从 `EtgMultiplayerWorldLoot.cs` 抽取真实 `TickGroundLootSweep`，`SweepTrace` 仍使用夹具的内存记录方法。投影方法引用的静态字段 `groundLootTraceLines` 由本夹具补齐；夹具 `SweepTrace` 达到 600 行后立即返回，未满时递增计数并追加记录。跳过 trace 参数字符串构造依赖产品 `TickGroundLootSweep` 调用点的前置判断，不能由接收字符串参数的夹具方法单独证明。夹具在每个 `Reset` 清零计数，避免既有独立 case 之间共享静态 trace 状态。

本维护范围仅为离线 CLR 模型依赖，编译及行为执行交独立执行者。本轮未运行 599/600/601 扫描边界，不实测性能或宣称帧收益，也不替代原生 Unity/场景扫描或实机验证。真实 `SweepTrace` 在调用 `SweepTraceFile` 前检查 cap 的顺序仅作源码静核，内存记录方法不覆盖路径构造或文件写入。`tools/sync_implementation.ps1` 的旧 SHA 入口维持 `BLOCKED/NOTRUN`，未换 runner 执行 coin direct；相关产品抽取清单由产品作者维护。

独立执行仍使用现有 `tests/test_npc_personal_rewards.ps1`，其输出目录和清理边界不变。本提交不改变现有业务场景或断言，不新增 599/600/601 专项断言。未用 WINDOW 判定。

组合源码包含 #1171 后，NPC runner 会抽取整个 `CoopChestTranspiler`，所以补充空 `ChestBrokenImprovementItem : PassiveItem` 类型以绑定 `typeof`。现 NPC suite 只用该 transpiler patch `Chest.Open`，不进入 `OnBroken` 分支；该分支按字符串查询的 `AllPlayers`、`OnChestBroken`、`ShouldSkipReplayedChestRewards` 不添加行为桩，也不以此新增宝箱行为测试。

CoinClaim runner 抽取真实 `HandleCoinRemove`、`DestroyCoinReplica`，新增 cap 引用了 `groundLootTraceLines`，因此只补同名私有静态字段。其 `SweepTrace` 继续为现有空桩，原领取/恢复断言不变，不用该 suite 证明 trace 额度行为。组合执行由独立执行者使用现有 NPC 与 `tests/test_coin_claim_recovery.ps1` 入口完成，本次未执行。

## 独立执行结果

Locke执行、Popper/Jason独立静核与结果回读。S1只按源码确认八处文本构造前限额、SweepTrace路径读取前返回及业务逻辑保留；没有测format次数、分配、GC或帧收益。未新增实现镜像测试。

产品`94dd6bce`、测试`279ec5c`初次NPC477/0/errors0，输出`%TEMP%/etgm-npc-personal-check-c1a79173e647407f920a0adccd788d4d`；full`etgm1174-build-895098e8f9304be094d4f3c326e6bf56`为526源0错103警告。两者均在合入1171前执行，不冒组合结果。

补当前接线`50778ca0`并正常合入`7a2ec01f`后，新NPC477/0/errors0（45警告）输出`etgm-npc-personal-check-2d35151090f54fc58689523ddf79d107`，Coin116/0（25警告）输出`etgm-coin-claim-recovery-c0d20cdab93846c0b22451b3684854c0`。现有入口执行成功，Coin未加Mutations，不称新增负控通过。

含1170/1171/1172/1174的最终`8e1a6ea3`一次完整编译526源63PNG18refs、0错103警告，输出`etgm-final-integration-build-fc875d04dde1430182f35a7c5e8547d1/result.json`。各生成物已入口清理、只保日志/result，旧BLOCKED不重试。未执行实机、WINDOW、部署发行。
