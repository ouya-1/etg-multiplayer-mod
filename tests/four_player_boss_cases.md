# 两个 Boss 的四端用例：执行手册（Trigger Twins / The Gorgun）

**本手册有两档口径，别混**：

| 档 | 场景名 | 场地 | 验收口径 |
|---|---|---|---|
| 真实场地档 | `twins-arena` / `gorgun-arena` | 第 1 / 2 层**游戏自己生成**的真实 boss 房（含 boss 门与进入流程、开场 doer/演出、boss 卡、场地几何与小怪投放） | **是**（用户要求：不能直接召唤测试） |
| 召唤档（诊断） | `twins` / `gorgun` | 夹具在 `Entrance` 房里 `AIActor.Spawn` 一具出来 | **不是**：只用于把"物件/伤害路径/帧时口径"单独隔离出来看，任何结论都要在真实场地档里复核 |

对应代码：
- 用例实现 `tests/FourPlayerBossCasesScenario.cs`（`FourPlayerScenario` 的一个 partial）：
  召唤档 `RunTwinsPhantomCase` / `RunGorgunStutterCase`（保留不动），
  真实场地档 `RunTwinsArenaCase` / `RunGorgunArenaCase` + "真实 boss 场地档"一节
  （`BossCaseArena*` 族：解析/钉住/前置断言/进场）；
- 分岔挂点 `tests/FourPlayerBossScenario.cs:192-242`（`-etgm-four-boss` 分支里按场景名分派，
  四个用例的入口在 `:229-232`；`twins-arena` 的"生成之前钉住"钩子在 `:199-214`）
- 编译清单 `tests/r1-fixture-sources.txt:33`
- runner `tests/run_four_player.ps1`：`ValidateSet`(:7)、BossKey/超时默认值(:107-121)、
  `-etgm-four-scenario` 映射(:332)、`-etgm-four-boss` 传参(:426-429)、
  真实场地档前置证据 `Assert-BossArenaEvidence`(:696-746)、
  裁决支 `elseif ($Scenario -eq 'twins' -or $Scenario -eq 'twins-arena')`(:1043)
  与 `elseif ($Scenario -eq 'gorgun' -or $Scenario -eq 'gorgun-arena')`(:1239)

两者都**复用**已经跑通的机制，不新写 Boss 生成：
`-Scenario altboss` 那条 `-etgm-four-boss` 通道（`FourPlayerBossScenario.cs:192-242` →
`ResolveBossPrefab`/`SeededBossRoom`/`AIActor.Spawn`）＋ `jammed` 场景的
`JammedSurveyPrefabs`/`JammedResolvePrefab`（`FourPlayerJammedScenario.cs:582-637`）与
`JammedSpawnHost`/`JammedBarrier`/`JammedPublishKeys`/`JammedReadKeys` 原语。

**真实场地档（`twins-arena` / `gorgun-arena`）不种 boss**：它让**这一层自己生成**那间 boss 房
（`BossManager.PriorFloorSelectedBossRoom` 钉住目标 Boss 的房间原型，生成由游戏做），再走
**产品自己的 boss 集合门**进去（`GetBossAssembly`，与加特林鸥档同一条，
`FourPlayerBossScenario.cs:240-345`）。细节、前置断言与"和召唤档的差别清单"见 §2.3。

---

## 0. 跑前（冻结窗口内）必做

1. **停掉所有写入方**：`src/*.cs`、`BepInEx/plugins/**`、`BepInEx/config/**`、正式存档、
   `build/EtgMultiplayerMod.dll` 都必须静止。`run_r1_dungeon.ps1:87-99` 的 `Get-ProtectedInputs`
   会在跑批前/后比对这些输入的哈希，`:589` 要求全等；跑批期间任何写入都会判 INVALID。
2. **关掉所有 EtG 进程**（runner 自己会 `throw 'Close existing game instances first.'`，但先关更省事）。
3. **runner 不能并发**：`run_four_player.ps1` 与 `run_r1_dungeon.ps1` 共享
   `BepInEx/plugins` + `config` + `etgm_logs`，一次只跑一个。
4. **`build/EtgMultiplayerMod.dll` 必须与 `BepInEx/plugins/EtgMultiplayerMod.dll` 逐字节相同**
   （runner 开头就会查，不同会直接 throw）。
5. 确认 `tests/r1-fixture-sources.txt` 里有 `FourPlayerBossCasesScenario.cs`——**没有这一行，
   夹具编译会失败**（`run_four_player.ps1:142` 用这份清单喂 `csc`）。

## 1. 怎么跑

工作目录 `multiplayer_mod/`（runner 用 `$PSScriptRoot` 定位，cwd 不敏感）：

```powershell
# ★ ① Trigger Twins（真实场地档）：第 1 层真实生成的 boss 房
powershell -NoProfile -ExecutionPolicy Bypass -File tests\run_four_player.ps1 `
    -Scenario twins-arena -RoleCount 4

# ★ ② The Gorgun（真实场地档）：下潜到第 2 层，在那一层的真实 boss 房里打
powershell -NoProfile -ExecutionPolicy Bypass -File tests\run_four_player.ps1 `
    -Scenario gorgun-arena -RoleCount 4

# 诊断档（**不是**验收口径，只在需要把物件/伤害路径/帧时口径单独隔离出来看时跑）
powershell -NoProfile -ExecutionPolicy Bypass -File tests\run_four_player.ps1 `
    -Scenario twins -BossKey bro -RoleCount 4
powershell -NoProfile -ExecutionPolicy Bypass -File tests\run_four_player.ps1 `
    -Scenario gorgun -BossKey meduzi -RoleCount 4
```

- `-BossKey` 可以不传：`twins`/`twins-arena` → `bro`，`gorgun`/`gorgun-arena` → `meduzi`
  （`run_four_player.ps1:113-116`）。显式传就听显式的。
- 超时自动抬高：召唤档 480s、真实场地档 720s（`gorgun-arena` 多一层下潜与进场流程）。
- `gorgun` 与 `gorgun-arena` **默认打开 `-etgm-perf`**（同 `stutter`/`meshes` 的先例）。
  `twins`/`twins-arena` 不开。
- 真实场地档不需要 `-CaptureFrames`：夹具自己会存关键 PNG（进场那一刻 + 隐藏姿那张）。
- 单次时长：召唤档约 4~6 分钟；真实场地档约 6~9 分钟（`gorgun-arena` 多一次换层，
  电梯窗口本身最多 75s + 第 2 层加载）。

- `-BossKey` 不传时按场景取默认（见上）；超时只对这四个场景抬高（其它场景的命令行与期限逐字不变）。
- `gorgun` / `gorgun-arena` **默认就打开 `-etgm-perf`**（与 `stutter`/`meshes` 同一先例）：弹幕物化被拒的
  **唯一直接证据**在每 30 秒的 `FRAMEBUDGET` 里（`createProj defer/peak/quota`，`src/EtgMultiplayerProfiler.cs:839-925` +
  `src/EtgMultiplayerWorkScheduler.cs:1004-1006`，配额 proj=8/enemy=2）。它是每 30 秒一行日志，对帧时的影响可忽略。
  这个开关关不掉（要用纯净帧时另跑一次 `-Scenario altboss -BossKey meduzi` 作为对照）。`twins`/`twins-arena` 不开。
- 不出画面：四个场景都**不**需要 `-CaptureFrames`；夹具自己会存关键 PNG（见 §3）。

## 2. 判定标准（断言原文 + 红的样子）

### 2.1 `twins`（Trigger Twins）

红的方式有两种：夹具端的 `Check`（→ 该端 `RESULT: ... failures>0` → runner
`throw "$role failed"`，见 `run_four_player.ps1:589`），以及 runner 端的 `throw`。
两类都会让整跑**不**打印 `FOUR-PLAYER-PASS`。

| # | 断言（原文在括号里） | 产品改坏了会怎样 |
|---|---|---|
| ①-a | 每一具原生 prefab 的份数与权威一致：`TWINS-COUNT-FAIL <端> holds N replica(s) of guid X while the authority holds M`（runner :1068）/ `... holds K distinct Trigger Twins guids while the authority holds 2`（:1072） | 非主机端多出/少了 Boss 复制体（重复广播、id 复用、漏销毁）立刻红，消息里点名 guid 与两侧份数 |
| ①-b | 权威必须恰有 2 具、每 guid 1 具：`The authority did not hold exactly one Trigger Twin per guid (got …)`（runner :1056-1058） | 主机自己种错（只种了一具 / 种了两具同 guid）时红——防止"比对了半天，权威本身是错的" |
| ②-0 | 门禁覆盖 **`body` / `weapon` / `silhouette`**（`silhouette` = `/shadow` 与 `/intro shadow dummy`，正是用户报的"多出来的黑物件"；从前它们归在 `other` 里被 `$_.kind -ne 'other'` 整类过滤掉 ⇒ 藏了很久）。`outline`（`/BraveOutlineSprite`，身体描边）**单独留出门禁**并逐端记账：`TWINS-VISUAL-OUTLINE pose=… nodes/rendered A=… B=… C=… D=…`（已知的既有差异是「只有权威还带着这层描边」，把它并进门禁会让用例为与用户现象无关的差异而红，丢掉又是静默忽略） |
| ②-a | 渲染集**逐节点**相等：`TWINS-VISUAL-FAIL <端> N divergence(s) …; first: TWINS-PHANTOM pose=… key=… node=… kind=weapon rendered=… guid=…: no authority counterpart`（runner :1040，逐条 `TWINS-PHANTOM` 在 :1016/:1026） | 非主机端渲染了权威没渲染的门禁节点（`body`/`weapon`）＝用户报的"凭空多出的武器状物件"；消息里给出**节点路径**（例如 `/Gun`、`/Gun/hand_l`）与 key，可直接对号 |
| ②-b | 同一条也覆盖反方向：`TWINS-VISUAL-GAP pose=… <端> key=… node=… kind=…: the authority has this node, <端> has none`（runner :1034） | 副本层级与 prefab 不一致（少了权威画出来的东西） |
| ②-c | 姿势安全阀：夹具的姿势没改变权威渲染集时**不判**——`TWINS-VISUAL-SKIP pose=hidden (… combat=6 hidden=0; not judged)`（runner :1004-1006） | 防止"夹具姿势没生效"被误报成产品缺陷 |
| ②-d | 摆出来的姿势必须是**完整**的 native 姿：显示姿在 `ToggleRenderers(true)` 之后还要照 `BulletBrosIntroDoer.EndIntro` **关掉开场替身影**（`decompiled/BulletBrosIntroDoer.cs:125`；`DoIntro` 播完同样关一次，`:156`）。夹具现已如此（`FourPlayerBossCasesScenario.cs:1065-1125`），并落一行 `BOSS-CASE-TWINS-POSE-APPLY visible=… reason=… introDummySeen=… introDummyOff=…`。（武器/手另有 §2.9 的"清覆盖表 + 空 reason 重载"；两件合起来才算完整原生姿）
    **不补这一步，"战斗姿"就是夹具自己造出来的非原生状态**：`AIActor.ToggleRenderers` 是**整具子树**的渲染器扫描（`decompiled/AIActor.cs:2089-2093`），连只在开场存在的 `/intro shadow dummy` 一起点亮 ⇒ 权威端多出一个战斗期本不该有的黑剪影，门禁却报成"客户端少画了一个"（方向正好反）。实测：round-11 twins-arena `20260921-001816-724` 的 `pose=combat` A=1 / B=C=D=0，而**同一跑的自然战斗** `pose=live` 四端全 0（原生清理没坏）⇒ 判为夹具摆姿口径，产品不动 | 若哪次 `introDummySeen=0`（没找到目标）或该步没执行，`pose=combat` 会立刻红成 `TWINS-PHANTOM`，而日志能区分"没目标"与"执行了没生效"。另：`pose=live` 仍未摆过姿势，用户报的那类跨端分歧（round-10 的 A=0 / B=C=D=1）由它兜底 |
