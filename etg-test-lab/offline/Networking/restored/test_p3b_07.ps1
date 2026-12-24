#requires -Version 7.0
# C07: compare real lifecycle code to its pinned pre-wiring parent, then compile
# the actual binding, adapter and slot statements with counter-only native seams.
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../../../..')).Path
$unit = 'src/Runtime/EtgMultiplayerMod.cs'
$pinned = 'e578865074b07030837249718dc3a452758b1ff8'
$oldText = (& git --no-lazy-fetch -C $root show ($pinned + ':' + $unit)) -join [Environment]::NewLine
if ($LASTEXITCODE -ne 0) { throw 'Pinned C07 source missing' }
$opt = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Plugin([string]$text) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text,$opt)
    foreach ($d in $tree.GetDiagnostics()) { if ($d.Severity -eq 'Error') { throw "$d" } }
    $tree.GetRoot().Members[0].Members | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' } | Select-Object -First 1
}
function Read-Plugin($file) { Plugin ([IO.File]::ReadAllText((Join-Path $root $file))) }
function Member($type,[string]$name) {
    $found = @($type.Members | Where-Object { $_.Identifier.ValueText -ceq $name })
    if ($found.Count -ne 1) { throw "Expected one $name" }; $found[0]
}
function Tokens($node) { (@($node.DescendantTokens()).Text -join ' ') }
function Statement($source) { Tokens ([Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::ParseStatement($source)) }
function Once([string]$s,[string]$from,[string]$to) {
    if ($s.IndexOf($from,[StringComparison]::Ordinal) -lt 0 -or
        $s.IndexOf($from,[StringComparison]::Ordinal) -ne $s.LastIndexOf($from,[StringComparison]::Ordinal)) { throw "Nonunique anchor: $from" }
    $s.Replace($from,$to)
}

$old = Plugin $oldText
$now = Read-Plugin $unit
$session = Read-Plugin 'src/Session/EtgMultiplayerSession.cs'
$enemy = Read-Plugin 'src/Gameplay/Combat/EtgMultiplayerModEnemyLifecycle.cs'
$world = Read-Plugin 'src/World/EtgMultiplayerWorld.cs'
$bind = Statement 'EtgDomainRouteBinding.BindOnce(ref domainRoutes, CreateSessionCleanupRoute(), this, this);'
$tick = Statement 'domainRoutes.TickEnemy(dt);'
$destroyDirect = (@('ClearGhosts();','ClearEnemies();','ClearShadowPlayers();','stateCoalescer.Clear();') | ForEach-Object { Statement $_ }) -join ' '
$frozen = @('Awake','TryInstallStartupHook','InstallStartupCoreHooks','InstallStartupCombatHooks','InstallStartupRoomInteractionHooks',
    'InstallStartupPresentationHooks','InstallStartupRulesAndPickupHooks','InstallStartupProgressAndLifecycleHooks','Update',
    'FramePlan','TickFrameActors','LateUpdate','TickLateGameplay','OnApplicationQuit','OnDestroy')
$expect = @{}; $actual = @{}
foreach ($n in $frozen) { $expect[$n] = Tokens (Member $old $n); $actual[$n] = Tokens (Member $now $n) }
$log = Statement 'Log = Logger;'
$expect.Awake = Once $expect.Awake $log ($bind + ' ' + $log)
# Retain the independent pinned lifecycle and order while accounting for the
# two later VersionBadge receiver relocations.
$badgeBegin = Statement 'VersionBadge.BeginVersionBadgeIdentity(typeof(EtgMultiplayerPlugin).Assembly.Location);'
$badgeTick = Statement 'versionBadgeTailState.TickHudCorner();'
$expect.Awake = Once $expect.Awake (Statement 'BeginVersionBadgeIdentity(typeof(EtgMultiplayerPlugin).Assembly.Location);') $badgeBegin
$expect.Update = Once $expect.Update (Statement 'TickHudCorner();') $badgeTick
# #3305 adds one isolated Boss-room targeting hook before the existing target installer.
$targets = Statement 'try { InstallTargetHooks(h); } catch (Exception e) { LogBoth("Target hooks failed: " + e); }'
$bossRoom = Statement 'TryInstallStartupHook("InstallBossRoomTargetingHooks", () => InstallBossRoomTargetingHooks(h));'
$expect.InstallStartupCombatHooks = Once $expect.InstallStartupCombatHooks $targets ($bossRoom + ' ' + $targets)
$oldHunt = Statement 'TryInstallStartupHook("HuntProgressPostfix", () => h.Patch(AccessTools.Method(typeof(MonsterHuntProgress), "ProcessKill"), postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "HuntProgressPostfix")));'
$hunt = Statement 'TryInstallStartupHook("HuntKillTranspiler", () => h.Patch(AccessTools.Method(typeof(MonsterHuntProgress), "ProcessKill"), transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "HuntKillTranspiler")));'
$expect.InstallStartupProgressAndLifecycleHooks = Once $expect.InstallStartupProgressAndLifecycleHooks $oldHunt $hunt
if ((Tokens (Member $now 'InstallStartupProgressAndLifecycleHooks').Body.Statements[0]) -cne $hunt) { throw 'drift:HuntKillTranspiler' }
Write-Output 'Verified ProcessKill transpiler in the original first startup slot.'
$expect.TickFrameActors = Once $expect.TickFrameActors (Statement 'TickEnemySync(dt);') $tick
$destroy = Statement 'domainRoutes.Cleanup(EtgCleanupReason.Destroy);'
$expect.OnDestroy = Once $expect.OnDestroy $destroyDirect $destroy
$field = @($now.Members | Where-Object { $_.Declaration.Variables.Identifier.ValueText -ccontains 'domainRoutes' })
if ($field.Count -ne 1) { throw 'Expected one per-instance binding declaration' }
$expect.Field = 'private EtgDomainRouteBinding domainRoutes ;'
$actual.Field = Tokens $field[0]
foreach ($member in $now.Members) {
    if ($member -eq $field[0] -or $member.Identifier.ValueText -cin 'Awake','TickFrameActors','OnDestroy') { continue }
    if ($member.DescendantTokens().ValueText -ccontains 'domainRoutes') { throw 'Unexpected Mod binding use outside lifecycle slots' }
}
$cleanupType = Member $session 'SessionCleanupRoute'
# Require the same receiver at every step, not just the same method names.
$expect.DestroyAdapter = '{ owner . ' + $destroyDirect.Replace('; ','; owner . ') + ' }'
$actual.DestroyAdapter = Tokens (Member $cleanupType 'OnDestroy').Body
function Verify($candidate) {
    $drift = foreach ($key in $expect.Keys) { if ($expect[$key] -cne $candidate[$key]) { "drift:$key" } }
    if ($drift) { throw ($drift -join '; ') }
}
Verify $actual
function Negative($key,$from,$to) {
    $bad = $actual.Clone(); $bad[$key] = Once $bad[$key] $from $to
    try { Verify $bad } catch { if ($_.Exception.Message -ceq "drift:$key") { return }; throw }
    throw "Negative accepted: $key"
}
Negative InstallStartupCombatHooks ($bossRoom + ' ') ''
Negative Field 'private Etg' 'private static Etg'
Negative Awake $bind "$bind $bind"
Negative TickFrameActors $tick "$tick $tick"
Negative TickFrameActors $tick (Statement 'domainRoutes.TickEnemy(0f);')
$mark = Statement 'ghostMark = ProfileGhostBegin();'
Negative TickFrameActors "$mark $tick" "$tick $mark"
Negative OnDestroy $destroy "$destroy $destroyDirect"
Negative DestroyAdapter 'owner . ClearGhosts ( ) ; owner . ClearEnemies ( ) ;' 'owner . ClearEnemies ( ) ; owner . ClearGhosts ( ) ;'
Negative Awake $badgeBegin (Statement 'VersionBadge.BeginVersionBadgeIdentity(null);')
Negative Update $badgeTick (Statement 'VersionBadge.TickHudCorner();')
Write-Output "Pinned C#5 lifecycle: $($frozen.Count) unchanged/explicitly relocated members, 10 negatives"

$awakeSlot = (Member $now 'Awake').Body.Statements[0].ToString()
$statements = (Member $now 'TickFrameActors').Body.Statements
$slot = @(for ($i=0; $i -lt $statements.Count; $i++) { if ((Tokens $statements[$i]) -ceq $tick) { $i } })
if ($slot.Count -ne 1) { throw 'Expected one enemy slot' }
$i = $slot[0]
$tickSlot = @($statements[$i-1].ToString(),$statements[$i].ToString(),$statements[$i+1].ToString()) -join [Environment]::NewLine
$ds = (Member $now 'OnDestroy').Body.Statements
$destroySlot = @($ds | Where-Object { (Tokens $_) -ceq $destroy })
if ($destroySlot.Count -ne 1) { throw 'Expected one bound destroy segment' }
$enemyPort = @($enemy.Members | Where-Object { $_.ExplicitInterfaceSpecifier -and $_.ExplicitInterfaceSpecifier.Name.ToString() -ceq 'IEtgEnemyLifecycleRoute' })
$worldPort = @($world.Members | Where-Object { $_.ExplicitInterfaceSpecifier -and $_.ExplicitInterfaceSpecifier.Name.ToString() -ceq 'IEtgWorldPacketRoute' })
if ($enemyPort.Count -ne 4 -or $worldPort.Count -ne 4) { throw 'Missing explicit typed adapter' }
$harness = @"
using System;
namespace EtgMultiplayer {
internal struct PeerHandle {}
internal sealed class AIActor {}
internal sealed class EtgMultiplayerPlugin : IEtgEnemyLifecycleRoute, IEtgWorldPacketRoute {
    $($field[0].ToString())
    $((Member $session 'CreateSessionCleanupRoute').ToString())
    $($cleanupType.ToString())
    $($enemyPort -join [Environment]::NewLine)
    $($worldPort -join [Environment]::NewLine)
    void Cold() { $awakeSlot }
    void ActorSlot(float dt) { long ghostMark; $tickSlot }
    void DestroySlot() { $destroySlot }
    readonly byte[] packet = new byte[1];
    readonly float wantedDt;
    int begins, ticks, ends, cleanupStep, faultAt, packets;
    const int GhostProfileEnemies = 7;
    bool IsClient { get { return false; } }
    bool sessionStarted { get { return false; } }
    bool recoveryRuntimeEnabled { get { return false; } }
    void ClearClientLinkPresentation(string reason) { throw new Exception("wrong reason"); }
    void ResetCurrentClientForReconnect() { throw new Exception("wrong reason"); }
    void ResetUnstartedClientForRebind() { throw new Exception("wrong reason"); }
    void ResetMapTeleportPending() { throw new Exception("wrong reason"); }
    sealed class Coalescer {
        readonly EtgMultiplayerPlugin owner;
        internal Coalescer(EtgMultiplayerPlugin p) { owner=p; }
        internal void Clear() { owner.Step(4); }
    }
    readonly Coalescer stateCoalescer;
    EtgMultiplayerPlugin(float dt) { wantedDt=dt; stateCoalescer=new Coalescer(this); }
    static void Check(bool ok,string what) { if (!ok) throw new Exception(what); }
    void Step(int n) { Check(n==++cleanupStep,"destroy order"); if(n==faultAt) throw new ApplicationException("native"); }
    void ClearGhosts() { Step(1); } void ClearEnemies() { Step(2); } void ClearShadowPlayers() { Step(3); }
    long ProfileGhostBegin() { Check(begins==ends,"open bracket"); return ++begins; }
    void TickEnemySync(float dt) { Check(begins==++ticks && dt==wantedDt,"wrong tick owner/dt"); }
    void ProfileGhostPart(int tag,long mark) { Check(tag==7 && mark==ticks && ++ends==ticks,"close bracket"); }
    void OnEnemyEnabled(AIActor a) {} void HandleEnemySpawn(byte[] p) {} void HandleEnemyRemove(byte[] p) {}
    void SendWorldPacket(byte[] p,PeerHandle h) {} void HandleClientWorldPacket(byte[] p,PeerHandle h) {}
    void DispatchClientWorldPacket(byte[] p,PeerHandle h) {}
    bool BroadcastWorldPacket(byte[] p) { Check(object.ReferenceEquals(p,packet),"wrong world owner"); ++packets; return true; }
    static void Run() {
        var a=new EtgMultiplayerPlugin(.125f); var b=new EtgMultiplayerPlugin(.5f);
        a.Cold(); b.Cold(); var first=a.domainRoutes;
        Check(!object.ReferenceEquals(first,b.domainRoutes),"shared binding");
        try { a.Cold(); throw new Exception("duplicate bind accepted"); } catch(InvalidOperationException) {}
        Check(object.ReferenceEquals(first,a.domainRoutes),"replaced binding");
        a.ActorSlot(.125f); b.ActorSlot(.5f);
        Check(a.domainRoutes.BroadcastWorldPacket(a.packet) && a.packets==1 && b.packets==0,"world isolation A");
        Check(b.domainRoutes.BroadcastWorldPacket(b.packet) && a.packets==1 && b.packets==1,"world isolation B");
        for(int i=0;i<8192;++i) a.ActorSlot(.125f);
        GC.GetAllocatedBytesForCurrentThread();
        long start=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<100000;++i) a.ActorSlot(.125f);
        long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
        Check(bytes==0 && a.begins==108193 && a.ends==a.begins && b.ends==1,"warm dispatch");
        a.DestroySlot(); Check(a.cleanupStep==4 && b.cleanupStep==0,"wrong cleanup owner");
        b.DestroySlot();
        Check(b.cleanupStep==4 && a.cleanupStep==4,"bound cleanup equivalent, not an extra production pass");
        b.cleanupStep=0; b.faultAt=2;
        try { b.DestroySlot(); throw new Exception("native fault swallowed"); }
        catch(ApplicationException e) { Check(e.Message=="native" && b.cleanupStep==2 && a.cleanupStep==4,"adapter fault boundary"); }
        Console.WriteLine("Framework64 C#5: two cold bindings, native owner/order/fault isolation; 100000 warmed tick+profiler dispatches, "+bytes+" B.");
    }
    static int Main() { try { Run(); return 0; } catch(Exception e) { Console.Error.WriteLine(e); return 1; } }
}
}
"@
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
if (!(Test-Path -LiteralPath $csc -PathType Leaf)) { throw 'Framework64 C#5 compiler missing' }
$tmp = Join-Path ([IO.Path]::GetTempPath()) ('etg-c07-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $tmp -ErrorAction Stop
$cs = Join-Path $tmp 'Fixture.cs'; $exe = Join-Path $tmp 'Fixture.exe'
try {
    [IO.File]::WriteAllText($cs,$harness)
    & $csc /nologo /langversion:5 /optimize+ "/out:$exe" (Join-Path $root 'src/Runtime/EtgDomainRoutes.cs') $cs
    if ($LASTEXITCODE -ne 0) { throw "C07 Framework64 compile: $LASTEXITCODE" }
    & $exe
    if ($LASTEXITCODE -ne 0) { throw "C07 Framework64 runtime: $LASTEXITCODE" }
} finally {
    foreach ($f in $cs,$exe) { if (Test-Path -LiteralPath $f -PathType Leaf) { Remove-Item -LiteralPath $f -Force } }
    [IO.Directory]::Delete($tmp,$false)
}
