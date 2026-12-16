$ErrorActionPreference='Stop'
$s = & (Join-Path $PSScriptRoot '../tools/extract_product_members.ps1') -Source (Join-Path $PSScriptRoot '../src') -Domain Environment
function Slice($a,$b){
 $i=$s.IndexOf($a);$j=$s.IndexOf($b,$i)
 if($i -lt 0 -or $j -le $i){throw $a}
 $s.Substring($i,$j-$i)
}
$state=Slice 'private sealed class EnvironmentState' 'private readonly Dictionary<int, uint> tableRevisions'
$ledger=Slice 'private readonly EnvironmentLedger environmentStates' 'private readonly Dictionary<int, byte[]> pendingEnvironmentStates'
$peer=(Slice 'private const byte EnvironmentAppliedReceipt' 'private const float TrapIndexRefreshSeconds') +
    (Slice 'private sealed class EnvironmentReceipts' 'private static long TerminalStamp')
$refresh=Slice 'private void RefreshTerminalPeers()' 'private bool AllTerminalPeersApplied'
$audience=Slice '            RefreshTerminalPeers();' '            // Keys are append-only'
$loop=Slice '            EnvironmentDue due = environmentStates.due;' '                if (state.convergenceRevision'
foreach($gate in 'environmentStates.Clear();','flipDue.Schedule(sent + interval);','flipDue.Schedule(Time.unscaledTime + interval);','RefreshPushScratch();','due.Schedule(state.lastStatus == EnvironmentChestFuseLit'){
 if(!$s.Contains($gate)){throw $gate}
}
if($s.Contains('environmentBroadcastScratch')){throw 'state snapshot returned'}
Add-Type -CompilerOptions @('/langversion:5','/nowarn:0649,0169,0414') -TypeDefinition @"
using System;
using System.Collections.Generic;
using PeerHandle=System.Int32;
public class DueTest {
 class Vector2{} class FlippableCover{} class DraGunRoomPlaceable{} class ShrineChestResult{} class Chest{}
 const int MaxPeers=3, PeerTimeout=10, EnvironmentStatesPerTick=8, EnvironmentMinor=1;
 class Peer {public int assignedSlot; public float lastRx; public uint originBinding; public Guid admissionAttempt; public bool recoveryRequired, hostResumeRequired;}
 Dictionary<int,Peer> peers=new Dictionary<int,Peer>();
 bool PeerSendable(int id){return true;}
 static class Time { public static float unscaledTime; }
 bool IsReceiptTerminal(EnvironmentState s){return true;}
 bool confirmed=true;
 int visits;
 bool AllTerminalPeersApplied(EnvironmentState s){visits++;return confirmed;}
 bool HasCapturedKickableBreak(int id){return false;}
 $state
 $ledger
 $peer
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
 Check(environmentStates.pending.Count==0,what+" drain");
 }
 public void Run(){
 for(int i=0;i<100;i++)environmentStates[i]=new EnvironmentState{id=i};
 peers[1]=new Peer{assignedSlot=1};
 Drain("initial");
 visits=0;
 for(int i=0;i<1000;i++){Time.unscaledTime+=0.02f;Tick();}
 Check(visits==0,"idle");
 Console.WriteLine("PASS 100 x 1000 modeled full scans: 100000 -> "+visits+" idle visits");
 environmentStates[1].revision++;Drain("revision");
 environmentStates[1].lastStatus++;Drain("status");
 environmentStates[1]=new EnvironmentState{id=1};Drain("replacement");
 peers[2]=new Peer{assignedSlot=2};Drain("join");
 peers[2]=new Peer{assignedSlot=2};Drain("reconnect");
 peers[2].admissionAttempt=Guid.NewGuid();Drain("admission");
 peers[2].originBinding++;Drain("binding");
 peers[2].recoveryRequired=true;Drain("recovery");
 peers[2].recoveryRequired=false;Drain("recovered");
 peers.Remove(2);Drain("disconnect");
 environmentStates.Clear();Tick();Check(environmentStates.pending.Count==0,"reset");
 environmentStates.Add(1,new EnvironmentState{id=1});confirmed=false;Tick();
 int before=visits;Tick();Check(visits==before,"sleep");
 Time.unscaledTime+=1;confirmed=true;Drain("retry");
 Check(flipDue.Budget(1,2,1)==1,"flip"); flipDue.Schedule(1.75f);
 Check(flipDue.Budget(1,2,1.5f)==0 && flipDue.Budget(1,2,1.8f)==1,"flip due");
 flipDue.Schedule(6.8f);flipDue.Wake();Check(flipDue.Budget(1,2,2)==1,"push");
 Console.WriteLine("PASS mutation, replacement, peer lifecycle, recovery, reset, retry and flip deadlines");
 }
}
"@
[DueTest]::new().Run()
