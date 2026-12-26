#requires -Version 7.0
# Real host capture, receive, replay, tick and cleanup. Unity, transport and drawing
# are fixtures. Compile with Framework csc C# 5 and run the assembly in pwsh.
param([string]$Baseline, [ValidateRange(1,10)][int]$Rounds=1)
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
function Source([string]$suffix) {
    $hits = @(Get-ChildItem (Join-Path ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))) src) -Recurse -File -Filter "EtgMultiplayer$suffix.cs")
    if ($hits.Count -ne 1) { throw "Missing or ambiguous $suffix" }
    if ($Baseline) {
        $path = [IO.Path]::GetRelativePath($root,$hits[0].FullName).Replace('\','/')
        $source = git --no-pager --no-optional-locks --no-replace-objects --no-lazy-fetch -C $root show "${Baseline}:$path"
        if ($LASTEXITCODE) { throw "Missing ${Baseline}:$path" }
        return $source -join "`n"
    }
    [IO.File]::ReadAllText($hits[0].FullName)
}
function Between([string]$s, [string]$first, [string]$last) {
    $i = $s.IndexOf($first, [StringComparison]::Ordinal)
    if ($i -lt 0) { throw "missing $first" }
    $j = $s.IndexOf($last, $i + $first.Length, [StringComparison]::Ordinal)
    if ($j -lt 0) { throw "missing $last" }
    $s.Substring($i, $j - $i)
}
$beam = Source 'MimicBeam'
foreach ($dll in 'Microsoft.CodeAnalysis', 'Microsoft.CodeAnalysis.CSharp') {
    Add-Type -Path (Join-Path $PSHOME "$dll.dll")
}
$lifecycle = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Source 'ModEnemyLifecycle'))
$ghost = $lifecycle.GetRoot().DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'TickEnemyGhosts'
}
$retire = @($ghost.Body.Statements | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ForStatementSyntax] -and $_.ToString().Contains('RemoveEnemyState(')
})
if ($retire.Count -ne 1) { throw 'Expected the enemy timeout retirement loop' }
$wire = Source 'MimicBeamWire'
$wire = $wire -creplace 'static bool TryReadFragment\(byte\[\] data, int offset,[^)]*\)\s*\{', '$& Probe.Envelopes++;'
$projectile = Source 'ProjectileWire'
$protocol = Source 'Protocol'
$logging = Source 'ModLoggingShutdown'
$switches = Source 'PerfSwitches'
$constants = [regex]::Matches($protocol, '(?m)^        public const \w+ (?:Magic|MaxInnerPayload|EnvelopeSize|DatagramBudget|Revision|CompatibilityRevision) = [^;]+;').Value -join [Environment]::NewLine
$members = @(
    Between $beam 'public const string MimicBeamGuid' 'private static bool HasCapturedEnemyBeam('
    Between $beam 'private sealed class HostMimicBeam' 'private sealed class MimicBeamSource'
    Between $beam 'private sealed class MimicBeamView' 'private sealed class MimicBeamTemplate'
    Between $beam 'private void UploadMimicBeamMesh(' 'private void MimicBeamResourceMiss('
    Between $switches 'private struct StatusLogSample' 'private void LogCritical('
    Between $beam 'private readonly HashSet<int> hostMimicBeamCandidates' 'private void InstallMimicBeamHooks('
    Between $beam 'public void CaptureMimicBeam(' 'private MimicBeamTemplate GetMimicBeamTemplate('
    Between $beam 'private void TickMimicBeams(' 'private void LogMimicBeamDetails('
    $beam.Substring($beam.IndexOf('private void DropMimicBeam(int id)', [StringComparison]::Ordinal))
) -join [Environment]::NewLine
# Read the existing independent little-endian writer, sample and Unity input stubs as text.
$wf = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'test_wf1_mimic_beam_alloc.ps1'))
$inputs = @(
    Between $wf 'const uint Collection =' 'static void Check('
    Between $wf 'static void Same(' 'public class AIBeamShooter'
    Between $wf 'class Sample {' 'void Drive('
) -join [Environment]::NewLine
$fixture = @'
namespace R19A.EtgMultiplayer {
using System;
using System.IO;
using System.Diagnostics;
using System.Collections.Generic;
using Wire = MimicBeamWire;
using Frame = MimicBeamWire.Frame;

static class WireProtocol { CONSTANTS }
static class ShutdownLogFlow { SHOULD_LOG }
public sealed class Probe {
    internal static int Envelopes;
    const byte ProtocolRevision = WireProtocol.Revision;
    const int N = 5000;
    static int checks;
    static void Check(bool ok, string name) {
        checks++;
        if (!ok) throw new Exception(name);
    }
    INPUTS
    public class AIBeamShooter { public Component beam; }
    public class BeholsterController { public Component LaserBeam; }
    public class AIActor {
        public GameObject gameObject = new GameObject();
        public object CompanionOwner;
        public bool IsGone;
        public string EnemyGuid = BeholsterBeamGuid;
        public GameObjectHealth healthHaver = new GameObjectHealth();
        public AIBeamShooter[] shooters = new AIBeamShooter[0];
        internal BeholsterController beholster = new BeholsterController();
        public T GetComponent<T>() where T:class { return beholster as T; }
        public T[] GetComponents<T>() { return (T[])(object)shooters; }
    }
    public class GameObjectHealth { public bool IsDead; }
    class EnemyState {
        public int floor = 1;
        public AIActor actor = new AIActor();
        public bool hasCapturedBeam, visible = true, gunHidden;
    }
    class MimicBeamTemplate {}
    class Material {}
    bool verboseLogs;
    int logs, details;
    string lastLog;
    static class Time { public static float unscaledTime; }
    static class UnityEngine { public static class Object { public static void Destroy(object o) {} } }
    static class Mathf { public static float Clamp01(float v) { return Math.Max(0f, Math.Min(v,1f)); } }
    static class BossChildrenWire { public static uint Key(string name) { return Collection; } }
    static bool CanCreateEnemyDummies() { return true; }
    static bool HasCapturedEnemyBeam(AIActor actor) { return actor != null; }
    static Component MimicBeamBeam(AIBeamShooter shooter) { return shooter.beam; }
    bool sessionStarted = true, hosting = true, IsClient, tombstone;
    int hostFloorCounter = 1, myFloor = 1, draws, packets;
    bool IsEnemyTombstoned(int id) { return tombstone; }
    readonly Dictionary<int,EnemyState> enemyStates = new Dictionary<int,EnemyState>();
    readonly EnemyState state = new EnemyState();
    Probe(bool client) { IsClient=client; Time.unscaledTime=0; enemyStates[7]=state; }
    void HideMimicBeam(int id) {}
    void DestroyMimicBeamView(int id) {}
    void LogMimicBeamDetails(float now) { details++; }
    void LogBoth(string message) { logs++; lastLog=message; }
    Action<Frame> drawing;
    bool DrawMimicBeam(Frame frame) {
        draws++;
        if (drawing != null) drawing(frame);
        return true;
    }
    bool BroadcastWorldPacket(byte[] data) {
        Check(Wire.ValidFragment(data,255), "host packet");
        packets++;
        return true;
    }
    void Capture(Component beam) { CaptureMimicBeam(7,state.actor,null,beam); }

