# Run offline with PowerShell 7. Compile only the wire class, not the game.
function Resolve-EtgmSrc([string]$Root, [string]$FileName) {
    $dir = Join-Path $Root 'src'
    $hits = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $FileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $FileName })
    if ($hits.Count -ne 1) { throw "Expected one $FileName under $dir, found $($hits.Count)" }
    return $hits[0].FullName
}

$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
$file = 'EtgMultiplayerChallengeFriendlyFire.cs'
$old = (git -C $root show "273e062c:src/$file") -join [Environment]::NewLine
if ($LASTEXITCODE) { throw 'Missing baseline 273e062c' }
$new = Get-Content -LiteralPath (Resolve-EtgmSrc $root $file) -Raw
if ([regex]::Matches($old, 'BitConverter\.GetBytes').Count -ne 24 -or
    $new.Contains('BitConverter.GetBytes')) { throw 'Expected 24 -> 0 temporary arrays' }

function Section($source, $start, $end) {
    $i = $source.IndexOf($start, [StringComparison]::Ordinal)
    $j = $source.IndexOf($end, $i, [StringComparison]::Ordinal)
    return $source.Substring($i, $j - $i)
}
# Share Event between encoders. Exclude PacketSlice-dependent completeness checks.
$stop = 'internal static bool IsComplete('
$wire = Section $new 'internal static class ChallengeFriendlyFireWire' $stop
$reference = (Section $old 'internal static byte[] Build(' $stop).Replace('Build(', 'Baseline(')
$reader = Section $new 'internal static bool TryRead(' 'internal static class ChallengeFriendlyFireRules'
$test = @'
public static class ChallengeWireTest
{
    const uint Magic = 0x89ABCDEFu;

    static void Check(W.Event e, bool valid)
    {
        byte[] expected = W.Baseline(Magic, 255, e);
        byte[] actual = W.Build(Magic, 255, e);
        int length = Encoding.UTF8.GetByteCount(e.Source.FireGoop ?? "");
        if (actual.Length != 108 + length || actual.Length != expected.Length ||
            actual[39] != (byte)length) throw new Exception("Length");
        byte[] next = W.Build(~Magic, 0, new W.Event());
        if (ReferenceEquals(actual, next)) throw new Exception("Shared buffer");
        for (int i = 0; i < actual.Length; i++)
            if (actual[i] != expected[i]) throw new Exception("Mismatch at " + i);
        W.Event read;
        if (length <= 255 && W.TryRead(actual, out read) != valid)
            throw new Exception("Unexpected admission");
    }

    static long Measure(W.Event e, bool baseline)
    {
        const int Count = 50000;
        byte[] last = null;
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < Count; i++)
            last = baseline ? W.Baseline(Magic, 255, e) : W.Build(Magic, 255, e);
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        GC.KeepAlive(last);
        return bytes;
    }

    public static string Run()
    {
        W.Event e = new W.Event {
            OwnerSlot = 3, Kind = W.Arm, Room = int.MinValue, Generation = uint.MaxValue,
            ShotId = 0x80000000u, Damage = 1000000f, VictimSlot = 2, Flags = 7,
            DamageTypes = 255, HitIndex = 0xFE012345u,
            Source = new W.ShotData {
                Template = ushort.MaxValue, Module = 253, Variant = 252, Kind = 1,
                Effects = 7, FireSource = 2, Flip = 3, Force = float.MinValue,
                VelocityX = float.MaxValue, VelocityY = float.Epsilon,
                KnockbackX = -0.0f, KnockbackY = -1.25f, Angle = 360f,
                SpeedChance = .25f, FireChance = .5f, MotionX = 4f, MotionY = -5f
            },
            ContactX = -6f, ContactY = 7f, ShotX = 8f, ShotY = 9f, ShotZ = 10f,
            CenterX = 11f, CenterY = -12f
        };
        foreach (string s in new string[] { null, "", "火🔥", new string('a',255), new string('b',256) }) {
            e.Source.FireGoop = s;
            Check(e, true);
        }
        e.Source.FireGoop = "fire";
        e.Source.Template = 0xABCD;
        e.Room = int.MaxValue;
        Check(e, true);
        W.Event bad = e;
        bad.Generation = 0;
        Check(bad, false);
        bad = e;
        bad.CenterY = BitConverter.ToSingle(BitConverter.GetBytes(0xFFC01234u), 0);
        Check(bad, false);
        foreach (float f in new float[] { 0f, -1f, 1000001f, float.NaN, float.PositiveInfinity, float.NegativeInfinity }) {
            bad = e;
            bad.Damage = f;
            Check(bad, false);
        }
        Check(new W.Event(), false);
        Measure(e, true);
        Measure(e, false);
        long oldBytes = Measure(e, true);
        long newBytes = Measure(e, false);
        if (newBytes >= oldBytes) throw new Exception("No allocation reduction");
        return String.Format("PASS 50000 builds: {0} -> {1} bytes ({2} -> {3} B/build)",
            oldBytes, newBytes, oldBytes / 50000.0, newBytes / 50000.0);
    }
}
'@
Add-Type -CompilerOptions '/langversion:5' -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
using System.Text;
using W = ChallengeFriendlyFireWire;
$wire
$reference
$reader
$test
"@
[ChallengeWireTest]::Run()
