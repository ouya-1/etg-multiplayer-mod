param(
    [Parameter(Mandatory=$true)][string]$CandidateDll,
    [Parameter(Mandatory=$true)][string]$Out
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$run = [IO.Path]::GetFullPath($Out)
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
if (-not $run.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be in TEMP.' }
if (Test-Path -LiteralPath $run) { throw 'Output already exists.' }
$null = New-Item -ItemType Directory -Path $run
$cecil = Join-Path (Split-Path -Parent $project) 'BepInEx/core/Mono.Cecil.dll'
Copy-Item -LiteralPath $cecil -Destination $run
$exe = Join-Path $run 'ArkNoticeNativeIlTests.exe'
$compile = @(& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -utf8output -codepage:65001 -langversion:5 "-reference:$cecil" "-out:$exe" (Join-Path $PSScriptRoot 'ArkNoticeNativeIlTests.cs') 2>&1 | ForEach-Object { $_.ToString() })
$compileExit = $LASTEXITCODE
[IO.File]::WriteAllLines((Join-Path $run 'compile.log'), [string[]]$compile, [Text.UTF8Encoding]::new($false))
if ($compileExit -ne 0) { throw 'Ark notice IL checker compilation failed' }
$native = Join-Path (Split-Path -Parent $project) 'EtG_Data/Managed/Assembly-CSharp.dll'
$output = @(& $exe $native $CandidateDll 2>&1 | ForEach-Object { $_.ToString() })
$testExit = $LASTEXITCODE
[IO.File]::WriteAllLines((Join-Path $run 'test.log'), [string[]]$output, [Text.UTF8Encoding]::new($false))
$failures = @($output | Where-Object { $_ -match '^FAIL ' })
$result = [ordered]@{ status = $(if ($testExit -eq 0 -and $failures.Count -eq 0) { 'PASS_READ_ONLY_NOT_NATIVE' } else { 'FAIL' });
    compileExit = $compileExit; testExit = $testExit; checks = @($output | Where-Object { $_ -match '^(PASS|FAIL) ' }).Count;
    failures = $failures; nativeExecution = $false; candidateDll = $CandidateDll;
    boundary = 'Mono.Cecil reads actual game API and candidate local IL only; no game type, UI, writer or native method executes.' }
[IO.File]::WriteAllText((Join-Path $run 'result.json'), ($result | ConvertTo-Json -Depth 6), [Text.UTF8Encoding]::new($false))
$output
if ($testExit -ne 0 -or $failures.Count -ne 0) { throw 'Ark notice native IL check failed' }
