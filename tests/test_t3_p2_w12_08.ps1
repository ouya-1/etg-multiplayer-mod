#requires -Version 7
using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
$ErrorActionPreference='Stop'
Add-Type -Path "$PSHOME/Microsoft.CodeAnalysis.dll"
Add-Type -Path "$PSHOME/Microsoft.CodeAnalysis.CSharp.dll"
$opts=[CSharpParseOptions]::Default.WithLanguageVersion([LanguageVersion]::CSharp5)
$src=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../src'))
$a='Session/EtgMultiplayerIdentityAnnouncements.cs'; $i='Session/EtgMultiplayerIdentity.cs'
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
    if($source -cnotmatch 'identityAnnouncementSequence|IdentityAnnouncementSequence|\\[uU]'){return}
    $r=$tree.GetRoot()
    foreach($tr in $r.DescendantTrivia()){
        if($tr.RawKind -eq [int][SyntaxKind]::DisabledTextTrivia -and $tr.ToString() -cmatch 'identityAnnouncementSequence|IdentityAnnouncementSequence|\\[uU]'){throw "forbidden disabled access: $path"}
    }
    if($path -cin @($i,$a)){
        $plugins[$path]=@($r.DescendantNodes()|Where-Object {$_ -is [ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'})[0]
    }
    foreach($t in $r.DescendantTokens()){
        $id=$t.ValueText
        if($id -cnotin $watch){continue}
        if($id -ceq $legacy -or $path -cnotin @($a,$i)){throw "forbidden external/legacy access: $path $id"}
        $p=$t.Parent
        $cl=@($p.AncestorsAndSelf()|Where-Object {$_ -is [ClassDeclarationSyntax]}|Select-Object -First 1)[0].Identifier.ValueText
        $m=@($p.AncestorsAndSelf()|Where-Object {$_ -is [MethodDeclarationSyntax]}|Select-Object -First 1)[0].Identifier.ValueText
        if($id -ceq $raw){
            if($path -cne $a -or $cl -cne $type){throw "forbidden raw access: $path $m"}
        }elseif($id -ceq $type){
            if($path -cne $a -or $m){throw "forbidden type escape: $path $m"}
        }else{
            $allowed=$cl -ceq 'EtgMultiplayerPlugin' -and $path -ceq $a -and !$m -and $p -is [VariableDeclaratorSyntax]
            if($cl -ceq 'EtgMultiplayerPlugin' -and $p.Parent -is [MemberAccessExpressionSyntax] -and $p.Parent.Parent -is [InvocationExpressionSyntax]){
                $call=Tok $p.Parent.Parent
                if($path -ceq $i -and $m -ceq 'BuildIdentityPacket' -and $call -ceq "$owner . AdvanceForPacket ( )"){$allowed=$true}
                if($path -ceq $a -and $m -cin @('EnsureIdentityAnnouncementNamespace','ResetIdentityAnnouncements') -and $call -ceq "$owner . Reset ( )"){$allowed=$true}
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
Need ($counts[$raw] -eq 6 -and $counts[$owner] -eq 4 -and $counts[$type] -eq 3 -and !$counts[$legacy]) 'unexpected source identifier counts'
$na=$plugins[$a]; $ni=$plugins[$i]
$core=Member $na $type
$decl=@($na.Members|Where-Object {$_ -is [FieldDeclarationSyntax] -and $_.Declaration.Type.ToString() -ceq $type})
Need ($decl.Count -eq 1 -and (Tok $decl[0]) -ceq "private readonly $type $owner = new $type ( ) ;") 'one readonly nonstatic owner'
Need ((Tok $core) -ceq "private sealed class $type { private uint $raw ; internal uint AdvanceForPacket ( ) { unchecked { $raw ++ ; if ( $raw == 0u ) $raw ++ ; return $raw ; } } internal void Reset ( ) { $raw = 0u ; } }") 'only one private scalar, never a ref or collection'
# Pin the pre-refactor token streams. Reverse just the allocation/reset calls in memory.
$hashes=@{BuildIdentityPacket='DBA8B7C552BD54D3E617729A91231FC20390491AB9A2E00A8130B0C6C5732873'; ResetIdentityAnnouncements='E73A6BDFEA81E4F731512361F4AB5C289E4640A186D42B769E432FE0419CDD57'; EnsureIdentityAnnouncementNamespace='90C317491C27C1CDC1BC2890B8564C3C80F73339AA1816E8489B81B8D63E9301'; IsCompleteIdentityPacket='1AD8E8B7E6595B405D38995251221B4B821102819F65D342059CB4F412BD9C06'; HandleIdentityAnnouncement='5EF455637539BCF46D9C652A45973903C7884EE77C03085FB9151AE12649E184'}
foreach($key in $hashes.Keys){
    $node=if($key -ceq 'BuildIdentityPacket'){Member $ni $key}else{Member $na $key}
    $flat=(Tok $node).Replace("IdentityWireBits . Write ( packet , 48 , $owner . AdvanceForPacket ( ) ) ;","$legacy ++ ; if ( $legacy == 0u ) $legacy ++ ; IdentityWireBits . Write ( packet , 48 , $legacy ) ;").Replace("$owner . Reset ( ) ;","$legacy = 0 ;")
    $hash=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($flat)))
    Need ($hash -ceq $hashes[$key]) "production guard/order/packet layout changed: $key"
}
$negative=0
foreach($case in @(@('Other.cs',"$legacy = 1u;",'forbidden external/legacy access:'),@('Other.cs',"$raw++;",'forbidden external/legacy access:'),@($i,"F(ref $owner);",'forbidden owner write/ref/out/escape:'),@($a,"F(out $owner);",'forbidden owner write/ref/out/escape:'),@($a,"F($owner);",'forbidden owner write/ref/out/escape:'),@($i,"$raw = 1u;",'forbidden raw access:'))){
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
    class Roster { public int calls; public void Reset(){calls++;} public void InvalidateReceivedRoster(){calls++;} }
    readonly Roster identityRosterCore=new Roster(), rosterAnnouncements=new Roster();
    readonly object[] identityAnnouncements=new object[4];
    readonly uint[] retiredIdentityBindings=new uint[4];
    Guid wireSessionId,identityAnnouncementWire,participantId=Guid.NewGuid();
    bool IsClient, hosting=true,sessionStarted=true,throwBuild;
    byte mySlot; uint sessionEpoch=27, lastRosterRevision=30, rosterRevision=31, binding=42;
    Peer peer;
    Peer FindPeerBySlot(int s){return peer;}
    uint LocalOriginBinding(){return binding;}
    byte[] BuildPacket(byte tag,byte s,Vector3 v,byte ch){if(throwBuild)throw new InvalidOperationException("early");return new byte[]{0,0,0,0,tag,s,ch,0};}
'@
$size=@($na.Members|Where-Object {$_ -is [FieldDeclarationSyntax] -and $_.Declaration.Variables[0].Identifier.ValueText -ceq 'IdentityAnnouncementSize'})[0]
foreach($n in @($size,$decl[0],$core,(Member $ni IdentityWireBits),(Member $ni BuildIdentityPacket),(Member $na ResetIdentityAnnouncements),(Member $na EnsureIdentityAnnouncementNamespace))){$cs+=[Environment]::NewLine+$n.ToString()}
$cs+=@'

    static readonly FieldInfo seq=typeof(IdentityAnnouncementSequenceCore).GetField("lastIdentityAnnouncementSequence",BindingFlags.Instance|BindingFlags.NonPublic);
    uint Value(){return (uint)seq.GetValue(identityAnnouncementSequenceCore);}
    static int checks;
    static void Check(bool ok,string msg){if(!ok)throw new Exception(msg);checks++;}
    uint Build(int slot,Guid id){byte[] p=BuildIdentityPacket(slot,2,id);return p==null?0u:BitConverter.ToUInt32(p,48);}
    bool Dirty(){return identityAnnouncements[1]!=null && retiredIdentityBindings[1]!=0;}
    void Mark(){identityAnnouncements[1]=new object(); retiredIdentityBindings[1]=99;}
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
