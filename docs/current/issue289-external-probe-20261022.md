# #289 外部采样实测：命令行参数重建热点

日期：2026-10-22（+08）。用户最新要求“你这边测测看？”，本轮由只读设计转为实际诊断。
未改产品或现有测试源码、未正式部署、未替换 Mono；仅在 `build/` 生成采样/分析脚本和证据。

## 结论

- **Very Sleepy 可实际附加本机 EtG 并导出原始栈**。客机 Boss 入场 15 秒取得 7,487 次采样。
- **最具体的线索是命令行参数重建**：3,635 条原生栈前缀包含 `mono_runtime_get_main_args`，
  合计 8.573076s / 15.0184s = **57.0838% 采样权重**；函数范围已独立核验，非邻近符号误标。
- `tests/RealPlayProbe.cs:88-92` 的 `Arg()` 无缓存；`FullRunMode` 每次调用它。
  未选择 FullRun 时，三个逐帧 observer 仍至少调用三次，PlayerController.Update 前缀还有额外调用。
  **这是测试探针的具体成本线索，不是已证明的玩家实机总根因，也不是实际分配字节或修复收益。**
- 新建 [#293 测试侧参数读取热点](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/293)，
  仅要求聚焦参数缓存等价性与同候选短验证；本轮未实施。
- [#289](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/289) 保持 open：
  逐长帧线程等待时间线、精确托管调用者与真实分配仍未覆盖。#290/#291 未执行，不自动恢复旧任务。
- 旧的 16-18MiB/帧来自堆占用正增量代理，不是逐对象分配累计量；
  本次外部栈采样也没有把它升级为真实分配量。

## 身份与执行

- 源码 `HEAD=origin/main=85f956aa4d44afffe0614e6108913c68d869e874`；
  当前源码私有候选 `0F5FED42B25D4BD41BBA6D4D70F121B04650D5238EDABDADC9AEEC84C6DA1E56` / 4,337,152B。
- 正式 0.138.3 `C1DDC5B26EC59D0735E3DDFD0A4BE28FCAADB37B6D956F35BFCE79472914535C`，跑前后不变。
  原有两份 #23i tracked WIP 和其他未跟踪工作未改、未提交。
- 只执行 #289；主协调准备/分析采样，后台代理 Sagan 独立执行现有原生入口。
  原生两轮串行，四个 EtG 实例均退出；后检 EtG/csc/sleepy=0、ETGM 环境无残留。
- 输出根 `build/289-external-20261022-2024/`；候选及构建回执位于
  `local/issue4-20261022-202509792-612ebd5c/`，供 #293 同身份验证继续使用。

### WPR 与正控

`wpr -start CPU -start UTC` 实际返回 `0xc5585011`：
`Failed to enable the policy to profile system performance`。前后 `-status` 均 not recording。
当前非管理员且 WPA/Exporter 缺失；未提权、未安装 WPT、未留下 WPR 录制。

Very Sleepy 官方 v0.91 安装包仅解包到输出根，未执行安装；安装包与 x64 `sleepy.exe` 签名均 Valid。
`sleepy.exe` SHA256 `EF3991B02094C20DE3F9777FDE8E79D03756E6E1E8ACB753E06AFC187E422AD1`。
同用户 PS7 进程的 5 秒正控取得 2,534 次采样，ZIP 内 Stats/Symbols/IPCounts/Callstacks 可读。

### 两轮与失败

1. `tests/test_floor_progression_native.ps1 -Floors 2 -Seconds 180 -TeammateCapture off -ProbeProfile Performance`，
   `FRAME_LEDGER=1`；A=33808、B=28328，269.46s，native PASS。
   **外部首窗漏采**：主协调错误按测试目录的 EtG.exe 找进程，实际 runner 启动父目录 EtG.exe，
   用私有 Doorstop/BepInEx 配置区分角色。等待器未附加，结束后只终止本轮等待器；不能算采样通过。
2. 修正为 `B/launch.json` 的 PID + StartTime + executable 核验，并先启动等待器，再补一次现有直达 Boss。
   `run_real_play_probe.ps1 -LaunchGame -UserAuthorizedLive -SaveProtectionWaived -FloorProgression
   -ProgressionFloors 2 -ProgressionSeconds 180 -DifferentCharacters -CameraView native -ClockSource product
   -ProbeProfile Performance -TeammateCapture off -TimeoutSeconds 240`，候选和 Out 按回执显式指定。
   `FRAME_LEDGER=1 / DIRECT_BOSS=1 / FIXTURE_HEALTH=1000`，仅测试增血，伤害/碰撞不变；
   A=27584、B=33116，135.79s，native PASS。它是直达观察，不是两层战斗验收。

第二轮采样命令 `/a 33116 /mt /t 15 /q /o boss-main.sleepy`。
主线程按 `/mt` 与最早启动线程记录为 TID=15528；请求/完成包络为
`20:45:43.4336996 .. 20:45:59.2164253 +08`，完全处于 Boss 入场窗内。
Stats 时长 15.016s，采样权重 15.0184s；包络包含启动/符号处理/导出，不是逐样本时间轴。

## 可复算发现

| 窗口 | 客机帧数 | mean / p50 / p95 / max（ms） | 同墙钟主机 mean（ms） |
|---|---:|---|---:|
| 首轮入场 144.585..165.928s | 435 | 49.061 / 34.823 / 138.402 / 221.653 | 7.118 |
| 直达入场 31.062..52.476s | 606 | 35.335 / 26.917 / 103.982 / 158.673 | 6.910 |

两种场景、增血/仪器条件不同，**不能把两行差异当收益**。第二轮 40 个 GC 计数上升帧；
36 个 >100ms 帧均同帧 GC，GC 帧整帧耗时占 23.465%，不是纯 GC pause。
采样包络内含最长 158.673ms 帧，但 `.sleepy` 无逐样本时间戳，无法把某栈唯一分配给该长帧。

顶层地址权重：mono.dll 45.228%、ntdll.dll 29.773%、UnityPlayer.dll 9.205%、
未映射地址 15.556%；这些是周期性挂起线程的栈快照权重，**不是 ETW CPU-only 或等待时长**。
模块由记录的 PE 基址/范围归属，不把未映射地址直接当特定 C# 方法。

主协调用 `PEReader` 读取本机 mono.dll 导出与 x64 `.pdata`：
`mono_runtime_get_main_args=[0x7cce8,0x7cd8e)`，3,635 条栈的对应地址均在
`0x7cd01..0x7cd83`，越界 0，且全部在第一处未映射地址之前。
`mono_string_new=[0x7aa90,0x7ab16)` 同核。相反 `mono_unity_class_get` 和
`set_vprintf_func` 有邻近误标，导出保留原标签但不作真函数结论。

Unity Mono `unity-2017.4` 分支提交 `11bbb2973eadcce545e8b9c617c813a527d22e99` 的
`mono/metadata/object.c:3246-3260` 每次创建数组和参数字符串，作为实现对照；
分支名不当成本机完整源码身份。
上游来源：<https://github.com/Unity-Technologies/mono/blob/11bbb2973eadcce545e8b9c617c813a527d22e99/mono/metadata/object.c#L3246-L3260>。
原生前缀与下面已核的测试侧路径吻合，但托管尾栈尚不能唯一归到 Arg：

- `RealPlayProbe.cs:399 -> RealPlayFullRun.cs:2108 -> FullRunMode:13 -> Arg`。
- `RealPlayProbe.cs:400 -> RealPlayBossRush.cs:45/11 -> FullRunMode -> Arg`。
- `RealPlayProbe.cs:401 -> RealPlayFullRun.cs:3851 -> FullRunMode -> Arg`。
- `RealPlayCombat.cs:169 -> RealPlayFullRun.cs:1962` 的 PlayerController.Update 前缀额外读取。

Sagan 独立只读复核；主协调独立重读以上路径并复算原生权重，四个关键源码与本轮 frozen inputs
SHA256 一致。不是所有专项 Mode 都这样，大量 getter 已读缓存实例字段，不扩大归因。

## 证据与未覆盖

- 原始 `boss-main.sleepy`，197,543B，SHA256
  `E6ADD3BCB9D4D1B882EE856EA8D2C022F3A6615E41927CAD8E56C2E02BBA054C`。
- 同根 `boss-main.ips.csv / boss-main.stacks.csv / boss-main.summary.json`；
  `stackRow` 保留 Callstacks.txt 原行号，代表 5235/5236/5009；函数标签与地址范围核验分列。
- `capture-receipt.json / mono-native-ranges.json / args-attribution.json / window-analysis.json`；
  两轮 runner、identity、process-finalization、Slot 前后审计；复算脚本也仅在输出根。
- 原生 main_args 权重含子调用/GC，不是自身独占成本，更不是 57% 分配或可得收益。
  无匹配 PDB、托管尾栈部分 unwind 不可信；真实对象分配事件与逐帧线程调度均 UNCOVERED。
- 两轮 frame ledger dropped=0，但顺序违规分别 A/B=1376/1099、533/258，不能作可靠子帧归因。
  采样器 CPU 合计 2.859s，未做无采样器同配置对照；正常 FPS/轨迹/特效不算通过。
- 六个 Slot 文件内容/元数据及正式插件、游戏 exe/配置未变；首轮 Unity Analytics 有增删/元数据变化，
  不声称整个存档目录隔离成立。第二轮 save waiver 也不是隔离验收。

## 清理与接续

本轮已审临时副本的递归清理被工具策略拒绝，**BLOCKED，删除 0B**，未改换方式重试。
截至收尾盘点输出根约 426.6MB：首轮 212.4MB、直达轮 166.6MB、解包采样器 29.2MB、
其余为工具/原始采样/CSV/回执。raw trace/帧表/脚本/身份仍是 #293 活跃证据；
runtime、完整存档备份和重复 frozen inputs 是策略阻止的待清理残留，不伪称保留必要或已清理。
`cleanup-blocked.json` 保留拒绝范围；用户级 profiler 设置/符号缓存未删除，未改游戏设置。

下一步只按 #293 做测试侧小验证；不要求补齐整个 #290/#291 或所有 Boss 后才能判断该热点。
本轮没有产品修复，#23/#242/#288 旧结论与失败不改。
