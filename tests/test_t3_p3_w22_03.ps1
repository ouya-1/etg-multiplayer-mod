param([switch] $BehaviorOnly, [switch] $IsolateConcurrentNetworking)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$source = Get-Content -LiteralPath (Join-Path $root 'src/World/MineCartSeats.cs') -Raw
$hostSource = Get-Content -LiteralPath (Join-Path $root 'src/World/EtgMultiplayerMineCart.cs') -Raw

function Require([bool] $condition, [string] $message) {
    if (-not $condition) { throw $message }
}

Require ($source -match 'internal sealed class MineCartSeatCoordinator' -and
    $source -notmatch 'partial class EtgMultiplayerPlugin') 'Seat allocation must leave the plugin partial.'
Require ($hostSource -match 'MineCartSeatsState : IMineCartSeatState' -and
    $hostSource -match 'Coordinator = new EtgMultiplayer.MineCartSeatCoordinator\(this\)' -and
    $hostSource -match 'FreezeCartIdentity\(cart, key, path\);\s+owner\.RegisterKeyedCart\(cart, key\);') 'Keep the original seat box and native tracking order.'

# Compile the production planning methods verbatim against controlled scene
# and host test doubles. Only Unity scene discovery and native spawn are faked.
$methodNames = @(
    'SessionPlayerCount', 'MineCartRoomKey', 'IsRoomPrototypePath', 'RoomHasMineCartFactory',
    'InsertSorted', 'SameKeys', 'JoinKeys', 'RoomHasInfiniteMinecartZone',
    'ObserveSeatCandidates', 'FreezeStableRooms', 'SpawnSeatSlots', 'SpawnSeatSlot',
    'SeatFailure', 'PickSeatStartNode', 'SeatNodeIsClear', 'RegisterSeatCollisionExceptions',
    'ClearMineCartSeats'
)
$methods = foreach ($name in $methodNames) {
    $match = [regex]::Match($source, "(?ms)^        (?:private|internal) (?:static )?[\w.]+ $name\([^\)]*\)\r?\n        \{.*?^        \}\r?$")
    Require $match.Success "Production fixture method missing: $name."
    $match.Value
}
$interface = [regex]::Match($hostSource, '(?ms)^    internal interface IMineCartSeatState\r?\n    \{.*?^    \}\r?$')
Require $interface.Success 'Seat state port is missing.'
$stateProperties = foreach ($property in [regex]::Matches($interface.Value, '(?m)^        (.+?) (\w+) \{ get;( set;)? \}')) {
    $type = $property.Groups[1].Value
    $name = $property.Groups[2].Value
    if ($property.Groups[3].Success) {
        "        public $type $name { get; set; }"
    } else {
        "        private readonly $type backing_$name = new $type(); public $type $name { get { return backing_$name; } }"
    }
}
$roomKind = [regex]::Match($source, 'private const byte MineCartSeatRoomKind = [^;]+;')
Require $roomKind.Success 'Seat room key family is missing.'
$fixture = @'
using System;
using System.Collections.Generic;
using System.Text;
using EtgMultiplayer;

namespace UnityEngine
{
    public class Object
    {
        public static T[] FindObjectsOfType<T>() { return Scene<T>.Members.ToArray(); }
    }
}