    void Host() {
        var s = new Sample(7,44,66,"Host");
        Capture(null);
        s.f.Indices[0] = 44;
        Capture(s.beam);
        Time.unscaledTime = 0.125f;
        Capture(null);
        Check(packets==0, "never published");
        s.f.Indices[0] = 0;
        Time.unscaledTime = 1f;
        state.actor.beholster.LaserBeam=s.beam;
        TickMimicBeams(0.0625f);
        Check(mimicBeamState.mimicBeamTxVisible==1, "tick published");
        state.actor.beholster.LaserBeam=null;
        Capture(null);
        Check(mimicBeamState.mimicBeamTxCease==1,"immediate cease");
        Time.unscaledTime=1.049f;
        Capture(null);
        Check(mimicBeamState.mimicBeamTxCease==1,"sample interval");
        for (int i=1;i<=80;i++) {
            Time.unscaledTime=1f+i/16f;
            Capture(null);
            TickMimicBeams(0.0625f);
            Check(mimicBeamState.mimicBeamTxCease==Math.Min(i+1,12),"fixed 0.75 s replay boundary");
        }
        Check(mimicBeamState.mimicBeamSequence==13 && packets==13,"no idle sequence or packet");
        Capture(s.beam);
        Capture(null);
        Time.unscaledTime+=0.0625f;
        Capture(null);
        Check(mimicBeamState.mimicBeamTxVisible==2 && mimicBeamState.mimicBeamTxCease==14 && mimicBeamState.mimicBeamBegins==2,"restart");
        var second = new AIBeamShooter();
        state.actor.shooters = new AIBeamShooter[] { new AIBeamShooter(), second };
        CaptureMimicBeam(7,state.actor,second,s.beam);
        Time.unscaledTime=7;
        CaptureMimicBeam(7,state.actor,second,null);
        Capture(null);
        Check(mimicBeamState.mimicBeamTxCease==15 && mimicBeamState.mimicBeamTxVisible==3,"independent slots");
        DropMimicBeam(7);
        Check(hostMimicBeams.Count==0 && hostMimicBeamShooters.Count==0,"host drop");
    }

