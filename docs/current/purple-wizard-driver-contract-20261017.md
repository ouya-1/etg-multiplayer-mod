# 紫色枪巫四弹驱动 — 实现合同（#53/#54/#55/#56）

## 一、本批要交付什么

同一脚本 `WizardPurpleHomingShots1` 派生 4 种弹体，**4 张票各自独立**：

| 票 | projectile_id | test_id | 派生类 | 独立验收点（票面） |
| ---: | --- | --- | --- | --- |
| #53 | `PRJ-ENEMY-WIZARDPURPLE-KNIGHT` | `purple-wizard-knight` | `KnightBullet` | 60 等待；Speed 7；每 tick ≤3°；偏移目标 `horizontalOffset=1.5`；**靠近后偏移归零**；300 tick 后 Vanish |
| #54 | `PRJ-ENEMY-WIZARDPURPLE-MAGE` | `purple-wizard-mage-emitter` | `MageBullet` | 航速 2（3 发后变 7）；`ShotCooldown=60`；每 60 tick 发 1 枚 `mage_fireball`，共 3 发；发射偏移像素 `(±5,12)` |
| #55 | `PRJ-ENEMY-WIZARDPURPLE-BARD` | `purple-wizard-bard-bounce` | `BardBullet` | `BounceProjModifier` 挂载并订阅 `OnBounce`；**弹跳后 60 tick 内转向速度 0→3 渐变**；`horizontalOffset=-1` |
| #56 | `PRJ-ENEMY-WIZARDPURPLE-ROGUE` | `purple-wizard-rogue-teleport` | `RogueBullet` | `TeleportProjModifier` 前 60 tick 禁用、之后启用；**瞬移后寿命钳到 `i+80`**；`horizontalOffset=-2` |

## 二、必须遵守的实现约束

1. **只能加文件、不能改既有驱动的行为**。允许的最小改动仅限：
   - `tests/RealPlayProbe.cs` 的 Mode 判定 + 分派（加一个分支）
   - `tests/RealPlayProjectileInstanceArena.cs` 的 `InstanceId` 常量 + `AdmitsRequest`
   - `tests/run_real_play_probe.ps1` 的准入名单（3 处数组）
   - `docs/current/projectile-inventory.json` 加 4 条
   - `tests/projectile-instances/<id>.json` 加 4 个
   - 新增 `tests/RealPlayPurpleWizardInstance.cs`
   - 新增 `tests/test_purple_wizard_<branch>_native.ps1` × 4 + `_options.ps1` × 4

2. **不许自编轨迹**。弹体必须由真实的 `WizardPurpleHomingShots1` 脚本经真实 `AIBulletBank` 产生。

3. **不许为了绿而裁剪**：不删随机的其余三种角色、不减弹、不隐藏特效、不改伤害/碰撞。

## 三、根脚本的随机性怎么处理（**这是本批最关键的设计**）

`WizardPurpleHomingShots1.Top()`：

```csharp
private int[] m_bullets = new int[4] { 0, 1, 2, 3 };
BraveUtility.RandomizeArray(m_bullets);      // 用 UnityEngine.Random
yield return Wait(15);
for (int i = 0; i < 3; i++) { ... Fire(bullet: m_bullets[i] switch {0=>BardBullet,1=>KnightBullet,2=>MageBullet,_=>RogueBullet}) ... }
```

⇒ **每轮只发射 3 种，且顺序随机**；单跑一次命中所需分支的概率是 3/4。

**票面要求**：「测试需明确选中 knight，不能等待随机命中」（#53），且「不删其余合法角色以伪造压力收益」（#53 压力条）。

**本批采用的做法（不改产品、不改原脚本）**：

- 用 **`UnityEngine.Random.InitState(seed)`** 在**创建 `BulletScriptSource` 之前**固定种子；
- 探针在每轮开始前枚举 `seed = 0..N`（N ≤ 32），用**离线等价计算**（在探针里复现
  `RandomizeArray` 的两行交换逻辑不合法 —— 它消耗的是引擎全局 RNG 状态）
  ⇒ 改为：**跑一轮、看这一轮实际发了哪三个**，若目标分支不在其中，**清掉本组、换下一个 seed 重来**，
  直到目标分支出现。每轮都记 `seed` / `firedBranches` / `targetPresent`。
- **绝不裁剪**：每一轮都是完整的 3 发（真实脚本自己的决定），只是换种子换到目标出现为止。
- 若枚举 32 个种子后目标分支一次都没出现 ⇒ **`FAIL_HARNESS`**（记录所有 seed 的 firedBranches），
  **不得**记为产品缺陷，也**不得**改成单发目标分支。

> 备选（若 `Random.InitState` 在 `BulletScriptSource.Initialize()` 消费 RNG 之前失效）：
> 允许改为「持续多轮直到目标出现」，并把轮数记入证据；上限同样 32 轮。

## 四、bank 与 actor 怎么找（不许写死 GUID）

票面 `prefab_name` 写的是「待核实；独立 bank 键 knight」，**没有给 GUID**。
`WizardPurpleHomingShots1` 在 `decompiled/` 里**零引用者**（与 #30 的 `BulletKingHomingRing1` 同病），
所以不能靠代码找，**必须靠运行库里的真实 bank 键**：

