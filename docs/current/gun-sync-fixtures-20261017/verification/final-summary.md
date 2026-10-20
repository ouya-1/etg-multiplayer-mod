# 枪同步夹具独立验证最终总结

日期：2026-10-17，时区 +08:00。

**OFFLINE：完整测试通过；catalog 副本额外退役清理 BLOCKED。不是原生或产品验收通过。**

机器可读结论：`final-summary.json`。

## 实际结果

| 项目 | 结果 | 原始回执 |
| --- | --- | --- |
| 冻结后完整 test | exit 0，1848 项检查 | `test-full-01-command.json`、`test-full-01.txt` |
| 准入 | 1378 次，仍成立 | 同上 |
| 夹具 C#5 编译器 | 实际 exit 0 | `compilerExits` 的 `fixture-csc` |
| patcher C#5 编译器 | 实际 exit 0 | `compilerExits` 的 `patcher-csc` |
| 最终 PS7 AST | 4/4，无解析错误，exit 0 | `ps-ast-final.json` |
| 七份冻结输入 | 前后 SHA256 一致，漂移 0 | `test-full-01-command.json` |
| runner 输入身份清单 | 30 项复核，漂移 0 | `test-full-01-cleanup.json` |
| Unity/游戏原生启动 | 0 | 未使用 LaunchGame |
| 尚在运行的本任务测试进程 | 0 | 完整 test 已退出，两次 compiler 均返回 |

完整 test 于 12:27:46.937 开始，12:28:20.351 结束。本批只执行一次完整脚本，
其中包含一次 CompileOnly；没有再单独编译或因发布脚本更新重复夹具测试。
上一轮 `-SkipCompile` 的 1846 项检查、1378 次准入通过结果仍保留，不改写。

固定使用 PowerShell 7、禁 profile，shell：

```text
C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe
```

实际完整脚本命令，在独立 PS7 进程内执行：

```powershell
. "G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\tests\test_gun_sync_fixture.ps1"
```

dot-source 仅用于保留实际检查计数。两个 compiler exit 在 runner 原有退出码赋值
之后，以只读 PowerShell 行断点采集，均为整数 0，原生 LASTEXITCODE 也均为 0；
未修改被测文件。原始参数、时间和编译器路径完整保存在命令回执中。
成功运行目录没有 compile.log/patcher-compile.log，结论不依赖缺失日志。

## 最终 AST

解析 runner、analyzer、test 和最新 `publish.ps1`，全部通过。发布脚本 SHA256：
`89548E78398E9A59DA8FB22F001B08AA6C3BA2EDE5E43AC3708CCA8DF83E2407`。
它只做 AST 检查，没有执行发布或连接 Gitea。make_comments 不属于夹具测试输入。

## 冻结身份

以下每一行的运行前、运行后 SHA256 相同；JSON 中保留独立 before/after 字段。

| 文件 | 前后相同的 SHA256 |
| --- | --- |
| `tests/GunSyncFixture.cs` | `47CCE9191CFF198EC471A2843884BB8B58773EA485A7106EAE1B516A57F52CDE` |
| `tests/GunSyncFixtureActions.cs` | `35611D00B03BAA66C99B97581B22CF0A8F455EB7EC646E9F2CD9E016AC175AE5` |
| `tests/GunSyncFixtureObservers.cs` | `FAFE3DB37D511FDE33D62DAA1385E1A1C8E059D8CDA1E20AF0BB859E8EA70C33` |
| `tests/gun-sync/cases.json` | `603560310976FA670A6BBC5C6AA1D7B6CA74BDE8F6F4C183600EDF710DFCC313` |
| `tests/run_gun_sync_fixture.ps1` | `5E091BF2C1FEE69DE0DCFF2F13E7B072CD8DE9CD90E80E50D42B1BBE7F4868D8` |
| `tests/analyze_gun_sync_fixture.ps1` | `58E2C2875318284BDB48E72996893EC0ECD8C8563487DF4295B769CAF65839FB` |
| `tests/test_gun_sync_fixture.ps1` | `238E966B111E60CD1D6A5DC30E3051EDBF8D13562AF18B8B16582E637C138C5E` |

本次编译夹具 DLL 的已记录 SHA256：
`D6A1E4621670180C80D11025550B22CF1E121A0F7772A1D234F02B0BBFBFBCFB`。
DLL 已由 runner 清理；没有加载候选产品、部署正式插件或运行此夹具。

## 清理

| 范围 | 前字节数 | 后字节数 | 结果 |
| --- | ---: | ---: | --- |
| 首次实际编译失败的 runner 清理 | 485425 | 350266 | CLEANED，删除 compiled/inputs |
| 最终完整 test 内的 runner 清理 | 659398 | 357231 | CLEANED，删除 compiled/inputs |
| 两份 catalog 副本额外退役 | 710424 | 710424 | BLOCKED，回收 0 字节 |

runner 的 afterBytes 在写 cleanup/run-result 回执前计量。
独立核对 compiled/inputs 均不存在；最终两个运行目录实际占用分别为
352453 与 357971 字节。

额外退役命令被工具策略在进程创建前拒绝，没有执行删除，没有进程退出码。
之后仅做只读留证，没有重试或换方式。两份副本均仍存在，共 **698516 字节**：

- `build/gun-sync-20261017-121637-416-3bf8c2eb/cases.json`：348875 字节，
  SHA256 `853B4CAA5410144F7F43AAB950C0CCDBBED1D0E7B205FB2EDE829DC8642137ED`。
- `build/gun-sync-check-e10c0c11ac4a4002bf69ead3dc1e22da/cases.json`：349641 字节，
  SHA256 `603560310976FA670A6BBC5C6AA1D7B6CA74BDE8F6F4C183600EDF710DFCC313`。

这两份副本已无开发或运行用途，仅因策略拒绝残留。其余 11908 字节为具名
request、source-identities、原始编译失败、run-result 和原始 cleanup 回执，
用于保留输入身份、失败和验收边界。详见 `catalog-retirement-final.json`；
不把它们写成已清理。没有操作 local 或他人文件。

## 交付边界

首轮解析失败、第一次实际编译的四项错误及对应原始回执全部保留，
不改写成成功；本次通过只适用于上面的冻结身份。

此结果证明离线准入/分析负控和 C#5 引用编译通过，不证明原生动作触发、
轨迹、视觉、音效或流畅度通过，不授权关闭任何产品 Issue。
本验证者没有修改实现/测试代码、提交、推送或调用 Gitea。

全部本任务测试命令及编译子进程已结束，无游戏进程由本任务启动。交回主线程。
