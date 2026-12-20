#requires -Version 7.0
param([ValidateSet('68f9f7f9','68f9f7f98818be122b3e271238a0345cee4ea23c')][string]$Baseline = '68f9f7f9')
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../../../contracts/PacketDomainProjection.ps1')
$csc = Join-Path $env:windir 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
if (!(Test-Path -LiteralPath $csc)) { $csc = Join-Path $env:windir 'Microsoft.NET/Framework/v4.0.30319/csc.exe' }
if (!(Test-Path -LiteralPath $csc)) { throw 'Requires .NET Framework 4.x csc.exe' }

$map = @(Get-PacketDomainMap B06)
$ops = @($map.Opcode | Sort-Object -Unique)
if ($ops.Count -ne 46 -or ($map | Where-Object Special)) { throw 'Expected 46 ordinary B06 opcodes' }
$wireFiles = 'PacketSlice','PersonalCoinRules','ConsumablePickupVfxWire','RatTheftWire','CoinBaselineWire',
    'NpcOxSourceWire','NpcDoctorWire','NpcTutorialWire','ShrineRules','ShrineMeta','HeartStorageWire',
    'ChestCarryWire','BelloReactionWire' | ForEach-Object { "EtgMultiplayer$_.cs" }
$plugin = 'EtgMultiplayer.EtgMultiplayerPlugin'
$nl = [Environment]::NewLine

# Retain the actual switch preambles, grouped statements, defaults and range
# routing. Only remove labels outside B06 and blocks left with no labels.
function Select-EconomySwitch($Member, $Labels) {
    $switches = @($Member.Node.Body.Statements | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.SwitchStatementSyntax]
    })
    if ($switches.Count -ne 1) { throw "Cannot project $($Member.Id)" }
    $node = $switches[0]
    $Member.Source.Substring(0, $node.OpenBraceToken.Span.End - $Member.Start)
    foreach ($section in $node.Sections) {
        $kept = @($section.Labels | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.DefaultSwitchLabelSyntax] -or
                $Labels.Contains($_.Value.ToString())
        })
        if (!$kept.Count) { continue }
        foreach ($label in $kept) { $label.ToString() }
        $section.Statements.ToString()
    }
    $Member.Source.Substring($node.CloseBraceToken.Span.Start - $Member.Start)
}

function Get-LegacyMethods($Index, $Cases, $Labels) {
    Select-EconomySwitch $Cases.Members.Whole $Labels
    $Cases.Members.Slice.Source
    $Cases.Members.Range.Source
    # Includes the main Shape and all six buckets, even the two with no B06 labels.
    foreach ($member in $Cases.Shape.Values.Member | Sort-Object Id -Unique) {
        Select-EconomySwitch $member $Labels
    }
    foreach ($name in 'IsCompleteCoinPacket','IsCompletePickupStatePacket','IsCompleteSellPickupPacket',
        'IsCompleteSellControlPacket','IsCompleteSimpleCoin','IsCompleteSimplePickupState',
        'IsCompleteSimpleSellPickup','IsCompleteSimpleSellControl','CopyPacket') {
        (Get-TestMember -Index $Index -TypeName $plugin -Kind Method -Name $name).Source
    }
    (Get-TestMember -Index $Index -Id "T:$plugin.CompletePacketScratch").Source
    (Get-TestMember -Index $Index -Id "F:$plugin.MsgWorldEnvelope").Source
    # No B06 sample may be routed to the envelope fallback.
    @'
    private static bool IsCompleteWorldEnvelopeRange(byte[] data, int offset, int length)
    {
        throw new InvalidOperationException("Unexpected envelope fallback");
    }
    internal static bool Whole(byte[] data) { return IsCompletePacket(data); }
    internal static bool Slice(byte[] data, int offset, int length) { return IsCompletePacket(data, offset, length); }
    internal static bool Shape(byte[] data, int offset, int length, byte op, out bool valid)
    {
        return TryValidatePacketShape(data, offset, length, op, out valid);
    }
'@
}

