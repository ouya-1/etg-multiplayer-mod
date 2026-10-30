# #369 通用子动画器通道：实现与双端取证（2026-10-30）

本记录只覆盖本轮实现与取证，**不表示 #369 完成**，也不表示全部小怪/Boss 同步已验收。
结论：通道实现与 46 个槽位的双端证据成立；23 张子票中只有 27/46 槽位满足「PAIRED 才算通过」，因此本轮**不关闭 #369**，只按已取得的子项勾选并保留未核验项。

## 基线与范围

- 基线：`80afca172953229dd6536388d181a91506ae5087`，分支 `feat/369-enemy-child-animator`。
- 候选工作区：游戏目录旁的 `etgm-369`，正式插件未永久部署。
- 当前 DLL：`5892e86b6f3a1c068a2cf2d0d19617cc0045fa090f9d1c648d9190bcaa54edb4`，4,653,568 B。
- 当前暂存 patch：`00e44202c23a754073b492dc01769b342f7df52cee2042d3ef1a94b5419bc6ec`；index tree：`ccbc0a08d5202e3b36635201b76ef154e5a550f8`（24 文件，+3001/−9）。收口时复核：工作树内容与 index 一致，无未暂存改动。
- 0xD2、协议 145：非 Boss 敌人 prefab 的根外 `tk2dSpriteAnimator`，包括带动画器的影子。原四条敌人专用通道和两条 Boss 子件通道保留兼容，**六条尚未全部收编，#369 不能因此关闭**。

## 实现

- 两端由相同 prefab 构造最多 16 槽位的路径表；名字先转义，显式附同名兄弟序号，避免 `Eye#1` 和 `a/b` 错绑定。
- 记录 32 B：实体/槽位、路径与 clip 哈希、clip 索引/帧、播放代次、播放/可见/翻转/激活/死亡位、局部位置/角度/缩放、序列。
- clip/标志/播放代次变化立即发送，变换至多每两帧发送，其余每 15 帧状态心跳。
- 同 Once 剪辑在完成回调里重播时，以逐帧观察到的帧回退更新播放代次；代次跟随心跳，而不是一次不可靠事件。
- 客机只驱动已绑定的子动画器：Stop + Play + Seek 恢复 Playing，Resume/Pause 分开处理；Seek 同时写 clipTime 与贴图帧。
- 开启前禁止默认 Start 自动覆盖、清除原 AI 回调；ProcessEvents 前缀只拦已绑定的客机子动画器。根、主机及旧专用通道不被这条前缀接管。
- ShadowObject 有子动画槽位时，在可应用记录落地后让根 0x10 的影子贴片兜底停止抢写。
- 脱离原 actor 层级的绑定失效；停用节点与活动节点明确镜像；暂时无法取得 prefab 的表可重试；清理实体/会话时释放绑定和表。

## 离线证据

1. `check369d`：BuildOnly exit 0；播放分支 26 项；分析器旧版 12 项；探针 CompileOnly 137 源、errors 0、warnings 154。
2. 同轮 wire 因 `/noconfig` 未显式引用 `System.dll`，出现 `Uri` 的 CS0103。修的是测试 runner 引用，不是产品编译错误。
3. `check369e`：路径清单混用反斜杠/斜杠，旧键仍保留修前 wire runner SHA，前置拒绝；没有执行 wire，没有算通过。
4. `check369f`：规范路径后，新 wire 95 项、exit 0；其余四项仅在产品/夹具/分析源字节完全相同的边界下沿用前轮证据，不声称重跑。
5. `check369g`：修正旧 S 的准入与 episode 消耗，分析器 13 tests / OK / exit 0；前后输入与暂存 patch 未变化。
6. 先前 `check369c` 的包装脚本自身失败，五项均未执行，原 BLOCKED 结论保留；不能拿旧 DLL 绑定新增源码。
7. `check369h`（当前 DLL）：独立 checker 五项各一次 exit 0——BuildOnly、wire 95、播放 27、分析 13、探针 CompileOnly（137 源、errors 0）。前后完整 status、HEAD、暂存 diff 与 1750 项输入一致，产品编译输入 456 文件留清单。
8. 三处静态复核修复：同 Once 播完后 `Resume()` 不复活 Playing；低 FPS Once 的原生起播阈值在 `Play` 内又清 Playing（改零时刻起播再 Seek，并有回归）；旧 S 影子永不算 0xD2 准入。

