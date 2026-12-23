#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$repo = (Join-Path $PSScriptRoot '../../..')
$src = [IO.File]::ReadAllText((Join-Path $repo 'src/Gameplay/Combat/EtgMultiplayerPlayerProjectileTargets.cs'))
$entry = [IO.File]::ReadAllText((Join-Path $repo 'src/Runtime/EtgMultiplayerMasteryHiddenFloor.cs'))
$hooks = [IO.File]::ReadAllText((Join-Path $repo 'src/Gameplay/Combat/EtgMultiplayerMasteryTargetingAndCompanionHooks.cs'))
if ([regex]::Matches($entry, '(?m)^            InstallMasteryTargetingAndCompanionHooks\(harmony, hooks\);').Count -ne 1) {
    throw 'Missing or duplicate targeting installer call'
}
$binding = '(?m)^            MethodInfo boomerangGather = AccessTools\.Method\(\s*' +
    'typeof\(BoomerangProjectile\), "GatherTargetEnemies", Type\.EmptyTypes\);\s*' +
    'if \(boomerangGather != null\)\s*\{\s*harmony\.Patch\(boomerangGather,\s*' +
    'prefix: new HarmonyMethod\(hooks, "BeginPlayerTargetCall"\),\s*' +
    'transpiler: new HarmonyMethod\(hooks, "PlayerProjectileTargetsTranspiler"\),\s*' +
    'finalizer: new HarmonyMethod\(hooks, "EndPlayerTargetCall"\)\);'
