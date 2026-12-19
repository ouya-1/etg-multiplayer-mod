#requires -Version 7
function Resolve-EtgmSrc([string]$srcRoot, [string]$fileName) {
    $direct = Join-Path $srcRoot $fileName
    if (Test-Path -LiteralPath $direct -PathType Leaf) { return $direct }
    $found = @(Get-ChildItem -LiteralPath $srcRoot -File -Recurse -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($found.Count -ne 1) { throw "Expected one $fileName under $srcRoot, found $($found.Count)" }
    return $found[0].FullName
}

$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../../..')
$file = 'EtgMultiplayerEnemyExplosionVisuals.cs'
$before = git -C $root show "727ea1bb:src/$file"
if ($LASTEXITCODE) { throw 'Missing 727ea1bb explosion source' }
$code = @'
using System;
using System.Collections.Generic;
class Compare {
    public static void Main() {
        string a = new Before().Trace(), b = new After().Trace();
        if (a != b) throw new Exception(a + " != " + b);
        Console.WriteLine(a);
        foreach (int count in new int[] { 0, 1, 16, 128 }) {
            long x = new Before().Measure(count), y = new After().Measure(count);
            Console.WriteLine("4096 sweeps, views={0}: {1} -> {2} B", count, x, y);
            if (count == 0 ? y > x : y >= x) throw new Exception("Allocation regression");
        }
    }
}
'@
$fixture = @'
    class ExplosionView {
        public uint id;
        public bool soundPending;
        public int roomX, roomY, soundFrame;
        public object go = new object();
        public float expires = 10f;
    }
    class Room {
        public Room area, basePosition;
        public int x, y;
        public Room() { area = basePosition = this; }
    }
    Room room = new Room();
    static class Time { public const int frameCount = 9; }
    static class BraveTime { public const float ScaledTimeSinceStartup = 1f; }
    bool IsClient = true, sessionStarted = true, fail;
    long explosionSoundErrors;
    int visits;
    string trace = "";
    bool CanCreateEnemyDummies() {
        visits++;
        if (fail) throw new ApplicationException();
        return true;
    }
    void LogBoth(string s) { trace += "log;"; }
    void DestroyExplosionView(uint id) {
        trace += "drop" + id + ";";
        explosionViews.Remove(id);
    }
    void PresentNativeExplosionDefaultSound(ExplosionView v) {
        if (v.soundPending || v.soundFrame != 9) throw new Exception("sound order");
        trace += "play" + v.id + ";";
        if (v.id == 1) {
            explosionViews.Add(3, new ExplosionView { id=3, soundPending=true });
            Sweep();
        }
        if (v.id == 2) throw new InvalidOperationException();
    }
    public string Trace() {
        Sweep();
        explosionViews.Add(1, new ExplosionView { id=1, soundPending=true });
        explosionViews.Add(2, new ExplosionView { id=2, soundPending=true });
        Sweep();
        if (visits != 5 || explosionSoundErrors != 1 || trace != "play1;play2;log;play3;")
            throw new Exception("Nested sweep: " + trace);
        fail = true;
        try { Sweep(); throw new Exception("Exception swallowed"); }
        catch (ApplicationException) { fail = false; }
        explosionViews.Clear();
        explosionViews.Add(4, new ExplosionView { id=4, expires=1, soundPending=true });
        explosionViews.Add(5, new ExplosionView { roomX=1 });
        explosionViews.Add(6, new ExplosionView { go=null });
        explosionViews.Add(7, new ExplosionView());
        Sweep();
        if (explosionViews.Count != 1 || !explosionViews.ContainsKey(7)) throw new Exception("Retirement");
        sessionStarted = false;
        Sweep();
        if (explosionViews.Count != 0) throw new Exception("Session");
        return trace + visits;
    }
    public long Measure(int n) {
        for (uint i=0; i<n; i++) explosionViews.Add(i, new ExplosionView());
        for (int i=0; i<128; i++) Sweep();
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i=0; i<4096; i++) Sweep();
        long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
        if (visits != n * 4224 || explosionViews.Count != n) throw new Exception("Sweep skipped");
        return bytes;
    }
'@
foreach ($variant in 'Before','After') {
    $source = if ($variant -eq 'Before') { $before -join "`n" } else { [IO.File]::ReadAllText((Resolve-EtgmSrc (Join-Path $root 'src') $file)) }
    $code += "`nclass $variant {`n" + $fixture + "`n"
    $fields = @('explosionViews')
    if ($variant -eq 'After') { $fields += 'explosionViewIdsScratch' }
    $storage = if ($variant -eq 'Before') { $source } else {
        [IO.File]::ReadAllText((Resolve-EtgmSrc (Join-Path $root 'src') 'EtgMultiplayerNativeExplosionCapture.cs'))
    }
    foreach ($field in $fields) {
        $line = @($storage -split '\r?\n' | Where-Object { $_ -cmatch "^        private .* $field( = .*|);" })
        if ($line.Count -ne 1) { throw "Missing or ambiguous $field" }
        $declaration = if ($variant -eq 'After') { $line[0].Replace('EnemyExplosionVisuals.ExplosionView','ExplosionView') } else { $line[0] }
        $code += $declaration + "`n"
    }
    if ($variant -eq 'After') {
        $code += 'After host { get { return this; } } bool SessionStarted { get { return sessionStarted; } }
            void PresentNativeExplosionDefaultSound(ExplosionView view, ref long errors) { PresentNativeExplosionDefaultSound(view); }'
    }
    # Extract the actual sweep after pending drain; stand in for Unity room lookup.
    $start = $source.IndexOf('if (explosionViews.Count == 0) return;')
    $loop = $source.IndexOf('Dungeonator.RoomHandler room =', $start)
    $end = $source.IndexOf('private void PresentNativeExplosionDefaultSound(', $loop)
    $code += "void Sweep() {`n" + $source.Substring($start, $source.IndexOf('PlayerController player =', $start) - $start)
    $code += $source.Substring($source.IndexOf("`n", $loop), $end - $source.IndexOf("`n", $loop)) + "}`n"
}
$out = New-Item -ItemType Directory -Path (Join-Path $env:TEMP ('explosion-2312-' + [guid]::NewGuid()))
$cs = Join-Path $out.FullName 'Compare.cs'
$exe = Join-Path $out.FullName 'Compare.exe'
[IO.File]::WriteAllText($cs, $code, [Text.UTF8Encoding]::new($true))
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $csc /nologo /optimize+ /langversion:5 /nowarn:0649,0414,0169 "/out:$exe" $cs
if ($LASTEXITCODE) { throw 'Compile failed' }
& $exe
if ($LASTEXITCODE) { throw 'Comparison failed' }
