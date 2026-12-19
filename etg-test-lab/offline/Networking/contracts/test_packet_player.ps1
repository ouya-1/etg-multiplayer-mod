#requires -Version 7.0
param([ValidatePattern('^[0-9a-f]{8,40}$')][string]$Baseline = '68f9f7f9', [switch]$InMemory)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../../../contracts/PacketDomainProjection.ps1')
$owner = 'EtgMultiplayer.EtgMultiplayerPlugin'
$opcodes = @(Get-PacketDomainMap -Domain B02).Opcode
if ($opcodes.Count -ne 47) { throw 'Expected 47 B02 opcodes' }

# Freeze the old switches by value. The live projection needs neither the other
# five domains nor their old Range files, even after the common entry is wired.
$old = New-PacketDomainIndex -Baseline $Baseline
$cases = Get-PacketLegacyCases $old
$live = New-PacketDomainIndex
$validator = Get-PacketDomainValidator $live B02
$actual = @(Get-PacketOuterCases $live $validator)
if ($actual.Count -ne 47 -or (Compare-Object $opcodes $actual.Opcode)) { throw 'B02 ownership changed' }
foreach ($op in $opcodes) {
    if (!$cases.Whole[$op] -or !$cases.Shape[$op]) { throw "Missing legacy case $op" }
}

# Preserve dispatch order, guards, fallthrough, grouped statements, defaults
# and actual range routing. Remove only labels/sections outside this domain.
function Project-Switch($member, $table) {
    $keep = @($opcodes | ForEach-Object { $table[$_] } | Where-Object { $_.Member.Path -eq $member.Path -and $_.Member.Start -eq $member.Start })
    $switch = @($member.Node.Body.Statements | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.SwitchStatementSyntax] })
    if ($switch.Count -ne 1) { throw "Expected a single outer switch in $($member.Id)" }
    $switch = $switch[0]
    $keptCount = 0
    $parts = foreach ($section in $switch.Sections) {
        $labels = @($section.Labels | Where-Object { !$_.Value -or $_.Value.ToString() -cin $keep.Name })
        if ($labels.Count) {
            foreach ($label in $labels) {
                if ($label.Value) { $keptCount++ }
                $label.ToString()
            }
            foreach ($statement in $section.Statements) { $statement.ToString() }
        }
    }
    if ($keptCount -ne $keep.Count) { throw "Lost case in $($member.Name)" }
    $member.Source.Substring(0,$switch.OpenBraceToken.Span.End - $member.Start) + [Environment]::NewLine +
        ($parts -join [Environment]::NewLine) + [Environment]::NewLine +
        $member.Source.Substring($switch.CloseBraceToken.Span.Start - $member.Start)
}

function Project-Legacy {
    Project-Switch $cases.Members.Whole $cases.Whole
    $cases.Members.Slice.Source
    $cases.Members.Range.Source
    Project-Switch $cases.Members.Shape $cases.Shape
    foreach ($part in 'SimplePacket','LowWorld','MidWorld','BWorld','HighWorld','TopWorld') {
        $m = Get-TestMember -Index $old -TypeName $owner -Kind Method -Name "TryValidate$($part)Range"
        Project-Switch $m $cases.Shape
    }
    (Get-TestMember -Index $old -TypeName $owner -Kind Field -Name MsgWorldEnvelope).Source
    'private static bool IsCompleteWorldEnvelopeRange(byte[] data, int offset, int length) { throw new InvalidOperationException("Unexpected world fallback"); }'
}

