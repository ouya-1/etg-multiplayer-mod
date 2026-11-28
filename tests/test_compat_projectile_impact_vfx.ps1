#requires -Version 7.0
param(
    [string]$SourceRoot = (Split-Path -Parent $PSScriptRoot)
)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }

$root = (Resolve-Path -LiteralPath $SourceRoot).Path
$src = Join-Path $root 'src'
$out = Join-Path ([IO.Path]::GetTempPath()) ('etgm-pr18-proj-vfx-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $out
"MODE=offline-csharp5 CLR+Roslyn; source=$src; output=$out"

Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')

$staticPassed = 0
$staticFailed = 0
function Assert-Static([bool]$cond, [string]$name) {
    if ($cond) {
        $script:staticPassed++
    } else {
        $script:staticFailed++
        Write-Host "STATIC_FAIL: $name"
    }
}

$vfxFile = Join-Path $src 'EtgMultiplayerCompatProjectileImpactVfx.cs'
$hasVfxFile = Test-Path -LiteralPath $vfxFile
Assert-Static $hasVfxFile 'pr18.file_exists'

# 1. CompatibilityRevision must remain 384
$protoText = [IO.File]::ReadAllText((Join-Path $src 'EtgMultiplayerProtocol.cs'))
Assert-Static ($protoText -match 'CompatibilityRevision\s*=\s*384\b') 'boundary.compat_revision_unchanged_384'

# 2. Check thin wiring in existing files
$policyText = [IO.File]::ReadAllText((Join-Path $src 'EtgMultiplayerTransportPolicy.cs'))
$worldText = [IO.File]::ReadAllText((Join-Path $src 'EtgMultiplayerWorld.cs'))
$modText = [IO.File]::ReadAllText((Join-Path $src 'EtgMultiplayerMod.cs'))
$sessionText = [IO.File]::ReadAllText((Join-Path $src 'EtgMultiplayerSession.cs'))

Assert-Static ($policyText -match 'Row\(0x3C,.*MsgCompatProjectileImpactVfx') 'wiring.transport_policy_0x3C'
Assert-Static ($worldText -match 'MsgCompatProjectileImpactVfx') 'wiring.world_payload_and_uplink'
Assert-Static ($modText -match 'InstallCompatProjectileImpactVfxHooks') 'wiring.mod_install_hooks'
Assert-Static ($modText -match 'ReceiveCompatProjectileImpactVfx') 'wiring.mod_client_receive'
Assert-Static ($modText -match 'CompatProjectileImpactVfxWire\.Valid') 'wiring.mod_complete_packet'
Assert-Static ($sessionText -match 'ClearCompatProjectileImpactVfx') 'wiring.session_clear'

# 3. HarmonyX __state consistency & PR18 red-line checks via Roslyn AST
if ($hasVfxFile) {
    $vfxText = [IO.File]::ReadAllText($vfxFile)
    $vfxTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($vfxText).GetRoot()

    # PR18 must not declare ANY __state parameter on any Harmony hook method
    $vfxMethods = @($vfxTree.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] })
    $stateParams = @()
    foreach ($m in $vfxMethods) {
        foreach ($p in $m.ParameterList.Parameters) {
            if ($p.Identifier.ValueText -ceq '__state') {
                $stateParams += "$($m.Identifier.ValueText):$($p.Type.ToString())"
            }
        }
    }
    Assert-Static ($stateParams.Count -eq 0) ('harmony.pr18_zero_state_params (found=' + ($stateParams -join ',') + ')')

    # PR18 must not invoke Exploder.Explode, ApplyDamage, ForceDestruction, or DieInAir (checked via Roslyn AST)
    $invocations = @($vfxTree.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] } | ForEach-Object { $_.Expression.ToString() })
    Assert-Static (-not ($invocations -match 'Exploder\.Explode')) 'boundary.no_exploder_explode'
    Assert-Static (-not ($invocations -match '\bApplyDamage$')) 'boundary.no_apply_damage'
    Assert-Static (-not ($invocations -match '\bForceDestruction$')) 'boundary.no_force_destruction'
    Assert-Static (-not ($invocations -match '\bDieInAir$')) 'boundary.no_die_in_air_call'
    $numKind = [int][Microsoft.CodeAnalysis.CSharp.SyntaxKind]::NumericLiteralToken
    $literals = @($vfxTree.DescendantTokens() | Where-Object { $_.RawKind -eq $numKind } | ForEach-Object { $_.Text })
    Assert-Static (-not ($literals -match '^0[xX]3[89Aa]$')) 'boundary.no_reserved_0x38_0x3A'

    # Verify existing Projectile.DieInAir __state signatures remain intact (only uint in MasteryHiddenFloor)
    $masteryText = [IO.File]::ReadAllText((Join-Path $src 'EtgMultiplayerMasteryHiddenFloor.cs'))
    Assert-Static ($masteryText -match 'ClientScopedBulletDieInAirPrefix\(Projectile __instance, ref uint __state\)') 'harmony.existing_dieinair_uint_state_preserved'
    Assert-Static ($masteryText -match 'ClientScopedBulletDieInAirPostfix\(Projectile __instance, bool killedEarly, uint __state\)') 'harmony.existing_dieinair_postfix_uint_state_preserved'

    # Verify ShadowPlayer Projectile.OnRigidbodyCollision / DieInAir hooks still have zero __state
    $shadowText = [IO.File]::ReadAllText((Join-Path $src 'EtgMultiplayerShadowPlayer.cs'))
    Assert-Static ($shadowText -match 'ShadowProjectileEffectEnter\(Projectile __instance\)') 'harmony.existing_shadow_enter_preserved'
    Assert-Static ($shadowText -match 'ShadowProjectileEffectExit\(Projectile __instance\)') 'harmony.existing_shadow_exit_preserved'
} else {
    Assert-Static $false 'harmony.pr18_zero_state_params_missing_file'
    Assert-Static $false 'boundary.no_exploder_explode_missing_file'
}

