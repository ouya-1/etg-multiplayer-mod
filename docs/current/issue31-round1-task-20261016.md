# #31 第一轮独立跑测交单（2026-10-16，备单未派发）

票 <http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/31>。固定 ID `PATTERN-BOSS-BULLETKING-HOMING-RING`，实例 `bulletking-homing-ring-pattern`。

票型原为**还欠实现**：已补原版 HomingRing1 根模式独立入口、只读根脚本观察、原生 ForceBlank 用例及共享接线；现在只欠本轮独立跑测定状态。开发编译不是原生通过，接线完成即排入测试位，不继续加条件。

## 冻结身份

- 已提交/推送的产品和夹具源码：`70039dcfcd9423d10231efc9c4dd6f4f0af7238e`，提交信息仅 `refs #31`。
- 独立冻结 linked worktree（本票三个原生用例和源码核验都在此执行）：`G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-frozen-issue31-20261016-162640`，detached HEAD 固定为上述提交；Orca 实例 `85665e6e-2b83-49a0-b26c-84c649267e52`。
- `-ProductPath 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\local\issue4-20261016-162640374-a5be313c\EtgMultiplayerMod.dll'`
- DLL SHA256：`98FD20BC9206D86E1166F5F970F859D60CA71BE32BC12683E5711F9B4F553C80`。同目录成功的 source-bound `result.json`，源码 HEAD 同上，304文件/8019148B。
- 必要原版源码 `decompiled/BulletKingHomingRing1.cs` 与两个 Roslyn DLL 已逐文件比 SHA 复制至冻结树，共26117393B；来源/身份：主工作区 `build/issue31-frozen-fixture-20261016/identity.json`，不入 Git。
- 产品构建临时目录3957964B/4文件→0B/0文件。开发 fixture 编译 exit=0，两份PS解析0错误；本轮生成 guard/DLL923197B→0B，仅留 `build/issue31-implcompile-20261016/compile.ps1` 与原始编译日志，没有原生执行或通过声明。

| 冻结输入 | SHA256 |
| --- | --- |
| `tests/RealPlayBulletKingPattern.cs` | `4E6D6ACB6816B622E860F3AD35889717904F51C70C3640664F8FB7D8C937BC10` |
| `tests/RealPlayBulletKingInstance.cs` | `B3F8F3E3C0509726A91429942E1657C6F2EB884C02CCCF7C4229C7D3D9B757CF` |
| `tests/RealPlayProjectileInstanceArena.cs` | `623CCA1C68105F3F352EF9960A9439E675BB8242735E481128ECA8ED044AE4DD` |
| `tests/run_real_play_probe.ps1` | `F7F34B914CE52809F938F19666E6ED42CC2C52BAE65872D93D301FC764E2F7B7` |
| `tests/test_bulletking_homing_ring_pattern_native.ps1` | `958107EC55AFF705780BA5A613D6E074F596F3B6F976F5CC493E135B9B40C75A` |
| `tests/projectile-instances/bulletking-homing-ring-pattern.json` | `D568A8973E99FEBCA20C4FBF832991B8DD2B1527787B22D3AF10238263075434` |

其余真实编译输入由 runner 冻结记录。冻结树的源码/夹具、必要输入、DLL及以下输出不再改变或覆盖。主控在主工作区继续下一票，不是本票的原生输入。冻结树 HEAD 有意固定，不在里面提交、fetch、reset、rebase或跟随之后的 origin/main；只由主工作区负责提交同步。冻结树 current 是旧提交原件，最新排期先读主工作区两份 current 顶部和本交单，不得按旧排期继续等待。CodeGraph 查询使用主工作区现有索引，不为冻结树创建索引。

## 独立命令原文

备单本身不占测试位；主控仅在上一票定状态后创建本票**全新** Dispatch。获得本票 Dispatch 即本票独占测试位，可直接在上述冻结工作树依次执行，不需再向主控申请或等待：

