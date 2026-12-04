#requires -Version 7.0
param(
    [string]$Source = '',
    [string]$GameRoot = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon',
    [string]$ParserDirectory = $PSHOME
)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
if (-not $Source) { $Source = Join-Path $project 'src' }
$Source = (Resolve-Path -LiteralPath $Source).Path
$out = Join-Path $env:TEMP ('etgm-three-player-agunim-reflect-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $out

$complete = @(foreach ($name in @('EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs',
    'EtgMultiplayerProjectileReflectionHandoff.cs', 'EtgMultiplayerProjectileReflectionObservation.cs',
    'EtgMultiplayerProjectileReflectionState.cs', 'EtgMultiplayerProjectileReflectionAgunim.cs',
    'EtgMultiplayerProjectileReflectionNative.cs', 'EtgMultiplayerProjectileReflectionCallers.cs',
    'EtgMultiplayerProjectileReflectionReplicaState.cs', 'EtgMultiplayerProjectileReflectionReplicas.cs',
    'EtgMultiplayerProjectileReflectionDelivery.cs', 'EtgMultiplayerProjectileReflectionMessages.cs',
    'EtgMultiplayerTransport.cs', 'EtgMultiplayerProjectileReflectionTransportWire.cs',
    'EtgMultiplayerProjectileReflectionTransport.cs', 'EtgMultiplayerProjectileReflectionLeaseDiscovery.cs',
    'EtgMultiplayerProjectileDescriptorWire.cs', 'EtgMultiplayerBirthGroupPolicy.cs')) {
    Join-Path $Source $name
})
foreach ($name in @('EtgMultiplayerProjectileMotion.cs', 'EtgMultiplayerProjectileWire.cs')) {
    $path = Join-Path $Source $name
    if (Test-Path -LiteralPath $path) { $complete += $path }
}

$world = Join-Path $Source 'EtgMultiplayerProjectiles.cs'
$fixtures = @(foreach ($name in @(
    'ProjectileReflectionNativeTests.cs',
    'ProjectileReflectionCallerTests.cs',
    'ProjectileReflectionRetirementReviewTests.cs',
    'ProjectileReflectionAgunimStateTests.cs',
    'ProjectileReflectionQuarantineTests.cs',
    'ProjectileReflectionReplicaTests.cs',
    'ProjectileReflectionLeaseDiscoveryTests.cs',
    'ProjectileReflectionClientAuthorityTests.cs',
    'ThreePlayerAgunimReflectTests.cs'
)) { Join-Path $PSScriptRoot $name })

$core = Join-Path $GameRoot 'BepInEx/core'
$libraries = @(foreach ($name in @('0Harmony.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll', 'Mono.Cecil.dll')) {
    Join-Path $core $name
})
$parsers = @(foreach ($name in @('Microsoft.CodeAnalysis', 'Microsoft.CodeAnalysis.CSharp')) {
    Join-Path $ParserDirectory "$name.dll"
})
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'

$exitCode = 1
try {
    foreach ($path in $parsers) { Add-Type -Path $path }
    $text = [IO.File]::ReadAllText($world)
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
    $generated = [Text.StringBuilder]::new()
    $null = $generated.Append("using System;`nusing System.Collections.Generic;`nusing System.Reflection;`nusing HarmonyLib;`nusing UnityEngine;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n")
    function Append-Member([string]$name, [string]$kind) {
        $nodes = @($root.DescendantNodes() | Where-Object {
            $candidate = $_
            if ($candidate.Parent.Identifier.ValueText -ne 'EtgMultiplayerPlugin') { return $false }
            switch ($kind) {
                'method' { $candidate -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $candidate.Identifier.ValueText -eq $name }
                'field' { $candidate -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $candidate.Declaration.Variables.Identifier.ValueText -contains $name }
                'class' { $candidate -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $candidate.Identifier.ValueText -eq $name }
            }
        })
        if ($nodes.Count -eq 0 -and $name -eq 'projectileTrailStoppingField') { return }
        if ($nodes.Count -ne 1) { throw "Expected one projectile member: $name ($($nodes.Count))" }
        $node = $nodes[0]
        $null = $generated.Append($text.Substring($node.Span.Start, $node.Span.Length)).Append("`n")
    }
    Append-Member 'NetworkProjectile' 'class'
    foreach ($name in @('hostProjectiles', 'hostProjectileIds', 'remoteProjectiles', 'remoteProjectileIds',
        'pendingProjectiles', 'nextProjectileId', 'projectileSequence', 'ProjectileRecordSize',
        'MsgProjectileSnapshot', 'ProjectileSnapshotInterval', 'projectileTrailStoppingField')) { Append-Member $name 'field' }
    foreach ($name in @('scratchPendingProjectileIds', 'scratchExpiredProjectileIds',
        'scratchRemoteProjectileStates', 'remoteProjectileTickActive', 'pendingProjectileOrder')) {
        if (@($root.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
            $_.Declaration.Variables.Identifier.ValueText -contains $name
        }).Count) { Append-Member $name 'field' }
    }
    foreach ($name in @('InstallProjectileHooks', 'NetworkProjectileUpdate', 'NetworkProjectileReused',
        'RegisterHostProjectile', 'WatchProjectile', 'OnNetworkProjectileDestroyed', 'RemoveHostProjectile',
        'ReadHostProjectile', 'ClearProjectileState', 'TryFindEnemyActor', 'BroadcastProjectileChunk',
        'IsProjectileSampleNewer', 'HandleProjectileSnapshot', 'ApplyProjectileVisual',
        'TickProjectileSync', 'HandleProjectileRemove', 'DestroyRemoteProjectile')) { Append-Member $name 'method' }
    foreach ($name in @('TickRemoteProjectiles', 'ComparePendingProjectiles')) {
        if (@($root.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
            $_.Identifier.ValueText -ceq $name
        }).Count) { Append-Member $name 'method' }
    }
    . (Join-Path $PSScriptRoot 'ReflectionWorldMembers.ps1')
    $null = $generated.Append((Get-ReflectionWorldMembers $Source) -join "`n")
    Append-Member 'WriteProjectileRecord' 'method'
    $null = $generated.Append("} }`n")

    $generatedPath = Join-Path $out 'ReflectionAgunimWorldMembers.cs'
    [IO.File]::WriteAllText($generatedPath, $generated.ToString(), [Text.UTF8Encoding]::new($false))
    foreach ($lib in $libraries) {
        Copy-Item -LiteralPath $lib -Destination (Join-Path $out (Split-Path -Leaf $lib))
    }

    $exe = Join-Path $out 'three-player-agunim-reflect.exe'
    $arguments = @('/nologo', '/warn:0', '/langversion:5', '/target:exe',
        '/main:EtgMultiplayer.ThreePlayerAgunimReflectEntry', "/out:$exe")
    foreach ($lib in $libraries) { $arguments += "/r:$lib" }
    $arguments += $complete
    $arguments += $generatedPath
    $arguments += $fixtures

    $compileOutput = @(& $csc @arguments 2>&1)
    if ($LASTEXITCODE -ne 0) {
        $compileOutput | ForEach-Object { Write-Output "$_" }
        throw "Compile failed with exit code $LASTEXITCODE"
    }

    & $exe
    $exitCode = $LASTEXITCODE
} finally {
    if (Test-Path -LiteralPath $out) {
        Remove-Item -LiteralPath $out -Recurse -Force -ErrorAction SilentlyContinue
    }
}
exit $exitCode
