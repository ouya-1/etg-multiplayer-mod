# 收口进度 K 轮（2026-10-18 00:00 – 01:20）：补跑中断批次 + #58/#62 原生结论

## 一、"31 个任务"的真相：没在跑，也没全废

用户问「刚刚不是有31个任务在跑吗」。查证：那是**两个 workflow** 的合计，
**全部停在 23:58**，之后零新输出（现在是 00:14+）。

| workflow | 启动 | 成功 | 失败 |
|---|---:|---:|---:|
| `w7-register-drivers`（23:45） | 8 | 0 | 8 |
| W7 批量（19:39 起） | 45 | 12 | 25 |

**关键：失败 ≠ 白干。** 死之前它们已经改了磁盘：

- 12 个成功的 → **全部落成提交**（`3c28c08` #58 / `1c75cb6` #68 / `9c959df` #70 /
  `b72ac44` #72 / `847d43a` #77 / `6103e3d` #80 / `9550f42` #82 / `c62cde0` #50 /
  `fdd2e80` #61 / `5994dbc` #64 …）。
- 失败的留下 **5 个未完成驱动**在盘上：w10/w14/w15/w17/w20。

**`resumeFromRunId` 用不了**：它要求同一进程内 resume，这两个 workflow 已终止，恢复入口没了。
但活没丢，所以按用户要求**新开补跑**，并发上限 10。

## 二、补跑：把 5 个"半成品"做成可用

| worktree | 票 | 死前状态 | 我这轮做了什么 | 提交 |
|---|---:|---|---|---|
| w14 | #73 | 驱动+json+wrapper 齐，未登记 | 补 5 处登记 | `69ead14` |
| w10 | #69 | 驱动有，编译错 | 登记 + 修 CS0102（常量与方法撞名） | `a9a3768` |
| w15 | #74 | 驱动有，编译错 | 登记 + 修 CS0103（大小写笔误） | `b5e6af3` |
| w20 | #81 | 驱动有，编译错 | 登记 + 补字段与本地 join 助手 | `498d17d` |
| w17 | #78 | 驱动+json 齐，缺 wrapper | 补 wrapper（`d7c8429`）+ 驱动入库（`61f1a37`） | 2 个 |

登记一律**幂等**施加，判据用 `_hpcheck/check-source-list.ps1`（复刻 build2 的正则抽取），
逐个确认 `in-source-list=1`；编译一律 `exit=0 sources=65 errors=0`。

**另抓到 w13(#72) 一个真缺陷**：驱动声明 `InstanceId = "circleburst-challenge-links"`，
但实例记录文件叫 `circleburst-challenge.json`，wrapper 也指旧名 →
一跑就在 `run_real_play_probe.ps1:143` 抛 `Unknown native projectile instance.`。
改名 + 修 wrapper 断链：`4f4627c` / `3aabf3b`。

**仍缺的**：w10/w15/w20 有驱动能编译，但**没有实例记录 json、没有 wrapper** →
跑不了原生。这是"欠实现"的另一半，未完成。

## 三、#58 原生：两次失败，均为夹具侧，已退回修正

**第一次**（夹具 `3c28c08`）：`InvalidCastException`，抛在写证据路径。
根因 `GatlingGullRocketInstance.cs:1924` 参数不成对——
`"markerSprite", flight.markerSpriteName, flight.markerSpriteName != null,`
少一个键名，bool 落到键位上被 `(string)` 强转。
**已修** `fcb6f18`（只补键名 `markerSpriteResolved`，不动断言语义）。

**第二次**（夹具 `fcb6f18`）：写盘通了，但两侧同报
`the measured window contained no frame with a live rocket (1203 frames sampled)`。
而原始日志显示火箭**真的发了 16 枚**（`GATLINGGULLR spawn ordinal=0..15`,
`prefab=GatlingGull_Rocket`），**16 spawn / 0 despawn**，且 16 条全是 `attributed=False`。

两条夹具侧根因（都在驱动里）：
- **A** `:325-330` 归属判定把 16 枚全判成"不属于本票"（`wanted != prefab.name` 之一不成立，
  本次证据**分不出**是哪一个）→ `round = -1`。
- **B** `:705` 活弹计数用 `flight.projectile`，而 `:342` 在 spawn 当帧取到的组件尚未初始化
  （spawn 行 `sprite=` 空、`size=0x0`、`damage=0`；帧表 `worldProjectiles` 列全程 0）。

**处置：退回修正**（评论 4737 + 标签 待验收/证据与范围/部分覆盖）。
不是"卡住了"——本票此前从未被退回，规则允许一次退回。

## 四、#62：补修后复测失败，此前"通过"不成立，已更正为「卡住了」

先前以 `30a0330` 判「通过并 closed」。之后按静态复核意见补修一处**真的数据竞争**
（`af126de`：payload 按引用持有 `cheeseRemoteRows`，B 侧每帧采样与序列化线程读同一张图），
复测**失败**：`The client never received host centre-wheel id(s): 300`。

**判定链**（都带原始输出）：

| | 值 |
|---|---|
| A 发布 world id | 720 wedge + 3 wheel + 240 fragment = **963** |
| B `remoteProjectiles` | **962** |
| GAP | **1**，缺的正是 **300** |

**排除三种误判**：
1. **不是夹具上限**：`cheeseRemoteIdsDropped == 0`（真触上限会被 `:1726` 升成 UNCOVERED）。
2. **不是我的补修引入**：同形态在 `1b23c0e`（我改之前）就出现过，缺 **319**。
3. **不是 Performance 特有**：本轮就是 Performance。

三次独立跑缺的是**不同的随机一个** fragment（319 / 无 / 300）⇒ 偶发。

**同一根因第二次出现**（comment 3 记 319，本轮 300）⇒ 按规则转
「卡住了」（评论 4733 + 标签 卡住了/证据与范围/部分覆盖）。
缺的是**业务判决**：这个"240 里偶发漏 1 个"要不要算进 #62 的验收面。

## 五、抬头

- 并发：补跑用 3 路 editor + 1 路 checker，实机**一次一票**。远低于上限 10。
- 修正一处我先前的方法错误：`_hpcheck/odd-arity-scan.py` 我写的"参数不成对"扫描器
  **噪声太大**（注释里的 `#`、跨行三元表达式都误报），已放弃把它当判据，
  #58 那处是靠**原生原始栈**定位的。
- 票据状态：本轮**未新增任何"通过"**。#58 退回修正、#62 转卡住了。

## 六、下一步

1. #68（`etgm-w7w09`，`1c75cb6`，`metalgearrat-laser-hold`）原生跑测**已派出**。
2. 依次：#70 / #72 / #77 / #78 / #80 / #82（各自 worktree 已就绪，json+wrapper 齐）。
3. w10/w15/w20 补 json + wrapper（欠实现那一半）。
4. 18 张无驱动票属欠实现，不是收口候选。