function Project-Player($index, [string]$space) {
    $legacy = $space -eq 'Before'
    $validationMethods = 'IsCompleteRunStatsPacket','IsCompleteSpectrePhasePacket',
        'IsCompleteVitals0x34Packet','IsCompleteVitals0x35Packet','IsCompleteSuperhotPacket'
    'using System; using System.Collections.Generic; using System.Text; using System.Runtime.InteropServices;'
    if (!$legacy) {
        $packetInput = Get-PacketInputProjection $index
        "namespace $space {"
        $packetInput.Usings
        $packetInput.Source
        '}'
    }
    "namespace $space {"
    if (!$legacy) {
        $names = Get-TestMember -Index $index -Id 'T:EtgMultiplayer.PlayerNamePresentation'
        foreach ($using in $names.Node.Parent.Usings) { $using.ToString() }
        $domain = Get-TestMember -Index $index -Id 'T:EtgMultiplayer.PacketPlayer'
        foreach ($using in $domain.Node.Parent.Usings) { $using.ToString() }
        $dispatcher = Get-TestMember -Index $index -Id 'T:EtgMultiplayer.PacketValidationDispatcher'
        foreach ($using in $dispatcher.Node.Parent.Usings) {
            if ($using.Name.ToString() -ceq 'EtgMultiplayerPlugin.PacketValidationValues') { $using.ToString() }
        }
        # Project the packet-only members, not the Unity presentation flows.
        'internal static class SpectrePhaseFlow {'
        (Get-TestMember -Index $index -Id 'F:EtgMultiplayer.SpectrePhaseFlow.MsgSpectrePhase').Source
        '} internal static class PlayerNamePresentation {'
        foreach ($id in 'F:EtgMultiplayer.PlayerNamePresentation.MsgPlayerName',
            'F:EtgMultiplayer.PlayerNamePresentation.PlayerNameMaxBytes',
            'M:EtgMultiplayer.PlayerNamePresentation.IsCompletePlayerNamePacketSlice(EtgMultiplayer.PacketSlice)') {
            (Get-TestMember -Index $index -Id $id).Source
        }
        '}'
        $domain.Source
        'internal static class PacketValidationDispatcher {'
        foreach ($method in @('CopyPacket') + $validationMethods) {
            (Get-TestMember -Index $index -TypeName EtgMultiplayer.PacketValidationDispatcher -Kind Method -Name $method).Source
        }
        '}'
    }
    'public static class WireProtocol {'
    foreach ($field in 'Magic','Revision','DatagramBudget','EnvelopeSize','MaxInnerPayload','MsgPlayerPoseBatch','MsgWorldEnvelope') {
        (Get-TestMember -Index $index -TypeName EtgMultiplayer.WireProtocol -Kind Field -Name $field).Source
    }
    '}'
    foreach ($type in 'PacketSlice','ProjectileWire','RoomFootprint','RoomFootprintWire','PlayerPoseBatchWire',
        'PlayerStatsWire','CompanionsWire','PlayerImpactAudioRecord','PlayerImpactAudioPacket','PlayerImpactAudioWire',
        'PlayerBurnBurstWire','PlayerItemPoofWire','ScarfMeshWire','PlayerDustKind','PlayerDustEvent','PlayerDustWire',
        'PlayerArmorDropEvent','PlayerArmorDropWire','GunSoulResetWire') {
        (Get-TestMember -Index $index -Id "T:EtgMultiplayer.$type").Source
    }
    # Exclude Unity render/encode code; take both real entry methods and constants.
    foreach ($type in 'PlayerDownwellAfterImageWire','CompanionPetWire','PlayerBattleStandardWire','PlayerCosmicWire',
        'PlayerRageFaceWire','PlayerJetpackWire','GunLightWire','TalkingGunWire','PlayerCheeseWire',
        'PlayerCardboardWire','PlayerCigaretteWire') {
        $wire = Get-TestMember -Index $index -Id "T:EtgMultiplayer.$type"
        "internal static class $type {"
        foreach ($node in $wire.Node.Members) {
            if ('const' -cin $node.Modifiers.ValueText -or $node.Identifier.ValueText -cin 'Valid','ValidRange') {
                $node.ToString()
            }
        }
        '}'
    }
    'public static class MasteryHiddenFloorRules {'
    (Get-TestMember -Index $index -TypeName EtgMultiplayer.MasteryHiddenFloorRules -Kind Method -Name IsAdditionalSharedBossAchievement).Source
    '}'
    'public partial class EtgMultiplayerPlugin {'
    'private static EtgMultiplayerPlugin Instance;'
    $fields = @('Magic','ProtocolRevision','MaxPeers','PacketSize','PlayerStatePacketSize','WeaponFooterOffset',
        'WeaponSecondaryBlockSize','WeaponFooterSize','DeathPresentationSize','WeaponDescriptorSize','WeaponDescriptorKindGun',
        'CoopLifeRecordSize','StatsRecordSize','StatsSharesSize','StatsMaxShares','StatsShareSize','StatsCardSize',
        'StatsCardItemsSize','StatsMaxCardItems','StatsCardItemsTextBytes','StatsCardResourceBytes','StatsMaxRecordsPerPacket',
        'VitalsRecordSize','VitalsEquipBytes','PlayerViewportSize','PlayerNameMaxBytes','BossFlagRelayRetry','CharacterRelaySize',
        'NormalLichParadoxProgress','CoopPastCultistRewardProgress','sharedKillProgressStats','sharedBossFlags')
    if (!$legacy) {
        $fields += 'BossRecordSize','RoomRecordSize' # Declarations referenced by PacketValidationValues.
        'internal struct PlayerNamePort {'
        foreach ($name in 'Revision','MaxGuestSlots') {
            (Get-TestMember -Index $index -Id "F:$owner.PlayerNamePort.$name").Source
        }
        '}'
    }
    $fields += @($opcodes | ForEach-Object { $cases.Whole[$_].Name } | Where-Object { $_ -cmatch '^Msg' })
    $ids = @($fields | ForEach-Object { "F:$owner.$_" })
    (New-TestProjection -Index $index -MemberIds $ids).Code
    if ($legacy) { (Get-TestMember -Index $index -Id "T:$owner.CompletePacketScratch").Source }
    $methods = @('CopyPacket','ValidatePlayerPoseBatchPacket','IsFinite',
        'IsCompletePlayerViewportSlice','IsCompletePlayerNamePacketSlice','HuntProgressPacketValidSlice',
        'EnemyKillProgressPacketValidSlice','BossFlagProgressPacketValidSlice','UsesCurrentBossProgressCharacter')
    if ($legacy) {
        $methods += $validationMethods
        $methods += 'WeaponFooterValid','IsCompletePlayerViewport','IsCompletePlayerNamePacket',
            'HuntProgressPacketValid','EnemyKillProgressPacketValid','BossFlagProgressPacketValid'
    }
    foreach ($method in $methods) {
        (Get-TestMember -Index $index -TypeName $owner -Kind Method -Name $method).Source
    }
    # Partial declaration and implementation live in separate files.
    foreach ($tree in $index.Compilation.SyntaxTrees) {
        if ($tree.FilePath -notmatch 'EtgMultiplayer(BossFlagProgress|EnvMechanisms)\.cs$') { continue }
        foreach ($node in $tree.GetRoot().Members[0].Members) {
            if ($node.Identifier.ValueText -cne 'EtgMultiplayerPlugin') { continue }
            foreach ($member in $node.Members) {
                if ($member.Identifier.ValueText -ceq 'IncludeMasteryAchievement') { $member.ToString() }
            }
        }
    }
    if ($legacy) { Project-Legacy }
    else {
        foreach ($id in "T:$owner.PacketEntry","T:$owner.PlayerPacketAccess","T:$owner.PacketValidationValues") {
            (Get-TestMember -Index $index -Id $id).Source
        }
    }
    @'
    // Return handled/valid separately and observe the real thread-local 0A
    // scratch slot without replacing or instrumenting Copy.
    internal static int Probe(byte[] data, int offset, int length, int entry, bool instance)
    {
        if (!instance) Instance = null;
        else if (Instance == null) Instance = new EtgMultiplayerPlugin();
        byte opcode = data[offset + 4];
        byte[] slot = null;
        if (opcode == WireProtocol.MsgPlayerPoseBatch && length <= WireProtocol.DatagramBudget)
'@
    if ($legacy) { '            slot = CompletePacketScratch.Copy(new byte[length], 0, length);' }
    else { '            slot = PacketInput.BorrowCopy(new byte[length], 0, length);' }
    @'
        bool handled, valid;
'@
    if ($legacy) {
        @'
        handled = true;
        if (entry == 0) valid = IsCompletePacket(data);
        else if (entry == 1) valid = IsCompletePacket(data, offset, length);
        else handled = TryValidatePacketShape(data, offset, length, opcode, out valid);
'@
    } else {
        'handled = PacketPlayer.TryValidate(data, offset, length, opcode, (PacketEntry)entry, out valid);'
    }
    @'
        return (handled ? 1 : 0) | (valid ? 2 : 0) | (slot != null && slot[4] == opcode ? 4 : 0);
    }
} }
'@
}