| ③-a | 副本不得还挂着原生接触伤害委派：`TWINS-CONTACT-STRUCTURE-FAIL <端> replica key=… (guid …) still carries the native touch-damage subscription: specRigidbody.OnCollision has N AIActor subscriber(s), CollideWithOthers=…, CollisionDamage=…`（runner :1092-1100） | 这是最直接的结构判据：`AIActor.OnDisable()` 是空方法（`decompiled/AIActor.cs:2075-2077`）、注销只在 `OnDestroy`（`:1468`），而碰撞是普通 C# 委派（`:2131`）⇒ 只把副本的 MonoBehaviour `enabled=false`（`src/EtgMultiplayerMod.cs:1924-1931`）**摘不掉**它；副本的 `SpeculativeRigidbody` 又被 `ConfigureEnemyHitCollider` 重新 `enabled=true; CollideWithOthers=hittable`（`src/EtgMultiplayerCombat.cs:461-469`）⇒ 副本自己跑 `AIActor.OnCollision` 并给玩家 `ApplyDamage(CollisionDamage, …, DamageCategory.Collision)`（`decompiled/AIActor.cs:1731-1746`） |
| ③-b | 探针不许瞎：主机自己的那两具**必须**看得见这条委派，否则整跑判无效：`TWINS-CONTACT-STRUCTURE-INVALID the collision-subscriber probe read 0 on the authority's own Trigger Twins too …`（runner :1101-1105） | 防"探针永远读 0 ⇒ 所有的 0 都是假绿"。结构判据 = **按 key（wire id）把两次采样配对**再判，唯一出口是
`TWINS-CONTACT-STRUCTURE-PAIRING role=… host=… verdict=<steady-contract|artifact-missing-key|artifact-dead-body|needs-escalation|contract-violation> …`（实现 `tests/TouchSubscriptionPairing.cs`，夹具与离线契约套件**同一份**代码）：
① key 只在其中一次出现 ⇒ artifact（对象被替换/销毁）**不红**；② key 两次都在但后一次 body 已不在 ⇒ artifact **不红**；
③ 活的 body 而主机不是稳态 1/1 ⇒ `needs-escalation` **不判产品红**（我们那套中和代码进不到主机：`src/EtgMultiplayerEnemyVisuals.cs:498` 头一句就是 `if (!IsClient) … return;`，原生又只在 `OnDestroy` 解绑 `decompiled/AIActor.cs:2135-2152 ← :1468`）——另打一行 `TWINS-CONTACT-STRUCTURE-NEEDS-ESCALATION`；
④ 稳态期望（破了才红，**只有非主机**）：**非主机副本**恒 `onCollisionAIActorSubscribers==0` **且 `collisionDamage==0`**。
**主机侧一律不判红**（已核实"活着的 AIActor 被谁摘空"这条路在原生里不存在：绑点唯一 `decompiled/AIActor.cs:2128-2131`、
摘点唯一 `:2150-2152` 且唯一调用者是 `OnDestroy:1468`，`RegisterCallbacks` 不存在），主机只分三类**记账/升级**：
（i）链上 ≥1 且 AIActor 那条在 ⇒ `steady-contract`；（ii）链上 ≥1 但 **AIActor 那条不在** ⇒ `host-legal-no-actor-handler`
——**原生合法**（双子 `BulletBroRepositionBehavior` 会往同一条 `OnCollision` 追加自己的处理器且永不摘
（`decompiled/BulletBroRepositionBehavior.cs:89-91`），而 `AIActor` 的绑定在 `Awake` 时若 SR 为空就被跳过
（`:2128-2131`）⇒ 那具实例**终生 0 订阅**）；（iii）活体却是**空链**（0/0）或两次读数互不相同 ⇒
`needs-escalation`（具名升级排查，仍不红）。**两列必须成对读**（`onCollisionSubscribers` 与
`onCollisionAIActorSubscribers`）——单看后一列会把双子那种合法链误判成"订阅被摘"。
主机侧真正要的是**功能型对照**（玩法级）：`TWINS-CONTACT-ATTRIBUTION-CONTROL` 现在要求主机贴上去**真的掉血**
（`>=1` 个 `DamageCategory.Collision` 事件**且伤害值 > 0**）。
第二次采样写 `bosscase-twins-colliders-after.tsv`（列同前者）；`TWINS-CONTACT-STRUCTURE-SKIP` 只在"两次采样不是同一批活体 ⇒ 这一趟判不了"时出现。另外主机侧有一条**最硬的旁证**：`TWINS-CONTACT-HOST-BYPASS` —— `NeutralizeReplicaTouchDamage` 的三个计数（`replicaTouchCalls`/`replicaTouchSkipHost`/`replicaTouchSkipNoBody`，每窗口清零、夹具逐帧取 max）在主机上必须**恒为 0** |
| ③-c | 行为判据：真的贴上去了就不得掉血/掉甲：`TWINS-CONTACT-DAMAGE-FAIL <端> lost health/armor while standing on a replicated Trigger Twin (health -1, armor 0 over 3s, 120 touching frames; …)`（runner :1124-1128）+ 夹具端 `TWINS-CONTACT-DAMAGE: a replicated Trigger Twin must deal no contact damage to the non-host player (…)` | 用户报的"靠近扣血"的直接复现。**口径分档**：绝对血量面值只在**召唤档**做门禁；`arena` 档里真 boss 开火是 `Normal` 伤害、会真的掉血（round-14 的 B 端 `hpDelta=-1.5`、`otherEvents=3 dmg=6`），夹具与 runner 同口径都只**报读数**（`TWINS-CONTACT-ABSOLUTE-SKIP …`）并把门禁交给**归因**（`TWINS-CONTACT-ATTRIBUTION`：`collisionEvents==0`）——两条判据不许自相矛盾 |
| ③-d | 贴不上不算证据：`TWINS-CONTACT-INCONCLUSIVE <端> never actually touched a replica …`（runner :1121）/ `… held only N replica(s) to walk into`（:1118）+ 夹具 `TWINS-CONTACT-PROBE-INCONCLUSIVE`（`FourPlayerBossCasesScenario.cs:902-903`） | 防止"没贴到 ⇒ 没掉血 ⇒ 假绿" |

打印出来的证据行（即使全绿也在 stdout 里，便于回填 F 条目）：
`TWINS-VISUAL pose=… authorityNodes=… authorityRendered=…`、
`TWINS-PHANTOM …`（逐条）、`TWINS-COUNT <端> guids=… replicas=…`、
`TWINS-COLLIDERS host key=… prefab=… onCollisionAIActorSubscribers=… collideWithOthers=… collisionDamage=…`、
`TWINS-CONTACT-STRUCTURE authoritySubscribers=… clients=0 (probe is live)`、
`TWINS-DAMAGE <端> touchingFrames=… replicas=… hpDelta=… armorDelta=…`。

> **预期**：这两个用例是**复现**用例。当前产品下 `②-a`（隐藏姿多出 weapon 节点）与
> `③-a`/`③-c`（副本带接触伤害）**应当红**——红就是"用户的报告被复现"。`②-a` 的 `combat` 姿势
> 与 `①-a` 应当绿（那是"没坏的地方"的对照）。若 `combat` 姿势也红，先看消息里的 `node` 与
> `kind`：`TWINS-VISUAL-GAP`（客户端缺节点）说明枪/手是运行时由 `AIShooter.Initialize()` 造出来的，
> 那是另一条（同样真实的）视觉分歧。

### 2.2 `gorgun`（The Gorgun / Meduzi）

产物的分位数只算**非载入帧**；载入帧按原生 `GameManager.IsLoadingLevel` 单独标记并另列
（口径与产品自己的过滤器同源：`src/EtgMultiplayerProfiler.cs:1099-1117`，那里明确**拒绝**
"任何 >500ms 的帧都算载入"的旧规则，因为那会把真卡顿从分布里抹掉）。

| # | 断言（原文） | 依据 / 红的样子 |
|---|---|---|
| ①-a | 每端 `bosscase-frames.tsv` 必须正好 36 行（4 阶段 × 3 石眼档 × 3 弹幕档）：`<端> wrote N rows … instead of the 4x3x3 label grid`（runner :1159-1161） | 产物结构自检 |
| ①-b | 战斗窗口够长：`GORGUN-WINDOW-FAIL <端> sampled only N combat frames`（< 600，runner :1167） | 战斗段没跑满 20s ⇒ 测量无效，不是"绿" |
| ①-c | 绝对门禁：`GORGUN-ABSOLUTE-FAIL <端> spent more than 33 ms per frame at p95 during the fight (X ms)`（runner :1201）/ `… 50 ms … at p99`（:1204） | 基线：本仓库实录四端 p95 **9.6~12.1ms(主机) / 17.6~18.6ms(客户端 B/C)**，见 `build/four-player/*/A/altboss-stutter.tsv`；`FRAME-STATS` 全跑口径 avg 9.7~20.7ms / p95 11.8~14.7ms（`build/four-player/20260920-202022-013/*/player.log`）。33ms = 一个 30fps 预算 |
| ①-d | 长帧率：`GORGUN-LONGFRAME-FAIL <端> spent X% of its combat frames over 33 ms (N of M; loading frames already excluded)`（> 2%，runner :1201） | 只在 `capMode=free` 时判（见 ②-c） |
| ②-a | 上限一致性：`GORGUN-CAP-FAIL the four ends measured different frame-cap regimes (…)`（runner :1180） | 四端帧率上限不同 ⇒ 帧时不可比，直接判无效 |
| ②-b | 对照阈值：`GORGUN-CONTRAST-FAIL <端> is X ms worse than the host at p95 (A vs B ms); … the archived altboss baseline on a healthy fight is +6.2~8.3 ms for B/C, so the hard gate is 10 ms.`（runner :1227）、`… at p99`（> 15ms，:1230）、`<端> needs more than twice the host's p95`（:1233）、`<端>'s over-33ms rate is X% above the host's`（> 1%，:1236） | 阈值是**按归档实测标定**的：十次 `altboss` 跑批里健康 Boss 上 B/C 就稳定比主机高 **+6.2~8.3ms** p95（主机 9.6~12.1ms、B/C 17.6~18.6ms、D 8.9~9.9ms，逐跑重复 ⇒ 既有的结构性不对称，不是噪声），所以硬门定 10ms；早先写的 5ms 会**在基线上就红**。用户报的现场是**非主机 ≈5fps 对主机 ≈100fps**（p95 ~200ms），10ms 的门仍差 20 倍。这四条**与帧率上限无关**，是最硬的门禁 |
| ②-c | 上限真的在压时的替换：`GORGUN-CAP-PACED the frame cap is actually pacing this run (mode=paceN); the absolute >33ms rate gates are replaced by the comparative host-vs-non-host gates`（runner :1188） | `Application.targetFrameRate` 生效时每帧都 ~33ms，>33ms 计数没有信息量。判据用**实测中位数**（`p50 > 0.8 × cap` 才算在压）而不是配置值——夹具 `Awake` 写的是 30（`tests/FourPlayerScenario.cs:144`），而实录 `FRAME-STATS` 是 avg≈10ms，即上限**没**生效 |
| ③-a | 墙钟 10s 窗口：`GORGUN-WINDOW-FAIL <端> window=K averaged X fps over 10000 ms (framesCombat=…, over33=…, projMax=…)`（< 30fps，runner :1240）、`… worst 10s window averaged X fps against the host's Y fps`（< 主机最差窗口的 50%，:1254） | 直接复刻用户那条证据的形状（非主机 10s 窗口帧数 **1009 → 53~58**）。载入占多数的窗口跳过并打印 `GORGUN-WINDOW … skipped (load-dominated …)`（:1234-1236） |
| ④ | 石眼阶段只做**分段标签、不做门禁**：主机进过石眼时打印 `GORGUN-STONE hostStoneFrames=… clients=…`（四端都有）或 `GORGUN-STONE-GAP the host's player spent N combat frames petrified while <端列表> never did; reported, NOT gated …`（runner :1272-1292）；主机没进过时 `GORGUN-STONE-ABSENT …` | 石眼判据就是 `StatsMeters` 的 `P5-25②` bit3（`src/EtgMultiplayerMeters.cs:37-41,91`），不另造探针。**故意不门禁**：`CurrentStoneGunTimer` 的唯一写入方是主机侧的石眼行为（`decompiled/MeduziStoneEyesBehavior.cs:86-91`），目前没有证据表明 mod 会把它写到接收端的本机玩家身上 ⇒ 客户端恒 0 是既有的常态缺口，把它当门禁会让这条用例为**与卡顿无关**的行为而红。主机侧的分段归因照旧（`stone|*` / `nostone|*` 行） |

