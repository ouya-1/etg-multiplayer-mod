# #318 / dragun-spawnbones-debris：Dragun 骨屑客机未复现

日期：2026-10-30（本机 UTC+8）
基线：`e34a5bca9b4eb67b740251c59d8b85139e3a700d`（#318 / g2-direct-audio 之后）

## 缺口（`UNCOVERED(product-gap:dragun-spawnbones-debris)`，出自 #92）

枪龙战死时最后一步的骨屑**不经过**已有的两条死亡附属物通道：

| 原生 | 行为 |
|---|---|
| `decompiled/DraGunDeathController.cs:183-213` | `SpawnBones(bonePrefab, count, min, max)`：`SpawnManager.SpawnVFX` → `GetOrAddComponent<DebrisObject>()` → `Trigger(...)` |
| `decompiled/DraGunDeathController.cs:122-126` | `OnDeathExplosionsCR` 里五次调用：finger ×2、neck ×2、skull ×1 |
| `decompiled/AdvancedDraGunDeathController.cs` | 高级体同形，只有 finger / neck 两种预制体 |

`SpawnBones` 既不经过 `HelmetController.OnPreDeath`，也不经过 `ExplosionDebrisLauncher.Launch`，
所以 0xD3 通道（#370）此前只覆盖头盔与 launcher 的碎片，骨屑在主机甩了、客机什么都没有。

## 实现

**不新增通道**：0xD3 记录里加第三类 `kind`。

* `src/EtgMultiplayerEnemyDeathDropWire.cs`：`KindSpawnBones = 2` 并入 `KindMask`；记录布局、
  长度、`PerDeathMax`、`ChunkMax` 全部不变。
* `src/EtgMultiplayerEnemyDeathDrop.cs`：
  - 在 `DraGunDeathController.SpawnBones` / `AdvancedDraGunDeathController.SpawnBones`（都是 private）
    上装 prefix/postfix；prefix 复用 `BeginDebrisCapture` 的 `AllDebris` 快照，
    postfix 只取差集 —— 与 launcher 路径**同一份**深度计数，因此同一次死亡不会被两条路径重复计数。
  - `index` 是「死亡控制器自己序列化字段」的下标（finger=0 / neck=1 / skull=2；高级体只有 0/1），
    `nameHash` 仍是预制体名；客机 `BonePrefabAt` 按同一下标取本端预制体，
    名字不一致就计 `bonesMissing` 并拒绝重放，**不拿别的骨头顶上**。
  - 骨屑的线上 id 不新分配。原生时间线是「击杀 → 0.3 s → heart_burst → 3 s → 1.5 s → 0.75 s
    → 0.75 s → SpawnBones」，到骨屑时已经 9 s 以上：`enemyStates` 早被死亡扫描摘掉，#368 的
    `enemyVfxDying` 只有 8 s。因此新增**同一次死亡扫描处**登记、存活 30 s 的
    `实例 id → 线上 id` 表（`NoteDeathDropDeathId`），取值顺序是
    `enemyStates` → 这张表 → `enemyVfxDying`。三者都不知道就整次拒绝捕获，**不猜 id**。
  - 客机侧 `DeathDropBodyFor` 多一层回落：`bossChildrenRetirements` 里那条恰好在演死亡的身体
    （`BossPresentationLifetime.MaximumSeconds = 45 s`），与死亡视图画的是同一具。
  - 捕获到就 `FlushDeathDropBatch()` 立刻发：五次 `SpawnBones` 在同一帧，
    按 `ChunkMax=8` 分批会在第二批之后留尾巴，而原生随后就 `Destroy(base.gameObject)` 并进楼层结算。
* `src/EtgMultiplayerProtocol.cs`：`Revision` 147 → 148。旧端在 kind 白名单整包拒收，不静默混跑。
  `src/EtgMultiplayerMod.cs` 的 `PluginVersion` = `0.148.0`。

### 两次自证的弯路（保留，因为它们是这条通道的实际判据）

1. 第一版按 `name == prefab.name || name == prefab.name + "(Clone)"` 认骨屑，**全不中**。
   原因是 `SpawnBones` 走 `SpawnManager.SpawnVFX` → `PathologicalGames.PoolManager`，
   而 `PrefabPool.SpawnNew` 在实例化之后调 `nameInstance`（`PrefabPool.cs:414`）
   往名字末尾追加补零编号，实例名是 `"<prefab>(Clone)NNN"`。判据改成
   «前缀 + `(Clone)`? + 数字?»，只认这三种形状，其余仍返回 -1。
2. 第一版只在 `enemyStates` / `enemyVfxDying` 里找 id，实测 `id=-1`（见下"修前"栏）。
   加表之前先把探针打出来，才确认 `SpawnBones` 确实被钩到、且身体还在 dying。

## 离线

`tests/EnemyDeathDropWireTests.cs` 增加到 80 条：`KindSpawnBones == 2`、掩码放行 2、
非法 kind 变为 3（bit 掩码无法拒绝 bit0，最小非法值由此上移）、骨屑记录往返、
手写 kind=3 的包端到端被拒。

