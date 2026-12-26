#requires -Version 7.2
param([string]$SourceRoot = (Join-Path $PSScriptRoot '../../..'))
$ErrorActionPreference = 'Stop'
. (Join-Path $SourceRoot 'tools/test_input_index.ps1')
$source = Join-Path $SourceRoot 'src/Gameplay/ItemsAndOther/Weapons/EtgMultiplayerWeaponReloadScene.cs'
$index = New-TestInputIndex -SourceFiles $source
$names = 'RemoteReloadSceneEntry', 'ReplayRemoteReloadScenePlacedObject', 'CreateRemoteReloadSceneClone',
    'DriveRemoteReloadScenePlaced', 'ReloadSceneIdentityCurrent', 'TrackRemoteReloadScene',
    'FindRemoteReloadScenePlaced', 'RetireRemoteReloadSceneEntry'
$members = $index.Compilation.SyntaxTrees[0].GetRoot().DescendantNodes() | Where-Object {
    $_.Parent.Identifier.ValueText -eq 'EtgMultiplayerPlugin' -and $_.Identifier.ValueText -in $names
} | ForEach-Object ToString

# Run the real placement, coroutine and slot list. Stand in for Unity, the peer and the gun database.
$fixture = @"
using System;
using System.Collections;
using System.Collections.Generic;

static class BraveTime { public static float DeltaTime; }
class BreakableShieldController {
    public float maxDuration = 1f;
    public string introAnimation = "intro", idleAnimation = "idle";
}
class ShootProjectileOnGunfireDoer { public string inAnimation = "in", idleAnimation = "idle"; }
class tk2dSpriteAnimator {
    public void Play(string clip) {}
    public bool IsPlaying(string clip) { return true; }
}
struct Vector3 { public float x; public static Vector3 zero; }
class GameObject {
    public GameObject(string name = null) {}
    public GameObject transform { get { return this; } }
    public Vector3 position, localPosition;
    public bool active, destroyed;
    public object component;
    public T GetComponent<T>() where T : class { return component as T; }
    public T GetComponentInChildren<T>(bool inactive) where T : new() { return new T(); }
    public void SetActive(bool value) { active = value; }
}
namespace UnityEngine {
    static class Object {
        public static GameObject Instantiate(GameObject prefab, GameObject parent) { return new GameObject(); }
        public static void Destroy(GameObject holder) { holder.destroyed = true; }
    }
}
class Peer { public uint originBinding = 1; }
class Gun { public int PickupObjectId; public GameObject ObjectToInstantiateOnReload = new GameObject(); }
class RemoteGunVisual { public GameObject body = new GameObject(); }

public class ReloadShieldTest {
    const int RemoteReloadSceneCapacity = 32, ReloadSceneLogLimit = 1;
    bool sessionStarted = true, IsClient = true;
    uint sessionEpoch = 1;
    Guid wireSessionId = Guid.NewGuid();
    int myFloor = 1, hostFloorCounter = 1;
    readonly Peer owner = new Peer();
    readonly Gun gun = new Gun();
    readonly RemoteGunVisual visual = new RemoteGunVisual();
    readonly Dictionary<int, List<RemoteReloadSceneEntry>> remoteReloadScenes =
        new Dictionary<int, List<RemoteReloadSceneEntry>>();
    ReloadShieldTest weaponsState { get { return this; } }
    int reloadSceneNoRef, reloadSceneKept, reloadSceneReplaced, reloadSceneDropped;
    int reloadSceneLogs, reloadSceneSpawned, reloadSceneRetired;
    Peer WeaponOwnerForSlot(int slot) { return owner; }
    Gun GunTemplateFor(Peer peer) { return gun; }
    Vector3 ReloadScenePlacedPosition(int slot, GameObject ghost, bool shield) { return ghost.position; }
    void LogReloadScene(params object[] args) {}
    void LogBoth(string message) { throw new Exception(message); }
    void StripReloadSceneAuthority(GameObject clone) {}
    void DespawnGunVfx(GameObject holder) { throw new Exception("placed object returned to pool"); }
    IEnumerator driver;
    void StartCoroutine(IEnumerator routine) {
        driver = routine;
        if (!driver.MoveNext()) throw new Exception("missing staging frame");
    }

    $($members -join [Environment]::NewLine)

    void Reload(float x) {
        visual.body.position = new Vector3 { x = x };
        ReplayRemoteReloadScenePlacedObject(owner, 2, visual);
    }
    bool Tick(float dt) {
        BraveTime.DeltaTime = dt;
        return driver.MoveNext();
    }
    public static void Run() {
        var test = new ReloadShieldTest();
        test.gun.PickupObjectId = 380;
        test.gun.ObjectToInstantiateOnReload.component = new BreakableShieldController();
        test.Reload(10);
        var entries = test.remoteReloadScenes[2];
        var original = entries[0].holder;
        if (original.active || !test.Tick(0.5f) || !original.active || !test.Tick(0f) || !test.Tick(0.5f))
            throw new Exception("shield must survive pause and exact duration");
        test.Reload(20);
        if (test.reloadSceneKept != 1 || entries.Count != 1 || entries[0].holder != original)
            throw new Exception("live shield replaced");
        bool running = test.Tick(0.125f);
        test.Reload(30);
        if (running || !original.destroyed || test.reloadSceneRetired != 1 || entries.Count != 1 ||
            entries[0].holder.position.x != 30 || test.reloadSceneSpawned != 2)
            throw new Exception("expired shield still blocks placement at the new position");
        test.owner.originBinding++;
        if (test.Tick(0f) || entries.Count != 0) throw new Exception("stale placement survived rebind");

        test.gun.PickupObjectId = 149;
        test.gun.ObjectToInstantiateOnReload.component = new ShootProjectileOnGunfireDoer();
        test.Reload(40);
        if (!test.Tick(61f) || entries.Count != 1) throw new Exception("amp incorrectly expired");
        test.Reload(50);
        if (test.reloadSceneReplaced != 1 || entries.Count != 1 || entries[0].holder.position.x != 50)
            throw new Exception("amp replacement failed");
    }
}
"@
Add-Type -TypeDefinition $fixture -CompilerOptions '/langversion:5','/nowarn:0649'
[ReloadShieldTest]::Run()
'PASS reload shield lifetime, replacement, binding and amp controls'
