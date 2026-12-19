#requires -Version 7
# Offline probe: compile the actual capture/scan paths with game and transport stubs.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$combat = Join-Path $root 'src/Gameplay/Combat'
$native = [IO.File]::ReadAllText((Join-Path $combat 'EtgMultiplayerProjectileNativeCapture.cs'))
$tickHost = [IO.File]::ReadAllText((Join-Path $combat 'EtgMultiplayerProjectiles.cs'))
$state = [IO.File]::ReadAllText((Join-Path $combat 'EtgMultiplayerProjectilesState.cs'))
$birth=[IO.File]::ReadAllText((Join-Path $combat 'EtgMultiplayerProjectileBirthRuntime.cs'))
$ledger = [IO.File]::ReadAllText((Join-Path $combat 'EtgMultiplayerProjectileCaptureLedgerCore.cs'))
$bridge = [IO.File]::ReadAllText((Join-Path $combat 'EtgMultiplayerEnemyProjectileSpeed.cs'))
$policy = [IO.File]::ReadAllText((Join-Path $root 'src/Gameplay/ItemsAndOther/Weapons/EtgMultiplayerBirthGroupPolicy.cs'))
$refs = @([Microsoft.CodeAnalysis.SyntaxTree].Assembly.Location,[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree].Assembly.Location)
$refs += @(Get-ChildItem -LiteralPath (Join-Path $PSHOME 'ref') -Filter '*.dll' -File | ForEach-Object FullName)
Add-Type -ReferencedAssemblies $refs -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class R39FloorProjection
{
    static TypeDeclarationSyntax Owner(string source,string name)
    {
        var root=CSharpSyntaxTree.ParseText(source,new CSharpParseOptions(LanguageVersion.CSharp5)).GetRoot();
        return root.DescendantNodes().OfType<NamespaceDeclarationSyntax>().Single(n=>n.Name.ToString()=="EtgMultiplayer")
            .Members.OfType<TypeDeclarationSyntax>().Single(t=>t.Identifier.ValueText==name);
    }
    static MethodDeclarationSyntax Method(TypeDeclarationSyntax owner,string name)
    {
        return owner.Members.OfType<MethodDeclarationSyntax>().Single(m=>m.Identifier.ValueText==name);
    }
    static MemberDeclarationSyntax Member(TypeDeclarationSyntax owner,string name)
    {
        return owner.Members.Single(m=>(m is MethodDeclarationSyntax && ((MethodDeclarationSyntax)m).Identifier.ValueText==name) ||
            (m is PropertyDeclarationSyntax && ((PropertyDeclarationSyntax)m).Identifier.ValueText==name) ||
            (m is FieldDeclarationSyntax && ((FieldDeclarationSyntax)m).Declaration.Variables.Any(v=>v.Identifier.ValueText==name)));
    }
    static string Flat(SyntaxNode n) { return string.Concat(n.DescendantTokens().Select(t=>t.Text)); }
    static MethodDeclarationSyntax Keep(MethodDeclarationSyntax m,string name,IEnumerable<StatementSyntax> statements)
    {
        return m.WithIdentifier(SyntaxFactory.Identifier(name)).WithBody(m.Body.WithStatements(SyntaxFactory.List(statements)));
    }
    public static string[] Build(string tick,string bridge,string runtime,string state)
    {
        var plugin=Owner(tick,"EtgMultiplayerPlugin");
        var floor=Method(plugin,"ClearProjectileState");
        var entries=floor.Body.Statements;
        var first=entries.OfType<ExpressionStatementSyntax>().Single(e=>Flat(e)=="projectilesState.unresolvedEnemyProjectiles.Clear();");
        var call=entries.OfType<ExpressionStatementSyntax>().Single(e=>Flat(e)=="ClearBirthGroupState();");
        var start=entries.IndexOf(first); var end=entries.IndexOf(call);
        if(start>=end || Flat(entries[start+1])!="projectilesState.ResetEnemyRescan();") throw new Exception("unexpected floor cleanup anchors");
        var region=entries.Skip(start).Take(end-start+1).ToArray();

        var bridgeOwner=Owner(bridge,"EtgMultiplayerPlugin");
        var forward=Method(bridgeOwner,"ClearBirthGroupState");
        var endpoint=forward.Body.Statements.OfType<ExpressionStatementSyntax>().Single();
        if(Flat(endpoint)!="ProjectileBirthGroupFlow.ClearBirthGroupState(newProjectileBirthHost(this));") throw new Exception("unexpected birth cleanup forwarder");
        var port=bridgeOwner.Members.OfType<StructDeclarationSyntax>().Single(t=>t.Identifier.ValueText=="ProjectileBirthHost");
        var projectedPort=port.WithMembers(SyntaxFactory.List(new[]{
            Member(port,"owner"),port.Members.OfType<ConstructorDeclarationSyntax>().Single(),Member(port,"State")}));
        var flow=Owner(runtime,"ProjectileBirthGroupFlow");
        var clear=Method(flow,"ClearBirthGroupState");
        var cacheClear=clear.Body.Statements.OfType<ExpressionStatementSyntax>()
            .Single(x=>Flat(x)=="projectilesState.bankProjectileComponents.Clear();");
        if(clear.Body.Statements.IndexOf(cacheClear)<1) throw new Exception("expected bank cache invalidation inside birth reset");

        var stateOwner=Owner(state,"EtgMultiplayerProjectilesState");
        var names=new HashSet<string>(region.Concat(clear.Body.Statements).SelectMany(x=>x.DescendantNodesAndSelf())
            .OfType<MemberAccessExpressionSyntax>().Where(x=>Flat(x.Expression)=="projectilesState").Select(x=>x.Name.Identifier.ValueText));
        names.UnionWith(new[]{"unknownProjectileTemplates","projectileRescan","BeginEnemyRescan","TakeEnemyRescanIndex","RecordEnemyRescanVisit",
            "RecordEnemyRescanLookup","captureLedger","hostProjectileIds","remoteProjectileIds","unresolvedEnemyProjectiles"});
        var stateMembers=stateOwner.Members.Where(m=>m is FieldDeclarationSyntax && ((FieldDeclarationSyntax)m).Declaration.Variables
              .Any(v=>names.Contains(v.Identifier.ValueText)) || m is MethodDeclarationSyntax && names.Contains(((MethodDeclarationSyntax)m).Identifier.ValueText)
              || m is ClassDeclarationSyntax && ((ClassDeclarationSyntax)m).Identifier.ValueText=="ProjectileRescanCore").ToArray();
        if(names.Any(n=>!stateMembers.Contains(Member(stateOwner,n)))) throw new Exception("missing projected real state member");
        var bridgeWithoutForward=Keep(forward,"ClearBirthGroupStateWithoutForward",forward.Body.Statements.Remove(endpoint));
        var forwardCall=(InvocationExpressionSyntax)call.Expression;
        var floorWithBrokenBridge=call.ReplaceNode(forwardCall.Expression,SyntaxFactory.IdentifierName("ClearBirthGroupStateWithoutForward"));

        return new[]{
            Member(plugin,"projectilesState") + "\n" + Member(plugin,"ProjectileRecordSize") + "\n" +
            Member(plugin,"birthGroupOff") + "\n" + Method(plugin,"ResetFloorProjectileList") + "\n" +
            plugin.Members.OfType<ClassDeclarationSyntax>().Single(t=>t.Identifier.ValueText=="BirthBatchMember") + "\n" +
            Keep(floor,"ClearProjectileState",region) + "\n" + forward + "\n" + projectedPort + "\n" +
            Keep(floor,"ClearProjectileStateWithoutBirthCall",region.Where(x=>x!=call)) + "\n" + bridgeWithoutForward + "\n" +
            Keep(floor,"ClearProjectileStateWithBrokenForward",region.Select(x=>x==call?floorWithBrokenBridge:x)),
            string.Join("\n",stateMembers.Select(m=>m.ToString()).ToArray()),
            clear.ToString()
        };
    }
}
'@
$floor = [R39FloorProjection]::Build($tickHost,$bridge,$birth,$state)
function Slice([string]$source,[string]$from,[string]$to) {
    $i = $source.IndexOf($from,[StringComparison]::Ordinal)
    if ($i -lt 0) { throw "Missing $from" }
    $j = $source.IndexOf($to,$i+$from.Length,[StringComparison]::Ordinal)
    if ($j -lt 0) { throw "Missing $to" }
    $source.Substring($i,$j-$i)
}
function One([string]$source,[string]$pattern) {
    $hit=[regex]::Matches($source,'(?ms)'+$pattern)
    if ($hit.Count -ne 1) { throw "Expected one actual owner member: $pattern" }
    $hit[0].Value
}
$members = @(
    One $native '^        private Projectile BankProjectileComponent\(GameObject prefab\).*?^        \}'
    Slice $native 'private void CaptureEnemyProjectile(' 'private void RegisterHostProjectile('
    $floor[0]
) -join [Environment]::NewLine
$captureLedger = @(
    One $ledger '^        private bool birthGroupScanCapture, birthGroupLastCreateDeferred;'
    One $ledger '^        private AIBulletBank inspectedBank;'
    One $ledger '^        private ForgeHammerController bankHammer;'
    One $ledger '^        private BossStatuesController bankStatue;'
    One $ledger '^        private int plainRemoveFrame = -1;'
    One $ledger '^        private long birthGroupLateCaptures, birthGroupPrepareFailures;'
    foreach ($name in 'Scanning','BeginScan','EndScan','ResetRemoveBatch','ResetPrepareFailures','ResetLateCaptures') {
        One $ledger ('^        internal [^\r\n]+\b' + $name + '\b[^\r\n]+')
    }
    One $ledger '^        internal void ClearBank\(\).*?^        \}'
    One $ledger '^        internal void ResetBirthFlags\(\).*?^        \}'
) -join [Environment]::NewLine
$pool = Slice $native 'if (Instance.projectilesState.unresolvedEnemyProjectiles.Count' 'uint id;'
$destroy = Slice $native 'projectilesState.unresolvedEnemyProjectiles.Remove(projectile);' 'if (!projectilesState.watchedProjectiles.Remove(projectile))'
$scan = Slice $tickHost 'projectilesState.captureLedger.BeginScan();' 'projectilesState.scratchRemovedProjectiles.Clear();'
$scan=$scan.Substring(0,$scan.LastIndexOf('}',[StringComparison]::Ordinal))
$fixture = @"
using System;
using System.Collections.Generic;
namespace EtgMultiplayer {
using BirthHost = EtgMultiplayer.EtgMultiplayerPlugin.ProjectileBirthHost;
using NetworkProjectile = EtgMultiplayer.EtgMultiplayerPlugin.NetworkProjectile;
using GameObject = EtgMultiplayer.EtgMultiplayerPlugin.GameObject;
using Projectile = EtgMultiplayer.EtgMultiplayerPlugin.Projectile;
using AIActor = EtgMultiplayer.EtgMultiplayerPlugin.AIActor;
using AIBulletBank = EtgMultiplayer.EtgMultiplayerPlugin.AIBulletBank;
using Time = EtgMultiplayer.EtgMultiplayerPlugin.Time;
internal sealed class EtgMultiplayerProjectilesState {
    $($floor[1])
    internal int RescanValue(string name) { return (int)typeof(ProjectileRescanCore).GetField(name,System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).GetValue(projectileRescan); }
}
internal sealed class ProjectileCaptureLedgerCore {
    $captureLedger
}
internal sealed class ForgeHammerController {}
internal sealed class BossStatuesController {}
internal static class ProjectileBirthGroupFlow {
    $($floor[2])
    // Native prepared-object retirement is outside the cache probe. Never pretend to execute it.
    static void AbandonPreparedProjectile(BirthHost host,NetworkProjectile state,bool destroy) { throw new Exception("unexpected native prepared projectile"); }
}
class EtgMultiplayerPlugin {
    $members
    internal sealed class PreparedHideState {}
    // Sinks for unrelated presentation/resource operations in the contiguous floor slice.
    readonly Dictionary<object,object> loopCache=new Dictionary<object,object>();
    long hostLoopAnimSuppressedResends;
    void ClearMeduziProjectileVisuals() {}
    void ClearHostReflectionFlags(Projectile projectile) {}
    void ClearEnemyResourcePrefabCache() {}
    internal static class Time { public static int frameCount; public static float unscaledTime; }
    static class StaticReferenceManager {
        public static readonly List<Projectile> Shots = new List<Projectile>();
        public static readonly System.Collections.ObjectModel.ReadOnlyCollection<Projectile> AllProjectiles = Shots.AsReadOnly();
    }
    class BeamController {}
    internal class Sprite { public object Collection; public int spriteId; }
    internal class GameObject {
        public bool activeInHierarchy = true;
        public Projectile prefab;
        public T GetComponent<T>() where T:class { bankHits++; return prefab as T; }
    }
    internal class Projectile {
        string storedName;
        public string name { get { nameReads++; return storedName; } set { storedName=value; } }
        public bool destroyed;
        public static bool operator ==(Projectile a,Projectile b) {
            if(ReferenceEquals(a,b))return true;
            return ReferenceEquals(a,null) ? b.destroyed : ReferenceEquals(b,null) && a.destroyed;
        }
        public static bool operator !=(Projectile a,Projectile b) { return !(a==b); }
        public override bool Equals(object other){return ReferenceEquals(this,other);}
        public override int GetHashCode(){return base.GetHashCode();}
        public Sprite sprite;
        public object Owner;
        public AIActor Shooter;
        public GameObject gameObject = new GameObject();
        public T GetComponent<T>() where T:class { beamChecks++; return null; }
    }
    internal class Gun {}
    internal class NetworkProjectile { public byte kind,module,variant; public ushort template; public uint birthGroupKey; public bool birthBatchPending; }
    internal class Entry { public GameObject BulletObject = new GameObject(); }
    internal class AIBulletBank { public List<Entry> Bullets = new List<Entry>(); }
    internal class AIActor {
        public AIActor aiActor,aiShooter;
        public object CompanionOwner;
        public string EnemyGuid { get { guidReads++; return "enemy"; } }
        public Gun CurrentGun = new Gun();
        public AIBulletBank bulletBank = new AIBulletBank();
    }
    static int bankHits,nameReads,gunHits,beamChecks,guidReads,logs;
    readonly Dictionary<Projectile,int> localPlayerShots=new Dictionary<Projectile,int>();
    bool TryFindEnemyActor(AIActor a,out int id) { id=1; return true; }
    NetworkProjectile DescribeGunShot(Gun g,Projectile p,int mode,bool flag) { gunHits++; return null; }
    void RegisterHostProjectile(Projectile p,int owner,byte kind,ushort template,byte module,byte variant) {
        projectilesState.hostProjectileIds.Add(p,(uint)owner);
    }
    void LogBoth(string s) { logs++; }
    void Reuse(Projectile __instance) { EtgMultiplayerPlugin Instance=this; $pool }
    void Destroy(Projectile projectile) { $destroy }
    void Scan() { $scan }
    static int checks;
    static void Check(bool ok,string message) { if(!ok) throw new Exception(message); checks++; }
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
        Check(bankHits==1 && nameReads==148 && gunHits==64 && !projectilesState.captureLedger.Scanning,"same-frame lookup budget");
        Projectile immediate = new Projectile { Owner=a,name="known" };
        CaptureEnemyProjectile(immediate);
        Check(projectilesState.hostProjectileIds.ContainsKey(immediate),"synchronous capture was throttled");
        for(int i=0;i<30;i++) { Time.frameCount++; Scan(); }
        Check(projectilesState.hostProjectileIds.ContainsKey(shots[600]),"tail starved");
        Check(projectilesState.unresolvedEnemyProjectiles.Count==600 && bankHits==1 && nameReads==2424 && gunHits==1200,"one miss per spawn");
        Check(logs==20 && guidReads==20,"constructed keys after cap");
        int before=beamChecks;
        Time.frameCount++; Scan(); Scan();
        Check(projectilesState.RescanValue("enemyRescanVisits")==256 && beamChecks==before,"visit budget or cached fast path");
        Projectile last=shots[599];
        Destroy(last);
        Check(!projectilesState.unresolvedEnemyProjectiles.Contains(last),"unwatched destroy");
        CaptureEnemyProjectile(last);
        Check(gunHits==1202 && guidReads==20,"second spawn or diagnostic cap");
        for(int i=0;i<500;i++) { Time.frameCount++; Scan(); Reuse(last); CaptureEnemyProjectile(last); }
        long start=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<6000;i++) { Time.frameCount++; Scan(); Reuse(last); CaptureEnemyProjectile(last); }
        long allocated=GC.GetAllocatedBytesForCurrentThread()-start;
        Console.WriteLine("600 misses; 32 lookups / 256 visits per frame; 6000 warm scans + reuse/miss: {0} B",allocated);
        Check(allocated==0 && gunHits==14202 && bankHits==1 && nameReads==28428 && guidReads==20,"warm allocation or repeated lookup");
        Reuse(last);
        last.name="known";
        CaptureEnemyProjectile(last);
        Check(projectilesState.hostProjectileIds.ContainsKey(last),"pool reuse");
        ClearProjectileState();
        Check(projectilesState.unresolvedEnemyProjectiles.Count==0 && projectilesState.RescanValue("enemyRescanCursor")==0 && projectilesState.RescanValue("enemyRescanVisits")==0,"floor cleanup");
        Check(projectilesState.bankProjectileComponents.Count==0,"floor invalidates the real bank cache");
        CacheCases();
        Console.WriteLine("PASS r39-c projectiles checks={0}",checks);
    }
    static void CacheCases(){
        var first=new EtgMultiplayerPlugin();var second=new EtgMultiplayerPlugin();
        var old=new Projectile();var prefab=new GameObject{prefab=old};
        int before=bankHits;
        Check(first.BankProjectileComponent(prefab)==old && first.BankProjectileComponent(prefab)==old && bankHits==before+1,"cache hit avoids Unity lookup");
        Check(second.BankProjectileComponent(prefab)==old && bankHits==before+2,"per-instance cache");
        old.destroyed=true;var replacement=new Projectile();prefab.prefab=replacement;
        Check(first.BankProjectileComponent(prefab)==replacement && bankHits==before+3,"destroyed Unity component is re-resolved");
        for(int i=1;i<512;i++)first.BankProjectileComponent(new GameObject{prefab=new Projectile()});
        Check(first.projectilesState.bankProjectileComponents.Count==512 && second.projectilesState.bankProjectileComponents.Count==1,"bounded cache independent");
        var blank=new GameObject(); int miss=bankHits;
        Check(first.BankProjectileComponent(blank)==null && first.BankProjectileComponent(blank)==null &&
            bankHits==miss+2 && first.projectilesState.bankProjectileComponents.Count==512,"null component is not cached or evicted");
        first.BankProjectileComponent(new GameObject{prefab=new Projectile()});
        Check(first.projectilesState.bankProjectileComponents.Count==1 && !first.projectilesState.bankProjectileComponents.ContainsKey(prefab),"513th live component clears prior window");
        var FloorPrefab=new GameObject{prefab=new Projectile()};
        var cached=first.BankProjectileComponent(FloorPrefab);
        var nextFloor=new Projectile(); FloorPrefab.prefab=nextFloor; int beforeFloor=bankHits;
        first.ClearProjectileState();
        Check(first.projectilesState.bankProjectileComponents.Count==0 && second.projectilesState.bankProjectileComponents.Count==1,"floor teardown affects only its owner");
        Check(first.BankProjectileComponent(FloorPrefab)==nextFloor && bankHits==beforeFloor+1,"same prefab is resolved again across real floor route");

        var noCall=new EtgMultiplayerPlugin(); var noForward=new EtgMultiplayerPlugin();
        var stalePrefab=new GameObject{prefab=cached};
        noCall.BankProjectileComponent(stalePrefab); noForward.BankProjectileComponent(stalePrefab);
        stalePrefab.prefab=nextFloor; beforeFloor=bankHits;
        noCall.ClearProjectileStateWithoutBirthCall();
        Check(noCall.projectilesState.bankProjectileComponents.Count==1 && noCall.BankProjectileComponent(stalePrefab)==cached
            && bankHits==beforeFloor,"remove actual Projectiles cleanup call: stale bank hit");
        noForward.ClearProjectileStateWithBrokenForward();
        Check(noForward.projectilesState.bankProjectileComponents.Count==1 && noForward.BankProjectileComponent(stalePrefab)==cached
            && bankHits==beforeFloor,"remove actual EnemyProjectileSpeed forwarder call: stale bank hit");
    }
    static int Main() { try { new EtgMultiplayerPlugin().Run(); return 0; } catch(Exception error) { Console.Error.WriteLine(error.Message); return 1; } }
}
}
"@ + [Environment]::NewLine + ($policy -replace '(?m)^using [^\r\n]+','')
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
