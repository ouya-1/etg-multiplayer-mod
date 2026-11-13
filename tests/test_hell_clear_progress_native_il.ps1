param(
    [string]$GameDirectory = '',
    [string]$HarmonyDirectory = '',
    [Parameter(Mandatory)][string]$Candidate,
    [Parameter(Mandatory)][string]$Out
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path -Parent $PSScriptRoot
$main = $project
$tracked = @(git -C $main status --porcelain --untracked-files=no).Count
$etg = @(Get-Process -Name EtG -ErrorAction SilentlyContinue).Count
$compilers = @(Get-Process -Name csc -ErrorAction SilentlyContinue).Count
if ($tracked -ne 0 -or $etg -ne 0 -or $compilers -ne 0) { throw 'Read-only busy boundary.' }
$Candidate = (Resolve-Path -LiteralPath $Candidate).Path
$Out = [IO.Path]::GetFullPath($Out)
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\') + '\'
if (-not $Out.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be a new TEMP directory.' }
if (Test-Path -LiteralPath $Out) { throw 'Output already exists.' }
$null = New-Item -ItemType Directory -Path $Out
$game = if ($GameDirectory) { (Resolve-Path -LiteralPath $GameDirectory).Path } else { Split-Path -Parent $project }
$core = if ($HarmonyDirectory) { (Resolve-Path -LiteralPath $HarmonyDirectory).Path } else { Join-Path $game 'BepInEx/core' }
$native = Join-Path $game 'EtG_Data/Managed/Assembly-CSharp.dll'
$harmony = Join-Path $core '0Harmony.dll'
$cecil = Join-Path $Out 'Mono.Cecil.dll'
Copy-Item -LiteralPath (Join-Path $core 'Mono.Cecil.dll') -Destination $cecil
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$executable = Join-Path $Out 'HellClearProgressNativeIlTests.exe'
$arguments = @('/nologo', '/noconfig',
            "/reference:$(Join-Path (Split-Path -Parent $compiler) 'System.dll')",
            "/reference:$(Join-Path (Split-Path -Parent $compiler) 'System.Core.dll')", '/utf8output', '/codepage:65001', '/langversion:5',
    "/reference:$cecil", "/out:$executable", (Join-Path $PSScriptRoot 'HellClearProgressNativeIlTests.cs'))
$result = [ordered]@{ status = 'INCOMPLETE'; nativeExecution = $false; candidate = $Candidate;
    boundary = 'Mono.Cecil reads actual original game/Harmony and private candidate only. No game assembly is loaded for execution, and no writer or iterator is invoked.';
    compileCommand = @($compiler) + $arguments }
try {
    $compile = @(& $compiler @arguments 2>&1)
    $result.compileExit = $LASTEXITCODE
    [IO.File]::WriteAllLines((Join-Path $Out 'compile.log'), [string[]]$compile, [Text.UTF8Encoding]::new($false))
    if ($result.compileExit -ne 0) { throw 'Cecil fixture compilation failed; see compile.log.' }
    $output = @(& $executable $native $Candidate $harmony 2>&1)
    $result.testExit = $LASTEXITCODE
    [IO.File]::WriteAllLines((Join-Path $Out 'test.log'), [string[]]$output, [Text.UTF8Encoding]::new($false))
    $result.checks = @($output | Where-Object { $_ -match '^(PASS|FAIL) ' }).Count
    $result.failures = @($output | Where-Object { $_ -match '^FAIL ' })
    if ($result.testExit -ne 0 -or $result.failures.Count -ne 0 -or $result.checks -eq 0) { throw 'Cecil fixture failed; see test.log.' }
    $result.status = 'PASS_READ_ONLY_NOT_NATIVE'
    Write-Output ("HELL_CLEAR_PROGRESS_NATIVE_IL checks={0} failures={1} out={2}" -f $result.checks, $result.failures.Count, $Out)
}
catch {
    $result.failure = $_.Exception.Message
    throw
}
finally {
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
}