```
OK 80 checks
MAX_INNER_PAYLOAD=1164
```

`test_protocol_revision_sync`：

```
PASS V9 files=8
REVISION_SYNC_OK revision=148 checks=9
```

## 原生（授权：docs/current/NATIVE_TEST_AUTHORIZATION.md）

走既有 Dragun 原生 wrapper（`tests/test_boss_presentation_dragun_native.ps1`，
cases = intro,combat,near-death,death），同一套 fixture / seed / 观察窗，只换候选 DLL。

**没有单独跑"修前"基线。** 骨屑在本改动之前根本不在 0xD3 通道里，#92 各 lane 报的就是
`UNCOVERED(product-gap:dragun-spawnbones-debris)`，所以"修前"是通道缺失，不是一个可测读数。
下面三行是同一份候选在实现过程中的实测，逐行是当时**产品自己**打印的：

| 轮 | 产品状态 | 主机 `DEATH-DROP bones` / probe | 客机 `DEATH-DROP-CLIENT` |
|---|---|---|---|
| 第 1 轮 | 有钩子、无 id 表 | `probe id=-1 dying=True scanned=0 fresh=0 matched=0 captured=0` | `recv=0` |
| 第 2 轮 | 有 id 表、按原名匹配 | `probe id=0 dying=True scanned=… matched=0 captured=0`（钩到了、id 有了、名字对不上） | `recv=0` |
| **修后**（本轮，`94458bfe18e36c4f…`） | 前缀匹配 + 立即 flush | `id=0 captured=5/5/2/1/1`，累计 `totalCaptured=14 totalSent=14` | `recv=14 replay=14 missing=0 dropped=0 invalid=0 … bonesReplay=14 bonesMissing=0` |

修后这一轮（`build/goal-20261030/issue318/native-318-audit-20261030-143811/`）主机侧原文：

```
DEATH-DROP capture first kind=spawnbones frame=5890
DEATH-DROP bones id=0 captured=5 totalCaptured=5 totalSent=5
death-drop spawnbones probe id=0 dying=True scanned=10 fresh=5 matched=5 captured=5
DEATH-DROP bones id=0 captured=5 totalCaptured=10 totalSent=10
DEATH-DROP bones id=0 captured=2 totalCaptured=12 totalSent=12
DEATH-DROP bones id=0 captured=1 totalCaptured=13 totalSent=13
DEATH-DROP bones id=0 captured=1 totalCaptured=14 totalSent=14
```

客机侧原文（同轮）：

```
boss children death retained id=0 replica=True advanced=0
boss death view first frame id=0 sequence=1
DEATH-DROP-CLIENT tc=585051046 recv=14 replay=14 missing=0 dropped=0 invalid=0 … bonesReplay=14 bonesMissing=0
```

两端 14 对 14、missing=0：主机甩了多少块、客机就用**本端同一 prefab** 重放了多少块，
名字哈希一致（不一致会进 `bonesMissing`）。

## 验收边界（不勾选）

- 证明的是**通道 + 数量**：主机确实把骨屑当事实发出，客机按同一下标取到同名预制体并 `Trigger`。
  **没有**做逐帧像素比对，也没有断言骨屑落地后的最终位置与主机一致（同所有 0xD3 记录：
  传的是触发时的位置/力/高度，落点由两端物理各自积分）。
- wrapper 的 analyzer 对本轮候选仍给出 `intro/B FAIL_NATIVE particleMax>0`
  （#92 原有的入场粒子缺口，与本改动无关：修前那几轮同一项也是红的），
  其余 7 个角色/阶段组合全 PASS。因此 `issueClosureEligible=False`，本票只收
  `dragun-spawnbones-debris` 这一项。
- 高级体（`AdvancedDraGunDeathController`）只有两块骨，代码按同一判据走，但本轮原生窗跑的是
  普通枪龙，**高级体这一支没有原生证据**，按未覆盖记。

## 清理

| 范围 | 清理前 | 清理后 | 删除 |
|---|---|---|---|
| `build/goal-20261030/issue318/` | 496,665,023 B | 5,437,683 B | **491,227,340 B** |
| ├ 第一段（停在 143007，仅留结果文件） | 496,665,023 B | 23,025,706 B | 473,639,317 B |
| └ 第二段（重建为 143811 后） | 136,570,074 B | 5,437,683 B | 131,132,391 B |

保留：`native-318-audit-20261030-143811/{result.json, music-audit.json, native-r1/A/player.log,
native-r1/B/player.log, native-r1/analysis/summary.json|.csv}`、修前 DLL（`prefix/`，4,677,632 B）
与 `cleanup-20261030.json`。删除的是可再生的运行产物：每端整份 `BepInEx/` 拷贝（含 core DLL、
配置、`etgm_logs`）、帧时间表/截图/`experience-*` 报告、以及被取代的 12 轮与 2 次被中断的尝试
（143007 的第二次、143526 的 `INVALID(runner-exception)`）。

清理脚本按 `build/` 内的临时脚本执行（`build/tmp/cleanup318c.py`，不入 Git）；
`local/` 未改动，因此不涉及 `tools/prune_local.ps1`。
