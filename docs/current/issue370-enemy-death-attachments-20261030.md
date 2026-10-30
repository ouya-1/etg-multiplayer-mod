# #370 通用死亡附属物通道：实现与双端取证（2026-10-30）

本记录覆盖本轮实现与取证。**不关闭 #370**：11 张合并子票里，头盔三张由本通道通过；碎片 8 张走 #205 的 0x1B，
本轮补上了它缺的一半并修掉一个真实的产品缺陷，但票面「客机在主机 `OnPreDeath` 后 30 帧/500 ms 内进入脱落阶段」
这个判据没有逐帧取证，所以只按已取得的子项勾。

## 基线与范围

- 基线 `0e5b6bf6c613e71342963cdfd676de85f9a922c8`（#369 合并后），分支 `feat/370-death-attachments`。
- 候选工作区 `etgm-370`，正式插件未永久部署。
- 暂存树 `5b189d6feec82a8f9397119ebbf7aebca807cd7b`；暂存 patch
  `dd71ee972c66668416bcf90d338dd15b6c6b1dfed7c36b06b54c553b8cd6bec8`（离线与 `native-370e` 实测都是这一份）。
- 交付的 DLL 内容哈希**不可复现**：同一源码两次 `csc` 产物不同（`496b62c4…` → `8a9eae72…` → `47b702c5…`），
  所以候选身份绑定源码树与暂存 patch，不绑定 DLL 字节；这一点已如实记录，不用「同 DLL」措辞。
- 协议 146，新增 `0xD3`。

## 实现

- `0xD3`（Event/ReliableNoNagle）：8 B 头 + 28 B 记录，单包 ≤41 条；逐死亡 ≤8、待重放 ≤128、TTL 6 s。
- 记录：实体 id、kind（0 头盔 / 1 通用 debris）、索引、量化触发力 ×100、位置 ×16、起始高度 ×1000、
  旋转修饰 ×100、主机帧、主机 UTC、**预制体名 FNV-1a**。
- **主机只观测**：`HelmetController.OnPreDeath` 前缀只读字段；`ExplosionDebrisLauncher.Launch` 用前后缀
  对 `StaticReferenceManager.AllDebris` 取差集。不改原生字段、不替换返回值、不拦原生调用，全部 try/catch 包住，
  异常不会漏进 `HealthHaver.Die` 的委托链。
- **只收死亡事务**：debris 要 `healthHaver.IsDead || GetCurrentHealth() <= 0`；`DebrisObject.IsCorpse` 排除
  （尸体走尸体通道）。头盔不加血量闸门——`Die` 在 `GetCurrentHealth() > 0` 提前返回**之前**就调了 `OnPreDeath`，
  加了反而会丢真实记录。
- **身份闸**：客机按同一枚举取本端 prefab，预制体名哈希对不上就记 missing，不换预制体顶上；
  头盔按 `GetComponentsInChildren<HelmetController>` 的位置索引取，不再「取第一个」；同名的 debris 源视为歧义，
  解析成 missing 而不是挑第一个。
- 重放路径失败不留孤儿对象（`GetComponent<DebrisObject>()` 为空时立刻销毁）。

## 离线

`-BuildOnly` exit 0；`0xD3` 契约 75 项；`0xD2` 回归 95 项；`0x1B` 契约 + 8 个变异控制全过；
探针 CompileOnly 137 源、errors 0、warnings 154。

## 静态复核（opus，只读，四条主张）

- 三条 confirmed（只观测不改原生、死亡事务判据、报文不可半解码且客机不臆造附属物）。
- **一条 refuted**：原记录只有 kind+index，客机 prefab 列表够长但内容不同时会静默重放错预制体；头盔在客机是
  「取第一个组件」。已按上面「身份闸」修好并补了 6 项断言。refuted 项保留在此，不改写成通过。
- 边界（写明、未改判）：力读取是 `m_velocity × max(0.01, inertialMass)`；每次 `Launch` 捕获上限 8，
  原生 `minShards/maxShards` 未在插件侧再限。

## 实机

三轮同机双端，名单 21 GUID / 11 张子票。

