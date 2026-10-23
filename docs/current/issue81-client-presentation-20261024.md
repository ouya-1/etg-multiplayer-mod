# #81 水滴王 Blobulord：客机实际呈现判据（lane 81-a1 交付）

- lane: hephaestus-81-a1 | attempt a1 | base: 302f7c0（交付时已对齐 6d5293b）| src epoch: 1 | 本轮 **零 src、零共享文件**
- 票面判据来源：`docs/current/boss-presentation-discovery-20261016.json` 的 `acceptance` + `cases[4]`（Blobulord）
- 性质：**tests-only**（本票自有驱动 / 包装 / 实例记录）；无产品代码改动

## 1. 定位结论（为什么有缺口）

票面 acceptance[1] 原文要求「按矩阵的**适用格**记录主机原生触发、网络生产、接收、**客户端实际呈现**和终止……未确定格须补证或给出有依据的不适用理由」。本票适用格 applicability 全为 A：

| 格 | 适用性 | 通道 | 实现标记 | 内容 |
|---|---|---|---|---|
| entry/vfx | A | B+C | U | 入场粒子随原生演出开启/收束 |
| death/body | A | D | P | 死亡缩小/动画 |
| death/attached | A | D+E | U | 死亡生成的 crawler 身份与运动 |
| death/vfx | A | D | P | 爆炸与缩小阶段特效 |
| exit/attached | A | D+E | U | 爬行体独立末态，不能随 Boss 墓碑漏掉 |

改动前驱动只有客机复制表计数（`BossIntroBlobulordInstance.cs:1294-1357` 等价区域）、相位（:1364-1414）、"客机未跑原生 intro"（:1348-1356）三项客机证据，**客机可见的缩小 / crawler / 死亡特效零判据** ⇒ 真实缺口。

## 2. 客机通道是已实现，不是票面候选（判据建立在此之上）

- 产品在客机**重放 prefab 自己的死亡控制器**：`src/EtgMultiplayerBossDeath.cs:60-139 ReplayBossDeathShow`（白名单 `:32-49` 含 Blobulord），触发点 `src/EtgMultiplayerMod.cs:3805`（boss 死亡标志）、标志写入 `src/EtgMultiplayerWorld.cs:902`。
- 因此客机本地跑 `BlobulordDeathController.OnBossDeath → OnDeathExplosionsCR`：自建 `"Blobulord Scaler"` 父对象并把身体重挂（`decompiled/BlobulordDeathController.cs:46-48`）、逐帧 `QuantizeFloat(Lerp(1,finalScale,t),0.04)`（:67-69）、burst 从 `explosionVfx` 取 prefab（:55-57）、收尾 `bigExplosionVfx`（:72-74）、spawn 1 只 crawler 并置 `PreventAutoKillOnBossDeath`（:81-85）、最后销毁 boss 根（:87）。
- 入场：原版入场**没有粒子生成源**（`decompiled/BlobulordIntroDoer.cs` 全 80 行仅 GetComponent/WithAlpha；`decompiled/GenericIntroDoer.cs` 对 SpawnVFX/ParticleSystem/curtain 0 命中）⇒ entry/vfx 格按「有依据的不适用理由」发布，不是补通道。

## 3. 本轮新增判据（全部 append-only，A 侧断言一处未改）

### 驱动 `tests/BossIntroBlobulordInstance.cs`
- 客机 replica 绑定：从**自己** `enemyStates` 里按 `EnemyGuid == discovered GUID` 绑定 replica，并读 replica 控制器序列化成员（finalScale / explosionCount / explosionMidDelay / explosionVfx / bigExplosionVfx / crawlerGuid）作为**期望值**，不取 A 端数字。
- 客机缩小：逐帧读 replica 的父对象 `"Blobulord Scaler"` 的 localScale → `clientScaler*` + `clientShrinkSamples[]`，按 prefab 自己的 finalScale/quantization 复算残差（与 A 侧同一算法、独立行集）。
- 客机 crawler：从客机自己房间的活动敌人里按 replica 控制器 `crawlerGuid` 抓取（基线集合过滤"演出期间出现"）→ `clientCrawlerRows[]`（alive/poseFrames/onScreen/preventAutoKill/销毁）、`clientRootRetiredFrame` 后仍活着 → `clientCrawlerOutlivedRoot`。
- 客机死亡特效：`SpawnManager.SpawnVFX` postfix 在 `role=="B"` 时归属 replica 控制器自己的 prefab 列表 → `clientDeathVfxRows[]`、`clientVfxBursts`、`clientVfxBig`。
- 新判据挂在既有四个结论组（objectExists / screenVisible / peersSync / performance）内；每个未观测项都进 `unobservedItems`（判假），不折进通过。
- 票面级声明：`notApplicable[{cell:"entry/vfx",…,passClaim:false}]`、`repeatability`、`metadataStale`、`productGaps`。
- 收尾：客机 replica 的 Scaler 父对象与 crawler 在本夹具 arena 内一并释放（原版只销毁 boss 根，:87）。

