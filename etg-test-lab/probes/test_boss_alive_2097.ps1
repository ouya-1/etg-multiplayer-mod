#requires -Version 7.0
param([switch]$Baseline, [string]$ChildrenSource, [switch]$InMemoryTransport)
$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../..')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')

function Product([string]$File) {
    if ($Baseline) {
        $lines = git --no-lazy-fetch -C $root show "db9d91da:src/$File"
        if ($LASTEXITCODE) { throw "Missing baseline: $File" }
        return $lines -join "`n"
    }
    if ($ChildrenSource -and $File -eq 'EtgMultiplayerBossChildren.cs') {
        return [IO.File]::ReadAllText((Resolve-Path -LiteralPath $ChildrenSource).Path)
    }
    $hits = @(Get-ChildItem "$root/src" -Recurse -File -Filter $File)
    if ($hits.Count -ne 1) { throw "Missing or ambiguous $File" }
    for ($p = $hits[0].FullName; $p; $p = [IO.Path]::GetDirectoryName($p)) {
        if ([IO.File]::GetAttributes($p) -band [IO.FileAttributes]::ReparsePoint) { throw "Reparse source: $p" }
    }
    [IO.File]::ReadAllText($hits[0].FullName)
}
function Parse([string]$Source) {
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Source).GetRoot()
}
function Members($Type, [string[]]$Names) {
    foreach ($name in $Names) {
        $matches = @($Type.Members | Where-Object {
            $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name
        })
        if ($matches.Count -ne 1) { throw "Missing or ambiguous: $name" }
        $matches[0]
    }
}
function Plugin([string]$File) {
    $source = Product $File
    if (!$Baseline -and $File -eq 'EtgMultiplayerBosses.cs') {
        $holder = (Parse $source).Members.Members.Members | Where-Object { $_.Identifier.ValueText -ceq 'BossesState' }
        $source = $source.Replace($holder.ToString(),($holder.Members -join [Environment]::NewLine)).Replace('bossesState.', '')
    }
    (Parse $source).Members.Members | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' }
}
function Standalone([string]$File, [string]$Name) {
    $types = @((Parse (Product $File)).Members.Members | Where-Object { $_.Identifier.ValueText -ceq $Name })
    if ($types.Count -ne 1 -or $types[0].Modifiers.ToString() -cne 'internal static') { throw "Missing standalone $Name in $File" }
    $types[0]
}
function Model-NativeFrameRead([string]$Source) {
    $start = $Source.IndexOf('RevealGuideCombatActor(actor);')
    $end = $Source.IndexOf('frames.Add(frame);')
    if ($start -lt 0 -or $end -le $start) { throw 'Host frame sampler boundary not found' }
    $Source.Substring(0, $start) + 'BossFrame frame = ReadFixtureNativeFrame(entry.Key, actor);' + $Source.Substring($end)
}

$boss = Plugin 'EtgMultiplayerBosses.cs'
$children = Plugin 'EtgMultiplayerBossChildren.cs'
$childrenPublisher = (Members $children 'BroadcastBossChildren').ToString()
$members = @(Members $boss @('MsgBossState','BossRecordSize','BossPacketFlagHostManualCamera',
    'BossPacketFlagHostLockToRoom','BossPacketFlagHostPitTilesBlocked','BossPacketFlagHostSpotlight',
    'BossPacketFlagHostBlankLimited','bossSendTimer','bossSequence',
    'bossSendCandidateFrames','bossSendAcceptedTogether','bossSendNoBarLogged','bossSendSeenIds','BossFrame'))
