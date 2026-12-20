#requires -Version 7.0
# B07 / #2491: run two independent production pumps with one deterministic, in-memory fixture.
param([ValidatePattern('^[a-fA-F0-9]{7,40}$')][string]$Baseline = '68f9f7f9')
$ErrorActionPreference = 'Stop'
$repo = ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')))
. (Join-Path $repo 'tools/test_input_index.ps1')
$commit = git --no-optional-locks -C $repo rev-parse --verify "$Baseline^{commit}"
if ($LASTEXITCODE) { throw "Unknown local baseline: $Baseline" }
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (!(Test-Path -LiteralPath $csc)) { $csc = "$env:WINDIR\Microsoft.NET\Framework\v4.0.30319\csc.exe" }
$options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)

# Get each projection's own dependencies. Never check out the baseline over the worktree.
$oldPaths = @(git --no-optional-locks -C $repo ls-tree -r --name-only $commit -- src)
if ($LASTEXITCODE) { throw "Unable to enumerate $commit" }
$oldLayout = !($oldPaths -like '*/EtgMultiplayerReceiveLatencyCore.cs')
$newFiles = @(Get-ChildItem -LiteralPath (Join-Path $repo 'src') -Recurse -File -Force -Filter '*.cs')
function Unit($name, $leaf = "EtgMultiplayer$name.cs") {
    if (!$revision) {
        $files = $newFiles.Where({ $_.Name -ceq $leaf })
        if ($files.Count -ne 1 -or $files[0].LinkType) { throw "Expected one regular $leaf under src" }
        return [IO.File]::ReadAllText($files[0].FullName)
    }
    $paths = @($oldPaths -clike "*/$leaf")
    if ($paths.Count -ne 1) { throw "Expected one $leaf in $revision" }
    $relative = $paths[0]
    $lines = git --no-optional-locks -C $repo cat-file blob "${revision}:$relative"
    if ($LASTEXITCODE) { throw "Missing $relative in $revision" }
    $lines -join [Environment]::NewLine
}

function Members($unit, $names, $owner = 'EtgMultiplayerPlugin') {
    $keys = $names.Split(' ')
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Unit $unit), $options)
    $types = $tree.GetRoot().Members.Members | Where-Object { $_.Identifier.ValueText -ceq $owner }
    $code = @(foreach ($m in $types.Members) {
        $id = if ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            $m.Declaration.Variables[0].Identifier.ValueText
        } else { $m.Identifier.ValueText }
        if ($id -cin $keys) { $m.ToString() }
    })
    if ($code.Count -ne $keys.Count) { throw "Unexpected production members in $unit / $owner : $names" }
    $code
}

function Wire($name, $fields = 'Message', $file = $name) {
    "static class $name {"
    Members $file $fields $name
    '}'
}