$before = (Project-Player $old Before) -join [Environment]::NewLine
$after = ((Project-Player $live After) -join [Environment]::NewLine).Replace('global::EtgMultiplayer.', 'global::After.')
$deathSize = Get-TestMember -Index $live -Id 'F:EtgMultiplayer.PlayerPresentationRuntime.DeathPresentationSize'
$after += "`nnamespace EtgMultiplayer { using After; $(Get-PacketRevisionOwner $live) internal static class PlayerPresentationRuntime { $($deathSize.Source) } }"
# Only the external game enums are synthetic. Both sides share one mapping;
# the allowlists, achievement extension, parsers and all dispatch code are real.
$enums = foreach ($name in 'TrackedStats','Achievement','GungeonFlags','CharacterSpecificGungeonFlags') {
    $members = [regex]::Matches($before + $after, "\b$name\.([A-Z_0-9]+)") |
        ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique
    if (!$members) { throw "No references to $name" }
    "enum $name { " + ($members -join ', ') + ' }'
}

$harness = @'
using System;
using Old = Before.EtgMultiplayerPlugin;
using New = After.EtgMultiplayerPlugin;

static class PlayerMatrix
{
    static readonly int[] owned = { OPCODES };
    static readonly int[] checks = new int[3];
    static int packets, scratchChecks, excluded, accepted, rejected;
    static byte[] Packet(int op, int size, int a, int b, int c, params int[] fields)
    {
        byte[] p = new byte[size];
        BitConverter.GetBytes(Before.WireProtocol.Magic).CopyTo(p, 0);
        p[4] = (byte)op; p[5] = (byte)a; p[6] = (byte)b; p[7] = (byte)c;
        for (int i = 0; i < fields.Length; i += 2) p[fields[i]] = checked((byte)fields[i+1]);
        return p;
    }

