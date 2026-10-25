#Requires -Version 7.0
param([string]$Dll = '')
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$game = Split-Path -Parent $project
if (-not $Dll) { $Dll = Join-Path $project 'build/EtgMultiplayerMod.dll' }
$run = Join-Path $project ('build/gull-intro-identity-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $run
$cecil = Join-Path $run 'Mono.Cecil.dll'
Copy-Item -LiteralPath (Join-Path $game 'BepInEx/core/Mono.Cecil.dll') -Destination $cecil
$exe = Join-Path $run 'tests.exe'
& "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" /nologo /utf8output /langversion:5 `
    "/out:$exe" "/reference:$cecil" (Join-Path $PSScriptRoot 'GullIntroIdentityTests.cs') 2>&1 |
    Set-Content -LiteralPath (Join-Path $run 'compile.log')
if ($LASTEXITCODE -ne 0) { throw "Identity harness compilation failed: $run" }
& $exe $Dll 2>&1 | Tee-Object -FilePath (Join-Path $run 'result.log')
if ($LASTEXITCODE -ne 0) { throw 'GULL_INTRO_IDENTITY_FAILED' }
Get-FileHash -LiteralPath $Dll, $PSCommandPath, (Join-Path $PSScriptRoot 'GullIntroIdentityTests.cs') |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'source-manifest.json')
Write-Output "GULL_INTRO_IDENTITY_EVIDENCE $run"
