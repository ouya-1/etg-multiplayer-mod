# Run in a fresh PowerShell 7 process; allocation counters are test-only.
function Resolve-EtgmSrc([string]$Root, [string]$FileName) {
    $dir = Join-Path $Root 'src'
    $hits = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $FileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $FileName })
    if ($hits.Count -ne 1) { throw "Expected one $FileName under $dir, found $($hits.Count)" }
    return $hits[0].FullName
}

$ErrorActionPreference = 'Stop'
$repo = (Join-Path $PSScriptRoot '../../..')
$file = 'EtgMultiplayerAuthoredAudioDelivery.cs'
$base = git -C $repo show "2fd364f4:src/$file"
if ($LASTEXITCODE -ne 0) { throw 'Missing baseline 2fd364f4' }
$old = ($base -join [Environment]::NewLine).Replace('namespace EtgMultiplayer', 'namespace Before')
$new = (Get-Content (Resolve-EtgmSrc $repo $file) -Raw).Replace('namespace EtgMultiplayer', 'namespace After')
# This allocation comparison exercises the live wire encoder, not sender/inbox owners.
$end = $new.IndexOf('    internal sealed class Site7AudioTrace', [StringComparison]::Ordinal)
if ($end -lt 0) { throw 'Missing boundary after AuthoredAudioDeliveryWire' }
$new = $new.Substring(0, $end) + '}'
$probe = @'
using System;
using Old = AudioPair.Before.AuthoredAudioDeliveryWire;
using New = AudioPair.After.AuthoredAudioDeliveryWire;

internal static class WireProtocol
{
    public const uint Magic = 0x4D475445;
    public const int MaxInnerPayload = 1164;
}

public static class AudioProbe
{
    const int N = 4096;
    static long Measure(Func<byte[]> encode)
    {
        byte[] last = null;
        for (int i = 0; i < 512; ++i) last = encode();
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < N; ++i) last = encode();
        long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
        GC.KeepAlive(last);
        return bytes;
    }

    static void Check(byte kind, float x, float y, float z, bool valid, bool measure)
    {
        var a = new Old.Frame { Kind=kind, Stream=7, Sequence=kind == Old.Open ? 0UL : 1UL,
            CaptureSequence=2, OwnerLease=3, EmitterLease=4, Site=5, OwnerSlot=1, OwnerId=42,
            CreatedMs=123, Guid="s1:g42:t99", Name="play_\u97f3", X=x, Y=y, Z=z };
        var b = new New.Frame { Kind=a.Kind, Stream=a.Stream, Sequence=a.Sequence,
            CaptureSequence=a.CaptureSequence, OwnerLease=a.OwnerLease, EmitterLease=a.EmitterLease,
            Site=a.Site, OwnerSlot=a.OwnerSlot, OwnerId=a.OwnerId, CreatedMs=a.CreatedMs,
            Guid=a.Guid, Name=a.Name, X=x, Y=y, Z=z };
        byte[] before = Old.Encode(a, 255), after = New.Encode(b, 255);
        if ((before != null) != valid || (after != null) != valid)
            throw new Exception("acceptance mismatch: " + kind);
        if (!valid) return;
        if (before.Length != after.Length) throw new Exception("length mismatch");
        for (int i = 0; i < before.Length; ++i)
            if (before[i] != after[i]) throw new Exception("kind " + kind + " byte " + i);
        if (!measure) return;
        long pre = Measure(() => Old.Encode(a, 255)), post = Measure(() => New.Encode(b, 255));
        Console.WriteLine("kind={0} x{1}: {2} -> {3} B", kind, N, pre, post);
        if (Old.IsDelivery(kind) ? post >= pre : post != pre)
            throw new Exception("unexpected allocation delta: " + kind);
    }

    public static void Run()
    {
        foreach (byte kind in new byte[] { Old.Open, Old.Event, Old.Ack, Old.Position, Old.End, Old.Switch })
        {
            Check(kind, 1.25f, -20.5f, 3.75f, true, true);
            foreach (uint bits in new uint[] { 0, 0x80000000, 1, 0x80000001, 0x7f7fffff, 0xff7fffff,
                                              0x7fc01234, 0x7f800000, 0xff800000 })
            {
                float v = BitConverter.ToSingle(BitConverter.GetBytes(bits), 0);
                bool valid = !Old.IsDelivery(kind) || Old.Finite(v);
                Check(kind, v, 2, 3, valid, false);
                Check(kind, 1, v, 3, valid, false);
                Check(kind, 1, 2, v, valid, false);
            }
        }
        Console.WriteLine("PASS: packet bytes, coordinate boundaries and allocation deltas");
    }
}
'@
Add-Type -TypeDefinition "namespace AudioPair { $old } namespace AudioPair { $new } namespace AudioPair { $probe }" -CompilerOptions '/langversion:5'
[AudioPair.AudioProbe]::Run()
