# Compile the unmodified production helper and the checkpoint's actual lookup in memory.
$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../../..')
$product = [IO.File]::ReadAllText((Join-Path $root 'src/World/EtgMultiplayerRoomCapacity.cs'))
$scenario = [IO.File]::ReadAllText((Join-Path $PSScriptRoot '../../probes/FourPlayerScenario.cs'))
$routes = [regex]::Matches($scenario, '(?m)^\s*\+\s*" roomcap="\s*\+\s*(?<call>[\s\S]*?)\)\s*;\s*$')
if ($routes.Count -ne 1) { throw "Expected exactly one FourPlayerScenario roomcap expression; got $($routes.Count)." }
$route = $routes[0].Groups['call'].Value
if ($route -notmatch 'typeof\s*\(\s*EtgMultiplayerPlugin\s*\)\s*\.\s*Assembly\s*\.\s*GetType\s*\(') {
    throw 'Room capacity must resolve from the plugin assembly, not from the scenario assembly.'
}

$source = @"
using System;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using EtgMultiplayer;
$product
namespace EtgMultiplayer { public sealed class EtgMultiplayerPlugin {} }
public class PrototypeDungeonRoom { public enum RoomCategory { NORMAL, BOSS, SHOP } }
namespace Dungeonator
{
    public struct Dimensions { public int x, y; }
    public class Area { public PrototypeDungeonRoom.RoomCategory PrototypeRoomCategory; public Dimensions dimensions; }
    public class RoomHandler { public Area area; }
    public class DungeonData { public List<RoomHandler> rooms; }
}
public static class P3RoomCapacityTest
{
    private static int checks;
    private static void Check(bool ok, string label) {
        if (!ok) throw new InvalidOperationException(label);
        ++checks;
    }
    private static string Read(DungeonData data) {
        var gm = new { Dungeon = new { data = data } };
        return (string)($route);
    }
    private static RoomHandler Room(int x, int y, PrototypeDungeonRoom.RoomCategory category = PrototypeDungeonRoom.RoomCategory.NORMAL) {
        return new RoomHandler { area = new Area { PrototypeRoomCategory = category, dimensions = new Dimensions { x = x, y = y } } };
    }
    private static DungeonData Data(params RoomHandler[] rooms) {
        return new DungeonData { rooms = new List<RoomHandler>(rooms) };
    }
    private static void Expect(string label, string expected, DungeonData data) {
        string actual = Read(data);
        Check(actual == expected, label + ": expected [" + expected + "], got [" + actual + "]");
    }
    public static string Run() {
        checks = 0;
        Type helper = typeof(EtgMultiplayerPlugin).Assembly.GetType("EtgMultiplayer.RoomCapacity", true);
        Check(helper.IsNotPublic && !helper.IsNested && helper.IsAbstract && helper.IsSealed, "internal namespace-level static helper");
        MethodInfo method = helper.GetMethod("DescribeRoomCapacity", BindingFlags.Static | BindingFlags.NonPublic, null, new Type[] {typeof(DungeonData)}, null);
        Check(method != null && method.ReturnType == typeof(string), "static string method taking DungeonData");
        Expect("null data", "no data", null);
        Expect("null rooms", "no data", new DungeonData());
        Expect("empty", "medium+=0 mid=0 small=0", Data());
        Expect("ignored entries", "medium+=0 mid=0 small=0", Data(null, new RoomHandler(), Room(60, 60, PrototypeDungeonRoom.RoomCategory.BOSS), Room(1, 1, PrototypeDungeonRoom.RoomCategory.SHOP)));
        Expect("medium threshold", "medium+=1 mid=0 small=0", Data(Room(15, 11)));
        Expect("below medium height", "medium+=0 mid=1 small=0", Data(Room(15, 10)));
        Expect("below medium width", "medium+=0 mid=1 small=0", Data(Room(14, 11)));
        Expect("small upper bound", "medium+=0 mid=0 small=1", Data(Room(11, 60)));
        Expect("above small width", "medium+=0 mid=1 small=0", Data(Room(12, 11)));
        DungeonData mixed = Data(Room(20, 20), Room(6, 3), Room(15, 11), null, Room(11, 10), Room(12, 99), Room(2, 2));
        Expect("mixed", "medium+=2 mid=1 small=3", mixed);
        mixed.rooms.Reverse();
        Expect("reverse/repeat", "medium+=2 mid=1 small=3", mixed);
        Expect("independent counts", "medium+=0 mid=0 small=0", Data());
        var describe = (Func<DungeonData, string>)Delegate.CreateDelegate(typeof(Func<DungeonData, string>), method);
        for (int i = 0; i < 4096; ++i) describe(null);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 16384; ++i) describe(null);
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        Check(bytes == 0, "null data allocation: " + bytes);
        return "P3_ROOM_CAPACITY PASS: " + checks + "/" + checks + "; null-data 16384 calls=" + bytes + " B; C# 5 offline";
    }
}
"@
Add-Type -TypeDefinition $source -CompilerOptions '/langversion:5'
[P3RoomCapacityTest]::Run()
