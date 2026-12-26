using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
#requires -Version 7.0
$ErrorActionPreference = 'Stop'

$src = Join-Path $PSScriptRoot '../../../src'
$path = Join-Path $src 'World/EtgMultiplayerDoorLock.cs'
$tree = [CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path)).GetRoot()
$methods = @($tree.DescendantNodes() | Where-Object {
    $_ -is [MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'TryInterceptDoorInteract'
})
if ($methods.Count -ne 1) { throw 'Expected one TryInterceptDoorInteract method' }
$method = $methods[0].ToString()

$fixture = @"
using System;
using System.Collections.Generic;
namespace EtgMultiplayer {
struct Vector2 { public float x,y; }
class Consumables { public int KeyBullets; public bool InfiniteKeys; }
class PlayerController { public Consumables carriedConsumables = new Consumables(); }
static class DoorLockWire {
    public const byte ClassDoorController=1, LockModeNormal=0, WantKey=1, StateLocked=0, StateUnlocked=1;
}
class DoorLockState { public int doorLockStateDuplicates; }
public class EtgMultiplayerPlugin {
    bool IsClient;
    bool sharedOpen;
    int openCalls, requestCalls, unlockPublishes, doorLockUnlocksApplied;
    readonly DoorLockState doorLockState = new DoorLockState();
    readonly Dictionary<int,byte> doorStateById = new Dictionary<int,byte>();
    int DoorIdFor(byte doorClass, byte lockMode, Vector2 position) { return 42; }
    bool IsSharedKeyEntranceLock(object target) { return false; }
    void SendDoorLockRequest(byte doorClass, byte lockMode, byte want, int id, Vector2 position) { requestCalls++; }
    bool TryOpenSharedKeyLock(object target, int slot, int id) { openCalls++; return sharedOpen; }
    void PublishDoorState(byte doorClass, byte lockMode, byte state, int id, Vector2 position,
        byte unlockedBy, uint txn, int actorSlot) { unlockPublishes++; }
    $method
    static int failures;
    static void Check(bool value, string reason) { if (!value) { failures++; Console.Error.WriteLine(reason); } }
    public static void Run() {
        EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
        PlayerController player = new PlayerController();
        player.carriedConsumables.KeyBullets = 1;
        bool native = host.TryInterceptDoorInteract(DoorLockWire.ClassDoorController,
            DoorLockWire.LockModeNormal, new Vector2(), player, new object());
        Check(native, "host shared-key failure must run native Interact");
        Check(host.openCalls == 1 && host.requestCalls == 0 && host.unlockPublishes == 0,
            "failed shared-key reservation must not publish or send");

        host = new EtgMultiplayerPlugin();
        host.sharedOpen = true;
        native = host.TryInterceptDoorInteract(DoorLockWire.ClassDoorController,
            DoorLockWire.LockModeNormal, new Vector2(), player, new object());
        Check(!native, "successful host shared-key open must consume the native call");
        Check(host.openCalls == 1 && host.unlockPublishes == 1,
            "successful shared-key open must publish once");

        EtgMultiplayerPlugin client = new EtgMultiplayerPlugin();
        client.IsClient = true;
        native = client.TryInterceptDoorInteract(DoorLockWire.ClassDoorController,
            DoorLockWire.LockModeNormal, new Vector2(), player, new object());
        Check(!native && client.requestCalls == 1 && client.openCalls == 0,
            "client must send the request and skip native Interact");
        if (failures != 0) throw new Exception("Q shared door fallback failures=" + failures);
        Console.WriteLine("PASS shared door fallback, host failure native path, host success authority, client request path");
    }
}
}
"@

$usings = [regex]::Matches($method, '(?m)^using [^;]+;') | ForEach-Object Value
$fixture = ($usings + $fixture) -join [Environment]::NewLine
Add-Type -TypeDefinition $fixture -CompilerOptions '/langversion:5','/nowarn:0649,0414'
[EtgMultiplayer.EtgMultiplayerPlugin]::Run()
