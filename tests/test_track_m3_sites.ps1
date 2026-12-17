#requires -Version 7.0
# Death-summary registry migration: frozen variables, boundary checks and actual lifecycle projection.
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
. (Join-Path $root 'tools/test_input_index.ps1')
$base='f505da0861d0af20e9aeeed68338c4055c9d6a3a'
$stem='src/Gameplay/Combat/EtgMultiplayerDeathSummary'
$item='src/Gameplay/ItemsAndOther/EtgMultiplayer'
$paths=@("$stem.cs",($stem+'Registry.cs'),($item+'Scoreboard.cs'),($item+'ResultExit.cs'))
$coreName='EtgMultiplayerDeathSummaryPagesCore'
$legacy='deathSummaryPage','deathSummaryLeftPage','deathSummaryRightPage','deathSummaryBound','deathSummaryScanCount','deathSummaryKnownPages','deathSummaryDiscoverySeeded'
$index=New-TestInputIndex -SourceDirectory (Join-Path $root 'src')
$byLeaf = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($sourcePath in $index.Sources.Keys) { $byLeaf.Add([IO.Path]::GetFileName($sourcePath), $sourcePath) }
$corePath=$byLeaf.get_Item("$coreName.cs")
$currentPaths = foreach ($key in $paths) { $byLeaf.get_Item([IO.Path]::GetFileName($key)) }
$holder=Get-TestMember -Index $index -Id 'F:EtgMultiplayer.EtgMultiplayerPlugin.deathSummaryPages'
if ($holder.Path -ne $currentPaths[1] -or
    ($holder.Source -replace '\s+',' ') -cne "private readonly $coreName deathSummaryPages = new $coreName();") { throw 'Registry owner' }
function ReadType($s,$name) {
    $tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($s,$index.Compilation.SyntaxTrees[0].Options)
    $classes=@($tree.GetRoot().Members.Members | Where-Object {$_.Identifier.ValueText -ceq $name})
    if ($classes.Count -ne 1) { throw "Expected one $name" }
    $classes[0]
}
function FieldMap($type) {
    $map=[Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
    foreach ($m in $type.Members) {
        if ($m -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -or $m.Modifiers.ToString() -match '\b(static|const)\b') { continue }
        foreach ($v in $m.Declaration.Variables) {
            $map.Add($v.Identifier.ValueText,($m.ToString() -replace '\s+',' '))
        }
    }
    return $map
}
$core=[IO.File]::ReadAllText($corePath)
$type=ReadType $core $coreName
$fields=FieldMap $type
if ($type.Modifiers.ToString() -cne 'internal sealed' -or $fields.Count -ne 7) {throw 'Core layout'}
foreach ($m in $type.Members) {
    if ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
        if ($m.Modifiers.ToString() -cnotin 'private','private readonly') {throw 'Exposed storage'}
    } elseif ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax]) {
        if ($m.AccessorList.Accessors.Count -ne 1 -or $m.AccessorList.Accessors[0].Keyword.Text -cne 'get' -or
            $m.Type.ToString() -cnotin 'AmmonomiconDeathPageController','bool','int','long') {throw "Writable or escaping API: $m"}
    } elseif ($m -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -or
        $m.ReturnType.ToString() -cnotin 'void','bool','AmmonomiconDeathPageController' -or
        $m.ParameterList.ToString() -match 'List|IEnumerable|object|dynamic|delegate') {throw "Unsafe API: $m"}
}
$before=$after=$moved=0
$parts=[Collections.Generic.List[string]]::new()
for ($i=0; $i -lt 4; $i++) {
    $path=$paths[$i]
    $old=(git --no-optional-locks -C $root show "$($base):$path") -join [char]10
    if ($LASTEXITCODE) { throw "Baseline unavailable: $path" }
    $s=[IO.File]::ReadAllText($currentPaths[$i]).Replace([string][char]13,'')
    $plugin=ReadType $s 'EtgMultiplayerPlugin'
    $original=FieldMap (ReadType $old 'EtgMultiplayerPlugin')
    $current=FieldMap $plugin
    if ($original.Count -ne @(13,3,37,1)[$i] -or $current.Count -ne @(8,2,37,1)[$i]) {throw "Inventory $path"}
    $before+=$original.Count
    $after+=$current.Count
    foreach ($key in $original.Keys) {
        if ($key -cin $legacy) {
            if ($current.ContainsKey($key) -or $fields[$key] -cne $original[$key]) {throw "Migration $key"}
            $moved++
        } elseif ($current[$key] -cne $original[$key]) {throw "Unexpected field change $key"}
    }
    if ($i -ge 2) {
        if ($s.Replace('deathSummaryPages.Page','deathSummaryPage').Replace('deathSummaryPages.Bound','deathSummaryBound').TrimEnd() -cne $old.TrimEnd()) {throw "Read-only site $path"}
        continue
    }
    if ($i -eq 0 -and !$s.Contains('ReferenceEquals(deathSummaryState.deathSummaryAppliedPage, deathSummaryPages.Page)')) { throw 'Applied identity' }
    foreach ($m in $plugin.Members) {
        if ($m.Identifier.Text -cin 'TickDeathSummary','UnbindDeathSummary','RegisterDeathSummaryPage','RememberDeathSummaryPage','DiscoverDeathSummaryPages','SelectDeathSummaryPages') {
            $parts.Add($m.ToString())
        } elseif ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $m.Declaration.Variables[0].Identifier.Text -cin 'deathSummaryPages','deathSummaryLifecycleHooked','deathSummaryPagesSeen','deathSummaryRebuilds','deathSummaryReport') {
            $parts.Add($m.ToString())
        }
    }
}
if ($moved -ne 7 -or $before -ne 54 -or $after -ne 48) {throw 'Field ledger'}