打印出来的证据行：`GORGUN-FRAMES <端> combatFrames=… avgMs=… p50Ms=… p95Ms=… p99Ms=… maxMs=…
over167=… over33=… over50=… loadFrames=… loadMs=… stoneFrames=… stormFrames=… projMax=… capMode=…`、
`GORGUN-SEGMENT <端> stoneFrames=… stoneP95Ms=… nostoneFrames=… stormP95Ms=… stormP99Ms=…`、
`GORGUN-CAP mode=… targetFrameRateStart=… vSyncStart=…`、
`GORGUN-CONTRAST <端>-A dP95Ms=… dP99Ms=… dOver33=…`、`GORGUN-WINDOW …`。

每个端还会打一行 `BOSS-CASE-SEGMENT key=… combatFrames=… combatP95=… stormFrames=… stormP95=…`
（写进该端 `result.log`），把"p95 抬升落在哪一段"直接指名。

### 2.3 真实场地档（`twins-arena` / `gorgun-arena`）——**验收口径**

用户要求（2026-09-20）：`twins`/`gorgun` 那种"在空房里 `AIActor.Spawn` 一具"的打法**不合格**，
必须去**各自真实的 boss 房**里打：Trigger Twins = 第 1 层（`CASTLEGEON`，Keep of the Lead Lord），
The Gorgun = 第 2 层（`GUNGEON`，Gungeon Proper）。"真实 boss 房" = **游戏自己生成的那间**：
有 boss 门与进入流程、开场 doer/演出、boss 卡、场地几何与（boss 房自带的）小怪投放。

**场地怎么来（全走游戏自己的机制，产品一行不改）**

1. **哪一间**：boss 节点的房间由 `BossManager.SelectBossRoom()` 在建场时决定
   （`decompiled/Dungeonator/LoopFlowBuilder.cs:1030-1036` 的 `AcquirePrototypeRoom`），
   而它**优先返回** `BossManager.PriorFloorSelectedBossRoom`（`decompiled/BossManager.cs:33-37`）。
   夹具只把这个静态字段钉在目标 Boss 的**房间原型**上（该原型取自这一层的 boss 房表：
   `BossFloorEntry.Bosses[].TargetRoomTable`，匹配顺序 = 房里摆的敌人 guid → 房间表名 → 房间名，
   三层都把候选面写进 `BOSS-CASE-ARENA-SCAN` 日志）。
   - 房间本身（几何、boss 门、摆件、boss 与小怪投放）**仍由游戏生成**——这不是 `AIActor.Spawn`。
   - **必须每帧重写**：`Dungeonator/Dungeon.cs:499`（生成本身结束时）与
     `GameManager.ClearPerLevelData()`（`GameManager.cs:2820,2827`）都会清空它；写一次会在生成窗口里被清掉。
   - 第 1 层（`twins-arena`）：在 `InitializeForRunWithSeed` **之前**解析并钉
     （生成就在那条帧链里开始），随后每帧续钉到本端这一层就绪。
   - 第 2 层（`gorgun-arena`）：在**坐电梯之前**开始钉，钉到本端第 2 层就绪（各端各自生成各自的地牢）。
     下潜走既有原语 `GameplayDescend`（`tests/FourPlayerStutterScenario.cs:2296-2352`），
     多出来的那个 per-frame 回调就是"每帧续钉"（`GameplayDescend(player, Action)` 重载）。
2. **进哪一间**：走**产品自己的 boss 集合门**（`GetBossAssembly`，`src/EtgMultiplayerBossAssembly.cs:64-92`）：
   四端站到 `meeting` 附近 ⇒ 门开、四端按 `landing` 位被送进房（`:240-269`）⇒ 原生
   `RoomHandler.PlayerEnter` 触发开场 doer 与 boss 卡。这条流程就是加特林鸥档用的那条
   （`tests/FourPlayerBossScenario.cs:240-345`，已被跑批验证）。
3. **前置断言（"确实进了真实 boss 房"，任一不成立直接红）**：

| # | 断言（原文，夹具） | runner 侧同一条 |
|---|---|---|
| ⓪ | `the generated floor <N> really has a FLOOR_BOSS chamber (floor=… bossRooms=… scan:…)` | `ARENA-…`（`Assert-BossArenaEvidence`） |
| ① | `ARENA-ROOM the run really GENERATED the pinned boss chamber on floor <N> (pinned <房名>/<GUID> placed=[…], generated <房名>/<GUID>; if these differ the pin did not survive generation: …)` | `ARENA-ROOM-FAIL <端> fought in a boss chamber the fixture never pinned: pinned=… generated=… …… Scan: <floorProbe>`（runner :722-730） |
| ② | `ARENA-BOSS-GUID the generated boss chamber really places every requested boss prefab (N of M found in […])` | `ARENA-BOSS-GUID-FAIL <端>'s generated boss chamber places only N of the M requested boss prefab(s) … Resolve: <resolve>`（runner :731-737） |
| ③ | `ARENA-GATE the product's boss waiting gate is bound to the real chamber's native entrance (room=… guid=…)` + `ARENA-GATE the whole party is gathered at the real boss door (present=… required=… meeting=…)` | —（进场失败会在 ④/⑤ 处红） |
| ④ | `ARENA-INTRO the native intro of the real boss chamber reaches this end (room=… role=…)`、`ARENA-CARD the boss card of the real chamber appears on this end`、`ARENA-SHOW the native intro, the boss card and the boss health bar all ran for the real chamber (intro=1 card=1 bar=1)` | `ARENA-INTRO-FAIL <端> never saw the native intro/boss card/health bar of the real chamber (intro=… card=… bar=…)`（runner :739-742） |
| ⑤ | `ARENA-INSIDE this end really got boarded into the generated boss chamber exactly once (boardings=1 inRoom=1 currentRoom=… inputOverridden=…)` + `ARENA-BOSS a live boss of this chamber really stands inside it (actors=… isBoss=… guids=…)` | `ARENA-INSIDE-FAIL … (boardings=… inRoom=…)` / `ARENA-BOSS-FAIL … saw no live boss of the requested prefab inside the real chamber`（runner :743-746） |
| ⑥ | `BOSS-CASE-ARENA-ROOM …` / `BOSS-CASE-ARENA-HOLD … armedFrames=…`（每帧钉住的帧数） | `ARENA-PIN-FAIL <端> never wrote BossManager.PriorFloorSelectedBossRoom, so nothing pinned the chamber`（runner :744） |

产物 `bosscase-arena.tsv`（**四端各一份，`assert` 直接读它**）列：
`role slot case mode floorCounter pinnedTable pinnedRoom pinnedGuid pinnedPlaced actualRoom actualGuid mirrored
roomMatch placedGuidCount bossActors bossIsBoss introSeen cardSeen barSeen boardings inRoom armWrites
fightSeconds resolve floorProbe`。
`mirrored`：生成出来的房间可能是 `MirrorRoom` 的副本，而它**不拷 GUID/名字** ⇒ 夹具顺
`MirrorSource` 追到根再比身份（`FourPlayerBossCasesScenario.cs` 的 `BossCaseProtoRoot`）。

**同一套判据（用户要求：原有断言在真实场地档里同样成立）**

| 原来在召唤档里的 | 真实场地档里怎么成立 |
|---|---|
| `TWINS-COUNT-FAIL` / 权威必须每 guid 一具 | 同一条 runner 判据（同一支），读的还是 `bosscase-twins-colliders.tsv`：**arena 里那两具是游戏自己生成的**，不是 `JammedSpawnHost` 种的 |
| `TWINS-VISUAL-*`（逐节点渲染集 + `TWINS-PHANTOM` / `TWINS-VISUAL-GAP`） | 同一条判据。另**多**一张 `pose=live`（`bosscase-twins-visual-live.tsv`）：真打窗口里**没有被夹具摆过姿势**的原始渲染集，纯证据、不门禁 |
| `TWINS-CONTACT-STRUCTURE*`（`specRigidbody.OnCollision` 委派链） | 同一条判据，对象换成真实 boss 房里的那两具 |
| `TWINS-CONTACT-DAMAGE`（贴上去不得掉血/掉甲） | **加强**：新增按伤害类别归因的 `TWINS-CONTACT-ATTRIBUTION`（`DamageCategory.Collision` 才算法，`decompiled/AIActor.cs:1744`）与主机侧行为对照 `TWINS-CONTACT-ATTRIBUTION-CONTROL`（贴上去**必须**真的挨到碰撞伤害，否则非主机的 0 无意义）。`bosscase-twins-damage.tsv` 相应新增 `mode collisionEvents otherEvents collisionDamage otherDamage` 五列；`mode=arena` 且确有非碰撞伤害落下时，绝对 `hpDelta/armorDelta` 门禁会打印 `TWINS-CONTACT-ABSOLUTE-SKIP` 并只按归因判（避免真弹幕把契约判据搅浑） |
| `gorgun` 的 p50/p95/p99 + `>16.7/>33/>50ms` 计数 + 非主机 vs 主机对照 + 10s 墙钟窗口 | 同一条判据、同一份产物（`bosscase-frames.tsv` / `-windows.tsv`），战斗窗口仍是 25s；**真实场地档不人为扣血**（原来的十步 9% 只属于召唤档），死因是收尾那一次原生击杀 |
| 石眼阶段分段（`stone|storm` 那些行） | 同一份产物、同一套标签（`CurrentStoneGunTimer > 0`）。真实场地档**故意不用无敌帧**（**血条续命**，见 §2.7）：`decompiled/MeduziStoneEyesBehavior.cs:76-78` 明确跳过 `QueryInvulnerabilityFrame() \|\| !healthHaver.IsVulnerable` 的玩家，无敌帧会让石眼阶段**结构性地**永远不可能出现（召唤档实测 `stoneFrames=0` 正是这个原因）。判据本身仍是"只分段、不门禁"（§2.2 ④） |

**与召唤档的差别清单（别的都一样）**

