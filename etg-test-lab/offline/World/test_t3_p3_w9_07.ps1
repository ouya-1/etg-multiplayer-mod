#requires -Version 7.3
# Compile the live caches, scene walker and lookup entries in memory with C# 5.
$ErrorActionPreference = 'Stop'
$world = Join-Path $PSScriptRoot '../../../src/World'
$cacheFile = Join-Path $world 'EtgMultiplayerHiddenFloorSceneCache.cs'
$trapFile = Join-Path $world 'EtgMultiplayerEnvironmentExtraTrapCache.cs'
$scenesFile = Join-Path $world 'EtgMultiplayerFloorScenes.cs'
$entriesFile = Join-Path $world 'EtgMultiplayerHiddenFloorEntries.cs'
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
. (Join-Path $PSScriptRoot '../Gameplay/helpers/TrackFixtureHarness.ps1') -HarnessOnly
$parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Classes($path) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path), $parse)
    foreach ($ns in $tree.GetRoot().Members) {
        if ($ns.Name.ToString() -ceq 'EtgMultiplayer') {
            $ns.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] }
        }
    }
}
$cacheTypes = @(Classes $cacheFile)
$type = @($cacheTypes | Where-Object { $_.Identifier.ValueText -ceq 'HiddenFloorSceneCache' })
if ($type.Count -ne 1 -or $type[0].Modifiers.ToString() -cne 'internal sealed' -or
    @($cacheTypes | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' }).Count) {
    throw 'Expected a standalone internal sealed HiddenFloorSceneCache without a plugin partial'
}
$plugin = @(Classes $entriesFile | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' })
if ($plugin.Count -ne 1) { throw 'Missing hidden-floor entries partial' }
$bridges = foreach ($name in 'EnsureHiddenFloorSceneCache','HiddenFloorCandidates') {
    $member = @($plugin[0].Members | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name
    })
    if ($member.Count -ne 1 -or $member[0].Modifiers.ToString() -cne 'private static') { throw "Expected one private static $name" }
    $member[0].ToString()
}
$sceneObjects = Classes (Join-Path $world 'EtgMultiplayerEnvironmentSceneObjects.cs')
$bridges += $sceneObjects.Members | Where-Object {
    $_.Identifier.ValueText -cin 'EnsureExtraTrapLookupCache','FindInteractableDoor','FindComplexSecretTrigger',
        'FindSimpleSecretSwitch','ApplySimpleSecretSwitch','HasExactComplexTriggerOrBridge',
        'FindInvisibleBridge','ApplyClientInvisibleBridge','FindBabyDragunJail','ApplyBabyDragunJailState'
} | ForEach-Object { $_.ToString() }
$sleeping = Classes (Join-Path $world 'EtgMultiplayerSleepingEnvFinders.cs')
$bridges += $sleeping.Members | Where-Object {
    $_.Identifier.ValueText -ceq 'FindSleepingSimpleSecretSwitchPostfix'
} | ForEach-Object { $_.ToString() }
$hooks = Classes (Join-Path $world 'EtgMultiplayerEnvironmentNativeHooks.cs')
$bridges += $hooks.Members | Where-Object {
    $_.Identifier.ValueText -cin 'InvisibleBridgeRegeneratePrefix','InvisibleBridgeRegeneratePostfix'
} | ForEach-Object { $_.ToString() }
$requests = Classes (Join-Path $world 'EtgMultiplayerEnvironmentRequests.cs')
$bridges += $requests.Members | Where-Object {
    $_.Identifier.ValueText -ceq 'ComputeInvisibleBridgeSeed'
} | ForEach-Object { $_.ToString() }
$fixture = @'
using System;
using System.Collections.Generic;
using Dungeonator;
using UnityEngine;
using UnityEngine.SceneManagement;
using Random = UnityEngine.Random;

namespace UnityEngine.SceneManagement {
    public class Scene {
        public bool Valid = true;
        public readonly List<GameObject> Roots = new List<GameObject>();
        public bool IsValid() { return Valid; }
        public void GetRootGameObjects(List<GameObject> result) { result.AddRange(Roots); }
    }
}
namespace UnityEngine {
    public static class Random {
        public struct State { public int Cursor; }
        public static State state;
        public static void InitState(int seed) { state.Cursor = seed; }
    }
    public enum VectorConversions { Floor }
    public struct IntVector2 { public int x, y; }
    public struct Vector2 {
        public float x, y;
        public IntVector2 IntXY(VectorConversions mode) {
            return new IntVector2 { x = (int)Math.Floor(x), y = (int)Math.Floor(y) };
        }
        public float sqrMagnitude { get { return x*x + y*y; } }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2 { x = a.x-b.x, y = a.y-b.y }; }
    }
    public class Transform { public Vector2 position; }
    public class Component {
        public int Id;
        public GameObject gameObject;
        public Transform transform = new Transform();
    }
    public class MonoBehaviour : Component {}
    public static class Object {
        public static void Destroy(GameObject target) { target.Destroyed = true; }
    }
    public class GameObject {
        public bool Destroyed;
        public bool activeInHierarchy = true;
        public Scene scene;
        public MonoBehaviour[] Children;
        public int Scans;
        public static GameObject RoomsHost;
        public static GameObject Find(string name) { return name == "_Rooms" ? RoomsHost : null; }
        public void GetComponentsInChildren(bool includeInactive, List<MonoBehaviour> result) {
            if (!includeInactive) throw new Exception("Inactive floor components must be included");
            Scans++; result.Clear(); result.AddRange(Children);
        }
    }
    public static class Time { public static float unscaledTime; }
    public static class Resources {
        public static int Reads;
        public static T[] FindObjectsOfTypeAll<T>() { Reads++; return new T[1]; }
    }
}
namespace Dungeonator {
    public class Dungeon {
        public class Data { public List<object> rooms = new List<object>(); }
        public Data data = new Data();
        public GameObject gameObject;
    }
}
class GameManager { public static GameManager Instance; public static bool HasInstance { get { return Instance != null; } } public Dungeon Dungeon; }
class CrestDoorController : MonoBehaviour {}
class SecretFloorInteractableController : MonoBehaviour {}
class FireplaceController : MonoBehaviour {}
class SellCellController : MonoBehaviour {}
class HellDragZoneController : MonoBehaviour {}
class ResourcefulRatMinesHiddenTrapdoor : MonoBehaviour {}
class SecretRoom {
    public bool IsOpen;
    public void OpenDoor() { IsOpen = true; }
    public void DeregisterInteractable(SimpleSecretRoomTrigger item) {}
}
class SwitchAnimator { public void Play() {} }
class SimpleSecretRoomTrigger : MonoBehaviour {
    public SecretRoom referencedSecretRoom = new SecretRoom();
    public SecretRoom parentRoom;
    public SwitchAnimator spriteAnimator;
}
class InteractableDoorController : MonoBehaviour {}
class ComplexSecretRoomTrigger : MonoBehaviour {}
class InvisibleBridgeMaker : MonoBehaviour {
    public int Regenerations;
    public void RegenerateBridge() { Regenerations++; }
}
class GungeonEggItem : MonoBehaviour {}
class BabyDragunJailController : MonoBehaviour {
    public int m_itemsEaten;
    public BabyDragun CagedBabyDragun = new BabyDragun();
}
class BabyDragun {
    public Vector2 WorldCenter;
    public FeedAnimator spriteAnimator = new FeedAnimator();
}
class FeedAnimator {
    public int Plays;
    public void PlayForDuration(string clip, float duration, string idle) { Plays++; }
}
static class AkSoundEngine {
    public static int Munches;
    public static void PostEvent(string name, GameObject target) { Munches++; }
}
static class LootEngine {
    public static int Poofs;
    public static void DoDefaultPurplePoof(Vector2 center) { Poofs++; }
}
class DemonFaceController : MonoBehaviour {}
class AppliesGoopDoerModifier : MonoBehaviour {}

