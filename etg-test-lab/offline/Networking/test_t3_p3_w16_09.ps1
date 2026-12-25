#requires -Version 7
# #3020: run the production send path and its real coalescer against an in-memory transport.
# -Baseline exercises the original partial with the exact same behavioural cases.
param([switch]$Baseline, [switch]$DeliveryFixture)
$ErrorActionPreference = 'Stop'
$root = ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')))
$base = '6264553faa31b79068d6c4a5274fdc3d30db4887'
$domain = 'Networking/EtgMultiplayerModSendCoalesce.cs'
$bridge = 'Networking/EtgMultiplayerChallengeRoomTransport.cs'
foreach ($lib in 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp') {
    Add-Type -Path (Join-Path $PSHOME ($lib + '.dll'))
}
$opts = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Unit([string]$path, [bool]$old = [bool]$Baseline, [bool]$difficulty = $false) {
    if ($old) {
        $raw = (git --no-optional-locks -C $root show ("{0}:src/{1}" -f $base,$path)) -join [char]10
        if ($LASTEXITCODE) { throw "Missing baseline source: $path" }
    } else {
        $raw = [IO.File]::ReadAllText((Join-Path (Join-Path $root 'src') $path))
    }
    $parse = if ($difficulty) { $opts.WithPreprocessorSymbols([string[]]@('ETGM_DIFFICULTY_OFFLINE_TEST')) } else { $opts }
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($raw,$parse)
    $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq Error)
    if ($errors.Count) { throw "$path : $($errors -join '; ')" }
    $tree.GetRoot()
}
function One($parent, [string]$name) {
    $m = @($parent.Members | Where-Object {
        $_.Identifier.ValueText -ceq $name -or @($_.Declaration.Variables.Identifier.ValueText) -ccontains $name
    })
    if ($m.Count -ne 1) { throw "Expected one $($parent.Identifier).$name, got $($m.Count)" }
    $m[0]
}
function Hooks($rootNode) {
    (One $rootNode.Members[0] EtgMultiplayerPlugin).Members |
        Where-Object { $_.Identifier.ValueText -cmatch '(Prefix|Postfix|Transpiler|Finalizer)$' } |
        ForEach-Object ToString
}

$send = Unit $domain
$oldBridge = Unit $bridge $true
$nowBridge = Unit $bridge $false
$oldHooks = @(Hooks $oldBridge)
if ($oldHooks.Count -ne 5 -or ($oldHooks -join '|') -cne (@(Hooks $nowBridge) -join '|') -or
    ($oldBridge.Usings.ToString() -cne $nowBridge.Usings.ToString())) { throw 'Challenge hooks, using context or order changed' }
# The challenge partial still exists under the offline define; its send adapters and base must not.
$without = Unit $bridge $false $true
$offlinePartial = One $without.Members[0] EtgMultiplayerPlugin
if ((Unit $domain $false $true).Members.Count -ne 0 -or $null -ne $offlinePartial.BaseList -or
    $offlinePartial.Members.ToString() -cmatch 'SendCoalesceFlow|TryCoalesceWorldBroadcast|TrySendTo') { throw 'Unbalanced offline guards' }