### 包装 `tests/test_bossintro_blobulord_native.ps1`
- 新增客机断言：replica 绑定/控制器/crawlerGuid 解析、A↔B 身份一致（GUID/crawlerGuid/finalScale/explosionCount）、缩小初值 1 / 0.04 栅格 / 单调 / 达到 finalScale、crawler 恰 1 只且活体运动 + 视口内 + 活过 replica 根、burst 数 = explosionCount 且 big 恰 1、notApplicable 行（含 2 条依据、passClaim=false）、repeatability/metadataStale/productGaps 存在。
- 新增行数截断键：`clientShrinkRowsDropped` / `clientCrawlerRowsDropped` / `clientVfxRowsDropped`。
- 新增离线门 `-ValidateOnly`（不启动游戏、不需要产品 DLL、不写输出目录/存档）：校验记录 schema/双轴/一次性窗口、新增 acceptance 条目、驱动符号与收据键、以及 A 侧断言仍在。

### 实例记录 `tests/projectile-instances/bossintro-blobulord.json`
- append 4 条 acceptance：客机实际呈现、客机死亡特效身份、entry/vfx 不适用理由、边界登记（repeatability / metadata-stale / product-gap）。
- **未改** `fixture_health:1000`（滞后元数据，收据里以 `metadata-stale(fixture_health)` 发布）、未改 `native_status`。

## 4. 产品缺口登记（本轮不改 src，按 T3）

| slug | 文件:行 | 现状 | 最小修改建议 | 影响哪条判据 | 记法 |
|---|---|---|---|---|---|
| wire-scale-not-scaler | `src/EtgMultiplayerBosses.cs:219`（发布）/ `:506`（应用） | boss 帧 scale 取 `actor.transform.localScale.y`；而演出缩放的是自建的 `"Blobulord Scaler"` 父对象（decompiled:46-48/68-69）⇒ 该缩小**不会**走 boss 帧 wire | 发布身体世界缩放，或父对象是演出 Scaler 时发布该父对象 localScale | 仅当客机本地重放不发生时才会影响"客机可见缩小"判据 | `UNCOVERED(product-gap:wire-scale-not-scaler)`（收据 productGaps） |
| crawler-double-spawn | `src/**`（无通用新敌复刻生成：`AIActor.Spawn`/replica spawner 0 命中）+ `decompiled/BlobulordDeathController.cs:82` | 客机 crawler 只应来自本地重放；若产品也复刻 host 的 crawler，则客机出现 2 只 | 死亡演出 spawn 的关联对象要么只本地重放、要么只走复制，二者择一 | "客机可见 crawler 恰 1 只" | 实测发生才写 `UNCOVERED(product-gap:crawler-double-spawn)`（驱动已接通） |

## 5. 离线门（本轮实测）

| 门 | 命令 | 结果 |
|---|---|---|
| probe 编译 | `run_real_play_probe.ps1`（同 wrapper argv，去掉 -LaunchGame/-UserAuthorizedLive/-SaveProtectionWaived） | `COMPILE-ONLY NOT-LAUNCHED`，csc 无 error（只有既有 CS0649/CS0414 warning），exit=0 |
| 包装离线门（绿） | `test_bossintro_blobulord_native.ps1 -ValidateOnly` | `VALIDATE-OK … acceptance=20`，exit=0 |
| 负控（红一次） | 同上 `-RecordPath build/lane-81-a1/neg/record-not-admitted.json`（`native_entry.admitted=false` 的副本） | `Blobulord presentation native entry is not admitted.`，exit=1 |

