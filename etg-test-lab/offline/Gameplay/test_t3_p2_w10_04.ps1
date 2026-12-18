#requires -Version 7
# #2740 / T3-P2-W10-04: production scope, caller prefix, completion, replay and reset;
# Unity/Harmony and transport side effects are isolated, no product build or disk assembly.
$ErrorActionPreference = 'Stop'
$libs = @('Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp' | ForEach-Object { Join-Path $PSHOME "$_.dll" })
foreach ($lib in $libs) { Add-Type -Path $lib }
Add-Type -ReferencedAssemblies ($libs + @('System.Runtime','System.Linq','System.Collections','System.Collections.Immutable')) -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.Linq;
using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
public static class W1004Audit {
    const string Raw="nativeReflectionCaller", Core="ReflectionCallerStackCore", Plugin="EtgMultiplayerPlugin";
    const string Callers="Gameplay/Combat/EtgMultiplayerProjectileReflectionCallers.cs", Native="Gameplay/Combat/EtgMultiplayerProjectileReflectionNative.cs";
    static readonly CSharpParseOptions Opt=new CSharpParseOptions(LanguageVersion.CSharp5);
    public static readonly List<string> Parts=new List<string>();
    public static int Fields, Cores, Owners, Views;
    static string Flat(SyntaxNode n){return String.Concat(n.DescendantTokens().Select(t=>t.Text));}
    static void Need(bool b,string s){if(!b)throw new Exception(s);}
    static bool Inside(SyntaxNode n,string name){var t=n.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault();return t!=null && t.Identifier.ValueText==name;}
    static bool DirectWriteOrEscape(IdentifierNameSyntax id) {
        SyntaxNode n=id;
        var access=n.Parent as MemberAccessExpressionSyntax;
        if(access!=null && access.Name==n)n=access;
        while(n.Parent is ParenthesizedExpressionSyntax)n=n.Parent;
        var a=n.Parent as AssignmentExpressionSyntax;
        var arg=n.Parent as ArgumentSyntax;
        return (a!=null && a.Left==n) || (arg!=null && arg.RefKindKeyword.RawKind!=0)
            || n.Parent is RefExpressionSyntax || n.Parent is MakeRefExpressionSyntax
            || n.Parent.IsKind(SyntaxKind.PreIncrementExpression) || n.Parent.IsKind(SyntaxKind.PostIncrementExpression)
            || n.Parent.IsKind(SyntaxKind.PreDecrementExpression) || n.Parent.IsKind(SyntaxKind.PostDecrementExpression)
            || n.Parent.IsKind(SyntaxKind.AddressOfExpression);
    }
    public static void Scan(string file,string text) {
        var tree=CSharpSyntaxTree.ParseText(text,Opt);
        // Escaped identifiers also go through Roslyn; the filter only elides irrelevant tree walking.
        if(file!=Callers && file!=Native && !text.Contains(Raw) && !text.Contains(Core) && !text.Contains("reflectionCallerStack") && !text.Contains("\\u") && !text.Contains("\\U"))return;
        Need(!tree.GetDiagnostics().Any(d=>d.Severity==DiagnosticSeverity.Error),"C#5 parse: "+file);
        var root=tree.GetRoot();
        foreach(var t in root.DescendantTrivia().Where(t=>t.IsKind(SyntaxKind.DisabledTextTrivia)))
            Need(!t.ToString().Contains(Raw) && !t.ToString().Contains("\\u") && !t.ToString().Contains("\\U"),"uninspected conditional access: "+file);
        foreach(var t in root.DescendantNodes().OfType<TypeDeclarationSyntax>()){
            string name=t.Identifier.ValueText;
            if(name==Core){
                Need(file==Callers && Inside(t,Plugin) && t.Modifiers.ToString()=="private sealed","unexpected Core owner");
                ++Cores;
                foreach(var member in t.Members){
                    var field=member as FieldDeclarationSyntax;var p=member as PropertyDeclarationSyntax;var m=member as MethodDeclarationSyntax;
                    if(field!=null)Need(Flat(field)=="privateNativeReflectionCallerScopenativeReflectionCaller;","exposed/extra Core state");
                    else if(p!=null)Need(Flat(p)=="publicNativeReflectionCallerScopeCurrent{get{returnnativeReflectionCaller;}}","mutable Core view");
                    else Need(m!=null && (m.ReturnType.ToString()=="NativeReflectionCallerScope" || m.ReturnType.ToString()=="void")
                        && !m.ParameterList.Parameters.Any(x=>x.Modifiers.Any()),"collection/byref escape");
                }
            }
            if(file==Callers && Inside(t,Plugin) && new[]{Core,"NativeReflectionCallerScope","NativeReflectionDeferredCall"}.Contains(name))Parts.Add(t.ToString());
            foreach(var f in t.Members.OfType<FieldDeclarationSyntax>())foreach(var v in f.Declaration.Variables){
                if(v.Identifier.ValueText==Raw){Need(file==Callers && name==Core,"external storage: "+file);Fields++;}
                if(v.Identifier.ValueText=="reflectionCallerStack"){
                    Need(file==Callers && name==Plugin && Flat(f)=="privatereadonlyReflectionCallerStackCorereflectionCallerStack=newReflectionCallerStackCore();","non-instance owner");
                    Owners++;Parts.Add(f.ToString());
                }
            }
            foreach(var p in t.Members.OfType<PropertyDeclarationSyntax>().Where(p=>p.Identifier.ValueText==Raw)){
                Need(file==Callers && name==Plugin && Flat(p)=="privateNativeReflectionCallerScopenativeReflectionCaller{get{returnreflectionCallerStack.Current;}}","writable/fake facade");
                Views++; Parts.Add(p.ToString());
            }
            if(name==Plugin)foreach(var m in t.Members.OfType<MethodDeclarationSyntax>()){
                string k=m.Identifier.ValueText;
                if((file==Callers && new[]{"ProjectileReflectionCallerPrefix","CompleteNativeReflectionCaller","NativeReflectionCallerCurrent","SameReflectionMethod","SameReflectionArguments","RememberClientReflectionCaller"}.Contains(k))
                    || (file==Native && (k=="ExecuteGrantedClientReflection" || k=="ClearHostProjectileReflections")))Parts.Add(m.ToString());
            }
        }
        foreach(var id in root.DescendantNodes().OfType<IdentifierNameSyntax>().Where(n=>n.Identifier.ValueText==Raw)){
            if(!Inside(id,Core))Need(!DirectWriteOrEscape(id),"external write/ref/out: "+file);
            else Need(!id.Ancestors().OfType<ArgumentSyntax>().Any(a=>a.RefKindKeyword.RawKind!=0),"Core byref escape");
        }
    }
}
'@
$src = Join-Path ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))) 'src'
$files = @(Get-ChildItem -LiteralPath $src -Recurse -File -Force -Filter '*.cs')
foreach ($f in $files) {
    [W1004Audit]::Scan([IO.Path]::GetRelativePath($src,$f.FullName).Replace('\','/'), [IO.File]::ReadAllText($f.FullName))
}
if ([W1004Audit]::Fields -ne 1 -or [W1004Audit]::Cores -ne 1 -or [W1004Audit]::Owners -ne 1 -or [W1004Audit]::Views -ne 1 -or [W1004Audit]::Parts.Count -ne 13) { throw "incomplete owner/projection: $([W1004Audit]::Parts.Count)" }
$neg = 0
foreach ($bad in 'p.nativeReflectionCaller=null;', 'p.nativeReflectionCaller++;','X(ref p.nativeReflectionCaller);','X(out p.\u006eativeReflectionCaller);') {
    try { [W1004Audit]::Scan('mutant.cs',"class Bad { void Test() { $bad } }") }
    catch { if ($_.Exception.ToString() -notlike '*external write/ref/out:*') {throw}; $neg++ }
}
if ($neg -ne 4) { throw "missed negative control: $neg/4" }
$model = 'using System; using System.Reflection; using System.Collections.Generic; public class EtgMultiplayerPlugin {' + [char]10 + ([W1004Audit]::Parts -join [char]10) + [char]10 + @'
// Boundary fixtures only. The scope record, caller identity, entry matching, two completion
// branches and the replay try/catch/finally and clear method above are the real source.
static EtgMultiplayerPlugin Instance;
bool sessionStarted=true, hosting=true, IsClient;
Guid wireSessionId=Guid.NewGuid(), incarnation=Guid.NewGuid(), branch=Guid.NewGuid();
uint sessionEpoch=1, binding=2; int myFloor=3,hostFloorCounter=3;
object projectileReflectionLifetime=new object(), manualPeer=new object();
uint LocalOriginBinding(){return binding;} Guid EnsureLocalIncarnation(){return incarnation;} Guid CurrentBranchId(){return branch;}
class NativeReflectionInvocation {} class NativeReflectionCall {public bool completed, nativeRunning,failed;public NativeReflectionCallerScope caller;}
class Gun {public bool HeroSwordDoesntBlank;} class PassiveReflectItem {} class SilencerInstance {}
object ClientReflectionEntryAnimator(object o){return null;} object ClientReflectionEntryOwner(object o){return null;}
bool TryDeferProjectionEntry(NativeReflectionCallerScope s, NativeReflectionDeferredCall d){return false;}
void FinishProjectileReflection(NativeReflectionCall c,bool ok){c.completed=true;}
NativeReflectionCallerScope whenFlushed;
void FlushReflectionTransportBatch(object peer,int count){whenFlushed=nativeReflectionCaller;}
class ClientReflectionPending {public NativeReflectionDeferredCall deferred;public object projectile=new object(),ownerActor;public float minimumSpeed,scale,damage,spread;public bool consumed=true, bodyCompleted=true, retarget;}
NativeReflectionDeferredCall clientReflectionReplaying; bool clientReflectionReplayInProgress;
static readonly MethodInfo CachedReflectBulletMethod=typeof(EtgMultiplayerPlugin).GetMethod("ReplayBody");
bool RunGrantedReflectionTail(ClientReflectionPending p,NativeReflectionDeferredCall d){return true;}
int logged,entered;bool throwInBody;
void LogBoth(string s){logged++;}
static int checks;
static void Check(bool b,string why){if(!b)throw new Exception(why);checks++;}
NativeReflectionCallerScope Prefix(object receiver,object[] args,MethodBase method){
    object state=null;Instance=this;
    Check(ProjectileReflectionCallerPrefix(true,ref state,receiver,args,method),"prefix unexpectedly suppressed");
    return (NativeReflectionCallerScope)state;
}
NativeReflectionCallerScope Open(){return Prefix(this,new object[0],null);}
public void ReplayBody(object tag){
    var d=clientReflectionReplaying;
    Check(clientReflectionReplayInProgress && d.authorized && !d.bound && nativeReflectionCaller==d.scope,"authorized replay initial scope");
    var miss=Prefix(this,new[]{new object()},d.method);
    Check(!d.bound && miss!=d.scope && miss.parent==d.scope,"wrong arguments must not rebind");
    CompleteNativeReflectionCaller(miss,null,true);
    var hit=Prefix(this,new[]{tag},d.method);Check(hit==d.scope && d.bound && nativeReflectionCaller==hit,"matched original scope");
    var repeat=Prefix(this,new[]{tag},d.method);Check(repeat!=hit && repeat.parent==hit,"repeat uses ordinary scope");
    entered++;
    if(throwInBody)throw new InvalidOperationException("test replay unwind");
    CompleteNativeReflectionCaller(repeat,null,true);CompleteNativeReflectionCaller(hit,null,true);
}
class Backend { public void Close(){} public void Retire(uint reason){} }
class HostProjectileReflection {public Backend endpoint=new Backend(),authority=new Backend();public object pendingGrant,pendingGrantInvocation,pendingGrantChannel;}
Dictionary<int,HostProjectileReflection> hostProjectileReflections=new Dictionary<int,HostProjectileReflection>();
List<object> reflectionSnapshotSources=new List<object>();object[] reflectionPublications=new object[1];
object released; void QuarantineUnsettledNativeReflection(HostProjectileReflection e){}
void ReleaseLeaseLifetime(object lease){
    Check(nativeReflectionCaller==null && ReferenceEquals(lease,projectileReflectionLifetime) && released==null,"clear BEFORE releasing old lifetime");
    Check(hostProjectileReflections.Count==0 && reflectionSnapshotSources.Count==0 && reflectionPublications[0]==null,"registry cleanup before release");released=lease;
}
static void TestScopes(){
    var a=new EtgMultiplayerPlugin();var b=new EtgMultiplayerPlugin();
    Check(a.nativeReflectionCaller==null && b.nativeReflectionCaller==null && a.reflectionCallerStack!=b.reflectionCallerStack,"independent empty stacks");
    var outer=a.Open();var inner=a.Open();var other=b.Open();
    Check(outer.parent==null && inner.parent==outer && other.parent==null && a.nativeReflectionCaller==inner && b.nativeReflectionCaller==other,"separate nested callers");
    a.CompleteNativeReflectionCaller(outer,null,true);
    Check(a.nativeReflectionCaller==inner && outer.completed,"non-top end does not pop");
    a.CompleteNativeReflectionCaller(inner,null,true);
    Check(a.nativeReflectionCaller==outer,"top end returns exact parent even if parent has since completed");
    Check(a.Open().parent==null,"completed parent not inherited");
    for(int i=0;i<9;i++){
        var p=new EtgMultiplayerPlugin();var old=p.Open();
        switch(i){case 0:old.lifetime=new object();break;case 1:old.plugin=b;break;case 2:old.session=Guid.Empty;break;case 3:old.epoch++;break;case 4:old.binding++;break;case 5:old.incarnation=Guid.Empty;break;case 6:old.branch=Guid.Empty;break;case 7:old.floor++;break;case 8:old.clientDeferred=true;break;}
        Check(p.Open().parent==null,"stale parent accepted "+i);
    }
    var lifetime=a.projectileReflectionLifetime;a.hostProjectileReflections.Add(1,new HostProjectileReflection());
    a.reflectionSnapshotSources.Add(new object());a.reflectionPublications[0]=new object();a.ClearHostProjectileReflections();
    Check(a.nativeReflectionCaller==null && a.released==lifetime && a.projectileReflectionLifetime!=lifetime && b.nativeReflectionCaller==other,"new lifetime and isolated reset");
}
static void TestReplay(bool fault){
    var p=new EtgMultiplayerPlugin();p.IsClient=true;p.hosting=false;
    var parent=p.Open();object tag=new object();var method=typeof(EtgMultiplayerPlugin).GetMethod("ReplayBody");
    var original=p.Prefix(p,new[]{tag},method);var d=original.deferred;d.wholeEntry=true;d.waiting=true;
    var atop=p.Open();p.CompleteNativeReflectionCaller(original,null,true);
    Check(p.nativeReflectionCaller==atop && p.whenFlushed==atop && !original.completed,"non-top waiting scope retained");
    p.CompleteNativeReflectionCaller(atop,null,true);p.CompleteNativeReflectionCaller(original,null,true);
    Check(p.whenFlushed==parent && p.nativeReflectionCaller==parent && !original.completed,"waiting pops only current before flush");
    var previous=p.Open();var previousReplay=new NativeReflectionDeferredCall();p.clientReflectionReplaying=previousReplay;p.clientReflectionReplayInProgress=true;
    p.throwInBody=fault;bool ok=p.ExecuteGrantedClientReflection(new ClientReflectionPending{deferred=d});
    Check(ok!=fault && p.entered==1 && p.logged==(fault?1:0),"success vs exceptional body");
    Check(!d.authorized && d.bound && p.nativeReflectionCaller==previous && previous!=original.parent && p.clientReflectionReplaying==previousReplay && p.clientReflectionReplayInProgress,"finally restores saved caller and prior grant");
}
public static int Verify(){TestScopes();TestReplay(false);TestReplay(true);return checks;}
}
'@
Add-Type -TypeDefinition $model -CompilerOptions '/langversion:5','/nowarn:0649'
$n=[EtgMultiplayerPlugin]::Verify()
"PASS T3-P2-W10-04: Roslyn src=$($files.Count); private instance fields=1; external writes/ref/out=0; mutable collection returns=0; negative controls=$neg/4; C#5 in-memory assertions=$n."
