# P3B-03. Compile the production adapters and cleanup slices, not handwritten copies.
# Native endpoints are trace/fault seams. No game, sockets, saves or product DLLs.
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$src = Join-Path ((Join-Path $PSScriptRoot '../../..')) 'src'
function Unit($p) { [IO.File]::ReadAllText((Join-Path $src $p)) }
function Slice($text, $pattern) {
    $m = [regex]::Matches($text, $pattern)
    if ($m.Count -ne 1) { throw "Expected one source slice ($($m.Count)): $pattern" }
    $m[0].Groups['body'].Value
}
function Method($text, $name) {
    Slice $text ("(?ms)^(?<body>        private void " + $name + "\([^\r\n]*\)\r?\n        \{.*?^        \})")
}
$session = Unit 'Session/EtgMultiplayerSession.cs'
$life = Unit 'Session/EtgMultiplayerLifecycle.cs'
$heartbeat = Unit 'Session/EtgMultiplayerModNetworkHeartbeat.cs'
$reconnect = Unit 'Session/EtgMultiplayerReconnect.cs'
$floors = Unit 'World/EtgMultiplayerFloors.cs'
$mod = Unit 'Runtime/EtgMultiplayerMod.cs'
function Check-Slot($unit, $name, $reason, $before, $after, $direct) {
    $body = Slice $unit ("(?ms)^        private (?:void|bool) $name\([^\r\n]*\)\r?\n        \{(?<body>.*?)^        \}")
    $call = [regex]::Escape("domainRoutes.Cleanup(EtgCleanupReason.$reason);")
    if ([regex]::Matches($body,$call).Count -ne 1 -or $body -cmatch $direct -or
        $body -cnotmatch "(?s)$before\s*$call\s*$after") { throw "Missing, duplicated or misplaced $reason in $name" }
}
Check-Slot $session DropConnection Disconnect 'if \(IsClient\).*?cleanupPhase = "disconnect".*?preserveLocalGhostWait: true\);\s*\}\);' 'sessionAuthority\.ReleaseSlot\(\);' 'ClearClientLinkPresentation\('
Check-Slot $reconnect RebindSteamClientForReconnect Rebind 'DropDeferredPacketsFrom\(old\);' 'return true;' 'Reset(CurrentClientForReconnect|UnstartedClientForRebind)\('
foreach ($entry in 'BeginHostFloor','ApplyRecoveryFloor') {
    Check-Slot $floors $entry FloorTransition 'PrepareCoopFloorLoad\(.*?' 'currentFloorDescriptor = floor;' '(ClearEnemies|ResetMapTeleportPending)\('
}
Check-Slot $mod OnDestroy Destroy 'ClearNativeNetworkMenu\(\);' 'DrawSmoothing\.ClearAll\(\);' '(ClearGhosts|ClearEnemies|ClearShadowPlayers|stateCoalescer.Clear)\('
$caps = Slice $session '(?ms)^#if !ETGM_DIFFICULTY_OFFLINE_TEST\r?\n(?<body>.*?CreateSessionRoleView\(\).*?)^#endif'
$role = Slice $heartbeat '(?ms)^(?<body>        private bool IsClient\s*\{.*?^        \})'
$link = Slice $heartbeat '(?m)^(?<body>        private LinkState link \{[^\r\n]*\})'
$methods = @((Method $life 'RunCleanupStepIsolated'),(Method $life 'ClearClientLinkPresentation'),(Method $session 'ClearClientDisconnectExtras'),$role,$link) -join [Environment]::NewLine
# Project only the authority owner and role aliases, not the unrelated identity admission adapter.
$authorityAccess = Unit 'Session/EtgMultiplayerSessionAuthorityAccess.cs'
$methods += [Environment]::NewLine + (Slice $authorityAccess '(?ms)^(?<body>        private readonly SessionAuthorityCore sessionAuthority = new SessionAuthorityCore\(\);.*?^        private uint sessionEpoch \{[^\r\n]*\})')
$fixture = @'
using System;
using System.Collections.Generic;
namespace EtgMultiplayer
{
    internal struct PeerHandle {}
    internal class AIActor {}
    public partial class EtgMultiplayerPlugin
    {
        /* PORTS */
        /* METHODS */
        private bool HasManualPeer, recoveryRuntimeEnabled;
        private readonly EtgMultiplayerConnectionStateCore connectionState = new EtgMultiplayerConnectionStateCore();
        private class Gate { public bool valid = true; public void InvalidateHandshake() { valid = false; } }
        private readonly Gate clientRecoveryGate = new Gate();
        private object clientInventoryPreparation = new object();
        private class Player { public Action<string> ClearInputOverride; }
        private class GameManager {
            public static GameManager Instance = new GameManager();
            public static bool HasInstance { get { return Instance != null; } }
            public Player PrimaryPlayer = new Player();
        }
        private sealed class Coalescer { public Action Clear; }
        private readonly Coalescer stateCoalescer = new Coalescer();
        private readonly List<string> trace = new List<string>();
        private readonly Dictionary<string,bool> released = new Dictionary<string,bool>();
        private string lastError, fault;
        private bool throwInLogger;
        private void Step(string s) {
            trace.Add(s);
            if (s == fault) throw new InvalidOperationException("injected");
            released[s] = true;
        }
        private void LogBoth(string s) {
            lastError = s;
            if (throwInLogger) throw new InvalidOperationException("logger fault");
        }
        private void ClearPeerState() { throw new Exception("broad reset"); }
        private void ResetCurrentClientForReconnect() { Step("recover-run"); }
        private void ResetUnstartedClientForRebind() { Step("recover-link"); }
        private void ResetMapTeleportPending() { Step("map"); }
        private void EndClientBossIntro() { Step("intro"); }
        private void RetireClientInventoryPreparation(object v) { Step("inventory"); }
        private void ForceCleanupCheeseWheel(object a, object b) { Step("cheese"); }
        private void ClearMinigameAuthority(bool force) { Step("minigame"); }
        private void ClearBossCameraLeaseOnDisconnect() { Step("camera"); }
        private void ReleaseClientMechCamera() { Step("mech"); }
        private void ClearBossDeathView() { Step("view"); }
        private void ResetCameraZoomLeases() { Step("zoom"); }
        private void ClearBossMusicState() { Step("music"); }
        private void ClearTreadnaughtPresentation() { Step("tread"); }
        private void ClearGhosts() { Step("ghost"); }
        private void ClearEnemies() { Step("enemies"); }
        private void ClearShadowPlayers() { Step("shadow"); }