if ($Baseline) {
    $visual = Plugin 'EtgMultiplayerBossActorVisuals.cs'
    $parts = Plugin 'EtgMultiplayerReplicaParts.cs'
    $members += Members $visual @('BroEnrageActiveField','BroOverheadInstanceField','BroOverheadTimerField',
        'BossActorVisualState','bossActorVisuals','bossActorVisualSent','bossActorVisualDropped','TickBossActorVisuals',
        'DropBossActorVisual','DropBossActorVisualObjects','ClearBossActorVisuals')
    $members += Members $parts 'BodyPrefabIndex'
} else {
    $parts = Plugin 'EtgMultiplayerBeholsterChildren.cs'
    $members += Members $parts 'scratchBossParts'
    $replay = Standalone 'EtgMultiplayerBossActorVisuals.cs' 'BroEnrageVisualReplay'
    $replayMembers = Members $replay @('ActorState','GetOrCreate','Capture','DropObjects','Drop','Clear')
    $orchestrator = Standalone 'EtgMultiplayerReplicaParts.cs' 'ReplicaPartsOrchestrator'
    $orchestratorMembers = Members $orchestrator @('FloatBytesUnion','WriteSingleLittleEndian','ReplicaPartsWrite32',
        'BossReplicaPartSendCadenceCore','BodyPrefabIndex','CaptureBossParts')
    $members += Members $parts @('BroEnrageActiveField','BroOverheadInstanceField','BroOverheadTimerField',
        'bossActorVisuals','bossActorVisualSent','bossActorVisualDropped','TickBossActorVisuals','DropBossActorVisual','ClearBossActorVisuals')
}
$members += Members $parts @('bossPartsSequence','BroadcastBossParts')
$members += Members $children @('BossChildrenRetirement','bossChildrenRetirements','HasMirroredBossChildren')
$members += $childrenPublisher
if ($Baseline) {
    $members += Members $boss @('hostBossPitTilesBlocked','hostBossPitTilesRoom')
    $members += Members $parts 'bossPartsSendTimer'
    $tick = Members $boss 'TickBossSync'
    $hostBranch = @($tick.Body.Statements | Where-Object { $_.Condition -and $_.Condition.ToString() -ceq '!IsClient' })
    if ($hostBranch.Count -ne 1 -or $hostBranch[0].Statement.Statements[-1].ToString() -ne 'return;') { throw 'Baseline host dispatch changed' }
    $members += 'private void TickHostBossSync(float dt) ' + $hostBranch[0].Statement.ToString()
    $members += Model-NativeFrameRead ((Members $boss 'BroadcastBossState').ToString())
} else {
    $lease = (Parse (Product 'EtgMultiplayerBossRoomViewLeaseCore.cs')).Members.Members
    $members += 'private sealed class BossRoomViewLeaseCore {' + ((Members $lease @('hostBossPitTilesBlocked','hostBossPitTilesRoom','PitTilesBlocked','PitTilesRoom')) -join "`n") + '}'
    $members += Members $boss 'bossRoomViewLease'
    $members += Members $parts 'bossReplicaPartCadence'
    $members += Members $boss @('hostBossCandidates','hostBossFrames','BossStateClearRepeats','hostBossStateClearRemaining','HasLiveBosses',
        'TrackHostBossCandidate','TrackHostBossState','RemoveHostBossCandidate','ClearHostBossState',
        'BroadcastBossState','SendHostBossState','TickHostBossSync','HandleBossState','BossIntroFieldsValid',
        'RecordBossIntroFlags','bossIntroFlagsSeen','bossFrames','incomingBossFrames','bossReceivedAt',
        'bossRxAccepted','bossRxInvalidLogged','bossRxIntroInvalid','bossRxIntroInvalidLogged',
        'bossHostManualCamera','bossHostLockToRoom','bossHostPitTilesBlocked','bossHostSpotlight','bossHostBlankLimited',
        'HasActiveBossHealthBarInRoom','UpdateClientBossBars','ClearBossBars','bossBarRoom','bossBarHealth','bossBarSignature',
        'bossBarUpdates','bossBarClears')
    $members += Members $boss @('GetBossStatePacket','bossStatePackets','bossBarHostDiagAt',
        'bossIntroDummyMissLogged','bossScratchSignature','SameBossBars','BossBarKey')
    $members += Members (Plugin 'EtgMultiplayerCombat.cs') 'IsFinite'
    # Blank caps are a separate game subsystem. Surface any caught boss exceptions
    # instead of turning them into successful fixture steps.
    $members += 'void UpdateHostBlankBossCapEncounter() {} void UpdateBlankBossCapTick() {}'
    $members += 'void LogUpdatePhaseException(string phase, Exception ex) { throw new InvalidOperationException(phase, ex); }'
    $members += Members (Plugin 'EtgMultiplayerGullIntroPresentation.cs') 'GullEnemyGuid'
    $members += Model-NativeFrameRead ((Members $boss 'CollectHostBossFrames').ToString())
    $mod = Plugin 'EtgMultiplayerModEnemyLifecycle.cs'
    $world = Plugin 'EtgMultiplayerWorld.cs'
    $bind = (Members $world 'BindEnemyState').ToString()
    $registration = (Members $mod 'OnEnemyEnabled').ToString()
    $sweep = (Members $mod 'BroadcastEnemySnap').ToString()
    if (!$registration.Contains('BindEnemyState(id, st);') -or !$bind.Contains('enemyStates[id] = st;') -or !$registration.Contains('TrackHostBossCandidate(id, st);') -or
        !$sweep.Contains('RemoveHostBossCandidate(removeIds[i]);') -or
        !(Members $mod 'ClearEnemies').ToString().Contains('ClearBossState();') -or
        !(Members $boss 'ClearBossState').ToString().Contains('ClearHostBossState();') -or
        !(Members $boss 'TickBossSync').ToString().Contains('TickHostBossSync(dt);')) { throw 'Boss lifecycle wiring missing' }
    $promotion = [regex]::Match($sweep, '(?s)if \(!dead && health != null && health\.HasHealthBar.*?TrackHostBossState\(kv\.Key, kv\.Value\);')
    if (!$promotion.Success) { throw 'Boss promotion hook missing' }
    $members += 'private void RefreshFixtureBoss(KeyValuePair<int, EnemyState> kv) { HealthHaver health = kv.Value.actor.healthHaver; bool dead = health != null && health.IsDead; ' + $promotion.Value + ' }'
}
$fixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot '../offline/World/BossAlive2097Tests.cs'))
$fixture = $fixture.Replace('Console.WriteLine($"BOSS-IDLE old={baseline} smalls={smalls} ticks={ticks} smallScans={scans} packets={sent} allocated={allocated}B");',
    'Console.WriteLine("BOSS-IDLE old={0} smalls={1} ticks={2} smallScans={3} packets={4} allocated={5}B", baseline, smalls, ticks, scans, sent, allocated);')