# Separate namespaces keep the Git and worktree Wire classes and constants
# independent. Nothing from the current old dispatch tables is required.
function Get-EconomySource($Index, [string]$Side, $Methods) {
    $trees = @{}
    foreach ($tree in $Index.Compilation.SyntaxTrees) {
        $file = [IO.Path]::GetFileName($tree.FilePath)
        if ($file -in $wireFiles) { $trees.Add($file,$tree) }
    }
    foreach ($file in $wireFiles) {
        if (!$trees[$file]) { throw "$Side missing $file" }
        "namespace $Side {"
        $trees[$file].GetRoot().ToFullString()
        '}'
    }
    "namespace $Side.EtgMultiplayer {"
    'using System;'
    if ($Side -ceq 'Candidate') {
        $domain = Get-TestMember -Index $Index -Id 'T:EtgMultiplayer.PacketEconomy'
        foreach ($using in $domain.Node.Parent.Usings) { $using.ToString() }
        (Get-TestMember -Index $Index -Id 'T:EtgMultiplayer.PacketEntry').Source
        Get-PacketRevisionOwner $Index
        foreach ($owner in 'CoinWire','PickupWire','ActiveItemWire','CloverWire','SellWire','EnvironmentWire','MagnificenceWire','SpiceWire') {
            (Get-TestMember -Index $Index -Id "T:EtgMultiplayer.$owner").Source
        }
        $domain.Source
        'internal static class PacketInput {'
        (Get-TestMember -Index $Index -Id 'M:EtgMultiplayer.PacketInput.Slice(System.Byte[],System.Int32,System.Int32)').Source
        '}'
    }
    'public static class WireProtocol {'
    if ($Side -ceq 'Candidate') { foreach ($field in 'BasePacketSize','MaxPeers') { (Get-TestMember -Index $Index -Id "F:EtgMultiplayer.WireProtocol.$field").Source } }
    $wireIds = 'Revision','Magic','EnvelopeSize','DatagramBudget','MaxInnerPayload','MsgWorldEnvelope' |
        ForEach-Object { "F:EtgMultiplayer.WireProtocol.$_" }
    (New-TestProjection -Index $Index -MemberIds $wireIds).Code
    '}'
    (Get-TestMember -Index $Index -Id 'T:EtgMultiplayer.NpcTradeCommand').Source
    'internal static class NpcTradeCodec {'
    (Get-TestMember -Index $Index -Id 'F:EtgMultiplayer.NpcTradeCodec.MaxBytes').Source
    '} internal static class NpcTradeWire {'
    $tradeIds = 'F:EtgMultiplayer.NpcTradeWire.Request','F:EtgMultiplayer.NpcTradeWire.Header',
        'M:EtgMultiplayer.NpcTradeWire.Complete(System.Byte[])',
        'M:EtgMultiplayer.NpcTradeWire.CompleteRange(System.Byte[],System.Int32,System.Int32)'
    (New-TestProjection -Index $Index -MemberIds $tradeIds).Code
    if ($Side -ceq 'Candidate') { '} }'; return }
    '} public partial class EtgMultiplayerPlugin {'
    if ($Side -ceq 'Candidate') {
        $fields = @([regex]::Matches(((@($domain.Source) + @($Methods)) -join $nl),'\bEtgMultiplayerPlugin\.(\w+)') |
            ForEach-Object { $_.Groups[1].Value } | Where-Object { $_ -ne 'IsFinite' } | Sort-Object -Unique)
        $fields += 'CloverHoldingFlag','ChestFriendshipHoldingFlag','BankBagHoldingFlag'
    } else {
        $fields = @(
            $labels | Where-Object { $_ -notmatch '\.' }
            'Magic','ProtocolRevision','PacketSize','MaxPeers','ActiveItemUseDatagramSize',
            'CloverHoldingFlag','ChestFriendshipHoldingFlag','BankBagHoldingFlag','RewardPassiveHoldingMask',
            'MaxPickupStateBytes','PickupHeaderSize','PickupSpawnLength','PickupStateMinimum','SellPickupTailSize',
            'EnvironmentTriggered','EnvironmentSellPit','SellBeginAck','SellPitStage','SellPitAck',
            'MagnificenceStateSize','MagnificencePickupSize'
            'Spawn','Claim','Grant','Remove','GrantAck','Ledger','Announce','Adopt','Result' |
                ForEach-Object { "Coin$($_)PacketSize" }
        )
    }
    $ids = @($fields | ForEach-Object { "F:$plugin.$_" })
    if ($Side -cne 'Candidate') { $ids += "M:$plugin.IsFinite(System.Single)" }
    (New-TestProjection -Index $Index -MemberIds $ids).Code
    $Methods
    '} }'
}

