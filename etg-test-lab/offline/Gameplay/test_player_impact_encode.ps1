#requires -Version 7
$ErrorActionPreference = 'Stop'
function Resolve-GameplaySourceLeaf([string]$directory,[string]$leaf) {
    if ($leaf -notmatch '^EtgMultiplayer[A-Za-z0-9_]+\.cs$') { throw "Unexpected source leaf: $leaf" }
    $hit = @(Get-ChildItem -LiteralPath $directory -File -Recurse -Filter $leaf |
        Where-Object { $_.Name -ceq $leaf -and !($_.Attributes -band [IO.FileAttributes]::ReparsePoint) })
    if ($hit.Count -ne 1) { throw "Expected one current source $leaf; found $($hit.Count)" }
    $hit[0].FullName
}

$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$out = New-Item -ItemType Directory -Path (Join-Path ([IO.Path]::GetTempPath()) ('impact-encode-' + [guid]::NewGuid()))
$source = Join-Path $out.FullName 'Compare.cs'
$exe = Join-Path $out.FullName 'Compare.exe'
$code = @'
using System;
using System.Linq;
using Old = Before.EtgMultiplayer;
using New = After.EtgMultiplayer;

static class Probe
{
    internal static int Calls;
    internal static byte[] GetBytes(uint v) { Calls++; return BitConverter.GetBytes(v); }
    internal static byte[] GetBytes(float v) { Calls++; return BitConverter.GetBytes(v); }

    static void Check(int count, string token, uint id, byte slot, float x, bool encode, bool valid)
    {
        var a = new Old.PlayerImpactAudioRecord[16];
        var b = new New.PlayerImpactAudioRecord[16];
        for (int i = 1; i <= 15; i++)
        {
            a[i].shotId = b[i].shotId = i == count ? id : (uint)i;
            a[i].token = b[i].token = i == count ? token : "Gun_9";
            a[i].ordinal = b[i].ordinal = (ushort)(65535 - i);
            a[i].sourceMillis = b[i].sourceMillis = uint.MaxValue - (uint)i;
            a[i].x = b[i].x = i == count ? x : -i;
            a[i].y = b[i].y = i * 0.25f;
            a[i].z = b[i].z = -0.0f;
        }
        Calls = 0;
        byte[] left = Old.PlayerImpactAudioWire.Encode(slot, 65535, a, 1, count, 255);
        int before = Calls;
        Calls = 0;
        byte[] right = New.PlayerImpactAudioWire.Encode(slot, 65535, b, 1, count, 255);
        if ((left != null) != encode || (right != null) != encode || Calls != 0)
            throw new Exception("Encode result or temporary arrays");
        if (!encode) return;
        if (before != 1 + 5 * count || !left.SequenceEqual(right)
            || Old.PlayerImpactAudioWire.Validate(right, 255) != valid
            || New.PlayerImpactAudioWire.Validate(left, 255) != valid)
            throw new Exception("Wire mismatch or unexpected baseline");
        Console.WriteLine("records={0} GetBytes={1}->{2}", count, before, Calls);
    }

    static void Main()
    {
        for (int n = 1; n <= 15; n++)
            Check(n, new string('Z', 48), uint.MaxValue, 3, float.MinValue, true, true);
        Check(1, "_", 1, 0, float.NaN, true, false);
        Check(1, "x", 1, 0, float.PositiveInfinity, true, false);
        Check(0, "x", 1, 0, 0, false, false);
        Check(16, "x", 1, 0, 0, false, false);
        Check(1, "x", 1, 4, 0, false, false);
        Check(15, "x", 0, 0, 0, false, false);
        foreach (string bad in new string[] { null, "", "a-", new string('x', 49) })
            Check(15, bad, 1, 0, 0, false, false);
        Console.WriteLine("PASS player impact encode");
    }
}
'@
foreach ($file in 'EtgMultiplayerProjectileWire.cs', 'EtgMultiplayerAuthoredAudioPlayerImpactWire.cs') {
    $old = git -C $root show "1afbc7a7:src/$file"
    if ($LASTEXITCODE) { throw "Missing baseline $file" }
    $new = Get-Content -Raw -LiteralPath (Resolve-GameplaySourceLeaf (Join-Path $root "src") $file)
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
if ($LASTEXITCODE) { throw 'Impact comparison compile failed' }
& $exe
if ($LASTEXITCODE) { throw 'Impact comparison failed' }
