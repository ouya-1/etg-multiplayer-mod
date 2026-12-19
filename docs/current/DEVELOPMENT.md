# 开发与验证入口

本文件按需读取；开场规则和当前任务见根AGENTS、NEXT_GOAL、PROJECT_STATUS，不重复历史回执。

## 本地依赖与构建

仓库位于合法游戏目录下的multiplayer_mod。游戏/BepInEx程序集、Steam SDK165、MSVC和个人存档配置不随Git克隆分发；独立工作树先明确依赖，不把游戏文件复制进仓库。

原生桥默认从本机 `native/steamnet_bridge/include/steam/` 读取SDK；该目录不会随克隆提供，若不存在，向 `native/steamnet_bridge/build_bridge.ps1` 传入 `-SdkDirectory` 指定外部 Steam SDK 的 `steam` 目录。未配置MSVC环境时可用已安装工具链，或明确传 `-Compiler` 并配置该进程的 `INCLUDE`、`LIB`。旧 `native/_sdk_probe/` 没有现役构建或测试消费者，已从当前 Git 树退役；SDK 头文件目录由忽略规则及待推检查共同排除，不以克隆中的旧副本替代本机 SDK。

PowerShell7禁profile，指定可执行文件见父目录AGENTS。只编译：

```powershell
New-Item -ItemType Directory -Path build -Force | Out-Null
.\build_and_run.ps1 -BuildOnly
```

`BuildOnly` 只编译托管插件，不需要先有原生桥，不部署或启动游戏。构建脚本支持通过 `-PublicizedAssemblyCSharp` 引用社区 Publicized `Assembly-CSharp.dll`（缺失时自动用 `Mono.Cecil` 生成可移植去私有化副本到 `build/publicized/Assembly-CSharp.dll`，配合 `IgnoresAccessChecksTo` 与 `-unsafe+` 编译）。默认 Sockets 候选的 Steam 运行则需要同版 x64 桥和 stamp；手动安装不能只复制插件 DLL。用 `-etgm-steam-backend p2p` 的回退须全队重启，只用于好友房，不能作为缺桥时的自动替代。见[仓库首页的候选安装说明](../../README.md)与[协作审查/去反射/实机与发版工作流](WORKFLOW_PLAYBOOK.md)。正式部署和游戏运行是独立动作，不复用旧一次性部署许可。

隔离工作树或需避免共享构建输出时，从实际游戏目录中的主仓调用：

```powershell
pwsh -NoProfile -File tools/build_review_candidate.ps1 -SourceDirectory '<候选工作树>/src' -OutputDirectory '<TEMP下本轮全新目录>'
```

此入口沿用正式编译规则，默认清理生成候选并保留编译结果，不运行游戏。输出目录须全新，游戏引用和资源仍取主仓。

## 匹配修改范围验证

- `etg-test-lab/run_offline.ps1` 是离线入口。`Core` 跑公共契约，`Affected` 按实际变更选测，`Full` 跑全域；未准入项仍阻塞。安装程序集门禁独立执行。
- `etg-test-lab/probes/run_real_play_probe.ps1`及专题wrapper会运行游戏，不是普通无副作用单元测试；先绑定实际源码候选、夹具/参数、必要备份和独占输出目录。已有按需实机长期授权，详细边界见[NATIVE_TEST_AUTHORIZATION](NATIVE_TEST_AUTHORIZATION.md)。
- 实现与独立执行检查/静态核验分开，原生双端一次只跑一票。缺能力/执行证据记blocked或unverifiable；静态/编译/启动不是功能、像素或正常难度验收。
- 新依赖可能影响切片测试，修改被抽取的方法时检查相关消费者。定向回归用 `pwsh -NoProfile -NonInteractive -File etg-test-lab/run_offline.ps1 -Suite Affected -ChangedPaths src/Session/EtgMultiplayerSessionAuthorityCore.cs`，将示例路径换成实际变更，使用本轮独占输出。
- `tools/sync_implementation.ps1`是旧编排：初始化依赖已退役的 `local/sync-audit-20261009-000500` 与 `dist`，且含已取消的身份哈希流程，不能用作新轮次入口。保留旧源码供历史消费者查阅，不补造旧输入、不续跑旧清理或改写既有BLOCKED结果。没有适用现役定向入口的范围继续记缺证，不以其它测试替代。
- 83项旧审核及旧Goal只在 `etg-test-lab/fixtures/legacy-goal-20261008/` 作兼容输入，不是当前待办或完成率。反射、弹幕、Boss等具体配方读所选Issue/专题记录，不在此保存旧断言数或固定源码数量。

## 收尾

按根AGENTS更新票面真实进度与短评论，保留命令/实际退出码及失败边界，不新增测试hash/逐字节/manifest身份工程。每轮结束核路径、进程与依赖后清理可再生副本，只留必要输入、当前候选/回退及最小证据；不把失败当整目录永久保留理由。

local只走 `tools/prune_local.ps1`；入口仍要求已取消校验时记BLOCKED，不换方式删除，不重试旧保护拒绝。必要操作细节读[清理入口边界](issue20-execution-20261012.md)，不把旧清单自动用于新一轮。

审查Git diff、明确路径提交、检查待推内容并同步，见[Gitea协作](GITEA_WORKFLOW.md)。已退役原始输出不能原样回放时，重新生成本次需要的输入；旧失败和冻结记录不改写。
