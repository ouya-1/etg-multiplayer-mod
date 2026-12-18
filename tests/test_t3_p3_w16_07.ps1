#requires -Version 7.0
# Real death/health domains, wire codecs, receiver, and per-plugin adapters.
# The endpoints below replace transport, Unity's clock/health, and descriptor presentation.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot 'test_track_n3_state.ps1') # Invoke-N3Fixture: C# 5, in memory
$base = '6264553faa31b79068d6c4a5274fdc3d30db4887'
$combat = 'src/Gameplay/Combat/'
$death = $combat + 'EtgMultiplayerDeathStream.cs'
$boss = $combat + 'EtgMultiplayerBossRevival.cs'
function Read-Unit([string]$path) { [IO.File]::ReadAllText((Join-Path $root $path)) }
function Frozen([string]$path) {
    $lines = git --no-optional-locks -C $root show ($base + ':' + $path)
    if ($LASTEXITCODE) { throw "Cannot read $base $path" }
    $lines -join [char]10
}
$opts = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Parse([string]$code) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($code, $opts)
    $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq Error)
    if ($errors.Count) { throw ($errors -join [Environment]::NewLine) }
    $tree.GetRoot()
}
function Member($owner, [string]$name) {
    $hits = @($owner.Members | Where-Object {
        $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name })
    if ($hits.Count -ne 1) { throw "Expected one $name in $($owner.Identifier)" }
    $hits[0]
}
function Tokens($node) { $node.DescendantTokens().Text -join '|' }

$current = Read-Unit $death
$unit = Parse $current
$ns = $unit.Members[0]
if ($unit.Members.Count -ne 1 -or $ns.Name.ToString() -cne 'EtgMultiplayer' -or $ns.Members.Count -ne 1 -or
    $ns.Members[0].Identifier.ValueText -cne 'DeathStreamReplication' -or $ns.Members[0].Modifiers.ToString() -cne 'internal static') {
    throw 'The death source must contain exactly the standalone DeathStreamReplication'
}
$frozenDeath = Frozen $death
$oldDeath = Member ((Parse $frozenDeath).Members[0]) 'EtgMultiplayerPlugin'
$oldBoss = Parse (Frozen $boss)
$newBoss = Parse (Read-Unit $boss)
if ($newBoss.Usings.ToString().Replace([string][char]13,'') -cne $oldBoss.Usings.ToString().Replace([string][char]13,'')) {
    throw 'Harmony lexical using context changed'
}
$oldOwner = Member $oldBoss.Members[0] 'EtgMultiplayerPlugin'
$newOwner = Member $newBoss.Members[0] 'EtgMultiplayerPlugin'
for ($i = 0; $i -lt $oldOwner.Members.Count; $i++) {
    if ((Tokens $oldOwner.Members[$i]) -cne (Tokens $newOwner.Members[$i])) { throw "Changed BossRevival member $i" }
}
$bridge = @($newOwner.Members | Select-Object -Skip $oldOwner.Members.Count)
$holders = @($bridge | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] })
if (($holders.Declaration.Variables.Identifier.ValueText -join ',') -cne 'deathStreamState,enemyHealthState') {
    throw 'Expected the original two per-instance holders only'
}
foreach ($name in 'deathStreamState','EnemyHealthState','enemyHealthState','EnemyHealthPort','TickEnemyHealth',
    'HandleEnemyHealth','ApplyPendingEnemyHealth','TickPendingEnemyHealth','ReapplyEnemyHealthMirror','ResetEnemyHealthState','DescribeEnemyHealth') {
    if ((Tokens (Member $oldDeath $name)) -cne (Tokens (Member $newOwner $name))) { throw "Changed $name" }
}
$hostUnit = 'using System; using System.Collections.Generic; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' +
    (($bridge | ForEach-Object ToString) -join [char]10) + '} }'