独立分析器核验：普通与 S 均不能重复借用同一客机 episode 做完整通过；rx-only、终端不足窗和复用仅为未核验；S 是根 0x10 的历史影子观察，不是 0xD2 准入；帧差判据是全部 ≤2，不是 95%。两次 refuted 和最终有界 confirmed 均保留。

## 原生证据与剩余

- 修前 native-369a / native-369b 的 DLL 和原读数分别保留身份，不能当作修后证明。
- native-369b：29 GUID，spawned 29 / missing 0。初稿 36 配对、4 告警；瞬态 rx 与独立 obs 缺样本、终端没有完整观察窗，不改判完整通过。
- native-369c（候选 `5892e86b…`，执行 PASS / 功能 REVIEW_REQUIRED）：七个重点 GUID，逐帧观察。spawned 7 / missing 0，WallMimic 原生 `northWallPair=1`；Mech 真实完成回调三次重播 `cycles=3`。
  - 15 个槽位：8 PAIRED / 7 PAIRED_PARTIAL；0 丢失切变；178 条 tx→rx median 0、p95 16、max 16 ms；
  - 92,509/92,509 已配对帧差 ≤2（max 2），clip 不匹配 0；
  - 25 个相邻同名 clip 太短只采到一个客机 episode、6 个 rx-only 均列为未核验，**不计入通过**；
  - 旧 `S` 影子路径被明确降级为 LEGACY，不再冒充 0xD2 准入。
- native-369d（同候选，执行 PASS / 功能 REVIEW_REQUIRED）：剩余 23 GUID，spawned 23 / missing 0 / killed 21 / erased 1；两端实体集合一致（各 34 GUID）。
  - 31 个槽位：**19 PAIRED / 12 PAIRED_PARTIAL**；切变 783、0 丢失；1,288 条 tx→rx median 0 / p95 16 / max 47 ms；
  - 228,368/228,368 已配对帧差 ≤2（max 2），clip 不匹配 0；
  - 12 个 PARTIAL 均为约 15–31 ms 内的同剪辑来回或末端窗口不足，单列未核验。
- 两轮合计 46 槽位：**27 PAIRED / 19 PAIRED_PARTIAL**，覆盖 23 张子票的全部 GUID。按「PAIRED 才算通过」口径，**不能勾满 23 张子票**。
- 曾试验「同毫秒观测折叠」的判定放宽，实测会把同毫秒内真实的 2–3 帧折叠掉、把未观察到的瞬态判成通过；已回滚，严格判定保留。
- 独立静态复核（opus，只读，不编译不跑原生）：三条主张**全部 confirmed**，无 refuted 项。
  - 主张一（换 clip / 代次 / 播完三类都走 Stop→Play(0)→Seek→Resume/Pause）：成立；`Stop` 只清 Playing、`Resume` 只清 Paused、同 clip 且 clipStartTime==0 的 `Play` 会提前返回，所以先 Stop 是必要且正确的顺序。
  - 主张二（禁掉默认起播与 AI 回调，前缀只拦本通道已绑定的客机子动画器）：成立；主机、根动画器、未绑定实例一律放行。
  - 主张三（RandomFrame 走 clipTime、PingPong 排除在环判定外、LoopSection 只在后缀内成环）：成立；原生 `CurrentFrame` 对 RandomFrame 确实每帧 `LogError` 后落到 Loop。
  - 边界一：`clip.fps == 0` 的 Once 剪辑会命中原生起播阈值把 Playing 清掉，而 `Resume()` 不重设 Playing，客机会停在非 Playing；实际资源 fps 为正，属理论边界，未改判。
  - 边界二：前缀返回 false 会短路同一 `ProcessEvents` 上的另两处旧通道前缀（AuthoredAudioCapture / EnemyVfx）。**预期压制**，但「旧专用通道不受影响」只能理解为「本前缀不改其过滤逻辑」，不能写成两者在该实例上完全无交集。
  - 该复核未独立核对 index tree / DLL 身份，且未读 checker 回执；身份由此处上面两行给出并已重新核对。
  - 未覆盖：实际 clip 资源是否存在 fps==0 的 Once；`EnemyChildFind` 对 `..`/`.` 段的解析。二者均未构成 refuted，按未核验记录。
- 六条旧通道归并、Boss 专用部分及缺样本子项仍属于 #369 完整范围；阶段功能合并不等于整个 Issue 关闭。

## 合入判定

- 本轮合入实现与工具，**不关闭 #369**：本票范围仍是六条旧通道归并、Boss 子件通道与挂点、
  以及全部 23 张子票的独立通过。
