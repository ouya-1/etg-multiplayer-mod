# #91 pilot：真实专属 boss 房「门口集结」收口（2026-10-24）

范围：tests-only pilot（Wallmonger / HOLLOW，后转 floor2 目标）。四窗：gob3e8（w1 arena）、gob3f8、gob3fb、gob3fc。**不写「夹具可用」**；只写「输入校验通过 + floor1-3 通路证明 + pilot 已接管但钉房未成立」。

## 1. 已证明

1. **真实专属房由产品生成**：gob3fa floor1-3 fingerprint A==B（F0596608 / 268572BE / 5EC59177，dungeonSha 各自相等）；gob3fb floor4 到达（`tt_catacombs`、FB04C60D、DAE88498…、A==B，`result.json PASS`）。抽样表 `build/lane-91-a1/room-fingerprint-evidence.tsv`。
2. **门厅集结（产品 C8）在真实房成立**：floor1-3 `{A,B}-boss-assembly-{1,2,3}.json` 全 `passed=true present=2/2 required=2 acks=3 boardingsApplied=1/2/3`；floor4 gather 失败（见 2）。
3. **pilot 已接管（gob3fc，Lead 逐字读产物）**：`cycle-1/A/room-plan.json`（guid=df123190… name=BulletKingRoom01 38x27 placed 2）、`A|B/room-entry/*.json`（2,882/2,850 B）、`A/projectile-instance.json`（canonical 布局）；A 收据 `cameraView=room`、`pinned=true pinnedName=DemonWallRoom01 pinnedGuid=d5b49051-…`、`resolveHow=tileset=CATACOMBGEON rooms=4 bestPlacedHits=1`、`audited=true fingerprintEqual=true placedBossCount=1`。
4. **sidecar 修法有效**：pilot 以 `StartCoroutine` 与 floor-progression 并行（`RealPlayProbe.cs:1733` 之前），产物齐全。

## 2. 卡点（单点）

- **armWrites=0 ⇒ 钉房从未成立**：旧判据只在 `BestGenerationDungeonPrefab.tileIndices.tilesetId == 目标 tileset` 时 arm，而消费 pin 的那次生成在该帧 prefab 尚未就位 ⇒ 目标层窗口永远 false；floor1-3 按设计不 arm，floor4 又错过。
- **自我否定（必须写进票面）**：gob3fc 的 `audited=true/fingerprintEqual=true` 是**巧合** —— seed 892748981 的默认 Hollow boss 恰好就是 `DemonWallRoom01`；**不能当作“钉房成功”**。判成功标准：**`armWrites ≥ 1` 且生成房/boss GUID == 钉住的（floor2 应为 Beholster、≠ MeduziRoom01）**；`fingerprintEqual` 单独不算。
- **gather 在 floor4 报 `INVALID(boss-assembly:gate-unavailable)`**（gate=null,door=null）：目标层真问题；非目标层的同类失败已改为 `skipped=not-target-floor reason=gate-unavailable`，不再算 problem。

## 3. 三条运行时仪器缺口

1. **日志缺失（FI-021 家族）**：产物齐全但 `WALLMONGER-ROOM` 行 0 命中 ⇒ 驱动日志只进 trace，未进 `player.log`；已加 `LogBoth`（trace + `Logger.LogInfo`）。
2. **自证只在 `-ValidateOnly` 回显**：`fullrunAssertBypassed / targetFloor / skipped / dualMode` 是源码字符串检查，`wrapper-result.json` 不回显运行时状态。
3. **预算字段曾不一致**：`result.json` 记 `floorProgression=false/5/300` 而 launch argv 是 `true/4/120`；FIX5 起改为 pilot 下 `true/targetFloor/120`。

## 4. 修法（已提交，待编译）

- arm 窗口：**目标层前一层起**（`currentFloor >= targetFloor-1`），首次写入 `LogBoth("arm-first currentFloor=…")`，`armWrites` 继续计数（`3cfa70c`）。
- 目标层/房间可配：`-TargetFloor`（默认 2）、`-BossRoomHint`（默认 Beholster）、tileset 映射按层；helper 加房名 hint 回退。
- `skipped=not-target-floor` 硬标志：非目标层每层一行（floor1 必现）。
- 预算：`-Seconds 600 -TimeoutSeconds 700`，阶段 gather 180/intro 120/kill 180（合计 480≤600）。
- 观测条件：`-CameraView room`；收据三字段 `cameraView/cameraBasis/cameraDeniedReason` + viewport 四字段 + 四阶段截图。
- 无条件 `PROBE-DISPATCH bossRoomEntry=… floorProgression=… probeReady=…` 行（`RealPlayProbe.cs:1558-1565`），任何窗都可见。