1. 场地：真实生成的 boss 房（boss 门 + 集合门进场 + 开场 doer + boss 卡）↔ 人为种在 `Entrance` 的空房；
2. 第 2 层要**下潜**（`gorgun-arena` 独有，多一次换层与加载窗口）；
3. 真打窗口：真实场地档在结构探针之前先采一段**真打**（twins 12s / gorgun 25s）；
   twins 的帧时读数取自这一段（它本来就不门禁帧时），gorgun 的帧时门禁窗口就是这一段；
4. 结构/接触探针前把场地**静下来**（原生公开 API：boss 行为树 + 射击器停手、清在飞子弹），
   探针之后恢复——免得真弹幕把接触读数搅浑；
5. 存活手段：**直接改血条续命**（玩家仍可被攻击、护甲一律压到 0）而不是护甲/无敌帧（理由见上表石眼那一行与 §2.7）；
6. 产物：多一份 `bosscase-arena.tsv` 与（twins）一张 `bosscase-twins-visual-live.tsv`；
   `bosscase-twins-damage.tsv` 多五列；
7. 断言：多 §2.3 的 ⓪~⑥ 前置证据与 `TWINS-CONTACT-ATTRIBUTION(-CONTROL)`。

### 2.4 跨端帧时/记账门（第 12 轮补：`twins`/`twins-arena`/`gorgun`/`boss`/`altboss`）

补这层的理由：`bosscase-twins-frames.tsv`、`bosscase-twins-windows.tsv`、`bosscase-twins-series.tsv`、
`bosscase-series.tsv`、`boss-dpscap.tsv` 这五张表**以前只有写、没有任何 runner 脚本读**（全仓 `tests/*.ps1` 0 引用），
所以 twins 两档的帧时、gorgun 档的原序列、Boss 档的 DPS 上限/血量修正都只有"打印"没有"判分"。

| 门（runner 里的函数） | 判据 | 红/黄/记账 |
|---|---|---|
| `Assert-TwinsFramesContract`（twins 支，`run_four_player.ps1` 的 `Assert-BossArenaEvidence` 之前定义） | ① 四端各 36 行网格且恰有一行 `combat/any/any`；② 四端 `capMode` 逐字相等；③ `p95<=33ms`、`p99<=50ms`；④ `capMode=free` 时 `over33/frames<=2%`；⑤ combat 帧数 `>=600`（防空转）；⑥ **非主机对照**：`Δp95<=10ms`、`Δp99<=15ms`、`p95<=2×host`、`over33` 率差 `<=1%` | 红：`TWINS-FRAMES-{SHAPE,CAP,ABSOLUTE,VACUOUS,CONTRAST}-FAIL`、`TWINS-FRAMES-NOT-RUN`；黄：`TWINS-FRAMES-OUTLINE`（逐端 p95/p99/max 报告，`max` 是尖峰**不**判） |
| `Assert-TwinsWindowsContract` | ① 每端至少一个**非载入主导**窗口（`loadingFrames > frames/2` 即跳过）；② 四端窗口标签集合相等；③ 每个可用窗口 `fpsCombat>=30` | 红：`TWINS-WINDOWS-{NOT-RUN,SHAPE,FAIL,INCONCLUSIVE}`；黄：`TWINS-WINDOWS <端> usable=… worstFpsCombat=…` |
| `Assert-TwinsSeriesContract`（`-Prefix` 参数；twins 两档用默认，**gorgun 档复用** `-Prefix 'bosscase-'`） | ① `index` 恰好 `0..N-1`；② `行数 == frames(any/any/any).frames + loadingFrames`；③ `ΣdtMs` 与 `Σwindows.wallMs` 差 `<=0.5%`；④ 有 `phase=combat` 行 | 红：`TWINS-SERIES-{NOT-RUN,INDEX,CONSISTENCY,CLOCK,EMPTY}-FAIL`；黄：`TWINS-SERIES <端> file=… rows=… drift=…` |
| `Assert-BossDpsCap`（`boss` 支与 `altboss` 支都调用） | ① 四端 `levelCap` 与 `healthModifier` 逐字相等；② 权威 `bossCap == 2×levelCap` | 红：`BOSS-DPSCAP-{NOT-RUN,CONFIG}-FAIL`；**记账**：`BOSS-DPSCAP-CLIENT-INITIAL`（客户端 `bossCap=-1`：原生累加器只在权威跑）与 `BOSS-DPSCAP-CLIENT-UNEXPECTED`（客户端居然有值 —— 只报告，不判红） |
| `altboss` 支新增（并入既有 `ALT-BOSS` 门） | ① 四端 boss `key` 逐字相等（一次跑只点一把 Boss）；② `frames>=600`；③ 非主机对照 `Δp95<=10ms`、`p95<=2×host` | 红：`ALT-BOSS-{KEY,VACUOUS,CONTRAST}-FAIL`；黄：`ALT-BOSS-OUTLINE`（max 只报不判） |

**⚠️ 待裁定（本轮明确不转门，等 Main 裁定）**：以下 7 张表在**所有** runner 脚本里都还是"只写不读"，但它们各自的语义
需要**逐案跨端裁定**才能定门，所以本轮只列出、不擅自加门：
`gun-witness.tsv`、`mechanism-witness.tsv`（R1 单进程夹具的见证表，结论目前由夹具内 `Check` 判定）、
`coin-trace.tsv`（对应 P0-3 金币 claimId 冲突反例，Main 另批裁定）、`seat-state.tsv`（座位状态，Main 另批裁定）、
`movement-reset-proof.tsv`、`meta-position.tsv`、`stutter-workload.tsv`。

**为什么不是 flake 源**（每条门的论证）：
- `capMode`/窗口标签/行数/索引/`frames` 是夹具写下的**标签与计数**，四端相等是精确判定，与采样时机无关；
- 绝对门只在帧率上限**没有在压**（`capMode=free`）时生效（与既有 gorgun 门同规则），上限真在压时自动让位给对照门；
- 对照阈值来自本仓库归档基线（健康战斗下 B/C 结构性 `+6.2~8.3ms`），硬门 10ms 留 1.7ms 余量，十次归档跑都没撞上；
- `ΣdtMs` vs `ΣwallMs` 是**同一份帧表的两种求和**，实测 0.000%（`20260920-232705-646`、`20260920-232828-615` 四端全部 0.000%），0.5% 只是打印舍入余量；
- `boss-dpscap` 的相等项是会话级配置值（确定性），客户端的 `-1` 有 decompiled 依据所以**只记账**。

**可重跑的离线自检**：`tests/test_bosscase_gates.ps1`（从 runner 里按 marker 抽出这四个函数喂合成产物，
25 例：5 例健康/放行 + 20 例各自被对应门拦下）。非主机对照的每一档都有一例（`frames-contrast`、`frames-absolute-*`、
`frames-cap-mode-split`、`frames-vacuous`、`windows-fps`、`windows-inconclusive`、`series-*`、`dpscap-*`）。


### 2.5 第 12 轮追加：`altboss-stutter.tsv` 的落盘契约、P4-3 口径对齐、以及"某端掉线"的归因标准

#### (a) `altboss-stutter.tsv`（R3 硬要求：altboss 矩阵也要把帧时表落盘）

| 项 | 内容 |
|---|---|
| 逐端表（夹具写） | `<run>/<端>/altboss-stutter.tsv`，表头 `role slot key frames avgMs p50Ms p95Ms p99Ms maxMs over33 died`；**在等待"Boss 死亡"之前就先写一份**，死亡判定后再覆盖写一次（`died` 反映最终状态） |
| 合并表（runner 写） | `<run>/altboss-stutter.tsv`，表头 `role slot key frames avgMs p50Ms p95Ms p99Ms maxMs over33 died dP95VsHostMs p95VsHostRatio`（主机行两格对照列留空；红跑也写） |
| 唯一 owner | `tests/summarize_altboss_stutter.ps1`（runner 的 altboss 支调用它；缺表 ⇒ 具名 `ALT-BOSS-STUTTER-NOT-RUN role=<端>`，**不再**报成"Boss 没在四端都死"这种误导症状） |
| 判红 | `ALT-BOSS-STUTTER-{NOT-RUN,KEY-FAIL,VACUOUS,P95-FAIL,DEATH-FAIL,CONTRAST-FAIL}` |
| 只报不判 | `ALT-BOSS-STUTTER-OUTLINE`（max 是尖峰不是速率）+ 一行记账写入 `gate-accounting.tsv` |
| 离线反例 | `tests/test_altboss_stutter_summary.ps1`（8 例：健康/缺端/key 不一致/p95=60/对照 +15ms/帧数 120/`died=0`/只有 max 极端）⇒ `ALTBOSS_STUTTER_TEST 8 cases OK, 0 mismatched` |

**为什么以前会缺**：夹具原来把写表放在 `WaitFor("the alternate boss dies on every end", 30s)` **之后** ⇒
某端会话掉了、这句等待超时 ⇒ 该端的表根本不存在；runner 读不到行就只剩一句"Boss 没在四端都死"。

#### (b) P4-3 的读法：客户端 `bossCap=-1` 记账，权威端严格 ×2（两侧口径必须一致）

之前**同一语义在两处判法不同**：runner 的 `Assert-BossDpsCap` 把客户端 `-1` 记为
`BOSS-DPSCAP-CLIENT-INITIAL`（记账，理由是"原生 3 秒滑动 DPS 累加器只在权威上跑"），
而夹具自己的 `CheckProduct` 对**每一端**都要求 `bossCap == 2×levelCap` ⇒ 客户端必然报
`PRODUCT-FAIL P4-3 … (level 30 boss -1)`。第 12 轮统一为**权威端严格、客户端记账**：

* 权威端（`role == "A"`）：`bossCap == 2 × levelCap`，否则红（`PRODUCT-FAIL P4-3 …, authority`）；
* 客户端：`-1` ⇒ 打印 `ALT-BOSS-MULT-CLIENT-GAP … (native accumulator is authority-only; recorded, NOT gated)`，
  读数仍在 `altboss-multipliers.tsv` 与 `BOSS-DPSCAP-CLIENT-*` 行里，**不判红**；
* 客户端若报出 **非 `-1`** 的值，则仍要求 ×2（新行为不能无声放过）。
  四端 `levelCap`/`healthModifier` 的逐字相等与"权威 ×2"两条硬门照旧由 runner 判。

#### (c) "某端自己掉了"（`connections=0 remotes=0 ghosts=0`）的判定标准（不许一句 flake 了事）

观察到的形状：四端角色级 `14/14 failures=0`，但档位红；某端在 `WaitFor` 里超时，那一刻它自己
`connections=0/remotes=0/ghosts=0`，而 `process-monitor.csv` 显示四进程**全程 notResponding=0**、
CPU/工作集正常 ⇒ 不是进程挂死。

第 12 轮起 runner 在该端判失败时**强制打印证据**：`FOUR-PLAYER-SESSION-EVIDENCE role=<端> lines=N file=player.log`
+ 该端 `player.log` 的末 12 行（`EVIDENCE` 前缀）。据此按顺序判定：

1. **product**：该端（或主机）的产品日志里点出网络层原因（握手/超时/版本不符/踢出），**或**该端仍被其余端
   当作在场而它自己已无 peer ⇒ 会话状态机问题；
2. **夹具/工具**：该端**从未发出过连接尝试**（日志里没有 `UDP_READY`/连接行）、启动参数/端口与计划不符
   ⇒ runner/夹具缺陷（本轮该端是宿主端 A 之外的客户端时，端口与角色绑定见 §2 的启动门）；
3. **机器级偶发**：以上都没有、且其它端正常 ⇒ 允许重跑一次，但必须比对**同一批计数器**（`connections/remotes/ghosts`、
   `gate-accounting.tsv`）确认是否复现；复现即按 1 处理。**"看它掉线就当 flake" 不是合法结论**。

