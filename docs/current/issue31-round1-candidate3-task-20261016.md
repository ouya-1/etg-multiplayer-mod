# #31 第一轮独立原生跑测·候选三

票 <http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/31>；ID `PATTERN-BOSS-BULLETKING-HOMING-RING`，实例 `bulletking-homing-ring-pattern`。

票型：**只欠跑测**。本票专项直接构造库存原版 `BulletKingHomingRing1` 类型，经原生 `BulletScriptSource`、真实actor/bank执行；原版Top、SmokeBullet、资源、伤害、碰撞不替换，不自写圆环。此前主控把“必须挂在Boss当前攻击菜单”加成了额外前置，现已去掉本票的该前置；不声称已发现自然攻击挂接。#30仍按回执1890卡住，不恢复或第三次重试。两份旧#31备单70039/4715都未派发/未测试，不补记失败/通过。

## 冻结身份

- 产品与原生夹具源码提交：`54827ce77381167f46f140da413be6f9773b6f2c`，已提交并在origin/main历史中。
- `-ProductPath 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\local\issue4-20261016-174315323-0abba7e6\EtgMultiplayerMod.dll'`
- DLL SHA256：`25F59EFE308E82F49819A835858660962FEEEEC3F3FBF8243BDF1F7B71D66DD0`，同目录 `result.json` 成功compiled/RETAINED、baseline.head同上，产品304源文件8019148B未修改。
- 原生仅在独立冻结输入 `G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-native-candidate-54827ce7-20261016-174315` 执行，detached HEAD固定上述提交，不跟随主工作区后续实现；1765文件35081215B，没有复制local/.codegraph。身份与SHA见主工作区 `build/issue31-candidate3-freeze-20261016/identity.json`。
- 开发夹具编译exit0，仅编译未起游戏，临时生成物958013B→0B，保留 `build/issue31-candidate3-implcompile-20261016/compile.ps1`、`compile.log`；本候选产品构建临时3957964B/4文件→0B/0文件。开发编译不是本轮原生通过。

| 冻结输入 | SHA256 |
| --- | --- |
| `tests/RealPlayBulletKingPattern.cs` | `DE65278C28758C3B137A10D9A8C34AC6F6D3C6781136AE928C9A8CF638E6FAB6` |
| `tests/RealPlayBulletKingInstance.cs` | `7F3BD10A43AF23467A64B7555247D1FB8036E9C41A4496A13DB1656A3D0D9125` |
| `tests/test_bulletking_homing_ring_pattern_native.ps1` | `958107EC55AFF705780BA5A613D6E074F596F3B6F976F5CC493E135B9B40C75A` |
| `tests/run_real_play_probe.ps1` | `06FF1B068D8CF65FB766AD096ADD23D64C15553B054F63C187CF608695B921E4` |
| `tests/projectile-instances/bulletking-homing-ring-pattern.json` | `18F5FB041C4B36D3CD7F69426ECB9278BF1BDB7DC2016985ED99F3B945310A03` |

沿用本票历史源码回执1095（PASS_SOURCE_ONLY/20检查），原版 `BulletKingHomingRing1.cs` SHA `40CE5A79E13E39108D0DD185E141447E3170B81658AD9A856732974938767892`；本轮不重跑语法或冒充新增实机证据。只根据下列三条新原生命令和原票关闭条件定状态。

## 三条固定命令

主控交本单时#30实例已结算、关闭且EtG计数0；你是本票全新独立zcode，不复用旧任务实例。**实机（双端/真游戏/Native）同一时间只允许1个任务，绝不并发**；三命令依次执行，不自行启动别票、不等待/轮询别票。纯离线其他票可并行，各有独立票号/用例/build目录，但不能覆盖本票产物或代替原生条件。

所有业务Shell只能固定 `C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe -NoProfile`，包括Set-Location/git/Orca/Gitea；不使用bash的cd/head/ls作业务或文件阅读，文件用专用Read。不传sandbox/审批参数；git/Gitea前清 `GIT_CONFIG_KEY_0`、`GIT_CONFIG_VALUE_0`、`GIT_CONFIG_COUNT`。先读主工作区/父AGENTS、README、两份current顶部；需要CodeGraph时从主工作区查询，不为快照重建索引。读清身份和票面后直接执行，不先写详细计划、逐层审核产品或新增条件。