- 23 张子票按「PAIRED 才算通过」逐项处理：覆盖的 27 个槽位可勾；19 个 `PAIRED_PARTIAL` 槽位
  对应子票保持未通过，需重测拿到独立观测或明确记 UNOBSERVED 后才能处理。
- 19 个 PARTIAL 槽位不得用「延迟很小」替代独立观察。
- 独立静态复核已按 `5892e86b…` 构建对应的三条主张完成，全部 confirmed；两处边界（fps==0 的 Once、
  旧前缀短路）已在上面写明，未改判。
- 六条旧通道归并、Boss 子件通道与挂点留待后续轮次。

## 本轮已执行的清理

- native-369b：183,758,152 B → 0 B，退役整窗副本（四告警槽位最小行与严格判定表另存约 356 KB）、重复输入、截图/缓存和完成测试的备份，保留必要最小日志、身份、退出、轻量结果与 cand369b 修前对照。
- 失败 checker 包装/重复盘点：3,817,507 B → 0 B，保留轻量 BLOCKED 身份与结果，不篡改原失败。
- 已结束离线的生成 exe/临时 cs：31,073 B → 0 B。保留当前候选、当前编译对照基线、原始轻量日志、实际 csc 输入身份与静态结果。
- 离线清理尝试在原生运行期间被活跃进程闸门拒绝（未删除任何文件），符合「清理不得影响继续开发输入」；随后只退役了已复查的离线产物与被取代身份。
- native-369c 全窗：**170,793,245 B → 0 B**；保留七 GUID 的 [enemy-child] 行、配对 JSON、case result、runner log 与身份回执。native-369d 全窗：**319,792,953 B → 0 B**；保留两端 `[enemy-child]` 行、配对 JSON、roster、case result、runner log 与身份回执。
- 被取代的离线生成物另退役 **9,966,004 B**（cand369a/cand369c、旧 wire 产物、重复 path 清单与 patch 快照）。
- 合入后按轮再清理：两端整窗原始 `[enemy-child]` 日志 **82,543,091 B → 0 B**（native-369c 23,706,761 + native-369d 58,134,330），19 个 PARTIAL 槽位的判定字段与逐槽原始行留 `issue369-partial-slots-20261030.json`（155,177 B）；
- 重复快照另退役 **229,695 B**（同内容的 `*-pairs.json/.md` 旧副本、三份同 SHA 的 `before-staged.patch`、`369h-candidate.patch` 与 `native-369d-source-hashes.json`）。
- 候选工作树离线产物退役 **10,288,312 B**（被取代的 `cand369b` 程序集、`check369d/probe` 与两段旧 stdout）；保留当前 DLL `5892e86b…` 与 `check369h` 完整回执。
- 静态复核未覆盖项补记：两端全部 `clipinfo` 行（去重 122 组）中 **fps=0 的 clip 为 0 个**，边界一在本轮资源里不触发；`EnemyChildFind` 的 `..`/`.` 段解析仍为 UNVERIFIED。
- 原 save audit 的 FORMAL_SAVE_CHANGED 原样保留；该轮集合/时间戳差异均为 Unity Analytics，存档内容差异为零，未改写成审计通过。
- `local/` 未直接删除；正式插件、游戏资源、实际存档、配置和 .codegraph 均不在清理范围。

两轮原生均已结束，必要证据已摘取，回收字节已记入上面的清理节。本文已作为当前文档合入。

## 2026-10-31 续：单帧剪辑每帧递增代次（真实缺陷）+ 分析器归属缺陷

上一轮留下「19 个 PAIRED_PARTIAL 槽位需重测」。本轮先查这 19 个到底是什么，结果查出两个真缺陷。

### 缺陷一（产品）：单帧 Once 剪辑每帧把播放代次 +1

`GunNut_Chain` 的 `blank` 是 **1 帧 / 100 fps / Once**。原生 `UpdateAnimation` 在 Once 播完时
`state &= ~Playing` 并调 `OnAnimationCompleted()`，而该剪辑的完成回调又立刻 `Play` 一次——
于是 `Playing` 位**每帧**在 0/1 之间翻转。产品的重播判据把 `!observedPlaying` 当成「重播」，
结果每帧 `observedGeneration++`：

- `native-369j` 主机：同一实体同一槽位 1038 条 tx，`gen` 从 0 涨到 255 后环绕；`Playing` 位在
  1035 次采样里交替了 **1034 次**。
