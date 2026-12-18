#requires -Version 7.0
function Resolve-EtgmSrc([string]$Root, [string]$FileName) {
    $dir = Join-Path $Root 'src'
    $hits = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $FileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $FileName })
    if ($hits.Count -ne 1) { throw "Expected one $FileName under $dir, found $($hits.Count)" }
    return $hits[0].FullName
}

$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
$file = 'EtgMultiplayerChallengeRoomWire.cs'
$old = (git -C $root show "273e062c:src/$file") -join "`n"
if ($LASTEXITCODE -ne 0) { throw 'Missing baseline' }
$new = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc $root $file)
if ([regex]::Matches($old, 'BitConverter\.GetBytes').Count -ne 17 -or
    $new -match 'BitConverter\.GetBytes') { throw 'Unexpected GetBytes count' }

# Shared stand-ins isolate the encoder; these are not production protocol constants.
$common = @'
using System;
using System.Collections.Generic;
internal static class WireProtocol {
    internal const uint Magic = 0xf1234567;
    internal const int MaxInnerPayload = 1024;
}
internal struct PacketSlice {
    readonly byte[] data;
    internal PacketSlice(byte[] p) { data = p; }
    internal int Length { get { return data.Length; } }
    internal byte this[int i] { get { return data[i]; } }
    internal uint ReadUInt32(int i) { return BitConverter.ToUInt32(data,i); }
    internal int ReadInt32(int i) { return BitConverter.ToInt32(data,i); }
    internal ushort ReadUInt16(int i) { return BitConverter.ToUInt16(data,i); }
    internal float ReadSingle(int i) { return BitConverter.ToSingle(data,i); }
}
'@
$fixture = @'
internal static class Fixture {
    internal static Func<byte[]> Snapshot(int count, int mods, int zones, float progress) {
        var groups = new List<EtgMultiplayer.ChallengeRoomWire.GroupRecord>();
        for (int i = 0; i < count; i++) {
            var g = new EtgMultiplayer.ChallengeRoomWire.GroupRecord {
                Room = int.MinValue + i, Generation = uint.MaxValue, Mode = 3,
                Modifiers = new ushort[mods], ZoneProgress = progress,
                ZonePositions = new EtgMultiplayer.ChallengeRoomWire.Vector2Record[zones],
                ZoneOccupied = new bool[zones]
            };
            for (int j = 0; j < mods; j++) g.Modifiers[j] = (ushort)(65535-j);
            for (int j = 0; j < zones; j++) {
                g.ZonePositions[j] = new EtgMultiplayer.ChallengeRoomWire.Vector2Record(-j-0.25f, float.MaxValue);
                g.ZoneOccupied[j] = j % 2 == 0;
            }
            groups.Add(g);
        }
        return () => EtgMultiplayer.ChallengeRoomWire.WriteSnapshot(0x81234567, 3, groups);
    }
    internal static Func<byte[]> Event(byte kind, float x, float y, int target) {
        return () => EtgMultiplayer.ChallengeRoomWire.WriteEvent(kind, -123, uint.MaxValue, 0, 65535, x, y, target);
    }
}
'@
$check = @'
public static class ChallengeWireTest {
    static long Measure(Func<byte[]> write) {
        for (int i = 0; i < 1000; i++) write();
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 10000; i++) write();
        return (GC.GetAllocatedBytesForCurrentThread() - start) / 10000;
    }
    static void Check(string name, Func<byte[]> before, Func<byte[]> after, bool valid, bool measure) {
        byte[] a = before(), b = after(), c = after();
        if (a.Length != b.Length || a.Length != c.Length || ReferenceEquals(b,c))
            throw new Exception(name + ": length or alias");
        for (int i = 0; i < a.Length; i++)
            if (a[i] != b[i] || a[i] != c[i]) throw new Exception(name + ": offset " + i);
        if (Old.EtgMultiplayer.ChallengeRoomWire.IsValid(a) != valid ||
            New.EtgMultiplayer.ChallengeRoomWire.IsValid(b) != valid)
            throw new Exception(name + ": validity");
        if (measure) {
            long x = Measure(before), y = Measure(after);
            Console.WriteLine("{0} length={1} bytes/op {2} -> {3}", name, a.Length, x, y);
            if (y >= x) throw new Exception(name + ": allocation");
        }
    }
    static void Snap(int n, int m, int z, float p, bool valid) {
        Check("snapshot " + n + "/" + m + "/" + z, Old.Fixture.Snapshot(n,m,z,p),
              New.Fixture.Snapshot(n,m,z,p), valid, valid);
    }
    static void Event(byte k, float x, float y, int t, bool valid) {
        Check("event " + k, Old.Fixture.Event(k,x,y,t), New.Fixture.Event(k,x,y,t), valid, valid);
    }
    public static void Run() {
        float nan = BitConverter.ToSingle(BitConverter.GetBytes(0xffc01234u),0);
        Event(1,-0.0f,float.MinValue,int.MinValue,true);
        Event(4,float.Epsilon,float.MaxValue,0,true);
        Event(2,nan,0,0,false);
        Event(3,0,float.PositiveInfinity,0,false);
        Event(4,0,1,-1,false);
        Event(5,0,1,0,false);
        Snap(0,0,0,0,true);
        Snap(1,0,0,-0.0f,true);
        Snap(2,3,2,0.25f,true);
        Snap(4,26,11,1,true);
        Snap(5,0,0,0,false);
        Snap(1,27,0,0,false);
        Snap(1,0,12,0,false);
        Snap(1,0,0,nan,false);
        Snap(1,0,1,float.NegativeInfinity,false);
    }
}
'@
Add-Type -CompilerOptions '/langversion:5' -TypeDefinition @"
$common
namespace Old {
$old
$fixture
}
namespace New {
$new
$fixture
}
$check
"@
[ChallengeWireTest]::Run()
'PASS: 15 packet comparisons; GetBytes 17 -> 0'
