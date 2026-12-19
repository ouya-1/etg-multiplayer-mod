#requires -Version 7
# Offline: exercise both real send loops, replacing Unity and transport only.
$ErrorActionPreference = 'Stop'
$repo = ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')))
$sourceDir = Join-Path $repo 'src'
$sourceFiles = @(Get-ChildItem -LiteralPath $sourceDir -Recurse -File -Force)
function Resolve-CurrentSource([string]$leaf) {
    $found = $sourceFiles.Where({ $_.Name -ieq $leaf })
    if ($found.Count -ne 1) { throw "Expected one $leaf under $sourceDir, found $($found.Count)" }
    $found[0].FullName
}
function Source($file, $before) {
    if (!$before) { return Get-Content -Raw -LiteralPath (Resolve-CurrentSource "EtgMultiplayer$file.cs") }
    $path = "src/EtgMultiplayer$file.cs"
    $lines = git -C $repo show "b79dc641:$path"
    if ($LASTEXITCODE) { throw "Missing baseline $path" }
    $lines -join "`n"
}
. (Join-Path $repo 'tools/test_input_index.ps1')
function Sender($name) {
    $before = $name -eq 'Before'
    $units = if ($before) { 'ActiveEffects','Corpses' } else { 'ActiveEffects','Corpses','NativeCorpseCapture','Combat','ActiveEffectWorld' }
    $inputs = @(foreach ($unit in $units) { @{Path="$name/$unit.cs";Text=(Source $unit $before)} })
    $idx = New-TestInputIndex -VirtualSource $inputs
    function Member($kind, $member, $owner='EtgMultiplayerPlugin') {
        (Get-TestMember -Index $idx -TypeName "EtgMultiplayer.$owner" -Kind $kind -Name $member).Source
    }
    "class $name : Fixture {"
    foreach ($field in 'MsgCorpseBlastFx','CorpseBlastFxHeader','CorpseBlastFxPointSize','CorpseBlastFxMaxPoints') { Member Field $field }
    Member Field CorpsePositionScale
    if ($before) {
        Member Method QuantiseCorpseDirection
        Member Method QuantiseCorpsePosition
        Member Method SendCorpseBlastFx
        'public override void Send(int id) { SendCorpseBlastFx(id); } }'
        return
    }
    (Member Method QuantiseCorpseDirection CorpseReplication)
    (Member Method QuantiseCorpsePosition CorpseReplication).Replace('EtgMultiplayerPlugin.CorpsePositionScale','CorpsePositionScale')
    Member NestedType StatsBytes
    foreach ($writer in 'ActiveWorldWrite32','ActiveWorldWritePosition','ActiveWorldWriteDirection') {
        (Member Method $writer).Replace('global::EtgMultiplayer.EtgMultiplayerPlugin.StatsBytes','StatsBytes')
    }
    $body = Member Method SendCorpseBlastFx ActiveItemWorldFlow
    $body.Replace('EtgMultiplayerPlugin host','After host').
        Replace('EtgMultiplayerActiveEffectsState activeEffectsState = host.AuthorityState;', 'After activeEffectsState = host;').
        Replace('host.ActiveWorldWireId(itemId)', 'ActiveItemWireId(itemId)').
        Replace('host.ActiveWorldBroadcast(packet)', 'host.BroadcastWorldPacket(packet)').
        Replace('EtgMultiplayerPlugin.ActiveWorldValues.','').
        Replace('EtgMultiplayerPlugin.AuthorityValues.ProtocolRevision','ProtocolRevision').
        Replace('EtgMultiplayerPlugin.ActiveWorldWrite','ActiveWorldWrite')
    'public override void Send(int id) { SendCorpseBlastFx(this, id); } }'
}
$code = @(
@'
using System;
using System.Collections.Generic;
namespace CorpseBlastTest {
abstract class Fixture {
    protected static class WireProtocol { public const uint Magic = 0x4D475445; }
    protected const byte ProtocolRevision = 255;
    protected static int ActiveItemWireId(int id) { return id; }
    protected static class Mathf {
        public static int RoundToInt(float n) { return (int)Math.Round(n); }
        public static int Clamp(int n, int lo, int hi) { return Math.Max(lo, Math.Min(n, hi)); }
    }
    protected struct Vector2 {
        public float x, y;
        public static readonly Vector2 zero = new Vector2();
    }
    protected readonly List<Vector2> corpseBlastPoints = new List<Vector2>();
    protected readonly List<Vector2> corpseBlastDirections = new List<Vector2>();
    protected readonly List<byte> corpseBlastFlags = new List<byte>();
    public long corpseBlastFxSent;
    public readonly List<byte[]> packets = new List<byte[]>();
    protected void BroadcastWorldPacket(byte[] packet) { packets.Add(packet); }
    public abstract void Send(int id);
    public void Setup(int n) {
        for (int i = 0; i < n; i++) {
            corpseBlastPoints.Add(new Vector2 { x = i%7 == 0 ? -5000f : i+.05f, y = i%9 == 0 ? 5000f : -i-.15f });
            if (i < n-1) corpseBlastDirections.Add(new Vector2 { x = -.75f, y = i%3 == 0 ? 400f : .345f });
            if (i < n-2) corpseBlastFlags.Add((byte)(i%4));
        }
        Send(-1);
        if (packets.Count != 0 || corpseBlastFxSent != 0) throw new Exception("Invalid ID");
        Send(0x12345678);
        if (packets.Count != (n+59)/60 || corpseBlastFxSent != n) throw new Exception("Batch count");
        for (int b = 0; b < packets.Count; b++) {
            int count = Math.Min(60, n-60*b);
            if (packets[b].Length != 12+12*count || packets[b][6] != count)
                throw new Exception("Batch size");
        }
    }
    public long Measure() {
        const int runs = 1000;
        for (int i = 0; i < 100; i++) { packets.Clear(); Send(42); }
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < runs; i++) { packets.Clear(); Send(42); }
        return (GC.GetAllocatedBytesForCurrentThread()-start)/runs;
    }
}
public static class Check {
    public static void Run() {
        foreach (int n in new int[] {0,1,2,8,59,60,61,119,120,121,256}) {
            Fixture old = new Before(), now = new After();
            old.Setup(n);
            now.Setup(n);
            for (int b = 0; b < old.packets.Count; b++)
                for (int j = 0; j < old.packets[b].Length; j++)
                    if (old.packets[b][j] != now.packets[b][j])
                        throw new Exception(String.Format("Mismatch n={0} batch={1} byte={2}", n,b,j));
            long x = old.Measure(), y = now.Measure();
            Console.WriteLine("{0} points: {1} -> {2} B/send", n,x,y);
            if (n == 0 ? y != x : y >= x) throw new Exception("Allocation regression");
        }
        Console.WriteLine("PASS: bytes, batches, allocations");
    }
}
'@
    Sender Before
    Sender After
    '}'
)
Add-Type -TypeDefinition ($code -join "`n") -CompilerOptions '/langversion:5'
[CorpseBlastTest.Check]::Run()
