#requires -Version 7.0
using namespace Microsoft.CodeAnalysis
using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
# Stage 3B integration gate. Read checked-out sources; never run the child scripts.
# Full files: syntax/language checks. Typed projection: actual ports, adapters,
# dispatch slots and pilot decisions with recording doubles at native endpoints.
$ErrorActionPreference = 'Stop'
$timer = [Diagnostics.Stopwatch]::StartNew()
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../../../..')).Path
$parse = [CSharpParseOptions]::Default.WithLanguageVersion([LanguageVersion]::CSharp5)
$options = [CSharpCompilationOptions]::new([OutputKind]::DynamicallyLinkedLibrary)
$refs = [MetadataReference[]]@([MetadataReference]::CreateFromFile([object].Assembly.Location))

# A01..D14 entry points plus their in-repo production dependencies.
$groups = [ordered]@{
    Runtime = 'EtgPluginContext EtgDomainRoutes Mod'
    Session = 'Session Lifecycle ModNetworkHeartbeat Reconnect ConnectionStateCore SessionAuthorityAccess SessionAuthorityCore DifficultyModes'
    World = 'World Floors Rooms ChallengeSnapshotClockCore NativeEnemyObstacles'
    Networking = 'Transport ModProtocolIngress StateCoalesce Protocol ChallengeRoomTransport ChallengeRoomWire PacketSlice StatsWire ActorPacketWire'
    'Gameplay/Combat' = 'ModEnemyLifecycle Combat CombatHitScopeCore EnemyProjectileSpeed'
    'Gameplay/ItemsAndOther/Quest' = 'ChallengeReveal'
    Diagnostics = 'RoomVisibilityCountersCore RoomVisibilityDiagnostics'
    Presentation = 'AuthoredAudioCapture AuthoredAudioDelivery AuthoredAudioJournal MeduziAudio'
}
$trees = @{}
$offline = $parse.WithPreprocessorSymbols([string[]]@('ETGM_DIFFICULTY_OFFLINE_TEST'))
$offlineTrees = foreach ($dir in $groups.Keys) {
    foreach ($id in $groups[$dir].Split(' ')) {
        $stem = if ($id.StartsWith('Etg')) { $id } else { 'EtgMultiplayer' + $id }
        $file = "src/$dir/$stem.cs"
        $resolved = Join-Path $root $file
        if (!(Test-Path -LiteralPath $resolved -PathType Leaf)) {
            $candidates = @(Get-ChildItem -LiteralPath (Join-Path $root 'src') -Recurse -File -Filter "$stem.cs" |
                Where-Object { $_.Name -ceq "$stem.cs" })
            if ($candidates.Count -ne 1) { throw "Expected one production source $stem ($($candidates.Count) found)" }
            $resolved = $candidates[0].FullName
        }
        $source = [IO.File]::ReadAllText($resolved)
        $trees[$id] = [CSharpSyntaxTree]::ParseText($source, $parse, $file)
        [CSharpSyntaxTree]::ParseText($source, $offline, $file)
    }
}
function Check-Language([SyntaxTree[]]$units) {
    foreach ($unit in $units) {
        foreach ($d in $unit.GetDiagnostics()) {
            if ($d.Severity -eq [DiagnosticSeverity]::Error) { throw "C#5 $($d.Id): $d" }
        }
    }
    # ParseText alone ACCEPTS e.g. expression-bodied properties and nameof.
    # Binding is used ONLY to surface language-version errors, not to pretend the
    # game / Harmony assemblies are present or this is a product build.
    $scan = [CSharpCompilation]::Create('LanguageScan', $units, $refs, $options)
    $seen = @{}
    foreach ($d in $scan.GetDiagnostics()) {
        if ($d.Severity -ne [DiagnosticSeverity]::Error -or $seen.ContainsKey($d.Id)) { continue }
        $seen[$d.Id] = $true
        if ($d.Id -in 'CS8026','CS8652','CS1644' -or
            $d.GetMessage([Globalization.CultureInfo]::InvariantCulture) -match 'language version|not available in C#|not supported in C#') { throw "C#5 $($d.Id): $d" }
    }
}
Check-Language ([SyntaxTree[]]$trees.Values)
Check-Language $offlineTrees
$companionPaths = @(
    'offline/Session/test_p3b_01.ps1'
    'offline/Networking/restored/test_p3b_02.ps1'
    'offline/Session/test_p3b_03.ps1'
    'offline/Networking/restored/test_p3b_04.ps1'
    'offline/Gameplay/test_p3b_05.ps1'
    'offline/Networking/restored/test_p3b_06.ps1'
    'offline/Networking/restored/test_p3b_07.ps1'
    'offline/Diagnostics/restored/test_p3b_08.ps1'
    'offline/World/restored/test_p3b_09.ps1'
    'offline/Gameplay/restored/test_p3b_10.ps1'
    'offline/Presentation/restored/test_p3b_11.ps1'
    'offline/Diagnostics/test_p3b_12.ps1'
    'offline/Gameplay/test_p3b_13.ps1'
    'offline/Gameplay/restored/test_p3b_14.ps1'
)
$labRoot = Join-Path $root 'etg-test-lab'
$companionFiles = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($relativePath in $companionPaths) {
    $path = Join-Path $labRoot $relativePath
    if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw "Missing companion $relativePath" }
    $file = (Resolve-Path -LiteralPath $path).Path
    if (!$companionFiles.Add($file)) { throw "Duplicate companion $relativePath" }
    $errors = $null
    $null = [Management.Automation.Language.Parser]::ParseInput([IO.File]::ReadAllText($file), [ref]$null, [ref]$errors)
    if ($errors) { throw "Invalid PowerShell in $file : $($errors[0])" }
}
"PASS C#5: $($trees.Count) complete sources, production and ETGM_DIFFICULTY_OFFLINE_TEST; 14 companion scripts parsed (not run)."