function Dependencies {
    'using System; using System.Collections.Generic; using System.Diagnostics; using System.Net.Sockets;'
    # Keep PacketSlice's file-level using before the projected namespaces.
    # The current MsgRocketEnd aliases the wire constant; Before owns its literal.
    if (!$revision) {
        Unit PacketSlice
        Unit RocketPacketWire 'RocketPacketWire.cs'
    }
    if (!$revision -or !$oldLayout) { Unit ReceiveLatencyCore }
    'namespace EtgMultiplayer {'
    Wire WireProtocol 'MsgWorldEnvelope MsgEnemyTransmogrify DatagramBudget EnvelopeSize' Protocol
    Wire ProjectileReflectionDeliveryWire PacketKind ProjectileReflectionDelivery
    Wire DeathStreamWire MsgEnemyDeath
    if (!$revision -or ($oldPaths -clike '*/EtgMultiplayerActorPacketWire.cs')) {
        Wire EnemySnapWire
        Wire ActorPacketWire 'MsgEnemySpawn MsgEnemyRemove'
    }
    if (!$revision -or ($oldPaths -clike '*/EtgMultiplayerEnemyShardFxWire.cs')) { Wire EnemyShardFxWire }
    $goop = 'MsgGoopOps MsgGoopRequest MsgGoopBaselineBegin MsgGoopChunk MsgGoopBaselineEnd MsgGoopBaselineApplied'
    Wire GoopWire $goop
    Wire AuthoredAudioDeliveryWire Message AuthoredAudioDelivery
    Wire CompatExploderVfxWire Message CompatExploderVfx
    Wire BabyDragunWire 'Message MsgBabyDragunPose'
    Wire LichCosmicWire 'MsgLichCosmic Message'
    Wire EnemyLaserWire MsgEnemyLaser
    Wire GhostShotWire 'MsgGhostShotIntent MsgGhostShotState MsgGhostShotEnd'
    foreach ($wire in 'DaggerReticleWire','TreadnaughtPresentationWire','BeholsterChargeWire','EnemyExplosionWire',
        'StatueEyeWire','GullOutroWire','ReinforcementVfxWire','ProjectileReflectionTransportWire','HelicopterDeathWire',
        'RoomLightingWire','BashelliskDeathWire','MimicBeamWire','DragunIntroWire','EnemyTransmogrifyWire',
        'EnemyDeathDropWire','EnemyFormWire','ProjectileDestroyAudioWire','EnemyChildPoseWire') { Wire $wire }
    if ($flowBridge) { 'public partial class EtgMultiplayerPlugin : IHostTransportBinding, DatagramReceiveFlow.IPort {' }
    elseif ($standaloneSelection) { 'public partial class EtgMultiplayerPlugin : IHostTransportBinding {' }
    else { 'public partial class EtgMultiplayerPlugin {' }
    if ($flowBridge) {
        $portMembers = foreach ($ref in $index.Compilation.GetTypeByMetadataName('EtgMultiplayer.EtgMultiplayerPlugin').DeclaringSyntaxReferences) {
            $ref.GetSyntax([Threading.CancellationToken]::None).Members
        }
        foreach ($m in $portMembers) {
            $source = $m.ToString()
            if ($m.Identifier.ValueText -ceq 'ReceiveOpcode' -or
                [string]$m.ExplicitInterfaceSpecifier.Name -ceq 'EtgMultiplayer.DatagramReceiveFlow.IPort' -or
                ($m -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $source -cmatch '\b(receiveFlow|DatagramReceiveFlow)\b') -or
                $m.Identifier.ValueText -cin @('PumpReceive','ClearDeferredDatagrams','DropDeferredPacketsFrom','InnerTypeOf','IsBudgetExemptDatagram','UdpCatchUpSeconds')) { $source }
        }
    }
    'internal partial class SteamSocketsTransport {'
    Members SteamSocketsTransport 'ReceiveBatchSlots receiveBatchLimit ReceiveBatchLimit StagingCapacity' SteamSocketsTransport
    Observe (Members SteamSocketsTransport SetReceiveBatchLimit SteamSocketsTransport) '(?=receiveBatchLimit = limit;)' 'Trace("limit", limit);'
    Members SteamSocketsTransport 'PeerRecord byPeerId StateConnected disposed transportFatal pumpSerial clock TryGetRecord' SteamSocketsTransport
    Observe (Members SteamSocketsTransport IsCurrentReceivedPacket SteamSocketsTransport) 'if \(packet == null \|\| disposed \|\| transportFatal\) return false;' 'Trace("generation", packet.receivePumpSerial, packet.connectionToken);'
    '}'
    Members Mod 'MsgPlayerState MsgEnemySnap MsgEnemySpawn MsgEnemyRemove'
    Members Goop $goop
    Members World 'MsgWorldEnvelope MsgEnemyDeath WorldEnvelopeSize'
    Members Projectiles 'MsgProjectileSnapshot MsgProjectileRemove'
    Members PlayerShots MsgPlayerShotEnds
    Members PlayerMeshes MsgPlayerMeshEnds
    Members RocketSync MsgRocketEnd
    Members EnemyShardFx MsgEnemyShardBurst
    Members Profiler ProfileSeconds
    if ($revision -and $oldLayout) {
        Members Profiler 'perfSlowReceiveFrames perfWorstHandlerMs perfWorstHandlerType'
    } else {
        Members Profiler receiveLatencyCore
    }
    Members ModNetworkHeartbeat ('TransportKind activeTransportKind activeTransport boundReceiveTransport ' +
        'udpTransport hybridHostTransport UsesSteamTransport UsesUdpTransport IsSteamPeerHandle TransportReady')
    if ($ownedTransport) {
        Members ModNetworkHeartbeat 'sessionUdp hostTransportSelection'
        if ($standaloneSelection) { Members ModNetworkHeartbeat 'Udp ListenFailed Active' }
        else { Members HostTransportSelectionCore HostTransportSelectionCore }
        $bridge = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Unit SteamBridge),$options).GetRoot()
        if ($revision -and $bridge.Members.Members.Members.Identifier.ValueText -ccontains 'steamUnexpectedPeers') {
            # A historical getter depends on the original disposition owner of that revision.
            Members SteamBridge 'steamRoomDisposition steamUnexpectedPeers'
            '}'
            $disposition = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Unit SteamRoomDispositionCore),$options).GetRoot()
            $disposition.Members[0].Members[0].ToString()
            '}'
        } else {
            Members SteamBridge 'steamUnexpectedPeers NoteUnexpectedSteamPeer'
            '}}'
        }
    } else { '}}' }
}

function Observe($code, $anchor, $probe) {
    $hits = [regex]::Matches($code, $anchor)
    if ($hits.Count -ne 1) { throw "Expected one trace point: $anchor" }
    $code.Insert($hits[0].Index + $hits[0].Length, $probe)
}

$fixture = @'
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
namespace UnityEngine { }
namespace EtgMultiplayer {
public partial class EtgMultiplayerPlugin {
    static int checks, frames, leases, events;
    static EtgMultiplayerPlugin current;
    static void Check(bool ok, string label) {
        if (!ok) throw new Exception(label);
        checks++;
    }
    static void Trace(params object[] items) {
        Console.WriteLine(string.Join("|", items));
        events++;
    }
    class Clock {
        public long us;
        public long ElapsedTicks { get { return us * Stopwatch.Frequency / 1000000; } }
        public TimeSpan Elapsed { get { return TimeSpan.FromTicks(us * 10); } }
    }
    internal static class Time {
        public static float unscaledDeltaTime;
        public static float realtimeSinceStartup { get { return current.profileClock.us / 1000000f; } }
        public static float unscaledTime { get { return 5f + realtimeSinceStartup; } }
    }
    readonly Clock profileClock = new Clock();
    readonly Queue<Read> reads = new Queue<Read>();
    readonly List<ReceivedPacket> issued = new List<ReceivedPacket>();
    readonly HashSet<ReceivedPacket> released = new HashSet<ReceivedPacket>();
    readonly Dictionary<byte[], ReceivedPacket> byBuffer = new Dictionary<byte[], ReceivedPacket>();
    readonly List<long> handled = new List<long>();
    readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
    class Peer {}
    bool IsClient, listenFailed, profileEnabled = true, authorized = true;
#if P2_TRANSPORT_OWNER
    long bytes;
#else
    long steamUnexpectedPeers, bytes;
#endif
    int attemptsSeen, remainingSeen, processedSeen, finished, logs, drops;
    int handlerUs, pendingUs;
    Exception handlerFault, deferFault;
    SteamSocketsTransport steamSocketsTransport;
    internal enum PeerTransportOrigin { Lan, Steam }