$stubBase = ''
$prefix = ''
if ($Baseline) {
    $live = $send.Members[0].ToString()
} else {
    $type = $send.Members[0].Members
    if ($type.Count -ne 1 -or $type[0].Identifier.ValueText -cne 'SendCoalesceFlow' -or
        $type[0].Modifiers.ToString() -cne 'internal static') { throw 'Expected standalone SendCoalesceFlow' }
    $live = $send.Members[0].ToString()
    $livePlugin = One $nowBridge.Members[0] EtgMultiplayerPlugin
    $sendBinding = @($livePlugin.BaseList.Types | Where-Object { $_.Type.ToString() -ceq 'SendCoalesceFlow.IPort' })
    if ($sendBinding.Count -ne 1) { throw 'Unbound send port' }
    $stubBase = ': ' + $sendBinding[0].ToString()
    # Project the full send adapter block; the same partial now also hosts receive adapters.
    $sendState = One $livePlugin sendFlow
    $old = @((One $oldBridge.Members[0] EtgMultiplayerPlugin).Members | ForEach-Object ToString)
    $projection = @($livePlugin.Members | Where-Object { $_.SpanStart -ge $sendState.SpanStart -and $_.ToString() -cnotin $old } | ForEach-Object ToString)
    $prefix = 'sendFlow.'
}
$transport = (Unit 'Networking/EtgMultiplayerTransport.cs').Members[0]
$steam = (Unit 'Networking/EtgMultiplayerSteamLobby.cs').Members[0]
$wire = (Unit 'Networking/EtgMultiplayerProtocol.cs').Members[0]
$heartbeat = One (Unit 'Session/EtgMultiplayerModNetworkHeartbeat.cs').Members[0] EtgMultiplayerPlugin
$peer = One $heartbeat Peer
$pumpUnit = (Unit 'Networking/EtgMultiplayerModReceivePump.cs').Members[0]
$pump = if ($Baseline) { One $pumpUnit EtgMultiplayerPlugin } else { One $pumpUnit DatagramReceiveFlow }
$op = @($pump.Members | Where-Object { $_.Identifier.ValueText -ceq 'InnerTypeOf' })
if ($op.Count -ne 2) { throw 'Expected both InnerTypeOf overloads' }
$receiveProjection = if (!$Baseline) {
    $receiveOpcode = One $livePlugin ReceiveOpcode
    'internal sealed class DatagramReceiveFlow {' + (($op | ForEach-Object ToString) -join [char]10) + '}'
}
$code = @(
    'using System; using System.Net; using System.Text; using System.Collections.Generic; using System.Runtime.InteropServices; using UnityEngine;'
    'using Peer = EtgMultiplayer.EtgMultiplayerPlugin.Peer;'
    $live
    if (!$Baseline) { (Unit 'Networking/EtgMultiplayerTeamEntryWire.cs').Members[0].ToString() }
    (Unit 'Networking/EtgMultiplayerStateCoalesce.cs').Members[0].ToString()
    (Unit 'Networking/EtgMultiplayerTransportPolicy.cs').Members[0].ToString()
    (Unit 'Networking/EtgMultiplayerEnemyTransmogrifyWire.cs').Members[0].ToString()
    (Unit 'Networking/EtgMultiplayerActorPacketWire.cs').Members[0].ToString()
    'namespace EtgMultiplayer {'
    foreach ($n in 'ChannelId','DeliveryKind','SendResult','TransportSendPolicy','SteamSocketSend','IPeerConnectionProbe',
        'IPeerCongestionProbe','IReadySendBatch','ITransport','TransportState','ReceiveResult','DisconnectReason','PeerHandle') {
        (One $transport $n).ToString()
    }
    foreach ($n in 'SteamTransportPolicy','SteamReliability') { (One $steam $n).ToString() }
    foreach ($n in 'WireProtocol','WireEnvelope','EnvelopeCodec') { (One $wire $n).ToString() }
    'public sealed class ReceivedPacket {}'
    $receiveProjection
    "public partial class EtgMultiplayerPlugin $stubBase {"
    $projection
    (One $heartbeat PeerSendable).ToString()
    (One $heartbeat TransportReady).ToString()
    (One $heartbeat IsClient).ToString()
    if ($Baseline) {
        $op | ForEach-Object ToString
    } else {
        $forwarders = @($livePlugin.Members | Where-Object { $_.Identifier.ValueText -ceq 'InnerTypeOf' })
        if ($forwarders.Count -ne 2) { throw 'Expected both InnerTypeOf forwarding overloads' }
        $forwarders | ForEach-Object ToString
        'internal static class ReceiveOpcode {'
        (One $receiveOpcode MsgWorldEnvelope).ToString()
        (One $receiveOpcode WorldEnvelopeSize).ToString()
        '}'
    }
    if (!$Baseline) {
        'const byte ProtocolRevision=WireProtocol.Revision;'
        (One (One (Unit 'Session/EtgMultiplayerIdentity.cs').Members[0] ParticipantIdentityFlow) ReadParticipantId).ToString()
    }
    'internal sealed class Peer {'
    if (!$Baseline) { 'public Guid participantId, marker77Wire; public uint originBinding, connectionGeneration, marker77Generation, marker77Binding; public PeerHandle marker77Handle;' }
    foreach ($n in 'handle','assignedSlot','lastRx','lastTxAt','datagramsSentTo','stablePoof','untoleratedDrops','transportRecoveryPending') {
        (One $peer $n).ToString()
    }
    'public byte tracedOpcode, tracedChannel; public int traces; public uint atTraceCount; public float atTraceTime; }'
    "private SteamSocketSend[] Scratch { get { return ${prefix}broadcastSends; } }"
    "private Delegate SingleCallback { get { return ${prefix}cachedCoalesceSingleSend; } }"
    "private Delegate BatchCallback { get { return ${prefix}cachedCoalesceBatchComplete; } }"
    @'
        // External boundaries only: no native sockets, Unity objects, or background work.
        private const int MaxPeers = 3;
        private const float PeerTimeout = 8f;
        private const byte MsgHello = 9, MsgSlotAssign = 3, MsgEnemySnap = 0x10;
        private const byte MsgWorldEnvelope = WireProtocol.MsgWorldEnvelope;
        private const int WorldEnvelopeSize = WireProtocol.EnvelopeSize;
        private bool localSessionLeftNatively, HasManualPeer, listenFailed, holdSeat;
        private PeerHandle manualPeer;
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private long packetsOut, nativeLeaveSendsBlocked, profiled;
        private int stamps, wraps, profiles, logs;
        private string lastLog = "", sequence = "";
        private ITransport activeTransport;
        private enum TransportKind { Udp, Steam }
        private enum LinkState { Connecting }
        private TransportKind activeTransportKind = TransportKind.Steam;
        private int myFloor = 7, hostFloorCounter = 5;
        private uint sessionEpoch = 6;
        private Guid wireSessionId = new Guid("21111111-1111-1111-1111-111111111111");
        private uint LocalOriginBinding() { return 17; }
        private readonly Backpressure enemyReplicaAdmission = new Backpressure();
        private sealed class Backpressure {
            internal int calls; internal float at;
            internal void RecordStateBackpressure(float now) { calls++; at = now; }
        }
        private sealed class RecoveryPorts {
            private readonly EtgMultiplayerPlugin p;
            internal RecoveryPorts(EtgMultiplayerPlugin p) { this.p = p; }
            internal PeerHandle HandleFor(IPEndPoint endpoint) { p.sequence += "udp;"; return Handle(6); }
            internal void NoteSessionFailure(string reason) { p.sequence += reason+";"; }
            internal void SetSinceLastRx(float time) { if (time != PeerTimeout) throw new Exception("timeout"); p.sequence += "rx;"; }
            internal void SetLinkWithError(LinkState state, string error) {
                if (state != LinkState.Connecting || error != "") throw new Exception("link");
                p.sequence += "connect;";
            }
        }
        private readonly RecoveryPorts udpTransport, steamLobby, connectionState;
        private EtgMultiplayerPlugin(bool hasBatch) {
            activeTransport = hasBatch ? (ITransport)new BatchTransport(this) : new SingleTransport(this);
            udpTransport = steamLobby = connectionState = new RecoveryPorts(this);
        }
        private void StampSessionOffer(byte[] pkt) { stamps++; pkt[5] = 23; }
        private byte[] WrapWorldPacket(byte[] inner) {
            wraps++;
            return EnvelopeCodec.Write(inner, WireProtocol.ScopeFloor, (ushort)hostFloorCounter, sessionEpoch, wireSessionId, LocalOriginBinding());
        }
        private void LogBoth(string msg) { logs++; lastLog = msg; }
        private void ProfileSend(int count) { profiled += count; profiles++; }
        private static void NotePeerTrace(Peer peer, byte opcode, byte channel, bool tx) {
            if (!tx) throw new Exception("send traced as receive");
            peer.traces++; peer.tracedOpcode = opcode; peer.tracedChannel = channel;
            peer.atTraceCount = peer.datagramsSentTo; peer.atTraceTime = peer.lastTxAt;
        }
        private void RemovePeerAndRetire(PeerHandle to) { peers.Remove(to); sequence += "retire;"; }
        private void DropDeferredPacketsFrom(PeerHandle to) { sequence += "deferred;"; }
        private void DiscardConnectionWork(Peer old) { sequence += "discard;"; }
        private void SetManualPeer(PeerHandle to) { manualPeer = to; HasManualPeer = to.IsValid; sequence += "manual;"; }
        private bool TryHoldLobbySeat(PeerHandle to, Peer old) { sequence += "hold;"; return holdSeat; }
        private void DropConnection(PeerHandle to, Peer old, string reason) { sequence += "drop:"+reason+";"; }

        private class SingleTransport : ITransport, IPeerConnectionProbe, IPeerCongestionProbe {
            protected readonly EtgMultiplayerPlugin p;
            internal SingleTransport(EtgMultiplayerPlugin p) { this.p = p; }
            internal int denyId, congestedId, singles, batches, queries, lastId, lastOffset, lastCount;
            internal int lastBatchCount;
            internal readonly byte[][] byId = new byte[16][];
            internal readonly SendResult[] batchResults = new SendResult[16];
            internal SendResult result;
            internal Action<PeerHandle,byte[],int,int,SendResult> observed;
            internal int rejectStateId;
            internal TransportSendPolicy lastPolicy;
            internal bool throwInBatch, repeatSingle;
            internal TransportState state = TransportState.Connected;
            public TransportState State { get { return state; } }
            public int MaxDatagramBytes { get { return WireProtocol.DatagramBudget; } }
            public ReceiveResult Receive(out ReceivedPacket packet) { packet = null; return ReceiveResult.Empty; }
            public bool IsPeerConnected(PeerHandle handle) { return handle.id != denyId; }
            public bool IsPeerCongested(PeerHandle handle) { queries++; return congestedId == handle.id; }
            public SendResult TrySend(PeerHandle handle, TransportSendPolicy policy, byte[] buffer, int offset, int count) {
                singles++; lastId = handle.id; lastPolicy = policy; lastCount = count; lastOffset = offset;
                byId[handle.id] = buffer;
                if (repeatSingle) { repeatSingle = false; return SendResult.NotAttempted; }
                var outcome = rejectStateId == handle.id && policy.Channel == ChannelId.State ? SendResult.WouldBlock : result;
                if (observed != null) observed(handle,buffer,offset,count,outcome);
                return outcome;
            }
            public void Close(PeerHandle handle, DisconnectReason reason) {
                if (reason != DisconnectReason.ProtocolError) throw new Exception("disconnect reason");
                p.sequence += "close;";
            }
            public void Dispose() {}
        }
        private sealed class BatchTransport : SingleTransport, IReadySendBatch {
            internal BatchTransport(EtgMultiplayerPlugin p) : base(p) {}
            public void TrySendBatch(SteamSocketSend[] entries, int count) {
                batches++; lastBatchCount = count;
                if (throwInBatch) throw new InvalidOperationException("test batch exception");
                for (int i = 0; i < count; i++) {
                    SteamSocketSend e = entries[i]; byId[e.Peer.id] = e.Buffer;
                    entries[i].Result = rejectStateId == e.Peer.id && e.Policy.Channel == ChannelId.State ? SendResult.WouldBlock : batchResults[e.Peer.id];
                    if (observed != null) observed(e.Peer,e.Buffer,e.Offset,e.Count,entries[i].Result);
                }
            }
        }
        private SingleTransport T { get { return (SingleTransport)activeTransport; } }
        private static PeerHandle Handle(int id) { return new PeerHandle { id = id }; }
        private Peer Seat(int id, int slot, float age) {
            Peer p = new Peer { handle = Handle(id), assignedSlot = slot, lastRx = age, stablePoof = true };
            peers[p.handle] = p; return p;
        }
        private static byte[] Packet(byte opcode) {
            byte[] packet = new byte[12];
            Buffer.BlockCopy(BitConverter.GetBytes(WireProtocol.Magic),0,packet,0,4);
            packet[4] = opcode; return packet;
        }
        private static int checks;
        private static void Check(bool ok, string name) { if (!ok) throw new Exception(name); checks++; }

        private static void Results(bool slices) {
            SendResult[] all = { SendResult.Sent, SendResult.BufferConsumed, SendResult.NotAttempted, SendResult.Dropped,
                SendResult.WouldBlock, SendResult.InvalidPacket, SendResult.NotConnected, SendResult.Failed };
            foreach (SendResult result in all) {
                EtgMultiplayerPlugin p = new EtgMultiplayerPlugin(false);
                Peer target = p.Seat(1,1,0f);
                byte[] packet = Packet(MsgEnemySnap);
                TransportSendPolicy state = new TransportSendPolicy { Channel=ChannelId.State, Delivery=DeliveryKind.UnreliableNoDelay };
                p.T.result = result;
                Time.unscaledTime = 15f;
                bool accept = result == SendResult.Sent || result == SendResult.BufferConsumed;
                SendResult actual;
                if (slices) {
                    byte[] buffer = new byte[23]; buffer[4]=0xCC;
                    Buffer.BlockCopy(packet,0,buffer,6,packet.Length);
                    actual = p.SendCoalescedSliceTo(target.handle,state,buffer,6,packet.Length);
                    Check(p.T.lastOffset==6 && p.T.lastCount==12 && p.T.byId[1]==buffer,"slice passed intact");
                } else actual = p.SendTo(packet,target.handle);
                Check(actual==result && p.sendAttempts==1 && p.T.singles==1,"one admitted attempt: "+result);
                Check(p.packetsOut==(accept?1:0) && p.profiled==(accept?12:0) && p.profiles==(accept?1:0),"global counts: "+result);
                Check(target.datagramsSentTo==(accept?1u:0u) && target.lastTxAt==(accept?15f:-1f),"accepted only: "+result);
                Check(target.traces==(accept?1:0) && (!accept || (target.tracedOpcode==MsgEnemySnap
                    && target.tracedChannel==(byte)ChannelId.State && target.atTraceCount==0 && target.atTraceTime==15f)),"opcode/trace order: "+result);
                Check(p.sendErrors==(result==SendResult.Failed?1:0) && p.sendNotAttempted==(result==SendResult.NotAttempted?1:0)
                    && p.sendWouldBlock==(result==SendResult.WouldBlock?1:0) && p.sendDropped==(result==SendResult.Dropped?1:0)
                    && p.sendInvalidPackets==(result==SendResult.InvalidPacket?1:0) && p.sendNotConnected==(result==SendResult.NotConnected?1:0),
                    "separate result counters: "+result);
                bool pressure = !slices && (result==SendResult.Dropped || result==SendResult.WouldBlock);
                Check(p.enemyReplicaAdmission.calls==(pressure?1:0) && (!pressure || p.enemyReplicaAdmission.at==15f),"ordinary pressure only");
                Check(p.logs==(!slices && (result==SendResult.InvalidPacket || result==SendResult.Failed)?1:0),"ordinary diagnostic only");
                // Batch completion is already attempted by the batch, even if the native-leave flag changed.
                p.localSessionLeftNatively = true;
                p.CompleteCoalescedBatchItem(target.handle,state,packet,8,result);
                Check(p.sendAttempts==2 && p.nativeLeaveSendsBlocked==0 && p.T.singles==1,"batch completion is not readmission");
                Check(p.profiled==(accept?20:0) && target.datagramsSentTo==(accept?2u:0u),"batch count/result");
            }
        }
        private static void Admission() {
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin(false);
            Peer a = p.Seat(1,1,0f);
            SingleTransport t = p.T;
            TransportSendPolicy policy;
            var normal = Packet(MsgEnemySnap);
            p.localSessionLeftNatively = true;
            Check(p.RejectSendTo(null,a.handle,out policy)==SendResult.NotConnected && p.nativeLeaveSendsBlocked==1 && p.sendAttempts==0,"leave before ordinary attempt");
            Check(p.SendCoalescedSliceTo(a.handle,policy,null,0,0)==SendResult.NotConnected && p.nativeLeaveSendsBlocked==2 && p.sendAttempts==0,"leave before slice attempt");
            p.localSessionLeftNatively = false;
            a.transportRecoveryPending = true;
            Check(p.RejectSendTo(null,a.handle,out policy)==SendResult.NotConnected && p.sendAttempts==1 && p.sendNotConnected==1,"recovery before packet");
            Check(p.SendCoalescedSliceTo(a.handle,policy,null,0,0)==SendResult.NotConnected && p.sendAttempts==2 && p.sendNotConnected==2,"recovery before slice");
            a.transportRecoveryPending = false;
            p.activeTransport = null;
            Check(p.TrySendTo(new byte[4],a.handle)==SendResult.InvalidPacket && p.sendInvalidPackets==1 && p.logs==1,"short before transport");
            Check(p.TrySendTo(null,a.handle)==SendResult.InvalidPacket && p.sendInvalidPackets==2 && p.logs==1,"null counted separately");
            Check(p.TrySendTo(normal,a.handle)==SendResult.NotConnected && p.sendErrors==1 && p.packetsOutDroppedNoTransport==1,"no transport");
            Check(p.SendCoalescedSliceTo(a.handle,policy,normal,0,12)==SendResult.NotConnected && p.packetsOutDroppedNoTransport==2,"slice no transport");
            p.activeTransport = t;
            Check(p.TrySendTo(normal,Handle(0))==SendResult.NotConnected && p.packetsOutDroppedNoTransport==3 && t.singles==0,"invalid handle");
            Check(p.TrySendTo(Packet(0),a.handle)==SendResult.InvalidPacket && p.sendUnknownOpcodes==1 && p.sendInvalidPackets==2,"unknown policy no fallback");
            t.congestedId = 1;
            Check(p.RejectSendTo(Packet(0x0e),a.handle,out policy)==SendResult.WouldBlock && policy.Channel==ChannelId.Bulk
                && policy.Delivery==DeliveryKind.Reliable && p.sendBulkPaused==1 && p.sendWouldBlock==0 && p.sendDropped==0 && t.singles==0,"bulk pause is not completion");
            byte[] hello = Packet(MsgHello), assign = Packet(MsgSlotAssign);
            Check(p.SendTo(hello,a.handle)==SendResult.Sent && p.stamps==1 && t.byId[1][5]==23 && t.lastPolicy.Channel==ChannelId.Control,"hello stamped");
            Check(p.SendTo(assign,a.handle)==SendResult.Sent && p.stamps==2 && assign[5]==23,"slot stamped");
            Check(p.SendTo(normal,a.handle)==SendResult.Sent && p.stamps==2 && t.queries==1 && t.lastPolicy.Channel==ChannelId.State,"nonbulk and stamped controls separate");
            a.datagramsSentTo = uint.MaxValue-1;
            Time.unscaledTime = 25f;
            p.SendTo(normal,a.handle);
            p.SendCoalescedSliceTo(a.handle,t.lastPolicy,normal,0,12);
            Check(a.datagramsSentTo==uint.MaxValue && a.atTraceCount==uint.MaxValue && a.lastTxAt==25f,"saturated peer still traced");
            long before=p.packetsOut, bytes=p.profiled;
            p.SendTo(normal,Handle(7));
            Check(p.packetsOut==before+1 && p.profiled==bytes+12 && a.datagramsSentTo==uint.MaxValue,"accepted without peer still profiles");
            int logs=p.logs;
            for(int i=0;i<499;i++) p.TrySendTo(Packet(0),a.handle);
            Check(p.logs==logs+1 && p.lastLog.Contains("unknownOpcodes=500"),"throttled unknown policy");
        }
        private static void BroadcastAndRetry() {
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin(true);
            Peer a=p.Seat(1,1,PeerTimeout-.01f), b=p.Seat(2,2,PeerTimeout), c=p.Seat(3,0,0);
            byte[] state=Packet(MsgEnemySnap), hello=Packet(MsgHello);
            p.BroadcastPacket(state);
            Check(p.T.batches==1 && p.T.lastBatchCount==1 && p.T.singles==0 && a.datagramsSentTo==1 && b.datagramsSentTo==0 && c.datagramsSentTo==0,"live slot/strict timeout");
            Check(p.broadcastPeerSends==1 && p.broadcastPeerSkips==2 && p.logs==1 && p.lastLog.Contains("BROADCAST SKIPPED"),"broadcast gates and first skip");
            Check(p.Scratch.Length==MaxPeers && p.Scratch[0].Buffer==null,"bounded cleared broadcast scratch");
            p.BroadcastPacket(state);
            Check(p.logs==1,"skip logs once");
            b.lastRx=0; c.assignedSlot=3;
            p.T.denyId=3;
            p.BroadcastPacket(hello);
            Check(p.T.singles==2 && p.T.batches==2 && p.stamps==2 && c.untoleratedDrops==1 && b.datagramsSentTo==1,"control bypasses batch and skip reliable once");
            p.T.batchResults[1]=SendResult.BufferConsumed; p.T.batchResults[2]=SendResult.NotAttempted;
            int singles=p.T.singles;
            p.BroadcastPacket(state);
            Check(p.sendNotAttempted==1 && p.T.singles==singles && p.T.lastBatchCount==2 && b.datagramsSentTo==1,"broadcast does not retry SDK skip");
            p.T.denyId=0;
            p.T.batchResults[1]=p.T.batchResults[2]=p.T.batchResults[3]=SendResult.Sent;
            a.stablePoof=false; b.stablePoof=false;
            byte[] inner=EnemyTransmogrifyWire.Build(1,2,true,"guid",1f,2f,"custom-vfx",false,3,WireProtocol.Revision);
            byte[] poof=p.WrapWorldPacket(inner);
            p.BroadcastPacket(poof);
            byte[] legacy=p.T.byId[1];
            Check(p.T.lastBatchCount==MaxPeers && legacy==p.T.byId[2] && p.T.byId[3]==poof && legacy!=poof,"one legacy visual copy per broadcast");
            Check(legacy.Length<poof.Length && legacy[WireProtocol.EnvelopeSize+EnemyTransmogrifyWire.VfxLengthOffset]==0
                && (poof[WireProtocol.EnvelopeSize+EnemyTransmogrifyWire.FlagsOffset]&EnemyTransmogrifyWire.FlagRegisteredVfx)!=0,"legacy bytes and input unchanged");
            var buf = new SteamSocketSend[4];
            for(int i=0;i<4;i++) buf[i]=new SteamSocketSend { Peer=Handle(i+1), Buffer=state, Count=7, Offset=2 };
            p.T.batchResults[1]=SendResult.NotAttempted; p.T.batchResults[2]=SendResult.Dropped; p.T.batchResults[3]=SendResult.BufferConsumed;
            long skips=p.sendNotAttempted, packets=p.packetsOut, drops=p.sendDropped;
            p.SubmitReadySends((IReadySendBatch)p.T,buf,3,true);
            Check(p.T.singles==singles+1 && p.T.lastOffset==2 && p.T.lastCount==7 && p.T.lastId==1
                && p.packetsOut==packets+2 && p.sendNotAttempted==skips+1 && p.sendDropped==drops+1,"mesh retries only skipped entry");
            Check(buf[0].Buffer==null && buf[1].Buffer==null && buf[2].Buffer==null && buf[3].Buffer==state,"clear exactly submitted slots");
            buf[0]=buf[3]; p.T.batchResults[4]=SendResult.NotAttempted; p.T.repeatSingle=true; skips=p.sendNotAttempted;
            p.SubmitReadySends((IReadySendBatch)p.T,buf,1,true);
            Check(p.sendNotAttempted==skips+2 && p.T.singles==singles+2,"skipped retry outcome accounted, not retried again");
            buf[0]=buf[3]; p.T.throwInBatch=true; bool caught=false;
            try { p.SubmitReadySends((IReadySendBatch)p.T,buf,1,true); } catch(InvalidOperationException) { caught=true; }
            Check(caught && buf[0].Buffer==null && buf[3].Buffer==state,"batch throw propagates after cleanup");
            p.T.throwInBatch=false;
            p.HasManualPeer=true; p.manualPeer=c.handle;
            p.BroadcastPacket(state);
            Check(p.T.lastId==3 && p.T.singles==singles+3,"client single manual peer even with three entries");
            p.T.denyId=3; p.BroadcastPacket(state); Check(p.T.singles==singles+3,"client gated");
            EtgMultiplayerPlugin single=new EtgMultiplayerPlugin(true); single.Seat(1,1,0); single.BroadcastPacket(state);
            Check(single.T.batches==0 && single.T.singles==1,"single-target host bypasses batch");
        }
        private static void Recovery() {
            EtgMultiplayerPlugin p=new EtgMultiplayerPlugin(false);
            Peer old=p.Seat(1,1,0);
            for(int i=0;i<31;i++) p.NoteUntoleratedDrop(old,3,"test");
            Check(!old.transportRecoveryPending && old.untoleratedDrops==31 && p.pendingTransportRecovery.Count==0,"below drop limit");
            p.NoteUntoleratedDrop(old,3,"test"); p.NoteUntoleratedDrop(old,3,"test"); p.NoteUntoleratedDrop(null,3,"test");
            Check(old.transportRecoveryPending && old.untoleratedDrops==0 && p.untoleratedDrops==34
                && p.untoleratedDropEscalations==1 && p.pendingTransportRecovery[old.handle]==old,"threshold/drop while pending/null");
            Peer replacement=p.Seat(1,1,0);
            p.ProcessTransportRecovery();
            Check(p.sequence=="" && p.pendingTransportRecovery.Count==0 && p.peers[Handle(1)]==replacement,"stale recovery cannot retire new peer");
            replacement.untoleratedDrops=uint.MaxValue; p.NoteUntoleratedDrop(replacement,3,"test");
            p.ProcessTransportRecovery();
            Check(p.sequence=="retire;deferred;close;hold;drop:reliable-overflow;" && !p.peers.ContainsKey(Handle(1)),"host recovery order");
            p.sequence=""; p.holdSeat=true; old=p.Seat(1,1,0); p.pendingTransportRecovery[old.handle]=old; p.ProcessTransportRecovery();
            Check(p.sequence=="retire;deferred;close;hold;","retained seat not dropped");
            p.sequence=""; p.HasManualPeer=true; p.manualPeer=Handle(1); p.activeTransportKind=TransportKind.Udp;
            old=p.Seat(1,1,0); p.pendingTransportRecovery[old.handle]=old; p.ProcessTransportRecovery();
            Check(p.sequence=="retire;deferred;close;discard;udp;manual;reliable-overflow;rx;connect;" && p.manualPeer.id==6,"client recovery order");
        }
        private static void Coalescing() {
            EtgMultiplayerPlugin p=new EtgMultiplayerPlugin(true), q=new EtgMultiplayerPlugin(true);
            Peer a=p.Seat(1,1,0), b=p.Seat(2,2,0), dead=p.Seat(3,3,PeerTimeout);
            Peer other=q.Seat(1,1,0);
            byte[] inner=Packet(0x1d);
            Check(!p.TryCoalesceWorldBroadcast(null) && !p.TryCoalesceWorldSend(inner,Handle(0)) && !p.TryCoalesceWorldSend(Packet(3),a.handle),"ineligible/invalid not queued");
            Check(p.SingleCallback==null && q.BatchCallback==null && p.Scratch!=q.Scratch && p.stateCoalescer!=q.stateCoalescer,"eager state, lazy independent callbacks");
            Check(p.TryCoalesceWorldBroadcast(inner) && q.TryCoalesceWorldSend(inner,other.handle),"separate queued frames");
            Delegate single=p.SingleCallback, batch=p.BatchCallback;
            Check(single!=null && batch!=null && !ReferenceEquals(single,q.SingleCallback)
                && !ReferenceEquals(batch,q.BatchCallback) && p.pendingTransportRecovery!=q.pendingTransportRecovery,"callbacks and queue are per instance");
            Check(p.stateCoalescer.SubPacketsBuffered==2 && p.broadcastPeerSkips==1 && p.broadcastPeerSends==2 && p.packetsOut==0,"coalesce live-peer gate");
            Check(p.TryCoalesceWorldBroadcast(inner) && ReferenceEquals(single,p.SingleCallback) && ReferenceEquals(batch,p.BatchCallback),"reuse delegates");
            p.T.batchResults[1]=SendResult.BufferConsumed; p.T.batchResults[2]=SendResult.Dropped;
            p.FlushStateCoalescer();
            Check(p.T.batches==1 && p.T.singles==0 && a.datagramsSentTo==1 && b.datagramsSentTo==0 && dead.traces==0 && p.sendDropped==1,"mixed batch completions");
            byte[] env=p.T.byId[1];
            Check(env[4]==WireProtocol.MsgWorldEnvelope && env[WireProtocol.EnvelopeSize+4]==StateFrameCoalesceWire.Message
                && env[WireProtocol.EnvelopeSize+6]==2 && p.profiled==WireProtocol.EnvelopeSize+8+2*(2+inner.Length),"coalesced opcode/count/length");
            Check(BitConverter.ToUInt16(env,WireProtocol.OffsetFloor)==p.hostFloorCounter
                && BitConverter.ToUInt32(env,WireProtocol.OffsetSessionEpoch)==p.sessionEpoch
                && BitConverter.ToUInt32(env,WireProtocol.OffsetOriginBinding)==p.LocalOriginBinding(),"host envelope stamp");
            Check(p.sendAttempts==2 && p.enemyReplicaAdmission.calls==0 && p.logs==0 && q.sendAttempts==0,"slice completion distinct from ordinary completion");
            q.FlushStateCoalescer();
            Check(q.T.singles==1 && other.datagramsSentTo==1 && q.profiled==WireProtocol.EnvelopeSize+inner.Length && p.packetsOut==1,"one peer single callback; independent counters");
            p.HasManualPeer=true; p.manualPeer=b.handle; p.T.denyId=2;
            long n=p.stateCoalescer.SubPacketsBuffered;
            Check(p.TryCoalesceWorldBroadcast(inner) && p.stateCoalescer.SubPacketsBuffered==n,"client unsendable consumes broadcast");
            p.T.denyId=0;
            Check(p.TryCoalesceWorldBroadcast(inner),"client manual enqueue");
            p.FlushStateCoalescer();
            Check(p.T.singles==1 && p.T.lastId==2 && BitConverter.ToUInt16(p.T.byId[2],WireProtocol.OffsetFloor)==p.myFloor,"client envelope uses local floor");
            p.TryCoalesceWorldSend(inner,b.handle); p.localSessionLeftNatively=true;
            Check(!p.TryCoalesceWorldBroadcast(inner) && !p.TryCoalesceWorldSend(inner,b.handle),"leave blocks enqueue");
            p.FlushStateCoalescer(); p.localSessionLeftNatively=false; p.FlushStateCoalescer();
            Check(p.T.singles==1,"leave clears pending frames");
            p.TryCoalesceWorldSend(inner,b.handle); p.T.state=TransportState.Closed;
            Check(!p.TryCoalesceWorldBroadcast(inner),"not-ready prevents enqueue");
            p.FlushStateCoalescer(); p.T.state=TransportState.Connected; p.FlushStateCoalescer();
            Check(p.T.singles==1,"not-ready clears pending buffers");
            // Exhaust the real coalescer's fixed slots via direct enqueue. The broadcast's
            // one live recipient must fall back immediately, not ask the caller to repeat it.
            EtgMultiplayerPlugin full=new EtgMultiplayerPlugin(false);
            for(int i=1;i<=StateFrameCoalescer.MaxTrackedPeers;i++)
                Check(full.TryCoalesceWorldSend(inner,Handle(i)),"fill fixed slot");
            Peer overflow=full.Seat(12,1,0);
            Check(full.TryCoalesceWorldBroadcast(inner) && full.wraps==1 && full.T.lastId==12
                && overflow.datagramsSentTo==1,"per-target fallback, no second broadcast");
        }
        private static long Warm() {
            EtgMultiplayerPlugin p=new EtgMultiplayerPlugin(true);
            Peer a=p.Seat(1,1,0); p.Seat(2,2,0);
            byte[] inner=Packet(0x1d);
            // Warm session Guid caches, JIT, transport policy and both callback targets.
            for (int i=0;i<8192;i++) { p.SendTo(inner,a.handle); p.BroadcastPacket(inner); p.TryCoalesceWorldBroadcast(inner); p.FlushStateCoalescer(); }
            long packets=p.packetsOut; long start=GC.GetAllocatedBytesForCurrentThread();
            for (int i=0;i<32768;i++) { p.SendTo(inner,a.handle); p.BroadcastPacket(inner); p.TryCoalesceWorldBroadcast(inner); p.FlushStateCoalescer(); }
            long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
            Check(p.packetsOut-packets==32768L*5 && p.T.batches==(8192+32768)*2 && p.T.singles==8192+32768,"measured paths actually sent");
            Check(bytes==0,"measured send paths allocated "+bytes);
            return bytes;
        }
        public static string RunTicket() {
            Results(false); Results(true); Admission(); BroadcastAndRetry(); Recovery(); Coalescing();
            long bytes=Warm();
            return "PASS W16-09 checks="+checks+" warmed 32768 rounds/163840 accepted sends, "+bytes+" B; wire="+WireProtocol.Revision
               +" compat="+WireProtocol.CompatibilityRevision+" (offline in-memory C# 5)";
        }
    }
}
namespace UnityEngine { public static class Time { public static float unscaledTime; } }
'@
) -join [Environment]::NewLine
if ($DeliveryFixture) { return $code }
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/nowarn:0649,0414'
if ($Baseline) { 'BASELINE original partial:' } else { 'CANDIDATE production domain and adapters:' }
[EtgMultiplayer.EtgMultiplayerPlugin]::RunTicket()
