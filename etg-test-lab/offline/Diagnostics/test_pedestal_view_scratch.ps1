# PowerShell 7; standalone host-runtime comparison, not a Unity profiler.
function Resolve-EtgmSrc([string]$root, [string]$fileName) {
    $dir = Join-Path $root 'src'
    $files = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($files.Count -ne 1) { throw "Expected one $fileName under $dir, found $($files.Count)" }
    return $files[0].FullName
}

$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../../..')
$file = 'EtgMultiplayerPedestal.cs'
$old = git -C $root show "c3be8936:src/$file"
if ($LASTEXITCODE -ne 0) { throw 'Missing baseline c3be8936' }
$new = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc $root $file)
function Extract([string]$source) {
    $m = [regex]::Match($source, '(?ms)^        private void TickPedestalViews\(\).*?^        \}')
    if (!$m.Success) { throw 'TickPedestalViews not found' }
    $m.Value
}
$before = Extract ($old -join [Environment]::NewLine)
$after = Extract $new
$field = [regex]::Match($new,'private List<NetPickup> pedestalViewScratch;').Value
if (!$field) { throw 'Missing scratch field' }
$template = @'
public class MODEL {
    class NetPickup {
        public int id, pedestalVariant;
        public object pedestal;
        public bool claimed;
        public Guid owner;
    }
    class Time { public static float unscaledTime; }
    readonly Dictionary<int,NetPickup> netPickupsById = new Dictionary<int,NetPickup>();
    readonly Guid participantId = new Guid(1,0,0,new byte[8]);
    bool allowed = true, ClientRecoveryBlocked = false;
    bool CanCreateEnemyDummies() { return allowed; }
    float pedestalViewAt;
    int pedestalViewCursor;
    FIELD
    METHOD
    readonly List<int> calls = new List<int>();
    int mode;
    bool EnsurePedestalView(NetPickup e) {
        calls.Add(e.id);
        int action = mode;
        mode = 0;
        if (action == 1) {
            netPickupsById.Clear();
            Put(99);
            Time.unscaledTime += 1;
            TickPedestalViews();
        }
        if (action == 2) throw new InvalidOperationException("callback");
        return false;
    }
    NetPickup Put(int i) {
        NetPickup e = new NetPickup { id = i, pedestalVariant = 1 };
        netPickupsById.Add(i,e);
        return e;
    }
    void Step() {
        Time.unscaledTime += 1;
        TickPedestalViews();
        Clean();
        calls.Add(-1000 - pedestalViewCursor);
    }
    void Clean() { CHECK }
    public string Run() {
        Time.unscaledTime = 0;
        Step();
        Put(1).pedestalVariant = 0;
        Put(2).claimed = true;
        Put(3).pedestal = new object();
        Put(4).owner = new Guid(2,0,0,new byte[8]);
        Put(5).owner = participantId;
        Put(6); Put(7);
        allowed = false; Step();
        allowed = true; ClientRecoveryBlocked = true; Step();
        ClientRecoveryBlocked = false; Step();
        Time.unscaledTime += 0.1f;
        TickPedestalViews();
        Step();
        mode = 1; Step();
        mode = 2;
        try { Step(); throw new Exception("exception swallowed"); }
        catch (InvalidOperationException ex) { if (ex.Message != "callback") throw; }
        Clean();
        Step();
        netPickupsById.Clear();
        pedestalViewCursor = 0;
        pedestalViewAt = 0;
        Step();
        for (int i=0;i<257;i++) Put(i);
        Step();
        return string.Join(",",calls);
    }
    public long Measure(int size,int rounds) {
        for (int i=0;i<size;i++) Put(i).claimed = true;
        for (int i=0;i<512;i++) { Time.unscaledTime += 1; TickPedestalViews(); }
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i=0;i<rounds;i++) { Time.unscaledTime += 1; TickPedestalViews(); }
        return GC.GetAllocatedBytesForCurrentThread() - start;
    }
}
'@
$clean = 'if (netPickupsById.Count > 0 && allowed && !ClientRecoveryBlocked && pedestalViewScratch == null) throw new Exception("missing scratch"); if (pedestalViewScratch != null && pedestalViewScratch.Count != 0) throw new Exception("retained entries");'
$a = $template.Replace('MODEL','PedestalBefore').Replace('FIELD','').Replace('METHOD',$before).Replace('CHECK','')
$b = $template.Replace('MODEL','PedestalAfter').Replace('FIELD',$field).Replace('METHOD',$after).Replace('CHECK',$clean)
Add-Type -TypeDefinition ("using System; using System.Collections.Generic;" + $a + $b) -CompilerOptions '/langversion:5'
$x = [PedestalBefore]::new().Run()
$y = [PedestalAfter]::new().Run()
if ($x -cne $y) { throw "trace mismatch: $x vs $y" }
"Equivalent callback and cursor trace: $y"
foreach ($n in 1,32,256) {
    $rounds = 10000
    $baseline = [PedestalBefore]::new().Measure($n,$rounds)
    $candidate = [PedestalAfter]::new().Measure($n,$rounds)
    "entries=$n rounds=$rounds before=$baseline after=$candidate bytes"
    if ($candidate -ge $baseline) { throw 'Expected a steady-state allocation reduction' }
}
