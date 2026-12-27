#requires -Version 7.0
# Exercise the production 0xD3 replay with controlled local prefabs and a Trigger observer.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. "$root/tools/test_input_index.ps1"
$types = @'
namespace UnityEngine {
    static class Object { public static void Destroy(GameObject obj) { obj.destroyed = true; } }
}
struct Vector3 {
    public float x, y, z;
    public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
}
struct Quaternion { public static readonly Quaternion identity = new Quaternion(); }
class MajorBreakable { public bool SpawnItemOnBreak = true; public int ItemIdToSpawnOnBreak = 42; }
class HelmetController { public GameObject helmetEffect; }
class DraGunDeathController { public GameObject fingerDebris, neckDebris, skullDebris; }
class AdvancedDraGunDeathController { public GameObject fingerDebris, neckDebris; }
class AIActor {
    public GameObject gameObject = new GameObject();
    public object controller;
    public T GetComponent<T>() where T : class { return controller as T; }
}
class GameObject {
    public string name;
    public bool destroyed;
    public DebrisObject debris;
    public object[] children = new object[0];
    public T[] GetComponentsInChildren<T>(bool inactive) where T : class { return (T[])children; }
    public T GetComponent<T>() where T : class { return debris as T; }
    public T GetOrAddComponent<T>() where T : DebrisObject, new() {
        if (debris == null) debris = new T();
        return (T)debris;
    }
}
class DebrisObject {
    public GameObject gameObject;
    public int bounceCount = 4, triggers;
    public float decayOnBounce = 0.9f, additionalHeightBoost;
    public bool canRotate;
    public void Trigger(Vector3 force, float height, float spin) {
        triggers++;
        if (bounceCount != 1 || decayOnBounce != 0.5f || !canRotate)
            throw new Exception("Trigger received stale bone physics: " + bounceCount + "/" + decayOnBounce + "/" + canRotate);
        if (force.x != -1.5f || force.y != 2f || force.z != 0.25f || height != 1.25f || spin != 1f)
            throw new Exception("Incorrect wire parameters");
    }
}
static class SpawnManager {
    public static GameObject expected, instance;
    public static int calls;
    public static GameObject SpawnDebris(GameObject prefab, Vector3 position, Quaternion rotation) {
        if (prefab != expected) throw new Exception("Unexpected prefab");
        calls++;
        return instance;
    }
}
'@
$files = foreach ($file in 'Gameplay/Combat/EtgMultiplayerEnemyDeathDrop.cs',
        'Networking/EtgMultiplayerEnemyDeathDropWire.cs', 'Networking/EtgMultiplayerProjectileWire.cs',
        'Networking/EtgMultiplayerProtocol.cs') {
    $path = "$root/src/$file"
    @{ Path = $path; Text = [IO.File]::ReadAllText($path) }
}
$index = New-TestInputIndex -VirtualSource ($files + @{ Path = 'ReplayTypes.cs'; Text = $types })
function Source([string]$id) { (Get-TestMember -Index $index -Id $id).Source }
$owner = 'EtgMultiplayer.EtgMultiplayerPlugin'
$protocol = foreach ($field in 'Magic','Revision','DatagramBudget','EnvelopeSize','MaxInnerPayload') {
    Source "F:EtgMultiplayer.WireProtocol.$field"
}
Add-Type -CompilerOptions '/langversion:5','/nowarn:0649' -TypeDefinition @"
using System;
using System.Collections.Generic;
$types
namespace EtgMultiplayer {
static class WireProtocol { $protocol }
static class ProjectileWire {
    $(Source 'M:EtgMultiplayer.ProjectileWire.WriteUInt16(System.Byte[],System.Int32,System.UInt16)')
    $(Source 'M:EtgMultiplayer.ProjectileWire.WriteUInt32(System.Byte[],System.Int32,System.UInt32)')
}
$(Source 'T:EtgMultiplayer.EnemyDeathDropWire')
public class DeathDropReplayProbe {
    $(Source "T:$owner.EnemyDeathDropState")
    $(Source "F:$owner.enemyDeathDropState")
    $(Source "M:$owner.ReplayDeathDrop(EtgMultiplayer.EnemyDeathDropWire.Record,System.Boolean)")
    $(Source "M:$owner.BonePrefabAt(AIActor,System.Int32)")
    long deathDropMissing;
    readonly AIActor actor = new AIActor();
    AIActor DeathDropBodyFor(int id) { return actor; }
    List<DebrisObject> FlattenDebrisSources(AIActor body) { return new List<DebrisObject>(); }

    public void Bone(bool advanced, bool attached) {
        var prefab = new GameObject { name = advanced ? "Neck" : "Skull" };
        if (advanced) actor.controller = new AdvancedDraGunDeathController { neckDebris = prefab };
        else actor.controller = new DraGunDeathController { skullDebris = prefab };
        var drop = new MajorBreakable();
        var existing = attached ? new DebrisObject() : null;
        var instance = new GameObject { debris = existing, children = new[] { drop } };
        SpawnManager.expected = prefab;
        SpawnManager.instance = instance;
        SpawnManager.calls = 0;
        var record = new EnemyDeathDropWire.Record {
            kind = EnemyDeathDropWire.KindSpawnBones, index = (byte)(advanced ? 1 : 2),
            forceX = -150, forceY = 200, forceZ = 25, height = 1250, spin = 100,
            nameHash = EnemyDeathDropWire.NameHash("Other")
        };
        if (ReplayDeathDrop(record, true) || SpawnManager.calls != 0 || deathDropMissing != 1)
            throw new Exception("Wrong bone name should be rejected before spawning");
        record.nameHash = EnemyDeathDropWire.NameHash(prefab.name);
        if (!ReplayDeathDrop(record, true) || instance.destroyed || instance.debris == null)
            throw new Exception("Matched bone discarded: " + prefab.name + ", attached=" + attached);
        if (attached && instance.debris != existing) throw new Exception("Replaced existing debris");
        if (SpawnManager.calls != 1 || instance.debris.triggers != 1 || deathDropMissing != 1 ||
            enemyDeathDropState.deathDropReplayed != 1 || enemyDeathDropState.deathDropBonesReplayed != 1)
            throw new Exception("Expected a single successful replay");
        if (drop.SpawnItemOnBreak || drop.ItemIdToSpawnOnBreak != -1)
            throw new Exception("Client bone can still drop an item");
    }

    public void MissingHelmetDebris() {
        var helmet = new GameObject { name = "Helmet" };
        actor.gameObject.children = new[] { new HelmetController { helmetEffect = helmet } };
        SpawnManager.expected = helmet;
        SpawnManager.instance = new GameObject();
        var record = new EnemyDeathDropWire.Record {
            kind = EnemyDeathDropWire.KindHelmet, nameHash = EnemyDeathDropWire.NameHash(helmet.name)
        };
        if (ReplayDeathDrop(record, true) || !SpawnManager.instance.destroyed || SpawnManager.instance.debris != null)
            throw new Exception("Helmet without debris should be cleaned up");
    }
}
}
"@
[EtgMultiplayer.DeathDropReplayProbe]::new().MissingHelmetDebris()
foreach ($advanced in $false, $true) {
    foreach ($attached in $false, $true) {
        [EtgMultiplayer.DeathDropReplayProbe]::new().Bone($advanced, $attached)
    }
}
'PASS death drop replay: Dragun and Advanced bones, name, drop ownership, helmet cleanup'
