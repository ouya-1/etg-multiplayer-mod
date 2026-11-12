param(
    [string]$Source = '',
    [Parameter(Mandatory)][string]$Out,
    [ValidateSet('none', 'missing-payment-hook', 'missing-info-box')][string]$Mutation = 'none',
    [string]$BepInExCore = ''
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path -Parent $PSScriptRoot
if (-not $Source) { $Source = Join-Path $project 'src' }
$Source = (Resolve-Path -LiteralPath $Source).Path
if (-not $BepInExCore) { $BepInExCore = Join-Path (Split-Path -Parent $project) 'BepInEx/core' }
$BepInExCore = (Resolve-Path -LiteralPath $BepInExCore).Path
$Out = [IO.Path]::GetFullPath($Out)
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\') + '\'
if (-not $Out.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be a new TEMP directory.' }
if (Test-Path -LiteralPath $Out) { throw 'Output already exists.' }
$null = New-Item -ItemType Directory -Path $Out
$result = [ordered]@{ status = 'INCOMPLETE'; source = $Source; mutation = $Mutation; bepInExCore = $BepInExCore; nativeExecution = $false;
    boundary = 'Complete FoyerBossRush product source; real Harmony patches only explicit CLR elevator callbacks. Native qualification, NPC FSM, own meta accounts, TextBoxManager call recording, peers and clock are models. No game assembly, true writer or Unity/Steam executes; a recorded info-box call is not visible-pixel evidence.' }
try {
    foreach ($name in @('0Harmony.dll', 'Mono.Cecil.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll')) {
        Copy-Item -LiteralPath (Join-Path $BepInExCore $name) -Destination (Join-Path $Out $name)
    }
    $product = Join-Path $Source 'EtgMultiplayerFoyerBossRush.cs'
    if ($Mutation -ne 'none') {
        $text = [IO.File]::ReadAllText($product)
        if ($Mutation -eq 'missing-payment-hook') {
            $pattern = [regex]::Escape('prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("FoyerBossRushPaymentPrefix")));')
            $replacement = 'prefix: null);'
        } else {
            $pattern = 'TextBoxManager\.ShowInfoBox\(__instance\.transform\.position \+ new Vector3\(0f, 2f, 0f\),\s*__instance\.transform, 5f, MenuText\("Boss Rush is started and paid for by the host; clients do not need to pay\.",\s*"Boss Rush由主机发起并支付，客机无需付款"\)\);'
            $replacement = ''
        }
        $result.mutationCount = [regex]::Matches($text, $pattern).Count
        if ($result.mutationCount -ne 1) { throw 'Mutation target is not unique.' }
        $product = Join-Path $Out 'MutatedFoyerBossRush.cs'
        [IO.File]::WriteAllText($product, [regex]::Replace($text, $pattern, $replacement), [Text.UTF8Encoding]::new($false))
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
    $summary = 'BOSS_RUSH_PAYMENT checks=54 failures=' + $result.failures.Count
    if ($result.checks -ne 54 -or -not $output.Contains($summary)) { throw 'Fixture did not complete all 54 checks.' }
    if ($Mutation -eq 'none') {
        if ($result.testExit -ne 0 -or $result.failures.Count -ne 0) { throw 'Positive fixture failed.' }
        $result.status = 'PASS_OFFLINE_NOT_NATIVE'
    } else {
        if ($Mutation -eq 'missing-payment-hook') {
            $result.requiredFailures = @('FAIL real-product-installer-patches-payment-trigger-not-only-departure',
                'FAIL client-original-account-and-unlock-not-written-foyer-before-session-3')
        } else {
            $result.requiredFailures = @(foreach ($phase in @('foyer-before-session-', 'active-')) {
                foreach ($metas in @(0, 2, 3, 8)) {
                    'FAIL client-visible-info-box-original-text-anchor-offset-duration-' + $phase + $metas
                }
            })
        }
        $missing = @($result.requiredFailures | Where-Object { -not $result.failures.Contains($_) })
        $result.mutationDetected = $result.testExit -eq 1 -and $missing.Count -eq 0
        if ($Mutation -eq 'missing-info-box') {
            $result.mutationDetected = $result.mutationDetected -and $result.failures.Count -eq $result.requiredFailures.Count
        }
        if (-not $result.mutationDetected) { throw 'Mutation did not cause expected behavioral failures.' }
        $result.status = 'EXPECTED_MUTATION_DETECTED_OFFLINE'
        Write-Output ('MUTATION_DETECTED ' + $Mutation)
    }
    Write-Output ("BOSS_RUSH_PAYMENT checks={0} failures={1} testExit={2} out={3}" -f $result.checks, $result.failures.Count, $result.testExit, $Out)
} catch {
    $result.failure = $_.Exception.Message
    throw
} finally {
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
}
