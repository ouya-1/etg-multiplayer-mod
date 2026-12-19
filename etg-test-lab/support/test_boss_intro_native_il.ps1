param([string]$GameRoot = (Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $PSScriptRoot))))
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 is required.' }
$project = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$game = (Resolve-Path -LiteralPath $GameRoot).Path
$outRoot = if ($env:ETGM_TEST_TEMP_OUTPUT -eq '1') { [IO.Path]::GetTempPath() } else { Join-Path $project 'build' }
$out = Join-Path $outRoot ('boss-intro-native-il-' + [Guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $out
$inputs = @((Join-Path $game 'EtG_Data/Managed/Assembly-CSharp.dll'),
    (Join-Path $project 'build/EtgMultiplayerMod.dll'), (Join-Path $game 'BepInEx/core/Mono.Cecil.dll'),
    (Join-Path $PSScriptRoot 'BossIntroNativeIlTests.cs'), $PSCommandPath)
foreach ($artifactPath in $inputs) { Copy-Item -LiteralPath $artifactPath -Destination $out }
$exe = Join-Path $out 'tests.exe'
& (Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe') /nologo /utf8output /langversion:5 "/out:$exe" `
    ("/reference:" + (Join-Path $out 'Mono.Cecil.dll')) (Join-Path $out 'BossIntroNativeIlTests.cs') 2>&1 |
    Set-Content -LiteralPath (Join-Path $out 'compile.log')
if ($LASTEXITCODE -ne 0) { throw "Boss intro IL harness compilation failed: $out" }
$output = @(& $exe (Join-Path $out 'Assembly-CSharp.dll') (Join-Path $out 'EtgMultiplayerMod.dll') (Join-Path $out 'contracts.il') 2>&1)
$exit = $LASTEXITCODE
[ordered]@{ passed=$exit -eq 0; exitCode=$exit; nativeUnityExecution=$false; output=$output; evidence=$out } |
    ConvertTo-Json -Depth 4 | Tee-Object -FilePath (Join-Path $out 'result.json')
if ($exit -ne 0) { throw "Boss intro native IL contract failed: $out" }
