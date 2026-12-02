#requires -Version 7.0
param([string]$Baseline = '4edb1064', [string]$OutputDirectory = '')
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
$run = New-OfflineFixture $OutputDirectory 'etgm-projectile-reuse-'
$project = Split-Path $PSScriptRoot -Parent
$source = Join-Path $project 'src/EtgMultiplayerProjectileWire.cs'
try {
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
    $product = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerProjectiles.cs'))
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($product).GetRoot()
    $members = $root.DescendantNodes() | Where-Object { $_.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' }
    $names = @('NetworkProjectile','RemoteProjectileExplosion','RemoteProjectileCollision',
        'MsgProjectileSnapshot','MsgProjectileRemove','ProjectileHeaderSize','ProjectileRecordSize','ProjectileSourceOffset',
        'MaxProjectileSnapshotRecords','projectileSequence','projectileChunks','packedProjectileChunks',
        'projectileRemovePacket','projectileImpactPacket','projectileExplosionPacket',
        'BroadcastProjectileChunk','ProjectileChunkScratch','WriteProjectileRecord','BroadcastProjectilePacket',
        'MaxPooledNetworkProjectiles','hostProjectileStatePool','retiredHostProjectileStates','hostProjectileRetirementFrame',
        'RentHostNetworkProjectile','ReturnHostNetworkProjectile','RecycleHostProjectileStates',
        'RegisterHostProjectile','RemoveHostProjectile','hostProjectiles','hostProjectileIds',
        'nextProjectileId','scratchSingleHostProjectile')
    $slices = foreach ($name in $names) {
        $node = @($members | Where-Object { $_.Identifier.ValueText -ceq $name -or
                $_.Declaration.Variables.Identifier.ValueText -ccontains $name })
        if ($node.Count -ne 1) { throw "Expected one product member $name" }
        $node[0].ToString()
    }
    $generated = Join-Path $run.Scratch 'ProjectileMembers.cs'
    [IO.File]::WriteAllText($generated, "using System; using System.Collections.Generic; namespace EtgMultiplayer { partial class EtgMultiplayerPlugin {`n$($slices -join "`n")`n} }")
    $old = (& git -C $project show "${Baseline}:src/EtgMultiplayerProjectileWire.cs") -join "`n"
    if ($LASTEXITCODE -ne 0) { throw "Cannot load baseline writer $Baseline" }
    $baselinePath = Join-Path $run.Scratch 'BaselineProjectileWire.cs'
    [IO.File]::WriteAllText($baselinePath, $old.Replace('class ProjectileWire', 'class BaselineProjectileWire'))
    $exe = Join-Path $run.Scratch 'ProjectileBatchReuseTests.exe'
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $compile = Invoke-OfflineFixtureProcess $run $compiler @('-nologo','-warn:0','-langversion:5','-optimize+',
        "-out:$exe",$generated,$baselinePath,$source,(Join-Path $PSScriptRoot 'ProjectileBatchReuseTests.cs')) 'compile'
    if ($compile.ExitCode) { throw $compile.Text }
    $test = Invoke-OfflineFixtureProcess $run $exe @() 'test'
    Write-Output $test.Text
    if ($test.ExitCode) { throw 'Projectile reuse tests failed.' }
} finally { Remove-OfflineFixtureScratch $run }
