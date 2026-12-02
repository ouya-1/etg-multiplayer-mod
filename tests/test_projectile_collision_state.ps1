#requires -Version 7.0
param(
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [string]$BaselineRevision = '7ae20706',
    [string]$OutputDirectory,
    [string]$GameDirectory = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon'
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
$project = Split-Path -Parent $PSScriptRoot
$run = New-OfflineFixture $OutputDirectory 'etgm-projectile-collision-state-'
$core = Join-Path $GameDirectory 'BepInEx/core'
$source = (Resolve-Path -LiteralPath $SourceDirectory).Path
$result = [ordered]@{ source = $source; baseline = $BaselineRevision; nativeUnityExecution = $false;
    boundary = 'Production collision registrations, scopes, effect capture, transmog IL and packet builders execute under Harmony; collision, enemy lookup/resource catalog and transport are CLR boundaries.';
    runs = $run.Runs; cases = [ordered]@{}; cleanup = 'pending' }
$members = @{
    'EtgMultiplayerDevolver.cs' = @('EnemyHitDevolver','devolverScope','DevolverHit','DevolverScope','BeginDevolverScope',
        '?DevolverCollisionHooks','?DevolverProjectilePrefix','DevolverScopeFinalizer','HoldDevolverHit','DevolverTranspiler','DevolverTransmogrify')
    'EtgMultiplayerFreezeHits.cs' = @('EnemyHitFreeze','DirectGunStatus','FreezeHitAction','FreezeHitDamagePrefix',
        'FreezeHitEffectPrefix','CaptureProjectileEffect','BuildFreezeHitPacket')
    'EtgMultiplayerFreezeResources.cs' = @('FreezeEffectSource')
    'EtgMultiplayerVitals.cs' = @('ProjectileContactObservation','?VitalsCollisionHooks','?PlayerProjectileContactPrefix','?PlayerProjectileContactPostfix')
    'EtgMultiplayerMasteryHiddenFloor.cs' = @('ClientBulletContactState','BreakableShieldOwnerField','ClientShootableProjectileHitTrapAction',
        '?OrbitalCollisionHooks','?ClientOrbitalShieldOrShootableContactPrefix','?ClientOrbitalShieldOrShootableContactPostfix')
}
$registration = [ordered]@{
    'Devolver' = @('InstallDevolverHooks','DevolverProjectilePrefix','')
    'Vitals' = @('InstallVitalsHooks','PlayerProjectileContactPrefix','')
    'MasteryHiddenFloor' = @('InstallMasteryAndHiddenFloorHooks','ClientOrbitalShieldOrShootableContactPrefix','projRigidbodyCollision')
    'FreezeHits' = @('InstallFreezeHitHooks','FreezeHitEffectPrefix','')
}
function Projection([string]$Root, [string]$Label) {
    $path = Join-Path $run.Scratch "$Label.cs"
    & (Join-Path $project 'tools/extract_product_members.ps1') -Source $Root -Out $path -Members $members `
        -Usings @('HarmonyLib','System.Reflection','System.Reflection.Emit')
    $body = foreach ($file in $registration.Keys) {
        $entry = $registration[$file]
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $Root "EtgMultiplayer$file.cs")))
        $installer = @($tree.GetRoot().DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $entry[0]
        })
        if ($installer.Count -ne 1) { throw "Missing unique installer: $file" }
        if ($entry[2]) {
            $declaration = @($installer[0].Body.Statements | Where-Object {
                $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.LocalDeclarationStatementSyntax] -and
                $_.Declaration.Variables.Identifier.ValueText -ccontains $entry[2]
            })
            if ($declaration.Count -ne 1) { throw "Missing collision target alias: $file" }
            $declaration[0].ToFullString()
        }
        $patch = @($installer[0].DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax] -and
            $_.ToString().StartsWith('harmony.Patch(') -and $_.ToString().Contains('"' + $entry[1] + '"')
        })
        if ($patch.Count -ne 1) { throw "Missing exact patch: $file" }
        $patch[0].ToFullString()
    }
    [IO.File]::AppendAllText($path, ('namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { private void InstallProjectedCollision(HarmonyLib.Harmony harmony) { var hooks = typeof(EtgMultiplayerPlugin);' +
        ($body -join "`n") + "`n} } }`n"))
    return $path
}
try {
    Add-Type -LiteralPath (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
    Add-Type -LiteralPath (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
    $mod = [IO.File]::ReadAllText((Join-Path $source 'EtgMultiplayerMod.cs'))
    $combatOrder = $mod.IndexOf('InstallCombatHooks(h)',[StringComparison]::Ordinal)
    $vitalsOrder = $mod.IndexOf('InstallVitalsHooks(h)',[StringComparison]::Ordinal)
    $masteryOrder = $mod.IndexOf('InstallMasteryAndHiddenFloorHooks(h)',[StringComparison]::Ordinal)
    if ($combatOrder -lt 0 -or $vitalsOrder -le $combatOrder -or $masteryOrder -le $vitalsOrder -or
        !([IO.File]::ReadAllText((Join-Path $source 'EtgMultiplayerCombat.cs')).Contains('InstallDevolverHooks(harmony);'))) {
        throw 'Production registration order changed.'
    }
    $candidate = Projection $source 'candidate'
    $baselineRoot = Join-Path $run.Scratch 'baseline'
    $null = New-Item -ItemType Directory -Path $baselineRoot
    foreach ($file in $members.Keys) {
        $lines = & git -C $project show "${BaselineRevision}:src/$file"
        if ($LASTEXITCODE -ne 0) { throw "Baseline missing $file" }
        [IO.File]::WriteAllLines((Join-Path $baselineRoot $file), [string[]]$lines)
    }
    $cases = [ordered]@{ candidate = $candidate; baseline = (Projection $baselineRoot 'baseline-projected') }
    $candidateText = [IO.File]::ReadAllText($candidate)
    $dropFinalizer = ',\s*finalizer: new HarmonyMethod\(typeof\(VitalsCollisionHooks\), "Finalizer"\)'
    if ([regex]::Matches($candidateText, $dropFinalizer).Count -ne 1) { throw 'Vitals finalizer mutation not unique.' }
    $cases['no-vitals-finalizer'] = Join-Path $run.Scratch 'no-vitals-finalizer.cs'
    [IO.File]::WriteAllText($cases['no-vitals-finalizer'], ($candidateText -replace $dropFinalizer, ''))
    $references = @('0Harmony.dll','MonoMod.RuntimeDetour.dll','MonoMod.Utils.dll','Mono.Cecil.dll') |
        ForEach-Object { '/r:' + (Join-Path $core $_) }
    foreach ($label in $cases.Keys) {
        $exe = Join-Path $run.Scratch "$label.exe"
        $compile = Invoke-OfflineFixtureProcess $run "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" `
            (@('/nologo','/noconfig','/langversion:5','/target:exe','/r:System.dll','/r:System.Core.dll',"/out:$exe",
                $cases[$label], (Join-Path $PSScriptRoot 'ProjectileCollisionStateTests.cs'),
                (Join-Path $source 'EtgMultiplayerProjectileWire.cs'), (Join-Path $source 'EtgMultiplayerMasteryHiddenFloorRules.cs')) + $references) "$label-compile"
        if ($compile.ExitCode -ne 0) { throw $compile.Text }
        $test = Invoke-OfflineFixtureProcess $run $exe @($core) $label
        $summary = [regex]::Match($test.Text, '(?m)^COLLISION_STATE checks=(\d+) failures=(\d+)')
        $signal = switch ($label) {
            'candidate' { $test.ExitCode -eq 0 }
            'baseline' { $test.ExitCode -eq 1 -and $test.Text.Contains('PASS combined Harmony installation') -and
                $test.Text.Contains('FAIL three unique declaring types') -and
                $test.Text.Contains('FAIL wire contains damage then freeze and selected transmog') -and
                $test.Text.Contains('FAIL thrown collision restores vitals id') }
            'no-vitals-finalizer' { $test.ExitCode -eq 1 -and $summary.Groups[2].Value -ceq '2' -and
                $test.Text.Contains('FAIL vitals clears after successful collision') -and
                $test.Text.Contains('FAIL thrown collision restores vitals id') }
        }
        if (!$summary.Success -or !$signal) { throw "Unexpected $label result: $($test.Text)" }
        $result.cases[$label] = @{ checks = [int]$summary.Groups[1].Value; failures = [int]$summary.Groups[2].Value }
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
