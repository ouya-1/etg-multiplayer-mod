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

# Select declarations from their runtime owners; exercise the plugin's real receive/log bindings.
$units = @{}
foreach ($unit in 'Mod','ModReceivePump','ModNetworkHeartbeat','ModLoggingShutdown','Session','ChallengeRoomTransport','PerfSwitches','SteamBridge','GoopWire') {
    $type = switch ($unit) {
        ModReceivePump {'DatagramReceiveFlow'}; ModLoggingShutdown {'ShutdownLogFlow'}; GoopWire {'GoopWire'}
        default {'EtgMultiplayerPlugin'}
    }
    $units[$unit] = @((Parse-Unit $unit).Members.Members | Where-Object { $_.Identifier.ValueText -ceq $type } | ForEach-Object Members)
    if (!$units[$unit].Count) { throw "No members for $type in $unit" }
}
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
if ($constants.Revision -cne '255' -or $constants.CompatibilityRevision -cne '412' -or
    $constants.PluginVersion -cne '"0.412.0"') { throw 'Protocol or plugin version changed' }
. (Join-Path $PSScriptRoot '../../contracts/test_simple_packet_range.ps1') -ProjectionOnly
$index = New-PacketDomainIndex
$heartbeat = @(Get-PacketOuterCases $index (Get-PacketDomainValidator $index B01) | Where-Object { ($_.Name -split '\.')[-1] -ceq 'MsgHeartbeat' })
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
    'packetsOut barePoseRejects poseTx poseGate envelopedPosePacketsOut sessionFloorFollow localSessionLeftNatively'
