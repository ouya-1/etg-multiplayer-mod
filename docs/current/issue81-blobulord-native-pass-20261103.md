# #81 Blobulord 原生双端整窗通过（2026-11-03）

关联 [#81](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/81)、
[#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332)。

## 撤回上一轮的 PASS

上一轮我读的是 `native81-c23-20261103-224753/native/result.json`（`status=PASS`），
据此写了 `evidence-81/c23-pass-summary.json`。同一窗的 `case-result.json` 是
**`FAIL_NATIVE`**，wrapper 抛的是：

```
The client never bound its own replica of the boss from its own enemyStates table.
```

`native/result.json` 只说明两个进程正常跑完，不说明 wrapper 的判据。该证据文件已删除，
PASS 声明作废。同类失误在 `-c24`（还叠加了 `$(Get-Date)` 被 shell 展开，输出目录被拼成
`build/native81-c24-`）与 `-c25` 各复现一次。

## 三处判据缺陷

| 缺陷 | 修法 |
| --- | --- |
| 发布的 `clientReplicaBound` / `clientReplicaController` 读**评估时刻**的活对象；客机副本在演出结束时随 root 退休，评估时是 Unity 伪造 null，于是 `BindFrame=1557` 绑过的副本被判成没绑 | 改读绑定点快照（`BindFrame >= 0 && Entry 非空`、`ReplicaHadDeathController`），与文件内既有判据同一口径 |
| `CaptureBossIntroBlobulordInFire` 的头门读**主机** crawler 列表，客机恒 0 ⇒ 协程静默 `yield break`，一张图都不请求 | 按角色分派断言源；`client-death` 前等客机 crawler 出现（上限 30 帧） |
| 一条 `BossIntroBlobulordCheck(true, ...)` 的 N/A 判据——常量真，不携带证据 | 删除。独立核验判 `refuted`：「The client-side replacement is not an assertion of the observed facts — it is an unconditional pass」 |

第三条是本轮唯一被独立核验推翻的自有结论。它的事实（crawler 没被 `BossKillCam` 的 kill 循环带走）
已由「每只观测到的 crawler 都活着」与「活过副本 root 退休」两条判据直接断言，不需要第三条恒真项。

## 一条对客机不适用的 wrapper 断言

`PreventAutoKillOnBossDeath` 的唯一读取方是 `decompiled/BossKillCam.cs:282/291`：
取 `currentRoom.GetActiveEnemies()` 后击杀没设该标志的敌人。客机副本不经 `ConfigureOnPlacement`，
从不进房间活跃表（本窗客机 `roomActive=0`），那条 kill 循环扫不到它 —— 客机 crawler 未设该标志
是**正确的**。wrapper 去掉客机侧这一项，主机侧断言（`:206`）保留。

## 窗口 `native81-c26-20261103-230601`

候选 `local/issue4-20261103-225639052-45caaf90`（`stage=compiled`，`head=af0a4278`），两个真实 `EtG.exe`。

```
wrapper = NATIVE_OBSERVED_REVIEW_REQUIRED   runnerStatus = PASS   childExit = 0   error = ""
A: passed=True checks=68 false=0 unobserved=0
B: passed=True checks=28 false=0 unobserved=0
```

| 项 | 主机 A | 客机 B |
| --- | --- | --- |
| 入场相位 | 6 个相位行 | `bossFrames` 读到 5 个（706 帧） |
| 缩放器 | `1.0 → 0.2`，4788 帧，`QuantizeBad=0` | `1.0 → 0.2`，205 帧，`QuantizeBad=0` |
| 死亡 VFX | 25 次 + 1 次大爆炸，均为 prefab 自身 | 25 次 + 1 次大爆炸 |
| crawler | 存活 4539 帧、屏内 4517、活过 root | 存活 4534 帧、屏内 4534、活过 root（`root retired@2630`） |
| 血条 / boss card | `active@2911 → retired@3718`、`Bosscard_UI_Temp` | 不适用（血条由主机注册） |
| 截图 | 3 张真实 PNG | 13 张真实 PNG |

性能：A p50 16.58 / p95 19.67 / p99 21.96 / max 95.17 ms；B p50 16.57 / p95 19.83 / p99 23.40 / max 86.62 ms。

独立核验（Opus）：Claim 2/3/4 `confirmed`；Claim 1 的「删除」部分 `unverifiable`（核验者无 shell，
看不到 diff），但其替代事实（两条存活判据仍在）`confirmed`，且核验者确认当前树已无任何
`Check(true` 形态。删除本身由我方的 `git diff` 直接可证。

## 勾选

- **子项 2「死亡缩小/爬行体」勾**：两端绑定同一 prefab、同一 `crawlerGuid=d1c9781f…`，
  各自跑出 0.04 量化的 `1.0 → 0.2` 收缩，crawler 在两端都是活体且活过各自 root 退休。
- **子项 1「入场粒子」不勾**：`BlobulordIntroDoer` 与 `GenericIntroDoer` 都不产生粒子，
  客机按 `entry/vfx: no-native-particle-source` 记 N/A。这一格没有可判的粒子事实，不勾。

## 仍未覆盖

房间 `Entered -> TriggerSequence` 原生触发路径（arena 无 boss 触发区）、N3 转阶段相位（票面标 U/U）、
C 通道子对象 / 0xAD 子精灵（`BlobulordIntroDoer` 不在 `HasMirroredBossChildren`）、
退场环境/灯光/后处理复原（N4/N5 该三格 U/U）、死亡演出粒子系统的实时粒子数
（`ParticleSystemModule` 不在夹具引用集内）。

## 清理

本轮原生窗口五个（`-c20` 85 MB、`-c23` 88 MB、`-c24-` 89 MB、`-c25` 89 MB、`-c26` 89 MB）
与两个 runner 中间目录已删除（另删两个 10-18 的旧窗口，各 60 MB）。
`build/` 29396 MB → 28629 MB（本轮五个窗 + 两个 runner 中间目录，共约 645 MB；两个旧窗口不计入本轮范围）。

`local/` **本轮未清理**：`tools/prune_local.ps1 -Before 2026-11-04` 在盘点阶段即
`status=BLOCKED`，拒绝原因是 `local/prune-execution-synthetic-20261011-211-128949-8`
是重解析点（该路径现已不存在）。按规则不换方式、不自造删除脚本，记 BLOCKED。
待删候选 `local/issue4-20261103-205425647-26a0eaa9`（上一窗候选，已被取代）。