# Roslyn ValueText catches escaped and verbatim identifiers. Allow the unique holder only as
# a receiver of the known commands or read-only properties, never as a value, alias or lvalue.
function CheckBoundary($tree,$registry) {
    foreach ($t in $tree.GetRoot().DescendantTokens()) {
        $name=$t.ValueText
        if ($name -cin $legacy) {throw "Storage reference: $name"}
        if ($name -ceq $coreName -and (!$registry -or !$holder.Node.Span.Contains($t.Span))) {throw 'Core type escape'}
        if ($name -cne 'deathSummaryPages') {continue}
        if ($registry -and $t.SpanStart -eq $holder.Node.Declaration.Variables[0].Identifier.SpanStart) {continue}
        $access=$t.Parent.Parent
        if ($access -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax] -or $access.Expression.ToString() -cne 'deathSummaryPages') {throw 'Owner alias'}
        $member=$access.Name.Identifier.ValueText
        if ($member -cin 'Select','TryFindPair','Remember','BeginDiscovery','MarkBound','Unbind','ResetDiscovery') {
            if ($access.Parent -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax]) {throw 'Command escape'}
        } elseif ($member -cnotin 'Bound','Page','Left','Right','ScanCount','Count') {throw 'Unknown page member'}
        for ($n=$access;$n -and $n -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.StatementSyntax];$n=$n.Parent) {
            if (($n -is [Microsoft.CodeAnalysis.CSharp.Syntax.AssignmentExpressionSyntax] -and $n.Left.Span.Contains($access.Span)) -or
                ($n -is [Microsoft.CodeAnalysis.CSharp.Syntax.ArgumentSyntax] -and $n.RefOrOutKeyword.Text) -or
                $n -is [Microsoft.CodeAnalysis.CSharp.Syntax.ElementAccessExpressionSyntax] -or
                $n.OperatorToken.Text -cin '++','--') {throw "External mutation: $access"}
        }
    }
}
foreach ($t in $index.Compilation.SyntaxTrees) {
    if ($t.FilePath -eq $corePath) {continue}
    if ($t.ToString() -cmatch 'deathSummary(Page|LeftPage|RightPage|Bound|ScanCount|KnownPages|DiscoverySeeded)|EtgMultiplayerDeathSummaryPagesCore|\\[uU]') {
        CheckBoundary $t ($t.FilePath -eq $holder.Path)
    }
}
$negative=0
foreach ($bad in 'var alias=deathSummaryPages;','return deathSummaryKnownPages;','deathSummaryKnownPages[0]=null;','F(ref deathSummaryPages.Page);','F(out deathSummaryPages.Bound);','deathSummaryPages.ScanCount++;','--deathSummaryScanCount;','deathSummary\u0050age=null;','deathSummaryPages.Left=null;','deathSummaryKnownPages.Clear();') {
    $test=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText("class Trap {void Run(){ $bad }}",$index.Compilation.SyntaxTrees[0].Options)
    try { CheckBoundary $test $false } catch { $negative++; continue }
    throw "Mutation passed: $bad"
}
"Site checks: $before -> $after; moved=$moved; negative=$negative; sources=$($index.Sources.Count)"


