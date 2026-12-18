#requires -Version 7.0
# #2470, #2458. C# 5 production members, virtual time and in-memory endpoints only.
$ErrorActionPreference = 'Stop'
$src = Join-Path (([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')))) 'src'
. (Join-Path $PSScriptRoot '../Session/session_authority_projection.ps1')
$sourceFiles = @(Get-EtgmSourceFile $src)
function Resolve-Unit($unit) {
    $hits = $sourceFiles.Where({ $_.Name -ceq "EtgMultiplayer$unit.cs" })
    if ($hits.Count -ne 1) { throw "Expected one source for $unit, found $($hits.Count)" }
    $hits[0].FullName
}
$authority = Get-SessionAuthorityProjection (Split-Path -Parent (Resolve-Unit 'SessionAuthorityCore'))
$options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Read-Unit($unit) {
    [IO.File]::ReadAllText((Resolve-Unit $unit))
}
function Parse-Unit($unit, $parse = $options) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Read-Unit $unit), $parse, $unit)
    foreach ($d in $tree.GetDiagnostics()) { if ($d.Severity -eq 'Error') { throw "$d" } }
    $tree.GetRoot()
}

# Check physical ownership as well as the nested Peer identity in the compiled projection.
$units = @{}
$owner = @{}
foreach ($unit in 'Mod','ModReceivePump','ModNetworkHeartbeat','ModLoggingShutdown','Session') {
    $root = Parse-Unit $unit
    $types = @($root.Members | Where-Object { $_.Name.ToString() -ceq 'EtgMultiplayer' } |
        ForEach-Object Members | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' })
    if (!$types.Count) { throw "Missing plugin: $unit" }
    if ($unit -like 'Mod?*') {
        $off = $options.WithPreprocessorSymbols([string[]]@('ETGM_DIFFICULTY_OFFLINE_TEST'))
        if ((Parse-Unit $unit $off).Members.Count -or $types.Count -ne 1 -or
            $types[0].Modifiers.ToString() -cne 'public partial') { throw "Guard/partial: $unit" }
    }
    $units[$unit] = @($types | ForEach-Object Members)
    foreach ($m in $units[$unit]) {
        $names = if ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            $m.Declaration.Variables.Identifier.ValueText
        } else { $m.Identifier.ValueText }
        foreach ($name in $names) {
            if (!$name) { continue }
            if ($owner[$name] -and $owner[$name] -cne $unit) { throw "Split declaration: $name" }
            $owner[$name] = $unit
        }
    }
}
function Owns($unit, $names) {
    foreach ($name in $names.Split(' ')) {
        if ($owner[$name] -cne $unit) { throw "Expected $name in $unit, got $($owner[$name])" }
    }
}
Owns Mod 'OnApplicationQuit OnDestroy LogUpdatePhaseException HasHeartbeatDatagramCount HasHeartbeatPing RemotePoseFresh'
Owns ModReceivePump 'PumpReceive UdpCatchUpSeconds IsBudgetExemptDatagram AuthorizeReceivedDatagram ClearDeferredDatagrams DropDeferredPacketsFrom DeferredDatagram'
Owns ModNetworkHeartbeat 'Peer peers activeTransport UseUdpTransport UseSteamTransport UseHybridHostTransport TickSend SendHeartbeatBatch SendHeartbeatTo FillHeartbeatPacket'
Owns ModLoggingShutdown 'applicationQuitting OpenFileLog TickFileLog FlushFileLog CloseFileLog TickLog LogDiagnosticSnapshot DumpLinkLedger'
$protocol = (Parse-Unit Protocol).Members.Members | Where-Object { $_.Identifier.ValueText -ceq 'WireProtocol' }
$constants = @{}
foreach ($m in @($protocol.Members; $units.Mod)) {
    if ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
        foreach ($v in $m.Declaration.Variables) {
            if ($v.Identifier.ValueText -cin 'Revision','CompatibilityRevision','PluginVersion') {
                $constants[$v.Identifier.ValueText] = $v.Initializer.Value.ToString()
            }
        }
    }
}
if ($constants.Revision -cne '255' -or $constants.CompatibilityRevision -cne '410' -or
    $constants.PluginVersion -cne '"0.410.0"') { throw 'Protocol or plugin version changed' }
