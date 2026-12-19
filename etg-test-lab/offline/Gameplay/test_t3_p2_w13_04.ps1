#requires -Version 7.0
# Source-only: parse the full tree, then compile and run real attribution code in memory.
$ErrorActionPreference = 'Stop'
$src = Join-Path ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))) 'src'
$libs = @('Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp' | ForEach-Object { Join-Path $PSHOME "$_.dll" })
foreach($lib in $libs){ Add-Type -Path $lib }
Add-Type -CompilerOptions '/langversion:5','/nowarn:1701,1702' -ReferencedAssemblies ($libs + @('System.Runtime','System.Collections','System.Collections.Immutable','System.Linq')) -TypeDefinition @'
using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class FreezeAudit2776 {
    const string Field="applyingFreezeHitSlot", CoreName="FreezeHitAttributionSlotCore";
    const string Items="Gameplay/ItemsAndOther/Items/", Freeze=Items+"EtgMultiplayerFreezeHits.cs";
    const string Explosion=Items+"EtgMultiplayerPlayerExplosionDamage.cs", Blank="Gameplay/ItemsAndOther/Weapons/EtgMultiplayerBlanks.cs";
    public static string Core, Binding, ReplayBody, ExplosionBody, NativeBegin, NativeEnd, Relay;
    public static int Fields, OwnedWrites, Bindings, Observers;
    static void Need(bool ok,string message){if(!ok)throw new Exception(message);}
    static string Flat(SyntaxNode n){return string.Concat(n.DescendantTokens().Select(t=>t.Text));}
    static bool Owned(SyntaxNode n,string path){
        var t=n.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault();
        return path==Freeze && t!=null && t.Identifier.ValueText==CoreName && t.Parent is NamespaceDeclarationSyntax;
    }
    public static void Scan(string path,string source){
        var opts=new CSharpParseOptions(LanguageVersion.CSharp5);
        var root=CSharpSyntaxTree.ParseText(source,opts).GetRoot();
        foreach(var trivia in root.DescendantTrivia().Where(x=>x.IsKind(SyntaxKind.DisabledTextTrivia)))
            Need(!CSharpSyntaxTree.ParseText(trivia.ToString(),opts).GetRoot().DescendantTokens().Any(t=>t.ValueText==Field),"target in inactive code: "+path);
        foreach(var tok in root.DescendantTokens().Where(t=>t.ValueText==Field)){
            var v=tok.Parent as VariableDeclaratorSyntax;
            if(v!=null && v.Identifier==tok){
                var f=v.Parent.Parent as FieldDeclarationSyntax;
                Need(Owned(v,path)&&f!=null&&f.Modifiers.ToString()=="private"&&f.Declaration.Type.ToString()=="int","storage outside private instance core: "+path);
                Fields++;continue;
            }
            var id=tok.Parent as IdentifierNameSyntax;
            Need(id!=null,"unexpected field declaration or alias: "+path);
            SyntaxNode n=id;var m=n.Parent as MemberAccessExpressionSyntax;if(m!=null && m.Name==id)n=m;
            while(n.Parent is ParenthesizedExpressionSyntax)n=n.Parent;
            var arg=n.Parent as ArgumentSyntax;
            Need(!(arg!=null && arg.RefKindKeyword.RawKind!=0 || n.Parent is RefExpressionSyntax || n.Parent is MakeRefExpressionSyntax ||
                 n.Parent.IsKind(SyntaxKind.AddressOfExpression)),"ref/out escape: "+path);
            var assign=n.Parent as AssignmentExpressionSyntax;
            bool write=assign!=null&&assign.Left==n || n.Parent.IsKind(SyntaxKind.PreIncrementExpression) || n.Parent.IsKind(SyntaxKind.PostIncrementExpression)
                ||n.Parent.IsKind(SyntaxKind.PreDecrementExpression)||n.Parent.IsKind(SyntaxKind.PostDecrementExpression);
            Need(Owned(n,path),(write?"external write: ":"external reference: ")+path);
            if(write)OwnedWrites++;
        }
        if(path!=Freeze && path!=Explosion && path!=Blank)return;
        foreach(var t in root.DescendantNodes().OfType<ClassDeclarationSyntax>()){
            if(t.Identifier.ValueText==CoreName){
                Need(Core==null&&path==Freeze&&t.Parent is NamespaceDeclarationSyntax,"duplicate core");
                foreach(var mem in t.Members){
                    var f=mem as FieldDeclarationSyntax;var p=mem as PropertyDeclarationSyntax;var cmd=mem as MethodDeclarationSyntax;
                    Need(f!=null&&f.Modifiers.ToString()=="private"&&f.Declaration.Type.ToString()=="int"&&f.Declaration.Variables.Single().Identifier.ValueText==Field
                        || p!=null&&p.Type.ToString()=="int"&&p.AccessorList!=null&&p.AccessorList.Accessors.Single().IsKind(SyntaxKind.GetAccessorDeclaration)
                        || cmd!=null&&!cmd.Modifiers.Any(SyntaxKind.StaticKeyword)&&cmd.ReturnType.ToString()=="void"&&cmd.ParameterList.Parameters.All(q=>q.Type.ToString()=="int"&&q.Modifiers.Count==0),
                        "mutable/static/ref API: "+mem);
                }
                Core=t.ToString();
            }
            if(t.Identifier.ValueText!="EtgMultiplayerPlugin")continue;
            foreach(var f in t.Members.OfType<FieldDeclarationSyntax>().Where(x=>x.Declaration.Type.ToString()==CoreName)){
                Need(path==Freeze&&Flat(f)=="privatereadonly"+CoreName+"freezeHitAttribution=new"+CoreName+"();","instance binding");
                Bindings++;Binding=f.ToString();
            }
            foreach(var method in t.Members.OfType<MethodDeclarationSyntax>()){
                string name=method.Identifier.ValueText;
                if(path==Freeze && name=="ApplyRemoteFreezeHits"){
                    var saved=method.DescendantNodes().OfType<VariableDeclaratorSyntax>().Single(v=>v.Identifier.ValueText=="previousFreeze");
                    var block=saved.Ancestors().OfType<BlockSyntax>().First();
                    Need(Flat(((IfStatementSyntax)block.Parent).Condition)=="effect!=null","freeze effects guard");
                    ReplayBody=block.ToString();
                }
                if(path==Freeze && name=="FreezeHitAppliedPostfix")
                    Observers+=method.DescendantNodes().OfType<InvocationExpressionSyntax>().Count(i=>Flat(i)=="plugin.CaptureStatusParticipant(plugin.freezeHitAttribution.Current)");
                if(path==Explosion && name=="ApplyPlayerExplosionFreeze")
                    ExplosionBody=method.DescendantNodes().OfType<IfStatementSyntax>().Single(i=>Flat(i.Condition)=="!plugin.IsClient").Statement.ToString();
                if(path==Blank && name=="BlankNativeAttributionPrefix")NativeBegin=method.ToString();
                if(path==Blank && name=="BlankNativeAttributionFinalizer")NativeEnd=method.ToString();
                if(path==Blank && name=="ExecuteHostBlank")Relay=method.ToString();
            }
        }
    }
}
'@
$files = @(Get-ChildItem -LiteralPath $src -File -Recurse -Force -Filter '*.cs')
foreach($file in $files){
    $path=[IO.Path]::GetRelativePath($src,$file.FullName).Replace('\','/')
    [FreezeAudit2776]::Scan($path,[IO.File]::ReadAllText($file.FullName))
}
if([FreezeAudit2776]::Fields -ne 1 -or [FreezeAudit2776]::OwnedWrites -ne 3 -or [FreezeAudit2776]::Bindings -ne 1 -or [FreezeAudit2776]::Observers -ne 1){ throw 'field/owner/writer/consumer count' }
$neg=0
foreach($case in @(@('p.applyingFreezeHitSlot=3;','external write:'),@('++(p.applyingFreezeHitSlot);','external write:'),@('F(ref p.applyingFreezeHitSlot);','ref/out escape:'),@('F(out (p.applyingFreezeHitSlot));','ref/out escape:'))){
    $rejected=$false
    try{[FreezeAudit2776]::Scan('Outside.cs','class Bad{void Run(){'+$case[0]+'}}')}
    catch{if(!$_.Exception.ToString().Contains($case[1])){throw};$rejected=$true}
    if(!$rejected){throw "negative control passed: $($case[0])"};$neg++
}
$model=@'
using System;
namespace FreezeW13 {
__CORE__
public class PlayerController {}
public class EtgMultiplayerPlugin {
    __BINDING__
    public static EtgMultiplayerPlugin Instance;
    bool hosting=true,sessionStarted=true;
    static class GameManager { internal static readonly Game Instance=new Game(); }
    sealed class Game { internal readonly PlayerController PrimaryPlayer=new PlayerController(); }
    sealed class Actor { internal Action apply; internal void ApplyEffect(object e,float f,object p=null){apply();} }
    sealed class Hit {internal byte kind;internal float partial=1;}
    sealed class Health {
        internal int HealthHitSlot=9; internal Action afterRestore;
        internal void EnterHealthHit(int slot){HealthHitSlot=slot;}
        internal void RestoreHealthHit(int prior){HealthHitSlot=prior;if(afterRestore!=null)afterRestore();}
    }
    readonly Health statusDamageScope=new Health();
    void Replay(Actor actor,Hit action,int slot,object effect) __REPLAY__
    void Explosion(EtgMultiplayerPlugin plugin, Actor actor, object effect, float sourcePartialAmount, object sourceProjectile) __EXPLOSION__
    static class Time {internal const float unscaledTime=1;}
    enum BlankEffectOutcome { Ok, FailedBeforeEffect }
    sealed class PendingBlankReplay {
        internal int slot,center=1,radius=2,timeAtMaxRadius=3,capability=4;
        internal bool silent=false,breaksWalls=false,breaksObjects=false;
    }
    sealed class EnvironmentAttributionCore {
        internal struct Snapshot { internal int old; }
        internal int value; internal Action onCapture;
        internal Snapshot Capture(){if(onCapture!=null)onCapture();return new Snapshot{old=value};}
        internal void Set(int n,float time){value=n;}
        internal void Restore(Snapshot s){value=s.old;}
    }
    readonly EnvironmentAttributionCore environmentAttribution=new EnvironmentAttributionCore();
    int effectSlot=8;Action onBegin,onEnd;Func<int,BlankEffectOutcome> blank;
    int BeginEffectAttributionScope(int n){int old=effectSlot;effectSlot=n;if(onBegin!=null)onBegin();return old;}
    void EndEffectAttributionScope(int p){if(onEnd!=null)onEnd();effectSlot=p;}
    BlankEffectOutcome ExecuteBlankEffect(int c,int r,int t,bool s,bool w,bool o,bool h,int cap,int slot){return blank(slot);}
    __NATIVEBEGIN__
    __NATIVEEND__
    __RELAY__
    sealed class Marker:Exception {}
    static int checks;
    static void Check(bool value,string name){if(!value)throw new Exception(name);checks++;}
    public static int Run(){
        var a=Instance=new EtgMultiplayerPlugin();var b=new EtgMultiplayerPlugin();var f=a.freezeHitAttribution;
        Check(f.Current==-1&&b.freezeHitAttribution.Current==-1,"fresh default");
        f.EnterSource(7);Check(b.freezeHitAttribution.Current==-1,"independent default");b.freezeHitAttribution.EnterSource(3);
        var actor=new Actor();var nested=new Actor();
        foreach(byte kind in new byte[]{1,2,4,5,6,7}){
            bool isFreeze=kind<=2;int expected=isFreeze?2:7;
            foreach(bool throws in new[]{false,true}){
                actor.apply=delegate{
                    Check(f.Current==expected&&a.statusDamageScope.HealthHitSlot==(isFreeze?9:2),"freeze vs health attribution");
                    nested.apply=delegate{Check(f.Current==0,"nested host explosion");throw new Marker();};
                    try{a.Explosion(a,nested,null,0,null);throw new Exception("explosion swallowed");}catch(Marker){}
                    Check(f.Current==expected,"explosion restored enclosing slot");
                    f.EnterSource(11);if(throws)throw new Marker();
                };
                a.statusDamageScope.afterRestore=delegate{Check(f.Current==7,"freeze restored before health");};
                bool caught=false;try{a.Replay(actor,new Hit{kind=kind},2,null);}catch(Marker){caught=true;}
                Check(caught==throws&&f.Current==7&&a.statusDamageScope.HealthHitSlot==9,"freeze exit");
            }
        }
        var player=GameManager.Instance.PrimaryPlayer;object outer=null,inner=null,ignored=null;
        BlankNativeAttributionPrefix(new PlayerController(),ref ignored);BlankNativeAttributionFinalizer(ignored);
        Check(ignored==null&&f.Current==7,"nonlocal blank ignored");
        a.onBegin=delegate{Check(f.Current==7,"before native blank capture");f.EnterSource(5);};
        BlankNativeAttributionPrefix(player,ref outer);a.onBegin=null;
        Check(f.Current==0&&a.effectSlot==0,"local host blank");
        BlankNativeAttributionPrefix(player,ref inner);
        a.onEnd=delegate{Check(f.Current==0,"native end effect before restore");};
        BlankNativeAttributionFinalizer(inner);Check(f.Current==0&&a.effectSlot==0,"inner native blank");
        BlankNativeAttributionFinalizer(outer);Check(f.Current==5&&a.effectSlot==8,"native restores prefix snapshot, not sentinel");
        f.EnterSource(7);
        for(int mode=0;mode<3;mode++){
            a.environmentAttribution.value=6;
            a.environmentAttribution.onCapture=delegate{f.EnterSource(11);};
            a.onBegin=delegate{Check(f.Current==11,"relay capture and environment before begin");};
            a.onEnd=delegate{Check(f.Current==2,"relay end effect before freeze restore");};
            a.blank=delegate(int slot){
                Check(slot==2&&f.Current==slot&&a.effectSlot==2&&a.environmentAttribution.value==2,"forwarded blank owner");
                if(mode==2)throw new Marker();return mode==1?BlankEffectOutcome.FailedBeforeEffect:BlankEffectOutcome.Ok;
            };
            bool caught=false;try{
                var result=a.ExecuteHostBlank(new PendingBlankReplay{slot=2});
                Check(result==(mode==1?BlankEffectOutcome.FailedBeforeEffect:BlankEffectOutcome.Ok),"blank result");
            }catch(Marker){caught=true;}
            Check(caught==(mode==2)&&f.Current==7&&a.effectSlot==8,"relay restored original slot");
            Check(a.environmentAttribution.value==(mode==1?6:2),"environment rollback unchanged");
        }
        Check(b.freezeHitAttribution.Current==3,"second instance unaffected");
        return checks;
    }
}
}
'@
foreach($pair in @(@('CORE','Core'),@('BINDING','Binding'),@('REPLAY','ReplayBody'),@('EXPLOSION','ExplosionBody'),@('NATIVEBEGIN','NativeBegin'),@('NATIVEEND','NativeEnd'),@('RELAY','Relay'))){
    $name=$pair[1];$part=[FreezeAudit2776]::$name
    if([string]::IsNullOrEmpty($part)){throw "missing real source projection: $name"}
    $model=$model.Replace("__$($pair[0])__",$part)
}
Add-Type -TypeDefinition $model -CompilerOptions '/langversion:5'
$checks=[FreezeW13.EtgMultiplayerPlugin]::Run()
"PASS #2776 src=$($files.Count) privateFields=1 ownedWrites=3 externalWrites=0 refOut=0 mutableEscapes=0 negatives=$neg runtime=$checks C#5/in-memory"
