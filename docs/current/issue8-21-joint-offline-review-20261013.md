# #8 + #21 联合离线提交准备（D19 更正版：真实依赖，主审逐项核后 sync；**D24 状态更正：候选状态＝等待既有回归修复和独立复跑，当前不可提交**）

> 主审收尾更新：K2 已提供测试层静态修订，但安全运行与五个旧入口的独立复跑尚未获接受。
> 下列 27 路径是 D19/D24 原候选，不包含 K2 后续修改的五个旧 runner 及相关审查记录，
> 不能直接作为最终提交闭包。本文件可作为待审状态文档单独同步，不代表批准产品候选同步。
> 用户已要求本批 DSH 全部收尾后发布下一版；本候选仍须先完成审查、验证和精确路径核对。

- 基线 HEAD `c8ca976117db6826c5468088f832014848a57fdb`。本清单按**真实 git status 与 runner 引用**列路径，不用死数字补表；本轮只改文档/台账，未跑测试、未生成 Temp、未删除、未 commit/push。
- D18 更正：原表标题写 11 实际只列 10，**漏 `src/EtgMultiplayerRooms.cs`**（新诊断 hook 接线所在，缺它接线不完整）；测试/driver 由「J 7 + B 3」更正为 **J 6 + B 4**（`WorkGovernorReportingTests.cs` 已在 HEAD 且未改，列为输入不列变更；未跟踪的 `tests/RoomVisibilityStubs.cs` 是 runner 必需，必须在候选里）。

## D24 状态更正（**当前不可提交**）：等待既有回归修复和独立复跑

- **K1（主审复核已确证）**：**5 个旧的 `Time.realtimeSinceStartup` 变异锚点当前全是 no-op**；**5 个旧夹具与产品 `Stopwatch` 时域分叉**。因此 **B/J 目前禁止同步（冻住）**，本清单不得当作可提交项。
- **K2**：只在**测试层**修，**尚未验收**；K1 的回归修复落地并由主审独立复跑通过之前，**不得**把 27 路径描述成「现在可安全提交」，也不得声称「全做完了」。
- **候选状态统一记为**：**等待既有回归修复和独立复跑**。`#8`/`#21` 与完整 Goal 保持 open。
- **保留**：历史已通过的回执（见文末「主审独立回执与界限」）与一切未接受边界**原样保留**，不改写成新成功、不清零旧失败。
- **hash 边界**：联合源 11 + 测试/driver 10 共 **21 条产品/测试路径的字节数/SHA256 原样保留、一个字节未动**；可变总结（3 个专项文档 + 2 个 current 文档 + 台账 JSON）**只列精确路径**，由最终 Git 提交绑定。
- **D24 铲除自引用**：原「文档/台账」表曾把**本文件自身的 SHA256** 列进表内，构成写入即失效、永不收敛的固定点；本轮已改为只列路径（见下节）。

## 联合源 11（J 9 + B 2；`src/EtgMultiplayerMod.cs` 两者共享按一次计）

| 路径 | 字节 | SHA256 | git |
| --- | --- | --- | --- |
| `src/EtgMultiplayerWorkScheduler.cs` | 57580 | `1ABC739CC8627FDB7ED6A1C41CF3094EF01BF4C34D113153F0621D00300DC2D4` | M |
| `src/EtgMultiplayerMod.cs` | 448488 | `E2B54D89466621D26B7E319D9533B2AD5A875343B3E08058D35AD1EF1D1BECC2` | M |
| `src/EtgMultiplayerWorld.cs` | 87714 | `011A77AC65888A60DDDDE264B53D31EC687504B8DF17530F5A8C03EF6EEF4F87` | M |
| `src/EtgMultiplayerProjectiles.cs` | 80291 | `9511A016AAF557F0373EFA52D0D152CB4793AE2A1A7A547BF6981D643C9A1A9F` | M |
| `src/EtgMultiplayerGoopBaseline.cs` | 108721 | `5E97F7F36AE55448A62DE79DFCA62F77E1BAACC71830F4A03927413667426058` | M |
| `src/EtgMultiplayerBlanks.cs` | 63685 | `634EAD929B225050A29C863988CFE39D5FDDBA81057068D7853204766B8BB9B3` | M |
| `src/EtgMultiplayerCannonbalrogSmokeHost.cs` | 9303 | `B357EDAF06DD639C05D165925143F71FC4BB922B18E3D627433DE484BECEB137` | M |
| `src/EtgMultiplayerMineFlayerTrailHost.cs` | 8159 | `DDDFC563D0F8B56B76D2324DAC5C1BD4961D8842D51F9EF99CED9A6F8F04B5CF` | M |
| `src/EtgMultiplayerDemonWallDeathHost.cs` | 8303 | `00F6FBDBF8B42AC897290EFACB7E2AAE97388CF9FC7F5432AB562C46B7765D0F` | M |
| `src/EtgMultiplayerRooms.cs` | 49180 | `98725AD78E8C81833AB1A3FF50892AD8042538E2C45CB0004349F165263AA766` | M |
| `src/EtgMultiplayerRoomVisibilityDiagnostics.cs` | 24536 | `EAC84C746229BA85DC8BD6A7570E3312925A542E12A409852C01C2942386F51C` | ?? |

