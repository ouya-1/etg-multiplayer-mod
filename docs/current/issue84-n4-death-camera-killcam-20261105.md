# #84 N4「死亡镜头」：换成原生 kill cam 自己的量具后归属成立（2026-11-05）

关联 [#84](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/84)
N4 行「死亡镜头：血条退休有局部证据；死亡镜头不由此代证」。

## 上一轮为什么撤回，以及撤回的理由本身是错的

上一轮我勾了这一格又自己撤回，理由写的是「`preDeathManual=True` 说明进死亡阶段之前
镜头就被接管了，所以 `manualFrame == deathFrame` 不能归因到 kill cam」。
撤回动作是对的，**但我把原因归错了**：`preDeathManual` 是这个夹具自己造出来的——

```csharp
// tests/RealPlayRoomCamera.cs:212 —— room 相机的 Harmony prefix
___m_manualControl = true;
```

`-CameraView room` 一开，夹具每帧都在写 manual，死亡前当然恒真。
所以「用 `ManualControl` 判 kill cam 归属」这条路**从量具选择上就不成立**，
不是「归属做不到」。上一轮文档把它写成后者，等于替产品记了一条它没有的缺陷。

## 换的量具：原生 kill cam 自己的静态位

`BossKillCam.BossDeathCamRunning`（`decompiled/BossKillCam.cs:7`）：

- **唯一**置真点：`TriggerSequence` 的 `:90`；
- 置假四处：`ForceCancelSequence` `:51`、`EndSequence` `:130`，
  以及楼层清理 `GameManager.ClearPerLevelData` 的 `:2824` / `:2893`；
- 触发链：`HealthHaver.Die` → `if (IsBoss) EndBossState(triggerKillCam:true)`
  （`decompiled/HealthHaver.cs:881-884`）→ `GameUIRoot.TriggerBossKillCam`
  （`:987-989`）→ `AddComponent<BossKillCam>` + `TriggerSequence`（`GameUIRoot.cs:2713-2715`）。

「真」只可能来自一次真实的 kill cam 触发（其余四处都是置假），所以它适合当归属量具。

关键点：**`EndBossState` 在 `ManualDeathHandling` 的早退之前**
（`HealthHaver.cs:881-884` 的 `if (IsBoss) EndBossState(...)`，其后的
`:886-889` 才是 `if (ManualDeathHandling) return;`），
而 `MeduziDeathController.Start` 正是把 `ManualDeathHandling` 置真的那一处
（`decompiled/MeduziDeathController.cs:9`）。所以这一具**确实会**触发原生 kill cam，
上一版「Meduzi 不该有 kill cam」的印象是不对的——那是把产品自己的
`BossDeathView` 通道（要求 `DragunCracktonMap`）和原生 kill cam 混为一谈了。

夹具这边只加了两处只读采样（同一仓库的
`tests/RealPlayBossPresentationGlitchBeholster.cs:632` 早就这么用）：

- 死亡/碎裂阶段逐帧读 `BossKillCam.BossDeathCamRunning`；
- **死亡阶段之前**的每一帧也读一次，用来否决「死前就在跑」这一解释。

## 实测

窗口 `native84killcam-20261105-160000`（候选 `F227DC83…6BEC79`，90 s，两端 `status=PASS`，
`analyze_gorgun.py` 复算 `PASS_OFFLINE 46 checks / 0 failed / 0 incomplete`）：

```
A  deathFrame=3921  killCamRunning=True  killCamFirstFrame=3921  killCamFrames=289
   killCamBeforeDeath=False   deathCameraManualFrame=3921   preDeathManual=True（夹具自己写）
   deathCameraFrames=377  bossVisibleFrames=134
B  deathFrame（无原生链）  killCamRunning=False  killCamFrames=0  killCamBeforeDeath=False
   deathCameraFrames=188  bossVisibleFrames=77  manual=False
```

三件事分开看：

1. **归属成立**：`killCamFirstFrame == deathFrame == 3921`，
   且 `killCamBeforeDeath=False`——它在判死那一帧才第一次为真。这不是「采到时已经是真」，
   是把「死前每一帧都为假」也测了。
2. **宿主确实在跑原生 kill cam**：连续 289 帧为真，正是 `BossKillCam.InvariantUpdate`
   那段相位机在走。
3. **客机没有这条链**：`killCamRunning=False`、`killCamFrames=0`。
   这是**结构使然**，不是缺包：副本不走 `HealthHaver.Die`，产品自己的死亡重放也不调
   `TriggerBossKillCam`。票面这一格问的是「死亡镜头被验过」，客机侧因此记的是
   「原生链不存在」这一事实，不记成产品缺口。

### 「死前每一帧都为假」这句话的覆盖范围

独立核验代理没能确认这一条的覆盖率（它没有展开读观察器），我在这里补上：

- `ObserveBossPresentationGorgunFrame`（`:728`）由 `tests/RealPlayProbe.cs:540`
  的 `LateUpdate` **逐帧**派发，不是抽样；
- 它只在 `bossPresentationGorgunRunning` 为真时继续，而该标志在 `:1897`（spawn 之后、
  第一次 `EnterStage("intro")` `:2026` 之前）置真；
- 死亡前那段 `if (stage != "death" && stage != "shatter")` 读一次 kill cam 静态位，
  也就是从 `running` 置真一路到判死（`deathFrame=3921`，入场触发在 `2702`），
  中间约 1200 帧**每帧**都读过，全部为假。

所以 `killCamBeforeDeath=False` 是一个**逐帧全覆盖**的否定，不是「没采到」。

## 判据能红

把这一条 check 在收据里翻成 `passed=false` 后离线重算：

```
FAIL_NATIVE(group-recompute) ... group=screenVisible declared=True recomputed=False
```

即 `analyze_gorgun.py` 的独立复算会把它抓出来，不是只信收据里的自称。

## 边界

- 验的是「原生 kill cam 序列在这具 boss 死亡时**确实运行**，且始于判死那一帧」。
  **不**验「运镜构图与原版一致」（需要像素级基准，本窗口没有），
  也**不**验客机应当有 kill cam（原版对无 `DragunCracktonMap` 的 boss 本就不该走产品那条
  `BossDeathView` 通道）。
- A 端 `preDeathManual=True` 仍然成立，但它的来源已查明是夹具（`RealPlayRoomCamera.cs:212`），
  所以不再作为「归属不明」的理由，只作为「manual 这根量具在本夹具里不可用」的记录。
- 夹具两处只读采样，产品源码一行未动。
