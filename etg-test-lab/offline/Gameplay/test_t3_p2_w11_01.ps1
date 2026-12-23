#requires -Version 7.0
# #2749. Real cookie iterator, cancellation, Gun Soul reset and scoped native iterator;
# only the Unity scheduler, players and native effects are test doubles. No build or DLL output.
$ErrorActionPreference = 'Stop'
$src = Join-Path ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))) 'src'
$libs = @('Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp' | ForEach-Object { Join-Path $PSHOME "$_.dll" })
foreach ($lib in $libs) { Add-Type -Path $lib }
Add-Type -ReferencedAssemblies ($libs + @('System.Runtime','System.Collections','System.Collections.Immutable','System.Linq')) -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class Cookie2749Audit {
    const string Owner="FriendshipCookieRevivalLeaseCore", Plugin="EtgMultiplayerPlugin";
    const string Cookie="Gameplay/ItemsAndOther/Coop/EtgMultiplayerFriendshipCookie.cs";
    static readonly string[] Names={"cookieRevivingPlayer","cookieRevival"};
    public static readonly Dictionary<string,string> Parts=new Dictionary<string,string>();
    public static readonly Dictionary<string,int> Readers=new Dictionary<string,int>();
    public static int Files, InternalWrites;
    static void Check(bool ok,string why){if(!ok)throw new Exception(why);}
    static string Flat(SyntaxNode n){return string.Concat(n.DescendantTokens().Select(t=>t.Text));}
    static SyntaxNode Parse(string s){return CSharpSyntaxTree.ParseText(s,new CSharpParseOptions(LanguageVersion.CSharp5)).GetRoot();}
    static bool Target(string n){return Array.IndexOf(Names,n)>=0;}
    static bool IsOwner(TypeDeclarationSyntax t,string file){
        return t!=null && file==Cookie && t.Identifier.ValueText==Owner && t.Parent is ClassDeclarationSyntax
            && ((ClassDeclarationSyntax)t.Parent).Identifier.ValueText==Plugin;
    }
    public static void CheckOrder(string core){
        var c=Parse("class Shell {"+core+"}").DescendantNodes().OfType<ClassDeclarationSyntax>().Single(t=>t.Identifier.ValueText==Owner);
        var m=c.Members.OfType<MethodDeclarationSyntax>().ToDictionary(t=>t.Identifier.ValueText,t=>Flat(t.Body));
        Check(m["StartRevival"]=="{cookieRevivingPlayer=player;cookieRevival=owner.RunCookieRevival(cookieRevivingPlayer);owner.StartCoroutine(cookieRevival);}","start order");
        Check(m["NativeCompleted"]=="{cookieRevival=null;}","completion order");
        Check(m["ReleaseAfterRevival"]=="{cookieRevivingPlayer=null;cookieRevival=null;}","finally order");
        Check(m["TakeForCancellation"]=="{IEnumeratorroutine=cookieRevival;cookieRevival=null;cookieRevivingPlayer=null;returnroutine;}","cancel order");
    }
    static SyntaxNode LValue(IdentifierNameSyntax id){
        SyntaxNode n=id; var ma=n.Parent as MemberAccessExpressionSyntax;
        if(ma!=null && ma.Name==id)n=ma;
        while(true){
            if(n.Parent is ParenthesizedExpressionSyntax){n=n.Parent;continue;}
            var a=n.Parent as ArgumentSyntax;
            if(a!=null && a.Parent is TupleExpressionSyntax){n=a.Parent;continue;}
            return n;
        }
    }
    public static void Scan(string file,string source){
        Files++;
        var root=Parse(source);
        foreach(var trivia in root.DescendantTrivia().Where(t=>t.IsKind(SyntaxKind.DisabledTextTrivia)))
            Check(!Names.Any(n=>trivia.ToString().Contains(n)),"conditional target: "+file);
        foreach(var t in root.DescendantNodes().OfType<TypeDeclarationSyntax>()){
            bool own=IsOwner(t,file);
            if(t.Identifier.ValueText==Owner){
                Check(own && t.Modifiers.ToString()=="private sealed","wrong core");
                Parts.Add("CORE",t.ToString()); CheckOrder(t.ToString());
                var fields=t.Members.OfType<FieldDeclarationSyntax>().Select(Flat).OrderBy(x=>x).ToArray();
                Check(fields.SequenceEqual(new[]{"privateIEnumeratorcookieRevival;","privatePlayerControllercookieRevivingPlayer;"}),"private instance storage");
                foreach(var m in t.Members){
                    var p=m as PropertyDeclarationSyntax; var f=m as MethodDeclarationSyntax;
                    Check(m is FieldDeclarationSyntax || p!=null && new[]{"internalPlayerControllerPlayer{get{returncookieRevivingPlayer;}}","internalIEnumeratorRoutine{get{returncookieRevival;}}"}.Contains(Flat(p))
                        || f!=null && new[]{"void","PlayerController","IEnumerator"}.Contains(f.ReturnType.ToString()) && !f.Modifiers.Any(SyntaxKind.StaticKeyword)
                        && !f.ParameterList.Parameters.Any(a=>a.Modifiers.Any()),"collection/ref/static API");
                }
            }
            if(file=="Gameplay/ItemsAndOther/Runtime/EtgMultiplayerScopedNativeIterator.cs" && t.Identifier.ValueText=="ScopedNativeIterator")Parts.Add("SCOPE",t.ToString());
            if(file=="Gameplay/Combat/EtgMultiplayerGunSoulRecoveryRevivalGateCore.cs" && t.Identifier.ValueText=="GunSoulRecoveryRevivalGateCore")Parts.Add("GATE",t.ToString());
            foreach(var f in t.Members.OfType<FieldDeclarationSyntax>()) foreach(var v in f.Declaration.Variables){
                Check(!Target(v.Identifier.ValueText)||own,"external storage: "+file);
                if(file=="Gameplay/Combat/EtgMultiplayerGunSoulRecovery.cs" && t.Identifier.ValueText==Plugin && v.Identifier.ValueText=="gunSoulRevivalGate")Parts.Add("GATEOWNER",f.ToString());
                if(v.Identifier.ValueText=="cookieRevivalLease"){
                    Check(file==Cookie && t.Identifier.ValueText==Plugin && Flat(f)=="privatereadonly"+Owner+"cookieRevivalLease=new"+Owner+"();","owner instance");
                    Parts.Add("OWNER",f.ToString());
                }
            }
            foreach(var p in t.Members.OfType<PropertyDeclarationSyntax>().Where(p=>Target(p.Identifier.ValueText))){
                string n=p.Identifier.ValueText;
                string want=n==Names[0]?"privatePlayerControllercookieRevivingPlayer{get{returncookieRevivalLease.Player;}}":"privateIEnumeratorcookieRevival{get{returncookieRevivalLease.Routine;}}";
                Check(file==Cookie && t.Identifier.ValueText==Plugin && Flat(p)==want,"facade not getter-only: "+file);
                Parts.Add(n,p.ToString());
            }
            foreach(var m in t.Members.OfType<MethodDeclarationSyntax>()){
                string n=m.Identifier.ValueText;
                if(file==Cookie && t.Identifier.ValueText==Plugin && (n=="RunCookieRevival"||n=="ClearCookieRevival"))Parts.Add(n,m.ToString());
                if(file=="Gameplay/Combat/EtgMultiplayerGunSoulRecovery.cs" && t.Identifier.ValueText==Plugin && n=="ContinueGunSoulNativeReset")Parts.Add("RESET",m.ToString());
                if(file=="Session/EtgMultiplayerLifecycle.cs" && n=="ApplyLocalCoopRevival"){
                    var branch=m.DescendantNodes().OfType<IfStatementSyntax>().Single(i=>Flat(i.Condition)=="life.revival==CoopRevivalKind.FriendshipCookie");
                    Parts.Add("ENTRY",branch.Statement.ToString());
                }
            }
            if(file=="Gameplay/Combat/EtgMultiplayerGunSoulRecovery.cs" && t.Identifier.ValueText=="GunSoulRecoveryNativeIterator"){
                var ctor=t.Members.OfType<ConstructorDeclarationSyntax>().Single();
                Check(Flat(ctor.Body).Contains("this.native=plugin.cookieRevivalLease.ScopeGunSoulIterator(native,revival.player);"),"native scope not wired");
                Parts.Add("NATIVE","ok");
            }
        }
        foreach(var id in root.DescendantNodes().OfType<IdentifierNameSyntax>().Where(i=>Target(i.Identifier.ValueText))){
            var n=LValue(id); var a=n.Parent as ArgumentSyntax;
            Check(!(a!=null && a.RefKindKeyword.RawKind!=0 || n.Parent is RefExpressionSyntax || n.Parent.IsKind(SyntaxKind.AddressOfExpression)),"byref: "+file);
            var assignment=n.Parent as AssignmentExpressionSyntax;
            bool write=(assignment!=null && assignment.Left==n) || n.Parent.IsKind(SyntaxKind.PreIncrementExpression) || n.Parent.IsKind(SyntaxKind.PreDecrementExpression)
                || n.Parent.IsKind(SyntaxKind.PostIncrementExpression) || n.Parent.IsKind(SyntaxKind.PostDecrementExpression);
            bool own=IsOwner(id.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault(),file);
            if(write){Check(own,"external write: "+file);InternalWrites++;}
            if(!own && !write){int count;Readers.TryGetValue(file,out count);Readers[file]=count+1;}
        }
    }
    public static void Finish(){
        Check(Parts.Count==12 && InternalWrites>0,"missing production projections");
        Check(Readers.ContainsKey("World/EtgMultiplayerEnvironment.cs") && Readers.ContainsKey("Gameplay/Combat/EtgMultiplayerGunSoulReset.cs"),"missing external readers");
    }
}
'@
$files = @(Get-ChildItem -LiteralPath $src -Recurse -Force -File -Filter '*.cs')
foreach($f in $files){[Cookie2749Audit]::Scan([IO.Path]::GetRelativePath($src,$f.FullName).Replace('\','/'),[IO.File]::ReadAllText($f.FullName))}
[Cookie2749Audit]::Finish()
$parts=[Cookie2749Audit]::Parts
$negative=0
foreach($spec in @(
    @('p.cookieRevivingPlayer=null;','external write'),
    @('(p.cookieRevival)=null;','external write'),
    @('F(ref (p.cookieRevival));','byref'),
    @('F(out p.cookieRevivingPlayer);','byref'))) {
    try {[Cookie2749Audit]::Scan('negative.cs','class Other { void Bad(){'+$spec[0]+'} }')}
    catch {if(!$_.Exception.ToString().Contains($spec[1])){throw};$negative++}
}
$swapped=[regex]::Replace($parts['CORE'],'(cookieRevivingPlayer = null;)(\s+)(cookieRevival = null;)','$3$2$1')
try {[Cookie2749Audit]::CheckOrder($swapped)} catch {if(!$_.Exception.ToString().Contains('finally order')){throw};$negative++}
if($negative -ne 5){throw "one or more negative controls accepted: $negative/5 blocked"}

$model=@'
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;

namespace Cookie2749 {
__SCOPE__
__GATE__
public class EtgMultiplayerPlugin {
    __GATEOWNER__
    __RESET__
    __CORE__
    __OWNER__
    __cookieRevivingPlayer__
    __cookieRevival__
    __RunCookieRevival__
    __ClearCookieRevival__
    sealed class PlayerController {
        internal bool IsGhost,IsCurrentlyCoopReviving,UseArmorlessAnim;
        internal PlayerInputState CurrentInputState;
        internal readonly Health healthHaver=new Health();
        internal readonly Animator spriteAnimator=new Animator();
        internal readonly Transform transform=new Transform();
        internal IEnumerator native;internal Action reset;
        internal void ContinueDarkSoulResetCoop(){reset();}
        internal IEnumerator CoopResurrectInternal(object p, tk2dSpriteAnimationClip c,bool b){return native;}
        internal void ClearInputOverride(string s){} internal void ClearDeadFlags(){}
    }
    enum PlayerInputState {AllInput}
    sealed class Health {internal bool IsDead,IsVulnerable;}
    sealed class Animator {internal tk2dSpriteAnimationClip GetClipByName(string n){return null;}}
    sealed class tk2dSpriteAnimationClip {}
    sealed class Transform {internal object position;}
    static class Chest {internal static void ToggleCoopChests(bool v){}}
    static class AccessTools {
        const BindingFlags Flags=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance;
        internal static MethodInfo Method(Type t,string n){return t.GetMethod(n,Flags);}
        internal static FieldInfo Field(Type t,string n){return t.GetField(n,Flags);}
    }
    sealed class GameManager {internal static readonly GameManager Instance=new GameManager();internal PlayerController PrimaryPlayer;}
    sealed class GunSoulRecoveryRevival {}

    sealed class Native : IEnumerator,IDisposable {
        internal Action step,drop;internal int waits;
        public bool MoveNext(){if(step!=null)step();return waits-->0;}
        public object Current {get{return "native-yield";}}
        public void Reset(){throw new NotSupportedException();}
        public void Dispose(){if(drop!=null)drop();}
    }
    bool IsClient,cookieRevivalAborted,localDowned; int mySlot; IEnumerator scheduled;
    readonly List<string> trace=new List<string>();
    static int checks;
    static void Check(bool b,string s){if(!b)throw new Exception(s);checks++;}
    void Empty(){Check(cookieRevival==null && cookieRevivingPlayer==null,"both released");}
    void Entry(PlayerController player){GameManager.Instance.PrimaryPlayer=player; __ENTRY__ }
    void StartCoroutine(IEnumerator r){Check(r!=null && cookieRevival==r && cookieRevivingPlayer==GameManager.Instance.PrimaryPlayer,"published before start");scheduled=r;trace.Add("start");}
    void StopCoroutine(IEnumerator r){Empty();Check(cookieRevivalAborted && r==scheduled,"cancel before stop");trace.Add("stop");}
    void RestoreCoopPlayer(bool dead){Check(!dead && cookieRevival==null && cookieRevivingPlayer!=null,"detach routine before restore");trace.Add("restore");}
    void BeginLocalRecovery(){trace.Add("recover");}
    void BeginRevivalTraversalTrace(){trace.Add("trace");}
    void LogBoth(string s){trace.Add("log");}
    void RecoverCoopPitFall(PlayerController p){Check(p==cookieRevivingPlayer && cookieRevival==scheduled,"native starts bound");}
    void RestoreCoopStatusLayer(PlayerController p){}
    static void EventOrder(EtgMultiplayerPlugin p,string expected){Check(string.Join(",",p.trace)==expected,"event order "+string.Join(",",p.trace));p.trace.Clear();}
    static void ExpectFault(Action op){bool failed=false;try{op();}catch(InvalidOperationException){failed=true;}Check(failed,"expected native failure");}
    public static int Run(){
        var a=new EtgMultiplayerPlugin();var b=new EtgMultiplayerPlugin();a.Empty();b.Empty();
        var na=new Native{waits=1};var nb=new Native{waits=1};
        var pa=new PlayerController{native=na};var pb=new PlayerController{native=nb};
        a.Entry(pa);var ar=a.cookieRevival;b.Empty();b.Entry(pb);var br=b.cookieRevival;
        Check(a.cookieRevivingPlayer==pa && b.cookieRevivingPlayer==pb && ar!=br,"per-instance");
        a.Entry(pb);Check(a.cookieRevival==ar && a.cookieRevivingPlayer==pa,"occupied entry unchanged");
        na.drop=delegate{a.Empty();Check(!a.cookieRevivalAborted,"ordinary dispose");a.trace.Add("dispose");};
        Check(ar.MoveNext() && (string)ar.Current=="native-yield" && !ar.MoveNext(),"normal iterator");
        EventOrder(a,"start,restore,recover,trace,log,dispose");a.Empty();
        Check(b.cookieRevival==br && b.cookieRevivingPlayer==pb && br.MoveNext(),"other lease intact");
        nb.drop=delegate{b.Empty();Check(b.cookieRevivalAborted,"cancel visible to native dispose");b.trace.Add("dispose");};
        b.ClearCookieRevival(); b.ClearCookieRevival();b.Empty();Check(!b.cookieRevivalAborted,"cancel flag reset");
        EventOrder(b,"start,stop,dispose");
        na.step=delegate{throw new InvalidOperationException();};a.Entry(pa);ExpectFault(delegate{a.cookieRevival.MoveNext();});a.Empty();
        EventOrder(a,"start,dispose");na.step=null;na.drop=null;

        a.Entry(pa); b.Entry(pb);ar=a.cookieRevival;br=b.cookieRevival;
        var outer=new PlayerController();var inner=new PlayerController();var journal=new GunSoulRecoveryRevival();
        var persistent=new GunSoulRecoveryRevival();var g=a.gunSoulRevivalGate;g.Publish(persistent);
        a.IsClient=true;
        inner.reset=delegate{Check(a.cookieRevivingPlayer==inner && g.Starting==persistent,"nested client reset");throw new InvalidOperationException();};
        outer.reset=delegate{
            Check(a.cookieRevivingPlayer==outer && g.Starting==journal,"journal borrow");
            bool caught=false;try{a.ContinueGunSoulNativeReset(inner,null,true);}catch(TargetInvocationException e){caught=e.InnerException is InvalidOperationException;}
            Check(caught && a.cookieRevivingPlayer==outer && g.Starting==journal,"unwind nested reset");
        };
        a.ContinueGunSoulNativeReset(outer,journal,false);Check(a.cookieRevivingPlayer==pa && g.Starting==null,"restore journal");
        a.IsClient=false;inner.reset=delegate{Check(a.cookieRevivingPlayer==inner && g.Starting==null,"host selected reset");};a.ContinueGunSoulNativeReset(inner,null,true);
        Check(a.cookieRevivingPlayer==pa && a.cookieRevival==ar && b.cookieRevival==br && b.cookieRevivingPlayer==pb,"borrow leaves leases intact");
        var n1=new Native{waits=1};var n2=new Native();
        var s1=a.cookieRevivalLease.ScopeGunSoulIterator(n1,outer);var s2=a.cookieRevivalLease.ScopeGunSoulIterator(n2,inner);
        n2.step=delegate{Check(a.cookieRevivingPlayer==inner,"nested step");throw new InvalidOperationException();};
        n1.step=delegate{Check(a.cookieRevivingPlayer==outer,"outer step");ExpectFault(delegate{s2.MoveNext();});Check(a.cookieRevivingPlayer==outer,"restore nested step");};
        Check(s1.MoveNext() && a.cookieRevivingPlayer==pa && (string)s1.Current=="native-yield","restore on yield");
        Check(!s1.MoveNext() && a.cookieRevivingPlayer==pa,"restore at exhaustion");
        n1.drop=delegate{Check(a.cookieRevivingPlayer==outer,"borrow for dispose");throw new InvalidOperationException();};
        ExpectFault(delegate{((IDisposable)s1).Dispose();});Check(a.cookieRevivingPlayer==pa && a.cookieRevival==ar,"restore on dispose fault");
        a.ClearCookieRevival();b.ClearCookieRevival();a.Empty();b.Empty();
        return checks;
    }
}
}
'@
foreach($key in $parts.Keys){$model=$model.Replace(('__'+$key+'__'),$parts[$key])}
Add-Type -TypeDefinition $model -CompilerOptions '/langversion:5','/nowarn:0649,0414'
$n=[Cookie2749.EtgMultiplayerPlugin]::Run()
Write-Output ("PASS #2749 src={0} privateFields=2 getterOnly=2 externalWrites=0 refOut=0 collectionEscapes=0 coreWrites={1} negative={2}/5 runtime={3} C#5/in-memory" -f $files.Count,[Cookie2749Audit]::InternalWrites,$negative,$n)
