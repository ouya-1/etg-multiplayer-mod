#requires -Version 7
using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
$ErrorActionPreference='Stop'
Add-Type -Path "$PSHOME/Microsoft.CodeAnalysis.dll"
Add-Type -Path "$PSHOME/Microsoft.CodeAnalysis.CSharp.dll"
$options=[CSharpParseOptions]::Default.WithLanguageVersion([LanguageVersion]::CSharp5)
$src=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../src'))
$native='Gameplay/Combat/EtgMultiplayerProjectileReflectionNative.cs'
$callers='Gameplay/Combat/EtgMultiplayerProjectileReflectionCallers.cs'
$owner='reflectionClientTailSkipLatch'; $raw='skipPendingForReflectionTail'; $type='ReflectionClientTailSkipLatchCore'
$legacy='clientReflectionTailSkipped'
$watch=@($owner,$raw,$type,$legacy)
$counts=@{}; $plugins=@{}
function Need($ok,$why){if(!$ok){throw $why}}
function Tokens($node){($node.DescendantTokens()|ForEach-Object Text) -join ' '}
function Member($plugin,$name){
    $m=@($plugin.Members|Where-Object {$_.Identifier.ValueText -ceq $name})
    Need ($m.Count -eq 1) "missing or ambiguous member: $name"
    $m[0]
}
function Scan($path,[string]$source){
    $tree=[CSharpSyntaxTree]::ParseText($source,$options,$path)
    if($source -cnotmatch 'clientReflectionTailSkipped|reflectionClientTailSkipLatch|skipPendingForReflectionTail|ReflectionClientTailSkipLatchCore|\\[uU]'){return}
    $r=$tree.GetRoot()
    Need (@($tree.GetDiagnostics()|Where-Object Severity -eq 'Error').Count -eq 0) "C#5 syntax: $path"
    foreach($tr in $r.DescendantTrivia()){
        if($tr.RawKind -eq [int][SyntaxKind]::DisabledTextTrivia -and $tr.ToString() -cmatch 'clientReflectionTailSkipped|reflectionClientTailSkipLatch|skipPendingForReflectionTail|ReflectionClientTailSkipLatchCore|\\[uU]'){throw "forbidden disabled source: $path"}
    }
    if($path -cin @($native,$callers)){$plugins[$path]=$r.Members[0].Members[0]}
    foreach($t in $r.DescendantTokens()){
        $id=$t.ValueText
        if($id -cnotin $watch){continue}
        if($id -ceq $legacy -or $path -cnotin @($native,$callers)){throw "forbidden legacy/external access: $path $id"}
        $cl=@($t.Parent.AncestorsAndSelf()|Where-Object {$_ -is [ClassDeclarationSyntax]}|Select-Object -First 1)[0]
        $m=@($t.Parent.AncestorsAndSelf()|Where-Object {$_ -is [MethodDeclarationSyntax]}|Select-Object -First 1)[0]
        $method=$m.Identifier.ValueText
        if($id -ceq $raw){
            if($path -cne $native -or $cl.Identifier.ValueText -cne $type){throw "forbidden raw access: $path $method"}
        }elseif($id -ceq $type){
            if($path -cne $native -or $null -ne $m){throw "forbidden core access: $path $method"}
        }else{
            if($cl.Identifier.ValueText -cne 'EtgMultiplayerPlugin'){throw "forbidden owner context: $path"}
            $p=$t.Parent
            if($path -ceq $native -and $p -is [VariableDeclaratorSyntax] -and $null -eq $m){}
            elseif($path -ceq $native -and $method -ceq 'BeforeProjectileReflection' -and $p.Parent.Parent -is [InvocationExpressionSyntax] -and (Tokens $p.Parent.Parent) -cin @('reflectionClientTailSkipLatch . ClearForEntry ( )','reflectionClientTailSkipLatch . MarkSkipped ( )')){}
            elseif($path -ceq $callers -and $method -ceq 'ProjectileReflectionTailAllowed' -and $p.Parent.Parent.Parent -is [InvocationExpressionSyntax] -and (Tokens $p.Parent.Parent.Parent) -ceq 'plugin . reflectionClientTailSkipLatch . TryConsumeSkip ( )'){}
            else{throw "forbidden owner escape, write or ref/out: $path $method"}
        }
        $counts[$id]=1+$counts[$id]
    }
}
$entries=@(Get-ChildItem -LiteralPath $src -Recurse -Force)
Need (@($entries|Where-Object {($_.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0}).Count -eq 0) 'source tree contains a reparse point'
$files=@($entries|Where-Object {!$_.PSIsContainer -and $_.Extension -ieq '.cs'})
foreach($f in $files){Scan ([IO.Path]::GetRelativePath($src,$f.FullName).Replace('\','/')) ([IO.File]::ReadAllText($f.FullName))}
Need ($counts[$owner] -eq 5 -and $counts[$type] -eq 3 -and $counts[$raw] -eq 5 -and !$counts[$legacy]) 'unexpected declarations/owner references/core shape'
$negative=0
foreach($bad in @('clientReflectionTailSkipped=true;','skipPendingForReflectionTail=true;','F(ref skipPendingForReflectionTail);','F(out reflectionClientTailSkipLatch);','F(reflectionClientTailSkipLatch);','reflectionClientTailSkipLatch.MarkSkipped();')){
    try{Scan 'Other/Bad.cs' ("class Bad {void Break(){"+$bad+"}}")}catch{if($_.Exception.Message -notlike 'forbidden legacy/external access:*'){throw};$negative++;continue}
    throw "missed negative control: $bad"
}
$n=$plugins[$native];$c=$plugins[$callers]
$core=Member $n $type
$decl=@($n.Members|Where-Object {$_ -is [FieldDeclarationSyntax] -and $_.Declaration.Type.ToString() -ceq $type})
Need ($decl.Count -eq 1 -and (Tokens $decl[0]) -ceq 'private readonly ReflectionClientTailSkipLatchCore reflectionClientTailSkipLatch = new ReflectionClientTailSkipLatchCore ( ) ;') 'owner is not private/readonly/per-instance'
Need ((Tokens $core) -ceq 'private sealed class ReflectionClientTailSkipLatchCore { private bool skipPendingForReflectionTail ; public void ClearForEntry ( ) { skipPendingForReflectionTail = false ; } public void MarkSkipped ( ) { skipPendingForReflectionTail = true ; } public bool TryConsumeSkip ( ) { if ( ! skipPendingForReflectionTail ) return false ; skipPendingForReflectionTail = false ; return true ; } }') 'one private default-false scalar, no escape; clear, mark, consume only'
# Pin the pre-migration token streams. Undo only the three narrowly defined call substitutions
# in memory; changing any guard, return, try/catch, scope decision or hook signature must fail.
$before=Member $n BeforeProjectileReflection
$tail=Member $c ProjectileReflectionTailAllowed
$hashes=@{BeforeProjectileReflection='283C0B310587AF75E1151A1CC79E069C208F5D4E914DA7828E1CB52C3B912AF8';ProjectileReflectionTailAllowed='E650BA292D87D23A821F9DE4B74D1CF8C963508C9B35861944DB336684E5D9B7';ProjectileReflectionPrefix='29B831BC1C2E5495EAD52E94AC78FD15CF8F864464FA52BE3C06CC4AA20B12D2';ProjectileReflectionFinalizer='981EB3957EABF5ADDC0E0F31FBCD232AF7EAFD93DDC4B88301AB9C60A7CDD967';ProjectileReflectionTailFinalizer='E2DB8D997954CB9EEABFF34EBF46E02AFA597E89A3C551A8D5C25AF598F53738'}
foreach($key in $hashes.Keys){
    $method=if($key -ceq 'ProjectileReflectionTailAllowed'){$tail}else{Member $n $key}
    $flat=(Tokens $method).Replace('reflectionClientTailSkipLatch . ClearForEntry ( ) ;','clientReflectionTailSkipped = false ;').Replace('reflectionClientTailSkipLatch . MarkSkipped ( ) ;','clientReflectionTailSkipped = true ;').Replace('return ! plugin . reflectionClientTailSkipLatch . TryConsumeSkip ( ) ;','if ( ! plugin . clientReflectionTailSkipped ) return true ; plugin . clientReflectionTailSkipped = false ; return false ;')
    $sha=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($flat)))
    Need ($sha -ceq $hashes[$key]) "baseline guard/order/signature changed: $key"
}
$stmts=$before.Body.Statements
Need ((Tokens $stmts[0]) -ceq 'call = null ;' -and (Tokens $stmts[1]) -ceq 'reflectionClientTailSkipLatch . ClearForEntry ( ) ;' -and (Tokens $stmts[2]) -ceq 'if ( NativeReflectionQuarantined ( p ) ) return false ;' -and (Tokens $stmts[3].Condition) -ceq 'IsClient') 'client entry shape'
# The entire actual client branch and actual tail decision run, not a reimplementation.
# Host/native objects and network delivery are deliberately outside this offline projection.
$stub=@'
using System;
using System.Collections.Generic;
using System.Reflection;
public class EtgMultiplayerPlugin {
    class Projectile{} class GameActor{} class Gun{} class ClientReflectionPending{}
    enum ClientReflectionProjection { NotProjection,Live,Unavailable }
    class NativeReflectionCall {public EtgMultiplayerPlugin plugin; public ClientReflectionPending granted;}
    class NativeReflectionCallerScope {public bool immediate; public Deferred deferred; public NativeReflectionInvocation tailInvocation;}
    class NativeReflectionInvocation {public NativeReflectionCallerScope caller; public bool bodyCompleted;}
    class Deferred {public MethodInfo method; public object[] arguments;}
    class Prediction {public bool Active; public int PredictedSlashId;}
    class NetworkProjectile {public Prediction reflectionPrediction;}
    class ProjectilesState {public Dictionary<uint,NetworkProjectile> remoteProjectiles=new Dictionary<uint,NetworkProjectile>();}
    class Metrics {public int clientReflectionRejected;}
    class ClientReflectionAbort:Exception{}
    static class PhysicsEngine {public static bool SkipCollision;}
    static EtgMultiplayerPlugin Instance;
    object clientReflectionReplaying; bool IsClient=true,quarantine,grant,abort,current=true;
    NativeReflectionCallerScope nativeReflectionCaller;
    ClientReflectionProjection kind;
    ProjectilesState projectilesState=new ProjectilesState();
    Metrics nativeReflectionMetrics=new Metrics();
    bool NativeReflectionQuarantined(Projectile p){return quarantine;}
    bool ClientReflectionGrantedExecution(Projectile p,out ClientReflectionPending g){g=grant?new ClientReflectionPending():null;return grant;}
    ClientReflectionProjection ClassifyClientReflectionProjection(Projectile p,out uint id){id=0;return kind;}
    void NoteRuntimeObservedReflector(){}
    bool ForwardClientReflectionRequest(Projectile p,GameActor a,bool r,float m,float s,float d,float f){return false;}
    void BeginClientReflectionPrediction(NetworkProjectile n,Projectile p,GameActor a,bool r,float m,int id){}
    void NoteProjectileReflectionLeaseDemand(uint id,Projectile p){}
    void TryEnqueueImmediateTier0LeaseQuery(NetworkProjectile n){}
    bool ClientReflectionEntryAbortable(){return abort;}
    bool NativeReflectionCallerCurrent(NativeReflectionCallerScope scope){return current;}
    static int tests;
    static void Check(bool x,string why){if(!x)throw new Exception(why);tests++;}
    bool Run(){NativeReflectionCall call;return BeforeProjectileReflection(new Projectile(),false,new GameActor(),1,1,1,0,out call);}
    static bool Tail(){return ProjectileReflectionTailAllowed();}
    public static int Verify(){
        Instance=null; Check(Tail(),"null plugin");
        var p=new EtgMultiplayerPlugin();var q=new EtgMultiplayerPlugin();
        Instance=p;Check(Tail()&&!Object.ReferenceEquals(p.reflectionClientTailSkipLatch,q.reflectionClientTailSkipLatch),"false by default; distinct owners");
        Check(p.Run()&&Tail(),"ordinary nonprojection");
        p.clientReflectionReplaying=new object();Check(!p.Run(),"replayed nonprojection suppressed");
        Instance=q;Check(Tail(),"no cross-instance mark");Instance=p;Check(!Tail()&&Tail(),"one skip then allow");
        p.Run();p.quarantine=true;Check(!p.Run()&&Tail(),"quarantine clears stale mark first");p.quarantine=false;
        p.Run();p.grant=true;Check(p.Run()&&Tail(),"grant clears before first return");p.grant=false;
        p.Run();p.IsClient=false;Check(p.Run()&&Tail(),"entry reset precedes host branch");p.IsClient=true;
        p.clientReflectionReplaying=null;p.kind=ClientReflectionProjection.Unavailable;
        Check(!p.Run()&&Tail(),"no caller refusal does not arm");
        var s=new NativeReflectionCallerScope();p.nativeReflectionCaller=s;
        Check(!p.Run(),"non-immediate refusal");p.nativeReflectionCaller=null;Check(Tail(),"non-immediate left clear");
        s.immediate=true;p.nativeReflectionCaller=s;PhysicsEngine.SkipCollision=false;
        Check(!p.Run()&&PhysicsEngine.SkipCollision,"immediate refusal still suppresses contact");
        var good=new NativeReflectionInvocation{caller=s,bodyCompleted=true}; s.tailInvocation=good;
        Check(Tail()&&s.tailInvocation==null,"scoped complete wins over pending skip");
        Check(!Tail(),"missing scoped invocation cannot grant");
        s.tailInvocation=new NativeReflectionInvocation{caller=new NativeReflectionCallerScope(),bodyCompleted=true};Check(!Tail()&&s.tailInvocation==null,"foreign invocation");
        good.bodyCompleted=false;s.tailInvocation=good;Check(!Tail()&&s.tailInvocation==null,"incomplete scoped body");
        good.bodyCompleted=true;p.current=false;s.tailInvocation=good;Check(!Tail()&&s.tailInvocation==null,"noncurrent scope");
        p.nativeReflectionCaller=null;Check(!Tail()&&Tail(),"all scoped paths left skip for fallback only");
        p.nativeReflectionCaller=s;p.abort=true;bool threw=false;try{p.Run();}catch(ClientReflectionAbort){threw=true;}
        p.nativeReflectionCaller=null;Check(threw&&Tail(),"entry abort precedes mark");
        return tests;
    }
'@
$nl=[Environment]::NewLine
$parts=@($decl[0],$core,$tail)|ForEach-Object {$_.ToFullString()}
$client=@($stmts[0],$stmts[1],$stmts[2],$stmts[3])|ForEach-Object {$_.ToFullString()}
$code=$stub+$nl+($parts -join $nl)+$nl+'private bool BeforeProjectileReflection(Projectile p,bool retarget,GameActor newOwner,float minimumSpeed,float scale,float damage,float spread,out NativeReflectionCall call){'+$nl+($client -join $nl)+$nl+'return true;}}'
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/warn:0'
$check=[EtgMultiplayerPlugin]::Verify()
"PASS W11-08 src=$($files.Count) Roslyn C#5; owner=1 raw-bool=1 external reads/writes/ref/out/escapes=0; entry resets=1 guarded marks=2 fallback consume=1; negative controls=$negative baseline method fingerprints=5 projected C#5 checks=$check (two instances, entry/quarantine/grant, replay/local, immediate/abort, scoped identity/completion, one-shot)."
