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

用 `28984a40`（#375 之后、本改动之前的提交）现构建的产品跑**同一套** fixture 作为修前基线 ——
那一版里 `DEATH-DROP` 行连 `bonesCaptured/bonesReplay` 这两个字段都还没有，因为骨屑根本不在通道里：

| 轮 | 产品 | 主机 `DEATH-DROP` | 客机 `DEATH-DROP-CLIENT` |
|---|---|---|---|
| **修前** | 由 `28984a40`（#375 之后、本改动之前的提交）现构建，`b445b9785c4cabd3…`（`150541`） | `captured=0 sent=0 …`（无骨屑字段） | `recv=0 replay=0 missing=0 …` |
| **修后** | `111fa3bd6ca4be16…`（`152758`，已提交候选 + 0xBB 只读计数） | `id=0 captured=5/3/2/2/1`，累计 `totalCaptured=13 totalSent=13` | `recv=13 replay=13 missing=0 dropped=0 invalid=0 … bonesReplay=13 bonesMissing=0` |

实现过程中另外两轮（同一候选的不同中间态，产品自己打印的）说明了这条通道的两个真实前提：

| 中间态 | 主机 probe | 客机 |
|---|---|---|
| 有钩子、无 id 表 | `id=-1 dying=True scanned=0 fresh=0 matched=0 captured=0` | `recv=0` |
| 有 id 表、按原名匹配 | `id=0 dying=True … matched=0 captured=0`（钩到了、id 有了、名字对不上） | `recv=0` |

修后这一轮（`build/goal-20261030/issue318/native-318-audit-20261030-152758/`）主机侧原文：

```
DEATH-DROP capture first kind=spawnbones frame=5822
DEATH-DROP bones id=0 captured=5 totalCaptured=5 totalSent=5
death-drop spawnbones probe id=0 dying=True scanned=46 fresh=5 matched=5 captured=5
DEATH-DROP bones id=0 captured=3 totalCaptured=8 totalSent=8
DEATH-DROP bones id=0 captured=2 totalCaptured=10 totalSent=10
DEATH-DROP bones id=0 captured=2 totalCaptured=12 totalSent=12
DEATH-DROP bones id=0 captured=1 totalCaptured=13 totalSent=13
```

（`scanned` 是本帧 `AllDebris` 的全量、`fresh` 是差集。每次死亡 `SpawnBones` 被调用 5 次
——finger×2、neck×2、skull×1，每次 `Random.Range(3,6)` / `Range(1,3)` / 1 ——
所以 13 这个数逐轮会在 10–14 之间摆动，是原生随机量，不是丢包。）

客机侧原文（同轮）：

```
boss children death retained id=0 replica=True advanced=0
boss death view first frame id=0 sequence=1
DEATH-DROP-CLIENT tc=588037000 recv=13 replay=13 missing=0 dropped=0 invalid=0 … bonesReplay=13 bonesMissing=0
```

两端 13 对 13、missing=0：主机甩了多少块、客机就用**本端同一 prefab** 重放了多少块，
名字哈希一致（不一致会进 `bonesMissing`）。

修前基线（`150541`，`28984a40` 现构建）同一 fixture：主机行里连 `bonesCaptured` 字段都没有，
客机 `recv=0 replay=0`。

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
- 顺带量到一条**与本改动无关的既有缺口**（修前、修后两版读数完全相同，属 0xBB 车道而非 0xD3）：
  客机 `clientNearDeath` 两条判据在修前 DLL 上同样是红的 ——
  `the native near-death white flash reached the client: fadeMin=1`、
  `the crackton ambient lift reached the client: min=0.605968237 max=0.605968237`，
  而主机同一轮 `ambientBefore=0.5789 ambientAfter=0.9200`、`fadeMin=0.0`。
  本轮把加上了只读计数，**定位到了根因**（下一节）。`0xBB` 车道的修复不在本项范围内。

## 顺带定位：0xBB 整帧被一个部件拖死（#318 `room-customAmbient` 的前置）

主机侧确实在发：新增只读计数 `dragun-intro host screenFrames=… maxParts=4`（濒死窗口内 324 帧带
screen 记录，帧里 4 个部件 = 2 精灵 + `KindAmbient` + `KindFade`）。
客机侧收到的帧也一直在：`clientParts` 濒死期恒为 1（汇编后的 `Frame.Parts` 长度，
这一项读的是**收到**的帧，与应用无关）。

但客机**一帧都没应用过 screen 记录**：新增计数 `dragun-intro apply ok=79 sameSeq=222
actorMissing=0 wrongActor=0 resourceMissing=0 roomMiss=0 threw=1 screenAmbient=0 screenFade=0`，
且抛出原文是

```
dragun-intro apply threw: Dragun material or layer ambiguous: collection=VFX_Enemy_Collection
  sprite=448 a=VFX_DraGun_IntroHandPoofRight@0/0/False b=VFX_DraGun_GlockFront_Muzzleflash@22/0/False
```

即：`DragunIntroResources.Resolve` 按「collection key + override-material 位」选资源，
而 `VFX_Enemy_Collection` 这一个集合里同时有宿主采样的手部 poof（layer 0）和枪口闪光（layer 22），
两者 layer 不同 → 抛 `Dragun material or layer ambiguous` → `TryApplyDragunIntroFrame`
把整条流 `Closed = true` 并 `Dispose`，**同帧的 `KindAmbient/KindFade` 一起被丢掉**。

这解释了为什么 `screenAmbient/screenFade` 恒为 0：不是 screen 记录没被采样，也不是没被传输，
而是**同一帧里有一个精灵部件解析不出来，整帧被拒**。

