#requires -Version 7.0
param([string]$SourceRoot = (Split-Path -Parent $PSScriptRoot),
    [ValidateSet('none','host-force','client-knockback')][string]$NegativeControl = 'none')
$ErrorActionPreference = 'Stop'

$rootPath = (Resolve-Path -LiteralPath $SourceRoot).Path
$src = Join-Path $rootPath 'src'
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')

$staticPassed = 0
$staticFailed = 0
function Assert-Static([bool]$cond, [string]$name) {
    if ($cond) { $script:staticPassed++ }
    else { $script:staticFailed++; Write-Host "STATIC_FAIL: $name" }
}

# 1. Static checks on CompatibilityRevision, 0x78 non-explosion, Harmony __state, and reserved opcodes
$protoText = [IO.File]::ReadAllText((Join-Path $src 'EtgMultiplayerProtocol.cs'))
Assert-Static ($protoText -match 'CompatibilityRevision\s*=\s*390\b') 'protocol.compat_revision_390_preserved'

$shotsText = [IO.File]::ReadAllText((Join-Path $src 'EtgMultiplayerPlayerShots.cs'))
$shotsTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($shotsText).GetRoot()
$handleEnds = @($shotsTree.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'HandlePlayerShotEnds'
})
Assert-Static ($handleEnds.Count -eq 1) 'shots.handle_ends_exists'
if ($handleEnds.Count -eq 1) {
    $endsBody = $handleEnds[0].ToString()
    Assert-Static (-not ($endsBody -match 'PlayTeammateShotEndExplosionVfx')) 'shots.0x78_no_blind_explosion_helper'
    Assert-Static (-not ($endsBody -match 'SpawnVFX')) 'shots.0x78_no_spawn_vfx'
    Assert-Static (-not ($endsBody -match 'Exploder\.Explode')) 'shots.0x78_no_exploder_explode'
}

$shadowText = [IO.File]::ReadAllText((Join-Path $src 'EtgMultiplayerShadowPlayer.cs'))
$shadowTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($shadowText).GetRoot()
foreach ($hookName in @('ShadowInputGuidedMovePrefix','ShadowCerebralBoreOnDestroyPrefix','ShadowProjectileOnDestroyExit','ShadowExplosiveModifierExplodePrefix','ShadowProjectileEffectEnter','ShadowProjectileEffectExit')) {
    $m = @($shadowTree.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $hookName
    })
    Assert-Static ($m.Count -eq 1) "harmony.$hookName.exists"
    if ($m.Count -eq 1) {
        $hasState = $m[0].ParameterList.Parameters | Where-Object { $_.Identifier.ValueText -ceq '__state' }
        Assert-Static ($null -eq $hasState -or @($hasState).Count -eq 0) "harmony.$hookName.no_state_param"
    }
}

$compatShadowText = [IO.File]::ReadAllText((Join-Path $src 'EtgMultiplayerCompatShadowGuns.cs'))
Assert-Static ($compatShadowText -match '!\s*ShadowShotRequiresAuthoritativeRelay\s*\(\s*projectile\s*\)') 'route.shadow_draws_uses_authoritative_relay_gate'

# 2. Extract real product members from EtgMultiplayerShadowPlayer.cs and run C# 5 CLR tests
function Get-Members([string]$file, [string[]]$names, [string]$parent = 'EtgMultiplayerPlugin') {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $src $file))).GetRoot()
    $type = @($tree.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $parent })
    foreach ($name in $names) {
        $nodes = @($type.Members | Where-Object { $_.Identifier.ValueText -ceq $name -or ($_.Declaration -and $_.Declaration.Variables.Identifier.ValueText -ccontains $name) })
        if ($nodes.Count -ne 1) { throw "Expected one $parent.$name in $file" }
        $nodes[0].ToString()
    }
}

