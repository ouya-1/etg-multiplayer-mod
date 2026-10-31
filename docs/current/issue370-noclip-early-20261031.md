# #370 无剪辑终点补窗：有效计划死亡（2026-10-31）

## 范围与基线

关联 [#370](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/370)。本轮从已同步 `871b6180544f1e5ee188d494bd955509eb3697bf` 继续，仅新增 `tests/fixtures/enemy-roster/roster-370-noclip-early.tsv`：Chicken 第五列追加现有合法 `dwell=2`，另五条数据与原名单相同，注释另写。**没有修改产品、量具 C#、500 ms 判据或原生组件；没有重新构建产品 DLL。** 原 `native-370z3` 的失败与未知致死来源不改写。

本轮显式环境默认仍为 30 秒，源码 fallback 是 9 秒；Chicken 单行 2 秒覆盖默认。客机既有采样预算也减少 28 秒、后续条目前移，不能称只改变主机时轴。两具 Chicken/Snake 是直接生成对应 prefab，本窗不代替 #371 的变形前后迁移验收。

轻量结果及来源校验值：[本轮回执](issue370-noclip-early-20261031.json)。原始游戏日志、个人存档与生成程序集不入 Git。

| 身份 | 值 |
|---|---|
| 原生候选 index tree | `950be72614ac9bfda240d122a3de817c89c64058` |
| 单文件暂存补丁 SHA256 | `6b1b4d3e0de102b996553c977d33121e4514d9e9cc82815237794b2635f2ae79` |
| 新 TSV SHA256 | `5e26e8b279eb3856a231aef33181012af71ba658281d88d305ffd2529bf69800` |
| 产品 DLL SHA256 | `a6169bd3a81d6c7d43cd21c1dd9d345cc8b3e9b86382eabee1c7b8a37c11a86a` |
| 产品源码集合摘要 | `83E1C4D980A2662B94C0168A1F19C50364FD761F3F70D0FB34C1A4D0346DF0F7` |
| 本轮实际探针 DLL SHA256 | `b84c53e9a5cba6fbeef855065623fd796fcffbdea410fdd756c1b38645e4d6d0` |

## 执行与独立核验

前检由独立 checker 一次执行 diff check、终点 52 测试、旧根 14 自测，各 exit 0；2069 项前后测量摘要相同。没有把前检作为编译或原生通过。

原生输出预先指定为新目录 `build/native-370z4`；同一时间仅这一双端窗口。既有 `test_floor_progression_native.ps1` 加载上述候选，`Floors=1 / Seconds=300 / TimeoutSeconds=900`，显式开启 shard/death-drop/child trace，外层超时 960 秒。流程自然结束、exit 0、A/B owned process 均 disposed、failures=[]；状态仍是 `NATIVE_OBSERVED_REVIEW_REQUIRED`。完整 before/after 输入回执均为 `e5ada5017ea4966f3eff0a253f723f9c3e7057555978578d2f8edee1903208e1`；这是两份清单文件各自的 SHA256，不是每个输入的 hash。

### 三具有效终点

| 目标 | wire / 客机本端 instance | OWNER.tc | 首次 OnPreDeath.tc | KILL.tc | GONE.tc | KILL→GONE ms | OnPreDeath→GONE ms |
|---|---|---:|---:|---:|---:|---:|---:|
| Chicken | 60 / -107962 | 691535765 | 691535781 | 691535781 | 691535828 | 47 | 47 |
| Snake | 61 / -116710 | 691568296 | 691568296 | 691568296 | 691568328 | 32 | 32 |
| Mouser | 62 / -126710 | 691600796 | 691600796 | 691600812 | 691600890 | 78 | 94 |

独立 `v-z4-noclip-terminals` 在 12 调查调用/6 文件内反驳核验：击杀前本具仍 dead=0，OWNER 后出现本具首次原生 OnPreDeath，随后 KILL；客机 LIFE/GONE/END 绑定同一 wire/GUID/role 及本端 instance。Mouser 离开容器后仍有缓存对象采样，不是用容器缺项代替销毁。该确认依赖首次 OnPreDeath 和击杀前状态，**不是只看 `EnemyRosterKill` 对已死 health 也会返回 true 的 `dead=1`**。

三个无剪辑目标均有有效观测、各自 `OK`，没有 unobserved/errors。原分析器整体 **partial** 保留；独立 `v-z4-mixed-status` 确认直接原因仅为 WallMimic 的非空 erase 集合，两个 CONTROL 不触发 partial，不能把 partial 解释成这三具缺项。外层汇总脚本 exit 0 是结果生成成功，不是直接 CLI 或产品验收通过。

有剪辑控制 AngryBook / Mimic_Black 的 KILL→GONE 为 391 / 500 ms；WallMimic 实际 `method=erase` 为 78 ms，均单列，不套无剪辑验收。TickCount 差是轮询读数，不是连续时间精确销毁延迟；renderer.enabled/active 与 lastDrawn 不是像素证明。

### 同窗碎片与死亡阶段

独立 checker 三项各执行一次、各超时 120 秒，命令带 `-I -B -X utf8`。本次没有控制台 `UnicodeEncodeError`，但**原判据结果仍为 death-stage exit 1/failed、death-drop exit 1/failed、root-match exit 3/partial**。文件名沿用旧包装，正文须区分 PreDeath 阶段报告与 drop/shard 通道统计，不互换口径。

- Chicken / Mouser / AngryBook / Mimic_Black 的碎片记录为 9/9、1/1、6/6、9/9。分析器自报共 25 对、未配/未落地均 0；独立核验有限确认这些行数与目标对应，原行没有 seq 且部分键重复，**不把 25 对升级为唯一同 seq 全量核验或像素通过**。
- AngryBook 主机首次 OnPreDeath `691633312`，首 shard tx `691633812`，客机首 rx `691633828`：500 + 16 = **516 ms，LATE**。16 ms 通道差不能代替票面 500 ms 总门；不归因未取证的主机延迟原因，也不据此代怒书四色/Necronomicon通过。
- Snake 无碎片组件，碎片轴 N/A，不是重放成功；另一通道仍列 unobserved/failed，原件保留。
- WallMimic 实际是 erase，两个旧报告对 0 碎片套常规 `[6,8]` 卡并判 `NO_SHARDS:ANIMATOR_STOPPED` / `CARD_EXPECTS_SHARDS_BUT_NONE`。失败保留，但这不证明常规 health 死亡的产品缺陷。
- 本窗没有 D3 正例，0/0 只能说明未观测，不能区分未触发和漏捕获，更不能判通过。

以上失败边界由独立 `v-z4-death-stage` 在 11 调查调用/6 文件内核验。

### 退役前身份核对与审计

独立 `c-z4-retirement-inputs` 一次固定脚本重新核对声明输入/引用与候选、当前 index/补丁/源码集合、四份产品 DLL、三份 probe、Roster 编译清单、原始日志 SHA 及最小 SOURCE/原行号摘录文本，保留三项 failed/partial 的结果/log SHA。2106 项 before/after 输出文件 SHA 同为 `2b191bbcd5a93fba168ea7ac38c92628eeea320b70b6746b7b67f5e6b3e8d7f2`，回执 status=passed。**工具结果没有数字 exit 字段**：stdout 的 passed 与脚本正常 `SystemExit(0)` 门一致，但不补造“工具记录 exit 0”。独立 `v-z4-retirement-receipt` 确认限定门确实执行逐项比较，不是复制布尔值。

此门不证明声明集合覆盖全部原生 2067 键、所有必要 untracked/ignored 输入或旧 DLL 重建/实际加载观察。最小摘录按 UTF-8 replace/splitlines 后文本比较，原日志另有 SHA 门；身份检查不是新编译、像素、OS 隔离或整票通过。2069 前检、2067 原生映射、2106 退役映射是不同结构，不混用摘要。

正式 exe/appid/doorstop/插件/config 五项前后回执等值，正式插件仍为原部署而非候选。独立静态核验只确认记录相符，没有重新测量正式文件。

实际存档审计来源是同窗 `case-result.json.saveAudit` 与 `save-after-audit.json`，**不是** `native/result.json`。独立 `v-z4-identity-audit` 首轮因给错来源将审计记未核验，交付实际两文件后做另一个 6 调查调用的窄核验：changed=0、missing=8、added=8、metadata=3，formal 数组对应，列示差异全部属于 Unity/Analytics；8 是包含目录的条目数。excludedPaths=[]，reason 文字未实际排除，原结论仍为 **FORMAL_SAVE_CHANGED**，三类失败不改写。必要备份与审计保留，不发布个人路径/内容；不证明写入历史或 OS/存储隔离，不恢复隔离研究。

## 每轮清理

原始日志消费者与 owned 进程结束后，先保存最小 SOURCE/原行号证据、独立报告、原结果/身份/审计及清理盘点。现有 `cleanup_native370_current.ps1` 核绝对路径、重解析点、消费者和原输入 SHA，再执行本轮 build 范围清理：

| 范围 | 前 B | 后 B | 回收 B |
|---|---:|---:|---:|
| `build/native-370z4` 的可再生运行副本、完整日志、重复输入、生成画面与缓存 | 123,403,426 | 26,451,895 | 96,951,531 |

残留用于必要存档备份、A/B save/save-legacy/config 与原结果/身份/审计；当前产品 DLL、原名单/新名单、继续开发脚本和最小证据仍保留。没有删 `local`、`.codegraph`、正式插件、游戏资源、正式存档或配置。完整原样回放已退役，需要重跑时重新生成输入，不把退役后的未运行检查写通过。

上轮五个 editor worktree 的 591,826,449 B 仍为 `BLOCKED_LOCAL_GUARD`、回收 0，本轮不改守卫或换方式重试。它们不是永久保留政策，也不是继续开发的产品前置条件。

## 验收与接续

**本轮完成的是有效计划死亡前提与三具明确终点观测，未勾 #205/#212，#370 仍 open，无正式部署/Release。** 不以有限终点代碎片完整序列、像素或原票其它条件；#135/#149/#151/#154 各自死亡窗口与手/影等缺项继续。#369 v7、#371 既有实现不重做；之后优先 #318/#332 的真实原生缺项，#21/#389 不抢占。

最终交付只含新 TSV 与本轮中文状态/轻量回执，正常 PR 同步；测试前 index 与最终文档提交树分开记录，不回填本轮原生 manifest。