| 轮次 | 候选 | 结果 |
|---|---|---|
| `native-370a` | `20d94643…` | **作废**：21/21 生成与击杀成立，主机 3 个头盔 GUID 全部原生捕获；但客机端当时没有逐 GUID 读数出口，只能证明「跑完」。整窗 112,911,049 B 已回收。 |
| `native-370d` | `ac6606e5…` | 头盔 **3/3 配对**（`recv=1 replay=1 missing=0` 每具）；同轮暴露 0x1B 缺陷：主机 102 条、客机收 102 / 放 35 / 缺 47,958 / 丢 67。 |
| `native-370e` | 同源码树（`496b62c4…`） | 头盔 **3/3 配对**；0x1B 修复生效：主机 98 条、客机 **收 98 / 放 98 / 缺 0 / 丢 0**，14 个碎片 GUID 全部齐。 |

### 头盔三张

| 子票 | GUID | 主机捕获 / 发送 | 客机收到 / 重放 | missing |
|---|---|---|---|---|
| #125 红衣子弹 | `8bb5578f…` BulletCardinal | 1 / 1 | 1 / 1 | 0 |
| #126 骷髅子弹（戴盔） | `95ec774b…` BulletSkeletonHelmet | 1 / 1 | 1 / 1 | 0 |
| #131 西部子弹 | `5861e5a0…` BulletManWest（force=10） | 1 / 1 | 1 / 1 | 0 |

### 0x1B 缺陷与修复（真实产品缺陷，不是夹具问题）

客机 `ReplayShardRecord` 从 `enemyStates` 取 guid，而碎片事实与死亡终态是同一笔事务、终态先到就把实体删了，
于是永远解析不到 prefab，记录挂在 pending 到过期；pending 重试还逐帧记 `missing`，把一次失败放大成 47,958。
修法：`ShardPrefabFor` 回落到 `DeadEnemyGuid`（与迟到 0x1A、迟到弹丸同一条身份记忆），重试不再计 missing。
`native-370e` 两端计数为此证明。

## 未覆盖 / 不勾的理由

- **#126 BulletSkeleton、#212 Snake** 的 prefab 没有死亡控制器，它们的这一半按 N/A 记，不算通过。
- **碎片 8 张**（#135/#138/#149/#151/#154/#157/#205/#212）的「30 帧 / 500 ms 内进入脱落阶段」没有逐帧取证：
  本轮只证明主机捕获多少、客机收多少放多少，没有按帧比对脱落物出现时刻。所以这些子项**不勾**，
  只记录「0x1B 已修复且两端数量一致」。
- #157 WallMimic、#212 Snake 在客户端窗口里没有读数（`UNOBSERVED_CLIENT_WINDOW`），不是通过。
- Boss 的死亡附属物不在本票范围。

## 本轮清理

- `native-370a` 整窗 112,911,049 B → 0（上一轮已回收）；`native-370d` 111,604,833 B → 0；
  `native-370e` 111,610,148 B → 0。
- 被取代的探针/契约输出 5,594,207 + 13,458 + 17,042 + 5,594,222 + 3×210,394 B → 0。
- 保留：两端 `ROSTER-*` 行与 `DEATH-DROP*`/`SHARD-FX` 行（`native-370de-evidence.json`，34,453 B）、
  两份逐 GUID 判定（`native-370d-pairs.json` / `native-370e-pairs.json`，共 34,909 B）、名单 TSV 与身份回执。
- `etgm-370/build` 清理前约 245 MB，清理后 4,740,769 B。
- `local/` 未直接删除；正式插件、游戏资源、存档、配置与 `.codegraph` 不在清理范围。

## 2026-10-30 续：逐记录判据 + 碎片上限缺陷（native-370f）

上一轮不勾碎片子票的理由是「没有逐帧取证」。本轮补的不是解释，是**判据本身**：给两条通道各加一个
只读逐记录出口，把票面的「`OnPreDeath` 后 30 帧/500 ms 内进入脱落阶段」和「碎片数量取资源卡」
变成可机械核对的量。

### 产品改动（只加只读出口 + 一处真实上限缺陷）

- `ETGM_DEATH_DROP_TRACE=1` → `[death-drop] tx|rx|rx-late id= guid= kind= index= hframe= [ok=] tc=`；
  `ETGM_SHARD_TRACE=1` → `[shard] tx|rx|rx-late id= guid= cluster= object= hframe= [ok=] tc=`。
  都是同一把时钟（`Environment.TickCount`），默认关闭，不改捕获、发送、重放任何一步。