### 2.5(d) 平台期判据（第 12 轮接线：`Assert-BossCasePlateau`）

毒液"平台期"是 gorgun/twins 的 **arena 档**特有的第四件读数（夹具 `BossCasePlateau`，
`tests/FourPlayerBossCasesScenario.cs:2205-2249`：boss 死后静置 **>=15s**，`marker` = `sample1`(+3s)/
`sample2`(+8s)/`end`，每行一个产品组装好的毒液 digest）⇒ `<run>/<端>/bosscase-<case>-plateau.tsv`。

| 步 | 判据（与 C# 权威实现 `R4GoopContractTests.GoopPlateauVerdictFor` 逐条对应） | 判定 |
|---|---|---|
| ① | **平台期** = 主机自身末尾连续 >=3 条 `(n,h,rn,rh)` 完全一致 | 不足 ⇒ **黄** `BOSSCASE-PLATEAU-INCONCLUSIVE`（既不许绿也不许红） |
| ② | 占用格集合（`raw` = `rn/rh`）逐字相等 | 不等 ⇒ **红** `BOSSCASE-PLATEAU-RED case=… host=A peer=<端> detail=plateauRun=… hostRaw=… peerRaw=… hostFiltered=… peerFiltered=…`（真内容缺失/多余） |
| ③ | `raw` 相等而 fade 过滤段（`n/h`）不等 | ⇒ **黄** `BOSSCASE-PLATEAU-YELLOW`（同批格不同 fade 相位）+ 记账行 |
| ④ | 两段都相等 | ⇒ `BOSSCASE-PLATEAU-PASS case=… peer=<端>` |
| — | 缺表 / digest = `nomethod` / `err:` / 无法解析 | ⇒ **黄** `BOSSCASE-PLATEAU-NOT-RUN` / `…-NOMETHOD`（**绝不判绿**）+ 记账行 |

* 只在 **arena 档**（`twins-arena`/`gorgun-arena`）判：夹具仅有的两个调用点就是 `:1023`/`:1464`，
  非 arena 档没有这张表（缺表在判据里是具名 NOT-RUN，不是静默通过）。
* **两处实现必须同义**：C# 是语义权威（反例 `R13-P01a…e` 在 `test_r4_contracts.ps1` 里跑，`R4_CONTRACT_FAILURES 0`），
  runner 里的 `Assert-BossCasePlateau` 是**运行路径上的镜像**；`tests/test_bosscase_gates.ps1` 的平台期用例
  **逐字复用** C# 用例的三份 digest 样例（`plateau`/`fadeShifted`/`rawDifferent`），所以一侧改语义、另一侧必红。
* **离线反例**：`tests/test_bosscase_gates.ps1` 现 **36 例**（平台期 11 例：pass / raw 不等 ⇒ 红 / fade 相位 ⇒ 黄且不红 /
  末尾连续只有 2 条 ⇒ INCONCLUSIVE（两种形状）/ 缺表 ⇒ NOT-RUN / `nomethod`/`err:` ⇒ 不红 / 记账行落盘）。
* **下一轮抓什么行**：`BOSSCASE-PLATEAU-{PASS,RED,YELLOW,INCONCLUSIVE,NOT-RUN,NOMETHOD}` 与
  `<run>/gate-accounting.tsv` 里的 `bosscase-plateau.tsv` 行；红时的 `detail=` 里 `hostRaw/peerRaw` 直接给出差异。

## 2.6 跨端"环境物件外观"判据（第 12 轮接入：`env-vis`）

产品的三条外观判据是**日志行**（`LogBoth`，落在每端 `player.log`），不在 `*-observations.tsv` 里 —— 所以
`run_r1_dungeon.ps1` 的 `$crossEndKeys`（它比对的是观测 tsv 的 `kind`）**抓不到它们**；单独接一条跨端门
`tests/env_vis_cross_end.ps1`（`run_r1_dungeon.ps1` 调用；缺脚本 ⇒ `ENV-VIS-CROSS-END-FAIL` 且 R1 以 exit 1 收尾）。

| kind | 行（产品 `LogBoth`） | 硬判（四端逐字相等） | 只报不判（记账） | 逐端身份列（绝不比对） |
|---|---|---|---|---|
| `env-vis cart` | `src/EtgMultiplayerMineCart.cs:1049`（每车 <=1 行/2s） | `key` `riders` `driver` `vis` `spriteH` `childH` `childPerp` `clip` | `fps` `step` `restate` `mirror` `cargo` `lkey` `rkey` `rcalls` `bhist` `bail` | `tag` `local` `role` `occ` |
| `env-vis turret` | `src/EtgMultiplayerProjectiles.cs:346`（每炮塔 <=1 行/2s） | `name` `active` `aim` `aimSlot` | `at` `wrote` `writes` `fires` `suppress` `replica` | `tag` |
| `env-vis trap` | `src/EtgMultiplayerProjectiles.cs:324`（每端 <=1 行/2s；**不逐字比对**） | **无**（跨端不成立逐字；改判**关系式**，见下） | `role` `hostShots` `suppress` `replicaTotal` `skip` `replicas` `index` `scans` `misses` `authority` | `tag` |

**`env-vis trap` 的两条关系式判红（第 12 轮第二批定 ①③；②在 2026-09-22 换成跨端缺口判据）+ 三条记账口径**：

| # | 判据 | 判定 |
|---|---|---|
| ① | 任一 2s 窗口 `misses>0` **且** `suppress>0` ⇒ "只销毁不重放"的洞 | **红** `ENV-VIS-TRAP-FAIL reason=suppress-without-replay role=… window=… suppress=… misses=…` |
| ② | **跨端缺口**：本端最终 `replicaTotal`（主机那一份物化成功的累计数）< 主机 `hostShots`（参考值取主机**倒数第二行**，约 2s 之前那一拍，用来吃掉四端各自 ~2s 的打印节拍差） | **红** `… reason=replica-shortfall role=… clientReplicaTotal=… hostShots=… hostRefLine=…` |
| ③ | 同端 `authority=1` 连续 **>=3 行**而期间 `replicaTotal` 零增长（炮塔空转） | **红** `… reason=turret-idle role=… authority-run=… replicaTotal=…` |
| — | `skip>0` 单独出现 ⇒ 设计内的逐发 fail-open | **绿 + 记账** `ENV-VIS-ACCOUNTED kind=trap field=skip` |
| — | `skip>0` 且 `misses>0`（但不满足 ①） | **记账** `ENV-VIS-TRAP-ACCOUNTED reason=skip-with-misses`（不判红） |
| — | 本端 `suppress > replicaTotal`（本端那门炮比主机多开了几发） | **记账** `ENV-VIS-TRAP-ACCOUNTED reason=surplus-suppression`（不判红） |
| — | `hostShots=0` 且客户端 `suppress=0`（主机不在那间房） | 声明缺口 `ENV-VIS-GAP kind=trap`（记账，**不得**当通过） |

> **② 为什么换掉**（2026-09-22，`run=r1-20260922-020404-308` 取证）：旧 ② 是"同端相邻两行 `Δsuppress > ΔreplicaTotal` ⇒ 红"，
> 它把 `suppress`（**本端自己那门炮**开火的次数）与 `replicaTotal`（**主机**开火并物化到本端的次数）当成 1:1。
> 实测 `hostShots=3`、三客户端各 `suppress=4 / replicaTotal=3`（`misses=0`、`skip=0`）⇒ 旧 ② 判红，但四端可见弹数
> **一致**（主机 3 发全部落地），多出来的 1 次抑制是本端炮塔自己多开了一发（炮塔相位未同步，见下面缺口③）。
> ⇒ 旧 ② 是**代理指标**（会假红），新 ② 直接判"主机开火的弹有没有在本端落地"这个真正的洞。
> **判据不放松**：`misses>0 且 suppress>0`（①）、空转（③）、跨端缺口（②）都还在；`-RequireKinds` 也还在（见下）。

* trap 行**没有** `tSeconds` ⇒ 判定用该端 `player.log` 内的**出现顺序**当时间序（一行≈一个 2s 窗口），
  脚本头部与 `ENV-VIS-NOT-GATED kind=trap` 行里都写明了这一点；cart/turret 仍按二级键取**最后一行**。
* 炮塔行（`src/EtgMultiplayerProjectiles.cs:388`）：`replica=` 改名 `replicaTotal=`、新增 `skip=`，两列仍**只记账**；
  炮塔的逐字相等集合不变（`name`/`active`/`aim`/`aimSlot`）。

* **值层期望（同样判红，非仅四端一致）**：`vis ∈ {occupied,empty}`；`vis=occupied` ⇒ `childPerp=1` 且
  `childH=-2.500`；`spriteH ∈ {-0.600,-1.250}`（有人）/ `-1.000`（空车）；`childH ∈ {-2.500,0.125}`；
  `clip ∈ {none, minecart_roll_H_A, minecart_roll_V_A, minecart_idle_horizontal_A, minecart_idle_vertical_A}` 或
  8 个逐字取自 `decompiled/MineCartController.cs:686-723` 的 `minecart_turn_*`（**显式集合，不用 `*turn*` 通配**）；`aimSlot=0`。
  **注**：这套期望描述的是"外观复述生效后"的值（`src/EtgMultiplayerMineCart.cs:880-900`：有人时车体
  `-1.25`/`-0.6`、货物子精灵 `IsPerpendicular=true`+`-2.5`）；原生空车分支是 `-1` / `false` / `0.125`
  （`:840-846`）。2026-09-22 复核：历史 cart 跑（`20260921-031034-913`，早于复述修复）四端**逐字一致**、只是取值与期望不符。
  **2026-09-22 接上活体触发并收口**：`tests/run_four_player.ps1` 的 `cart` 分支现在**真的**调用本门
  （`-RequireKinds cart`，输出落盘 `<run>/env-vis-cross-end.log`）；第一次触发就判红，5 轮只读诊断（`lkey/rkey/rcalls/dcalls/settled/en/act/frame/lf/bhist/bail`）
  把原因查清：**过渡拍** —— 打印在 `Update`、复述在 `LateUpdate`（实测 `lf = frame-1`），乘员刚到的那一拍读到的是复述**之前**的值，
  而夹具收尾后整跑就结束了 ⇒ 每辆车只有那一拍可判。修复三处（夹具收尾保持 4.5s、门的 `en`/`settled` 优先链、`clip` 允许集逐个列名）
  后判绿：`run=20260922-034712-310` ⇒ `ENV-VIS-AGREE kind=cart lines=64 keys=5 ends=4` + `ENV-VIS-CROSS-END-OK … lines=64 ends=4`。
  详见台账 §2 的 `W-6`（**产品侧无缺口**）。
* **某一 kind 一行都没有**（2026-09-22 新增，取代原来的"一律判红"）：**四端都没有** ⇒ 这一跑没走到这种物件，
  打印 `ENV-VIS-GAP kind=… reading=no-line-on-any-end` + 记账（**不是通过**），不判红；要让它必须出现就传
  `-RequireKinds <kind,...>`（那时四端缺行照旧逐端 `ENV-VIS-NOT-RUN` 判红）。
  **只有部分端缺行**（别的端有）⇒ 仍然逐端判红（那是跨端分歧）。判据本身没放宽：`run_r1_dungeon.ps1`
  的 case set（catalog 里**零个** cart 用例）走的是声明缺口路径，而 trap/turret 在 T10 房里真的会出现
  ⇒ 它们的缺行照旧是红。