function One($nodes, $name, $port = '') {
    $found = @(foreach ($n in $nodes) {
        if ($n.Identifier.ValueText -ceq $name -and
            [string]$n.ExplicitInterfaceSpecifier.Name -ceq $port) { $n }
    })
    if ($found.Count -ne 1) { throw "Expected one member $port/$name, got $($found.Count)" }
    $found[0]
}
function Unit($key, $type = 'EtgMultiplayerPlugin') { One $trees[$key].GetRoot().Members[0].Members $type }
function Member($key, $name, $port = '') {
    # Protocol ingress moves independently of the plugin's forwarding partial.
    $owner = if ($key -ceq 'ModProtocolIngress') { Unit $key ProtocolIngressRoutes } else { Unit $key }
    One $owner.Members $name $port
}
function Field($type, $name) {
    $found = @($type.Members | Where-Object { $_ -is [FieldDeclarationSyntax] -and $_.Declaration.Variables.Identifier.ValueText -ccontains $name })
    if ($found.Count -ne 1) { throw "Expected one field $name" }
    $found[0]
}
# Token comparisons are member-local, ordinal and unaffected by comments/layout.
function Tokens($node) { $node.DescendantTokens().Text -join ' ' }
function Lex([string]$s) { (([SyntaxFactory]::ParseTokens($s)).Text -join ' ').TrimEnd() }
function Ordered($label, $node, [string[]]$parts) {
    $text = ' ' + (Tokens $node) + ' '
    $start = 0
    foreach ($part in $parts) {
        $needle = ' ' + (Lex $part) + ' '
        $at = $text.IndexOf($needle, $start, [StringComparison]::Ordinal)
        if ($at -lt 0) { throw "STRUCT $label : missing/out of order: $part" }
        $start = $at + $needle.Length - 1
    }
}
function Ports($key, $port, $count) {
    $owner = Unit $key
    if (@($owner.BaseList.Types.Type | ForEach-Object ToString) -cnotcontains $port) { throw "Interface missing: $key/$port" }
    $ports = @($owner.Members | Where-Object { [string]$_.ExplicitInterfaceSpecifier.Name -ceq $port })
    if ($ports.Count -ne $count) { throw "Explicit adapters: $key/$port" }
    $ports
}
$bind = 'EtgDomainRouteBinding.BindOnce(ref domainRoutes, CreateSessionCleanupRoute(), this, this);'
function Check-Bind($mod) {
    $slot = Field $mod 'domainRoutes'
    $awake = One $mod.Members 'Awake'
    if ((Tokens $slot) -cne (Lex 'private EtgDomainRouteBinding domainRoutes;')) { throw 'STRUCT C07/instance-slot' }
    $expected = Lex $bind
    if ((Tokens $awake.Body.Statements[0]) -cne $expected -or
        (Tokens $awake).IndexOf($expected) -ne (Tokens $awake).LastIndexOf($expected)) { throw 'STRUCT C07/bind-first' }
}
function Check-Context($tree) {
    $members = $tree.GetRoot().Members[0].Members
    $context = One $members EtgPluginContext
    if ($context.Modifiers.Text -cnotcontains 'sealed') { throw 'STRUCT A01/unsealed context' }
    foreach ($pair in @(@('Session','IEtgSessionRoleView'),@('Config','IEtgConfigView'),@('Diagnostics','IEtgDiagnosticsSink'))) {
        $f = Field $context $pair[0]
        if ($f.Declaration.Type.ToString() -cne $pair[1] -or $f.Modifiers.Text -ccontains 'static' -or
            $f.Modifiers.Text -cnotcontains 'readonly') { throw "STRUCT A01/context field $($pair[0])" }
    }
    foreach ($port in 'IEtgSessionRoleView','IEtgConfigView') {
        foreach ($p in (One $members $port).Members) {
            if ($p -isnot [PropertyDeclarationSyntax] -or $p.AccessorList.Accessors.Count -ne 1 -or
                $p.AccessorList.Accessors[0].Keyword.Text -cne 'get' -or $p.Type.ToString() -cnotin 'bool','byte','uint','int','float') {
                throw "STRUCT A01/$port is not a read-only scalar view"
            }
        }
    }
    $sink = One $members IEtgDiagnosticsSink
    $log = One $sink.Members LogBoth
    if ($sink.Members.Count -ne 1 -or $log.ReturnType.ToString() -cne 'void' -or $log.ParameterList.Parameters.Count -ne 1 -or
        $log.ParameterList.Parameters[0].Type.ToString() -cne 'string') { throw 'STRUCT A01/diagnostic capability' }
}
Check-Context $trees.EtgPluginContext
Ordered 'A02 publish' (One (Unit EtgDomainRoutes EtgDomainRouteBinding).Members BindOnce) @(
    'new EtgDomainRouteBinding(cleanup, world, enemies)', 'Interlocked.CompareExchange(ref slot, binding, null)')