- **真实缺陷（已修）**：0x1B 主机每次死亡上限原为 8 条，而 Mimic 一族的资源卡 Σmax = 16。
  `native-370f` 第二轮实测主机原生真的甩出 `fresh=13/10/10/13` 条，被截断到 8 条——客机必然比主机少画。
  上限提到 16（与单包 ChunkMax 一致，一次死亡的事实正好一包发完），wire 格式不变。
  新增只读计数 `ShardFxCapTruncated` 与 `[shard] truncated fresh= captured= cap=` 行，让「截断」永远可观测。
  独立静态复核（opus，只读）**confirmed** 五项：常量 16/16、Mimic 族 Σmax=16（六簇 2,2,3,4,3,2）、
  原生按 `Random.Range(minFromCluster, maxFromCluster+1)` 逐簇生成、重写后的循环只可能捕获更少不可能更多
  （顺序与 `shardBurstsCaptured++` 语义未变）、离线断言在退回 8 时会失败。
  复核同时指出一个边界并已核实：`16` 只界定**单个**碎片组件的一次爆发；本名单 21 个 prefab 都只有一个
  `SpawnShardsOnDeath`（逐 prefab 直读 bundle 复核，>1 的有 0 个），所以对它们「一次死亡」与「一个组件」等价。

### 资源卡（判据的分母，只读 dump）

`build/goal-20261030/370-shard-cards.json`：从 `EtG_Data/StreamingAssets/Assets/enemies_base_001` 直读 21 个 GUID
的 `SpawnShardsOnDeath.shardClusters`（内联序列化，簇数 / 每簇对象数 / `minFromCluster` / `maxFromCluster`）。
例：Mimic 族六簇 `(1,2)(1,2)(1,3)(1,4)(1,3)(0,2)` → [5,16]；AngryBook/Bird/Parrot/Chicken 单簇 `(4,10)`；
Mouser `(1,2)`；PedestalMimic `(3,5)(2,3)` → [5,8]；WallMimic `(2,3)(4,5)` → [6,8]。

### 实机（native-370f，同机双端，候选源码树与主检出逐字节相同）

名单 21 GUID、`spawned 21 / missing 0 / killed 21 / erased 0`。

| 判据 | 读数 |
|---|---|
| 附属物 tx / 客机 rx | 3 / 3 |
| 碎片 tx / 客机 rx | 111 / 111 |
| 逐记录配对 | 114 配对，**0 未配** |
| 配对时差（tx→rx） | min 0 / p50 0 / p90 0 / **max 16 ms**，越 500 ms 门限 0 条 |
| 每具碎片数 vs 资源卡 | 15/15 落在 `[Σmin, Σmax]` 内，越界 0 |
| 截断 | `truncated` 行 0 条 |
| 判据总状态 | `failed`（唯一一条：#157 WallMimic 有卡 [6,8] 而原生一条未甩；见下） |

逐子票（drop = 附属物配对条数，shard = 碎片配对条数，dmax = 最坏 tx→rx 毫秒）：

| 子票 | GUID | drop | shard | dmax | 资源卡 |
|---|---|---|---|---|---|
| #125 红衣子弹 | `8bb5578f…` | 1 | 0 | 15 | 无 |
| #126 骷髅子弹 | `336190e2…` | — | — | — | **N/A（无死亡控制器）** |
| #126 骷髅子弹（戴盔） | `95ec774b…` | 1 | 0 | 0 | 无 |
| #131 西部子弹 | `5861e5a0…` | 1 | 0 | 16 | 无 |
| #135 怒书四色 | `c0ff3744…` | 0 | 5 | 0 | [4,10] |
| #135 | `6f229356…` | 0 | 4 | 0 | [4,10] |
| #135 | `a400523e…` | 0 | 7 | 0 | [4,10] |
| #135 | `216fd3df…` | 0 | 8 | 0 | [4,10] |
| #138 Bird | `ed37fa13…` | 0 | 5 | 0 | [4,10] |
| #138 Parrot | `4b21a913…` | 0 | 5 | 0 | [4,10] |
| #149 木/银/绿拟态 | `abfb4543…` | 0 | 10 | 0 | [5,16] |
| #149 | `d8d651e3…` | 0 | 10 | 0 | [5,16] |
| #149 | `2ebf8ef6…` | 0 | 15 | 0 | [5,16] |
| #151 红/黑/鼠拟态 | `6450d201…` | 0 | 8 | 0 | [5,16] |
| #151 | `ac9d3455…` | 0 | 8 | 0 | [7,10] |
| #151 | `d8fd592b…` | 0 | 9 | 0 | [5,16] |
| #154 基座拟态 | `796a7ed4…` | 0 | 5 | 0 | [5,8] |
| #157 墙拟态 | `479556d0…` | **未观测** | **未观测** | — | [6,8] |
| #205 Mouser | `be0683af…` | 0 | 2 | 0 | [1,2] |
| #212 Chicken | `76bc4353…` | 0 | 10 | 0 | [6,10] |
| #212 Snake | `1386da0f…` | — | — | — | **N/A（无死亡控制器）** |

