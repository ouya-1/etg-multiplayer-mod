# P 轮（2026-10-19/20）：#238 live-like 受控夹具（2 链锤错峰 + 客机移动）与旧候选回归臂

## 结论（三句话）

1. **live-like 夹具已建成并跑通**：2 只真实 GunNut_Chain 错峰 2.2s、各 10 次真实 GunNutSpin1（合计 20 攻、90s），
   客机在攻击窗口内持续移动（主机静止作对照），双端各 25/27 项原生检查全过、280 个非零 worldId 全部
   received=created、客机 unbound=0、客机本地施放 0 次（`rootsSeen=0`）。
2. **当前候选未复现 #238 攻击期卡顿**：主臂 20 攻/90s，攻击窗 >150ms=0、>250ms=0，无 >100ms 非 GC 帧；
   detector 裁决 **NOT_REPRODUCED**（strict=0、anchors=0）。
3. **旧候选（0459FEF7, pre-M）在同一 live-like 夹具下同样 NOT_REPRODUCED**（max≈105ms），而它在
   180s 本地双开 NativeFloorProgression 的旧证据里是 REPRODUCED（strict=17、周期 6.63s、host=0）。
   ⇒ **live-like 90s 夹具不是 #238 live 三连的充分复现条件**；旧现象需要"整层推进/长时间/本地双开"一类条件，
   本轮不宣称修复、不关票。**#238 保持 open**。

## 本轮范围与目标

- 承接 #238 N/O 轮：O 轮已把周期性整堆 GC（~2.4s/110–135ms）定为引擎/环境基线；剩余未覆盖项是
  **live 场景的 450/250/250 三连**与**客机运动跟随**。
- 本轮目标：把受控夹具扩到 live-like（多敌人错峰 + 客机移动），判定能否复现三连；若复现立即定位，
  不复现则记录分布与"live-like 仍不足"的证据边界。
- 预算约定 ≤2 次原生跑；实际因 **3 次 harness 缺陷**共启动 5 次、2 次有效（见下表），如实记录。

## 夹具设计（tests/RealPlayChainGunnerInstance.cs, live 入口）

- instance id `chaingunner-chain-spin-live`（新 JSON `tests/projectile-instances/chaingunner-chain-spin-live.json`），
  `actors=2`、`per_actor_attacks=10`、`stagger_seconds=2.2`、`attacks=20`、`seconds=90`、`fixture_health=20`，
  旧单敌用例 `chaingunner-chain-spin` 与其证据格式保持原样（默认 actors=1、无移动）。
- 两只敌人都由运行时 `EnemyDatabase` 配置 selector 解析出的**真实 prefab** 生成（不是替身），各自独立
  `AIBulletBank`/行为克隆，攻击根仍是 prefab 自己的 `GunNutSpin1` selector，节奏仍由 prefab `Cooldown` 决定；
  第二只置 `IgnoreForRoomClear=true` 以保持原版 `CanThrowBolas` 门自然打开（不伪造房间门/past 门）。
- 客机移动：仅 B 端本地玩家，phase2 observers-ready 后到"最后一次攻击开始"之间用 **native 输入通路**
  （`player.usingForcedInput/forcedInput`）沿矩形 waypoint 走，tail 立即清输入并停止采样；
  主机玩家保持静止作为对照（`hostStatic=true`，host movement 表可 0 行）。
- host 瞄准：host 没有客机 PlayerController，用产品自己的 `Peer.netPos` 经 `AIBulletBank.FixedPlayerPosition`
  注入目标（`targetSource=fixedClientPose`，无姿态时回退 host 自身）。**这是人工喂 aim，不是自然 AI 选目标**，
  已写进证据 boundary；每次攻击记录 `targetKind=client|host`、目标坐标与距离。
- 新增证据：`chaingunner-movement.tsv`（role/source/seconds/x/y/speed/inputActive/hasPos/segment/attackOrdinal/
  distanceToAnchor）、`attacks[].actorId`、`perActorAttacksCompleted`、`remoteCreated/remoteReceived/Delta`、
  `remoteUnbound`、`localRootsObserved`、replica 冻结指标、`attackTargets` 汇总；A 端写
  `chaingunner-attacks-A.tsv`（含 M/A/W 与 worldIds），B 端读后 join，clock join residual 一并发布。