* **多行取法**：按二级键先做**优先链**（cart 用 `key`、turret 用 `name`）：
  `en=1`（该车对象组件还在跑 —— 停用的车 `LateUpdate` 根本不跑，读数是冻住的历史值，不许判分歧）
  → `settled=1`（该 key 的乘员集合稳定 >=0.5s —— 乘员刚到那一拍读到的是复述**之前**的值，是过渡拍），
  逐级优先；**都没有才退回全部行**（老日志没有这些列 ⇒ 行为不变）。然后在留下的行里取**众数行**
  （同一行文本出现次数最多者胜，平票取最后出现的那行），再比对二级键集合与硬字段。
  2026-09-22 起 cart/turret 都走这套（离线反例 `c21` 末拍过渡拍 ⇒ 绿、`c22` 持续分歧 ⇒ 红、
  `c23` 稳定行胜众数、`c24` 稳定行分歧仍红、`c25` 停用车的行不判）；trap 不适用（它走关系式，见上）。
* **忽略**：`[env-vis] `（无 kind 的汇总行）与两条事件行（`Trap turret shot suppressed/authored by the host`）。
* **已知缺口（照实声明，不假装覆盖）**：① `env-vis cart` 只在**有乘客**时打印 ⇒ 不上车就一条判据都没有
  （"无判据"不是绿）；② `env-vis turret` 只覆盖 `CartTurretController`（矿车炮塔），固定方向的
  `SimpleTurretController` **未覆盖**；③ **炮塔相位（激活时刻）本轮未做**：主机不在那间房时是 fail-open
  （读数特征：主机 `hostShots=0` 且客户端 `suppress=0`），脚本会打印 `ENV-VIS-GAP` 记账，**不得**当通过；
  ④ 矿车 `fps` 只报不判（±25%）；⑤ 可破坏柱（kind=7）本轮无实现 ⇒ 不存在 `env-vis col` 判据；
  ⑥ 矿车外观（kind=cart）在 R1 case set 下**只能声明缺口**（R1 catalog 里没有 cart 用例）；活体覆盖走
  `-Scenario cart`（runner 真的调用本门并传 `-RequireKinds cart`，输出落盘 `<run>/env-vis-cross-end.log`），
  2026-09-22 起**判绿**（`W-6` 收口，见台账 §2）。
* **离线反例**：`tests/test_env_vis_cross_end.ps1` 现 **27 例**（12 红 / 6 记账 / 9 绿）——四端一致 ⇒ 绿；硬字段不一致 ⇒ 红且
  （2026-09-22 新增五例：`c21` 末拍过渡拍 ⇒ 绿、`c22` 持续分歧 ⇒ 红、`c23` 稳定行胜众数、`c24` 稳定行分歧仍红、
  `c25` 停用车的行不判、`c26` 停车动画在允许集内、`c27` 允许集外名字判红）
  点名字段；只差记账字段 ⇒ 绿 + `gate-accounting.tsv` 落行；某端缺行 ⇒ `ENV-VIS-NOT-RUN`；`tag` 不同 ⇒ 仍绿；
  trap 关系式：①`misses>0 且 suppress>0` ⇒ 红、②`replica-shortfall` ⇒ 红、②的"末拍时序差" ⇒ 绿、
  ③`authority=1` 连 3 窗且 `replicaTotal` 扁平 ⇒ 红、`suppress>replicaTotal` ⇒ 记账不红、
  `skip>0` 单独 ⇒ 绿、`skip>0 且 misses>0` ⇒ 记账不红；kind 缺行：`-RequireKinds cart` 下四端缺行 ⇒ 红、
  四端都没有且未要求 ⇒ 声明缺口 + 记账不红。
  作者另用合成 `player.log` 做端到端探针：C 端 `misses=1 suppress=5` ⇒ `ENV-VIS-TRAP-FAIL reason=suppress-without-replay`
  + `ENV-VIS-CROSS-END-FAIL`（exit 1）。

## 2.7 第 13 轮：夹具**不再用护甲/护盾保命**，改直接改血条（+ 全程无清屏断言）

**原生证据链（为什么护甲保命必须删）**：
1. `decompiled/HealthHaver.cs:689-696`：命中时若 `Armor > 0` ⇒ `Armor -= 1f` 并调 `m_player.OnLostArmor()`；
2. `decompiled/PlayerController.cs:4241-4243`：`OnLostArmor()` **无条件** `ForceBlank()`；
3. `decompiled/PlayerController.cs:5445`：`ForceBlank(overrideRadius = 25f, …)` ⇒
   `DestroyBulletsInRange(..., destroysEnemyBullets: true, ...)`（半径 25 ≈ 整个房间）⇒ **场上敌弹被一次性抹掉**；
4. `src/EtgMultiplayerBlanks.cs:370-388`：产品把 `ForceBlank` 打了 Harmony postfix ⇒ **每一次护甲命中还会
   额外广播一次真 blank**。
⇒ 护甲保命会同时污染两件正在测的东西：**帧时分布**（同屏弹幕量被清零）与**弹幕可见性判据**
（分不清"产品没同步"与"被清屏清了"）。用户原话："能否直接修改角色血条来测试，不要使用护盾。"

**改法（只改 `tests/`）**：
| 位置 | 原来 | 现在 |
|---|---|---|
| `FourPlayerBossCasesScenario.cs::BossCaseArenaKeepAlive` | `Armor` < 30 ⇒ 补到 60 | `Armor` 一律压到 0；血量 < `满血 × 0.5` ⇒ `ForceSetCurrentHealth(max)`（常量 `BossCaseArenaHealthRefillFraction`） |
| `FourPlayerBossCasesScenario.cs::BossCaseContactHold` | 探针期间护甲保留 | 探针开始 `Armor = 0`（结束原样还回去）；血量 ≤ 0.5 才回一次满（`hpRefills=` 逐端记账） |
| `FourPlayerStutterScenario.cs`（`StutterMaxArmor = 900f`） | 掉甲就补 900 | 护甲压 0；血量 < `满血 × 0.5` ⇒ 回满（`StutterHealthRefillFraction`） |
| `FourPlayerExplorationScenario.cs:283` | `Armor = 20f` 当有限护盾 | `Armor = 0f` + 血量回满（原生公开 API） |

**断言（能红，全在真实场地档）**：
- `ARENA-CLEAR-PROBE-INVALID: …`（夹具侧）：清屏探测器在**夹具自己那次 sweep**（≥16 发 → 0）上必须响；
  够多却没归 0 ⇒ 红（否则 `clearEvents=0` 是假绿）。
- `twins-arena|gorgun-arena: no armour-mediated blank may wipe the field during the real fight`：
  真打窗口里"上一帧 ≥16 发、这一帧归 0"的次数必须为 0。
  窗口**只包住真打段**：boss 死亡时原生自己会清一次场（`decompiled/GameUIRoot.cs:2709-2712`
  `TriggerBossKillCam → DestroyAllEnemyProjectiles`），那一次合法、不计。
- `twins-arena|gorgun-arena: every end must stay alive on health refills alone, with armour pinned to 0`：
  四端都必须在"只改血条"下活着。
- 证据行：`BOSS-CASE-ARENA-CLEAR case=… role=… clearEvents=… probeFired=… maxProj=… alive=…/… armorSum=… hpMin=… seconds=… clearFloor=…`。

**第 16 轮补：保命必须覆盖"整案"，不只是战斗窗口**（round-16 `20260921-030432-124`：B 端 `alive 0/1 hpMin=0`、
`maxProj=477`，而 death 等待本就是 30s 级窗口）。现在真实场地档在进场时 `StartCoroutine(BossCaseArenaKeepAliveLoop())`，
**每帧**保命直到用例结束（`bossCaseArenaKeepAliveStop`），并额外覆盖 death 等待的逐帧回调与静态平台期循环。
另新增两条**测量有效性**证据/口径：
- `GORGUN-DEATH-STATE role=… stage=<before-kill|after-kill|death-wait-end|case-end> chosen=… chosenDead=… playerHp=… playerDead=… actors=[… hp/max vulnerable/prevent/isBoss/gone …]`
  —— `BossIsDead` 对 null/无 `healthHaver` 都算 dead ⇒ **死等超时必是"actor 在场且 hp>0"**，
  于是"产品没死"与"探针挑错了 actor"只能靠这行区分（同一 guid 的**全部** actor 都列出来）。
- `ARENA-CLEAR-INCONCLUSIVE case=… alive=…/… hpMin=… clearEvents=…`：本端玩家已死时，
  "清屏"与"存活"两条都**测不准**（死亡/复活流程自身会清场）⇒ 按**测量无效**记账、**不判产品红**。

**必须保留护甲的地方（不当护盾，而是判据本身）**：`FourPlayerVitalsScenario.cs`（护甲阶段就是被测对象）、
`ProjectileRuntimeTests.cs`（判"命中扣 1 点护甲"）、`FourPlayerEquipmentChecks.cs`（被动道具的护甲奖励）、
`LifecycleRuntimeTests.cs` / `CombatRuntimeTests.cs` / `DebugRuntimeTests.cs`（"护甲或血量"的原生扣减语义）、
`BossRuntimeTests.cs`（护甲回填恢复现场）。这些**一处都不动**：护甲在那里是**读数**，不是保命手段。

## 2.8 第 13 轮：boss 死后的**静态平台期**与 goop digest 四端比对

**夹具侧（`FourPlayerBossCasesScenario.cs::BossCasePlateau`）**：boss 死后**不再攻击、不再铺毒**，
静置 **≥15s**（`BossCasePlateauSeconds`，取 15s 而不是 10s 的原因见下），在 **+3s / +8s** 各采一次 digest，
窗口两端各写一条独立标记：`BOSS-CASE-PLATEAU begin|end case=… role=… hold=… digest=…`，
采样行 `BOSS-CASE-PLATEAU sample=N …`。产物：每端一份 **`bosscase-<case>-plateau.tsv`**
（列：`role slot case marker tSeconds digest`，`marker` = `sample1` / `sample2` / `end`）。
- `gorgun-arena`：插在 `gorgun-dead` 栅栏之后（gorgun 档主机会先 `ApplyDamage(1e6, Unstoppable)` 清场）。
- `twins-arena`：**新增**"主机对两具各 `ApplyDamage(1e6, Unstoppable)` → 四端 `BossIsDead` →
  `JammedBarrier("twins-dead")` → 静置采样"，位置在**现有全部探针与产物之后**（既有读数时序一行不动）。
- 为什么 ≥15s：主机自己的 diag 行间隔默认 **5s**（`src/EtgMultiplayerMod.cs:735-737` `Debug.LogInterval`），
  10s 窗口只落得下 2~3 条 ⇒ "主机 `cells=` 连续 ≥3 条不变"会临界不可判（第 12 轮"主机高原只有 2 个取样"的根因）。
- 采样取的是产品**同一处**组装：`src/EtgMultiplayerGoopNativeAdapter.cs:612 DescribeGoopCellDigest()`
  （反射入口写在夹具里；取不到会写成 `nomethod`/`noinstance`/`err:<Type>`，**不会静默变绿**），四端同源。

