#requires -Version 7
# Offline only: actual C#5 owner, wire codec and ticket-relevant product branches.
$ErrorActionPreference = 'Stop'
$root = Join-Path ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))) 'src'
$dir = 'Gameplay/ItemsAndOther/Goop'
$owner = "$dir/EtgMultiplayerGoopBaselineReceiptCore.cs"
$refs = @('System.Linq','System.Runtime','System.Collections.Immutable',
    [Microsoft.CodeAnalysis.SyntaxTree].Assembly.Location,
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree].Assembly.Location)
Add-Type -ReferencedAssemblies $refs -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class W410Audit
{
    static readonly string[] Fields = {"hostGoopBaselineId","clientGoopBaselineNewestId","goopBaselineAppliedReceipt"};
    static SyntaxNode Parse(string s) { return CSharpSyntaxTree.ParseText(s, new CSharpParseOptions(LanguageVersion.CSharp5)).GetRoot(); }
    static string Tokens(SyntaxNode node) { return String.Concat(node.DescendantTokens().Select(t => t.Text)); }
    public static void Scan(string source, bool owner)
    {
        var root = Parse(source);
        foreach (var t in root.DescendantTokens())
        {
            if (!t.IsKind(SyntaxKind.IdentifierToken) || !Fields.Contains(t.ValueText)) continue;
            var type = t.Parent.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault();
            if (!owner || type == null || type.Identifier.ValueText != "GoopBaselineReceiptCore" ||
                t.Parent.Ancestors().OfType<ArgumentSyntax>().Any(a => a.RefKindKeyword.RawKind != 0))
                throw new Exception("raw access " + t.ValueText + " at " + t.GetLocation().GetLineSpan());
        }
        if (!owner) return;
        var core = root.DescendantNodes().OfType<ClassDeclarationSyntax>().Single();
        var decl = core.Members.OfType<FieldDeclarationSyntax>().ToArray();
        if (decl.Length != 3 || decl.Any(x => x.Modifiers.ToString() != "private") ||
            !decl.SelectMany(f=>f.Declaration.Variables).Select(v=>v.Identifier.ValueText).OrderBy(x=>x)
                .SequenceEqual(Fields.OrderBy(x=>x))) throw new Exception("target declarations");
        var value = core.Members.OfType<StructDeclarationSyntax>().Single();
        if (value.Members.OfType<FieldDeclarationSyntax>().Any(f=>!f.Modifiers.Any(SyntaxKind.ReadOnlyKeyword) ||
            !(new[]{"uint","int","ushort","byte"}).Contains(Tokens(f.Declaration.Type)))) throw new Exception("mutable receipt");
    }
    static MethodDeclarationSyntax Method(SyntaxNode r,string n) {
        return r.DescendantNodes().OfType<MethodDeclarationSyntax>().Single(m=>m.Identifier.ValueText==n);
    }
    static void Order(MethodDeclarationSyntax m, params string[] parts) {
        var source=Tokens(m.Body); int pos=0;
        foreach(string p in parts) {
            int i=source.IndexOf(p,pos,StringComparison.Ordinal); if(i<0)throw new Exception(m.Identifier+": "+p);
            pos=i+p.Length;
        }
    }
    public static string Project(string baseText,string goopText)
    {
        var b=Parse(baseText); var g=Parse(goopText);
        var owner=b.DescendantNodes().OfType<FieldDeclarationSyntax>().Single(f=>f.Declaration.Variables.Any(v=>v.Identifier.ValueText=="baselineReceipts"));
        if(Tokens(owner)!="privatereadonlyGoopBaselineReceiptCorebaselineReceipts=newGoopBaselineReceiptCore();") throw new Exception("owner binding");
        Order(Method(b,"StartGoopCutJob"),"goopBaselineServedAt=now;","goopCutStage=GoopCutStageCollect;","goopCutId=baselineReceipts.OpenHostCut();","goopCutFloor=GoopTransferFloor;","BeginGoopCutStaging();");
        Order(Method(g,"ClearGoopBaselineFloorState"),"ClearGoopBaselineSender();","AbandonGoopBaselineAssembly();","baselineReceipts.ClearClientFloor();","clientGoopBaselineVerifiedIds.Clear();","baselineReceipts.ForgetApplied();","goopBaselineSentAggregates.Clear();","goopBaselineSentOrder.Clear();");
        Order(Method(g,"ResetGoopWireSession"),"goopState.Capture.ResetOpIds();","goopState.appliedGoopOpOrder.Clear();","baselineReceipts.ResetHostSession();","goopState.Capture.ResetWireSequences();","baselineReceipts.ForgetApplied();","goopState.Capture.ForgetLiveSequence();");
        var m=Method(b,"GoopBaselineReportStep");
        var reject=m.Body.Statements.OfType<IfStatementSyntax>().Single(i=>Tokens(i.Condition)=="!claimInstalled");
        var body=((BlockSyntax)reject.Statement).Statements;
        var refusal=body.SkipWhile(s=>!Tokens(s).StartsWith("uintrefusedBaselineId=")).ToArray();
        if(refusal.Length!=7 || Tokens(refusal.Last())!="return;")throw new Exception("refusal projection boundary");
        var success=m.Body.Statements.SkipWhile(s=>!Tokens(s).Contains("newGoopBaselineReceiptCore.AppliedReceipt("))
            .TakeWhile(s=>!Tokens(s).StartsWith("goopState.Capture.ResetRepairStalls(")).ToArray();
        if(success.Length==0 || Tokens(success.Last())!="PublishGoopBaselineCut(clientGoopBaselineOpCut);")throw new Exception("success projection boundary");
        Order(m,"if(!claimInstalled)","QueueOrSendGoopBaselineRefusal(","AbandonGoopBaselineAssembly();","RequestGoopBaseline(","return;","TrySendWorldPacketToPeer(","baselineReceipts.RecordApplied(","goopBaselineAppliedPeer=manualPeer;","goopBaselineAppliedEpoch=(uint)sessionEpoch;","goopBaselineReplyAt=","goopBaselineAppliedReports++;","PublishGoopBaselineCut(","MarkGoopBaselineVerified(");
        var ledger=b.DescendantNodes().OfType<StructDeclarationSyntax>().Single(t=>t.Identifier.ValueText=="GoopBaselineInstallation");
        var budget=b.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(t=>t.Identifier.ValueText=="GoopBaselineBudgetMath");
        var replies=b.DescendantNodes().OfType<FieldDeclarationSyntax>().Single(f=>f.Declaration.Variables.Any(v=>v.Identifier.ValueText=="goopBaselineReplyBuffers"));
        return ledger.ToString()+"\n"+budget.ToString()+"\n"+owner.ToString()+"\n"+replies.ToString()+"\n"+string.Join("\n",new[]{"HandleGoopBaselineBegin","HandleGoopBaselineEnd","ClearPendingGoopBaselineRefusal","QueueOrSendGoopBaselineRefusal","FlushPendingGoopBaselineRefusal"}.Select(n=>Method(b,n).ToString()))+
            "\n"+Method(g,"ClearGoopBaselineFloorState")+"\n"+Method(g,"ResetGoopWireSession")+
            "\nvoid Report(bool claimInstalled) { if(!claimInstalled){\n"+string.Join("\n",refusal.Select(s=>s.ToString()))+
            "}\n"+string.Join("\n",success.Select(s=>s.ToString()))+"}";
    }
}
'@
$files = @(Get-ChildItem -LiteralPath $root -Filter '*.cs' -Recurse -Force -File)
foreach ($f in $files) {
    $rel = [IO.Path]::GetRelativePath($root,$f.FullName).Replace('\','/')
    [W410Audit]::Scan([IO.File]::ReadAllText($f.FullName),$rel -ceq $owner)
}
$negatives = @('other.hostGoopBaselineId++;','F(ref this.clientGoopBaselineNewestId);','F(out this.goopBaselineAppliedReceipt);','a.goopBaselineAppliedReceipt[1]=3;')
foreach ($n in $negatives) {
    $caught=$false
    try { [W410Audit]::Scan("class Outside { void M() { $n } }",$false) } catch { if($_.Exception.ToString() -notlike '*raw access*'){ throw }; $caught=$true }
    if (!$caught) { throw "missed mutation: $n" }
}
function Src([string]$rel) { [IO.File]::ReadAllText((Join-Path $root $rel)) }
$projection = [W410Audit]::Project((Src "$dir/EtgMultiplayerGoopBaseline.cs"),(Src "$dir/EtgMultiplayerGoop.cs"))
$fixture = @'
namespace EtgMultiplayer {
using System;
using System.Collections.Generic;
public class W410Probe {
    /*PROJECTION*/
    const byte ProtocolRevision=255, GoopBaselinePhaseInstalling=3, GoopBaselinePhaseCommitting=4,
        GoopBaselinePhaseAwaitingEnd=2,GoopBaselinePhaseAwaitingParts=1;
    const int GoopBaselineInstallCellsPerFrame=192;
    const float GoopReplayRequestSeconds=.5f;
    static class BaselineTransferTracker { internal const int MaxEndProbes=4; }
    static class Time { internal static float unscaledTime; }
    static class BraveTime { internal static float ScaledTimeSinceStartup; }
    class Goop {
        internal Goop Capture {get{return this;}} internal Goop Repair {get{return this;}} internal Goop goopClock {get{return this;}}
        internal bool goopBaselineRequested=false; internal ulong AppliedGoopOpPrefix=0;
        internal List<int> goopDefinitions=new List<int>(),appliedGoopOpIds=new List<int>(),appliedGoopOpOrder=new List<int>();
        internal float AgeSince(uint t){return 0;} internal void AcceptBegin(){goopBaselineRequested=false;}
        internal void ResetOpIds(){} internal void ResetWireSequences(){} internal void ForgetLiveSequence(){} internal void DiscardResidual(){}
    }
    readonly Goop goopState=new Goop();
    List<uint> clientGoopBaselineVerifiedIds=new List<uint>(),clientGoopBaselineParts=new List<uint>(),goopChunkInboundQueue=new List<uint>(),
        goopBaselineSentAggregates=new List<uint>(),goopBaselineSentOrder=new List<uint>();
    int myFloor=2,manualPeer=8,sessionEpoch=3,goopBaselineAppliedPeer,clientGoopBaselineFloor,clientGoopBaselineChunks,
        goopBaselineInstallStallLogged=0,GoopInstallQueued=0,goopBaselineShapeRejects,goopBaselineRepeatsIgnored,goopBaselineBackpressureRejects,
        goopBaselineStaleDrops,goopBaselineAppliedReports,goopBaselineApplied,goopBaselineRefusedReports;
    GoopBaselineInstallation installation;
    uint clientGoopBaselineId,clientGoopBaselineBeginTick,clientGoopBaselineSnapshotTick,clientGoopBaselineDecodedCells,clientGoopBaselineHash,
        clientGoopBaselineReceivedCells,goopBaselineKeepForId,pendingGoopBaselineEndId,goopBaselineAppliedEpoch,pendingGoopBaselineRefuseId,pendingGoopBaselineRefuseHash;
    ushort pendingGoopBaselineRefuseFloor;
    ulong clientGoopBaselineOpCut,clientGoopBaselineDefinitionHash;
    float clientGoopBaselineSampleAt,clientGoopBaselineAt,clientGoopBaselineExtraAge,goopBaselineProgressAt,goopBaselineReplyAt;
    bool IsClient=true,HasManualPeer=true,sessionStarted=true,ready=true,goopBaselineClaimRefused;
    byte[] pendingGoopBaselineEndPacket; byte clientGoopBaselinePhase; object goopBaselineKeep;
    enum SendResult {Sent,BufferConsumed,WouldBlock,NotConnected,Failed}
    SendResult outcome=SendResult.Sent;
    int sent,published, refused, requests;
    byte[] sentPacket;
    void GoopBaselineReleaseClaim(){} void ClearGoopChunkInboundQueue(){} void ResetGoopBaselineInstallLedger(){} void LogBoth(string s){}
    ulong GoopDefinitionTableFingerprint(){return 9;} void RequestGoopReplay(string s){}
    void ClearGoopBaselineSender(){} void AbandonGoopBaselineAssembly(){clientGoopBaselineId=0;}
    bool IsWorldSessionEnvelopeReady(){return ready;} uint ReadGoopBaselineId(byte[] p){return GoopWire.ReadUInt32(p,6);}
    void ProcessGoopBaselineEndNow(byte[] p){}
    void SendWorldPacket(byte[] p,int peer) {
        Check(baselineReceipts.LastApplied.HasValue && peer==goopBaselineAppliedPeer &&
            (uint)sessionEpoch==goopBaselineAppliedEpoch && goopBaselineReplyAt>Time.unscaledTime,"send after metadata");
        sent++; sentPacket=p;
    }
    SendResult TrySendWorldPacketToPeer(byte[] packet,int peer) {
        if(GoopWire.ReadInt32(packet,12)==-1) refused++;
        else {
            Check(!baselineReceipts.LastApplied.HasValue && manualPeer==peer,"first offer precedes receipt");
            if(outcome==SendResult.Sent || outcome==SendResult.BufferConsumed){ sent++;sentPacket=packet; }
        }
        return outcome;
    }
    void PublishGoopBaselineCut(ulong cut){Check(sent>0 && goopBaselineAppliedReports>0 && baselineReceipts.LastApplied.HasValue,"publish after send"); published++;}
    void RequestGoopBaseline(string reason){Check(goopBaselineClaimRefused || reason=="baseline-report","refusal or report failure before request");requests++;}
    static int checks; static void Check(bool ok,string label){if(!ok)throw new Exception(label);checks++;}
    void Begin(uint id,uint tick=17,ulong def=9,int chunks=0,ulong cut=0) {
        HandleGoopBaselineBegin(GoopWire.BuildBaselineBegin(id,tick,chunks,def,chunks,ProtocolRevision,cut));
    }
    void Test(){
        var a=baselineReceipts; var b=new W410Probe().baselineReceipts;
        Check(a.HostCutId==0 && a.NewestClientId==0 && !a.LastApplied.HasValue,"defaults");
        Check(a.OpenHostCut()==1 && a.OpenHostCut()==2 && a.HostCutId==2,"pre-increment");
        a.RecordApplied(new GoopBaselineReceiptCore.AppliedReceipt(7,2,31,42,255));
        Begin(8,17,8); Check(a.NewestClientId==0 && a.LastApplied.HasValue,"rejected definition keeps receipt");
        Begin(8,17,9,1); Check(a.NewestClientId==0 && a.LastApplied.HasValue,"missing table");
        Begin(8); Check(a.NewestClientId==8 && !a.LastApplied.HasValue,"accepted replaces");
        a.RecordApplied(new GoopBaselineReceiptCore.AppliedReceipt(8,2,13,42,255));
        Begin(7); Check(a.NewestClientId==8 && a.LastApplied.HasValue && goopBaselineStaleDrops==1,"stale");
        Begin(8); Check(a.LastApplied.HasValue,"duplicate does not clear");
        Begin(8,19);Check(a.LastApplied.HasValue && a.NewestClientId==8,"changed shape");
        GoopInstallQueued=2000; Begin(9); Check(a.NewestClientId==8 && a.LastApplied.HasValue,"backpressure");
        GoopInstallQueued=0; BraveTime.ScaledTimeSinceStartup=3; Begin(9);
        Check(a.NewestClientId==9 && !a.LastApplied.HasValue && clientGoopBaselineSampleAt==3,"accepted first stamp");
        clientGoopBaselinePhase=GoopBaselinePhaseInstalling; goopBaselineInstallStallLogged=1;
        BraveTime.ScaledTimeSinceStartup=5; Begin(9); Check(clientGoopBaselineSampleAt==3,"retry keeps stamp");
        clientGoopBaselineHash=42;
        installation=new GoopBaselineInstallation(9,13,0);
        long cap;
        installation.RecordBatch(13,13); installation.Covered=13;
        Check(installation.Installed(9,9,13,out cap) && !installation.Installed(8,9,13,out cap)
            && !installation.Installed(9,8,13,out cap),"assembly, claim and install identity");
        installation.MissingManager=true;
        Check(!installation.Installed(9,9,13,out cap),"missing manager rejects complete count");
        installation.MissingManager=false;
        foreach(var error in new[]{SendResult.NotConnected,SendResult.Failed}) {
            var failed=new W410Probe { installation=installation,clientGoopBaselineId=9,clientGoopBaselineHash=42,outcome=error };
            failed.Report(true);
            Check(failed.sent==0 && failed.published==0 && !failed.baselineReceipts.LastApplied.HasValue
                && failed.clientGoopBaselineId==0 && failed.requests==1 && failed.goopBaselineAppliedReports==0,"failed offer returns to repair");
        }
        outcome=SendResult.WouldBlock; Report(true);
        Check(sent==0 && published==0 && !a.LastApplied.HasValue && clientGoopBaselineId==9 && requests==0,"backpressure holds report");
        outcome=SendResult.Sent; Report(true);
        Check(published==1 && sent==1 && goopBaselineReplyBuffers.Count==4 && a.LastApplied.HasValue,"applied");
        var expected=GoopWire.BuildBaselineApplied(9,2,13,42,255);
        Check(System.Linq.Enumerable.SequenceEqual(expected,sentPacket),"first wire");
        sentPacket[6]=0; clientGoopBaselineId=0;
        var end=GoopWire.BuildBaselineEnd(9,42,255);
        Time.unscaledTime=.49f; HandleGoopBaselineEnd(end); Check(sent==1,"before retry");
        Time.unscaledTime=.5f;
        HandleGoopBaselineEnd(GoopWire.BuildBaselineEnd(9,41,255)); HandleGoopBaselineEnd(GoopWire.BuildBaselineEnd(8,42,255));
        myFloor=3; HandleGoopBaselineEnd(end); myFloor=2; manualPeer++; HandleGoopBaselineEnd(end); manualPeer--;
        sessionEpoch++; HandleGoopBaselineEnd(end); sessionEpoch--; ready=false; HandleGoopBaselineEnd(end); ready=true;
        Check(sent==1 && goopBaselineReplyBuffers.Count==4,"rejected Ends consume nothing");
        HandleGoopBaselineEnd(end); Check(sent==2 && published==1 && goopBaselineReplyBuffers.Count==3 &&
            System.Linq.Enumerable.SequenceEqual(expected,sentPacket),"exact deadline, no mutable alias, no republish");
        clientGoopBaselineId=10; clientGoopBaselineHash=43; outcome=SendResult.WouldBlock;
        Report(false); Check(refused==1 && requests==1 && published==1 && pendingGoopBaselineRefuseId==10 && a.LastApplied.HasValue,"blocked refusal preserves applied");
        ready=false; FlushPendingGoopBaselineRefusal();Check(refused==1 && a.LastApplied.HasValue,"unready hold");
        ready=true; outcome=SendResult.BufferConsumed; FlushPendingGoopBaselineRefusal();
        Check(refused==2 && pendingGoopBaselineRefuseId==0 && !a.LastApplied.HasValue && goopBaselineRefusedReports==1,"clear after refusal");
        a.RecordApplied(new GoopBaselineReceiptCore.AppliedReceipt(9,2,13,42,255)); ClearGoopBaselineFloorState();
        Check(a.NewestClientId==0 && !a.LastApplied.HasValue && a.HostCutId==2,"floor only");
        a.AcceptBegin(32); a.RecordApplied(new GoopBaselineReceiptCore.AppliedReceipt(32,2,5,3,255)); ResetGoopWireSession();
        Check(a.HostCutId==0 && !a.LastApplied.HasValue && a.NewestClientId==32 && a.OpenHostCut()==1,"wire session only");
        Check(b.HostCutId==0 && b.NewestClientId==0 && !b.LastApplied.HasValue,"isolated");
        byte[] previous=sentPacket;
        var oldSpares=new HashSet<byte[]>(goopBaselineReplyBuffers);
        Check(goopBaselineReplyBuffers.Count==3 && oldSpares.Count==3 && !oldSpares.Contains(previous),"old round has three unsent slots");
        int beforeNew=sent;
        clientGoopBaselineId=33; clientGoopBaselineHash=71; installation=new GoopBaselineInstallation(33,27,0);
        Report(true);
        var next=GoopWire.BuildBaselineApplied(33,2,27,71,255);
        Check(goopBaselineReplyBuffers.Count==4 && !Object.ReferenceEquals(previous,sentPacket) &&
            System.Linq.Enumerable.SequenceEqual(expected,previous) && System.Linq.Enumerable.SequenceEqual(next,sentPacket),"new install replenishes only unused capacity");
        Check(sent==beforeNew+1 && published==2 && !oldSpares.Contains(sentPacket),"new installation sends the first fresh slot");
        var newPackets=new HashSet<byte[]>{sentPacket};
        clientGoopBaselineId=0; Time.unscaledTime+=1;
        float retryAt=goopBaselineReplyAt;
        HandleGoopBaselineEnd(end);
        Check(sent==beforeNew+1 && goopBaselineReplyBuffers.Count==4 && goopBaselineReplyAt==retryAt,
            "old End sends nothing and spends neither a slot nor the retry deadline");
        var newEnd=GoopWire.BuildBaselineEnd(33,71,255);
        HandleGoopBaselineEnd(newEnd);
        Check(goopBaselineReplyBuffers.Count==3 && System.Linq.Enumerable.SequenceEqual(next,sentPacket),"spare buffer uses new snapshot");
        Check(sent==beforeNew+2 && !Object.ReferenceEquals(previous,sentPacket) && newPackets.Add(sentPacket)
            && !oldSpares.Contains(sentPacket) && oldSpares.SetEquals(goopBaselineReplyBuffers),"first retry uses the second fresh slot and keeps old unsent slots");
        for(int remaining=3; remaining>0; remaining--){
            Time.unscaledTime+=1;
            HandleGoopBaselineEnd(newEnd);
            Check(sent==beforeNew+6-remaining && goopBaselineReplyBuffers.Count==remaining-1 &&
                oldSpares.Contains(sentPacket) && newPackets.Add(sentPacket) &&
                System.Linq.Enumerable.SequenceEqual(next,sentPacket),"each remaining retry sends the new snapshot from a distinct unsent slot");
        }
        Time.unscaledTime+=1;
        HandleGoopBaselineEnd(newEnd);
        Check(sent==beforeNew+5 && published==2 && goopBaselineReplyBuffers.Count==0,"extra valid End cannot send after exhaustion");
        Check(newPackets.Count==5 && !newPackets.Contains(previous) &&
            System.Linq.Enumerable.SequenceEqual(expected,previous) &&
            System.Linq.Enumerable.All(newPackets,p=>System.Linq.Enumerable.SequenceEqual(next,p)),
            "all new packets retain the new snapshot and the old sent packet is untouched");
        typeof(GoopBaselineReceiptCore).GetField("hostGoopBaselineId",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).SetValue(a,uint.MaxValue);
        Check(a.OpenHostCut()==0 && a.OpenHostCut()==1,"original uint wrap");
    }
    public static int Run(){checks=0; new W410Probe().Test();return checks;}
}}
'@
$code = (Src 'Networking/EtgMultiplayerGoopWire.cs') + [Environment]::NewLine + (Src $owner) + [Environment]::NewLine + $fixture.Replace('/*PROJECTION*/',$projection)
Add-Type -CompilerOptions '/langversion:5','/nowarn:0414,0649' -TypeDefinition $code
$n = [EtgMultiplayer.W410Probe]::Run()
"PASS T3-P2-W4-10 src=$($files.Count) fields=3 externalWrites=0 refOut=0 mutableEscapes=0 negatives=$($negatives.Count) C#5 checks=$n"
