#Requires -Version 7.0
param([string]$Dll = '', [string]$GameDirectory = '', [string]$OutputDirectory = '')
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$game = if ($GameDirectory) { $GameDirectory } else { Split-Path -Parent $project }
if (-not $Dll) { $Dll = Join-Path $project 'build/EtgMultiplayerMod.dll' }
$run = if ($OutputDirectory) { $OutputDirectory } else { Join-Path $env:TEMP ('gull-intro-identity-' + [guid]::NewGuid().ToString('N')) }
$null = New-Item -ItemType Directory -Path $run
$cecil = Join-Path $run 'Mono.Cecil.dll'
Copy-Item -LiteralPath (Join-Path $game 'BepInEx/core/Mono.Cecil.dll') -Destination $cecil
$exe = Join-Path $run 'tests.exe'
& "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" /nologo /utf8output /langversion:5 `
    "/out:$exe" "/reference:$cecil" (Join-Path $PSScriptRoot 'GullIntroIdentityTests.cs') 2>&1 |
    Set-Content -LiteralPath (Join-Path $run 'compile.log')
if ($LASTEXITCODE -ne 0) { throw "Identity harness compilation failed: $run" }
& $exe $Dll (Join-Path $game 'EtG_Data/Managed/Assembly-CSharp.dll') 2>&1 | Tee-Object -FilePath (Join-Path $run 'result.log')
if ($LASTEXITCODE -ne 0) { throw 'GULL_INTRO_IDENTITY_FAILED' }
Write-Output "GULL_INTRO_IDENTITY_EVIDENCE $run"