public static class Scene<T> { public static readonly List<T> Members = new List<T>(); }
public sealed class Dungeon {}
public sealed class MineCartFactory {}
public sealed class CartTurretController {}
public static class Mathf
{
    public static int Abs(int value) { return Math.Abs(value); }
    public static int Max(int a, int b) { return Math.Max(a, b); }
}
public struct IntVector2
{
    public readonly int x, y;
    public IntVector2(int x, int y) { this.x = x; this.y = y; }
    public static readonly IntVector2 NegOne = new IntVector2(-1, -1);
    public static bool operator ==(IntVector2 a, IntVector2 b) { return a.x == b.x && a.y == b.y; }
    public static bool operator !=(IntVector2 a, IntVector2 b) { return !(a == b); }
    public override bool Equals(object other) { return other is IntVector2 && this == (IntVector2)other; }
    public override int GetHashCode() { return x * 31 + y; }
}
public sealed class RuntimePrototypeRoomData { public readonly List<SerializedPath> paths = new List<SerializedPath>(); }
public sealed class PrototypeDungeonRoom { public readonly List<SerializedPath> paths = new List<SerializedPath>(); }
public sealed class RoomArea
{
    public IntVector2 basePosition;
    public RuntimePrototypeRoomData runtimePrototypeData = new RuntimePrototypeRoomData();
    public PrototypeDungeonRoom prototypeRoom = new PrototypeDungeonRoom();
}
public sealed class RoomHandler
{
    public readonly RoomArea area = new RoomArea();
    public bool Factory;
    public List<T> GetComponentsAbsoluteInRoom<T>() where T : class, new()
    {
        List<T> result = new List<T>();
        if (Factory && typeof(T) == typeof(MineCartFactory)) result.Add(new T());
        return result;
    }
}
public sealed class Position
{
    private readonly RoomHandler room;
    public Position(RoomHandler room) { this.room = room; }
    public RoomHandler GetAbsoluteRoom() { return room; }
}
public sealed class Transform
{
    public Position position;
    public Transform(RoomHandler room) { position = new Position(room); }
}
public sealed class InfiniteMinecartZone
{
    public Transform transform;
    public InfiniteMinecartZone(RoomHandler room) { transform = new Transform(room); }
}
public sealed class SerializedPath
{
    public sealed class Node { public IntVector2 position; }
    public readonly List<Node> nodes = new List<Node>();
}
public sealed class PathMover
{
    public SerializedPath Path;
    public int PathStartNode;
}
public sealed class SpeculativeRigidbody
{
    public readonly HashSet<SpeculativeRigidbody> Exceptions = new HashSet<SpeculativeRigidbody>();
    public void RegisterSpecificCollisionException(SpeculativeRigidbody other) { Exceptions.Add(other); }
}
public sealed class MineCartController
{
    public readonly Transform transform;
    public readonly PathMover Mover;
    public readonly SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public readonly int Key;
    public bool AlwaysMoving, ForceActive;
    public object carriedCargo;
    public MineCartController(RoomHandler room, SerializedPath path, int start, int key)
    {
        transform = new Transform(room);
        Mover = new PathMover { Path = path, PathStartNode = start };
        Key = key;
    }
    public T GetComponent<T>() where T : class { return Mover as T; }
}

namespace EtgMultiplayer
{
__INTERFACE__

    internal sealed class FakeSeatState : IMineCartSeatState
    {
__PROPERTIES__
    }

    internal sealed class EtgMultiplayerPlugin
    {
        internal bool IsClient;
        internal int RemoteCount, Assigned;
        internal readonly Dictionary<int, MineCartController> Carts = new Dictionary<int, MineCartController>();
        internal readonly List<int> Managed = new List<int>();
        internal readonly List<int> SpawnStarts = new List<int>();
        internal readonly List<int> NativeTracking = new List<int>();
        internal int NextExtra = 100;

        internal struct MineCartSeatPort
        {
            internal readonly EtgMultiplayerPlugin Owner;
            internal MineCartSeatPort(EtgMultiplayerPlugin owner) { Owner = owner; }
            internal bool IsClient { get { return Owner.IsClient; } }
            internal int RemoteCount { get { return Owner.RemoteCount; } }
            internal int CountAssigned() { return Owner.Assigned; }
            internal List<int> Managed { get { return Owner.Managed; } }
            internal bool Keyed(MineCartController cart) { return cart.Key > 0; }
            internal int Key(MineCartController cart) { return cart.Key; }
            internal void Track(MineCartController cart, int key, SerializedPath path)
            {
                if (path != cart.Mover.Path) throw new InvalidOperationException("Native tracking changed path identity.");
                Owner.Carts[key] = cart;
                Owner.NativeTracking.Add(key);
            }
            internal MineCartController CachedCart(int key, out PathMover mover)
            {
                MineCartController cart;
                Owner.Carts.TryGetValue(key, out cart);
                mover = cart == null ? null : cart.Mover;
                return cart;
            }
            internal MineCartController CachedCart(int key) { PathMover mover; return CachedCart(key, out mover); }
            internal void LogBoth(string text) {}
            internal void CartLog(string channel, string text) {}
        }
    }

    public sealed class MineCartSeatScenario
    {
        private readonly FakeSeatState state = new FakeSeatState();
        __ROOM_KIND__
        private const int MineCartSeatPairLimit = 16;

__METHODS__

        // Native Unity prefab instantiation is an engine boundary, not part of this planning projection.
        private MineCartController SpawnSeatCart(EtgMultiplayerPlugin.MineCartSeatPort port, RoomHandler room, PathMover baseMover, int start)
        {
            port.Owner.SpawnStarts.Add(start);
            MineCartController cart = new MineCartController(room, baseMover.Path, start, port.Owner.NextExtra++);
            port.Track(cart, cart.Key, baseMover.Path);
            return cart;
        }