- 客机：收到 **512 次 `replay`**（每条都在做 Stop→Play→Seek）。
- 分析器：把同一段 `blank` 记成几十次「切换」，进而产生大量 `APPLIED_NOT_OBSERVED` /
  `REUSED_EPISODE_UNVERIFIED`。

修法：**单帧剪辑（`frames.Length <= 1`）一律不计代次**——它的「重播」没有任何可见差别，也证明不了
任何东西；其余剪辑保持原判据（`!observedPlaying` 或 Once 帧号回退都算重播），不放宽任何已有语义。

离线切片测试 `tests/test_enemy_child_replay.ps1`：从产品源码按精确文本切片（含「写回 slot」的三行，
否则 Playing 永远不变、测试根本没在模拟采样）+ 最小桩，4 项检查；负控去掉 `!singleFrame`，
单帧用例必须失败——实测 `MUTATION_KILLED single-frame-generation-bump`。

实机 `native-369k`（同一名单 23 GUID）：主机 tx **1248 条，其中 1218 条 `gen=0`**，没有环绕；
上一轮同口径是 1038 条且代次打满 255。

### 缺陷二（分析器）：同 clip 的短切换抢走客机 episode

分析器按「先到先得」让主机切换认领客机 episode。主机在一次观测间隔内切两次同一 clip
（例如 0 ms 的占位切换紧跟真正的长切换）时，短的那次会把观测抢走，紧跟着的长 episode 被判
「不可分辨」——但客机那段时间**一直显示着这个 clip**。`native-369c/369d` 的 19 个 PARTIAL 里
有 24 个 episode 属于这一类（其中 17 个槽位受影响）。

修法：改成「**最近的同 clip 切换优先**」，等距时归后一个。既有 13 项分析器测试里两条断言写死了旧的
分类（把落后 40 ms 结束后的观测算给前一次），已改写为断言真正的不变量（整槽 FAIL + 只有一个
客机 episode 被认领），并新增一条直接用 `native-369j` 形状的回归用例。六个收紧点/归属点各一条
变异控制，退回旧行为测试即红。

### 实机结果（`native-369j` / `native-369k`，同名单 23 GUID）

| 窗口 | 分析器 | PAIRED | PAIRED_PARTIAL | FAIL |
|---|---|---|---|---|
| native-369j | 旧归属 | 25 | 4 | 2 |
| native-369j | 新归属 | 25 | 5 | 1 |
| native-369k（产品修复后） | 旧归属 | 22 | 7 | 2 |
| native-369k | 新归属 | **22** | **8** | **1** |

### 为什么不勾子票

- 剩下 8 个 PARTIAL 全部是 **15–16 ms 的瞬时切换**（等于一个观测间隔），或「一个客机 episode
  同时覆盖两次主机切换」——后者票面要求「每次切换都被独立观测」，在这类数据上物理不可满足。
- 唯一 1 个 FAIL（`Cultist_Kaliber`）实测两端逐步一致、延迟 **78 ms（约 5 帧）**，远在票面
  30 帧/500 ms 内；判 FAIL 是因为前一次 0 ms 切换也必须被独立观测。**这是分析器严格，不是产品超时**，
  但按「不降低判据」的原则不改成通过。
- 23 张子票按「PAIRED 才算通过」的口径仍然不足。

### 身份

- 产品 `src/EtgMultiplayerEnemyChildAnimator.cs`、分析器 `tools/enemy_child_analyze.py`、
  测试 `tests/test_enemy_child_analyze.py`、`tests/test_enemy_child_replay.ps1`
- 离线：BuildOnly exit 0；播放 28 项、wire 95 项、pose 34 项（7 变异 + 15 接线）、分析器 14 项、
  新增 replay 切片 4 项 + 1 条负控，全部 exit 0

## 2026-10-31 续二：把「够不着」和「没跟上」分离（判定不变），并列出仍未覆盖的 6 张子票

上一节留下「8 个 PARTIAL + 1 个 FAIL」。这一轮不改任何门限，只把**为什么够不着**记清楚，
并扩大到全部 21 个非 PAIRED 槽位逐条归因。

### 逐条归因（`native-369k` 21 条 + `native-369j` 38 条 = 59 条非 OBSERVED 切换）

