# 独立复核第一批反馈

本报告为 2026-10-17 的中途只读反馈，后续修订不覆盖此处原始失败。
范围仅为新枪同步夹具；未修改实现/测试，未提交、推送或调用 Gitea。
**OFFLINE，非原生通过，非产品验收。**

## 已确认问题

1. **P1，runner 初稿不能解析。**
   `tests/run_gun_sync_fixture.ps1:292` 的表达式换行后，`:293`
   以 `-or` 开头且上一行没有续行运算符，PS7 报
   `MissingEndParenthesisAfterStatement`。因此包括 ValidateOnly/CompileOnly
   在内的所有模式都不能进入执行。AST 共检查 3 个文件，runner 10 条级联错误，
   analyzer/test 各 0 条；命令 exit code 1。
2. **P1，发送端对尚未写完的整包取 hash。**
   `tests/GunSyncFixtureObservers.cs:93` 在 `WriteWeaponFooter` finalizer 中
   SHA256 整个 packet。`src/EtgMultiplayerMod.cs:5879` 随后在 `:5880`
   调用 `WriteRoomFootprint(inner)`。接收端看到的是已含房间脚印的包，
   不能与发送端该 hash 正确配对。`tests/analyze_gun_sync_fixture.ps1:65`
   仅以 hash 关联，`:126` 会给 Functional 输出 `NO_MATCHED_WEAPON_PACKETS`。
   应在两端使用同一稳定片段或最终发送包身份；此处没有运行游戏。
3. **P2，准入只检查两个独立集合，不检查绑定。**
   `tests/run_gun_sync_fixture.ps1:40`、`:41` 分别检查 gunIds 和 variants，
   没有检查 catalog 的 variantBindings；例如 `atlas-synergy` 的枪 8 与
   `to-738` 不构成绑定，后者在 `tests/gun-sync/cases.json:7360`
   只绑定枪 340。静态条件会允许这个交叉组合。动态 ValidateOnly 反例被
   上述解析错误挡住，不能声称已经进入准入函数。
   主线程随后通知正在集成严格 variantBindings/ownerRoles 准入。

第 3 项仅报告准入关联，不重复分析动作代理正在修正的 340 目标控制器选择。

## 已读证据与边界

- CodeGraph 读取 Core、Observers、武器写入/接收、房间脚印、早期存档和平台
  patcher；PS1 无索引，直接读取。Core 尾部未被 CodeGraph 完整输出的片段
  使用带行号原文读取。
- `GunSyncFixture.cs:174` 保存输入/血量，`:426` 至 `:433` 有恢复路径；
  `:417` 之后的异常结果不标产品通过。这里只确认源码存在该路径，未执行恢复测试。
- runner 要求候选成功、非 synthetic、当前源码/引用身份一致；测试树路径检查、
  mutex 和所属进程停止逻辑已读。未运行候选构建，也未使用原生授权启动游戏。
- 通过 Mono.Cecil **仅读取程序集元数据**，确认 Gun 的 observer 方法名存在、
  MainMenuFoyerController.NewGameInternal 为零参数、
  GunInventory.ChangeGun 两个 bool 参数为可选、Gun.light 类型为 UnityEngine.Light。
  这不是 C# 编译或 Unity 执行证明。
- analyzer 保留 `productAcceptance=false`、`closeEligible=false`；
  当前没有原生观测结果，不能评价画面、音效、流畅度或任何 Issue 关闭条件。

## 命令与结果

所有 shell 使用：
`C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe`
且 `login:false`；实际版本 7.6.7。

AST 命令：

```powershell
$files = @('tests/run_gun_sync_fixture.ps1','tests/analyze_gun_sync_fixture.ps1','tests/test_gun_sync_fixture.ps1')
$rows = foreach ($file in $files) {
 $tokens = $null
 $errors = $null
 $null = [Management.Automation.Language.Parser]::ParseFile((Join-Path $PWD.Path $file), [ref]$tokens, [ref]$errors)
 [pscustomobject]@{path=$file;sha256=(Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash;tokens=$tokens.Count;errorCount=@($errors).Count;errors=@($errors | ForEach-Object { [pscustomobject]@{line=$_.Extent.StartLineNumber;column=$_.Extent.StartColumnNumber;id=$_.ErrorId;message=$_.Message} })}
}
$failures = @($rows | Where-Object errorCount -GT 0)
[pscustomobject]@{status=$(if ($failures.Count) {'AST_ERROR'} else {'OFFLINE_AST_PASSED'});psVersion=$PSVersionTable.PSVersion.ToString();checks=$rows.Count;files=$rows;compileExecuted=$false;nativeUnityExecution=$false;productAcceptance=$false;exitCode=$(if($failures.Count){1}else{0})} | ConvertTo-Json -Depth 7
if ($failures.Count) { exit 1 }
```

原始输出见 `ps-ast-01.json`。exit code 1，文件检查数 3，错误数 10。

另一次命令：

```powershell
& './tests/run_gun_sync_fixture.ps1' -CaseId 'gun-sync/atlas-synergy' -GunId 8 -Variant 'to-738' -ValidateOnly | ConvertTo-Json -Depth 4
```

exit code 1，原始错误：

```text
ParserError: G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\tests\run_gun_sync_fixture.ps1:293
Line |
 293 |              -or -not $result.inputRestored -or $result.frameRows -le  …
     |              ~~~
     | “if”语句中的表达式后缺少右括号“)”。 
```

## 身份与清理

- 只读核对 HEAD：`6ba986dfe35b488df3b51a998d16c5db45d95b04`，未操作他人提交。
- Core SHA256：`B1D843FEB503C96E3D20C1AC0EB70F42A6AB1D754EEC893E14D14563C2F4F540`。
- Observers SHA256：`DD58A50E8876F022AFDD80D6C6452CFEDF7EAA5703D847381ECF5EE55926CEF6`。
- catalog SHA256：`853B4CAA5410144F7F43AAB950C0CCDBBED1D0E7B205FB2EDE829DC8642137ED`。
- runner/analyzer/test 的 SHA256 见 AST 输出。
- Assembly-CSharp.dll SHA256：`C6C0ECA9747651BBE3EEACEAB5E9F391C89E2A7DFB22A0D20F7034A42A9845C3`。
- Mono.Cecil.dll SHA256：`7AE470288FFF4A402899C254D0A76CEFEF55877F5C54F96E83C797CC5BB6E2F6`。
- 本批没有创建 build/local 目录或编译文件，无 cleanup.json；不能把未运行写成 CLEANED。
- Actions 落盘后的 CompileOnly 与完整 test 使用后续独立记录，不改写这批失败。