        private static void Check(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }
        private static RoomHandler Room(int x, SerializedPath path)
        {
            RoomHandler room = new RoomHandler();
            room.area.basePosition = new IntVector2(x, 5);
            room.area.runtimePrototypeData.paths.Add(path);
            return room;
        }
        public static void Run()
        {
            MineCartSeatScenario a = new MineCartSeatScenario();
            MineCartSeatScenario b = new MineCartSeatScenario();
            EtgMultiplayerPlugin first = new EtgMultiplayerPlugin { Assigned = 3 };
            EtgMultiplayerPlugin second = new EtgMultiplayerPlugin { IsClient = true, Assigned = 9, RemoteCount = 1 };
            EtgMultiplayerPlugin.MineCartSeatPort ap = new EtgMultiplayerPlugin.MineCartSeatPort(first);
            EtgMultiplayerPlugin.MineCartSeatPort bp = new EtgMultiplayerPlugin.MineCartSeatPort(second);
            Check(SessionPlayerCount(ap) == 4 && SessionPlayerCount(bp) == 2, "Roster sources diverged.");
            second.RemoteCount = 0;
            Check(SessionPlayerCount(bp) == 1, "Local player should count with an empty remote roster.");

            SerializedPath path = new SerializedPath();
            for (int x = 0; x < 8; x++) path.nodes.Add(new SerializedPath.Node { position = new IntVector2(x, 0) });
            RoomHandler ordinary = Room(1, path);
            RoomHandler factory = Room(2, path);
            factory.Factory = true;
            RoomHandler infinite = Room(3, path);
            int roomKey = MineCartRoomKey(ordinary);
            MineCartController nativeTwo = new MineCartController(ordinary, path, 2, 202);
            MineCartController nativeOne = new MineCartController(ordinary, path, 0, 201);
            Scene<InfiniteMinecartZone>.Members.Add(new InfiniteMinecartZone(infinite));
            Scene<MineCartController>.Members.AddRange(new MineCartController[] {
                nativeTwo, nativeOne, nativeTwo, new MineCartController(factory, path, 0, 401),
                new MineCartController(infinite, path, 0, 501)
            });
            a.ObserveSeatCandidates(ap);
            a.FreezeStableRooms(ap);
            Check(a.state.Observed.Count == 1 && !first.Carts.ContainsKey(401) && !first.Carts.ContainsKey(501), "Factory or infinite zone was eligible.");
            Check(a.state.PendingKeys[roomKey].Count == 2 && a.state.PendingKeys[roomKey][0] == 201
                && a.state.PendingKeys[roomKey][1] == 202 && a.state.NativeKeys.Count == 0, "Duplicate/unsorted observation or premature freeze.");

            Scene<MineCartController>.Members.Remove(nativeOne);
            a.ObserveSeatCandidates(ap);
            a.FreezeStableRooms(ap);
            Check(a.state.NativeKeys.Count == 0 && a.state.PendingKeys[roomKey].Count == 1, "Changed roster froze prematurely.");
            Scene<MineCartController>.Members.Add(nativeOne);
            a.ObserveSeatCandidates(ap);
            a.FreezeStableRooms(ap);
            Check(a.state.NativeKeys.Count == 0, "Changed roster froze on return.");
            a.ObserveSeatCandidates(ap);
            a.FreezeStableRooms(ap);
            Check(a.state.NativeKeys[roomKey].Count == 2 && a.state.PendingKeys.Count == 0
                && a.state.NativeStarts[roomKey][0] == 0 && a.state.NativeStarts[roomKey][1] == 2, "Stable native keys/starts were not aligned.");

            a.SpawnSeatSlots(ap, roomKey, a.state.NativeKeys[roomKey], 2);
            a.SpawnSeatSlots(ap, roomKey, a.state.NativeKeys[roomKey], 2);
            Check(first.SpawnStarts.Count == 2 && first.SpawnStarts[0] == 4 && first.SpawnStarts[1] == 6, "Occupied or duplicate slot was allocated.");
            List<IntVector2> full = new List<IntVector2>();
            for (int i = 0; i < path.nodes.Count; i++) full.Add(path.nodes[i].position);
            Check(PickSeatStartNode(path, 0, 1, full) == -1, "Fully occupied path accepted another start.");
            a.RegisterSeatCollisionExceptions(ap);
            Check(a.state.PairRegistrations == 6 && nativeOne.specRigidbody.Exceptions.Contains(nativeTwo.specRigidbody)
                && nativeTwo.specRigidbody.Exceptions.Contains(nativeOne.specRigidbody), "Collision exemptions are not room-scoped and bidirectional.");

            b.ObserveSeatCandidates(bp);
            b.FreezeStableRooms(bp);
            Check(b.state.NativeKeys.Count == 0 && b.state.SlotStarts.Count == 0 && b.state.PendingKeys.ContainsKey(roomKey), "A fresh coordinator inherited another instance's seats.");
            first.Managed.Add(201);
            a.state.Ridden.Add(201);
            a.state.PairsSignature = 5;
            a.state.FloorSettled = true;
            a.state.SettledDungeon = new Dungeon();
            a.ClearMineCartSeats(ap);
            a.ClearMineCartSeats(ap);
            Check(a.state.NativeKeys.Count == 0 && a.state.NativeStarts.Count == 0 && a.state.NativeCells.Count == 0
                && a.state.SlotStarts.Count == 0 && a.state.SlotCells.Count == 0 && a.state.RoomExtras.Count == 0
                && a.state.PendingKeys.Count == 0 && a.state.Observed.Count == 0 && a.state.Ridden.Count == 0
                && a.state.InfiniteRooms.Count == 0 && !a.state.InfiniteRoomsScanned && a.state.UsedCells.Count == 0
                && a.state.Bodies.Count == 0 && first.Managed.Count == 0 && !a.state.FloorSettled
                && a.state.PairsSignature == 0 && a.state.SettledDungeon == null, "Repeated clear retained room or floor state.");
            Check(b.state.PendingKeys.ContainsKey(roomKey) && b.state.InfiniteRooms.Contains(infinite), "One instance cleared another instance's state.");
        }
    }
}
'@
$fixture = $fixture.Replace('__INTERFACE__', $interface.Value).Replace('__PROPERTIES__', ($stateProperties -join "`n")).
    Replace('__ROOM_KIND__', $roomKind.Value).Replace('__METHODS__', ($methods -join "`n"))