    class Read {
        public ReceiveResult result;
        public ReceivedPacket item;
        public int us, physical, staged;
        public Action after;
    }
    internal class Adapter : ITransport, IReceiveBacklogProbe {
        public TransportState State { get; set; }
        public int MaxDatagramBytes { get; set; }
        public bool HasPendingReceive { get { return current.reads.Count > 0; } }
        public Adapter() { State = TransportState.Connected; MaxDatagramBytes = 1200; }
        public ReceiveResult Receive(out ReceivedPacket packet) {
            var r = HasPendingReceive ? current.reads.Dequeue() : new Read();
            packet = r.item;
            Trace("read", r.result, packet == null ? 0 : packet.receivePumpSerial, r.us, r.physical, r.staged);
            current.profileClock.us += r.us;
            var s = current.steamSocketsTransport;
            if (s != null) {
                if (r.physical > s.limit) throw new Exception("exceeded requested Steam batch");
                s.ReceiveMessagesReceived += r.physical;
                s.StagedCount = r.staged;
            }
            if (r.after != null) r.after();
            return r.result;
        }
        public SendResult TrySend(PeerHandle h, TransportSendPolicy p, byte[] b, int o, int n) { throw new NotSupportedException(); }
        public void Close(PeerHandle h, DisconnectReason why) { throw new NotSupportedException(); }
        public void Dispose() {}
    }
#if P3_STANDALONE_UDP
    internal class TraceUdpAdapter : Adapter {
#else
    internal sealed class UdpTransport : Adapter {
#endif
        public int DeferredDrains, probes, pending;
#if P2_TRANSPORT_OWNER
        // Bind the deterministic in-memory adapter, never a socket.
        public bool TryBind(int port,int count,out int bound,out SocketError error,out string log) {
            bound=port; error=SocketError.Success; log=""; return true;
        }
#endif
        public int PendingBytes { get { probes++; Trace("pending", pending); return pending; } }
    }
    internal partial class SteamSocketsTransport : Adapter {
        public long ReceiveMessagesReceived;
        public int StagedCount;
        public int limit { get { return ReceiveBatchLimit; } }
        public SteamSocketsTransport() {
            clock = delegate { return current.profileClock.Elapsed.TotalSeconds; };
            pumpSerial = 1;
            byPeerId.Add(1, new PeerRecord { Accepted = true, State = StateConnected, Token = 1,
                PumpSerial = pumpSerial, PumpOwnershipConfirmed = true });
        }
        void ReconcileOwnedRecord(PeerRecord record, double now) { throw new NotSupportedException("native reconcile"); }
        void RecomputeState() { throw new NotSupportedException("native state"); }
    }
    internal class CompositeHostTransport : Adapter, ILanDrainReceive {
        public string drainInputs = "";
#if P2_TRANSPORT_OWNER
        public bool HasUdp, HasSteam;
        public CompositeHostTransport(ITransport lan,ITransport steam) { HasUdp=lan!=null; HasSteam=steam!=null; }
#endif
        public PeerTransportOrigin GetPeerOrigin(PeerHandle h) {
            return h.endpoint == null ? PeerTransportOrigin.Steam : PeerTransportOrigin.Lan;
        }
        public ReceiveResult Receive(out ReceivedPacket packet, ref bool drained) {
            drainInputs += drained ? "1" : "0";
            Trace("LAN", drained);
            drained = true;
            return base.Receive(out packet);
        }
    }
    EtgMultiplayerPlugin(TransportKind kind = TransportKind.Udp) {
        current = this;
        Time.unscaledDeltaTime = .08f;
#if P2_TRANSPORT_OWNER
        if (kind != TransportKind.Steam) {
            int bound; SocketError error; string log;
            if (!sessionUdp.TryStartListen(1,true,out bound,out error,out log)) throw new Exception("fixture bind");
        }
        if (kind != TransportKind.Udp) steamSocketsTransport=new SteamSocketsTransport();
        if (!hostTransportSelection.TrySelectHost(this,steamSocketsTransport)) throw new Exception("fixture transport");
#else
        activeTransportKind = kind;
        if (UsesUdpTransport) udpTransport = new UdpTransport();
        if (UsesSteamTransport) steamSocketsTransport = new SteamSocketsTransport();
        if (kind == TransportKind.Hybrid) activeTransport = hybridHostTransport = new CompositeHostTransport();
        else if (kind == TransportKind.Steam) activeTransport = steamSocketsTransport;
        else activeTransport = udpTransport;
#endif
        Trace("start", kind);
    }
    void ReplaceHybrid() {
#if P2_TRANSPORT_OWNER
        // Expire the fake Steam leg; the real selector binds exactly one replacement composite.
        hybridHostTransport.HasSteam=false;
        if (!hostTransportSelection.TrySelectHost(this,steamSocketsTransport)) throw new Exception("fixture rebind");
#else
        activeTransport = hybridHostTransport = new CompositeHostTransport();
#endif
    }
    static byte[] Header(byte type, bool wrapped, int offset, int length = 8) {
        byte[] b = new byte[offset + length + (wrapped ? WorldEnvelopeSize : 0)];
        if (wrapped) {
            Write(b, offset, MsgWorldEnvelope);
            b[offset + 32] = (byte)length; b[offset + 33] = (byte)(length >> 8);
            offset += WorldEnvelopeSize;
        }
        Write(b, offset, type);
        return b;
    }
    static void Write(byte[] b, int o, byte type) {
        b[o] = 0x45; b[o+1] = 0x54; b[o+2] = 0x47; b[o+3] = 0x4D; b[o+4] = type;
    }
    const byte Bulk = 0x0E, State = 0x35, Heartbeat = 0x02;
    ReceivedPacket Packet(byte type = Bulk, bool wrapped = false, int length = 8, int id = 1) {
        byte[] b = Header(type, wrapped, 3, length);
        var p = new ReceivedPacketPool().Rent(b.Length);
        Buffer.BlockCopy(b, 0, p.buffer, 0, b.Length);
        p.receivePumpSerial = issued.Count + 1; p.offset = 3; p.count = b.Length - 3; p.receivedAt = double.NaN;
        p.peer = new PeerHandle { id = id, endpoint = UsesUdpTransport ? new IPEndPoint(IPAddress.Loopback, 1) : null };
        issued.Add(p); byBuffer.Add(p.buffer, p);
        Trace("rent", p.receivePumpSerial, p.count);
        return p;
    }
    void Add(ReceivedPacket p, int us = 0, int physical = 0, int staged = 0, Action after = null) {
        reads.Enqueue(new Read { result = ReceiveResult.Packet, item = p, us = us, physical = physical, staged = staged, after = after });
    }
    void Park(ReceivedPacket p) {
#if RECEIVE_FLOW
        receiveFlow.deferredDatagrams.Enqueue(new DatagramReceiveFlow.DeferredDatagram(p, profileClock.ElapsedTicks));
        receiveFlow.deferredQueueBytes += p.count;
#else
        deferredDatagrams.Enqueue(new DeferredDatagram(p, profileClock.ElapsedTicks));
        deferredQueueBytes += p.count;
#endif
    }
    internal static void RecordRelease(ReceivedPacket p) {
        if (!current.released.Add(p)) throw new Exception("double release");
        Trace("release", p.receivePumpSerial);
        leases++;
    }
    internal void RecordBudget(int attempts, int remaining, int processed) {
        attemptsSeen = attempts; remainingSeen = remaining; processedSeen = processed;
        Trace("budget", attempts, remaining, processed, deferredDatagrams.Count, deferredQueueBytes, receivePreferDeferred);
    }
    bool SteamPeerPacketAuthorized(PeerHandle h, byte[] b, int o, int n) {
        Trace("authorize", h.id, authorized); return authorized;
    }
    void HandlePacket(byte[] b, int o, int n, PeerHandle h) {
        var p = byBuffer[b];
        if (p.Owner == null || p.offset != o || p.count != n || !p.peer.Equals(h)) throw new Exception("lease or slice");
        Trace("handle", p.receivePumpSerial, InnerTypeOf(b, o, n), pendingDatagramQueueDelay.ToString("R"));
        handled.Add(p.receivePumpSerial);
        profileClock.us += handlerUs;
        if (handlerFault != null) throw handlerFault;
    }
    void ProfileDatagram(byte[] b, int o, int n, long start, long arrived) {
        Trace("profile", byBuffer[b].receivePumpSerial, o, n, start, arrived);
    }
    void PerfReceiveBytes(int n) { Trace("bytes", n); bytes += n; }
    void ProfileKernelPendingBytes(int n) { Trace("kernel", n); profileClock.us += pendingUs; }
    void ProfileDeferred() { Trace("defer"); if (deferFault != null) throw deferFault; }
    void PerfFrameItem(double ms) { Trace("item", ms.ToString("R")); }
    void PerfReceive(double ms) { Trace("finish", ms.ToString("R"), released.Count); finished++; }
    void LogBoth(string line) { Trace("log", line); logs++; }
    void NoteUntoleratedDrop(Peer p, byte type, string why) { Trace("drop", p != null, type, why); drops++; }
    void Frame(bool propagate = false) {
        Trace("frame", ++frames, profileClock.us);
        bool escaped = false;
        try { PumpReceive(); }
        catch (InvalidOperationException e) { if (!propagate || e != handlerFault) throw; escaped = true; }
        Check(escaped == propagate, "unexpected exception boundary");
        long queued = 0;
        foreach (var d in deferredDatagrams) {
            if (released.Contains(d.Packet)) throw new Exception("released before drain");
            queued += d.Packet.count;
            Trace("queued", d.Packet.receivePumpSerial, d.ReceivedTicks);
        }
        Check(deferredQueueBytes == queued, "queue byte total");
        Trace("end", profileClock.us, packetsIn, bytes, snapReadFromSocket, goopChunkReadFromSocket, goopChunkHandedToPacket,
            receiveFatal, receiveRejected, pumpUnattributed, steamUnexpectedPeers, receivePhys, receiveStaged, receiveStagedFrames,
            deferredDrainedPackets, deferredDrainedBytes, deferredQueueBytes, pumpDeferred, pumpOverflow, pumpOverflowBytes,
            pumpHardStop, goopChunkPumpDeferred, goopChunkBacklogDrops, goopBaselineBacklogDrops, goopOpBacklogDrops,
            pumpFramesWithLeftover, pumpLeftoverPeak, pumpLeftoverEpochPeak, goopChunkPumpLeftover,
            receivePreferDeferred, udpClientReceiveLimited, receiveLatencyCore.WorstType, receiveLatencyCore.WorstMs.ToString("R"),
            receiveLatencyCore.SlowFrames, string.Join(",", slowHandlerSamples), released.Count, finished);
    }
    void Done() {
        ClearDeferredDatagrams();
        Check(reads.Count == 0 && issued.Count == released.Count && deferredQueueBytes == 0, "leaked or unread packet");
        foreach (var p in issued) if (!released.Contains(p) || p.Owner != null) throw new Exception("pool lease");
    }

