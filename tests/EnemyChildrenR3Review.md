# 第三轮敌怪子动画审查

基线 `eb77029b`；隔离分支 `fix/anim-review3-children-20261120`。PowerShell 7.6.5、禁 profile，启动目录/Git根/分支/HEAD/干净状态已核。主仓 CodeGraph SQLite 以 `mode=ro` 导航后回看源码；未修改 `.codegraph`。已读前两轮审查，C6播放头、循环环距与D2材质不重复报缺陷。

## #1316 D2死亡表时钟接缝

基线的 `EtgMultiplayerEnemyChildAnimator.cs` 中，`TickEnemyChildAnimator` 和 `ObserveEnemyChildren` 都用 `Time.unscaledTime` 比较 `enemyVfxDying.until`。但第二轮 #1300 已将该表登记与双向查询、清理统一改为 `BraveTime.ScaledTimeSinceStartup`。正常暂停/减速累计超过八墙秒后，刚登记的死亡子动画也会立即被这两个消费者排除。采样遗漏不依赖网络丢包，诊断也会同时漏掉同一具身体。

具名原版资源：`Bulletman_Mech`，GUID `2b6854c0849b4b8fb98eb15519d7db1c`，根对象 `-6558093724922131415`；`AIAnimator.ChildAnimator` 指向 `6935644480377054613`，对象 `vfx` 为 `-3335885349698763021`。该子AIAnimator的 `death` 映射 `die_right_vfx/die_left_vfx`，库 `1393079495588327015` 两剪辑均10帧、12fps、Once。上述数值由本机 `enemies_base_001` 使用既有 UnityPy 1.25.4 只读取得，未启动Unity、未改资源。原生 `AIAnimator.PlayUntilFinished` 递归子动画器；已经累计100秒暂停的会话中，登记墙钟300/游戏200、deadline208，下一拍墙钟300.01即被D2排除，身体表自身仍能查询到该对象。减速0.01时，9墙秒只过0.09游戏秒，该10帧剪辑也远未播完。

新增 `EnemyChildDyingClockTests.cs` 和 `test_enemy_child_dying_clock.ps1`：从候选源码原文抽取两个真实D2入口和VFX登记/查询/清理/容量方法；仅采样后续与Unity时间/对象为边界替身。原基线实际编译运行 **21项、8失败**，输出 `%TEMP%/etgm-children-r3-clock-red-20261120/tests.log`。失败涵盖暂停、此前暂停后刚死亡、0.01倍速、原inclusive期限与D2提前退表；正常采样、活体/死亡表去重、过期清理和客机不发包对照仍过。不是真实动画/网络/像素验收。

已按主控明确追加授权，在 `TickEnemyChildAnimator` 和 `ObserveEnemyChildren` 各将读取死亡表前的 `float now` 改读 `BraveTime.ScaledTimeSinceStartup`。产品仅这两行；死亡表、pending和日志节流未改，无wire/Mod接线变更。现有完整D2视觉夹具增加一行 `BraveTime` 边界桩，以继续编译完整产品源。

已回读 #1316 正文及全部评论（当时0条）。同一入口夹具在修后实际 **21项、0失败**，`%TEMP%/etgm-children-r3-clock-green-20261120/tests.log`；原21项8失败结果保留，未改断言。首次发现时按委派排除死亡未改源，后由主控确认本票仅修共享D2消费者。

## 已审范围与排除