Add-Type -TypeDefinition $fixture -CompilerOptions '-langversion:5'
[EtgMultiplayer.MineCartSeatScenario]::Run()
Write-Host 'PASS: C# 5 projected seat allocation, duplicate sightings, occupied starts, excluded rooms, collision exemptions, repeated floor clear, and independent instances.'
if ($BehaviorOnly) { return }

# Compile the product using the project's checked build reference list from the
# current worktree. Roslyn checks the full C# 5 compilation in memory; do not
# deploy, launch the game, or write a product assembly.
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$rsp = Join-Path $root 'build/product-compile.rsp'
Require (Test-Path -LiteralPath $rsp) 'The local product compiler response file is missing.'
$references = [System.Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
$trees = [System.Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
$parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::new([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
foreach ($line in Get-Content -LiteralPath $rsp) {
    $arg = $line.Trim('"')
    if ($arg -match '^-r:(.*)$') {
        $references.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($Matches[1]))
    } elseif ($arg -match '\.cs$') {
        Require ($arg.StartsWith($root, [StringComparison]::OrdinalIgnoreCase)) 'Compiler source lies outside the assigned worktree.'
        $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
            [IO.File]::ReadAllText($arg), $parse, $arg))
    }
}
Require ($trees.Count -gt 2 -and $references.Count -gt 2) 'Product compile inputs not found.'
$opts = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
$opts = $opts.WithAllowUnsafe($true)
$compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('MineCartSeatCompileCheck', $trees, $references, $opts)
$errors = @($compilation.GetDiagnostics() | Where-Object Severity -eq 'Error')
if ($errors.Count -gt 0 -and $IsolateConcurrentNetworking) {
    $isolated = @(
        (Join-Path $root 'src/Networking/EtgMultiplayerModReceivePump.cs'),
        (Join-Path $root 'src/Networking/EtgMultiplayerChallengeRoomTransport.cs')
    )
    $unexpected = @($errors | Where-Object {
        $_.Location.SourceTree.FilePath -notin $isolated -or
        $_.Id -notin @('CS0246','CS0539','CS0535','CS0103')
    })
    if ($unexpected.Count -eq 0) {
        Write-Host 'Full worktree build blocked by concurrent networking edits; rerunning with those two files at HEAD in memory only.'
        foreach ($path in $isolated) {
            $relative = $path.Substring($root.Length + 1).Replace('\','/')
            $original = @(& git -C $root show "HEAD:$relative") -join [Environment]::NewLine
            Require ($LASTEXITCODE -eq 0 -and [bool]$original) "Could not read baseline $relative."
            $oldTree = $compilation.SyntaxTrees | Where-Object FilePath -eq $path | Select-Object -First 1
            $newTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($original, $parse, $oldTree.FilePath)
            $compilation = $compilation.ReplaceSyntaxTree($oldTree, $newTree)
        }
        $errors = @($compilation.GetDiagnostics() | Where-Object Severity -eq 'Error')
    }
}

if ($errors.Count -gt 0) {
    $errors | Select-Object -First 35 | ForEach-Object { Write-Host $_.ToString() }
    throw "C# 5 product compile failed with $($errors.Count) errors."
}
Write-Host 'PASS: in-memory C# 5 product compile.'

