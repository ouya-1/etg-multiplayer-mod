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
$out = New-Item -ItemType Directory -Path (Join-Path ([IO.Path]::GetTempPath()) ('visual-encode-' + [guid]::NewGuid()))
$source = Join-Path $out.FullName 'Compare.cs'
$exe = Join-Path $out.FullName 'Compare.exe'
try {
$code = @'
using System;
using System.Linq;
using Old = Before.EtgMultiplayer.Fixture;
using New = After.EtgMultiplayer.Fixture;

static class Compare
{
    static void Main()
    {
        foreach (int size in new int[] { 0, 3, 64 })
        {
            byte[][] a = Old.Trail(size), b = New.Trail(size);
            if (a.Length != b.Length || a.Length != (size == 64 ? 2 : 1))
                throw new Exception("Chunk count " + size);
            for (int i = 0; i < a.Length; i++)
                if (!a[i].SequenceEqual(b[i]) || !Old.ReadTrail(b[i], i, b.Length, size)
                    || !New.ReadTrail(a[i], i, a.Length, size))
                    throw new Exception("Trail " + size + "/" + i);
        }
        byte[] left = Old.Dust(), right = New.Dust();
        if (left.Length != 48 || !left.SequenceEqual(right)
            || !Old.ReadDust(right) || !New.ReadDust(left)) throw new Exception("Dust");
        foreach (byte kind in new byte[] { 1, 2 })
        {
            left = new Old().Meduzi(kind);
            right = new New().Meduzi(kind);
            if (left.Length != 56 || !left.SequenceEqual(right)
                || !Before.EtgMultiplayer.MeduziPresentationWire.ValidProjectile(right, 255)
                || !After.EtgMultiplayer.MeduziPresentationWire.ValidProjectile(left, 255))
                throw new Exception("Meduzi " + kind);
        }
        Console.WriteLine("PASS visual wire encode vs e44496f0");
    }
}
'@
$fixture = @'
namespace EtgMultiplayer
{
    using System.Collections.Generic;
    static class WireProtocol
    {
        public const uint Magic = 0x4D475445;
        public const int MaxInnerPayload = 1164;
        public const byte Revision = 255;
    }
    sealed class Fixture
    {
        static StatueTrailWire.TrailNode Node(uint id, int size)
        {
            return new StatueTrailWire.TrailNode { Id = id, MaterialIndex = 1, Enabled = id == 1,
                StartWidth = .25f, EndWidth = .5f, WidthMultiplier = 1.25f, NumCornerVertices = 2,
                NumCapVertices = 3, Alignment = 1, TextureMode = 1,
                WorldPoints = Enumerable.Range(0, size * 3).Select(n => n * .25f - 10f).ToArray() };
        }
        public static byte[][] Trail(int size)
        {
            var frame = new StatueTrailWire.Frame { Level = 3, Enemy = 0xabcd, Sequence = 0xfedcba98 };
            if (size != 0)
            {
                frame.Trails = new[] { Node(2, size), Node(1, size) };
                frame.Materials = new[] { "光", "trail" };
            }
            return StatueTrailWire.Encode(frame, 255);
        }
        public static bool ReadTrail(byte[] data, int i, int count, int size)
        {
            StatueTrailWire.Frame frame;
            byte index, total;
            string[] materials;
            return StatueTrailWire.TryReadChunk(data, 255, out frame, out index, out total, out materials)
                && index == i && total == count && frame.Enemy == 0xabcd && frame.Sequence == 0xfedcba98
                && frame.Trails.Length == (size == 0 ? 0 : 2 / count)
                && frame.Trails.All(n => n.WorldPoints.SequenceEqual(Node(n.Id, size).WorldPoints))
                && (i != 0 || size == 0 || materials.SequenceEqual(new[] { "光", "trail" }));
        }
        public static byte[] Dust()
        {
            return PlayerDustWire.Build(new PlayerDustEvent { Kind = PlayerDustKind.Land, Slot = 3,
                Sequence = uint.MaxValue, Character = 10, Flags = 15, X = -8.5f, Y = 15f, Z = float.Epsilon,
                Height = .75f, Red = .1f, Green = .2f, Blue = .3f, Alpha = .4f }, 255);
        }
        public static bool ReadDust(byte[] packet)
        {
            return PlayerDustWire.Valid(packet, 255)
                && PlayerDustWire.Build(PlayerDustWire.Read(packet), 255).SequenceEqual(packet);
        }

        const byte ProtocolRevision = 255, MsgMeduziProjectileVisual = MeduziPresentationWire.ProjectileMessage;
        uint meduziSequence = 0xabcdef00;
        byte[] broadcast;
        void BroadcastWorldPacket(byte[] packet) { broadcast = packet; }
        void LogBoth(string text) {}
        public byte[] Meduzi(byte kind)
        {
            SendMeduziProjectileVisual(0x87654321, kind, (byte)(2 - kind), -2f, 3f, 4.5f, 6f, -90f, 180f, .5f);
            return broadcast;
        }
        // SEND_METHOD
    }
}
'@
foreach ($version in 'Before','After') {
    foreach ($name in 'ProjectileWire','StatueTrailWire','PlayerDustWire','MeduziPresentationWire','MeduziProjectileVisuals') {
        $file = "src/EtgMultiplayer$name.cs"
        if ($version -eq 'Before') {
            $lines = git -C $root show "e44496f0:$file"
            if ($LASTEXITCODE) { throw "Missing baseline $file" }
            $body = $lines -join [Environment]::NewLine
        } else {
            $body = Get-Content -LiteralPath (Resolve-CurrentSource "EtgMultiplayer$name.cs") -Raw
            if ($name -in 'StatueTrailWire','PlayerDustWire','MeduziProjectileVisuals' -and
                $body -match 'BitConverter\s*\.\s*GetBytes') { throw "GetBytes remains in $file" }
        }
        if ($name -eq 'MeduziProjectileVisuals') {
            # Compile the production sender, replacing only Unity-dependent surroundings.
            $start = $body.IndexOf('private void SendMeduziProjectileVisual(')
            $end = $body.IndexOf('private void HandleMeduziProjectileVisual(')
            if ($start -lt 0 -or $end -le $start) { throw 'Sender boundaries changed' }
            if ($version -eq 'Before') {
                $hostFixture = $fixture.Replace('byte[] broadcast;', 'byte[] broadcast; Dictionary<uint, byte[]> meduziProjectileLatest = new Dictionary<uint, byte[]>();')
            } else {
                $visuals = Get-Content -Raw -LiteralPath (Resolve-CurrentSource 'EtgMultiplayerMeduziVisuals.cs')
                $seq = [regex]::Match($visuals,'(?s)private sealed class MeduziEventSequenceCore\b.*?private readonly MeduziEventSequenceCore meduziEventSequenceCore = new MeduziEventSequenceCore\(\);')
                if (!$seq.Success -or !$seq.Value.Contains('private uint lastMeduziEventSequence;')) {throw 'Meduzi sequence owner'}
                # Seed only the private storage in this projection, preserving the production Next path.
                $seeded = $seq.Value.Replace('private uint lastMeduziEventSequence;', 'private uint lastMeduziEventSequence = 0xabcdef00;')
                $hostFixture = $fixture.Replace('uint meduziSequence = 0xabcdef00;', $seeded)
            }
            $body = $hostFixture.Replace('// SEND_METHOD', $body.Substring($start, $end - $start))
        }
        $code += [Environment]::NewLine + "namespace $version {" + [Environment]::NewLine +
            $body + [Environment]::NewLine + '}'
    }
}
Set-Content -LiteralPath $source -Encoding utf8BOM -Value $code
& $csc /nologo /langversion:5 /optimize+ "/out:$exe" $source
if ($LASTEXITCODE) { throw 'Visual comparison compile failed' }
& $exe
if ($LASTEXITCODE) { throw 'Visual comparison failed' }
} finally {
    # Only artifacts owned by this invocation, never recursive cleanup.
    foreach ($owned in $source,$exe) { if ([IO.File]::Exists($owned)) { [IO.File]::Delete($owned) } }
    [IO.Directory]::Delete($out.FullName,$false)
}