    static byte[] Resize(byte[] p, int size)
    {
        byte[] result = new byte[size];
        Array.Copy(p, result, Math.Min(p.Length, size));
        return result;
    }

    static byte[] Batch(int count)
    {
        byte[] pose = Seed(1);
        byte[] packet = new byte[8 + count * (6 + pose.Length)];
        byte[][] poses = new byte[count][];
        uint[] origins = new uint[count];
        for (int i = 0; i < count; i++) { poses[i] = pose; origins[i] = (uint)(i + 1); }
        if (!Before.PlayerPoseBatchWire.TryEncodeBatch(packet, poses, origins, count, pose.Length))
            throw new Exception("pose batch seed");
        return packet;
    }

    static byte[] Seed(int op)
    {
        const byte r = Before.WireProtocol.Revision;
        switch (op)
        {
            case 0x01: return Packet(op, 96, 1, 0, 0, 32,r, 74,1, 83,10, 87,10);
            case 0x0A: return Batch(1);
            case 0x18: return Packet(op, 58, 0, r, 0);
            case 0x19: return Packet(op, 12, 0, r, 1);
            case 0x22: return Packet(op, 280, 0, 1, r);
            case 0x24: case 0xC8:
                return Packet(op, 194, 1, r, 1, 8,1, 12,1, 20,1, 24,1, 28,1, 33,1,
                    38,op == 0xC8 ? 1 : 0, 192,65, 193,66);
            case 0x25: return Packet(op, 44, r, 0, 0, 8,1, 12,1, 16,1, 20,1, 24,1);
            case 0x26: return Packet(op, 92, 1, r, 1, 16,1, 20,34);
            case 0x27: return Packet(op, 14, 1, r, 3, 12,1, 13,65);
            case 0x28: case 0x29: return Packet(op, 96, 1, r, 1, 16,1, 20,190, 92,25);
            case 0x2A: return Packet(op, 248, 1, r, 1, 16,1, 20,182, 21,1, 96,36, 172,37);
            case 0x2B: return Packet(op, 104, 1, r, 1, 18,1);
            case 0x2D: return Packet(op, 47, 1, r, 1, 12,1, 16,82, 17,1, 44,1, 46,65);
            case 0x34: return Packet(op, 124, 1, 0, 0);
            case 0x35: return Packet(op, 116, 0, 1, 0);
            case 0x60: return Packet(op, 256, 0, 4, 0);
            case 0x61: return Packet(op, 24, 0, 0, 0);
            case 0x65: return Packet(op, 85, 1, 0, r, 8,1, 12,1);
            case 0x66: return Packet(op, 86, 1, 1, r, 8,1, 16,1);
            case 0x68: case 0x69: return Packet(op, 188, 1, r, 0, 8,1, 12,1, 20,160, 26,1);
            case 0x7B:
                byte[] viewport = Packet(op, 44, 1, 0, r, 8,1);
                BitConverter.GetBytes(1f).CopyTo(viewport, 36);
                BitConverter.GetBytes(256f).CopyTo(viewport, 40);
                return viewport;
            case 0x81: return Packet(op, 24, 1, 0, r);
            case 0x82: return Packet(op, 9, 4, 1, r, 8,65);
            case 0x94: return Before.PlayerStatsWire.Build(Before.WireProtocol.Magic, 3, null, r);
            case 0x95: return Before.PlayerStatsWire.BuildSnapshot(Before.WireProtocol.Magic, 1, r,
                new int[] { 0, 1, 2, 3 }, null, 4);
            case 0x9E: return Packet(op, 44, 1, 1, r, 12,1, 16,1, 26,1, 31,1);
            case 0x9F: return Packet(op, 24, 1, 1, r, 12,1, 16,1, 20,1);
            case 0xC9: return Packet(op, 84, 1, 1, r, 12,1, 18,1, 36,65);
            case 0xD7: return Packet(op, 36, 1, 0, r, 8,1);
            case 0xD8: return Packet(op, 56, 1, 0, r, 8,1, 12,1, 16,1, 32,65);
            case 0xD9: case 0xFE: return Packet(op, 24, 0, 1, r, 8,1);
            case 0xDB: return Packet(op, 256, 20, 1, r, 8,180, 9,1, 12,1);
            case 0xDC: return Packet(op, 48, 1, 1, r, 8,1);
            case 0xE1: return Packet(op, 32, 1, 1, r, 8,1);
            case 0xE5: return Packet(op, 16, 0, 1, r, 8,1, 12,1);
            case 0xE6: case 0xE8: return Packet(op, 12, 0, 0, r, 8,1);
            case 0xE7: return Packet(op, 20, 0, 0, r, 8,1, 12,1, 16,(int)TrackedStats.ENEMIES_KILLED);
            case 0xE9: return Packet(op, 20, 12, 1, r, 8,1, 12,1, 16,1);
            case 0xEA: return Packet(op, 12, 12, 1, r, 8,1);
            case 0xF0: return Packet(op, 88, 1, 0, r, 24,1);
            case 0xF1: return Packet(op, 12, 1, 0, r);
            case 0xF2: return Packet(op, 16, 0, 0, r);
            default: throw new Exception("Missing positive seed " + op.ToString("X2"));
        }
    }

