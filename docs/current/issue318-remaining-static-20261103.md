# #318 剩余三项的静态核实（2026-11-03）

关联 [#318](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/318)。
本票 3/6 不动；本文只记录剩余三项**在原版里到底存不存在**，避免把票面笔误
当成「尚未实现的缺口」继续排队。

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

## 第 6 项 Treadnaught —— 真的存在，需要新 opcode

与上面两项相反：

```csharp
// decompiled/TankTreaderController.cs:98-122  PopHatchCR
hatch.Play("hatch_open");
hatchPopVfx.SpawnAtLocalPosition(Vector3.zero, 0f, hatch.transform);
tk2dSprite flyingHatch = Object.Instantiate(hatchPopObject, hatch.transform.position, Quaternion.identity)...
    // 逐帧推进 hatchFlySpeed、按 hatchFlyTime 缩放，末尾 Destroy
```

`OnGuyAnimation`（`:98-105`）在 `guy_in_gun` / `guy_fire*` 剪辑上触发一次，`m_hasPoppedHatch` 保证只播一次。

夹具侧同样确认这是真实缺口而非采样遗漏：`tests/RealPlayBossPresentationTreadnaught.cs:41`
的边界声明把「client-side exhaust / client-side flying hatch/pop VFX」列为 **uncovered**，
并写明「不以相似 Boss 的读数代证」。

因此这项需要**新增加法型 opcode**（票面原文），是真实且独立的实现任务。本轮未实现。

## 边界

- 本文全部是静态核实，**没有启动游戏**，不构成任何原生验收。
- 第 4、5 项的「应作废」是核实结论，最终处置（作废 / 改 N/A / 补 prefab 依据）需要口径确认，
  本票不因此改状态。
- 第 6 项保留为真实待办。
