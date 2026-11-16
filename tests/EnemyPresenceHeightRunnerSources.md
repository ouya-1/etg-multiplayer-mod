# #1104 presence/height runner输出与清理

基于正常合并的`fix/player-explosion-damage-integration-20261115`（`bbf419ae`）产品及夹具。仅维护`test_enemy_presence.ps1`和`test_enemy_height_snapshot.ps1`；产品、C#用例、八位状态合同与已退役第8位负控不改。实现者未运行runner、测试、编译或原生游戏；静态检查不代表执行通过，未用WINDOW。

独立执行者分别使用全新目录，不能复用旧失败输出：

```powershell
pwsh -NoProfile -File tests/test_enemy_presence.ps1 -SkipMutations -Out "$env:TEMP/etgm-enemy-presence1104-current-r1"
pwsh -NoProfile -File tests/test_enemy_height_snapshot.ps1 -OutputDirectory "$env:TEMP/etgm-enemy-height1104-current-r1"
```

presence显式`-Out`只接受TEMP直接子目录；省略时保原build目录默认。`-SkipMutations`仍只执行当前源码的`baseline`命名case，不读取历史Git负控；不传该switch时原变异列表和判据保持。复制的六份输入、每个生成case源码/exe在写入前逐项登记。保留各case的`*-compile.txt`、`*-output.txt`及`result.json`；失败也记录已执行case的编译/运行退出码，不把未执行部分写成通过。取消原文件名称manifest，结果与日志保留。

height保留`-OutputDirectory`及默认build输出，限定为TEMP或仓库build的全新直接子目录；输入直接读取当前仓库，登记的只有`EnemyHeightSnapshotTests.g.cs`和exe，原`EnemyHeightSnapshotTests.cs`永远是只读输入。新增`compile.log`、`test.log`、`result.json`，编译或用例失败时仍进入finally；用例和提取逻辑不变。

两入口均在创建前检查全新输出和已有祖先非重解析点。finally复核绝对输出、祖先、owner和活跃进程消费者，再逐一核登记文件解析后直属输出目录、非目录/重解析点、owner未变；仅用`Remove-Item -LiteralPath`删除这些文件，不递归、不删日志、不触local/安装/资源/其他工作树。清理被阻止时保留blocked原因并返回非零，不绕过保护；清理成功不代替行为验证。未运行旧hash入口，也未新增hash或身份回执。
