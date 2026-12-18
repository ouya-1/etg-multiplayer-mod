#requires -Version 7.0
$ErrorActionPreference='Stop'
# Reuse the historical and current declaration/order, initializer, holder and member checks.
. (Join-Path $PSScriptRoot '../World/test_track_i4_state.ps1')
. (Join-Path $PSScriptRoot 'helpers/GameplayOfflineCompilation.ps1')
$byLeaf=Get-H2UnitIndex (Join-Path $repo 'src')
$lists=@{ Stats='statsDiagRepeatAt statsDiagRevision statsDiagMeterRevision statsDiagStealthSlots statsDiagFaults statsDiagMeterFaults statsRejected statsSlotMismatch statsSnapshotRejected statsSelfDrift statsCollectFailed statsNonFinite statsResendsQueued'; Magnificence='magnificenceStateReceives magnificenceStateApplies magnificenceLogged magnificenceLocalSum magnificenceLocalSeq magnificenceLocalLedger magnificenceLocalLastPickupId magnificenceReportedFloor'; HeartStorage='heartRequestCounter heartDepositsApplied heartWithdrawsApplied heartWithdrawsRejected heartRequestExpired heartRequestsDuplicate heartColdCount'}
$names='Stats','Magnificence','HeartStorage'

$before=0
$after=0
$code=@'
using System;
using System.Collections.Generic;
public class P1Probe {
    class PlayerStatsWire { public const int StatIndexCount=8; }
    class EtgMultiplayerHeartStorageWire { public const int StorageSingleSize=32, MaxSlots=4, MaxHalfHearts=20; }
    bool IsClient=true;
    int myFloor=6, hostFloorCounter=3;
    List<int> statsTable=new List<int>(), statsReportOwners=new List<int>();
    void ResetHeartStorageFloor() { heartStorageLocalState.heartColdCount=0; }
'@
foreach($n in $names){
    $path="src/Gameplay/ItemsAndOther/EtgMultiplayer$n.cs"
    $old=git -C $repo show "ac2ac2143113a650751ae152c129841ad94aa7e5:$path"
    if($LASTEXITCODE){throw "Missing $path"}
    $idx=New-TestInputIndex -VirtualSource @(
        @{Path='old.cs';Text=($old -join [char]10)}
        @{Path='new.cs';Text=[IO.File]::ReadAllText($byLeaf.get_Item("EtgMultiplayer$n.cs"))}
    )
    $a,$b=foreach($tree in $idx.Compilation.SyntaxTrees){
        $tree.GetRoot().DescendantNodes().Where({$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'})
    }
    $x=@(Fields $a)
    $y=@(Fields $b)
    $cap=@{Stats=3;Magnificence=15;HeartStorage=7}[$n]
    $moved=$lists[$n].Split(' ')
    if($x.Count -ne ($cap+$moved.Count) -or $y.Count -ne $cap){throw "Counts $n"}
    $box=$n+'LocalState'
    $state=$b.Members.Where({$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $box})[0]
    $inner=@(Fields $state)
    foreach($f in $moved){
        if($x.Name -cnotcontains $f -or $y.Name -ccontains $f -or $inner.Name -cnotcontains $f){throw "Migration $f"}
    }
    $code+=[char]10+$state.ToString()+[char]10+($y.Where({$_.Field.Declaration.Type.ToString() -ceq $box})[0].Field.ToString())
    foreach($method in $b.Members.Where({$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -cin 'ResetPlayerStatsSession','ClearMagnificenceLocalLedger','NextMagnificenceId','ResetHeartStorageSession','NextHeartTxn'})){
        $code+=[char]10+$method.ToString()
    }
    $before+=$x.Count
    $after+=$y.Count
    "$n $($x.Count) -> $($y.Count)"
}
if($before -ne 53 -or $after -ne 25){throw 'P1 totals'}
# R22A exercises the full floor reset; isolate the session-specific counter here.
$code+=@'
    public static void Check(){
        var a=new P1Probe(); var b=new P1Probe();
        a.statsLocalState.statsDiagRepeatAt=10f;
        a.statsLocalState.statsRejected=1;
        b.statsLocalState.statsDiagRepeatAt=3f;
        a.ResetPlayerStatsSession();
        if(a.statsLocalState.statsDiagRepeatAt!=0 || a.statsLocalState.statsRejected!=1 ||
           b.statsLocalState.statsDiagRepeatAt!=3f) throw new Exception("stats");
        var m=a.magnificenceLocalState;
        m.magnificenceLocalLedger=255; m.magnificenceLocalSum=1f;
        m.magnificenceLocalSeq=8; m.magnificenceLocalLastPickupId=2;
        b.magnificenceLocalState.magnificenceLocalSum=4f;
        a.ClearMagnificenceLocalLedger();
        if(m.magnificenceLocalLedger!=1 || m.magnificenceLocalSum!=0 || m.magnificenceLocalSeq!=0 ||
           m.magnificenceLocalLastPickupId!=0 || b.magnificenceLocalState.magnificenceLocalSum!=4f) throw new Exception("ledger");
        a.heartStorageLocalState.heartRequestCounter=uint.MaxValue;
        if(a.NextHeartTxn()!=1) throw new Exception("wrap");
        b.NextHeartTxn(); a.ResetHeartStorageSession();
        if(a.NextHeartTxn()!=1 || b.NextHeartTxn()!=2) throw new Exception("heart");
    }
}
'@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/nowarn:0649,0414,0169'
[P1Probe]::Check()
foreach($suite in 'batch1_quiet_windows','magnificence_wire_alloc','r22_a_heartstorage','r24_a_pickups'){
    pwsh -NoProfile -File (Join-Path $PSScriptRoot "test_$suite.ps1")
    if($LASTEXITCODE){throw $suite}
}
'PASS P1: 53 -> 25, 28 scalars; reset/isolation and five suites'