$life = Member ((Parse (Read-Unit ($combat+'EtgMultiplayerModEnemyLifecycle.cs'))).Members[0]) 'EtgMultiplayerPlugin'
$identity = Member ((Parse (Read-Unit 'src/Session/EtgMultiplayerSessionAuthorityAccess.cs')).Members[0]) 'EtgMultiplayerPlugin'
$recent = (Member $life 'PendingDeathResend').ToString()
$order = (Member $life 'IsEnemySampleNewer').ToString()
$revision = (Member $identity 'ProtocolRevision').ToString()
$identityFlow = Member ((Parse (Read-Unit 'src/Session/EtgMultiplayerIdentity.cs')).Members[0]) 'ParticipantIdentityFlow'
$identityUnit = 'namespace EtgMultiplayer { internal sealed class ParticipantIdentityFlow {' +
    (Member $identityFlow 'ProtocolRevision').ToString() + '} }'
$dependencies = @((Read-Unit ($combat+'EtgMultiplayerEnemyHealth.cs')), $identityUnit)
foreach ($name in 'Protocol','ReliableStream','DeathStreamWire','EnemyHealthWire','ProjectileWire') {
    $dependencies += Read-Unit ("src/Networking/EtgMultiplayer$name.cs")
}

$fixture = @'
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
namespace UnityEngine { public static class Time { public static float unscaledTime; } }
public sealed class AIActor { public HealthHaver healthHaver = new HealthHaver(); }
public sealed class HealthHaver {
    public float current = 1, max = 1;
    public float GetMaxHealth() { return max; }
    public float GetCurrentHealth() { return current; }
    public void SetHealthMaximum(float value) { max = value; }
    public void ForceSetCurrentHealth(float value) { current = value; }
}
namespace EtgMultiplayer {
public struct PeerHandle { public int number; }
public partial class EtgMultiplayerPlugin {
    __PROD_INPUTS__
    internal sealed class Peer { public int assignedSlot; public float lastRx; public PeerHandle handle; }
    sealed class EnemyState { public AIActor actor; public int floor; }
    bool IsClient, HasManualPeer = true, sessionStarted = true, verboseLogs;
    int myFloor = 7, hostFloorCounter = 4;
    byte mySlot = 2;
    const float PeerTimeout = 8f;
    PeerHandle manualPeer = new PeerHandle { number = 15 };
    Guid wireSessionId = new Guid("11111111-1111-1111-1111-111111111111");
    Guid CurrentBranchId() { return wireSessionId; }
    readonly ReliableStreamRegistry blankStreams = new ReliableStreamRegistry();
    readonly Dictionary<PeerHandle,Peer> peers = new Dictionary<PeerHandle,Peer>();
    readonly Dictionary<int,EnemyState> enemyStates = new Dictionary<int,EnemyState>();
    readonly List<PendingDeathResend> recentDeathDescriptors = new List<PendingDeathResend>();
    long deathDescriptorResendsSent;
    readonly List<byte[]> parsed = new List<byte[]>(), sent = new List<byte[]>(), broadcasts = new List<byte[]>();
    readonly List<int> targets = new List<int>();
    readonly List<string> logs = new List<string>();

    ReliableStreamRegistry.NamespaceKey Key(int floor, byte domain) {
        return new ReliableStreamRegistry.NamespaceKey(wireSessionId, WireProtocol.OriginKey(0), (ushort)floor, domain);
    }
    void ParseDeathRecords(byte[] packet) {
        uint seq = DeathStreamWire.ReadStreamSeq(packet);
        ReliableTransactionReceiver receiver;
        Check(blankStreams.TryGet(Key(Math.Max(0,myFloor),TransactionDomains.Death),out receiver) &&
            receiver.TerminalPrefix == seq + 1UL && deathStreamState.nextDeathConsume == seq &&
            !deathStreamState.deathStreamHold.ContainsKey(seq), "commit and remove before parse");
        parsed.Add(packet);
    }
    void SendWorldPacket(byte[] packet, PeerHandle handle) { sent.Add(packet); targets.Add(handle.number); }
    bool BroadcastWorldPacket(byte[] packet) { broadcasts.Add(packet); return true; }
    void LogBoth(string line) { logs.Add(line); }

