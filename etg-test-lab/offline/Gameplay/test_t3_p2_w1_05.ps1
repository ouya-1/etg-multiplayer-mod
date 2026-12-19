#requires -Version 7
# Offline: audit all source trees; exercise the actual core, forwarding commands and rescan loop.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$combat = Join-Path $root 'src/Gameplay/Combat'
$statePath = Join-Path $combat 'EtgMultiplayerProjectilesState.cs'
$capturePath = Join-Path $combat 'EtgMultiplayerProjectileNativeCapture.cs'
$clearPath = Join-Path $combat 'EtgMultiplayerProjectiles.cs'
$old = 'enemyRescanFrame','enemyRescanCursor','enemyRescanVisits','enemyRescanLookups','nextCorpseCollectionScan'
$commands = 'BeginFrame','TakeIndex','RecordVisit','RecordLookup','TryBeginCorpseScan','ResetCorpseScan','ResetEnemyScan'
$opts = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Parse([string]$code) {
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($code,$opts)
}
function Check($ok,[string]$why) { if (!$ok) { throw $why } }
function Ordered([string]$source,[string[]]$tokens) {
    $p = 0
    foreach ($token in $tokens) {
        $i = $source.IndexOf($token,$p,[StringComparison]::Ordinal)
        Check ($i -ge 0) "Missing/out of order: $token"
        $p = $i + $token.Length
    }
}
function StateNode($tree) {
    $tree.GetRoot().Members[0].Members[0]
}
function Direct($node) {
    $count = 0
    foreach ($m in $node.Members) {
        if ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
            ($m.Modifiers.Text -join ' ') -notmatch 'static|const') { $count += $m.Declaration.Variables.Count }
    }
    $count
}
$stateText = [IO.File]::ReadAllText($statePath)
$stateTree = Parse $stateText
$state = StateNode $stateTree
$nested = @($state.Members | Where-Object { $_.Identifier.ValueText -ceq 'ProjectileRescanCore' })
Check ($nested.Count -eq 1 -and ($nested[0].Modifiers.Text -join ' ') -ceq 'private sealed') 'Core ownership'
$core = $nested[0]
$fields = @()
foreach ($m in $core.Members) {
    if ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
        if ($m.Modifiers.Text -contains 'const') { continue }
        Check (($m.Modifiers.Text -join ' ') -ceq 'private') "Exposed/shared field: $m"
        foreach ($v in $m.Declaration.Variables) { $fields += $v.Identifier.ValueText }
    } else {
        Check ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
            $m.Identifier.ValueText -cin $commands -and $m.ReturnType.ToString() -cin 'bool','int','void' -and
            $m.ParameterList.ToString() -notmatch '\b(ref|out)\b') "Unexpected API: $m"
    }
}
Check ($fields.Count -eq 5 -and !(Compare-Object $fields $old)) 'Core field set'
$owner = 'private readonly ProjectileRescanCore projectileRescan = new ProjectileRescanCore();'
Check ($stateText.Contains($owner)) 'Missing private per-state owner'
# Reject every old token outside the actual nested declaration, including compound assignments,
# ++/--, ref/out, aliases and shadow copies. The sole owner may only invoke a command.
function Violations($tree) {
    foreach ($t in $tree.GetRoot().DescendantTokens()) {
        if ($t.RawKind -ne [int][Microsoft.CodeAnalysis.CSharp.SyntaxKind]::IdentifierToken) { continue }
        if ($tree -eq $stateTree -and $core.Span.Contains($t.Span)) { continue }
        if ($t.ValueText -cin $old) { "legacy:$($t.ValueText)"; continue }
        if ($t.ValueText -cne 'projectileRescan') { continue }
        $n = $t.Parent
        if ($tree -eq $stateTree -and $n.Parent.Parent.ToString() -ceq $owner) { continue }
        if ($tree -eq $stateTree -and $n.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax] -and
            $n.Parent.Name.ToString() -cin $commands -and $n.Parent.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax]) { continue }
        "owner:$n"
    }
}
$files = @(Get-ChildItem (Join-Path $root 'src') -Recurse -Filter '*.cs' -File)
foreach ($f in $files) {
    $code = [IO.File]::ReadAllText($f.FullName)
    $tree = if ($f.FullName -eq $statePath) { $stateTree } else { Parse $code }
    if ($code -cnotmatch 'enemyRescan|nextCorpseCollectionScan|projectileRescan|\\[uU]') { continue }
    $bad = @(Violations $tree)
    Check (!$bad.Count) "$($f.FullName): $bad"
}
foreach ($probe in 's.enemyRescanFrame = 4;', 's.enemyRescanCursor++;', 'F(ref s.enemyRescanVisits);',
    'F(out s.enemyRescanLookups);', 's.nextCorpseCollectionScan += 1f;', 'object x = s.projectileRescan;') {
    Check (@(Violations (Parse "class Bad { void M(){ $probe } }")).Count -eq 1) "Missed negative: $probe"
}
function WriterCount($tree) {
    $count = 0
    foreach ($n in $tree.GetRoot().DescendantNodes()) {
        if ($n -is [Microsoft.CodeAnalysis.CSharp.Syntax.AssignmentExpressionSyntax]) {
            $target = $n.Left
        } elseif (($n -is [Microsoft.CodeAnalysis.CSharp.Syntax.PostfixUnaryExpressionSyntax] -or
                   $n -is [Microsoft.CodeAnalysis.CSharp.Syntax.PrefixUnaryExpressionSyntax]) -and
                   $n.OperatorToken.Text -in '++','--') {
            $target = $n.Operand
        } else { continue }
        if ($target.GetLastToken($false,$false,$false,$false).ValueText -cin $old) { $count++ }
    }
    $count
}
function BaselineTree([string]$leaf) {
    $path = "380f8a1a6547d3e4111361015d21d9886c81fe39:src/Gameplay/Combat/EtgMultiplayer$leaf.cs"
    $source = git --no-optional-locks -C $root show $path
    if ($LASTEXITCODE) { throw "Missing frozen baseline: $path" }
    Parse ($source -join [char]10)
}
$nativeWrites = WriterCount (BaselineTree 'ProjectileNativeCapture')
$floorWrites = WriterCount (BaselineTree 'Projectiles')
$coreWrites = WriterCount $stateTree
Check ($nativeWrites -eq 8 -and $floorWrites -eq 5 -and $coreWrites -eq 13) "Writer sites: $nativeWrites + $floorWrites -> $coreWrites"
$before = Direct (StateNode (BaselineTree 'ProjectilesState'))
$after = Direct $state
# Count this ownership transfer, not unrelated fields added or removed by other domains.
$legacyState = StateNode (BaselineTree 'ProjectilesState')
$legacyNames = @($legacyState.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] } | ForEach-Object { $_.Declaration.Variables.Identifier.ValueText } | Where-Object { $_ -cin $old })
Check ($legacyNames.Count -eq $old.Count -and !(Compare-Object $legacyNames $old)) 'rescan fields present on the pinned owner'
$stateFieldNames = @($state.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] } | ForEach-Object { $_.Declaration.Variables.Identifier.ValueText })
Check (@($stateFieldNames | Where-Object { $_ -cin $old }).Count -eq 0 -and $stateFieldNames -ccontains 'projectileRescan') 'legacy storage moved to the unique per-instance core'
$clear = [IO.File]::ReadAllText($clearPath)
Ordered $clear @('private void ClearProjectileState()', 'projectilesState.corpseCollections.Clear();',
    'projectilesState.ResetCorpseScan();','ClearProjectileDestroyAudio();',
    'projectilesState.unresolvedEnemyProjectiles.Clear();','projectilesState.ResetEnemyRescan();','ClearMeduziProjectileVisuals();')
