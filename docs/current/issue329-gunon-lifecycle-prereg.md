# #329 PREREG：Boss 公共协程生命周期与 Gunon 长死亡

## G2 范围与候选

首个实现候选从 `origin/main=01b72f014cbfb851de1b6650b797167c398cbac9`、
`src=bf5e24e532a1641404a76029926e3820f2736f8f` 的独立 worktree 开始。
主工作树的历史 WIP 不属于候选。

产品仅改 Boss 死亡重放生命周期与 Gunon 薄入口适配；不新增网络 opcode，不重写原生演出。
Gunon 原始协程必须按原 `IEnumerator.Current` 逐次转发，包括 `WaitForSeconds`，不能换成
`BraveTime.DeltaTime` 等待或按固定时长模拟完成。

## 预注册判据（先于 G2 执行读数）

1. **长演出不被旧 6 秒点截断**：同一产品切片、同一离线命令，旧实现必须在 6 秒边界拒绝；
   新实现必须允许 Gunon 在首次 3 秒爆炸后继续经过 7.3、1、1.6、2 秒等待，并只在原始
   `MoveNext()` 返回 false 后报告完成。若仍有第二次 `MoveNext` 却已回收，判失败。
2. **进展不是完成**：每次 `MoveNext()` 只刷新 `lastProgressAt`，不得写 `Completed=true`；
   只有原生 enumerator 返回 false 才完成。卡住不再 MoveNext 的表现必须在 unscaled 无进展
   阈值后结束为 timeout，而不是 completed。
3. **时标独立**：`timeScale=0` 时，原生 WaitForSeconds 对象仍原样暴露给 Unity；独立 `Update`
   监测器不得越过 pending yield 调用 `MoveNext()`。合法 scaled wait 在零时标期间暂停 stall/overall
   计时，恢复后继续累计；`yield return null` 或其他非 scaled wait 仍受 unscaled 上限。不能因
   BraveTime=0 永久等待，也不能在 timeScale=0 时自行宣称 WaitForSeconds 已到期。
4. **回收幂等**：正常完成、timeout、原生对象提前销毁、异常和重复终态均最多产生一次有效
   ledger Dispose；重复 Retire 不销毁新对象、不使计数为负。离场 ReclaimAll 后迟到的完成
   只能记 TokenMismatch，不能复活演出。
5. **有界性**：存在 unscaled 总上限；即使每次都有表面进展也不能无限运行。上限必须大于
   Gunon 正常死亡段，不是把 6 秒改成另一个会截断正常段的常量。
6. **Gunon 入口等价性**：death clip、OnPreDeath 退订、`Play_BOSS_lichB_explode_01` 和原始
   HandleBossDeath 只执行一次；不得先调用 OnBossDeath 再另起 HandleBossDeath 造成双协程。
7. **权威边界**：客机重放不得额外执行伤害/奖励生成。原生 `TriggerBulletmanEnding` 包含
   KILLED_PAST 与结局 UI；其实现/宿主归属必须单列证据，未完成前不得声明 #114 结局通过。

## 负控

- 删除进展刷新：长等待后的 stall 负控必须变红。
- 把完成条件改为固定时长：Gunon 的“仍 MoveNext 却已回收”负控必须变红。
- 看门狗改用 BraveTime：timeScale=0 的 stall 负控必须变红。
- 去掉 Retire 幂等：重复终态负控必须变红。
- Gunon 同时调用 OnBossDeath 与 HandleBossDeath：单协程负控必须变红。

## G3 原生路线与判据

参考 `原版游戏逻辑/种子与Boss生成机制.md`：固定输入使用同文档全解锁存档副本与直接 seed
`892748981`。该文档明确 Gunon 属角色过去篇，**没有主线 seed 三选一映射**；不得伪造楼层 seed
保证。沿用 #84 的双端战斗/观测/收据结构，但新增明确 `fs_bullet` 原生场景入口。

- A 端通过产品 `GameManager.LoadCustomLevel("fs_bullet")` 发起原生场景目的地；B 端只能经产品
  楼层同步跟随，不得自行 LoadCustomLevel。
- 两端都必须观察实际 Gunon GUID `39dca963ae2b4688b016089d926308ab`，且 Agunim 不得被
  fallback 当成 Gunon。房间名若原生不可读，记三态，不伪造 PrototypeDungeonRoom 名。
- 战斗沿用 #84 原生角色攻击、伤害与 100 HP 夹具上限；禁止自造 Gunon prefab 副本替代场景实体。
- 死亡窗口必须覆盖旧 6 秒点与原生 7.3+1+1.6+2 秒后续。未达指定阶段记
  `NOT_REACHED(stage)`，不得写成产品缺失或通过。
- 每端分别记录死亡 clip、postdeath、白场/镜头、音频、结局/进度与回收；缺字段是
  `unobserved(input-missing:<field>)`，不是 0/false。
- 正常死亡演出、最终结局与性能分别出结果。#114 只有在当前 DLL 的双端表现和实际负载性能
  均满足原票条件后才可关闭；G2 离线通过只记部分实现。

## 验收证据

每个命令保留绝对 worktree、HEAD、src tree、dirty、产品 DLL SHA256、源清单和退出码。
原生只使用当前源绑定候选，不正式部署。夹具窗口结束必须到达 observer final/teardown；
有界等待失败必须显式记录，不能以进程启动或文件存在替代演出通过。

## 2026-10-25 R32 实测后补记（不改写上方预注册判据）

1. **判据 3 的适用范围**：它约束的是主死亡协程 `GunonDeathController.HandleBossDeath`，该协程
   仍逐次原样转发 `IEnumerator.Current`，看门狗 `Tick(allowAdvance:false)` 不推进 pending。
   结局包装协程 `ResumeGunonEnding` 是另一条路径：原生结局在 freeze frame 期间把
   `BraveTime` 乘子置 0（`BulletPastRoomController.cs:404`），而 `BraveTime.UpdateTimeScale()`
   直接写 `Time.timeScale`（`BraveTime.cs:83-100`），此后要靠玩家手动关闭胜利图鉴页才继续。
   自动夹具不会关页，若原样转发其后的 `WaitForSeconds` 会永久卡住、结局清理不可达。
   故仅对该包装协程按等时长 `WaitForSecondsRealtime` 重放；冻结帧本身是
   `INVARIANT_DELTA_TIME` 的 null-yield 循环，时长不变。离线新增
   `EndingWaitsAreUnscaled` 与变异 `ending-scaled-wait-restored` 钉住这条。
2. **postdeath 不是可观测阶段**：R28 双端动画库转储证明 Gunon 库中无 `postdeath` clip，
   原生那句调用在未修改主机上同样静默无操作。G3 中「记录 postdeath」只能记录「无此 clip」，
   不得作为产品缺陷或通过条件。详见 `原版游戏逻辑/boss同步/issue-114.md` 补证段。
3. **主机/客机回收判据不同**：主机保留原生死亡链、没有 replay lease，结局停在胜利图鉴页属正常；
   客机才要求 replay 退出与账本恰好回收一次。
4. **结果**：R32 双端 `NATIVE_OBSERVED_REVIEW_REQUIRED`、runner 退出码 0、result.json PASS。
   N3 材质/拖尾、N5 可听性仍 UNOBSERVED，无 mod 开/关性能对照，因此 #114 不关闭。
   R31 同候选因原生 `AgunimIntroDoer.OnDestroy` 空引用整轮 FAIL，未放宽门槛、未改写记录。