    // This checks the real receive policy, not packet validity. Exercise unwrapped, sliced and
    // enveloped type selection separately, including the policy's aggregate-state inspection.
    static void Policy() {
        var mask = new StringBuilder();
        for (int i = 0; i < 256; i++) {
            byte[] whole = Header((byte)i, false, 0), slice = Header((byte)i, false, 3), world = Header((byte)i, true, 3);
            bool exempt = IsBudgetExemptDatagram(whole, 0, whole.Length);
            Check(exempt == IsBudgetExemptDatagram(slice, 3, slice.Length-3), "slice " + i);
            Check(exempt == IsBudgetExemptDatagram(world, 3, world.Length-3), "world " + i);
            mask.Append(exempt ? '1' : '0');
        }
        Trace("exempt", mask);
        foreach (byte t in new byte[] { Heartbeat, AuthoredAudioDeliveryWire.Message, MsgEnemySnap, MsgEnemyDeath,
            MsgGoopChunk, MsgGoopOps, MsgGoopBaselineApplied, MsgPlayerShotEnds, GhostShotWire.MsgGhostShotState })
            Check(mask[t] == '1', "expected exemption " + t);
        Check(mask[0] == '0' && mask[Bulk] == '0' && mask[State] == '0', "non-exempt traffic");
        foreach (bool realtime in new[] { true, false }) {
            byte[] b = Header(0x2C, true, 3, 28);
            int o = 3 + WorldEnvelopeSize;
            b[o+5] = 1; b[o+6] = 2; b[o+8] = b[o+18] = 8;
            Write(b, o+10, State); Write(b, o+20, realtime ? MsgEnemySnap : State);
            Check(IsBudgetExemptDatagram(b, 3, b.Length-3) == realtime, "enveloped state aggregate");
        }
    }
    static void Deadlines() {
        Check(MaxDatagramsPerFrame == 200 && DeferredQueueCapacity == 1024 && DeferredQueueByteCapacity == 2097152,
            "count and byte budgets");
        Check(ReceiveSoftSeconds == .002f && ReceiveHardSeconds == .003f && UdpCatchUpSeconds(.02f) == 0 &&
            Math.Abs(ReceiveHardSeconds + UdpCatchUpSeconds(.04f) - .006) < .000001 &&
            Math.Abs(ReceiveHardSeconds + UdpCatchUpSeconds(.08f) - .009) < .000001, "UDP catch-up limits");
        var p = new EtgMultiplayerPlugin { IsClient = true };
        var parked = p.Packet(Bulk, true);
        p.Add(p.Packet(), 2000); p.Add(p.Packet(), 1); p.Add(parked, 1000); p.Frame();
        Check(p.handled.Count == 2 && p.deferredQueueBytes == 44 && parked.Owner != null && p.bytes == 60 &&
            p.attemptsSeen == 3 && p.processedSeen == 3 && p.udpClientReceiveLimited, "soft 2000/2001 and ownership");
        p.profileClock.us += 16000;
        p.Add(p.Packet(), 7999); p.Add(p.Packet(), 2); p.Add(p.Packet(), 1000); p.Frame();
        Check(parked.Owner == null && p.handled.Count == 5 && p.deferredDrainedBytes == 44 && p.deferredQueueBytes == 8 &&
            p.packetsIn == 6 && p.bytes == 84 && p.udpClientReceiveLimited, "catch-up 7999/8001 and 9001");
        p.Frame();
        Check(p.udpTransport.DeferredDrains == 2 && !p.udpClientReceiveLimited && p.pumpHardStop == 2 &&
            p.packetsIn == 6 && p.handled.Count == 6, "drain without recount; Empty disarms");
        p.Done();

        p = new EtgMultiplayerPlugin();
        p.Add(p.Packet(), 3000); p.Add(p.Packet(MsgGoopChunk, true), 1); p.Add(p.Packet(), 0); p.Frame();
        Check(p.handled.Count == 2 && p.reads.Count == 1 && p.goopChunkReadFromSocket == 1 &&
            p.goopChunkHandedToPacket == 1 && p.pumpHardStop == 1 && !p.udpClientReceiveLimited, "hard 3000/3001");
        p.pendingUs = 3001; p.Frame();
        Check(p.reads.Count == 1 && p.attemptsSeen == 0 && p.pumpHardStop == 2, "second hard check before read");
        p.pendingUs = 0; p.Frame(); p.Done();
    }
    static void Budgets() {
        var p = new EtgMultiplayerPlugin { IsClient = true };
        for (int i = 0; i < 201; i++) p.Add(p.Packet());
        p.Frame();
        Check(p.attemptsSeen == 200 && p.processedSeen == 200 && p.remainingSeen == 200 &&
            p.released.Count == 200 && p.reads.Count == 1 && p.udpClientReceiveLimited, "last slot finally");
        p.Frame(); p.Done();
        p = new EtgMultiplayerPlugin { IsClient = true };
        for (int i = 0; i < 205; i++) p.reads.Enqueue(new Read { result = ReceiveResult.Rejected });
        p.Add(null); p.reads.Enqueue(new Read { result = ReceiveResult.Fatal }); p.Add(p.Packet());
        p.Frame();
        Check(p.attemptsSeen == 200 && p.processedSeen == 0 && p.receiveRejected == 200 &&
            !p.udpClientReceiveLimited, "attempts bound rejected reads");
        p.Frame();
        Check(p.receiveRejected == 205 && p.reads.Count == 2 && p.receiveFatal == 0, "null packet ends native lane");
        p.Frame();
        Check(p.receiveFatal == 1 && p.pumpHardStop == 1 && p.reads.Count == 1, "fatal stops the frame");
        p.Frame(); p.Done();
        p = new EtgMultiplayerPlugin();
        for (int i = 0; i < 201; i++) { var a = p.Packet(); a.Owner.Close(); p.Park(a); }
        p.Frame();
        Check(p.attemptsSeen == 200 && p.processedSeen == 0 && p.deferredDrainedPackets == 199 &&
            p.packetsIn == 0 && p.deferredQueueBytes == 16, "Empty plus closed-owner drain shares attempts");
        p.Frame(); p.Done();
    }
    static void SteamBudget(bool hybrid) {
        var p = new EtgMultiplayerPlugin(hybrid ? TransportKind.Hybrid : TransportKind.Steam);
        for (int i = 0; i < 100; i++) p.reads.Enqueue(new Read { result = ReceiveResult.Rejected, physical = 2,
            staged = !hybrid && i == 99 ? 1 : 0 });
        var s = p.steamSocketsTransport;
        if (hybrid) {
            var old = p.hybridHostTransport;
            p.Add(p.Packet(), after: delegate { p.ReplaceHybrid(); });
            p.Add(p.Packet()); p.Frame();
            Check(p.remainingSeen == 0 && s.limit == 0 && p.processedSeen == 2 && p.receivePhys == 200 &&
                p.udpTransport.probes == 0, "Steam exhausted but LAN still drains");
            Check(old.drainInputs.StartsWith("01") && p.hybridHostTransport.drainInputs == "01", "LAN owner reset");
            p.udpTransport.pending = 47;
            p.Add(p.Packet(), 3001, after: delegate { p.ReplaceHybrid(); });
            p.Frame();
            Check(p.pumpFramesWithLeftover == 1 && p.pumpLeftoverPeak == 47 && p.udpTransport.probes == 1,
                "previous LAN owner cannot suppress leftover");
        } else {
            p.Add(p.Packet()); p.Add(p.Packet(), 3001, 3, 2); p.Frame();
            Check(p.attemptsSeen == 101 && p.remainingSeen == 0 && p.processedSeen == 1 && p.reads.Count == 1 &&
                s.limit == 0 && p.receivePhys == 200, "staged read after physical limit");
            p.Frame();
            Check(p.receivePhys == 203 && p.receiveStagedFrames == 1 && p.receiveStaged == 2, "stage snapshot");
            p.Add(p.Packet(), staged: 1); p.Add(p.Packet()); p.Frame();
            Check(p.receivePhys == 203 && p.receiveStaged == 0 && p.packetsIn == 4, "stage drain no re-count");
        }
        p.Done();
    }
    static void Lanes() {
        var p = new EtgMultiplayerPlugin { handlerUs = 4000 };
        p.Park(p.Packet()); p.Park(p.Packet());
        p.Add(p.Packet(MsgEnemySnap, true)); p.Add(p.Packet(Heartbeat));
        for (int i = 0; i < 4; i++) p.Frame();
        Check(string.Join(",", p.handled) == "3,1,4,2" && p.snapReadFromSocket == 1 &&
            p.deferredDrainedPackets == 2 && p.packetsIn == 2, "alternate lanes across expensive frames");
        p.Done();
        p = new EtgMultiplayerPlugin(TransportKind.Steam);
        var held = p.Packet(); held.receivedAt = .5;
        p.profileClock.us = 1000000;
        p.Add(p.Packet(), 2001, 1); p.Add(held, 1000, 1); p.Frame();
        Check(held.Owner != null && p.deferredDatagrams.Peek().ReceivedTicks == Stopwatch.Frequency / 2,
            "deferred preserves original arrival ticks");
        p.authorized = false; p.Add(p.Packet(), physical: 1); p.Frame();
        Check(held.Owner == null && p.steamUnexpectedPeers == 2 && p.pumpUnattributed == 2 &&
            p.packetsIn == 2 && p.handled.Count == 1, "authorization rechecked on both lanes");
        p.authorized = true;
        var stale = p.Packet(); stale.connectionToken = 2; p.Park(stale);
        var valid = p.Packet(); valid.connectionToken = 1; p.Park(valid);
        var absent = p.Packet(); absent.buffer = null; p.Add(absent);
        p.Add(p.Packet(id: 0)); p.Frame();
        Check(p.handled.Count == 2 && p.handled[1] == 5 && p.receiveRejected == 1 && p.pumpUnattributed == 3,
            "generation, absent buffer, invalid source");
        p.Done();
        p = new EtgMultiplayerPlugin();
        var drop = p.Packet(); var keep = p.Packet(id: 2); p.Park(drop); p.Park(keep);
        p.DropDeferredPacketsFrom(drop.peer);
        Check(drop.Owner == null && keep.Owner != null && p.deferredQueueBytes == 8, "rebind keeps other peer");
#if RECEIVE_FLOW
        p.listenFailed = p.receiveFlow.receivePreferDeferred = p.receiveFlow.udpClientReceiveLimited = true;
#else
        p.listenFailed = p.receivePreferDeferred = p.udpClientReceiveLimited = true;
#endif
        p.Frame();
        Check(keep.Owner == null && !p.receivePreferDeferred && !p.udpClientReceiveLimited && p.finished == 0, "not ready");
        p.Done();
    }

