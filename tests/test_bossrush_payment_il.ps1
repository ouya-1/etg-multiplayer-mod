param(
    [Parameter(Mandatory)][string]$Candidate,
    [Parameter(Mandatory)][string]$Native,
    [Parameter(Mandatory)][string]$Out,
    [Parameter(Mandatory)][byte]$ExpectedWire,
    [Parameter(Mandatory)][int]$ExpectedCompatibility,
    [Parameter(Mandatory)][string]$ExpectedPluginVersion,
    [string]$BepInExCore = ''
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path -Parent $PSScriptRoot
$Candidate = (Resolve-Path -LiteralPath $Candidate).Path
$Native = (Resolve-Path -LiteralPath $Native).Path
if (-not $BepInExCore) { $BepInExCore = Join-Path (Split-Path -Parent $project) 'BepInEx/core' }
$BepInExCore = (Resolve-Path -LiteralPath $BepInExCore).Path
$Out = [IO.Path]::GetFullPath($Out)
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\') + '\'
if (-not $Out.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be a new TEMP directory.' }
if (Test-Path -LiteralPath $Out) { throw 'Output already exists.' }
$null = New-Item -ItemType Directory -Path $Out
$result = [ordered]@{ status = 'INCOMPLETE'; candidate = $Candidate; native = $Native; bepInExCore = $BepInExCore;
    expectedWire = $ExpectedWire; expectedCompatibility = $ExpectedCompatibility; expectedPluginVersion = $ExpectedPluginVersion; nativeExecution = $false;
    boundary = 'Mono.Cecil ReadAssembly/Dispose of real native and candidate metadata only. Never Assembly.Load a game module, execute a native writer or install Harmony into the game. Direct call sites and local argument IL sequences only, not a complete CFG or transitive absence proof. No Unity/Steam/real save or pixel check.' }
try {
    $cecil = Join-Path $Out 'Mono.Cecil.dll'
    Copy-Item -LiteralPath (Join-Path $BepInExCore 'Mono.Cecil.dll') -Destination $cecil
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $checker = 'BossRushPaymentNativeIlTests'
    $executable = Join-Path $Out ($checker + '.exe')
    $arguments = @('/nologo', '/utf8output', '/codepage:65001', '/langversion:5',
        "/reference:$cecil", "/out:$executable", (Join-Path $PSScriptRoot ($checker + '.cs')))
    $result.compileCommand = @($compiler) + $arguments
    $compile = @(& $compiler @arguments 2>&1)
    $result.compileExit = $LASTEXITCODE
    [IO.File]::WriteAllLines((Join-Path $Out ($checker + '-compile.log')), [string[]]$compile, [Text.UTF8Encoding]::new($false))
    if ($result.compileExit -ne 0) { throw 'Metadata checker compilation failed.' }
    $result.testCommand = @($executable, $Native, $Candidate, [string]$ExpectedWire, [string]$ExpectedCompatibility, $ExpectedPluginVersion)
    $output = @(& $executable $Native $Candidate $ExpectedWire $ExpectedCompatibility $ExpectedPluginVersion 2>&1)
    $result.testExit = $LASTEXITCODE
    [IO.File]::WriteAllLines((Join-Path $Out ($checker + '.log')), [string[]]$output, [Text.UTF8Encoding]::new($false))
    $result.checks = @($output | Where-Object { $_ -match '^(PASS|FAIL) ' }).Count
    $result.failures = @($output | Where-Object { $_ -match '^FAIL ' })
    $result.unverifiable = @($output | Where-Object { $_ -match '^UNVERIFIABLE ' })
    if ($result.testExit -ne 0 -or $result.failures.Count -ne 0) { throw 'Metadata checker failed.' }
    $result.status = 'PASS_METADATA_ONLY_NOT_NATIVE'
    Write-Output ("BOSS_RUSH_PAYMENT_IL checks={0} unverifiable={1} out={2}" -f $result.checks, $result.unverifiable.Count, $Out)
} catch {
    $result.failure = $_.Exception.Message
    throw
} finally {
    $result | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
}
