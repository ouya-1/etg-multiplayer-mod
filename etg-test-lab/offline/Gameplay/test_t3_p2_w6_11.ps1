#requires -Version 7.0
# #2700: private scalar ownership and the production loot counter call sites. No game assemblies.
$ErrorActionPreference = 'Stop'
$src = Join-Path ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))) 'src'
$libs = @('Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp') | ForEach-Object { Join-Path $PSHOME "$_.dll" }
foreach ($lib in $libs) { Add-Type -Path $lib }
Add-Type -ReferencedAssemblies ($libs + @('System.Runtime','System.Linq','System.Collections','System.Collections.Immutable')) -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class W611Audit
{
    const string Core = "PersonalLootTemplateCountersCore";
    static bool Target(string s) { return s == "personalLootSequence" || s == "personalLootTemplateDrops"; }

    static void Check(CompilationUnitSyntax root, bool coreFile)
    {
        foreach (var n in root.DescendantNodes())
        {
            var type = n as TypeDeclarationSyntax;
            if (type != null && type.Identifier.ValueText == Core && !coreFile)
                throw new Exception("duplicate owner");
            var field = n as FieldDeclarationSyntax;
            if (field != null && field.Declaration.Variables.Any(v => Target(v.Identifier.ValueText)))
            {
                var owner = field.Parent as ClassDeclarationSyntax;
                if (!coreFile || owner == null || owner.Identifier.ValueText != Core || field.Modifiers.ToString() != "private")
                    throw new Exception("outside storage: " + field);
            }
            var prop = n as PropertyDeclarationSyntax;
            if (prop != null && Target(prop.Identifier.ValueText) &&
                (prop.AccessorList == null || prop.AccessorList.Accessors.Count != 1 ||
                 !prop.AccessorList.Accessors[0].IsKind(SyntaxKind.GetAccessorDeclaration)))
                throw new Exception("mutable facade: " + prop.Identifier);
            var id = n as IdentifierNameSyntax;
            if (id == null || !Target(id.Identifier.ValueText)) continue;
            SyntaxNode access = id;
            var member = id.Parent as MemberAccessExpressionSyntax;
            if (member != null && member.Name == id) access = member;
            while (access.Parent is ParenthesizedExpressionSyntax) access = access.Parent;
            var parent = access.Parent;
            var arg = parent as ArgumentSyntax;
            if ((arg != null && arg.RefKindKeyword.RawKind != 0) || parent is RefExpressionSyntax || parent.IsKind(SyntaxKind.AddressOfExpression))
                throw new Exception("alias: " + parent);
            var nearest = id.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault();
            if (coreFile && nearest != null && nearest.Identifier.ValueText == Core) continue;
            var a = parent as AssignmentExpressionSyntax;
            if ((a != null && a.Left == access) || parent.IsKind(SyntaxKind.PreIncrementExpression) ||
                parent.IsKind(SyntaxKind.PostIncrementExpression) || parent.IsKind(SyntaxKind.PreDecrementExpression) ||
                parent.IsKind(SyntaxKind.PostDecrementExpression))
                throw new Exception("external write: " + parent);
        }
    }
    public static CompilationUnitSyntax Scan(string source, bool coreFile)
    {
        var options = new CSharpParseOptions(LanguageVersion.CSharp5);
        var tree = CSharpSyntaxTree.ParseText(source,options);
        var root = (CompilationUnitSyntax)tree.GetRoot();
        var errors = tree.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
        if (errors.Length != 0) throw new Exception(errors[0].ToString());
        Check(root,coreFile);
        if (root.DescendantTrivia().Any(t => t.IsKind(SyntaxKind.DisabledTextTrivia)))
            Check((CompilationUnitSyntax)CSharpSyntaxTree.ParseText(source,options.WithPreprocessorSymbols("ETGM_DIFFICULTY_OFFLINE_TEST")).GetRoot(),coreFile);
        return root;
    }
    public static TypeDeclarationSyntax Plugin(CompilationUnitSyntax root)
    {
        return root.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(t => t.Identifier.ValueText == "EtgMultiplayerPlugin");
    }
    public static MethodDeclarationSyntax Method(TypeDeclarationSyntax t, string name)
    {
        return t.Members.OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == name);
    }
    public static FieldDeclarationSyntax Field(TypeDeclarationSyntax t, string name)
    {
        return t.Members.OfType<FieldDeclarationSyntax>().Single(f => f.Declaration.Variables.Any(v => v.Identifier.ValueText == name));
    }
    public static string Token(MethodDeclarationSyntax m)
    {
        return m.Body.Statements.OfType<LocalDeclarationStatementSyntax>()
            .Single(s => s.Declaration.Variables.Any(v => v.Identifier.ValueText == "token")).ToString();
    }
    public static string MasteryTrim(MethodDeclarationSyntax m)
    {
        var ss = m.Body.Statements;
        var add = ss.OfType<ExpressionStatementSyntax>().Single(s => s.Expression.ToString() == "personalLootTemplates.Add(template)");
        var loop = ss[ss.IndexOf(add)+1] as WhileStatementSyntax;
        if (loop == null) throw new Exception("mastery trim missing");
        return add.ToString() + "\n" + loop.ToString();
    }
}
'@