$before = New-PacketDomainIndex -Baseline $Baseline
$cases = Get-PacketLegacyCases $before
$labels = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach ($op in $ops) {
    if (!$cases.Whole[$op] -or !$cases.Shape[$op] -or $cases.Shape[$op].Name -cne $cases.Whole[$op].Name -or
        !$labels.Add($cases.Whole[$op].Name)) { throw ('Missing or inconsistent B06 entry 0x{0:X2}' -f $op) }
}
$legacy = Get-LegacyMethods $before $cases $labels
$oldCode = (Get-EconomySource $before Legacy $legacy) -join $nl
$before = $cases = $legacy = $null

$after = New-PacketDomainIndex
$validator = Get-PacketDomainValidator $after B06
$actual = @(Get-PacketOuterCases $after $validator | ForEach-Object Opcode | Sort-Object)
if (($actual -join ',') -ne ($ops -join ',')) { throw 'PacketEconomy owner set mismatch' }
$current = @(
    'internal static class EconomyPacketAccess {'
    $used = [regex]::Matches((Get-TestMember -Index $after -Id 'T:EtgMultiplayer.PacketEconomy').Source,'\bPort\.(\w+)') |
        ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique
    foreach ($name in $used) { (Get-TestMember -Index $after -Id "F:$plugin.EconomyPacketAccess.$name").Source }
    '}'
)
$newCode = ((Get-EconomySource $after Candidate @()) -join $nl).Replace('global::EtgMultiplayer.', 'global::Candidate.EtgMultiplayer.')
$after = $null

$fixture = @'
namespace Offline
{
    using System;
    using Old = Legacy.EtgMultiplayer.EtgMultiplayerPlugin;
    using Entry = Candidate.EtgMultiplayer.PacketEntry;
    using Domain = Candidate.EtgMultiplayer.PacketEconomy;

    internal static class EconomyTests
    {
        private static readonly byte[] Owned = { B06_CODES };
        private static readonly int[] Seen = new int[256];
        private static int samples, comparisons, outside;

        private static byte[] Form(byte op, int size, byte slot = 0, byte kind = 0, byte revision = 255)
        {
            byte[] data = new byte[size];
            Put(data, 0, 0x4D475445);
            data[4] = op;
            data[5] = slot;
            data[6] = kind;
            data[7] = revision;
            return data;
        }

        private static void Put(byte[] data, int index, int value)
        {
            Buffer.BlockCopy(BitConverter.GetBytes(value), 0, data, index, 4);
        }

        private static void Float(byte[] data, int index, float value)
        {
            Buffer.BlockCopy(BitConverter.GetBytes(value), 0, data, index, 4);
        }

        private static void Compare(byte[] data, int offset, int length, Entry entry, bool expected)
        {
            byte op = data[offset + 4];
            bool oldValid, newValid;
            bool oldHandled = true;
            if (entry == Entry.Whole) oldValid = Old.Whole(data);
            else if (entry == Entry.Slice) oldValid = Old.Slice(data, offset, length);
            else oldHandled = Old.Shape(data, offset, length, op, out oldValid);
            bool handled = Domain.TryValidate(data, offset, length, op, entry, out newValid);
            if (!oldHandled || oldValid != expected || handled != oldHandled || newValid != oldValid)
                throw new Exception(String.Format("0x{0:X2} {1} offset={2} length={3}/{4} sample={5} expected={6} old={7}/{8} new={9}/{10}",
                    op, entry, offset, length, data.Length, samples, expected, oldHandled, oldValid, handled, newValid));
            comparisons++;
        }

