#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$src = Join-Path ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))) 'src'
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')

. (Join-Path $PSScriptRoot '../../../contracts/test_simple_packet_range.ps1') -ProjectionOnly
function Get-Types([string]$name) {
    $file = Resolve-B08Source "EtgMultiplayer$name.cs"
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($file)).GetRoot().Members.Members
}
function Get-Method($members, [string]$name) {
    $methods = @($members | Where-Object { $_.Identifier.ValueText -ceq $name })
    if ($methods.Count -ne 1) { throw "Expected one $name" }
    $methods[0].ToString()
}

$mod = (Get-Types Mod | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' }).Members
$packet = (Get-Types ActiveEffectFeedback | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' }).Members
$world = (Get-Types World | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' }).Members
$rooms = (Get-Types Rooms | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' }).Members
$coalesce = (Get-Types StateCoalesce | Where-Object { $_.Identifier.ValueText -ceq 'StateFrameCoalesceWire' }).Members
# Execute the current world ingress predicate. Fold only compiler-bound wire constants
# here so the fixture does not have to load unrelated game-side owners.
$worldIndex = New-PacketDomainIndex
$worldGate = Get-TestMember -Index $worldIndex -Id 'M:EtgMultiplayer.EtgMultiplayerPlugin.IsWorldPayload(System.Byte)'
$tree = @($worldIndex.Compilation.SyntaxTrees | Where-Object { $_.FilePath -ceq $worldGate.Path })[0]
$model = $worldIndex.Compilation.GetSemanticModel([Microsoft.CodeAnalysis.SyntaxTree]$tree)
$worldIngress = $worldGate.Source
$references = $worldGate.Node.DescendantNodes() | Where-Object {
    ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax] -or
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax]) -and
    $_.Parent -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax]
} | Sort-Object { $_.Span.Start } -Descending
foreach ($reference in $references) {
    $value = $model.GetConstantValue($reference, [Threading.CancellationToken]::None)
    if (!$value.HasValue -or $value.Value -isnot [byte]) { continue }
    $start = $reference.Span.Start - $worldGate.Start
    $worldIngress = $worldIngress.Remove($start, $reference.Span.Length).Insert($start, "((byte)$($value.Value))")
}

$code = @(
    'using System; using System.Text; using System.Collections.Generic; namespace EtgMultiplayer {'
    Get-Types Protocol | Where-Object { $_.Identifier.ValueText -cin 'WireProtocol','WireEnvelope','ShotRecordLayout','EnvelopeCodec' } |
        ForEach-Object { $_.ToString() }
    'public static class Stage31RoomState {'
    @($mod; $rooms; $world) | Where-Object { $_.Declaration.Variables.Identifier.ValueText -cin 'Magic','MsgRoomState','RoomRecordSize','MsgWorldEnvelope','MsgPlayerState' } |
        ForEach-Object { $_.ToString() }
    # Complete-B08StageUnit links the current production validator and its ports.
    Get-Method $packet IsCompleteRoomStatePacket
    Get-Method $world IsCompleteWorldEnvelope
    Get-Method $world IsCompleteWorldEnvelopeRange
    Get-Method $world TryReadWorldPayload
    Get-Method $world TryPrepareWorldEnvelope
    'private static class StateFrameCoalesceWire {'
    $coalesce | Where-Object { $_.Declaration.Variables.Identifier.ValueText -ceq 'Message' } | ForEach-Object { $_.ToString() }
@'
    public struct CoalescedSubPacket {}
    public static bool TryUnpackSlices(byte[] d, int o, int n, CoalescedSubPacket[] s, out int count)
    { throw new InvalidOperationException("Unexpected coalesced batch"); }
}
private static bool ValidateEnemyHitBatchAckRange(byte[] d, int o, int n)
{ throw new InvalidOperationException("Unexpected batch ACK"); }

// Fail even if a fallback reuses a previously warmed buffer.
private static class CompletePacketScratch
{
    public static byte[] Copy(byte[] d, int o, int n) { throw new InvalidOperationException("Scratch touched"); }
}
private static byte[] CopyPacket(byte[] d, int o, int n) { throw new InvalidOperationException("CopyPacket touched"); }

private sealed class Sample
{
    public readonly string Name;
    public readonly bool Expected;
    public readonly byte[] Whole;
    private readonly byte[] zero, padded;

