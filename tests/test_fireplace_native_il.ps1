param()
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$game = Split-Path -Parent $project
$out = Join-Path $project ('build/fireplace-native-il-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$inputs = Join-Path $out 'inputs'
$null = New-Item -ItemType Directory -Path $inputs
$files = @((Join-Path $game 'EtG_Data/Managed/Assembly-CSharp.dll'),
    (Join-Path $project 'build/EtgMultiplayerMod.dll'), (Join-Path $game 'BepInEx/core/Mono.Cecil.dll'),
    (Join-Path $PSScriptRoot 'FireplaceNativeIlTests.cs'), $PSCommandPath)
$manifest = foreach ($file in $files) {
    $snapshot = Join-Path $inputs (Split-Path -Leaf $file)
    Copy-Item -LiteralPath $file -Destination $snapshot
    [ordered]@{ source=$file; snapshot=$snapshot; sha256=(Get-FileHash -LiteralPath $snapshot).Hash }
}
$manifest | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $out 'manifest.json') -Encoding utf8
Copy-Item -LiteralPath (Join-Path $inputs 'Mono.Cecil.dll') -Destination $out
$exe = Join-Path $out 'FireplaceNativeIlTests.exe'
$compile = & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /utf8output /langversion:5 `
    "-r:$inputs/Mono.Cecil.dll" "-out:$exe" (Join-Path $inputs 'FireplaceNativeIlTests.cs') 2>&1
$compile | Set-Content -LiteralPath (Join-Path $out 'compile.txt') -Encoding utf8
if ($LASTEXITCODE -ne 0) { $compile | Write-Output; throw 'Native IL fixture compilation failed' }
$log = & $exe (Join-Path $inputs 'Assembly-CSharp.dll') (Join-Path $inputs 'EtgMultiplayerMod.dll') (Join-Path $out 'contracts.il') 2>&1
$exitCode = $LASTEXITCODE
$log | Set-Content -LiteralPath (Join-Path $out 'test.log') -Encoding utf8
[ordered]@{ exitCode=$exitCode; nativeUnityExecution=$false; pass=($exitCode -eq 0) } |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
$log | Write-Output
if ($exitCode -ne 0) { throw "Native IL checks failed: $out" }
Write-Output "FIREPLACE-NATIVE-IL $out"