```powershell
./tests/test_projectile_instance.ps1 -ProjectileId PATTERN-BOSS-BULLETKING-HOMING-RING -Out 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-frozen-issue31-20261016-162640\build\issue31-round1-20261016-162640-source'
./tests/test_bulletking_homing_ring_pattern_native.ps1 -Scenario Natural -Measurement Motion -Groups 1 -Seconds 20 -ProductPath 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\local\issue4-20261016-162640374-a5be313c\EtgMultiplayerMod.dll' -Out 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-frozen-issue31-20261016-162640\build\issue31-round1-20261016-162640-natural'
./tests/test_bulletking_homing_ring_pattern_native.ps1 -Scenario Blank -Measurement Motion -Groups 1 -Seconds 20 -ProductPath 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\local\issue4-20261016-162640374-a5be313c\EtgMultiplayerMod.dll' -Out 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-frozen-issue31-20261016-162640\build\issue31-round1-20261016-162640-blank'
./tests/test_bulletking_homing_ring_pattern_native.ps1 -Scenario Natural -Measurement Performance -Groups 8 -Seconds 20 -ProductPath 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\local\issue4-20261016-162640374-a5be313c\EtgMultiplayerMod.dll' -Out 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-frozen-issue31-20261016-162640\build\issue31-round1-20261016-162640-performance'
```

原版根脚本创建24发原版 SmokeBullet，每组保留原生随机相位/15度分布/真实偏移；多组是同引擎帧启动各自的原版根脚本，各根自身 Wait(45)，不是每45帧发一组。Blank 调用原生 `PrimaryPlayer.ForceBlank()`，不自造删弹/销毁事件、不取消碰撞/权限。Performance 8组真实192发，逐子弹详细轨迹关闭，不减弹或隐藏特效。Motion/Blank 的样本长度以真实结果为准，不捏造到20秒。

本轮每端 primary player 仅测试夹具最大/当前血量1000，finally对存活角色恢复原值，普通强制输入移动，保留原生伤害/碰撞/权限；不改正式角色配置。增血诊断等价正常难度验收，允许倒地；不重复闯关碰运气。

## 跑测方仅做两件事

你必须是本轮全新独立 zcode、非实现方。先读父/本 AGENTS、README、主工作区 current 顶部和 Gitea #31 原票/相关评论；先 CodeGraph 后搜索。所有业务 Shell 仅固定 `C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe -NoProfile`，不传 sandbox/审批参数；文件用专用工具。git/Gitea 前清 `GIT_CONFIG_KEY_0`、`GIT_CONFIG_VALUE_0`、`GIT_CONFIG_COUNT`。

只跑上述票面命令及必要观察/清理，然后直接写 Gitea。不改产品/夹具/文档、不构建别的产品、不提交 Git、不派第三方、不设独立审计轮、不新增关闭条件。**只按原票**：原版24发/15度/同权威随机相位、根45帧与子弹独立寿命、清屏不复活、偏移不混作半径、源/客排列一致；真实完整模式多组负载及主客帧耗时。不能用普通环或根退出代替完整模式；#30 子弹通过或 Source-only/编译不足以关 #31。缺样/失败如实记录，交一次状态，不把测量拆得更细当作进展。

回执 POST `repos/admin/etg-multiplayer-mod/issues/31/comments`，通过再 PATCH `repos/admin/etg-multiplayer-mod/issues/31` `@{state='closed'}`，均用本树 `./tools/gitea_api.ps1`：
- `ACCEPTED / 通过`：原票全部满足，贴纸并关票。
- `CHANGES_REQUIRED / 退回修正`：写明确实现缺口/修正点，保持 open。
- `BLOCKED / 卡住了`：写缺必要业务决策/资料/外部条件，保持 open。

回执含票号/ID、源码与DLL SHA、命令原文、原始输出/文件:行号、实际负载/时长、p50/p95/p99/max/长帧、GC/真实在世/主客计数、根/子生命周期与Blank证据、未覆盖、进程终态、正式文件/存档审计、每次清理前后占用。无证据不编造，离线/编译不算原生通过。

每个小测结束立即清理本轮生成运行副本/重复编译输入与缓存，留必要身份、最小证据/轻量结果；核路径/重解析点/进程/消费者，只管本轮进程与全新输出。`local/` 不动，必须清时只用 `tools/prune_local.ps1`；受阻如实 BLOCKED/残留，不绕过。完成保留清理后的四个 build 结果目录，不自行删除冻结树；主控在你结算退出后把必要结果归档主工作区 `build/issue31-round1-20261016-162640-evidence/`，记录逐文件身份/路径映射，再删除可再生冻结树及3份重复输入。票面写原路径与后续归档位置，归档不是新审计。

**结果详细内容只写 Gitea，不回报本会话。** 按注入 preamble 发一次 `worker_done`，transport只含评论链接与最小回执路径。最终自然语言也只允许一句“已直接交票 + 评论链接”，不复述结果/数据/边界；随后 idle、不接新任务，主控会释放关闭并核退出，不复用。