- 归属：`src/EtgMultiplayerMod.cs` 同时含 J 预算 clock 调用点与 B 房间诊断接线，整文件提交前须联合核对；`src/EtgMultiplayerRooms.cs` 与 `src/EtgMultiplayerRoomVisibilityDiagnostics.cs` 为 B 侧，其余 8 个为 J 侧。

## 测试/driver 10（J 6 + B 4）

| 路径 | 字节 | SHA256 | git |
| --- | --- | --- | --- |
| `tests/run_work_governor_review.ps1` | 50692 | `241324846DA7CC88169CB68F38341A599CF952045F84E6DB88CF31B8F98B7EA2` | ?? |
| `tests/test_work_governor_clocks.ps1` | 14940 | `F2AD5DA08BAD4329BEB7241956F69CE7F76DE7B45C8D8B50DA1454470CF76DEB` | M |
| `tests/test_work_governor_reporting.ps1` | 12887 | `4CFAF3F535F7E7B2683C6D93641C7AA0FFA27F64B8DAB44B9BB4756937C0C524` | M |
| `tests/test_work_governor_clockbudget.ps1` | 38628 | `63A5315A65335A70674B66D0594C047038132AD23D36C9641F9A50A220202DF4` | ?? |
| `tests/WorkGovernorClockTests.cs` | 5727 | `E97E57DEB626AE631774B60EBB94617CE38553F451A76E10F93B0A74E38DED35` | M |
| `tests/WorkGovernorClockBudgetTests.cs` | 22073 | `262CC14083503B10F9FA36B1BFA0360AF1FB1CD9BEA3073F0F0045C59DE52C36` | ?? |
| `tests/test_room_visibility_authority.ps1` | 40543 | `01146675E2D401FFBAC61B9FB9E96B0FDAC162BB70336ADFEC594233EBAF2F70` | ?? |
| `tests/RoomVisibilityAuthorityTests.cs` | 25066 | `AB4E8B39C9A2648A9F410961E4AFC89CC070150F94A7264CC67114B8BA89BEAF` | ?? |
| `tests/RoomVisibilityDiagnosticsTests.cs` | 53181 | `0E1842FE7C78A142307F6AD4D4AEF59C232C5B50C39E4506DB1472D52449183A` | ?? |
| `tests/RoomVisibilityStubs.cs` | 12144 | `C10ED4BA3284187CE4B414D433886455A199164AD7910298251D82CC4682EEDD` | ?? |

- 已在 HEAD 且未改、**只作输入不列本次变更**：
  | `tests/WorkGovernorReportingTests.cs` | 15472 | `CA0BA6E074D95387FD6CBF07CF42D04BE47B39C6674ADA5DBCEDE386DDB2D784` | HEAD |
  | `tests/R6LegacyBudgetReference.cs` | 4664 | `4690FDC4651709C13B799EC45F003C2D9A09CA7F3B90D04CC284D1D5729B9B80` | HEAD |

## 文档/台账等可变总结（**只列精确路径；字节/SHA 由最终 Git 提交绑定，不在本清单伪造稳定字节**）

以下 6 条是会继续更新的文件（3 个专项文档 + 2 个 current 文档 + 1 个台账 JSON），本表只列路径并由最终提交绑定。主审更正 D24 的解释：其他文件的散列可以有效标识某个时点的快照，并非写入本表就会立即失效；真正的自引用问题是把本文件完整内容的 SHA256 写回本文件。本表移除自身散列，避免该循环；外部快照身份仍须按实际读取时点核对。

| 路径 | 绑定方式 |
| --- | --- |
| `docs/current/issue8-21-joint-offline-review-20261013.md` | 最终 Git 提交绑定 |
| `docs/current/issue8-dsh-clock-budget-review-20261013.md` | 最终 Git 提交绑定 |
| `docs/current/issue21-dsh-visibility-review-20261012.md` | 最终 Git 提交绑定 |
| `tools/sync_implementation_progress.json` | 最终 Git 提交绑定（本任务只列路径，**未编辑**） |
| `docs/current/PROJECT_STATUS.md` | 最终 Git 提交绑定 |
| `docs/current/NEXT_GOAL.md` | 最终 Git 提交绑定 |

