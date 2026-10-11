$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$game = Split-Path -Parent $project
$managed = Join-Path $game 'EtG_Data\Managed'
$root = Join-Path $project ('build\platform-isolation-tests-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$runtime = Join-Path $root 'runtime'
$bin = Join-Path $runtime 'BepInEx\patchers'
$null = New-Item -ItemType Directory -Path $bin
$sources = @('ProbeSaveIsolationPatcher.cs','ProbePlatformIsolationPatcher.cs','ProbePlatformPolicy.cs',
    'ProbePlatformIsolation.cs','ProbePlatformIsolationTests.cs')
foreach ($source in $sources) { Copy-Item -LiteralPath (Join-Path $PSScriptRoot $source) -Destination $root }
$originals = @("$managed\Assembly-CSharp.dll","$managed\Assembly-CSharp-firstpass.dll",
    "$project\build\EtgMultiplayerMod.dll","$game\BepInEx\plugins\EtgMultiplayerMod.dll")
$before = @($originals | Get-FileHash)
@((Get-ChildItem -LiteralPath $root -Filter '*.cs' | Get-FileHash)) + $before |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $root 'inputs.json') -Encoding UTF8
$compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$patcher = Join-Path $bin 'ProbeEarlyIsolation.dll'
Copy-Item -LiteralPath "$game\BepInEx\core\Mono.Cecil.dll" -Destination $bin
& $compiler -nologo -noconfig -nostdlib+ -codepage:65001 -langversion:5 -target:library "-out:$patcher" `
    "-r:$managed\mscorlib.dll" "-r:$managed\System.dll" "-r:$managed\System.Core.dll" "-r:$bin\Mono.Cecil.dll" `
    "$root\ProbeSaveIsolationPatcher.cs" "$root\ProbePlatformIsolationPatcher.cs" "$root\ProbePlatformPolicy.cs"
if ($LASTEXITCODE -ne 0) { throw 'Preloader compile failed' }
$tester = Join-Path $bin 'ProbePlatformIsolationTests.exe'
& $compiler -nologo -codepage:65001 -langversion:5 -target:exe "-out:$tester" "-r:$bin\Mono.Cecil.dll" "-r:$patcher" `
    "$root\ProbePlatformIsolationTests.cs" "$root\ProbePlatformIsolation.cs" "$root\ProbePlatformPolicy.cs"
if ($LASTEXITCODE -ne 0) { throw 'Guard tester compile failed' }
foreach ($mode in 'unpatched','success-mutant','native-call-mutant','valid') {
    & $tester $managed $runtime $mode "$project\build\EtgMultiplayerMod.dll" 2>&1 | Tee-Object -FilePath (Join-Path $root "$mode.log")
    if ($LASTEXITCODE -ne 0) { throw "Isolation test failed: $mode" }
}
foreach ($item in $before) {
    if ((Get-FileHash -LiteralPath $item.Path).Hash -ne $item.Hash) { throw 'Original game/plugin changed' }
}
Write-Output "PASS original hashes unchanged; evidence $root"
