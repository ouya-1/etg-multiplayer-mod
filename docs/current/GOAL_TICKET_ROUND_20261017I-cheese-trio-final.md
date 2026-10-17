# 收口进度 I 轮（2026-10-17 23:15– ）：奶酪三票全部落定

## 本轮收口 3 张

| 票 | 状态 | 被测身份 | 证据指针 | 未覆盖 |
|---|---|---|---|---|
| **#62** | **通过（已 closed）** | `30a0330` | `etgm-w1-61-63-fix62\build\native62-serialization-fix\case-result.json` | `issueClosureEligible` 是硬编码 false；fragment id 未逐 id 求交 |
| **#63** | **通过（已 closed）** | `adb29e1` | `etgm-w1-61-63-integ2\build\native63-integ\case-result.json` | 1 条 `OnForceEnded` 恢复路径 UNCOVERED（场景未触发） |
| **#61** | **卡住了** | — | `...\build\native61-motion-final`、`...\build\native61-integ` | 见下 |

共同产品身份：`73828BD785B9DEA8290179C505A4B8BF80760067C208C0D14E4A2FEC545FAC30`，
productSourceCommit `4d05422341476a75d0aeb92b2f36847719315422`。

## 集成方式（三票改同一个驱动文件）

三张票改的是 `tests/RealPlayResourcefulRatCheeseWheelInstance.cs` 的不同区域，
而 #61/#63 的原生复测必须带上 #62 的序列化修复，否则 19 秒的夹具停顿仍在、
Performance 跑一律被判 UNRESPONSIVE。

- `etgm-w1-61-63-fix62` = `fc83e94` + #62 修复（`30a0330`）
- `etgm-w1-61-63-integ2` = `30a0330` + #61(`3f2bf4b`) + #63(`afa26cc`)，分支 `w1-integ2`，commit `adb29e1`
- 做法：以 `30a0330` 为基线（保住它的 LF 行尾），把 #61/#63 相对 `fc83e94` 的补丁 `git apply --3way` 打上，两处 clean。
- **反向验证**：把这两个补丁反打后，文件与 fix62 逐字节相同。
- 编译 `integ exit=0 sources=60 errors=0`。
- 已 push 到 Gitea：`w1-integ`、`w1-integ2`、`w1-fix62` 三条分支。

（第一次尝试用 cherry-pick 建的 `etgm-w1-61-63-integ` 是**坏的**——cherry-pick 把
`using System.Threading;` 和 #62 的字段丢了；已弃用，未用于任何跑测。）

## #62：两轮才修对，第一轮诊断是错的

第一轮只把 `File.WriteAllText` 搬出主线程（`1b23c0e`）→ **原生死否**，19 秒帧原样还在。
日志次序证明开销不在写盘：

```
A realplay.log : 70.49 最后一条 CHEESE-CHECK ... 89.70 CHEESE-EVIDENCE-WRITTEN bytes=101548660
A frame-times  : 89.490  19022.809      <- 单帧 ~19023 ms，跨 70.47 → 89.49
```

文件到 89.70 才完整 ⇒ 写盘约 **0.2 秒**；其余 **约 19.0 秒是序列化**
（`fsSerializer.TrySerialize` + `ChancebulonPlainJson` 展平 + `fsJsonPrinter.PrettyJson`）。
我此前按「字节 ÷ 耗时 ≈ 5.6 MB/s ≈ 磁盘速度」反推成写盘，**这个反推是错的**。

第二轮把整段移出主线程（`30a0330`）→ **通过**：无 REJECTED、两 peer `PASS real play`、
`childExit=0`、`remainingGamePids=[]`、`uncoveredCount=0`、A 最大帧 130.6 ms。

## #61 的两次失败点

**第一次**（`fc83e94`，Motion）：RampHeight 观察到 **0/240**。修复＝
`heightOffGroundAtSpawn` 改从该楔块**首个运动采样**取（出生回调读到的是池里残留的
`CurrentProjectileDepth = 0.8f`，因为 `AIBulletBank` 在 `bullet.Initialize()` 之前就回调）。

**第二次**（`adb29e1`，Motion 与 Performance 都跑）：修复**生效**
（RampHeight Motion 240/240、Performance 720/720），但**另一条断言**倒下：

```
Motion      : every misfire wedge lived its own 180 ticks after the reversal: 56 of 60
Performance : every misfire wedge lived its own 180 ticks after the reversal: 172 of 180
```

**这条不是本票修复引入的**：全部失败样本 `nativeTermination == HitRigidbody`
（其余 `DieInAir`），集中在 `cheeseWedge6/7` 两槽、都停在 y≈26.66（同一段房间几何）；
而修复前的同身份同场地跑测这条是 **60 of 60 通过**。→ 不确定性来自原件 `Random` 与出生点。

已按规矩停下：贴「卡住了」，把 A/B 两种收口口径写清并请示，**不自行改口径**。

## 抬头：并发仍压在 10 以下

W7 workflow 仍在跑（18 个编辑器第二次尝试）；我为这三票单开的 verifier/checker 合计 5 个，
现已基本收束。**未开任何新 fan-out。**

## 下一步

1. #61 等口径决定（A：只对 `DieInAir` 自行结束的 misfire 计分）。
2. W7 批次落定后按票号升序领下一张。
3. 收口满 5 张时写总账并同步。
