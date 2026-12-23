#requires -Version 7.0
# #2779: parse all product sources; compile and run the real cache, key, menu transition and reset in memory.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$refs = @((Get-ChildItem (Join-Path $PSHOME ref) -File -Filter '*.dll').FullName)
$refs += [Microsoft.CodeAnalysis.SyntaxNode].Assembly.Location
$refs += [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree].Assembly.Location
Add-Type -ReferencedAssemblies $refs -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
public static class Settlement2779Audit
{
    const string Raw = "settlementView", Owner = "SettlementViewCacheCore";
    static readonly CSharpParseOptions C5 = new CSharpParseOptions(LanguageVersion.CSharp5);
    static void Need(bool ok, string why) { if (!ok) throw new InvalidOperationException(why); }
    static string Flat(SyntaxNode n) { return string.Concat(n.DescendantTokens().Select(t => t.Text)); }
    static T Named<T>(SyntaxNode n, string name) where T : TypeDeclarationSyntax
    { return n.DescendantNodes().OfType<T>().Single(t => t.Identifier.ValueText == name); }
    static MethodDeclarationSyntax Method(SyntaxNode n, string name)
    { return n.DescendantNodes().OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == name); }
    static FieldDeclarationSyntax Field(SyntaxNode n, string name)
    { return n.DescendantNodes().OfType<FieldDeclarationSyntax>().Single(f => f.Declaration.Variables.Any(v => v.Identifier.ValueText == name)); }

    static void Audit(SyntaxNode root, ClassDeclarationSyntax allowed, string file)
    {
        foreach (SyntaxToken token in root.DescendantTokens().Where(t => t.ValueText == Raw))
        {
            var parents = token.Parent.AncestorsAndSelf();
            Need(allowed != null && parents.OfType<TypeDeclarationSyntax>().First() == allowed,
                "external raw access: " + file + ":" + (token.GetLocation().GetLineSpan().StartLinePosition.Line + 1));
            Need(!parents.Any(n => n is RefExpressionSyntax || n is MakeRefExpressionSyntax ||
                n.IsKind(SyntaxKind.AddressOfExpression) || (n is ArgumentSyntax && ((ArgumentSyntax)n).RefKindKeyword.RawKind != 0)),
                "field alias: " + file);
        }
        foreach (var trivia in root.DescendantTrivia().Where(t => t.IsKind(SyntaxKind.DisabledTextTrivia)))
            Need(!SyntaxFactory.ParseTokens(trivia.ToString()).Any(t => t.ValueText == Raw), "inactive raw access: " + file);
    }

    public static string Project(string src)
    {
        var s = new StringBuilder();
        s.AppendLine("using System; using System.Globalization; using System.Collections.Generic; using EtgMultiplayer; public partial class EtgMultiplayerPlugin {");
        string keyNamespace = null, rowNamespace = null;
        int files = 0, negatives = 0, inputs = 0, keyOwners = 0;
        foreach (string path in Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories))
        {
            files++;
            string rel = Path.GetRelativePath(src, path).Replace('\\','/');
            var root = CSharpSyntaxTree.ParseText(File.ReadAllText(path), C5, path).GetRoot();
            keyOwners += root.DescendantNodes().OfType<VariableDeclaratorSyntax>().Count(v => v.Identifier.ValueText == "settlementViewKeys");
            ClassDeclarationSyntax core = null;
            if (rel == "Gameplay/Combat/EtgMultiplayerDeathSummaryRegistry.cs")
            {
                inputs++;
                core = Named<ClassDeclarationSyntax>(root,Owner);
                Need(Flat(Field(core,Raw)) == "privateSettlementViewModel"+Raw+";" &&
                    core.Modifiers.Any(SyntaxKind.PrivateKeyword) && core.Modifiers.Any(SyntaxKind.SealedKeyword), "private instance owner");
                var cache = Field(root,"settlementViewCache");
                Need(Flat(cache) == "privatereadonly"+Owner+"settlementViewCache=new"+Owner+"();", "per-plugin cache");
                Need(core.Members.All(m => m == Field(core,Raw) || (m is MethodDeclarationSyntax &&
                    ((MethodDeclarationSyntax)m).ReturnType.ToString() == "void" && !((MethodDeclarationSyntax)m).Modifiers.Any(SyntaxKind.StaticKeyword) &&
                    ((MethodDeclarationSyntax)m).ParameterList.Parameters.All(p => p.Modifiers.Count == 0 &&
                        (p.Type.ToString() == "int" || p.Type.ToString() == "EtgMultiplayerPlugin")))), "no model/collection getter, out/ref or callback surface");
                foreach (string type in new[]{"SettlementViewRow", "SettlementViewRoom", "SettlementViewModel", Owner})
                    s.AppendLine(Named<ClassDeclarationSyntax>(root,type).ToString());
                s.AppendLine(cache.ToString());
                var keyOwner = Field(root,"settlementViewKeys");
                Need(Flat(keyOwner) == "privatereadonlySettlementViewKeyCachesettlementViewKeys=newSettlementViewKeyCache();", "one private instance key owner");
                s.AppendLine(keyOwner.ToString());
                s.AppendLine(Method(root,"SettlementViewInputs").ToString());
                foreach (string name in new[]{"ResetSettlement","SettlementEnsureView","SettlementSelectSlot","PrepareSettlementItemIcons"})
                    s.AppendLine(Method(root,name).ToString());
                var draw = Flat(Method(root,"DrawSettlement"));
                Need(draw.Contains("SettlementEnsureView();settlementViewCache.DrawDifficulty(this);") &&
                    draw.Contains("SettlementEnsureView();scoreboardState.settlementViewModelDraws++;settlementViewCache.DrawTeam(this);"),
                    "both draw paths reuse the cached view");
            }
            else if (rel == "Gameplay/ItemsAndOther/UI/EtgMultiplayerMenu.cs")
            {
                inputs++;
                s.AppendLine(Field(root,"lastUiLanguageEn").ToString());
                s.AppendLine(Field(root,"uiLanguageInitialized").ToString());
                s.AppendLine(Method(root,"SyncUiLanguageState").ToString());
            }
            else if (rel == "Gameplay/ItemsAndOther/UI/EtgMultiplayerKeyConflictNotice.cs")
            {
                inputs++;
                s.AppendLine(Named<ClassDeclarationSyntax>(root,"KeyConflictRescanClockCore").ToString());
                s.AppendLine(Field(root,"keyConflictRescanClock").ToString());
            }
            else if (rel == "Gameplay/ItemsAndOther/Coop/EtgMultiplayerTeamSettlement.cs")
            {
                inputs++;
                var renderer = Named<ClassDeclarationSyntax>(root,"TeamSettlementRenderer");
                var rowContract = Named<InterfaceDeclarationSyntax>(renderer,"IRow");
                s.AppendLine();
                rowNamespace = "namespace EtgMultiplayer { internal sealed class TeamSettlementRenderer { " + rowContract + " } }";
            }
            else if (rel == "Session/EtgMultiplayerSettlementViewKey.cs")
            {
                inputs++;
                var helper = Named<ClassDeclarationSyntax>(root,"SettlementViewKeyCache");
                var ns = helper.Parent as NamespaceDeclarationSyntax;
                Need(ns != null && ns.Name.ToString() == "EtgMultiplayer" && ns.Members.Count == 1 &&
                    helper.Modifiers.ToString() == "internal sealed" && Named<StructDeclarationSyntax>(helper,"Key").Parent == helper &&
                    !root.DescendantTokens().Any(t => t.ValueText == "EtgMultiplayerPlugin"), "standalone key helper, not a plugin partial");
                keyNamespace = ns.ToString();
            }
            Audit(root,core,rel);
        }
        Need(inputs == 5 && keyOwners == 1 && keyNamespace != null && rowNamespace != null,"missing product sources or duplicate key owner");
        foreach (string bad in new[]{"p."+Raw+" = null;", "M(ref p."+Raw+");", "M(out p."+Raw+");", "p."+Raw+".rows.Clear();"})
        {
            var r = CSharpSyntaxTree.ParseText("class Bad { void F() {"+bad+"} }",C5).GetRoot();
            try { Audit(r,null,"negative"); }
            catch (InvalidOperationException ex) { if (!ex.Message.StartsWith("external raw access:")) throw; negatives++; continue; }
            throw new InvalidOperationException("missed: "+bad);
        }
        Console.WriteLine("Roslyn: {0} src files; 1 private instance field; external raw reads/writes=0/0, ref/out=0, mutable collection returns=0; negatives={1}/{1}",files,negatives);
        return s.AppendLine("}").AppendLine(keyNamespace).AppendLine(rowNamespace).ToString();
    }
}
'@
$projection = [Settlement2779Audit]::Project([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../src')))
$fixture = @'
public partial class EtgMultiplayerPlugin
{
    // Neighbouring services are probes; the cache, key equality, view types, ResetSettlement and
    // SyncUiLanguageState above are projected unchanged from the product.
    static int checks;
    static void Check(bool ok, string what) { if (!ok) throw new InvalidOperationException(what); ++checks; }
    static EtgMultiplayerPlugin Instance; static bool chinese;
    static bool UiLanguageIsChinese() { return chinese; }
    float ScanAt() {
        return (float)typeof(KeyConflictRescanClockCore).GetField("keyConflictScanAt",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(keyConflictRescanClock);
    }
    double worldUnknownDamage;
    uint settlementChecksum;
    bool settlementFinalized;
    long roomLedgerEvents, bossesKilled, statsCardRefreshUpdates;
    readonly List<int> participantHistory = new List<int>();
    readonly string[] names = new string[4];
    int width;
    int SettlementWidthBucket() { return width; }
    string DisplayName(int slot) { return names[slot]; }
    // Change the input at its source, not the captured key. This catches dropped
    // or swapped fields in both the private adapter and the typed comparison.
    object ChangeInput(string name) {
        switch (name) {
            case "finalized": return settlementFinalized = true;
            case "descending": return settlementSortDescending = true;
            case "revision": return settlementRevision = 9;
            case "checksum": return settlementChecksum = 21;
            case "tab": return settlementTab = 3;
            case "sort": return settlementSort = 2;
            case "selectedSlot": return settlementSelectedSlot = 1;
            case "widthBucket": return width = 1;
            case "participants": participantHistory.Add(42); return participantHistory.Count;
            case "integrity": return settlementIntegrity = 4;
            case "backlog": return settlementIncompleteBacklog = 19;
            case "roomEvents": return roomLedgerEvents = 27;
            case "bosses": bossesKilled = 18; settlementBossesKilled = 23; return settlementFinalized ? 23L : 18L;
            case "cardUpdates": return statsCardRefreshUpdates = 41;
            case "damageF1": worldUnknownDamage = 9.125; return "9.1";
            case "name0": return names[0] = "seat-0";
            case "name1": return names[1] = "seat-1";
            case "name2": return names[2] = "seat-2";
            case "name3": return names[3] = "seat-3";
            default: throw new InvalidOperationException("untested key input " + name);
        }
    }
    static void CheckCapture() {
        var a = new EtgMultiplayerPlugin(); var b = new EtgMultiplayerPlugin();
        Check(a.settlementViewKeys != b.settlementViewKeys, "separate key caches");
        a.worldUnknownDamage = 12.61; a.bossesKilled = 12; a.settlementBossesKilled = 57;
        var k = a.SettlementViewInputs();
        Check(k.damageF1 == "12.6" && k.bosses == 12 && b.SettlementViewInputs().damageF1 == "0.0", "F1 and live bosses");
        a.worldUnknownDamage = 12.62;
        var next = a.SettlementViewInputs();
        Check(k.Equals(next) && Object.ReferenceEquals(next.damageF1, a.SettlementViewInputs().damageF1), "F1 equality and unchanged-bit cache hit");
        a.settlementFinalized = true;
        k = a.SettlementViewInputs();
        Check(k.bosses == 57 && !k.Equals(next), "frozen boss count");
        for (int i=0;i<2048;i++) if (!k.Equals(a.SettlementViewInputs())) throw new Exception("warmup");
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i=0;i<8192;i++) if (!k.Equals(a.SettlementViewInputs())) throw new Exception("unstable");
        long bytes = GC.GetAllocatedBytesForCurrentThread()-start;
        Check(bytes == 0,"8192 stable captures allocated "+bytes+" bytes");
    }
    bool fail, empty, resetting;
    int attempts;
    readonly System.Text.StringBuilder trace = new System.Text.StringBuilder();
    readonly List<int> iconIds = new List<int>();
    SettlementViewModel lastDraw;
    SettlementViewModel Peek() {
        return (SettlementViewModel)typeof(SettlementViewCacheCore).GetField("settlementView",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(settlementViewCache);
    }
    SettlementViewModel SettlementBuildView(SettlementViewKeyCache.Key key)
    {
        ++attempts;
        var v = new SettlementViewModel(); v.inputs = key;
        if (fail) throw new ApplicationException("build interrupted");
        if (!empty) {
            var a = new SettlementViewRow{slot=2}; a.items.Add(7); a.items.Add(11);
            var b = new SettlementViewRow{slot=0}; b.items.Add(7);
            v.rows.Add(a); v.rows.Add(b);
        }
        return v;
    }
    void PrepareSettlementItemIcon(int id) { iconIds.Add(id); }
    void DrawDeathSummaryDifficulty(SettlementViewModel view) { lastDraw = view; }
    void DrawTeamSettlement(SettlementViewModel view) { lastDraw = view; }
    sealed class ClearProbe { public Action Hit; public void Clear() {Hit();} }
    sealed class Display {
        public void ResetDisplayFlags() {} public void ReleaseNativePage() {} public void ForgetFinalPacket() {}
    }
    sealed class Score {
        public bool settlementDeathRecorded; public uint closingStatsRevision;
        public float settlementDrainStarted, closingStableSince, settlementSendTimer, finalReadySendTimer;
        public long settlementViewModelBuilds;
        public ClearProbe settlementPortraits = new ClearProbe(), settlementAcknowledged = new ClearProbe();
        public Action LastData; public float runStartUnscaled { set { LastData(); } }
    }
    readonly Score scoreboardState = new Score();
    readonly Display settlementDisplay = new Display();
    readonly ClearProbe settlementStats = new ClearProbe(), settlementIdentities = new ClearProbe(), finalReadyVitals = new ClearProbe();
    byte settlementReason, settlementConnectedMask, FrozenDifficultyPresetId, FrozenDifficultyModesMask;
    byte settlementIntegrity, settlementMissingSlots, settlementUnconfirmedSlots;
    uint settlementRevision, settlementFreezeTick, settlementMembershipRevision;
    long settlementCommitCut, settlementIncompleteBacklog, settlementBossesKilled;
    float settlementDurationSeconds;
    Guid settlementId, settlementBranch;
    void ResetTerminalCoordination() {} void ClearSettlementIconCache() {}
    int tab, sort, selected = -1; bool descending;
    int settlementTab { get{return tab;} set {Ui("T"); tab=value;} }
    int settlementSort { get{return sort;} set {Ui("O"); sort=value;} }
    bool settlementSortDescending { get{return descending;} set {Ui("D"); descending=value;} }
    int settlementSelectedSlot { get{return selected;} set {Ui("S"); selected=value;} }
    void Ui(string mark) {
        if (!resetting) return;
        Check(Peek()==null,"UI updated before invalidation: "+mark);
        trace.Append(mark);
    }
    void Data(string mark) {
        Check(resetting && Peek()!=null && tab==2 && sort==3 && descending && selected==2, "data cleared too late: "+mark);
        trace.Append(mark);
    }
    void ResetAndObserve() {
        tab=2; sort=3; descending=true; selected=2;
        scoreboardState.settlementPortraits.Hit=delegate{Data("P");};
        settlementStats.Hit=delegate{Data("A");}; settlementIdentities.Hit=delegate{Data("I");};
        finalReadyVitals.Hit=delegate{Data("V");}; scoreboardState.settlementAcknowledged.Hit=delegate{Data("K");};
        scoreboardState.LastData=delegate{Data("L");};
        resetting=true; ResetSettlement(); resetting=false;
        Check(trace.ToString()=="PAIVKLTODS" && Peek()==null && tab==0 && sort==0 && !descending && selected==-1,
            "reset chronology/data -> invalidate -> tab, sort, direction, slot");
    }
    public static string Run2779()
    {
        CheckCapture();
        var a = new EtgMultiplayerPlugin(); var b = new EtgMultiplayerPlugin();
        Check(a.Peek()==null && b.Peek()==null && a.settlementViewCache!=b.settlementViewCache, "initial null, instance isolation");
        a.PrepareSettlementItemIcons(); Check(a.iconIds.Count==0, "null icon traversal");
        a.SettlementEnsureView(); var first = a.Peek();
        Check(first!=null && a.scoreboardState.settlementViewModelBuilds==1 && a.attempts==1 && b.Peek()==null,"first publish/count");
        a.SettlementEnsureView();
        Check(a.Peek()==first && a.attempts==1 && a.scoreboardState.settlementViewModelBuilds==1,"same key reuses reference");
        b.SettlementEnsureView(); Check(b.Peek()!=first && b.scoreboardState.settlementViewModelBuilds==1,"independent equal-key build");
        a.PrepareSettlementItemIcons(); Check(string.Join(",",a.iconIds)=="7,11,7","row-major icon ids");
        a.SettlementSelectSlot(1); Check(a.selected==0 && a.Peek()==first && a.attempts==1,"forward selection");
        a.SettlementSelectSlot(-1); Check(a.selected==2 && a.Peek()!=first && a.Peek().inputs.selectedSlot==0 &&
            a.attempts==2 && a.scoreboardState.settlementViewModelBuilds==2,"backward selection publishes the changed input once");
        first=a.Peek();
        a.settlementViewCache.DrawDifficulty(a); Check(a.lastDraw==first,"native uses cached object");
        a.lastDraw=null; a.settlementViewCache.DrawTeam(a); Check(a.lastDraw==first,"team uses same cached object");
        a.settlementRevision=1; a.fail=true;
        try { a.SettlementEnsureView(); throw new InvalidOperationException("expected builder failure"); }
        catch(ApplicationException ex) { Check(ex.Message=="build interrupted","exception propagated"); }
        Check(a.Peek()==first && a.attempts==3 && a.scoreboardState.settlementViewModelBuilds==2,"failed build never publishes/counts");
        a.fail=false; a.SettlementEnsureView();
        Check(a.Peek()!=first && a.Peek().inputs.revision==1 && a.attempts==4 && a.scoreboardState.settlementViewModelBuilds==3,"retry succeeds once");
        foreach(var f in typeof(SettlementViewKeyCache.Key).GetFields()) {
            object expected = a.ChangeInput(f.Name);
            Check(object.Equals(f.GetValue(a.SettlementViewInputs()),expected),"key source: "+f.Name);
            var prior=a.Peek(); long n=a.scoreboardState.settlementViewModelBuilds; int tries=a.attempts;
            a.SettlementEnsureView(); var current=a.Peek(); a.SettlementEnsureView();
            Check(prior!=current && current==a.Peek() && a.attempts==tries+1 && a.scoreboardState.settlementViewModelBuilds==n+1,"key field: "+f.Name);
        }
        var beforeLang=a.Peek(); a.keyConflictRescanClock.ScanCompleted(9f); Instance=a; chinese=false; SyncUiLanguageState(); SyncUiLanguageState();
        Check(a.Peek()==beforeLang && a.ScanAt()==10f,"language initialization and repeats do not invalidate");
        long builds=a.scoreboardState.settlementViewModelBuilds; var other=b.Peek();
        chinese=true; SyncUiLanguageState(); Check(a.Peek()==null && a.ScanAt()==0f && b.Peek()==other &&
            a.scoreboardState.settlementViewModelBuilds==builds,"actual language change invalidates only current instance, no eager rebuild");
        a.SettlementEnsureView(); var localized=a.Peek(); a.keyConflictRescanClock.ScanCompleted(7f); SyncUiLanguageState();
        Check(a.Peek()==localized && a.ScanAt()==8 && a.scoreboardState.settlementViewModelBuilds==builds+1,"unchanged language after rebuild");
        chinese=false; SyncUiLanguageState(); Check(a.Peek()==null,"opposite change also invalidates");
        a.SettlementEnsureView(); builds=a.scoreboardState.settlementViewModelBuilds; a.ResetAndObserve();
        Check(a.scoreboardState.settlementViewModelBuilds==builds && b.Peek()==other,"reset is local and not a build");
        a.empty=true; a.SettlementEnsureView(); a.SettlementSelectSlot(1);
        Check(a.Peek().rows.Count==0 && a.selected==-1 && a.scoreboardState.settlementViewModelBuilds==builds+1,"reset forces rebuild; empty selection is unchanged");
        return "PASS T3-P2-W13-07: "+checks+" runtime checks; real C#5 cache/key/input/reset/menu; 8192 stable captures=0B; Unity/game/network NOT RUN";
    }
}
'@
Add-Type -TypeDefinition ($projection + $fixture) -CompilerOptions '/langversion:5','/nowarn:0649,0169,0414'
[EtgMultiplayerPlugin]::Run2779()