        private static void Check(byte[] data, bool expected)
        {
            samples++;
            int n = data.Length;
            Seen[data[4]] |= expected ? 1 : 2;
            Compare(data, 0, n, Entry.Whole, expected);
            Compare(data, 0, n, Entry.Slice, expected);
            Compare(data, 0, n, Entry.Shape, expected);
            foreach (int start in new int[] { 0, 17 })
            {
                byte[] buffer = new byte[start + n + 11];
                for (int i = 0; i < buffer.Length; i++) buffer[i] = 0x77;
                Buffer.BlockCopy(data, 0, buffer, start, n);
                Compare(buffer, start, n, Entry.Slice, expected);
                Compare(buffer, start, n, Entry.Shape, expected);
            }
        }

        private static void Fixed(byte[] data)
        {
            Check(data, true);
            byte[] copy = (byte[])data.Clone();
            Array.Resize(ref copy, data.Length + 1);
            Check(copy, false);
            Array.Resize(ref copy, data.Length - 1);
            Check(copy, false);
        }

        private static void Coins()
        {
            byte[] p = Form(0x1C, 35, 255, 1, 0);
            Put(p, 25, 1);
            Fixed(p);
            p[6] = 2; Fixed(p);
            p = Form(0x1E, 14, 1, 3);
            Put(p, 8, 1); p[12] = 78; Fixed(p);
            p[6] = 1; p[12] = 73; Fixed(p);
            foreach (byte kind in new byte[] { 1, 2, 3 })
            {
                p = Form(0x38, 22, kind); Put(p, 8, 1); Fixed(p);
            }

            // All nine body sizes exclude the trailing 64-bit coin generation.
            byte[] codes = { 0x40, 0x41, 0x42, 0x43, 0x44, 0x45, 0x46, 0x47, 0x4A };
            int[] bodies = { 38, 22, 65, 15, 51, 65, 38, 22, 37 };
            for (int i = 0; i < codes.Length; i++)
            {
                int n = bodies[i];
                p = Form(codes[i], n + 8, 255, 0, 0);
                p[n] = 1; Fixed(p);
                p[n] = 0; Check(p, false);
                p[n + 7] = 1; Check(p, true);
                p[5] = 0; Check(p, false);
            }
            foreach (int size in new int[] { 54, 1024, 1025 })
            {
                int offset = size > 1024 ? 1024 : 0;
                p = Form(0x4B, 64 + size - offset, 255, 0, 0);
                Put(p, 8, 1); Put(p, 16, size); Put(p, 20, offset); Put(p, 24, 1);
                Fixed(p);
            }
        }

        private static void Pickups()
        {
            foreach (byte op in new byte[] { 0x50, 0x51, 0x53 })
            {
                foreach (int n in new int[] { 30, 31, 900, 901 })
                {
                    byte[] state = Form(op, 40 + n);
                    Put(state, 20, n);
                    if (n == 30 || n == 901) { Check(state, false); continue; }
                    Fixed(state);
                    state[23] = 1; Check(state, op == 0x51);
                    state[22] = 255; Check(state, op != 0x50);
                    state[23] = 2; Check(state, op == 0x51);
                }
            }
            foreach (byte op in new byte[] { 0x52, 0x55, 0x56, 0x57, 0x58, 0x59, 0x5A })
                Fixed(Form(op, 24, 1, 0, 0));
            foreach (byte op in new byte[] { 0x5B, 0x5E, 0x5F })
            {
                byte[] active = Form(op, 28);
                Fixed(active); active[7] = 0; Check(active, false);
            }
            byte[] p = Form(0x5C, 12, 1, 7);
            Put(p, 8, 1); Fixed(p);
            p[5] = 0; Check(p, false); p[5] = 3; Check(p, true);
            p[6] = 8; Check(p, false);
            p = Form(0xEB, 12, 0, 4);
            Put(p, 8, 1); Fixed(p);
            p[6] = 5; Check(p, false);
            p[6] = 0; p[5] = 3; Check(p, true); p[5] = 4; Check(p, false);
            foreach (byte op in new byte[] { 0x8E, 0x8F })
            {
                p = Form(op, op == 0x8E ? 44 : 24, 1);
                Fixed(p); p[5] = 0; Check(p, false);
            }
        }

