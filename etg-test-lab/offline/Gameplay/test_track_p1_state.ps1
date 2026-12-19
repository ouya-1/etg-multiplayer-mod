#requires -Version 7.0
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'helpers/GameplayOfflineCompilation.ps1')
$source = Join-Path $PSScriptRoot '../../../src'
$units = Get-H2UnitIndex $source

function P1Owner([string]$file, [string]$name) {
    $path = $units.get_Item("$file.cs")
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path)).GetRoot()
    $owners = @($root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name
    })
    if ($owners.Count -ne 1 -or $owners[0].ContainsDiagnostics) { throw "Invalid P1 source owner: $file/$name" }
    $owners[0]
}

function P1Members($owner, [string[]]$names) {
    foreach ($name in $names) {
        $parts = @($owner.Members | Where-Object {
            if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                $_.Declaration.Variables.Identifier.ValueText -ccontains $name
            } else {
                $_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $name
            }
        })
        if ($parts.Count -ne 1) { throw "Missing or ambiguous P1 member: $($owner.Identifier.ValueText).$name" }
        $parts[0].ToString()
    }
}

$statsHost = P1Owner EtgMultiplayerMinimapDockDrop EtgMultiplayerPlugin
$statsPort = P1Members (P1Owner EtgMultiplayerMinimapDockDrop StatsPort) @(
    'owner','StatsPort','statsLocalState','statsTable','IsClient','myFloor','hostFloorCounter','ClearOwners')
$statsReset = P1Members (P1Owner EtgMultiplayerStats PlayerStatsReplication) 'ResetPlayerStatsSession'
$members = @(
    P1Members $statsHost @('StatsLocalState','statsLocalState','statsTable','statsReportOwners','ResetPlayerStatsSession')
    P1Members (P1Owner EtgMultiplayerMagnificence EtgMultiplayerPlugin) @(
        'MagnificenceLocalState','magnificenceLocalState','ClearMagnificenceLocalLedger','NextMagnificenceId')
    P1Members (P1Owner EtgMultiplayerHeartStorage EtgMultiplayerPlugin) @(
        'HeartStorageLocalState','heartStorageLocalState','ResetHeartStorageSession','NextHeartTxn')
) -join [Environment]::NewLine

# Actual state, stats forwarding/port/reset, magnificence rollover and heart counter.
# Native floor effects are the seam here; R22A drives the full Heart Storage floor reset.
$code = @"
using System;
using System.Collections.Generic;
namespace EtgMultiplayer {
internal static class PlayerStatsReplication {
$statsReset
}
public partial class EtgMultiplayerPlugin {
    private const int MaxPeers = 3;
    private sealed class Peer { }
    private bool IsClient = true;
    private int myFloor = 6, hostFloorCounter = 3;
    private void ResetHeartStorageFloor() { heartStorageLocalState.heartColdCount = 0; }
    internal struct StatsPort {
$($statsPort -join [Environment]::NewLine)
    }
$members
"@
$code += @'
    public static int Main() {
        var a = new EtgMultiplayerPlugin(); var b = new EtgMultiplayerPlugin();
        a.statsLocalState.statsDiagRepeatAt = 10f;
        a.statsLocalState.statsRejected = 1;
        b.statsLocalState.statsDiagRepeatAt = 3f;
        a.ResetPlayerStatsSession();
        if (a.statsLocalState.statsDiagRepeatAt != 0 || a.statsLocalState.statsRejected != 1 ||
            b.statsLocalState.statsDiagRepeatAt != 3f) throw new Exception("stats reset/isolation");

        var m = a.magnificenceLocalState;
        m.magnificenceLocalLedger = 255; m.magnificenceLocalSum = 1f;
        m.magnificenceLocalSeq = 8; m.magnificenceLocalLastPickupId = 2;
        b.magnificenceLocalState.magnificenceLocalSum = 4f;
        a.ClearMagnificenceLocalLedger();
        if (m.magnificenceLocalLedger != 1 || m.magnificenceLocalSum != 0 || m.magnificenceLocalSeq != 0 ||
            m.magnificenceLocalLastPickupId != 0 || b.magnificenceLocalState.magnificenceLocalSum != 4f)
            throw new Exception("magnificence rollover/isolation");

        a.heartStorageLocalState.heartRequestCounter = uint.MaxValue;
        if (a.NextHeartTxn() != 1) throw new Exception("heart counter wrap");
        uint bFirst = b.NextHeartTxn();
        if (bFirst != 1) throw new Exception("heart counter isolation: B first expected 1, got " + bFirst);
        a.ResetHeartStorageSession();
        uint bNext = b.NextHeartTxn();
        if (bNext != 2) throw new Exception("heart reset isolation: B next expected 2, got " + bNext);
        if (a.NextHeartTxn() != 1) throw new Exception("heart counter restart after A reset");

        Console.WriteLine("P1 checks=4: stats reset and diagnostic preservation; magnificence rollover; heart wrap and session isolation");
        return 0;
    }
}
}
'@
Invoke-H2Fixture 'TrackP1Lifecycle' $code @(
    $units.get_Item('EtgMultiplayerStatsWire.cs'),
    $units.get_Item('EtgMultiplayerHeartStorageWire.cs'))

$pwsh = Join-Path $PSHOME 'pwsh.exe'
$failed = @()
foreach ($suite in @(
    'test_batch1_quiet_windows.ps1',
    '../Networking/restored/test_magnificence_wire_alloc.ps1',
    '../Networking/test_r22_a_heartstorage.ps1',
    '../World/test_r24_a_pickups.ps1'
)) {
    & $pwsh -NoProfile -NonInteractive -File (Join-Path $PSScriptRoot $suite)
    $exitCode = $LASTEXITCODE
    "P1 child $suite exit=$exitCode"
    if ($exitCode -ne 0) { $failed += "$suite ($exitCode)" }
}
if ($failed.Count) { throw "P1 child suite failures: $($failed -join ', ')" }
'PASS P1: stats, magnificence and heart lifecycle; all four child suites passed'
