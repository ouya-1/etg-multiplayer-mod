# #318 剩余三项的静态核实（2026-11-03）

关联 [#318](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/318)。
本票 3/6 不动；本文只记录剩余三项**在原版里到底存不存在**，避免把票面笔误
当成「尚未实现的缺口」继续排队。

> **2026-11-03 更正**：第 6 项早先被本文写成「本轮未实现」，那是错的——它已由 `7814f34d`
> （2026-10-30）合入 `main` 并在原生窗实测过（飞舱盖与 pop 已 passed，只剩排气轴 BLOCKED）。
> 详见下文第 6 节的更正段。

## 第 4 项 `boss-healthbar-jammed` —— 原生不存在

`decompiled/GameUIBossHealthController.cs` 全文没有 `jammed`/`Jammed` 分支，也没有血条颜色参数：

| 成员 | 行 | 作用 |
|---|---|---|
| `SetBossName(string)` | :183 | 只写 `bossNameLabel.Text`（外加 glitch 地牢的 `Glitchy`） |
| `RegisterBossHealthHaver(HealthHaver, string)` | :193 | 登记血量源，按需加一根 bar 精灵 |
| `ForceUpdateBossHealth(float,float,string)` | :257 | 刷新数值 |
| 字段 | :10-31 | `tankSprite` / `barSprites` / `bossNameLabel` / `damagedVFX` / `Opacity`，**无颜色或黑化开关** |

父票 #116 自己的矩阵里，`B`（Boss 血条）那格标的是 `C/P`（普通通道）；
黑化只出现在 `J+E`「身体色/状态」与 `J+C`「子精灵/独立部件」——**没有要求血条黑化**。

主机与客机都没有可镜像的黑化血条状态。该项应作废或标 N/A，而不是留成待实现缺口。

## 第 5 项 `jammed-replica-body-parts` —— 符号不存在

该项写「Ammoconda `ReplicaParts` / Beholster 触手等**非** `BossChildren` 通道」。全树检索：

- `ReplicaParts` **零命中**，也没有任何 `Ammoconda*` 源文件；
- 触手只出现在 Beholster 的四个行为文件里，那是 Boss 自己的行为组件，不是「副本身体部件」。

它既不是原生类名，也不是现有通道名。要么是早期按资源/组件观察的命名（需要补 prefab 路径与
组件名），要么应并入 `BossChildren` 通道重新表述。

## 第 6 项 Treadnaught —— 原生确有其事，且**早已实现**，卡在排气轴

与上面两项相反，原生确有其事：

```csharp
// decompiled/TankTreaderController.cs:98-122  PopHatchCR
hatch.Play("hatch_open");
hatchPopVfx.SpawnAtLocalPosition(Vector3.zero, 0f, hatch.transform);
tk2dSprite flyingHatch = Object.Instantiate(hatchPopObject, hatch.transform.position, Quaternion.identity)...
    // 逐帧推进 hatchFlySpeed、按 hatchFlyTime 缩放，末尾 Destroy
```

`OnGuyAnimation`（`:98-105`）在 `guy_in_gun` / `guy_fire*` 剪辑上触发一次，`m_hasPoppedHatch` 保证只播一次。

### 更正：本文早先写的「本轮未实现」是错的

该 opcode 已于 **2026-10-30** 由 `7814f34d`（协议 150 / PluginVersion 0.150.0）合入 `main`，
并且在 `main` 的现行源码里同时带着当时的两个修正：

- `src/EtgMultiplayerTreadnaughtPresentationWire.cs:10` —— `Message = 0xD5, Flyer = 1, Pop = 2`；
- `src/EtgMultiplayerTreadnaughtPresentation.cs:302` —— 资源解析只走 sprite 的 `DefaultClip`
  （作者库 195 clips/1350 帧，默认 `Boss_Statue_Die_VFX` 仅 7 帧），不再整库 512 帧拒绝；
- 同文件 `SampleTreadnaught` —— 主机 `IsGone=true` 但未死亡时保留真实排气 flags，死者仍抑制。

所以第 6 项的真实状态是「**已实现、部分通过**」，不是「待实现」。此前仅凭
`tests/RealPlayBossPresentationTreadnaught.cs:41` 的边界声明就写成「本轮未实现」，
是把 10-30 之前的历史边界当成了当前状态，属本文的记述错误。

### 已结束原生窗（after-resource-v9）的真实读数

| 轴 | 结果 |
|---|---|
| 排气 | **failed**：主机 858 / 客机 624 样本，598 稳定配对、204 失配（全部 host=1/client=0） |
| 飞舱盖 | **passed**：A9/B10 可见，共享 layer22/frame29，客机 10 位置 10 缩放 |
| pop | **passed**：A24/B6 真实可见，共享 `[22,596][22,597][22,598][22,599][22,601]` |

排气 204 条失配全落在客机首批样本起 0–11.13 s：A `IsGone=true`/renderer=0，
B `CanCreateEnemyDummies()` 关闭 ⇒ 视图被 Hide/Clear，**两端都不绘制**。
只统计「主机实际渲染且客机门控开启」的稳定配对，v9 为 **390 配对 / 390 一致 / 0 失配**。

即：排气轴受既有 `CanCreateEnemyDummies` / 视图隐藏生命周期语义阻挡，
按票面「不改判定阈值、不改既有通道语义」的边界记 **BLOCKED**，不靠调阈值或手写 `IsLoading` 通过。
详见 `docs/current/issue318-treadnaught-20261030.md`。

## 边界

- 第 4、5 项是静态核实，**没有启动游戏**，不构成任何原生验收。
- 第 6 项引用的是已结束窗口（after-resource-v9）的既有读数，本轮未重跑、未改写其结论。
- 第 4、5 项的「应作废」是核实结论，最终处置（作废 / 改 N/A / 补 prefab 依据）需要口径确认，
  本票不因此改状态。
- 第 6 项保留为真实待办（只剩排气轴），但**不是**「未实现」。
