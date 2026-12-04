#requires -Version 7.0
param(
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [string]$GameDirectory = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon',
    [string]$OutputDirectory = '',
    [ValidateSet('none', 'BUG04', 'BUG04_RELOAD_PRIORITY', 'BUG04_RELOAD_PASS_550', 'BUG04_RELOAD_PROJECTILE', 'BUG04_RELOAD_BLOCK_GOOP', 'BUG05', 'BUG06', 'BUG07', 'BUG09')][string]$NegativeControl = 'none'
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
$run = New-OfflineFixture $OutputDirectory 'etgm-h3-authority-'
$root = Split-Path -Parent $PSScriptRoot
$mastery = [IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerMasteryHiddenFloor.cs'))
$result = [ordered]@{ status = 'INCOMPLETE'; negativeControl = $NegativeControl; nativeUnityExecution = $false; window = 'NOT_USED' }
try {
    foreach ($binding in @(
        @('thrownGoopBounce', 'ClientItemAuthorityPrefix', 'ClientThrownGoopBouncedPostfix'),
        @('radialSlowInterfaceDo', 'ClientItemAuthorityPrefix', 'ClientRadialSlowInterfacePostfix'),
        @('bracketKeyEffect', 'ClientItemAuthorityPrefix', 'ClientBracketKeyDoEffectPostfix'),
        @('appliesGoopHit', 'ClientItemAuthorityPrefix', 'ClientAppliesGoopDoerPostfix'),
        @('spawnOnReloadDo', 'ClientSpawnOnReloadPrefix', 'ClientSpawnOnReloadDoSpawnPostfix'))) {
        $pattern = 'harmony\.Patch\(' + $binding[0] + ', prefix: new HarmonyMethod\(hooks, "' + $binding[1] +
            '"\),\s*postfix: new HarmonyMethod\(hooks, "' + $binding[2] + '"\)\);'
        if ($mastery -notmatch $pattern) { throw "Missing authority binding $($binding[0])" }
    }
    if ($mastery -notmatch 'harmony\.Patch\(gameActorApplyEffect, prefix: new HarmonyMethod\(hooks, "ClientEnemyStatusEffectPrefix"\)\)') {
        throw 'Missing Last status prefix registration'
    }
    $floorFields = [regex]::Match($mastery, '(?ms)^        private int remoteMimicPassiveTrackedFloor\b.*?(?=^        private void InstallMasteryAndHiddenFloorHooks)').Value
    $fieldNames = @([regex]::Matches($floorFields, '(?m)^        private (?:readonly )?[^=;\r\n]+?\s+(\w+)\s*(?:=|;)') |
        ForEach-Object { $_.Groups[1].Value })
    $generated = Join-Path $run.Scratch 'ProductMembers.cs'
    & (Join-Path $root 'tools/extract_product_members.ps1') -Source $SourceDirectory -Out $generated -Usings @('HarmonyLib', 'System.Reflection') -Members @{
        'EtgMultiplayerGoop.cs' = @('InstallGoopAuthorityHooks', 'GoopClientWritePrefix', 'PatchGoopCellHook')
        'EtgMultiplayerWolfHits.cs' = @('ApplyWolfDebuff')
        'EtgMultiplayerMasteryHiddenFloor.cs' = $fieldNames + @('ClearMasteryAndHiddenFloorState',
            'ClientItemAuthorityPrefix', 'ClientChaffShopStealingPrefix', 'ClientSpawnOnReloadPrefix', 'EmptyItemRoutine',
            'ClientEnemyStatusEffectPrefix', 'ClientEnemyStatusEffectPostfix')
    }
    $body = [IO.File]::ReadAllText($generated)
    $anchor = ''; $replacement = ''; $expected = ''
    switch ($NegativeControl) {
        'BUG04' {
            $anchor = '|| plugin.applyingNetworkGoop || plugin.goopNativeInstalling;'
            $replacement = '|| plugin.IsClient || plugin.applyingNetworkGoop || plugin.goopNativeInstalling;'
            $expected = 'FAIL BUG04 writes mode 0'
        }
        'BUG04_RELOAD_PRIORITY' {
            $anchor = "[HarmonyPriority(Priority.Last)]`n        private static bool ClientSpawnOnReloadPrefix("
            $replacement = "private static bool ClientSpawnOnReloadPrefix("
            $expected = 'FAIL BUG04 reload prefix has Last priority'
        }
        'BUG04_RELOAD_PASS_550' {
            $anchor = 'if (gun != null && gun.PickupObjectId == 550) return true;'
            $replacement = ''
            $expected = 'FAIL BUG04 reload gun 550 passes'
        }
        'BUG04_RELOAD_PROJECTILE' {
            $anchor = 'if (spawnObject == null || spawnObject.GetComponent<Projectile>() != null) return true;'
            $replacement = 'if (spawnObject == null) return true;'
            $expected = 'FAIL BUG04 reload projectile passes'
        }
        'BUG04_RELOAD_BLOCK_GOOP' {
            $anchor = 'if (!isGoopOrManaged) return true;'
            $replacement = 'return true;'
            $expected = 'FAIL BUG04 reload 196 zero-force blocked and earlier capture plus postfix survive'
        }
        'BUG05' {
            $anchor = '&& plugin.wolfHitScope == null) return;'
            $replacement = '&& plugin.wolfHitScope == null && !plugin.IsClient) return;'
            $expected = 'FAIL BUG05 absent wolf scope blocks local debuff'
        }
        'BUG06' {
            $anchor = "ClientEnemyStatusEffectPostfix(__instance, __0, __2);`n            return false;"
            $replacement = "ClientEnemyStatusEffectPostfix(__instance, __0, __2);`n            return true;"
            $expected = 'FAIL BUG06 tracked unknown effect cannot mutate client enemy'
        }
        'BUG07' {
            $anchor = 'ClientEnemyStatusEffectPostfix(__instance, __0, __2);'
            $replacement = ''
            $expected = 'FAIL BUG07 charm forwarded before native suppression'
        }
        'BUG09' {
            $anchor = 'clientGoopDoerSentEnemies.Clear();'
            $replacement = ''
            $expected = 'FAIL BUG09 clear clientGoopDoerSentEnemies'
        }
    }
    if ($anchor) {
        $body = $body.Replace("`r`n", "`n")
        if ([regex]::Matches($body, [regex]::Escape($anchor)).Count -ne 1) { throw 'Mutation anchor must be unique' }
        [IO.File]::WriteAllText($generated, $body.Replace($anchor, $replacement))
    }
    $core = Join-Path $GameDirectory 'BepInEx/core'
    foreach ($name in @('0Harmony.dll', 'Mono.Cecil.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll')) {
        Copy-Item -LiteralPath (Join-Path $core $name) -Destination $run.Scratch
    }
    $exe = Join-Path $run.Scratch 'H3AuthorityTests.exe'
    $compile = Invoke-OfflineFixtureProcess $run "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" @(
        '/nologo', '/noconfig', '/utf8output', '/langversion:5', '/optimize+', '/target:exe', '/r:System.dll', '/r:System.Core.dll', "/out:$exe",
        "/r:$(Join-Path $run.Scratch '0Harmony.dll')", "/r:$(Join-Path $run.Scratch 'Mono.Cecil.dll')",
        $generated, (Join-Path $PSScriptRoot 'H3AuthorityTests.cs'),
        (Join-Path $SourceDirectory 'EtgMultiplayerMasteryHiddenFloorRules.cs')) 'compile'
    if ($compile.ExitCode -ne 0) { throw $compile.Text }
    $test = Invoke-OfflineFixtureProcess $run $exe @() 'run'
    Write-Output $test.Text
    if ($NegativeControl -eq 'none') {
        if ($test.ExitCode -ne 0 -or $test.Text -notmatch 'SUMMARY PASS H3 authority') { throw 'Authority regression failed' }
        $result.status = 'PASS'
    } else {
        if ($test.ExitCode -eq 0 -or !$test.Text.Contains($expected)) { throw "Mutation did not detect expected regression: $expected" }
        $result.status = 'DETECTED'
        Write-Output "NEGATIVE_CONTROL_DETECTED $NegativeControl"
    }
} finally {
    $result.runs = @($run.Runs.ToArray())
    $result | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $run.Output 'result.json')
    Remove-OfflineFixtureScratch $run
}