$logging = 'Log applicationQuitting fileLog ModLoggingShutdownTailState modLoggingShutdownTail LogBoth LogCritical TickFileLog WriteFileLog FlushFileLog DisableFileLog CloseFileLog NotePeerTrace'
$types = 'TransportState ChannelId SendResult ReceiveResult DeliveryKind TransportSendPolicy DisconnectReason ITransport IReceiveBacklogProbe ILanDrainReceive IPeerConnectionProbe PeerHandle SteamBackendKind SteamTransportCapabilities'
$code = @(
    'using System; using System.Collections.Generic; using System.Net; using System.Net.Sockets; using System.IO; using System.Reflection; using System.Text;'
    Read-Unit ProjectileWire
    Read-Unit TransportPolicy
    $authority.Core
    Read-Unit ConnectionStateCore
    Read-Unit ReceiveLatencyCore
    (Parse-Unit SessionAdmissionTransitionsCore).Members | ForEach-Object ToString
    'namespace EtgMultiplayer { internal sealed class SessionFloorFollowStateCore {'
    $departure = (Parse-Unit SessionFloorFollowStateCore).Members.Members.Members
    foreach ($name in 'localSessionLeftNatively','LeftNatively','SilenceNativeLeave') {
        $node = @($departure | Where-Object { $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name })
        if ($node.Count -ne 1) { throw "Missing departure member: $name" }
        $node[0].ToString()
    }
    '} }'
    'namespace EtgMultiplayer {'
    'using TransportKind = EtgMultiplayer.EtgMultiplayerPlugin.TransportKind;'
    'using CompositeHostTransport = EtgMultiplayer.EtgMultiplayerPlugin.CompositeHostTransport;'
    'using Time = EtgMultiplayer.EtgMultiplayerPlugin.Time;'
    'using SteamSocketsTransport = EtgMultiplayer.EtgMultiplayerPlugin.SteamSocketsTransport;'
    'using ManualLogSource = BepInEx.Logging.ManualLogSource;'
    'using tk2dBaseSprite = EtgMultiplayer.EtgMultiplayerPlugin.tk2dBaseSprite;'
    'using tk2dSpriteAnimator = EtgMultiplayer.EtgMultiplayerPlugin.tk2dSpriteAnimator;'
    'using tk2dSpriteAnimationClip = EtgMultiplayer.EtgMultiplayerPlugin.tk2dSpriteAnimationClip;'
    (Parse-Unit SessionUdpTransportOwnerCore).Members.Members | ForEach-Object ToString
    (Parse-Unit HostTransportSelectionCore).Members.Members | ForEach-Object ToString
    (Parse-Unit LocalPoseRefsCore).Members.Members | ForEach-Object ToString
    (Parse-Unit PlayerArmorDrop).Members.Members | Where-Object { $_.Identifier.ValueText -ceq 'ArmorDropSequenceGateCore' } | ForEach-Object ToString
    'internal static class GoopWire {'
    Select-Code GoopWire 'MsgGoopBaselineBegin MsgGoopChunk MsgGoopOps MsgGoopRequest MsgGoopBaselineApplied'
    '} internal sealed class DatagramReceiveFlow {'
    Select-Code ModReceivePump '*' 'IsBudgetExemptDatagram'
    # Budget-exemption policy is not exercised: these synthetic datagrams carry opaque work.
    'internal static bool IsBudgetExemptDatagram(byte[] b, int o, int n) { return false; } }'
    'internal sealed class ShutdownLogFlow {'
    Select-Code ModLoggingShutdown 'State fileLogDirty fileLogFlushIn FileLogFlushSeconds WriteFileLog TickFileLog FlushFileLog DisableFileLog CloseFileLog NotePeerTrace'
    '}'
    $protocol.ToString()
    (Parse-Unit Transport).Members.Members | Where-Object { $_.Identifier.ValueText -cin $types.Split(' ') } | ForEach-Object ToString
    'public partial class EtgMultiplayerPlugin : IHostTransportBinding, DatagramReceiveFlow.IPort {'
    $authority.Members
    Select-Code Mod $base

    foreach ($m in $units.ChallengeRoomTransport) {
        if ([string]$m.ExplicitInterfaceSpecifier.Name -ceq 'EtgMultiplayer.DatagramReceiveFlow.IPort') { $m.ToString() }
    }
    Select-Code ChallengeRoomTransport 'pendingDatagramDelay currentDatagramQueueDelay SampleArrivalTime receiveFlow packetsIn pumpDeferred pumpOverflow deferredDrainedPackets deferredDatagrams deferredQueueBytes udpClientReceiveLimited receiveRejected receivePhys MaxDatagramsPerFrame DeferredQueueCapacity DeferredQueueByteCapacity ReceiveSoftSeconds ReceiveHardSeconds ClearDeferredDatagrams DropDeferredPacketsFrom PumpReceive'
    Select-Code SteamBridge 'steamUnexpectedPeers NoteUnexpectedSteamPeer'
    Select-Code ModNetworkHeartbeat '*' 'StartListen ApplyPendingConnectTarget ConnectionText ConnectionMatches'
    Select-Code PerfSwitches $logging
    Select-Code Session 'sessionAdmission ApplyRemotePlayerPacket PeerTimeout MaxLobbyCharacterIdentity'
@'
    static int checks;
    static void Check(bool ok, string what) { if (!ok) throw new Exception(what); checks++; }
    internal static class Time { public static float unscaledTime, realtimeSinceStartup, unscaledDeltaTime = .075f; }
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
    internal class SteamSocketsTransport : Adapter {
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

    readonly ReceiveLatencyCore receiveLatencyCore = new ReceiveLatencyCore();
    readonly List<byte[]> handled = new List<byte[]>();
    long lastDispatchTick;
    bool SteamPeerPacketAuthorized(PeerHandle h, byte[] data, int o, int n) { return authorized; }
    // Only opaque, deferrable work items; gameplay opcode policy and dispatch are outside this fixture.
    internal static class ReceiveOpcode {
        internal const int WorldEnvelopeSize = EtgMultiplayerPlugin.WorldEnvelopeSize;
        internal const byte MsgWorldEnvelope=EtgMultiplayerPlugin.MsgWorldEnvelope, MsgEnemySnap=EtgMultiplayerPlugin.MsgEnemySnap;
        internal const byte MsgGoopBaselineBegin=GoopWire.MsgGoopBaselineBegin, MsgGoopChunk=GoopWire.MsgGoopChunk,
            MsgGoopOps=GoopWire.MsgGoopOps, MsgGoopRequest=GoopWire.MsgGoopRequest, MsgGoopBaselineApplied=GoopWire.MsgGoopBaselineApplied;
    }
    const int WorldEnvelopeSize = 36;
    const byte MsgWorldEnvelope=15, MsgGoopChunk=78, MsgGoopBaselineBegin=77, MsgGoopOps=80, MsgGoopRequest=81, MsgGoopBaselineApplied=82;
    void HandlePacket(byte[] data, int o, int n, PeerHandle h) {
        if (throwInHandler) throw new ObjectDisposedException("fixture");
        lastDispatchTick = profileClock.ElapsedTicks;
        profileClock.ElapsedTicks += 80; handled.Add(data);
    }
    void ProfileDatagram(byte[] b, int o, int n, long a, long z) {}
    void PerfFrameItem(double n) {} void PerfReceiveBytes(int n) {} void PerfReceive(double ms) {}
    void ProfileKernelPendingBytes(int n) {} void ProfileDeferred() {} void ProfileLog() {}
    void NoteUntoleratedDrop(Peer p, byte t, string why) { throw new Exception(why); }
    EtgMultiplayerPlugin() {
        Log = new BepInEx.Logging.ManualLogSource();
        int bound; SocketError error; string log;
        Check(sessionUdp.TryStartListen(1, true, out bound, out error, out log), "in-memory UDP bind");
        udpTransport.clock = profileClock;
        hostTransportSelection.SelectUdp(this);
    }
    ReceivedPacket Park(int id) {
        var p = new ReceivedPacket { peer = new PeerHandle { id = id } };
        deferredDatagrams.Enqueue(new DatagramReceiveFlow.DeferredDatagram(p, profileClock.ElapsedTicks));
        receiveFlow.deferredQueueBytes += p.count; return p;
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
        Check(ReceiveSoftSeconds == .002f && ReceiveHardSeconds == .003f && DatagramReceiveFlow.UdpCatchUpSeconds(.020f) == 0 &&
            Math.Abs(DatagramReceiveFlow.UdpCatchUpSeconds(2) + ReceiveHardSeconds - .009) < .000001, "deadlines");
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
        var current = Park(1); current.connectionToken = 1;
        long queuedAt = profileClock.ElapsedTicks; profileClock.ElapsedTicks += 250000;
        PumpReceive();
        // The fixture substitutes gameplay dispatch. Consume the pump's real recorded delay
        // at this seam; this does not exercise the full session-to-pose dispatch chain.
        pendingDatagramDelay.BeginPacket(out currentDatagramQueueDelay);
        float arrival = SampleArrivalTime();
        pendingDatagramDelay.BeginPacket(out currentDatagramQueueDelay);
        Check(stale.releases == 1 && current.releases == 1 && handled.Count == 1 && handled[0] == current.buffer &&
            arrival == Time.unscaledTime - (float)ProfileSeconds(lastDispatchTick - queuedAt) &&
            SampleArrivalTime() == Time.unscaledTime, "generation and one-shot queued arrival");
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
        sessionFloorFollow.SilenceNativeLeave(); TickSend(5f);
        Check(poseTx == 5 && heartbeatAttempts == 3, "leave silences sends");
        Time.unscaledTime = 22f; Check(client.DisplayedPingMs(1) < 0, "report expiry");
    }

    // Retain the actual Unity entry bodies and file logger. Model the external writer, events and teardown.
    static readonly List<string> trace = new List<string>();
    internal static void Trace(string step) { trace.Add(step); }
}
}
namespace BepInEx.Logging {
    internal class ManualLogSource {
        public void LogWarning(string value) { throw new Exception(value); }
        public void LogInfo(string value) {} public void LogError(string value) {}
    }
}
namespace EtgMultiplayer {
    public partial class EtgMultiplayerPlugin {
    class MemoryLog : StreamWriter {
        public int flushes;
        public override void Flush() { flushes++; base.Flush(); }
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
        var writer = new MemoryLog(); fileLog = writer;
        var item = Park(1);
        LogBoth("buffered"); TickFileLog(.25f); Check(writer.flushes == 0, "delayed log");
        LogCritical("flush");
        string text = writer.Encoding.GetString(((MemoryStream)writer.BaseStream).ToArray());
        using (var lines = new StringReader(text)) {
            string first = lines.ReadLine(), second = lines.ReadLine();
            Check(writer.flushes == 1 && first != null && first.Substring(first.IndexOf(' ') + 1) == "buffered" &&
                second != null && second.Substring(second.IndexOf(' ') + 1) == "flush" && lines.ReadLine() == null,
                "critical flush: expected one flush with buffered then flush");
        }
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
        return "STAGE6_7_8_15 PASS checks=" + checks + " failures=0 wire=255/412/0.412.0 C#5 in-memory; native=false";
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
$packetCodes = @($heartbeat.Opcode)
# Join the current packet dispatcher's independently owned types to the Stage 6 harness.
# Both projections intentionally share the same plugin and the same wire definitions.
$packetSource = Complete-B08StageUnit 'namespace EtgMultiplayer { class Stage6Fixture {} }' Stage6Fixture $packetCodes @()
$code = Expand-SessionCleanup $code ([IO.File]::ReadAllText((Join-Path $src 'Session/EtgMultiplayerSession.cs')))
$stageRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($code).GetRoot()
$stageTypes = @($stageRoot.Members.Members | Where-Object Identifier)
$stageFields = @($stageTypes | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' } |
    ForEach-Object Members | ForEach-Object { $_.Declaration.Variables.Identifier.ValueText } | Where-Object { $_ })
$packetRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($packetSource).GetRoot()
$omit = foreach ($type in $packetRoot.Members.Members) {
    if ($type.Identifier.ValueText -ceq 'EtgMultiplayerPlugin') {
        foreach ($member in $type.Members) {
            if ($member.Identifier.ValueText -ceq 'Legacy' -or
                @($member.Declaration.Variables.Identifier.ValueText | Where-Object { $_ -cin $stageFields }).Count) { $member }
        }
    } elseif ($type.Identifier.ValueText -cin $stageTypes.Identifier.ValueText) { $type }
}
foreach ($node in $omit | Sort-Object SpanStart -Descending) { $packetSource = $packetSource.Remove($node.SpanStart, $node.Span.Length) }
$code += [Environment]::NewLine + $packetSource
Add-Type -ErrorAction Continue -ErrorVariable compilerErrors -TypeDefinition $code -CompilerOptions '/langversion:5','/warn:0'
if ($compilerErrors) { throw ($compilerErrors -join [Environment]::NewLine) }
[EtgMultiplayer.EtgMultiplayerPlugin]::Verify()
