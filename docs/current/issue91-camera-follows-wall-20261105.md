# #91 Wallmonger：客机战斗期不接管摄像机（产品缺口）+ 判据期望不成立（2026-11-05）

关联 [#91](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/91)、
[#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332)。

本轮**只改分析器判据，产品源码一行未动**，也未开新原生窗——
用的是已保留的 `native91vfxch-20261104` 收据。

## 一、判据缺陷：`clamped` 整片豁免

`analyze_wallmonger.py` 的 `camera-follows-wall` 原来是：

```python
if rows <= 0 or (bad != 0 and not clamped):
    FAIL_NATIVE(camera-follows-wall)
```

`native91vfxch-20261104` 是 `clamped=True` ⇒ **892/895 个坏行被整片豁免**，
窗口报 `PASS_OFFLINE 55/0`。夹墙前那 4 行里已有 3 行坏（残差 0.05 → 0.25 随帧增大）。

## 二、更深一层：期望公式本身不成立

去掉豁免后逐行核对，发现**不是产品在这条公式上不跟随**，而是公式不该这么用：

```
期望值（m_startCameraY - m_timer*speed）：48.00 → 39.44，单调，0 次回升，frame 5584 冻结
实写 override：46 次回升，总下降 11.08（公式 8.56）
即使 movement 仍在跑的 5448–5584 段，残差也从 0.05 涨到 6.45
```

原因在 `BehaviorSpeculator.UpdateBehaviors`（`decompiled/BehaviorSpeculator.cs:644-656`）：
`m_activeContinuousBehavior` 非空时**只跑它自己**，`MovementBehaviors` 整类被跳过。
所以 `m_timer` 会随攻击行为占槽而冻结——那是原生行为，不是缺陷。

⇒ **这一维缺的不是读数，是一个能证明「摄像机应当跟墙」的期望。**
给它 `clamped` 豁免会把 892 个坏行吞掉；不给豁免又会把量具缺陷报成产品缺陷。两种都不可信。

**改法**：该判据降级为只读——保留「必须有行」这一条结构性要求，
坏行数与最大残差作读数发布，不做判定。自检 20 → **22 项**，新增
`camera-no-rows`（判红）与 `camera-residual-is-reading-not-verdict`（残差大仍 PASS）。

## 三、由此暴露的真实产品缺口

查 override 为什么和公式无关时，客机侧的读数给出了另一件事：

```
客机 camera rows（窗口 1466 帧）
f 3000  manual=True   ovY 48.6  camY 48.6     ← 只有首帧被手动接管
f 3300  manual=False  ovY 48.6  camY 33.4
f 3943  manual=False  ovY 48.6  camY 33.4     ← 全程不跟
```

产品每帧写 `OverridePosition`（`src/EtgMultiplayerBosses.cs:797`，`ovY` 恒 48.6），
但 `CameraController` 只在 `m_manualControl` 为真时才用它（`:497 if (!m_manualControl) { …跟踪玩家… }`）。
产品里的 `SetManualControl(true)` 只在**入场**路径
（`BeginClientBossIntro`，`:1511`）调用，入场结束就在 `EndClientBossIntro`（`:1579`）释放。

而 Wallmonger 的战斗镜头锁定由原版 `DemonWallController` 在入场转 `LockCamera` 时触发
（`decompiled/DemonWallController.cs:51-52`），客机副本不跑原生流程 ⇒ **客机战斗期不接管摄像机**。

这是**产品缺口**，不是夹具问题：客机在整场 Boss 战里看不到墙推进的镜头。

## 四、仍未闭合

- 摄像机跟随这一维**现在没有有效判据**，只有读数：既不能判过，也不算已失败。
- 客机战斗期摄像机缺口已定性，但**本轮未修**（需要产品改动，且要另开窗口验证）。
- `UNCOVERED(arena-clamp-wall-formula)` 仍在：arena 40×30，墙只走 6.07 单位就被夹，
  公式预期 25.52——房型限制，不是产品。
- 旧窗口的 `PASS_OFFLINE 55/0` 是**被豁免撑起来的**，不能当作这一维已验收的证据。

## 五、证据链（静态核对，逐条给行号）

1. `CameraController` 在 `m_manualControl == false` 时走「跟踪玩家」分支
   （`decompiled/CameraController.cs:497 if (!m_manualControl)`），**完全不读 `OverridePosition`**。
   所以只写 `OverridePosition` 而不置 `m_manualControl`，画面不会动。
2. `m_manualControl` 的唯一写入口是 `SetManualControl`（`:647-658`）。
3. 产品侧（**不是**「唯一」——死亡回放路径也有 `SetManualControl`）：
   - `SetManualControl(true, false)` 在 `BeginClientBossIntro`（`src/EtgMultiplayerBosses.cs:1511`）；
     另有 `src/EtgMultiplayerBossDeathView.cs:138` 与 Convict/Guide/Gunon 三个死亡回放
     （`EtgMultiplayerConvictDeathReplay.cs:473` 等）——**都在死亡/回放路径，不在 Wallmonger 战斗路径**；
   - `SetManualControl(false)` 在 `EndClientBossIntro`（`:1523` 定义，`:1579` 释放）；
   - `EndClientBossIntro` 的调用点是 `:813` 的 `else`（即 `running == null`，入场结束），
     另有 `:632/:643/:1638` 同样是退出路径。
   - `OverridePosition = running.camera`（`:797`）就在 `if (running != null)`（`:795`）里面，
     而 `running` 来自 `(frame.flags & 1) != 0`（`:771`），bit0 = `GenericIntroDoer.m_isRunning`
     （主机侧 `:387` 用 `running ? 1 : 0` 写这个位）⇒ **只表示入场进行中**。
4. 主机侧战斗期接管摄像机的唯一入口是 `DemonWallController.cs:51`（`Intro → LockCamera` 的那一刻）；
   `ModifyCamera`（`:224-236`）只被 `OnDestroy`（`:71`）调用，不是战斗期周期入口。

⇒ 客机在战斗期没有任何路径让摄像机跟随主机机位。

### 独立核验的结论与边界（Opus，只读静态）

核验判 `confirmed`（核心因果链成立），并纠正了两处：

1. **「产品唯一的 `SetManualControl(true)`」为假**：死亡回放路径另有多处（已改到上面第 3 条）。
   但它们都不在 Wallmonger 战斗路径上，不影响结论。
2. **一个必须警惕的反向可能**：若客机副本挂载了原生 `DemonWallController`，
   则 `DemonWallIntroDoer.EndIntro()` → `ModifyCamera(true)`（`decompiled/DemonWallIntroDoer.cs:27`）
   会在入场结束时把 `m_manualControl` 置为**真**并一直持有到 `OnDestroy`，
   此时摄像机锁定在原生 `CameraPos`——「不跟随主机」的结论不变，但「因为 manual control 为假」
   这个**理由**就不对了。

   收据对这一点的读数是：客机 `wall.locked=false`、`wall.controllerState=NaN`，
   即**读不到控制器状态**（`DemonWallController` 在副本上不存在或未运行）。
   同一收据里 `manualRows=444` 是**逐帧计数且不带阶段过滤**，而行表要 `stage>=2` 才记；
   行表里 `manualControl` 为真的样本只有 `f 3000`，紧接着 `f 3002..3006` 的 `camY`
   从 48.65 平滑降到 47.97/47.34——这正是入场结束后的恢复插值。
   ⇒ 444 帧的接管发生在入场期，与 `BeginClientBossIntro` 一致；战斗期没有接管。

## 六、边界

- 本轮没有开新窗、没有改夹具；结论只针对分析器判据的正确性与一份已保留收据的解读。
- 「降级为只读」不是「判过」。这一维在拿到有效期望之前，票面不应勾。
