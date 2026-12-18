#requires -Version 7.0
# Offline only: real C#5 protocol, compatibility entries and byte validators.
# Stub the game/transport boundaries; do not load game assemblies or touch a socket.
$ErrorActionPreference='Stop'
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$c5=[Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$src=Join-Path (([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')))) src
$files=@{}
Get-ChildItem -LiteralPath $src -Recurse -File -Filter '*.cs' | ForEach-Object { $files[$_.Name]=@($files[$_.Name] | Where-Object {$_}) + $_.FullName }
$units=@{}
function Unit($name) {
    if(!$units.ContainsKey($name)){
        if($files[$name].Count -ne 1){throw "Missing/ambiguous $name"}
        $tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($files[$name][0]),$c5)
        $bad=@($tree.GetDiagnostics() | Where-Object Severity -eq Error)
        if($bad){throw ($bad -join [Environment]::NewLine)}
        $units[$name]=$tree.GetRoot()
    }
    $units[$name]
}
function FindMember($node,$name){
    $hits=@($node.Members | Where-Object { $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name })
    if($hits.Count -ne 1){throw "Missing/ambiguous $($node.Identifier).$name"}
    $hits[0]
}
function Owner($file,$name='EtgMultiplayerPlugin'){FindMember (Unit $file).Members[0] $name}
function Members($owner,[string]$names){
    $seen=@{}
    foreach($name in $names.Split(' ',[StringSplitOptions]::RemoveEmptyEntries)){
        $m=FindMember $owner $name
        if(!$seen.ContainsKey($m.SpanStart)){$m.ToString();$seen[$m.SpanStart]=$true}
    }
}
$pu=Unit EtgMultiplayerActiveEffectProtocol.cs
$flow=FindMember $pu.Members[0] ActiveItemProtocolFlow
if($pu.Members[0].Name.ToString() -cne 'EtgMultiplayer' -or $pu.Members[0].Members.Count -ne 1 -or ($flow.Modifiers.Text -join ' ') -cne 'internal sealed'){throw 'Protocol is not a standalone sealed type'}
$f=Owner EtgMultiplayerActiveEffectFeedback.cs
$tx=Owner EtgMultiplayerItemSustainedTxns.cs
$items=Owner EtgMultiplayerActiveEffects.cs
$tele=Owner EtgMultiplayerTeleporterPrototype.cs
$vs=FindMember $tx AuthorityValues
$ports='PlayerPacketAccess EconomyPacketAccess ActorPacketAccess CombatPacketAccess CompletePacketScratch PacketValidationValues'.Split(' ')
foreach($p in $ports){[void](FindMember $f $p)}
$dispatcher=Owner EtgMultiplayerPacketValidation.cs PacketValidationDispatcher
$w16=@($dispatcher.Members|ForEach-Object {$_.Identifier.ValueText})
foreach($name in $w16){
    $m=FindMember $f $name
    $callee=$m.Body.Statements[0].Expression.Expression.ToString()
    if($m.Body.Statements.Count -ne 1 -or $callee -cne ("global::EtgMultiplayer.PacketValidationDispatcher."+$name)){throw "Not the production dispatcher: $name"}
}
# Exercise the actual economy switch branch, not a test copy of its length/revision rule.
$economy=Owner EtgMultiplayerPacketEconomy.cs PacketEconomy
$sw=(FindMember $economy TryValidate).Body.Statements[0]
$case=@($sw.Sections|Where-Object {($_.Labels|ForEach-Object ToString) -ccontains 'case Port.MsgActiveItemUse:'})
if($case.Count -ne 1){throw 'Missing canonical active-item cases'}
$types=@(
    ($pu.Usings | ForEach-Object ToString)
    'using System.Collections; using System.Runtime.InteropServices; using Dungeonator;'
    (Unit EtgMultiplayerPacketValidation.cs).Members[0].ToString()
    (Unit EtgMultiplayerActiveUseLedgerCore.cs).Members[0].ToString()
    (Unit EtgMultiplayerActiveEffectRetirementRules.cs).Members[0].ToString()
    @'
namespace UnityEngine {
    public struct Vector2 { public float x,y; public Vector2(float x,float y){this.x=x;this.y=y;}
        public float sqrMagnitude {get{return x*x+y*y;}} public float magnitude {get{return (float)Math.Sqrt(sqrMagnitude);}}
        public static Vector2 operator -(Vector2 a,Vector2 b){return new Vector2(a.x-b.x,a.y-b.y);}
        public static Vector2 operator /(Vector2 a,float d){return new Vector2(a.x/d,a.y/d);}
        public static bool operator ==(Vector2 a,Vector2 b){return a.x==b.x && a.y==b.y;}
        public static bool operator !=(Vector2 a,Vector2 b){return !(a==b);}
        public override bool Equals(object o){return o is Vector2 && this==(Vector2)o;}
        public override int GetHashCode(){return x.GetHashCode()^y.GetHashCode();}
    }
    public class GameObject{} public struct Vector3{public Vector3(float x,float y,float z){}}
    public struct Quaternion{public static Quaternion identity;} public struct Color{public static Color white;}
    public static class Time{public static float unscaledTime; public static int frameCount;}
    public class Object{public static GameObject Instantiate(GameObject o,Vector3 p,Quaternion q){throw new NotSupportedException();}}
}
namespace Dungeonator { public class RoomHandler{} }
public class PlayerController{} public class PlayerItem{public int PickupObjectId,numberOfUses,CurrentRoomCooldown; public float CurrentTimeCooldown,CurrentDamageCooldown;}
public class HealPlayerItem:PlayerItem{} public class TeleporterPrototypeItem:PlayerItem{}
public class TargetedAttackPlayerItem:PlayerItem{public Explosion strikeExplosionData;} public class Explosion{public GameObject effect;}
public static class PickupObjectDatabase{public static PlayerItem item;public static PlayerItem GetById(int id){return item!=null && id==item.PickupObjectId?item:null;}}
public sealed class Pixelator{public static Pixelator Instance;public void FadeToColor(float t, Color c,bool on){throw new NotSupportedException();}}
namespace EtgMultiplayer {
'@
    $flow.ToString()
    'internal sealed class EtgMultiplayerActiveEffectsState {'
    Members (Owner EtgMultiplayerActiveEffectsState.cs EtgMultiplayerActiveEffectsState) 'activeItemPending activeItemUseSent activeUseLedger lastActiveItemRequestByProfile activeItemAnswerConfirmationsSent activeItemAckPackets activeItemAckOrder activeItemAckReclaims activeItemLate activeItemAnswers activeItemAnswerConfirmed activeItemUseInFlightBatch activeItemUseAbandoned activeItemUseUnresolved activeItemAckRejected activeItemAnswerIncarnation activeItemAnswerGeneration activeItemAnswerAcknowledgements activeItemRestoredOrdinal activeItemAnswerReacks activeItemUseDeferredAnswers activeItemUseIndeterminateAnswers activeItemPresentationFailed activeItemSummonAnnounced activeItemRoomObjectAnnounced activeItemPresentationPlayed activeItemWatermarks activeItemRetiredBits'
    '} internal sealed class CompatPickupWireMap {'
    Members (Owner EtgMultiplayerCompatWireMap.cs CompatPickupWireMap) 'toWire fromWire localGuns ToWirePickupId FromWirePickupId'
    'internal void Map(int local,int wire){toWire[local]=wire;fromWire[wire]=local;} }'
    'internal static class WireProtocol {'
    Members (Owner EtgMultiplayerProtocol.cs WireProtocol) 'Magic Revision MaxInnerPayload DatagramBudget EnvelopeSize MsgEnemyHitBatch'
    '} internal sealed class ParticipantIdentityFlow {'
    Members (Owner EtgMultiplayerIdentity.cs ParticipantIdentityFlow) 'ProtocolRevision'
    '} internal struct PeerHandle { internal int key; } internal enum SendResult { Sent }'
    'internal static class ActiveItemAuthorityFlow {'
    Members (Owner EtgMultiplayerActiveEffectAuthority.cs ActiveItemAuthorityFlow) 'TryPeerBySlot ParticipantStillHoldsSlot IsActiveItemAnswerSettled ActiveProfileHasSharedHalf'
    'internal static void ResendUnconfirmedActiveItemAnswers(EtgMultiplayerPlugin host,float now){throw new NotSupportedException();} }'
    'public partial class EtgMultiplayerPlugin {'
    Members $f 'PendingActiveItemRequest PendingActiveUseBatch ActiveItemProtocolLimits PutActiveItemFields PacketValidationValues'
    ($f.Members | Where-Object {$_.Identifier.ValueText -cmatch '^Protocol'}|ForEach-Object ToString)
    Members $f 'SendActiveItemRequest ResendLastActiveItemRequestForTest ResendActiveItemRequestForTest ActiveItemWireId ReadActiveItem BuildActiveItemRequest SendActiveItemReceipt SendActiveItemConsumerReceipt ActiveItemAckLookup RememberActiveItemAck TickActiveItemRequests HandleActiveItemAnswerConfirmation SendActiveItemUsed BuildActiveItemUsedPacket HandleActiveItemUsed MarkActiveItemRetired'
    Members $f ($w16 -join ' ')
    Members $items 'ActiveItemAnswerResendInterval ActiveProfileGoopLine ActiveItemUseDatagramSize MsgActiveItemUse ActiveItemProfileOffset ActiveItemRequestFlagsOffset ActiveItemRequestFlagsReceipt ActiveProfileEscape ActiveProfileHeal ActiveItemResultRejected ActiveItemReasonUnknownItem ActiveItemReasonProfile ActiveItemResultExecuted ActiveItemReasonNone ActiveItemReasonIndeterminate ActiveProfileDrill ActiveItemReasonDeferred ActiveProfileSummon ActiveProfileRoomObject ActiveProfileEscapeRope ActiveProfileStrike ActiveItemMaxAttempts ActiveItemGiveUpSeconds ActiveItemAckCapacityPerSlot ActiveItemRetryQuota ActiveItemReceiptRejected ActiveItemRetryInterval ActiveProfileShield ActiveItemRequestFlagsCheeseEnded ActiveProfileCheeseWheel ActiveItemHealKeyCapacity ActiveItemResendQuota MsgActiveItemUsed MsgDamageCredit activeEffectsState ActiveEffectWord'
    Members $tx 'ActiveItemAnswer AuthorityState AuthorityPeerView AuthorityPeers AuthorityParticipants AuthorityVerboseLogs AuthorityIsClient AuthoritySessionStarted AuthorityHosting AuthorityLogBoth AuthorityTrySendWorldPacketToPeer'
    'internal static class AuthorityValues {'
    Members $vs 'ActiveItemAnswerResendInterval ActiveProfileGoopLine ActiveItemUseDatagramSize MsgActiveItemUse ProtocolRevision ActiveItemProfileOffset ActiveItemRequestFlagsOffset ActiveItemRequestFlagsReceipt ActiveProfileEscape ActiveProfileHeal ActiveItemResultRejected ActiveItemReasonUnknownItem ActiveItemReasonProfile ActiveItemResultExecuted MaxPeers ActiveItemReasonNone ActiveItemReasonIndeterminate ActiveProfileDrill ActiveItemReasonDeferred ActiveProfileSummon ActiveProfileRoomObject ActiveProfileEscapeRope ActiveProfileStrike TeleporterDestinationMask TeleporterRoom'
    '} internal static class EconomyPacketAccess {'
    Members (FindMember $f EconomyPacketAccess) 'MsgActiveItemUse MsgActiveItemUsed MsgDamageCredit'
    '}'
    Members $tele 'TeleporterUse teleporterUses teleporterFlashApplied TeleporterFlash TeleporterRoom TeleporterDestinationMask'
    Members (Owner EtgMultiplayerActiveShield.cs) 'ActiveItemRequestFlagsShieldEnded'
    Members (Owner EtgMultiplayerMod.cs) 'Magic MaxPeers PacketSize'
    Members (Owner EtgMultiplayerSessionAuthorityAccess.cs) 'ProtocolRevision'
    Members (Owner EtgMultiplayerBosses.cs) 'BossRecordSize'
    Members (Owner EtgMultiplayerRooms.cs) 'RoomRecordSize'
    Members (Owner EtgMultiplayerCombat.cs) 'StatsRecordSize StatsMaxRecordsPerPacket StatsCardSize StatsSharesSize StatsMaxShares StatsShareSize StatsCardItemsSize StatsMaxCardItems StatsCardItemsTextBytes StatsCardResourceBytes IsFinite'
    Members (Owner EtgMultiplayerVitals.cs) 'VitalsRecordSize VitalsEquipBytes'
    Members (Owner EtgMultiplayerSuperhot.cs) 'MsgSuperhotReport'
    Members (Owner EtgMultiplayerEnvironmentRequests.cs) 'PacketEntry'
    'internal sealed class Peer {'
    Members (FindMember (Owner EtgMultiplayerModNetworkHeartbeat.cs) Peer) 'assignedSlot incarnationId'
    '}'
    @'
    private bool IsClient=true,sessionStarted=true,HasManualPeer=true,hosting,verboseLogs,recoveryRuntimeEnabled,ClientRecoveryBlocked;
    private byte mySlot=2; private PeerHandle manualPeer; private readonly CompatPickupWireMap pickupWireMap=new CompatPickupWireMap();
    private readonly Dictionary<PeerHandle,Peer> peers=new Dictionary<PeerHandle,Peer>(); private readonly Dictionary<Guid,Peer> participants=new Dictionary<Guid,Peer>();
    private readonly List<byte[]> sent=new List<byte[]>(); private int rollbacks;
    private sealed class DrillTransitionContext{public bool LocalEntered; public Vector2 OriginalChestPosition;}
    private readonly Dictionary<int,DrillTransitionContext> drillClientRooms=new Dictionary<int,DrillTransitionContext>();
    private uint DurableActiveItemOrdinal(){return uint.MaxValue;} private Guid EnsureLocalIncarnation(){return localId;}
    private readonly Guid localId=new Guid("00000000-0000-0000-0000-000000000099");
    private void SendWorldPacket(byte[] p,PeerHandle target){sent.Add(p);} private SendResult TrySendWorldPacketToPeer(byte[] p,PeerHandle target){sent.Add(p);return SendResult.Sent;}
    private void LogBoth(string s){} private IEnumerator ConfirmTeleporterMovement(PendingActiveItemRequest p,TeleporterUse u){throw new NotSupportedException();}
    private void StartCoroutine(IEnumerator e){throw new NotSupportedException();}
    private bool HandleActiveItemShieldEndResult(byte[] p,int i,uint n,byte k){return false;}
    private bool HandleActiveItemCheeseEndResult(byte[] p,int i,uint n,byte k){return false;}
    private void RollbackRejectedActiveItem(PendingActiveUseBatch b){rollbacks++;}
    private bool ApplyHealOnThisProcess(HealPlayerItem i,int slot,uint n){throw new NotSupportedException();}
    private bool ApplyEscapeOnThisProcess(TeleporterPrototypeItem i,Vector2 point,int slot,uint n,byte detail){throw new NotSupportedException();}
    private bool ApplyEscapeRopeOnThisProcess(Vector2 point,int slot,uint n){throw new NotSupportedException();}
'@
    'private static ulong ActiveItemHealKey(int slot,uint n){throw new NotSupportedException();}'
    @'
    private static int checks;
    private static void Check(bool ok,string name){if(!ok)throw new InvalidOperationException(name);checks++;}
    private static string Bytes(byte[] p){return BitConverter.ToString(p).Replace("-","");}
    public static int RunW2009(){
        EtgMultiplayerPlugin h=new EtgMultiplayerPlugin();
        EtgMultiplayerActiveEffectsState s=h.activeEffectsState;
        PlayerItem item=new PlayerItem{PickupObjectId=42,numberOfUses=4,CurrentRoomCooldown=1,CurrentTimeCooldown=2,CurrentDamageCooldown=3};
        PickupObjectDatabase.item=item;h.pickupWireMap.Map(42,300);Time.unscaledTime=10;
        PendingActiveItemRequest r=new PendingActiveItemRequest{itemId=42,ordinal=0x01020304u,profile=3,point=new Vector2(1.25f,-2.5f),flags=0x41,lineAimLow=0x7f,deadline=100};
        Check(r.IsActivation && r.lastDeferredAttempt==-1 && r.retryInterval==0.15f && PendingActiveItemRequest.LateCapacity==64,"initial values");
        byte flags,low;Vector2 aim;
        Check(PendingActiveItemRequest.EncodeLineAim(new Vector2(0,1),out flags,out low) && flags==0x50 && low==0,"quarter turn");
        Check(PendingActiveItemRequest.ResolveLineAim(flags,low,new Vector2(),new Vector2(),out aim) && Math.Abs(aim.y-1)<0.000001,"marked aim");
        Check(!PendingActiveItemRequest.EncodeLineAim(new Vector2(float.NaN,0),out flags,out low),"invalid aim");
        Check(!PendingActiveItemRequest.ResolveLineAim(1,0,new Vector2(10,1),new Vector2(),out aim),"invalid legacy flags");
        PendingActiveUseBatch batch=PendingActiveUseBatch.Capture(item);PendingActiveUseBatch.armed[item]=batch;
        Check(object.ReferenceEquals(batch,PendingActiveUseBatch.Begin(item)) && PendingActiveUseBatch.armed.Count==0,"take armed batch once");
        Check(batch.itemRef==item && batch.preUses==4 && batch.preRoomCooldown==1 && batch.preTimeCooldown==2 && batch.preDamageCooldown==3,"snapshot");
        PendingActiveUseBatch next=PendingActiveUseBatch.Begin(item);r.useBatch=batch;
        PendingActiveUseBatch.Supersede(new List<PendingActiveItemRequest>{r},item,next);
        batch.remainingPending=1;Check(batch.superseded && !batch.Settle(true),"no refund for superseded use");
        next.remainingPending=2;Check(!next.Settle(true) && next.Settle(true) && !next.Settle(true),"rollback once after last reject");
        r.useBatch=null;s.activeItemPending.Add(r);
        h.SendActiveItemRequest(r);
        const string request="4554474D5B0200FF2C010000040302010000A03F000020C00300417F";
        Check(h.sent.Count==1 && Bytes(h.sent[0])==request && r.attempts==1,"byte-exact original request");
        byte[] first=h.sent[0];h.ResendActiveItemRequestForTest(2,r.profile);h.ResendLastActiveItemRequestForTest(1);
        Check(h.sent.Count==4 && object.ReferenceEquals(first,h.sent[1]) && object.ReferenceEquals(first,h.sent[3]),"verbatim retransmit");
        h.ResendActiveItemRequestForTest(3,255);Check(h.sent.Count==4,"unknown retransmit profile");
        byte[] answer=h.BuildActiveItemUsedPacket(2,42,r.ordinal,r.profile,r.point,1,0);
        Check(Bytes(answer)=="4554474D5E0100FF2C010000040302010000A03F000020C003020000","byte-exact answer");
        Check(h.ActiveItemWireId(73)==-1 && h.BuildActiveItemUsedPacket(2,73,1,3,r.point,1,0)==null && h.ReadActiveItem(777)==null,"unmapped item");
        foreach(byte[] msg in new byte[][]{first,answer}){
            for(int off=0;off<=8;off++){
                byte[] arena=new byte[28+off+4];Buffer.BlockCopy(msg,0,arena,off,28);bool valid;byte op;
                Check(IsCompletePacket(arena,off,28) && TryValidatePacketRange(arena,off,28,out valid) && valid,"valid slice");
                Check(TryReadPacketOpcode(arena,off,28,out op) && op==msg[4] && TryValidatePacketShape(arena,off,28,op,out valid) && valid,"shape and opcode");
                Check(!IsCompletePacket(arena,off,27) && !IsCompletePacket(arena,off,29),"wrong length");
                arena[off+7]^=1;Check(!IsCompletePacket(arena,off,28),"wrong revision");arena[off+7]^=1;
                arena[off]^=1;Check(!IsCompletePacket(arena,off,28),"wrong magic");
            }
        }
        Check(!IsCompletePacket(null,0,28) && !IsCompletePacket(first,-1,28) && !IsCompletePacket(first,1,28) && !IsCompletePacket(first,int.MaxValue,28),"invalid ranges");
        Check(!IsCompletePacket(first,0,-1) && !IsCompletePacket(first,0,int.MaxValue),"negative or excessive length");
        byte[] snap=(byte[])typeof(ActiveUseLedgerCore).GetField("lastActiveItemRequestPacket",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).GetValue(s.activeUseLedger);
        Check(!object.ReferenceEquals(snap,first) && Bytes(snap)==request,"ledger snapshot separate from per-profile send cache");
        r.ordinal++;r.point=new Vector2(9,10);h.SendActiveItemRequest(r);byte[] second=h.sent[h.sent.Count-1];
        Check(r.attempts==2 && !object.ReferenceEquals(first,second) && Bytes(first)==request && BitConverter.ToUInt32(second,12)==r.ordinal && BitConverter.ToSingle(second,16)==9,"reuse pending object");
        byte[] preserved=(byte[])second.Clone();second[12]^=42;
        Check(Bytes(snap)==Bytes(preserved),"mutating send buffer leaves latest ledger snapshot intact");second[12]^=42;
        h.SendActiveItemReceipt(r,1);byte[] receipt=h.sent[h.sent.Count-1];
        Check(receipt[6]==1 && receipt[25]==2 && receipt[26]==0xc1 && receipt[27]==0x7f && h.ActiveItemAckLookup(2,r.ordinal)==receipt,"owner receipt");
        int count=h.sent.Count;h.SendActiveItemReceipt(r,1);Check(count==h.sent.Count && s.activeItemAnswerConfirmationsSent==1,"first ACK owns slot and ordinal");
        s.activeItemPending.Clear();
        byte[] shared=h.BuildActiveItemUsedPacket(1,42,19,1,new Vector2(9,10),1,0);
        h.HandleActiveItemUsed(shared);count=h.sent.Count;
        byte[] ack=h.ActiveItemAckLookup(1,19);
        Check(ack!=null && ack[4]==0x5b && ack[5]==2 && ack[6]==1 && ack[25]==1 && ack[26]==0x80 && s.activeUseLedger.StrikeSuppressed==1,"consumer receipt after presentation");
        h.HandleActiveItemUsed(shared);Check(h.sent.Count==count+1 && h.sent[h.sent.Count-1]==ack && s.activeItemAnswerReacks==1 && s.activeUseLedger.StrikeSuppressed==1,"re-ACK without reapplication");
        shared[26]=1;h.HandleActiveItemUsed(shared);Check(h.sent.Count==count+1 && s.activeUseLedger.UseInvalid==1 && s.activeUseLedger.StrikeSuppressed==1,"conflicting reused ordinal");
        shared[26]=0;shared[5]=5;h.HandleActiveItemUsed(shared);Check(s.activeUseLedger.UseInvalid==2 && s.activeItemAnswerReacks==1,"malformed result not settled");
        Peer owner=new Peer{assignedSlot=1,incarnationId=new Guid("00000000-0000-0000-0000-000000000001")};
        Peer consumer=new Peer{assignedSlot=2,incarnationId=new Guid("00000000-0000-0000-0000-000000000002")};
        h.peers[new PeerHandle{key=1}]=owner;h.peers[new PeerHandle{key=2}]=consumer;
        ActiveItemAnswer entry=new ActiveItemAnswer{ownerSlot=1,itemId=42,profile=1,result=1,requestPoint=new Vector2(9,10),appliedPoint=new Vector2(9,10)};
        entry.consumers.Add(1);entry.consumers.Add(2);entry.consumerIncarnations[1]=owner.incarnationId;entry.consumerIncarnations[2]=consumer.incarnationId;
        s.activeItemAnswerIncarnation[1]=owner.incarnationId;s.activeItemAnswers[owner.incarnationId]=new Dictionary<uint,ActiveItemAnswer>{{19,entry}};
        h.HandleActiveItemAnswerConfirmation(new Peer{assignedSlot=3},ack,42,19,entry.requestPoint,1,128);
        h.HandleActiveItemAnswerConfirmation(new Peer{assignedSlot=2,incarnationId=Guid.Empty},ack,42,19,entry.requestPoint,1,128);
        h.HandleActiveItemAnswerConfirmation(consumer,ack,42,19,new Vector2(9,11),1,128);
        Check(s.activeItemAckRejected==3 && entry.acked.Count==0 && !entry.confirmed,"wrong consumer, incarnation or point cannot confirm");
        h.HandleActiveItemAnswerConfirmation(consumer,ack,42,19,entry.requestPoint,1,128);
        h.HandleActiveItemAnswerConfirmation(consumer,ack,42,19,entry.requestPoint,1,128);
        Check(entry.acked.Count==1 && s.activeItemAnswerAcknowledgements==1 && !entry.confirmed,"duplicate consumer ACK");
        h.HandleActiveItemAnswerConfirmation(owner,ack,42,19,entry.requestPoint,1,128);
        Check(entry.confirmed && entry.ownerAcked && s.activeItemAnswerConfirmed==1 && s.activeItemAnswerAcknowledgements==2,"settled after both consumers");
        for(uint i=0;i<33;i++)Check(h.RememberActiveItemAck(3,i,new byte[]{(byte)i}),"bounded insertion");
        Check(h.ActiveItemAckLookup(3,0)==null && h.ActiveItemAckLookup(3,32)[0]==32 && h.ActiveItemAckLookup(1,19)==ack && s.activeItemAckReclaims==1,"evict oldest per owner only");
        return checks;
    }
'@
    'internal static class PacketWorld { internal static bool TryValidate(byte[] d,int o,int n,byte k,PacketEntry e,out bool valid){valid=false;return false;} }'
    '}'
    foreach($n in 'PacketPlayer','PacketActors','PacketSession'){
        "internal static class $n { internal static bool TryValidate(byte[] d,int o,int n,byte k,EtgMultiplayerPlugin.PacketEntry e,out bool valid){valid=false;return false;} }"
    }
    'internal static class CombatPacketRules {internal static bool TryValidate(byte[] d,int o,int n,byte k,bool w,bool s,out bool valid){valid=false;return false;}} }'
    'namespace EtgMultiplayer {using Port=EtgMultiplayerPlugin.EconomyPacketAccess;internal static class PacketEconomy {internal static bool TryValidate(byte[] data,int offset,int length,byte opcode,EtgMultiplayerPlugin.PacketEntry entry,out bool valid){switch(opcode){'
    $case[0].ToString()
    'default:valid=false;return false;}return true;}}}'
) -join [Environment]::NewLine
Add-Type -TypeDefinition $types -CompilerOptions '/langversion:5' -IgnoreWarnings -WarningAction SilentlyContinue
$count=[EtgMultiplayer.EtgMultiplayerPlugin]::RunW2009()
"PASS T3-P3-W20-09: $count runtime checks; complete C#5 flow, 16 host entries, $($w16.Count) real validator forwards. Offline only."