. (Join-Path $PSScriptRoot '../../contracts/test_simple_packet_range.ps1') -ProjectionOnly
$index = New-PacketDomainIndex
$heartbeat = @(Get-PacketOuterCases $index (Get-PacketDomainValidator $index B01) | Where-Object Name -ceq 'MsgHeartbeat')
if ($heartbeat.Count -ne 1) { throw 'Expected one heartbeat validator' }
function Select-Code($unit, $include, $exclude = '') {
    $take = $include.Split(' ')
    $skip = $exclude.Split(' ')
    foreach ($m in $units[$unit]) {
        $name = if ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            $m.Declaration.Variables[0].Identifier.ValueText
        } else { $m.Identifier.ValueText }
        if (($include -eq '*' -or $name -cin $take) -and $name -cnotin $skip) { $m.ToString() }
    }
}

$base = 'MaxPeers Magic MsgPlayerState MsgHeartbeat MsgIdentity MsgEnemySnap PacketSize HeartbeatDatagramCountSize HeartbeatPingSize HeartbeatPingTableSize ' +
    'FlagFlipX FlagBodyHidden FlagStealthed FlagAltCostume FlagMetalSkin FlagPetting FlagPilotPose EnemyOutageHoldSlack EnemyOutageRecoveryGrace ' +
    'HasHeartbeatDatagramCount HasHeartbeatPing ReplicaHeldByOutage RemotePoseFresh WritePacketHeader OnApplicationQuit OnDestroy ' +
    'packetsOut barePoseRejects poseTx poseGate envelopedPosePacketsOut localSessionLeftNatively'
