#requires -Version 7.0
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
$names=@('settlementPending','settlementFinalized','settlementVisible','nativeDeathPageOwnsSettlement','finalSettlementPacket')
$dlls='Microsoft.CodeAnalysis.dll','Microsoft.CodeAnalysis.CSharp.dll'
foreach($d in $dlls){Add-Type -Path (Join-Path $PSHOME $d)}
$opt=[Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Parse($s,$path){
    $t=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([string]$s,$opt,[string]$path)
    foreach($d in $t.GetDiagnostics()){if($d.Severity -eq 'Error'){throw "$path $d"}}
    $t.GetRoot()
}
function Writes($node,$targets){
    foreach($n in $node.DescendantNodes()){
        $kind=$n.Kind().ToString()
        $to=$null
        if($n -is [Microsoft.CodeAnalysis.CSharp.Syntax.AssignmentExpressionSyntax]){$to=$n.Left}
        elseif($n -is [Microsoft.CodeAnalysis.CSharp.Syntax.ArgumentSyntax] -and $n.RefOrOutKeyword.Text){$to=$n.Expression}
        elseif($kind -in 'PostIncrementExpression','PostDecrementExpression','PreIncrementExpression','PreDecrementExpression'){$to=$n.Operand}
        if($null -eq $to){continue}
        # Audit the assigned storage, not index expressions or RHS reads.
        while($to -is [Microsoft.CodeAnalysis.CSharp.Syntax.ElementAccessExpressionSyntax] -or $to -is [Microsoft.CodeAnalysis.CSharp.Syntax.ParenthesizedExpressionSyntax]){$to=$to.Expression}
        if($to -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax]){$to=$to.Name}
        if($to -is [Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax] -and $to.Identifier.ValueText -cin $targets){$to.Identifier.ValueText}
    }
}
function Verify($ok,$msg){if(!$ok){throw $msg}}
function Order([string]$method,[string[]]$steps){
    $body=(Member $method).Body.DescendantTokens().Text -join ''
    $pos=0
    foreach($step in $steps){
        $token=$step -replace '\s',''
        $at=$body.IndexOf($token,$pos,[StringComparison]::Ordinal)
        if($at -lt 0){throw "Missing/out of order in ${method}: $step"}
        $pos=$at+$token.Length
    }
}
function Member([string]$name){
    $found=@($members | Where-Object { $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name })
    Verify ($found.Count -eq 1) "Expected one plugin member: $name"
    $found[0]
}
function OwnerEscapes($tree){
    foreach($node in $tree.DescendantNodes()){
        if($node -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax] -or $node.Identifier.ValueText -cne 'settlementDisplay'){continue}
        $access=$node.Parent
        if($access -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax] -or $access.Expression -ne $node){$node;continue}
        if($access.Name.Identifier.ValueText -cin 'Pending','Finalized','Visible','NativePage','HasPacket','CanDrawResult'){continue}
        if($access.Parent -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -or $access.Parent.Expression -ne $access){$access}
    }
}
$members=@(); $files=0
$pat=($names -join '|')+'|settlementDisplay|\\[uU]'
foreach($file in Get-ChildItem -LiteralPath (Join-Path $root src) -Force -Recurse -File -Filter '*.cs'){
    if($file.Attributes -band [IO.FileAttributes]::ReparsePoint){throw "Source link $file"}
    $p=[IO.Path]::GetRelativePath($root,$file.FullName).Replace('\','/')
    $s=[IO.File]::ReadAllText($file.FullName)
    $tree=Parse $s $p; $files++
    if($s -cmatch $pat){
        $bad=@(Writes $tree $names)
        if($bad.Count){throw "Write/ref/out: $p $bad"}
    }
    if($s -cmatch 'settlementDisplay|\\[uU]'){
        $escaped=@(OwnerEscapes $tree)
        if($escaped.Count){throw "Owner escaped: $p $escaped"}
    }
    foreach($type in $tree.Members.Members){
        if($type.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' -and $s -cmatch 'settlementDisplay|StatsRecordSize|const uint Magic|const byte ProtocolRevision'){$members+=@($type.Members)}
        if($type.Identifier.ValueText -ceq 'SettlementScoreboard'){$core=$type}
        if($type.Identifier.ValueText -ceq 'TerminalVictoryCoordinator'){$terminal=$type}
        if($type.Identifier.ValueText -ceq 'WireProtocol'){$protocol=$type}
        if($type.Identifier.ValueText -ceq 'ParticipantIdentityFlow'){$identity=$type}
    }
}
$cases=@('settlementPending=true;', '++p.settlementFinalized;', 'F(ref p.settlementVisible);','F(out nativeDeathPageOwnsSettlement);','p.finalSettlementPacket[0] += 1;')
foreach($mut in $cases){$nt=Parse "class N {void F() {$mut}}" 'negative'; Verify (@(Writes $nt $names).Count -eq 1) "Negative $mut"}
foreach($mut in 'F(settlementDisplay);','var leak=settlementDisplay.CacheFinalPacket;'){
    $nt=Parse "class N {void F() {$mut}}" 'negative'
    Verify (@(OwnerEscapes $nt).Count -eq 1) "Owner negative $mut"
}
$owner=Member settlementDisplay
Verify ($owner.Modifiers.Text -ccontains 'private' -and $owner.Modifiers.Text -ccontains 'readonly' -and $owner.Modifiers.Text -cnotcontains 'static') 'Instance display ownership'
$views=foreach($name in $names){
    $view=Member $name
    Verify ($view.Modifiers.Text -ccontains 'private' -and $view.AccessorList.Accessors.Count -eq 1 -and $view.AccessorList.Accessors[0].Keyword.Text -ceq 'get') "View $name"
    $view.ToString()
}
foreach($m in $core.Members){
    if($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $m.Modifiers.Text -cnotcontains 'const'){
        Verify ($m.Modifiers.Text -ccontains 'private' -and $m.Modifiers.Text -cnotcontains 'static') 'Display storage must be private per instance'
    }
    if($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax]){Verify ($m.Type.ToString() -ceq 'bool' -and $m.AccessorList.Accessors.Count -eq 1 -and $m.AccessorList.Accessors[0].Keyword.Text -ceq 'get') "Core getter $m"}
    if($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]){
        $returnsPacket=$m.Identifier.ValueText -cin 'CopyFinalPacket','BuildSettlementPacket' -and $m.ReturnType.ToString() -ceq 'byte[]'
        Verify (($returnsPacket -or $m.ReturnType.ToString() -cin 'void','bool','int','uint') -and $m.ParameterList.ToString() -notmatch '\b(ref|out)\b') "Core escape $m"
    }
}
Order ResetSettlement @('ResetTerminalCoordination();','ClearSettlementIconCache();','settlementDisplay.ResetDisplayFlags();','settlementDeathRecorded = false;','settlementDisplay.ReleaseNativePage();','settlementPortraits.Clear();','finalReadySendTimer = 0f;','settlementDisplay.ForgetFinalPacket();','settlementStats.Clear();')
Order BeginSettlement @('if (IsClient || settlementPending || settlementFinalized) return;','settlementDisplay.BeginDisplay();','CloseNetworkPanel();')
Order FreezeSettlement @('FreezeRoomLedger();','settlementDisplay.CommitFinalRows();','settlementDisplay.RefreshPageVisibility();','RecordLocalSettlementDeath();','BuildSettlementPacket();','settlementDisplay.CacheFinalPacket(frozenPacket);','SettlementChecksum(frozenPacket);','SendSettlementWithEquipment(')
Order HandleSettlement @('settlementDisplay.CacheFinalPacket(packet);','SendSettlementAck();','ReceiveHostVictoryOutcome();','else ApplyReceivedSettlement();')
Order ApplyReceivedSettlement @('settlementDisplay.CommitFinalRows();','RequestCoopGameOver();','ApplyClientCoopPastDuelSettlement();','HandoffPersonalPause();','settlementDisplay.RefreshPageVisibility();','RecordLocalSettlementDeath();')
Order ResetTerminalCoordination @('terminalReplaySettlement.Reset();','if (IsClient)','settlementDisplay.ResetClientTerminal();')
Order HandleCoopLife @('terminalSettlementPhase == 1','!settlementDisplay.HasPacket','settlementDisplay.BeginDisplay();','CloseNetworkPanel();')
$wire=foreach($name in 'Magic','MaxPeers','PacketSize','ProtocolRevision','terminalReplaySettlement','terminalSettlementPhase','ResetTerminalCoordination',
    'BuildSettlementPacket','SettlementChecksum','SendSettlementAck','HandleSettlementAck','SettlementWirePort',
    'ScoreboardRowSize','ScoreboardPeerLimit','ScoreboardMagic','ScoreboardProtocol','MsgSettlementAck','SettlementAckSize',
    'SettlementAckCutOffset','SettlementAckIdOffset','SettlementAckBranchOffset','StatsRecordSize','StatsShareSize','StatsMaxShares',
    'StatsSharesSize','StatsMaxCardItems','StatsCardItemsSize','StatsCardItemsTextBytes','StatsCardResourceBytes','StatsCardSize'){
    (Member $name).ToString()
}
$terminalMembers=$terminal.Members | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -or
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax] -or
    $_.Identifier.ValueText -cin 'Reset','ResetSettlementPhase','ClearReplayAbort','AcceptLifecyclePhase'
}
$h=@"
using System;
using System.Collections.Generic;
using PeerHandle = System.Int32;
namespace EtgMultiplayer {
static class WireProtocol {
$(@($protocol.Members | Where-Object {$_.Declaration.Variables.Identifier.ValueText -cin 'Revision','MaxPeers','BasePacketSize'}) -join [char]10)
}
static class ParticipantIdentityFlow {
$($identity.Members | Where-Object {$_.Declaration.Variables.Identifier.ValueText -ceq 'ProtocolRevision'})
}
class TerminalVictoryCoordinator {
$($terminalMembers -join [char]10)
}
class TeamSettlementRenderer { public interface IPage {} public void DrawTeamSettlement(IPage page){} }
$($core.ToString())
public class EtgMultiplayerPlugin {
$($owner.ToString())
$($views -join [char]10)
$($wire -join [char]10)
$(@($members | Where-Object {$_.Identifier.ValueText -ceq 'WriteSettlementValue'}) -join [char]10)
bool IsClient;
const byte mySlot=2;
const int manualPeer=7;
static class Vector3 { public const int zero=0; }
class Peer { public Guid participantId=Guid.NewGuid(); }
class Ledger {
    public int settlementAckMismatch, settlementAckIdMismatch;
    public readonly HashSet<Guid> settlementAcknowledged=new HashSet<Guid>();
}
readonly Ledger scoreboardState=new Ledger();
readonly Dictionary<int,Peer> peers=new Dictionary<int,Peer>();
Guid settlementId=Guid.NewGuid(), settlementBranch=Guid.NewGuid();
byte settlementReason=2, settlementConnectedMask=7, settlementIntegrity=1, settlementUnconfirmedSlots=4, settlementMissingSlots=8;
byte FrozenDifficultyPresetId=2, FrozenDifficultyModesMask=5;
uint settlementRevision=129, settlementFreezeTick=371, settlementMembershipRevision=27, settlementChecksum;
long settlementCommitCut=0x123456789L, settlementIncompleteBacklog=123, settlementBossesKilled=19;
float settlementDurationSeconds=45.5f;
byte[] sent;
void WriteSettlementRow(byte[] packet,int offset,int slot){ packet[offset]=(byte)(10+slot); }
void LogBoth(string text){}
byte[] BuildPacket(byte type,byte slot,int position){var packet=new byte[PacketSize];packet[4]=type;packet[5]=slot;return packet;}
void SendRunPacket(byte[] packet,int target){A(target==manualPeer,"ack target");sent=packet;}
Guid ReadParticipantId(byte[] packet,int offset){var bytes=new byte[16];Array.Copy(packet,offset,bytes,0,16);return new Guid(bytes);}
void Wire(){
  byte[] packet=BuildSettlementPacket();
  A(packet.Length==92+4*268 && BitConverter.ToUInt32(packet,0)==0x4d475445 && packet[4]==0x54 && packet[6]==4 && packet[7]==2,"header");
  A(BitConverter.ToUInt32(packet,8)==129 && packet[12]==7 && packet[13]==ProtocolRevision && packet[14]==1,"revision");
  A(BitConverter.ToUInt32(packet,20)==371 && BitConverter.ToInt64(packet,24)==settlementCommitCut && BitConverter.ToUInt32(packet,32)==27,"cut");
  A(ReadParticipantId(packet,36)==settlementId && ReadParticipantId(packet,52)==settlementBranch,"identity");
  A(BitConverter.ToUInt32(packet,68)==123 && packet[72]==4 && packet[73]==8 && BitConverter.ToInt64(packet,76)==19,"backlog");
  A(BitConverter.ToSingle(packet,84)==45.5f && packet[88]==2 && packet[89]==5 && packet[90]==0 && packet[91]==0,"difficulty");
  for(int slot=0;slot<4;slot++)A(packet[92+slot*268]==10+slot,"row offset");
  settlementChecksum=BitConverter.ToUInt32(packet,16);
  A(SettlementChecksum(packet)==settlementChecksum,"checksum");
  foreach(int offset in new[]{7,16,24,36,52,92,packet.Length-1}){
    packet[offset]^=1; A((SettlementChecksum(packet)==settlementChecksum)==(offset==16),"checksum coverage "+offset); packet[offset]^=1;
  }
  SendSettlementAck();
  A(sent.Length==60 && sent[4]==0x62 && sent[5]==mySlot && sent[7]==ProtocolRevision && BitConverter.ToUInt32(sent,8)==129 && BitConverter.ToUInt32(sent,12)==settlementChecksum,"ack header");
  A(BitConverter.ToInt64(sent,20)==settlementCommitCut && ReadParticipantId(sent,28)==settlementId && ReadParticipantId(sent,44)==settlementBranch,"ack binding");
  var peer=new Peer(); peers.Add(7,peer);
  HandleSettlementAck(sent,7); A(scoreboardState.settlementAcknowledged.Count==0,"not finalized");
  settlementDisplay.CommitFinalRows();
  HandleSettlementAck(sent,8); A(scoreboardState.settlementAcknowledged.Count==0,"unknown peer");
  foreach(int offset in new[]{8,12,20,28,44}){
    sent[offset]^=1; HandleSettlementAck(sent,7); sent[offset]^=1;
    A(scoreboardState.settlementAcknowledged.Count==0,"stale ack "+offset);
  }
  A(scoreboardState.settlementAckMismatch==1 && scoreboardState.settlementAckIdMismatch==3,"rejection accounting");
  HandleSettlementAck(sent,7); HandleSettlementAck(sent,7);
  A(scoreboardState.settlementAcknowledged.SetEquals(new[]{peer.participantId}),"idempotent ack");
}
private static int checks;
private static void A(bool ok,string detail){checks++; if(!ok) throw new System.Exception(detail);}
private bool Empty(){return !settlementPending && !settlementFinalized && !settlementVisible && !nativeDeathPageOwnsSettlement && finalSettlementPacket==null;}
public static int Run() {
  var a=new EtgMultiplayerPlugin(); var b=new EtgMultiplayerPlugin(); var c=a.settlementDisplay;
  A(a.Empty() && b.Empty(),"defaults");
  c.BeginDisplay(); A(a.settlementPending && a.settlementVisible && !a.settlementFinalized && !c.HasPacket,"pending");
  c.TogglePendingPage(); A(!a.settlementVisible,"hide pending"); c.TogglePendingPage(); A(a.settlementVisible,"show pending");
  c.SelectResultPage(false); A(a.nativeDeathPageOwnsSettlement && !a.settlementVisible,"native takeover");
  c.BeginDisplay(); c.TogglePendingPage(); A(!a.settlementVisible,"native remains exclusive");
  c.CommitFinalRows(); c.RefreshPageVisibility(); A(!a.settlementPending && a.settlementFinalized && !a.settlementVisible && !c.HasPacket,"freeze before host packet");
  byte[] src={7,42}; c.CacheFinalPacket(src); src[0]=9; byte[] outgoing=a.finalSettlementPacket; outgoing[1]=0;
  A(a.finalSettlementPacket[0]==7 && a.finalSettlementPacket[1]==42 && !object.ReferenceEquals(outgoing,a.finalSettlementPacket),"wire ownership");
  A(b.Empty(),"separate owner");
  c.ReleaseNativePage(); A(!a.nativeDeathPageOwnsSettlement && !a.settlementVisible,"deferred visibility"); c.RefreshPageVisibility(); c.TogglePendingPage(); A(a.settlementVisible,"final toggle");
  c.BeginNextPast(); A(!a.settlementPending && !a.settlementFinalized && a.settlementVisible && c.HasPacket,"past resets phase only");
  c.Hide(); c.AwaitHostPacket(); A(a.settlementPending && !a.settlementVisible,"await does not show");
  c.CacheFinalPacket(new byte[]{8}); A(a.settlementPending && !a.settlementFinalized && a.finalSettlementPacket[0]==8,"received but not yet applied");
  c.CommitFinalRows(); A(a.settlementFinalized && !a.settlementPending && !a.settlementVisible,"received callback window");
  c.SelectResultPage(true); c.RefreshPageVisibility(); A(a.settlementVisible && !a.nativeDeathPageOwnsSettlement,"applied custom");
  c.SelectResultPage(false); a.terminalReplaySettlement.AcceptLifecyclePhase(1); a.ResetTerminalCoordination();
  A(a.terminalSettlementPhase==0 && a.settlementFinalized && c.HasPacket,"host terminal retains rows");
  a.IsClient=true; a.terminalReplaySettlement.AcceptLifecyclePhase(1); a.ResetTerminalCoordination();
  A(a.terminalSettlementPhase==0 && !a.settlementPending && !a.settlementFinalized && a.nativeDeathPageOwnsSettlement && !c.HasPacket,"client terminal retains owner");
  c.AwaitHostPacket(); c.CacheFinalPacket(new byte[]{10}); c.ResetDisplayFlags(); A(!a.settlementPending && !a.settlementFinalized && !a.settlementVisible && a.nativeDeathPageOwnsSettlement && c.HasPacket,"reset staged");
  c.ReleaseNativePage(); A(c.HasPacket,"packet cleared last"); c.ForgetFinalPacket(); A(a.Empty() && b.Empty(),"full reset");
  a.Wire();
  return checks;
}
}}
"@
Add-Type -TypeDefinition $h -Language CSharp -CompilerOptions '/langversion:5','/nowarn:0414'
$checks=[EtgMultiplayer.EtgMultiplayerPlugin]::Run()
"PASS T3-P2-W4-05: src=$files C#5; isolated display, read-only views, write/escape negatives=$($cases.Count+2); runtime=$checks; reset/freeze/receipt order, packet and ACK verified."
