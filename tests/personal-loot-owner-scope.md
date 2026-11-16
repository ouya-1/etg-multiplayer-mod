# #1166 个人奖励按身份记账测试范围

## 候选与交接

- 关联 Issue #1166；测试分支 `test/712-owner-20261117-codex`，基线 `2a6a2285`。
- 测试目录：`C:\Users\admin\AppData\Local\Temp\etgm-712-owner-tests-20261117-codex\tests`。
- 产品源码：`C:\Users\admin\AppData\Local\Temp\etgm-712-tests-20261116-codex\src`，由主实现维护。Backfill 保持 template-major 顺序。
- 本子任务只编辑 Rainbow 测试、其 runner、Pedestal 字段观察以及本文；不修改产品源码。主控随后授权明确四路径提交`d1cde7ee`，正常merge整合，无测试者远端写入。
- 三个测试文件已冻结供执行者使用。编辑者仅完成 PowerShell 语法、C# 5 正常/旧控预处理分支语法及差异静核，未运行编译、行为或实机；运行结果由执行者登记。原 Rainbow 的 74 处静态 Check 调用标签全部保留，不能将静态调用数当执行断言数或验收结果。

## 行为覆盖

复用原 Rainbow 的数据库、对象、传输和失败注入边界，调用从实际源码抽取的 `RegisterPersonalWorldLoot`、`MaterializePersonalLoot`、`BackfillPersonalLootForLateJoins`、领取与分享方法。保留既有菜单、重试、缓存、计数、发布与基座等待断言；字段观察由槽号替换为对应 Guid。

| 场景 | 同一业务期望 |
| --- | --- |
| 普通奖励仍在地上、已领取、已分享 | 三种状态均保留成功身份标记；断线后同身份回到原槽不调用工厂、不发布、不消耗新 netId |
| 旧身份换槽 | Backfill 与直接 Materialize 均不重新物化；已有对象保留同一引用，领取结果或公共分享对象保留 |
| 新身份复用旧槽 | 新身份取得一份，旧身份已取得的份额与标记保留；重复补发幂等 |
| 空身份 | 不增加标记、抽取缓存、工厂调用、发布或 netId；后续登记真实身份可正常补发 |
| 地面/基座创建失败后换人 | 失败身份未记成功，新身份可在该槽获份；失败身份以后换槽仍可成功一次 |
| 基座无位置、重试等待 | 两个返回路径均释放本次身份标记；换人不改变原等待期限，期限到后可获份，原失败身份仍可补发 |
| Rainbow 领取/分享后换人 | 新身份在旧槽取得完整原八选菜单，不走普通奖励独立抽取；selected 旧身份换槽不再取得菜单，主机菜单与原公共分享对象保留 |

PedestalTests 仅维护三处 `materializedOwners` 字段断言，未新增其 runner 或扩写测试范围；`test_pedestal.ps1` 存在旧哈希流程，本轮不运行。

## 旧控来源与判读

`test_rainbow_loot.ps1 -LegacyOwnerTracking` 通过 Git 读取固定 `2a6a22854dfa64a4310176d88fb75cfce2efef9d:src/EtgMultiplayerWorldLoot.cs`，按 AST 选取真正旧版的 `PersonalLootTemplate`、`MaterializePersonalLoot`、`BackfillPersonalLootForLateJoins`，只替换临时 projection 中这三个成员。旧模板保留生产 `HashSet<int> materializedSlots`，正常候选保留生产 `HashSet<Guid> materializedOwners`；没有改写 active 源或用夹具重写产品算法。

编译符号 `LEGACY_OWNER_TRACKING` 只切换夹具中 Contains、Count、Remove 三个字段观察适配器。业务输入和期望相同；旧/新版本都执行同一组测试。既有 `WithLegacyPersonalLootFailure` 仍按 AST 定位工厂 null 分支，保持独立可用。

旧控预期编译成功、执行完毕并产生 `OWNER_TRACKING` 与 `SUMMARY`，出现以下具名业务失败，例如：

