#requires -Version 7.0
param([ValidateSet('Torch','Kickable','ForgeHammer','RoomLighting','Challenge')][string[]]$Suite = @('Torch','Kickable','ForgeHammer','RoomLighting','Challenge'))
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $root ('build/idle-2105-' + [Guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $out
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
Add-Type -Path (Join-Path $PSHOME Microsoft.CodeAnalysis.dll)
Add-Type -Path (Join-Path $PSHOME Microsoft.CodeAnalysis.CSharp.dll)

function Product([string]$File) {
    if ($side -eq 'before') {
        $lines = git -C $root show "2957d096:src/EtgMultiplayer$File.cs"
        if ($LASTEXITCODE) { throw "Missing baseline: $File" }
        return $lines -join "`n"
    }
    [IO.File]::ReadAllText((Join-Path $root "src/EtgMultiplayer$File.cs"))
}
function Save([string]$Name,[string]$Text) {
    $path = Join-Path $out "$side-$lane-$Name.cs"
    [IO.File]::WriteAllText($path,$Text)
    $path
}
function Members([string]$Body,[string[]]$Names) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Body)
    $plugin = $tree.GetRoot().Members.Members | Where-Object { $_.Identifier.ValueText -eq 'EtgMultiplayerPlugin' }
    foreach ($name in $Names) {
        $found = @($plugin.Members | Where-Object {
            $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name
        })
        if (!$found) { throw "Missing product member: $name" }
        $found | ForEach-Object { $_.ToFullString() }
    }
}

foreach ($lane in $Suite) {
    foreach ($side in 'before','after') {
        $names = @(); $wires = @(); $usings = 'using System; using System.Collections.Generic;'
        $productFile = $lane
        $inputs = @(Join-Path $PSScriptRoot 'IdleBroadcasts2105Tests.cs')
        switch ($lane) {
            Torch {
                $names = @('TorchBinding','torchBindings','torchStates','torchLitField','TorchStartPostfix',
                    'TickTorches','PublishTorch','HandleTorchState','TorchApply')
                if ($side -eq 'after') { $names += 'TorchRepairInterval','torchResendCursor','ResendTorchStates','TorchCollisionCanChangeState' }
                $usings += ' using System.Reflection; using UnityEngine;'
                $wires = @('TorchWire','PacketSlice')
            }
            Kickable {
                $names = @('KickableBinding','KickableSnapshot','KickableCapacity','kickableBindings','kickablePrune',
                    'kickableSnapshots','kickableSnapshotList','kickableClock','kickableCursor','kickableSequence',
                    'requestedKickable','requestedKickerPosition','requestedKickSlot','KickableStartPostfix','FindKickable',
                    'KickableInWorld','CaptureKickable','CaptureKickableBreak','TickKickables','HandleKickableState','ClearKickables')
                if ($side -eq 'after') { $names += 'kickableResendAt','kickableResendCursor','ResendKickableStates','HasCapturedKickableBreak' }
                $wires = @('KickableWire','PacketSlice')
            }
            ForgeHammer {
                $inputs += Join-Path $PSScriptRoot 'ForgeHammerProductTests.cs'
                $members = Members (Product 'Projectiles') 'WriteProjectileRecord'
                $inputs += Save 'projectile-writer' ('using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { private const byte ProtocolRevision = 255;' + ($members -join "`n") + '}}')
                $wires = @('ForgeHammerWire','ProjectileWire','PacketSlice')
            }
            RoomLighting {
                $inputs += Join-Path $PSScriptRoot 'RoomLightingIntegrationTests.cs'
                $wires = @('RoomLightingVisual','LightingEnumerator','RoomLightingWire','Protocol','ReliableStream','ProjectileWire','PacketSlice')
            }
            Challenge {
                $productFile = 'ChallengeRooms'
                $names = @('TickNetworkChallengeRooms','TickActiveNetworkChallengeRooms','challengeOccupied',
                    'challengeOccupantLists','challengeGroupTick','AddChallengeOccupant')
                if ($side -eq 'after') { $names += 'challengeSnapshotDungeon','challengeSnapshotWasActive' }
                $usings += ' using Dungeonator; using HarmonyLib; using UnityEngine;'
                $recovery = Members (Product 'RecoveryState') @('recoveryChallengeNoneKnown','recoveryChallengeChangeDepth',
                    'CaptureRecoveryChallengeMode','InvalidateRecoveryChallengeMode','RecoveryChallengeChangeBegin',
                    'RecoveryChallengeChangeFinished','RecoveryChallengeSceneLoaded')
                $removal = Members (Product 'Session') 'RemoveRemotePlayer'
                $inputs += Save 'recovery-boundaries' ($usings + "`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" + (($recovery+$removal) -join "`n") + "`n}}")
                $inputs += Join-Path $PSScriptRoot 'ChallengeRoomDriverTests.cs'
                $wires = @('ChallengeRoomWire','PacketSlice')
            }
        }
        $body = Product $productFile
        if ($names.Count) {
            $body = $usings + "`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" + ((Members $body $names) -join "`n") + "`n}}"
        }
        $inputs += Save 'product' $body
        foreach ($wire in $wires) { $inputs += Save $wire (Product $wire) }
        $symbol = $lane.ToUpperInvariant()
        if ($side -eq 'after') { $symbol += ';CANDIDATE' }
        $exe = Join-Path $out "$side-$lane.exe"
        $compile = @(& $compiler -nologo -utf8output -codepage:65001 -langversion:5 -optimize+ `
            '-main:EtgMultiplayer.IdleBroadcasts2105Entry' "-define:$symbol" "-out:$exe" @inputs 2>&1)
        $compile | Set-Content (Join-Path $out "$side-$lane.compile.log")
        if ($LASTEXITCODE) { $compile; throw "Compilation failed for $side $lane" }
        $result = @(& $exe $side)
        $code = $LASTEXITCODE
        $result | Tee-Object -FilePath (Join-Path $out "$side-$lane.log")
        if ($code) { throw "$side $lane checks failed: $out" }
    }
}
"IDLE_2105_EVIDENCE=$out"