    static int checks;
    static void Check(bool ok, string label) { checks++; if (!ok) throw new Exception(label); }
    static EtgMultiplayerPlugin Client() { return new EtgMultiplayerPlugin { IsClient = true }; }
    static byte[] Death(uint seq) { return DeathStreamWire.DeathPacketForTest(seq,1); }
    static byte[] Health(int id, float current, uint seq) {
        return EnemyHealthWire.Build(EnemyHealthWire.ModeDelta,ProtocolRevision,new ushort[] {(ushort)id},
            new float[] {current},new float[] {20},new uint[] {seq},0,1);
    }
    void AckOnWire(int index,uint terminal) {
        byte slot;
        uint value;
        Check(sent[index].Length == 12 && sent[index][4] == 0xA4 && targets[index] == manualPeer.number &&
            DeathStreamWire.ReadAck(sent[index], ProtocolRevision, out slot, out value) &&
            slot == mySlot && value == terminal, "ACK wire slot, terminal, target");
    }

    static void DeliveryAndAck() {
        var c = Client(); var s = c.deathStreamState; var h = new EtgMultiplayerPlugin();
        Check(h.NextDeathStreamSeq() == 1 && c.NextDeathStreamSeq() == 1 && h.NextDeathStreamSeq() == 2, "per-owner sequence");
        byte[] one = Death(1), two = Death(2), three = Death(3);
        Check(one.Length == 26 && one[4] == 0x1A && DeathStreamWire.IsDeathPacket(one), "descriptor wire");
        h.OfferDeathPacketToStream(one); h.SendDeathAckIfDue();
        Check(h.blankStreams.Count == 0 && h.parsed.Count == 0 && h.sent.Count == 0, "host receive/ack gate");
        Time.unscaledTime = 0;
        c.OfferDeathPacketToStream(null); c.OfferDeathPacketToStream(Death(0));
        c.OfferDeathPacketToStream(three); c.OfferDeathPacketToStream(two); c.OfferDeathPacketToStream(two);
        byte[] conflict = (byte[])two.Clone(); conflict[8]++;
        c.OfferDeathPacketToStream(conflict);
        Check(c.parsed.Count == 0 && s.deathStreamHold.Count == 2 && s.deathStreamHold[2] == two &&
            s.deathStreamHold[3] == three && s.nextDeathConsume == 1 && s.deathStreamDuplicates == 1 &&
            s.deathStreamRefused == 3 && s.deathStreamHeld == 2, "gap hold and duplicate identity");
        c.OfferDeathPacketToStream(one); c.OfferDeathPacketToStream(one);
        Check(c.parsed.Count == 3 && c.parsed[0] == one && c.parsed[1] == two && c.parsed[2] == three &&
            s.deathStreamHold.Count == 0 && s.nextDeathConsume == 4 && s.deathStreamDuplicates == 2 &&
            s.deathStreamConsumed == 3 && s.deathAckDirty, "one ordered parse per sequence");
        c.HasManualPeer = false; c.SendDeathAckIfDue(); c.HasManualPeer = true;
        c.sessionStarted = false; c.SendDeathAckIfDue(); c.sessionStarted = true;
        Check(c.sent.Count == 0 && s.deathAckDirty, "ACK admission");
        c.SendDeathAckIfDue(); c.AckOnWire(0,3);
        c.OfferDeathPacketToStream(Death(4)); Time.unscaledTime = .099f; c.SendDeathAckIfDue();
        Check(c.sent.Count == 1 && s.deathAckDirty, "ACK not before .1");
        Time.unscaledTime = .1f; c.SendDeathAckIfDue(); c.AckOnWire(1,4);
        Time.unscaledTime = 5.099f; c.SendDeathAckIfDue();
        Check(c.sent.Count == 2 && !s.deathAckDirty, "quiet before keepalive");
        Time.unscaledTime = 5.1f; c.SendDeathAckIfDue(); c.AckOnWire(2,4);
        Check(c.DescribeDeathStream() == "dstrm=4/2/2/3/0/0:dack=3/0/0", "client diagnostics");
    }