    static void Compare(byte[] packet, int offset, int length, int entry, bool instance, bool? expected)
    {
        int op = packet[offset+4];
        int prior = Old.Probe(packet, offset, length, entry, instance);
        int now = New.Probe(packet, offset, length, entry, instance);
        bool copy = op == 0x0A && entry != 0 && length <= Before.WireProtocol.MaxInnerPayload;
        if (op == 0x0A) scratchChecks++;
        if ((prior & 1) == 0 || prior != now || ((prior & 4) != 0) != copy
            || (expected.HasValue && ((prior & 2) != 0) != expected.Value))
            throw new Exception(String.Format("0x{0:X2} n={1} offset={2} capacity={3} entry={4} before={5} after={6} expected={7} copy={8}",
                op, length, offset, packet.Length, entry, prior, now, expected, copy));
        checks[entry]++;
        if ((prior & 2) == 0) rejected++; else accepted++;
    }

    static void Check(byte[] p, bool? expected = null, bool instance = true)
    {
        packets++;
        Compare(p, 0, p.Length, 0, instance, expected);
        // Exact arrays through Slice are not Whole. Also poison both sides of
        // borrowed storage so validations using the backing length do not pass.
        foreach (int offset in new int[] { -1, 0, 17 })
        {
            byte[] buffer = p;
            int start = Math.Max(0, offset);
            if (offset >= 0)
            {
                buffer = new byte[start + p.Length + 19];
                for (int i = 0; i < buffer.Length; i++) buffer[i] = 0xA5;
                Buffer.BlockCopy(p, 0, buffer, start, p.Length);
            }
            Compare(buffer, start, p.Length, 1, instance, expected);
            Compare(buffer, start, p.Length, 2, instance, expected);
        }
    }

