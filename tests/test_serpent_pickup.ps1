#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$GameDirectory,
    [string]$SourceDirectory = (Join-Path (Split-Path $PSScriptRoot -Parent) 'src'),
    [string]$OutputDirectory,
    [ValidateSet('None','GroundSnapback','PrematureSnapshot','HiddenHost','VisibleHost','PrivateReward','TerminalWinner','ClientAuthority','ShareVisibility')]
    [string]$NegativeControl = 'None'
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
$run = New-OfflineFixture $OutputDirectory 'etgm-serpent-2138-'
try {
    foreach ($assembly in 'Microsoft.CodeAnalysis.dll','Microsoft.CodeAnalysis.CSharp.dll') {
        Add-Type -Path (Join-Path $PSHOME $assembly)
    }
    function Tree([string]$path) {
        [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path)).GetRoot()
    }
    function Member($tree, [string]$name) {
        $nodes = @($tree.DescendantNodes() | Where-Object {
            (($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -or
              $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax]) -and $_.Identifier.ValueText -ceq $name) -or
            ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Declaration.Variables.Identifier.ValueText -ccontains $name)
        })
        if ($nodes.Count -ne 1) { throw "MEMBER_NOT_UNIQUE: $name" }
        $nodes[0].ToFullString()
    }
    $pickups = Tree (Join-Path $SourceDirectory 'EtgMultiplayerPickups.cs')
    $names = @('NetPickup','DropReceiptWindow','DropReceiptWindowSize','DropReceiptPeerCapacity','HandlePickupDrop',
        'SendPickupDropReceipt','TrackPickup','CreateOwnedSharedPickup','AlignSharedPickup','HandlePickupSpawn',
        'FilterEquipmentPickup','CommitHostPickup','UnregisterPickup')
    $members = @($names | ForEach-Object { Member $pickups $_ }) -join "`n"
    $tick = @($pickups.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -eq 'TickSharedPickups'
    })[0]
    $snapshot = @($tick.Body.Statements | Where-Object { $_.ToString().StartsWith('pickupSnapshotTimer -=') -or
        ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString().StartsWith('pickupSnapshotTimer <= 0f')) })
    if ($snapshot.Count -ne 2) { throw 'SNAPSHOT_PROJECTION_CHANGED' }
    $members += 'private void Snapshot(float dt) {' + (($snapshot | ForEach-Object ToFullString) -join "`n") + '}'
    $sharing = Tree (Join-Path $SourceDirectory 'EtgMultiplayerSharing.cs')
    $members += (Member $sharing 'ShowPublishedPickup') + (Member $sharing 'PublishPickupDefinition')
    $environment = Tree (Join-Path $SourceDirectory 'EtgMultiplayerEnvironment.cs')
    $members += Member $environment 'BabyDragunJailUpdatePrefix'
    $mutation = switch ($NegativeControl) {
        GroundSnapback { @('if (IsClient || entry.pendingGroundAlignment)', 'if (true)', 'repeat ground preserves host movement') }
        PrematureSnapshot { @('if (!entry.pendingGroundAlignment) entry.position = entry.pickup.transform.position;', 'entry.position = entry.pickup.transform.position;', 'snapshot preserves birth target before landing') }
        HiddenHost { @('root.SetActive(true);', 'root.SetActive(false);', 'remote drop stays active on host') }
        VisibleHost { @('renderer.enabled = false;', 'renderer.enabled = true;', 'non-owner renderer remains hidden') }
        PrivateReward { @('(entry.debris != null ? entry.debris.gameObject : entry.pickup.gameObject).SetActive(false);', '(entry.debris != null ? entry.debris.gameObject : entry.pickup.gameObject).SetActive(true);', 'private reward keeps its inactive host copy') }
        TerminalWinner { @('CommitHostPickup(entry, 255);', 'CommitHostPickup(entry, 1);', 'native consumption keeps terminal winner 255') }
        ClientAuthority { @('if (plugin.IsClient) return false;', 'if (plugin.IsClient) return true;', 'client cannot run native feeding scan') }
        ShareVisibility { @('if (renderer != null) renderer.enabled = true;', 'if (renderer != null) renderer.enabled = false;', 'explicit sharing restores only hidden renderers') }
    }
    if ($mutation) {
        if (!$members.Contains($mutation[0])) { throw 'MUTATION_TARGET_MISSING' }
        $members = $members.Replace($mutation[0], $mutation[1])
    }
    $nativeRoot = Join-Path $GameDirectory 'multiplayer_mod/decompiled'
    $jail = Tree (Join-Path $nativeRoot 'BabyDragunJailController.cs')
    $native = 'using System; using System.Collections; using UnityEngine; using Dungeonator; using Object = UnityEngine.Object; public partial class BabyDragunJailController {'
    foreach ($name in 'Update','AttemptSellItem','HandleSoldItem') { $native += Member $jail $name }
    $native += '} public partial class DebrisObject {' + (Member (Tree (Join-Path $nativeRoot 'DebrisObject.cs')) 'ApplyVelocity') + '}'
    $native += 'public static class Exploder {' + (Member (Tree (Join-Path $nativeRoot 'Exploder.cs')) 'DoRadialPush') + '}'
    $product = 'using System; using System.Collections.Generic; using UnityEngine; using Dungeonator; using PeerHandle = System.Int32; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + $members + '} }'
    [IO.File]::WriteAllText((Join-Path $run.Scratch 'Product.cs'), $product)
    [IO.File]::WriteAllText((Join-Path $run.Scratch 'Native.cs'), $native)
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $compile = Invoke-OfflineFixtureProcess $run $compiler @('/nologo','/langversion:5','/out:Serpent.exe',
        (Join-Path $run.Scratch 'Product.cs'), (Join-Path $run.Scratch 'Native.cs'),
        (Join-Path $PSScriptRoot 'SerpentPickupTests.cs')) 'compile'
    if ($compile.ExitCode -ne 0) { throw $compile.Text }
    $test = Invoke-OfflineFixtureProcess $run (Join-Path $run.Scratch 'Serpent.exe') @() 'test'
    $test.Text
    if ($NegativeControl -eq 'None') {
        if ($test.ExitCode -ne 0) { throw 'BEHAVIOR_FAILED' }
    } elseif ($test.ExitCode -ne 1 -or !$test.Text.Contains('FAIL ' + $mutation[2])) { throw 'NAMED_MUTATION_NOT_REJECTED' }
    [ordered]@{ negativeControl=$NegativeControl; compileExit=$compile.ExitCode; testExit=$test.ExitCode;
        status='PASS'; nativeUnityExecution=$false; window='NOT_USED';
        product='Full drop receive, create, track, ground callback, spawn receive, ownership pickup gate, sharing and terminal commit/unregister; exact host 0.75s snapshot branch; full baby jail update prefix';
        native='Original BabyDragunJailController Update/AttemptSellItem/HandleSoldItem, Exploder.DoRadialPush, DebrisObject.ApplyVelocity';
        boundaries='Unity lifecycle, native collision integration, time and coroutine scheduler, prefab loading, packet encoding and transport, UI/audio, inventory effects are stand-ins. Landing is manually scheduled; radial impulse and native eating execute original source.'
    } | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run.Output 'result.json')
} finally { Remove-OfflineFixtureScratch $run }