```powershell
Set-Location 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-native-candidate-54827ce7-20261016-174315'
./tests/test_bulletking_homing_ring_pattern_native.ps1 -Scenario Natural -Measurement Motion -Groups 1 -Seconds 20 -ProductPath 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\local\issue4-20261016-174315323-0abba7e6\EtgMultiplayerMod.dll' -Out 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-native-candidate-54827ce7-20261016-174315\build\issue31-round1-candidate3-20261016-174315-natural'
./tests/test_bulletking_homing_ring_pattern_native.ps1 -Scenario Blank -Measurement Motion -Groups 1 -Seconds 20 -ProductPath 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\local\issue4-20261016-174315323-0abba7e6\EtgMultiplayerMod.dll' -Out 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-native-candidate-54827ce7-20261016-174315\build\issue31-round1-candidate3-20261016-174315-blank'
./tests/test_bulletking_homing_ring_pattern_native.ps1 -Scenario Natural -Measurement Performance -Groups 8 -Seconds 20 -ProductPath 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\local\issue4-20261016-174315323-0abba7e6\EtgMultiplayerMod.dll' -Out 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-native-candidate-54827ce7-20261016-174315\build\issue31-round1-candidate3-20261016-174315-performance'
```

每条只执行一次；三个全新build目录互不覆盖，冻结源码/DLL不改。源快照中入口及SHA才是本次身份，主工作区后续HEAD不是被测夹具。

## 只沿原票关闭条件

- 每次原版恰好24发/15度，共用同一权威随机相位，不用普通环诊断替代。
- 原版根Wait45结束与子弹独立寿命，真实清屏终止不复活；Blank使用原生PrimaryPlayer.ForceBlank，不造删除事件。
- 核发射偏移不当半径、源端与客机排列；原生source/接收/运动/结束数据不足就如实写不足。
- 8个原版根同引擎帧启动，各自Wait45（不是45帧组间隔），真实192发。Performance关闭逐弹详细轨迹，保留实际数量/在世/GC/双端帧耗时；不减弹、不隐藏特效，不以根退出替代完整模式。
- 每端primary夹具最大/当前血量1000，正常强制输入移动、finally恢复；不改正式角色配置，不取消伤害/碰撞/权限。用户已明确增血诊断等价正常难度验收，允许倒地。
- 回执完整身份、原始输出/文件:行号、实际负载/样本时长、p50/p95/p99/max/长帧、未覆盖、进程终态、正式/存档审计与清理前后占用。无样本不编造，不把编译/离线替身写成原生通过，不追加原票之外的验收。

只跑上述命令、读取必要结果/最小故障定位、清理并直接交Gitea。不改产品/夹具/文档、不提交Git、不派第三方复核、不写长分析给主控。

每小测后立即清理自有运行副本/重复输入/缓存，核绝对路径、重解析点、活跃进程和依赖，保留最小证据/必要输入。local不动，必须涉及时只用tools/prune_local.ps1；受阻记BLOCKED及残留，不绕过。源快照是当前真实输入，不删；本票结算退出后主控将清理后结果迁入 `multiplayer_mod/build/issue31-round1-candidate3-20261016-174315-evidence/`，核SHA留映射再退役不再需要的副本，原manifest不改、移动不算回收。

## 直接写票面，不回传主控

用 `./tools/gitea_api.ps1`：POST `repos/admin/etg-multiplayer-mod/issues/31/comments` 写完整回执和中文贴纸 `ACCEPTED / 通过`、`CHANGES_REQUIRED / 退回修正` 或 `BLOCKED / 卡住了`。仅整票满足才通过并 PATCH `repos/admin/etg-multiplayer-mod/issues/31` `@{state='closed'}`；否则保持open，明确修正点或缺失决策/资料/外部条件。结果只按本票原条件，不以#30贴纸替代本票，不继续追查新边界。

发帖后按preamble仅一次worker_done结算，transport只给已直交票面和评论链接/最小receipt路径，不回传详细报告；随后idle，不接新任务，主控释放关闭并核退出。每轮都新开zcode，不复用。