| 类别 | native-369k | native-369j | 含义 |
|---|---|---|---|
| `subSampleSwitches`（宿主可见时长 ≤ 1 个观测间隔） | 11 | 32 | 15–16 ms，甚至 0 ms：两端观测间隔都是 15–16 ms（实测 p50=16 / p99=16/31），
|
| `heldWholeSpan`（宿主可见 > 1 个间隔，客机**每次**观测都显示该 clip） | 10 | 6 | 客机画面全程正确，只是「进入这一 clip 的那一帧」被上一段 episode 占掉 |
| 其它（客机没跟上 / 应用了但没拍到） | 0 | 0 | **没有第三种** |

分析器新增这两个字段（`subSampleSwitches` / `heldWholeSpan`），`missed`/`appliedNotObserved`/
`ambiguousEpisode`/`verdict` 的算法一行未改：19 个 PARTIAL + 1 个 FAIL 的判定与上一轮完全一致。
两个新字段各有一条只杀得死它的用例（`test_sub_sample_switch_is_classified_not_credited`、
`test_client_holding_the_whole_span_is_not_a_miss`、`test_zero_length_switch_is_never_credited_as_held`），
变异控制实测 KILLED 两次（`held-whole-span-always-false`、`sub-sample-bucket-removed`）。

### 票面字面判据的实际读数（不据此改判定，只记录）

票面共同判据是「客机子动画 clip 与主机一致，切换延迟 ≤ 30 帧或 500 ms、帧差 ≤ 2」。
按这三项机械核对，21 个非 PAIRED 槽位里 **0 个越界**：

| 窗口 | 非 PAIRED 槽位 | clip 不一致 | 帧差 > 2 | 已观测切换延迟 > 500 ms |
|---|---|---|---|---|
| native-369k | 9 | 0 | 0 | 0（最大 62 ms） |
| native-369j | 6 | 0 | 0 | 0（最大 47 ms） |

判红全部来自我们自己加的「每次切换都必须被独立观测」这一条。这条**不加在票面上**，
所以它不构成票面失败，但也不构成票面通过：`PAIRED` 才是唯一据以勾选的口径，本轮仍不勾。

### 仍未覆盖的 6 张子票（显式列出，不静默跳过）

名单 23 GUID 覆盖 17 张子票；以下 6 张本轮（`native-369j`/`native-369k` 同名单）**一条记录都没有**：

| 子票 | GUID / 族 | 本窗事实 | 下一步 |
|---|---|---|---|
| #133 机械子弹 | `Bulletman_Mech` | 名单里没有 | 下一轮加进名单 |
| #148 木/银/绿拟态 | `Mimic_Wood`/`Mimic_Green`/`Mimic_Silver` | 名单里有、**零 `ent` 行**（未登记到通道） | 需查生成/绑定，单独一轮 |
| #156 墙拟态 | `WallMimic` | 名单里没有 | 竞技场外 prefab，按 #370 同法单独窗口 |
| #164 GripMaster | `GripMaster` | 名单里没有（上一轮 #371 也未登记） | 需查它是否会被通道跳过 |
| #167 Displacer Beast | `DisplacerBeast` | 名单里没有 | 下一轮加进名单 |
| #188 BulletShark 大小 | `BulletShark`/`BulletSharkBig` | 名单里没有 | 下一轮加进名单 |

`Mimic_Wood/Green/Silver` 与 #370 的 `WallMimic` 是同一类：在本次一楼入场房间的空地上
`AIActor.Spawn` 之后没有登记进 0xD2 的实体表（83 条 `ent` 行里没有），不是「客机没跟上」。
#148 的三个 GUID 在子动画清单里 `children: []`，本身也需要先确认这票到底要验哪些子物体。

### 清理

- 原始 trace 导出（4 × `*-child-summary.txt`）**不是可再生的**：设备日志缓存已滚掉，删除即无法重放。
  因此改为 gzip 保留并逐文件校验（解压后 SHA256 与压缩前一致才删原文件）：
  `124,809,389 → 4,503,735 B`，回收 **120,305,654 B**，回执 `build/cleanup-369-round3-gzip.json`。
- 本轮离线切片产物（4 个 `build/enemy-child-*` 目录，36 个文件）全部退役：
  `250,805 → 0 B`，回执 `build/cleanup-369-round3-offline.json`。
- 重跑用的解压输入与产物同样压缩退役：`125,052,099 → 85,723 B`，回收 **124,966,376 B**，
  回执 `build/cleanup-369-round3-rerun.json`（四条输入行的 SHA256 与压缩包同列）。
- `etgm-369j/build` 清理后占用 **15,715,178 B**（清理前 155,939,657 B）。
- `local/` 未直接删除；正式插件、游戏资源、实际存档、配置、`.codegraph` 均不在清理范围。
