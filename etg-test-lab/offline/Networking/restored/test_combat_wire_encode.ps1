#requires -Version 7
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
$sourceDir = Join-Path $root 'src'
$sourceFiles = @(Get-ChildItem -LiteralPath $sourceDir -Recurse -File -Force)
function Resolve-CurrentSource([string]$leaf) {
    $found = $sourceFiles.Where({ $_.Name -ieq $leaf })
    if ($found.Count -ne 1) { throw "Expected one $leaf under $sourceDir, found $($found.Count)" }
    $found[0].FullName
}
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$out = New-Item -ItemType Directory -Path (Join-Path ([IO.Path]::GetTempPath()) ('combat-encode-' + [guid]::NewGuid()))
$source = Join-Path $out.FullName 'Compare.cs'
$exe = Join-Path $out.FullName 'Compare.exe'
$code = @'
using System;
using System.Collections.Generic;
using System.Linq;
using Old = Before.EtgMultiplayer;
using New = After.EtgMultiplayer;

static class Probe
{
    static int calls;
    internal static byte[] GetBytes(short v) { calls++; return BitConverter.GetBytes(v); }
    internal static byte[] GetBytes(ushort v) { calls++; return BitConverter.GetBytes(v); }
    internal static byte[] GetBytes(int v) { calls++; return BitConverter.GetBytes(v); }
    internal static byte[] GetBytes(uint v) { calls++; return BitConverter.GetBytes(v); }
    internal static byte[] GetBytes(float v) { calls++; return BitConverter.GetBytes(v); }

    static void Check(string name, int expected, Func<byte[]> baseline, Func<byte[]> candidate,
        Func<byte[], byte, bool> oldValid, Func<byte[], byte, bool> newValid, bool valid = true)
    {
        calls = 0;
        byte[] left = baseline();
        int before = calls;
        calls = 0;
        byte[] right = candidate();
        if (before != expected || calls != 0 || left == null || right == null || !left.SequenceEqual(right)
            || oldValid(right, 255) != valid || newValid(left, 255) != valid)
            throw new Exception(name + " wire or GetBytes mismatch: " + before + " -> " + calls);
    }

    static void Main()
    {
        const uint seq = 0x89abcdefu;
        Check("intent", 5,
            () => Old.GhostShotWire.BuildIntent(255, new Old.GhostShotIntent { Episode = int.MaxValue, RequestSequence = seq, Angle = -35.5f }),
            () => New.GhostShotWire.BuildIntent(255, new New.GhostShotIntent { Episode = int.MaxValue, RequestSequence = seq, Angle = -35.5f }),
            Old.GhostShotWire.ValidateShape, New.GhostShotWire.ValidateShape);
        var a = new List<Old.GhostShotFrame>();
        var b = new List<New.GhostShotFrame>();
        for (int i = 0; i <= 33; i++)
        {
            Check("state " + i, 3 + 7 * i,
                () => Old.GhostShotWire.BuildState(255, seq, a),
                () => New.GhostShotWire.BuildState(255, seq, b),
                Old.GhostShotWire.ValidateShape, New.GhostShotWire.ValidateShape, i >= 1 && i <= 32);
            a.Add(new Old.GhostShotFrame { Id = seq + (uint)i, Slot = i % 4, Episode = i + 1,
                RequestSequence = uint.MaxValue, X = -i, Y = i + 0.25f, Angle = -0.0f, Age = 1.5f });
            b.Add(new New.GhostShotFrame { Id = seq + (uint)i, Slot = i % 4, Episode = i + 1,
                RequestSequence = uint.MaxValue, X = -i, Y = i + 0.25f, Angle = -0.0f, Age = 1.5f });
        }
        Check("end", 6,
            () => Old.GhostShotWire.BuildEnd(255, new Old.GhostShotTerminal { SampleSequence = seq, Id = 9, Slot = 3, Outcome = 5, X = -1, Y = 2 }),
            () => New.GhostShotWire.BuildEnd(255, new New.GhostShotTerminal { SampleSequence = seq, Id = 9, Slot = 3, Outcome = 5, X = -1, Y = 2 }),
            Old.GhostShotWire.ValidateShape, New.GhostShotWire.ValidateShape);

        foreach (float x in new float[] { float.MinValue, float.NaN, float.PositiveInfinity })
            Check("audio", 5,
                () => Old.ProjectileDestroyAudioWire.Build(seq, x, -0.0f, 3.5f, 255),
                () => New.ProjectileDestroyAudioWire.Build(seq, x, -0.0f, 3.5f, 255),
                Old.ProjectileDestroyAudioWire.Valid, New.ProjectileDestroyAudioWire.Valid, x == float.MinValue);

        var l = new Old.MimicBeamWire.Frame();
        var r = new New.MimicBeamWire.Frame();
        l.Sequence = r.Sequence = seq;
        l.EnemyId = r.EnemyId = 0xfedc;
        l.SpriteId = r.SpriteId = 0xabcd;
        l.Collection = r.Collection = uint.MaxValue;
        l.X = r.X = -4096; l.Y = r.Y = 0.25f; l.Z = r.Z = -2;
        l.Radius = r.Radius = 5;
        l.ScaleX = r.ScaleX = -1; l.ScaleY = r.ScaleY = 2; l.ScaleZ = r.ScaleZ = 3;
        l.SortingOrder = r.SortingOrder = -32768;
        Check("cease", 13, () => Old.MimicBeamWire.Encode(l, 255, 0), () => New.MimicBeamWire.Encode(r, 255, 0),
            Old.MimicBeamWire.ValidFragment, New.MimicBeamWire.ValidFragment);
        l.SortingOrder = r.SortingOrder = -42.5f;
        l.Flags = r.Flags = 1;
        l.Vertices = new Old.MimicBeamVertex[1024];
        r.Vertices = new New.MimicBeamVertex[1024];
        l.Indices = r.Indices = new ushort[1536];
        for (int i = 0; i < 24; i++)
            Check("beam " + i, 13, () => Old.MimicBeamWire.Encode(l, 255, i), () => New.MimicBeamWire.Encode(r, 255, i),
                Old.MimicBeamWire.ValidFragment, New.MimicBeamWire.ValidFragment);
        Console.WriteLine("PASS combat wire encode vs c163f968");
    }
}
namespace Before.EtgMultiplayer { static class WireProtocol { public const uint Magic = 0x4D475445; public const int MaxInnerPayload = 1164; } }
namespace After.EtgMultiplayer { static class WireProtocol { public const uint Magic = 0x4D475445; public const int MaxInnerPayload = 1164; } }
'@
foreach ($name in 'ProjectileWire', 'PacketSlice', 'GhostShotWire', 'MimicBeamWire', 'ProjectileDestroyAudioWire') {
    $file = "src/EtgMultiplayer$name.cs"
    $old = git -C $root show "c163f968:$file"
    if ($LASTEXITCODE) { throw "Missing baseline $file" }
    $new = Get-Content -Raw -LiteralPath (Resolve-CurrentSource "EtgMultiplayer$name.cs")
    $both = @"
namespace Before {
$($old -join [Environment]::NewLine)
}
namespace After {
$new
}
"@
    $code += [Environment]::NewLine + $both.Replace('BitConverter.GetBytes(', 'Probe.GetBytes(')
}
Set-Content -LiteralPath $source -Encoding utf8BOM -Value $code
& $csc /nologo /langversion:5 /optimize+ "/out:$exe" $source
if ($LASTEXITCODE) { throw 'Combat wire comparison compile failed' }
& $exe
if ($LASTEXITCODE) { throw 'Combat wire comparison failed' }