# 4. Compile and run offline C# 5 CLR test fixture against real product file
$clrPassed = 0
$clrFailed = 0
if ($hasVfxFile) {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $exe = Join-Path $out 'CompatProjectileImpactVfxTests.exe'
    $fixture = Join-Path $PSScriptRoot 'CompatProjectileImpactVfxTests.cs'
    $cscOut = & $compiler /nologo /langversion:5 /codepage:65001 /warnaserror /target:exe "/out:$exe" $vfxFile $fixture 2>&1
    if ($LASTEXITCODE -ne 0) {
        Write-Host "CSC_FAIL:"
        $cscOut | ForEach-Object { Write-Host $_ }
        $clrFailed = 1
    } else {
        $runOut = & $exe 2>&1
        $runExit = $LASTEXITCODE
        $runOut | ForEach-Object { Write-Host $_ }
        foreach ($line in $runOut) {
            if ($line -match 'CLR_TESTS_SUMMARY passed=(\d+) failed=(\d+)') {
                $clrPassed = [int]$Matches[1]
                $clrFailed = [int]$Matches[2]
            }
        }
        if ($runExit -ne 0 -and $clrFailed -eq 0) { $clrFailed = 1 }
    }
} else {
    Write-Host 'CLR_SKIP: EtgMultiplayerCompatProjectileImpactVfx.cs absent on source root (expected on baseline f74ec9da)'
    $clrFailed = 1
}

$totalPassed = $staticPassed + $clrPassed
$totalFailed = $staticFailed + $clrFailed
Write-Host "PR18_TOTAL static_passed=$staticPassed static_failed=$staticFailed clr_passed=$clrPassed clr_failed=$clrFailed total_passed=$totalPassed total_failed=$totalFailed"
if ($totalFailed -gt 0) { exit 1 }
exit 0
