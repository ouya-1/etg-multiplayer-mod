#requires -Version 7.0
param([ValidatePattern('^[0-9a-f]{8,40}$')][string]$Baseline = '68f9f7f9', [switch]$EnemyHitBatchAckWireOnly, [ValidateSet('Codec','WireAndCodec')][string]$MeshProjection)
$ErrorActionPreference = 'Stop'
if ($MeshProjection) {
    # Project the actual canonical validator and its association decoder, never a permissive fixture.
    $file=Join-Path $PSScriptRoot '../../../../src/Gameplay/ItemsAndOther/Runtime/EtgMultiplayerCompatBeamRelay.cs'
    $types=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($file)).GetRoot().Members.Members
    if ($MeshProjection -eq 'WireAndCodec') { ($types | Where-Object { $_.Identifier.ValueText -ceq 'CompatBeamMeshWire' }).ToString() }
    $codec=$types | Where-Object { $_.Identifier.ValueText -ceq 'CompatBeamMeshCodec' }
    'internal static class CompatBeamMeshCodec {'
    foreach ($name in 'AssociatedKind','AssociationTail','AssociationRole','TryNormalizeTrail','AssociationShape','ReadUInt16','ReadUInt32','PacketLength') {
        $members=@($codec.Members | Where-Object { $_.Identifier.ValueText -ceq $name -or $name -cin @($_.Declaration.Variables.Identifier.ValueText) })
        if ($members.Count -ne 1) { throw "Expected one CompatBeamMeshCodec.$name" }
        $members[0].ToString()
    }
    '}'
    return
}
function Test-PureCombatWire([string]$test, [string[]]$units, [string]$generatedSource) {
    $net=Join-Path $PSScriptRoot '../../../../src/Networking'
    $inputs=@()
    if (!$generatedSource) { $inputs+=Join-Path $PSScriptRoot ($test+'Tests.cs') }
    foreach ($unit in $units) { $inputs+=Join-Path $net $unit }
    $dir=Join-Path ([IO.Path]::GetTempPath()) ('ack-wire-'+[guid]::NewGuid().ToString('N'))
    [void][IO.Directory]::CreateDirectory($dir)
    $oldTemp,$oldTmp=$env:TEMP,$env:TMP
    $exe=Join-Path $dir 'Ack.exe'
    try {
        $env:TEMP=$env:TMP=$dir
        if ($generatedSource) {
            $src=Join-Path $dir ($test+'Tests.cs')
            [IO.File]::WriteAllText($src,$generatedSource)
            $inputs+=$src
        }
        & (Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe') /nologo /langversion:5 /optimize+ /target:exe "/out:$exe" @inputs
        if ($LASTEXITCODE) {throw "$test C#5 compile failed: $LASTEXITCODE"}
        & $exe
        if ($LASTEXITCODE) {throw "$test checks failed: $LASTEXITCODE"}
    } finally {
        $env:TEMP,$env:TMP=$oldTemp,$oldTmp
        if ([IO.File]::Exists($exe)) { [IO.File]::Delete($exe) }
        if ($generatedSource -and [IO.File]::Exists($src)) { [IO.File]::Delete($src) }
        [IO.Directory]::Delete($dir)
    }
}
$protocolUnits='EtgMultiplayerProtocol.cs','EtgMultiplayerReliableStream.cs'
Test-PureCombatWire 'EnemyHitBatchAckWire' (@('EtgMultiplayerEnemyHitBatchAckWire.cs') + $protocolUnits)
if ($EnemyHitBatchAckWireOnly) {return}
Test-PureCombatWire 'RocketPacketWire' (@('RocketPacketWire.cs','EtgMultiplayerPacketSlice.cs') + $protocolUnits)
. (Join-Path $PSScriptRoot '../../../contracts/PacketDomainProjection.ps1')
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
$commit = git --no-pager --no-optional-locks --no-replace-objects --no-lazy-fetch -C $root rev-parse --verify "$Baseline^{commit}"
if ($LASTEXITCODE -or $commit -cne '68f9f7f98818be122b3e271238a0345cee4ea23c') { throw 'Expected frozen baseline 68f9f7f9' }
$ops = @(Get-PacketDomainMap -Domain B03).Opcode
if ($ops.Count -ne 42) { throw 'B03 must own 42 opcodes' }
$plugin = 'EtgMultiplayer.EtgMultiplayerPlugin'
$old = New-PacketDomainIndex -Baseline $Baseline
$routes = Get-PacketLegacyCases $old
$labels = foreach ($op in $ops) {
    $row = $routes.Whole[$op]
    if (!$row -or ([bool]$routes.Shape[$op] -ne ($op -notin 0x39,0x3A))) { throw "Missing baseline route $op" }
    $row.Name
}
$frozenTail = (Get-TestMember -Index $old -TypeName $plugin -Kind Method -Name FreezeHitPacketValid).Source
$frozenFinite = (Get-TestMember -Index $old -TypeName $plugin -Kind Method -Name IsFinite).Source
$frozenKind = (Get-TestMember -Index $old -Id "F:$plugin.DirectGunStatus").Source
$freezeBytes = @'
using System;
namespace EtgMultiplayer {
internal static class FreezeBytes {
    static int checks;
    static void Compare(byte[] b,int start,int length) {
        if (FreezeHitWire.IsValid(b,start,length)!=FreezeHitPacketValid(b,start,length))
            throw new Exception("Freeze tail mismatch at " + start + "/" + length);
        checks++;
    }
    public static int Main() {
        Compare(null,0,-1);
        foreach (int o in new int[]{0,13}) {
            byte[] b = new byte[o+1200+8];
            for (int n=0;n<=1200;n++) Compare(b,o,n);
            foreach (int k in new int[]{0,1,2,3,4,5,6,7,8,9,10,255}) {
                Array.Clear(b,0,b.Length); b[o+32]=(byte)k; Compare(b,o,52);
                for (int j=1;j<20;j++) foreach (byte x in new byte[]{1,3,6,7,128,255}) {
                    b[o+32+j]=x; Compare(b,o,52); b[o+32+j]=0;
                }
                foreach (int j in new int[]{8,12}) foreach (float x in new float[]{-1f,float.NaN,float.PositiveInfinity,float.NegativeInfinity}) {
                    BitConverter.GetBytes(x).CopyTo(b,o+32+j); Compare(b,o,52);
                    Array.Clear(b,o+32+j,4);
                }
                b[o+52]=(byte)k; Compare(b,o,72); b[o+52]=8; Compare(b,o,72);
            }
        }
        Console.WriteLine("Plugin-free FreezeHit tail: " + checks + " byte comparisons against frozen predicate"); return 0;
    }
'@
Test-PureCombatWire 'FreezeHitWire' (@('FreezeHitWire.cs') + $protocolUnits) ($freezeBytes + [Environment]::NewLine + $frozenKind + [Environment]::NewLine + $frozenFinite + [Environment]::NewLine + $frozenTail + [Environment]::NewLine + '} }')
$now = New-PacketDomainIndex
# Compile the real mesh-wire declaration, not its pickup-map/scene file, with the complete
# protocol, reliable stream, slice and shot wire. No host aliases, fake enums or game assemblies.
$meshType=(Get-TestMember -Index $now -Id 'T:EtgMultiplayer.CompatBeamMeshWire').Source
$meshType += [Environment]::NewLine + ((& $PSCommandPath -MeshProjection Codec) -join [Environment]::NewLine)
$pure=@'
using System;
using System.Collections.Generic;
namespace EtgMultiplayer {
internal static class ShotMeshBytes {
    static int checks;
    static void Check(bool actual, bool expected, string what) {
        if (actual!=expected) throw new Exception("Shot/mesh shape: "+what);
        checks++;
    }
    static byte[] Data(int op,int offset,int len,int count) {
        byte[] d=new byte[offset+len+9];
        for(int i=0;i<d.Length;i++) d[i]=0xA5;
        BitConverter.GetBytes(WireProtocol.Magic).CopyTo(d,offset);
        d[offset+4]=(byte)op; d[offset+5]=0; d[offset+6]=(byte)count; d[offset+7]=255;
        return d;
    }
    static void Word(byte[] d,int at,int value) { BitConverter.GetBytes(value).CopyTo(d,at); }
    static void Half(byte[] d,int at,int value) { BitConverter.GetBytes((ushort)value).CopyTo(d,at); }
    static bool Shot(byte[] d,bool end,int o,int n,int peers) {
        return PlayerShotShapeWire.IsComplete(d,end,o,n,peers);
    }
    static bool Mesh(byte[] d,int o,int n) {
        return CompatBeamMeshWire.IsCompleteShape(new PacketSlice(d,o,n),WireProtocol.Revision);
    }
    public static int Main() {
        Check(Shot(null,false,0,-1,3),false,"null");
        foreach(int o in new int[]{0,17}) {
            foreach(bool end in new bool[]{false,true}) {
                int limit=end?240:20, stride=end?4:52, opcode=end?0x78:0x77;
                foreach(int count in new int[]{0,1,limit,limit+1}) {
                    int n=24+stride*count; byte[] d=Data(opcode,o,n,count);
                    Word(d,o+8,1); Word(d,o+12,0); Word(d,o+16,1);
                    bool within=count>=1 && count<=limit;
                    foreach(int slot in new int[]{0,2,3,4}) {
                        d[o+5]=(byte)slot;
                        foreach(int peers in new int[]{2,3}) Check(Shot(d,end,o,n,peers),within && slot<=peers,"slot/count");
                    }
                    d[o+5]=0; Check(Shot(d,!end,o,n,3),false,"wrong opcode");
                    Check(Shot(d,end,o,n-1,3),false,"truncated"); Check(Shot(d,end,o,n+1,3),false,"trailing");
                    if(!within) continue;
                    d[o]^=1; Check(Shot(d,end,o,n,3),false,"magic"); d[o]^=1;
                    d[o+7]=254; Check(Shot(d,end,o,n,3),false,"revision"); d[o+7]=255;
                    Word(d,o+8,0); Check(Shot(d,end,o,n,3),false,"zero sequence"); Word(d,o+8,-1);
                    Word(d,o+12,-1); Check(Shot(d,end,o,n,3),false,"negative floor"); Word(d,o+12,1);
                    Word(d,o+16,0); Check(Shot(d,end,o,n,3),false,"zero binding"); Word(d,o+16,-1);
                    Word(d,o+20,-1); Check(Shot(d,end,o,n,3),true,"opaque source/record");
                }
            }
            byte[] packed=Data(0x77,o,78,0x82); Word(packed,o+12,0); Half(packed,o+76,0);
            Check(Shot(packed,false,o,78,3),false,"ordinary packed");
            Check(ShotRecordLayout.IsCompleteAt(packed,o,78,0x77),true,"world packed");
            foreach(int kind in new int[]{0,2,3,4,255}) {
                // count, total, start, declared length, expected non-straight result
                int[,] cases={{1,0,0,80,0},{4,4,0,120,1},{72,76,0,1072,1},{4,76,72,120,1},
                    {32,2048,2016,512,1},{4,2048,2016,120,0},{4,2052,2048,120,0},{4,76,71,120,0},
                    {4,76,76,120,0},{4,8,0,120,0},{3,3,0,106,0},{0,0,0,64,0},{76,76,0,1128,0},{4,4,0,121,0}};
                for(int i=0;i<cases.GetLength(0);i++) {
                    int n=cases[i,3]; byte[] d=Data(0x79,o,n,cases[i,0]); d[o+20]=(byte)kind;
                    Half(d,o+26,cases[i,1]); Half(d,o+28,cases[i,2]);
                    Check(Mesh(d,o,n),kind==4 ? n==80 && cases[i,0]==1 : cases[i,4]==1,"generic/straight geometry");
                    d[o+7]=254; Check(Mesh(d,o,n),false,"mesh revision");
                    Check(Mesh(d,o,63),false,"short header");
                }
            }
        }
        Console.WriteLine("Plugin-free C#5 shot/mesh bytes PASS: "+checks+" decisions (padded offsets 0/17)");
        return 0;
    }
}
}
'@
Test-PureCombatWire 'ShotMesh' (@('PlayerShotShapeWire.cs','EtgMultiplayerPacketSlice.cs') + $protocolUnits) ($pure + [Environment]::NewLine + "namespace EtgMultiplayer { $meshType }")
$combatRules = Get-TestMember -Index $now -Id 'T:EtgMultiplayer.CombatPacketRules'
$validator = Get-TestMember -Index $now -TypeName 'EtgMultiplayer.CombatPacketRules' -Kind Method -Name TryValidate `
    -ParameterTypes System.Byte[],System.Int32,System.Int32,System.Byte,System.Boolean,System.Boolean,System.Boolean `
    -RefKinds None,None,None,None,None,None,Out
$modifiers = @($validator.Node.Modifiers | ForEach-Object ValueText)
if ($validator.Node.ReturnType.ToString() -cne 'bool' -or 'internal' -notin $modifiers -or 'static' -notin $modifiers) {
    throw 'Expected internal static bool CombatPacketRules.TryValidate'
}
$actual = @(Get-PacketOuterCases $now $validator)
if (($actual.Opcode | Sort-Object) -join ',' -cne ($ops -join ',')) { throw 'Wrong PacketCombat ownership' }

# Keep the legacy dispatch chain including its original guards, grouped statements,
# range buckets and defaults. Drop only the other domains' labels.
function Select-CombatSwitch($Member, $Table) {
    $switch = @($Member.Node.Body.Statements | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.SwitchStatementSyntax] })
    if ($switch.Count -ne 1) { throw "Unrecognized dispatch: $($Member.Id)" }
    $node = $switch[0]
    $keep = foreach ($op in ($ops + 0x2C)) {
        $case = $Table[$op]
        if ($case -and $case.Member.Path -ceq $Member.Path -and $case.Member.Start -eq $Member.Start) { $case.Name }
    }
    $body = foreach ($section in $node.Sections) {
        if ($section.Labels[0] -is [Microsoft.CodeAnalysis.CSharp.Syntax.DefaultSwitchLabelSyntax]) {
            $section.ToString()
            continue
        }
        $selected = @($section.Labels | Where-Object { $_.Value.ToString() -cin $keep })
        if ($selected.Count) {
            foreach ($label in $selected) { $label.ToString() }
            $section.Statements.ToString()
        }
    }
    $Member.Source.Substring(0,$node.OpenBraceToken.Span.End - $Member.Start)
    $body
    $Member.Source.Substring($node.CloseBraceToken.Span.Start - $Member.Start)
}

function Get-CombatProjection($Index, [bool]$Legacy) {
    # No game assembly: use the same external enum boundary as test_r36_a_combat.
    # All wire predicates, including the inner 0x20 check in 0x39, are production code.
    if ($Legacy) { 'namespace Before {' } else {
        $packetInput = Get-PacketInputProjection $Index
        'namespace After {'
        $packetInput.Usings
        (Get-TestMember -Index $Index -Id 'T:EtgMultiplayer.PacketEntry').Source
        $packetInput.Source
        (Get-TestMember -Index $Index -Id 'T:EtgMultiplayer.EnemyHitBatchAckWire').Source
        (Get-TestMember -Index $Index -Id 'T:EtgMultiplayer.RocketPacketWire').Source
        (Get-TestMember -Index $Index -Id 'T:EtgMultiplayer.PlayerShotShapeWire').Source
        (Get-TestMember -Index $Index -Id 'T:EtgMultiplayer.FreezeHitWire').Source
        '}'
        # Both files use the alias Port for different bridges. Preserve its lexical scope.
        'namespace After {'
        $combatRules.Node.Parent.Usings.ToString()
        $combatRules.Source
        '}'
        'namespace After {'
    }
    'enum DamageCategory { Unstoppable = 5 }'
    $types = @'
WireProtocol PacketSlice ShotRecordLayout EnvelopeCodec WireEnvelope ProjectileWire
StateFrameCoalesceWire ChannelId DeliveryKind TransportLane TransportPolicySource TransportOpcodePolicy EtgMultiplayerTransportPolicy
ProjectileResourceKey ProjectileDescriptorWire ProjectileDescriptorWire2 ProjectileDescriptorCatalog
InstantSlowWire InstantSlowFrame ICompatAttachedVfxResolver CompatAttachedVfxWire
CompatProjectileImpactVfxKind CompatProjectileImpactVfxEvent CompatProjectileImpactVfxRules CompatProjectileImpactVfxWire
CompatExploderVfxWire ICompatVisualAssetResolver CompatPersistentVisualAssetRegistry CompatPersistentVisualRecord
CompatPersistentVisualWire CompatWorldPointVfxWire ProjectileDestroyAudioWire BigShotgunWire BigShotgunFrame
CompatBeamMeshWire EnemyLaserWire DaggerReticleWire MimicBeamVertex AuthoredAudioDeliveryWire
ProjectileReflectionParticipant ProjectileReflectionLease ProjectileReflectionDeliveryRoute
ProjectileReflectionDeliveryWire ProjectileReflectionTransportWire GhostShotIntent GhostShotFrame GhostShotTerminal
GhostShotWire ChallengeFriendlyFireWire
'@
    foreach ($type in ($types.Trim() -split '\s+')) { (Get-TestMember -Index $Index -Id "T:EtgMultiplayer.$type").Source }
    if (!$Legacy) { & $PSCommandPath -MeshProjection Codec }
    # Exclude the Unity scene structs and writers, not the validation methods.
    foreach ($type in 'BlackHolePresentationWire','InstantSingleVisualWire','ProjectileReflectionObservationCodec') {
        $owner = Get-TestMember -Index $Index -Id "T:EtgMultiplayer.$type"
        "internal static class $type {"
        $wanted = if ($type -eq 'ProjectileReflectionObservationCodec') { 'Hash' } else { 'Valid','ValidRange' }
        foreach ($m in $owner.Node.Members) {
            if ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]) {
                if ($m.Identifier.ValueText -cin $wanted) { $m.ToString() }
            } elseif ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
                $type -ne 'ProjectileReflectionObservationCodec') { $m.ToString() }
        }
        '}'
    }

    # Counting entry visits distinguishes frame decoding from range validation
    # even when both return the same bool for a particular fragment.
    $beam = Get-TestMember -Index $Index -Id 'T:EtgMultiplayer.MimicBeamWire'
    $valid = Get-TestMember -Index $Index -TypeName EtgMultiplayer.MimicBeamWire -Kind Method -Name Valid
    $beam.Source.Insert($valid.Node.Body.OpenBraceToken.Span.End - $beam.Start,'FrameVisits++;').Insert(
        $beam.Node.OpenBraceToken.Span.End - $beam.Start,'internal static int FrameVisits;')

    'public partial class EtgMultiplayerPlugin {'
    $query = @{ Index=$Index; TypeName=$plugin; Kind='Method' }
    $fields = @'