    static void Capacity() {
        var p = new EtgMultiplayerPlugin { handlerUs = 3001 };
        for (int i = 0; i < DeferredQueueCapacity; i++) p.Park(p.Packet());
        p.Add(p.Packet(Heartbeat)); p.Frame();
        Check(p.reads.Count == 1 && p.deferredDatagrams.Count == 1023 && p.pumpOverflow == 0, "count reservation");
        p.Frame(); p.Done();

        p = new EtgMultiplayerPlugin();
        p.udpTransport.MaxDatagramBytes = 65507;
        int free = (int)DeferredQueueByteCapacity - p.udpTransport.MaxDatagramBytes;
        while (free > 0) {
            int size = Math.Min(free, p.udpTransport.MaxDatagramBytes);
            p.Park(p.Packet(length: size)); free -= size;
        }
        p.Add(p.Packet(length: p.udpTransport.MaxDatagramBytes), 3001); p.Frame();
        Check(p.deferredQueueBytes == 2097152 && p.processedSeen == 1 && p.pumpDeferred == 1, "exact byte fit");
#if RECEIVE_FLOW
        p.receiveFlow.receivePreferDeferred = false;
#else
        p.receivePreferDeferred = false;
#endif
        p.handlerUs = 3001;
        p.Add(p.Packet(Heartbeat)); p.Frame();
        Check(p.reads.Count == 1 && p.deferredQueueBytes == 2097152 - 65507, "byte reservation before read");
        p.Frame(); p.Done();

        // Normally reservation prevents overflow. Model a synchronous queue change during Receive.
        foreach (byte type in new byte[] { Bulk, State }) {
            p = new EtgMultiplayerPlugin();
            for (int i = 0; i < DeferredQueueCapacity - 1; i++) p.Park(p.Packet());
            var item = p.Packet(type, true);
            p.peers.Add(item.peer, new Peer());
            p.Add(item, after: delegate { p.Park(p.Packet()); }); p.Frame();
            Check(item.Owner == null && p.pumpOverflow == 1 && p.pumpOverflowBytes == 44 && p.pumpHardStop == 1 &&
                p.drops == (type == Bulk ? 1 : 0) && p.processedSeen == 0, "inner overflow attribution");
            p.Done();
        }
    }
    static void FaultsAndTiming() {
        var p = new EtgMultiplayerPlugin();
        p.Add(p.Packet(), after: delegate { throw new SocketException(); }); p.Frame();
        Check(p.released.Count == 1 && p.finished == 1 && p.packetsIn == 0, "out lease survives read exception");
        p.Done();
        p = new EtgMultiplayerPlugin { deferFault = new ObjectDisposedException("defer") };
        p.Park(p.Packet()); p.Add(p.Packet()); p.Frame();
        Check(p.deferredQueueBytes == 8 && p.released.Count == 1 && p.finished == 1, "failed handoff retains lease");
        p.Done();
        foreach (bool deferred in new[] { false, true }) {
            foreach (bool propagate in new[] { false, true }) {
                p = new EtgMultiplayerPlugin();
                if (deferred) p.Park(p.Packet()); else p.Add(p.Packet());
                p.handlerFault = propagate ? (Exception)new InvalidOperationException("handler") : new ObjectDisposedException("handler");
                p.Frame(propagate);
                Check(p.released.Count == 1 && p.finished == (propagate ? 0 : 1), "finally precedes optional finish");
                p.Done();
            }
        }
        p = new EtgMultiplayerPlugin { handlerUs = 21000 };
        for (int i = 0; i < 10; i++) {
            if (i == 9) p.profileClock.us += 1000001;
            p.Add(p.Packet()); p.Frame();
        }
        Check(p.logs == 2 && p.slowHandlerSamples.Count == 8, "immediate log throttle and sample cap");
        p.Park(p.Packet()); p.Frame();
        Check(p.logs == 3 && p.slowHandlerSamples.Count == 8, "independent deferred logging");
        p.handlerUs = 20000; p.profileEnabled = false; p.Park(p.Packet()); p.Frame();
        Check(p.logs == 3 && p.receiveLatencyCore.SlowFrames == 12, "strict deferred log threshold");
        p.Done();

        // Binary-exact durations on both clocks. Profiling off must not disable attribution.
        p = new EtgMultiplayerPlugin { profileEnabled = false, handlerUs = 15625 };
        p.Add(p.Packet(State, true)); p.Frame();
        Check(p.receiveLatencyCore.WorstMs == 15.625 && p.receiveLatencyCore.WorstType == State, "immediate inner type");
        p.Park(p.Packet(Bulk, true)); p.Frame();
        Check(p.receiveLatencyCore.WorstMs == 15.625 && p.receiveLatencyCore.WorstType == State, "first on tie");
        p.handlerUs = 31250; p.Park(p.Packet(Bulk, true)); p.Frame();
        Check(p.receiveLatencyCore.WorstMs == 31.25 && p.receiveLatencyCore.WorstType == Bulk &&
            p.receiveLatencyCore.SlowFrames == 3, "deferred inner type");
        p.Done();
    }
    public static int Main() {
        try {
            System.Threading.Thread.CurrentThread.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
            Policy(); Deadlines(); Budgets(); SteamBudget(false); SteamBudget(true);
            Lanes(); Capacity(); FaultsAndTiming();
            Console.WriteLine("checks={0} frames={1} releases={2} events={3} opcodes=256", checks, frames, leases, events);
            return 0;
        } catch (Exception e) { Console.Error.WriteLine(e); return 1; }
    }
}
#if P3_STANDALONE_UDP
internal sealed class UdpTransport : EtgMultiplayerPlugin.TraceUdpAdapter {}
#endif
}
'@

function Run-Projection($revision) {
    $ownedTransport = if ($revision) { [bool]($oldPaths -clike '*/EtgMultiplayerHostTransportSelectionCore.cs') }
        else { [bool]$newFiles.Where({ $_.Name -ceq 'EtgMultiplayerHostTransportSelectionCore.cs' }) }
    $standaloneSelection = $ownedTransport -and (Unit HostTransportSelectionCore) -cmatch 'internal sealed class HostTransportSelectionCore'
    $flowBridge = $null
    $pump = Unit ModReceivePump
    if ($pump -cmatch '\bclass\s+DatagramReceiveFlow\b') {
        $hostInputs = if ($revision) {
            $paths = @(git --no-optional-locks -C $repo grep -l -E '(DatagramReceiveFlow|receiveFlow)' $revision -- 'src/*.cs')
            foreach ($path in $paths) { @{Path=$path; Text=((git --no-optional-locks -C $repo cat-file blob $path) -join [Environment]::NewLine)} }
        } else {
            foreach ($path in ($newFiles | Select-String -CaseSensitive -Pattern '\b(DatagramReceiveFlow|receiveFlow)\b' -List).Path) {
                @{Path=$path;Text=[IO.File]::ReadAllText($path)}
            }
        }
        $index = New-TestInputIndex -VirtualSource @($hostInputs)
        $flowBridge = Get-TestMember -Index $index -Id 'T:EtgMultiplayer.EtgMultiplayerPlugin.ReceiveOpcode'
        $pump = 'using SteamSocketsTransport = EtgMultiplayer.EtgMultiplayerPlugin.SteamSocketsTransport; using Time = EtgMultiplayer.EtgMultiplayerPlugin.Time;' + [Environment]::NewLine + $pump
    }
    $probe = if ($flowBridge) { '((EtgMultiplayerPlugin)p).RecordBudget(attempts, nativeRemaining, processed);' }
             else { 'RecordBudget(attempts, nativeRemaining, processed);' }
    $pump = Observe $pump 'while \(processed < MaxDatagramsPerFrame && attempts < MaxDatagramsPerFrame\)\s*\{' $probe
    $pump = Observe $pump '(?=udpClientReceiveLimited = udpClient &&)' $probe
    $transport = Observe (Unit Transport) '(?=if \(Owner != null\) Owner.RecycleReceivedPacket\(this\);)' 'EtgMultiplayerPlugin.RecordRelease(this);'
    # Only the pre-Q7 fixture reads the three original profiler fields.
    $trace = $fixture
    if ($revision -and $oldLayout) {
        $trace = $fixture.Replace('receiveLatencyCore.SlowFrames', 'perfSlowReceiveFrames').
            Replace('receiveLatencyCore.WorstMs', 'perfWorstHandlerMs').
            Replace('receiveLatencyCore.WorstType', 'perfWorstHandlerType')
    }
    if ($ownedTransport) {
        # A passive read for the differential trace; BeginPacket would consume the pending delay.
        # Use the actual out-value expression; invoking BeginPacket would
        # consume the pending delay and change the behavior being measured.
        $syntax = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($pump, $options).GetRoot()
        $delayOwner = @($syntax.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'PendingDatagramDelayCore'
        })
        $consume = @($delayOwner.Members | Where-Object { $_.Identifier.ValueText -ceq 'BeginPacket' })
        if ($delayOwner.Count -ne 1 -or $consume.Count -ne 1) { throw 'Expected one actual pending-delay consumer' }
        $outParam = $consume[0].ParameterList.Parameters[0].Identifier.ValueText
        $reads = @($consume[0].Body.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.AssignmentExpressionSyntax] -and
            $_.Left.ToString() -ceq $outParam -and $_.Right -is [Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax]
        })
        if ($reads.Count -ne 1) { throw 'Cannot observe the actual queue delay without mutating it' }
        $peek = 'internal double ObservedDelay { get { return ' + $reads[0].Right.ToString() + '; } }'
        $pump = $pump.Insert($delayOwner[0].OpenBraceToken.Span.End, $peek)
        $trace = $trace.Replace('pendingDatagramQueueDelay.ToString(', 'pendingDatagramDelay.ObservedDelay.ToString(').
            Replace('pumpLeftoverEpochPeak,', 'receivePumpBacklogPeakCore.EpochPeak,')
    }
    $udpTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Unit UdpTransport), $options)
    $standaloneUdp = @($udpTree.GetRoot().Members.Members | Where-Object { $_.Identifier.ValueText -ceq 'UdpTransport' }).Count -eq 1
    $defines = @(if ($flowBridge) { '/define:RECEIVE_FLOW' }; if ($ownedTransport) { '/define:P2_TRANSPORT_OWNER' }; if ($standaloneUdp) { '/define:P3_STANDALONE_UDP' })
    $sources = @{
        'Pump.cs' = $pump
        'Transport.cs' = $transport
        'Policy.cs' = Unit TransportPolicy
        'Dependencies.cs' = (Dependencies) -join [Environment]::NewLine
        'Trace.cs' = $trace
    }
    # Compile the complete owner unit so historical nesting and current namespace ownership are both real.
    if ($ownedTransport) { $sources['UdpOwner.cs'] = Unit SessionUdpTransportOwnerCore }
    if ($standaloneSelection) {
        $sources['Selector.cs'] = 'using CompositeHostTransport = EtgMultiplayer.EtgMultiplayerPlugin.CompositeHostTransport;' +
            [Environment]::NewLine + (Unit HostTransportSelectionCore)
    }
    $paths = foreach ($key in $sources.Keys) {
        $file = Join-Path $scratch $key
        [IO.File]::WriteAllText($file, $sources[$key], [Text.Encoding]::UTF8)
        $file
    }
    $exe = Join-Path $scratch 'Trace.exe'
    $diagnostics = & $csc @defines /nologo /noconfig /utf8output /r:System.dll /r:System.Core.dll /langversion:5 /warn:0 /target:exe "/out:$exe" @paths
    if ($LASTEXITCODE) { throw ($diagnostics -join [Environment]::NewLine) }
    & $exe
    if ($LASTEXITCODE) { throw "Receive trace failed: $revision" }
}

