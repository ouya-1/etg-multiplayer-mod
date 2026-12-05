# #2173 离线核验与复现入口

基线 `2c841d18`，2026-12-05。源码审查/离线执行；未实机、未部署、未用WINDOW。

## 独立探针

在仓库根用 PowerShell 7 无profile运行：

```powershell
pwsh -NoProfile -File tools/audit_special_modes_20261205.ps1
```

工具只读真实Assembly-CSharp、publicized、现有build DLL，并在当前PowerShell进程中编译源码纯逻辑及现役Zone替身。无需加载Unity、启动游戏、部署或写存档；输出DLL身份/方法token/所选IL指令和反例结果。默认Cecil位置来自用户提供的ILSpy11.2，可用-CecilPath明确指定。源码纯函数和编译产物IL是两类证据，不混称重新全量构建。

本轮最后输出：`C:\workbase\挺进地牢多人联机特殊模式\audit-20261205\cecil-and-probes-verified.txt`，包含追加的Blobulin主机消费/原Handler替换IL；早先complete输出仍保留。

```text
Entered backing field: game=1 publicized=0
PROBE first enemy allocated=True id=0
PROBE Meter 0x20 write=0 read=0
PROBE Lobby base=True
PROBE Lobby mode byte 1=False
PROBE Challenge max inner=644 valid=True outer=680
PROBE Challenge +9/group inner=680 outer=716
PROBE peer resume rewrite 0x56->0x00
PROBE Zone 4P boxes=7 distinct total-rate=-0.5
PROBE Zone 4P boxes=8 distinct total-rate=-1.25
PROBE Zone 4P boxes=9 distinct total-rate=-2
PROBE Zone 4P boxes=10 distinct total-rate=-2.75
PROBE Zone 4P boxes=11 distinct total-rate=-3.5
PROBE actual Zone 7boxes overlap=False progress=0 pops=0 unlocked=4/4
PROBE actual Zone 7boxes overlap=True progress=10.029965 pops=1 unlocked=4/4
PROBE Blessed split swaps=1 threshold=200; aggregated swaps=0 threshold=1
```

前五行Zone公式仅演算，不含逐箱Clamp；两行actual Zone执行实际抽取`RoomChallengeZoneUpdatePrefix`，使用既有测试引擎替身，证明具体反例而非Unity随机布局概率。peer resume探针是已核实表达式的最小模型；两处真实发送方法另有Cecil IL佐证。

## 实际运行的基线测试

| 命令 | 结果 | 最小日志目录 |
|---|---|---|
| `pwsh -NoProfile -File tests/test_challenge_zone_progress.ps1` | 191/0，14场景，编译/执行均0 | `%TEMP%\etgm493-daa5e43ce592483e90aa36b4ccaa3bce` |
| `pwsh -NoProfile -File tests/test_challenge_room_snapshot.ps1 -OutputDirectory <全新TEMP直接子目录>` | 23/0，7场景；附原生IL选择点核验 | `%TEMP%\etgm-special-review-snapshot-f1fee98355714d039e5a138047a9de9c` |
| `pwsh -NoProfile -File tests/test_hot_wire_writers.ps1` | 15/0，编译/执行0 | `%TEMP%\etgm-hot-wire-a91794cf17cd41b2854806d26d08406b` |
| FoyerLobbyRulesTests内存编译（下方命令） | 65 PASS | 当前进程标准输出，无磁盘测试产物 |
| `pwsh -NoProfile -File tests/test_adrenaline_offline.ps1` | CS0246 PacketSlice缺引用；测试未执行 | `%TEMP%\etgm-adrenaline-offline-8b206e1e2c41480db6b755e8a48a5422` |
| `pwsh -NoProfile -File tests/test_npc_rainbow_mode.ps1 -GameDirectory <游戏目录> -DecompiledRoot <仓库decompiled目录>` | 编译28错误，runner结果ERROR | `%TEMP%\etgm-npc-rainbow-mode-a3741ef282054cf3a2000c4f41c7c04e` |
| `pwsh -NoProfile -File tests/test_npc_mode_services.ps1 -GameDirectory <游戏目录> -DecompiledRoot <仓库decompiled目录>` | 编译2错误，runner结果ERROR | `build\npc-mode-services-112a6caf6a89418aaa5de027847ce2c5` |

Foyer完整既有断言的无磁盘编译：

```powershell
$sources = @('src/EtgMultiplayerLobbyRules.cs','tests/FoyerLobbyRulesTests.cs') |
    ForEach-Object { [IO.File]::ReadAllText((Join-Path (Get-Location).Path $_)) }
$combined = (($sources -join "`n") -replace '(?m)^using [^;]+;\r?\n','').Replace(
    'internal static class FoyerLobbyRulesTests','public static class FoyerLobbyRulesTests')
Add-Type -TypeDefinition ("using System;`nusing EtgMultiplayer;`n" + $combined)
[FoyerLobbyRulesTests]::Main()
```

只调整编译单元using位置与测试类可见性，断言及产品代码不改。第一次包装器由于using位置报CS1529，不是产品失败；修正包装后首次实际Main执行65 PASS。

NPC Rainbow失败包括InstallRatMazeHooks、CompatCustomFloorWire、RatSolutionBytes、QueueRecoveryFloor、RequireRecovery、ResetHeartStorageFloor等缺项；NPC Mode缺InstallNpcWinchesterChestRecoveryHooks和CheckGunslingChallengeComplete。Adrenaline未补PacketSlice重跑，保留原失败。

## 真实FSM资产复现

```powershell
python -B -X utf8 tools/audit_special_mode_assets_20261205.py
```

使用本机已安装UnityPy，只读`shared_auto_001`的四个已定位FSM、`brave_resources_001`中文TextAsset。输出位于`C:\workbase\挺进地牢多人联机特殊模式\audit-20261205\fsm-assets.txt`；主线程与独立审查者分别读取，四者RESTART→Idle与三跳付款链一致。动作类型从`actionData.actionNames`取完整类型名；不将MonoBehaviour.m_Name当脚本身份。参数按paramDataPos/paramByteDataSize输出原始切片，不任意解释类型。

中文TextAsset PathID `-4677576406111473011`；解码后行970=SORCERESS_ACCEPTED，3058=DAISUKE_ACCEPTED，3258=TONIC_ACCEPTED，3611=RAINBOWCHESTGUY_ACCEPTED。这些是TextAsset文本行号，不是压缩bundle物理行号；定位同时保留容器路径与PathID。工具未执行FSM或Unity游戏方法。

## 清理与保留

Zone runner因owner为BUILTIN\Administrators、其预期为当前用户而跳过两项生成源/EXE清理；Adrenaline finally同样owner规则拒绝。此二目录保留失败输入/输出，标CLEANUP_BLOCKED，不换方法删除。NPC Rainbow、Mode及snapshot/hot-wire各按现役runner清生成副本、保日志。拟清workbase三份被替代探针文本的命令被自动审批在CreateProcess前拒绝（blocked by policy），删除未执行，不拆项续删；因此早期文本也保留。无游戏原始日志、DLL复制、存档、资源或.local清理。仓库只提交原创审查、轻量结果与探针源码。
