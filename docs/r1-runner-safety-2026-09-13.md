# R1 Runner 安全修正与当前证据

## 最新核验：R1 交付

本节优先于下方历史的“未实开/不再启动/未达 INFRA-READY”。用户后续授权由 Agent 判断直接实开；
已完成九房四端、参考用例和故障验证。当前 **R1-INFRA-READY，产品/公共 DoD 未关闭，不进入 R2**。
完整逐端证据及旧失败保留情况见 [交付记录](r1-delivery-2026-09-13.md)。

- 最终安全合同 `r1-safety-20260913-213010-703` 为 9/9；只操作无窗口自有 helper，不启动或停止用户游戏。
- `r1-suite-20260913-211546-179-native-control` 四端各 15/15，正常开局没有测试房/资源；
  同前缀 `load-failure` 四端主动装载失败后各 20 个资源全部销毁、hook=0；raw 结果仍 INVALID。
- 同前缀 `startup-timeout` 仅 A 在响应正常菜单中等待到启动截止后回收；B/C/D 未启动，不制造 Windows 未响应。
- `204037-740-native-control`、`205742-184-terminal` 两个 suite attempt 真正触发心跳保护，进程被回收、正式输入未变；
  原记录仍 INVALID，随后用新 attempt 补跑，不自动重试产品断言、不放宽 watchdog。
- fixed launcher、每端独立 runtime/config/plugins/save、Job 回收、cursor guard 全程保留。没有改变防火墙规则；
  稳定 EXE 路径减少重复提示来源，不承诺 Windows 永远不再询问。

## 范围

仅 R1 测试侧增量。已有 IP 四人联机与 B0/H1/H2/C/E1/G1/G2-lite 保留。
产品源码、构建/部署 DLL、协议 17、恢复格式 2 未改。没有调用 `build_and_run.ps1`。
当前不是 `R1-INFRA-READY`，不进入 R2，公共 DoD 未关闭。

## 已处置的桌面干扰

1. 原 runner 在每个时间戳目录复制并启动 `EtG.exe`，防火墙为各路径分别保存规则。只读查询确认了这些记录，没有删除规则、添加放行规则或关闭防火墙。
2. 现改用固定的 `build/r1-runtime/EtG.exe`，通过当前 Doorstop 已支持的 `--doorstop-target` 指向本轮 `runtime/BepInEx/core/BepInEx.Preloader.dll`。当前 BepInEx 源码反编译确认其 root 来源为该目标路径。四端实测日志确认 plugin/config/save 路径均隔离，正式文件未变。
3. 原生 `GameCursorController.ToggleClip` 将鼠标裁剪矩形写为 `(0,0,Screen.width-1,Screen.height-1)`，`Start/DrawCursor` 还按已保存的全屏偏好设置 `Cursor.lockState`。窗口命令行并不能禁止这些行为。隐藏测试窗口不等于没有桌面副作用。
4. 用户报告后，按 process.json、PID、可执行文件路径、命令行中的本轮路径核验并停止 PID 30660，调用 `ClipCursor(NULL)` 返回 true，检查没有残留 EtG 进程。不修改原失败 attempt；附加 `safety-stop-note.json` 解释安全中止。
5. 测试插件增加 `TestDesktopGuard`，只在带隔离标记及 `-etgm-no-desktop-input true` 时启用。钩住原生 Start/DrawCursor/ToggleClip/OnDestroy 的桌面行为，保留真实的原始 clip rectangle，退出时撤销本测试 hook。不改产品实现或用户偏好文件。
6. runner 增加 Windows Job 的 `KILL_ON_JOB_CLOSE`。只把本次 Start-Process 返回的进程加入 job；父 runner 异常退出也会回收它们。增加每秒 fixture 心跳、5s 未响应检测、10s 心跳超时、STOP 文件入口、退出 cursor 恢复。
7. exact flow 限制最多 4 次构建尝试及 30s 首层等待，增加被拒 composite 的节点证据。超限是设施 INVALID，不能用无限生成重试掩盖。