    static void GapsAndCaps() {
        var c = Client(); c.myFloor = -3; var s = c.deathStreamState;
        Time.unscaledTime = 8; byte[] third = Death(3); c.OfferDeathPacketToStream(third);
        c.TickDeathStreamGap(1000); Time.unscaledTime = 11; c.TickDeathStreamGap(1000);
        Check(c.parsed.Count == 0 && s.deathStreamGapSince == 8 && s.deathStreamAbandons == 0, "three-second boundary");
        Time.unscaledTime = 11.001f; c.TickDeathStreamGap(0);
        Check(c.parsed.Count == 1 && c.parsed[0] == third && s.nextDeathConsume == 4 && s.deathStreamAbandons == 2 &&
            s.deathStreamGapSince == -1 && s.deathAckDirty, "unscaled gap advance");
        c.OfferDeathPacketToStream(Death(1)); Check(c.parsed.Count == 1, "late abandoned prefix");
        c = Client(); s = c.deathStreamState; Time.unscaledTime = 20;
        c.OfferDeathPacketToStream(Death(800)); byte[] low = Death(520); c.OfferDeathPacketToStream(low);
        Check(s.deathStreamBaselinePacket == low && s.deathStreamMinObservedSeq == 520 &&
            s.deathStreamBaselineSince == 20 && s.deathStreamHold.Count == 0, "minimum far baseline");
        Time.unscaledTime = 23; c.TickDeathStreamGap(999);
        Check(c.parsed.Count == 0 && s.nextDeathConsume == 1, "far baseline at grace");
        Time.unscaledTime = 23.001f; c.TickDeathStreamGap(0);
        Check(c.parsed.Count == 1 && c.parsed[0] == low && s.nextDeathConsume == 521 &&
            s.deathStreamBaselinePacket == null && s.deathStreamBaselineSince == -1, "far baseline recovery");
        c.OfferDeathPacketToStream(Death(900)); c.sessionStarted = false; c.TickDeathStreamGap(0);
        Check(s.deathStreamBaselinePacket == null && s.deathStreamBaselineSince == -1 && s.deathStreamMinObservedSeq == 0,
            "inactive gap reset");
        c = Client(); s = c.deathStreamState;
        // The real 256-wide receiver normally rejects earlier. Seed only the separate payload table to reach its guard.
        for (ulong i = 1000; i < 1511; i++) s.deathStreamHold.Add(i,third);
        c.OfferDeathPacketToStream(Death(2));
        Check(s.deathStreamHold.Count == 512 && s.deathStreamHold.ContainsKey(2), "last hold slot");
        c.OfferDeathPacketToStream(Death(3));
        Check(s.deathStreamHold.Count == 512 && !s.deathStreamHold.ContainsKey(3) && s.deathStreamHold[1000] == third &&
            s.deathStreamRefused == 1 && c.parsed.Count == 0, "full hold refuses new");
    }

