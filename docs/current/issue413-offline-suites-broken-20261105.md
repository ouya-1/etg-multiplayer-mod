# #413 复活票离线套件已因产品演进失效（2026-11-05）

关联 [#413](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/413)。

#413 剩三项验收：**A4** 原生双端（掉坑致死 → 队友救起 → 能移动/开枪/矿车/电梯）、
**B1** 复活后状态层全清、**B2** 复活前后被动/枪械属性不变。

本轮想把 A4 之前能离线判的先跑掉，发现**两套离线套件都编不过**。

## 一、`test_revival_snapshot_ownership.ps1` —— 切片缺依赖

脚本按两个文本边界切产品源码（`tests/test_revival_snapshot_ownership.ps1:9-14`）：

```
ProtectCoopPlayer(  →  DownLocalPlayer(
RestoreCoopPlayer(  →  ApplyLocalCoopRevival(
```

实测编译错误（`build/revdiag1`，已删）：

```
Harness.cs(101,17): error CS0103: 名称"ValidateCoopNative"不存在
Harness.cs(129,13): error CS0103: 名称"ClearCoopGunHideKey"不存在
```

原因是产品在这两段之外**新增了方法**，而被切出来的方法体里已经调用它们：

| 方法 | 行 | 在切片内？ |
|---|---|---|
| `ValidateCoopNative` | `src/EtgMultiplayerLifecycle.cs:541` | ✗（落在 `DownLocalPlayer` 之后） |
| `ClearCoopGunHideKey` | `:572` | ✗ |
| `CoopHideRenderers` / `CoopOverrideCount` | `:546` / `:567` | ✗ |

第二段还依赖 `ClearInputOverride` / `RestoreCoopPlayerNative` / `RestoreCoopStatusLayer`。
把这些全收进来等于**切掉大半个文件**——和 #121 记录的两套切片测试是同一种失效。

## 二、`test_revival_receipts.ps1` —— 同类

`Compilation failed: baseline`（`tests/test_revival_receipts.ps1:39`）。
同样是「从真实源码切片段 + 用桩编译」这一形态跟不上产品演进。

## 三、我试过修，回退了

按「扩宽切片」这条路试了两版，都回退，因为越补越漏：

| 尝试 | 结果 |
|---|---|
| 边界 `ProtectCoopPlayer → RestoreCoopPlayer` | 缺 `FieldInfo` using 与 `OverridableBool` 类型 |
| 补 `using System.Reflection` + `OverridableBool` 最小桩 | 又缺 `settlementFinalized` / `HealthHaver.IsDead` / `Vitals.deaths` / `PlayerController.DeathsThisRun` / `IsClient` / `localLifePhase` / `LifePhaseDowned` |

第二版说明问题的性质：第一段区间一旦扩到 `DownLocalPlayer`，就把整个
**「玩家倒地」方法体**拖了进来，它依赖十几个产品字段和类型。
这不是「再加两个桩」能收口的，而是要**为这半个文件再造一套桩**——那已经不是测试，
是在重写一份产品副本。

所以按 #121 那两套同族的结论处理：**切片架构已失效，不再打补丁**。
两版改动均已 `git checkout` 回退，工作树里 `tests/` 无残留改动。

## 四、因此 #413 本轮不勾

- A4 需原生双端，本轮未跑。
- B1/B2 原本可以由这两套离线套件覆盖，现在它们编不过 ⇒ 无离线证据。
- 产品侧 `m_isFalling` 修复（`src/EtgMultiplayerLifecycle.cs:850` 附近）
  **已存在且未改动**，本轮没有动它，也没有声称它已验。

## 五、边界

- 诊断目录 `build/revdiag1` 与两套测试产生的空目录已在确认无活跃进程后删除。
- 本轮**产品源码一行未改**。

---

## 六、2026-11-07 补记：另外两套切片套件的同类失效

跑 #332 五候选整合的离线回归时又碰到两套，原因同族（产品演进后切片缺依赖）。

### 6.1 `test_companion_admission.ps1` —— **已修好**

2026-11-03 的 `283c65e0`（refs #412 #94）往 `HandleEnemyRemove` 里加了
`st.lastPacket` / `st.net` / `st.actor.transform.position`（让客机拿到尸体最后一帧位置），
但没同步 `tests/NativeCompanionAdmissionTests.cs` 的 stub。脚本自那以后编译失败：

```
inputs\Wiring.generated.cs(23,27): error CS1061: 'EnemyState' does not contain 'lastPacket'
inputs\Wiring.generated.cs(25,36): error CS1061: 'AIActor' does not contain 'transform'
inputs\Wiring.generated.cs(25,60): error CS1061: 'EnemyState' does not contain 'net'
```

这次补了 stub（`EnemyState.lastPacket` / `Vector3 net`、`AIActor.transform`、`Vector3.x/y/z`），
复跑 **310 checks / 0 failures**，与 2026-10-13 的历史记录一致。**这一套已恢复。**

### 6.2 `test_s2_integration.ps1` —— **仍失效，无输出**

它的表现是 **exit=1 且零 stdout/零 stderr**。原因不是「没抛异常」，而是脚本的
`trap` 里最后一行是 `exit 1`（`tests/test_s2_integration.ps1:895`），
`exit` 直接终止整个 pwsh 进程，`Write-Host` 打的诊断全被吞掉。
本轮临时插了一行写盘才拿到真实原因：

```
inputs\src-ProductMethods.cs(245,13): error CS0103: 名称"TickGoopBaselineCut"不存在
inputs\src-ProductMethods.cs(273,64): error CS0103: 名称"GoopTransferFloor"不存在
inputs\src-ProductMethods.cs(415,17): error CS0103: 名称"goopCutStage"不存在
inputs\src-ProductMethods.cs(415,51): error CS0103: 名称"AbandonGoopBaselineCut"不存在
```

`TickGoopBaselineCut` 由 `8cb9e742`（2026-10-21，refs #256）引入，
而 `test_s2_integration.ps1` 最后一次改动是 2026-10-14（`a22fceab`）——
**这套脚本自 10-21 起就没再编过**。按 §三 的同族结论，同样不在本轮打补丁。

**注意**：它「零输出」这件事本身会误导人把它当成 flaky 或环境问题；
真正原因是 `exit 1` 吃掉了诊断。以后判断这套脚本时不要以「没有输出」为据。