    static void Boundaries()
    {
        const byte r = Before.WireProtocol.Revision;
        byte[] p = Packet(1, 96, 0, 0, 0, 32,r);
        Check(p, true);
        p[75] = 1; Check(p, false); // absent footprint requires all-zero coordinates
        p[74] = 1; p[75] = 0;
        BitConverter.GetBytes(1023).CopyTo(p, 83); Check(p, true);
        BitConverter.GetBytes(1024).CopyTo(p, 83); Check(p, false);
        Check(Batch(4), true);
        foreach (int n in new int[] {1163, 1164, 1165, 1200, 1201}) Check(Resize(Batch(1), n), false);
        Check(Packet(0x18, 58, 0, r, 1), true);
        Check(Packet(0x22, 1084, 0, 4, r), true);
        Check(Packet(0x22, 1352, 0, 5, r), false);
        Check(Packet(0x34, 125, 0, 0, 0), false);
        Check(Packet(0x35, 12, 0, 0, 0), true);
        Check(Packet(0x35, 428, 0, 4, 0), true);
        Check(Packet(0x35, 1201, 0, 4, 0), true);
        Check(Packet(0x35, 532, 0, 5, 0), false);
        Check(Seed(0x82), false, false);
        Check(Packet(0x82, 8, 0, 0, r), true);
        Check(Packet(0x82, 32, 4, 24, r), true);
        Check(Packet(0x82, 33, 4, 25, r), false);
        Check(Packet(0x82, 8, 5, 0, r), false);
        p = Seed(0x94); BitConverter.GetBytes(float.NaN).CopyTo(p, 9); Check(p, false);
        p = Seed(0x95); p[121] = 0; Check(p, false);
        foreach (int op in new int[] { 0xD9, 0xFE })
        {
            p = Seed(op);
            foreach (float scale in new float[] { 0f, 1f, -0.01f, 1.01f, float.NaN, float.PositiveInfinity, float.NegativeInfinity })
            {
                BitConverter.GetBytes(scale).CopyTo(p, 12);
                Check(p, scale == 0f || scale == 1f);
            }
            p = Seed(op); BitConverter.GetBytes(-1).CopyTo(p, 16);
            Check(p, op == 0xD9);
        }
        p = Packet(0xE5, 48, 0, 0, r, 8,1, 12,1);
        for (int i = 16; i < 48; i++) p[i] = (byte)'a';
        Check(p, true); p[47] = (byte)'A'; Check(p, false);
        p = Packet(0xE9, 25, 2, 1, r, 8,1, 12,1, 16,(int)CharacterSpecificGungeonFlags.CLEARED_BULLET_HELL, 20,1);
        Check(p, true); p[24] = 255; Check(p, false);
        Check(Packet(0xE9, 20, 1, 0, r, 8,1, 12,1, 16,(int)Achievement.PREFIRE_ON_MIMIC), true);
        Check(Packet(0xEA, 12, 12, 2, r, 8,1), false);
        Check(Packet(0xF0, 1080, 0, 0, r, 24,32), true);
        Check(Packet(0xF0, 1112, 0, 0, r, 24,33), false);
        for (int slot = 0; slot <= 5; slot++) Check(Packet(0xF1, 12, slot, 255, r), slot >= 1 && slot <= 4);
    }

    public static int Main()
    {
        try { Run(); return 0; }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
    }

