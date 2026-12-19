#requires -Version 7.0
# Offline, in memory. Both classifiers run against the same actual wire readers.
param([switch]$TicketOnly)
$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $PSScriptRoot '../../contracts/PacketDomainProjection.ps1')
$base = 'af12e68697c68fd1a7972e2fa01c7e9df9ecf9db'
$layout = 'worktree'
if ($TicketOnly) {
    # No checkout or scratch files: overlay just the two product files on the pre-wave source trees.
    $layout = 'ticket-only'
    $index = New-PacketDomainIndex -Baseline $base
    foreach ($relative in 'src/Networking/EtgMultiplayerPacketSession.cs','src/Session/EtgMultiplayerMidRunJoin.cs') {
        $path = Join-Path $repo $relative
        $patch = New-TestInputIndex -SourceFiles @($path)
        $old = @($index.Compilation.SyntaxTrees | Where-Object FilePath -CEQ ($base + ':' + $relative))
        if ($old.Count -ne 1) { throw "Missing pre-wave source: $relative" }
        $new = $patch.Compilation.SyntaxTrees[0]
        $index.Compilation = $index.Compilation.ReplaceSyntaxTree($old[0], $new)
        $index.Sources.Add($new.FilePath, $patch.Sources[$new.FilePath])
    }
} else {
    $index = New-PacketDomainIndex
}
$plugin = 'EtgMultiplayer.EtgMultiplayerPlugin'
$validator = Get-TestMember -Index $index -TypeName 'EtgMultiplayer.PacketSession' -Kind Method -Name TryValidate -ParameterTypes @(
    'System.Byte[]','System.Int32','System.Int32','System.Byte',"$plugin.PacketEntry",'System.Boolean'
) -RefKinds None,None,None,None,None,Out
$domain = $validator.Node.Parent
if ($domain.Modifiers.ToString() -cne 'internal static' -or $domain.Parent.Name.ToString() -cne 'EtgMultiplayer' -or
    $domain.Parent.Members.Count -ne 1 -or $validator.Node.ReturnType.ToString() -cne 'bool' -or
    $validator.Node.Modifiers.ToString() -cne 'internal static') { throw 'Expected standalone internal static PacketSession.TryValidate' }
$map = @(Get-PacketDomainMap -Domain B01)
$cases = @(Get-PacketOuterCases $index $validator)
if ($cases.Count -ne 25 -or (Compare-Object $map.Opcode $cases.Opcode)) { throw 'B01 opcode ownership changed' }

# Follow the actual production route. The W14 ticket-only overlay predates the W16 host forwarder.
function Assert-DispatchTarget($caller, [string]$expression, $expected) {
    $call = @($caller.Node.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and $_.Expression.ToString() -ceq $expression
    })
    if ($call.Count -ne 1) { throw "Expected one $expression call in $($caller.Id)" }
    $sm = [Microsoft.CodeAnalysis.Compilation].GetMethod('GetSemanticModel', [type[]]@([Microsoft.CodeAnalysis.SyntaxTree],[bool]))
    $model = $sm.Invoke($index.Compilation, [object[]]@($caller.Node.GetLocation().SourceTree,$false))
    $target = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetSymbolInfo($model, $call[0], [Threading.CancellationToken]::None).Symbol
    $definition = [Microsoft.CodeAnalysis.DocumentationCommentId]::GetSymbolsForDeclarationId($expected.Id, $index.Compilation)
    if ($definition.Length -ne 1 -or ![Microsoft.CodeAnalysis.SymbolEqualityComparer]::Default.Equals($target,$definition[0])) {
        throw "$($caller.Id) resolved the wrong $expression target"
    }
}
$core = Get-TestMember -Index $index -TypeName $plugin -Kind Method -Name TryValidatePacketCore
if (!$TicketOnly) {
    $dispatcher = 'EtgMultiplayer.PacketValidationDispatcher'
    $leaf = Get-TestMember -Index $index -TypeName $dispatcher -Kind Method -Name TryValidatePacketCore
    if ($core.Node.Body.Statements.Count -ne 1 -or $core.Node.Body.Statements[0].ToString() -cne
        'return global::EtgMultiplayer.PacketValidationDispatcher.TryValidatePacketCore(data, offset, length, opcode, entry, out valid);') { throw 'Not a transparent host forwarder' }
    Assert-DispatchTarget $core 'global::EtgMultiplayer.PacketValidationDispatcher.TryValidatePacketCore' $leaf
    $core = $leaf
}
Assert-DispatchTarget $core 'PacketSession.TryValidate' $validator
$handler = Get-TestMember -Index $index -TypeName $plugin -Kind Method -Name HandlePacketRange
$statements = @($handler.Node.Body.Statements)
$branch = @($statements | Where-Object { $_.Condition -and $_.Condition.ToString() -ceq 'type == MsgWorldEnvelope' })
if ($branch.Count -ne 1 -or $branch[0].Else.Statement.Condition.ToString() -cne 'type == StateFrameCoalesceWire.Message' -or
    $branch[0].Else.Statement.Statement.ToString() -cne 'complete = false;') { throw 'Bare 0x2C must not take the structural path' }
