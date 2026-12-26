using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
#requires -Version 7
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path "$PSScriptRoot/../../..").Path
$source = [IO.File]::ReadAllText((Join-Path $root 'src/World/EtgMultiplayerEnvironmentReplayViews.cs'))
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$tree = [CSharpSyntaxTree]::ParseText($source).GetRoot()
$type = $tree.DescendantNodes() | Where-Object { $_ -is [ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' }
$method = $type.Members | Where-Object { $_ -is [MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'TryReplayEnvironmentState' }
$trap = $method.Body.Statements | Where-Object { [string]$_.Condition -eq 'kind == EnvironmentTrap' }
$route = ($trap.Statement.Statements | Where-Object {
    $_.ToString() -cmatch '\b(?:Find|Apply)(?:GungeonEgg|InteractableDoor|SimpleSecretSwitch|ComplexSecretTrigger)\s*\('
}) -join "`n"
$rules = [IO.File]::ReadAllText((Join-Path $root 'src/World/EtgMultiplayerTrapAndFuseRules.cs'))
$code = @"
$rules
class Vector2 { public float x,y; public Vector2(float left,float top) { x=left; y=top; } }
class GungeonEggItem { public int hatches; }
class InteractableDoorController { public int opens; }
class SimpleSecretRoomTrigger { public int triggers; }
class ComplexSecretRoomTrigger { public int triggers; }
public class Replay {
    const int EnvironmentFlipDirectionOffset = 26;
    const byte GungeonEggActionHatch = EtgMultiplayer.TrapAndFuseRules.GungeonEggActionHatch;
    GungeonEggItem egg = new GungeonEggItem();
    InteractableDoorController door = new InteractableDoorController();
    SimpleSecretRoomTrigger simple;
    ComplexSecretRoomTrigger complex;
    GungeonEggItem FindGungeonEgg(int id, Vector2 position) { return egg; }
    InteractableDoorController FindInteractableDoor(int id, Vector2 position) { return door; }
    SimpleSecretRoomTrigger FindSimpleSecretSwitch(int id, Vector2 position) { return simple; }
    ComplexSecretRoomTrigger FindComplexSecretTrigger(int id, Vector2 position) { return complex; }
    bool TryReplayGungeonEggHatch(GungeonEggItem target) { target.hatches++; return true; }
    bool ApplyInteractableDoor(InteractableDoorController target) { target.opens++; return true; }
    bool ApplySimpleSecretSwitch(SimpleSecretRoomTrigger target) { target.triggers++; return true; }
    bool ApplyComplexSecretTrigger(ComplexSecretRoomTrigger target) { target.triggers++; return true; }
    bool Dispatch(byte action) {
        int id = 17;
        Vector2 position = new Vector2(4, 9);
        byte[] packet = new byte[40];
        packet[EnvironmentFlipDirectionOffset] = action;
        $route
        return false;
    }
    static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }
    public static void Run() {
        var replay = new Replay();
        Check(replay.Dispatch(GungeonEggActionHatch), "egg action must replay");
        Check(replay.egg.hatches == 1 && replay.door.opens == 0, "egg replay must not open a nearby door");
        replay.egg = null;
        Check(!replay.Dispatch(GungeonEggActionHatch) && replay.door.opens == 0, "missing egg must await retry");
        Check(replay.Dispatch(0), "ordinary door action must replay");
        Check(replay.door.opens == 1, "ordinary door route must remain available");
        replay.simple = new SimpleSecretRoomTrigger();
        Check(replay.Dispatch(0) && replay.simple.triggers == 1 && replay.door.opens == 1, "simple secret route");
        replay.simple = null;
        replay.door = null;
        replay.complex = new ComplexSecretRoomTrigger();
        Check(replay.Dispatch(0) && replay.complex.triggers == 1, "complex secret route");
        Console.WriteLine("PASS egg hatch and missing egg retry bypass door fallback; ordinary door and secrets replay");
    }
}
"@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5' -ErrorAction Stop
[Replay]::Run()
