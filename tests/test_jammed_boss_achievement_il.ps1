param(
    [string]$GameDirectory = '',
    [string]$HarmonyDirectory = '',
    [Parameter(Mandatory)][string]$Candidate,
    [Parameter(Mandatory)][string]$Native,
    [Parameter(Mandatory)][string]$Out
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path -Parent $PSScriptRoot
$Candidate = (Resolve-Path -LiteralPath $Candidate).Path
$Native = (Resolve-Path -LiteralPath $Native).Path
$Out = [IO.Path]::GetFullPath($Out)
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\') + '\'
if (-not $Out.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be a new TEMP directory.' }
if (Test-Path -LiteralPath $Out) { throw 'Output already exists.' }
$null = New-Item -ItemType Directory -Path $Out
$result = [ordered]@{ status = 'INCOMPLETE'; candidate = $Candidate; native = $Native; nativeExecution = $false;
    boundary = 'Mono.Cecil ReadAssembly/Dispose of real native and candidate metadata only. Never Assembly.Load game modules, invoke a native writer, install Harmony into the game or execute Unity/Steam.'; checks = @() }
try {
    $game = if ($GameDirectory) { (Resolve-Path -LiteralPath $GameDirectory).Path } else { Split-Path -Parent $project }
    $core = if ($HarmonyDirectory) { (Resolve-Path -LiteralPath $HarmonyDirectory).Path } else { Join-Path $game 'BepInEx/core' }
    $cecil = Join-Path $Out 'Mono.Cecil.dll'
    Copy-Item -LiteralPath (Join-Path $core 'Mono.Cecil.dll') -Destination $cecil
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    foreach ($checker in @('BossFlagProgressNativeIlTests', 'JammedBossAchievementNativeIlTests')) {
        $executable = Join-Path $Out ($checker + '.exe')
        $arguments = @('/nologo', '/utf8output', '/codepage:65001', '/langversion:5',
            "/reference:$cecil", "/out:$executable", (Join-Path $PSScriptRoot ($checker + '.cs')))
        $compile = @(& $compiler @arguments 2>&1)
        $compileExit = $LASTEXITCODE
        [IO.File]::WriteAllLines((Join-Path $Out ($checker + '-compile.log')), [string[]]$compile, [Text.UTF8Encoding]::new($false))
        if ($compileExit -ne 0) { throw "$checker compilation failed." }
        $output = @(& $executable $Native $Candidate 2>&1)
        $testExit = $LASTEXITCODE
        [IO.File]::WriteAllLines((Join-Path $Out ($checker + '.log')), [string[]]$output, [Text.UTF8Encoding]::new($false))
        $record = [ordered]@{ checker = $checker; compileExit = $compileExit; testExit = $testExit;
            checks = @($output | Where-Object { $_ -match '^(PASS|FAIL) ' }).Count;
            failures = @($output | Where-Object { $_ -match '^FAIL ' }); compileCommand = @($compiler) + $arguments }
        $result.checks += $record
        if ($testExit -ne 0 -or $record.failures.Count -ne 0) { throw "$checker metadata check failed." }
    }
    $result.status = 'PASS_METADATA_ONLY_NOT_NATIVE'
    Write-Output ("JAMMED_BOSS_IL checkers={0} out={1}" -f $result.checks.Count, $Out)
} catch {
    $result.failure = $_.Exception.Message
    throw
} finally {
    $result | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
}
