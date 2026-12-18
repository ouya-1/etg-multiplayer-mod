#requires -Version 7
# Offline probe: compile the actual capture/scan paths with game and transport stubs.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$source = & (Join-Path $PSScriptRoot '../../../tools/extract_product_members.ps1') -Source (Join-Path $PSScriptRoot '../../../src') -Domain Projectiles
function Slice([string]$from, [string]$to) {
    $i = $source.IndexOf($from, [StringComparison]::Ordinal)
    if ($i -lt 0) { throw "Missing $from" }
    $j = $source.IndexOf($to, $i + $from.Length, [StringComparison]::Ordinal)
    if ($j -lt 0) { throw "Missing $to" }
    $source.Substring($i, $j-$i)
}
$members = @(
    Slice 'private readonly HashSet<string> unknownProjectileTemplates' '// Reused by the per-tick'
    Slice 'private readonly HashSet<Projectile> unresolvedEnemyProjectiles' 'private Action<Projectile> cached'
    Slice 'private void CaptureEnemyProjectile(' 'private void RegisterHostProjectile('
) -join [Environment]::NewLine
$pool = Slice 'if (Instance.unresolvedEnemyProjectiles.Count' 'uint id;'
$destroy = Slice 'unresolvedEnemyProjectiles.Remove(projectile);' 'if (!watchedProjectiles.Remove(projectile))'
$reset = Slice 'unresolvedEnemyProjectiles.Clear();' 'ClearMeduziProjectileVisuals();'
$scan = Slice 'birthGroupScanCapture = true;' 'scratchRemovedProjectiles.Clear();'
$fixture = @"
using System;
using System.Collections.Generic;
class Probe {
    $members
    static class Time { public static int frameCount; }
    static class StaticReferenceManager {
        public static readonly List<Projectile> Shots = new List<Projectile>();
        public static readonly System.Collections.ObjectModel.ReadOnlyCollection<Projectile> AllProjectiles = Shots.AsReadOnly();
    }
    class BeamController {}
    class Sprite { public object Collection; public int spriteId; }
    class GameObject {
        public bool activeInHierarchy = true;
        public Projectile prefab;
        public T GetComponent<T>() where T:class { bankHits++; return prefab as T; }
    }
    class Projectile {
        public string name;
        public Sprite sprite;
        public object Owner;
        public AIActor Shooter;
        public GameObject gameObject = new GameObject();
        public T GetComponent<T>() where T:class { beamChecks++; return null; }
    }
    class Gun {}
    class NetworkProjectile { public byte kind,module,variant; public ushort template; }
    class Entry { public GameObject BulletObject = new GameObject(); }
    class AIBulletBank { public List<Entry> Bullets = new List<Entry>(); }
    class AIActor {
        public AIActor aiActor,aiShooter;
        public object CompanionOwner;
        public string EnemyGuid { get { guidReads++; return "enemy"; } }
        public Gun CurrentGun = new Gun();
        public AIBulletBank bulletBank = new AIBulletBank();
    }
    static int bankHits,gunHits,beamChecks,guidReads,logs;
    bool birthGroupScanCapture;
    Dictionary<Projectile,int> hostProjectileIds = new Dictionary<Projectile,int>(),
        remoteProjectileIds = new Dictionary<Projectile,int>(), localPlayerShots = new Dictionary<Projectile,int>();
    bool TryFindEnemyActor(AIActor a,out int id) { id=1; return true; }
    NetworkProjectile DescribeGunShot(Gun g,Projectile p,int mode,bool flag) { gunHits++; return null; }
    void RegisterHostProjectile(Projectile p,int owner,byte kind,ushort template,byte module,byte variant) {
        hostProjectileIds.Add(p,owner);
    }
    void LogBoth(string s) { logs++; }
    void Reuse(Projectile __instance) { Probe Instance=this; $pool }
    void Destroy(Projectile projectile) { $destroy }
    void ClearFloor() { $reset }
    // The tick slice includes the closing brace of the timer guard.
    void Scan() { { $scan }
    static void Check(bool ok,string message) { if(!ok) throw new Exception(message); }
    void Run() {
        AIActor a = new AIActor();
        a.aiShooter = a;
        Entry e = new Entry();
        e.BulletObject.prefab = new Projectile { name="known" };
        a.bulletBank.Bullets.Add(e);
        List<Projectile> shots = StaticReferenceManager.Shots;
        for(int i=0;i<600;i++) shots.Add(new Projectile { Owner=a,name="miss"+i });
        shots.Add(new Projectile { Owner=a,name="known(Clone)001" });
        Scan(); Scan();
        Check(bankHits==64 && gunHits==64 && !birthGroupScanCapture,"same-frame lookup budget");
        Projectile immediate = new Projectile { Owner=a,name="known" };
        CaptureEnemyProjectile(immediate);
        Check(hostProjectileIds.ContainsKey(immediate),"synchronous capture was throttled");
        for(int i=0;i<30;i++) { Time.frameCount++; Scan(); }
        Check(hostProjectileIds.ContainsKey(shots[600]),"tail starved");
        Check(unresolvedEnemyProjectiles.Count==600 && bankHits==1202 && gunHits==1200,"one miss per spawn");
        Check(logs==20 && guidReads==20,"constructed keys after cap");
        int before=beamChecks;
        Time.frameCount++; Scan(); Scan();
        Check(enemyRescanVisits==256 && beamChecks==before,"visit budget or cached fast path");
        Projectile last=shots[599];
        Destroy(last);
        Check(!unresolvedEnemyProjectiles.Contains(last),"unwatched destroy");
        CaptureEnemyProjectile(last);
        Check(gunHits==1202 && guidReads==20,"second spawn or diagnostic cap");
        for(int i=0;i<500;i++) { Time.frameCount++; Scan(); Reuse(last); CaptureEnemyProjectile(last); }
        long start=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<6000;i++) { Time.frameCount++; Scan(); Reuse(last); CaptureEnemyProjectile(last); }
        long allocated=GC.GetAllocatedBytesForCurrentThread()-start;
        Console.WriteLine("600 misses; 32 lookups / 256 visits per frame; 6000 warm scans + reuse/miss: {0} B",allocated);
        Check(allocated==0 && gunHits==14202 && bankHits==14204 && guidReads==20,"warm allocation or repeated lookup");
        Reuse(last);
        last.name="known";
        CaptureEnemyProjectile(last);
        Check(hostProjectileIds.ContainsKey(last),"pool reuse");
        ClearFloor();
        Check(unresolvedEnemyProjectiles.Count==0 && enemyRescanCursor==0 && enemyRescanVisits==0,"floor cleanup");
        Console.WriteLine("PASS r39-c projectiles");
    }
    static void Main() { new Probe().Run(); }
}
"@
$fw = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$tmp = Join-Path ([IO.Path]::GetTempPath()) ('.r39-c-' + [guid]::NewGuid().ToString('N'))
$cs = Join-Path $tmp 'Probe.cs'
$exe = Join-Path $tmp 'Probe.exe'
$oldTmp,$oldTemp = $env:TMP,$env:TEMP
$null = New-Item -ItemType Directory -Path $tmp
try {
    $env:TMP=$env:TEMP=$tmp
    [IO.File]::WriteAllText($cs,$fixture)
    & "$fw\csc.exe" /nologo /noconfig /langversion:5 /optimize+ /codepage:65001 /nowarn:0649 "/r:$fw\System.dll" "/r:$fw\System.Core.dll" "/out:$exe" $cs
    if ($LASTEXITCODE) { throw "Compile failed: $LASTEXITCODE" }
    & $exe
    if ($LASTEXITCODE) { throw "Probe failed: $LASTEXITCODE" }
} finally {
    $env:TMP,$env:TEMP=$oldTmp,$oldTemp
    [IO.File]::Delete($exe)
    [IO.File]::Delete($cs)
    [IO.Directory]::Delete($tmp,$false)
}
