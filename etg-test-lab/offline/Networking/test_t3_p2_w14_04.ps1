# W14-04: scan every source tree, then execute only the affected production slices in memory.
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
$root=(Get-Item -LiteralPath (Join-Path $PSScriptRoot '../../..')).FullName
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$opt=[Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
# Keep the all-token walk in managed code. ValueText sees escaped identifiers, unlike grep.
Add-Type -CompilerOptions @('/langversion:5','/nowarn:1701,1702') -ReferencedAssemblies @([Microsoft.CodeAnalysis.SyntaxNode].Assembly.Location,[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree].Assembly.Location,[System.Collections.Immutable.ImmutableArray].Assembly.Location) -TypeDefinition @'
using System;
using Microsoft.CodeAnalysis;
public static class W1404Tokens {
    public static SyntaxToken[] Find(SyntaxNode root) {
        SyntaxToken[] a=new SyntaxToken[8]; int n=0;
        foreach(SyntaxToken t in root.DescendantTokens()) {
            string s=t.ValueText;
            if(s!="steamSocketsBoundPeer" && s!="steamBoundPeerHandle" && s!="SteamBoundPeerHandleCore") continue;
            if(n==a.Length) Array.Resize(ref a, n*2);
            a[n++]=t;
        }
        Array.Resize(ref a,n); return a;
    }
}
'@
function Check($b,$message){if(!$b){throw $message}}
function Syntax($s){[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($s,$opt).GetRoot()}
function Method($node,$name){
    $found=@($node.DescendantNodes() | Where-Object {$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name})
    Check ($found.Count -eq 1) "method: $name"; $found[0]
}
function Flat($n){ ($n.DescendantTokens() | ForEach-Object {$_.Text}) -join '' }
$bfile='src/Networking/EtgMultiplayerSteamBridge.cs'
$rfile='src/Session/EtgMultiplayerReconnect.cs'
$tfile='src/Networking/EtgMultiplayerTransport.cs'
$expected=@{
    'HandleSteamSocketsEvent'='steamBoundPeerHandle.Matches(ev.Peer)'
    'CompleteSteamClientBinding'='steamBoundPeerHandle.Bind(target)'
    'RebindSteamClientForReconnect'='steamBoundPeerHandle.Bind(target)'
    'NoteSteamBoundPeerDisconnected'='steamBoundPeerHandle.Clear()'
    'HandleSteamClientPeerTimeout'='steamBoundPeerHandle.Clear()'
    'UninstallSteamBridge'='steamBoundPeerHandle.Clear()'
    'CloseSteamTransportSessions'='steamBoundPeerHandle.Clear()'
}
function AuditSite($tok,$path){
    $n=$tok.Parent
    $types=@($n.AncestorsAndSelf() | Where-Object {$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax]})
    $methods=@($n.AncestorsAndSelf() | Where-Object {$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]})
    $type=if($types.Count){$types[0].Identifier.ValueText}else{''}
    $m=if($methods.Count){$methods[0].Identifier.ValueText}else{''}
    if($tok.ValueText -ceq 'steamSocketsBoundPeer'){
        Check ($path -ceq $bfile -and $type -ceq 'SteamBoundPeerHandleCore') 'raw handle access outside Core'
        if($n -is [Microsoft.CodeAnalysis.CSharp.Syntax.VariableDeclaratorSyntax]){
            Check ((Flat $n.Parent.Parent) -ceq 'privatePeerHandlesteamSocketsBoundPeer=default(PeerHandle);') 'raw handle declaration'
            return 'raw-decl'
        }
        Check ($m -in @('Matches','Bind','Clear')) 'unknown Core access'
        return "raw-$m"
    }
    if($tok.ValueText -ceq 'SteamBoundPeerHandleCore'){
        Check ($path -ceq $bfile -and ($n -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -or
            @($n.Ancestors() | Where-Object {$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
                (Flat $_) -ceq 'privatereadonlySteamBoundPeerHandleCoresteamBoundPeerHandle=newSteamBoundPeerHandleCore();'}).Count -eq 1)) 'unexpected Core alias/construction'
        return 'core-type'
    }
    if($n -is [Microsoft.CodeAnalysis.CSharp.Syntax.VariableDeclaratorSyntax]){
        Check ($path -ceq $bfile -and $type -ceq 'EtgMultiplayerPlugin' -and (Flat $n.Parent.Parent) -ceq 'privatereadonlySteamBoundPeerHandleCoresteamBoundPeerHandle=newSteamBoundPeerHandleCore();') 'owner storage'
        return 'owner'
    }
    $inv=$n.Parent.Parent
    $allowedPath=if($m -ceq 'RebindSteamClientForReconnect'){$rfile}else{$bfile}
    Check ($path -ceq $allowedPath -and $type -ceq 'EtgMultiplayerPlugin' -and $expected.ContainsKey($m) -and
        $n.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax] -and
        $inv -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and (Flat $inv) -ceq $expected[$m]) 'owner escape/ref/out/unexpected call'
    return $m
}
$hits=@{};$trees=@{}
$files=@(Get-ChildItem -LiteralPath (Join-Path $root 'src') -Recurse -File -Filter '*.cs')
foreach($f in $files){
    $p=[IO.Path]::GetRelativePath($root,$f.FullName).Replace('\','/')
    $tree=Syntax ([IO.File]::ReadAllText($f.FullName))
    if($p -in @($bfile,$rfile,$tfile)){$trees[$p]=$tree}
    foreach($tok in [W1404Tokens]::Find($tree)){
        $k=AuditSite $tok $p
        if(!$hits.ContainsKey($k)){$hits[$k]=0};$hits[$k]++
    }
}
foreach($k in $expected.Keys){Check ($hits[$k] -eq 1) "site count: $k"}
foreach($k in @('owner','raw-decl','raw-Bind','raw-Clear')){Check ($hits[$k] -eq 1) "storage count: $k"}
Check ($hits['raw-Matches'] -eq 2 -and $hits['core-type'] -eq 3) 'read/declaration count'
$neg=0
foreach($bad in @('steamSocketsBoundPeer = p;', 'F(ref steamSocketsBoundPeer);', 'F(out steamSocketsBoundPeer);','F(steamBoundPeerHandle);')){
    $blocked=$false
    try {foreach($tok in [W1404Tokens]::Find((Syntax "class EtgMultiplayerPlugin { void Wrong(){ $bad } }"))){$null=AuditSite $tok 'src/Extra.cs'}}catch{if($_.Exception.Message -notmatch 'outside Core|owner escape'){throw};$blocked=$true}
    Check $blocked "missed negative: $bad";$neg++
}
$bridge=$trees[$bfile];$recon=$trees[$rfile]
$core=@($bridge.DescendantNodes() | Where-Object {$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'SteamBoundPeerHandleCore'})[0]
$peer=@($trees[$tfile].DescendantNodes() | Where-Object {$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.StructDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'PeerHandle'})[0]
Check ((Flat $core) -ceq 'privatesealedclassSteamBoundPeerHandleCore{privatePeerHandlesteamSocketsBoundPeer=default(PeerHandle);internalboolMatches(PeerHandlepeer){returnsteamSocketsBoundPeer.IsValid&&peer.Equals(steamSocketsBoundPeer);}internalvoidBind(PeerHandlepeer){steamSocketsBoundPeer=peer;}internalvoidClear(){steamSocketsBoundPeer=default(PeerHandle);}}') 'Core shape, comparison, copy, default, no raw accessor/escape'
function Ordered($node,[string[]]$pieces){
    $s=Flat $node;$ix=0
    foreach($x in $pieces){$j=$s.IndexOf($x,$ix,[StringComparison]::Ordinal);Check ($j -ge 0) "missing/out-of-order: $x";$ix=$j+$x.Length}
}
$first=Method $bridge 'CompleteSteamClientBinding'
$reb=Method $recon 'RebindSteamClientForReconnect'
$disc=Method $bridge 'NoteSteamBoundPeerDisconnected'
$event=Method $bridge 'HandleSteamSocketsEvent'
$timeout=Method $bridge 'HandleSteamClientPeerTimeout'
$close=Method $bridge 'CloseSteamTransportSessions'
$uninstall=Method $bridge 'UninstallSteamBridge'
Ordered $first @('ev.RemoteSteamId==0UL||!steamSocketsTransport.IsPeerConnected(ev.Peer)','ev.RemoteSteamId!=steamSocketsAttemptHost','lobbyHost!=ev.RemoteSteamId','steamSocketsFlow.CompleteOnce(','if(recovering)','RebindSteamClientForReconnect(target,ev.RemoteSteamId)','if(ReconnectCurrentClient(target))return;','SetManualPeer(target);steamSocketsBoundHost=ev.RemoteSteamId;steamBoundPeerHandle.Bind(target);','connectionState.SetLinkWithError')
Ordered $reb @('!target.IsValid','steamSocketsBoundHost==0UL||steamSocketsBoundHost!=host','!steamSocketsTransport.IsPeerConnected(target)','!steamSocketsTransport.TryGetSteamId(target,outactualHost)||actualHost!=host)returnfalse;','PeerHandleold=manualPeer;','FlushRecoveryWrites();SetManualPeer(target);steamBoundPeerHandle.Bind(target);DropDeferredPacketsFrom(old);','domainRoutes.Cleanup(EtgCleanupReason.Rebind);')
Ordered $event @('ev.OperationGeneration!=steamSocketsOperation','if(mine)','LogBoth("Steam sockets peer "','if(SteamIsHostSide())','if(IsClient&&steamBoundPeerHandle.Matches(ev.Peer))NoteSteamBoundPeerDisconnected(ev);')
Ordered $disc @('NoteSessionFailure("sockets-bound-peer-closed");steamBoundPeerHandle.Clear();','SetSinceLastRx(PeerTimeout);','SetLinkWithError(LinkState.Connecting,"");','LogBoth("Steam sockets bound peer lost: peer="')
Ordered $timeout @('SelectedSteamBackendKind()==SteamBackendKind.Sockets','steamBoundPeerHandle.Clear();if(activeTransport!=null)activeTransport.Close(manualPeer,DisconnectReason.Timeout);','NoteSessionFailure("peer-timeout")')
$reset='steamSocketsAttemptHost=0UL;steamSocketsBoundHost=0UL;steamBoundPeerHandle.Clear();'
Ordered $close @('steamSocketsOperation++;','pendingInboundHandshakeAt.Clear();',$reset,'steamSocketsTransport.CloseAll(','steamTransport.CloseAll(')
Ordered $uninstall @('try{UninstallSteamSocketsBackend();}catch(Exceptionerror){steamRoomDisposition.RecordError(error.Message);}','UninstallSteamLegacyBackend();','if(steamSocketsFlow!=null)steamSocketsFlow.Clear();',$reset)
Ordered (Method $bridge 'UninstallSteamLegacyBackend') @('if(steamTransport==null)return;', 'if(ReferenceEquals(activeTransport,steamTransport))hostTransportSelection.UnbindSteam(this);', 'steamBackendTransportSlots.RetireLegacy(steamRoomDisposition);')
# Emit actual AST statements for first binding, final disconnect guard, and each full-cleanup tail.
function Slice($method,$startText,$count){
    $st=$method.Body.Statements
    for($i=0;$i -lt $st.Count;$i++){if((Flat $st[$i]) -ceq $startText){
        Check ($i+$count -le $st.Count) 'slice bounds'
        return ((0..($count-1) | ForEach-Object {$st[$i+$_].ToString()}) -join [Environment]::NewLine)
    }}throw "slice start: $startText"
}
$a=Slice $first 'SetManualPeer(target);' 3
$g=Slice $event 'if(IsClient&&steamBoundPeerHandle.Matches(ev.Peer))NoteSteamBoundPeerDisconnected(ev);' 1
$z=Slice $close 'steamSocketsAttemptHost=0UL;' 3
$u=Slice $uninstall 'steamSocketsAttemptHost=0UL;' 3
$src=@"
using System; using System.Net;
namespace W1404 {
$($peer.ToString())
public sealed class Probe {
$($core.ToString())
private readonly SteamBoundPeerHandleCore steamBoundPeerHandle=new SteamBoundPeerHandleCore();
class SteamPeerEvent {public PeerHandle Peer; public ulong RemoteSteamId; public int EndReason;}
enum TransportKind{Steam,Other} enum SteamBackendKind{Sockets,Legacy} enum DisconnectReason{Timeout}
enum SteamLobbyPhase{Open,Suspended,Reconnecting} enum LinkState{Connecting}
class Transport { public ulong host=17; public bool connected=true,identified=true; public Action<PeerHandle> closing;
 public bool IsPeerConnected(PeerHandle p){return connected;}
 public bool TryGetSteamId(PeerHandle p,out ulong h){h=host;return identified;}
 public void Close(PeerHandle p,DisconnectReason d){closing(p);} }
class Lobby {public SteamLobbyPhase Phase; public Action<string> record; public void NoteSessionFailure(string s){record(s);}}
class Connection {public void SetSinceLastRx(float rx){} public void SetLinkWithError(LinkState l,string s){}}
bool IsClient=true,HasManualPeer=true,sessionStarted=true,recoveryRuntimeEnabled=true; const float PeerTimeout=5f;
TransportKind activeTransportKind=TransportKind.Steam; SteamBackendKind backend=SteamBackendKind.Sockets;
Transport steamSocketsTransport=new Transport(),activeTransport=new Transport(); Lobby steamLobby=new Lobby(); Connection connectionState=new Connection();
ulong steamSocketsAttemptHost=17,steamSocketsBoundHost; PeerHandle manualPeer; string log="",journal="saved",flow=""; bool throwFlush;
SteamBackendKind SelectedSteamBackendKind(){return backend;}
void LogBoth(string s){log=s;}
void SetManualPeer(PeerHandle p){flow+="manual;"; manualPeer=p;}
void DropDeferredPacketsFrom(PeerHandle old){if(old.id!=1||manualPeer.id!=2||!steamBoundPeerHandle.Matches(manualPeer))throw new Exception("drop not after swap");flow+="drop;";}
void FlushRecoveryWrites(){flow+="flush;";if(throwFlush)throw new ApplicationException();}
void ResetCurrentClientForReconnect(){flow+="recover;";} void ResetUnstartedClientForRebind(){flow+="unstarted;";}
void First(SteamPeerEvent ev){PeerHandle target=ev.Peer;$a}
void EventTail(SteamPeerEvent ev){$g}
void Leave(){$z}
void Uninstall(){$u}
$($reb.ToString())
$($disc.ToString())
$($timeout.ToString())
static void Must(bool x,string name){if(!x)throw new Exception(name);}
static SteamPeerEvent Event(int id){return new SteamPeerEvent{Peer=new PeerHandle{id=id},RemoteSteamId=17,EndReason=9};}
public static string Run(){
 var p=new Probe();var other=new Probe();var old=Event(1);var next=Event(2);var bad=Event(3);
 Must(!p.steamBoundPeerHandle.Matches(default(PeerHandle))&&!p.steamBoundPeerHandle.Matches(old.Peer),"default");
 p.First(old); Must(p.manualPeer.Equals(old.Peer)&&p.steamSocketsBoundHost==17&&p.steamBoundPeerHandle.Matches(old.Peer)&&!other.steamBoundPeerHandle.Matches(old.Peer),"first/isolation");
 p.flow="";Must(!p.RebindSteamClientForReconnect(next.Peer,18),"wrong stable host");p.steamSocketsTransport.host=18;
 Must(!p.RebindSteamClientForReconnect(next.Peer,17),"wrong transport identity");p.steamSocketsTransport.host=17;
 p.steamSocketsTransport.connected=false; Must(!p.RebindSteamClientForReconnect(next.Peer,17),"not connected");p.steamSocketsTransport.connected=true;
 Must(!p.RebindSteamClientForReconnect(default(PeerHandle),17)&&p.flow==""&&p.steamBoundPeerHandle.Matches(old.Peer),"invalid, no effects");
 p.throwFlush=true;try{p.RebindSteamClientForReconnect(next.Peer,17);throw new Exception("flush swallowed");}catch(ApplicationException){} 
 Must(p.manualPeer.Equals(old.Peer)&&p.steamBoundPeerHandle.Matches(old.Peer),"flush failed before swap");p.throwFlush=false;p.flow="";
 Must(p.RebindSteamClientForReconnect(next.Peer,17)&&p.flow=="flush;manual;drop;recover;"&&!p.steamBoundPeerHandle.Matches(old.Peer)&&p.steamSocketsBoundHost==17,"rebind");
 string reason="";int failures=0;p.steamLobby.record=delegate(string s){failures++;reason=s;if(s=="sockets-bound-peer-closed")Must(p.steamBoundPeerHandle.Matches(next.Peer),"notify before clear");};
 p.EventTail(old);p.EventTail(bad);Must(failures==0&&p.steamBoundPeerHandle.Matches(next.Peer),"nonbound disconnect");
 p.EventTail(next);p.EventTail(next); Must(failures==1&&reason=="sockets-bound-peer-closed"&&!p.steamBoundPeerHandle.Matches(next.Peer)&&p.steamSocketsBoundHost==17&&p.journal=="saved"&&p.log.Contains("peer#2 reason=9"),"matching disconnect, retention and log");
 p.First(old);p.activeTransport.closing=delegate(PeerHandle h){Must(h.Equals(old.Peer)&&!p.steamBoundPeerHandle.Matches(h)&&p.steamSocketsBoundHost==17,"timeout clear before close");throw new ApplicationException();};
 try{p.HandleSteamClientPeerTimeout();throw new Exception("close swallowed");}catch(ApplicationException){} Must(failures==1&&!p.steamBoundPeerHandle.Matches(old.Peer),"timeout throw");
 p.First(old);p.activeTransport.closing=delegate(PeerHandle h){Must(!p.steamBoundPeerHandle.Matches(h),"close order");};p.HandleSteamClientPeerTimeout();
 Must(failures==2&&reason=="peer-timeout"&&p.steamSocketsBoundHost==17,"timeout notification");
 other.First(next);p.First(old);p.Leave();Must(p.steamSocketsAttemptHost==0&&p.steamSocketsBoundHost==0&&!p.steamBoundPeerHandle.Matches(old.Peer)&&other.steamBoundPeerHandle.Matches(next.Peer),"leave");
 other.Uninstall();Must(other.steamSocketsAttemptHost==0&&other.steamSocketsBoundHost==0&&!other.steamBoundPeerHandle.Matches(next.Peer),"uninstall");
 return "default/isolation/first/rebind/invalid-host/invalid-handle/flush-fault/old-queue/matched-disconnect/journal-log/timeout-close-fault/leave/uninstall";
}
}}
"@
. (Join-Path $PSScriptRoot '../Session/session_authority_projection.ps1')
$src = Expand-SessionCleanup $src ([IO.File]::ReadAllText((Join-Path $root 'src/Session/EtgMultiplayerSession.cs')))
Add-Type -TypeDefinition $src -CompilerOptions @('/langversion:5','/warn:0')
$checks=[W1404.Probe]::Run()
Write-Output "PASS W14-04 src=$($files.Count) owner=1 rawFields=1 coreExternalRawWrites=0 ref/out=0 escapes=0 externalReaders=0 allowedSites=7 negatives=$neg C#5=$checks"
