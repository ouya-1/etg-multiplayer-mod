#requires -Version 7.0
param([string]$SourceRoot = (Join-Path $PSScriptRoot '../../..'))
$ErrorActionPreference = 'Stop'
. (Join-Path $SourceRoot 'tools/test_input_index.ps1')
$index = New-TestInputIndex -SourceFiles (Join-Path $SourceRoot 'src/Presentation/EtgMultiplayerShadowPlayer.cs')
$names = 'IsShadowPlayer','ShadowFilterAllPlayers','ShadowPlayerOnDestroyPrefix','ReleaseShadowPlayer',
    'DestroyShadowRoot','DestroyShadowPeer','ClearShadowPlayers'
$members = $index.Compilation.SyntaxTrees[0].GetRoot().DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -in $names
} | ForEach-Object ToString
$code = @"
using System;
using System.Collections.Generic;
namespace UnityEngine {
    static class Object { public static void Destroy(GameObject root) { root.queued = true; } }
}
public class GameObject {
    public object transform = new object();
    public bool activeInHierarchy = true, queued;
}
public class GameActor { public GameObject gameObject = new GameObject(); }
public class PlayerController : GameActor {
    public bool IsPrimaryPlayer;
    public PlayerController specRigidbody;
    public Action OnPostRigidbodyMovement;
}
static class PassiveItem { public static HashSet<PlayerController> ActiveFlagItems = new HashSet<PlayerController>(); }
public class ShadowRetirementProbe {
    class Gun : GameActor { public void CeaseAttack(bool force, object owner) {} }
    class ShadowPeerRig { public Gun activeGun, secondaryGun; public PlayerController pc; public GameObject root; }
    class HiddenShadowPrimaryBeam { public HiddenShadowPrimaryBeam renderer, impact; public bool enabled; }
    class BeamController {}
    class Projectile : GameActor {}
    struct ShadowShotHand {}
    class Weapons { public ShadowShotHand primaryShot, secondaryShot; }
    Weapons weaponsState = new Weapons();
    static HashSet<PlayerController> shadowPlayerSet = new HashSet<PlayerController>();
    static HashSet<object> shadowRootTransforms = new HashSet<object>();
    Dictionary<int, ShadowPeerRig> shadowPeers = new Dictionary<int, ShadowPeerRig>();
    Dictionary<int, HiddenShadowPrimaryBeam> hiddenShadowPrimaryBeams = new Dictionary<int, HiddenShadowPrimaryBeam>();
    int[] primaryInbox = new int[4];
    bool sessionStarted;
    int shadowActionDepth, shadowEffectDepth;
    List<int> shadowDriveErrorGunIds = new List<int>(), localTrickGunAlternate = new List<int>(), transformedGunTargetIds = new List<int>(),
        shadowSplitLeases = new List<int>(), shadowBeamSourceGunIds = new List<int>(), shadowEntityTransforms = new List<int>(),
        shadowEffectFrames = new List<int>(), shadowDestroyBeamVisited = new List<int>();
    List<Projectile> shadowProjectiles = new List<Projectile>();
    List<BeamController> shadowBeams = new List<BeamController>(), shadowDestroyBeamScratch = new List<BeamController>();
    void ForceDestroyShadowBeamRecursive(BeamController beam) {}
    void ForceDestroyShadowGunBeams(Gun gun) {}
    void ClearShadowFallbackScareEnemies(ShadowPeerRig rig) {}
    void RestoreShadowSplit(Projectile projectile) {}
    $($members -join "`n")
    PlayerController AddPeer(bool active) {
        var player = new PlayerController();
        player.gameObject.activeInHierarchy = active;
        shadowPeers[1] = new ShadowPeerRig { pc = player, root = player.gameObject };
        shadowPlayerSet.Add(player);
        shadowRootTransforms.Add(player.gameObject.transform);
        PassiveItem.ActiveFlagItems.Add(player);
        return player;
    }
    public void Run() {
        var real = new PlayerController { IsPrimaryPlayer = true };
        PassiveItem.ActiveFlagItems.Add(real);
        var old = AddPeer(true);
        DestroyShadowPeer(1);
        if (!old.gameObject.queued || !IsShadowPlayer(old) || !shadowRootTransforms.Contains(old.gameObject.transform))
            throw new Exception("lost identity before deferred destruction");
        var replacement = AddPeer(true);
        ClearShadowPlayers();
        if (!shadowRootTransforms.Contains(old.gameObject.transform) || !shadowRootTransforms.Contains(replacement.gameObject.transform)
            || !PassiveItem.ActiveFlagItems.Contains(old) || !PassiveItem.ActiveFlagItems.Contains(replacement))
            throw new Exception("clear released a pending root or passive flag");
        var players = new[] { old, real, replacement };
        var cached = players;
        ShadowFilterAllPlayers(ref players, ref cached);
        if (players.Length != 1 || players[0] != real || cached != players || !replacement.gameObject.queued)
            throw new Exception("pending shadows visible to AllPlayers");
        if (ShadowPlayerOnDestroyPrefix(old) || IsShadowPlayer(old) || !IsShadowPlayer(replacement)
            || shadowRootTransforms.Contains(old.gameObject.transform) || !shadowRootTransforms.Contains(replacement.gameObject.transform)
            || PassiveItem.ActiveFlagItems.Contains(old) || !PassiveItem.ActiveFlagItems.Contains(replacement)
            || ShadowPlayerOnDestroyPrefix(replacement))
            throw new Exception("destroy callback or replacement identity");
        var inactive = AddPeer(false);
        DestroyShadowPeer(1);
        if (!inactive.gameObject.queued || shadowPlayerSet.Count != 0 || shadowRootTransforms.Count != 0 || shadowActionDepth != 0
            || PassiveItem.ActiveFlagItems.Count != 1 || !PassiveItem.ActiveFlagItems.Contains(real) || !ShadowPlayerOnDestroyPrefix(real))
            throw new Exception("retained shadow or real player intercepted");
    }
}
"@
Add-Type -TypeDefinition $code -CompilerOptions '/nowarn:0649'
[ShadowRetirementProbe]::new().Run()
'PASS deferred shadow retirement, slot replacement, full clear, AllPlayers, destroy callback, inactive and real player'