$reject = $statements[[Array]::IndexOf($statements, $branch[0]) + 1]
if ($reject.Condition.ToString() -cne '!complete || !from.IsValid' -or
    $reject.Statement.Statements.Last().ToString() -cne 'return;') { throw 'Bare 0x2C rejection no longer drops the datagram' }

$lines = git --no-pager --no-optional-locks --no-lazy-fetch -C $repo show --no-textconv --no-ext-diff ($base + ':src/Networking/EtgMultiplayerPacketSession.cs')
if ($LASTEXITCODE) { throw 'Missing local pre-extraction classifier' }
$prior = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(($lines -join [Environment]::NewLine)).GetRoot().Members[0]
if ($prior.Members[0].Identifier.ValueText -cne 'EtgMultiplayerPlugin' -or
    $prior.Members[0].Members[0].Identifier.ValueText -cne 'PacketSession') { throw 'Unexpected baseline ownership' }

$port = Get-TestMember -Index $index -Id "T:$plugin.SessionPacketAccess"
$constants = foreach ($field in $port.Node.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] }) {
    foreach ($v in $field.Declaration.Variables) {
        $name = $v.Identifier.ValueText
        if ('const' -notin $field.Modifiers.Text -or $v.Initializer.Value.ToString() -cne "EtgMultiplayerPlugin.$name") {
            throw "SessionPacketAccess must reference the original $name constant"
        }
        $name
    }
}
$fields = @($constants) + @(
    'Magic','MaxPeers','ProtocolRevision','IdentityAnnouncementSize','MaxLobbyCharacterIdentity','RecoveryHandshakeNonceOffset',
    'CheckpointHeaderSize','CheckpointPrepare','MaxCheckpointPlayerBytes','MaxRecoveryBytes',
    'FoyerShortcutKindRequest','FoyerShortcutKindState','FoyerShortcutMaxTargetBytes',
    'StatsRecordSize','StatsSharesSize','StatsMaxShares','StatsShareSize','StatsCardSize','StatsCardItemsSize','StatsMaxCardItems',
    'StatsCardItemsTextBytes','StatsCardResourceBytes'
)
$ids = @($fields | ForEach-Object { "F:$plugin.$_" }) + @(
    "T:$plugin.PacketEntry","T:$plugin.CompletePacketScratch",$port.Id,
    "M:$plugin.CopyPacket(System.Byte[],System.Int32,System.Int32)","M:$plugin.ReadParticipantId(System.Byte[],System.Int32)",
    "M:$plugin.IsCompleteIdentityPacket(System.Byte[])","M:$plugin.IsCompleteCheckpointPacket(System.Byte[])",
    "M:$plugin.IsCompleteFoyerShortcutPacket(System.Byte[],System.Int32,System.Int32)"
)
# W14 also moves PacketInput. Compile the real adapter at its actual location, never a stub.
$inputNamespace = ''
if ($index.Compilation.GetTypeByMetadataName('EtgMultiplayer.PacketInput')) {
    $ids += "T:$plugin.PacketInputAccess"
    if (!$TicketOnly) { $ids += "F:$plugin.ScoreboardRowSize" }
    $inputNamespace = (Get-TestMember -Index $index -Id 'T:EtgMultiplayer.PacketInput').Node.Parent.ToString()
} else {
    $ids += "T:$plugin.PacketInput"
}
$wire = 'Revision','CompatibilityRevision','Magic','EnvelopeSize','DatagramBudget','MaxInnerPayload','MsgWorldEnvelope',
    'ScopeControl','ScopeRun','ScopeFloor','ScopeUnknown','RunScopedTypes','ControlScopedTypes'
