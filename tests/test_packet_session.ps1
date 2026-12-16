#requires -Version 7.0
param([ValidatePattern('^[0-9a-f]{8,40}$')][string]$Baseline = '68f9f7f9')
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'PacketDomainProjection.ps1')

$type = 'EtgMultiplayer.EtgMultiplayerPlugin'
$ops = @(Get-PacketDomainMap -Domain B01).Opcode
$old = New-PacketDomainIndex -Baseline $Baseline
$legacy = Get-PacketLegacyCases $old
$now = New-PacketDomainIndex
$validator = Get-PacketDomainValidator $now B01
$cases = @(Get-PacketOuterCases $now $validator)
if ($ops.Count -ne 25 -or (Compare-Object $ops $cases.Opcode)) { throw 'B01 ownership mismatch' }
$shape = @($ops | Where-Object { $legacy.Shape.ContainsKey($_) })
if (($shape -join ',') -ne '44,55,84,98,99,197') { throw 'Unexpected legacy Shape set' }

# Keep each original method, prologue, selected case bodies and default routing.
# Other domains can share a switch section, but their labels must not follow it.
function Select-OldSwitch($method, $table) {
    $switch = @($method.Node.Body.Statements | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.SwitchStatementSyntax] })
    if ($switch.Count -ne 1) { throw "Expected one outer switch in $($method.Id)" }
    $body = foreach ($op in $ops) {
        $row = $table[$op]
        if ($row -and $row.Member.Name -ceq $method.Name) { "case $($row.Name): $($row.Section.Statements)" }
    }
    $default = @($switch[0].Sections | Where-Object { $_.Labels[0] -is [Microsoft.CodeAnalysis.CSharp.Syntax.DefaultSwitchLabelSyntax] })
    if ($default.Count -ne 1) { throw "Missing default in $($method.Id)" }
    $method.Source.Replace($switch[0].Sections.ToString(), (@($body) + $default[0].ToString() -join [Environment]::NewLine))
}
$entries = $legacy.Members
$oldMethods = @(
    Select-OldSwitch $entries.Whole $legacy.Whole
    $entries.Slice.Source
    $entries.Range.Source
    Select-OldSwitch $entries.Shape $legacy.Shape
    foreach ($name in 'SimplePacket','LowWorld','MidWorld','BWorld','HighWorld','TopWorld') {
        $member = Get-TestMember -Index $old -TypeName $type -Kind Method -Name "TryValidate$($name)Range"
        Select-OldSwitch $member $legacy.Shape
    }
) -join [Environment]::NewLine

# Keep wire implementations and constants separate on the two sides. In particular
# use the real scope / transport policy for 2C, not a permissive test substitute.
function Get-Dependencies($index) {
    $wire = 'Revision','CompatibilityRevision','EnvelopeSize','DatagramBudget','MaxInnerPayload','Magic','MsgWorldEnvelope',
        'ScopeControl','ScopeRun','ScopeFloor','ScopeUnknown','RunScopedTypes','ControlScopedTypes'
    $ids = @($wire | ForEach-Object { "F:EtgMultiplayer.WireProtocol.$_" }) + 'M:EtgMultiplayer.WireProtocol.ScopeOf(System.Byte)'
    'public static class WireProtocol {'
    (New-TestProjection -Index $index -MemberIds $ids).Code
    '} public static class ContentManifest {'
    (Get-TestMember -Index $index -Id F:EtgMultiplayer.ContentManifest.HelloSize).Source
    '} public static class EnvelopeCodec {'
    (Get-TestMember -Index $index -Id 'M:EtgMultiplayer.EnvelopeCodec.ReadGuid(System.Byte[],System.Int32)').Source
    '}'
    $types = 'PacketSlice','TeamEntryWire','FoyerLobbyRules','CheckpointDeflate','CoopSignalKind','CoopSignal','CoopSignalWire',
        'ChannelId','DeliveryKind','TransportLane','TransportPolicySource','TransportOpcodePolicy','EtgMultiplayerTransportPolicy','StateFrameCoalesceWire'
    foreach ($name in $types) { (Get-TestMember -Index $index -Id "T:EtgMultiplayer.$name").Source }

    $fields = 'Magic','MaxPeers','PacketSize','ProtocolRevision','MaxLobbyCharacterIdentity','IdentityAnnouncementSize',
        'RejectReasonRemoved','MsgWorldEnvelope','RecoveryHandshakeNonceOffset','RecoveryHandshakeSize','CheckpointPrepare',
        'CheckpointHeaderSize','MaxRecoveryBytes','MaxCheckpointPlayerBytes','FoyerShortcutKindRequest','FoyerShortcutKindState',
        'FoyerShortcutMaxTargetBytes','SettlementAckSize','SettlementHeaderSize','SettlementRecordSize','SettlementProtocolOffset',
        'StatsRecordSize','StatsSharesSize','StatsShareSize','StatsMaxShares','StatsCardSize','StatsCardItemsSize',
        'StatsMaxCardItems','StatsCardItemsTextBytes','StatsCardResourceBytes'
    $fields += @($ops | ForEach-Object { $legacy.Whole[$_].Name } | Where-Object { $_ -like 'Msg*' })
    $members = @($fields | ForEach-Object { "F:$type.$_" }) + @(
        "M:$type.ReadParticipantId(System.Byte[],System.Int32)", "M:$type.IsCompleteIdentityPacket(System.Byte[])",
        "M:$type.IsCompleteCheckpointPacket(System.Byte[])", "M:$type.IsCompleteFoyerShortcutPacket(System.Byte[],System.Int32,System.Int32)",
        "M:$type.CopyPacket(System.Byte[],System.Int32,System.Int32)", "T:$type.CompletePacketScratch"
    )
    'public partial class EtgMultiplayerPlugin {'
    (New-TestProjection -Index $index -MemberIds $members).Code
    '}'

    # Independent static check: structural validity must not become bare ingress.
    $handler = Get-TestMember -Index $index -TypeName $type -Kind Method -Name HandlePacketRange
    $branch = @($handler.Node.Body.Statements | Where-Object { $_.Condition -and $_.Condition.ToString() -eq 'type == MsgWorldEnvelope' })
    if ($branch.Count -ne 1 -or $branch[0].Else.Statement.Condition.ToString() -ne 'type == StateFrameCoalesceWire.Message' -or
        $branch[0].Else.Statement.Statement.ToString() -ne 'complete = false;') { throw 'Missing bare 2C rejection' }
}

