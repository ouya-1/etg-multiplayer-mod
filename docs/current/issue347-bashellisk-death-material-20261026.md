# #347 Bashellisk 逐节死亡流被材质守卫中断 — 修复记录（2026-10-26）

关联：[#347](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/347)、
[#85](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/85)、伞票 #332。
lane = `etgm-347-a1`，分支 `feature/boss-ammoconda-347`。

## 1. 原生证据（修好诊断后才看清的真实失败对象）

`build/native85c-20261026-201934`（候选 `B050A9F4…`，仅含诊断改动）主机：

```
Bashellisk death observation failed: System.InvalidOperationException:
Bashellisk legacy sampled material changed
 [sprite=VFX_Shelleton_Death(Clone)003 collection=VFX_Enemy_Collection id=75 override=0,
  layer:22!=0,sortingLayerID:-1981987969!=0 legacySource=VFX_Shelleton_Death]
 [descriptor also unavailable: material=lit cutout perp/Brave/LitTk2dCustomFalloffTiltedCutout
  layer=22 sortingOrder=0]
  at EtgMultiplayer.BashelliskDeathResources.CaptureMaterial
  at EtgMultiplayer.BashelliskDeathSampler.Sample
  at EtgMultiplayerPlugin.TickBashelliskDeathCaptures
```

⇒ 失败的是**死亡特效精灵**，不是头/节段材质。两件事叠加：

1. `Brave/LitTk2dCustomFalloffTiltedCutout` 不在材质目录里，只能走 legacy；
2. legacy 先按 collection/kind/override 任取一个 prefab 候选，再要求**运行时**层/排序/材质
   与该候选逐字段相等。同集合里候选不止一个，且原生特效在运行时会改排序层，
   所以合法表现被判为「越界」，`TickBashelliskDeathCaptures` 把整条 capture 丢弃。

## 2. 修法（三层，各自可独立验证）

| 层 | 改动 | 为什么 |
| --- | --- | --- |
| 材质目录 | 新增 `VfxCutout`（kind=3），只接受 `Brave/LitTk2dCustomFalloffTiltedCutout`，shader 由 `ShaderCache.Acquire` 在两端各自取得 | 这类原生特效从此能随流发送**当前材质**，不再被迫退回 legacy |
| 线上记录 | `Flags` bit5 = `FlagRuntimePresentation`，复用普通精灵记录里未使用的 +52..+76 字节携带 `sortingLayerID`（int）/`sortingOrder`（short）/`ignoreTilt`（byte）；旧记录该位为 0，解码行为不变 | 没有材质描述的 legacy 部件以前**只能**继承 prefab 的层/排序，运行时的变化根本无法表达 |
| 准入 | `CaptureMaterial` 先尝试目录捕获；不可描述时按**身份**（声明集合 + kind + override）走 legacy，不再拿 prefab 的表现值当判据；客户端在带表现通道时优先使用线上值 | 「同一份声明资源」与「表现等于 prefab 初值」被混为一谈，是这次丢流的根因 |

**没有放宽资源白名单**：未声明集合、无对应 kind/override 候选、候选歧义仍拒绝；
目录外的其它 shader 仍不可描述。`ResolveCore` 的候选歧义判断只在**不**携带表现通道时
比较层/排序，override 材质身份仍然总是比较。

协议 `WireProtocol.Revision` 141 → **142**（记录布局变了，旧端按 Flags 掩码拒收，不能静默混跑）。

## 3. 离线验证

- `tests/test_bashellisk_death_visual.ps1`：`BASHELLISK-VISUAL 54`、`PARTICLE 40`、
  `DIAGNOSTICS 31 mutants=15`、`INTEGRATION 107 mutants=19`、真机 API 编译 PASS。
- 其余套件全绿：death_wire、death_sampler、death_resources、death_lifecycle、
  death_transport、death_capture、materials（`1064 checks, 0 failures`）。
- 新增回归用例：`VfxPeer` 构造真实使用 VFX shader 的集合，覆盖
  「VFX 描述随流往返 + 对端用当前材质」「运行时排序/倾斜经表现通道到达对端」
  「无描述 legacy 部件也能收到排序/倾斜」「未声明集合与无候选 override 仍拒绝」。
- 变异负控含：VFX kind 被写成 Lit、编码端不写排序层、采样端不置表现标志、
  应用端忽略表现 tilt——任一退化都会被检出。
- 测试基础设施同步：`Renderer.sortingLayerID`、`SortingOrder`、`ignoresTiltworldDepth` 等 stub
  字段补齐；`kind=3` 由「非法」改为合法后，两条旧负控改为 `kind=4`。

## 4. 验收边界

- 离线全绿 ≠ 原生通过；原生双端窗结果另记于本文件末节/#85 记录。
- `build/native85d-20261026-211324` 是**环境性失败**：A 端心跳停滞 90.2s、未进 Boss 房，
  `runnerError=FRAME_HEARTBEAT_STALLED`，不能当作产品判据。