$code = @(
    'using System; using System.IO; using System.IO.Compression; using System.Runtime.InteropServices;'
    foreach ($u in $domain.GetLocation().SourceTree.GetRoot().Usings) { if ($u.Alias) { $u.ToString() } }
    $domain.Parent.ToString()   # preserve the production scopes of both namespace and file aliases
    $prior.ToString()           # unchanged, nested in the fixture plugin only
    $inputNamespace
    'namespace EtgMultiplayer {'
    if (!$TicketOnly) {
        # The host now delegates identity validation and owned copies. Project the exact readers it calls.
        $admission = 'EtgMultiplayer.IdentityAnnouncementAdmission'
        $reader = Get-TestMember -Index $index -Id "M:$admission.IsCompletePacket(System.Byte[])"
        $checkpoint = 'EtgMultiplayer.CheckpointTransferFlow'
        $checkpointReader = Get-TestMember -Index $index -Id "M:$checkpoint.IsCompleteCheckpointPacket(System.Byte[])"
        $checkpointHost = Get-TestMember -Index $index -Id "M:$plugin.IsCompleteCheckpointPacket(System.Byte[])"
        Assert-DispatchTarget $checkpointHost 'CheckpointTransferFlow.IsCompleteCheckpointPacket' $checkpointReader

        ($reader.Node.GetLocation().SourceTree.GetRoot().Usings | Where-Object { $_.Alias.Name.Identifier.ValueText -ceq 'Access' }).ToString()
        ($checkpointReader.Node.Parent.Parent.Usings | Where-Object { $_.Alias.Name.Identifier.ValueText -ceq 'Port' }).ToString()
        'internal static class CheckpointTransferFlow {'
        # Roslyn returns each whole grouped declaration (all opcodes and both sizes).
        (New-TestProjection -Index $index -MemberIds @("F:$checkpoint.MsgCheckpoint","F:$checkpoint.CheckpointPrepare",
            "F:$checkpoint.CheckpointHeaderSize",$checkpointReader.Id)).Code
        '} internal static class FoyerRestartCoordinator {'
        (Get-TestMember -Index $index -Id 'F:EtgMultiplayer.FoyerRestartCoordinator.MsgRestartFoyer').Source
        '}'
        $identityFlow = 'EtgMultiplayer.ParticipantIdentityFlow'
        'internal static class ParticipantIdentityFlow {'
        (New-TestProjection -Index $index -MemberIds @("F:$identityFlow.MsgHello","F:$identityFlow.ProtocolRevision",
            "M:$identityFlow.ReadParticipantId(System.Byte[],System.Int32)")).Code
        '}'
        'internal sealed class SettlementScoreboard {'
        $scoreboardFields = foreach ($fieldId in $ids | Where-Object { $_ -clike 'F:*' }) {
            $fieldSource = (Get-TestMember -Index $index -Id $fieldId).Source
            foreach ($m in [regex]::Matches($fieldSource, 'EtgMultiplayer\.SettlementScoreboard\.(\w+)')) { $m.Groups[1].Value }
        }
        (New-TestProjection -Index $index -MemberIds @($scoreboardFields | Sort-Object -Unique | ForEach-Object {
            "F:EtgMultiplayer.SettlementScoreboard.$_"
        })).Code
        '}'
        'internal sealed class SteamDirectoryCoordinator {'
        (Get-TestMember -Index $index -Id 'F:EtgMultiplayer.SteamDirectoryCoordinator.RejectReasonRemoved').Source
        '}'
        'internal sealed class HostCheckpointCodecAndState {'
        (Get-TestMember -Index $index -Id 'F:EtgMultiplayer.HostCheckpointCodecAndState.MaxCheckpointPlayerBytes').Source
        '}'
        'internal static class IdentityAnnouncementAdmission {'
        (Get-TestMember -Index $index -Id "F:$admission.Size").Source
        $reader.Source
        '} internal static class PacketValidationDispatcher {'
        (Get-TestMember -Index $index -Id "M:$dispatcher.CopyPacket(System.Byte[],System.Int32,System.Int32)").Source
        '}'
    }
    'public static class WireProtocol {'
    (New-TestProjection -Index $index -MemberIds (@($wire | ForEach-Object { "F:EtgMultiplayer.WireProtocol.$_" }) +
        'M:EtgMultiplayer.WireProtocol.ScopeOf(System.Byte)')).Code
    '} public static class ContentManifest {'
    (Get-TestMember -Index $index -Id 'F:EtgMultiplayer.ContentManifest.HelloSize').Source
    '} public static class EnvelopeCodec {'
    (Get-TestMember -Index $index -Id 'M:EtgMultiplayer.EnvelopeCodec.ReadGuid(System.Byte[],System.Int32)').Source
    '}'
    foreach ($name in 'PacketSlice','TeamEntryWire','FoyerLobbyRules','CheckpointDeflate','CoopSignal','CoopSignalKind','CoopSignalWire',
        'ChannelId','DeliveryKind','TransportLane','TransportPolicySource','TransportOpcodePolicy','EtgMultiplayerTransportPolicy','StateFrameCoalesceWire') {
        (Get-TestMember -Index $index -Id "T:EtgMultiplayer.$name").Source
    }
    'public partial class EtgMultiplayerPlugin {'
    if (!$TicketOnly) {
        'internal struct CheckpointTransferAccess {'
        (New-TestProjection -Index $index -MemberIds @("F:$plugin.CheckpointTransferAccess.PlayerLimit",
            "F:$plugin.CheckpointTransferAccess.RestoreLimit")).Code
        '}'
        $access = "$plugin.IdentityAnnouncementAccess"
        'internal struct IdentityAnnouncementAccess {'
        (New-TestProjection -Index $index -MemberIds @("F:$access.PacketMagic","F:$access.IdentityMessage",
            "F:$access.MaxCharacter","F:$access.Revision","M:$access.ReadId(System.Byte[],System.Int32)")).Code
        '}'
    }
    (New-TestProjection -Index $index -MemberIds $ids).Code
    'internal static bool Before(byte[] b,int o,int n,PacketEntry e,out bool v) { return PacketSession.TryValidate(b,o,n,b[o+4],e,out v); }'
    '} }'
@'
namespace EtgMultiplayer {
    using Entry = EtgMultiplayerPlugin.PacketEntry;
    public static class W1403SessionChecks {
        static int vectors, unknown;
        static readonly int[] counts = new int[3];
        static readonly bool[] seen = new bool[256];

        static byte[] Packet(int op, int length, params int[] fields) {
            byte[] b = new byte[length];
            BitConverter.GetBytes(WireProtocol.Magic).CopyTo(b,0);
            b[4] = (byte)op; b[7] = WireProtocol.Revision;
            for (int i=0; i<fields.Length; i+=2) b[fields[i]]=(byte)fields[i+1];
            return b;
        }
        static void Compare(byte[] b,int o,int n,Entry entry,bool own,bool valid) {
            bool oldValid, newValid;
            bool oldOwn = EtgMultiplayerPlugin.Before(b,o,n,entry,out oldValid);
            bool newOwn = PacketSession.TryValidate(b,o,n,b[o+4],entry,out newValid);
            if (oldOwn!=own || newOwn!=oldOwn || oldValid!=valid || newValid!=oldValid)
                throw new Exception(string.Format("op={0:X2} n={1} off={2} {3}: expected {4}/{5}, baseline {6}/{7}, candidate {8}/{9}",
                    b[o+4],n,o,entry,own,valid,oldOwn,oldValid,newOwn,newValid));
            counts[(int)entry]++;
        }
        static void Row(byte[] b,bool valid,bool shape=false,bool owned=true) {
            const int offset=11;
            byte[] frame=new byte[offset+b.Length+7];
            for(int i=0;i<frame.Length;i++) frame[i]=0xCD;
            Buffer.BlockCopy(b,0,frame,offset,b.Length);
            Compare(b,0,b.Length,Entry.Whole,owned,valid);
            Compare(frame,offset,b.Length,Entry.Slice,owned,valid);
            Compare(frame,offset,b.Length,Entry.Shape,shape,shape && valid);
            if(owned) seen[b[4]]=true;
            vectors++;
        }
        public static string Run() {
            foreach(int op in new int[]{2,0x7E,0x83}) {
                Row(Packet(op,24),true); Row(Packet(op,28),true); Row(Packet(op,23),false);
            }
            byte[] slot=Packet(3,68,5,3,6,2,8,1,24,1,40,1);
            BitConverter.GetBytes(WireProtocol.CompatibilityRevision).CopyTo(slot,48);
            Row(slot,true); slot[48]^=1; Row(slot,false);
            foreach(int op in new int[]{4,5}) { Row(Packet(op,24),false); Row(Packet(op,8),false); }
            byte[] id=Packet(6,56,5,3,6,254,8,1,24,1,28,1,48,1);
            Row(id,true); id[28]=0; Row(id,false);
            Row(Packet(7,40,6,15,16,3,39,1),true);
            Row(Packet(7,40,6,15,16,3),false);              // empty GUID with nonempty slice padding
            Row(Packet(7,40,6,0x11,24,1),false);           // reserved bit
            Row(Packet(7,40,6,2,24,1),false);              // missing host
            Row(Packet(7,40,6,1,16,4,24,1),false);         // seat count
            Row(Packet(8,24,7,0),true); Row(Packet(8,40,6,5,24,1),true); Row(Packet(8,40,6,5),false);
            foreach(int n in new int[]{40,44,60,64,80}) Row(Packet(9,n),true);
            foreach(int n in new int[]{39,41,43,45,59,61,63,65,79,81}) Row(Packet(9,n),false);
            Row(Packet(0x0D,124,6,1),true); Row(Packet(0x0D,124,6,2),true); Row(Packet(0x0D,124,6,3),false);
            Row(Packet(0x0E,104,5,1,8,1,12,1,16,1,32,1,48,1,72,4),true);
            Row(Packet(0x0E,104,5,1,8,1,12,1,16,1,32,1,48,1,72,5),false);
            Row(Packet(0x0E,106,5,4,8,1,12,1,16,1,32,1,48,1,64,2),true);
            Row(Packet(0xA5,24,5,1,6,1,8,1,12,1),true);
            Row(Packet(0xA6,184,6,1,8,1,144,3,148,1,149,32),true);
            Row(Packet(0xA7,24,5,1,8,1,12,1),true);
            Row(Packet(0xA8,9,5,1,6,1),true); Row(Packet(0xA8,10,5,1,6,1),false);
            Row(Packet(0xA9,24,5,1,8,1),true); Row(Packet(0xAA,24,8,1,12,1),true);
            Row(Packet(0xAB,40,6,1,24,1),true);
            byte[] batch=Packet(0x2C,28,5,1,6,2,7,0,8,8,18,8);
            Packet(0x10,8).CopyTo(batch,10); Packet(0x10,8).CopyTo(batch,20);
            Row(batch,true,true); batch[7]=1; Row(batch,false,true);
            Row(Packet(0x37,13,6,1,8,1,12,5),true,true); Row(Packet(0x37,13,6,1,8,1,12,6),false,true);
            Row(Packet(0x54,1164,6,4,7,2,13,255),true,true);
            Row(Packet(0x54,1164,6,4,7,255,13,2),false,true); // end reason is not the version
            Row(Packet(0x54,1163,6,4,7,2,13,255),false,true);
            Row(Packet(0x54,1164,6,3,7,2,13,255),false,true);
            Row(Packet(0x62,60),true,true); Row(Packet(0x62,60,7,0),false,true);
            Row(Packet(0x63,24,7,0),true,true); Row(Packet(0x63,25),false,true);
            Row(Packet(0xC5,24,6,1,7,2),true,true); Row(Packet(0xC5,24,6,1,7,3),false,true);
            Row(Packet(0xC5,76,6,2,11,64),true,true);
            for(int op=0;op<seen.Length;op++) if(!seen[op]) {
                Row(Packet(op,24),false,false,false); unknown++;
            }
            if(unknown!=231) throw new Exception("Missing owned vector");
            foreach(Type t in new Type[]{typeof(PacketSession),typeof(EtgMultiplayerPlugin.SessionPacketAccess)}) {
                if(!t.IsAbstract || !t.IsSealed) throw new Exception("Not static: "+t);
                foreach(var f in t.GetFields(System.Reflection.BindingFlags.DeclaredOnly | System.Reflection.BindingFlags.Public |
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance))
                    if(!f.IsLiteral) throw new Exception("Runtime state in "+t+"."+f.Name);
            }
            return string.Format("vectors={0} (outside={1}), Whole={2} Slice(+11)={3} Shape(+11)={4}; pairs={5}",
                vectors,unknown,counts[0],counts[1],counts[2],counts[0]+counts[1]+counts[2]);
        }
    }
}
'@
) -join [Environment]::NewLine
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/optimize+'
$report = [EtgMultiplayer.W1403SessionChecks]::Run()
"PASS W14-03 ($layout): B01 25/25; $report; bare-0x2C rejected at ingress (source); offline in-memory C# 5."
