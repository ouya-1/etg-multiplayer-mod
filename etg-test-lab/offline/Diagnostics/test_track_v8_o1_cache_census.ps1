#requires -Version 7.0
# V8-O1 (#2590). Offline C# 5, no game binaries, no output files.
$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../../..')
. (Join-Path $PSScriptRoot '../Gameplay/helpers/GameplayOfflineCompilation.ps1')
$src = 'src/Gameplay/ItemsAndOther/EtgMultiplayerCacheCensus.cs'
$base = 'ec20eb532c76b54964375701193ee3deae2860b6'
$checks = 0
function Check($valid, $label) {
    if (!$valid) { throw "O1: $label" }
    $script:checks++
}

$refs = @('System.Runtime.dll','System.Collections.dll','System.Collections.NonGeneric.dll','System.Collections.Concurrent.dll') | ForEach-Object { Join-Path $PSHOME $_ }
function Get-BaselineIndex($base) {
    # Fixed snapshot; in memory only, independent of edits by other tracks.
    $start = [Diagnostics.ProcessStartInfo]::new('git', "archive --format=zip $base src")
    $start.UseShellExecute = $false
    $start.RedirectStandardOutput = $true
    $start.WorkingDirectory = $root
    $git = [Diagnostics.Process]::Start($start)
    $buffer = [IO.MemoryStream]::new()
    try {
        $git.StandardOutput.BaseStream.CopyTo($buffer)
        $git.WaitForExit()
        if ($git.ExitCode -ne 0) { throw "Missing $base source tree" }
        $buffer.Position = 0
        $zip = [IO.Compression.ZipArchive]::new($buffer, 'Read')
        try {
            $sources = foreach ($entry in $zip.Entries) {
                if (!$entry.FullName.EndsWith('.cs')) { continue }
                $reader = [IO.StreamReader]::new($entry.Open())
                try { @{ Path=$entry.FullName; Text=$reader.ReadToEnd() } }
                finally { $reader.Dispose() }
            }
        } finally { $zip.Dispose() }
    } finally { $git.Dispose(); $buffer.Dispose() }
    New-TestInputIndex -VirtualSource $sources -ReferencePath $refs
}
$plugin = 'EtgMultiplayer.EtgMultiplayerPlugin'
$reporter = 'EtgMultiplayer.CacheCensusReporter'
$members = [Microsoft.CodeAnalysis.INamespaceOrTypeSymbol].GetMethod('GetMembers', [type[]]@())
function Fields($type) {
    foreach ($m in $members.Invoke($type,@())) {
        if ($m.Kind -eq 'Field' -and !$m.IsImplicitlyDeclared) { $m }
    }
}

$standards = @('System.Collections.Generic.Dictionary<TKey, TValue>', 'System.Collections.Generic.List<T>',
    'System.Collections.Generic.HashSet<T>', 'System.Collections.Generic.Queue<T>', 'System.Collections.Generic.Stack<T>')
function Inventory($idx, $path) {
    $fields = @(Fields $idx.Compilation.GetTypeByMetadataName($plugin))
    $direct = @($fields.Where({!$_.IsStatic}))
    $possible = @($direct.Where({$_.Type.Name -cmatch '(State|Core)$'}))
    $roots = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
    $leaves = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
    $byRoot = @{}
    $mutable = @()
    $declarations = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($f in $possible) {
        $holder = $f.Type
        $nested = @(Fields $holder | Where-Object { !$_.IsStatic -and $_.Type.OriginalDefinition.ToString() -cin $standards })
        if (!$nested.Count) { continue }
        $metadata = $holder.ToString().Replace("$plugin.", "$plugin+")
        $roots.Add($f.Name,$metadata)
        $byRoot[$f.Name] = $nested.Count
        if (!$f.IsReadOnly) { $mutable += $f.Name }
        foreach ($leaf in $nested) {
            $leaves.Add("$($f.Name).$($leaf.Name)",$leaf.Type.Name)
            $null = $declarations.Add("$metadata.$($leaf.Name)")
        }
    }
    $directKinds = @($fields.Where({$_.Type.OriginalDefinition.ToString() -cin $standards -or
        $_.Type.OriginalDefinition.ToString() -ceq 'System.Collections.Generic.SortedDictionary<TKey, TValue>'}))
    [pscustomobject]@{
        Count=$direct.Count; Public=$direct.Where({$_.DeclaredAccessibility -eq 'Public'}).Count; Possible=$possible.Count
        Roots=$roots; Leaves=$leaves; Declarations=$declarations.Count; ByRoot=$byRoot; Mutable=$mutable; DirectKinds=$directKinds
        Own=@($fields.Where({$_.DeclaringSyntaxReferences[0].SyntaxTree.FilePath -ceq $path}))
    }
}