    static byte[][] Pack(int v,int i,uint seq,byte slot,string name) {
        var f = new Sample(7,v,i,name).f;
        f.Sequence=seq; f.EmitterSlot=slot;
        if (v!=0) {
            f.Vertices[0].R=(byte)seq;
            f.Vertices[v-1].B=(byte)(seq+slot);
            f.Indices[i-1]=(ushort)(seq%v);
        }
        var all = new byte[Chunks(f)][];
        for (int j=0;j<all.Length;j++) {
            all[j]=Reference(f,j);
            Same(all[j],Wire.Encode(f,255,j));
        }
        return all;
    }
    static void Stamp(byte[][] all, uint seq) {
        for (int i=0;i<all.Length;i++) ProjectileWire.WriteUInt32(all[i],8,seq);
        if (all[0].Length>104) all[0][114]=(byte)seq;
    }
    void Feed(byte[][] all) {
        for (int i=all.Length-1;i>=0;i--) HandleMimicBeam(all[i]);
    }
    Wire.Replay.Entry Entry(byte slot) {
        foreach (var pair in mimicBeamReplay)
            if (pair.Key==(7|(slot<<16))) return pair.Value;
        throw new Exception("missing entry");
    }
    void Verify(byte[][] packetsIn,byte slot) {
        var f=Entry(slot).Frame;
        for(int i=0;i<packetsIn.Length;i++) Same(packetsIn[i],Wire.Encode(f,255,i));
    }

    void Headers() {
        byte[][] all=Pack(48,69,1,2,LongName);
        var truncated=(byte[])all[0].Clone();
        Array.Resize(ref truncated,truncated.Length-1);
        var wrongRevision=(byte[])all[0].Clone(); wrongRevision[6]^=1;
        HandleMimicBeam(truncated); HandleMimicBeam(wrongRevision);
        Check(mimicBeamState.mimicBeamRejected==2 && mimicBeamPending.Count==0,"truncation and revision before admission");
        Frame f;
        Check(Wire.TryRead(all[0],255,out f),"first fragment");
        int sv,vc,si,ic;
        Check(Wire.ReadInto(all[1],255,f,out sv,out vc,out si,out ic)
            && sv==44 && vc==4 && si==66 && ic==3,"second slice");
        foreach (int k in new int[] {5,8,12,14,16,20,24,28,32,36,40,44,48,49,50,73,74,76,77,78,79,81}) {
            var diff=(byte[])all[1].Clone();
            diff[k]^=(byte)(k==5 || k==8 ? 2 : 1);
            Check(Wire.ValidFragment(diff,255),"header variant "+k);
            Check(!Wire.ReadInto(diff,255,f,out sv,out vc,out si,out ic)
                && !Wire.MatchesSlice(diff,255,f),"header mismatch");
        }
        foreach (var diff in new byte[][] { Pack(52,69,1,2,LongName)[1], Pack(48,72,1,2,LongName)[1],
            Pack(48,69,1,2,"ABC")[1] }) {
            Check(!Wire.ReadInto(diff,255,f,out sv,out vc,out si,out ic),"shape/name mismatch");
        }
        Check(Wire.MatchesSlice(all[1],255,f) && !Wire.MatchesSlice(all[1],254,f),"match and revision");
        Check(!Wire.ReadInto(null,255,f,out sv,out vc,out si,out ic) && !Wire.MatchesSlice(all[1],255,null),"null");
        foreach (int k in new int[] {0,4,6,7,80,86,88,90,92,94,103}) {
            byte[] bad=(byte[])all[1].Clone(); bad[k]^=1;
            HandleMimicBeam(bad);
            Check(!Wire.ValidFragment(bad,255) && mimicBeamPending.Count==0,"malformed");
        }
        var badName=Pack(48,69,1,2,"A")[0];
        badName[52]=65;
        HandleMimicBeam(badName);
        tombstone=true; HandleMimicBeam(all[0]); tombstone=false;
        Check(mimicBeamPending.Count==0 && mimicBeamState.mimicBeamPendingBytes==0,"padding/tombstone");
        foreach(var p in new byte[][][] {Pack(4,135,2,2,null),Pack(92,6,3,2,"X"),Pack(1024,1536,4,2,LongName)}) {
            Feed(p); Verify(p,2);
        }
    }