- 上表只承诺**路径存在与最终提交身份**；其内容以最终 commit 的实际 blob 为准，本清单不再复制会自我失效的字节/hash。
- 历史更正保留：已提交的 #12 seat 专项 `docs/current/issue12-dsh-session-seat-integration-20261013.md` **不在本次候选**；应列当前未跟踪的 B 专项 `docs/current/issue21-dsh-visibility-review-20261012.md`。原文「B/J 专项本轮只列当前 hash、不编辑」是 D19 当时的事实，**D24 起改为只列路径**，不再列 hash。

## 精确 27 条候选路径（**当前状态：等待既有回归修复和独立复跑；不可描述为「现已可安全提交」**）

> D24 更正：K1 主审复核确证 **5 个旧 `Time.realtimeSinceStartup` 变异锚点当前全是 no-op**、**5 个旧夹具与产品 `Stopwatch` 时域分叉** → **B/J 禁止同步**；K2 只在测试层修、尚未验收。以下保留为路径候选，提交前置条件未满足。

 1. `src/EtgMultiplayerWorkScheduler.cs`
 2. `src/EtgMultiplayerMod.cs`
 3. `src/EtgMultiplayerWorld.cs`
 4. `src/EtgMultiplayerProjectiles.cs`
 5. `src/EtgMultiplayerGoopBaseline.cs`
 6. `src/EtgMultiplayerBlanks.cs`
 7. `src/EtgMultiplayerCannonbalrogSmokeHost.cs`
 8. `src/EtgMultiplayerMineFlayerTrailHost.cs`
 9. `src/EtgMultiplayerDemonWallDeathHost.cs`
10. `src/EtgMultiplayerRooms.cs`
11. `src/EtgMultiplayerRoomVisibilityDiagnostics.cs`
12. `tests/run_work_governor_review.ps1`
13. `tests/test_work_governor_clocks.ps1`
14. `tests/test_work_governor_reporting.ps1`
15. `tests/test_work_governor_clockbudget.ps1`
16. `tests/WorkGovernorClockTests.cs`
17. `tests/WorkGovernorClockBudgetTests.cs`
18. `tests/test_room_visibility_authority.ps1`
19. `tests/RoomVisibilityAuthorityTests.cs`
20. `tests/RoomVisibilityDiagnosticsTests.cs`
21. `tests/RoomVisibilityStubs.cs`
22. `docs/current/issue8-21-joint-offline-review-20261013.md`
23. `docs/current/issue8-dsh-clock-budget-review-20261013.md`
24. `docs/current/issue21-dsh-visibility-review-20261012.md`
25. `tools/sync_implementation_progress.json`
26. `docs/current/PROJECT_STATUS.md`
27. `docs/current/NEXT_GOAL.md`

## 主审独立回执与界限
- **#21 comment340**：正常 `diagnostics 86/0`、`authority 43/0`、真实出口 0；`hostLimited=3` 仅 Harmony 安装身份（普通 CLR 因 Unity ECall 未执行），不外推原生；runner `01146675E2D401FFBAC61B9FB9E96B0FDAC162BB70336ADFEC594233EBAF2F70` 前后不变；回执 `local/dsh-roomvis-20261013-main-v2-0d567cb3/summary.json` 1126 B/`C1808EDC9226494D07924BB3CD34D339AB05961F6F6159B2D01D7B1423985B31`、`source-manifest.json` `578A2C19A1D07F91F6E978E6C7C3F1EBDF4EE9209609BCE61678786A1D101370`；Temp 三二进制 108544→0 根回查不存在。
- **#8 comment367**：driver `241324846DA7CC88169CB68F38341A599CF952045F84E6DB88CF31B8F98B7EA2` 正常 exit0/PASS/fullyClean=true；cleanup 写入冲突 exit5/WRITE_FAILED、writeFailures=1 且清理事实 fullyClean=true；18 输入 fence 无差异、6 child EXITED/drained；两 Temp 4537292→0 根回查不存在。回执 12904 B/`B983CB48…` 与 14044 B/`5BE4BEDB…`。
- **F16 更正后的 #4/346**：三阶段 301 源码逐项绑定，全部 11 联合源存在且当前 SHA 与其一致（本次只做存在性与 SHA 核对，不重跑 compile）；comment346 全量 compile 只对其冻结版本成立，不外推当前所有 WIP。
- 界限：黑屏根因未写已修；原生房间处理/四端/性能/Unity/真实网络未验；用户 RoomPresentation WIP、Protocol132、A/C/E/G 产品排除且未动；`#8`/`#21` 与完整 Goal 保持 open，主审逐项核完才 sync。