$logging = 'Log applicationQuitting fileLog fileLogDirty fileLogFlushIn FileLogFlushSeconds LogBoth LogCritical TickFileLog WriteFileLog FlushFileLog DisableFileLog CloseFileLog NotePeerTrace'
$types = 'TransportState ChannelId SendResult ReceiveResult DeliveryKind TransportSendPolicy DisconnectReason ITransport IReceiveBacklogProbe ILanDrainReceive IPeerConnectionProbe PeerHandle SteamBackendKind SteamTransportCapabilities'
$code = @(
    'using System.Collections.Generic; using System.Net; using System.Net.Sockets; using System.IO; using System.Reflection; using System.Text;'
    Read-Unit ProjectileWire
    Read-Unit TransportPolicy
    $authority.Core
    Read-Unit ConnectionStateCore
    Read-Unit ReceiveLatencyCore
    'namespace EtgMultiplayer {'
    'using TransportKind = EtgMultiplayer.EtgMultiplayerPlugin.TransportKind;'
    'using CompositeHostTransport = EtgMultiplayer.EtgMultiplayerPlugin.CompositeHostTransport;'
    (Parse-Unit SessionUdpTransportOwnerCore).Members.Members | ForEach-Object ToString
    (Parse-Unit HostTransportSelectionCore).Members.Members | ForEach-Object ToString
    $protocol.ToString()
    (Parse-Unit Transport).Members.Members | Where-Object { $_.Identifier.ValueText -cin $types.Split(' ') } | ForEach-Object ToString
    'public partial class EtgMultiplayerPlugin : IHostTransportBinding {'
    $authority.Members
    Select-Code Mod $base
    New-B08Projection -Index $index -Codes $heartbeat.Opcode -ModTest
    Select-Code ModReceivePump '*' 'IsBudgetExemptDatagram'
    Select-Code ModNetworkHeartbeat '*' 'StartListen ApplyPendingConnectTarget ConnectionText ConnectionMatches'
    Select-Code ModLoggingShutdown $logging
    Select-Code Session 'ApplyRemotePlayerPacket PeerTimeout MaxLobbyCharacterIdentity'
@'
    static int checks;
    static void Check(bool ok, string what) { if (!ok) throw new Exception(what); checks++; }
    static class Time { public static float unscaledTime, realtimeSinceStartup, unscaledDeltaTime = .075f; }
    internal class Clock {
        public long ElapsedTicks;
        public TimeSpan Elapsed { get { return TimeSpan.FromTicks(10 * ElapsedTicks); } }
    }
    readonly Clock profileClock = new Clock();
    static double ProfileSeconds(long ticks) { return ticks / 1000000.0; }
    internal class Adapter : ITransport, IReceiveBacklogProbe {
        public readonly Queue<ReceivedPacket> queue = new Queue<ReceivedPacket>();
        public Clock clock;
        public int reads, rejects;
        public bool HasPendingReceive { get { return queue.Count > 0 || rejects > 0; } }
        public int MaxDatagramBytes { get { return 65507; } }
        public TransportState State { get { return TransportState.Connected; } }
        public virtual ReceiveResult Receive(out ReceivedPacket item) {
            reads++; clock.ElapsedTicks += 10; item = null;
            if (rejects > 0) { rejects--; return ReceiveResult.Rejected; }
            if (queue.Count == 0) return ReceiveResult.Empty;
            item = queue.Dequeue(); return ReceiveResult.Packet;
        }
        public SendResult TrySend(PeerHandle h, TransportSendPolicy p, byte[] b, int o, int n) { throw new NotSupportedException(); }
        public void Close(PeerHandle h, DisconnectReason r) { throw new NotSupportedException(); }
        public void Dispose() { Trace("udp"); }
    }
    class SteamSocketsTransport : Adapter {
        public int ReceiveMessagesReceived, StagedCount, StagingCapacity = 64, limit;
        public bool IsCurrentReceivedPacket(ReceivedPacket item) { return item.connectionToken == 1; }
        public void SetReceiveBatchLimit(int n) { limit = n; }
        public override ReceiveResult Receive(out ReceivedPacket item) {
            ReceiveResult result = base.Receive(out item);
            if (result != ReceiveResult.Empty) ReceiveMessagesReceived += Math.Min(2, limit);
            return result;
        }
    }
    internal enum PeerTransportOrigin { Unknown, Steam, Lan }
    internal class CompositeHostTransport : Adapter {
        public bool HasSteam = true, HasUdp = true;
        public CompositeHostTransport(ITransport u, ITransport s) {}
        public PeerTransportOrigin GetPeerOrigin(PeerHandle h) { return h.id == 1 ? PeerTransportOrigin.Steam : PeerTransportOrigin.Lan; }
    }
    enum SteamLobbyPhase { Idle, Unavailable }
    class Lobby { public SteamLobbyPhase Phase; }
    Lobby steamLobby;
    SteamSocketsTransport steamSocketsTransport;
    Guid admissionAttemptId;
    void InstallSteamTransport() {}
    ITransport SelectedSteamTransportInstance() { return steamSocketsTransport; }
    bool ParticipantSlotReserved(int slot) { return false; }
    bool LobbySeatHeld(int slot) { return false; }
    bool authorized = true, throwInHandler, profileEnabled;
    long steamUnexpectedPeers;
    readonly ReceiveLatencyCore receiveLatencyCore = new ReceiveLatencyCore();
    readonly List<byte[]> handled = new List<byte[]>();
    bool SteamPeerPacketAuthorized(PeerHandle h, byte[] data, int o, int n) { return authorized; }
    // Only opaque, deferrable work items; gameplay opcode policy and dispatch are outside this fixture.
    static bool IsBudgetExemptDatagram(byte[] data, int o, int n) { return false; }
    const int WorldEnvelopeSize = 36;
    const byte MsgWorldEnvelope=15, MsgGoopChunk=78, MsgGoopBaselineBegin=77, MsgGoopOps=80, MsgGoopRequest=81, MsgGoopBaselineApplied=82;
    void HandlePacket(byte[] data, int o, int n, PeerHandle h) {
        if (throwInHandler) throw new ObjectDisposedException("fixture");
        profileClock.ElapsedTicks += 80; handled.Add(data);
    }
    void ProfileDatagram(byte[] b, int o, int n, long a, long z) {}
    void PerfFrameItem(double n) {} void PerfReceiveBytes(int n) {} void PerfReceive(double ms) {}
    void ProfileKernelPendingBytes(int n) {} void ProfileDeferred() {} void ProfileLog() {}
    void NoteUntoleratedDrop(Peer p, byte t, string why) { throw new Exception(why); }
    EtgMultiplayerPlugin() {
        Log = new ManualLogSource();
        int bound; SocketError error; string log;
        Check(sessionUdp.TryStartListen(1, true, out bound, out error, out log), "in-memory UDP bind");
        udpTransport.clock = profileClock;
        hostTransportSelection.SelectUdp(this);
    }
    ReceivedPacket Park(int id) {
        var p = new ReceivedPacket { peer = new PeerHandle { id = id } };
        deferredDatagrams.Enqueue(new DeferredDatagram(p, profileClock.ElapsedTicks));
        deferredQueueBytes += p.count; return p;
    }
    void Backlog(bool client) {
        if (client) SetManualPeer(new PeerHandle { id = 1 });
        var items = new List<ReceivedPacket>();
        int frames = client ? 260 : 2;
        long maxWork = 0;
        for (int f = 0; f < frames; f++) {
            for (int j = 0; j < 74; j++) {
                var p = new ReceivedPacket();
                items.Add(p); udpTransport.queue.Enqueue(p);
            }
            udpTransport.reads = 0;
            long start = profileClock.ElapsedTicks;
            PumpReceive();
            long work = profileClock.ElapsedTicks - start;
            maxWork = Math.Max(maxWork, work);
            Check(work <= (client && f != 0 ? 9090 : 3090) && udpTransport.reads <= 200, "hard/count deadline");
            if (f == 0) Check(work > 3000 && pumpDeferred > 0 && udpClientReceiveLimited == client, "soft deferral / arm");
            if (client && f == 1) Check(work > 3000, "client catch-up");
        }
        for (int i = 0; i < 4 && (udpTransport.queue.Count + deferredDatagrams.Count > 0); i++) PumpReceive();
        Check(packetsIn == items.Count && handled.Count == items.Count && pumpOverflow == 0, "physical receives");
        Check(!udpClientReceiveLimited && deferredQueueBytes == 0 && deferredDrainedPackets == pumpDeferred, "drain accounting");
        for (int i = 0; i < items.Count; i++)
            if (items[i].releases != 1 || handled[i] != items[i].buffer) throw new Exception("lease or ordering");
        Console.WriteLine("PUMP client={0} frames={1} ordered/released={2} maxWork={3}us deferred={4}", client, frames, items.Count, maxWork, pumpDeferred);
    }
    void ReceiveAndRoute() {
        Check(MaxDatagramsPerFrame == 200 && DeferredQueueCapacity == 1024 && DeferredQueueByteCapacity == 2097152, "bounds");
        Check(ReceiveSoftSeconds == .002f && ReceiveHardSeconds == .003f && UdpCatchUpSeconds(.020f) == 0 &&
            Math.Abs(UdpCatchUpSeconds(2) + ReceiveHardSeconds - .009) < .000001, "deadlines");
        udpTransport.rejects = 205; PumpReceive();
        Check(receiveRejected == 200 && udpTransport.rejects == 5, "attempt limit");
        var old = Park(1); var keep = Park(2); DropDeferredPacketsFrom(old.peer);
        Check(old.releases == 1 && keep.releases == 0 && deferredQueueBytes == 8, "old peer only");
        activeTransport = udpTransport;
        Check(keep.releases == 0, "same adapter preserves queue");
        steamSocketsTransport = new SteamSocketsTransport { clock = profileClock, rejects = 101 };
        Check(UseSteamTransport() && keep.releases == 1 && deferredQueueBytes == 0, "switch releases queue");
        PumpReceive();
        Check(receivePhys == 200 && steamSocketsTransport.rejects == 1, "native batch limit");
        steamSocketsTransport.rejects = 0;
        var retired = Park(1); var closed = Park(1); closed.Owner.IsClosed = true;
        var inbound = new ReceivedPacket(); steamSocketsTransport.queue.Enqueue(inbound);
        authorized = false; PumpReceive();
        Check(retired.releases == 1 && closed.releases == 1 && inbound.releases == 1 &&
            steamUnexpectedPeers == 2 && handled.Count == 0, "owner and authorization recheck");
        authorized = true;
        var stale = Park(1); stale.connectionToken = 2;
        var current = Park(1); current.connectionToken = 1; PumpReceive();
        Check(stale.releases == 1 && current.releases == 1 && handled.Count == 1 && handled[0] == current.buffer, "generation");
        var interrupted = new ReceivedPacket(); steamSocketsTransport.queue.Enqueue(interrupted);
        throwInHandler = true; PumpReceive();
        Check(interrupted.releases == 1, "finally");
        SeedSessionAuthority(host:true); Check(!UseUdpTransport() && activeTransport == steamSocketsTransport, "bound transport");
        SeedSessionAuthority(host:false); Check(UseUdpTransport() && UseHybridHostTransport() && UsesUdpTransport && UsesSteamTransport, "hybrid");
        Check(IsSteamPeerHandle(old.peer) && PeerOriginOf(keep.peer) == PeerTransportOrigin.Lan, "origin");
    }

    // Minimal Unity and gameplay endpoints for the full TickSend and ApplyRemotePlayerPacket methods.
    class ConfigEntry<T> { public T Value; }
    internal class RoomHandler {} internal class RoomFootprint {} internal class GenAuthoritySendState {} internal class SuperhotSample {}
    internal class CheckpointSender {} internal class PlayerViewport {} internal class TransactionLedger {} internal class EnvironmentTransactionLedger {}
    internal class RemotePoseGate {} internal class PlayoutClock {} internal class PlayoutHistory {}
    internal class PositionSampleHistory {
        public PositionSampleHistory(float dt) {}
        public static bool IsSeqNewer(uint x, uint y) { throw new NotSupportedException(); }
        public void Add(float x, float y, float t, uint s) { throw new NotSupportedException(); }
    }
    internal struct Color { public Color(float a, float b, float c, float d) {} }
    internal struct Vector2 {
        public static Vector2 zero; public float sqrMagnitude;
        public static Vector2 ClampMagnitude(Vector2 v, float n) { throw new NotSupportedException(); }
        public static Vector2 operator /(Vector2 v, float n) { throw new NotSupportedException(); }
    }
    internal struct Vector3 {
        public float x,y,z; public static Vector3 zero;
        public Vector3(float a, float b, float c) { x=a; y=b; z=c; }
        public static Vector3 operator -(Vector3 a, Vector3 b) { throw new NotSupportedException(); }
        public static explicit operator Vector2(Vector3 a) { throw new NotSupportedException(); }
    }
    static class Mathf {
        public static float Min(float a, float b) { return Math.Min(a,b); }
        public static float Max(float a, float b) { return Math.Max(a,b); }
        public static int Clamp(int n, int a, int b) { return Math.Min(b, Math.Max(a,n)); }
        public static float Clamp(float n, float a, float b) { return Math.Min(b, Math.Max(a,n)); }
        public static float Round(float x) { return (float)Math.Round(x); }
        public static int RoundToInt(float x) { return (int)Math.Round(x); }
    }
    internal class Transform { public Vector3 position, localPosition; }
    internal class Renderer { public bool enabled = true; }
    internal class tk2dBaseSprite {
        public bool FlipX; public Renderer renderer; public Transform transform;
        public T GetComponent<T>() { return default(T); }
    }
    internal class tk2dSpriteAnimationClip { public string name; }
    internal class tk2dSpriteAnimation { public tk2dSpriteAnimationClip[] clips; public int GetClipIdByName(string s) { return -1; } }
    internal class tk2dSpriteAnimator { public tk2dSpriteAnimationClip CurrentClip; public tk2dSpriteAnimation Library; public int CurrentFrame; }
    internal class Health { public bool IsVulnerable; }
    internal class PlayerController {
        public int characterIdentity; public tk2dBaseSprite sprite; public Health healthHaver;
        public bool IsStealthed, IsUsingAlternateCostume, IsPetting;
        public object gameObject = new object(); public Transform transform = new Transform();
    }
    class GameManager { public static GameManager Instance; public bool IsLoadingLevel; public PlayerController PrimaryPlayer; }
    static class CompatShadowCharacter { public static bool IsCustomIdentity(int id) { return false; } }
    static class FloorWindowState { public static string PoseGate(bool a, bool b, bool c) { return null; } }
    bool ClientFloorEstablished() { return true; }
    bool GhostWantsShip() { return false; }
    static byte ClassifyOverrideAnimationLibrary(PlayerController p, tk2dSpriteAnimation library) { return OverrideAnimNone; }
    static bool PlayablePoseClip(tk2dSpriteAnimationClip clip) { return clip != null; }
    static int PoseClipIndexByName(tk2dSpriteAnimationClip[] clips, string name) {
        for (int i = 0; i < clips.Length; i++) if (clips[i] != null && clips[i].name == name) return i;
        return -1;
    }
    static class EnemyChildPlayback {
        public static int ReadFrame(tk2dSpriteAnimator animator) { return animator.CurrentFrame; }
    }
    bool LocalMetalSkinActive(PlayerController p) { return false; }
    tk2dSpriteAnimation PilotPoseLibrary;
    bool ClientUplinkMuted, pendingStartSeen, verboseLogs;
    Guid participantId;
    float identityAnnounceTimer, followLoadTimer;
    const ushort NoRemoteGun = 0;
    // Only the pose prefix is exercised. Footers and actual transport submission are seams.
    const byte OverrideAnimNone = 0;
    const int PlayerStatePacketSize = PacketSize + 8;
    readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
    void WriteWeaponFooter(byte[] b) {} void WriteRoomFootprint(byte[] b) {}
    byte[] lastPose;
    void SendLocalPose(byte[] b, ushort floor) { lastPose = b; }
    byte[] BuildIdentityPacket(byte slot, byte id, Guid participant) { return null; }
    SendResult SendTo(byte[] b, PeerHandle to) { return SendResult.Sent; }
    void HandleIdentityAnnouncement(byte[] b, PeerHandle h) { throw new NotSupportedException(); }
    void LogPoseAvailability(Peer p, bool on, string why, uint seq) { throw new NotSupportedException(); }
    void Heartbeats() {
        Type peer = typeof(EtgMultiplayerPlugin).GetNestedType("Peer", BindingFlags.NonPublic);
        Check(peer == typeof(Peer) && peer.IsNestedAssembly && peer.IsSealed &&
            peer.FullName == "EtgMultiplayer.EtgMultiplayerPlugin+Peer", "nested peer");
        var h = new PeerHandle { id = 1 };
        var p = new Peer { assignedSlot = 1, rttMs = 41, datagramsSentTo = 7 };
        peers.Add(h, p);
        SeedSessionAuthority(host:true); cfgSendRateHz = new ConfigEntry<float> { Value = 4f };
        Time.unscaledTime = Time.realtimeSinceStartup = 1f;
        TickSend(.125f); Check(heartbeatAttempts == 0 && poseTx == 0, "send not due");
        TickSend(.125f);
        byte[] packet = p.heartbeatPacket;
        Check(heartbeatAttempts == 1 && poseTx == 0 && packet.Length == 45 && packet[4] == MsgHeartbeat &&
            BitConverter.ToUInt32(packet,24) == 7 && packet[36] == 1 && DisplayedPingMs(1) == 41, "foyer heartbeat");
        // Receive validation accepts the legacy base and arbitrary optional tails.
        Check(PacketSize == 24, "heartbeat base");
        for (int length = 0; length <= WireProtocol.DatagramBudget + 1; length++) {
            byte[] beat = new byte[length], padded = new byte[length + 18];
            Array.Copy(packet, beat, Math.Min(length, packet.Length));
            Buffer.BlockCopy(beat, 0, padded, 17, length);
            bool expected = length >= 24;
            Check(IsCompletePacket(beat) == expected && IsCompletePacket(padded, 17, length) == expected, "heartbeat validity");
            CheckDomains(beat, padded, 17, expected, false);
        }
        var client = new EtgMultiplayerPlugin(); client.SeedSessionAuthority(slot:1); client.SetManualPeer(h);
        var remote = new Peer { hasPos = true, poseSeq = 42, lastPacketTime = .25f };
        client.remotePlayers[0] = remote;
        foreach (int length in new int[] { 24, 27, 28, 35, 36, 44, 45 }) {
            byte[] prefix = new byte[length]; Array.Copy(packet, prefix, length);
            client.ApplyRemotePlayerPacket(prefix, 0, h);
            Check(remote.hasPos && remote.lastPacketTime == .25f && remote.poseSeq == 42, "pose age and sequence");
            Check(remote.hasDatagramBaseline == (length >= 28) && HasHeartbeatPing(prefix) == (length >= 36) &&
                client.DisplayedPingMs(1) == (length >= 45 ? 41 : -1), "optional heartbeat fields");
        }
        Check(client.heartbeatCountAbsent == 2 && client.RemotePoseFresh(remote), "short tails");
        GameManager.Instance = new GameManager { PrimaryPlayer = new PlayerController { IsPetting = true } };
        for (int i=0; i<3; i++) TickSend(.25f);
        Check(poseTx == 3 && heartbeatAttempts == 1 && (lastPose[6] & FlagPetting) != 0, "gameplay pose cadence");
        uint before = playerStateSourceTick; TickSend(.25f);
        Check(poseTx == 4 && heartbeatAttempts == 2 && playerStateSourceTick > before && playerStateSendSeq == 4 &&
            packet == p.heartbeatPacket && packet[36] == 0, "one-second heartbeat and reused buffer");
        Time.unscaledTime = 6f; TickSend(5f);
        Check(heartbeatAttempts == 3 && packet[36] == 1 && poseTx == 5 && sendAccumulator <= .25f, "stalled frame / report interval");
        Check(!client.RemotePoseFresh(remote), "heartbeat cannot refresh stale pose");
        localSessionLeftNatively = true; TickSend(5f);
        Check(poseTx == 5 && heartbeatAttempts == 3, "leave silences sends");
        Time.unscaledTime = 22f; Check(client.DisplayedPingMs(1) < 0, "report expiry");
    }

    // Retain the actual Unity entry bodies and file logger. Model the external writer, events and teardown.
    static readonly List<string> trace = new List<string>();
    internal static void Trace(string step) { trace.Add(step); }
    class ManualLogSource {
        public void LogWarning(string value) { throw new Exception(value); }
        public void LogInfo(string value) {} public void LogError(string value) {}
    }
    class MemoryLog : StreamWriter {
        public MemoryLog() : base(new MemoryStream()) {}
        public override void Close() { Trace("close"); base.Close(); }
    }
    static class Application {
        public static event Action onBeforeRender { add {} remove { Trace("render"); } }
        public static event Action logMessageReceived { add {} remove { Trace("logs"); } }
    }
    void AllocBeforeRenderProbe() {} void RecoveryChallengeSceneLoaded() {} void CaptureNativeFloorError() {}
    object playerImpactEmitters, kickableKickAudioEmitters, crestConversation;
    static class OwnedAudioEmitter { public static void DestroyPools(object first, object second) {} }
    class Coalescer { public void Clear() {} }
    readonly Coalescer stateCoalescer = new Coalescer();
    static class DrawSmoothing { public static void ClearAll() {} }
    void ReleaseNetworkPanelInputLock() {} void CloseCrestConversation(object c) {}
    void TickNpcResponses(bool force) {} void TickNpcConversationLocks(bool force) {}
    void ClearGoopBaselineSender() {} void DisposeFoyerLobbyUi() {} void ClearMinimapDockTooltipCache() {}
    void ClearSettlementIconCache() {} void ClearNativeNetworkMenu() {}
    void ClearGhosts() {} void ClearEnemies() {} void ClearShadowPlayers() {}
    void SteamSessionTeardown(string why) { Trace("steam"); }
    void UninstallSteamBridge() { Trace("bridge"); }
    void DumpFrameSeries() { Trace("series"); }
    void AllocRecorderFlush(string why) { Trace(why); }
    void ShutdownRecoveryWriter() { Trace("writer"); }
    void Shutdown(bool quit) {
        trace.Clear();
        fileLog = new MemoryLog();
        var item = Park(1);
        LogBoth("buffered"); TickFileLog(.25f); Check(fileLogDirty, "delayed log");
        LogCritical("flush"); Check(!fileLogDirty, "critical flush");
        if (quit) OnApplicationQuit();
        OnDestroy();
        string expected = (quit ? "writer quit render" : "render writer") +
            " scene destroy logs steam bridge udp series close";
        Check(string.Join(" ", trace.ToArray()) == expected, "shutdown order: " + string.Join(" ", trace.ToArray()));
        Check(item.releases == 1 && udpTransport == null && fileLog == null && applicationQuitting == quit, "shutdown state");
        CloseFileLog("again"); Check(trace.Count == expected.Split(' ').Length, "close once");
    }
    public static string Verify() {
        new EtgMultiplayerPlugin().Backlog(true);
        new EtgMultiplayerPlugin().Backlog(false);
        new EtgMultiplayerPlugin().ReceiveAndRoute();
        new EtgMultiplayerPlugin().Heartbeats();
        new EtgMultiplayerPlugin().Shutdown(true);
        new EtgMultiplayerPlugin().Shutdown(false);
        return "STAGE6_7_8_15 PASS checks=" + checks + " failures=0 wire=255/410/0.410.0 C#5 in-memory; native=false";
    }
}
    internal sealed class UdpTransport : EtgMultiplayerPlugin.Adapter {
        public int PendingBytes { get { return queue.Count * 8; } }
        public int DeferredDrains;
        public bool TryBind(int port, int attempts, out int bound, out SocketError error, out string log) {
            bound=port; error=SocketError.Success; log=""; return true;
        }
    }
    public class Pool { public bool IsClosed; }
    public class ReceivedPacket {
        public Pool Owner = new Pool();
        public PeerHandle peer = new PeerHandle { id = 1 };
        public byte[] buffer = new byte[8];
        public int offset, count = 8, releases;
        public ulong connectionToken;
        public double receivedAt = double.NaN;
        public void Release() { if (++releases != 1) throw new Exception("double release"); }
    }
}
namespace UnityEngine.SceneManagement {
    static class SceneManager {
        public static event Action sceneLoaded { add {} remove { EtgMultiplayer.EtgMultiplayerPlugin.Trace("scene"); } }
    }
}
'@
) -join [Environment]::NewLine
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/warn:0'
[EtgMultiplayer.EtgMultiplayerPlugin]::Verify()