function Invoke-Projection($source, $fixture, $mode) {
    $units = @(@{Path=$src; Text=$source}, @{Path='O1Fixture.cs'; Text=$fixture})
    $adapter = if ($mode -ceq 'old') {
        'public partial class EtgMultiplayerPlugin { private void Report() { LogCacheCensus(); } }'
    } else {
        "$sink public partial class EtgMultiplayerPlugin : CacheCensusReporter.IHost { $roleAdapter void IEtgDiagnosticsSink.LogBoth(string message) { LogBoth(message); } private void Report() { CacheCensusReporter.LogCacheCensus(this); } }"
    }
    $units += @{Path='O1Adapter.cs'; Text="namespace EtgMultiplayer { $adapter }"}
    $index = New-TestInputIndex -VirtualSource $units -ReferencePath $refs
    $options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new('DynamicallyLinkedLibrary').WithOptimizationLevel('Release')
    $program = $index.Compilation.WithAssemblyName("Census_$mode").WithOptions($options)
    $image = [IO.MemoryStream]::new()
    try {
        $result = $program.Emit($image)
        if (!$result.Success) { throw (($result.Diagnostics | Where-Object Severity -eq 'Error') -join [Environment]::NewLine) }
        $assembly = [Reflection.Assembly]::Load($image.ToArray())
    } finally { $image.Dispose() }
    $assembly.GetType($plugin,$true).GetMethod('Verify').Invoke($null,[object[]]@($mode))
}

$old = git --no-optional-locks -C $root cat-file blob "$($base):$src"
if ($LASTEXITCODE) { throw "Missing baseline $base" }
$old = $old -join [Environment]::NewLine
$byLeaf = Get-H2UnitIndex (Join-Path $root 'src')
$path = $byLeaf.get_Item([IO.Path]::GetFileName($src))
$source = [IO.File]::ReadAllText($path)
$fixed = Get-BaselineIndex $base
$before = Inventory $fixed $src
Check ($fixed.Sources.Count -eq 872 -and $before.Count -eq 3491 -and $before.Public -eq 19 -and $before.Possible -eq 257) 'baseline plugin fields'
Check ($before.Own.Count -eq 3 -and !$before.Own.Where({!$_.IsStatic}).Count) 'baseline static-only partial'
Check ($before.DirectKinds.Where({$_.IsStatic}).Count -eq 94 -and $before.DirectKinds.Where({!$_.IsStatic}).Count -eq 753) 'direct collections including SortedDictionary'
Check ($before.Roots.Count -eq 168 -and @($before.Roots.Values | Sort-Object -Unique -CaseSensitive).Count -eq 167) 'holder names/types'
Check (@($before.Roots.Values -cmatch 'State$').Count -eq 159 -and @($before.Roots.Values -cmatch 'Core$').Count -eq 9) 'State/Core split'
Check (($before.Mutable | Sort-Object) -join ',' -ceq 'blankBossCap,pendingBlankBossCap') 'replaceable roots'
Check ($before.Leaves.Count -eq 755 -and $before.Declarations -eq 754) 'standard paths/declarations'
foreach ($pair in (@{Dictionary=354; List=301; HashSet=81; Queue=11; Stack=8}).GetEnumerator()) {
    Check (@($before.Leaves.Values -ceq $pair.Key).Count -eq $pair.Value) $pair.Key
}
foreach ($pair in (@{environmentState=63; projectilesState=53; activeEffectsState=27; goopState=25; weaponsState=23; currencyState=22}).GetEnumerator()) {
    Check ($before.ByRoot[$pair.Key] -eq $pair.Value) $pair.Key
}

