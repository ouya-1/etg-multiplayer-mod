#requires -Version 7.0
param(
    [string]$OutputDirectory,
    [string]$GameDirectory = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon'
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
$project = Split-Path -Parent $PSScriptRoot
$run = New-OfflineFixture $OutputDirectory 'etgm-redteam-scope-'
$result = [ordered]@{ nativeUnityExecution = $false; runs = $run.Runs; cases = [ordered]@{}; cleanup = 'pending' }
try {
    $product = Join-Path $run.Scratch 'ProductMembers.cs'
    & (Join-Path $project 'tools/extract_product_members.ps1') -Source (Join-Path $project 'src') `
        -Out $product -Usings @('System.Reflection','HarmonyLib') -Members @{
            'EtgMultiplayerWorldLoot.cs' = @('currencySpawnDepth','personalWalletCoinDepth','CurrencySpawnPrefix',
                'CurrencySpawnFinalizer','PersonalCurrencySpawnPrefix','PersonalCurrencySpawnFinalizer','ClearWorldLootState')
            'EtgMultiplayerEnemyDeathDrop.cs' = @('DeathDropScope','BeginDebrisCapture','deathDropCaptureDepth','deathDropBeforeIds')
            'EtgMultiplayerPlayerBurnBurst.cs' = @('PlayerBurnBurstScope','playerBurnBurstScope')
            'EtgMultiplayerPlayerExplosionDamage.cs' = @('MatterAntimatterScope','PlayerExplosionSource',
                'PlayerExplosionMoveNextFinalizer','pendingPlayerExplosionSource','activePlayerExplosionSource')
            'EtgMultiplayerLifecycle.cs' = @('PatchCoopIterator')
            'EtgMultiplayerReinforcementVfx.cs' = @('InstallReinforcementVfx')
            'EtgMultiplayerEnemyScriptAudio.cs' = @('InstallEnemyScriptAudio','PatchEnemyScriptAudio','enemyScriptAudioHookInstalled')
        }
    $exe = Join-Path $run.Scratch 'ScopeFinalizers.exe'
    $core = Join-Path $GameDirectory 'BepInEx/core'
    $references = @('0Harmony.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll', 'Mono.Cecil.dll') |
        ForEach-Object { '/r:' + (Join-Path $core $_) }
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $compile = Invoke-OfflineFixtureProcess $run $compiler (@('/nologo','/noconfig','/langversion:5','/target:exe', '/r:System.dll', '/r:System.Core.dll',
        "/out:$exe", $product, (Join-Path $PSScriptRoot 'RedteamScopeFinalizersTests.cs')) + $references) 'compile'
    if ($compile.ExitCode -ne 0) { throw $compile.Text }
    foreach ($name in @('candidate','currency','death-drop','matter','burn','explosion')) {
        $test = Invoke-OfflineFixtureProcess $run $exe @($core, $name) $name
        $summary = [regex]::Match($test.Text, '(?m)^SCOPE_FINALIZERS checks=(\d+) failures=(\d+)')
        $failed = @([regex]::Matches($test.Text, '(?m)^FAIL (.+)\r?$') | ForEach-Object { $_.Groups[1].Value.Trim() })
        $expected = if ($name -eq 'candidate') { @() } else { @("$name cleanup") }
        if (!$summary.Success -or $test.ExitCode -ne [int]($name -ne 'candidate') -or
            ($failed -join ',') -cne ($expected -join ',')) { throw "Unexpected $name result: $($test.Text)" }
        $result.cases[$name] = @{ checks = [int]$summary.Groups[1].Value; failures = $failed }
    }
    $result.status = 'PASS'
} catch {
    $result.status = 'FAIL'
    $result.error = $_.Exception.Message
    throw
} finally {
    $result.cleanup = Remove-OfflineFixtureScratch $run
    $result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $run.Output 'result.json')
}