$fixture = $fixture.Replace('Console.WriteLine($"BOSS-CLEAR-UDP PASS successfulEmptySends=3 dropped={dropped} barClearSimMs={settledAfter * 1000:F0} staleRejected={client.bossRxStale} quietTicks=4000 quietAllocated={allocated}B");',
    'Console.WriteLine("BOSS-CLEAR-UDP PASS successfulEmptySends=3 dropped={0} barClearSimMs={1:F0} staleRejected={2} quietTicks=4000 quietAllocated={3}B", dropped, settledAfter * 1000, client.bossRxStale, allocated);')
$fixture = $fixture.Replace('value is IntVector2 other && this == other', 'value is IntVector2 && this == (IntVector2)value')
# Confine both sockets to loopback; the original loss and delivery checks remain intact.
$fixture = $fixture.Replace('new UdpClient(AddressFamily.InterNetwork)', 'new UdpClient(new IPEndPoint(IPAddress.Loopback, 0))')
$fixture = $fixture.Replace('byte[] datagram = relay.Receive(ref observedSender);',
    'byte[] datagram = relay.Receive(ref observedSender); Check(IPAddress.IsLoopback(observedSender.Address), "sender must be loopback");')
$fixture = $fixture.Replace('public static GameUIRoot Instance;', 'public static GameUIRoot Instance; public static bool HasInstance { get { return Instance != null; } }')
$fixture = $fixture.Replace('UpdateClientBossBars(visible, room, visible.Count == 0 ? "" : "77");',
    'var signature = new List<long>(); if (visible.Count != 0) signature.Add(BossBarKey(77, 0)); UpdateClientBossBars(visible, room, signature);')