# Scope the direct-field delta to O1, independently of parallel edits in the working tree.
$live = New-TestInputIndex -SourceFiles @($byLeaf.Values) -ReferencePath $refs
$after = Inventory $live $path
$owner = $live.Compilation.GetTypeByMetadataName($reporter)
Check ($owner.IsStatic -and $owner.DeclaredAccessibility -eq 'Internal' -and !$owner.ContainingType -and $after.Own.Count -eq 0 -and $source -cnotmatch 'partial\s+class\s+EtgMultiplayerPlugin') 'standalone reporter; zero plugin fields'
$own = @(Fields $owner)
Check ($own.Count -eq 2 -and !$own.Where({!$_.IsStatic}).Count -and ($own.Name -join ',') -ceq 'cacheCensusEnabled,cacheCensusPlan') 'two reporter statics'
$sink = (Get-TestMember -Index $live -Id 'T:EtgMultiplayer.IEtgDiagnosticsSink').Source
$caller = [IO.File]::ReadAllText($byLeaf['EtgMultiplayerAllocAttribution.cs'])
$roleAdapter = 'bool CacheCensusReporter.IHost.IsClient { get { return IsClient; } }'
Check (([IO.File]::ReadAllText($byLeaf['EtgMultiplayerAllocHooks.cs'])).Contains($roleAdapter) -and $caller.Contains('try { CacheCensusReporter.LogCacheCensus(host); } catch (Exception e) { LogBoth("cache census failed: " + e.Message); }')) 'original receiver, lazy role and caller exception boundary'
foreach ($idx in $fixed,$live) {
    $used = Get-TestMember -Index $idx -Id 'F:EtgMultiplayer.BlankBossEncounterState.used'
    Check ($used.Node.Modifiers.Text -ccontains 'private') 'private Blank leaf'
    $pending = Get-TestMember -Index $idx -Id "F:$plugin.EnemyExplosionVisualsState.pendingExplosionVisuals"
    Check ($pending.Node.Declaration.Type.ToString() -cmatch '^PendingCreationQueue<') 'explosion exception'
}
# Preserve ec20eb53 independently. Only the named holder types moved;
# their field names, exact leaves, kinds and counts remain frozen.
$chestName = 'chestMimicFloor'
$chestType = 'EtgMultiplayer.ChestMimicFloorCore'
Check ($before.Roots[$chestName] -ceq "$plugin+ChestMimicFloorCore") 'historical nested chest metadata'
Check ($before.Roots['keyConflictDisplay'] -ceq "$plugin+KeyConflictDisplayState") 'historical nested key-conflict metadata'
function ExpectedHolderType($name) {
    if ($name -ceq $chestName) { return $chestType }
    if ($name -ceq 'meduziReplayCore') { return 'EtgMultiplayer.MeduziReplayCore' }
    if ($name -ceq 'ratMazeInputCore') { return 'EtgMultiplayer.RatMazeInputCore' }
    if ($name -ceq 'keyConflictDisplay') { return 'EtgMultiplayer.KeyConflictDisplayState' }
    $before.Roots[$name]
}
[string[]]$keys = @($before.Roots.Keys)
[Array]::Sort($keys, [StringComparer]::Ordinal)
$pairs = [regex]::Matches($source,'\{\s*"(\w+)",\s*"([\w.+]+)"\s*\}')
Check ($pairs.Count -eq 168) 'explicit frozen name/type pairs'
for ($i=0; $i -lt $keys.Count; $i++) {
    $name = $keys[$i]
    $expectedType = ExpectedHolderType $name
    Check ($pairs[$i].Groups[1].Value -ceq $name -and $pairs[$i].Groups[2].Value -ceq $expectedType) "ordered pair $name"
    Check ($after.Roots[$name] -ceq $expectedType -and $after.ByRoot[$name] -eq $before.ByRoot[$name]) "live holder $name"
}
foreach ($key in $before.Leaves.Keys) { Check ($after.Leaves[$key] -ceq $before.Leaves[$key]) "live path $key" }
$log = Get-TestMember -Index $live -Id "M:$reporter.LogCacheCensus(EtgMultiplayer.CacheCensusReporter.IHost)"
Check (($log.Node.Body.Statements[0].DescendantTokens().Text -join '') -ceq 'if(!cacheCensusEnabled)return;') 'guard first'
Check ($source -cnotmatch '\.(GetType|SetValue|GetEnumerator|GetAllocatedBytesForCurrentThread)\s*\(') 'no dynamic reflection, writes, enumeration or runtime allocation API'