        private static void Sales()
        {
            foreach (int n in new int[] { 31, 900 })
            {
                int tail = 40 + n;
                byte[] p = Form(0x5D, tail + 8);
                Put(p, 20, n); Put(p, tail, 1); Fixed(p);
                Float(p, tail + 4, 0.5f); Check(p, true);
                Float(p, tail + 4, 1f); Check(p, true);
                Float(p, tail + 4, -0.25f); Check(p, false);
                Float(p, tail + 4, 1.25f); Check(p, false);
                Float(p, tail + 4, Single.NaN); Check(p, false);
                Float(p, tail + 4, Single.PositiveInfinity); Check(p, false);
                Float(p, tail + 4, Single.NegativeInfinity); Check(p, false);
                Float(p, tail + 4, 0.5f); Put(p, tail, 0); Check(p, false);
            }
            foreach (byte kind in new byte[] { 1, 2, 3 })
            {
                for (int stage = 0; stage <= 4; stage++)
                {
                    byte[] p = Form(0x64, kind == 2 ? 40 : 24, 0, kind);
                    Put(p, 8, 1); Put(p, 12, stage);
                    if (kind == 2) { p[24] = 5; p[25] = 16; Float(p, 28, stage); }
                    if (stage < 1 || stage > (kind == 1 ? 1 : 3)) { Check(p, false); continue; }
                    Fixed(p);
                    if (kind != 2) continue;
                    Float(p, 28, 1.5f); Check(p, false);
                    Float(p, 28, 3f); Check(p, true);
                    Float(p, 16, Single.MinValue); Float(p, 20, Single.MaxValue); Check(p, true);
                    Float(p, 16, Single.MaxValue); Float(p, 20, Single.MinValue); Check(p, true);
                    foreach (float bad in new float[] { Single.NaN, Single.PositiveInfinity, Single.NegativeInfinity })
                    {
                        Float(p, 16, bad); Float(p, 20, 2f); Check(p, false);
                        Float(p, 16, 1f); Float(p, 20, bad); Check(p, false);
                    }
                }
            }
        }

        private static void ShrinesAndStorage()
        {
            byte[] p = Form(0x96, 32);
            Put(p, 8, 1); Put(p, 12, 1); Put(p, 24, 1); Put(p, 28, 1);
            Fixed(p);
            Array.Resize(ref p, 51);
            p[6] = 1; Put(p, 24, 12); p[32] = 1; p[33] = 1; p[50] = 9;
            Fixed(p);
            p = Form(0x97, 31);
            Put(p, 8, 1); Put(p, 13, 1); Put(p, 18, 1); Fixed(p);
            p = Form(0x97, 31); p[12] = 5; p[22] = 63;
            Put(p, 18, 1); Put(p, 23, 2); Put(p, 27, 2); Fixed(p);
            Put(p, 27, 3); Check(p, false);
            p = Form(0x98, 18, 0, 1); Put(p, 8, 1); Put(p, 14, 1); Fixed(p);
            p = Form(0x98, 20, 1, 4); Put(p, 8, 1);
            for (byte i = 0; i < 4; i++) p[12 + i * 2] = i;
            Fixed(p); p[18] = 2; Check(p, false);
            p = Form(0x99, 17, 1); p[8] = 1; Put(p, 9, 1); Fixed(p);
            p[8] = 2; Fixed(p); Put(p, 9, 0); Check(p, false);
            p = Form(0x9A, 12, 1); Put(p, 8, 1); Fixed(p);
            p = Form(0x9B, 31, 1, 1); Put(p, 8, 1); Fixed(p);
            p = Form(0x9C, 17, 1, 1); Put(p, 8, 1); p[12] = 1; Fixed(p);
            p = Form(0x9C, 14); Put(p, 8, 1); p[12] = 3; Fixed(p);
            p = Form(0x9D, 31, 1, 1); Put(p, 8, 1); Fixed(p);
        }