### 口径边界（不换算法，不用小延迟替代观测）

- 票面写的是「`OnPreDeath` 后」，而上表的 dmax 是**产品捕获→客机重放**（tx→rx）。两者分开算过：
  主机 `ROSTER-KILL` 到产品捕获之间是原生死亡链自己的等待（`OnDeathBehavior.deathType` 为 `Death` 时要等
  `HealthHaver.OnDeath`，部分身体还有延迟协程），实测 0–1125 ms；这一段不归 0xD3/0x1B 管，也未被本通道改变。
  通道自身的贡献就是 0–16 ms。
- 因此本表证明的是「产品确实捕获到的每一条事实，客机都在 16 ms 内重放了对应的一条，数量落在资源卡内」，
  **不是**「客机在主机 `OnPreDeath` 后 500 ms 内一定有东西出现」——后者还取决于原生死亡链本身何时触发碎片。
- #157 WallMimic 本轮仍无任何逐记录行：它也失败了（`dead=1`），但 `bursts` 计数在它这一格前后没有变化，
  即原生根本没走到 `HandleShardSpawns`。**按资源卡 [6,8]，这是一次真实的「该甩没甩」，不是「没观测」**。
  归因要写清：原生压根没调用 `HandleShardSpawns`，主机产品侧没有任何可发的碎片事实，所以这一格
  **不能算到 0x1B 通道头上**——它是原生触发条件（`DeathAnimTrigger` + `shards` 事件帧）在夹具这次击杀下
  没成立。分析器把它判 `failed` 是对的（判据就是「数量取资源卡」），但它是「待查明为何没触发」，
  不是「通道丢包」。`SpawnShardsOnDeath.deathType=2`（`DeathAnimTrigger`，`triggerName="shards"`），
  需要死亡动画里的 `shards` 事件帧才触发；这一具的动画资源在 bundle 里读不到 clip 表（`clips=0`），
  **无法静态证明**它到底有没有这个事件帧。记为**未观测**，不判通过也不判失败。
- #126 BulletSkeleton、#212 Snake：prefab 上没有任何死亡附属物组件（`HelmetController` /
  `ExplosionDebrisLauncher` / `SpawnShardsOnDeath` / 死亡控制器全部缺席，本轮直读 bundle 复核），按 N/A 记，不算通过。

### 分析器被独立复核 refuted，已按它点名的四处收紧

第一版分析器（`b3075999…`）只遍历客机行配对，于是**主机捕获了、客机从未重放的事实完全不报错**；
资源卡只比对客机重放数、且 `replayed == 0` 时整个检查被跳过；只有主机行的 GUID 也算「已观测」；
帧门限只报告不使用（措辞与实际不符）。这四条都是静默跳过，正是票面禁止的，所以不能只记一笔。

收紧后（`533d9206…`）：

- 配对改**双向**：每个主机事实必须被一条客机行认领，一条客机行只认领一条；未认领的主机事实
  记 `drop-not-replayed` / `shard-not-replayed` 并让整轮 `failed`。
- 资源卡**两侧都比**：主机捕获数先比（`HOST_OUTSIDE_CARD`，正好覆盖「被上限截断」这种情形），
  客机重放数再比（`OUTSIDE_CARD`），且不再因为 `replayed == 0` 跳过。
- 「观测到」改为「客机真的重放过至少一条」；只有主机行的 GUID 一律进 `unobserved`。
- 注释改成实情：门限只用 500 ms，并写清为什么这不放宽票面要求。

