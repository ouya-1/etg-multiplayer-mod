$ErrorActionPreference='Stop'
$s = & (Join-Path $PSScriptRoot '../../../tools/extract_product_members.ps1') -Source (Join-Path $PSScriptRoot '../../../src') -Domain Environment
function Slice($a,$b){
 $i=$s.IndexOf($a);$j=$s.IndexOf($b,$i)
 if($i -lt 0 -or $j -le $i){throw $a}
 $s.Substring($i,$j-$i)
}
$state=Slice 'internal sealed class EnvironmentState' 'internal sealed class ClientEnvironmentRequest'
# Read the current state owner's actual fields, getters and audience-generation operation.
$holder=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $PSScriptRoot '../../../src/World/EtgMultiplayerEnvironmentState.cs'))).GetRoot()
function Select-Members($type, [string[]]$names) {
 $c=@($holder.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $type })
 if($c.Count -ne 1){throw "Expected one $type"}
 foreach($n in $names) {
  $m=@($c[0].Members | Where-Object {$_.Identifier.ValueText -ceq $n -or $_.Declaration.Variables.Identifier.ValueText -ccontains $n})
  if($m.Count -ne 1){throw "Expected one $type.$n"}; $m[0].ToString()
 }
}
$ledger=(Select-Members 'EtgMultiplayerEnvironmentState' @('environmentStates','flipDue','scannedAudience','scannedPeerCount','environmentSweepResetGen','EnvironmentReceipts','terminalPeers','terminalAudience','replayQueue','ObserveTerminalPeer','FinishTerminalRefresh')) -join [Environment]::NewLine
$queue=(Select-Members 'EnvironmentReplayQueueCore' @('terminalAudience','TerminalAudience','TerminalPeerChanged')) -join [Environment]::NewLine


$refresh=Slice 'private int RefreshTerminalPeers()' 'private void HandleTerminalReceipt'
$audience=Slice '            int peerCount = RefreshTerminalPeers();' '            // Keys are append-only'
$loop=Slice '            EnvironmentDue due = environmentState.environmentStates.due;' '                if (state.convergenceRevision'
foreach($gate in 'environmentStates.Clear();','flipDue.Schedule(sent + interval);','flipDue.Schedule(Time.unscaledTime + interval);','RefreshPushScratch();','due.Schedule(state.lastStatus == EnvironmentChestFuseLit'){
 if(!$s.Contains($gate)){throw $gate}
}
if($s.Contains('environmentBroadcastScratch')){throw 'state snapshot returned'}
Add-Type -CompilerOptions @('/langversion:5','/nowarn:0649,0169,0414') -TypeDefinition @"
using System;
using System.Collections.Generic;
using PeerHandle=System.Int32;
public class EtgMultiplayerPlugin {
 internal struct Vector2{} internal class FlippableCover{} internal class DraGunRoomPlaceable{} internal class ShrineChestResult{} internal class Chest{}
 const int MaxPeers=3, PeerTimeout=10, EnvironmentStatesPerTick=8, EnvironmentMinor=1;
 internal class Peer {public int assignedSlot; public float lastRx; public uint originBinding; public Guid admissionAttempt; public bool recoveryRequired, hostResumeRequired;}
 Dictionary<int,Peer> peers=new Dictionary<int,Peer>();
 bool PeerSendable(int id){return true;}
 static class Time { public static float unscaledTime; }
 bool IsReceiptTerminal(EnvironmentState s){return true;}
 bool confirmed=true;
 int visits;

 bool HasCapturedKickableBreak(int id){return false;}
 $state
 internal class EnvironmentReplayQueueCore { $queue }
 internal class EtgMultiplayerEnvironmentState { $ledger
    internal EtgMultiplayerPlugin probe;
    internal bool AllTerminalPeersApplied(EnvironmentState s){probe.visits++;return probe.confirmed;}
 }
 readonly EtgMultiplayerEnvironmentState environmentState = new EtgMultiplayerEnvironmentState();
 $refresh
 void Tick(){
 $audience
 $loop
 due.Schedule(Time.unscaledTime+0.75f);
 }
 }
 void Check(bool ok,string what){if(!ok)throw new Exception(what);}
 void Drain(string what){
 int start=visits;
 Tick(); Check(visits>start,what);
 for(int i=0;i<20;i++)Tick();
 Check(environmentState.environmentStates.pending.Count==0,what+" drain");
 }
 public void Run(){
 environmentState.probe=this;
 for(int i=0;i<100;i++)environmentState.environmentStates[i]=new EnvironmentState{id=i};
 peers[1]=new Peer{assignedSlot=1};
 Drain("initial");
 visits=0;
 for(int i=0;i<1000;i++){Time.unscaledTime+=0.02f;Tick();}
 Check(visits==0,"idle");
 Console.WriteLine("PASS 100 x 1000 modeled full scans: 100000 -> "+visits+" idle visits");
 environmentState.environmentStates[1].revision++;Drain("revision");
 environmentState.environmentStates[1].lastStatus++;Drain("status");
 environmentState.environmentStates[1]=new EnvironmentState{id=1};Drain("replacement");
 peers[2]=new Peer{assignedSlot=2};Drain("join");
 peers[2]=new Peer{assignedSlot=2};Drain("reconnect");
 peers[2].admissionAttempt=Guid.NewGuid();Drain("admission");
 peers[2].originBinding++;Drain("binding");
 peers[2].recoveryRequired=true;Drain("recovery");
 peers[2].recoveryRequired=false;Drain("recovered");
 peers.Remove(2);Drain("disconnect");
 environmentState.environmentStates.Clear();Tick();Check(environmentState.environmentStates.pending.Count==0,"reset");
 environmentState.environmentStates.Add(1,new EnvironmentState{id=1});confirmed=false;Tick();
 int before=visits;Tick();Check(visits==before,"sleep");
 Time.unscaledTime+=1;confirmed=true;Drain("retry");
 Check(environmentState.flipDue.Budget(1,2,1)==1,"flip"); environmentState.flipDue.Schedule(1.75f);
 Check(environmentState.flipDue.Budget(1,2,1.5f)==0 && environmentState.flipDue.Budget(1,2,1.8f)==1,"flip due");
 environmentState.flipDue.Schedule(6.8f);environmentState.flipDue.Wake();Check(environmentState.flipDue.Budget(1,2,2)==1,"push");
 Console.WriteLine("PASS mutation, replacement, peer lifecycle, recovery, reset, retry and flip deadlines");
 }
}
"@
[EtgMultiplayerPlugin]::new().Run()
