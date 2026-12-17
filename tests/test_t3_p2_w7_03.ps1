#requires -Version 7.0
# T3-P2-W7-03 / #2704. Real source, offline boundary stubs, in-memory C# 5 only.
$ErrorActionPreference = 'Stop'
$src = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../src'))
$refs = @([Microsoft.CodeAnalysis.SyntaxTree].Assembly.Location, [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree].Assembly.Location)
$refs += @(Get-ChildItem -LiteralPath (Join-Path $PSHOME 'ref') -Filter '*.dll' | ForEach-Object FullName)
Add-Type -ReferencedAssemblies $refs -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class ChestRevivalAudit2704
{
    const string Core = "CoopChestRevivalContextCore", Holder = "chestRevivalContext";
    static readonly string[] Names = { "chestRevivingPlayer", "chestRevival", "coopChestMode" };
    static readonly string[] Views = { "Player", "Routine", "CoopMode" };
    static readonly string[] Types = { "PlayerController", "IEnumerator", "bool" };
    static readonly CSharpParseOptions Options = new CSharpParseOptions(LanguageVersion.CSharp5);
    static void Need(bool ok, string msg) { if (!ok) throw new Exception(msg); }
    static string Flat(SyntaxNode n) { return string.Concat(n.DescendantTokens().Select(t => t.Text)); }
    static bool Relevant(SyntaxToken t) { return Names.Contains(t.ValueText) || t.ValueText == Core || t.ValueText == Holder; }
    static MethodDeclarationSyntax Method(TypeDeclarationSyntax c, string name)
    { return c.Members.OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == name); }
    static void Sequence(BlockSyntax b, params string[] expected)
    {
        var ss = b.Statements.Select(Flat).ToList();
        int start = ss.IndexOf(expected[0]);
        Need(start >= 0 && ss.Skip(start).Take(expected.Length).SequenceEqual(expected), "missing order: " + string.Join(" -> ",expected));
    }

    // Only the lvalue itself is a write: mutating a different object's member is not a rebind.
    static string Operation(IdentifierNameSyntax id)
    {
        ExpressionSyntax e = id;
        var member = id.Parent as MemberAccessExpressionSyntax;
        if (member != null && member.Name == id) e = member;
        while (e.Parent is ParenthesizedExpressionSyntax) e = (ExpressionSyntax)e.Parent;
        var arg = e.Parent as ArgumentSyntax;
        if (arg != null && arg.RefKindKeyword.RawKind != 0 || e.Parent is RefExpressionSyntax
            || e.Parent != null && e.Parent.IsKind(SyntaxKind.AddressOfExpression)) return "escape";
        var a = e.Parent as AssignmentExpressionSyntax;
        if (a != null && a.Left == e) return "write";
        if (e.Parent != null && (e.Parent.IsKind(SyntaxKind.PostIncrementExpression) || e.Parent.IsKind(SyntaxKind.PostDecrementExpression)
            || e.Parent.IsKind(SyntaxKind.PreIncrementExpression) || e.Parent.IsKind(SyntaxKind.PreDecrementExpression))) return "write";
        return null;
    }
    static bool Violation(IdentifierNameSyntax id, SemanticModel model, out bool other)
    {
        other = false;
        string name = id.Identifier.ValueText;
        if (!Names.Contains(name) && !Views.Contains(name) && name != Holder) return false;
        string op = Operation(id);
        if (op == null) return false;
        var binding = model.GetSymbolInfo(id);
        ISymbol symbol = binding.Symbol;
        var type = symbol == null || symbol.ContainingType == null ? "" : symbol.ContainingType.ToDisplayString();
        if (name == "chestRevival" && symbol is IFieldSymbol && type == "EtgMultiplayer.EtgMultiplayerPlugin.EnvironmentState")
        { other = true; return false; } // unrelated per-chest packet flag, never exempt solely by spelling
        if (Views.Contains(name))
        {
            // An invalid write to a getter may have a candidate instead of a successful symbol.
            string coreType = "EtgMultiplayer.EtgMultiplayerPlugin." + Core;
            var access = id.Parent as MemberAccessExpressionSyntax;
            var receiver = access == null ? null : model.GetTypeInfo(access.Expression).Type;
            if (type != coreType && (receiver == null || receiver.ToDisplayString() != coreType)
                && !binding.CandidateSymbols.Any(s => s.ContainingType != null && s.ContainingType.ToDisplayString() == coreType)) return false;
        }
        bool inside = id.Ancestors().OfType<TypeDeclarationSyntax>().First().Identifier.ValueText == Core;
        return op == "escape" || !inside || name == Holder;
    }

    public static string Project(string src, out string summary)
    {
        var files = Directory.GetFiles(src,"*.cs",SearchOption.AllDirectories);
        var trees = new List<SyntaxTree>();
        foreach (string file in files)
        {
            var tree = CSharpSyntaxTree.ParseText(File.ReadAllText(file),Options,file);
            var root = tree.GetRoot();
            Need(!root.DescendantTrivia().Where(t => t.IsKind(SyntaxKind.DisabledTextTrivia) || t.IsKind(SyntaxKind.SkippedTokensTrivia))
                .Any(t => SyntaxFactory.ParseTokens(t.ToString()).Any(Relevant)), "unexamined inactive target in " + file);
            if (root.DescendantTokens().Any(Relevant)) trees.Add(tree);
        }
        // Binding the actual declarations distinguishes five writes to EnvironmentState.chestRevival
        // from the plugin's IEnumerator with the same spelling. Unresolved target writes fail.
        var compilation = CSharpCompilation.Create("ChestOwnerAudit",trees,new[]{ MetadataReference.CreateFromFile(typeof(object).Assembly.Location) },
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var classes = trees.SelectMany(t => t.GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>()).ToList();
        var core = classes.Single(c => c.Identifier.ValueText == Core);
        var chest = (ClassDeclarationSyntax)core.Parent;
        Need(chest.Identifier.ValueText == "EtgMultiplayerPlugin" && core.Modifiers.Any(SyntaxKind.PrivateKeyword)
            && core.Modifiers.Any(SyntaxKind.SealedKeyword), "unique private owner");
        var fields = core.Members.OfType<FieldDeclarationSyntax>().Select(Flat).OrderBy(x => x);
        Need(fields.SequenceEqual(Names.Select((n,i) => "private" + Types[i] + n + ";").OrderBy(x => x)), "exact private instance fields");
        var holder = chest.Members.OfType<FieldDeclarationSyntax>().Single(f => f.Declaration.Variables.Any(v => v.Identifier.ValueText == Holder));
        Need(Flat(holder) == "privatereadonly" + Core + Holder + "=new" + Core + "();", "core must be allocated per plugin instance");
        var facades = new List<PropertyDeclarationSyntax>();
        for (int i=0; i<Names.Length; i++)
        {
            string n = Names[i], v = Views[i], type = Types[i];
            var p = chest.Members.OfType<PropertyDeclarationSyntax>().Single(x => x.Identifier.ValueText == n);
            var q = core.Members.OfType<PropertyDeclarationSyntax>().Single(x => x.Identifier.ValueText == v);
            Need(Flat(p) == "private"+type+n+"{get{return"+Holder+"."+v+";}}" && Flat(q) == "internal"+type+v+"{get{return"+n+";}}",
                "legacy getter / direct read-only core view: " + n);
            facades.Add(p);
        }
        Need(core.Members.OfType<PropertyDeclarationSyntax>().Count() == 3
            && core.Members.All(m => m is PropertyDeclarationSyntax || m is FieldDeclarationSyntax || m is MethodDeclarationSyntax)
            && core.Members.OfType<MethodDeclarationSyntax>().All(m => (Flat(m.ReturnType) == "bool" || Flat(m.ReturnType) == "void")
                && !m.Modifiers.Any(SyntaxKind.StaticKeyword) && m.ParameterList.Parameters.All(p => p.Modifiers.Count == 0)),
            "no ref/out, collection or object escape in core API");
        int dtoWrites = 0, cookieReads = 0, sceneReads = 0;
        foreach (var tree in trees)
        {
            var model = compilation.GetSemanticModel(tree,true);
            foreach (var f in tree.GetRoot().DescendantNodes().OfType<FieldDeclarationSyntax>())
            foreach (var v in f.Declaration.Variables.Where(x => Names.Contains(x.Identifier.ValueText) || x.Identifier.ValueText == Holder))
            {
                var owner = (TypeDeclarationSyntax)f.Parent;
                Need(owner.SyntaxTree == core.SyntaxTree && owner.Span == core.Span || f.SyntaxTree == holder.SyntaxTree && f.Span == holder.Span || (owner.Identifier.ValueText == "EnvironmentState" && v.Identifier.ValueText == "chestRevival"
                    && Flat(f.Declaration.Type) == "bool"), "duplicate legacy field: " + v.GetLocation().GetLineSpan());
            }
            foreach (var id in tree.GetRoot().DescendantNodes().OfType<IdentifierNameSyntax>())
            {
                bool other;
                Need(!Violation(id,model,out other),"external write or ref/out: " + id.GetLocation().GetLineSpan());
                if (other) dtoWrites++;
                string file = Path.GetFileName(tree.FilePath);
                if ((file == "EtgMultiplayerFriendshipCookie.cs" && id.Identifier.ValueText == Names[0])
                    || (file == "EtgMultiplayerEnvironmentSceneObjects.cs" && id.Identifier.ValueText == Names[2]))
                {
                    var prop = model.GetSymbolInfo(id).Symbol as IPropertySymbol;
                    Need(prop != null && prop.SetMethod == null && prop.ContainingType.Name == "EtgMultiplayerPlugin", "external caller lost read-only binding");
                    if (file == "EtgMultiplayerFriendshipCookie.cs") cookieReads++; else sceneReads++;
                }
            }
        }
        Need(cookieReads >= 2 && sceneReads >= 1 && dtoWrites > 0,"missing cookie, chest scene or independent DTO coverage");
        string[] mutations = { "p.coopChestMode=true;", "p.chestRevival=null;", "p.chestRevivingPlayer=null;",
            "Take(ref p.chestRevival);", "Take(out p.chestRevivingPlayer);", "p.coopChestMode^=true;",
            "var alias=p.chestRevivalContext; alias.chestRevival=null;", "p.chestRevivalContext.CoopMode=false;" };
        var negative = CSharpSyntaxTree.ParseText("namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { void Bad(EtgMultiplayerPlugin p) {"
            + string.Join("\n",mutations) + "} } }",Options);
        var negModel = compilation.AddSyntaxTrees(negative).GetSemanticModel(negative,true);
        int rejected = 0;
        foreach (var s in negative.GetRoot().DescendantNodes().OfType<ExpressionStatementSyntax>())
        {
            bool other;
            var ids = s.DescendantNodes().OfType<IdentifierNameSyntax>().ToArray();
            Need(ids.Any(id => Violation(id,negModel,out other)), "missed negative: " + s);
            rejected++;
        }
        Need(rejected == mutations.Length,"negative control count");

        Func<string,ClassDeclarationSyntax> plugin = file => classes.Single(c => c.Identifier.ValueText == "EtgMultiplayerPlugin" && Path.GetFileName(c.SyntaxTree.FilePath)==file);
        var life = plugin("EtgMultiplayerLifecycle.cs");
        var env = plugin("EtgMultiplayerEnvironment.cs");
        var chestBranch = Method(life,"ApplyLocalCoopRevival").Body.Statements.OfType<IfStatementSyntax>()
            .Single(s => Flat(s.Condition)=="life.revival==CoopRevivalKind.Chest||life.revival==CoopRevivalKind.ChestImmediate");
        Sequence(Method(core,"BindAndCreateRoutine").Body,"chestRevivingPlayer=player;","chestRevival=owner.RunChestRevival(chestRevivingPlayer,position,delay);");
        Sequence((BlockSyntax)chestBranch.Statement,"if(chestRevivingPlayer!=null)return;",
            Holder+".BindAndCreateRoutine(this,GameManager.Instance.PrimaryPlayer,life.anchor,life.revival==CoopRevivalKind.Chest);","StartCoroutine(chestRevival);","return;");
        var iterator = Method(chest,"RunChestRevival").Body.Statements.OfType<TryStatementSyntax>().Single();
        Sequence(iterator.Block,"while(chestNativeRevival.MoveNext())yieldreturnchestNativeRevival.Current;",Holder+".DetachRoutine();","RestoreCoopPlayer(false);","BeginLocalRecovery();");
        Sequence(iterator.Finally.Block,"IDisposablenative=chestNativeRevivalasIDisposable;","if(native!=null)native.Dispose();",
            "chestNativeRevival=null;",Holder+".UnbindPlayer();",Holder+".DetachRoutine();");
        var stop = Method(chest,"ClearChestRevival").Body.Statements.OfType<TryStatementSyntax>().Single();
        Sequence(stop.Block,"StopCoroutine(routine);","IDisposabledisposable=routineasIDisposable;","if(disposable!=null)disposable.Dispose();");
        Sequence(stop.Finally.Block,Holder+".DetachRoutine();","chestNativeRevival=null;",Holder+".UnbindPlayer();");
        var reset = Method(env,"ClearEnvironmentState").Body.Statements;
        var restore = reset.OfType<IfStatementSyntax>().Single(s => Flat(s.Condition)=="chestRevival!=null");
        var mode = reset.OfType<IfStatementSyntax>().Single(s => Flat(s.Condition)==Holder+".ChangeMode(false)");
        Need(reset.IndexOf(restore)<reset.IndexOf(mode),"mode reset independent and after restore");
        var cookies = plugin("EtgMultiplayerFriendshipCookie.cs");
        var members = new List<string>{core.ToString(),holder.ToString()};
        members.AddRange(facades.Select(p => p.ToString()));
        members.AddRange(new[]{ "SetCoopChestMode","CoopChestTogglePrefix","StartChestNativeRevival","RunChestRevival","ClearChestRevival" }.Select(n => Method(chest,n).ToString()));
        members.Add(Method(cookies,"CookieRevivalOtherPlayer").ToString());
        members.Add("void ApplyChest(CoopLife life) {\n"+chestBranch.ToString()+"\n}");
        members.Add("void ClearEnvironmentChestSlice() {\n"+restore.ToString()+"\n"+mode.ToString()+"\n}");
        summary = "src="+files.Length+" privateFields=3 holder=1 readonlyViews=3 externalWrites=0 ref/out=0 mutableCollectionEscapes=0 dtoWrites="+dtoWrites+
            " cookieReads="+cookieReads+" sceneModeReads="+sceneReads+" negativeControls="+rejected+"/"+mutations.Length;
        return string.Join("\n",members);
    }
}
'@
$report = ''
$members = [ChestRevivalAudit2704]::Project($src,[ref]$report)
$fixture = @'
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace ChestRevivalFixture2704
{
    public struct Vector2 { public int x,y; public Vector2(int x,int y) {this.x=x;this.y=y;} }
    public class WaitForSeconds { public readonly float Seconds; public WaitForSeconds(float t){Seconds=t;} }
    public class Coroutine {}
    public class MonoBehaviour {
        public int Started;
        public Coroutine StartCoroutine(IEnumerator it) { Started++; return new Coroutine(); }
    }
    public enum PlayerInputState { Locked, AllInput }
    public class Health { public bool IsDead, IsVulnerable; }
    public class Switch { public bool enabled; public void SetActive(bool on){enabled=on;} }
    public class Sprite { public Switch renderer = new Switch(); }
    public class PlayerController : MonoBehaviour
    {
        public Switch specRigidbody=new Switch(), gameObject=new Switch();
        public Sprite sprite=new Sprite();
        public Health healthHaver=new Health();
        public bool IsCurrentlyCoopReviving=true, m_handlingQueuedAnimation=true, deadFlags=true;
        public PlayerInputState CurrentInputState=PlayerInputState.Locked;
        public Action<string> OnClearInput;
        public void ClearInputOverride(string key){ OnClearInput(key); }
        public void ClearDeadFlags(){ deadFlags=false; }
    }
    public class GameManager
    {
        public static GameManager Instance=new GameManager();
        public PlayerController PrimaryPlayer, other=new PlayerController();
        public PlayerController GetOtherPlayer(PlayerController unused){return other;}
    }
    public static class AccessTools
    { public static FieldInfo Field(Type t,string s){return t.GetField(s,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic);} }
    public static class Chest
    { public static Action<bool> OnToggle; public static void ToggleCoopChests(bool mode){OnToggle(mode);} }

    public class EtgMultiplayerPlugin
    {
        /* actual source members */

        enum CoopRevivalKind { Ordinary, Chest, ChestImmediate }
        class CoopLife { public CoopRevivalKind revival; public Vector2 anchor; }
        static EtgMultiplayerPlugin Instance;
        bool sessionStarted=true;
        int mySlot=2, starts, stops, restores, localRecoveries, envNativeClears;
        PlayerController cookieRevivingPlayer, bossRevivingPlayer, restoredPlayer;
        IEnumerator chestNativeRevival, started;
        bool sawDetached, healSeen, failStop, failDispose;
        Vector2 nativeAnchor;
        NativeIterator lastNative;
        readonly NativeCall NativeChestResurrection;
        readonly ModeField NativeCoopChestMode;
        readonly List<string> events=new List<string>();
        static int checks;
        static void Check(bool ok,string label){if (!ok) throw new Exception(label); checks++;}
        public EtgMultiplayerPlugin(){NativeChestResurrection=new NativeCall(this);NativeCoopChestMode=new ModeField(this);}
        class ModeField
        {
            readonly EtgMultiplayerPlugin p; internal ModeField(EtgMultiplayerPlugin p){this.p=p;}
            internal void SetValue(object target,bool mode){
                Check(target==null && !mode && !p.coopChestMode,"floor clears native flag after owned mode");
                p.envNativeClears++;p.events.Add("mode-clear");
            }
        }
        class NativeCall
        {
            readonly EtgMultiplayerPlugin p; internal NativeCall(EtgMultiplayerPlugin p){this.p=p;}
            internal void Invoke(PlayerController player,object[] arguments){
                Check(player!=null && player==p.chestRevivingPlayer && p.chestRevival!=null,"native sees bound player and outer routine");
                Check(player.specRigidbody.enabled && player.gameObject.enabled && player.sprite.renderer.enabled,"native animation sees restored presentation");
                p.nativeAnchor=(Vector2)arguments[0]; p.lastNative=new NativeIterator(p);
                Check(StartChestNativeRevival(player,p.lastNative)==null && ReferenceEquals(p.chestNativeRevival,p.lastNative),"native coroutine captured for bound player");
            }
        }
        class NativeIterator : IEnumerator, IDisposable
        {
            readonly EtgMultiplayerPlugin p; int steps; public int disposals;
            internal NativeIterator(EtgMultiplayerPlugin p){this.p=p;}
            public bool MoveNext(){return steps++==0;} public object Current {get{return "native-frame";}}
            public void Reset(){throw new NotSupportedException();}
            public void Dispose(){
                disposals++; p.events.Add(p.chestRevival==null?"dispose:detached":"dispose:attached");
                Check(ReferenceEquals(this,p.chestNativeRevival) && p.chestRevivingPlayer!=null,"native disposed before references released");
                if(p.failDispose)throw new InvalidOperationException("dispose");
            }
        }
        void StartCoroutine(IEnumerator r){starts++;started=r;Check(r!=null && r==chestRevival && chestRevivingPlayer==GameManager.Instance.PrimaryPlayer,"start after creation");}
        void StopCoroutine(IEnumerator r){stops++;events.Add("stop");Check(r!=null && r==chestRevival && chestRevivingPlayer!=null,"stop before detaching");if(failStop)throw new InvalidOperationException("stop");}
        void RecoverCoopPitFall(PlayerController p){} void RestoreCoopStatusLayer(PlayerController p){}
        void RestoreCoopPlayer(bool heal){
            restores++;healSeen=heal;sawDetached=chestRevival==null;restoredPlayer=chestRevivingPlayer;events.Add(sawDetached?"restore:detached":"restore:attached");
            ClearChestRevival(); // same re-entrant chest cleanup as real RestoreCoopPlayer
        }
        void BeginLocalRecovery(){localRecoveries++;events.Add("local");}
        void BeginRevivalTraversalTrace(){events.Add("trace");}
        void LogBoth(string s){events.Add("logged");}
        bool Empty(){return chestRevivingPlayer==null && chestRevival==null && chestNativeRevival==null;}
        PlayerController Player()
        {
            var p=new PlayerController();
            p.OnClearInput=delegate(string key){Check(key=="revivepause" && Empty(),"input restored only after all three references cleared");events.Add("input");};
            return p;
        }
        void Begin(PlayerController pc,bool delayed){
            Instance=this;GameManager.Instance.PrimaryPlayer=pc;
            ApplyChest(new CoopLife{revival=delayed?CoopRevivalKind.Chest:CoopRevivalKind.ChestImmediate,anchor=new Vector2(3,7)});
        }
        public static int Run()
        {
            var a=new EtgMultiplayerPlugin(); var b=new EtgMultiplayerPlugin(); var p=a.Player(); var q=b.Player();
            Check(a.Empty() && b.Empty() && !a.coopChestMode && !b.coopChestMode && !ReferenceEquals(a.chestRevivalContext,b.chestRevivalContext),"isolated null/null/false defaults");
            int toggles=0;Instance=a;Chest.OnToggle=delegate(bool mode){
                Check(Instance.coopChestMode==mode && CoopChestTogglePrefix(mode) && !CoopChestTogglePrefix(!mode),"native toggle observes new owner mode");
                toggles++;
            };
            a.SetCoopChestMode(true);a.SetCoopChestMode(true);Check(toggles==1 && !b.coopChestMode,"changed mode once, no cross-instance leak");
            a.ApplyChest(new CoopLife{revival=CoopRevivalKind.Ordinary});Check(a.starts==0 && a.Empty(),"unrelated receipts ignored");
            a.Begin(p,true);var r=a.chestRevival;a.Begin(a.Player(),false);
            Check(a.starts==1 && r==a.started && r==a.chestRevival && a.chestRevivingPlayer==p,"second receipt cannot replace bound player or routine");
            Check(CookieRevivalOtherPlayer(GameManager.Instance,p)==p && CookieRevivalOtherPlayer(GameManager.Instance,q)==GameManager.Instance.other
                && a.chestRevivingPlayer==p && a.chestRevival==r,"cookie queries, never claims revival");
            var other=new MonoBehaviour();
            Check(StartChestNativeRevival(other,r)!=null && other.Started==1 && a.chestNativeRevival==null,"unrelated native owner passes through");
            Check(r.MoveNext() && r.Current is WaitForSeconds && ((WaitForSeconds)r.Current).Seconds==0.7f && a.chestNativeRevival==null,"delayed chest waits before animation");
            Check(r.MoveNext() && (string)r.Current=="native-frame" && a.nativeAnchor.x==3 && a.nativeAnchor.y==7,"anchor and native frame forwarded");
            b.Begin(q,false);var br=b.chestRevival;
            Check(q==b.chestRevivingPlayer && br!=r && !b.coopChestMode && a.chestRevivingPlayer==p,"two simultaneous owners isolated");
            Instance=a;
            Check(!r.MoveNext() && a.Empty() && a.coopChestMode && a.restores==1 && a.sawDetached && a.restoredPlayer==p && !a.healSeen && a.localRecoveries==1 && a.stops==0,"completed routine detaches before re-entrant restore");
            Check(a.events.SequenceEqual(new[]{"restore:detached","local","trace","logged","dispose:detached","input"}) && a.lastNative.disposals==1,"normal iterator ordering");
            Check(!p.IsCurrentlyCoopReviving && !p.m_handlingQueuedAnimation && !p.deadFlags && p.CurrentInputState==PlayerInputState.AllInput && p.healthHaver.IsVulnerable,"native input/animation cleanup");
            a.ClearChestRevival();a.ClearEnvironmentChestSlice();a.ClearEnvironmentChestSlice();
            Check(a.stops==0 && a.restores==1 && a.envNativeClears==1 && !a.coopChestMode && toggles==1 && b.chestRevival==br,"environment mode clear without active routine is independent and idempotent");

            Instance=b; b.SetCoopChestMode(true);q.healthHaver.IsDead=true;
            Check(br.MoveNext() && (string)br.Current=="native-frame","immediate chest must not insert delay");
            b.ClearEnvironmentChestSlice();
            Check(b.restores==1 && b.restoredPlayer==q && b.healSeen && !b.sawDetached && b.stops==1 && b.localRecoveries==0,"active environment restore uses bound player's death state");
            Check(b.events.SequenceEqual(new[]{"restore:attached","stop","dispose:attached","input","mode-clear"}) && b.Empty()
                && b.lastNative.disposals==1 && b.envNativeClears==1 && !b.coopChestMode && toggles==2,"stop/dispose precede independent floor flag clear; no global toggle");
            Check(a.Empty() && !a.coopChestMode && a.starts==1,"second owner's cleanup did not alter first");
            b.ClearChestRevival();Check(b.stops==1,"repeated explicit stop is a no-op");

            for (int i=0;i<2;i++) {
                var c=new EtgMultiplayerPlugin();var cp=c.Player();c.Begin(cp,false);c.SetCoopChestMode(true);
                Check(c.chestRevival.MoveNext(),"throw-path native animation entered");c.failStop=i==0;c.failDispose=i==1;
                string fault=null;
                try{c.ClearChestRevival();}catch(InvalidOperationException ex){fault=ex.Message;}
                Check(fault==(i==0?"stop":"dispose") && c.Empty() && c.coopChestMode && c.localRecoveries==0 && c.lastNative.disposals==i,
                    "explicit finally clears references on "+(i==0?"stop":"dispose")+" failure without touching mode");
            }
            return checks;
        }
    }
}
'@
$code = $fixture.Replace('/* actual source members */',$members)
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/warn:0'
$count = [ChestRevivalFixture2704.EtgMultiplayerPlugin]::Run()
Write-Output "PASS T3-P2-W7-03 $report runtimeChecks=$count CSharp5=in-memory"
