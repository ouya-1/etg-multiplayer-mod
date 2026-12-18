#requires -Version 7
using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
$ErrorActionPreference='Stop'
Add-Type -Path "$PSHOME/Microsoft.CodeAnalysis.dll"
Add-Type -Path "$PSHOME/Microsoft.CodeAnalysis.CSharp.dll"
$options=[CSharpParseOptions]::Default.WithLanguageVersion([LanguageVersion]::CSharp5)
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../src'))
$dir='Gameplay/ItemsAndOther/Enemies/'
$c=$dir+'EtgMultiplayerCorpses.cs'; $n=$dir+'EtgMultiplayerNativeCorpseCapture.cs'
$nodes=@{}; $hits=@{}
$watch=@('corpseClaimsBound','corpseClaimBindingCounter','completedCorpseClaimBindings','CorpseClaimBindingCounterCore')
function Flat($node){($node.DescendantTokens() | ForEach-Object Text) -join ''}
function Need($ok,[string]$why){if(!$ok){throw $why}}
function Member($parent,[string]$name){
    $matches=@($parent.Members | Where-Object {$_.Identifier.ValueText -ceq $name})
    Need ($matches.Count -eq 1) "missing or ambiguous $name"; $matches[0]
}
function Scan([string]$s,[string]$path){
    $tree=[CSharpSyntaxTree]::ParseText($s,$options,$path)
    if($s -cnotmatch 'corpseClaimsBound|corpseClaimBindingCounter|completedCorpseClaimBindings|CorpseClaimBindingCounterCore|\\[uU]'){return}
    $rt=$tree.GetRoot()
    foreach($tr in $rt.DescendantTrivia()){
        if($tr.RawKind -eq [int][SyntaxKind]::DisabledTextTrivia -and $tr.ToString() -cmatch 'corpseClaimsBound|corpseClaimBindingCounter|completedCorpseClaimBindings|CorpseClaimBindingCounterCore|\\[uU]'){throw "unreviewed disabled source $path"}
    }
    if($path -cin @($c,$n)){
        Need (@($tree.GetDiagnostics() | Where-Object Severity -eq 'Error').Count -eq 0) "C#5 parse: $path"
        $plugin=$rt.Members[0].Members[0]; $nodes[$path]=$plugin
    }
    foreach($t in $rt.DescendantTokens()){
        $id=$t.ValueText; if($id -cnotin $watch){continue}
        if($path -cnotin @($c,$n)){throw "forbidden outside access $path $id"}
        $p=$t.Parent
        $method=@($p.AncestorsAndSelf() | Where-Object {$_ -is [MethodDeclarationSyntax]} | Select-Object -First 1)
        $methodName=if($method.Count){$method[0].Identifier.ValueText}else{''}
        $pr=@($p.AncestorsAndSelf() | Where-Object {$_ -is [PropertyDeclarationSyntax]} | Select-Object -First 1)
        $bridge=if($path -ceq $n -and $pr.Count -eq 1 -and $pr[0].Parent.Identifier.ValueText -ceq 'CorpsePort'){Flat $pr[0]}else{''}
        if($id -ceq 'completedCorpseClaimBindings'){
            $cl=@($p.AncestorsAndSelf() | Where-Object {$_ -is [ClassDeclarationSyntax]} | Select-Object -First 1)
            if($path -cne $n -or $cl[0].Identifier.ValueText -cne 'CorpseClaimBindingCounterCore'){throw "forbidden raw write/read/ref/out $path"}
        }elseif($id -ceq 'corpseClaimsBound'){
            if($bridge -ceq 'internallongcorpseClaimsBound{get{returnowner.corpseClaimsBound;}}'){ }
            elseif($path -ceq $n -and $p -is [PropertyDeclarationSyntax] -and $p.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'){ }
            elseif($path -ceq $c -and $methodName -ceq 'DescribeCorpseSync' -and $p.Parent -is [MemberAccessExpressionSyntax] -and (Flat $p.Parent) -ceq 'port.corpseClaimsBound' -and $p.Parent.Parent -is [BinaryExpressionSyntax] -and $p.Parent.Parent.OperatorToken.Text -ceq '+'){ }
            else{throw "forbidden legacy write/read/ref/out $path"}
        }elseif($id -ceq 'corpseClaimBindingCounter'){
            if($bridge -ceq 'internalCorpseClaimBindingCounterCorecorpseClaimBindingCounter{get{returnowner.corpseClaimBindingCounter;}}'){ }
            elseif($p -is [VariableDeclaratorSyntax] -and $path -ceq $n){ }
            elseif($p.Parent -is [MemberAccessExpressionSyntax] -and $p.Parent.ToString() -ceq 'corpseClaimBindingCounter.Bound' -and $path -ceq $n -and $p.Parent.Parent -is [ReturnStatementSyntax]){ }
            elseif($p.Parent -is [MemberAccessExpressionSyntax] -and (($path -ceq $c -and $methodName -ceq 'TickCorpseSync' -and $p.Parent.Parent -is [MemberAccessExpressionSyntax] -and (Flat $p.Parent.Parent) -ceq 'port.corpseClaimBindingCounter.RecordSuccessfulBinding' -and $p.Parent.Parent.Parent.Parent -is [ExpressionStatementSyntax]) -or ($path -ceq $n -and $methodName -ceq 'BindNativeCorpse' -and (Flat $p.Parent) -ceq 'corpseClaimBindingCounter.RecordSuccessfulBinding' -and $p.Parent.Parent.Parent -is [ExpressionStatementSyntax]))){ }
            else{throw "forbidden owner escape/write/use $path"}
        }elseif($path -cne $n){throw "forbidden counter type $path"}
        $hits[$id]=1+$hits[$id]
    }
}
$files=@(Get-ChildItem -LiteralPath $root -Recurse -File -Filter '*.cs')
foreach($f in $files){Scan ([IO.File]::ReadAllText($f.FullName)) ([IO.Path]::GetRelativePath($root,$f.FullName).Replace('\','/'))}
$want=@{completedCorpseClaimBindings=3;corpseClaimsBound=4;corpseClaimBindingCounter=6;CorpseClaimBindingCounterCore=4}
foreach($k in $want.Keys){Need ($hits[$k] -eq $want[$k]) "unexpected $k uses: $($hits[$k])"}
$neg=0
foreach($sample in 'this.completedCorpseClaimBindings++;','F(ref corpseClaimsBound);','F(out corpseClaimBindingCounter);','corpseClaimBindingCounter.RecordSuccessfulBinding();'){
    try{Scan ("class Bad { void M(){"+$sample+"} }") 'Elsewhere/Bad.cs'}catch{if($_.Exception.Message -notlike 'forbidden outside access*'){throw};$neg++;continue}
    throw "missed negative: $sample"
}
$cp=$nodes[$c];$np=$nodes[$n];$core=Member $np CorpseClaimBindingCounterCore
$owner=@($np.Members | Where-Object {$_ -is [FieldDeclarationSyntax] -and $_.Declaration.Type.ToString() -ceq 'CorpseClaimBindingCounterCore'})
$facade=Member $np corpseClaimsBound
Need ($owner.Count -eq 1 -and (Flat $owner[0]) -ceq 'privatereadonlyCorpseClaimBindingCounterCorecorpseClaimBindingCounter=newCorpseClaimBindingCounterCore();') 'owner not private readonly per-instance'
Need ((Flat $core) -ceq 'internalsealedclassCorpseClaimBindingCounterCore{privatelongcompletedCorpseClaimBindings;publiclongBound{get{returncompletedCorpseClaimBindings;}}publicvoidRecordSuccessfulBinding(){completedCorpseClaimBindings++;}}') 'counter internals/default/single write'
Need ((Flat $facade) -ceq 'privatelongcorpseClaimsBound{get{returncorpseClaimBindingCounter.Bound;}}') 'old member not getter-only'
$tick=Member $cp TickCorpseSync
$scan=@($tick.Body.Statements | Where-Object {$_ -is [IfStatementSyntax] -and (Flat $_.Condition) -ceq 'port.corpseClaims.Count>0'})
Need ($scan.Count -eq 1) 'claim scan not found'
$scanShape='if(corpseClaims.Count>0){for(intc=corpseClaims.Count-1;c>=0;c--){CorpseClaimclaim=corpseClaims[c];if(Time.unscaledTime>claim.expireAt){corpseClaims.RemoveAt(c);continue;}if(nativeCorpseOwners.ContainsKey(claim.entityId))continue;intindex=TakeCorpseCandidate(claim.at);if(index<0)continue;CorpseCandidatematch=corpseScan[index];corpseEntityByInstance[match.instance]=claim.entityId;corpseBoundObjects[match.instance]=match.body;corpseObjectByEntity[claim.entityId]=match.body;RegisterGullOutroSource(claim.entityId,match.body);corpseClaims.RemoveAt(c);corpseClaimBindingCounter.RecordSuccessfulBinding();}}'
$port=Member $np CorpsePort
$nativeOwner=Member $port HasNativeOwner
Need ((Flat $nativeOwner) -ceq 'internalboolHasNativeOwner(ushortid){returnowner.nativeCorpseOwners.ContainsKey(id);}') 'native reservation bridge'
function Project($node){$node.ToFullString().Replace('port.','').Replace('EtgMultiplayerPlugin.','')}
$scanFixture=(Project $scan[0]).Replace('HasNativeOwner(claim.entityId)','nativeCorpseOwners.ContainsKey(claim.entityId)')
Need (((Flat $scan[0]).Replace('port.','').Replace('EtgMultiplayerPlugin.','').Replace('HasNativeOwner(claim.entityId)','nativeCorpseOwners.ContainsKey(claim.entityId)')) -ceq $scanShape) 'scan match guard/mappings/claim/increment order'
$bind=Member $np BindNativeCorpse
$bindingShape='intinstance=corpse.GetInstanceID();if(corpseEntityByInstance.ContainsKey(instance)||corpseObjectByEntity.ContainsKey(owner.entity))return;corpseEntityByInstance[instance]=owner.entity;corpseBoundObjects[instance]=corpse;corpseObjectByEntity[owner.entity]=corpse;boolgull=RegisterGullOutroSource(owner.entity,corpse);nativeCorpseOwners.Remove(owner.entity);for(inti=corpseClaims.Count-1;i>=0;i--)if(corpseClaims[i].entityId==owner.entity)corpseClaims.RemoveAt(i);corpseClaimBindingCounter.RecordSuccessfulBinding();'
Need ((Flat $bind.Body).StartsWith('{'+$bindingShape+'if(++nativeCorpsesCaptured<=32)',[StringComparison]::Ordinal)) 'native duplicate/mappings/owner/claim/increment order'
$fin=Member $np NativeCorpseDeathFinalizer
Need ((Flat $fin).Contains('finally{nativeCorpseScope=__state!=null?__state.previous:null;}return__exception;')) 'native finally/exception identity'
$reset=Member $cp ResetCorpseState
$parts=@($core,$owner[0],$facade,$bind,$fin,(Member $np ResetNativeCorpseCapture),(Member $np NativeCorpseScope),(Member $np CorpseClaim),(Member $np CorpseCandidate)) | ForEach-Object {$_.ToFullString()}
$parts+=Project $reset
$stub=@'
using System;
using System.Collections.Generic;
public partial class EtgMultiplayerPlugin {
    internal struct Vector2 { public int pick; }
    internal sealed class GameObject { public int id; public int GetInstanceID(){return id;} public T GetComponent<T>() where T:class {return null;} }
    internal class DebrisObject {}
    private static class Time { public static float unscaledTime=1; }
    private class NativeCorpseOwner { public ushort entity; }
    private static EtgMultiplayerPlugin Instance;
    private static NativeCorpseScope nativeCorpseScope;
    private static class StaticReferenceManager {public static List<GameObject> AllCorpses=new List<GameObject>();}
    private bool NativeCorpseOwnerCurrent(NativeCorpseOwner o){return o!=null;}
    private void NativeCorpseObservationFailed(Exception ex){failures++;}
    private readonly Dictionary<int,ushort> corpseEntityByInstance=new Dictionary<int,ushort>();
    private readonly Dictionary<int,GameObject> corpseBoundObjects=new Dictionary<int,GameObject>(),corpseObjectByEntity=new Dictionary<int,GameObject>();
    private readonly Dictionary<int,NativeCorpseOwner> nativeCorpseOwners=new Dictionary<int,NativeCorpseOwner>();
    private readonly List<CorpseCandidate> corpseScan=new List<CorpseCandidate>();
    private readonly List<CorpseClaim> corpseClaims=new List<CorpseClaim>();
    private readonly List<int> nativeCorpseOwnerScratch=new List<int>(),corpseBuckets=new List<int>(),corpsePositions=new List<int>();
    private class CorpseDelivery {public void Reset(){}}
    private CorpseDelivery[] corpseDeliveries=new CorpseDelivery[1];
    private class State {public List<int> corpseRemovals=new List<int>(),corpseRemovalJournal=new List<int>(),corpseScanInstances=new List<int>();public float corpseSendTimer,corpseRemovalResendTimer;}
    private State corpsesState=new State();
    private int nativeCorpseGeneration,failures;
    private long nativeCorpsesCaptured,expectedBefore; private bool throwing;
    private int TakeCorpseCandidate(Vector2 pos){return pos.pick;}
    private void ClearGullOutro(){} private void ReleaseCorpseFollowers(){} private void LogBoth(string s){}
    private bool RegisterGullOutroSource(int e,GameObject b){
        Check(corpseEntityByInstance[b.id]==e && corpseBoundObjects[b.id]==b && corpseObjectByEntity[e]==b && corpseClaimsBound==expectedBefore,"maps or count out of order");
        if(throwing)throw new InvalidOperationException("gull hook"); return false;
    }
    private static int checks;
    private static void Check(bool x,string s){if(!x)throw new Exception(s); checks++;}
    private void Claim(ushort e,int pick,float end){corpseClaims.Add(new CorpseClaim{entityId=e,at=new Vector2{pick=pick},expireAt=end});}
    public static int Verify(){
        var p=new EtgMultiplayerPlugin();var q=new EtgMultiplayerPlugin(); Instance=p;
        Check(p.corpseClaimsBound==0L && q.corpseClaimsBound==0L && !ReferenceEquals(p.corpseClaimBindingCounter,q.corpseClaimBindingCounter),"zero / instance");
        p.Claim(5,-1,99);p.Claim(6,0,0);p.Claim(7,0,99);p.nativeCorpseOwners[7]=new NativeCorpseOwner{entity=7};p.Scan();
        Check(p.corpseClaims.Count==2 && p.corpseClaimsBound==0,"miss, expiry and native reservation");
        var a=new GameObject{id=91};p.corpseScan.Add(new CorpseCandidate{instance=91,body=a});p.Claim(1,0,99);p.Scan();
        Check(p.corpseClaimsBound==1 && p.corpseClaims.Count==2 && p.corpseObjectByEntity[1]==a,"scan success");
        p.expectedBefore=1;p.Scan();Check(p.corpseClaimsBound==1,"scan retry");
        var b=new GameObject{id=92};var owner=new NativeCorpseOwner{entity=2};p.nativeCorpseOwners[2]=owner;p.Claim(2,-1,99);p.Claim(2,-1,99);
        var previous=new NativeCorpseScope();var scope=new NativeCorpseScope{previous=previous,spawned=b,owner=owner};nativeCorpseScope=scope;
        var err=new Exception("native");Check(ReferenceEquals(NativeCorpseDeathFinalizer(err,scope),err) && nativeCorpseScope==previous && p.corpseClaimsBound==1,"failed native death");
        NativeCorpseDeathFinalizer(null,scope);Check(p.corpseClaimsBound==1 && p.corpseClaims.Count==4,"unregistered native spawn");
        StaticReferenceManager.AllCorpses.Add(b);NativeCorpseDeathFinalizer(null,scope);
        Check(p.corpseClaimsBound==2 && p.corpseClaims.Count==2 && !p.nativeCorpseOwners.ContainsKey(2) && p.corpseObjectByEntity[2]==b,"native success removes only matching claims");
        p.BindNativeCorpse(owner,a);p.BindNativeCorpse(owner,new GameObject{id=93});p.BindNativeCorpse(new NativeCorpseOwner{entity=8},b);
        Check(p.corpseClaimsBound==2 && p.corpseObjectByEntity.Count==2 && p.corpseObjectByEntity[1]==a && p.corpseObjectByEntity[2]==b,"duplicate entity / duplicate instance");
        p.expectedBefore=2;p.throwing=true;var bad=new GameObject{id=94};var ow=new NativeCorpseOwner{entity=4};p.Claim(4,0,99);p.nativeCorpseOwners[4]=ow;
        scope=new NativeCorpseScope{owner=ow,spawned=bad,previous=previous};nativeCorpseScope=scope;StaticReferenceManager.AllCorpses.Add(bad);NativeCorpseDeathFinalizer(null,scope);
        Check(p.failures==1 && nativeCorpseScope==previous && p.corpseClaimsBound==2 && p.corpseClaims.Count==3 && p.nativeCorpseOwners.ContainsKey(4),"incomplete mappings do not count; finally restores scope");
        p.ResetCorpseState("floor");Check(p.corpseClaimsBound==2 && p.corpseClaims.Count==0 && p.corpseObjectByEntity.Count==0 && q.corpseClaimsBound==0,"floor reset not lifetime reset");
        q.BindNativeCorpse(owner,b);Check(q.corpseClaimsBound==1 && p.corpseClaimsBound==2,"independent second binding");
        return checks;
    }
'@
$nl=[Environment]::NewLine
$code=$stub+$nl+($parts -join $nl)+$nl+'private void Scan(){'+$scanFixture+'}}'
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/warn:0'
$count=[EtgMultiplayerPlugin]::Verify()
"PASS W9-08 src=$($files.Count) C#5 Roslyn; external writes/ref/out=0; owner=1 raw-long=1 Core writes=1 bind sites=2 diagnostic reads=1 negatives=$neg; projected C#5 checks=$count; two instances, scan/native maps, removal order, duplicates, miss, exceptions/finally and two resets covered."