## 6. 原生窗口计划（2 窗，1 GO = 1 窗 = 一轴）

```
tests/test_bossintro_blobulord_native.ps1 -ProductPath <候选DLL> -Out build/<fresh> -Measurement Motion      -Groups 1 -Seconds 90
tests/test_bossintro_blobulord_native.ps1 -ProductPath <候选DLL> -Out build/<fresh> -Measurement Performance -Groups 1 -Seconds 90
```

- 覆盖 case：`blobulord-sewer`（唯一 variant，一局一次入场 + 一次死亡）；预估 8–10 min/窗。
- 收据如实写 `UNCOVERED(repeatability: one-shot-sequence)`，不做 N≥3。

## 7. 收据 schema（native/{A,B}/projectile-instance.json，schema=1）

不变键沿用；本票新增：`clientReplicaBound/clientReplicaEntry/clientReplicaBindFrame/clientReplicaBindSeconds/clientReplicaController/clientReplicaFinalScale/clientReplicaExplosionCount/clientReplicaExplosionPrefabs/clientReplicaBigPrefab/clientReplicaCrawlerGuid/clientReplicaCrawlerEntry/clientReplicaCrawlerPrefabResolved`、`clientScalerCreated/clientScalerActorReparented/clientScalerName/clientScalerFrames/clientScalerFirstScale/clientScalerLastScale/clientScalerMinimum/clientScalerMaximum/clientScalerQuantize/clientScalerQuantizeBad/clientScalerMonotonic/clientShrinkRowsDropped/clientShrinkSampleLimit/clientShrinkSamples[]`、`clientRootRetiredFrame/clientRootRetiredSeconds`、`clientCrawlerRows[]/clientCrawlerRowsDropped/clientCrawlerRowLimit/clientCrawlerBaselineFrame/clientCrawlerBaselineActors/clientCrawlerOutlivedRoot`、`clientDeathVfxRows[]/clientVfxBursts/clientVfxBig/clientVfxRowsDropped/clientVfxRowLimit`、`notApplicable[]/repeatability/metadataStale[]/productGaps[]`。

## 8. 未覆盖 / 边界（如实）

- `UNCOVERED(repeatability: one-shot-sequence)`：序列一局只发生一次，无重复样本。
- 活体粒子计数仍不可读（fixture 参考集不含 ParticleSystemModule）——VFX 身份以 prefab 引用 + 实例 id 记录；与既有 uncovered 一致。
- 客机 crawler 与 A 端口径各自独立采样，跨端一致性由包装比对（同一时间基准=同一窗口+同帧序列）。
- 若客机未被触发重放（remove 包未带 boss 标志/走 streamedDeath），相关项进 `unobservedItems` 并判假，不当作通过。
- 性能轴与正确性分开测：本票不改时间轴、不删特效；Performance 窗只取同 case 的 p50/p95/p99/max、>50ms/>100ms 帧与 GC。

## 10. patchHash recipe（唯一口径，sisyphus 2026-10-24 裁定）

- **唯一口径**：`git diff --binary <base>..HEAD -- src tests | sha256sum`（`--binary` 必须有；路径限定 `src tests` 必须有）。
- 本轮值：`6163d322e6234475ebdd25f65842ec0eed0d9c7bf286719a5ddbd81bcf8393fc` / **64,998 B**（base `6d5293b`，代码提交 `5836943`）。
- **不要**用 `git diff <base> HEAD`（无 `--binary`、无 `-- src tests`）：它把 `docs/**` 也算进去，本轮会得到 `c7e250c4…` / 75,000 B；两者不是等价写法，口径不同即错。
- 推论：patchHash 只绑定 `src tests` 的字节 ⇒ 文档补充不改变 patchHash，但会改变 commit SHA。因此**报告类补充一律放单独 docs-only 提交**，不动已送签的代码提交对象。

## 9. 清理

本轮 `build/lane-81-a1/` 下仅离线门临时产物（compile-only 运行目录、负控副本与日志），交付前删除；保留 `PLAN-81.md`（计划交付物）。
