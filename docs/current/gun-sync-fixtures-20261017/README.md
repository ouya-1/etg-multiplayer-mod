# 枪械逐票实施方案与夹具

本目录承接用户 2026-10-17 的要求：把 #215–#235 的实施方案写到 Issue，并交付对应测试夹具。仅修改测试与文档，不修改产品，不提交或推送。原发现与原关闭条件仍保留，旧 `planned_not_implemented` 是发现阶段记录，不是本次夹具交付状态。

## 本轮结果

21份明细已发布并逐字回读，见[索引](index.md)与[publish-receipt.json](publish-receipt.json)。
独立完整自检1848项、1378次准入，夹具/预加载器C#5编译分别exit0，PS7 AST 4/4通过。
原生启动0；4个重连相关case只准备状态及交接文件，自动重连/恢复尚未完成。
实际结果和原始失败见[delivery.json](delivery.json)及[独立总结](verification/final-summary.json)。
编译副本已回收437326字节；两份重复catalog共698516字节的退役被策略拒绝，记BLOCKED，不重试或换方式删除。

## 入口

- `plans/plan-spec.json`、`plans/plans.md`：21 票的文件级改动、已有接线、输入、判据、结果处置与执行顺序。
- `tests/gun-sync/cases.json`：41 个具名用例，枪 ID、变体及逐资源绑定；只能选择实际存在的 `(gunId, variant, ownerRole)`。
- `tests/run_gun_sync_fixture.ps1`：独立准入、编译、候选身份核验、双端原生启动及清理；不修改已有弹幕 runner。
- `tests/GunSyncFixture.cs`、`GunSyncFixtureActions.cs`、`GunSyncFixtureObservers.cs`：原生入场、动作驱动及实际对象/事件观测。
- `tests/test_gun_sync_fixture.ps1`：独立运行的离线准入、分析器负控与 C# 5 编译检查。
- `tests/analyze_gun_sync_fixture.ps1`：读取双端回执、帧耗时、同包传输时间和实际视觉样本，供逐票审查。
- `delivery.json`、`verification/`：本轮实际结果、源码身份、未覆盖和清理；不把本文中的命令当作已经运行。
- `comment-plans.json`、`publish-receipt.json`：实际发布的明细与 API 回读；只追加评论，不覆盖原票或关闭 Issue。

## 使用方式

以下命令从仓库根目录，在 PowerShell 7、禁用 profile 的进程中运行。已核 PS7 为 `C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe`。

```powershell
.\tests\run_gun_sync_fixture.ps1 -List
.\tests\run_gun_sync_fixture.ps1 -CaseId gun-sync/cycle-magazine -GunId 38 -Variant default -Owner A -ValidateOnly
.\tests\test_gun_sync_fixture.ps1
.\tools\build_review_candidate.ps1 -RetainCandidate
.\tests\run_gun_sync_fixture.ps1 -CaseId gun-sync/cycle-magazine -GunId 38 -Owner A -Observation Functional -CandidateManifest '<构建回执result.json>' -LaunchGame
.\tests\analyze_gun_sync_fixture.ps1 -RunDirectory '<本次build输出目录>'
```

`-CompileOnly` 编译但不运行游戏；默认也只编译。原生一次一个具名选择。先运行拥有者 A，再单独运行拥有者 B；敌方枪场景只由 A 创建原生敌人，通过现有网络让 B 观察，不赋予客机敌人权限。`-EnemyGuid` 只用于敌方枪场景，并仍须通过运行时持枪绑定核验。

`-Observation Functional` 记录枪帧/图集、实际相对位置、灯光、子动画、粒子、原生 Gun/VFX/Wwise 调用、匹配包及截图请求。详细观测本身有开销。性能另用相同输入运行 `-Observation Timing`，该模式不做这些详细观测；两轮分开报告，不用一轮代证另一轮。

## 输入与验收

原生枪由数据库资源通过真实库存取得，开火使用玩家的按下/保持/松开输入；装填、协同和特殊控制器使用对应原生入口。需要固定 ammo、友情、概率或经验等输入时，只修改本轮实例或可恢复的测试状态，并记录原值、设置值和恢复。

默认测试角色血量为 100，仅为本轮诊断。伤害、碰撞、敌方权威不关闭，不能称正常难度验收。房间和目标构造失败是 `FIXTURE_ERROR`，不能记为产品失败。

每次运行保留 `request.json`、`source-identities.json`、双方 `launch.json`、`gun-result.json`、观测表、分析和清理回执。时间使用同机 UTC ticks，匹配 `gun-wire.tsv` 的完整包 hash 后计算传输时间；不能拿未经对齐的屏幕帧直接断言错帧。

## 结果边界

| 状态 | 含义与处置 |
|---|---|
| `INPUT_VALIDATED_NOT_RUN` | 选择器有效；没有编译或原生证据。 |
| `COMPILED_NOT_RUN` | 夹具对本机原生程序集编译成功；没有运行游戏。 |
| `FIXTURE_ERROR` | 准备、驱动、身份、样本或观测失败；先处理夹具/证据，不归咎产品。 |
| `OBSERVED_PARTIAL` | 部分输入已执行；`uncovered` 保留，不关闭票。 |
| `OBSERVED_REVIEW_REQUIRED` | 已收集运行样本，尚未按该票判据验收。 |
| `READY_FOR_CASE_REVIEW` | 分析器认为有足够基本回执可开始审查；不是音画或产品通过。 |

所有夹具/分析回执的 `productAcceptance`、`closeEligible` 保持 false。关闭 Issue 需要主审逐票核对原验收条件。

- 重连用例目前生成真实持枪/控制器输入和 `reconnect-handoff.json`，不自动执行进程重启、断线恢复。缺该段时明确未覆盖，不以切枪替代重连。
- 悬浮枪、副枪、特殊控制器、独立场景对象等必须按本票样本核对。现有远端单枪观测没有的 muzzle/ammo/clip 等字段标 NA，不用零值伪造事实。
- VFX 池调用是原生调用证据，不等于可见像素；Wwise `playingId` 不是听感证明。截图请求也不是截图内容已验。
- 75 个敌方持枪资源引用保留为具名参数；加载失败或本来属于教程、过去、同伴的资源，不硬造为普通敌人通过。
- Projectile/Beam 生成后的运动、命中和图案仍归 #23 及对应票，#17 不扩大。私有 HUD、镜头不强制广播。

## 清理与发布

runner 对本轮 `build/` 输出验证绝对路径、重解析点和活跃消费者后清理可再生运行树。正式存档先备份并审计；审计变化时保留备份，不自动覆盖正式存档。清理失败记录 BLOCKED，列实际残留；不得换途径绕过。

发布前运行 `make_comments.cjs`，只读运行本目录 `publish.ps1` 核对远端正文与评论，再以审查过的计划 SHA256 执行 `-Publish -ApprovedPlanSha256 <hash>`。该工具逐票回读、可识别已发布同文评论，不改原票正文和关闭条件。由于用户要求不提交，本轮文件不会自动成为远端仓库链接。
