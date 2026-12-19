#requires -Version 7.0
$ErrorActionPreference = 'Stop'
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')

. (Join-Path $PSScriptRoot '../../../contracts/test_simple_packet_range.ps1') -ProjectionOnly
function Get-Types([string]$name) {
    $path = Resolve-B08Source "EtgMultiplayer$name.cs"
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path)).GetRoot().Members.Members
}
function Get-Plugin([string]$name) {
    (Get-Types $name | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' }).Members
}
function Get-Method($members, [string]$name) {
    $methods = @($members | Where-Object { $_.Identifier.ValueText -ceq $name })
    if ($methods.Count -ne 1) { throw "Expected one $name" }
    $methods[0].ToString()
}

$mod = Get-Plugin Mod
$packet = Get-Plugin ActiveEffectFeedback
$world = Get-Plugin World
$coalesce = (Get-Types StateCoalesce | Where-Object { $_.Identifier.ValueText -ceq 'StateFrameCoalesceWire' }).Members
$combat = Get-Plugin Combat
$statsEquipment = (Get-Types StatsEquipment | Where-Object { $_.Identifier.ValueText -ceq 'StatsEquipmentPageTransfer' }).Members
$equipment = (Get-Types VitalsEquipmentWire | Where-Object { $_.Identifier.ValueText -ceq 'VitalsEquipmentWire' }).Members
$cases = @('MsgRunStats')
$helpers = @('IsCompleteRunStatsPacket')
$fields = $cases + @('Magic','MsgWorldEnvelope','MsgPlayerState','StatsRecordSize','StatsMaxRecordsPerPacket','StatsShareSize','StatsMaxShares',
    'StatsSharesSize','StatsMaxCardItems','StatsCardItemsSize','StatsCardItemsTextBytes','StatsCardResourceBytes',
    'StatsCardSize','StatsEquipmentCapacity')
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
    'using System; using System.Text; using System.Collections.Generic; namespace EtgMultiplayer { using Port = EtgMultiplayerPlugin.PlayerPacketAccess;'
    Get-Types Protocol | Where-Object { $_.Identifier.ValueText -cin 'WireProtocol','WireEnvelope','ShotRecordLayout','EnvelopeCodec' } |
        ForEach-Object { $_.ToString() }
    'internal static class StatsEquipmentPageTransfer {'
    $statsEquipment | Where-Object { $_.Declaration.Variables.Identifier.ValueText -cin 'Flag','Offset' } | ForEach-Object { $_.ToString() }
    '}'
    'public sealed class EtgMultiplayerPlugin {'
    @($mod; $world; $combat) | Where-Object { $_.Declaration.Variables.Identifier.ValueText -cin $fields } | ForEach-Object { $_.ToString() }
    'internal static class PlayerPacketAccess {'
    ($packet | Where-Object { $_.Identifier.ValueText -ceq 'PlayerPacketAccess' }).Members |
        Where-Object { $_.Declaration.Variables.Identifier.ValueText -ceq 'MsgRunStats' } | ForEach-Object { $_.ToString() }
    '}'
    # Complete-B08StageUnit links the current production validator and its ports.
    foreach ($helper in $helpers) { Get-Method $packet $helper }
    Get-Method $world IsCompleteWorldEnvelope
    Get-Method $world IsCompleteWorldEnvelopeRange
    Get-Method $world TryReadWorldPayload
    Get-Method $world TryPrepareWorldEnvelope
    'private static class VitalsEquipmentWire {'
    $equipment | Where-Object { $_.Declaration.Variables.Identifier.ValueText -cin 'Size','HeaderSize' -or
        $_.Identifier.ValueText -ceq 'VitalsEquipmentWireBytes' } | ForEach-Object { $_.ToString() }
    Get-Method $equipment Write
    Get-Method $equipment VitalsEquipmentWireWrite
    '}'
    'private static class StateFrameCoalesceWire {'
    $coalesce | Where-Object { $_.Declaration.Variables.Identifier.ValueText -ceq 'Message' } | ForEach-Object { $_.ToString() }
@'
    public struct CoalescedSubPacket {}
    public static bool TryUnpackSlices(byte[] d, int o, int n, CoalescedSubPacket[] s, out int count)
    { throw new Exception("Unexpected coalesced batch"); }
}
private static bool ValidateEnemyHitBatchAckRange(byte[] d, int o, int n) { throw new Exception("Unexpected batch ACK"); }
private static class CompletePacketScratch
{
    public static byte[] Copy(byte[] d, int o, int n) { throw new Exception("Scratch touched"); }
}
private static byte[] CopyPacket(byte[] d, int o, int n) { throw new Exception("CopyPacket touched"); }

private sealed class Sample
{
    public readonly string Name;
    public readonly bool Expected;
    public readonly byte[] Data;
    private readonly byte[] zero, padded;

    public Sample(string name, byte[] data, bool expected)
    {
        Name = name; Data = data; Expected = expected;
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
        CheckDomains(Data, padded, 17, Expected, Data[4] != MsgWorldEnvelope);
        if (IsCompletePacket(Data) != Expected) throw new Exception(Name + " whole");
        if (IsCompletePacket(zero, 0, Data.Length) != Expected) throw new Exception(Name + " offset=0");
        if (IsCompletePacket(padded, 17, Data.Length) != Expected) throw new Exception(Name + " offset=17");
    }
    private void Prepare(byte[] buffer, int offset)
    {
        WireEnvelope envelope;
        byte[] owned;
        int batch;
        if (TryPrepareWorldEnvelope(buffer, offset, Data.Length, null, out envelope, out owned, out batch) != Expected
            || owned != null || batch != 0) throw new Exception(Name + " preparation/ownership offset=" + offset);
    }
    public void CheckEnvelope() { Check(); Prepare(zero, 0); Prepare(padded, 17); }
}