$domain = New-TestProjection -Index $now -MemberIds @("T:$type.PacketEntry","T:$type.PacketInput","T:$type.PacketSession")
$projection = @"
using System;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using Old = Legacy.EtgMultiplayerPlugin;
namespace Legacy {
$((Get-Dependencies $old) -join [Environment]::NewLine)
public partial class EtgMultiplayerPlugin {
$oldMethods
    // Unrelated 0F must never be exercised by this projection.
    static bool IsCompleteWorldEnvelopeRange(byte[] b, int o, int n) { throw new InvalidOperationException("0F"); }
    public static bool Whole(byte[] b) { return IsCompletePacket(b); }
    public static bool Slice(byte[] b, int o, int n) { return IsCompletePacket(b,o,n); }
    public static bool Shape(byte[] b, int o, int n, out bool v) { return TryValidatePacketShape(b,o,n,b[o+4],out v); }
}}
namespace EtgMultiplayer {
$((Get-Dependencies $now) -join [Environment]::NewLine)
public partial class EtgMultiplayerPlugin {
$($domain.Code)
    static readonly byte[] owned = { $($ops -join ',') };
    static readonly byte[] ordinary = { $($shape -join ',') };
"@

$program = $projection + [Environment]::NewLine + @'
    static int whole, slice, shape, outside;
    static bool[] accepted = new bool[256], rejected = new bool[256];