        private void Expect(string s, string label) {
            Check(string.Join(" ", trace.ToArray()) == s, label);
            trace.Clear();
        }
        private static void Check(bool b, string label) { if (!b) throw new Exception(label); }
        private static long ReadLoop(IEtgSessionRoleView s, int n) {
            long total = 0;
            for (int i=0; i<n; ++i) total += (s.Hosting?1:0)+(s.IsClient?1:0)+(s.IsConnected?1:0)
                +(s.SessionStarted?1:0)+s.LocalSlot+(long)s.SessionEpoch+s.LocalFloor+s.HostFloorCounter;
            return total;
        }
        private static void Exercise() {
            var a = new EtgMultiplayerPlugin(); var b = new EtgMultiplayerPlugin();
            var r = a.CreateSessionRoleView(); var other = b.CreateSessionRoleView();
            var c = a.CreateSessionCleanupRoute(); var d = b.CreateSessionCleanupRoute();
            Check(!(r is IEtgCleanupRoute) && !(c is IEtgSessionRoleView), "capability leak");
            Check(!r.Hosting && !r.IsClient && !r.IsConnected && !r.SessionStarted, "idle role");
            a.sessionAuthority.RestoreHost(); a.sessionAuthority.InstallEpoch(uint.MaxValue);
            a.sessionAuthority.PublishHostFloor(9); b.HasManualPeer=true;
            b.connectionState.SetLink(LinkState.Connecting); b.sessionAuthority.AssignSlot(2);
            Check(r.Hosting && !r.IsClient && r.SessionStarted && r.SessionEpoch==uint.MaxValue
                && r.HostFloorCounter==9 && r.LocalSlot==0 && r.LocalFloor==0, "host state");
            Check(other.IsClient && !other.Hosting && !other.SessionStarted && !other.IsConnected
                && other.LocalSlot==2, "connecting seat");
            b.sessionAuthority.AcceptClientEpoch(71); b.sessionAuthority.PublishClientFloor(4);
            b.connectionState.SetLink(LinkState.Connected); b.sessionAuthority.AssignSlot(3);
            Check(other.IsConnected && other.IsClient && other.SessionStarted && other.LocalSlot==3
                && other.LocalFloor==4 && other.HostFloorCounter==0 && other.SessionEpoch==71, "live client seat");
            c.OnDisconnect(); c.OnRebind(); a.Expect("", "host cleanup crossed");
            b.stateCoalescer.Clear = delegate { b.Step("coalescer"); };
            GameManager.Instance.PrimaryPlayer.ClearInputOverride = delegate(string s) { b.Step(s); };
            const string disc="map intro inventory cheese minigame punchout camera mech view zoom music tread";
            b.fault="inventory"; b.throwInLogger=true; d.OnDisconnect(); b.Expect(disc,"disconnect order");
            Check(!b.clientRecoveryGate.valid && b.lastError.Contains("phase=disconnect domain=DisconnectInventory:")
                && b.lastError.Contains("injected"), "isolated diagnostic");
            b.fault=null; d.OnDisconnect(); b.Expect(disc,"repeat disconnect");
            int released=b.released.Count; d.OnDisconnect(); b.Expect(disc,"repeat disconnect");
            Check(b.released.Count==released && other.SessionEpoch==71 && other.LocalSlot==3 && other.LocalFloor==4, "retained state");
            d.OnRebind(); b.Expect("recover-link","runtime disabled");
            b.recoveryRuntimeEnabled=true; d.OnRebind(); b.Expect("recover-run","recoverable rebind");
            b.sessionAuthority.RetireRunFlags(); d.OnRebind(); b.Expect("recover-link","unstarted rebind");
            d.OnFloorTransition(); b.Expect("enemies map","floor order");
            d.OnDestroy(); b.Expect("ghost enemies shadow coalescer","destroy order");
            released=b.released.Count; d.OnDestroy(); b.Expect("ghost enemies shadow coalescer","repeat destroy");
            Check(b.released.Count==released && a.clientRecoveryGate.valid && a.released.Count==0, "per-instance release");
            var meter=typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread",Type.EmptyTypes);
            if (meter!=null) {
                var bytes=(Func<long>)Delegate.CreateDelegate(typeof(Func<long>),meter);
                long one=ReadLoop(r,1); ReadLoop(r,4096); bytes(); long start=bytes();
                long sum=ReadLoop(r,32768); long delta=bytes()-start;
                Check(sum==32768L*one && delta==0,"warm role allocation");
                Console.WriteLine("warmed role reads: 32768 cycles, "+delta+" B");
            } else Console.WriteLine("allocation counter unavailable");
        }
        public static int Main() {
            try { Exercise(); return 0; } catch(Exception e) { Console.WriteLine("REJECT: "+e.Message); return 1; }
        }
    }
}
'@
$imports = @('Runtime/EtgPluginContext.cs','Runtime/EtgDomainRoutes.cs','Session/EtgMultiplayerConnectionStateCore.cs','Session/EtgMultiplayerSessionAuthorityCore.cs') | ForEach-Object { Join-Path $src $_ }
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$dir = Join-Path ([IO.Path]::GetTempPath()) ('etgm-p3b03-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $dir
$file = Join-Path $dir 'Probe.cs'
$exe = Join-Path $dir 'Probe.exe'
function Probe($ports, $expect) {
    [IO.File]::WriteAllText($file, $fixture.Replace('/* PORTS */',$ports).Replace('/* METHODS */',$methods))
    & $csc /nologo /noconfig /langversion:5 /platform:x64 /optimize+ /target:exe "/out:$exe" $file @imports
    if ($LASTEXITCODE -ne 0) { throw "Framework64 C#5 compile failed: $LASTEXITCODE" }
    $result = @(& $exe)
    $status = $LASTEXITCODE
    if ($null -eq $expect) {
        if ($status -ne 0) { throw "Probe failed: $result" }
        $result
    } elseif ($status -ne 1 -or $result -cnotcontains "REJECT: $expect") {
        throw "Negative control did not reject at $expect (exit=$status): $result"
    }
}
try {
    Probe $caps $null
    foreach ($m in @(
        @('return owner.IsClient;', 'return !owner.hosting;', 'idle role'),
        @('return owner.mySlot;', 'return 0;', 'connecting seat'),
        @('owner.ClearClientLinkPresentation("disconnect");','owner.ClearPeerState();','broad reset'),
        @('owner.ResetCurrentClientForReconnect();','owner.ResetUnstartedClientForRebind();','recoverable rebind'),
        @('owner.ResetMapTeleportPending();','owner.ClearEnemies();','floor order'),
        @('owner.ClearShadowPlayers();','owner.ClearGhosts();','destroy order')
    )) {
        if (!$caps.Contains($m[0])) { throw "Missing mutation site: $($m[0])" }
        Probe ($caps.Replace($m[0],$m[1])) $m[2]
    }
    'PASS P3B-03: two live roles, four reason slots, isolated cleanup with failing logger, six rejected mutations'
}
finally {
    [IO.File]::Delete($exe)
    [IO.File]::Delete($file)
    [IO.Directory]::Delete($dir, $false)
}