## 入口接线与离线护栏（tests/）

- `tests/run_real_play_probe.ps1`：新增 `-ProjectileActors/-ProjectilePerActorAttacks/-ProjectileStaggerSeconds/
  -ProjectileClientMove`，白名单只加 live id，旧 argv 一字节不变。
- `tests/test_chaingunner_chain_spin_live_native.ps1`（新 wrapper）：双端 20 攻/每 actor 10、A rootsSeen=20、
  280 worldId、B received=created=280/unbound=0/rootsSeen=0、movement 攻击窗>0 且 tail=0、GC 分离统计；
  legacy 臂 `-LegacyArm -LegacyCandidateManifest` 只放宽客机计数类断言（attacks 与 primary 表仍硬判）。
- `tests/test_chaingunner_chain_spin_live_options.ps1`（新，172 checks）与旧 `..._options.ps1`（129 checks）全绿。
- `tests/verify_chaingunner_live_evidence.py`（新 verifier）：不启动游戏即可校验一次 run 的硬门禁 +
  driver/probe 反射成员静态守卫（错名/访问器类型不符会被拦），main/legacy 两种模式。
- `tests/analyze_chaingunner_frames.py`：新增 live 规则 `238-chain-gunner-live-v1`（重叠窗口按最早 start 唯一归属、
  actors/movement/gcFrames 辅助块），**旧 run4 输出 JSON/TXT 逐字节不变**（golden diff 已验证）。
- `tests/RealPlayProjectileInstanceArena.cs`：Admission 只加 live id 一行。

## 五轮原生启动（如实记录）

| # | run | 结果 | 说明 |
| --- | --- | --- | --- |
| 1 | `build/238-live-p1-main-20261020-0007` | FAIL_NATIVE | wrapper 把 `uncovered=null` 当非空（@($null).Count==1）；另 host 静止 0 行 movement 被硬判 |
| 2 | `build/238-live-p2-main-20261020-0015` | FAIL_NATIVE | driver live 路径反射名笔误（`ChainGunnerObserverDeferredInstalled` 少 `Governor`）+ status 访问器用错 |
| 3 | `build/238-live-p3-main-20261020-0032` | **PASS（有效主臂）** | 20 攻、A roots 20、280 worldId、B received=created=280、unbound=0、rootsSeen=0 |
| 4 | `build/238-live-p4-legacy-20261020-0040` | FAIL_NATIVE | 旧候选 ~300fps×90s 超 cross-table 20000 行容量（frameDrops A3209/B4913） |
| 5 | `build/238-live-p5-legacy-20261020-0042` | **PASS（有效 legacy 诊断）** | frameDrops 0；capacity 修正为 65536 |

前三次 harness 缺陷均已定位到具体行并修复，且每次都补了**离线护栏**（options 断言、verifier、静态反射守卫），
避免同类问题再次进入 native。后两次失败分别来自容量与路径比较，也已各自冻结记录。

## 冻结链（全部保留，不清）

- v4 `3C1AAF65…`（O 轮前基线）、o1 `A40C5440…`（GC 诊断）、P1 `9699DC81…`、P2 `60470740…`、
  P3 `723B6249…`、P4 `7FA7A2E3…`、P5 `6092E73A…`（最终有效冻结）。
- 产品：主候选 `9D2FA938…B11CE7`（4006400B）；legacy 回归候选 `0459FEF7…4A1F7E`（3933184B，
  派生 admission manifest `38DC108F…2C064`，读 `build/native237-floors-clean5b` 只读输入）。
- 最终输入 SHA：driver `239CECC3…F780D6`、probe `982C7183…5A4DB`、live JSON `6A95F0A3…61E00E`、
  wrapper `DD7A4310…AB6A47`、options `53CD2734…B806C`、analyzer `39C34F7E…25948`、
  runner `489446F6…E44D`、arena `CFFE11D1…B5F621E`、verifier `99EAF97D…C6CAD4`、build_and_run `D2DC93E5…`。

