# #1174 地面拾取 trace cap 测试边界

基线 `4734782196f3d2305f13a49f0a085233a8297bf1`。本次只维护 `tests/NpcPersonalRewardTests.cs` 的产品投影依赖，并补充本范围说明；不改产品、不改既有 NPC 业务断言、不运行行为测试。

现 `tests/test_npc_personal_rewards.ps1` 从 `EtgMultiplayerWorldLoot.cs` 抽取真实 `TickGroundLootSweep`，`SweepTrace` 仍使用夹具的内存记录方法。投影方法引用的静态字段 `groundLootTraceLines` 由本夹具补齐；夹具 `SweepTrace` 达到 600 行后立即返回，未满时递增计数并追加记录。跳过 trace 参数字符串构造依赖产品 `TickGroundLootSweep` 调用点的前置判断，不能由接收字符串参数的夹具方法单独证明。夹具在每个 `Reset` 清零计数，避免既有独立 case 之间共享静态 trace 状态。

本维护范围仅为离线 CLR 模型依赖，编译及行为执行交独立执行者。本轮未运行 599/600/601 扫描边界，不实测性能或宣称帧收益，也不替代原生 Unity/场景扫描或实机验证。真实 `SweepTrace` 在调用 `SweepTraceFile` 前检查 cap 的顺序仅作源码静核，内存记录方法不覆盖路径构造或文件写入。`tools/sync_implementation.ps1` 的旧 SHA 入口维持 `BLOCKED/NOTRUN`，未换 runner 执行 coin direct；相关产品抽取清单由产品作者维护。

独立执行仍使用现有 `tests/test_npc_personal_rewards.ps1`，其输出目录和清理边界不变。本提交不改变现有业务场景或断言，不新增 599/600/601 专项断言。未用 WINDOW 判定。