if ([regex]::Matches($hooks, $binding).Count -ne 1) {
    throw 'Expected one GatherTargetEnemies binding with scoped prefix, transpiler and finalizer'
}
if (!$src.Contains('typeof(BoomerangProjectile)') -or !$src.Contains('"BoomerangRoomTargets"')) {
    throw 'Boomerang query is not routed to its scoped filter'
}
$replicaWorld = [IO.File]::ReadAllText((Join-Path $repo 'src/World/EtgMultiplayerWorld.cs'))
$selected = foreach ($name in 'BeginPlayerTargetCall','EndPlayerTargetCall','PlayerTargetResult',
                              'BoomerangRoomTargets','BoomerangTargetAlive','CanBoomerangTargetReplica') {
    $owner = if ($name -in 'BoomerangTargetAlive','CanBoomerangTargetReplica') { $replicaWorld } else { $src }
    $head = [regex]::Match($owner, "(?m)^ {8}(?:public|private) [^\r\n]*\b$name\(")
    if (!$head.Success) { throw "Missing production member $name" }
    $tail = $owner.Substring($head.Index)
    $firstLine = ($tail -split '\r?\n', 2)[0]
    if ($firstLine.Contains('{') -and $firstLine.Contains('}')) { $firstLine; continue }
    $end = [regex]::Match($tail, '(?m)^ {8}\}[ \t]*\r?$')
    if (!$end.Success) { throw "Unclosed production member $name" }
    $tail.Substring(0, $end.Index + $end.Length)
}
$prefix = @'
using System;
using System.Collections.Generic;
namespace GlaiveRegression {
public sealed class RoomHandler {
    public enum ActiveEnemyType { All, RoomClear }
    public readonly List<AIActor> native = new List<AIActor>();
    public List<AIActor> GetActiveEnemies(ActiveEnemyType t) { return native; }
}
public sealed class BodyObject { public bool activeInHierarchy = true; }
public sealed class HealthHaver { public bool IsDead; }
public sealed class SpeculativeRigidbody { public bool enabled = true, CollideWithOthers = true; }
public sealed class AIActor {
    public readonly BodyObject gameObject = new BodyObject();
    public HealthHaver healthHaver = new HealthHaver();
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public bool IsGone;
}
public sealed class PlayerController { }
public sealed class Projectile { public PlayerController Owner; }
public sealed class GameManager {
    public static readonly GameManager Instance = new GameManager();
    public static bool HasInstance { get { return true; } }
    public readonly PlayerController PrimaryPlayer = new PlayerController();
}
public sealed class EtgMultiplayerPlugin {
    private sealed class EnemyState {
        public int floor = 4;
        public AIActor actor;
        public bool hasSampleSeq = true, hittable = true, clientTerminal, deathObserved, inactive, gone;
        public bool visible, engaged;
    }
    private static EtgMultiplayerPlugin Instance;
    private static int playerTargetCallDepth;
    private readonly List<List<AIActor>> playerTargetResults = new List<List<AIActor>>();
    private readonly List<AIActor> boomerangTargets = new List<AIActor>();
    private readonly List<AIActor> replicaBucket = new List<AIActor>();
    private readonly Dictionary<AIActor, EnemyState> index = new Dictionary<AIActor, EnemyState>();
    private bool sessionStarted, IsClient, hosting;
    private int myFloor = 4;
    private bool TryGetEnemyStateByActor(AIActor a, out EnemyState state) { return index.TryGetValue(a, out state); }
    private List<AIActor> PlayerReplicaRoomTargets(RoomHandler room, List<AIActor> targets) {
        targets.Clear(); targets.AddRange(replicaBucket); return targets;
    }
'@
$suffix = @'
    private static int checks;
    private static void Check(bool ok, string what) { checks++; if (!ok) throw new Exception(what); }
    private EnemyState AddReplica(AIActor actor) {
        var state = new EnemyState { actor = actor, visible = false, engaged = false };
        replicaBucket.Add(actor); index.Add(actor, state); return state;
    }
    public static int Run() {
        var plugin = new EtgMultiplayerPlugin();
        Instance = plugin;
        var room = new RoomHandler();
        var shot = new Projectile { Owner = GameManager.Instance.PrimaryPlayer };
        var all = RoomHandler.ActiveEnemyType.All;
        var ready = new AIActor();
        var dormant = new AIActor(); dormant.gameObject.activeInHierarchy = false;
        var gone = new AIActor { IsGone = true };
        var dead = new AIActor(); dead.healthHaver.IsDead = true;
        var noBody = new AIActor { specRigidbody = null };
        var disabled = new AIActor(); disabled.specRigidbody.enabled = false;
        var noCollision = new AIActor(); noCollision.specRigidbody.CollideWithOthers = false;
        var second = new AIActor();
        room.native.AddRange(new[] {ready, null, dormant, gone, dead, noBody, disabled, noCollision, second});
        Check(object.ReferenceEquals(BoomerangRoomTargets(room, all, shot), room.native), "solo unchanged");
        plugin.sessionStarted = plugin.hosting = true;
        BeginPlayerTargetCall();
        List<AIActor> host = BoomerangRoomTargets(room, all, shot);
        Check(host.Count == 2 && host[0] == ready && host[1] == second, "host eligibility and order");
        Check(room.native.Count == 9 && room.native[2] == dormant, "native list untouched");
        EndPlayerTargetCall();
        Check(host.Count == 0, "scope releases scratch");
        Check(object.ReferenceEquals(BoomerangRoomTargets(room, RoomHandler.ActiveEnemyType.RoomClear, shot), room.native),
            "unrelated room-clear path unchanged");
        plugin.IsClient = true; plugin.hosting = false;
        var proxy = new AIActor { specRigidbody = null }; // authority's hittable proxy; no native body/render gate
        plugin.AddReplica(ready);
        plugin.AddReplica(proxy);
        plugin.AddReplica(dormant);
        plugin.AddReplica(gone);
        plugin.AddReplica(dead);
        plugin.AddReplica(new AIActor()).hasSampleSeq = false;
        plugin.AddReplica(new AIActor()).hittable = false;
        plugin.AddReplica(new AIActor()).clientTerminal = true;
        plugin.AddReplica(new AIActor()).deathObserved = true;
        plugin.AddReplica(new AIActor()).inactive = true;
        plugin.AddReplica(new AIActor()).gone = true;
        plugin.AddReplica(new AIActor()).floor = 5;
        plugin.replicaBucket.Add(new AIActor()); // stale same-frame cache entry with no state
        plugin.replicaBucket.Add(null);
        BeginPlayerTargetCall();
        List<AIActor> client = BoomerangRoomTargets(room, all, shot);
        Check(client.Count == 2 && client[0] == ready && client[1] == proxy, "client eligibility and proxy");
        Check(plugin.replicaBucket.Count == 14, "shared replica bucket untouched");
        var delayed = plugin.index[plugin.replicaBucket[5]];
        delayed.hasSampleSeq = true;
        BeginPlayerTargetCall();
        List<AIActor> resumed = BoomerangRoomTargets(room, all, shot);
        Check(resumed.Count == 3 && resumed[2] == delayed.actor, "next throw admits landed reinforcement");
        Check(client.Count == 2 && !object.ReferenceEquals(resumed, client), "nested query does not alter outer list");
        EndPlayerTargetCall();
        Check(resumed.Count == 0 && client.Count == 2, "nested release keeps outer list");
        EndPlayerTargetCall();
        Check(object.ReferenceEquals(BoomerangRoomTargets(room, all, new Projectile()), room.native),
            "nonlocal client projectile uses native path");
        return checks;
    }
}}
'@
Add-Type -TypeDefinition ($prefix + [Environment]::NewLine + ($selected -join [Environment]::NewLine) +
    [Environment]::NewLine + $suffix) -CompilerOptions '/langversion:5'
"GLAIVE_REINFORCEMENT C#5 checks=$([GlaiveRegression.EtgMultiplayerPlugin]::Run()) failures=0"
