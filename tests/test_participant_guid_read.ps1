#requires -Version 7.0
param([string]$SourceDirectory = (Join-Path $PSScriptRoot '../src'))
$ErrorActionPreference = 'Stop'
Add-Type -Path "$PSHOME/Microsoft.CodeAnalysis.dll"
Add-Type -Path "$PSHOME/Microsoft.CodeAnalysis.CSharp.dll"
function Get-Method([string]$file, [string]$type, [string]$name) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $SourceDirectory $file)))
    $owners = $tree.GetRoot().Members[0].Members | Where-Object { $_.Identifier.ValueText -ceq $type }
    $matches = @($owners.Members | Where-Object { $_.Identifier.ValueText -ceq $name })
    if ($matches.Count -ne 1) { throw "Expected one $type.$name in $file" }
    $matches[0].ToString()
}
$identity = Get-Method 'EtgMultiplayerIdentity.cs' 'EtgMultiplayerPlugin' 'ReadParticipantId'
$wire = Get-Method 'EtgMultiplayerProtocol.cs' 'EnvelopeCodec' 'ReadGuid'
$fixture = @'
using System;
public static class EnvelopeCodec { /*WIRE*/ }
public static class ParticipantReadChecks {
    /*IDENTITY*/
    public static void Run() {
        // Empty, mixed high bits and non-symmetric fields catch accidental endian or sign changes.
        Guid[] expected = { Guid.Empty, new Guid("89abcdef-fedc-80ff-9234-56789abcdef0"), new Guid("01372546-0234-195a-dcfe-a10978563412") };
        int[] offsets = {0, 1, 5, 8, 16, 32, 48};
        byte[] packet = new byte[64];
        foreach (Guid value in expected) foreach (int offset in offsets) {
            for (int i = 0; i < packet.Length; i++) packet[i] = 0x51;
            Array.Copy(value.ToByteArray(), 0, packet, offset, 16);
            if (ReadParticipantId(packet, offset) != value) throw new Exception("Wrong participant at offset " + offset);
        }
        int count = 0;
        for (int i = 0; i < 2048; i++) if (ReadParticipantId(packet, 48) == expected[2]) count++;
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 4096; i++) if (ReadParticipantId(packet, 48) == expected[2]) count++;
        long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
        Console.WriteLine("id/offset cases=21 measured reads=4096 managedBytes=" + bytes);
        if (count != 6144 || bytes != 0) throw new Exception("Participant reads should return the original ID without allocating");
    }
}
'@
Add-Type -TypeDefinition ($fixture.Replace('/*WIRE*/',$wire).Replace('/*IDENTITY*/',$identity))
[ParticipantReadChecks]::Run()
