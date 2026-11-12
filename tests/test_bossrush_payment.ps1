param(
    [string]$Source = '',
    [Parameter(Mandatory)][string]$Out,
    [ValidateSet('none', 'missing-payment-hook')][string]$Mutation = 'none'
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
$result = [ordered]@{ status = 'INCOMPLETE'; source = $Source; mutation = $Mutation; nativeExecution = $false;
    boundary = 'Complete FoyerBossRush product source; real Harmony patches only explicit CLR elevator callbacks. Native qualification, NPC FSM, own meta accounts, lobby rendering, peers and clock are models. No game assembly, true writer or Unity/Steam executes.' }
try {
    $core = Join-Path (Split-Path -Parent $project) 'BepInEx/core'
    foreach ($name in @('0Harmony.dll', 'Mono.Cecil.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll')) {
        Copy-Item -LiteralPath (Join-Path $core $name) -Destination (Join-Path $Out $name)
    }
    $product = Join-Path $Source 'EtgMultiplayerFoyerBossRush.cs'
    if ($Mutation -ne 'none') {
        $text = [IO.File]::ReadAllText($product)
        $before = 'prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("FoyerBossRushPaymentPrefix")));'
        $result.mutationCount = [regex]::Matches($text, [regex]::Escape($before)).Count
        if ($result.mutationCount -ne 1) { throw 'Mutation target is not unique.' }
        $product = Join-Path $Out 'MutatedFoyerBossRush.cs'
        [IO.File]::WriteAllText($product, $text.Replace($before, 'prefix: null);'), [Text.UTF8Encoding]::new($false))
    }
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $executable = Join-Path $Out 'BossRushPaymentTests.exe'
    $arguments = @('/nologo', '/utf8output', '/codepage:65001', '/langversion:5', '/optimize-',
        '/main:BossRushPaymentTests', "/reference:$(Join-Path $Out '0Harmony.dll')", "/out:$executable",
        $product, (Join-Path $PSScriptRoot 'BossRushPaymentTests.cs'))
    $result.compileCommand = @($compiler) + $arguments
    $compile = @(& $compiler @arguments 2>&1)
    $result.compileExit = $LASTEXITCODE
    [IO.File]::WriteAllLines((Join-Path $Out 'compile.log'), [string[]]$compile, [Text.UTF8Encoding]::new($false))
    if ($result.compileExit -ne 0) { throw 'Fixture compilation failed.' }
    $output = @(& $executable 2>&1)
    $result.testExit = $LASTEXITCODE
    [IO.File]::WriteAllLines((Join-Path $Out 'test.log'), [string[]]$output, [Text.UTF8Encoding]::new($false))
    $result.checks = @($output | Where-Object { $_ -match '^(PASS|FAIL) ' }).Count
    $result.failures = @($output | Where-Object { $_ -match '^FAIL ' })
    if ($Mutation -eq 'none') {
        if ($result.testExit -ne 0 -or $result.failures.Count -ne 0) { throw 'Positive fixture failed.' }
        $result.status = 'PASS_OFFLINE_NOT_NATIVE'
    } else {
        $result.mutationDetected = $result.testExit -eq 1 -and $result.failures.Contains('FAIL real-product-installer-patches-payment-trigger-not-only-departure') -and $result.failures.Contains('FAIL client-original-account-and-unlock-not-written-foyer-before-session-3')
        if (-not $result.mutationDetected) { throw 'Mutation did not cause expected behavioral failures.' }
        $result.status = 'EXPECTED_MUTATION_DETECTED_OFFLINE'
        Write-Output 'MUTATION_DETECTED missing-payment-hook'
    }
    Write-Output ("BOSS_RUSH_PAYMENT checks={0} failures={1} testExit={2} out={3}" -f $result.checks, $result.failures.Count, $result.testExit, $Out)
} catch {
    $result.failure = $_.Exception.Message
    throw
} finally {
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
}