- `owner tracking live old identity moving slots is not materialized again`
- `owner tracking live new identity reusing the old slot receives its own copy`
- `owner tracking direct materialize rejects an already served identity at another slot`
- `owner tracking rainbow claimed new identity at selected slot receives all eight choices`

runner 记录实际状态；旧控仍退出非零、记录 `FAILED`，不把预期失败转成产品 PASS。编译失败、未捕获异常、缺总结均不能作为负控检出成功；执行者需核对 `compileExit=0`、实际具名 FAIL、两个总结与空 `error`。原失败注入控以 `personal retry kind=1 null creation does not abort later slots` 等既有具名失败判读，不能以异常退出充数。

## 交给执行者的命令（编辑者未执行）

以下三个调用顺序运行，输出到各自新建的唯一 TEMP 目录，runner 的既有清理仅管理当次生成物。运行中保持测试文件冻结。

```powershell
$ownerTests = 'C:\Users\admin\AppData\Local\Temp\etgm-712-owner-tests-20261117-codex'
$ownerSource = 'C:\Users\admin\AppData\Local\Temp\etgm-712-tests-20261116-codex\src'
$ownerParser = 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon\multiplayer_mod\tools\sync_audit\bin\Debug\net8.0'
pwsh -NoProfile -File "$ownerTests\tests\test_rainbow_loot.ps1" -SourceDirectory $ownerSource -ParserDirectory $ownerParser -OutputDirectory (Join-Path $env:TEMP ('etgm1166-owner-current-' + [guid]::NewGuid().ToString('N')))
pwsh -NoProfile -File "$ownerTests\tests\test_rainbow_loot.ps1" -SourceDirectory $ownerSource -ParserDirectory $ownerParser -LegacyOwnerTracking -OutputDirectory (Join-Path $env:TEMP ('etgm1166-owner-legacy-' + [guid]::NewGuid().ToString('N')))
pwsh -NoProfile -File "$ownerTests\tests\test_rainbow_loot.ps1" -SourceDirectory $ownerSource -ParserDirectory $ownerParser -WithLegacyPersonalLootFailure -OutputDirectory (Join-Path $env:TEMP ('etgm1166-owner-null-failure-' + [guid]::NewGuid().ToString('N')))
```

## 边界

slot/token 抽取缓存故意保留槽位语义；失败身份跨槽后不要求抽到同一结果。旧 outcome 重放不在本次范围，不宣称完整防二领。基座位置与对象、领取效果、数据库和传输仍为原夹具边界，本轮不代表 Unity、Steam、多人实机或完整流程验收。未使用 WINDOW 配对。本次未删除任何旧 BLOCKED 目录，也未执行旧 Pedestal runner 的哈希流程。

## 实际执行

Locke在产品`ed9301d2`同一源码、冻结测试工件上独立执行，主控读取实际result/test.log核对：

| 运行 | 编译/运行退出 | 结果 |
|---|---|---|
| 当前owner | 0/0 | 406检查/0失败，其中新增owner89/0、原个人失败补发77/0 |
| LegacyOwnerTracking | 0/1 | 406/29；全部29在owner组89/29，原个人77/0；空error且完整总结 |
| WithLegacyPersonalLootFailure | 0/1 | 403/43；原个人77/42、owner86/1，地面失败捕到旧throw后continue少3断言，少跑不算通过 |

TEMP目录分别`etgm1166-owner-current-4e1c29a8e8884ed5ad1ffa5a46019160`、`etgm1166-owner-legacy-6e35c4b3f0ea4030bc8fb0341722cfa6`、`etgm1166-owner-null-failure-ccd035c5d78a4232a9f39eb09f9da76c`。各源/EXE已按入口清理，保result及小日志；失败仍记录FAILED，不改为产品通过。

独立完整编译526源/63PNG/18refs，0错103警告，输出`etgm1166-build-5517da67805249508e60f6ed218528a3/result.json`；Jail实际分发/恢复回归22case92/0/0infra，`etgm-npc-jail-key-tests-d41b23c3853a4ae68e9d8def1552a134/result.json`，compile/test均0。两入口生成物已清。没有重跑本票未改的资格与Spice，原结果按原提交保留。
