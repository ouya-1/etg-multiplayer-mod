#requires -Version 7
$ErrorActionPreference='Stop'
$src = Join-Path $PSScriptRoot '../../../src'
foreach($dll in 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp'){ Add-Type -Path (Join-Path $PSHOME "$dll.dll") }
function Read-Unit([string]$unit){
    $hits=@(Get-ChildItem -LiteralPath $src -Recurse -File -Filter "EtgMultiplayer$unit.cs")
    if($hits.Count -ne 1 -or ($hits[0].Attributes -band [IO.FileAttributes]::ReparsePoint)){throw "Expected one plain source $unit"}
    [IO.File]::ReadAllText($hits[0].FullName)
}
function Members($text,$type,[string[]]$ids){
    $tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
    if($tree.ContainsDiagnostics){throw "Invalid source for $type"}
    $owner=@($tree.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $type
    })
    if($owner.Count -ne 1){throw "Expected one owner $type"}
    $emitted=[Collections.Generic.HashSet[int]]::new()
    foreach($id in $ids){
        $hit=@($owner[0].Members | Where-Object {
            if($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]){
                $_.Declaration.Variables.Identifier.ValueText -ccontains $id
            }else{$_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $id}
        })
        if($hit.Count -ne 1){throw "Expected one $type.$id"}
        if($emitted.Add($hit[0].SpanStart)){$hit[0].ToString()}
    }
}
function Part($text,$a,$b){
    $i=$text.IndexOf($a,[StringComparison]::Ordinal)
    if($i -lt 0 -or $i -ne $text.LastIndexOf($a,[StringComparison]::Ordinal)){throw "Missing or ambiguous $a"}
    $j=$text.IndexOf($b,$i+$a.Length,[StringComparison]::Ordinal)
    if($j -lt 0){throw "Missing $b"}
    $text.Substring($i,$j-$i)
}
# Keep the original receipt/flags branch boundaries and production resend owner.
$protocol=Read-Unit ActiveEffectProtocol
$lookup=Part $protocol 'Guid boundOwner;' '// A receipt echoes'
$replay=Part $protocol 'if (replayedReceipt != null)' 'bool terminal = ordinaryRejection'
$check=Part $protocol 'if (terminal && (packet[V.ActiveItemRequestFlagsOffset]' 'if (!terminal && (retired'
$authority=(Members (Read-Unit ActiveEffectAuthority) ActiveItemAuthorityFlow @(
    'ResendUnconfirmedActiveItemAnswers','SendActiveItemAnswerToConsumers'
)) -join [Environment]::NewLine
$txn=Read-Unit ItemSustainedTxns
$model=Members $txn EtgMultiplayerPlugin 'ActiveItemAnswer'
$ports=(Members $txn EtgMultiplayerPlugin @('AuthorityState','AuthorityPeerView','AuthorityPeers')) -join [Environment]::NewLine
$feedback=Read-Unit ActiveEffectFeedback
$drill=(Members $feedback EtgMultiplayerPlugin 'ProtocolDrillEntered').Replace('UnityEngine.Vector2','Vector2')
$trace=(Read-Unit ActiveItemResendTraceCore) -replace '(?s)^namespace EtgMultiplayer\s*\{(.*)\}\s*$','$1'
$ledger=Members (Read-Unit ActiveUseLedgerCore) ActiveUseLedgerCore @('activeItemUseInvalid','RecordInvalidUse','UseInvalid')
$state=Members (Read-Unit ActiveEffectsState) EtgMultiplayerActiveEffectsState @(
    'activeUseLedger','activeItemAnswerIncarnation','activeItemAnswers','activeItemAnswerGeneration',
    'activeItemResendScratch','activeItemResendTrace','activeItemResendsLeft','activeItemAckRejected',
    'activeItemAnswerReacks','activeItemAnswerResends','activeItemAnswerStaleIdentity','activeItemAnswerWouldBlock',
    'activeItemUseLastReplay','activeItemUseUnprovenReplay','activeItemUseIndeterminate','activeItemUseDuplicates',
    'activeItemUseReplays','activeItemUseInvalid'
)
$active=Read-Unit ActiveEffects
$owner=Members $active EtgMultiplayerPlugin 'activeEffectsState'
$constants=Members $active EtgMultiplayerPlugin @(
    'ActiveItemProfileOffset','ActiveItemRequestFlagsOffset','ActiveItemResendQuota','ActiveItemRequestFlagsReceipt',
    'ActiveItemResultExecuted','ActiveItemResultRejected','ActiveItemReasonIndeterminate','ActiveItemReceiptRejected',
    'ActiveItemAnswerResendInterval','ActiveItemAnswerCapacityPerSlot','ActiveProfileHeal','ActiveProfileGoopLine','ActiveProfileDrill','ActiveProfileCorpseBlast','CorpseBlastRequestShoot'
)
$values=Members $txn AuthorityValues @(
    'ActiveItemProfileOffset','ActiveItemRequestFlagsOffset','ActiveItemRequestFlagsReceipt','ActiveItemResultExecuted',
    'ActiveItemResultRejected','ActiveItemReasonIndeterminate','ActiveItemAnswerResendInterval','ActiveProfileGoopLine','ActiveProfileDrill'
)
$limits=Members $feedback ActiveItemProtocolLimits 'ActiveItemReceiptRejected'
Add-Type -CompilerOptions '/langversion:5','/nowarn:0649' -TypeDefinition @"
using System;
using System.Collections.Generic;
using PeerHandle=System.Int32;
using EtgMultiplayerPlugin=R38B;
using V=R38B.AuthorityValues;
using Limits=R38B.ActiveItemProtocolLimits;
public class R38B {
 internal struct Vector2 {
    public float x,y;
    public Vector2(float x,float y){this.x=x;this.y=y;}
    public static bool operator ==(Vector2 a, Vector2 b){return a.x==b.x && a.y==b.y;}
    public static bool operator !=(Vector2 a, Vector2 b){return !(a==b);}
    public override bool Equals(object obj){return obj is Vector2 && this==(Vector2)obj;}
    public override int GetHashCode(){return x.GetHashCode() ^ y.GetHashCode();}
 }
 $($constants -join [Environment]::NewLine)
 internal static class AuthorityValues { $($values -join [Environment]::NewLine) }
 internal static class ActiveItemProtocolLimits { $limits }
 internal static class Time { public static int frameCount; public static float unscaledTime; }
 internal class PlayerItem {}
 $model
 internal class Peer { public int assignedSlot=1; public Guid incarnationId; }
 internal enum SendResult {Sent,BufferConsumed,WouldBlock}
 class DrillTransitionContext {public bool LocalEntered=true;public Vector2 OriginalChestPosition;}
 class Pending {public byte flags=CorpseBlastRequestShoot,lineAimLow;}
 Dictionary<int,DrillTransitionContext> drillClientRooms=new Dictionary<int,DrillTransitionContext>();
 Dictionary<int,Peer> peers=new Dictionary<int,Peer>();
 internal sealed class ActiveUseLedgerCore { $($ledger -join [Environment]::NewLine) }
 $trace
 internal sealed class EtgMultiplayerActiveEffectsState { $($state -join [Environment]::NewLine) }
 $owner
 $ports
 $drill
 bool verboseLogs,HasManualPeer=true,ordinaryRejection,oldOwnResult;
 int found,applied,checks;
 internal bool AuthorityVerboseLogs { get { return verboseLogs; } }
 internal bool ProtocolHasHost { get { return HasManualPeer; } }
 internal void AuthorityLogBoth(string s){throw new Exception(s);}
 internal void ProtocolSendToHost(byte[] p){}
 internal SendResult AuthorityTrySendWorldPacketToPeer(byte[] p,int peer){
    return Time.frameCount%2==0?SendResult.Sent:SendResult.WouldBlock;
 }
 internal static class ActiveItemAuthorityFlow {
    $authority
 }
 void Lookup(Guid incarnation,int ownerSlot,uint ordinal){
 R38B host=this; var state=AuthorityState;
 $lookup
 found++;
 }
 void Replay(byte[] packet, byte[] replayedReceipt){
 R38B host=this; var state=AuthorityState;
 byte profile=packet[24];int wireId=0;uint ordinal=1;float x=0,y=0;
 if(packet[25]>0){
 $replay
 applied++;
 }
 void Match(byte[] packet,Pending pending){
 bool terminal=true;byte profile=packet[24];
 $check
 checks++;
 }
 public static long Run(){
 var h=new R38B();Guid a=Guid.NewGuid(),b=Guid.NewGuid();
 var ans=new ActiveItemAnswer{ownerSlot=1,packet=new byte[28]};
 ans.consumers.Add(1);ans.consumerIncarnations[1]=a;
 h.peers[1]=new Peer{incarnationId=a};
 h.AuthorityState.activeItemAnswerIncarnation[1]=a;
 h.AuthorityState.activeItemAnswers[a]=new Dictionary<uint,ActiveItemAnswer>{{1,ans}};
 byte[] p=ans.packet,ack=new byte[28];
 p[5]=ack[6]=1;p[24]=ack[24]=ActiveProfileDrill;p[25]=ack[25]=1;ack[26]=128;
 h.Replay(p,null);
 if(h.applied!=0)throw new Exception("entry gate");
 h.drillClientRooms[1]=new DrillTransitionContext();
 h.Replay(p,null);h.drillClientRooms.Clear();
 if(h.applied!=1)throw new Exception("local entry");
 // A receipt from the previous floor must not confirm a new generation.
 h.AuthorityState.activeItemAnswerGeneration=1;h.Lookup(a,1,1);
 if(h.AuthorityState.activeItemAckRejected!=1 || h.found!=0)throw new Exception("generation fence");
 ans.generation=1;
 var pending=new Pending();
 byte[] corpse=new byte[28],receipt=new byte[28];
 corpse[5]=receipt[6]=1;corpse[24]=receipt[24]=ActiveProfileCorpseBlast;
 corpse[25]=receipt[25]=1;receipt[26]=ActiveItemRequestFlagsReceipt|CorpseBlastRequestShoot;
 long start=0;
 for(int i=0;i<11000;i++){
    if(i==1000)start=GC.GetAllocatedBytesForCurrentThread();
    Time.frameCount=i;Time.unscaledTime=i;
    h.AuthorityState.activeItemResendsLeft.BeginFrame();
    ActiveItemAuthorityFlow.ResendUnconfirmedActiveItemAnswers(h,i);
    h.Lookup(b,1,1);h.Lookup(a,1,1);
    h.Replay(p,ack);
    corpse[26]=0;h.Match(corpse,pending);h.Replay(corpse,receipt);
    corpse[26]=CorpseBlastRequestShoot;h.Match(corpse,pending);h.Replay(corpse,receipt);
 }
 long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
 if(h.AuthorityState.activeItemAckRejected!=11001||h.found!=11000||h.AuthorityState.activeItemAnswers.Count!=1)throw new Exception("binding");
 if(h.AuthorityState.activeItemAnswerReacks!=22000||h.AuthorityState.activeItemUseInvalid!=11000||h.applied!=1||h.checks!=11000)throw new Exception("receipt");
 if(h.AuthorityState.activeItemAnswerWouldBlock!=5500||h.AuthorityState.activeItemAnswerResends!=5500||bytes!=0)throw new Exception("retry bytes="+bytes);
 return bytes;
 }
}
"@
"PASS R38B binding, drill, flags, scheduled retry; 10000 iterations; $([R38B]::Run()) B; 0 failures"