private static byte[] Packet(byte opcode, int length, byte count)
{
    byte[] data = new byte[length];
    Buffer.BlockCopy(BitConverter.GetBytes(WireProtocol.Magic), 0, data, 0, 4);
    data[4] = opcode;
    data[6] = count;
    data[7] = WireProtocol.Revision;
    return data;
}

private static void AddSamples(List<Sample> raw)
{
    foreach (byte count in new byte[] { 0, 1, 2, 3, 4, 5 })
    {
        int size = 12 + 268 * count;
        string tag = "n=" + count;
        raw.Add(new Sample(tag, Packet(0x22, size, count), count <= 4));
        raw.Add(new Sample(tag + " short", Packet(0x22, size - 1, count), false));
        raw.Add(new Sample(tag + " trailing", Packet(0x22, size + 1, count), false));
        byte[] wrong = Packet(0x22, size, count);
        wrong[7] ^= 1;
        raw.Add(new Sample(tag + " revision", wrong, false));
    }
    byte[] page = Packet(0x22, 280, 1);
    page[5] = StatsEquipmentPageTransfer.Flag;
    Buffer.BlockCopy(WireProtocol.OriginKey(1).ToByteArray(), 0, page, 12, 16);
    page[44] = 1;
    VitalsEquipmentWire.Write(page, StatsEquipmentPageTransfer.Offset, "17,625", 1, 0, StatsEquipmentCapacity);
    raw.Add(new Sample("equipment page", page, true));
    byte[] two = Packet(0x22, 548, 2);
    two[5] = 0x80; // Equipment count belongs to the handler, not the format gate.
    raw.Add(new Sample("equipment count 2", two, true));
    byte[] flags = Packet(0x22, 12, 0);
    flags[5] = 0xFF;
    raw.Add(new Sample("flags", flags, true));
    raw.Add(new Sample("obsolete 36-byte layout", Packet(0x22, 48, 1), false));
}

public static void Run()
{
    var raw = new List<Sample>();
    var world = new List<Sample>();
    AddSamples(raw);
    const byte scope = WireProtocol.ScopeRun;
    foreach (byte opcode in new byte[] { 0x22 })
    {
        byte[] good = raw.Find(s => s.Expected && s.Data[4] == opcode).Data;
        string tag = opcode.ToString("X2");
        byte[] bad = (byte[])good.Clone();
        bad[0] ^= 1;
        raw.Add(new Sample(tag + " bad magic", bad, false));
        raw.Add(new Sample(tag + " short header", new ArraySegment<byte>(good, 0, 7).ToArray(), false));
        byte[] envelope = EnvelopeCodec.Write(good, scope, 0, 1, WireProtocol.OriginKey(1), 1);
        foreach (int at in new[] { WireProtocol.OffsetMagic, WireProtocol.OffsetInnerLength, WireProtocol.OffsetReserved, WireProtocol.OffsetScope })
        {
            byte[] changed = (byte[])envelope.Clone();
            if (at == WireProtocol.OffsetScope) changed[at] = WireProtocol.ScopeFloor;
            else changed[at] ^= 1;
            world.Add(new Sample(tag + " changed envelope field " + at, changed, false));
        }
        foreach (byte[] data in new[] { good, envelope })
            if (IsCompletePacket(data, -1, data.Length) || IsCompletePacket(data, 0, data.Length + 1)
                || IsCompletePacket(data, 0, data.Length - 1) || IsCompletePacket(data, 1, data.Length))
                throw new Exception(tag + " slice bounds");
    }
    foreach (Sample item in raw)
    {
        // WriteInto also lets us construct deliberately oversized negative controls.
        byte[] wrapped = new byte[WireProtocol.EnvelopeSize + item.Data.Length];
        EnvelopeCodec.WriteInto(wrapped, item.Data, scope, 0, 1, WireProtocol.OriginKey(1), 1);
        world.Add(new Sample("envelope " + item.Name, wrapped, item.Expected && item.Data.Length <= 1164));
    }
    foreach (Sample item in raw) item.Check();
    foreach (Sample item in world) item.CheckEnvelope();
    // Warm past the runtime's first loop tier transition (also seen in an empty loop).
    const int warmup = 20000, calls = 100000;
    for (int pass = 0; pass < 2; pass++)
    {
        int iterations = pass == 0 ? warmup : calls;
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < iterations; i++)
        {
            raw[i % raw.Count].Check();
            world[i % world.Count].CheckEnvelope();
        }
        long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
        if (pass == 0) continue;
        if (bytes != 0) throw new Exception("Validation allocated " + bytes + " B");
        Console.WriteLine("RUNSTATS 0x22 C#5 PASS wire={0} compat={1} raw={2} envelopes={3} scope=Run offsets=0,17",
            WireProtocol.Revision, WireProtocol.CompatibilityRevision, raw.Count, world.Count);
        Console.WriteLine("warmup={0} callsPerPath={1} paths=8 allocated={2}B scratch=unused copy=unused ownedInner=null", warmup, calls, bytes);
    }
}
} }
'@
) -join [Environment]::NewLine
$code = Complete-B08StageUnit $code 'EtgMultiplayerPlugin' @(0x22,0x0F) @('IsCompleteRunStatsPacket')
# Append the bound gate after assembling the unchanged shared domain projection.
$code += [Environment]::NewLine + "namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { $worldIngress } }"
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/optimize+'
[EtgMultiplayer.EtgMultiplayerPlugin]::Run()