Magic PacketSize MaxPeers ProtocolRevision MsgPlayerState MsgWorldEnvelope
EnemyHitInstantSingle EnemyHitBlackHoleNova EnemyHitNativeBlueGuon EnemyHitWolf EnemyHitNativePlayerExplosion
EnemyHitFreeze EnemyHitDevolver EnemyHitNativePlayerSword DirectGunStatus MaxHitAckRecords
PlayerShotHeaderSize PlayerShotRecordSize PlayerMeshHeaderSize PlayerMeshChunkVertices MaxPlayerMeshVertices
PlayerMeshVertexSize RocketHeaderSize BlankDatagramSize BlankCapabilityCountOffset BlankCapabilityIdsOffset
'@
    $members = foreach ($field in (($fields.Trim() -split '\s+') + @($labels | Where-Object { $_ -notmatch '\.' }))) {
        "F:$plugin.$field"
    }
    if ($Legacy) { $members += "T:$plugin.CompletePacketScratch","F:$plugin.hit32" }
    $methods = @(
        'IsFinite','FreezeHitPacketValid','IsCompletePlayerShotPacket',
        'IsCompleteRocketPacketSlice','IsCompletePlayerMeshSlice','TryPrepareWorldEnvelope'
    )
    if ($Legacy) {
        $methods += 'ValidateEnemyHitBatchAckRange','TryReadWorldPayload','IsCompleteWorldEnvelopeRange','TryValidatePacketRange',
            'CopyPacket','DevolverHitPacketValid','IsCompleteLowEnemyHit','ValidateEnemyHitBatchAckPacket',
            'IsCompleteRocketPacket','IsCompletePlayerMesh','IsCompleteProjectileRemoveRange',
            'ReadBatchHit','ValidHitHeader','ValidateEnemyHitBatchPacket'
    } else {
        $members += "T:$plugin.CombatPacketAccess"
        # Include the actual C#5 shot predicate and its wire constants, but not Unity lease services.
        'private static class PlayerShotLeasePolicy {'
        $leaseType = 'EtgMultiplayer.PlayerShotLeasePolicy'
        (New-TestProjection -Index $Index -MemberIds @("F:$leaseType.PlayerShotHeaderSize",(Get-TestMember -Index $Index -TypeName $leaseType -Kind Method -Name IsCompletePlayerShotPacket).Id)).Code
        'private static class Port {'
        $port = Get-TestMember -Index $Index -Id "T:$plugin.PlayerShotLeasePort"
        foreach ($f in $port.Node.Members) {
            if ($f -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and 'const' -in @($f.Modifiers | ForEach-Object ValueText)) { $f.ToString() }
        }
        '}}'
        $members += (Get-PacketEntryMembers $Index).Whole.Id
        $methods += 'IsCompletePacketCore','TryValidatePacketShape'
    }
    foreach ($name in $methods) { $members += (Get-TestMember @query -Name $name).Id }
    (New-TestProjection -Index $Index -MemberIds $members).Code

    if ($Legacy) {
        $world = Get-TestMember @query -Name IsWorldPayload
        $names = $labels + 'StateFrameCoalesceWire.Message'
        $tests = @($world.Node.Body.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.BinaryExpressionSyntax] -and
            $_.OperatorToken.Text -eq '==' -and $_.Left.ToString() -ceq 'type' -and $_.Right.ToString() -cin $names
        } | ForEach-Object { $_.ToString() })
        if (($tests | Sort-Object -Unique).Count -ne 43) { throw 'Unexpected world payload whitelist' }
        'private static bool IsWorldPayload(byte type) { return ' + ($tests -join ' || ') + '; }'

        Select-CombatSwitch $routes.Members.Whole $routes.Whole
        $routes.Members.Slice.Source
        Select-CombatSwitch $routes.Members.Shape $routes.Shape
        foreach ($part in 'SimplePacket','LowWorld','MidWorld','BWorld','HighWorld','TopWorld') {
            Select-CombatSwitch (Get-TestMember @query -Name "TryValidate$($part)Range") $routes.Shape
        }
        @'
        internal static bool Whole(byte[] d) { return IsCompletePacket(d); }
        internal static bool Slice(byte[] d, int o, int n) { return IsCompletePacket(d, o, n); }
