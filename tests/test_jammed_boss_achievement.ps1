param(
    [string]$GameDirectory = '',
    [string]$HarmonyDirectory = '',
    [string]$Source = '',
    [Parameter(Mandatory)][string]$Out,
    [ValidateSet('none', 'source-suppressed', 'flag-only-client', 'duplicate-host-write')]
    [string]$Mutation = 'none'
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path -Parent $PSScriptRoot
if (-not $Source) { $Source = Join-Path $project 'src' }
$Source = (Resolve-Path -LiteralPath $Source).Path
$Out = [IO.Path]::GetFullPath($Out)
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\') + '\'
if (-not $Out.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be a new TEMP directory.' }
if (Test-Path -LiteralPath $Out) { throw 'Output already exists.' }
$null = New-Item -ItemType Directory -Path $Out
$result = [ordered]@{ status = 'INCOMPLETE'; source = $Source; nativeExecution = $false; mutation = $Mutation;
    boundary = 'Complete BossFlagProgress, Protocol, Policy and ReliableStream product sources. Real Harmony patches only explicit CLR PreDeath/reward stand-ins. Platform/GameStats mapping, native qualification, Unity clock, peer ownership and transport are models; no game assembly or real platform API is executed.' }
try {
    $game = if ($GameDirectory) { (Resolve-Path -LiteralPath $GameDirectory).Path } else { Split-Path -Parent $project }
    $core = if ($HarmonyDirectory) { (Resolve-Path -LiteralPath $HarmonyDirectory).Path } else { Join-Path $game 'BepInEx/core' }
    foreach ($name in @('0Harmony.dll', 'Mono.Cecil.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll')) {
        Copy-Item -LiteralPath (Join-Path $core $name) -Destination (Join-Path $Out $name)
    }
    $product = Join-Path $Source 'EtgMultiplayerBossFlagProgress.cs'
    if ($Mutation -ne 'none') {
        $original = [IO.File]::ReadAllText($product)
        if ($Mutation -eq 'source-suppressed') {
            $before = 'if (achievement == Achievement.BEAT_A_JAMMED_BOSS)'
            $after = 'if (achievement == Achievement.KILL_BOSS_WITH_GLITTER)'
        } elseif ($Mutation -eq 'flag-only-client') {
            $before = 'GameManager.Instance.platformInterface.AchievementUnlock(Achievement.BEAT_A_JAMMED_BOSS);'
            $after = 'GameStatsManager.Instance.SetFlag(flag, true);'
        } else {
            $before = 'platform.AchievementUnlock(achievement, playerIndex);'
            $after = $before + "`r`n            GameStatsManager.Instance.SetFlag(GungeonFlags.ACHIEVEMENT_KILL_JAMMED_BOSS, true);"
        }
        $result.mutationCount = [regex]::Matches($original, [regex]::Escape($before)).Count
        if ($result.mutationCount -ne 1) { throw 'Single-source mutation target is not unique.' }
        $product = Join-Path $Out 'MutatedBossFlagProgress.cs'
        [IO.File]::WriteAllText($product, $original.Replace($before, $after), [Text.UTF8Encoding]::new($false))
    }
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $executable = Join-Path $Out 'JammedBossAchievementTests.exe'
    $arguments = @('/nologo', '/utf8output', '/codepage:65001', '/langversion:5', '/optimize-',
        '/main:JammedBossAchievementTests', "/reference:$(Join-Path $Out '0Harmony.dll')", "/out:$executable", $product,
        (Join-Path $Source 'EtgMultiplayerProtocol.cs'), (Join-Path $Source 'EtgMultiplayerTransportPolicy.cs'),
        (Join-Path $Source 'EtgMultiplayerReliableStream.cs'), (Join-Path $PSScriptRoot 'BossFlagProgressTests.cs'),
        (Join-Path $PSScriptRoot 'JammedBossAchievementTests.cs'))
    $result.compileCommand = @($compiler) + $arguments
    $compile = @(& $compiler @arguments 2>&1)
    $result.compileExit = $LASTEXITCODE
    [IO.File]::WriteAllLines((Join-Path $Out 'compile.log'), [string[]]$compile, [Text.UTF8Encoding]::new($false))
    if ($result.compileExit -ne 0) { throw 'Fixture compilation failed; see compile.log.' }
    [string[]]$testArguments = if ($Mutation -eq 'none') { @() } else { @($Mutation) }
    $output = @(& $executable @testArguments 2>&1)
    $result.testExit = $LASTEXITCODE
    [IO.File]::WriteAllLines((Join-Path $Out 'test.log'), [string[]]$output, [Text.UTF8Encoding]::new($false))
    $result.checks = @($output | Where-Object { $_ -match '^(PASS|FAIL) ' }).Count
    $result.failures = @($output | Where-Object { $_ -match '^FAIL ' })
    $result.mutationDetected = @($output | Where-Object { $_ -eq "MUTATION_DETECTED $Mutation" }).Count -eq 1
    if ($result.testExit -ne 0) { throw 'Fixture failed; see test.log.' }
    if ($Mutation -eq 'none' -and ($result.failures.Count -ne 0 -or $result.checks -ne 44)) { throw 'Positive fixture failed; see test.log.' }
    if ($Mutation -ne 'none' -and (-not $result.mutationDetected -or $result.failures.Count -eq 0)) { throw 'Mutation did not produce expected behavioral failures.' }
    $result.status = if ($Mutation -eq 'none') { 'PASS_OFFLINE_NOT_NATIVE' } else { 'EXPECTED_MUTATION_DETECTED_OFFLINE' }
    Write-Output ("JAMMED_BOSS_ACHIEVEMENT checks={0} failures={1} mutation={2} out={3}" -f $result.checks, $result.failures.Count, $Mutation, $Out)
} catch {
    $result.failure = $_.Exception.Message
    throw
} finally {
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
}