    public Sample(string name, byte[] data, bool expected)
    {
        Name = name; Whole = data; Expected = expected;
        zero = Pad(data, 0); padded = Pad(data, 17);
    }
    private static byte[] Pad(byte[] data, int start)
    {
        byte[] result = new byte[start + data.Length + 9];
        for (int i = 0; i < result.Length; i++) result[i] = 0xA5;
        Buffer.BlockCopy(data, 0, result, start, data.Length);
        return result;
    }
    public void Check()
    {
        CheckDomains(Whole, padded, 17, Expected, Whole[4] != MsgWorldEnvelope);
        if (IsCompletePacket(Whole) != Expected) throw new Exception(Name + " whole");
        if (IsCompletePacket(zero, 0, Whole.Length) != Expected) throw new Exception(Name + " offset=0");
        if (IsCompletePacket(padded, 17, Whole.Length) != Expected) throw new Exception(Name + " offset=17");
    }
    public void Prepare()
    {
        WireEnvelope envelope;
        byte[] owned;
        int batch;
        if (TryPrepareWorldEnvelope(padded, 17, Whole.Length, null, out envelope, out owned, out batch) != Expected
            || owned != null || batch != 0) throw new Exception(Name + " preparation/ownership");
    }
}

private static byte[] Room(byte count, int length)
{
    byte[] data = new byte[length];
    Buffer.BlockCopy(BitConverter.GetBytes(WireProtocol.Magic), 0, data, 0, 4);
    data[4] = 0x74;
    data[6] = count;
    data[7] = WireProtocol.Revision;
    return data;
}

public static void Run()
{
    var raw = new List<Sample>();
    var world = new List<Sample>();
    foreach (byte count in new byte[] { 0, 1, 128, 129 })
    {
        int size = 12 + 8 * count;
        string tag = "n=" + count;
        raw.Add(new Sample(tag, Room(count, size), count != 129));
        raw.Add(new Sample(tag + " short", Room(count, size - 1), false));
        raw.Add(new Sample(tag + " trailing", Room(count, size + 1), false));
        byte[] wrong = Room(count, size);
        wrong[7] ^= 1;
        raw.Add(new Sample(tag + " revision", wrong, false));
    }
    byte[] bad = Room(1, 20);
    bad[0] ^= 1;
    raw.Add(new Sample("magic", bad, false));
    byte[] shortHeader = Room(0, 12);
    Array.Resize(ref shortHeader, 7);
    raw.Add(new Sample("short header", shortHeader, false));
    foreach (Sample item in raw)
    {
        byte[] wrapped = EnvelopeCodec.Write(item.Whole, WireProtocol.ScopeFloor, 1, 1, WireProtocol.OriginKey(1), 1);
        world.Add(new Sample("floor " + item.Name, wrapped, item.Expected));
    }
    byte[] good = world[0].Whole;
    foreach (int at in new[] { WireProtocol.OffsetMagic, WireProtocol.OffsetInnerLength, WireProtocol.OffsetReserved })
    {
        byte[] changed = (byte[])good.Clone();
        changed[at] ^= 1;
        world.Add(new Sample("outer field " + at, changed, false));
    }
    world.Add(new Sample("run scope", EnvelopeCodec.Write(raw[0].Whole, WireProtocol.ScopeRun, 1, 1, WireProtocol.OriginKey(1), 1), false));
    foreach (byte[] data in new[] { raw[0].Whole, good })
        if (IsCompletePacket(data, -1, data.Length) || IsCompletePacket(data, 0, data.Length + 1)
            || IsCompletePacket(data, 0, data.Length - 1)) throw new Exception("Slice bounds");

    foreach (Sample item in raw) item.Check();
    foreach (Sample item in world) { item.Check(); item.Prepare(); }
    const int calls = 100000;
    for (int pass = 0; pass < 2; pass++)
    {
        int iterations = pass == 0 ? 4096 : calls;
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < iterations; i++)
        {
            raw[i % raw.Count].Check();
            Sample wrapped = world[i % world.Count];
            wrapped.Check();
            wrapped.Prepare();
        }
        long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
        if (pass == 0) continue;
        if (bytes != 0) throw new Exception("RoomState validation allocated " + bytes + " B");
        Console.WriteLine("ROOMSTATE 0x74 C#5 PASS wire={0} compat={1} raw={2} envelopes={3} offsets=0,17",
            WireProtocol.Revision, WireProtocol.CompatibilityRevision, raw.Count, world.Count);
        Console.WriteLine("warmup=4096 callsPerPath={0} paths=7 allocated={1}B scratch=unused copy=unused ownedInner=null", calls, bytes);
    }
}
} }
'@
) -join [Environment]::NewLine
$code = Complete-B08StageUnit $code 'Stage31RoomState' @(0x74,0x0F) @('IsCompleteRoomStatePacket')
# Append the bound gate after assembling the unchanged shared domain projection.
$code += [Environment]::NewLine + "namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { $worldIngress } }"
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/optimize+'
[EtgMultiplayer.EtgMultiplayerPlugin]::Run()
