#requires -Version 7
# Compile actual scratch scopes in memory. Substitute callbacks for Unity drawing,
# source sampling and transport; allocation numbers cover collections only.
function Resolve-EtgmSrc([string]$srcRoot, [string]$fileName) {
    $direct = Join-Path $srcRoot $fileName
    if (Test-Path -LiteralPath $direct -PathType Leaf) { return $direct }
    $found = @(Get-ChildItem -LiteralPath $srcRoot -File -Recurse -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($found.Count -ne 1) { throw "Expected one $fileName under $srcRoot, found $($found.Count)" }
    return $found[0].FullName
}

$ErrorActionPreference = 'Stop'
$repo = (Join-Path $PSScriptRoot '../../..')
$path = 'EtgMultiplayerDaggerReticles.cs'
$base = git -C $repo show "3d6a37ee:src/$path"
if ($LASTEXITCODE) { throw 'Missing dagger baseline' }
$current = Get-Content -Raw (Resolve-EtgmSrc (Join-Path $repo 'src') $path)
function Slice([string]$s, $from, $until) {
    $a = $s.IndexOf($from, [StringComparison]::Ordinal)
    if ($a -lt 0) { throw "Missing $from" }
    $b = $s.IndexOf($until, $a, [StringComparison]::Ordinal)
    if ($b -lt 0) { throw "Missing $until" }
    $s.Substring($a, $b-$a)
}
function Probe($name, $s) {
    "public class $name {"
    if ($name -eq 'Before') {
        Slice $s 'private readonly Dictionary<int, DaggerOwner>' 'private int daggerObservationErrors'
    } else {
        Slice $s 'private sealed class DaggerState' 'private int daggerBegins;'
    }
    @'
    class DaggerOwner {}
    class DaggerReticleWire {
        public const int MaxLines = 20;
        public class Line { public uint Id; }
        public class Replay : List<int> {}
    }
    class DaggerView {
        public Dictionary<uint,uint> sprites = new Dictionary<uint,uint>();
        public Dictionary<uint,uint> meshes = new Dictionary<uint,uint>();
        public uint sequence;
        public void Add(uint id) { sprites[id] = meshes[id] = id; }
    }
    class Frame { public DaggerReticleWire.Line[] Lines; public uint Sequence = 1; }
    List<uint> trace = new List<uint>();
    Action onDestroy, onSample, onView;
    void DestroyDaggerSprite(uint id) {
        trace.Add(id);
        if (onDestroy != null) onDestroy();
    }
    void DestroyDaggerView(int id) {
        trace.Add((uint)id);
        if (onView != null) onView();
        __state__daggerViews.Remove(id);
    }
    bool Draw(DaggerView view, Frame frame) {
'@
    Slice $s 'HashSet<uint> used =' 'DaggerTemplate template = GetDaggerTemplate'
    'view.Add(line.Id); }'
    $draw = $s.Substring($s.IndexOf('used.Add(line.Id);'))
    Slice $draw 'sprite.renderer.enabled = true;' 'private static void DestroyDaggerSprite' |
        ForEach-Object { $_.Substring($_.IndexOf('}')+1) }
    'void Sample(Frame f) {'
    $sampleStart = if ($name -eq 'Before') { 'List<DaggerReticleWire.Line> lines =' } else { 'var samples = daggerState.daggerSamples' }
    Slice $s $sampleStart 'bool alive ='
    @'
        foreach (var line in f.Lines) lines.Add(line);
        if (onSample != null) onSample();
        if (lines.Count != f.Lines.Length) throw new Exception("nested sample");
        if (lines.Count == 0) return;
'@
    $tail = $s.Substring($s.IndexOf('owner.sentAt = now;') + 'owner.sentAt = now;'.Length)
    Slice $tail '}' 'private void HandleDaggerReticles'
    'HashSet<int> enemyStates = new HashSet<int>();'
    'void SampleDaggerOwner(int id, DaggerOwner owner, bool edge) {}'
    'void DropDaggerReticles(int id) { __state__daggerOwners.Remove(id); DestroyDaggerView(id); }'
    'void Tick() {'
    $timer = if ($name -eq 'After') { 'daggerState.daggerTimer = 0f;' } else { 'daggerTimer = 0f;' }
    $tick = Slice $s $timer 'foreach (KeyValuePair<ushort'
    $tick.Replace('enemyStates.ContainsKey','enemyStates.Contains')
    $s.Substring($s.IndexOf('private void ClearDaggerReticles()'), $s.LastIndexOf('}') - $s.IndexOf('private void ClearDaggerReticles()')).TrimEnd().TrimEnd('}')
    'void Empty() {'
    if ($name -eq 'After') {
        @'
        __state__daggerResourceErrors = __state__daggerObservationErrors = 0;
        if (__state__daggerUsed.Count + __state__daggerKeys.Count + __state__daggerSamples.Items.Count + __state__daggerIds.Count != 0)
            throw new Exception("dirty scratch");
'@
    }
    @'
    }
    static Frame Make(int count) {
        Frame f = new Frame { Lines = new DaggerReticleWire.Line[count] };
        for (int i=0; i<count; ++i) f.Lines[i] = new DaggerReticleWire.Line { Id=(uint)i+1 };
        return f;
    }
    static void ExpectFault(Action action) {
        try { action(); } catch (InvalidOperationException) { return; }
        throw new Exception("fault swallowed");
    }
    public string Check() {
        var view = new DaggerView();
        foreach (uint id in new uint[]{9,1,7,3,2}) view.Add(id);
        var inner = new DaggerView();
        inner.Add(42);
        onDestroy = delegate { onDestroy=null; Draw(inner, Make(0)); };
        Draw(view, Make(2));
        if (view.sprites.Count!=2 || view.meshes.Count!=2 || !view.sprites.ContainsKey(2)
            || inner.sprites.Count!=0 || view.sequence!=1) throw new Exception("draw");
        onSample = delegate { onSample=null; Sample(Make(1)); };
        Sample(Make(4));
        __state__daggerOwners.Add(31,new DaggerOwner());
        __state__daggerOwners.Add(14,new DaggerOwner());
        __state__daggerViews.Add(8,view);
        __state__daggerViews.Add(5,inner);
        onView = delegate { onView=null; Tick(); };
        ClearDaggerReticles();
        Empty();
        Action fault = delegate { throw new InvalidOperationException(); };
        onDestroy=onSample=onView=fault;
        view.Add(17);
        ExpectFault(delegate { Draw(view, Make(2)); });
        ExpectFault(delegate { Sample(Make(3)); });
        __state__daggerViews.Add(16,view);
        ExpectFault(ClearDaggerReticles);
        Empty();
        onDestroy=onSample=onView=null;
        Draw(view,Make(2));
        Sample(Make(0));
        __state__daggerReplay.Add(1); __state__daggerSequence=9; __state__daggerTimer=1;
        ClearDaggerReticles();
        if (__state__daggerOwners.Count+__state__daggerViews.Count+__state__daggerReplay.Count+__state__daggerSequence+__state__daggerTimer!=0)
            throw new Exception("session");
        Empty();
        return string.Join(",",trace);
    }
    public long Measure(int n, bool host) {
        var view = new DaggerView();
        var f = Make(n);
        long start=0;
        for (int i=-128;i<4096;++i) {
            if (i==0) start=GC.GetAllocatedBytesForCurrentThread();
            if (host) Sample(f); else Draw(view,f);
        }
        return GC.GetAllocatedBytesForCurrentThread()-start;
    }
}
'@
}
$code = @(
    'using System; using System.Collections.Generic;'
    (Probe Before ($base -join "`n")) -replace '__state__',''
    (Probe After $current) -replace '__state__','daggerState.'
)
Add-Type -TypeDefinition ($code -join "`n") -CompilerOptions '/langversion:5'
$before = [Before]::new()
$after = [After]::new()
$expected = $before.Check()
$actual = $after.Check()
if ($actual -ne $expected) { throw "Order: $actual vs $expected" }
"PASS order/reentry/fault/session: $actual"
foreach ($n in 0,1,5,10,20) {
    foreach ($hostSide in $false,$true) {
        $old = $before.Measure($n,$hostSide)
        $new = $after.Measure($n,$hostSide)
        "lines=$n host=$hostSide allocated bytes/4096: $old -> $new"
        if ($new -ge $old) { throw 'Expected fewer allocations' }
    }
}