Check-Bind (Unit Mod)
'PASS infrastructure: sealed context, read-only views, typed per-instance ports and atomic route publication.'

$sessionParts = @(foreach ($n in 'SessionRoleView','CreateSessionRoleView','SessionCleanupRoute','CreateSessionCleanupRoute') { Member Session $n })
$portParts = @(Ports World IEtgWorldPacketRoute 4) + @(Ports ModEnemyLifecycle IEtgEnemyLifecycleRoute 4) + @(Ports RoomVisibilityDiagnostics IEtgDiagnosticsSink 1)
Ordered 'B04 envelope' (Member World DispatchWorldEnvelope) @('if (!AdmitWorldEnvelope(', 'worldReplayOrigin.AdmitWorldEnvelope(', '!source.Equals(manualPeer)', 'return;', 'DeliverWorldInner(')
Ordered 'B04 ACK lease' (Member World DispatchClientWorldPacket) @('++hitReceiveDepth;', 'try', 'HandleWorldPacket(data, from);', 'finally', 'combatHitScope.RestoreAck(previous);', '--hitReceiveDepth;')
Ordered 'B05 native enable' (Member ModEnemyLifecycle EnemyEnableHook) @('inst.ObserveOldKingActor(__instance);','inst.RenewAuthoredAudioEnemyLease(__instance);','inst.OnEnemyEnabled(__instance);')
Ordered 'C06 ingress' (Member ModProtocolIngress HandleWorldPacket) @('type == WorldKeys.MsgFloorDescriptor','port.AcceptFloorDescriptor(data);','type == SessionKeys.MsgSessionStart || type == SessionKeys.MsgFloorSync','HandleStateCoalescedBatch(port, data, from, true);',
    'TryDownProgressAndActors(', 'TryDownProjectilesAndEconomy(', 'TryDownBossEffects(', 'TryDownPlayerPresentation(', 'TryDownSceneAndRoom(', 'TryDownActionsAndCorpses(', 'TryDownEnemyAndChallenge(', 'TryDownRunAndEquipment(')