    void Generations() {
        var a=Pack(92,135,1,0,"A");
        var b=Pack(92,135,2,0,"A");
        var c=Pack(92,135,3,0,"A");
        var other=Pack(92,135,2,1,"B");
        Feed(a); var first=Entry(0).Frame;
        HandleMimicBeam(b[1]); HandleMimicBeam(c[2]); HandleMimicBeam(other[0]);
        HandleMimicBeam(b[1]); HandleMimicBeam(c[0]);
        Check(mimicBeamPending.Count==3 && mimicBeamState.mimicBeamRejected==1 && mimicBeamState.mimicBeamReceived==1,"duplicate + overlap");
        var owners = new HashSet<object>();
        owners.Add(first.Vertices); owners.Add(first.Indices);
        foreach (var p in mimicBeamPending.Values)
            Check(owners.Add(p.frame.Vertices) && owners.Add(p.frame.Indices),"exclusive in-flight geometry");
        Verify(a,0);
        HandleMimicBeam(b[0]); HandleMimicBeam(b[2]); Verify(b,0); var second=Entry(0).Frame;
        HandleMimicBeam(other[2]); HandleMimicBeam(other[1]); Verify(other,1);
        HandleMimicBeam(c[1]); Verify(c,0);
        Check(mimicBeamPending.Count==0 && mimicBeamState.mimicBeamPendingBytes==0,"all detached");
        Time.unscaledTime=0.125f;
        var d=Pack(92,135,4,0,"A");
        HandleMimicBeam(d[0]);
        var reused=mimicBeamPending[MimicBeamPendingKey(7,4)].frame;
        Check(ReferenceEquals(reused,second) && !ReferenceEquals(reused,Entry(0).Frame),"only displaced frame reused");
        var conflict=(byte[])d[0].Clone(); conflict[114]^=1;
        HandleMimicBeam(conflict); Feed(d);
        Check(Entry(0).Sequence==4 && Entry(0).ReceivedAt==0f && mimicBeamPending.Count==0,"conflict watermark");
        Verify(c,0);
        var e=Pack(92,135,5,0,"A");
        HandleMimicBeam(e[1]); e[2][50]=66; HandleMimicBeam(e[2]);
        Check(Entry(0).Sequence==5 && Entry(0).ReceivedAt==0f,"header conflict"); Verify(c,0);
        var six=Pack(92,135,6,0,"A");
        HandleMimicBeam(six[1]);
        Time.unscaledTime+=0.25f;
        TickMimicBeams(0.01f);
        Check(mimicBeamPending.Count==1 && draws==0,"expiry boundary and stale replay");
        Time.unscaledTime+=0.01f; TickMimicBeams(0.01f);
        Feed(six);
        Check(mimicBeamState.mimicBeamDropped==1 && mimicBeamState.mimicBeamPendingBytes==0 && Entry(0).Sequence==6,"expired cannot revive");
        Verify(c,0);
        HandleMimicBeam(Pack(48,69,7,0,"A")[0]);
        Feed(Pack(0,0,7,0,null)); Verify(c,0);
        var next=Pack(48,69,10,0,"A");
        HandleMimicBeam(Pack(48,69,8,0,"A")[1]); HandleMimicBeam(next[0]);
        Feed(Pack(0,0,9,0,null));
        Check(!Entry(0).Frame.IsVisible && Entry(0).Frame.Vertices==null && mimicBeamPending.Count==1,"cease prunes older only");
        HandleMimicBeam(next[1]); Verify(next,0);
        HandleMimicBeam(Pack(48,69,11,0,"A")[0]); HandleMimicBeam(Pack(48,69,11,1,"A")[0]);
        DropMimicBeam(7);
        Check(mimicBeamReplay.Count==0 && mimicBeamPending.Count==0 && mimicBeamState.mimicBeamPendingBytes==0,"drop all slots");
        Feed(Pack(48,69,uint.MaxValue,0,"Wrap")); Feed(a); Verify(a,0);
        ClearMimicBeams();
        Check(mimicBeamIdle.Count==0 && mimicBeamState.mimicBeamIdleBytes==0 && mimicBeamReplay.Count==0,"session clear");
        Feed(a); Verify(a,0);
        drawing=delegate(Frame live) {
            Feed(b); Feed(c);
            Check(live.Sequence==1 && live.Vertices[0].R==1,"nested draw retained");
        };
        TickMimicBeams(0.01f);
        Check(draws==1 && mimicBeamState.mimicBeamDrawDepth==0,"draw completed"); Verify(c,0);
    }