```
foreach (EnemyDatabaseEntry entry in EnemyDatabase.Instance.Entries) {
    AIActor prefab = entry.GetPrefab<AIActor>();
    if (prefab == null || prefab.bulletBank == null) continue;
    // 四个键必须同时存在且 BulletObject 非空
    if (HasBankKey(prefab.bulletBank, "knight") && HasBankKey(..., "mage")
        && HasBankKey(..., "bard") && HasBankKey(..., "rogue"))
        candidates.Add(...);
}
```

- 命中的条目数 `matchCount` 写入证据。
- **恰好 1 个** ⇒ 用它。
- **多个** ⇒ 取 **`entry.name` 字典序最小**，其余只登记不使用。
- **0 个** ⇒ **`FAIL_HARNESS`**（记 `scannedEntries=N`），票保持 open，**不判产品失败**。
- **禁止**按名字猜 GUID、禁止用 `WizardPurpleHomingShots1` 的 `AssemblyQualifiedName` 反推。

## 五、发射路径

复用 `RealPlayChancebulonInstance.cs:356-365` 已验证的手法：

```csharp
AIActor actor = AIActor.Spawn(prefab, spawnPoint, room, false, AIActor.AwakenAnimationType.Default, false);
actor.behaviorSpeculator.enabled = false;   // 只关 AI 决策，不关 bank
actor.aiShooter.enabled = false;
AIBulletBank bank = actor.bulletBank;
GameObject obj = new GameObject("etgm-purple-wizard-source-" + group);
obj.transform.position = actor.transform.position;
BulletScriptSource source = obj.AddComponent<BulletScriptSource>();
source.BulletManager = bank;
source.BulletScript = new BulletScriptSelector {
    scriptTypeName = typeof(WizardPurpleHomingShots1).AssemblyQualifiedName
};
source.Initialize();
```

- 这是**真实的** `WizardPurpleHomingShots1`，它的 `Top()` 自己随机、自己发 3 发。
- 探针**不**直接 `new KnightBullet()`，**不**调 `Fire`。

## 六、观测点（每票各自独立判据）

在 `AIBulletBank.OnBulletSpawned` 里按**运行时类型**归类（`bullet.GetType().DeclaringType == typeof(WizardPurpleHomingShots1)`，
再按 `Name` 区分：`knight`/`mage`/`bard`/`rogue`；`mage_fireball` 是 `MageBullet` 的子发，用 `Name == "mage_fireball"`）。

| 票 | 必须取得的原始量 |
| --- | --- |
| #53 | 出生时刻；60 tick 后 `Speed≈7`；每 tick `|ΔDirection| ≤ 3°`；与**偏移目标方向**的夹角（`horizontalOffset=1.5`）；玩家距离 `< 3` 时夹角→0；结束 tick |
| #54 | 本体 Speed 剖面 `2 → 7`；3 次 `mage_fireball` 的 tick 间隔 ≈60；每发子弹的像素偏移 `(±5,12)` 与实际世界位移 |
| #55 | `BounceProjModifier` 存在；`OnBounce` 次数与时刻；每次弹跳后 60 tick 内 `|ΔDirection|` 从 0 线性升到 3 |
| #56 | `TeleportProjModifier.enabled` 在 60 tick 前为 false、后为 true；`OnTeleport` 次数与时刻；每次瞬移后剩余寿命 `≤ 80` |

**主客机同一权威时刻逐 ID 比对**：A 侧 `hostProjectiles` / B 侧 `remoteProjectiles`，
按 `worldId` 配对，比 `birthTick`、每帧位置、`endTick`。
原版瞬移/回旋/反向/状态切换**不是同步缺陷**（照票面）。

## 七、测量模式

每票都要 `-Measurement Motion` 与 `-Measurement Performance` 两个入口：
- Motion：单次施法，逐 ID 轨迹。
- Performance：重复完整施法（`-Groups` 组），记 `p50/p95/p99/max`、`>50ms` 帧数、GC、实际在世数。

## 八、不许做的事（违反即拒收）

1. 改用 `new KnightBullet()` 之类直接构造，绕过真实脚本。
2. 删除其余 3 种角色、或把 `m_bullets` 改成恒等序。
3. 用 synergy / 换装配置当载体。
4. 把 `FAIL_HARNESS`（找不到 bank / 种子耗尽）写成产品失败或通过。
5. 只交编译、离线替身、或 source-only 就宣称原生通过。
6. 改任何既有驱动（`RealPlayChancebulonInstance.cs` 等）的行为。

## 九、交付物清单

```
tests/RealPlayPurpleWizardInstance.cs                新驱动
tests/test_purple_wizard_knight_native.ps1           #53
tests/test_purple_wizard_mage_native.ps1             #54
tests/test_purple_wizard_bard_native.ps1             #55
tests/test_purple_wizard_rogue_native.ps1            #56
tests/test_purple_wizard_knight_options.ps1          静态接线测试
tests/test_purple_wizard_mage_options.ps1
tests/test_purple_wizard_bard_options.ps1
tests/test_purple_wizard_rogue_options.ps1
tests/projectile-instances/purple-wizard-knight.json
tests/projectile-instances/purple-wizard-mage-emitter.json
tests/projectile-instances/purple-wizard-bard-bounce.json
tests/projectile-instances/purple-wizard-rogue-teleport.json
+ 最小改动：RealPlayProbe.cs / RealPlayProjectileInstanceArena.cs /
            run_real_play_probe.ps1 / projectile-inventory.json
```

**编译必须 `CSC_EXIT=0`**；`_options.ps1` 必须全绿（静态接线，不启动游戏）。