# Every field write in the reporter must be initialization of plan metadata or its publication.
$tree = $live.Compilation.SyntaxTrees | Where-Object FilePath -CEQ $path
$model = $live.Compilation.GetSemanticModel($tree)
$writes = @()
foreach ($node in $tree.GetRoot().DescendantNodes()) {
    $target = if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.AssignmentExpressionSyntax]) { $node.Left }
        elseif ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.ArgumentSyntax] -and $node.RefKindKeyword.Text -in 'ref','out') { $node.Expression }
        elseif ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.PostfixUnaryExpressionSyntax] -or
                ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.PrefixUnaryExpressionSyntax] -and $node.OperatorToken.Text -in '++','--')) { $node.Operand }
    if (!$target) { continue }
    $symbol = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetSymbolInfo($model,$target,[Threading.CancellationToken]::None).Symbol
    if ($symbol.Kind -in 'Local','Parameter') { continue }
    Check ($symbol.Kind -eq 'Field' -and $symbol.DeclaringSyntaxReferences[0].SyntaxTree.FilePath -ceq $path -and
        ($symbol.IsReadOnly -or $symbol.Name -ceq 'cacheCensusPlan')) "unexpected write: $node"
    $writes += $symbol.Name
}
Check ($writes.Count -eq 9 -and @($writes -ceq 'cacheCensusPlan').Count -eq 1) '8 metadata fields + 1 plan publication'

$probe = @'
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
namespace UnityEngine { public class Object {} }
namespace EtgMultiplayer
{
    public class PluginBase { public List<int> inherited; }
    class BlankBossEncounterState
    {
        private readonly Dictionary<int,int> used = new Dictionary<int,int>();
        public BlankBossEncounterState(int n) { for (int i = 0; i < n; i++) used.Add(i, i); }
    }
    sealed class DerivedBlank : BlankBossEncounterState
    {
        private readonly List<int> runtimeOnly = new List<int> { 1 };
        public DerivedBlank(int n) : base(n) {}
    }
    sealed class PendingCreationQueue<K,V>
    {
        internal int size, reads;
        public int Count { get { reads++; return size; } }
    }
    sealed class EqualBag : ICollection
    {
        internal int reads;
        internal bool fail;
        public int Count { get { reads++; if (fail) throw new Exception(); return 5; } }
        public override bool Equals(object other) { return other is EqualBag; }
        public override int GetHashCode() { throw new Exception("value hash"); }
        public void CopyTo(Array a, int index) { throw new Exception("copy"); }
        public IEnumerator GetEnumerator() { throw new Exception("enumeration"); }
        public bool IsSynchronized { get { return false; } }
        public object SyncRoot { get { return this; } }
    }
    public partial class EtgMultiplayerPlugin : PluginBase
    {
        private bool clientMode;
        private bool IsClient { get { roleReads++; return clientMode; } }
        private static int roleReads;
        private static EtgMultiplayerPlugin current;
        internal static EtgMultiplayerPlugin Instance { get { reads++; return current; } }
        private static int logs, reads, checks, traps;
        private static string last;
        private static void LogBoth(string value) { logs++; last = value; }
        private static void Expect(bool valid, string name)
        {
            checks++;
            if (!valid) throw new Exception(name + ": " + last);
        }
        private void Sample(int n, long total, string detail)
        {
            int calls = logs;
            Report();
            string head = "CACHE-CENSUS role=" + (clientMode ? "client" : "host") + " heapMB=";
            string tail = " collections=" + n + " entries=" + total + detail;
            long heap;
            Expect(logs == calls + 1 && reads == logs && roleReads == logs, "one log and Instance read");
            Expect(last.StartsWith(head, StringComparison.Ordinal) && last.EndsWith(tail, StringComparison.Ordinal)
                && long.TryParse(last.Substring(head.Length, last.Length - head.Length - tail.Length), out heap)
                && heap >= 0, "expected" + tail);
        }