    static void Run()
    {
        foreach (int op in owned)
        {
            byte[] p = Seed(op);
            if (p[4] != op) throw new Exception("Wrong seed opcode");
            Check(p, true);
            Check(Packet(op, 8, 0, 1, 0), false);
            Check(Resize(p, p.Length - 1));
            Check(Resize(p, p.Length + 1));
            for (int i = 5; i < p.Length; i++)
            {
                byte saved = p[i];
                foreach (byte b in new byte[] { 0, 1, 4, 255 })
                    if (b != saved) { p[i] = b; Check(p); }
                p[i] = saved;
            }
        }
        Boundaries();
        for (int op = 0; op < 256; op++)
        {
            if (Array.IndexOf(owned, op) >= 0) continue;
            byte[] p = Packet(op, 8, 0, 0, 0);
            for (int entry = 0; entry < 3; entry++)
            {
                if (New.Probe(p, 0, p.Length, entry, true) != 0) throw new Exception("Overclaim " + op.ToString("X2"));
                excluded++;
            }
        }
        Console.WriteLine("B02 PASS: {0}/47 opcodes, {1} packets, Whole={2} Slice={3} Shape={4}, matched={5} valid={6} invalid={7} scratchSubset={8} outside={9} differences=0",
            owned.Length, packets, checks[0], checks[1], checks[2], accepted + rejected, accepted, rejected, scratchChecks, excluded);
    }
}
'@
$harness = $harness.Replace('OPCODES', ($opcodes -join ', ')) + [Environment]::NewLine + ($enums -join [Environment]::NewLine)

# Optional file-free C# 5 entry for tickets with an exclusive write-set.
# Keep the Framework compiler and all matrix expectations as the default.
if ($InMemory) {
    $options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
        [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
    $trees = [Microsoft.CodeAnalysis.SyntaxTree[]]@(foreach ($unit in $before, $after, $harness) {
        [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([string]$unit, $options)
    })
    $refs = [Microsoft.CodeAnalysis.MetadataReference[]]@(foreach ($dll in (
        [AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES').Split([IO.Path]::PathSeparator) | Select-Object -Unique)) {
        [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($dll)
    })
    $settings = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new(
        [Microsoft.CodeAnalysis.OutputKind]::ConsoleApplication)
    $compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create(
        ('B02_' + [Guid]::NewGuid().ToString('N')), $trees, $refs, $settings)
    $stream = [IO.MemoryStream]::new()
    try {
        $emit = $compilation.Emit($stream)
        if (!$emit.Success) { throw (($emit.Diagnostics | Where-Object Severity -eq Error) -join [Environment]::NewLine) }
        $assembly = [Reflection.Assembly]::Load($stream.ToArray())
        $result = $assembly.EntryPoint.Invoke($null, $null)
        if ($result -ne 0) { throw "B02 in-memory matrix exit $result" }
    } finally { $stream.Dispose() }
    return
}

$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$parent = Get-TestInputPlainItem ([IO.Path]::GetTempPath())
$out = Join-Path $parent.FullName ("etgm-b02-player-$PID-" + [Guid]::NewGuid().ToString('N'))
$null = New-Item -Path $out -ItemType Directory
$cs = @('Before.cs','After.cs','PlayerMatrix.cs') | ForEach-Object { Join-Path $out $_ }
$exe = Join-Path $out 'PlayerMatrix.exe'
$temp = $env:TEMP
$tmp = $env:TMP
try {
    $env:TEMP = $env:TMP = $out
    [IO.File]::WriteAllText($cs[0], $before)
    [IO.File]::WriteAllText($cs[1], $after)
    [IO.File]::WriteAllText($cs[2], $harness)
    & $csc /nologo /langversion:5 /codepage:65001 /target:exe "/out:$exe" @cs
    if ($LASTEXITCODE) { throw "B02 csc exit $LASTEXITCODE" }
    & $exe
    if ($LASTEXITCODE) { throw "B02 matrix exit $LASTEXITCODE" }
} finally {
    $env:TEMP = $temp
    $env:TMP = $tmp
    $null = Get-TestInputPlainItem $out
    foreach ($file in ($cs + $exe)) {
        if (Test-Path -LiteralPath $file) { [IO.File]::Delete((Get-TestInputPlainItem $file).FullName) }
    }
    [IO.Directory]::Delete($out)
}