'@
    } else {
        # The plugin entry points now forward to the namespace-level dispatcher.
        # Nest its selected real members beside the domain projections, so their
        # names resolve without exposing test-only entry points to production.
        (Get-TestMember -Index $Index -Id 'T:EtgMultiplayer.WorldEnvelopeStatus').Source
        (Get-TestMember -Index $Index -Id 'T:EtgMultiplayer.WorldEnvelopeReceiver').Source
        'private static class PacketValidationDispatcher {'
        foreach ($name in 'IsCompletePacket','IsCompletePacketCore','TryReadPacketOpcode','TryValidatePacketRange','TryValidatePacketShape','TryValidatePacketCore') {
            (Get-TestMember -Index $Index -TypeName 'EtgMultiplayer.PacketValidationDispatcher' -Kind Method -Name $name).Source
        }
        '}'
        # Keep the complete production dispatch chain. Outside B03 only the B01
        # aggregate (0x2C) is in scope; preserve each switch's real default.
        foreach ($domain in 'B01','B02','B04','B05','B06') {
            $method = Get-PacketDomainValidator $Index $domain
            $table = @{}
            foreach ($case in Get-PacketOuterCases $Index $method) { $table.Add($case.Opcode, $case) }
            if ($domain -eq 'B01' -and !$table.ContainsKey(0x2C)) { throw 'Missing B01 aggregate' }
            "private static class $($method.Node.Parent.Identifier.ValueText) {"
            Select-CombatSwitch $method $table
            '}'
        }
        @'
        internal static bool Probe(byte[] d, int o, int n, PacketEntry entry, out bool valid)
        {
            return CombatPacketRules.TryValidate(d, o, n, d[o + 4],
                entry == PacketEntry.Whole, entry == PacketEntry.Shape, out valid);
        }
'@
    }
    $pure = if ($Legacy) { 'IsCompleteWorldEnvelopeRange' } else { 'WorldEnvelopeReceiver.IsComplete' }
    @"
        internal static bool Shape(byte[] d, int o, int n, out bool valid)
        {
            return TryValidatePacketShape(d, o, n, d[o + 4], out valid);
        }

        internal static int World(byte[] d, int o, int n, out byte[] owned)
        {
            WireEnvelope envelope;
            int count;
            var parts = new StateFrameCoalesceWire.CoalescedSubPacket[2];
            bool pure = $pure(d, o, n);
            bool prepared = TryPrepareWorldEnvelope(d, o, n, parts, out envelope, out owned, out count);
            for (int i = 0; prepared && i < count; i++)
            {
                bool valid;
                if (!Shape(d, parts[i].Offset, parts[i].Length, out valid) || !valid)
                    throw new Exception("unexpected aggregate member");
            }
            return (pure ? 1 : 0) | (prepared ? 2 : 0) | (owned == null ? 0 : 4) | (count << 3);
        }
    }
}
"@
}

