#requires -Version 7.0
# T3-P2-W8-06 / #2718. Actual source projections; all native boundaries are offline doubles.
$ErrorActionPreference = 'Stop'
$src = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../src'))
$refs = @([Microsoft.CodeAnalysis.SyntaxTree].Assembly.Location, [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree].Assembly.Location)
$refs += @(Get-ChildItem -LiteralPath (Join-Path $PSHOME 'ref') -Filter '*.dll' | ForEach-Object FullName)
Add-Type -ReferencedAssemblies $refs -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class BossRevivalAudit2718
{
    const string Core = "BossRevivalInvocationCore", Holder = "bossRevivalInvocation";
    static readonly string[] Names = {"bossRevivingPlayer","bossRevival"}, Views = {"Player","Routine"}, Types = {"PlayerController","IEnumerator"};
    static readonly CSharpParseOptions Opt = new CSharpParseOptions(LanguageVersion.CSharp5);
    static void Need(bool ok,string message) { if (!ok) throw new InvalidOperationException(message); }
    static string Flat(SyntaxNode n) { return string.Concat(n.DescendantTokens().Select(t => t.Text)); }
    static MethodDeclarationSyntax Method(ClassDeclarationSyntax c,string name)
    { return c.Members.OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText==name); }
    static bool Target(SyntaxToken t)
    { if (!t.IsKind(SyntaxKind.IdentifierToken)) return false; string s=t.ValueText; return s==Holder || s==Core || Names.Contains(s); }

    static void Ordered(BlockSyntax block, params string[] expected)
    {
        var ss=block.Statements.Select(Flat).ToList();
        int at=ss.IndexOf(expected[0]);
        Need(at>=0 && ss.Skip(at).Take(expected.Length).SequenceEqual(expected),"reset order: "+string.Join(" -> ",expected));
    }

    // Classify rebinding the reference, not writing another object's field through a read.
    static int Operation(IdentifierNameSyntax id)
    {
        ExpressionSyntax x=id;
        var access=id.Parent as MemberAccessExpressionSyntax;
        if (access!=null && access.Name==id) x=access;
        while (x.Parent is ParenthesizedExpressionSyntax) x=(ExpressionSyntax)x.Parent;
        var a=x.Parent as ArgumentSyntax;
        if ((a!=null && a.RefKindKeyword.RawKind!=0) || x.Parent is RefExpressionSyntax
            || (x.Parent!=null && x.Parent.IsKind(SyntaxKind.AddressOfExpression))) return 2;
        var assign=x.Parent as AssignmentExpressionSyntax;
        if (assign!=null && assign.Left==x) return 1;
        if (x.Parent!=null && (x.Parent.IsKind(SyntaxKind.PreIncrementExpression) || x.Parent.IsKind(SyntaxKind.PostIncrementExpression)
            || x.Parent.IsKind(SyntaxKind.PreDecrementExpression) || x.Parent.IsKind(SyntaxKind.PostDecrementExpression))) return 1;
        return 0;
    }

    static int Forbidden(IdentifierNameSyntax id, ClassDeclarationSyntax core, SemanticModel model)
    {
        string n=id.Identifier.ValueText;
        if (!Names.Contains(n) && n!=Holder && !Views.Contains(n)) return 0;
        int op=Operation(id);
        if (op==0) return 0;
        if (Views.Contains(n))
        {
            var binding=model.GetSymbolInfo(id);
            var access=id.Parent as MemberAccessExpressionSyntax;
            var type=access==null?null:model.GetTypeInfo(access.Expression).Type;
            string qualified="EtgMultiplayer.EtgMultiplayerPlugin."+Core;
            if ((type==null || type.ToDisplayString()!=qualified) && !new[]{binding.Symbol}.Concat(binding.CandidateSymbols)
                .Any(s=>s!=null && s.ContainingType!=null && s.ContainingType.ToDisplayString()==qualified)) return 0;
        }
        var enclosing=id.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault();
        return op==1 && Names.Contains(n) && enclosing!=null && enclosing.SyntaxTree==core.SyntaxTree && enclosing.Span==core.Span ? 0 : op;
    }

    public static string Project(string src,out string report)
    {
        var files=Directory.GetFiles(src,"*.cs",SearchOption.AllDirectories);
        var trees=new List<SyntaxTree>();
        foreach (string file in files)
        {
            var t=CSharpSyntaxTree.ParseText(File.ReadAllText(file),Opt,file);
            var root=t.GetRoot();
            Need(!root.DescendantTrivia().Where(x=>x.IsKind(SyntaxKind.DisabledTextTrivia) || x.IsKind(SyntaxKind.SkippedTokensTrivia))
                .Any(x=>SyntaxFactory.ParseTokens(x.ToString()).Any(Target)), "unexamined target in "+file);
            if (root.DescendantTokens().Any(Target) || root.DescendantNodes().OfType<IdentifierNameSyntax>()
                .Any(i=>Views.Contains(i.Identifier.ValueText) && Operation(i)!=0)) trees.Add(t);
        }
        var compilation=CSharpCompilation.Create("BossOwner2718",trees,new[]{MetadataReference.CreateFromFile(typeof(object).Assembly.Location)},
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var classes=trees.SelectMany(t=>t.GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>()).ToList();
        var core=classes.Single(c=>c.Identifier.ValueText==Core);
        var boss=(ClassDeclarationSyntax)core.Parent;
        Need(boss.Identifier.ValueText=="EtgMultiplayerPlugin" && core.Modifiers.Any(SyntaxKind.PrivateKeyword)
            && core.Modifiers.Any(SyntaxKind.SealedKeyword), "owner not private to the plugin");
        var fields=core.Members.OfType<FieldDeclarationSyntax>().Select(Flat).ToArray();
        Need(fields.OrderBy(x=>x).SequenceEqual(Names.Select((n,i)=>"private"+Types[i]+n+";").OrderBy(x=>x)), "two private instance fields with null defaults");
        var holder=boss.Members.OfType<FieldDeclarationSyntax>().Single(f=>f.Declaration.Variables.Any(v=>v.Identifier.ValueText==Holder));
        Need(Flat(holder)=="privatereadonly"+Core+Holder+"=new"+Core+"();","shared or replaceable owner");
        var members=new List<string> {core.ToString(),holder.ToString()};
        for (int i=0;i<Names.Length;i++)
        {
            var p=boss.Members.OfType<PropertyDeclarationSyntax>().Single(x=>x.Identifier.ValueText==Names[i]);
            var v=core.Members.OfType<PropertyDeclarationSyntax>().Single(x=>x.Identifier.ValueText==Views[i]);
            Need(Flat(p)=="private"+Types[i]+Names[i]+"{get{return"+Holder+"."+Views[i]+";}}" &&
                Flat(v)=="internal"+Types[i]+Views[i]+"{get{return"+Names[i]+";}}","read-only forwarding: "+Names[i]);
            members.Add(p.ToString());
        }
        Need(core.Members.OfType<PropertyDeclarationSyntax>().Count()==2 &&
            core.Members.All(m=>m is PropertyDeclarationSyntax || m is FieldDeclarationSyntax || m is MethodDeclarationSyntax) &&
            core.Members.OfType<MethodDeclarationSyntax>().All(m=>Flat(m.ReturnType)=="void" && !m.Modifiers.Any(SyntaxKind.StaticKeyword)
                && m.ParameterList.Parameters.All(p=>p.Modifiers.Count==0)),"collection, reference or static escape in owner API");
        Need(Method(core,"BindAndCreateRoutine").Body.Statements.Select(Flat).SequenceEqual(new[]{
            "bossRevivingPlayer=player;","bossRevival=owner.RunBossRevival(bossRevivingPlayer);"}),"record player before constructing coroutine");

        int externalWrites=0, escapes=0, ownedWrites=0, cookieReads=0, envReads=0;
        foreach (var t in trees)
        {
            var root=t.GetRoot(); var model=compilation.GetSemanticModel(t,true);
            foreach (var f in root.DescendantNodes().OfType<FieldDeclarationSyntax>())
            foreach (var v in f.Declaration.Variables.Where(v=>Names.Contains(v.Identifier.ValueText) || v.Identifier.ValueText==Holder))
                Need(f.SyntaxTree==core.SyntaxTree && (f.Parent.Span==core.Span || f.Span==holder.Span),"legacy field outside owner: "+v.GetLocation().GetLineSpan());
            foreach (var id in root.DescendantNodes().OfType<IdentifierNameSyntax>())
            {
                int op=Forbidden(id,core,model);
                if (op==1) externalWrites++; if (op==2) escapes++;
                if (op!=0) throw new Exception("forbidden "+(op==2?"reference escape":"write")+" at "+id.GetLocation().GetLineSpan());
                if (!Names.Contains(id.Identifier.ValueText)) continue;
                if (Operation(id)==1) ownedWrites++;
                string file=Path.GetFileName(t.FilePath);
                if (file!="EtgMultiplayerFriendshipCookie.cs" && file!="EtgMultiplayerEnvironment.cs") continue;
                var p=model.GetSymbolInfo(id).Symbol as IPropertySymbol;
                Need(p!=null && p.SetMethod==null && p.ContainingType.Name=="EtgMultiplayerPlugin", "lost reader binding in "+file);
                if (file=="EtgMultiplayerFriendshipCookie.cs") cookieReads++; else envReads++;
            }
        }
        Need(cookieReads>=2 && envReads>=2,"missing original external reads");
        string[] negatives={"p.bossRevival=null;","bossRevivingPlayer=null;","alias.bossRevival=null;",
            "Use(ref p.bossRevivingPlayer);","Use(out bossRevival);","p.bossRevivalInvocation=null;",
            "alias.Routine=null;","Use(ref alias.Player);"};
        var bad=CSharpSyntaxTree.ParseText("namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { void Bad(EtgMultiplayerPlugin p) { var alias=p."
            +Holder+";\n"+string.Join("\n",negatives)+" } } }",Opt);
        var bm=compilation.AddSyntaxTrees(bad).GetSemanticModel(bad,true);
        var statements=bad.GetRoot().DescendantNodes().OfType<ExpressionStatementSyntax>().ToArray();
        Need(statements.Length==negatives.Length,"bad negative-control setup");
        foreach (var s in statements)
            Need(s.DescendantNodes().OfType<IdentifierNameSyntax>().Any(id=>Forbidden(id,core,bm)!=0),"accepted negative "+s);

        Func<string,ClassDeclarationSyntax> plugin=file=>classes.Single(c=>c.Identifier.ValueText=="EtgMultiplayerPlugin" && Path.GetFileName(c.SyntaxTree.FilePath)==file);
        var life=plugin("EtgMultiplayerLifecycle.cs"); var cookie=plugin("EtgMultiplayerFriendshipCookie.cs"); var env=plugin("EtgMultiplayerEnvironment.cs");
        var begin=Method(life,"ApplyLocalCoopRevival").Body.Statements.OfType<IfStatementSyntax>().Single(s=>Flat(s.Condition)=="life.revival==CoopRevivalKind.Boss");
        var iterator=Method(boss,"RunBossRevival").Body.Statements.OfType<TryStatementSyntax>().Single();
        Ordered(iterator.Block,Holder+".DetachRoutine();","RestoreCoopPlayer(false);","BeginLocalRecovery();");
        Ordered(iterator.Finally.Block,"IDisposablenative=bossNativeRevivalasIDisposable;","if(native!=null)native.Dispose();",
            "bossNativeRevival=null;",Holder+".ReleasePlayer();",Holder+".DetachRoutine();");
        var cancel=Method(boss,"ClearBossRevival").Body;
        var idle=cancel.Statements.OfType<IfStatementSyntax>().Single(s=>Flat(s.Condition)=="routine==null");
        Ordered((BlockSyntax)idle.Statement,Holder+".ReleasePlayer();","bossNativeRevival=null;","return;");
        var stop=cancel.Statements.OfType<TryStatementSyntax>().Single();
        Ordered(stop.Block,"StopCoroutine(routine);","IDisposabledisposable=routineasIDisposable;","if(disposable!=null)disposable.Dispose();");
        Ordered(stop.Finally.Block,"bossRevivalAborted=false;",Holder+".DetachRoutine();","bossNativeRevival=null;",Holder+".ReleasePlayer();");
        var restore=Method(env,"ClearEnvironmentState").Body.Statements.OfType<IfStatementSyntax>().Single(s=>Flat(s.Condition)=="bossRevival!=null");
        var clear=Method(life,"RestoreCoopPlayer").Body.Statements.First();
        Need(Flat(clear)=="ClearBossRevival();","restore must enter the actual reentrant cleanup path");
        members.Add("void BeginBossSlice(CoopLife life) {"+begin+"}");
        members.Add("void EnvironmentBossSlice() {"+restore+"}");
        members.Add("void RestoreCoopPlayer(bool heal) { ObserveRestore(heal); "+clear+" localDowned=false; }");
        foreach(string n in new[]{"bossNativeRevival","bossRevivalAborted"})
            members.Add(boss.Members.OfType<FieldDeclarationSyntax>().Single(f=>f.Declaration.Variables.Any(v=>v.Identifier.ValueText==n)).ToString());
        foreach(string n in new[]{"BossRevivalOtherPlayer","StartBossNativeRevival","RunBossRevival","ClearBossRevival"}) members.Add(Method(boss,n).ToString());
        foreach(string n in new[]{"CookieRevivalOtherPlayer","CookieRevivalPlayerUI"}) members.Add(Method(cookie,n).ToString());
        report="src="+files.Length+" privateFields="+fields.Length+" holder=1 readonlyFacades=2 ownedWrites="+ownedWrites+" externalWrites="+externalWrites
            +" ref/out="+escapes+" mutableCollectionEscapes=0 cookieReads="+cookieReads+" environmentReads="+envReads+" staticNegatives="+statements.Length+"/"+negatives.Length;
        return string.Join("\n",members);
    }
}
'@
$report = ''
$members = [BossRevivalAudit2718]::Project($src,[ref]$report)
$fixture = @'
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
namespace BossFixture2718
{
    public class Coroutine {}
    public class MonoBehaviour {
        public int starts;
        public Coroutine StartCoroutine(IEnumerator routine){starts++;return new Coroutine();}
    }
    public enum PlayableCharacters { Ordinary, Robot }
    public enum PlayerInputState { Locked, AllInput }
    public class HealthHaver {
        public bool IsDead, IsVulnerable=true;
        public float Armor, health;
        public float GetMaxHealth(){return 3f;}
        public void ForceSetCurrentHealth(float h){health=h;}
    }
    public class Visible {public bool enabled; public void SetActive(bool on){enabled=on;}}
    public class Sprite {public Visible renderer=new Visible();}
    public class PlayerController : MonoBehaviour {
        public PlayableCharacters characterIdentity;
        public bool ForceZeroHealthState, IsCurrentlyCoopReviving=true, m_handlingQueuedAnimation=true, IsGhost, deadFlags=true;
        public PlayerInputState CurrentInputState;
        public Visible specRigidbody=new Visible(), gameObject=new Visible();
        public Sprite sprite=new Sprite(); public HealthHaver healthHaver=new HealthHaver();
        public Action resurrect; public Action<string> clearInput;
        public void ResurrectFromBossKill(){resurrect();}
        public void ClearInputOverride(string key){clearInput(key);}
        public void ClearDeadFlags(){deadFlags=false;}
    }
    public class GameManager {
        public static readonly GameManager Instance=new GameManager();
        public PlayerController PrimaryPlayer, SecondaryPlayer=new PlayerController();
        public PlayerController GetOtherPlayer(PlayerController player){return SecondaryPlayer;}
    }
    public class dfPanel {public bool IsVisible;}
    public class UIController {
        public bool renderers,temporarilyPreventVisible=true;
        public readonly dfPanel panel=new dfPanel();
        public T GetComponent<T>() where T:class {return panel as T;}
        public void ToggleRenderers(bool on){renderers=on;}
    }
    public class GameUIRoot {
        public UIController[] ammoControllers={new UIController()}, itemControllers={new UIController()};
        public int reenables;
        public void ReenableCoopPlayerUI(PlayerController player){reenables++;}
    }
    static class AccessTools {
        public static MethodInfo Method(Type t,string name){return t.GetMethod(name);}
        public static FieldInfo Field(Type t,string name){return t.GetField(name);}
    }
    static class Mathf {public static float Min(float a,float b){return Math.Min(a,b);}}
    static class DifficultyRewardsPolicy {
        public static bool TryGetBossReviveVitals(int rules,bool robot,bool midRun,out float health,out float armor)
        {health=2f;armor=1f;return true;}
    }
    public class EtgMultiplayerPlugin {
        /* actual members */
        enum CoopRevivalKind { Ordinary, Boss }
        class CoopLife {public int reason; public CoopRevivalKind revival=CoopRevivalKind.Boss;}
        const int LifeReasonMidRunWait=1;
        static EtgMultiplayerPlugin Instance;
        int mySlot=1;
        readonly CoopLife receipt=new CoopLife();
        bool localMidRunGhostWaiting,localDowned=true,throwStop,throwDispose;
        PlayerController cookieRevivingPlayer,chestRevivingPlayer,restored;
        bool healSeen;
        Native native; IEnumerator started;
        readonly List<string> events=new List<string>();
        static int checks;
        static void Check(bool ok,string label){if(!ok)throw new Exception(label);checks++;}
        bool Empty(){return bossRevivingPlayer==null && bossRevival==null && bossNativeRevival==null && !bossRevivalAborted;}
        CoopLife GetCoopLife(int slot){return receipt;}
        int GetActiveFloorDifficultyRules(){return 1;}
        void RecoverCoopPitFall(PlayerController player){} void RestoreCoopStatusLayer(PlayerController player){}
        void EnsureBossRevivalSafePosition(PlayerController player){}
        void StartCoroutine(IEnumerator r){
            Check(r!=null && r==bossRevival && bossRevivingPlayer==GameManager.Instance.PrimaryPlayer,"start only after player and routine are bound");
            started=r;events.Add("start");
        }
        void StopCoroutine(IEnumerator r){
            Check(r==started && r==bossRevival && bossRevivingPlayer!=null && bossRevivalAborted,"player kept through StopCoroutine");
            events.Add("stop");if(throwStop)throw new InvalidOperationException("stop failed");
        }
        void ObserveRestore(bool heal){
            restored=bossRevivingPlayer;healSeen=heal;
            events.Add(bossRevival==null?"restore:detached":"restore:attached");
        }
        void BeginLocalRecovery(){Check(Empty(),"reentrant restore finished before recovery");events.Add("recovery");}
        void BeginRevivalTraversalTrace(){events.Add("trace");}
        void LogBoth(string message){events.Add("logged");}
        class Native : IEnumerator, IDisposable {
            readonly EtgMultiplayerPlugin owner; int steps; public int disposals;
            public Native(EtgMultiplayerPlugin p){owner=p;}
            public object Current{ get{return "native-frame";} }
            public bool MoveNext(){return steps++==0;}
            public void Reset(){throw new NotSupportedException();}
            public void Dispose(){
                Check(owner.bossRevivingPlayer!=null && owner.bossRevival==owner.started && owner.bossNativeRevival==this,
                    "binding remains during disposal of interrupted native coroutine");
                disposals++;owner.events.Add("dispose");
                if(owner.throwDispose)throw new InvalidOperationException("dispose failed");
            }
        }
        PlayerController NewPlayer(){
            var p=new PlayerController();
            p.resurrect=delegate{
                Check(p==bossRevivingPlayer && bossRevival==started && p.specRigidbody.enabled && p.gameObject.enabled && p.sprite.renderer.enabled,
                    "native receives captured primary player with active routine");
                native=new Native(this);
                Check(StartBossNativeRevival(p,native)==null && bossNativeRevival==native,"capture native coroutine for bound player");
                events.Add("native");
            };
            p.clearInput=delegate(string key){
                Check(key=="revivepause" && bossRevival==null && bossRevivingPlayer==null && bossNativeRevival==null,"iterator releases references before input reset");
                events.Add("input");
            };
            return p;
        }
        void Begin(PlayerController pc){
            Instance=this;GameManager.Instance.PrimaryPlayer=pc;BeginBossSlice(receipt);
        }
        void FirstFrame(PlayerController pc){
            Instance=this;GameManager.Instance.PrimaryPlayer=pc;
            Check(started.MoveNext() && (string)started.Current=="native-frame","outer iterator forwards real native yield");
        }
        void Events(params string[] order){
            Check(events.SequenceEqual(order),"unexpected order: "+string.Join(",",events));
        }
        public static void AbortProbe(){
            var a=new EtgMultiplayerPlugin();var p=a.NewPlayer();p.IsGhost=true;
            a.Begin(p);a.FirstFrame(p);a.ClearBossRevival();
            a.Events("start","native","stop","dispose","input");
            Check(a.Empty() && a.native.disposals==1 && !p.IsCurrentlyCoopReviving && p.deadFlags
                && !p.healthHaver.IsVulnerable && p.CurrentInputState==PlayerInputState.AllInput,"abort retains downed state and releases input");
            a.ClearBossRevival();a.Events("start","native","stop","dispose","input");
        }
        public static int Run(){
            var a=new EtgMultiplayerPlugin();var b=new EtgMultiplayerPlugin();
            var pc=a.NewPlayer();var qc=b.NewPlayer();var game=GameManager.Instance;
            Check(a.Empty() && b.Empty() && !ReferenceEquals(a.bossRevivalInvocation,b.bossRevivalInvocation),"per-instance null defaults");
            a.EnvironmentBossSlice();a.BeginBossSlice(new CoopLife{revival=CoopRevivalKind.Ordinary});a.Events();
            a.Begin(pc);var ra=a.started;a.Begin(qc);
            Check(a.bossRevival==ra && a.bossRevivingPlayer==pc,"duplicate receipt cannot replace active state");
            Check(BossRevivalOtherPlayer(game)==pc && CookieRevivalOtherPlayer(game,pc)==pc && CookieRevivalOtherPlayer(game,qc)==game.SecondaryPlayer,"preserved player reads");
            var ui=new GameUIRoot();CookieRevivalPlayerUI(ui,pc);CookieRevivalPlayerUI(ui,qc);
            Check(ui.reenables==1 && ui.ammoControllers[0].panel.IsVisible && ui.itemControllers[0].renderers && !ui.itemControllers[0].temporarilyPreventVisible,"cookie UI observes bound player");
            var other=new MonoBehaviour();
            Check(StartBossNativeRevival(other,ra)!=null && other.starts==1 && a.bossNativeRevival==null,"unrelated native owner uses normal start");
            b.Begin(qc);var rb=b.started;
            Check(a.bossRevival==ra && b.bossRevival==rb && rb!=ra && b.bossRevivingPlayer==qc,"simultaneous instances stay isolated");
            a.FirstFrame(pc);
            Check(!ra.MoveNext() && a.restored==pc && !a.healSeen && a.Empty() && b.bossRevival==rb && b.bossRevivingPlayer==qc,
                "success detaches only routine before reentrant restore, preserves other instance");
            a.Events("start","native","restore:detached","recovery","trace","logged","input");
            Check(!pc.IsCurrentlyCoopReviving && !pc.m_handlingQueuedAnimation && !pc.deadFlags && pc.healthHaver.IsVulnerable
                && pc.CurrentInputState==PlayerInputState.AllInput,"success ends native input overrides");
            Check(BossRevivalOtherPlayer(game)==game.SecondaryPlayer && CookieRevivalOtherPlayer(game,pc)==game.SecondaryPlayer,"reader fallback after completion");
            b.FirstFrame(qc);qc.healthHaver.IsDead=true;b.EnvironmentBossSlice();
            Check(b.restored==qc && b.healSeen && b.native.disposals==1 && b.Empty(),"environment reads active coroutine and its player's death state");
            b.Events("start","native","restore:attached","stop","dispose","input");
            b.EnvironmentBossSlice();b.Events("start","native","restore:attached","stop","dispose","input");

            AbortProbe();
            for(int i=0;i<2;i++){
                var c=new EtgMultiplayerPlugin();var p=c.NewPlayer();c.Begin(p);c.FirstFrame(p);
                c.throwStop=i==0;c.throwDispose=i==1;
                string fault=null;try{c.ClearBossRevival();}catch(InvalidOperationException ex){fault=ex.Message;}
                Check(fault==(i==0?"stop failed":"dispose failed") && c.Empty() && c.native.disposals==i,
                    "outer finally preserves original fault and clears both bindings");
                if(i==0)c.Events("start","native","stop");else c.Events("start","native","stop","dispose");
            }
            var early=new EtgMultiplayerPlugin();early.Begin(early.NewPlayer());early.ClearBossRevival();early.Events("start","stop");
            Check(early.Empty() && early.native==null,"cancellation before first iterator step");
            return checks;
        }
    }
}
'@
$opts = '/langversion:5','/warn:0'
Add-Type -TypeDefinition $fixture.Replace('/* actual members */',$members) -CompilerOptions $opts
$checks = [BossFixture2718.EtgMultiplayerPlugin]::Run()
# A too-early player release is still legal C# and passes the ownership scan. It must fail in the actual abort path.
$stop = 'StopCoroutine(routine);'
if (($members.Split($stop,[StringSplitOptions]::None)).Count -ne 2) {throw 'ambiguous or missing StopCoroutine mutation site'}
$badMembers = $members.Replace($stop,'bossRevivalInvocation.ReleasePlayer(); '+$stop)
Add-Type -TypeDefinition $fixture.Replace('BossFixture2718','BadBossFixture2718').Replace('/* actual members */',$badMembers) -CompilerOptions $opts
$fault = $null
try { [BadBossFixture2718.EtgMultiplayerPlugin]::AbortProbe() } catch { $fault = $_.Exception.GetBaseException().Message }
if ($fault -ne 'player kept through StopCoroutine') {throw "early-release control failed to detect the intended fault: $fault"}
Write-Output "PASS T3-P2-W8-06 $report runtimeChecks=$checks runtimeNegatives=1/1 CSharp5=in-memory"
