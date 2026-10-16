# #30 第二轮独立跑测交单（唯一一次修正后）

票 <http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/30>；ID `PRJ-BOSS-BULLETKING-HOMING-RING`；实例 `bulletking-homing-ring-projectile`。

本轮票型：**只欠跑测**。第一轮跑测方已直接贴 `CHANGES_REQUIRED / 退回修正`（评论1882）：原生在读取实际配置 HomingRing1 选择器前失败，未取得弹丸/轨迹/性能样本。主控只修此明确缺口：在实际actor注册后读取，遍历原生 `IAttackBehaviorGroup`，支持真实 `SpinAttackBehavior.BulletScript`，不自造选择器替代。开发编译exit0不是原生通过。

## 冻结身份（已提交）

- 产品与夹具源码：`4715a118705a7343792fd4ad9a71de132e2aa664`，已推送，提交只含 `refs #30`。
- DLL SHA256：`C0CA3BFBAE1829AEC971F93AE5F1EFD834EB26EF43FB6DCB5592369DC2840C4B`。
- `-ProductPath 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\local\issue4-20261016-165254996-a1f008ae\EtgMultiplayerMod.dll'`；同目录source-bound成功result.json的源码HEAD同上，304文件/8019148B。
- 原生只读输入快照：`G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-native-candidate-4715a118-20261016-165254`，独立shared clone，detached HEAD固定上述提交，sparse不复制 `local/`。它只是测试输入，不是新worker或新Orca项目；全新zcode从主工作区监督启动，在此快照执行两条原生命令。
- 快照身份 `build/issue30-round2-fixture-20261016/identity.json`，从0→58422231B，无local目录。冻结后不改源码/夹具/配置、DLL或以下输出；主控在主工作区继续后续实现，不影响此输入。不要在快照fetch/reset/rebase/提交或跟随之后origin/main。

| 冻结输入 | SHA256 |
| --- | --- |
| `tests/RealPlayBulletKingInstance.cs` | `FD161D27933F65A8C1306CF4C1D52DD9EF9E0B1258EDD29A598914D5FC987810` |
| `tests/run_real_play_probe.ps1` | `F7F34B914CE52809F938F19666E6ED42CC2C52BAE65872D93D301FC764E2F7B7` |
| `tests/test_bulletking_homing_ring_native.ps1` | `4002DC28A68E8CC6E53A97BD75DD6F93AAE03A9478BD953B185EFB1FF75196A6` |
| `tests/projectile-instances/bulletking-homing-ring-projectile.json` | `9BD319AEF929B14F6CF2B3E69BD7F99FBC60B8A616436FCFD42787B5D3ECA27C` |

第一轮有效的源码核验 `PASS_SOURCE_ONLY / 22 checks / 0 failed` 沿用评论1882及其归档的源码核验result.json，原版源码SHA仍 `40CE5A79E13E39108D0DD185E141447E3170B81658AD9A856732974938767892`；本轮不重跑原版源码语法检查，不把沿用或未运行的检查记为本轮新增/原生通过。第一轮原始证据已比SHA归档主工作区 `build/issue30-round1-20261016-154134-evidence/`，见archive-map.json；历史manifest路径未改写。

## 两条独立命令原文

先在固定PS7内 `Set-Location 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-native-candidate-4715a118-20261016-165254'`。接到本票新Dispatch即独占测试位，可直接跑，不再等待主控许可：

```powershell
./tests/test_bulletking_homing_ring_native.ps1 -Measurement Motion -Groups 1 -Seconds 20 -ProductPath 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\local\issue4-20261016-165254996-a1f008ae\EtgMultiplayerMod.dll' -Out 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-native-candidate-4715a118-20261016-165254\build\issue30-round2-20261016-165254-motion'
./tests/test_bulletking_homing_ring_native.ps1 -Measurement Performance -Groups 8 -Seconds 20 -ProductPath 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\local\issue4-20261016-165254996-a1f008ae\EtgMultiplayerMod.dll' -Out 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-native-candidate-4715a118-20261016-165254\build\issue30-round2-20261016-165254-performance'
```

24/192发真实原版SmokeBullet；8根是同引擎帧启动，各根自Wait45，不是45帧间隔。Motion与Performance分别执行，后者关闭逐子弹详细追踪，不减弹、不隐藏特效。每端primary player仅夹具最大/当前血量1000，普通强制输入移动，finally对存活角色恢复；保留正常伤害/碰撞/权限，不改正式角色配置。增血诊断等价正常难度验收，允许倒地，不为通关重复跑。

## 只跑命令、直接交票

你必须是**本轮新开**的独立zcode，不是实现方，不复用别的任务实例。先读主工作区/父AGENTS、README、主工作区两份current顶部、本交单及#30原票/评论1882。先在主工作区用现有CodeGraph，再搜索；不创建快照索引。所有业务Shell仅 `C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe -NoProfile`；文件用专用工具，不传sandbox/审批参数。git/Gitea前清 `GIT_CONFIG_KEY_0`、`GIT_CONFIG_VALUE_0`、`GIT_CONFIG_COUNT`。

只跑本票两条命令及必要结果读取/清理，直接写Gitea。不改产品/夹具/文档、不构建别的产品、不提交Git、不再修代码或重跑失败命令，不派第三方、不新增关闭条件/审计。只按原票：真实homingRing资源/组件/视觉、原版600逻辑帧/半径0→2/旋转追踪/黑弹伤害及swept collision、同权威时刻轨迹/碰撞/结束、关闭细追踪多组24发的帧耗时/GC/真实在世/主客计数，保留正常可见弹体/特效；身份/原始输出/未覆盖/终态与清理如实。

**详细结果只写Gitea，不回报主控。** 用 `./tools/gitea_api.ps1` POST `repos/admin/etg-multiplayer-mod/issues/30/comments`：
- 原票全部满足：`ACCEPTED / 通过`，再PATCH `repos/admin/etg-multiplayer-mod/issues/30` `@{state='closed'}`。
- **第二轮仍不通过：直接 `BLOCKED / 卡住了`**，不再贴第二次退回修正。引用第一轮明确失败点1882、写本轮失败点与缺少什么/需用户决定是否允许突破一次修正上限继续投入；保持open，停止重试。不要编造业务决策，不把编译/旧source-only当原生通过。

回执含票号/ID、冻结提交/DLL SHA、命令原文、原始输出及文件:行号、样本时长/负载、帧耗时p50/p95/p99/max/长帧、GC/真实在世与主客计数、未覆盖、进程终态、正式文件/存档审计（失败照录，不伪称干净）、清理前后占用。观察型状态不是自动通过，按原票定一次状态，不追查新增边界。

每条小测结束立即清理自有运行副本/重复输入/缓存，留必要最小证据与身份；核绝对路径/重解析点/进程/消费者，只管本轮自有进程与两个全新Out。local不动，必须清仅tools/prune_local.ps1，受阻记BLOCKED不换方式。保留清理后的两个build目录；主控在你结算退出后迁入 `multiplayer_mod/build/issue30-round2-20261016-165254-evidence/` 并记录身份映射，不改历史manifest，再退役无消费者的源快照。旧第一轮与旧31树清理已因local策略BLOCKED，本轮不得碰它们。

按注入preamble发一次worker_done，transport仅评论链接和最小receipt路径；最终只一句“已直接交票 + 评论链接”，不复述数据/结论/边界。随后idle不接新任务；主控释放、关闭并核退出，不复用。