**判定四步（判据的可执行定义在 `tests/R4GoopContractTests.cs::GoopPlateauVerdictFor`）**：
1. **静态平台期** = **主机自己**那份序列里 `n,h,rn,rh`（过滤格数/过滤 hash/全部格数/全部 hash）**连续 ≥3 条不变**；
2. 平台期上四端逐字比 **`raw` 段 `<rn>/<rh>`** ⇒ **不等 = 红**（真内容缺失/多余）；
3. `raw` 相等而 **`<n>/<h>`** 不等 ⇒ **黄**（同批格不同 fade 相位，reported NOT gated）；两段都不等 ⇒ 红；
4. 每定义段的 `L/F/R/U` 与四元组一并抄回（归因 + 核 `lifespan+fadePeriod` 上界）。
digest 现文本（源码里是拼接，**不存在** `raw<`/`rh=` 这类字面量）：
`<过滤格数>/<过滤hash8>[raw<全部格数>/<全部hash8> m<管理者数> <定义名>=<过滤格>/<h>/<全部格>/<rh>|L…/F…/R…/U…,…]`；
特例 `-`（unsupported）、`err:<Type>`。
**离线反例（已跑过，43 例 0 失败）**：`R13-P01a`（`raw` 不等 ⇒ 红，旧口径因过滤段相同而判"同步"）、
`R13-P01b`（`raw` 等而过滤段不等 ⇒ 黄，旧口径会误判成红）、`R13-P01c`（两段都等 ⇒ 绿，证明不误报）、
`R13-P01d`（**只有 2 条取样 ⇒ 无法评估**，既不许当绿也不许当红）、`R13-P01e`（digest 解析 + `-`/`err:` 特例）。
运行方式：`csc -langversion:5 -target:exe` 编 `test_r4_contracts.ps1` 的那份源表（含 `R4ContractMain.cs`），
直接跑 `R4Contracts.exe <输出目录>` ⇒ `R4_CONTRACT_FAILURES 0 cases=43`。

## 2.9 第 13 轮：权威端"战斗姿武器=0"的根因与夹具修法（**读门禁红之前先看这一节**）

**现象**（`runId=20260921-015931-657`，`twins` 档）：`bosscase-twins-pose.tsv` 里 **A `combatWeapons=0`**、
B/C/D `combatWeapons=8`，而 `hiddenWeapons` 四端 0、`combatSilhouette` 四端 2；
runner 报 `TWINS-PHANTOM pose=combat B key=50 node=/GunAttachPoint/Bro Revolver Green kind=weapon:
authority rendered=0, B rendered=1`，`TWINS-VISUAL-GAP` 0 命中。**方向与用户报的相反**（用户报的是非主机多东西）。

**根因（夹具侧，产品无从镜像）**：`AIShooter` 的"隐藏枪/手"是两张 `OverridableBool`
（`decompiled/AIShooter.cs:79/81`，`new OverridableBool(defaultValue: false)`），语义是**翻转**：
`Value = overrides.Count <= 0 ? BaseValue : !BaseValue`（`decompiled/OverridableBool.cs:17`）；
而 `ToggleGunRenderers(value, reason)` 在 `reason` 非空时走 `SetOverride(reason, !value)`，
值等于 `BaseValue` 时**只等价于 `RemoveOverride(reason)`**（`:85-97`）⇒ **非空 reason 的"显示"请求盖不过别人的 override**。
双子身上正有一份不会被清掉的 `"BulletBrosIntroDoer"`：它由 `BulletBrosIntroDoer.Update()` 一次性登记
（`decompiled/BulletBrosIntroDoer.cs:41-48`，藏枪/手、藏影子），而夹具是 `AIActor.Spawn` 种出来的、
**没有开场序列** ⇒ 没人调 `EndIntro()`/`OnBossCard()` 去释放（`:97-98`/`:109-119`）⇒ 权威端的枪一直关着。
`AIActor.ToggleRenderers(true)` 确实把子 renderer 开了一瞬，但**每帧重新应用覆盖表**的 AI 又把它翻回去
（`AIShooter.UpdateGunRenderers()`，`:372-379`）—— 这就是"A 的枪行 `rendered=0` 而 `spriteEnabled=1`"的形状。

**夹具修法（`BossCaseApplyPose`）**：摆姿必须**绝对** ——
① 先 `ClearOverrides()` 清掉两张表（反射私有字段 `m_hideGunRenderers`/`m_hideHandRenderers`，
`OverridableBool.ClearOverrides` 是公开方法）；② 再用**空 reason 的原生重载**设基准位
`ToggleGunAndHandRenderers(visible, "")`（`BaseValue = !value`，`value=true` 时还会 `ClearOverrides()`；
`decompiled/AIShooter.cs:355-370`）——空 reason 正是原生给"绝对姿势"用的入口。
日志新增 `overrides=[<key>: gun[base=… value=… overrides=…] hand[…] -> …]`，**直接点名是谁按着枪**。

**两条夹具侧断言（本次新增，双向防"再次反向"）**：
- `TWINS-POSE-AUTHORITY: the staged poses must really change the authority's own weapon renderers (combatWeapons=… hiddenWeapons=… overrides=[…])`
  ⇒ 权威端自己必须先摆出有效姿。**这条红 = 夹具/权威侧事故，不是产品缺口**（round-13 的形态）。
- `TWINS-POSE-SILHOUETTE: … (combatSilhouette=… hiddenSilhouette=…)` ⇒ 期望 **2 / 0**：
  两具各一块 `/shadow` = 2，那具 `shadowDummy` 在战斗姿**必须关**（`decompiled/BulletBrosIntroDoer.cs:125`）
  ⇒ **不是 3**（round-11 的 3 是当时夹具连 dummy 一起点亮了）。
- 跨端"同一批节点 rendered 必须一致"仍由 runner **逐节点双向**判：`TWINS-PHANTOM`（只非主机渲染 = 用户报的那类）
  与 `TWINS-VISUAL-GAP`（只有权威渲染）。**谁红谁负责**：`TWINS-POSE-AUTHORITY`/`TWINS-POSE-SILHOUETTE` 红 ⇒ 夹具；
  两条都绿而 PHANTOM/GAP 红 ⇒ 产品侧（复现体没跟着权威的可见位置）。

## 3. 跑后看什么（产物清单）

run 目录：`multiplayer_mod/build/four-player/<yyyyMMdd-HHmmss-fff>/<A|B|C|D>/`

**`twins`（诊断档）/ `twins-arena`（真实场地档，产物同名 + 两份额外的）：**

| 文件 | 看什么 |
|---|---|
| `bosscase-twins-visual-combat.tsv`、`bosscase-twins-visual-hidden.tsv` | `role slot pose key guid node kind rendered spriteEnabled activeInHierarchy`；**权限外的对象**＝某端有而主机没有的 `(key,node)`，或 `rendered` 不一致。用户那 6 个物件就在 `kind=weapon` 的行里，`node` 会直接写出路径 |
| `bosscase-twins-visual-live.tsv`（**只有真实场地档**） | `pose=live`：真打窗口里**没有被夹具摆过姿势**的原始渲染集。纯证据、不门禁——它就是用户看到的那一帧 |
| `bosscase-twins-colliders.tsv` | `onCollisionAIActorSubscribers`（非主机必须 0、主机必须 ≥1）、`collideWithOthers`、`collisionDamage`、`enabledColliders`、`healthMax` |
| `bosscase-<case>-plateau.tsv`（**第 13 轮新增**，`case` = `twins-arena`/`gorgun-arena`） | boss 死后静态平台期的两次取样 + 收尾共 3 行，`digest` 是产品 `cells=` 段**原文**；切片按夹具自己的 `BOSS-CASE-PLATEAU begin/end` 标记，判定见 §2.8 |
| `bosscase-twins-colliders-after.tsv`（**第 14 轮新增**） | 接触探针之后的**第二次**结构采样（列与 `bosscase-twins-colliders.tsv` 相同），与第一次按 `key` 配对判（见 ③-b） |
| `bosscase-twins-damage.tsv` | `touchingFrames`（必须 > 0，否则测量无效）、`hpDelta`/`armorDelta`、`mode`（`summon`/`arena`）、以及**归因六列** `collisionEvents otherEvents collisionDamage otherDamage categoryDetail`（`collisionEvents` 才是契约：非主机必须 0、主机必须 ≥1；`categoryDetail` 是**逐 `DamageCategory` 的次数/伤害**，如 `Normal=3/6` = 真 boss 开火 3 次共 6 点 —— 追加在**最后一列**，`Import-Csv` 读取不受影响）；`detail` 里有前后血量/护甲与逐具接触帧数 |
| `bosscase-arena.tsv`（**只有真实场地档**） | 前置证据（§2.3 列全）：`pinnedRoom/pinnedGuid` ↔ `actualRoom/actualGuid`、`roomMatch`、`placedGuidCount`、`bossActors/bossIsBoss`、`introSeen/cardSeen/barSeen`、`boardings/inRoom`、`armWrites`、`floorProbe`、`resolve` |
| `bosscase-twins-pose.tsv` | `combatWeapons`/`hiddenWeapons`/`combatSilhouette`/`hiddenSilhouette`/`changed`——姿势是否真的改变了权威渲染集。`changed` 现在是「weapon **或** silhouette 任一变」，否则一个只改剪影类的姿势会被安全阀跳过、剪影分歧就躲过去了 |
| `bosscase-twins-frames.tsv` / `-series.tsv` / `-windows.tsv` | 这个用例顺带产出的逐端帧时（阶段×石眼×弹幕网格、逐帧序列、10s 窗口）。**第 12 轮起这三张也判红了**（此前只有写、没人读）：门名与判据见 §2.4；真实场地档里 `combat` 那一段就是真打的 12s |
| `bosscase-twins-hidden-pose.png` | **四端各一张**：主机把身体/枪/手收起来的那一刻。用户报的"凭空多出的武器状物件"就是这张图里非主机端多出来的东西 |
| `arena-twins-arena-entered.png` / `arena-gorgun-arena-entered.png`（**只有真实场地档**） | 四端各一张：**进场之后**的真实 boss 房（boss 卡/血条/开场那一刻）。"看起来打了其实没进 boss 房"用这张图 + `bosscase-arena.tsv` 一起看 |
| `result.log` | 夹具的 `PASS/FAIL` 逐条原文 + `BOSS-CASE-*` 行 |

**`gorgun`（诊断档）/ `gorgun-arena`（真实场地档，产物同名 + `bosscase-arena.tsv`）：**

| 文件 | 看什么 |
|---|---|
| `bosscase-frames.tsv` | 36 行标签网格；主看 `phase=combat,stone=any,storm=any`（总账）与 `stone=stone/nostone`、`storm=storm/nostorm`（归因）。列：`frames avgMs p50Ms p95Ms p99Ms maxMs over167 over33 over50 projMax stoneFrames loadingFrames loadingMs capMode targetFrameRateStart vSyncStart targetFrameRateEnd vSyncEnd prefab guid resolver`。真实场地档里 `materialize` 段是"进房 + boss 房内容生成"，`combat` 段是**真正的 Meduzi**在打 |
| `bosscase-arena.tsv`（**只有真实场地档**） | 同上：这一层的 FLOOR_BOSS 房是不是钉住的那间、房里有没有 Meduzi、开场/卡/血条/进场是否都发生了 |
| `bosscase-windows.tsv` | 墙钟 10s 窗口：`wallMs frames framesCombat loadingFrames fpsCombat minMs p50Ms p95Ms maxMs over33 stoneFrames projMax phaseMix` |
| `bosscase-series.tsv` | 逐帧原序列（`index phase stone storm loading proj dtMs`），可直接拿去画图/重算任意分位数；`loading=1` 的行就是被剔除的载入帧 |
| `player.log` | 产品自己的旁证：`FRAME-STATS tag=… frames=… avgMs=… p95Ms=… maxMs=…`（默认开，每 15s 一行；它自己就按 `IsLoadingLevel` 剔掉了载入帧）、`PROFILE window=…s frames=… worst=…ms … loadFrames=… loadMs=…`（10s 窗口，`phases:`/`type=` 分解）、`PERF`/`FRAMEBUDGET`（gorgun 默认开，30s 一行）、`STALL-OURS`（>50ms 且能归因到本 mod）、`BURST-PLUGIN`（>8ms 单帧 top-4 相位） |