$capture = [IO.File]::ReadAllText($capturePath)
Ordered $capture @('private tk2dSpriteCollectionData ResolveCorpseCollection(', 'CachedCorpseCollection(key, state.spriteId)',
    'if (!projectilesState.TryBeginCorpseScan()) return null;', 'Resources.FindObjectsOfTypeAll<tk2dSpriteCollectionData>()',
    'private void CaptureEnemyProjectile(Projectile projectile, bool rescan = false)', 'if (localPlayerShots.ContainsKey(projectile)) return;',
    'projectile.GetComponent<BeamController>() != null) return;', 'if (rescan) projectilesState.RecordEnemyRescanLookup();',
    'if (!TryFindEnemyActor(actor, out owner)) return;')
$loop = (StateNode (Parse $capture)).Members | Where-Object { $_.Identifier.ValueText -ceq 'RescanEnemyProjectiles' }
$first = $stateText.IndexOf($owner)
$end = $stateText.IndexOf('// Reused by the per-tick',$first)
$members = $stateText.Substring($first,$end-$first)
$fixture = @"
using System;
using System.Collections.Generic;
using System.Reflection;
public class RescanProbe05
{
    static class Time { internal static int frameCount; internal static float unscaledTime; }
    sealed class State
    {
        $members
    }
    sealed class Projectile
    {
        internal bool activeInHierarchy = true;
        internal Projectile gameObject { get { return this; } }
        internal int id;
    }
    static class StaticReferenceManager
    {
        internal static readonly List<Projectile> AllProjectiles = new List<Projectile>();
    }
    private readonly State projectilesState = new State();
    private bool lookup;
    private readonly List<int> seen = new List<int>();
    private void CaptureEnemyProjectile(Projectile p, bool rescan)
    {
        Assert(rescan, "periodic flag");
        seen.Add(p.id);
        if (lookup) projectilesState.RecordEnemyRescanLookup();
    }
    $loop
    static void Assert(bool ok, string why) { if (!ok) throw new Exception(why); }
    static object Field(object instance, string name)
    {
        return instance.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(instance);
    }
    void Expect(int frame, int cursor, int visits, int lookups, float deadline)
    {
        object c = Field(projectilesState, "projectileRescan");
        Assert((int)Field(c,"enemyRescanFrame") == frame, "frame");
        Assert((int)Field(c,"enemyRescanCursor") == cursor, "cursor");
        Assert((int)Field(c,"enemyRescanVisits") == visits, "visits");
        Assert((int)Field(c,"enemyRescanLookups") == lookups, "lookups");
        Assert((float)Field(c,"nextCorpseCollectionScan") == deadline, "deadline");
    }
    public static void Run()
    {
        var a = new RescanProbe05();
        var b = new RescanProbe05();
        var shots = StaticReferenceManager.AllProjectiles;
        a.Expect(-1,0,0,0,0f);
        Time.unscaledTime = 0f;
        Assert(a.projectilesState.TryBeginCorpseScan(),"initial scan");
        Time.unscaledTime = 0.249f;
        Assert(!a.projectilesState.TryBeginCorpseScan(),"early retry");
        Time.unscaledTime = 0.25f;
        Assert(a.projectilesState.TryBeginCorpseScan(),"deadline inclusive");
        for (int i = 0; i < 300; i++) shots.Add(new Projectile { id = i });
        Time.frameCount = 10;
        a.lookup = true;
        a.RescanEnemyProjectiles();
        a.RescanEnemyProjectiles();
        a.Expect(10,32,32,32,0.5f);
        b.Expect(-1,0,0,0,0f);
        b.RescanEnemyProjectiles();
        b.RescanEnemyProjectiles();
        b.Expect(10,256,256,0,0f);
        Time.frameCount++;
        a.lookup = false;
        a.RescanEnemyProjectiles();
        a.Expect(11,288,256,0,0.5f);
        Assert(a.seen[32] == 32 && a.seen[287] == 287,"resume cursor");
        Time.frameCount++;
        a.lookup = true;
        a.RescanEnemyProjectiles();
        a.Expect(12,20,32,32,0.5f);
        Assert(a.seen[299] == 299 && a.seen[300] == 0,"wrap");
        shots.RemoveRange(3,297);
        shots[0] = null;
        shots[1].activeInHierarchy = false;
        Time.frameCount++;
        a.RescanEnemyProjectiles();
        a.Expect(13,3,3,1,0.5f);
        a.RescanEnemyProjectiles();
        a.Expect(13,3,6,2,0.5f);
        a.projectilesState.ResetCorpseScan();
        a.Expect(13,3,6,2,0f);
        a.projectilesState.ResetEnemyRescan();
        a.Expect(-1,0,0,0,0f);
        b.Expect(10,256,256,0,0f);
        shots.Clear();
        a.RescanEnemyProjectiles();
        a.Expect(13,0,0,0,0f);
        Assert(a.projectilesState.TakeEnemyRescanIndex(0) == -1,"empty");
        Assert(a.projectilesState.TryBeginCorpseScan(),"cleared throttle");
        a.projectilesState.ResetEnemyRescan();
        a.Expect(-1,0,0,0,0.5f);
    }
}
"@
Add-Type -TypeDefinition $fixture -CompilerOptions '/langversion:5'
[RescanProbe05]::Run()
"PASS T3-P2-W1-05 Roslyn=$($files.Count) State=$before->$after externalWrites=13->0 coreWrites=$coreWrites ref/out=0 negatives=6 C#5 core+loop defaults isolation visits=256 lookups=32 resume wrap shrink throttle=0.25s ordered-reset"