    void CompleteAtCapacity() {
        for (uint sequence=1;sequence<=8;sequence++) HandleMimicBeam(Pack(48,69,sequence,0,"A")[0]);
        Check(mimicBeamPending.Count==8,"fragment slots full");
        var complete=Pack(4,6,10,0,"A");
        Feed(complete); Verify(complete,0);
        Check(mimicBeamPending.Count==0 && mimicBeamState.mimicBeamPendingBytes==0,"complete frame retires older fragments");
        Feed(Pack(4,6,9,0,"A")); Verify(complete,0);
        HandleMimicBeam(Pack(48,69,11,0,"A")[0]);
        Feed(Pack(4,6,11,0,"A")); Verify(complete,0);
        Check(mimicBeamState.mimicBeamRejected==2 && mimicBeamPending.Count==0,"stale and same-sequence conflict");
    }
    void Capacity() {
        var head=Pack(1024,1536,1,0,LongName)[0];
        for (int j=1;j<=9;j++) {
            ProjectileWire.WriteUInt32(head,8,(uint)j);
            HandleMimicBeam(head);
        }
        Check(mimicBeamPending.Count==8 && mimicBeamState.mimicBeamRejected==1,"per-emitter limit");
        Feed(Pack(0,0,10,0,null));
        Check(mimicBeamState.mimicBeamPendingBytes==0 && mimicBeamIdle.Count==8,"cease recycles generations");
        int bytes=39936+24+128, limit=Wire.MaxPendingBytes/bytes;
        for(int i=0;i<=limit;i++) {
            ProjectileWire.WriteUInt16(head,12,(ushort)(20+i));
            HandleMimicBeam(head);
        }
        Check(mimicBeamPending.Count==limit && mimicBeamState.mimicBeamPendingBytes==bytes*limit,"byte limit");
        Feed(Pack(0,0,11,0,null));
        Check(Entry(0).Sequence==11 && mimicBeamState.mimicBeamPendingBytes+mimicBeamState.mimicBeamIdleBytes<=Wire.MaxPendingBytes,"cease at limit");
        Time.unscaledTime=0.5f;
        TickMimicBeams(0.01f);
        Check(mimicBeamState.mimicBeamPendingBytes==0 && mimicBeamState.mimicBeamDropped==limit,"mass expiry");
        head=Pack(48,69,12,0,"Short")[0];
        for(int i=0;i<=Wire.MaxPendingFrames;i++) {
            ProjectileWire.WriteUInt16(head,12,(ushort)(20+i));
            HandleMimicBeam(head);
        }
        Check(mimicBeamPending.Count==384 && mimicBeamIdle.Count==0 && mimicBeamState.mimicBeamIdleBytes==0,"idle eviction for live slots");
        ClearMimicBeams();
        Check(mimicBeamPending.Count==0 && mimicBeamState.mimicBeamPendingBytes==0,"session reset in flight");
        var stop=Pack(0,0,1,0,null)[0];
        for(int i=1;i<=Wire.MaxTracked+1;i++) {
            ProjectileWire.WriteUInt16(stop,12,(ushort)i);
            HandleMimicBeam(stop);
        }
        Check(mimicBeamReplay.Count==512 && mimicBeamState.mimicBeamRejected==1,"replay cap");
    }