## 结果（两个有效 run，同一 detector BC0981C0）

| run | 裁决 | client strict 簇 | anchors≥350 | attack >100ms（GC/非GC） | >150ms | >250ms |
| --- | --- | --- | --- | --- | --- | --- |
| main run1c（当前候选） | NOT_REPRODUCED | 0 | 0 | A 18 (18/0)、B 26 (26/0) | 0 | 0 |
| legacy P5（旧候选 0459） | NOT_REPRODUCED | 0 | 0 | A 1 (1/0)、B 4 (4/0) | 0 | 0 |
| clean5b 历史（180s 本地双开） | REPRODUCED | 17 | 25–26 | client 129（72 非 GC） | 有 | 有（p50 447.9ms 锚点） |

- 移动跟随：主臂 B 端 movement 采样 8496 行/legacy 10889 行，tail 输入 0；A 端 host 静止 0 行（契约允许）。
- 旧 bug 残留探针：两端 `localRootsObserved` 客机 =0、`remoteCreated==remoteReceived==280`、
  冻结副本未被本地重跑（client roots=0），说明"客机冻结副本仍在本地跑链锤"这一旧行为在当前候选与旧候选的
  live-like 夹具下都未出现。
- GC 分离：所有 >100ms 帧均为 GC 同帧；无 >100ms 非 GC 帧 ⇒ 本轮仍未出现"非 GC 的攻击期长帧"。

## 判定与边界

1. **live-like（2 敌人 + 客机移动 + 90s）不构成 #238 live 三连的复现条件**：即使换回旧候选 0459FEF7，
   在同一夹具下也不复现；旧 REPRODUCED 证据来自 180s 本地双开整层推进，条件明显不同。
2. 因此本轮**不做产品修复**、不宣称 #238 已修；攻击期卡顿一项仍为"未通过/未定位"。
3. 客机运动跟随：本夹具只覆盖"攻击窗口内持续移动 + 主机静止"，未覆盖双端同时运动、跳跃/翻滚、
   换房间等 live 行为，仍属部分覆盖。
4. 未覆盖的新线索：若要继续复现，需要与 clean5b 对齐的条件（≥180s、整层推进/多房间、本地双开、
   旧候选 pre-M 与当前候选对照），这是一份**新的夹具工作**，不在本轮范围，也不作为后续前置条件。
5. 本轮 5 次启动中 3 次是 harness 缺陷（已修 + 加护栏），不构成产品失败，也不改变任何验收结论。

## 清理

- 5 个 run 目录共 440MB（含 native 游戏副本）：把 frame-times/cross/create/movement/attacks/realplay/
  player.log 复制到各 run 的 `evidence/` 后删除 native 与 formal-save-backup，合计降到 **95MB**
  （p1 18MB、p2 19MB、p3 19MB、p4 19MB、p5 20MB）。
- 6 个 freeze 目录各约 1MB 保留（身份）。
- 旧 `build/native237-floors-clean5b` 只读证据未动。

## 产物索引

- 夹具/入口：`tests/RealPlayChainGunnerInstance.cs`、`tests/projectile-instances/chaingunner-chain-spin-live.json`、
  `tests/test_chaingunner_chain_spin_live_native.ps1`、`tests/test_chaingunner_chain_spin_live_options.ps1`、
  `tests/verify_chaingunner_live_evidence.py`、`tests/analyze_chaingunner_frames.py`（追加）、
  `tests/run_real_play_probe.ps1`（追加）、`tests/RealPlayProjectileInstanceArena.cs`（一行准入）。
- 证据：`build/238-live-p3-main-20261020-0032`（有效主臂）、`build/238-live-p5-legacy-20261020-0042`
  （有效 legacy 诊断）、以及 3 个 harness 失败 run（保留作缺陷记录）。
- 只读报告：`local/238-p-c/report.md`（旧三连非 GC 的独立复算与判据）、`local/238-p-b/`（B 的接线/verifier 记录）。
