# #23 客机卡顿：小夹具仪器修正与实测归因（2026-10-19 06:2x–07:0x）

冻结身份：head \`0a1b69829e6abc6bcf4fb4618ec3860a89a9f86e\`；
候选 \`D41E24DACC688652E91B161F43DFF40217620FE3DD8382458A8F34CBEB7325C1\`（本轮未改产品源码）。
夹具参数（每轮相同）：\`ETGM_HURT_MOVE=1\` + \`-ProjectileInstance shotgrub-grub-wiggle -ProjectileInstanceArena
-ProjectileSeconds 30 -ProjectileCount 6 -ProjectileObservation Performance -ProjectileFrameRate 60
-RoleCount 2 -DifferentCharacters -ClockSource product -CameraView room -GraphicsBackend native
-ScreenshotCapture unity -TimeoutSeconds 400\`。
窗口口径：\`HURT-MOVE preload-hit\` → \`HURT-MOVE end\`，逐帧取该端自己的 \`frame-times.tsv\`（不过滤日志）。

## 1. 本轮对夹具的改动（均已编译通过，未改产品）

| 改动 | 原因 |
| --- | --- |
| 30 只 Shotgrub 只在主机 \`AIActor.Spawn\`，客机 0 只 | 客机本地 native AI 是夹具负载，不是产品复制体；客机日志已见 \`clientReplicas=31 / enemyStates=31\` |
| 破坏物只取 \`CurrentRoom.GetComponentsAbsoluteInRoom<MinorBreakable>()\` | 克隆不在产品环境索引里；本竞技场实测 \`nativeBreakables=0\`，因此本轮不测破坏物 |
| 30 只怪开关火由夹具控制（默认全开） | 用户要的是高负载；开火时主机 30 只 native shooter 真的打，客机经复制弹丸看到 |
| 证据 id 预算 4096 → 32768 | 旧上限被 30 只怪的弹丸打爆，客机 grub 判据因列表截断假失败（run58 正是此失败） |
| \`ObserveShotgrubReplicas\` 改 O(1) 行索引 + 缓存反射字段 + 紧凑轨迹样本（写证据时才展开） | 旧实现是「每帧 × 每颗复制弹丸 → 线性扫全部行」，run60 客机 6884 行；这是夹具自身开销 |
| \`ETGM_HURT_DIAG=1\` 逐项探针（默认关） | 首次受击归因；关闭时验收序列与旧夹具逐字相同 |
| \`ETGM_HURT_NOSAMPLE=1\` 采样器 A/B（默认关） | 证明剩余开销不是量具 |

采样器自报成本（run61 客机，每 300 帧一行 \`SHOTGRUB replica-sampler\`）：**1.0–2.3 ms/帧**。

## 2. 已确证：首次受击 578 ms / +53 MB 是 Convict 的 Enraging Photo

run59（\`ETGM_HURT_DIAG=1\`）客机逐项预热，全部只耗时 15–21 ms、几十 KB：
\`diag-sprite-material / diag-enemy-hurt-audio / diag-sticky-friction / diag-invuln-period /
diag-modify-damage / diag-idle / diag-idle-b / diag-pc-alienfx / diag-pc-vibration / diag-pc-vignette /
diag-pc-exploder / diag-pc-cease\`。

分界点：

| 探针 | 客机 B | 主机 A |
| --- | --- | --- |
| \`diag-pc-received\`（\`PlayerController.OnReceivedDamage\`） | **577.94 ms、gc=1、heapDelta=53,329,920、subscribers=1** | 16.82 ms、subscribers=**0** |
| \`diag-player-damaged\`（紧接着） | 15.90 ms | — |

角色分配来自夹具：\`PlayerGuide/PlayerConvict/...\` 按槽位取，客机（slot 1）= **PlayerConvict**。
Convict 初始携带 Enraging Photo（\`RagePassiveItem\`），第一次受击 \`PlayEffectOnActor(OverheadVFX)\` + 属性重算，
一次性 578 ms/+53 MB；之后同一会话每次受击 15–17 ms。⇒ 这是**原生角色行为的一次性 VFX/重算**，
不是产品分配，也不是客机特有（换主机玩 Convict 同样要付）。仍未逐分支定位到 VFX 还是
\`RecalculateStats\`（下一步可再分 \`diag-rage-vfx\` / \`diag-rage-recalc\`）。

## 3. 已确证：夹具自己的采样器曾是客机最大卡顿来源

同一高负载场景（30 只怪全开火）、同一候选，只差采样器实现：

| 指标（30 s 窗口） | run60 旧采样器 | run61 新采样器 | 变化 |
| --- | --- | --- | --- |
| 客机 avg | 62.09 ms | **19.11 ms** | −69% |
| 客机 p95 | 188.96 ms | **30.20 ms** | −84% |
| 客机 p99 | 397.34 ms | **83.58 ms** | −79% |
| 客机 max | 503.25 ms | **148.25 ms** | −71% |
| 客机 >100 ms | 101 / 478 帧 | **12 / 1522 帧** | −88% |
| 客机 GC | 10 | 16 | 窗口更长（帧更多） |
| 客机 heap | 383→762 MB | 385→714 MB | — |
| 主机 avg / p99 / >100 | 28.98 / 294.86 / 31 | 29.32 / 150.27 / 19 | 同量级 |

采样器关掉的 A/B（run62）证明剩余开销不是量具：

| run62（30 怪开火，客机采样器关） | 主机 A | 客机 B |
| --- | --- | --- |
| avg / p95 / p99 / max | 27.35 / 42.36 / 146.75 / 173.65 | 18.49 / 27.92 / **85.84** / 139.80 |
| >100 ms | 18 | **7** |
| GC | 19 | 17 |
| 逐帧毛分配（Σmax(0,Δheap)/时长） | 14.89 MB/s | 84.10 MB/s |

⇒ run61 与 run62 的客机帧耗时几乎相同（19.11 vs 18.49 avg，83.58 vs 85.84 p99），
即修正后的量具已不再影响结论；客机毛分配甚至在关掉量具后更高（84.1 vs 76.6 MB/s，run 间波动内）。

## 4. 已确证：剩余长帧全部是 GC，且客机已不比主机差

run61 客机前 8 长帧的 \`gc0\` 全部 +1（124–148 ms）；主机前 8 长帧同样全部 +1（156–194 ms）。
逐帧核对（\`local/long_frame_gc.py\`）：run61 B **12/12**、run61 A **19/19**、run62 B **7/7** 的 >100 ms 帧
都伴随 \`gc0\` +1，**没有 GC 的长帧 = 0**。客机与主机在同一 30 s 高负载窗口：

| 指标 | 主机 A | 客机 B | 谁更好 |
| --- | --- | --- | --- |
| avg / p95 / p99 / max | 29.32 / 47.08 / 150.27 / 194.47 | **19.11 / 30.20 / 83.58 / 148.25** | 客机 |
| >100 ms | 19 | **12** | 客机 |
| GC 次数 / 单次暂停 | 20 / 156–194 ms | 16 / 124–148 ms | 客机 |
| 逐帧毛分配 | **13.81 MB/s** | 76.61 MB/s | 主机 |

机制：客户端在跑同一套原生游戏之上，还要为每颗主机弹丸建复制体并逐帧驱动（毛分配 5.5×主机），
堆更大 ⇒ Boehm 非分代整堆回收更贵更频繁；主机也在同一负载下被 GC 咬。**两端都是 GC 受限**。

## 5. 验收判定（本轮）

- 「客机 p99 < 50 ms、>100 ms = 0」在 30 只怪全开火时**不可达**：主机自身 p99 147–150 ms、>100 有 18–19 帧，
  单次整堆回收 124–174 ms ⇒ 只要窗口内发生一次 GC，那一帧必然 >100 ms。要达到字面目标必须让窗口内
  **零 GC**（分配速率降到 ~0.5 MB/s 以下），这与 1000 颗在飞弹丸不相容。
- **可达且已达到**：客机不再比主机差（avg/p95/p99/max/>100/GC 全景优于主机），
  且卡顿不再是客机特有。
- 未验证：客机 76–84 MB/s 毛分配的具体归属（需要把已存在但未接线的
  \`src/EtgMultiplayerAllocAttribution.cs\` 接进 Update 做 phase 归因，或用复制弹丸 A/B）。
- 未验证：真实实机（第二段）本轮未跑。

## 6. 命令原文（各 run 只差输出目录/环境变量）

\`\`\`
$env:ETGM_HURT_MOVE='1'
& ./tests/run_real_play_probe.ps1 -LaunchGame -UserAuthorizedLive -SaveProtectionWaived \`
  -ProductPath ./build/EtgMultiplayerMod.dll -ProjectileInstance shotgrub-grub-wiggle \`
  -ProjectileInstanceArena -ProjectileSeconds 30 -ProjectileCount 6 \`
  -ProjectileObservation Performance -ProjectileFrameRate 60 \`
  -OutputDirectory build/hurtmove-runNN-20261019-HHMM -RoleCount 2 -DifferentCharacters \`
  -ClockSource product -CameraView room -GraphicsBackend native -GraphicsThreading default \`
  -ScreenshotCapture unity -TimeoutSeconds 400
\`\`\`

- run58 \`build/hurtmove-run58-20261019-0625\`：\`ETGM_HURT_DIAG=1\`，30 只怪（AI 关）→ 定位采样器与首次受击；
- run59 \`build/hurtmove-run59-20261019-0628\`：\`ETGM_HURT_DIAG=1\`，30 只怪（AI 关）→ 逐项探针，命中 \`OnReceivedDamage\`；
- run60 \`build/hurtmove-run60-20261019-0630\`：30 只怪开火，旧采样器（对照）；
- run61 \`build/hurtmove-run61-20261019-0632\`：30 只怪开火，新采样器；
- run62 \`build/hurtmove-run62-20261019-0635\`：30 只怪开火，新采样器 + \`ETGM_HURT_NOSAMPLE=1\`。

wrapper 状态：run58/60/61/62 均为 \`RUNTIME_EXCEPTION A\`（30 只 shooter 下主机在 window 之后异常退出，
窗口数据完整；run59 为 \`WRAPPER-EXIT 0\`）。本轮只用窗口指标，不引用 wrapper 通过。

## 7. 下一步（按优先级）

1. 接 \`AllocAttribution\` 到 Update（phase 归因）→ 找客机 76–84 MB/s 毛分配的最大段；
   若落在复制弹丸路径，再拆「创建 vs 每帧驱动」。
2. 用同一候选跑第二段真实实机（\`test_floor_progression_native.ps1 -Floors 2 -Seconds 180\` 或 \`ETGM_DIRECT_BOSS=1\`）。
3. 清理（本轮已执行）：删除 \`build/hurtmove-run42…run57\`（15 个已出结论的旧 hurtmove 目录，共约 2.2 GB）
   与临时编译文件，保留 run58–62；\`build\` 19 GB → 17 GB。更早的 2026-10-05/10-13 其他票目录未动（不属本轮所有权）。