$members = Get-Members 'EtgMultiplayerShadowPlayer.cs' @(
    'shadowProjectiles','shadowBeams','shadowEntityTransforms','shadowProjectilesCreated','shadowBeamsCreated',
    'shadowEffectFrames','shadowEffectDepth','shadowPeers','ShadowPeerRig',
    'ShadowProjOnDestructionField','shadowSilentNoOpExplosion','shadowDiscardTrailsScratch',
    'shadowDiscardRenderersScratch','shadowDiscardActiveShot','DynamicRelayLatchSeconds',
    'IsShadowProjectile','IsShadowBeam','ForgetShadowProjectile',
    'ShadowProjectileEffectEnter','ShadowProjectileEffectExit',
    'ShadowCerebralBoreOnDestroyPrefix','ShadowProjectileOnDestroyExit',
    'ShadowExplosiveModifierExplodePrefix','ShadowShotRequiresAuthoritativeRelay',
    'ShouldDiscardShadowProjectile','StepSemiAutoHoldTimer','NoteTeammateAuthoritativeShot',
    'MakeSilentNoOpExplosion','DisarmShadowCerebralBore','NeutralizeShadowProjectile',
    'MakeVisualOnlyExplosion'
)

$out = Join-Path ([IO.Path]::GetTempPath()) ('etgm-hotfix-b-1958-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $out
$slice = Join-Path $out 'ProductMembers.cs'
$exe = Join-Path $out 'HotfixB1958Tests.exe'
$fixture = Join-Path $PSScriptRoot 'HotfixB1958Tests.cs'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'

$projection = "using System; using System.Collections.Generic; using System.Reflection; using UnityEngine; using HarmonyLib;`nnamespace EtgMultiplayer {`npublic partial class EtgMultiplayerPlugin {`n$($members -join "`n")`n}`n}"
$combatMember = Get-Members 'EtgMultiplayerCombat.cs' @('ShadowSourcedKnockbackPrefix')
$projection += "`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { $combatMember }}"
if ($NegativeControl -eq 'host-force') {
    $anchor = 'if (discard || plugin == null || !plugin.hosting || plugin.IsClient)'
    if (-not $projection.Contains($anchor)) { throw 'Missing host-force mutation anchor.' }
    $projection = $projection.Replace($anchor, 'if (true)')
}
if ($NegativeControl -eq 'client-knockback') {
    $anchor = 'plugin.hosting && !plugin.IsClient && shadowEffectDepth > 0'
    if (-not $projection.Contains($anchor)) { throw 'Missing client-knockback mutation anchor.' }
    $projection = $projection.Replace($anchor, 'plugin.hosting && shadowEffectDepth > 0')
}
[IO.File]::WriteAllText($slice, $projection)

$clrPassed = 0
$clrFailed = 0
try {
    "MODE=offline-csharp5 CLR+Roslyn; source=$src; output=$out"
    & $compiler /nologo /langversion:5 /codepage:65001 /nowarn:0649,0414,0169 /target:exe "/out:$exe" $slice $fixture
    if ($LASTEXITCODE -ne 0) { throw "HotfixB1958 fixture compile failed (exit=$LASTEXITCODE)" }
    $runOut = & $exe 2>&1
    $runExit = $LASTEXITCODE
    $runOut | ForEach-Object { Write-Host $_ }
    foreach ($line in $runOut) {
        if ($line -match 'HOTFIX_B_1958_CLR passed=(\d+) failed=(\d+)') {
            $clrPassed = [int]$Matches[1]
            $clrFailed = [int]$Matches[2]
        }
    }
    if ($runExit -ne 0 -and $clrFailed -eq 0) { $clrFailed = 1 }
} finally {
    if (Test-Path -LiteralPath $out) { Remove-Item -LiteralPath $out -Recurse -Force -ErrorAction SilentlyContinue }
}

$totalPassed = $staticPassed + $clrPassed
$totalFailed = $staticFailed + $clrFailed
Write-Host "HOTFIX_B_1958_TOTAL static_passed=$staticPassed static_failed=$staticFailed clr_passed=$clrPassed clr_failed=$clrFailed total_passed=$totalPassed total_failed=$totalFailed"
if ($NegativeControl -ne 'none') {
    $expected = if ($NegativeControl -eq 'host-force') { 'FAIL: host-shadow-retains-knockback-only' }
        else { 'FAIL: client-shadow-knockback-result-null' }
    if ($staticFailed -ne 0 -or $clrFailed -ne 1 -or $runOut -notcontains $expected) {
        throw 'Mutation did not reach its intended assertion.'
    }
    Write-Host 'MUTATION_DETECTED'
    exit 0
}
if ($totalFailed -gt 0) { exit 1 }
exit 0
