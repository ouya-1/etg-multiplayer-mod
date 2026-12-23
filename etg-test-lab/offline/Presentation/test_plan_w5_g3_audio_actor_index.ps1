# Offline: compile the production roster + audio owner methods against tiny Unity doubles.
$ErrorActionPreference = 'Stop'

function Resolve-EtgmSrc([string]$fileName) {
    $files = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../../src') -Recurse -File -Force -Filter $fileName)
    if ($files.Count -ne 1) { throw "Expected one $fileName in src, found $($files.Count)" }
    $files[0].FullName
}

$a = Get-Content -Raw -Encoding utf8 -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerAuthoredAudioCapture.cs')
$w = Get-Content -Raw -Encoding utf8 -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerWorld.cs')
$recovery = Get-Content -Raw -Encoding utf8 -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerEnemyReplicaRecoveryCore.cs')
function Slice($src,$start,$stop) {
    $i = $src.IndexOf($start)
    $j = $src.IndexOf($stop,$i)
    if ($i -lt 0 -or $j -le $i) { throw "Missing section: $start" }
    $src.Substring($i,$j-$i)
}
$owner = Slice $a 'private struct AuthoredAudioEnemyOwner' 'private struct AuthoredAudioGunSource'
$methods = Slice $a 'private AuthoredAudioEnemyOwner CaptureAuthoredAudioEnemyOwner' 'private void ObserveAuthoredAudio'
$methods = $methods.Replace('EnemyState candidate = pair.Value;', 'scans++; EnemyState candidate = pair.Value;')
. (Join-Path $PSScriptRoot '../World/test_v8_c1_environment_attribution.ps1')
$index = (Get-C1Members $w @('EnemyActorIdentity','enemyStatesByActor','UnindexEnemyActor',
    'BindEnemyState','RebindEnemyActor','RemoveEnemyState','TryGetEnemyStateByActor','replicaTargetFrame','InvalidateReplicaTargetFrame')) -join "`n"
$index = $index.Replace('return enemyStatesByActor.TryGetValue(actor, out state);','lookups++; return enemyStatesByActor.TryGetValue(actor, out state);')
Add-Type -TypeDefinition @"
using System;
using System.Collections.Generic;
namespace UnityEngine { public class Object {} }
$recovery
public class AudioParity {
    readonly EtgMultiplayer.EnemyReplicaRecoveryCore enemyReplicaRecovery = new EtgMultiplayer.EnemyReplicaRecoveryCore();
    class Transform {}
    class Health { public bool IsDead; }
    class AIActor : UnityEngine.Object {
        public object CompanionOwner = null;
        public Health healthHaver = new Health();
    }
    class Child : UnityEngine.Object { public AIActor actor; public Transform parent = new Transform(); }
    class EnemyState {
        public AIActor actor;
        public int floor = 1;
        public ushort wireId;
        public string guid = "enemy";
        public object authoredAudioLease = new object();
    }
    int hostFloorCounter = 1, scans, lookups, comparisons;
    Dictionary<int,EnemyState> enemyStates = new Dictionary<int,EnemyState>();
    AIActor AuthoredAudioSourceActor(UnityEngine.Object src,int site,out Transform parent,out string slot) {
        Child c = src as Child;
        parent = c == null ? null : c.parent;
        slot = c == null ? null : "child";
        return c == null ? src as AIActor : c.actor;
    }
    $owner
    $index
    $methods
    static void Check(bool ok,string label) { if (!ok) throw new Exception(label); }
    AuthoredAudioEnemyOwner Compare(AIActor actor) {
        EnemyState expected = null;
        int id = 0;
        if (actor != null && actor.CompanionOwner == null) {
            foreach (KeyValuePair<int,EnemyState> p in enemyStates) {
                comparisons++;
                if (!object.ReferenceEquals(p.Value.actor, actor) || p.Value.floor != hostFloorCounter) continue;
                if (expected != null || p.Key < 0 || p.Key > ushort.MaxValue || string.IsNullOrEmpty(p.Value.guid)) {
                    expected = null; id = 0; break;
                }
                expected = p.Value; id = p.Key;
            }
        }
        AuthoredAudioEnemyOwner o = CaptureAuthoredAudioEnemyOwner(actor,3);
        Check(o.state == expected && o.id == id, "linear parity");
        if (expected != null) Check(o.actor == actor && o.lease == expected.authoredAudioLease &&
            o.floor == expected.floor && o.guid == expected.guid && o.rosterCount == enemyStates.Count, "owner fields");
        return o;
    }
    public static string Run() { return new AudioParity().Test(); }
    string Test() {
        for (int i=0;i<80;i++) BindEnemyState(i,new EnemyState {actor=new AIActor()});
        for (int i=0;i<10000;i++) Compare(enemyStates[i%80].actor);
        Check(comparisons == 800000 && lookups == 10000 && scans == 0,"capture cost");
        string result = "80 x 10000 captures: "+comparisons+" linear comparisons -> "+lookups+
            " actor lookups + one ID validation each, "+scans+" fallback comparisons";
        EnemyState s = enemyStates[4];
        AIActor a = s.actor;
        Compare(null); Compare(new AIActor());
        Check(CaptureAuthoredAudioEnemyOwner(new UnityEngine.Object(),1).state == null,"non actor");
        Child child = new Child {actor=a};
        AuthoredAudioEnemyOwner o = CaptureAuthoredAudioEnemyOwner(child,1);
        Check(o.state == s && AuthoredAudioEnemyOwnerCurrent(o,child,1),"child");
        child.parent = new Transform();
        Check(!AuthoredAudioEnemyOwnerCurrent(o,child,1),"reparent");
        o = Compare(a);
        RenewAuthoredAudioEnemyLease(a);
        Check(!AuthoredAudioEnemyOwnerCurrent(o,a,3),"lease");
        o = Compare(a);
        replicaTargetFrame=23; RebindEnemyActor(s,new AIActor()); if(replicaTargetFrame!=-1)throw new Exception("rebind did not invalidate target frame"); s.guid = "swap";
        Check(!AuthoredAudioEnemyOwnerCurrent(o,a,3),"transmogrify");
        Compare(a); a = s.actor; o = Compare(a);
        EnemyState dup = new EnemyState {actor=a};
        BindEnemyState(5,dup);
        Compare(a);
        Check(AuthoredAudioEnemyOwnerConflictedDuringPost(o),"same-size duplicate");
        object old = dup.authoredAudioLease;
        RenewAuthoredAudioEnemyLease(a);
        Check(old != dup.authoredAudioLease && o.lease != s.authoredAudioLease,"renew both");
        dup.floor = 2; Compare(a);
        RemoveEnemyState(5); Compare(a);
        BindEnemyState(4,s);
        a.healthHaver.IsDead = true; o = Compare(a);
        RemoveEnemyState(4);
        Check(AuthoredAudioEnemyOwnerCurrent(o,a,3) && !AuthoredAudioEnemyOwnerConflictedDuringPost(o),"death");
        Compare(a);
        BindEnemyState(9,new EnemyState {actor=a});
        Check(AuthoredAudioEnemyOwnerConflictedDuringPost(o),"death reassignment");
        return "PASS parity, duplicate, lease, child, swap, death, missing/null. "+result;
    }
}
"@
[AudioParity]::Run()
