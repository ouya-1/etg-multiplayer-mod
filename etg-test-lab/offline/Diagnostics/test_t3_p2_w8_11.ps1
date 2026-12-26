#requires -Version 7.0
# #2723: use the production gates, both exception handlers, and the whole aggregate method.
$ErrorActionPreference='Stop'
$src=Join-Path ((Join-Path $PSScriptRoot '../../..')) 'src'
$libs=@('Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp') | ForEach-Object { Join-Path $PSHOME "$_.dll" }
foreach ($lib in $libs) { Add-Type -Path $lib }
Add-Type -ReferencedAssemblies ($libs+@('System.Runtime','System.Linq','System.Collections','System.Collections.Immutable')) -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
public static class W811Audit {
    const string Counter="enemyFormLogLines", Holder="enemyFormDiagnosticBudget", Core="EnemyFormDiagnosticBudgetCore";
    static bool Tracked(string s) { return s==Counter || s==Holder || s==Core; }
    public static int Storage,Holders,CounterUses,CoreParts,GateCalls,MainFields,KeyFields;
    public static string Scan(string text,string path,int unit) {
        var tree=CSharpSyntaxTree.ParseText(text,new CSharpParseOptions(LanguageVersion.CSharp5),path);
        var diag=tree.GetDiagnostics().FirstOrDefault(d=>d.Severity==DiagnosticSeverity.Error);
        if(diag!=null) throw new Exception(diag.ToString());
        var root=tree.GetRoot();
        foreach(var tr in root.DescendantTrivia().Where(tr=>tr.IsKind(SyntaxKind.DisabledTextTrivia)))
            if(SyntaxFactory.ParseTokens(tr.ToString()).Any(t=>Tracked(t.ValueText))) throw new Exception("disabled budget token: "+path);
        string projection="";
        foreach(var c in root.DescendantNodes().OfType<ClassDeclarationSyntax>().Where(c=>c.Identifier.ValueText=="EtgMultiplayerPlugin")){
            int n=c.Members.OfType<FieldDeclarationSyntax>().Where(f=>!f.Modifiers.Any(SyntaxKind.StaticKeyword) && !f.Modifiers.Any(SyntaxKind.ConstKeyword)).Sum(f=>f.Declaration.Variables.Count);
            if(unit==1)MainFields+=n; if(unit==2)KeyFields+=n;
        }
        foreach(var t in root.DescendantTokens().Where(t=>Tracked(t.ValueText))){
            var n=t.Parent; var cls=n.AncestorsAndSelf().OfType<ClassDeclarationSyntax>().First();
            bool inCore=unit!=0 && cls.Identifier.ValueText==Core && cls.Parent is ClassDeclarationSyntax &&
                ((ClassDeclarationSyntax)cls.Parent).Identifier.ValueText=="EtgMultiplayerPlugin";
            if(t.ValueText==Counter){
                if(!inCore)throw new Exception("outside counter: "+path);
                var f=n.Parent==null?null:n.Parent.Parent as FieldDeclarationSyntax;
                if(n is VariableDeclaratorSyntax && f!=null && f.Modifiers.ToString()=="private" && f.Declaration.Type.ToString()=="int" && ((VariableDeclaratorSyntax)n).Initializer==null){Storage++;continue;}
                var m=n.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault();
                if(m==null || (m.Identifier.ValueText!="TryTakeApplyFailure" && m.Identifier.ValueText!="TryTakeSummary"))throw new Exception("unexpected budget access");
                if(!(n.Parent.IsKind(SyntaxKind.GreaterThanOrEqualExpression) || n.Parent.IsKind(SyntaxKind.PostIncrementExpression)))throw new Exception("unauthorized write/alias");
                CounterUses++;continue;
            }
            if(t.ValueText==Core){
                if(inCore && n==cls && cls.Modifiers.ToString()=="private sealed"){CoreParts++;projection+=cls+"\n";continue;}
                if(unit==1 && n.Ancestors().OfType<FieldDeclarationSyntax>().Any(f=>f.Declaration.Variables.Single().Identifier.ValueText==Holder))continue;
                throw new Exception("core exposure: "+path);
            }
            var v=n as VariableDeclaratorSyntax;
            if(unit==1 && cls.Identifier.ValueText=="EtgMultiplayerPlugin" && v!=null && v.Parent.Parent is FieldDeclarationSyntax){
                var f=(FieldDeclarationSyntax)v.Parent.Parent;
                if(f.Modifiers.ToString()!="private readonly" || f.Declaration.Type.ToString()!=Core || v.Initializer==null || v.Initializer.Value.ToString()!="new "+Core+"()")throw new Exception("bad holder");
                Holders++;projection+=f+"\n";continue;
            }
            var call=n.Parent as MemberAccessExpressionSyntax;
            var invoke=call==null?null:call.Parent as InvocationExpressionSyntax;
            var m2=n.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault();
            bool apply=(unit==1 && m2!=null && m2.Identifier.ValueText=="ApplyEnemyForm") || (unit==1 && m2!=null && m2.Identifier.ValueText=="ApplyKeybulletFade");
            bool summary=unit==1 && m2!=null && m2.Identifier.ValueText=="LogEnemyForm";
            if(call==null || call.Expression!=n || invoke==null ||
               !(apply && call.Name.ToString()=="TryTakeApplyFailure" && n.Ancestors().OfType<CatchClauseSyntax>().Any() ||
                 summary && call.Name.ToString()=="TryTakeSummary"))throw new Exception("owner escape or illegal call: "+path);
            GateCalls++;
        }
        if(unit==1){
            foreach(string name in new string[]{"ApplyEnemyForm","ApplyKeybulletFade"}){
                var m=root.DescendantNodes().OfType<MethodDeclarationSyntax>().Single(x=>x.Identifier.ValueText==name);
                var h=m.DescendantNodes().OfType<CatchClauseSyntax>().Single(x=>x.Block.ToString().Contains(Holder));
                projection+="void "+(name=="ApplyEnemyForm"?"ProbeApply":"ProbeFade")+"(){ int id=37; var record=new Record(); try { throw new Exception(\"boom\"); } "+h+"}\n";
            }
            foreach(string name in new string[]{"LogEnemyForm","ClearEnemyForm","ClearKeybulletFades"})
                projection+=root.DescendantNodes().OfType<MethodDeclarationSyntax>().Single(x=>x.Identifier.ValueText==name).ToString()+"\n";
        }
        return projection;
    }
}
'@
$projection=''
$files=@(Get-ChildItem -LiteralPath $src -Recurse -Force -File -Filter '*.cs')
foreach($f in $files){
    $p=[IO.Path]::GetRelativePath($src,$f.FullName).Replace('\','/')
    $u=if($p -ceq 'Gameplay/Combat/EtgMultiplayerEnemyReplicaLifecycle.cs'){1}elseif($p -ceq 'Gameplay/Combat/EtgMultiplayerEnemyFormKeybullet.cs'){2}else{0}
    $projection += [W811Audit]::Scan([IO.File]::ReadAllText($f.FullName),$p,$u)
}
if([W811Audit]::Storage -ne 1 -or [W811Audit]::Holders -ne 1 -or [W811Audit]::CoreParts -ne 1 -or [W811Audit]::GateCalls -ne 3 -or [W811Audit]::CounterUses -ne 4){throw 'inventory drift'}
$negative=@('enemyFormLogLines++;','this.enemyFormLogLines=1;','F(ref enemyFormLogLines);','F(out enemyFormLogLines);','F(enemyFormDiagnosticBudget);')
foreach($b in $negative){
    try{[void][W811Audit]::Scan("class Bad { void X(){ $b } }",'negative',0)}
    catch{if($_.Exception.GetBaseException().Message -match '^outside counter:|^owner escape or illegal call:'){continue};throw}
    throw "missed negative: $b"
}
$fixture=@"
using System;
using System.Collections.Generic;
using System.Reflection;
public class EtgMultiplayerPlugin {
    $projection
    sealed class Record { public int id=37; }
    sealed class Buffer { public int clears; public void Clear(){clears++;} }
    readonly Buffer keybulletFades=new Buffer(),keybulletFadeScratch=new Buffer(),keybulletFadeActor=new Buffer();
    sealed class EnemyFormState {
        public readonly Buffer Batch=new Buffer(),LastSent=new Buffer(),SeqSeen=new Buffer(),Pending=new Buffer(),ScratchIds=new Buffer(),Skipped=new Buffer(),DisplacerOutlineMaterials=new Buffer();
        public float NextAt,RefreshAt;
        public long S,R,Applied=0,Unknown=0,Invalid=0; public int Sreads,Rreads;
        public long Sent {get{Sreads++;return S;}} public long Received {get{Rreads++;return R;}}
    }
    readonly EnemyFormState enemyFormState=new EnemyFormState();
    readonly List<string> logs=new List<string>(); bool failLog;
    int Count { get {return (int)typeof(EnemyFormDiagnosticBudgetCore).GetField("enemyFormLogLines",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(enemyFormDiagnosticBudget);} }
    readonly List<int> atLog=new List<int>();
    void LogBoth(string s){atLog.Add(Count);if(failLog)throw new InvalidOperationException("sink");logs.Add(s);}
    static int checks;
    static void Check(bool ok,string label){checks++;if(!ok)throw new Exception(label);}
    public static int Verify(){
        var a=new EtgMultiplayerPlugin();var b=new EtgMultiplayerPlugin();
        Check(a.Count==0 && b.Count==0 && a.enemyFormDiagnosticBudget!=b.enemyFormDiagnosticBudget,"fresh isolated");
        a.LogEnemyForm();Check(a.Count==0 && a.logs.Count==0 && a.enemyFormState.Sreads==1 && a.enemyFormState.Rreads==1,"quiet");
        a.enemyFormState.S=1;a.LogEnemyForm();Check(a.Count==1 && a.enemyFormState.Rreads==2 && a.logs[0].StartsWith("FORM sent=1 recv=0"),"sent-only; guard short-circuits");
        a.enemyFormState.S=0;a.enemyFormState.R=1;a.LogEnemyForm();Check(a.Count==2 && a.logs[1].StartsWith("FORM sent=0 recv=1"),"received-only");
        for(int i=0;i<3;i++){a.ProbeApply();a.ProbeFade();}
        Check(a.Count==8 && a.logs[6]=="enemy form apply failed id=37 boom" && a.logs[7]=="keybullet fade apply failed id=37 Exception:boom","both gates consumed same first eight");
        a.ClearEnemyForm();a.ClearKeybulletFades();
        Check(a.Count==8 && a.enemyFormState.Batch.clears==1 && a.keybulletFades.clears==1,"real clears retain lifetime budget");
        a.ProbeFade();a.ProbeApply();Check(a.Count==8 && a.logs.Count==8 && a.enemyFormState.Invalid==4,"both suppressed, invalid still counted");
        a.enemyFormState.R=0;a.LogEnemyForm();Check(a.Count==8,"quiet midway");
        a.enemyFormState.S=1;for(int i=8;i<16;i++)a.LogEnemyForm();
        Check(a.Count==16 && a.logs.Count==16,"16th consumed");
        int sr=a.enemyFormState.Sreads,rr=a.enemyFormState.Rreads;
        a.LogEnemyForm();a.ProbeApply();a.ProbeFade();Check(a.Count==16 && a.logs.Count==16 && a.enemyFormState.Sreads==sr && a.enemyFormState.Rreads==rr,"saturated before traffic read");
        for(int i=0;i<16;i++)Check(a.atLog[i]==i+1,"consume before log");
        Check(b.Count==0,"second instance untouched");b.failLog=true;b.enemyFormState.R=1;
        foreach(Action fire in new Action[]{b.ProbeApply,b.ProbeFade,b.LogEnemyForm}){
            int was=b.Count;bool threw=false;try{fire();}catch(InvalidOperationException e){threw=e.Message=="sink";}
            Check(threw && b.Count==was+1 && b.atLog[was]==was+1,"throwing sink still consumes");
        }
        return checks;
    }
}
"@
Add-Type -TypeDefinition $fixture -CompilerOptions '/langversion:5','/nowarn:0219'
$n=[EtgMultiplayerPlugin]::Verify()
"PASS #2723: Roslyn C#5 src=$($files.Count); private counter=1; readonly owner=1; external reads/writes/ref/out/escape=0; gate calls=3; negatives=$($negative.Count); runtime checks=$n; direct fields EnemyReplicaLifecycle=$([W811Audit]::MainFields) Keybullet=$([W811Audit]::KeyFields)"
