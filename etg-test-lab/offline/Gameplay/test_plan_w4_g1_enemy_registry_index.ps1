$ErrorActionPreference = "Stop"

function Resolve-EtgmSrc([string]$fileName) {
    $files = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../../src') -Recurse -File -Force -Filter $fileName)
    if ($files.Count -ne 1) { throw "Expected one $fileName in src, found $($files.Count)" }
    $files[0].FullName
}

$m = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerModEnemyLifecycle.cs')
$w = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerWorld.cs')
$t = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerEnemyTransmogrify.cs')
$q = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerWorkScheduler.cs')
$recovery = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerEnemyReplicaRecoveryCore.cs')
function Slice($source, $start, $stop) {
    $i = $source.IndexOf($start)
    if ($i -lt 0) { throw "Missing $start" }
    $j = $source.IndexOf($stop, $i)
    if ($j -lt 0) { throw "Missing $stop" }
    $source.Substring($i,$j-$i)
}
if (($m+$t) -match 'enemyStates\[\w+\]\s*=|enemyStates\.(Remove|Clear)\(|existing\.actor\s*=[^=]' -or
    !$t.Contains('RebindEnemyActor(existing, swappedActor)') -or !$m.Contains('!EnsureEnemySpawnQueued(s.id)') -or
    !$m.Contains('enemyDefinitionsById[id] = data;') -or !$m.Contains('enemyDefinitionsById.Clear();') -or
    !$w.Contains('enemyDefinitionsById.Remove(id);')) { throw "Registry wiring failed" }
# Exercise the production queue, index, eviction, recovery and readiness code with Unity-free stubs.
$queue = Slice $q 'internal sealed class PendingCreationQueue' '// R6'
$index = Slice $w 'private sealed class EnemyActorIdentity' 'private void BuryEnemyId'
$index += (Slice $w 'private void ReturnReplicaTargetList' 'private static bool BoomerangTargetAlive')
# Floor is not read by this managed actor-index projection.
$index = [regex]::Replace($index,'(?m)^\s*private int replicaTargetFloor;\r?\n','')
$trim = Slice $w 'private void TrimPendingEnemySpawns' 'private void MaintainEnemyCaches'
$ttl = Slice ($w.Substring($w.IndexOf("private void MaintainEnemyCaches"))) 'foreach (KeyValuePair<int, float> pair in pendingEnemySpawnAt)' '// Tombstones survive'
$enqueue = Slice $m 'private void QueueEnemyDefinition' 'private void RegisterRoomEnemyArrival'
$peek = Slice $m 'private bool TryPeekReadyEnemySpawn' 'private bool MaterializeEnemySpawn'
$constants = [regex]::Matches($w,'private const (int MaxPendingEnemySpawns|float PendingEnemyPoseSeconds) = [^;]+;').Value -join "`n"
Add-Type -CompilerOptions '/langversion:5' -TypeDefinition @"
using System;
using System.Collections.Generic;
$queue
$recovery
public class RegistryProbe {
    readonly EtgMultiplayer.EnemyReplicaRecoveryCore enemyReplicaRecovery = new EtgMultiplayer.EnemyReplicaRecoveryCore();
    class AIActor {}
    class EnemyState { public AIActor actor; public ushort wireId; }
    Dictionary<int,EnemyState> enemyStates = new Dictionary<int,EnemyState>();
    PendingCreationQueue<int,byte[]> pendingEnemySpawns = new PendingCreationQueue<int,byte[]>();
    Dictionary<int,float> pendingEnemySpawnAt = new Dictionary<int,float>();
    HashSet<int> pendingToadieEvents = new HashSet<int>();
    static class Time { public static float unscaledTime; }
    int enemySpawnEvictions;
    void RegisterRoomEnemyArrival(int id,byte[] data,int offset){}
    void NoteClientRoomClearTerminal(int id,bool silent){}
    bool IsEnemyTombstoned(int id){return false;}
    string EnemyGuidFromSpawnPacket(byte[] data){return data[0].ToString();}
    AIActor ResolveEnemyResourcePrefab(string guid){return guid=="0" ? null : new AIActor();}
    $constants
    $index
    $trim
    $enqueue
    $peek
    void Expire(float now) {
        List<int> scratchEnemyIds = new List<int>();
        $ttl
    }
    static void Check(bool ok,string label){if(!ok)throw new Exception(label);}
    public string Run(){
        AIActor[] actors = new AIActor[500];
        EnemyState st;
        int comparisons=0,lookups=0;
        for(int i=0;i<500;i++){
            actors[i]=new AIActor();
            BindEnemyState(i,new EnemyState{actor=actors[i]});
        }
        for(int i=0;i<10000;i++){
            AIActor a=actors[i%500];
            foreach(EnemyState e in enemyStates.Values){ comparisons++; if(e.actor==a)break; }
            lookups++;
            Check(TryGetEnemyStateByActor(a,out st) && st.wireId==i%500,"lookup");
        }
        AIActor fresh=new AIActor();
        RebindEnemyActor(enemyStates[7],fresh);
        Check(!TryGetEnemyStateByActor(actors[7],out st) && TryGetEnemyStateByActor(fresh,out st) && st.wireId==7,"swap");
        BindEnemyState(7,new EnemyState{actor=actors[7]});
        Check(!TryGetEnemyStateByActor(fresh,out st),"replacement");
        Check(RemoveEnemyState(7) && !TryGetEnemyStateByActor(actors[7],out st),"remove");
        replicaTargetDungeon=new object();replicaTargetFrame=23;
        ClearEnemyStates();
        Check(replicaTargetDungeon==null && replicaTargetFrame==-1,"clear invalidates target cache");
        Check(enemyStates.Count==0 && enemyStatesByActor.Count==0,"clear");
        for(int i=0;i<=512;i++){
            Time.unscaledTime=i/1000f;
            byte[] data=new byte[10]; data[0]=1;
            enemyDefinitionsById[i]=data;
            QueueEnemyDefinition(i,data);
        }
        Check(pendingEnemySpawns.Count==512 && !pendingEnemySpawns.ContainsKey(0) && EnsureEnemySpawnQueued(0),"cap");
        Expire(16f);
        Check(pendingEnemySpawns.Count==0 && enemyDefinitionsById.Count==513 && enemySpawnEvictions==514,"ttl");
        Time.unscaledTime=17;
        enemyDefinitionsById[0][0]=0;
        Check(EnsureEnemySpawnQueued(0) && EnsureEnemySpawnQueued(1) && !EnsureEnemySpawnQueued(999),"pose");
        KeyValuePair<int,byte[]> head; AIActor prefab;
        Check(TryPeekReadyEnemySpawn(out head,out prefab) && head.Key==1 && pendingEnemySpawnAt[0]==17,"blocked head");
        pendingEnemySpawns.Remove(1);
        Check(!TryPeekReadyEnemySpawn(out head,out prefab) && pendingEnemySpawns.Count==1,"blocked pass");
        return "PASS comparisons="+comparisons+" indexLookups="+lookups+" staleHits=0 definitions=513 cap=512 expiredAt=16s poseRecovery=2 readyBehindBlocked=1";
    }
}
"@
[RegistryProbe]::new().Run()