Ordered 'C06 coalesced' (Member ModProtocolIngress HandleStateCoalescedBatch) @('if (!StateFrameCoalesceWire.TryUnpackSlices(', 'return;', 'DispatchStateCoalescedBatch(port, data, source, clientReceiving, count);')
$spawn = @((Member ModProtocolIngress TryDownProgressAndActors).DescendantNodes() | Where-Object { $_ -is [IfStatementSyntax] -and (Tokens $_.Condition) -ceq (Lex 'type == ActorKeys.MsgEnemySpawn') })
if ($spawn.Count -ne 1) { throw 'STRUCT C06/spawn branch' }
$spawn = $spawn[0]
$ingressOwners = @($trees.NativeEnemyObstacles.GetRoot().Members.Members | Where-Object {
    $_ -is [ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' -and
    @($_.Members | Where-Object { $_ -is [StructDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'ProtocolIngressPort' }).Count -eq 1
})
if ($ingressOwners.Count -ne 1) { throw 'Expected one plugin partial owning ProtocolIngressPort' }
$ingressPort = One $ingressOwners[0].Members ProtocolIngressPort
$spawnPort = One $ingressPort.Members ProgressAndActorsPort
$spawnPortParts = @((Field $spawnPort owner)) + @(foreach ($name in 'ProgressAndActorsPort','IsClient','SpawnEnemy') { One $spawnPort.Members $name })
$spawnCode = "private struct ProgressAndActorsPort {" + ($spawnPortParts -join [Environment]::NewLine) + '}'
$enemySpawnOpcode = Field (Unit Mod) MsgEnemySpawn
$actors = Member Mod TickFrameActors
$tick = 'domainRoutes.TickEnemy(dt);'
Ordered 'C07 tick' $actors @("ghostMark = ProfileGhostBegin(); $tick ProfileGhostPart(GhostProfileEnemies, ghostMark);")
$tickSlot = @($actors.Body.Statements | Where-Object { (Tokens $_) -ceq (Lex $tick) })
if ($tickSlot.Count -ne 1) { throw 'STRUCT C07/tick count' }
$destroy = Member Mod OnDestroy
Ordered 'C07 destruction' $destroy @('ClearNativeNetworkMenu(); domainRoutes.Cleanup(EtgCleanupReason.Destroy); DrawSmoothing.ClearAll();')
if ((Tokens $destroy) -match 'ClearGhosts|ClearEnemies|ClearShadowPlayers|stateCoalescer') { throw 'STRUCT C07/duplicate cleanup path' }
'PASS hubs: Session / World / ModEnemyLifecycle / ModProtocolIngress / Mod; native admission, ACK scope, dispatch order and lifecycle slots.'

Ordered D08 (Member RoomVisibilityDiagnostics TickRoomVisibilityDiagnostic) @('if (!RoomVisibilityDiagnosticsEnabled) return;', 'RoomVisibilityDiagnosticReport.FormatRing(', 'RoomVisibilityDiagnosticReport.Write(this,', 'roomVisTail.roomVisDiagRing.Clear();', 'roomVisCounters.ResetWindow();')
Ordered D09 (Member ChallengeRoomTransport BroadcastRoomChallengeSnapshot) @('ChallengeRoomSnapshotPublisher.Broadcast(this, challengeRoomGroups.Values, captureChallengeGroup, challengeClock, readChallengeMode);')
Ordered D10 (Member DifficultyModes RegisterDifficultyModesPatches) @('if (difficultyModeRole == null) difficultyModeRole = CreateSessionRoleView();', 'h.Patch(')
Ordered D10 (Member DifficultyModes ChallengeClientTurboPostfix) @('ChallengeSessionPolicy.SelectTurbo(p.difficultyModeRole, p.challengeTurboEpoch, p.hasLockedFloorDifficulty)')
Ordered D10 (Member DifficultyModes ApplyOfflinePlayerChallenge) @('Instance == null || ChallengeSessionPolicy.AllowsOfflineSave(Instance.difficultyModeRole)')
Ordered D11 (Member MeduziAudio MeduziBankAudioSwitchPostfix) @('if (plugin.meduziBankSwitchRole == null) plugin.meduziBankSwitchRole = plugin.CreateSessionRoleView();','MeduziBankSwitch.FindBank(plugin.meduziBankSwitchRole, __0 == AuthoredAudioSwitchGroup, __2)','if (bank != null) plugin.CaptureMeduziBankSwitch(')
Ordered D11 (Member MeduziAudio CaptureMeduziBankSwitch) @('authoredAudioPostScope.BeginPost();','try','ObserveAuthoredAudio(', 'finally','authoredAudioPostScope.EndPost();','if (hasLease) authoredAudioJournal.Cancel(sequence);','MeduziBankSwitch.Trace(this,')
# D12 and D14 deliberately need neither a context nor a route table.
Ordered D12 (Member NativeEnemyObstacles ReleaseNativeQuarantineObstacles) @('if (quarantine == null) return;', 'NativeQuarantineObstacleRelease.Release(quarantine, quarantineBlockers, quarantineBlockerCells, quarantineCellRoom);')
Ordered D13 (Member EnemyProjectileSpeed EnemyProjectileSpeedPostfix) @('if (plugin.enemyProjectileSpeedRole == null) plugin.enemyProjectileSpeedRole = plugin.CreateSessionRoleView();','EnemyProjectileSpeed.Apply(plugin.enemyProjectileSpeedRole, new EnemyProjectileSpeedSeats(plugin), ref __result);')
Ordered D14 (Member ChallengeReveal PersonalChallengeRevealTranspiler) @('instruction.Calls(register)', 'instruction.operand = personalRegister;', 'instruction.Calls(clear)', 'instruction.operand = personalClear;', 'yield return instruction;')
'PASS pilot shells: D08 diagnostic sink, D09 world publisher, D10 live difficulty role, D11 role and sink, D12 obstacle arguments, D13 role and seats, D14 nullable live bit.'

$pluginParts = @($sessionParts) + @($portParts) + @(
    (Member ModNetworkHeartbeat IsClient)
    (Field (Unit Mod) domainRoutes)
    (Field (Unit Mod) MaxPeers)
    (Field (Unit EnemyProjectileSpeed) enemyProjectileSpeedRole)
    (Member EnemyProjectileSpeed EnemyProjectileSpeedSeats)
    (Member EnemyProjectileSpeed EnemyProjectileSpeedPostfix)
    (Member ChallengeReveal ReadPersonalChallengeRevealSessionStarted)
    (Member ChallengeReveal RegisterPersonalChallengeRevealTimeScale)
    (Member ChallengeReveal ClearPersonalChallengeRevealTimeScale)
)
$leaves = @(
    (Unit RoomVisibilityDiagnostics RoomVisibilityDiagnosticReport)
    (Unit ChallengeRoomTransport ChallengeRoomSnapshotPublisher)
    (Unit DifficultyModes ChallengeSessionPolicy)
    (Unit MeduziAudio MeduziBankSwitch)
    (Unit NativeEnemyObstacles NativeQuarantineObstacleRelease)
    (Unit EnemyProjectileSpeed EnemyProjectileSpeed)
    (Unit ChallengeReveal PersonalChallengeRevealPolicy)
)
$wire = Unit Protocol WireProtocol
$wireParts = foreach ($name in 'Magic','DatagramBudget','EnvelopeSize','MaxInnerPayload','MaxPeers') { Field $wire $name }
$stat = Field (Unit StatsWire PlayerStatsWire) EnemyProjectileSpeedPosition
$first = (Member Mod Awake).Body.Statements[0]

# Real source fragments below are taken from the syntax trees above. Native
# objects, transport, game registries and logging end at local recording doubles.
$fixture = @"
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
namespace EtgMultiplayer {
internal struct PeerHandle { internal int Id; }
internal sealed class AIActor {}
internal sealed class AIBulletBank { internal AIActor aiActor; }
internal sealed class GameObject {
    internal AIBulletBank Bank;
    internal T GetComponentInParent<T>() where T:class { return Bank as T; }
}
internal sealed class TestConfig : IEtgConfigView {
    public bool DebugModeEnabled { get; set; } public float SendRateHz { get; set; } public float LogInterval { get; set; }
}
internal static class WireProtocol { $($wireParts -join [Environment]::NewLine) }
internal static class PlayerStatsWire { $stat }
internal static class BraveTime {
    internal static int Adds, Clears; internal static float Scale; internal static GameObject Source;
    internal static void RegisterTimeScaleMultiplier(float s, GameObject o){ Adds++; Scale=s; Source=o; }
    internal static void ClearMultiplier(GameObject o){ Clears++; Source=o; }
}
internal sealed class RoomHandler {}
internal sealed class OccupiedCells { public RoomHandler Registered; }
internal sealed class PlacedBlockerConfigurable { public List<OccupiedCells> Cells; }
internal sealed class NativeEnemyQuarantine {
    internal PlacedBlockerConfigurable Blocker; internal bool IncludedInactive;
    internal void GetComponentsInChildren<T>(bool all, List<T> dst) where T:class { IncludedInactive=all; dst.Add(Blocker as T); }
}
internal sealed class Pathfinder {
    internal static bool HasInstance=true; internal static readonly Pathfinder Instance=new Pathfinder();
    internal int Calls; internal OccupiedCells Cells; internal RoomHandler Room;
    internal void DeregisterObstacle(OccupiedCells c,RoomHandler r){ Calls++; Cells=c; Room=r; }
}
$($leaves -join [Environment]::NewLine)
internal sealed class EtgMultiplayerPlugin : IEtgWorldPacketRoute, IEtgEnemyLifecycleRoute, IEtgDiagnosticsSink {
    $($pluginParts -join [Environment]::NewLine)
    void Cold(){ $first }
    void ActorSlot(float dt){ $($tickSlot[0]) }
    $enemySpawnOpcode
    static class ActorKeys { internal const byte MsgEnemySpawn=EtgMultiplayerPlugin.MsgEnemySpawn; }
    $spawnCode
    bool SpawnSlot(byte type,byte[] data){ var port=new ProgressAndActorsPort(this); if ($($spawn.Condition)) $($spawn.Statement) return false; }

    enum LinkState { Idle, Connected }
    LinkState link; bool hosting, HasManualPeer, sessionStarted, recoveryRuntimeEnabled;
    byte mySlot; uint sessionEpoch; int myFloor,hostFloorCounter;
    static EtgMultiplayerPlugin Instance;
    List<string> trace=new List<string>(); string log; byte[] packet; int peer; float delta; AIActor actor; bool broadcast;
    class Coalescer { internal Action Clear; }
    readonly Coalescer stateCoalescer;
    EtgMultiplayerPlugin(){ stateCoalescer=new Coalescer { Clear=delegate { trace.Add("coalescer"); } }; }
    void ClearClientLinkPresentation(string why){ trace.Add(why); } void ResetCurrentClientForReconnect(){trace.Add("reconnect");}
    void ResetUnstartedClientForRebind(){trace.Add("unstarted");} void ResetMapTeleportPending(){trace.Add("map");}
    void ClearGhosts(){trace.Add("ghosts");} void ClearEnemies(){trace.Add("enemies");} void ClearShadowPlayers(){trace.Add("shadows");}
    void LogBoth(string s){ log=s; }
    void SendWorldPacket(byte[] p,PeerHandle h){ trace.Add("send");packet=p;peer=h.Id; }
    bool BroadcastWorldPacket(byte[] p){ trace.Add("broadcast");packet=p;return broadcast; }
    void HandleClientWorldPacket(byte[] p,PeerHandle h){ trace.Add("up");packet=p;peer=h.Id; }
    void DispatchClientWorldPacket(byte[] p,PeerHandle h){ trace.Add("down");packet=p;peer=h.Id; }
    void TickEnemySync(float dt){trace.Add("tick");delta=dt;} void OnEnemyEnabled(AIActor a){trace.Add("enable");actor=a;}
    void HandleEnemySpawn(byte[] p){trace.Add("spawn");packet=p;} void HandleEnemyRemove(byte[] p){trace.Add("retire");packet=p;}
    class Peer {} Peer seat1=new Peer(); Dictionary<int,Peer> statsReportOwners=new Dictionary<int,Peer>();
    int refreshed; void RefreshPlayerStatsFloor(){ refreshed++; } bool CoopSlotConnected(int s){return s<=2;}
    Peer FindPeerBySlot(int s){return seat1;}
    class Table { internal float ValueFor(int s,int pos,float fallback){ return s==1 && pos==20 && fallback==1f ? 1.5f : 99f; } }
    Table statsTable=new Table();

    sealed class Rejected : Exception { internal Rejected(string s):base(s){} }
    static int checks;
    static void Check(bool value,string what){ if(!value) throw new Rejected(what); checks++; }
    void TraceIs(string steps){ Check(string.Join(",",trace.ToArray())==steps, "trace:"+steps);trace.Clear(); }
    static void Run(){
        var a=new EtgMultiplayerPlugin { hosting=true,sessionStarted=true,sessionEpoch=17,hostFloorCounter=4,broadcast=true };
        var b=new EtgMultiplayerPlugin { HasManualPeer=true,sessionStarted=true,mySlot=2,myFloor=4,link=LinkState.Connected,sessionEpoch=21 };
        var cfg=new TestConfig(); var ca=new EtgPluginContext(a.CreateSessionRoleView(),cfg,a);
        var cb=new EtgPluginContext(b.CreateSessionRoleView(),new TestConfig(),b);
        Check(ca.Session.Hosting && !ca.Session.IsClient && ca.Session.HostFloorCounter==4 && ca.Session.SessionStarted, "B03 host role");
        Check(cb.Session.IsClient && cb.Session.IsConnected && cb.Session.LocalSlot==2 && cb.Session.LocalFloor==4 && cb.Session.SessionEpoch==21,"B03 client role");
        cfg.SendRateHz=30f;Check(ca.Config.SendRateHz==30f && cb.Config.SendRateHz==0f && ca.Diagnostics==a && cb.Diagnostics==b,"A01 live config/sink identity");
        Check(!(ca.Session is IEtgCleanupRoute) && !(a.CreateSessionCleanupRoute() is IEtgSessionRoleView),"B03 least authority");
        byte[] p={1,2}; var h=new PeerHandle { Id=73 }; var actor=new AIActor();
        Instance=a;Check(b.SpawnSlot(MsgEnemySpawn,p) && b.packet==p && a.packet==null,"C06 unbound owner");b.TraceIs("spawn");
        a.Cold();b.Cold();var original=a.domainRoutes;
        Check(original!=null && b.domainRoutes!=original,"A02 per-instance binding");
        try{a.Cold();Check(false,"A02 duplicate accepted");}catch(InvalidOperationException){}
        Check(a.domainRoutes==original,"A02 duplicate changed owner");
        for(int i=0;i<3;i++){
            EtgDomainRouteBinding slot=null;
            try{EtgDomainRouteBinding.BindOnce(ref slot,i==0 ? null : a.CreateSessionCleanupRoute(),i==1 ? null : a,i==2 ? null : a);Check(false,"A02 null accepted");}
            catch(ArgumentNullException e){Check(e.ParamName==new[]{"cleanup","world","enemies"}[i] && slot==null,"A02 partial publication");}
        }
        a.domainRoutes.SendWorldPacket(p,h);Check(a.packet==p && a.peer==73,"B04 send identity");a.TraceIs("send");
        Check(a.domainRoutes.BroadcastWorldPacket(p) && !b.domainRoutes.BroadcastWorldPacket(p),"B04 broadcast return");
        a.TraceIs("broadcast");b.TraceIs("broadcast");
        a.domainRoutes.HandleAdmittedUpstream(p,h);Check(a.packet==p && a.peer==73,"B04 upstream payload");a.TraceIs("up");
        b.domainRoutes.HandleAdmittedDownstream(p,h);Check(b.trace.Count==1 && b.trace[0]=="down" && b.packet==p && b.peer==73,"B04 downstream direction");b.trace.Clear();
        a.ActorSlot(.25f);a.domainRoutes.EnableEnemy(actor);b.domainRoutes.RetireEnemy(p);
        Check(a.delta==.25f && a.actor==actor && b.actor==null && b.packet==p,"C07/B05 owner and arguments");a.TraceIs("tick,enable");b.TraceIs("retire");
        var alt=new EtgMultiplayerPlugin { HasManualPeer=true };
        EtgDomainRouteBinding.BindOnce(ref alt.domainRoutes,alt.CreateSessionCleanupRoute(),a,b);
        byte[] fresh={7};Check(alt.SpawnSlot(MsgEnemySpawn,fresh) && b.packet==fresh && alt.packet==null,"C06 alternate bound enemy");b.TraceIs("spawn");
        Check(a.SpawnSlot(MsgEnemySpawn,p) && !a.SpawnSlot(0,p),"C06 host consumes without spawn");a.TraceIs("");
        b.domainRoutes.Cleanup(EtgCleanupReason.Disconnect);b.domainRoutes.Cleanup(EtgCleanupReason.Rebind);
        b.recoveryRuntimeEnabled=true;b.domainRoutes.Cleanup(EtgCleanupReason.Rebind);
        b.domainRoutes.Cleanup(EtgCleanupReason.FloorTransition);b.domainRoutes.Cleanup(EtgCleanupReason.Destroy);
        b.TraceIs("disconnect,unstarted,reconnect,enemies,map,ghosts,enemies,shadows,coalescer");
        a.domainRoutes.Cleanup(EtgCleanupReason.Disconnect);a.TraceIs("");
        try{b.domainRoutes.Cleanup((EtgCleanupReason)99);Check(false,"A02 invalid reason");}catch(ArgumentOutOfRangeException){} b.TraceIs("");

        RoomVisibilityDiagnosticReport.Write(cb.Diagnostics,"window",RoomVisibilityDiagnosticReport.FormatRing(new List<string>{"first","last"}));
        Check(a.log==null && b.log=="window last=[first | last]","D08 diagnostic receiver");
        var g=new ChallengeRoomWire.GroupRecord {Room=39,Generation=7,Mode=2,Modifiers=new ushort[]{3},ZonePositions=new ChallengeRoomWire.Vector2Record[0],ZoneOccupied=new bool[0]};
        var groups=new Dictionary<int,ChallengeRoomWire.GroupRecord>{{1,null},{2,g}};var clock=new ChallengeSnapshotClockCore();
        int visits=0, reads=0;
        ChallengeRoomSnapshotPublisher.Broadcast(a,groups.Values,x=>{visits++;return x;},clock,()=>{Check(visits==2,"D09 capture before mode");reads++;return 2;});
        Check(reads==1 && ChallengeRoomWire.IsValid(a.packet) && a.packet.Length==32 && a.packet[6]==1 && a.packet[7]==2 && BitConverter.ToUInt32(a.packet,8)==1 && b.packet==fresh,"D09 owned snapshot");
        var read=ChallengeRoomWire.ReadSnapshot(a.packet);Check(read.Count==1 && read[0].Room==39 && read[0].Modifiers[0]==3,"D09 payload");a.TraceIs("broadcast");
        Check(ChallengeSessionPolicy.SelectTurbo(cb.Session,21,false)==ChallengeSessionPolicy.TurboSource.Mirror,"D10 matching epoch");
        b.sessionEpoch=22;Check(ChallengeSessionPolicy.SelectTurbo(cb.Session,21,true)==ChallengeSessionPolicy.TurboSource.LockedFloor,"D10 live epoch");
        Check(!ChallengeSessionPolicy.AllowsOfflineSave(ca.Session) && !ChallengeSessionPolicy.AllowsOfflineSave(cb.Session),"D10 online save gate");
        var idle=new EtgMultiplayerPlugin();Check(ChallengeSessionPolicy.AllowsOfflineSave(idle.CreateSessionRoleView()),"D10 idle save gate");
        var obj=new GameObject {Bank=new AIBulletBank {aiActor=actor}};
        Check(MeduziBankSwitch.FindBank(ca.Session,true,obj)==obj.Bank && MeduziBankSwitch.FindBank(cb.Session,true,obj)==null && MeduziBankSwitch.FindBank(ca.Session,false,obj)==null,"D11 live host/group");
        MeduziBankSwitch.Trace(ca.Diagnostics,true,"wake");Check(a.log=="meduzi bank audio host kind=switch state=wake" && b.log.StartsWith("window"),"D11 bound sink");

        var room=new RoomHandler();var cells=new OccupiedCells{Registered=room};var blocker=new PlacedBlockerConfigurable{Cells=new List<OccupiedCells>{cells}};
        var q=new NativeEnemyQuarantine{Blocker=blocker};var scratch=new List<PlacedBlockerConfigurable>();
        NativeQuarantineObstacleRelease.Release(q,scratch,typeof(PlacedBlockerConfigurable).GetField("Cells"),typeof(OccupiedCells).GetField("Registered"));
        Check(q.IncludedInactive && Pathfinder.Instance.Calls==1 && Pathfinder.Instance.Room==room && Pathfinder.Instance.Cells==cells && blocker.Cells==null && scratch.Count==0,"D12 registered room and scratch");
        Instance=a;a.statsReportOwners[1]=a.seat1;a.statsReportOwners[2]=new Peer();float result=2f;EnemyProjectileSpeedPostfix(ref result);
        Check(result==3f && a.refreshed==1,"D13 host speed");Instance=b;EnemyProjectileSpeedPostfix(ref result);Check(result==3f && b.refreshed==0,"D13 client unchanged");
        Instance=null;RegisterPersonalChallengeRevealTimeScale(.5f,obj);ClearPersonalChallengeRevealTimeScale(obj);
        Instance=b;RegisterPersonalChallengeRevealTimeScale(.25f,obj);ClearPersonalChallengeRevealTimeScale(obj);
        Check(BraveTime.Adds==1 && BraveTime.Clears==1 && BraveTime.Scale==.5f && BraveTime.Source==obj,"D14 null/started");
        b.sessionStarted=false;RegisterPersonalChallengeRevealTimeScale(.75f,obj);ClearPersonalChallengeRevealTimeScale(obj);
        Check(BraveTime.Adds==2 && BraveTime.Clears==2 && BraveTime.Scale==.75f && !cb.Session.SessionStarted,"D14 live stopped");
    }
    public static string Probe(){ try{Run();return "PASS "+checks;}catch(Rejected r){return "REJECT "+r.Message;} }
}
}
"@
$projection = [ordered]@{
    Context = $trees.EtgPluginContext; Routes = $trees.EtgDomainRoutes
    Wire = $trees.ChallengeRoomWire; Slice = $trees.PacketSlice; Clock = $trees.ChallengeSnapshotClockCore
    ActorWire = $trees.ActorPacketWire
    Probe = [CSharpSyntaxTree]::ParseText($fixture,$parse,'E15-projection.cs')
}
function Exercise($units) {
    $comp = [CSharpCompilation]::Create(('P3B15_' + [guid]::NewGuid().ToString('N')), [SyntaxTree[]]$units.Values, $refs, $options)
    $stream = [IO.MemoryStream]::new()
    try {
        $emit = $comp.Emit($stream)
        if (!$emit.Success) { throw ('Projection compile failed: ' + (($emit.Diagnostics | Where-Object Severity -eq Error) -join [Environment]::NewLine)) }
        $asm = [Reflection.Assembly]::Load($stream.ToArray())
        $asm.GetType('EtgMultiplayer.EtgMultiplayerPlugin',$true).GetMethod('Probe').Invoke($null,$null)
    } finally { $stream.Dispose() }
}
function Mutate($tree, $from, $to) {
    $s = $tree.GetRoot().ToFullString()
    $at = $s.IndexOf($from,[StringComparison]::Ordinal)
    if ($at -lt 0 -or $s.LastIndexOf($from,[StringComparison]::Ordinal) -ne $at) { throw "Missing/ambiguous mutation: $from" }
    [CSharpSyntaxTree]::ParseText($s.Replace($from,$to),$parse,$tree.FilePath)
}
$good = Exercise $projection
if ($good -cnotmatch '^PASS [1-9][0-9]*$') { throw "Unmodified integration: $good" }
"$good C#5 runtime checks: actual context/routes, two owners, 5 hubs, 7 pilot seams (CoreCLR recording doubles)."

# Exercise the SAME validators as the positive input. Each mutant must reject at
# its named invariant, not merely crash, fail compilation or hit a missing anchor.
$mutable = Mutate $trees.EtgPluginContext 'internal readonly IEtgConfigView Config;' 'internal IEtgConfigView Config;'
try {
    Check-Context $mutable
    throw 'Writable context accepted'
} catch { if ($_.Exception.Message -cne 'STRUCT A01/context field Config') { throw } }
'REJECT writable context: A01/config'
$noBind = Mutate $trees.Mod $bind ';'
try {
    Check-Bind (One $noBind.GetRoot().Members[0].Members EtgMultiplayerPlugin)
    throw 'Missing binding accepted'
} catch { if ($_.Exception.Message -cne 'STRUCT C07/bind-first') { throw } }
'REJECT missing binding: C07/bind-first'
$badLanguage = Mutate $trees.NativeEnemyObstacles 'internal static class NativeQuarantineObstacleRelease' 'internal class SyntaxControl { public int Value => 6; } internal static class NativeQuarantineObstacleRelease'
try {
    Check-Language @($badLanguage)
    throw 'C#6 accepted'
} catch { if (!$_.Exception.Message.StartsWith('C#5 CS8026:',[StringComparison]::Ordinal)) { throw } }
'REJECT C#6 expression body: compiler CS8026'

$controls = @(
    @('Routes','world.HandleAdmittedDownstream(packet, source);','world.HandleAdmittedUpstream(packet, source);','B04 downstream direction'),
    @('Routes','if (world == null) throw new ArgumentNullException("world");','','A02 null accepted'),
    @('Probe','else routes.SpawnEnemy(data);','else ((IEtgEnemyLifecycleRoute)owner).SpawnEnemy(data);','C06 alternate bound enemy'),
    @('Probe','if (!role.SessionStarted || !role.Hosting || role.IsClient) return;','if (!role.SessionStarted || role.Hosting || role.IsClient) return;','D13 host speed'),
    @('Probe','return sessionStarted != true;','return sessionStarted == true;','D14 null/started')
)
foreach ($m in $controls) {
    $candidate = [ordered]@{} + $projection
    $candidate[$m[0]] = Mutate $projection[$m[0]] $m[1] $m[2]
    $observed = Exercise $candidate
    if ($observed -cne ('REJECT ' + $m[3])) { throw "Expected $($m[3]), got $observed" }
    $observed
}
'PASS P3B-15: 2 infrastructure contracts, 5 hubs, 7 pilots, {0}/{0} in-memory negative controls; {1:N2}s offline.' -f (3+$controls.Count),$timer.Elapsed.TotalSeconds
