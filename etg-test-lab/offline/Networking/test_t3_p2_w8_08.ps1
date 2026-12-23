#requires -Version 7.0
using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
$ErrorActionPreference='Stop'
Add-Type -Path "$PSHOME/Microsoft.CodeAnalysis.dll"
Add-Type -Path "$PSHOME/Microsoft.CodeAnalysis.CSharp.dll"
$opt=[CSharpParseOptions]::Default.WithLanguageVersion([LanguageVersion]::CSharp5)
$src=(Resolve-Path "$PSScriptRoot/../../../src").Path
$coreFile='EtgMultiplayerSteamBackendTransportSlotsCore.cs'
$transport='EtgMultiplayerHostContinuation.cs'
$legacyFile='EtgMultiplayerSteamTransport.cs'
# The original continuation still has two external reads in the new host file.
$transportMembers='steamTransport','steamSocketsTransport','InstallSteamTransport','SelectedSteamTransportInstance','SteamIdOfPeer','ForgetSteamPeerRecord'
$bridge='EtgMultiplayerSteamBridge.cs'
$slotNames='steamTransport','steamSocketsTransport'
$nodes=@{}; $readers=@{}; $writes=@(); $script:raw=0
function Scan([string]$code,[string]$path) {
    $tree=[CSharpSyntaxTree]::ParseText($code,$opt,$path)
    $file=[IO.Path]::GetFileName($path)
    if($file -cne $legacyFile -and $code -cnotmatch 'steamTransport|steamSocketsTransport|SteamBackendTransportSlotsCore|steamBackendTransportSlots|\\[uU]'){return}
    $root=$tree.GetRoot()
    foreach($tr in $root.DescendantTrivia()){
        if($tr.RawKind -eq [int][SyntaxKind]::DisabledTextTrivia -and $tr.ToString() -cmatch 'steamTransport|steamSocketsTransport|steamBackendTransportSlots|\\[uU]'){throw "disabled slot code $path"}
    }
    $core=$null
    if($file -cin @($coreFile,$transport,$bridge,$legacyFile)){
        $plugin=$root.Members[0].Members[0];$nodes[$file]=$plugin
        if($file -ceq $coreFile){
            if($root.Members.Count -ne 1 -or $root.Members[0] -isnot [NamespaceDeclarationSyntax] -or $root.Members[0].Name.ToString() -cne 'EtgMultiplayer' -or $root.Members[0].Members.Count -ne 1){throw 'expected sole namespace-level Core'}
            $core=$plugin
        }
    }
    foreach($token in $root.DescendantTokens()){
        if($token.ValueText -cnotin $slotNames -and $token.ValueText -cnotin 'steamBackendTransportSlots','SteamBackendTransportSlotsCore'){continue}
        $inTransport=$false
        if($file -ceq $transport){
            foreach($member in $token.Parent.AncestorsAndSelf()){
                if($member.Parent -isnot [ClassDeclarationSyntax] -or !$member.Parent.Span.Equals($plugin.Span)){continue}
                $inTransport=if($member -is [FieldDeclarationSyntax]){
                    $member.Declaration.Variables.Identifier.ValueText -ccontains 'steamBackendTransportSlots'
                }else{$member.Identifier.ValueText -cin $transportMembers}
                break
            }
        }
        if($token.ValueText -ceq 'SteamBackendTransportSlotsCore'){
            $n=$token.Parent
            if($n -is [ClassDeclarationSyntax] -and $null -ne $core -and $n.Span.Equals($core.Span)){continue}
            $field=@($n.Ancestors() | Where-Object {$_ -is [FieldDeclarationSyntax]})
            if(!$inTransport -or $field.Count -ne 1 -or $field[0].Parent.Identifier.ValueText -cne 'EtgMultiplayerPlugin' -or
                ($field[0].DescendantTokens().Text -join '') -cne 'privatereadonlySteamBackendTransportSlotsCoresteamBackendTransportSlots=newSteamBackendTransportSlotsCore();'){
                throw "unexpected Core alias/construction: $path"
            }
            continue
        }
        if($token.ValueText -ceq 'steamBackendTransportSlots' -and !$inTransport -and $file -cne $bridge){throw "outside owner access: $path"}
        $n=$token.Parent
        $inCore=$null -ne $core -and $core.Span.Contains($token.Span)
        if($n -is [VariableDeclaratorSyntax]){
            if(!$inCore -and !($inTransport -and $token.ValueText -ceq 'steamBackendTransportSlots')){throw "external slot declaration $path $n"}
            continue
        }
        if($n -is [PropertyDeclarationSyntax]){
            if(!$inTransport -or $n.AccessorList.Accessors.Count -ne 1 -or $n.AccessorList.Accessors[0].Keyword.ValueText -cne 'get'){throw "writable facade $path"}
            continue
        }
        if($n -isnot [IdentifierNameSyntax]){throw "unexpected slot use $path $n"}
        $e=$n
        if($e.Parent -is [MemberAccessExpressionSyntax] -and $e.Parent.Name.Span.Equals($e.Span)){$e=$e.Parent}
        while($e.Parent -is [ParenthesizedExpressionSyntax]){$e=$e.Parent}
        $p=$e.Parent
        $write=($p -is [AssignmentExpressionSyntax] -and $p.Left.Span.Equals($e.Span)) -or
            ($p -is [PrefixUnaryExpressionSyntax] -and $p.OperatorToken.Text -cin '++','--','&') -or
            ($p -is [PostfixUnaryExpressionSyntax] -and $p.OperatorToken.Text -cin '++','--')
        $ref=$p -is [ArgumentSyntax] -and $p.RefKindKeyword.ValueText -cin 'ref','out','in'
        if($ref -or ($write -and !$inCore)){throw "external write/ref: $path $p"}
        if($write){$script:raw++}
        if(!$inTransport -and $file -cnotin @($bridge,$coreFile)){$readers[$path]=1+$readers[$path]}
    }
}
$files=@(Get-ChildItem $src -Recurse -File -Filter '*.cs')
foreach($f in $files){Scan ([IO.File]::ReadAllText($f.FullName)) ([IO.Path]::GetRelativePath($src,$f.FullName))}
foreach($sample in 'this.steamTransport = null;','Drop(out steamSocketsTransport);','Drop(ref this.steamTransport);'){
    try{Scan "class Negative { void M(){ $sample } }" 'neg.cs'}catch{if($_.Exception.Message -like 'external write/ref:*'){continue};throw}
    throw "missed negative $sample"
}
try{Scan 'class Other { void M(){ steamBackendTransportSlots.RetireLegacy(this); } }' 'neg.cs';throw 'missed external owner access'}catch{if($_.Exception.Message -notlike 'outside owner access:*'){throw}}
try{Scan 'class Other { SteamBackendTransportSlotsCore copy = new SteamBackendTransportSlotsCore(); }' 'neg.cs';throw 'missed second holder'}catch{if($_.Exception.Message -notlike 'unexpected Core alias/construction:*'){throw}}
# The receive pump now makes its same four reads through one read-only host port.
$expectedReaders=@{'Gameplay/ItemsAndOther/Coop/EtgMultiplayerHostContinuation.cs'=2;'Gameplay/ItemsAndOther/UI/EtgMultiplayerMenu.cs'=4;'Networking/EtgMultiplayerChallengeRoomTransport.cs'=1;'Runtime/EtgMultiplayerMod.cs'=2;'Session/EtgMultiplayerReconnect.cs'=3}
$receiveHost=[CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $src 'Networking/EtgMultiplayerChallengeRoomTransport.cs')),$opt).GetRoot()
$receiveSockets=@($receiveHost.DescendantNodes() | Where-Object {$_ -is [PropertyDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'Sockets' -and $_.ExplicitInterfaceSpecifier.Name.ToString() -ceq 'EtgMultiplayer.DatagramReceiveFlow.IPort'})
if($receiveSockets.Count -ne 1 -or ($receiveSockets[0].DescendantTokens().Text -join '') -cne 'SteamSocketsTransportEtgMultiplayer.DatagramReceiveFlow.IPort.Sockets{get{returnsteamSocketsTransport;}}'){throw 'receive sockets read-only forwarding changed'}
$receivePump=[CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $src 'Networking/EtgMultiplayerModReceivePump.cs')),$opt).GetRoot()
$receiveReads=@($receivePump.DescendantNodes() | Where-Object {$_ -is [MemberAccessExpressionSyntax] -and $_.Name.Identifier.ValueText -ceq 'Sockets' -and $_.Expression.ToString() -ceq 'p'})
if($receiveReads.Count -ne 4){throw 'receive sockets port reader count changed'}
if($readers.Count -ne $expectedReaders.Count){throw 'outside reader set changed'}
foreach($key in $readers.Keys){if($readers[$key] -ne $expectedReaders[$key.Replace('\','/')]){throw "outside reader count changed: $key"}}
function M($node,$name){$m=@($node.Members | Where-Object {$_.Identifier.ValueText -ceq $name});if($m.Count -ne 1){throw "missing $name"};$m[0]}
$core=$nodes[$coreFile];$plug=$nodes[$transport];$b=$nodes[$bridge];$legacy=$nodes[$legacyFile]
if($legacy -isnot [ClassDeclarationSyntax] -or $legacy.Identifier.ValueText -cne 'SteamP2PTransport' -or $legacy.Modifiers.ToString() -cne 'internal sealed' -or $legacy.Parent -isnot [NamespaceDeclarationSyntax] -or $legacy.Parent.Name.ToString() -cne 'EtgMultiplayer'){throw 'legacy transport owner'}
$fields=@($core.Members | Where-Object {$_ -is [FieldDeclarationSyntax]})
if($core.Identifier.ValueText -cne 'SteamBackendTransportSlotsCore' -or $core.Modifiers.ToString() -cne 'internal sealed' -or $fields.Count -ne 2 -or $core.Members.Count -ne 8 -or $raw -ne 4){throw 'core shape/writes'}
foreach($f in $fields){if($f.Modifiers.ToString() -cne 'private' -or $null -ne $f.Declaration.Variables[0].Initializer){throw 'not private, per-instance, null-default'}}
$owner=@($plug.Members | Where-Object {$_ -is [FieldDeclarationSyntax] -and $_.Declaration.Type.ToString() -ceq 'SteamBackendTransportSlotsCore'})
if($owner.Count -ne 1 -or $owner[0].Modifiers.ToString() -cne 'private readonly'){throw 'owner'}
foreach($pair in @(@('steamTransport','Legacy'),@('steamSocketsTransport','Sockets'))){
    $p=M $plug $pair[0];$g=M $core $pair[1]
    if($p.AccessorList.Accessors[0].Body.Statements.ToString() -cne ('return steamBackendTransportSlots.'+$pair[1]+';') -or $g.AccessorList.Accessors.Count -ne 1 -or $g.AccessorList.Accessors[0].Body.Statements.ToString() -cne ('return '+$pair[0]+';')){throw 'identity getter'}
}
$install=M $plug InstallSteamTransport;$selected=M $plug SelectedSteamTransportInstance;$uninstall=M $b UninstallSteamSocketsBackend
$bridgeBody=(M $b UninstallSteamBridge).Body.ToString()
if($bridgeBody -cnotmatch '(?s)try\s*\{\s*UninstallSteamSocketsBackend\(\);\s*\}\s*catch\s*\(Exception error\)\s*\{\s*steamRoomDisposition.RecordError\(error.Message\);\s*\}\s*UninstallSteamLegacyBackend\(\);'){throw 'bridge teardown order'}
$actual=@($owner[0],(M $plug steamTransport),(M $plug steamSocketsTransport),$install,$selected,$uninstall,(M $b UninstallSteamLegacyBackend)) | ForEach-Object {$_.ToFullString()}
$stub=@'
using System;
namespace EtgMultiplayer {
    internal interface ITransport {}
    internal class EgmNetExports {}
    internal sealed class SteamP2PTransport:ITransport {public static int made; public Action disposal; public SteamP2PTransport(){made++;} public void Dispose(){disposal();}}
    internal class SteamSocketsTransport:ITransport {public static int made; public Action disposal; public int MaxDatagramBytes=500; public SteamSocketsTransport(EgmNetExports e,ulong t,Func<double> c){if(e==null||t!=17||c()<0)throw new Exception("ctor");made++;}public void Dispose(){disposal();}}
    internal class SteamRoomDispositionCore {public string value="";public void Clear(){value+="clear;";}public void RecordError(string m){value+="error:"+m+";";}}
    public partial class EtgMultiplayerPlugin {
    private enum SteamBackendKind { Legacy, Sockets }
    private enum TransportKind { Steam }
    private enum EgmNetResult { EGMT_OK }
    private static class EtgMultiplayerTransportPolicy { public const int LaneCount=4; }
    private static class SteamTransportPolicy { public const int StartDatagramBytes=250,ChannelCount=4; }
    private SteamBackendKind kind; private bool ready;
    private SteamBackendKind SelectedSteamBackendKind(){return kind;}
    private bool SteamSocketsBackendReady {get{return ready;}}
    private string steamSocketsFailure="", ActiveSteamTransportCapability="";
    private string TransportName(TransportKind k){return k.ToString();}
    private void LogBoth(string s){}
    private System.Diagnostics.Stopwatch profileClock=new System.Diagnostics.Stopwatch();
    private class SteamSocketsNative {public EgmNetExports Exports=new EgmNetExports(); public Action close; public int CloseContext(ulong t){close();return 0;} public void Dispose(){} public static string DescribeResult(int i){return "";}}
    private SteamSocketsNative steamSocketsNative=new SteamSocketsNative(); private ulong steamSocketsContextToken=17;
    private class Bridge {public bool steamSocketsFaulted;public string steamSocketsProbeSummary;} private Bridge steamBridgeState=new Bridge();
    private SteamRoomDispositionCore stateCoalescer=new SteamRoomDispositionCore(); private SteamRoomDispositionCore steamRoomDisposition {get{return stateCoalescer;}}
    private class Selection {public void DetachSockets(EtgMultiplayerPlugin o,ITransport t){o.stateCoalescer.value+="detach;";if(o.activeTransport==t)o.activeTransport=null;} public void UnbindSteam(EtgMultiplayerPlugin o){o.stateCoalescer.value+="unbind;";o.activeTransport=null;}}
    private Selection hostTransportSelection=new Selection(); private ITransport activeTransport;
    private static void Check(bool ok,string name){if(!ok)throw new Exception(name);}
    public static void Verify(){
        var p=new EtgMultiplayerPlugin();var q=new EtgMultiplayerPlugin();
        Check(p.steamTransport==null&&p.steamSocketsTransport==null,"null defaults");
        p.kind=SteamBackendKind.Sockets;p.InstallSteamTransport();Check(p.SelectedSteamTransportInstance()==null&&p.steamTransport==null&&SteamP2PTransport.made==0&&SteamSocketsTransport.made==0,"not ready no fallback");
        p.ready=true;p.InstallSteamTransport();var s=p.steamSocketsTransport;p.InstallSteamTransport();
        Check(s!=null&&p.SelectedSteamTransportInstance()==s&&SteamSocketsTransport.made==1&&p.steamTransport==null&&q.steamSocketsTransport==null,"idempotent sockets identity/isolation");
        p.steamBackendTransportSlots.InstallSockets(null,0,null);Check(p.steamSocketsTransport==s&&SteamSocketsTransport.made==1,"core socket reinstallation");
        for(int i=0;i<256;i++){p.InstallSteamTransport();Check(p.SelectedSteamTransportInstance()==s,"warm selection");}
        long before=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<8192;i++){p.InstallSteamTransport();Check(p.SelectedSteamTransportInstance()==s,"hot selection");}
        long allocated=GC.GetAllocatedBytesForCurrentThread()-before;
        Check(allocated==0,"steady-state install/selection allocated "+allocated);
        p.activeTransport=s;s.disposal=delegate{Check(p.activeTransport==null&&p.steamSocketsTransport==s,"disposed before detach or nulled early");p.stateCoalescer.value+="dispose;";throw new Exception("socket");};
        p.steamSocketsNative.close=delegate{Check(p.steamSocketsTransport==null,"context before null");p.stateCoalescer.value+="close;";};
        p.UninstallSteamSocketsBackend();Check(p.stateCoalescer.value=="detach;clear;dispose;error:socket;close;"&&p.steamSocketsNative==null&&p.steamSocketsContextToken==0,"socket teardown order");
        p.kind=SteamBackendKind.Legacy;p.InstallSteamTransport();var l=p.steamTransport;p.InstallSteamTransport();
        Check(l!=null&&p.SelectedSteamTransportInstance()==l&&SteamP2PTransport.made==1&&q.steamTransport==null,"legacy identity/isolation");
        p.steamBackendTransportSlots.InstallLegacy();Check(p.steamTransport==l&&SteamP2PTransport.made==1,"core legacy reinstallation");
        p.kind=SteamBackendKind.Sockets;p.ready=false;p.InstallSteamTransport();Check(p.SelectedSteamTransportInstance()==null&&p.steamTransport==l&&SteamP2PTransport.made==1,"no fallback even with existing legacy");p.kind=SteamBackendKind.Legacy;
        p.activeTransport=s;p.stateCoalescer.value="";l.disposal=delegate{Check(p.steamTransport==l&&p.activeTransport==s,"inactive detach");p.stateCoalescer.value+="dispose;";};
        p.UninstallSteamLegacyBackend();Check(p.activeTransport==s&&p.steamTransport==null&&p.stateCoalescer.value=="dispose;","inactive legacy");
        p.InstallSteamTransport();l=p.steamTransport;p.activeTransport=l;p.stateCoalescer.value="";l.disposal=delegate{Check(p.activeTransport==null&&p.steamTransport==l,"active legacy detach");p.stateCoalescer.value+="dispose;";throw new Exception("legacy");};
        p.UninstallSteamLegacyBackend();p.UninstallSteamLegacyBackend();p.steamBackendTransportSlots.RetireLegacy(p.steamRoomDisposition);Check(p.steamTransport==null&&p.stateCoalescer.value=="unbind;dispose;error:legacy;","legacy order/fault/idempotence");
    }
'@
Add-Type -TypeDefinition ($stub+[Environment]::NewLine+($actual -join [Environment]::NewLine)+"}"+[Environment]::NewLine+$core.ToFullString()+"}") -CompilerOptions '/langversion:5'
[EtgMultiplayer.EtgMultiplayerPlugin]::Verify()
Write-Output ("PASS W8-08 Roslyn C#5 src={0} core slot writes=4 external writes/ref/out=0 negatives=5; 8192 warmed selection/install iterations 0B; in-memory install/selection/teardown passed; readers: {1}" -f $files.Count,(($readers.GetEnumerator() | Sort-Object Name | ForEach-Object {"$($_.Key)=$($_.Value)"}) -join ', '))