（试过先按 `spriteId` 精确匹配再回落到图层唯一性判据：仍抛同一条，因为抛出来的是
`sprite=448` 那一帧，说明同一帧里既有手部 poof 也有枪口闪光两个精灵部件本身，
不是选择逻辑的问题。该实验已回退，只保留诊断信息。）

**下一步**（属 `room-customAmbient` / 0xBB 车道，不在本项范围）：screen 记录与精灵部件在
应用时应当分离——一个精灵解析失败不该让同一帧的主机原生屏幕状态（白闪/环境光）一起丢。
这需要改 `TryApplyDragunIntroFrame` 的失败语义（是整帧拒还是逐部件拒），是一次行为变更，
必须先有独立的取舍与取证，本票不动它。

### 2026-11-02 复核：真正失败点在资源构造期，不在 Apply

按当前源码重读后修正上段的一个细节：`DragunIntroVisual.Apply` **本来就**先把所有部件解析完
（`EtgMultiplayerDragunIntroVisual.cs:71-79`，注释写明 screen 最后应用、丢一个精灵不该留下半应用的灯光），
所以“整帧拒”并不是 `Apply` 内的顺序问题。实际抛出发生在更早的 `DragunIntroResources` 构造期：

- `EtgMultiplayerDragunIntroResources.cs:76-77`（`AddRoot`）：效果精灵不是 `tk2dSprite` 即抛
  `Dragun effect sprite type is not represented`；
- 同文件 `:101/:104/:106/:109/:113`：粒子非纯视觉、无授权名、容量 1024、键 0、粒子资源歧义。

因此 `stream.View` 根本建不起来（`EtgMultiplayerDragunIntroTransport.cs:183-190` 的
`new DragunIntroResources(prefab)` 抛 `InvalidOperationException`），`Apply` 一次都不会跑，
同帧 screen 记录必然全丢。这些抛出是**刻意的资源契约**（不让未审查资源变成表现层），
放宽它们会把未经审查的对象带进渲染路径，风险高于收益。

所以正确方向不是放宽 `Resolve`，而是让 screen 记录**不依赖精灵资源构造成功**
（例如 screen 走独立的、无资源解析的应用路径）。这是结构性改动，需要独立设计与取舍，
本轮不动；结论待独立反驳核验确认后再定级。

### 独立反驳核验结论（2026-11-02）

`verify318-dragun-frame-abort-r1`（5 文件 / 6 调用，只读静态）判定 **机制部分 confirmed**，
并反驳了原文的“**同帧**一起丢”措辞：

- 成立：抛错发生在任何 screen 写入之前（`Visual.cs:71-79` 先解析、`:83-111` 才写、screen 在 `:87-98`）；
  抛错后 `Transport.cs:191-202` 置 `Closed` 并 `Dispose`；`LastDrawnSequence` 只在成功路径更新；
  关闭后 `:113` 直接 `continue`、`:74` 在汇编前返回，故后续帧全部丢弃且无补偿路径；
  `screenAmbient/screenFade` 仅在 `:207-208` 成功路径累加，全 `src` 无第二处。
- **被反驳**：“同帧一起丢”。探针 `clientParts` 取的是 `stream.Frame.Parts.Length`
  （`tests/RealPlayBossPresentationDragun.cs:850-852`）；文档记载客机 `clientParts` 恒为 1，
  而主机帧是 4 部件，说明抛出那一帧本身只有 1 个部件、**不含** Ambient/Fade。
  正确表述是：**screen 记录是被关闭后的所有后续帧丢掉的**，不是与出错精灵同帧一起丢。
- 同时指出文档 `:164-166` 的解释有误：歧义判据比较的是同一 collection 下两个**已登记资源**
  （`Resources.cs:146-151,165-192`），与“帧里有几个部件”无关；日志打出 layer0/layer22
  只说明该部件 `part.Layer == NoLayer`，没走图层过滤。

因果链（资源构造失败 → 流关闭 → 后续 screen 帧全丢 → 计数恒 0）保持成立；
“同帧”这一更强说法撤回。修复方向仍为结构性改动，需独立取舍，**本轮不改**。

## 清理

| 分段 | 清理前 | 清理后 | 删除 |
|---|---|---|---|
| 第一次收尾（停在 `143811`） | 496,665,023 B | 5,437,683 B | 491,227,340 B |
| 修前基线 + 0xBB 取证那一批（停在 `152758`） | 587,947,144 B | 1,499,508 B | 586,447,636 B |
| **累计** | — | — | **1,077,674,976 B** |

保留（共 1,499,508 B）：

- `native-318-audit-20261030-152758/`：最终候选一轮，`result.json` + `music-audit.json` +
  两端 `player.log` + `analysis/summary.json|.csv`；
- `native-318-audit-20261030-150541/`：**修前基线**一轮（由 `28984a40` 现构建），同样五项；
- `cleanup-20261030.json`：本次的清理账目。

删除的都是可再生的运行产物：每端整份 `BepInEx/` 拷贝（core DLL、配置、`etgm_logs`）、
帧时间表/截图/`experience-*` 报告、被取代的 10 轮（含 2 次 `INVALID(runner-exception)`）。

清理脚本是 `build/tmp/cleanup318d.py` / `cleanup318e.py`（都在 `build/` 内，不入 Git）；
`local/` 未改动，因此不涉及 `tools/prune_local.ps1`。

另：为构建修前基线临时 `git worktree add ../mm_prefix_wt 28984a40`（工作区外、游戏根目录下），
用完已 `git worktree remove --force`，`git worktree list` 里不再有它。
