param(
    [string]$GameDirectory = '',
    [string]$HarmonyDirectory = '',
    [string]$Source = '',
    [Parameter(Mandatory)][string]$Out,
    [ValidateSet('none', 'source-suppressed', 'flag-payload', 'flag-only-client')]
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
    boundary = 'Complete BossFlagProgress, Protocol, Policy and ReliableStream sources. Harmony patches only explicit CLR PreDeath/Actor/Bro/Statues stand-ins. Platform/GameStats, native qualification, projectile hit order, peers, clock and transport are models; no game module, real platform API or player save is executed.' }
try {
    $game = if ($GameDirectory) { (Resolve-Path -LiteralPath $GameDirectory).Path } else { Split-Path -Parent $project }
    $core = if ($HarmonyDirectory) { (Resolve-Path -LiteralPath $HarmonyDirectory).Path } else { Join-Path $game 'BepInEx/core' }
    foreach ($name in @('0Harmony.dll', 'Mono.Cecil.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll')) {
        Copy-Item -LiteralPath (Join-Path $core $name) -Destination (Join-Path $Out $name)
    }
    $product = Join-Path $Source 'EtgMultiplayerBossFlagProgress.cs'
    if ($Mutation -ne 'none') {
        $text = [IO.File]::ReadAllText($product)
        if ($Mutation -eq 'source-suppressed') {
            $before = 'else if (achievement == Achievement.KILL_BOSS_WITH_GLITTER)'
            $after = 'else if (achievement == (Achievement)255)'
            $expected = @('qualified-glitter-event-has-only-event-time-connected-audience', 'glitter-wire-carries-typed-achievement-47-not-flag-none-or-300024')
        } elseif ($Mutation -eq 'flag-payload') {
            $before = 'achievement.HasValue ? (int)achievement.Value : (int)flag'
            $after = 'achievement.HasValue ? (int)GungeonFlags.NONE : (int)flag'
            $expected = @('glitter-wire-carries-typed-achievement-47-not-flag-none-or-300024', 'new-boundary-accepts-real-typed-glitter-event')
        } else {
            $before = 'GameManager.Instance.platformInterface.AchievementUnlock((Achievement)BitConverter.ToInt32(packet, 16));'
            $after = 'GameStatsManager.Instance.SetFlag((GungeonFlags)BitConverter.ToInt32(packet, 16), true);'
            $expected = @('client-consumes-own-original-glitter-platform-api-without-fabricated-flag', 'failed-client-original-glitter-api-not-marked-applied-or-acked')
        }
        $result.mutationCount = [regex]::Matches($text, [regex]::Escape($before)).Count
        if ($result.mutationCount -ne 1) { throw 'Single-source mutation target is not unique.' }
        $product = Join-Path $Out 'MutatedBossFlagProgress.cs'
        [IO.File]::WriteAllText($product, $text.Replace($before, $after), [Text.UTF8Encoding]::new($false))
    }
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $executable = Join-Path $Out 'DayRuinerAchievementTests.exe'
    $arguments = @('/nologo', '/utf8output', '/codepage:65001', '/langversion:5', '/optimize-',
        '/main:DayRuinerAchievementTests', "/reference:$(Join-Path $Out '0Harmony.dll')", "/out:$executable", $product,
        (Join-Path $Source 'EtgMultiplayerProtocol.cs'), (Join-Path $Source 'EtgMultiplayerTransportPolicy.cs'),
        (Join-Path $Source 'EtgMultiplayerReliableStream.cs'), (Join-Path $PSScriptRoot 'BossFlagProgressTests.cs'),
        (Join-Path $PSScriptRoot 'JammedBossAchievementTests.cs'), (Join-Path $PSScriptRoot 'DayRuinerAchievementTests.cs'))
    $result.compileCommand = @($compiler) + $arguments
    $compile = @(& $compiler @arguments 2>&1)
    $result.compileExit = $LASTEXITCODE
    [IO.File]::WriteAllLines((Join-Path $Out 'compile.log'), [string[]]$compile, [Text.UTF8Encoding]::new($false))
    if ($result.compileExit -ne 0) { throw 'Fixture compilation failed; see compile.log.' }
    $output = @(& $executable 2>&1)
    $result.testExit = $LASTEXITCODE
    [IO.File]::WriteAllLines((Join-Path $Out 'test.log'), [string[]]$output, [Text.UTF8Encoding]::new($false))
    $result.checks = @($output | Where-Object { $_ -match '^(PASS|FAIL) ' }).Count
    $result.failures = @($output | Where-Object { $_ -match '^FAIL ' })
    if ($Mutation -eq 'none') {
        if ($result.testExit -ne 0 -or $result.failures.Count -ne 0 -or $result.checks -ne 84) { throw 'Positive fixture failed; see test.log.' }
        $result.status = 'PASS_OFFLINE_NOT_NATIVE'
    } else {
        $result.mutationDetected = $result.testExit -eq 1 -and $result.failures.Count -gt 0
        foreach ($name in $expected) { $result.mutationDetected = $result.mutationDetected -and $result.failures.Contains("FAIL $name") }
        if (-not $result.mutationDetected) { throw 'Mutation did not produce expected behavioral failures.' }
        $result.status = 'EXPECTED_MUTATION_DETECTED_OFFLINE'
        Write-Output ("MUTATION_DETECTED $Mutation")
    }
    Write-Output ("DAY_RUINER_ACHIEVEMENT checks={0} failures={1} testExit={2} mutation={3} out={4}" -f $result.checks, $result.failures.Count, $result.testExit, $Mutation, $Out)
} catch {
    $result.failure = $_.Exception.Message
    throw
} finally {
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
}