## 5. 票面口径（#91 / #315）

- 输入校验通过（`-ValidateOnly status=VALID`，六项自证；argv 含 `600`、双模式白名单）。
- **floor1-3 通路证明成立**；**floor4 pilot 已接管但钉房未成立（armWrites=0）**；floor2 Beholster 目标窗未开。
- 机器层：`INVALID(pilot:room-not-pinned | boss-assembly:gate-unavailable)`；产品层无评级；性能轴 `UNOBSERVED(performance-axis:not-run-this-batch)`。
- `#91` 白名单例外：pilot 需要 floor-progression 作推进执行者，`etgm-boss-room-entry` 负责钉房/集结/入场/击杀；独立 gate、互不改状态，**仅对 pilot 生效**（FI-020）。
- FI：FI-016 writeRead 口径、FI-017 cameraView 测试身份、FI-018 dungeonSha 禁跨窗、FI-019 patchHash vs 文件 sha、FI-020 白名单、FI-021 驱动日志双通道。
# FIX9-FIX11 与最终卡点

已证明：真实专属房 floor1-3 生成 + 双端 fingerprint 一致（F0596608/268572BE/5EC59177，六窗逐字相同）；门厅集结 boardingsApplied=1/2/3；descend 传输（transport=descend:warp-elevator，FindRunElevator+WarpToPoint 站台）；收据五项 transport/normalRoomsCleared=0/floor1BossDefeated=false/targetFloor=2/cameraView=room；startFloorGuard（>1 才判，==1 允许）；PROBE-DISPATCH frame=1；F2 负控 PASS（占锁 30009ms、无 out、无 wrapper-result.json、nonce 可复用）。

卡住点：BOSS-SELECT 读房名的时机比 READY native floor N 早 3.3-3.6 s，读到空值，且旧逻辑把空值判成 INVALID(fixture:seed-baseline-diverged) 而非 UNOBSERVED(fixture:boss-select-not-ready)。种子未变的反证：同 seed 892748981 下 floor2 268572BE 在 gob3fa/gob3fb/gob3fc/gob3fd/gob3fh/gob3fi 六窗逐字相同；t=19.05 actual=- 之后 t=42.18 floorCounter=2、t=42.62 FLOOR 2 268572BE 23 tt5。

FIX11（代码修复合入、不排窗）：①就绪门绑真事件②空读取记 UNOBSERVED(fixture:boss-select-not-ready) ③floor1 支路同处理 ④真就绪后仍空 ⇒ INVALID(fixture:boss-select-read-path)。依令停窗记 ABORTED_BY_ORDER。pilot 收口：卡住了，不排新窗。

## 收口裁决（Lead，原文）

**终态：卡住了。夹具缺陷，不是产品结论。**

**已证明（可用）**：真实专属房 floor1-3 生成 + **双端 fingerprint 一致**（F0596608 / 268572BE，六窗逐字相同）+ 门厅集结（phase=2 present=2/2 acks=3 boardings=1/2/3 peerPassed=True）+ **descend 原生传输** + 收据五项 + startFloorGuard + PROBE-DISPATCH frame=1 + **F2 负控 PASS**。

**卡住点**：读房名**比 READY native floor N 早 3.3–3.6 s**，四次读取全 name=-；FIX11 已改成 UNOBSERVED(fixture:boss-select-not-ready) / INVALID(fixture:boss-select-read-path)，**但未再开窗验证 ⇒ 按「已修未验证」记**。

**烧窗数：7**（gob3f8/fa/fb/fc/fd/fh/fi）；**钉房未证明 —— 判据链一步都没走完**。

**#91 保持 lane-blocked、不写通过**；**#315 记 pilot 卡住与上述清单**。

**操作事故（如实记录）**：误用空内容 write 截断本文档（0 B）→ 立即 git checkout -- 从 HEAD 恢复（5,934 B）→ 改追加并核对字节 → 最终内容完整（6,829 B / sha256 0d387806…3bfd）。