        private static List<int> zStatic, aStatic;
        private List<int> direct;
        private object boxed;
        private byte[] bytes;
        private Action callback;
        private EqualBag alias, a, b, bad;
        private SortedDictionary<int,int> ordered;
        private PendingCreationQueue<int,int> pending;
        private sealed class AuthoredAudioJournal<T> { public int Count { get; set; } }
        private AuthoredAudioJournal<int> journal;
        private sealed class SteamLobbyCalls<T> { public int Count { get { return 3; } } }
        private SteamLobbyCalls<int> steam2, steam1;
        private sealed class FloorTrapTargets<T> { public int Count { get { return 3; } } }
        private FloorTrapTargets<int> t6, t5, t4, t3, t2, t1, T7;
        private sealed class Bad<T>
        {
            internal int reads;
            public int Count { get { reads++; throw new Exception("broken getter"); } }
        }
        private Bad<int> badGeneric;
        private sealed class Wrong<T> { public long Count { get { traps++; return 2; } } }
        private sealed class Hidden<T> { public int Count { private get { traps++; return 2; } set {} } }
        private sealed class FakeState { public List<int> items = new List<int> { 9 }; }
        private sealed class PlayerPresentationState : UnityEngine.Object { public List<int> items = new List<int> { 8 }; }
        private sealed class UnityBag<T> : UnityEngine.Object { public int Count { get { traps++; return 1; } } }
        private Wrong<int> wrong;
        private Hidden<int> hidden;
        private UnityBag<int> unity;
        private FakeState fakeState, goopState;
        private PlayerPresentationState playerPresentationState;
        private List<int> property { get { traps++; throw new Exception(); } }
        private BlankBossEncounterState blankBossCap, pendingBlankBossCap, unlisted;
        private class BaseState { public List<int> inherited = new List<int> { 8 }; }
        private sealed class EnemyExplosionVisualsState : BaseState
        {
            private static List<int> staticChild = new List<int> { 9 };
            private int[] array = new int[8];
            private string text = "ignored";
            private Action action = delegate { traps++; };
            private List<int> trap { get { traps++; throw new Exception(); } }
            private BlankBossEncounterState deeper = new BlankBossEncounterState(2);
            internal Bad<int> arbitrary = new Bad<int>();
            internal PendingCreationQueue<int,int> other = new PendingCreationQueue<int,int> { size = 3 };
            private List<int> empty = new List<int>();
            private Dictionary<int,int> dictionary = new Dictionary<int,int> { { 1, 1 } };
            internal List<int> list = new List<int> { 1, 2 };
            private HashSet<int> set = new HashSet<int> { 1, 2, 3 };
            private Queue<int> queue = new Queue<int>(new int[4]);
            private Stack<int> stack = new Stack<int>(new int[5]);
            internal PendingCreationQueue<int,int> pendingExplosionVisuals = new PendingCreationQueue<int,int> { size = 6 };
        }
        private EnemyExplosionVisualsState explosionState;
        private sealed class ProfilerState
        {
            internal PendingCreationQueue<int,int> pendingExplosionVisuals = new PendingCreationQueue<int,int> { size = 10 };
        }
        private ProfilerState profilerState;

        public static string Verify(string mode)
        {
            EtgMultiplayerPlugin p = current = new EtgMultiplayerPlugin();
            p.direct = aStatic = new List<int> { 1, 2 };
            p.blankBossCap = new BlankBossEncounterState(3);
            if (mode == "old")
            {
                p.Report();
                Expect(last.Contains(" collections=2 entries=4 ") && last.Contains("EtgMultiplayerPlugin.aStatic=2")
                    && last.Contains("instance.direct=2") && !last.Contains("blankBossCap."), "expected old double count and omission");
                return "old ec20eb53: alias counted twice, nested omitted";
            }
            FieldInfo field = typeof(EtgMultiplayerPlugin).Assembly.GetType("EtgMultiplayer.CacheCensusReporter", true).GetField("cacheCensusPlan", BindingFlags.Static | BindingFlags.NonPublic);
            Expect(field != null && field.GetValue(null) == null, "lazy plan");
            if (mode == "off")
            {
                p.a = new EqualBag();
                p.pending = new PendingCreationQueue<int,int>();
                for (int i = 0; i < 10000; i++) p.Report();
                long start = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 100000; i++) p.Report();
                long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
                Expect(bytes == 0 && logs == 0 && reads == 0 && roleReads == 0 && p.a.reads == 0 && p.pending.reads == 0 &&
                    field.GetValue(null) == null, "disabled work");
                return "off calls=100000 allocatedBytes=0 logs=0 plans=0 reads=0";
            }

