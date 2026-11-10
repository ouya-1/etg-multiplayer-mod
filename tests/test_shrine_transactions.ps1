param(
    [string]$Source = '',
    [Parameter(Mandatory)][string]$Out,
    [switch]$ExpectFailure,
    [ValidateSet('None', 'NoGlassHide', 'NoGlassPlay', 'WrongGlassVerdict', 'EarlySpentReturn', 'NoGlassActiveGate')]
    [string]$Mutation = 'None'
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) {
    throw 'PowerShell 7 required.'
}
$project = Split-Path -Parent $PSScriptRoot
if (-not $Source) { $Source = Join-Path $project 'src' }
$Source = (Resolve-Path -LiteralPath $Source).Path
$Out = [IO.Path]::GetFullPath($Out)
if (Test-Path -LiteralPath $Out) { throw "Refusing to overwrite evidence: $Out" }
$null = New-Item -ItemType Directory -Path $Out
$names = @('EtgMultiplayerShrines.cs', 'EtgMultiplayerShrineRules.cs', 'EtgMultiplayerShrineMeta.cs')
$extra = Join-Path $Source 'EtgMultiplayerShrineTransactions.cs'
if (Test-Path -LiteralPath $extra) { $names += 'EtgMultiplayerShrineTransactions.cs' }
$inputs = @(foreach ($name in $names) { Join-Path $Source $name })
$inputs += @($PSCommandPath, (Join-Path $PSScriptRoot 'ShrineTransactionTests.cs'))
$core = Join-Path (Split-Path -Parent $project) 'BepInEx/core'
$libraries = @('0Harmony.dll', 'Mono.Cecil.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll')
$inputs += @(foreach ($name in $libraries) { Join-Path $core $name })
foreach ($path in $inputs) {
    $snapshot = Join-Path $Out (Split-Path -Leaf $path)
    Copy-Item -LiteralPath $path -Destination $snapshot
}
$expectedCase = ''
if ($Mutation -ne 'None') {
    $path = Join-Path $Out 'EtgMultiplayerShrineTransactions.cs'
    $text = [IO.File]::ReadAllText($path)
    $from, $to, $expectedCase = switch ($Mutation) {
        NoGlassHide { 'advanced.ShatterSpriteDisable.renderer.enabled = false;'; ';'; 'glass-spent-state-hides-without-event' }
        NoGlassPlay { 'advanced.ShatterSystem.GetComponent<ParticleSystem>().Play();'; ';'; 'glass-granted-first-event-and-duplicate' }
        WrongGlassVerdict { 'accepted.verdict == ShrineVerdict.Granted'; 'accepted.verdict == ShrineVerdict.Spent'; 'glass-spent-state-hides-without-event' }
        NoGlassActiveGate { '&& !advanced.ShatterSystem.activeSelf'; ''; 'glass-native-played-system-is-not-restarted' }
        EarlySpentReturn { 'accepted.stateDone = previous.stateDone;'; 'accepted.stateDone = previous.stateDone; return accepted.stateDone;'; 'glass-repeat-before-granted-keeps-first-event' }
    }
    if ([regex]::Matches($text, [regex]::Escape($from)).Count -ne 1) { throw 'Mutation site not unique.' }
    [IO.File]::WriteAllText($path, $text.Replace($from, $to))
    $ExpectFailure = $true
}
$result = [ordered]@{
    mutation=$Mutation;expectedCase=$expectedCase
    status='INCOMPLETE';source=$Source;out=$Out;expectedFailure=[bool]$ExpectFailure
    nativeUnityExecution=$false;harmonyExecution=$true;projection='none; complete product source files'
    boundary='fixture Unity objects, native costs/effects/conversations, clock, identity registry and transport'
    codecRevision=241
    invocation=[ordered]@{command=$MyInvocation.Line;cwd=$PWD.Path;windir=$env:WINDIR}
}
try {
    $csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $exe = Join-Path $Out 'shrine-transactions.exe'
    $arguments = @('/nologo', '/utf8output', '/langversion:5', '/optimize-', "/out:$exe",
        "/reference:$(Join-Path $Out '0Harmony.dll')")
    $arguments += @(foreach ($name in $names + @('ShrineTransactionTests.cs')) { Join-Path $Out $name })
    $result.compileCommand = @($csc) + $arguments
    $compile = @(& $csc @arguments 2>&1)
    $result.compileExit = $LASTEXITCODE
    $compile | Set-Content -LiteralPath (Join-Path $Out 'compile.log') -Encoding utf8NoBOM
    if ($result.compileExit -ne 0) { throw "Compilation failed: $Out\compile.log" }
    $output = @(& $exe 2>&1)
    $result.testExit = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $Out 'test.log') -Encoding utf8NoBOM
    $result.checks = @($output | Where-Object { $_ -match '^(PASS|FAIL) ' }).Count
    $result.failures = @($output | Where-Object { $_ -match '^FAIL ' })
    $result.summary = @($output | Where-Object { $_ -match '^SHRINE-TRANSACTIONS ' })
    if ($expectedCase -and @($result.failures | Where-Object { $_.StartsWith('FAIL ' + $expectedCase + ' ::') }).Count -ne 1) {
        throw 'Expected glass-shrine assertion was not reached.'
    }
    if ($result.checks -eq 0 -or $result.summary.Count -ne 1 -or
        $result.testExit -ne [int][bool]$ExpectFailure -or
        ([bool]$ExpectFailure -ne ($result.failures.Count -gt 0))) {
        throw "Unexpected product path outcome: $Out\test.log"
    }
    $result.status = 'PASS_OFFLINE_PRODUCT_PATHS_NOT_NATIVE'
    Write-Output ("SHRINE_TRANSACTIONS checks={0} failures={1} expectedFailure={2} out={3}" -f
        $result.checks, $result.failures.Count, [bool]$ExpectFailure, $Out)
}
catch {
    $result.failure = $_.Exception.ToString()
    throw
}
finally {
    $result | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
}
