# #83 故障宝箱双魔眼 —— 证据台账（epoch 5）

- 票：Gitea #83（状态 **open**；本台账不声称票已关闭）
- lane：hephaestus-83-a2；分支 `wt/83-a2`
- 基线：main `89bf7d2ba4f7c9dd87936801f4e8b5c7bdc9cbd0`（BUILD-OK，含未验收 #84 WIP；#84 票仍 open）
- 本票提交：`8181706a`（单个提交，`refs #83`）
- patchHash（merge-base 口径）：`git diff --binary 89bf7d2..HEAD -- src tests` 的 sha256
  = `507dcfa0bcf7077917dd5c56496e666f6e7e9b5957e184a849685ae669165bf2`（**patchHash8 = 507dcfa0**，27308 bytes；docs 不计）
- 改动面（src tests）：4 files changed, 441 insertions(+), 0 deletions（`git diff --stat 89bf7d2..HEAD -- src tests`）
  - `src/EtgMultiplayerGlitchBeholsterRules.cs` +47
  - `src/EtgMultiplayerGlitchBeholster.cs` +132
  - `tests/GlitchBeholsterMaterialRulesTests.cs` +79
  - `tests/test_glitchbeholster_material_offline.ps1` +183
- 共享文件 `src/EtgMultiplayerMod.cs`：**本提交 0 改动**（1 行接线排队 #93；候选 90618cb 合入后由 sisyphus 放行）

## 1. 实现语义（逐条对原生真源）

原生 `BeholsterController.Start`（decompiled/BeholsterController.cs:68-92）在房名
`ParentRoom.area.PrototypeRoomName == "DoubleBeholsterRoom01"` 时执行三句表现：
`:72` `Dungeon.IsGlitchDungeon = true`、`:75` `usesOverrideMaterial = true`、
`:76` `renderer.material.shader = ShaderCache.Acquire("Brave/Internal/Glitch")`，
另有 `:73-74` 的 `SetHealthMaximum/ForceSetCurrentHealth`（`GlitchWorldHealthModifier = 1f`）。

本实现（客机复制体，逐具）只补三句表现：

| 原生 | 本实现 | 说明 |
| --- | --- | --- |
| :72 整层位 | `manager.Dungeon.IsGlitchDungeon = true;`（每层只在 false→true 时计数 1 次） | 原生全树唯一赋值点、无复位；读取点 GameUIBossHealthController.cs:183-191 / BossCardUIController.cs:137-138 / RewardPedestal.cs:232 / AmmonomiconDeathPageController.cs:334 |
| :75 override | `sprite.usesOverrideMaterial = true;` | `tk2dSprite.UpdateMaterial`（decompiled/tk2dSprite.cs:292-330）在 override=false 时会换回集合默认材质 |
| :76 shader | `Material material = sprite.renderer.material; material.shader = shader;` | 走 `renderer.material` **实例**（非 sharedMaterial）⇒ 同 GUID 两具各自一份，互不串 |

**不做的**（刻意的边界，离线门有禁项检查）：
- 不本地乘 `GlitchWorldHealthModifier`、不写 `SetHealthMaximum/ForceSetCurrentHealth`
  ⇒ 血量上限/当前值仍由主机 0x8B/0xC2/0x70 权威下发（src/EtgMultiplayerEnemyHealth.cs:371-377/389-424），避免二次施加。
- 不做眼/瞳孔/触手注册（BeholsterController.cs:78-80，归 #82）、不改 outline/shadow（既有 :2632-2737）、
  不新增 Harmony Hook、不新增消息/opcode（`Protocol.cs:563 Revision=139` 不变）、
  不改 `src/EtgMultiplayerBeholsterCharge.cs`（主树版本为权威）、不引用旁支 `wip/84-scream2`。

**未接线状态**：`src/EtgMultiplayerMod.cs` 的 1 行尚未落（#93 令牌），因此该实现当前是
"未接线的实现"，**不改变任何现行产品行为**；离线门据此报 `call-site=queued`。

## 2. 离线门（可复跑）

命令（本轮已执行，输出在 `build/`，不入 Git）：

```
pwsh -NoProfile -File tests/test_glitchbeholster_material_offline.ps1 \
  -Out build/issue83-material-offline-de8a41c-89bf7d2
```

结果：`MATERIAL-OFFLINE PASS status=OFFLINE_PASS items=26 failed=0`（exit 0）

