#requires -Version 7.0
param(
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [string]$GameDirectory = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon',
    [Parameter(Mandatory)][string]$OutputDirectory,
    [ValidateSet('none', 'shared-source', 'missing-explosion', 'amount-match', 'wrong-component', 'skip-beam', 'ignore-resource',
        'skip-explosive', 'disabled-explosion', 'unmarked-explosion', 'explosion-requires-damage', 'explosion-component', 'explosion-duration',
        'health-ignore-dps', 'health-ignore-fire-vfx', 'health-type-resolution', 'health-copy', 'skip-direct-gun')]
    [string]$NegativeControl = 'none'
)
$ErrorActionPreference = 'Stop'
$sourceRoot = [IO.Path]::GetFullPath($SourceDirectory)
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($output) -ne $tempRoot) { throw 'Output must be a fresh direct TEMP child.' }
if (Test-Path -LiteralPath $output) { throw 'Output already exists.' }
function Assert-OutputPath {
    $cursor = [IO.DirectoryInfo]::new($output)
    while ($null -ne $cursor) {
        if ($cursor.Exists -and ($cursor.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Reparse output ancestor: $($cursor.FullName)"
        }
        $cursor = $cursor.Parent
    }
}
Assert-OutputPath
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
Write-Output "FREEZE_RESOURCES_OUTPUT=$output"
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$resourcePath = Join-Path $output 'FreezeResources.cs'
$helperPath = Join-Path $output 'GunSourceHelpers.cs'
$nativePath = Join-Path $output 'NativeFreezeFields.cs'
$executable = Join-Path $output 'FreezeResourcesTests.exe'
$apiLibrary = Join-Path $output 'FreezeResourcesApi.dll'
$scratch = @($resourcePath, $helperPath, $nativePath, $executable, $apiLibrary)
$result = [ordered]@{
    status = 'INCOMPLETE'; negativeControl = $NegativeControl; apiCompileExit = $null
    compileExit = $null; testExit = $null; cleanup = 'NOT_RUN'; gameExecution = $false
    boundary = 'Production resource resolver and gun/module/name matching; native Freeze/Health/Fire declarations and synthetic pickup/prefab references. Bow charge and three cheese prefab bindings use configured fields; not an asset-bundle load, Unity clone or native effect tick.'
}
try {
    $resource = Get-Content -LiteralPath (Join-Path $sourceRoot 'EtgMultiplayerFreezeResources.cs') -Raw
    $shots = Get-Content -LiteralPath (Join-Path $sourceRoot 'EtgMultiplayerPlayerShots.cs') -Raw
    $helpers = [regex]::Match($shots, '(?s)        private static bool TryGunShotModule\(.*?(?=        private static NetworkProjectile DescribeGunShot\()')
    if (-not $helpers.Success) { throw 'Production gun helper boundaries not found.' }
    $projectiles = Get-Content -LiteralPath (Join-Path $sourceRoot 'EtgMultiplayerProjectiles.cs') -Raw
    $match = [regex]::Match($projectiles, '(?s)        private static bool ProjectileMatches\(.*?(?=        private void RegisterHostProjectile\()')
    if (-not $match.Success) { throw 'Production projectile name matcher missing.' }
    [IO.File]::WriteAllText($helperPath, "using System; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" + $helpers.Value + $match.Value + "`n} }")
    $managed = Join-Path $GameDirectory 'EtG_Data/Managed'
    $references = @('mscorlib.dll', 'System.dll', 'System.Core.dll', 'Assembly-CSharp.dll',
        'Assembly-CSharp-firstpass.dll', 'UnityEngine.dll', 'UnityEngine.CoreModule.dll') |
        ForEach-Object { '-r:' + (Join-Path $managed $_) }
    $apiCompile = @(& $compiler -nologo -noconfig -nostdlib+ -codepage:65001 -langversion:5 -target:library "-out:$apiLibrary" `
        (Join-Path $sourceRoot 'EtgMultiplayerFreezeResources.cs') $helperPath $references 2>&1)
    $result.apiCompileExit = $LASTEXITCODE
    $apiCompile | Set-Content -LiteralPath (Join-Path $output 'api-compile.log') -Encoding utf8
    if ($result.apiCompileExit -ne 0) { throw 'Focused native API compilation failed; see api-compile.log.' }
    $decompiled = Join-Path $GameDirectory 'multiplayer_mod/decompiled'
    $baseEffect = Get-Content -LiteralPath (Join-Path $decompiled 'GameActorEffect.cs') -Raw
    $freezeEffect = Get-Content -LiteralPath (Join-Path $decompiled 'GameActorFreezeEffect.cs') -Raw
    $healthEffect = Get-Content -LiteralPath (Join-Path $decompiled 'GameActorHealthEffect.cs') -Raw
    $fireEffect = Get-Content -LiteralPath (Join-Path $decompiled 'GameActorFireEffect.cs') -Raw
    $baseFields = [regex]::Match($baseEffect, '(?s)public abstract class GameActorEffect\s*\{.*?(?=\s*public virtual bool ResistanceAffectsDuration)')
    $freezeFields = [regex]::Match($freezeEffect, '(?s)public class GameActorFreezeEffect\s*:\s*GameActorEffect\s*\{.*?(?=\s*public bool ShouldVanishOnDeath)')
    $healthFields = [regex]::Match($healthEffect, '(?s)public class GameActorHealthEffect\s*:\s*GameActorEffect\s*\{.*?(?=\s*public override void EffectTick)')
    $fireFields = [regex]::Match($fireEffect, '(?s)public class GameActorFireEffect\s*:\s*GameActorHealthEffect\s*\{.*?(?=\s*public override bool ResistanceAffectsDuration)')
    if (-not $baseFields.Success -or -not $freezeFields.Success -or -not $healthFields.Success -or -not $fireFields.Success) {
        throw 'Native effect field boundaries not found.'
    }
    $native = "using System;`nusing System.Collections.Generic;`nusing UnityEngine;`n" + $baseFields.Value + "`n}`n" +
        $freezeFields.Value + "`n}`n" + $healthFields.Value + "`n}`n" + $fireFields.Value + "`n}`n"
    $native = [regex]::Replace($native, '(?m)^\s*\[(ShowInInspectorIf|ColorUsage|NonSerialized)[^\r\n]*\]\s*$', '')
    [IO.File]::WriteAllText($nativePath, $native)
    $target = ''; $replacement = ''; $expected = ''
    switch ($NegativeControl) {
        'skip-direct-gun' {
            $target = 'if (gun.PickupObjectId == 200 && projectileKind == 2 && projectile.AppliesCharm)'
            $replacement = 'if (false)'
            $expected = 'FAIL gun 200 cloned full-charge charm resolves authored charge variant 1'
        }
        'shared-source' {
            $target = 'return CopyFreezeEffect((GameActorFreezeEffect)entry.effect, freezeAmount);'
            $replacement = '((GameActorFreezeEffect)entry.effect).FreezeAmount = freezeAmount; return (GameActorFreezeEffect)entry.effect;'
            $expected = 'FAIL shared source amount preserved'
        }
        'missing-explosion' {
            $target = 'vfxExplosion = source.vfxExplosion'
            $replacement = 'vfxExplosion = null'
            $expected = 'FAIL explosion resource retained'
        }
        'amount-match' {
            $target = 'return SameEffectConfiguration(left, right)'
            $replacement = 'return left.FreezeAmount == right.FreezeAmount && SameEffectConfiguration(left, right)'
            $expected = 'FAIL clone amount ignored with ordered shared resources'
        }
        'wrong-component' {
            $target = 'component = (byte)component'
            $replacement = 'component = 0'
            $expected = 'FAIL charged synergy component address'
        }
        'skip-beam' {
            $target = 'if (synergy.AddsFreezeEffect)'
            $replacement = 'if (false)'
            $expected = 'FAIL alternate beam component described'
        }
        'ignore-resource' {
            $target = '&& left.vfxExplosion == right.vfxExplosion'
            $replacement = ''
            $expected = 'FAIL static mismatch 27 rejected'
        }
        'skip-explosive' {
            $target = 'if (explosive.doExplosion && explosive.explosionData != null && explosive.explosionData.isFreezeExplosion)'
            $replacement = 'if (false)'
            $expected = 'FAIL glacier explosion described'
        }
        'disabled-explosion' {
            $target = 'explosive.doExplosion && explosive.explosionData != null'
            $replacement = 'explosive.explosionData != null'
            $expected = 'FAIL disabled explosion is not a producer'
        }
        'unmarked-explosion' {
            $target = ' && explosive.explosionData.isFreezeExplosion'
            $replacement = ''
            $expected = 'FAIL unmarked explosion field is not a producer'
        }
        'explosion-requires-damage' {
            $target = ' && explosive.explosionData.isFreezeExplosion'
            $replacement = ' && explosive.explosionData.doDamage && explosive.explosionData.isFreezeExplosion'
            $expected = 'FAIL lawgiver pure freeze final volley described'
        }
        'explosion-component' {
            $target = 'index, explosive.explosionData.freezeEffect);'
            $replacement = '0, explosive.explosionData.freezeEffect);'
            $expected = 'FAIL charged explosive component address'
        }
        'explosion-duration' {
            $target = ' && left.duration == right.duration'
            $replacement = ''
            $expected = 'FAIL lawgiver clone keeps duration 12 source'
        }
        'health-ignore-dps' {
            $target = '|| left.DamagePerSecondToEnemies != right.DamagePerSecondToEnemies'
            $replacement = '|| false'
            $expected = 'FAIL fire base mismatch 15 rejected'
        }
        'health-ignore-fire-vfx' {
            $target = 'return SameFreezeCrystals(leftFire.FlameVfx, rightFire.FlameVfx)'
            $replacement = 'return true'
            $expected = 'FAIL fire static mismatch 0 rejected'
        }
        'health-type-resolution' {
            $target = 'Type effectType = fire ? typeof(GameActorFireEffect) : typeof(GameActorHealthEffect);'
            $replacement = 'Type effectType = typeof(GameActorHealthEffect);'
            $expected = 'FAIL same address fire skips health entry'
        }
        'health-copy' {
            $target = 'return (GameActorHealthEffect)entry.effect;'
            $replacement = 'return RuntimeHealthClone((GameActorHealthEffect)entry.effect);'
            $expected = 'FAIL fire resolve preserves shared runtime timers'
        }
    }
    if ($target) {
        if ([regex]::Matches($resource, [regex]::Escape($target)).Count -ne 1) { throw 'Mutation anchor missing or ambiguous.' }
        $resource = $resource.Replace($target, $replacement)
    }
    [IO.File]::WriteAllText($resourcePath, $resource)
    $compile = @(& $compiler -nologo -noconfig -r:System.dll -r:System.Core.dll -codepage:65001 -langversion:5 -target:exe `
        "-out:$executable" $resourcePath $helperPath $nativePath (Join-Path $PSScriptRoot 'FreezeResourcesTests.cs') 2>&1)
    $result.compileExit = $LASTEXITCODE
    $compile | Set-Content -LiteralPath (Join-Path $output 'compile.log') -Encoding utf8
    if ($result.compileExit -ne 0) { throw 'Resource fixture compilation failed; see compile.log.' }
    $testOutput = @(& $executable 2>&1)
    $result.testExit = $LASTEXITCODE
    $testOutput | Set-Content -LiteralPath (Join-Path $output 'test.log') -Encoding utf8
    $testOutput | Write-Output
    $summary = @($testOutput | Where-Object { $_ -match '^FREEZE-RESOURCES checks=(\d+) failures=(\d+)$' })
    if ($summary.Count -ne 1) { throw 'Missing completed fixture summary.' }
    $null = $summary[0] -match 'checks=(\d+) failures=(\d+)'
    $result.checks = [int]$Matches[1]; $result.failures = [int]$Matches[2]
    if ($NegativeControl -eq 'none') {
        if ($result.testExit -ne 0) { throw 'Resource fixture failed; see test.log.' }
        $result.status = 'PASS_OFFLINE_ONLY'
    }
    else {
        if ($result.testExit -eq 0 -or -not ($testOutput -contains $expected)) { throw 'Negative control escaped its intended assertion.' }
        $result.status = 'NEGATIVE_CONTROL_REFUTED'
    }
}
catch { $result.status = 'FAILED'; $result.failure = $_.Exception.Message; throw }
finally {
    try {
        Assert-OutputPath
        if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'Output owner changed.' }
        $consumers = @(Get-CimInstance Win32_Process | Where-Object {
            $_.ProcessId -ne $PID -and (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)) -or
                ($_.CommandLine -and $_.CommandLine.Contains($output)))
        })
        if ($consumers.Count) { throw 'Output has active consumers.' }
        foreach ($path in $scratch) {
            if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ne $output) { throw 'Scratch outside output.' }
            if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force }
        }
        $result.cleanup = 'SCRATCH_REMOVED_LOGS_RETAINED'
    }
    catch { $result.cleanup = 'BLOCKED: ' + $_.Exception.Message }
    $result | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8
}
