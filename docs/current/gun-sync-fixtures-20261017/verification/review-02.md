# 独立复核第二批反馈

日期：2026-10-17。**OFFLINE，非原生通过，非产品验收。**
保留第一批 AST/CompileOnly 失败，未改写旧报告。

## 编译阻塞

本轮仅调用一次 CompileOnly。实际调用了 C#5 编译器，退出码 1，
四项错误一次列齐；没有出现未交付家庭方法的 undefined 错误。

| 文件与行 | 编译错误 | 已核实原因 |
| --- | --- | --- |
| `tests/GunSyncFixture.cs:318` | CS1501 | 当前游戏 mscorlib 没有三参数 `Path.Combine` 重载。 |
| `tests/GunSyncFixture.cs:437` | CS0619 | `Harmony.UnpatchAll(string)` 被当前 Harmony 标为错误级过时；编译器明确提示当前实例使用 `UnpatchSelf()`。 |
| `tests/GunSyncFixtureActions.cs:119` | CS0426 | `Dungeonator.RoomHandler` 没有嵌套 `CellValidator`。实际参数类型为 `Pathfinding.CellValidator`。 |
| `tests/GunSyncFixtureActions.cs:1612` | CS0104 | `Object.ReferenceEquals(...)` 在 System.Object 与 UnityEngine.Object 之间歧义。 |

原始命令/前后源码 SHA256/退出码：`compile-02-command.json`。
原始编译输出：`compile-02.txt`，以及该次 build 的 `compile.log`。
编译器中文输出经过现有 runner 捕获后有乱码，原样保留；错误代码、文件行号、
英文 API 名未作重写。没有独立复编来改变这些原始输出。

```powershell
& 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe' -NoProfile -File 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\tests\run_gun_sync_fixture.ps1' -CompileOnly
```

开始/结束：12:16:37.056 至 12:16:38.476 +08:00。前后五份夹具/runner/catalog
SHA256 均一致。候选产品编译、原生、发布均未执行。

## AST 与离线测试

- AST 检查四个脚本，4/4 通过，exit code 0：
  runner、analyzer、test、`docs/current/gun-sync-fixtures-20261017/publish.ps1`。
  发布脚本只解析，没有执行或连接 Gitea。完整输出及各文件 SHA256：
  `ps-ast-02.json`。
- `tests/test_gun_sync_fixture.ps1 -SkipCompile` 通过，exit code 0，
  **1846 项检查、1378 次准入**，开始/结束 12:16:37.227 至 12:17:08.222 +08:00。
  命令、源码前后身份和实际计数：`test-skip-01-command.json`；
  完整原始输出：`test-skip-01.txt`。
- 本次 `-SkipCompile` 在独立 PS7 进程内以 dot-source 执行，以便失败时也能保留
  已完成检查数，没有修改测试脚本。测试及其四份输入前后 SHA256 均一致。
- 没有运行不带 SkipCompile 的完整 test；四项编译问题修正且 Actions 交付后再做。
- 检查数不是原生用例通过数，也不是 Issue 完成率。

AST 实际调用使用 PS7 的
`[Management.Automation.Language.Parser]::ParseFile(...)`，与第一批相同；
本批文件参数为：

```powershell
$files = @(
 'tests/run_gun_sync_fixture.ps1',
 'tests/analyze_gun_sync_fixture.ps1',
 'tests/test_gun_sync_fixture.ps1',
 'docs/current/gun-sync-fixtures-20261017/publish.ps1'
)
foreach ($file in $files) {
 $tokens = $null
 $errors = $null
 $null = [Management.Automation.Language.Parser]::ParseFile((Join-Path $PWD.Path $file),[ref]$tokens,[ref]$errors)
}
```

## 修正源读

- CodeGraph 确认 `GunSyncFixtureObservers.cs:45` 已改 hook
  `WriteRoomFootprint` 与 `IngestWeaponFooter`，`:96` 正确标注发送阶段。
  原整包 hash 时机问题在源码层已修正；尚未取得原生包配对样本。
- runner `:46` 检查 ownerRoles，`:47` 至 `:48` 检查唯一 gunId/variant 绑定；
  `:155` 至 `:156` 冻结并校验 run/cases.json。
- receiver 中没有来源可读的状态以 NA 输出；不把它们解释为 false/0 的产品状态。

## 原生签名证据

通过 Mono.Cecil 只读 `Assembly-CSharp.dll` 元数据，没有加载 Unity 执行：

```text
System.Nullable`1<IntVector2> Dungeonator.RoomHandler::GetNearestAvailableCell(UnityEngine.Vector2,System.Nullable`1<IntVector2>,System.Nullable`1<Dungeonator.CellTypes>,System.Boolean,Pathfinding.CellValidator)
cellValidator: Pathfinding.CellValidator, optional=True, default=
```

命令使用
`[Mono.Cecil.AssemblyDefinition]::ReadAssembly(...)`，筛选
`Dungeonator.RoomHandler` 的 `GetNearestAvailableCell` 方法并打印
`FullName`、`Parameters.ParameterType.FullName`，最后 Dispose。
没有运行该原生方法。

## 清理与身份边界

- 仅核对本次目录：
  `build/gun-sync-20261017-121637-416-3bf8c2eb/`。
- `cleanup.json` 报告 `CLEANED`，beforeBytes=485425、afterBytes=350266，
  删除 `compiled` 与 `inputs`，回收 135159 字节；独立 Test-Path 均为 false。
- 留存 `cases.json`、`compile.log`、`cleanup.json`、`run-result.json`。
  runner 的 afterBytes 在写两个回执前计数；独立列出的最终四文件合计 352453 字节。
  catalog 留作这次失败的准确输入，另三份是轻量失败/清理回执。
- 详细核对输出：`compile-02-cleanup.json`。没有清理其他 build/local。
- **身份边界如实记录**：编译失败早于 runner `:206`，所以该目录没有
  `source-identities.json` 或 request.json；不能按 cleanup.retained 的通用描述
  声称二者已留存。本轮另有独立调用前后源码 SHA256，但不把它伪称为 runner
  已成功写出的冻结输入 manifest。

本代理未修改实现/测试，未提交/推送/Gitea，未调用 build_and_run 或启动游戏。
