# #332 当前接续：六票已收口，当前 main=80ab6346

## 已完成并核对（2026-10-26 末）

- #114 Gunon、#77 Bullet King、#78 Old King、#79 Trigger Twins、#80 Gatling Gull、
  **#88 Treadnaught** 均 closed + 已合并。
- PR #331 `3ee856c2`、PR #335 `167a8a9e`、PR #336 `bd0d0ef9`、PR #337 `4e7a6335`、
  PR #339 `80ab6346`；本地 `main` 与 `origin/main` 均为 `80ab6346`。
- #88：六轮真实原生双端窗口（t1–t6）。t6 终态 `NATIVE_OBSERVED_REVIEW_REQUIRED`、
  transport/presentation 双真，两端 N1–N5 全实测；候选
  `FBF2103C463694AB71467528A3E503B1F079FD5EE8EE07255BCF085CD25AD9D3`（未部署），
  **零 src 改动**；8 处缺陷全在夹具/包装/gate；p95 A 12.90 ms / B 14.06 ms。
  清理 3,287,471,295 → 807,184,164 B。取证：[issue88](issue88-treadnaught-native-20261026.md)。
  该票顺带确认电梯 2→3 步在六轮里全部成功，与 #92 记录的阻塞相冲突，需按新证据重评 #92。
- #80：候选 `30B35F8CC53DCA5E570ABB418EF911A6FB130EBD24B1115BAFFF4C7DFAAE38BF`（未部署），
  g44 真实一层 Boss 房双端 `NATIVE_OBSERVED_REVIEW_REQUIRED`，两端 `crowMax=100`、
  N1 `shadowEnabled=1 gunActive=1`、身高 `same-source`，p95 13.7–16.6 ms；
  19 处缺陷中两处动产品（只读访问面），其余为量具/包装/gate。
  取证：[issue80](issue80-gull-native-20261026.md)。

## 下一步

从 Gitea 未关闭的 Boss 表现票挑下一张未阻塞的推进，按同一验收口径闭环。
下表与 #79 段保留为历史证据。

# 历史：#78 已合并，#79 Trigger Twins

2026-10-26 用户重新设置长期 Goal，继续完成 #332；并要求每关闭一张 Boss 表现 Issue，
将该票已审核、已验证的提交合并到 `main`。本文只记录当前接续，不替代各票验收回执。

## 已完成并核对

- #114 Gunon、#77 Bullet King、#78 Old King 均已关闭并合并。
- PR #331 合并 `3ee856c2`（Gunon/Bullet King），PR #335 合并 `167a8a9e`（Old King）。
- Gunon `0ae0548d`、Bullet King `5322cbe7`、Old King `7b0e7c2c` 均确认在 `origin/main` 上。
- #332 保持 open；后续一票一闭环，不重跑已完成票。

## 当前 #79 Trigger Twins（待提交/PR/合并）