        private static void Npcs()
        {
            byte[] p = Form(0x6A, 18, 1); Put(p, 8, 1); Fixed(p);
            p = Form(0x6A, 40, 2); Put(p, 8, 1); Fixed(p);
            p = Form(0x6B, 169); Put(p, 8, 1); Fixed(p);
            p = Form(0x6D, 20); Put(p, 8, 1); Fixed(p);
            foreach (byte op in new byte[] { 0xB3, 0xB4 })
            {
                p = Form(op, 84, 1, 1, 0);
                Put(p, 8, 1); Put(p, 24, 20); p[30] = 1;
                Fixed(p);
                p[6] = 5; Fixed(p);
                p[6] = 7; Check(p, op == 0xB4);
                p = Form(op, 65, 1, 5, 0);
                Put(p, 8, 1); Put(p, 24, 1101); p[28] = 1; p[30] = 2;
                Fixed(p);
            }
            // The historical Bello gate checks only the inclusive size interval.
            foreach (int size in new int[] { 19, 20, 21, 764, 765 })
                Check(Form(0xDF, size), size >= 20 && size <= 764);
        }

        public static void Main()
        {
            Coins(); Pickups(); Sales(); ShrinesAndStorage(); Npcs();
            for (int i = 0; i < 256; i++)
            {
                byte op = (byte)i;
                if (Array.IndexOf(Owned, op) >= 0)
                {
                    if (Seen[op] != 3) throw new Exception("Missing positive/negative coverage for " + op);
                    continue;
                }
                byte[] p = Form(op, 8);
                foreach (Entry entry in new Entry[] { Entry.Whole, Entry.Slice, Entry.Shape })
                {
                    bool valid;
                    if (Domain.TryValidate(p, 0, p.Length, op, entry, out valid) || valid)
                        throw new Exception("Unexpected ownership " + op + " " + entry);
                    outside++;
                }
            }
            Console.WriteLine("B06 PASS opcodes={0} samples={1} comparisons={2} outside={3} checks={4} failures=0",
                Owned.Length, samples, comparisons, outside, comparisons + outside);
            Console.WriteLine("Whole={0} Slice={1} Shape={1} (exact, padded, offset 17); non-owner Shape includes 23 specials",
                samples, samples * 3);
        }
    }
}
'@
$fixture = $fixture.Replace('B06_CODES', ($ops -join ','))
$scratch = Join-Path (Get-TestInputPlainItem ([IO.Path]::GetTempPath())).FullName ("etgm-b06-$PID-" + [Guid]::NewGuid().ToString('N'))
$source = Join-Path $scratch 'EconomyTests.cs'
$exe = Join-Path $scratch 'EconomyTests.exe'
$oldTmp = $env:TMP; $oldTemp = $env:TEMP
$null = New-Item -ItemType Directory -Path $scratch
try {
    $null = Get-TestInputPlainItem $scratch
    $env:TEMP = $env:TMP = $scratch
    [IO.File]::WriteAllText($source, ($oldCode,$newCode,$fixture -join $nl), [Text.UTF8Encoding]::new($true))
    Write-Host "B06 baseline=$Baseline compiler=$csc /langversion:5"
    & $csc /nologo /langversion:5 /target:exe /optimize+ /nowarn:0649 "/out:$exe" $source
    if ($LASTEXITCODE) { throw "csc exit $LASTEXITCODE" }
    & $exe
    if ($LASTEXITCODE) { throw "B06 comparison exit $LASTEXITCODE" }
} finally {
    $env:TMP = $oldTmp; $env:TEMP = $oldTemp
    $null = Get-TestInputPlainItem $scratch
    [IO.File]::Delete($exe)
    [IO.File]::Delete($source)
    [IO.Directory]::Delete($scratch)
}
