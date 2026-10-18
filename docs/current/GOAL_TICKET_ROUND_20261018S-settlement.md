# 票收口 S 轮 — #64/#65 通过关票、#47 修复验证、候选钩子路径穷尽（2026-10-18）

本轮从 R 轮接续。核心产出：**两张票真正收口**，以及一条**跨票 charged 缺陷的实测更正**。

## 一、本轮的票结论

| 票 | 贴纸 | 关键读数 / 证据指针 |
|---|---|---|
| **#65** | **通过（已关闭）** | wrapper 假阳性根因定位并**证伪原判据本身**：原脚本在平台只擦到槽位时自己会把圆交点写回槽位附近（row 43 偏移 0.0016，平台在 3.998/半径 4 处），「被抑制必移动 >0.005」不是原版不变量。改比对驱动器已有的只读镜像。Motion `native65b` + Performance `native65c` 两轴 `PASS`、`childExit=0`；A 582/2184 判据全 True；客机 `remoteReceived=256`、`remoteOnScreenSamples=55312`；p50 16.60 / p95 20.13 / p99 21.77 / max 118.08；`frameDrops=0` |
| **#64** | **通过（已关闭）** | 360 tick 寿命在原场地**结构上不可达**（直落 Speed 6 = 36 单位，默认 40x30 只有约 23 单位，实测卡 235 tick）。新增 `TallLane` 布局 `T00ARENAT64`（40x64，宽度不变，脚本硬编码 `HalfRoomWidth=17f`）。改后 `longestNativeLifetimeTicks` 235.0 → **360.0**、`fullLifetimeShots` 0 → **817/1589**，360 已从 `uncoveredItems` 消失。Motion `native64f` + Performance `native64g` 两轴 `PASS`；性能 p50 16.58 / p95 20.34 / p99 22.20 / max 96.51，峰值同屏 435 发，`frameDrops=0` |
| #47 | 退回修正 | `bedc532` 的 charged-first 重排**已验证生效**：`charged=False variant=0` → `charged=True variant=4`，判据 `the discovered module is the charged one the engine really fires from` 转 True，`pulseCharging=True` 按住 81 帧后释放。但 `created=0` 还剩第二层未定位（引擎判定点 `Gun.cs:4132` 要求 `maxChargeTime>0`，本轮该值为 0；驱动判据只断言了 `IsCharging`），未做结论 |
| #21 | 退回修正 | 两轮共 **9 个候选钩子全部被独立核验反驳**（本轮 4 个 + 此前 5 个）。房间钩子路径已穷尽。另从源码把一条`unverifiable` 改判为**已证伪**：`MainMenuFoyerController` 只借用暂停菜单的 `OptionsMenu`（`:336/376/386`），从不显示 `PauseMenuPanel`，所以 #19 的上传行在主菜单/前厅不可达 |
| #19 | 退回修正 | R1 可达性由 `unverifiable` 改判为**未满足**（见上）。另三条关闭阻塞保留 |
| #66 / #67 | 退回修正 | 换层冻结**未再命中**，但换了新签名：A 侧帧循环跑到 217.7 s（心跳 13727/13638 完整），而 A 探测协程在 round 0 的 33.2 s 之后停止推进，连累 B 在 `dragun-rocket-evidence` 屏障等到 206 s 超时 |
| #36 | 退回修正 | 补一条行号级观察：验收用的净空是**整组中心轴**的（`RealPlayProjectileInstance.cs:386-392`），失败判定用的是**每发自己的方向**（`RealPlayRedShotgunInstance.cs:945`）；失败集合恰是 4 发偏轴弹、0° 那发通过。**未做归因结论** |
| #236 | 跨票阻塞 | 加 3 个换层/检查点候选的独立核验（全部不能坐实）。最有价值的一条：`CompleteCheckpointBarrier(false)` 的 20 秒救援是 **Update 驱动**，主线程一旦停住就执行不到 —— 与实测「单帧 1.95 s 后再无下一帧」一致。**下一步应抓主线程栈，不是继续加候选** |

## 二、本轮的自我更正（重要）

我此前写「#43/#45/#47/#48 的 `created=0` 是同一条夹具缺陷、四票必须一起修」——**这是错的**。
逐票核各自那一轮的 `charged=` 实测行：

| 票 | 枪（实测） | 自己那轮的 `charged=` | 结论 |
|---|---|---|---|
| #47 | `Black_Hole_Gun` | 改前 `false variant=0` → 改后 `true variant=4` | 真缺陷，已修并验证 |
| #48 | `Lemon Hand Cannon` | **本来就 `charged=True`** | 无此缺陷，**不应改** |
| #43 | `M79_Grenade_Launcher` | `charged=False` | 该枪**真的没有蓄力路径**，顺序与它无关 |
| #45 | 非蓄力安装伤害 | 不做模块发现 | 与它无关 |

已发更正评论（#47 comment 4926）并改掉对应记忆条目；**没有**把 `bedc532` 机械移植过去。

## 三、本会话提交（origin/main → `eaab029`）

```
eaab029 test(#64): 新增高通道布局 T00ARENAT64，让 360 tick 寿命可观测
a58b481 test(#65): 门禁改为对照驱动器自己的原始公式镜像——被抑制的弹不必移动超过 0.005
bedc532 test(#47): 模块发现改为先查蓄力表——本票量的是蓄力路径
```

## 四、方法教训（本轮新增）

1. **`git apply` 报告「Applied cleanly」≠ 语法成立**：给单语句 `foreach` 加前置块时漏配对 `}`，
   三向合并干净、退出 0，但原生 runner 首轮就 `error CS1513` → `Probe compile failed.`。
   教训：改 C#/PS 后、跑原生前先做一次廉价语法检查（花括号计数或离线编译）。
2. **heredoc 里不加引号的定界符会被 shell 展开反引号**：回执里 `` `FRAME_HEARTBEAT_STALLED` ``
   被当成命令替换成空串，发出去了才发现。已用 PATCH 修正（#66/#67 comment 4936/4937）。
3. **`wf-editor` 可能只分析不写文件**：#52 第一路读完源码、返回长篇分析、零文件。
   重新派单时把它的分析结论一并附上并明确「先写代码」才产出。

## 五、清理

删除被取代的 #64 运行目录 5 个（`native64a/b/c/d2/e`，共约 418MB），删除 `build/check65`、
`.claude/worktrees/agent-a9dda34a…`。保留 `native64f/64g`（#64 冻结证据）、`native65b/65c`（#65）、
`native47c/47d`（#47）、`native66b/67a`（#66/#67）与 `build/evidence-47b`。

## 六、未覆盖 / 下一步

- 换层冻结根因仍未定；下一步应抓主线程栈。
- #47 的 `created=0` 第二层未定位。
- #66/#67 的 A 侧协程阻塞点未定位。
- #49/#52/#57/#59/#60 五个驱动的实现本轮已派单（各在独立 worktree、离线），
  产物回来后逐个集成、编译、再各跑一次原生。
- #63 的「通过」实测于分支 `w1-integ2`（`adb29e1`），**不在 main**；main 上无 rat cheese 驱动/记录。
  该分支相对 main 的 diff 含对其他票的大量删除（-15138 行），**不适合整体合并**，需按文件精挑。