工作树 `etgm-gunon-goal-329`，分支 `feature/boss-twins-79-332`。候选
`C13B827F4E2CECE288492097F35FCD3B0E479B92E527262449151188704D849C`：
t40 `twins-pair`+`twins-shades-enraged`、t38 `twins-smiley-enraged` 均 A/B PASS，
analyzer `failures=0`，双进程 disposed，性能按 case 窗切片已记录。取证与边界见
[#79 记录](issue79-twins-native-20261026.md)。

## 历史：#78 Old King

工作树 `etgm-gunon-goal-329`，分支 `feature/boss-oldking-78-332`，基于上述已合并 `main`。
o2 的 `PASS_OFFLINE` 有 47 uncovered，不是产品验收通过。已修正的主要取证问题：

- 未启动 prefab 的 `ManualDeathHandling=false` 不能否定真实 actor 的原生死亡路由。
- authored 爆炸独立计数，不让同帧无关尘土挤满表后把 15 次爆炸误报为 1 次。
- 客户端按保留的线上 `EtgmEnemy_<id>` 观察死亡，不读取终态已清空的注册表。
- 相位轨迹先构建再 Validate；历史接收量与终态字典计数分开。
- #317 已有通用非 Gull 入场素材；旧王 `king_intro` 还要按真实动画库帧识别。
- 王座以实际场景对象、Sprite 与刚体确认；死亡灯光不能代替王座证据。
- 音频按 #334 分层：PostEvent=L2，跨三次采样的 playing id=L3，L4 人耳/录音未覆盖。

产品侧不再保留额外 `EtgmOldKingDeathPose`：#77 的通用
`PrepareBulletKingNativeDeathShow` 已恢复同一 `BulletKingDeathController` 所需的根/子动画器，
再叠一套精灵驱动会产生重复表现。旧王模块保留身份与阶段观察，并在现有插件生命周期内接线。

## 当前候选与运行

- 产品 BuildOnly、Old King 夹具 CompileOnly 通过；未正式部署。
- o7 产品 DLL SHA256：
  `175AB2228C0120372C4251714B3D15475DBABBAD43F5BDA9E05D097918E195A4`。
- o7：A/B `passed=True`，六维检查无 failed；A 实际 15/15 authored 爆炸 + 1 大爆炸，
  B 收到 822 个身体帧、821 个子件帧，`king_intro` 识别 10/10 authored sprite id、282 个样本，
  `king_die` 215 帧。两端均直接观察到带刚体的 `OldBulletKingThrone(Clone)` 和死亡灯光；
  B 有 DeathAnimationComplete、子件隐藏及 actor 消失。音频达到 L2/L3，L4 未覆盖。
- o7 性能按同轮原生事件时刻切分帧表：A 死亡窗 255 帧，p95=21.5859 ms、>50 ms=0；
  B 死亡窗 221 帧，p95=20.1431 ms、>50 ms=0。不是 GPU、跨机或 Steam 终验。
- o7 清理：200,970,370 → 17,954,511 字节，删除 1,376 个文件，保留 60 个，errors=[]；
  双进程 disposed=true。

## 回收补证与缺陷

o7 只有 actor 消失，尚无具体 token 的台账释放证据，因此没有关闭 #78。o8–o10 的
Harmony/反射观察接线未能安装 Replay 观察，旧轮次均不作为回收通过。o11 改为在产品
Replay/Retire 调用点直接观察，确认 B 端原生死亡入口和完整画面已运行，但回收断言仍失败：
`begun=0 disposedDelta=0 mismatches=0`，`oldKingDeathRetirements=0`。

实际产品缺陷在通用 `WatchBossDeathShow`：它由会被原生死亡演出销毁的 actor 承载协程；
actor 销毁时协程停止，不能执行 `RetireBossBody` 和 `retiringVisuals.Dispose`。
o12 将同一 watchdog 改由常驻插件承载，保留原有正常完成、超时与台账出口；不是额外造
Old King 专属死亡驱动。o11 清理：201,686,306 → 17,810,519 字节，删除 1,376 个文件，
保留 60 个，errors=[]；双进程 disposed=true。

## 验收边界

- 受控真实 prefab arena 不等于 Abbey 自然隐藏路线；自然路线单独保留未覆盖。
- `PASS_OFFLINE` 只表示收据复算，不是整票产品通过。
- 需要完整双端六维证据、真实死亡/回收、实际负载帧时与进程终态。
- 每轮结束立即按 wrapper 白名单清理，并记录前后字节、保留用途和错误。
- #78 未验收前不关闭、不合并；验收完成后提交、PR 合并并核对本地 HEAD 与 origin/main。

## o15 最终候选与验收结果

- 最终产品 DLL SHA256：
  `3A446FDBE05186DDE27C6DF19B63D2A716E1FBD58D05CCB631EBA84DC61C960C`。
  o14/o15 使用同一产品候选；o15 同时冻结夹具与包装输入，未正式部署。
- 通用 watchdog 改由常驻插件承载；Meduzi 回放协程也保留在常驻插件，避免 Shatter 销毁
  actor 时跳过 Dispose。Gunon 仍走原有常驻调度器，未复制新驱动。
- o15 wrapper `NATIVE_OBSERVED_REVIEW_REQUIRED`；analyzer 8 receipts、72 cells、failed=0。
  A/B `passed=True`、夹具 `failedChecks=[]`、`uncovered=[]`、`unobserved=[]`。analyzer 的 40 个
  非通过单元格包含另一角色不适用项、票面 `particles.lights` U 项，以及 n2 错取 n1 权威
  animators 见证导致的 `children.mirror` UNOBSERVED；后者不改变 B 收据中 productMirrors=True、
  825 子件帧的实测，但 analyzer 选址限制保留，不写成 72 cells 全覆盖。
- A 真实死亡入口、15/15 authored 爆炸 + 1 大爆炸、原生动画/子件/王座/灯光与退场均通过；
  B 收到 826 个身体帧、825 个子件帧，`king_intro` 281 帧，`king_die` 212 帧，
  原生死亡回放入口、王座、灯光、复制体消失均通过。
- B 的具体 token 在 Dispose 前 `Active=1`，退出原因 `ClipDone`，retirements=1、
  disposedDelta=1、mismatches=0；完成后观察 token 清零，避免后续实例 ID 复用误计。
- 音频：A `PostEvent` L2、18 个持续至少三次采样的 voice；B L2、3 个此类 voice，
  两端 `pollErrors=0`。L4 人耳/录音未覆盖。
- 性能：A 死亡窗 254 帧，p95=20.2333 ms、>50 ms=0；B 215 帧，
  p95=20.0841 ms、>50 ms=0。输入与切片保留为
  `build/oldking-native-20261026-o15/oldking-performance-slices.json`。
- 双进程 disposed=true，failures=[]。o15 清理 201,789,282 → 19,387,794 字节，
  删除 1,377 个文件，保留 62 个，errors=[]。
- o14 的 Boss 收据同样通过，但 wrapper 因 `EXPERIENCE_ANALYSIS_FAILED` 拒绝，故不作整窗通过。
  o15 的清理白名单补留通用帧表及分析异常，随后整窗通过；没有改写 o14 结果。
- 离线：产品 BuildOnly 与 Old King/Bullet King 夹具 CompileOnly 通过；Old King analyzer
  正负控通过；Gunon 82 checks + 10 mutation rejected；Bullet King 71/67/12/35 checks；
  Boss death diagnostic 9 checks。共享 Bullet King 观察字段移入常驻夹具源，避免其他 Boss
  编译源集缺字段。
- 回归临时输出 126,680,173 → 7,193 字节，回收 126,672,980 字节；元数据诊断工具
  回收 350,933 字节。保留编译回执、Gunon 集成结论与身份，不保留可再生运行副本。

### 本轮仍需保留的边界

受控真实 prefab arena 不等于 Abbey 自然隐藏路线；音频没有 L4 人耳/录音对照；
本地双端性能不是 GPU、跨机或 Steam 终验。o15 满足本票既定原生双端验收范围，
这些边界在 Issue 关闭评论中继续明示，不把它们伪称已覆盖。

独立静态复核针对 `build/oldking-o15-verifier-candidate.diff`（SHA256
`534EBB9AA6CCC6AE6D74FC35120890A714BBF7509A522D0AE04BEE8DC631942AF`）及 o15 身份回执，
确认 watchdog/Meduzi 宿主修改、Dispose 顺序和 DLL/源码绑定；B 的回收字段定向复核为 confirmed；
静态复核不代替上述实机与离线执行结果。
