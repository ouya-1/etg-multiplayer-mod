#requires -Version 7
using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
$ErrorActionPreference='Stop'
Add-Type -Path "$PSHOME/Microsoft.CodeAnalysis.dll"
Add-Type -Path "$PSHOME/Microsoft.CodeAnalysis.CSharp.dll"
$opts=[CSharpParseOptions]::Default.WithLanguageVersion([LanguageVersion]::CSharp5)
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../src'))
$d='Gameplay/ItemsAndOther/Goop/EtgMultiplayerGoop'
$n=$d+'NativeAdapter.cs';$b=$d+'ReplayApply.cs';$g=$d+'.cs'
$raw='replayAgedCellTotal';$legacy='goopReplayAgedCells';$owner='goopReplayAgedCellCount';$type='GoopReplayAgedCellCountCore'
$nodes=@{};$hits=@{}
function Must($x,$msg){if(!$x){throw $msg}}
function Flat($x){($x.DescendantTokens() | ForEach-Object Text) -join ''}
function Member($p,$id){$m=@($p.Members|Where-Object {$_.Identifier.ValueText -ceq $id});Must ($m.Count -eq 1) "missing/ambiguous $id";$m[0]}
function Scan([string]$s,[string]$file){
    $t=[CSharpSyntaxTree]::ParseText($s,$opts,$file)
    if($s -cnotmatch 'replayAgedCellTotal|goopReplayAgedCells|goopReplayAgedCellCount|GoopReplayAgedCellCountCore|\\[uU]'){return}
    $r=$t.GetRoot()
    Must (@($t.GetDiagnostics()|Where-Object Severity -eq Error).Count -eq 0) "parse $file"
    foreach($tr in $r.DescendantTrivia()){
        if($tr.RawKind -eq [int][SyntaxKind]::DisabledTextTrivia -and $tr.ToString() -cmatch 'replayAgedCellTotal|goopReplayAgedCells|goopReplayAgedCellCount|GoopReplayAgedCellCountCore|\\[uU]'){throw "unreviewed disabled source $file"}
    }
    if($file -cin @($n,$b,$g)){$nodes[$file]=$r.Members[0].Members[0]}
    foreach($tok in $r.DescendantTokens()){
        $id=$tok.ValueText
        if($id -cnotin @($raw,$legacy,$owner,$type)){continue}
        $p=$tok.Parent
        $method=$p.AncestorsAndSelf()|Where-Object {$_ -is [MethodDeclarationSyntax]}|Select-Object -First 1
        $container=$p.AncestorsAndSelf()|Where-Object {$_ -is [TypeDeclarationSyntax]}|Select-Object -First 1
        $allowed=$false
        if($id -ceq $raw){$allowed=$file -ceq $n -and $container.Identifier.ValueText -ceq $type}
        elseif($id -ceq $type){$allowed=$file -ceq $n -and ($p -is [ClassDeclarationSyntax] -or $p.Parent -is [VariableDeclarationSyntax] -or $p.Parent -is [ObjectCreationExpressionSyntax])}
        elseif($id -ceq $legacy){
            $allowed=($file -ceq $n -and $p -is [PropertyDeclarationSyntax]) -or ($file -ceq $g -and $method.Identifier.ValueText -ceq 'DescribeGoopCounters' -and $p.Parent -is [BinaryExpressionSyntax] -and $p.Parent.OperatorToken.Text -ceq '+' -and $p.Parent.Right.ToString() -ceq $legacy)
        }else{
            $stmt=$p.AncestorsAndSelf()|Where-Object {$_ -is [StatementSyntax]}|Select-Object -First 1
            $allowed=($file -ceq $n -and ($p -is [VariableDeclaratorSyntax] -or ($stmt -and (Flat $stmt) -ceq 'returngoopReplayAgedCellCount.Count;') -or ($method.Identifier.ValueText -ceq 'Postfix' -and $container.Identifier.ValueText -ceq 'GoopTransformWrite' -and (Flat $stmt) -ceq 'plugin.goopReplayAgedCellCount.AddCells(1);'))) -or ($file -ceq $b -and $method.Identifier.ValueText -ceq 'GoopAgeReplayedOp' -and (Flat $stmt) -ceq 'goopReplayAgedCellCount.AddCells(aged);')
        }
        Must $allowed "forbidden $id in $file"
        $hits[$id]=1+$hits[$id]
    }
}
$files=@(Get-ChildItem -LiteralPath $root -Recurse -File -Filter '*.cs')
foreach($f in $files){Scan ([IO.File]::ReadAllText($f.FullName)) ([IO.Path]::GetRelativePath($root,$f.FullName).Replace('\','/'))}
Must ($hits[$raw] -eq 3 -and $hits[$legacy] -eq 2 -and $hits[$owner] -eq 4 -and $hits[$type] -eq 3) 'reference inventory'
# These corruptions are parsed in memory, never added to the source tree.
$neg=0
foreach($bad in 'replayAgedCellTotal++;','goopReplayAgedCells++;','F(ref goopReplayAgedCells);','F(out replayAgedCellTotal);','F(goopReplayAgedCellCount);'){
    try{Scan ('class Bad{void M(){'+$bad+'}}') 'Other/Test.cs'}catch{if($_.Exception.Message -notlike 'forbidden *'){throw};$neg++;continue}
    throw "missed negative $bad"
}
$native=$nodes[$n];$apply=$nodes[$b]
$core=Member $native $type;$getter=Member $native $legacy
$field=@($native.Members|Where-Object {$_ -is [FieldDeclarationSyntax] -and $_.Declaration.Type.ToString() -ceq $type})
Must ($field.Count -eq 1 -and (Flat $field[0]) -ceq 'privatereadonlyGoopReplayAgedCellCountCoregoopReplayAgedCellCount=newGoopReplayAgedCellCountCore();') 'one readonly instance owner'
Must ((Flat $getter) -ceq 'privatelonggoopReplayAgedCells{get{returngoopReplayAgedCellCount.Count;}}') 'getter-only facade'
Must ((Flat $core) -ceq 'privatesealedclassGoopReplayAgedCellCountCore{privatelongreplayAgedCellTotal;internallongCount{get{returnreplayAgedCellTotal;}}internalvoidAddCells(intcells){replayAgedCellTotal+=cells;}}') 'one long, implicit zero, add only, no reset/escape'
$post=Member (Member $native GoopTransformWrite) Postfix
$age=Member $apply GoopAgeReplayedOp
$tally=Member (Member (Member $apply GoopTransformFlood) Pool) CountAged
Must ((Flat $post.Body).EndsWith('plugin.MarkGoopCellDirty(timing.manager,__0);plugin.goopReplayAgedCellCount.AddCells(1);if(!timing.counted)plugin.goopState.goopFloodPool.CountAged(plugin,timing.opId);}')) 'dirty/cell/op order or per-op collapse'
Must ((Flat $tally.Body).EndsWith('p.goopReplayAgedOps++;}')) 'op tally independence'
Must ((Flat $age.Body).Contains('if(age<=0f||age>=total)return;intaged=GoopNativeAgeCells(manager,op,age,definition.lifespan);if(aged<=0)return;goopReplayAgedCellCount.AddCells(aged);goopReplayAgedOps++;')) 'batch gates/cell/op order'

# Project both real callers and the real Core; only Unity, the dirty notification,
# native aging result and flood-pool boundary are stand-ins.
$parts=@($core,$field[0],$getter,$age)|ForEach-Object {$_.ToFullString()}
$test=@'
using System;
using System.Collections.Generic;
public class EtgMultiplayerPlugin {
    private struct IntVector2 {}
    private class GoopDefinition { public bool usesLifespan=true; public float lifespan=9f,fadePeriod=1f; }
    private class DeadlyDeadlyGoopManager {}
    private struct GoopOpWire { public int remainingTicks,kind; public ulong opId; }
    private static class GoopWire {public const int TicksPerSecond=60,OpFreezeCircle=1,OpElectrifyCircle=2;}
    private const float GoopReplayAgeFloorSeconds=0.5f;
    private class Data {public bool IsFrozen,IsElectrified,IsOnFire,lifespanOverridden;public float remainingFreezeTimer,remainingElectrifiedTime,remainingElecTimer,remainingLifespan;}
    private struct Owners { public ulong freeze,charge; }
    private struct GoopTransformTiming {
        public DeadlyDeadlyGoopManager manager;public int generation,kind;public ulong opId;public bool counted;
        public float Remaining(){return 1f;} public void RememberBurn(EtgMultiplayerPlugin p,IntVector2 k,float f){}
    }
    private class State {
        public int goopTransformGeneration=4;public Dictionary<IntVector2,Owners> goopTransformOwners=new Dictionary<IntVector2,Owners>();public Pool goopFloodPool=new Pool();
    }
    private class Pool {
        public void CountAged(EtgMultiplayerPlugin p,ulong id){C(id==7 && p.goopReplayAgedCells==p.cellsBefore+1 && p.goopReplayAgedOps==p.opsBefore,"op tally before cell");p.goopReplayAgedOps++;}
    }
    private State goopState=new State();private static EtgMultiplayerPlugin Instance;
    private long goopReplayAgedOps,cellsBefore,opsBefore;private bool throwDirty;
    private int result,scans,marks,logs;private float lastAge;private static int checks;
    private void Snapshot(){cellsBefore=goopReplayAgedCells;opsBefore=goopReplayAgedOps;}
    private void MarkGoopCellDirty(DeadlyDeadlyGoopManager m,IntVector2 k){
        C(goopReplayAgedCells==cellsBefore && goopReplayAgedOps==opsBefore,"dirty before counters");marks++;if(throwDirty)throw new InvalidOperationException();
    }
    private int GoopNativeAgeCells(DeadlyDeadlyGoopManager m,GoopOpWire op,float age,float life){
        C(goopReplayAgedCells==cellsBefore && goopReplayAgedOps==opsBefore,"native batch before counters");scans++;lastAge=age;return result;
    }
    private void LogBoth(string s){C(goopReplayAgedCells==cellsBefore+result && goopReplayAgedOps==opsBefore+1,"log after both counters");logs++;}
    private static void C(bool ok,string why){if(!ok)throw new Exception(why);checks++;}
    public static int Verify(){
        var p=new EtgMultiplayerPlugin();var q=new EtgMultiplayerPlugin();Instance=p;
        C(p.goopReplayAgedCells==0 && q.goopReplayAgedCells==0 && !ReferenceEquals(p.goopReplayAgedCellCount,q.goopReplayAgedCellCount),"zero/independent");
        var t=new GoopTransformTiming{generation=4,kind=1,opId=7,manager=new DeadlyDeadlyGoopManager()};var w=new GoopTransformWrite{timing=t,priorLimit=5};var k=new IntVector2();
        GoopTransformWrite.Postfix(k,w);w.data=new Data{IsFrozen=true,remainingFreezeTimer=2};w.timing.generation=3;GoopTransformWrite.Postfix(k,w);
        C(p.marks==0 && p.goopReplayAgedCells==0 && p.goopReplayAgedOps==0,"missing data/stale generation");
        w.timing=t;p.Snapshot();GoopTransformWrite.Postfix(k,w);
        C(w.data.remainingFreezeTimer==1 && p.goopReplayAgedCells==1 && p.goopReplayAgedOps==1,"first cell and op");
        w.timing.counted=true;w.data=new Data{IsFrozen=true,remainingFreezeTimer=5};p.Snapshot();GoopTransformWrite.Postfix(k,w);
        C(p.goopReplayAgedCells==2 && p.goopReplayAgedOps==1,"two corrected cells same op");
        p.Snapshot();GoopTransformWrite.Postfix(k,w);C(p.marks==2 && p.goopReplayAgedCells==2,"unmodified timer");
        w.data.remainingFreezeTimer=5;p.throwDirty=true;try{GoopTransformWrite.Postfix(k,w);throw new Exception("missing dirty failure");}catch(InvalidOperationException){}
        C(p.goopReplayAgedCells==2 && p.goopReplayAgedOps==1,"dirty exception leaves counts unchanged");
        var def=new GoopDefinition();var op=new GoopOpWire{remainingTicks=570};var mgr=t.manager;
        q.Snapshot();q.GoopAgeReplayedOp(null,mgr,op,true,0);q.GoopAgeReplayedOp(def,null,op,true,0);def.usesLifespan=false;q.GoopAgeReplayedOp(def,mgr,op,true,0);def.usesLifespan=true;
        q.GoopAgeReplayedOp(def,mgr,op,false,0);q.GoopAgeReplayedOp(def,mgr,op,false,10);op.remainingTicks=571;q.GoopAgeReplayedOp(def,mgr,op,true,0);
        C(q.scans==0 && q.goopReplayAgedOps==0 && q.goopReplayAgedCells==0,"invalid age / below floor");
        op.remainingTicks=570;q.result=-1;q.GoopAgeReplayedOp(def,mgr,op,true,0);q.result=0;q.GoopAgeReplayedOp(def,mgr,op,true,0);
        C(q.scans==2 && q.lastAge==0.5f && q.goopReplayAgedCells==0 && q.goopReplayAgedOps==0 && q.logs==0,"nonpositive actual cell count");
        q.result=4;q.GoopAgeReplayedOp(def,mgr,op,true,0.25f);C(q.lastAge==0.75f && q.goopReplayAgedCells==4 && q.goopReplayAgedOps==1,"batch cardinality and dwell");
        q.Snapshot();q.result=int.MaxValue;q.GoopAgeReplayedOp(def,mgr,op,false,1);
        C(q.goopReplayAgedCells==4L+int.MaxValue && q.goopReplayAgedOps==2 && q.logs==2 && p.goopReplayAgedCells==2,"long lifetime / instance isolation");return checks;
    }
'@
$write=@'
    private struct GoopTransformWrite {
        public Data data;public GoopTransformTiming timing;public float priorLimit;public Owners owners;
'@
$code=$test+[Environment]::NewLine+($parts -join [Environment]::NewLine)+[Environment]::NewLine+$write+[Environment]::NewLine+$post.ToFullString()+'}}'
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/warn:0'
$checks=[EtgMultiplayerPlugin]::Verify()
"PASS W10-08 Roslyn C#5 src=$($files.Count) scalar=1 owners=1 raw-write-sites=1 cell-call-sites=2 outside-raw-writes/ref/out/escapes=0 outside-diagnostic-reads=1 negatives=$neg projection-checks=$checks; native dirty/cell/op, same-op multicell, batch gates/cardinality, long lifetime and two instances."
