#requires -Version 7.0
param([string]$SourceRoot = (Split-Path -Parent $PSScriptRoot), [switch]$NegativeControls)
$ErrorActionPreference = 'Stop'
$src = Join-Path (Resolve-Path -LiteralPath $SourceRoot).Path 'src'
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')

function Get-Members([string]$file, [string[]]$names, [string]$parent = 'EtgMultiplayerPlugin') {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $src $file))).GetRoot()
    $type = @($tree.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $parent })
    foreach ($name in $names) {
        $nodes = @($type.Members | Where-Object { $_.Identifier.ValueText -ceq $name -or ($_.Declaration -and $_.Declaration.Variables.Identifier.ValueText -ccontains $name) })
        if ($nodes.Count -ne 1) { throw "Expected one $parent.$name in $file" }
        $nodes[0].ToString()
    }
}

$members = @(
    Get-Members 'EtgMultiplayerShadowPlayer.cs' @(
        'ShadowPlayerGunsEnabled',
        'ShadowPlayerActorName',
        'shadowPlayerSet',
        'shadowProjectiles',
        'shadowBeams',
        'shadowEffectFrames',
        'creatingShadowPlayer',
        'shadowActionDepth',
        'shadowEffectDepth',
        'ShadowBodyPositionField',
        'ShadowStatValuesField',
        'ShadowPeerRig',
        'shadowPeers',
        'IsShadowPlayer',
        'ShadowPlayerSuppressesDamage',
        'ShadowPlayerStartPrefix',
        'ShadowPlayerOnDestroyPrefix',
        'CopyBaseStatsToShadow',
        'ShadowPlayerRecalculateStatsPrefix',
        'CreateShadowPeerRig',
        'SyncShadowBodyPosition',
        'TickShadowPlayer',
        'DestroyShadowPeer'
    )
)

$compatCharPath = Join-Path $src 'EtgMultiplayerCompatShadowCharacter.cs'
$hasCompatChar = Test-Path -LiteralPath $compatCharPath -PathType Leaf
$compatCharSource = if ($hasCompatChar) { [IO.File]::ReadAllText($compatCharPath) } else { '' }
$fixture = Join-Path $PSScriptRoot 'CompatShadowCharacterTests.cs'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$projection = "using System; using System.Collections.Generic; using System.Reflection; using UnityEngine; using HarmonyLib; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n$($members -join "`n")`n} }"

$out = Join-Path ([IO.Path]::GetTempPath()) ('etgm-shadow-char-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $out
"MODE=offline-csharp5 CLR; source=$src; hasCompatChar=$hasCompatChar; output=$out"
$owner = (Get-Acl -LiteralPath $out).Owner
$slice = Join-Path $out 'Members.cs'
$policy = Join-Path $out 'CompatShadowCharacter.cs'
$exe = Join-Path $out 'Fixture.exe'

function Build-Fixture([string]$body, [string]$rules, [bool]$withCompat) {
    [IO.File]::WriteAllText($slice, $body)
    $argsList = @('/nologo', '/langversion:5', '/codepage:65001', '/nowarn:0649', '/target:exe', "/out:$exe")
    if ($withCompat) {
        [IO.File]::WriteAllText($policy, $rules)
        $argsList += @('/define:HAS_COMPAT_SHADOW_CHAR', $policy)
    }
    $argsList += @($slice, $fixture)
    & $compiler @argsList
    if ($LASTEXITCODE) { throw 'Fixture compile failed; not a behavioral negative control.' }
}

try {
    Build-Fixture $projection $compatCharSource $hasCompatChar
    & $exe 'all'
    $runExit = $LASTEXITCODE
    if ($runExit -ne 0) {
        if (-not $hasCompatChar) {
            "BASELINE-EXPECTED-FAIL exit=$runExit"
        }
        exit $runExit
    }
    if ($NegativeControls) {
        if (-not $hasCompatChar) { throw 'NegativeControls requires candidate with EtgMultiplayerCompatShadowCharacter.cs' }
        foreach ($control in @(
            @('Members', 'if (!ShadowPlayerGunsEnabled || GhostWantsShip() || p == null || ghost == null)', 'if (!ShadowPlayerGunsEnabled || GhostWantsShip() || p == null || ghost == null || p.charIdentity > 10)', 'custom-unregistered-falls-back-to-vanilla-shell'),
            @('Members', 'rig.charIdentity = p.charIdentity;', 'rig.charIdentity = (byte)PlayableCharacters.Pilot;', 'custom-unregistered-tick-no-thrash'),
            @('Members', 'pc.enabled = false;', 'pc.enabled = true;', 'shadow-neutralization-fallback-custom'),
            @('Policy', 'if (CompatApi.TryGetShadowCharacterPrefab(characterIdentity, out registered))', 'if (CompatApi.TryGetShadowCharacterPrefab(characterIdentity, out registered) && false)', 'custom-registered-uses-custom-prefab')
        )) {
            $original = if ($control[0] -eq 'Policy') { $compatCharSource } else { $projection }
            $broken = $original.Replace($control[1], $control[2])
            if ($broken -ceq $original) { throw "Control no longer applies: $($control[3])" }
            if ($control[0] -eq 'Policy') { Build-Fixture $projection $broken $true } else { Build-Fixture $broken $compatCharSource $true }
            $observed = @(& $exe 'all')
            $code = $LASTEXITCODE
            $hit = @($observed | Where-Object { $_ -like ("FAIL " + $control[3] + "*") })
            if ($code -ne 1 -or $hit.Count -eq 0) {
                $observed | Out-String | Write-Output
                throw "Expected business failure '$($control[3])' (exit=$code)"
            }
            "CONTROL caught: $($control[3])"
        }
    }
    exit 0
} finally {
    $dir = Get-Item -LiteralPath $out
    for ($p = $dir; $null -ne $p; $p = $p.Parent) {
        if ($p.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse output ancestor; retaining run.' }
    }
    if ((Get-Acl -LiteralPath $out).Owner -cne $owner -or @(Get-Process | Where-Object { $_.Path -and $_.Path.StartsWith($out + '\', [StringComparison]::OrdinalIgnoreCase) }).Count) {
        throw 'Output owner or running consumer changed; retaining run.'
    }
    foreach ($path in $slice, $policy, $exe) {
        if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path }
    }
    [IO.Directory]::Delete($out)
}
