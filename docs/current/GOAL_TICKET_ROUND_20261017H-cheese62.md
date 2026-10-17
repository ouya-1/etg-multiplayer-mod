# 收口进度 H 轮（2026-10-17 22:50– ）：#62 夹具停顿已修，原生通过

## 收口（本轮第 1 张，累计 5 张内的第 4 张）

| 票 | 状态 | 被测身份 | 证据指针 | 未覆盖 |
|---|---|---|---|---|
| **#62** | **通过** | 候选 `30a0330`（worktree `etgm-w1-61-63-fix62`，分支 `w1-fix62`），产品 `73828BD785B9DEA8290179C505A4B8BF80760067C208C0D14E4A2FEC545FAC30`，productSourceCommit `4d05422341476a75d0aeb92b2f36847719315422` | `etgm-w1-61-63-fix62\build\native62-serialization-fix\case-result.json` + `native\{A,B}\projectile-instance.json` | 见下 |

命令（票面自带 wrapper，原样）：

```
pwsh -NoProfile -File tests/test_rat_cheese_wheel_burst_native.ps1 ^
  -ProductPath ...\etgm-w1-53-obs\local\issue4-20261017-161432310-2593b05b\EtgMultiplayerMod.dll ^
  -Out ...\build\native62-serialization-fix -Measurement Performance -Groups 3
```

原始输出（runner）：「OWNED A / OWNED B / EXPERIENCE_REPORT」，无 `REJECTED`。两进程 `done.txt` 均为 `PASS real play`。
`case-result.json`：`status=NATIVE_OBSERVED_REVIEW_REQUIRED`、`childExit=0`、`remainingGamePids=[]`。

性能（票面要求 p50/p95/p99/max、超 50ms 帧、GC、未覆盖、进程终态、清理前后）：

| peer | 采样 | 帧数 | p50 | p95 | p99 | max | >50ms | >100ms | gc0 | frameDrops | uncovered |
|---|---|---|---|---|---|---|---|---|---|---|---|
| A | 30.007 s | 1787 | 16.57 | 20.06 | 24.39 | 130.64 | 5 | 2 | 3 | 0 | 0 |
| B | 30.011 s | 1592 | 16.68 | 21.52 | 48.87 | 589.15 | 15 | 14 | 12 | 0 | 0 |

两 peer `passed=true`、`validated=true`、`harnessFailed=false`，`bankMatches=1`（`ResourcefulRat_Boss (used)`）。
中心轮本体 3 个（world id 241 / 562 / 883），80 碎片齐、同 tick 发射、速度落在原件 12..33。
同步：权威侧发布 723 wheel id / 720 wedge id / 3 中心轮 / 240 碎片 id。

## 关键更正：#62 的真根因不是写盘，是序列化

第一次修复（`1b23c0e`，只把 `File.WriteAllText` 搬出主线程）**被原生死否**：19 秒的帧仍在，
且日志次序证明写盘从来不是开销所在——

```
A realplay.log : 70.49 最后一条 CHEESE-CHECK ... 89.70 CHEESE-EVIDENCE-WRITTEN bytes=101548660
A frame-times  : 89.490  19022.809     <- 单帧 ~19023 ms，跨 70.47 → 89.49
```

文件到 89.70 才完整 ⇒ 写盘约 **0.2 秒**（101.5 MB 被 Windows 写缓存吸收）；
其余 **约 19.0 秒是序列化**（`fsSerializer.TrySerialize` + `ChancebulonPlainJson` 展平 +
`fsJsonPrinter.PrettyJson` 遍历 720 楔块×运动采样）。我此前按「101.5 MB ÷ 18 s ≈ 5.6 MB/s
≈ 磁盘速度」反推成写盘，**这个反推是错的**。

第二次修复（`30a0330`）把整段（序列化+展平+打印+写盘）都放进工作线程。payload 经核查
不含 Unity 对象（基元/字符串/其 List·Dictionary/Vector2·Vector3；`CheeseShot` 的活
`Bullet`/`Projectile` 引用从不进入 payload）。修后同命令同身份复测：**19 秒帧消失**，
A 侧最大帧降到 130.64 ms（B 侧 589.15 ms 出现在场景装配期，非证据写盘路径）。

## 未覆盖项（票面边界，如实记账）

- `issueClosureEligible=false`：这是 wrapper 里硬编码的字面量 `$false`，不是失败信号。
- 两 peer 的 `uncoveredCount=0`，本票未出现「本应观察到却未观察到」的项。
- 权威/客机两侧的 fragment id 交集只做了「各自不同的 world id」断言，未逐 id 求交；
  这是探针既有设计，未因本票改动。

## 抬头：并发仍压在 10 以下

在跑：W7 workflow 18 个编辑器（第二次尝试）+ 我为 #62 单开的 2 个 verifier/checker。
**未新开 fan-out。** W7 已收 4 个 result（#49 无改动、#68/#70/#72 各 3 文件）、1 个 failed（#71）。

## 下一步

1. #61 修复（`3f2bf4b`）原生复测——欠一次楔块 Performance/Motion 跑。
2. #63 修复（`afa26cc`）原生复测——桶化三项已证明修好，只欠 #62 写盘停顿消除后的整轮通过；
   现在停顿已消除，可直接复跑。
3. 之后按票号升序领下一张。