# Project the real registration, discovery, selection, tick and unbind methods. Native
# discovery, book components, drawing and game-type restoration are offline substitutes.
$code="using System;"+[char]10+$core+[char]10+@'
namespace UnityEngine {
    static class Time { public static float timeScale=1; }
    static class Object {
        public static object[] pages;
        public static int scans;
        public static T[] FindObjectsOfType<T>() { scans++; return (T[])(object)pages; }
    }
    class Transform {
        public Transform root {get{return this;}}
        public object[] children;
        public T[] GetComponentsInChildren<T>(bool inactive) {
            if(!inactive) throw new Exception("inactive omitted");
            return (T[])(object)children;
        }
    }
}
namespace EtgMultiplayer {
class AmmonomiconDeathPageController {
    public bool dead, isRightPage, activeInHierarchy;
    public Transform transform;
    public AmmonomiconDeathPageController gameObject { get {return this;} }
    public AmmonomiconDeathPageController(Transform book,bool right,bool active) {
        transform=book; isRightPage=right; activeInHierarchy=active;
    }
    static bool Gone(AmmonomiconDeathPageController p) {return ReferenceEquals(p,null)||p.dead;}
    public static bool operator ==(AmmonomiconDeathPageController x,AmmonomiconDeathPageController y){
        return ReferenceEquals(x,y)||(Gone(x)&&Gone(y));
    }
    public static bool operator !=(AmmonomiconDeathPageController x,AmmonomiconDeathPageController y){return !(x==y);}
    public override bool Equals(object o){return ReferenceEquals(this,o);}
    public override int GetHashCode(){return base.GetHashCode();}
}
public class M3Check {
    bool hosting=true, IsClient=false;
    int restored, applied;
    class State {
        internal int deathSummaryNotFoundLogs, deathSummaryArrangedSlot, deathSummaryArrangedCount;
        internal bool deathSummaryFoundLogged;
        internal object deathSummaryArrangedRenderer;
        internal string deathSummaryBoundPage;
    }
    State deathSummaryState=new State();
    void LogBoth(string s){}
    void RestoreDeathSummaryGameType(){restored++;}
    void ApplyDeathSummary(){applied++;}
'@ + [char]10 + ($parts -join [char]10) + [char]10 + @'
    static int checks;
    static void Check(bool ok,string label){checks++;if(!ok)throw new Exception(label);}
    public static int Run(){
        M3Check a=new M3Check(),b=new M3Check();
        a.deathSummaryLifecycleHooked=true;
        EtgMultiplayerDeathSummaryPagesCore c=a.deathSummaryPages;
        Transform book=new Transform();
        AmmonomiconDeathPageController left=new AmmonomiconDeathPageController(book,false,false);
        AmmonomiconDeathPageController right=new AmmonomiconDeathPageController(book,true,true);
        book.children=new[]{left,right};
        UnityEngine.Object.pages=new[]{right};
        a.TickDeathSummary(0); a.RegisterDeathSummaryPage(right); a.TickDeathSummary(0);
        Check(c.Count==2 && c.ScanCount==1 && UnityEngine.Object.scans==1,"deduplicate and seed once");
        Check(c.Page==right && c.Left==left && c.Right==right && c.Bound,"inactive sibling and right preference");
        Check(a.deathSummaryPagesSeen==2 && a.deathSummaryPagesSeenMax==2 && a.deathSummaryRebuilds==1 && a.applied==2,"same pair");
        Check(b.deathSummaryPages.Count==0 && b.deathSummaryPages.ScanCount==0 && !b.deathSummaryPages.Bound,"independent instances");
        Transform next=new Transform();
        AmmonomiconDeathPageController other=new AmmonomiconDeathPageController(next,false,true);
        next.children=new[]{other};
        a.RegisterDeathSummaryPage(other);
        a.deathSummaryState.deathSummaryArrangedSlot=4;
        a.TickDeathSummary(0);
        Check(c.Left==other && c.Right==null && c.Page==other && c.Bound,"replacement without mixed books");
        Check(a.deathSummaryState.deathSummaryArrangedSlot==-1 && a.deathSummaryReport=="unbound(page-changed)" && a.deathSummaryRebuilds==2,"unbind before selection");
        right.dead=true; other.activeInHierarchy=false;
        a.TickDeathSummary(0);
        Check(c.Count==2 && !c.Bound && c.Page==null && a.restored==1 && a.deathSummaryReport=="unbound(not-open)","fake null and no active");
        a.UnbindDeathSummary("repeat");
        Check(a.deathSummaryReport=="unbound(not-open)" && a.deathSummaryPagesSeen==3,"idempotent");
        other.activeInHierarchy=true;
        a.deathSummaryLifecycleHooked=false;
        UnityEngine.Object.pages=new[]{other};
        a.TickDeathSummary(0); a.TickDeathSummary(0);
        Check(c.ScanCount==3 && UnityEngine.Object.scans==3 && c.Bound,"fallback scans");
        a.hosting=false;
        a.TickDeathSummary(0); a.TickDeathSummary(0);
        Check(c.Count==0 && !c.Bound && c.ScanCount==3 && a.restored==3 && a.deathSummaryReport=="unbound(no-session)","session reset");
        a.IsClient=true; a.deathSummaryLifecycleHooked=true;
        a.TickDeathSummary(0); a.TickDeathSummary(0);
        Check(c.ScanCount==4 && c.Count==1 && c.Bound && c.Page==other,"reseed after reset");
        return checks;
    }
}
}
'@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/nowarn:0169,0414,0649'
$checks=[EtgMultiplayer.M3Check]::Run()
"PASS M3 C#5: direct $before -> $after; external writes=0; lifecycle=$checks; negatives=$negative"

