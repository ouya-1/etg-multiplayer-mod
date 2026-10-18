# 票收口 Q 轮 — #22 通过收口、#81 接线打通、跨票换层冻结定位（2026-10-18）

本轮从 P 轮接续。核心产出：**第一张真正收口的票**，以及一条**跨票产品缺陷**的定位。

## 一、本轮的票结论

| 票 | 贴纸 | 关键读数 / 证据指针 |
|---|---|---|
| **#22** | **通过（已关闭）** | 全树 26 处 `MidGameSerialize` 的 `data.Add` 一手枚举；唯一越界来源是 `BankBagItem`/`BankMaskItem`/`PaydayDrillItem` 的 `null` 字符串字段（`decompiled/BankBagItem.cs:63-66` 等三处同形）。修复 `46fdee4`（2026-10-14）已在 origin/main。离线正反控 `tests/test_equipment_state_primitives.ps1` **24/24**，含 9 类拒绝全保留。票面自述「当前仅普通 CLR/元数据，不执行 Unity 原生」⇒ 实机不在本票范围 |
| #41 | 退回修正 | A 80 True/2 False；两条 False 皆是夹具自己的容量常量（`RobotechMaximumSamples=48`、`RobotechMaximumStateRows=24`）**逐发顶满**；`frameDrops=0`，B 侧 84 全 True ⇒ 非产品缺陷 |
| #64 | 退回修正 | 两处 wrapper/夹具接线缺陷已修：`f8c53d8`（wiggle 分支漏调 `NegativeSpaceValidateLifetime`）、`d998669`（per-tick 块只属 Motion 轴）。Motion 轴判据全绿（A 593/B 16，`frameDrops=0`）；Performance 被跨票冻结挡住 |
| #40 | 退回修正 | 夹具修复 `cadc818` 见效：`dispatched/fireEntries/ammoSpent/spawned` **四计数全为 6**，128 帧采样容量按窗口算出，`frameDrops=0`。两条 False 已归因：产品侧无缺陷（6 发逐发向 `drivenAimAngle=191.87` 收敛、`turnViolated=false`），是判据要求了**收敛后不可能成立**的合取，加上射程终止观测不足 |
| #81 | 退回修正 | **执行侧六处接线缺陷全部修掉**，驱动首次可编译/可起游戏/可跑完入场与死亡演出（`native81g`：A 3711/B 1438 帧，含 `B-blobulord-death-done.ok`） |
| #21 | 结论（非贴纸） | 5 个候选钩子全部反驳，结论已存 P 轮文档 |
| #37 / #36 / #65 | 退回修正 | 见 P 轮文档 |

## 二、跨票产品缺陷：换层检查点上的间歇性冻结（已挂 #236）

本会话 4 次命中，**冻结角色不固定、用例无关**：

| 轮次 | 用例 | 冻结点 | 停在 frame | 单帧 |
|---|---|---|---:|---:|
| `native81d` | `bossintro-blobulord` | B | 109 | 1947.8 ms |
| `native81h` | `bossintro-blobulord` | B | 235 | 1942.8 ms |
| `native64d` | `dragun-negative-wiggle` | **A** | 1259 | 1976.7 ms |
| `native81g` / `native64c`（对照） | 同上 | — | 跑满 | — |

共同点：单帧 1.94–1.98 s；都发生在
`Checkpoint barrier started: destination=tt_castle players=2` **之后的换层**里；
`.ok` 只剩 `*-selected.ok`；`realplay.log` 停在 `WAIT native floor 1`；
主线程 `waitReason=UserRequest`、CPU 不再增长。

**已排除**：`Time.timeScale=0`（客机日志 `timeScale=1`）、去抖救援未生效
（`gateRescue:942`）、竞技场（同 DLL 同竞技场多次正常）、泳道内 Boss 专属路径
（`native64d` 是弹幕用例，没进 Boss 房）。

⇒ 定位范围收到 **`Checkpoint barrier` → `floor 1` 就绪** 这段共享路径。
它挡住任何需要换层后观测的用例，是本会话最高优先级的阻塞。

## 三、本会话提交（origin/main 已同步到 `d998669`）

```
d998669 test(#64): per-tick 相位/边界块只属于 Motion 轴
cadc818 test(#40): InputGuided 夹具改真实跨帧按下/保持/松开 + 采样容量按窗口预分配
a5aef52 test(#81): 补齐水滴王驱动的六处接线缺陷，使其首次可执行
85e322b test(#81): 把水滴王驱动、实例记录、原生包装与 runner 三处登记接进 main
f8c53d8 test(#64): wiggle 分支也要执行 NegativeSpaceValidateLifetime
```

产品源码全程为 `84b7891`（`src/` 无改动）；所有改动都在 `tests/`。

## 四、方法教训（本轮新增）

1. **误判「文件缺失」前先 `git ls-files`**：我曾据「路径不存在」断定 #42–#48 的包装脚本缺失，
   派出 5 路编辑；实际它们 `9e5da04` 就已提交。子代理自己查出了矛盾。
   教训：路径猜名（`test_<id>_native.ps1`）≠ 文件名（`test_tachyon_endpoint_reverse_native.ps1`）。
2. **wrapper 抛错 ≠ 产品失败**：本会话三条退回（#41/#64/#40）的 False 全部来自**夹具/判据接线**，
   产品侧一条缺陷都没有。判产品前先读产品自己的日志与判据语义。
3. **`GetActiveEnemies(All)` 返回引用，可能为 null**：直接 `foreach` 会每帧抛 NRE，
   打断 `LateUpdate` 后继的心跳写入 ⇒ 被误判成冻结。已在 #81 加守卫。
4. **无参重载不存在时 `AccessTools.Method(type,name,new Type[0])` 返回 null**，
   Harmony 在 `Awake` 抛 `NullReferenceException: Null method for <assembly>`
   —— 探针会在首帧之前静默死掉，日志只有一行 warning。
   `GenericIntroDoer.EndSequence` 真实签名是 `(bool isChildSequence = false)`。

## 五、清理

删除 6 个无读数的运行目录（`native81a/b/c/e/f`、`native64d`），
`build/` **2797MB → 2585MB（回收 212MB）**。
保留：`native64b`（#64 Motion 全绿）、`native64c`（#64 Performance 对照全绿）、
`native81g/h`（#81 换层冻结与对照）、`native40a`（#40 读数）、`native43a`（#43 净空证据）、
`native41a`、`native65a`、`native36a`。`.tmpgoal/` 为本轮临时区，收尾清。
