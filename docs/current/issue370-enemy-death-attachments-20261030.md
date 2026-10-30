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