            p.Sample(2, 5, " blankBossCap.used=3 EtgMultiplayerPlugin.aStatic=2");
            object plan = field.GetValue(null);
            zStatic = aStatic;
            p.pendingBlankBossCap = p.blankBossCap;
            p.direct.Add(3);
            p.Sample(2, 6, " EtgMultiplayerPlugin.aStatic=3 blankBossCap.used=3");
            current = null;
            p.Sample(1, 3, " EtgMultiplayerPlugin.aStatic=3");
            aStatic = zStatic = null;
            p.clientMode = true;
            EtgMultiplayerPlugin q = current = new EtgMultiplayerPlugin();
            q.blankBossCap = new DerivedBlank(2);
            q.pendingBlankBossCap = new BlankBossEncounterState(4);
            q.explosionState = new EnemyExplosionVisualsState();
            q.profilerState = new ProfilerState();
            q.inherited = new List<int> { 1 };
            q.bytes = new byte[27]; q.boxed = q.bytes; q.callback = delegate { traps++; };
            q.unlisted = new BlankBossEncounterState(5);
            q.fakeState = q.goopState = new FakeState();
            q.playerPresentationState = new PlayerPresentationState();
            q.unity = new UnityBag<int>(); q.wrong = new Wrong<int>(); q.hidden = new Hidden<int>();
            p.Sample(9, 27, " explosionState.pendingExplosionVisuals=6 explosionState.stack=5 explosionState.queue=4" +
                " pendingBlankBossCap.used=4 explosionState.set=3 blankBossCap.used=2 explosionState.list=2 explosionState.dictionary=1");
            q.blankBossCap = new BlankBossEncounterState(7); q.pendingBlankBossCap = null;
            q.direct = q.explosionState.list; q.direct.Add(3);
            q.explosionState.pendingExplosionVisuals.size = 1;
            p.Sample(8, 24, " blankBossCap.used=7 explosionState.stack=5 explosionState.queue=4 explosionState.set=3" +
                " instance.direct=3 explosionState.dictionary=1 explosionState.pendingExplosionVisuals=1");
            Expect(traps == 0 && q.explosionState.arbitrary.reads == 0 && q.explosionState.other.reads == 0
                && q.profilerState.pendingExplosionVisuals.reads == 0 && q.explosionState.pendingExplosionVisuals.reads == 2,
                "only the exact queue");

            q = current = new EtgMultiplayerPlugin();
            q.a = q.alias = new EqualBag(); q.b = new EqualBag(); q.bad = new EqualBag { fail = true };
            q.badGeneric = new Bad<int>();
            q.pending = new PendingCreationQueue<int,int> { size = int.MaxValue };
            q.journal = new AuthoredAudioJournal<int> { Count = int.MaxValue };
            q.ordered = new SortedDictionary<int,int> { { 1, 1 } };
            p.Sample(5, 4294967305L, " instance.journal=2147483647 instance.pending=2147483647 instance.a=5 instance.b=5 instance.ordered=1");
            Expect(q.a.reads == 1 && q.b.reads == 1 && q.bad.reads == 1 && q.badGeneric.reads == 1, "identity, isolated failures");
            q.a = q.alias = q.b = q.bad = null; q.badGeneric = null;
            q.pending.size = 4; q.journal.Count = 1; q.direct = new List<int> { 9 }; q.boxed = new List<int> { 7 };
            q.steam1 = new SteamLobbyCalls<int>(); q.steam2 = new SteamLobbyCalls<int>();
            q.t1 = new FloorTrapTargets<int>(); q.t2 = new FloorTrapTargets<int>(); q.t3 = new FloorTrapTargets<int>();
            q.t4 = new FloorTrapTargets<int>(); q.t5 = new FloorTrapTargets<int>(); q.t6 = new FloorTrapTargets<int>();
            q.T7 = new FloorTrapTargets<int>();
            p.Sample(14, 35, " instance.pending=4 instance.T7=3 instance.steam1=3 instance.steam2=3 instance.t1=3 instance.t2=3" +
                " instance.t3=3 instance.t4=3 instance.t5=3 instance.t6=3 instance.boxed=1 instance.direct=1");
            Expect(plan != null && object.ReferenceEquals(plan, field.GetValue(null)) && traps == 0, "same plan, no traps");
            return "on checks=" + checks + " samples=" + logs;
        }
    }
}
'@

