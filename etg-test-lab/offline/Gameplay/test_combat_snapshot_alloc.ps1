# PowerShell 7. Compile just the real snapshot writers; no game or Steam dependencies.
function Resolve-EtgmSrc([string]$srcRoot, [string]$fileName) {
    $direct = Join-Path $srcRoot $fileName
    if (Test-Path -LiteralPath $direct -PathType Leaf) { return $direct }
    $found = @(Get-ChildItem -LiteralPath $srcRoot -File -Recurse -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($found.Count -ne 1) { throw "Expected one $fileName under $srcRoot, found $($found.Count)" }
    return $found[0].FullName
}

$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$file = 'EtgMultiplayerCombat.cs'
$old = git -C $repo show "3eddf52f:src/$file"
if ($LASTEXITCODE) { throw 'Missing baseline 3eddf52f' }
$new = Get-Content -Raw (Resolve-EtgmSrc (Join-Path $repo 'src') $file)

function Slice([string]$src, [string]$first, [string]$last) {
    $a = $src.IndexOf($first, [StringComparison]::Ordinal)
    if ($a -lt 0) { throw "Missing $first" }
    $b = $src.IndexOf($last, $a, [StringComparison]::Ordinal)
    if ($b -lt 0) { throw "Missing $last" }
    $src.Substring($a, $b - $a)
}

function Writer($src, $name) {
    "public class $name {"
    Slice $src 'private const int StatsRecordSize =' ';'
    ';'
    Slice $src 'private const int StatsIdentityOffset =' 'private const int StatsMaxHistoryRecords'
    Slice $src 'private sealed class PlayerRunStats' 'private sealed class DamageObservation'
    Slice $src 'private sealed class RoomLedgerShare' 'private sealed class RoomLedgerEntry'
    if ($name -eq 'After') {
        # Project the production-owned per-instance scratch without importing unrelated combat hooks.
        $storage = [regex]::Matches($src,'(?m)^\s*public readonly List<RoomLedgerShare> statsShareScratch = new List<RoomLedgerShare>\(\);\s*$')
        $holder = [regex]::Matches($src,'(?m)^\s*private readonly CombatState combatState = new CombatState\(\);\s*$')
        if ($storage.Count -ne 1 -or $holder.Count -ne 1) { throw 'Expected one real stats scratch field and its instance owner' }
        'private sealed class CombatState { ' + $storage[0].Value.Trim() + ' }'
        $holder[0].Value.Trim()
    }
    $start = if ($name -eq 'After') { '// Native byte order, like BitConverter' } else { 'private void WriteRunStatsRecord(' }
    Slice $src $start 'private static PlayerRunStats ReadRunStatsRecord('
    @'
    const byte MsgRunStats = 0x22, ProtocolRevision = 255;
    const uint Magic = 0x4D475445, statsRevision = 0xFE123456;
    const CompatPickupWireMap pickupWireMap = null;
    static string StatsWireEquipment(string text) { return text; }
    readonly PlayerRunStats stats = new PlayerRunStats();
    public void Setup(int n, string text)
    {
        stats.revision = uint.MaxValue;
        stats.damageDealt = BitConverter.Int64BitsToDouble(0x7ff8123456789abc);
        stats.damageTaken = -0.0;
        stats.participation = float.NegativeInfinity;
        stats.kills = int.MinValue;
        stats.deaths = -1;
        stats.revives = int.MaxValue;
        stats.departed = true;
        stats.retired = true;
        stats.participantId = new Guid("12345678-90ab-cdef-0123-456789abcdef");
        stats.cardResources = text;
        stats.cardItemsText = "1,23,456,7890,12345,67890,12345,67890,12345";
        stats.cardItems.Clear();
        for (int i = 0; i < n * 6; i++) stats.cardItems.Add(i * 65537 + 5);
        stats.rooms.Clear();
        for (int i = 0; i < n; i++)
            stats.rooms.Add(new RoomLedgerShare {
                room = "room" + i, wireRoom = i == 4 ? 0UL : i == 1 ? ulong.MaxValue : (ulong?)null,
                damage = i + 0.125, bossDamage = i == 2 ? double.MaxValue : -i * 1.25,
                kills = i, bosses = -i });
    }
    public void Encode(byte[] packet, int count, bool full, bool network)
    {
'@
    $header = Slice $src 'byte[] packet = new byte[12 + count * StatsRecordSize];' 'for (int i = 0; i < count; i++)'
    $header.Substring($header.IndexOf(';') + 1)
    @'
        for (int i = 0; i < count; i++)
            WriteRunStatsRecord(packet, 12 + i * StatsRecordSize, i, stats, network);
    }
    public void Bounds()
    {
        byte[] packet = new byte[StatsRecordSize];
        foreach (int offset in new int[] { -1, 1, int.MaxValue })
        {
            try { WriteRunStatsRecord(packet, offset, 1, stats); }
            catch (ArgumentException) { continue; }
            throw new Exception("accepted invalid offset");
        }
        foreach (byte b in packet) if (b != 0) throw new Exception("partial write");
        WriteRunStatsRecord(packet, 0, 1, stats);
    }
}
'@
}

$probe = @'
using System;
using System.Collections.Generic;
using System.Text;
#pragma warning disable 0649
class WireProtocol { public const int MaxInnerPayload = 1164; }
class CompatPickupWireMap {}
class CompatEquipmentRefs {
    public static int MapId(CompatPickupWireMap map, int id, bool send) { return id; }
}
public static class CombatProbe
{
    static long Measure(Action<byte[],int,bool,bool> encode, int count)
    {
        byte[] packet = new byte[12 + count * 268];
        for (int i = 0; i < 512; i++) encode(packet, count, true, true);
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 4096; i++) encode(packet, count, true, true);
        return GC.GetAllocatedBytesForCurrentThread() - start;
    }
    public static void Run()
    {
        Before a = new Before();
        After b = new After();
        b.Bounds();
        int cases = 0;
        foreach (int count in new int[] { 1, 2, 3, 4 })
        {
            foreach (int rooms in new int[] { 0, 1, 3, 4, 5, 9 })
            foreach (string text in new string[] { "", "资源", new string('x', 30) + "界" })
            foreach (bool net in new bool[] { false, true })
            foreach (bool full in new bool[] { false, true })
            {
                a.Setup(rooms, text);
                b.Setup(rooms, text);
                int end = 12 + count * 268;
                byte[] x = new byte[end + 16], y = new byte[end + 16];
                for (int i = 0; i < x.Length; i++) x[i] = y[i] = 0xA5;
                a.Encode(x, count, full, net);
                b.Encode(y, count, full, net);
                for (int i = 0; i < x.Length; i++)
                    if (x[i] != y[i] || (i >= end && y[i] != 0xA5))
                        throw new Exception("case " + cases + " byte " + i);
                cases++;
            }
            a.Setup(7, "资源");
            b.Setup(7, "资源");
            long before = Measure(a.Encode, count), after = Measure(b.Encode, count);
            Console.WriteLine("{0} records: {1} -> {2} B/packet", count, before / 4096.0, after / 4096.0);
            if (after >= before) throw new Exception("no allocation reduction");
        }
        Console.WriteLine("PASS: {0} byte comparisons, bounds, allocations", cases);
    }
}
'@
$before = Writer ($old -join [Environment]::NewLine) Before
$after = Writer $new After
Add-Type -TypeDefinition ((@($probe) + $before + $after) -join [Environment]::NewLine) -CompilerOptions '/langversion:5'
[CombatProbe]::Run()
