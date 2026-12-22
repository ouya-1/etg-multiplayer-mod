#requires -Version 7
using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
$ErrorActionPreference='Stop'
Add-Type -Path "$PSHOME/Microsoft.CodeAnalysis.dll"
Add-Type -Path "$PSHOME/Microsoft.CodeAnalysis.CSharp.dll"
$opts=[CSharpParseOptions]::Default.WithLanguageVersion([LanguageVersion]::CSharp5)
$src=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../src'))
$a='Session/EtgMultiplayerIdentityAnnouncements.cs'; $i='Session/EtgMultiplayerIdentity.cs'
$b='Session/EtgMultiplayerSessionAuthorityAccess.cs'
$legacy='identityAnnouncementSequence'; $raw='lastIdentityAnnouncementSequence'
$owner='identityAnnouncementSequenceCore'; $type='IdentityAnnouncementSequenceCore'
$watch=@($legacy,$raw,$owner,$type); $counts=[Collections.Hashtable]::new([StringComparer]::Ordinal); $plugins=@{}
function Need($ok,$why){if(!$ok){throw $why}}
function Tok($node){($node.DescendantTokens()|ForEach-Object Text) -join ' '}
function Member($node,$name){
    $m=@($node.Members|Where-Object {$_.Identifier.ValueText -ceq $name})
    Need ($m.Count -eq 1) "missing or ambiguous: $name"
    $m[0]
}
function Scan([string]$path,[string]$source){
    $tree=[CSharpSyntaxTree]::ParseText($source,$opts,$path)
    Need (@($tree.GetDiagnostics()|Where-Object Severity -eq Error).Count -eq 0) "C#5 syntax error: $path"
    if($path -cnotin @($a,$b) -and $source -cnotmatch 'identityAdmission|IdentityAnnouncementAdmission|identityAnnouncementSequence|IdentityAnnouncementSequence|\\[uU]'){return}
    $r=$tree.GetRoot()
    foreach($tr in $r.DescendantTrivia()){
        if($tr.RawKind -eq [int][SyntaxKind]::DisabledTextTrivia -and $tr.ToString() -cmatch 'identityAnnouncementSequence|IdentityAnnouncementSequence|\\[uU]'){throw "forbidden disabled access: $path"}
    }
    if($path -ceq $a){$plugins[$a]=@($r.DescendantNodes()|Where-Object {$_ -is [ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'IdentityAnnouncementAdmission'})[0]}
    if($path -cin @($i,$b)){
        $className=if($path -ceq $i){'ParticipantIdentityFlow'}else{'EtgMultiplayerPlugin'}
        $plugins[$path]=@($r.DescendantNodes()|Where-Object {$_ -is [ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $className})[0]
    }
    foreach($t in $r.DescendantTokens()){
        $id=$t.ValueText
        # The short field name is meaningful only on this admission state. Do not confuse it with unrelated wire Sequence fields.
        if($id -cin @('identityAdmission','IdentityAnnouncementAdmission') -and $path -cnotin @($a,$b)){throw "forbidden admission state escape: $path"}
        if($id -ceq 'Sequence' -and $path -cin @($a,$b)){
            $parent=$t.Parent
            $ok=$path -ceq $a -and $parent -is [VariableDeclaratorSyntax] -and (Tok $parent) -ceq "Sequence = new $type ( )"
            if($path -ceq $a -and $parent.Parent.Parent -is [InvocationExpressionSyntax] -and (Tok $parent.Parent.Parent) -ceq 'Sequence . Reset ( )'){
                $method=@($parent.Ancestors()|Where-Object {$_ -is [MethodDeclarationSyntax]}|Select-Object -First 1)[0]
                $ok=$method.Identifier.ValueText -ceq 'Reset' -and $method.Parent.Identifier.ValueText -ceq 'State'
            }
            if($path -ceq $b -and $parent.Parent -is [MemberAccessExpressionSyntax] -and (Tok $parent.Parent) -ceq 'identityAdmission . Sequence'){
                $prop=@($parent.Ancestors()|Where-Object {$_ -is [PropertyDeclarationSyntax]}|Select-Object -First 1)[0]
                $ok=$prop.Identifier.ValueText -ceq $owner
            }
            if(!$ok){throw "forbidden admission sequence access: $path"}
            $counts['admissionSequenceUses']=1+$counts['admissionSequenceUses']
        }
        if($id -cnotin $watch){continue}
        if($id -ceq $legacy -or $path -cnotin @($a,$i,$b)){throw "forbidden external/legacy access: $path $id"}
        $p=$t.Parent
        $cl=@($p.AncestorsAndSelf()|Where-Object {$_ -is [TypeDeclarationSyntax]}|Select-Object -First 1)[0].Identifier.ValueText
        $m=@($p.AncestorsAndSelf()|Where-Object {$_ -is [MethodDeclarationSyntax]}|Select-Object -First 1)[0].Identifier.ValueText
        if($id -ceq $raw){
            if($path -cne $a -or $cl -cne $type){throw "forbidden raw access: $path $m"}
        }elseif($id -ceq $type){
            $prop=@($p.AncestorsAndSelf()|Where-Object {$_ -is [PropertyDeclarationSyntax]}|Select-Object -First 1)
            if($m -or !(($path -ceq $a -and $cl -cin @('State',$type)) -or ($path -ceq $b -and $prop.Count -eq 1 -and $prop[0].Identifier.ValueText -ceq $owner))){throw "forbidden type escape: $path $m"}
        }else{
            $allowed=$cl -ceq 'EtgMultiplayerPlugin' -and $path -ceq $b -and !$m -and $p -is [PropertyDeclarationSyntax]
            if($path -ceq $b -and $cl -ceq 'ParticipantIdentityPort' -and !$m){
                $bridgeProp=@($p.AncestorsAndSelf()|Where-Object {$_ -is [PropertyDeclarationSyntax]})[0]
                $allowed=(Tok $bridgeProp) -ceq "internal EtgMultiplayer . IdentityAnnouncementAdmission . $type $owner { get { return owner . $owner ; } }"
            }
            if($cl -ceq 'ParticipantIdentityFlow' -and $p.Parent -is [MemberAccessExpressionSyntax] -and $p.Parent.Parent -is [MemberAccessExpressionSyntax] -and $p.Parent.Parent.Parent -is [InvocationExpressionSyntax]){
                $call=Tok $p.Parent.Parent.Parent
                if($path -ceq $i -and $m -ceq 'BuildIdentityPacket' -and $call -ceq "port . $owner . AdvanceForPacket ( )"){$allowed=$true}
            }
            if(!$allowed){throw "forbidden owner write/ref/out/escape: $path $m"}
        }
        $counts[$id]=1+$counts[$id]
    }
}
$entries=@(Get-ChildItem -LiteralPath $src -Recurse -Force)
Need (@($entries|Where-Object {$_.Attributes -band [IO.FileAttributes]::ReparsePoint}).Count -eq 0) 'source link'
$files=@($entries|Where-Object {!$_.PSIsContainer -and $_.Extension -ieq '.cs'})
foreach($f in $files){Scan ([IO.Path]::GetRelativePath($src,$f.FullName).Replace('\','/')) ([IO.File]::ReadAllText($f.FullName))}
Need ($counts['admissionSequenceUses'] -eq 3 -and $counts[$raw] -eq 6 -and $counts[$owner] -eq 4 -and $counts[$type] -eq 5 -and !$counts[$legacy]) 'unexpected source identifier counts'
$svc=$plugins[$a]; $na=$plugins[$b]; $ni=$plugins[$i]
$wirePath=Join-Path $src 'Networking/IdentityAnnouncementWire.cs'
$wireNode=[CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($wirePath),$opts).GetRoot().Members[0].Members[0]
$wireReader=Member $wireNode IsCompletePacket
$wireParams = ($wireReader.ParameterList.DescendantTokens() | Where-Object { $_.Text.Length } | ForEach-Object Text) -join ' '
Need ($wireParams -ceq '( byte [ ] packet , byte message , int maxPeers , int maxCharacter )') "wire parameter list/order: $wireParams"
$state=Member $svc State
$core=Member $svc $type
$decl=@($state.Members|Where-Object {$_ -is [FieldDeclarationSyntax] -and $_.Declaration.Type.ToString() -ceq $type})
Need ($decl.Count -eq 1 -and (Tok $decl[0]) -ceq "internal readonly $type Sequence = new $type ( ) ;") 'one readonly nonstatic owner'
Need ((Tok $core) -ceq "internal sealed class $type { private uint $raw ; internal uint AdvanceForPacket ( ) { unchecked { $raw ++ ; if ( $raw == 0u ) $raw ++ ; return $raw ; } } internal void Reset ( ) { $raw = 0u ; } }") 'only one private scalar, never a ref or collection'
# Pin the pre-refactor token streams. Reverse just the allocation/reset calls in memory.
$hashes=@{BuildIdentityPacket='DBA8B7C552BD54D3E617729A91231FC20390491AB9A2E00A8130B0C6C5732873'; ResetIdentityAnnouncements='E73A6BDFEA81E4F731512361F4AB5C289E4640A186D42B769E432FE0419CDD57'; EnsureIdentityAnnouncementNamespace='90C317491C27C1CDC1BC2890B8564C3C80F73339AA1816E8489B81B8D63E9301'; IsCompleteIdentityPacket='1AD8E8B7E6595B405D38995251221B4B821102819F65D342059CB4F412BD9C06'; HandleIdentityAnnouncement='5EF455637539BCF46D9C652A45973903C7884EE77C03085FB9151AE12649E184'}
function Field($cls,$n){$v=@($cls.Members.Where({$_ -is [FieldDeclarationSyntax] -and $_.Declaration.Variables[0].Identifier.ValueText -ceq $n}));Need ($v.Count -eq 1) "field $n";$v[0]}
Need ((Tok (Field $na identityAdmission)) -ceq 'private readonly IdentityAnnouncementAdmission . State identityAdmission = new IdentityAnnouncementAdmission . State ( ) ;') 'isolated admission owner'
Need ((Tok (Member $na $owner)) -ceq "private IdentityAnnouncementAdmission . $type $owner { get { return identityAdmission . Sequence ; } }") 'getter-only sequence bridge'
$access=Member $na IdentityAnnouncementAccess
Need ((Tok (Field $access PacketMagic)) -ceq 'internal const uint PacketMagic = Magic ;' -and (Tok (Field $access IdentityMessage)) -ceq 'internal const byte IdentityMessage = MsgIdentity , MaxCharacter = MaxLobbyCharacterIdentity , Revision = ProtocolRevision ;' -and (Tok (Field $access Timeout)) -ceq 'internal const float Timeout = PeerTimeout ;') 'packet constant adapters'
foreach($item in @(@('ReadId','return ReadParticipantId ( packet , offset ) ;'),@('Build','return owner . BuildIdentityPacket ( slot , character , participant ) ;'),@('Send','owner . SendTo ( packet , to ) ;'))){
    Need ((Tok (Member $access $item[0]).Body) -ceq ('{ '+$item[1]+' }')) "access adapter $($item[0])"
}
foreach($item in @(@('Client','IsClient'),@('Peers','peers'))){
    Need ((Tok (Member $access $item[0]).AccessorList) -ceq ('{ get { return owner . '+$item[1]+' ; } }')) "access property $($item[0])"
}
$body=Tok (Member $state Reset).Body
$body=$body.Substring(2,$body.Length-4).Replace('Wire = wire','identityAnnouncementWire = WIRE').Replace('Cursors','identityAnnouncements').Replace('Retired','retiredIdentityBindings').Replace('Sequence . Reset',"$owner . Reset").Replace('Roster . Reset','identityRosterCore . Reset').Replace('announcements .','rosterAnnouncements .')
$control=Tok (Member $svc EnsureNamespace).Body
Need ($control -ceq '{ if ( wire == Guid . Empty ) return false ; if ( state . Wire != wire ) state . Reset ( wire , announcements ) ; return true ; }') 'namespace gate / consolidated reset'
foreach($key in $hashes.Keys){
    $node=if($key -ceq 'BuildIdentityPacket'){Member $ni $key}else{Member $na $key}
    $flat=Tok $node
    if($key -ceq 'BuildIdentityPacket'){
        $flat=($flat -creplace '^internal static (byte \[\s+\]) BuildIdentityPacket \( EtgMultiplayerPlugin \. ParticipantIdentityPort port , ', 'private $1 BuildIdentityPacket ( ').
            Replace('port . ','').Replace('LocalOriginBinding ( port )','LocalOriginBinding ( )').Replace('EtgMultiplayerPlugin . Peer','Peer')
    }
    $flat=$flat.Replace("IdentityWireBits . Write ( packet , 48 , $owner . AdvanceForPacket ( ) ) ;","$legacy ++ ; if ( $legacy == 0u ) $legacy ++ ; IdentityWireBits . Write ( packet , 48 , $legacy ) ;").Replace("$owner . Reset ( ) ;","$legacy = 0 ;")
    if($key -ceq 'ResetIdentityAnnouncements'){
        # #3342 adds exactly this Site7 cleanup before the unchanged identity reset.
        $audioReset='retiredProjectileOrigins . Clear ( ) ; retiredProjectileOrder . Clear ( ) ; retiredProjectileWire = System . Guid . Empty ; retiredProjectileEpoch = 0 ;'
        Need ((Tok $node.Body) -ceq "{ $audioReset identityAdmission . Reset ( System . Guid . Empty , rosterAnnouncements ) ; }") 'exact Site7 cleanup then explicit identity reset'
        $flat=$flat.Replace("$audioReset ",'')
        $flat=$flat.Replace('identityAdmission . Reset ( System . Guid . Empty , rosterAnnouncements ) ;',$body.Replace('WIRE','Guid . Empty'))
    }elseif($key -ceq 'EnsureIdentityAnnouncementNamespace'){
        $flat=$flat.Replace('return IdentityAnnouncementAdmission . EnsureNamespace ( identityAdmission , wireSessionId , rosterAnnouncements ) ;',('if ( wireSessionId == Guid . Empty ) return false ; if ( identityAnnouncementWire == wireSessionId ) return true ; '+$body.Replace('WIRE','wireSessionId')+' return true ;'))
    }elseif($key -ceq 'IsCompleteIdentityPacket'){
        Need ((Tok (Member $svc IsCompletePacket).Body) -ceq '{ return IdentityAnnouncementWire . IsCompletePacket ( packet , Access . IdentityMessage , EtgMultiplayerPlugin . MaxPeers , Access . MaxCharacter ) ; }') 'admission uses the production wire and its host limits'
        $impl=(Tok (Member $wireNode IsCompletePacket).Body).Replace(' Size',' IdentityAnnouncementSize').Replace('WireProtocol . Magic','Magic').Replace(' == message',' == MsgIdentity').Replace('maxPeers','MaxPeers').Replace('maxCharacter','MaxLobbyCharacterIdentity').Replace('WireProtocol . Revision','ProtocolRevision').Replace('EnvelopeCodec . ReadGuid','ReadParticipantId')
        $flat=$flat.Replace('{ return IdentityAnnouncementWire . IsCompletePacket ( packet , MsgIdentity , MaxPeers , MaxLobbyCharacterIdentity ) ; }',$impl)
    }elseif($key -ceq 'HandleIdentityAnnouncement'){
        $impl=(Tok (Member $svc Handle).Body).Replace('Accept ( live ,','AcceptIdentityAnnouncement (').Replace('live . Client','IsClient').Replace('live . Build','BuildIdentityPacket').Replace('Current ( live ,','IdentityAnnouncementCurrent (').Replace('live . Peers','peers').Replace('Access . Timeout','PeerTimeout').Replace('live . Send','SendTo')
        $flat=$flat.Replace('{ IdentityAnnouncementAdmission . Handle ( new IdentityAnnouncementAccess ( this ) , packet , from ) ; }',$impl)
    }
    $flat=$flat.Replace("$owner . Reset ( ) ;","$legacy = 0 ;")
    $hash=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($flat)))
    Need ($hash -ceq $hashes[$key]) "production guard/order/packet layout changed: $key"
}
$negative=0
foreach($case in @(@('Other.cs',"$legacy = 1u;",'forbidden external/legacy access:'),@('Other.cs',"$raw++;",'forbidden external/legacy access:'),@($i,"F(ref $owner);",'forbidden owner write/ref/out/escape:'),@($a,"F(out $owner);",'forbidden owner write/ref/out/escape:'),@($a,"F($owner);",'forbidden owner write/ref/out/escape:'),@($i,"$raw = 1u;",'forbidden raw access:'),@($b,'F(identityAdmission.Sequence);','forbidden admission sequence access:'),@($a,'F(live.State.Sequence);','forbidden admission sequence access:'),@('Other.cs','F(identityAdmission.Sequence);','forbidden admission state escape:'))){
    try{Scan $case[0] ('partial class EtgMultiplayerPlugin {void Bad(){'+$case[1]+'}}')}catch{if(!$_.Exception.Message.StartsWith($case[2])){throw};$negative++;continue}
    throw "negative control passed incorrectly: $($case[1])"
}
# Run unmodified production Build/Reset/Ensure, wire writer and actual Core. Only the surrounding plugin is stubbed.
$cs=@'
using System;
using System.Reflection;
using System.Runtime.InteropServices;
public class EtgMultiplayerPlugin {
    const int MaxPeers=3, MaxLobbyCharacterIdentity=9, PacketSize=8;
    const byte ProtocolRevision=18, MsgIdentity=10;
    class Vector3 { internal static Vector3 zero = new Vector3(); }
    class Peer { internal bool contentVerified; internal Guid participantId; internal uint originBinding; }
    internal class IdentityRosterCore { public int calls; public void Reset(){calls++;} }
    internal class RosterAnnouncementLedgerCore { public int calls; public void InvalidateReceivedRoster(){calls++;} }
    internal class IdentityAnnouncementCursor {}
    readonly RosterAnnouncementLedgerCore rosterAnnouncements=new RosterAnnouncementLedgerCore();
    Guid wireSessionId,participantId=Guid.NewGuid();
    bool IsClient, hosting=true,sessionStarted=true,throwBuild;
    byte mySlot; uint sessionEpoch=27, lastRosterRevision=30, rosterRevision=31, binding=42;
    Peer peer;
    Peer FindPeerBySlot(int s){return peer;}
    uint LocalOriginBinding(){return binding;}
    byte[] BuildPacket(byte tag,byte s,Vector3 v,byte ch){if(throwBuild)throw new InvalidOperationException("early");return new byte[]{0,0,0,0,tag,s,ch,0};}
'@
$size=@($na.Members|Where-Object {$_ -is [FieldDeclarationSyntax] -and $_.Declaration.Variables[0].Identifier.ValueText -ceq 'IdentityAnnouncementSize'})[0]
$cs += [Environment]::NewLine + 'internal static class IdentityAnnouncementWire { ' + (Field $wireNode Size).ToString() + ' }'
$cs += [Environment]::NewLine + 'internal static class IdentityAnnouncementAdmission {' + [Environment]::NewLine
foreach($n in @((Field $svc Size),$state,$core,(Member $svc EnsureNamespace))){$cs += $n.ToString()+[Environment]::NewLine}
$cs += '}'+[Environment]::NewLine
foreach($n in @((Field $na identityAdmission),(Member $na identityAnnouncementWire),(Member $na identityAnnouncements),(Member $na retiredIdentityBindings),(Member $na $owner),(Member $na identityRosterCore),$size,(Member $ni IdentityWireBits),(Member $na ResetIdentityAnnouncements),(Member $na EnsureIdentityAnnouncementNamespace))){$cs+=[Environment]::NewLine+$n.ToString()}
foreach($name in 'retiredProjectileOrigins','retiredProjectileOrder','retiredProjectileWire','retiredProjectileEpoch'){$cs+=[Environment]::NewLine+(Field $na $name).ToString()}
# Flatten only the typed host port onto the offline plugin fixture.
$build=(Member $ni BuildIdentityPacket).ToString().Replace('internal static byte[] BuildIdentityPacket(EtgMultiplayerPlugin.ParticipantIdentityPort port, ', 'private byte[] BuildIdentityPacket(').
    Replace('port.','').Replace('LocalOriginBinding(port)','LocalOriginBinding()').Replace('EtgMultiplayerPlugin.Peer','Peer')
$cs += [Environment]::NewLine + $build
$cs+=@'

    static readonly FieldInfo seq=typeof(IdentityAnnouncementAdmission.IdentityAnnouncementSequenceCore).GetField("lastIdentityAnnouncementSequence",BindingFlags.Instance|BindingFlags.NonPublic);
    uint Value(){return (uint)seq.GetValue(identityAnnouncementSequenceCore);}
    static int checks;
    static void Check(bool ok,string msg){if(!ok)throw new Exception(msg);checks++;}
    uint Build(int slot,Guid id){byte[] p=BuildIdentityPacket(slot,2,id);return p==null?0u:BitConverter.ToUInt32(p,48);}
    bool Dirty(){return identityAnnouncements[1]!=null && retiredIdentityBindings[1]!=0;}
    void Mark(){identityAnnouncements[1]=new IdentityAnnouncementCursor(); retiredIdentityBindings[1]=99;}
    bool Clean(){return identityAnnouncements[1]==null && retiredIdentityBindings[1]==0;}
    public static int Verify(){
        var a=new EtgMultiplayerPlugin();var b=new EtgMultiplayerPlugin();
        Check(a.Value()==0 && b.Value()==0 && !object.ReferenceEquals(a.identityAnnouncementSequenceCore,b.identityAnnouncementSequenceCore),"isolated defaults");
        a.Mark();Check(a.Build(0,a.participantId)==0 && a.Value()==0 && a.Dirty() && a.identityRosterCore.calls==0,"empty wire leaves state");
        a.wireSessionId=Guid.NewGuid(); Guid other=Guid.NewGuid();
        Check(a.Build(-1,a.participantId)==0 && a.Build(4,a.participantId)==0 && a.BuildIdentityPacket(0,10,a.participantId)==null && a.Build(0,Guid.Empty)==0 && a.Dirty(),"early envelope guards");
        Check(a.Build(0,other)==0 && a.Clean() && a.Value()==0 && a.identityRosterCore.calls==1 && a.rosterAnnouncements.calls==1,"changed namespace resets before binding failure");
        a.binding=0;Check(a.Build(0,a.participantId)==0 && a.Value()==0,"local zero binding");
        a.hosting=false;Check(a.Build(0,a.participantId)==0 && a.Value()==0,"inactive host");a.hosting=true;a.binding=42;
        Check(a.Build(1,other)==0 && a.Value()==0,"missing remote");
        a.peer=new Peer{participantId=other};Check(a.Build(1,other)==0 && a.Value()==0,"remote unverified");
        a.peer.contentVerified=true; Check(a.Build(1,a.participantId)==0 && a.Build(1,other)==0 && a.Value()==0,"remote wrong identity/zero binding");
        a.throwBuild=true;try{a.Build(0,a.participantId);throw new Exception("early throw missing");}catch(InvalidOperationException){Check(a.Value()==0,"header exception cannot consume");}a.throwBuild=false;
        var packet=a.BuildIdentityPacket(0,2,a.participantId);
        Check(packet.Length==56 && packet[7]==ProtocolRevision && BitConverter.ToUInt32(packet,24)==42 && BitConverter.ToUInt32(packet,44)==27 && BitConverter.ToUInt32(packet,48)==1 && BitConverter.ToUInt32(packet,52)==31,"unsent real wire packet");
        a.peer.originBinding=77; Check(a.Build(1,other)==2 && b.Value()==0,"host forward consumes even without send");
        a.Mark();Check(a.EnsureIdentityAnnouncementNamespace() && a.Dirty() && a.Value()==2 && a.identityRosterCore.calls==1 && a.rosterAnnouncements.calls==1,"same namespace retains all");
        a.IsClient=true;a.hosting=false;a.mySlot=1;
        Check(a.Build(2,other)==0 && a.Build(1,other)==0 && a.Value()==2,"client cannot name others");
        var cp=a.BuildIdentityPacket(1,2,a.participantId);
        Check(BitConverter.ToUInt32(cp,48)==3 && BitConverter.ToUInt32(cp,52)==30,"client roster revision");
        seq.SetValue(a.identityAnnouncementSequenceCore,uint.MaxValue-1);
        Check(a.Build(1,a.participantId)==uint.MaxValue && a.Build(1,a.participantId)==1 && a.Build(1,a.participantId)==2,"uint wrap skips zero");
        b.wireSessionId=Guid.NewGuid();Check(b.Build(0,b.participantId)==1 && a.Value()==2,"second instance independent");
        a.wireSessionId=Guid.Empty;Check(!a.EnsureIdentityAnnouncementNamespace() && a.Dirty() && a.Value()==2,"empty wire while active is not a reset");
        a.wireSessionId=Guid.NewGuid(); Check(a.EnsureIdentityAnnouncementNamespace() && a.Clean() && a.Value()==0 && a.identityRosterCore.calls==2 && a.rosterAnnouncements.calls==2,"changed wire reset all");
        Check(a.Build(1,a.participantId)==1,"first in new namespace");a.Mark();
        a.ResetIdentityAnnouncements();Check(a.identityAnnouncementWire==Guid.Empty && a.Clean() && a.Value()==0 && a.identityRosterCore.calls==3 && a.rosterAnnouncements.calls==3 && b.Value()==1,"explicit reset and isolation");
        return checks;
    }
}
'@
Add-Type -TypeDefinition $cs -Language CSharp -CompilerOptions '/langversion:5','/checked+','/warn:0'
$runtime=[EtgMultiplayerPlugin]::Verify()
"PASS W12-08 src=$($files.Count) outsideWrites=0 refOut=0 escapes=0 outsideReaders=0 allocationSites=1 resetSites=2 negative=$negative orderHashes=$($hashes.Count) CSharp5Runtime=$runtime"