$files = @(Get-ChildItem -LiteralPath $src -Recurse -File -Force -Filter '*.cs')
foreach ($f in $files) {
    if ($f.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "linked source $f" }
    $rel = [IO.Path]::GetRelativePath($src,$f.FullName).Replace('\','/')
    $text = [IO.File]::ReadAllText($f.FullName)
    $isCore = $rel -ceq 'World/EtgMultiplayerPersonalLootTemplateCountersCore.cs'
    try { $tree = [W611Audit]::Scan($text,$isCore) } catch { throw "$rel : $_" }
    if ($isCore) { $coreSource = $text }
    if ($rel -ceq 'World/EtgMultiplayerWorldLoot.cs') { $world = [W611Audit]::Plugin($tree) }
    if ($rel -ceq 'Gameplay/ItemsAndOther/Quest/EtgMultiplayerMasteryAchievements.cs') { $mastery = [W611Audit]::Plugin($tree) }
    if ($rel -ceq 'Gameplay/ItemsAndOther/Loot/EtgMultiplayerPickups.cs') {
        $stats = [W611Audit]::Method([W611Audit]::Plugin($tree),'DescribePickupCounters')
        $reads = @($stats.DescendantNodes() | Where-Object { $_.Kind() -eq 'IdentifierName' -and $_.Identifier.ValueText -ceq 'personalLootTemplateDrops' }).Count
    }
}
if (!$world -or !$mastery -or !$coreSource -or $reads -ne 1) { throw 'missing owner/input/Pickups read' }
$negative = [ordered]@{
    'p.personalLootSequence = 1;'='external write:'
    '++(this.personalLootSequence);'='external write:'
    'this.personalLootTemplateDrops += 1;'='external write:'
    'p.\u0070ersonalLootTemplateDrops--;'='external write:'
    'Receive(ref p.personalLootTemplateDrops);'='alias:'
    'Receive(out personalLootSequence);'='alias:'
}
foreach ($case in $negative.Keys) {
    try { $null = [W611Audit]::Scan("class Bad { void F(){ $case } }",$false) }
    catch { if ($_.Exception.GetBaseException().Message.StartsWith($negative[$case])) { continue }; throw }
    throw "undetected negative: $case"
}

$holder = [W611Audit]::Field($world,'personalLootCounters')
$capacity = [W611Audit]::Field($world,'PersonalLootTemplateCapacity')
if ($holder.Modifiers.ToString() -cne 'private readonly') { throw 'per-instance owner required' }
$facade = @($world.Members | Where-Object { $_.Kind() -eq 'PropertyDeclaration' -and $_.Identifier.ValueText -ceq 'personalLootTemplateDrops' })
if ($facade.Count -ne 1) { throw 'missing getter' }
$facade = $facade[0].ToString()
$remember = [W611Audit]::Method($world,'TryRememberPersonalLootTemplate')
$pending = [W611Audit]::Method($world,'HasPendingRatReward')
$clear = [W611Audit]::Method($world,'ClearWorldLootState')
$worldToken = [W611Audit]::Token([W611Audit]::Method($world,'RegisterPersonalWorldLoot'))
$pedestalToken = [W611Audit]::Token([W611Audit]::Method($world,'BossPedestalContentsPostfix'))
$masteryMethod = [W611Audit]::Method($mastery,'HandleBossMasteryCleared')
$masteryToken = [W611Audit]::Token($masteryMethod)
$trim = [W611Audit]::MasteryTrim($masteryMethod)

# Retain the actual core, holder, getter, token expressions, admission method, mastery trim and reset.
# Substitute only the game-facing data and observe List.Clear at the instant it is called.
$fixture = @"
using System;
using System.Collections.Generic;
using System.Reflection;
$coreSource
namespace EtgMultiplayer {
public sealed class W611Probe {
    $holder
    $facade
    $capacity
    $remember
    $pending
    $clear
    const int MaxPeers = 3;
    Guid ParticipantForSlot(int slot) { return Guid.Empty; }
    sealed class PersonalLootTemplate {
        public Dictionary<Guid,int> ratRewards;
        public Dictionary<Guid,float> ratRollRetryAt = new Dictionary<Guid,float>();
        public HashSet<Guid> materializedOwners = new HashSet<Guid>();
    }
    sealed class Templates : List<PersonalLootTemplate> {
        public Action BeforeClear;
        public new void Clear() { if (BeforeClear != null) BeforeClear(); base.Clear(); }
    }
    readonly Templates personalLootTemplates = new Templates();
    sealed class DigBudget { public object lastGoodRoom; public uint? pose; public int used; }
    readonly Dictionary<int, DigBudget> digBudgets = new Dictionary<int, DigBudget>();
    readonly Dictionary<int, uint> dispenserBottles = new Dictionary<int, uint>();
    readonly List<int> bossRewardRooms=new List<int>(), adoptedSecretRooms=new List<int>(), clientSecretRoomSpawns=new List<int>(),
        clientSweptSecretRooms=new List<int>(), convertedBossPedestals=new List<int>(), personalRewardRolls=new List<int>(),
        pendingRatChests=new List<int>(), previewedChests=new List<int>(), chestDrops=new List<int>(),
        pendingRoomClearDrops=new List<int>(), recentOwnerClears=new List<int>();
    object clientChestPreview;
    sealed class Tail { public float clientSecretRoomSweepTimer; }
    readonly Tail worldLootTail = new Tail();
    int currencySpawnDepth;
    int hostFloorCounter = 7;
    string World(bool bossReward) { $worldToken return token; }
    string Pedestal() { var plugin = this; $pedestalToken return token; }
    string Mastery() { $masteryToken return token; }
    void AddMastery(PersonalLootTemplate template) { $trim }
    static int assertions;
    static void Expect(bool ok, string name) { if (!ok) throw new Exception(name); assertions++; }
    int Sequence() { return (int)typeof(PersonalLootTemplateCountersCore).GetField("personalLootSequence",
        BindingFlags.NonPublic|BindingFlags.Instance).GetValue(personalLootCounters); }
    static PersonalLootTemplate Rat(bool pending) {
        var t = new PersonalLootTemplate { ratRewards = new Dictionary<Guid,int>() };
        if (pending) t.ratRollRetryAt[Guid.Empty] = 1f;
        return t;
    }
    public static int Run() {
        assertions = 0;
        var flags = BindingFlags.DeclaredOnly|BindingFlags.Instance|BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
        var typ = typeof(PersonalLootTemplateCountersCore);
        var fields = typ.GetFields(flags);
        Expect(fields.Length==2 && typ.GetField("personalLootSequence",flags).FieldType==typeof(int)
            && typ.GetField("personalLootTemplateDrops",flags).FieldType==typeof(long),"two exact scalar fields");
        foreach (var f in fields) Expect(f.IsPrivate && !f.IsStatic,"private instance field");
        foreach (var m in typ.GetMethods(flags)) Expect(!m.IsStatic && m.GetParameters().Length==0 &&
            (m.ReturnType==typeof(int) || m.ReturnType==typeof(long) || m.ReturnType==typeof(void)),"no ref or collection surface");
        var a = new W611Probe(); var b = new W611Probe();
        Expect(a.Sequence()==0 && a.personalLootTemplateDrops==0 && b.Sequence()==0 && b.personalLootTemplateDrops==0,"zero defaults");
        Expect(a.World(false)=="world:7:1" && a.Pedestal()=="pedestal:7:2" && a.Mastery()=="mastery:7:3"
            && a.World(true)=="boss:7:4" && b.Mastery()=="mastery:7:1","shared preincrement across paths, isolated across instances");
        var list=a.personalLootTemplates; var pinned=Rat(true); var ordinary=new PersonalLootTemplate();
        bool fill=a.TryRememberPersonalLootTemplate(pinned) && a.TryRememberPersonalLootTemplate(ordinary);
        while (list.Count < PersonalLootTemplateCapacity && fill) fill=a.TryRememberPersonalLootTemplate(Rat(true));
        Expect(fill && a.personalLootTemplateDrops==0 && list.Count==256,"normal admission below capacity");
        var incoming=Rat(true);
        Expect(a.TryRememberPersonalLootTemplate(incoming) && list.Count==256 && list[0]==pinned &&
            !list.Contains(ordinary) && list[255]==incoming && a.personalLootTemplateDrops==1,"evict first unpinned");
        Expect(!a.TryRememberPersonalLootTemplate(ordinary) && !list.Contains(ordinary) && a.personalLootTemplateDrops==2,"all pinned: count ordinary rejection");
        var rat=Rat(false);
        Expect(!a.TryRememberPersonalLootTemplate(rat) && !list.Contains(rat) && a.personalLootTemplateDrops==2,"all pinned: do not count rat rejection");
        var oldestKept=list[3]; list.Add(Rat(true)); list.Add(Rat(true));
        var reward=new PersonalLootTemplate(); a.AddMastery(reward);
        Expect(list.Count==256 && list[0]==oldestKept && list[255]==reward && a.personalLootTemplateDrops==5,"mastery counts each FIFO eviction");
        var emptyReward=new PersonalLootTemplate(); b.AddMastery(emptyReward);
        Expect(b.personalLootTemplateDrops==0 && b.personalLootTemplates[0]==emptyReward,"mastery under capacity; independent totals");
        bool observed=false;
        list.BeforeClear=delegate { Expect(a.Sequence()==0 && list.Count==256 && a.personalLootTemplateDrops==5,"reset sequence before clearing templates"); observed=true; };
        a.pendingRoomClearDrops.Add(1);
        a.dispenserBottles[1] = 10;
        a.digBudgets[1] = new DigBudget { lastGoodRoom = new object(), pose = 8, used = 2 };
        a.recentOwnerClears.Add(1);
        a.ClearWorldLootState();
        Expect(a.dispenserBottles.Count == 0 && !a.digBudgets[1].pose.HasValue && a.digBudgets[1].lastGoodRoom == null
            && a.digBudgets[1].used == 2, "floor cleanup resets dig pose/room without refunding the run budget");
        Expect(a.pendingRoomClearDrops.Count==0 && a.recentOwnerClears.Count==0,"clear rewards cannot carry into the next floor");
        Expect(observed && list.Count==0 && a.personalLootTemplateDrops==5 && a.World(false)=="world:7:1","reset restarts numbering only");
        Expect(b.Pedestal()=="pedestal:7:2" && b.personalLootTemplates.Count==1 && b.personalLootTemplateDrops==0,"other world unaffected by reset");
        return assertions;
    }
}}
"@
Add-Type -TypeDefinition $fixture -CompilerOptions '/langversion:5','/nowarn:0414'
$count = [EtgMultiplayer.W611Probe]::Run()
"PASS #2700 src=$($files.Count) externalWrites=0 refOut=0 mutableEscapes=0 PickupsReads=$reads negatives=$($negative.Count) CSharp5Checks=$count"
