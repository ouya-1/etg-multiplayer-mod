# #1293 第一阶段离线回归

当前组合 `77a282a6` 已真实调用ClearCorpseGraces，随后runner增加ClearEnemies调用的静态核验。组合死亡137项、爆炸173项与原死亡99项通过；下文接线提示记录作者隔离阶段，当前缺口已消除。

基线 `78873e18`，隔离目录 `C:/Users/admin/AppData/Local/Temp/etgm-enemy-death-animation-20261120`。
只覆盖普通死亡／宽限清场、爆炸与预警寿命、燃烧死亡火星画质及宽限过期不可达尾段；不包含尸体策略、初始化、运动或 Boss 专用死亡修改。

## 运行

在 worktree 根目录使用 PowerShell 7、禁 profile。输出必须是全新的 TEMP 直接子目录：

```powershell
pwsh -NoProfile -File tests/test_enemy_death_lifecycle.ps1 -Suite Death -OutputDirectory "$env:TEMP/etgm-1293-death-check"
pwsh -NoProfile -File tests/test_enemy_death_lifecycle.ps1 -Suite Explosion -OutputDirectory "$env:TEMP/etgm-1293-explosion-check"
```

`-SourceDirectory` 可指定另一份产品 `src`，使用同一套当前夹具对照旧源。
runner 原文抽取产品方法，生成源和 EXE 仅写本次 TEMP；同步执行结束后检查绝对路径、重解析点、所有者和消费者，只删除本次生成的源／EXE，留下 `test.log`、`result.json`，编译有输出时另留 `compile.log`。
没有哈希身份断言、游戏执行或二进制入仓。

## 产品接线与边界

- Death：实际 `ReplayEnemyDeathVisuals`、`PresentDeathParticles`、`PlayDeathAnimationThenCorpse`、`ClearDeathFx`，以及 World 中的完整宽限字段／方法。保留原有 99 项死亡与鼠王时序回归。
- 爆炸：实际捕获、编码／解码、接收、创建、Tick、End、Clear；原有 144 项及新增 29 项。新增用例独立推进墙钟和游戏时钟，覆盖暂停、0.01 倍减速、恢复、重复消息、End、清场、离房，以及仍按墙钟重发／过期和 801ms 旧包拒收。
- Unity 对象、动画器、协程调度、原生尸体生成、溶解材质写入及音频出口是 CLR 边界桩。死亡清场验证调度队列停止、身体销毁、后续不生成尸体；不是 Unity 协程调度或像素验收。溶解枚举由父死亡协程推进，清场只停止已登记的本次播放。
- `TelegraphIdleTests` 的 BraveTime 桩保持旧套件的正常速度关系；分离时钟的行为由新组覆盖。旧 `test_telegraph_idle.ps1` 仍要求已取消的哈希核对，本轮未运行或改造该入口。

共享 `src/EtgMultiplayerMod.cs` 未修改。主代理须在 `ClearEnemies()` 原 `corpseGraces.Clear();` 位置替换为：

```csharp
ClearCorpseGraces();
```

位置保持在 `replicaDiscardDeadlines.Clear();` 后、现有 `ClearDeathFx();` 前。
修前回归调用真实旧清场中的 `corpseGraces.Clear();` 语句；修后调用新 `ClearCorpseGraces` 方法。当前测试不声称已完成共享 Mod 接线或全插件编译。

## 本轮结果

2026-11-20，同一夹具先旧源失败、再候选通过：

| 组 | 旧源 | 候选 | TEMP 结果目录 |
|---|---|---|---|
| 死亡／宽限／火星 | 137 项，19 失败；已有 99 项通过 | 137 项，0 失败 | `etgm-1293-death-red-20261120-r1` / `etgm-1293-death-green-20261120-r1` |
| 爆炸／预警 | 原有 144 项通过，新增 29 项中 9 失败 | 144 + 29 项，0 失败 | `etgm-1293-explosion-red-20261120-r3` / `etgm-1293-explosion-green-20261120-r1` |

现有宽限期回归另跑 `pwsh -NoProfile -File tests/test_enemy_corpse_grace.ps1 -OutputDirectory "$env:TEMP/etgm-1293-corpse-grace-20261120-r1"`，15 项通过，夹具编译 4 条未赋值警告。生成源／EXE已清，仅留轻量日志。

爆炸红例 r1/r2 为夹具缺少 `System.Core.dll`／`System.dll` 引用的编译失败，保留 compile.log，不计产品红证。首次入口还修正过 PowerShell 跨行参数语法；未生成目录，不计产品红证。
本轮不做游戏、commit、push 或 API 写入，完整编译与独立核验另安排。未使用 WINDOW。
