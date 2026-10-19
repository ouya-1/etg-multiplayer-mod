# #23 记录仪保留决策的离线验证：只编译纯逻辑文件 + 测试文件，不启动游戏、不装载插件。
$ErrorActionPreference = 'Stop'
$repo = 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod'
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$out = Join-Path $repo 'build\AllocRecorderPlanTests.exe'
$src = @(
  (Join-Path $repo 'src\EtgMultiplayerAllocRecorderPlan.cs'),
  (Join-Path $repo 'tests\AllocRecorderPlanTests.cs')
)
& $csc -nologo -noconfig -codepage:65001 -langversion:5 -optimize+ -target:exe "-out:$out" $src
if ($LASTEXITCODE -ne 0) { throw "compile failed ($LASTEXITCODE)" }
& $out
$code = $LASTEXITCODE
Write-Host ("ALLOC-RECORDER-PLAN-TESTS exit=" + $code)
if ($code -ne 0) { throw "tests failed ($code)" }