# The normal test keeps its real loopback sockets. In offline mode feed the very
# same send/receive, deliberate loss, cadence and stale-state checks through
# addressed, copy-on-send mailboxes instead; no socket is constructed.
if ($InMemoryTransport) {
    if ($fixture -match 'System\.Net\.Sockets\s*\.|\bnew\s+(?:Socket|TcpClient|TcpListener)\s*\(') { throw 'In-memory fixture must not create a real socket.' }
    $transportUsing = 'using UdpClient = EtgMultiplayer.BossMemoryDatagram;'
    $fixture = $fixture.Replace('BOSS-CLEAR-UDP PASS', 'BOSS-CLEAR-IN-MEMORY PASS')
    $fixture += @'
namespace EtgMultiplayer {
    internal sealed class BossMemoryDatagram : IDisposable
    {
        private static readonly Dictionary<IPEndPoint, BossMemoryDatagram> bound = new Dictionary<IPEndPoint, BossMemoryDatagram>();
        private static int nextPort = 12000;
        private readonly System.Collections.Concurrent.BlockingCollection<KeyValuePair<IPEndPoint, byte[]>> inbox =
            new System.Collections.Concurrent.BlockingCollection<KeyValuePair<IPEndPoint, byte[]>>();
        internal readonly IPEndPoint LocalEndPoint;
        internal BossMemoryDatagram Client { get { return this; } }
        internal int ReceiveTimeout { get; set; }
        internal BossMemoryDatagram(IPEndPoint address)
        {
            LocalEndPoint = new IPEndPoint(address.Address, address.Port == 0 ? nextPort++ : address.Port);
            bound.Add(LocalEndPoint, this);
        }
        internal int Send(byte[] data, int length, IPEndPoint destination)
        {
            byte[] copy = new byte[length];
            Buffer.BlockCopy(data, 0, copy, 0, length);
            bound[destination].inbox.Add(new KeyValuePair<IPEndPoint, byte[]>(LocalEndPoint, copy));
            return copy.Length;
        }
        internal byte[] Receive(ref IPEndPoint sender)
        {
            KeyValuePair<IPEndPoint, byte[]> message;
            if (!inbox.TryTake(out message, ReceiveTimeout)) throw new TimeoutException("No fixture datagram");
            sender = message.Key;
            return message.Value;
        }
        public void Dispose() { bound.Remove(LocalEndPoint); inbox.Dispose(); }
    }
}
'@
} else {
    $transportUsing = 'using System.Net.Sockets;'
}
$source = 'using System; using System.Collections.Generic; using System.Net; using System.Reflection; using System.Runtime.InteropServices; using System.Text;' + $transportUsing + "`n" + $fixture
$source += "`nnamespace EtgMultiplayer { partial class EtgMultiplayerPlugin {`n" + ($members -join "`n") + "`n}}`n"
if (!$Baseline) {
    $source += (Product 'EtgMultiplayerActorPacketWire.cs')
    $source += 'namespace HarmonyLib { internal static class AccessTools { public static System.Reflection.FieldInfo Field(System.Type type, string name) { return type.GetField(name, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static); } } }'
    $source += "`nnamespace EtgMultiplayer { internal static class BroEnrageVisualReplay {`n" + ($replayMembers -join "`n") + "`n}}`n"
    $source += "`nnamespace EtgMultiplayer { internal static class ReplicaPartsOrchestrator {`n" + ($orchestratorMembers -join "`n") + "`n}}`n"
}
foreach ($wire in 'EtgMultiplayerProjectileWire.cs','EtgMultiplayerBossPartsWire.cs',
        'EtgMultiplayerBossActorVisualWire.cs','EtgMultiplayerBossPresentationLifetime.cs') {
    $source += "`n" + ((Parse (Product $wire)).Members.ToFullString() -join "`n")
}
# Compile the assembled fixture in memory with strict C#5 and report all diagnostics.
$parseOptions = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
if (!$Baseline) { $parseOptions = $parseOptions.WithPreprocessorSymbols([string[]]@('CANDIDATE')) }
$trees = [Microsoft.CodeAnalysis.SyntaxTree[]]@([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source,$parseOptions))
$refs = [Microsoft.CodeAnalysis.MetadataReference[]]@(
    [AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES').Split([IO.Path]::PathSeparator) |
        ForEach-Object { [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($_) }
)
$options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new(
    [Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary).WithOptimizationLevel([Microsoft.CodeAnalysis.OptimizationLevel]::Release)
$program = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('BossAlive2097',$trees,$refs,$options)
$stream = [IO.MemoryStream]::new()
$result = $program.Emit($stream)
if (!$result.Success) { throw (($result.Diagnostics | Where-Object Severity -eq Error) -join [Environment]::NewLine) }
$null = [Reflection.Assembly]::Load($stream.ToArray())
[EtgMultiplayer.EtgMultiplayerPlugin]::Run([bool]$Baseline, $childrenPublisher.Contains('in hostBossCandidates'))
