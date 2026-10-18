# 票收口 R 轮 — 竞技场按实例扩容、#42–#46 接线与冻结（2026-10-18）

## 一、本轮收口的票

| 票 | 贴纸 | 关键读数 / 证据指针 |
|---|---|---|
| #45 | 退回修正 | `created=0`；跨帧输入机器**已验证可用**（6 次派发、脉冲逐帧走完 `1→2→3→0`）。13 条下游判据因 `created=0` 未求值。按票面自述口径记「夹具/来源层失败」，**不判产品缺陷** |
| #44 | 退回修正 | 重复 `oneFrameLife` 键**已修**（`7a4d185`，离线 13/13），证据首次完整落盘；`created=2` 且**伤害真的落地**（`candidateBHealth 100000→99900`，恰为 `expectedDamage=100`，另一敌人不动）⇒ 单选+伤害正确。三条 False 是夹具**读错对象**（`healthBefore/After` 读的不是被选中敌人） |
| #46 | 退回修正 | 票面记的两次 `STARTUP_NO_FRAME_HEARTBEAT` **根因定位并修掉**（`12614bb`，4 处接线缺陷）。修完后探针首次跑起来（A 心跳 3930） |
| #42 | 退回修正 | 场地净空已解除（新增长轴布局），**首次真的发射** `created=6`；双向净空 33.5/34.48 ≥ 32。余 4 条 False **无一能指实产品缺陷** |
| #43 | 退回修正 | 场地净空已解除：双向 30.0/30.57 ≥ 28.833（原为 4.0）；但 `created=0`，与 #45 同形 |
| #19 | 还欠实现→已接线 | 交付物 1（ESC 菜单上传入口）已实现并提交 `d2f8de6`，独立核验进行中 |

## 二、本轮的共享件：竞技场按实例选择布局（`655595c` + `a1bbd76`）

`tests/RealPlayProjectileInstanceArena.cs` 的几何抽成 `Layout`，顶部 API 委派给被选中者，
准入表把每个 id 与布局配对，选择是实例 id 的**纯函数**（无新命令行开关）。

- **默认布局逐字节未变**：`T00ARENA33` / 40x30 / guid `etgm-arena33-g138-77c98dcc6f820dcc` /
  roomId `1900348985` / clearance `23.333330`。
- **新增长轴布局** `T00ARENA80` / 80x40，出口格按宽度算出（39/40）；
  实测 `laneLong=39.000/39.000`、`laneShort=19.000`。
- 没有任何票的 `requiredClearance` 被调低，净空闸门未摘除，泳道搜索未放松。
- 启用者：#42（需求 32）、#43（需求 28.8328）。

## 三、跨票阻塞：换层检查点冻结（挂 #236）

本会话累计 **6 次命中**，冻结角色不固定、用例无关：

| 轮次 | 用例 | 冻结角色 | 停在 frame | 单帧 |
|---|---|---|---:|---:|
| `native81d` | `bossintro-blobulord` | B | 109 | 1947.8 ms |
| `native81h` | `bossintro-blobulord` | B | 235 | 1942.8 ms |
| `native64d` | `dragun-negative-wiggle` | A | 1259 | 1976.7 ms |
| `native45a` | `instant-room-damage` | B | 123 | 1939.6 ms |
| `native46e` | `raiden-multitarget-beam` | B | 137 | — |
| 对照（`native64c`/`native64e`/`native81g`/`native42a`…） | 同名用例 | — | 跑满 | — |

**决定性对照**：`build/native64e` 用与 `native64d` **完全相同**的命令与 DLL
在几分钟内跑出 `PASS`（A 5716 / B 4557），而同命令的 `native64d` 冻死 —— 间歇性得证。

探测：`Checkpoint barrier started: destination=tt_castle players=2` 之后的换层过程；
`.ok` 只剩 `*-selected.ok`；`realplay.log` 停在 `WAIT native floor 1`；
主线程 `waitReason=UserRequest`、CPU 不再增长。

## 四、本轮修复的探针接线缺陷汇总（都在 `tests/`，产品源码 `84b7891` 未动）

| 缺陷类 | 症状 | 涉及票 |
|---|---|---|
| `AccessTools.Method(type, name, new Type[0])` 取**不存在的无参重载** | `NullReferenceException: Null method for <assembly>`，探针在 `Awake` 就死 | #81（`EndSequence`）、#46（`ApplyDamage`） |
| 前缀**参数名与真实参数名不符** | `Parameter "X" not found in method ...` | #46（`sourceName`、`Destroy(obj)`） |
| `Field<T>("mod")` 取的是**探针自己的字段** | `NullReferenceException at RealPlayProbe.Field` | #46 |
| `GetActiveEnemies(All)` 返回**可为 null 的引用** | 每帧 NRE，打断 `LateUpdate` 心跳 ⇒ 误判为冻结 | #81 |
| 同一记录里**重复键**（`Dictionary.Add`） | `ArgumentException`，整轮证据不落盘 | #44 |
| 有界容量常量**顶满**后自判失败 | `rowsDropped>0` 但 `frameDrops=0` | #41 |
| wrapper 门禁**无条件**要求只在一条轴产出的证据 | 另一轴必然被拒 | #64 |

## 五、本会话提交（origin/main → `a1bbd76`）

```
a1bbd76 test(arena): #42/#43 启用长轴布局
655595c test(arena): 按实例选择布局，为 #42/#43 加大净空而不动任何判据
12614bb test(#46): 修掉探针启动期的三处 Harmony 接线缺陷
7a4d185 test(#44): 删掉同一证据记录里重复的 oneFrameLife 键
d2f8de6 feat(#19): mod 侧 ESC 菜单「上传诊断日志」入口（交付物 1）
3071943 docs: Q 轮
d998669 test(#64): per-tick 相位/边界块只属于 Motion 轴
cadc818 test(#40): InputGuided 夹具改真实跨帧按下/保持/松开
```

## 六、清理

删除已被取代的运行目录（`native45a`、`native46a-d`、`native44a`、`native64d/e`）。
保留本轮读数：`native42a`、`native43a/b`、`native44b`、`native45b`、`native46e`、
`native64b/c`、`native81g/h`、`native40a`。

## 七、未覆盖

- 换层冻结的**触发条件仍未定**（6 次命中里对照轮全部通过）。
- `created=0`（#43/#45）的**原因未定位**，两票可能同源：投掷/charged 配置下枪不开火。
- `#42` 的 `unbound=2773` / `rowsDropped=2581` 与 `ended=0` 未归因。
- #19 交付物 1 的独立核验结论未回。
- 各票 `Performance` 轴均未跑（原生同一时间只跑一张，先做 Motion）。