- AST：1 项；文件存在：1 项；规则常量：2 项；实现锚点：8 项；禁项：6 项；接线点：1 项；
  csc 编译+运行：2 项；5 条突变：5 项。
- 单测：`SUMMARY passes=16 failures=0`（16 条断言：2 常量 + 9 房名 + 5 ShouldApply 真值表）。
- 5 条突变全部被拒绝（编译通过但运行 exit≠0 且有 `FAIL` 行）：
  drop-client-gate / drop-controller-gate / contains-room-name / shader-name-drift / null-room-accepted。
- 输出身份：`build/issue83-material-offline-de8a41c-89bf7d2/offline-result.json`
  sha256=`a4ee87d790dc4eee99c231a904d14745ac397e3833ac63cb1ef9890f05e68110`（3817 bytes）。
- 输入身份（sha256 / bytes）：
  - `src/EtgMultiplayerGlitchBeholsterRules.cs` `b48e68b711784d6a7e3023280e20054a504c87f7153ff9c019b03ad503558ca4` / 2811
  - `src/EtgMultiplayerGlitchBeholster.cs` `3acab26b85929ddd2ad5e52ec4d873c418a3ba036da6fba5c2821528e9abb7d9` / 7325
  - `tests/GlitchBeholsterMaterialRulesTests.cs` `94d731869c94759d9254a5cde1d4c5a787d02c86e3bc0667a1ec08cf0f9ef977` / 4050
  - `tests/test_glitchbeholster_material_offline.ps1` `ad35805cfe7a1d4269776b39127d841eacc32a1d2b0662585f69a09c7061abf4` / 11785

## 3. G1' 合并前编译门（sisyphus 2026-10-25 要求）

- gate worktree：`G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-83-gate`
  （`git worktree add --detach … 8181706a`；先 `New-Item -ItemType Directory -Force <gate>\build`）
- 命令：`pwsh -NoProfile -File <gate>/build_and_run.ps1 -BuildOnly`
- 读数：
  - **BUILD_EXIT = 0**，`BUILD-OK NOT-DEPLOYED`
  - error CS = **0**
  - warning CS = **72**（均为既有未使用字段/未赋值字段类，本票新增文件 0 warning）
  - DLL：`<gate>\build\EtgMultiplayerMod.dll`，sha256=`6c2b26db3c71bc8adcac538fd03fe9e052f0eaab5bd4bb7df47cf43939ece569`，**4423680 bytes**
  - src 文件数 = **349**（main 89bf7d2 为 347，本票 +2）
  - gate HEAD=`8181706a`，构建后 `git status --porcelain` = 0 项
- 日志已归档：`build/lane-83-a2/g1-build-8181706a.log`（11515 bytes）。
- gate worktree 已 `git worktree remove --force` + `git worktree prune`（已从 `git worktree list` 消失）。

## 4. 原生状态（本台账不写原生 PASS）

- 记账：`UNCOVERED(route:glitch-chest)` + `NEEDS_NATIVE(route:glitch-chest-pending-route-infra)`
  （PREREG §8.0/§8.3；票保持 open，不判产品失败）。
- 入口口径（Lead 已批）：游戏真实产生/真实存在的 Glitch Chest + 原生传送门 → 双端在宝箱/传送门前集合 →
  一起进入 → 完整战斗；禁直接 Spawn、禁手工切房、禁 pin 掷点。该模式由 **#86 的 runner 扩展**
  （`kind=chest|portal`）实现，本 lane 不改 runner；收据须含 chest 对象身份、flow 触发事件、
  两端进入时刻、roomName。
- 本轮 **0 原生窗、0 游戏启动、0 实机读数**；现有 `tests/RealPlayBossPresentationGlitchBeholster.cs`
  的 arena 自造路径（`AIActor.Spawn` :523）已判 `INVALID(fixture-noncompliant)`，只作历史仪器，未改一行。

## 5. 边界声明（本证据证明什么 / 不证明什么）

- 证明：实现与原生三句表现逐字同构；不触碰血量/协议/旁支；两具走 `renderer.material` 实例因而互不串；
  规则真值表在 5 类常见退化下会被离线门拒绝；候选在干净 gate worktree 可 0 error 编译。
- **不证明**：未实机验证客机画面（接线未落 + 原生冻结）；未验证真实隐藏路线；未验证眼/触手/音效（#82）。
  因此本票不能据此判 PASS，只能作为"代码与离线门证据"，等待 Mod.cs 放行 + #86 route 机制后补原生。