namespace EtgMultiplayer {
    class EtgMultiplayerPlugin {
        static readonly Func<Component, int> extraTrapNetworkId = item => item.Id;
        static EtgMultiplayerPlugin Instance;
        class ReplayState {
            public readonly Dictionary<int, int> invisibleBridgeGeneration = new Dictionary<int, int>();
        }
        readonly ReplayState environmentState = new ReplayState();
        bool IsClient, hosting, sessionStarted;
        class Floor { public int seed; }
        Floor currentFloorDescriptor;
        int sessionSeedCache, sessionEpoch;
        const byte EnvironmentTrap = 6;
        static int EnvironmentId(byte kind, Component item) { return item.Id; }
        static Transform woken;
        static Component ResolveHiddenFloorRoom(Component item, Dungeon dungeon) { return item; }
        void WakeHiddenFloorRoom(Component room, Transform target) { woken = target; }
        int myFloor, hostFloorCounter;
'@ + [char]10 + ($bridges -join [char]10) + [char]10 + @'
        static int checks;
        static void Check(bool ok, string label) { if (!ok) throw new Exception(label); checks++; }
        static GameObject Root(params MonoBehaviour[] children) {
            GameObject root = new GameObject { scene = new Scene(), Children = children };
            root.scene.Roots.Add(root);
            return root;
        }
        static SimpleSecretRoomTrigger LookupSwitch(int id, Vector2 at) {
            woken = null;
            var found = FindSimpleSecretSwitch(id, at);
            FindSleepingSimpleSecretSwitchPostfix(id, at, ref found);
            return found;
        }
        static void CheckSimpleSwitch(bool client) {
            Instance = new EtgMultiplayerPlugin { IsClient = client, hosting = !client, sessionStarted = true };
            var root = Root();
            var sleeping = new GameObject { scene = root.scene, activeInHierarchy = false };
            var target = new SimpleSecretRoomTrigger { Id = 30, gameObject = sleeping };
            var neighbor = new SimpleSecretRoomTrigger { Id = 31, gameObject = root };
            neighbor.transform.position.x = 1;
            var door = new InteractableDoorController { Id = 40, gameObject = root };
            root.Children = new MonoBehaviour[] { neighbor, target, door };
            GameManager.Instance.Dungeon = new Dungeon { gameObject = root };
            var at = target.transform.position;
            var found = LookupSwitch(target.Id, at);
            Check(ApplySimpleSecretSwitch(found) && target.referencedSecretRoom.IsOpen && !neighbor.referencedSecretRoom.IsOpen,
                String.Format("{0} switch 30: target open={1}, neighbor open={2}", client ? "client" : "host",
                    target.referencedSecretRoom.IsOpen, neighbor.referencedSecretRoom.IsOpen));
            Check(woken == (client ? null : target.transform), "only host wakes the sleeping switch");
            Check(LookupSwitch(neighbor.Id, at) == neighbor && woken == null, "active exact switch needs no wake");
            neighbor.transform.position.x = 2;
            Check(LookupSwitch(99, at) == neighbor && woken == null, "missing ID prefers an active neighbor");
            Instance.sessionStarted = false;
            Check(LookupSwitch(target.Id, at) == neighbor && woken == null, "inactive session only uses active switches");
            Instance.sessionStarted = true;
            neighbor.transform.position.x = 3;
            Check(LookupSwitch(door.Id, at) == null && woken == null, "exact door excludes a sleeping switch before wake");
            Check(LookupSwitch(99, at) == target && woken == (client ? null : target.transform), "sleeping fallback");
            sleeping.scene = new Scene { Valid = false };
            Check(LookupSwitch(target.Id, at) == null && woken == null, "invalid scene and distant switch excluded");
            Check(root.Scans == 1, "switch lookups reuse the floor scan");
        }
        static void CheckBridgeRandom(bool inSession, bool client, int before) {
            var bridge = new InvisibleBridgeMaker { Id = 81 };
            bridge.transform.position = new Vector2 { x = 4.5f, y = 9 };
            Instance = new EtgMultiplayerPlugin {
                sessionStarted = inSession, IsClient = client, hosting = inSession && !client,
                currentFloorDescriptor = new Floor { seed = 123 }
            };
            Instance.environmentState.invisibleBridgeGeneration[bridge.Id] = 7;
            Random.InitState(before);
            Random.State saved;
            InvisibleBridgeRegeneratePrefix(bridge, out saved);
            int start = inSession ? TrapAndFuseRules.ComputeInvisibleBridgeSeed(123, 4, 9, 7) : before;
            Check(Random.state.Cursor == start, "only multiplayer seeds the bridge");
            // Stand in for the native RegenerateBridge draw for the starting row.
            Random.state.Cursor++;
            InvisibleBridgeRegeneratePostfix(saved);
            Check(Random.state.Cursor == (inSession ? before : before + 1), String.Format(
                "bridge RNG after draw: session={0}, cursor={1}", inSession, Random.state.Cursor));
        }
        static bool ReplayBridge(int id, Vector2 at, int generation) {
            var found = FindInvisibleBridge(id, at);
            return found != null && Instance.ApplyClientInvisibleBridge(found, id, generation);
        }
        static void CheckBridgeReplay() {
            Instance = new EtgMultiplayerPlugin { sessionStarted = true, hosting = true };
            var root = Root();
            var sleeping = new GameObject { scene = root.scene, activeInHierarchy = false };
            var target = new InvisibleBridgeMaker { Id = 81, gameObject = sleeping };
            var neighbor = new InvisibleBridgeMaker { Id = 82, gameObject = root };
            neighbor.transform.position.x = 1;
            var nearbySwitch = new SimpleSecretRoomTrigger { Id = 31, gameObject = sleeping };
            nearbySwitch.transform.position.x = 1;
            var nearbyDoor = new InteractableDoorController { Id = 40, gameObject = root };
            nearbyDoor.transform.position.x = -1;
            root.Children = new MonoBehaviour[] { neighbor, target, nearbySwitch, nearbyDoor };
            GameManager.Instance.Dungeon = new Dungeon { gameObject = root };
            var at = target.transform.position;
            foreach (var bridge in new[] { target, neighbor }) {
                var point = bridge.transform.position;
                var sw = LookupSwitch(bridge.Id, point);
                var door = FindInteractableDoor(bridge.Id, point);
                Check(sw == null && door == null && woken == null, String.Format(
                    "host bridge {0}: switch={1}, door={2}, woke switch={3}", bridge.Id,
                    sw == null ? 0 : sw.Id, door == null ? 0 : door.Id, woken == nearbySwitch.transform));
                Check(FindInvisibleBridge(bridge.Id, point) == bridge
                    && woken == (bridge == target ? target.transform : null), "wake only the selected sleeping bridge");
            }
            Check(LookupSwitch(99, at) == nearbySwitch && woken == nearbySwitch.transform,
                "missing bridge ID still allows a sleeping switch fallback");
            neighbor.transform.position.x = 3;
            woken = null;
            Check(FindInteractableDoor(99, at) == nearbyDoor && woken == null,
                "door fallback does not wake an unrelated sleeping bridge");
            neighbor.transform.position.x = 1;
            woken = null;
            var selected = FindInvisibleBridge(target.Id, at);
            selected.RegenerateBridge();
            Check(selected == target && woken == target.transform
                && target.Regenerations == 1 && neighbor.Regenerations == 0,
                "host bridge lookup wakes the exact sleeping bridge before an active neighbor");
            woken = null;
            Check(FindInvisibleBridge(99, at) == neighbor && woken == null,
                "host bridge lookup keeps distance fallback when exact ID is absent");

            target.Regenerations = 0;
            Instance = new EtgMultiplayerPlugin { sessionStarted = true, IsClient = true };
            var generations = Instance.environmentState.invisibleBridgeGeneration;
            bool applied = ReplayBridge(target.Id, at, 7);
            Check(!applied && neighbor.Regenerations == 0 && generations.Count == 0, String.Format(
                "sleeping bridge must retry: applied={0}, neighbor calls={1}, memoized={2}",
                applied, neighbor.Regenerations, generations.ContainsKey(target.Id)));
            Check(!ReplayBridge(99, at, 7) && neighbor.Regenerations == 0 && generations.Count == 0,
                "missing bridge must retry");

            sleeping.activeInHierarchy = true;
            Check(ReplayBridge(target.Id, at, 7) && target.Regenerations == 1 && generations[target.Id] == 7,
                "retry regenerates the exact bridge");
            Check(ReplayBridge(target.Id, at, 7) && target.Regenerations == 1, "duplicate generation already applied");
            Check(ReplayBridge(target.Id, at, 29) && ReplayBridge(target.Id, at, 0)
                && generations[target.Id] == 0 && target.Regenerations == 3 && neighbor.Regenerations == 0,
                "generation wraps from 29 to zero on the target alone");
        }
        static bool ReplayJail(int id, Vector2 at, int eaten, bool released) {
            var jail = FindBabyDragunJail(id, at);
            return jail != null && ApplyBabyDragunJailState(jail, eaten, released);
        }
        static void CheckJailReplay() {
            Instance = new EtgMultiplayerPlugin { sessionStarted = true, IsClient = true };
            var root = Root();
            var sleeping = new GameObject { scene = root.scene, activeInHierarchy = false };
            var target = new BabyDragunJailController { Id = 91, gameObject = sleeping };
            var neighbor = new BabyDragunJailController { Id = 92, gameObject = new GameObject { scene = root.scene } };
            neighbor.transform.position.x = 1;
            root.Children = new MonoBehaviour[] { neighbor, target };
            GameManager.Instance.Dungeon = new Dungeon { gameObject = root };
            var at = target.transform.position;
            bool fed = ReplayJail(target.Id, at, 3, false);
            bool released = ReplayJail(target.Id, at, 4, true);
            Check(!fed && !released && neighbor.m_itemsEaten == 0 && !neighbor.gameObject.Destroyed
                && neighbor.CagedBabyDragun.spriteAnimator.Plays == 0 && AkSoundEngine.Munches == 0 && LootEngine.Poofs == 0,
                String.Format("sleeping jail: fed={0}, released={1}, neighbor eaten={2}, destroyed={3}",
                    fed, released, neighbor.m_itemsEaten, neighbor.gameObject.Destroyed));
            Check(!ReplayJail(99, at, 3, false) && !ReplayJail(99, at, 4, true), "missing jail must retry");

            sleeping.activeInHierarchy = true;
            Check(ReplayJail(target.Id, at, 3, false) && target.m_itemsEaten == 3 && !sleeping.Destroyed,
                "retry feeds the exact jail");
            Check(ReplayJail(target.Id, at, 3, false) && target.CagedBabyDragun.spriteAnimator.Plays == 1
                && AkSoundEngine.Munches == 1 && LootEngine.Poofs == 0, "duplicate feed has no extra effects");
            Check(ReplayJail(target.Id, at, 4, true) && sleeping.Destroyed && LootEngine.Poofs == 1
                && !neighbor.gameObject.Destroyed && neighbor.m_itemsEaten == 0, "release only the target jail");
        }
        static void CheckTrapLookup() {
            var root = Root();
            var sleeping = new GameObject { scene = root.scene, activeInHierarchy = false };
            var door = new InteractableDoorController { Id = 10, gameObject = sleeping };
            var neighbor = new InteractableDoorController { Id = 11, gameObject = root };
            neighbor.transform.position.x = 1;
            var trigger = new ComplexSecretRoomTrigger { Id = 20, gameObject = sleeping };
            var other = new ComplexSecretRoomTrigger { Id = 21, gameObject = root };
            trigger.transform.position.x = other.transform.position.x = 10;
            other.transform.position.y = 2;
            root.Children = new MonoBehaviour[] { door, neighbor, other, trigger };
            GameManager.Instance.Dungeon = new Dungeon { gameObject = root };
            var at = door.transform.position;
            var puzzleAt = trigger.transform.position;
            var foundDoor = FindInteractableDoor(door.Id, at);
            var foundTrigger = FindComplexSecretTrigger(trigger.Id, puzzleAt);
            Check(foundDoor == door && foundTrigger == trigger, String.Format(
                "expected sleeping door 10 and puzzle 20, got {0} and {1}", foundDoor.Id, foundTrigger.Id));
            Check(FindInteractableDoor(neighbor.Id, at) == neighbor, "active exact door");
            Check(FindComplexSecretTrigger(99, puzzleAt) == other, "active fallback wins at the inclusive distance limit");
            Check(ExtraTrapLookupCache.Find(ExtraTrapLookupCache.InteractableDoors, door.Id, at, 4f, false,
                extraTrapNetworkId) == neighbor, "active-only lookup ignores sleeping ID");
            neighbor.transform.position.x = 3;
            Check(FindInteractableDoor(99, at) == door, "sleeping fallback when active door is too far");
            sleeping.scene = new Scene { Valid = false };
            Check(FindInteractableDoor(door.Id, at) == null, "invalid scene and distant neighbor excluded");
            Check(root.Scans == 1, "trap lookups reuse the floor scan");
        }
        public static void Main() {
            var cache = HiddenFloorSceneCache.Shared;
            var empty = HiddenFloorSceneCache.Empty<CrestDoorController>.Items;
            Check(empty.Length == 0 && HiddenFloorCandidates<CrestDoorController>() == empty, "no GameManager: stable typed empty");
            var a = new CrestDoorController(); var b = new CrestDoorController(); var c = new CrestDoorController();
            var root = Root(a, null, new FireplaceController());
            var extra = GameObject.RoomsHost = Root(b);
            var d = new Dungeon { gameObject = root };
            GameManager.Instance = new GameManager { Dungeon = d };
            Time.unscaledTime = 10;
            var first = HiddenFloorCandidates<CrestDoorController>();
            Check(first == cache.CrestDoors && first.Length == 2 && first[0] == a && first[1] == b, "shared, ordered primary + additive roots");
            Check(cache.Fireplaces.Length == 1 && cache.DemonFaces == HiddenFloorSceneCache.Empty<DemonFaceController>.Items, "typed filtering and typed empty");
            Check(root.Scans == 1 && extra.Scans == 1, "one scan per scene");
            root.Children[0] = c;
            Instance = new EtgMultiplayerPlugin { hostFloorCounter = 0, myFloor = 21 };
            Check(cache.RefreshIfNeeded(d, 0, 11.99f, true) && cache.CrestDoors == first, "missing plugin used floor zero and unscaled time");
            Time.unscaledTime = 12;
            Check(HiddenFloorCandidates<CrestDoorController>() == first && root.Scans == 1, "host ignores myFloor; hot reads never poll same floor");
            Check(cache.RefreshIfNeeded(d, 0, 12f, true) && cache.CrestDoors != first && cache.CrestDoors[0] == c && root.Scans == 2, "opt-in refresh at exactly two seconds");
            Instance.hostFloorCounter = 1;
            var host = HiddenFloorCandidates<CrestDoorController>();
            Check(host == cache.CrestDoors && root.Scans == 3, "host counter change invalidates");
            Instance.myFloor = 1; Instance.IsClient = true; Instance.hostFloorCounter = 9;
            Check(HiddenFloorCandidates<CrestDoorController>() == host && root.Scans == 3, "client ignores host counter");
            Instance.myFloor = 2;
            var client = HiddenFloorCandidates<CrestDoorController>();
            Check(client != host && root.Scans == 4, "client floor change invalidates");
            d.data.rooms.Add(new object());
            Check(HiddenFloorCandidates<CrestDoorController>() != client && root.Scans == 5, "room-count change invalidates");
            var catalog = cache.LoadedGoopCatalog(d, 2, 0f);
            Check(cache.LoadedGoopCatalog(d, 2, 100f) == catalog && Resources.Reads == 1, "same dungeon and floor reuse catalog");

            root.scene.Valid = false;
            Check(!EnsureHiddenFloorSceneCache(d) && HiddenFloorCandidates<CrestDoorController>() == empty, "invalid scene returns false / typed empty");
            Check(cache.CrestDoors == empty && cache.Candidates<MonoBehaviour>() == HiddenFloorSceneCache.Empty<MonoBehaviour>.Items, "invalid scene clears typed and component storage");
            Check(cache.LoadedGoopCatalog(d, 2, 101f) != catalog && Resources.Reads == 2, "invalidation clears catalog");
            root.scene.Valid = true;
            Check(HiddenFloorCandidates<CrestDoorController>()[0] == c && root.Scans == 6, "valid scene re-scans after invalidation");
            d.data = null;
            Check(HiddenFloorCandidates<CrestDoorController>() == empty && cache.CrestDoors == empty, "null data clears a populated cache");
            d.data = new Dungeon.Data();
            var replacement = Root(b); GameObject.RoomsHost = null;
            d.gameObject = replacement;
            Check(HiddenFloorCandidates<CrestDoorController>()[0] == b, "restored data resolves replacement scene");
            d.gameObject = root;
            var primaryOnly = HiddenFloorCandidates<CrestDoorController>();
            Check(primaryOnly.Length == 1 && primaryOnly[0] == c && root.Scans == 7, "same dungeon and floor but new scene invalidates");
            GameManager.Instance.Dungeon = new Dungeon { gameObject = root };
            Check(HiddenFloorCandidates<CrestDoorController>() != primaryOnly && root.Scans == 8, "new dungeon identity invalidates even in same scene");
            GameManager.Instance.Dungeon = null;
            Check(!EnsureHiddenFloorSceneCache(null) && HiddenFloorCandidates<CrestDoorController>() == empty && cache.CrestDoors == empty, "null dungeon clears populated cache and reuses typed empty");
            CheckTrapLookup();
            CheckSimpleSwitch(true);
            CheckSimpleSwitch(false);
            CheckBridgeRandom(true, false, 17);
            CheckBridgeRandom(true, true, 89);
            CheckBridgeRandom(false, false, 42);
            CheckBridgeReplay();
            CheckJailReplay();
            Console.WriteLine("PASS T3-P3-W9-07: {0} C#5 cache/entry checks; offline", checks);
        }
    }
}
'@
$rulesFile = Join-Path $world 'EtgMultiplayerTrapAndFuseRules.cs'
Invoke-P2Fixture $fixture @($cacheFile, $scenesFile, $trapFile, $rulesFile) 'EtgMultiplayer.EtgMultiplayerPlugin'
