#requires -Version 7.0
# Offline only: parse the host and exercise the real policy, journal and codec in memory.
$ErrorActionPreference='Stop'
$world=Join-Path ((Join-Path $PSScriptRoot '../../..')) 'src/World'
function ReadSrc($n){[IO.File]::ReadAllText((Join-Path $world $n))}
$p=ReadSrc EtgMultiplayerNpcTradeAdmission.cs
$h=ReadSrc EtgMultiplayerNpcTalkAdmission.cs
if($p -match 'EtgMultiplayerPlugin|UnityEngine|Harmony' -or $p -notmatch 'internal static class NpcTradeAdmissionPolicy'){throw 'policy boundary'}
foreach($s in 'class NpcTradeAction : INpcTradeResumeIdentity','npcTradeActions.ContainsKey(entry)','BeginSubmission(ref pending.submitted)','NpcTradeActionCurrent(pending, true) && ResolveNpcService(request) == pending.service','NpcTradeAdmissionPolicy.SameGun(action.player.CurrentGun, pending.gun)','NpcTradeAdmissionPolicy.UniqueCandidate(trade, kind, reusable, found != null)','NpcTradeAdmissionPolicy.InRange(trade, position.x, position.y)','NpcTradeAdmissionPolicy.MuncherKind(muncher.RequiredNumberOfGuns)','kind = 3; reusable = true','ReferenceEquals(pending.inventory, action.player.inventory)','ReferenceEquals(pending.talk.TalkingPlayer, action.player)','ReferenceEquals(action.owner, pending.service)','PersistLocalNpcTrades,'){
 if(!$h.Contains($s)){throw "host lost: $s"}
}
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$opt=[Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
foreach($unit in @($p,$h)){ $errors=@([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($unit,$opt).GetDiagnostics() | Where-Object Severity -eq Error); if($errors){throw ($errors -join '; ')} }
$c=(ReadSrc NpcTradeLedger.cs) -replace '(?m)^using [^;]+;\r?$',''
$j=(ReadSrc EtgMultiplayerNpcTradeJournalManager.cs) -replace '(?m)^using [^;]+;\r?$',''
$sample=@'
namespace EtgMultiplayer {
 internal sealed class CompatPickupWireMap {}
 public static class AdmissionTest {
  static void Check(bool ok,string what){if(!ok)throw new Exception(what);}
  static NpcTrade Make(){return new NpcTrade { id=Guid.NewGuid(), host=Guid.NewGuid(), branch=Guid.NewGuid(),
   participant=Guid.NewGuid(), service=Guid.NewGuid(), floor=1,epoch=1,kind=1,x=4,y=8 }; }
  static void RunCase(bool stale,bool changed,bool duplicate,bool client) {
   NpcTradeJournalManager j=new NpcTradeJournalManager(); NpcTrade q=Make(); object gun=new object(), current=changed?new object():gun;
   int published=0,dispatch=0,persisted=0,captured=0,inventoryMutations=0;
   bool started=false;
   for(int repeat=0;repeat<2;repeat++){
    if(!NpcTradeAdmissionPolicy.BeginSubmission(ref started))continue;
    NpcTradeAdmissionPolicy.Submit(j,q,client,delegate {captured++;return new byte[]{1};},delegate(byte[] b){return true;},
     delegate{return 0;},delegate{
      if(stale)j.RecordChange();
      bool found=false;
      for(int i=0;i<(duplicate?2:1);i++){if(!NpcTradeAdmissionPolicy.UniqueCandidate(q,1,false,found))return false;found=true;}
      return NpcTradeAdmissionPolicy.SameGun(current,gun);
     },delegate(Guid id){published++;},delegate{persisted++;return true;},
     delegate(Guid id){dispatch++;},delegate(Guid id){dispatch++;inventoryMutations++;});
   }
   bool accepted=!(stale||changed||duplicate);
   Check(captured==1 && published==(accepted?1:0) && dispatch==(accepted?1:0),"capture/approve/dispatch");
   Check(persisted==(accepted&&client?1:0) && j.Count==(accepted&&client?1:0),"publish/persist");
   Check(inventoryMutations==(accepted&&!client?1:0),"inventory effect before authorization");
  }
  public static void Run(){NpcTrade q=Make();
   Check(NpcTradeAdmissionPolicy.MuncherKind(2)==1 && NpcTradeAdmissionPolicy.MuncherKind(1)==2,"kind");
   Check(NpcTradeAdmissionPolicy.InRange(q,4.0625f,7.9375f) && !NpcTradeAdmissionPolicy.InRange(q,4.06251f,8)
      && !NpcTradeAdmissionPolicy.InRange(q,4,7.93749f),"axis tolerance");
   foreach(bool client in new bool[]{false,true}){RunCase(false,false,false,client);RunCase(true,false,false,client);
    RunCase(false,true,false,client);RunCase(false,false,true,client);}
  }
 }
}
'@
$headers="using System;`nusing System.Collections.Generic;`nusing System.IO;`n"
$policyBody=$p -replace '(?m)^using [^;]+;\r?$',''
Add-Type -TypeDefinition ($headers+$policyBody+$c+$j+$sample) -Language CSharp -CompilerOptions '/langversion:5','/nowarn:0649'
[EtgMultiplayer.AdmissionTest]::Run()
'PASS W17-05: eight client/host positive and negative submit paths, one-shot capture, service uniqueness, gun identity, stale generation, tolerance, and C#5.'