    Peer AddPeer(int number,int slot,float lastRx) {
        PeerHandle handle = new PeerHandle { number = number };
        var peer = new Peer { assignedSlot=slot, lastRx=lastRx, handle=handle };
        peers[handle] = peer; return peer;
    }
    void CheckBurst(int from,int to,int target,params int[] sequences) {
        int n = 0;
        for (int i = from; i < to; i++) {
            if (targets[i] != target) continue;
            Check(n < sequences.Length && DeathStreamWire.ReadStreamSeq(sent[i]) == sequences[n] &&
                sent[i] == recentDeathDescriptors[sequences[n]].packet, "directed original packet order");
            n++;
        }
        Check(n == sequences.Length, "per-peer resend budget");
    }
    static void HostRedelivery() {
        var p = new EtgMultiplayerPlugin(); var s = p.deathStreamState;
        var one = p.AddPeer(11,1,0); var two = p.AddPeer(22,2,7.99f);
        var zero = p.AddPeer(33,0,0); p.AddPeer(44,3,8); p.peers[new PeerHandle {number=55}] = null;
        byte[] ack = DeathStreamWire.BuildAck(99,3);
        p.HandleDeathAckPacket(ack,null); p.HandleDeathAckPacket(ack,zero);
        p.HandleDeathAckPacket(ack,one); p.HandleDeathAckPacket(ack,one);
        p.HandleDeathAckPacket(DeathStreamWire.BuildAck(1,1),one); p.HandleDeathAckPacket(DeathStreamWire.BuildAck(1,10),two);
        p.HandleDeathAckPacket(null,null); byte[] bad = (byte[])ack.Clone(); bad[7]--; p.HandleDeathAckPacket(bad,one);
        Check(s.deathAckBySlot.Count == 2 && s.deathAckBySlot[1] == 3 && s.deathAckBySlot[2] == 10 &&
            s.deathStreamAcksReceived == 4 && s.deathStreamAckRegressions == 1 && s.deathStreamRefused == 2, "connection watermark");
        p.DrainDeathStreamRedelivery(2); Check(s.deathRedeliverNextAt.Count == 0, "empty ring no throttle");
        p.recentDeathDescriptors.Add(new PendingDeathResend { seq=900, packet=null });
        for (int i=1;i<=12;i++) p.recentDeathDescriptors.Add(new PendingDeathResend {seq=(uint)i,packet=Death((uint)i)});
        Time.unscaledTime = 10000;
        p.DrainDeathStreamRedelivery(2);
        Check(p.sent.Count == 10 && s.deathRedeliverNextAt.Count == 2 && s.deathStreamRedeliverPasses == 2, "first peer bursts");
        p.CheckBurst(0,10,11,4,5,6,7,8,9,10,11); p.CheckBurst(0,10,22,11,12);
        p.DrainDeathStreamRedelivery(2.499f); Check(p.sent.Count == 10,"half-second redelivery throttle");
        p.ForgetDeathAckForSlot(1); p.ForgetDeathAckForSlot(1);
        Check(!s.deathAckBySlot.ContainsKey(1) && !s.deathRedeliverNextAt.ContainsKey(1) &&
            s.deathAckBySlot[2] == 10 && s.deathRedeliverNextAt[2] == 2.5f, "slot-only reset");
        p.DrainDeathStreamRedelivery(2.499f); p.CheckBurst(10,p.sent.Count,11,1,2,3,4,5,6,7,8);
        Check(p.sent.Count == 18, "reconnected slot no throttle");
        p.DrainDeathStreamRedelivery(2.5f); p.CheckBurst(18,p.sent.Count,22,11,12);
        Check(p.sent.Count == 20 && p.deathDescriptorResendsSent == 20 && s.deathStreamRedeliveries == 20 &&
            s.deathStreamRedeliverPasses == 4, "exact half-second and diagnostics");
    }

