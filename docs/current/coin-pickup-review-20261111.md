# 金币与拾取审查

2026-11-13：隔离 worktree 以 accepted `2290e8bd` 融合原 PR753 `53faedc1`，保祖先及现主线 Pickup/Currency、Goop/env、S4/S5、魔眼、援军与 wire255/compat266；不混入其它会话。原基线 `6db9c5fd`。本轮只融合、读入口闭包，未编译/测试/实机/部署/发行，未用 WINDOW；主检出 dirty 未动。当前进度：已勾 **2/3（本轮 +0）**，第2项未勾，保 **PARTIAL**。

## 本轮交付：#751 暂阻金币锁存

[Issue #751](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/751)。普通币原生碰撞先置 `m_hasBeenPickedUp`，通用拾取前缀在恢复/检查点阻塞期间先返回 false，Harmony 跳过后面的金币前缀，失去原来的归还锁机会。短暂阻塞解除后，同一实例仍不能触碰拾取；吸附可能继续。独立静态反驳核验确认该限定路径，不把所有玩家现场归因于它。

修复：仅在 `FilterEquipmentPickup` 的暂阻拒绝块归还金币原生锁，仍拒绝拾取。不改 `PreventPickup`、claim 半径、账本与协议；非金币边界不变。

## 检查与限制

| 检查 | 结果 |
|---|---|
| 原候选完整产品编译（旧基线） | 439 源，0 错误、73 警告；exit 0，不是当前组合证据 |
| 原候选已有金币认领回归（旧基线） | `COIN-RECOVERY checks=58 failures=0`；exit 0，不是当前组合证据 |
| 新双前缀入口回归 r1 | 编译 CS0246：缺 System.Core 引用，未运行断言 |
| 新入口 r2 | 编译 CS0012：缺 System 引用，未运行断言 |
| 新入口 r3 | 编译 CS1502/CS1503：测试字典键 uint/int 不匹配，未运行断言 |
| 入口最终编辑 | 已补引用/改键；两轮连续无进展后停止，**未重跑** |
| 修前入口负对照 | 前置入口失败，**未执行** |
| 游戏/双端/Steam/画面 | **未测试** |

当前组合仍 **PARTIAL 2/3（+0）**：新入口与实际修前负对照缺证，旧失败不改。新测试提取真实 `OnPreCollision`、两个产品前缀、筛选与归还锁方法，使用本机 0Harmony；Unity/传输/钱包/NPC 为 stub。原最终版已含 `System.dll`/`System.Core.dll` 引用和 `Dictionary<int,uint>` 对象映射、`Dictionary<uint,WorldCoin>`/`uint id`，本轮未执行，不能据此保证整个闭包编译通过。fixture 按原顺序接通用再币前缀，当前 NPC helper 的 fixture stub 保留。

复跑方案（交主控/checker，本轮未执行）：当前 runner 支持 `SourceDirectory/GameDirectory/OutputDirectory`，无 Negative/mode 参数；fixture 固定从 runner 的 `PSScriptRoot` 读取。

```powershell
& 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe' -NoProfile -NonInteractive -File '<候选W>\tests\test_coin_pickup_entry.ps1' -SourceDirectory '<候选W>\src' -GameDirectory 'G:\SteamLibrary\steamapps\common\Enter the Gungeon' -OutputDirectory '<独占且不存在的TEMP正控目录>'
```

负控同一当前 runner/fixture，仅将 `SourceDirectory` 指向主控准备的独占输入：从**实际原 `6db9c5fd`**取 `EtgMultiplayerPickups.cs` 和 `EtgMultiplayerCurrency.cs`，另给 fresh TEMP 负控输出；不是删当前修复模拟旧版。两控共用 GameDirectory 下 `multiplayer_mod/decompiled/CurrencyPickup.cs` 原生碰撞源与 `BepInEx/core` 的 Harmony/Detour/Utils/Cecil/Interop 五 DLL。编译引用 System、System.Core、0Harmony；通过编译才执行。前置读源/复制失败可能不写结果，缺 JSON、编译失败不能当负控成功。

入口 `result.json`：`passed/compileExit/runExit/realHarmony/nativeUnityExecution(false)/scope/sourceDirectory/nativeSource/outputDirectory`。`compile.log`、编译成功才有 `run.log`；运行逐项 `PASS/FAIL <name>`，结尾 `COIN-ENTRY checks=… failures=…`，fixture 共18断言。实际旧版预计 recovery/checkpoint 各在归还锁、重复触碰、解除后同币认领和 pending 不重复四项失败；这是待验预期，非本轮结果。正控必须 exit0、18/0，负控须编译成功且具体锁存断言失败，不能以进程错误代判。

入口没有自动清理：主控须核 fresh 绝对输出、祖先/重解析点、所有权、活跃进程与证据消费者，结束删除本轮生成 C#/EXE 和复制 DLL，只留必要日志/JSON；不碰游戏输入、不走 local/。旧 claim runner 保 accepted 的 `SourceDirectory/OutputDirectory/Mutations`、独占 TEMP 与既有 finally 清理，`compile.log/result.log/result.json/cleanup.log`；JSON 为 `passed/scope/rejectedMutants/nativeUnityExecution/inputs`（路径，不是哈希），失败可能无 JSON。无新增或恢复 hash/ledger 门，不绕清理保护拒绝。

原 r1 输出 `%TEMP%/etgm-coin-review-1aec/latch-r1`，r2/r3 同前缀；保旧错误与未跑结论，不复用旧输出当当前证据。

## 其余范围

原审查覆盖 CoinAttract、Currency 的观察/认领/授予/钱包/生成/收回/维护、Pickups、WorldLoot 消耗品入口、PickupSources、Acquisition 入口，并对照原版 CurrencyPickup/PickupMover。本轮不重做该全域审查，亦非全仓或全部机制已验收。

- #710 已有独立票：金币 Accepted 但换层后钱包未应用，**不是** #751；旧 namespace/连续 commit 猜测已排除，不重开 #239 或洗绿其缺证。
- #529/PR531、#534/PR536 在其它会话处理个人池/彩虹箱，本轮不覆盖其在途修改。
- 其余审查候选须独立反驳核验后才发布为缺陷；不把 RAW 直接当确认结论。