- 通读 `EnemyChildAnimation/Animator/Playback/Pose`、`EnemySubParts`、`EnemyVfx` 与对应wire；检查Mod的发送/接收/出生/清场接线和Spectre、影子消费者，未修改这些范围外文件。重点覆盖0x1D/C3/C6/D2主采样、接收、水位、pending、播放/冻结/环距、可见性、材质与路径；D1根/子AIAnimator归属、递归去重、池清理及重放。
- 阅读前两轮文档及 #1300/#1295/#1301 的正文和全部评论，#369正文和全部31条评论。原实机验收、失败与暂停中的研究不改写。
- 只读核查既有#369清单的子动画库与特殊wrap候选。`PedestalMimic/shadow` 共用库虽含RandomLoop/LoopFidget装饰物剪辑，但不能证明这个影子会正常播放它们，未据此扩展产品。
- 核查Tarnisher `ConsumeTargetBehavior → AIAnimator.ChildAnimator`，`bite_miss_vfx`确为12帧10fps Once，idle/move为blank。没有把未证的“同clip正常反复调用/主动停播”写成新缺陷；现有冻结补播和环距成果保留。
- `BulletKingToadie_Angry` 和 `OldBulletKingToadie` 原版 `scepterAnimator` 均为null。普通 `BulletKingToadie` 才有权杖引用。因此未将 `IsToadieGuid` 与实际广播仅普通GUID的差异判成漏采；Boss专属不改。
- Coal的eyes原版默认不激活，`FlameOn`明确激活并播放自身DefaultClip，根AIAnimator没有ChildAnimator。未从根冻结率推断眼睛必须冻结。Dynamite的vfx有独立AIAnimator，但Turbo动画倍率默认1，尚无真实非1配置证据，不扩wire。
- Shelleton中间head挂点由保留启用的 `tk2dSpriteAttachPoint` 随根帧更新，子高度已在前轮补齐；不因D2只采子local pose就宣布中间层必然丢姿态。

## 本轮执行

| 命令 | 真实结果 | 输出 |
| --- | --- | --- |
| `test_enemy_child_animation_pending.ps1` | 14场景985项通过，含Coal/C6短环与pending/序号/池复用 | `%TEMP%/etgm-children-r3-coal-c6-20261120/result.log` |
| `test_enemy_child_visual_state.ps1 -NativeRoot <主仓decompiled>` | 材质/高度76、D2 wire111、共享播放30、冻结3场景通过 | `%TEMP%/etgm-children-r3-d2-20261120/result.log` |
| `test_enemy_subparts_playback.ps1` | C3/权杖28项通过 | `%TEMP%/etgm-children-r3-c3-20261120/tests.log` |
| `test_enemy_subparts_state.ps1` | C3状态38项通过，含零id、换层水位与清表 | `%TEMP%/etgm-children-r3-c3-state-20261120/tests.log` |
| `test_enemy_child_pose_transport.ps1` | C6传输45项、7个变异检出、15处接线通过 | `%TEMP%/etgm-children-r3-c6-wire-20261120/result.json` |
| `test_enemy_vfx_wire.ps1` | D1编码73项通过 | 本轮执行stdout；未另存日志 |
| `test_enemy_child_dying_clock.ps1` 基线 | 21项8失败，确证D2时钟接缝 | `%TEMP%/etgm-children-r3-clock-red-20261120/tests.log` |
| `test_enemy_child_dying_clock.ps1` 修后 | 同21项0失败 | `%TEMP%/etgm-children-r3-clock-green-20261120/tests.log` |
| `test_enemy_child_visual_state.ps1 -NativeRoot <主仓decompiled>` 修后邻接 | 材质/高度76、D2 wire111、共享播放30、冻结3场景通过 | `%TEMP%/etgm-children-r3-d2-green-20261120/result.log` |

本人执行这些离线检查，不冒充独立核验。C3/C6源未改，本轮先前通过结果仍适用；两行D2变更后重跑完整D2邻接。未执行游戏、全量编译或双端网络，未用WINDOW，N/T不适用。不声明已找尽所有缺陷；当前唯一新确证缺口是上述时钟消费者。

当前进度：已勾 2/3（本轮 +2）。指 #1316 限定源码/离线两项；组合编译、独立核验与修复PR合入交主控，票面写权限仍由主控执行，不能把本报告进度当远端已更新。

## 清理与交接

Coal/C6 pending与D2视觉runner已按其现役清理逻辑删除自产源/EXE；C3播放、新clock红绿例、C6 wire变异、C3状态、D1 wire的本轮生成源/EXE和重复ClearEnemies切片，另在核绝对路径仅限上述TEMP直属目录、祖先无重解析、所有权与无活跃消费者后逐文件删除。只保轻量日志/结果和本工作树源码。未触碰历史local、正式插件、存档配置、资源和`.codegraph`。

本支线以 `refs #1316` 提交5个明确路径：产品D2文件、现有视觉夹具、新入口夹具/runner和本报告。不push、不建PR，供主控整合；提交号由实际Git提交后交接。旧 #1300/#1295 的已验收结果与失败不改写，PR未合入前不称交付完成。
