#requires -Version 7.0
# T3-P2-W3-11 / #2664. In-memory Roslyn audit and C# 5 projection, no game assemblies.
$ErrorActionPreference = 'Stop'
$src = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../src'))
$refs = @([Microsoft.CodeAnalysis.SyntaxTree].Assembly.Location, [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree].Assembly.Location)
$refs += @(Get-ChildItem (Join-Path $PSHOME 'ref') -Filter '*.dll' | ForEach-Object FullName)
Add-Type -ReferencedAssemblies $refs -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class HeroAudit2664
{
    const string Core = "HeroSacrificeFlowCore";
    static readonly HashSet<string> Names = new HashSet<string> {
        "heroSacrificePlayer", "heroSacrificeRoutine", "lastDownSlot", "localHeroEligible", "localHeroFinished"
    };
    static SyntaxNode Parse(string source)
    {
        return CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.CSharp5)).GetRoot();
    }
    static string Tokens(SyntaxNode node)
    {
        return String.Concat(node.DescendantTokens().Select(t => t.Text));
    }
    static MethodDeclarationSyntax Method(SyntaxNode node, string name)
    {
        return node.DescendantNodes().OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == name);
    }
    static bool Target(ExpressionSyntax e)
    {
        while (e is ParenthesizedExpressionSyntax) e = ((ParenthesizedExpressionSyntax)e).Expression;
        var member = e as MemberAccessExpressionSyntax;
        var name = (member == null ? e : member.Name) as IdentifierNameSyntax;
        return name != null && Names.Contains(name.Identifier.ValueText);
    }
    static bool Violates(SyntaxNode root, ClassDeclarationSyntax owner)
    {
        foreach (var n in root.DescendantNodes())
        {
            var arg = n as ArgumentSyntax;
            if (arg != null && arg.RefKindKeyword.RawKind != 0 && Target(arg.Expression)) return true;
            var a = n as AssignmentExpressionSyntax;
            var post = n as PostfixUnaryExpressionSyntax;
            var pre = n as PrefixUnaryExpressionSyntax;
            bool write = (a != null && Target(a.Left)) || (post != null && Target(post.Operand))
                || (pre != null && (pre.IsKind(SyntaxKind.PreIncrementExpression)
                    || pre.IsKind(SyntaxKind.PreDecrementExpression)) && Target(pre.Operand));
            var f = n as FieldDeclarationSyntax;
            if (f != null && f.Declaration.Variables.Any(v => Names.Contains(v.Identifier.ValueText))) write = true;
            if (write && (owner == null || n.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault() != owner))
                return true;
        }
        return false;
    }
    public static string Members, StartBlock, GunSoul, Vitals;
    public static string Audit(string src)
    {
        var files = Directory.GetFiles(src, "*.cs", SearchOption.AllDirectories);
        int owners = 0, controls = 0;
        bool npcRead = false;
        foreach (var file in files)
        {
            var root = Parse(File.ReadAllText(file));
            var owner = root.DescendantNodes().OfType<ClassDeclarationSyntax>().SingleOrDefault(c => c.Identifier.ValueText == Core);
            if (Violates(root, owner)) throw new Exception("External field/write or ref/out: " + file);
            if (owner != null)
            {
                owners++;
                var fields = owner.Members.OfType<FieldDeclarationSyntax>().ToArray();
                if (!owner.Modifiers.Any(SyntaxKind.PrivateKeyword) || !owner.Modifiers.Any(SyntaxKind.SealedKeyword)
                    || fields.Length != 5 || fields.Any(f => !f.Modifiers.Any(SyntaxKind.PrivateKeyword)
                    || f.Modifiers.Any(SyntaxKind.StaticKeyword))
                    || !Names.SetEquals(fields.SelectMany(f => f.Declaration.Variables.Select(v => v.Identifier.ValueText))))
                    throw new Exception("Expected five private instance fields");
                var plugin = ((ClassDeclarationSyntax)owner.Parent).Members;
                var hold = plugin.OfType<FieldDeclarationSyntax>().Single(f => f.Declaration.Type.ToString() == Core);
                var props = plugin.OfType<PropertyDeclarationSyntax>().Where(p => Names.Contains(p.Identifier.ValueText)).ToArray();
                if (Tokens(hold) != "privatereadonlyHeroSacrificeFlowCoreheroSacrificeFlow=newHeroSacrificeFlowCore();"
                    || props.Length != 5 || props.Concat(owner.Members.OfType<PropertyDeclarationSyntax>()).Any(p =>
                        p.AccessorList.Accessors.Count != 1 || !p.AccessorList.Accessors.Single().IsKind(SyntaxKind.GetAccessorDeclaration)))
                    throw new Exception("Expected one readonly instance and getters only");
                var queries = owner.Members.OfType<PropertyDeclarationSyntax>().ToArray();
                if (queries.Length != 5 || queries.Any(q => !new[] { "PlayerController", "IEnumerator", "bool", "int" }.Contains(q.Type.ToString()))
                    || owner.Members.OfType<MethodDeclarationSyntax>().Any(m => m.ReturnType.ToString() != "void"))
                    throw new Exception("Unexpected core return surface");
                var native = Method(root, "RunHeroSacrifice");
                var cleanup = native.DescendantNodes().OfType<FinallyClauseSyntax>().Single();
                if (!Tokens(native).Contains("heroSacrificeFlow.DetachForRestore();RestoreCoopPlayer(false);heroSacrificeFlow.CompleteRestore();")
                    || !Tokens(cleanup).Contains("heroSacrificeFlow.ClearReferences();"))
                    throw new Exception("Restore boundary or iterator cleanup");
                if (Tokens(Method(owner, "ClearReferences").Body) != "{heroSacrificePlayer=null;heroSacrificeRoutine=null;}"
                    || Tokens(Method(owner, "ResetAfterPause").Body) != "{localHeroEligible=localHeroFinished=false;lastDownSlot=-1;}")
                    throw new Exception("Reset assignment order");
                Members = owner.ToString() + "\n" + hold + "\n" + String.Join("\n", props.Select(p => p.ToString()))
                    + "\n" + Method(root, "ClearHeroSacrifice");
            }
            switch (Path.GetFileName(file))
            {
                case "EtgMultiplayerLifecycle.cs":
                    StartBlock = Method(root, "ApplyLocalCoopRevival").DescendantNodes().OfType<IfStatementSyntax>()
                        .Single(s => Tokens(s.Condition) == "life.downed&&heroSacrificeRoutine==null").ToString();
                    break;
                case "EtgMultiplayerGunSoulWorldRecovery.cs":
                    GunSoul = Method(root, "TickGunSoulOnlineRecovery").DescendantNodes().OfType<ExpressionStatementSyntax>()
                        .Single(s => Tokens(s).StartsWith("heroSacrificeFlow.")).ToString();
                    break;
                case "EtgMultiplayerVitals.cs":
                    Vitals = String.Join("\n", root.DescendantNodes().OfType<IfStatementSyntax>()
                        .Where(s => s.Condition.ToString().Contains("localHero")).Select(s => s.ToString()));
                    break;
                case "EtgMultiplayerNpcConversationLocks.cs":
                    npcRead = Tokens(root).Contains("||heroSacrificePlayer!=null");
                    break;
            }
        }
        if (owners != 1 || !npcRead || StartBlock == null || GunSoul == null || String.IsNullOrEmpty(Vitals))
            throw new Exception("Missing projection");
        foreach (var text in new[] { "heroSacrificePlayer = null;", "x.localHeroFinished |= true;",
            "++this.lastDownSlot;", "x.lastDownSlot--;", "M(ref localHeroEligible);", "M(out x.heroSacrificeRoutine);" })
        {
            var bad = Parse("class Other { void T() {" + text + "} }");
            if (bad.ContainsDiagnostics || !Violates(bad, null)) throw new Exception("Missed: " + text);
            controls++;
        }
        return "src=" + files.Length + " private=5 owner=1 externalWrites=0 ref/out=0 collectionEscapes=0 negatives=" + controls;
    }
}
'@
$audit = [HeroAudit2664]::Audit($src)
Add-Type -CompilerOptions '/langversion:5' -TypeDefinition @"
using System;
using System.Collections;
using System.Collections.Generic;

