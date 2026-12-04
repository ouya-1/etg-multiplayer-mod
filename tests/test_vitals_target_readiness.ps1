#requires -Version 7
param(
    [string]$GameRoot,
    [string]$PublicizedAssemblyCSharp = 'C:\workbase\挺进地牢mod开发社区推荐工具\publicized-dll\Assembly-CSharp.dll',
    [string]$OutputDirectory,
    [string]$SourceRevision,
    [switch]$Mutations
)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
if (!$GameRoot) {
    $parentGame = Split-Path -Parent $project
    if (Test-Path -LiteralPath (Join-Path $parentGame 'BepInEx/core/Mono.Cecil.dll')) { $GameRoot = $parentGame }
    else { $GameRoot = 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon' }
}
$game = (Resolve-Path -LiteralPath $GameRoot).Path
$native = Join-Path $game 'multiplayer_mod/decompiled'
$out = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory) } else {
    Join-Path $project ('build/vitals-target-' + [guid]::NewGuid().ToString('N'))
}
$null = New-Item -ItemType Directory -Path $out
Write-Output "VITALS_TARGET_OUTPUT $out"
Add-Type -Path (Join-Path $game 'BepInEx/core/Mono.Cecil.dll')
$publicized = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($PublicizedAssemblyCSharp)
$raw = [Mono.Cecil.AssemblyDefinition]::ReadAssembly((Join-Path $game 'EtG_Data/Managed/Assembly-CSharp.dll'))
try {
    $bodyType = $publicized.MainModule.Types | Where-Object Name -eq SpeculativeRigidbody
    $initialized = @($bodyType.Fields | Where-Object Name -eq m_initialized)
    if ($initialized.Count -ne 1 -or !$initialized[0].IsPublic -or $initialized[0].FieldType.FullName -ne 'System.Boolean') {
        throw 'Publicized m_initialized is not a public bool'
    }
    $actorType = $raw.MainModule.Types | Where-Object Name -eq AIActor
    $los = $actorType.Methods | Where-Object Name -eq HasLineOfSightToRigidbody
    $operands = @($los.Body.Instructions | ForEach-Object { [string]$_.Operand })
    foreach ($contract in @('UnityEngine.Vector2 SpeculativeRigidbody::GetUnitCenter(ColliderType)',
        'UnityEngine.Vector2 SpeculativeRigidbody::get_UnitCenter()', 'UnityEngine.GameObject AIActor::LosPoint')) {
        if ($operands -cnotcontains $contract) { throw "Raw native LOS contract missing: $contract" }
    }
    $operands | Set-Content -LiteralPath (Join-Path $out 'native-los-operands.txt') -Encoding utf8
    "publicized=$PublicizedAssemblyCSharp`nm_initialized=public System.Boolean`nraw=EtG_Data/Managed/Assembly-CSharp.dll" |
        Set-Content -LiteralPath (Join-Path $out 'native-contract.txt') -Encoding utf8
} finally { $publicized.Dispose(); $raw.Dispose() }
Add-Type -Path (Join-Path $PSHOME Microsoft.CodeAnalysis.dll)
Add-Type -Path (Join-Path $PSHOME Microsoft.CodeAnalysis.CSharp.dll)
function Methods([string]$text, [string[]]$names) {
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
    foreach ($name in $names) {
        $nodes = @($root.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name
        })
        if ($nodes.Count -ne 1) { throw "Expected one method: $name" }
        $nodes[0].ToString()
    }
}
$targets = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerTargets.cs'))
if ($SourceRevision) {
    $targets = (& git -C $project show "${SourceRevision}:src/EtgMultiplayerTargets.cs") -join "`n"
    if ($LASTEXITCODE) { throw 'Cannot read target baseline' }
}
$members = Methods $targets @('IsRemoteTargetEligible','IsRemoteEnemyTargetInRoom',
    'NativeTargetHasObjectPermanence','SelectNetworkEnemyTarget','UpdateNetworkEnemyTarget','LogTargetDrop',
    'RemoveRemoteTarget','ClearRemoteTargets')
$nativeLos = Methods ([IO.File]::ReadAllText((Join-Path $native AIActor.cs))) @('HasLineOfSightToRigidbody')
$nativeLos = $nativeLos.Replace('out var result', 'out result').Replace('float dist =', 'RaycastResult result; float dist =')
$nativeLos = $nativeLos.Replace('collideWithTiles: ', '').Replace('collideWithRigidbodies: ', '').Replace('collideWithTriggers: ', '')
$bodyMethods = Methods ([IO.File]::ReadAllText((Join-Path $native SpeculativeRigidbody.cs))) @('GetPixelCollider','GetUnitCenter')
$product = 'using System; using System.Collections.Generic; using UnityEngine; using Dungeonator; ' +
    'public partial class AIActor {' + $nativeLos + '} public partial class SpeculativeRigidbody {' + ($bodyMethods -join "`n") +
    '} namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + ($members -join "`n") + '}}'
