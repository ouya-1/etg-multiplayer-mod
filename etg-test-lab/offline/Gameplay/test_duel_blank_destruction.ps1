#requires -Version 7.0
param([string]$SourceRoot = (Join-Path $PSScriptRoot '../../..'))
$ErrorActionPreference = 'Stop'
. (Join-Path $SourceRoot 'tools/test_input_index.ps1')
$files = 'Gameplay/ItemsAndOther/Coop/EtgMultiplayerCoopPastDuel.cs',
    'Gameplay/Combat/EtgMultiplayerProjectileNativeCapture.cs', 'Gameplay/Combat/EtgMultiplayerPlayerShots.cs',
    'Presentation/EtgMultiplayerPlayerMeshes.cs'
$index = New-TestInputIndex -SourceFiles @($files | ForEach-Object { Join-Path $SourceRoot "src/$_" })
$names = 'ClearCoopPastDuelProjectilesInBlank','PlayerShotKey','WatchProjectile',
    'NetworkProjectileDestroyedHandler','ForgetDestroyedPlayerShot'
$methods = foreach ($tree in $index.Compilation.SyntaxTrees) {
    $tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
        $_.Parent.Identifier.ValueText -eq 'EtgMultiplayerPlugin' -and $_.Identifier.ValueText -in $names
    } | ForEach-Object ToString
}
$fixture = @'
using System;
using System.Collections.Generic;
namespace UnityEngine { static class Object { public static void Destroy(Body body) { body.activeInHierarchy = false; } } }
struct Vector2 {
    public float horizontal;
    public float sqrMagnitude { get { return horizontal * horizontal; } }
    public Vector2 XY() { return this; }
    public static Vector2 operator -(Vector2 left, Vector2 right) {
        return new Vector2 { horizontal = left.horizontal - right.horizontal };
    }
}
class Body {
    public bool activeInHierarchy = true;
    public Vector2 position;
    public Vector2 WorldCenter { get { return position; } }
    public Body gameObject { get { return this; } }
}
class Projectile {
    public Body gameObject = new Body(), sprite = new Body(), transform = new Body();
    public bool ImmuneToBlanks;
    public event Action<Projectile> OnDestruction;
    public int deaths;
    public void DieInAir(bool suppress, bool actors, bool children, bool early) {
        if (!suppress || actors || children || !early || ++deaths != 1) throw new Exception("unexpected death");
        gameObject.activeInHierarchy = false;
        if (OnDestruction != null) OnDestruction(this);
    }
}
class Duel {
    class Frame { public uint id; public Projectile projectile; }
    class PlayerShot { public Frame frame; public int productionLease = 1; public Body visual; }
    class DuelTrackedProjectile { public uint ShotId; }
    class PlayerTrailSource {
        public enum Phase { DetachedVerifiedAwaitingGeometry }
        public Phase phase; public Projectile projectile; public uint shotId; public int lease = 1; public bool originalEnded;
    }
    readonly Dictionary<int,PlayerTrailSource> localPlayerTrails = new Dictionary<int,PlayerTrailSource>();
    readonly Dictionary<Projectile,PlayerShot> localPlayerShots = new Dictionary<Projectile,PlayerShot>();
    readonly Dictionary<Projectile,DuelTrackedProjectile> duelLocalProjectiles = new Dictionary<Projectile,DuelTrackedProjectile>();
    readonly Dictionary<ulong,PlayerShot> teammateShots = new Dictionary<ulong,PlayerShot>();
    readonly HashSet<ulong> duelBlankTerminatedShots = new HashSet<ulong>(), duelRemoteShotStates = new HashSet<ulong>();
    readonly HashSet<Projectile> watchedProjectiles = new HashSet<Projectile>();
    Action<Projectile> cachedOnNetworkProjectileDestroyed;
    Duel projectilesState { get { return this; } }
    Duel duelState { get { return this; } }
    int local;
    int CoopPastLocalSlot() { return local; }
    void OnNetworkProjectileDestroyed(Projectile projectile) {
        if (watchedProjectiles.Remove(projectile)) ForgetDestroyedPlayerShot(projectile);
    }
    void ForgetLocalPlayerShot(Projectile projectile) { localPlayerShots.Remove(projectile); }
    __METHODS__
    Projectile Shot(uint id, float distance) {
        var projectile = new Projectile();
        projectile.sprite.position.horizontal = distance;
        localPlayerShots.Add(projectile, new PlayerShot { frame = new Frame { id = id, projectile = projectile } });
        WatchProjectile(projectile);
        return projectile;
    }
    void Run(int own) {
        local = own;
        int opponent = 1-own;
        var first = Shot(1, 1);
        var edge = Shot(2, 2);
        var immune = Shot(3, 1); immune.ImmuneToBlanks = true;
        var far = Shot(4, 2.1f);
        var inactive = Shot(5, 0); inactive.gameObject.activeInHierarchy = false;
        var shadow = new Projectile { sprite = null };
        var stale = new Projectile(); stale.gameObject.activeInHierarchy = false;
        duelLocalProjectiles.Add(shadow, new DuelTrackedProjectile {ShotId = 6});
        duelLocalProjectiles.Add(stale, new DuelTrackedProjectile {ShotId = 7});
        shadow.OnDestruction += delegate(Projectile shot) { duelLocalProjectiles.Remove(shot); };
        localPlayerTrails[1] = new PlayerTrailSource { phase = PlayerTrailSource.Phase.DetachedVerifiedAwaitingGeometry, projectile = first, shotId = 1 };
        ClearCoopPastDuelProjectilesInBlank(own, new Vector2(), 2);
        if (localPlayerShots.Count != 5 || first.deaths + edge.deaths + shadow.deaths != 0) throw new Exception("own blank");
        ulong other = PlayerShotKey(2, 1), exempt = PlayerShotKey(opponent, 1);
        teammateShots[other] = new PlayerShot {visual = new Body()}; duelRemoteShotStates.Add(other);
        teammateShots[exempt] = new PlayerShot {visual = new Body()};
        ClearCoopPastDuelProjectilesInBlank(opponent, new Vector2(), 2);
        ClearCoopPastDuelProjectilesInBlank(opponent, new Vector2(), 2);
        if (first.deaths != 1 || edge.deaths != 1 || shadow.deaths != 1 || !localPlayerTrails[1].originalEnded
            || localPlayerShots.Count != 3 || watchedProjectiles.Count != 3 || duelLocalProjectiles.Count != 0
            || immune.deaths + far.deaths + inactive.deaths + stale.deaths != 0) throw new Exception("local destruction");
        if (teammateShots.ContainsKey(other) || !teammateShots.ContainsKey(exempt) || duelRemoteShotStates.Count != 0
            || !duelBlankTerminatedShots.SetEquals(new[]{PlayerShotKey(own,1),PlayerShotKey(own,2),PlayerShotKey(own,6),other}))
            throw new Exception("owner/termination");
    }
    public static int Main() {
        try { new Duel().Run(0); new Duel().Run(1); }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
        Console.WriteLine("PASS Framework: host/client, own/remote blank, synchronous removal, shadow, radius, immunity, latch");
        return 0;
    }
}
'@
$folder = [IO.Directory]::CreateTempSubdirectory('etgm-duel-').FullName
$source = Join-Path $folder 'Duel.cs'
$binary = Join-Path $folder 'Duel.exe'
try {
    [IO.File]::WriteAllText($source, $fixture.Replace('__METHODS__', ($methods -join "`n")))
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:exe /codepage:65001 "/out:$binary" $source
    if ($LASTEXITCODE) { throw 'Framework compile failed' }
    & $binary
    if ($LASTEXITCODE) { throw 'Duel blank regression' }
} finally {
    [IO.File]::Delete($binary)
    [IO.File]::Delete($source)
    [IO.Directory]::Delete($folder, $false)
}
