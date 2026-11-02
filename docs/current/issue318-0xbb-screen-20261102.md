# #318 0xBB：screen 记录不再被作者资源构造失败拖死（2026-11-02）

## 缺口

`Issue318` 文档里已定位的因果链：`DragunIntroResources` 构造抛 `InvalidOperationException`
（`EtgMultiplayerDragunIntroResources.cs:76-77` 等刻意资源契约），`EtgMultiplayerDragunIntroTransport`
把整条流 `Closed = true` 并 `Dispose`，于是**同一帧的 `KindAmbient` / `KindFade` 一起丢**，
`screenAmbient` / `screenFade` 计数恒为 0。

## 改动

两处，都很小：

1. `src/EtgMultiplayerDragunIntroVisual.cs`
   - 构造不再要求 `resources != null`；
   - 解析循环遇到 `resources == null` 就跳过精灵/粒子部件；
   - 应用循环里 `resolved[i] == null` 时跳过该部件。
   Ambient/Fade 本来就 `continue`，不碰资源，照常应用。
2. `src/EtgMultiplayerDragunIntroTransport.cs`
   - 资源构造失败时记 `dragunIntroApplyResourceMissing++` 但**不再 `return false`**，
     `stream.View` 照建（传 `null` 资源）。

没有新增类、没有新增通道、没有放宽任何资源契约——`DragunIntroResources` 该抛的照抛，
只是让 screen 记录不必依赖它成功。

## 离线

- `tests/test_dragun_intro_sampler_visual.ps1`：**checks=47**（原 44，新增 3 项：
  no-resource peer 跟随主机 ambient / 跟随主机 fade / dispose 时恢复自身 ambient），`MUTANTS 15 detected`。
- `tests/test_dragun_intro_resources.ps1`：`MUTANTS 7 detected`。
- `tests/test_dragun_intro_transport.ps1`：`MUTANTS 7 detected` + `CAPTURE MUTANTS 5 detected`。
- `tests/test_dragun_bridge.ps1`：`CHECKS 34 FAILURES 0`。
- 整插件编译：`PASS stage=compiled sources=385/10517227`。

## 原生（`build/real-play-20261102-dragun-bbfix-r1`）

候选 `local/issue4-20261102-212820669-9df49af2/EtgMultiplayerMod.dll`
（`retained.state=RETAINED`，`ok=True`、`stage=compiled`）。

客机侧 `dragun-intro` 计数（修前恒为 0）：

```
dragun-intro apply ok=728 sameSeq=2053 actorMissing=0 wrongActor=0 resourceMissing=0
             roomMiss=0 threw=0 screenAmbient=337 screenFade=337
```

`screenAmbient=337 / screenFade=337`：濒死窗口的 337 帧 screen 记录真的应用到了客机。
`threw=0`、`resourceMissing=0`（这一窗资源本来就构造成功，`null` 分支是给拒绝资源的那种 prefab 兜的）。

## 八格判定

| 组合 | A | B |
|---|---|---|
| combat | PASS | PASS |
| death | PASS | PASS |
| intro | PASS | **FAIL_NATIVE（particleMax>0）** |
| near-death | PASS | **PASS** |

`intro B / particleMax>0` 是 #92 原有的入场粒子缺口，**修前修后同一条**（`issue318-dragun-spawnbones-20261030.md`
的"验收边界"节已经写过：修前那几轮同一项也是红的），与本改动无关。

## 边界（不夸大）

- 这一窗没有跑修前 DLL 的同名窗口对照；`screenAmbient/screenFade` 从 0 变成 337 的对照基准是
  `issue318-dragun-spawnbones-20261030.md` 记录的"恒为 0"读数，不是本轮现场重测的修前基线。
- 只证明 screen 记录能应用，**不证明**像素层面白闪/环境光与主机逐帧一致；
  analyzer 里客机 near-death 只有 `crackMax>=0.5` 一条规则，不覆盖 screen 数值。
- #318 的其余 5 项（g2-direct-audio、spawnbones、room-customAmbient、boss-healthbar-jammed、
  jammed-replica-body-parts、treadnaught 两组）本轮未推进，票面仍是 0/6。

## 未使用 WINDOW

`screenAmbient/screenFade` 是同一窗口内的累计计数，不涉及跨序号配对。
