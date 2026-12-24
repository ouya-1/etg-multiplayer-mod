#requires -Version 7.0
# Compile the complete Blank/Protocol/stream/profile sources. Reuse just the C# stubs
# from R7 as text. Project SlotAssign, the actual world send/dispatch and both size
# gates; no game, transport, Harmony patching, recovery or unrelated opcode handlers.
$ErrorActionPreference = 'Stop'
$repo = (Join-Path $PSScriptRoot '../../..')
function Plain([string]$path) {
    for ($p = Get-Item -LiteralPath $path -Force; $null -ne $p;) {
        if ($p.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Reparse point: $path" }
        if ($p.PSIsContainer) { $p = $p.Parent } else { $p = $p.Directory }
    }
}
. (Join-Path $PSScriptRoot '../../../tools/test_input_index.ps1')
$byLeaf = @{}
foreach ($file in Get-EtgmSourceFile (Join-Path $repo 'src')) {
    if ($byLeaf.ContainsKey($file.Name)) { throw "Ambiguous source: $($file.Name)" }
    $byLeaf[$file.Name] = $file.FullName
}
function Source([string]$name) {
    $leaf = if ($name -eq 'PoseBufferSlot') { 'PoseBufferSlot.cs' } else { "EtgMultiplayer$name.cs" }
    if (!$byLeaf.ContainsKey($leaf)) { throw "Missing source: $leaf" }
    (Get-TestInputPlainItem $byLeaf[$leaf]).FullName
}
function Part([string]$name, [string]$start, [string]$stop) {
    $s = if ($name -eq 'R7') { $stubText } else { [IO.File]::ReadAllText((Source $name)) }
    $a = $s.IndexOf($start,[StringComparison]::Ordinal)
    if ($a -lt 0 -or $a -ne $s.LastIndexOf($start,[StringComparison]::Ordinal)) { throw "Missing/ambiguous: $start" }
    $b = $s.IndexOf($stop,$a + $start.Length,[StringComparison]::Ordinal)
    if ($b -lt 0) { throw "Missing: $stop" }
    return $s.Substring($a,$b - $a)
}
Plain $PSScriptRoot
Plain (Join-Path $repo 'src')
$r7 = Join-Path $PSScriptRoot '../Networking/test_r7_blanks_sync.ps1'
Plain $r7
$stubText = [IO.File]::ReadAllText($r7)
$gates = & $r7 -ProjectPacketGates
$inputs = 'Blanks','Protocol','PacketInput','PacketSlice','ReliableStream','EffectProfiles' | ForEach-Object { Source $_ }
$inputs += Source PoseBufferSlot
$inputs += Source EffectAttributionState
$inputs += Source EnvironmentAttributionCore
$inputs += Source WireSessionAdmissionIdentityCore
$inputs += Source SessionAdmissionTransitionsCore
$inputs += Source EnemyReplicaRecoveryCore
$fixture = Part R7 'using System;' 'private void SendWorldPacket('
$fixture = $fixture.Replace('__ORIGIN__',(Part TableRage 'public struct TableFlipOrigin' 'public struct TableRageScopeState')).
    Replace('__FLIP__',(Part EnvironmentReplayViews 'private bool IsRemoteBlankTable(' 'private FlippableCover FindTable(')).
    Replace('__EFFECT_SCOPE__',(Part Combat 'private readonly EtgMultiplayerEffectAttributionState effectAttributionState' 'private void ResetEffectAttributionScope(')).
    Replace('__WHOLE__',$gates.Whole).Replace('__RANGE__',$gates.Range).
    Replace('__PACKET_MEMBERS__',$gates.Members).
    Replace('byte revision = data[offset + 7];','byte revision = data[offset + 7], count = data[offset + 6];')
# R7 provides the native stand-ins; project the product replay/freeze owners for both fixture layouts.
$replay = 'internal sealed class EnvironmentReplayQueueCore { ' +
    (Part EnvironmentState 'private bool replayingTableFlip;' 'private FlippableCover playerTableFlipSource;') +
    (Part EnvironmentState 'internal bool ReplayingTableFlip {' 'internal FlippableCover PlayerTableFlipSource {') +
    (Part EnvironmentState 'internal void BeginTableReplay()' 'internal void BeginTrapReplay()') + '}'
$freeze = Part FreezeHits 'internal sealed class FreezeHitAttributionSlotCore' 'public partial class EtgMultiplayerPlugin'
if ($fixture.Contains('__REPLAY_CORE__')) {
    $fixture = $fixture.Replace('__REPLAY_CORE__',$replay).Replace('__FREEZE_CORE__',$freeze)
} else {
    $fixture = $fixture.Replace('internal bool replayingTableFlip;', 'internal readonly EnvironmentReplayQueueCore replayQueue = new EnvironmentReplayQueueCore(); internal bool replayingTableFlip { get { return replayQueue.ReplayingTableFlip; } }')
    $fixture += $replay + $freeze + 'private readonly FreezeHitAttributionSlotCore freezeHitAttribution = new FreezeHitAttributionSlotCore();'
}
$fixture = $fixture.Replace('private Guid participantId = Guid.NewGuid(), wireSessionId = Guid.NewGuid();',
    'private Guid participantId = Guid.NewGuid(); private readonly WireSessionAdmissionIdentityCore.State wireAdmission = new WireSessionAdmissionIdentityCore.State(); private Guid wireSessionId { get { return wireAdmission.WireSessionId; } } private EtgMultiplayerPlugin() { wireAdmission.BeginHost(Guid.NewGuid()); }')
$fixture += Part R7 'private static int checks;' 'private byte[] Packet('
# Keep slot admission on the production forwarding method and its real value port.
$identityIndex = New-TestInputIndex -SourceFiles @((Source Identity),(Source SessionAuthorityAccess),(Source WireSessionAdmissionIdentityCore))
$pluginType = 'EtgMultiplayer.EtgMultiplayerPlugin'
$identityPort = Get-TestMember -Index $identityIndex -Id 'T:EtgMultiplayer.EtgMultiplayerPlugin.ParticipantIdentityPort'
$portCtor = @($identityPort.Node.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ConstructorDeclarationSyntax] })
if ($portCtor.Count -ne 1 -or $identityPort.Path -ine (Source SessionAuthorityAccess)) { throw 'Expected the actual participant identity port' }
$accept = (Get-TestMember -Index $identityIndex -TypeName 'EtgMultiplayer.ParticipantIdentityFlow' -Kind Method -Name AcceptWireSession).Source
$fixture += @(
    (Get-TestMember -Index $identityIndex -TypeName $pluginType -Kind Method -Name AcceptWireSession).Source
    'internal struct ParticipantIdentityPort {'
    (Get-TestMember -Index $identityIndex -TypeName ($pluginType+'+ParticipantIdentityPort') -Kind Field -Name owner).Source
    $portCtor[0].ToString()
    foreach ($name in 'wireSessionId','wireAdmission','originBindings','localIncarnationId','connectionNonce') {
        (Get-TestMember -Index $identityIndex -TypeName ($pluginType+'+ParticipantIdentityPort') -Kind Property -Name $name).Source
    }
    foreach ($name in 'ClearGoopState','ResetGoopWireSession') {
        (Get-TestMember -Index $identityIndex -TypeName ($pluginType+'+ParticipantIdentityPort') -Kind Method -Name $name).Source
    }
    '}'
) -join [Environment]::NewLine
$fixture += Part World 'private readonly byte[][] envelopeBorrowBuffers' '// Lifecycle bounds for the enemy caches'
$fixture += Part BossFlagProgress 'private const byte MsgBossFlagProgress =' 'private const byte NormalLichParadoxProgress'
$fixture += Part World 'private readonly PoseBufferSlot bossProgressReceive' '// The scope is decided'
$fixture += Part World 'private byte[] WrapWithScope(' 'private bool TryWrapWorldPacketInto('
$fixture += Part World 'private byte[] WrapWorldPacket(' '// A pose is floor state'
$fixture += Part World 'private SendResult SendWrappedPoseForOrigin(' 'private void RelayWrappedPoseForOrigin('
$fixture += Part World 'private bool IsWorldSessionEnvelopeReady(' 'private bool BroadcastWorldPacket('
$fixture += Part World 'private void SendWorldPacket(' '// P4 (plan 10.3)'
$fixture += Part World 'private void DispatchWorldEnvelope(' '// HandleWorldPacket itself has Harmony prefixes.'
$fixture += [IO.File]::ReadAllText("$PSScriptRoot/../Networking/fixtures/WorldUnrelatedDelivery.cs.inc")
$slot = Part Session 'bool firstSlotAssignment = mySlot == 0;' 'if (data[6] == 2 && (!sessionStarted'
$fixture += @'
        private readonly OriginBindingTable originBindings = new OriginBindingTable();
        private Guid localIncarnationId;
        private uint connectionNonce;
        private readonly SessionAdmissionTransitionsCore sessionAdmission = new SessionAdmissionTransitionsCore();
        private readonly EnemyReplicaRecoveryCore enemyReplicaRecovery = new EnemyReplicaRecoveryCore();
        private long worldPacketsDroppedNoSession { get { return enemyReplicaRecovery.NoSessionDrops; } }
        private const int PacketSize = 24;
        private Guid ReadParticipantId(byte[] p, int at) { return EnvelopeCodec.ReadGuid(p,at); }
        private void RotateLocalIncarnation(string reason) {}
        private void ResetRatMazeRecoveryBaseline() {}
        private void ClearStatusCrystals() {}
        private void ResetRemotePoseState(string s) {}
        private void BeginRecoveryBarrier(string s,int n) {}
        private void Assign(Guid session, uint binding) {
            byte[] data = new byte[48];
            data[5] = mySlot;
            session.ToByteArray().CopyTo(data,24);
            WriteBlankBits(data,40,binding);
            __ASSIGN__
        }

        // Other opcodes never participate in this fixture.
        private const byte MsgVitalsReport=0, MsgVitalsSnapshot=0, MsgBossState=0, MsgRoomState=0,
            MsgSpectrePhase=0, MsgRunStats=0, MsgCorpseState=0, MsgCorpseRemove=0, MsgCorpseKick=0,
            MsgCorpseBlastFx=0, MsgSuperhotReport=0, MsgSuperhotState=0, MsgEnemyHitAck=0,
            MsgPlayerShotEnds=0, MsgPlayerViewport=0, MsgEnvironmentState=0, MsgEnemyStatus=0,
            MsgPlayerState=0, MsgEnemyDeath=0, MsgEnemyRemove=0, MsgGoopChunk=0, MsgGoopBaselineBegin=0,
            MsgGoopBaselineEnd=0, MsgGoopOps=0;
        private class Inert { public const byte Message = 0; }
        private class EnemyHealthWire : Inert {}
        private class EnemyFormWire : Inert {}
        private class EnemyVfxWire : Inert {}
        private class EnemySubPartsWire : Inert {}
        private class EnemyChildAnimWire : Inert {}
        private class EnemyChildAnimatorWire : Inert {}
        private class EnemyChildAnimationWire : Inert {}
        private class EnemyChildPoseWire : Inert {}
        private long envelopeSessionRejects, envChunkEpochRejectsEver,
            envBeginEpochRejectsEver, envEndEpochRejectsEver, envDeathEpochRejectsEver,
            envRemoveEpochRejectsEver, envSessionGoopOpRejects, wireSessionRejects, envChunkWireRejectsEver,
            envBeginWireRejectsEver, envEndWireRejectsEver, envelopeFloorRejects, envFloorRejectsChunk,
            envChunkFloorRejectsEver, envBeginFloorRejectsEver, envEndFloorRejectsEver, envFloorGoopOpRejects,
            envSrcMismatch, envSrcMismatchChunk, envChunkToDispatch;
        private enum FloorPacketTraceGate { Epoch, Wire, Floor, PoseRoute, Source, Dispatch }
        private void TraceFloorTransitionPacket(byte op, FloorPacketTraceGate stage) {}
        private void ViewportGateRejected(string a, string b) {}
        private void EnsureWireSession() { throw new Exception("unexpected unpooled wrap"); }
        private bool TryCoalesceWorldSend(byte[] p, PeerHandle to) { return false; }
        private void ApplyEnvelopedRemotePose(byte[] p, PeerHandle from, WireEnvelope e) { throw new Exception(); }
        private bool TryGetClientWorldSender(PeerHandle h,byte op,out Peer p) { throw new Exception(); }
        private void DispatchStateCoalescedBatch(byte[] p,PeerHandle from,bool c,int n) { throw new Exception(); }
        private void DispatchClientWorldPacket(byte[] p, PeerHandle from) {
            if (p[4] != MsgBlankAck) throw new Exception("expected ACK");
            HandleBlankAck(p);
        }
        private void HandleClientWorldPacket(byte[] p, PeerHandle from) {
            if (p[4] != MsgBlankUsed) throw new Exception("expected request");
            HandleBlankUsed(p,from);
        }
        private void Receive(byte[] p, PeerHandle from) {
            WireEnvelope e; string why; bool valid;
            if (!EnvelopeCodec.TryRead(p,p.Length,out e,out why)
                || !Range(p,e.InnerOffset,e.InnerLength,out valid) || !valid) return;
            DispatchWorldEnvelope(p,from,e,null,0);
        }
        private void ClearGoopState() {}
        private void ResetGoopWireSession() {}
        private enum SendResult { Sent }
        private EtgMultiplayerPlugin sink;
        private bool countRetries;
        private int retries;
        private Action nested;
        private SendResult SendTo(byte[] p, PeerHandle target) {
            if (countRetries) {
                if (!target.Equals(manualPeer) || p[WireProtocol.EnvelopeSize+4] != MsgBlankUsed
                    || BitConverter.ToUInt32(p,WireProtocol.OffsetOriginBinding) != localOriginBinding)
                    throw new Exception("retry owner");
                retries++;
            } else if (sink != null) {
                if (target.id != sink.mySlot) throw new Exception("wrong destination");
                sink.Receive(p,sink.manualPeer);
            } else {
                if (nested != null) { Action f = nested; nested = null; f(); }
                sent.Add((byte[])p.Clone());
            }
            return SendResult.Sent;
        }
        private byte[] Ack(byte status) {
            for (int i=sent.Count-1; i>=0; --i) {
                byte[] p = sent[i];
                if (p[WireProtocol.EnvelopeSize+4] == MsgBlankAck && p[WireProtocol.EnvelopeSize+6] == status)
                    return p;
            }
            throw new Exception("missing ACK");
        }
        private static void Shape(byte[] p, uint binding, byte status, byte reason) {
            WireEnvelope e; string why;
            Check(EnvelopeCodec.TryRead(p,p.Length,out e,out why) && e.OriginBindingId == binding
                && e.Scope == WireProtocol.ScopeFloor && e.Floor == 1 && e.InnerLength == 16,
                "wrong requester envelope");
            byte[] a = PacketInput.CopyOwned(p,e.InnerOffset,16);
            Check(Whole(a) && a[4] == MsgBlankAck && a[5] == 1 && a[6] == status && a[7] == 255
                && BitConverter.ToUInt32(a,8) == 1 && a[12] == reason && a[13] == 0 && a[14] == 0 && a[15] == 0,
                "ACK layout");
        }
        private const uint Old = 0x01000065u, New = 0x81000065u;
        private static void Rebind(bool executedFirst) {
            EtgMultiplayerPlugin h = Scene(0), c = Scene(1);
            Peer p = h.Join(1);
            p.originBinding = Old;
            c.Assign(h.wireSessionId,Old);
            c.BeginBlankRequest(new Vector2(11,0),10,1,false,true,true);
            byte[] first = c.sent[0];
            h.Receive(first,p.handle);
            byte[] accepted = h.Ack(BlankAckAccepted);
            h.Receive(first,p.handle);
            byte[] duplicateAccepted = h.Ack(BlankAckAccepted);
            h.TickDeferredBlanks();
            byte[] executed = h.Ack(BlankAckExecuted);
            h.Receive(first,p.handle);
            byte[] duplicateExecuted = h.Ack(BlankAckExecuted);
            c.Assign(h.wireSessionId,Old);
            Check(c.blankPendingRequests.Count == 1,"same assignment cleared outbox");
            p.originBinding = New; p.connectionGeneration++;
            c.Assign(h.wireSessionId,New);
            bool retired = c.blankPendingRequests.Count == 0 && c.lastBlankRequestPacket == null;
            c.BeginBlankRequest(new Vector2(22,0),10,1,false,true,true);
            // Lose this first send. Old and new slot, floor, epoch and txn are identical.
            PendingBlankRequest pending = c.blankPendingRequests[1];
            c.Receive(executedFirst ? executed : accepted,c.manualPeer);
            Check(c.blankPendingRequests.ContainsKey(1),"old positive ACK cancelled new #1");
            c.Receive(executedFirst ? accepted : executed,c.manualPeer);
            c.Receive(duplicateAccepted,c.manualPeer); c.Receive(duplicateExecuted,c.manualPeer);
            Check(retired && c.blankTransactionCounter == 1 && c.blankAcksReceived == 0
                && c.blankExecutedAcks == 0 && c.blankPendingRequests[1] == pending,"stale ACK or reset");
            Shape(accepted,Old,1,0); Shape(duplicateAccepted,Old,1,0);
            Shape(executed,Old,2,0); Shape(duplicateExecuted,Old,2,0);
            int before = h.sent.Count;
            h.Receive(first,p.handle);
            Check(h.sent.Count == before && h.blankExecutions == 1,"old request admitted after rebind");
            byte[] a = PacketInput.CopyOwned(accepted,WireProtocol.EnvelopeSize,16);
            byte[] wrong = EnvelopeCodec.Write(a,WireProtocol.ScopeFloor,1,c.sessionEpoch,c.wireSessionId,New);
            c.Receive(wrong,new PeerHandle { id=19 });
            c.Receive(EnvelopeCodec.Write(a,WireProtocol.ScopeFloor,2,c.sessionEpoch,c.wireSessionId,New),c.manualPeer);
            c.Receive(EnvelopeCodec.Write(a,WireProtocol.ScopeFloor,1,c.sessionEpoch+1,c.wireSessionId,New),c.manualPeer);
            c.Receive(EnvelopeCodec.Write(a,WireProtocol.ScopeFloor,1,c.sessionEpoch,Guid.NewGuid(),New),c.manualPeer);
            c.Receive(EnvelopeCodec.Write(a,WireProtocol.ScopeFloor,1,c.sessionEpoch,c.wireSessionId,0),c.manualPeer);
            c.Receive(EnvelopeCodec.Write(a,WireProtocol.ScopeFloor,1,c.sessionEpoch,c.wireSessionId,h.localOriginBinding),c.manualPeer);
            int at = WireProtocol.EnvelopeSize;
            wrong[at+5]=2; c.Receive(wrong,c.manualPeer);
            wrong[at+5]=1; wrong[at+6]=3; c.Receive(wrong,c.manualPeer);
            wrong[at+6]=1; wrong[at+7]=254; c.Receive(wrong,c.manualPeer);
            wrong[at+7]=255; wrong[at+8]=2; c.Receive(wrong,c.manualPeer);
            h.SendBlankAck(1,1,BlankAckRejected,BlankReasonBusy,p.handle);
            byte[] refused = h.Ack(0);
            Shape(refused,New,0,BlankReasonBusy); c.Receive(refused,c.manualPeer);
            Check(c.blankPendingRequests[1] == pending && c.envSrcMismatch == 1 && c.envelopeFloorRejects == 1
                && c.envelopeSessionRejects == 1 && c.wireSessionRejects == 1,"invalid ACK retired retry");
            Time.unscaledTime = pending.nextRetryAt - .01f; c.TickBlankRequests();
            Check(c.sent.Count == 2,"early retry");
            Time.unscaledTime = pending.nextRetryAt; c.TickBlankRequests();
            Check(c.sent.Count == 3 && pending.attempts == 2 && c.blankRequestRetries == 1
                && BitConverter.ToSingle(c.sent[2],at+8) == 22 && BitConverter.ToUInt32(c.sent[2],at+24) == 1,
                "retry lost the new request");
            h.Receive(c.sent[2],p.handle);
            byte[] nowAccepted = h.Ack(1);
            h.worldReplayOrigin.AdmitWorldEnvelope(Old); // intervening traffic must not label a deferred execution
            h.TickDeferredBlanks();
            byte[] nowExecuted = h.Ack(2);
            Shape(nowAccepted,New,1,0); Shape(nowExecuted,New,2,0);
            c.Receive(executedFirst ? nowExecuted : nowAccepted,c.manualPeer);
            Check(c.blankPendingRequests.Count == 0,"matching positive ACK not retired");
            if (!executedFirst) c.Receive(nowExecuted,c.manualPeer);
            h.Receive(c.sent[2],p.handle); h.TickDeferredBlanks();
            Time.unscaledTime = 5; c.TickBlankRequests();
            Check(h.blankExecutions == 2 && h.BlankReceiverFor(p).ExecutedCount == 1
                && c.blankExecutedAcks == 1 && c.sent.Count == 3 && c.blankRequestFailures == 0,
                "duplicate execution or retry after settlement");
            c.BeginBlankRequest(new Vector2(),10,1,false,true,true);
            c.Assign(Guid.NewGuid(),New);
            Check(c.blankPendingRequests.Count == 0 && c.blankTransactionCounter == 0,"session reset");
        }
        private static void NestedSend() {
            EtgMultiplayerPlugin h = Scene(0);
            Peer a = h.Join(1), b = h.Join(2);
            h.nested = delegate { h.SendBlankAck(2,19,BlankAckExecuted,0,b.handle); };
            h.SendBlankAck(1,1,BlankAckAccepted,0,a.handle);
            Shape(h.sent[1],a.originBinding,1,0);
            Check(BitConverter.ToUInt32(h.sent[0],WireProtocol.OffsetOriginBinding) == b.originBinding
                && BitConverter.ToUInt32(h.sent[0],WireProtocol.EnvelopeSize+8) == 19,"nested ACK alias");
            h.sessionStarted = false;
            h.SendBlankAck(1,1,BlankAckAccepted,0,a.handle);
            Check(h.sent.Count == 2 && h.worldPacketsDroppedNoSession == 1,"ACK bypassed session gate");
        }
        private static long Warm() {
            EtgMultiplayerPlugin h = Scene(0), c = Scene(1);
            Peer p = h.Join(1);
            p.originBinding = Old; h.SendBlankAck(1,1,BlankAckAccepted,0,p.handle);
            byte[] stale = h.Ack(1);
            p.originBinding = New; c.Assign(h.wireSessionId,New);
            c.BeginBlankRequest(new Vector2(),10,1,false,true,true);
            PendingBlankRequest pending = c.blankPendingRequests[1];
            h.sink = c; c.countRetries = true; Time.unscaledTime = 1f;
            long delta = -1;
            for (int pass=0; pass<2; ++pass) {
                int n = pass == 0 ? 1024 : 10000;
                int before = c.retries;
                long start = GC.GetAllocatedBytesForCurrentThread();
                for (int i=0; i<n; ++i) {
                    // Only first creation and transport are excluded. Use real pending lookup,
                    // dictionary removal, due retry, envelope rent/return and ACK dispatch.
                    c.blankPendingRequests[1] = pending; pending.nextRetryAt = 1f;
                    c.Receive(stale,c.manualPeer);
                    c.TickBlankRequests();
                    h.SendBlankAck(1,1,(i&1) == 0 ? BlankAckAccepted : BlankAckExecuted,0,p.handle);
                    if (c.blankPendingRequests.Count != 0) throw new Exception("warm ACK missed");
                }
                delta = GC.GetAllocatedBytesForCurrentThread()-start;
                Check(c.retries-before == n,"stale ACK suppressed warm retry");
            }
            Check(delta == 0,"allocated bytes: " + delta);
            return delta;
        }
        public static int Main() {
            try {
                Check(WireProtocol.Revision == 255 && WireProtocol.CompatibilityRevision == 414,"protocol");
                Rebind(false); Rebind(true); NestedSend();
                long bytes = Warm();
                Console.WriteLine("R9_B_SESSION checks={0} failures=0 warm=10000 allocatedBytes={1} wire=255 compat=414 native=false network=false",checks,bytes);
                return 0;
            } catch (Exception error) { Console.Error.WriteLine(error); return 1; }
        }
    }
}
'@
$fixture = $fixture.Replace('__ASSIGN__',$slot)
$fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$work = Join-Path ([IO.Path]::GetTempPath()) ('.r9b-' + [Guid]::NewGuid().ToString('N'))
$cs = Join-Path $work 'Fixture.cs'
$exe = Join-Path $work 'Fixture.exe'
$oldTemp,$oldTmp = $env:TEMP,$env:TMP
$null = New-Item -ItemType Directory -Path $work
try {
    Plain $work
    $env:TEMP = $env:TMP = $work
    [IO.File]::WriteAllText($cs,($fixture + [Environment]::NewLine + "namespace EtgMultiplayer { internal static class ParticipantIdentityFlow { $accept } }"))
    & "$fw\csc.exe" /nologo /noconfig /langversion:5 /optimize+ /codepage:65001 '/nowarn:0649,0414,0169' "/r:$fw\System.dll" "/r:$fw\System.Core.dll" "/out:$exe" $cs @inputs
    if ($LASTEXITCODE) { throw "R9B compile failed: $LASTEXITCODE" }
    & $exe
    if ($LASTEXITCODE) { throw "R9B regression failed: $LASTEXITCODE" }
} finally {
    $env:TEMP,$env:TMP = $oldTemp,$oldTmp
    Plain $work
    foreach ($path in @($exe,$cs)) {
        if (Test-Path -LiteralPath $path) { Plain $path; [IO.File]::Delete($path) }
    }
    [IO.Directory]::Delete($work,$false)
}
