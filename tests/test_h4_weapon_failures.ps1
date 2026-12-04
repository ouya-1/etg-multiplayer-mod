#requires -Version 7.0
param([switch]$NegativeControls, [string]$OutputDirectory,
    [string]$SourceRoot = (Split-Path -Parent $PSScriptRoot))
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
if (!$OutputDirectory) { $OutputDirectory = Join-Path $project ('build/h4-weapon-failures-' + [guid]::NewGuid().ToString('N')) }
if (Test-Path -LiteralPath $OutputDirectory) { throw 'Output must be fresh.' }
$null = New-Item -ItemType Directory -Path $OutputDirectory
foreach ($assembly in 'Microsoft.CodeAnalysis.dll','Microsoft.CodeAnalysis.CSharp.dll') { Add-Type -Path (Join-Path $PSHOME $assembly) }
function Members([string]$File, [string[]]$Names) {
    $syntax = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($File)).GetRoot()
    foreach ($requested in $Names) {
        $name = $requested.TrimStart('?')
        $found = @($syntax.DescendantNodes() | Where-Object {
            $_.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' -and
            ($_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name)
        })
        if ($found.Count -eq 0 -and $requested.StartsWith('?')) { continue }
        if ($found.Count -ne 1) { throw "Expected one member $name in $File" }
        $found[0].ToString()
    }
}
$names = @('WriteWeaponFooter','BuildWeaponDescriptor','SendWeaponDescriptor','?LogWeaponFailure','?weaponFailureLogAt',
    'WriteQuantised','SameWeaponIdentity','NoRemoteGun','WeaponFooterSize','WeaponFooterOffset','WeaponSecondaryOffset',
    'WeaponSecondaryBlockSize','WeaponMuzzleOverrideOffset','WeaponPhaseOffset','OverrideColorOffset','FlatColorOffset',
    'PhaseIdle','HandOffsetScale','WeaponDescriptorSize','WeaponDescriptorKindGun','DescriptorResendSeconds',
    'localEquipmentRevision','lastBuiltWeaponDescriptor','descriptorResendAt','lastLocalGunId','lastLocalGunCollection',
    'lastLocalSecondaryGunId','lastLocalSecondaryBaseSprite','lastLocalSecondaryCollectionHash','lastLocalSecondaryContentHash',
    'lastLocalSecondaryClipCount','lastLocalSecondaryPresent','localGunSwitches','localSecondarySwitches',
    'gunSwitchedThisSample','secondaryPresenceSamples','ShipAimAngleField')
$body = (Members (Join-Path $SourceRoot 'src/EtgMultiplayerWeapons.cs') $names) -join "`n"
$body += (Members (Join-Path $SourceRoot 'src/EtgMultiplayerMeleeBlank.cs') @('MeleeReloadBlank','MeleeBlankProjectile')) -join "`n"
$fixture = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'WeaponPresentationTests.cs'))).GetRoot()
$types = $fixture.Members | Where-Object { [string]$_.Name -cin @('UnityEngine','HarmonyLib') -or
    $_.Identifier.ValueText -cin @('tk2dSpriteDefinition','tk2dSpriteCollectionData','tk2dBaseSprite','tk2dSprite','GameManager','PlayerController','PlayerSpaceshipController') }
$boundary = Join-Path $OutputDirectory 'NativeBoundary.cs'
[IO.File]::WriteAllText($boundary, "using System; using System.Collections.Generic; using UnityEngine;`n" + (($types | ForEach-Object ToString) -join "`n"))
$mutations = [ordered]@{
    'candidate' = @('', '', '')
    'sample-revision' = @('primarySampled && secondarySampled', 'true', 'failed sample keeps equipment revision and descriptor')
    'primary-isolation' = @('(!primarySampled || gunId != NoRemoteGun)', '(gunId != NoRemoteGun)', 'both guns sampled independently')
    'primary-partial' = @('                gunId = NoRemoteGun;', '                gunId = 20;', 'failed hand is empty and healthy hand survives')
    'secondary-swap-primary-fault' = @('if (!primarySampled && secondaryPresent', 'if (false && !primarySampled && secondaryPresent', 'swapped secondary suppressed during primary fault')
    'secondary-uncommitted-swap' = @("                    && lastBuiltWeaponDescriptor != null`n                    && lastBuiltWeaponDescriptor.Length == WeaponDescriptorSize`n                    && lastBuiltWeaponDescriptor[7] == WeaponDescriptorKindGun`n                    && lastBuiltWeaponDescriptor[57] == 1`n                    && BitConverter.ToUInt16(lastBuiltWeaponDescriptor, 40) == secondaryGunId`n                    && BitConverter.ToUInt16(lastBuiltWeaponDescriptor, 44) == secondaryCollectionHash`n                    && BitConverter.ToUInt16(lastBuiltWeaponDescriptor, 46) == secondaryContentHash`n                    && lastBuiltWeaponDescriptor[56] == secondaryClipCount", '', 'uncommitted swap C suppressed on primary fault')
    'descriptor-backoff' = @('Time.unscaledTime + 0.25f', 'Time.unscaledTime + 2f', 'descriptor failure schedules quarter second retry and logs')
    'descriptor-rollback' = @('localEquipmentRevision = previousRevision;', ';', 'descriptor failure does not commit identity')
    'descriptor-rejection' = @('if (BroadcastWorldPacket(BuildWeaponDescriptor()))', 'if (BroadcastWorldPacket(BuildWeaponDescriptor()) || true)', 'descriptor failure does not commit identity')
    'log-throttle' = @('if (Time.unscaledTime < weaponFailureLogAt) return;', ';', 'sampling logs throttled')
    'reload-session' = @(' || !plugin.sessionStarted', '', 'melee contacts require active client session')
    'blank-session' = @(' && plugin.sessionStarted', '', 'melee contacts require active client session')
}
foreach ($control in $mutations.Keys) {
    if ($control -ne 'candidate' -and !$NegativeControls) { continue }
    $mutation = $mutations[$control]
    $text = $body.Replace("`r`n", "`n")
    if ($control -ne 'candidate') {
        if (!$text.Contains($mutation[0])) { throw "Mutation target missing: $control" }
        $text = $text.Replace($mutation[0], $mutation[1])
    }
    $source = Join-Path $OutputDirectory "$control.cs"
    [IO.File]::WriteAllText($source, "using System; using System.Collections.Generic; using UnityEngine; using HarmonyLib; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { $text } }")
    $executable = Join-Path $OutputDirectory "$control.exe"
    & "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" /nologo /utf8output /langversion:5 /nowarn:0649,0169,0414 "/out:$executable" $source $boundary (Join-Path $project 'src/EtgMultiplayerProjectileWire.cs') (Join-Path $PSScriptRoot 'H4WeaponFailureTests.cs') *> (Join-Path $OutputDirectory "$control-compile.log")
    if ($LASTEXITCODE) { throw "Compilation failed: $control" }
    $lines = & $executable
    $exitCode = $LASTEXITCODE
    $lines | Set-Content -LiteralPath (Join-Path $OutputDirectory "$control-run.log")
    if ($control -eq 'candidate') {
        if ($exitCode -ne 0) { throw ($lines -join "`n") }
        $lines
    } else {
        if ($exitCode -ne 1 -or $lines -cnotcontains ('FAIL ' + $mutation[2])) { throw "Negative control not caught as expected: $control $lines" }
        "NEGATIVE $control caught"
    }
}
exit 0