自测从 10 项扩到 20 项，并对四个收紧点各做一条变异控制——把任一处退回旧行为，自测立刻红
（实测四条全部 KILLED）。收紧过程中还发现并删掉了一处**永远为假的冗余守卫**（配对范围已由 bisect 限死），
不留没人能杀死的死代码。

### 第二轮独立复核：还有两个真口子，已补

第一次收紧之后又被独立复核指出两处（这次核验方给的是 confirmed + 两个残留缺陷，不是 refuted）：

1. **`ok=` 解析了却从不使用**。客机在没落地时也会打 `rx … ok=0 pending=1`，之后真落地再打
   `rx-late … ok=1`。旧口径把 `ok=0` 也算成「已重放」，于是「全部 ok=0」的一轮能通过资源卡；
   而 `ok=0` 与 `rx-late ok=1` 并列去认领同一条主机事实，又会让正常 pending 路径**误判失败**。
   已改为：只有 `ok=1` 参与认领；同一 key 之后没有任何 `ok=1` 的 `ok=0` 行单独计数
   （`dropNeverLanded` / `shardNeverLanded`）并让整轮红。
2. **资源卡循环只遍历「有行」的 GUID**。有卡、但两端一条记录都没有的 GUID 根本进不了循环，
   `CARD_EXPECTS_SHARDS_BUT_NONE` 永远不触发。已把循环域扩到「名单里有卡的所有 GUID」。

自测 20 → 26 项；六个收紧点各一条变异控制，实测全部 KILLED。补完之后对同一份保留证据复算，
**WallMimic 从「未观测」变成了明确的 `failed`**：它有资源卡 [6,8]，而原生一条碎片都没甩——
这正是旧口径会漏掉的那一类。整轮状态因此是 `failed`（不再是 `partial`）。

### 结论

碎片 14 项拿到了判据并全部落在资源卡区间内、延迟 ≤16 ms；#157 WallMimic 仍未观测**且按资源卡判定为失败**；
#126 BulletSkeleton 与 #212 Snake 的「半张」按 N/A。**本轮仍不勾子票**：勾选口径要求
「`OnPreDeath` 后 500 ms」这一条真的被观测，而上表证明的是通道侧，不是原生死亡链侧。
把这条拆清楚之后，下一轮要么按帧观测死亡链触发点，要么在票面明确改用「捕获→重放」口径——
这属于改判据，不由我单方面降低。

### 本轮清理（收尾实测）

| 轮次 | 范围 | 前 | 后 | 回收 |
|---|---|---|---|---|
| round1 | `native-370f` 整窗 + 临时 Pillow + 离线套件输出 | 142,675,989 B | 2,722,799 B | 139,953,190 B |
| round2 | 本轮新派生离线输出与复算副本 | 499,260 B | 0 | 499,260 B |
| round4 | 第二次复算副本与新一轮套件输出 | 273,745 B | 0 | 273,745 B |
| 合计 | | | | **140,726,195 B** |

（另有两次尝试因目标名写错而 BLOCKED / 对已清空目录重跑 0 删除，均照实留在回执里，不宣称已清理。）
保留：两端逐记录与 ROSTER 最小摘录（4 文件）、全部 JSON 结论、名单、候选源码。
`local/`、正式插件、游戏资源、正式存档、配置未动。

### 身份

- 候选工作树 `etgm-370f`（`wt/370f-trace`，从 `main` `c2f41f1e` 起）
- `src/EtgMultiplayerEnemyDeathDrop.cs` `25d952aebbf60e09…`
- `src/EtgMultiplayerEnemyShardFx.cs` `6e68601623abc88d…`
- `tests/analyze_enemy_death_drop_trace.py` `533d9206a5b2e6d3…`（收紧前为 `b3075999877f6d34…`）
- 说明：上面 `native-370f` 的读数是用**收紧后**的分析器对同一份保留摘录复算的；两版在 114 条配对、时差与资源卡上结论一致，差别只在「未重放事实 / 只有主机行的 GUID」现在会让整轮红。
- `tests/EnemyShardFxWireTests.cs` `39d8af96339b2b9e…`、`tests/test_enemy_shard_fx_wire.ps1` `6012b755035eb01c…`
- 候选 DLL `c0c05788df771db4…`（DLL 字节不可复现，身份以源码树为准）