$prefix = @'
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Old = Before.EtgMultiplayerPlugin;
using New = After.EtgMultiplayerPlugin;
using Entry = After.PacketEntry;
'@
$candidate = (Get-CombatProjection $now $false) -join [Environment]::NewLine
$code = @($prefix; Get-CombatProjection $old $true; $candidate.Replace('global::EtgMultiplayer.PacketValidationDispatcher.', 'PacketValidationDispatcher.'))
$code += "namespace EtgMultiplayer { using After; $(Get-PacketRevisionOwner $now) }"
$code += 'static class CombatTest { static readonly byte[] Ops = new byte[] { ' + ($ops -join ',') + ' };'
$code += @'
    static readonly int[] Coverage = new int[256];
    static readonly Guid Session = new Guid("11111111-2222-3333-4444-555555555555");
    static int samples, worlds, checks, ownership, beamChecks;
    static string context;

    static void Expect(bool ok, string reason)
    {
        if (!ok) throw new Exception(context + " " + reason);
        checks++;
    }

    static byte[] P(int op, int size, params int[] edits)
    {
        byte[] p = new byte[size];
        BitConverter.GetBytes(Before.WireProtocol.Magic).CopyTo(p, 0);
        p[4] = (byte)op;
        p[7] = 255;
        for (int i = 0; i < edits.Length; i += 2) p[edits[i]] = (byte)edits[i + 1];
        return p;
    }

    static byte[] Edit(byte[] p, int index, int value)
    {
        byte[] copy = (byte[])p.Clone();
        copy[index] = (byte)value;
        return copy;
    }

    static byte[] Scalar(byte[] p, int at, float value)
    {
        BitConverter.GetBytes(value).CopyTo(p, at);
        return p;
    }

    static byte[] Pad(byte[] p, int offset, int tail)
    {
        byte[] b = new byte[offset + p.Length + tail];
        for (int i = 0; i < b.Length; i++) b[i] = 0xA5;
        p.CopyTo(b, offset);
        return b;
    }

    static void World(byte[] p, int? expected)
    {
        if (p.Length > Before.WireProtocol.MaxInnerPayload) return;
        byte[] envelope = Before.EnvelopeCodec.Write(p, Before.WireProtocol.ScopeOf(p[4]), 1, 1, Session, 1);
        byte[] a, b;
        byte[] d = Pad(envelope, 17, 9);
        int prior = Old.World(d, 17, envelope.Length, out a);
        int next = New.World(d, 17, envelope.Length, out b);
        if (p[4] == 0x21 || p[4] == 0x3A)
        {
            bool valid = p[4] == 0x21 ? After.EnemyHitBatchAckWire.ValidSingle(p, 0, p.Length)
                : After.EnemyHitBatchAckWire.ValidRange(p, 0, p.Length);
            Expect(next == (valid ? 3 : 0), "ACK envelope");
        }
        else Expect(prior == next, "envelope, prepare, ownership or batch count");
        if (expected.HasValue) Expect(next == expected.Value, "envelope=" + next);
        if (a != null)
        {
            Expect(a.Length == p.Length && b.Length == p.Length, "owned length");
            for (int i = 0; i < p.Length; i++)
                if (a[i] != p[i] || b[i] != p[i]) throw new Exception(context + " owned content");
        }
        worlds++;
    }

    static void Compare(byte[] p, bool? expected = null, int? envelope = null)
    {
        byte op = p[4];
        int n = p.Length;
        context = string.Format("sample={0} op=0x{1:X2} length={2} header={3:X2}/{4:X2}/{5:X2}",
            ++samples, op, n, p[5], p[6], p[7]);
        bool valid;
        Before.MimicBeamWire.FrameVisits = After.MimicBeamWire.FrameVisits = 0;
        bool ack = op == 0x21 || op == 0x3A;
        bool whole = op == 0x21 ? After.EnemyHitBatchAckWire.ValidSingle(p, 0, n)
            : op == 0x3A ? After.EnemyHitBatchAckWire.ValidRange(p, 0, n) : Old.Whole(p);
        Expect(New.Probe(p, 0, n, Entry.Whole, out valid) && valid == whole, "Whole");
        if (expected.HasValue) Expect(whole == expected.Value, "unexpected baseline Whole");
        Coverage[op] |= whole ? 1 : 2;

        // Slice is still Slice on an exact array. Also exercise both zero-offset
        // and nonzero-offset borrowed storage with nonzero guard bytes.
        for (int layout = 0; layout < 3; layout++)
        {
            int offset = layout == 2 ? 17 : 0;
            byte[] data = layout == 0 ? p : Pad(p, offset, 13);
            bool slice = ack ? whole : Old.Slice(data, offset, n);
            Expect(New.Probe(data, offset, n, Entry.Slice, out valid) && valid == slice, "Slice " + layout);
            Coverage[op] |= slice ? 4 : 8;
            bool oldValid;
            bool handled = Old.Shape(data, offset, n, out oldValid);
            if (op == 0x21) oldValid = whole;
            bool after = New.Probe(data, offset, n, Entry.Shape, out valid);
            Expect(handled == after && oldValid == valid, "Shape handled/valid " + layout);
            if (op == 0x39 || op == 0x3A) Expect(!after && !valid, "special leaked into Shape");
            else
            {
                Expect(handled, "legacy Shape not reached");
                Coverage[op] |= oldValid ? 16 : 32;
            }
        }
        World(p, envelope);
        if (op == 0xBA)
        {
            Expect(Before.MimicBeamWire.FrameVisits == 1 && After.MimicBeamWire.FrameVisits == 1,
                "exactly Whole must decode a frame");
            beamChecks++;
        }
    }

    static void Seed(byte[] p, int expectedEnvelope = 3)
    {
        Compare(p, true, expectedEnvelope);
        byte[] shorter = new byte[p.Length - 1];
        Array.Copy(p, shorter, shorter.Length);
        Compare(shorter, false);
        Compare(Pad(p, 0, 1));
        for (int i = 5; i < p.Length; i++) Compare(Edit(p, i, p[i] ^ 255));
    }

    static byte[] Batch(params byte[][] hits)
    {
        int size = 8;
        foreach (byte[] hit in hits) size += hit.Length + 1;
        byte[] p = P(0x39, size, 5,1, 6,hits.Length);
        int cursor = 8;
        foreach (byte[] hit in hits)
        {
            p[cursor++] = (byte)hit.Length;
            hit.CopyTo(p, cursor);
            cursor += hit.Length;
        }
        return p;
    }

    static byte[] Aggregate(byte[] a, byte[] b)
    {
        byte[] p = P(0x2C, 12 + a.Length + b.Length, 5,1, 6,2, 7,0);
        BitConverter.GetBytes((ushort)a.Length).CopyTo(p, 8);
        a.CopyTo(p, 10);
        BitConverter.GetBytes((ushort)b.Length).CopyTo(p, 10 + a.Length);
        b.CopyTo(p, 12 + a.Length);
        return p;
    }

    static void CheckOwners()
    {
        for (int op = 0; op <= 255; op++)
        {
            context = "owner 0x" + op.ToString("X2");
            byte[] sample = P(op, 8);
            foreach (Entry e in new Entry[] { Entry.Whole, Entry.Slice, Entry.Shape })
            {
                bool valid;
                bool owned = Array.IndexOf(Ops, (byte)op) >= 0
                    && (e != Entry.Shape || (op != 0x39 && op != 0x3A));
                Expect(New.Probe(sample, 0, 8, e, out valid) == owned && (owned || !valid), e.ToString());
                ownership++;
            }
        }
    }

    static void Hits()
    {
        Seed(P(0x20, 32));
        Seed(P(0x21, 26, 7,0, 8,1));
        Seed(P(0x21, 32, 6,1, 20,7, 24,1, 28,1));
        Seed(Scalar(P(0x21, 34, 6,1, 16,1, 20,17, 26,1), 12, 2f));
        Compare(P(0x21, 24, 8,1), false);
        Compare(P(0x21, 1201), false);
        foreach (int size in new int[] { 31, 32, 35, 36, 48, 52, 72 })
            for (int flags = 0; flags < 256; flags++) Compare(P(0x20, size, 6,flags));
        Compare(P(0x20, 52, 6,0x30, 32,8), true);
        Compare(P(0x20, 52, 6,0x30, 32,8, 35,1), false);
        Compare(P(0x20, 52, 6,4, 32,1), true);
        Compare(P(0x20, 52, 6,4, 32,1, 48,1), false);
        Compare(P(0x20, 72, 6,0x2C, 32,3, 33,3, 52,9), true);
        Compare(P(0x20, 72, 6,0x2C, 52,8), false);
        Compare(P(0x20, 1152, 6,0x2C), true);
        Compare(P(0x20, 1172, 6,0x2C), false);
        Compare(P(0x20, 1152, 6,0x28), true);
        Compare(P(0x20, 1168, 6,0x28), false);

        byte[] hit = Scalar(P(0x20, 32, 5,1, 7,0, 12,1), 16, 1f);
        byte[] ack = P(0x3A, 26, 6,1, 8,1);
        Seed(Batch(hit), 6);  // Pure envelope declines; preparation owns a copy.
        Seed(ack);            // The ACK takes the borrowed-range fast path.
        Compare(Batch(hit, P(0x20, 36, 5,1, 6,0x3C, 7,0, 12,2),
            P(0x20, 52, 5,1, 6,0x2C, 7,0, 12,3)), true, 6);
        Compare(Batch(Edit(hit, 0, 0)), false, 4);
        Compare(Batch(Edit(hit, 5, 2)), false, 4);
        Compare(Batch(Edit(hit, 12, 0)), false, 4);
        Compare(Batch(Edit(hit, 7, 5)), true, 6);
        Compare(Batch(Edit(hit, 7, 6)), false, 4);
        Compare(Batch(hit, Edit(hit, 0, 0)), false, 4);
        Compare(Batch(hit, Edit(hit, 4, 0x39)), false, 4);
        Compare(Batch(hit, Edit(hit, 5, 2)), false, 4);
        Compare(Batch(hit, Edit(hit, 6, 0x2C)), false, 4);
        Compare(Batch(hit, Scalar((byte[])hit.Clone(), 16, 1000001f)), false, 4);
        byte[] pair = Batch(hit, hit);
        Compare(Edit(pair, 6, 1), false, 4);
        Compare(Edit(pair, 6, 3), false, 4);
        Array.Resize(ref pair, pair.Length - 1);
        Compare(pair, false, 4);
        Compare(P(0x39, 1201, 5,1, 6,1), false);
        foreach (int count in new int[] { 0, 1, 64, 65 })
        {
            byte[] a = P(0x3A, 8 + 18 * count, 6,count);
            for (int i = 8; i < a.Length; i += 18) a[i] = 1;
            Compare(a, count > 0 && count <= 64);
        }
        foreach (float f in new float[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
        {
            Compare(Scalar(P(0x20, 36, 6,0x3C), 32, f), false);
            Compare(Scalar(P(0x20, 52, 6,0x2C, 32,3), 40, f), false);
            Compare(Scalar(Batch(hit), 25, f), false, 4);
            Compare(Batch(hit, Scalar((byte[])hit.Clone(), 20, f)), false, 4);
            Compare(Scalar((byte[])ack.Clone(), 12, f), false, 0);
            Compare(Scalar((byte[])ack.Clone(), 22, f), false, 0);
            Compare(Scalar(P(0x21, 26, 7,0, 8,1), 22, f), false, 0);
        }
    }

    static void Shots()
    {
        byte[] enemy = P(0x30, 68, 5,255, 6,1, 7,0);
        byte[] player = P(0x77, 76, 5,3, 6,1, 8,1, 16,1);
        Seed(enemy);
        Seed(player);
        Compare(P(0x30, 16, 5,255, 7,0, 9,2, 12,1), true);
        Compare(P(0x30, 16, 5,255, 7,0, 8,1, 9,2, 12,1), false);
        Compare(P(0x30, 1160, 5,255, 6,22, 7,1, 12,1), true);
        Compare(P(0x30, 1212, 5,255, 6,23, 7,0), false);
        Compare(P(0x77, 1064, 6,20, 8,1, 16,1), true);
        Compare(P(0x77, 1116, 6,21, 8,1, 16,1), false);
        Seed(P(0x78, 28, 6,1, 8,1, 16,1));
        Compare(P(0x78, 984, 6,240, 8,1, 16,1), true);
        Compare(P(0x78, 988, 6,241, 8,1, 16,1), false);
        World(Aggregate(enemy, player), 19); // pure, prepared, two borrowed slices
        foreach (byte[] first in new byte[][] { enemy, player })
        {
            byte[] packed = Pad(first, 0, 2);
            packed[6] = 0x82;
            packed[first.Length] = packed[first.Length + 1] = 0;
            Compare(packed, false, 3);
            Compare(Edit(packed, 6, 0x81), false, 0);
            Compare(Edit(packed, packed.Length - 1, 0x20), false, 0);
            World(Aggregate(packed, player), 0);
        }

        Seed(P(0x31, 12, 6,1, 7,0));
        Compare(P(0x31, 8, 7,0), true);
        Compare(P(0x31, 16, 6,2, 7,0), true);
        foreach (int n in new int[] { 12, 28, 44 })
            for (int flags = 0; flags <= 255; flags++) Compare(P(0x31, n, 6,1, 7,flags));
        Compare(P(0x31, 44, 6,1, 7,1, 12,1), false);
        Compare(Scalar(P(0x31, 44, 6,1, 7,1), 40, float.NaN), false);
        Compare(Scalar(P(0x31, 28, 6,1, 7,8), 12, float.PositiveInfinity), false);
        Seed(P(0x32, 24));
        Seed(P(0x33, 24));
    }

    static void MeshAndBeam()
    {
        Seed(P(0x79, 80, 6,1, 20,4));
        Compare(P(0x79, 120, 6,4, 26,4), true);
        Compare(P(0x79, 120, 6,4, 26,76, 28,72), true);
        Compare(P(0x79, 120, 6,4, 26,76, 28,71), false);
        Seed(P(0x7A, 12, 6,1));
        Compare(P(0x7A, 968, 6,240), true);
        Compare(P(0x7A, 972, 6,241), false);
        Seed(Scalar(P(0xB0, 60, 8,1), 40, 1f));
        Seed(P(0xB1, 16, 8,1));
        Seed(P(0xBA, 104, 6,255, 7,1, 8,1));
        var frame = new Before.MimicBeamWire.Frame { Sequence = 1, Collection = 1, Flags = 1,
            Vertices = new Before.MimicBeamVertex[48], Indices = new ushort[72] };
        for (int i = 0; i < 2; i++)
        {
            byte[] fragment = Before.MimicBeamWire.Encode(frame, 255, i);
            Compare(fragment, true, 3);
            Compare(Edit(fragment, 94, 1), false, 0);
            Compare(Edit(fragment, 80, 2), false, 0);
            Compare(Edit(fragment, fragment.Length - 2, 48), false, 0);
            Compare(Edit(fragment, 119, 128), false, 0);
        }
    }

    static void OtherPackets()
    {
        Seed(P(0x15, 16, 5,255, 8,1));
        Seed(P(0x16, 14, 5,255));
        Seed(P(0x17, 16, 5,255, 9,1));
        Compare(P(0x17, 86, 5,255, 9,1, 21,64), true);
        Compare(P(0x17, 87, 5,255, 9,1, 21,65), false);
        Seed(P(0x23, 32, 8,1));
        Seed(P(0x2E, 68, 6,255, 7,0, 8,1));
        Seed(P(0x2F, 16, 6,255, 7,0, 8,1));
        Compare(P(0x2F, 28, 6,255, 7,1, 8,1, 20,1, 24,1), true);
        Seed(P(0x36, 48, 6,1, 8,1, 16,1, 20,1));
        Seed(P(0x3B, 104, 5,1, 8,56, 9,3, 11,3, 12,1, 40,97, 41,58, 42,98));
        Seed(P(0x3C, 48, 6,1, 8,1, 12,1));
        Seed(P(0x3D, 44, 5,255, 8,1));
        Seed(P(0x3E, 16, 6,255, 7,2, 12,1));
        Seed(P(0x3F, 35, 5,1, 8,1, 28,3, 32,97, 33,58, 34,98));
        Seed(P(0x67, 24, 6,1, 8,1));
        Seed(P(0x6E, 88, 8,1, 12,1, 20,1));
        Seed(P(0x71, 81, 68,1));
        Seed(P(0x72, 208, 68,96, 70,32));
        Seed(P(0x73, 24));
        Seed(P(0x80, 52));
        foreach (int count in new int[] { 0, 1, 4, 5, 255 })
        {
            int size = Math.Max(52, 36 + count * 4);
            Compare(P(0x80, size, 32,count), true);
            Compare(P(0x80, size - 1, 32,count), false);
            Compare(P(0x80, size + 1, 32,count), false);
        }
        Seed(P(0x84, 16, 6,2));
        Compare(P(0x84, 16, 6,3), false);
        Seed(P(0xBF, 32, 16,1));
        Compare(P(0xBF, 84, 8,1, 16,1, 24,1, 32,1, 40,1, 48,1, 58,1, 64,1, 66,1, 80,65, 82,66), true);
        Seed(P(0xC0, 32, 8,2, 16,1));
        Compare(P(0xC0, 40, 8,2, 16,1, 32,1), true);
        Seed(P(0xC1, 40, 5,1, 6,1, 8,1, 16,1, 32,1, 36,1));
        Seed(P(0xE2, 20, 5,255, 7,0, 8,1, 12,1));
        Seed(Scalar(P(0xE3, 44, 5,255, 6,1, 7,0, 12,1, 20,1, 24,1), 40, 1.5f));
        Seed(P(0xE4, 28, 5,255, 7,0, 12,1, 16,1));
        Seed(P(0xEF, 108, 6,1));
        Compare(P(0xEF, 363, 39,255), true);
        Seed(P(0xFF, 60));
    }

    static int Main()
    {
        try
        {
            CheckOwners();
            Hits();
            Shots();
            MeshAndBeam();
            OtherPackets();
            foreach (byte op in Ops)
            {
                context = "coverage 0x" + op.ToString("X2");
                Expect(Coverage[op] == (op == 0x39 || op == 0x3A ? 15 : 63), "need both outcomes at every owned entry");
            }
            Console.WriteLine("PASS B03 opcodes={0} Whole={0} Slice={0} Shape=40+2-declined samples={1} checks={2}",
                Ops.Length, samples, checks);
            Console.WriteLine("ownership={0} envelopePairs={1} beamPathChecks={2} layouts=exact/0+tail/17+tail CLR={3}",
                ownership, worlds, beamChecks, Environment.Version);
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(context + ": " + e);
            return 1;
        }
    }
}
'@

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
$scratch = Join-Path (Get-TestInputPlainItem ([IO.Path]::GetTempPath())).FullName ("etgm-B03-$PID-" + [guid]::NewGuid().ToString('N'))
$src = Join-Path $scratch 'CombatTest.cs'
$exe = Join-Path $scratch 'CombatTest.exe'
$saveTemp, $saveTmp = $env:TEMP, $env:TMP
$null = New-Item -ItemType Directory -Path $scratch
try {
    $env:TEMP = $env:TMP = $scratch
    [IO.File]::WriteAllLines($src, [string[]]$code, [Text.UTF8Encoding]::new($true))
    Write-Host "B03 baseline=$commit compiler=$csc /langversion:5"
    & $csc /nologo /langversion:5 /optimize+ /target:exe /out:$exe $src
    if ($LASTEXITCODE) { throw "csc failed: $LASTEXITCODE" }
    & $exe
    if ($LASTEXITCODE) { throw "B03 differential failed: $LASTEXITCODE" }
} finally {
    $env:TEMP, $env:TMP = $saveTemp, $saveTmp
    foreach ($file in $src,$exe) {
        if (Test-Path -LiteralPath $file) { [IO.File]::Delete((Get-TestInputPlainItem $file).FullName) }
    }
    [IO.Directory]::Delete((Get-TestInputPlainItem $scratch).FullName)
}
