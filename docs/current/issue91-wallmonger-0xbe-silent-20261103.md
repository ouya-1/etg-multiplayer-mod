# #91 Wallmonger：0xBE 沉默的真因是原生受击闪光克隆了材质（2026-11-03）

关联 [#91](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/91)、
[#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332)。

上一轮把根因记成「集合名判据与 bundle 里的空 `m_Name` 不符」。**那个判断是错的**，
本轮用只读诊断拿到了运行时真值，否决了它。

## 运行时真值（窗口 `goal-20261103-i91d`）

诊断在 `Capture` 拒绝的同一帧按判据链逐项复算，逐部件打印：

```
frame ended=0 parts=7 sequence=1 resolver=set
part=0 reason=material-key key=0 present=1 visible=1 sprite=38 collection=Boss_Demonwall_Collection material=lit cutout perp (Instance)
part=1 reason=ok key=2 ...
part=2..5 reason=ok key=1 ...
part=6 reason=ok key=3 collection=Shadow_Collection material=shadow material
```

集合名**完全相等**（`Boss_Demonwall_Collection` / `Shadow_Collection`），
材质也都非空。唯一不过的是 **part 0 的 `key=0`**，而它的材质名带 `(Instance)` 后缀。

## 真因

原生 `decompiled/HealthHaver.cs:1123`：

```csharp
Material material = spritesToFlash[i].renderer.material;   // 读 material 会复制
```

`renderer.material`（不是 `sharedMaterial`）在首次访问时让 Unity **克隆**一份材质。
DemonWall 的躯干被命中一次（同窗 diag `enemyStatus[...:flashNative=1]`）后，
它的存活材质就再也不是 `collection.materials[i]` / `materialInsts[i]` 之一，
`DemonWallDeathResources.MaterialKey` 于是永远返回 0 → `Capture` 返回 false →
`TickDemonWallDeathSender` 每帧抛 "not represented" → `EndDemonWallDeathCapture` 先跑 →
**整条 0xBE 通道终态沉默**。

这不是夹具特有：真实对局里 Boss 必然挨打，所以**每一场真实 Wallmonger 战斗**都会这样。

同族先例：`src/EtgMultiplayerBashelliskDeathResources.cs:208-213` 已经记过同类教训——
「比较这些字段正是杀死死亡流的那处错误」。

## 修法（产品改动 6 行）

`src/EtgMultiplayerDemonWallDeathResources.cs`：先按材质表匹配（保住槽位覆盖的语义），
匹配不上时按 sprite 定义里的 `materialId` 取槽位。克隆没有可识别的身份，
而 `SafeDefinition` 已经核过该定义指向材质表，所以这不是放宽，是按原版规则补上身份。

```csharp
for (int i = 0; i < authored.Length; i++)
    if (state.Material == authored[i] || state.Material == instances[i]) return (uint)i + 1;
return (uint)collection.spriteDefinitions[state.SpriteId].materialId + 1;
```

Shadow（part 6）走另一条分支，同窗已实测 `key=3` 正常，未改动。

## 原生读数

修前 `i91b`（8 项失败、通道沉默）；修后跑了两版候选：

| 项 | 修前 `i91b` | 宽版 `i91e` | 窄版 `i91f` | **出货版 `i91g`** |
|---|---|---|---|---|
| failed | 8 | 4 | 5 | **5** |
| `DEMONWALL-CAPTURE-MISMATCH` | 7 | 0 | 0 | **0**（诊断已移除） |
| `DemonWall death send failed` | 1 | 0 | 0 | **0** |
| `DemonWall death stream failed` | — | 0 | 0 | **0** |
| `replay-death-eyes` | FAIL rows=0 | **PASS** 512 | **PASS** 512 | **PASS** 512 |
| `replay-death-oil` | FAIL rows=0 | **PASS** 512 | **PASS** 512 | **PASS** 512 |
| `replay-body` | FAIL seen=False | **PASS** True | **PASS** True | **PASS** True |
| `replay-terminal` | — | PASS | PASS | **PASS** |
| `cross-peer-wall-position` | FAIL 0.875 | PASS 0.182 | FAIL 1.257 | FAIL 1.212 |

出货版候选 `local/issue4-20261103-081103381-75198cb0/`（`stage=compiled`），
窗口 `goal-20261103-i91g`：`checks=50 failed=5`，与窄版 `i91f` 逐项一致，
两次独立窗口复现同一结果。

`i91f` / `i91g` 的 `cross-peer-wall-position`（1.257 / 1.212）与 `i91b` 的 0.875
属于**修前就存在的独立问题**：它随窗口抖动（`i91e` 0.182 通过），
不随本修复变化，也不是本修复的目标。窄版与宽版在 0xBE 相关格上读数完全一致。

## 仍未解决：`replay-ended`

客机 `terminalSeen=True`、`seen=True`、7 个部件全部见到、`errors=0`，但 `ended=False`。

原因是**主机侧到窗口结束都没有发出终态帧**：`Capture` 只接受 `sample.Ended`
（`demonWallCaptureRoutine` 置 `capture.frame` 的全是 `!Ended` 分支，
`EndDemonWallDeathCapture` 造的 `Ended=true` 帧**从不写入 `capture.frame`**），
于是终态包永远只在 `capture.frame == null` 时才可能被编码——而那个条件在循环里恒不成立。

同窗主机读数（`death/body/rows`）：到 `frame 4962`（stage=retire）躯干**仍在场**、
`heightOffGround=-1.5`、`clip=die`。也就是说**原版尸体并没有消失**，
夹具期待的「重放结束」在当前判定下本来就等不到。

这一条本轮**不修**：改它要么让客机在尸体仍可见时收掉重放（视觉上会早退），
要么给终态单独开一条发送路径（动通道语义）。两者都需要先确认原版尸体的真实退场时机，
本轮没有取得该证据。保持缺证，不勾。

## 同轮未过的另一条

`death-body-collidersFlipped`（A 端，`flipped=False total=6`）是原生 flip 循环
（`DemonWallDeathController.cs:84-89`）把 6 个 PixelCollider 全禁用后
夹具判据要求的翻转未被观察到。它与 0xBE 无关，本轮未处理。

## 边界

- 同机双端、正常难度；Steam/异地四端由 #15 追踪。
- 性能轴未测。
- 离线套件 `test_demon_wall_death.ps1`：565 checks / 256 mutants / exit 0。
  其中 `host unknown material closes instead of guessing` 与
  `visual unknown clone rejected` 两条断言**按新事实改写**（见下），
  mutation 锚 `host-material-resolver` 同步改为返回 0 的变异体。

## 改写的两条断言

它们原本写死「克隆材质必须让通道关闭」。本轮原生证据证明那正是沉默的来源，
因此改为断言「克隆按定义的槽位继续发」，并新增一条用非 0 `materialId`
验证槽位确实来自定义而非硬编码 1：

```csharp
Check(resources.MaterialKey(0, state) == 1, "visual cloned material resolves to authored slot");
f.collection.spriteDefinitions[63].materialId = 1;   // 非 0 槽
Check(resources.MaterialKey(0, state) == 2, "visual cloned material follows definition slot");
```

真正的拒绝面（表外集合、越界 part、缺材质）由原有断言继续覆盖。

## 清理

窗口 `goal-20261103-i91b`、`i91c`、`i91d`、`i91e`、`i91f`、`i91g` 全部删除（约 300 MB）。
候选只保留出货版 `issue4-20261103-081103381-75198cb0/`；
`becab1c2`、`a7cc6235`、`247d9c02`、`fa2bc573` 四份已删除。