**游戏启动现需显式 `-LaunchGame`。本文记录后没有再次启动游戏。光标 hook/生成限次已编译，尚未经过新的 Unity 实机安全探针。**

## 已实测

| attempt / 工具 | Host | Client1 | Client2 | Client3 | 判定 |
| --- | --- | --- | --- | --- | --- |
| `r1-20260913-145234-327` | 18/20 | 18/20 | 18/20 | 18/20 | probe 地图一致，移动协程交叉取消，真实走门失败；infra INVALID |
| `r1-20260913-151149-104` | 21/21 | 21/21 | 21/21 | 21/21 | 固定 launcher、exact room、真实走门、三个远端 body 通过；每端 setupTeleport=1/nativeDoorWalk=1，layoutHash=`1165c1ad` |
| `r1-20260913-151343-645` | 8/9 | 8/9 | 8/9 | 8/9 | 完整 groups 布局原生生成失败；infra INVALID/product NOT_RUN |
| `r1-20260913-152042-398` | 安全中止 | 未启动 | 未启动 | 未启动 | 调整分组图后仍重复生成，用户报告桌面干扰；不是产品反例 |
| `r1-safety-20260913-153235-118` | 8/8 离线安全断言 | 不适用 | 不适用 | 不适用 | 仅无窗口 PowerShell sleep helper，没有启动游戏 |

probe 的 21/21 是 fixture checks，另有每端 2 个 PRODUCT-PASS；不能外推为完整 T01/T02 或九房验收。
截图在对应 A/B/C/D 目录。所有已完成 runner attempt 的 protected input 对照均未变。
`r1-20260913-152945-577` 是安全插件首编译失败（已有 partial 中有 Update，已改为 LateUpdate），失败编译记录保留。
`r1-20260913-153234-388` 是安全插件修正后的编译成功，不是 Unity 实测。
最终离线编译 `r1-20260913-154132-481` 再次通过，写有 COMPILE_ONLY/product NOT_RUN/gameLaunched=false。
与接续归档比对的 60 项保护输入（含 52 产品源码、正式插件/配置/Slot 存档及产品 DLL）变化为 0；
三个相关 PowerShell 脚本语法解析通过。

## 可执行入口

离线编译，不开游戏：

```powershell
.\tests\run_r1_dungeon.ps1 -CompileOnly -TestLayout groups -CaseSet facility
.\tests\test_r1_process_guard.ps1
```

无 `-LaunchGame` 调用 R1 实机入口会明确拒绝，不隐式四开。`-CompileOnly` 只报告 COMPILE_ONLY/product NOT_RUN。
恢复实机验证前需要先进行获准的单实例 cursor/超时安全探针；不能直接恢复四开。没有声称该探针已经成功。

## R1 状态

- 已实现：九房 JSON、分组资源、精确锚点、native flow 工厂、53 项旧测试迁移表、隔离 fixture 编译/launcher、初版 manifest、产品只读观察适配、probe 原生门路线、安全保护。
- 已实测：上述 probe 四端、保护输入不变、8 项离线进程所有权/异常回收/启动门禁。
- 失败：完整九房布局原生生成，R1-M01/M03 不满足；安全中止 attempt 保留。
- 未测：新 cursor hook、生成上限和心跳 watchdog 的 Unity 行为。Job 正常释放和 runner 直接退出的离线回收已测，不能代替 Unity 光标验证。
- 未完成：T06 原生 placeable 实例化、完整 case 注册/统一阶段机、event-key oracle 接入、机制武器序列、可重放故障代理接入、T07/T08/T09 全部迁移与效率对照、三次确定性和 M01-M06/O01-O06 的联合验收。
- 外部条件：后续实机工作必须以不干扰用户桌面为前提；本轮不再自行启动游戏。此约束不授权修改产品、安装依赖或改系统防火墙。

历史 `676/676`、`18/21` 未在本批重跑。原 currency 单跑归档 DLL 是 `650B9139...`；
原 environment 单跑是 `BAE345A6...` 且 Host 原始结果为 146/146。冻结整轮 environment 的失败是 event3 基线竞态，不是启动挂起；历史原文与日志均保留。