    void DropEnemyFlash(int id, AIActor actor) {}
    void DropEnemyStatusVfx(int id) {}
    void DropEnemyLaser(int id) {}
    void DropMeduziRoot(int id) {}
    void DropBossActorVisual(int id) {}
    void RestoreLichCosmic(int id) {}
    void DropDaggerReticles(int id) {}
    void DropTreadnaughtPresentation(int id) {}
    void DropBeholsterCharge(int id) {}
    void DropBossChildren(int id, bool dropFrame) {}
    void RemoveSpectreView(int id) {}
    void DropReplicaBodyParts(int id) {}
    void DropClientSpecialEnemyReplica(int id) {}
    void RemoveEnemyState(int id) { enemyStates.Remove(id); }

    void TimeoutRetirement() {
        Feed(Pack(48,69,1,0,"First"));
        Feed(Pack(48,69,1,1,"Second"));
        HandleMimicBeam(Pack(48,69,2,0,"First")[0]);
        var stop = Pack(0,0,1,0,null)[0];
        for (int id = 20; id < 20 + Wire.MaxTracked - 2; id++) {
            ProjectileWire.WriteUInt16(stop,12,(ushort)id);
            HandleMimicBeam(stop);
        }
        Check(mimicBeamReplay.Count == Wire.MaxTracked && mimicBeamPending.Count == 1,"retirement setup");
        var gone = new List<int> { 7 };
        RETIRE_LOOP
        var next = Pack(48,69,1,0,"Next");
        foreach (var packet in next) ProjectileWire.WriteUInt16(packet,12,8);
        Feed(next);
        Check(!mimicBeamReplay.CanAcceptSequence(8,1) && mimicBeamReplay.CanAcceptSequence(8,2),
            "new beam rejected after timeout: replay=" + mimicBeamReplay.Count + " pending=" + mimicBeamPending.Count);
        Check(mimicBeamReplay.Count == Wire.MaxTracked - 1 && !mimicBeamReplay.CanAcceptSequence(20,1),"other owner lost");
        Check(mimicBeamPending.Count == 0 && mimicBeamState.mimicBeamPendingBytes == 0,"old fragments retained");
    }

