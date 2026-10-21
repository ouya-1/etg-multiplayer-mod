# #271 记录仪诊断模式的离线纯逻辑验证：只编译纯逻辑文件 + 测试文件，不启动游戏、不装载插件。
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$outDir = Join-Path $repo 'build\lane-271-a1\mode-tests'
New-Item -ItemType Directory -Force -Path $outDir | Out-Null
$out = Join-Path $outDir 'AllocRecorderModeTests.exe'
$src = @(
  (Join-Path $repo 'src\EtgMultiplayerAllocRecorderMode.cs'),
  (Join-Path $repo 'tests\AllocRecorderModeTests.cs')
)
& $csc -nologo -noconfig -codepage:65001 -langversion:5 -optimize+ -target:exe "-out:$out" $src
if ($LASTEXITCODE -ne 0) { throw "compile failed ($LASTEXITCODE)" }
& $out
$code = $LASTEXITCODE
Write-Host ("ALLOC-RECORDER-MODE-TESTS exit=" + $code)
if ($code -ne 0) { throw "tests failed ($code)" }