**两套读数的关系（`GorgunLagPrep` 提的两点，已按此写进产物）**：
- **时钟不同，口径要分开读**：夹具的 10s 墙钟窗口是 `Time.realtimeSinceStartup` 的差分；产品的
  `PROFILE window=` 用 Stopwatch（`src/EtgMultiplayerProfiler.cs:24,:1079-1081`）。两者都是真实时间、
  可以并排看，但**不要**逐窗口对号（起止点不同）。
  **不要**在这里写"`Time.unscaledDeltaTime` 会被 `maximumDeltaTime` 截断"——本构建里不截断：
  `FRAME-STATS maxMs` 出现过 2366/2961/**17432** ms，而它就是
  `profileRealFrameMs = unscaledDeltaSeconds * 1000`（`src/EtgMultiplayerProfiler.cs:949-952`）算出来的。
  选墙钟的唯一理由是"与用户的 10s 窗口计数和 `PROFILE window` 同一个量、且不受引擎 pacing 语义影响"；
  两种时钟在不截断时数值等价。
- **帧集不同**：`FRAME-STATS` 只统计产品自己 Update 里跑到的**playable 帧**（scene-load 帧在入口就被
  过滤），夹具则统计它自己窗口内的每一帧（载入帧标记后单列）。所以两者**不该相等**：正常的对账关系是
  "夹具 `combat|any|any` 的 p95 ≈ `FRAME-STATS` 在同一时段的 p95"，以及 `stutter-summary.csv`
  （runner 跑完自动生成，p95 > 110ms 会直接让整跑失败）作为第三方读数。
- **原生弹量 vs 我们的负荷**：`bosscase-frames.tsv` 的 `projMax`/`stormFrames` 是`AllProjectiles.Count`
  （四端各测各的，就是原生弹量）；把我们的接收成本从原生弹量里分出来，看 `player.log` 的
  `PROFILE   type=0x30 n=… total=…ms` 与 `PROFILE   phases:`（哪一段相位吃掉了毫秒），
  以及 gorgun 默认开的 `FRAMEBUDGET createProj=…/quota`（物化被拒 = 我们自己没跟上，而不是原生弹太多）。
| `../stutter-summary.csv` | runner 跑完自动调的 `tests/summarize_stutter.ps1` 产物（四端 `FRAME-STATS` 摘要；p95 > 110ms 会直接让整跑失败） |

## 4. 已知的不确定项（第一次跑要先看这几行）

1. **`GORGUN-STONE-ABSENT`**：石眼是行为树里的一次攻击（`decompiled/MeduziStoneEyesBehavior.cs:86-91`，
   只对"面朝角差 ≥45°"的玩家生效），25 秒固定窗口里**可能一次都不触发**。没触发时石眼那段没有门禁，
   `bosscase-frames.tsv` 的 `stone|*` 全是 0 行——归因改用 `storm|*` 行。这一条不影响 p95/对照门禁。
2. **`stormFrames=0`**：Gorgun 的招牌齐射是 `MeduziScream1`（16 波 × 64 发），但 Boss 是不是一定会
   走到那一支，只有实跑才知道。`stormFrames=0` 时 `projMax` 会直接告诉你有多少弹幕；
   p95/对照门禁照样成立（那部分量的是复制 Boss 本身的负载）。
3. **`capMode`**：如果第一次跑打印的是 `pace30`，说明这次的上限真的在压——绝对 `>33ms` 门禁会被
   自动换成对照门禁（`GORGUN-CAP-PACED` 那行会写明）。这时"单帧 >33ms 计数"要按 `> 2 × p50Ms`
   的口径去读，别直接拿 `over33` 说事。
4. **首跑已经踩到的坑（已修）：生成结束后 `area.prototypeRoom` 是 `null`**。
   `RoomHandler.PostGenerationCleanup()`（`decompiled/Dungeonator/RoomHandler.cs:2018-2035`）在生成结束时
   先 `area.runtimePrototypeData = new RuntimePrototypeRoomData(area.prototypeRoom)`（ctor 拷 GUID，
   `decompiled/RuntimePrototypeRoomData.cs:71`）再 **`area.prototypeRoom = null`**。
   首跑（`runId=20260920-221552-256`）就是只读了 `prototypeRoom` ⇒ `generated -/-`、`placed=-`、
   两层身份断言全红，而同一行 `sub=FLOOR_BOSS at=119,11` 说明楼层**确实**生成了 boss 房。
   现在身份按 `prototypeRoom`（镜像则顺 `MirrorSource` 追根）→ `runtimePrototypeData`（GUID + placedObjects）
   → 「生成房摆件集 ⊇ 钉住房摆件集」三层读，并把用了哪一层写进 `identity` 列与
   `BOSS-CASE-ARENA-IDENTITY` 日志行；同时把该房里**实际生成的 AIActor**（name/guid/isBoss）
   落进 `actualActors` 列 —— "钉房没生效"与"识别失败"从此一眼分开。
4b. **若之后仍红在 `ARENA-ROOM-FAIL`**（身份三层都不匹配）。三种成因，日志/证据都能分开读：
   - **命名提示词没命中**：`BOSS-CASE-ARENA-SCAN … match=none | scan: …` 会把这一层 boss 房表里
     **每一间房**的 `table/room/guid/cat/placed` 摊开。照它把
     `BossCaseArenaHints`（`FourPlayerBossCasesScenario.cs`，`twins`/`gorgun` 两支）里的提示词补上即可。
   - **钉子没活到生成**：`ARENA-ROOM-FAIL` 里的 `generated=<别的房>` + `BOSS-CASE-ARENA-HOLD
     armedFrames=N`。`armedFrames=0` ⇒ 压根没钉（在生成之前就被清、或代码路径没进）；
     `armedFrames>0` 但房不对 ⇒ 生成窗口的那次选择发生在我们第一次写之前（`PriorFloorSelectedBossRoom`
     被 `Dungeon.cs:499`/`ClearPerLevelData` 清掉之后没人续写）。
   - **各端钉的不是同一间**：`BOSS-CASE-ARENA-PLAN-DIVERGENCE`（分歧日志，主机胜）。
5. **`twins-arena` 的房名/GUID 匹配**：boss 房表里的房间名、`enemyBehaviourGuid` 都只有实跑才看得到；
   夹具的匹配顺序是"房里摆的敌人 guid（最硬）→ 房间表名 → 房间名"，并且**生成之后**还会用
   "房间里真的摆着两具 bro / Meduzi" 复核（`ARENA-BOSS-GUID`）。所以**即使预解析用的是命名提示、
   提示词不够准，也会在生成之后被硬证据兜住**——但那时只能判红，不能改这一跑。
6. **第 2 层是不是能不下打 boss 就坐电梯**：`gorgun-arena` 依赖既有下潜原语
   （`GameplayDescend`，四端站上平台就发车；`routes`/`stutter` 两档历来这么跑）。它顺带会写一份
   soak 的 `gameplay-visited.tsv`（无副作用，只是同一 partial 里的既有代码）。
7. **血条续命**（§2.7）：真实场地档把玩家的护甲**压到 0**、血量按原生 `ForceSetCurrentHealth` 回满，**不是**护甲、也**不是**无敌帧 —— 护甲挨一发就会 `OnLostArmor() → ForceBlank()` 清空场上弹幕。
   如果第一次跑看到玩家仍被打死（`... IsDead`），把它记成夹具不足、而不是产品结论——
   p95/对照门禁与"boss 真的在打"这两件事不受影响。
8. **首跑第二坑（已修）：`ARENA-INSIDE` 的输入那一项原来恒不可满足** —— 断言前夹具自己按着
   `SetInputOverride("etgm-four-test")`（`runId=20260920-222041-965` 四端逐字同红，`inputOverridden=True`）。
   现在断言前先摘掉**夹具自己的**那个标记，再等产品把输入所有权还回来（最多 5s），
   并把 `inputOwners`（`PlayerController.m_disableInput.m_overrides[i].key`，`decompiled/PlayerController.cs:382`
   + `decompiled/OverridableBool.cs:5-11`）逐一打出来 —— 残留的是 `etgm-four-test` 就是夹具，
   其它（`etgm-boss-assembly`/`etgm-boss-intro`/`CoopDownInput`…）就是产品，按原文点名红。
   同一条里 `currentRoom` 也改走三层身份读取（原来又读 `prototypeRoom` ⇒ 打出 `-`）。
9. **`twins-arena` 的接触探针**在真打窗口之后、把场地静下来再做（boss 行为树/射击器停手 + 清在飞子弹）。
   如果 `TWINS-CONTACT-ATTRIBUTION-CONTROL` 红了（主机贴上去没挨到碰撞伤害），先看
   `detail` 里的 `touchingFrames`：贴住帧数为 0 就是探针没贴上（夹具问题），不是产品变好了。

## 5. 这一单没做什么（声明）

- **没有改 `src/` 的任何一行**（`git status` 只应看到 `tests/` 下的改动）。
- **没有 build、没有 deploy**（没有动 `build/EtgMultiplayerMod.dll` 或 `BepInEx/plugins/**`）。
- **没有跑 runner、没有起过游戏**（`run_four_player.ps1` / `run_r1_dungeon.ps1` 都没执行过）。
- **第 13 轮两件改动的验证**（都在 `tests/`，未 build/未部署/未起游戏）：
  (a) 护甲→血条：`csc -langversion:5` 对 `r1-fixture-sources.txt` 全表 `EXIT 0`、零 `error CS`；
      三条断言（清屏探测器自检 `ARENA-CLEAR-PROBE-INVALID` + 全程无清屏 + 四端都活着）写在真实场地档里，
      证据行 `BOSS-CASE-ARENA-CLEAR case=… clearEvents=… probeFired=… maxProj=… alive=…`；
  (b) 静态平台期：判定函数 `GoopPlateauVerdictFor` 与 5 条反例 `R13-P01a…e` 在**离线契约套件里已执行** ——
      `csc -langversion:5 -target:exe` 编 `test_r4_contracts.ps1` 的源表，跑 `R4Contracts.exe <目录>` ⇒
      `R4_CONTRACT_FAILURES 0 cases=43`（含本轮新增 5 例：红 / 黄 / 绿 / **只有 2 条取样 ⇒ 无法评估** / digest 解析）；
      产物 `bosscase-<case>-plateau.tsv` 与 `BOSS-CASE-PLATEAU begin|end` 标记由夹具产生，
      **runner 侧的接线不在本单**（判据函数已可复用）。
- 只做了不触碰受保护输入的验证：
  (a) 用 `csc.exe -langversion:5` 对 `tests/r1-fixture-sources.txt` 全表做**类型检查**（输出写到 `%TEMP%`），
      `EXIT 0`、零 `error CS`（只有既有的四类 warning，全部在别的文件里）；
  (b) 用 PowerShell 自己的 parser 解析 `run_four_player.ps1`（`[Parser]::ParseFile`），零语法错误；
  (c) 召唤档的两段裁决支此前已对**合成 TSV**跑过绿/红共 19 例（见 §2 的表）。**真实场地档
      （`Assert-BossArenaEvidence` + 归因/前置断言）还没有对合成 TSV 跑过**：它依赖实跑才会出现的
      `bosscase-arena.tsv`，第一跑要按 §4.4/§4.8 的红字读法先判"是夹具还是产品"。