    static long Measure(Action<int> work) {
        for(int i=0;i<80;i++) work(i);
        long start=GC.GetAllocatedBytesForCurrentThread();
        for(int i=80;i<N+80;i++) work(i);
        long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
        Check(bytes==0,"warm GC bytes="+bytes);
        return bytes;
    }
    long WarmHost() {
        var beam=new Sample(7,44,66,"Host").beam;
        long bytes=Measure(delegate(int i) {
            Time.unscaledTime=i;
            Capture(beam); Capture(null);
            Time.unscaledTime=i+0.0625f; Capture(null);
            Time.unscaledTime=i+0.75f; Capture(null);
        });
        Check(mimicBeamState.mimicBeamTxVisible==N+80 && mimicBeamState.mimicBeamTxCease==2*(N+80) && packets==3*(N+80),"warm edges");
        return bytes;
    }
    long WarmFull() {
        var full=Pack(1024,1536,1,0,LongName);
        Check(full.Length==24,"max fragments");
        long bytes=Measure(delegate(int i) {
            uint seq=(uint)i+1;
            Time.unscaledTime=i/16f;
            mimicBeamState.mimicBeamDiagAt=Time.unscaledTime; // exclude periodic string logging
            Stamp(full,seq); Feed(full);
            TickMimicBeams(0.0625f);
            var live=Entry(0).Frame;
            Check(live.Sequence==seq && live.Vertices[0].R==(byte)seq && live.Indices.Length==1536,"published all");
        });
        Check(mimicBeamState.mimicBeamRxVisible==N+80 && mimicBeamState.mimicBeamRejected==0 && draws==N+80,"all full frames drawn");
        Verify(full,0);
        return bytes;
    }
    long WarmBatch() {
        var a=Pack(48,69,1,0,"A");
        var b=Pack(48,69,2,0,"A");
        var c=Pack(48,69,1,1,"B");
        var stop=Pack(0,0,2,1,null);
        long bytes=Measure(delegate(int i) {
            uint seq=(uint)(i*2+1);
            Stamp(a,seq); Stamp(b,seq+1); Stamp(c,seq); Stamp(stop,seq+1);
            HandleMimicBeam(a[1]); HandleMimicBeam(c[0]); HandleMimicBeam(b[0]);
            HandleMimicBeam(b[0]); HandleMimicBeam(a[0]); HandleMimicBeam(c[1]);
            Check(Entry(0).Frame.Sequence==seq && Entry(1).Frame.Sequence==seq,"interleaved publication");
            HandleMimicBeam(b[1]); HandleMimicBeam(stop[0]);
            Check(Entry(0).Frame.Sequence==seq+1 && !Entry(1).Frame.IsVisible,"batched cease");
        });
        Check(mimicBeamState.mimicBeamRxVisible==3*(N+80) && mimicBeamState.mimicBeamRxCease==N+80 && mimicBeamState.mimicBeamRejected==N+80
            && mimicBeamState.mimicBeamPendingBytes==0,"batch counts");
        return bytes;
    }
    void Diagnostics() {
        mimicBeamState.mimicBeamSent=mimicBeamState.mimicBeamTxVisible=1;
        Time.unscaledTime=11; TickMimicBeams(0);
        Check(logs==1 && lastLog.Contains("txVisible=1"),"initial status");
        Time.unscaledTime=22; TickMimicBeams(0);
        Check(logs==1 && details==2,"quiet details preserved");
        Time.unscaledTime=131; TickMimicBeams(0);
        Check(logs==2,"repeat deadline");
        mimicBeamState.mimicBeamSent++; mimicBeamState.mimicBeamTxCease++;
        Time.unscaledTime=142; TickMimicBeams(0);
        Check(logs==3 && lastLog.Contains("txCease=1"),"changed counts");
        verboseLogs=true; Time.unscaledTime=153; TickMimicBeams(0);
        verboseLogs=false; Time.unscaledTime=164; TickMimicBeams(0);
        Check(logs==5,"verbose invalidates quiet status");
        mimicBeamState.mimicBeamRejected++;
        Time.unscaledTime=175; TickMimicBeams(0);
        Time.unscaledTime=186; TickMimicBeams(0);
        Check(logs==7 && lastLog.Contains("rejected=1"),"errors not suppressed");
    }
    static void Profile(string label,int count,int rounds,bool strict,Action<int> action) {
        for(int warm=0;warm<1024;warm++) action(warm);
        var samples=new long[rounds];
        var elapsed=new long[rounds];
        Stopwatch.GetTimestamp();
        for(int trial=0;trial<rounds;trial++) {
            long start=GC.GetAllocatedBytesForCurrentThread();
            long begin=Stopwatch.GetTimestamp();
            for(int index=0;index<count;index++) action(index);
            elapsed[trial]=Stopwatch.GetTimestamp()-begin;
            samples[trial]=GC.GetAllocatedBytesForCurrentThread()-start;
        }
        Array.Sort(elapsed);
        Console.WriteLine(label+" n="+count+" bytes="+String.Join(",",samples)+" median_ns="
            +Math.Round(elapsed[rounds/2]*1e9/Stopwatch.Frequency/count,2));
        if(strict) foreach(long bytes in samples) Check(bytes==0,label);
    }
    void HotPaths(int rounds,bool candidate) {
        Profile("empty",16000,rounds,true,delegate(int index) {});
        var small=new Sample(7,4,6,"Default").f;
        var buffers=new Wire.ExactBuffers<byte>(2);
        Frame target=null;
        byte[] packet=Wire.EncodeInto(small,255,0,1,buffers);
        Check(packet.Length==196 && Wire.TryRead(packet,255,out target),"196 header");
        Profile("mimic_ba_buffered_encode_read_196",16000,rounds,true,delegate(int index) {
            small.Vertices[0].R=(byte)index;
            byte[] encoded=Wire.EncodeInto(small,255,0,1,buffers);
            int startVertex,vertices,startIndex,indices;
            Check(Wire.ReadInto(encoded,255,target,out startVertex,out vertices,out startIndex,out indices)
                && vertices==4 && indices==6 && target.Vertices[0].R==(byte)index,"encoded slice");
        });
        var brief=Pack(4,6,1,0,"Default");
        var longer=Pack(48,72,2,0,"Default");
        var mesh=new Mesh();
        var view=new MimicBeamView { gameObject=new GameObject(),mesh=mesh };
        uint sequence=0;
        foreach(bool alternate in new bool[]{false,true}) {
            int before=Envelopes;
            Profile(alternate?"reassemble_upload_4_48":"reassemble_upload_4",N,rounds,!alternate||candidate,delegate(int index) {
                bool useLong=alternate && (index&1)!=0;
                byte[][] parts=useLong?longer:brief;
                Stamp(parts,++sequence); Feed(parts);
                var live=Entry(0).Frame;
                UploadMimicBeamMesh(view,live);
                int expected=useLong?48:4;
                Check(live.Sequence==sequence && mesh.vertices.Length==expected && mesh.uv.Length==expected
                    && mesh.normals.Length==expected && mesh.colors32.Length==expected && mesh.colors32[0].r==(byte)sequence
                    && mesh.triangles.Length==(useLong?72:6) && mesh.triangles[mesh.triangles.Length-1]==(useLong?2:1)
                    && mesh.vertices[expected-1].x==live.Vertices[expected-1].X,"exact upload without stale tail");
            });
            int fragments=(1024+N*rounds)*(alternate?3:2)/2;
            Console.WriteLine("envelope reads="+(Envelopes-before)+" fragments="+fragments);
            if(candidate) Check(Envelopes-before==fragments,"one envelope per fragment");
        }
        Check(mimicBeamState.mimicBeamRejected==0 && mimicBeamState.mimicBeamPendingBytes==0,"all frames accepted");
        ClearMimicBeams();
        mimicBeamState.mimicBeamSent=mimicBeamState.mimicBeamTxVisible=1;
        Time.unscaledTime=11; TickMimicBeams(0);
        Time.unscaledTime=22;
        Profile("quiet_status",N,rounds,candidate,delegate(int index) {
            mimicBeamState.mimicBeamDiagAt=0;
            TickMimicBeams(0);
        });
        Check(logs==1 && details==1025+rounds*N,"quiet sample count");
    }
    public static string Run(int rounds,bool candidate) {
        Check(WireProtocol.Revision==255,"protocol");
        new Probe(false).Host();
        new Probe(true).Headers();
        new Probe(true).Generations();
        new Probe(true).CompleteAtCapacity();
        new Probe(true).Capacity();
        new Probe(true).TimeoutRetirement();
        new Probe(true).Diagnostics();
        new Probe(true).HotPaths(rounds,candidate);
        long host=new Probe(false).WarmHost();
        long full=new Probe(true).WarmFull();
        long batch=new Probe(true).WarmBatch();
        return "R19A PASS checks="+checks+" failures=0 wire=255 compat="+WireProtocol.CompatibilityRevision+" iterations="+N
            +" hostEdgeRetry="+host+" B max1024v1536i="+full+" B fragments="+(N*24)
            +" interleaved="+batch+" B runtime="+Environment.Version+" nativeUnityExecution=false";
    }
MEMBERS
'@
$fixture = $fixture.Replace('CONSTANTS',$constants).Replace('INPUTS',$inputs).Replace('MEMBERS',$members)
$fixture = $fixture.Replace('RETIRE_LOOP',$retire[0].ToString())
$fixture = $fixture.Replace('SHOULD_LOG',(Between $logging 'internal static bool ShouldLog(' 'internal void WriteFileLog('))
$source = "namespace R19A { $projectile } namespace R19A { $wire } " + $fixture
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$tmp = Join-Path ([IO.Path]::GetTempPath()) ('.r19a-test-' + [guid]::NewGuid().ToString('N'))
$cs = Join-Path $tmp 'Probe.cs'
$dll = Join-Path $tmp 'Probe.dll'
$oldTemp,$oldTmp = $env:TEMP,$env:TMP
[void](New-Item -ItemType Directory -Path $tmp)
try {
    $env:TEMP = $env:TMP = $tmp
    [IO.File]::WriteAllText($cs,$source,[Text.UTF8Encoding]::new($false))
    & $csc /nologo /noconfig /codepage:65001 /langversion:5 /optimize+ /target:library /nowarn:0649,0414,0169 /r:System.dll /r:System.Core.dll "/out:$dll" $cs
    if ($LASTEXITCODE) { throw "C# 5 compiler exit $LASTEXITCODE" }
    $assembly = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($dll))
    $assembly.GetType('R19A.EtgMultiplayer.Probe').GetMethod('Run').Invoke($null,@($Rounds,(!$Baseline)))
} finally {
    $env:TEMP,$env:TMP = $oldTemp,$oldTmp
    foreach ($p in $root,$tmp,$cs,$dll) {
        if ((Test-Path -LiteralPath $p) -and ((Get-Item -LiteralPath $p -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "unexpected reparse point: $p"
        }
    }
    [IO.File]::Delete($cs)
    [IO.File]::Delete($dll)
    [IO.Directory]::Delete($tmp,$false)
}
