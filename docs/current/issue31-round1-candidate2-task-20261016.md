# #31 第一轮原生跑测备单·候选二（尚未派发）

票 <http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/31>；ID `PATTERN-BOSS-BULLETKING-HOMING-RING`，实例 `bulletking-homing-ring-pattern`。

票型：**只欠跑测**。根模式/原生ForceBlank入口已完成。旧70039备单未派发、未测试；因#30第一轮证明共用选择器缺口，不派旧候选。本单从已提交修复候选冻结，不把旧备单补记失败或通过，不新增原票条件。

## 冻结身份

- 产品与夹具源码提交：`4715a118705a7343792fd4ad9a71de132e2aa664`，已在origin/main历史中，根模式实现已包含。
- DLL SHA256 `C0CA3BFBAE1829AEC971F93AE5F1EFD834EB26EF43FB6DCB5592369DC2840C4B`；`-ProductPath 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\local\issue4-20261016-165254996-a1f008ae\EtgMultiplayerMod.dll'`，同目录成功source-bound result.json源码HEAD同上，304源文件/8019148B。
- 原生只读输入快照 `G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-native-candidate-4715a118-20261016-165254`：detached HEAD上述提交，sparse不复制local。它与#30第二轮共用不可变源输入，但本票输出全新、测试时段不重叠，必须另开全新zcode，绝不复用跑测实例。
- 原生输入不修改，不在快照fetch/reset/rebase/提交。主控在主工作区后续改动不是本票被测输入。CodeGraph用主工作区现有索引，不创建快照索引。

| 冻结输入 | SHA256 |
| --- | --- |
| `tests/RealPlayBulletKingPattern.cs` | `4E6D6ACB6816B622E860F3AD35889717904F51C70C3640664F8FB7D8C937BC10` |
| `tests/RealPlayBulletKingInstance.cs` | `FD161D27933F65A8C1306CF4C1D52DD9EF9E0B1258EDD29A598914D5FC987810` |
| `tests/RealPlayProjectileInstanceArena.cs` | `623CCA1C68105F3F352EF9960A9439E675BB8242735E481128ECA8ED044AE4DD` |
| `tests/run_real_play_probe.ps1` | `F7F34B914CE52809F938F19666E6ED42CC2C52BAE65872D93D301FC764E2F7B7` |
| `tests/test_bulletking_homing_ring_pattern_native.ps1` | `958107EC55AFF705780BA5A613D6E074F596F3B6F976F5CC493E135B9B40C75A` |
| `tests/projectile-instances/bulletking-homing-ring-pattern.json` | `D568A8973E99FEBCA20C4FBF832991B8DD2B1527787B22D3AF10238263075434` |

沿用本票原版源码核验历史回执1095：实际PASS_SOURCE_ONLY /20检查/0失败，原版 `BulletKingHomingRing1.cs` SHA仍 `40CE5A79E13E39108D0DD185E141447E3170B81658AD9A856732974938767892`。本轮不重跑源码语法，不把历史检查当本轮新增或原生通过；是否满足本票只由下述全新原生结果和原票条件决定。

## 三条命令原文

本备单不占测试位；主控在上一票贴纸后才发本票新Dispatch。接到本票Dispatch即独占测试位，无须再等主控许可。在固定PS7内Set-Location至上述只读快照后依次执行：

```powershell
./tests/test_bulletking_homing_ring_pattern_native.ps1 -Scenario Natural -Measurement Motion -Groups 1 -Seconds 20 -ProductPath 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\local\issue4-20261016-165254996-a1f008ae\EtgMultiplayerMod.dll' -Out 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-native-candidate-4715a118-20261016-165254\build\issue31-round1-candidate2-20261016-165254-natural'
./tests/test_bulletking_homing_ring_pattern_native.ps1 -Scenario Blank -Measurement Motion -Groups 1 -Seconds 20 -ProductPath 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\local\issue4-20261016-165254996-a1f008ae\EtgMultiplayerMod.dll' -Out 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-native-candidate-4715a118-20261016-165254\build\issue31-round1-candidate2-20261016-165254-blank'
./tests/test_bulletking_homing_ring_pattern_native.ps1 -Scenario Natural -Measurement Performance -Groups 8 -Seconds 20 -ProductPath 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\local\issue4-20261016-165254996-a1f008ae\EtgMultiplayerMod.dll' -Out 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-native-candidate-4715a118-20261016-165254\build\issue31-round1-candidate2-20261016-165254-performance'
```

原版24发/组；多组同引擎帧启动各根，各自Wait45，不是每45帧发一组。Blank是真实PrimaryPlayer.ForceBlank，不自造删除/销毁事件。Performance8组真实192发，关闭逐子弹详细轨迹，不减弹/隐藏特效。每端primary仅夹具最大/当前血量1000，普通强制输入移动，finally对存活角色恢复；正常伤害/碰撞/权限保留、不改正式角色配置。增血诊断等价正常难度验收，允许倒地，不闯关碰运气。

## 原票条件与直交Gitea

你必须是本票全新独立zcode、非实现方。先读父/本AGENTS、README、主工作区两份current顶部、本交单与#31原票/评论。所有业务Shell仅固定 `C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe -NoProfile`（含Set-Location），文件阅读用专用工具；不传sandbox/审批参数，git/Gitea前清三项GIT_CONFIG环境。

只跑三条命令及必要结果读取/清理，直接写Gitea。不改产品/夹具/文档、不另建产品、不提交Git、不派第三方、不设审计、不新增条件。原票只有：恰好24发/15度/同一权威随机相位；根45帧与子独立寿命、清屏不复活；发射偏移不当半径、源客排列一致；真实完整重复模式数量/主客帧耗时；资源身份、全部正常可见弹体/特效和伤害、完整过程/清理。不能用普通环或根退出替代完整模式，也不以#30结论代替本票。

用 `./tools/gitea_api.ps1` POST `repos/admin/etg-multiplayer-mod/issues/31/comments`：`ACCEPTED / 通过` 满足则再PATCH `repos/admin/etg-multiplayer-mod/issues/31` `@{state='closed'}`；明确实现缺口 `CHANGES_REQUIRED / 退回修正`；缺必要决策/资料/外部条件 `BLOCKED / 卡住了`，两者保持open。回执含ID、源码/DLL SHA、命令原文、原始输出和文件:行号、实际负载/时长、p50/p95/p99/max/长帧、GC/在世/主客计数、根/子/Blank证据、未覆盖、进程终态、正式/存档审计（失败照录）、清理前后占用。缺样不编造，不把源码/编译冒充原生；按原票定一次状态，不继续追查新边界。

每小测后立即清理本轮运行副本/重复输入/缓存，留身份和最小证据，核绝对路径/重解析点/活跃进程/消费者。仅本轮进程与三个新Out；local不动，受阻记BLOCKED不绕过。源快照是当前必要输入，跑测方不删；主控在结算退出后将三个结果目录迁入 `multiplayer_mod/build/issue31-round1-candidate2-20261016-165254-evidence/` 留SHA/路径映射，不改历史manifest，再按实际消费者退役源快照。旧70039树清理已BLOCKED，不碰它；未运行旧候选不算失败。

**详细结果只写Gitea，不回报主控。** 一次worker_done按preamble仅带评论链接/最小receipt路径，最终一句“已直接交票 + 评论链接”，随后idle不接新任务；主控会释放关闭并核退出，不复用。