public class EtgMultiplayerPlugin
{
    $([HeroAudit2664]::Members)

    class PlayerController {}
    enum CoopRevivalKind { Ordinary, HeroSacrifice, Other }
    class CoopLife { internal bool downed = true; internal CoopRevivalKind revival; }
    readonly Dictionary<int, CoopLife> coopLives = new Dictionary<int, CoopLife>();
    class GameManager
    {
        internal static readonly GameManager Instance = new GameManager();
        internal readonly PlayerController PrimaryPlayer = new PlayerController();
    }
    class Routine : IEnumerator, IDisposable
    {
        internal bool stopped, disposed, fail;
        public object Current { get { return null; } }
        public bool MoveNext() { return false; }
        public void Reset() {}
        public void Dispose()
        {
            Check(stopped, "stop before disposal");
            disposed = true;
            if (fail) throw new InvalidOperationException();
        }
    }
    static int checks;
    static void Check(bool ok, string why) { checks++; if (!ok) throw new Exception(why); }
    int starts, pauses;
    IEnumerator RunHeroSacrifice(PlayerController player)
    {
        Check(player != null && player == heroSacrificePlayer && heroSacrificeRoutine == null, "player before factory");
        return new Routine();
    }
    void StartCoroutine(IEnumerator r)
    {
        Check(r != null && r == heroSacrificeRoutine, "routine before start");
        starts++;
    }
    void StopCoroutine(IEnumerator r)
    {
        Check(r == heroSacrificeRoutine && heroSacrificePlayer != null, "stop before cleanup");
        ((Routine)r).stopped = true;
    }
    void Start(CoopLife life) { $([HeroAudit2664]::StartBlock) }
    void GunSoul() { $([HeroAudit2664]::GunSoul) }
    int Flags(byte flags) { $([HeroAudit2664]::Vitals) return flags; }
    void ApplyHeroSacrificePause()
    {
        pauses++;
        Check(heroSacrificeRoutine == null && heroSacrificePlayer == null, "references released before pause");
        Check(coopLives[0].revival == CoopRevivalKind.Ordinary && coopLives[1].revival == CoopRevivalKind.Other,
            "only hero life cleared");
        Check(localHeroEligible && localHeroFinished && lastDownSlot == 3, "flags and slot retained through pause");
    }
    void Defaults()
    {
        Check(heroSacrificePlayer == null && heroSacrificeRoutine == null && lastDownSlot == -1
            && !localHeroEligible && !localHeroFinished, "defaults/reset");
    }
    void Exercise(bool fail)
    {
        Defaults();
        var other = new EtgMultiplayerPlugin();
        var c = heroSacrificeFlow;
        c.RecordDown(1); c.RecordDown(3);
        c.QualifyCompanion(); c.MarkFinished();
        c.BeginEligibilityCheck();
        Check(!localHeroEligible && !localHeroFinished && lastDownSlot == 3, "rescan");
        c.QualifyCompanion(); c.MarkFinished();
        coopLives[0] = new CoopLife { revival = CoopRevivalKind.HeroSacrifice };
        coopLives[1] = new CoopLife { revival = CoopRevivalKind.Other };
        Start(coopLives[0]); Start(coopLives[0]);
        Routine r = (Routine)heroSacrificeRoutine;
        var player = heroSacrificePlayer;
        Check(starts == 1 && Flags(1) == 25 && Flags(0) == 0, "start once and down-only flags");
        other.Defaults();
        GunSoul();
        Check(!localHeroEligible && localHeroFinished && Flags(1) == 17 && lastDownSlot == 3
            && heroSacrificePlayer == player && heroSacrificeRoutine == r, "gun soul revokes only eligibility");
        c.QualifyCompanion();
        r.fail = fail;
        bool threw = false;
        try { ClearHeroSacrifice(); } catch (InvalidOperationException) { threw = true; }
        Check(threw == fail && r.disposed && pauses == 1, "finally on dispose failure");
        Defaults();
        other.Defaults();
    }
    public static int Run()
    {
        new EtgMultiplayerPlugin().Exercise(false);
        new EtgMultiplayerPlugin().Exercise(true);
        var h = new EtgMultiplayerPlugin();
        var c = h.heroSacrificeFlow;
        h.Start(new CoopLife()); c.MarkFinished(); c.DetachForRestore();
        Check(h.heroSacrificeRoutine == null && h.heroSacrificePlayer != null && h.localHeroFinished, "pre-restore");
        c.CompleteRestore();
        Check(!h.localHeroFinished && h.heroSacrificePlayer != null, "post-restore");
        c.ClearReferences();
        h.Defaults();
        return checks;
    }
}
"@
$checks = [EtgMultiplayerPlugin]::Run()
Write-Host "PASS #2664 HeroSacrificeFlowCore C#5 $audit checks=$checks isolation/bind/reset/finally/GunSoul/Vitals/NPC"
