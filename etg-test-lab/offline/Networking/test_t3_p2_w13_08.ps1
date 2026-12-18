#requires -Version 7
using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
$ErrorActionPreference='Stop'
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$opts=[CSharpParseOptions]::Default.WithLanguageVersion([LanguageVersion]::CSharp5)
$src=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../src'))
$v='Presentation/EtgMultiplayerMeduziVisuals.cs'
$a='Presentation/EtgMultiplayerMeduziAnimation.cs'
$j='Presentation/EtgMultiplayerMeduziProjectileVisuals.cs'
$type='MeduziEventSequenceCore'; $owner='meduziEventSequenceCore'; $raw='lastMeduziEventSequence'; $legacy='meduziSequence'
$watched=@($type,$owner,$raw,$legacy)
$sends=@{BroadcastMeduziVisual=$v;CaptureMeduziDistortion=$v;SendMeduziAnimation=$a;SendMeduziProjectileVisual=$j}
$methods=@{}; $roots=@{}; $counts=[Collections.Hashtable]::new([StringComparer]::Ordinal)
function Need($ok,$msg){if(!$ok){throw $msg}}
function Flat($node){($node.DescendantTokens()|ForEach-Object Text) -join ' '}
function FindMember($p,$name){$m=@($p.Members|Where-Object {$_.Identifier.ValueText -ceq $name});Need ($m.Count -eq 1) "member $name";$m[0]}
function Scan([string]$path,[string]$source){
    $tree=[CSharpSyntaxTree]::ParseText($source,$opts,$path)
    Need (@($tree.GetDiagnostics()|Where-Object Severity -eq Error).Count -eq 0) "C#5 parse: $path"
    if($source -cnotmatch 'meduziSequence|[Mm]eduziEventSequence|\\[uU]'){return}
    $root=$tree.GetRoot()
    foreach($tr in $root.DescendantTrivia()){
        if($tr.RawKind -eq [int][SyntaxKind]::DisabledTextTrivia -and $tr.ToString() -cmatch 'meduziSequence|[Mm]eduziEventSequence|\\[uU]'){throw "DISABLED $path"}
    }
    foreach($t in $root.DescendantTokens()){
        $id=$t.ValueText; if($id -cnotin $watched){continue}
        if($path -cnotin @($v,$a,$j)){throw "UNLISTED $path $id"}
        $node=$t.Parent; $anc=@($node.AncestorsAndSelf())
        $cl=($anc|Where-Object {$_ -is [ClassDeclarationSyntax]}|Select-Object -First 1)
        $meth=($anc|Where-Object {$_ -is [MethodDeclarationSyntax]}|Select-Object -First 1)
        $prop=($anc|Where-Object {$_ -is [PropertyDeclarationSyntax]}|Select-Object -First 1)
        $f=$meth.Identifier.ValueText; $className=$cl.Identifier.ValueText
        if($id -ceq $raw){
            if($path -cne $v -or $className -cne $type){throw "RAW $path $f"}
        }elseif($id -ceq $type){
            if($path -cne $v -or ($node -isnot [ClassDeclarationSyntax] -and -not ($anc|Where-Object {$_ -is [FieldDeclarationSyntax]}))){throw "TYPE $path $f"}
        }elseif($id -ceq $legacy){
            $decl=$node -is [PropertyDeclarationSyntax] -and !$f
            $read=$f -ceq 'CaptureMeduziDistortion' -and $node -is [IdentifierNameSyntax] -and $node.Parent -is [BinaryExpressionSyntax] -and $node.Parent.Right -eq $node
            if($path -cne $v -or $className -cne 'EtgMultiplayerPlugin' -or !($decl -or $read)){throw "READER $path $f"}
        }else{
            $allow=$path -ceq $v -and $className -ceq 'EtgMultiplayerPlugin' -and !$f -and $node -is [VariableDeclaratorSyntax]
            if($node -is [IdentifierNameSyntax] -and $node.Parent -is [MemberAccessExpressionSyntax]){
                $access=$node.Parent
                if($path -ceq $v -and $prop.Identifier.ValueText -ceq $legacy -and (Flat $access) -ceq "$owner . Current"){$allow=$true}
                if($f -and $sends[$f] -ceq $path -and $access.Parent -is [InvocationExpressionSyntax] -and (Flat $access.Parent) -ceq "$owner . Next ( )"){$allow=$true}
            }
            if(!$allow){throw "OWNER $path $f"}
        }
        $counts[$id]=1+$counts[$id]
    }
    if($path -cin @($v,$a,$j)){
        $roots[$path]=@($root.DescendantNodes()|Where-Object {$_ -is [ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'})[0]
    }
}
$entries=@(Get-ChildItem -LiteralPath $src -Recurse -Force)
Need (@($entries|Where-Object {$_.LinkType -or ($_.Attributes -band [IO.FileAttributes]::ReparsePoint)}).Count -eq 0) 'unexpected link'
$files=@($entries|Where-Object {!$_.PSIsContainer -and $_.Extension -ieq '.cs'})
foreach($file in $files){Scan ([IO.Path]::GetRelativePath($src,$file.FullName).Replace('\','/')) ([IO.File]::ReadAllText($file.FullName))}
Need ($counts[$raw] -eq 3 -and $counts[$owner] -eq 6 -and $counts[$type] -eq 3 -and $counts[$legacy] -eq 2) 'source identifier totals'
$rootV=$roots[$v];$core=FindMember $rootV $type;$view=FindMember $rootV $legacy
$field=@($rootV.Members|Where-Object {$_ -is [FieldDeclarationSyntax] -and $_.Declaration.Variables[0].Identifier.ValueText -ceq $owner})
Need ($field.Count -eq 1 -and (Flat $field[0]) -ceq "private readonly $type $owner = new $type ( ) ;") 'one per-instance owner'
Need ((Flat $view) -ceq "private uint $legacy { get { return $owner . Current ; } }") 'read-only live surface'
Need ((Flat $core) -ceq "private sealed class $type { private uint $raw ; internal uint Current { get { return $raw ; } } internal uint Next ( ) { return unchecked ( ++ $raw ) ; } }") 'only private uint, preincrement, no reset'
# Original method token hashes from this worktree, before its four increments were moved.
$pin=@{BroadcastMeduziVisual='49292625072DFBD397767D8E80EABEB52DF4780177CBF52778EA31BD7C6DB4AC';CaptureMeduziDistortion='E517E2197411337E9BEF02C41960A91D95BA35ACFF162ECBB5691EB7990F206C';SendMeduziAnimation='729361A81C06BF85C953A8162B358979E347A6AF471026A89BB8E7AD94B7EA82';SendMeduziProjectileVisual='77F3E2439C03DFAF1C9D99F47B684AA01D71949B0DE258DE2C4F3BE201353004'}
foreach($name in $sends.Keys){
    $m=FindMember $roots[$sends[$name]] $name; $methods[$name]=$m
    $code=Flat $m; $call="$owner . Next ( )"
    Need ([regex]::Matches($code,[regex]::Escape($call)).Count -eq 1) "one increment: $name"
    $bytes=[Text.Encoding]::UTF8.GetBytes($code.Replace($call,"++ $legacy"))
    Need ([Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes)) -ceq $pin[$name]) "guard/writer/order/drift: $name"
}
$negative=0
foreach($case in @(@('Other.cs','meduziSequence = 0u;','UNLISTED'),@($a,'F(ref meduziEventSequenceCore);','OWNER'),@($j,'F(out meduziEventSequenceCore);','OWNER'),@($v,'F(meduziEventSequenceCore);','OWNER'),@($v,'lastMeduziEventSequence++;','RAW'),@($v,'meduziSequence++;','READER'),@($v,'meduziEventSequenceCore.Next();','OWNER'))){
    try{Scan $case[0] ('partial class EtgMultiplayerPlugin {void Bad(){'+$case[1]+'}}')}catch{if(!$_.Exception.Message.StartsWith($case[2]+' ')){throw};$negative++;continue}
    throw "negative accepted: $($case[1])"
}
# Compile the actual owner, backing class, read-only view, three production send methods,
# and the exact state-packet sequence write. Unity lookup / transport are in-memory doubles.
$cs=@'
using System;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Collections.Generic;
public class EtgMultiplayerPlugin {
    static class MeduziPresentationWire {
        public const uint Magic=0x4d475445;
        public const int AnimationSize=24,StateSize=32,EventSize=40,ProjectileSize=56;
        public const byte EventMessage=0xcb,UnityAnimation=3,BodyCancelled=4,StoneDistortion=1;
    }
    static class WireProtocol { public const uint Magic=MeduziPresentationWire.Magic; }
    const byte MsgMeduziProjectileVisual=0xcc,MsgMeduziAnimation=0xcd,ProtocolRevision=1;
    const bool MeduziAnimationTraceEnabled=false;
    static class BossChildrenWire {public static uint Key(string name){return 42;}}
    static class ProjectileWire {
        public static void WriteUInt32(byte[] p,int offset,uint n){Buffer.BlockCopy(BitConverter.GetBytes(n),0,p,offset,4);}
        public static void WriteSingle(byte[] p,int offset,float n){Buffer.BlockCopy(BitConverter.GetBytes(n),0,p,offset,4);}
    }
    class AIActor {} class Point { public T GetComponentInParent<T>() where T:new(){return new T();} }
    class MeduziStoneEyesBehavior {public Point shootPoint=new Point();}
    struct Vector2 {public float x,y;}
    readonly Dictionary<uint,byte[]> meduziProjectileLatest=new Dictionary<uint,byte[]>();
    bool hosting=true,reenter,fail;
    bool TryFindEnemyActor(AIActor actor,out int id){id=7;return true;}
    void LogBoth(string s){log=s;}
    string log;byte[] wire;
    void BroadcastWorldPacket(byte[] p){wire=p;if(fail)throw new InvalidOperationException();if(reenter){reenter=false;Anim(1);}}
'@
$nl=[Environment]::NewLine
foreach($m in @($field[0],$view,$core,(FindMember $rootV MeduziWord),(FindMember $roots[$a] MeduziAnimationBytes))){$cs+=$nl+$m.ToString()}
foreach($m in $rootV.Members|Where-Object {$_.Identifier.ValueText -ceq 'WriteMeduzi'}){$cs+=$nl+$m.ToString()}
foreach($k in 'SendMeduziAnimation','CaptureMeduziDistortion','SendMeduziProjectileVisual'){$cs+=$nl+$methods[$k].ToString()}
$stateWrite=@($methods['BroadcastMeduziVisual'].DescendantNodes()|Where-Object {$_ -is [ExpressionStatementSyntax] -and (Flat $_) -ceq "WriteMeduzi ( packet , 8 , $owner . Next ( ) ) ;"})
Need ($stateWrite.Count -eq 1) 'state writer'
$cs+=$nl+'void State(){byte[] packet=new byte[MeduziPresentationWire.StateSize];'+$stateWrite[0].ToString()+'BroadcastWorldPacket(packet);}'
$cs+=@'
    void Anim(int id){SendMeduziAnimation(id,3,1,0f,null);}
    void Stone(){CaptureMeduziDistortion(new MeduziStoneEyesBehavior(),new Vector2(),1,2,3,4);}
    void Proj(){SendMeduziProjectileVisual(8,1,0,0,1,2,3,4,5,6);}
    uint Id(){return BitConverter.ToUInt32(wire,8);}
    static int checks;
    static void Check(bool b,string msg){if(!b)throw new Exception(msg);checks++;}
    public static int Run(){
        var a=new EtgMultiplayerPlugin();var b=new EtgMultiplayerPlugin();
        Check(a.meduziSequence==0 && b.meduziSequence==0 && !Object.ReferenceEquals(a.meduziEventSequenceCore,b.meduziEventSequenceCore),"isolated defaults");
        a.Anim(-1);a.Anim(65536);a.hosting=false;a.Stone();a.hosting=true;
        Check(a.meduziSequence==0 && a.wire==null,"guarded sends do not consume");
        a.Anim(7);Check(a.Id()==1 && a.wire.Length==24 && a.wire[4]==0xcd && a.wire[12]==7,"animation");
        a.Proj();Check(a.Id()==2 && a.wire.Length==56 && a.wire[4]==0xcc && Object.ReferenceEquals(a.wire,a.meduziProjectileLatest[8]),"projectile");
        a.State();Check(a.Id()==3 && a.wire.Length==32,"visual write");
        a.Stone();Check(a.Id()==4 && a.wire.Length==40 && a.wire[4]==0xcb && a.log.EndsWith("seq=4"),"stone");
        a.reenter=true;a.Stone();Check(a.Id()==6 && a.log.EndsWith("seq=6"),"post-broadcast diagnostic reads current value");
        a.fail=true;try{a.Anim(1);throw new Exception("missing throw");}catch(InvalidOperationException){Check(a.meduziSequence==7 && a.Id()==7,"no rollback after throwing send");}a.fail=false;
        b.Proj();Check(b.Id()==1 && a.meduziSequence==7,"independent streams");
        typeof(MeduziEventSequenceCore).GetField("lastMeduziEventSequence",BindingFlags.NonPublic|BindingFlags.Instance).SetValue(a.meduziEventSequenceCore,UInt32.MaxValue-1);
        a.Anim(1);Check(a.Id()==UInt32.MaxValue,"max");
        a.Stone();Check(a.Id()==0 && a.meduziSequence==0 && a.log.EndsWith("seq=0"),"zero sent on wrap");
        a.Proj();Check(a.Id()==1 && b.meduziSequence==1,"continues after zero");
        return checks;
    }
}
'@
Add-Type -TypeDefinition $cs -Language CSharp -CompilerOptions '/langversion:5','/checked+','/warn:0'
$verified=[EtgMultiplayerPlugin]::Run()
"PASS W13-08 src=$($files.Count) fourOffset8Preincrements=4 sameNameReadOnly=1 outsideWrites=0 refOut=0 escapes=0 resetSites=0 senderHashes=$($pin.Count) negatives=$negative CSharp5Runtime=$verified"