    static void ResetAndHealth() {
        var a = Client(); var b = Client(); var s = a.deathStreamState;
        Check(a.deathStreamState != b.deathStreamState && a.enemyHealthState != b.enemyHealthState &&
            s.deathStreamHold != b.deathStreamState.deathStreamHold && a.enemyHealthState.enemyHealthPending != b.enemyHealthState.enemyHealthPending,
            "instance isolation");
        // CacheCensus walks directly declared dictionaries/lists on these exact nested field types.
        var flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        foreach (string name in new string[] {"deathStreamState","enemyHealthState"}) {
            var field = typeof(EtgMultiplayerPlugin).GetField(name,flags);
            string type = name == "deathStreamState" ? "DeathStreamState" : "EnemyHealthState";
            Check(field != null && field.IsInitOnly && field.FieldType.FullName == "EtgMultiplayer.EtgMultiplayerPlugin+" + type &&
                field.FieldType.GetFields(BindingFlags.Instance|BindingFlags.Public|BindingFlags.DeclaredOnly).Length ==
                (name == "deathStreamState" ? 24 : 30), "census holder");
        }

        Time.unscaledTime = 40;
        a.OfferDeathPacketToStream(Death(1)); a.SendDeathAckIfDue(); a.OfferDeathPacketToStream(Death(3));
        a.OfferDeathPacketToStream(Death(400)); a.TickDeathStreamGap(0); a.NextDeathStreamSeq();
        a.HandleDeathAckPacket(DeathStreamWire.BuildAck(1,8),a.AddPeer(1,1,0));
        s.deathRedeliverNextAt[1] = 51; a.recentDeathDescriptors.Add(new PendingDeathResend { packet=Death(1), seq=1 });
        b.OfferDeathPacketToStream(Death(2));
        var blank = a.blankStreams.ReceiverFor(a.Key(7,TransactionDomains.Blank));
        var foreign = a.Key(7,TransactionDomains.Death); foreign.WireSessionId = new Guid("22222222-2222-2222-2222-222222222222");
        var foreignStream = a.blankStreams.ReceiverFor(foreign);
        a.blankStreams.ReceiverFor(a.Key(9,TransactionDomains.Death));
        a.HandleEnemyHealth(Health(7,14,2)); b.HandleEnemyHealth(Health(9,18,6));
        a.ClearDeathStreamState(); a.ClearDeathStreamState();
        ReliableTransactionReceiver found;
        Check(a.blankStreams.Count == 2 && a.blankStreams.TryGet(a.Key(7,TransactionDomains.Blank),out found) && found == blank &&
            a.blankStreams.TryGet(foreign,out found) && found == foreignStream && a.logs.Count == 1 &&
            a.logs[0] == "Death stream namespaces dropped on floor reset: 2", "scoped Death namespace reset");
        Check(s.deathStreamSeq == 0 && s.nextDeathConsume == 1 && s.deathStreamHold.Count == 0 && s.deathStreamGapSince == -1 &&
            s.deathStreamBaselineSince == -1 && s.deathStreamBaselinePacket == null && s.deathStreamMinObservedSeq == 0 &&
            !s.deathAckDirty && s.deathAckBySlot.Count == 0 && s.deathRedeliverNextAt.Count == 0 &&
            a.recentDeathDescriptors.Count == 0 && s.deathAckLastSent == 40 && s.deathAckNextSendAt == 40 + .1f &&
            s.deathStreamAcksReceived == 1 && s.deathStreamAcksSent == 1 && s.deathStreamConsumed == 1, "floor reset and lifetime counters");
        Check(a.enemyHealthState.enemyHealthPending.Count == 1 && b.enemyHealthState.enemyHealthPending.Count == 1 &&
            b.deathStreamState.deathStreamHold.Count == 1 && b.blankStreams.Count == 1, "other owner and health survive death reset");
        b.OfferDeathPacketToStream(Death(1)); Check(b.parsed.Count == 2, "other receiver not reset");

        var actor = new AIActor(); a.enemyStates[7] = new EnemyState {actor=actor};
        a.ApplyPendingEnemyHealth(7,actor);
        Check(actor.healthHaver.current == 14 && actor.healthHaver.max == 20 && a.enemyHealthState.enemyHealthPending.Count == 0,
            "legitimate pre-spawn health replay");
        a.HandleEnemyHealth(Health(7,3,3)); a.HandleEnemyHealth(Health(7,17,2));
        Check(actor.healthHaver.current == 3 && a.enemyHealthState.enemyHealthStale == 1, "stale health cannot replace newer");
        actor.healthHaver.current = 1; a.ReapplyEnemyHealthMirror(7,actor);
        Check(actor.healthHaver.current == 3 && a.enemyHealthState.enemyHealthReapplied == 1,"reapply bound mirror");
        // Same registry boundary as retirement: a delayed health frame may wait for a definition;
        // it cannot create an actor or write via an old mirror after removal.
        a.enemyStates.Remove(7); a.HandleEnemyHealth(Health(7,19,4));
        Check(a.enemyStates.Count == 0 && actor.healthHaver.current == 3 && a.enemyHealthState.enemyHealthPending[7].seq == 4,
            "late health cannot revive retired replica");
        Time.unscaledTime = 45.999f; a.TickPendingEnemyHealth(.5f);
        Check(a.enemyHealthState.enemyHealthPending.Count == 1, "six-second expiry not early");
        Time.unscaledTime = 46; a.TickPendingEnemyHealth(.5f);
        Check(a.enemyHealthState.enemyHealthPending.Count == 0 && a.enemyHealthState.enemyHealthDeferredExpired == 1 &&
            a.enemyStates.Count == 0 && actor.healthHaver.current == 3, "retired health expires without revival");
        a.OfferDeathPacketToStream(Death(2)); a.ResetEnemyHealthState();
        Check(s.deathStreamHold.Count == 1 && a.enemyHealthState.enemyHealthMirrored.Count == 0 &&
            a.enemyHealthState.enemyHealthSeqSeen.Count == 0 && b.enemyHealthState.enemyHealthPending.Count == 1 &&
            a.DescribeEnemyHealth().Contains(":defer2/1/1"), "health reset isolated, diagnostics preserved");
        var host = new EtgMultiplayerPlugin(); host.enemyStates[7] = new EnemyState {actor=actor,floor=host.hostFloorCounter};
        host.TickEnemyHealth(.099f); Check(host.broadcasts.Count == 0, "health samples follow dt");
        host.TickEnemyHealth(.0011f);
        Check(host.broadcasts.Count == 1 && host.broadcasts[0].Length == 22 && host.broadcasts[0][4] == 0xC2 &&
            host.broadcasts[0][5] == EnemyHealthWire.ModeSpawn && EnemyHealthWire.Validate(host.broadcasts[0],ProtocolRevision) &&
            host.enemyHealthState.enemyHealthSent[7].seq == 1 && host.deathStreamState.deathStreamHold.Count == 0, "host health cache separate");
    }