# Generate a second, independent projection from baseline symbols (not the runtime whitelist).
# All 755 paths must make it into the actual plan in ordinal order, plus the one custom queue.
$shapes = @{ Dictionary='Dictionary<int,int>'; List='List<int>'; HashSet='HashSet<int>'; Queue='Queue<int>'; Stack='Stack<int>' }
$types = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
$expected = [Collections.Generic.List[string]]::new()
$outer = @(); $nested = @(); $roots = @()
foreach ($name in $keys) {
    $metadata = ExpectedHolderType $name
    $short = ($metadata -split '[.+]')[-1]
    $roots += "private $short @$name;"
    [string[]]$paths = @($before.Leaves.Keys | Where-Object { $_.StartsWith("$name.", [StringComparison]::Ordinal) })
    if ($name -ceq 'explosionState') { $paths += 'explosionState.pendingExplosionVisuals' }
    [Array]::Sort($paths, [StringComparer]::Ordinal)
    $expected.AddRange($paths)
    if (!$types.Add($metadata)) { continue }
    $body = foreach ($leaf in $paths) {
        $member = $leaf.Split('.')[1]
        $type = if ($leaf -ceq 'explosionState.pendingExplosionVisuals') { 'PendingCreationQueue<int,int>' } else { $shapes[$before.Leaves[$leaf]] }
        "private $type @$member;"
    }
    $definition = "sealed class $short { $($body -join ' ') }"
    if ($metadata.StartsWith("$plugin+", [StringComparison]::Ordinal)) { $nested += $definition }
    else { $outer += $definition }
}
$catalog = @"
using System.Collections.Generic;
namespace UnityEngine { public class Object {} }
namespace EtgMultiplayer
{
    sealed class PendingCreationQueue<K,V> { public int Count { get { return 0; } } }
    $($outer -join [Environment]::NewLine)
    public partial class EtgMultiplayerPlugin
    {
        $($nested -join [Environment]::NewLine)
        $($roots -join [Environment]::NewLine)
        internal static EtgMultiplayerPlugin Instance;
        private static bool IsClient;
        private static void LogBoth(string line) {}
        public static string[] Verify(string mode)
        {
            Instance = new EtgMultiplayerPlugin();
            Instance.Report();
            var result = new List<string>();
            const System.Reflection.BindingFlags fields = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            object plan = typeof(CacheCensusReporter).GetField("cacheCensusPlan", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic).GetValue(null);
            foreach (object group in (System.Array)plan.GetType().GetField("Holders", fields).GetValue(plan))
                foreach (object leaf in (System.Array)group.GetType().GetField("Leaves", fields).GetValue(group))
                    result.Add((string)leaf.GetType().GetField("Label", fields).GetValue(leaf));
            return result.ToArray();
        }
    }
}
"@
$saved = $env:ETGM_CACHE_CENSUS
try {
    $env:ETGM_CACHE_CENSUS = '1'
    Invoke-Projection $old $probe 'old'
    $env:ETGM_CACHE_CENSUS = 'true'
    Invoke-Projection $source $probe 'off'
    $env:ETGM_CACHE_CENSUS = '1'
    Invoke-Projection $source $probe 'on'
    $actual = @(Invoke-Projection $source $catalog 'catalog')
    Check ($actual.Count -eq 756 -and ($actual -join '|') -ceq ($expected -join '|')) 'runtime plan vs all 756 expected paths'
} finally { $env:ETGM_CACHE_CENSUS = $saved }
"PASS V8-O1 C#5 checks=$checks failures=0 roots=168 types=167 standard=755 declarations=754 custom=1 directDelta=0 pluginStatics=3->0 reporterStatics=2 externalWrites=0 liveSources=$($live.Sources.Count) nativeUnityExecution=false"
