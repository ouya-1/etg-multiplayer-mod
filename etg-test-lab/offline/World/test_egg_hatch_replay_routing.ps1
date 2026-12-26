using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
#requires -Version 7
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path "$PSScriptRoot/../../..").Path
$source = [IO.File]::ReadAllText((Join-Path $root 'src/World/EtgMultiplayerEnvironmentReplayViews.cs'))
$sceneSource = [IO.File]::ReadAllText((Join-Path $root 'src/World/EtgMultiplayerEnvironmentSceneObjects.cs'))
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$tree = [CSharpSyntaxTree]::ParseText($source).GetRoot()
$type = $tree.DescendantNodes() | Where-Object { $_ -is [ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' }
$sceneTree = [CSharpSyntaxTree]::ParseText($sceneSource).GetRoot()
$sceneType = $sceneTree.DescendantNodes() | Where-Object { $_ -is [ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' }
$method = $type.Members | Where-Object { $_ -is [MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'TryReplayEnvironmentState' }
$eggFinder = $sceneType.Members | Where-Object { $_ -is [MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'FindGungeonEgg' }
$mechanisms = ($sceneType.Members | Where-Object {
    $_.Identifier.ValueText -cin 'FindSimpleSecretSwitch','FindInteractableDoor','FindComplexSecretTrigger','HasExactComplexTriggerOrBridge'
}) -join [Environment]::NewLine
$trap = $method.Body.Statements | Where-Object { [string]$_.Condition -eq 'kind == EnvironmentTrap' }
$routes = $trap.Statement.Statements | Where-Object {
    $_.ToString() -cmatch '\b(?:Find|Apply|TryDecode)(?:GungeonEgg|InteractableDoor|SimpleSecretSwitch|ComplexSecretTrigger|BabyDragunJail|BabyDragunJailAction|InvisibleBridgeGeneration)\s*\('
}
$route = ($trap.Statement.Statements | Where-Object {
    $_ -in $routes -or ($_ -is [LocalDeclarationStatementSyntax] -and !$_.Declaration.Variables[0].Initializer -and
        ($routes -join ' ') -cmatch "\b$($_.Declaration.Variables[0].Identifier.ValueText)\b")
}) -join "`n"
$rules = [IO.File]::ReadAllText((Join-Path $root 'src/World/EtgMultiplayerTrapAndFuseRules.cs'))
$rulesType = [CSharpSyntaxTree]::ParseText($rules).GetRoot().DescendantNodes() | Where-Object { $_ -is [ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'TrapAndFuseRules' }
$code = @"
using System;
class Vector2 { public float x,y; public Vector2(float left,float top) { x=left; y=top; } public float sqrMagnitude { get { return x*x+y*y; } } public static Vector2 operator -(Vector2 left,Vector2 right) { return new Vector2(left.x-right.x,left.y-right.y); } }
class Transform { public Vector2 position; }
class GameObject { public bool activeInHierarchy = true; }
class GungeonEggItem { public int id; public int hatches; public bool m_isBroken = false; public Transform transform = new Transform(); public GameObject gameObject = new GameObject(); }
class Mechanism { public int id; }
class InteractableDoorController : Mechanism { public int opens; }
class SimpleSecretRoomTrigger : Mechanism { public int triggers; }
class ComplexSecretRoomTrigger : Mechanism { public int triggers; }
class BabyDragunJailController { public int eaten = -1; public bool released; }
class InvisibleBridgeMaker : Mechanism { public int generation = -1; }
public class EtgMultiplayerPlugin {
    $($rulesType.Members -join "`n")
    const int EnvironmentFlipDirectionOffset = 26;
    const byte EnvironmentTrap = 6;
    static EtgMultiplayerPlugin Instance;
    bool IsClient = true, sessionStarted = true, hosting = false;
    static readonly Func<Mechanism, int> extraTrapNetworkId = item => item.id;
    static class ExtraTrapLookupCache {
        public static readonly System.Collections.Generic.List<GungeonEggItem> GungeonEggs = new System.Collections.Generic.List<GungeonEggItem>();
        public static SimpleSecretRoomTrigger SimpleSecretSwitches { get { return Instance.simple; } }
        public static InteractableDoorController InteractableDoors { get { return Instance.door; } }
        public static InvisibleBridgeMaker InvisibleBridges { get { return Instance.crossing; } }
        public static ComplexSecretRoomTrigger ComplexSecretTriggers { get { return Instance.complex; } }
        public static T Find<T>(T candidate, int id, Vector2 at, float maxSq, bool sleep, Func<Mechanism, int> networkId) {
            return candidate;
        }
    }
    static bool EnsureExtraTrapLookupCache() { return true; }
    static int EnvironmentId(byte kind, GungeonEggItem value) { return value.id; }
    $mechanisms
    $eggFinder
    GungeonEggItem egg = new GungeonEggItem { id = 17, transform = new Transform { position = new Vector2(4, 9) } };
    InteractableDoorController door = new InteractableDoorController();
    SimpleSecretRoomTrigger simple;
    ComplexSecretRoomTrigger complex;
    BabyDragunJailController cage = new BabyDragunJailController();
    InvisibleBridgeMaker crossing = new InvisibleBridgeMaker();
    BabyDragunJailController FindBabyDragunJail(int id, Vector2 position) { return cage; }
    InvisibleBridgeMaker FindInvisibleBridge(int id, Vector2 position) { return crossing; }
    bool ApplyBabyDragunJailState(BabyDragunJailController target, int eaten, bool released) {
        target.eaten = eaten; target.released = released; return true;
    }
    bool ApplyClientInvisibleBridge(InvisibleBridgeMaker target, int id, int generation) {
        target.generation = generation; return true;
    }
    bool TryReplayGungeonEggHatch(GungeonEggItem target) { target.hatches++; return true; }
    bool ApplyInteractableDoor(InteractableDoorController target) { target.opens++; return true; }
    bool ApplySimpleSecretSwitch(SimpleSecretRoomTrigger target) { target.triggers++; return true; }
    bool ApplyComplexSecretTrigger(ComplexSecretRoomTrigger target) { target.triggers++; return true; }
    bool Dispatch(int id, byte action) {
        Vector2 position = new Vector2(4, 9);
        byte[] packet = new byte[40];
        packet[EnvironmentFlipDirectionOffset] = action;
        $route
        return false;
    }
    void SetEgg(GungeonEggItem value) {
        egg = value;
        ExtraTrapLookupCache.GungeonEggs.Clear();
        if (value != null) ExtraTrapLookupCache.GungeonEggs.Add(value);
    }
    static void CheckEggFinderDoesNotUseNeighbor() {
        ExtraTrapLookupCache.GungeonEggs.Clear();
        var neighbor = new GungeonEggItem { id = 99, transform = new Transform { position = new Vector2(4.5f, 9) } };
        ExtraTrapLookupCache.GungeonEggs.Add(neighbor);
        Check(FindGungeonEgg(17, new Vector2(4, 9)) == null,
            "different-ID nearby egg must await the matching replay target");
    }
    static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }
    public static void Run() {
        var replay = Instance = new EtgMultiplayerPlugin();
        replay.SetEgg(replay.egg);
        CheckEggFinderDoesNotUseNeighbor();
        replay.SetEgg(replay.egg);
        Check(replay.Dispatch(17, EncodeBabyDragunJailAction(3, false)), "jail feed must replay");
        Check(replay.Dispatch(17, EncodeInvisibleBridgeGeneration(29)), "bridge must replay");
        Console.WriteLine("eaten={0} generation={1} opens={2}", replay.cage.eaten, replay.crossing.generation, replay.door.opens);
        Check(replay.cage.eaten == 3 && !replay.cage.released && replay.door.opens == 0, "feed must bypass neighbor");
        Check(replay.crossing.generation == 29, "bridge generation must bypass neighbor");
        replay.simple = new SimpleSecretRoomTrigger { id = 31 };
        replay.door = new InteractableDoorController { id = 40 };
        replay.complex = new ComplexSecretRoomTrigger { id = 50 };
        Check(replay.Dispatch(17, EncodeBabyDragunJailAction(4, true)) && replay.cage.released, "jail release");
        Check(replay.Dispatch(17, EncodeInvisibleBridgeGeneration(30)) && replay.crossing.generation == 0, "wrapped bridge generation");
        replay.cage = null;
        replay.crossing = null;
        Check(!replay.Dispatch(17, EncodeBabyDragunJailAction(0, false)), "missing jail must await retry");
        Check(!replay.Dispatch(17, EncodeInvisibleBridgeGeneration(1)), "missing bridge must await retry");
        Check(replay.simple.triggers == 0 && replay.door.opens == 0, "unrelated targets must stay idle");
        replay.simple = null;
        Check(replay.Dispatch(17, GungeonEggActionHatch), "egg action must replay");
        Check(replay.egg.hatches == 1 && replay.door.opens == 0, "egg replay must not open a nearby door");
        replay.SetEgg(null);
        Check(!replay.Dispatch(17, GungeonEggActionHatch) && replay.door.opens == 0, "missing egg must await retry");
        replay.simple = new SimpleSecretRoomTrigger { id = 31 };
        Check(replay.Dispatch(40, 0) && replay.door.opens == 1 && replay.simple.triggers == 0,
            "exact door outranks nearby simple switch fallback");
        Check(replay.Dispatch(31, 0) && replay.simple.triggers == 1 && replay.door.opens == 1,
            "exact simple switch remains first");
        Check(replay.Dispatch(50, 0) && replay.complex.triggers == 1 && replay.simple.triggers == 1 && replay.door.opens == 1,
            "exact complex trigger outranks nearby fallback types");
        Check(replay.Dispatch(99, 0) && replay.simple.triggers == 2 && replay.door.opens == 1 && replay.complex.triggers == 1,
            "missing ID preserves simple-switch position fallback");
        replay.simple = null;
        Check(replay.Dispatch(99, 0) && replay.door.opens == 2 && replay.complex.triggers == 1,
            "missing ID falls back to the door without a switch");
        replay.door = null;
        Check(replay.Dispatch(99, 0) && replay.complex.triggers == 2, "complex trigger is the last fallback");
        Console.WriteLine("PASS egg, jail and bridge bypass neighbor fallback; exact cross-type trap routing is retained");
    }
}
"@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5' -ErrorAction Stop
[EtgMultiplayerPlugin]::Run()