    static void Idle() {
        var c = Client(); c.HasManualPeer=false;
        var h = new EtgMultiplayerPlugin(); h.AddPeer(1,1,8);
        h.recentDeathDescriptors.Add(new PendingDeathResend {packet=Death(1), seq=1});
        for (int i=0;i<8192;i++) { c.TickDeathStreamGap(0); c.SendDeathAckIfDue(); h.DrainDeathStreamRedelivery(2); }
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i=0;i<32768;i++) { c.TickDeathStreamGap(0); c.SendDeathAckIfDue(); h.DrainDeathStreamRedelivery(2); }
        long used = GC.GetAllocatedBytesForCurrentThread() - start;
        Check(used == 0 && c.sent.Count==0 && h.sent.Count==0, "idle port allocation (CoreCLR)");
    }

    public static int Main() {
        try {
            DeliveryAndAck(); GapsAndCaps(); HostRedelivery(); ResetAndHealth(); Idle();
            Console.WriteLine("PASS " + checks + " runtime checks; 32768 warmed triples, 0 B (CoreCLR)"); return 0;
        } catch(Exception e) { Console.WriteLine("FAIL " + e.Message); return 1; }
    }
}
}
'@
$fixture = $fixture.Replace('__PROD_INPUTS__',($recent,$order,$revision -join [Environment]::NewLine))
function Probe([string]$implementation,[string]$bridgeSource) {
    $code = [string[]](@($implementation,$fixture) + $dependencies + @($bridgeSource))
    Invoke-N3Fixture $code 'EtgMultiplayer.EtgMultiplayerPlugin'
}
$old = Probe $frozenDeath ''
$new = Probe $current $hostUnit
if ($old.ExitCode -ne 0 -or $new.ExitCode -ne 0 -or ($old.Lines -join '|') -cne ($new.Lines -join '|')) {
    throw "Baseline: $($old.Lines); current: $($new.Lines)"
}
"Baseline and current: $($new.Lines)"
foreach ($mutation in @(
    ,@('deathStreamHold.Count >= DeathStreamHoldCapacity','deathStreamHold.Count > DeathStreamHoldCapacity','full hold refuses new')
    ,@('deathStreamState.deathStreamGapSince <= DeathStreamGapGrace','deathStreamState.deathStreamGapSince < DeathStreamGapGrace','three-second boundary')
    ,@('int slot = connection.assignedSlot;','int slot = slotInPacket;','connection watermark')
)) {
    $needle,$replacement,$failure = $mutation
    if ([regex]::Matches($current,[regex]::Escape($needle)).Count -ne 1) { throw "Ambiguous control: $needle" }
    $negative = Probe $current.Replace($needle,$replacement) $hostUnit
    if ($negative.ExitCode -ne 1 -or ($negative.Lines -join '') -cne "FAIL $failure") {
        throw "Control must fail for $failure, got $($negative.Lines)"
    }
    "Negative rejected: $failure"
}
'W16-07 PASS: standalone type, original BossRevival/Harmony members, real per-instance census holders, 3/3 negative controls'
