param([Parameter(Mandatory)][string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$output = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $output) { throw 'Output directory must be fresh' }
New-Item -ItemType Directory -Path $output | Out-Null
$game = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$native = Join-Path $game 'EtG_Data/Managed/Assembly-CSharp.dll'
$cecil = Join-Path $game 'BepInEx/core/Mono.Cecil.dll'
$harmony = Join-Path $game 'BepInEx/core/0Harmony.dll'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$executable = Join-Path $output 'BelloReactionNativeIlTests.exe'
Copy-Item -LiteralPath $cecil -Destination $output
$compile = @(& $compiler -nologo -utf8output -codepage:65001 -langversion:5 "-r:$cecil" "-out:$executable" `
    (Join-Path $PSScriptRoot 'BelloReactionNativeIlTests.cs') 2>&1 | ForEach-Object { "$_" })
$compileExit = $LASTEXITCODE
[IO.File]::WriteAllLines((Join-Path $output 'compile.log'), $compile)
$testExit = $null
$results = @()
if ($compileExit -eq 0) {
    $results = @(& $executable $native $harmony 2>&1 | ForEach-Object { "$_" })
    $testExit = $LASTEXITCODE
}
[IO.File]::WriteAllLines((Join-Path $output 'tests.log'), $results)
[ordered]@{ compileExit=$compileExit; testExit=$testExit; nativeAssembly=$native;
    nativeUnityExecution=$false; scope='Read-only native IL and Harmony metadata; no native methods called' } |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8
$compile
$results
if ($compileExit -ne 0 -or $testExit -ne 0) { exit 1 }