$variants = @(@{ name = 'candidate'; old = ''; replacement = ''; failure = '' })
if ($Mutations) {
    $variants += @(
        @{ name='actor-disabled'; old='!actor.enabled || '; replacement=''; failure='actor-disabled skips LOS' },
        @{ name='actor-inactive'; old='!actor.gameObject.activeInHierarchy'; replacement='false'; failure='actor-inactive skips LOS' },
        @{ name='ai-disabled'; old='(actor.behaviorSpeculator != null && !actor.behaviorSpeculator.enabled)'; replacement='false'; failure='ai-disabled skips LOS' },
        @{ name='body-disabled'; old='!actor.specRigidbody.enabled'; replacement='false'; failure='body-disabled skips LOS' },
        @{ name='body-uninitialized'; old='!actor.specRigidbody.m_initialized'; replacement='false'; failure='body-uninitialized skips LOS' },
        @{ name='gone-new-target'; old='if (actor.IsGone)'; replacement='if (false)'; failure='gone without previous cannot acquire' },
        @{ name='gone-illegal-retention'; old='previous != null && IsRemoteEnemyTargetInRoom(previous, actor.GetAbsoluteParentRoom())'; replacement='previous != null'; failure='gone rejects stealth and does not switch' },
        @{ name='clear-native-override'; old='previous != null && actor.OverrideTarget == previous'; replacement='previous != null'; failure='actor-disabled preserves native override' },
        @{ name='range-eight'; old='candidate >= distance || '; replacement='candidate > 64f || candidate >= distance || '; failure='long distance follows native LOS' },
        @{ name='range-sixty'; old='candidate >= distance || '; replacement='candidate > 3600f || candidate >= distance || '; failure='long distance follows native LOS' },
        @{ name='wrong-los-fallback'; old='base.specRigidbody.UnitCenter : LosPoint.transform.position.XY()'; replacement='base.specRigidbody.GetUnitCenter(ColliderType.HitBox) : LosPoint.transform.position.XY()'; failure='native fallback uses primary center' },
        @{ name='wrong-los-endpoint'; old='targetRigidbody.GetUnitCenter(ColliderType.HitBox)'; replacement='targetRigidbody.UnitCenter'; failure='native endpoint uses hitbox center' },
        @{ name='candidate-uninitialized'; old='!pair.Value.m_initialized || '; replacement=''; failure='remote-uninitialized cannot be acquired' },
        @{ name='retained-uninitialized'; old='!body.m_initialized || '; replacement=''; failure='gone rejects uninitialized and does not switch' },
        @{ name='remove-clears-native'; old='actor != null && actor.OverrideTarget == body'; replacement='actor != null'; failure='remove preserves native override' },
        @{ name='teardown-clears-native'; old='entry.Key != null && entry.Key.OverrideTarget == entry.Value'; replacement='entry.Key != null'; failure='teardown preserves native override' },
        @{ name='ordinary-stealth'; old='|| peer.remoteStealthed || '; replacement='|| '; failure='ordinary-stealth skips LOS and releases target' },
        @{ name='local-competition'; old='candidate >= distance || '; replacement=''; failure='closer living local wins' }
    )
}
$results = @()
foreach ($variant in $variants) {
    $text = $product
    if ($variant.old) {
        if (!$text.Contains($variant.old)) { throw "Missing mutation anchor: $($variant.name)" }
        $text = $text.Replace($variant.old, $variant.replacement)
    }
    $source = Join-Path $out ($variant.name + '.cs')
    $exe = Join-Path $out ($variant.name + '.exe')
    [IO.File]::WriteAllText($source, $text)
    & "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" -nologo -noconfig -utf8output -langversion:5 -optimize+ `
        -r:System.dll -r:System.Core.dll -nowarn:0649,0169,0414,0162 "-out:$exe" $source (Join-Path $PSScriptRoot VitalsTargetReadinessTests.cs) 2>&1 |
        Set-Content -LiteralPath (Join-Path $out ($variant.name + '.compile.log')) -Encoding utf8
    if ($LASTEXITCODE) { Get-Content -LiteralPath (Join-Path $out ($variant.name + '.compile.log')); throw "Compile failed: $($variant.name)" }
    $output = @(& $exe 2>&1)
    $exitCode = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $out ($variant.name + '.run.log')) -Encoding utf8
    $output | Select-String 'FAIL |VITALS-TARGET'
    $passed = if ($variant.failure) { $exitCode -eq 1 -and $output -ccontains ('FAIL ' + $variant.failure) } else { $exitCode -eq 0 }
    $results += [ordered]@{ variant=$variant.name; exit=$exitCode; passed=$passed; expectedFailure=$variant.failure }
}
[ordered]@{ sourceRevision=$SourceRevision; nativeUnityExecution=$false; results=$results } |
    ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $out result.json) -Encoding utf8
if ($results.passed -contains $false) { throw "Vitals target regression/negative control failed: $out" }
$global:LASTEXITCODE = 0