    static byte[] Packet(int op, int n, params int[] fields) {
        byte[] b = new byte[n];
        b[0]=0x45; b[1]=0x54; b[2]=0x47; b[3]=0x4D; b[4]=(byte)op; b[7]=255;
        for (int i=0; i<fields.Length; i+=2) b[fields[i]]=(byte)fields[i+1];
        return b;
    }
    static void Compare(byte[] b, int o, int n, PacketEntry entry, bool handled, bool valid) {
        bool actual;
        bool got = PacketSession.TryValidate(b,o,n,b[o+4],entry,out actual);
        if (got != handled || actual != valid)
            throw new Exception(string.Format("0x{0:X2} {1} offset={2} len={3}/{4} expected {5}/{6}, got {7}/{8}",
                b[o+4],entry,o,n,b.Length,handled,valid,got,actual));
    }
    static void Window(byte[] b, int o, int n) {
        bool valid;
        Compare(b,o,n,PacketEntry.Slice,true,Old.Slice(b,o,n));
        slice++;
        bool handled = Old.Shape(b,o,n,out valid);
        if (handled != (Array.IndexOf(ordinary,b[o+4]) >= 0)) throw new Exception("Legacy shape projection");
        Compare(b,o,n,PacketEntry.Shape,handled,valid);
        shape++;
    }
    static void Sample(byte[] b, bool? expected = null) {
        int n=b.Length, op=b[4];
        bool valid=Old.Whole(b);
        if (expected.HasValue && expected.Value != valid)
            throw new Exception(string.Format("Legacy seed 0x{0:X2} n={1} got {2}",op,n,valid));
        Compare(b,0,n,PacketEntry.Whole,true,valid);
        whole++;
        if (valid) accepted[op]=true; else rejected[op]=true;
        Window(b,0,n); // An exact buffer is still a Slice when so requested.
        foreach (int prefix in new int[] {0,11}) {
            byte[] padded=new byte[prefix+n+7];
            for (int i=0;i<padded.Length;i++) padded[i]=0xCD;
            Buffer.BlockCopy(b,0,padded,prefix,n);
            Window(padded,prefix,n);
        }
    }
    static void Seed(byte[] b, bool expected = true) {
        Sample(b,expected);
        foreach (int n in new int[] {8,b.Length-1,b.Length+1,1201}) {
            if (n < 8 || n == b.Length) continue;
            byte[] resized=new byte[n];
            Buffer.BlockCopy(b,0,resized,0,Math.Min(n,b.Length));
            Sample(resized);
        }
        // One-field probes, including version / count / GUID bytes and lobby tail.
        for (int i=5; i<Math.Min(b.Length,184); i++) {
            byte original=b[i];
            foreach (byte value in new byte[] {0,1,2,3,4,5,16,255}) {
                if (value==original) continue;
                b[i]=value;
                Sample(b);
            }
            b[i]=original;
        }
    }
    public static void Main() {
        Seed(Packet(2,24)); Sample(Packet(2,28),true);
        Seed(Packet(3,68,5,3,6,2,8,1,24,1,40,1,48,153,49,1));
        Seed(Packet(4,24),false); Seed(Packet(5,24),false);
        Seed(Packet(6,56,5,3,6,254,8,1,24,1,28,1,48,1));
        Seed(Packet(7,40,6,15,16,3,24,1));
        Seed(Packet(8,24,7,0)); Seed(Packet(8,40,6,5,24,1));
        foreach (int n in new int[] {40,44,60,64,80}) Seed(Packet(9,n));
        Seed(Packet(0x0D,124,6,1)); Sample(Packet(0x0D,124,6,2),true);
        Seed(Packet(0x0E,104,5,1,8,1,12,1,16,1,32,1,48,1,72,4));
        Seed(Packet(0x0E,106,5,4,8,1,12,1,16,1,32,1,48,1,64,2));
        Seed(Packet(0x0E,172,5,7,8,1,12,1,16,1,32,1,48,1,64,64,67,128,105,1));
        byte[] batch=Packet(0x2C,28,5,1,6,2,7,0,8,8,18,8);
        Packet(0x10,8).CopyTo(batch,10);
        Packet(0x10,8).CopyTo(batch,20);
        Seed(batch); // structural scan, not inner gameplay validation
        batch[14]=0x2C; Sample(batch,false);
        Seed(Packet(0x37,13,6,1,8,1,12,5));
        Seed(Packet(0x37,20,8,1));
        Sample(Packet(0x37,20,8,1,14,192,15,127),false); // NaN
        Seed(Packet(0x54,1164,6,4,7,2,13,255));
        Sample(Packet(0x54,1164,6,4,7,255,13,2),false);
        Seed(Packet(0x62,60)); Seed(Packet(0x63,24,7,0));
        Seed(Packet(0x7E,24)); Seed(Packet(0x83,24));
        Seed(Packet(0xA5,24,5,1,6,1,8,1,12,1));
        Seed(Packet(0xA6,184,6,1,8,1,144,3,148,1,149,32));
        Seed(Packet(0xA7,24,5,1,8,1,12,1));
        Seed(Packet(0xA8,32,5,1,6,24)); Sample(Packet(0xA8,9,5,1,6,1),true);
        Seed(Packet(0xA9,24,5,1,8,1));
        Seed(Packet(0xAA,24,8,1,12,1));
        Seed(Packet(0xAB,40,6,1,24,1));
        Seed(Packet(0xC5,24,6,1,7,2));
        Seed(Packet(0xC5,24,6,2,11,12)); Seed(Packet(0xC5,76,6,2,11,64));

        for (int i=0; i<256; i++) {
            if (Array.IndexOf(owned,(byte)i)>=0) {
                if (!rejected[i] || accepted[i]!=(i!=4 && i!=5))
                    throw new Exception("Missing positive/negative coverage: " + i);
                continue;
            }
            foreach (PacketEntry entry in Enum.GetValues(typeof(PacketEntry))) {
                Compare(Packet(i,24),0,24,entry,false,false);
                outside++;
            }
        }
        Console.WriteLine("PASS B01 25/25 Shape=6+19 Whole={0} Slice={1} Shape={2} differential={3} outside={4} total={5}",
            whole,slice,shape,whole+slice+shape,outside,whole+slice+shape+outside);
    }
}}
'@

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
$parent = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$tmp = Join-Path $parent ("etgm-b01-session-$PID-" + [Guid]::NewGuid().ToString('N'))
$src = Join-Path $tmp 'Session.cs'
$exe = Join-Path $tmp 'Session.exe'
$saveTemp,$saveTmp = $env:TEMP,$env:TMP
$null = New-Item -ItemType Directory -Path $tmp
try {
    $env:TEMP = $env:TMP = $tmp
    [IO.File]::WriteAllText($src,$program,[Text.UTF8Encoding]::new($true))
    Write-Host "Baseline=$Baseline bare-2C=static-rejection $csc /langversion:5"
    & $csc /nologo /langversion:5 /target:exe "/out:$exe" $src
    if ($LASTEXITCODE) { throw "C# 5 compiler exit $LASTEXITCODE" }
    & $exe
    if ($LASTEXITCODE) { throw "Session differential exit $LASTEXITCODE" }
} finally {
    $env:TEMP,$env:TMP = $saveTemp,$saveTmp
    [IO.File]::Delete($exe)
    [IO.File]::Delete($src)
    [IO.Directory]::Delete($tmp)
}
