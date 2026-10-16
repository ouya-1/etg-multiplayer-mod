# #32 第一轮独立原生跑测交单（已冻结备单，尚未派发）

票：<http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/32>
固定 ID：`PATTERN-BOSS-BULLETKING-CRAZY-SPIN`；原生实例 `bulletking-crazy-spin-pattern`。
票型：**还欠实现 → 本票入口已接通，只欠跑测**。不因旧票“未接线/未执行”继续留在实现阶段；此前源码核验不是本轮原生通过。

## 冻结身份

- 产品与原生夹具源码提交（已提交、已在 origin/main）：`3d139fdc3f872ef4be9a8a0d7d96431b8b9ec890`。
- `-ProductPath 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\local\issue4-20261016-172724581-07674f5a\EtgMultiplayerMod.dll'`
- DLL SHA256：`426B4A5855CDD09151AA4B4392AA70C627C8AABBB492781DDBB08A1501CEE1BB`。
- 同目录 `result.json` 为成功 compiled/RETAINED manifest；304 产品源文件/8019148B未修改。编译私有产品临时目录3957964B/4文件 → 0B/0文件；开发夹具仅编译exit0、PS解析0，未启动游戏，临时生成物957501B → 0B，保留 `build/issue32-implcompile-20261016/compile.ps1`、`compile.log`。
- **实际原生入口只从独立冻结快照执行**：`G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-native-candidate-3d139fdc-20261016-172724`。这是共享Git对象的稀疏只读源码输入，不是实现工作区、不创建另一个agent；固定 HEAD 为上述提交。没有复制 `local/`、`.codegraph` 或正式游戏文件。1764文件35072040B，来源/必要输入SHA见主工作区 `build/issue32-freeze-20261016/identity.json`。
- 该快照原生输入不随主工作区后续实现变化，禁止改源码、DLL、用例或下列输出。主工作区的后续HEAD和本次被测提交分开记录，不声称相同。

| 冻结快照输入 | SHA256 |
| --- | --- |
| `tests/RealPlayBulletKingCrazySpin.cs` | `08EA4F656825420FD007C33853B51B65E55F1A3706FC9240BA30B5A15EBE1F53` |
| `tests/test_bulletking_crazy_spin_native.ps1` | `E0BB753F57764D956724F8F9D15567DE21F5EAAC1FDC9E53CB4C1E8A356BF079` |
| `tests/run_real_play_probe.ps1` | `06FF1B068D8CF65FB766AD096ADD23D64C15553B054F63C187CF608695B921E4` |
| `tests/projectile-instances/bulletking-crazy-spin-pattern.json` | `FD06E8CC66558C1F019BBB5A49185BCFBCA8AAEB7F8294EA104C52F15BE85DE7` |

## 固定命令

**本文件当前仅备单。只有主控交给全新独立 zcode 且唯一实机位空闲后才执行。** 不在有其他 Native/双端/真游戏时启动；不等待/轮询别票。非游戏离线任务可由其他新终端按独立票/用例和build目录并行，但不能代替本票原生关闭条件。

所有业务Shell用固定 `C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe -NoProfile`，包括 Set-Location/git/Orca/Gitea；不传sandbox/审批参数。文件阅读用专用Read。git/Gitea前清掉 `GIT_CONFIG_KEY_0`、`GIT_CONFIG_VALUE_0`、`GIT_CONFIG_COUNT`。先读主工作区及父目录AGENTS、README、两份current入口；需要CodeGraph时在主工作区查询，不为快照重建索引。

原生命令必须在冻结快照目录执行；两个全新输出目录均属于本票，不覆盖别票：

```powershell
Set-Location 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-native-candidate-3d139fdc-20261016-172724'
./tests/test_bulletking_crazy_spin_native.ps1 -ProductPath 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\local\issue4-20261016-172724581-07674f5a\EtgMultiplayerMod.dll' -Measurement Motion -Groups 1 -Seconds 20 -Out 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-native-candidate-3d139fdc-20261016-172724\build\issue32-round1-20261016-172724-motion'
./tests/test_bulletking_crazy_spin_native.ps1 -ProductPath 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\local\issue4-20261016-172724581-07674f5a\EtgMultiplayerMod.dll' -Measurement Performance -Groups 8 -Seconds 20 -Out 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-native-candidate-3d139fdc-20261016-172724\build\issue32-round1-20261016-172724-performance'
```

读清任务/身份后直接执行，不先写详细计划或逐层审核产品；两条固定命令各执行一次。跑测方不是本轮实现方，只跑票面命令、读必要结果/最小故障定位、清理并直接写回票面；不改产品/夹具/文档、不提交Git、不新增关闭条件、不派第三方复核。

## 只按本票原关闭条件定状态

- 配置中的**原版普通** `BulletKingCrazySpin1`：29波×6发，间隔6逻辑帧、角增量37度；末波64发，普通分支速度8，不混入Hard的13；合计238，真实 `default_novfx` 原版资源身份单独记录。
- 同一权威时间基准核逐波次序、相位、无重复与真实结束、客户端接收/阵列；不以自写扇形、其他弹种或仅源码/编译代替原版原生序列。
- 单组真实238发与8组重叠1904发分别结果；Performance不开详细逐弹轨迹，记录实际在场数/积压、样本时长、p50/p95/p99/max/长帧与GC/双端计数。保持全部可见弹体、原生特效及正常伤害/碰撞，不减少弹丸或隐藏特效。
- 实机长期授权有效，允许倒地。两端角色夹具血量1000，仅本轮作用并恢复，不改正式角色配置，不取消伤害/碰撞/权限；用户已明确增血诊断等价正常难度验收。
- 精确身份、原始输出/文件:行号、未覆盖、进程终态、正式/存档审计和清理前后占用必须如实，不以断言/日志行数作为完成率。

测试后立即按既有策略清理自己拥有的运行副本/缓存，核绝对路径、重解析点、实际依赖和进程。保留必要输入与最小证据；`local/`不动，必须涉及时仅 `tools/prune_local.ps1`。受阻记BLOCKED与残留，不绕过。原生输出位于快照内，主控在实例结算退出后把清理后的必要证据迁存主工作区 `build/issue32-round1-20261016-172724-evidence/`，逐文件核SHA并保留映射，再退役本轮不再需要的源码副本；迁移不伪称回收，原manifest不改。

## 直接交 Gitea，不回传主控报告

使用 `./tools/gitea_api.ps1`（主工作区或同提交快照中脚本均可）：
- POST `repos/admin/etg-multiplayer-mod/issues/32/comments`，回执与中文贴纸：`ACCEPTED / 通过`、`CHANGES_REQUIRED / 退回修正`、`BLOCKED / 卡住了`。
- 仅整票关闭条件满足才「通过」，再 PATCH `repos/admin/etg-multiplayer-mod/issues/32`，`@{state='closed'}`；其他保持开启。
- 回执列票号/固定ID、源码提交/DLL SHA、命令原文/原始输出、负载/实际样本时长/帧耗时分位数、未覆盖、进程/审计/清理。没有文件:行号或命令原始输出不算证据；没数据就写没有，不扩大调查。
- 按本轮注入preamble完成一次worker_done结算（transport只说明已直交Gitea及评论链接，不回传详细结果），随后idle，不接新任务；主控按用户授权立即释放关闭并核退出。每次不同跑测必须新开zcode，本实例不复用。