# No shared output or game installation. Only delete the files created in this fresh directory.
$scratch = Join-Path ([IO.Path]::GetTempPath()) "etgm-b07-$PID-$([Guid]::NewGuid().ToString('N'))"
$oldTemp, $oldTmp = $env:TEMP, $env:TMP
$null = New-Item -ItemType Directory -Path $scratch
try {
    $env:TEMP = $env:TMP = $scratch
    $before = @(Run-Projection $commit)
    $after = @(Run-Projection '')
    if ($before.Count -ne $after.Count -or $before.Count -lt 2) { throw "Trace size $($before.Count) vs $($after.Count)" }
    for ($i = 0; $i -lt $before.Count; $i++) {
        if ($before[$i] -cne $after[$i]) { throw "Mismatch at $i : $($before[$i]) vs $($after[$i])" }
    }
    "B07 PASS baseline=$Baseline $($after[-1]) failures=0 C#5 .NET Framework; in-memory transport, virtual time"
} finally {
    $env:TEMP, $env:TMP = $oldTemp, $oldTmp
    foreach ($name in 'Pump.cs','Transport.cs','Policy.cs','Dependencies.cs','UdpOwner.cs','Selector.cs','Trace.cs','Trace.exe') {
        [IO.File]::Delete((Join-Path $scratch $name))
    }
    [IO.Directory]::Delete($scratch)
}
